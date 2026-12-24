using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal static class CannonbalrogSmokeHostFlow
    {
        internal interface IHost
        {
            object CaptureWorld();
            float Now { get; }
            uint FrameId { get; }
            uint Epoch { get; }
            Guid Session { get; }
            int Floor { get; }
            byte Revision { get; }
            void ClearCaptures();
            void CollectPeers(List<PeerHandle> result);
            void Enter();
            void Exit();
            bool Reserve(out double estimate, out double start);
            void Settle(double estimate, double start);
            SendResult Send(PeerHandle peer, byte[] packet);
            void Log(string text);
        }

        internal static void Tick(IHost port, EtgMultiplayerPlugin.CannonbalrogSmokeHostState state)
        {
            object world = port.CaptureWorld();
            if (world == null
                || port.Epoch == 0 || port.Session == Guid.Empty)
            {
                if (state.cannonbalrogSmokeHostBound) port.ClearCaptures();
                Clear(state);
                return;
            }
            float now = port.Now;
            if (!CannonbalrogSmokeWire.Finite(now) || now < state.cannonbalrogSmokeHostClock) return;
            if (state.cannonbalrogSmokeHostBound && (!object.ReferenceEquals(state.cannonbalrogSmokeWorld, world)
                || state.cannonbalrogSmokeFloor != port.Floor || state.cannonbalrogSmokeEpoch != port.Epoch
                || state.cannonbalrogSmokeSession != port.Session))
            {
                // Never wrap a previous scope's borrowed capture in the new envelope.
                port.ClearCaptures();
                Clear(state);
            }
            state.cannonbalrogSmokeHostBound = true;
            state.cannonbalrogSmokeWorld = world;
            state.cannonbalrogSmokeFloor = port.Floor;
            state.cannonbalrogSmokeEpoch = port.Epoch;
            state.cannonbalrogSmokeSession = port.Session;
            state.cannonbalrogSmokeHostClock = now;
            if (state.Capture.Count == 0 && state.cannonbalrogSmokeSender.Count == 0) return;
            if (state.cannonbalrogSmokePumped && state.cannonbalrogSmokePumpFrame == port.FrameId) return;
            state.cannonbalrogSmokePumped = true;
            state.cannonbalrogSmokePumpFrame = port.FrameId;
            state.cannonbalrogSmokePeers.Clear();
            port.CollectPeers(state.cannonbalrogSmokePeers);
            if (!state.cannonbalrogSmokeSender.SetPeers(state.cannonbalrogSmokePeers))
            {
                Clear(state);
                return;
            }
            state.cannonbalrogSmokeSender.Expire(now);
            Log(port, state, now);
            if (state.cannonbalrogSmokePeers.Count == 0) return;
            port.Enter();
            try
            {
                bool pumped = false;
                // End frames cancel old flights before service. Do not spend the
                // next send opportunity on another full snapshot compression.
                for (int pass = 0; pass < 2; pass++)
                {
                    if (pass == 1 && state.cannonbalrogSmokeSender.HasPending)
                    {
                        Pump(port, state, now);
                        pumped = true;
                    }
                    foreach (var capture in state.Capture.Values)
                    {
                        if (capture.frame == null || capture.frame.Ended != (pass == 0)) continue;
                        if (capture.floor != port.Floor || capture.frame == null
                            || capture.queuedSequence == capture.frame.Sequence
                            || now < capture.sampledAt || now - capture.sampledAt >= CannonbalrogSmokeSender.SendSeconds)
                            continue;
                        double estimate, start;
                        if (!port.Reserve(out estimate, out start)) break;
                        try
                        {
                            // Queue makes an owned encoding before the next native sample
                            // can reuse these borrowed particle arrays.
                            if (state.cannonbalrogSmokeSender.Queue(capture.frame, now, capture.sampledAt))
                                capture.queuedSequence = capture.frame.Sequence;
                        }
                        finally { port.Settle(estimate, start); }
                    }
                }
                if (!pumped) Pump(port, state, now);
            }
            catch (Exception error)
            {
                if (++state.cannonbalrogSmokeHostErrors <= 8)
                    try { port.Log("Cannonbalrog smoke send failed: " + error); } catch { }
            }
            finally { port.Exit(); }
        }

        private static void Pump(IHost port, EtgMultiplayerPlugin.CannonbalrogSmokeHostState state, float now)
        {
            const int datagrams = 8;
            double estimate, start;
            if (!state.cannonbalrogSmokeSender.HasPending || !port.Reserve(out estimate, out start)) return;
            state.cannonbalrogSmokeBatchStart = start;
            state.cannonbalrogSmokeFirstPacket = true;
            if (state.cannonbalrogSmokeSend == null) state.cannonbalrogSmokeSend = port.Send;
            try
            {
                state.cannonbalrogSmokeSender.Pump(now, port.Revision, datagrams,
                    datagrams * WireProtocol.MaxInnerPayload, state.cannonbalrogSmokeSend);
            }
            finally { port.Settle(estimate, start); }
        }

        internal static void Log(IHost port, EtgMultiplayerPlugin.CannonbalrogSmokeHostState state, float now)
        {
            if (state.Capture.Count == 0 || now - state.cannonbalrogSmokeHostDiagAt < 10f) return;
            state.cannonbalrogSmokeHostDiagAt = now;
            try
            {
                port.Log("Cannonbalrog smoke host peers=" + state.cannonbalrogSmokePeers.Count
                    + " queued=" + state.cannonbalrogSmokeSender.QueuedFrames
                    + " encodedBytes=" + state.cannonbalrogSmokeSender.QueuedEncodedBytes
                    + " peakEncodedBytes=" + state.cannonbalrogSmokeSender.PeakEncodedBytes
                    + " peakChunks=" + state.cannonbalrogSmokeSender.PeakChunks
                    + " adapterPackets=" + state.cannonbalrogSmokeSender.AcceptedDatagrams
                    + " adapterInnerBytes=" + state.cannonbalrogSmokeSender.AcceptedBytes
                    + " adapterFlights=" + state.cannonbalrogSmokeSender.AdapterCompletedFlights
                    + " expired=" + state.cannonbalrogSmokeSender.ExpiredBlobs
                    + " aborted=" + state.cannonbalrogSmokeSender.AbortedFlights
                    + " retainedBytes=" + state.cannonbalrogSmokeSender.RetainedBytes);
                int reported = 0;
                foreach (var capture in state.Capture.Values)
                {
                    if (reported++ == 8) break;
                    port.Log("Cannonbalrog smoke sample id=" + capture.id + " samples=" + capture.samples
                        + " peakMain=" + capture.peakMain + " peakTrail=" + capture.peakTrail
                        + " peakRoom=" + capture.peakRoom + " ended=" + capture.closed);
                }
            }
            catch { }
        }

        internal static void Clear(EtgMultiplayerPlugin.CannonbalrogSmokeHostState state)
        {
            state.cannonbalrogSmokeSender.Clear();
            state.cannonbalrogSmokePeers.Clear();
            state.cannonbalrogSmokeWorld = null;
            state.cannonbalrogSmokeSession = Guid.Empty;
            state.cannonbalrogSmokeEpoch = 0;
            state.cannonbalrogSmokeHostBound = false;
            state.cannonbalrogSmokePumped = false;
            state.cannonbalrogSmokeHostClock = 0;
            state.cannonbalrogSmokeHostDiagAt = 0;
            foreach (var capture in state.Capture.Values) capture.queuedSequence = 0;
            state.cannonbalrogSmokeHostErrors = 0;
        }
    }
}
