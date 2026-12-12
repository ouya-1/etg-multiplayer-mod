using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class CoinBaselineDelivery
        {
            internal Peer peer;
            internal Guid incarnation, wire;
            internal uint epoch;
            internal CoinBaselineWire.Snapshot snapshot;
            internal int cursor;
            internal float nextAt;
        }

        private readonly Dictionary<int, CoinBaselineDelivery> coinBaselineDeliveries =
            new Dictionary<int, CoinBaselineDelivery>();
        private CoinBaselineWire.Receiver coinBaselineReceiver = new CoinBaselineWire.Receiver();
        private ulong coinBaselineSequence;
        private bool coinSnapshotApplying;
        private uint coinSnapshotRevisionBoundary;

        private bool TryAdvanceHostCoinCut()
        {
            TryRolloverHostCoins();
            if (pendingCoinExpirations.Count != 0) return false;
            if (!hosting || !sessionStarted || hostFloorCounter < 1 || !coinTerminals.AtCapacity
                || coinBaselineSequence == ulong.MaxValue || worldCoins.Count > 1024) return false;
            uint frontier = coinTerminals.CutRevision;
            int grounded = 0;
            foreach (KeyValuePair<uint, CoinTerminalLedger.Record> pair in coinTerminals.SnapshotRecords())
            {
                CoinTerminalLedger.Record record = pair.Value;
                if (record.CoinId == 0u || record.CoinId != pair.Key || record.Revision == 0u) return false;
                if (record.Revision > frontier) frontier = record.Revision;
                if (record.State == CoinTerminalState.Grounded)
                {
                    WorldCoin coin;
                    if (!worldCoins.TryGetValue(pair.Key, out coin) || coin == null
                        || coin.coinId != pair.Key || coin.revision != record.Revision
                        || coin.phase != CoinPhaseGrounded || coin.floor != hostFloorCounter
                        || float.IsNaN(coin.position.x) || float.IsInfinity(coin.position.x)
                        || float.IsNaN(coin.position.y) || float.IsInfinity(coin.position.y)) return false;
                    grounded++;
                }
                else if (record.State != CoinTerminalState.Collected && record.State != CoinTerminalState.Expired)
                    return false;
            }
            if (grounded != worldCoins.Count || frontier <= coinTerminals.CutRevision) return false;
            // Freeze complete evidence before reclaiming. Receipt is still required at
            // the receiver; enqueueing or sending a chunk never installs its cut there.
            byte[] payload = BuildCoinBaseline();
            if (!CoinBaselineWire.ValidPayload(payload)) return false;
            CoinBaselineTransferWrite(payload, 38, frontier);
            CoinBaselineWire.Snapshot snapshot = new CoinBaselineWire.Snapshot(payload,
                coinBaselineSequence + 1, hostFloorCounter, frontier);
            coinBaselineSequence++;
            coinBaselineDeliveries.Clear();
            for (int slot = 1; slot <= 3; slot++)
            {
                Peer peer = FindPeerBySlot(slot);
                if (peer == null || peer.assignedSlot != slot || !peer.handle.IsValid) continue;
                coinBaselineDeliveries[slot] = new CoinBaselineDelivery {
                    peer = peer, incarnation = peer.incarnationId, wire = wireSessionId,
                    epoch = sessionEpoch, snapshot = snapshot
                };
            }
            coinTerminals.CompactBehindCut(frontier);
            return true;
        }

        private void QueueCoinBaseline(Peer peer)
        {
            TryRolloverHostCoins();
            if (pendingCoinExpirations.Count != 0) return;
            if (!hosting || !sessionStarted || peer == null || peer.assignedSlot < 1
                || peer.assignedSlot > 3 || !peer.handle.IsValid || hostFloorCounter < 1) return;
            TryAdvanceHostCoinCut();
            CoinBaselineDelivery existing;
            if (coinBaselineDeliveries.TryGetValue(peer.assignedSlot, out existing)
                && existing.peer == peer && existing.incarnation == peer.incarnationId
                && existing.epoch == sessionEpoch && existing.wire == wireSessionId
                && existing.snapshot.floor == hostFloorCounter) return;
            if (coinBaselineSequence == ulong.MaxValue) return;
            uint frontier = coinTerminals.CutRevision;
            foreach (KeyValuePair<uint, CoinTerminalLedger.Record> record in coinTerminals.SnapshotRecords())
                if (record.Value.Revision > frontier) frontier = record.Value.Revision;
            byte[] payload = BuildCoinBaseline();
            if (!CoinBaselineWire.ValidPayload(payload)) return;
            coinBaselineDeliveries[peer.assignedSlot] = new CoinBaselineDelivery {
                peer = peer, incarnation = peer.incarnationId, wire = wireSessionId, epoch = sessionEpoch,
                snapshot = new CoinBaselineWire.Snapshot(payload, ++coinBaselineSequence, hostFloorCounter, frontier)
            };
        }

        private void TickCoinBaselineTransfers(float now)
        {
            TryRolloverHostCoins();
            if (pendingCoinExpirations.Count != 0) return;
            if (!hosting || !sessionStarted) return;
            for (int slot = 1; slot <= 3; slot++)
            {
                CoinBaselineDelivery delivery;
                if (!coinBaselineDeliveries.TryGetValue(slot, out delivery)) continue;
                Peer peer = FindPeerBySlot(slot);
                if (peer != delivery.peer || peer == null || peer.incarnationId != delivery.incarnation
                    || sessionEpoch != delivery.epoch || wireSessionId != delivery.wire
                    || hostFloorCounter != delivery.snapshot.floor)
                { coinBaselineDeliveries.Remove(slot); continue; }
                if (now < delivery.nextAt) continue;
                delivery.nextAt = now + 0.1f;
                // Each peer gets one bounded datagram per tick, even if another peer is congested.
                SendResult result = TrySendTo(WrapRunPacket(delivery.snapshot.Packet(delivery.cursor)), peer.handle);
                if (result != SendResult.Sent && result != SendResult.BufferConsumed) continue;
                delivery.cursor++;
                if (delivery.cursor == delivery.snapshot.Count) coinBaselineDeliveries.Remove(slot);
            }
        }

        private void HandleCoinBaselineChunk(byte[] packet)
        {
            if (!IsClient || !sessionStarted) return;
            byte[] payload;
            CoinBaselineWire.Result result = coinBaselineReceiver.Accept(packet, wireSessionId, sessionEpoch,
                myFloor, out payload);
            if (result == CoinBaselineWire.Result.Ignored) return;
            if (result == CoinBaselineWire.Result.Pending)
            {
                coinBaselineRequestAt = UnityEngine.Time.unscaledTime + CoinBaselineRequestSeconds;
                return;
            }
            incomeBaselineInstalled = false;
            liveCoinsInstalled = false;
            if (recoveryReadiness.GameplayAllowed) recoveryReadiness.CancelInstall("coin-snapshot-pending");
            if (result != CoinBaselineWire.Result.Complete)
            {
                RequestIncomeBaseline("coin-snapshot-incomplete");
                return;
            }
            coinSnapshotApplying = true;
            coinSnapshotRevisionBoundary = coinBaselineReceiver.Frontier;
            try { HandleCoinBaseline(payload); }
            finally { coinSnapshotApplying = false; }
        }

        private void ResetCoinBaselineTransfers()
        {
            coinBaselineDeliveries.Clear();
            coinBaselineReceiver = new CoinBaselineWire.Receiver();
            coinBaselineSequence = 0;
            coinSnapshotApplying = false;
            coinSnapshotRevisionBoundary = 0;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct CoinBaselineTransferBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] internal uint Value;
            [System.Runtime.InteropServices.FieldOffset(0)] internal byte B0;
            [System.Runtime.InteropServices.FieldOffset(1)] internal byte B1;
            [System.Runtime.InteropServices.FieldOffset(2)] internal byte B2;
            [System.Runtime.InteropServices.FieldOffset(3)] internal byte B3;
        }

        private static void CoinBaselineTransferWrite(byte[] packet, int offset, uint value)
        {
            if (packet == null) throw new ArgumentNullException("destinationArray");
            if (offset < 0) throw new ArgumentOutOfRangeException("destinationIndex");
            if (offset > packet.Length - 4) throw new ArgumentException("Destination array is too short.", "destinationArray");
            CoinBaselineTransferBytes bytes = new CoinBaselineTransferBytes();
            bytes.Value = value;
            packet[offset] = bytes.B0;
            packet[offset + 1] = bytes.B1;
            packet[offset + 2] = bytes.B2;
            packet[offset + 3] = bytes.B3;
        }
    }
}
