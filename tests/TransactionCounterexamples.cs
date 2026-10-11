using System;

// Game-free counterexamples for the Blank transaction ledger (review action 2:
// "同请求重发100次主机只执行1次", interleaved events, uint wrap, lost first
// packet, full queue, reconnected generation).  The ledger itself lives in the
// product (src/EtgMultiplayerBlankLedger.cs) and is UnityEngine-free, so these
// rules can be verified as plain .NET code and again inside the smoke suite.
public static class TransactionCounterexamples
{
    public static void Run(Action<string, bool> check)
    {
        if (check == null) return;

        // ---- 100 retransmissions of one request execute once ----
        EtgMultiplayer.TransactionLedger ledger = new EtgMultiplayer.TransactionLedger();
        check("blank txn: a first request is new", ledger.IsNew(1u));
        ledger.Admit(1u, EtgMultiplayer.TransactionLedger.Accepted);
        int executed = 0;
        for (int i = 0; i < 100; i++)
        {
            if (ledger.IsNew(1u)) { executed++; ledger.Admit(1u, EtgMultiplayer.TransactionLedger.Accepted); }
        }
        check("blank txn: 100 retransmissions of one request never re-execute", executed == 0);
        check("blank txn: the retransmission still answers with the accepted status",
            ledger.StatusOf(1u) == EtgMultiplayer.TransactionLedger.Accepted);
        ledger.Update(1u, EtgMultiplayer.TransactionLedger.Executed);
        check("blank txn: the retransmission after execution answers executed",
            ledger.StatusOf(1u) == EtgMultiplayer.TransactionLedger.Executed);
        check("blank txn: a genuinely new request is still accepted", ledger.IsNew(2u));
        ledger.Admit(2u, EtgMultiplayer.TransactionLedger.Accepted);
        check("blank txn: the ledger tracks both transactions", ledger.Count == 2);

        // ---- 17 interleaved events, then a late retransmission of the first ----
        EtgMultiplayer.TransactionLedger window = new EtgMultiplayer.TransactionLedger();
        for (uint txn = 100; txn < 117; txn++) window.Admit(txn, EtgMultiplayer.TransactionLedger.Executed);
        check("blank txn: the first of 17 events is still recognised as a duplicate",
            !window.IsNew(100u) && window.Contains(100u));
        check("blank txn: the 17th event's late copy is a duplicate, not a new event",
            !window.IsNew(116u) && window.Contains(116u));

        // ---- uint wrap-around ----
        EtgMultiplayer.TransactionLedger wrap = new EtgMultiplayer.TransactionLedger();
        wrap.Admit(0xFFFFFFFEu, EtgMultiplayer.TransactionLedger.Executed);
        wrap.Admit(0xFFFFFFFFu, EtgMultiplayer.TransactionLedger.Executed);
        check("blank txn: the wrapped id 0 is newer than 0xFFFFFFFF", wrap.IsNew(0u));
        wrap.Admit(0u, EtgMultiplayer.TransactionLedger.Accepted);
        check("blank txn: a pre-wrap id is not newer", !wrap.IsNew(0xFFFFFFFDu));
        check("blank txn: the pre-wrap id is outside the window and reports unknown",
            wrap.StatusOf(0xFFFFFFFDu) == EtgMultiplayer.TransactionLedger.Unknown);

        // ---- a rejected (queue full) request must not consume the id ----
        EtgMultiplayer.TransactionLedger busy = new EtgMultiplayer.TransactionLedger();
        busy.Admit(7u, EtgMultiplayer.TransactionLedger.Accepted);
        // The host refuses to admit txn 8 while the queue is full: no Admit call.
        check("blank txn: a queue-full rejection leaves the retry admissible", busy.IsNew(8u));
        busy.Admit(8u, EtgMultiplayer.TransactionLedger.Accepted);
        check("blank txn: the retry after admission is registered once", !busy.IsNew(8u));

        // ---- reconnect: a cleared ledger accepts id 1 from the new connection ----
        EtgMultiplayer.TransactionLedger generation = new EtgMultiplayer.TransactionLedger();
        generation.Admit(900u, EtgMultiplayer.TransactionLedger.Executed);
        check("blank txn: before the reconnect, an old id is not new", !generation.IsNew(900u));
        generation.Clear();
        check("blank txn: a new connection generation accepts transaction id 1 again",
            generation.IsNew(1u));

        // ---- window bound: the 65th admit evicts only the oldest ----
        EtgMultiplayer.TransactionLedger bounded = new EtgMultiplayer.TransactionLedger();
        for (uint txn = 1; txn <= 65; txn++) bounded.Admit(txn, EtgMultiplayer.TransactionLedger.Executed);
        check("blank txn: the recent window stays bounded", bounded.Count <= EtgMultiplayer.TransactionLedger.RecentCapacity);
        check("blank txn: the newest transaction survives the bound",
            bounded.Contains(65u) && bounded.IsNew(66u));

        // ---- environment damage requests are transactions too (review P1-05) ----
        // The retry loop re-sends until the host answers, and a legal second
        // attack on the same object is a *new* transaction that must apply.
        EtgMultiplayer.TransactionLedger environment = new EtgMultiplayer.TransactionLedger();
        environment.Admit(41u, EtgMultiplayer.TransactionLedger.Accepted);
        int applied = 0;
        for (int i = 0; i < 100; i++)
            if (environment.IsNew(41u)) { applied++; environment.Admit(41u, EtgMultiplayer.TransactionLedger.Accepted); }
        check("environment txn: a retried damage request is applied once (applied=" + applied + ")", applied == 0);
        check("environment txn: a legal second attack is a new transaction", environment.IsNew(42u));
        environment.Admit(42u, EtgMultiplayer.TransactionLedger.Accepted);
        check("environment txn: both attacks are tracked", environment.Count == 2);
        // A queue-full rejection must not register the transaction: the retry
        // has to remain admissible.
        EtgMultiplayer.TransactionLedger busyEnvironment = new EtgMultiplayer.TransactionLedger();
        busyEnvironment.Admit(7u, EtgMultiplayer.TransactionLedger.Accepted);
        check("environment txn: a busy rejection leaves the retry admissible", busyEnvironment.IsNew(8u));

        // ---- tombstones survive the fixed-size cap (review P1-08) ----
        // 8193 burials: the oldest leaves the dictionary but must still reject
        // a replayed definition, or the entity would be resurrected.
        const int capacity = 8192;
        System.Collections.Generic.Dictionary<int, float> graves =
            new System.Collections.Generic.Dictionary<int, float>();
        EtgMultiplayer.TombstoneBloomFilter evicted = EtgMultiplayer.TombstoneBloomFilter.ForTombstones(capacity);
        for (int id = 0; id <= capacity; id++)
        {
            graves[id] = id;
            if (graves.Count <= capacity) continue;
            int oldest = 0;
            float oldestAt = float.MaxValue;
            foreach (System.Collections.Generic.KeyValuePair<int, float> pair in graves)
                if (pair.Value < oldestAt) { oldestAt = pair.Value; oldest = pair.Key; }
            graves.Remove(oldest);
            evicted.Add(oldest);
        }
        check("tombstone cap: the dictionary really evicted the oldest id", !graves.ContainsKey(0));
        check("tombstone cap: the evicted id is still remembered", evicted.MightContain(0));
        check("tombstone cap: a replayed definition for the oldest id is still rejected",
            graves.ContainsKey(0) || evicted.MightContain(0));
        check("tombstone cap: the remembered set is bounded (" + evicted.WordCount + " words)",
            evicted.WordCount <= (capacity * 32 + 31) / 32 + 1);
        int falsePositives = 0;
        for (int id = 1000000; id < 1100000; id++)
            if (evicted.MightContain(id)) falsePositives++;
        check("tombstone cap: false positives stay negligible (" + falsePositives + "/100000)",
            falsePositives < 1000);
        evicted.Clear();
        check("tombstone cap: a cleared filter forgets nothing it should not - new floor accepts new ids",
            !evicted.MightContain(0));

        // ---- short render history (plan 6.2/6.3, review P2-09) ----
        // Three timestamped samples per entity; velocity comes from the real
        // sample spacing, and extrapolation past the newest sample is capped.
        EtgMultiplayer.PositionSampleHistory history = new EtgMultiplayer.PositionSampleHistory();
        float hx, hy, hvx, hvy;
        check("sample history: an empty history reports no sample", !history.TrySample(1f, out hx, out hy, out hvx, out hvy));
        history.Add(0f, 0f, 1.0f, 100u);
        check("sample history: one sample returns that position with zero velocity",
            history.TrySample(1.0f, out hx, out hy, out hvx, out hvy) && hx == 0f && hvx == 0f);
        history.Add(10f, 0f, 1.1f, 101u);   // 10 units in 0.1s = 100/s
        history.Add(20f, 0f, 1.2f, 102u);
        check("sample history: keeps at most three samples",
            history.Count == 3);
        check("sample history: the newest sample is used as the anchor",
            history.TrySample(1.2f, out hx, out hy, out hvx, out hvy) && hx == 20f);
        check("sample history: velocity comes from the real 100ms spacing, not a fixed 50ms",
            history.TrySample(1.2f, out hx, out hy, out hvx, out hvy) && Math.Abs(hvx - 100f) < 0.01f);
        check("sample history: extrapolation past the newest sample is capped at 250ms",
            history.TrySample(10f, out hx, out hy, out hvx, out hvy) && Math.Abs(hx - 45f) < 0.01f);
        history.Add(1f, 1f, 1.0f, 90u);     // older sequence: ignored
        check("sample history: an out-of-order sample never enters the history",
            history.TrySample(1.2f, out hx, out hy, out hvx, out hvy) && hx == 20f);
        history.Clear();
        check("sample history: a cleared history reports no sample", !history.TrySample(1f, out hx, out hy, out hvx, out hvy));
        check("arrival age: empty history reports no sample", !history.TrySampleFromAge(0.1f, out hx, out hy, out hvx, out hvy));
        history.Add(-1f, 0f, 49.9f, 0u);
        history.Add(0f, 0f, 50f, 1u);
        history.Add(1f, 0f, 50.1f, 2u);
        check("arrival age: future source anchor does not suppress prediction",
            history.TrySampleFromAge(0.05f, out hx, out hy, out hvx, out hvy)
            && Math.Abs(hx - 1.5f) < 0.001f && Math.Abs(hvx - 10f) < 0.001f);
        check("arrival age: 250ms bound survives a large age",
            history.TrySampleFromAge(float.MaxValue, out hx, out hy, out hvx, out hvy) && Math.Abs(hx - 3.5f) < 0.001f);
        check("arrival age: negative age never predicts backward",
            history.TrySampleFromAge(-1f, out hx, out hy, out hvx, out hvy) && hx == 1f);
        check("arrival age: invalid age cannot produce a nonfinite pose",
            history.TrySampleFromAge(float.NaN, out hx, out hy, out hvx, out hvy) && hx == 1f
            && history.TrySampleFromAge(float.PositiveInfinity, out hx, out hy, out hvx, out hvy) && hx == 1f);
        check("arrival age: stale sequence still rejected", !history.Add(99f, 0f, 51f, 1u));
        history.Add(2f, 0f, 70f, 2u);
        check("arrival age: revision keeps source interval and confirmed two-segment velocity",
            history.TrySampleFromAge(0f, out hx, out hy, out hvx, out hvy) && hx == 2f && Math.Abs(hvx - 15f) < 0.001f);
        history.Clear();
        check("arrival age: reset discards position and velocity",
            !history.TrySampleFromAge(0.1f, out hx, out hy, out hvx, out hvy) && hx == 0f && hvx == 0f);
        history.Add(-0.3f, 0f, 9.95f, 0u);
        history.Add(0f, 0f, 10f, 1u);
        history.Add(20f, 0f, 10.05f, 2u);
        check("arrival age: a large discontinuity does not become extrapolation velocity",
            history.TrySampleFromAge(0.1f, out hx, out hy, out hvx, out hvy) && hx == 20f && hvx == 0f);
        history.Add(20.3f, 0f, 10.1f, 3u);
        check("arrival age: the older blended segment cannot retain teleport velocity",
            history.TrySampleFromAge(0.1f, out hx, out hy, out hvx, out hvy) && hx == 20.3f && hvx == 0f);
        history.Add(20.6f, 0f, 10.15f, 4u);
        check("arrival age: prediction resumes after two continuous segments",
            history.TrySampleFromAge(0.1f, out hx, out hy, out hvx, out hvy) && Math.Abs(hx - 21.2f) < .001f);
        history.Clear();
        history.Add(-1f, 0f, 19.95f, 0u);
        history.Add(0f, 0f, 20f, 1u);
        history.Add(1f, 0f, 20.05f, 2u);
        history.Add(20f, 0f, 30f, 2u);
        check("arrival age: a same-sample revision also checks discontinuity",
            history.TrySampleFromAge(0.1f, out hx, out hy, out hvx, out hvy) && hx == 20f && hvx == 0f);
        history.Clear();
        history.Add(-6f, -6f, 29.9f, 0u);
        history.Add(0f, 0f, 30f, 1u);
        history.Add(6f, 6f, 30.1f, 2u);
        check("arrival age: discontinuity threshold uses both axes",
            history.TrySampleFromAge(0.1f, out hx, out hy, out hvx, out hvy) && hx == 6f && hy == 6f && hvx == 0f && hvy == 0f);
        history.Clear();
        history.Add(-8f, 0f, 29f, 0u);
        history.Add(0f, 0f, 30f, 1u);
        history.Add(8f, 0f, 31f, 2u);
        check("arrival age: exact existing snap boundary still allows continuous motion",
            history.TrySampleFromAge(.05f, out hx, out hy, out hvx, out hvy) && Math.Abs(hx - 8.4f) < .001f);
        history.Clear();
        history.Add(0f, 0f, 60f, 1u);
        history.Add(.3f, 0f, 60.05f, 2u);
        check("arrival age: one unconfirmed velocity segment does not predict",
            history.TrySampleFromAge(.25f, out hx, out hy, out hvx, out hvy) && hx == .3f && hvx == 0f);
        check("arrival age: legacy sampler still supports two-point extrapolation",
            history.TrySample(60.1f, out hx, out hy, out hvx, out hvy) && Math.Abs(hx - .6f) < .001f);
        history.Add(4.6f, 0f, 60.1f, 3u);
        check("arrival age: sub-eight-unit correction followed by loss is not velocity",
            history.TrySampleFromAge(.25f, out hx, out hy, out hvx, out hvy) && hx == 4.6f && hvx == 0f);
        history.Add(4.9f, 0f, 60.15f, 4u);
        check("arrival age: older short correction cannot leak through blended velocity",
            history.TrySampleFromAge(.25f, out hx, out hy, out hvx, out hvy) && hx == 4.9f && hvx == 0f);
        history.Add(5.2f, 0f, 60.2f, 5u);
        check("arrival age: short correction recovers after confirmed motion",
            history.TrySampleFromAge(.25f, out hx, out hy, out hvx, out hvy) && Math.Abs(hx - 6.7f) < .001f);
        history.Add(7f, 0f, 90f, 5u);
        check("arrival age: small same-sequence revision needs velocity confirmation",
            history.TrySampleFromAge(.25f, out hx, out hy, out hvx, out hvy) && hx == 7f && hvx == 0f);
        history.Clear();
        history.Add(0f, 0f, 0f, 1u); history.Add(.3f, 0f, .05f, 2u); history.Add(0f, 0f, .1f, 3u);
        check("arrival age: sharp reversal does not continue the old direction",
            history.TrySampleFromAge(.1f, out hx, out hy, out hvx, out hvy) && hx == 0f && hvx == 0f);
        history.Clear();
        history.Add(0f, 0f, 0f, 1u); history.Add(.3f, 0f, .05f, 2u); history.Add(.3f, 0f, .1f, 3u);
        check("arrival age: stop does not extrapolate a blended residual velocity",
            history.TrySampleFromAge(.1f, out hx, out hy, out hvx, out hvy) && hx == .3f && hvx == 0f);
        history.Clear();
        history.Add(0f, 0f, 0f, 1u); history.Add(.3f, 0f, .05f, 2u); history.Add(.75f, 0f, .1f, 3u);
        check("arrival age: compatible gradual acceleration remains predictive",
            history.TrySampleFromAge(.1f, out hx, out hy, out hvx, out hvy) && Math.Abs(hx - 1.5f) < .001f);
        history.Clear();

        // ---- F2: two source samples applied in the same local frame ----
        // The old rule rejected on `sampleTime <= newestTime`, so a backlog
        // drain that applied two valid new poses in one frame silently kept
        // the older one.  With source sequences the newest pose enters the
        // history and its render time keeps the source cadence (100ms for the
        // 10Hz enemy stream), so the segment velocity stays bounded.
        EtgMultiplayer.PositionSampleHistory sameFrame = new EtgMultiplayer.PositionSampleHistory(0.1f);
        sameFrame.Add(0f, 0f, 1.00f, 1u);
        sameFrame.Add(1f, 0f, 1.05f, 2u);
        check("F2: a same-frame newer sample is admitted (the old rule dropped it)",
            sameFrame.Add(2f, 0f, 1.05f, 3u) && sameFrame.Count == 3);
        sameFrame.TrySample(1.05f, out hx, out hy, out hvx, out hvy);
        check("F2: the newest same-frame pose is the render anchor", hx == 2f);
        // The blended two-segment velocity is (2-1)/0.1 and (1-0)/0.05 mixed
        // 50/50 = 15; a zero interval would have produced 10000.
        check("F2: same-frame spacing uses the source cadence, not a zero interval",
            Math.Abs(hvx - 15f) < 0.01f);
        check("F2: a same-source retransmission replaces the sample in place instead of appending",
            sameFrame.Add(2.5f, 0f, 1.05f, 3u) && sameFrame.Count == 3);
        sameFrame.TrySample(1.05f, out hx, out hy, out hvx, out hvy);
        check("F2: the replaced revision is the one rendered", hx == 2.5f);
        check("F2: an older sequence after a wrap candidate is rejected",
            !sameFrame.Add(9f, 9f, 1.2f, 2u));
        EtgMultiplayer.PositionSampleHistory seqWrap = new EtgMultiplayer.PositionSampleHistory(0.1f);
        seqWrap.Add(0f, 0f, 1.0f, 0xFFFFFFFFu);
        check("F2: the sequence wrap from 0xFFFFFFFF to 0 counts as newer",
            seqWrap.Add(1f, 0f, 1.1f, 0u) && seqWrap.Count == 2);

        // ---- F5: the dead-id oracle is exact, not a Bloom guess ----
        // The old TombstoneBloomFilter falsely rejected 7 live ids on this
        // stress shape (18683, 27801, 45069, 46545, 58676, 58883, 61372);
        // the exact ledger the tombstone authority now uses must not.
        EtgMultiplayer.TombstoneLedger deadIds = new EtgMultiplayer.TombstoneLedger();
        for (int id = 0; id < 8192; id++) deadIds.Add(id);
        int exactFalsePositives = 0;
        for (int id = 16384; id < 65536; id++)
            if (deadIds.Contains(id)) exactFalsePositives++;
        check("F5: the exact ledger never rejects a live id (" + exactFalsePositives + " false positives)",
            exactFalsePositives == 0);
        check("F5: every buried id is remembered exactly", deadIds.Contains(0) && deadIds.Contains(8191));
        check("F5: the ledger counts each id once", deadIds.Count == 8192);
        check("F5: out-of-range ids are ignored, not wrapped", !deadIds.Contains(65536) && !deadIds.Contains(-1) && deadIds.Count == 8192);
        deadIds.Clear();
        check("F5: a cleared ledger accepts the whole id space again", deadIds.Count == 0 && !deadIds.Contains(0));

        // ---- F6: the template cache key is the whole tuple ----
        EtgMultiplayer.ProjectileTemplateKey keyA =
            new EtgMultiplayer.ProjectileTemplateKey(1, 400, 1, 0, 0);
        EtgMultiplayer.ProjectileTemplateKey keyB =
            new EtgMultiplayer.ProjectileTemplateKey(2, 3, 1, 0, 0);
        EtgMultiplayer.ProjectileTemplateKey keyACopy = keyA;
        check("F6: key(1,400,1,0,0) != key(2,3,1,0,0) - the old fold made them equal",
            !keyA.Equals(keyB));
        check("F6: identical tuples are equal and hash equal",
            keyA.Equals(keyACopy) && keyA.GetHashCode() == keyACopy.GetHashCode());
        System.Collections.Generic.Dictionary<EtgMultiplayer.ProjectileTemplateKey, string> templateCache =
            new System.Collections.Generic.Dictionary<EtgMultiplayer.ProjectileTemplateKey, string>();
        templateCache[keyA] = "owner1-template400";
        templateCache[keyB] = "owner2-template3";
        check("F6: both tuples coexist in the cache with their own values",
            templateCache[keyA] == "owner1-template400" && templateCache[keyB] == "owner2-template3");
        check("F6: a different module or variant is a different identity",
            !keyA.Equals(new EtgMultiplayer.ProjectileTemplateKey(1, 400, 1, 1, 0))
            && !keyA.Equals(new EtgMultiplayer.ProjectileTemplateKey(1, 400, 1, 0, 1))
            && !keyA.Equals(new EtgMultiplayer.ProjectileTemplateKey(1, 400, 2, 0, 0)));
    }
}
