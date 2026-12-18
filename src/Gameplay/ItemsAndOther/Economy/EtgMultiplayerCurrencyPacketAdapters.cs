using System;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class CoinPacketBodyCodec
    {
        internal static IncomeCommit DecodeLedger(byte[] packet)
        {
            IncomeCommit value = new IncomeCommit();
            value.BranchId = EnvelopeCodec.ReadGuid(packet, 6);
            value.CommitSeq = BitConverter.ToUInt64(packet, 22);
            value.CumulativeEarned = BitConverter.ToInt64(packet, 30);
            value.ContentHash = BitConverter.ToUInt32(packet, 38);
            value.CoinId = BitConverter.ToUInt32(packet, 42);
            value.CollectorSlot = packet[48];
            value.SourceEventId = BitConverter.ToUInt64(packet, 49);
            value.Ordinal = BitConverter.ToUInt32(packet, 57);
            value.TerminalRevision = BitConverter.ToUInt32(packet, 61);
            return value;
        }

        internal static byte[] Ledger(int size, uint magic, byte opcode, byte revisionByte, IncomeCommit commit)
        {
            byte[] packet = new byte[size];
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 0, magic);
            packet[4] = opcode;
            packet[5] = revisionByte;
            Array.Copy(commit.BranchId.ToByteArray(), 0, packet, 6, 16);
            EtgMultiplayerPlugin.CoinNativeWords.U64(packet, 22, commit.CommitSeq);
            EtgMultiplayerPlugin.CoinNativeWords.U64(packet, 30, unchecked((ulong)commit.CumulativeEarned));
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 38, commit.ContentHash);
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 42, commit.CoinId);
            EtgMultiplayerPlugin.CoinNativeWords.U16(packet, 46, (ushort)0);
            packet[48] = commit.CollectorSlot;
            EtgMultiplayerPlugin.CoinNativeWords.U64(packet, 49, commit.SourceEventId);
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 57, commit.Ordinal);
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 61, commit.TerminalRevision);
            return packet;
        }

        // ---- builders ----

        // 币"现在在哪"只能从本进程的显示副本读：入世坐标是 `LootEngine` 抛出瞬间的位姿，
        // 之后 `DebrisObject` 会把它弹开（原生 `SpawnCurrency` 每枚给不同初速）。
        // 未拾取期间主机每 0.6s 重播 spawn，重播必须带上当前落点，否则客机只能永远
        // 停在入世点：实测同一批 3 枚，主机落点散开 1.5-3.1 单位、客机三枚完全重叠。
        internal static Vector2 SelectPose(EtgMultiplayerPlugin.WorldCoin coin)
        {
            if (coin == null) return Vector2.zero;
            if (!ReferenceEquals(coin.pickup, null) && coin.pickup != null)
            {
                Vector2 live = coin.pickup.transform.position;
                if (!float.IsNaN(live.x) && !float.IsInfinity(live.x) && !float.IsNaN(live.y) && !float.IsInfinity(live.y)) return live;
            }
            return coin.position;
        }

        internal static byte[] Spawn(int size, uint magic, byte opcode, byte revisionByte, EtgMultiplayerPlugin.WorldCoin coin, Vector2 pose)
        {
            byte[] packet = new byte[size];
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 0, magic);
            packet[4] = opcode;
            packet[5] = revisionByte;
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 6, coin.coinId);
            EtgMultiplayerPlugin.CoinNativeWords.U16(packet, 10, coin.pickupObjectId);
            EtgMultiplayerPlugin.CoinNativeWords.U16(packet, 12, (ushort)coin.amount);
            EtgMultiplayerPlugin.CoinNativeWords.Single(packet, 14, pose.x);
            EtgMultiplayerPlugin.CoinNativeWords.Single(packet, 18, pose.y);
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 22, coin.revision);
            EtgMultiplayerPlugin.CoinNativeWords.U64(packet, 26, coin.sourceEventId);
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 34, coin.ordinal);
            return packet;
        }

        internal static byte[] Claim(int size, uint magic, byte opcode, byte revisionByte, uint coinId, uint claimId, Vector2 at)
        {
            byte[] packet = new byte[size];
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 0, magic);
            packet[4] = opcode;
            packet[5] = revisionByte;
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 6, coinId);
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 10, claimId);
            EtgMultiplayerPlugin.CoinNativeWords.Single(packet, 14, at.x);
            EtgMultiplayerPlugin.CoinNativeWords.Single(packet, 18, at.y);
            return packet;
        }

        internal static byte[] Grant(int size, uint magic, byte opcode, byte revisionByte, IncomeCommit commit, int amount)
        {
            byte[] packet = new byte[size];
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 0, magic);
            packet[4] = opcode;
            packet[5] = revisionByte;
            Array.Copy(commit.BranchId.ToByteArray(), 0, packet, 6, 16);
            EtgMultiplayerPlugin.CoinNativeWords.U64(packet, 22, commit.CommitSeq);
            EtgMultiplayerPlugin.CoinNativeWords.U64(packet, 30, unchecked((ulong)commit.CumulativeEarned));
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 38, commit.CoinId);
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 42, commit.ContentHash);
            // The amount is display/diagnostic only: the receiver credits
            // `cumulativeEarned - appliedEarned`, never this number.
            EtgMultiplayerPlugin.CoinNativeWords.U16(packet, 46, (ushort)Mathf.Clamp(amount, 0, 10000));
            packet[48] = commit.CollectorSlot;
            EtgMultiplayerPlugin.CoinNativeWords.U64(packet, 49, commit.SourceEventId);
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 57, commit.Ordinal);
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 61, commit.TerminalRevision);
            return packet;
        }

        internal static byte[] Adopt(int size, uint magic, byte opcode, byte revisionByte, uint token, uint coinId, uint revision)
        {
            byte[] packet = new byte[size];
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 0, magic);
            packet[4] = opcode;
            packet[5] = revisionByte;
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 6, token);
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 10, coinId);
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 14, revision);
            return packet;
        }

        internal static byte[] Remove(int size, uint magic, byte opcode, byte revisionByte, uint coinId, uint revision, byte terminalState)
        {
            byte[] packet = new byte[size];
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 0, magic);
            packet[4] = opcode;
            packet[5] = revisionByte;
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 6, coinId);
            packet[10] = terminalState;
            EtgMultiplayerPlugin.CoinNativeWords.U32(packet, 11, revision);
            return packet;
        }
    }
}
