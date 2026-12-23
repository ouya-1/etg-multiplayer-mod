using System;
using System.Collections;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // ---- request ------------------------------------------------------
        // ---- #256 host request outbox -------------------------------------------------
        // The receive handler only parses, applies the arrival-time gates and records work here.
        // TickGoopBaselineCut owns the snapshot cut, TickGoopDefinitions owns the cached table
        // broadcast and TickGoopResend owns the replay datagram build, so the receive pump
        // is never held by a snapshot.
        internal struct GoopHostRequestWork
        {
            public Peer peer;
            public int slot;
            public Guid incarnation;
            public ushort floor;
            public uint cut;
            public byte want;
            public bool hasBaseline;
            public bool freshCut;
            public bool hasReplay;
            public float firstAt;
            public float lastAt;
            public int arrivals;
        }

        internal struct GoopRecoveryPort
        {
            private readonly EtgMultiplayerPlugin p;
            internal GoopRecoveryPort(EtgMultiplayerPlugin owner) { p = owner; }
            internal EtgMultiplayerGoopState State { get { return p.goopState; } }
            internal float Now { get { return Time.unscaledTime; } }
            internal bool BlockedFloor { get { return p.currentFloorDescriptor == null || p.clientLoadingFloor != null || p.pendingStartSeen || p.followLoadTimer >= 0f; } }
            internal bool LoadingLevel { get { return GameManager.Instance != null && GameManager.Instance.IsLoadingLevel; } }
            internal void BroadcastWatermark(float now) { p.goopState.Repair.BroadcastWatermark(p, now); }
            internal void Send(byte[] data) { p.SendWorldPacket(data, p.manualPeer); }
            internal SendResult TrySend(byte[] data) { return p.TrySendWorldPacketToPeer(data, p.manualPeer); }
            internal int hostFloorCounter { get { return p.hostFloorCounter; } }
            internal uint sessionEpoch { get { return p.sessionEpoch; } }
            internal bool IsClient { get { return p.IsClient; } }
            internal bool sessionStarted { get { return p.sessionStarted; } }
            internal int myFloor { get { return p.myFloor; } }
            internal uint clientGoopBaselineId { get { return p.clientGoopBaselineId; } }
            internal byte clientGoopBaselinePhase { get { return p.clientGoopBaselinePhase; } }
            internal long goopBaselineShapeRejects { get { return p.goopBaselineShapeRejects; } }
            internal Guid wireSessionId { get { return p.wireSessionId; } }
            internal long goopDigestCells { get { return p.goopDigestCells; } }
            internal uint goopDigestSum { get { return p.goopDigestSum; } }
            internal long goopDigestRawCells { get { return p.goopDigestRawCells; } }
            internal uint goopDigestRawSum { get { return p.goopDigestRawSum; } }
            internal long goopDigestManagers { get { return p.goopDigestManagers; } }
            internal int goopDigestSampleCount { get { return p.goopDigestSampleCount; } }
            internal const byte GoopBaselinePhaseInstalling = EtgMultiplayerPlugin.GoopBaselinePhaseInstalling;
            internal const byte GoopBaselinePhaseCommitting = EtgMultiplayerPlugin.GoopBaselinePhaseCommitting;
            internal const byte GoopBaselinePhaseIdle = EtgMultiplayerPlugin.GoopBaselinePhaseIdle;
            internal const float GoopBaselineRepeatSeconds = EtgMultiplayerPlugin.GoopBaselineRepeatSeconds;
            internal const int GoopUnresolvedCapacity = EtgMultiplayerPlugin.GoopUnresolvedCapacity;
            internal const int GoopRepairAskPerIdCap = EtgMultiplayerPlugin.GoopRepairAskPerIdCap;
            internal const int GoopRepairStallLimit = EtgMultiplayerPlugin.GoopRepairStallLimit;
            internal const byte ProtocolRevision = EtgMultiplayerPlugin.ProtocolRevision;
            internal void ResetGoopFloods() { p.ResetGoopFloods(); }
            internal void TickGoopBaselineWatchdog() { p.TickGoopBaselineWatchdog(); }
            internal void DescribeGoopCellDigest() { p.DescribeGoopCellDigest(); }
            internal void LogBoth(string message) { p.LogBoth(message); }
        }

        private void TickGoopWatermark()
        {
            GoopRecoveryFlow.TickGoopWatermark(new GoopRecoveryPort(this));
        }

        private void HandleGoopWatermark(byte[] packet)
        {
            GoopRecoveryFlow.HandleGoopWatermark(new GoopRecoveryPort(this), packet);
        }

        private void NoteGoopDefinitionNeed()
        {
            GoopRecoveryFlow.NoteGoopDefinitionNeed(new GoopRecoveryPort(this));
        }

        private byte GoopDefinitionWant()
        {
            return GoopRecoveryFlow.GoopDefinitionWant(new GoopRecoveryPort(this));
        }

        private void TickGoopRequest()
        {
            GoopRecoveryFlow.TickGoopRequest(new GoopRecoveryPort(this));
        }

        private bool GoopBaselineWantAllowed(float now)
        {
            return GoopRecoveryFlow.GoopBaselineWantAllowed(new GoopRecoveryPort(this), now);
        }

        private void RequestGoopBaseline(string reason)
        {
            GoopRecoveryFlow.RequestGoopBaseline(new GoopRecoveryPort(this), reason);
        }

        private void SettleGoopOp(ulong opId)
        {
            GoopRecoveryFlow.SettleGoopOp(new GoopRecoveryPort(this), opId);
        }

        private void GoopRepairSettled()
        {
            GoopRecoveryFlow.GoopRepairSettled(new GoopRecoveryPort(this));
        }

        private void PublishGoopBaselineCut(ulong opCut)
        {
            GoopRecoveryFlow.PublishGoopBaselineCut(new GoopRecoveryPort(this), opCut);
        }

        private void NoteGoopUnresolved(ulong opId, bool stamped)
        {
            GoopRecoveryFlow.NoteGoopUnresolved(new GoopRecoveryPort(this), opId, stamped);
        }

        private ulong MinGoopUnresolved()
        {
            return GoopRecoveryFlow.MinGoopUnresolved(new GoopRecoveryPort(this));
        }

        private void RequestGoopReplay(string reason)
        {
            GoopRecoveryFlow.RequestGoopReplay(new GoopRecoveryPort(this), reason);
        }

        private uint GoopResidualWireToken()
        {
            return GoopRecoveryFlow.GoopResidualWireToken(new GoopRecoveryPort(this));
        }

        private void LogGoopConvergenceCheckpoint(string stage, int floor)
        {
            GoopRecoveryFlow.LogGoopConvergenceCheckpoint(new GoopRecoveryPort(this), stage, floor);
        }

        private void CheckGoopRepairResidual()
        {
            GoopRecoveryFlow.CheckGoopRepairResidual(new GoopRecoveryPort(this));
        }

        private void TickGoopRepair()
        {
            GoopRecoveryFlow.TickGoopRepair(new GoopRecoveryPort(this));
        }

        private uint GoopCut()
        {
            return GoopRecoveryFlow.GoopCut(new GoopRecoveryPort(this));
        }

        // Capture owns the nested scopes and definition cache. These calls retain the
        // plugin's existing native gates, counters and synchronous world transport.
        internal static bool CanCaptureGoopCell(EtgMultiplayerPlugin plugin)
        {
            return GoopCellCaptureGate(plugin);
        }

        internal bool ShouldObserveGoopPosition()
        {
            return goopState.Causality.Creating || GoopCellAuthorityHost(this);
        }

        internal static bool TryReadGoopCaptureRefresh(DeadlyDeadlyGoopManager.GoopPositionData cell,
            out GoopNativeAddRefresh before)
        {
            return GoopReadAddRefresh(cell, out before);
        }

        internal bool SetGoopCaptureCellOwner(DeadlyDeadlyGoopManager manager, IntVector2 cell, bool friendly)
        {
            return SetFriendlyGoopCell(manager, cell, friendly);
        }

        internal IEnumerator ObserveGoopCaptureFlood(DeadlyDeadlyGoopManager manager, IEnumerator native, GoopOp owner)
        {
            return GoopObserveHostFlood(manager, native, owner);
        }

        internal byte[] BuildGoopCaptureDefinitions() { return BuildGoopDefinitionTable(); }
        internal void NoteGoopCaptureDefinitionsBuilt() { goopState.goopDefinitionTablesBuilt++; }
        internal void BroadcastGoopCaptureDefinitions(byte[] packet) { BroadcastWorldPacket(packet); }
        internal void SendGoopCaptureDefinitions(byte[] packet, Peer peer) { SendWorldPacket(packet, peer.handle); }

        // ---- client replay ----

        private static void LogGoopOpsAreaOutOfRange(string source, byte kind, ulong opId, float ax, float ay, int length)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.goopState.Capture.OpsAreaOutOfRangeLogs >= MaxGoopOpsAreaOutOfRangeLogs) return;
            plugin.goopState.Capture.CountAreaLog();
            plugin.LogBoth("Goop ops AreaOutOfRange: source=" + source + " kind=" + kind
                + " opId=" + opId + " ax=" + ax.ToString("G9", System.Globalization.CultureInfo.InvariantCulture)
                + " ay=" + ay.ToString("G9", System.Globalization.CultureInfo.InvariantCulture)
                + " len=" + length);
        }

        private void HandleGoopOps(byte[] packet)
        {
            if (!IsClient) return;
            uint sequence;
            GoopWireError error;
            if (!GoopWire.TryReadOpsInto(packet, ProtocolRevision, null, goopState.receivedGoopOps, out sequence, out error))
            {
                int packetLen = packet == null ? 0 : packet.Length;
                goopState.Capture.RejectInvalid();
                if (error == GoopWireError.AreaOutOfRange)
                {
                    GoopWireError diagError;
                    byte failedKind;
                    ulong failedOpId;
                    float failedAx, failedAy;
                    GoopWire.ValidateOpsRange(packet, 0, packetLen, ProtocolRevision, null,
                        out diagError, out failedKind, out failedOpId, out failedAx, out failedAy);
                    LogGoopOpsAreaOutOfRange("handler", failedKind, failedOpId, failedAx, failedAy, packetLen);
                }
                else if (goopState.Capture.InvalidDrops <= 3)
                    LogBoth("Goop ops refused: " + error + " (len=" + packetLen + ")");
                return;
            }
            // The staleness filter is per stream.  A replay datagram is numbered from the same counter
            // as a live one and is drained two per frame, so a live flush - sent the moment it is
            // produced - routinely overtakes the replay that carries an older sequence.  Dropping the
            // whole replay as "old" is how the settle bands and the journal resends were silently
            // discarded (measured on the boss floor: `sk1700` markers sent, `exp473` settled,
            // `dup1316`), which is why the cut crawled to 59 instead of jumping to the journal's
            // boundary on the first answer.  What makes a replay safe is the per-op id, not the
            // sequence, so the check stays only for live traffic, where reordering is the thing it
            // protects against.
            bool replay = packet.Length > GoopWire.OpsFlagsOffset
                && packet[GoopWire.OpsFlagsOffset] == GoopWire.OpsFlagReplay;
            if (!replay && !goopState.Capture.AdmitLiveSequence(sequence))
            { goopState.goopStaleDatagramDrops++; return; }
            goopState.goopClock.Observe(sequence, GoopWire.ReadUInt32(packet, 12));
            int excess = goopState.pendingGoopOps.Count + goopState.receivedGoopOps.Count - GoopJournalCapacity;
            if (goopDrainCollect) goopDrainArrived+=goopState.receivedGoopOps.Count;
            if (excess > 0)
            {
                if (goopDrainCollect) goopDrainDropped+=excess;
                for (int index = 0; index < excess; index++) goopState.pendingGoopOps.Dequeue();
                if (!goopState.Capture.SnapshotRequired)
                {
                    goopState.Capture.RequireSnapshot();
                    RequestGoopBaseline("receive-capacity");
                }
            }
            float admittedAt = BraveTime.ScaledTimeSinceStartup;
            for (int index = 0; index < goopState.receivedGoopOps.Count; index++)
                goopState.pendingGoopOps.Enqueue(new PendingGoopOp { op = goopState.receivedGoopOps[index], replay = replay, admittedAt = admittedAt });
            goopState.goopOpsReceived += goopState.receivedGoopOps.Count;
        }

        // Diagnostic windows are opened explicitly by the lab. No timing calls or logging per op otherwise.
        private bool goopDrainCollect;
        private long goopDrainArrived, goopDrainApplied, goopDrainDropped, goopDrainMaxTicks, goopDrainYields;
        private long[] GoopDrainWindow(bool next)
        {
            long oldest=goopState.pendingGoopOps.Count==0 ? 0L :
                (long)Math.Max(0f,(BraveTime.ScaledTimeSinceStartup-goopState.pendingGoopOps.Peek().admittedAt)*1000f);
            long[] result={goopDrainArrived,goopDrainApplied,goopDrainDropped,oldest,
                goopDrainMaxTicks*1000000L/System.Diagnostics.Stopwatch.Frequency,goopDrainYields};
            goopDrainArrived=goopDrainApplied=goopDrainDropped=goopDrainMaxTicks=goopDrainYields=0;
            goopDrainCollect=next;
            return result;
        }

        private void DrainReceivedGoopOps()
        {
            if (goopState.Capture.SnapshotRequired || clientGoopBaselinePhase != GoopBaselinePhaseIdle) return;
            int managers = StaticReferenceManager.AllGoops != null ? StaticReferenceManager.AllGoops.Count : 0;
            float now = BraveTime.ScaledTimeSinceStartup;
            int budget = GoopReceiveOpsPerFrame;
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            long allowance = Math.Max(1L, System.Diagnostics.Stopwatch.Frequency / 500L); // 2 ms, between native calls only.
            for (int index = 0; index < budget && goopState.pendingGoopOps.Count != 0; index++)
            {
                if (index != 0 && System.Diagnostics.Stopwatch.GetTimestamp() - started >= allowance)
                { if (goopDrainCollect) ++goopDrainYields; break; }
                if (index >= GoopReceiveOpsPerFrame && goopState.pendingGoopOps.Peek().replay) break;
                PendingGoopOp pending = goopState.pendingGoopOps.Dequeue();
                GoopOpWire op = pending.op;
                if (!pending.replay && op.kind == GoopWire.OpElectrifyLine) budget = GoopReceiveOpsPerFrame * 4;
                // A live op is a single unreliable datagram: an op id beyond the
                // next expected one means the datagram(s) in between were lost.
                // Those ids are recorded as unresolved, and the cut they produce is
                // what asks the host for exactly the missing range.
                if (op.opId > goopState.goopNextExpectedOpId)
                {
                    ulong gap = op.opId - goopState.goopNextExpectedOpId;
                    goopState.goopGapDetected += gap;
                    int scan = (int)Math.Min(gap, (ulong)GoopUnresolvedCapacity);
                    if (gap > (ulong)GoopUnresolvedCapacity)
                    {
                        goopState.Capture.RequireSnapshot();
                        RequestGoopBaseline("gap-capacity");
                    }
                    for (int offset = 0; offset < scan; offset++)
                    {
                        ulong missing = goopState.goopNextExpectedOpId + (ulong)offset;
                        // Skipped when this end already applied the id (a gap can span ids that
                        // arrived as a replay out of order): re-noting an applied id adds a hole no
                        // replay can ever fill - the replay of it is refused as a duplicate, never
                        // settled - and `GoopCut()` would sit below it for the rest of the floor.
                        // Everything else in the gap *is* a stamped id (it lies between two ids this
                        // end received), so noting it is safe even above `goopCutApplied`: the host
                        // can replay it from the journal, or replace it with a snapshot
                        // after eviction. Leaving those out lets the cut jump over a real hole -
                        // and the cut is the only channel that can name an id, so the terrain could
                        // then only come back inside a full snapshot.
                        if (IsGoopOpApplied(missing)) continue;
                        NoteGoopUnresolved(missing, true);
                    }
                    RequestGoopReplay("gap");
                }
                if (GoopWire.IsCellKind(op.kind))
                {
                    if (op.kind == GoopWire.OpAddCell) goopState.goopCellRecvAdd++;
                    else if (op.kind == GoopWire.OpRemoveCell) goopState.goopCellRecvRemove++;
                    else if (op.kind == GoopWire.OpIgniteCell) goopState.goopCellRecvIgnite++;
                    else goopState.goopCellRecvForceClear++;
                }
                bool repairable;
                bool ok;
                bool faulted = false;
                long opStarted=goopDrainCollect ? System.Diagnostics.Stopwatch.GetTimestamp() : 0L;
                try
                {
                    ok = ApplyGoopOp(op, pending.replay, out repairable, now - pending.admittedAt);
                }
                catch (Exception exception)
                {
                    // A native failure while resolving the op's manager or entering it (measured:
                    // DeadlyDeadlyGoopManager.Awake and SetTexture throwing NullReferenceException
                    // out of GetGoopManagerForGoopType) must not take the rest of the datagram - or
                    // the frame's whole receive pump - with it, and it must not be invisible: the
                    // receiver's own counters stayed consistent while it held 432 of the host's 956
                    // ops, because `goopOpsReceived` was only reached at the end of this loop.  The
                    // op stays unresolved, so the repair loop asks for it again.
                    goopState.goopOpApplyFaults++;
                    if (goopState.goopOpApplyFaults <= 3 || goopState.goopOpApplyFaults % 50 == 0)
                        LogBoth("Goop op apply fault: opId=" + op.opId + " def=" + op.definitionIndex
                            + " kind=" + op.kind + " (" + exception.GetType().Name + ": "
                            + exception.Message + ")");
                    ok = false;
                    faulted = true;
                    repairable = true;
                }
                if (goopDrainCollect)
                {
                    if (ok) ++goopDrainApplied;
                    goopDrainMaxTicks=Math.Max(goopDrainMaxTicks,System.Diagnostics.Stopwatch.GetTimestamp()-opStarted);
                }
                if (!ok)
                {
                    goopState.goopOpsSkipped++;
                    // A refusal the host can answer (its table never arrived here, the level was
                    // still loading, the manager could not be resolved) is unresolved; an expired
                    // replay is terminal: re-asking would re-add terrain the host has already
                    // removed.
                    if (repairable) NoteGoopUnresolved(op.opId, false);
                }
                else goopState.goopOpsApplied++;
                goopState.Capture.ObserveReceived(op.opId);
                if (faulted || (StaticReferenceManager.AllGoops != null && StaticReferenceManager.AllGoops.Count > managers)) break;
            }
        }

        // Returns false when the op was refused (unknown definition, expired
        // replay, duplicate id); the caller counts it.  \`repairable\` is true only
        // when a host round trip can change the outcome. Live and replay transforms
        // both account for the authority's remainder and the local receive queue.
        private bool ApplyGoopOp(GoopOpWire op, bool replay, out bool repairable, float queueDwell = 0f)
        {
            repairable = false;
            if (IsGoopOpApplied(op.opId))
            {
                goopState.goopReplayDuplicates++;
                // The pinned-cut signature: a duplicate refusal for an id this end still reports as a
                // hole.  `MarkGoopOpApplied` removes an applied id from the hole list, so the two can
                // disagree only through the applied window: either the id is in the window (an applied
                // id re-noted as a hole - the gap path skips those by `IsGoopOpApplied`), or it is at
                // or below `appliedGoopOpPrefix`, which is a prefix of *really* applied ids.  On the
                // boss floor (run 20260921-001147-758) the host answered 84 identical "439 ops after
                // cut 51" resends while the receiver's cut never moved, and the old low-water shortcut
                // could explain exactly that (it called an id applied because a *higher* id had been
                // applied earlier).  Bounded to the first few, carrying the numbers that decide it, so
                // one run names the mechanism instead of leaving it inferred.
                if (goopState.goopUnresolvedDuplicateLogs < 8 && goopState.goopUnresolvedAsks.ContainsKey(op.opId))
                {
                    goopState.goopUnresolvedDuplicateLogs++;
                    LogBoth("Goop replay duplicate for a hole: opId=" + op.opId
                        + " cut=" + GoopCut() + " appliedMax=" + goopState.Capture.CutApplied
                        + " appliedPrefix=" + goopState.Capture.AppliedGoopOpPrefix
                        + " appliedWindow=" + goopState.appliedGoopOpIds.Count
                        + " holes=" + goopState.goopUnresolvedOpIds.Count + " replay=" + replay
                        + " (n=" + goopState.goopUnresolvedDuplicateLogs + ")");
                }
                return false;
            }
            bool finiteCreation = !op.Eternal && (op.kind <= GoopWire.OpRect || op.kind == GoopWire.OpAddCell);
            bool finiteTransform = !op.Eternal && IsGoopTransformKind(op.kind);
            if ((finiteCreation || finiteTransform) && (float.IsNaN(queueDwell) || float.IsInfinity(queueDwell)))
            {
                repairable = true;
                return false;
            }
            queueDwell = Math.Max(0f, queueDwell);
            if (finiteTransform && !replay && op.remainingTicks == GoopMinimumLiveTicks)
                op.remainingTicks = GoopWire.MissingRemainingTicks;
            GoopDefinition definition = finiteCreation && op.remainingTicks != GoopWire.MissingRemainingTicks
                ? GoopDefinitionByIndex(op.definitionIndex) : null;
            bool burnRefresh = definition != null && !definition.usesLifespan && definition.ignitionChangesLifetime;
            // A nonzero creation clock may describe only the burn on eternal terrain.
            // Until its definition arrives, fall through to recovery, not expiry.
            bool canExpireInQueue = finiteTransform || (finiteCreation && definition != null && !burnRefresh);
            // A spent ignition is NOT a settle-only marker. Without IgniteCell's override,
            // originally eternal oil survives forever. Replay the native write at zero
            // so LateUpdate can remove it, even when it expired in the local queue.
            if (!IsGoopIgniteKind(op.kind) && (op.remainingTicks == GoopWire.MissingRemainingTicks
                || (canExpireInQueue && queueDwell >= op.remainingTicks / (float)GoopWire.TicksPerSecond)))
            {
                // If the seed expired in our queue, only a fresh host answer can
                // distinguish a settled flood from a still-live propagation tail.
                if (op.remainingTicks != GoopWire.MissingRemainingTicks
                    && (op.kind == GoopWire.OpElectrifyCircle || op.kind == GoopWire.OpElectrifyLine))
                {
                    NoteGoopUnresolved(op.opId, true);
                    RequestGoopReplay("charge-queue");
                    repairable = true;
                    return false;
                }
                // The terrain this op would create has already expired on the
                // host or while waiting in the receive queue.
                // The host answers a replay with exactly this marker for the ids whose
                // terrain is gone, and that is a *settled* answer: neither side holds
                // the terrain, so the id must stop being unresolved - otherwise the cut
                // stays pinned below an id no replay can deliver and the repair loop can
                // never converge (measured before #253 as "Goop repair gave up after 32
                // attempts: unresolved=351 cut=0 expected=392"; the 32-attempt give-up itself
                // was removed by #253 - the marker still settles the id).
                goopState.Capture.RejectExpired();
                goopState.goopExpiredDistinctIds++;
                SettleGoopOp(op.opId);
                MarkGoopOpApplied(op.opId);
                return false;
            }
            // Independent creations may pass gaps. Suppressed AddCell outcomes
            // must wait for their shape, or its replay could undo the clear.
            if (burnRefresh || (op.suppressSplashes && GoopTransformTiming.IsUnlitOutcome(op))
                || (op.kind >= GoopWire.OpRemoveCircle && op.kind <= GoopWire.OpElectrifyLine)
                || op.kind == GoopWire.OpIgniteCell
                || op.kind == GoopWire.OpRemoveCell || op.kind == GoopWire.OpForceClearCell)
            {
                if (goopState.Capture.SnapshotRequired || clientGoopBaselinePhase != GoopBaselinePhaseIdle)
                {
                    repairable = true;
                    return false;
                }
                for (int i = 0; i < goopState.goopUnresolvedOpIds.Count; i++)
                {
                    if (goopState.goopUnresolvedOpIds[i] >= op.opId) continue;
                    repairable = true;
                    return false;
                }
            }
            if (op.kind == GoopWire.OpForceClearCell)
            {
                if (GameManager.Instance != null && GameManager.Instance.IsLoadingLevel)
                {
                    goopState.goopOpsDeferredWhileLoading++;
                    goopState.Capture.RequestDeferredPrompt();
                    NoteGoopUnresolved(op.opId, true);
                    repairable = true;
                    return false;
                }
                bool previousForceClear = goopState.applyingNetworkGoop;
                ulong previousForceClearOp = goopState.Causality.OpId;
                goopState.Capture.EnterReplay();
                goopState.Causality.OpId = op.opId;
                try
                {
                    if (!GoopReplayCellForceClear((int)op.ax, (int)op.ay))
                    {
                        goopState.goopCellFaults++;
                        repairable = true;
                        return false;
                    }
                }
                catch (Exception exception)
                {
                    goopState.goopCellFaults++;
                    LogBoth("Goop force-clear replay fault: " + exception.GetType().Name + ": "
                        + exception.Message);
                    repairable = true;
                    return false;
                }
                finally { goopState.Capture.ExitReplay(previousForceClear); goopState.Causality.OpId = previousForceClearOp; }
                goopState.goopCellAppliedForceClear++;
                goopState.goopCellInjectedForceClearApplied++;
                MarkGoopOpApplied(op.opId);
                return true;
            }
            if (!finiteCreation) definition = GoopDefinitionByIndex(op.definitionIndex);
            if (definition == null)
            {
                // No table entry: ask for the table and for the ops above the cut,
                // which still contains this op because the cut stops right below
                // the oldest unresolved id.
                repairable = true;
                RequestGoopReplay("definition");
                goopState.Capture.RejectUnknownDefinition();
                NoteGoopDefinitionNeed();
                if (Time.unscaledTime - goopState.goopDiagAt > 5f)
                {
                    goopState.goopDiagAt = Time.unscaledTime;
                    LogBoth("Unknown goop definition index " + op.definitionIndex
                        + " (total=" + goopState.Capture.UnknownDefinitions + ")");
                }
                if (GoopWire.IsCellKind(op.kind)) goopState.goopCellRefused++;
                return false;
            }
            // The native entry discards every cell while the game is loading the level:
            // DeadlyDeadlyGoopManager.AddGoopedPosition starts with
            // `if (GameManager.Instance.IsLoadingLevel) return;`.  Applying the op anyway marks it
            // done (MarkGoopOpApplied moves the cut past it) while its terrain never exists - a hole
            // no later repair can see, because the receiver no longer asks for that id.  Each end
            // has its own load window (measured: clients spent 11-30 s in one window while the host
            // was already laying goop), so this is exactly the asymmetry that left the four windows
            // holding different amounts of green.  Deferred, not applied: the id stays unresolved
            // and the repair loop asks again once the floor is live.
            if (GameManager.Instance != null && GameManager.Instance.IsLoadingLevel)
            {
                goopState.goopOpsDeferredWhileLoading++;
                goopState.Capture.RequestDeferredPrompt();
                // Noted as a hole that must not be filtered by the applied high-water: the op *did*
                // arrive, so the host stamped it and can replay or settle it, while the refusal path's
                // guard would drop it silently as soon as any later op has been applied - which is the
                // exact hole "no later repair can see" this branch exists to avoid.
                NoteGoopUnresolved(op.opId, true);
                repairable = true;
                return false;
            }
            DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(definition);
            if (manager == null)
            {
                // The game's factory registers a manager only after it has built its render arrays,
                // so a failure here means "not there yet" rather than "never": retry instead of
                // dropping the op silently.
                goopState.goopMissingManagerRejects++;
                if (GoopWire.IsCellKind(op.kind)) goopState.goopCellRefused++;
                repairable = true;
                return false;
            }
            bool creation = op.kind <= GoopWire.OpRect || op.kind == GoopWire.OpAddCell;
            bool observeOilAdd = burnRefresh || (op.Eternal && creation
                && !definition.usesLifespan && definition.ignitionChangesLifetime);
            bool electric = op.kind == GoopWire.OpElectrifyCircle || op.kind == GoopWire.OpElectrifyLine;
            if (((finiteTransform || electric) && !goopState.goopTransformTimerHooksReady)
                || (creation && !GoopAddObservationHook.installed))
            {
                repairable = true;
                return false;
            }
            GoopTransformTiming previousTiming = goopState.Capture.TransformTiming;
            bool previous = goopState.applyingNetworkGoop;
            ulong previousOp = goopState.Causality.OpId;
            bool previousCreation = goopState.Causality.Creating;
            bool previousFriendly = friendlyGoopReplayGuard.ApplyingFriendly;
            goopState.Capture.EnterReplay();
            goopState.Causality.OpId = op.opId;
            GoopAddObservation previousAdd = goopState.Capture.AddObservation;
            goopState.Causality.Creating = creation;
            if (creation) goopState.Capture.BeginCreationReplay();
            friendlyGoopReplayGuard.EnterOp(op.friendlySource);
            try
            {
                goopState.Capture.BeginTransformReplay(finiteTransform || observeOilAdd
                    ? GoopAgeTransformOp(definition, manager, op, replay, queueDwell) : default(GoopTransformTiming));
                // Replay the host's own cause token and its own `suppressSplashes`, signed and
                // verbatim (int32, 0 included); only these two entries take either.  Line/Rect have
                // no such parameter and the transformations stamp no causality, so sourcing them
                // would invent it.  The frame argument is the native -1 sentinel, never the host's
                // process-local frame number.
                if (op.causeFormUnknown) goopState.goopCauseFormUnknowns++;
                int sourceCause = unchecked((int)op.sourceCauseId);
                if (sourceCause != GoopWire.SourceCauseNone) goopState.goopSourceCauseReplays++;
                if (op.kind == GoopWire.OpCircle)
                    manager.AddGoopCircle(new Vector2(op.ax, op.ay), op.bx, sourceCause,
                        op.suppressSplashes, GoopWire.SourceFrameCountCurrent);
                else if (op.kind == GoopWire.OpRing)
                    manager.AddGoopRing(new Vector2(op.ax, op.ay), op.bx, op.by, sourceCause,
                        op.suppressSplashes, GoopWire.SourceFrameCountCurrent);
                else if (op.kind == GoopWire.OpLine)
                    manager.AddGoopLine(new Vector2(op.ax, op.ay), new Vector2(op.bx, op.by), op.cx);
                else if (op.kind == GoopWire.OpRect) manager.AddGoopRect(new Vector2(op.ax, op.ay), new Vector2(op.bx, op.by));
                else if (op.kind == GoopWire.OpRemoveCircle) manager.RemoveGoopCircle(new Vector2(op.ax, op.ay), op.bx);
                // Transformations replay through the same native entries the host
                // used, so cells really ignite/freeze/electrify instead of merely
                // looking different.
                else if (op.kind == GoopWire.OpIgniteCircle) manager.IgniteGoopCircle(new Vector2(op.ax, op.ay), op.bx);
                else if (op.kind == GoopWire.OpFreezeCircle) manager.FreezeGoopCircle(new Vector2(op.ax, op.ay), op.bx);
                else if (op.kind == GoopWire.OpElectrifyCircle) manager.ElectrifyGoopCircle(new Vector2(op.ax, op.ay), op.bx);
                else if (op.kind == GoopWire.OpIgniteLine)
                    manager.IgniteGoopLine(new Vector2(op.ax, op.ay), new Vector2(op.bx, op.by), op.cx);
                else if (op.kind == GoopWire.OpFreezeLine)
                    manager.FreezeGoopLine(new Vector2(op.ax, op.ay), new Vector2(op.bx, op.by), op.cx);
                else if (op.kind == GoopWire.OpElectrifyLine)
                    manager.ElectrifyGoopLine(new Vector2(op.ax, op.ay), new Vector2(op.bx, op.by), op.cx);
                // #254: the per-cell kinds replay the native single-cell entries.  Note the add carries
                // the host's bitmap fraction (the fourth field the shape kinds do not have), so the
                // replayed cell starts at the same share of its lifespan the host's cell did.
                else if (op.kind == GoopWire.OpAddCell)
                {
                    if (!GoopReplayCellAdd(manager, new IntVector2((int)op.ax, (int)op.ay), op.bx,
                        op.suppressSplashes, sourceCause))
                    { goopState.goopCellFaults++; repairable = true; return false; }
                }
                else if (op.kind == GoopWire.OpRemoveCell)
                {
                    IntVector2 cell = new IntVector2((int)op.ax, (int)op.ay);
                    if (!GoopReplayCellRemove(manager, cell))
                    { goopState.goopCellFaults++; repairable = true; return false; }
                    // The native adapter skips the remove hook for an absent cell.
                    GoopTransformTiming.RetireBurn(this, manager, cell);
                }
                else if (op.kind == GoopWire.OpIgniteCell)
                {
                    if (!GoopReplayCellIgnite(manager, new IntVector2((int)op.ax, (int)op.ay)))
                    { goopState.goopCellFaults++; repairable = true; return false; }
                }
                else { goopState.goopUnknownOpKindRejects++; return false; }
                if (creation && (!goopState.Capture.AddObservation.replayHandled || goopState.Capture.AddObservation.replayBlocked))
                {
                    // Even below a later applied id this is a real journal hole.
                    NoteGoopUnresolved(op.opId, true);
                    repairable = true;
                    return false;
                }
            }
            finally
            {
                goopState.Capture.RestoreReplay(previousAdd, previousTiming, previous);
                goopState.Causality.OpId = previousOp;
                goopState.Causality.Creating = previousCreation;
                friendlyGoopReplayGuard.RestoreAfterOp(previousFriendly);
            }
            MarkGoopOpApplied(op.opId);
            // #254: per-kind receive accounting, and the client-side effect check the run table uses
            // as its "the receiver really changed state" evidence for the per-cell classes.
            if (op.kind == GoopWire.OpAddCell) goopState.goopCellAppliedAdd++;
            else if (op.kind == GoopWire.OpRemoveCell)
            {
                goopState.goopCellAppliedRemove++;
                bool exists, onFire;
                if (GoopNativeCellState(manager, new IntVector2((int)op.ax, (int)op.ay), out exists, out onFire)
                    && !exists) goopState.goopCellInjectedRemoveVerified++;
            }
            else if (op.kind == GoopWire.OpIgniteCell)
            {
                // IsOnFire can still be set until LateUpdate. A spent burn is not
                // a verified active ignition even when the native write succeeded.
                goopState.goopCellAppliedIgnite++;
                var cells = GoopNativeCells(manager);
                DeadlyDeadlyGoopManager.GoopPositionData data;
                if (cells != null && cells.TryGetValue(new IntVector2((int)op.ax, (int)op.ay), out data)
                    && data != null && data.IsOnFire && data.remainingLifespan > 0f
                    && data.remainingLifespan >= SanitizeGoopFadePeriod(definition)) goopState.goopCellInjectedIgniteVerified++;
            }
            if (finiteCreation && (replay || queueDwell > 0f))
                GoopAgeReplayedOp(definition, manager, op, replay, queueDwell);
            return true;
        }

        private static bool IsGoopTransformKind(byte kind)
        {
            return (kind >= GoopWire.OpIgniteCircle && kind <= GoopWire.OpElectrifyLine)
                || kind == GoopWire.OpIgniteCell;
        }

        private static bool IsGoopIgniteKind(byte kind)
        {
            return kind == GoopWire.OpIgniteCircle || kind == GoopWire.OpIgniteLine || kind == GoopWire.OpIgniteCell;
        }

        private static float GoopTransformLifespanSeconds(byte op, GoopDefinition def)
        {
            if (def == null) return float.MaxValue;
            if (op == GoopWire.OpFreezeCircle || op == GoopWire.OpFreezeLine)
                return def.CanBeFrozen && def.freezeLifespan > 0f
                    && !float.IsNaN(def.freezeLifespan) && !float.IsInfinity(def.freezeLifespan)
                    ? def.freezeLifespan : float.MaxValue;
            if (op == GoopWire.OpElectrifyCircle || op == GoopWire.OpElectrifyLine)
                return def.CanBeElectrified && def.electrifiedTime > 0f
                    && !float.IsNaN(def.electrifiedTime) && !float.IsInfinity(def.electrifiedTime)
                    ? def.electrifiedTime : float.MaxValue;
            if (IsGoopIgniteKind(op))
                return def.CanBeIgnited && def.ignitionChangesLifetime && def.ignitedLifetime > 0f
                    && !float.IsNaN(def.ignitedLifetime) && !float.IsInfinity(def.ignitedLifetime)
                    ? def.ignitedLifetime : float.MaxValue;
            return float.MaxValue;
        }

        internal struct GoopTransformTiming
        {
            public DeadlyDeadlyGoopManager manager;
            public byte kind;
            public ulong opId;
            public int generation;
            public uint opTick;
            public bool preserveUnknown, counted, plainAdd, unlitOutcome;
            public float opAge, targetRemaining;

            public float Remaining()
            {
                if (float.IsNaN(targetRemaining) || float.IsInfinity(targetRemaining)) return 0f;
                // Native starts a fresh clock on each visit (even after a yield).
                // Charge only for lag already incurred when we admitted this op.
                return kind == GoopWire.OpElectrifyCircle
                    ? Math.Max(0f, manager.goopDefinition.electrifiedTime - opAge) : targetRemaining;
            }

            public struct Burn
            {
                public DeadlyDeadlyGoopManager manager;
                public ulong burnOpId;
                public uint burnFadeTick;
                public bool lit;

                public static Burn FromLife(DeadlyDeadlyGoopManager owner, ulong id, uint tick, float life,
                    bool onFire = true)
                {
                    // A native ignition can cap life below the definition's duration.
                    // Use that original cap, never its (possibly zero) replay remainder.
                    double ticks = Math.Round(((double)life - SanitizeGoopFadePeriod(owner.goopDefinition))
                        * GoopWire.TicksPerSecond);
                    // A snapshot taken during fade has a deadline in the past.
                    // Preserve that signed offset even across the tick wrap.
                    int delta = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, ticks));
                    return new Burn { manager = owner, burnOpId = id, lit = onFire,
                        burnFadeTick = unchecked(tick + (uint)delta) };
                }

                public bool BurningAt(uint tick)
                {
                    // Both ticks are host-authored. Keep the deadline exclusive across wrap.
                    return lit && unchecked((int)(tick - burnFadeTick)) < 0;
                }

                public float LifeAt(uint tick)
                {
                    // The signed distance goes negative inside the fade tail, including across wrap.
                    int untilFade = unchecked((int)(burnFadeTick - tick));
                    return SanitizeGoopFadePeriod(manager.goopDefinition) + untilFade / (float)GoopWire.TicksPerSecond;
                }
            }

            public static bool HasBurnAtOrAfter(EtgMultiplayerPlugin plugin, IntVector2 cell, ulong id)
            {
                Burn burn;
                return plugin.goopState.goopCellBurns.TryGetValue(cell, out burn) && burn.burnOpId >= id;
            }

            public void RememberBurn(EtgMultiplayerPlugin plugin, IntVector2 cell, float originalLife)
            {
                if (manager.goopDefinition.usesLifespan) return;
                // IgniteCell only takes a minimum. Even at or past fade the receiver
                // can still hold the snapshot's longer remainder. Advance ordering
                // without moving this owner's cap; authoritative resets retire it.
                Burn burn;
                if (IsGoopIgniteKind(kind) && plugin.goopState.goopCellBurns.TryGetValue(cell, out burn)
                    && ReferenceEquals(burn.manager, manager))
                {
                    burn.burnOpId = opId;
                    burn.lit = true;
                }
                else
                    burn = Burn.FromLife(manager, opId, opTick, originalLife);
                plugin.goopState.goopCellBurns[cell] = burn;
            }

            public static void RetireBurn(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager owner,
                IntVector2 cell)
            {
                Burn burn;
                if (plugin.goopState.goopCellBurns.TryGetValue(cell, out burn) && burn.burnOpId < plugin.goopState.Causality.OpId
                    && (ReferenceEquals(burn.manager, owner) || plugin.goopState.Causality.Creating))
                    plugin.goopState.goopCellBurns.Remove(cell);
            }

            private void ClearFire(EtgMultiplayerPlugin plugin, IntVector2 cell,
                DeadlyDeadlyGoopManager.GoopPositionData data, bool spent, bool created)
            {
                data.IsOnFire = data.HasPlayedFireIntro = data.HasPlayedFireOutro = false;
                data.remainingFireTimer = 0f;
                // Native marks an existing unlit refresh overridden even when
                // GetLifespan returns float.MaxValue. A new plain cell starts unset.
                data.lifespanOverridden = spent || !created;
                data.remainingLifespan = spent ? 0f : float.MaxValue;
                data.hasBeenFrozen = 0;
                plugin.MarkGoopCellDirty(manager, cell);
            }

            // Standalone oil adds and area follow-ups both carry a timer for a
            // real burn refresh. An eternal AddCell wins over a rounded deadline.
            public static bool IsUnlitOutcome(GoopOpWire op)
            {
                return op.kind == GoopWire.OpAddCell && op.Eternal;
            }

            public void FinishBurnRefresh(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager owner,
                IntVector2 cell, GoopAddObservation add)
            {
                if (!ReferenceEquals(manager, owner) || plugin.goopState.Causality.HasNewerCreation(cell, opId)) return;
                var data = add.refreshed;
                if (!add.created && data == null) return;
                Burn burn;
                bool known = plugin.goopState.goopCellBurns.TryGetValue(cell, out burn);
                if (known && opId <= burn.burnOpId) return;
                bool same = known && ReferenceEquals(burn.manager, owner);
                float fade = SanitizeGoopFadePeriod(manager.goopDefinition);
                bool beforeFade = same && burn.BurningAt(opTick);
                if (plainAdd)
                {
                    // An untimed creation cannot refresh a faded burn. Native may
                    // just have reset a stale fire bit to the full ignited lifetime.
                    if (known) plugin.goopState.goopCellBurns.Remove(cell);
                    if (unlitOutcome && add.created)
                    {
                        var map = GoopNativeCells(manager);
                        if (map == null || !map.TryGetValue(cell, out data)) return;
                    }
                    if (data != null && (unlitOutcome || (data.IsOnFire && add.priorBurnRemaining <= fade)
                        || (same && !beforeFade)))
                        ClearFire(plugin, cell, data, false, add.created);
                    return;
                }
                // A timed AddCell proves this exact cell was refreshed, even if
                // rounding puts its tick at the old deadline. Only mixed shapes
                // need to infer which cells were burning when the host wrote them.
                bool burning = kind == GoopWire.OpAddCell || (same ? beforeFade : add.priorBurnRemaining > fade);
                if (!burning)
                {
                    if (known) plugin.goopState.goopCellBurns.Remove(cell);
                    if (data != null && data.IsOnFire)
                        ClearFire(plugin, cell, data, !same && targetRemaining == 0f, add.created);
                    return;
                }
                if (add.created)
                {
                    var map = GoopNativeCells(manager);
                    if (map == null || !map.TryGetValue(cell, out data) || data == null) return;
                }
                // Native may reset to full burn, skip a zero clock, or restore
                // eternal oil after fade. The refresh's own remainder wins.
                data.IsOnFire = true;
                data.lifespanOverridden = true;
                data.remainingLifespan = targetRemaining;
                RememberBurn(plugin, cell, manager.goopDefinition.ignitedLifetime);
                plugin.MarkGoopCellDirty(manager, cell);
            }
        }

        // Pool the large scope, never the scheduler-visible identity. Returning a
        // slot itself would let a late MoveNext/Dispose target its next renter.
        internal sealed class GoopTransformFlood
        {
            public GoopTransformTiming timing;
            public uint? semaphore;
            private EtgMultiplayerPlugin plugin;
            private DeadlyDeadlyGoopManager manager;
            private GoopOp owner;
            private IEnumerator native;
            private object current;
            private int generation;
            private bool moving, cancelled, pendingStart;
            private Lease lease;

            // One small token per factory call; no delegates, iterator state
            // machines, or per-advance allocations. Reference equality cannot wrap.
            private sealed class Lease : IEnumerator, IDisposable
            {
                private readonly GoopTransformFlood slot;
                public Lease(GoopTransformFlood slot) { this.slot = slot; }
                private bool OwnsSlot { get { return ReferenceEquals(slot.lease, this); } }
                public object Current { get { return OwnsSlot ? slot.current : null; } }
                public void Reset() { throw new NotSupportedException(); }
                public bool MoveNext() { return OwnsSlot && slot.MoveNext(); }
                public void Dispose() { if (OwnsSlot) slot.Dispose(); }
            }

            public bool IsCurrent(EtgMultiplayerPlugin p)
            {
                return !cancelled && ReferenceEquals(plugin, p) && generation == p.goopState.goopTransformGeneration
                    && (owner != null || (!p.goopNativeInstalling
                        && p.clientGoopBaselinePhase != GoopBaselinePhaseCommitting
                        && p.clientGoopBaselinePhase != GoopBaselinePhaseInstalling));
            }

            private bool MoveNext()
            {
                if (native == null) return false;
                if (moving) throw new InvalidOperationException("Recursive goop flood advance");
                EtgMultiplayerPlugin p = plugin;
                GoopTransformFlood previous = p.goopState.goopTransformFlood;
                bool keep = false;
                moving = true;
                try
                {
                    if (!IsCurrent(p)) return false;
                    p.goopState.goopTransformFlood = this;
                    if (owner != null)
                    {
                        // The first advance can itself be delayed and terminal.
                        owner.lastFloodResume = BraveTime.ScaledTimeSinceStartup;
                        if (pendingStart)
                        {
                            pendingStart = false;
                            owner.pendingFloodStarts--;
                            if (owner.deferredChargePeers != null && owner.lastFloodResume > owner.recordedAt)
                                owner.chargeRepairRequired = true;
                        }
                        p.NoteGoopCutManagerMutation(manager);
                    }
                    if (!IsCurrent(p) || !native.MoveNext() || !IsCurrent(p)) return false;
                    current = native.Current;
                    keep = IsCurrent(p);
                    return keep;
                }
                finally
                {
                    p.goopState.goopTransformFlood = previous;
                    moving = false;
                    if (!keep) Dispose();
                }
            }

            private void Dispose()
            {
                if (native == null) return;
                if (moving) { cancelled = true; return; }
                IDisposable inner = native as IDisposable;
                lease = null; // invalidate before any reentrant cleanup
                native = null;
                try
                {
                    if (pendingStart) owner.pendingFloodStarts--;
                    if (owner != null && --owner.suspendedFloods == 0)
                    {
                        plugin.goopState.goopSuspendedHostFloods.Remove(owner);
                        if (generation == plugin.goopState.goopTransformGeneration && owner.chargeRepairRequired
                            && owner.deferredChargePeers != null)
                            plugin.QueueGoopChargeRepair(owner, null);
                        owner.deferredChargePeers = null;
                    }
                }
                finally
                {
                    try { if (inner != null) inner.Dispose(); }
                    finally
                    {
                        plugin.goopState.goopFloodPool.active--;
                        owner = null;
                        manager = null;
                        timing = default(GoopTransformTiming);
                        semaphore = null;
                        current = null;
                        cancelled = false;
                        plugin = null; // release last: never rent during cleanup
                    }
                }
            }

            public sealed class Pool
            {
                // Unity runs advances serially. Never evict a live lease or let an
                // unguarded native iterator escape when its budget is exhausted.
                public const int Capacity = 512;
                private readonly GoopTransformFlood[] slots = new GoopTransformFlood[Capacity];
                private int cursor;
                public int active;

                public Pool()
                {
                    for (int i = 0; i < slots.Length; i++) slots[i] = new GoopTransformFlood();
                }

                public IEnumerator Rent(EtgMultiplayerPlugin p, DeadlyDeadlyGoopManager manager,
                    IEnumerator native, GoopOp owner, GoopTransformTiming timing)
                {
                    for (int n = 0; n < slots.Length; n++)
                    {
                        GoopTransformFlood slot = slots[cursor];
                        if (++cursor == slots.Length) cursor = 0;
                        if (slot.plugin != null) continue;
                        slot.lease = new Lease(slot);
                        slot.plugin = p;
                        slot.manager = manager;
                        slot.native = native;
                        slot.owner = owner;
                        slot.generation = p.goopState.goopTransformGeneration;
                        slot.timing = timing;
                        active++;
                        slot.pendingStart = owner != null;
                        if (owner != null)
                        {
                            owner.pendingFloodStarts++;
                            if (owner.suspendedFloods++ == 0) p.goopState.goopSuspendedHostFloods.Add(owner);
                        }
                        return slot.lease;
                    }
                    IDisposable rejected = native as IDisposable;
                    if (rejected != null) rejected.Dispose();
                    throw new InvalidOperationException("Goop flood capacity exhausted");
                }

                public void CancelAll(EtgMultiplayerPlugin p)
                {
                    for (int i = 0; i < slots.Length && active != 0; i++)
                    {
                        GoopTransformFlood slot = slots[i];
                        if (slot.plugin == null || slot.generation == p.goopState.goopTransformGeneration) continue;
                        // A moving slot stays busy until its finally runs. Dispose
                        // invalidates the scheduler token before releasing the slot.
                        try { slot.Dispose(); }
                        catch (Exception ex) { p.LogBoth("Goop flood disposal failed: " + ex.Message); }
                    }
                }

                public void CountAged(EtgMultiplayerPlugin p, ulong id)
                {
                    // Value copies for all seeds of one line still count as one op.
                    p.goopState.Capture.CountAgedTransform(id);
                    if (active == 1 && p.goopState.goopTransformFlood != null && p.goopState.goopTransformFlood.timing.opId == id)
                        p.goopState.goopTransformFlood.timing.counted = true;
                    else if (active != 0)
                        for (int i = 0; i < slots.Length; i++)
                            if (slots[i].plugin != null && slots[i].timing.opId == id)
                                slots[i].timing.counted = true;
                    p.goopReplayAgedOps++;
                }
            }
        }

        private GoopTransformTiming GoopAgeTransformOp(GoopDefinition definition, DeadlyDeadlyGoopManager manager,
            GoopOpWire op, bool replay, float queueDwell)
        {
            if (definition == null || manager == null) return default(GoopTransformTiming);
            bool refresh = op.kind <= GoopWire.OpRect || op.kind == GoopWire.OpAddCell;
            if (op.Eternal) return refresh ? new GoopTransformTiming {
                manager = manager, opId = op.opId, opTick = op.tick, kind = op.kind, plainAdd = true,
                unlitOutcome = GoopTransformTiming.IsUnlitOutcome(op)
            } : default(GoopTransformTiming);
            float total = GoopTransformLifespanSeconds(refresh ? GoopWire.OpIgniteCell : op.kind, definition);
            if (total == float.MaxValue) return default(GoopTransformTiming); // e.g. ignitionChangesLifetime=false
            // An oil refresh carries RemainingTicks' one-tick bias even at expiry.
            uint ticks = refresh && op.remainingTicks > 0u ? op.remainingTicks - GoopMinimumLiveTicks : op.remainingTicks;
            float targetRemaining = Math.Min(total, Math.Max(0f, ticks / (float)GoopWire.TicksPerSecond - queueDwell));
            return new GoopTransformTiming {
                manager = manager, opId = op.opId, opTick = op.tick, generation = goopState.goopTransformGeneration,
                // The baseline owns restored timers through its cut. A later tail
                // write is a fresh reset; explicit per-effect owners still win.
                preserveUnknown = (replay || op.opId < goopState.Capture.CutApplied)
                    && (!goopState.goopTransformBaselineCut.HasValue || op.opId <= goopState.goopTransformBaselineCut.Value),
                kind = refresh ? op.kind : IsGoopIgniteKind(op.kind) ? GoopWire.OpIgniteCircle
                    : op.kind == GoopWire.OpFreezeCircle || op.kind == GoopWire.OpFreezeLine
                        ? GoopWire.OpFreezeCircle : GoopWire.OpElectrifyCircle,
                opAge = total - targetRemaining, targetRemaining = targetRemaining
            };
        }

        // The transported remainder an op carries is the authority's own age for the terrain it
        // describes, and the apply path can only use it for the expired sentinel: the native entry
        // starts every cell it creates at that cell's full lifespan.  Without this correction a
        // replay that arrives seconds late leaves this end holding terrain the authority has already
        // spent - the receiver's next snapshot then sweeps it as an "extra" (`ex25452` on all three
        // clients) and, in between, the four windows simply show different amounts of green.
        // Keep the replay age threshold separate from the measured local queue dwell.
        private void GoopAgeReplayedOp(GoopDefinition definition, DeadlyDeadlyGoopManager manager, GoopOpWire op,
            bool replay, float queueDwell)
        {
            if (definition == null || manager == null || !definition.usesLifespan) return;
            float total = definition.lifespan + definition.fadePeriod;
            float age = Math.Max(0f, queueDwell);
            if (replay)
            {
                float replayAge = total - op.remainingTicks / (float)GoopWire.TicksPerSecond;
                if (replayAge >= GoopReplayAgeFloorSeconds && replayAge < total) age += replayAge;
            }
            if (age <= 0f || age >= total) return;
            int aged = GoopNativeAgeCells(manager, op, age, definition.lifespan);
            if (aged <= 0) return;
            goopReplayAgedCellCount.AddCells(aged);
            goopReplayAgedOps++;
            if (goopReplayAgedOps <= 3 || goopReplayAgedOps % 50 == 0)
                LogBoth("Goop replay aged " + aged + " cells by " + age.ToString("F2") + "s (opId="
                    + op.opId + " kind=" + op.kind + " remaining=" + op.remainingTicks + ")");
        }

        // A bounded window of already-applied op ids plus the largest id P such that *every* id <= P
        // has been applied.  The window alone is a FIFO of arrivals, so its oldest entry is not a bound
        // over the ids behind it: treating that entry as "and everything below is applied too" (the
        // previous `appliedGoopOpLowWater`) calls an id applied merely because a *higher* id was applied
        // earlier - and a receiver that applies out of order (a replay delivering an older id after a
        // live op) does exactly that.  A real hole refused as a duplicate can never be filled by any
        // later replay, so the receiver keeps asking for a range the host keeps re-sending, which is the
        // pinned cut measured on the boss floor (`439 ops after cut 51` answered 84 times while the
        // receiver's hole count never moved).  The prefix advances only over ids that are actually
        // present, so `IsGoopOpApplied` answers true only by construction.
        private bool IsGoopOpApplied(ulong opId)
        {
            if (opId <= goopState.Capture.AppliedGoopOpPrefix) return true;
            return goopState.appliedGoopOpIds.Contains(opId);
        }

        private void MarkGoopOpApplied(ulong opId)
        {
            goopState.Capture.ObserveApplied(opId);
            if (goopState.goopUnresolvedOpIds.Count > 0 && goopState.goopUnresolvedAsks.Remove(opId))
            {
                goopState.goopUnresolvedOpIds.Remove(opId);
                if (goopState.goopUnresolvedOpIds.Count == 0) GoopRepairSettled();
            }
            if (opId <= goopState.Capture.AppliedGoopOpPrefix) return;
            goopState.appliedGoopOpIds.Add(opId);
            goopState.appliedGoopOpOrder.Enqueue(opId);
            if (goopState.appliedGoopOpOrder.Count > GoopJournalCapacity)
                goopState.appliedGoopOpIds.Remove(goopState.appliedGoopOpOrder.Dequeue());
            // Fold every id that is now provably applied into the prefix: ids the window evicted are
            // still covered by it, and the set keeps only the ids above it, so both stay bounded.
            goopState.Capture.FoldAppliedPrefix(goopState.appliedGoopOpIds);
        }
    }
}
