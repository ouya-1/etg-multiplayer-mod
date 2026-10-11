using System;
using System.Collections.Generic;

// Game-free counterexamples for the soak fixture's accounting rules.  The
// adversarial review (2026-09-11, section 7 action 1) requires that a target
// cell behind a wall, a sealed door, a room that never clears and a descend
// without a real floor change all make the fixture FAIL rather than inflate
// its counters, and that a normal tier with frameP50=16ms / rxP99=5ms fails
// the absolute receive budget.
//
// The helpers here are pure .NET; the same class is compiled into the smoke
// test plugin (so the in-game smoke run covers them) and into a standalone
// console runner (tools/FixtureCounterexampleRunner.cs) so the rules can be
// checked without starting the game.
public static class StutterFixtureCounterexamples
{
    public static void Run(Action<string, bool> check)
    {
        if (check == null) return;

        // ---- 1. target cell behind a wall: walking is not arrival ----
        StutterFixtureAccounting.WalkObservation behindWall =
            new StutterFixtureAccounting.WalkObservation();
        behindWall.inTargetRoom = false;
        behindWall.sameArea = false;
        check("counterexample: a target spot beyond a wall is not arrival",
            !StutterFixtureAccounting.WalkArrived(behindWall));
        StutterFixtureAccounting.WalkObservation entered =
            new StutterFixtureAccounting.WalkObservation();
        entered.inTargetRoom = true;
        check("control: a native room entry is arrival",
            StutterFixtureAccounting.WalkArrived(entered));
        StutterFixtureAccounting.WalkObservation sameAreaOnly =
            new StutterFixtureAccounting.WalkObservation();
        sameAreaOnly.sameArea = true;
        check("control: the same room area counts as arrival",
            StutterFixtureAccounting.WalkArrived(sameAreaOnly));

        // ---- 2. sealed door: cannot count as cleared ----
        StutterFixtureAccounting.RoomVisit sealedVisit = Visit(true, true, false, true);
        check("counterexample: a still-sealed room is not a clear",
            !StutterFixtureAccounting.CountsAsCleared(sealedVisit));

        // ---- 3. never clears: the combat timeout is not a clear ----
        StutterFixtureAccounting.RoomVisit timeoutVisit = Visit(true, false, false, true);
        check("counterexample: a combat timeout with live enemies is not a clear",
            !StutterFixtureAccounting.CountsAsCleared(timeoutVisit));

        // ---- 4. warp / recovery is diagnostics only, never an entry ----
        StutterFixtureAccounting.RoomVisit warpVisit = Visit(false, true, true, true);
        check("counterexample: a warped-into room is not counted as cleared",
            !StutterFixtureAccounting.CountsAsCleared(warpVisit));

        // ---- 5. a plan that survived a floor change is void ----
        StutterFixtureAccounting.RoomVisit staleFloorVisit = Visit(true, true, true, false);
        check("counterexample: a room cleared after a floor change is not counted",
            !StutterFixtureAccounting.CountsAsCleared(staleFloorVisit));

        StutterFixtureAccounting.RoomVisit realClear = Visit(true, true, true, true);
        check("control: a walked-in, unsealed, cleared room is a clear",
            StutterFixtureAccounting.CountsAsCleared(realClear));

        // ---- 6. descend requires a real floor generation advance ----
        check("counterexample: no elevator / no floor change is not a descend",
            !StutterFixtureAccounting.CountsAsDescended(3, 3));
        check("counterexample: a descend-timeout with an unchanged counter is not a descend",
            !StutterFixtureAccounting.CountsAsDescended(3, 2));
        check("control: a real floor change is a descend",
            StutterFixtureAccounting.CountsAsDescended(3, 4));
        // A warped entry can still be a room the party really cleared (real
        // fight, doors open, same floor) - that is what the gameplay soak's
        // load acceptance counts - but it is never a native-entry clear, which
        // is the subset the soak also requires at least one of.
        StutterFixtureAccounting.RoomVisit warpedClear = Visit(false, true, true, true);
        check("a warped-entry room that was really cleared counts as a real clear",
            StutterFixtureAccounting.CountsAsReallyCleared(warpedClear));
        check("counterexample: a warped-entry clear is not a native clear",
            !StutterFixtureAccounting.CountsAsCleared(warpedClear));
        check("counterexample: a sealed room is not a real clear either",
            !StutterFixtureAccounting.CountsAsReallyCleared(Visit(false, true, false, true)));

        // ---- 7. normal-tier receive budget has no frame-rate exemption ----
        StutterFixtureAccounting.NormalGateInputs slow =
            Gates(16.0, 1.5, 5.0, 5.0);
        List<string> slowFailures = StutterFixtureAccounting.NormalGateViolations(slow);
        check("counterexample: frameP50=16ms with rxP99=5ms must FAIL the normal tier",
            Contains(slowFailures, "receive p99"));
        StutterFixtureAccounting.NormalGateInputs inside =
            Gates(16.0, 1.5, 3.5, 5.0);
        List<string> insideFailures = StutterFixtureAccounting.NormalGateViolations(inside);
        check("control: frameP50=16ms with rxP99=3.5ms passes the normal tier",
            !Contains(insideFailures, "receive p99"));
        check("control: a healthy normal-tier measurement has no violations",
            insideFailures.Count == 0);
        StutterFixtureAccounting.NormalGateInputs p95 =
            Gates(16.0, 2.5, 3.5, 5.0);
        check("counterexample: rxP95 above 2ms still fails",
            Contains(StutterFixtureAccounting.NormalGateViolations(p95), "receive p95"));
        StutterFixtureAccounting.NormalGateInputs business =
            Gates(16.0, 1.5, 3.5, 5.0);
        business.businessP99 = 90.0;   // reported, not gated: the measured cost of
        check("control: a reported business wait is not itself a normal-tier failure",
            !Contains(StutterFixtureAccounting.NormalGateViolations(business), "business"));
        business.hitQueuePeak = 25;
        check("counterexample: a deferred hit queue deeper than two frames of drain fails",
            Contains(StutterFixtureAccounting.NormalGateViolations(business), "hit queue depth"));
        StutterFixtureAccounting.NormalGateInputs envQueue =
            Gates(16.0, 1.5, 3.5, 5.0);
        envQueue.envQueuePeak = 7;   // budget is 3/frame, so two frames of drain is 6
        check("counterexample: a deferred environment queue deeper than two frames of drain fails",
            Contains(StutterFixtureAccounting.NormalGateViolations(envQueue), "environment queue depth"));
        StutterFixtureAccounting.NormalGateInputs overflow =
            Gates(16.0, 1.5, 3.5, 5.0);
        overflow.reliableQueueRejects = 3;
        check("counterexample: a reliable queue overflow fails the normal tier",
            Contains(StutterFixtureAccounting.NormalGateViolations(overflow), "reliable queue"));
        StutterFixtureAccounting.NormalGateInputs stall =
            Gates(16.0, 1.5, 3.5, 5.0);
        stall.netStalls = 1;
        check("counterexample: a mod-attributed long frame fails regardless of percentiles",
            Contains(StutterFixtureAccounting.NormalGateViolations(stall), "attributed"));
        // ---- 7b. per-frame receive budget: accumulation fails, a single
        // acknowledged native call does not ----
        StutterFixtureAccounting.NormalGateInputs accumulate =
            Gates(16.0, 1.5, 3.5, 5.0);
        accumulate.frameWorkOverBudgetFrames = 2;
        accumulate.frameWorkExplainedFrames = 9;
        check("counterexample: frames over the 4ms receive budget with unexplained work must FAIL",
            Contains(StutterFixtureAccounting.NormalGateViolations(accumulate), "over the 4ms budget"));
        StutterFixtureAccounting.NormalGateInputs singleItem =
            Gates(16.0, 1.5, 3.5, 5.0);
        singleItem.frameWorkOverBudgetFrames = 0;
        singleItem.frameWorkExplainedFrames = 11;
        check("control: explained native overruns are recorded, not a normal-tier failure",
            StutterFixtureAccounting.NormalGateViolations(singleItem).Count == 0);

        // ---- 8. a soak window has to be real play ----
        check("counterexample: a 20 minute window with 10 minutes of play is not valid",
            !StutterFixtureAccounting.HasValidPlay(1200.0, 600.0, 30.0));
        check("counterexample: a window dominated by wall bumping is not valid",
            !StutterFixtureAccounting.HasValidPlay(1200.0, 1150.0, 200.0));
        check("control: a window of real play is valid",
            StutterFixtureAccounting.HasValidPlay(1200.0, 1140.0, 30.0));
    }

    private static StutterFixtureAccounting.RoomVisit Visit(bool native, bool cleared, bool unsealed, bool sameFloor)
    {
        StutterFixtureAccounting.RoomVisit visit = new StutterFixtureAccounting.RoomVisit();
        visit.nativeEntry = native;
        visit.enemiesCleared = cleared;
        visit.doorsUnsealed = unsealed;
        visit.sameFloor = sameFloor;
        return visit;
    }

    private static StutterFixtureAccounting.NormalGateInputs Gates(double frameP50, double rxP95, double rxP99, double frameP95)
    {
        StutterFixtureAccounting.NormalGateInputs g = new StutterFixtureAccounting.NormalGateInputs();
        g.seconds = 120.0;
        g.frames = 24000;
        g.stalls50 = 0;
        g.stallAllowance = StutterFixtureAccounting.StallAllowance(g.frames);
        g.frameP50 = frameP50;
        g.frameP95 = frameP95;
        g.pluginP95 = 1.0;
        g.pluginP99 = 6.0;
        g.rxP95 = rxP95;
        g.rxP99 = rxP99;
        g.delayP95 = 5.0;
        g.delayP99 = 10.0;
        g.netStalls = 0;
        return g;
    }

    private static bool Contains(List<string> failures, string fragment)
    {
        for (int i = 0; i < failures.Count; i++)
            if (failures[i].IndexOf(fragment, StringComparison.Ordinal) >= 0) return true;
        return false;
    }
}
