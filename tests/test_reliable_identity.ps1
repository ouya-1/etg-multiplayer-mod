param(
    [string]$SourceDirectory = '',
    [string]$Label = 'current',
    [switch]$Lifecycle,
    [ValidateSet(125, 128, 129, 130, 131)][int]$ExpectedProtocol = 125
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
if ($Label -notmatch '^[a-zA-Z0-9-]+$') { throw 'Invalid label.' }
$project = Split-Path -Parent $PSScriptRoot
$ledger = Join-Path $project 'local\sync-implementation-20261009-084000'
if (-not (Test-Path -LiteralPath (Join-Path $ledger 'before.json'))) { throw 'Missing initialized ledger.' }
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
$out = Join-Path $ledger ("reliable-identity-$Label-" + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
if (Test-Path -LiteralPath $out) { throw "Evidence already exists: $out" }
New-Item -ItemType Directory -Path $out | Out-Null
function Identity($path) {
    $item = Get-Item -LiteralPath $path
    [ordered]@{ path=$item.FullName; size=$item.Length; sha256=(Get-FileHash -LiteralPath $path).Hash }
}
$sources = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerRecoveryReadiness.cs',
    'EtgMultiplayerDeathStreamWire.cs') |
    ForEach-Object { Join-Path $SourceDirectory $_ }
$fixtures = @('ReliableIdentityTests.cs', 'ReliableIdentityCallerTests.cs', 'BlankPayloadTests.cs',
    'R2ContractTests.cs', 'R2LegacyV17Reference.cs') |
    ForEach-Object { Join-Path $PSScriptRoot $_ }
if ($Lifecycle) { $fixtures += Join-Path $PSScriptRoot 'ReliableLifecycleTests.cs' }
$owners = @('EtgMultiplayerBlanks.cs', 'EtgMultiplayerDeathStream.cs') |
    ForEach-Object { Join-Path $SourceDirectory $_ }
$extractor = Join-Path $project 'tools\extract_product_members.ps1'
$inputs = @($sources) + @($fixtures) + @($owners) + @($PSCommandPath, $extractor)
foreach ($path in $inputs) { Copy-Item -LiteralPath $path -Destination $out }
$members = @{
    'EtgMultiplayerBlanks.cs' = @(
        'BlankDatagramSize', 'BlankCapabilityRevisionOffset', 'BlankCapabilityCountOffset', 'BlankCapabilityIdsOffset',
        'BlankFlagSilent', 'BlankFlagBreaksWalls', 'BlankFlagBreaksObjects',
        'BlankFlagRelay', 'BlankAckRejected', 'BlankAckAccepted', 'BlankAckExecuted', 'BlankReasonNone', 'BlankReasonBusy',
        'BlankReasonStale', 'BlankReasonInvalid', 'PendingBlankCapacity', 'BlankRequestsPerConnection',
        'PendingBlankReplay', 'pendingBlankReplays', 'blankStreams', 'BlankNamespace',
        'BlankReceiverFor', 'BlankRelayReceiver', 'NormalizedBlankFloor', 'BlankPayloadHash',
        'HandleBlankUsed', 'HandleBlankRelay')
    'EtgMultiplayerDeathStream.cs' = @(
        'DeathStreamHoldCapacity', 'DeathStreamGapGrace', 'nextDeathConsume', 'deathStreamHold',
        'deathStreamGapSince', 'deathAckDirty', 'deathStreamAccepted', 'deathStreamHeld',
        'DeathStreamNamespace', 'NormalizedDeathFloor', 'DeathStreamReceiver',
        'OfferDeathPacketToStream', 'ConsumeDeathHoldInOrder', 'TickDeathStreamGap')
}
$extracted = Join-Path $out 'ReliableIdentityCallers.cs'
& $extractor -Source $SourceDirectory -Out $extracted -Members $members
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $out 'ReliableIdentityTests.exe'
$compileArgs = @('-nologo', '-langversion:5', '-codepage:65001', '-target:exe', "-out:$exe") +
    @(@($sources) + @($fixtures) | ForEach-Object { Join-Path $out (Split-Path -Leaf $_) }) + @($extracted)
$definitions = @()
if ($Lifecycle) { $definitions += 'RELIABLE_LIFECYCLE' }
if ($ExpectedProtocol -eq 128) { $definitions += 'RELIABLE_PROTOCOL_128' }
if ($ExpectedProtocol -eq 129) { $definitions += 'RELIABLE_PROTOCOL_129' }
if ($ExpectedProtocol -eq 130) { $definitions += 'RELIABLE_PROTOCOL_130' }
if ($ExpectedProtocol -eq 131) { $definitions += 'RELIABLE_PROTOCOL_131' }
if ($definitions.Count) { $compileArgs += '-define:' + ($definitions -join ';') }
$compileLog = Join-Path $out 'compile.log'
$testLog = Join-Path $out 'tests.log'
$result = [ordered]@{
    source=$SourceDirectory; output=$out; gameLaunched=$false; deployed=$false
    expectedProtocol=$ExpectedProtocol
    boundary='Full receiver/protocol/registry/wire plus exact Roslyn blank/death caller members. ACK, native capability lookup and death effect application are explicit stand-ins; no Unity or sockets.'
    inputs=@($inputs | ForEach-Object { Identity $_ }); compiler=(Identity $compiler)
    compileCommand=@($compiler) + $compileArgs; compileExit=$null
    testCommand=@($exe, $out); testExit=$null; artifacts=@()
}
try {
    $log = & $compiler @compileArgs 2>&1
    $result.compileExit = $LASTEXITCODE
    [IO.File]::WriteAllLines($compileLog, @($log | ForEach-Object { [string]$_ }), [Text.UTF8Encoding]::new($false))
    if ($result.compileExit -ne 0) { throw "Compile failed: $compileLog" }
    $log = & $exe $out 2>&1
    $result.testExit = $LASTEXITCODE
    [IO.File]::WriteAllLines($testLog, @($log | ForEach-Object { [string]$_ }), [Text.UTF8Encoding]::new($false))
    $log | Write-Output
} finally {
    $result.artifacts = @(Get-ChildItem -LiteralPath $out -File | Sort-Object Name |
        ForEach-Object { Identity $_.FullName })
    $result | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
    Write-Output "EVIDENCE=$out"
}
if ($result.compileExit -ne 0 -or $result.testExit -ne 0) { exit 1 }
