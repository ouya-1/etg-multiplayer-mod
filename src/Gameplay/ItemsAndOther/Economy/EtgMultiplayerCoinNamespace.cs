using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct CoinNamespaceBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public ulong bits;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte b3;
            [System.Runtime.InteropServices.FieldOffset(4)] public byte b4;
            [System.Runtime.InteropServices.FieldOffset(5)] public byte b5;
            [System.Runtime.InteropServices.FieldOffset(6)] public byte b6;
            [System.Runtime.InteropServices.FieldOffset(7)] public byte b7;
        }

        private static void CoinNamespaceWrite64(byte[] packet, int offset, ulong value)
        {
            CoinNamespaceBytes bytes = default(CoinNamespaceBytes);
            bytes.bits = value;
            packet[offset] = bytes.b0;
            packet[offset + 1] = bytes.b1;
            packet[offset + 2] = bytes.b2;
            packet[offset + 3] = bytes.b3;
            packet[offset + 4] = bytes.b4;
            packet[offset + 5] = bytes.b5;
            packet[offset + 6] = bytes.b6;
            packet[offset + 7] = bytes.b7;
        }

        private readonly CoinNamespaceInstallCore coinNamespaceInstall = new CoinNamespaceInstallCore();

        private sealed class CoinNamespaceInstallCore
        {
            private ulong coinNamespace = 1;
            private ulong installingCoinNamespace;
            private bool replacingCoinNamespace;

            public ulong Active { get { return coinNamespace; } }
            public bool IsReplacing { get { return replacingCoinNamespace; } }

            public void CommitPreparedHostRollover()
            {
                coinNamespace++;
            }

            public void BeginClientInstall(ulong generation)
            {
                installingCoinNamespace = generation;
            }

            public bool NeedsReplacement(bool force)
            {
                return force || installingCoinNamespace > coinNamespace;
            }

            public bool ApplyPreparedClientNamespace(bool force)
            {
                replacingCoinNamespace = NeedsReplacement(force);
                if (replacingCoinNamespace)
                    coinNamespace = installingCoinNamespace > 0 ? installingCoinNamespace : 1;
                return replacingCoinNamespace;
            }

            public void EndCoinStateInstall()
            {
                replacingCoinNamespace = false;
            }

            public void EndClientInstall()
            {
                installingCoinNamespace = 0;
            }

            public void ResetIncome()
            {
                coinNamespace = 1;
                installingCoinNamespace = 0;
                replacingCoinNamespace = false;
            }
        }

        private byte[] StampCoinPacket(byte[] payload, ulong generation = 0)
        {
            byte[] packet = new byte[payload.Length + 8];
            Buffer.BlockCopy(payload, 0, packet, 0, payload.Length);
            CoinNamespaceWrite64(packet, payload.Length, generation == 0 ? coinNamespaceInstall.Active : generation);
            return packet;
        }

        private static bool UnpackCoinPacket(ref byte[] packet, out ulong generation)
        {
            generation = 0;
            if (packet == null || packet.Length < 14 || packet[5] != ProtocolRevision) return false;
            generation = BitConverter.ToUInt64(packet, packet.Length - 8);
            if (generation == 0) return false;
            byte[] payload = new byte[packet.Length - 8];
            Buffer.BlockCopy(packet, 0, payload, 0, payload.Length);
            packet = payload;
            return true;
        }

        private static bool IsCompleteCoinPacket(byte[] packet, int size)
        {
            return packet != null && packet.Length == size + 8 && packet[5] == ProtocolRevision
                && BitConverter.ToUInt64(packet, size) != 0;
        }

        private bool AcceptCoinPacket(ref byte[] packet, Peer peer = null, bool acknowledgement = false)
        {
            ulong generation;
            if (!UnpackCoinPacket(ref packet, out generation)) return false;
            // Income acknowledgements remain branch/participant/incarnation scoped.
            // A receiver on an older coin namespace must still be able to request repair.
            if (acknowledgement || generation == coinNamespaceInstall.Active) return true;
            if (hosting)
            {
                if (peer != null) QueueCoinBaseline(peer);
                return false;
            }
            if (generation < coinNamespaceInstall.Active)
            {
                if (packet[4] != MsgCoinGrant || packet.Length != CoinGrantPacketSize) return false;
                WalletApplication wallet = LocalWallet();
                IncomeCommit commit = new IncomeCommit {
                    BranchId = EnvelopeCodec.ReadGuid(packet, 6),
                    CommitSeq = BitConverter.ToUInt64(packet, 22),
                    CumulativeEarned = BitConverter.ToInt64(packet, 30),
                    CoinId = BitConverter.ToUInt32(packet, 38),
                    ContentHash = BitConverter.ToUInt32(packet, 42),
                    CollectorSlot = packet[48],
                    SourceEventId = BitConverter.ToUInt64(packet, 49),
                    Ordinal = BitConverter.ToUInt32(packet, 57),
                    TerminalRevision = BitConverter.ToUInt32(packet, 61)
                };
                if (!commit.IsValid || commit.BranchId != wallet.BranchId) return false;
                if (commit.CommitSeq <= wallet.InMemoryAppliedCommit
                    && commit.CumulativeEarned <= wallet.InMemoryAppliedEarned)
                {
                    SendIncomeAck(commit.CommitSeq, WalletAckState());
                    return false;
                }
            }
            HoldCoinGrant();
            return false;
        }

        private bool TryRolloverHostCoins()
        {
            if (!hosting || !sessionStarted || hostFloorCounter < 1 || hostFloorCounter > ushort.MaxValue
                || !currencyState.coinTerminals.RevisionExhausted || coinNamespaceInstall.Active == ulong.MaxValue
                || coinBaselineSnapshots.AtSequenceLimit || currencyState.worldCoins.Count > 1024) return false;
            CoinTerminalLedger replacement = CoinTerminalLedger.CreateNamespace();
            // Revision one represents retired IDs from the previous namespace.
            // Live IDs are never recycled and start strictly above this cut.
            uint revision = 2;
            HashSet<uint> grounded = new HashSet<uint>();
            foreach (KeyValuePair<uint, CoinTerminalLedger.Record> pair in currencyState.coinTerminals.SnapshotRecords())
            {
                CoinTerminalLedger.Record record = pair.Value;
                if (pair.Key == 0 || record.CoinId != pair.Key || record.Revision == 0) return false;
                if (record.State != CoinTerminalState.Grounded)
                {
                    if (record.State != CoinTerminalState.Collected && record.State != CoinTerminalState.Expired)
                        return false;
                    continue;
                }
                WorldCoin coin;
                if (!currencyState.worldCoins.TryGetValue(pair.Key, out coin) || coin == null || coin.coinId != pair.Key
                    || coin.revision != record.Revision) return false;
                grounded.Add(pair.Key);
                if (currencyState.pendingCoinExpirations.Contains(pair.Key) && coin.phase == CoinPhaseExpired) continue;
                if (coin.phase != CoinPhaseGrounded || coin.floor != hostFloorCounter
                    || float.IsNaN(coin.position.x) || float.IsInfinity(coin.position.x)
                    || float.IsNaN(coin.position.y) || float.IsInfinity(coin.position.y)
                    || !replacement.MarkGrounded(pair.Key, revision++)) return false;
            }
            foreach (KeyValuePair<uint, WorldCoin> pair in currencyState.worldCoins)
                if (!grounded.Contains(pair.Key)) return false;
            foreach (uint id in currencyState.pendingCoinExpirations)
                if (!grounded.Contains(id) || currencyState.worldCoins[id].phase != CoinPhaseExpired) return false;

            byte[] payload = BuildCoinBaseline(replacement, coinNamespaceInstall.Active + 1);
            if (!CoinBaselineWire.ValidPayload(payload)) return false;
            CoinBaselineWire.Snapshot snapshot = new CoinBaselineWire.Snapshot(payload,
                coinBaselineSnapshots.PreparedSequence, hostFloorCounter, revision - 1);
            // The immutable replacement exists before any live authority is changed.
            currencyState.coinTerminals.InstallPreparedBaseline(replacement);
            coinNamespaceInstall.CommitPreparedHostRollover();
            coinBaselineSnapshots.CommitNextSequence();
            foreach (WorldCoin coin in new List<WorldCoin>(currencyState.worldCoins.Values))
            {
                if (currencyState.pendingCoinExpirations.Contains(coin.coinId))
                {
                    RetireCoinView(coin);
                    currencyState.worldCoins.Remove(coin.coinId);
                }
                else coin.revision = currencyState.coinTerminals.RevisionOf(coin.coinId);
            }
            foreach (CoinFlight flight in currencyState.coinFlights) RetireCoinView(flight.coin);
            currencyState.coinFlights.Clear();
            currencyState.pendingCoinExpirations.Clear();
            currencyState.coinRemoveResends.Clear();
            currencyState.coinClaims.Clear();
            foreach (AnnounceWindow window in currencyState.announceWindows.Values)
            {
                if (window == null || window.Active.Count == 0) continue;
                currencyState.announcePruneScratch.Clear();
                foreach (uint k in window.Active.Keys) currencyState.announcePruneScratch.Add(k);
                for (int i = 0; i < currencyState.announcePruneScratch.Count; i++)
                {
                    uint k = currencyState.announcePruneScratch[i];
                    AnnounceReceipt receipt = window.Active[k];
                    if (receipt.CoinId == 0u) continue;
                    uint current = currencyState.coinTerminals.RevisionOf(receipt.CoinId);
                    receipt.Revision = current == 0u ? 1u : current;
                    window.Active[k] = receipt;
                }
            }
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
            return true;
        }
    }
}
