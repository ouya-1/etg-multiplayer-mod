using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Cache census looks up this exact holder and its actual scratch list by name.
        private sealed class DemonWallDeathHostState
        {
            internal readonly List<DemonWallDeathCapture> demonWallSendOrder = new List<DemonWallDeathCapture>(32);
            internal readonly DemonWallDeathHost<DemonWallDeathCapture> Sender;

            internal DemonWallDeathHostState()
            {
                Sender = new DemonWallDeathHost<DemonWallDeathCapture>(demonWallSendOrder);
            }
        }

        private readonly DemonWallDeathHostState demonWallDeathHostState = new DemonWallDeathHostState();

        private struct DemonWallDeathSendAdapter : DemonWallDeathHost<DemonWallDeathCapture>.IAdapter
        {
            private readonly EtgMultiplayerPlugin plugin;

            internal DemonWallDeathSendAdapter(EtgMultiplayerPlugin plugin) { this.plugin = plugin; }

            public void CollectPeers(PeerHandle[] slots)
            {
                foreach (var pair in plugin.peers)
                    if (pair.Key.IsValid && pair.Value.assignedSlot > 0 && pair.Value.assignedSlot <= 3
                        && pair.Value.lastRx < PeerTimeout)
                        slots[pair.Value.assignedSlot - 1] = pair.Key;
            }

            public DemonWallDeathHost<DemonWallDeathCapture>.Capture ReadCapture(DemonWallDeathCapture capture)
            {
                return new DemonWallDeathHost<DemonWallDeathCapture>.Capture
                {
                    id = capture.id, frame = capture.frame, materialKey = capture.materialKey,
                    sequence = capture.sequence, updatedAt = capture.updatedAt, packet = capture.packet,
                    encodedSequence = capture.encodedSequence, encodedAt = capture.encodedAt,
                    sentSequence = capture.sentSequence, attemptedSequence = capture.attemptedSequence
                };
            }

            public void StorePacket(DemonWallDeathCapture capture, byte[] packet)
            {
                capture.packet = packet;
                if (packet == null) return;
                capture.encodedSequence = capture.sequence;
                capture.encodedAt = capture.updatedAt;
            }

            public void ResetSent(DemonWallDeathCapture capture, int peer) { capture.sentSequence[peer] = 0; }

            public void ResetAttempts(DemonWallDeathCapture capture)
            {
                System.Array.Clear(capture.attemptedSequence, 0, capture.attemptedSequence.Length);
            }

            public SendResult Send(byte[] packet, PeerHandle peer) { return plugin.TrySendWorldPacketToPeer(packet, peer); }
            public void EndCapture(DemonWallDeathCapture capture) { EndDemonWallDeathCapture(capture); }
            public void LogFailure(System.Exception error) { plugin.LogBoth("DemonWall death send failed: " + error); }
        }

        private void TickDemonWallDeathSender()
        {
            if (!EnsureDemonWallCaptureScope()) return;
            demonWallDeathHostState.Sender.Tick(Time.unscaledTime, demonWallDeathCaptures, workGovernor,
                ProtocolRevision, new DemonWallDeathSendAdapter(this));
        }

        private void ClearDemonWallDeathSender()
        {
            demonWallDeathHostState.Sender.Clear();
        }
    }
}
