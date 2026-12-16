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
        // ---- income baseline (plan 6.5: income, live coins and the terminal cut
        // are installed by one Ready) ----

        private void RequestIncomeBaseline(string reason)
        {
            if (!IsClient || mySlot <= 0) return;
            float now = Time.unscaledTime;
            if (now < currencyState.coinBaselineRequestAt) return;
            currencyState.coinBaselineRequestAt = now + CoinBaselineRequestSeconds;
            SendIncomeAck(LocalWallet().InMemoryAppliedCommit, AckNeedBaseline);
            LogBoth("Income baseline requested (" + reason + ").");
        }

        private void HandleCoinBaseline(byte[] packet)
        {
            ulong generation;
            if (!IsClient || !UnpackCoinPacket(ref packet, out generation)) return;
            // Smallest legal baseline: header + branch/commit/cumulative/cut +
            // the two zero counts (46B), so an empty baseline is not mistaken
            // for a truncated one.
            if (!IsClient || packet.Length < 46) return;
            Guid branch = EnvelopeCodec.ReadGuid(packet, 6);
            if (branch == Guid.Empty)
            {
                currencyState.incomeStaleBranchRejects++;
                return;
            }
            if (generation < coinNamespace && LocalWallet().BranchId.Equals(branch)) return;
            ulong commitSeq = BitConverter.ToUInt64(packet, 22);
            long cumulative = BitConverter.ToInt64(packet, 30);
            uint cutRevision = BitConverter.ToUInt32(packet, 38);
            int offset = 42;
            int terminalCount = BitConverter.ToUInt16(packet, offset);
            offset += 2;
            if (terminalCount < 0 || offset + terminalCount * CoinBaselineTerminalSize + 2 > packet.Length)
            {
                currencyState.incomeProtocolErrors++;
                return;
            }
            int coinOffset = offset + terminalCount * CoinBaselineTerminalSize;
            int coinCount = BitConverter.ToUInt16(packet, coinOffset);
            coinOffset += 2;
            if (coinCount < 0 || coinOffset + coinCount * CoinBaselineCoinSize > packet.Length)
            {
                currencyState.incomeProtocolErrors++;
                return;
            }
            if (!ValidateLiveCoinBaselineRows(packet, coinOffset, coinCount))
            {
                currencyState.incomeProtocolErrors++;
                RequestIncomeBaseline("conflicting-coin-baseline");
                return;
            }
            // The branch is the host's to name: the wire session, epoch and floor
            // were already checked by the envelope gate, and adopting this branch
            // is what makes every later grant and ACK address one namespace.
            installingCoinNamespace = generation;
            try
            {
                InstallIncomeBaseline(commitSeq, cumulative, cutRevision, packet, offset, terminalCount,
                    coinOffset, coinCount, branch);
            }
            finally { installingCoinNamespace = 0; }
        }

        private static bool ValidateLiveCoinBaselineRows(byte[] packet, int coinOffset, int coinCount)
        {
            if (coinCount == 0) return true;
            Dictionary<uint, int> firstRows = new Dictionary<uint, int>();
            for (int i = 0; i < coinCount; i++)
            {
                int at = coinOffset + i * CoinBaselineCoinSize;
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
                for (int field = 4; field < CoinBaselineCoinSize - 2; field++)
                    if (packet[first + field] != packet[at + field]) return false;
            }
            return true;
        }

        private void InstallIncomeBaseline(ulong commitSeq, long cumulative, uint cutRevision,
            byte[] packet, int terminalOffset, int terminalCount, int coinOffset, int coinCount, Guid branch)
        {
            WalletApplication wallet = LocalWallet();
            bool crossBranch = !wallet.BranchId.Equals(branch)
                || (currencyState.incomeBranchAuthority != Guid.Empty && !currencyState.incomeBranchAuthority.Equals(branch));
            if (wallet.BranchId == branch)
            {
                // A delayed baseline is not a rollback authorization. Keep both
                // the native balance and its watermark monotonic in this branch.
                if (commitSeq < wallet.InMemoryAppliedCommit)
                {
                    SendIncomeAck(commitSeq, wallet.DurableAppliedCommit >= commitSeq ? AckDurable : AckInMemory);
                    return;
                }
                if ((commitSeq == wallet.InMemoryAppliedCommit && cumulative != wallet.InMemoryAppliedEarned)
                    || cumulative < wallet.InMemoryAppliedEarned)
                {
                    currencyState.incomeRecoverRequired++;
                    SendIncomeAck(wallet.InMemoryAppliedCommit, AckRecoverRequired);
                    return;
                }
            }
            // Resolve the whole live set before adopting its wallet or retiring any current coin.
            CurrencyPickup[] templates = coinCount == 0 ? null : new CurrencyPickup[coinCount];
            for (int i = 0; i < coinCount; i++)
            {
                int at = coinOffset + i * CoinBaselineCoinSize;
                templates[i] = CoinPickupFromWire(BitConverter.ToUInt16(packet, at + 4));
                if (templates[i] == null)
                {
                    currencyState.incomeProtocolErrors++;
                    RequestIncomeBaseline("unknown-coin-pickup");
                    return;
                }
            }
            CoinTerminalLedger prepared;
            if (!TryPrepareBaselineCoinState(packet, terminalOffset, terminalCount, coinOffset, coinCount,
                cutRevision, out prepared, crossBranch))
            {
                currencyState.incomeBaselineInstalled = false;
                currencyState.liveCoinsInstalled = false;
                if (recoveryReadiness.GameplayAllowed) recoveryReadiness.CancelInstall("coin-baseline-ledger");
                SendIncomeAck(wallet.InMemoryAppliedCommit, AckNeedBaseline);
                return;
            }
            // From here on this process speaks the host's income namespace, and
            // so does its wallet: a wallet that kept a locally derived branch
            // would refuse every commit the host mints under its own branch.
            currencyState.incomeBranchAuthority = branch;
            // Invalidate the previous namespace before publishing the new income
            // and coin installs. A later Tick must not cancel this very baseline.
            BeginRecoveryBarrier("income-baseline", (ushort)(IsClient ? myFloor : hostFloorCounter));
            bool ready = IncomeApplicationReady(true);
            // Empty and restored baselines install live floor state too. Defer
            // before resetting the wallet, adopting its watermark or sending ACK.
            if (!ready)
            {
                currencyState.incomePendingNotReady++;
                return;
            }
            bool branchChanged = !wallet.BranchId.Equals(branch);
            if (branchChanged)
            {
                if (currencyState.incomeWalletRestored)
                {
                    // This wallet was restored from another branch's snapshot (a
                    // host continuation, or a reconnect across a rollback): the
                    // native wallet already contains that snapshot's income, so
                    // the baseline is adopted and never credited again.
                    wallet.Reset(participantId, branch);
                    wallet.AdoptPendingBaseline(commitSeq, cumulative, baselineIdFrom(branch, commitSeq, cumulative));
                    currencyState.incomeBaselineId = wallet.PendingBaselineId;
                    currencyState.incomeBaselineInstalled = true;
                    currencyState.incomeBaselineRelabels++;
                    InstallBaselineCoinState(packet, terminalOffset, terminalCount, coinOffset, coinCount,
                        cutRevision, prepared, templates, crossBranch);
                    LogBoth("Income baseline adopted across branches: branch=" + WireSessionKey.ShortId(branch)
                        + " commit=" + commitSeq + " cumulative=" + cumulative + " (" + wallet.Describe() + ")");
                    RequestIncomePersist();
                    SendIncomeAck(commitSeq, AckInMemory);
                    return;
                }
                // A fresh participant that only ran a local placeholder wallet:
                // restart it under the host's branch.  Its watermark is zero, so
                // the baseline below is what credits the team cumulative.
                wallet.Reset(participantId, branch);
            }
            if (commitSeq != 0UL)
            {
                // A joining participant is authorized for the team income of the
                // run (the preserved C policy), and the install is the one place
                // that may credit a whole cumulative at once - through the same
                // applicator, so a wallet that already covers it credits nothing.
                uint contentHash = CommitContentHash(branch, commitSeq, cumulative, 0u, 0UL, 0u);
                IncomeCommit baseline = SyntheticCommit(branch, commitSeq, cumulative, 0u, contentHash);
                IncomeApplyResult result = IncomeApplicator.Apply(wallet, baseline, ready);
                if (result.Outcome == IncomeOutcome.PendingNotReady)
                {
                    currencyState.incomePendingNotReady++;
                    return;
                }
                if (result.Outcome == IncomeOutcome.ProtocolError
                    || result.Outcome == IncomeOutcome.RecoverRequired)
                {
                    // The file and the host disagree: adopt the host's baseline
                    // explicitly (it is the authority) but keep the count.
                    currencyState.incomeRecoverRequired++;
                }
                else if (result.Delta != 0L && ready)
                {
                    PlayerController player = GameManager.Instance != null
                        ? GameManager.Instance.PrimaryPlayer : null;
                    if (player != null && player.carriedConsumables != null)
                        player.carriedConsumables.Currency += (int)Math.Min(result.Delta, int.MaxValue);
                    currencyState.incomeAppliedDelta += result.Delta;
                }
            }
            currencyState.incomeBaselineId = baselineIdFrom(branch, commitSeq, cumulative);
            wallet.AdoptPendingBaseline(commitSeq, cumulative, currencyState.incomeBaselineId);
            currencyState.incomeBaselineInstalled = true;
            currencyState.incomeBaselineInstalls++;
            InstallBaselineCoinState(packet, terminalOffset, terminalCount, coinOffset, coinCount, cutRevision, prepared, templates, crossBranch);
            LogBoth("Income baseline installed: branch=" + WireSessionKey.ShortId(branch)
                + " commit=" + commitSeq + " cumulative=" + cumulative
                + " cut=" + cutRevision + " terminals=" + terminalCount + " coins=" + coinCount
                + " (" + wallet.Describe() + ")");
            RequestIncomePersist();
            SendIncomeAck(commitSeq, AckInMemory);
        }

        private bool TryPrepareBaselineCoinState(byte[] packet, int terminalOffset, int terminalCount,
            int coinOffset, int coinCount, uint cutRevision, out CoinTerminalLedger prepared,
            bool replaceCoinNamespace = false)
        {
            List<CoinTerminalLedger.Record> terminals = new List<CoinTerminalLedger.Record>();
            for (int i = 0; i < terminalCount; i++)
            {
                int at = terminalOffset + i * CoinBaselineTerminalSize;
                terminals.Add(new CoinTerminalLedger.Record {
                    CoinId = BitConverter.ToUInt32(packet, at),
                    Revision = BitConverter.ToUInt32(packet, at + 4), State = packet[at + 8]
                });
            }
            HashSet<uint> liveIds = new HashSet<uint>();
            for (int i = 0; i < coinCount; i++)
            {
                int at = coinOffset + i * CoinBaselineCoinSize;
                if (BitConverter.ToUInt16(packet, at + 32) == (ushort)(IsClient ? myFloor : hostFloorCounter))
                    liveIds.Add(BitConverter.ToUInt32(packet, at));
            }
            CoinTerminalLedger source = (replaceCoinNamespace || installingCoinNamespace > coinNamespace)
                ? new CoinTerminalLedger() : currencyState.coinTerminals;
            return source.TryPrepareBaseline(terminals, liveIds, cutRevision,
                coinSnapshotApplying ? (uint?)coinSnapshotRevisionBoundary : null, out prepared);
        }

        // The terminal prefix, the live-coin set and the cut are part of the same
        // install as the watermark: past the cut the host guarantees an old
        // datagram cannot arrive, so the ledger may forget those records.
        private void InstallBaselineCoinState(byte[] packet, int terminalOffset, int terminalCount,
            int coinOffset, int coinCount, uint cutRevision, CoinTerminalLedger prepared, CurrencyPickup[] templates,
            bool replaceCoinNamespace = false)
        {
            currencyState.incomeBaselineInstalled = false;
            currencyState.liveCoinsInstalled = false;
            try
            {
                currencyState.coinTerminals.InstallPreparedBaseline(prepared);
                replacingCoinNamespace = replaceCoinNamespace || installingCoinNamespace > coinNamespace;
                if (replacingCoinNamespace)
                {
                    coinNamespace = installingCoinNamespace > 0 ? installingCoinNamespace : 1;
                    currencyState.clientClaims.Clear();
                    foreach (AnnouncedCoin announced in currencyState.announcedCoins.Values)
                    {
                        announced.adoptedCoinId = 0;
                        announced.adoptedRevision = 0;
                    }
                    foreach (CoinFlight flight in currencyState.coinFlights) RetireCoinView(flight.coin);
                    currencyState.coinFlights.Clear();
                }
                if (!ApplyLiveCoinBaseline(packet, coinOffset, coinCount, templates)) return;
                currencyState.liveCoinsInstalled = true;
                currencyState.incomeBaselineInstalled = true;
                currencyState.incomeInstalledNamespace = recoveryReadiness.Current;
                int compacted = currencyState.coinTerminals.CompactBehindCut(cutRevision);
                if (compacted > 0)
                    LogBoth("Coin terminal ledger compacted behind cut " + cutRevision
                        + " (dropped=" + compacted + ", " + currencyState.coinTerminals.Describe() + ")");
                TryCompleteAllAdoptedCoins();
            }
            finally
            {
                replacingCoinNamespace = false;
                // A previously ready barrier is latched; incomplete replacement
                // must revoke it as well as clearing the per-domain flags.
                if (!currencyState.liveCoinsInstalled && recoveryReadiness.GameplayAllowed)
                    recoveryReadiness.CancelInstall("live-coin-baseline-incomplete");
            }
        }

        private static Guid baselineIdFrom(Guid branch, ulong commitSeq, long cumulative)
        {
            byte[] bytes = new byte[16];
            Array.Copy(branch.ToByteArray(), 0, bytes, 0, 16);
            byte[] numbers = new byte[16];
            new StatsBytes { U64 = commitSeq }.Put64(numbers, 0);
            new StatsBytes { U64 = unchecked((ulong)cumulative) }.Put64(numbers, 8);
            for (int i = 0; i < 16; i++) bytes[i] ^= numbers[i];
            bytes[0] ^= 0x52; bytes[1] ^= 0x33; // "R3"
            return new Guid(bytes);
        }

        private bool ApplyLiveCoinBaseline(byte[] packet, int coinOffset, int coinCount, CurrencyPickup[] templates)
        {
            // Live coins are floor state: the install replaces this process's
            // grounded set for the baseline's floor and leaves the income
            // watermark untouched.
            List<uint> keep = new List<uint>();
            bool complete = true;
            for (int i = 0; i < coinCount; i++)
            {
                int at = coinOffset + i * CoinBaselineCoinSize;
                uint coinId = BitConverter.ToUInt32(packet, at);
                ushort floor = BitConverter.ToUInt16(packet, at + 32);
                if (floor != (ushort)(IsClient ? myFloor : hostFloorCounter)) continue;
                WorldCoin existing;
                currencyState.worldCoins.TryGetValue(coinId, out existing);
                if (currencyState.coinTerminals.IsTerminal(coinId))
                {
                    if (existing != null && existing.phase == CoinPhaseGrounded) DestroyCoinReplica(coinId);
                    continue;
                }
                keep.Add(coinId);
                uint revision = BitConverter.ToUInt32(packet, at + 16);
                // Baselines are sequenced against each other. For an equal
                // revision the snapshot follows the spawn, but a newer spawn
                // may already have arrived while this snapshot was in flight.
                bool keepPose = !replacingCoinNamespace && existing != null && existing.revision > revision;
                if (keepPose) revision = existing.revision;
                bool suppressMeta = MetaCoinRules.ShouldSuppressClientMetaReplica(currencyState.localCollectedMetaCoins.Contains(coinId));
                // Native meta pickup removes the display, not its grounded row.
                // Keep its newer pose clock, but still validate and admit the row.
                if (suppressMeta && !replacingCoinNamespace && revision != 0u)
                    revision = Math.Max(revision, currencyState.coinTerminals.RevisionOf(coinId));
                if (!currencyState.coinTerminals.InstallGroundedPose(coinId, revision))
                {
                    currencyState.coinTerminalCapacityHolds++;
                    complete = false;
                    RequestIncomeBaseline("live-coin-ledger");
                    continue;
                }
                if (suppressMeta)
                {
                    if (existing != null) DestroyCoinReplica(coinId);
                    continue;
                }
                if (existing != null)
                {
                    existing.revision = revision;
                    if (existing.phase == CoinPhaseGrounded && existing.pickup != null)
                    {
                        // #382: 基线也带主机当前落点，但重播只在入世后 20s 内进行。
                        // 基线装在窗口之后（后加入/恢复/命名空间轮换）时，客机手里
                        // 是一个还在入世点的旧副本，不跟位就永远错着。沿用与重播
                        // 同一套守卫，权威状态与终态不动。
                        if (!keepPose)
                            FollowCoinWirePose(existing, new Vector2(BitConverter.ToSingle(packet, at + 8),
                                BitConverter.ToSingle(packet, at + 12)));
                        continue;
                    }
                    if (existing.phase != CoinPhaseGrounded || existing.pickup != null) continue;
                    DestroyCoinReplica(coinId);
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
                    coin.spawnedAt = Time.unscaledTime - coin.personalElapsed;
                    coin.personalExpiresAt = Time.unscaledTime + Mathf.Max(0f, coin.personalLifespan - coin.personalElapsed);
                }
                coin.floor = floor;
                coin.phase = CoinPhaseGrounded;
                currencyState.worldCoins[coinId] = coin;
                CreateCoinReplica(coin, templates[i]);
                if (coin.pickup == null) { complete = false; continue; }
                currencyState.liveBaselineCoins++;
            }
            List<uint> stale = null;
            foreach (KeyValuePair<uint, WorldCoin> pair in currencyState.worldCoins)
            {
                if (pair.Value.phase != CoinPhaseGrounded) continue;
                if (keep.Contains(pair.Key)) continue;
                if (!replacingCoinNamespace && coinSnapshotApplying
                    && pair.Value.revision > coinSnapshotRevisionBoundary) continue;
                if (stale == null) stale = new List<uint>();
                stale.Add(pair.Key);
            }
            if (stale != null)
                for (int i = 0; i < stale.Count; i++) DestroyCoinReplica(stale[i]);
            currencyState.liveBaselineInstalls++;
            return complete;
        }

        // Host side: build the install snapshot.  The live coins of the floor and
        // the bounded terminal prefix ride with the income watermark, because a
        // receiver that gets only one of them is not recovered.
        private byte[] BuildCoinBaseline(CoinTerminalLedger replacement = null, ulong generation = 0)
        {
            CoinTerminalLedger ledger = replacement ?? currencyState.coinTerminals;
            // Keep the ledger's ordered snapshot; count and write without staging filtered lists.
            var records = ledger.SnapshotRecords();
            int terminalCount = 0;
            foreach (var record in records)
                if (record.Value.State != CoinTerminalState.Grounded) terminalCount++;
            int coinCount = 0;
            foreach (var pair in currencyState.worldCoins)
                if (pair.Value.phase == CoinPhaseGrounded) coinCount++;

            // Include the StampCoinPacket namespace suffix in the sole output buffer.
            int size = 42 + 2 + terminalCount * CoinBaselineTerminalSize + 2
                + coinCount * CoinBaselineCoinSize + 8;
            byte[] packet = new byte[size];
            new StatsBytes { U32 = Magic }.Put32(packet, 0);
            packet[4] = MsgCoinBaseline;
            packet[5] = ProtocolRevision;
            Array.Copy(IncomeBranch().ToByteArray(), 0, packet, 6, 16);
            new StatsBytes { U64 = currencyState.incomeLedger.CommitSeq }.Put64(packet, 22);
            new StatsBytes { U64 = unchecked((ulong)currencyState.incomeLedger.TotalCommitted) }.Put64(packet, 30);
            new StatsBytes { U32 = ledger.CutRevision }.Put32(packet, 38);
            int offset = 42;
            new StatsBytes { U16 = (ushort)terminalCount }.Put16(packet, offset);
            offset += 2;
            foreach (var record in records)
            {
                if (record.Value.State == CoinTerminalState.Grounded) continue;
                new StatsBytes { U32 = record.Key }.Put32(packet, offset);
                new StatsBytes { U32 = record.Value.Revision }.Put32(packet, offset + 4);
                packet[offset + 8] = record.Value.State;
                offset += CoinBaselineTerminalSize;
            }
            new StatsBytes { U16 = (ushort)coinCount }.Put16(packet, offset);
            offset += 2;
            foreach (var pair in currencyState.worldCoins)
            {
                WorldCoin coin = pair.Value;
                if (coin.phase != CoinPhaseGrounded) continue;
                new StatsBytes { U32 = coin.coinId }.Put32(packet, offset);
                new StatsBytes { U16 = coin.pickupObjectId }.Put16(packet, offset + 4);
                new StatsBytes { U16 = (ushort)coin.amount }.Put16(packet, offset + 6);
                Vector2 pose = CoinWirePose(coin);
                new StatsBytes { Single = pose.x }.Put32(packet, offset + 8);
                new StatsBytes { Single = pose.y }.Put32(packet, offset + 12);
                uint revision = replacement == null ? coin.revision : ledger.RevisionOf(coin.coinId);
                new StatsBytes { U32 = revision }.Put32(packet, offset + 16);
                new StatsBytes { U64 = coin.sourceEventId }.Put64(packet, offset + 20);
                new StatsBytes { U32 = coin.ordinal }.Put32(packet, offset + 28);
                new StatsBytes { U16 = (ushort)coin.floor }.Put16(packet, offset + 32);
                ushort remainCs = 0;
                if (coin.personalOwnerSlot >= 0 && coin.personalLifespan > 0f)
                {
                    float remaining = Mathf.Max(0.01f, coin.personalLifespan - coin.personalElapsed);
                    int cs = Mathf.RoundToInt(remaining * 100f);
                    if (cs < 1) cs = 1;
                    if (cs > 60000) cs = 60000;
                    remainCs = (ushort)cs;
                }
                new StatsBytes { U16 = remainCs }.Put16(packet, offset + 34);
                offset += CoinBaselineCoinSize;
            }
            new StatsBytes { U64 = generation == 0 ? coinNamespace : generation }.Put64(packet, offset);
            return packet;
        }

        private void SendIncomeBaseline(Peer peer, string reason)
        {
            if (peer == null || peer.handle.IsValid == false || !hosting) return;
            currencyState.incomeBaselineRequestsServed++;
            QueueCoinBaseline(peer);
        }

        // Local install used at session start (all participants at zero) and by
        // the checkpoint continuation (the restored branch and commit).
        private void InstallLocalIncomeBaseline(ulong commitSeq, long cumulative)
        {
            WalletApplication wallet = LocalWallet();
            wallet.AdoptBaseline(commitSeq, cumulative, baselineIdFrom(wallet.BranchId, commitSeq, cumulative));
            currencyState.incomeBaselineId = wallet.PendingBaselineId;
            currencyState.incomeBranchAuthority = wallet.BranchId;
            currencyState.incomeWalletRestored = false;
            currencyState.incomeBaselineInstalled = true;
            // At a fresh start there are no live coins to install; the flag says
            // the (empty) live set is the one this baseline describes.
            currencyState.liveCoinsInstalled = true;
        }

        // Host side: adopt a checkpoint continuation.  The restored state is a
        // *new* branch (a rollback must not be re-applied) that carries the
        // checkpoint's commit number and cumulative forward.
        private void AdoptIncomeContinuation(Guid branch, ulong commitSeq, long cumulative)
        {
            WaitForIncomeRecoveryWrite();
            currencyState.incomePersistPending = false;
            currencyState.incomePersistInFlight = false;
            currencyState.incomePersistAttempts = 0;
            currencyState.incomePersistAt = 0f;
            currencyState.persistCommitSeq = 0;
            currencyState.persistCumulative = 0;
            currencyState.incomeLedger.Reset(branch);
            currencyState.incomeLedger.CommitSeq = commitSeq;
            currencyState.incomeLedger.TotalCommitted = cumulative;
            currencyState.incomeWallets.Clear();
            currencyState.coinClaims.Clear();
            currencyState.pendingIncomeCommits.Clear();
            currencyState.announceWindows.Clear();
            LocalWallet();
            InstallLocalIncomeBaseline(commitSeq, cumulative);
            currencyState.incomeBaselineInstalls++;
        }

        // ---- recovery domains (plan 6.5) ----

        // The income and live-coin domains the recovery barrier waits for.  Each
        // one reports a real install for the *same* baseline id: the watermark
        // install credits nothing until the wallet is really there, and the live
        // coin install is part of the same snapshot, so a receiver that has only
        // one of them is still "catching up".
        private sealed class IncomeDomainProvider : IRecoveryDomainProvider
        {
            private readonly EtgMultiplayerPlugin plugin;
            private readonly string domain;

            public IncomeDomainProvider(EtgMultiplayerPlugin plugin, string domain)
            {
                this.plugin = plugin;
                this.domain = domain;
            }

            public string Domain { get { return domain; } }

            public bool IsReady(RecoveryBaseline baseline)
            {
                return plugin.IncomeDomainReady(domain, baseline);
            }

            public void OnRecoveryCancelled(string reason)
            {
                plugin.OnIncomeRecoveryCancelled(domain, reason);
            }
        }

        private bool IncomeDomainReady(string domain, RecoveryBaseline baseline)
        {
            if (!RecoveryNamespaceMatches(baseline) || (domain != "income" && domain != "live-coins")) return false;
            if (hosting) return true;   // the host owns the authority it would install
            if (!currencyState.incomeBaselineInstalled || !baseline.SameNamespace(currencyState.incomeInstalledNamespace)
                || !LocalWallet().BranchId.Equals(baseline.BranchId)) return false;
            if (domain == "live-coins") return currencyState.liveCoinsInstalled;
            return true;
        }

        private void OnIncomeRecoveryCancelled(string domain, string reason)
        {
            // A different session/branch/floor invalidated the install: the next
            // baseline must be installed again from the host, and nothing may be
            // credited in the meantime.
            if (hosting) return;
            currencyState.incomeBaselineInstalled = false;
            currencyState.liveCoinsInstalled = false;
            currencyState.incomeInstalledNamespace = new RecoveryBaseline();
            currencyState.incomeBaselineCancels++;
            LogBoth("Income domain '" + domain + "' install cancelled (" + reason + ").");
        }
    }
}
