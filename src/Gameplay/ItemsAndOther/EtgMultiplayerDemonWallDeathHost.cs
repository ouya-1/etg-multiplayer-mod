using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const float DemonWallSendSeconds = 0.20f;
        private const int DemonWallSendLimit = 32;

        private sealed class DemonWallDeathHostState
        {
            internal readonly PeerHandle[] demonWallSendPeers = new PeerHandle[3];
            internal readonly PeerHandle[] demonWallNextPeers = new PeerHandle[3];
            internal readonly List<DemonWallDeathCapture> demonWallSendOrder = new List<DemonWallDeathCapture>(32);
            internal uint demonWallSendFrame;
            internal bool demonWallSentFrame;
            internal int demonWallSendCursor, demonWallSendErrors;
            internal float demonWallSendClock = -1f;
            internal long demonWallAdapterPackets, demonWallAdapterBytes;
        }

        private readonly DemonWallDeathHostState demonWallDeathHostState = new DemonWallDeathHostState();

        private void TickDemonWallDeathSender()
        {
            if (!EnsureDemonWallCaptureScope()) return;
            float now = Time.unscaledTime;
            if (!DemonWallDeathWire.Finite(now) || now < 0f || now < demonWallDeathHostState.demonWallSendClock) return;
            demonWallDeathHostState.demonWallSendClock = now;
            if (demonWallDeathCaptures.Count == 0) return;
            if (demonWallDeathHostState.demonWallSentFrame && demonWallDeathHostState.demonWallSendFrame == workGovernor.FrameId) return;
            demonWallDeathHostState.demonWallSentFrame = true;
            demonWallDeathHostState.demonWallSendFrame = workGovernor.FrameId;

            Array.Clear(demonWallDeathHostState.demonWallNextPeers, 0, demonWallDeathHostState.demonWallNextPeers.Length);
            foreach (var pair in peers)
                if (pair.Key.IsValid && pair.Value.assignedSlot > 0 && pair.Value.assignedSlot <= 3
                    && pair.Value.lastRx < PeerTimeout)
                    demonWallDeathHostState.demonWallNextPeers[pair.Value.assignedSlot - 1] = pair.Key;
            bool anyPeer = false;
            for (int peer = 0; peer < 3; peer++)
            {
                if (!demonWallDeathHostState.demonWallSendPeers[peer].Equals(demonWallDeathHostState.demonWallNextPeers[peer]))
                {
                    demonWallDeathHostState.demonWallSendPeers[peer] = demonWallDeathHostState.demonWallNextPeers[peer];
                    foreach (var capture in demonWallDeathCaptures.Values) capture.sentSequence[peer] = 0;
                }
                anyPeer |= demonWallDeathHostState.demonWallSendPeers[peer].IsValid;
            }
            if (!anyPeer) return;
            demonWallDeathHostState.demonWallSendOrder.Clear();
            foreach (var capture in demonWallDeathCaptures.Values)
            {
                Array.Clear(capture.attemptedSequence, 0, capture.attemptedSequence.Length);
                demonWallDeathHostState.demonWallSendOrder.Add(capture);
            }
            int slots = demonWallDeathHostState.demonWallSendOrder.Count * 3, attempts = 0;
            workGovernor.Enter(FrameWorkGovernor.PhaseMesh, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            try
            {
                // Service owned packets before another encoding spends the bulk share.
                // New samples do not renew the original packet's deadline.
                for (int pass = 0; pass < 2; pass++)
                for (int scanned = 0; scanned < slots && attempts < DemonWallSendLimit; scanned++)
                {
                    int index = demonWallDeathHostState.demonWallSendCursor % slots;
                    demonWallDeathHostState.demonWallSendCursor = (index + 1) % slots;
                    var capture = demonWallDeathHostState.demonWallSendOrder[index / 3];
                    int peer = index % 3;
                    if (!demonWallDeathHostState.demonWallSendPeers[peer].IsValid || capture.frame == null
                        || capture.sentSequence[peer] == capture.sequence) continue;
                    if (capture.packet != null && (capture.encodedAt < 0 || now < capture.encodedAt
                        || now - capture.encodedAt >= DemonWallSendSeconds))
                    {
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
                        if (!ReserveDemonWallSendWork(out estimate, out start)) return;
                        try
                        {
                            DemonWallDeathWire.Frame frame;
                            if (!DemonWallDeathWire.Capture((ushort)capture.id, capture.sequence,
                                capture.frame, capture.materialKey, out frame))
                                throw new InvalidOperationException("DemonWall captured resource not represented");
                            capture.packet = DemonWallDeathWire.Encode(frame, ProtocolRevision);
                            if (capture.packet == null) throw new InvalidOperationException("DemonWall encoding rejected");
                            capture.encodedSequence = capture.sequence;
                            capture.encodedAt = capture.updatedAt;
                        }
                        catch (Exception error)
                        {
                            EndDemonWallDeathCapture(capture);
                            DemonWallSendFailed(error);
                            continue;
                        }
                        finally { SettleDemonWallSendWork(estimate, start); }
                    }
                    if (capture.sentSequence[peer] == capture.encodedSequence
                        || capture.attemptedSequence[peer] == capture.encodedSequence) continue;
                    double sendEstimate, sendStart;
                    if (!ReserveDemonWallSendWork(out sendEstimate, out sendStart)) return;
                    attempts++;
                    capture.attemptedSequence[peer] = capture.encodedSequence;
                    try
                    {
                        // Only the actual adapter receipt consumes this peer's sequence.
                        SendResult result = TrySendWorldPacketToPeer(capture.packet, demonWallDeathHostState.demonWallSendPeers[peer]);
                        if (result == SendResult.Sent)
                        {
                            capture.sentSequence[peer] = capture.encodedSequence;
                            demonWallDeathHostState.demonWallAdapterPackets++;
                            demonWallDeathHostState.demonWallAdapterBytes += capture.packet.Length;
                        }
                    }
                    catch (Exception error) { DemonWallSendFailed(error); }
                    finally { SettleDemonWallSendWork(sendEstimate, sendStart); }
                }
            }
            finally
            {
                demonWallDeathHostState.demonWallSendOrder.Clear();
                workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            }
        }

        private bool ReserveDemonWallSendWork(out double estimate, out double start)
        {
            start = (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            estimate = workGovernor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk);
            if (workGovernor.TryReserveWork(FrameWorkGovernor.WorkClassBulk, estimate, start)) return true;
            workGovernor.NoteWorkDeferred(FrameWorkGovernor.WorkClassBulk);
            return false;
        }

        private void SettleDemonWallSendWork(double estimate, double start)
        {
            workGovernor.SettleWork(FrameWorkGovernor.WorkClassBulk, estimate,
                (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency) - start);
        }

        private void DemonWallSendFailed(Exception error)
        {
            if (++demonWallDeathHostState.demonWallSendErrors <= 8)
                try { LogBoth("DemonWall death send failed: " + error); } catch { }
        }

        private void ClearDemonWallDeathSender()
        {
            Array.Clear(demonWallDeathHostState.demonWallSendPeers, 0, demonWallDeathHostState.demonWallSendPeers.Length);
            Array.Clear(demonWallDeathHostState.demonWallNextPeers, 0, demonWallDeathHostState.demonWallNextPeers.Length);
            demonWallDeathHostState.demonWallSendOrder.Clear();
            demonWallDeathHostState.demonWallSentFrame = false;
            demonWallDeathHostState.demonWallSendCursor = demonWallDeathHostState.demonWallSendErrors = 0;
            demonWallDeathHostState.demonWallSendClock = -1f;
            demonWallDeathHostState.demonWallAdapterPackets = demonWallDeathHostState.demonWallAdapterBytes = 0;
        }
    }
}
