// #281b F3' truth table fixture for tests/test_enemy_beam_hold_tip_gate.ps1.
// 125 checks = 112 A-side boss-center tip distances (accept, 7.000 create sample) + 2 r2 native
// aim originals (accept, 0.000) + 3 frozen boundary accepts + 8 rejects.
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

    private static void Expect(string id, float speed, float recent, float distance, string expected)
    {
        checks++;
        string actual = EnemyBeamHoldTipGate.EnemyBeamHoldTipSignature(speed, recent, distance);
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
        // A-side evidence: every real boss-center tip distance is accepted as a 7.000 create sample.
        for (int i = 0; i < ASideBossCenterDistances.Length; i++)
        {
            Expect("A-side-" + i.ToString("000"), 7.000f, 0.0f, ASideBossCenterDistances[i], null);
        }
        // r2 native accepted aim originals (0.000 create sample on the next frame).
        Expect("R2-aim-tip1", 0.000f, 0.0f, 13.896f, null);
        Expect("R2-aim-tip5", 0.000f, 0.0f, 21.551f, null);
        // Frozen boundary literals: inclusive accept, exclusive reject.
        Expect("B-speed-ceiling-7.5", 7.5f, 0.0f, 10.0f, null);
        Expect("B-distance-floor-1.0", 7.0f, 0.0f, 1.0f, null);
        Expect("B-distance-ceiling-40.0", 7.0f, 0.0f, 40.0f, null);
        // Rejects: cruise/over-ceiling speed, moved replica, non-finite, distance bounds.
        Expect("R-speed-7.501", 7.501f, 0.0f, 10.0f, "velocity");
        Expect("R-cruise-11", 11.0f, 0.0f, 10.0f, "velocity");
        Expect("R-recent-2.0", 7.0f, 2.0f, 10.0f, "velocity");
        Expect("R-speed-nan", float.NaN, 0.0f, 10.0f, "velocity");
        Expect("R-recent-inf", 7.0f, float.PositiveInfinity, 10.0f, "velocity");
        Expect("R-distance-0.999", 7.0f, 0.0f, 0.999f, "distance");
        Expect("R-distance-40.001", 7.0f, 0.0f, 40.001f, "distance");
        Expect("R-distance-nan", 7.0f, 0.0f, float.NaN, "distance");
        Console.WriteLine("Enemy beam hold tip gate: " + checks + " checks, " + failures + " failures.");
        return failures == 0 ? 0 : 1;
    }
}
