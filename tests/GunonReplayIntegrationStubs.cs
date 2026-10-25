using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

namespace HarmonyLib
{
    public sealed class HarmonyMethod
    {
        public HarmonyMethod(MethodInfo method) { Method = method; }
        public HarmonyMethod(Type type, string name) { Method = type.GetMethod(name); }
        public MethodInfo Method;
    }
    public sealed class Harmony
    {
        public readonly List<MethodInfo> Patches = new List<MethodInfo>();
        public void Patch(MethodInfo entry, HarmonyMethod prefix) { Patches.Add(prefix.Method); }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name)
        {
            return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }
}

namespace UnityEngine
{
    public class Object { private static int nextId; private readonly int id = ++nextId; public int GetInstanceID() { return id; } public static T[] FindObjectsOfType<T>() where T : class { return TestWorld.Find<T>(); } }
    public class Component : Object { public GameObject gameObject = new GameObject(); }
    public class GameObject : Object { public bool Alive = true; public string name = "stub"; }
    public sealed class Coroutine { public IEnumerator Routine; public bool Stopped; }
    // Unity resumes WaitForSecondsRealtime on unscaled time and WaitForSeconds on scaled time. The
    // stub records which kind the product handed to the scheduler so a test can assert that the
    // ending replay cannot park forever behind BraveTime's zero multiplier.
    public sealed class WaitForSecondsRealtime { public WaitForSecondsRealtime(float seconds) { waitTime = seconds; } public float waitTime; }
    public sealed class WaitForSeconds { public WaitForSeconds(float seconds) { Seconds = seconds; m_Seconds = seconds; } public float Seconds; private float m_Seconds; }
    public struct Vector2
    {
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float x, y;
        public static bool operator ==(Vector2 a, Vector2 b) { return a.x == b.x && a.y == b.y; }
        public static bool operator !=(Vector2 a, Vector2 b) { return !(a == b); }
        public override bool Equals(object other) { return other is Vector2 && this == (Vector2)other; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }
    public struct Vector3
    {
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float x, y, z;
        public static bool operator ==(Vector3 a, Vector3 b) { return a.x == b.x && a.y == b.y && a.z == b.z; }
        public static bool operator !=(Vector3 a, Vector3 b) { return !(a == b); }
        public override bool Equals(object other) { return other is Vector3 && this == (Vector3)other; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode(); }
    }
    public static class Time { public static float unscaledTime; public static float timeScale; }
    public static class AkSoundEngine { public static int Posts; public static void PostEvent(string name, GameObject body) { Posts++; } }
}

public enum PlayerInputState { AllInput, NoInput }
public sealed class PlayerController
{
    public PlayerInputState CurrentInputState;
    public bool IsVisible = true;
    public HealthHaver healthHaver = new HealthHaver();
}
public sealed class HealthHaver
{
    public event Action<Vector2> OnPreDeath;
    public int DeathAnimationCalls;
    public void AddPreDeath(Action<Vector2> action) { OnPreDeath += action; }
    public void DeathAnimationComplete(object a, object b) { DeathAnimationCalls++; }
}
public sealed class Animator : UnityEngine.Object
{
    public bool enabled;
    public readonly List<string> Clips = new List<string>();
    // Mirrors AIAnimator's directional contract: "death" only resolves to a real clip at the authored
    // facing (-90). At any other facing the native call plays nothing (AIAnimator.Play returns false
    // when the resolved clip is null), so the stub must fail the same way or the regression cannot be
    // detected offline.
    public bool LockFacingDirection;
    public float FacingDirection;
    public bool PlayUntilCancelled(string name, bool suppressHitStates)
    {
        bool directional = name == "death" || name == "postdeath";
        if (directional && (!LockFacingDirection || FacingDirection != -90f)) return false;
        Clips.Add(name);
        return true;
    }
}
public sealed class SpecRigidbody { public object HitboxPixelCollider = new object(); }
public class AIActor : Component
{
    public HealthHaver healthHaver = new HealthHaver();
    public Animator aiAnimator = new Animator();
    public Animator spriteAnimator = new Animator();
}
public sealed class CameraController
{
    public bool ManualControl;
    public Vector3 OverridePosition;
    public int StopShakeCalls;
    public int StopShakeEffects;
    public bool StopShakeCalled { get { return StopShakeEffects > 0; } }
    public readonly HashSet<Component> ShakeOwners = new HashSet<Component>();
    public void StartTrackingPlayer() { ManualControl = false; }
    public void SetManualControl(bool value, bool lerp) { ManualControl = value; }
    public void StopContinuousScreenShake(Component source)
    {
        StopShakeCalls++;
        if (source != null && ShakeOwners.Remove(source)) StopShakeEffects++;
    }
}
public sealed class GameManager
{
    public static GameManager Instance;
    public CameraController MainCameraController;
    public PlayerController PrimaryPlayer;
    public PlayerController[] AllPlayers;
}
public sealed class GameStatsManager
{
    public static int FlagWrites;
    public static GameStatsManager Instance = new GameStatsManager();
    public void SetCharacterSpecificFlag(object flag, bool value) { FlagWrites++; }
}
public sealed class GunonDeathController : Component
{
    public static int RoutineStarts;
    public static int RoutineSteps;
    public static bool FreezeRoutine;
    public readonly List<float> NativeYields = new List<float>();
    public int EntryCalls;
    private AIActor Actor;
    public GunonDeathController() { Actor = new AIActor(); gameObject = Actor.gameObject; Actor.healthHaver.AddPreDeath(OnBossDeath); }
    private void OnBossDeath(Vector2 direction) { EntryCalls++; }
    private IEnumerator HandleBossDeath()
    {
        RoutineStarts++;
        for (int i = 0; i < GunonNativeTimingFixture.Yields.Length; i++)
        {
            RoutineSteps++;
            NativeYields.Add(GunonNativeTimingFixture.Yields[i]);
            if (FreezeRoutine && RoutineSteps >= 2) { while (true) yield return new WaitForSeconds(GunonNativeTimingFixture.Yields[i]); }
            if (i == 10)
            {
                TestWorld.Camera.StopContinuousScreenShake(this);
                TestWorld.Primary.CurrentInputState = PlayerInputState.NoInput;
                TestWorld.Primary.IsVisible = false;
                TestWorld.Camera.SetManualControl(true, false);
            }
            yield return new WaitForSeconds(GunonNativeTimingFixture.Yields[i]);
        }
        TestWorld.Primary.IsVisible = true;
        foreach (BulletPastRoomController room in TestWorld.Rooms) room.TriggerBulletmanEnding();
        Actor.healthHaver.DeathAnimationComplete(null, null);
        TestWorld.Primary.healthHaver.DeathAnimationComplete(null, null);
    }
}
public sealed class BulletPastRoomController : Component
{
    public enum BulletRoomCategory { ROOM_A, ROOM_D }
    public static int EntryCalls;
    public static int VisualCalls;
    public static bool FailVisualStart;
    public BulletRoomCategory RoomIdentifier = BulletRoomCategory.ROOM_D;
    public void TriggerBulletmanEnding()
    {
        EntryCalls++;
        if (EtgMultiplayerPlugin.Instance != null && !EtgMultiplayerPlugin.GunonClientEndingPrefix(this))
            return;
        GameStatsManager.Instance.SetCharacterSpecificFlag(null, true);
        StartCoroutine(TriggerBulletmanEnding_CR());
    }
    public IEnumerator TriggerBulletmanEnding_CR()
    {
        // Unity swallows an exception from a coroutine's first MoveNext, so the product now advances
        // that first step itself to make such a failure visible. This stub mirrors the real failure
        // shape: the routine is entered, its first step throws, and no wait is ever produced.
        if (FailVisualStart) throw new InvalidOperationException("injected ending start failure");
        VisualCalls++;
        yield return new WaitForSeconds(1.5f);
        TestWorld.Camera.ShakeOwners.Remove(this);
        TestWorld.Camera.StopShakeEffects = 0;
    }
    // Unity's real contract: StartCoroutine advances the routine's first step synchronously and
    // SWALLOWS any exception thrown there -- the caller gets a Coroutine handle either way. The stub
    // must behave the same, or a test can "detect" a failure the game would never surface.
    public Coroutine StartCoroutine(IEnumerator routine)
    {
        Coroutine result = new Coroutine { Routine = routine };
        TestWorld.Started.Add(result);
        bool running = false;
        try { running = routine.MoveNext(); }
        catch (Exception) { running = false; }
        if (!running) TestWorld.Started.Remove(result);
        return result;
    }
}
public static class TestWorld
{
    public static PlayerController Primary;
    public static PlayerController Second;
    public static CameraController Camera;
    public static readonly List<BulletPastRoomController> Rooms = new List<BulletPastRoomController>();
    public static readonly List<Coroutine> Started = new List<Coroutine>();
    public static void Reset()
    {
        Primary = new PlayerController();
        Second = new PlayerController();
        Camera = new CameraController();
        GameManager.Instance = new GameManager { MainCameraController = Camera, PrimaryPlayer = Primary, AllPlayers = new[] { Primary, Second } };
        Rooms.Clear(); Rooms.Add(new BulletPastRoomController());
        Started.Clear();
        GunonDeathController.RoutineStarts = 0; GunonDeathController.RoutineSteps = 0; GunonDeathController.FreezeRoutine = false;
        BulletPastRoomController.EntryCalls = 0; BulletPastRoomController.VisualCalls = 0;
        BulletPastRoomController.FailVisualStart = false;
        GameStatsManager.FlagWrites = 0;
    }
    public static T[] Find<T>() where T : class
    {
        if (typeof(T) == typeof(BulletPastRoomController)) return Rooms.ToArray() as T[];
        return new T[0];
    }
    public static void Pump()
    {
        for (int i = Started.Count - 1; i >= 0; i--)
        {
            Coroutine item = Started[i];
            if (item.Stopped) { Started.RemoveAt(i); continue; }
            if (!item.Routine.MoveNext()) Started.RemoveAt(i);
        }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : Component
    {
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient = true;
        public bool settlementPending;
        public bool settlementFinalized;
        public readonly RetiringVisualLedger retiringVisuals = new RetiringVisualLedger();
        public readonly List<string> Logs = new List<string>();
        private int token = 31;
        private object lastFinishedLease;
        private AIActor actor;
        private GunonDeathController controller;
        public void LogBoth(string line) { Logs.Add(line); }
        public Coroutine StartCoroutine(IEnumerator routine)
        {
            Coroutine result = new Coroutine { Routine = routine };
            TestWorld.Started.Add(result);
            if (!result.Stopped && !routine.MoveNext()) TestWorld.Started.Remove(result);
            return result;
        }
        public void StopCoroutine(Coroutine routine) { routine.Stopped = true; }
        public void RetireBossBody(AIActor body, int id, RetiringVisualReason reason)
        {
            retiringVisuals.Dispose(id, reason, Time.unscaledTime);
        }
        public void TestInstallHooks() { InstallGunonReplayHooks(new HarmonyLib.Harmony()); }
        public void TestSetHooks(bool value) { gunonReplayHooksInstalled = value; }
        public bool TestTryReplay()
        {
            try { TestReplay(1); return false; } catch (InvalidOperationException) { return true; }
        }
        public void TestReplay(int freezeAfter)
        {
            if (actor == null) { controller = new GunonDeathController(); actor = new AIActor { gameObject = controller.gameObject }; }
            TestWorld.Camera.ShakeOwners.Add(controller);
            retiringVisuals.Begin(token, Time.unscaledTime);
            ReplayGunonDeathShow(actor, controller, token);
        }
        public void TestReplayWithActor(AIActor supplied, int freezeAfter)
        {
            controller = new GunonDeathController();
            actor = supplied;
            TestWorld.Camera.ShakeOwners.Add(controller);
            retiringVisuals.Begin(token, Time.unscaledTime);
            ReplayGunonDeathShow(actor, controller, token);
        }
        public void TestTickMonitor() { TickGunonReplays(); }
        public void TestPumpCoroutines()
        {
            TestWorld.Pump();
            foreach (string line in Logs) Console.WriteLine("PRODUCT-LOG " + line);
            Logs.Clear();
        }
        public void TestClear() { ClearGunonReplays(); }
        public void TestSaveLease() { lastFinishedLease = TestLease; }
        public void TestRepeatFinish()
        {
            object lease = lastFinishedLease;
            if (lease == null) throw new InvalidOperationException("active lease required");
            object driver = lease.GetType().GetField("Driver").GetValue(lease);
            object result = driver.GetType().GetProperty("Result").GetValue(driver, null);
            MethodInfo finish = GetType().GetMethod("FinishGunonReplay", BindingFlags.Instance | BindingFlags.NonPublic);
            finish.Invoke(this, new[] { lease, result });
            finish.Invoke(this, new[] { lease, result });
        }
        public object TestLease { get { foreach (object value in gunonReplayLeases.Values) return value; return null; } }
        public int TestActive { get { return gunonReplayLeases.Count; } }
        public long TestDisposed { get { return retiringVisuals.Disposed; } }
        public long TestMismatches { get { return retiringVisuals.Mismatches; } }
        public long TestEndingFailures { get { return gunonReplayEndingFailures; } }
        public int TestNativeSteps { get { return GunonDeathController.RoutineSteps; } }
        public void TestSetGunonCameraOverride(float x, float y)
        {
            object lease = TestLease;
            if (lease == null) throw new InvalidOperationException("active lease required");
            lease.GetType().GetField("GunonCameraOverride").SetValue(lease, new Vector3(x, y, 0f));
        }
    }
}
