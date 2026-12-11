using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// #254: per-cell goop capture (native IgniteCell / RemoveGoopedPosition / ForceClearGoopsInCell /
// AddGoopPoints) and its wire kinds 11-14.
//
// The product members under test are extracted verbatim from src/EtgMultiplayerGoop.cs by
// tools/extract_product_members.ps1 (the capture chain, the record helpers and ApplyGoopOp); the
// product wire file is compiled directly.  The Unity/native entries are stand-ins whose bodies are
// driven exactly as the shipping Harmony patches drive the real ones: a prefix before the body, the
// body, then the postfix.  GOOP_GRID_SIZE is 1 in this model so the native cellPos -> local cell
// conversion is arithmetic the suite can state, not a coincidence of the fixture.
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator /(Vector2 value, float divisor) { return new Vector2(value.x / divisor, value.y / divisor); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
    }
    public static class Mathf
    {
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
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
    }
}

public static class BraveTime
{
    public static float ScaledTimeSinceStartup { get { return UnityEngine.Time.unscaledTime; } }
}

public class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel;
}

public class GoopDefinition
{
    public string name = "Green";
    public bool usesLifespan = true;
    public float lifespan = 5f, fadePeriod = 1f;
    public float lifespanRadialReduction = 3f;
    public bool CanBeIgnited = true;
    public bool CanBeFrozen = true, CanBeElectrified = true, ignitionChangesLifetime;
    public float freezeLifespan = 10f, ignitedLifetime = 5f;
    public float GetLifespan(float radialFraction)
    {
        return usesLifespan ? lifespan - lifespanRadialReduction * radialFraction : float.MaxValue;
    }
}

public class GoopCell : DeadlyDeadlyGoopManager.GoopPositionData { }

public class DeadlyDeadlyGoopManager
{
    public class GoopPositionData : GoopObservedAddFixtureCell
    {
        public bool IsOnFire;
        public int frameGooped;
    }
    public static readonly List<DeadlyDeadlyGoopManager> Managers = new List<DeadlyDeadlyGoopManager>();
    public DeadlyDeadlyGoopManager() { Managers.Add(this); }
    public static DeadlyDeadlyGoopManager Current;
    public static float GOOP_GRID_SIZE = 1f;
    public int GetInstanceID() { return Managers.IndexOf(this); }
    public GoopDefinition goopDefinition = new GoopDefinition();
    public readonly Dictionary<IntVector2, GoopCell> cells = new Dictionary<IntVector2, GoopCell>();
    public readonly List<string> Entries = new List<string>();
    public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(GoopDefinition d) { return Current; }

    private GoopCell Cell(IntVector2 key)
    {
        GoopCell cell;
        if (!cells.TryGetValue(key, out cell))
        {
            cell = new GoopCell();
            cell.remainingLifespan = goopDefinition.lifespan + goopDefinition.fadePeriod;
            cells.Add(key, cell);
        }
        return cell;
    }

    // Five primitives: prefix marks the area entry, the postfix (called by the fixture) is the
    // product's own GoopCirclePostfix etc., which starts by leaving the prefix.
    public void AddGoopCircle(Vector2 center, float radius, int sourceID = -1,
        bool suppressSplashes = false, int sourceFrameCount = -1)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopPrimitivePrefix();
        Entries.Add("AddGoopCircle");
        AddGoopedPosition(new IntVector2((int)center.x, (int)center.y), 1f, suppressSplashes, sourceID,
            sourceFrameCount);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopCirclePostfix(this, center, radius, sourceID, suppressSplashes);
    }

    public void AddGoopRing(Vector2 center, float minRadius, float maxRadius, int sourceID = -1,
        bool suppressSplashes = false, int sourceFrameCount = -1)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopPrimitivePrefix();
        Entries.Add("AddGoopRing");
        AddGoopedPosition(new IntVector2((int)center.x, (int)center.y), 1f, suppressSplashes, sourceID,
            sourceFrameCount);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopRingPostfix(this, center, minRadius, maxRadius, sourceID,
            suppressSplashes);
    }

    public void AddGoopLine(Vector2 p1, Vector2 p2, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopPrimitivePrefix();
        Entries.Add("AddGoopLine");
        AddGoopedPosition(new IntVector2((int)p1.x, (int)p1.y), 1f, false, -1, -1);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopLinePostfix(this, p1, p2, radius);
    }

    public void AddGoopRect(Vector2 min, Vector2 max)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopPrimitivePrefix();
        Entries.Add("AddGoopRect");
        AddGoopedPosition(new IntVector2((int)min.x, (int)min.y), 1f, false, -1, -1);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopRectPostfix(this, min, max);
    }

    public void RemoveGoopCircle(Vector2 center, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopPrimitivePrefix();
        Entries.Add("RemoveGoopCircle");
        List<IntVector2> inside = new List<IntVector2>();
        foreach (KeyValuePair<IntVector2, GoopCell> pair in cells)
            if (pair.Key.x == (int)center.x && pair.Key.y == (int)center.y) inside.Add(pair.Key);
        for (int i = 0; i < inside.Count; i++) RemoveGoopedPosition(inside[i]);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopRemoveCirclePostfix(this, center, radius);
    }

    // The transformation the C10-style spread reaches: its body calls IgniteCell, exactly like
    // IgniteGoopCircle's per-cell loop.
    public void IgniteGoopCircle(Vector2 center, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformCirclePrefix(this, center, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("IgniteGoopCircle"));
        Entries.Add("IgniteGoopCircle");
        IntVector2 key = new IntVector2((int)center.x, (int)center.y);
        if (cells.ContainsKey(key)) IgniteCell(key);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPostfix(this, center, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("IgniteGoopCircle"));
    }

    // The other five transformation entries exist for the replay switch the apply path uses; their
    // bodies mirror IgniteGoopCircle (the prefix/postfix pair brackets the native call).
    public void FreezeGoopCircle(Vector2 center, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformCirclePrefix(this, center, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("FreezeGoopCircle"));
        Entries.Add("FreezeGoopCircle");
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPostfix(this, center, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("FreezeGoopCircle"));
    }

    public void ElectrifyGoopCircle(Vector2 center, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformCirclePrefix(this, center, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("ElectrifyGoopCircle"));
        Entries.Add("ElectrifyGoopCircle");
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPostfix(this, center, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("ElectrifyGoopCircle"));
    }

    public void IgniteGoopLine(Vector2 p1, Vector2 p2, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPrefix();
        Entries.Add("IgniteGoopLine");
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformLinePostfix(this, p1, p2, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("IgniteGoopLine"));
    }

    public void FreezeGoopLine(Vector2 p1, Vector2 p2, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPrefix();
        Entries.Add("FreezeGoopLine");
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformLinePostfix(this, p1, p2, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("FreezeGoopLine"));
    }

    public void ElectrifyGoopLine(Vector2 p1, Vector2 p2, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPrefix();
        Entries.Add("ElectrifyGoopLine");
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformLinePostfix(this, p1, p2, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("ElectrifyGoopLine"));
    }

    // ④ AddGoopPoints: the bitmap entry.  One point -> one bitmap cell -> one AddGoopedPosition with
    // the bitmap's fraction, which is the argument shape the capture asserts.
    public void AddGoopPoints(List<Vector2> points, float radius, Vector2 excludeCenter, float excludeRadius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopAddPointsPrefix(this);
        try
        {
            Entries.Add("AddGoopPoints");
            for (int i = 0; i < points.Count; i++)
            {
                IntVector2 cell = new IntVector2((int)(points[i].x / GOOP_GRID_SIZE),
                    (int)(points[i].y / GOOP_GRID_SIZE));
                AddGoopedPosition(cell, 0.5f, false, -1, -1);
            }
        }
        finally
        {
            EtgMultiplayer.EtgMultiplayerPlugin.GoopAddPointsPostfix();
        }
    }

    public void AddGoopedPosition(IntVector2 pos, float radiusFraction, bool suppressSplashes,
        int sourceId, int sourceFrameCount)
    {
#if GOOP_OBSERVED_ADD
        EtgMultiplayer.EtgMultiplayerPlugin.GoopAddObservation observation;
        EtgMultiplayer.EtgMultiplayerPlugin.GoopAddPositionPrefix(this, out observation);
#else
        bool wasOccupied;
        EtgMultiplayer.EtgMultiplayerPlugin.GoopAddPositionPrefix(this, pos, out wasOccupied);
#endif
        try
        {
            Entries.Add("AddGoopedPosition");
            if (GameManager.Instance != null && GameManager.Instance.IsLoadingLevel) return;
            GoopCell existing;
            if (cells.TryGetValue(pos, out existing))
            {
#if GOOP_OBSERVED_ADD
                EtgMultiplayer.EtgMultiplayerPlugin.GoopObserveAddRefresh(existing);
#endif
                existing.remainingLifespan = Math.Max(existing.remainingLifespan, goopDefinition.GetLifespan(radiusFraction));
                existing.lifespanOverridden = true;
                existing.lastSourceID = sourceId;
                return;
            }
            foreach (DeadlyDeadlyGoopManager manager in Managers)
                if (manager != this && manager.cells.ContainsKey(pos)) manager.RemoveGoopedPosition(pos);
            GoopCell cell = new GoopCell();
            cell.frameGooped = sourceFrameCount < 0 ? Time.frameCount : sourceFrameCount;
            cell.lastSourceID = sourceId;
            cell.remainingLifespan = goopDefinition.GetLifespan(radiusFraction);
            cells[pos] = cell;
#if GOOP_OBSERVED_ADD
            EtgMultiplayer.EtgMultiplayerPlugin.GoopObserveAddCreation();
#endif
        }
        finally
        {
#if GOOP_OBSERVED_ADD
            EtgMultiplayer.EtgMultiplayerPlugin.GoopAddPositionPostfix(this, pos, radiusFraction,
                suppressSplashes, sourceId, sourceFrameCount, observation);
#else
            EtgMultiplayer.EtgMultiplayerPlugin.GoopAddPositionPostfix(this, pos, radiusFraction,
                suppressSplashes, sourceId, sourceFrameCount, wasOccupied);
#endif
        }
    }

    public void RemoveGoopedPosition(IntVector2 pos)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopRemovePositionPrefix(this, pos);
        try
        {
            Entries.Add("RemoveGoopedPosition");
            cells.Remove(pos);
        }
        finally
        {
            EtgMultiplayer.EtgMultiplayerPlugin.GoopRemovePositionPostfix(this, pos);
        }
    }

    // The List overload loops the single-cell one (the shape LateUpdate uses).
    public void RemoveGoopedPosition(List<IntVector2> positions)
    {
        for (int i = 0; i < positions.Count; i++) RemoveGoopedPosition(positions[i]);
    }

    public void IgniteCell(IntVector2 key)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopIgniteCellPrefix(this, key);
        try
        {
            Entries.Add("IgniteCell");
            if (!goopDefinition.CanBeIgnited) return;
            GoopCell cell = Cell(key);
            cell.IsOnFire = true;
        }
        finally
        {
            EtgMultiplayer.EtgMultiplayerPlugin.GoopIgniteCellPostfix(this, key);
        }
    }

    // ③ static force-clear: the shipping body converts its argument to the manager-local grid and
    // removes the mapped cell through RemoveGoopedPosition (which is exactly the inner call the
    // capture must attribute to :rmForceClear).
    public static void ForceClearGoopsInCell(IntVector2 cellPos)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopForceClearPrefix(cellPos);
        try
        {
            DeadlyDeadlyGoopManager manager = Current;
            if (manager == null) return;
            IntVector2 local = new IntVector2((int)((float)cellPos.x / GOOP_GRID_SIZE),
                (int)((float)cellPos.y / GOOP_GRID_SIZE));
            manager.RemoveGoopedPosition(local);
        }
        finally
        {
            EtgMultiplayer.EtgMultiplayerPlugin.GoopForceClearPostfix(cellPos);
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
    public bool friendlySource;
    public float ax, ay, bx, by, cx;
}

namespace EtgMultiplayer
{
    // Only native storage/catalog boundaries and the apply-path bookkeeping this ticket does not
    // change are stand-ins; the capture members and ApplyGoopOp are the product's own code.
    partial class EtgMultiplayerPlugin
    {
        private int goopFriendlyAuthorDepth;
        private bool goopApplyingFriendly;
        private void TrackFriendlyGoopCellAdd(DeadlyDeadlyGoopManager manager, IntVector2 cell) { }
        private void TrackFriendlyGoopCellRemove(DeadlyDeadlyGoopManager manager, IntVector2 cell) { }
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private bool hosting = true;
        private bool applyingNetworkGoop;
        private uint goopHostTick;
        private ulong nextGoopOpId = 1UL;
        private readonly List<GoopOp> goopBatch = new List<GoopOp>();
        private readonly List<GoopOp> goopJournal = new List<GoopOp>();
        private const int GoopJournalCapacity = 512;
        private const int GoopJournalPruneSlack = 64;
        private const int GoopCutStageIdle = 0;
        private int goopCutStage = GoopCutStageIdle;
        private float goopFlushAt = -1f, goopDiagAt;
        private bool goopCutCollecting;
        private long goopStamps, goopDefinitionOverflow, goopExpiredReplayRejects;
        private long goopLocalAuthorRejects;
        private readonly List<string> log = new List<string>();

        // #254 per-cell capture state.
        private bool goopNativeInstalling;
        private int goopPrimitiveDepth, goopTransformDepth, goopAddPointsDepth, goopAddPositionDepth,
            goopForceClearDepth, goopCellReplayGuard;
        private bool goopIgniteCellPublishable, goopRemoveCellPublishable, goopForceClearPublishable,
            goopAddPointsAuthority;
        private long goopCellPublishedAdd, goopCellPublishedRemove, goopCellPublishedIgnite,
            goopCellPublishedForceClear;
        private long goopCellNestedPrim, goopCellNestedTransform, goopCellNestedAddPos, goopCellRmReadd,
            goopCellRmOp4, goopCellRmForceClear, goopCellRmAbsent, goopCellRmOther,
            goopCellRmBulkSnapshot, goopCellApplySuppressed, goopCellInstallSuppressed,
            goopCellAddArgs, goopCellDedupe,
            goopCellNoDefinition;
        private long goopCellAppliedAdd, goopCellAppliedRemove, goopCellAppliedIgnite,
            goopCellAppliedForceClear, goopCellFaults, goopCellRefused;
        private long goopCellInjectedIgniteVerified, goopCellInjectedRemoveVerified,
            goopCellInjectedForceClearApplied;
        private long goopTransformUnknowns, goopSourceCauseZeroCaptured, goopUnknownOpKindRejects;
        private long goopNativeCellAdds, goopNativeCellRemoves, goopNativeCellIgnites,
            goopNativeCellForceClears, goopNativeCellAddPointsCalls;
        private long goopNativeIgnitions, goopNativeIgnitionsDuringInstall;

        // Apply-path bookkeeping this ticket does not change: stubs, not product code.
        private ulong goopCutApplied, appliedGoopOpPrefix, goopNextExpectedOpId = 1UL;
        private readonly HashSet<ulong> appliedGoopOpIds = new HashSet<ulong>();
        private readonly Queue<ulong> appliedGoopOpOrder = new Queue<ulong>();
        private readonly List<ulong> goopUnresolvedOpIds = new List<ulong>();
        private readonly Dictionary<ulong, byte> goopUnresolvedAsks = new Dictionary<ulong, byte>();
        private bool goopSnapshotRequired;
        private const int clientGoopBaselinePhase = 0;
        private const int GoopBaselinePhaseIdle = 0;
        private const float GoopReplayAgeFloorSeconds = 0.5f;
        private long goopExpiredDistinctIds, goopReplayDuplicates, goopUnresolvedDuplicateLogs,
            goopUnknownDefinitions, goopOpsDeferredWhileLoading, goopMissingManagerRejects,
            goopCauseFormUnknowns, goopSourceCauseReplays, goopReplayAgedCells, goopReplayAgedOps;
        private bool goopDeferredPrompt;
        private List<GoopDefinition> goopDefinitions = new List<GoopDefinition>();
        private float goopNativeAgeLast;

        private ushort GoopDefinitionIndexFor(GoopDefinition definition)
        {
            int at = goopDefinitions.IndexOf(definition);
            if (at >= 0) return (ushort)at;
            if (goopDefinitions.Count >= 64) return 0xFFFF;
            goopDefinitions.Add(definition);
            return (ushort)(goopDefinitions.Count - 1);
        }
        private GoopDefinition GoopDefinitionByIndex(ushort index)
        {
            return index < goopDefinitions.Count ? goopDefinitions[index] : null;
        }
        private void LogBoth(string text) { log.Add(text); }
        private void NoteGoopCutManagerOp(object manager, ulong opId) { }
        private void NoteGoopDefinitionNeed() { }
        private void NoteGoopUnresolved(ulong opId, bool deferred) { }
        private void SettleGoopOp(ulong opId) { }
        private void GoopRepairSettled() { }
        private void RequestGoopReplay(string reason) { }
        private ulong GoopCut() { return goopCutApplied; }
        private int GoopNativeAgeCells(DeadlyDeadlyGoopManager manager, GoopOpWire op, float age, float life)
        {
            goopNativeAgeLast = age;
            return 1;
        }

        // The adapter's pre-state read and the four replay entries, against the fixture's own map.
        private bool GoopNativeCellState(DeadlyDeadlyGoopManager manager, IntVector2 cell,
            out bool exists, out bool onFire)
        {
            exists = false;
            onFire = false;
            if (manager == null) return false;
            GoopCell data;
            if (!manager.cells.TryGetValue(cell, out data)) return true;
            exists = true;
            onFire = data.IsOnFire;
            return true;
        }
        private sealed class Lens { public bool supported = true; }
        private static Lens goopLens = new Lens();
        private static readonly FieldInfo GoopMGoopedCellsField = typeof(DeadlyDeadlyGoopManager).GetField("cells");
        private struct GoopNativeLightCell
        {
            public bool isOnFire, isFrozen, lifespanOverridden;
            public float remainingLifespan, remainingFreezeTimer;
        }
        private static System.Collections.IDictionary GoopNativeCells(DeadlyDeadlyGoopManager manager) { return manager.cells; }
        private bool GoopNativeTryReadLight(System.Collections.IDictionary cells, IntVector2 key, out GoopNativeLightCell record)
        {
            GoopCell cell = cells[key] as GoopCell;
            record = new GoopNativeLightCell();
            if (cell == null) return false;
            record.isOnFire = cell.IsOnFire;
            record.remainingLifespan = cell.remainingLifespan;
            return true;
        }
        private bool GoopReplayCellAdd(DeadlyDeadlyGoopManager manager, IntVector2 cell, float fraction)
        {
            manager.AddGoopedPosition(cell, fraction, false, -1, -1);
            return true;
        }
        private bool GoopReplayCellRemove(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            manager.RemoveGoopedPosition(cell);
            return true;
        }
        private bool GoopReplayCellIgnite(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            manager.IgniteCell(cell);
            return true;
        }
        private bool GoopReplayCellForceClear(int x, int y)
        {
            DeadlyDeadlyGoopManager.ForceClearGoopsInCell(new IntVector2(x, y));
            return true;
        }

        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++;
            if (!ok) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static EtgMultiplayerPlugin Host()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
#if GOOP_OBSERVED_ADD
            EnableFixtureGoopObservation();
#endif
            Time.unscaledTime = 10f;
            Time.frameCount = 100;
            GameManager.Instance = new GameManager();
            DeadlyDeadlyGoopManager.Managers.Clear();
            DeadlyDeadlyGoopManager.Current = new DeadlyDeadlyGoopManager();
            plugin.goopDefinitions.Add(DeadlyDeadlyGoopManager.Current.goopDefinition);
            return plugin;
        }
        private static int CountKind(byte kind)
        {
            int n = 0;
            for (int i = 0; i < Instance.goopBatch.Count; i++) if (Instance.goopBatch[i].op == kind) n++;
            return n;
        }
        private static GoopOpWire WireOp(byte kind, float ax, float ay, float bx, uint remaining,
            ushort definition)
        {
            return new GoopOpWire { opId = 1, tick = 1, remainingTicks = remaining, definitionIndex = definition,
                kind = kind, ax = ax, ay = ay, bx = bx, by = 0f, cx = 0f };
        }
        private static bool Validate(params GoopOpWire[] ops)
        {
            GoopWireError error;
            return GoopWire.ValidateOps(GoopWire.BuildOps(new List<GoopOpWire>(ops), 1, 1, false, 139), 139, 8,
                out error);
        }
        private static GoopWireError ValidateError(byte revision, int? definitions, params GoopOpWire[] ops)
        {
            GoopWireError error;
            GoopWire.ValidateOps(GoopWire.BuildOps(new List<GoopOpWire>(ops), 1, 1, false, revision), revision,
                definitions, out error);
            return error;
        }

        public static int Main(string[] args)
        {
            string sourcePath = args != null && args.Length > 0 ? args[0] : null;
            string adapterPath = args != null && args.Length > 1 ? args[1] : null;
            if (args != null && args.Length > 2 && args[2] == "--capture-only")
            {
                CaptureCases();
                SameFrameCellCases();
                Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
                    + " nativeUnityExecution=false productMembersExtracted=true scope=capture-only");
                return failures == 0 ? 0 : 1;
            }
            WireCases();
            SelfTestRetryCases(sourcePath, adapterPath);
            ApplyGoopCellGateCases(sourcePath);
            CaptureCases();
            SameFrameCellCases();
            ApplyCases();
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
                + " nativeUnityExecution=false productMembersExtracted=true");
            return failures == 0 ? 0 : 1;
        }

        // Static span assertions for the retry contract (plan §10.4 / PREREG v1.5): `goopCellSelfTestDone
        // = true` may only appear inside the success branch, and the retry must be bounded per floor
        // (cap constant + reset + `:injRetry100`/`:injRetryCap`).  This reads the product source the
        // extracted members came from - it is not a runtime fixture - and the mutations below keep the
        // checks from being vacuous.
        private static void SelfTestRetryCases(string sourcePath, string adapterPath)
        {
            string source = null, adapter = null;
            try
            {
                if (sourcePath != null && System.IO.File.Exists(sourcePath))
                    source = System.IO.File.ReadAllText(sourcePath);
                if (adapterPath != null && System.IO.File.Exists(adapterPath))
                    adapter = System.IO.File.ReadAllText(adapterPath);
            }
            catch { source = null; adapter = null; }
            string span = source == null ? null
                : MethodSpan(source, "private void MaybeRunGoopCellCaptureSelfTest()");
            Check(span != null, "selftest-retry-method-span-found");
            Check(source != null && source.IndexOf("private const int GoopCellSelfTestAttemptCap = 600;",
                StringComparison.Ordinal) >= 0, "selftest-attempt-cap-constant-is-600-per-floor");
            if (span == null) return;
            Check(SelfTestRetryContract(span), "selftest-done-flag-assigned-only-in-the-success-branch");
            string eager = span.Replace("bool injected = RunGoopCellCaptureSelfTest();",
                "goopCellSelfTestDone = true; bool injected = RunGoopCellCaptureSelfTest();");
            Check(eager != span && !SelfTestRetryContract(eager),
                "selftest-span-check-rejects-eager-done-mutation");
            int gate = span.IndexOf("if (injected)", StringComparison.Ordinal);
            string withoutSuccess = gate < 0 ? span
                : span.Substring(0, gate) + span.Substring(span.IndexOf('}', gate) + 1);
            Check(!SelfTestRetryContract(withoutSuccess),
                "selftest-span-check-rejects-missing-success-branch");
            string noCap = span.Replace(">= GoopCellSelfTestAttemptCap", ">= int.MaxValue");
            Check(noCap != span && !SelfTestRetryContract(noCap),
                "selftest-span-check-rejects-missing-per-floor-cap");
            string noReset = span.Replace("goopCellSelfTestFloorAttempts = 0;", "");
            Check(noReset != span && !SelfTestRetryContract(noReset),
                "selftest-span-check-rejects-missing-per-floor-reset");
            // A run is done only when all four classes injected; ④②③ landing must not satisfy it.
            string adapterSpan = adapter == null ? null
                : MethodSpan(adapter, "private bool RunGoopCellCaptureSelfTest()");
            Check(adapterSpan != null, "selftest-adapter-span-found");
            if (adapterSpan != null)
            {
                Check(SelfTestFourClassContract(adapterSpan),
                    "selftest-done-requires-all-four-classes");
                string missingIgnite = adapterSpan.Replace("&& goopCellInjectedIgnite > 0", "&& true");
                Check(missingIgnite != adapterSpan && !SelfTestFourClassContract(missingIgnite),
                    "selftest-four-class-check-rejects-missing-ignite");
            }
        }

        private static bool SelfTestFourClassContract(string span)
        {
            if (span == null) return false;
            int complete = span.IndexOf(
                "bool complete = goopCellInjectedAdd > 0 && goopCellInjectedRemove > 0",
                StringComparison.Ordinal);
            if (complete < 0) return false;
            if (span.IndexOf("return complete;", complete, StringComparison.Ordinal) < 0) return false;
            return span.IndexOf("&& goopCellInjectedIgnite > 0", complete, StringComparison.Ordinal) >= 0
                && span.IndexOf("&& goopCellInjectedForceClear > 0", complete, StringComparison.Ordinal) >= 0
                && span.IndexOf("classes=", complete, StringComparison.Ordinal) >= 0;
        }

        // The four per-cell kinds are events, not terrain: the receiver must not drop them just because
        // the shape stream has holes or a baseline is installing, and the applied counters must sit on
        // the path that actually replays the native call (before its return, after the branch opens).
        private static void ApplyGoopCellGateCases(string sourcePath)
        {
            string source = null;
            try
            {
                if (sourcePath != null && System.IO.File.Exists(sourcePath))
                    source = System.IO.File.ReadAllText(sourcePath);
            }
            catch { source = null; }
            string span = source == null ? null
                : MethodSpan(source, "private bool ApplyGoopOp(GoopOpWire op, bool replay, out bool repairable");
            Check(span != null, "apply-cell-gate-method-span-found");
            if (span == null) return;
            Check(ApplyCellKindContract(span), "apply-destructive-cell-kinds-retain-creation-order-gates");
            string gated = span.Replace("op.kind == GoopWire.OpRemoveCell || op.kind == GoopWire.OpForceClearCell", "true");
            Check(gated != span && !ApplyCellKindContract(gated),
                "apply-cell-gate-check-rejects-gating-all-events");
            string noForceCount = span.Replace("goopCellAppliedForceClear++;", "");
            Check(noForceCount != span && !ApplyCellKindContract(noForceCount),
                "apply-cell-gate-check-rejects-missing-force-clear-counter");
            string noAddCount = span.Replace("goopCellAppliedAdd++;", "");
            Check(noAddCount != span && !ApplyCellKindContract(noAddCount),
                "apply-cell-gate-check-rejects-missing-add-counter");
        }

        private static bool ApplyCellKindContract(string span)
        {
            if (span == null) return false;
            int bypass = span.IndexOf("op.kind == GoopWire.OpRemoveCell || op.kind == GoopWire.OpForceClearCell", StringComparison.Ordinal);
            int hole = span.IndexOf("goopUnresolvedOpIds[i] >= op.opId", StringComparison.Ordinal);
            if (bypass < 0 || hole < 0 || bypass > hole) return false;
            int force = span.IndexOf("if (op.kind == GoopWire.OpForceClearCell)", StringComparison.Ordinal);
            int forceApplied = span.IndexOf("goopCellAppliedForceClear++", StringComparison.Ordinal);
            int forceMark = force < 0 ? -1
                : span.IndexOf("MarkGoopOpApplied(op.opId);", force, StringComparison.Ordinal);
            if (force < 0 || forceApplied < force || forceMark < forceApplied) return false;
            int add = span.IndexOf("if (op.kind == GoopWire.OpAddCell)", StringComparison.Ordinal);
            int addApplied = span.IndexOf("goopCellAppliedAdd++", StringComparison.Ordinal);
            return add > 0 && addApplied > add;
        }

        private static string MethodSpan(string source, string signature)
        {
            int at = source.IndexOf(signature, StringComparison.Ordinal);
            if (at < 0) return null;
            int open = source.IndexOf('{', at);
            if (open < 0) return null;
            int depth = 0;
            for (int i = open; i < source.Length; i++)
            {
                if (source[i] == '{') depth++;
                else if (source[i] == '}')
                {
                    depth--;
                    if (depth == 0) return source.Substring(at, i - at + 1);
                }
            }
            return null;
        }

        private static bool SelfTestRetryContract(string span)
        {
            if (span == null) return false;
            int assign = span.IndexOf("goopCellSelfTestDone = true", StringComparison.Ordinal);
            int success = span.IndexOf("if (injected)", StringComparison.Ordinal);
            if (assign < 0 || success < 0 || assign < success) return false;
            int occurrences = 0, from = 0;
            while ((from = span.IndexOf("goopCellSelfTestDone = true", from, StringComparison.Ordinal)) >= 0)
            {
                occurrences++;
                from++;
            }
            if (occurrences != 1) return false;
            return span.IndexOf("goopCellSelfTestAttempts", StringComparison.Ordinal) >= 0
                && span.IndexOf("goopCellSelfTestFloorAttempts", StringComparison.Ordinal) >= 0
                && span.IndexOf("goopCellSelfTestFloorAttempts = 0;", StringComparison.Ordinal) >= 0
                && span.IndexOf(">= GoopCellSelfTestAttemptCap", StringComparison.Ordinal) >= 0
                && span.IndexOf(":injRetryCap", StringComparison.Ordinal) >= 0
                && span.IndexOf(":injRetry100", StringComparison.Ordinal) >= 0
                && span.IndexOf(":injRetry", StringComparison.Ordinal) >= 0
                && span.IndexOf("GoopCellSelfTestRetryTicks", StringComparison.Ordinal) >= 0;
        }

        private static void WireCases()
        {
            uint eternal = GoopWire.EternalRemainingTicks;
            Check(GoopWire.OpKindMax == GoopWire.OpForceClearCell && GoopWire.OpAddCell == 11
                && GoopWire.OpRemoveCell == 12 && GoopWire.OpIgniteCell == 13 && GoopWire.OpForceClearCell == 14,
                "wire-kind-space-is-11..14");
            Check(GoopWire.OpRecordSize == 44 && GoopWire.OpsHeaderSize == 16, "wire-record-layout-unchanged");
            Check(Validate(WireOp(GoopWire.OpAddCell, 3f, 4f, 0.5f, eternal, 0)), "wire-add-cell-accepted");
            Check(Validate(WireOp(GoopWire.OpRemoveCell, 3f, 4f, 0f, eternal, 0)), "wire-remove-cell-accepted");
            Check(Validate(WireOp(GoopWire.OpIgniteCell, 3f, 4f, 0f, eternal, 0)), "wire-ignite-cell-accepted");
            Check(Validate(WireOp(GoopWire.OpForceClearCell, 3f, 4f, 0f, eternal, 0)), "wire-force-clear-accepted");
            Check(ValidateError(139, 8, WireOp(GoopWire.OpAddCell, 3.5f, 4f, 0.5f, eternal, 0))
                == GoopWireError.AreaOutOfRange, "wire-rejects-non-integer-cell-x");
            Check(ValidateError(139, 8, WireOp(GoopWire.OpAddCell, 3f, 4f, 0.5f, eternal, 0))
                == GoopWireError.None, "wire-fraction-in-range");
            Check(ValidateError(139, 8, WireOp(GoopWire.OpAddCell, 3f, 4f, 0f, eternal, 0))
                == GoopWireError.None, "wire-accepts-zero-add-fraction");
            Check(ValidateError(139, 8, WireOp(GoopWire.OpAddCell, 3f, 4f, -0.5f, eternal, 0))
                == GoopWireError.RadiusOutOfRange, "wire-rejects-negative-add-fraction");
            Check(ValidateError(139, 8, WireOp(GoopWire.OpAddCell, 3f, 4f, 1.5f, eternal, 0))
                == GoopWireError.RadiusOutOfRange, "wire-rejects-add-fraction-above-one");
            Check(ValidateError(139, 8, WireOp(GoopWire.OpRemoveCell, 3f, 4f, 0.5f, eternal, 0))
                == GoopWireError.RadiusOutOfRange, "wire-rejects-fraction-on-remove-cell");
            // #20261210-r2 #01: AddCell/RemoveCell/IgniteCell use 0.25-unit sub-cell keys (+/-16384),
            // whereas ForceClearCell uses 1.0-unit whole-tile cellPos (+/-4096).
            Check(ValidateError(139, 8, WireOp(GoopWire.OpIgniteCell, 5000f, 4f, 0f, eternal, 0))
                == GoopWireError.None, "wire-accepts-subcell-coordinate-within-16384");
            Check(ValidateError(139, 8, WireOp(GoopWire.OpAddCell, 16384f, -16384f, 0.5f, eternal, 0))
                == GoopWireError.None, "wire-accepts-subcell-at-16384-boundary");
            Check(ValidateError(139, 8, WireOp(GoopWire.OpIgniteCell, 16385f, 4f, 0f, eternal, 0))
                == GoopWireError.AreaOutOfRange, "wire-rejects-subcell-coordinate-out-of-range");
            Check(ValidateError(139, 8, WireOp(GoopWire.OpForceClearCell, 4096f, -4096f, 0f, eternal, 0))
                == GoopWireError.None, "wire-accepts-force-clear-at-4096-boundary");
            Check(ValidateError(139, 8, WireOp(GoopWire.OpForceClearCell, 4097f, 4f, 0f, eternal, 0))
                == GoopWireError.AreaOutOfRange, "wire-rejects-force-clear-above-4096");
            Check(ValidateError(139, 8, WireOp(GoopWire.OpRemoveCell, 3f, 4f, 0f, 0u, 0))
                == GoopWireError.ZeroRemainingTicks, "wire-new-kinds-still-need-eternal-remainder");
            // A 138 peer is rejected at the handshake (Identity/WireProtocol), not here; what this
            // suite can assert on the wire itself is the datagram path a 138 sender would reach: a
            // record stamped 138 arriving at a 139 receiver (expectedRevision 139) is refused.
            GoopWireError oldPeer;
            GoopWire.ValidateOps(GoopWire.BuildOps(new List<GoopOpWire> {
                WireOp(GoopWire.OpIgniteCell, 3f, 4f, 0f, eternal, 0) }, 1, 1, false, 138), 139, 8,
                out oldPeer);
            Check(oldPeer == GoopWireError.BadRevision, "wire-rev-138-datagram-rejected-by-139-receiver");
            GoopWireError badKind;
            GoopWire.ValidateOps(GoopWire.BuildOps(new List<GoopOpWire> {
                WireOp(GoopWire.OpKindMax + 1, 3f, 4f, 0f, eternal, 0) }, 1, 1, false, 139), 139, 8,
                out badKind);
            Check(badKind == GoopWireError.BadOpKind, "wire-kind-above-max-rejected-as-bad-op-kind");
            Check(ValidateError(139, 8, WireOp(GoopWire.OpIgniteCell, 3f, 4f, 0f, eternal, 9))
                == GoopWireError.UnknownDefinition, "wire-definition-gate-retained");
            Check(ValidateError(139, 0, WireOp(GoopWire.OpIgniteCell, 3f, 4f, 0f, eternal, 0))
                == GoopWireError.UnknownDefinition, "wire-definition-gate-refuses-empty-table");
            Check(ValidateError(139, 9, WireOp(GoopWire.OpIgniteCell, 3f, 4f, 0f, eternal, 8))
                == GoopWireError.None, "wire-definition-gate-accepts-last-index");
        }

        private static void CaptureCases()
        {
            EtgMultiplayerPlugin plugin = Host();
            DeadlyDeadlyGoopManager m = DeadlyDeadlyGoopManager.Current;
            m.AddGoopedPosition(new IntVector2(2, 2), 1f, false, -1, -1);
            plugin.goopBatch.Clear();
            plugin.goopJournal.Clear();
            m.IgniteCell(new IntVector2(2, 2));
            Check(CountKind(GoopWire.OpIgniteCell) == 1 && plugin.goopCellPublishedIgnite == 1,
                "capture-ignite-publishes-one-cell-op");
            Check(plugin.goopNativeCellIgnites == 1, "capture-ignite-native-counted");
            Check(m.cells[new IntVector2(2, 2)].IsOnFire, "capture-ignite-native-effect-happened");
            m.IgniteCell(new IntVector2(2, 2));
            Check(CountKind(GoopWire.OpIgniteCell) == 1 && plugin.goopCellDedupe == 1,
                "capture-ignite-already-burning-is-deduped");
            m.IgniteCell(new IntVector2(9, 9));
            Check(CountKind(GoopWire.OpIgniteCell) == 1, "capture-ignite-absent-cell-is-not-published");
            m.IgniteGoopCircle(new Vector2(2f, 2f), 1f);
            Check(CountKind(GoopWire.OpIgniteCircle) == 0, "capture-already-burning-area-is-not-republished");
            m.cells[new IntVector2(2, 2)].IsOnFire = false;
            m.IgniteGoopCircle(new Vector2(2f, 2f), 1f);
            Check(CountKind(GoopWire.OpIgniteCircle) == 1 && CountKind(GoopWire.OpIgniteCell) == 1
                && plugin.goopCellNestedTransform == 2, "capture-transform-inner-ignite-excluded");
            m.AddGoopCircle(new Vector2(3f, 3f), 1f);
            Check(CountKind(GoopWire.OpCircle) == 1 && CountKind(GoopWire.OpAddCell) == 0
                && plugin.goopCellNestedAddPos >= 1, "capture-primitive-inner-add-excluded");
            bool eternalCellRecord = false;
            for (int i = plugin.goopJournal.Count - 1; i >= 0; i--)
            {
                byte recorded = plugin.goopJournal[i].op;
                if (recorded != GoopWire.OpAddCell && recorded != GoopWire.OpRemoveCell
                    && recorded != GoopWire.OpIgniteCell && recorded != GoopWire.OpForceClearCell) continue;
                eternalCellRecord = plugin.goopJournal[i].lifespanSeconds == float.MaxValue;
                break;
            }
            Check(eternalCellRecord, "capture-cell-op-journaled-with-eternal-lifespan");
            long removeOps = CountKind(GoopWire.OpRemoveCell);
            m.RemoveGoopedPosition(new IntVector2(2, 2));
            Check(CountKind(GoopWire.OpRemoveCell) == removeOps + 1 && plugin.goopCellPublishedRemove == 1,
                "capture-remove-existing-publishes-one-cell-op");
            Check(plugin.goopNativeCellRemoves == 1, "capture-remove-native-counted");
            m.RemoveGoopedPosition(new IntVector2(2, 2));
            Check(CountKind(GoopWire.OpRemoveCell) == removeOps + 1 && plugin.goopCellRmAbsent == 1,
                "capture-remove-absent-is-attributed-not-published");
            m.AddGoopedPosition(new IntVector2(5, 5), 1f, false, -1, -1);
            m.AddGoopedPosition(new IntVector2(5, 5), 1f, false, -1, -1);
            DeadlyDeadlyGoopManager replacement = new DeadlyDeadlyGoopManager();
            replacement.AddGoopedPosition(new IntVector2(5, 5), 1f, false, -1, -1);
            m.AddGoopedPosition(new IntVector2(5, 5), 1f, false, -1, -1);
            Check(plugin.goopCellRmReadd >= 1 && CountKind(GoopWire.OpRemoveCell) == removeOps + 1,
                "capture-readd-inner-removal-attributed");
            int cellsBefore = 0;
            foreach (KeyValuePair<IntVector2, GoopCell> pair in m.cells) cellsBefore++;
            m.RemoveGoopCircle(new Vector2(5f, 5f), 1f);
            Check(plugin.goopCellRmOp4 == 1 && CountKind(GoopWire.OpRemoveCircle) == 1
                && CountKind(GoopWire.OpRemoveCell) == removeOps + 1,
                "capture-remove-circle-inner-removal-attributed");
            m.cells.Clear();
            m.AddGoopedPosition(new IntVector2(7, 7), 1f, false, -1, -1);
            m.AddGoopedPosition(new IntVector2(8, 7), 1f, false, -1, -1);
            plugin.goopBatch.Clear();
            DeadlyDeadlyGoopManager.ForceClearGoopsInCell(new IntVector2(7, 7));
            Check(CountKind(GoopWire.OpForceClearCell) == 1 && plugin.goopCellPublishedForceClear == 1,
                "capture-force-clear-publishes-one-op-per-call");
            Check(plugin.goopCellRmForceClear == 1 && CountKind(GoopWire.OpRemoveCell) == 0,
                "capture-force-clear-inner-removal-excluded");
            Check(plugin.goopNativeCellForceClears == 1, "capture-force-clear-native-counted");
            plugin.goopBatch.Clear();
            m.AddGoopPoints(new List<Vector2> { new Vector2(9f, 9f) }, 1f, Vector2.zero, 0f);
            Check(CountKind(GoopWire.OpAddCell) == 1 && plugin.goopCellPublishedAdd == 1,
                "capture-add-points-publishes-per-cell-op");
            Check(plugin.goopBatch.Count == 1 && plugin.goopBatch[0].bx == 0.5f, "capture-add-cell-carries-fraction");
            Check(plugin.goopNativeCellAdds == 1 && plugin.goopNativeCellAddPointsCalls == 1,
                "capture-add-cell-native-counts");
            m.AddGoopPoints(new List<Vector2> { new Vector2(9f, 9f) }, 1f, Vector2.zero, 0f);
            Check(CountKind(GoopWire.OpAddCell) == 2 && plugin.goopCellPublishedAdd == 2,
                "capture-add-cell-same-frame-keeps-native-refresh");
            GoopAddPointsPrefix(m);
            m.AddGoopedPosition(new IntVector2(10, 9), 0.5f, true, -1, -1);
            GoopAddPointsPostfix();
            Check(plugin.goopCellAddArgs == 1 && CountKind(GoopWire.OpAddCell) == 2,
                "capture-add-cell-refuses-unexpected-arguments");
            plugin.goopBatch.Clear();
            GoopAddPointsPrefix(m);
            m.AddGoopedPosition(new IntVector2(11, 9), 0f, false, -1, -1);
            GoopAddPointsPostfix();
            Check(plugin.goopCellAddArgs == 1 && CountKind(GoopWire.OpAddCell) == 1
                && plugin.goopBatch[0].bx == 0f,
                "capture-add-cell-accepts-zero-fraction");
            plugin.hosting = false;
            long rejects = plugin.goopLocalAuthorRejects;
            long igniteOpsBefore = CountKind(GoopWire.OpIgniteCell);
            m.IgniteCell(new IntVector2(9, 9));
            Check(plugin.goopLocalAuthorRejects == rejects + 1
                && CountKind(GoopWire.OpIgniteCell) == igniteOpsBefore,
                "capture-non-host-maps-to-existing-glc-bucket rejects=" + plugin.goopLocalAuthorRejects
                + " expected=" + (rejects + 1) + " igniteOps=" + CountKind(GoopWire.OpIgniteCell));
#if GOOP_OBSERVED_ADD
            GoopAddObservation observation;
            GoopAddPositionPrefix(m, out observation);
            Check(plugin.goopAddPositionDepth == 1, "client add-position enters its depth scope");
            GoopAddPositionPostfix(m, new IntVector2(9, 9), 1f, false, -1, -1, observation);
            Check(plugin.goopAddPositionDepth == 0, "client add-position exits its depth scope");
            GoopAddPositionPostfix(m, new IntVector2(9, 9), 1f, false, -1, -1, observation);
            Check(plugin.goopAddPositionDepth == 0, "client add-position exit at zero cannot underflow");
#endif
            plugin.hosting = true;
        }

        private static void SameFrameCellCases()
        {
            foreach (string scenario in new[] { "fraction", "manager", "remove-add" })
            {
                EtgMultiplayerPlugin host = Host();
                DeadlyDeadlyGoopManager first = DeadlyDeadlyGoopManager.Current;
                DeadlyDeadlyGoopManager second = new DeadlyDeadlyGoopManager();
                IntVector2 cell = new IntVector2(12, 13);
                GoopAddPointsPrefix(first);
                first.AddGoopedPosition(cell, 0.9f, false, -1, -1);
                GoopAddPointsPostfix();
                if (scenario == "remove-add") first.RemoveGoopedPosition(cell);
                DeadlyDeadlyGoopManager target = scenario == "manager" ? second : first;
                GoopAddPointsPrefix(target);
                target.AddGoopedPosition(cell, 0.1f, false, -1, -1);
                GoopAddPointsPostfix();
                int expected = scenario == "remove-add" ? 3 : 2;
                Check(host.goopBatch.Count == expected && CountKind(GoopWire.OpAddCell) == 2,
                    "same-frame-keeps-all-effective-ops-" + scenario);
                bool order = host.goopBatch.Count == expected;
                for (int index = 0; index < host.goopBatch.Count; index++)
                    order &= host.goopBatch[index].opId == (ulong)index + 1
                        && host.goopBatch[index].op == (scenario == "remove-add" && index == 1
                            ? GoopWire.OpRemoveCell : GoopWire.OpAddCell);
                Check(order, "same-frame-operation-order-" + scenario);
                if (host.goopBatch.Count == expected)
                    Check(host.goopBatch[0].bx == 0.9f && host.goopBatch[expected - 1].bx == 0.1f
                        && ((host.goopBatch[0].definitionIndex != host.goopBatch[expected - 1].definitionIndex)
                            == (scenario == "manager")), "same-frame-fraction-and-definition-" + scenario);
                float expectedLife = target.cells[cell].remainingLifespan;
                bool expectedFirst = first.cells.ContainsKey(cell), expectedSecond = second.cells.ContainsKey(cell);
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { hosting = false };
                client.goopDefinitions.AddRange(host.goopDefinitions);
                Instance = client;
                DeadlyDeadlyGoopManager.Managers.Clear();
                DeadlyDeadlyGoopManager clientFirst = new DeadlyDeadlyGoopManager { goopDefinition = first.goopDefinition };
                DeadlyDeadlyGoopManager clientSecond = new DeadlyDeadlyGoopManager { goopDefinition = second.goopDefinition };
                foreach (GoopOp record in host.goopBatch)
                {
                    DeadlyDeadlyGoopManager.Current = host.goopDefinitions[record.definitionIndex] == first.goopDefinition
                        ? clientFirst : clientSecond;
                    GoopOpWire wire = WireOp(record.op, record.ax, record.ay, record.bx,
                        GoopWire.EternalRemainingTicks, record.definitionIndex);
                    wire.opId = record.opId;
                    bool repairable;
                    Check(client.ApplyGoopOp(wire, false, out repairable), "same-frame-replay-op-" + scenario + "-" + record.opId);
                }
                DeadlyDeadlyGoopManager clientTarget = scenario == "manager" ? clientSecond : clientFirst;
                Check(clientFirst.cells.ContainsKey(cell) == expectedFirst && clientSecond.cells.ContainsKey(cell) == expectedSecond
                    && clientTarget.cells.ContainsKey(cell) && clientTarget.cells[cell].remainingLifespan == expectedLife,
                    "same-frame-native-final-state-converges-" + scenario);
            }
        }

        private static void ApplyCases()
        {
            EtgMultiplayerPlugin plugin = Host();
            DeadlyDeadlyGoopManager m = DeadlyDeadlyGoopManager.Current;
            m.AddGoopedPosition(new IntVector2(4, 4), 1f, false, -1, -1);
            m.cells[new IntVector2(4, 4)].IsOnFire = false;
            bool repairable;
            GoopOpWire ignite = WireOp(GoopWire.OpIgniteCell, 4f, 4f, 0f, GoopWire.EternalRemainingTicks, 0);
            Check(plugin.ApplyGoopOp(ignite, false, out repairable) && repairable == false,
                "apply-ignite-cell-succeeds");
            Check(m.cells[new IntVector2(4, 4)].IsOnFire && plugin.goopCellAppliedIgnite == 1,
                "apply-ignite-cell-native-effect");
            Check(!plugin.ApplyGoopOp(ignite, false, out repairable) && plugin.goopReplayDuplicates == 1,
                "apply-ignite-cell-duplicate-id-refused");
            GoopOpWire remove = WireOp(GoopWire.OpRemoveCell, 4f, 4f, 0f, GoopWire.EternalRemainingTicks, 0);
            remove.opId = 2;
            Check(plugin.ApplyGoopOp(remove, false, out repairable) && !m.cells.ContainsKey(new IntVector2(4, 4)),
                "apply-remove-cell-succeeds");
            Check(plugin.goopCellAppliedRemove == 1 && plugin.goopCellInjectedRemoveVerified == 1,
                "apply-remove-cell-verified-on-receiver");
            GoopOpWire add = WireOp(GoopWire.OpAddCell, 6f, 6f, 0.5f, GoopWire.EternalRemainingTicks, 0);
            add.opId = 3;
            Check(plugin.ApplyGoopOp(add, false, out repairable)
                && m.cells.ContainsKey(new IntVector2(6, 6)) && plugin.goopCellAppliedAdd == 1,
                "apply-add-cell-succeeds-with-fraction");
            GoopOpWire clear = WireOp(GoopWire.OpForceClearCell, 6f, 6f, 0f, GoopWire.EternalRemainingTicks, 0);
            clear.opId = 4;
            Check(plugin.ApplyGoopOp(clear, false, out repairable)
                && !m.cells.ContainsKey(new IntVector2(6, 6))
                && plugin.goopCellAppliedForceClear == 1
                && plugin.goopCellInjectedForceClearApplied == 1,
                "apply-force-clear-applies-before-definition-resolution");
            GoopOpWire aged = WireOp(GoopWire.OpAddCell, 7f, 7f, 0.5f, 100u, 0);
            aged.opId = 5;
            Check(plugin.ApplyGoopOp(aged, true, out repairable) && plugin.goopNativeAgeLast > 0f,
                "apply-add-cell-takes-the-replay-age-correction");
            long publishedBefore = plugin.goopCellPublishedAdd + plugin.goopCellPublishedRemove
                + plugin.goopCellPublishedIgnite + plugin.goopCellPublishedForceClear;
            GoopOpWire ignite2 = WireOp(GoopWire.OpIgniteCell, 7f, 7f, 0f, GoopWire.EternalRemainingTicks, 0);
            ignite2.opId = 6;
            plugin.ApplyGoopOp(ignite2, true, out repairable);
            Check(plugin.goopCellPublishedAdd + plugin.goopCellPublishedRemove
                + plugin.goopCellPublishedIgnite + plugin.goopCellPublishedForceClear == publishedBefore,
                "apply-does-not-republish-its-own-replay");
            EtgMultiplayerPlugin client = Host();
            DeadlyDeadlyGoopManager.Current.cells.Clear();
            client.goopDefinitions.Clear();
            GoopOpWire needsDefinition = WireOp(GoopWire.OpIgniteCell, 4f, 4f, 0f,
                GoopWire.EternalRemainingTicks, 3);
            needsDefinition.opId = 7;
            Check(!client.ApplyGoopOp(needsDefinition, false, out repairable) && client.goopCellRefused == 1,
                "apply-cell-op-without-definition-is-refused-and-counted");
        }
    }
}
