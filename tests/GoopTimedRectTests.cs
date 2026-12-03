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
        public MethodInfo method;
        public HarmonyMethod(MethodInfo method) { this.method = method; }
    }

    public sealed class Harmony { public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null) { } }

    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        { return type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static); }

        public static MethodInfo Method(Type type, string name, Type[] types = null)
        {
            BindingFlags search = BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance | BindingFlags.Static;
            return types == null ? type.GetMethod(name, search)
                : type.GetMethod(name, search, null, types, null);
        }
    }
}

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }

    public struct IntVector2
    {
        public int x, y;
        public IntVector2(int x, int y) { this.x = x; this.y = y; }
        public override bool Equals(object other)
        {
            return other is IntVector2 && ((IntVector2)other).x == x && ((IntVector2)other).y == y;
        }
        public override int GetHashCode() { return x * 397 ^ y; }
    }

    public static class Time
    {
        public static float unscaledTime;
        public static int frameCount;
        public static float deltaTime = 0.1f;
    }

    public static class BraveTime
    {
        public static float DeltaTime { get { return Time.deltaTime; } }
    }
}

public class GameManager
{
    public static GameManager Instance;
    public bool IsLoadingLevel;
}

public class GoopDefinition
{
    public string name = "BossStatuesGoop";
    public bool usesLifespan = true;
    public float lifespan = 5f, fadePeriod = 1f;
    public float lifespanRadialReduction = 3f;
    public float GetLifespan(float radialFraction)
    {
        return usesLifespan ? lifespan - lifespanRadialReduction * radialFraction : float.MaxValue;
    }
}

public class GoopCell : DeadlyDeadlyGoopManager.GoopPositionData { }

public class DeadlyDeadlyGoopManager
{
    public class GoopPositionData : GoopObservedAddFixtureCell { }
    public const float GOOP_GRID_SIZE = 1f;
    public static DeadlyDeadlyGoopManager Current;
    public GoopDefinition goopDefinition = new GoopDefinition();
    private static int nextId;
    private readonly int id = ++nextId;
    private readonly Dictionary<IntVector2, GoopCell> m_goopedCells = new Dictionary<IntVector2, GoopCell>();
    public Dictionary<IntVector2, GoopCell> cells { get { return m_goopedCells; } }
    public bool rejectAdds;
    public int GetInstanceID() { return id; }

    public void TimedAddGoopRect(Vector2 min, Vector2 max, float duration)
    {
        IEnumerator step = TimedAddGoopRect_CR(min, max, duration);
        EtgMultiplayerPlugin.GoopTimedRectIteratorPostfix(this, ref step);
        while (step.MoveNext()) { }
    }

    public IEnumerator TimedAddGoopRect_CR(Vector2 min, Vector2 max, float duration)
    {
        float elapsed = 0f;
        float lastT = 0f;
        while (elapsed < duration && !GameManager.Instance.IsLoadingLevel)
        {
            elapsed += BraveTime.DeltaTime;
            Time.frameCount++;
            float progress = elapsed / duration;
            progress = 1f - (progress - 1f) * (progress - 1f);
            int minX = (int)Math.Floor(min.x), minY = (int)Math.Floor(min.y);
            float maxX = minX + ((int)Math.Ceiling(max.x) - minX) * progress;
            float maxY = minY + ((int)Math.Ceiling(max.y) - minY) * progress;
            float lastX = minX + ((int)Math.Ceiling(max.x) - minX) * lastT;
            float lastY = minY + ((int)Math.Ceiling(max.y) - minY) * lastT;
            for (int cellX = minX; cellX < maxX; cellX++)
                for (int cellY = minY; cellY < maxY; cellY++)
                    if (cellX > lastX || cellY > lastY)
                        AddGoopedPosition(new IntVector2(cellX, cellY));
            lastT = progress;
            yield return null;
        }
    }

    public void AddGoopRect(Vector2 min, Vector2 max)
    {
        EtgMultiplayerPlugin.GoopPrimitivePrefix();
        for (int cellX = (int)min.x; cellX < (int)max.x; cellX++)
            for (int cellY = (int)min.y; cellY < (int)max.y; cellY++)
                AddGoopedPosition(new IntVector2(cellX, cellY), 0f, false, -1, -1);
        EtgMultiplayerPlugin.GoopRectPostfix(this, min, max);
    }

    public void AddGoopPoints(List<Vector2> points)
    {
        EtgMultiplayerPlugin.GoopAddPointsPrefix(this);
        try
        {
            for (int pointIndex = 0; pointIndex < points.Count; pointIndex++)
                AddGoopedPosition(new IntVector2((int)points[pointIndex].x,
                    (int)points[pointIndex].y), 0.5f, false, -1, -1);
        }
        finally
        {
            EtgMultiplayerPlugin.GoopAddPointsPostfix();
        }
    }

    public void AddGoopedPosition(IntVector2 cell)
    {
        AddGoopedPosition(cell, 0f, false, -1, -1);
    }

    public void AddGoopedPosition(IntVector2 cell, float fraction, bool suppress, int source, int frame)
    {
#if GOOP_OBSERVED_ADD
        EtgMultiplayerPlugin.GoopAddObservation observation;
        EtgMultiplayerPlugin.GoopAddPositionPrefix(this, out observation);
#elif GOOP_ADD_STATE
        bool existed;
        EtgMultiplayerPlugin.GoopAddPositionPrefix(this, cell, out existed);
#else
        EtgMultiplayerPlugin.GoopAddPositionPrefix();
#endif
        try
        {
            if (rejectAdds) return;
            GoopCell existing;
            if (cells.TryGetValue(cell, out existing))
            {
#if GOOP_OBSERVED_ADD
                EtgMultiplayerPlugin.GoopObserveAddRefresh(existing);
#endif
                existing.remainingLifespan = Math.Max(existing.remainingLifespan, goopDefinition.GetLifespan(fraction));
                existing.lifespanOverridden = true;
                existing.lastSourceID = source;
            }
            else
            {
                cells[cell] = new GoopCell { remainingLifespan = goopDefinition.GetLifespan(fraction), lastSourceID = source };
#if GOOP_OBSERVED_ADD
                EtgMultiplayerPlugin.GoopObserveAddCreation();
#endif
            }
        }
        finally
        {
#if GOOP_OBSERVED_ADD
            EtgMultiplayerPlugin.GoopAddPositionPostfix(this, cell, fraction, suppress, source, frame, observation);
#elif GOOP_ADD_STATE
            EtgMultiplayerPlugin.GoopAddPositionPostfix(this, cell, fraction, suppress, source, frame, existed);
#else
            EtgMultiplayerPlugin.GoopAddPositionPostfix(this, cell, fraction, suppress, source, frame);
#endif
        }
    }
}

public struct GoopOp
{
    public byte op;
    public ushort definitionIndex;
    public ulong opId;
    public uint tick;
    public float recordedAt;
    public float lifespanSeconds;
    public uint sourceCauseId;
    public bool suppressSplashes;
    public float ax, ay, bx, by, cx;
}

internal class GoopTimedRectTests
{
    private static int checks, failures;

    internal static void Check(bool ok, string name)
    {
        checks++;
        if (!ok) { failures++; Console.WriteLine("FAIL " + name); }
        else Console.WriteLine("PASS " + name);
    }

    public static int Main()
    {
        EtgMultiplayerPlugin.CheckSourceContract();
        EtgMultiplayerPlugin.TimedRectCases();
        EtgMultiplayerPlugin.AuthorityCases();
        EtgMultiplayerPlugin.ScopeCases();
        EtgMultiplayerPlugin.RefreshAndRefusalCases();
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
            + " nativeUnityExecution=false");
        return failures == 0 ? 0 : 1;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void Check(bool ok, string name) { GoopTimedRectTests.Check(ok, name); }

        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted;
        private bool hosting;
        private bool applyingNetworkGoop;
        private bool goopNativeInstalling;
        private uint goopHostTick;
        private ulong nextGoopOpId = 1UL;
        private readonly List<GoopOp> goopBatch = new List<GoopOp>();
        private readonly List<GoopOp> goopJournal = new List<GoopOp>();
        private float goopFlushAt = -1f;
        private long goopCellPublishedAdd, goopCellNestedAddPos, goopCellAddArgs,
            goopLocalAuthorRejects,
            goopCellApplySuppressed, goopCellInstallSuppressed, goopDefinitionOverflow,
            goopNativeCellAdds, goopNativeCellAddPointsCalls;
        private int goopCellReplayGuard;
        private bool goopAddPointsAuthority;
#if GOOP_PRIMITIVE_MUTATION && !GOOP_OBSERVED_ADD
        private sealed class FixtureLens { public bool supported = true; }
        private static readonly FixtureLens goopLens = new FixtureLens();
        private bool GoopNativeCellState(DeadlyDeadlyGoopManager manager, IntVector2 cell, out bool exists, out bool onFire)
        {
            exists = manager != null && manager.cells.ContainsKey(cell);
            onFire = false;
            return goopLens.supported && manager != null;
        }
#endif
        private readonly List<string> log = new List<string>();
        private void LogBoth(string text) { log.Add(text); }

        private static bool GoopPublishAllowed(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager)
        {
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.applyingNetworkGoop
                || manager == null || manager.goopDefinition == null)
            {
                if (plugin != null && plugin.sessionStarted && !plugin.hosting && !plugin.applyingNetworkGoop)
                    plugin.goopLocalAuthorRejects++;
                return false;
            }
            return true;
        }

        private static void GoopRecord(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager,
            byte op, float ax, float ay, float bx, float by, float cx, int sourceCause,
            bool suppressSplashes)
        {
            GoopOp record = new GoopOp();
            record.op = op;
            record.ax = ax; record.ay = ay; record.bx = bx; record.by = by; record.cx = cx;
            plugin.goopBatch.Add(record);
        }

        private static void GoopRecordCell(EtgMultiplayerPlugin plugin, DeadlyDeadlyGoopManager manager,
            byte op, int cellX, int cellY, float fraction)
        {
            GoopOp record = new GoopOp();
            record.op = op;
            record.ax = cellX; record.ay = cellY; record.bx = fraction;
            plugin.goopBatch.Add(record);
            if (op == GoopWire.OpAddCell) plugin.goopCellPublishedAdd++;
        }

        private static EtgMultiplayerPlugin Host(bool hosting)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
#if GOOP_OBSERVED_ADD
            EnableFixtureGoopObservation();
#endif
            plugin.sessionStarted = true;
            plugin.hosting = hosting;
            Time.unscaledTime = 10f;
            Time.frameCount = 100;
            GameManager.Instance = new GameManager();
            DeadlyDeadlyGoopManager.Current = new DeadlyDeadlyGoopManager();
            goopTimedRectScope = null;
            return plugin;
        }

        private static int Count(byte kind)
        {
            int count = 0;
            for (int index = 0; index < Instance.goopBatch.Count; index++)
                if (Instance.goopBatch[index].op == kind) count++;
            return count;
        }

        private static string CellList()
        {
            List<string> cells = new List<string>();
            foreach (KeyValuePair<IntVector2, GoopCell> pair in DeadlyDeadlyGoopManager.Current.cells)
                cells.Add(pair.Key.x + "," + pair.Key.y);
            cells.Sort(StringComparer.Ordinal);
            return string.Join(";", cells.ToArray());
        }

        internal static void CheckSourceContract()
        {
            string source = System.IO.File.ReadAllText(Environment.GetEnvironmentVariable("ETGM_GOOP_SOURCE"));
            string install = MethodSpan(source, "private void InstallGoopHooks(Harmony harmony)");
            Check(install.Contains("GoopTimedRectIteratorPostfix"),
                "timed-rect-iterator-hook-is-installed");
            string postfix = MethodSpan(source,
                "public static void GoopAddPositionPostfix(DeadlyDeadlyGoopManager __instance,");
            Check(postfix.Contains("ReferenceEquals(goopTimedRectScope, __instance)"),
                "timed-rect-postfix-is-scoped-by-manager");
            Check(postfix.Contains("!plugin.goopAddPointsAuthority"),
                "add-points-authority-gate-is-retained");
            Check(!postfix.Contains("fromTimedRect && __1 == 0f ? 1f : __1")
                && postfix.Contains("GoopWire.OpAddCell, __0.x, __0.y, __1"),
                "timed-rect-keeps-native-fraction");
        }

        private static string MethodSpan(string source, string signature)
        {
            int start = source.IndexOf(signature, StringComparison.Ordinal);
            int open = start < 0 ? -1 : source.IndexOf('{', start);
            int depth = 0;
            for (int index = open; index >= 0 && index < source.Length; index++)
            {
                if (source[index] == '{') depth++;
                if (source[index] != '}') continue;
                depth--;
                if (depth == 0) return source.Substring(start, index - start + 1);
            }
            throw new InvalidOperationException("product member missing: " + signature);
        }

        internal static void TimedRectCases()
        {
            EtgMultiplayerPlugin plugin = Host(true);
            DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Current;
            manager.TimedAddGoopRect(new Vector2(0f, 0f), new Vector2(4f, 4f), 2f);
            Check(Count(GoopWire.OpRect) == 0, "timed-rect-does-not-publish-a-finished-area-op");
            Console.WriteLine("timed-rect counts published=" + plugin.goopCellPublishedAdd
                + " batchAdd=" + Count(GoopWire.OpAddCell) + " native=" + plugin.goopNativeCellAdds
                + " cells=" + manager.cells.Count + " frames=" + Time.frameCount
                + " fixtureMoveNext=20 nativeUnityFrames=false");
            Check(plugin.goopCellPublishedAdd == 15 && Count(GoopWire.OpAddCell) == 15,
                "timed-rect-publishes-the-real-per-frame-cells");
            Check(CellList() == "0,1;0,2;0,3;1,0;1,1;1,2;1,3;2,0;2,1;2,2;2,3;3,0;3,1;3,2;3,3",
                "timed-rect-native-final-shape-omits-the-origin-cell");
            Check(Time.frameCount == 120 && Count(GoopWire.OpAddCell) == 15,
                "timed-rect-individual-move-next-frames-produce-fifteen-actual-adds");
            bool nativeZeroFraction = true;
            for (int index = 0; index < plugin.goopBatch.Count; index++)
                if (plugin.goopBatch[index].op == GoopWire.OpAddCell
                    && plugin.goopBatch[index].bx != 0f)
                    nativeZeroFraction = false;
            Check(nativeZeroFraction && plugin.goopCellAddArgs == 0,
                "timed-rect-native-default-fraction-stays-zero");
            Check(plugin.goopNativeCellAdds == 15 && plugin.goopCellNestedAddPos == 0,
                "timed-rect-native-adds-are-fully-attributed");
            IntVector2 sample = new IntVector2(1, 1);
            float wireFraction = 0f;
            for (int index = 0; index < plugin.goopBatch.Count; index++)
                if (plugin.goopBatch[index].op == GoopWire.OpAddCell)
                {
                    sample = new IntVector2((int)plugin.goopBatch[index].ax,
                        (int)plugin.goopBatch[index].ay);
                    wireFraction = plugin.goopBatch[index].bx;
                    break;
                }
            float hostLifespan = manager.cells[sample].remainingLifespan;
            GoopDefinition definition = manager.goopDefinition;
            DeadlyDeadlyGoopManager clientManager = new DeadlyDeadlyGoopManager();
            clientManager.goopDefinition = definition;
            EtgMultiplayerPlugin previousInstance = Instance;
            Instance = null;
            clientManager.AddGoopedPosition(sample, wireFraction, false, -1, -1);
            Instance = previousInstance;
            float clientLifespan = clientManager.cells[sample].remainingLifespan;
            Check(hostLifespan == clientLifespan && hostLifespan == definition.lifespan
                && definition.lifespanRadialReduction > 0f
                && definition.GetLifespan(1f) < hostLifespan,
                "timed-rect-zero-fraction-replays-the-host-longest-lifespan");

            GoopOpWire wireZeroOp = new GoopOpWire {
                opId = 1, tick = 1, remainingTicks = GoopWire.EternalRemainingTicks,
                definitionIndex = 0, kind = GoopWire.OpAddCell,
                ax = 1f, ay = 1f, bx = 0f, by = 0f, cx = 0f };
            GoopWireError wireZeroError;
            bool wireZeroAccepted = GoopWire.ValidateOps(
                GoopWire.BuildOps(new List<GoopOpWire> { wireZeroOp }, 1, 1, false, 204),
                204, 8, out wireZeroError);
            Check(wireZeroAccepted && wireZeroError == GoopWireError.None,
                "timed-rect-wire-zero-fraction-accepted");
            GoopOpWire wireNegativeOp = wireZeroOp;
            wireNegativeOp.bx = -0.5f;
            GoopWireError wireNegativeError;
            bool wireNegativeAccepted = GoopWire.ValidateOps(
                GoopWire.BuildOps(new List<GoopOpWire> { wireNegativeOp }, 1, 1, false, 204),
                204, 8, out wireNegativeError);
            Check(!wireNegativeAccepted && wireNegativeError == GoopWireError.RadiusOutOfRange,
                "timed-rect-wire-negative-fraction-rejected");

            plugin.goopBatch.Clear();
            plugin.goopJournal.Clear();
            manager.AddGoopRect(new Vector2(5f, 5f), new Vector2(7f, 7f));
            Check(Count(GoopWire.OpRect) == 1 && Count(GoopWire.OpAddCell) == 0,
                "ordinary-rect-stays-a-single-area-op");
            Check(plugin.goopCellNestedAddPos == 4, "ordinary-rect-inner-adds-are-excluded");

            manager.AddGoopPoints(new List<Vector2> { new Vector2(9f, 9f) });
            Check(Count(GoopWire.OpAddCell) == 1 && plugin.goopNativeCellAdds == 16,
                "beam-add-points-still-publishes-per-cell");

            plugin.goopBatch.Clear();
            manager.AddGoopPoints(new List<Vector2> { new Vector2(9f, 9f) });
            Check(Count(GoopWire.OpAddCell) == 1 && plugin.goopCellPublishedAdd == 17,
                "beam-same-frame-native-refresh-is-published");

            plugin.goopBatch.Clear();
            GoopAddPointsPrefix(manager);
            manager.AddGoopedPosition(new IntVector2(10, 9), 0f, false, -1, -1);
            GoopAddPointsPostfix();
            Check(Count(GoopWire.OpAddCell) == 1 && plugin.goopBatch[0].bx == 0f
                && plugin.goopCellAddArgs == 0,
                "beam-same-frame-new-cell-zero-fraction-is-captured");
        }

        internal static void AuthorityCases()
        {
            EtgMultiplayerPlugin client = Host(false);
            DeadlyDeadlyGoopManager.Current.TimedAddGoopRect(new Vector2(0f, 0f), new Vector2(2f, 2f), 1f);
            Check(client.goopCellPublishedAdd == 0 && client.goopBatch.Count == 0,
                "client-timed-rect-publishes-nothing");

            EtgMultiplayerPlugin host = Host(true);
            host.sessionStarted = false;
            DeadlyDeadlyGoopManager.Current.TimedAddGoopRect(new Vector2(0f, 0f), new Vector2(2f, 2f), 1f);
            Check(host.goopCellPublishedAdd == 0 && host.goopBatch.Count == 0
                && host.goopLocalAuthorRejects == 0,
                "no-session-timed-rect-publishes-nothing-and-does-not-misclassify-a-client");

            host = Host(true);
            host.applyingNetworkGoop = true;
            DeadlyDeadlyGoopManager.Current.TimedAddGoopRect(new Vector2(0f, 0f), new Vector2(2f, 2f), 1f);
            Check(host.goopCellPublishedAdd == 0 && host.goopCellApplySuppressed > 0,
                "network-replay-timed-rect-is-suppressed");

            host = Host(true);
            host.goopNativeInstalling = true;
            DeadlyDeadlyGoopManager.Current.TimedAddGoopRect(new Vector2(0f, 0f), new Vector2(2f, 2f), 1f);
            Check(host.goopCellPublishedAdd == 0 && host.goopCellInstallSuppressed > 0,
                "install-timed-rect-is-suppressed");
        }

        private sealed class OuterThenInner : IEnumerator
        {
            private int step;
            public object Current { get { return null; } }
            public bool MoveNext()
            {
                if (step == 0)
                {
                    Check(ReferenceEquals(goopTimedRectScope, DeadlyDeadlyGoopManager.Current),
                        "timed-rect-scope-active-on-outer-resume");
                    DeadlyDeadlyGoopManager other = new DeadlyDeadlyGoopManager();
                    IEnumerator nested = new SingleAdd(other);
                    EtgMultiplayerPlugin.GoopTimedRectIteratorPostfix(other, ref nested);
                    nested.MoveNext();
                    Check(ReferenceEquals(goopTimedRectScope, DeadlyDeadlyGoopManager.Current),
                        "nested-timed-rect-restores-the-outer-scope");
                    step++;
                    return true;
                }
                return false;
            }
            public void Reset() { throw new NotSupportedException(); }
        }

        private sealed class SingleAdd : IEnumerator
        {
            private readonly DeadlyDeadlyGoopManager manager;
            private bool done;
            public SingleAdd(DeadlyDeadlyGoopManager manager) { this.manager = manager; }
            public object Current { get { return null; } }
            public bool MoveNext()
            {
                if (done) return false;
                Check(ReferenceEquals(goopTimedRectScope, manager), "nested-timed-rect-scope-active");
                done = true;
                return true;
            }
            public void Reset() { throw new NotSupportedException(); }
        }

        internal static void ScopeCases()
        {
            Host(true);
            IEnumerator outer = new OuterThenInner();
            DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Current;
            goopTimedRectScope = null;
            EtgMultiplayerPlugin.GoopTimedRectIteratorPostfix(manager, ref outer);
            outer.MoveNext();
            Check(goopTimedRectScope == null, "timed-rect-scope-restored-after-outer-resume");

            goopTimedRectScope = manager;
            manager.AddGoopedPosition(new IntVector2(20, 20));
            Check(Instance.goopCellPublishedAdd == 1 && Instance.goopLocalAuthorRejects == 0,
                "timed-rect-scope-add-is-published-without-an-iterator");
            goopTimedRectScope = null;
            manager.AddGoopedPosition(new IntVector2(21, 20));
            Check(Instance.goopCellPublishedAdd == 1 && Instance.goopCellNestedAddPos == 1,
                "out-of-scope-add-is-not-published");
        }

        internal static void RefreshAndRefusalCases()
        {
#if GOOP_ADD_STATE || GOOP_OBSERVED_ADD
            EtgMultiplayerPlugin plugin = Host(true);
            DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Current;
            var points = new List<Vector2> { new Vector2(9f, 9f) };
            manager.AddGoopPoints(points);
            manager.AddGoopPoints(points);
            manager.cells[new IntVector2(9, 9)].remainingLifespan = 2f;
            manager.AddGoopPoints(points);
            Check(Count(GoopWire.OpAddCell) == 2, "first repeat is published but subsequent same-frame refresh is throttled");
            Time.unscaledTime += 0.10f;
            manager.cells[new IntVector2(9, 9)].remainingLifespan = 2f;
            manager.AddGoopPoints(points);
            Check(Count(GoopWire.OpAddCell) == 2, "refresh remains throttled before the cooldown");
            new DeadlyDeadlyGoopManager().AddGoopPoints(points);
            Check(Count(GoopWire.OpAddCell) == 3, "refresh identity is scoped by manager");
            Time.unscaledTime += 0.10f;
            manager.cells[new IntVector2(9, 9)].remainingLifespan = 2f;
            manager.AddGoopPoints(points);
            Check(Count(GoopWire.OpAddCell) == 4, "expired refresh time allows the next native refresh");
#if GOOP_PRIMITIVE_MUTATION
            plugin.goopBatch.Clear();
            manager.rejectAdds = true;
            manager.AddGoopPoints(new List<Vector2> { new Vector2(20f, 20f) });
            manager.AddGoopRect(new Vector2(20f, 20f), new Vector2(22f, 22f));
            Check(plugin.goopBatch.Count == 0 && plugin.goopPrimitiveDepth == 0 && plugin.goopAddPositionDepth == 0,
                "refused empty beam and rectangle produce no wire operations and balance depth");
            manager.rejectAdds = false;
            manager.AddGoopRect(new Vector2(20f, 20f), new Vector2(22f, 22f));
            Check(Count(GoopWire.OpRect) == 1 && Count(GoopWire.OpAddCell) == 0,
                "valid rectangle after refusal is not swallowed or double-stamped");
#endif
#endif
        }

    }
}
