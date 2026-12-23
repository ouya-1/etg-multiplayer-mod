using System;

// R6-P10 legacy reference (plan 9.4 step 4/8).  This is the *pre-R6-P10* scheduling
// rule in its smallest honest form, as it existed before the per-peer stream
// ledger: the class share is the only gate, and whoever asks first in a frame is
// served.  There is no per-stream wait, no deficit credit and no escalation, so a
// peer that is refused every frame has nothing that remembers it.  The offline case
// drives this reference and the shipped governor with the same two-peer queue shape
// and requires them to disagree: the reference must let the second stream starve
// (refused far past the urgency threshold while the first is served every frame),
// and the shipped rule must not.
public static class R6LegacyCreditReference
{
    public sealed class LegacyClassOnlyScheduler
    {
        private readonly double shareMs;
        private readonly double stepMs;
        private double usedMs;
        public long firstGrants;
        public long secondRefusals;
        public long secondGrants;

        public LegacyClassOnlyScheduler(double shareMs, double stepMs)
        {
            this.shareMs = shareMs;
            this.stepMs = stepMs;
        }

        public void BeginFrame()
        {
            usedMs = 0.0;
        }

        public bool TryStep()
        {
            if (usedMs + stepMs > shareMs) return false;
            usedMs += stepMs;
            return true;
        }

        // First caller of the frame, then second caller: the old rule serves the
        // first until the share is spent and refuses the second with no memory.
        public void Frame()
        {
            BeginFrame();
            while (TryStep()) firstGrants++;
            if (!TryStep()) secondRefusals++;
            else secondGrants++;
        }
    }

    // The counterexample in one call: in a single frame the first stream spends the
    // whole class share and the second is refused - with no ledger entry recording
    // why or for how long, which is exactly what step 4 forbids.
    public static bool LegacyStarvesSecondStream()
    {
        LegacyClassOnlyScheduler legacy = new LegacyClassOnlyScheduler(0.05, 0.02);
        legacy.Frame();
        return legacy.firstGrants >= 2 && legacy.secondGrants == 0 && legacy.secondRefusals == 1;
    }

    // Across many frames the old rule keeps the second stream at zero grants while
    // the first is served every frame: the wait never becomes a priority, so the
    // pre-fix shape is not a bounded-wait scheduler at all.
    public static bool LegacyKeepsSecondStreamAtZero()
    {
        LegacyClassOnlyScheduler legacy = new LegacyClassOnlyScheduler(0.05, 0.02);
        for (int frame = 0; frame < 60; frame++) legacy.Frame();
        return legacy.firstGrants >= 120 && legacy.secondGrants == 0 && legacy.secondRefusals == 60;
    }
}
