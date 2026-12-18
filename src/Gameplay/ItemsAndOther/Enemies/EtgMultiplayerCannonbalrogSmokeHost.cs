using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : CannonbalrogSmokeTransport.IHost, CannonbalrogSmokeCaptureService.IHost
    {
        // CacheCensus enumerates this exact nested holder and its real dictionary.
        private sealed class CannonbalrogSmokeTransportState
        {
            internal readonly Dictionary<ushort, CannonbalrogSmokeTransport.CannonbalrogSmokeStream> cannonbalrogSmokeStreams =
                new Dictionary<ushort, CannonbalrogSmokeTransport.CannonbalrogSmokeStream>();
            internal readonly CannonbalrogSmokeTransport Receiver;
            internal CannonbalrogSmokeTransportState()
            {
                Receiver = new CannonbalrogSmokeTransport(cannonbalrogSmokeStreams);
            }
        }

        private readonly CannonbalrogSmokeTransportState cannonbalrogSmokeTransportState = new CannonbalrogSmokeTransportState();
        private CannonbalrogSmokeTransport cannonbalrogSmokeTransport { get { return cannonbalrogSmokeTransportState.Receiver; } }

        bool CannonbalrogSmokeTransport.IHost.IsClient { get { return IsClient; } }
        bool CannonbalrogSmokeTransport.IHost.SessionStarted { get { return sessionStarted; } }
        int CannonbalrogSmokeTransport.IHost.MyFloor { get { return myFloor; } }
        bool CannonbalrogSmokeTransport.IHost.CanCreateEnemyDummies() { return CanCreateEnemyDummies(); }
        bool CannonbalrogSmokeTransport.IHost.IsEnemyTombstoned(ushort id) { return IsEnemyTombstoned(id); }
        AIActor CannonbalrogSmokeTransport.IHost.ResolveTemplate() { return ResolveEnemyResourcePrefab(CannonbalrogSmokeResources.Guid) as AIActor; }
        void CannonbalrogSmokeTransport.IHost.LogBoth(string message) { LogBoth(message); }

        bool CannonbalrogSmokeTransport.IHost.TryGetReplica(ushort id, out CannonbalrogSmokeTransport.Replica replica)
        {
            EnemyState state;
            bool found = enemyStates.TryGetValue(id, out state);
            replica = state == null ? new CannonbalrogSmokeTransport.Replica()
                : new CannonbalrogSmokeTransport.Replica(state.actor, state.floor, state.net);
            return found;
        }

        private void HandleCannonbalrogSmoke(byte[] data) { cannonbalrogSmokeTransport.HandleCannonbalrogSmoke(this, ProtocolRevision, data); }
        private void TickCannonbalrogSmokeStreams() { cannonbalrogSmokeTransport.TickCannonbalrogSmokeStreams(this); }
        private void ClearCannonbalrogSmokeStreams() { cannonbalrogSmokeTransport.ClearCannonbalrogSmokeStreams(); }

        private bool CanCaptureCannonbalrogSmoke()
        {
            return !IsClient && hosting && sessionStarted && CanCreateEnemyDummies();
        }

        private CannonbalrogSmokeCaptureService SmokeCaptureService { get { return cannonbalrogSmokeHostState.Capture; } }
        private void TickCannonbalrogSmokeCaptures() { SmokeCaptureService.TickCannonbalrogSmokeCaptures(this); }
        private void ClearCannonbalrogSmokeCaptures() { SmokeCaptureService.ClearCannonbalrogSmokeCaptures(this); }

        bool CannonbalrogSmokeCaptureService.IHost.CanCapture() { return CanCaptureCannonbalrogSmoke(); }
        bool CannonbalrogSmokeCaptureService.IHost.HasLiveBosses { get { return HasLiveBosses; } }
        int CannonbalrogSmokeCaptureService.IHost.Floor { get { return hostFloorCounter; } }
        bool CannonbalrogSmokeCaptureService.IHost.IsTombstoned(int id) { return IsEnemyTombstoned(id); }
        Coroutine CannonbalrogSmokeCaptureService.IHost.Start(System.Collections.IEnumerator routine) { return StartCoroutine(routine); }
        void CannonbalrogSmokeCaptureService.IHost.Stop(Coroutine routine) { StopCoroutine(routine); }
        void CannonbalrogSmokeCaptureService.IHost.Log(string message) { LogBoth(message); }
        private static CannonbalrogSmokeCaptureService.Owner SmokeCaptureOwner(EnemyState state)
        {
            return state == null ? new CannonbalrogSmokeCaptureService.Owner()
                : new CannonbalrogSmokeCaptureService.Owner(state.floor, state.actor);
        }
        bool CannonbalrogSmokeCaptureService.IHost.TryGetOwner(int id, out CannonbalrogSmokeCaptureService.Owner owner)
        {
            EnemyState state;
            bool found = enemyStates.TryGetValue(id, out state);
            owner = SmokeCaptureOwner(state);
            return found;
        }
        void CannonbalrogSmokeCaptureService.IHost.SampleOwners(CannonbalrogSmokeCaptureService service)
        {
            foreach (var pair in enemyStates) service.SampleOwner(this, pair.Key, SmokeCaptureOwner(pair.Value));
        }

        private sealed class CannonbalrogSmokeHostState
        {
            // Keep the live map visible to the one-level CacheCensus holder walk.
            private readonly Dictionary<int, CannonbalrogSmokeCaptureService.CannonbalrogSmokeCapture> cannonbalrogSmokeCaptures =
                new Dictionary<int, CannonbalrogSmokeCaptureService.CannonbalrogSmokeCapture>();
            internal readonly CannonbalrogSmokeCaptureService Capture;
            internal CannonbalrogSmokeHostState()
            {
                Capture = new CannonbalrogSmokeCaptureService(cannonbalrogSmokeCaptures);
            }
            public readonly CannonbalrogSmokeSender cannonbalrogSmokeSender = new CannonbalrogSmokeSender();
            public readonly List<PeerHandle> cannonbalrogSmokePeers = new List<PeerHandle>();
            public object cannonbalrogSmokeWorld;
            public Guid cannonbalrogSmokeSession;
            public uint cannonbalrogSmokeEpoch, cannonbalrogSmokePumpFrame;
            public int cannonbalrogSmokeFloor, cannonbalrogSmokeHostErrors;
            public bool cannonbalrogSmokeHostBound, cannonbalrogSmokePumped;
            public float cannonbalrogSmokeHostClock;
            public float cannonbalrogSmokeHostDiagAt;
            public Func<PeerHandle, byte[], SendResult> cannonbalrogSmokeSend;
        }

        private readonly CannonbalrogSmokeHostState cannonbalrogSmokeHostState = new CannonbalrogSmokeHostState();

        private void TickCannonbalrogSmokeSender()
        {
            var gm = GameManager.Instance;
            if (!CanCaptureCannonbalrogSmoke() || gm == null || gm.IsLoadingLevel || gm.Dungeon == null
                || sessionEpoch == 0 || wireSessionId == Guid.Empty)
            {
                if (cannonbalrogSmokeHostState.cannonbalrogSmokeHostBound) ClearCannonbalrogSmokeCaptures();
                ClearCannonbalrogSmokeSender();
                return;
            }
            float now = Time.unscaledTime;
            if (!CannonbalrogSmokeWire.Finite(now) || now < cannonbalrogSmokeHostState.cannonbalrogSmokeHostClock) return;
            if (cannonbalrogSmokeHostState.cannonbalrogSmokeHostBound && (!object.ReferenceEquals(cannonbalrogSmokeHostState.cannonbalrogSmokeWorld, gm.Dungeon)
                || cannonbalrogSmokeHostState.cannonbalrogSmokeFloor != hostFloorCounter || cannonbalrogSmokeHostState.cannonbalrogSmokeEpoch != sessionEpoch
                || cannonbalrogSmokeHostState.cannonbalrogSmokeSession != wireSessionId))
            {
                // Never wrap a previous scope's borrowed capture in the new envelope.
                ClearCannonbalrogSmokeCaptures();
                ClearCannonbalrogSmokeSender();
            }
            cannonbalrogSmokeHostState.cannonbalrogSmokeHostBound = true;
            cannonbalrogSmokeHostState.cannonbalrogSmokeWorld = gm.Dungeon;
            cannonbalrogSmokeHostState.cannonbalrogSmokeFloor = hostFloorCounter;
            cannonbalrogSmokeHostState.cannonbalrogSmokeEpoch = sessionEpoch;
            cannonbalrogSmokeHostState.cannonbalrogSmokeSession = wireSessionId;
            cannonbalrogSmokeHostState.cannonbalrogSmokeHostClock = now;
            if (SmokeCaptureService.Count == 0 && cannonbalrogSmokeHostState.cannonbalrogSmokeSender.Count == 0) return;
            if (cannonbalrogSmokeHostState.cannonbalrogSmokePumped && cannonbalrogSmokeHostState.cannonbalrogSmokePumpFrame == workGovernor.FrameId) return;
            cannonbalrogSmokeHostState.cannonbalrogSmokePumped = true;
            cannonbalrogSmokeHostState.cannonbalrogSmokePumpFrame = workGovernor.FrameId;
            cannonbalrogSmokeHostState.cannonbalrogSmokePeers.Clear();
            foreach (var pair in peers)
                if (pair.Value.assignedSlot > 0 && pair.Value.assignedSlot <= CannonbalrogSmokeSender.MaxPeers
                    && pair.Value.lastRx < PeerTimeout)
                    cannonbalrogSmokeHostState.cannonbalrogSmokePeers.Add(pair.Key);
            if (!cannonbalrogSmokeHostState.cannonbalrogSmokeSender.SetPeers(cannonbalrogSmokeHostState.cannonbalrogSmokePeers))
            {
                ClearCannonbalrogSmokeSender();
                return;
            }
            cannonbalrogSmokeHostState.cannonbalrogSmokeSender.Expire(now);
            LogCannonbalrogSmokeHost(now);
            if (cannonbalrogSmokeHostState.cannonbalrogSmokePeers.Count == 0) return;
            workGovernor.Enter(FrameWorkGovernor.PhaseMesh, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            try
            {
                bool pumped = false;
                // End frames cancel old flights before service. Do not spend the
                // next send opportunity on another full snapshot compression.
                for (int pass = 0; pass < 2; pass++)
                {
                    if (pass == 1 && cannonbalrogSmokeHostState.cannonbalrogSmokeSender.HasPending)
                    {
                        PumpCannonbalrogSmokeSender(now);
                        pumped = true;
                    }
                    foreach (var capture in SmokeCaptureService.Values)
                    {
                        if (capture.frame == null || capture.frame.Ended != (pass == 0)) continue;
                        if (capture.floor != hostFloorCounter || capture.frame == null
                            || capture.queuedSequence == capture.frame.Sequence
                            || now < capture.sampledAt || now - capture.sampledAt >= CannonbalrogSmokeSender.SendSeconds)
                            continue;
                        double estimate, start;
                        if (!ReserveCannonbalrogSmokeWork(out estimate, out start)) break;
                        try
                        {
                            // Queue makes an owned encoding before the next native sample
                            // can reuse these borrowed particle arrays.
                            if (cannonbalrogSmokeHostState.cannonbalrogSmokeSender.Queue(capture.frame, now, capture.sampledAt))
                                capture.queuedSequence = capture.frame.Sequence;
                        }
                        finally { SettleCannonbalrogSmokeWork(estimate, start); }
                    }
                }
                if (!pumped) PumpCannonbalrogSmokeSender(now);
            }
            catch (Exception error)
            {
                if (++cannonbalrogSmokeHostState.cannonbalrogSmokeHostErrors <= 8)
                    try { LogBoth("Cannonbalrog smoke send failed: " + error); } catch { }
            }
            finally { workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency)); }
        }

        private void PumpCannonbalrogSmokeSender(float now)
        {
            if (cannonbalrogSmokeHostState.cannonbalrogSmokeSend == null) cannonbalrogSmokeHostState.cannonbalrogSmokeSend = SendCannonbalrogSmokePacket;
            cannonbalrogSmokeHostState.cannonbalrogSmokeSender.Pump(now, ProtocolRevision, CannonbalrogSmokeSender.MaxDatagramsPerPump,
                CannonbalrogSmokeSender.MaxDatagramsPerPump * WireProtocol.MaxInnerPayload, cannonbalrogSmokeHostState.cannonbalrogSmokeSend);
        }

        private void LogCannonbalrogSmokeHost(float now)
        {
            if (SmokeCaptureService.Count == 0 || now - cannonbalrogSmokeHostState.cannonbalrogSmokeHostDiagAt < 10f) return;
            cannonbalrogSmokeHostState.cannonbalrogSmokeHostDiagAt = now;
            try
            {
                LogBoth("Cannonbalrog smoke host peers=" + cannonbalrogSmokeHostState.cannonbalrogSmokePeers.Count
                    + " queued=" + cannonbalrogSmokeHostState.cannonbalrogSmokeSender.QueuedFrames
                    + " encodedBytes=" + cannonbalrogSmokeHostState.cannonbalrogSmokeSender.QueuedEncodedBytes
                    + " peakEncodedBytes=" + cannonbalrogSmokeHostState.cannonbalrogSmokeSender.PeakEncodedBytes
                    + " peakChunks=" + cannonbalrogSmokeHostState.cannonbalrogSmokeSender.PeakChunks
                    + " adapterPackets=" + cannonbalrogSmokeHostState.cannonbalrogSmokeSender.AcceptedDatagrams
                    + " adapterInnerBytes=" + cannonbalrogSmokeHostState.cannonbalrogSmokeSender.AcceptedBytes
                    + " adapterFlights=" + cannonbalrogSmokeHostState.cannonbalrogSmokeSender.AdapterCompletedFlights
                    + " expired=" + cannonbalrogSmokeHostState.cannonbalrogSmokeSender.ExpiredBlobs
                    + " aborted=" + cannonbalrogSmokeHostState.cannonbalrogSmokeSender.AbortedFlights
                    + " retainedBytes=" + cannonbalrogSmokeHostState.cannonbalrogSmokeSender.RetainedBytes);
                int reported = 0;
                foreach (var capture in SmokeCaptureService.Values)
                {
                    if (reported++ == 8) break;
                    LogBoth("Cannonbalrog smoke sample id=" + capture.id + " samples=" + capture.samples
                        + " peakMain=" + capture.peakMain + " peakTrail=" + capture.peakTrail
                        + " peakRoom=" + capture.peakRoom + " ended=" + capture.closed);
                }
            }
            catch { }
        }

        private bool ReserveCannonbalrogSmokeWork(out double estimate, out double start)
        {
            start = (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            estimate = workGovernor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk);
            if (workGovernor.TryReserveWork(FrameWorkGovernor.WorkClassBulk, estimate, start)) return true;
            workGovernor.NoteWorkDeferred(FrameWorkGovernor.WorkClassBulk);
            return false;
        }

        private void SettleCannonbalrogSmokeWork(double estimate, double start)
        {
            workGovernor.SettleWork(FrameWorkGovernor.WorkClassBulk, estimate,
                (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency) - start);
        }

        private SendResult SendCannonbalrogSmokePacket(PeerHandle peer, byte[] packet)
        {
            double estimate, start;
            if (!ReserveCannonbalrogSmokeWork(out estimate, out start)) return SendResult.WouldBlock;
            try { return TrySendWorldPacketToPeer(packet, peer); }
            finally { SettleCannonbalrogSmokeWork(estimate, start); }
        }

        private void ClearCannonbalrogSmokeSender()
        {
            cannonbalrogSmokeHostState.cannonbalrogSmokeSender.Clear();
            cannonbalrogSmokeHostState.cannonbalrogSmokePeers.Clear();
            cannonbalrogSmokeHostState.cannonbalrogSmokeWorld = null;
            cannonbalrogSmokeHostState.cannonbalrogSmokeSession = Guid.Empty;
            cannonbalrogSmokeHostState.cannonbalrogSmokeEpoch = 0;
            cannonbalrogSmokeHostState.cannonbalrogSmokeHostBound = false;
            cannonbalrogSmokeHostState.cannonbalrogSmokePumped = false;
            cannonbalrogSmokeHostState.cannonbalrogSmokeHostClock = 0;
            cannonbalrogSmokeHostState.cannonbalrogSmokeHostDiagAt = 0;
            foreach (var capture in SmokeCaptureService.Values) capture.queuedSequence = 0;
            cannonbalrogSmokeHostState.cannonbalrogSmokeHostErrors = 0;
        }
    }
}
