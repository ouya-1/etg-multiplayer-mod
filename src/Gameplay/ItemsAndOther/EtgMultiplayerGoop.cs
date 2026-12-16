using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // G/R4 batch: hostile terrain is world state, not decoration.  The host's
    // goop manager really executes every goop primitive; this module captures
    // those real primitives at the low level the plan asks for
    // (AddGoopCircle/AddGoopRing/AddGoopLine/AddGoopRect/RemoveGoopCircle - NOT
    // the Timed* wrappers, whose coroutines expand through the low-level calls
    // and would double-count), batches them per frame and broadcasts them.
    // Clients replay through the same native manager API, so geometry, gameplay
    // effects, lifespan, burning/charging and decay all come from the original
    // code instead of a second implementation.
    //
    // R4 changes the wire contract (src/EtgMultiplayerGoopWire.cs) and the
    // bookkeeping:
    //   * every op carries its own definition index, op id, host tick, source
    //     cause and remaining-ticks, so a frame that mixed definitions is no
    //     longer mislabelled and a replay can preserve the original ids;
    //   * the request is a real structure (floor + cut + want) instead of a
    //     6-byte datagram that the generic length floor rejected;
    //   * the definition table is negotiated (name hash + content fingerprint),
    //     because a definition name alone is not an identity;
    //   * a replayed op is applied only once: the client remembers the op ids it
    //     already applied and never refreshes a lifespan by re-adding terrain.
    public partial class EtgMultiplayerPlugin
    {
        // The ids live in the shared contract; these aliases keep the rest of the
        // plugin (whitelist, completeness, dispatch) reading the same names.
        private const byte MsgGoopOps = GoopWire.MsgGoopOps;
        private const byte MsgGoopRequest = GoopWire.MsgGoopRequest;
        private const byte MsgGoopDefinitions = GoopWire.MsgGoopDefinitions;
        private const byte MsgGoopBaselineBegin = GoopWire.MsgGoopBaselineBegin;
        private const byte MsgGoopChunk = GoopWire.MsgGoopChunk;
        private const byte MsgGoopBaselineEnd = GoopWire.MsgGoopBaselineEnd;
        private const byte MsgGoopBaselineApplied = GoopWire.MsgGoopBaselineApplied;

        private const int GoopJournalCapacity = 512;
        // Two live datagrams normally. Under pressure live may borrow the
        // two replay slots only when no journal replay is due.
        private const int GoopLiveDatagramsPerFrame = 2;
        private const int GoopLiveLimit = 2 * GoopJournalCapacity;
        // The journal prunes in runs when it exceeds the capacity by this many ops (GoopRecord).
        private const int GoopJournalPruneSlack = 64;
        private const float GoopReplayRequestSeconds = 0.5f;
        // D1 (#253): no-progress escalation gate - the 32-attempt give-up is gone; a repair
        // that stops moving escalates to the baseline channel instead of counting to 32.
        private const int GoopRepairNoProgressLimit = 2;
        // At the episode cap pause one poll and reset the counters, not the
        // outstanding request: an unconfirmed transfer can last several episodes.
        private const float GoopRepairSnapshotWaitMaxSeconds = 10f;
        private const int GoopRepairSnapshotWaitCap = 7;
        // D1: one unresolved id may be asked for at most this many times.
        private const int GoopRepairAskPerIdCap = 2;
        // The unresolved window is bounded; the cut only needs its lowest member,
        // so dropping a high id keeps the cut conservative (a wider replay).
        private const int GoopUnresolvedCapacity = 512;

        private readonly EtgMultiplayerGoopState goopState = new EtgMultiplayerGoopState();

        // A replayed op younger than this is one frame or two behind, which is what the live path is
        // anyway; correcting it would cost a scan per op for no visible difference.
        private const float GoopReplayAgeFloorSeconds = 0.5f;

        // One captured primitive with its wire identity: the id and tick are
        // assigned at capture time and survive every replay, and the definition
        // index is resolved per op instead of per datagram.
        internal sealed class GoopOp
        {
            public byte op;
            public ushort definitionIndex;
            public ulong opId;
            public uint tick;
            public uint sourceCauseId;
            // The host's own `suppressSplashes` argument for this op (only Circle/Ring take one).
            public bool suppressSplashes;
            public bool friendlySource;
            public float ax, ay, bx, by, cx;
            public float recordedAt;
            public float lifespanSeconds;
            public float burnRefreshSeconds; // burn only; the underlying oil is still eternal

            // Host only. One journal ID can own several native iterators (a line).
            // The latest resume bounds even an empty final slice conservatively.
            public int suspendedFloods, pendingFloodStarts;
            public bool chargeRepairRequired;
            public float lastFloodResume;
            public Guid?[] deferredChargePeers;
            // Only cell records are recycled. The journal, live queue and
            // multi-frame replay each own an independent reference.
            public int references;
            public void Release(Stack<GoopOp> free)
            {
                if (--references == 0 && GoopWire.IsCellKind(op) && free.Count < GoopLiveLimit)
                    free.Push(this);
            }

            public bool MayHaveChargeTail
            {
                get
                {
                    return suspendedFloods > 0 || (lastFloodResume > recordedAt
                        && BraveTime.ScaledTimeSinceStartup < lastFloodResume + lifespanSeconds);
                }
            }
        }
        internal struct GoopLiveCoverage
        {
            public Peer peer;
            public Guid incarnation;
            public int floor;
            public uint offered;
            public ulong offeredCut, confirmed, debtThrough;

            public void Bind(Peer target, int currentFloor)
            {
                if (peer != target || incarnation != target.incarnationId || floor != currentFloor)
                    this = new GoopLiveCoverage { peer = target, incarnation = target.incarnationId, floor = currentFloor };
            }
        }
        private const int GoopReceiveOpsPerFrame = 56;
        internal struct PendingGoopOp
        {
            public GoopOpWire op;
            public bool replay;
            public float admittedAt;
        }
        // The wire and native lifetimes share scaled game time. TickGoop runs per
        // frame: counting calls here would make the fade boundary depend on FPS.
        internal struct GoopTickClock
        {
            private uint origin, sequence;
            private bool aligned;

            private static uint LocalTick
            {
                get { return GoopReplayTimingRules.ScaledTick(BraveTime.ScaledTimeSinceStartup); }
            }

            public uint Now { get { return GoopReplayTimingRules.Offset(LocalTick, origin); } }
            public bool Aligned { get { return aligned; } }

            public static float Elapsed(uint newer, uint older)
            {
                return GoopReplayTimingRules.Elapsed(newer, older);
            }

            public float AgeSince(uint hostTick)
            {
                // Only the extra, clock-estimated delay requires an ops header.
                // The baseline carries both of its own host-side time references.
                return aligned ? Elapsed(Now, hostTick) : 0f;
            }

            public void Reset()
            {
                origin = LocalTick;
                aligned = false;
            }

            // The validated ops header carries the host's send tick, including
            // on repair. Older datagrams must not wind the estimate backwards.
            public void Observe(uint packetSequence, uint hostTick)
            {
                if (!GoopReplayTimingRules.ShouldObserve(aligned, sequence, packetSequence)) return;
                origin = GoopReplayTimingRules.Offset(LocalTick, hostTick);
                sequence = packetSequence;
                aligned = true;
            }
        }
        private uint goopHostTick { get { return goopState.goopClock.Now; } }
        private const float GoopBaselineProactiveSeconds = 2f;
        private static DeadlyDeadlyGoopManager goopTimedRectScope;
        // Default off: unset means the run behaves exactly like the shipped build (negative control).
        private static readonly bool GoopCellSelfTestEnabled =
            Environment.GetEnvironmentVariable("ETGM_GOOP_CAPTURE_SELFTEST") == "1";
        // #254 R1: an attempt that injected nothing is not "done" (plan §10.4: retry every 10 ticks
        // until the floor ends).  The retry gate is the frame count, and the attempt count is visible in
        // the diagnostic line so a run can tell "never sampled" from "sampled too early".
        //
        // R2 (PREREG v1.5): the retry budget is *per floor*.  A floor that owns no cell-bearing goop
        // manager may burn at most `GoopCellSelfTestAttemptCap` attempts (one every
        // `GoopCellSelfTestRetryTicks` ticks), then stops logging/attempting on that floor; entering a
        // new floor resets the budget, so a later floor can still land the positive control.  The run
        // total stays in `goopCellSelfTestAttempts` (`:injTry`).
        private const int GoopCellSelfTestRetryTicks = 10;
        private const int GoopCellSelfTestAttemptCap = 600;

        // Keep plugin fields together in declaration order. Initialization must
        // not depend on the order in which the partial files are compiled.
        private static readonly Dictionary<GoopDefinitionKey, GoopDefinition> GoopDefinitionCache =
            new Dictionary<GoopDefinitionKey, GoopDefinition>();
        private static readonly Dictionary<string, List<GoopDefinition>> GoopNamedDefinitionCache =
            new Dictionary<string, List<GoopDefinition>>(StringComparer.Ordinal);
        private static bool goopDefinitionCatalogLoaded, goopDefinitionCatalogRefreshPending;
        private static int goopDefinitionCatalogScene;
        private static float goopDefinitionCatalogRetryAt;
        private static readonly Dictionary<GoopDefinition, GoopDefinitionKey> GoopVerifiedDefinitions =
            new Dictionary<GoopDefinition, GoopDefinitionKey>(new ReferenceComparer<GoopDefinition>());
        private static int goopDefinitionVerifiedFrame;

        [ThreadStatic]
        private static List<GoopDefinition> goopDefinitionPath;
        private const float GoopCellRefreshCooldownSeconds = 0.15f;
        private const uint GoopMinimumLiveTicks = 1u;
        private const int MaxGoopOpsAreaOutOfRangeLogs = 8;

        internal const int GoopHostRequestSlots = MaxPeers + 1;
        private const int GoopPendingLogCapacity = 64;
        private const float GoopBaselineRepeatSeconds = 1.5f;
        // R9.3 follow-up: a replay that stops moving the cut is escalated to the baseline channel.
        private const int GoopRepairStallLimit = 3;

        private void HandleGoopRequest(byte[] packet, Peer connection)
        {
            long handlerStart = System.Diagnostics.Stopwatch.GetTimestamp();
            if (!hosting || connection == null || connection.assignedSlot <= 0) return;
            ushort floor;
            uint cut;
            byte want;
            GoopWireError error;
            if (!GoopWire.TryReadRequest(packet, ProtocolRevision, out floor, out cut, out want, out error))
            {
                goopState.goopInvalidDrops++;
                return;
            }
            // A late inner request must not replace the current slot or arm a
            // definition resend / repair before the outbox checks its floor.
            if (floor != (ushort)GoopTransferFloor) { goopState.goopHostRequestFloorDrops++; return; }
            goopState.goopRequestsReceived++;
            // #256: this handler only parses, applies the arrival-time gates and records the work.
            // The snapshot cut, the definition-table build, the replay datagrams and every
            // log flush run in the tick (TickGoopBaselineCut / TickGoopDefinitions / TickGoopResend),
            // so the receive pump is never held by a 20ms+ snapshot.
            bool canOpen = CanOpenBaselineTransfers(connection);
            // S11 (#253): one fixed-length integer line per request so the stall -> request -> cut
            // sequence can be checked from the log alone.  #256 only moves the file flush into the
            // tick's bounded log ring; the text and the per-request count are unchanged.
            if (verboseLogs)
                EnqueueGoopLogLine("Goop request: cut=" + cut + " want=" + want + " inFlight=" + (canOpen ? 0 : 1) + " floor=" + floor);
            connection.goopBandFirst = cut + 1UL;
            bool hasDefinitions = (want & GoopWire.RequestWantDefinitions) != 0 && goopState.goopDefinitions.Count > 0;
            if (hasDefinitions) goopState.goopDefinitionResendPending = true;
            bool hasReplay = (want & GoopWire.RequestWantReplay) != 0;
            bool wantsBaseline = (want & GoopWire.RequestWantBaseline) != 0;
            bool gap = (hasReplay || wantsBaseline) && goopState.goopJournal.Count != 0
                && goopState.goopJournal[0].opId > cut + 1UL;
            if (gap)
            {
                goopState.goopUncoverableCuts++;
                hasReplay = false;
            }
            bool hasBaseline = false;
            if (gap || wantsBaseline)
            {
                if (!canOpen)
                {
                    goopState.goopFreshBaselineThrottled++;
                    goopState.goopFreshBaselineInFlight++;
                }
                else if (goopNativeAdapterReady)
                {
                    connection.goopFreshBaselineAt = Time.unscaledTime;
                    hasBaseline = true;
                }
                else goopState.goopBaselineRequestsUnserved++;
            }
            if (hasBaseline || hasReplay || gap)
                NoteGoopHostRequest(connection, floor, cut, want, hasBaseline, false, gap, hasReplay);
            long handlerTicks = System.Diagnostics.Stopwatch.GetTimestamp() - handlerStart;
            goopState.goopHostHandlerTicks += handlerTicks;
            goopState.goopHostHandlerCount++;
            if (handlerTicks > goopState.goopHostHandlerMaxTicks) goopState.goopHostHandlerMaxTicks = handlerTicks;
        }
        // ---- #256 host request outbox -------------------------------------------------
        // One slot per assigned peer (fixed array, no per-request allocation).  A repeat request
        // for the same peer merges into the pending slot; the cut job serves at most one slot at a
        // time and re-checks the peer identity (slot + incarnation) before spending any work.
        private void NoteGoopHostRequest(Peer connection, ushort floor, uint cut, byte want,
            bool hasBaseline, bool freshCut, bool journalGap, bool hasReplay)
        {
            int slot = connection.assignedSlot;
            if (slot <= 0 || slot >= goopState.goopHostRequests.Length) return;
            if (journalGap)
            {
                // Eviction is not expiry. Only a matching Applied can retire the
                // missing prefix. The request slot itself may be throttled, busy
                // with an older cut or dropped entirely; the live tick retries.
                if (FindPeerBySlot(slot) != connection) return;
                GoopLiveCoverage state = goopState.goopLiveCoverage[slot];
                state.Bind(connection, floor);
                ulong through = goopState.goopJournal[0].opId - 1UL;
                if (through > state.confirmed)
                {
                    state.debtThrough = Math.Max(state.debtThrough, through);
                    goopState.goopLiveCoverage[slot] = state;
                    goopState.goopLiveDebtPending = true;
                }
                else if ((want & GoopWire.RequestWantBaseline) == 0) return;
                if (!hasBaseline) return;
                freshCut = true;
            }
            GoopHostRequestWork work = goopState.goopHostRequests[slot];
            if (work.peer != connection || work.incarnation != connection.incarnationId || work.floor != floor)
            {
                work = new GoopHostRequestWork();
                work.peer = connection;
                work.slot = slot;
                work.incarnation = connection.incarnationId;
                work.firstAt = Time.unscaledTime;
                work.cut = cut;
                work.floor = floor;
            }
            work.lastAt = Time.unscaledTime;
            work.arrivals++;
            if (hasReplay)
                work.cut = work.hasReplay ? Math.Min(work.cut, cut) : cut;
            else if (!work.hasReplay && cut > work.cut) work.cut = cut;
            work.want |= want;
            work.hasBaseline |= hasBaseline;
            work.freshCut |= freshCut;
            work.hasReplay |= hasReplay;
            goopState.goopHostRequests[slot] = work;
            goopState.goopHostRequestQueued++;
        }

        private void ConsumeGoopHostRequest(int slot, bool baseline, bool replay)
        {
            if (slot <= 0 || slot >= goopState.goopHostRequests.Length) return;
            GoopHostRequestWork work = goopState.goopHostRequests[slot];
            if (work.peer == null) return;
            if (baseline) work.hasBaseline = false;
            if (replay) work.hasReplay = false;
            if (!work.hasBaseline && !work.hasReplay)
            {
                goopState.goopHostRequests[slot] = new GoopHostRequestWork();
                goopState.goopHostRequestHandled++;
            }
            else goopState.goopHostRequests[slot] = work;
        }

        private void ClearGoopHostRequestSlots()
        {
            Array.Clear(goopChargeRepairs, 0, goopChargeRepairs.Length);
            for (int i = 0; i < goopState.goopHostRequests.Length; i++)
                goopState.goopHostRequests[i] = new GoopHostRequestWork();
        }

        // ---- #256 bounded log ring ----------------------------------------------------
        // LogBoth writes the Unity log and an AutoFlush file.  A request-rate file flush inside the
        // receive pump measurably inflates the receive p99 (see the SLOW PACKET comment in
        // EtgMultiplayerMod.cs), so the handler only enqueues the line and TickGoop flushes a
        // bounded number of lines per frame in arrival order.
        private void EnqueueGoopLogLine(string line)
        {
            if (goopState.goopPendingLogLines.Count >= GoopPendingLogCapacity)
            {
                goopState.goopPendingLogLines.Dequeue();
                goopState.goopLogRingDrops++;
            }
            goopState.goopPendingLogLines.Enqueue(line);
        }

        private void FlushGoopPendingLogLines()
        {
            for (int i = 0; i < 8 && goopState.goopPendingLogLines.Count > 0; i++)
                LogBoth(goopState.goopPendingLogLines.Dequeue());
        }

        // ---- #256 staged journal replay (two datagrams per frame) ----
        private bool StartGoopReplayJob()
        {
            if (goopState.goopReplayJobActive) return false;
            // A peer can already have another request by the time its job finishes.
            for (int offset = 0; offset < goopState.goopHostRequests.Length - 1; offset++)
            {
                int slot = 1 + (goopState.goopReplayJobSlot + offset) % (goopState.goopHostRequests.Length - 1);
                GoopHostRequestWork work = goopState.goopHostRequests[slot];
                if (work.peer == null || !work.hasReplay) continue;
                Peer peer = FindPeerBySlot(slot);
                if (peer == null || peer != work.peer || peer.incarnationId != work.incarnation)
                {
                    goopState.goopHostRequests[slot] = new GoopHostRequestWork();
                    goopState.goopHostRequestStale++;
                    continue;
                }
                if (work.floor != (ushort)GoopTransferFloor)
                {
                    goopState.goopHostRequests[slot] = new GoopHostRequestWork();
                    goopState.goopHostRequestFloorDrops++;
                    continue;
                }
                // A queued replay may lose its prefix before the first build.
                if (goopState.goopJournal.Count != 0 && goopState.goopJournal[0].opId > work.cut + 1UL)
                {
                    ConsumeGoopHostRequest(slot, false, true);
                    NoteGoopHostRequest(peer, work.floor, work.cut, work.want,
                        goopNativeAdapterReady && CanOpenBaselineTransfers(peer), false, true, false);
                    goopState.goopUncoverableReroutes++;
                    continue;
                }
                List<GoopOp> valid = goopState.goopReplayJobValid;
                ulong markerFirst = 0UL, markerLast = 0UL;
                long markers = 0;
                for (int i = 0; i < goopState.goopJournal.Count; i++)
                {
                    GoopOp op = goopState.goopJournal[i];
                    // Only what the requester is actually missing: an op id at or below its cut was
                    // already applied there, and re-sending it under the same id would be refused.
                    if (op.opId <= work.cut) continue;
                    // Ops whose terrain has since expired travel as *settle markers*: their
                    // remaining-ticks field already carries the missing sentinel.
                    if (op.op != GoopWire.OpRemoveCircle && !IsGoopIgniteKind(op.op) && !op.MayHaveChargeTail
                        && RemainingTicks(op.recordedAt, op.lifespanSeconds)
                            == GoopWire.MissingRemainingTicks)
                    {
                        goopState.goopExpiredReplayMarkers++;
                        markers++;
                        if (markerFirst == 0UL) markerFirst = op.opId;
                        markerLast = op.opId;
                    }
                    op.references++;
                    valid.Add(op);
                }
                if (valid.Count == 0)
                {
                    ConsumeGoopHostRequest(slot, false, true);
                    continue;
                }
                goopState.goopReplayJobActive = true;
                goopState.goopReplayJobSlot = slot;
                goopState.goopReplayJobPeer = work.peer;
                goopState.goopReplayJobIncarnation = work.incarnation;
                goopState.goopReplayJobFloor = work.floor;
                goopState.goopReplayJobCut = work.cut;
                goopState.goopReplayJobIndex = 0;
                goopState.goopReplayJobs++;
                // This job owns just the pinned suffix. A later request (even
                // for the same peer) may need an earlier cut or a new tail.
                ConsumeGoopHostRequest(slot, false, true);
                if (verboseLogs)
                    LogBoth("Goop journal resend queued: " + valid.Count + " ops after cut " + work.cut
                        + " for slot " + slot + " (floor " + work.floor + ")"
                        + (markers > 0 ? ", " + markers + " of them settle markers for ids " + markerFirst
                            + ".." + markerLast + " (journal " + goopState.goopJournal[0].opId + ".."
                            + goopState.goopJournal[goopState.goopJournal.Count - 1].opId + ")" : ""));
                return true;
            }
            return false;
        }

        private int BuildGoopReplayDatagrams(int slots, byte[][][] sendBuffers = null)
        {
            if (goopState.goopReplayJobActive && (goopState.goopReplayJobFloor != (ushort)GoopTransferFloor
                || !GoopResendJobSlotOwned(goopState.goopReplayJobSlot, goopState.goopReplayJobPeer, goopState.goopReplayJobIncarnation)))
            {
                goopState.goopHostRequestStale++;
                FinishGoopReplayJob();
                return slots;
            }
            while (slots > 0 && goopState.goopReplayJobActive)
            {
                int count = Math.Min(GoopWire.MaxOpsPerMessage, goopState.goopReplayJobValid.Count - goopState.goopReplayJobIndex);
                if (count <= 0) { FinishGoopReplayJob(); break; }
                goopState.goopSequence++;
                // A replay keeps the original op ids (plan 7.3): the receiver deduplicates on them
                // instead of refreshing lifespans.
                bool needsCut;
                byte[] packet = BuildGoopOps(goopState.goopReplayJobValid, goopState.goopReplayJobIndex, count, goopState.goopSequence,
                    true, out needsCut, goopState.goopReplayJobPeer, sendBuffers == null ? null : sendBuffers[goopState.goopResendQueue.Count]);
                if (packet != null)
                {
                    goopState.goopResendQueue.Enqueue(packet);
                    goopState.goopReplayBuilt++;
                }
                goopState.goopReplayJobIndex += count;
                slots--;
            }
            return slots;
        }

        private void FinishGoopReplayJob()
        {
            goopState.goopReplayJobActive = false;
            for (int i = 0; i < goopState.goopReplayJobValid.Count; i++) goopState.goopReplayJobValid[i].Release(goopState.goopFreeCells);
            goopState.goopReplayJobValid.Clear();
            goopState.goopReplayJobPeer = null;
            goopState.goopReplayJobIncarnation = Guid.Empty;
        }

        private bool GoopResendJobSlotOwned(int slot, Peer peer, Guid incarnation)
        {
            if (slot <= 0 || peer == null) return false;
            Peer current = FindPeerBySlot(slot);
            return current != null && current == peer && current.incarnationId == incarnation;
        }

        // Replay jobs are multi-frame floor state. Clear pinned ops as well as queued datagrams.
        private void ClearGoopResendJobs()
        {
            FinishGoopReplayJob();
            goopState.goopReplayJobSlot = 0;
            goopState.goopReplayJobFloor = 0;
            goopState.goopReplayJobCut = 0U;
            goopState.goopReplayJobIndex = 0;
            // #256 v2 review P2: clear the queue too, so the direct ClearGoopBaselineSender path
            // (Session/Mod teardown) cannot leave queued old-floor datagrams behind.
            goopState.goopResendQueue.Clear();
        }

        private void TickGoopResend()
        {
            if (!hosting) return;
            int buildSlots = goopState.goopResendQueue.Count == 0 ? goopState.goopResendBuffers.Length : 0;
            if (buildSlots > 0 && !goopState.goopReplayJobActive) StartGoopReplayJob();
            if (buildSlots > 0 && goopState.goopReplayJobActive) BuildGoopReplayDatagrams(buildSlots, goopState.goopResendBuffers);
            // Two journal messages per frame keep a reconnect rebuild bounded.
            for (int i = 0; i < 2 && goopState.goopResendQueue.Count > 0; i++)
                BroadcastWorldPacket(goopState.goopResendQueue.Dequeue());
        }
        // P2-3 (M11): the receiver's baseline assembly and install queue are floor state.
        // A half-received block from the old floor must not linger across a floor change: its
        // chunks name the old floor's rooms, and installing its cells onto the new floor would
        // recreate terrain the host has since rebuilt (a cross-floor leak the pending-queue
        // clear alone did not cover).
        private void ClearGoopBaselineFloorState()
        {
            ClearGoopBaselineSender();
            AbandonGoopBaselineAssembly();
            clientGoopBaselineNewestId = 0;
            clientGoopBaselineVerifiedIds.Clear();
            goopBaselineAppliedReceipt = null;
            goopBaselineSentAggregates.Clear();
            goopBaselineSentOrder.Clear();
        }

        private void ClearGoopCaptureScopes()
        {
            goopState.goopPrimitiveDepth = goopState.goopTransformDepth = goopState.goopAddPointsDepth = goopState.goopAddPositionDepth = goopState.goopForceClearDepth = 0;
            goopState.goopPrimitiveChanged = goopState.goopPrimitiveBurnRefresh = goopState.goopTransformChanged = goopState.goopAddPointsAuthority = false;
            goopState.goopPrimitiveBurnEvidence.Clear();
            goopState.goopForceClearPublishable = goopState.goopRemoveCellPublishable = false;
            goopState.goopAddObservation = default(GoopAddObservation);
            goopTimedRectScope = null;
        }

        // Identity (not the dungeon generation) owns operation ids and the
        // contiguous applied prefix. Binding refreshes keep this namespace.
        private void ResetGoopWireSession()
        {
            goopState.nextGoopOpId = goopState.goopNextExpectedOpId = 1UL;
            goopState.appliedGoopOpPrefix = goopState.goopCutApplied = 0UL;
            goopState.appliedGoopOpIds.Clear();
            goopState.appliedGoopOpOrder.Clear();
            goopState.goopSequence = goopState.appliedGoopSequence = hostGoopBaselineId = 0;
            goopBaselineAppliedReceipt = null;
            goopState.hasAppliedGoopSequence = false;
            goopState.goopRepairResidualPending = false;
        }

        private void ClearGoopState()
        {
            Array.Clear(gunGoopWindows, 0, gunGoopWindows.Length);
            goopState.goopOpsAreaOutOfRangeLogs = 0;
            ClearPendingGoopBaselineRefusal();
            ResetGoopFloods();
            goopState.goopTransformBaselineCut = null;
            goopState.goopCellBurns.Clear();
            goopState.goopRestoredBurns.Clear();
            goopState.goopRestoredBurnId = 0u;
            goopState.goopTransformOwners.Clear();
            ClearGoopCaptureScopes();
            goopCellCreations.Clear();
            goopState.goopCellRefreshSentAt.Clear();
            goopState.goopCellRefreshExpiry.Clear();
            // S8 (#253): a floor that ends with holes is *pending*, not failed - the switch happens
            // before the next floor's first tick, and a teardown (session end / lobby) is counted
            // separately so a disconnect is never reported as an unconverged floor.
            // C10: the floor this clear ends.  The host never writes myFloor (client-only field), its
            // floor end is hostFloorCounter - already the previous floor at this point of BeginHostFloor.
            int checkpointFloor = hosting ? hostFloorCounter : myFloor;
            long residualUnresolved = goopState.goopUnresolvedOpIds.Count;
            if (residualUnresolved > 0)
            {
                if (sessionStarted && myFloor > 0)
                {
                    goopState.goopRepairResidualPending = true;
                    goopState.goopRepairResidualUnresolved = (int)residualUnresolved;
                    goopState.goopRepairResidualCut = GoopCut();
                    goopState.goopRepairResidualExpected = goopState.goopNextExpectedOpId;
                    goopState.goopRepairResidualFloor = myFloor;
                    goopState.goopRepairResidualEpoch = (int)sessionEpoch;
                    goopState.goopRepairResidualWire = GoopResidualWireToken();
                }
                else
                {
                    goopState.goopRepairResidualTeardowns++;
                    LogBoth("Goop repair residual at teardown: unresolved=" + residualUnresolved
                        + " cut=" + GoopCut() + " expected=" + goopState.goopNextExpectedOpId
                        + " floor=" + checkpointFloor + " epoch=" + sessionEpoch);
                    LogGoopConvergenceCheckpoint("teardown", checkpointFloor);
                }
            }
            // P1 (momus): the closing checkpoint belongs to the *floor*, not to the residual.  The
            // host never carries unresolved ids, so a checkpoint only inside the residual block made
            // acceptance 4 unpairable (host silent; client only on a holey floor).  One row per end
            // per floor end; the teardown case above has its own stage and is not paired.
            // C10: myFloor is the client's own floor field (only the descriptor path writes it), so
            // the host must use its own counter or it would never log a checkpoint at all.
            if (sessionStarted && checkpointFloor > 0) LogGoopConvergenceCheckpoint("floor-end", checkpointFloor);
            // Close the ending epoch before anything is cleared: the counters a reader compares are
            // cumulative, so its closing stamps/applied/gap are captured here and the new epoch's
            // baseline is taken from this same instant (`:eplast` is the epoch that just ended).
            // The receive-pump peak is epoch-scoped too, because `pumpLeftoverPeak` is a global max.
            goopState.goopLastEpochStamps = goopState.goopStamps - goopState.goopEpochStartStamps;
            goopState.goopLastEpochApplied = goopState.goopOpsApplied - goopState.goopEpochStartOpsApplied;
            goopState.goopLastEpochGap = goopState.goopGapDetected - goopState.goopEpochStartGap;
            // #254: the per-cell classes are compared per floor epoch, so the four published and the
            // four native counts close here with everything else and the new epoch's baselines are
            // taken from the same instant.
            goopState.goopLastEpochCellPubAdd = goopState.goopCellPublishedAdd - goopState.goopEpochStartCellPubAdd;
            goopState.goopLastEpochCellPubRemove = goopState.goopCellPublishedRemove - goopState.goopEpochStartCellPubRemove;
            goopState.goopLastEpochCellPubIgnite = goopState.goopCellPublishedIgnite - goopState.goopEpochStartCellPubIgnite;
            goopState.goopLastEpochCellPubForceClear = goopState.goopCellPublishedForceClear - goopState.goopEpochStartCellPubForceClear;
            goopState.goopLastEpochCellNatAdd = goopNativeCellAdds - goopState.goopEpochStartCellNatAdd;
            goopState.goopLastEpochCellNatRemove = goopNativeCellRemoves - goopState.goopEpochStartCellNatRemove;
            goopState.goopLastEpochCellNatIgnite = goopNativeCellIgnites - goopState.goopEpochStartCellNatIgnite;
            goopState.goopLastEpochCellNatForceClear = goopNativeCellForceClears - goopState.goopEpochStartCellNatForceClear;
            goopState.goopEpochIndex++;
            goopState.goopEpochStartStamps = goopState.goopStamps;
            goopState.goopEpochStartOpsReceived = goopState.goopOpsReceived;
            goopState.goopEpochStartOpsApplied = goopState.goopOpsApplied;
            goopState.goopEpochStartOpsSkipped = goopState.goopOpsSkipped;
            goopState.goopEpochStartReplayDuplicates = goopState.goopReplayDuplicates;
            goopState.goopEpochStartOpsDeferred = goopState.goopOpsDeferredWhileLoading;
            goopState.goopEpochStartGap = goopState.goopGapDetected;
            goopState.goopEpochStartCellPubAdd = goopState.goopCellPublishedAdd;
            goopState.goopEpochStartCellPubRemove = goopState.goopCellPublishedRemove;
            goopState.goopEpochStartCellPubIgnite = goopState.goopCellPublishedIgnite;
            goopState.goopEpochStartCellPubForceClear = goopState.goopCellPublishedForceClear;
            goopState.goopEpochStartCellNatAdd = goopNativeCellAdds;
            goopState.goopEpochStartCellNatRemove = goopNativeCellRemoves;
            goopState.goopEpochStartCellNatIgnite = goopNativeCellIgnites;
            goopState.goopEpochStartCellNatForceClear = goopNativeCellForceClears;
            goopState.goopEpochStartPumpFrames = pumpFramesWithLeftover;
            pumpLeftoverEpochPeak = 0;
            goopState.goopBatch.Clear();
            goopState.pendingGoopOps.Clear();
            goopState.receivedGoopOps.Clear();
            goopState.goopBatchSent = 0;
            goopState.goopClientNativeDecayRemoving = false;
            goopPeerSentDefFingerprints.Clear();
            goopState.goopJournal.Clear();
            goopState.goopResendQueue.Clear();
            ClearGoopResendJobs();
            goopState.goopFlushAt = -1f;
            goopState.appliedGoopSequence = 0;
            goopState.hasAppliedGoopSequence = false;
            goopState.goopSnapshotRequired = false;
            goopState.goopDeferredPrompt = false;
            goopState.goopRepairSigLowest = goopState.goopRepairSigExpected = 0UL;
            goopState.goopRepairSigCut = 0;
            goopState.goopRepairSigCount = 0;
            goopState.goopBaselineProactiveAt = -1000f;
            goopState.goopWatermarkThrough = 0;
            goopState.goopWatermarkAt = 0f;
            goopState.goopWatermarkPacket = null;
            goopState.goopDeferredLiveFrom = 0;
            goopState.goopClock.Reset();
            goopState.goopSelfTestFrame = 0;
            // The op-id space is *session* state and deliberately survives the floor.  Both ends clear
            // here at their own floor change - the host in BeginHostFloor, the receiver when it accepts
            // the descriptor, and the lock-step load puts those seconds apart - so a per-floor restart
            // lets the receiver judge the new floor's ids against the *previous* floor's applied set:
            // an id it already applied comes back a duplicate, its cells are never laid, and the hole
            // pins the cut.  That is also the one hazard that makes widening the hole list unsafe
            // below, and it is the most likely cause of the E6 regression this file records: noting a
            // refused id that belongs to a generation the host can no longer deliver leaves a hole
            // nothing can fill, so the clean-link case (`T06-01/024-reset-clean`) never converged while
            // the wi-fi counters stayed literally unchanged.  With one id space for the session the
            // receiver's "already applied" answer is about *this* sequence, so a refused id is always
            // something the host stamped and can still replay or settle.
            // This run's boss floor (`20260921-001147-758`) does *not* prove the collision fired:
            // `applied` was still 1 when the floor started, so the applied set held no previous-floor
            // ids there.  It is kept as the structural precondition, not as this run's diagnosis.
            // `appliedGoopOpPrefix` and the applied window are part of the same dedup state and stay
            // with it.
            goopState.goopUnresolvedOpIds.Clear();
            goopState.goopUnresolvedAsks.Clear();
            goopState.goopUnresolvedDropped = 0;
            goopState.goopRepairPending = false;
            goopState.goopBaselineTailPending = false;
            goopState.goopRepairNextAt = 0f;
            goopState.goopRepairNoProgress = 0;
            goopState.goopRepairSnapshotWait = 0;
            goopState.goopRepairStalls = 0;
            goopState.goopRepairLastCut = 0u;
            goopState.goopRepairStallAt = -1f;
            goopState.goopRepairStallLogged = false;
            goopState.goopRepairWaitLogged = false;
            goopState.goopRepairReason = "";
            // P0-1: the baseline-request throttle is per floor/generation, like the rest.
            goopState.goopBaselineRequested = false;
            goopState.goopBaselineRequestedAt = -1000f;
            // D2: the table need is per floor too; the shape-reject baseline is re-read so a
            // counter that did not move on this floor cannot arm the ask.
            goopState.goopDefinitionTableNeed = false;
            goopState.goopDefinitionNeedAt = -1000f;
            goopState.goopDefinitionShapeSeen = goopBaselineShapeRejects;
            goopState.goopDefinitions.Clear();
            goopState.goopReceivedDefinitionKeys.Clear();
            goopState.goopRegisteredDefinitionKeys.Clear();
            goopState.goopDefinitionIndex.Clear();
            goopState.goopDefinitionByName.Clear();
            goopState.goopDefinitionsDirty = false;
            // #256: the cached table bytes belong to the cleared definitions; pending request work and
            // the log ring are floor state too.
            goopState.goopDefinitionTableBytes = null;
            goopState.goopDefinitionResendPending = false;
            ClearGoopHostRequestSlots();
            goopState.goopPendingLogLines.Clear();
            goopState.goopProactiveCutPending = false;
            goopState.goopCutCollecting = false;
            goopState.goopRequestedFloor = -1;
            // P2-3 (M11): the baseline assembly/install queue is floor state too.
            ClearGoopBaselineFloorState();
            ClearFriendlyGoopFloorState();
        }

        // E6 判别诊断（只读，2026-09-19）：基线"分片到了却没装"的两种候选——
        // ① 每个已挂载的 chunk 都缺个别 part（分片级丢失、无重传）；② Begin 从未被接受（`chunks` 恒 0）。
        // 这里报告：已挂载块数 / 已收齐块数 / 缺的分片总数 / 第一个缺失样本 / 陈旧丢弃数。
        private string DescribeGoopBaselineAssembly()
        {
            int mounted = clientGoopBaselineParts.Count;
            int completeChunks = 0;
            int missingParts = 0;
            string sample = "none";
            foreach (KeyValuePair<long, GoopBaselineChunk> pair in clientGoopBaselineParts)
            {
                bool whole = true;
                bool[] received = pair.Value.received;
                for (int i = 0; i < received.Length; i++)
                {
                    if (received[i]) continue;
                    whole = false;
                    missingParts++;
                    if (sample == "none")
                        sample = pair.Key + "#" + i + "/" + received.Length;
                }
                if (whole) completeChunks++;
            }
            return ":bmount" + mounted + ":bwhole" + completeChunks + ":bmiss" + missingParts
                + ":bsample" + sample + ":bstale" + goopBaselineStaleDrops
                + ":brej" + goopBaselineShapeRejects + ":bparts" + goopBaselinePartsReceived;
        }

        private string DescribeGoopCounters()
        {
            return "gp=" + goopState.goopStamps + ":req" + goopState.goopRequestsReceived + ":ops" + goopState.goopOpsReceived
                + "/" + goopState.goopOpsApplied + ":skip" + goopState.goopOpsSkipped
                + ":dup" + goopState.goopReplayDuplicates + ":exp" + goopState.goopExpiredReplayRejects
                + ":unk" + goopState.goopUnknownDefinitions + ":inv" + goopState.goopInvalidDrops
                + ":def" + goopState.goopDefinitionTablesSent + "/" + goopState.goopDefinitionTablesReceived
                + ":mm" + goopState.goopDefinitionMismatches + ":of" + goopState.goopDefinitionOverflow
                + ":bl" + goopState.goopBaselineRequestsUnserved + ":dr" + goopState.goopDefinitionResends
                + ":uc" + goopState.goopUncoverableCuts
                + ":fbt" + goopState.goopFreshBaselineThrottled
                + ":brs" + goopState.goopBaselineRequestsSuppressed
                + ":gap" + goopState.goopGapDetected + ":rr" + goopState.goopReplayRequests + ":ru" + goopState.goopUnresolvedOpIds.Count
                + ":rd" + goopState.goopUnresolvedDropped
                // #253 D1/D2/D3: repair progress, per-id ask cap, in-flight suppression, residual
                // and the definition-table need counters (:exp keeps its old meaning = marker
                // receipts; :expi is the distinct-id count).
                + ":rqmax" + goopState.goopRepairAskMax + ":rcap" + goopState.goopRepairAskCapped
                + ":rwait" + goopState.goopRepairWaits + ":rescal" + goopState.goopRepairEscalations
                + ":stl" + goopState.goopRepairStallEvents + ":s2w" + goopState.goopRepairStallToAskMaxMs
                + ":rgf" + goopState.goopRepairResidualFloorEnds + ":rgtd" + goopState.goopRepairResidualTeardowns
                + ":expi" + goopState.goopExpiredDistinctIds
                + ":dmn" + goopState.goopDefinitionNeedEpisodes + ":drs" + goopState.goopDefinitionAsks
                + ":bpb" + goopState.goopRepairBaselineAckWhileBusy
                + ":fib" + goopState.goopFreshBaselineInFlight
                // #256: host request outbox and staged cut.  :h49n/:h49ms/:h49max are the handler's
                // own stopwatch samples (n, mean us, max us), so the ticket's handler-internal time
                // is readable from the same line as the frame-level samples.  :hqr queued, :hqd
                // handled, :hqs stale slot, :hqx floor drop, :hbp proactive offers, :hbu
                // execution-time CanOpen refusals, :hbc budget defers, :hba abandons (:hbj journal,
                // :hbd definitions, :hbf floor), :hbo starvation grants, :hcb hard-budget stops,
                // :hbr manager re-reads, :hbrs retry-cap abandons, :dbs table bytes built, :rq/:rb
                // replay jobs/datagrams, :ucd uncoverable reroutes. Retired band counters stay zero.
                + ":h49n" + goopState.goopHostHandlerCount
                + ":h49ms" + (goopState.goopHostHandlerCount > 0 ? (goopState.goopHostHandlerTicks * 1000000L) / System.Diagnostics.Stopwatch.Frequency / goopState.goopHostHandlerCount : 0L)
                + ":h49max" + (goopState.goopHostHandlerMaxTicks * 1000000L) / System.Diagnostics.Stopwatch.Frequency
                + ":hqr" + goopState.goopHostRequestQueued + ":hqd" + goopState.goopHostRequestHandled
                + ":hqs" + goopState.goopHostRequestStale + ":hqx" + goopState.goopHostRequestFloorDrops
                + ":hbp" + goopState.goopBaselineProactiveOffers + ":hbu" + goopState.goopHostRequestDeferred
                + ":hbc" + goopCutDeferredFrames
                + ":hba" + goopCutAbandons + ":hbj" + goopCutAbandonJournal
                + ":hbd" + goopCutAbandonDefinition + ":hbf" + goopCutAbandonFloor
                + ":hbo" + goopCutStarvedGrants + ":hcb" + goopCutBudgetOvershoots
                + ":hbr" + goopCutRetries + ":hbrs" + goopCutRetryAbandons
                + ":dbs" + goopState.goopDefinitionTablesBuilt
                + ":rq" + goopState.goopReplayJobs + ":rb" + goopState.goopReplayBuilt
                + ":skc0"
                + ":ucd" + goopState.goopUncoverableReroutes
                + ":gx" + goopState.goopOpApplyFaults + ":gl" + goopState.goopOpsDeferredWhileLoading
                + ":gmm" + goopState.goopMissingManagerRejects + ":gko" + goopState.goopUnknownOpKindRejects
                + ":gdu" + goopState.goopUnresolvedDuplicateLogs
                // Round 3: op-family datagrams the receive backlog dropped (must stay 0 now that the
                // family is exempt from the soft budget), and how often the live flush was paced across
                // frames instead of bursting.
                + ":obd" + goopOpBacklogDrops + ":glp" + goopState.goopLiveFlushPaced
                // Round 3: how many journal ops the replay answers with a settle marker, and the id span
                // of the last such answer (see the resend builder).
                + ":erm" + goopState.goopExpiredReplayMarkers
                + ":sk0/0"
                + ":gds" + goopState.goopStaleDatagramDrops + ":glc" + goopState.goopLocalAuthorRejects
                + ":gao" + goopReplayAgedOps + ":gac" + goopReplayAgedCells
                + "/" + goopNativeAgeBoxSkips
                + ":tu" + goopState.goopTransformUnknowns
                // Source causality: `sc0` is a host cause that really was 0, `scr` is replayed adds
                // that handed the native entry a known cause instead of its -1 default, `scu` is
                // records whose form byte is an unknown format.
                + ":sc0" + goopState.goopSourceCauseZeroCaptured + ":scr" + goopState.goopSourceCauseReplays
                + ":scu" + goopState.goopCauseFormUnknowns
                // Per-epoch attribution (user ruling): the cumulative numbers above cannot say which
                // phase of a fight lost the ids.  `:epg` is the gap *of this epoch* and
                // `:epl<peak>f<frames>` carries the receive-pump leftovers of the same epoch
                // (`pumpLeftoverPeak` is a global max, so a per-epoch peak is tracked separately) - the
                // two sit next to each other so "the gap grew while the pump was overflowing" is one
                // line instead of two guesses.  `:eplast` is the epoch that just ended (stamps/applied/gap).
                + ":epn" + goopState.goopEpochIndex
                + ":eps" + (goopState.goopStamps - goopState.goopEpochStartStamps)
                + ":epr" + (goopState.goopOpsReceived - goopState.goopEpochStartOpsReceived)
                + ":epa" + (goopState.goopOpsApplied - goopState.goopEpochStartOpsApplied)
                + ":epk" + (goopState.goopOpsSkipped - goopState.goopEpochStartOpsSkipped)
                + ":epd" + (goopState.goopReplayDuplicates - goopState.goopEpochStartReplayDuplicates)
                + ":epw" + (goopState.goopOpsDeferredWhileLoading - goopState.goopEpochStartOpsDeferred)
                + ":epg" + (goopState.goopGapDetected - goopState.goopEpochStartGap)
                + ":epl" + pumpLeftoverEpochPeak + "f"
                + (pumpFramesWithLeftover - goopState.goopEpochStartPumpFrames)
                + ":eplast" + goopState.goopLastEpochStamps + "/" + goopState.goopLastEpochApplied + "/" + goopState.goopLastEpochGap
                // #254: per-cell classes.  Published (host) and native entry counts per kind, the
                // receive/apply/verify counts (client), then the exclusion buckets in the plan's
                // matrix order, the selftest injection count, hook failures and the per-epoch deltas.
                + ":gcpub" + goopState.goopCellPublishedAdd + "/" + goopState.goopCellPublishedRemove + "/"
                + goopState.goopCellPublishedIgnite + "/" + goopState.goopCellPublishedForceClear
                + ":gcnat" + goopNativeCellAdds + "/" + goopNativeCellRemoves + "/"
                + goopNativeCellIgnites + "/" + goopNativeCellForceClears
                + ":gcrecv" + goopState.goopCellRecvAdd + "/" + goopState.goopCellRecvRemove + "/"
                + goopState.goopCellRecvIgnite + "/" + goopState.goopCellRecvForceClear
                + ":gcapl" + goopState.goopCellAppliedAdd + "/" + goopState.goopCellAppliedRemove + "/"
                + goopState.goopCellAppliedIgnite + "/" + goopState.goopCellAppliedForceClear
                + ":gcvfy" + goopState.goopCellInjectedIgniteVerified + "/" + goopState.goopCellInjectedRemoveVerified
                + "/" + goopState.goopCellInjectedForceClearApplied
                + ":gcx" + goopState.goopCellFaults + "/" + goopState.goopCellRefused
                + ":gcex" + goopState.goopCellNestedPrim + "/" + goopState.goopCellNestedTransform + "/"
                + goopState.goopCellNestedAddPos + "/" + goopState.goopCellRmReadd + "/" + goopState.goopCellRmOp4 + "/"
                + goopState.goopCellRmForceClear + "/" + goopState.goopCellRmAbsent + "/" + goopState.goopCellRmOther + "/"
                + goopState.goopCellRmBulkSnapshot + "/" + goopState.goopCellApplySuppressed + "/"
                + goopState.goopCellInstallSuppressed + "/" + goopState.goopCellAddArgs + "/0/0/"
                + goopState.goopCellDedupe + "/" + goopState.goopCellNoDefinition
                + ":injected" + goopState.goopCellInjected + ":injTry" + goopState.goopCellSelfTestAttempts
                + ":cellHooks" + goopState.goopCellHookFailures + "/" + (goopState.goopCellCaptureUnsupported ? 1 : 0)
                + ":epgc" + (goopState.goopCellPublishedAdd - goopState.goopEpochStartCellPubAdd) + "/"
                + (goopState.goopCellPublishedRemove - goopState.goopEpochStartCellPubRemove) + "/"
                + (goopState.goopCellPublishedIgnite - goopState.goopEpochStartCellPubIgnite) + "/"
                + (goopState.goopCellPublishedForceClear - goopState.goopEpochStartCellPubForceClear) + "n"
                + (goopNativeCellAdds - goopState.goopEpochStartCellNatAdd) + "/"
                + (goopNativeCellRemoves - goopState.goopEpochStartCellNatRemove) + "/"
                + (goopNativeCellIgnites - goopState.goopEpochStartCellNatIgnite) + "/"
                + (goopNativeCellForceClears - goopState.goopEpochStartCellNatForceClear)
                + ":epgcL" + goopState.goopLastEpochCellPubAdd + "/" + goopState.goopLastEpochCellPubRemove + "/"
                + goopState.goopLastEpochCellPubIgnite + "/" + goopState.goopLastEpochCellPubForceClear + "n"
                + goopState.goopLastEpochCellNatAdd + "/" + goopState.goopLastEpochCellNatRemove + "/"
                + goopState.goopLastEpochCellNatIgnite + "/" + goopState.goopLastEpochCellNatForceClear
                + ", " + DescribeGoopNative()
                + ", " + DescribeGoopBaseline()
                + DescribeGoopBaselineAssembly()
                + " " + DescribeCorpseSync();
        }
    }
}
