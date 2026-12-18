using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using BepInEx;
using UnityEngine;

using WorldCoin = EtgMultiplayer.EtgMultiplayerPlugin.WorldCoin;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;

namespace EtgMultiplayer
{
    internal static class CurrencyBaselineFlow
    {
        internal interface IPort
        {
            bool Client { get; }
            int Slot { get; }
            ushort Floor { get; }
            Guid Participant { get; }
            Guid Authority { get; }
            bool Restored { get; }
            CoinNamespaceInstallCore Namespace { get; }
            CoinIncomeProgressCore Progress { get; }
            IncomeBaselinePersistenceCore Persistence { get; }
            CoinTerminalLedger Ledger { get; }
            uint? Frontier { get; }
            int CoinSize { get; }
            int TerminalSize { get; }
            byte AckDurableCode { get; }
            byte AckInMemoryCode { get; }
            byte AckRecoverRequiredCode { get; }
            byte AckNeedBaselineCode { get; }
            WalletApplication Wallet();
            bool Unpack(ref byte[] packet, out ulong generation);
            void Ack(ulong seq, byte code);
            void Log(string message);
            void Request(string reason);
            CurrencyPickup Template(ushort id);
            void RejectLedger();
            void BeginBarrier();
            bool Ready();
            void InstallIncome();
            void Relabel();
            void CountInstall();
            void Persist();
            void PublishCoins(byte[] packet, int termAt, int terms, int coinAt, int coins, uint cut, CoinTerminalLedger ledger, CurrencyPickup[] templates, bool replace);
            IncomeCommit Commit(Guid branch, ulong seq, long total);
            void Credit(long delta);
            void ClearClaimsAndFlights();
            void InvalidatePair();
            void PublishPair();
            bool ApplyRows(byte[] packet, int at, int count, CurrencyPickup[] templates);
            void CompleteAdoptions();
            void CancelIncomplete();
            float Now { get; }
            float RequestInterval { get; }
            bool Hosting { get; }
            byte Grounded { get; }
            uint MagicValue { get; }
            byte BaselineTag { get; }
            byte Version { get; }
            ulong CommitSequence { get; }
            long TotalCommitted { get; }
            Guid Branch { get; }
            Dictionary<uint, WorldCoin> Coins { get; }
            bool SuppressMeta(uint id);
            void DestroyReplica(uint id);
            void Follow(WorldCoin coin, Vector2 position);
            void CreateReplica(WorldCoin coin, CurrencyPickup pickup);
            Vector2 WirePose(WorldCoin coin);
            void CountLiveCoin();
            void CountLiveInstall();
            void Queue(Peer peer);
            void InstallLocal();
            void WaitRecoveryWrite();
            void ResetLedger(Guid branch, ulong seq, long total);
            void ClearContinuationCaches();
            bool Matches(RecoveryBaseline baseline);
            bool IncomeInstalled { get; }
            bool LiveInstalled { get; }
            RecoveryBaseline InstalledNamespace { get; }
            void ClearInstalledNamespace();
            void WriteU16(byte[] target, int offset, ushort value);
            void WriteU32(byte[] target, int offset, uint value);
            void WriteU64(byte[] target, int offset, ulong value);
            void WriteSingle(byte[] target, int offset, float value);
        }

        internal static void HandleCoinBaseline<T>(T port, byte[] packet) where T : struct, IPort
        {
            ulong generation;
            if (!port.Client || !port.Unpack(ref packet, out generation)) return;
            // Smallest legal baseline: header + branch/commit/cumulative/cut +
            // the two zero counts (46B), so an empty baseline is not mistaken
            // for a truncated one.
            if (!port.Client || packet.Length < 46) return;
            Guid branch = EnvelopeCodec.ReadGuid(packet, 6);
            if (branch == Guid.Empty)
            {
                port.Progress.RecordStaleBranch();
                return;
            }
            if (generation < port.Namespace.Active && port.Wallet().BranchId.Equals(branch)) return;
            ulong commitSeq = BitConverter.ToUInt64(packet, 22);
            long cumulative = BitConverter.ToInt64(packet, 30);
            uint cutRevision = BitConverter.ToUInt32(packet, 38);
            int offset = 42;
            int terminalCount = BitConverter.ToUInt16(packet, offset);
            offset += 2;
            if (terminalCount < 0 || offset + terminalCount * port.TerminalSize + 2 > packet.Length)
            {
                port.Progress.RecordProtocolError();
                return;
            }
            int coinOffset = offset + terminalCount * port.TerminalSize;
            int coinCount = BitConverter.ToUInt16(packet, coinOffset);
            coinOffset += 2;
            if (coinCount < 0 || coinOffset + coinCount * port.CoinSize != packet.Length)
            {
                port.Progress.RecordProtocolError();
                return;
            }
            if (!ValidateLiveCoinBaselineRows(packet, coinOffset, coinCount, port.CoinSize))
            {
                port.Progress.RecordProtocolError();
                port.Request("conflicting-coin-baseline");
                return;
            }
            // The branch is the host's to name: the wire session, epoch and floor
            // were already checked by the envelope gate, and adopting this branch
            // is what makes every later grant and ACK address one namespace.
            port.Namespace.BeginClientInstall(generation);
            try
            {
                InstallIncomeBaseline(port, commitSeq, cumulative, cutRevision, packet, offset, terminalCount,
                    coinOffset, coinCount, branch);
            }
            finally { port.Namespace.EndClientInstall(); }
        }

        internal static bool ValidateLiveCoinBaselineRows(byte[] packet, int coinOffset, int coinCount, int coinSize)
        {
            if (coinCount == 0) return true;
            Dictionary<uint, int> firstRows = new Dictionary<uint, int>();
            for (int i = 0; i < coinCount; i++)
            {
                int at = coinOffset + i * coinSize;
                uint coinId = BitConverter.ToUInt32(packet, at);
                if (coinId == 0u) return false; // World entity ID; the pickup slot at +4 may be zero.
                int first;
                if (!firstRows.TryGetValue(coinId, out first))
                {
                    firstRows.Add(coinId, at);
                    continue;
                }
                // Counts/bounds were checked by the receiver. The final two
                // bytes are reserved; all other content must agree for one ID.
                for (int field = 4; field < coinSize - 2; field++)
                    if (packet[first + field] != packet[at + field]) return false;
            }
            return true;
        }

        internal static void InstallIncomeBaseline<T>(T port, ulong commitSeq, long cumulative, uint cutRevision,
            byte[] packet, int terminalOffset, int terminalCount, int coinOffset, int coinCount, Guid branch) where T : struct, IPort
        {
            WalletApplication wallet = port.Wallet();
            bool crossBranch = !wallet.BranchId.Equals(branch)
                || (port.Authority != Guid.Empty && !port.Authority.Equals(branch));
            if (wallet.BranchId == branch)
            {
                // A delayed baseline is not a rollback authorization. Keep both
                // the native balance and its watermark monotonic in this branch.
                if (commitSeq < wallet.InMemoryAppliedCommit)
                {
                    port.Ack(commitSeq, wallet.DurableAppliedCommit >= commitSeq ? port.AckDurableCode : port.AckInMemoryCode);
                    return;
                }
                if ((commitSeq == wallet.InMemoryAppliedCommit && cumulative != wallet.InMemoryAppliedEarned)
                    || cumulative < wallet.InMemoryAppliedEarned)
                {
                    port.Progress.RecordRecoveryRequired();
                    port.Ack(wallet.InMemoryAppliedCommit, port.AckRecoverRequiredCode);
                    return;
                }
            }
            // Resolve the whole live set before adopting its wallet or retiring any current coin.
            CurrencyPickup[] templates = coinCount == 0 ? null : new CurrencyPickup[coinCount];
            for (int i = 0; i < coinCount; i++)
            {
                int at = coinOffset + i * port.CoinSize;
                templates[i] = port.Template(BitConverter.ToUInt16(packet, at + 4));
                if (templates[i] == null)
                {
                    port.Progress.RecordProtocolError();
                    port.Request("unknown-coin-pickup");
                    return;
                }
            }
            CoinTerminalLedger prepared;
            if (!TryPrepareBaselineCoinState(port, packet, terminalOffset, terminalCount, coinOffset, coinCount,
                cutRevision, out prepared, crossBranch))
            {
                port.RejectLedger();
                port.Ack(wallet.InMemoryAppliedCommit, port.AckNeedBaselineCode);
                return;
            }
            // From here on this process speaks the host's income namespace, and
            // so does its wallet: a wallet that kept a locally derived branch
            // would refuse every commit the host mints under its own branch.
            port.Persistence.AdoptAuthoritativeBranch(branch);
            // Invalidate the previous namespace before publishing the new income
            // and coin installs. A later Tick must not cancel this very baseline.
            port.BeginBarrier();
            bool ready = port.Ready();
            // Empty and restored baselines install live floor state too. Defer
            // before resetting the wallet, adopting its watermark or sending ACK.
            if (!ready)
            {
                port.Progress.RecordPendingNotReady();
                return;
            }
            bool branchChanged = !wallet.BranchId.Equals(branch);
            if (branchChanged)
            {
                if (port.Restored)
                {
                    // This wallet was restored from another branch's snapshot (a
                    // host continuation, or a reconnect across a rollback): the
                    // native wallet already contains that snapshot's income, so
                    // the baseline is adopted and never credited again.
                    wallet.Reset(port.Participant, branch);
                    wallet.AdoptPendingBaseline(commitSeq, cumulative, baselineIdFrom(branch, commitSeq, cumulative));
                    port.Persistence.AdoptWalletBaseline(wallet);
                    port.InstallIncome();
                    port.Relabel();
                    port.PublishCoins(packet, terminalOffset, terminalCount, coinOffset, coinCount,
                        cutRevision, prepared, templates, crossBranch);
                    port.Log("Income baseline adopted across branches: branch=" + WireSessionKey.ShortId(branch)
                        + " commit=" + commitSeq + " cumulative=" + cumulative + " (" + wallet.Describe() + ")");
                    port.Persist();
                    port.Ack(commitSeq, port.AckInMemoryCode);
                    return;
                }
                // A fresh participant that only ran a local placeholder wallet:
                // restart it under the host's branch.  Its watermark is zero, so
                // the baseline below is what credits the team cumulative.
                wallet.Reset(port.Participant, branch);
            }
            if (commitSeq != 0UL)
            {
                // A joining participant is authorized for the team income of the
                // run (the preserved C policy), and the install is the one place
                // that may credit a whole cumulative at once - through the same
                // applicator, so a wallet that already covers it credits nothing.
                IncomeCommit baseline = port.Commit(branch, commitSeq, cumulative);
                IncomeApplyResult result = IncomeApplicator.Apply(wallet, baseline, ready);
                if (result.Outcome == IncomeOutcome.PendingNotReady)
                {
                    port.Progress.RecordPendingNotReady();
                    return;
                }
                if (result.Outcome == IncomeOutcome.ProtocolError
                    || result.Outcome == IncomeOutcome.RecoverRequired)
                {
                    // The file and the host disagree: adopt the host's baseline
                    // explicitly (it is the authority) but keep the count.
                    port.Progress.RecordRecoveryRequired();
                }
                else if (result.Delta != 0L && ready)
                {
                    port.Credit(result.Delta);
                    port.Progress.RecordAppliedDelta(result.Delta);
                }
            }
            port.Persistence.InstallPublishedWatermark(wallet, commitSeq, cumulative,
                baselineIdFrom(branch, commitSeq, cumulative));
            port.InstallIncome();
            port.CountInstall();
            port.PublishCoins(packet, terminalOffset, terminalCount, coinOffset, coinCount, cutRevision, prepared, templates, crossBranch);
            port.Log("Income baseline installed: branch=" + WireSessionKey.ShortId(branch)
                + " commit=" + commitSeq + " cumulative=" + cumulative
                + " cut=" + cutRevision + " terminals=" + terminalCount + " coins=" + coinCount
                + " (" + wallet.Describe() + ")");
            port.Persist();
            port.Ack(commitSeq, port.AckInMemoryCode);
        }

        internal static bool TryPrepareBaselineCoinState<T>(T port, byte[] packet, int terminalOffset, int terminalCount,
            int coinOffset, int coinCount, uint cutRevision, out CoinTerminalLedger prepared,
            bool replaceCoinNamespace = false) where T : struct, IPort
        {
            List<CoinTerminalLedger.Record> terminals = new List<CoinTerminalLedger.Record>();
            for (int i = 0; i < terminalCount; i++)
            {
                int at = terminalOffset + i * port.TerminalSize;
                terminals.Add(new CoinTerminalLedger.Record {
                    CoinId = BitConverter.ToUInt32(packet, at),
                    Revision = BitConverter.ToUInt32(packet, at + 4), State = packet[at + 8]
                });
            }
            HashSet<uint> liveIds = new HashSet<uint>();
            for (int i = 0; i < coinCount; i++)
            {
                int at = coinOffset + i * port.CoinSize;
                if (BitConverter.ToUInt16(packet, at + 32) == port.Floor)
                    liveIds.Add(BitConverter.ToUInt32(packet, at));
            }
            CoinTerminalLedger source = port.Namespace.NeedsReplacement(replaceCoinNamespace)
                ? new CoinTerminalLedger() : port.Ledger;
            return source.TryPrepareBaseline(terminals, liveIds, cutRevision,
                port.Frontier, out prepared);
        }

        internal static void InstallBaselineCoinState<T>(T port, byte[] packet, int terminalOffset, int terminalCount,
            int coinOffset, int coinCount, uint cutRevision, CoinTerminalLedger prepared, CurrencyPickup[] templates,
            bool replaceCoinNamespace = false) where T : struct, IPort
        {
            port.InvalidatePair();
            try
            {
                port.Ledger.InstallPreparedBaseline(prepared);
                if (port.Namespace.ApplyPreparedClientNamespace(replaceCoinNamespace))
                {
                    port.ClearClaimsAndFlights();
                }
                if (!port.ApplyRows(packet, coinOffset, coinCount, templates)) return;
                port.PublishPair();
                int compacted = port.Ledger.CompactBehindCut(cutRevision);
                if (compacted > 0)
                    port.Log("Coin terminal ledger compacted behind cut " + cutRevision
                        + " (dropped=" + compacted + ", " + port.Ledger.Describe() + ")");
                port.CompleteAdoptions();
            }
            finally
            {
                port.Namespace.EndCoinStateInstall();
                // A previously ready barrier is latched; incomplete replacement
                // must revoke it as well as clearing the per-domain flags.
                port.CancelIncomplete();
            }
        }

        internal static Guid baselineIdFrom(Guid branch, ulong commitSeq, long cumulative)
        {
            byte[] bytes = new byte[16];
            Array.Copy(branch.ToByteArray(), 0, bytes, 0, 16);
            for (int i = 0; i < 8; i++)
            {
                bytes[i] ^= (byte)(commitSeq >> (8 * i));
                bytes[8 + i] ^= (byte)(unchecked((ulong)cumulative) >> (8 * i));
            }
            bytes[0] ^= 0x52; bytes[1] ^= 0x33; // "R3"
            return new Guid(bytes);
        }

        internal static void RequestIncomeBaseline<T>(T port, string reason) where T : struct, IPort
        {
            if (!port.Client || port.Slot <= 0) return;
            float now = port.Now;
            if (!port.Progress.TryRequestBaseline(now, port.RequestInterval)) return;
            port.Ack(port.Wallet().InMemoryAppliedCommit, port.AckNeedBaselineCode);
            port.Log("Income baseline requested (" + reason + ").");
        }

        internal static bool ApplyLiveCoinBaseline<T>(T port, byte[] packet, int coinOffset, int coinCount, CurrencyPickup[] templates) where T : struct, IPort
        {
            // Live coins are floor state: the install replaces this process's
            // grounded set for the baseline's floor and leaves the income
            // watermark untouched.
            List<uint> keep = new List<uint>();
            bool complete = true;
            for (int i = 0; i < coinCount; i++)
            {
                int at = coinOffset + i * port.CoinSize;
                uint coinId = BitConverter.ToUInt32(packet, at);
                ushort floor = BitConverter.ToUInt16(packet, at + 32);
                if (floor != port.Floor) continue;
                WorldCoin existing;
                port.Coins.TryGetValue(coinId, out existing);
                if (port.Ledger.IsTerminal(coinId))
                {
                    if (existing != null && existing.phase == port.Grounded) port.DestroyReplica(coinId);
                    continue;
                }
                keep.Add(coinId);
                uint revision = BitConverter.ToUInt32(packet, at + 16);
                // Baselines are sequenced against each other. For an equal
                // revision the snapshot follows the spawn, but a newer spawn
                // may already have arrived while this snapshot was in flight.
                bool keepPose = !port.Namespace.IsReplacing && existing != null && existing.revision > revision;
                if (keepPose) revision = existing.revision;
                bool suppressMeta = port.SuppressMeta(coinId);
                // Native meta pickup removes the display, not its grounded row.
                // Keep its newer pose clock, but still validate and admit the row.
                if (suppressMeta && !port.Namespace.IsReplacing && revision != 0u)
                    revision = Math.Max(revision, port.Ledger.RevisionOf(coinId));
                if (!port.Ledger.InstallGroundedPose(coinId, revision))
                {
                    port.Progress.RecordCapacityHold();
                    complete = false;
                    port.Request("live-coin-ledger");
                    continue;
                }
                if (suppressMeta)
                {
                    if (existing != null) port.DestroyReplica(coinId);
                    continue;
                }
                if (existing != null)
                {
                    existing.revision = revision;
                    if (existing.phase == port.Grounded && existing.pickup != null)
                    {
                        // #382: 基线也带主机当前落点，但重播只在入世后 20s 内进行。
                        // 基线装在窗口之后（后加入/恢复/命名空间轮换）时，客机手里
                        // 是一个还在入世点的旧副本，不跟位就永远错着。沿用与重播
                        // 同一套守卫，权威状态与终态不动。
                        if (!keepPose)
                            port.Follow(existing, new Vector2(BitConverter.ToSingle(packet, at + 8),
                                BitConverter.ToSingle(packet, at + 12)));
                        continue;
                    }
                    if (existing.phase != port.Grounded || existing.pickup != null) continue;
                    port.DestroyReplica(coinId);
                }
                WorldCoin coin = new WorldCoin();
                coin.coinId = coinId;
                coin.pickupObjectId = BitConverter.ToUInt16(packet, at + 4);
                coin.amount = BitConverter.ToUInt16(packet, at + 6);
                coin.position = keepPose ? existing.position : new Vector2(BitConverter.ToSingle(packet, at + 8),
                    BitConverter.ToSingle(packet, at + 12));
                coin.revision = revision;
                coin.sourceEventId = BitConverter.ToUInt64(packet, at + 20);
                coin.ordinal = BitConverter.ToUInt32(packet, at + 28);
                coin.personalOwnerSlot = (coin.ordinal & 0x80000000u) != 0u
                    ? (int)((coin.ordinal >> 24) & 0x0Fu) : -1;
                if (coin.personalOwnerSlot >= 0)
                {
                    ushort remainCs = BitConverter.ToUInt16(packet, at + 34);
                    float fullLife = PersonalCoinRules.ResolveLifespanSeconds(BankBagItem.cachedCoinLifespan);
                    coin.personalLifespan = fullLife;
                    if (remainCs > 0 && remainCs <= 60000)
                    {
                        float remaining = remainCs * 0.01f;
                        if (remaining > fullLife) fullLife = remaining;
                        coin.personalLifespan = fullLife;
                        coin.personalElapsed = Mathf.Max(0f, fullLife - remaining);
                    }
                    else
                    {
                        coin.personalElapsed = 0f;
                    }
                    coin.spawnedAt = port.Now - coin.personalElapsed;
                    coin.personalExpiresAt = port.Now + Mathf.Max(0f, coin.personalLifespan - coin.personalElapsed);
                }
                coin.floor = floor;
                coin.phase = port.Grounded;
                port.Coins[coinId] = coin;
                port.CreateReplica(coin, templates[i]);
                if (coin.pickup == null) { complete = false; continue; }
                port.CountLiveCoin();
            }
            List<uint> stale = null;
            foreach (KeyValuePair<uint, WorldCoin> pair in port.Coins)
            {
                if (pair.Value.phase != port.Grounded) continue;
                if (keep.Contains(pair.Key)) continue;
                if (!port.Namespace.IsReplacing && port.Frontier.HasValue
                    && pair.Value.revision > port.Frontier.GetValueOrDefault()) continue;
                if (stale == null) stale = new List<uint>();
                stale.Add(pair.Key);
            }
            if (stale != null)
                for (int i = 0; i < stale.Count; i++) port.DestroyReplica(stale[i]);
            port.CountLiveInstall();
            return complete;
        }

        internal static byte[] BuildCoinBaseline<T>(T port, CoinTerminalLedger replacement = null, ulong generation = 0) where T : struct, IPort
        {
            CoinTerminalLedger ledger = replacement ?? port.Ledger;
            // Keep the ledger's ordered snapshot; count and write without staging filtered lists.
            var records = ledger.SnapshotRecords();
            int terminalCount = 0;
            foreach (var record in records)
                if (record.Value.State != CoinTerminalState.Grounded) terminalCount++;
            int coinCount = 0;
            foreach (var pair in port.Coins)
                if (pair.Value.phase == port.Grounded) coinCount++;

            // Include the StampCoinPacket namespace suffix in the sole output buffer.
            int size = 42 + 2 + terminalCount * port.TerminalSize + 2
                + coinCount * port.CoinSize + 8;
            byte[] packet = new byte[size];
            port.WriteU32(packet, 0, port.MagicValue);
            packet[4] = port.BaselineTag;
            packet[5] = port.Version;
            Array.Copy(port.Branch.ToByteArray(), 0, packet, 6, 16);
            port.WriteU64(packet, 22, port.CommitSequence);
            port.WriteU64(packet, 30, unchecked((ulong)port.TotalCommitted));
            port.WriteU32(packet, 38, ledger.CutRevision);
            int offset = 42;
            port.WriteU16(packet, offset, (ushort)terminalCount);
            offset += 2;
            foreach (var record in records)
            {
                if (record.Value.State == CoinTerminalState.Grounded) continue;
                port.WriteU32(packet, offset, record.Key);
                port.WriteU32(packet, offset + 4, record.Value.Revision);
                packet[offset + 8] = record.Value.State;
                offset += port.TerminalSize;
            }
            port.WriteU16(packet, offset, (ushort)coinCount);
            offset += 2;
            foreach (var pair in port.Coins)
            {
                WorldCoin coin = pair.Value;
                if (coin.phase != port.Grounded) continue;
                port.WriteU32(packet, offset, coin.coinId);
                port.WriteU16(packet, offset + 4, coin.pickupObjectId);
                port.WriteU16(packet, offset + 6, (ushort)coin.amount);
                Vector2 pose = port.WirePose(coin);
                port.WriteSingle(packet, offset + 8, pose.x);
                port.WriteSingle(packet, offset + 12, pose.y);
                uint revision = replacement == null ? coin.revision : ledger.RevisionOf(coin.coinId);
                port.WriteU32(packet, offset + 16, revision);
                port.WriteU64(packet, offset + 20, coin.sourceEventId);
                port.WriteU32(packet, offset + 28, coin.ordinal);
                port.WriteU16(packet, offset + 32, (ushort)coin.floor);
                ushort remainCs = 0;
                if (coin.personalOwnerSlot >= 0 && coin.personalLifespan > 0f)
                {
                    float remaining = Mathf.Max(0.01f, coin.personalLifespan - coin.personalElapsed);
                    int cs = Mathf.RoundToInt(remaining * 100f);
                    if (cs < 1) cs = 1;
                    if (cs > 60000) cs = 60000;
                    remainCs = (ushort)cs;
                }
                port.WriteU16(packet, offset + 34, remainCs);
                offset += port.CoinSize;
            }
            port.WriteU64(packet, offset, generation == 0 ? port.Namespace.Active : generation);
            return packet;
        }

        internal static void SendIncomeBaseline<T>(T port, Peer peer, string reason) where T : struct, IPort
        {
            if (peer == null || peer.handle.IsValid == false || !port.Hosting) return;
            port.Queue(peer);
        }

        internal static void InstallLocalIncomeBaseline<T>(T port, ulong commitSeq, long cumulative) where T : struct, IPort
        {
            WalletApplication wallet = port.Wallet();
            wallet.AdoptBaseline(commitSeq, cumulative, baselineIdFrom(wallet.BranchId, commitSeq, cumulative));
            port.Persistence.AdoptLocalIdentity(wallet);
            port.InstallLocal();
        }

        internal static void AdoptIncomeContinuation<T>(T port, Guid branch, ulong commitSeq, long cumulative) where T : struct, IPort
        {
            port.WaitRecoveryWrite();
            port.Progress.ResetPersistWork();
            port.Persistence.MakePersistDue();
            port.Progress.ClearContinuationWatermark();
            port.ResetLedger(branch, commitSeq, cumulative);
            port.ClearContinuationCaches();
            port.Wallet();
            InstallLocalIncomeBaseline(port, commitSeq, cumulative);
            port.CountInstall();
        }

        internal static bool IncomeDomainReady<T>(T port, string domain, RecoveryBaseline baseline) where T : struct, IPort
        {
            if (!port.Matches(baseline) || (domain != "income" && domain != "live-coins")) return false;
            if (port.Hosting) return true;   // the host owns the authority it would install
            if (!port.IncomeInstalled || !baseline.SameNamespace(port.InstalledNamespace)
                || !port.Wallet().BranchId.Equals(baseline.BranchId)) return false;
            if (domain == "live-coins") return port.LiveInstalled;
            return true;
        }

        internal static void OnIncomeRecoveryCancelled<T>(T port, string domain, string reason) where T : struct, IPort
        {
            // A different session/branch/floor invalidated the install: the next
            // baseline must be installed again from the host, and nothing may be
            // credited in the meantime.
            if (port.Hosting) return;
            port.InvalidatePair();
            port.ClearInstalledNamespace();
            port.Log("Income domain '" + domain + "' install cancelled (" + reason + ").");
        }
    }
}
