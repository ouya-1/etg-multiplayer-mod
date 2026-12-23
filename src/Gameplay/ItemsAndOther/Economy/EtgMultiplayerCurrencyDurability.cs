using System;

namespace EtgMultiplayer
{
    internal static class IncomeJournalDurability
    {
        internal interface IPort
        {
            float Now { get; }
            float PersistSeconds { get; }
            float RetrySeconds { get; }
            int MaxAttempts { get; }
            bool Client { get; }
            Guid Participant { get; }
            WalletApplication LocalWallet();
            string JournalPath();
            RecoveryFileWriter.Write Enqueue(string path, byte[] payload);
            bool Done(RecoveryFileWriter.Write write);
            void Wait(RecoveryFileWriter.Write write);
            byte[] ReadJournal();
            void Log(string message);
            void Ack(ulong seq);
        }

        internal static uint CommitContentHash(Guid branch, ulong commitSeq, long cumulative, uint coinId,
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

                EtgMultiplayerPlugin.PutIncomeWord64(block, 0, commitSeq);
                EtgMultiplayerPlugin.PutIncomeWord64(block, 8, (ulong)cumulative);
                for (int i = 0; i < block.Length; i++) hash = (hash ^ block[i]) * 16777619u;

                EtgMultiplayerPlugin.PutIncomeWord32(block, 0, coinId);
                EtgMultiplayerPlugin.PutIncomeWord64(block, 4, sourceEventId);
                EtgMultiplayerPlugin.PutIncomeWord32(block, 12, ordinal);
                for (int i = 0; i < block.Length; i++) hash = (hash ^ block[i]) * 16777619u;
            }
            return hash == 0u ? 1u : hash;
        }

        internal static IncomeCommit SyntheticCommit(Guid branch, ulong commitSeq, long cumulative,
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

        internal static void RequestIncomePersist<TPort>(EtgMultiplayerCurrencyState currencyState, TPort io) where TPort : struct, IPort
        {
            WalletApplication wallet = io.LocalWallet();
            currencyState.coinIncomeProgress.CaptureWatermark(wallet.InMemoryAppliedCommit, wallet.InMemoryAppliedEarned);
            if (!currencyState.incomePersistPending && !currencyState.coinIncomeProgress.IncomePersistInFlight)
                currencyState.incomeBaselinePersistence.DeferFirstPersist(io.Now, io.PersistSeconds);
            currencyState.coinIncomeProgress.QueuePersist();
        }

        // Bounded, coalescing I/O: at most one write is outstanding and only the
        // newest watermark is written, because the watermark is cumulative and
        // therefore redoable (plan 6.3).  A failed write never advances the
        // durable watermark and never lets an ACK claim it.
        internal static void TickIncomePersist<TPort>(EtgMultiplayerCurrencyState currencyState, TPort io, float now) where TPort : struct, IPort
        {
            CompleteIncomeRecoveryWrite(currencyState, io, now);
            if (currencyState.incomeRecoveryWrite != null || now < currencyState.incomePersistAt
                || (!currencyState.incomePersistPending && (currencyState.failedIncomeJournalBytes == null
                    || currencyState.failedIncomeJournalBranch != io.LocalWallet().BranchId))) return;
            if (currencyState.incomePersistPending)
            {
                WalletApplication wallet = io.LocalWallet();
                currencyState.writingIncomeWallet = wallet;
                currencyState.writingIncomeBranch = wallet.BranchId;
                currencyState.writingIncomeCommit = currencyState.coinIncomeProgress.PersistCommitSeq;
                currencyState.writingIncomeCumulative = currencyState.coinIncomeProgress.PersistCumulative;
                currencyState.incomeRecoveryWrite = WriteIncomeJournal(currencyState, io, wallet, currencyState.writingIncomeCommit, currencyState.writingIncomeCumulative);
                wallet.MarkPersistStarted();
            }
            else
            {
                currencyState.writingIncomeWallet = null;
                currencyState.writingIncomeBranch = currencyState.failedIncomeJournalBranch;
                currencyState.writingIncomePayload = currencyState.failedIncomeJournalBytes;
                currencyState.incomeRecoveryWrite = io.Enqueue(currencyState.failedIncomeJournalPath, currencyState.writingIncomePayload);
            }
            currencyState.coinIncomeProgress.BeginPersist();
            currencyState.incomeBaselinePersistence.ScheduleAfterStart(now, io.PersistSeconds);
        }

        internal static void WaitForIncomeRecoveryWrite<TPort>(EtgMultiplayerCurrencyState currencyState, TPort io) where TPort : struct, IPort
        {
            if (currencyState.incomeRecoveryWrite == null) return;
            io.Wait(currencyState.incomeRecoveryWrite);
            CompleteIncomeRecoveryWrite(currencyState, io, io.Now);
        }

        internal static void CompleteIncomeRecoveryWrite<TPort>(EtgMultiplayerCurrencyState currencyState, TPort io, float now) where TPort : struct, IPort
        {
            if (currencyState.incomeRecoveryWrite == null || !io.Done(currencyState.incomeRecoveryWrite)) return;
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
                currencyState.incomeBaselinePersistence.ScheduleAfterFailure(now, io.RetrySeconds,
                    currencyState.incomePersistAttempts, io.MaxAttempts);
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
            if (!ReferenceEquals(wallet, io.LocalWallet()) || wallet.BranchId != currencyState.writingIncomeBranch)
            {
                if (write.Error != null) io.Log("Retired income journal write failed: " + write.Error.Message);
                return;
            }
            if (write.Error != null)
            {
                wallet.MarkPersistFailed();
                if (currencyState.incomePersistAttempts == 1 || currencyState.incomePersistAttempts % 10 == 0)
                    io.Log("Income journal write failed (" + currencyState.incomePersistAttempts + "): " + write.Error.Message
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
            if (io.Client) io.Ack(currencyState.writingIncomeCommit);
        }

        internal static RecoveryFileWriter.Write WriteIncomeJournal<TPort>(EtgMultiplayerCurrencyState currencyState, TPort io, WalletApplication wallet, ulong commitSeq, long cumulative) where TPort : struct, IPort
        {
            byte[] payload = new byte[16 + 8 + 8 + 4 + 4];
            Array.Copy(wallet.BranchId.ToByteArray(), 0, payload, 0, 16);
            EtgMultiplayerPlugin.PutIncomeWord64(payload, 16, commitSeq);
            EtgMultiplayerPlugin.PutIncomeWord64(payload, 24, unchecked((ulong)cumulative));
            EtgMultiplayerPlugin.PutIncomeWord32(payload, 32, wallet.WalletRevision);
            EtgMultiplayerPlugin.PutIncomeWord32(payload, 36, (uint)io.Participant.GetHashCode());
            currencyState.writingIncomePayload = payload;
            return io.Enqueue(io.JournalPath(), payload);
        }

        // The durable layer is reconciled, never raised: if this process's own
        // income journal is *behind* the wallet that was just restored from a
        // checkpoint, the file - not the in-memory value - is what a durable ACK
        // may claim (plan 6.3: an ACK never leads the file).  A journal from
        // another branch or ahead of the wallet is ignored.
        internal static void ReconcileIncomeJournal<TPort>(EtgMultiplayerCurrencyState currencyState, TPort io, WalletApplication preparedWallet) where TPort : struct, IPort
        {
            WaitForIncomeRecoveryWrite(currencyState, io);
            WalletApplication wallet = preparedWallet ?? io.LocalWallet();
            byte[] payload;
            try
            {
                payload = io.ReadJournal();
            }
            catch (Exception e)
            {
                io.Log("Income journal unreadable: " + e.Message);
                return;
            }
            if (payload == null || payload.Length < 36) return;
            Guid branch = EnvelopeCodec.ReadGuid(payload, 0);
            ulong commitSeq = BitConverter.ToUInt64(payload, 16);
            long cumulative = BitConverter.ToInt64(payload, 24);
            if (!branch.Equals(wallet.BranchId) || cumulative < 0L)
            {
                io.Log("Income journal belongs to another branch (file=" + WireSessionKey.ShortId(branch)
                    + " wallet=" + WireSessionKey.ShortId(wallet.BranchId) + "); ignored.");
                return;
            }
            if (commitSeq >= wallet.DurableAppliedCommit && cumulative >= wallet.DurableAppliedEarned)
                return;
            currencyState.incomeJournalLagging++;
            wallet.AdoptDurableWatermark(commitSeq, cumulative);
            io.Log("Income journal lags the restored wallet: durable watermark lowered to "
                + commitSeq + "/" + cumulative + " so no ACK can lead the file.");
        }
    }
}
