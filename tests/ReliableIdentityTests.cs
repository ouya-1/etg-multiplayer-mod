using System;
using EtgMultiplayer;

public static class ReliableIdentityTests
{
    private static int checks;
    private static int failures;
    private static readonly Guid Branch = new Guid("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Origin = new Guid("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Other = new Guid("33333333-3333-3333-3333-333333333333");

    private static TransactionKey Key(ulong id)
    {
        return new TransactionKey(Branch, Origin, TransactionDomains.Blank, id);
    }

    internal static void Check(string name, bool pass)
    {
        checks++;
        if (!pass) failures++;
        Console.WriteLine((pass ? "PASS " : "FAIL ") + name);
    }

    private static void State(ReliableTransactionReceiver receiver, ulong seq, byte state)
    {
        if (state == TxnState.Executing) receiver.MarkExecuting(seq);
        if (state == TxnState.Indeterminate) receiver.MarkIndeterminate(seq);
        if (state == TxnState.Executed) receiver.Commit(seq, 0x991u);
        if (state == TxnState.Aborted) receiver.Abort(seq, 0x991u);
    }

    private static TransactionKey Changed(TransactionKey key, int field)
    {
        if (field == 0) key.BranchId = Other;
        if (field == 1) key.OriginIncarnation = Other;
        if (field == 2) key.Domain = TransactionDomains.Death;
        if (field == 3) key.TxnId++;
        return key;
    }

    private static void LiveSlots()
    {
        byte[] states = { TxnState.Accepted, TxnState.Executing, TxnState.Indeterminate,
            TxnState.Executed, TxnState.Aborted };
        foreach (byte state in states)
        {
            string name = "slot-" + TxnState.Name(state);
            ReliableTransactionReceiver receiver = new ReliableTransactionReceiver();
            receiver.Receive(2UL, Key(10UL), 0x11u, 2f);
            State(receiver, 2UL, state);
            for (int field = 0; field < 5; field++)
            {
                TransactionReceiveResult result = receiver.Receive(2UL, Changed(Key(10UL), field),
                    field == 4 ? 0x12u : 0x11u, 99f);
                Check(name + "-conflict-" + field, result.Outcome == ReceiveOutcome.ProtocolError);
            }
            TransactionReceiveResult duplicate = receiver.Receive(2UL, Key(10UL), 0x11u, 100f);
            Check(name + "-exact-retry", duplicate.Outcome == ReceiveOutcome.Duplicate
                && duplicate.State == state && duplicate.Seq == 2UL);
            byte business;
            Check(name + "-unchanged", receiver.TerminalPrefix == 1UL && receiver.TrackedCount == 1
                && receiver.BusinessRecordCount == 1 && receiver.AcceptedCount == 1
                && receiver.ProtocolErrorCount == 5 && receiver.DuplicateCount == 1
                && receiver.TryGetBusinessState(Key(10UL), out business) && business == state);

            // A known key at another slot must not hide this occupied sequence.
            receiver.Receive(3UL, Key(20UL), 0x11u, 3f);
            TransactionReceiveResult crossed = receiver.Receive(2UL, Key(20UL), 0x11u, 101f);
            Check(name + "-crossed-known-key", crossed.Outcome == ReceiveOutcome.ProtocolError
                && crossed.Seq == 2UL && receiver.TrackedCount == 2);
            TransactionReceiveResult alternate = receiver.Receive(4UL, Key(20UL), 0x11u, 102f);
            Check(name + "-unoccupied-alternate-delivery", alternate.Outcome == ReceiveOutcome.Duplicate
                && alternate.Seq == 3UL && receiver.StateOfSequence(4UL) == TxnState.Unknown);
        }
    }

    private static void TerminalCache()
    {
        foreach (byte state in new byte[] { TxnState.Executed, TxnState.Aborted })
        {
            string name = "cached-" + TxnState.Name(state);
            ReliableTransactionReceiver receiver = new ReliableTransactionReceiver();
            receiver.Receive(1UL, Key(1UL), 0x11u, 1f);
            State(receiver, 1UL, state);
            for (int field = 0; field < 5; field++)
            {
                TransactionReceiveResult result = receiver.Receive(1UL, Changed(Key(1UL), field),
                    field == 4 ? 0x12u : 0x11u, 99f);
                Check(name + "-conflict-" + field, result.Outcome == ReceiveOutcome.ProtocolError);
            }
            TransactionReceiveResult duplicate = receiver.Receive(1UL, Key(1UL), 0x11u, 100f);
            Check(name + "-exact-retry", duplicate.Outcome == ReceiveOutcome.Duplicate
                && duplicate.State == state && receiver.ResultHashOf(1UL) == 0x991u);
            Check(name + "-unchanged", receiver.TerminalPrefix == 2UL && receiver.TrackedCount == 0
                && receiver.BusinessRecordCount == 0 && receiver.RecentResultCount == 1
                && receiver.AcceptedCount == 1 && receiver.ProtocolErrorCount == 5
                && receiver.DuplicateCount == 1 && receiver.StateOfSequence(1UL) == state);
        }
    }

    private static void Boundaries()
    {
        ReliableTransactionReceiver receiver = new ReliableTransactionReceiver();
        Check("missing-head-abandoned", receiver.AbandonMissingHead(1UL, 0x22u));
        TransactionReceiveResult hole = receiver.Receive(1UL, Key(1UL), 0x11u, 2f);
        Check("missing-head-has-no-request-identity", hole.Outcome == ReceiveOutcome.CoveredNeedsBaseline
            && hole.State == TxnState.Unknown && receiver.DuplicateCount == 0
            && receiver.StaleCoveredCount == 1);
        Check("missing-head-retains-decision", receiver.StateOfSequence(1UL) == TxnState.Aborted
            && receiver.ResultHashOf(1UL) == 0x22u && receiver.TerminalPrefix == 2UL);

        receiver.Clear();
        for (ulong seq = 1UL; seq <= 257UL; seq++)
        {
            receiver.Receive(seq, Key(seq), 0x11u, (float)seq);
            receiver.Commit(seq, (uint)seq);
        }
        Check("terminal-cache-bounded", receiver.RecentResultCount == 256
            && receiver.TrackedCount == 0 && receiver.BusinessRecordCount == 0
            && receiver.TerminalPrefix == 258UL);
        Check("evicted-result-needs-baseline", receiver.Receive(1UL, Key(1UL), 0x11u, 300f).Outcome
            == ReceiveOutcome.CoveredNeedsBaseline && receiver.ResultHashOf(1UL) == 0u);
        Check("retained-oldest-conflict", receiver.Receive(2UL, Key(2UL), 0x12u, 300f).Outcome
            == ReceiveOutcome.ProtocolError);
        Check("retained-newest-conflict", receiver.Receive(257UL, Key(258UL), 0x11u, 300f).Outcome
            == ReceiveOutcome.ProtocolError);
        Check("retained-oldest-retry", receiver.Receive(2UL, Key(2UL), 0x11u, 300f).Outcome
            == ReceiveOutcome.Duplicate);
        receiver.Clear();
        Check("clear-releases-identity", receiver.RecentResultCount == 0
            && receiver.StateOfSequence(2UL) == TxnState.Unknown
            && receiver.StateOfSequence(257UL) == TxnState.Unknown
            && receiver.Receive(1UL, Key(2UL), 0x12u, 301f).Outcome == ReceiveOutcome.AcceptedInOrder);

        receiver = new ReliableTransactionReceiver();
        Check("gap-refusal-not-admitted", receiver.Receive(257UL, Key(1UL), 0x11u, 1f).Outcome
            == ReceiveOutcome.NeedBaseline && receiver.BusinessRecordCount == 0);
        Check("gap-refusal-retry", receiver.Receive(1UL, Key(1UL), 0x11u, 2f).Outcome
            == ReceiveOutcome.AcceptedInOrder);
        Check("zero-payload-rejected", receiver.Receive(1UL, Key(1UL), 0u, 3f).Outcome
            == ReceiveOutcome.RejectInvalid);
        Check("invalid-key-rejected", receiver.Receive(1UL, new TransactionKey(), 0x11u, 3f).Outcome
            == ReceiveOutcome.RejectInvalid);

        ReliableStreamRegistry registry = new ReliableStreamRegistry();
        ReliableStreamRegistry.NamespaceKey floor1 =
            new ReliableStreamRegistry.NamespaceKey(Branch, Origin, 1, TransactionDomains.Blank);
        ReliableStreamRegistry.NamespaceKey floor2 =
            new ReliableStreamRegistry.NamespaceKey(Branch, Origin, 2, TransactionDomains.Blank);
        registry.ReceiverFor(floor1).Receive(1UL, Key(1UL), 0x11u, 1f);
        registry.ReceiverFor(floor1).Commit(1UL, 0x11u);
        Check("floor-namespace-independent", registry.ReceiverFor(floor2).Receive(1UL, Key(2UL), 0x12u, 2f)
            .Outcome == ReceiveOutcome.AcceptedInOrder);
        registry.DropAll();
        Check("reconnect-namespace-independent", registry.ReceiverFor(floor1).Receive(1UL, Key(2UL), 0x12u, 3f)
            .Outcome == ReceiveOutcome.AcceptedInOrder);
#if RELIABLE_PROTOCOL_255
        Check("protocol-expected", WireProtocol.Revision == 255);
#elif RELIABLE_PROTOCOL_131
        Check("protocol-expected", WireProtocol.Revision == 131);
#elif RELIABLE_PROTOCOL_130
        Check("protocol-expected", WireProtocol.Revision == 130);
#elif RELIABLE_PROTOCOL_129
        Check("protocol-expected", WireProtocol.Revision == 129);
#elif RELIABLE_PROTOCOL_128
        Check("protocol-expected", WireProtocol.Revision == 128);
#else
        Check("protocol-expected", WireProtocol.Revision == 125);
#endif
    }

    public static int Main(string[] args)
    {
        LiveSlots();
        TerminalCache();
        Boundaries();
        EtgMultiplayerPlugin.RunIdentityCallerCases();
        EtgMultiplayerPlugin.RunBlankPayloadCases();
#if RELIABLE_LIFECYCLE
        ReliableLifecycleTests.Run();
        EtgMultiplayerPlugin.RunBlankLifecycleCases();
#endif
        Check("existing-r2-contracts", R2ContractTests.Run(args[0]) == 0);
        Console.WriteLine("CHECKS=" + checks + " FAILURES=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
