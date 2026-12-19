param([string]$OutputDirectory = '', [string]$SourceDirectory = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }

# Test the shipping send/apply paths and Harmony callbacks, not a geometry or timer
# reimplementation. The shared #254 harness extracts the product members via Roslyn.
# Bring in only the native entry bodies needed here. Rename their declarations (not
# calls) so the fixture can bracket each real write and coroutine factory as Harmony
# does. Unity scheduling is simulated by advancing the yielded IEnumerator explicitly.
$project = (Join-Path $PSScriptRoot '../../..')
$native = [IO.File]::ReadAllLines((Join-Path $project 'decompiled/DeadlyDeadlyGoopManager.cs'))
function Native-Entry([string]$name, [int]$first, [int]$last, [switch]$Close) {
    $lines = $native[($first - 1)..($last - 1)]
    if (!$lines[0].Contains(" $name(")) { throw "Native signature moved: $name at $first" }
    $lines[0] = $lines[0].Replace(" $name(", " Native$name(")
    # The reference ranges end just inside the last line/circle method.
    if ($Close) { $lines += '}' }
    $lines -join [Environment]::NewLine
}

# Exercise the actual receive budget, cut publication and native residual writes.
# Supply these extra members in memory so the shared #254 extractor stays unchanged.
$source = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path $project 'src' }
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
$byLeaf = Get-H2UnitIndex $source
foreach ($assembly in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$assembly.dll")
}
function Receiver-Members([string]$file, [string[]]$names) {
    $code = [IO.File]::ReadAllText($byLeaf.get_Item($file))
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code).GetRoot()
    $plugin = $root.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    foreach ($name in $names) {
        $match = @($plugin.Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($match.Count -ne 1) { throw "Expected one receiver member: $file $name" }
        $match[0].ToFullString()
    }
}

$fixture = @(
    'using System; using System.Collections; using UnityEngine;'
    # Native cell and adapter maps both use this non-boxing key comparer.
    [IO.File]::ReadAllText((Join-Path $project 'decompiled/IntVector2EqualityComparer.cs'))
    'public partial class DeadlyDeadlyGoopManager {'
    'private uint m_lastElecSemaphore;'
    # One LateUpdate lifetime step. Skip VFX and audio, but use the game's actual
    # fade/expiry comparisons, including the zero-at-entry removal branch.
    'public void NativeLifetimeStep(IntVector2 goopedPosition, float num) {'
    'var goopPositionData = m_goopedCells[goopedPosition];'
    'var m_removalPositions = new List<IntVector2>(); bool flag2 = false;'
    'do {'
    $native[(1193 - 1)..(1196 - 1)]
    $native[(1209 - 1)..(1254 - 1)]
    '}' # close the native IsElectrified block before particle handling
    $native[(1383 - 1)..(1387 - 1)]
    '} while (false); RemoveGoopedPosition(m_removalPositions); }'
    Native-Entry IgniteGoopLine 335 342
    Native-Entry ElectrifyGoopLine 360 367
    Native-Entry FreezeGoopLine 369 375 -Close
    Native-Entry ElectrifyCell 643 654
    Native-Entry HandleRecursiveElectrification 656 692
    Native-Entry FreezeCell 694 702
    Native-Entry ElectrifyGoopCircle 704 734
    Native-Entry FreezeGoopCircle 736 759
    Native-Entry IgniteCell 761 773
    Native-Entry IgniteGoopCircle 775 795 -Close
    Native-Entry AddGoopCircle 2099 2126
    Native-Entry AddGoopRing 2128 2156
    Native-Entry AddGoopLine 2183 2244
    Native-Entry AddGoopRect 2282 2296
    '}'
    'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
    $requestFile = $byLeaf.get_Item('EtgMultiplayerGoopBaselineRequestCore.cs')
    $requestType = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($requestFile)).GetRoot().Members[0].Members[0]
    foreach ($member in $requestType.Members) { $member.ToString() }
    'private EtgMultiplayerPlugin goopState { get { return this; } }'
    Receiver-Members 'EtgMultiplayerGoop.cs' @(
        'GoopHostRequestWork', 'goopHostRequests', 'goopHostRequestQueued', 'goopFreshBaselineThrottled',
        'NoteGoopHostRequest', 'ConsumeGoopHostRequest', 'goopUncoverableReroutes', 'goopExpiredReplayMarkers',
        'StartGoopReplayJob', 'BuildGoopReplayDatagrams', 'FinishGoopReplayJob', 'GoopResendJobSlotOwned',
        'goopReplayJobActive', 'goopReplayJobSlot', 'goopReplayJobPeer', 'goopReplayJobIncarnation',
        'goopReplayJobFloor', 'goopReplayJobCut', 'goopReplayJobValid', 'goopReplayJobIndex', 'goopReplayJobs',
        'goopResendQueue', 'goopSequence', 'TickGoop', 'goopSelfTestFrame', 'goopBatchSent', 'goopLiveFlushPaced',
        'goopBaselineProactiveAt', 'goopBaselineProactiveOffers', 'GoopBaselineProactiveSeconds', 'GoopLiveDatagramsPerFrame',
        'GoopReceiveOpsPerFrame', 'PendingGoopOp', 'pendingGoopOps', 'DrainReceivedGoopOps',
        'HandleGoopOps', 'receivedGoopOps', 'appliedGoopSequence', 'hasAppliedGoopSequence', 'goopStaleDatagramDrops',
        'LogGoopOpsAreaOutOfRange', 'goopOpsAreaOutOfRangeLogs', 'MaxGoopOpsAreaOutOfRangeLogs',
        'goopRestoredBurnId', 'goopRestoredBurns', 'goopBaselineUnknownLogged',
        'goopGapDetected', 'GoopUnresolvedCapacity', 'goopCellRecvAdd', 'goopOpsReceived', 'goopOpApplyFaults',
        'PublishGoopBaselineCut', 'goopBaselineTailPending',
        'goopTransformBaselineCut', 'goopCellBurns', 'GoopClearBurnsPrefix',
        'goopRepairNoProgress', 'goopRepairSnapshotWait', 'goopRepairPending', 'goopRepairReason',
        'RequestGoopBaseline', 'RequestGoopReplay', 'NoteGoopUnresolved', 'goopUnresolvedDropped',
        'MinGoopUnresolved', 'GoopCut', 'GoopRepairSettled', 'SettleGoopOp', 'goopExpiredReplaySettled',
        'goopDefinitionTablesReceived', 'goopRepairStalls',
        'NoteGoopDefinitionNeed', 'goopDefinitionTableNeed', 'goopDefinitionNeedAt', 'goopDefinitionNeedEpisodes')
    # Exercise the actual staged producer through chunk encoding and Begin creation.
    # The fixture supplies the room, floor and catalog, not a replacement clock.
    Receiver-Members 'EtgMultiplayerGoopBaseline.cs' @(
        'BeginGoopCutStaging', 'GoopBaselineCutCollectStep', 'FinishGoopCutManagerRead',
        'ResetGoopCutManagerStaging', 'GoopBaselineCutPrepareStep', 'GoopBaselineCutManagersConsistent',
        'GoopManagersMatchRegistry', 'GoopBaselineCutManagerList', 'GoopBaselineCutEncodeStep',
        'BuildGoopCutBegin', 'GoopBeginForSend', 'GoopCutSample', 'GoopBaselineCutHasPendingWork',
        'NoteGoopUnjournaledMutation', 'GoopBaselinePinTag', 'GoopBaselinePin',
        'GoopCutStageCollect', 'GoopCutStagePrepare', 'GoopCutStageEncode', 'GoopCutStageFinalize',
        'GoopCutSoftBudgetMs', 'GoopCutCollectBatchCells', 'GoopCutManagerReadRetries', 'GoopCutJobRestarts',
        'goopCutGlobalClearWatermark', 'goopCutStagingRestarts', 'NoteGoopCutManagerMutation',
        'goopCutHasTimers', 'goopBaselineLastSnapshotTick',
        'GoopBaselineMaxCells', 'GoopBaselineChunkCells', 'GoopBaselinePartPayload',
        'GoopBaselineChunkKeyBias', 'GoopBaselineChunkKeyMask', 'GoopBaselineChunkKey', 'GoopBaselineChunkKeyParts',
        'SortCells', 'BuildChunkRaster', 'EncodeCellParts', 'SameCell', 'GoopWireCellToNative',
        'goopBaselineRasterScratch', 'goopBaselineRasterDefinitions', 'goopBaselinePartCellCounts',
        'goopBaselineCutManagers', 'goopBaselineCutManagerFloor', 'goopBaselineCutManagerAllGoops',
        'goopCutId', 'goopCutFloor', 'goopCutDefFingerprint', 'goopCutOpCut', 'goopCutSnapshotTick',
        'goopCutAllGoops', 'goopCutManagers', 'goopCutManagerIndex', 'goopCutManagerKeys',
        'goopCutManagerKeyIndex', 'goopCutManagerCurrentWm', 'goopCutManagerReadDone', 'goopCutManagerWmStart',
        'goopCutManagerRetries', 'goopCutManagerCells', 'goopCutManagerPositions', 'goopCutManagerChunkKeys',
        'goopCutManagerRevision', 'goopCutChunks', 'goopCutChunkCells', 'goopCutChunkPositions', 'goopCutTotalCells',
        'goopCutOrder', 'goopCutOrderIndex', 'goopCutHashes', 'goopCutDatagrams', 'goopCutDecodedCells',
        'goopCutEncodedBytes', 'goopCutCollectMs', 'goopCutJobs', 'goopCutRetryAbandons')
    # Exercise real selection, the served window, per-peer transfer credit and receipts.
    Receiver-Members 'EtgMultiplayerGoopBaseline.cs' @(
        'GoopBaselineCutSelect', 'StartGoopCutJob', 'TickGoopBaselineCutImpl', 'DriveGoopBaselineCutToCompletion',
        'GoopBaselineCutFinalizeStep', 'GoopBaselineCutJournalCovers', 'ClearGoopCutJobState', 'AbandonGoopBaselineCut',
        'GoopCutStarvationMs', 'GoopCutHardBudgetMs', 'goopCutWaitingSince', 'goopCutFrames', 'goopCutAbandons',
        'goopCutRequesterSlot', 'goopCutRequesterPeer', 'goopCutRequesterIncarnation', 'goopCutFresh',
        'GoopBaselineServedWindowSeconds', 'goopBaselineServedAt', 'GoopBaselineReserveSeconds', 'goopBaselineReserves',
        'goopBaselineLastDatagrams', 'goopBaselineLastId', 'goopBaselineLastFloor', 'goopBaselineLastAt',
        'goopBaselineLastSequence', 'hostGoopBaselineId', 'goopBaselineWindowRefused', 'goopBaselineTransfersRefused',
        'goopBaselinesSent', 'goopBaselineChunksSent', 'goopBaselineCutFresh', 'goopBaselineCutPeakMs',
        'BaselineTransfers', 'baselineTransfers', 'BaselineStreamPeer', 'OpenBaselineTransfers', 'CanOpenBaselineTransfers',
        'NoteGoopChargeTransfer', 'HandleGoopBaselineApplied', 'RememberSentBaselineAggregate',
        'PruneSentBaselineAggregates', 'ReleaseSentBaselineAggregate', 'goopBaselineSentAggregates',
        'goopBaselineSentOrder', 'GoopBaselineSentHistory', 'goopBaselineRetiredReports', 'goopBaselineInstalledCells',
        'goopBaselineRefusedReports', 'goopBaselineVerifiedReports', 'goopBaselineLastAppliedHash',
        'goopBaselineLastAppliedCells', 'goopBaselineLastAppliedSlot', 'goopBaselineLastAppliedFloor')
    # Exercise aggregate-checked chunk revisions and the real multi-batch installer,
    # through its coverage decision and Applied report (transport is a stub).
    Receiver-Members 'EtgMultiplayerGoopBaseline.cs' @(
        'HandleGoopBaselineBegin', 'clientGoopBaselineId', 'clientGoopBaselineSnapshotTick', 'clientGoopBaselineNewestId',
        'clientGoopBaselineSampleAt', 'GoopBaselineElapsed', 'GoopAgeCountdown',
        'GoopBaselineClaimDeadline', 'GoopDecodeCountdown',
        'clientGoopBaselineOpCut', 'clientGoopBaselineChunks', 'clientGoopBaselineDecodedCells',
        'clientGoopBaselineReceivedCells', 'clientGoopBaselineHash', 'clientGoopBaselineFloor',
        'clientGoopBaselineAt', 'goopBaselineProgressAt', 'GoopBaselineChunk', 'clientGoopBaselineParts',
        'clientGoopBaselineVerifiedIds', 'goopBaselineRepeatsIgnored', 'goopBaselineStaleDrops',
        'goopBaselineBackpressureRejects', 'goopBaselineKeep', 'goopBaselineKeepForId',
        'GoopBaselineInstallCellsPerFrame', 'goopBaselineInstallStallLogged', 'clientGoopBaselinePhase',
        'GoopBaselinePhaseIdle', 'GoopBaselinePhaseAwaitingParts', 'GoopBaselinePhaseAwaitingEnd',
        'GoopBaselinePhaseInstalling', 'GoopBaselinePhaseCommitting')
    Receiver-Members 'EtgMultiplayerGoopBaseline.cs' @(
        'ReadGoopBaselineId', 'ProcessGoopChunkNow', 'ProcessGoopBaselineEndNow', 'GoopBaselineChunkReady',
        'GoopBaselineAllChunksReady', 'AbandonGoopBaselineAssembly', 'MarkGoopBaselineVerified',
        'goopBaselineFloorBarrier', 'goopBaselineChunksReceived', 'goopBaselineMissingChunks',
        'goopChunkPartCountMismatch', 'goopChunkPartIndexReject', 'goopChunkDuplicateParts', 'goopChunkGuardSample',
        'GoopBaselineBeginCommit', 'GoopBaselineCommitStep', 'GoopBaselineCompleteCommit', 'GoopBaselineBudgetMath',
        'GoopBaselineManifestSweepStep', 'GoopBaselineManifestSweepNextManager', 'GoopBaselineDrainStep',
        'GoopBaselineSweepStep', 'GoopBaselineSweepComplete', 'GoopBaselineCoverStep', 'GoopBaselineReportStep',
        'GoopBaselineStageIdle', 'GoopBaselineStageCommit', 'GoopBaselineStageManifestSweep', 'GoopBaselineStageDrain',
        'GoopBaselineStageSweep', 'GoopBaselineStageCover', 'GoopBaselineStageReport', 'goopBaselineInstallStage',
        'GoopBaselineCommitCellsPerStep', 'GoopBaselineCommitBudgetCheckCells', 'GoopBaselineCommitUnitBudgetMs',
        'GoopBaselineManifestSweepKeysPerStep', 'GoopBaselineManifestSweepRemovesPerStep', 'GoopBaselineInstallBatchCells',
        'GoopBaselineSweepKeysPerStep', 'GoopBaselineSweepRemovesPerStep', 'GoopBaselineCoverageReadsPerStep',
        'GoopBaselineRemovalSampleLogs', 'GoopBaselineExpiryMarginSeconds', 'goopBaselineInstallTickStarted',
        'goopBaselineInstallYield', 'goopBaselineCommitChunks', 'goopBaselineCommitChunkIndex', 'goopBaselineCommitPartIndex',
        'goopBaselineCommitCellIndex', 'goopBaselineCommitRasterIndex', 'goopBaselineCommitAggregate',
        'goopBaselineCommitDecodedCells', 'goopBaselineCommitClaimed', 'goopBaselineCommitConverted',
        'goopBaselineCommitDropped', 'goopBaselineInstallDropLogged', 'goopBaselineManifestSweepIndex',
        'goopBaselineManifestSweepManager', 'goopBaselineManifestSweepKeys', 'goopBaselineManifestSweepKeyIndex',
        'goopBaselineManifestSweepKeysScanned', 'goopBaselineManifestSweepRemoved', 'goopBaselineManifestSweepFailures',
        'GoopDefinitionByIndexForClaim', 'GoopManagerForClaim', 'goopBaselineClaimDefinitions',
        'goopBaselineClaimDefinitionValid', 'goopBaselineClaimManagers', 'goopBaselineClaimDefinitionTables',
        'goopBaselineClaim', 'goopBaselineClaimId', 'goopBaselineClaimWanted', 'goopBaselineClaimCovered',
        'goopBaselineClaimAcceptedExpired', 'goopBaselineClaimAcceptedRemoved', 'goopBaselineClaimUnexplained',
        'goopBaselineClaimRemovalsLogged', 'goopBaselineClaimRemovalCapExceeded', 'goopBaselineClaimTicks',
        'goopBaselineClaimFirstWriteAt', 'goopBaselineClaimLastWriteAt', 'goopBaselineClaimRefused',
        'goopBaselineClaimManagerMissing', 'goopBaselineClaimHoleSample', 'goopBaselineClaimPeakMs',
        'GoopInstallQueued', 'CompactGoopInstallQueue', 'EnqueueGoopInstall', 'DropSupersededGoopInstall',
        'goopBaselineInstall', 'goopBaselineInstallHead', 'goopBaselineInstallBaseline', 'goopBaselineInstallPeak',
        'goopBaselineInstallSuperseded', 'goopBaselineInstallDrainPeak', 'goopBaselineSupersededLogged',
        'goopBaselineKeepCells', 'clientGoopBaselineInstallId', 'clientGoopBaselineInstallExpected',
        'clientGoopBaselineInstallSeen', 'clientGoopBaselineInstallWritten', 'clientGoopBaselineInstallDropped',
        'clientGoopBaselineInstallWanted', 'clientGoopBaselineInstallCovered', 'goopBaselineInstallTimeouts',
        'ResetGoopBaselineInstallLedger', 'goopBaselineTickBatches', 'goopBaselineTickDrainCells',
        'goopBaselineVerifyCells', 'goopBaselineVerifyEmptyBatches', 'goopBaselineVerifySample',
        'goopBaselineSweepManagers', 'goopBaselineSweepManagerIndex', 'goopBaselineSweepCurrent',
        'goopBaselineSweepKeyList', 'goopBaselineSweepKeyIndex', 'goopBaselineSweepKeys', 'goopBaselineSweepRemoves',
        'goopBaselineSweepMapPeak', 'goopBaselineFinalCells', 'goopBaselineFinalEmpty', 'goopBaselineFinalSample',
        'goopBaselineCoverManagers', 'goopBaselineCoverManagerIndex', 'goopBaselineCoverCells',
        'goopBaselineCoverCellIndex', 'goopBaselineCoverReads', 'goopBaselineAcceptedExpiredTotal',
        'goopBaselineAcceptedRemovedTotal', 'goopBaselineExpiryWindowMax')
    Receiver-Members 'EtgMultiplayerGoopNativeAdapter.cs' @(
        'GoopCellComparer', 'GoopNativeCell', 'GoopNativeWrite', 'GoopNativeLightToWire', 'QuantizeSeconds',
        'GoopReplayCellRemove', 'GoopReplayCellForceClear')
    '} }'
) -join [Environment]::NewLine

& (Join-Path $PSScriptRoot 'test_goop_cell_capture.ps1') -SourceDirectory $SourceDirectory `
    -OutputDirectory $OutputDirectory -NativeTransformSource $fixture
if ($LASTEXITCODE -ne 0) { throw "Plan 255 failed: exit=$LASTEXITCODE" }
