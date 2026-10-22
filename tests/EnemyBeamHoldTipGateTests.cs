// #281b F3' truth table fixture for tests/test_enemy_beam_hold_tip_gate.ps1.
// 131 checks = 125 r3 tip table (112 A-side boss-center tip distances, 2 r2 native aim originals,
// 3 frozen boundary accepts, 8 rejects) + 6 #285 F1' velocity-direction checks.
// #285 F1' reanchor: every row now passes the decoded create velocity vector (velocityX, velocityY);
// accept rows use (+7,0) (or (0,0) for the late-first-seen aim originals); reject rows keep their
// original reject reason; the 6 direction rows pin vx>0 and |vy| <= |vx|*1e-4.
//
// #286 r4 adds the F4 window table in the SAME file (second extracted class): 21 checks =
// TailPad 11 (6.0 -> 10/60, 6.5 -> 0.25, below-lead, zero, negative, NaN, +Inf, and the metis
// near-multiple set 5.833333 / 5.8333335 / 6.25 / 12.0) + E2b' window 10 (padded floor on both
// branches, no-tip fallback, late tip, zero/negative pad, hardEnd, and the mandatory design
// vectors "floor outlives nominal+0.13 s" and "a tip at nominal+0.13 s must not be cut").
//
// The product criterion is extracted verbatim from the final src/EtgMultiplayerEnemyBeamHold.cs
// at run time (markers // [BEAMHOLD-TIP-SIGNATURE-BEGIN/END]) and compiled as
// internal static class EnemyBeamHoldTipGate next to this file, so this table is the only copy of
// the expectations - there is no second implementation of the criterion.
//
// Provenance:
//   * r2 native B log build/lane-281-a1/native-281-r2/B-product-etgm.log: 12 tips rejected with
//     velocity=7.000/recent=0.000 and 2 accepted with 0.000 (aim range 13.896 / 21.551).
//   * A-side #68 R1, 112 tips: source JSON sha256 923A3B8260BF30FD03D2AECC4352E8F4C7C68C7E77FE34ECF2D854BC02099F76;
//     boss actor point (31.75, 48.625) reconstructed from both peers' livePlayer minus warp offsets;
//     distances recomputed by metis (A-DIST.json sha256 cf2c2af0359f44144788ea10082cad9b1c031a884c4790a047d51de66b95c4c5,
//     min 1.772 / median 15.240 / max 22.780; 112/112 inside (1.0, 40.0), no real sample at the
//     boundary itself).  Values are embedded here (not read from build/) so the gate keeps working
//     after the evidence directory is cleaned.
//   * Frozen GO literals: speed > 7.5 rejects, recent >= 2.0 rejects, distance < 1.0 or > 40.0
//     rejects, so 7.5 / 1.0 / 40.0 are accepted (strict inequalities).
using System;

internal static class EnemyBeamHoldTipGateTests
{
    private static readonly float[] ASideBossCenterDistances = new float[]
    {
        1.771747f, 2.946620f, 3.257517f, 4.274924f, 4.378692f, 5.407166f, 5.511002f,
        5.673355f, 6.210230f, 6.403596f, 6.638000f, 6.879776f, 7.154638f, 7.467532f,
        7.492789f, 7.535145f, 7.581935f, 7.674927f, 7.929620f, 7.942067f, 8.072229f,
        8.205393f, 8.227805f, 8.530216f, 8.570411f, 8.940650f, 9.115553f, 9.500579f,
        9.741415f, 9.781857f, 9.842988f, 10.133062f, 10.302813f, 10.328305f, 10.605041f,
        10.965681f, 11.327884f, 11.889349f, 12.394528f, 12.638441f, 12.717786f, 12.926799f,
        12.960181f, 13.236306f, 13.289944f, 13.303083f, 13.648465f, 13.788222f, 14.114536f,
        14.375660f, 14.434209f, 14.733261f, 14.922568f, 14.932580f, 15.015128f, 15.054848f,
        15.426055f, 15.446573f, 15.511806f, 15.538224f, 15.621292f, 15.706061f, 15.877360f,
        15.896014f, 16.130260f, 16.232212f, 16.279032f, 16.329341f, 16.398932f, 16.475909f,
        16.532890f, 16.550772f, 16.701024f, 16.719235f, 16.820200f, 16.874854f, 16.983954f,
        17.344543f, 17.417342f, 17.420434f, 17.683871f, 17.705610f, 17.765829f, 17.766009f,
        17.929270f, 17.937614f, 18.054270f, 18.096306f, 18.314154f, 18.528688f, 18.541573f,
        18.661539f, 18.888876f, 18.978304f, 19.228363f, 19.421076f, 19.428676f, 19.671563f,
        19.830599f, 19.946688f, 19.961044f, 19.978879f, 20.450766f, 21.031095f, 21.140380f,
        21.315939f, 21.351435f, 21.588468f, 21.616551f, 21.956047f, 22.095486f, 22.780163f,
    };

    private static int checks;
    private static int failures;
    private static int windowChecks;
    private static int windowFailures;
    private const long WindowTick = 10000000L;

    private static void Expect(string id, float speed, float recent, float distance, float velocityX, float velocityY, string expected)
    {
        checks++;
        string actual = EnemyBeamHoldTipGate.EnemyBeamHoldTipSignature(speed, recent, distance, velocityX, velocityY);
        bool ok = string.Equals(actual, expected, StringComparison.Ordinal);
        if (ok)
        {
            Console.WriteLine("PASS " + id);
            return;
        }
        failures++;
        Console.WriteLine("FAIL " + id + " expected=" + (expected == null ? "null" : expected)
            + " actual=" + (actual == null ? "null" : actual));
    }

    public static int Main(string[] args)
    {
        // A pre-fix RED harness compiles a stub window wrapper; it runs with "tip-only" so the
        // window table is skipped there (the stub is not an implementation of the criterion).
        bool tipOnly = args != null && Array.IndexOf(args, "tip-only") >= 0;
        // A-side evidence: every real boss-center tip distance is accepted as a 7.000 create sample.
        for (int i = 0; i < ASideBossCenterDistances.Length; i++)
        {
            Expect("A-side-" + i.ToString("000"), 7.000f, 0.0f, ASideBossCenterDistances[i], 7f, 0f, null);
        }
        // r2 native accepted aim originals (0.000 create sample on the next frame).
        Expect("R2-aim-tip1", 0.000f, 0.0f, 13.896f, 0f, 0f, null);
        Expect("R2-aim-tip5", 0.000f, 0.0f, 21.551f, 0f, 0f, null);
        // Frozen boundary literals: inclusive accept, exclusive reject.
        Expect("B-speed-ceiling-7.5", 7.5f, 0.0f, 10.0f, 7f, 0f, null);
        Expect("B-distance-floor-1.0", 7.0f, 0.0f, 1.0f, 7f, 0f, null);
        Expect("B-distance-ceiling-40.0", 7.0f, 0.0f, 40.0f, 7f, 0f, null);
        // Rejects: cruise/over-ceiling speed, moved replica, non-finite, distance bounds.
        Expect("R-speed-7.501", 7.501f, 0.0f, 10.0f, 7f, 0f, "velocity");
        Expect("R-cruise-11", 11.0f, 0.0f, 10.0f, 7f, 0f, "velocity");
        Expect("R-recent-2.0", 7.0f, 2.0f, 10.0f, 7f, 0f, "velocity");
        Expect("R-speed-nan", float.NaN, 0.0f, 10.0f, 7f, 0f, "velocity");
        Expect("R-recent-inf", 7.0f, float.PositiveInfinity, 10.0f, 7f, 0f, "velocity");
        Expect("R-distance-0.999", 7.0f, 0.0f, 0.999f, 7f, 0f, "distance");
        Expect("R-distance-40.001", 7.0f, 0.0f, 40.001f, 7f, 0f, "distance");
        Expect("R-distance-nan", 7.0f, 0.0f, float.NaN, 7f, 0f, "distance");
        // #285 F1' velocity-direction rows (decoded create vector; +x is the only entry-0 tip axis).
        Expect("B-direction-north", 7.0f, 0.0f, 10.0f, 0f, 7f, "velocity");
        Expect("B-direction-reverse", 7.0f, 0.0f, 10.0f, -7f, 0f, "velocity");
        Expect("B-direction-near-east-in-band", 7.0f, 0.0f, 10.0f, 7f, 0.0007f, null);
        Expect("B-direction-near-east-out-band", 7.0f, 0.0f, 10.0f, 7f, 0.0008f, "velocity");
        Expect("B-direction-nan-vx", 7.0f, 0.0f, 10.0f, float.NaN, 0f, "velocity");
        Expect("B-direction-inf-vy", 7.0f, 0.0f, 10.0f, 7f, float.PositiveInfinity, "velocity");
        if (!tipOnly)
        {
            // ---------------- #286 r4 F4 window table (E2b' = DESIGN-286-a1 section 4.2) ----------------
            long start = 639282576000000000L;
            long nominal6 = start + 6 * WindowTick;
            long pad10 = 1666667L;                       // round(10/60 s * 1e7, AwayFromZero)
            long early = start + 5 * WindowTick;         // last tip 1 s before nominal
            long late = nominal6 + WindowTick / 20;      // last tip 0.05 s after nominal
            long vectorTip = nominal6 + 13 * WindowTick / 100;   // design vector: nominal + 0.13 s

            ExpectWindow("T1-tailpad-6.0-is-10-of-60", EnemyBeamHoldWindowGate.EnemyBeamHoldTailPadSeconds(6.0f), 0.1666667f);
            ExpectWindow("T2-tailpad-6.5-is-0.25", EnemyBeamHoldWindowGate.EnemyBeamHoldTailPadSeconds(6.5f), 0.25f);
            ExpectWindow("T3-tailpad-below-lead-is-firingtime", EnemyBeamHoldWindowGate.EnemyBeamHoldTailPadSeconds(0.3f), 0.3f);
            ExpectWindow("T4-tailpad-zero-is-zero", EnemyBeamHoldWindowGate.EnemyBeamHoldTailPadSeconds(0f), 0f);
            ExpectWindow("T5-tailpad-negative-is-zero", EnemyBeamHoldWindowGate.EnemyBeamHoldTailPadSeconds(-1f), 0f);
            ExpectWindow("T6-tailpad-nan-is-zero", EnemyBeamHoldWindowGate.EnemyBeamHoldTailPadSeconds(float.NaN), 0f);
            ExpectWindow("T7-tailpad-inf-is-zero", EnemyBeamHoldWindowGate.EnemyBeamHoldTailPadSeconds(float.PositiveInfinity), 0f);
            ExpectWindow("T8-tailpad-near-multiple-5.833333-is-0", EnemyBeamHoldWindowGate.EnemyBeamHoldTailPadSeconds(5.833333f), 0f);
            ExpectWindow("T9-tailpad-near-multiple-5.8333335-is-0", EnemyBeamHoldWindowGate.EnemyBeamHoldTailPadSeconds(5.8333335f), 0f);
            ExpectWindow("T10-tailpad-6.25-is-0", EnemyBeamHoldWindowGate.EnemyBeamHoldTailPadSeconds(6.25f), 0f);
            ExpectWindow("T11-tailpad-12.0-is-1-of-3", EnemyBeamHoldWindowGate.EnemyBeamHoldTailPadSeconds(12.0f), 0.3333333f);

            ExpectWindowTicks("W1-early-tip-uses-padded-floor",
                EnemyBeamHoldWindowGate.EnemyBeamHoldWindowEndUtcTicks(start, 6 * WindowTick, early, pad10), nominal6 + pad10);
            ExpectWindowTicks("W2-no-tip-uses-padded-floor",
                EnemyBeamHoldWindowGate.EnemyBeamHoldWindowEndUtcTicks(start, 6 * WindowTick, 0L, pad10), nominal6 + pad10);
            ExpectWindowTicks("W3-late-tip-extends-by-pad",
                EnemyBeamHoldWindowGate.EnemyBeamHoldWindowEndUtcTicks(start, 6 * WindowTick, late, pad10), late + pad10);
            ExpectWindowTicks("W4-zero-pad-end-at-max-floor-tip",
                EnemyBeamHoldWindowGate.EnemyBeamHoldWindowEndUtcTicks(start, 6 * WindowTick, late, 0L), late);
            ExpectWindowTicks("W5-tip-at-nominal-zero-pad-is-nominal",
                EnemyBeamHoldWindowGate.EnemyBeamHoldWindowEndUtcTicks(start, 6 * WindowTick, nominal6, 0L), nominal6);
            ExpectWindowTicks("W6-firingtime-6.5-no-tip-padded-floor",
                EnemyBeamHoldWindowGate.EnemyBeamHoldWindowEndUtcTicks(start, 65 * WindowTick / 10, 0L, 2500000L),
                start + 65 * WindowTick / 10 + 2500000L);
            ExpectWindowTicks("W7-negative-pad-clamped-never-ends-early",
                EnemyBeamHoldWindowGate.EnemyBeamHoldWindowEndUtcTicks(start, 6 * WindowTick, late, -WindowTick), late);
            ExpectWindowTicks("W8-hardend-is-windowend-plus-1s",
                EnemyBeamHoldWindowGate.EnemyBeamHoldWindowEndUtcTicks(start, 6 * WindowTick, late, pad10) + WindowTick - (late + pad10), WindowTick);
            long floorEnd = EnemyBeamHoldWindowGate.EnemyBeamHoldWindowEndUtcTicks(start, 6 * WindowTick, 0L, pad10);
            windowChecks++;
            if (floorEnd - nominal6 == pad10 && floorEnd - nominal6 > 13 * WindowTick / 100) { Console.WriteLine("PASS W9-vector-floor-outlives-nominal+0.13"); }
            else { windowFailures++; Console.WriteLine("FAIL W9-vector-floor-outlives-nominal+0.13 padTicks=" + (floorEnd - nominal6)); }
            long vectorEnd = EnemyBeamHoldWindowGate.EnemyBeamHoldWindowEndUtcTicks(start, 6 * WindowTick, vectorTip, pad10);
            windowChecks++;
            if (vectorEnd > vectorTip && vectorEnd == vectorTip + pad10) { Console.WriteLine("PASS W10-vector-tip-at-nominal+0.13-not-cut"); }
            else { windowFailures++; Console.WriteLine("FAIL W10-vector-tip-at-nominal+0.13-not-cut got=" + vectorEnd + " tip=" + vectorTip); }

            Console.WriteLine("Enemy beam hold window gate: " + windowChecks + " checks, " + windowFailures + " failures.");
        }
        Console.WriteLine("Enemy beam hold tip gate: " + checks + " checks, " + failures + " failures.");
        return (failures == 0 && windowFailures == 0) ? 0 : 1;
    }

    private static void ExpectWindow(string id, float actual, float expected)
    {
        windowChecks++;
        if (Math.Abs((double)actual - (double)expected) <= 1e-5) { Console.WriteLine("PASS " + id); return; }
        windowFailures++;
        Console.WriteLine("FAIL " + id + " expected=" + expected.ToString("R") + " actual=" + actual.ToString("R"));
    }

    private static void ExpectWindowTicks(string id, long actual, long expected)
    {
        windowChecks++;
        if (actual == expected) { Console.WriteLine("PASS " + id); return; }
        windowFailures++;
        Console.WriteLine("FAIL " + id + " expected=" + expected + " actual=" + actual);
    }
}
