#requires -Version 7.0
param([string]$OutputDirectory = '', [string]$SourceDirectory = '')
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$source = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path $project 'src' }
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path ([IO.Path]::GetTempPath()) ('goop-transform-' + [guid]::NewGuid().ToString('N')) }
$null = New-Item -ItemType Directory -Path $out
$world = Join-Path $PSScriptRoot 'GoopTransformWorld.cs'
. (Join-Path $PSScriptRoot 'test_goop_cell_capture.ps1') -NativeTransformSource $world
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
$byLeaf = Get-H2UnitIndex $source
$domain = Join-Path $out 'GoopDomain.txt'
$extractor = Join-Path $project 'tools/extract_product_members.ps1'
[IO.File]::WriteAllText($domain, (& $extractor -Source $source -Domain Goop))
$adapter = $byLeaf.get_Item('EtgMultiplayerGoopNativeAdapter.cs')
$nativeTypes = Get-GoopCausalityTypes $source 'EtgMultiplayerGoopNativeAdapter.cs'
$capacity = (Get-GoopCausalityTypes $source 'EtgMultiplayerGoop.cs').Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'GoopJournalCapacity' }
$selection = @{
    Capture = @(
        'GoopCirclePostfix','GoopRingPostfix','GoopLinePostfix','GoopRectPostfix','GoopRemoveCirclePostfix',
        'GoopPrimitivePrefix','GoopTransformPrefix','GoopTransformCirclePrefix','GoopTransformPostfix','GoopTransformLinePostfix',
        'GoopAddPointsPrefix','GoopAddPointsPostfix','GoopAddPositionPrefix','GoopAddPositionPostfix',
        'GoopRemovePositionPrefix','GoopRemovePositionPostfix','GoopForceClearPrefix','GoopForceClearPostfix',
        'GoopIgniteCellPrefix','GoopIgniteCellPostfix','GoopFreezeCellPrefix','GoopFreezeCellPostfix',
        'GoopAddObservationHook','GoopObserveAddCreation','GoopObserveAddRefresh','GoopCausalAddPrefix',
        'GoopRecursiveElectrifyPostfix','GoopObserveHostFlood','GoopReadAddRefresh','GoopPlayerStepAllowed','GoopApplyPlayerStep',
        'GoopRecord','GoopRecordCell','GoopAppend','GoopHostRequestSlots','GoopMinimumLiveTicks','GoopLiveLimit',
        'GoopLiveDatagramsPerFrame','GoopBaselineProactiveSeconds','GoopTransformLifespanSeconds','GoopChargeRepair',
        'GoopTickClock','goopHostTick','GoopTransformWrite','GoopNativeLightToWire','GoopNativeTryReadLight',
        'GoopNativeWrite','GoopNativeRestoreBatch','GoopNativeCollectCells','GoopNativeRemoveCell','ResetGoopFloods',
        'GoopClearBurnsPrefix','goopTransformTiming','QuantizeSeconds')
    Replay = @(
        'ApplyGoopOp','BuildGoopOps','RemainingTicks','HandleGoopOps','DrainReceivedGoopOps','TickGoop',
        'TickGoopWatermark','CreateWatermarkPacket','PublishWatermark','QueueGoopProactiveCutOffer',
        'GoopRecoveryPort','GoopUnresolvedCapacity','Repair','GoopCut','GoopRepairSettled','NoteGoopUnresolved',
        'PublishGoopBaselineCut','RequestGoopBaseline','RequestGoopReplay','NoteGoopDefinitionNeed',
        'NoteGoopHostRequest','StartGoopReplayJob','BuildGoopReplayDatagrams','GoopChargeRepairFor','QueueGoopChargeRepair',
        'goopLiveCoverage','goopLiveBuffers','goopFreeCells','goopLiveFlushPaced','goopHostRequests','goopDefinitionTablesReceived',
        'goopRestoredBurns','goopCellBurns','goopSequence','goopDefinitionTableNeed','goopPrimitiveChanged','goopCutCollecting',
        'goopDefinitionNeedEpisodes','goopExpiredReplaySettled')
    Baseline = @(
        'BeginGoopCutStaging','GoopBaselineCutCollectStep','GoopBaselineCutPrepareStep','GoopBaselineCutEncodeStep',
        'GoopBaselineCutFinalizeStep','GoopBaselineCutHasPendingWork','BuildGoopCutBegin','GoopBeginForSend',
        'GoopBaselineCutSelect','TickGoopBaselineCutImpl','DriveGoopBaselineCutToCompletion','HandleGoopBaselineApplied',
        'BaselineTransfers','baselineTransfers','baselineReceipts','OpenBaselineTransfers','CanOpenBaselineTransfers',
        'HandleGoopBaselineBegin','ProcessGoopChunkNow','ProcessGoopBaselineEndNow','GoopBaselineCommitStep',
        'GoopBaselineManifestSweepStep','GoopBaselineDrainStep','GoopBaselineSweepStep','GoopBaselineCoverStep',
        'GoopBaselineReportStep','GoopWireCellToNative','GoopAgeCountdown','GoopDecodeCountdown','installation',
        'SortCells','BuildChunkRaster','EncodeCellParts','SameCell','BaselineStreamPeer',
        'RememberSentBaselineAggregate','ReleaseSentBaselineAggregate','PruneSentBaselineAggregates')
}
$fixture = Join-Path $PSScriptRoot 'GoopCellCaptureTests.cs'
$projection = Add-CurrentGoopProjection $source $out $fixture $selection $true $true
$fixture = Join-Path $out 'CurrentFixture.cs'
$cases = [IO.File]::ReadAllText($fixture).
    Replace('nativeBodiesExtracted=true','nativeBodiesExtracted=false managedWorld=true').
    Replace('const byte ProtocolRevision = 139;', 'const byte ProtocolRevision = WireProtocol.Revision;').
    Replace('private const int GoopJournalCapacity = 512;', $capacity.ToString()).
    Replace('private sealed class Peer','internal sealed class Peer').
    Replace('goopSourceCauseReplays, goopReplayAgedCells, goopReplayAgedOps;', 'goopSourceCauseReplays, goopReplayAgedOps;').
    Replace('GoopBaselineElapsed()', 'GoopBaselineElapsed(BraveTime.ScaledTimeSinceStartup)').
    Replace('private const int sessionEpoch = 1;', 'private uint sessionEpoch = 1;').
    Replace(', GoopTransferFloor = 1;', ';').
    Replace('host.goopCutFloor = GoopTransferFloor;', 'host.goopCutFloor = host.GoopTransferFloor;').
    Replace('if (host.goopCutStage == GoopCutStagePrepare) host.GoopBaselineCutPrepareStep();',
        'for (int slice=0; slice<Math.Max(1,(host.goopCutTotalCells+127)/128) && host.goopCutStage==GoopCutStagePrepare; slice++) host.GoopBaselineCutPrepareStep();').
    Replace('cells[4].remainingLife == 0 && cells[4].freezeTimer == 0 && cells[4].electrifiedTime == 0',
        'cells[4].remainingLife == GoopWire.TicksPerSecond && cells[4].freezeTimer == GoopWire.TicksPerSecond / 2 && cells[4].electrifiedTime == GoopWire.TicksPerSecond / 2').
    Replace('(cells[4].stateFlags & (GoopCellFlags.Frozen | GoopCellFlags.Electrified)) == 0',
        '(cells[4].stateFlags & (GoopCellFlags.Frozen | GoopCellFlags.Electrified)) == (GoopCellFlags.Frozen | GoopCellFlags.Electrified)').
    Replace('baseline-faded-and-expired-status-cleared', 'baseline-faded-fire-cleared-and-overlapping-holds-active').
    Replace('wrapped.remainingLife == 125', 'wrapped.remainingLife == GoopWire.TicksPerSecond').
    Replace('wrapped.stateFlags == GoopCellFlags.OnFire', 'wrapped.stateFlags == (GoopCellFlags.OnFire | GoopCellFlags.Frozen)').
    Replace('BaselineProducerBurnDeadline();','BaselineProducerBurnDeadline(); CheckTimerExpiry();').
    Replace('private const int myFloor = 1;', 'private const int myFloor = 1; private int hostFloorCounter = 1;').
    Replace('fixtureBroadcasts++; fixtureBroadcast = packet;', 'ObserveTransformPacket(packet);').
    Replace('client.goopRepairPending','client.Repair.Pending').Replace('client.goopBaselineTailPending','client.Repair.TailPending').
    Replace('client.goopRepairReason','client.Repair.Reason')
[IO.File]::WriteAllText($fixture, $cases)
$journal = Get-GoopCausalityTypes $source 'EtgMultiplayerGoopLiveJournal.cs'
$journalPort = (Get-GoopCausalityTypes $source 'EtgMultiplayerGoopCausality.cs').Members | Where-Object { $_.Identifier.ValueText -ceq 'GoopLiveJournalPort' }
$recovery = Get-GoopCausalityTypes $source 'EtgMultiplayerGoopRecovery.cs'
$methods = @('TickGoopWatermark','NoteGoopDefinitionNeed','RequestGoopBaseline','SettleGoopOp','GoopRepairSettled',
    'PublishGoopBaselineCut','NoteGoopUnresolved','MinGoopUnresolved','RequestGoopReplay','GoopCut')
$repair = ($recovery.Members | Where-Object { $_.Identifier.ValueText -cin $methods }) -join "`n"
$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($projection).GetRoot()
foreach ($node in ($root.Members.Members.Members | Sort-Object SpanStart -Descending)) {
    $replacement = switch ($node.Identifier.ValueText) {
        'GoopLiveJournalPolicy' {
            $journal.ToString().Replace('GoopDefinitionCatalog.IndexFor(goopState, ', 'goopState.GoopDefinitionIndexFor(').
                Replace('EtgMultiplayerGoopState','EtgMultiplayerPlugin').Replace('Port port','GoopLiveJournalPort port').Replace('Port.','GoopLiveJournalPort.')
        }
        'GoopLiveJournalPort' { $journalPort.ToString().Replace('EtgMultiplayerGoopState','EtgMultiplayerPlugin') }
        'GoopRecoveryPort' {
            $port = $node.Members | Where-Object { $_.Identifier.ValueText -cin 'GoopRecoveryPort','State','Now','BroadcastWatermark',
                'hostFloorCounter','sessionEpoch','IsClient','sessionStarted','clientGoopBaselineId','ResetGoopFloods' -or
                $_.Declaration.Variables.Identifier.ValueText -cin 'p','GoopUnresolvedCapacity' }
            "private struct GoopRecoveryPort { $($port -join "`n") }"
        }
    }
    if ($replacement) { $projection = $projection.Remove($node.SpanStart,$node.Span.Length).Insert($node.SpanStart,$replacement) }
}
$members = Join-Path $out 'ProductMembers.cs'
$projection += @(
    'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin : GoopRepairWatermarkCore.IPublisher {'
    'private object clientLoadingFloor; private bool pendingStartSeen;'
    'private bool HasManualPeer { get { return manualPeer.id != 0; } }'
    'private readonly Guid wireSessionId = Guid.NewGuid();'
    (Get-GoopCausalityTypes $source 'EtgMultiplayerWorld.cs').Members | Where-Object { $_.Identifier.ValueText -ceq 'IsWorldSessionEnvelopeReady' }
    (Get-GoopCausalityTypes $source 'EtgMultiplayerGoopBaseline.cs').Members | Where-Object { $_.Identifier.ValueText -ceq 'GoopTransferFloor' }
    ($nativeTypes.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'GoopCellComparer' })
    ($nativeTypes.Members | Where-Object { $_.Identifier.ValueText -ceq 'goopReplayAgedCells' })
    (Get-GoopCausalityTypes $source 'EtgMultiplayerGoopBaselineRequestCore.cs').Members | Where-Object { $_.Identifier.ValueText -cne 'goopBaselineRequested' }
    'private static class GoopRecoveryFlow {'
    $repair.Replace('Port port','GoopRecoveryPort port').Replace('Port.', 'GoopRecoveryPort.')
    '} } }'
) -join "`n"
[IO.File]::WriteAllText($members, $projection)
$units = foreach ($part in 'GoopWire','Protocol','ReliableStream','Transport','TransportPolicy','WorkScheduler','BaselineTransfer',
    'GoopBaselineReceiptCore','GoopRepairWatermarkCore','GoopReplayTimingRules','ScopedNativeIterator') {
    $byLeaf.get_Item("EtgMultiplayer$part.cs")
}
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$exe = Join-Path $out 'GoopTransformTests.exe'
$compile = @(& (Join-Path $framework 'csc.exe') /nologo /noconfig /utf8output /langversion:5 /optimize+ /target:exe "/out:$exe" `
    "-r:$framework/System.dll" "-r:$framework/System.Core.dll" '/define:GOOP_OBSERVED_ADD,GOOP_TYPED_ADAPTER,GOOP_TRANSFORM_TIMERS' `
    $units $members $fixture $world (Join-Path $PSScriptRoot '../../fixtures/GoopObservedAddFixture.cs') 2>&1)
if ($LASTEXITCODE -ne 0) { $compile; throw "Plan 255 compile failed: exit=$LASTEXITCODE" }
$result = @(& $exe $domain $adapter --transform-only)
$result
if ($LASTEXITCODE -ne 0 -or !($result -match '^SUMMARY #255 checks=[1-9]\d* failures=0 ') -or !($result -match '^GOOP_SCOPE_ALLOCATIONS ')) {
    throw "Plan 255 failed or incomplete: exit=$LASTEXITCODE"
}
