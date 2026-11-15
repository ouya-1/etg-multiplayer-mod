using System;
using EtgMultiplayer;

public static class ReliableLifecycleTests
{
    private static TransactionKey Key(ulong id)
    {
        return new TransactionKey(new Guid("11111111-1111-1111-1111-111111111111"),
            new Guid("22222222-2222-2222-2222-222222222222"), TransactionDomains.Blank, id);
    }

    public static void Run()
    {
        foreach (ulong start in new ulong[] { 1UL, ulong.MaxValue - 256UL, ulong.MaxValue - 10UL })
        {
            ReliableTransactionReceiver r = new ReliableTransactionReceiver();
            r.SetBase(start);
            ReliableIdentityTests.Check("window-head-" + start,
                r.Receive(start, Key(1), 11, 1).Outcome == ReceiveOutcome.AcceptedInOrder);
            ReliableIdentityTests.Check("window-neighbor-" + start,
                r.Receive(start + 1, Key(2), 12, 1).Outcome == ReceiveOutcome.AcceptedOutOfOrder);
            r.Commit(start, 21);
            r.Commit(start + 1, 22);
            ReliableIdentityTests.Check("window-drain-" + start,
                r.TerminalPrefix == start + 2 && r.ExecutedCount == 2 && r.TrackedCount == 0);
        }
        ReliableTransactionReceiver edge = new ReliableTransactionReceiver();
        edge.SetBase(ulong.MaxValue - 256);
        ReliableIdentityTests.Check("window-last-offset-admitted",
            edge.Receive(ulong.MaxValue - 1, Key(3), 13, 1).Outcome == ReceiveOutcome.AcceptedOutOfOrder);
        ReliableIdentityTests.Check("window-excluded-offset",
            edge.Receive(ulong.MaxValue, Key(4), 14, 1).Outcome == ReceiveOutcome.NeedBaseline);
        edge.SetBase(ulong.MaxValue - 1);
        ReliableIdentityTests.Check("window-edge-head",
            edge.Receive(ulong.MaxValue - 1, Key(3), 13, 1).Outcome == ReceiveOutcome.Duplicate);
        edge.Commit(ulong.MaxValue - 1, 23);
        ReliableIdentityTests.Check("window-no-zero-prefix",
            edge.TerminalPrefix == ulong.MaxValue
            && edge.Receive(ulong.MaxValue, Key(4), 14, 2).Outcome == ReceiveOutcome.NeedBaseline
            && !edge.AbandonMissingHead(ulong.MaxValue, 24)
            && edge.TerminalPrefix == ulong.MaxValue);
        edge.Clear();
        ReliableIdentityTests.Check("window-new-namespace-after-exhaustion",
            edge.Receive(1, Key(4), 14, 2).Outcome == ReceiveOutcome.AcceptedInOrder);

        foreach (bool abort in new bool[] { false, true })
        {
            foreach (int rewrite in new int[] { 0, 1, 2, 3 })
            {
                string name = "terminal-" + abort + "-rewrite-" + rewrite;
                ReliableTransactionReceiver r = new ReliableTransactionReceiver();
                r.Receive(2, Key(2), 12, 1);
                if (abort) r.Abort(2, 22); else r.Commit(2, 22);
                for (int i = 0; i < 300; i++)
                {
                    if (rewrite == 0) r.Commit(2, 99);
                    if (rewrite == 1) r.Abort(2, 99);
                    if (rewrite == 2) r.MarkExecuting(2);
                    if (rewrite == 3) r.MarkIndeterminate(2);
                }
                byte expected = abort ? TxnState.Aborted : TxnState.Executed;
                byte business;
                ReliableIdentityTests.Check(name + "-immutable",
                    r.StateOfSequence(2) == expected && r.ResultHashOf(2) == 22
                    && r.TryGetBusinessState(Key(2), out business) && business == expected
                    && r.Receive(2, Key(2), 12, 2).State == expected);
                ReliableIdentityTests.Check(name + "-counts",
                    r.RecentResultCount == 1 && r.ExecutedCount == (abort ? 0 : 1)
                    && r.AbortedCount == (abort ? 1 : 0) && r.IndeterminateCount == 0);
                r.Receive(1, Key(1), 11, 3);
                r.Commit(1, 21);
                ReliableIdentityTests.Check(name + "-gap-drain",
                    r.TerminalPrefix == 3 && r.TrackedCount == 0 && r.BusinessRecordCount == 0
                    && r.Receive(2, Key(2), 12, 4).State == expected
                    && r.ResultHashOf(2) == 22 && r.RecentResultCount == 2);
            }
        }
        ReliableTransactionReceiver recovery = new ReliableTransactionReceiver();
        recovery.Receive(1, Key(1), 11, 1);
        recovery.MarkExecuting(1);
        recovery.MarkIndeterminate(1);
        recovery.MarkIndeterminate(1);
        recovery.MarkExecuting(1);
        ReliableIdentityTests.Check("indeterminate-never-reexecutes",
            recovery.StateOfSequence(1) == TxnState.Indeterminate && recovery.IndeterminateCount == 1);
        recovery.Commit(1, 21);
        ReliableIdentityTests.Check("indeterminate-explicit-recovery-commit",
            recovery.TerminalPrefix == 2 && recovery.ExecutedCount == 1 && !recovery.HasIndeterminate);
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void FillBlankQueue(EtgMultiplayerPlugin plugin)
        {
            for (int i = 0; i < PendingBlankCapacity; i++)
                plugin.pendingBlankReplays.Add(new PendingBlankReplay());
        }

        public static void RunBlankLifecycleCases()
        {
            PeerHandle handle = new PeerHandle { value = 1 };
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            Peer peer = new Peer();
            host.peers.Add(handle, peer);
            ReliableTransactionReceiver ledger = host.BlankReceiverFor(peer);
            byte[] packet = BlankPacket(1, 10, false);
            FillBlankQueue(host);
            host.HandleBlankUsed(packet, handle);
            ReliableIdentityTests.Check("queue-host-full-refusal",
                host.acks[0].state == BlankAckRejected && host.acks[0].reason == BlankReasonBusy
                && ledger.TrackedCount == 0 && ledger.BusinessRecordCount == 0
                && ledger.AcceptedCount == 0 && ledger.RecentResultCount == 0);
            host.pendingBlankReplays.Clear();
            host.HandleBlankUsed(packet, handle);
            ReliableIdentityTests.Check("queue-host-full-retry",
                host.pendingBlankReplays.Count == 1 && host.acks[1].state == BlankAckAccepted
                && host.blankRequestsAccepted == 1);
            host.pendingBlankReplays.Clear();
            FillBlankQueue(host);
            host.HandleBlankUsed(packet, handle);
            ReliableIdentityTests.Check("queue-host-full-existing-retry",
                host.acks[2].state == BlankAckAccepted && host.blankRequestsDuplicate == 1
                && ledger.StateOfSequence(1) == TxnState.Accepted);
            host.HandleBlankUsed(BlankPacket(1, 11, false), handle);
            ReliableIdentityTests.Check("queue-host-full-existing-conflict",
                host.acks[3].reason == BlankReasonStale);
            ledger.Commit(1, 22);
            host.HandleBlankUsed(packet, handle);
            ReliableIdentityTests.Check("queue-host-full-terminal-retry",
                host.acks[4].state == BlankAckExecuted && ledger.ResultHashOf(1) == 22
                && ledger.StateOfSequence(1) == TxnState.Executed);

            host = new EtgMultiplayerPlugin(); peer = new Peer(); host.peers.Add(handle, peer);
            ledger = host.BlankReceiverFor(peer);
            for (uint i = 1; i <= BlankRequestsPerConnection; i++)
                host.HandleBlankUsed(BlankPacket(i, 10, false), handle);
            host.HandleBlankUsed(BlankPacket(9, 10, false), handle);
            ReliableIdentityTests.Check("queue-host-peer-limit-refusal",
                ledger.TrackedCount == BlankRequestsPerConnection
                && ledger.StateOfSequence(9) == TxnState.Unknown
                && host.acks[8].reason == BlankReasonBusy && host.pendingBlankReplays.Count == 8);
            ledger.Commit(1, 22);
            host.pendingBlankReplays.RemoveAt(0);
            host.HandleBlankUsed(BlankPacket(9, 10, false), handle);
            ReliableIdentityTests.Check("queue-host-peer-limit-retry",
                ledger.TrackedCount == 8 && host.pendingBlankReplays.Count == 8
                && host.pendingBlankReplays[7].txn == 9 && host.blankRequestsAccepted == 9);

            foreach (uint sequence in new uint[] { 7, 1000 })
            {
                EtgMultiplayerPlugin relay = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
                packet = BlankPacket(sequence, 10, true); packet[5] = 2;
                FillBlankQueue(relay);
                relay.HandleBlankRelay(packet);
                ledger = relay.BlankRelayReceiver(0);
                ReliableIdentityTests.Check("queue-relay-full-refusal-" + sequence,
                    ledger.IsFresh && ledger.TerminalPrefix == 1 && ledger.TrackedCount == 0
                    && ledger.RecentResultCount == 0 && relay.blanksBroadcastReceived == 0);
                relay.pendingBlankReplays.Clear();
                relay.HandleBlankRelay(packet);
                ReliableIdentityTests.Check("queue-relay-full-retry-" + sequence,
                    relay.pendingBlankReplays.Count == 1 && relay.blanksBroadcastReceived == 1
                    && ledger.StateOfSequence(sequence) == TxnState.Accepted);
                relay.pendingBlankReplays.Clear(); FillBlankQueue(relay);
                relay.HandleBlankRelay(packet);
                ReliableIdentityTests.Check("queue-relay-full-existing-retry-" + sequence,
                    relay.blankRequestsDuplicate == 1 && ledger.StateOfSequence(sequence) == TxnState.Accepted);
            }
            EtgMultiplayerPlugin own = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            FillBlankQueue(own);
            own.HandleBlankRelay(BlankPacket(1000, 10, true));
            ReliableIdentityTests.Check("queue-relay-full-own-echo-exception",
                own.blankRelayOwnEchoes == 1 && own.BlankRelayReceiver(0).TerminalPrefix == 1001
                && own.pendingBlankReplays.Count == PendingBlankCapacity);

            foreach (bool relayMode in new bool[] { false, true })
            {
                float[] durations = { float.NaN, float.PositiveInfinity, float.NegativeInfinity,
                    -1f, 10.1f, 0f, 10f, 1f };
                for (int i = 0; i < durations.Length; i++)
                {
                    EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = relayMode, hosting = !relayMode };
                    peer = new Peer(); plugin.peers.Add(handle, peer);
                    packet = BlankPacket(1, 10, relayMode); packet[5] = 2;
                    Array.Copy(BitConverter.GetBytes(durations[i]), 0, packet, 20, 4);
                    if (relayMode) plugin.HandleBlankRelay(packet); else plugin.HandleBlankUsed(packet, handle);
                    bool valid = i >= 5;
                    ledger = relayMode ? plugin.BlankRelayReceiver(0) : plugin.BlankReceiverFor(peer);
                    ReliableIdentityTests.Check("duration-" + relayMode + "-" + i,
                        plugin.pendingBlankReplays.Count == (valid ? 1 : 0)
                        && ledger.TrackedCount == (valid ? 1 : 0)
                        && plugin.blankInvalidDatagrams == (valid ? 0 : 1)
                        && (relayMode || plugin.acks[0].state == (valid ? BlankAckAccepted : BlankAckRejected)));
                    if (valid) continue;
                    packet = BlankPacket(1, 10, relayMode); packet[5] = 2;
                    if (relayMode) plugin.HandleBlankRelay(packet); else plugin.HandleBlankUsed(packet, handle);
                    ReliableIdentityTests.Check("duration-corrected-retry-" + relayMode + "-" + i,
                        plugin.pendingBlankReplays.Count == 1 && ledger.AcceptedCount == 1
                        && plugin.pendingBlankReplays[0].timeAtMaxRadius == 1f
                        && plugin.blankRequestsStale == 0 && plugin.blankStaleRelays == 0
                        && (relayMode || plugin.acks[1].state == BlankAckAccepted));
                }
            }
        }
    }
}
