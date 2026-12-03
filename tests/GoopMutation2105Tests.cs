using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator /(Vector2 value, float divisor) { return new Vector2(value.x / divisor, value.y / divisor); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
    }
    public static class Mathf
    {
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    }
}

public struct IntVector2 : IEquatable<IntVector2>
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
    public bool Equals(IntVector2 other) { return x == other.x && y == other.y; }
    public override bool Equals(object other) { return other is IntVector2 && Equals((IntVector2)other); }
    public override int GetHashCode() { return x * 397 ^ y; }
}

public sealed class GoopDefinition
{
    public bool CanBeIgnited = true, CanBeFrozen = true, CanBeElectrified = true, ignitionChangesLifetime;
    public float ignitedLifetime = 3f, freezeLifespan = 10f, fadePeriod = 1f;
}

public sealed class DeadlyDeadlyGoopManager
{
    public sealed class GoopPositionData : GoopObservedAddFixtureCell
    {
        public bool IsOnFire, IsFrozen, IsElectrified, eternal, selfIgnites, HasPlayedFireIntro, unfrozeLastFrame;
        public float remainingFireTimer, remainingFreezeTimer, remainingElectrifiedTime, remainingTimeTilSelfIgnition, totalOnFireTime;
        public int frameGooped;
    }
    public static float GOOP_GRID_SIZE = 0.25f;
    public GoopDefinition goopDefinition = new GoopDefinition();
    public readonly Dictionary<IntVector2, GoopPositionData> m_goopedCells = new Dictionary<IntVector2, GoopPositionData>();
    public Dictionary<IntVector2, GoopPositionData> cells { get { return m_goopedCells; } }
    public int GetInstanceID() { return 1; }
    public void IgniteGoopCircle() { }
    public void FreezeGoopCircle() { }
    public void ElectrifyGoopCircle() { }
    public void IgniteGoopLine() { }
    public void FreezeGoopLine() { }
    public void ElectrifyGoopLine() { }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool hosting = true, sessionStarted = true, applyingNetworkGoop, goopNativeInstalling;
        private int goopPrimitiveDepth, goopTransformDepth, goopAddPositionDepth, goopAddPointsDepth;
        private int goopForceClearDepth, goopPackets;
        private bool goopAddPointsAuthority, goopRemoveCellPublishable, goopForceClearPublishable;
        private long goopTransformUnknowns, goopNativeCellAdds, goopCellNestedAddPos, goopCellAddArgs;
        private long goopNativeCellRemoves, goopCellRmReadd, goopCellRmOp4, goopCellRmForceClear, goopCellRmOther, goopCellRmAbsent;
        private static DeadlyDeadlyGoopManager goopTimedRectScope;
        private long goopNativeReads;
        private static bool GoopCellAuthorityHost(EtgMultiplayerPlugin plugin)
        { return plugin != null && plugin.hosting && plugin.sessionStarted && !plugin.applyingNetworkGoop && !plugin.goopNativeInstalling; }
        private static bool GoopCellCaptureGate(EtgMultiplayerPlugin plugin) { return GoopCellAuthorityHost(plugin); }
        private static bool GoopPublishAllowed(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager)
        { return GoopCellAuthorityHost(plugin) && manager != null; }
        private static void GoopRecord(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager,
            byte kind, float ax, float ay, float bx, float by, float radius, int cause, bool splashes) { plugin.goopPackets++; }
        private static void GoopRecordCell(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager, byte kind, int x, int y, float fraction)
        { plugin.goopPackets++; }
        private void LogBoth(string value) { }
        private static int checks;
        private static void Check(bool condition, string name)
        { checks++; if (!condition) throw new Exception("FAIL " + name); }
        private static MethodBase Method(string name) { return typeof(DeadlyDeadlyGoopManager).GetMethod(name); }
        private static void Circle(DeadlyDeadlyGoopManager manager, string name, Vector2 center)
        {
            GoopTransformCirclePrefix(manager, center, 1f, Method(name));
            GoopTransformPostfix(manager, center, 1f, Method(name));
        }
        private static void AddArea(DeadlyDeadlyGoopManager manager, IntVector2 cell, Action native)
        {
            Vector2 center = new Vector2(cell.x, cell.y);
            GoopPrimitivePrefix();
            GoopAddObservation state;
            GoopAddPositionPrefix(manager, out state);
            native();
            GoopAddPositionPostfix(manager, cell, 0f, false, -1, -1, state);
            GoopCirclePostfix(manager, center, 1f, -1, false);
        }
        private static void ObserveAddCases()
        {
            Instance = new EtgMultiplayerPlugin();
            var plugin = Instance;
            EnableFixtureGoopObservation();
            var manager = new DeadlyDeadlyGoopManager();
            var cell = new IntVector2(0, 0);
            var burning = new DeadlyDeadlyGoopManager.GoopPositionData { remainingLifespan = 3f, lifespanOverridden = true };
            manager.cells[cell] = burning;
            AddArea(manager, cell, delegate { });
            Check(plugin.goopPackets == 0 && fixtureRefreshReads == 0, "refused existing cell neither reads nor publishes");
            AddArea(manager, cell, delegate { GoopObserveAddRefresh(burning); burning.remainingLifespan = 3f; });
            Check(plugin.goopPackets == 0 && fixtureRefreshReads == 2, "same burning lifetime is not a terrain change");
            burning.remainingLifespan = 2f;
            AddArea(manager, cell, delegate { GoopObserveAddRefresh(burning); burning.remainingLifespan = 3f; });
            Check(plugin.goopPackets == 1, "effective burning lifetime refresh produces one area operation");
            var replacement = new DeadlyDeadlyGoopManager();
            AddArea(replacement, cell, delegate {
                GoopRemovePositionPrefix(manager, cell);
                manager.cells.Remove(cell);
                replacement.cells[cell] = new DeadlyDeadlyGoopManager.GoopPositionData { remainingLifespan = 3f };
                GoopObserveAddCreation();
            });
            Check(plugin.goopPackets == 2 && plugin.goopCellRmReadd == 1, "replacement publishes the new owner without a remove packet");
            GoopPrimitivePrefix();
            GoopAddObservation outer, inner;
            GoopAddPositionPrefix(replacement, out outer);
            GoopObserveAddCreation();
            GoopAddPositionPrefix(replacement, out inner);
            GoopAddPositionPostfix(replacement, cell, 0f, false, -1, -1, inner);
            GoopAddPositionPostfix(replacement, cell, 0f, false, -1, -1, outer);
            GoopCirclePostfix(replacement, new Vector2(0f, 0f), 1f, -1, false);
            Check(plugin.goopPackets == 3 && plugin.goopAddPositionDepth == 0, "nested refused add restores outer creation");
            plugin.hosting = false;
            plugin.applyingNetworkGoop = true;
            plugin.goopAddObservation = new GoopAddObservation { created = true };
            GoopAddObservation guestState;
            GoopAddPositionPrefix(replacement, out guestState);
            Check(plugin.goopAddPositionDepth == 1 && plugin.goopAddObservation.created && !guestState.created,
                "guest replay enters depth without replacing or copying the observation");
            GoopAddPositionPostfix(replacement, cell, 0f, false, -1, -1, guestState);
            Check(plugin.goopAddPositionDepth == 0 && plugin.goopAddObservation.created && plugin.goopPackets == 3,
                "guest replay exits depth without restoring an observation or publishing");
            plugin.goopAddObservation = default(GoopAddObservation);
            int before = fixtureRefreshReads;
            foreach (int scope in new[] { 0, 1, 2 })
            {
                plugin.hosting = scope != 0;
                plugin.applyingNetworkGoop = scope == 1;
                plugin.goopNativeInstalling = scope == 2;
                Action call = delegate { GoopObserveAddRefresh(burning); };
                for (int tick = 0; tick < 10000; tick++) AddArea(replacement, cell, call);
            }
            Check(fixtureRefreshReads == before && plugin.goopPackets == 3 && plugin.goopAddPositionDepth == 0,
                "30k guest, replay and install adds perform zero capture reads or publishes");
        }
        public static void Main()
        {
            Instance = new EtgMultiplayerPlugin();
            EnableFixtureGoopObservation();
            EtgMultiplayerPlugin plugin = Instance;
            DeadlyDeadlyGoopManager manager = new DeadlyDeadlyGoopManager();
            Vector2 zero = new Vector2(0f, 0f);
            IntVector2 cell = new IntVector2(0, 0);
            string[] names = { "IgniteGoopCircle", "FreezeGoopCircle", "ElectrifyGoopCircle" };
            Stopwatch timer = Stopwatch.StartNew();
            for (int sample = 0; sample < 100000; sample++)
                foreach (string name in names) Circle(manager, name, zero);
            timer.Stop();
            Check(plugin.goopPackets == 0 && plugin.goopTransformDepth == 0, "300k empty transforms emit zero");
            Console.WriteLine("GOOP_EMPTY calls=300000 baselineOps=300000 candidateOps={0} elapsedMs={1:F2}", plugin.goopPackets, timer.Elapsed.TotalMilliseconds);
            manager.cells[cell] = new DeadlyDeadlyGoopManager.GoopPositionData { remainingLifespan = 20f };
            foreach (string name in names) Circle(manager, name, new Vector2(50f, 50f));
            Check(plugin.goopPackets == 0, "occupied manager outside all regions emits zero");
            manager.goopDefinition.CanBeIgnited = manager.goopDefinition.CanBeFrozen = manager.goopDefinition.CanBeElectrified = false;
            foreach (string name in names) Circle(manager, name, zero);
            Check(plugin.goopPackets == 0, "unsupported capabilities emit zero");
            manager.goopDefinition.CanBeIgnited = manager.goopDefinition.CanBeFrozen = manager.goopDefinition.CanBeElectrified = true;
            foreach (string name in names) Circle(manager, name, zero);
            Check(plugin.goopPackets == 3, "effective transformations publish");
            manager.cells[cell] = new DeadlyDeadlyGoopManager.GoopPositionData { IsOnFire = true, IsFrozen = true, remainingLifespan = 20f, remainingFreezeTimer = 10f };
            foreach (string name in names) Circle(manager, name, zero);
            Check(plugin.goopPackets == 3, "already burning frozen or frozen electric seed are empty");
            manager.cells[cell] = new DeadlyDeadlyGoopManager.GoopPositionData { IsFrozen = true, remainingLifespan = 20f, remainingFreezeTimer = 5f };
            Circle(manager, "FreezeGoopCircle", zero);
            Check(plugin.goopPackets == 4, "freeze timer refresh preserved");
            manager.cells[cell] = new DeadlyDeadlyGoopManager.GoopPositionData { IsOnFire = true, remainingLifespan = 20f };
            manager.goopDefinition.ignitionChangesLifetime = true;
            Circle(manager, "IgniteGoopCircle", zero);
            Check(plugin.goopPackets == 5, "ignition lifetime change preserved");
            manager.cells[cell] = new DeadlyDeadlyGoopManager.GoopPositionData { remainingLifespan = 20f };
            GoopTransformPrefix();
            for (int sample = 0; sample < 20; sample++) Circle(manager, "IgniteGoopCircle", zero);
            Check(plugin.goopPackets == 5 && plugin.goopTransformDepth == 1, "nested circles are not recorded");
            GoopTransformLinePostfix(manager, zero, new Vector2(4f, 0f), 1f, Method("IgniteGoopLine"));
            Check(plugin.goopPackets == 6 && plugin.goopTransformDepth == 0, "one outer line recorded");
            manager.cells.Clear();
            GoopPrimitivePrefix();
            GoopRemovePositionPrefix(manager, cell);
            GoopRemoveCirclePostfix(manager, zero, 1f);
            Check(plugin.goopPackets == 6, "empty circle clear emits zero");
            manager.cells[cell] = new DeadlyDeadlyGoopManager.GoopPositionData();
            GoopPrimitivePrefix(); GoopRemovePositionPrefix(manager, cell); manager.cells.Remove(cell); GoopRemoveCirclePostfix(manager, zero, 1f);
            Check(plugin.goopPackets == 7, "real clear emits once");
            AddArea(manager, cell, delegate { });
            Check(plugin.goopPackets == 7, "native rejected add produces no area record");
            AddArea(manager, cell, delegate { manager.cells[cell] = new DeadlyDeadlyGoopManager.GoopPositionData(); GoopObserveAddCreation(); });
            Check(plugin.goopPackets == 8 && plugin.goopPrimitiveDepth == 0 && plugin.goopAddPositionDepth == 0, "effective add and depth balanced");
            Time.unscaledTime = 1f;
            for (int sample = 0; sample < 5000; sample++) Check(!plugin.ShouldThrottleGoopCellRefresh(manager, new IntVector2(sample, 0)), "first refresh");
            for (int sample = 0; sample < 5000; sample++) Check(plugin.ShouldThrottleGoopCellRefresh(manager, new IntVector2(sample, 0)), "over4096 no reset cliff");
            Time.unscaledTime = 1.2f;
            Check(!plugin.ShouldThrottleGoopCellRefresh(manager, cell) && plugin.goopCellRefreshSentAt.Count == 1, "old refresh slots expire");
            goopNativeAdapterReady = false; Circle(manager, "IgniteGoopCircle", zero);
            Check(plugin.goopPackets == 9, "unknown adapter fail open");
            plugin.applyingNetworkGoop = true; Circle(manager, "IgniteGoopCircle", zero);
            Check(plugin.goopPackets == 9 && plugin.goopTransformDepth == 0, "network replay not published");
            ObserveAddCases();
            Console.WriteLine("GOOP_MUTATION_2105 checks={0} failures=0 native=false", checks);
        }
    }
}
