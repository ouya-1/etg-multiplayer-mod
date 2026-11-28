using System;

#if BLANK_ACK_LEGACY
public static class ReliableIdentityTests
{
    public static int checks, failures;
    internal static void Check(string name, bool pass)
    {
        checks++;
        if (!pass) failures++;
        Console.WriteLine((pass ? "PASS " : "FAIL ") + name);
    }
}
public static class BlankDuplicateAckMain
{
    public static int Main()
    {
        try
        {
            EtgMultiplayer.EtgMultiplayerPlugin.RunIdentityCallerCases();
            ReliableLifecycleTests.Run();
            EtgMultiplayer.EtgMultiplayerPlugin.RunBlankLifecycleCases();
        }
        catch (Exception error) { Console.WriteLine("ERROR legacy-callers " + error); return 2; }
        Console.WriteLine("BLANK-ACK checks=" + ReliableIdentityTests.checks + " failures="
            + ReliableIdentityTests.failures + " errors=0 native=0");
        return ReliableIdentityTests.failures == 0 ? 0 : 1;
    }
}
#else
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // This fixture has no capabilities: no pickup lookup is allowed on the ACK path.
        private sealed class EmptyBlankDirectory
        {
            public int ToWirePickupId(int id) { throw new InvalidOperationException("ACK fixture named a pickup"); }
        }
        private readonly EmptyBlankDirectory pickupWireMap = new EmptyBlankDirectory();
        private static int checks, failures, errors;
        private sealed class AssertionFailure : Exception
        { public AssertionFailure(string message) : base(message) { } }
        private static void Require(bool condition, string message)
        { if (!condition) throw new AssertionFailure(message); }
        private static void Case(string name, Action action)
        {
            checks++;
            try { action(); Console.WriteLine("PASS " + name); }
            catch (AssertionFailure failure) { failures++; Console.WriteLine("FAIL " + name + " " + failure.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " " + error); }
        }
        private sealed class Exchange
        {
            public EtgMultiplayerPlugin host, client;
            public Peer peer;
            public byte[] request;
            public PendingBlankRequest clientPending;
            public PendingBlankReplay hostPending;
            public ReliableTransactionReceiver ledger;
        }
        private static Exchange Fresh()
        {
            UnityEngine.Time.unscaledTime = 10f;
            Exchange scene = new Exchange();
            scene.host = new EtgMultiplayerPlugin { hosting = true };
            scene.host.ClearManualPeer();
            scene.client = new EtgMultiplayerPlugin { mySlot = 1 };
            scene.client.SetManualPeer(new PeerHandle(9));
            scene.peer = new Peer();
            scene.host.peers.Add(scene.peer.handle, scene.peer);
            effectOwner = scene.host;
            Require(!scene.host.IsClient && scene.host.mySlot == 0 && scene.client.IsClient,
                "Roles did not follow the real manual-peer property.");
            scene.client.BeginBlankRequest(new UnityEngine.Vector2(3, 4), 10, 1, false, true, true);
            Require(scene.client.sent.Count == 1 && scene.client.blankPendingRequests.ContainsKey(1),
                "Actual BeginBlankRequest did not create and send transaction 1.");
            scene.request = scene.client.sent[0].bytes;
            scene.clientPending = scene.client.blankPendingRequests[1];
            scene.host.HandleBlankUsed(scene.request, scene.peer.handle);
            scene.ledger = scene.host.BlankReceiverFor(scene.peer);
            Require(scene.host.pendingBlankReplays.Count == 1 && scene.ledger.StateOfSequence(1) == TxnState.Accepted,
                "Actual request admission did not retain Accepted work.");
            scene.hostPending = scene.host.pendingBlankReplays[0];
            Require(scene.host.sent.Count == 1 && Ack(scene, scene.host.sent[0])[6] == 1,
                "First admission did not send protocol Accepted.");
            return scene;
        }
        private static byte[] Ack(Exchange scene, SentPacket sentPacket)
        {
            byte[] packet = sentPacket.bytes;
            Require(packet.Length == 16 && BitConverter.ToUInt32(packet, 0) == Magic && packet[4] == 0x84
                && packet[5] == scene.peer.assignedSlot && packet[7] == ProtocolRevision
                && BitConverter.ToUInt32(packet, 8) == 1 && sentPacket.target.Equals(scene.peer.handle),
                "Actual SendBlankAck produced the wrong header, transaction or target.");
            return packet;
        }
        private static void PrepareState(Exchange scene, byte state)
        {
            if (state == TxnState.Executing) scene.ledger.MarkExecuting(1);
            else if (state == TxnState.Executed) scene.host.TickDeferredBlanks();
            else if (state == TxnState.Aborted)
            {
                UnityEngine.Time.unscaledTime = 12.5f;
                Require(UnityEngine.Time.unscaledTime - scene.hostPending.receivedAt == BlankReplayExpiry,
                    "Expiry fixture does not match the product threshold.");
                UnityEngine.Time.unscaledTime = 12.6f;
                scene.host.TickDeferredBlanks();
            }
            Require(scene.ledger.StateOfSequence(1) == state, "Product ledger did not reach the requested state.");
            int effects = state == TxnState.Executed ? 1 : 0;
            int queued = state == TxnState.Accepted || state == TxnState.Executing ? 1 : 0;
            Require(scene.host.effectCalls == effects && scene.host.blankExecutions == effects
                && scene.host.pendingBlankReplays.Count == queued
                && scene.ledger.ExecutedCount == effects && scene.ledger.AbortedCount == (state == TxnState.Aborted ? 1 : 0)
                && scene.host.blankReplayExpired == (state == TxnState.Aborted ? 1 : 0),
                "State setup bypassed the execution or original expiry path.");
        }
        private static byte[] Duplicate(Exchange scene, byte state)
        {
            int sentBefore = scene.host.sent.Count, effectsBefore = scene.host.effectCalls;
            int queueBefore = scene.host.pendingBlankReplays.Count;
            ulong prefix = scene.ledger.TerminalPrefix;
            scene.host.HandleBlankUsed(scene.request, scene.peer.handle);
            Require(scene.host.sent.Count == sentBefore + 1 && scene.host.blankRequestsDuplicate == 1
                && scene.host.blankRequestsAccepted == 1 && scene.ledger.AcceptedCount == 1
                && scene.ledger.StateOfSequence(1) == state && scene.ledger.TerminalPrefix == prefix
                && scene.host.effectCalls == effectsBefore && scene.host.pendingBlankReplays.Count == queueBefore
                && (queueBefore == 0 || ReferenceEquals(scene.hostPending, scene.host.pendingBlankReplays[0])),
                "Duplicate request changed the ledger, queue or effect count.");
            return Ack(scene, scene.host.sent[scene.host.sent.Count - 1]);
        }
        private static void DuplicateCases(byte state, string name)
        {
            Case("duplicate-" + name + "-wire", delegate {
                Exchange scene = Fresh(); PrepareState(scene, state);
                byte[] packet = Duplicate(scene, state);
                byte expected = state == TxnState.Executed ? (byte)2 : state == TxnState.Aborted ? (byte)0 : (byte)1;
                Require(packet[6] == expected && packet[12] == (state == TxnState.Aborted ? 2 : 0),
                    "Duplicate " + name + " ACK did not use protocol status/reason.");
            });
            Case("duplicate-" + name + "-consumer", delegate {
                Exchange scene = Fresh(); PrepareState(scene, state);
                byte[] packet = Duplicate(scene, state);
                scene.client.HandleBlankAck(packet);
                if (state == TxnState.Aborted)
                {
                    Require(scene.client.blankPendingRequests.ContainsKey(1)
                        && ReferenceEquals(scene.clientPending, scene.client.blankPendingRequests[1])
                        && scene.client.blankAcksReceived == 0 && scene.client.blankExecutedAcks == 0,
                        "Aborted duplicate ACK falsely completed the client request.");
                    Require(scene.clientPending.firstSentAt == 10f && scene.clientPending.nextRetryAt == 10f + BlankRequestRetryInterval,
                        "Rejected ACK changed the original retry clock.");
                    scene.client.TickBlankRequests();
                    Require(scene.client.sent.Count == 2 && scene.client.blankRequestRetries == 1
                        && scene.clientPending.attempts == 2 && scene.client.blankRequestFailures == 0
                        && BitConverter.ToUInt32(scene.client.sent[1].bytes, 24) == 1,
                        "Rejected duplicate did not retain the real retry before its deadline.");
                    scene.host.HandleBlankUsed(scene.client.sent[1].bytes, scene.peer.handle);
                    scene.client.HandleBlankAck(Ack(scene, scene.host.sent[scene.host.sent.Count - 1]));
                    Require(scene.ledger.StateOfSequence(1) == TxnState.Aborted && scene.host.effectCalls == 0
                        && scene.host.pendingBlankReplays.Count == 0 && scene.client.blankAcksReceived == 0,
                        "Retry after expiry resurrected host work or acknowledged success.");
                    UnityEngine.Time.unscaledTime = scene.clientPending.nextRetryAt;
                    Require(UnityEngine.Time.unscaledTime - scene.clientPending.firstSentAt >= BlankRequestDeadline,
                        "Deadline sample preceded the product deadline.");
                    scene.client.TickBlankRequests();
                    Require(scene.client.blankPendingRequests.Count == 0 && scene.client.blankRequestFailures == 1
                        && scene.client.sent.Count == 2 && scene.client.blankExecutedAcks == 0,
                        "Rejected request did not finish through its original deadline failure.");
                }
                else
                {
                    Require(scene.client.blankPendingRequests.Count == 0 && scene.client.blankAcksReceived == 1
                        && scene.client.blankExecutedAcks == (state == TxnState.Executed ? 1 : 0),
                        "Duplicate " + name + " ACK produced the wrong client counters.");
                    UnityEngine.Time.unscaledTime = 14f; scene.client.TickBlankRequests();
                    Require(scene.client.sent.Count == 1 && scene.client.blankRequestRetries == 0
                        && scene.client.blankRequestFailures == 0, "Acknowledged request kept retrying or timed out.");
                }
            });
        }
        public static int RunBlankAckCases()
        {
            DuplicateCases(TxnState.Accepted, "queued");
            DuplicateCases(TxnState.Executing, "executing");
            DuplicateCases(TxnState.Executed, "executed");
            DuplicateCases(TxnState.Aborted, "expired");
            Case("first-admission-consumer", delegate {
                Exchange scene = Fresh(); scene.client.HandleBlankAck(Ack(scene, scene.host.sent[0]));
                Require(scene.client.blankAcksReceived == 1 && scene.client.blankExecutedAcks == 0
                    && scene.client.blankPendingRequests.Count == 0 && scene.host.effectCalls == 0,
                    "First Accepted ACK no longer distinguishes admission from execution.");
            });
            Case("first-execution-consumer", delegate {
                Exchange scene = Fresh(); PrepareState(scene, TxnState.Executed);
                Require(scene.host.sent.Count == 3, "Actual execution did not send its ACK and broadcast.");
                byte[] packet = Ack(scene, scene.host.sent[1]); scene.client.HandleBlankAck(packet);
                Require(packet[6] == 2 && packet[12] == 0 && scene.client.blankAcksReceived == 1
                    && scene.client.blankExecutedAcks == 1 && scene.client.blankPendingRequests.Count == 0
                    && scene.host.effectCalls == 1 && scene.ledger.StateOfSequence(1) == TxnState.Executed,
                    "Actual execution ACK did not report one committed effect.");
            });
            Case("lost-acks-retry-deadline", delegate {
                Exchange scene = Fresh();
                UnityEngine.Time.unscaledTime = 10.39f; scene.client.TickBlankRequests();
                Require(scene.client.sent.Count == 1, "Request retried before its interval.");
                UnityEngine.Time.unscaledTime = scene.clientPending.nextRetryAt; scene.client.TickBlankRequests();
                Require(scene.client.sent.Count == 2 && scene.client.blankRequestRetries == 1
                    && scene.clientPending.firstSentAt == 10f && scene.clientPending.attempts == 2,
                    "Lost ACK did not trigger the real retry interval.");
                scene.host.HandleBlankUsed(scene.client.sent[1].bytes, scene.peer.handle);
                Require(scene.host.pendingBlankReplays.Count == 1 && scene.host.blankRequestsDuplicate == 1
                    && scene.ledger.StateOfSequence(1) == TxnState.Accepted && scene.host.effectCalls == 0,
                    "Unacknowledged retransmission changed accepted work.");
                UnityEngine.Time.unscaledTime = 10f + BlankRequestDeadline; scene.client.TickBlankRequests();
                Require(scene.client.blankPendingRequests.Count == 0 && scene.client.blankRequestFailures == 1
                    && scene.client.sent.Count == 2 && scene.client.blankAcksReceived == 0,
                    "Lost ACK deadline retried or reported success.");
            });
            Console.WriteLine("BLANK-ACK checks=" + checks + " failures=" + failures + " errors=" + errors + " native=0");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
public static class BlankDuplicateAckMain
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunBlankAckCases(); }
}
#endif
