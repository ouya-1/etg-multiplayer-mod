using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using System.Collections;
using GoopCell = DeadlyDeadlyGoopManager.GoopPositionData;
using Plugin = EtgMultiplayer.EtgMultiplayerPlugin;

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
        public static Vector2 Min(Vector2 a, Vector2 b) { return new Vector2(Math.Min(a.x, b.x), Math.Min(a.y, b.y)); }
        public static Vector2 Max(Vector2 a, Vector2 b) { return new Vector2(Math.Max(a.x, b.x), Math.Max(a.y, b.y)); }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public Vector2 normalized { get { return sqrMagnitude == 0f ? zero : this / (float)Math.Sqrt(sqrMagnitude); } }
        public static float Distance(Vector2 a, Vector2 b) { return (float)Math.Sqrt((a - b).sqrMagnitude); }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator *(Vector2 a, float f) { return new Vector2(a.x * f, a.y * f); }
        public static Vector2 operator /(Vector2 value, float divisor) { return new Vector2(value.x / divisor, value.y / divisor); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
    }
    public static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Sqrt(float value) { return (float)Math.Sqrt(value); }
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    }
    public struct IntVector2
    {
        public int x, y;
        public IntVector2(int x, int y) { this.x = x; this.y = y; }
        public Vector2 ToVector2() { return new Vector2(x, y); }
        public override bool Equals(object other)
        {
            return other is IntVector2 && ((IntVector2)other).x == x && ((IntVector2)other).y == y;
        }
        public override int GetHashCode() { return x * 397 ^ y; }
    }
    public static class Time
    {
        public static float unscaledTime;
        public static float realtimeSinceStartup { get { return unscaledTime; } }
        public static int frameCount;
    }
}

public static class BraveTime
{
    public static float ScaledTimeSinceStartup { get { return UnityEngine.Time.unscaledTime; } }
}

#if GOOP_TRANSFORM_TIMERS
public static class StaticReferenceManager
{
    public static readonly List<DeadlyDeadlyGoopManager> AllGoops = DeadlyDeadlyGoopManager.Managers;
}
public static class BraveMathCollege
{
    // Radius shading cannot affect the eternal oil used in the area tests.
    public static float SmoothStepToLinearStepInterpolate(float from, float to, float t) { return t; }
}
#endif

public class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel;
    public readonly TestDungeon Dungeon = new TestDungeon();
}

public class TestDungeon
{
    public readonly List<IEnumerator> pending = new List<IEnumerator>();
    public bool deferFirstAdvance;
    public void StartCoroutine(IEnumerator iterator)
    {
        if (deferFirstAdvance || iterator.MoveNext()) pending.Add(iterator);
    }
}

public class GoopDefinition
{
    public string name = "Green";
    public bool usesLifespan = true;
    public bool usesAcidAudio;
    public float lifespan = 5f, fadePeriod = 1f;
    public float lifespanRadialReduction = 3f;
    public bool CanBeIgnited = true;
    public bool CanBeFrozen = true, CanBeElectrified = true, ignitionChangesLifetime;
    public float freezeLifespan = 10f, electrifiedTime = 2f, ignitedLifetime = 5f;
    public float GetLifespan(float radialFraction)
    {
        return usesLifespan ? lifespan - lifespanRadialReduction * radialFraction : float.MaxValue;
    }
}

public partial class DeadlyDeadlyGoopManager
{
    public class GoopPositionData : GoopObservedAddFixtureCell
    {
        public bool IsOnFire, IsFrozen, IsElectrified, eternal, selfIgnites, HasPlayedFireIntro;
        public float remainingFreezeTimer, remainingElectrifiedTime, remainingElecTimer, remainingFireTimer;
        public uint elecTriggerSemaphore;
        public bool unfrozeLastFrame;
        public float remainingTimeTilSelfIgnition, totalOnFireTime, totalFrozenTime;
        public IntVector2 goopPosition;
        public readonly GoopPositionData[] neighborGoopData = new GoopPositionData[8];
        public int frameGooped;
    }
    public static readonly List<DeadlyDeadlyGoopManager> Managers = new List<DeadlyDeadlyGoopManager>();
    public DeadlyDeadlyGoopManager() { Managers.Add(this); }
    public static DeadlyDeadlyGoopManager Current;
    public static float GOOP_GRID_SIZE = 1f;
    public int GetInstanceID() { return Managers.IndexOf(this); }
    public GoopDefinition goopDefinition = new GoopDefinition();
#if GOOP_TRANSFORM_TIMERS
    public readonly Dictionary<IntVector2, GoopCell> cells = new Dictionary<IntVector2, GoopCell>(new IntVector2EqualityComparer());
#else
    public readonly Dictionary<IntVector2, GoopCell> cells = new Dictionary<IntVector2, GoopCell>();
#endif
    public Dictionary<IntVector2, GoopCell> m_goopedCells { get { return cells; } }
    public readonly List<IntVector2> Dirty = new List<IntVector2>();
    public void SetDirty(IntVector2 key) { Dirty.Add(key); }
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
#if GOOP_TRANSFORM_TIMERS
        NativeAddGoopCircle(center, radius, sourceID, suppressSplashes, sourceFrameCount);
#else
        AddGoopedPosition(new IntVector2((int)center.x, (int)center.y), 1f, suppressSplashes, sourceID,
            sourceFrameCount);
#endif
        EtgMultiplayer.EtgMultiplayerPlugin.GoopCirclePostfix(this, center, radius, sourceID, suppressSplashes);
    }

    public void AddGoopRing(Vector2 center, float minRadius, float maxRadius, int sourceID = -1,
        bool suppressSplashes = false, int sourceFrameCount = -1)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopPrimitivePrefix();
        Entries.Add("AddGoopRing");
#if GOOP_TRANSFORM_TIMERS
        NativeAddGoopRing(center, minRadius, maxRadius, sourceID, suppressSplashes, sourceFrameCount);
#else
        AddGoopedPosition(new IntVector2((int)center.x, (int)center.y), 1f, suppressSplashes, sourceID,
            sourceFrameCount);
#endif
        EtgMultiplayer.EtgMultiplayerPlugin.GoopRingPostfix(this, center, minRadius, maxRadius, sourceID,
            suppressSplashes);
    }

    public void AddGoopLine(Vector2 p1, Vector2 p2, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopPrimitivePrefix();
        Entries.Add("AddGoopLine");
#if GOOP_TRANSFORM_TIMERS
        NativeAddGoopLine(p1, p2, radius);
#else
        AddGoopedPosition(new IntVector2((int)p1.x, (int)p1.y), 1f, false, -1, -1);
#endif
        EtgMultiplayer.EtgMultiplayerPlugin.GoopLinePostfix(this, p1, p2, radius);
    }

    public void AddGoopRect(Vector2 min, Vector2 max)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopPrimitivePrefix();
        Entries.Add("AddGoopRect");
#if GOOP_TRANSFORM_TIMERS
        NativeAddGoopRect(min, max);
#else
        AddGoopedPosition(new IntVector2((int)min.x, (int)min.y), 1f, false, -1, -1);
#endif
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
#if GOOP_TRANSFORM_TIMERS
        NativeIgniteGoopCircle(center, radius);
#else
        IntVector2 key = new IntVector2((int)center.x, (int)center.y);
        if (cells.ContainsKey(key)) IgniteCell(key);
#endif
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
#if GOOP_TRANSFORM_TIMERS
        NativeFreezeGoopCircle(center, radius);
#endif
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPostfix(this, center, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("FreezeGoopCircle"));
    }

    public void ElectrifyGoopCircle(Vector2 center, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformCirclePrefix(this, center, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("ElectrifyGoopCircle"));
        Entries.Add("ElectrifyGoopCircle");
#if GOOP_TRANSFORM_TIMERS
        NativeElectrifyGoopCircle(center, radius);
#endif
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPostfix(this, center, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("ElectrifyGoopCircle"));
    }

    public void IgniteGoopLine(Vector2 p1, Vector2 p2, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPrefix();
        Entries.Add("IgniteGoopLine");
#if GOOP_TRANSFORM_TIMERS
        NativeIgniteGoopLine(p1, p2, radius);
#endif
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformLinePostfix(this, p1, p2, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("IgniteGoopLine"));
    }

    public void FreezeGoopLine(Vector2 p1, Vector2 p2, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPrefix();
        Entries.Add("FreezeGoopLine");
#if GOOP_TRANSFORM_TIMERS
        NativeFreezeGoopLine(p1, p2, radius);
#endif
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformLinePostfix(this, p1, p2, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("FreezeGoopLine"));
    }

    public void ElectrifyGoopLine(Vector2 p1, Vector2 p2, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPrefix();
        Entries.Add("ElectrifyGoopLine");
#if GOOP_TRANSFORM_TIMERS
        NativeElectrifyGoopLine(p1, p2, radius);
#endif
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

    public void AddGoopedPosition(IntVector2 pos, float radiusFraction = 0f, bool suppressSplashes = false,
        int sourceId = -1, int sourceFrameCount = -1)
    {
#if GOOP_OBSERVED_ADD
        EtgMultiplayer.EtgMultiplayerPlugin.GoopAddObservation observation;
        if (!EtgMultiplayer.EtgMultiplayerPlugin.GoopAddPositionPrefix(this, pos, out observation)) return;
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
                // DeadlyDeadlyGoopManager.AddGoopedPosition:2004-2031. Even a
                // burning cell gets NO native reset if the old timer reached zero.
                if (existing.remainingLifespan < goopDefinition.fadePeriod) SetDirty(pos);
                if (existing.IsOnFire && goopDefinition.ignitionChangesLifetime)
                {
                    if (existing.remainingLifespan > 0f)
                        existing.remainingLifespan = goopDefinition.ignitedLifetime;
                }
                else
                {
                    existing.remainingLifespan = Math.Max(existing.remainingLifespan, goopDefinition.GetLifespan(radiusFraction));
                    existing.lifespanOverridden = true;
                    existing.HasPlayedFireOutro = false;
                    existing.hasBeenFrozen = 0;
                }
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

#if GOOP_TRANSFORM_TIMERS
    public void FreezeCell(IntVector2 key)
    {
        bool publish;
        Plugin.GoopFreezeCellPrefix(this, key, out publish);
        Plugin.GoopTransformWrite state;
        if (Plugin.GoopTransformWrite.FreezePrefix(this, key, out state)) NativeFreezeCell(key);
        Plugin.GoopTransformWrite.Postfix(key, state);
        Plugin.GoopFreezeCellPostfix(this, key, publish);
    }

    public void ElectrifyCell(IntVector2 key)
    {
        Plugin.GoopTransformWrite state;
        if (Plugin.GoopTransformWrite.ElectrifyPrefix(this, key, out state)) NativeElectrifyCell(key);
        Plugin.GoopTransformWrite.Postfix(key, state);
    }

    private IEnumerator HandleRecursiveElectrification(IntVector2 seed)
    {
        IEnumerator result = NativeHandleRecursiveElectrification(seed);
        Plugin.GoopRecursiveElectrifyPostfix(this, seed, ref result);
        return result;
    }
#endif

    public void IgniteCell(IntVector2 key)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopIgniteCellPrefix(this, key);
        try
        {
            Entries.Add("IgniteCell");
#if GOOP_TRANSFORM_TIMERS
            Plugin.GoopTransformWrite state;
            if (Plugin.GoopTransformWrite.IgnitePrefix(this, key, out state)) NativeIgniteCell(key);
            Plugin.GoopTransformWrite.Postfix(key, state);
#else
            if (!goopDefinition.CanBeIgnited) return;
            GoopCell cell = Cell(key);
            cell.IsOnFire = true;
#endif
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

namespace EtgMultiplayer
{
    // Only native storage/catalog boundaries and the apply-path bookkeeping this ticket does not
    // change are stand-ins; the capture members and ApplyGoopOp are the product's own code.
    partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 139;
#if !GOOP_TRANSFORM_TIMERS
        private static readonly IEqualityComparer<IntVector2> GoopCellComparer = EqualityComparer<IntVector2>.Default;
#endif
        private readonly Dictionary<IntVector2, GoopTransformWrite.Owners> goopTransformOwners =
            new Dictionary<IntVector2, GoopTransformWrite.Owners>(GoopCellComparer);
#if !GOOP_TRANSFORM_TIMERS
        // #255 supplies the shipping declarations with the receive-path members.
        private ulong? goopTransformBaselineCut;
        private readonly Dictionary<IntVector2, GoopTransformTiming.Burn> goopCellBurns =
            new Dictionary<IntVector2, GoopTransformTiming.Burn>(GoopCellComparer);
#endif
        private int goopFriendlyAuthorDepth;
        private bool goopApplyingFriendly;
        private void TrackFriendlyGoopCellAdd(DeadlyDeadlyGoopManager manager, IntVector2 cell) { }
        private void TrackFriendlyGoopCellRemove(DeadlyDeadlyGoopManager manager, IntVector2 cell) { }
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private bool hosting = true;
        private bool applyingNetworkGoop;
        private ulong nextGoopOpId = 1UL;
        private readonly List<GoopOp> goopBatch = new List<GoopOp>();
        private readonly List<GoopOp> goopJournal = new List<GoopOp>();
        private const int GoopJournalCapacity = 512;
        private const int GoopJournalPruneSlack = 64;
        private const int GoopCutStageIdle = 0, GoopTransferFloor = 1;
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
        // The replay scheduler owns the real slots; only peer lookup is a stand-in.
        private const int MaxPeers = 2;
        private sealed class Peer
        {
            public int assignedSlot = 1;
            public Guid incarnationId = Guid.NewGuid();
            public ulong goopBandFirst = 1;
#if GOOP_TRANSFORM_TIMERS
            public PeerHandle handle { get { return new PeerHandle { id = assignedSlot == 1 ? 101 : 102 }; } }
#endif
        }
        private readonly Peer fixturePeer = new Peer();
        private readonly Peer secondPeer = new Peer { assignedSlot = 2 };
        private Peer FindPeerBySlot(int slot)
        {
            return slot == 1 ? fixturePeer : slot == 2 ? secondPeer : null;
        }
#if GOOP_TRANSFORM_TIMERS
        private const int WorldEnvelopeSize = 36;
        private bool verboseLogs;
        private readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private bool PeerSendable(PeerHandle handle) { return peers.ContainsKey(handle); }
        private void EnsurePeerHasGoopDefinitionsBeforeBaseline(Peer peer) { }
        // Leave the paced flush and its batch consumption intact; no other
        // subsystems or transport run in this fixture.
        private int fixtureBroadcasts;
        private byte[] fixtureBroadcast;
        private void BroadcastWorldPacket(byte[] packet) { fixtureBroadcasts++; fixtureBroadcast = packet; }
        private void FlushGoopPendingLogLines() { }
        private void CheckGoopRepairResidual() { }
        private void MaybeRunGoopCellCaptureSelfTest() { }
        private void TickGoopDefinitions() { }
        private void TickGoopPostBurstConvergence() { }
        // No sockets. Capture the actual Applied bytes from the report stage.
        private const int myFloor = 1;
        private readonly PeerHandle manualPeer = new PeerHandle { id = 1 };
        private byte[] fixtureReport;
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { fixtureReport = packet; }
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle peer)
        {
            fixtureReport = packet;
            return SendResult.Sent;
        }
        private void QueueOrSendGoopBaselineRefusal(uint id, ushort floor, uint hash)
        { throw new Exception("unexpected baseline refusal"); }
        private void GoopBaselineLogInstallSamples() { }
        private void SetFriendlyGoopCell(DeadlyDeadlyGoopManager manager, IntVector2 cell, bool friendly) { }
        private readonly Dictionary<DeadlyDeadlyGoopManager, HashSet<IntVector2>> friendlyGoopCells =
            new Dictionary<DeadlyDeadlyGoopManager, HashSet<IntVector2>>();
        private int GoopBaselineRoomId(IntVector2 cell) { return 0; }
        private ulong GoopDefinitionTableFingerprint() { return 1UL; }
        private void GoopBaselineReleaseClaim() { }
        private void ClearGoopChunkInboundQueue() { }
#endif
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
#if GOOP_TRANSFORM_TIMERS
        private bool IsClient { get { return !hosting; } }
        private const int sessionEpoch = 1;
#else
        private void NoteGoopCutManagerMutation(DeadlyDeadlyGoopManager manager) { }
        private void NoteGoopUnjournaledMutation(DeadlyDeadlyGoopManager manager) { }
        private void NoteGoopDefinitionNeed() { }
        private void NoteGoopUnresolved(ulong opId, bool deferred) { }
        private void RequestGoopReplay(string reason) { }
        private void SettleGoopOp(ulong opId) { }
        private void GoopRepairSettled() { }
        private ulong GoopCut() { return goopCutApplied; }
#endif
        private int GoopNativeAgeCells(DeadlyDeadlyGoopManager manager, GoopOpWire op, float age, float life)
        {
            goopNativeAgeLast = age;
            return 1;
        }
        // Use the production typed cell map, IgniteCell replay and transform hooks.
        private sealed class Lens { public bool supported = true; }
        private static Lens goopLens = new Lens();
        private static readonly FieldInfo GoopMGoopedCellsField = typeof(DeadlyDeadlyGoopManager).GetField("cells");
#if !GOOP_TRANSFORM_TIMERS
        private bool GoopReplayCellRemove(DeadlyDeadlyGoopManager manager, IntVector2 cell)
        {
            manager.RemoveGoopedPosition(cell);
            return true;
        }
        private bool GoopReplayCellForceClear(int x, int y)
        {
            DeadlyDeadlyGoopManager.ForceClearGoopsInCell(new IntVector2(x, y));
            return true;
        }
#endif

        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++;
            if (!ok) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static EtgMultiplayerPlugin Host()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { goopTransformTimerHooksReady = true };
            Instance = plugin;
#if GOOP_TRANSFORM_TIMERS
            plugin.peers.Add(plugin.fixturePeer.handle, plugin.fixturePeer);
            plugin.peers.Add(plugin.secondPeer.handle, plugin.secondPeer);
#endif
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
#if GOOP_TRANSFORM_TIMERS
            if (args != null && args.Length > 2 && args[2] == "--transform-only")
            {
                TransformCases(sourcePath);
                Console.WriteLine("SUMMARY #255 checks=" + checks + " failures=" + failures
                    + " nativeUnityExecution=false productMembersExtracted=true nativeBodiesExtracted=true");
                return failures == 0 ? 0 : 1;
            }
#endif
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

        // Plain AddCell is independent; timed oil refreshes, ignition and removals depend on older ops.
        // Counters must sit on the path that actually replays the native call.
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
            string noIgniteGate = span.Replace("|| op.kind == GoopWire.OpIgniteCell", "");
            Check(noIgniteGate != span && !ApplyCellKindContract(noIgniteGate),
                "apply-cell-gate-check-rejects-missing-ignite-guard");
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
            int ignite = span.IndexOf("|| op.kind == GoopWire.OpIgniteCell", StringComparison.Ordinal);
            if (bypass < 0 || hole < 0 || bypass > hole || ignite < 0 || ignite > hole) return false;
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
                == GoopWireError.ZeroRemainingTicks, "wire-live-cell-op-requires-nonzero-remainder");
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
            var seed = new GoopCell { remainingLifespan = 10f };
            m.cells.Add(new IntVector2(0, 0), seed);
            seed.IsElectrified = true;
            seed.remainingElectrifiedTime = m.goopDefinition.electrifiedTime;
            m.ElectrifyGoopCircle(new Vector2(0f, 0f), 2f);
            Check(CountKind(GoopWire.OpElectrifyCircle) == 0, "full-electric-seed-no-refresh");
            seed.neighborGoopData[0] = new GoopCell { goopPosition = new IntVector2(1, 0), remainingLifespan = 10f };
            m.cells.Add(seed.neighborGoopData[0].goopPosition, seed.neighborGoopData[0]);
            m.ElectrifyGoopCircle(new Vector2(0f, 0f), 2f);
            Check(CountKind(GoopWire.OpElectrifyCircle) == 1, "full-electric-seed-propagates-to-new-neighbor");
            seed.neighborGoopData[0] = null;
            seed.remainingElectrifiedTime -= 0.005f;
            m.ElectrifyGoopCircle(new Vector2(0f, 0f), 2f);
            Check(CountKind(GoopWire.OpElectrifyCircle) == 2, "electric-seed-refresh-preserves-small-delta");
            plugin = Host();
            m = DeadlyDeadlyGoopManager.Current;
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
            Check(eternalCellRecord, "capture-ignite-without-lifetime-change-is-eternal");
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
            GoopAddPositionPrefix(m, new IntVector2(9, 9), out observation);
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

#if GOOP_TRANSFORM_TIMERS
        private static void AssertNear(float actual, float expected, string name)
        {
            if (float.IsNaN(actual) || float.IsInfinity(actual)
                || float.IsNaN(expected) || float.IsInfinity(expected))
                throw new ArgumentException("non-finite value: " + name);
            Check(Math.Abs(actual - expected) < 0.0001f, name + " actual=" + actual + " expected=" + expected);
        }

        private static GoopCell Place(DeadlyDeadlyGoopManager manager, int x, int y, float life)
        {
            var key = new IntVector2(x, y);
            var cell = new GoopCell { goopPosition = key, remainingLifespan = life };
            manager.cells.Add(key, cell);
            return cell;
        }

        private static GoopOpWire Transform(byte kind, ulong id, uint ticks, uint authoredTick = 0)
        {
            GoopOpWire op = WireOp(kind, 0f, 0f, kind == GoopWire.OpIgniteCell ? 0f : 2f, ticks, 0);
            op.opId = id;
            op.tick = authoredTick;
            if (kind == GoopWire.OpFreezeLine || kind == GoopWire.OpIgniteLine || kind == GoopWire.OpElectrifyLine)
            {
                op.bx = 2.2f;
                op.cx = 2f;
            }
            return op;
        }

        private static void TransformCases(string sourcePath)
        {
            string source = System.IO.File.ReadAllText(sourcePath);
            foreach (string prefix in new[] { "FreezePrefix", "ElectrifyPrefix", "IgnitePrefix" })
                Check(source.Contains("\"" + prefix + "\", \"Postfix\", typeof(GoopTransformWrite)"),
                    "timer-hook-registered-" + prefix);
            Check(source.Contains("GetMethod(\"GoopRecursiveElectrifyPostfix\")"), "flood-factory-hook-registered");
            Check(source.Contains("GoopApplyPlayerStep(stepData,")
                && source.Contains("AccessTools.Method(typeof(EtgMultiplayerPlugin), \"GoopApplyPlayerStep\")"),
                "both-player-step-paths-share-the-guarded-store");
            Check(GoopWire.OpRecordSize == 44, "timer-wire-size");
            foreach (byte kind in new[] { GoopWire.OpCircle, GoopWire.OpRemoveCircle,
                GoopWire.OpAddCell, GoopWire.OpRemoveCell, GoopWire.OpForceClearCell })
                Check(!IsGoopTransformKind(kind), "not-a-transform-" + kind);
            foreach (byte kind in new[] { GoopWire.OpFreezeCircle, GoopWire.OpFreezeLine,
                GoopWire.OpElectrifyCircle, GoopWire.OpElectrifyLine,
                GoopWire.OpIgniteCircle, GoopWire.OpIgniteLine, GoopWire.OpIgniteCell })
                SendTransformCase(kind);

            FreezeCases();
            OrderedRefreshCases();
            BaselineRefreshCases();
            MissingCreationDefinitionCases();
            FloodCases();
            FloodLeaseCases();
            EternalFloodLeases();
            DelayedTerminalFlood();
            EarlyFlushTerminalFlood();
            FloodSteadyStateAllocations();
            DelayedBaselineCountdowns();
            ColdBaselineInstall();
            CountdownLimits();
            TimedBaselineReserve();
            ResumedChargeCases();
            ExpiredFloodTailReplay();
            LostFinalFloodTail();
            DeferredFloodTail();
            OverlappingFloodCuts();
            IgniteCases();
            BurningRefreshCases();
            TimedCellAtRoundedFade();
            PlainCellAtRoundedFade();
            TimedCircleAtRoundedFade(0f, 3.995f, 200u);
            TimedCircleAtRoundedFade(0.011f, 4.006f, 201u);
            TimedCellWithinThrottle();
            LostLiveBurnRefresh();
            OverlappingIgnitionBurnRefresh();
            SharedCircleBurnDeadlines();
            BurnClockCases();
            DelayedSharedCircleBurnDeadlines();
            BaselineLostCircleBurnRefresh();
            BaselineProducerBurnDeadline();
            BaselineFadeSnapshotOverlap();
            foreach (uint tick in new[] { 200u, 205u })
            {
                BaselineOverlapAtFade(tick, false);
                BaselineOverlapAtFade(tick, true);
            }
            BaselineUnjournaledMutations();
            BaselineForceClearBeforePin();
            BaselineManagerReplacementBeforePin();
            BaselineDirectFreezeRefreshBeforePin();
            BaselineDisplacementBeforePin();
            BaselineResumedFloodBeforePin();
            BaselineWaitsForSuspendedFlood();
            PlainCircleDoesNotReviveFadedFire();
            BurnDeadlineEdges();
            BurnOwnershipCases();
        }

        private static void SendTransformCase(byte kind)
        {
            Plugin host = Host();
            var m = DeadlyDeadlyGoopManager.Current;
            m.goopDefinition.ignitionChangesLifetime = true;
            var key = new IntVector2(0, 0);
            Place(m, 0, 0, float.MaxValue);
            var shape = Transform(kind, 1, 0);
            if (kind == GoopWire.OpIgniteCell) m.IgniteCell(key);
            else GoopRecord(host, m, kind, shape.ax, shape.ay, shape.bx, shape.by, shape.cx, -1, false);
            Check(IsGoopTransformKind(kind) && host.goopJournal.Count == 1, "transform-journal-" + kind);
            float life = IsGoopIgniteKind(kind) ? 5f
                : kind == GoopWire.OpFreezeCircle || kind == GoopWire.OpFreezeLine ? 10f : 2f;
            AssertNear(host.goopJournal[0].lifespanSeconds, life, "host-duration-" + kind);
            Time.unscaledTime += 1f;
            byte[] live = host.BuildGoopOps(host.goopJournal, 0, 1, 1, false);
            GoopWireError error;
            List<GoopOpWire> parsed;
            uint seq;
            Check(GoopWire.TryReadOps(live, ProtocolRevision, 1, out seq, out parsed, out error)
                && parsed.Count == 1 && parsed[0].remainingTicks == (uint)((life - 1f) * 50f) + 1u
                && live.Length == GoopWire.OpsHeaderSize + 44, "live-wire-remainder-" + kind);
            Time.unscaledTime += life;
            foreach (bool replay in new[] { false, true })
            {
                byte[] packet = host.BuildGoopOps(host.goopJournal, 0, 1, 2, replay);
                Check(GoopWire.TryReadOps(packet, ProtocolRevision, 1, out seq, out parsed, out error)
                    && parsed[0].remainingTicks == (replay ? 0u : 1u), "spent-wire-" + replay + "-" + kind);
                Plugin client = Host();
                client.hosting = false;
                var target = DeadlyDeadlyGoopManager.Current;
                target.goopDefinition.usesLifespan = false;
                target.goopDefinition.ignitionChangesLifetime = true;
                var cell = Place(target, 0, 0, float.MaxValue);
                cell.eternal = true;
                bool retry;
                bool applied = client.ApplyGoopOp(parsed[0], replay, out retry);
                Check(applied == IsGoopIgniteKind(kind) && !retry && client.IsGoopOpApplied(1),
                    "spent-op-consumed-" + replay + "-" + kind);
                Check(!cell.IsFrozen && !cell.IsElectrified && client.goopCellInjectedIgniteVerified == 0,
                    "no-spent-native-restart-" + replay + "-" + kind);
                if (IsGoopIgniteKind(kind))
                {
                    Check(cell.lifespanOverridden && cell.remainingLifespan == 0f,
                        "expired-ignite-consumes-oil-" + replay + "-" + kind);
                    target.NativeLifetimeStep(key, 0.02f);
                    Check(!target.cells.ContainsKey(key), "expired-oil-removed-by-late-update-" + replay + "-" + kind);
                }
                else Check(target.Entries.Count == 0, "spent-freeze-charge-skips-entry-" + replay + "-" + kind);
                Time.unscaledTime = 10f + life + 1f;
            }
        }

        private static void FreezeCases()
        {
            Plugin client = Host();
            client.hosting = false;
            var m = DeadlyDeadlyGoopManager.Current;
            var boundary = Place(m, -2, 0, 10f);
            var old = Place(m, 0, 0, 10f);
            old.IsFrozen = true;
            old.remainingFreezeTimer = 0.5f;
            var outside = Place(m, 2, 0, 10f);
            outside.IsFrozen = true;
            outside.remainingFreezeTimer = 9f;
            var op = Transform(GoopWire.OpFreezeCircle, 1, 300);
            bool retry;
            foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                bool rejected = false;
                try { AssertNear(invalid, 1f, "nonfinite"); }
                catch (ArgumentException) { rejected = true; }
                Check(rejected, "assert-near-rejects-" + invalid);
                Check(!client.ApplyGoopOp(op, true, out retry, invalid) && retry
                    && !client.IsGoopOpApplied(1) && m.Entries.Count == 0, "bad-dwell-before-native-" + invalid);
                var bad = new GoopTransformTiming { targetRemaining = invalid };
                AssertNear(bad.Remaining(), 0f, "bad-target-" + invalid);
            }
            Check(client.ApplyGoopOp(op, true, out retry, 1f), "freeze-circle");
            AssertNear(boundary.remainingFreezeTimer, 5f, "freeze-inclusive-native-radius");
            AssertNear(old.remainingFreezeTimer, 0.5f, "replay-preserves-shorter-prewrite-ice");
            AssertNear(outside.remainingFreezeTimer, 9f, "exclusive-grid-maximum-untouched");
            Check(client.goopReplayAgedOps == 1 && client.goopReplayAgedCells == 2
                && !m.Dirty.Contains(outside.goopPosition), "age-only-native-writes");
            var beyond = Place(m, 5, 0, 10f);
            Check(client.ApplyGoopOp(Transform(GoopWire.OpFreezeLine, 2, 200), false, out retry), "freeze-line");
            AssertNear(old.remainingFreezeTimer, 4f, "live-authoritative-freeze-refresh");
            AssertNear(beyond.remainingFreezeTimer, 4f, "native-line-final-circle-past-segment");
            op = Transform(GoopWire.OpFreezeCircle, 3, 100);
            op.bx = 40f;
            var huge = Place(m, -40, 0, 10f);
            Check(client.ApplyGoopOp(op, false, out retry, -1f), "huge-freeze");
            AssertNear(huge.remainingFreezeTimer, 2f, "no-4096-transform-cap");
            Check(client.ApplyGoopOp(Transform(GoopWire.OpFreezeCircle, 4, GoopWire.EternalRemainingTicks),
                true, out retry, 99f), "eternal-transform");
            AssertNear(old.remainingFreezeTimer, 10f, "eternal-native-no-clamp");
            Check(!client.ApplyGoopOp(Transform(GoopWire.OpFreezeCircle, 5, 100), false, out retry, 2f)
                && !retry && client.IsGoopOpApplied(5), "dwell-expired-freeze-settles");
            Check(client.goopTransformTiming.manager == null && !client.applyingNetworkGoop, "apply-scope-restored");
        }

        private static void OrderedRefreshCases()
        {
            foreach (byte kind in new[] { GoopWire.OpFreezeCircle, GoopWire.OpElectrifyCircle })
            {
                Plugin client = Host();
                client.hosting = false;
                var m = DeadlyDeadlyGoopManager.Current;
                m.goopDefinition.electrifiedTime = m.goopDefinition.freezeLifespan = 5f;
                var cell = Place(m, 0, 0, 10f);
                bool ice = kind == GoopWire.OpFreezeCircle, retry;
                Check(client.ApplyGoopOp(Transform(kind, 1, 50), true, out retry), "ordered-first-" + kind);
                AssertNear(ice ? cell.remainingFreezeTimer : cell.remainingElectrifiedTime, 1f, "first-one-second-" + kind);
                Check(client.ApplyGoopOp(Transform(kind, 2, 200), true, out retry), "ordered-refresh-" + kind);
                AssertNear(ice ? cell.remainingFreezeTimer : cell.remainingElectrifiedTime, 4f, "newer-four-seconds-" + kind);

                Check(client.ApplyGoopOp(Transform(kind, 4, 75), true, out retry), "newer-before-hole-" + kind);
                Check(client.ApplyGoopOp(Transform(kind, 3, 250), true, out retry), "out-of-order-settled-" + kind);
                AssertNear(ice ? cell.remainingFreezeTimer : cell.remainingElectrifiedTime, 1.5f, "stale-no-extension-" + kind);
                Check(client.ApplyGoopOp(Transform(kind, 5, 500), true, out retry), "above-total-" + kind);
                AssertNear(ice ? cell.remainingFreezeTimer : cell.remainingElectrifiedTime, 5f, "capped-at-total-" + kind);
            }
        }

        private static GoopCell[] FloodPath(DeadlyDeadlyGoopManager m, int count)
        {
            var cells = new GoopCell[count];
            for (int i = 0; i < count; i++)
            {
                cells[i] = Place(m, i - 1, 0, 20f);
                if (i > 0) cells[i - 1].neighborGoopData[0] = cells[i];
            }
            return cells;
        }

        private static void FloodCases()
        {
            Plugin client = Host();
            client.hosting = false;
            var m = DeadlyDeadlyGoopManager.Current;
            var chain = FloodPath(m, 403); // native yields after each 201 writes
            var disconnected = Place(m, 0, -1, 20f);
            disconnected.IsElectrified = true;
            disconnected.remainingElectrifiedTime = 1.75f;
            chain[0].IsElectrified = true;
            chain[0].remainingElectrifiedTime = 0.15f;
            chain[7].IsFrozen = true;
            chain[7].IsElectrified = true;
            chain[7].remainingElectrifiedTime = 1.6f;
            var op = Transform(GoopWire.OpElectrifyCircle, 1, 40);
            op.bx = 1f;
            bool retry;
            Check(client.ApplyGoopOp(op, true, out retry, 0.2f), "electrify-circle");
            AssertNear(chain[0].remainingElectrifiedTime, 0.15f, "replay-preserves-shorter-prewrite-charge");
            AssertNear(chain[7].remainingElectrifiedTime, 1.6f, "native-frozen-rejection-untouched");
            AssertNear(chain[200].remainingElectrifiedTime, 0.6f, "off-shape-flood-at-first-yield");
            AssertNear(disconnected.remainingElectrifiedTime, 1.75f, "unrelated-inside-shape-not-aged");
            var pending = GameManager.Instance.Dungeon.pending;
            Check(pending.Count == 1 && !chain[201].IsElectrified && client.goopTransformFlood == null,
                "native-yield-exits-scope");
            var other = new DeadlyDeadlyGoopManager();
            var unrelated = Place(other, 200, 0, 20f);
            unrelated.elecTriggerSemaphore = chain[201].elecTriggerSemaphore;
            other.ElectrifyCell(unrelated.goopPosition);
            AssertNear(unrelated.remainingElectrifiedTime, 2f, "same-semaphore-other-manager");
            Time.unscaledTime += 0.25f;
            Check(pending[0].MoveNext(), "second-flood-yield");
            AssertNear(chain[201].remainingElectrifiedTime, 0.6f, "resumed-admission-age");
            AssertNear(chain[401].remainingElectrifiedTime, 0.6f, "resumed-far-neighbor");
            Time.unscaledTime += 0.5f;
            Check(!pending[0].MoveNext() && chain[402].IsElectrified && client.goopTransformFlood == null,
                "flood-resumes-even-after-long-local-suspension");
            AssertNear(chain[402].remainingElectrifiedTime, 0.6f, "last-visit-has-same-lag");
            Check(client.goopReplayAgedOps == 1, "one-aged-op-across-resumes");

            client = Host();
            client.hosting = false;
            m = DeadlyDeadlyGoopManager.Current;
            chain = FloodPath(m, 210);
            Check(client.ApplyGoopOp(op, false, out retry), "first-flood");
            var suspended = GameManager.Instance.Dungeon.pending[0];
            var second = Transform(GoopWire.OpElectrifyCircle, 2, 90);
            second.ax = 201f;
            second.bx = 1f;
            Check(client.ApplyGoopOp(second, false, out retry), "new-flood-takes-queued-neighbor");
            Check(!suspended.MoveNext(), "old-flood-finishes");
            AssertNear(chain[201].remainingElectrifiedTime, 1.8f, "old-semaphore-cannot-overwrite-new-charge");
            Check(client.ApplyGoopOp(Transform(GoopWire.OpElectrifyLine, 3, 75), false, out retry, 0.1f),
                "electrify-line");
            AssertNear(chain[0].remainingElectrifiedTime, 1.4f, "live-line-authoritative-charge-refresh");
            AssertNear(chain[120].remainingElectrifiedTime, 1.4f, "line-flood-off-segment");
            client.goopTransformGeneration++;
            var lineRuns = GameManager.Instance.Dungeon.pending;
            for (int i = 1; i < lineRuns.Count; i++) while (lineRuns[i].MoveNext()) { }
            AssertNear(chain[209].remainingElectrifiedTime, 1.8f, "old-generation-no-resumed-writes");

            client = Host();
            client.hosting = false;
            m = DeadlyDeadlyGoopManager.Current;
            chain = FloodPath(m, 202);
            chain[201].IsElectrified = true;
            chain[201].remainingElectrifiedTime = 0.1f;
            op.remainingTicks = 100;
            Check(client.ApplyGoopOp(op, false, out retry), "full-duration-live-flood");
            var unrelatedOp = Transform(GoopWire.OpFreezeCircle, 2, 200);
            unrelatedOp.ay = 20f;
            Check(client.ApplyGoopOp(unrelatedOp, false, out retry), "unrelated-op-advances-cut");
            Time.unscaledTime += 0.25f;
            Check(!GameManager.Instance.Dungeon.pending[0].MoveNext(), "full-duration-flood-finished");
            AssertNear(chain[201].remainingElectrifiedTime, 2f, "unrelated-cut-does-not-cancel-live-refresh");
        }

        // Use the verified End and the real installer, not just the final cut publication.
        private static void InstallFloodSnapshot(Plugin client, List<byte[]> snapshot, string label)
        {
            if (snapshot.Count < 3) { Check(false, label + "-missing-snapshot"); return; }
            client.HandleGoopBaselineBegin(snapshot[0]);
            for (int i = 1; i < snapshot.Count - 1; i++) client.ProcessGoopChunkNow(snapshot[i]);
            client.ProcessGoopBaselineEndNow(snapshot[snapshot.Count - 1]);
            Check(client.clientGoopBaselinePhase == GoopBaselinePhaseCommitting && client.goopFloodPool.active == 0,
                label + "-commit-cancels-before-drain");
            client.goopBaselineInstallTickStarted = Time.realtimeSinceStartup;
            Check(client.GoopBaselineCommitStep(), label + "-commit");
            client.GoopBaselineCompleteCommit();
            client.GoopBaselineManifestSweepStep();
            client.GoopBaselineDrainStep();
            client.GoopBaselineSweepStep();
            client.GoopBaselineCoverStep();
            client.GoopBaselineReportStep();
            Check(client.clientGoopBaselinePhase == GoopBaselinePhaseIdle && client.fixtureReport != null,
                label + "-installed-and-reported");
        }

        private static void EternalFloodLeases()
        {
            Plugin host = Host();
            Place(DeadlyDeadlyGoopManager.Current, 200, 0, 12f);
            host.nextGoopOpId = 2; // the snapshot covers the client's first operation
            host.NoteGoopHostRequest(host.fixturePeer, 1, 0, GoopWire.RequestWantBaseline, true, true, false, false);
            host.DriveGoopBaselineCutToCompletion();
            foreach (byte kind in new[] { GoopWire.OpElectrifyCircle, GoopWire.OpElectrifyLine })
            foreach (bool commit in new[] { false, true })
            {
                Plugin client = Host();
                client.hosting = false;
                var manager = DeadlyDeadlyGoopManager.Current;
                var path = FloodPath(manager, 202);
                var op = Transform(kind, 1, GoopWire.EternalRemainingTicks);
                string label = "eternal-flood-" + kind + (commit ? "-commit" : "-reset");
                bool retry;
                client.goopTransformTimerHooksReady = false;
                Check(!client.ApplyGoopOp(op, commit, out retry) && retry && manager.Entries.Count == 0,
                    label + "-missing-hook-defers");
                client.goopTransformTimerHooksReady = true;
                Check(client.ApplyGoopOp(op, commit, out retry, 3f) && !retry, label + "-accepted");
                var pending = GameManager.Instance.Dungeon.pending;
                Check(pending.Count > 0 && client.goopFloodPool.active == pending.Count
                    && path[200].remainingElectrifiedTime == 2f && !path[201].IsElectrified
                    && client.goopReplayAgedCells == 0, label + "-leased-without-clamp");
                manager.cells.Clear();
                if (commit) InstallFloodSnapshot(client, host.goopBaselineLastDatagrams, label);
                else
                {
                    client.ResetGoopFloods();
                    Place(manager, 200, 0, 12f);
                }
                var restored = manager.cells[path[201].goopPosition];
                // Do not let a changed semaphore mask an uncancelled scheduler handle.
                restored.elecTriggerSemaphore = path[201].elecTriggerSemaphore;
                foreach (IEnumerator old in pending)
                    Check(!old.MoveNext() && old.Current == null, label + "-stale-handle");
                Check(client.goopFloodPool.active == 0 && client.goopTransformFlood == null
                    && !restored.IsElectrified && restored.remainingElectrifiedTime == 0f
                    && restored.remainingLifespan == 12f, label + "-restored-cell-untouched");
            }

            // An install may block the very first advance. A reentrant reset
            // inside an advance must also gate the un-timed cell prefix itself.
            foreach (string gate in new[] { "native", "committing", "installing", "reentrant" })
            {
                Plugin client = Host();
                client.hosting = false;
                var manager = DeadlyDeadlyGoopManager.Current;
                var cell = Place(manager, 0, 0, 12f);
                var probe = new FloodProbe { writeManager = manager, resetBeforeWrite = gate == "reentrant" };
                IEnumerator lease = probe;
                GoopRecursiveElectrifyPostfix(manager, cell.goopPosition, ref lease);
                client.goopNativeInstalling = gate == "native";
                if (gate == "committing") client.clientGoopBaselinePhase = GoopBaselinePhaseCommitting;
                if (gate == "installing") client.clientGoopBaselinePhase = GoopBaselinePhaseInstalling;
                Check(!lease.MoveNext() && probe.advances == (gate == "reentrant" ? 1 : 0)
                    && !cell.IsElectrified && probe.disposals == 1 && client.goopFloodPool.active == 0
                    && client.goopTransformFlood == null, "eternal-flood-write-gate-" + gate);
            }
        }

        private sealed class FloodProbe : IEnumerator, IDisposable
        {
            public int advances, disposals;
            public bool failAdvance, failCurrent, failDispose, resetBeforeWrite;
            public int yields = 1;
            public DeadlyDeadlyGoopManager writeManager;
            public object Current
            {
                get
                {
                    if (failCurrent) throw new InvalidOperationException("probe Current");
                    return this;
                }
            }
            public bool MoveNext()
            {
                if (failAdvance) throw new InvalidOperationException("probe MoveNext");
                if (writeManager != null)
                {
                    writeManager.Dirty.Clear();
                    if (resetBeforeWrite) Instance.ResetGoopFloods();
                    writeManager.ElectrifyCell(default(IntVector2));
                }
                return ++advances <= yields;
            }
            public void Reset() { advances = 0; }
            public void Dispose()
            {
                disposals++;
                if (failDispose) throw new InvalidOperationException("probe Dispose");
            }
        }

        private static void FloodLeaseCases()
        {
            foreach (bool afterYield in new[] { false, true })
            {
                Plugin host = Host();
                var manager = DeadlyDeadlyGoopManager.Current;
                var seed = Place(manager, 0, 0, 10f).goopPosition;
                var probe = new FloodProbe();
                IEnumerator stale = probe;
                GoopRecursiveElectrifyPostfix(manager, seed, ref stale);
                Check(host.goopSuspendedHostFloods.Count == 1, "host-factory-fences-before-first-step-" + afterYield);
                if (afterYield) Check(stale.MoveNext(), "host-reset-probe-yield");
                host.ResetGoopFloods(); // same reset invoked by ClearGoopState
                Check(probe.disposals == 1 && !stale.MoveNext() && probe.advances == (afterYield ? 1 : 0)
                    && host.goopFloodPool.active == 0 && host.goopSuspendedHostFloods.Count == 0,
                    "host-reset-disposes-without-resuming-" + afterYield);
                // Force reuse of every pool slot while the old scheduler handle
                // survives. Late callbacks must not alias any of these leases.
                var busy = new IEnumerator[GoopTransformFlood.Pool.Capacity];
                var owner = new GoopOp();
                for (int n = 0; n < busy.Length; n++)
                    busy[n] = host.GoopObserveHostFlood(manager, new FloodProbe(), owner);
                var rejected = new FloodProbe();
                bool refused = false;
                try { host.GoopObserveHostFlood(manager, rejected, owner); }
                catch (InvalidOperationException) { refused = true; }
                ((IDisposable)stale).Dispose();
                Check(refused && rejected.disposals == 1 && !stale.MoveNext()
                    && host.goopFloodPool.active == busy.Length && owner.suspendedFloods == busy.Length,
                    "host-flood-overflow-cannot-steal-live-lease-" + afterYield);
                foreach (var iterator in busy) ((IDisposable)iterator).Dispose();
                Check(owner.suspendedFloods == 0 && host.goopFloodPool.active == 0
                    && host.goopSuspendedHostFloods.Count == 0, "host-cancel-all-leases-" + afterYield);
            }

            // Ordinary completion and explicit disposal used to return the
            // IEnumerator object itself to the ring. Retain it through reuse.
            foreach (bool dispose in new[] { false, true })
            {
                Plugin host = Host();
                var manager = DeadlyDeadlyGoopManager.Current;
                var owner = new GoopOp();
                var old = new FloodProbe();
                var a = host.GoopObserveHostFlood(manager, old, owner);
                Check(a.MoveNext(), "lease-a-active-" + dispose);
                if (dispose) ((IDisposable)a).Dispose();
                else Check(!a.MoveNext(), "lease-a-terminal");
                for (int n = 1; n < GoopTransformFlood.Pool.Capacity; n++)
                    ((IDisposable)host.GoopObserveHostFlood(manager, new FloodProbe(), owner)).Dispose();
                var fresh = new FloodProbe();
                var b = host.GoopObserveHostFlood(manager, fresh, owner);
                Check(!ReferenceEquals(a, b) && !a.MoveNext() && fresh.advances == 0
                    && b.MoveNext() && ReferenceEquals(b.Current, fresh) && a.Current == null,
                    "lease-a-cannot-observe-or-advance-b-" + dispose);
                ((IDisposable)a).Dispose();
                Check(fresh.disposals == 0 && host.goopFloodPool.active == 1 && owner.suspendedFloods == 1
                    && !b.MoveNext() && fresh.advances == 2 && fresh.disposals == 1 && old.disposals == 1
                    && host.goopFloodPool.active == 0 && owner.suspendedFloods == 0,
                    "lease-a-cannot-dispose-b-" + dispose);
            }

            // Exercise the generation guard independently of eager reset cleanup.
            foreach (bool afterYield in new[] { false, true })
            {
                Plugin host = Host();
                var probe = new FloodProbe();
                var lease = host.GoopObserveHostFlood(DeadlyDeadlyGoopManager.Current, probe, new GoopOp());
                if (afterYield) Check(lease.MoveNext(), "host-generation-probe-yield");
                host.goopTransformGeneration++;
                Check(!lease.MoveNext() && probe.advances == (afterYield ? 1 : 0) && probe.disposals == 1
                    && host.goopSuspendedHostFloods.Count == 0 && host.goopFloodPool.active == 0,
                    "host-generation-guard-before-every-advance-" + afterYield);
            }

            foreach (string fault in new[] { "advance", "current", "dispose" })
            {
                Plugin host = Host();
                var probe = new FloodProbe { failAdvance = fault == "advance", failCurrent = fault == "current",
                    failDispose = fault == "dispose" };
                var lease = host.GoopObserveHostFlood(DeadlyDeadlyGoopManager.Current, probe, new GoopOp());
                bool threw = false;
                try { if (lease.MoveNext()) ((IDisposable)lease).Dispose(); }
                catch (InvalidOperationException) { threw = true; }
                Check(threw && !lease.MoveNext() && probe.disposals == 1 && host.goopFloodPool.active == 0
                    && host.goopTransformFlood == null && host.goopSuspendedHostFloods.Count == 0,
                    "host-flood-exception-unwinds-" + fault);
            }
        }

        private static void EarlyFlushTerminalFlood()
        {
            foreach (bool delayed in new[] { false, true })
            {
                Plugin host = Host();
                var manager = DeadlyDeadlyGoopManager.Current;
                var seed = Place(manager, 0, 0, 20f);
                Time.unscaledTime = 0f;
                GameManager.Instance.Dungeon.deferFirstAdvance = true;
                manager.ElectrifyGoopCircle(Vector2.zero, 1f);
                host.TickGoop();
                Check(host.fixtureBroadcasts == 1 && host.goopBatch.Count == 0 && !seed.IsElectrified
                    && !host.GoopBaselineCutHasPendingWork(), "early-flush-sent-before-advance-" + delayed);
                host.secondPeer.incarnationId = Guid.NewGuid();
                if (delayed) Time.unscaledTime = 3f;
                Check(!GameManager.Instance.Dungeon.pending[0].MoveNext() && seed.IsElectrified
                    && host.goopJournal.Count == 1, "early-flush-first-advance-terminal-" + delayed);
                if (!delayed)
                {
                    Check(!host.GoopBaselineCutHasPendingWork() && host.goopJournal[0].deferredChargePeers == null,
                        "early-flush-same-clock-no-repair");
                    continue;
                }
                var repair = host.GoopChargeRepairFor(1);
                Check(repair != null && repair.through == 1 && repair.until == 5f
                    && host.GoopChargeRepairFor(2) == null, "early-flush-repairs-original-incarnation-only");
                host.DriveGoopBaselineCutToCompletion();
                Check(host.BaselineTransfers().Opened == 1 && repair != null
                    && repair.offered == host.goopBaselineLastId, "early-flush-offers-final-id");

                Plugin client = Host();
                client.hosting = false;
                var target = DeadlyDeadlyGoopManager.Current;
                var cell = Place(target, 0, 0, 20f);
                Time.unscaledTime = 0f;
                client.HandleGoopOps(host.fixtureBroadcast);
                client.DrainReceivedGoopOps();
                Check(client.IsGoopOpApplied(1) && cell.IsElectrified, "early-flush-peer-consumed");
                Time.unscaledTime = 2f;
                target.NativeLifetimeStep(cell.goopPosition, 2f);
                Check(!cell.IsElectrified, "early-flush-peer-expired-before-host-start");
                Time.unscaledTime = 3f;
                InstallFloodSnapshot(client, host.goopBaselineLastDatagrams, "early-flush");
                var corrected = target.cells[cell.goopPosition];
                Check(corrected.IsElectrified && corrected.remainingElectrifiedTime == 2f,
                    "early-flush-recovered-without-another-op");
            }
        }

        private static void DelayedTerminalFlood()
        {
            Plugin host = Host();
            var manager = DeadlyDeadlyGoopManager.Current;
            var seed = Place(manager, 0, 0, 20f);
            Time.unscaledTime = 0f;
            GameManager.Instance.Dungeon.deferFirstAdvance = true;
            manager.ElectrifyGoopCircle(Vector2.zero, 1f);
            var op = host.goopJournal[0];
            Time.unscaledTime = 3f;
            host.TickGoop();
            Check(!seed.IsElectrified && op.deferredChargePeers != null && op.suspendedFloods == 1,
                "delayed-first-advance-defers-repair");
            Check(!GameManager.Instance.Dungeon.pending[0].MoveNext() && seed.IsElectrified
                && op.lastFloodResume == 3f && op.MayHaveChargeTail && op.suspendedFloods == 0
                && host.GoopChargeRepairFor(1) != null && host.GoopChargeRepairFor(1).until == 5f,
                "delayed-terminal-first-advance-owns-fresh-tail");
            bool needsCut;
            Check(host.BuildGoopOps(host.goopJournal, 0, 1, 1, true, out needsCut) == null && needsCut,
                "delayed-terminal-first-advance-not-settled");
            Time.unscaledTime = 5f;
            Check(!op.MayHaveChargeTail && host.GoopChargeRepairFor(1) == null, "delayed-terminal-tail-expires");
        }

        private static void ExerciseFloodScopes(Plugin client, DeadlyDeadlyGoopManager manager,
            FloodProbe probe, GoopOp owner, GoopOpWire freeze, GoopOpWire charge, int count)
        {
            for (int i = 0; i < count; i++)
            {
                client.goopTransformTiming = client.GoopAgeTransformOp(manager.goopDefinition, manager, freeze, true, 0f);
                if (client.goopTransformTiming.Remaining() != 1f) throw new Exception("timing probe");
                client.goopTransformTiming = client.GoopAgeTransformOp(manager.goopDefinition, manager, charge, true, 0f);
                probe.Reset();
                IEnumerator iterator = probe;
                GoopRecursiveElectrifyPostfix(manager, default(IntVector2), ref iterator);
                if (!iterator.MoveNext() || iterator.MoveNext()) throw new Exception("client probe");
                client.goopTransformTiming = default(GoopTransformTiming);
                probe.Reset();
                iterator = client.GoopObserveHostFlood(manager, probe, owner);
                if (!iterator.MoveNext() || iterator.MoveNext()) throw new Exception("host probe");
            }
        }

        private static void FloodSteadyStateAllocations()
        {
            Plugin client = Host();
            client.hosting = false;
            client.applyingNetworkGoop = true;
            var manager = DeadlyDeadlyGoopManager.Current;
            var probe = new FloodProbe();
            var owner = new GoopOp();
            var freeze = Transform(GoopWire.OpFreezeCircle, 1, 50);
            var charge = Transform(GoopWire.OpElectrifyCircle, 2, 50);
            // Count only mod-owned timing, factory, scope, yield and release.
            // Native iterator/queue and journal records belong to their callers.
            MethodInfo getter = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
            Func<long> allocated;
            if (getter != null)
                allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), getter);
            else
            {
                // Older Framework test runners have only the process-local
                // AppDomain allocation counter. The harness is single-threaded.
                AppDomain.MonitoringIsEnabled = true;
                allocated = delegate { return AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize; };
            }
            const int warmup = 1024, count = 8192;
            ExerciseFloodScopes(client, manager, probe, owner, freeze, charge, warmup);
            allocated();
            long before = allocated();
            ExerciseFloodScopes(client, manager, probe, owner, freeze, charge, count);
            long bytes = allocated() - before;
            // A stale-safe IEnumerator must be a distinct identity per rent.
            // Bound that cost separately from the per-yield/native-write path.
            long rents = 2L * count;
            Check(typeof(GoopTransformTiming).IsValueType && bytes > 0 && bytes <= rents * 32
                && client.goopFloodPool.active == 0 && probe.disposals == 2 * (warmup + count)
                && client.goopTransformFlood == null && owner.suspendedFloods == 0,
                "one-small-lease-per-factory");
            var seed = Place(manager, 0, 0, 20f);
            probe.Reset();
            probe.writeManager = manager;
            probe.yields = count + warmup;
            client.goopTransformTiming = client.GoopAgeTransformOp(manager.goopDefinition, manager, charge, true, 0f);
            IEnumerator handle = probe;
            GoopRecursiveElectrifyPostfix(manager, seed.goopPosition, ref handle);
            client.goopTransformTiming = default(GoopTransformTiming);
            for (int i = 0; i < warmup; i++) if (!handle.MoveNext()) throw new Exception("write warmup");
            before = allocated();
            for (int i = 0; i < count; i++) if (!handle.MoveNext()) throw new Exception("write probe");
            long advances = allocated() - before;
            Console.WriteLine("GOOP_SCOPE_ALLOCATIONS rents=" + rents + " rentBytes=" + bytes
                + " writeAdvances=" + count + " advanceBytes=" + advances);
            Check(advances == 0 && !handle.MoveNext() && seed.IsElectrified && seed.remainingElectrifiedTime == 1f
                && client.goopFloodPool.active == 0 && client.goopTransformFlood == null,
                "steady-state-flood-advances-and-write-hooks-allocation-free");
        }

        private static void ResumedChargeCases()
        {
            Host();
            var hostManager = DeadlyDeadlyGoopManager.Current;
            var native = FloodPath(hostManager, 202);
            hostManager.ElectrifyGoopCircle(Vector2.zero, 1f);
            Time.unscaledTime += 0.25f;
            Check(!GameManager.Instance.Dungeon.pending[0].MoveNext(), "host-flood-resumes");
            float host = native[201].remainingElectrifiedTime;
            AssertNear(host, 2f, "host-resumed-cell-starts-full");

            foreach (float lag in new[] { 0f, 0.5f })
            {
                Plugin client = Host();
                client.hosting = false;
                var cells = FloodPath(DeadlyDeadlyGoopManager.Current, 202);
                var op = Transform(GoopWire.OpElectrifyCircle, 1, lag == 0f ? 100u : 75u);
                op.bx = 1f;
                bool retry;
                Check(client.ApplyGoopOp(op, lag > 0f, out retry) && !cells[201].IsElectrified,
                    "client-yield-before-resumed-cell-" + lag);
                Time.unscaledTime += 0.25f;
                Check(!GameManager.Instance.Dungeon.pending[0].MoveNext(), "client-flood-resumes-" + lag);
                AssertNear(cells[201].remainingElectrifiedTime, host - lag, "resumed-host-vs-client-" + lag);
            }
        }

        private static void ExpiredFloodTailReplay()
        {
            Plugin host = Host();
            var source = DeadlyDeadlyGoopManager.Current;
            var chain = FloodPath(source, 202);
            Time.unscaledTime = 0f;
            // A real unrelated packet aligns warm clients. The cold client
            // receives neither this removal nor the final electrification.
            Place(source, 500, 0, 20f);
            source.RemoveGoopCircle(new Vector2(500, 0), 1f);
            byte[] earlier = host.BuildGoopOps(host.goopJournal, 0, 1, 1, false);
            source.ElectrifyGoopCircle(Vector2.zero, 1f);
            byte[] live = host.BuildGoopOps(host.goopJournal, 1, 1, 2, false);
            Time.unscaledTime = 0.25f;
            foreach (var cell in chain) source.NativeLifetimeStep(cell.goopPosition, 0.25f);
            Check(!GameManager.Instance.Dungeon.pending[0].MoveNext() && host.goopJournal.Count == 2
                && chain[201].remainingElectrifiedTime == 2f, "tail-resume-one-host-id");
            Time.unscaledTime = 2.1f;
            foreach (var cell in chain) source.NativeLifetimeStep(cell.goopPosition, 1.85f);
            float left = chain[201].remainingElectrifiedTime;
            AssertNear(left, 0.15f, "tail-host-residual");
            Check(!chain[0].IsElectrified && !chain[200].IsElectrified && chain[201].IsElectrified,
                "tail-host-seed-expired");

            // Exercise the scheduler, not a synthetic replay with a longer timer.
            host.NoteGoopHostRequest(host.fixturePeer, 1, 1, GoopWire.RequestWantReplay, false, false, false, true);
            Check(host.StartGoopReplayJob(), "tail-start-replay");
            host.BuildGoopReplayDatagrams(2);
            Check(host.goopResendQueue.Count == 0 && host.goopExpiredReplayMarkers == 0
                && !host.goopHostRequests[1].hasReplay && host.GoopChargeRepairFor(1) != null
                && host.GoopChargeRepairFor(2) == null && host.GoopBaselineCutHasPendingWork(),
                "tail-fresh-cut-not-settle-or-seed-reset");
            Check(host.BuildGoopOps(host.goopJournal, 1, 1, 3, false) == null && host.GoopChargeRepairFor(2) != null,
                "tail-delayed-live-flush-also-needs-cut");
            Check(host.GoopBaselineCutSelect() && host.goopCutFresh, "tail-real-selection");
            host.TickGoopBaselineCutImpl(true);
            List<byte[]> snapshot = host.goopBaselineLastDatagrams;
            uint baselineId = host.goopBaselineLastId;
            byte[] begin = snapshot[0];
            Check(host.goopCutStage == GoopCutStageIdle && host.goopCutSnapshotTick == 105
                && host.goopCutOpCut == 2 && host.goopCutTotalCells == 202 && host.BaselineTransfers().Opened == 2
                && host.GoopChargeRepairFor(1).offered == baselineId && host.GoopChargeRepairFor(2).offered == baselineId,
                "tail-one-fresh-cut-covers-both-2.1");
            ConfirmFixtureTransfer(host, host.fixturePeer, baselineId);
            host.HandleGoopBaselineApplied(GoopWire.BuildBaselineRefused(baselineId, 1,
                host.goopBaselineSentAggregates[baselineId], ProtocolRevision), host.secondPeer.handle);
            Check(host.GoopChargeRepairFor(1) == null && host.GoopChargeRepairFor(2) != null
                && !host.GoopBaselineCutSelect(), "tail-refusal-retained-through-throttle");

            // A genuinely spent tail must still settle normally, without a recurring cut.
            Time.unscaledTime = 2.26f;
            bool needsCut;
            byte[] spent = host.BuildGoopOps(host.goopJournal, 1, 1, 4, true, out needsCut);
            uint seq;
            GoopWireError error;
            List<GoopOpWire> ops;
            Check(!needsCut && GoopWire.TryReadOps(spent, ProtocolRevision, 1, out seq, out ops, out error)
                && ops[0].remainingTicks == 0 && !host.GoopBaselineCutHasPendingWork(), "tail-final-expiry-settles");

            // A cold receiver can measure a delayed host submission but not
            // unknown one-way latency. Exercise both zero and delayed sends.
            Time.unscaledTime = 2.3f;
            byte[] late = host.GoopBeginForSend(begin);
            foreach (string mode in new[] { "lost", "queued", "slow-install", "late-begin", "cold", "cold-late-begin" })
            {
                bool queued = mode == "queued";
                Plugin client = Host();
                client.hosting = false;
                var target = DeadlyDeadlyGoopManager.Current;
                var local = FloodPath(target, 202);
                Time.unscaledTime = 0f;
                bool cold = mode == "cold" || mode == "cold-late-begin";
                if (!cold)
                {
                    client.HandleGoopOps(earlier);
                    client.DrainReceivedGoopOps();
                }
                if (queued) client.HandleGoopOps(live);
                Time.unscaledTime = 2.1f;
                if (queued)
                {
                    client.DrainReceivedGoopOps();
                    Check(!client.IsGoopOpApplied(2) && client.goopUnresolvedOpIds.Contains(2)
                        && client.goopRepairPending && !local[0].IsElectrified, "tail-queue-expiry-asks-authority");
                }
                bool delayed = mode == "cold-late-begin" || mode == "late-begin";
                if (delayed) Time.unscaledTime += 0.2f;
                Check(client.goopClock.Aligned != cold, "tail-real-clock-state-" + mode);
                client.HandleGoopBaselineBegin(mode == "cold-late-begin" ? late : begin);
                if (mode == "slow-install")
                {
                    Time.unscaledTime += 0.08f;
                    client.HandleGoopBaselineBegin(begin); // duplicate cannot renew the residual
                }
                for (int i = 1; i < snapshot.Count - 1; i++) client.ProcessGoopChunkNow(snapshot[i]);
                client.ProcessGoopBaselineEndNow(snapshot[snapshot.Count - 1]);
                Check(client.clientGoopBaselinePhase == GoopBaselinePhaseCommitting
                    && client.clientGoopBaselineSnapshotTick == 105, "tail-verified-pin-" + mode);
                int restored = 0;
                for (int index = 1; index < snapshot.Count - 1; index++)
                {
                    GoopChunkWire chunk;
                    List<GoopCellRecord> cells;
                    if (!GoopWire.ValidateChunk(snapshot[index], ProtocolRevision, baselineId, 1, out chunk, out cells, out error))
                    { Check(false, "tail-invalid-chunk"); continue; }
                    foreach (var cell in local)
                    {
                        IntVector2 p = cell.goopPosition;
                        if (chunk.chunkX != (p.x >> 4) || chunk.chunkY != (p.y >> 4)) continue;
                        GoopNativeCell native;
                        if (!client.GoopWireCellToNative(cells[p.x & 15], out native)) continue;
                        client.GoopNativeWrite(cell, native, target, p, true);
                        restored++;
                    }
                }
                client.PublishGoopBaselineCut(client.clientGoopBaselineOpCut);
                Check(restored == 202 && client.GoopCut() == 2 && !local[0].IsElectrified
                    && local[0].remainingElectrifiedTime == 0f && !local[200].IsElectrified
                    && GameManager.Instance.Dungeon.pending.Count == 0, "tail-seed-never-restarted-" + mode);
                float actual = local[201].remainingElectrifiedTime;
                if (delayed)
                {
                    Check(!local[201].IsElectrified && actual == 0f, "tail-measured-expiry-before-begin-" + mode);
                    continue;
                }
                float expected = mode == "slow-install" ? left - 0.08f : left;
                Check(local[201].IsElectrified && actual <= expected && expected - actual <= 1f / GoopWire.TicksPerSecond,
                    "tail-client-within-one-tick-of-host-" + mode);
                target.NativeLifetimeStep(local[201].goopPosition, expected);
                Check(!local[201].IsElectrified, "tail-correction-expires-on-time-" + mode);
            }
        }

        // Simulate only the transport's successful submissions. The transfer
        // credit, aggregate and receipt handler are the production ones.
        private static void ConfirmFixtureTransfer(Plugin host, Peer peer, uint id)
        {
            var tracker = host.BaselineTransfers();
            int slot = peer.assignedSlot;
            double now = System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
            for (int i = 0; i < 256 && tracker.PrepareCurrent(slot, now); i++)
                tracker.NoteAccepted(slot, now);
            Check(tracker.IsUnconfirmed(slot), "tail-transfer-waits-for-receipt-" + slot);
            host.HandleGoopBaselineApplied(GoopWire.BuildBaselineApplied(id, 1, 202,
                host.goopBaselineSentAggregates[id], ProtocolRevision), peer.handle);
        }

        private static void LostFinalFloodTail()
        {
            Plugin host = Host();
            var source = DeadlyDeadlyGoopManager.Current;
            var chain = FloodPath(source, 202);
            Time.unscaledTime = 0f;
            // Pin a genuinely older cut BEFORE the seed, then hold Finalize
            // across the flood. Never simulate this with a partial-flood cut.
            host.NoteGoopHostRequest(host.secondPeer, 1, 0, GoopWire.RequestWantBaseline, true, true, false, false);
            Check(host.GoopBaselineCutSelect(), "tail-other-peer-selects-older-cut");
            FinishRetriedCut(host);
            Check(host.goopCutStage == GoopCutStageFinalize && host.goopCutOpCut == 0,
                "tail-old-cut-precedes-flood");
            source.ElectrifyGoopCircle(Vector2.zero, 1f);
            Time.unscaledTime = 0.25f;
            foreach (var cell in chain) source.NativeLifetimeStep(cell.goopPosition, 0.25f);
            Check(!GameManager.Instance.Dungeon.pending[0].MoveNext(), "tail-busy-flood-completes");
            Time.unscaledTime = 2.10f;
            foreach (var cell in chain) source.NativeLifetimeStep(cell.goopPosition, 1.85f);
            // No receiver request for the missing ID, no following ID, no second flush.
            host.TickGoop();
            Check(host.goopBatch.Count == 0 && host.goopSequence == 1 && host.fixtureBroadcasts == 0
                && host.GoopChargeRepairFor(1) != null && host.GoopChargeRepairFor(2) != null,
                "tail-final-id-retained-during-another-cut");
            host.GoopBaselineCutFinalizeStep();
            uint oldId = host.goopBaselineLastId;
            Check(host.GoopBaselineCutHasPendingWork()
                && host.CanOpenBaselineTransfers(host.fixturePeer), "tail-free-peer-not-forgotten");
            Check(host.OpenBaselineTransfers(host.fixturePeer, oldId, 1, host.goopBaselineLastDatagrams) == 1,
                "tail-older-reserve-takes-credit");
            Time.unscaledTime = 2.21f;
            Check(!host.GoopBaselineCutSelect() && host.GoopBaselineCutHasPendingWork(),
                "tail-both-transfer-slots-busy");
            ConfirmFixtureTransfer(host, host.fixturePeer, oldId);
            Check(host.GoopChargeRepairFor(1) != null && host.GoopBaselineCutSelect()
                && host.goopCutRequesterPeer == host.fixturePeer && host.goopCutFresh,
                "tail-stale-prefix-receipt-still-needs-fresh-cut");
            host.TickGoopBaselineCutImpl(true);
            uint fresh = host.goopBaselineLastId;
            Check(fresh != oldId && host.goopCutOpCut == 1 && host.GoopChargeRepairFor(1).offered == fresh
                && host.GoopChargeRepairFor(2).offered == 0, "tail-only-free-peer-opens");
            ConfirmFixtureTransfer(host, host.fixturePeer, fresh);
            Check(host.GoopChargeRepairFor(1) == null && host.GoopChargeRepairFor(2) != null,
                "tail-covered-peer-only-retires");
            Time.unscaledTime = 2.26f;
            Check(!host.GoopBaselineCutHasPendingWork(), "tail-busy-peer-expires-without-storm");
        }

        private static void DeferredFloodTail()
        {
            Plugin host = Host();
            var source = DeadlyDeadlyGoopManager.Current;
            var chain = FloodPath(source, 202);
            Time.unscaledTime = 0f;
            source.ElectrifyGoopCircle(Vector2.zero, 1f);
            Time.unscaledTime = 2.1f;
            foreach (var cell in chain) source.NativeLifetimeStep(cell.goopPosition, 2.1f);
            host.TickGoop();
            Check(host.goopBatch.Count == 0 && host.fixtureBroadcasts == 0
                && host.goopJournal[0].deferredChargePeers != null, "tail-suspended-final-id-keeps-owner");
            host.secondPeer.incarnationId = Guid.NewGuid();
            Check(!GameManager.Instance.Dungeon.pending[0].MoveNext() && host.GoopChargeRepairFor(1) != null
                && host.GoopChargeRepairFor(2) == null && host.goopJournal[0].deferredChargePeers == null,
                "tail-resume-does-not-target-replacement");
            host.DriveGoopBaselineCutToCompletion();
            Check(host.goopCutOpCut == 1 && host.BaselineTransfers().Opened == 1
                && host.GoopChargeRepairFor(1).offered == host.goopBaselineLastId,
                "tail-suspended-final-id-covered-after-resume");
            ConfirmFixtureTransfer(host, host.fixturePeer, host.goopBaselineLastId);
            Check(!host.GoopBaselineCutHasPendingWork(), "tail-confirmation-clears-unexpired-correction");
        }

        private static void OverlappingFloodCuts()
        {
            Plugin host = Host();
            var source = DeadlyDeadlyGoopManager.Current;
            var chain = FloodPath(source, 202);
            source.ElectrifyGoopCircle(Vector2.zero, 1f);
            IEnumerator previous = GameManager.Instance.Dungeon.pending[0];
            host.NoteGoopHostRequest(host.fixturePeer, 1, 0, GoopWire.RequestWantBaseline, true, true, false, false);
            host.TickGoopBaselineCutImpl(true);
            for (int i = 1; i <= 6; i++)
            {
                Time.unscaledTime += 0.5f;
                Time.frameCount++;
                foreach (var cell in chain) source.NativeLifetimeStep(cell.goopPosition, 0.5f);
                source.ElectrifyGoopCircle(Vector2.zero, 1f);
                Check(host.goopSuspendedHostFloods.Count == 2 && !previous.MoveNext()
                    && host.goopSuspendedHostFloods.Count == 1, "tail-overlap-never-quiet-" + i);
                previous = GameManager.Instance.Dungeon.pending[i];
                host.TickGoopBaselineCutImpl(true);
                Check(host.goopCutStage == GoopCutStagePrepare && host.BaselineTransfers().ActiveCount == 0,
                    "tail-overlap-does-not-publish-mixed-state-" + i);
            }
            // The last seed has already passed x=10. Its final slice cannot
            // reach this new branch. Replaying it against the new map could.
            var branch = new IntVector2(10, 1);
            source.AddGoopPoints(new List<Vector2> { new Vector2(10f, 1f) }, 1f, Vector2.zero, 0f);
            Check(host.goopJournal.Count == 8 && host.goopJournal[7].op == GoopWire.OpAddCell,
                "tail-branch-is-an-ordered-creation");
            source.cells[branch].goopPosition = branch;
            chain[11].neighborGoopData[1] = source.cells[branch];
            // Let charge go below native's re-visit threshold: an erroneous
            // replay really could traverse the complete prefix to the branch.
            Time.unscaledTime += 0.5f;
            foreach (var cell in chain) source.NativeLifetimeStep(cell.goopPosition, 0.5f);
            Time.frameCount += 12;
            host.TickGoopBaselineCutImpl(true);
            Check(host.goopCutStage == GoopCutStagePrepare && !source.cells[branch].IsElectrified,
                "tail-added-branch-past-flood-frontier");
            Check(!previous.MoveNext() && host.goopSuspendedHostFloods.Count == 0,
                "tail-overlap-every-iterator-finishes");
            host.TickGoopBaselineCutImpl(true);
            var snapshot = host.goopBaselineLastDatagrams;
            ulong cut = host.goopCutOpCut;
            Check(host.goopCutStage == GoopCutStageIdle && cut == host.nextGoopOpId - 1 && cut == 8
                && snapshot.Count > 2 && !source.cells[branch].IsElectrified,
                "tail-pin-includes-both-seed-and-branch");
            if (snapshot.Count <= 2) return;
            byte[] oldFlood = host.BuildGoopOps(host.goopJournal, 6, 1, 1, true);
            source.FreezeGoopCircle(new Vector2(200, 0), 1f);
            byte[] tail = host.BuildGoopOps(host.goopJournal, (int)cut, 1, 2, true);
            Check(chain[201].IsFrozen && tail != null, "tail-real-post-cut-freeze");

            Plugin client = Host();
            client.hosting = false;
            var target = DeadlyDeadlyGoopManager.Current;
            client.HandleGoopOps(oldFlood); // a pre-cut packet already in the receive queue
            client.HandleGoopBaselineBegin(snapshot[0]);
            int restored = 0;
            for (int i = 1; i < snapshot.Count - 1; i++)
            {
                GoopChunkWire chunk;
                GoopWireError error;
                List<GoopCellRecord> cells;
                if (!GoopWire.ValidateChunk(snapshot[i], ProtocolRevision, host.goopBaselineLastId, 1,
                    out chunk, out cells, out error)) { Check(false, "tail-bad-chunk"); continue; }
                for (int j = 0; j < cells.Count; j++)
                {
                    if ((cells[j].stateFlags & GoopCellFlags.EmptySlot) != 0) continue;
                    GoopNativeCell record;
                    if (!client.GoopWireCellToNative(cells[j], out record)) continue;
                    var local = Place(target, (chunk.chunkX << 4) + (j & 15), (chunk.chunkY << 4) + (j >> 4), 0f);
                    client.GoopNativeWrite(local, record, target, local.goopPosition, true);
                    restored++;
                }
            }
            Check(restored == source.cells.Count && restored == 203 && target.cells.ContainsKey(branch),
                "tail-install-exact-raster");
            if (restored != 203 || !target.cells.ContainsKey(branch)) return;
            for (int i = 1; i < chain.Length; i++)
                target.cells[chain[i - 1].goopPosition].neighborGoopData[0] = target.cells[chain[i].goopPosition];
            target.cells[chain[11].goopPosition].neighborGoopData[1] = target.cells[branch];
            client.PublishGoopBaselineCut(client.clientGoopBaselineOpCut);
            client.clientGoopBaselineId = 0;
            client.clientGoopBaselinePhase = GoopBaselinePhaseIdle;
            client.HandleGoopOps(tail);
            client.DrainReceivedGoopOps();
            bool equal = target.cells.Count == source.cells.Count;
            const float tick = 1f / GoopWire.TicksPerSecond;
            foreach (var pair in source.cells)
            {
                GoopCell local;
                GoopCell expected = pair.Value;
                equal &= target.cells.TryGetValue(pair.Key, out local)
                    && local.IsElectrified == expected.IsElectrified && local.IsFrozen == expected.IsFrozen
                    && local.IsOnFire == expected.IsOnFire
                    && Math.Abs(local.remainingLifespan - expected.remainingLifespan) <= tick
                    && Math.Abs(local.remainingElectrifiedTime - expected.remainingElectrifiedTime) <= tick
                    && Math.Abs(local.remainingFreezeTimer - expected.remainingFreezeTimer) <= tick;
            }
            Check(equal && client.GoopCut() == cut + 1 && !target.cells[branch].IsElectrified
                && GameManager.Instance.Dungeon.pending.Count == 0, "tail-install-plus-replay-matches-host");
        }

        private static void TimedBaselineReserve()
        {
            Plugin host = Host();
            var manager = DeadlyDeadlyGoopManager.Current;
            var cell = Place(manager, 0, 0, float.MaxValue);
            cell.IsFrozen = true;
            cell.remainingFreezeTimer = 5f;
            host.NoteGoopHostRequest(host.fixturePeer, 1, 0, GoopWire.RequestWantBaseline, true, true, false, false);
            host.TickGoopBaselineCutImpl(true);
            uint first = host.goopBaselineLastId;
            Check(first != 0 && host.goopBaselineLastHasTimers, "reserve-countdown-detected-on-eternal-cell");
            Time.unscaledTime += 0.5f;
            host.NoteGoopHostRequest(host.secondPeer, 1, 0, GoopWire.RequestWantBaseline, true, false, false, false);
            host.TickGoopBaselineCutImpl(true);
            Check(host.goopHostRequests[2].hasBaseline && host.goopBaselineReserves == 0
                && host.BaselineTransfers().Opened == 1, "reserve-stale-countdown-waits-through-throttle");
            Time.unscaledTime += 2f;
            cell.remainingFreezeTimer = 2.5f;
            host.TickGoopBaselineCutImpl(true);
            Check(host.goopBaselineLastId != first && host.goopBaselineLastSnapshotTick == host.goopHostTick
                && host.goopBaselineReserves == 0 && host.BaselineTransfers().Opened == 2,
                "reserve-stale-countdown-resampled-for-cold-peer");
        }

        private static void CountdownLimits()
        {
            Plugin client = Host();
            client.hosting = false;
            var target = DeadlyDeadlyGoopManager.Current;
            var data = Place(target, 0, 0, 5f);
            client.HandleGoopBaselineBegin(GoopWire.BuildBaselineBegin(91, 20000, 1, 1, 1, ProtocolRevision));
            foreach (float charge in new[] { 0.01f, 0.02f, 0.1f, 0.25f, 0.5f })
            {
                GoopCellRecord wire = client.GoopNativeLightToWire(new GoopNativeLightCell {
                    remainingLifespan = float.MaxValue, isElectrified = true, remainingElectrifiedTime = charge
                }, 0);
                GoopNativeCell native;
                Check(client.GoopWireCellToNative(wire, out native), "short-charge-decodes-" + charge);
                client.GoopNativeWrite(data, native, target, data.goopPosition, true);
                Check(!client.goopClock.Aligned && data.IsElectrified && data.remainingElectrifiedTime > 0f
                    && Math.Abs(data.remainingElectrifiedTime - charge) < 1f / GoopWire.TicksPerSecond,
                    "cold-zero-delay-keeps-live-charge-" + charge);
            }
            foreach (float seconds in new[] { 65535f / GoopWire.TicksPerSecond, 2000f, 1e30f })
            {
                var wire = client.GoopNativeLightToWire(new GoopNativeLightCell {
                    remainingLifespan = seconds, remainingFreezeTimer = seconds,
                    remainingElectrifiedTime = seconds, remainingFireTimer = seconds,
                    remainingTimeTilSelfIgnition = seconds
                }, 0);
                Check(wire.remainingLife == 65534 && wire.freezeTimer == 65534 && wire.electrifiedTime == 65534
                    && wire.fireTimer == 65534 && wire.selfIgnitionTimer == 65534
                    && GoopDecodeCountdown(wire.remainingLife) < float.MaxValue
                    && new GoopCutSample { sampleTick = 1u, wire = wire }.At(2u, 1f).freezeTimer == 65533,
                    "finite-countdowns-never-encode-eternity-" + seconds);
            }
            Check(QuantizeSeconds(float.MaxValue) == ushort.MaxValue && QuantizeSeconds(0f) == 0
                && GoopBaselinePin(10u, 0u) == 10u && GoopBaselinePin(10u, GoopBaselinePinTag) == 0u
                && GoopBaselinePin(10u, uint.MaxValue - 9u) == uint.MaxValue - 9u
                && GoopBaselinePin(0x80000010u, 0xfffffff0u) == 0x7ffffff0u,
                "countdown-sentinel-legacy-zero-pin-and-tick-wrap");
        }

        private static void ColdBaselineInstall()
        {
            Plugin host = Host();
            var source = DeadlyDeadlyGoopManager.Current;
            Time.unscaledTime = 2f;
            var spent = Place(source, 0, 0, 1.5f);
            spent.IsOnFire = spent.HasPlayedFireIntro = spent.selfIgnites = true;
            spent.remainingFireTimer = spent.remainingTimeTilSelfIgnition = 5f;
            var frozen = Place(source, 1, 0, float.MaxValue);
            frozen.IsFrozen = frozen.selfIgnites = true;
            frozen.remainingFreezeTimer = 1.75f;
            frozen.remainingTimeTilSelfIgnition = 2f;
            var shortCharge = Place(source, 2, 0, 6f);
            shortCharge.IsElectrified = true;
            shortCharge.remainingElectrifiedTime = 0.5f;
            for (int x = 3; x <= 16; x++) Place(source, x, 0, 6f);
            SampleFirstManager(host, 92);
            FinishRetriedCut(host);
            Time.unscaledTime = 2.5f;
            byte[] queued = host.BuildGoopCutBegin();
            Time.unscaledTime = 3.5f; // another second waiting for send credit
            byte[] begin = host.GoopBeginForSend(queued);
            byte[] end = GoopWire.BuildBaselineEnd(92, GoopWire.AggregateChunkHash(host.goopCutHashes), ProtocolRevision);
            Check(GoopWire.ReadUInt32(queued, 10) == 125 && GoopWire.ReadUInt32(begin, 10) == 175
                && host.goopCutSnapshotTick == 100, "peer-send-stamp-does-not-mutate-shared-snapshot");

            Plugin client = Host();
            client.hosting = false;
            var target = DeadlyDeadlyGoopManager.Current;
            Time.unscaledTime = 400f; // unrelated local epoch; no ops header
            client.HandleGoopBaselineBegin(begin);
            Time.unscaledTime += 0.25f;
            client.HandleGoopBaselineBegin(begin);
            for (int n = host.goopCutDatagrams.Count - 1; n >= 0; n--)
                client.ProcessGoopChunkNow(host.goopCutDatagrams[n]);
            client.ProcessGoopBaselineEndNow(end);
            Check(client.clientGoopBaselinePhase == GoopBaselinePhaseCommitting
                && client.clientGoopBaselineSnapshotTick == 100 && client.GoopBaselineElapsed() == 1.75f,
                "cold-verified-pin-plus-assembly-no-double-count");
            client.goopBaselineInstallTickStarted = Time.realtimeSinceStartup;
            Check(client.GoopBaselineCommitStep(), "cold-commit-two-chunks");
            client.GoopBaselineCompleteCommit();
            client.GoopBaselineManifestSweepStep();
            Time.unscaledTime += 0.25f;
            client.GoopBaselineDrainStep();
            GoopCell burn = target.cells[spent.goopPosition], ice = target.cells[frozen.goopPosition];
            GoopCell charge = target.cells[shortCharge.goopPosition];
            Check(client.GoopInstallQueued == 1 && !client.goopClock.Aligned && !burn.IsOnFire
                && !burn.HasPlayedFireIntro && burn.remainingFireTimer == 0f && burn.remainingLifespan == 0f
                && !burn.selfIgnites && !ice.IsFrozen && ice.remainingFreezeTimer == 0f
                && ice.selfIgnites && ice.remainingTimeTilSelfIgnition == 0f && !charge.IsElectrified
                && charge.remainingElectrifiedTime == 0f && charge.remainingLifespan == 4f,
                "cold-batch-one-spent-statuses-and-due-ignition");
            Time.unscaledTime += 1f;
            client.HandleGoopBaselineBegin(begin);
            client.GoopBaselineDrainStep();
            var last = new IntVector2(16, 0);
            Check(client.GoopInstallQueued == 0 && target.cells[last].remainingLifespan == 3f
                && client.goopBaselineClaim[target][last] == 404.5f
                && client.goopBaselineClaim[target][shortCharge.goopPosition] == 404.5f,
                "cold-batch-two-and-claim-share-original-deadline");
            client.GoopBaselineSweepStep();
            client.GoopBaselineCoverStep();
            client.GoopBaselineReportStep();
            Check(client.clientGoopBaselinePhase == GoopBaselinePhaseIdle && client.fixtureReport != null
                && ReadGoopBaselineId(client.fixtureReport) == 92 && client.goopBaselineAppliedReports == 1,
                "cold-multiframe-install-reports-only-after-coverage");

            Plugin retry = Host();
            retry.hosting = false;
            retry.HandleGoopBaselineBegin(begin);
            foreach (byte[] packet in host.goopCutDatagrams)
            {
                byte[] copy = (byte[])packet.Clone();
                if (GoopWire.ReadUInt32(copy, 14) == 0) GoopWire.WriteUInt32(copy, 22, GoopBaselinePinTag | 99u);
                retry.ProcessGoopChunkNow(copy);
            }
            retry.ProcessGoopBaselineEndNow(end);
            Check(retry.clientGoopBaselinePhase == GoopBaselinePhaseAwaitingParts
                && retry.clientGoopBaselineParts.Count == 0 && retry.clientGoopBaselineSnapshotTick == 175
                && retry.goopBaselineShapeRejects == 1, "mixed-pin-cannot-anchor-or-install");
            Time.unscaledTime += 0.5f;
            retry.HandleGoopBaselineBegin(begin);
            foreach (byte[] packet in host.goopCutDatagrams) retry.ProcessGoopChunkNow(packet);
            retry.ProcessGoopBaselineEndNow(end);
            Check(retry.clientGoopBaselinePhase == GoopBaselinePhaseCommitting && retry.GoopBaselineElapsed() == 2f,
                "clean-retry-retains-original-begin-time");

            Plugin warm = Host();
            warm.hosting = false;
            Time.unscaledTime = 7f;
            warm.goopClock.Observe(1, 200);
            warm.HandleGoopBaselineBegin(begin);
            foreach (byte[] packet in host.goopCutDatagrams) warm.ProcessGoopChunkNow(packet);
            warm.ProcessGoopBaselineEndNow(end);
            Check(warm.GoopBaselineElapsed() == 2f, "aligned-age-includes-extra-delay-once");
            warm.goopClock.Observe(2, 225);
            Check(warm.GoopBaselineElapsed() == 2.5f, "better-alignment-extends-measured-age");
            warm.goopClock.Observe(3, 175);
            Time.unscaledTime += 0.5f;
            Check(warm.GoopBaselineElapsed() == 3f, "later-clock-cannot-renew-life");
        }

        private static void DelayedBaselineCountdowns()
        {
            DeadlyDeadlyGoopManager source;
            GoopCell oil;
            Plugin host = OilFixture(true, out source, out oil);
            Time.unscaledTime = 2f;
            oil.eternal = true;
            source.IgniteCell(oil.goopPosition);
            oil.remainingFireTimer = 2f;
            var ice = Place(source, 1, 0, float.MaxValue);
            ice.eternal = ice.IsFrozen = ice.selfIgnites = true;
            ice.remainingFreezeTimer = 2f;
            ice.remainingTimeTilSelfIgnition = 4f;
            var finite = Place(source, 2, 0, 3f);
            finite.IsElectrified = true;
            finite.remainingElectrifiedTime = 2f;
            SampleFirstManager(host, 31);
            FinishRetriedCut(host);
            byte[] begin = host.BuildGoopCutBegin();
            GoopChunkWire chunk;
            GoopWireError error;
            List<GoopCellRecord> cells;
            Check(host.goopCutHasTimers && host.goopCutSnapshotTick == 100u
                && host.goopCutDatagrams.Count == 1, "delayed-baseline-pins-timers");
            if (!GoopWire.ValidateChunk(host.goopCutDatagrams[0], ProtocolRevision, 31, 1,
                out chunk, out cells, out error)) { Check(false, "delayed-invalid-chunk"); return; }
            foreach (float age in new[] { 1.5f, 2.5f, 4.5f, 5.5f })
            {
                DeadlyDeadlyGoopManager target;
                GoopCell burn;
                Plugin client = OilFixture(false, out target, out burn);
                var frozen = Place(target, 1, 0, 0f);
                var life = Place(target, 2, 0, 0f);
                Time.unscaledTime = 2.5f;
                client.goopClock.Observe(1, 125u); // half a second BEFORE Begin
                client.HandleGoopBaselineBegin(begin);
                Time.unscaledTime = 3f;
                client.HandleGoopBaselineBegin(begin); // retransmission cannot renew clocks
                Time.unscaledTime = 2f + age;
                foreach (var local in new[] { burn, frozen, life })
                {
                    GoopNativeCell record;
                    Check(client.GoopWireCellToNative(cells[local.goopPosition.x], out record), "delayed-decode-" + age);
                    client.GoopNativeWrite(local, record, target, local.goopPosition, true);
                }
                client.PublishGoopBaselineCut(client.clientGoopBaselineOpCut);
                // No later op is delivered. Both running residuals and expiries
                // must already be correct when the install barrier publishes.
                Check(burn.IsOnFire == (age < 4f) && burn.HasPlayedFireIntro == burn.IsOnFire
                    && !burn.HasPlayedFireOutro && burn.remainingLifespan == Math.Max(0f, 5f - age)
                    && burn.remainingFireTimer == Math.Max(0f, 2f - age)
                    && client.goopCellBurns[burn.goopPosition].burnFadeTick == 300u
                    && client.goopCellBurns[burn.goopPosition].BurningAt(299u),
                    "delayed-burn-original-deadline-" + age);
                Check(frozen.IsFrozen == (age < 2f) && frozen.remainingFreezeTimer == Math.Max(0f, 2f - age)
                    && frozen.remainingLifespan == float.MaxValue
                    && frozen.remainingTimeTilSelfIgnition == Math.Max(0f, 4f - age) && frozen.selfIgnites,
                    "delayed-ice-and-due-self-ignition-" + age);
                Check(life.remainingLifespan == Math.Max(0f, 3f - age) && life.IsElectrified == (age < 2f)
                    && life.remainingElectrifiedTime == Math.Max(0f, 2f - age)
                    && GoopBaselineClaimDeadline(10f, 3f, client.GoopBaselineElapsed()) == 10f + life.remainingLifespan
                    && GoopBaselineClaimDeadline(10f, float.MaxValue, age) == float.MaxValue,
                    "delayed-finite-life-and-install-claim-" + age);
                if (age > 5f)
                {
                    target.NativeLifetimeStep(burn.goopPosition, 0.02f);
                    Check(!target.cells.ContainsKey(burn.goopPosition), "delayed-spent-oil-removed-without-replay");
                }
            }
            var eternal = new GoopCutSample { sampleTick = 1u, wire = new GoopCellRecord {
                remainingLife = ushort.MaxValue, freezeTimer = ushort.MaxValue, electrifiedTime = ushort.MaxValue,
                fireTimer = ushort.MaxValue, selfIgnitionTimer = ushort.MaxValue } }.At(501u, 1f);
            Check(eternal.remainingLife == ushort.MaxValue && eternal.electrifiedTime == ushort.MaxValue
                && eternal.fireTimer == ushort.MaxValue && eternal.selfIgnitionTimer == ushort.MaxValue
                && GoopAgeCountdown(GoopDecodeCountdown(eternal.freezeTimer), 10f) == float.MaxValue,
                "all-countdown-sentinels-survive-pin-and-install");
        }

        private static void BaselineRefreshCases()
        {
            foreach (byte kind in new[] { GoopWire.OpFreezeCircle, GoopWire.OpElectrifyCircle })
            foreach (ulong cut in new[] { 0UL, 40UL })
            {
                Plugin client = Host();
                client.hosting = false;
                var m = DeadlyDeadlyGoopManager.Current;
                m.goopDefinition.freezeLifespan = m.goopDefinition.electrifiedTime = 5f;
                GoopCell cell = Place(m, 0, 0, 10f);
                bool ice = kind == GoopWire.OpFreezeCircle, retry;
                client.GoopNativeWrite(cell, new GoopNativeCell {
                    occupied = true, remainingLifespan = 10f, isFrozen = ice, isElectrified = !ice,
                    remainingFreezeTimer = ice ? 1f : 0f, remainingElectrifiedTime = ice ? 0f : 1f
                }, m, cell.goopPosition, true);
                client.PublishGoopBaselineCut(cut);
                string label = kind + "-cut-" + cut;
                Check(client.goopBaselineTailPending && client.goopRepairReason == "baseline-tail",
                    "baseline-requests-tail-" + label);
                AssertNear(ice ? cell.remainingFreezeTimer : cell.remainingElectrifiedTime, 1f, "baseline-one-second-" + label);
                Check(client.ApplyGoopOp(Transform(kind, cut + 1, 200), true, out retry), "first-tail-refresh-" + label);
                AssertNear(ice ? cell.remainingFreezeTimer : cell.remainingElectrifiedTime, 4f, "tail-four-seconds-" + label);
                Check(client.ApplyGoopOp(Transform(kind, cut + 3, 75), true, out retry)
                    && client.ApplyGoopOp(Transform(kind, cut + 2, 250), true, out retry), "tail-reordered-" + label);
                AssertNear(ice ? cell.remainingFreezeTimer : cell.remainingElectrifiedTime, 1.5f, "tail-keeps-newer-owner-" + label);
            }
        }

        private static void MissingCreationDefinitionCases()
        {
            foreach (byte kind in new[] { GoopWire.OpCircle, GoopWire.OpAddCell })
            foreach (float dwell in new[] { 0.02f, 0.5f })
            {
                Plugin client = Host();
                client.hosting = false;
                var m = DeadlyDeadlyGoopManager.Current;
                m.goopDefinition.usesLifespan = false;
                m.goopDefinition.ignitionChangesLifetime = true;
                client.goopDefinitions.Clear();
                var spent = WireOp(kind, 0f, 0f, 1f, 1u, 0);
                Time.unscaledTime = dwell;
                client.pendingGoopOps.Enqueue(new PendingGoopOp { op = spent, replay = true, admittedAt = 0f });
                client.DrainReceivedGoopOps();
                string label = kind + "-dwell-" + dwell;
                Check(client.goopDefinitionTableNeed && client.goopUnknownDefinitions == 1
                    && client.goopRepairReason == "definition" && client.goopUnresolvedOpIds.Contains(1)
                    && !client.IsGoopOpApplied(1) && client.goopExpiredReplayRejects == 0 && m.cells.Count == 0,
                    "spent-creation-needs-definition-" + label);
                client.goopDefinitions.Add(m.goopDefinition);
                bool retry;
                Check(client.ApplyGoopOp(spent, true, out retry, dwell) && !retry && client.IsGoopOpApplied(1)
                    && client.goopUnresolvedOpIds.Count == 0, "spent-creation-recovered-" + label);
                GoopCell restored;
                if (kind == GoopWire.OpCircle)
                    Check(m.cells.TryGetValue(new IntVector2(0, 0), out restored) && !restored.IsOnFire
                        && restored.remainingLifespan == float.MaxValue, "spent-shape-keeps-new-oil-" + label);

                client.goopDefinitions.Clear();
                spent.opId = 2; spent.remainingTicks = 0;
                Check(!client.ApplyGoopOp(spent, true, out retry, dwell) && !retry && client.IsGoopOpApplied(2)
                    && client.goopUnknownDefinitions == 1, "zero-marker-no-definition-" + label);
                m.goopDefinition.usesLifespan = true;
                client.goopDefinitions.Add(m.goopDefinition);
                spent.opId = 3; spent.remainingTicks = 1;
                Check(!client.ApplyGoopOp(spent, true, out retry, dwell) && !retry && client.IsGoopOpApplied(3),
                    "known-finite-creation-still-expires-" + label);
            }
        }

        private static void CrossDrainBurnRefresh(GoopOpWire ignition, GoopOpWire refresh, float replayAt)
        {
            Plugin client = Host();
            client.hosting = false;
            var target = DeadlyDeadlyGoopManager.Current;
            target.goopDefinition.usesLifespan = false;
            target.goopDefinition.ignitionChangesLifetime = true;
            var oil = Place(target, 0, 0, float.MaxValue);
            var key = oil.goopPosition;
            bool fading = replayAt == 4.5f;
            string label = (fading ? "fade-" : "spent-") + refresh.kind;
            if (fading && refresh.kind != GoopWire.OpAddCell) Place(target, 1, 0, float.MaxValue);
            Time.unscaledTime = replayAt;
            // 55 settled ids, then the actual ignition and timed creation
            // decoded from the host. The production drain must leave slot 57 queued.
            for (ulong id = 1; id <= 55; id++)
            {
                var filler = WireOp(GoopWire.OpCircle, 0f, 0f, 1f, 0u, 0);
                filler.opId = id;
                client.pendingGoopOps.Enqueue(new PendingGoopOp { op = filler, replay = true, admittedAt = replayAt });
            }
            ignition.opId = 56;
            refresh.opId = 57;
            client.pendingGoopOps.Enqueue(new PendingGoopOp { op = ignition, replay = true, admittedAt = replayAt });
            client.pendingGoopOps.Enqueue(new PendingGoopOp { op = refresh, replay = true, admittedAt = replayAt });
            client.DrainReceivedGoopOps();
            Check(client.pendingGoopOps.Count == 1 && client.IsGoopOpApplied(56) && !client.IsGoopOpApplied(57)
                && oil.IsOnFire, "slot-56-ignition-" + label);
            AssertNear(oil.remainingLifespan, fading ? 0.52f : 0f, "slot-56-remainder-" + label);
            target.NativeLifetimeStep(key, 0.02f);
            if (fading)
            {
                Check(target.cells.ContainsKey(key) && !oil.IsOnFire, "between-drains-extinguished-" + label);
                AssertNear(oil.remainingLifespan, 0.5f, "between-drains-positive-life-" + label);
            }
            else Check(!target.cells.ContainsKey(key), "between-drains-oil-removed-" + label);
            Time.unscaledTime += 0.02f;
            Time.frameCount++;
            client.DrainReceivedGoopOps();
            var rebuilt = target.cells[key];
            Check(client.pendingGoopOps.Count == 0 && client.IsGoopOpApplied(57)
                && (!fading || ReferenceEquals(rebuilt, oil)) && rebuilt.IsOnFire && rebuilt.lifespanOverridden
                && client.goopCellBurns.Count == 1 && client.goopCellBurns[key].burnOpId == 57,
                "slot-57-restores-burn-" + label);
            AssertNear(rebuilt.remainingLifespan, fading ? 3.48f : 1.98f, "slot-57-less-dwell-" + label);
            if (refresh.kind != GoopWire.OpAddCell)
            {
                var unlit = target.cells[new IntVector2(1, 0)];
                Check(!unlit.IsOnFire && unlit.remainingLifespan == float.MaxValue,
                    "same-area-unrelated-oil-stays-unlit-" + label);
            }
        }

        private static void MissingIgnitionBurnRefresh(GoopOpWire ignition, GoopOpWire refresh)
        {
            Plugin client = Host();
            client.hosting = false;
            var target = DeadlyDeadlyGoopManager.Current;
            target.goopDefinition.usesLifespan = false;
            target.goopDefinition.ignitionChangesLifetime = true;
            var oil = Place(target, 0, 0, float.MaxValue);
            var unrelated = Place(target, 1, 0, float.MaxValue);
            Time.unscaledTime = 6f;
            // The second id arrives first. Neither the burn nor its shape can be
            // committed until the receiver knows which cells id 1 ignited.
            client.pendingGoopOps.Enqueue(new PendingGoopOp { op = refresh, replay = true, admittedAt = 6f });
            client.DrainReceivedGoopOps();
            Check(client.goopGapDetected == 1 && client.goopUnresolvedOpIds.Contains(1)
                && client.goopUnresolvedOpIds.Contains(2) && !client.IsGoopOpApplied(2)
                && client.GoopCut() == 0 && target.Entries.Count == 0 && !oil.IsOnFire,
                "timed-add-waits-for-missing-ignition-" + refresh.kind);

            // An independent creation may advance the high-water mark, not the cut.
            var plain = WireOp(GoopWire.OpAddCell, 9f, 9f, 0f, GoopWire.EternalRemainingTicks, 0);
            plain.opId = 3;
            client.pendingGoopOps.Enqueue(new PendingGoopOp { op = plain, admittedAt = 6f });
            client.pendingGoopOps.Enqueue(new PendingGoopOp { op = ignition, replay = true, admittedAt = 6f });
            client.DrainReceivedGoopOps();
            Check(client.IsGoopOpApplied(3) && client.IsGoopOpApplied(1) && !client.IsGoopOpApplied(2)
                && client.goopRepairPending && client.GoopCut() == 1 && oil.IsOnFire && oil.remainingLifespan == 0f,
                "repaired-ignition-keeps-timed-add-retryable-" + refresh.kind);
            target.NativeLifetimeStep(oil.goopPosition, 0.02f);
            Time.unscaledTime += 0.02f;
            Time.frameCount++;
            client.pendingGoopOps.Enqueue(new PendingGoopOp { op = refresh, replay = true, admittedAt = 6f });
            client.DrainReceivedGoopOps();
            Check(client.IsGoopOpApplied(2) && !client.goopRepairPending && client.GoopCut() == 3
                && client.goopUnresolvedOpIds.Count == 0 && client.goopReplayDuplicates == 0,
                "timed-add-repair-closes-gap-" + refresh.kind);
            GoopCell restored;
            Check(target.cells.TryGetValue(oil.goopPosition, out restored) && restored.IsOnFire
                && restored.lifespanOverridden, "repaired-area-restores-only-ignited-oil-" + refresh.kind);
            if (restored != null) AssertNear(restored.remainingLifespan, 1.98f, "repaired-burn-less-dwell-" + refresh.kind);
            Check(ReferenceEquals(target.cells[unrelated.goopPosition], unrelated)
                && !unrelated.IsOnFire && unrelated.remainingLifespan == float.MaxValue,
                "repaired-area-unrelated-oil-stays-unlit-" + refresh.kind);
        }

        private static Plugin OilFixture(bool hosting, out DeadlyDeadlyGoopManager manager, out GoopCell oil)
        {
            Plugin plugin = Host();
            plugin.hosting = hosting;
            manager = DeadlyDeadlyGoopManager.Current;
            manager.goopDefinition.usesLifespan = false;
            manager.goopDefinition.ignitionChangesLifetime = true;
            oil = Place(manager, 0, 0, float.MaxValue);
            return plugin;
        }

        private static void TimedCellAtRoundedFade()
        {
            DeadlyDeadlyGoopManager source, target;
            GoopCell oil, local;
            Plugin host = OilFixture(true, out source, out oil);
            var key = oil.goopPosition;
            Time.unscaledTime = 0f;
            source.IgniteCell(key);
            var ignition = host.BuildGoopOps(host.goopJournal, 0, 1, 1, false);
            Time.unscaledTime = 3.995f;
            source.NativeLifetimeStep(key, 3.995f);
            AssertNear(oil.remainingLifespan, 1.005f, "single-before-rounded-fade");
            source.AddGoopPoints(new List<Vector2> { Vector2.zero }, 1f, Vector2.zero, 0f);
            Check(oil.IsOnFire && oil.remainingLifespan == 5f && host.goopJournal.Count == 2
                && host.goopJournal[1].op == GoopWire.OpAddCell && host.goopJournal[1].tick == 200u
                && host.goopJournal[1].burnRefreshSeconds == 5f, "single-live-refresh-rounds-to-fade-tick");
            var refresh = host.BuildGoopOps(host.goopJournal, 1, 1, 2, false);

            Plugin client = OilFixture(false, out target, out local);
            Time.unscaledTime = 0f;
            client.HandleGoopOps(ignition);
            client.DrainReceivedGoopOps();
            Check(client.goopCellBurns[key].burnFadeTick == 200u, "single-initial-fade-tick");
            Time.unscaledTime = 3.995f;
            target.NativeLifetimeStep(key, 3.995f);
            client.HandleGoopOps(refresh);
            client.DrainReceivedGoopOps();
            Check(client.GoopCut() == 2 && local.IsOnFire && local.lifespanOverridden
                && local.remainingLifespan == oil.remainingLifespan && client.goopCellBurns[key].burnOpId == 2
                && client.goopCellBurns[key].burnFadeTick == 400u, "single-timed-add-wins-at-rounded-fade");
        }

        private static void PlainCellAtRoundedFade()
        {
            const float ignitionAt = 0.011f, addAt = 4.006f;
            DeadlyDeadlyGoopManager source, target;
            GoopCell oil, local;
            Plugin host = OilFixture(true, out source, out oil);
            var other = Place(source, 1, 0, 4.994f);
            var key = other.goopPosition;
            Time.unscaledTime = ignitionAt;
            source.IgniteCell(oil.goopPosition);
            source.IgniteCell(key);
            var ignition = host.BuildGoopOps(host.goopJournal, 0, 2, 1, false);
            Time.unscaledTime = addAt;
            source.NativeLifetimeStep(oil.goopPosition, addAt - ignitionAt);
            source.NativeLifetimeStep(key, addAt - ignitionAt);
            AssertNear(other.remainingLifespan, 0.999f, "single-neighbor-already-faded");
            Check(oil.IsOnFire && !other.IsOnFire, "single-host-only-center-still-lit");
            source.AddGoopPoints(new List<Vector2> { new Vector2(1f, 0f) }, 1f, Vector2.zero, 0f);
            Check(!other.IsOnFire && other.lifespanOverridden && other.remainingLifespan == float.MaxValue,
                "single-host-restores-unlit-oil");
            var add = host.BuildGoopOps(host.goopJournal, 2, host.goopJournal.Count - 2, 2, false);
            uint seq;
            GoopWireError error;
            List<GoopOpWire> parsed;
            Check(GoopWire.TryReadOps(add, ProtocolRevision, 1, out seq, out parsed, out error)
                && parsed.Count == 1 && parsed[0].kind == GoopWire.OpAddCell && parsed[0].tick == 200u
                && parsed[0].ax == key.x && parsed[0].ay == key.y && parsed[0].Eternal && !parsed[0].suppressSplashes,
                "single-plain-neighbor-only-on-wire");

            Plugin client = OilFixture(false, out target, out local);
            var neighbor = Place(target, 1, 0, 4.994f);
            Time.unscaledTime = ignitionAt;
            client.HandleGoopOps(ignition);
            client.DrainReceivedGoopOps();
            Time.unscaledTime = addAt;
            // One lifetime step behind: both the native bit and the rounded deadline suggest fire.
            target.NativeLifetimeStep(local.goopPosition, addAt - ignitionAt - 0.02f);
            target.NativeLifetimeStep(key, addAt - ignitionAt - 0.02f);
            Check(neighbor.IsOnFire && neighbor.remainingLifespan > 1f
                && client.goopCellBurns[key].burnFadeTick == 201u, "single-stale-neighbor-before-deadline");
            client.HandleGoopOps(add);
            client.DrainReceivedGoopOps();
            Check(client.GoopCut() == 3 && neighbor.IsOnFire == other.IsOnFire
                && neighbor.lifespanOverridden == other.lifespanOverridden
                && neighbor.remainingLifespan == other.remainingLifespan && !client.goopCellBurns.ContainsKey(key)
                && local.IsOnFire && client.goopCellBurns.ContainsKey(local.goopPosition),
                "single-plain-add-clears-only-stale-neighbor");
            target.NativeLifetimeStep(key, 5.1f);
            Check(target.cells.ContainsKey(key) && !neighbor.IsOnFire, "single-plain-oil-stays-eternal");
        }

        private static void TimedCircleAtRoundedFade(float ignitionAt, float addAt, uint deadline)
        {
            DeadlyDeadlyGoopManager source, target;
            GoopCell oil, local;
            Plugin host = OilFixture(true, out source, out oil);
            var key = oil.goopPosition;
            // At 0.011s both fade ticks round to 201. The add at 4.006s rounds
            // to 200, but the neighbor's shorter native cap has already faded.
            var other = Place(source, 1, 0, 4.994f);
            Time.unscaledTime = ignitionAt;
            source.IgniteCell(key);
            source.IgniteCell(other.goopPosition);
            var ignition = host.BuildGoopOps(host.goopJournal, 0, 2, 1, false);
            Time.unscaledTime = addAt;
            source.NativeLifetimeStep(key, addAt - ignitionAt);
            source.NativeLifetimeStep(other.goopPosition, addAt - ignitionAt);
            AssertNear(oil.remainingLifespan, 1.005f, "circle-before-rounded-fade-" + deadline);
            AssertNear(other.remainingLifespan, 0.999f, "circle-neighbor-already-faded-" + deadline);
            source.AddGoopCircle(Vector2.zero, 2f, 73);
            Check(oil.IsOnFire && oil.remainingLifespan == 5f && !other.IsOnFire
                && other.remainingLifespan == float.MaxValue, "circle-host-mixed-outcome-" + deadline);
            var refresh = host.BuildGoopOps(host.goopJournal, 2, host.goopJournal.Count - 2, 2, false);
            uint seq;
            GoopWireError error;
            List<GoopOpWire> parsed;
            Check(GoopWire.TryReadOps(refresh, ProtocolRevision, 1, out seq, out parsed, out error)
                && parsed.Count == 3 && parsed[0].kind == GoopWire.OpCircle && parsed[0].tick == 200u
                && parsed[1].kind == GoopWire.OpAddCell && parsed[1].tick == 200u && !parsed[1].Eternal
                && parsed[1].ax == key.x && parsed[1].ay == key.y && parsed[1].suppressSplashes
                && parsed[2].kind == GoopWire.OpAddCell && parsed[2].tick == 200u && parsed[2].Eternal
                && parsed[2].ax == other.goopPosition.x && parsed[2].ay == other.goopPosition.y
                && parsed[2].suppressSplashes, "circle-both-fade-outcomes-on-wire-" + deadline);

            Plugin client = OilFixture(false, out target, out local);
            var neighbor = Place(target, 1, 0, 4.994f);
            Time.unscaledTime = ignitionAt;
            client.HandleGoopOps(ignition);
            client.DrainReceivedGoopOps();
            Check(client.goopCellBurns[key].burnFadeTick == deadline
                && client.goopCellBurns[neighbor.goopPosition].burnFadeTick == deadline,
                "circle-shared-rounded-deadline-" + deadline);
            Time.unscaledTime = addAt;
            target.NativeLifetimeStep(key, addAt - ignitionAt);
            // Leave the neighbor's local bit stale: the host did not refresh it.
            client.HandleGoopOps(refresh);
            client.DrainReceivedGoopOps();
            Check(client.GoopCut() == 5 && local.IsOnFire && local.lifespanOverridden
                && local.remainingLifespan == oil.remainingLifespan && local.lastSourceID == 73
                && client.goopCellBurns[key].burnFadeTick == 400u,
                "circle-rounded-fade-preserves-real-reset-" + deadline);
            Check(!neighbor.IsOnFire && neighbor.remainingLifespan == float.MaxValue
                && neighbor.lastSourceID == 73 && !client.goopCellBurns.ContainsKey(neighbor.goopPosition),
                "circle-rounded-fade-does-not-light-neighbor-" + deadline);

            if (parsed.Count != 3) return;
            // A detached unlit outcome cannot commit ahead of its missing shape.
            client = OilFixture(false, out target, out local);
            neighbor = Place(target, 1, 0, 4.994f);
            client.HandleGoopOps(ignition);
            client.DrainReceivedGoopOps();
            client.HandleGoopOps(host.BuildGoopOps(host.goopJournal, 4, 1, 3, false));
            client.DrainReceivedGoopOps();
            Check(client.GoopCut() == 2 && !client.IsGoopOpApplied(5) && client.goopUnresolvedOpIds.Contains(5),
                "circle-unlit-outcome-waits-for-shape-" + deadline);
            client.HandleGoopOps(host.BuildGoopOps(host.goopJournal, 2, 3, 4, true));
            client.DrainReceivedGoopOps();
            Check(client.GoopCut() == 5 && local.IsOnFire && !neighbor.IsOnFire
                && neighbor.remainingLifespan == float.MaxValue && !client.goopCellBurns.ContainsKey(neighbor.goopPosition),
                "circle-repair-honors-both-outcomes-" + deadline);
        }

        private static void TimedCellWithinThrottle()
        {
            DeadlyDeadlyGoopManager source, target;
            GoopCell oil, local;
            Plugin host = OilFixture(true, out source, out oil);
            var key = oil.goopPosition;
            var points = new List<Vector2> { Vector2.zero };
            Time.unscaledTime = 0f;
            source.IgniteCell(key);
            Time.unscaledTime = 3f;
            source.NativeLifetimeStep(key, 3f);
            source.AddGoopPoints(points, 1f, Vector2.zero, 0f);
            Time.unscaledTime = 3.1f; // a changed write inside the 150 ms cooldown
            source.NativeLifetimeStep(key, 0.1f);
            source.AddGoopPoints(points, 1f, Vector2.zero, 0f);
            source.AddGoopPoints(points, 1f, Vector2.zero, 0f); // unchanged, still deduplicated
            Check(host.goopJournal.Count == 3 && host.goopJournal[1].tick == 150u
                && host.goopJournal[2].tick == 155u && host.goopCellPublishedAdd == 2,
                "single-throttle-keeps-both-changed-refreshes");
            Time.unscaledTime = 3.6f;
            source.NativeLifetimeStep(key, 0.5f);
            var repair = host.BuildGoopOps(host.goopJournal, 0, host.goopJournal.Count, 1, true);
            Plugin client = OilFixture(false, out target, out local);
            Time.unscaledTime = 3.6f;
            client.HandleGoopOps(repair);
            client.DrainReceivedGoopOps();
            Check(client.GoopCut() == 3 && local.IsOnFire && local.lifespanOverridden
                && local.remainingLifespan == oil.remainingLifespan && client.goopCellBurns[key].burnOpId == 3
                && client.goopCellBurns[key].burnFadeTick == 355u, "single-last-refresh-owns-replayed-burn");
        }

        private static void LostLiveBurnRefresh()
        {
            Plugin host = Host();
            var source = DeadlyDeadlyGoopManager.Current;
            source.goopDefinition.usesLifespan = false;
            source.goopDefinition.ignitionChangesLifetime = true;
            var oil = Place(source, 0, 0, float.MaxValue);
            var key = oil.goopPosition;
            Time.unscaledTime = 0f;
            source.IgniteCell(key);
            var live = host.BuildGoopOps(host.goopJournal, 0, 1, 1, false);
            Time.unscaledTime = 3f;
            source.NativeLifetimeStep(key, 3f);
            source.AddGoopCircle(Vector2.zero, 2f); // lost; only the replay reaches the client
            Time.unscaledTime = 4.5f;
            source.NativeLifetimeStep(key, 1.5f);
            var repair = host.BuildGoopOps(host.goopJournal, 1, 1, 2, true);
            AssertNear(oil.remainingLifespan, 3.5f, "host-live-then-lost-circle");

            Plugin client = Host();
            client.hosting = false;
            var target = DeadlyDeadlyGoopManager.Current;
            target.goopDefinition.usesLifespan = false;
            target.goopDefinition.ignitionChangesLifetime = true;
            var local = Place(target, 0, 0, float.MaxValue);
            uint seq;
            GoopWireError error;
            List<GoopOpWire> parsed;
            bool retry;
            Time.unscaledTime = 0f;
            Check(GoopWire.TryReadOps(live, ProtocolRevision, 1, out seq, out parsed, out error)
                && parsed[0].remainingTicks == 251u && client.ApplyGoopOp(parsed[0], false, out retry)
                && local.IsOnFire && local.remainingLifespan == 5f, "live-ignition-at-zero");
            Time.unscaledTime = 4.5f;
            target.NativeLifetimeStep(key, 4.5f);
            Check(!local.IsOnFire && local.remainingLifespan == 0.5f, "live-oil-faded-before-repair");
            Check(GoopWire.TryReadOps(repair, ProtocolRevision, 1, out seq, out parsed, out error)
                && parsed[0].kind == GoopWire.OpCircle && parsed[0].remainingTicks == 176u
                && client.ApplyGoopOp(parsed[0], true, out retry) && local.IsOnFire
                && local.lifespanOverridden, "lost-circle-repairs-live-burn");
            AssertNear(local.remainingLifespan, oil.remainingLifespan, "lost-circle-repaired-remaining");
            Check(client.goopCellBurns[key].burnOpId == 2 && client.goopCellBurns[key].burnFadeTick == 350u,
                "repair-owns-updated-fade-deadline");

            // Another lost add at 6.5, admitted at 7, drained at 7.5. Only the
            // refreshed deadline (7), not the original deadline (4), can save it.
            Time.unscaledTime = 7.5f;
            target.NativeLifetimeStep(key, 3f);
            Check(!local.IsOnFire && client.ApplyGoopOp(Transform(GoopWire.OpCircle, 3, 226, 325), true, out retry, 0.5f)
                && local.IsOnFire && local.remainingLifespan == 4f, "chained-repair-uses-updated-deadline");
        }

        private static List<GoopOpWire> SharedCircleReplay(float replayAt)
        {
            Plugin host = Host();
            var source = DeadlyDeadlyGoopManager.Current;
            source.goopDefinition.usesLifespan = false;
            source.goopDefinition.ignitionChangesLifetime = true;
            var a = Place(source, 0, 0, float.MaxValue);
            var b = Place(source, 1, 0, float.MaxValue);
            Time.unscaledTime = 0f;
            source.IgniteCell(a.goopPosition);
            Time.unscaledTime = 2f;
            source.NativeLifetimeStep(a.goopPosition, 2f);
            source.IgniteCell(b.goopPosition);
            Time.unscaledTime = 4.5f;
            source.NativeLifetimeStep(a.goopPosition, 2.5f);
            source.NativeLifetimeStep(b.goopPosition, 2.5f);
            source.AddGoopCircle(Vector2.zero, 2f);
            Check(!a.IsOnFire && a.remainingLifespan == float.MaxValue
                && b.IsOnFire && b.remainingLifespan == 5f, "host-shared-circle-only-b-burning");
            Time.unscaledTime = replayAt;
            var replay = host.BuildGoopOps(host.goopJournal, 0, 3, 1, true);
            uint seq;
            GoopWireError error;
            List<GoopOpWire> parsed;
            Check(GoopWire.TryReadOps(replay, ProtocolRevision, 1, out seq, out parsed, out error)
                && parsed.Count == 3 && parsed[0].tick == 0u && parsed[1].tick == 100u && parsed[2].tick == 225u,
                "shared-circle-authored-host-ticks-" + replayAt);
            return parsed;
        }

        private static void OverlappingIgnitionBurnRefresh()
        {
            DeadlyDeadlyGoopManager source, target;
            GoopCell a, localA;
            Plugin host = OilFixture(true, out source, out a);
            var b = Place(source, 1, 0, float.MaxValue);
            Time.unscaledTime = 0f;
            source.IgniteCell(a.goopPosition);
            Time.unscaledTime = 1f;
            source.NativeLifetimeStep(a.goopPosition, 1f);
            source.IgniteGoopCircle(Vector2.zero, 2f);
            Check(a.IsOnFire && a.remainingLifespan == 4f && b.IsOnFire && b.remainingLifespan == 5f,
                "overlap-ignites-only-b");
            Time.unscaledTime = 3f;
            source.NativeLifetimeStep(a.goopPosition, 2f);
            source.NativeLifetimeStep(b.goopPosition, 2f);
            source.AddGoopCircle(Vector2.zero, 2f);
            Time.unscaledTime = 3.5f;
            source.NativeLifetimeStep(a.goopPosition, 0.5f);
            source.NativeLifetimeStep(b.goopPosition, 0.5f);
            Check(a.remainingLifespan == 4.5f && b.remainingLifespan == 4.5f && host.goopJournal.Count == 3
                && host.goopJournal[1].op == GoopWire.OpIgniteCircle && host.goopJournal[1].tick == 50u
                && host.goopJournal[2].op == GoopWire.OpCircle && host.goopJournal[2].tick == 150u,
                "overlap-host-shared-refresh");
            // Split the replay at the add so we can inspect both clocks before it resets them.
            var ignitions = host.BuildGoopOps(host.goopJournal, 0, 2, 1, true);
            var refresh = host.BuildGoopOps(host.goopJournal, 2, 1, 2, true);
            Plugin client = OilFixture(false, out target, out localA);
            var localB = Place(target, 1, 0, float.MaxValue);
            Time.unscaledTime = 3.5f;
            client.HandleGoopOps(ignitions);
            client.DrainReceivedGoopOps();
            AssertNear(localA.remainingLifespan, 1.52f, "overlap-keeps-a-replay-minimum");
            AssertNear(localB.remainingLifespan, 2.52f, "overlap-starts-b-replay-clock");
            Check(client.goopCellBurns[a.goopPosition].burnOpId == 2
                && client.goopCellBurns[a.goopPosition].burnFadeTick == 200u
                && client.goopCellBurns[b.goopPosition].burnFadeTick == 250u, "overlap-distinct-fade-ticks");
            client.HandleGoopOps(refresh);
            client.DrainReceivedGoopOps();
            Check(client.GoopCut() == 3 && localA.IsOnFire && localA.lifespanOverridden
                && localA.remainingLifespan == a.remainingLifespan && client.goopCellBurns[a.goopPosition].burnFadeTick == 350u,
                "overlap-refreshes-a");
            Check(localB.IsOnFire && localB.lifespanOverridden && localB.remainingLifespan == b.remainingLifespan
                && client.goopCellBurns[b.goopPosition].burnFadeTick == 350u, "overlap-refreshes-b");
        }

        private static void SharedCircleBurnDeadlines()
        {
            List<GoopOpWire> parsed = SharedCircleReplay(4.5f);
            Check(parsed.Count == 3 && parsed[0].remainingTicks == 26u && parsed[1].remainingTicks == 126u
                && parsed[2].kind == GoopWire.OpCircle && parsed[2].remainingTicks == 251u,
                "shared-circle-replay-clocks");

            // Same drain: A still has the stale native fire bit. Across drains:
            // LateUpdate has already cleared it. Neither permits borrowing B's clock.
            foreach (bool step in new[] { false, true })
            {
                Plugin client = Host();
                client.hosting = false;
                var target = DeadlyDeadlyGoopManager.Current;
                target.goopDefinition.usesLifespan = false;
                target.goopDefinition.ignitionChangesLifetime = true;
                var first = Place(target, 0, 0, float.MaxValue);
                var second = Place(target, 1, 0, float.MaxValue);
                bool retry;
                Time.unscaledTime = 4.5f;
                Check(client.ApplyGoopOp(parsed[0], true, out retry)
                    && client.ApplyGoopOp(parsed[1], true, out retry), "shared-replay-ignitions-" + step);
                if (step) target.NativeLifetimeStep(first.goopPosition, 0.02f);
                Check(client.ApplyGoopOp(parsed[2], true, out retry), "shared-replay-circle-" + step);
                Check(!first.IsOnFire && first.remainingLifespan == float.MaxValue,
                    "shared-circle-a-stays-unlit-" + step);
                Check(second.IsOnFire && second.lifespanOverridden && second.remainingLifespan == 5f,
                    "shared-circle-b-refreshes-" + step);
            }
        }

        private static void DelayedSharedCircleBurnDeadlines()
        {
            List<GoopOpWire> parsed = SharedCircleReplay(6f);
            Check(parsed.Count == 3 && parsed[0].remainingTicks == 0u && parsed[1].remainingTicks == 51u
                && parsed[2].remainingTicks == 176u, "delayed-shared-circle-replay-clocks");
            Plugin client = Host();
            client.hosting = false;
            var target = DeadlyDeadlyGoopManager.Current;
            target.goopDefinition.usesLifespan = false;
            target.goopDefinition.ignitionChangesLifetime = true;
            var a = Place(target, 0, 0, float.MaxValue);
            var b = Place(target, 1, 0, float.MaxValue);
            Time.unscaledTime = 6f;
            foreach (var op in parsed)
                client.pendingGoopOps.Enqueue(new PendingGoopOp { op = op, replay = true, admittedAt = 6f });
            client.DrainReceivedGoopOps();
            Check(client.GoopCut() == 3 && !a.IsOnFire && a.remainingLifespan == float.MaxValue
                && !client.goopCellBurns.ContainsKey(a.goopPosition), "delayed-shared-circle-a-stays-unlit");
            Check(b.IsOnFire && b.lifespanOverridden && b.remainingLifespan == 3.5f,
                "delayed-shared-circle-b-keeps-remainder");
        }

        private static void BaselineLostCircleBurnRefresh()
        {
            // Aligned, first packet on time, and first packet delayed by one second.
            foreach (string scenario in new[] { "aligned", "late-join", "delayed-repair" })
            {
                DeadlyDeadlyGoopManager target;
                GoopCell oil;
                Plugin client = OilFixture(false, out target, out oil);
                var key = oil.goopPosition;
                Time.unscaledTime = scenario == "aligned" ? 2f : 0.5f;
                if (scenario == "aligned") client.goopClock.Observe(1, 100);
                client.HandleGoopBaselineBegin(GoopWire.BuildBaselineBegin(7, 100, 1, 1UL, 1, ProtocolRevision, 1));
                Check(client.clientGoopBaselineId == 7 && client.clientGoopBaselineOpCut == 1,
                    "baseline-accepted-" + scenario);
                if (scenario == "aligned")
                {
                    client.HandleGoopBaselineBegin(GoopWire.BuildBaselineBegin(7, 25, 1, 1UL, 1, ProtocolRevision, 1));
                    Check(client.goopBaselineShapeRejects == 1, "baseline-rejects-conflicting-snapshot-tick");
                }
                client.GoopNativeWrite(oil, new GoopNativeCell {
                    occupied = true, isOnFire = true, eternal = true, lifespanOverridden = true, remainingLifespan = 3f
                }, target, key, true);
                Check(client.goopCellBurns.Count == 0, "baseline-burn-waits-for-publication-" + scenario);
                client.PublishGoopBaselineCut(client.clientGoopBaselineOpCut);
                client.clientGoopBaselinePhase = GoopBaselinePhaseIdle;
                client.clientGoopBaselineId = 0;
                client.clientGoopBaselineSnapshotTick = 0;
                Check(oil.IsOnFire && client.IsGoopOpApplied(1) && client.goopCellBurns.ContainsKey(key)
                    && client.goopCellBurns[key].burnOpId == 1 && client.goopCellBurns[key].burnFadeTick == 200,
                    "baseline-lit-oil-owns-precut-ignition-" + scenario);

                // The lost t=3 circle precedes the t=4 fade. Its repair is sent at
                // host tick 225, but may arrive at local tick 200 instead of 150.
                Time.unscaledTime += 2.5f;
                target.NativeLifetimeStep(key, 2.5f);
                Check(!oil.IsOnFire && oil.remainingLifespan == 0.5f, "baseline-oil-fades-before-repair-" + scenario);
                if (scenario == "delayed-repair")
                {
                    Time.unscaledTime += 1f;
                    Check(client.goopHostTick == 200, "baseline-delayed-first-ops-local-tick");
                }
                var repair = Transform(GoopWire.OpCircle, 2, 176, 150);
                client.HandleGoopOps(GoopWire.BuildOps(new List<GoopOpWire> { repair }, 2, 225, true, ProtocolRevision));
                client.DrainReceivedGoopOps();
                Check(client.GoopCut() == 2 && client.goopHostTick == 225 && oil.IsOnFire && oil.lifespanOverridden
                    && oil.remainingLifespan == 3.5f && client.goopCellBurns[key].burnFadeTick == 350,
                    "baseline-repair-recovers-lost-burn-" + scenario);
            }
        }

        private static void BaselineProducerBurnDeadline()
        {
            DeadlyDeadlyGoopManager source, target;
            GoopCell oil, local;
            Plugin host = OilFixture(true, out source, out oil);
            Time.unscaledTime = 0f;
            source.IgniteCell(oil.goopPosition);
            Time.unscaledTime = 2f; // sample tick 100: three seconds of life, one of fade
            source.NativeLifetimeStep(oil.goopPosition, 2f);
            oil.eternal = true;
            oil.remainingFireTimer = 1f;
            var charged = Place(source, 1, 0, float.MaxValue);
            charged.IsElectrified = true;
            charged.remainingElectrifiedTime = 2f;
            charged.selfIgnites = true;
            charged.remainingTimeTilSelfIgnition = 1.5f;
            var frozen = Place(source, 2, 0, float.MaxValue);
            frozen.selfIgnites = true;
            frozen.remainingTimeTilSelfIgnition = 0.25f;
            frozen.IsFrozen = true;
            frozen.remainingFreezeTimer = 1.5f;
            var fading = Place(source, 3, 0, 1.25f);
            fading.IsOnFire = fading.HasPlayedFireIntro = fading.HasPlayedFireOutro = true;
            fading.remainingFireTimer = 1f;
            var spent = Place(source, 4, 0, 0.25f);
            spent.IsFrozen = spent.IsElectrified = true;
            spent.remainingFreezeTimer = spent.remainingElectrifiedTime = 1f;
            var later = new DeadlyDeadlyGoopManager { goopDefinition = source.goopDefinition };
            Place(later, 5, 0, 3f);
            host.goopCutId = 7;
            host.goopCutFloor = GoopTransferFloor;
            host.goopCutDefFingerprint = host.GoopDefinitionTableFingerprint();
            host.goopCutStage = GoopCutStageCollect;
            host.BeginGoopCutStaging();
            host.GoopBaselineCutCollectStep(); // keys
            host.GoopBaselineCutCollectStep(); // first manager
            Time.unscaledTime = 2.3f; // sample tick 115
            host.GoopBaselineCutCollectStep();
            host.GoopBaselineCutCollectStep();
            host.GoopBaselineCutCollectStep();
            Time.unscaledTime = 2.5f;
            host.GoopBaselineCutPrepareStep(); // pin at tick 125
            host.GoopBaselineCutEncodeStep();
            host.GoopBaselineCutEncodeStep();
            byte[] atPin = host.BuildGoopCutBegin();
            Time.unscaledTime = 3.5f;
            byte[] begin = host.BuildGoopCutBegin();
            Check(host.goopCutStage == GoopCutStageFinalize && host.goopCutDatagrams.Count == 1
                && GoopWire.ReadUInt32(atPin, 10) == 125 && GoopWire.ReadUInt32(begin, 10) == 175
                && GoopWire.ReadUInt64(begin, 28) == 1 && host.goopCutSnapshotTick == 125,
                "baseline-encode-yield-advances-begin-not-pin");
            GoopChunkWire chunk;
            GoopWireError error;
            List<GoopCellRecord> cells;
            Check(GoopWire.ValidateChunk(host.goopCutDatagrams[0], ProtocolRevision, 7, 1,
                out chunk, out cells, out error), "baseline-producer-chunk-valid");
            Check(cells[0].remainingLife == 125 && cells[0].fireTimer == 25
                && (cells[0].stateFlags & GoopCellFlags.OnFire) != 0 && cells[5].remainingLife == 140,
                "baseline-per-sample-aging-at-pinned-tick");
            Check(cells[1].remainingLife == ushort.MaxValue && cells[1].electrifiedTime == 75
                && cells[2].freezeTimer == 50, "baseline-eternal-terrain-ages-status-timers");
            Check(cells[1].selfIgnitionTimer == 50 && cells[2].selfIgnitionTimer == 0
                && (cells[2].stateFlags & GoopCellFlags.SelfIgnites) != 0,
                "baseline-self-ignition-ages-and-clamps-at-pin");
            Check(cells[3].fireTimer == 0 && !cells[3].hasPlayedFireOutro
                && (cells[3].stateFlags & (GoopCellFlags.OnFire | GoopCellFlags.HasFireIntro)) == 0
                && cells[4].remainingLife == 0 && cells[4].freezeTimer == 0 && cells[4].electrifiedTime == 0
                && (cells[4].stateFlags & (GoopCellFlags.Frozen | GoopCellFlags.Electrified)) == 0,
                "baseline-faded-and-expired-status-cleared");
            var wrapped = new GoopCutSample { sampleTick = uint.MaxValue - 9u,
                wire = new GoopCellRecord { remainingLife = 150, fireTimer = 10,
                    electrifiedTime = 25, freezeTimer = 12,
                    stateFlags = GoopCellFlags.OnFire | GoopCellFlags.Electrified | GoopCellFlags.Frozen }
            }.At(15u, 1f);
            Check(wrapped.remainingLife == 125 && wrapped.fireTimer == 0 && wrapped.electrifiedTime == 0
                && wrapped.freezeTimer == 0 && wrapped.stateFlags == GoopCellFlags.OnFire,
                "baseline-wrap-expires-status-not-burn-vfx");

            Plugin client = OilFixture(false, out target, out local);
            client.HandleGoopBaselineBegin(begin);
            client.ProcessGoopChunkNow(host.goopCutDatagrams[0]);
            client.ProcessGoopBaselineEndNow(GoopWire.BuildBaselineEnd(7,
                GoopWire.AggregateChunkHash(host.goopCutHashes), ProtocolRevision));
            Check(!client.goopClock.Aligned && client.clientGoopBaselinePhase == GoopBaselinePhaseCommitting
                && client.GoopBaselineElapsed() == 1f, "baseline-cold-client-sees-pin-to-begin");
            GoopNativeCell native;
            Check(client.GoopWireCellToNative(cells[0], out native), "baseline-produced-cell-decodes");
            client.GoopNativeWrite(local, native, target, local.goopPosition, true);
            client.PublishGoopBaselineCut(client.clientGoopBaselineOpCut);
            Check(client.clientGoopBaselineSnapshotTick == 125u && client.clientGoopBaselineOpCut == 1
                && local.IsOnFire && local.remainingLifespan == 1.5f && local.remainingFireTimer == 0f
                && client.goopCellBurns[local.goopPosition].burnFadeTick == 200u,
                "baseline-sample-100-pin-125-fades-200-not-225");
            // Finish the install barrier just as the successful report does.
            client.clientGoopBaselineId = 0;
            client.clientGoopBaselineSnapshotTick = 0;
            client.clientGoopBaselinePhase = GoopBaselinePhaseIdle;
            bool retry;
            Check(client.ApplyGoopOp(Transform(GoopWire.OpCircle, 2, 251, 210), true, out retry)
                && !local.IsOnFire && local.remainingLifespan == float.MaxValue
                && !client.goopCellBurns.ContainsKey(local.goopPosition),
                "baseline-tick-210-circle-cannot-revive-faded-oil");
        }

        private static void BaselineFadeSnapshotOverlap()
        {
            DeadlyDeadlyGoopManager source, target;
            GoopCell oil, local;
            Plugin host = OilFixture(true, out source, out oil);
            var key = oil.goopPosition;
            oil.eternal = true;
            Time.unscaledTime = 0f;
            source.IgniteCell(key);
            Time.unscaledTime = 4.2f;
            source.NativeLifetimeStep(key, 4.2f);
            SampleFirstManager(host, 17);
            FinishRetriedCut(host);
            byte[] begin = host.BuildGoopCutBegin();
            GoopChunkWire chunk;
            GoopWireError error;
            List<GoopCellRecord> cells;
            Check(GoopWire.ValidateChunk(host.goopCutDatagrams[0], ProtocolRevision, 17, 1,
                out chunk, out cells, out error) && host.goopCutSnapshotTick == 210
                && cells[0].remainingLife == 40 && (cells[0].stateFlags & GoopCellFlags.OnFire) == 0
                && (cells[0].stateFlags & GoopCellFlags.LifespanOverridden) != 0,
                "fade-snapshot-unlit-finite-0.8");
            Time.unscaledTime = 4.5f;
            source.NativeLifetimeStep(key, 0.3f);
            source.IgniteGoopCircle(Vector2.zero, 2f);
            Time.unscaledTime = 4.75f;
            source.NativeLifetimeStep(key, 0.25f);
            AssertNear(oil.remainingLifespan, 0.25f, "fade-overlap-host-remainder");
            Check(host.goopJournal.Count == 2 && host.goopJournal[1].tick == 225
                && host.goopJournal[1].op == GoopWire.OpIgniteCircle, "fade-overlap-no-add");
            byte[] replay = host.BuildGoopOps(host.goopJournal, 1, 1, 1, true);

            Plugin client = OilFixture(false, out target, out local);
            Time.unscaledTime = 4.75f;
            client.HandleGoopBaselineBegin(begin);
            GoopNativeCell native;
            Check(client.GoopWireCellToNative(cells[0], out native), "fade-snapshot-decodes");
            client.GoopNativeWrite(local, native, target, key, true);
            client.PublishGoopBaselineCut(client.clientGoopBaselineOpCut);
            client.clientGoopBaselineId = client.clientGoopBaselineSnapshotTick = 0;
            client.clientGoopBaselinePhase = GoopBaselinePhaseIdle;
            GoopTransformTiming.Burn burn;
            Check(!local.IsOnFire && local.lifespanOverridden && local.remainingLifespan == 0.8f
                && client.goopCellBurns.TryGetValue(key, out burn) && burn.burnFadeTick == 200,
                "fade-snapshot-restores-past-deadline");
            client.HandleGoopOps(replay);
            client.DrainReceivedGoopOps();
            const float tick = 1f / GoopWire.TicksPerSecond;
            Check(client.GoopCut() == 2 && local.lifespanOverridden == oil.lifespanOverridden
                && Math.Abs(local.remainingLifespan - oil.remainingLifespan) <= tick,
                "fade-overlap-replay-0.25-not-0.8");
            target.NativeLifetimeStep(key, tick);
            Check(!local.IsOnFire && local.remainingLifespan > 0f, "fade-overlap-still-fading");
            target.NativeLifetimeStep(key, 0.25f);
            Check(!target.cells.ContainsKey(key), "fade-overlap-native-expiry-without-add");
        }

        private static void BaselineOverlapAtFade(uint igniteTick, bool sendRefresh)
        {
            DeadlyDeadlyGoopManager source, target;
            GoopCell a, localA;
            Plugin host = OilFixture(true, out source, out a);
            var b = Place(source, 1, 0, float.MaxValue);
            a.eternal = b.eternal = true;
            Time.unscaledTime = 0f;
            source.IgniteCell(a.goopPosition);
            Time.unscaledTime = 2.5f;
            source.NativeLifetimeStep(a.goopPosition, 2.5f);
            SampleFirstManager(host, 15);
            FinishRetriedCut(host);
            byte[] begin = host.BuildGoopCutBegin();
            GoopChunkWire chunk;
            GoopWireError error;
            List<GoopCellRecord> cells;
            Check(GoopWire.ValidateChunk(host.goopCutDatagrams[0], ProtocolRevision, 15, 1,
                out chunk, out cells, out error), "baseline-overlap-chunk-" + igniteTick);

            // Native ignition takes the minimum on A, even at or past its fade.
            Time.unscaledTime = igniteTick / (float)GoopWire.TicksPerSecond;
            source.NativeLifetimeStep(a.goopPosition, Time.unscaledTime - 2.5f);
            source.IgniteGoopCircle(Vector2.zero, 2f);
            Check(a.remainingLifespan <= 1f && b.IsOnFire && b.remainingLifespan == 5f,
                "baseline-overlap-host-minimum-" + igniteTick);
            float step = 4.2f - Time.unscaledTime;
            Time.unscaledTime = 4.2f;
            source.NativeLifetimeStep(a.goopPosition, step);
            source.NativeLifetimeStep(b.goopPosition, step);
            AssertNear(a.remainingLifespan, 0.8f, "baseline-overlap-outside-fade-margin-" + igniteTick);
            Check(!a.IsOnFire && b.IsOnFire, "baseline-overlap-before-mixed-add-" + igniteTick);
            var ignition = host.BuildGoopOps(host.goopJournal, 1, 1, 1, true);
            byte[] refresh = null;
            if (sendRefresh)
            {
                source.AddGoopCircle(Vector2.zero, 2f);
                Check(!a.IsOnFire && a.remainingLifespan == float.MaxValue && b.remainingLifespan == 5f
                    && host.goopJournal.Count == 3 && host.goopJournal[1].op == GoopWire.OpIgniteCircle
                    && host.goopJournal[1].tick == igniteTick && host.goopJournal[2].op == GoopWire.OpCircle
                    && host.goopJournal[2].tick == 210u, "baseline-overlap-no-cell-followups-" + igniteTick);
                refresh = host.BuildGoopOps(host.goopJournal, 2, 1, 2, true);
            }

            Plugin client = OilFixture(false, out target, out localA);
            var localB = Place(target, 1, 0, float.MaxValue);
            client.HandleGoopBaselineBegin(begin);
            GoopNativeCell native;
            foreach (var cell in new[] { localA, localB })
            {
                Check(client.GoopWireCellToNative(cells[cell.goopPosition.x], out native),
                    "baseline-overlap-decode-" + igniteTick + "-" + cell.goopPosition.x);
                client.GoopNativeWrite(cell, native, target, cell.goopPosition, true);
            }
            client.PublishGoopBaselineCut(client.clientGoopBaselineOpCut);
            Check(client.clientGoopBaselineSnapshotTick == 125u && client.GoopCut() == 1
                && localA.IsOnFire && localA.remainingLifespan == 2.5f && !localB.IsOnFire
                && client.goopCellBurns[localA.goopPosition].burnFadeTick == 200u,
                "baseline-overlap-restored-125-" + igniteTick);
            client.clientGoopBaselineId = client.clientGoopBaselineSnapshotTick = 0;
            client.clientGoopBaselinePhase = GoopBaselinePhaseIdle;

            // Replay immediately: A still has 2.5s locally. Do not rebase 200 to 275.
            client.HandleGoopOps(ignition);
            client.DrainReceivedGoopOps();
            Check(client.GoopCut() == 2 && client.goopCellBurns[localA.goopPosition].burnOpId == 2
                && client.goopCellBurns[localA.goopPosition].burnFadeTick == 200u,
                "baseline-overlap-preserves-fade-200-" + igniteTick);
            Check(localB.IsOnFire && client.goopCellBurns[localB.goopPosition].burnFadeTick == igniteTick + 200u,
                "baseline-overlap-starts-b-" + igniteTick);
            if (!sendRefresh)
            {
                // No third op to hide a stale native timer. Ignition rounds up by at most one tick.
                const float frame = 1f / GoopWire.TicksPerSecond;
                Check(localA.lifespanOverridden && Math.Abs(localA.remainingLifespan - a.remainingLifespan) <= frame + 0.0001f
                    && localA.remainingLifespan < target.goopDefinition.fadePeriod,
                    "baseline-overlap-native-cap-before-add-" + igniteTick);
                target.NativeLifetimeStep(localA.goopPosition, frame);
                target.NativeLifetimeStep(localB.goopPosition, frame);
                Check(client.GoopCut() == 2 && target.cells.ContainsKey(localA.goopPosition)
                    && !localA.IsOnFire && localA.remainingLifespan > 0f && localB.IsOnFire && localB.remainingLifespan > 4f,
                    "baseline-overlap-native-fade-without-add-" + igniteTick);
                return;
            }
            client.HandleGoopOps(refresh);
            client.DrainReceivedGoopOps();
            Check(client.GoopCut() == 3 && !localA.IsOnFire && localA.lifespanOverridden == a.lifespanOverridden
                && localA.remainingLifespan == float.MaxValue && !client.goopCellBurns.ContainsKey(localA.goopPosition),
                "baseline-overlap-a-stays-eternal-" + igniteTick);
            Check(localB.IsOnFire && localB.lifespanOverridden && localB.remainingLifespan == 5f
                && client.goopCellBurns[localB.goopPosition].burnFadeTick == 410u,
                "baseline-overlap-refreshes-only-b-" + igniteTick);
        }

        private static void BaselineUnjournaledMutations()
        {
            foreach (bool refresh in new[] { false, true })
            {
                Plugin host = Host();
                var manager = DeadlyDeadlyGoopManager.Current;
                var cell = Place(manager, 0, 0, refresh ? 1f : 8f);
                var points = new List<Vector2> { Vector2.zero };
                if (refresh)
                {
                    manager.AddGoopPoints(points, 1f, Vector2.zero, 0f); // start cooldown
                    cell.remainingLifespan = 2f;
                }
                SampleFirstManager(host, 41);
                host.GoopBaselineCutCollectStep();
                ulong next = host.nextGoopOpId;
                host.hosting = false;
                GoopApplyPlayerStep(cell, 0.5f, manager);
                host.hosting = true;
                host.goopNativeInstalling = true;
                GoopApplyPlayerStep(cell, 0.5f, manager);
                host.goopNativeInstalling = false;
                GoopApplyPlayerStep(cell, 9f, manager);
                Check(host.goopCutManagerRevision.Count == 0 && cell.remainingLifespan == (refresh ? 2f : 8f),
                    "step-rejected-or-no-change-no-retry-" + refresh);
                if (refresh) manager.AddGoopPoints(points, 1f, Vector2.zero, 0f);
                else GoopApplyPlayerStep(cell, 1f, manager);
                Check(host.goopCutManagerRevision.ContainsKey(manager) && host.nextGoopOpId == next,
                    "unjournaled-write-invalidates-manager-" + refresh);
                host.GoopBaselineCutPrepareStep();
                Check(host.goopCutStage == GoopCutStageCollect && host.goopCutTotalCells == 0,
                    "unjournaled-write-recollects-before-pin-" + refresh);
                FinishRetriedCut(host);
                GoopChunkWire chunk;
                GoopWireError error;
                List<GoopCellRecord> cells;
                Check(host.goopCutStage == GoopCutStageFinalize && host.goopCutOpCut == next - 1
                    && GoopWire.ValidateChunk(host.goopCutDatagrams[0], ProtocolRevision, 41, 1,
                        out chunk, out cells, out error) && cells[0].remainingLife == (refresh ? 175 : 50),
                    "unjournaled-retry-pins-new-life-" + refresh);
                GoopApplyPlayerStep(cell, 0.5f, manager);
                host.GoopBaselineCutFinalizeStep();
                Check(host.goopCutStage == GoopCutStageCollect && host.goopCutDatagrams.Count == 0
                    && host.goopBaselineLastDatagrams.Count == 0, "post-pin-step-cannot-publish-" + refresh);
            }
        }

        private static void BaselineForceClearBeforePin()
        {
            DeadlyDeadlyGoopManager source;
            GoopCell oil;
            Plugin host = OilFixture(true, out source, out oil);
            Time.unscaledTime = 0f;
            source.IgniteCell(oil.goopPosition);
            Place(source, 1, 0, float.MaxValue);
            host.goopCutId = 8;
            host.goopCutFloor = GoopTransferFloor;
            host.goopCutDefFingerprint = host.GoopDefinitionTableFingerprint();
            host.goopCutStage = GoopCutStageCollect;
            host.BeginGoopCutStaging();
            host.GoopBaselineCutCollectStep(); // keys
            host.GoopBaselineCutCollectStep(); // cells
            host.GoopBaselineCutCollectStep(); // prepare
            int slot = host.goopCutManagerPositions[0].IndexOf(oil.goopPosition);
            Check(host.goopCutStage == GoopCutStagePrepare && slot >= 0
                && (host.goopCutManagerCells[0][slot].wire.stateFlags & GoopCellFlags.OnFire) != 0,
                "baseline-sampled-burning-oil-before-clear");

            Time.unscaledTime = 0.25f;
            DeadlyDeadlyGoopManager.ForceClearGoopsInCell(oil.goopPosition);
            Check(!source.cells.ContainsKey(oil.goopPosition) && host.goopJournal.Count == 2
                && host.goopJournal[1].op == GoopWire.OpForceClearCell && host.goopCutManagerRevision.Count == 0,
                "baseline-null-manager-clear-has-no-manager-watermark");
            Check(!host.GoopBaselineCutManagersConsistent(), "baseline-global-clear-invalidates-samples");
            host.GoopBaselineCutPrepareStep();
            Check(host.goopCutStage == GoopCutStageCollect && host.goopCutOpCut == 0
                && host.goopCutTotalCells == 0 && host.goopCutManagerCells[0].Count == 0
                && host.goopCutDatagrams.Count == 0, "baseline-stale-samples-discarded-before-pin");
            if (host.goopCutStage != GoopCutStageCollect) return;

            host.GoopBaselineCutCollectStep();
            host.GoopBaselineCutCollectStep();
            host.GoopBaselineCutCollectStep();
            Time.unscaledTime = 0.5f;
            host.GoopBaselineCutPrepareStep();
            host.GoopBaselineCutEncodeStep();
            host.GoopBaselineCutEncodeStep();
            GoopChunkWire chunk;
            GoopWireError error;
            List<GoopCellRecord> cells;
            Check(host.goopCutStage == GoopCutStageFinalize && host.goopCutOpCut == 2
                && host.goopCutSnapshotTick == 25u && host.goopCutTotalCells == 1
                && host.goopCutDatagrams.Count == 1
                && GoopWire.ValidateChunk(host.goopCutDatagrams[0], ProtocolRevision, 8, 1,
                    out chunk, out cells, out error)
                && cells[0].stateFlags == GoopCellFlags.EmptySlot && cells[1].remainingLife == ushort.MaxValue,
                "baseline-recollected-cut-covers-clear-without-restoring-fire");
        }

        private static void SampleFirstManager(Plugin host, uint id)
        {
            host.goopCutId = id;
            host.goopCutFloor = GoopTransferFloor;
            host.goopCutDefFingerprint = host.GoopDefinitionTableFingerprint();
            host.goopCutStage = GoopCutStageCollect;
            host.BeginGoopCutStaging();
            host.GoopBaselineCutCollectStep(); // keys
            host.GoopBaselineCutCollectStep(); // cells
        }

        private static void FinishRetriedCut(Plugin host)
        {
            for (int i = 0; i < 10 && host.goopCutStage == GoopCutStageCollect; i++)
                host.GoopBaselineCutCollectStep();
            if (host.goopCutStage == GoopCutStagePrepare) host.GoopBaselineCutPrepareStep();
            for (int i = 0; i < 32 && host.goopCutStage == GoopCutStageEncode; i++)
                host.GoopBaselineCutEncodeStep();
        }

        private static void BaselineManagerReplacementBeforePin()
        {
            Plugin host = Host();
            var a = DeadlyDeadlyGoopManager.Current;
            Place(a, 0, 0, 10f);
            SampleFirstManager(host, 12);
            host.GoopBaselineCutCollectStep(); // prepare

            // The floor, count and definition fingerprint cannot distinguish A from B.
            StaticReferenceManager.AllGoops.Remove(a);
            var b = new DeadlyDeadlyGoopManager { goopDefinition = a.goopDefinition };
            DeadlyDeadlyGoopManager.Current = b;
            var ice = Place(b, 1, 0, 10f);
            b.FreezeGoopCircle(new Vector2(1f, 0f), 1f);
            Check(StaticReferenceManager.AllGoops.Count == host.goopCutAllGoops
                && ReferenceEquals(host.goopCutManagers[0], a) && ice.IsFrozen
                && host.goopJournal.Count == 1 && host.goopJournal[0].op == GoopWire.OpFreezeCircle
                && host.goopCutManagerRevision.ContainsKey(b) && !host.goopCutManagerRevision.ContainsKey(a),
                "replacement-only-b-publishes-after-sampling-a");
            host.GoopBaselineCutPrepareStep();
            Check(host.goopCutStage == GoopCutStageCollect && host.goopCutOpCut == 0
                && host.goopCutTotalCells == 0 && ReferenceEquals(host.goopCutManagers[0], b),
                "replacement-restarts-with-live-b-before-pin");
            FinishRetriedCut(host);
            GoopChunkWire chunk;
            GoopWireError error;
            List<GoopCellRecord> cells;
            Check(host.goopCutStage == GoopCutStageFinalize && host.goopCutOpCut == 1
                && host.goopCutTotalCells == 1 && host.goopCutDatagrams.Count == 1
                && GoopWire.ValidateChunk(host.goopCutDatagrams[0], ProtocolRevision, 12, 1,
                    out chunk, out cells, out error)
                && cells[0].stateFlags == GoopCellFlags.EmptySlot
                && (cells[1].stateFlags & GoopCellFlags.Frozen) != 0 && cells[1].freezeTimer == 500,
                "replacement-covered-cut-contains-only-frozen-b");
        }

        private static void BaselineDirectFreezeRefreshBeforePin()
        {
            Plugin host = Host();
            var manager = DeadlyDeadlyGoopManager.Current;
            manager.goopDefinition.freezeLifespan = 4f;
            var ice = Place(manager, 0, 0, 10f);
            ice.IsFrozen = true;
            ice.remainingFreezeTimer = 0.5f;
            SampleFirstManager(host, 13);
            host.GoopBaselineCutCollectStep(); // prepare
            Check(host.goopCutManagerCells[0][0].wire.freezeTimer == 25, "direct-freeze-sampled-half-second");

            manager.FreezeCell(ice.goopPosition);
            ulong revision;
            Check(ice.IsFrozen && ice.remainingFreezeTimer == 4f && host.goopJournal.Count == 1
                && host.goopJournal[0].op == GoopWire.OpFreezeCircle && host.goopJournal[0].lifespanSeconds == 4f
                && host.goopCutManagerRevision.TryGetValue(manager, out revision) && revision == 1,
                "direct-freeze-refresh-publishes-and-invalidates-once");
            manager.FreezeCell(ice.goopPosition);
            Check(host.goopJournal.Count == 1 && host.goopCutManagerRevision.TryGetValue(manager, out revision)
                && revision == 1, "direct-freeze-full-timer-is-no-op");
            host.GoopBaselineCutPrepareStep();
            Check(host.goopCutStage == GoopCutStageCollect && host.goopCutOpCut == 0
                && host.goopCutTotalCells == 0, "direct-freeze-rejects-stale-sample-before-pin");
            FinishRetriedCut(host);
            GoopChunkWire chunk;
            GoopWireError error;
            List<GoopCellRecord> cells;
            Check(host.goopCutStage == GoopCutStageFinalize && host.goopCutOpCut == 1
                && host.goopCutDatagrams.Count == 1
                && GoopWire.ValidateChunk(host.goopCutDatagrams[0], ProtocolRevision, 13, 1,
                    out chunk, out cells, out error)
                && (cells[0].stateFlags & GoopCellFlags.Frozen) != 0 && cells[0].freezeTimer == 200,
                "direct-freeze-covered-cut-contains-four-seconds");
        }

        private static void BaselineDisplacementBeforePin()
        {
            DeadlyDeadlyGoopManager a;
            GoopCell oil;
            Plugin host = OilFixture(true, out a, out oil);
            var b = new DeadlyDeadlyGoopManager();
            ushort other = host.GoopDefinitionIndexFor(b.goopDefinition);
            Place(b, 1, 0, 10f); // already present in the original manager set
            IntVector2 p = oil.goopPosition;
            a.IgniteCell(p);
            SampleFirstManager(host, 9);
            Check(host.goopCutManagerIndex == 1 && host.goopCutManagers[1] == b
                && (host.goopCutManagerCells[0][0].wire.stateFlags & GoopCellFlags.OnFire) != 0,
                "displacement-sampled-burning-a-before-b");

            b.AddGoopPoints(new List<Vector2> { p.ToVector2() }, 1f, Vector2.zero, 0f);
            b.RemoveGoopedPosition(p);
            Check(!a.cells.ContainsKey(p) && !b.cells.ContainsKey(p) && host.goopCellRmReadd == 1
                && host.goopJournal.Count == 3 && host.goopJournal[1].op == GoopWire.OpAddCell
                && host.goopJournal[2].op == GoopWire.OpRemoveCell
                && host.goopJournal[1].definitionIndex == other && host.goopJournal[2].definitionIndex == other,
                "displacement-only-b-publishes-add-and-remove");
            host.GoopBaselineCutCollectStep(); // B's keys already cover both IDs
            host.GoopBaselineCutCollectStep();
            host.GoopBaselineCutCollectStep();
            host.GoopBaselineCutPrepareStep();
            Check(host.goopCutStage == GoopCutStageCollect && host.goopCutOpCut == 0
                && host.goopCutManagerCells[0].Count == 0, "displacement-rejects-stale-a-before-pin");
            FinishRetriedCut(host);
            GoopChunkWire chunk;
            GoopWireError error;
            List<GoopCellRecord> cells;
            Check(host.goopCutStage == GoopCutStageFinalize && host.goopCutOpCut == 3
                && host.goopCutTotalCells == 1 && host.goopCutDatagrams.Count == 1
                && GoopWire.ValidateChunk(host.goopCutDatagrams[0], ProtocolRevision, 9, 2,
                    out chunk, out cells, out error)
                && cells[0].stateFlags == GoopCellFlags.EmptySlot && cells[1].definitionIndex == other,
                "displacement-covered-cut-contains-only-b-neighbor");
        }

        private static void BaselineResumedFloodBeforePin()
        {
            Plugin host = Host();
            var manager = DeadlyDeadlyGoopManager.Current;
            var chain = FloodPath(manager, 202);
            manager.ElectrifyGoopCircle(Vector2.zero, 1f);
            SampleFirstManager(host, 10);
            host.GoopBaselineCutCollectStep(); // prepare
            IntVector2 p = chain[201].goopPosition;
            int slot = host.goopCutManagerPositions[0].IndexOf(p);
            var pending = GameManager.Instance.Dungeon.pending;
            Check(pending.Count == 1 && slot >= 0 && !chain[201].IsElectrified
                && host.goopCutManagerCells[0][slot].wire.electrifiedTime == 0,
                "host-flood-sampled-uncharged-201");
            Time.unscaledTime += 0.25f;
            Check(!pending[0].MoveNext() && chain[201].remainingElectrifiedTime == 2f
                && host.goopJournal.Count == 1 && host.goopJournal[0].op == GoopWire.OpElectrifyCircle,
                "host-flood-resume-writes-without-another-id");
            host.GoopBaselineCutPrepareStep();
            Check(host.goopCutStage == GoopCutStageCollect && host.goopCutOpCut == 0
                && host.goopCutManagerCells[0].Count == 0, "host-flood-rejects-pre-resume-sample");
            FinishRetriedCut(host);
            bool charged = false;
            foreach (byte[] datagram in host.goopCutDatagrams)
            {
                GoopChunkWire chunk;
                GoopWireError error;
                List<GoopCellRecord> cells;
                if (!GoopWire.ValidateChunk(datagram, ProtocolRevision, 10, 1, out chunk, out cells, out error)
                    || chunk.chunkX != (p.x >> 4) || chunk.chunkY != 0) continue;
                GoopCellRecord cell = cells[p.x & 15];
                charged = (cell.stateFlags & GoopCellFlags.Electrified) != 0 && cell.electrifiedTime == 100;
            }
            Check(host.goopCutStage == GoopCutStageFinalize && host.goopCutOpCut == 1
                && host.goopCutTotalCells == chain.Length && charged, "host-flood-cut-covers-full-resumed-charge");
        }

        private static void BaselineWaitsForSuspendedFlood()
        {
            Plugin host = Host();
            var manager = DeadlyDeadlyGoopManager.Current;
            FloodPath(manager, 403);
            manager.ElectrifyGoopCircle(Vector2.zero, 1f);
            IEnumerator flood = GameManager.Instance.Dungeon.pending[0];
            SampleFirstManager(host, 11);
            host.GoopBaselineCutCollectStep();
            host.GoopBaselineCutPrepareStep();
            Check(host.goopCutStage == GoopCutStagePrepare && host.goopCutOpCut == 0,
                "host-flood-cannot-pin-at-first-yield");
            if (host.goopCutStage != GoopCutStagePrepare) return;
            Check(flood.MoveNext(), "host-flood-reaches-second-yield");
            host.GoopBaselineCutPrepareStep();
            Check(host.goopCutStage == GoopCutStagePrepare && host.goopCutOpCut == 0,
                "host-flood-cannot-pin-at-second-yield");
            ((IDisposable)flood).Dispose();
            host.GoopBaselineCutPrepareStep();
            FinishRetriedCut(host);
            Check(host.goopCutStage == GoopCutStageFinalize && host.goopCutOpCut == 1,
                "host-flood-disposal-releases-pin");
        }

        private static void PlainCircleDoesNotReviveFadedFire()
        {
            Plugin host = Host();
            var source = DeadlyDeadlyGoopManager.Current;
            source.goopDefinition.usesLifespan = false;
            source.goopDefinition.ignitionChangesLifetime = true;
            var key = Place(source, 0, 0, float.MaxValue).goopPosition;
            Time.unscaledTime = 0f;
            source.IgniteCell(key);
            Time.unscaledTime = 4.5f;
            source.NativeLifetimeStep(key, 4.5f);
            source.AddGoopCircle(Vector2.zero, 2f);
            byte[] packet = host.BuildGoopOps(host.goopJournal, 0, 2, 1, true);
            uint seq;
            GoopWireError error;
            List<GoopOpWire> parsed;
            Check(GoopWire.TryReadOps(packet, ProtocolRevision, 1, out seq, out parsed, out error)
                && parsed[0].remainingTicks == 26 && parsed[1].kind == GoopWire.OpCircle
                && parsed[1].Eternal && parsed[1].tick == 225, "plain-circle-eternal-on-wire");

            foreach (bool queued in new[] { false, true })
            {
                Plugin client = Host();
                client.hosting = false;
                var target = DeadlyDeadlyGoopManager.Current;
                target.goopDefinition.usesLifespan = false;
                target.goopDefinition.ignitionChangesLifetime = true;
                var oil = Place(target, 0, 0, float.MaxValue);
                var untracked = Place(target, 1, 0, target.goopDefinition.fadePeriod);
                untracked.IsOnFire = untracked.lifespanOverridden = true;
                Time.unscaledTime = 4.5f;
                if (queued)
                {
                    client.HandleGoopOps(packet);
                    client.DrainReceivedGoopOps();
                }
                else
                {
                    // Inspect the stale bit between writes, without a LateUpdate.
                    bool retry;
                    Check(client.ApplyGoopOp(parsed[0], true, out retry) && oil.IsOnFire
                        && oil.lifespanOverridden && oil.remainingLifespan == 0.52f,
                        "plain-circle-pre-add-fire-bit-still-set");
                    Check(client.ApplyGoopOp(parsed[1], true, out retry), "plain-circle-applies");
                }
                Check(client.GoopCut() == 2 && !oil.IsOnFire && oil.lifespanOverridden == source.cells[key].lifespanOverridden
                    && oil.remainingLifespan == float.MaxValue && !client.goopCellBurns.ContainsKey(key),
                    "plain-circle-cannot-revive-stale-fire-" + queued);
                Check(!untracked.IsOnFire && untracked.lifespanOverridden && untracked.remainingLifespan == float.MaxValue,
                    "plain-circle-clears-untracked-fire-at-fade-" + queued);
                target.NativeLifetimeStep(key, 5.1f);
                Check(target.cells.ContainsKey(key) && !oil.IsOnFire, "plain-circle-oil-stays-eternal-" + queued);
            }
        }

        private static void BurnClockCases()
        {
            Plugin client = Host();
            client.hosting = false;
            client.goopClock.Reset();
            Time.frameCount += 600;
            Check(client.goopHostTick == 0, "paused-frames-do-not-age-burn-clock");
            Time.unscaledTime += 2.5f;
            Check(client.goopHostTick == 125, "scaled-clock-catches-up-without-frame-steps");
            client.goopClock.Observe(uint.MaxValue, uint.MaxValue - 4u);
            Time.unscaledTime += 0.1f;
            Check(client.goopHostTick == 0, "host-clock-wrap");
            client.goopClock.Observe(0, 12);
            client.goopClock.Observe(uint.MaxValue, 999);
            Check(client.goopHostTick == 12, "older-replay-does-not-rewind-clock");
            var target = DeadlyDeadlyGoopManager.Current;
            var burn = GoopTransformTiming.Burn.FromLife(target, 1, uint.MaxValue - 99u, 5f);
            Check(burn.burnFadeTick == 100 && burn.BurningAt(99) && !burn.BurningAt(100),
                "wrapped-host-fade-is-exclusive");
            var tail = GoopTransformTiming.Burn.FromLife(target, 1, 3u, 0.8f, false);
            Check(tail.burnFadeTick == uint.MaxValue - 6u && !tail.BurningAt(3u), "wrapped-signed-fade-offset");
            AssertNear(tail.LifeAt(3u), 0.8f, "wrapped-fade-expiry");

            // A wire-rounded 1.02s looks locally active at the exact host deadline.
            target.goopDefinition.usesLifespan = false;
            target.goopDefinition.ignitionChangesLifetime = true;
            var oil = Place(target, 0, 0, float.MaxValue);
            bool retry;
            Check(client.ApplyGoopOp(Transform(GoopWire.OpIgniteCell, 1, 51, 0), true, out retry)
                && oil.remainingLifespan > target.goopDefinition.fadePeriod
                && client.ApplyGoopOp(Transform(GoopWire.OpCircle, 2, GoopWire.EternalRemainingTicks, 200), true, out retry)
                && !oil.IsOnFire && oil.lifespanOverridden, "plain-circle-host-deadline-wins-over-local-clock");
            Check(client.ApplyGoopOp(Transform(GoopWire.OpIgniteCell, 3, 251, 205), true, out retry)
                && oil.IsOnFire && oil.lifespanOverridden && oil.remainingLifespan == 5f
                && client.goopCellBurns[oil.goopPosition].burnFadeTick == 405u, "extinguished-oil-reignites");
            // With no local lifetime step, rebasing the minimum would extend this burn.
            Check(client.ApplyGoopOp(Transform(GoopWire.OpIgniteCircle, 4, 251, 255), true, out retry)
                && client.goopCellBurns[oil.goopPosition].burnOpId == 4
                && client.goopCellBurns[oil.goopPosition].burnFadeTick == 405u
                && oil.remainingLifespan == 4f, "overlap-cannot-extend-reignition");
        }

        private static void BurnDeadlineEdges()
        {
            // Replay at 4.5: the ignition still writes 0.52s (the upper wire
            // bound). Test one tick before fade, equality and one tick after.
            foreach (uint ticks in new uint[] { 225, 226, 227 })
            {
                Plugin client = Host();
                client.hosting = false;
                var target = DeadlyDeadlyGoopManager.Current;
                target.goopDefinition.usesLifespan = false;
                target.goopDefinition.ignitionChangesLifetime = true;
                var oil = Place(target, 0, 0, float.MaxValue);
                bool retry;
                Time.unscaledTime = 4.5f;
                Check(client.ApplyGoopOp(Transform(GoopWire.OpIgniteCell, 1, 26), true, out retry)
                    && client.ApplyGoopOp(Transform(GoopWire.OpCircle, 2, ticks, ticks - 26u), true, out retry)
                    && oil.IsOnFire == (ticks < 226)
                    && client.goopCellBurns.ContainsKey(oil.goopPosition) == oil.IsOnFire,
                    "shared-circle-strict-fade-boundary-" + ticks);
            }

            Plugin receiver = Host();
            receiver.hosting = false;
            var m = DeadlyDeadlyGoopManager.Current;
            m.goopDefinition.usesLifespan = false;
            m.goopDefinition.ignitionChangesLifetime = true;
            var shortOil = Place(m, 0, 0, 1.25f);
            var longOil = Place(m, 1, 0, float.MaxValue);
            bool repairable;
            Time.unscaledTime = 0f;
            Check(receiver.ApplyGoopOp(Transform(GoopWire.OpIgniteCircle, 1, 251), false, out repairable),
                "one-ignition-different-native-minima");
            Time.unscaledTime = 0.5f;
            m.NativeLifetimeStep(shortOil.goopPosition, 0.5f);
            m.NativeLifetimeStep(longOil.goopPosition, 0.5f);
            Check(receiver.ApplyGoopOp(Transform(GoopWire.OpCircle, 4, 251, 25), true, out repairable)
                && !shortOil.IsOnFire && shortOil.remainingLifespan == float.MaxValue
                && longOil.IsOnFire && longOil.remainingLifespan == 5f, "per-cell-native-minimum-deadlines");
            Time.unscaledTime += 2f;
            m.NativeLifetimeStep(longOil.goopPosition, 2f);
            var oldIgnite = Transform(GoopWire.OpIgniteCell, 2, 0);
            oldIgnite.ax = 1f;
            Check(receiver.ApplyGoopOp(Transform(GoopWire.OpCircle, 3, 251), true, out repairable)
                && receiver.ApplyGoopOp(oldIgnite, true, out repairable) && longOil.remainingLifespan == 3f
                && receiver.goopCellBurns[longOil.goopPosition].burnOpId == 4, "older-add-and-ignite-cannot-reset-clock");
        }

        private static void BurnOwnershipCases()
        {
            foreach (string barrier in new[] { "remove", "force-clear", "new-oil", "baseline", "clear-level", "other-manager" })
            {
                Plugin client = Host();
                client.hosting = false;
                var target = DeadlyDeadlyGoopManager.Current;
                target.goopDefinition.usesLifespan = false;
                target.goopDefinition.ignitionChangesLifetime = true;
                var key = Place(target, 0, 0, float.MaxValue).goopPosition;
                bool retry;
                Check(client.ApplyGoopOp(Transform(GoopWire.OpIgniteCell, 1, 0), true, out retry), "burn-before-" + barrier);
                target.NativeLifetimeStep(key, 0.02f);
                var area = WireOp(GoopWire.OpCircle, 0f, 0f, 2f, 101u, 0);
                area.opId = 3;
                if (barrier == "baseline") client.PublishGoopBaselineCut(2);
                else if (barrier == "clear-level") GoopClearBurnsPrefix();
                else if (barrier == "other-manager")
                {
                    target = DeadlyDeadlyGoopManager.Current = new DeadlyDeadlyGoopManager();
                    target.goopDefinition.usesLifespan = false;
                    target.goopDefinition.ignitionChangesLifetime = true;
                    area.definitionIndex = client.GoopDefinitionIndexFor(target.goopDefinition);
                    area.opId = 2;
                }
                else
                {
                    byte kind = barrier == "remove" ? GoopWire.OpRemoveCell :
                        barrier == "force-clear" ? GoopWire.OpForceClearCell : GoopWire.OpAddCell;
                    var replacement = WireOp(kind, 0f, 0f, 0f, GoopWire.EternalRemainingTicks, 0);
                    replacement.opId = 2;
                    Check(client.ApplyGoopOp(replacement, true, out retry) && client.goopCellBurns.Count == 0,
                        "burn-superseded-by-" + barrier);
                    if (barrier == "new-oil")
                        Check(!target.cells[key].lifespanOverridden, "new-plain-oil-has-no-refresh-override");
                }
                Check(client.ApplyGoopOp(area, true, out retry) && !target.cells[key].IsOnFire
                    && target.cells[key].remainingLifespan == float.MaxValue, "no-inherited-burn-after-" + barrier);
                var fresh = Transform(GoopWire.OpIgniteCell, area.opId + 1, 251, 205);
                fresh.definitionIndex = area.definitionIndex;
                Check(client.ApplyGoopOp(fresh, true, out retry) && target.cells[key].IsOnFire
                    && target.cells[key].remainingLifespan == 5f && client.goopCellBurns[key].burnFadeTick == 405u,
                    "fresh-oil-reignites-after-" + barrier);
            }
        }

        private static void BurningRefreshCases()
        {
            foreach (byte kind in new[] { GoopWire.OpAddCell, GoopWire.OpCircle, GoopWire.OpLine,
                GoopWire.OpRect, GoopWire.OpRing })
            {
                bool area = kind != GoopWire.OpAddCell;
                Plugin host = Host();
                var m = DeadlyDeadlyGoopManager.Current;
                m.goopDefinition.usesLifespan = false;
                m.goopDefinition.ignitionChangesLifetime = true;
                var oil = Place(m, 0, 0, float.MaxValue);
                var key = oil.goopPosition;
                Time.unscaledTime = 0f;
                m.IgniteCell(key);
                Time.unscaledTime = 3f;
                m.NativeLifetimeStep(key, 3f);
                if (kind == GoopWire.OpCircle) m.AddGoopCircle(Vector2.zero, 2f);
                else if (kind == GoopWire.OpLine) m.AddGoopLine(Vector2.zero, new Vector2(1f, 0f), 1f);
                else if (kind == GoopWire.OpRect) m.AddGoopRect(Vector2.zero, new Vector2(2f, 1f));
                else if (kind == GoopWire.OpRing) m.AddGoopRing(new Vector2(-1f, 0f), 1f, 2.5f);
                else m.AddGoopPoints(new List<Vector2> { Vector2.zero }, 1f, Vector2.zero, 0f);
                AssertNear(oil.remainingLifespan, 5f, "native-burning-reset-" + kind);
                Time.unscaledTime = 4.5f;
                m.NativeLifetimeStep(key, 1.5f);
                AssertNear(oil.remainingLifespan, 3.5f, "host-burn-at-four-and-a-half-" + kind);
                byte[] fadingPacket = host.BuildGoopOps(host.goopJournal, 0, 2, 1, true);
                Time.unscaledTime = 6f;
                m.NativeLifetimeStep(key, 1.5f);
                Check(oil.IsOnFire && host.goopJournal.Count == 2, "burning-refresh-captured-" + kind);
                AssertNear(oil.remainingLifespan, 2f, "host-burn-at-six-" + kind);
                byte[] packet = host.BuildGoopOps(host.goopJournal, 0, 2, 1, true);
                uint seq;
                GoopWireError error;
                List<GoopOpWire> parsed;
                Check(GoopWire.TryReadOps(fadingPacket, ProtocolRevision, 1, out seq, out parsed, out error)
                    && parsed.Count == 2 && parsed[0].remainingTicks == 26u && parsed[1].remainingTicks == 176u,
                    "positive-fade-refresh-wire-" + kind);
                CrossDrainBurnRefresh(parsed[0], parsed[1], 4.5f);
                Check(GoopWire.TryReadOps(packet, ProtocolRevision, 1, out seq, out parsed, out error)
                    && packet.Length == GoopWire.OpsHeaderSize + 2 * 44 && parsed.Count == 2
                    && parsed[0].kind == GoopWire.OpIgniteCell && parsed[0].remainingTicks == 0
                    && parsed[1].kind == kind && !parsed[1].Eternal, "burn-refresh-wire-" + kind);
                CrossDrainBurnRefresh(parsed[0], parsed[1], 6f);
                MissingIgnitionBurnRefresh(parsed[0], parsed[1]);
                Plugin client = Host();
                client.hosting = false;
                Time.unscaledTime = 6f;
                var target = DeadlyDeadlyGoopManager.Current;
                target.goopDefinition.usesLifespan = false;
                target.goopDefinition.ignitionChangesLifetime = true;
                var replayed = Place(target, 0, 0, float.MaxValue);
                bool retry;
                Check(client.ApplyGoopOp(parsed[0], true, out retry) && replayed.IsOnFire
                    && replayed.remainingLifespan == 0f, "spent-burn-retained-until-late-update-" + kind);
                Check(client.ApplyGoopOp(parsed[1], true, out retry) && replayed.IsOnFire && replayed.lifespanOverridden,
                    "refresh-keeps-burning-" + kind);
                AssertNear(replayed.remainingLifespan, oil.remainingLifespan, "host-vs-client-burn-at-six-" + kind);
                Time.unscaledTime += 1.1f;
                target.NativeLifetimeStep(key, 1.1f);
                Check(!replayed.IsOnFire, "refreshed-oil-fades-naturally-" + kind);
                Time.unscaledTime += 1f;
                target.NativeLifetimeStep(key, 1f);
                Check(!target.cells.ContainsKey(key), "refreshed-oil-expires-" + kind);

                // A timer on an area is not permission to ignite its unlit cells.
                // A timed AddCell, by contrast, names a known burn even after removal.
                var delayed = parsed[1];
                // At 8.1 a fresh area with 0.5s dwell was authored at 7.6,
                // after this cell faded at 7. Reusing the old area clock would
                // instead describe a legitimately lost pre-fade refresh.
                if (area)
                {
                    delayed.remainingTicks = 251u;
                    delayed.tick = 380u;
                }
                delayed.opId = 3;
                Check(client.ApplyGoopOp(delayed, true, out retry, 0.5f), "delayed-oil-add-" + kind);
                var recreated = target.cells[key];
                if (area)
                    Check(!recreated.IsOnFire && recreated.remainingLifespan == float.MaxValue,
                        "mixed-area-does-not-ignite-new-oil");
                else
                {
                    Check(recreated.IsOnFire && recreated.lifespanOverridden, "single-burn-survives-between-packet-removal");
                    AssertNear(recreated.remainingLifespan, 1.5f, "single-burn-includes-queue-dwell");
                }

                // At t=9 the refreshed burn has itself expired. The shape must
                // still run (unlit oil is eternal), but must not restart the burn.
                Time.unscaledTime = 9f;
                packet = host.BuildGoopOps(host.goopJournal, 1, 1, 2, true);
                Check(GoopWire.TryReadOps(packet, ProtocolRevision, 1, out seq, out parsed, out error)
                    && parsed[0].remainingTicks == 1u, "spent-oil-not-whole-shape-settle-" + kind);
                var spent = parsed[0];
                spent.opId = 4;
                recreated.IsOnFire = recreated.lifespanOverridden = true;
                recreated.remainingLifespan = 0.5f;
                Check(client.ApplyGoopOp(spent, true, out retry) && recreated.remainingLifespan == 0f,
                    "expired-refresh-cannot-restart-burn-" + kind);
                target.NativeLifetimeStep(key, 0.02f);
                Check(!target.cells.ContainsKey(key), "expired-refresh-removed-" + kind);
            }
        }

        private static void IgniteCases()
        {
            Plugin client = Host();
            client.hosting = false;
            var m = DeadlyDeadlyGoopManager.Current;
            var def = m.goopDefinition;
            def.usesLifespan = false;
            def.ignitionChangesLifetime = true;
            var oil = Place(m, 0, 0, float.MaxValue);
            oil.eternal = true;
            var corner = Place(m, -2, -2, 8f);
            bool retry;
            Check(client.ApplyGoopOp(Transform(GoopWire.OpIgniteCircle, 1, 150), true, out retry, 0.5f),
                "ignite-circle");
            Check(oil.IsOnFire && oil.lifespanOverridden && IsFiniteGoopCell(oil),
                "originally-eternal-oil-now-finite");
            AssertNear(oil.remainingLifespan, 2.5f, "overridden-oil-aged");
            AssertNear(corner.remainingLifespan, 2.5f, "square-ignite-corner-outside-disc");
            var cell = Transform(GoopWire.OpIgniteCell, 2, 50);
            Check(client.ApplyGoopOp(cell, false, out retry) && oil.IsOnFire
                && client.goopCellInjectedIgniteVerified == 1, "fire-at-fade-equality-is-verified");
            AssertNear(oil.remainingLifespan, def.fadePeriod, "fade-boundary");
            oil.remainingLifespan = 0.4f;
            oil.remainingFireTimer = 1f;
            cell.opId = 3;
            cell.remainingTicks = 200;
            Check(client.ApplyGoopOp(cell, true, out retry) && oil.IsOnFire
                && client.goopCellInjectedIgniteVerified == 1, "shorter-native-min-not-verified-as-active");
            AssertNear(oil.remainingLifespan, 0.4f, "preserve-shorter-lifetime");
            m.NativeLifetimeStep(oil.goopPosition, 0.02f);
            Check(!oil.IsOnFire, "late-update-extinguishes-fading-oil");
            var end = Place(m, 5, 0, float.MaxValue);
            Check(client.ApplyGoopOp(Transform(GoopWire.OpIgniteLine, 4, 40), false, out retry)
                && end.IsOnFire, "ignite-line-below-fade-awaits-late-update");
            AssertNear(end.remainingLifespan, 0.8f, "ignite-line-final-square");
            m.NativeLifetimeStep(end.goopPosition, 0.02f);
            Check(!end.IsOnFire, "late-update-extinguishes-ignite-line");
            cell.opId = 6;
            client.goopUnresolvedOpIds.Add(5);
            Check(!client.ApplyGoopOp(cell, true, out retry, 5f) && retry
                && !client.IsGoopOpApplied(6), "spent-ignite-cell-waits-for-older-hole");
            client.goopUnresolvedOpIds.Clear();
            client.goopSnapshotRequired = true;
            Check(!client.ApplyGoopOp(cell, false, out retry) && retry, "ignite-cell-waits-for-baseline");
            client.goopSnapshotRequired = false;
            Check(client.ApplyGoopOp(cell, true, out retry, 5f) && oil.remainingLifespan == 0f,
                "dwell-expired-ignite-still-consumes-oil");
            m.NativeLifetimeStep(oil.goopPosition, 0.02f);
            Check(!m.cells.ContainsKey(oil.goopPosition), "dwell-expired-oil-removed-by-late-update");
            def.ignitionChangesLifetime = false;
            var permanent = Place(m, 8, 8, float.MaxValue);
            Check(GoopTransformLifespanSeconds(GoopWire.OpIgniteCell, def) == float.MaxValue
                && GoopTransformLifespanSeconds(GoopWire.OpIgniteCircle, def) == float.MaxValue,
                "unchanged-ignition-host-eternal");
            cell = WireOp(GoopWire.OpIgniteCell, 8f, 8f, 0f, GoopWire.EternalRemainingTicks, 0);
            cell.opId = 7;
            Check(client.ApplyGoopOp(cell, true, out retry, 20f) && permanent.IsOnFire
                && !permanent.lifespanOverridden && permanent.remainingLifespan == float.MaxValue,
                "non-lifetime-changing-ignite-native-only");
        }
#endif

        private static void ApplyCases()
        {
            EtgMultiplayerPlugin plugin = Host();
            DeadlyDeadlyGoopManager m = DeadlyDeadlyGoopManager.Current;
            m.AddGoopedPosition(new IntVector2(4, 4), 1f, false, -1, -1);
            m.cells[new IntVector2(4, 4)].IsOnFire = false;
            bool repairable;
            GoopOpWire ignite = WireOp(GoopWire.OpIgniteCell, 4f, 4f, 0f, GoopWire.EternalRemainingTicks, 0);
            plugin.goopUnresolvedOpIds.Add(1UL);
            ignite.opId = 2;
            Check(!plugin.ApplyGoopOp(ignite, true, out repairable) && repairable
                && !plugin.IsGoopOpApplied(2) && !m.cells[new IntVector2(4, 4)].IsOnFire,
                "apply-ignite-cell-waits-for-older-hole");
            plugin.goopUnresolvedOpIds.Clear();
            ignite.opId = 1;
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
