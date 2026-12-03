using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Mono.Cecil;
using UnityEngine;

// Static candidate for issue #9 / I17: replay timing and the cross-process frame stamp.
//
// The product members compiled here are the *unmodified* capture chain extracted from
// src/EtgMultiplayerGoop.cs by tools/extract_product_members.ps1 (GoopPublishAllowed, GoopRecord,
// the five primitive postfixes and the six transformation postfixes).  Everything under
// "native boundary model" is a stand-in for a Unity/native entry point whose real body cannot run
// off-line; every one of those models cites the shipping IL offsets it reproduces, and the suite
// re-checks the shape of that IL with Cecil in the same run (cases `native-*`), so the model is
// audited instead of asserted.
//
// This suite CHARACTERISES the current behaviour: it passes while the mechanisms below are the
// mechanisms actually in the product.  A check whose name ends in `-current` is expected to flip
// when a fix lands, and the accompanying document names which ones.
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator *(Vector2 a, float s) { return new Vector2(a.x * s, a.y * s); }
        public static Vector2 operator /(Vector2 a, float s) { return new Vector2(a.x / s, a.y / s); }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static float Distance(Vector2 a, Vector2 b)
        {
            float dx = a.x - b.x, dy = a.y - b.y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }
        public Vector2 normalized
        {
            get
            {
                float length = (float)Math.Sqrt(x * x + y * y);
                return length <= 0f ? new Vector2(0f, 0f) : new Vector2(x / length, y / length);
            }
        }
    }
    public static class Mathf
    {
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    }
    // #254: the per-cell capture members take the native IntVector2 argument; this is the same
    // two-int struct the shipping manager keys m_goopedCells by.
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
        public static float deltaTime = 0.02f;
        public static int frameCount;
    }
    // The only source of the fire refill duration in the shipping IL: LateUpdate calls
    // UnityEngine.Random::Range(1f, 1.5f) (IL_07A1-07B0) and stores `value - 0.125` into
    // remainingFireTimer (IL_0A2E-0A38).  Each peer owns its own stream, which is the point.
    public static class Random
    {
        public static float[] Draws = new float[] { 0.2f, 0.8f };
        private static int cursor;
        public static void Reset() { cursor = 0; }
        public static float Range(float min, float max)
        {
            float unit = Draws[cursor % Draws.Length];
            cursor++;
            return min + (max - min) * unit;
        }
        // IL_025E / IL_06BA: the native code also reads `UnityEngine.Random.value` (creation
        // splashes and the neighbour spread roll), so the model needs the same cursor-backed value.
        public static float Value
        {
            get { float unit = Draws[cursor % Draws.Length]; cursor++; return unit; }
        }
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
    // Read by the cell entries whose IL is modelled below.
    public bool CanBeIgnited = true, CanBeFrozen = true, CanBeElectrified = true;
    public bool ignitionChangesLifetime;
    public float ignitedLifetime = 2f;
    public float freezeLifespan = 3f;
    public float electrifiedTime = 4f;
    // IL_0678-068A: the LateUpdate fire block compares `totalOnFireTime` against this before it
    // spreads fire to neighbours; IL_021D-021E: every creation asks GetLifespan(radiusFraction).
    public float igniteSpreadTime = 2f;
    public float GetLifespan(float radiusFraction)
    {
        return (lifespan + fadePeriod) * (radiusFraction > 0f ? radiusFraction : 1f);
    }
}

public struct GoopCellKey
{
    public int x, y;
    public GoopCellKey(int x, int y) { this.x = x; this.y = y; }
}

// One native cell.  Field set and semantics come from the shipping GoopPositionData and from the
// entries that write it (IgniteCell / FreezeCell / ElectrifyCell / LateUpdate / AddGoopedPosition).
public class GoopCell : DeadlyDeadlyGoopManager.GoopPositionData
{
    public int x, y;
    public int frameGooped;
    public bool IsOnFire, IsElectrified, IsFrozen, HasPlayedFireIntro, eternal;
    public float remainingFireTimer;
    public float totalOnFireTime;
    public float remainingFreezeTimer;
    public float remainingElectrifiedTime;
    public float remainingElecTimer;
}

// ---------------------------------------------------------------------------
// native boundary model
// ---------------------------------------------------------------------------
// Signatures mirror the shipping ones exactly, and each body reproduces the decision procedure of
// the IL named in its comment.  The suite's `native-*` cases re-read that IL from the game assembly
// and print the offsets, so a model that drifted from the assembly is visible in the same result.
public class DeadlyDeadlyGoopManager
{
    public class GoopPositionData : GoopObservedAddFixtureCell { }

    public const float GOOP_GRID_SIZE = 1f;
    public int GetInstanceID() { return 1; }
    public static DeadlyDeadlyGoopManager Current;
    public GoopDefinition goopDefinition = new GoopDefinition();
    public readonly Dictionary<GoopCellKey, GoopCell> cells = new Dictionary<GoopCellKey, GoopCell>();
    // How many times the native circle entry ran.  A line entry runs it once per step, so this is
    // the number the capture side has to be compared against.
    public int CircleCalls;
    public int LineCalls;
    // IL_0705-0711: the LateUpdate fire refill is inside `m_fireSystem != null`; a manager whose
    // fire system was never created never refreshes a burning cell.  Modelled as a switch because
    // the null-ness is a per-instance runtime fact this suite cannot prove from metadata.
    public bool HasFireSystem = true;
    // Native decision counters, so a check can tell "refused by the frame guard" from "replaced"
    // and from "created" instead of inferring it from the cell map.
    public int StampRefusals, EternalRefusals, Replacements, Creations, SpreadIgnitions;
    public float LastIntroDraw, LastOutroDraw;
    public readonly List<GoopCellKey> IgnitedCells = new List<GoopCellKey>();

    public sealed class NativeCall
    {
        public string entry;
        public float ax, ay, bx, by, cx;
        public int sourceId;
        public bool suppressSplashes;
        public int sourceFrameCount;
    }
    public readonly List<NativeCall> Calls = new List<NativeCall>();
    public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(GoopDefinition d) { return Current; }

    private void Enter(string entry, int sourceId, bool suppressSplashes, int sourceFrameCount,
        float ax, float ay, float bx, float by, float cx)
    {
        NativeCall call = new NativeCall();
        call.entry = entry; call.sourceId = sourceId; call.suppressSplashes = suppressSplashes;
        call.sourceFrameCount = sourceFrameCount;
        call.ax = ax; call.ay = ay; call.bx = bx; call.by = by; call.cx = cx;
        Calls.Add(call);
    }

    public GoopCell Cell(int x, int y)
    {
        GoopCellKey key = new GoopCellKey(x, y);
        GoopCell cell;
        if (!cells.TryGetValue(key, out cell))
        {
            cell = new GoopCell();
            cell.x = x;
            cell.y = y;
            cell.remainingLifespan = goopDefinition.lifespan + goopDefinition.fadePeriod;
            cells.Add(key, cell);
        }
        return cell;
    }

    // IL_0000-000F: `if (GameManager.Instance.IsLoadingLevel) return;` runs before every other
    // decision in AddGoopedPosition, so nothing below may be observed while the level loads.
    // IL_01A6-01BA: `frame = sourceFrameCount == -1 ? Time.frameCount : sourceFrameCount`.
    // IL_01DD-01EB: an existing cell is *continued* only while `frameGooped <= frame`; the branch is
    //   `ble IL_01EC`, so a strictly greater stamp returns (`ret` at IL_01EB) - equality continues.
    // IL_01EC-01F8: an `eternal` existing cell also returns (`ret` at IL_01F8).
    // IL_0208-020B: otherwise the old data is dropped (`RemoveGoopedPosition`) and IL_0210-0249
    //   builds a *fresh* GoopPositionData, so re-adding resets the transform state on that cell and
    //   re-stamps `frameGooped = frame` plus `lastSourceID = sourceId`.
    public void AddGoopedPosition(GoopCellKey pos, float radiusFraction, bool suppressSplashes,
        int sourceId, int sourceFrameCount)
    {
        // #254: the per-cell add hook is driven exactly as Harmony drives it: prefix before the body,
        // postfix after it, with the native arguments.
        IntVector2 position = new IntVector2(pos.x, pos.y);
#if GOOP_OBSERVED_ADD
        EtgMultiplayer.EtgMultiplayerPlugin.GoopAddObservation state;
        EtgMultiplayer.EtgMultiplayerPlugin.GoopAddPositionPrefix(this, out state);
#elif GOOP_ADD_STATE
        bool state;
        EtgMultiplayer.EtgMultiplayerPlugin.GoopAddPositionPrefix(this, position, out state);
#else
        EtgMultiplayer.EtgMultiplayerPlugin.GoopAddPositionPrefix();
#endif
        try
        {
            Enter("AddGoopedPosition", sourceId, suppressSplashes, sourceFrameCount, pos.x, pos.y, radiusFraction, 0f, 0f);
            if (GameManager.Instance != null && GameManager.Instance.IsLoadingLevel) return;
            int frame = sourceFrameCount == -1 ? Time.frameCount : sourceFrameCount;
            GoopCell existing;
            if (cells.TryGetValue(pos, out existing))
            {
                if (existing.frameGooped > frame) { StampRefusals++; return; }
                if (existing.eternal) { EternalRefusals++; return; }
                bool wasOnFire = existing.IsOnFire;
                cells.Remove(pos);
                if (wasOnFire) { }
                Replacements++;
            }
            else Creations++;
            GoopCell cell = new GoopCell();
            cell.frameGooped = sourceFrameCount == -1 ? Time.frameCount : sourceFrameCount;
            cell.lastSourceID = sourceId;
            cell.remainingLifespan = goopDefinition.GetLifespan(radiusFraction);
            cells.Add(pos, cell);
#if GOOP_OBSERVED_ADD
            EtgMultiplayer.EtgMultiplayerPlugin.GoopObserveAddCreation();
#endif
        }
        finally
        {
#if GOOP_OBSERVED_ADD || GOOP_ADD_STATE
            EtgMultiplayer.EtgMultiplayerPlugin.GoopAddPositionPostfix(this, position, radiusFraction,
                suppressSplashes, sourceId, sourceFrameCount, state);
#else
            EtgMultiplayer.EtgMultiplayerPlugin.GoopAddPositionPostfix(this, position, radiusFraction,
                suppressSplashes, sourceId, sourceFrameCount);
#endif
        }
    }

    // IL: AddGoopCircle/AddGoopRing/AddGoopLine/AddGoopRect each call AddGoopedPosition once per
    // cell; the source arguments are forwarded on circle/ring and are the -1 literal on line/rect.
    public void AddGoopCircle(Vector2 center, float radius, int sourceID = -1,
        bool suppressSplashes = false, int sourceFrameCount = -1)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopPrimitivePrefix();
        Enter("AddGoopCircle", sourceID, suppressSplashes, sourceFrameCount, center.x, center.y, radius, 0f, 0f);
        AddGoopedPosition(new GoopCellKey((int)center.x, (int)center.y), 1f, suppressSplashes, sourceID, sourceFrameCount);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopCirclePostfix(this, center, radius, sourceID, suppressSplashes);
    }
    public void AddGoopRing(Vector2 center, float minRadius, float maxRadius, int sourceID = -1,
        bool suppressSplashes = false, int sourceFrameCount = -1)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopPrimitivePrefix();
        Enter("AddGoopRing", sourceID, suppressSplashes, sourceFrameCount, center.x, center.y, minRadius, maxRadius, 0f);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopRingPostfix(this, center, minRadius, maxRadius, sourceID, suppressSplashes);
    }
    public void AddGoopLine(Vector2 p1, Vector2 p2, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopPrimitivePrefix();
        Enter("AddGoopLine", -1, false, -1, p1.x, p1.y, p2.x, p2.y, radius);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopLinePostfix(this, p1, p2, radius);
    }
    public void AddGoopRect(Vector2 min, Vector2 max)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopPrimitivePrefix();
        Enter("AddGoopRect", -1, false, -1, min.x, min.y, max.x, max.y, 0f);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopRectPostfix(this, min, max);
    }
    public void RemoveGoopCircle(Vector2 center, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopPrimitivePrefix();
        Enter("RemoveGoopCircle", -1, false, -1, center.x, center.y, radius, 0f, 0f);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopRemoveCirclePostfix(this, center, radius);
    }

    // IL: IgniteCell reads goopDefinition.CanBeIgnited, sets IsOnFire, and - only when
    // ignitionChangesLifetime - clamps remainingLifespan to ignitedLifetime and sets
    // lifespanOverridden.  It never touches remainingFireTimer; that field is written by LateUpdate
    // alone (whole-module write scan in the evidence document).
    public void IgniteCell(GoopCellKey key)
    {
        // #254: the product capture hooks run around the native body, exactly as the two Harmony
        // patches do in the shipping build.
        IntVector2 cellIndex = new IntVector2(key.x, key.y);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopIgniteCellPrefix(this, cellIndex);
        try
        {
            if (!goopDefinition.CanBeIgnited) return;
            GoopCell cell = Cell(key.x, key.y);
            cell.IsOnFire = true;
            IgnitedCells.Add(key);
            if (goopDefinition.ignitionChangesLifetime)
            {
                cell.remainingLifespan = Math.Min(cell.remainingLifespan, goopDefinition.ignitedLifetime);
                cell.lifespanOverridden = true;
            }
        }
        finally
        {
            EtgMultiplayer.EtgMultiplayerPlugin.GoopIgniteCellPostfix(this, cellIndex);
        }
    }

    // IL: FreezeCell gates on CanBeFrozen, sets IsFrozen and stores
    // `remainingFreezeTimer = goopDefinition.freezeLifespan`.
    public void FreezeCell(GoopCellKey key)
    {
        if (!goopDefinition.CanBeFrozen) return;
        GoopCell cell = Cell(key.x, key.y);
        cell.IsFrozen = true;
        cell.remainingFreezeTimer = goopDefinition.freezeLifespan;
    }

    // IL: ElectrifyCell gates on CanBeElectrified, on the cell existing, on !IsFrozen and on
    // `remainingLifespan >= fadePeriod`; on the IsElectrified transition it stores
    // `remainingElecTimer = 0`, and it always stores
    // `remainingElectrifiedTime = goopDefinition.electrifiedTime`.
    public void ElectrifyCell(GoopCellKey key)
    {
        if (!goopDefinition.CanBeElectrified) return;
        GoopCell cell;
        if (!cells.TryGetValue(key, out cell) || cell == null) return;
        if (cell.IsFrozen) return;
        if (cell.remainingLifespan < goopDefinition.fadePeriod) return;
        if (!cell.IsElectrified)
        {
            cell.IsElectrified = true;
            cell.remainingElecTimer = 0f;
        }
        cell.remainingElectrifiedTime = goopDefinition.electrifiedTime;
    }

    // IL: IgniteGoopCircle iterates its box and calls IgniteCell once per cell.
    public void IgniteGoopCircle(Vector2 center, float radius)
    {
        CaptureTransformCircle("IgniteGoopCircle", center, radius);
        CircleCalls++;
        Enter("IgniteGoopCircle", -1, false, -1, center.x, center.y, radius, 0f, 0f);
        IgniteCell(new GoopCellKey((int)center.x, (int)center.y));
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPostfix(this, center, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("IgniteGoopCircle"));
    }
    public void FreezeGoopCircle(Vector2 center, float radius)
    {
        CaptureTransformCircle("FreezeGoopCircle", center, radius);
        CircleCalls++;
        Enter("FreezeGoopCircle", -1, false, -1, center.x, center.y, radius, 0f, 0f);
        FreezeCell(new GoopCellKey((int)center.x, (int)center.y));
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPostfix(this, center, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("FreezeGoopCircle"));
    }
    public void ElectrifyGoopCircle(Vector2 center, float radius)
    {
        CaptureTransformCircle("ElectrifyGoopCircle", center, radius);
        CircleCalls++;
        Enter("ElectrifyGoopCircle", -1, false, -1, center.x, center.y, radius, 0f, 0f);
        ElectrifyCell(new GoopCellKey((int)center.x, (int)center.y));
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPostfix(this, center, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("ElectrifyGoopCircle"));
    }

    private void CaptureTransformCircle(string name, Vector2 center, float radius)
    {
#if GOOP_TRANSFORM_MUTATION
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformCirclePrefix(this, center, radius, GetType().GetMethod(name));
#else
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPrefix();
#endif
    }

    // IL: IgniteGoopLine/FreezeGoopLine/ElectrifyGoopLine walk the segment in `radius` steps
    // (`offset = 0; while (offset < distance + radius) { <circle entry>(p1 + (p2-p1).normalized *
    // offset, radius); offset += radius; }`) and call the *circle* entry once per step.  That call
    // is the double-capture mechanism this suite measures: both entries are patched.
    public void IgniteGoopLine(Vector2 p1, Vector2 p2, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPrefix();
        LineCalls++;
        Enter("IgniteGoopLine", -1, false, -1, p1.x, p1.y, p2.x, p2.y, radius);
        WalkLine(p1, p2, radius, 0);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformLinePostfix(this, p1, p2, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("IgniteGoopLine"));
    }
    public void FreezeGoopLine(Vector2 p1, Vector2 p2, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPrefix();
        LineCalls++;
        Enter("FreezeGoopLine", -1, false, -1, p1.x, p1.y, p2.x, p2.y, radius);
        WalkLine(p1, p2, radius, 1);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformLinePostfix(this, p1, p2, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("FreezeGoopLine"));
    }
    public void ElectrifyGoopLine(Vector2 p1, Vector2 p2, float radius)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPrefix();
        LineCalls++;
        Enter("ElectrifyGoopLine", -1, false, -1, p1.x, p1.y, p2.x, p2.y, radius);
        WalkLine(p1, p2, radius, 2);
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformLinePostfix(this, p1, p2, radius,
            typeof(DeadlyDeadlyGoopManager).GetMethod("ElectrifyGoopLine"));
    }
    private void WalkLine(Vector2 p1, Vector2 p2, float radius, int family)
    {
        float distance = Vector2.Distance(p1, p2);
        for (float offset = 0f; offset < distance + radius; offset += radius)
        {
            Vector2 point = p1 + (p2 - p1).normalized * offset;
            if (family == 0) IgniteGoopCircle(point, radius);
            else if (family == 1) FreezeGoopCircle(point, radius);
            else ElectrifyGoopCircle(point, radius);
        }
    }

    // IL_0644-0673: with `IsOnFire` the update decrements `remainingFireTimer -= dt` and adds
    //   `totalOnFireTime += dt`.
    // IL_0678-0705: once `totalOnFireTime >= goopDefinition.igniteSpreadTime` it walks
    //   `neighborGoopData` and, for a neighbour that is not already burning and with probability
    //   `Random.value < 0.2` (IL_06BA-06C4), calls `IgniteCell` (IL_06D9) - a *native* ignition that
    //   no postfix sees, because only the six singular transform entries are patched.
    // IL_0705-073C: the refill itself needs `m_fireSystem != null` (IL_0705-0711), `IsOnFire`
    //   (IL_0716-071D), `remainingFireTimer <= 0` (IL_0722-072E, `bgt.un` skips while positive) and
    //   `cell.x % 2 == 0` (IL_0733-073C, `rem 2` + `brtrue`) - the gate is on x alone, not on x+y.
    // IL_07A1-07C1: it draws BOTH `Random.Range(1f, 1.5f)` and `Random.Range(0.75f, 1f)`.
    // IL_0A2E-0A38: it stores `remainingFireTimer = intro - 0.125f`.
    public readonly List<GoopCell> Neighbors = new List<GoopCell>();
    public float LateUpdateFireRefill(GoopCell cell, float dt)
    {
        if (cell == null || !cell.IsOnFire) return 0f;
        cell.remainingFireTimer -= dt;
        cell.totalOnFireTime += dt;
        if (cell.totalOnFireTime >= goopDefinition.igniteSpreadTime)
        {
            for (int i = 0; i < Neighbors.Count; i++)
            {
                GoopCell neighbor = Neighbors[i];
                if (neighbor == null || neighbor.IsOnFire) continue;
                if (UnityEngine.Random.Value >= 0.2f) { cell.totalOnFireTime = 0f; continue; }
                IgniteCell(new GoopCellKey(neighbor.x, neighbor.y));
                SpreadIgnitions++;
            }
        }
        if (!HasFireSystem) return 0f;
        if (cell.remainingFireTimer > 0f) return 0f;
        if (cell.x % 2 != 0) return 0f;
        LastIntroDraw = UnityEngine.Random.Range(1f, 1.5f);
        LastOutroDraw = UnityEngine.Random.Range(0.75f, 1f);
        cell.HasPlayedFireIntro = true;
        cell.remainingFireTimer = LastIntroDraw - 0.125f;
        return cell.remainingFireTimer;
    }
}

namespace EtgMultiplayer
{
    // The extraction target: the real members are compiled into this partial class.
    public partial class EtgMultiplayerPlugin
    {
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
        private float goopFlushAt = -1f, goopDiagAt;
        // #256: the staged cut's manager-op watermark hook in GoopRecord.
        private bool goopCutCollecting;
        private long goopStamps, goopDefinitionOverflow, goopExpiredReplayRejects,
            goopSourceCauseZeroCaptured, goopLocalAuthorRejects, goopTransformUnknowns;
        private readonly List<string> log = new List<string>();

        // #254: the per-cell capture members this suite now exercises.  The fixture supplies the
        // symbols the extracted product code reads; the values are asserted through the helpers below.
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
            goopCellNoDefinition, goopCellInjected, goopCellHookFailures;
        private long goopNativeCellAdds, goopNativeCellRemoves, goopNativeCellIgnites,
            goopNativeCellForceClears, goopNativeCellAddPointsCalls;
        private long goopNativeIgnitions, goopNativeIgnitionsDuringInstall;
        private static DeadlyDeadlyGoopManager goopTimedRectScope;
#if GOOP_ADD_STATE
        private static readonly FieldInfo GoopMGoopedCellsField;
#endif
#if GOOP_TRANSFORM_MUTATION
        private sealed class FixtureLens { public bool supported = true; }
        private static readonly FixtureLens goopLens = new FixtureLens();
        private struct GoopNativeLightCell
        {
            public bool isOnFire, isFrozen, lifespanOverridden;
            public float remainingLifespan, remainingFreezeTimer;
        }
        private static System.Collections.IDictionary GoopNativeCells(DeadlyDeadlyGoopManager manager) { return manager.cells; }
        private bool GoopNativeTryReadLight(System.Collections.IDictionary cells, IntVector2 key, out GoopNativeLightCell result)
        {
            var cell = cells[new GoopCellKey(key.x, key.y)] as GoopCell;
            result = new GoopNativeLightCell();
            if (cell == null) return false;
            result.isOnFire = cell.IsOnFire;
            result.isFrozen = cell.IsFrozen;
            result.lifespanOverridden = cell.lifespanOverridden;
            result.remainingLifespan = cell.remainingLifespan;
            result.remainingFreezeTimer = cell.remainingFreezeTimer;
            return true;
        }
#endif
        internal void FixtureUnknownTransform()
        {
#if GOOP_TRANSFORM_MUTATION
            GoopTransformPrefix();
            goopTransformChanged = true;
#endif
        }

        // The adapter's pre-state read, against the fixture's own cell map.
        private bool GoopNativeCellState(DeadlyDeadlyGoopManager manager, IntVector2 cell,
            out bool exists, out bool onFire)
        {
            exists = false;
            onFire = false;
            if (manager == null) return false;
            GoopCell data;
            if (!manager.cells.TryGetValue(new GoopCellKey(cell.x, cell.y), out data)) return true;
            exists = true;
            onFire = data.IsOnFire;
            return true;
        }

        private ushort GoopDefinitionIndexFor(GoopDefinition definition) { return 0; }
        private void LogBoth(string text) { log.Add(text); }
        private void NoteGoopCutManagerOp(object manager, ulong opId) { }

        public static void Reset(EtgMultiplayerPlugin plugin)
        {
#if GOOP_OBSERVED_ADD
            EnableFixtureGoopObservation();
#endif
            plugin.sessionStarted = true;
            plugin.hosting = true;
            plugin.applyingNetworkGoop = false;
            plugin.goopHostTick = 0;
            plugin.nextGoopOpId = 1UL;
            plugin.goopBatch.Clear();
            plugin.goopJournal.Clear();
            plugin.goopFlushAt = -1f;
            plugin.goopStamps = 0;
            plugin.goopDefinitionOverflow = 0;
            plugin.goopExpiredReplayRejects = 0;
            plugin.goopSourceCauseZeroCaptured = 0;
            plugin.goopLocalAuthorRejects = 0;
            plugin.goopTransformUnknowns = 0;
            plugin.log.Clear();
            Instance = plugin;
        }
        public static int BatchCount(EtgMultiplayerPlugin plugin) { return plugin.goopBatch.Count; }
        public static int CountKind(EtgMultiplayerPlugin plugin, byte kind)
        {
            int n = 0;
            for (int i = 0; i < plugin.goopBatch.Count; i++)
                if (plugin.goopBatch[i].op == kind) n++;
            return n;
        }
        public static long TransformUnknowns(EtgMultiplayerPlugin plugin) { return plugin.goopTransformUnknowns; }
        public static long LocalAuthorRejects(EtgMultiplayerPlugin plugin) { return plugin.goopLocalAuthorRejects; }
        public static void SetReplay(EtgMultiplayerPlugin plugin, bool replay)
        {
            plugin.applyingNetworkGoop = replay;
        }
        public static void SetHosting(EtgMultiplayerPlugin plugin, bool hosting)
        {
            plugin.hosting = hosting;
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

public static class GoopReplayTimingTests
{
    private static int checks, failures;

    private static void Check(bool ok, string name)
    {
        checks++;
        if (ok) { Console.WriteLine("PASS " + name); return; }
        failures++;
        Console.WriteLine("FAIL " + name);
    }

    private static EtgMultiplayer.EtgMultiplayerPlugin Host()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
        EtgMultiplayer.EtgMultiplayerPlugin.Reset(plugin);
        return plugin;
    }

    private static DeadlyDeadlyGoopManager FreshManager()
    {
        DeadlyDeadlyGoopManager manager = new DeadlyDeadlyGoopManager();
        DeadlyDeadlyGoopManager.Current = manager;
        UnityEngine.Time.frameCount = 1000;
        UnityEngine.Random.Reset();
        return manager;
    }

    // ---- A: capture multiplicity (real product postfixes) -------------------
    private static void CaptureCases()
    {
        // A1: one native line call, five inner circle calls (IL loop, distance 4 / radius 1).
        EtgMultiplayer.EtgMultiplayerPlugin p = Host();
        DeadlyDeadlyGoopManager m = FreshManager();
        for (int step = 0; step < 5; step++) m.Cell(step, 0);
        m.IgniteGoopLine(new Vector2(0f, 0f), new Vector2(4f, 0f), 1f);
        int line = EtgMultiplayer.EtgMultiplayerPlugin.CountKind(p, EtgMultiplayer.GoopWire.OpIgniteLine);
        int circle = EtgMultiplayer.EtgMultiplayerPlugin.CountKind(p, EtgMultiplayer.GoopWire.OpIgniteCircle);
        Check(line == 1 && circle == NestedCircleOps(m) && m.CircleCalls == 5,
            "line-transform-records-one-op-per-inner-circle-current: line=" + line
            + " circleOps=" + circle + " nativeCircleCalls=" + m.CircleCalls);

        // A2: the circle entry on its own records exactly one op (positive control).
        p = Host();
        m = FreshManager();
        m.Cell(1, 1);
        m.IgniteGoopCircle(new Vector2(1f, 1f), 1f);
        Check(EtgMultiplayer.EtgMultiplayerPlugin.BatchCount(p) == 1 && m.CircleCalls == 1
            && EtgMultiplayer.EtgMultiplayerPlugin.CountKind(p, EtgMultiplayer.GoopWire.OpIgniteCircle) == 1,
            "circle-transform-records-once: ops=" + EtgMultiplayer.EtgMultiplayerPlugin.BatchCount(p));

        // A3: a replayed (network-applied) transform must not be re-published (negative control).
        p = Host();
        m = FreshManager();
        EtgMultiplayer.EtgMultiplayerPlugin.SetReplay(p, true);
        m.IgniteGoopLine(new Vector2(0f, 0f), new Vector2(4f, 0f), 1f);
        m.FreezeGoopCircle(new Vector2(2f, 2f), 1f);
        Check(EtgMultiplayer.EtgMultiplayerPlugin.BatchCount(p) == 0
            && EtgMultiplayer.EtgMultiplayerPlugin.LocalAuthorRejects(p) == 0,
            "replay-transform-is-not-republished: ops=" + EtgMultiplayer.EtgMultiplayerPlugin.BatchCount(p));

        // A4: a non-host must not publish either (negative control), and the refusal is counted.
        p = Host();
        EtgMultiplayer.EtgMultiplayerPlugin.SetHosting(p, false);
        m = FreshManager();
        m.IgniteGoopCircle(new Vector2(3f, 3f), 1f);
        Check(EtgMultiplayer.EtgMultiplayerPlugin.BatchCount(p) == 0
            && EtgMultiplayer.EtgMultiplayerPlugin.LocalAuthorRejects(p) == 1,
            "client-transform-is-not-published-and-is-counted: ops="
            + EtgMultiplayer.EtgMultiplayerPlugin.BatchCount(p) + " rejects="
            + EtgMultiplayer.EtgMultiplayerPlugin.LocalAuthorRejects(p));

        // A5: the step count follows the geometry, so the extra ops are not a constant.
        p = Host();
        m = FreshManager();
        m.Cell(0, 0); m.Cell(2, 0); m.Cell(4, 0);
        m.FreezeGoopLine(new Vector2(0f, 0f), new Vector2(4f, 0f), 2f);
        int freezeLines = EtgMultiplayer.EtgMultiplayerPlugin.CountKind(p, EtgMultiplayer.GoopWire.OpFreezeLine);
        int freezeCircles = EtgMultiplayer.EtgMultiplayerPlugin.CountKind(p, EtgMultiplayer.GoopWire.OpFreezeCircle);
        Check(freezeLines == 1 && freezeCircles == NestedCircleOps(m) && m.CircleCalls == 3,
            "line-step-count-follows-radius-current: line=" + freezeLines + " circleOps="
            + freezeCircles + " nativeCircleCalls=" + m.CircleCalls);

        // A6: an unknown entry name is counted and records nothing (fail-closed control).
        p = Host();
        m = FreshManager();
        p.FixtureUnknownTransform();
        EtgMultiplayer.EtgMultiplayerPlugin.GoopTransformPostfix(m, new Vector2(0f, 0f), 1f,
            typeof(DeadlyDeadlyGoopManager).GetMethod("RemoveGoopCircle"));
        Check(EtgMultiplayer.EtgMultiplayerPlugin.BatchCount(p) == 0
            && EtgMultiplayer.EtgMultiplayerPlugin.TransformUnknowns(p) == 1,
            "unknown-transform-name-is-counted-not-recorded: ops="
            + EtgMultiplayer.EtgMultiplayerPlugin.BatchCount(p));
    }

    private static int NestedCircleOps(DeadlyDeadlyGoopManager manager)
    {
#if GOOP_TRANSFORM_MUTATION
        return 0;
#else
        return manager.CircleCalls;
#endif
    }

    // ---- B: the frame stamp and the native re-add guard --------------------
    private static void FrameCases(string assemblyPath)
    {
        // B0: the model's fidelity is checked against the shipping IL, not asserted.
        string shape = "not inspected";
        bool hasSentinel = false, hasGuard = false, hasStamp = false, hasLoadingGate = false;
        if (assemblyPath != null && System.IO.File.Exists(assemblyPath))
        {
            AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(assemblyPath);
            TypeDefinition manager = assembly.MainModule.GetType("DeadlyDeadlyGoopManager");
            MethodDefinition add = manager.Methods.First(x => x.Name == "AddGoopedPosition");
            var body = add.Body.Instructions.ToArray();
            int stamps = 0;
            for (int i = 0; i < body.Length; i++)
            {
                FieldReference field = body[i].Operand as FieldReference;
                if (body[i].OpCode == Mono.Cecil.Cil.OpCodes.Ldc_I4_M1 && i + 1 < body.Length
                    && body[i + 1].OpCode == Mono.Cecil.Cil.OpCodes.Beq) hasSentinel = true;
                // The guard is `ble IL_01EC` after `frameGooped`: control *continues* while the stamp
                // is <= the frame, so the very next instruction on the not-taken path is the `ret`
                // that refuses a future stamp.  Checking the pair is what pins the direction.
                if (field != null && field.Name == "frameGooped"
                    && body[i].OpCode == Mono.Cecil.Cil.OpCodes.Ldfld && i + 4 < body.Length
                    && body[i + 1].OpCode == Mono.Cecil.Cil.OpCodes.Ldloc_S
                    && body[i + 2].OpCode == Mono.Cecil.Cil.OpCodes.Ble
                    && body[i + 3].OpCode == Mono.Cecil.Cil.OpCodes.Ret
                    && ReferenceEquals(body[i + 2].Operand, body[i + 4])) hasGuard = true;
                if (field != null && field.Name == "frameGooped"
                    && body[i].OpCode == Mono.Cecil.Cil.OpCodes.Stfld) { hasStamp = true; stamps++; }
            }
            hasLoadingGate = body.Length > 0 && body[0].OpCode == Mono.Cecil.Cil.OpCodes.Call;
            shape = "ins=" + body.Length + " sentinel=" + hasSentinel + " guard(ble+ret)=" + hasGuard
                + " stamps=" + stamps + " headCall=" + hasLoadingGate;
            assembly.Dispose();
        }
        Check(hasSentinel && hasGuard && hasStamp && hasLoadingGate,
            "native-addposition-shape-matches-the-model: " + shape);

        // B1: a cell stamped this frame accepts a re-add (host-local positive control).
        DeadlyDeadlyGoopManager m = FreshManager();
        GoopCell local = m.Cell(0, 0);
        local.frameGooped = UnityEngine.Time.frameCount;
        local.remainingLifespan = 0.1f;
        m.AddGoopedPosition(new GoopCellKey(0, 0), 1f, false, 42, -1);
        Check(m.Cell(0, 0).remainingLifespan > 1f, "local-cell-this-frame-accepts-re-add: lifespan="
            + m.Cell(0, 0).remainingLifespan);

        // B2: a snapshot cell stamped by a host that is ahead of the local clock refuses the
        // re-add, so the live op's terrain effect on that cell never lands here.
        m = FreshManager();
        GoopCell restored = m.Cell(1, 1);
        restored.frameGooped = UnityEngine.Time.frameCount + 100;
        restored.remainingLifespan = 0.1f;
        restored.lastSourceID = 77;
        m.AddGoopedPosition(new GoopCellKey(1, 1), 1f, false, 42, -1);
        Check(Math.Abs(restored.remainingLifespan - 0.1f) < 0.0001f && restored.lastSourceID == 77,
            "restored-cell-ahead-of-local-clock-refuses-re-add-current: lifespan="
            + restored.remainingLifespan + " source=" + restored.lastSourceID);

        // B3: the same cell with a stamp behind the local clock accepts it, which is why the
        // mechanism depends on which process started first (direction control).
        m = FreshManager();
        GoopCell behind = m.Cell(2, 2);
        behind.frameGooped = UnityEngine.Time.frameCount - 100;
        behind.remainingLifespan = 0.1f;
        m.AddGoopedPosition(new GoopCellKey(2, 2), 1f, false, 42, -1);
        Check(m.Cell(2, 2).remainingLifespan > 1f, "restored-cell-behind-local-clock-accepts-re-add: lifespan="
            + m.Cell(2, 2).remainingLifespan);

        // B4: the install call passes sourceFrameCount 0 (GoopBaseline.cs:1488), so an existing
        // cell with any positive stamp is skipped there too; the product's own write-back is what
        // makes the install land, and it is also what plants the foreign stamp (adapter:343).
        m = FreshManager();
        GoopCell installed = m.Cell(3, 3);
        installed.frameGooped = 5;
        installed.remainingLifespan = 0.1f;
        m.AddGoopedPosition(new GoopCellKey(3, 3), 1f, true, 0, 0);
        bool installSkipped = Math.Abs(installed.remainingLifespan - 0.1f) < 0.0001f;
        installed.frameGooped = 250000;              // GoopNativeWrite(record.frameGooped)
        installed.remainingLifespan = 4.5f;
        Check(installSkipped && installed.frameGooped == 250000,
            "install-zero-frame-skips-existing-cell-then-writes-the-host-stamp: skipped="
            + installSkipped + " stamp=" + installed.frameGooped);

        // B5: the loading gate is first, so a floor load cannot observe any of the above.
        m = FreshManager();
        GameManager.Instance.IsLoadingLevel = true;
        GoopCell loading = m.Cell(4, 4);
        loading.remainingLifespan = 0.1f;
        m.AddGoopedPosition(new GoopCellKey(4, 4), 1f, false, 42, -1);
        GameManager.Instance.IsLoadingLevel = false;
        Check(Math.Abs(loading.remainingLifespan - 0.1f) < 0.0001f,
            "loading-gate-runs-before-the-frame-guard: lifespan=" + loading.remainingLifespan);

        // B6: the guard is `frameGooped <= frame` continues, so an *equal* stamp is not a refusal -
        // and the continuation is not an in-place refresh: the old data is dropped and replaced, so
        // the transform state on that cell is reset and the stamp is rewritten.
        m = FreshManager();
        GoopCell equal = m.Cell(5, 5);
        equal.frameGooped = 100;
        equal.IsOnFire = true;
        equal.IsFrozen = true;
        equal.remainingLifespan = 0.1f;
        UnityEngine.Time.frameCount = 100;
        m.AddGoopedPosition(new GoopCellKey(5, 5), 1f, false, 9, -1);
        GoopCell equalAfter = m.Cell(5, 5);
        Check(!ReferenceEquals(equal, equalAfter) && m.StampRefusals == 0 && m.Replacements == 1
            && equalAfter.frameGooped == 100 && equalAfter.lastSourceID == 9
            && !equalAfter.IsOnFire && !equalAfter.IsFrozen,
            "native-equal-frame-continues-by-replacing-the-cell: replaced=" + m.Replacements
            + " refusals=" + m.StampRefusals + " stamp=" + equalAfter.frameGooped
            + " fire=" + equalAfter.IsOnFire);

        // B7: an `eternal` cell returns as well (IL_01EC-01F8), a second refusal path that has
        // nothing to do with the frame stamp.
        m = FreshManager();
        GoopCell eternal = m.Cell(6, 6);
        eternal.eternal = true;
        eternal.frameGooped = 1;
        eternal.remainingLifespan = 0.1f;
        m.AddGoopedPosition(new GoopCellKey(6, 6), 1f, false, 9, -1);
        Check(m.EternalRefusals == 1 && m.Replacements == 0
            && Math.Abs(eternal.remainingLifespan - 0.1f) < 0.0001f,
            "native-eternal-cell-returns-before-any-replacement: eternalRefusals=" + m.EternalRefusals
            + " lifespan=" + eternal.remainingLifespan);

        // B8: the refusal is counted and observable, so "the client did not re-goop that cell" can
        // be attributed to the guard instead of being inferred from a stale lifespan.
        m = FreshManager();
        GoopCell future = m.Cell(7, 7);
        future.frameGooped = UnityEngine.Time.frameCount + 5000;
        future.remainingLifespan = 0.1f;
        m.AddGoopedPosition(new GoopCellKey(7, 7), 1f, false, 9, -1);
        Check(m.StampRefusals == 1 && m.Replacements == 0 && m.Creations == 0,
            "native-future-stamp-refusal-is-counted: refusals=" + m.StampRefusals
            + " replacements=" + m.Replacements + " creations=" + m.Creations);
    }

    // ---- C: what the status timers are, and where they come from -----------
    private static void TimerCases(string assemblyPath)
    {
        string shape = "not inspected";
        bool igniteLeavesFireTimer = true, freezeWritesTimer = false, electrifyWritesTime = false,
            lateUpdateDrawsFire = false;
        if (assemblyPath != null && System.IO.File.Exists(assemblyPath))
        {
            AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(assemblyPath);
            TypeDefinition manager = assembly.MainModule.GetType("DeadlyDeadlyGoopManager");
            MethodDefinition ignite = manager.Methods.First(x => x.Name == "IgniteCell");
            MethodDefinition freeze = manager.Methods.First(x => x.Name == "FreezeCell");
            MethodDefinition electrify = manager.Methods.First(x => x.Name == "ElectrifyCell");
            MethodDefinition late = manager.Methods.First(x => x.Name == "LateUpdate");
            igniteLeavesFireTimer = !Writes(ignite, "remainingFireTimer");
            freezeWritesTimer = Writes(freeze, "remainingFreezeTimer");
            electrifyWritesTime = Writes(electrify, "remainingElectrifiedTime")
                && Writes(electrify, "remainingElecTimer");
            var lateBody = late.Body.Instructions.ToArray();
            for (int i = 0; i < lateBody.Length; i++)
            {
                MethodReference call = lateBody[i].Operand as MethodReference;
                if (call == null || call.Name != "Range") continue;
                for (int j = i; j < Math.Min(lateBody.Length, i + 24); j++)
                {
                    FieldReference field = lateBody[j].Operand as FieldReference;
                    if (field != null && field.Name == "remainingFireTimer"
                        && lateBody[j].OpCode == Mono.Cecil.Cil.OpCodes.Stfld) lateUpdateDrawsFire = true;
                }
            }
            shape = "igniteWritesFireTimer=" + !igniteLeavesFireTimer + " freezeTimer=" + freezeWritesTimer
                + " electrifiedTime=" + electrifyWritesTime + " lateUpdateRandomRefill=" + lateUpdateDrawsFire;
            assembly.Dispose();
        }
        Check(igniteLeavesFireTimer && freezeWritesTimer && electrifyWritesTime && lateUpdateDrawsFire,
            "native-timer-writers-match-the-model: " + shape);

        // C1: freeze and electrify durations come from the shared definition, so two peers that
        // apply the same op agree on the duration (the divergence there is only the start instant).
        DeadlyDeadlyGoopManager a = FreshManager();
        DeadlyDeadlyGoopManager b = FreshManager();
        a.FreezeCell(new GoopCellKey(0, 0));
        b.FreezeCell(new GoopCellKey(0, 0));
        a.ElectrifyCell(new GoopCellKey(0, 0));
        b.ElectrifyCell(new GoopCellKey(0, 0));
        Check(Math.Abs(a.Cell(0, 0).remainingFreezeTimer - b.Cell(0, 0).remainingFreezeTimer) < 0.0001f
            && Math.Abs(a.Cell(0, 0).remainingElectrifiedTime - b.Cell(0, 0).remainingElectrifiedTime) < 0.0001f,
            "freeze-and-electrify-durations-are-definition-deterministic: freeze="
            + a.Cell(0, 0).remainingFreezeTimer + " elec=" + a.Cell(0, 0).remainingElectrifiedTime);

        // C2: the fire duration is a per-process random draw, so two peers ignite the same cell
        // for different lengths of time even with no network delay at all.
        a = FreshManager();
        UnityEngine.Random.Draws = new float[] { 0.2f, 0.8f };
        GoopCell aCell = a.Cell(0, 0);
        aCell.IsOnFire = true;
        float aFire = a.LateUpdateFireRefill(aCell, 0f);
        // The second peer is a second process: it owns its own stream, so its draw is its own.
        b = FreshManager();
        UnityEngine.Random.Draws = new float[] { 0.8f, 0.2f };
        GoopCell bCell = b.Cell(0, 0);
        bCell.IsOnFire = true;
        float bFire = b.LateUpdateFireRefill(bCell, 0f);
        Check(Math.Abs(aFire - bFire) > 0.1f && aFire > 0f && bFire > 0f,
            "fire-duration-is-a-local-random-draw-current: a=" + aFire + " b=" + bFire);

        // C3: the receiver's fire timer starts from its own refill, not from the host's remainder:
        // the host burns for a while, the receiver applies the same op and still gets a full draw.
        a = FreshManager();
        b = FreshManager();
        UnityEngine.Random.Draws = new float[] { 0.5f };
        aCell = a.Cell(0, 0);
        aCell.IsOnFire = true;
        a.LateUpdateFireRefill(aCell, 0f);
        for (int i = 0; i < 25; i++) aCell.remainingFireTimer -= UnityEngine.Time.deltaTime;  // 0.5 s
        float hostRemainder = aCell.remainingFireTimer;
        bCell = b.Cell(0, 0);
        bCell.IsOnFire = true;
        float receiverFresh = b.LateUpdateFireRefill(bCell, 0f);
        Check(receiverFresh > hostRemainder && hostRemainder > 0f,
            "receiver-fire-timer-ignores-the-host-remainder-current: host=" + hostRemainder
            + " receiver=" + receiverFresh);

        // C4: electrify is refused by a cell that is frozen, so a receiver whose local cell state
        // differs from the host's drops a transform the host applied (gate divergence).
        a = FreshManager();
        b = FreshManager();
        a.Cell(0, 0);
        b.Cell(0, 0);
        a.ElectrifyCell(new GoopCellKey(0, 0));
        b.FreezeCell(new GoopCellKey(0, 0));
        b.ElectrifyCell(new GoopCellKey(0, 0));
        Check(a.Cell(0, 0).IsElectrified && !b.Cell(0, 0).IsElectrified,
            "frozen-receiver-refuses-electrify-current: host=" + a.Cell(0, 0).IsElectrified
            + " receiver=" + b.Cell(0, 0).IsElectrified);

        // C5: a fading cell (remainingLifespan < fadePeriod) refuses electrify as well.
        b = FreshManager();
        b.Cell(0, 0).remainingLifespan = 0.5f;
        b.ElectrifyCell(new GoopCellKey(0, 0));
        Check(!b.Cell(0, 0).IsElectrified, "fading-cell-refuses-electrify: elec="
            + b.Cell(0, 0).IsElectrified);

        // C6: the ignition clamp only happens when the definition asks for it, and it is a Min, so
        // a repeated ignite cannot extend a cell.
        a = FreshManager();
        a.goopDefinition.ignitionChangesLifetime = true;
        a.Cell(0, 0).remainingLifespan = 9f;
        a.IgniteCell(new GoopCellKey(0, 0));
        bool clamped = Math.Abs(a.Cell(0, 0).remainingLifespan - a.goopDefinition.ignitedLifetime) < 0.0001f;
        b = FreshManager();
        b.goopDefinition.ignitionChangesLifetime = false;
        b.Cell(0, 0).remainingLifespan = 9f;
        b.IgniteCell(new GoopCellKey(0, 0));
        Check(clamped && Math.Abs(b.Cell(0, 0).remainingLifespan - 9f) < 0.0001f,
            "ignite-clamps-lifespan-only-when-the-definition-asks: clamped=" + clamped);

        // C7: the refill sits inside `m_fireSystem != null` (IL_0705-0711), so a manager without a
        // fire system never refreshes a burning cell: the branch condition, not just the draw,
        // decides the duration.  Whether a given client manager has one is a runtime fact this
        // suite cannot read from metadata, so the model exposes it as a switch.
        a = FreshManager();
        UnityEngine.Random.Draws = new float[] { 0.5f };
        a.HasFireSystem = false;
        GoopCell noSystem = a.Cell(0, 0);
        noSystem.IsOnFire = true;
        float withoutSystem = a.LateUpdateFireRefill(noSystem, 0f);
        a.HasFireSystem = true;
        float withSystem = a.LateUpdateFireRefill(noSystem, 0f);
        Check(withoutSystem == 0f && withSystem > 0f,
            "fire-refill-requires-a-live-fire-system: without=" + withoutSystem + " with=" + withSystem);

        // C8: the parity gate is `cell.x % 2` alone (IL_0733-073C `rem 2` + `brtrue`), so an odd
        // column never refreshes while an even one does; an `x + y` reading would have decided the
        // opposite for the odd-column cell chosen here.
        a = FreshManager();
        UnityEngine.Random.Draws = new float[] { 0.5f };
        GoopCell oddColumn = a.Cell(1, 1);
        oddColumn.IsOnFire = true;
        float odd = a.LateUpdateFireRefill(oddColumn, 0f);
        GoopCell evenColumn = a.Cell(2, 1);
        evenColumn.IsOnFire = true;
        float even = a.LateUpdateFireRefill(evenColumn, 0f);
        Check(odd == 0f && even > 0f,
            "fire-refill-gate-is-x-parity-not-x-plus-y: oddColumn=" + odd + " evenColumn=" + even);

        // C9: one refill consumes TWO draws (`Range(1,1.5)` at IL_07A1-07B0 then `Range(0.75,1)` at
        // IL_07B2-07C1) and stores the first minus 0.125 (IL_0A2E-0A38), so the duration cannot be
        // reproduced from a single stream number.
        a = FreshManager();
        UnityEngine.Random.Draws = new float[] { 0.5f, 0.25f };
        GoopCell draws = a.Cell(0, 0);
        draws.IsOnFire = true;
        float stored = a.LateUpdateFireRefill(draws, 0f);
        Check(Math.Abs(a.LastIntroDraw - 1.25f) < 0.0001f && Math.Abs(a.LastOutroDraw - 0.8125f) < 0.0001f
            && Math.Abs(stored - (a.LastIntroDraw - 0.125f)) < 0.0001f,
            "fire-refill-draws-two-ranges-and-subtracts-0.125: intro=" + a.LastIntroDraw
            + " outro=" + a.LastOutroDraw + " stored=" + stored);

        // C10 (#254 flipped): the neighbour spread still ignites through `IgniteCell` (IL_06D9), but
        // that entry now has its own capture hooks, so the ignition is published as one per-cell op -
        // the question this case used to answer with "nothing is recorded" is answered with "exactly
        // one OpIgniteCell is recorded".
        EtgMultiplayer.EtgMultiplayerPlugin plugin = Host();
        a = FreshManager();
        UnityEngine.Random.Draws = new float[] { 0.1f };
        a.goopDefinition.igniteSpreadTime = 0f;
        GoopCell burning = a.Cell(0, 0);
        burning.IsOnFire = true;
        GoopCell neighbour = a.Cell(1, 0);
        a.Neighbors.Add(neighbour);
        a.LateUpdateFireRefill(burning, 0.02f);
        Check(a.SpreadIgnitions == 1 && neighbour.IsOnFire
            && EtgMultiplayer.EtgMultiplayerPlugin.CountKind(plugin, EtgMultiplayer.GoopWire.OpIgniteCell) == 1
            && EtgMultiplayer.EtgMultiplayerPlugin.BatchCount(plugin) == 1,
            "native-fire-spread-records-one-per-cell-op: spread=" + a.SpreadIgnitions
            + " neighbourFire=" + neighbour.IsOnFire
            + " igniteOps=" + EtgMultiplayer.EtgMultiplayerPlugin.CountKind(plugin, EtgMultiplayer.GoopWire.OpIgniteCell)
            + " ops=" + EtgMultiplayer.EtgMultiplayerPlugin.BatchCount(plugin));
    }

    private static bool Writes(MethodDefinition method, string field)
    {
        foreach (var instruction in method.Body.Instructions)
        {
            FieldReference reference = instruction.Operand as FieldReference;
            if (reference != null && reference.Name == field
                && instruction.OpCode == Mono.Cecil.Cil.OpCodes.Stfld) return true;
        }
        return false;
    }

    public static int Main(string[] args)
    {
        string assemblyPath = args != null && args.Length > 0 ? args[0] : null;
        CaptureCases();
        FrameCases(assemblyPath);
        TimerCases(assemblyPath);
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
            + " nativeUnityExecution=false productMembersExtracted=true");
        return failures == 0 ? 0 : 1;
    }
}
