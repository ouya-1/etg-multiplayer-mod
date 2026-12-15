using System;
using EtgMultiplayerMod;

namespace EtgMultiplayer
{
    // #2381 / #2367 M3: compile the production rules and policy without Unity.
    internal static class DifficultyScalingTests
    {
        private static int checks, failures;

        private static void Check(bool ok, string name)
        {
            checks++;
            if (ok) return;
            failures++;
            Console.Error.WriteLine("FAIL " + name);
        }

        private static void Near(float expected, float actual, string name)
        {
            Check(Math.Abs(actual - expected) < 0.00001f,
                name + " expected=" + expected + " actual=" + actual);
        }

        private static void PlayerMatrix(RunDifficultyRules rules, float mob, float boss)
        {
            float[] hp = { 1f, 1.15f, 1.35f, 1.50f };
            float[] dps = { 1f, 1.35f, 1.70f, 2f };
            foreach (bool enabled in new bool[] { true, false })
            {
                rules.SetFlag(RunDifficultyRules.FlagScaleByPlayers, enabled);
                for (int count = 1; count <= 4; count++)
                {
                    string label = (DifficultyPresetId)rules.PresetId + " " + count + "P scale=" + enabled;
                    float scale = RunDifficultyRules.GetPlayerHealthScale(count,
                        rules.HasFlag(RunDifficultyRules.FlagScaleByPlayers));
                    // Use non-unit base/level values and a cap distinct from the level cap.
                    float baseline = 10f * (enabled ? hp[count - 1] : 1f);
                    Near(baseline * mob, DifficultyScalingPolicy.ComputeScaledHealthMaximum(
                        8f, 1.25f, scale, false, false, false, rules), label + " mob");
                    Near(baseline * boss, DifficultyScalingPolicy.ComputeScaledHealthMaximum(
                        8f, 1.25f, scale, true, false, false, rules), label + " boss");
                    Near(baseline, DifficultyScalingPolicy.ComputeScaledHealthMaximum(
                        8f, 1.25f, scale, false, true, false, rules), label + " jammed mob");
                    Near(baseline, DifficultyScalingPolicy.ComputeScaledHealthMaximum(
                        8f, 1.25f, scale, true, true, false, rules), label + " jammed boss");
                    Near(40f * (enabled ? dps[count - 1] : 1f),
                        DifficultyScalingPolicy.ComputeScaledBossDpsCap(40f, 17f, count, rules), label + " cap");
                }
            }
        }

        private static void HealthAndCaps()
        {
            RunDifficultyRules hard = RunDifficultyRules.CreateHard();
            PlayerMatrix(RunDifficultyRules.CreateNormal(), 1f, 1f);
            PlayerMatrix(hard, 1.15f, 1.20f);
            PlayerMatrix(RunDifficultyRules.CreateHell(), 1.30f, 1.40f);

            float four = RunDifficultyRules.GetPlayerHealthScale(4, true);
            Near(1.725f, DifficultyScalingPolicy.ComputeScaledHealthMaximum(
                1f, 1f, four, false, false, false, hard), "4P hard mob");
            Near(1.80f, DifficultyScalingPolicy.ComputeScaledHealthMaximum(
                1f, 1f, four, true, false, false, hard), "4P hard boss");
            Near(3f, DifficultyScalingPolicy.ComputeScaledHealthMaximum(
                3f, 2f, four, false, false, true, hard), "hit-count health");
            foreach (float value in new float[] { 0f, -1f })
            {
                Near(value, DifficultyScalingPolicy.ComputeScaledHealthMaximum(
                    value, 2f, four, true, false, false, hard), "non-positive base");
                Near(value, DifficultyScalingPolicy.ComputeScaledBossDpsCap(40f, value, 4, hard), "uncapped boss");
                Near(17f, DifficultyScalingPolicy.ComputeScaledBossDpsCap(value, 17f, 4, hard), "uncapped level");
            }
        }

        private static void Speeds(RunDifficultyRules rules, float move, float attack)
        {
            foreach (bool boss in new bool[] { false, true })
            foreach (bool jammed in new bool[] { false, true })
            {
                string label = (DifficultyPresetId)rules.PresetId + " boss=" + boss + " jammed=" + jammed;
                Near(boss || jammed ? 1f : move,
                    DifficultyScalingPolicy.ComputeMobMoveSpeedScale(boss, jammed, rules), label + " move");
                Near(boss || jammed ? 1f : attack,
                    DifficultyScalingPolicy.ComputeMobAttackRateScale(boss, jammed, rules), label + " attack");
            }
        }

        private static void JamChance()
        {
            RunDifficultyRules normal = RunDifficultyRules.CreateNormal();
            RunDifficultyRules hard = RunDifficultyRules.CreateHard();
            RunDifficultyRules hell = RunDifficultyRules.CreateHell();
            Near(0.2f, DifficultyScalingPolicy.ComputeEffectiveJamChance(0.2f, false, false, normal), "normal mob");
            Near(0.2f, DifficultyScalingPolicy.ComputeEffectiveJamChance(0.2f, true, true, normal), "normal boss");
            Near(0.25f, DifficultyScalingPolicy.ComputeEffectiveJamChance(0.2f, false, false, hard), "hard mob +5pp");
            Near(0.45f, DifficultyScalingPolicy.ComputeEffectiveJamChance(0.2f, true, true, hard), "hard boss +25pp");
            Near(0.32f, DifficultyScalingPolicy.ComputeEffectiveJamChance(0.2f, false, false, hell), "hell mob +12pp");
            Near(1f, DifficultyScalingPolicy.ComputeEffectiveJamChance(0f, true, true, hell), "hell boss forced");
            Near(0.2f, DifficultyScalingPolicy.ComputeEffectiveJamChance(0.2f, true, false, hard), "no boss bonus");
            Near(0.2f, DifficultyScalingPolicy.ComputeEffectiveJamChance(0.2f, true, false, hell), "no boss force");
            Near(0.05f, DifficultyScalingPolicy.ComputeEffectiveJamChance(-1f, false, false, hard), "clamp before add");
            Near(1f, DifficultyScalingPolicy.ComputeEffectiveJamChance(1.2f, true, false, normal), "clamp high base");
            Near(1f, DifficultyScalingPolicy.ComputeEffectiveJamChance(0.95f, false, false, hell), "clamp mob sum");
            Near(1f, DifficultyScalingPolicy.ComputeEffectiveJamChance(0.90f, true, true, hard), "clamp boss sum");
            Check(!DifficultyScalingPolicy.ShouldForceJamBoss(true, hard), "hard not forced");
            Check(DifficultyScalingPolicy.ShouldForceJamBoss(true, hell), "hell forced");
            Check(!DifficultyScalingPolicy.ShouldForceJamBoss(false, hell), "ineligible boss not forced");
            foreach (byte mode in new byte[] { 0, 1, 2 })
            {
                RunDifficultyRules excluded = hell;
                excluded.ChallengeMode = mode;
                excluded.SetFlag(RunDifficultyRules.FlagTurbo, mode == 0);
                Check(!DifficultyScalingPolicy.ShouldForceJamBoss(true, excluded), "mode veto " + mode);
                Near(0.2f, DifficultyScalingPolicy.ComputeEffectiveJamChance(0.2f, true, true, excluded),
                    "native boss chance only " + mode);
            }
            Near(0.25f, DifficultyScalingPolicy.ComputeEffectiveJamChance(0f, true, true, hard),
                "hard eligible boss at zero curse");
            hell.SetFlag(RunDifficultyRules.FlagForceJamEligibleBoss, false);
            Check(DifficultyScalingPolicy.ShouldForceJamBoss(true, hell), "100pp alone");
            hell.BossJamPp = 0;
            hell.BossHpBps = 16000;
            Check(!DifficultyScalingPolicy.ShouldForceJamBoss(true, hell), "custom force and 100pp disabled");
            Near(0f, DifficultyScalingPolicy.ComputeEffectiveJamChance(0f, true, true, hell), "custom no jam");
            Near(24f, DifficultyScalingPolicy.ComputeScaledHealthMaximum(10f, 1f, 1.5f, true, false, false, hell),
                "custom unjammed uses locked boss HP");
            Near(15f, DifficultyScalingPolicy.ComputeScaledHealthMaximum(10f, 1f, 1.5f, true, true, false, hell),
                "custom jammed omits boss HP");
            hard.SetFlag(RunDifficultyRules.FlagForceJamEligibleBoss, true);
            Check(DifficultyScalingPolicy.ShouldForceJamBoss(true, hard), "force flag alone");
            Near(1f, DifficultyScalingPolicy.ComputeEffectiveJamChance(0f, true, true, hard), "flag overrides chance");
        }

        public static int Main()
        {
            HealthAndCaps();
            Speeds(RunDifficultyRules.CreateNormal(), 1f, 1f);
            Speeds(RunDifficultyRules.CreateHard(), 1.05f, 1.10f);
            Speeds(RunDifficultyRules.CreateHell(), 1.10f, 1.20f);
            JamChance();
            Console.WriteLine("DIFFICULTY_SCALING checks={0} passed={1} failed={2}", checks, checks - failures, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
