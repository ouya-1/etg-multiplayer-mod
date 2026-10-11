$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$out = Join-Path $PSScriptRoot ('v47-htg-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
function Identity([string]$Path) {
    $file = Get-Item -LiteralPath $Path
    [ordered]@{path=$file.FullName; size=$file.Length; sha256=(Get-FileHash -LiteralPath $file.FullName).Hash}
}
$names = @('EtgMultiplayerReconnect.cs','EtgMultiplayerHostContinuation.cs',
    'EtgMultiplayerVitals.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerMeterWire.cs',
    'EtgMultiplayerReliableStream.cs','EtgMultiplayerMod.cs','EtgMultiplayerIdentity.cs')
$guard = 'if (clientRecoveryCompletionActive || activeCheckpointNativeRestore != null) return;'
$cases = @(
    @{id='control'; replacement=$guard; failure=''},
    @{id='native'; replacement='if (clientRecoveryCompletionActive) return;'; failure='nonce-host-tick-active-native-restore'},
    @{id='completion'; replacement='if (activeCheckpointNativeRestore != null) return;'; failure='nonce-host-tick-active-completion'}
)
$report = [ordered]@{
    status='RUNNING'; script=(Identity $PSCommandPath); nativeUnityExecution=$false
    boundary='Actual projected TickClientHostContinuation; native state, transport and lifecycle are fixtures.'
    source=@($names | ForEach-Object { Identity (Join-Path $project ('src\' + $_)) })
    runs=@()
}
foreach ($case in $cases) {
    $caseRoot = Join-Path $out $case.id
    $source = Join-Path $caseRoot 'src'
    $null = New-Item -ItemType Directory -Path $source
    foreach ($name in $names) {
        Copy-Item -LiteralPath (Join-Path $project ('src\' + $name)) -Destination (Join-Path $source $name)
    }
    $hostSource = Join-Path $source 'EtgMultiplayerHostContinuation.cs'
    $bytes = [IO.File]::ReadAllBytes($hostSource)
    $text = [IO.File]::ReadAllText($hostSource)
    if ([regex]::Matches($text, [regex]::Escape($guard)).Count -ne 1) {
        throw 'Expected one actual host tick guard.'
    }
    if ($case.id -ne 'control') {
        $bom = $bytes.Length -ge 3 -and $bytes[0] -eq 239 -and $bytes[1] -eq 187 -and $bytes[2] -eq 191
        [IO.File]::WriteAllText($hostSource, $text.Replace($guard, $case.replacement), [Text.UTF8Encoding]::new($bom))
    }
    $arguments = @('-NoProfile','-File',(Join-Path $project 'tests\test_recovery_handshake.ps1'),
        '-SourceDirectory',$source,'-OutputRoot',$caseRoot,'-Label','v47-guard')
    $log = Join-Path $caseRoot 'runner.log'
    & $pwsh @arguments 2>&1 | Out-File -LiteralPath $log -Encoding utf8
    $code = $LASTEXITCODE
    $runs = @(Get-ChildItem -LiteralPath $caseRoot -Directory -Filter 'hn-v47-guard-*')
    if ($runs.Count -ne 1) { throw 'Expected one frozen handshake run.' }
    $resultPath = Join-Path $runs[0].FullName 'result.json'
    $result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json
    $failures = @(Get-Content -LiteralPath (Join-Path $runs[0].FullName 'tests.log') |
        Where-Object { $_ -like 'FAIL *' })
    $expected = if ($case.id -eq 'control') { 0 } else { 1 }
    $valid = $result.compileExit -eq 0 -and $result.checks -eq 85 -and
        $result.failures -eq $expected -and $code -eq $expected -and
        $failures.Count -eq $expected
    if ($expected) { $valid = $valid -and $failures[0].Contains($case.failure) }
    $report.runs += [ordered]@{
        id=$case.id; command=@($pwsh)+$arguments; exit=$code; acceptedExpectedOutcome=$valid
        result=(Identity $resultPath); runnerLog=(Identity $log); mutationSource=(Identity $hostSource)
        expectedFailure=$case.failure; actualFailures=$failures
    }
    Write-Host ($case.id + ': compile=' + $result.compileExit + ' checks=' + $result.checks +
        ' failures=' + $result.failures + ' expectedOutcome=' + $valid)
}
$report.status = if (@($report.runs | Where-Object { -not $_.acceptedExpectedOutcome }).Count) {
    'FAIL'
} else { 'PASS_COMPILED_HOST_TICK_GUARD_CONTROLS' }
$report | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host ("HOST_TICK_GATES status=" + $report.status + " out=" + $out)
if ($report.status -eq 'FAIL') { exit 1 }
