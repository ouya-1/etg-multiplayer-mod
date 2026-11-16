// #114 Gunon presentation observation hooks. These live in the ALWAYS-COMPILED probe sources, not
// in the per-fixture driver: RealPlayProbe.Awake calls the installer for every boss fixture, so a
// method defined only in the Gunon driver broke every other fixture's compile (Gull preflight g4).
// Fixture-only diagnostics; they never change product behaviour except the documented teardown guard.
using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    // ------------------------------------------------------------------ #114 script-direct audio
    // GunonDeathController.OnBossDeath calls AkSoundEngine.PostEvent directly (:29), and the
    // authored-audio channel only hooks tk2d/AIAnimator animation events, not this callsite. Observe
    // the real callsite in the FIXTURE (product code is not patched by this), then require a Wwise
    // playing id whose source position advances before calling the death sound audible.
    private static bool GunonDeathExplosionPosted;
    private static readonly List<string> GunonPostedEvents = new List<string>();
    private static int GunonPostEventHookInstalled;
    // Shared source-set fields: the always-compiled hook references these even when the per-fixture
    // Bullet King driver is not in another boss's csc source set.
    internal readonly List<string> BkPostedEvents = new List<string>();
    internal readonly List<string> BkMusicSwitchNames = new List<string>();
    internal int BkMusicEnds;
    private static int GunonMusicSwitchSeen;
    private static int GunonMusicEndSeen;
    private static string GunonMusicLastName = "-";

    private void InstallGunonPresentationDiagnostics(Harmony observation)
    {
        // Awake runs BEFORE RegisterBossPresentationFixture fills BossFixtureRegistrationIdentity, so
        // dereferencing it here killed the whole probe (R33 STARTUP_NO_FRAME_HEARTBEAT). Select by the
        // launch argument, the same way the other fixture diagnostics do.
        if (BossFixtureInstance != "boss-presentation-gunon-room"
            && BossFixtureInstance != "boss-presentation-bulletking-room") return;
        try
        {
            observation.Patch(AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
                    new Type[] { typeof(string), typeof(GameObject) }),
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "GunonBeforePostEvent"));
            GunonPostEventHookInstalled = 1;
        }
        catch (Exception error)
        {
            BossFixtureLogBoth("GUNON-HOOK post-event FAILED " + error.GetType().Name + " " + error.Message);
            GunonPostEventHookInstalled = -1;
        }
        // Fixture-only teardown guard. AgunimDeathController destroys the intro doer
        // (decompiled/AgunimDeathController.cs:38) and ClearEnemies() destroys the whole Past scene at
        // plugin OnDestroy; AgunimIntroDoer.OnDestroy then dereferences cameraPoint.gameObject after
        // the cameraPoint object is already gone (decompiled/AgunimIntroDoer.cs:135-153). That native
        // null reference made R31 (host) and R34 (client) FAIL after the Gunon observation had already
        // completed. This guard runs ONLY inside the probe, skips just the dead camera cleanup, and
        // leaves every other native destroy step alone. The product is not patched and the runner's
        // RUNTIME_EXCEPTION gate is not relaxed: an unhandled exception still fails the run.
        try
        {
            if (BossFixtureInstance == "boss-presentation-gunon-room")
            observation.Patch(AccessTools.Method(typeof(AgunimIntroDoer), "ModifyCamera",
                    new Type[] { typeof(bool) }),
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "GunonAgunimCameraTeardownGuard"));
        }
        catch (Exception error)
        {
            BossFixtureLogBoth("GUNON-HOOK agunim-teardown-guard FAILED " + error.GetType().Name);
        }
        try
        {
            observation.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), "SwitchToBossMusic",
                    new Type[] { typeof(string), typeof(GameObject) }),
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "GunonBeforeSwitchToBossMusic"));
            observation.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), "EndBossMusic", new Type[0]),
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "GunonBeforeEndBossMusic"));
        }
        catch (Exception error)
        {
            BossFixtureLogBoth("GUNON-HOOK music FAILED " + error.GetType().Name + " " + error.Message);
        }
        try
        {
            if (BossFixtureInstance != "boss-presentation-gunon-room") return;
            System.Reflection.MethodInfo credits = AccessTools.Method(typeof(TimeTubeCreditsController),
                "HandleTimeTubeCredits");
            if (credits != null)
            {
                observation.Patch(credits, prefix: new HarmonyMethod(typeof(RealPlayProbe), "GunonCreditsStart"));
                observation.Patch(credits, postfix: new HarmonyMethod(typeof(RealPlayProbe), "GunonCreditsEnd"));
            }
            observation.Patch(AccessTools.Method(typeof(AmmonomiconController), "OpenAmmonomicon",
                    new Type[] { typeof(bool), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "GunonVictoryPageCalled"));
        }
        catch (Exception error)
        {
            BossFixtureLogBoth("GUNON-HOOK credits FAILED " + error.GetType().Name + " " + error.Message);
        }
    }

    public static void GunonBeforePostEvent(string __0, GameObject __1)
    {
        if (instance != null && instance.BossFixtureInstance == "boss-presentation-bulletking-room")
        {
            string eventName = __0 ?? "<null>";
            if (instance.BkPostedEvents.Count < 256 && !instance.BkPostedEvents.Contains(eventName)) instance.BkPostedEvents.Add(eventName);
        }
        if (GunonPostedEvents.Count < 256) GunonPostedEvents.Add(__0 ?? "<null>");
        if (string.Equals(__0, "Play_BOSS_lichB_explode_01", StringComparison.Ordinal)) GunonDeathExplosionPosted = true;
    }

    public static void GunonBeforeSwitchToBossMusic(string __0, GameObject __1)
    {
        if (instance != null && instance.BossFixtureInstance == "boss-presentation-bulletking-room")
        {
            if (instance.BkMusicSwitchNames.Count < 32 && !instance.BkMusicSwitchNames.Contains(__0))
                instance.BkMusicSwitchNames.Add(__0);
        }
        GunonMusicSwitchSeen++;
        GunonMusicLastName = __0 ?? "<null>";
        GunonBeforeGullMusic(__0, __1);
    }

    public static void GunonBeforeEndBossMusic()
    {
        if (instance != null && instance.BossFixtureInstance == "boss-presentation-bulletking-room") instance.BkMusicEnds++;
        GunonMusicEndSeen++;
    }

    // Where does the ending actually stop? The victory Ammonomicon page is deliberately replaced by
    // the product's team settlement (CoopVictoryPagePrefix applies native ownership and returns true), so
    // "page never opened" is only meaningful together with "credits finished / settlement requested".
    private static int GunonCreditsStarts;
    private static int GunonCreditsEnds;
    private static int GunonVictoryPageCalls;
    private static int GunonSettlementRequests;

    public static void GunonCreditsStart() { GunonCreditsStarts++; }
    public static void GunonCreditsEnd() { GunonCreditsEnds++; }
    public static void GunonVictoryPageCalled() { GunonVictoryPageCalls++; }

    private static int GunonAgunimTeardownGuards;
    // Cross-boss identity diagnostic: on the Gunon run the client played Play_MUS_Boss_Theme_Gull.
    // Record whether the bit came from the host frame or from a component present on the replica,
    // instead of guessing which side is wrong.
    private static string GunonGullIdentityFacts = "-";

    public static void GunonBeforeGullMusic(string __0, GameObject __1)
    {
        if (instance == null || instance.BossFixtureInstance != "boss-presentation-gunon-room") return;
        GunonGullIdentityFacts = "event=" + __0 + " emitter=" + (__1 == null ? "null" : __1.name);
        instance.BossFixtureLogBoth("GUNON-GULL-MUSIC " + GunonGullIdentityFacts);
    }
    public static bool GunonAgunimCameraTeardownGuard(AgunimIntroDoer __instance, bool value)
    {
        if (value || __instance == null) return true;
        // Only the cleanup direction can hit the dead reference; cameraPoint == null is the exact
        // precondition of the native NullReferenceException, and skipping then is a no-op anyway.
        // R36: `cameraPoint != null` used C# null, but a destroyed Unity object is not C#-null. The
        // native code then reaches RemoveFocusPoint(cameraPoint.gameObject) on a fake-null object.
        // Compare with UnityEngine.Object so fake-null is treated as missing too. The camera itself
        // must be Unity-checked for the same reason (teardown destroys it before this component).
        if (__instance.cameraPoint != null && (UnityEngine.Object)__instance.cameraPoint != null
            && GameManager.HasInstance && GameManager.Instance.MainCameraController != null
            && (UnityEngine.Object)GameManager.Instance.MainCameraController != null) return true;
        CameraController camera = GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel
            && !GameManager.IsReturningToBreach ? GameManager.Instance.MainCameraController : null;
        if (camera != null && (UnityEngine.Object)camera != null)
        {
            camera.LockToRoom = false; camera.PreventAimLook = false;
        }
        GunonAgunimTeardownGuards++;
        return false;
    }

}
