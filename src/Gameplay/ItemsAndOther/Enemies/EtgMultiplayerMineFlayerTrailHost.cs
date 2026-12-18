using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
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
