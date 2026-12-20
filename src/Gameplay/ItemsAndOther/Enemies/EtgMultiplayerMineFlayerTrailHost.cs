using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class MineFlayerTrailHostState
        {
            internal readonly MineFlayerTrailSender Sender = new MineFlayerTrailSender();
            internal readonly Dictionary<uint, MineFlayerTrailCapture> Pending = new Dictionary<uint, MineFlayerTrailCapture>();
            internal readonly List<uint> mineFlayerTrailQueued = new List<uint>();
            internal readonly List<PeerHandle> mineFlayerTrailPeers = new List<PeerHandle>();
            internal object World;
            internal Guid Session;
            internal uint Epoch, PumpFrame;
            internal int Floor, Errors;
            internal bool Bound, Pumped;
            internal float Clock;
            internal Func<PeerHandle, byte[], SendResult> Send;
        }

        private readonly MineFlayerTrailHostState mineFlayerTrailHostState = new MineFlayerTrailHostState();

        private object MineFlayerTrailHostWorld()
        {
            if (!CanCaptureMineFlayerTrails()) return null;
            var manager = GameManager.Instance;
            if (manager == null || manager.IsLoadingLevel || manager.Dungeon == null
                || sessionEpoch == 0 || wireSessionId == Guid.Empty) return null;
            return manager.Dungeon;
        }

        private bool MineFlayerTrailScopeMatches(object world)
        {
            var state = mineFlayerTrailHostState;
            return object.ReferenceEquals(state.World, world) && state.Floor == hostFloorCounter
                && state.Epoch == sessionEpoch && state.Session == wireSessionId;
        }

        private void PublishMineFlayerTrailCapture(MineFlayerTrailCapture capture)
        {
            var state = mineFlayerTrailHostState;
            if (!state.Bound || capture.floor != hostFloorCounter) return;
            object world = MineFlayerTrailHostWorld();
            if (world == null || !MineFlayerTrailScopeMatches(world)) return;
            if (state.Pending.Count >= 256 && !state.Pending.ContainsKey(capture.id))
            {
                MineFlayerTrailCaptureFailed("Mine Flayer trail pending capacity");
                return;
            }
            state.Pending[capture.id] = capture;
        }

        private void TickMineFlayerTrailSender()
        {
            var state = mineFlayerTrailHostState;
            object world = MineFlayerTrailHostWorld();
            if (world == null)
            {
                if (state.Bound) ClearMineFlayerTrailCaptures();
                ClearMineFlayerTrailSender();
                return;
            }
            float now = UnityEngine.Time.unscaledTime;
            if (!MineFlayerTrailWire.Finite(now) || now < state.Clock) return;
            if (state.Bound && !MineFlayerTrailScopeMatches(world))
            {
                ClearMineFlayerTrailCaptures();
                ClearMineFlayerTrailSender();
            }
            state.Bound = true;
            state.World = world;
            state.Floor = hostFloorCounter;
            state.Epoch = sessionEpoch;
            state.Session = wireSessionId;
            state.Clock = now;
            if (state.Pending.Count == 0 && state.Sender.ActiveCount == 0) return;
            if (state.Pumped && state.PumpFrame == workGovernor.FrameId) return;
            state.Pumped = true;
            state.PumpFrame = workGovernor.FrameId;
            var eligible = state.mineFlayerTrailPeers;
            eligible.Clear();
            foreach (var pair in peers)
                if (pair.Value.assignedSlot > 0 && pair.Value.assignedSlot <= MineFlayerTrailSender.MaxPeers
                    && pair.Value.lastRx < PeerTimeout)
                    eligible.Add(pair.Key);
            if (!state.Sender.SetPeers(eligible)) { ClearMineFlayerTrailSender(); return; }
            MineFlayerTrailHostPump.Run(new MineFlayerTrailPumpPort(this), state.Sender, state.Pending,
                state.mineFlayerTrailQueued, eligible, workGovernor, ProtocolRevision, now);
        }

        private struct MineFlayerTrailPumpPort : MineFlayerTrailHostPump.IPort<MineFlayerTrailCapture>
        {
            private readonly EtgMultiplayerPlugin owner;
            internal MineFlayerTrailPumpPort(EtgMultiplayerPlugin owner) { this.owner = owner; }

            public bool Ended(MineFlayerTrailCapture capture) { return capture.ended; }
            public bool OnHostFloor(MineFlayerTrailCapture capture) { return capture.floor == owner.hostFloorCounter; }
            public float SampledAt(MineFlayerTrailCapture capture) { return capture.sampledAt; }
            public MineFlayerTrailWire.Frame Frame(MineFlayerTrailCapture capture)
            {
                return new MineFlayerTrailWire.Frame {
                    ProjectileId = capture.id, Sequence = capture.sequence, Owner = (ushort)capture.owner,
                    Template = capture.template, Ended = capture.ended, Mesh = capture.frame
                };
            }

            public Func<PeerHandle, byte[], SendResult> Send
            {
                get
                {
                    var state = owner.mineFlayerTrailHostState;
                    if (state.Send == null) state.Send = owner.SendMineFlayerTrailPacket;
                    return state.Send;
                }
            }

            public void Failed(Exception error)
            {
                if (++owner.mineFlayerTrailHostState.Errors <= 8)
                    try { owner.LogBoth("Mine Flayer trail send failed: " + error); } catch { }
            }
        }

        private SendResult SendMineFlayerTrailPacket(PeerHandle peer, byte[] packet)
        {
            double estimate, start;
            if (!MineFlayerTrailHostPump.Reserve(workGovernor, out estimate, out start)) return SendResult.WouldBlock;
            try { return TrySendWorldPacketToPeer(packet, peer); }
            finally { MineFlayerTrailHostPump.Settle(workGovernor, estimate, start); }
        }

        private void ClearMineFlayerTrailSender()
        {
            var state = mineFlayerTrailHostState;
            state.Sender.Clear();
            state.Pending.Clear();
            state.mineFlayerTrailQueued.Clear();
            state.mineFlayerTrailPeers.Clear();
            state.World = null;
            state.Session = Guid.Empty;
            state.Epoch = 0;
            state.Bound = state.Pumped = false;
            state.Clock = 0;
            state.Errors = 0;
        }
    }

    internal static class MineFlayerTrailHostPump
    {
        internal interface IPort<T>
        {
            bool Ended(T capture);
            bool OnHostFloor(T capture);
            float SampledAt(T capture);
            MineFlayerTrailWire.Frame Frame(T capture);
            Func<PeerHandle, byte[], SendResult> Send { get; }
            void Failed(Exception error);
        }

        internal static void Run<T, TPort>(TPort port, MineFlayerTrailSender sender,
            Dictionary<uint, T> pending, List<uint> queued, List<PeerHandle> peers,
            FrameWorkGovernor workGovernor, byte revision, float now) where TPort : struct, IPort<T>
        {
            sender.Expire(now);
            queued.Clear();
            workGovernor.Enter(FrameWorkGovernor.PhaseMesh, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            try
            {
                bool pumped = false;
                // End frames cancel old flights before service. Existing datagrams
                // get a budget opportunity before encoding replacement geometry.
                for (int pass = 0; pass < 2; pass++)
                {
                    if (pass == 1 && sender.HasPending)
                    {
                        Pump(sender, now, revision, port.Send);
                        pumped = true;
                    }
                    foreach (var pair in pending)
                    {
                        var capture = pair.Value;
                        if (port.Ended(capture) != (pass == 0)) continue;
                        float sampledAt = port.SampledAt(capture);
                        if (!port.OnHostFloor(capture) || !MineFlayerTrailWire.Finite(sampledAt)
                            || now < sampledAt || now - sampledAt >= MineFlayerTrailSender.SendSeconds)
                        { queued.Add(pair.Key); continue; }
                        if (peers.Count == 0) continue;
                        double estimate, start;
                        if (!Reserve(workGovernor, out estimate, out start)) break;
                        try
                        {
                            // Encoding owns the arrays before the next native EOF sample.
                            if (sender.Queue(port.Frame(capture), revision, now, port.SampledAt(capture)))
                                queued.Add(pair.Key);
                        }
                        finally { Settle(workGovernor, estimate, start); }
                    }
                }
                if (!pumped) Pump(sender, now, revision, port.Send);
            }
            catch (Exception error) { port.Failed(error); }
            finally
            {
                foreach (uint id in queued) pending.Remove(id);
                queued.Clear();
                workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            }
        }

        private static void Pump(MineFlayerTrailSender sender, float now, byte revision,
            Func<PeerHandle, byte[], SendResult> send)
        {
            sender.Pump(now, revision, MineFlayerTrailSender.MaxDatagramsPerPump,
                MineFlayerTrailSender.MaxDatagramsPerPump * WireProtocol.MaxInnerPayload, send);
        }

        internal static bool Reserve(FrameWorkGovernor workGovernor, out double estimate, out double start)
        {
            start = (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            estimate = workGovernor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk);
            if (workGovernor.TryReserveWork(FrameWorkGovernor.WorkClassBulk, estimate, start)) return true;
            workGovernor.NoteWorkDeferred(FrameWorkGovernor.WorkClassBulk);
            return false;
        }

        internal static void Settle(FrameWorkGovernor workGovernor, double estimate, double start)
        {
            workGovernor.SettleWork(FrameWorkGovernor.WorkClassBulk, estimate,
                (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency) - start);
        }
    }
}
