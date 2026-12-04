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
$out = Join-Path $OutputRoot ('hn-' + $Label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputRoot = Join-Path $out 'inputs'
if ((Join-Path $inputRoot 'HandshakeProductMembers.cs.identity.json').Length -ge 260) {
    throw 'Legacy Windows path limit exceeded.'
}
New-Item -ItemType Directory -Path $inputRoot | Out-Null
$sources = @('EtgMultiplayerReconnect.cs', 'EtgMultiplayerHostContinuation.cs',
    'EtgMultiplayerVitals.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerMeterWire.cs', 'EtgMultiplayerProjectileWire.cs',
    'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerMod.cs', 'EtgMultiplayerIdentity.cs')
$wireDependencies = @('EtgMultiplayerVitalsEquipmentWire.cs', 'EtgMultiplayerPacketSlice.cs' | Where-Object {
    Test-Path -LiteralPath (Join-Path $SourceDirectory $_)
})
$sources += $wireDependencies
$manifest = @()
foreach ($name in $sources + @('RecoveryHandshakeTests.cs', 'test_recovery_handshake.ps1')) {
    $original = if ($name -in $sources) { Join-Path $SourceDirectory $name } else { Join-Path $PSScriptRoot $name }
    $snapshot = Join-Path $inputRoot $name
    Copy-Item -LiteralPath $original -Destination $snapshot
    $manifest += [ordered]@{ original = $original; snapshot = $snapshot }
}
$extractor = Join-Path $project 'tools\extract_product_members.ps1'
$extractorSnapshot = Join-Path $inputRoot 'extract_product_members.ps1'
Copy-Item -LiteralPath $extractor -Destination $extractorSnapshot
$manifest += [ordered]@{ original = $extractor; snapshot = $extractorSnapshot }
$manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$projected = Join-Path $inputRoot 'HandshakeProductMembers.cs'
& $extractor -Source $inputRoot -Out $projected -Members @{
    'EtgMultiplayerMod.cs' = @('Magic')
    'EtgMultiplayerIdentity.cs' = @('ProtocolRevision')
    'EtgMultiplayerReconnect.cs' = @('MsgRecoveryHandshake', 'RecoveryHandshakeSize',
        '?RecoveryHandshakeNonceOffset', '?ClientRecoveryHandshake', '?clientRecoveryHandshake',
        '?pendingRecoveryHandshakePacket', '?pendingRecoveryHandshakePeer',
        '?RecoveryHandshakeOwnerReady', '?ClientRecoveryHandshakeCurrent', '?SendClientRecoveryHandshake',
        '?ClientRecoveryHandshakeMatches', 'BuildRecoveryHandshake', 'HandleRecoveryHandshake', '?TickPendingRecoveryHandshake',
        'TickClientRecovery', 'ResetCurrentClientForReconnect')
    'EtgMultiplayerHostContinuation.cs' = @('TickClientHostContinuation', 'ResetClientHostContinuation')
    'EtgMultiplayerVitals.cs' = @('VitalsCoreSize', 'RecoveryHandshakeVitalsOffset', 'RecoveryHandshakeTailOffset',
        'PlayerVitals', 'WriteVitalsCoreRecord', 'WriteVitalsCore', 'ReadVitalsCoreRecord', 'ReadVitalsCore')
}
$hasNonce = [IO.File]::ReadAllText((Join-Path $inputRoot 'EtgMultiplayerReconnect.cs')).Contains('class ClientRecoveryHandshake')
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'RecoveryHandshakeTests.exe'
$compiled = @($projected) + @((@('EtgMultiplayerProtocol.cs', 'EtgMultiplayerMeterWire.cs', 'EtgMultiplayerProjectileWire.cs',
    'EtgMultiplayerReliableStream.cs', 'RecoveryHandshakeTests.cs') + $wireDependencies) |
    ForEach-Object { Join-Path $inputRoot $_ })
$arguments = @('/nologo', '/utf8output', '/langversion:5', "/out:$exe") + $compiled
if ($hasNonce) { $arguments += '/define:RECOVERY_NONCE' }
$result = [ordered]@{
    status = 'INCOMPLETE'; compileCommand = @($compiler) + $arguments; compiler = $compiler
    compiledInputs = @($compiled | ForEach-Object { $_ }); hasNonce = $hasNonce
    nativeUnityExecution = $false; nativeExecution = 'fixture'; admissionExecution = 'fixture'
    journalExecution = 'boundary'; lifecycleExecution = 'boundary'
}
try {
    $compileLog = @(& $compiler @arguments 2>&1 | ForEach-Object { [string]$_ })
    $result.compileExit = $LASTEXITCODE
    $compileLog | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
    $result.compileLog = (Join-Path $out 'compile.log')
    if ($result.compileExit -ne 0) {
        $compileLog | Write-Output
        throw 'Recovery handshake fixture compilation failed.'
    }
    $result.executable = $exe
    $result.testCommand = @($exe)
    $testLog = @(& $exe 2>&1 | ForEach-Object { [string]$_ })
    $result.testExit = $LASTEXITCODE
    $testLog | Set-Content -LiteralPath (Join-Path $out 'tests.log') -Encoding utf8
    $result.testLog = (Join-Path $out 'tests.log')
    $testLog | Write-Output
    $summaries = @($testLog | Where-Object { $_ -match '^RECOVERY-HANDSHAKE checks=(\d+) failures=(\d+) ' })
    if ($summaries.Count -ne 1) { throw 'Missing unique recovery handshake summary.' }
    [void]($summaries[0] -match '^RECOVERY-HANDSHAKE checks=(\d+) failures=(\d+) ')
    $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]
    $result.status = if ($result.testExit -eq 0 -and $result.failures -eq 0) { 'PASS_OFFLINE_NOT_NATIVE' } else { 'COUNTEREXAMPLES' }
}
finally {
    $result | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
    Write-Output "RESULT $out"
}
if ($result.testExit -ne 0) { exit 1 }
