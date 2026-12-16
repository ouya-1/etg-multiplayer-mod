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
        // ---- wallet plumbing (plan 6.3) ----

        private WalletApplication LocalWallet()
        {
            return WalletFor(participantId);
        }

        // The income namespace this process must use: the host's own branch, or
        // the one the host published to this client.  Before a client has one it
        // falls back to its local derivation, which is only ever used to ask for
        // the real branch - no commit is accepted against it.
        private Guid IncomeBranch()
        {
            if (!IsClient) return CurrentBranchId();
            return incomeBranchAuthority != Guid.Empty ? incomeBranchAuthority : CurrentBranchId();
        }

        private WalletApplication WalletFor(Guid participant)
        {
            WalletApplication wallet;
            if (incomeWallets.TryGetValue(participant, out wallet)) return wallet;
            wallet = new WalletApplication();
            wallet.Reset(participant, CurrentBranchId());
            incomeWallets[participant] = wallet;
            return wallet;
        }

        private string IncomeJournalPath()
        {
            string directory = recoveryDirectory;
            if (string.IsNullOrEmpty(directory))
                directory = Path.Combine(Paths.ConfigPath, "EtgMultiplayerRecovery");
            return Path.Combine(directory, "income-" + participantId.ToString("N") + ".bin");
        }

        // A commit may only be applied to a wallet that exists, on the session's
        // own branch, with the installed baseline.  Anything else keeps the
        // commit pending instead of crediting a wallet that is not there
        // (plan 6.2 rule 3; the frozen path credited unconditionally).
        private bool IncomeApplicationReady(bool installingBaseline = false)
        {
            if (!sessionStarted || (!installingBaseline && !incomeBaselineInstalled)) return false;
            if (IsClient && mySlot <= 0) return false;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsFoyer || gm.IsLoadingLevel) return false;
            if (IsClient && (pendingStartSeen || followLoadTimer >= 0f || clientLoadingFloor != null)) return false;
            PlayerController player = gm.PrimaryPlayer;
            if (player == null || player.carriedConsumables == null) return false;
            return true;
        }

        private static uint CommitContentHash(Guid branch, ulong commitSeq, long cumulative, uint coinId,
            ulong sourceEventId, uint ordinal)
        {
            // FNV-1a 32 over the commit identity: it is what a duplicate announce
            // is compared against, so it must cover every field of the mint.
            uint hash = 2166136261u;
            // Reuse the consumed Guid array for two native-endian blocks (as in BitConverter).
            byte[] block = branch.ToByteArray();
            unchecked
            {
                for (int i = 0; i < block.Length; i++) hash = (hash ^ block[i]) * 16777619u;

                new StatsBytes { U64 = commitSeq }.Put64(block, 0);
                new StatsBytes { U64 = (ulong)cumulative }.Put64(block, 8);
                for (int i = 0; i < block.Length; i++) hash = (hash ^ block[i]) * 16777619u;

                new StatsBytes { U32 = coinId }.Put32(block, 0);
                new StatsBytes { U64 = sourceEventId }.Put64(block, 4);
                new StatsBytes { U32 = ordinal }.Put32(block, 12);
                for (int i = 0; i < block.Length; i++) hash = (hash ^ block[i]) * 16777619u;
            }
            return hash == 0u ? 1u : hash;
        }

        private static IncomeCommit SyntheticCommit(Guid branch, ulong commitSeq, long cumulative,
            uint coinId, uint contentHash)
        {
            IncomeCommit commit = new IncomeCommit();
            commit.BranchId = branch;
            commit.CommitSeq = commitSeq;
            commit.CumulativeEarned = cumulative;
            commit.CoinId = coinId;
            commit.ContentHash = contentHash == 0u ? 1u : contentHash;
            return commit;
        }

        // ---- wallet persistence: the durable watermark may never lead the file ----

        private void RequestIncomePersist()
        {
            WalletApplication wallet = LocalWallet();
            persistCommitSeq = wallet.InMemoryAppliedCommit;
            persistCumulative = wallet.InMemoryAppliedEarned;
            if (!incomePersistPending && !incomePersistInFlight)
                incomePersistAt = Math.Max(incomePersistAt, Time.unscaledTime + RecoveryPersistSeconds);
            incomePersistPending = true;
        }

        // Bounded, coalescing I/O: at most one write is outstanding and only the
        // newest watermark is written, because the watermark is cumulative and
        // therefore redoable (plan 6.3).  A failed write never advances the
        // durable watermark and never lets an ACK claim it.
        private void TickIncomePersist(float now)
        {
            CompleteIncomeRecoveryWrite(now);
            if (incomeRecoveryWrite != null || now < incomePersistAt
                || (!incomePersistPending && (failedIncomeJournalBytes == null
                    || failedIncomeJournalBranch != LocalWallet().BranchId))) return;
            if (incomePersistPending)
            {
                WalletApplication wallet = LocalWallet();
                writingIncomeWallet = wallet;
                writingIncomeBranch = wallet.BranchId;
                writingIncomeCommit = persistCommitSeq;
                writingIncomeCumulative = persistCumulative;
                incomeRecoveryWrite = WriteIncomeJournal(wallet, writingIncomeCommit, writingIncomeCumulative);
                wallet.MarkPersistStarted();
            }
            else
            {
                writingIncomeWallet = null;
                writingIncomeBranch = failedIncomeJournalBranch;
                writingIncomePayload = failedIncomeJournalBytes;
                incomeRecoveryWrite = recoveryFileWriter.Enqueue(failedIncomeJournalPath, RecoveryKindIncome, writingIncomePayload);
            }
            incomePersistPending = false;
            incomePersistInFlight = true;
            incomePersistAt = now + RecoveryPersistSeconds;
        }

        private void WaitForIncomeRecoveryWrite()
        {
            if (incomeRecoveryWrite == null) return;
            recoveryFileWriter.Wait(incomeRecoveryWrite);
            CompleteIncomeRecoveryWrite(Time.unscaledTime);
        }

        private void CompleteIncomeRecoveryWrite(float now)
        {
            if (incomeRecoveryWrite == null || !recoveryFileWriter.IsCompleted(incomeRecoveryWrite)) return;
            var write = incomeRecoveryWrite;
            var wallet = writingIncomeWallet;
            incomeRecoveryWrite = null;
            writingIncomeWallet = null;
            incomePersistInFlight = false;
            if (write.Error != null)
            {
                failedIncomeJournalBytes = writingIncomePayload;
                failedIncomeJournalPath = write.Path;
                failedIncomeJournalBranch = writingIncomeBranch;
                incomePersistFailures++;
                incomePersistAttempts++;
                incomePersistAt = now + IncomePersistRetrySeconds
                    * (incomePersistAttempts > IncomePersistMaxAttempts ? 4f : 1f);
            }
            else
            {
                if (write.Path == failedIncomeJournalPath)
                {
                    failedIncomeJournalBytes = null;
                    failedIncomeJournalPath = null;
                    failedIncomeJournalBranch = Guid.Empty;
                }
                incomePersistAttempts = 0;
            }
            writingIncomePayload = null;
            if (!ReferenceEquals(wallet, LocalWallet()) || wallet.BranchId != writingIncomeBranch)
            {
                if (write.Error != null) LogBoth("Retired income journal write failed: " + write.Error.Message);
                return;
            }
            if (write.Error != null)
            {
                wallet.MarkPersistFailed();
                if (incomePersistAttempts == 1 || incomePersistAttempts % 10 == 0)
                    LogBoth("Income journal write failed (" + incomePersistAttempts + "): " + write.Error.Message
                        + " - the durable watermark stays at " + wallet.DurableAppliedCommit
                        + "/" + wallet.DurableAppliedEarned);
                // A commit applied in memory but not yet in the file is still a
                // real credit; it just must not be acknowledged as durable.
                incomePersistPending = true;
                return;
            }
            wallet.MarkPersistCompleted(writingIncomeCommit, writingIncomeCumulative);
            incomePersistPending = wallet.InMemoryAppliedCommit != writingIncomeCommit
                || wallet.InMemoryAppliedEarned != writingIncomeCumulative;
            if (incomePersistPending)
            {
                wallet.Persist = PersistState.Dirty;
                wallet.DeltaSincePersist = wallet.InMemoryAppliedEarned - writingIncomeCumulative;
                persistCommitSeq = wallet.InMemoryAppliedCommit;
                persistCumulative = wallet.InMemoryAppliedEarned;
            }
            incomePersistWrites++;
            if (IsClient) SendIncomeAck(writingIncomeCommit, AckDurable);
        }

        private RecoveryFileWriter.Write WriteIncomeJournal(WalletApplication wallet, ulong commitSeq, long cumulative)
        {
            byte[] payload = new byte[16 + 8 + 8 + 4 + 4];
            Array.Copy(wallet.BranchId.ToByteArray(), 0, payload, 0, 16);
            new StatsBytes { U64 = commitSeq }.Put64(payload, 16);
            new StatsBytes { U64 = unchecked((ulong)cumulative) }.Put64(payload, 24);
            new StatsBytes { U32 = wallet.WalletRevision }.Put32(payload, 32);
            new StatsBytes { U32 = (uint)participantId.GetHashCode() }.Put32(payload, 36);
            writingIncomePayload = payload;
            return recoveryFileWriter.Enqueue(IncomeJournalPath(), RecoveryKindIncome, payload);
        }

        // The durable layer is reconciled, never raised: if this process's own
        // income journal is *behind* the wallet that was just restored from a
        // checkpoint, the file - not the in-memory value - is what a durable ACK
        // may claim (plan 6.3: an ACK never leads the file).  A journal from
        // another branch or ahead of the wallet is ignored.
        private void ReconcileIncomeJournal(WalletApplication preparedWallet = null)
        {
            WaitForIncomeRecoveryWrite();
            WalletApplication wallet = preparedWallet ?? LocalWallet();
            byte[] payload;
            try
            {
                payload = ReadRecoveryFile(IncomeJournalPath(), RecoveryKindIncome);
            }
            catch (Exception e)
            {
                LogBoth("Income journal unreadable: " + e.Message);
                return;
            }
            if (payload == null || payload.Length < 36) return;
            Guid branch = EnvelopeCodec.ReadGuid(payload, 0);
            ulong commitSeq = BitConverter.ToUInt64(payload, 16);
            long cumulative = BitConverter.ToInt64(payload, 24);
            if (!branch.Equals(wallet.BranchId) || cumulative < 0L)
            {
                LogBoth("Income journal belongs to another branch (file=" + WireSessionKey.ShortId(branch)
                    + " wallet=" + WireSessionKey.ShortId(wallet.BranchId) + "); ignored.");
                return;
            }
            if (commitSeq >= wallet.DurableAppliedCommit && cumulative >= wallet.DurableAppliedEarned)
                return;
            incomeJournalLagging++;
            wallet.AdoptDurableWatermark(commitSeq, cumulative);
            LogBoth("Income journal lags the restored wallet: durable watermark lowered to "
                + commitSeq + "/" + cumulative + " so no ACK can lead the file.");
        }
    }
}
