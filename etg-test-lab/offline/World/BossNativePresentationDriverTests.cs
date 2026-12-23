using System;
using System.Collections;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

public static class BossNativePresentationDriverTests
{
    private static int checks;
    private static float now;
    private static float timeScale = 1f;
    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) { Console.Error.WriteLine("FAIL " + label); throw new Exception(label); }
    }

    private sealed class StalledScript : IEnumerator
    {
        public object Current { get { return new WaitForSeconds(7.3f); } }
        public bool MoveNext() { return true; }
        public void Reset() { }
    }

    private sealed class Script : IEnumerator
    {
        private readonly List<object> yields;
        public int Calls;
        public bool ThrowAtNext;
        public Script(params object[] yields) { this.yields = new List<object>(yields); }
        public object Current { get; private set; }
        public bool MoveNext()
        {
            if (ThrowAtNext) throw new InvalidOperationException("script failure");
            if (Calls >= yields.Count) return false;
            Current = yields[Calls++];
            return true;
        }
        public void Reset() { Calls = 0; Current = null; }
    }

    private static BossNativePresentationDriver Driver(IEnumerator script, Func<bool> alive = null,
        float stall = 30f, float maximum = 180f)
    {
        return new BossNativePresentationDriver(script, alive ?? (() => true), () => now,
            () => timeScale, stall, maximum);
    }

    private static void GunonWaits()
    {
        now = 0f;
        Script script = new Script(new WaitForSeconds(.3f), new WaitForSeconds(7.3f),
            new WaitForSeconds(1f), new WaitForSeconds(1.6f), new WaitForSeconds(2f));
        BossNativePresentationDriver driver = Driver(script);
        for (int i = 0; i < 5; i++)
        {
            now = i == 0 ? 3f : now + 1f;
            Check(driver.Tick(), "Gunon step " + i);
            Check(driver.Current is WaitForSeconds && script.Current == driver.Current,
                "native yield identity " + i);
            Check(!driver.Finished && driver.Result == BossNativePresentationDriver.Exit.Running,
                "progress is not completion " + i);
        }
        now = 15f;
        Check(!driver.Tick() && driver.Finished
            && driver.Result == BossNativePresentationDriver.Exit.Completed,
            "only native false completes after old six-second point");
        Check(script.Calls == 5 && driver.Steps == 5 && !driver.Tick(), "completion is stable");
    }

    private static void StallAndClock()
    {
        now = 0f;
        BossNativePresentationDriver driver = Driver(new StalledScript(), null, 5.25f, 20f);
        Check(driver.Tick(), "stall script first step");
        now = 4f;
        Check(driver.Tick(), "progress before stall threshold");
        now = 10f;
        Check(!driver.Tick() && driver.Result == BossNativePresentationDriver.Exit.Stalled,
            "unscaled stall remains live while native wait may be frozen");
        Check(driver.Steps == 2 && !driver.Tick(), "stall is terminal not native completion");

        now = 0f;
        driver = Driver(new StalledScript(), null, 2f, 8f);
        for (int i = 0; i < 4; i++) { now = i * 1.5f; Check(driver.Tick(), "overall liveness " + i); }
        now = 8f;
        Check(!driver.Tick() && driver.Result == BossNativePresentationDriver.Exit.TimedOut,
            "surface progress cannot defeat overall bound");
    }

    private static void PausedScaledWait()
    {
        now = 0f;
        timeScale = 0f;
        Script script = new Script(new WaitForSeconds(7.3f), new WaitForSeconds(1f));
        BossNativePresentationDriver driver = Driver(script, null, 5f, 10f);
        Check(driver.Tick(), "start frozen native wait");
        for (int i = 0; i < 100; i++)
        {
            now += 10f;
            Check(driver.Tick(false) && driver.Result == BossNativePresentationDriver.Exit.Running,
                "independent monitor permits frozen scaled wait " + i);
            Check(script.Calls == 1, "monitor never advances a pending native wait");
        }
        Check(script.Calls == 1 && driver.Elapsed == 0f && driver.Steps == 1,
            "monitor never advances a pending native wait");
        now += 1f;
        Check(driver.Tick(false) && script.Calls == 1,
            "monitor never advances a pending native wait after resume");
        timeScale = 1f;
        Check(driver.Tick(), "native wait resumes without synthetic completion");
        Check(driver.Current == script.Current && script.Calls == 2, "resumed yield identity");
        now += 10f;
        Check(!driver.Tick() && driver.Result == BossNativePresentationDriver.Exit.TimedOut,
            "unpaused overall bound is cumulative");
    }

    // An invalid time scale is rejected inside ScaledWaitSuspended(), which performs the Finish
    // itself. Tick must not answer "still running" for that frame: callers read true as "the native
    // show is alive" and would keep looping with a null Current after the run had already failed.
    private static void InvalidScaleIsTerminalInSameTick()
    {
        now = 0f;
        timeScale = 1f;
        Script script = new Script(new WaitForSeconds(7.3f), new WaitForSeconds(1f));
        BossNativePresentationDriver driver = Driver(script);
        Check(driver.Tick(), "invalid-scale case starts");
        timeScale = float.NaN;
        Check(!driver.Tick() && driver.Result == BossNativePresentationDriver.Exit.Failed,
            "NaN time scale fails in the same tick it is observed");
        Check(driver.Current == null, "failed driver exposes no pending instruction");
        Check(!driver.Tick() && driver.Result == BossNativePresentationDriver.Exit.Failed,
            "failed driver stays terminal");
        timeScale = -1f;
        Script second = new Script(new WaitForSeconds(7.3f));
        BossNativePresentationDriver negative = Driver(second);
        Check(negative.Tick(), "negative-scale case starts");
        Check(!negative.Tick() && negative.Result == BossNativePresentationDriver.Exit.Failed,
            "negative time scale fails in the same tick it is observed");
        timeScale = 1f;
    }

    private static void FailureAndLifetime()
    {
        now = 0f;
        bool alive = true;
        BossNativePresentationDriver driver = Driver(new Script((object)null), () => alive);
        Check(driver.Tick(), "source alive");
        alive = false;
        Check(!driver.Tick() && driver.Result == BossNativePresentationDriver.Exit.SourceDestroyed,
            "source destruction is not completion");

        now = 0f;
        Script script = new Script((object)null) { ThrowAtNext = true };
        driver = Driver(script);
        Check(!driver.Tick() && driver.Result == BossNativePresentationDriver.Exit.Failed
            && driver.Error is InvalidOperationException, "native exception retained");
        driver.Abort();
        Check(driver.Result == BossNativePresentationDriver.Exit.Failed, "abort cannot rewrite failure");

        now = 0f;
        driver = Driver(new Script((object)null));
        Check(driver.Tick(), "abort script running");
        driver.Abort();
        Check(driver.Result == BossNativePresentationDriver.Exit.Aborted && !driver.Tick(),
            "abort is idempotent");

        Check(Reject(() => Driver(null)), "null script rejected");
        Check(Reject(() => Driver(new Script((object)null), null, 0f)), "zero stall rejected");
        now = -1f;
        Check(!Driver(new Script((object)null)).Tick(), "negative clock rejected");
        now = float.NaN;
        Check(!Driver(new Script((object)null)).Tick(), "NaN clock rejected");
    }

    private static bool Reject(Action action)
    {
        try { action(); return false; }
        catch (ArgumentNullException) { return true; }
        catch (ArgumentOutOfRangeException) { return true; }
    }

    // `yield return StartCoroutine(...)` hands a whole child coroutine to Unity: the parent cannot
    // MoveNext until it ends, so wall-clock silence there is work in flight. Without the predicate the
    // same script must still be reported as stalled, or this would just be a weakened watchdog.
    private static void UnityOwnedWaitIsNotAStall()
    {
        // Unity has not resumed the child coroutine in either case: `resumed` answers false, so the
        // driver keeps waiting on the same instruction. Only the stall accounting may differ.
        now = 0f; timeScale = 1f;
        object credits = new object();
        Script ownedScript = new Script(credits, new WaitForSeconds(1f));
        BossNativePresentationDriver owned = new BossNativePresentationDriver(ownedScript, () => true,
            () => now, () => timeScale, value => false, 30f, 900f,
            value => ReferenceEquals(value, credits));
        owned.Tick();
        for (int i = 0; i < 60; i++) { now += 1f; owned.Tick(); }
        Check(owned.Result == BossNativePresentationDriver.Exit.Running && owned.Steps == 1,
            "owned wait released early or inflated steps");

        // Control: the same script class the existing stall test uses. Without the predicate this
        // exact shape is Stalled, so the predicate is what frees the owned wait and nothing else.
        now = 0f;
        BossNativePresentationDriver plain = new BossNativePresentationDriver(new StalledScript(),
            () => true, () => now, () => timeScale, 30f, 900f);
        plain.Tick();
        now = 40f;
        Check(!plain.Tick() && plain.Result == BossNativePresentationDriver.Exit.Stalled,
            "same silence without the predicate must still stall");

        // The overall budget still bounds an owned wait: it is not a way to run forever.
        now = 0f;
        Script bounded = new Script(credits, new WaitForSeconds(1f));
        BossNativePresentationDriver cap = new BossNativePresentationDriver(bounded, () => true,
            () => now, () => timeScale, value => false, 30f, 40f,
            value => ReferenceEquals(value, credits));
        cap.Tick();
        bool timedOut = false;
        for (int i = 0; i < 100 && !timedOut; i++)
        {
            now += 1f;
            cap.Tick();
            timedOut = cap.Result == BossNativePresentationDriver.Exit.TimedOut;
        }
        Check(timedOut && cap.Steps == 1, "owned wait escapes the overall budget");
        timeScale = 1f;
    }

    // When `resumed(Current)` stays false, `scheduler.Tick` returns true without advancing MoveNext.
    // The driver must neither inflate Steps nor clear LastProgressElapsed; otherwise the stall
    // watchdog is defeated whenever a pending wait never resumes.
    private static void UnadvancedTickDoesNotRefreshProgressOrInflateSteps()
    {
        now = 0f; timeScale = 1f;
        Script script = new Script(new WaitForSeconds(1f), new WaitForSeconds(1f));
        BossNativePresentationDriver driver = new BossNativePresentationDriver(script, () => true,
            () => now, () => timeScale, value => false, 5f, 20f);
        Check(driver.Tick() && driver.Steps == 1 && driver.LastProgressElapsed == 0f,
            "unadvanced-tick test starts on first MoveNext");
        for (int i = 1; i < 5; i++)
        {
            now = i;
            Check(driver.Tick() && driver.Result == BossNativePresentationDriver.Exit.Running,
                "unadvanced tick stays running before stall " + i);
            Check(driver.Steps == 1 && script.Calls == 1,
                "unadvanced tick does not inflate steps " + i);
            Check(Math.Abs(driver.LastProgressElapsed - i) < 0.001f,
                "unadvanced tick preserves stall elapsed " + i);
        }
        now = 5f;
        Check(!driver.Tick() && driver.Result == BossNativePresentationDriver.Exit.Stalled
            && driver.Steps == 1 && script.Calls == 1,
            "unadvanced pending wait reaches stall watchdog");
    }

    public static int Main()
    {
        try { GunonWaits(); StallAndClock(); PausedScaledWait(); InvalidScaleIsTerminalInSameTick(); FailureAndLifetime(); UnityOwnedWaitIsNotAStall(); UnadvancedTickDoesNotRefreshProgressOrInflateSteps(); }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        Console.WriteLine("BOSS_NATIVE_PRESENTATION_DRIVER PASS checks=" + checks);
        return 0;
    }
}
