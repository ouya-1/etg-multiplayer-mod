// R6 offline reference: the accounting the review found before this batch.
//
// Two defects, both reproduced here so the new case can show a real counterexample
// on the same trace instead of only asserting the new behaviour:
//   1. phase times were summed as they came, so an interval nested inside another
//      phase was counted twice and the reported "work" exceeded the wall clock;
//   2. the per-frame budget was re-armed inside every Tick, so a frame could
//      consume an unbounded number of budgets while `over budget` stayed zero.
public static class R6LegacyBudgetReference
{
    // Defect 1: plain sum over every interval, nested or not.
    public static double SummedMs(double[] intervalMs)
    {
        double total = 0.0;
        for (int i = 0; i < intervalMs.Length; i++) total += intervalMs[i];
        return total;
    }

    // Defect 2: the budget a legacy consumer saw.  Whatever the frame already
    // spent, a new Tick handed out the full budget again.
    public static double RearmedBudgetMs()
    {
        return 4.0;
    }

    // ...and therefore the legacy accounting never classified a frame as
    // accumulation, no matter how much work it contained.
    public static bool ReportsAccumulation()
    {
        return false;
    }

    // Defect 3 (plan 9.3 Materialization): replica creation had no per-frame quota.
    // Every packet handled in one frame became an object in that same frame, so a
    // burst was charged to one frame with no deferral and no accounting.
    public static int LegacyCreateLimit(int createClass)
    {
        return int.MaxValue;
    }

    public static bool LegacyDefersCreation(int createClass, int alreadyCreatedThisFrame)
    {
        return false;
    }

    // The legacy view of a frame: sum of intervals and a budget that cannot be
    // exhausted.  Used as the counterexample for the plan 9.2 union/exclusive and
    // single-budget rules.
    public sealed class LegacyFrame
    {
        private double summedMs;
        public void AddInterval(double ms) { summedMs += ms; }
        public double ReportedMs { get { return summedMs; } }
        public double RemainingAfterTicks(int ticks) { return RearmedBudgetMs(); }
        public bool OverBudget { get { return ReportsAccumulation(); } }
    }

    // Defect 4 (plan 9.3 control/terminal fence + bulk baseline, 9.6 R6-P03): the
    // legacy consumer had no per-class reservation at all.  Three consequences on
    // the same trace the new case drives:
    //   * control work had no share of its own, so an ACK competed with a bulk
    //     transfer for the same budget and was deferred with it;
    //   * a bulk step the frame refused was dropped instead of resumed, so a long
    //     transfer stopped making progress under pressure (no minimum service);
    //   * a baseline install report was accepted without checking it against a
    //     baseline this host actually sent, so a half/bogus report counted as a
    //     receiver being at the snapshot.
    public static double LegacyControlReserveMs()
    {
        return 0.0;
    }

    public static bool LegacyResumesDeferredBulk()
    {
        return false;
    }

    public static bool LegacyAcceptsUnverifiedBaselineReport()
    {
        return true;
    }

    public sealed class LegacyBulkTransfer
    {
        private int pending;
        public LegacyBulkTransfer(int pendingSteps) { pending = pendingSteps; }
        public int Pending { get { return pending; } }
        // A frame out of budget dropped whatever was left of the transfer.
        public void RefuseForBudget() { pending = 0; }
        public double ControlReserveMs { get { return LegacyControlReserveMs(); } }
    }

    // Defect 5 (plan 9.4 step 7 / R6-P04): the legacy frame stayed "within budget"
    // because the expensive native call ran outside the timed region.  The call
    // still happened, it was just not counted - so the frame data never contained
    // the real duration and nothing was ever marked unschedulable.
    public static bool LegacyMarksUnschedulable()
    {
        return false;
    }

    public sealed class LegacyTimedRegion
    {
        private double measuredMs;
        public void Measure(double ms) { measuredMs += ms; }
        // The 30ms native call: it runs, and the timer never sees it.
        public void RunOutsideTimer(double ms) { }
        public double ReportedMs { get { return measuredMs; } }
        public bool MarksUnschedulable { get { return LegacyMarksUnschedulable(); } }
    }
}
