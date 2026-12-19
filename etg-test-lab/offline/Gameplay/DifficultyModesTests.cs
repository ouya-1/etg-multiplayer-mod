using System;

namespace EtgMultiplayer
{
    // #2384 / #2173 / #2367 M6a: production policies only, no Unity or save data.
    internal static class DifficultyModesTests
    {
        private static int checks, failures;

        private static void Check(bool ok, string name)
        {
            checks++;
            if (ok) return;
            failures++;
            Console.Error.WriteLine("FAIL " + name);
        }

        private static void Unlocks(bool rescued, bool completed, bool standard, bool twice)
        {
            string state = " rescued=" + rescued + " completed=" + completed;
            Check(DifficultyModesPolicy.IsChallengeModeUnlocked(0, rescued, completed), "off" + state);
            Check(DifficultyModesPolicy.IsChallengeModeUnlocked(1, rescued, completed) == standard, "standard" + state);
            Check(DifficultyModesPolicy.IsChallengeModeUnlocked(2, rescued, completed) == twice, "double" + state);
            Check(!DifficultyModesPolicy.IsChallengeModeUnlocked(3, rescued, completed), "room only" + state);
            Check(!DifficultyModesPolicy.IsChallengeModeUnlocked(255, rescued, completed), "unknown" + state);
        }

        private static void Prices(int attempts, int standard, int twice)
        {
            string state = " attempts=" + attempts;
            Check(DifficultyModesPolicy.ComputeChallengeModeCost(0, 0, attempts) == 0, "off" + state);
            Check(DifficultyModesPolicy.ComputeChallengeModeCost(1, 0, attempts) == standard, "standard" + state);
            Check(DifficultyModesPolicy.ComputeChallengeModeCost(2, 0, attempts) == twice, "double" + state);
            Check(DifficultyModesPolicy.ComputeChallengeModeCost(1, 1, attempts) == 0, "paid standard" + state);
            Check(DifficultyModesPolicy.ComputeChallengeModeCost(2, 2, attempts) == 0, "paid double" + state);
            Check(DifficultyModesPolicy.ComputeChallengeModeCost(0, 1, attempts) == 0, "off after paid standard" + state);
            Check(DifficultyModesPolicy.ComputeChallengeModeCost(0, 2, attempts) == 0, "off after paid double" + state);
            Check(DifficultyModesPolicy.ComputeChallengeModeCost(1, 2, attempts) == standard, "no carry to standard" + state);
            Check(DifficultyModesPolicy.ComputeChallengeModeCost(2, 1, attempts) == twice, "no carry to double" + state);
        }

        private static void PaidSelection()
        {
            for (byte requested = 0; requested <= 2; requested++)
            {
                string state = " requested=" + requested;
                Check(DifficultyModesPolicy.CanLobbyOverrideAlreadyPaidChallenge(requested, 0), "unpaid" + state);
                Check(DifficultyModesPolicy.CanLobbyOverrideAlreadyPaidChallenge(requested, 1) == (requested == 1), "paid standard" + state);
                Check(DifficultyModesPolicy.CanLobbyOverrideAlreadyPaidChallenge(requested, 2) == (requested == 2), "paid double" + state);
            }
        }

        private static void PaidWhenLobbyOff(byte paid)
        {
            // Off cannot cancel Daisuke's purchase. The adopted tier is free even at the price boundary.
            string state = " lobby off, paid=" + paid;
            Check(!DifficultyModesPolicy.CanLobbyOverrideAlreadyPaidChallenge(0, paid), "cannot cancel" + state);
            Check(DifficultyModesPolicy.CanLobbyOverrideAlreadyPaidChallenge(paid, paid), "accept paid tier" + state);
            Check(DifficultyModesPolicy.ComputeChallengeModeCost(paid, paid, 29) == 0
                && DifficultyModesPolicy.ComputeChallengeModeCost(paid, paid, 30) == 0, "no second debit" + state);
            Check(DifficultyModesPolicy.IsConflictWithBossRush(paid, true, true, false), "adopted tier blocks rush" + state);
        }

        private static void SpecialModes()
        {
            for (byte mode = 0; mode <= 2; mode++)
            {
                string state = " mode=" + mode;
                Check(DifficultyModesPolicy.ShouldSuppressCustomDifficultyExtras(true, mode), "turbo" + state);
                Check(DifficultyModesPolicy.ShouldSuppressCustomDifficultyExtras(false, mode) == (mode != 0), "no turbo" + state);
                for (int rush = 0; rush <= 3; rush++)
                {
                    bool boss = (rush & 1) != 0;
                    bool super = (rush & 2) != 0;
                    Check(!DifficultyModesPolicy.IsConflictWithBossRush(mode, false, boss, super), "not frozen rush=" + rush + state);
                    Check(DifficultyModesPolicy.IsConflictWithBossRush(mode, true, boss, super) == (mode != 0 && rush != 0),
                        "frozen rush=" + rush + state);
                }
            }
        }

        private static void Snapshots()
        {
            // Rows: persistent off, standard, double. Columns include the temporary room (3).
            bool[,] accepted = {
                { true,  false, false, true  },
                { false, true,  false, false },
                { false, false, true,  false }
            };
            for (byte mode = 0; mode <= 2; mode++)
            {
                for (byte incoming = 0; incoming <= 3; incoming++)
                    Check(DifficultyModesPolicy.ShouldAcceptChallengeSnapshot(mode, incoming) == accepted[mode, incoming],
                        "snapshot persistent=" + mode + " incoming=" + incoming);
                Check(!DifficultyModesPolicy.ShouldAcceptChallengeSnapshot(mode, 255), "unknown snapshot mode=" + mode);
            }
        }

        private static void Refunds()
        {
            Check(DifficultyModesPolicy.ComputeRollbackRefund(20, 8, 12) == 12, "full debit");
            Check(DifficultyModesPolicy.ComputeRollbackRefund(20, 15, 12) == 5, "partial debit");
            Check(DifficultyModesPolicy.ComputeRollbackRefund(20, 20, 12) == 0, "no debit");
            Check(DifficultyModesPolicy.ComputeRollbackRefund(20, 22, 12) == 0, "balance increased");
            Check(DifficultyModesPolicy.ComputeRollbackRefund(20, 3, 12) == 12, "cap at price");
            Check(DifficultyModesPolicy.ComputeRollbackRefund(20, 8, 0) == 0, "free mode");
        }

        public static int Main()
        {
            Check(DifficultyModesPolicy.ChallengeOff == 0, "off id");
            Check(DifficultyModesPolicy.ChallengeStandard == 1, "standard id");
            Check(DifficultyModesPolicy.ChallengeDouble == 2, "double id");
            Unlocks(false, false, false, false);
            Unlocks(false, true, false, false);
            Unlocks(true, false, true, false);
            Unlocks(true, true, true, true);
            Prices(0, 6, 12);
            Prices(29, 6, 12);
            Prices(30, 1, 2);
            Prices(99, 1, 2);
            PaidSelection();
            PaidWhenLobbyOff(1);
            PaidWhenLobbyOff(2);
            SpecialModes();
            Snapshots();
            Refunds();
            Console.WriteLine("DIFFICULTY_MODES checks={0} passed={1} failed={2}", checks, checks - failures, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
