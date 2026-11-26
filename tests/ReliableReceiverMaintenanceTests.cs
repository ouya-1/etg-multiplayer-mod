using System;
using EtgMultiplayer;

public static class ReliableReceiverMaintenanceTests
{
    private static readonly Guid Origin = new Guid("22222222-2222-2222-2222-222222222222");

    private static TransactionKey Key(ulong seq)
    {
        return new TransactionKey(Guid.Empty, Origin, TransactionDomains.Death, seq);
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static void Finish(ReliableTransactionReceiver r, ulong seq)
    {
        r.Receive(seq, Key(seq), 1u, 0f);
        r.Commit(seq, (uint)seq);
    }

    public static void Run()
    {
        var r = new ReliableTransactionReceiver();
        r.SetBase(10);
        r.Receive(12, Key(12), 1u, 0f);
        r.Abort(12, 12);
        r.Receive(11, Key(11), 1u, 0f);
        r.MarkIndeterminate(11);
        Check(r.AbandonMissingHead(10, 10) && r.TerminalPrefix == 11
            && r.BusinessRecordCount == 2 && r.CompactedRecords == 0, "a gap must not compact a live or later record");
        r.Commit(11, 11);
        Check(r.TerminalPrefix == 13 && r.TrackedCount == 0 && r.BusinessRecordCount == 0
            && r.CompactedRecords == 2, "compact exactly the two covered business records, not the missing head");
        for (ulong seq = 13; seq < 13 + ReliableTransactionReceiver.RecentResults - 2; seq++) Finish(r, seq);
        Check(r.RecentResultCount == ReliableTransactionReceiver.RecentResults
            && r.StateOfSequence(12) == TxnState.Unknown && r.StateOfSequence(10) == TxnState.Aborted
            && r.StateOfSequence(11) == TxnState.Executed, "evict the oldest decision (12), not the lowest sequence (10)");
        Check(r.AbandonMissingHead(r.TerminalPrefix, 9u) && r.StateOfSequence(10) == TxnState.Unknown
            && r.ResultHashOf(11) == 11u, "a hole must use the same eviction order and retain the next decision");
        r.Clear();
        Check(r.TerminalPrefix == 1 && r.RecentResultCount == 0, "reset both sequence and decision history");

        Finish(r, 2);
        r.SetBase(3);
        Check(r.BusinessRecordCount == 1 && r.AbandonMissingHead(3, 3)
            && r.BusinessRecordCount == 0 && r.Receive(4, Key(2), 1u, 0f).Outcome == ReceiveOutcome.AcceptedInOrder,
            "a later advance must also compact terminal records skipped by SetBase");
        r.Clear();
        for (ulong seq = 1; seq <= 1024; seq++) Finish(r, seq);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong seq = 1025; seq <= 5120; seq++) Finish(r, seq);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(r.TerminalPrefix == 5121 && r.BusinessRecordCount == 0
            && r.RecentResultCount == ReliableTransactionReceiver.RecentResults, "all measured decisions must complete");
        Console.WriteLine("4096 warmed receive/commit pairs: " + bytes + " allocated bytes");
        Check(bytes == 0, "steady-state receive/commit allocated temporary storage");
    }
}
