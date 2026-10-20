using System;

namespace EtgMultiplayer
{
    // R1 (plan 6.2): offline semantics of the extracted pure budget/expiry/integrity helpers.
    // Every Expect is a contract the staged install relies on; a semantic mutation of the
    // extracted class must make at least one of them fail.
    public partial class EtgMultiplayerPlugin
    {
        private static int budgetFailures;

        private static void Expect(bool condition, string name)
        {
            if (condition) return;
            budgetFailures++;
            Console.WriteLine("BUDGET_FAIL " + name);
        }

        internal static int Main()
        {
            Expect(!GoopBaselineBudgetMath.SoftBudgetReached(3.49f, 3.5f), "soft-before");
            Expect(GoopBaselineBudgetMath.SoftBudgetReached(3.5f, 3.5f), "soft-exact");
            Expect(GoopBaselineBudgetMath.SoftBudgetReached(3.51f, 3.5f), "soft-after");
            Expect(!GoopBaselineBudgetMath.HardBudgetReached(5.5f, 5.5f), "hard-exact-not-over");
            Expect(GoopBaselineBudgetMath.HardBudgetReached(5.51f, 5.5f), "hard-over");
            Expect(GoopBaselineBudgetMath.BatchCells(40, 32) == 32, "batch-cap");
            Expect(GoopBaselineBudgetMath.BatchCells(3, 32) == 3, "batch-rest");
            Expect(GoopBaselineBudgetMath.BatchCells(0, 32) == 0, "batch-empty");
            Expect(!GoopBaselineBudgetMath.Expired(5.19f, 5f, 0.2f), "expiry-before");
            Expect(GoopBaselineBudgetMath.Expired(5.2f, 5f, 0.2f), "expiry-exact");
            Expect(GoopBaselineBudgetMath.Expired(6f, 5f, 0.2f), "expiry-after");
            Expect(!GoopBaselineBudgetMath.Expired(1e9f, float.MaxValue, 0.2f), "expiry-eternal");
            Expect(GoopBaselineBudgetMath.CoverageComplete(2, 1, 3), "coverage-sum");
            Expect(!GoopBaselineBudgetMath.CoverageComplete(2, 0, 3), "coverage-hole");
            Expect(!GoopBaselineBudgetMath.CoverageComplete(5, 0, 3), "coverage-over");
            Expect(GoopBaselineBudgetMath.ClaimInstalled(true, 0, 3, 3, 3, 2, 1, 3), "claim-ok");
            Expect(!GoopBaselineBudgetMath.ClaimInstalled(false, 0, 3, 3, 3, 3, 0, 3), "claim-id");
            Expect(!GoopBaselineBudgetMath.ClaimInstalled(true, 1, 3, 3, 3, 3, 0, 3), "claim-dropped");
            Expect(!GoopBaselineBudgetMath.ClaimInstalled(true, 0, 2, 3, 3, 3, 0, 3), "claim-unseen");
            Expect(!GoopBaselineBudgetMath.ClaimInstalled(true, 0, 3, 3, 2, 3, 0, 3), "claim-partial-write");
            Expect(!GoopBaselineBudgetMath.ClaimInstalled(true, 0, 3, 3, 3, 1, 1, 3), "claim-hole");
            Expect(GoopBaselineBudgetMath.MinTicksUpperBound(7000, 128) == 58, "ticks-7000");
            Expect(GoopBaselineBudgetMath.MinTicksUpperBound(0, 128) == 3, "ticks-empty");
            Console.WriteLine(budgetFailures == 0 ? "BUDGET PASS" : "BUDGET FAIL");
            return budgetFailures == 0 ? 0 : 1;
        }
    }
}
