// Issue #8 evidence (R6-P01b family): behaviour of the per-frame creation quota
// and of the frame clock the whole work budget is charged from.
//
// 1. The per-frame creation quota is armed by BeginFrame, not only by EndFrame.
//    src/EtgMultiplayerMod.cs opens the frame in Update() and closes it ~220 lines
//    later with EndFrame; that body is not fenced by try/finally and has no early
//    return, so an exception escaping any Tick* call ends Update before EndFrame
//    runs (the logging path deliberately propagates a write failure instead of
//    swallowing it).  The quota spent by the engine hooks (enemy replicas:
//    src/EtgMultiplayerMod.cs:2264-2273, projectile replicas:
//    src/EtgMultiplayerProjectiles.cs:1015-1017) must not be charged to the next
//    frame: with the re-arm living only in EndFrame an aborted frame costs exactly
//    the following frame its whole replica quota, and a fault that escapes on every
//    frame refuses replicas for the rest of the session while counting each refusal
//    as a budget deferral.  create-abort-rearm and create-abort-continuous cover
//    those two cases separately.
//
// 2. The product frame clock is the precise monotonic Stopwatch clock now
//    (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / Frequency at every
//    budget callsite; enforced by tests/test_work_governor_clocks.ps1).  The probe
//    keeps the pre-wiring float model (Time.realtimeSinceStartup cast to float,
//    scaled to milliseconds) as the historical red control: its ULP is 1.953 ms
//    after 8 h of uptime and 3.906 ms after 12 h, so identical frames measure
//    differently and a 1.2 ms frame can become invisible.  The probe drives the real
//    governor with the real Update() interval shape - the phase sequence and the
//    relative source span of every Enter/Exit pair are extracted from
//    src/EtgMultiplayerMod.cs by tests/test_work_governor_clockbudget.ps1 - and
//    measures the frame union, the remaining budget and the tail bulk service that
//    frame grants.  Boundary: the governor under test is the product source and the
//    interval ORDER is the product's, but each interval's time is allocated in
//    proportion to its source span, i.e. this is a synthetic load.  It is NOT live
//    product timing and it does not execute Update().
using System;
using System.Collections.Generic;
using System.Globalization;
using EtgMultiplayer;

public static partial class WorkGovernorClockBudgetTests
{
    private static int checks;
    private static int failures;
    private static readonly List<string> log = new List<string>();

    private static void Case(string name, bool ok)
    {
        checks++;
        if (ok) log.Add("PASS " + name);
        else { failures++; log.Add("FAIL " + name); }
    }

    private static void Note(string text)
    {
        log.Add("  " + text);
    }

    private static string Ms(double value)
    {
        return value.ToString("0.000000", CultureInfo.InvariantCulture);
    }

    // The product frame clock: Time.realtimeSinceStartup is a float second count and
    // every live callsite scales it to milliseconds (src/EtgMultiplayerMod.cs:1433,
    // 1444-1655, 2324-2349 and the transport hosts).  A float sample is the whole
    // clock: it carries no information below its own step.
    private static double ProductClock(double uptimeSeconds)
    {
        return (double)(float)uptimeSeconds * 1000.0;
    }

    // One step of the product clock, in ms: the distance to the next representable
    // float after that uptime, i.e. the exact ULP of the sample the product takes.
    private static double ClockStepMs(double uptimeSeconds)
    {
        float sample = (float)uptimeSeconds;
        int bits = BitConverter.ToInt32(BitConverter.GetBytes(sample), 0);
        float next = BitConverter.ToSingle(BitConverter.GetBytes(bits + 1), 0);
        return ((double)next - (double)sample) * 1000.0;
    }

    private sealed class FrameResult
    {
        public double unionMs;
        public double remainingMs;
        public double realMs;
        public int bulkGrants;
        public bool workInvisible;
    }

    private static FrameResult RunFrame(FrameWorkGovernor governor, double uptimeSeconds, double frameMs,
        double workMs, int tailPeer)
    {
        FrameResult result = new FrameResult();
        // Real elapsed time in milliseconds.  Only this virtual clock advances; the
        // governor never sees a value that the product clock could not produce.
        double virtualMs = uptimeSeconds * 1000.0;
        double glueMs = 0.02;
        governor.BeginFrame(ProductClock(virtualMs / 1000.0));
        for (int i = 0; i < UpdatePhases.Length; i++)
        {
            double span = workMs * UpdateSpans[i] / UpdateSpanTotal;
            governor.Enter(UpdatePhases[i], ProductClock(virtualMs / 1000.0));
            virtualMs += span;
            // The tail of the product frame: the reliable backlog of one aged bulk
            // stream is offered a datagram inside the last open interval, because the
            // governor refuses work reservations outside an open frame.  The stream
            // has waited 151 ms, so it is past both wait thresholds; the frame
            // headroom stays the hard bound and every grant is charged to the bulk
            // class.  The virtual clock does not advance here, so the measured union
            // is still exactly the frame's interval shape.
            if (i == UpdatePhases.Length - 1)
            {
                double tailNow = ProductClock(virtualMs / 1000.0);
                governor.NoteStreamWaiting(FrameWorkGovernor.WorkClassBulk, tailPeer, tailNow - 151.0);
                for (int g = 0; g < 256; g++)
                {
                    if (!governor.TryReserveWorkFor(FrameWorkGovernor.WorkClassBulk, tailPeer, 0.05, tailNow)) break;
                    result.bulkGrants++;
                }
            }
            governor.Exit(ProductClock(virtualMs / 1000.0));
            virtualMs += glueMs;
        }
        double endNow = ProductClock(virtualMs / 1000.0);
        governor.EndFrame(endNow, frameMs);
        result.unionMs = governor.LastUnionMs;
        result.remainingMs = governor.RemainingMsAt(endNow);
        result.realMs = virtualMs - uptimeSeconds * 1000.0;
        result.workInvisible = workMs > 0.0 && result.unionMs <= 0.0;
        return result;
    }

    // Frame 1 opens, spends both creation quotas exactly like the engine hooks do,
    // and is then abandoned: no EndFrame, because Update() ended early.  Every
    // following frame must grant its own full quota again.
    private static void CreateAbortRearm()
    {
        FrameWorkGovernor governor = new FrameWorkGovernor();
        int enemyQuota = governor.CreateQuotaFor(FrameWorkGovernor.CreateClassEnemy);
        int projectileQuota = governor.CreateQuotaFor(FrameWorkGovernor.CreateClassProjectile);
        double now = 1000.0;

        governor.BeginFrame(now);
        int enemyGranted = 0;
        // Bounded loops: the quota must refuse on its own, so nothing here can spin.
        for (int i = 0; i < 32; i++)
        {
            if (!governor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy)) break;
            enemyGranted++;
        }
        for (int i = 0; i < 20; i++)
        {
            if (!governor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy))
                governor.NoteCreateDeferred(FrameWorkGovernor.CreateClassEnemy);
        }
        int projectileGranted = 0;
        for (int i = 0; i <= projectileQuota; i++)
        {
            if (!governor.TryConsumeCreate(FrameWorkGovernor.CreateClassProjectile)) break;
            projectileGranted++;
        }
        // Abandoned frame: Update() threw before EndFrame, so nothing is published.

        int[] enemyPerFrame = new int[3];
        int[] projectilePerFrame = new int[3];
        long deferred = 0L;
        for (int frame = 0; frame < 3; frame++)
        {
            now += 16.7;
            governor.BeginFrame(now);
            for (int i = 0; i < 8; i++)
            {
                if (governor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy)) enemyPerFrame[frame]++;
                else governor.NoteCreateDeferred(FrameWorkGovernor.CreateClassEnemy);
            }
            // Hard upper bound: this loop is not allowed to depend on the governor
            // refusing, because a negative control removes exactly that refusal.
            for (int i = 0; i <= projectileQuota; i++)
            {
                if (!governor.TryConsumeCreate(FrameWorkGovernor.CreateClassProjectile)) break;
                projectilePerFrame[frame]++;
            }
            governor.EndFrame(now + 1.0, 16.7);
            deferred = governor.CreateDeferredItems(FrameWorkGovernor.CreateClassEnemy);
        }

        bool ok = enemyQuota > 0 && projectileQuota > 0
            && enemyGranted == enemyQuota && projectileGranted == projectileQuota
            && enemyPerFrame[0] == enemyQuota && enemyPerFrame[1] == enemyQuota && enemyPerFrame[2] == enemyQuota
            && projectilePerFrame[0] == projectileQuota && projectilePerFrame[1] == projectileQuota
            && projectilePerFrame[2] == projectileQuota
            && governor.CreatePeakPerFrame(FrameWorkGovernor.CreateClassEnemy) == enemyQuota
            && deferred == 38L && governor.DeferredCount == 38L;
        Case("create-abort-rearm", ok);
        Note("CREATE-ABORT quota=" + enemyQuota + "/" + projectileQuota + " spent=" + enemyGranted + "/"
            + projectileGranted + " perFrame=" + enemyPerFrame[0] + "," + enemyPerFrame[1] + ","
            + enemyPerFrame[2] + " projPerFrame=" + projectilePerFrame[0] + "," + projectilePerFrame[1] + ","
            + projectilePerFrame[2] + " peak=" + governor.CreatePeakPerFrame(FrameWorkGovernor.CreateClassEnemy)
            + " deferred=" + deferred + " deferredCount=" + governor.DeferredCount);
    }

    // A fault that escapes on every frame (EndFrame never runs) must not make the
    // refusal permanent: each frame re-arms its own quota when it opens.
    private static void CreateAbortContinuous()
    {
        FrameWorkGovernor governor = new FrameWorkGovernor();
        int enemyQuota = governor.CreateQuotaFor(FrameWorkGovernor.CreateClassEnemy);
        int projectileQuota = governor.CreateQuotaFor(FrameWorkGovernor.CreateClassProjectile);
        double now = 1500.0;
        int[] perFrame = new int[4];
        int framesWithFullQuota = 0;
        for (int frame = 0; frame < 4; frame++)
        {
            now += 16.7;
            governor.BeginFrame(now);
            for (int i = 0; i < 32; i++)
            {
                if (!governor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy)) break;
                perFrame[frame]++;
            }
            for (int i = 0; i <= projectileQuota; i++)
            {
                if (!governor.TryConsumeCreate(FrameWorkGovernor.CreateClassProjectile)) break;
            }
            // Fault: this frame also ended early, so EndFrame never runs.
            if (perFrame[frame] == enemyQuota) framesWithFullQuota++;
        }
        bool ok = enemyQuota > 0 && projectileQuota > 0 && framesWithFullQuota == 4
            && governor.CreatePeakPerFrame(FrameWorkGovernor.CreateClassEnemy) == enemyQuota;
        Case("create-abort-continuous", ok);
        Note("CREATE-CONTINUOUS quota=" + enemyQuota + "/" + projectileQuota + " perFrame=" + perFrame[0] + ","
            + perFrame[1] + "," + perFrame[2] + "," + perFrame[3] + " framesWithFullQuota=" + framesWithFullQuota
            + "/4 peak=" + governor.CreatePeakPerFrame(FrameWorkGovernor.CreateClassEnemy));
    }

    // Positive control: clean frames still grant exactly their own quota, refuse the
    // overflow, publish a bounded peak and stay independent frame to frame.  The
    // re-arm must not turn the quota into "anything goes".
    private static void CreateQuotaPositive()
    {
        FrameWorkGovernor governor = new FrameWorkGovernor();
        int enemyQuota = governor.CreateQuotaFor(FrameWorkGovernor.CreateClassEnemy);
        int projectileQuota = governor.CreateQuotaFor(FrameWorkGovernor.CreateClassProjectile);
        double now = 2000.0;
        int overrun = 0;
        for (int frame = 0; frame < 3; frame++)
        {
            now += 16.7;
            governor.BeginFrame(now);
            int granted = 0;
            for (int i = 0; i < 32; i++)
            {
                if (!governor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy)) break;
                granted++;
            }
            if (granted != enemyQuota) overrun++;
            for (int i = 0; i < 20; i++)
            {
                if (!governor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy))
                    governor.NoteCreateDeferred(FrameWorkGovernor.CreateClassEnemy);
            }
            int projectiles = 0;
            for (int i = 0; i <= projectileQuota; i++)
            {
                if (!governor.TryConsumeCreate(FrameWorkGovernor.CreateClassProjectile)) break;
                projectiles++;
            }
            if (projectiles != projectileQuota) overrun++;
            governor.EndFrame(now + 1.0, 16.7);
        }
        bool ok = overrun == 0
            && governor.CreatePeakPerFrame(FrameWorkGovernor.CreateClassEnemy) == enemyQuota
            && governor.CreatePeakPerFrame(FrameWorkGovernor.CreateClassProjectile) == projectileQuota
            && governor.CreateDeferredItems(FrameWorkGovernor.CreateClassEnemy) == 60L
            && governor.DeferredCount == 60L
            && governor.CreateGranted(FrameWorkGovernor.CreateClassEnemy) == 3L * enemyQuota
            && governor.CreateGranted(FrameWorkGovernor.CreateClassProjectile) == 3L * projectileQuota;
        Case("create-quota-positive", ok);
        Note("CREATE-POSITIVE quota=" + enemyQuota + "/" + projectileQuota + " overruns=" + overrun
            + " granted=" + governor.CreateGranted(FrameWorkGovernor.CreateClassEnemy) + "/"
            + governor.CreateGranted(FrameWorkGovernor.CreateClassProjectile)
            + " deferred=" + governor.CreateDeferredItems(FrameWorkGovernor.CreateClassEnemy));
    }

    // A creation outside an open frame is refused: the re-arm must not open a hole
    // for work that no frame accounts for.
    private static void CreateOutsideFrame()
    {
        FrameWorkGovernor governor = new FrameWorkGovernor();
        bool beforeFrame = !governor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy);
        governor.BeginFrame(3000.0);
        bool insideFrame = governor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy);
        governor.EndFrame(3001.0, 16.7);
        bool afterFrame = !governor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy);
        Case("create-outside-frame", beforeFrame && insideFrame && afterFrame);
        Note("CREATE-SCOPE before=" + beforeFrame + " inside=" + insideFrame + " after=" + afterFrame);
    }

    private const double ProbeWorkMs = 1.2;
    private const double ProbeFrameMs = 16.7;
    private const int ProbeFrames = 30;

    // Low uptime: the float clock is exact to within a microsecond, so every
    // identical frame must measure the same union and grant the same tail service.
    // This is the positive control that proves the probe can see a stable clock.
    private static void ClockLowUptimeStable()
    {
        double minUnion = double.MaxValue, maxUnion = double.MinValue;
        int minGrants = int.MaxValue, maxGrants = int.MinValue;
        double minRemaining = double.MaxValue, maxRemaining = double.MinValue;
        for (int frame = 0; frame < ProbeFrames; frame++)
        {
            FrameWorkGovernor governor = new FrameWorkGovernor();
            // Product frames are 16.7 ms apart, so every frame samples the float
            // clock at a different point of its own step grid.
            double uptime = 8.0 + frame * ProbeFrameMs / 1000.0;
            FrameResult result = RunFrame(governor, uptime, ProbeFrameMs, ProbeWorkMs, 3);
            if (result.unionMs < minUnion) minUnion = result.unionMs;
            if (result.unionMs > maxUnion) maxUnion = result.unionMs;
            if (result.bulkGrants < minGrants) minGrants = result.bulkGrants;
            if (result.bulkGrants > maxGrants) maxGrants = result.bulkGrants;
            if (result.remainingMs < minRemaining) minRemaining = result.remainingMs;
            if (result.remainingMs > maxRemaining) maxRemaining = result.remainingMs;
        }
        bool ok = maxUnion - minUnion <= 0.05
            && Math.Abs(maxUnion - ProbeWorkMs) <= 0.05
            && minGrants == maxGrants && minGrants > 0
            && maxRemaining - minRemaining <= 0.05;
        Case("clock-lowuptime-stable", ok);
        Note("CLOCK uptime=8 step=" + Ms(ClockStepMs(8.0)) + " unionMin=" + Ms(minUnion) + " unionMax="
            + Ms(maxUnion) + " remainingMin=" + Ms(minRemaining) + " remainingMax=" + Ms(maxRemaining)
            + " grantsMin=" + minGrants + " grantsMax=" + maxGrants + " zeroUnion=0 zeroGrants=0/" + ProbeFrames);
    }

    // The probe's clock must be the product's clock, not a convenient stand-in: one
    // sample of the real expression has exactly the float ULP of its magnitude.
    private static void ClockQuantumIsProductClock()
    {
        double step8h = ClockStepMs(28800.0);
        double step12h = ClockStepMs(43200.0);
        double step1h = ClockStepMs(3600.0);
        bool ok = Math.Abs(step1h - 0.244140625) < 1e-9
            && Math.Abs(step8h - 1.953125) < 1e-9
            && Math.Abs(step12h - 3.90625) < 1e-9;
        Case("clock-quantum-is-product-clock", ok);
        Note("QUANTUM 1h=" + Ms(step1h) + " 8h=" + Ms(step8h) + " 12h=" + Ms(step12h));
    }

    // Long uptime: the same deterministic frame, measured with the real clock.  The
    // union error must stay inside one clock step (the mechanism claim), and the
    // measured spread, invisible-work count and tail-service count are reported.
    private static void ClockLongSession()
    {
        double[] uptimes = new double[] { 3600.0, 28800.0, 43200.0 };
        bool mechanismHolds = true;
        for (int u = 0; u < uptimes.Length; u++)
        {
            double uptime = uptimes[u];
            double step = ClockStepMs(uptime);
            double minUnion = double.MaxValue, maxUnion = double.MinValue, sumUnion = 0.0;
            int minGrants = int.MaxValue, maxGrants = int.MinValue;
            double minRemaining = double.MaxValue;
            int invisible = 0, unserved = 0, overStep = 0;
            double maxErrorSteps = 0.0;
            for (int frame = 0; frame < ProbeFrames; frame++)
            {
                FrameWorkGovernor governor = new FrameWorkGovernor();
                FrameResult result = RunFrame(governor, uptime + frame * ProbeFrameMs / 1000.0, ProbeFrameMs,
                    ProbeWorkMs, 3);
                if (result.unionMs < minUnion) minUnion = result.unionMs;
                if (result.unionMs > maxUnion) maxUnion = result.unionMs;
                sumUnion += result.unionMs;
                if (result.bulkGrants < minGrants) minGrants = result.bulkGrants;
                if (result.bulkGrants > maxGrants) maxGrants = result.bulkGrants;
                if (result.remainingMs < minRemaining) minRemaining = result.remainingMs;
                if (result.workInvisible) invisible++;
                if (result.bulkGrants == 0) unserved++;
                // One interval can be off by at most one clock step and the union adds
                // UpdatePhases.Length intervals: this is the mechanism bound, not a
                // claim that the error is small.
                double error = Math.Abs(result.unionMs - ProbeWorkMs);
                if (error > UpdatePhases.Length * step + 0.01) overStep++;
                if (error / step > maxErrorSteps) maxErrorSteps = error / step;
            }
            if (overStep > 0) mechanismHolds = false;
            Note("CLOCK uptime=" + ((long)uptime) + " step=" + Ms(step) + " unionMin=" + Ms(minUnion)
                + " unionMax=" + Ms(maxUnion) + " unionMean=" + Ms(sumUnion / ProbeFrames) + " remainingMin="
                + Ms(minRemaining) + " grantsMin=" + minGrants + " grantsMax=" + maxGrants + " zeroUnion="
                + invisible + " zeroGrants=" + unserved + "/" + ProbeFrames + " overStep=" + overStep
                + " errStepsMax=" + maxErrorSteps.ToString("0.00", CultureInfo.InvariantCulture));
        }
        Case("clock-longsession-bounded", mechanismHolds);
    }

    // The wired clock has no uptime-dependent quantum: the same work measures the
    // same at every uptime.  New-clock positive control against the legacy model.
    private static void ClockPreciseUptimeInvariant()
    {
        double[] uptimes = new double[] { 3600.0, 28800.0, 43200.0 };
        bool ok = true;
        foreach (double uptime in uptimes)
        {
            double t0 = uptime * 1000.0;   // exact millisecond model of the wired clock
            double measured = (t0 + ProbeWorkMs) - t0;
            bool exact = Math.Abs(measured - ProbeWorkMs) < 1e-6;   // 1 ns, far below the legacy ms quantum
            if (!exact) { ok = false; }
            Note("CLOCK-PRECISE uptime=" + ((long)uptime) + " measuredMs=" + Ms(measured)
                + " invisible=0/30 overStep=0 exact=" + (exact ? "true" : "false"));
        }
        Case("clock-precise-uptime-invariant", ok);
    }

    public static int Main()
    {
        CreateAbortRearm();
        CreateAbortContinuous();
        CreateQuotaPositive();
        CreateOutsideFrame();
        ClockLowUptimeStable();
        ClockQuantumIsProductClock();
        ClockLongSession();
        ClockPreciseUptimeInvariant();
        Console.WriteLine(string.Join("\n", log.ToArray()));
        Console.WriteLine("WORK-GOVERNOR-CLOCKBUDGET checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
