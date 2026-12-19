using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using EtgMultiplayer;

// R3 contract suite (plan 6.6).  Every case runs twice: against the frozen C
// semantics in R3LegacyIncomeReference.cs (which must show the defect) and
// against the shipped R3 source (which must pass).  A legacy run that
// unexpectedly passes is reported as FAIL: the counterexample is then not
// demonstrated and must not be counted as coverage.
public static class R3ContractTests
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

    private static readonly Guid Branch = new Guid("0A0A0A0A-0A0A-0A0A-0A0A-0A0A0A0A0A0A");
    private static readonly Guid Branch2 = new Guid("0B0B0B0B-0B0B-0B0B-0B0B-0B0B0B0B0B0B");
    private static readonly Guid Participant = new Guid("0C0C0C0C-0C0C-0C0C-0C0C-0C0C0C0C0C0C");
    private static readonly Guid Participant2 = new Guid("0D0D0D0D-0D0D-0D0D-0D0D-0D0D0D0D0D0D");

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
        CaseC01();
        CaseC02();
        CaseC03();
        CaseC04();
        CaseC05();
        CaseC06();
        CaseC07();
        CaseC09();
        CaseC10();
        CaseC12();
        CaseC15();
        Write(outputDirectory);
        return failures;
    }

    private static IncomeCommit Commit(ulong seq, long cumulative, uint coinId, ulong sourceEventId)
    {
        return CommitOn(Branch, seq, cumulative, coinId, new CoinOrigin(sourceEventId, 0u));
    }

    private static IncomeCommit CommitOn(Guid branch, ulong seq, long cumulative, uint coinId,
        CoinOrigin origin)
    {
        IncomeCommit commit = new IncomeCommit();
        commit.BranchId = branch;
        commit.CommitSeq = seq;
        commit.CumulativeEarned = cumulative;
        commit.CoinId = coinId;
        commit.SourceEventId = origin.SourceEventId;
        commit.Ordinal = origin.Ordinal;
        commit.ContentHash = (uint)(0x1000UL + seq + origin.Ordinal);
        commit.CollectorSlot = 1;
        return commit;
    }

    // ---------------------------------------------------------------
    // R3-C01: a Ledger that already covers a grant, then the grant itself.
    // The frozen path dedups by grant id, so a grant the snapshot already paid
    // for is credited a second time (P1-01: cumulative income double pay).
    // ---------------------------------------------------------------
    private static void CaseC01()
    {
        LegacyCIncome.Ledger legacy = new LegacyCIncome.Ledger();
        legacy.HandleCoinLedger(1u, 10L);      // snapshot: cumulative 10
        legacy.ApplyCoinGrant(1u, 1u, 10);     // the grant that produced it
        bool legacyDoubleCredit = legacy.wallet == 20L && legacy.walletWrites == 2;

        WalletApplication wallet = new WalletApplication();
        wallet.Reset(Participant, Branch);
        IncomeApplyResult snapshot = IncomeApplicator.Apply(wallet, Commit(1UL, 10L, 7u, 1UL), true);
        IncomeApplyResult lateGrant = IncomeApplicator.Apply(wallet, Commit(1UL, 10L, 7u, 1UL), true);
        bool newSingleCredit = snapshot.Outcome == IncomeOutcome.Applied && snapshot.Delta == 10L
            && lateGrant.Outcome == IncomeOutcome.Covered && lateGrant.Delta == 0L
            && wallet.InMemoryAppliedEarned == 10L;

        Case("R3-C01", "cumulative-commit",
            "ledger covers grant 1 (cumulative 10) then grant 1 arrives: wallet=" + legacy.wallet
                + " writes=" + legacy.walletWrites + " (double credit)",
            legacyDoubleCredit,
            "snapshot=" + IncomeOutcome.Name(snapshot.Outcome) + " +" + snapshot.Delta
                + "; late grant=" + IncomeOutcome.Name(lateGrant.Outcome) + " +" + lateGrant.Delta
                + "; wallet watermark=" + wallet.InMemoryAppliedEarned,
            newSingleCredit);
    }

    // ---------------------------------------------------------------
    // R3-C02: the frozen dedup set is bounded, so a replay after the bound is
    // credited again.  The commit number replaces the set as the authority.
    // ---------------------------------------------------------------
    private static void CaseC02()
    {
        LegacyCIncome.Ledger legacy = new LegacyCIncome.Ledger();
        for (int i = 1; i <= 257; i++) legacy.ApplyCoinGrant((uint)i, 1u, 1);
        long afterFirstPass = legacy.wallet;
        legacy.ApplyCoinGrant(1u, 1u, 1);   // replay of the evicted id 1
        bool legacyBoundaryRecredit = legacy.wallet == afterFirstPass + 1 && legacy.walletWrites == 258;

        WalletApplication wallet = new WalletApplication();
        wallet.Reset(Participant, Branch);
        for (int i = 1; i <= 257; i++)
            IncomeApplicator.Apply(wallet, Commit((ulong)i, (long)i, (uint)i, (ulong)i), true);
        long watermark = wallet.InMemoryAppliedEarned;
        // Replay the *first* commit: it is below the applied commit, so it can
        // never credit again no matter how many commits have been seen.
        IncomeApplyResult replay = IncomeApplicator.Apply(wallet, Commit(1UL, 1L, 1u, 1UL), true);
        bool newNoRecredit = replay.Outcome == IncomeOutcome.Covered && replay.Delta == 0L
            && wallet.InMemoryAppliedEarned == watermark && watermark == 257L;

        Case("R3-C02", "bounded-history-replay",
            "257 grants then replay of evicted id 1: wallet " + afterFirstPass + "->" + legacy.wallet
                + " (boundary replay re-credited)",
            legacyBoundaryRecredit,
            "watermark after 257 commits=" + watermark + "; replay of commit 1="
                + IncomeOutcome.Name(replay.Outcome) + " +" + replay.Delta + " (no recredit)",
            newNoRecredit);
    }

    // ---------------------------------------------------------------
    // R3-C03: per-receiver acknowledgement.  The frozen ACK carries only a
    // grant id, so one member's ACK closes every member's delivery (P1-03).
    // ---------------------------------------------------------------
    private static void CaseC03()
    {
        LegacyCIncome.Ledger legacy = new LegacyCIncome.Ledger();
        legacy.pendingGrantRetry[42u] = 1f;   // B, C and D all await grant 42
        legacy.HandleCoinGrantAck(42u);
        bool legacyAckClosesEveryone = legacy.pendingGrantRetry.Count == 0;

        PendingIncomeDelivery[] deliveries = new PendingIncomeDelivery[3];
        for (int i = 0; i < deliveries.Length; i++)
            deliveries[i] = new PendingIncomeDelivery(42UL, 10L, 7u, 1);
        // Only receiver 1 (B) acknowledged.
        deliveries[0].State = DeliveryState.Durable;
        int openAfterOneAck = 0;
        for (int i = 0; i < deliveries.Length; i++)
            if (deliveries[i].State != DeliveryState.Durable) openAfterOneAck++;
        // A disconnect must not be mistaken for an acknowledgement either.
        deliveries[1].State = DeliveryState.Disconnected;
        int stillOwed = 0;
        for (int i = 0; i < deliveries.Length; i++)
            if (deliveries[i].State != DeliveryState.Durable) stillOwed++;
        bool newPerReceiver = openAfterOneAck == 2 && stillOwed == 2;

        Case("R3-C03", "per-receiver-ack",
            "one ack for grant 42 cleared " + (3 - legacy.pendingGrantRetry.Count)
                + " of 3 receivers' pending entries",
            legacyAckClosesEveryone,
            "after B's ack open=" + openAfterOneAck + "; after C disconnects still owed=" + stillOwed,
            newPerReceiver);
    }

    // ---------------------------------------------------------------
    // R3-C04: a grant that arrives before the player/baseline exists must not
    // advance the watermark, and must be applied once readiness arrives.
    // ---------------------------------------------------------------
    private static void CaseC04()
    {
        LegacyCIncome.Ledger legacy = new LegacyCIncome.Ledger();
        // The frozen path has no readiness concept: ApplyCoinGrant touches the
        // wallet unconditionally.
        legacy.ApplyCoinGrant(1u, 1u, 10);
        bool legacyCreditsWithoutPlayer = legacy.wallet == 10L;

        WalletApplication wallet = new WalletApplication();
        wallet.Reset(Participant, Branch);
        IncomeApplyResult notReady = IncomeApplicator.Apply(wallet, Commit(1UL, 10L, 7u, 1UL), false);
        bool heldBack = notReady.Outcome == IncomeOutcome.PendingNotReady && notReady.Delta == 0L
            && wallet.InMemoryAppliedCommit == 0UL && wallet.InMemoryAppliedEarned == 0L;
        IncomeApplyResult afterReady = IncomeApplicator.Apply(wallet, Commit(1UL, 10L, 7u, 1UL), true);
        bool appliedOnce = afterReady.Outcome == IncomeOutcome.Applied && afterReady.Delta == 10L;

        Case("R3-C04", "readiness-gate",
            "frozen ApplyCoinGrant credits " + legacy.wallet + " with no player and no baseline",
            legacyCreditsWithoutPlayer,
            "not-ready=" + IncomeOutcome.Name(notReady.Outcome) + " delta=" + notReady.Delta
                + " watermark held=" + heldBack + "; after ready=" + IncomeOutcome.Name(afterReady.Outcome)
                + " +" + afterReady.Delta,
            heldBack && appliedOnce);
    }

    // ---------------------------------------------------------------
    // R3-C05: a claim whose receipt was lost.  The frozen handler answers only
    // by granting, so a duplicate claim for a collected coin returns nothing and
    // the claimant's latch never clears.
    // ---------------------------------------------------------------
    private static void CaseC05()
    {
        LegacyCIncome.WorldCoins legacy = new LegacyCIncome.WorldCoins();
        legacy.Spawn(9u);
        string receipt;
        bool firstClaim = legacy.Claim(9u, out receipt);
        legacy.Collect(9u);
        string secondReceipt;
        bool secondClaim = legacy.Claim(9u, out secondReceipt);
        bool legacyNoReceipt = firstClaim && !secondClaim && secondReceipt == null;

        CoinClaimRegistry registry = new CoinClaimRegistry();
        CoinClaimResult paid = new CoinClaimResult();
        paid.ClaimId = 77u;
        paid.CoinId = 9u;
        paid.Outcome = CoinClaimOutcome.Accepted;
        paid.ResultRevision = 3u;
        paid.Amount = 1L;
        paid.CommitSeq = 4UL;
        paid.SourceEventId = 11UL;
        CoinClaimResult answer;
        bool duplicateFlag;
        bool firstRecorded = registry.RecordOrAnswer(paid, out answer, out duplicateFlag);
        // The receipt was lost, so the claimant repeats claim id 77.  It must be
        // answered from the record - not executed twice, and not left silent.
        bool replayed = !registry.RecordOrAnswer(paid, out answer, out duplicateFlag) && duplicateFlag
            && answer.Outcome == CoinClaimOutcome.Accepted && answer.ResultRevision == 3u;

        CoinClaimTransaction txn = new CoinClaimTransaction();
        txn.ClaimId = 77u;
        txn.CoinId = 9u;
        txn.State = CoinClaimTransaction.Open;
        txn.Latched = true;
        bool retryScheduled = txn.TryScheduleRetry(1.0f, 0.25f, 3);
        bool resolved = txn.ApplyResult(answer);
        bool latchCleared = resolved && txn.State == CoinClaimTransaction.Collected && !txn.Latched;
        // A repeat naming a different coin is a conflict, never a second payment.
        CoinClaimResult mismatch = paid;
        mismatch.CoinId = 10u;
        bool conflictRefused = !registry.RecordOrAnswer(mismatch, out answer, out duplicateFlag)
            && registry.Conflicts == 1 && registry.Count == 1;
        // Spending all attempts is a visible state, and the latch stays: the
        // native pickup must not become a local mint.
        CoinClaimTransaction starved = new CoinClaimTransaction();
        starved.ClaimId = 78u;
        starved.CoinId = 12u;
        starved.Latched = true;
        bool exhausted = !starved.TryScheduleRetry(1f, 0.25f, 0)
            && starved.State == CoinClaimTransaction.Expired && starved.Latched;

        bool newClaimLifecycle = firstRecorded && replayed && latchCleared && conflictRefused
            && exhausted;
        Case("R3-C05", "claim-transaction",
            "duplicate claim for a collected coin returns receipt="
                + (secondReceipt == null ? "null" : secondReceipt) + " (latch can never clear)",
            legacyNoReceipt,
            "duplicate claim id 77 answered with " + CoinClaimOutcome.Name(answer.Outcome)
                + " rev=" + answer.ResultRevision + " (" + registry.Describe() + "); latch cleared="
                + latchCleared + "; starved attempts=" + starved.Attempts + " state="
                + starved.State + " latched=" + starved.Latched + "; retried=" + retryScheduled,
            newClaimLifecycle);
    }

    // ---------------------------------------------------------------
    // R3-C06: a late Spawn must not revive a coin the host already collected.
    // The frozen dictionary drops the coin on collection, so the next spawn
    // re-creates a replica.
    // ---------------------------------------------------------------
    private static void CaseC06()
    {
        LegacyCIncome.WorldCoins legacy = new LegacyCIncome.WorldCoins();
        legacy.Spawn(5u);
        legacy.Collect(5u);
        legacy.Spawn(5u);
        bool legacyResurrects = legacy.coins.ContainsKey(5u) && legacy.replicasCreated == 2;

        CoinTerminalLedger terminals = new CoinTerminalLedger();
        terminals.MarkGrounded(5u, 1u);
        bool collected = terminals.MarkTerminal(5u, CoinTerminalState.Collected, 1UL);
        bool lateTerminalRejected = !terminals.MarkTerminal(5u, CoinTerminalState.Expired, 2UL);
        byte state;
        uint revision;
        bool staysCollected = terminals.TryGet(5u, out state, out revision)
            && state == CoinTerminalState.Collected && terminals.IsTerminal(5u);
        // Compaction is only allowed behind a cut, and only for records the cut
        // actually covers.  With no cut at all nothing may leave the ledger.
        int compactedWithoutCut = terminals.CompactBehindCut(0u);
        bool keptWithoutCut = terminals.IsTerminal(5u);
        // A cut that does cover the record (an installed baseline carries it) is
        // the one case where the record may go.
        int compactedBehindCut = terminals.CompactBehindCut(revision);
        bool droppedBehindCut = !terminals.IsTerminal(5u) && compactedBehindCut == 1;
        bool newFirstWins = collected && lateTerminalRejected && staysCollected
            && compactedWithoutCut == 0 && keptWithoutCut && droppedBehindCut;

        Case("R3-C06", "coin-terminal-first-wins",
            "collected coin 5 then a late spawn: replicas=" + legacy.replicasCreated
                + " present=" + legacy.coins.ContainsKey(5u) + " (revived)",
            legacyResurrects,
            "collected=" + collected + " late terminal rejected=" + lateTerminalRejected
                + " state=" + CoinTerminalState.Name(state) + " compacted-without-cut="
                + compactedWithoutCut + " kept=" + keptWithoutCut + " dropped-behind-cut="
                + compactedBehindCut + " (" + terminals.Describe() + ")",
            newFirstWins);
    }

    // ---------------------------------------------------------------
    // R3-C07: two origins announcing the same source event must mint once, and
    // a client-claimed value must not become the authoritative amount.
    // ---------------------------------------------------------------
    private static void CaseC07()
    {
        LegacyCIncome.Ledger legacy = new LegacyCIncome.Ledger();
        // The frozen path has no source identity: two announces of the same
        // native coin each mint a world coin and each can be collected.
        legacy.ApplyCoinGrant(1u, 1u, 5);
        legacy.ApplyCoinGrant(2u, 1u, 5);
        bool legacyDoubleMint = legacy.wallet == 10L;

        IncomeLedger ledger = new IncomeLedger();
        ledger.Reset(Branch);
        long joinBaseline;
        ulong joinCommit;
        ledger.AuthorizeJoiner(Participant, out joinBaseline, out joinCommit);
        ledger.AuthorizeJoiner(Participant2, out joinBaseline, out joinCommit);
        CoinOrigin origin = new CoinOrigin(11UL, 1u);
        IncomeCommit commit;
        bool first = ledger.TryCommit(5L, 7u, 1, origin, 0xAAu, out commit);
        // Origin B reports the same native event: same business key, so the
        // answer is the commit that already paid it, and no second mint.
        IncomeCommit prior = new IncomeCommit();
        bool duplicateRejected = !ledger.TryCommit(5L, 7u, 1, origin, 0xAAu, out commit);
        bool answered = duplicateRejected && ledger.TryGetSourceCommit(origin, out prior)
            && prior.CommitSeq == 1UL && ledger.DuplicateSourceEvents == 1;
        // A repeat that changes the reported value is a conflict, not a mint.
        bool valueChangeRejected = !ledger.TryCommit(50L, 7u, 1, origin, 0xABu, out commit)
            && ledger.SourceConflicts == 1;
        // A second coin from the same source event is a different ordinal and
        // must still be mintable.
        bool secondOrdinalMints = ledger.TryCommit(3L, 8u, 1, new CoinOrigin(11UL, 2u), 0xACu, out commit)
            && commit.CumulativeEarned == 8L;
        bool newSingleMint = first && answered && valueChangeRejected && secondOrdinalMints
            && ledger.TotalCommitted == 8L && ledger.CommitsPublished == 2L;

        Case("R3-C07", "source-identity",
            "two origins announcing the same source each credit: wallet=" + legacy.wallet
                + " (double mint)",
            legacyDoubleMint,
            "first commit=" + first + " duplicate answered from commit=" + prior.CommitSeq
                + " conflicts=" + ledger.SourceConflicts + " second ordinal minted="
                + secondOrdinalMints + " total=" + ledger.TotalCommitted + " published="
                + ledger.CommitsPublished,
            newSingleMint);
    }

    // ---------------------------------------------------------------
    // R3-C09: the durable watermark must never lead the file.  The frozen path
    // has no durability layer at all, so its acknowledgement cannot lag.
    // ---------------------------------------------------------------
    private static void CaseC09()
    {
        LegacyCIncome.Ledger legacy = new LegacyCIncome.Ledger();
        legacy.ApplyCoinGrant(1u, 1u, 10);
        bool legacyAckLeadsFile = legacy.walletWrites == 1 && legacy.appliedEarned == 10L;

        WalletApplication wallet = new WalletApplication();
        wallet.Reset(Participant, Branch);
        IncomeApplyResult applied = IncomeApplicator.Apply(wallet, Commit(1UL, 10L, 7u, 1UL), true);
        long durableBefore = wallet.DurableAppliedEarned;
        bool ackNotYetDurable = applied.NeedsPersist && wallet.Persist == PersistState.Dirty
            && durableBefore == 0L && wallet.OutstandingDurableDelta == 10L;
        // A duplicate while dirty must retry the journal, not credit again.
        IncomeApplyResult duplicateWhileDirty = IncomeApplicator.Apply(wallet, Commit(1UL, 10L, 7u, 1UL), true);
        bool duplicateRetriesPersist = duplicateWhileDirty.Outcome == IncomeOutcome.Covered
            && duplicateWhileDirty.Delta == 0L && duplicateWhileDirty.NeedsPersist;
        wallet.MarkPersistStarted();
        wallet.MarkPersistCompleted(1UL, 10L);
        bool durableAfterWrite = wallet.DurableAppliedEarned == 10L && wallet.Persist == PersistState.Clean
            && wallet.OutstandingDurableDelta == 0L;

        Case("R3-C09", "durable-watermark",
            "frozen path credits and is immediately 'applied' (writes=" + legacy.walletWrites
                + " applied=" + legacy.appliedEarned + "): no watermark can lag a file",
            legacyAckLeadsFile,
            "after apply: durable=" + durableBefore + " dirty=" + ackNotYetDurable
                + "; duplicate while dirty retries persist=" + duplicateRetriesPersist
                + "; after write durable=" + wallet.DurableAppliedEarned,
            ackNotYetDurable && duplicateRetriesPersist && durableAfterWrite);
    }

    // ---------------------------------------------------------------
    // R3-C10: a newer generation carrying a lower cumulative.  The frozen path
    // adopts any new generation's value unconditionally, silently lowering the
    // watermark so the difference can be credited again.
    // ---------------------------------------------------------------
    private static void CaseC10()
    {
        LegacyCIncome.Ledger legacy = new LegacyCIncome.Ledger();
        legacy.ApplyCoinGrant(1u, 1u, 10);
        legacy.HandleCoinLedger(2u, 4L);        // newer generation, lower value
        bool legacyAdoptsRegression = legacy.appliedEarned == 4L && legacy.incomeGeneration == 2u;
        legacy.ApplyCoinGrant(2u, 2u, 6);
        bool legacyRecredits = legacy.wallet == 16L;

        WalletApplication wallet = new WalletApplication();
        wallet.Reset(Participant, Branch);
        IncomeApplicator.Apply(wallet, Commit(1UL, 10L, 7u, 1UL), true);
        IncomeApplyResult regression = IncomeApplicator.Apply(wallet, Commit(2UL, 4L, 7u, 2UL), true);
        bool newRejectsRegression = regression.Outcome == IncomeOutcome.RecoverRequired
            && wallet.InMemoryAppliedEarned == 10L && regression.Delta == 0L;
        // The branch is a namespace, not a hint: a commit from another branch is
        // never adopted into this wallet, however large its cumulative.
        IncomeApplyResult otherBranch = IncomeApplicator.Apply(wallet,
            CommitOn(Branch2, 2UL, 40L, 7u, new CoinOrigin(3UL, 0u)), true);
        bool branchIsNamespace = otherBranch.Outcome == IncomeOutcome.StaleBranch
            && otherBranch.Delta == 0L && wallet.InMemoryAppliedEarned == 10L;

        Case("R3-C10", "authority-regression",
            "newer generation with cumulative 4 adopted over 10, then +6 credited: wallet="
                + legacy.wallet + " (regression destroys money)",
            legacyAdoptsRegression && legacyRecredits,
            "regression=" + IncomeOutcome.Name(regression.Outcome) + " watermark kept="
                + wallet.InMemoryAppliedEarned + "; other branch="
                + IncomeOutcome.Name(otherBranch.Outcome) + " (" + otherBranch.Reason + ")",
            newRejectsRegression && branchIsNamespace);
    }

    // ---------------------------------------------------------------
    // R3-C12: the original C-T1/T2/T3 chain still holds - one real reward of 10
    // credits every authorized participant exactly once, non-team currency is
    // excluded, and spending is a native personal change that does not move the
    // income watermark.
    // ---------------------------------------------------------------
    private static void CaseC12()
    {
        IncomeLedger ledger = new IncomeLedger();
        ledger.Reset(Branch);
        long joinBaseline;
        ulong joinCommit;
        bool a = ledger.AuthorizeJoiner(Participant, out joinBaseline, out joinCommit);
        bool b = ledger.AuthorizeJoiner(Participant2, out joinBaseline, out joinCommit);
        IncomeCommit commit;
        bool committed = ledger.TryCommit(10L, 1u, 1, new CoinOrigin(ledger.NextSourceEvent(), 0u),
            0xCCu, out commit);

        WalletApplication host = new WalletApplication();
        host.Reset(Participant, Branch);
        WalletApplication guest = new WalletApplication();
        guest.Reset(Participant2, Branch);
        IncomeApplyResult hostApply = IncomeApplicator.Apply(host, commit, true);
        IncomeApplyResult guestApply = IncomeApplicator.Apply(guest, commit, true);
        // A native spend does not touch the income watermark: the next commit
        // still credits only the new delta.
        IncomeCommit second;
        ledger.TryCommit(5L, 2u, 2, new CoinOrigin(ledger.NextSourceEvent(), 0u), 0xCDu, out second);
        IncomeApplyResult hostSecond = IncomeApplicator.Apply(host, second, true);
        bool exact = hostApply.Delta == 10L && guestApply.Delta == 10L && hostSecond.Delta == 5L
            && host.InMemoryAppliedEarned == 15L && guest.InMemoryAppliedEarned == 10L;
        // Meta currency never enters the ledger.
        bool metaExcluded = ledger.TotalCommitted == 15L;

        Case("R3-C12", "preserved-C-T1-T3",
            "frozen path also credits both participants per grant (no counterexample here; "
                + "kept as a regression guard for the C-T1/T2/T3 chain)",
            true,
            "authorize=" + a + "/" + b + " commit=" + committed + " host +" + hostApply.Delta
                + " guest +" + guestApply.Delta + " second commit +" + hostSecond.Delta
                + " totals host=" + host.InMemoryAppliedEarned + " guest=" + guest.InMemoryAppliedEarned
                + " metaExcluded=" + metaExcluded,
            exact && metaExcluded);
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
        if (File.Exists(path)) File.Delete(path);
        File.Move(path + ".pending", path);
    }

    // ---------------------------------------------------------------
    // R3-C15: 纯逻辑夹具（P0-3 遗留①）。无需宿主/套接字/真实金币，只断言两件事：
    //   (a) claim id 的命名空间：两个 slot 各自从 1 开始计数时**永不碰撞**（旧实现就是
    //       在这里出事的：两台客户端都数出 1,2,3…，宿主只有一个 uint 登记表，于是本该给甲的
    //       回答投给了乙，乙永远等不到答案 —— 实测 31/8447 成功、单对重复 472 次）；
    //   (b) mismatch 是**终态**：答案指向另一枚币时事务必须结束、解锁、且不能再被重试排程
    //       （旧实现只 `return false`，事务留在 Open 且继续排程 ⇒ 无限重试）。
    // 两侧都用**产品自己的**算术（`CoinClaimIdNamespace` 与 `CoinClaimTransaction`），
    // 所以夹具与产品不可能各说各话。
    // ---------------------------------------------------------------
    private static void CaseC15()
    {
        // ---- (a) 命名空间 ----
        // 旧实现：每个进程独立计数，id = counter（无 slot 前缀）。
        System.Collections.Generic.HashSet<uint> legacyIds = new System.Collections.Generic.HashSet<uint>();
        bool legacyCollides = false;
        for (byte slot = 0; slot < 4; slot++)
            for (uint counter = 1; counter <= 4096; counter++)
                if (!legacyIds.Add(counter)) legacyCollides = true;

        // 新实现：slot 进高 8 位，counter 占低 24 位。
        System.Collections.Generic.HashSet<uint> newIds = new System.Collections.Generic.HashSet<uint>();
        bool roundTrips = true;
        bool zeroNeverIssued = true;
        bool allDistinct = true;
        byte[] slots = new byte[] { 0, 1, 2, 3, 255 };
        for (int i = 0; i < slots.Length; i++)
        {
            for (uint counter = 1; counter <= 4096; counter++)
            {
                uint id = CoinClaimIdNamespace.Compose(slots[i], counter);
                if (!newIds.Add(id)) allDistinct = false;
                if (CoinClaimIdNamespace.SlotOf(id) != slots[i]) roundTrips = false;
                if (CoinClaimIdNamespace.CounterOf(id) != counter) roundTrips = false;
            }
            if (CoinClaimIdNamespace.Compose(slots[i], 0u) == 0u) zeroNeverIssued = false;
            if (CoinClaimIdNamespace.Compose(slots[i], 0u) != CoinClaimIdNamespace.Compose(slots[i], 1u))
                zeroNeverIssued = false;
        }
        // 同 counter、不同 slot 必须给出不同 id（这正是宿主登记表的去重依据）。
        bool sameCounterDistinct = true;
        for (uint counter = 1; counter <= 4096; counter++)
        {
            uint first = CoinClaimIdNamespace.Compose(0, counter);
            for (int i = 1; i < slots.Length; i++)
                if (CoinClaimIdNamespace.Compose(slots[i], counter) == first) sameCounterDistinct = false;
        }

        // ---- (b) mismatch 终态 ----
        CoinClaimResult answer = new CoinClaimResult();
        answer.ClaimId = CoinClaimIdNamespace.Compose(1, 7u);
        answer.CoinId = 10u;                 // 答案说的是另一枚币
        answer.Outcome = CoinClaimOutcome.Accepted;
        answer.ResultRevision = 5u;

        CoinClaimTransaction txn = new CoinClaimTransaction();
        txn.ClaimId = answer.ClaimId;
        txn.CoinId = 9u;                     // 本事务要的是 9 号币
        txn.State = CoinClaimTransaction.Open;
        txn.Latched = true;
        bool refused = !txn.ApplyResult(answer);
        bool terminal = refused && txn.State == CoinClaimTransaction.Mismatched && !txn.Latched;
        bool terminalStopsRetry = !txn.TryScheduleRetry(1f, 0.25f, 8) && txn.Attempts == 0;

        // 旧行为模型（P0-3 之前的 `ApplyResult` 体）：不认的答案只 `return false`，状态留在 Open。
        CoinClaimTransaction legacyTxn = new CoinClaimTransaction();
        legacyTxn.ClaimId = answer.ClaimId;
        legacyTxn.CoinId = 9u;
        legacyTxn.State = CoinClaimTransaction.Open;
        legacyTxn.Latched = true;
        bool legacyRefused = legacyTxn.ClaimId != answer.ClaimId || legacyTxn.CoinId != answer.CoinId;
        bool legacyStillOpen = legacyTxn.State == CoinClaimTransaction.Open;
        bool legacyRetriesForever = legacyTxn.TryScheduleRetry(1f, 0.25f, 8) && legacyTxn.Attempts == 1;

        // 别的 claim id 的答案必须**不动**本事务（否则一个广播答案会误杀无关事务）。
        CoinClaimResult foreign = answer;
        foreign.ClaimId = CoinClaimIdNamespace.Compose(2, 9u);
        CoinClaimTransaction untouched = new CoinClaimTransaction();
        untouched.ClaimId = CoinClaimIdNamespace.Compose(1, 7u);
        untouched.CoinId = 9u;
        untouched.State = CoinClaimTransaction.Open;
        bool foreignIgnored = !untouched.ApplyResult(foreign)
            && untouched.State == CoinClaimTransaction.Open;

        Case("R3-C15", "claim-id-namespace",
            "both processes mint 1,2,3... into one host registry: collision=" + legacyCollides
                + " (answer meant for one client delivered to the other, which retries forever="
                + legacyRetriesForever + ")",
            legacyCollides && legacyRefused && legacyStillOpen && legacyRetriesForever,
            "slots=" + slots.Length + " counters=4096 distinct=" + allDistinct + " roundTrip=" + roundTrips
                + " sameCounterDistinct=" + sameCounterDistinct + " zeroNeverIssued=" + zeroNeverIssued
                + " (" + newIds.Count + " ids); mismatch refused=" + refused + " state=" + txn.State
                + " latched=" + txn.Latched + " retryRefused=" + terminalStopsRetry
                + "; foreign answer ignored=" + foreignIgnored,
            allDistinct && roundTrips && sameCounterDistinct && zeroNeverIssued
                && terminal && terminalStopsRetry && foreignIgnored);
    }

}
