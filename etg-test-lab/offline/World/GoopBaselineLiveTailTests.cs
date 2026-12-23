using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal static class BraveTime
    {
        internal static float ScaledTimeSinceStartup { get { return Time.unscaledTime; } }
    }
    internal struct Vector2
    {
        internal float x, y;
        internal Vector2(float x, float y) { this.x = x; this.y = y; }
    }
    internal sealed class GameManager
    {
        internal static readonly GameManager Instance = new GameManager();
        internal bool IsLoadingLevel;
    }
    internal sealed partial class GoopDefinition
    {
        internal bool usesLifespan = true;
        internal float lifespan = 10, fadePeriod;
    }
    internal sealed partial class DeadlyDeadlyGoopManager
    {
        // Only AddCell is exercised. Other Unity-native entries are explicit untested
        // boundaries and throw if this fixture accidentally enters them.
        internal void AddGoopCircle(Vector2 a, float b, int c, bool d, int e) { throw new NotSupportedException(); }
        internal void AddGoopRing(Vector2 a, float b, float c, int d, bool e, int f) { throw new NotSupportedException(); }
        internal void AddGoopLine(Vector2 a, Vector2 b, float c) { throw new NotSupportedException(); }
        internal void AddGoopRect(Vector2 a, Vector2 b) { throw new NotSupportedException(); }
        internal void RemoveGoopCircle(Vector2 a, float b) { throw new NotSupportedException(); }
        internal void IgniteGoopCircle(Vector2 a, float b) { throw new NotSupportedException(); }
        internal void FreezeGoopCircle(Vector2 a, float b) { throw new NotSupportedException(); }
        internal void ElectrifyGoopCircle(Vector2 a, float b) { throw new NotSupportedException(); }
        internal void IgniteGoopLine(Vector2 a, Vector2 b, float c) { throw new NotSupportedException(); }
        internal void FreezeGoopLine(Vector2 a, Vector2 b, float c) { throw new NotSupportedException(); }
        internal void ElectrifyGoopLine(Vector2 a, Vector2 b, float c) { throw new NotSupportedException(); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private readonly List<byte[]> liveTailBroadcasts = new List<byte[]>();
        private readonly Queue<SendResult> liveTailSendResults = new Queue<SendResult>();
        private readonly List<string> liveTailNativeWrites = new List<string>();
        private int liveTailSendAttempts;
        private object currentFloorDescriptor = new object();
        private float followLoadTimer = -1f;
#if TYPED_GOOP_ADAPTER
        private bool goopNativeAdapterReady = true;
#else
        private sealed class GoopNativeLens { internal bool supported = true; }
        private GoopNativeLens goopLens = new GoopNativeLens();
#endif
        private Peer FindPeerBySlot(int slot)
        {
            foreach (Peer peer in peers.Values) if (peer.assignedSlot == slot) return peer;
            return null;
        }
        // World/SDK admission and delivery are explicit queue boundaries; packet bytes,
        // op ids, gate decisions, host request slots and codec are untouched product slices.
        private void BroadcastWorldPacket(byte[] packet) { liveTailBroadcasts.Add(packet); }
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle target)
        {
            liveTailSendAttempts++;
            SendResult result = liveTailSendResults.Count > 0 ? liveTailSendResults.Dequeue() : SendResult.Sent;
            if (result == SendResult.Sent || result == SendResult.BufferConsumed) sent.Add(packet);
            return result;
        }
        // TickGoop's unrelated clock/definition/capture-hook branches are not under test.
        private void CheckGoopRepairResidual() { }
        private void MaybeRunGoopCellCaptureSelfTest() { }
        private void TickGoopDefinitions() { }
#if GOOP_RECEIVE_QUEUE && GOOP_DEFINITION_IDENTITY
        private static GoopDefinitionKey VerifyGoopDefinitionForFrame(GoopDefinition definition)
        { return new GoopDefinitionKey(definition.name, GoopDefinitionFingerprint(definition)); }
#endif
        private void ReceiveLiveTailOps(byte[] packet)
        {
            HandleGoopOps(packet);
#if GOOP_RECEIVE_QUEUE
            DrainReceivedGoopOps();
#endif
        }
        private bool GoopReplayCellAdd(DeadlyDeadlyGoopManager manager, IntVector2 cell, float fraction)
        {
            manager.Cells[cell] = new GoopNativeCell { occupied = true,
                remainingLifespan = manager.goopDefinition.lifespan * fraction };
            liveTailNativeWrites.Add(cell.x + "," + cell.y + "@" + Time.unscaledTime);
            return true;
        }
        private bool GoopReplayCellRemove(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        { throw new NotSupportedException(); }
        private bool GoopReplayCellIgnite(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        { throw new NotSupportedException(); }
        private bool GoopReplayCellForceClear(int x, int y) { throw new NotSupportedException(); }
        private bool GoopNativeCellState(DeadlyDeadlyGoopManager manager, IntVector2 cell, out bool exists, out bool fire)
        { exists = manager.Cells.Contains(cell); fire = false; return true; }
        private int GoopNativeAgeCells(DeadlyDeadlyGoopManager manager, GoopOpWire op, float age, float lifespan)
        {
            IntVector2 position = new IntVector2((int)op.ax, (int)op.ay);
            if (!manager.Cells.Contains(position)) return 0;
            GoopNativeCell cell = (GoopNativeCell)manager.Cells[position];
            cell.remainingLifespan -= age;
            manager.Cells[position] = cell;
            return 1;
        }

        internal static void LiveTailChain(bool pendingHigherCut, bool pendingBaselineOnly = false,
            bool higherRequestLast = false)
        {
            EtgMultiplayerPlugin host = Client(true);
            host.hosting = true;
            host.IsClient = false;
            host.nextGoopOpId = 21;
            Peer connection = new Peer { assignedSlot = 1, incarnationId = Guid.NewGuid() };
            host.peers[new PeerHandle { id = 1 }] = connection;
            DeadlyDeadlyGoopManager[] hostManagers = {
                DeadlyDeadlyGoopManager.Managers[host.goopDefinitions[0]],
                DeadlyDeadlyGoopManager.Managers[host.goopDefinitions[1]] };
            hostManagers[0].Cells[new IntVector2(0, 0)] =
                new GoopNativeCell { occupied = true, remainingLifespan = 10 };
            hostManagers[0].Cells[new IntVector2(16, 0)] =
                new GoopNativeCell { occupied = true, remainingLifespan = 10 };
            host.StartGoopCutJob(0, null, true);
            for (int step = 0; step < 40 && host.goopCutStage == GoopCutStageCollect; step++)
                host.GoopBaselineCutCollectStep();
            Check(host.goopCutStage == GoopCutStagePrepare, "actual cut collected before pin");
            host.GoopBaselineCutPrepareStep();
            Check(host.goopCutStage == GoopCutStageEncode && host.goopCutOpCut == 20,
                "actual Prepare pinned N=20 with two chunks still unencoded");
            host.GoopBaselineCutEncodeStep();
            Check(host.goopCutStage == GoopCutStageEncode && host.goopCutOrderIndex < host.goopCutOrder.Count,
                "at least one Encode frame remains before live flush");
            // Capture hooks are NOT exercised: this is a native captured-record input.
            // It uses the actual GoopOp type; actual TickGoop assigns wire sequence/builds
            // bytes and clears its batch. The journal/batch input is not a handwritten codec.
            GoopOp postCut = new GoopOp { op = GoopWire.OpAddCell, definitionIndex = 0,
                opId = host.nextGoopOpId++, tick = host.goopHostTick,
                ax = 88, ay = 88, bx = 1, recordedAt = 0, lifespanSeconds = 10 };
            host.goopJournal.Add(postCut);
            host.goopBatch.Add(postCut);
            host.goopFlushAt = 0;
            host.GoopReplayCellAdd(hostManagers[0], new IntVector2(88, 88), 1);
            Time.frameCount++;
            host.TickGoop();
            Check(host.liveTailBroadcasts.Count == 1 && host.goopBatch.Count == 0,
                "actual TickGoop flushed post-cut op while snapshot Encode unfinished");
            byte[] live = host.liveTailBroadcasts[0];
            for (int step = 0; step < 40 && host.goopCutStage == GoopCutStageEncode; step++)
                host.GoopBaselineCutEncodeStep();
            Check(host.goopCutStage == GoopCutStageFinalize, "actual Encode finished");
            host.GoopBaselineCutFinalizeStep();
            Check(host.openedSnapshot.Count >= 4 && GoopWire.ReadUInt64(host.openedSnapshot[0], 28) == 20,
                "actual Finalize preserved pinned N despite live id21");
            List<byte[]> snapshot = new List<byte[]>(host.openedSnapshot);

            EtgMultiplayerPlugin client = Client(true);
            DeadlyDeadlyGoopManager[] clientManagers = {
                DeadlyDeadlyGoopManager.Managers[client.goopDefinitions[0]],
                DeadlyDeadlyGoopManager.Managers[client.goopDefinitions[1]] };
            Check(!object.ReferenceEquals(hostManagers[0], clientManagers[0]), "host/client native maps are distinct");
            client.ReceiveLiveTailOps(live);
            Check(client.appliedGoopOpPrefix == 0 && client.goopCutApplied == 21
                && client.goopUnresolvedOpIds.Count == 20 && client.goopNextExpectedOpId == 22
                && clientManagers[0].Cells.Contains(new IntVector2(88, 88)),
                "actual Handle/Apply created terrain and P=0<=N20<M21 with twenty holes");
            client.HandleGoopBaselineBegin(snapshot[0]);
            Console.WriteLine("LIVE_ADMISSION pendingHigherCut={0} P={1} N=20 M={2} holes={3} accepted={4}",
                pendingHigherCut, client.appliedGoopOpPrefix, client.goopCutApplied,
                client.goopUnresolvedOpIds.Count, client.clientGoopBaselineId != 0);
            if (client.clientGoopBaselineId == 0)
                throw new Exception("TARGET live-tail-obsolete-highest-gate-rejected-P<=N<M");
            byte[] pendingRequest = null;
            if (pendingHigherCut)
            {
                Peer other = new Peer { assignedSlot = 2, incarnationId = Guid.NewGuid() };
                host.peers[new PeerHandle { id = 2 }] = other;
                host.liveTailBroadcasts.Clear();
                host.HandleGoopRequest(GoopWire.BuildRequest(1, 0,
                    GoopWire.RequestWantReplay, ProtocolRevision), other);
                host.TickGoopResend();
                host.TickGoopResend();
                Check(host.goopSettleMarkersBuilt == 20 && host.liveTailBroadcasts.Count == 2,
                    "actual other-peer request produced broadcast settle band1..20");
                foreach (byte[] markers in host.liveTailBroadcasts) client.ReceiveLiveTailOps(markers);
                Check(client.appliedGoopOpPrefix == 21 && client.GoopCut() == 21,
                    "host evicted-id markers complete prefix while older snapshot is assembling");
                client.TickGoopRequest();
                Check(client.sent.Count == 1, "actual initial-floor request emitted during assembly");
                pendingRequest = client.sent[0];
                ushort pendingFloor;
                uint pendingCut;
                byte pendingWant;
                GoopWireError pendingError;
                Check(GoopWire.TryReadRequest(pendingRequest, ProtocolRevision, out pendingFloor,
                    out pendingCut, out pendingWant, out pendingError) && pendingCut == 21
                    && (pendingWant & GoopWire.RequestWantReplay) != 0,
                    "actual client request owns pre-install cut21");
                if (pendingBaselineOnly)
                {
                    Time.unscaledTime = Time.realtimeSinceStartup = 3.1f;
                    client.TickGoopRepair();
                    Check(client.goopBaselineAssemblyTimeouts == 1 && client.sent.Count == 2,
                        "actual assembly watchdog sent baseline-only request before old snapshot completes");
                    pendingRequest = client.sent[1];
                    Check(GoopWire.TryReadRequest(pendingRequest, ProtocolRevision, out pendingFloor,
                        out pendingCut, out pendingWant, out pendingError) && pendingCut == 21
                        && (pendingWant & GoopWire.RequestWantBaseline) != 0
                        && (pendingWant & GoopWire.RequestWantReplay) == 0,
                        "actual watchdog repair owns higher baseline-only cut21");
                }
            }
            // A removal delivered during assembly must take the actual busy refusal.
            bool repairable;
            bool acceptedRemoval = client.ApplyGoopOp(new GoopOpWire { opId = 22,
                definitionIndex = 0, kind = GoopWire.OpRemoveCell, remainingTicks = 100,
                ax = 88, ay = 88 }, false, out repairable);
            Check(!acceptedRemoval && repairable && clientManagers[0].Cells.Contains(new IntVector2(88, 88)),
                "actual busy gate refuses terrain-dependent removal without entering native boundary");
#if GOOP_RECEIVE_QUEUE
            GoopOpWire expiredAtCut = new GoopOpWire { opId = 20, kind = GoopWire.OpAddCell,
                remainingTicks = 1, ax = 99, ay = 99, bx = 1f };
            client.HandleGoopOps(GoopWire.BuildOps(new List<GoopOpWire> { expiredAtCut }, 1, 1, true, ProtocolRevision));
            Check(client.pendingGoopOps.Count == 1, "covered finite op waits in receive FIFO during baseline install");
#endif
            Feed(client, snapshot, 1);
            for (int step = 0; step < 40 && client.clientGoopBaselinePhase != GoopBaselinePhaseIdle; step++)
                client.TickGoopBaselineInstall();
            Check(client.goopBaselineApplied == 1 && clientManagers[0].Cells.Count == 2
                && clientManagers[0].Cells.Contains(new IntVector2(0, 0))
                && clientManagers[0].Cells.Contains(new IntVector2(16, 0))
                && !clientManagers[0].Cells.Contains(new IntVector2(88, 88)),
                "actual Install/Sweep removed previously live id21 terrain, kept actual snapshot terrain");
            Check(client.appliedGoopOpPrefix == 20 && client.goopCutApplied == 20
                && client.goopNextExpectedOpId == 21 && client.goopUnresolvedOpIds.Count == 0
                && !client.IsGoopOpApplied(21) && client.goopRepairPending,
                "actual Publish reset post-cut dedup/holes and armed tail");
            Console.WriteLine("AFTER_INSTALL occupancy={0} P={1} M={2} expected={3} holes={4}",
                clientManagers[0].Cells.Count, client.appliedGoopOpPrefix, client.goopCutApplied,
                client.goopNextExpectedOpId, client.goopUnresolvedOpIds.Count);
            client.sent.Clear();
            client.liveTailSendResults.Enqueue(SendResult.WouldBlock);
            client.liveTailSendResults.Enqueue(SendResult.Sent);
            Time.unscaledTime += 1;
            Time.realtimeSinceStartup = Time.unscaledTime;
#if GOOP_RECEIVE_QUEUE
            Check(client.pendingGoopOps.Count == 0, "actual install pruned the waiting op at the published cut");
            expiredAtCut.opId = 19;
            client.HandleGoopOps(GoopWire.BuildOps(new List<GoopOpWire> { expiredAtCut }, 2, 1, true, ProtocolRevision));
            Time.unscaledTime += 0.1f;
            Time.realtimeSinceStartup = Time.unscaledTime;
            long beforeExpired = client.goopExpiredReplayRejects;
            long beforeDuplicates = client.goopReplayDuplicates;
            client.TickGoop();
            Check(client.pendingGoopOps.Count == 0 && client.goopExpiredReplayRejects == beforeExpired
                && client.goopReplayDuplicates == beforeDuplicates + 1 && client.goopRepairPending,
                "late covered op is a duplicate before expiry and does not cancel the installed tail");
#endif
            client.TickGoopRepair();
            Check(client.liveTailSendAttempts == 1 && client.sent.Count == 0 && client.goopRepairPending,
                "actual #851 repair path keeps pending on WouldBlock");
            Time.unscaledTime += 0.51f;
            Time.realtimeSinceStartup = Time.unscaledTime;
            client.TickGoopRepair();
            Check(client.liveTailSendAttempts == 2 && client.sent.Count == 1 && !client.goopRepairPending,
                "actual cadence retries and accepted boundary queues one request");
            byte[] request = client.sent[0];
            ushort requestedFloor;
            uint requestedCut;
            byte want;
            GoopWireError requestError;
            Check(GoopWire.TryReadRequest(request, ProtocolRevision, out requestedFloor,
                out requestedCut, out want, out requestError) && requestedCut == 20
                && (want & GoopWire.RequestWantReplay) != 0,
                "actual TickRepair requested post-install cut20 tail");
            // Restore this host's catalog binding before its handler/tick; no client
            // cells are ever placed in the host catalog. This models separate processes.
            DeadlyDeadlyGoopManager.Managers.Clear();
            for (int i = 0; i < hostManagers.Length; i++)
                DeadlyDeadlyGoopManager.Managers[host.goopDefinitions[i]] = hostManagers[i];
            host.liveTailBroadcasts.Clear();
            if (pendingHigherCut && !higherRequestLast)
                host.HandleGoopRequest(pendingRequest, connection);
            host.HandleGoopRequest(request, connection);
            if (pendingHigherCut && higherRequestLast)
                host.HandleGoopRequest(pendingRequest, connection);
            Check(host.goopHostRequests[1].peer == connection && host.goopHostRequests[1].hasReplay,
                "actual host handler queued replay slot");
            if (pendingBaselineOnly)
                Check(host.goopHostRequests[1].hasBaseline,
                    "actual handler admitted higher baseline-only request alongside lower replay cut");
            Console.WriteLine("HOST_SLOT requested=20 coalesced={0} arrivals={1} higherPending={2}",
                host.goopHostRequests[1].cut, host.goopHostRequests[1].arrivals, pendingHigherCut);
            host.TickGoopResend();
            host.TickGoopResend();
            Console.WriteLine("HOST_TAIL broadcasts={0} handled={1} active={2} queuedPeer={3}",
                host.liveTailBroadcasts.Count, host.goopHostRequestHandled,
                host.goopReplayJobActive, host.goopHostRequests[1].peer != null);
            DeadlyDeadlyGoopManager.Managers.Clear();
            for (int i = 0; i < clientManagers.Length; i++)
                DeadlyDeadlyGoopManager.Managers[client.goopDefinitions[i]] = clientManagers[i];
            if (host.liveTailBroadcasts.Count == 0)
                throw new Exception("TARGET installed-tail-request-must-not-be-coalesced-away");
            byte[] replay = host.liveTailBroadcasts[0];
            uint replaySequence;
            List<GoopOpWire> replayOps;
            GoopWireError replayError;
            Check(GoopWire.TryReadOps(replay, ProtocolRevision, 2, out replaySequence, out replayOps, out replayError)
                && replayOps.Count == 1 && replayOps[0].opId == 21
                && replay[GoopWire.OpsFlagsOffset] == GoopWire.OpsFlagReplay,
                "actual Start/Build/Resend preserved id21 and replay flag");
            client.ReceiveLiveTailOps(replay);
            Check(clientManagers[0].Cells.Count == 3 && clientManagers[0].Cells.Contains(new IntVector2(88, 88))
                && client.appliedGoopOpPrefix == 21 && client.goopCutApplied == 21
                && client.goopNextExpectedOpId == 22 && client.goopUnresolvedOpIds.Count == 0,
                "actual replay restored swept post-cut terrain and contiguous metadata");
            GoopNativeCell recovered = (GoopNativeCell)clientManagers[0].Cells[new IntVector2(88, 88)];
            Check(Math.Abs(recovered.remainingLifespan - (10 - Time.unscaledTime)) < 0.1f
                && client.goopReplayAgedOps == 1, "actual replay age calculation reaches modeled native-age boundary");
            int writes = client.liveTailNativeWrites.Count;
            long duplicates = client.goopReplayDuplicates;
            client.ReceiveLiveTailOps(replay);
            GoopNativeCell duplicate = (GoopNativeCell)clientManagers[0].Cells[new IntVector2(88, 88)];
            Check(client.liveTailNativeWrites.Count == writes && client.goopReplayDuplicates == duplicates + 1
                && duplicate.remainingLifespan == recovered.remainingLifespan && clientManagers[0].Cells.Count == 3,
                "duplicate actual replay neither writes nor refreshes modeled lifespan");
            Check(!host.goopReplayJobActive && (pendingBaselineOnly
                ? host.goopHostRequests[1].peer == connection && host.goopHostRequests[1].hasBaseline
                    && !host.goopHostRequests[1].hasReplay
                : host.goopHostRequests[1].peer == null),
                "actual replay job consumes only replay and retains any pending baseline work");
            Console.WriteLine("RECOVERED occupancy={0} P={1} holes={2} life={3} writes={4} dup={5} ids=21/21",
                clientManagers[0].Cells.Count, client.appliedGoopOpPrefix, client.goopUnresolvedOpIds.Count,
                duplicate.remainingLifespan, writes, client.goopReplayDuplicates);
        }
    }

    internal static class GoopBaselineLiveTailMain
    {
        private static int Main()
        {
            Console.WriteLine("BOUNDARY native-record capture input, native AddCell/age/maps, clock/catalog and World/SDK queues are models; actual flush/codec/admission/install/repair/hostjournal/replay slices");
            Console.WriteLine("NOTRUN capture hooks; evicted/settled-marker terrain; whole Session; Unity/VFX/pixels/Steam; legacy S3 wrappers");
            try { EtgMultiplayerPlugin.LiveTailChain(false); }
            catch (Exception error) {
                Console.WriteLine("FAIL live-tail-chain " + error);
                Console.WriteLine("NOTRUN admission-controls and pending-higher-cut (first case stopped)");
                return 1;
            }
            Console.WriteLine("PASS live-tail-chain");
            int failures = 0;
            try { EtgMultiplayerPlugin.AdmissionControls(); Console.WriteLine("PASS existing-admission-controls"); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL existing-admission-controls " + error); }
#if !LIVE_TAIL_ORDINARY_ONLY
            try { EtgMultiplayerPlugin.LiveTailChain(true); Console.WriteLine("PASS pending-higher-cut-live-tail"); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL pending-higher-cut-live-tail " + error); }
#else
            Console.WriteLine("NOTRUN pending-higher-cut; ASSUMPTION ordinary chain has no pre-existing higher-cut slot; normal higher-cut client precondition unverified; previous whole-fixture FAIL remains, not refuted");
#endif
            Console.WriteLine("GOOP853_LIVE_TAIL failures={0}; full Session/native NOTRUN", failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
