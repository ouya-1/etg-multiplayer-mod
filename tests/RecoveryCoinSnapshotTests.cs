using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
#if COIN_SNAPSHOT_TRANSFER
#if !COIN_ADOPT_TEST
        private sealed class Peer { internal int assignedSlot; internal PeerHandle handle; internal Guid incarnationId; }
#endif
        private readonly Dictionary<int, Peer> fixturePeers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, List<byte[]>> fixturePackets = new Dictionary<int, List<byte[]>>();
        private int fixtureBlockedSlot;
        private SendResult fixtureSendResult;
        private Peer FindPeerBySlot(int slot) { Peer peer; fixturePeers.TryGetValue(slot, out peer); return peer; }
        private void EnsureWireSession() { }
        private uint LocalOriginBinding() { return 1; }
        private SendResult TrySendTo(byte[] packet, PeerHandle peer)
        {
            if (fixtureBlockedSlot == peer.id) return SendResult.WouldBlock;
            if (fixtureSendResult != SendResult.Sent && fixtureSendResult != SendResult.BufferConsumed)
                return fixtureSendResult;
            List<byte[]> packets;
            if (!fixturePackets.TryGetValue(peer.id, out packets))
                fixturePackets[peer.id] = packets = new List<byte[]>();
            packets.Add(packet);
            return fixtureSendResult;
        }

        private static byte[] Inner(byte[] packet)
        {
            byte[] inner = new byte[packet.Length - WireProtocol.EnvelopeSize];
            Array.Copy(packet, WireProtocol.EnvelopeSize, inner, 0, inner.Length);
            return inner;
        }

        private static void TransferCases()
        {
            EtgMultiplayerPlugin host = CoinClient(); host.hosting = true;
            for (uint i = 1; i <= 1024; i++) {
                host.coinTerminals.MarkGrounded(i, i);
                host.worldCoins[i] = new WorldCoin { coinId = i, revision = i, floor = 1,
                    phase = CoinPhaseGrounded, amount = 5, pickupObjectId = 68 };
            }
            for (int slot = 1; slot <= 3; slot++) {
                var peer = new Peer { assignedSlot = slot, handle = new PeerHandle { id = slot }, incarnationId = Guid.NewGuid() };
                host.fixturePeers[slot] = peer; host.QueueCoinBaseline(peer);
            }
            host.fixtureBlockedSlot = 1; host.TickCoinBaselineTransfers(1);
            Check(host.coinBaselineDeliveries[1].cursor == 0 && host.coinBaselineDeliveries[2].cursor == 1
                && host.coinBaselineDeliveries[3].cursor == 1, "transfer-congestion-fairness");
            host.TickCoinBaselineTransfers(1.01f);
            Check(host.coinBaselineDeliveries[2].cursor == 1, "transfer-tick-throttle");
            ulong sequence = host.coinBaselineDeliveries[2].snapshot.sequence;
            host.QueueCoinBaseline(host.fixturePeers[2]);
            Check(host.coinBaselineDeliveries[2].cursor == 1 && host.coinBaselineDeliveries[2].snapshot.sequence == sequence,
                "transfer-request-does-not-restart-progress");
            host.fixtureBlockedSlot = 0;
            for (int i = 0; i < 40; i++) host.TickCoinBaselineTransfers(2 + i);
            Check(host.coinBaselineDeliveries.Count == 0 && host.fixturePackets[1].Count == 37
                && host.fixturePackets[2].Count == 37 && host.fixturePackets[3].Count == 37,
                "transfer-all-peers-complete-bounded-pass");
            EtgMultiplayerPlugin client = CoinClient();
            List<byte[]> packets = host.fixturePackets[1];
            bool wrapped = true;
            for (int i = packets.Count - 1; i >= 1; i--) {
                WireEnvelope envelope; string error;
                wrapped &= packets[i].Length <= WireProtocol.DatagramBudget
                    && EnvelopeCodec.TryRead(packets[i], packets[i].Length, out envelope, out error);
                client.HandleCoinBaselineChunk(Inner(packets[i]));
            }
            Check(wrapped && client.worldCoins.Count == 0 && client.CurrencyForTest() == 83
                && !client.liveCoinsInstalled, "transfer-no-partial-wallet-or-replicas");
            client.HandleCoinBaselineChunk(Inner(packets[0])); client.TickRecoveryBarrier();
            Check(client.worldCoins.Count == 1024 && client.liveCoinsInstalled
                && client.recoveryReadiness.GameplayAllowed, "transfer-actual-complete-installer");
            WorldCoin firstCoin;
            client.worldCoins.TryGetValue(1, out firstCoin);
            object first = firstCoin == null ? null : firstCoin.pickup;
            client.HandleCoinBaselineChunk(Inner(packets[0]));
            Check(first != null && client.recoveryReadiness.GameplayAllowed
                && client.worldCoins.ContainsKey(1) && Object.ReferenceEquals(first, client.worldCoins[1].pickup),
                "transfer-duplicate-complete-does-not-revoke-ready");
            host.QueueCoinBaseline(host.fixturePeers[1]); host.fixturePeers[1].incarnationId = Guid.NewGuid();
            host.TickCoinBaselineTransfers(100);
            Check(!host.coinBaselineDeliveries.ContainsKey(1), "transfer-incarnation-retires-cursor");
            host.QueueCoinBaseline(host.fixturePeers[2]); host.hostFloorCounter++;
            host.TickCoinBaselineTransfers(101);
            Check(host.coinBaselineDeliveries.Count == 0, "transfer-floor-retires-cursor");
            host.hostFloorCounter = 1; host.QueueCoinBaseline(host.fixturePeers[2]); host.sessionEpoch++;
            host.TickCoinBaselineTransfers(102);
            Check(host.coinBaselineDeliveries.Count == 0, "transfer-epoch-retires-cursor");
            host.coinBaselineSequence = ulong.MaxValue; host.QueueCoinBaseline(host.fixturePeers[2]);
            Check(host.coinBaselineDeliveries.Count == 0, "transfer-sequence-exhaustion-no-wrap");
            host.ResetCoinBaselineTransfers();
            Check(host.coinBaselineSequence == 0 && host.coinBaselineDeliveries.Count == 0, "transfer-new-run-reset");

            host = CoinClient(); host.hosting = true;
            byte[] empty = host.BuildCoinBaseline();
            client = CoinClient();
            client.HandleCoinBaselineChunk(new CoinBaselineWire.Snapshot(empty, 1, 1, 10).Packet(0));
            client.TickRecoveryBarrier();
            byte[] spawn = new byte[CoinSpawnPacketSize];
            Array.Copy(BitConverter.GetBytes(99u), 0, spawn, 6, 4);
            Array.Copy(BitConverter.GetBytes((ushort)68), 0, spawn, 10, 2);
            Array.Copy(BitConverter.GetBytes((ushort)5), 0, spawn, 12, 2);
            Array.Copy(BitConverter.GetBytes(11u), 0, spawn, 22, 4);
#if COIN_NAMESPACE_WIRE
            spawn[4] = MsgCoinSpawn; spawn[5] = ProtocolRevision;
            spawn = client.StampCoinPacket(spawn);
#endif
            client.HandleCoinSpawn(spawn);
            Check(client.worldCoins.ContainsKey(99) && client.worldCoins[99].pickup != null,
                "transfer-newer-actual-spawn-materializes");
            client.HandleCoinBaselineChunk(new CoinBaselineWire.Snapshot(empty, 2, 1, 10).Packet(0));
            Check(client.worldCoins.ContainsKey(99), "transfer-post-frontier-spawn-survives-prune");
            client.HandleCoinBaselineChunk(new CoinBaselineWire.Snapshot(empty, 3, 1, 11).Packet(0));
            Check(!client.worldCoins.ContainsKey(99), "transfer-covered-absent-spawn-is-pruned");
            client.HandleCoinBaselineChunk(new CoinBaselineWire.Snapshot(empty, 2, 1, 10).Packet(0));
            Check(!client.worldCoins.ContainsKey(99) && client.liveCoinsInstalled, "transfer-stale-complete-ignored");
        }

        private static void TransferFaultCases()
        {
            EtgMultiplayerPlugin host = CoinClient(); host.hosting = true;
            var peer = new Peer { assignedSlot = 1, handle = new PeerHandle { id = 1 }, incarnationId = Guid.NewGuid() };
            host.fixturePeers[1] = peer;
            for (uint i = 1; i <= 65; i++) {
                host.coinTerminals.MarkGrounded(i, i);
                host.worldCoins[i] = new WorldCoin { coinId = i, revision = i, floor = 1,
                    phase = CoinPhaseGrounded, amount = 5, pickupObjectId = 68 };
            }
            host.QueueCoinBaseline(peer);
            float now = 1;
            foreach (SendResult status in new[] { SendResult.Dropped, SendResult.Failed, SendResult.WouldBlock,
                SendResult.NotConnected, SendResult.InvalidPacket }) {
                host.fixtureSendResult = status; host.TickCoinBaselineTransfers(now++);
                Check(host.coinBaselineDeliveries[1].cursor == 0 && host.fixturePackets.Count == 0,
                    "transfer-refusal-retains-cursor-" + status);
            }
            host.fixtureSendResult = SendResult.BufferConsumed; host.TickCoinBaselineTransfers(now++);
            Check(host.coinBaselineDeliveries[1].cursor == 1 && host.fixturePackets[1].Count == 1,
                "transfer-buffer-consumed-advances-once");
            host.fixtureSendResult = SendResult.Sent;
            for (int i = 0; i < 4; i++) host.TickCoinBaselineTransfers(now++);
            List<byte[]> firstPass = new List<byte[]>(host.fixturePackets[1]);
            EtgMultiplayerPlugin client = CoinClient();
            byte[] empty = client.BuildCoinBaseline();
            client.HandleCoinBaseline(empty); client.TickRecoveryBarrier();
            Check(client.recoveryReadiness.GameplayAllowed, "transfer-loss-control-starts-ready");
            client.HandleCoinBaselineChunk(Inner(firstPass[0])); client.TickRecoveryBarrier();
            Check(!client.recoveryReadiness.GameplayAllowed && !client.incomeBaselineInstalled
                && !client.liveCoinsInstalled && client.lastAckState == AckNeedBaseline,
                "transfer-partial-revokes-ready-and-requests");
            for (int i = 2; i < firstPass.Count; i++) client.HandleCoinBaselineChunk(Inner(firstPass[i]));
            Check(client.worldCoins.Count == 0 && !client.liveCoinsInstalled, "transfer-loss-never-installs-prefix");
            host.QueueCoinBaseline(peer);
            ulong retrySequence = host.coinBaselineDeliveries[1].snapshot.sequence;
            Check(retrySequence > BitConverter.ToUInt64(Inner(firstPass[0]), 8), "transfer-retry-fresh-sequence");
            host.fixturePackets[1].Clear();
            for (int i = 0; i < 4; i++) host.TickCoinBaselineTransfers(now++);
            foreach (byte[] packet in host.fixturePackets[1]) client.HandleCoinBaselineChunk(Inner(packet));
            client.TickRecoveryBarrier();
            Check(client.worldCoins.Count == 65 && client.recoveryReadiness.GameplayAllowed,
                "transfer-new-pass-repairs-lost-chunk");
            client.HandleCoinBaselineChunk(Inner(firstPass[1]));
            Check(client.worldCoins.Count == 65 && client.recoveryReadiness.GameplayAllowed,
                "transfer-delayed-old-pass-does-not-revoke-ready");
            host.QueueCoinBaseline(peer); host.fixturePeers.Remove(1); host.TickCoinBaselineTransfers(now++);
            Check(host.coinBaselineDeliveries.Count == 0, "transfer-owner-disappearance-retires-cursor");
            host.fixturePeers[1] = peer; host.QueueCoinBaseline(peer); host.wireSessionId = Guid.NewGuid();
            host.TickCoinBaselineTransfers(now++);
            Check(host.coinBaselineDeliveries.Count == 0, "transfer-wire-retirement");
        }
        private int CurrencyForTest() { return GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency; }
#endif
        private static void WireCases()
        {
            EtgMultiplayerPlugin host = CoinClient(); host.hosting = true;
            for (uint i = 1; i <= 65; i++) host.coinTerminals.MarkTerminal(i, CoinTerminalState.Expired, 0);
            // Pad using live rows so even the original truncated builder needs several chunks.
            for (uint i = 100; i < 200; i++)
                host.worldCoins[i] = new WorldCoin { coinId = i, revision = i, floor = 1, phase = CoinPhaseGrounded };
            var snapshot = new CoinBaselineWire.Snapshot(host.BuildCoinBaseline(), 8, 1, 199);
            byte[] output;
            var receiver = new CoinBaselineWire.Receiver();
            Check(receiver.Accept(snapshot.Packet(0), host.wireSessionId, host.sessionEpoch, 1, out output)
                == CoinBaselineWire.Result.Pending && output == null, "wire-first-incomplete");
            Check(receiver.Accept(snapshot.Packet(0), host.wireSessionId, host.sessionEpoch, 1, out output)
                == CoinBaselineWire.Result.Pending, "wire-duplicate-incomplete");
            byte[] corrupt = snapshot.Packet(0); corrupt[64] ^= 1;
            Check(receiver.Accept(corrupt, host.wireSessionId, host.sessionEpoch, 1, out output)
                == CoinBaselineWire.Result.Rejected, "wire-conflicting-duplicate");
            Check(receiver.Accept(snapshot.Packet(1), host.wireSessionId, host.sessionEpoch, 1, out output)
                == CoinBaselineWire.Result.Ignored, "wire-poisoned-sequence-no-revival");
            var next = new CoinBaselineWire.Snapshot(host.BuildCoinBaseline(), 9, 1, 199);
            for (int i = 0; i < next.Count; i++)
                receiver.Accept(next.Packet(i), host.wireSessionId, host.sessionEpoch, 1, out output);
            Check(output != null, "wire-newer-repairs-conflict");
            Check(receiver.Accept(snapshot.Packet(0), host.wireSessionId, host.sessionEpoch, 1, out output)
                == CoinBaselineWire.Result.Ignored, "wire-old-sequence-ignored");
            receiver = new CoinBaselineWire.Receiver();
            CoinBaselineWire.Result result = CoinBaselineWire.Result.Pending;
            for (int i = 0; i < snapshot.Count; i++) {
                byte[] packet = snapshot.Packet(i);
                if (i == snapshot.Count - 1) packet[packet.Length - 1] ^= 1;
                result = receiver.Accept(packet, host.wireSessionId, host.sessionEpoch, 1, out output);
            }
            Check(result == CoinBaselineWire.Result.Rejected && output == null, "wire-whole-digest-required");
            foreach (int field in new[] { 0, 4, 5, 6, 7, 8, 16, 20, 24 }) {
                byte[] packet = snapshot.Packet(0);
                if (field == 8) Array.Clear(packet, 8, 8);
                else if (field == 16) Array.Copy(BitConverter.GetBytes(int.MaxValue), 0, packet, 16, 4);
                else if (field == 24) Array.Clear(packet, 24, 4);
                else packet[field] ^= 1;
                Check(!CoinBaselineWire.Validate(packet), "wire-invalid-field-" + field);
            }
            Check(!CoinBaselineWire.Validate(new byte[63]) && !CoinBaselineWire.Validate(new byte[1165]),
                "wire-size-bounds");
            receiver = new CoinBaselineWire.Receiver();
            Check(receiver.Accept(snapshot.Packet(0), host.wireSessionId, host.sessionEpoch, 2, out output)
                == CoinBaselineWire.Result.Rejected, "wire-floor-guard");
            receiver.Accept(snapshot.Packet(0), host.wireSessionId, host.sessionEpoch, 1, out output);
            for (int i = 1; i < snapshot.Count; i++)
                receiver.Accept(snapshot.Packet(i), host.wireSessionId, host.sessionEpoch + 1, 1, out output);
            Check(output == null, "wire-epoch-clears-partial");
            receiver.Accept(snapshot.Packet(0), host.wireSessionId, host.sessionEpoch + 1, 1, out output);
            Check(output != null, "wire-new-epoch-completes-own-parts");
            byte[] payload = host.BuildCoinBaseline();
            var immutable = new CoinBaselineWire.Snapshot(payload, 20, 1, 199);
            payload[0] ^= 1;
            Check(immutable.Packet(0)[CoinBaselineWire.Header] != payload[0], "wire-snapshot-clones-input");
            receiver = new CoinBaselineWire.Receiver();
            receiver.Accept(snapshot.Packet(0), host.wireSessionId, host.sessionEpoch, 1, out output);
            Guid anotherWire = Guid.NewGuid();
            for (int i = 1; i < snapshot.Count; i++)
                receiver.Accept(snapshot.Packet(i), anotherWire, host.sessionEpoch, 1, out output);
            Check(output == null, "wire-session-clears-partial");
            receiver.Accept(snapshot.Packet(0), anotherWire, host.sessionEpoch, 1, out output);
            Check(output != null, "wire-new-session-completes-own-parts");
        }
        private static void SnapshotCases()
        {
            foreach (int count in new[] { 0, 1, 31, 32, 256, 257, 1024 })
            {
                EtgMultiplayerPlugin host = CoinClient(); host.hosting = true;
                for (uint i = 1; i <= count; i++)
                {
                    host.coinTerminals.MarkGrounded(i, i);
                    host.worldCoins[i] = new WorldCoin { coinId = i, revision = i, floor = 1,
                        phase = CoinPhaseGrounded, amount = 5, pickupObjectId = 68 };
                }
                byte[] payload = host.BuildCoinBaseline();
                Check(BitConverter.ToUInt16(payload, 44) == count, "snapshot-full-live-" + count);
                var snapshot = new CoinBaselineWire.Snapshot(payload, 1, 1, (uint)count);
                var receiver = new CoinBaselineWire.Receiver();
                byte[] result = null;
                bool bounded = true;
                for (int i = snapshot.Count - 1; i >= 0; i--)
                {
                    byte[] packet = snapshot.Packet(i);
                    bounded &= CoinBaselineWire.Validate(packet) && packet.Length + WireProtocol.EnvelopeSize <= WireProtocol.DatagramBudget;
                    byte[] complete;
                    if (receiver.Accept(packet, host.wireSessionId, host.sessionEpoch, 1, out complete)
                        == CoinBaselineWire.Result.Complete) result = complete;
                }
                Check(bounded && result != null && result.Length == payload.Length, "snapshot-bounded-reverse-" + count);
                EtgMultiplayerPlugin client = CoinClient();
                client.HandleCoinBaseline(result); client.TickRecoveryBarrier();
                Check(client.worldCoins.Count == count && client.liveCoinsInstalled
                    && client.recoveryReadiness.GameplayAllowed, "snapshot-all-installed-" + count);
            }
            foreach (int count in new[] { 64, 65, 4096 })
            {
                EtgMultiplayerPlugin host = CoinClient(); host.hosting = true;
                for (uint i = 1; i <= count; i++) host.coinTerminals.MarkTerminal(i, CoinTerminalState.Expired, 0);
                byte[] payload = host.BuildCoinBaseline();
                Check(BitConverter.ToUInt16(payload, 42) == count, "snapshot-full-terminals-" + count);
                EtgMultiplayerPlugin client = CoinClient();
                client.HandleCoinBaseline(payload);
                Check(client.coinTerminals.Count == count, "snapshot-terminal-install-" + count);
            }
        }
    }

    internal static class RecoveryCoinSnapshotTests
    {
        private static int Main()
        {
            return EtgMultiplayerPlugin.RunSnapshotCases();
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        internal static int RunSnapshotCases()
        {
            SnapshotCases();
            WireCases();
#if COIN_SNAPSHOT_TRANSFER
            TransferCases();
            TransferFaultCases();
#endif
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
