using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Capture scopes are per native call, replay cursors per identity and pacing per floor.
        internal sealed class GoopCaptureReplayCore
        {
            private long goopFreshBaselineThrottled;
            private bool goopDeferredPrompt;
            private ulong goopDeferredLiveFrom;
            private bool goopLiveDebtPending;
            private uint goopSequence;
            private uint appliedGoopSequence;
            private bool hasAppliedGoopSequence;
            private bool goopSnapshotRequired;
            private ulong nextGoopOpId = 1UL;
            private int goopBatchSent;
            private uint goopSelfTestFrame;
            private bool applyingNetworkGoop;
            private float goopFlushAt = -1f;
            private long goopExpiredReplayRejects;
            private long goopUnknownDefinitions;
            private long goopInvalidDrops;
            private long goopDefinitionOverflow;
            private long goopBaselineProactiveOffers;
            private float goopBaselineProactiveAt = -1000f;
            private int goopPrimitiveDepth;
            private int goopTransformDepth;
            private int goopAddPointsDepth;
            private int goopAddPositionDepth;
            private int goopForceClearDepth;
            private bool goopRemoveCellPublishable;
            private bool goopForceClearPublishable;
            private bool goopAddPointsAuthority;
            private bool goopDefinitionsDirty;
            private bool goopClientNativeDecayRemoving;
            private GoopOp goopPublishingFlood;
            private bool goopPrimitiveChanged;
            private bool goopTransformChanged;
            private bool goopPrimitiveBurnRefresh;
            private GoopAddObservation goopAddObservation;
            private int goopOpsAreaOutOfRangeLogs;
            private uint goopRestoredBurnId;
            private GoopTransformTiming goopTransformTiming;
            private ulong appliedGoopOpPrefix;
            private byte[] goopDefinitionTableBytes;
            private bool goopDefinitionResendPending;
            private long goopHostRequestStale;
            private long goopHostRequestFloorDrops;
            private bool goopCutCollecting;
            private bool goopProactiveCutPending;
            private ulong goopNextExpectedOpId = 1UL;
            private ulong goopCutApplied;
            private int goopRepairStalls;
            private bool goopDefinitionTableNeed;

            internal long FreshBaselineThrottled { get { return goopFreshBaselineThrottled; } }
            internal bool DeferredPrompt { get { return goopDeferredPrompt; } }
            internal ulong DeferredLiveFrom { get { return goopDeferredLiveFrom; } }
            internal bool LiveDebtPending { get { return goopLiveDebtPending; } }
            internal uint Sequence { get { return goopSequence; } }
            internal bool SnapshotRequired { get { return goopSnapshotRequired; } }
            internal ulong NextGoopOpId { get { return nextGoopOpId; } }
            internal int BatchSent { get { return goopBatchSent; } }
            internal uint SelfTestFrame { get { return goopSelfTestFrame; } }
            internal bool ApplyingNetworkGoop { get { return applyingNetworkGoop; } }
            internal float FlushAt { get { return goopFlushAt; } }
            internal long ExpiredReplayRejects { get { return goopExpiredReplayRejects; } }
            internal long UnknownDefinitions { get { return goopUnknownDefinitions; } }
            internal long InvalidDrops { get { return goopInvalidDrops; } }
            internal long DefinitionOverflow { get { return goopDefinitionOverflow; } }
            internal long BaselineProactiveOffers { get { return goopBaselineProactiveOffers; } }
            internal float BaselineProactiveAt { get { return goopBaselineProactiveAt; } }
            internal int PrimitiveDepth { get { return goopPrimitiveDepth; } }
            internal int TransformDepth { get { return goopTransformDepth; } }
            internal int AddPointsDepth { get { return goopAddPointsDepth; } }
            internal int AddPositionDepth { get { return goopAddPositionDepth; } }
            internal int ForceClearDepth { get { return goopForceClearDepth; } }
            internal bool RemoveCellPublishable { get { return goopRemoveCellPublishable; } }
            internal bool ForceClearPublishable { get { return goopForceClearPublishable; } }
            internal bool AddPointsAuthority { get { return goopAddPointsAuthority; } }
            internal bool DefinitionsDirty { get { return goopDefinitionsDirty; } }
            internal bool ClientNativeDecayRemoving { get { return goopClientNativeDecayRemoving; } }
            internal bool PrimitiveChanged { get { return goopPrimitiveChanged; } }
            internal bool TransformChanged { get { return goopTransformChanged; } }
            internal bool PrimitiveBurnRefresh { get { return goopPrimitiveBurnRefresh; } }
            internal GoopAddObservation AddObservation { get { return goopAddObservation; } }
            internal int OpsAreaOutOfRangeLogs { get { return goopOpsAreaOutOfRangeLogs; } }
            internal uint RestoredBurnId { get { return goopRestoredBurnId; } }
            internal GoopTransformTiming TransformTiming { get { return goopTransformTiming; } }
            internal ulong AppliedGoopOpPrefix { get { return appliedGoopOpPrefix; } }
            internal bool DefinitionResendPending { get { return goopDefinitionResendPending; } }
            internal long HostRequestStale { get { return goopHostRequestStale; } }
            internal long HostRequestFloorDrops { get { return goopHostRequestFloorDrops; } }
            internal bool CutCollecting { get { return goopCutCollecting; } }
            internal bool ProactiveCutPending { get { return goopProactiveCutPending; } }
            internal ulong NextExpectedOpId { get { return goopNextExpectedOpId; } }
            internal ulong CutApplied { get { return goopCutApplied; } }
            internal int RepairStalls { get { return goopRepairStalls; } }
            internal bool DefinitionTableNeed { get { return goopDefinitionTableNeed; } }

            internal void ResetCaptureScopes(EtgMultiplayerGoopState state)
            {
                goopPrimitiveDepth = goopTransformDepth = goopAddPointsDepth = goopAddPositionDepth = goopForceClearDepth = 0;
                goopPrimitiveChanged = goopPrimitiveBurnRefresh = goopTransformChanged = goopAddPointsAuthority = false;
                state.goopPrimitiveBurnEvidence.Clear();
                goopForceClearPublishable = goopRemoveCellPublishable = false;
                goopAddObservation = default(GoopAddObservation);
            }

            internal void ResetOpIds()
            {
                nextGoopOpId = goopNextExpectedOpId = 1UL;
                appliedGoopOpPrefix = goopCutApplied = 0UL;
            }

            internal void ResetWireSequences() { goopSequence = appliedGoopSequence = 0; }
            internal void ForgetLiveSequence() { hasAppliedGoopSequence = false; }
            internal void ResetLiveBatch() { goopBatchSent = 0; goopClientNativeDecayRemoving = false; }
            internal void ResetOfferClock() { goopBaselineProactiveAt = -1000f; }
            internal void RestartSelfTest() { goopSelfTestFrame = 0; }

            internal void ResetFloorReplay()
            {
                goopFlushAt = -1f;
                appliedGoopSequence = 0;
                hasAppliedGoopSequence = false;
                goopSnapshotRequired = false;
                goopDeferredPrompt = false;
            }

            internal void ResetFloods()
            {
                goopPublishingFlood = null;
                goopTransformTiming = default(GoopTransformTiming);
            }

            internal void EnterPrimitive(EtgMultiplayerGoopState state)
            {
                if (goopPrimitiveDepth == 0)
                {
                    goopPrimitiveChanged = goopPrimitiveBurnRefresh = false;
                    state.goopPrimitiveBurnEvidence.Clear();
                }
                goopPrimitiveDepth++;
            }
            internal void ExitPrimitive() { if (goopPrimitiveDepth > 0) goopPrimitiveDepth--; }
            internal void UnwindPrimitive(int depth) { goopPrimitiveDepth = depth; }

            internal void EnterTransform()
            {
                if (goopTransformDepth == 0)
                {
                    goopTransformChanged = false;
                    goopPublishingFlood = null;
                }
                goopTransformDepth++;
            }
            internal void ExitTransform() { if (goopTransformDepth > 0) goopTransformDepth--; }
            internal void UnwindTransform(int depth) { goopTransformDepth = depth; }

            internal System.Collections.IEnumerator ObserveHostFlood(EtgMultiplayerPlugin host,
                DeadlyDeadlyGoopManager manager, System.Collections.IEnumerator native)
            {
                if (goopTransformDepth == 0 || goopPublishingFlood == null) goopPublishingFlood = new GoopOp();
                return host.GoopObserveHostFlood(manager, native, goopPublishingFlood);
            }

            internal GoopOp TakePublication(bool electric)
            {
                GoopOp record = electric && goopPublishingFlood != null ? goopPublishingFlood : new GoopOp();
                if (electric) goopPublishingFlood = null;
                return record;
            }

            internal void EnterAddPoints(EtgMultiplayerPlugin plugin)
            {
                if (goopAddPointsDepth++ == 0) goopAddPointsAuthority = GoopCellCaptureGate(plugin);
            }

            internal void ExitAddPoints()
            {
                if (goopAddPointsDepth > 0 && --goopAddPointsDepth == 0) goopAddPointsAuthority = false;
            }

            internal GoopAddObservation EnterPosition(EtgMultiplayerPlugin plugin)
            {
                goopAddPositionDepth++;
                GoopAddObservation prior = goopAddObservation;
                prior.entered = true;
                goopAddObservation = new GoopAddObservation {
                    active = plugin.goopState.Causality.Creating || GoopCellAuthorityHost(plugin) };
                return prior;
            }

            internal GoopAddObservation RestoreObservation(GoopAddObservation previous)
            {
                GoopAddObservation current = goopAddObservation;
                goopAddObservation = previous;
                return current;
            }
            internal void ExitPosition() { if (goopAddPositionDepth > 0) goopAddPositionDepth--; }

            internal void ObserveRefresh(DeadlyDeadlyGoopManager.GoopPositionData cell, bool hosting)
            {
                if (!goopAddObservation.active) return;
                goopAddObservation.refreshed = cell;
                if (hosting)
                {
                    GoopNativeAddRefresh before;
                    bool known = GoopReadAddRefresh(cell, out before);
                    goopAddObservation.before = before;
                    goopAddObservation.hasBefore = known;
                }
                if (cell != null && cell.IsOnFire) goopAddObservation.priorBurnRemaining = cell.remainingLifespan;
            }

            internal void TrackOwnership(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager,
                IntVector2 cell, bool friendly)
            {
                goopAddObservation.ownershipChanged = plugin.SetFriendlyGoopCell(manager, cell, friendly);
            }

            internal bool EnterForceClear(EtgMultiplayerPlugin plugin)
            {
                goopForceClearDepth++;
                bool allowed = GoopCellCaptureGate(plugin);
                goopForceClearPublishable = false;
                return allowed;
            }

            internal void UnwindForceClear(int depth)
            {
                goopForceClearDepth = depth;
                if (depth == 0) goopForceClearPublishable = false;
            }
            internal void ExitForceClear() { if (goopForceClearDepth > 0) goopForceClearDepth--; }

            internal void BeginTransformReplay(GoopTransformTiming timing) { goopTransformTiming = timing; }
            internal void CountAgedTransform(ulong id)
            {
                if (goopTransformTiming.opId == id) goopTransformTiming.counted = true;
            }
            internal void ExitReplay(bool previous) { applyingNetworkGoop = previous; }
            internal void RestoreReplay(GoopAddObservation add, GoopTransformTiming timing, bool previous)
            {
                goopAddObservation = add;
                goopTransformTiming = timing;
                applyingNetworkGoop = previous;
            }

            internal bool AdmitLiveSequence(uint sequence)
            {
                uint advance = unchecked(sequence - appliedGoopSequence);
                if (hasAppliedGoopSequence && (advance == 0 || advance >= 0x80000000u)) return false;
                appliedGoopSequence = sequence;
                hasAppliedGoopSequence = true;
                return true;
            }

            internal ulong AllocateOpId()
            {
                ulong id = nextGoopOpId++;
                if (nextGoopOpId == 0UL) nextGoopOpId = 1UL;
                return id;
            }

            internal void ObserveReceived(ulong id)
            {
                if (id >= goopNextExpectedOpId) goopNextExpectedOpId = id + 1UL;
            }

            // A high applied id alone cannot cover a gap. Only fold witnessed ids.
            internal void ObserveApplied(ulong id) { if (id > goopCutApplied) goopCutApplied = id; }
            internal void FoldAppliedPrefix(HashSet<ulong> ids)
            {
                while (ids.Remove(appliedGoopOpPrefix + 1UL)) appliedGoopOpPrefix++;
            }
            internal void InstallBaselineCut(ulong cut)
            {
                appliedGoopOpPrefix = cut;
                goopCutApplied = cut;
                goopNextExpectedOpId = cut + 1UL;
            }

            internal void OfferBaseline(float now)
            {
                goopBaselineProactiveAt = now;
                goopBaselineProactiveOffers++;
            }
            internal void DeferLive(ulong id) { goopDeferredLiveFrom = id; }
            internal void RebaseDeferredLive(ulong first, ulong common)
            {
                goopDeferredLiveFrom = Math.Max(first, Math.Max(goopDeferredLiveFrom, common + 1UL));
            }
            internal void ScheduleFlush(float now) { goopFlushAt = now; }
            internal int RetireBatchHead() { return goopBatchSent++; }
            internal void RecordBatchSent(int count) { goopBatchSent += count; }
            internal void RejectExpired(int count) { goopExpiredReplayRejects += count; }
            internal void ClearRestoredBurns() { goopRestoredBurnId = 0; }
            internal void RestoreBurns(uint baseline) { goopRestoredBurnId = baseline; }
            internal void ObserveRepair(bool stalled)
            {
                if (stalled) goopRepairStalls++;
                else goopRepairStalls = 0;
            }

            // The cached datagram is used only by the synchronous transport, never handed out.
            private void PrepareDefinitions(EtgMultiplayerPlugin host)
            {
                if (goopDefinitionTableBytes != null && !goopDefinitionsDirty) return;
                goopDefinitionTableBytes = host.BuildGoopDefinitionTable();
                goopDefinitionsDirty = false;
                host.goopState.goopDefinitionTablesBuilt++;
            }
            internal void BroadcastDefinitions(EtgMultiplayerPlugin host)
            {
                PrepareDefinitions(host);
                host.BroadcastWorldPacket(goopDefinitionTableBytes);
            }
            internal bool SendDefinitions(EtgMultiplayerPlugin host, Peer peer)
            {
                PrepareDefinitions(host);
                if (goopDefinitionTableBytes == null || goopDefinitionTableBytes.Length == 0) return false;
                host.SendWorldPacket(goopDefinitionTableBytes, peer.handle);
                return true;
            }
            internal void DiscardDefinitions()
            {
                goopDefinitionsDirty = false;
                goopDefinitionTableBytes = null;
                goopDefinitionResendPending = false;
            }

            internal void RejectInvalid() { goopInvalidDrops++; }
            internal void RejectRequestFloor() { goopHostRequestFloorDrops++; }
            internal void RejectStaleRequest() { goopHostRequestStale++; }
            internal void ThrottleBaseline() { goopFreshBaselineThrottled++; }
            internal void AdvanceSequence() { goopSequence++; }
            internal void RecordDefinitionOverflow() { goopDefinitionOverflow++; }
            internal void RejectUnknownDefinition() { goopUnknownDefinitions++; }
            internal void RejectExpired() { goopExpiredReplayRejects++; }
            internal void RequestDefinitionResend() { goopDefinitionResendPending = true; }
            internal void ClearDefinitionResend() { goopDefinitionResendPending = false; }
            internal void NoteLiveDebt() { goopLiveDebtPending = true; }
            internal void ClearLiveDebt() { goopLiveDebtPending = false; }
            internal void ResetAreaLogs() { goopOpsAreaOutOfRangeLogs = 0; }
            internal void CountAreaLog() { goopOpsAreaOutOfRangeLogs++; }
            internal void ResetRepairStalls() { goopRepairStalls = 0; }
            internal void ClearDefinitionNeed() { goopDefinitionTableNeed = false; }
            internal void RequireDefinitions() { goopDefinitionTableNeed = true; }
            internal void QueueProactiveCut() { goopProactiveCutPending = true; }
            internal void ClearProactiveCut() { goopProactiveCutPending = false; }
            internal void BeginCut() { goopCutCollecting = true; }
            internal void EndCut() { goopCutCollecting = false; }
            internal void EnterReplay() { applyingNetworkGoop = true; }
            internal void AdvanceDeferredLive() { goopDeferredLiveFrom++; }
            internal void ClearDeferredLive() { goopDeferredLiveFrom = 0; }
            internal void ConsumeFlush() { goopFlushAt = -1f; }
            internal void AdvanceSelfTest() { goopSelfTestFrame++; }
            internal void RestartBatch() { goopBatchSent = 0; }
            internal void InvalidateDefinitions() { goopDefinitionsDirty = true; }
            internal void AcceptDefinitions() { goopDefinitionsDirty = false; }
            internal void CompleteSnapshot() { goopSnapshotRequired = false; }
            internal void RequireSnapshot() { goopSnapshotRequired = true; }
            internal void ClearDeferredPrompt() { goopDeferredPrompt = false; }
            internal void RequestDeferredPrompt() { goopDeferredPrompt = true; }
            internal void BeginDecayRemoval() { goopClientNativeDecayRemoving = true; }
            internal void EndDecayRemoval() { goopClientNativeDecayRemoving = false; }
            internal void NoteTransformChange() { goopTransformChanged = true; }
            internal void ObserveCreation() { goopAddObservation.created = true; }
            internal void NoteReplayHandled() { goopAddObservation.replayHandled = true; }
            internal void NoteReplayBlocked() { goopAddObservation.replayBlocked = true; }
            internal void NoteBurnRefresh() { goopPrimitiveBurnRefresh = true; }
            internal void NotePrimitiveChange() { goopPrimitiveChanged = true; }
            internal void ClearCellRemoval() { goopRemoveCellPublishable = false; }
            internal void PublishCellRemoval() { goopRemoveCellPublishable = true; }
            internal void PublishForceClear() { goopForceClearPublishable = true; }
            internal void ConsumeForceClear() { goopForceClearPublishable = false; }
            internal void BeginCreationReplay() { goopAddObservation = default(GoopAddObservation); }
        }
    }
}
