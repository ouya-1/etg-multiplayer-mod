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
            Expect(!GoopBaselineBudgetMath.SoftBudgetReached(2.99f, 3.0f), "soft-before");
            Expect(GoopBaselineBudgetMath.SoftBudgetReached(3.0f, 3.0f), "soft-exact");
            Expect(GoopBaselineBudgetMath.SoftBudgetReached(3.01f, 3.0f), "soft-after");
            Expect(!GoopBaselineBudgetMath.HardBudgetReached(4.5f, 4.5f), "hard-exact-not-over");
            Expect(GoopBaselineBudgetMath.HardBudgetReached(4.51f, 4.5f), "hard-over");
            Expect(GoopBaselineBudgetMath.BatchCells(40, 16) == 16, "batch-cap");
            Expect(GoopBaselineBudgetMath.BatchCells(3, 16) == 3, "batch-rest");
            Expect(GoopBaselineBudgetMath.BatchCells(0, 16) == 0, "batch-empty");
            Expect(!GoopBaselineBudgetMath.Expired(5.19f, 5f, 0.2f), "expiry-before");
            Expect(GoopBaselineBudgetMath.Expired(5.2f, 5f, 0.2f), "expiry-exact");
            Expect(GoopBaselineBudgetMath.Expired(6f, 5f, 0.2f), "expiry-after");
            Expect(!GoopBaselineBudgetMath.Expired(1e9f, float.MaxValue, 0.2f), "expiry-eternal");
            // R4 (V3): coverage counts covered + accepted-expired + accepted-removed.
            Expect(GoopBaselineBudgetMath.CoverageComplete(2, 1, 0, 3), "coverage-sum");
            Expect(GoopBaselineBudgetMath.CoverageComplete(1, 1, 1, 3), "coverage-removed");
            Expect(!GoopBaselineBudgetMath.CoverageComplete(2, 0, 0, 3), "coverage-hole");
            Expect(!GoopBaselineBudgetMath.CoverageComplete(5, 0, 0, 3), "coverage-over");
            // R4 (V3): a short write is explained by acceptedRemoved within the cap; more than
            // the cap, dropped cells, a different id or a missing manager still refuse.
            Expect(GoopBaselineBudgetMath.ClaimInstalled(true, 0, 3, 3, 2, 0, 1, 3, false), "claim-removed");
            Expect(GoopBaselineBudgetMath.ClaimInstalled(true, 0, 3, 3, 1, 1, 1, 3, false), "claim-removed-expired");
            Expect(GoopBaselineBudgetMath.ClaimInstalled(true, 0, 16, 16, 8, 0, 8, 16, false), "claim-removed-at-cap");
            Expect(!GoopBaselineBudgetMath.ClaimInstalled(true, 0, 16, 16, 7, 0, 9, 16, false), "claim-removed-over-cap");
            Expect(!GoopBaselineBudgetMath.ClaimInstalled(true, 0, 3, 3, 3, 3, 0, 3, true), "claim-manager-missing");
            Expect(!GoopBaselineBudgetMath.ClaimInstalled(false, 0, 3, 3, 3, 0, 0, 3, false), "claim-id");
            Expect(!GoopBaselineBudgetMath.ClaimInstalled(true, 1, 3, 3, 3, 0, 0, 3, false), "claim-dropped");
            Expect(!GoopBaselineBudgetMath.ClaimInstalled(true, 0, 2, 3, 3, 0, 0, 3, false), "claim-unseen");
            Expect(!GoopBaselineBudgetMath.ClaimInstalled(true, 0, 3, 3, 2, 0, 0, 3, false), "claim-hole");
            Expect(GoopBaselineBudgetMath.RemovedCap(0) == 8, "cap-empty");
            Expect(GoopBaselineBudgetMath.RemovedCap(100) == 8, "cap-small");
            Expect(GoopBaselineBudgetMath.RemovedCap(1000) == 20, "cap-percent");
            Expect(GoopBaselineBudgetMath.MinTicksUpperBound(7000, 128) == 58, "ticks-7000");
            Expect(GoopBaselineBudgetMath.MinTicksUpperBound(0, 128) == 3, "ticks-empty");
            // A1 (#252b): a manifest-sweep step ends when EITHER cap is reached (not both).
            Expect(!GoopBaselineBudgetMath.SweepStepFull(127, 128, 511, 512), "sweep-step-not-full");
            Expect(GoopBaselineBudgetMath.SweepStepFull(128, 128, 1, 512), "sweep-step-removes-full");
            Expect(GoopBaselineBudgetMath.SweepStepFull(0, 128, 512, 512), "sweep-step-keys-full");
            Console.WriteLine(budgetFailures == 0 ? "BUDGET PASS" : "BUDGET FAIL");
            return budgetFailures == 0 ? 0 : 1;
        }
    }
}
