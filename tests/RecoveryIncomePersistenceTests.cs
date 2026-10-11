using System;
using System.Diagnostics;
using System.IO;

namespace EtgMultiplayer
{
    // The journal payload/queue/installer are product methods. Only file I/O,
    // timing instrumentation, native containers and network delivery are boundaries.
    public partial class EtgMultiplayerPlugin
    {
        private bool incomePersistPending, incomePersistInFlight;
        private int incomePersistAttempts;
        private float incomePersistAt;
        private ulong persistCommitSeq;
        private long persistCumulative, incomePersistWrites, incomePersistFailures;
        private readonly Stopwatch profileClock = Stopwatch.StartNew();
        private static double ProfileSeconds(long ticks) { return (double)ticks / Stopwatch.Frequency; }
        private static void PerfDeferredWork(double ms, string label) { }
        private bool failJournal;
        private byte[] writtenJournal;
        private int journalCalls;
        private string IncomeJournalPath() { return "fixture-income-journal"; }
        private void WriteRecoveryFile(string path, byte kind, byte[] payload)
        {
            journalCalls++;
            if (failJournal) throw new IOException("injected income journal write failure");
            writtenJournal = (byte[])payload.Clone();
        }

        public static int IncomePersistenceCases()
        {
            for (int variant = 0; variant < 4; variant++)
            {
                string name = new[] { "zero", "fresh", "restored", "same-branch" }[variant];
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                p.hosting = false;
                GameManager.Instance = new GameManager();
                GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency = 83;
                Guid authority = Guid.NewGuid();
                p.wallet.Reset(p.participantId, variant == 3 ? authority : Guid.NewGuid());
                if (variant == 2) p.wallet.AdoptBaseline(12, 91, Guid.NewGuid());
                if (variant == 3) p.wallet.AdoptBaseline(3, 20, Guid.NewGuid());
                p.incomeWalletRestored = variant == 2;
                ulong commit = variant == 0 ? 0UL : 7UL;
                long earned = variant == 0 ? 0L : 50L;
                ulong durable = variant == 3 ? 3UL : 0UL;
                long durableEarned = variant == 3 ? 20L : 0L;
                int balance = variant == 1 ? 133 : variant == 3 ? 113 : 83;
                p.InstallIncomeBaseline(commit, earned, 0, new byte[0], 0, 0, 0, 0, authority);
                Check(p.incomePersistPending && p.wallet.Persist != PersistState.Clean
                    && p.wallet.DurableAppliedCommit == durable && p.wallet.DurableAppliedEarned == durableEarned
                    && p.lastAckState == AckInMemory && p.journalCalls == 0,
                    name + "-baseline-ack-never-leads-journal");
                Check(p.wallet.InMemoryAppliedCommit == commit && p.wallet.InMemoryAppliedEarned == earned
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == balance
                    && p.incomeBaselineInstalled && p.liveCoinsInstalled,
                    name + "-pending-durability-retains-installed-wallet");
                p.InstallIncomeBaseline(commit, earned, 0, new byte[0], 0, 0, 0, 0, authority);
                Check(p.incomePersistPending && p.lastAckState == AckInMemory && p.journalCalls == 0
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == balance,
                    name + "-duplicate-before-write-never-recredits-or-promotes");
                p.failJournal = true;
                int acks = p.acknowledgements;
                p.TickIncomePersist(0f);
                Check(p.journalCalls == 1 && p.writtenJournal == null && p.incomePersistFailures == 1
                    && p.incomePersistPending && !p.incomePersistInFlight && p.wallet.Persist == PersistState.Failed
                    && p.wallet.DurableAppliedCommit == durable && p.wallet.DurableAppliedEarned == durableEarned
                    && p.acknowledgements == acks && p.lastAckState == AckInMemory,
                    name + "-failed-write-does-not-ack-durable");
                p.TickIncomePersist(IncomePersistRetrySeconds / 2f);
                Check(p.journalCalls == 1 && p.acknowledgements == acks,
                    name + "-failure-backoff-is-retained");
                p.failJournal = false;
                p.TickIncomePersist(IncomePersistRetrySeconds + 1f);
                Check(p.journalCalls == 2 && p.incomePersistWrites == 1
                    && p.wallet.Persist == PersistState.Clean && !p.incomePersistPending
                    && p.wallet.DurableAppliedCommit == commit && p.wallet.DurableAppliedEarned == earned
                    && p.lastAckState == AckDurable && p.acknowledgements == acks + 1,
                    name + "-successful-write-alone-advances-durability");
                byte[] bytes = p.writtenJournal;
                Check(bytes != null && bytes.Length == 40 && new Guid(SubArray(bytes, 0, 16)) == authority
                    && BitConverter.ToUInt64(bytes, 16) == commit && BitConverter.ToInt64(bytes, 24) == earned
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == balance,
                    name + "-journal-matches-authoritative-wallet-without-recredit");
                p.InstallIncomeBaseline(commit, earned, 0, new byte[0], 0, 0, 0, 0, authority);
                p.TickIncomePersist(100f);
                Check(p.wallet.DurableAppliedCommit == commit && p.lastAckState == AckDurable
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == balance,
                    name + "-duplicate-after-write-remains-idempotent");
            }
            for (int variant = 0; variant < 2; variant++)
            {
                GameManager.Instance = new GameManager();
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                p.hosting = false;
                Guid first = Guid.NewGuid(), next = variant == 0 ? first : Guid.NewGuid();
                p.InstallIncomeBaseline(7, 50, 0, new byte[0], 0, 0, 0, 0, first);
                p.failJournal = true;
                p.TickIncomePersist(0f);
                p.incomeWalletRestored = variant == 1;
                p.InstallIncomeBaseline(8, 70, 0, new byte[0], 0, 0, 0, 0, next);
                string name = variant == 0 ? "coalesced-newer" : "rebound-after-failure";
                Check(p.persistCommitSeq == 8 && p.persistCumulative == 70 && p.incomePersistPending
                    && p.wallet.DurableAppliedCommit == 0 && p.lastAckState == AckInMemory,
                    name + "-replaces-queued-watermark-without-durable-claim");
                p.TickIncomePersist(IncomePersistRetrySeconds / 2f);
                Check(p.journalCalls == 1 && p.incomePersistWrites == 0, name + "-preserves-backoff");
                p.failJournal = false;
                p.TickIncomePersist(IncomePersistRetrySeconds + 1f);
                Check(p.writtenJournal != null && new Guid(SubArray(p.writtenJournal, 0, 16)) == next
                    && BitConverter.ToUInt64(p.writtenJournal, 16) == 8
                    && BitConverter.ToInt64(p.writtenJournal, 24) == 70 && p.incomePersistWrites == 1
                    && p.lastAckState == AckDurable && p.wallet.DurableAppliedCommit == 8
                    && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == (variant == 0 ? 70 : 50),
                    name + "-persists-only-current-branch-newest-watermark");
            }
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }

        private static byte[] SubArray(byte[] data, int offset, int count)
        {
            byte[] result = new byte[count];
            Array.Copy(data, offset, result, 0, count);
            return result;
        }
    }

    public static class RecoveryIncomePersistenceTests
    {
        public static int Main() { return EtgMultiplayerPlugin.IncomePersistenceCases(); }
    }
}
