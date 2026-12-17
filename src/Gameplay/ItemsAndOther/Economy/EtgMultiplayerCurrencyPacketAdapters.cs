using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using BepInEx;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // ---- snapshot (light repair) ----

        private void HandleCoinLedger(byte[] packet)
        {
            if (!IsClient || !AcceptCoinPacket(ref packet)) return;
            if (!IsClient || packet.Length != CoinLedgerPacketSize) return;
            Guid branch = EnvelopeCodec.ReadGuid(packet, 6);
            ulong commitSeq = BitConverter.ToUInt64(packet, 22);
            long cumulative = BitConverter.ToInt64(packet, 30);
            uint contentHash = BitConverter.ToUInt32(packet, 38);
            uint coinId = BitConverter.ToUInt32(packet, 42);
            byte collectorSlot = packet[48];
            if (!branch.Equals(IncomeBranch()))
            {
                currencyState.coinIncomeProgress.RecordStaleBranch();
                return;
            }
            if (coinId == 0u)
            {
                // A pure watermark snapshot: no coin rides with it, so it may only
                // advance the watermark through the same applicator.
                if (!currencyState.incomeBaselineInstalled || commitSeq == 0UL) return;
                IncomeCommit snapshot = SyntheticCommit(branch, commitSeq, cumulative, 0u, contentHash);
                ApplyIncomeCommit(snapshot, false);
                return;
            }
            if (!currencyState.incomeBaselineInstalled)
            {
                RequestIncomeBaseline("snapshot-before-baseline");
                return;
            }
            IncomeCommit commit = SyntheticCommit(branch, commitSeq, cumulative, coinId, contentHash);
            commit.CollectorSlot = collectorSlot;
            commit.SourceEventId = BitConverter.ToUInt64(packet, 49);
            commit.Ordinal = BitConverter.ToUInt32(packet, 57);
            commit.TerminalRevision = BitConverter.ToUInt32(packet, 61);
            ApplyIncomeCommit(commit, false);
        }

        private byte[] BuildCoinLedger(IncomeCommit commit)
        {
            byte[] packet = new byte[CoinLedgerPacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinLedger;
            packet[5] = ProtocolRevision;
            Array.Copy(commit.BranchId.ToByteArray(), 0, packet, 6, 16);
            new StatsBytes { U64 = commit.CommitSeq }.Put64(packet, 22);
            new StatsBytes { U64 = unchecked((ulong)commit.CumulativeEarned) }.Put64(packet, 30);
            new StatsBytes { U32 = commit.ContentHash }.Put32(packet, 38);
            new StatsBytes { U32 = commit.CoinId }.Put32(packet, 42);
            new StatsBytes { U16 = (ushort)0 }.Put16(packet, 46);
            packet[48] = commit.CollectorSlot;
            new StatsBytes { U64 = commit.SourceEventId }.Put64(packet, 49);
            new StatsBytes { U32 = commit.Ordinal }.Put32(packet, 57);
            new StatsBytes { U32 = commit.TerminalRevision }.Put32(packet, 61);
            return StampCoinPacket(packet);
        }

        // ---- builders ----

        // 币"现在在哪"只能从本进程的显示副本读：入世坐标是 `LootEngine` 抛出瞬间的位姿，
        // 之后 `DebrisObject` 会把它弹开（原生 `SpawnCurrency` 每枚给不同初速）。
        // 未拾取期间主机每 0.6s 重播 spawn，重播必须带上当前落点，否则客机只能永远
        // 停在入世点：实测同一批 3 枚，主机落点散开 1.5-3.1 单位、客机三枚完全重叠。
        private Vector2 CoinWirePose(WorldCoin coin)
        {
            if (coin == null) return Vector2.zero;
            if (!ReferenceEquals(coin.pickup, null) && coin.pickup != null)
            {
                Vector2 live = coin.pickup.transform.position;
                if (IsFinite(live.x) && IsFinite(live.y)) return live;
            }
            return coin.position;
        }

        private byte[] BuildCoinSpawn(WorldCoin coin)
        {
            byte[] packet = new byte[CoinSpawnPacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinSpawn;
            packet[5] = ProtocolRevision;
            new StatsBytes { U32 = coin.coinId }.Put32(packet, 6);
            new StatsBytes { U16 = coin.pickupObjectId }.Put16(packet, 10);
            new StatsBytes { U16 = (ushort)coin.amount }.Put16(packet, 12);
            Vector2 pose = CoinWirePose(coin);
            new StatsBytes { Single = pose.x }.Put32(packet, 14);
            new StatsBytes { Single = pose.y }.Put32(packet, 18);
            new StatsBytes { U32 = coin.revision }.Put32(packet, 22);
            new StatsBytes { U64 = coin.sourceEventId }.Put64(packet, 26);
            new StatsBytes { U32 = coin.ordinal }.Put32(packet, 34);
            return StampCoinPacket(packet);
        }

        private byte[] BuildCoinClaim(uint coinId, uint claimId, Vector2 at)
        {
            byte[] packet = new byte[CoinClaimPacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinClaim;
            packet[5] = ProtocolRevision;
            new StatsBytes { U32 = coinId }.Put32(packet, 6);
            new StatsBytes { U32 = claimId }.Put32(packet, 10);
            new StatsBytes { Single = at.x }.Put32(packet, 14);
            new StatsBytes { Single = at.y }.Put32(packet, 18);
            return StampCoinPacket(packet);
        }

        private byte[] BuildCoinGrant(IncomeCommit commit, int amount)
        {
            byte[] packet = new byte[CoinGrantPacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinGrant;
            packet[5] = ProtocolRevision;
            Array.Copy(commit.BranchId.ToByteArray(), 0, packet, 6, 16);
            new StatsBytes { U64 = commit.CommitSeq }.Put64(packet, 22);
            new StatsBytes { U64 = unchecked((ulong)commit.CumulativeEarned) }.Put64(packet, 30);
            new StatsBytes { U32 = commit.CoinId }.Put32(packet, 38);
            new StatsBytes { U32 = commit.ContentHash }.Put32(packet, 42);
            // The amount is display/diagnostic only: the receiver credits
            // `cumulativeEarned - appliedEarned`, never this number.
            new StatsBytes { U16 = (ushort)Mathf.Clamp(amount, 0, 10000) }.Put16(packet, 46);
            packet[48] = commit.CollectorSlot;
            new StatsBytes { U64 = commit.SourceEventId }.Put64(packet, 49);
            new StatsBytes { U32 = commit.Ordinal }.Put32(packet, 57);
            new StatsBytes { U32 = commit.TerminalRevision }.Put32(packet, 61);
            return StampCoinPacket(packet);
        }

        private byte[] BuildCoinAdopt(uint token, uint coinId, uint revision)
        {
            byte[] packet = new byte[CoinAdoptPacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinAdopt;
            packet[5] = ProtocolRevision;
            new StatsBytes { U32 = token }.Put32(packet, 6);
            new StatsBytes { U32 = coinId }.Put32(packet, 10);
            new StatsBytes { U32 = revision }.Put32(packet, 14);
            return StampCoinPacket(packet);
        }

        private byte[] BuildCoinRemove(uint coinId, uint revision, byte terminalState)
        {
            byte[] packet = new byte[CoinRemovePacketSize];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinRemove;
            packet[5] = ProtocolRevision;
            new StatsBytes { U32 = coinId }.Put32(packet, 6);
            packet[10] = terminalState;
            new StatsBytes { U32 = revision }.Put32(packet, 11);
            return StampCoinPacket(packet);
        }
    }
}
