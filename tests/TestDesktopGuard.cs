using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// Test processes must never own the user's desktop cursor. This guard is
// installed before the first Unity scene, only in a validated test run.
public static class TestDesktopGuard
{
    private static Harmony harmony;
    private static bool enabled;
    private static bool previousVisible;
    private static CursorLockMode previousLock;
    public static int SuppressedCalls { get; private set; }

    public static void Install()
    {
        if (harmony != null) return;
        previousVisible = Cursor.visible;
        previousLock = Cursor.lockState;
        harmony = new Harmony("com.local.etg.multiplayer.fourtest.desktop");
        try
        {
            foreach (string name in new[] { "Start", "DrawCursor", "ToggleClip", "OnDestroy" })
            {
                MethodInfo method = AccessTools.Method(typeof(GameCursorController), name);
                if (method == null) throw new MissingMethodException("GameCursorController", name);
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(TestDesktopGuard),
                    name == "Start" ? "SafeStart" : "SuppressCursor"));
            }
            enabled = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        catch
        {
            harmony.UnpatchSelf();
            harmony = null;
            throw;
        }
    }

    public static bool SafeStart(GameCursorController __instance)
    {
        if (!enabled) return true;
        // Preserve the genuine desktop rectangle for native OnDestroy after
        // unpatching; an uninitialized zero rectangle would trap the pointer.
        GameCursorController.RECT original;
        if (!GameCursorController.GetClipCursor(out original))
            throw new InvalidOperationException("Cannot capture the desktop cursor rectangle.");
        AccessTools.Field(typeof(GameCursorController), "m_originalClippingRect").SetValue(__instance, original);
        SuppressedCalls++;
        return false;
    }

    public static bool SuppressCursor()
    {
        if (!enabled) return true;
        SuppressedCalls++;
        return false;
    }

    public static void Uninstall()
    {
        if (harmony == null) return;
        enabled = false;
        harmony.UnpatchSelf();
        harmony = null;
        Cursor.lockState = previousLock == CursorLockMode.None ? previousLock : CursorLockMode.None;
        Cursor.visible = previousVisible;
    }
}

public sealed partial class FourPlayerScenario
{
    private float safetyHeartbeatAt;
    private bool isolatedDesktopGuard;
    private bool testHooksShutdown;

    private void LateUpdate()
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            if (currentCaseKey != null && transientVisuals.Count > 0) SampleNativeTransientVisuals();
            if (!isolatedDesktopGuard || report == null || Time.realtimeSinceStartup < safetyHeartbeatAt) return;
            safetyHeartbeatAt = Time.realtimeSinceStartup + 1f;
            File.AppendAllText(Path.Combine(directory, "safety-heartbeat.log"),
                DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + "\t" + Time.frameCount
                + "\t" + TestDungeonFactory.GenerationAttempts + "\t" + TestDesktopGuard.SuppressedCalls
                + Environment.NewLine);
        }
        finally
        {
            fixtureCpuMilliseconds += 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - start)
                / System.Diagnostics.Stopwatch.Frequency;
        }
    }

    private void OnDestroy()
    {
        if (role == null) return;
        ShutdownTestHooks();
        if (isolatedDesktopGuard) TestDesktopGuard.Uninstall();
    }

    private void ShutdownTestHooks()
    {
        if (testHooksShutdown) return;
        testHooksShutdown = true;
        captureCoins = holdProjectileSnapshots = simulatedRescueHeld = false;
        ReleaseNativeObservers();
        ReleaseCaseInputs();
        for (int i = caseRestores.Count - 1; i >= 0; i--)
        {
            try { caseRestores[i](); }
            catch (Exception error) { Debug.LogError("R1 restore on unload: " + error); }
        }
        caseRestores.Clear();
        foreach (GameObject owned in caseObjects) if (owned != null) UnityEngine.Object.Destroy(owned);
        caseObjects.Clear();
        if (r1CaseHooks != null) { r1CaseHooks.UnpatchSelf(); r1CaseHooks = null; }
        TestDungeonFactory.TraceSink = null;
        TestDungeonFactory.Uninstall();
        // The fixture can be loaded in a test process alongside normal product
        // hooks. Only owners in its own namespace may be detached here.
        System.Collections.Generic.HashSet<string> owners = new System.Collections.Generic.HashSet<string>();
        foreach (MethodBase method in Harmony.GetAllPatchedMethods())
        {
            Patches patches = Harmony.GetPatchInfo(method);
            foreach (string owner in patches.Owners)
                if (owner.StartsWith("com.local.etg.multiplayer.fourtest.", StringComparison.Ordinal)
                    && owner != "com.local.etg.multiplayer.fourtest.desktop") owners.Add(owner);
        }
        foreach (string owner in owners) new Harmony(owner).UnpatchSelf();
        // Keep SaveManager pointed at the isolated save until this process
        // exits: Unity may run native save callbacks after plugin OnDestroy.
        activeScenario = null;
    }

    private IEnumerator VerifyTestShutdown()
    {
        UnityEngine.Object[] resources = TestDungeonFactory.OwnedResourceSnapshot();
        GameObject[] objects = caseObjects.ToArray();
        ShutdownTestHooks();
        yield return null;
        yield return null;
        int surviving = 0, hooks = 0;
        foreach (UnityEngine.Object resource in resources) if (resource != null) surviving++;
        foreach (GameObject obj in objects) if (obj != null) surviving++;
        foreach (MethodBase method in Harmony.GetAllPatchedMethods())
            foreach (string owner in Harmony.GetPatchInfo(method).Owners)
                if (owner.StartsWith("com.local.etg.multiplayer.fourtest.", StringComparison.Ordinal)
                    && owner != "com.local.etg.multiplayer.fourtest.desktop") hooks++;
        PlayerController player = ScenarioOracle.Player();
        Check(surviving == 0 && hooks == 0 && caseRestores.Count == 0 && !TestDungeonFactory.Enabled,
            "R1-M06 shutdown releases actual owned resources/hooks; surviving=" + surviving + " hooks=" + hooks);
        Check(player == null || (!player.usingForcedInput && player.forcedInput == Vector2.zero),
            "R1-M06 shutdown releases forced movement input");
        R1Evidence.WriteOnce(Path.Combine(directory, "fixture-cleanup.tsv"),
            "role\townedBefore\tsurviving\thooks\tflowEnabled\tcursorGuardUntilExit\n" + role + "\t"
            + resources.Length + "\t" + surviving + "\t" + hooks + "\t" + TestDungeonFactory.Enabled + "\tTrue\n");
    }
}
