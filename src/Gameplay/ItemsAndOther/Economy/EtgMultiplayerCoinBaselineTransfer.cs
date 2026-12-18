using System;
using System.Collections.Generic;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.CoinBaselinePort;

namespace EtgMultiplayer
{
    internal static class CoinBaselineTransferPump
    {
        internal static bool TryAdvanceHostCoinCut(Port port, EtgMultiplayerCurrencyState currencyState)
        {
            if (!port.PrepareHost() || port.HostFloor < 1 || !currencyState.coinTerminals.AtCapacity
                || port.AtSequenceLimit || currencyState.worldCoins.Count > 1024) return false;
            uint frontier = currencyState.coinTerminals.CutRevision;
            int grounded = 0;
            foreach (KeyValuePair<uint, CoinTerminalLedger.Record> pair in currencyState.coinTerminals.SnapshotRecords())
            {
                CoinTerminalLedger.Record record = pair.Value;
                if (record.CoinId == 0u || record.CoinId != pair.Key || record.Revision == 0u) return false;
                if (record.Revision > frontier) frontier = record.Revision;
                if (record.State == CoinTerminalState.Grounded)
                {
                    EtgMultiplayerPlugin.WorldCoin coin;
                    if (!currencyState.worldCoins.TryGetValue(pair.Key, out coin) || coin == null
                        || coin.coinId != pair.Key || coin.revision != record.Revision
                        || coin.phase != Port.GroundedPhase || coin.floor != port.HostFloor
                        || float.IsNaN(coin.position.x) || float.IsInfinity(coin.position.x)
                        || float.IsNaN(coin.position.y) || float.IsInfinity(coin.position.y)) return false;
                    grounded++;
                }
                else if (record.State != CoinTerminalState.Collected && record.State != CoinTerminalState.Expired)
                    return false;
            }
            if (grounded != currencyState.worldCoins.Count || frontier <= currencyState.coinTerminals.CutRevision) return false;
            // Freeze complete evidence before reclaiming. Receipt is still required at
            // the receiver; enqueueing or sending a chunk never installs its cut there.
            byte[] payload = port.BuildPayload();
            if (!CoinBaselineWire.ValidPayload(payload)) return false;
            CoinBaselineTransferWrite(payload, 38, frontier);
            CoinBaselineWire.Snapshot snapshot = new CoinBaselineWire.Snapshot(payload,
                port.PreparedSequence, port.HostFloor, frontier);
            port.CommitSequence();
            port.ClearDeliveries();
            for (int slot = 1; slot <= 3; slot++)
            {
                Peer peer = port.PeerAt(slot);
                if (peer == null || peer.assignedSlot != slot || !peer.handle.IsValid) continue;
                port.Enqueue(slot, peer, snapshot);
            }
            currencyState.coinTerminals.CompactBehindCut(frontier);
            return true;
        }

        internal static void QueueCoinBaseline(Port port, EtgMultiplayerCurrencyState currencyState, Peer peer)
        {
            if (!port.PrepareHost() || peer == null || peer.assignedSlot < 1
                || peer.assignedSlot > 3 || !peer.handle.IsValid || port.HostFloor < 1) return;
            TryAdvanceHostCoinCut(port, currencyState);
            if (port.DeliveryAt(peer.assignedSlot).Matches(port, peer) || port.AtSequenceLimit) return;
            uint frontier = currencyState.coinTerminals.CutRevision;
            foreach (KeyValuePair<uint, CoinTerminalLedger.Record> record in currencyState.coinTerminals.SnapshotRecords())
                if (record.Value.Revision > frontier) frontier = record.Value.Revision;
            byte[] payload = port.BuildPayload();
            if (!CoinBaselineWire.ValidPayload(payload)) return;
            port.Enqueue(peer.assignedSlot, peer,
                new CoinBaselineWire.Snapshot(payload, port.CommitSequence(), port.HostFloor, frontier));
        }

        internal static void TickCoinBaselineTransfers(Port port, float now)
        {
            if (!port.PrepareHost()) return;
            for (int slot = 1; slot <= 3; slot++)
            {
                Port.Seat delivery = port.DeliveryAt(slot);
                if (!delivery.Exists) continue;
                Peer peer = port.PeerAt(slot);
                if (!delivery.Matches(port, peer)) { port.RemoveDelivery(slot); continue; }
                if (now < delivery.NextAt) continue;
                // A blocked seat retries the same chunk without consuming another seat's turn.
                SendResult result = port.Send(delivery.Packet(now + 0.1f), peer);
                if ((result == SendResult.Sent || result == SendResult.BufferConsumed) && delivery.Advance())
                    port.RemoveDelivery(slot);
            }
        }

        internal static void TickCoinBaselineRecovery(Port port, EtgMultiplayerCurrencyState currencyState, float now)
        {
            if (!port.ClientStarted || !port.HasLocalSeat) return;
            if (port.HasCurrentWindow())
            {
                if (port.HasPayload) port.ApplyIfReady();
                else if (port.RetryDue(now)) port.Request("coin-snapshot-incomplete");
                return;
            }
            if (!currencyState.incomeBaselineInstalled && now >= currencyState.coinIncomeProgress.CoinBaselineRequestAt)
                port.Request("retry");
        }

        internal static void HandleCoinBaselineChunk(Port port, EtgMultiplayerCurrencyState currencyState, byte[] packet)
        {
            if (!port.ClientStarted) return;
            byte[] payload;
            CoinBaselineWire.Result result = port.Accept(packet, out payload);
            if (result == CoinBaselineWire.Result.Ignored) return;
            // A valid packet for another floor must not cancel this receive window.
            if (result == CoinBaselineWire.Result.Rejected && CoinBaselineWire.Validate(packet)
                && BitConverter.ToInt32(packet, 24) != port.LocalFloor) return;
            if (result == CoinBaselineWire.Result.Pending || result == CoinBaselineWire.Result.Complete)
            {
                port.BeginOrKeep(BitConverter.ToUInt64(packet, 8));
                if (result == CoinBaselineWire.Result.Pending)
                {
                    // Pending also includes duplicates. Only new evidence buys time.
                    if (port.MarkNewChunk(packet))
                        port.DeferRetry(UnityEngine.Time.unscaledTime + Port.RequestSeconds);
                    return;
                }
                port.Complete(payload);
            }
            else port.Release();
            currencyState.InvalidatePair();
            port.CancelInstallIfAllowed();
            if (result != CoinBaselineWire.Result.Complete)
            {
                port.Request("coin-snapshot-incomplete");
                return;
            }
            port.ApplyIfReady();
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
