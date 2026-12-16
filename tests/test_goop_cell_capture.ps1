param([switch]$ExpectCurrentFailure, [string]$SourceDirectory = '', [string]$OutputDirectory = '',
    [switch]$CaptureOnly, [string]$NativeTransformSource = '')
# #254 per-cell goop capture suite: wire kinds 11-14, the four native capture hooks and their
# suppression matrix, the lifetime/journal invariant, the receiver's replay entries and the
# definition-free force-clear apply path.
#
# The product members under test are extracted verbatim from EtgMultiplayerGoop.cs by
# tools/extract_product_members.ps1, and EtgMultiplayerGoopWire.cs is compiled directly, so the
# suite validates the shipping bytes rather than a copied validator.  The native entries are
# stand-ins that invoke the product prefix/postfix pair exactly as the Harmony patches do.
#
# The #255 entry point supplies the selected native bodies to exercise real transform
# writes, including per-semaphore coroutine resumes, against this same apply path.
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName, [switch]$Optional) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($Optional -and $found.Count -eq 0) { return $direct }
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path $PSScriptRoot -Parent
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path ([IO.Path]::GetTempPath()) ('goop-cell-capture-' + [guid]::NewGuid().ToString('N')) }
if (Test-Path -LiteralPath $out) { throw 'Output directory already exists' }
New-Item -ItemType Directory -Path $out | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "COMPILER_BINDING: not found: $csc" }
$extractor = Join-Path $project 'tools/extract_product_members.ps1'
$source = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path $project 'src' }
$wire = Resolve-EtgmSrc $source 'EtgMultiplayerGoopWire.cs'
$fixture = Join-Path $PSScriptRoot 'GoopCellCaptureTests.cs'
$members = Join-Path $out 'ProductMembers.cs'
$exe = Join-Path $out 'GoopCellCaptureTests.exe'
$framework = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319"
# The static assertions read these product sources at run time: argv[0] Goop.cs (retry span) and
# argv[1] the native adapter (the four-class done contract).
$productPaths = & $extractor -Source $source -Domain Goop -PathsOnly
# The fixture also checks hook text on disk. Give it the same complete current domain.
$productSource = Join-Path $out 'GoopDomain.txt'
[IO.File]::WriteAllText($productSource, (& $extractor -Source $source -Domain Goop))
$adapterSource = Resolve-EtgmSrc $source 'EtgMultiplayerGoopNativeAdapter.cs'

$memberSelection = @{
    'EtgMultiplayerGoop.cs' = @(
        'GoopPublishAllowed', 'GoopRecord', 'GoopAppend', 'GoopRecordCell',
        'GoopCellAuthorityHost', 'GoopCellCaptureGate', 'GoopPlayerStepAllowed', 'GoopApplyPlayerStep',
        'GoopPrimitivePrefix', 'GoopPrimitiveExit', 'GoopTransformPrefix', 'GoopTransformExit',
        'GoopTransformCirclePrefix', 'goopPrimitiveChanged', 'GoopPrimitiveBurnOutcome', 'goopPrimitiveBurnEvidence',
        'GoopOp', 'goopGlobalClearWatermark', 'goopSuspendedHostFloods', 'goopPublishingFlood', 'GoopObserveHostFlood',
        'goopFloodPool', 'ResetGoopFloods',
        'GoopHostRequestSlots', 'goopDeferredLiveFrom', 'GoopLiveLimit', 'goopFreeCells',
        'goopProactiveCutPending', 'goopProactiveCutAt', 'goopProactiveCutFloor',
        'GoopCellRefreshKey', 'goopCellRefreshSentAt',
        'goopCellRefreshExpiry', 'GoopCellRefreshCooldownSeconds', 'ShouldThrottleGoopCellRefresh',
        'GoopCirclePostfix', 'GoopRingPostfix', 'GoopLinePostfix', 'GoopRectPostfix',
        'GoopRemoveCirclePostfix', 'GoopTransformPostfix', 'GoopTransformLinePostfix', 'GoopTransformKind',
        'GoopAddPointsPrefix', 'GoopAddPointsPostfix', 'GoopAddPositionPrefix', 'GoopAddPositionPostfix',
        'goopTimedRectScope',
        'GoopRemovePositionPrefix', 'GoopRemovePositionPostfix',
        'GoopForceClearPrefix', 'GoopForceClearPostfix', 'GoopIgniteCellPrefix', 'GoopIgniteCellPostfix',
        'ApplyGoopOp', 'IsGoopOpApplied', 'MarkGoopOpApplied', 'GoopAgeReplayedOp',
        'IsGoopTransformKind', 'IsGoopIgniteKind', 'GoopTransformLifespanSeconds', 'GoopAgeTransformOp',
        'GoopTickClock', 'goopClock', 'goopHostTick',
        'GoopTransformTiming', 'GoopTransformFlood', 'goopTransformTiming', 'goopTransformFlood',
        'goopTransformGeneration', 'goopTransformTimerHooksReady', 'GoopRecursiveElectrifyPostfix',
        'GoopFreezeCellPrefix', 'GoopFreezeCellPostfix', 'GoopMinimumLiveTicks', 'RemainingTicks',
        'BuildGoopOps', 'goopOpWireScratch', 'SanitizeGoopFadePeriod', 'IsFiniteGoopCell')
    'EtgMultiplayerGoopBaseline.cs' = @('QueueGoopProactiveCutOffer', 'GoopChargeRepair', 'goopChargeRepairs',
        'GoopChargeRepairFor', 'QueueGoopChargeRepair')
}
if (!$NativeTransformSource) {
    # The transform fixture already extracts these phases for the full installer.
    $memberSelection['EtgMultiplayerGoopBaseline.cs'] += 'clientGoopBaselinePhase', 'GoopBaselinePhaseIdle',
        'GoopBaselinePhaseCommitting', 'GoopBaselinePhaseInstalling'
}
if (Test-Path -LiteralPath (Resolve-EtgmSrc $source 'EtgMultiplayerGoopCausality.cs' -Optional)) {
    $memberSelection['EtgMultiplayerGoopCausality.cs'] = @('goopApplyingOpId', 'goopApplyingCreation',
        'GoopCellCreation', 'goopCellCreations', 'GoopHasNewerCellCreation', 'GoopCausalAddPrefix')
}
$observedAdd = [IO.File]::ReadAllText($productSource).Contains('struct GoopAddObservation')
$typed = [IO.File]::ReadAllText($adapterSource).Contains('goopNativeAdapterReady')
if ($observedAdd) {
    $memberSelection['EtgMultiplayerGoop.cs'] += 'GoopAddObservation', 'goopAddObservation', 'GoopAddObservationHook',
        'GoopObserveAddCreation', 'GoopObserveAddRefresh', 'GoopAddChanged'
    $memberSelection['EtgMultiplayerGoopNativeAdapter.cs'] = @('GoopNativeAddRefresh')
    if ($typed) { $memberSelection['EtgMultiplayerGoopNativeAdapter.cs'] += 'GoopReadAddRefresh' }
}
$memberSelection['EtgMultiplayerGoopNativeAdapter.cs'] += 'GoopTransformWrite', 'GoopNativeCells',
    'GoopNativeLightCell', 'GoopNativeTryReadLight', 'goopNativeReads', 'GoopReplayCellAdd',
    'GoopReplayCellIgnite', 'GoopNativeCellState', 'GoopNativeCellExists', 'MarkGoopCellDirty'
if ($NativeTransformSource) {
    # The receiver drains via the shipping batch adapter (all overloads).
    $memberSelection['EtgMultiplayerGoopNativeAdapter.cs'] += 'GoopNativeRestoreBatch', 'GoopNativeChunkKey',
        'GoopNativeCollectCells', 'GoopNativeRemoveCell', 'goopNativeSweepRemoves', 'goopNativeBlockCells',
        'goopNativeInstalls', 'goopNativeInstallMsPeak', 'goopNativeInstallMsTotal'
}
& $extractor -Source $source -Out $members -Usings @('System.Reflection', 'System.Collections') -Members $memberSelection
if ($typed) {
    $projection = [IO.File]::ReadAllText($members).Replace('private static bool GoopReadAddRefresh(', 'private static bool ReadFixtureGoopRefresh(')
    [IO.File]::WriteAllText($members, $projection)
}
$arguments = @('/nologo', '/noconfig', '/utf8output', '/langversion:5', '/optimize+', '/target:exe',
    "/out:$exe",
    "-r:$framework/System.dll", "-r:$framework/System.Core.dll",
    $wire, $members, $fixture, (Resolve-EtgmSrc $source 'EtgMultiplayerScopedNativeIterator.cs'),
    (Join-Path $PSScriptRoot 'fixtures/GoopObservedAddFixture.cs'))
if ($NativeTransformSource) {
    $native = Join-Path $out 'NativeTransforms.cs'
    [IO.File]::WriteAllText($native, $NativeTransformSource)
    $arguments += '/define:GOOP_TRANSFORM_TIMERS', $native
    # Use the same offline credit ledger as the recovery suite. No sockets or Unity.
    foreach ($component in 'Protocol', 'ReliableStream', 'Transport', 'TransportPolicy', 'WorkScheduler', 'BaselineTransfer') {
        $arguments += Resolve-EtgmSrc $source "EtgMultiplayer$component.cs"
    }
}
if (Test-Path (Resolve-EtgmSrc $source 'EtgMultiplayerGoopReplayTimingRules.cs' -Optional)) {
    $arguments += Resolve-EtgmSrc $source 'EtgMultiplayerGoopReplayTimingRules.cs'
}
if ($observedAdd) { $arguments += '/define:GOOP_OBSERVED_ADD' }
if ($typed) { $arguments += '/define:GOOP_TYPED_ADAPTER' }
if ([IO.File]::ReadAllText($productSource).Contains('goopCellAddFrame')) {
    $arguments += Join-Path $PSScriptRoot 'fixtures/GoopLegacyCellCaptureFields.cs'
}
$compile = @(& $csc $arguments 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
$compile | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
if ($compileExit -ne 0) { $compile | Write-Output; throw "COMPILATION_FAILED: exit=$compileExit" }
$runArguments = @($productSource, $adapterSource)
if ($CaptureOnly) { $runArguments += '--capture-only' }
if ($NativeTransformSource) { $runArguments += '--transform-only' }
$runLines = @(& $exe @runArguments 2>&1)
$runExit = $LASTEXITCODE
$runLines | Set-Content -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
$runLines | ForEach-Object { [Console]::WriteLine($_) }
$result = [ordered]@{
    status = if (($runExit -eq 0) -ne [bool]$ExpectCurrentFailure) { 'PASS' } else { 'FAIL' }
    nativeUnityExecution = $false
    productMembersExtracted = $true
    expectCurrentFailure = [bool]$ExpectCurrentFailure
    compileExit = 0
    runExit = $runExit
    source = @($wire, $productSource, $adapterSource, $fixture, $members, $PSCommandPath, $extractor, $csc) + $productPaths
    command = @($csc) + $arguments
    runCommand = @($exe) + $runArguments
    failures = @($runLines | Where-Object { $_ -match '^FAIL ' }).Count
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "GOOP_CELL_CAPTURE_RESULT $out status=$($result.status) exit=$runExit"
if ($result.status -ne 'PASS') { exit 1 }
exit 0
