using System;
using System.Collections.Generic;

// B0 failure evidence for the currency-enemy-goop plan (2026-09-12).
// Compiles the REAL product sources EtgMultiplayerSampleHistory.cs and
// EtgMultiplayerTombstoneFilter.cs together with this Main and shows that the
// current rules fail the plan's F2/F5/F6 requirements.  F6's fold arithmetic
// is replicated verbatim from src/EtgMultiplayerProjectiles.cs because that
// file is Unity-bound; the arithmetic is deterministic so the counterexample
// holds for the product key.
public static class PlanB0Counterexamples
{
    private static int failures;

    private static void Check(string name, bool ok)
    {
        if (!ok) failures++;
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
    }

    public static int Run()
    {
        Console.WriteLine("=== B0 counterexamples against current product sources ===");

        // ---- F2: two valid samples in the same frame keep the newer one ----
        // Pre-fix evidence (build/plan-b0-counterexamples-20260912.log): the
        // old rule dropped the newest sample (Count=2, positionX=1).  With
        // source sequences the newest pose wins and keeps source spacing.
        EtgMultiplayer.PositionSampleHistory history = new EtgMultiplayer.PositionSampleHistory(0.1f);
        float hx, hy, hvx, hvy;
        history.Add(0f, 0f, 1.00f, 1u);
        history.Add(1f, 0f, 1.05f, 2u);
        history.Add(2f, 0f, 1.05f, 3u); // same local frame, newer source sample
        history.TrySample(1.05f, out hx, out hy, out hvx, out hvy);
        Console.WriteLine("F2 behaviour: Count=" + history.Count + " positionX=" + hx);
        Check("F2: a same-frame newer sample must not be dropped", hx == 2f && history.Count == 3);

        // ---- F5: the exact dead-id oracle never rejects a live id ----
        // Pre-fix evidence: the Bloom filter produced 7 false positives
        // (18683, 27801, 45069, 46545, 58676, 58883, 61372).
        EtgMultiplayer.TombstoneLedger deadIds = new EtgMultiplayer.TombstoneLedger();
        List<int> exactFalsePositives = new List<int>();
        for (int id = 0; id < 8192; id++) deadIds.Add(id);
        for (int id = 16384; id < 65536; id++)
            if (deadIds.Contains(id)) exactFalsePositives.Add(id);
        Console.WriteLine("F5 behaviour: exact-ledger false positives = " + exactFalsePositives.Count);
        Check("F5: a dead-id oracle must never reject a live id (false positives = 0)",
            exactFalsePositives.Count == 0);

        // ---- F6: distinct template tuples produce distinct identities ----
        EtgMultiplayer.ProjectileTemplateKey keyA = new EtgMultiplayer.ProjectileTemplateKey(1, 400, 1, 0, 0);
        EtgMultiplayer.ProjectileTemplateKey keyB = new EtgMultiplayer.ProjectileTemplateKey(2, 3, 1, 0, 0);
        Console.WriteLine("F6 behaviour: key(1,400,1,0,0) equals key(2,3,1,0,0) = " + keyA.Equals(keyB)
            + " (old fold: both were 49869063690)");
        Check("F6: distinct (owner, template, kind, module, variant) tuples must produce distinct identities",
            !keyA.Equals(keyB));

        Console.WriteLine("=== B0 counterexamples done: " + failures + " failed check(s) ===");
        return failures;
    }

    public static void Main() { Environment.ExitCode = Run(); }
}
