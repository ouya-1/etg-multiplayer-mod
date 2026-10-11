param(
    [string]$SourceDirectory = '',
    [string]$OutputRoot = '',
    [string]$Label = 'current'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
if ($Label -notmatch '^[A-Za-z0-9-]{1,16}$') { throw 'Invalid evidence label.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (-not $OutputRoot) { $OutputRoot = Join-Path $project 'local' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$OutputRoot = (Resolve-Path -LiteralPath $OutputRoot).Path
$out = Join-Path $OutputRoot ('tc-' + $Label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputRoot = Join-Path $out 'inputs'
if ((Join-Path $inputRoot 'CompletionProductMembers.cs.identity.json').Length -ge 260) {
    throw 'Legacy Windows path limit exceeded.'
}
New-Item -ItemType Directory -Path $inputRoot | Out-Null
function Identity([string]$path) {
    $file = Get-Item -LiteralPath $path
    return [ordered]@{ path = $file.FullName; size = $file.Length; sha256 = (Get-FileHash -LiteralPath $path).Hash }
}
$sources = @('EtgMultiplayerReconnect.cs', 'EtgMultiplayerHostContinuation.cs', 'EtgMultiplayerLifecycle.cs',
    'EtgMultiplayerRecoveryCommit.cs', 'EtgMultiplayerVitals.cs', 'EtgMultiplayerProtocol.cs',
    'EtgMultiplayerMeterWire.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerMod.cs', 'EtgMultiplayerIdentity.cs')
$hasCompletion = Test-Path -LiteralPath (Join-Path $SourceDirectory 'EtgMultiplayerRecoveryCompletion.cs')
if ($hasCompletion) { $sources += 'EtgMultiplayerRecoveryCompletion.cs' }
$manifest = @()
foreach ($name in $sources + @('RecoveryCompletionTests.cs', 'test_recovery_completion.ps1')) {
    $original = if ($name -in $sources) { Join-Path $SourceDirectory $name } else { Join-Path $PSScriptRoot $name }
    $snapshot = Join-Path $inputRoot $name
    Copy-Item -LiteralPath $original -Destination $snapshot
    $manifest += [ordered]@{ original = Identity $original; snapshot = Identity $snapshot }
}
$extractor = Join-Path $project 'tools\extract_product_members.ps1'
$extractorSnapshot = Join-Path $inputRoot 'extract_product_members.ps1'
Copy-Item -LiteralPath $extractor -Destination $extractorSnapshot
$manifest += [ordered]@{ original = Identity $extractor; snapshot = Identity $extractorSnapshot }
$manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$projected = Join-Path $inputRoot 'CompletionProductMembers.cs'
& $extractor -Source $inputRoot -Out $projected -Members @{
    'EtgMultiplayerMod.cs' = @('Magic')
    'EtgMultiplayerIdentity.cs' = @('ProtocolRevision')
    'EtgMultiplayerReconnect.cs' = @('MsgRecoveryHandshake', 'RecoveryHandshakeSize', 'RecoveryInput',
        'RecoveryHandshakeNonceOffset', 'ClientRecoveryHandshake', 'clientRecoveryHandshake',
        'ClientInventoryPreparation', 'ClearClientInventoryPreparation', 'ReleaseRecoveryProtection',
        'RecoveryHandshakeOwnerReady', 'ClientRecoveryHandshakeCurrent', 'SendClientRecoveryHandshake',
        'ClientRecoveryHandshakeMatches', 'BuildRecoveryHandshake', 'HandleRecoveryHandshake',
        'TickClientRecovery', 'ResetCurrentClientForReconnect')
    'EtgMultiplayerHostContinuation.cs' = @('TickClientHostContinuation', 'ResetClientHostContinuation')
    'EtgMultiplayerLifecycle.cs' = @('CoopDownInput', 'CoopResultsInput', 'LifePhaseAlive', 'LifePhaseDowned',
        'LifePhaseRecovering', 'LifeReasonNone', 'LifeProfileNone', 'CoopLife', 'ProtectCoopPlayer',
        'ApplyLocalDowning', 'RestoreCoopPlayer', '?ValidateCoopNative', '?ApplyCoopDowningNative',
        '?RestoreCoopPlayerNative')
    'EtgMultiplayerRecoveryCommit.cs' = @('CopyRecoveryVitals', 'RecoveryVitalsSame')
    'EtgMultiplayerVitals.cs' = @('VitalsCoreSize', 'RecoveryHandshakeVitalsOffset', 'RecoveryHandshakeTailOffset',
        'PlayerVitals', 'WriteVitalsCoreRecord', 'WriteVitalsCore', 'ReadVitalsCoreRecord', 'ReadVitalsCore')
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'RecoveryCompletionTests.exe'
$compiled = @($projected) + @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerMeterWire.cs',
    'EtgMultiplayerReliableStream.cs', 'RecoveryCompletionTests.cs' |
    ForEach-Object { Join-Path $inputRoot $_ })
if ($hasCompletion) { $compiled += Join-Path $inputRoot 'EtgMultiplayerRecoveryCompletion.cs' }
$arguments = @('/nologo', '/utf8output', '/langversion:5', "/out:$exe") + $compiled
if ($hasCompletion) { $arguments += '/define:RECOVERY_COMPLETION' }
$result = [ordered]@{
    status = 'INCOMPLETE'; compileCommand = @($compiler) + $arguments; compiler = Identity $compiler
    compiledInputs = @($compiled | ForEach-Object { Identity $_ }); hasCompletion = $hasCompletion
    nativeUnityExecution = $false; nativeExecution = 'fixture'; admissionExecution = 'fixture'
    journalExecution = 'receipt-boundary'; lifecycleExecution = 'projected-product'; persistenceExecution = 'boundary'
}
try {
    $compileLog = @(& $compiler @arguments 2>&1 | ForEach-Object { [string]$_ })
    $result.compileExit = $LASTEXITCODE
    $compileLog | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
    $result.compileLog = Identity (Join-Path $out 'compile.log')
    if ($result.compileExit -ne 0) {
        $compileLog | Write-Output
        throw 'Recovery completion fixture compilation failed.'
    }
    $result.executable = Identity $exe
    $result.testCommand = @($exe)
    $testLog = @(& $exe 2>&1 | ForEach-Object { [string]$_ })
    $result.testExit = $LASTEXITCODE
    $testLog | Set-Content -LiteralPath (Join-Path $out 'tests.log') -Encoding utf8
    $result.testLog = Identity (Join-Path $out 'tests.log')
    $testLog | Write-Output
    $summaries = @($testLog | Where-Object { $_ -match '^RECOVERY-COMPLETION checks=(\d+) failures=(\d+) ' })
    if ($summaries.Count -ne 1) { throw 'Missing unique recovery completion summary.' }
    [void]($summaries[0] -match '^RECOVERY-COMPLETION checks=(\d+) failures=(\d+) ')
    $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]
    $result.status = if ($result.testExit -eq 0 -and $result.failures -eq 0) { 'PASS_OFFLINE_NOT_NATIVE' } else { 'COUNTEREXAMPLES' }
}
finally {
    $result | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
    Write-Output "RESULT $out"
}
if ($result.testExit -ne 0) { exit 1 }
