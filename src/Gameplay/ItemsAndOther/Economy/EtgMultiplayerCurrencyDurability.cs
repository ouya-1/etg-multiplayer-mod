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
            return currencyState.incomeBranchAuthority != Guid.Empty ? currencyState.incomeBranchAuthority : CurrentBranchId();
        }

        private WalletApplication WalletFor(Guid participant)
        {
            WalletApplication wallet;
            if (currencyState.incomeWallets.TryGetValue(participant, out wallet)) return wallet;
            wallet = new WalletApplication();
            wallet.Reset(participant, CurrentBranchId());
            currencyState.incomeWallets[participant] = wallet;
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
            if (!sessionStarted || (!installingBaseline && !currencyState.incomeBaselineInstalled)) return false;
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
            currencyState.coinIncomeProgress.CaptureWatermark(wallet.InMemoryAppliedCommit, wallet.InMemoryAppliedEarned);
            if (!currencyState.incomePersistPending && !currencyState.coinIncomeProgress.IncomePersistInFlight)
                currencyState.incomeBaselinePersistence.DeferFirstPersist(Time.unscaledTime, RecoveryPersistSeconds);
            currencyState.coinIncomeProgress.QueuePersist();
        }

        // Bounded, coalescing I/O: at most one write is outstanding and only the
        // newest watermark is written, because the watermark is cumulative and
        // therefore redoable (plan 6.3).  A failed write never advances the
        // durable watermark and never lets an ACK claim it.
        private void TickIncomePersist(float now)
        {
            CompleteIncomeRecoveryWrite(now);
            if (currencyState.incomeRecoveryWrite != null || now < currencyState.incomePersistAt
                || (!currencyState.incomePersistPending && (currencyState.failedIncomeJournalBytes == null
                    || currencyState.failedIncomeJournalBranch != LocalWallet().BranchId))) return;
            if (currencyState.incomePersistPending)
            {
                WalletApplication wallet = LocalWallet();
                currencyState.writingIncomeWallet = wallet;
                currencyState.writingIncomeBranch = wallet.BranchId;
                currencyState.writingIncomeCommit = currencyState.coinIncomeProgress.PersistCommitSeq;
                currencyState.writingIncomeCumulative = currencyState.coinIncomeProgress.PersistCumulative;
                currencyState.incomeRecoveryWrite = WriteIncomeJournal(wallet, currencyState.writingIncomeCommit, currencyState.writingIncomeCumulative);
                wallet.MarkPersistStarted();
            }
            else
            {
                currencyState.writingIncomeWallet = null;
                currencyState.writingIncomeBranch = currencyState.failedIncomeJournalBranch;
                currencyState.writingIncomePayload = currencyState.failedIncomeJournalBytes;
                currencyState.incomeRecoveryWrite = recoveryFileWriter.Enqueue(currencyState.failedIncomeJournalPath, RecoveryKindIncome, currencyState.writingIncomePayload);
            }
            currencyState.coinIncomeProgress.BeginPersist();
            currencyState.incomeBaselinePersistence.ScheduleAfterStart(now, RecoveryPersistSeconds);
        }

        private void WaitForIncomeRecoveryWrite()
        {
            if (currencyState.incomeRecoveryWrite == null) return;
            recoveryFileWriter.Wait(currencyState.incomeRecoveryWrite);
            CompleteIncomeRecoveryWrite(Time.unscaledTime);
        }

        private void CompleteIncomeRecoveryWrite(float now)
        {
            if (currencyState.incomeRecoveryWrite == null || !recoveryFileWriter.IsCompleted(currencyState.incomeRecoveryWrite)) return;
            var write = currencyState.incomeRecoveryWrite;
            var wallet = currencyState.writingIncomeWallet;
            currencyState.incomeRecoveryWrite = null;
            currencyState.writingIncomeWallet = null;
            currencyState.coinIncomeProgress.EndPersist();
            if (write.Error != null)
            {
                currencyState.failedIncomeJournalBytes = currencyState.writingIncomePayload;
                currencyState.failedIncomeJournalPath = write.Path;
                currencyState.failedIncomeJournalBranch = currencyState.writingIncomeBranch;
                currencyState.incomePersistFailures++;
                currencyState.coinIncomeProgress.RecordPersistFailure();
                currencyState.incomeBaselinePersistence.ScheduleAfterFailure(now, IncomePersistRetrySeconds,
                    currencyState.incomePersistAttempts, IncomePersistMaxAttempts);
            }
            else
            {
                if (write.Path == currencyState.failedIncomeJournalPath)
                {
                    currencyState.failedIncomeJournalBytes = null;
                    currencyState.failedIncomeJournalPath = null;
                    currencyState.failedIncomeJournalBranch = Guid.Empty;
                }
                currencyState.coinIncomeProgress.RecordPersistSuccess();
            }
            currencyState.writingIncomePayload = null;
            if (!ReferenceEquals(wallet, LocalWallet()) || wallet.BranchId != currencyState.writingIncomeBranch)
            {
                if (write.Error != null) LogBoth("Retired income journal write failed: " + write.Error.Message);
                return;
            }
            if (write.Error != null)
            {
                wallet.MarkPersistFailed();
                if (currencyState.incomePersistAttempts == 1 || currencyState.incomePersistAttempts % 10 == 0)
                    LogBoth("Income journal write failed (" + currencyState.incomePersistAttempts + "): " + write.Error.Message
                        + " - the durable watermark stays at " + wallet.DurableAppliedCommit
                        + "/" + wallet.DurableAppliedEarned);
                // A commit applied in memory but not yet in the file is still a
                // real credit; it just must not be acknowledged as durable.
                currencyState.coinIncomeProgress.QueuePersist();
                return;
            }
            wallet.MarkPersistCompleted(currencyState.writingIncomeCommit, currencyState.writingIncomeCumulative);
            currencyState.coinIncomeProgress.ReconcilePersist(wallet.InMemoryAppliedCommit, currencyState.writingIncomeCommit,
                wallet.InMemoryAppliedEarned, currencyState.writingIncomeCumulative);
            if (currencyState.incomePersistPending)
            {
                wallet.Persist = PersistState.Dirty;
                wallet.DeltaSincePersist = wallet.InMemoryAppliedEarned - currencyState.writingIncomeCumulative;
                currencyState.coinIncomeProgress.CaptureWatermark(wallet.InMemoryAppliedCommit, wallet.InMemoryAppliedEarned);
            }
            currencyState.incomePersistWrites++;
            if (IsClient) SendIncomeAck(currencyState.writingIncomeCommit, AckDurable);
        }

        private RecoveryFileWriter.Write WriteIncomeJournal(WalletApplication wallet, ulong commitSeq, long cumulative)
        {
            byte[] payload = new byte[16 + 8 + 8 + 4 + 4];
            Array.Copy(wallet.BranchId.ToByteArray(), 0, payload, 0, 16);
            new StatsBytes { U64 = commitSeq }.Put64(payload, 16);
            new StatsBytes { U64 = unchecked((ulong)cumulative) }.Put64(payload, 24);
            new StatsBytes { U32 = wallet.WalletRevision }.Put32(payload, 32);
            new StatsBytes { U32 = (uint)participantId.GetHashCode() }.Put32(payload, 36);
            currencyState.writingIncomePayload = payload;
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
            currencyState.incomeJournalLagging++;
            wallet.AdoptDurableWatermark(commitSeq, cumulative);
            LogBoth("Income journal lags the restored wallet: durable watermark lowered to "
                + commitSeq + "/" + cumulative + " so no ACK can lead the file.");
        }
    }
}
