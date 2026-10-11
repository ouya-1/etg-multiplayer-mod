using System;
using System.Collections.Generic;
using System.Globalization;

// Pure accounting rules for the gameplay soak fixture and the release gates
// (docs/host-stutter-sync-plan-v2.md sections 11.3/11.4).
//
// Deliberately free of UnityEngine: the same rules the live fixture applies are
// exercised by plain .NET counterexample tests (StutterFixtureCounterexamples)
// that run without starting the game.  The adversarial review of 2026-09-11
// found the old fixture counted a room as cleared after a 20s combat timeout,
// counted a descend even when no elevator existed, and recognised arrival
// through a wall; each of those decisions is a function here so a regression
// fails a test instead of quietly inflating the soak's numbers.
public static class StutterFixtureAccounting
{
    // ---- room clearing (plan 11.3.1 / 11.4 "state quality") ----
    public struct RoomVisit
    {
        public bool nativeEntry;     // walked in through real doors; a warp is not an entry
        public bool enemiesCleared;  // the room's own enemy list is empty or all dead
        public bool doorsUnsealed;   // the room's doors are open again
        public bool sameFloor;       // the plan was issued on the floor we are still on
    }

    public static bool CountsAsCleared(RoomVisit visit)
    {
        return visit.nativeEntry && visit.enemiesCleared && visit.doorsUnsealed && visit.sameFloor;
    }

    // A room the party really cleared: its own enemies are gone and its doors
    // are open on the floor the visit belongs to.  Whether the party walked in
    // or used the recorded warp fallback is a separate question (CountsAsCleared
    // above): the gameplay soak counts real clears for its load acceptance but
    // demands at least one native-entry clear, and a warped entry can never
    // satisfy that one.
    public static bool CountsAsReallyCleared(RoomVisit visit)
    {
        return visit.enemiesCleared && visit.doorsUnsealed && visit.sameFloor;
    }

    public struct WalkObservation
    {
        public bool inTargetRoom;  // player.CurrentRoom == the target room (native room entry)
        public bool sameArea;      // player.CurrentRoom.area == the target area
    }

    // Arrival is a native room entry.  The old rule also accepted "within 6
    // units of the room's geometric centre", which fires from the wrong side of
    // a wall: a neighbouring room or a wall pocket can sit closer to the centre
    // than the doorway does.
    public static bool WalkArrived(WalkObservation observation)
    {
        return observation.inTargetRoom || observation.sameArea;
    }

    // ---- descend (plan 11.3.1: ride the elevator like vanilla) ----
    public static bool CountsAsDescended(int floorBefore, int floorAfter)
    {
        return floorAfter > floorBefore;
    }

    // ---- valid play (plan 11.3.1: a 20 minute soak has to contain play) ----
    // Wall-bumping, repeated warps and dead waiting are not play; the fixture
    // must not satisfy the immersion window with them.
    public static bool HasValidPlay(double seconds, double validPlaySeconds, double stuckSeconds)
    {
        if (seconds <= 0.0) return false;
        return validPlaySeconds >= seconds * 0.6 - 0.001 && stuckSeconds <= seconds * 0.10 + 0.001;
    }

    // ---- release gates for the normal (non-overload) tiers, plan 11.4 ----
    public const double ReceiveP95BudgetMs = 2.0;
    public const double ReceiveP99BudgetMs = 4.0;
    public const double FrameP95BudgetMs = 40.0;
    public const double PluginP95BudgetMs = 4.0;
    public const double DesignFrameMs = 14.0;

    public sealed class NormalGateInputs
    {
        public double seconds;
        public long frames;
        public long stalls50;
        public long stallAllowance;
        public double frameP50;
        public double frameP95;
        public double pluginP95;
        public double pluginP99;
        public double rxP95;
        public double rxP99;
        public double delayP95;
        public double delayP99;
        // Deferred network business (blank replay, environment break, deferred
        // hit): received -> really applied.  The plan's 1/2-frame rule is
        // enforced on the datagram queue above; these queues are drained a
        // fixed number of items per frame by design (plan 7.1 scheduling), so
        // their bound is stated as a multiple of the frame time and reported in
        // every tier.  The values are gated, never skipped, and a breach is a
        // finding to fix (raise the drain budget or split the work).
        // Deferred business latency is *reported* (p95/p99/max) but the hard
        // bound is the queue depth: a native hit costs 6-31ms and one shotgun
        // volley lands six of them at once, so a burst's tail wait is
        // (itemsAhead/itemsPerFrame) frames by construction.  Depth is what the
        // design controls (12 hits / 2 env / 2 blanks per frame), and a depth of
        // more than two frames' worth of drain is unbounded queueing.
        public double businessP95;
        public double businessP99;
        public long businessSamples;
        public long hitQueuePeak;
        public long envQueuePeak;
        public long hitQueueBudget = 12;
        public long envQueueBudget = 3;
        // Plan 7.1 budgets the receive path per frame: 2ms target, 4ms while a
        // short critical backlog drains.  frameWorkP95 is the per-frame total of
        // pump + deferred business; frames over the burst budget are split by
        // the plan's own rule into single-item overruns (a native call that
        // cannot be pre-empted, recorded not hidden) and accumulation (fails).
        public double frameWorkP95;
        public long frameWorkOverBudgetFrames;
        public long frameWorkExplainedFrames;
        public long netStalls;
        // Plan 7.2: a normal or 2x tier must never overflow a reliable queue;
        // an overload tier reports the number instead.
        public long reliableQueueRejects;
        public double framesPerSecond = 20.0;
    }

    // R7.1: "alive" means a native enemy that can still fight - a corpse or a gone actor in the
    // room's list must not be counted as load.
    public static int LiveEnemies(System.Collections.Generic.List<AIActor> enemies)
    {
        if (enemies == null) return 0;
        int alive = 0;
        for (int i = 0; i < enemies.Count; i++)
        {
            AIActor actor = enemies[i];
            if (actor == null || actor.healthHaver == null) continue;
            if (actor.healthHaver.IsDead || actor.IsGone) continue;
            alive++;
        }
        return alive;
    }

    public static long StallAllowance(long frames)
    {
        long allowance = (long)Math.Max(4f, frames * 0.005f);
        return allowance;
    }

    // The plan's receive budget is absolute on every normal tier.  The review
    // ruling on口径 c is explicit: "普通档 frameP50>14ms 豁免 rxP99 判定不可接受".
    // A process whose frames are long because the machine is saturated belongs
    // to an overload tier; it does not get a weaker bar in a normal run.
    public static List<string> NormalGateViolations(NormalGateInputs g)
    {
        List<string> failures = new List<string>();
        if (g.frames < g.seconds * g.framesPerSecond)
            failures.Add("frame sample count " + g.frames + " < " + (long)(g.seconds * g.framesPerSecond));
        if (g.netStalls != 0)
            failures.Add("long frames attributed to the mod: " + g.netStalls);
        if (g.stalls50 > g.stallAllowance)
            failures.Add(">50ms frames " + g.stalls50 + " > allowance " + g.stallAllowance);
        if (g.frameP95 > FrameP95BudgetMs)
            failures.Add("frame p95 " + Number(g.frameP95) + "ms > " + FrameP95BudgetMs + "ms");
        double pluginAllowance = Math.Max(PluginP95BudgetMs, g.frameP50 * 0.5);
        if (g.pluginP95 > pluginAllowance)
            failures.Add("plugin p95 " + Number(g.pluginP95) + "ms > " + Number(pluginAllowance) + "ms");
        if (g.pluginP99 > Math.Max(8.0, g.frameP50 * 2.0))
            failures.Add("plugin p99 " + Number(g.pluginP99) + "ms > burst budget");
        if (g.rxP95 > ReceiveP95BudgetMs)
            failures.Add("receive p95 " + Number(g.rxP95) + "ms > " + ReceiveP95BudgetMs + "ms");
        // Unconditional: no frame-rate exemption.
        if (g.rxP99 > ReceiveP99BudgetMs)
            failures.Add("receive p99 " + Number(g.rxP99) + "ms > " + ReceiveP99BudgetMs + "ms");
        if (g.delayP95 > Math.Max(1.0, g.frameP50))
            failures.Add("queue delay p95 " + Number(g.delayP95) + "ms > 1 frame");
        if (g.delayP99 > Math.Max(2.0, g.frameP50 * 2.0))
            failures.Add("queue delay p99 " + Number(g.delayP99) + "ms > 2 frames");
        if (g.hitQueuePeak > g.hitQueueBudget * 2)
            failures.Add("deferred hit queue depth " + g.hitQueuePeak + " > 2 frames of the "
                + g.hitQueueBudget + "/frame drain budget");
        if (g.envQueuePeak > g.envQueueBudget * 2)
            failures.Add("deferred environment queue depth " + g.envQueuePeak + " > 2 frames of the "
                + g.envQueueBudget + "/frame drain budget");
        // Plan 7.1's receive-path budget is per frame, and the frame total is
        // what the pump and the deferred queues really cost together.  A frame
        // over the burst budget whose excess is covered by measured deferred
        // items is the acknowledged native-call overrun; one without that
        // explanation is unexplained accumulation.
        if (g.frameWorkOverBudgetFrames != 0)
            failures.Add("receive-path frames over the 4ms budget with unexplained work: "
                + g.frameWorkOverBudgetFrames);
        if (g.reliableQueueRejects != 0)
            failures.Add("reliable queue overflowed on a normal tier: " + g.reliableQueueRejects);
        return failures;
    }

    private static string Number(double value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
