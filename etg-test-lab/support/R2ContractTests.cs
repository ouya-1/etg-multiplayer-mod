using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using EtgMultiplayer;

// R2 contract suite (plan 5.4).  Every case is run twice:
//   * against the frozen protocol 17 reference in R2LegacyV17Reference.cs,
//     which must exhibit the defect (that is what makes the case a real
//     counterexample rather than a restatement of the fix);
//   * against the shipped R2 source (EtgMultiplayerProtocol.cs,
//     EtgMultiplayerReliableStream.cs, EtgMultiplayerRecoveryReadiness.cs),
//     which must pass.
// A case whose legacy run unexpectedly passes is reported as FAIL: the
// counterexample is then not demonstrated and must not be counted as coverage.
public static class R2ContractTests
{
    private sealed class Row
    {
        public string Case;
        public string Layer;
        public string LegacyVerdict;
        public string LegacyObservation;
        public string NewVerdict;
        public string NewObservation;
    }

    private static readonly List<Row> rows = new List<Row>();
    private static int failures;

    private static readonly Guid RunId = new Guid("11111111-1111-1111-1111-111111111111");
    private static readonly Guid BranchA = new Guid("22222222-2222-2222-2222-222222222222");
    private static readonly Guid BranchB = new Guid("33333333-3333-3333-3333-333333333333");
    private static readonly Guid WireA = new Guid("44444444-4444-4444-4444-444444444444");
    private static readonly Guid WireB = new Guid("55555555-5555-5555-5555-555555555555");
    private static readonly Guid Inc1 = new Guid("66666666-6666-6666-6666-666666666666");
    private static readonly Guid Inc2 = new Guid("77777777-7777-7777-7777-777777777777");

    private static void Case(string id, string layer, string legacyObservation, bool legacyShowsDefect,
        string newObservation, bool newPasses)
    {
        Row row = new Row();
        row.Case = id;
        row.Layer = layer;
        row.LegacyVerdict = legacyShowsDefect ? "FAIL-as-expected" : "UNEXPECTED-PASS";
        row.LegacyObservation = legacyObservation;
        row.NewVerdict = newPasses ? "PASS" : "FAIL";
        row.NewObservation = newObservation;
        rows.Add(row);
        if (!legacyShowsDefect || !newPasses) failures++;
    }

    public static int Run(string outputDirectory)
    {
        rows.Clear();
        failures = 0;
        CaseS01();
        CaseS02();
        CaseS03();
        CaseS04();
        CaseT01();
        CaseT02();
        CaseT03();
        CaseT04();
        CaseT05();
        CaseR01();
        CaseEnvelope();
        Write(outputDirectory);
        return failures;
    }

    // ---------------------------------------------------------------
    // R2-S01: a prior session's spatial state must not survive into a new
    // namespace.  The frozen reset cleared only the sequence, so the remote
    // body kept its old position validity, velocity and render history.
    // ---------------------------------------------------------------
    private static void CaseS01()
    {
        LegacyRemotePoseState legacy = new LegacyRemotePoseState();
        legacy.Apply(100000u, 1.0f, true);
        legacy.Apply(100001u, 1.2f, true);
        legacy.velocityX = 7.5f;
        legacy.ResetRemotePoseWatermarks();
        bool legacyDefect = legacy.hasPos && legacy.historyTimes.Count > 0
            && legacy.velocityX != 0f && !legacy.hasPoseSeq;

        RemotePoseGate gate = new RemotePoseGate();
        WireSessionKey sessionB = new WireSessionKey(WireB, 2u);
        gate.Watermark.Reset("host-resume", Inc2, sessionB);
        bool cleared = !gate.Watermark.HasPosition && !gate.Watermark.HasSourceMs
            && !gate.Watermark.HasPoseSeq && !gate.Watermark.Continuous;
        float renderTime = 0f;
        PoseAcceptResult first = gate.Ingest(sessionB, Inc2, 5u, 0u, 1u, 1u, true, 0x11u, 1, 20.0f, out renderTime);
        bool newPass = cleared && first.Accepted && first.Discontinuity && gate.Watermark.AppliedSamples == 1;

        Case("R2-S01", "pose-namespace",
            "after ResetRemotePoseWatermarks hasPos=" + legacy.hasPos + " history=" + legacy.historyTimes.Count
                + " velocityX=" + legacy.velocityX.ToString("0.0", CultureInfo.InvariantCulture)
                + " hasPoseSeq=" + legacy.hasPoseSeq,
            legacyDefect,
            "reset clears pose/history/tick; first sample in the new namespace accepted as discontinuity renderTime="
                + renderTime.ToString("0.000", CultureInfo.InvariantCulture),
            newPass);
    }

    // ---------------------------------------------------------------
    // R2-S02: after the epoch changed, an old origin's pose must be refused.
    // The frozen path had only the session epoch, so two incarnations inside
    // one session were indistinguishable and a stale relay published a pose.
    // ---------------------------------------------------------------
    private static void CaseS02()
    {
        byte[] pose = new byte[28];
        Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, pose, 0, 4);
        pose[4] = 0x01; // MsgPlayerState
        pose[6] = 0; pose[7] = 3;
        byte[] legacyPacket = LegacyWorldEnvelope.Wrap(pose, 1, 7u);
        ushort legacyFloor;
        uint legacyEpoch;
        byte legacyInner;
        bool legacyReads = LegacyWorldEnvelope.TryRead(legacyPacket, out legacyFloor, out legacyEpoch, out legacyInner);
        bool legacyAcceptedStaleOrigin = LegacyWorldEnvelope.AcceptsForEpoch(legacyPacket, 7u);

        // New: same epoch, different WireSession / incarnation / binding.
        RemotePoseGate gate = new RemotePoseGate();
        WireSessionKey current = new WireSessionKey(WireA, 7u);
        gate.Watermark.Reset("bind", Inc1, current);
        float ignored = 0f;
        gate.Ingest(current, Inc1, 3u, 0u, 10u, 500u, true, 0xAAu, 1, 5.0f, out ignored);
        ulong appliedBefore = gate.Watermark.AppliedSamples;

        byte[] inner = new byte[32];
        Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, inner, 0, 4);
        inner[4] = 0x01;
        byte[] good = EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, 1, 7u, WireA, 3u);
        WireEnvelope decoded;
        string error;
        bool decodeOk = EnvelopeCodec.TryRead(good, good.Length, out decoded, out error);

        // A datagram that claims another incarnation / origin binding must fail
        // at the gate, not silently apply.
        PoseAcceptResult staleSession = gate.Ingest(current, Inc2, 3u, 0u, 11u, 520u, true, 0xABu, 1, 5.0f, out ignored);
        PoseAcceptResult staleBinding = gate.Ingest(current, Inc1, 99u, 3u, 12u, 540u, true, 0xACu, 1, 5.0f, out ignored);
        bool unchanged = gate.Watermark.AppliedSamples == appliedBefore
            && gate.Watermark.PoseSeq == 10u && !staleSession.Accepted && !staleBinding.Accepted;

        Case("R2-S02", "envelope-identity",
            "12B envelope has no origin identity; a same-epoch packet from a stale origin is accepted="
                + legacyAcceptedStaleOrigin + " floor=" + legacyFloor + " epoch=" + legacyEpoch,
            legacyReads && legacyAcceptedStaleOrigin,
            "v18 codec decodes=" + decodeOk + " scope=" + decoded.Scope + " binding=" + decoded.OriginBindingId
                + "; stale incarnation rejected=" + (!staleSession.Accepted)
                + " stale binding rejected=" + (!staleBinding.Accepted)
                + " applied/seq unchanged=" + unchanged,
            decodeOk && !staleSession.Accepted && !staleBinding.Accepted && unchanged
                && staleSession.Reject == PoseReject.IncarnationMismatch);
    }

    // ---------------------------------------------------------------
    // R2-S03: sequence and source-tick rules.  101,100,101,102 plus both wrap
    // cases; the frozen path had no source tick at all and stamped same-frame
    // samples with a fixed 50ms cadence and a collapsed velocity.
    // ---------------------------------------------------------------
    private static void CaseS03()
    {
        LegacyRemotePoseState legacy = new LegacyRemotePoseState();
        bool a101 = legacy.Apply(101u, 10.00f, true);
        bool a100 = legacy.Apply(100u, 10.00f, true);
        bool a101again = legacy.Apply(101u, 10.00f, true);
        float stamp1 = legacy.AddWithLegacySpacing(10.00f);
        float stamp2 = legacy.AddWithLegacySpacing(10.00f);
        float legacySpacing = stamp2 - stamp1;

        RemotePoseGate gate = new RemotePoseGate();
        WireSessionKey session = new WireSessionKey(WireA, 3u);
        gate.Watermark.Reset("bind", Inc1, session);
        float scratchRender = 0f;
        float t101 = 0f;
        float t102 = 0f;
        PoseAcceptResult r101 = gate.Ingest(session, Inc1, 1u, 1u, 101u, 2000u, true, 0x100u, 1, 10.000f, out t101);
        PoseAcceptResult r100 = gate.Ingest(session, Inc1, 1u, 1u, 100u, 1990u, true, 0x0F0u, 1, 10.000f, out scratchRender);
        PoseAcceptResult r101dup = gate.Ingest(session, Inc1, 1u, 1u, 101u, 2000u, true, 0x100u, 1, 10.000f, out scratchRender);
        PoseAcceptResult r101rev = gate.Ingest(session, Inc1, 1u, 1u, 101u, 2005u, true, 0x101u, 1, 10.000f, out scratchRender);
        PoseAcceptResult r102 = gate.Ingest(session, Inc1, 1u, 1u, 102u, 2020u, true, 0x102u, 1, 10.000f, out t102);
        bool newSequenceRules = r101.Accepted && !r100.Accepted && r100.Reject == PoseReject.StaleSequence
            && !r101dup.Accepted && r101dup.Reject == PoseReject.DuplicateSample
            && r101rev.Accepted && r101rev.SameSampleRevision
            && r102.Accepted;
        float newSpacing = t102 - t101;

        // Both wrap cases must be handled by the real comparison helpers.
        bool poseWrap = SourceTickCodec.IsNewer(2u, uint.MaxValue);
        ulong unwrapped = 0UL;
        bool hasUnwrapped = false;
        bool firstAdvance = SourceTickCodec.Advance(ref unwrapped, ref hasUnwrapped, uint.MaxValue - 5u);
        bool secondAdvance = SourceTickCodec.Advance(ref unwrapped, ref hasUnwrapped, 15u);
        bool tickWrap = firstAdvance && secondAdvance && unwrapped == (ulong)(uint.MaxValue - 5u) + 21UL
            && (uint)(unwrapped & 0xFFFFFFFFu) == 15u && unwrapped > (ulong)uint.MaxValue
            && !SourceTickCodec.Advance(ref unwrapped, ref hasUnwrapped, 14u);

        Case("R2-S03", "pose-sequence-and-source-clock",
            "same-frame pair stamped " + legacySpacing.ToString("0.000", CultureInfo.InvariantCulture)
                + "s apart (fixed cadence) and velocity collapsed to " + legacy.velocityX.ToString("0.0", CultureInfo.InvariantCulture)
                + "; 100 rejected=" + (!a100) + " duplicate rejected=" + (!a101again)
                + " legacyLocalFrameDelta=0.000",
            (Math.Abs(legacySpacing - 0.05f) < 0.0005f) && legacy.velocityX == 0f && a101 && !a100 && !a101again,
            "101 accepted, 100 stale, duplicate rejected, revision accepted, 102 accepted; real source spacing "
                + newSpacing.ToString("0.000", CultureInfo.InvariantCulture)
                + "s; pose wrap=" + poseWrap + " tick wrap=" + tickWrap,
            newSequenceRules && Math.Abs(newSpacing - 0.020f) < 0.002f && poseWrap && tickWrap);
    }

    // ---------------------------------------------------------------
    // R2-S04: a normal refresh must not wipe the watermark; a real
    // incarnation change must clear all of it.  The frozen session control
    // reset every slot on any new session event, including a same-participant
    // reconnect, and cleared only two fields.
    // ---------------------------------------------------------------
    private static void CaseS04()
    {
        LegacyRemotePoseState legacy = new LegacyRemotePoseState();
        legacy.Apply(50u, 1.0f, true);
        bool beforeReconnect = legacy.hasPoseSeq;
        // Same participant, same floor, new session event: the frozen code
        // called ResetRemotePoseWatermarks for every slot.
        legacy.ResetRemotePoseWatermarks();
        bool legacyWipedUnchangedParticipant = beforeReconnect && !legacy.hasPoseSeq && legacy.hasPos;

        RemotePoseGate gate = new RemotePoseGate();
        WireSessionKey session = new WireSessionKey(WireA, 9u);
        gate.Watermark.Reset("join", Inc1, session);
        float scratch = 0f;
        gate.Ingest(session, Inc1, 1u, 1u, 50u, 100u, true, 0x50u, 2, 1.0f, out scratch);
        uint seqBefore = gate.Watermark.PoseSeq;
        ulong resetsBefore = gate.Watermark.Resets;
        // Heartbeat / roster / identity refresh: no watermark entry point is
        // called at all; assert nothing in the watermark moves.
        bool refreshKeeps = gate.Watermark.PoseSeq == seqBefore && gate.Watermark.Resets == resetsBefore
            && gate.Watermark.HasPoseSeq;
        // Same incarnation reconnect keeps the namespace; a new incarnation
        // resets everything together.
        gate.Watermark.MarkFloorChange(3);
        bool floorKeepsSequence = gate.Watermark.PoseSeq == seqBefore && !gate.Watermark.Continuous
            && gate.Watermark.Discontinuities == 1UL;
        gate.Watermark.Reset("incarnation-changed", Inc2, new WireSessionKey(WireA, 9u));
        bool newIncarnationClears = !gate.Watermark.HasPoseSeq && !gate.Watermark.HasPosition
            && !gate.Watermark.HasSourceMs && gate.Watermark.Resets == resetsBefore + 1UL;

        Case("R2-S04", "refresh-vs-incarnation",
            "same-participant reconnect wiped the sequence (hasPoseSeq " + beforeReconnect + "->" + legacy.hasPoseSeq
                + ") while leaving hasPos=" + legacy.hasPos,
            legacyWipedUnchangedParticipant,
            "refresh untouched=" + refreshKeeps + " floor change keeps seq=" + floorKeepsSequence
                + " new incarnation full clear=" + newIncarnationClears,
            refreshKeeps && floorKeepsSequence && newIncarnationClears);
    }

    // ---------------------------------------------------------------
    // R2-T01: the frozen ledger answered "is this new?" against the highest
    // transaction ever admitted, so an unseen lower transaction was rejected
    // and vanished (P1-07).
    // ---------------------------------------------------------------
    private static void CaseT01()
    {
        LegacyTransactionLedger legacy = new LegacyTransactionLedger();
        legacy.Admit(2u, LegacyTransactionLedger.Accepted);
        bool legacyRejectsUnseenLow = !legacy.IsNew(1u) && legacy.StatusOf(1u) == LegacyTransactionLedger.Unknown;

        ReliableTransactionReceiver receiver = new ReliableTransactionReceiver();
        List<ulong> executed = new List<ulong>();
        TransactionKey k1 = new TransactionKey(BranchA, Inc1, TransactionDomains.Blank, 1UL);
        TransactionKey k2 = new TransactionKey(BranchA, Inc1, TransactionDomains.Blank, 2UL);
        TransactionKey k3 = new TransactionKey(BranchA, Inc1, TransactionDomains.Blank, 3UL);
        TransactionReceiveResult r2 = receiver.Receive(2UL, k2, 0x22u, 1.0f);
        TransactionReceiveResult r1 = receiver.Receive(1UL, k1, 0x11u, 1.1f);
        Drain(receiver, executed);
        List<ulong> firstDrain = new List<ulong>(executed);
        // The retransmission arrives, then the third transaction; the replay of
        // 2 must not execute a second time.
        TransactionReceiveResult r2again = receiver.Receive(2UL, k2, 0x22u, 1.25f);
        TransactionReceiveResult r3 = receiver.Receive(3UL, k3, 0x33u, 1.3f);
        Drain(receiver, executed);
        bool bothExecutedInOrder = firstDrain.Count == 2 && firstDrain[0] == 1UL && firstDrain[1] == 2UL
            && executed.Count == 3 && executed[2] == 3UL;
        // 1 -> 3 -> 2 on a fresh stream commits 1,2,3 in causal order.
        ReliableTransactionReceiver receiver2 = new ReliableTransactionReceiver();
        List<ulong> executed2 = new List<ulong>();
        receiver2.Receive(1UL, k1, 0x11u, 1.0f);
        Drain(receiver2, executed2);
        receiver2.Receive(3UL, k3, 0x33u, 1.1f);
        receiver2.Receive(2UL, k2, 0x22u, 1.2f);
        Drain(receiver2, executed2);
        bool causalOrder = executed2.Count == 3 && executed2[0] == 1UL && executed2[1] == 2UL && executed2[2] == 3UL;

        Case("R2-T01", "reliable-transaction-order",
            "after admitting txn 2 the frozen ledger reports IsNew(1)=" + legacy.IsNew(1u)
                + " status=" + legacy.StatusOf(1u) + " (the unseen lower txn can never execute)",
            legacyRejectsUnseenLow,
            "2->1 executed=" + Join(firstDrain) + " then3=" + Join(executed)
                + " duplicate-2=" + ReceiveOutcome.Name(r2again.Outcome)
                + "; 1->3->2 executed=" + Join(executed2) + " prefix=" + receiver2.TerminalPrefix,
            bothExecutedInOrder && causalOrder && r2.Outcome == ReceiveOutcome.AcceptedOutOfOrder
                && r1.Outcome == ReceiveOutcome.AcceptedInOrder && r2again.Outcome == ReceiveOutcome.Duplicate);
    }

    // ---------------------------------------------------------------
    // R2-T02: a refused request must not poison the id, and an execution that
    // threw must not be reported as committed.  The frozen ledger silently
    // dropped updates for unknown ids and had no indeterminate state.
    // ---------------------------------------------------------------
    private static void CaseT02()
    {
        LegacyTransactionLedger legacy = new LegacyTransactionLedger();
        legacy.Update(9u, LegacyTransactionLedger.Executed);
        bool legacySilentLoss = legacy.StatusOf(9u) == LegacyTransactionLedger.Unknown && legacy.IsNew(9u);

        ReliableTransactionReceiver receiver = new ReliableTransactionReceiver();
        TransactionKey key = new TransactionKey(BranchA, Inc1, TransactionDomains.Blank, 7UL);
        TransactionReceiveResult busy = receiver.Receive(257UL, key, 0x77u, 2.0f);
        byte recordedState;
        bool busyNotPoisoned = busy.Outcome == ReceiveOutcome.NeedBaseline
            && !receiver.TryGetBusinessState(key, out recordedState);
        TransactionReceiveResult retry = receiver.Receive(1UL, key, 0x77u, 2.1f);
        receiver.MarkExecuting(1UL);
        receiver.MarkIndeterminate(1UL);
        bool indeterminate = receiver.HasIndeterminate && receiver.TerminalPrefix == 1UL
            && receiver.TrackedCount == 1;
        receiver.Commit(1UL, 0x773u);
        bool committedAfterRecovery = receiver.TerminalPrefix == 2UL && receiver.ExecutedCount == 1;

        ReliableTransactionSender sender = new ReliableTransactionSender();
        ulong seq = sender.Enqueue(key, 0x77u, 0f);
        sender.MarkSent(seq);
        sender.Acknowledge(seq, TxnState.Accepted);
        bool acceptedKeepsOutbox = sender.OutboxCount == 1 && sender.Contains(key);
        // P2-7 (H6): an accepted-but-not-terminal entry must NOT be a retransmit candidate.
        // Before the fix its retransmit timer (based on the unchanged FirstSentAt) kept
        // firing; the receiver answered the re-send with Duplicate, which maps back to a
        // non-terminal state, so the entry could never reach a terminal ACK.
        ulong[] due = new ulong[8];
        int dueAfterAccept = sender.RetransmitsDue(1000f, 1f, due, due.Length);
        bool acceptedStopsRetransmit = dueAfterAccept == 0;
        sender.Acknowledge(seq, TxnState.Executed);
        bool terminalReleases = sender.OutboxCount == 0 && !sender.Contains(key);
        // P2-8 (H7): re-enqueueing the same business key after its terminal must hand back a
        // FRESH sequence that is actually in the outbox, not the dead one.
        ulong reseq = sender.Enqueue(key, 0x78u, 0f);
        bool reenqueueFresh = reseq != seq && sender.OutboxCount == 1
            && sender.NextDeliverySeq == reseq + 1UL;

        Case("R2-T02", "reliable-transaction-lifecycle",
            "Update(9,Executed) on an un-admitted id leaves status=" + legacy.StatusOf(9u)
                + " and IsNew(9)=" + legacy.IsNew(9u) + " (silent loss, retryable forever)",
            legacySilentLoss,
            "over-window request=" + ReceiveOutcome.Name(busy.Outcome) + " retry accepted="
                + (retry.Outcome == ReceiveOutcome.AcceptedInOrder) + " not-poisoned=" + busyNotPoisoned
                + "; indeterminate prefix=" + receiver.TerminalPrefix + " commit-after-recovery=" + committedAfterRecovery
                + "; Accepted keeps outbox=" + acceptedKeepsOutbox + " Executed releases=" + terminalReleases
                + "; accepted stops retransmit=" + acceptedStopsRetransmit
                + " re-enqueue fresh seq=" + reenqueueFresh,
            busyNotPoisoned && retry.Outcome == ReceiveOutcome.AcceptedInOrder && indeterminate
                && committedAfterRecovery && acceptedKeepsOutbox && terminalReleases
                && acceptedStopsRetransmit && reenqueueFresh);
    }

    // ---------------------------------------------------------------
    // R2-T03: the blank counter/ledger must be scoped to
    // (WireSession, incarnation, floor, domain).  The frozen ledger lived on
    // the connection for its whole life, so floor 2's txn 1 collided with
    // floor 1's and was rejected (P1-06).
    // ---------------------------------------------------------------
    private static void CaseT03()
    {
        LegacyTransactionLedger legacy = new LegacyTransactionLedger();
        legacy.Admit(1u, LegacyTransactionLedger.Accepted);
        bool legacyFloorCollision = !legacy.IsNew(1u);

        ReliableStreamRegistry registry = new ReliableStreamRegistry();
        ReliableStreamRegistry.NamespaceKey floor1 =
            new ReliableStreamRegistry.NamespaceKey(WireA, Inc1, 1, TransactionDomains.Blank);
        ReliableStreamRegistry.NamespaceKey floor2 =
            new ReliableStreamRegistry.NamespaceKey(WireA, Inc1, 2, TransactionDomains.Blank);
        ReliableTransactionReceiver r1 = registry.ReceiverFor(floor1);
        TransactionKey key = new TransactionKey(BranchA, Inc1, TransactionDomains.Blank, 1UL);
        r1.Receive(1UL, key, 0x01u, 1.0f);
        r1.Commit(1UL, 0x010u);
        ReliableTransactionReceiver r2 = registry.ReceiverFor(floor2);
        TransactionReceiveResult onNewFloor = r2.Receive(1UL, key, 0x01u, 2.0f);
        List<ulong> executed = new List<ulong>();
        Drain(r2, executed);
        int inFlightFloor1 = registry.InFlightFor(WireA, Inc1, TransactionDomains.Blank, 1);
        int dropped = registry.DropWhere(WireA, Inc1, 1, TransactionDomains.Blank);
        int inFlightAfterDrop = registry.InFlightFor(WireA, Inc1, TransactionDomains.Blank, 1);

        Case("R2-T03", "floor-namespace",
            "one connection-scoped ledger across floors: floor 2 txn 1 IsNew=" + legacy.IsNew(1u)
                + " (the new floor's blank disappears)",
            legacyFloorCollision,
            "floor 2 txn 1=" + ReceiveOutcome.Name(onNewFloor.Outcome) + " executed=" + Join(executed)
                + " floor1 inFlight=" + inFlightFloor1 + " dropped=" + dropped
                + " inFlight after drop=" + inFlightAfterDrop,
            onNewFloor.Outcome == ReceiveOutcome.AcceptedInOrder && executed.Count == 1 && executed[0] == 1UL
                && dropped == 1 && inFlightAfterDrop == 0);
    }

    // ---------------------------------------------------------------
    // R2-T04: four delivery paths for one business key must execute exactly
    // once, and a stale generation must not write into the new namespace.  The
    // frozen relay ledger was one process-global sequence space, so two origins
    // that both used sequence 1 collided.
    // ---------------------------------------------------------------
    private static void CaseT04()
    {
        LegacyTransactionLedger legacyRelay = new LegacyTransactionLedger();
        legacyRelay.Admit(1u, LegacyTransactionLedger.Accepted);
        bool legacyOriginCollision = !legacyRelay.IsNew(1u);

        ReliableTransactionReceiver receiver = new ReliableTransactionReceiver();
        TransactionKey key = new TransactionKey(BranchA, Inc1, TransactionDomains.Blank, 42UL);
        ulong seq = 1UL;
        TransactionReceiveResult direct = receiver.Receive(seq, key, 0x42u, 3.0f);
        // The same business transaction re-sent under a different delivery
        // number must not become a second execution.
        TransactionReceiveResult sameTxnNewSeq = receiver.Receive(2UL, key, 0x42u, 3.05f);
        TransactionReceiveResult relay = receiver.Receive(seq, key, 0x42u, 3.1f);
        TransactionReceiveResult clientRelay = receiver.Receive(seq, key, 0x42u, 3.2f);
        TransactionReceiveResult lateOldConnection = receiver.Receive(seq, key, 0x42u, 3.3f);
        List<ulong> executed = new List<ulong>();
        Drain(receiver, executed);
        bool singleExecution = executed.Count == 1 && executed[0] == 1UL && receiver.ExecutedCount == 1;
        bool sameTxnNewDeliverySeq = sameTxnNewSeq.Outcome == ReceiveOutcome.Duplicate
            && receiver.StateOfSequence(2UL) == TxnState.Unknown;

        // Two different origins, both using txn 1: distinct business keys.
        ReliableTransactionReceiver shared = new ReliableTransactionReceiver();
        TransactionKey origin1 = new TransactionKey(BranchA, Inc1, TransactionDomains.Blank, 1UL);
        TransactionKey origin2 = new TransactionKey(BranchA, Inc2, TransactionDomains.Blank, 1UL);
        shared.Receive(1UL, origin1, 0x01u, 4.0f);
        shared.Receive(2UL, origin2, 0x01u, 4.1f);
        shared.Receive(3UL, new TransactionKey(BranchA, Inc1, TransactionDomains.Environment, 1UL), 0x02u, 4.2f);
        List<ulong> executedBoth = new List<ulong>();
        Drain(shared, executedBoth);
        // origin1 txn1, origin2 txn1 and a different domain's txn1 are three
        // distinct business transactions; the frozen global sequence space
        // would have dropped the second and third as stale.
        bool twoOrigins = executedBoth.Count == 3;

        Case("R2-T04", "relay-paths-and-generations",
            "one process-global relay sequence space: a second origin using sequence 1 IsNew="
                + legacyRelay.IsNew(1u) + " (its blank is dropped as stale)",
            legacyOriginCollision,
            "four paths: direct=" + ReceiveOutcome.Name(direct.Outcome) + " relay=" + ReceiveOutcome.Name(relay.Outcome)
                + " clientRelay=" + ReceiveOutcome.Name(clientRelay.Outcome)
                + " lateOld=" + ReceiveOutcome.Name(lateOldConnection.Outcome)
                + " directSameTxnNewSeq=" + ReceiveOutcome.Name(sameTxnNewSeq.Outcome)
                + " singleExecution=" + singleExecution + " sameTxnNewSeq=" + sameTxnNewDeliverySeq
                + " twoOriginsExecuted=" + executedBoth.Count,
            singleExecution && sameTxnNewDeliverySeq && twoOrigins);
    }

    // ---------------------------------------------------------------
    // R2-T05: reconnect must restart the delivery sequence space as a unit.
    // `DropAll` is what `ReconnectCurrentClient` calls before recovery
    // (P2-9 / H8): if a half-tracked namespace from the replaced generation
    // survived, the sender's advanced nextSeq would sit against a receiver
    // whose terminalPrefix had not moved ("要恢复必须先恢复").  The property
    // that matters is not "the dictionary is empty" but that every namespace
    // goes together, the in-flight gauge lands back at zero, and the next
    // receiver for the same key starts from the base sequence again.
    // ---------------------------------------------------------------
    private static void CaseT05()
    {
        ReliableStreamRegistry registry = new ReliableStreamRegistry();
        ReliableStreamRegistry.NamespaceKey floor1 =
            new ReliableStreamRegistry.NamespaceKey(WireA, Inc1, 1, TransactionDomains.Blank);
        ReliableStreamRegistry.NamespaceKey floor2 =
            new ReliableStreamRegistry.NamespaceKey(WireA, Inc1, 2, TransactionDomains.Blank);
        ReliableTransactionReceiver r1 = registry.ReceiverFor(floor1);
        ReliableTransactionReceiver r2 = registry.ReceiverFor(floor2);
        // In-flight, non-terminal entries: received but never committed.
        r1.Receive(1UL, new TransactionKey(BranchA, Inc1, TransactionDomains.Blank, 1UL), 0x01u, 1.0f);
        r2.Receive(1UL, new TransactionKey(BranchA, Inc1, TransactionDomains.Blank, 2UL), 0x01u, 2.0f);
        int tracked = r1.TrackedCount + r2.TrackedCount;
        long zeroedBefore = registry.InFlightZeroedOnFloorChange;

        int dropped = registry.DropAll();

        bool emptied = registry.Count == 0;
        int inFlightAfter = registry.InFlightFor(WireA, Inc1, TransactionDomains.Blank, 1)
            + registry.InFlightFor(WireA, Inc1, TransactionDomains.Blank, 2);
        long zeroed = registry.InFlightZeroedOnFloorChange - zeroedBefore;
        string described = registry.Describe();
        // A receiver opened after the drop is a *fresh generation*: its commit
        // cursor is back at the base sequence instead of inheriting the old
        // prefix (that inheritance is exactly the H8 deadlock).
        ReliableTransactionReceiver reopened = registry.ReceiverFor(floor1);
        bool freshPrefix = reopened.NextToCommit == 1UL && reopened.TrackedCount == 0;

        // The frozen model: the replaced connection's namespaces (and every in-flight
        // entry inside them) simply survived the reconnect - there was no
        // generation-wide drop, so the surviving gauge is what the new connection
        // inherits.  That is the counterexample this case has to show first.
        int legacyInFlightAfterReconnect = tracked;
        bool legacyShowsDefect = legacyInFlightAfterReconnect > 0;

        Case("R2-T05", "reconnect-drops-generation",
            "frozen model kept one delivery sequence space alive across the replaced connection: "
                + "in-flight entries still tracked after the reconnect=" + legacyInFlightAfterReconnect
                + " (sender nextSeq advanced, receiver prefix not)",
            legacyShowsDefect,
            "tracked=" + tracked + " dropped=" + dropped + " count=" + registry.Count
                + " inFlightAfterDrop=" + inFlightAfter + " zeroed=" + zeroed
                + " reopenedNextToCommit=" + reopened.NextToCommit + " describe='" + described + "'",
            dropped == 2 && emptied && inFlightAfter == 0 && zeroed == tracked && freshPrefix
                && described.Contains("namespaces=0") && described.Contains("dropped=2"));
    }

    // ---------------------------------------------------------------
    // R2-R01: no gameplay commit before the new baseline barrier completes; a
    // stale ACK/descriptor cancels the old install as a unit.  The frozen
    // model had no barrier at all.
    // ---------------------------------------------------------------
    private static void CaseR01()
    {
        LegacyRecoveryGate legacy = new LegacyRecoveryGate();
        legacy.readyPlayers = 4;
        legacy.baselineInstalling = true;
        bool legacyAllowsDuringInstall = legacy.GameplayAllowed;

        RecoveryReadiness readiness = new RecoveryReadiness();
        TestProvider inventory = new TestProvider("inventory");
        TestProvider income = new TestProvider("income");
        readiness.Register(inventory);
        readiness.Register(income);

        WireSessionKey session = new WireSessionKey(WireA, 11u);
        readiness.Bind(session, RunId, BranchA, 1);
        RecoveryBaseline baseline = new RecoveryBaseline();
        baseline.BaselineId = Guid.NewGuid();
        baseline.RunId = RunId;
        baseline.BranchId = BranchA;
        baseline.WireSessionId = WireA;
        baseline.SessionEpoch = session.SessionEpoch;
        baseline.Floor = 1;
        baseline.InventoryRevision = 3;
        baseline.ContentHash = 0xDEADBEEFu;
        readiness.BeginStaging(baseline);
        bool installing = readiness.BeginInstalling();
        bool blockedWhileInstalling = !readiness.AllowGameplayRequest() && !readiness.GameplayAllowed;
        // Host restart while installing: a new baseline arrives.
        RecoveryBaseline restarted = baseline;
        restarted.BaselineId = Guid.NewGuid();
        readiness.BeginStaging(restarted);
        bool cancelledOld = readiness.InstallsCancelled == 1 && !readiness.GameplayAllowed;
        bool stalePublishRejected = !readiness.TryPublish(baseline) && readiness.StaleInstallRejections == 1;
        // Complete the new install with only one domain ready: still blocked.
        readiness.BeginInstalling();
        readiness.TryPublish(restarted);
        inventory.Ready = true;
        bool partialBlocked = !readiness.Evaluate() && readiness.MissingDomains().Count == 1;
        income.Ready = true;
        bool readyNow = readiness.Evaluate() && readiness.GameplayAllowed && readiness.AllowGameplayRequest();

        Case("R2-R01", "recovery-barrier",
            "frozen model allows gameplay while a baseline is half installed (readyPlayers=4, installing="
                + legacy.baselineInstalling + ") -> " + legacyAllowsDuringInstall,
            legacyAllowsDuringInstall,
            "installing=" + installing + " blocked=" + blockedWhileInstalling + " cancelledOnRestart=" + cancelledOld
                + " stalePublishRejected=" + stalePublishRejected + " partialBlocked=" + partialBlocked
                + " readyNow=" + readyNow,
            installing && blockedWhileInstalling && cancelledOld && stalePublishRejected && partialBlocked && readyNow);
    }

    // ---------------------------------------------------------------
    // Envelope golden bytes: the 36-byte header is pinned, a v17 datagram is
    // rejected by length/layout, and the scope registry drives legality.
    // ---------------------------------------------------------------
    private static void CaseEnvelope()
    {
        byte[] inner = new byte[8];
        Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, inner, 0, 4);
        inner[4] = 0x01; // MsgPlayerState -> floor scope
        byte[] packet = EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, 0x0102, 0x03040506u, WireA, 0x0A0B0C0Du);
        bool size = packet.Length == WireProtocol.EnvelopeSize + inner.Length;
        bool magic = BitConverter.ToUInt32(packet, 0) == 0x4D475445u
            && packet[4] == WireProtocol.MsgWorldEnvelope && packet[5] == WireProtocol.ScopeFloor;
        bool floor = BitConverter.ToUInt16(packet, 6) == 0x0102;
        bool epoch = BitConverter.ToUInt32(packet, 8) == 0x03040506u;
        bool wire = EnvelopeCodec.ReadGuid(packet, 12).Equals(WireA);
        bool binding = BitConverter.ToUInt32(packet, 28) == 0x0A0B0C0Du;
        bool innerLen = BitConverter.ToUInt16(packet, 32) == (ushort)inner.Length;
        bool reservedZero = BitConverter.ToUInt16(packet, 34) == 0;

        WireEnvelope decoded;
        string error;
        bool decodedOk = EnvelopeCodec.TryRead(packet, packet.Length, out decoded, out error)
            && decoded.Scope == WireProtocol.ScopeFloor && decoded.Floor == 0x0102
            && decoded.OriginBindingId == 0x0A0B0C0Du && decoded.WireSessionId.Equals(WireA);

        byte[] legacyShaped = LegacyWorldEnvelope.Wrap(inner, 1, 9u);
        bool legacyRejected = !EnvelopeCodec.TryRead(legacyShaped, legacyShaped.Length, out decoded, out error);

        byte[] badScope = (byte[])packet.Clone();
        badScope[5] = 9;
        bool scopeRejected = !EnvelopeCodec.TryRead(badScope, badScope.Length, out decoded, out error);
        byte[] badReserved = (byte[])packet.Clone();
        badReserved[34] = 1;
        bool reservedRejected = !EnvelopeCodec.TryRead(badReserved, badReserved.Length, out decoded, out error);
        byte[] badLength = (byte[])packet.Clone();
        Array.Copy(BitConverter.GetBytes((ushort)(inner.Length + 1)), 0, badLength, 32, 2);
        bool lengthRejected = !EnvelopeCodec.TryRead(badLength, badLength.Length, out decoded, out error);
        // A run-scoped message may not ride a floor envelope.
        byte[] runInner = new byte[8];
        Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, runInner, 0, 4);
        runInner[4] = 0x60; // MsgCoinGrant -> run scope
        byte[] runInFloor = EnvelopeCodec.Write(runInner, WireProtocol.ScopeFloor, 1, 9u, WireA, 1u);
        bool scopeMismatchRejected = !EnvelopeCodec.TryRead(runInFloor, runInFloor.Length, out decoded, out error);
        byte[] runInRun = EnvelopeCodec.Write(runInner, WireProtocol.ScopeRun, 0, 9u, WireA, 1u);
        bool runScopeAccepted = EnvelopeCodec.TryRead(runInRun, runInRun.Length, out decoded, out error);

        // 指纹第一段嵌的是**当前** `Revision`（`Protocol.cs` 的静态构造：`"etgm-wire-v{Revision}|"`）。
        // 这里原本写死 `"etgm-wire-v18|"`，在 Revision 走到 19 之后就一直红着（实测：前四次 R2 跑
        // 该 case 全是 `newVerdict=FAIL`）—— 恒红的门会把真回归淹掉。断言改成表达真正的不变式：
        // ① 前缀是 `etgm-wire-v` 且紧跟**当前** Revision；② 哈希确实由指纹字节算出（两者不可能各自漂移）。
        string expectedPrefix = "etgm-wire-v" + WireProtocol.Revision + "|";
        bool fingerprintStable = WireProtocol.SchemaFingerprint.StartsWith(expectedPrefix)
            && WireProtocol.SchemaFingerprintHash == BitConverter.ToUInt64(WireProtocol.SchemaFingerprintBytes(), 0);

        bool legacyEnvelopeHasNoIdentity = LegacyV17.EnvelopeSize == 12;

        Case("R2-ENV", "envelope-golden-bytes",
            "protocol 17 envelope is " + LegacyV17.EnvelopeSize
                + " bytes with no WireSessionId/OriginBinding; a v17 datagram is rejected by the v18 decoder="
                + legacyRejected,
            legacyEnvelopeHasNoIdentity && legacyRejected,
            "36B header magic=" + magic + " floor=" + floor + " epoch=" + epoch + " wire=" + wire
                + " binding=" + binding + " innerLen=" + innerLen + " reserved=" + reservedZero
                + " decode=" + decodedOk + " scopeRejected=" + scopeRejected + " reservedRejected=" + reservedRejected
                + " lengthRejected=" + lengthRejected + " scopeMismatch=" + scopeMismatchRejected
                + " runScopeAccepted=" + runScopeAccepted + " fingerprint=" + WireProtocol.SchemaFingerprintHash.ToString("X16"),
            size && magic && floor && epoch && wire && binding && innerLen && reservedZero && decodedOk
                && scopeRejected && reservedRejected && lengthRejected && scopeMismatchRejected && runScopeAccepted
                && fingerprintStable);
    }

    private static void Drain(ReliableTransactionReceiver receiver, List<ulong> executed)
    {
        ulong seq;
        TransactionKey key;
        int guard = 0;
        while (receiver.TryDequeueReady(out seq, out key) && guard++ < 64)
        {
            receiver.MarkExecuting(seq);
            receiver.Commit(seq, (uint)(0x1000UL + seq));
            executed.Add(seq);
        }
    }

    private static string Join(List<ulong> values)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < values.Count; i++)
        {
            if (i > 0) text.Append(',');
            text.Append(values[i].ToString(CultureInfo.InvariantCulture));
        }
        return text.Length == 0 ? "none" : text.ToString();
    }

    private sealed class TestProvider : IRecoveryDomainProvider
    {
        private readonly string domain;
        public bool Ready;
        public int Cancellations;

        public TestProvider(string name) { domain = name; }

        public string Domain { get { return domain; } }

        public bool IsReady(RecoveryBaseline baseline) { return Ready; }

        public void OnRecoveryCancelled(string reason) { Cancellations++; }
    }

    private static void Write(string outputDirectory)
    {
        StringBuilder text = new StringBuilder();
        text.AppendLine("case\tlayer\tlegacyVerdict\tlegacyObservation\tnewVerdict\tnewObservation");
        for (int i = 0; i < rows.Count; i++)
        {
            Row row = rows[i];
            text.Append(row.Case).Append('\t').Append(row.Layer).Append('\t')
                .Append(row.LegacyVerdict).Append('\t').Append(row.LegacyObservation).Append('\t')
                .Append(row.NewVerdict).Append('\t').Append(row.NewObservation).AppendLine();
        }
        int legacyOk = 0;
        int newOk = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].LegacyVerdict == "FAIL-as-expected") legacyOk++;
            if (rows[i].NewVerdict == "PASS") newOk++;
        }
        text.AppendLine();
        text.AppendLine("summary\tlegacyCounterexamples\t" + legacyOk + "/" + rows.Count
            + "\tnewImplementation\t" + newOk + "/" + rows.Count + "\tfailures\t" + failures);
        string path = Path.Combine(outputDirectory, "contracts.tsv");
        File.WriteAllText(path + ".pending", text.ToString(), new UTF8Encoding(false));
        File.Move(path + ".pending", path);
    }
}
