using System;
using EtgMultiplayerMod;

namespace EtgMultiplayer
{
    // #2382 / #2367 M4: compile the production rules and policy without Unity.
    internal static class DifficultyRescueRewardsTests
    {
        private static int checks, failures;

        private static void Check(bool ok, string name)
        {
            checks++;
            if (ok) return;
            failures++;
            Console.Error.WriteLine("FAIL " + name);
        }

        private static void Rescue(RunDifficultyRules rules, string label, int duoMs, int teamMs,
            float health, float armor)
        {
            for (int players = 1; players <= 4; players++)
            {
                int ms = players <= 2 ? duoMs : teamMs;
                Check(DifficultyRewardsPolicy.GetRescueDurationMs(players, rules) == ms,
                    label + " rescue ms players=" + players);
                Check(DifficultyRewardsPolicy.GetRescueDurationSeconds(players, rules) == ms / 1000f,
                    label + " rescue seconds players=" + players);
            }

            float hp, shield;
            DifficultyRewardsPolicy.GetRescueRecoveryVitals(rules, false, out hp, out shield);
            Check(hp == health && shield == 0f, label + " rescue health");
            DifficultyRewardsPolicy.GetRescueRecoveryVitals(rules, true, out hp, out shield);
            Check(hp == 0f && shield == armor, label + " rescue armor");
        }

        private static void BossRevival(RunDifficultyRules rules, string label, float? health, float? armor)
        {
            float hp, shield;
            bool apply = DifficultyRewardsPolicy.TryGetBossReviveVitals(rules, false, false, out hp, out shield);
            Check(apply == health.HasValue && (!apply || (hp == health && shield == 0f)), label + " boss health");
            apply = DifficultyRewardsPolicy.TryGetBossReviveVitals(rules, true, false, out hp, out shield);
            Check(apply == armor.HasValue && (!apply || (hp == 0f && shield == armor)), label + " boss armor");
            Check(!DifficultyRewardsPolicy.TryGetBossReviveVitals(rules, false, true, out hp, out shield),
                label + " mid-run wait");
            Check(!DifficultyRewardsPolicy.TryGetBossReviveVitals(rules, true, true, out hp, out shield),
                label + " robot mid-run wait");
        }

        private static void Recovery()
        {
            RunDifficultyRules normal = RunDifficultyRules.CreateNormal();
            RunDifficultyRules hard = RunDifficultyRules.CreateHard();
            RunDifficultyRules hell = RunDifficultyRules.CreateHell();
            Rescue(normal, "normal", 3000, 3000, 1f, 2f);
            Rescue(hard, "hard", 3000, 3500, 0.5f, 1f);
            Rescue(hell, "hell", 3500, 4000, 0.5f, 1f);
            Check(normal.BossReviveHalfHearts == 255 && normal.BossReviveArmor == 255, "vanilla sentinels");
            BossRevival(normal, "normal", null, null);
            BossRevival(hard, "hard", 1f, 2f);
            BossRevival(hell, "hell", 0.5f, 1f);

            RunDifficultyRules custom = hard;
            custom.PresetId = (byte)DifficultyPresetId.Custom;
            custom.DuoRescueMs = 2500;
            custom.TeamRescueMs = 5500;
            custom.RescueHalfHearts = 3;
            custom.RescueArmor = 4;
            custom.BossReviveHalfHearts = 4;
            custom.BossReviveArmor = 3;
            Rescue(custom, "custom", 2500, 5500, 1.5f, 4f);
            BossRevival(custom, "custom", 2f, 3f);

            // Exercise policy minima and per-character sentinels independently of lobby validation.
            custom.DuoRescueMs = 0;
            custom.TeamRescueMs = 500;
            custom.RescueHalfHearts = custom.RescueArmor = 0;
            Rescue(custom, "minimum", 1000, 1000, 0.5f, 1f);
            custom.BossReviveArmor = 255;
            BossRevival(custom, "vanilla armor only", 2f, null);
            custom.BossReviveArmor = 3;
            custom.BossReviveHalfHearts = 255;
            BossRevival(custom, "vanilla health only", null, 3f);
        }

        private static void Rewards()
        {
            RunDifficultyRules hard = RunDifficultyRules.CreateHard();
            RunDifficultyRules hell = RunDifficultyRules.CreateHell();
            Check(DifficultyRewardsPolicy.ScaleFloorShellBudget(4, hard) == 4, "hard below half");
            Check(DifficultyRewardsPolicy.ScaleFloorShellBudget(5, hard) == 6, "hard round half up");
            Check(DifficultyRewardsPolicy.ScaleFloorShellBudget(15, hard) == 17, "hard 16.5 rounds up, not to even");
            Check(DifficultyRewardsPolicy.ScaleFloorShellBudget(2, hell) == 2, "hell below half");
            Check(DifficultyRewardsPolicy.ScaleFloorShellBudget(3, hell) == 4, "hell above half");
            Check(DifficultyRewardsPolicy.ScaleFloorShellBudget(1000003, hell) == 1200004, "wide intermediate");

            foreach (RunDifficultyRules r in new RunDifficultyRules[] { hard, hell })
            {
                string label = ((DifficultyPresetId)r.PresetId).ToString();
                Check(DifficultyRewardsPolicy.ScaleFloorShellBudget(-20, r) == -20, label + " negative floor");
                Check(DifficultyRewardsPolicy.ScaleFloorShellBudget(0, r) == 0, label + " empty floor");
                Check(DifficultyRewardsPolicy.ComputeBossMetaCurrencyReward(0, true, false, r) == 0, label + " zero");
                Check(DifficultyRewardsPolicy.ComputeBossMetaCurrencyReward(-3, true, false, r) == -3, label + " negative");
                Check(DifficultyRewardsPolicy.ComputeBossMetaCurrencyReward(4, false, false, r) == 4,
                    label + " secondary boss or non-final kill");
                Check(DifficultyRewardsPolicy.ComputeBossMetaCurrencyReward(4, true, true, r) == 4,
                    label + " exempt (Boss Rush, tutorial, shortcut)");
            }

            string key = DifficultyRewardsPolicy.BuildBossRewardDedupKey(7, 2, "room:5");
            Check(key == "7:2:room:5", "encounter key format");
            Check(key == DifficultyRewardsPolicy.BuildBossRewardDedupKey(7, 2, "room:5"), "same room next phase");
            Check(key != DifficultyRewardsPolicy.BuildBossRewardDedupKey(7, 3, "room:5"), "next floor");
            Check(key != DifficultyRewardsPolicy.BuildBossRewardDedupKey(8, 2, "room:5"), "new run");
            Check(key != DifficultyRewardsPolicy.BuildBossRewardDedupKey(7, 2, "room:6"), "another room");
            Check(DifficultyRewardsPolicy.BuildBossRewardDedupKey(7, 2, null) == "7:2:", "null room");
        }

        private static void Tier(RunDifficultyRules r, int expected, string label)
        {
            Check(r.EvaluateRewardTier() == expected, label + " tier " + expected);
            Check(DifficultyRewardsPolicy.ScaleFloorShellBudget(100, r) == 100 + 10 * expected, label + " shells");
            Check(DifficultyRewardsPolicy.ComputeBossMetaCurrencyReward(4, true, false, r)
                == (expected == 2 ? 8 : expected == 1 ? 5 : 4), label + " boss reward");
        }

        private static void Eligibility()
        {
            Tier(RunDifficultyRules.CreateNormal(), 0, "normal");
            for (int tier = 1; tier <= 2; tier++)
            {
                RunDifficultyRules p = RunDifficultyRules.CreatePreset((DifficultyPresetId)tier);
                string label = ((DifficultyPresetId)tier) + " ";
                Tier(p, tier, label + "preset");

                // Shot speed is not a reward threshold. Keep all thresholds exactly at the cutoff
                // and deliberately retain the maximum claimed budget as each field gets easier.
                p.PresetId = (byte)DifficultyPresetId.Custom;
                p.MobShotSpeedBps = 8000;
                Tier(p, tier, label + "custom cutoff");
                p.ShellBudgetBps = 12000;
                RunDifficultyRules r = p;
                r.MobHpBps += 500;
                r.BossIntervalBps -= 500;
                Tier(r, tier, label + "stricter custom");

                r = p; r.MobHpBps -= 500; Tier(r, tier - 1, label + "mob hp");
                r = p; r.BossHpBps -= 500; Tier(r, tier - 1, label + "boss hp");
                r = p; r.MobMoveBps -= 500; Tier(r, tier - 1, label + "move");
                r = p; r.MobAttackRateBps -= 500; Tier(r, tier - 1, label + "attack rate");
                r = p; r.BossIntervalBps += 500; Tier(r, tier - 1, label + "boss interval");
                r = p; r.MobJamPp--; Tier(r, tier - 1, label + "mob jam");
                r = p; r.BossJamPp--; Tier(r, tier - 1, label + "boss jam");
                r = p; r.DuoRescueMs -= 500; Tier(r, tier - 1, label + "duo rescue");
                r = p; r.TeamRescueMs -= 500; Tier(r, tier - 1, label + "team rescue");
                r = p; r.RescueHalfHearts++; Tier(r, 0, label + "rescue health");
                r = p; r.RescueArmor++; Tier(r, 0, label + "rescue armor");
                r = p; r.BossReviveHalfHearts++; Tier(r, tier - 1, label + "boss health");
                r = p; r.BossReviveArmor++; Tier(r, tier - 1, label + "boss armor");
                r = p; r.BossReviveHalfHearts = r.BossReviveArmor = 255; Tier(r, 0, label + "vanilla revival");
                r = p; r.SetFlag(RunDifficultyRules.FlagScaleByPlayers, false); Tier(r, 0, label + "no scaling");
                r = p; r.SetFlag(RunDifficultyRules.FlagElites, false); Tier(r, 0, label + "no elites");
                r = p; r.SetFlag(RunDifficultyRules.FlagEnhancedBoss, false); Tier(r, 0, label + "no enhancement");
                if (tier == 2)
                {
                    r = p; r.SetFlag(RunDifficultyRules.FlagForceJamEligibleBoss, false);
                    Tier(r, 1, "hell without forced jam");
                }
            }
        }

        public static int Main()
        {
            Recovery();
            Rewards();
            Eligibility();
            Console.WriteLine("DIFFICULTY_RESCUE_REWARDS checks={0} passed={1} failed={2}", checks, checks - failures, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
