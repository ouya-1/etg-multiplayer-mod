using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal sealed class DemonWallDeathHost<TCapture>
    {
        internal struct Capture
        {
            internal int id;
            internal DemonWallDeathSampler.Frame frame;
            internal Func<int, DemonWallDeathSampler.SpriteState, uint> materialKey;
            internal uint sequence, encodedSequence;
            internal float updatedAt, encodedAt;
            internal byte[] packet;
            internal uint[] sentSequence, attemptedSequence;
        }

        internal interface IAdapter
        {
            void CollectPeers(PeerHandle[] slots);
            Capture ReadCapture(TCapture capture);
            void StorePacket(TCapture capture, byte[] packet);
            void ResetSent(TCapture capture, int peer);
            void ResetAttempts(TCapture capture);
            SendResult Send(byte[] packet, PeerHandle peer);
            void EndCapture(TCapture capture);
            void LogFailure(Exception error);
        }

        private const float DemonWallSendSeconds = 0.20f;
        private const int DemonWallSendLimit = 32;

        private readonly PeerHandle[] demonWallSendPeers = new PeerHandle[3];
        private readonly PeerHandle[] demonWallNextPeers = new PeerHandle[3];
        private readonly List<TCapture> demonWallSendOrder;
        private uint demonWallSendFrame;
        private bool demonWallSentFrame;
        private int demonWallSendCursor, demonWallSendErrors;
        private float demonWallSendClock = -1f;
        private long demonWallAdapterPackets, demonWallAdapterBytes;

        internal DemonWallDeathHost(List<TCapture> order)
        {
            demonWallSendOrder = order;
        }

        internal void Tick<TAdapter>(float now, Dictionary<int, TCapture> captures,
            FrameWorkGovernor workGovernor, byte revision, TAdapter adapter) where TAdapter : struct, IAdapter
        {
            if (!DemonWallDeathWire.Finite(now) || now < 0f || now < demonWallSendClock) return;
            demonWallSendClock = now;
            if (captures.Count == 0) return;
            if (demonWallSentFrame && demonWallSendFrame == workGovernor.FrameId) return;
            demonWallSentFrame = true;
            demonWallSendFrame = workGovernor.FrameId;

            Array.Clear(demonWallNextPeers, 0, demonWallNextPeers.Length);
            adapter.CollectPeers(demonWallNextPeers);
            bool anyPeer = false;
            for (int peer = 0; peer < 3; peer++)
            {
                if (!demonWallSendPeers[peer].Equals(demonWallNextPeers[peer]))
                {
                    demonWallSendPeers[peer] = demonWallNextPeers[peer];
                    foreach (var capture in captures.Values) adapter.ResetSent(capture, peer);
                }
                anyPeer |= demonWallSendPeers[peer].IsValid;
            }
            if (!anyPeer) return;
            demonWallSendOrder.Clear();
            foreach (var capture in captures.Values)
            {
                adapter.ResetAttempts(capture);
                demonWallSendOrder.Add(capture);
            }
            int slots = demonWallSendOrder.Count * 3, attempts = 0;
            workGovernor.Enter(FrameWorkGovernor.PhaseMesh, BudgetMilliseconds());
            try
            {
                // Service owned packets before another encoding spends the bulk share.
                // New samples do not renew the original packet's deadline.
                for (int pass = 0; pass < 2; pass++)
                for (int scanned = 0; scanned < slots && attempts < DemonWallSendLimit; scanned++)
                {
                    int index = demonWallSendCursor % slots;
                    demonWallSendCursor = (index + 1) % slots;
                    int peer = index % 3;
                    if (!demonWallSendPeers[peer].IsValid) continue;
                    var entry = demonWallSendOrder[index / 3];
                    var capture = adapter.ReadCapture(entry);
                    if (capture.frame == null
                        || capture.sentSequence[peer] == capture.sequence) continue;
                    if (capture.packet != null && (capture.encodedAt < 0 || now < capture.encodedAt
                        || now - capture.encodedAt >= DemonWallSendSeconds))
                    {
                        adapter.StorePacket(entry, null);
                        capture.packet = null;
                    }
                    if (pass == 0)
                    {
                        if (capture.packet == null) continue;
                    }
                    else if (capture.packet == null || capture.encodedSequence != capture.sequence)
                    {
                        if (capture.updatedAt < 0 || now < capture.updatedAt
                            || now - capture.updatedAt >= DemonWallSendSeconds) continue;
                        double estimate, start;
                        if (!ReserveDemonWallSendWork(workGovernor, out estimate, out start)) return;
                        try
                        {
                            DemonWallDeathWire.Frame frame;
                            if (!DemonWallDeathWire.Capture((ushort)capture.id, capture.sequence,
                                capture.frame, capture.materialKey, out frame))
                                throw new InvalidOperationException("DemonWall captured resource not represented");
                            byte[] packet = DemonWallDeathWire.Encode(frame, revision);
                            adapter.StorePacket(entry, packet);
                            if (packet == null) throw new InvalidOperationException("DemonWall encoding rejected");
                            capture = adapter.ReadCapture(entry);
                        }
                        catch (Exception error)
                        {
                            adapter.EndCapture(entry);
                            DemonWallSendFailed(adapter, error);
                            continue;
                        }
                        finally { SettleDemonWallSendWork(workGovernor, estimate, start); }
                    }
                    if (capture.sentSequence[peer] == capture.encodedSequence
                        || capture.attemptedSequence[peer] == capture.encodedSequence) continue;
                    double sendEstimate, sendStart;
                    if (!ReserveDemonWallSendWork(workGovernor, out sendEstimate, out sendStart)) return;
                    attempts++;
                    capture.attemptedSequence[peer] = capture.encodedSequence;
                    try
                    {
                        // Only the actual adapter receipt consumes this peer's sequence.
                        SendResult result = adapter.Send(capture.packet, demonWallSendPeers[peer]);
                        if (result == SendResult.Sent)
                        {
                            capture = adapter.ReadCapture(entry);
                            capture.sentSequence[peer] = capture.encodedSequence;
                            demonWallAdapterPackets++;
                            demonWallAdapterBytes += capture.packet.Length;
                        }
                    }
                    catch (Exception error) { DemonWallSendFailed(adapter, error); }
                    finally { SettleDemonWallSendWork(workGovernor, sendEstimate, sendStart); }
                }
            }
            finally
            {
                demonWallSendOrder.Clear();
                workGovernor.Exit(BudgetMilliseconds());
            }
        }

        private static double BudgetMilliseconds()
        {
            return (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        }

        private static bool ReserveDemonWallSendWork(FrameWorkGovernor workGovernor, out double estimate, out double start)
        {
            start = BudgetMilliseconds();
            estimate = workGovernor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk);
            if (workGovernor.TryReserveWork(FrameWorkGovernor.WorkClassBulk, estimate, start)) return true;
            workGovernor.NoteWorkDeferred(FrameWorkGovernor.WorkClassBulk);
            return false;
        }

        private static void SettleDemonWallSendWork(FrameWorkGovernor workGovernor, double estimate, double start)
        {
            workGovernor.SettleWork(FrameWorkGovernor.WorkClassBulk, estimate,
                BudgetMilliseconds() - start);
        }

        private void DemonWallSendFailed<TAdapter>(TAdapter adapter, Exception error) where TAdapter : struct, IAdapter
        {
            if (++demonWallSendErrors <= 8)
                try { adapter.LogFailure(error); } catch { }
        }

        internal void Clear()
        {
            Array.Clear(demonWallSendPeers, 0, demonWallSendPeers.Length);
            Array.Clear(demonWallNextPeers, 0, demonWallNextPeers.Length);
            demonWallSendOrder.Clear();
            demonWallSentFrame = false;
            demonWallSendCursor = demonWallSendErrors = 0;
            demonWallSendClock = -1f;
            demonWallAdapterPackets = demonWallAdapterBytes = 0;
        }
    }
}
