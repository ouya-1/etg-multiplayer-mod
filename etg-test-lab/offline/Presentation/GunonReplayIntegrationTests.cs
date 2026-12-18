using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

public static class GunonReplayIntegrationTests
{
    private static int checks;
    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) throw new Exception("FAIL " + label);
    }

    private static EtgMultiplayerPlugin MakePlugin()
    {
        Time.unscaledTime = 0f;
        Time.timeScale = 1f;
        TestWorld.Reset();
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        EtgMultiplayerPlugin.Instance = plugin;
        plugin.TestInstallHooks();
        return plugin;
    }

    private static void ResumeWaits(EtgMultiplayerPlugin plugin)
    {
        object lease = plugin.TestLease;
        if (lease == null) return;
        Type type = lease.GetType();
        type.GetField("UnityResumed").SetValue(lease, true);
        object driver = type.GetField("Driver").GetValue(lease);
        type.GetField("ResumedInstruction").SetValue(lease,
            driver.GetType().GetProperty("Current").GetValue(driver, null));
    }

    private static void RunFrames(EtgMultiplayerPlugin plugin, int frames, bool resume)
    {
        for (int i = 0; i < frames; i++)
        {
            Time.unscaledTime += 1f;
            if (resume) ResumeWaits(plugin);
            plugin.TestTickMonitor();
            if (resume) plugin.TestPumpCoroutines();
        }
    }

    private static void NormalCompletion()
    {
        EtgMultiplayerPlugin plugin = MakePlugin();
        plugin.TestReplay(14);
        Check(GunonDeathController.RoutineStarts == 1, "one native death coroutine constructed");
        Check(TestWorld.Primary.healthHaver.DeathAnimationCalls == 0, "no eager native completion");
        RunFrames(plugin, 15, true);
        Check(plugin.TestActive == 0, "normal completion removes lease");
        Check(plugin.TestDisposed == 1 && plugin.TestMismatches == 0, "normal completion disposes once");
        Check(GunonDeathController.RoutineStarts == 1, "normal completion starts one native routine");
        Check(BulletPastRoomController.EntryCalls == 1, "native ending entry exactly once");
        Check(BulletPastRoomController.VisualCalls == 1, "native ending visual coroutine exactly once");
        Check(GameStatsManager.FlagWrites == 0, "client never writes KILLED_PAST");
        Check(TestWorld.Primary.healthHaver.DeathAnimationCalls == 1, "native DeathAnimationComplete exactly once");
        Check(TestWorld.Primary.IsVisible, "native final visibility is retained");
    }

    private static void FrozenPendingWatchdog()
    {
        EtgMultiplayerPlugin plugin = MakePlugin();
        plugin.TestReplay(2);
        plugin.TestSaveLease();
        int steps = plugin.TestNativeSteps;
        for (int frame = 0; frame < 181 && plugin.TestActive != 0; frame++)
        {
            Time.unscaledTime += 1f;
            plugin.TestTickMonitor();
            Check(plugin.TestNativeSteps == steps, "monitor must not advance pending native yield frame=" + frame);
        }
        RunFrames(plugin, 1, false);
        Check(plugin.TestActive == 0, "independent Update reclaims never-resumed native wait");
        Check(plugin.TestDisposed == 1 && plugin.TestMismatches == 0, "watchdog disposes exactly once");
        Check(GunonDeathController.RoutineSteps <= 1, "watchdog never advances pending native yield");
        Check(TestWorld.Primary.CurrentInputState == PlayerInputState.AllInput, "watchdog restores owned input");
        Check(TestWorld.Camera.StopShakeEffects == 1, "watchdog stops Gunon's own shake");
        plugin.TestRepeatFinish();
        Check(plugin.TestDisposed == 1 && plugin.TestMismatches == 0, "repeat terminal remains idempotent");
    }

    private static void ZeroScalePause()
    {
        EtgMultiplayerPlugin plugin = MakePlugin();
        plugin.TestReplay(2);
        RunFrames(plugin, 1, true);
        Time.timeScale = 0f;
        RunFrames(plugin, 500, false);
        Check(plugin.TestActive == 1 && plugin.TestDisposed == 0, "scaled wait pause does not time out");
        Time.timeScale = 1f;
        RunFrames(plugin, 16, true);
        Check(plugin.TestActive == 0 && plugin.TestDisposed == 1, "pause resume completes native show");
        Check(BulletPastRoomController.VisualCalls == 1 && GameStatsManager.FlagWrites == 0,
            "pause resume preserves visual-only ending");
    }

    private static void AbortAndOwnership()
    {
        EtgMultiplayerPlugin plugin = MakePlugin();
        TestWorld.Second.CurrentInputState = PlayerInputState.NoInput;
        TestWorld.Camera.ManualControl = true;
        plugin.TestReplay(11);
        RunFrames(plugin, 11, true);
        Check(TestWorld.Primary.CurrentInputState == PlayerInputState.NoInput, "Gunon acquired primary NoInput");
        Check(!TestWorld.Primary.IsVisible, "Gunon acquired hidden primary");
        TestWorld.Camera.StopContinuousScreenShake(null);
        TestWorld.Camera.StopShakeEffects = 0;
        plugin.TestClear();
        Check(plugin.TestDisposed == 1 && plugin.TestMismatches == 0, "clear disposes one active lease");
        Check(TestWorld.Primary.CurrentInputState == PlayerInputState.AllInput, "clear restores primary input");
        Check(TestWorld.Second.CurrentInputState == PlayerInputState.NoInput, "clear preserves another owner's NoInput");
        Check(TestWorld.Primary.IsVisible, "clear restores Gunon visibility");
        Check(TestWorld.Camera.ManualControl, "clear preserves another owner's manual camera");
        Check(!TestWorld.Camera.StopShakeCalled, "clear does not stop another owner's replacement shake");
        plugin.TestClear();
        Check(plugin.TestDisposed == 1 && plugin.TestMismatches == 0, "duplicate clear has no ledger effect");
    }

    private static void LaterCameraOwner()
    {
        EtgMultiplayerPlugin plugin = MakePlugin();
        plugin.TestReplay(11);
        RunFrames(plugin, 11, true);
        plugin.TestSetGunonCameraOverride(10f, 20f);
        TestWorld.Camera.ManualControl = true;
        TestWorld.Camera.OverridePosition = new Vector3(99f, 99f, 0f);
        plugin.TestClear();
        Check(TestWorld.Camera.ManualControl && TestWorld.Camera.OverridePosition == new Vector3(99f, 99f, 0f),
            "clear does not reclaim a later camera owner");
        Check(plugin.TestDisposed == 1 && plugin.TestMismatches == 0, "later camera owner cleanup remains single");
    }

    // The lease adopts a manual camera at Steps>=11 (the native death step sets one). That adoption
    // used to run in the same call that had just detected the loss, so CameraOwned was immediately
    // true again and an abort then overwrote the newcomer's OverridePosition with the pre-lease value.
    private static void LaterCameraOwnerInsideAdoptionWindow()
    {
        EtgMultiplayerPlugin plugin = MakePlugin();
        plugin.TestReplay(11);
        RunFrames(plugin, 11, true);
        plugin.TestSetGunonCameraOverride(10f, 20f);
        TestWorld.Camera.ManualControl = true;
        TestWorld.Camera.OverridePosition = new Vector3(99f, 99f, 0f);
        RunFrames(plugin, 2, false);   // let the monitor observe the foreign override first
        plugin.TestClear();
        Check(TestWorld.Camera.ManualControl && TestWorld.Camera.OverridePosition == new Vector3(99f, 99f, 0f),
            "abort inside the adoption window leaves a later camera owner untouched");
        Check(plugin.TestActive == 0 && plugin.TestDisposed == 1 && plugin.TestMismatches == 0,
            "adoption-window abort still retires exactly once");
    }

    // The replica never runs GunonIntroDoer, so its facing stays at 0 while the host's is pinned to
    // -90. At 0 the directional "death" lookup resolves to no clip and AIAnimator.Play plays nothing
    // (decompiled/AIAnimator.cs:585-600) -- observed live as playing=False for the whole client show
    // while the host played death_win for 1454 frames.
    private static void ReplayPinsAuthoredFacing()
    {
        EtgMultiplayerPlugin plugin = MakePlugin();
        TestWorld.Reset();
        EtgMultiplayerPlugin.Instance = plugin;
        AIActor actor = new AIActor();
        actor.aiAnimator.FacingDirection = 0f;
        actor.aiAnimator.LockFacingDirection = false;
        plugin.TestReplayWithActor(actor, 14);
        Check(actor.aiAnimator.LockFacingDirection, "replay pins the authored facing lock");
        Check(actor.aiAnimator.FacingDirection == -90f, "replay pins facing to the native -90 constant");
        Check(actor.aiAnimator.Clips.Contains("death"),
            "client death clip actually starts (not a silent directional miss)");
    }

    private static void EndingStartFailure()
    {
        EtgMultiplayerPlugin plugin = MakePlugin();
        BulletPastRoomController.FailVisualStart = true;
        plugin.TestReplay(1);
        RunFrames(plugin, 15, true);
        Check(GameStatsManager.FlagWrites == 0, "ending start exception never falls back to flag write");
        Check(BulletPastRoomController.EntryCalls == 1, "ending exception has one native entry");
        Check(BulletPastRoomController.VisualCalls == 0, "injected ending start failure is observable");
        Check(plugin.TestEndingFailures == 1,
            "failed ending is reported as a failure, not a handoff");
        Check(plugin.TestActive == 0 && plugin.TestDisposed == 1 && plugin.TestMismatches == 0,
            "failed ending still retires its lease exactly once");
        Check(TestWorld.Primary.healthHaver.DeathAnimationCalls == 1,
            "failed ending does not duplicate native completion");
        // A failed visual start must not be treated as a handoff: the release for the input lock and
        // manual camera that the native death step just took lives inside the ending coroutine, which
        // by definition did not run. Leaving EndingHandedOff set skipped the restore and stranded
        // every local player in NoInput with the camera pinned to the destroyed Gunon.
        Check(TestWorld.Primary.CurrentInputState == PlayerInputState.AllInput,
            "failed ending still restores the native input lock");
        Check(TestWorld.Camera.StopShakeEffects == 1, "failed ending stops Gunon's own shake");
        Check(!TestWorld.Camera.ManualControl, "failed ending releases the native manual camera");
    }

    private static void EndingWaitsAreUnscaled()
    {
        EtgMultiplayerPlugin plugin = MakePlugin();
        plugin.TestReplay(1);
        // Zero scale is not an injected oddity here: the native ending sets BraveTime's multiplier to
        // 0 for its freeze frame (BulletPastRoomController.cs:404). If the wrapper re-yields the
        // native WaitForSeconds unchanged, Unity parks the ending on that wait until a human closes
        // the victory page, so the replay never reaches its own cleanup on its own.
        Time.timeScale = 0f;
        // Inspect while the wrapper is alive: a completed coroutine is removed from Started, so
        // checking only after RunFrames would test an empty list.
        bool sawRealtime = false;
        for (int frame = 0; frame < 15; frame++)
        {
            RunFrames(plugin, 1, true);
            for (int i = 0; i < TestWorld.Started.Count; i++)
            {
                IEnumerator routine = TestWorld.Started[i].Routine;
                if (routine == null) continue;
                if (routine.GetType().Name.IndexOf("ResumeGunonEnding", StringComparison.Ordinal) < 0) continue;
                Check(routine.Current is WaitForSecondsRealtime,
                    "ending replay yields unscaled waits while timeScale is zero");
                sawRealtime = true;
            }
        }
        Check(sawRealtime, "ending wrapper was actually exercised by the unscaled-wait check");
        Check(plugin.TestActive == 0 && plugin.TestDisposed == 1,
            "ending replay still completes and retires at zero time scale");
    }

    private static void AuthorityGuard()
    {
        EtgMultiplayerPlugin plugin = MakePlugin();
        plugin.TestSetHooks(false);
        Check(plugin.TestTryReplay(), "missing authority hook refuses replay");
        Check(plugin.TestDisposed == 0 && plugin.TestActive == 0, "refused replay creates no lease");
        plugin.TestSetHooks(true);
        plugin.TestReplay(1);
        BulletPastRoomController room = new BulletPastRoomController();
        Check(GunonDeathController.RoutineStarts == 1, "native routine before external ending");
        Check(BulletPastRoomController.EntryCalls == 0, "no ending before native final step");
        RunFrames(plugin, 15, true);
        Check(GameStatsManager.FlagWrites == 0, "normal replay remains host-authoritative");
    }

    private static void OldSixSecondControl()
    {
        EtgMultiplayerPlugin plugin = MakePlugin();
        plugin.TestReplay(1);
        RunFrames(plugin, 6, true);
        // This assertion intentionally names the regression condition; a legacy six-second
        // watchdog mutant must fail here, not merely produce a different log.
        Check(plugin.TestActive == 1 && plugin.TestDisposed == 0, "Gunon survives old six-second cutoff");
    }

    private static void StepsThresholdsHoldWithoutInflation()
    {
        EtgMultiplayerPlugin plugin = MakePlugin();
        plugin.TestReplay(14);
        object lease = plugin.TestLease;
        Check(lease != null, "steps-threshold test has active lease");
        Type leaseType = lease.GetType();
        BossNativePresentationDriver driver = (BossNativePresentationDriver)leaseType.GetField("Driver").GetValue(lease);
        FieldInfo shakeOwned = leaseType.GetField("ShakeOwned");
        FieldInfo shakeStopped = leaseType.GetField("ShakeStopped");
        FieldInfo cameraOwned = leaseType.GetField("CameraOwned");

        Check(driver.Steps == 1 && (bool)shakeOwned.GetValue(lease),
            "step 1 owns Gunon screen shake");
        Check(!(bool)cameraOwned.GetValue(lease) && !(bool)shakeStopped.GetValue(lease),
            "step 1 does not yet own Gunon manual camera or stop shake");

        // Tick(true) while UnityResumed is false (pending wait not resumed) must neither inflate
        // Driver.Steps nor trigger the Steps >= 11 camera/shake transition prematurely.
        for (int i = 0; i < 15; i++)
        {
            Time.unscaledTime += 0.5f;
            Check(driver.Tick(true), "unresumed tick stays running below stall threshold " + i);
            plugin.TestTickMonitor();
        }
        Check(driver.Steps == 1 && plugin.TestNativeSteps == 1,
            "unresumed ticks do not inflate Gunon driver steps");
        Check(driver.LastProgressElapsed > 0f,
            "unresumed ticks accumulate stall elapsed");
        Check(!(bool)cameraOwned.GetValue(lease) && !(bool)shakeStopped.GetValue(lease),
            "unresumed ticks cannot trigger Steps >= 11 transition prematurely");

        // Advance through the remaining 9 explosion yields (real steps 2..10): still before step 11.
        RunFrames(plugin, 9, true);
        Check(driver.Steps == 10 && plugin.TestNativeSteps == 10,
            "ten explosion yields reach real step 10");
        Check(!(bool)cameraOwned.GetValue(lease) && !(bool)shakeStopped.GetValue(lease),
            "step 10 has not yet taken manual camera or stopped shake");

        // Real step 11 runs StopContinuousScreenShake + SetManualControl(true) before the 7.3s wait.
        RunFrames(plugin, 1, true);
        Check(driver.Steps == 11 && plugin.TestNativeSteps == 11,
            "eleventh MoveNext reaches real step 11");
        Check((bool)cameraOwned.GetValue(lease) && (bool)shakeStopped.GetValue(lease),
            "real step 11 triggers Steps >= 11 manual camera ownership and shake stop");

        // Remaining 4 post-explosion yields + final MoveNext(false) complete cleanly.
        RunFrames(plugin, 5, true);
        Check(plugin.TestActive == 0 && plugin.TestDisposed == 1 && plugin.TestMismatches == 0,
            "steps-threshold replay completes cleanly");
    }

    public static int Main(string[] args)
    {
        try
        {
            Console.WriteLine("TEST-MODE " + string.Join(",", args));
            if (args.Length == 1 && args[0] == "old-six-second") OldSixSecondControl();
            else if (args.Length == 1 && args[0] == "pending-only") FrozenPendingWatchdog();
            else { NormalCompletion(); FrozenPendingWatchdog(); ZeroScalePause(); AbortAndOwnership(); LaterCameraOwner(); LaterCameraOwnerInsideAdoptionWindow(); ReplayPinsAuthoredFacing(); EndingStartFailure(); EndingWaitsAreUnscaled(); AuthorityGuard(); StepsThresholdsHoldWithoutInflation(); }
            Console.WriteLine("GUNON_REPLAY_INTEGRATION PASS checks=" + checks);
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
