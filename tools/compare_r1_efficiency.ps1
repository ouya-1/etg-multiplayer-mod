param(
    [Parameter(Mandatory=$true)][string]$LegacyRun,
    [Parameter(Mandatory=$true)][string]$DungeonRun,
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$runRoot = [IO.Path]::GetFullPath((Join-Path $project 'build\four-player')) + '\'
$outputRoot = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + '\'
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $outputRoot ('r1-efficiency-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $output.StartsWith($outputRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Audit output must stay under build/next-round.'
}
if (Test-Path -LiteralPath $output) { throw "Existing audit preserved: $output" }
$null = New-Item -ItemType Directory -Path $output
$inputs = New-Object 'System.Collections.Generic.HashSet[string]'
$rows = New-Object 'System.Collections.Generic.List[object]'
$issues = New-Object 'System.Collections.Generic.List[string]'
$referenceManifest = $null
$runs = @{}
$failure = ''
function Read-Evidence([string]$Path) {
    $null = $inputs.Add($Path)
    return Get-Content -LiteralPath $Path -Raw -Encoding UTF8
}
function Read-Tsv([string]$Path) {
    $null = $inputs.Add($Path)
    return Import-Csv -LiteralPath $Path -Delimiter "`t"
}
function Sum-Phase($Phases, [string]$Name, [string]$Property) {
    $sum = 0.0
    foreach ($phase in $Phases) {
        if (-not $Name -or $phase.phase -eq $Name) {
            $sum += [double]::Parse($phase.$Property, [Globalization.CultureInfo]::InvariantCulture)
        }
    }
    return [Math]::Round($sum, 3)
}
function Write-NewText([string]$Path, [string]$Text) {
    $stream = New-Object IO.FileStream($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
    try {
        $bytes = (New-Object Text.UTF8Encoding($false)).GetBytes($Text)
        $stream.Write($bytes, 0, $bytes.Length)
    } finally { $stream.Dispose() }
}
try {
    foreach ($variant in @('legacy','dungeon')) {
        $run = [IO.Path]::GetFullPath($(if ($variant -eq 'legacy') { $LegacyRun } else { $DungeonRun }))
        if (-not $run.StartsWith($runRoot, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Run is outside the evidence root: $run"
        }
        $result = Read-Evidence (Join-Path $run 'result.json') | ConvertFrom-Json
        $parameters = Read-Evidence (Join-Path $run 'inputs\parameters.json') | ConvertFrom-Json
        $manifestPath = Join-Path $run 'inputs\candidate-manifest.csv'
        $null = $inputs.Add($manifestPath)
        $manifest = @(Import-Csv -LiteralPath $manifestPath | Sort-Object Item | Select-Object Item,SHA256)
        if ($null -eq $referenceManifest) { $referenceManifest = $manifest }
        elseif (@(Compare-Object $referenceManifest $manifest -Property Item,SHA256).Count) {
            throw 'The comparison requires the same frozen product, fixture, assets and source inputs.'
        }
        if ($parameters.roles -ne 4 -or -not $result.gameLaunched -or -not $result.protectedInputsUnchanged) {
            throw "Not an isolated four-role run with unchanged protected inputs: $run"
        }
        if (($variant -eq 'legacy' -and $parameters.scenario -ne 'currency') -or
            ($variant -eq 'dungeon' -and ($parameters.scenario -ne 'dungeon' -or $parameters.caseSet -ne 'T05-01'))) {
            throw 'Compare legacy Scenario=currency with exactly CaseSet=T05-01.'
        }
        if ($parameters.latency -or $parameters.jitter -or $parameters.loss -or
            $parameters.duplicate -or $parameters.faultScript) { throw 'Use clean network inputs for this bounded comparison.' }
        $wall = ([datetimeoffset]$result.ended - [datetimeoffset]$result.started).TotalSeconds
        $runs[$variant] = [pscustomobject]@{run=$run; wallSeconds=[Math]::Round($wall,3)
            infraResult=$result.infraResult; productResult=$result.productResult; seed=$parameters.seed}
        foreach ($role in @('A','B','C','D')) {
            $roleResult = @($result.roles | Where-Object role -eq $role)
            if ($roleResult.Count -ne 1) { throw "Missing independent result: $variant/$role" }
            $setup = $ready = $execute = $observe = $quiesce = $reset = $move = $wait = $cpu = $null
            $coldStart = $legacyFoyerMarker = $null
            $delta = $null
            $complete = $false
            $process = Read-Evidence (Join-Path $run "$role\process.json") | ConvertFrom-Json
            if ($variant -eq 'legacy') {
                $currencyPath = Join-Path $run "$role\currency-$role.tsv"
                if (Test-Path -LiteralPath $currencyPath) {
                    $currency = @(Read-Tsv $currencyPath)
                    if ($currency.Count -ne 1) { throw "Malformed native wallet result: $currencyPath" }
                    $delta = [int]$currency[0].walletDelta
                    $complete = $roleResult[0].productResult -eq 'PASS' -and $delta -eq 10 -and
                        [int]$currency[0].coinRejects -eq 0
                }
                $markerPath = Join-Path $run "$role\foyer-complete.ok"
                if (Test-Path -LiteralPath $markerPath) {
                    $marked = [datetimeoffset](Read-Evidence $markerPath).Trim()
                    $legacyFoyerMarker = [Math]::Round(($marked - [datetimeoffset]$process.start).TotalSeconds,3)
                }
            } else {
                $phases = @(Read-Tsv (Join-Path $run "$role\case-trace-$role.tsv") | Where-Object caseId -eq 'T05-01')
                if ($phases.Count -ne 6 -or @($phases | Group-Object phase | Where-Object Count -ne 1).Count) {
                    throw "Missing six independent phase records: $role"
                }
                foreach ($name in @('Prepare','AllReady','Execute','Observe','Quiesce','Reset')) {
                    if (@($phases | Where-Object phase -eq $name).Count -ne 1) { throw "Missing phase $name/$role" }
                }
                $setup = Sum-Phase $phases 'Prepare' 'wallSeconds'
                $ready = Sum-Phase $phases 'AllReady' 'wallSeconds'
                $execute = Sum-Phase $phases 'Execute' 'wallSeconds'
                $observe = Sum-Phase $phases 'Observe' 'wallSeconds'
                $quiesce = Sum-Phase $phases 'Quiesce' 'wallSeconds'
                $reset = Sum-Phase $phases 'Reset' 'wallSeconds'
                $move = Sum-Phase $phases '' 'moveSeconds'
                $wait = Sum-Phase $phases '' 'waitSeconds'
                $cpu = Sum-Phase $phases '' 'fixtureCpuMs'
                $coldStart = [Math]::Round(([datetimeoffset]$phases[0].startedUtc - [datetimeoffset]$process.start).TotalSeconds,3)
                $caseResult = @(Read-Tsv (Join-Path $run "$role\T05-01-1-result.tsv"))
                $events = @(Read-Tsv (Join-Path $run "$role\T05-01-1-observations.tsv") | Where-Object kind -eq 'wallet-result')
                if ($events.Count -ne 1 -or $events[0].facts -notmatch '^before=(-?\d+) after=(-?\d+)$') {
                    throw "Missing independent native wallet values: $role"
                }
                $delta = [int]$Matches[2] - [int]$Matches[1]
                $complete = $caseResult.Count -eq 1 -and $caseResult[0].infraResult -eq 'PASS' -and
                    $caseResult[0].productResult -eq 'PASS' -and $caseResult[0].cleanup -eq 'PASS' -and
                    $delta -eq 10 -and @($phases | Where-Object ok -ne 'True').Count -eq 0
            }
            if (-not $complete) { $issues.Add("Shared native reward/pickup assertion not confirmed: $variant/$role") }
            $rows.Add([pscustomobject]@{variant=$variant; role=$role; infraResult=$roleResult[0].infraResult
                productResult=$roleResult[0].productResult; walletDelta=$delta; sharedCoverageConfirmed=$complete
                runWallSeconds=[Math]::Round($wall,3); coldStartToPrepareSeconds=$coldStart
                legacyFoyerMarkerSeconds=$legacyFoyerMarker; setupSeconds=$setup; allReadySeconds=$ready
                executeSeconds=$execute; observeSeconds=$observe; quiesceSeconds=$quiesce; resetSeconds=$reset
                moveSeconds=$move; waitSeconds=$wait; fixtureCpuMs=$cpu})
        }
    }
    if ($runs.legacy.seed -ne $runs.dungeon.seed) { throw 'Different seeds cannot form this comparison.' }
}
catch { $failure = $_.Exception.Message }
finally {
    $rows | Export-Csv -LiteralPath (Join-Path $output 'roles.csv') -NoTypeInformation -Encoding UTF8
    $null = $inputs.Add($PSCommandPath)
    $inputs | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
        Export-Csv -LiteralPath (Join-Path $output 'inputs.csv') -NoTypeInformation -Encoding UTF8
    $comparable = -not $failure -and $issues.Count -eq 0 -and $rows.Count -eq 8
    $ratio = if ($comparable) { [Math]::Round($runs.dungeon.wallSeconds / $runs.legacy.wallSeconds,3) } else { $null }
    Write-NewText (Join-Path $output 'result.json') ([pscustomobject]@{
        schema=1; infraResult=$(if ($failure) {'INVALID'} else {'PASS'})
        productResult=$(if (@($runs.Values | Where-Object productResult -eq 'FAIL').Count) {'FAIL'}
            elseif ($comparable) {'PASS'} else {'NOT_RUN'}); reason=$failure
        sharedCoverageConfirmed=$comparable; issues=$issues.ToArray(); runs=$runs
        newOverOldWallRatio=$ratio; roles=$rows.ToArray()
        scope='One clean four-role reward10/pickup comparison, not a whole-suite speedup or performance DoD.'
        timingCaveats=@(
            'Move/wait are subsets of phase wall time. Never add them to the phase totals again.',
            'Legacy has no phase/fixture CPU instrumentation: null is unmeasured, not zero.',
            'Legacy foyer marker is a recorded point before its final barrier, not an exact Execute start.',
            'Legacy includes one/three-player foyer gate assertions absent from T05-01; coverage is not identical.',
            'Fixture CPU includes iterator advancement and LateUpdate observers, not all Unity/GPU work.'
        )
    } | ConvertTo-Json -Depth 8)
}
Write-Output "R1_EFFICIENCY comparable=$comparable ratio=$ratio $output"
if ($failure) { Write-Output $failure; exit 2 }
if (-not $comparable) { exit 1 }
