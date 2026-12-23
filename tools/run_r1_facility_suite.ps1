param(
    [ValidateSet('core','faults','all')][string]$Set = 'core',
    [string]$EntrySet = 'all',
    [string]$OutputDirectory = '',
    [switch]$LaunchGame
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\etg-test-lab\probes\ProbeRunRules.ps1')
Assert-ProbeNativeStorageLaunch -LaunchRequested ([bool]$LaunchGame)
$availableEntries = @()
if ($Set -in @('core','all')) {
    $availableEntries += @('facility-1','facility-2','facility-3','references','baseline-then-exit',
        'room-subset','native-control','load-failure','startup-timeout')
}
if ($Set -in @('faults','all')) {
    $availableEntries += @('weak80','bad150','first-ack','first-request','terminal','order21','order132',
        'duplicate5','outage500','outage2000')
}
$selectedEntries = if ($EntrySet -eq 'all') { $availableEntries } else { @($EntrySet.Split(',')) }
$seenEntries = @{}
foreach ($entry in $selectedEntries) {
    if ($entry -notin $availableEntries -or $seenEntries.ContainsKey($entry)) {
        throw "Unknown or duplicate suite entry for Set=$Set : $entry"
    }
    $seenEntries[$entry] = $true
}
if (-not $LaunchGame) { throw 'This suite opens isolated game instances. Use -LaunchGame explicitly.' }
if ($PSVersionTable.PSEdition -eq 'Core') { throw 'Use Windows PowerShell 5.1.' }
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Existing game left untouched; suite not started.' }
$project = Split-Path -Parent $PSScriptRoot
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $project "build\next-round\r1-suite-$stamp" }
$output = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + '\'
if (-not $output.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under build/next-round.' }
if (Test-Path -LiteralPath $output) { throw "Existing suite preserved: $output" }
$null = New-Item -ItemType Directory -Path $output
$runner = Join-Path $project 'etg-test-lab\probes\run_r1_dungeon.ps1'
$shell = "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe"
$rows = New-Object 'System.Collections.Generic.List[object]'
$failure = ''
$candidate = ''
function Write-NewText([string]$Path, [string]$Text) {
    $file = New-Object IO.FileStream($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
    try {
        $bytes = (New-Object Text.UTF8Encoding($false)).GetBytes($Text)
        $file.Write($bytes, 0, $bytes.Length)
    } finally { $file.Dispose() }
}
function Run-Entry([string]$Name, [string[]]$Arguments, [string]$ExpectedInfra, [string]$FaultKind) {
    if ($Name -ne 'freeze' -and $Name -notin $selectedEntries) { return $null }
    $run = Join-Path $project "build\four-player\r1-suite-$stamp-$Name"
    $common = @('-OutputDirectory',$run,'-TimeoutSeconds','600')
    if ($candidate) { $common += @('-CandidateManifest',$candidate,'-LaunchGame') }
    else { $common += '-CompileOnly' }
    $lines = & $shell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $runner @common @Arguments 2>&1
    $code = $LASTEXITCODE
    Write-NewText (Join-Path $output "$Name.log") ($lines -join "`n")
    $result = Get-Content -LiteralPath (Join-Path $run 'result.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $matched = $result.infraResult -eq $ExpectedInfra -and $result.protectedInputsUnchanged
    if ($Name -eq 'startup-timeout') { $matched = $matched -and $result.reason.StartsWith('STARTUP_TIMEOUT') }
    if ($Name -eq 'load-failure') {
        foreach ($role in @('A','B','C','D')) {
            $log = Get-Content -LiteralPath (Join-Path $run "$role\result.log") -Raw -Encoding UTF8
            $cleanup = @(Import-Csv -LiteralPath (Join-Path $run "$role\fixture-cleanup.tsv") -Delimiter "`t")
            $matched = $matched -and $log.Contains('R1_SELFTEST_LOAD_FAILURE') -and
                $cleanup.Count -eq 1 -and $cleanup[0].surviving -eq '0' -and $cleanup[0].hooks -eq '0'
        }
    }
    $faultEvidence = $true
    if ($FaultKind) {
        $faults = Get-Content -LiteralPath (Join-Path $run 'fault-results.json') -Raw -Encoding UTF8 | ConvertFrom-Json
        $dropped = $duplicates = $windows = 0L
        foreach ($fault in $faults) {
            $dropped += [long]$fault.dropped
            $duplicates += [long]$fault.duplicates
            $windows += [long]$fault.explicitWindows
        }
        if ($FaultKind -eq 'drop') { $faultEvidence = $dropped -gt 0 }
        elseif ($FaultKind -eq 'duplicate') { $faultEvidence = $duplicates -gt 0 }
        elseif ($FaultKind -eq 'order') { $faultEvidence = $windows -gt 0 }
        elseif ($FaultKind -eq 'weak') { $faultEvidence = $dropped -gt 0 -and $duplicates -gt 0 }
    }
    $row = [pscustomobject]@{name=$Name; run=$run; exitCode=$code; infraResult=$result.infraResult
        productResult=$result.productResult; expectedInfra=$ExpectedInfra; faultExercised=$faultEvidence
        expectedInfrastructureObserved=$matched; roles=$result.roles; wallSeconds=([datetime]$result.ended-[datetime]$result.started).TotalSeconds}
    $rows.Add($row)
    [IO.File]::AppendAllText((Join-Path $output 'runs.jsonl'), ($row | ConvertTo-Json -Depth 6 -Compress) + "`n")
    Write-Host "R1_SUITE $Name infra=$($result.infraResult) product=$($result.productResult) exercised=$faultEvidence run=$run"
    if (-not $matched -or -not $faultEvidence) { throw "Infrastructure self-test failed: $Name; evidence preserved." }
    return $run
}
try {
    $freeze = Run-Entry 'freeze' @('-CaseSet','references') 'COMPILE_OK' ''
    $candidate = Join-Path $freeze 'inputs\candidate-manifest.csv'
    if ($Set -in @('core','all')) {
        foreach ($copy in 1..3) { $null = Run-Entry "facility-$copy" @('-CaseSet','facility') 'PASS' '' }
        $null = Run-Entry 'references' @('-CaseSet','references') 'PASS' ''
        $null = Run-Entry 'baseline-then-exit' @('-CaseSet','T03-02,HUB-02') 'PASS' ''
        $null = Run-Entry 'room-subset' @('-RoomSet','T05','-CaseSet','references') 'PASS' ''
        $null = Run-Entry 'native-control' @('-FacilityCheck','native-control') 'PASS' ''
        $null = Run-Entry 'load-failure' @('-FacilityCheck','load-failure') 'INVALID' ''
        $null = Run-Entry 'startup-timeout' @('-FacilityCheck','startup-timeout','-RoleCount','1') 'INVALID' ''
    }
    if ($Set -in @('faults','all')) {
        $plans = @(
            @{name='weak80'; case='T06-03'; kind='drop'},
            @{name='bad150'; case='T06-03'; kind='weak'},
            @{name='first-ack'; case='T06-03'; kind='drop'},
            @{name='first-request'; case='T05-02'; kind='drop'},
            @{name='terminal'; case='T06-03'; kind='drop'},
            @{name='order21'; case='HUB-01'; kind='order'},
            @{name='order132'; case='HUB-01'; kind='order'},
            @{name='duplicate5'; case='HUB-01'; kind='duplicate'},
            @{name='outage500'; case='HUB-01'; kind='drop'},
            @{name='outage2000'; case='HUB-01'; kind='drop'}
        )
        foreach ($plan in $plans) {
            $path = Join-Path $project ("etg-test-lab\fixtures\assets\test-dungeon\faults\" + $plan.name + '.json')
            $null = Run-Entry $plan.name @('-CaseSet',$plan.case,'-FaultScript',$path) 'PASS' $plan.kind
        }
    }
}
catch { $failure = $_.Exception.Message }
finally {
    $productFailures = @($rows | Where-Object productResult -eq 'FAIL').Count
    $productPasses = @($rows | Where-Object productResult -eq 'PASS').Count
    Write-NewText (Join-Path $output 'result.json') ([pscustomobject]@{schema=1; set=$Set; selectedEntries=$selectedEntries
        matrixExecutionComplete=($failure -eq ''); infraResult=$(if ($failure) {'INVALID'} else {'PASS'})
        productResult=$(if ($productFailures) {'FAIL'} elseif ($productPasses) {'PASS'} else {'NOT_RUN'}); reason=$failure
        candidateManifest=$candidate; runs=$rows.ToArray(); scope='Selected facility/reference entries only, not full product DoD'
    } | ConvertTo-Json -Depth 8)
    Get-FileHash -LiteralPath $PSCommandPath,$runner -Algorithm SHA256 |
        Export-Csv -LiteralPath (Join-Path $output 'inputs.csv') -NoTypeInformation -Encoding UTF8
}
Write-Output "R1_SUITE_RESULT complete=$($failure -eq '') productFailures=$productFailures $output"
if ($failure) { Write-Output $failure; exit 2 }
if ($productFailures) { exit 1 }
