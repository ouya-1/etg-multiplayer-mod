using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public static class Time { public static float unscaledTime; public static int frameCount; }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
}
public static class BraveTime
{
    public static float? scaledTime;
    public static float ScaledTimeSinceStartup { get { return scaledTime.HasValue ? scaledTime.Value : Time.unscaledTime; } }
}
public class GameManager { public static GameManager Instance = new GameManager(); public bool IsLoadingLevel; }
public class GoopDefinition { public bool usesLifespan; public float lifespan = 5, fadePeriod; }
public static class StaticReferenceManager
{
    public static readonly List<DeadlyDeadlyGoopManager> AllGoops = new List<DeadlyDeadlyGoopManager>();
}
public class DeadlyDeadlyGoopManager
{
    public static float GOOP_GRID_SIZE = 0.25f;
    public static DeadlyDeadlyGoopManager Current;
    public GoopDefinition goopDefinition = new GoopDefinition();
    public readonly List<byte> Calls = new List<byte>();
    public sealed class CellData { public bool onFire; public float remainingLifespan; public int frameGooped; }
    public readonly Dictionary<IntVector2, CellData> Cells = new Dictionary<IntVector2, CellData>();
    public bool Exists, ThrowNext;
    public float Age;
    public Action OnEntry;
    public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(GoopDefinition definition)
    {
        if (Current == null) return null;
        foreach (DeadlyDeadlyGoopManager manager in StaticReferenceManager.AllGoops)
            if (ReferenceEquals(manager.goopDefinition, definition)) return manager;
        DeadlyDeadlyGoopManager created = ReferenceEquals(Current.goopDefinition, definition)
            ? Current : new DeadlyDeadlyGoopManager { goopDefinition = definition };
        StaticReferenceManager.AllGoops.Add(created);
        return created;
    }
    private void Enter(byte kind)
    {
        if (ThrowNext) { ThrowNext = false; throw new InvalidOperationException("native-boundary-fault"); }
        if (OnEntry != null) OnEntry();
        Calls.Add(kind);
        if (kind == EtgMultiplayer.GoopWire.OpCircle || kind == EtgMultiplayer.GoopWire.OpRing
            || kind == EtgMultiplayer.GoopWire.OpLine || kind == EtgMultiplayer.GoopWire.OpRect
            || kind == EtgMultiplayer.GoopWire.OpAddCell) Exists = true;
        if (kind == EtgMultiplayer.GoopWire.OpRemoveCircle || kind == EtgMultiplayer.GoopWire.OpRemoveCell
            || kind == EtgMultiplayer.GoopWire.OpForceClearCell) Exists = false;
        if (Exists && Cells.Count == 0) Cells[new IntVector2(1, 1)] = new CellData();
        if (!Exists) Cells.Clear();
        if (kind == EtgMultiplayer.GoopWire.OpIgniteCell && Exists) Cells[new IntVector2(1, 1)].onFire = true;
    }
    // Native boundary stand-ins only; this suite is not shipping-IL or pixel evidence.
    public void AddGoopCircle(Vector2 a, float b, int sourceID = -1, bool suppressSplashes = false,
        int sourceFrameCount = -1) { Enter(EtgMultiplayer.GoopWire.OpCircle); }
    public void AddGoopRing(Vector2 a, float b, float c, int sourceID = -1, bool suppressSplashes = false,
        int sourceFrameCount = -1) { Enter(EtgMultiplayer.GoopWire.OpRing); }
    public void AddGoopLine(Vector2 a, Vector2 b, float c) { Enter(EtgMultiplayer.GoopWire.OpLine); }
    public void AddGoopRect(Vector2 a, Vector2 b) { Enter(EtgMultiplayer.GoopWire.OpRect); }
    public void RemoveGoopCircle(Vector2 a, float b) { Enter(EtgMultiplayer.GoopWire.OpRemoveCircle); }
    public void IgniteGoopCircle(Vector2 a, float b) { Enter(EtgMultiplayer.GoopWire.OpIgniteCircle); }
    public void FreezeGoopCircle(Vector2 a, float b) { Enter(EtgMultiplayer.GoopWire.OpFreezeCircle); }
    public void ElectrifyGoopCircle(Vector2 a, float b) { Enter(EtgMultiplayer.GoopWire.OpElectrifyCircle); }
    public void IgniteGoopLine(Vector2 a, Vector2 b, float c) { Enter(EtgMultiplayer.GoopWire.OpIgniteLine); }
    public void FreezeGoopLine(Vector2 a, Vector2 b, float c) { Enter(EtgMultiplayer.GoopWire.OpFreezeLine); }
    public void ElectrifyGoopLine(Vector2 a, Vector2 b, float c) { Enter(EtgMultiplayer.GoopWire.OpElectrifyLine); }
    public void AddGoopedPosition(IntVector2 cell, float fraction, bool splashes = false,
        int sourceId = -1, int sourceFrame = -1) { Enter(EtgMultiplayer.GoopWire.OpAddCell); }
    public void RemoveGoopedPosition(IntVector2 cell) { Enter(EtgMultiplayer.GoopWire.OpRemoveCell); }
    public void IgniteCell(IntVector2 cell) { Enter(EtgMultiplayer.GoopWire.OpIgniteCell); }
    public static void ForceClearGoopsInCell(IntVector2 cell) { Current.Enter(EtgMultiplayer.GoopWire.OpForceClearCell); }
}
namespace EtgMultiplayer
{
    // Only native storage, catalog and transport boundaries are stand-ins.
    partial class EtgMultiplayerPlugin
    {
        const byte ProtocolRevision = WireProtocol.Revision;
        bool hosting, sessionStarted = true, applyingNetworkGoop;
#if !GOOP_REMOVE_ORDER && !GOOP_HOTPATH
        ulong goopApplyingOpId;
        bool goopApplyingCreation;
#endif
        bool IsClient { get { return !hosting && sessionStarted; } }
        uint sessionEpoch = 1, goopHostTick, goopSequence, appliedGoopSequence;
        ulong nextGoopOpId = 1, goopNextExpectedOpId = 1, goopCutApplied, appliedGoopOpPrefix, goopGapDetected;
        List<GoopOp> goopBatch = new List<GoopOp>(), goopJournal = new List<GoopOp>();
        List<GoopDefinition> goopDefinitions = new List<GoopDefinition>();
        HashSet<ulong> appliedGoopOpIds = new HashSet<ulong>();
        Queue<ulong> appliedGoopOpOrder = new Queue<ulong>();
        List<ulong> goopUnresolvedOpIds = new List<ulong>();
        Dictionary<ulong, byte> goopUnresolvedAsks = new Dictionary<ulong, byte>();
        int goopBatchSent, goopRepairAttempts, goopRepairNoProgress, goopRepairSnapshotWait;
        long goopExpiredDistinctIds;
        float goopFlushAt = -1, goopBaselineProactiveAt = -1000, goopDiagAt;
        long goopStamps, goopDefinitionOverflow, goopExpiredReplayRejects, goopLiveFlushPaced,
            goopBaselineProactiveOffers, goopInvalidDrops, goopStaleDatagramDrops, goopOpApplyFaults,
            goopOpsReceived, goopOpsApplied, goopOpsSkipped, goopReplayDuplicates, goopUnresolvedDuplicateLogs,
            goopUnknownDefinitions, goopOpsDeferredWhileLoading, goopMissingManagerRejects, goopUnknownOpKindRejects,
            goopReplayAgedCells, goopReplayAgedOps, goopExpiredReplaySettled, goopRepairRearms, goopUnresolvedDropped;
        long goopCellRecvAdd, goopCellRecvRemove, goopCellRecvIgnite, goopCellRecvForceClear,
            goopCellAppliedAdd, goopCellAppliedRemove, goopCellAppliedIgnite, goopCellAppliedForceClear,
            goopCellRefused, goopCellFaults, goopCellInjectedRemoveVerified, goopCellInjectedIgniteVerified,
            goopCellInjectedForceClearApplied, goopCellNoDefinition,
            goopCellPublishedAdd, goopCellPublishedRemove, goopCellPublishedIgnite, goopCellPublishedForceClear;
        bool goopDeferredPrompt, goopRepairExhausted, goopRepairPending, goopBaselineRequested;
        float goopBaselineRequestedAt = -1000f;
        long goopSourceCauseZeroCaptured, goopSourceCauseReplays, goopCauseFormUnknowns;
        string goopRepairReason;
        List<byte[]> sent = new List<byte[]>();
        int baselines;
        void LogBoth(string text) { }
        void TickGoopDefinitions() { }
        void MaybeRunGoopCellCaptureSelfTest() { }
        void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        void SendGoopBaseline(object peer, bool fresh) { baselines++; }
        // #256 fixture boundaries: the request outbox/staged cut live in the host path this suite
        // does not drive; only the symbols the extracted members reference are needed here.
        bool goopCutCollecting;
        void NoteGoopCutManagerOp(object manager, ulong opId) { }
        void FlushGoopPendingLogLines() { }
        // #256: the proactive offer is queued for the staged cut instead of being cut inline; the
        // fixture counts the offer exactly like the old direct SendGoopBaseline(null, true) call.
        void QueueGoopProactiveCutOffer() { baselines++; }
        // #253 fixture boundaries: the repair bookkeeping and floor-end residual are covered by
        // the dedicated convergence suite; this fixture only needs the symbols to compile.
        void NoteGoopDefinitionNeed() { }
        void CheckGoopRepairResidual() { }
        ushort GoopDefinitionIndexFor(GoopDefinition d) { return (ushort)goopDefinitions.IndexOf(d); }
        GoopDefinition GoopDefinitionByIndex(ushort i) { return i < goopDefinitions.Count ? goopDefinitions[i] : null; }
#if !GOOP_HOTPATH
        int GoopNativeAgeCells(DeadlyDeadlyGoopManager m, GoopOpWire op, float age, float life) { m.Age = age; return 1; }
#endif
#if !GOOP_REMOVE_ORDER
        bool GoopReplayCellAdd(DeadlyDeadlyGoopManager m, IntVector2 cell, float fraction)
        { m.AddGoopedPosition(cell, fraction); return true; }
        bool GoopReplayCellRemove(DeadlyDeadlyGoopManager m, IntVector2 cell)
        { m.RemoveGoopedPosition(cell); return true; }
        bool GoopReplayCellIgnite(DeadlyDeadlyGoopManager m, IntVector2 cell)
        { m.IgniteCell(cell); return true; }
        bool GoopReplayCellForceClear(int x, int y)
        { DeadlyDeadlyGoopManager.ForceClearGoopsInCell(new IntVector2(x, y)); return true; }
        bool GoopNativeCellState(DeadlyDeadlyGoopManager m, IntVector2 cell, out bool exists, out bool onFire)
        { exists = m.Exists; onFire = false; return true; }
#endif

        static int checks, failures;
        static void Check(bool ok, string name) { checks++; if (!ok) failures++; Console.WriteLine((ok ? "PASS " : "FAIL ") + name); }
        static EtgMultiplayerPlugin Client()
        {
            Time.unscaledTime = 1;
            GameManager.Instance = new GameManager();
            StaticReferenceManager.AllGoops.Clear();
            DeadlyDeadlyGoopManager.Current = new DeadlyDeadlyGoopManager();
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.goopDefinitions.Add(DeadlyDeadlyGoopManager.Current.goopDefinition);
            DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(p.goopDefinitions[0]);
#if GOOP_REMOVE_ORDER
            goopLens = new GoopNativeLens
            {
                supported = true,
                cells = typeof(DeadlyDeadlyGoopManager).GetField("Cells"),
                isOnFire = typeof(DeadlyDeadlyGoopManager.CellData).GetField("onFire"),
                addPosition = typeof(DeadlyDeadlyGoopManager).GetMethod("AddGoopedPosition"),
                removePosition = typeof(DeadlyDeadlyGoopManager).GetMethod("RemoveGoopedPosition"),
                igniteCell = typeof(DeadlyDeadlyGoopManager).GetMethod("IgniteCell"),
                forceClear = typeof(DeadlyDeadlyGoopManager).GetMethod("ForceClearGoopsInCell")
            };
#endif
            return p;
        }
        static GoopOpWire Op(ulong id, byte kind)
        {
            GoopOpWire op = new GoopOpWire { opId = id, kind = kind, tick = 1,
                remainingTicks = GoopWire.EternalRemainingTicks, ax = 1, ay = 1, bx = 2, by = 2, cx = 1 };
            if (kind == GoopWire.OpRing) op.by = 3;
            if (GoopWire.IsCellKind(kind))
            {
                op.bx = kind == GoopWire.OpAddCell ? .5f : 0;
                op.by = 0; op.cx = 0;
            }
            return op;
        }
        void Receive(uint sequence, bool replay, params GoopOpWire[] ops)
        {
            ReceiveAndDrain(GoopWire.BuildOps(new List<GoopOpWire>(ops), sequence, 1, replay, ProtocolRevision));
        }
        void ReceiveAndDrain(byte[] packet)
        {
            HandleGoopOps(packet);
#if !GOOP_IMMEDIATE_RECEIVE
            DrainReceivedGoopOps();
#endif
        }
#if GOOP_REMOVE_ORDER
        static void RemoveOrderCases()
        {
            byte[] removals = { GoopWire.OpRemoveCircle, GoopWire.OpRemoveCell, GoopWire.OpForceClearCell };
            foreach (byte remove in removals)
            {
                byte add = remove == GoopWire.OpRemoveCircle ? GoopWire.OpCircle : GoopWire.OpAddCell;
                EtgMultiplayerPlugin p = Client();
                DeadlyDeadlyGoopManager m = DeadlyDeadlyGoopManager.Current;
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                host.hosting = true; host.goopDefinitions.Add(m.goopDefinition);
                if (add == GoopWire.OpCircle)
                {
                    GoopRecord(host, m, add, 1, 1, 2, 0, 0, GoopWire.SourceCauseNone, false);
                    GoopRecord(host, m, remove, 1, 1, 2, 0, 0, GoopWire.SourceCauseNone, false);
                }
                else
                {
                    GoopRecordCell(host, m, add, 1, 1, .5f);
                    GoopRecordCell(host, remove == GoopWire.OpForceClearCell ? null : m, remove, 1, 1, 0);
                }
                Check(host.goopJournal.Count == 2 && host.goopJournal[0].opId == 1
                    && host.goopJournal[1].opId == 2, "journal keeps original add/remove ids kind=" + remove);
                uint sequence; List<GoopOpWire> wire; GoopWireError error;
                byte[] replay = host.BuildGoopOps(host.goopJournal, 0, 2, 1, true);
                bool decoded = GoopWire.TryReadOps(replay, ProtocolRevision, 1, out sequence, out wire, out error);
                Check(decoded && wire.Count == 2 && wire[0].remainingTicks == GoopWire.EternalRemainingTicks
                    && wire[1].remainingTicks == GoopWire.EternalRemainingTicks,
                    "eternal journal replay keeps both events kind=" + remove);
                p.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 1, 1, 2, false));
                Check(m.Calls.Count == 0 && !p.IsGoopOpApplied(2) && p.appliedGoopOpPrefix == 0
                    && p.GoopCut() == 0 && p.goopUnresolvedOpIds.Contains(1)
                    && p.goopUnresolvedOpIds.Contains(2) && p.goopRepairPending,
                    "early removal waits without marking or clearing holes kind=" + remove);
                p.ReceiveAndDrain(replay);
                Check(m.Calls.Count == 2 && m.Calls[0] == add && m.Calls[1] == remove && !m.Exists,
                    "lost add repaired before removal kind=" + remove);
                Check(p.appliedGoopOpPrefix == 2 && p.GoopCut() == 2 && p.goopUnresolvedOpIds.Count == 0
                    && !p.goopRepairPending && !p.goopBaselineRequested,
                    "replay settles contiguous prefix and repair kind=" + remove);
                p.ReceiveAndDrain(replay);
                Check(m.Calls.Count == 2 && !m.Exists, "duplicate replay cannot recreate removed terrain kind=" + remove);
                p.Receive(3, false, Op(3, add));
                Check(m.Calls.Count == 3 && m.Calls[2] == add && m.Exists && p.appliedGoopOpPrefix == 3,
                    "newer legal add is not blocked by a tombstone kind=" + remove);

                p = Client(); m = DeadlyDeadlyGoopManager.Current;
                p.Receive(1, false, Op(1, add));
                p.Receive(2, false, Op(2, remove));
                Check(m.Calls.Count == 2 && m.Calls[0] == add && m.Calls[1] == remove
                    && !m.Exists && p.appliedGoopOpPrefix == 2, "in-order add/remove remains live kind=" + remove);

                p = Client(); m = DeadlyDeadlyGoopManager.Current;
                p.Receive(2, false, Op(2, remove));
                GoopOpWire terminal = Op(1, add); terminal.remainingTicks = GoopWire.MissingRemainingTicks;
                p.Receive(1, true, terminal, Op(2, remove));
                Check(m.Calls.Count == 1 && m.Calls[0] == remove && !m.Exists && p.GoopCut() == 2
                    && p.appliedGoopOpPrefix == 2 && p.goopUnresolvedOpIds.Count == 0 && !p.goopRepairPending,
                    "expired add sentinel permits pending removal and settles prefix kind=" + remove);
                p.Receive(3, true, Op(1, add), Op(2, remove));
                Check(m.Calls.Count == 1 && p.goopExpiredDistinctIds == 1,
                    "expired and removed ids stay duplicate-terminal kind=" + remove);

                foreach (byte phase in new byte[] { GoopBaselinePhaseAwaitingParts, GoopBaselinePhaseAwaitingEnd,
                    GoopBaselinePhaseInstalling, GoopBaselinePhaseCommitting })
                {
                    p = Client(); m = DeadlyDeadlyGoopManager.Current;
                    p.clientGoopBaselinePhase = phase;
                    p.Receive(1, false, Op(1, remove));
                    Check(m.Calls.Count == 0 && !p.IsGoopOpApplied(1) && p.goopUnresolvedOpIds.Contains(1),
                        "baseline phase defers removal kind=" + remove + " phase=" + phase);
                    p.clientGoopBaselinePhase = GoopBaselinePhaseIdle;
                    p.Receive(1, true, Op(1, remove));
                    Check(m.Calls.Count == 1 && p.appliedGoopOpPrefix == 1 && !p.goopRepairPending,
                        "baseline gate release retries removal kind=" + remove + " phase=" + phase);
                }
                p = Client(); m = DeadlyDeadlyGoopManager.Current; p.goopSnapshotRequired = true;
                p.Receive(1, false, Op(1, remove));
                Check(m.Calls.Count == 0 && p.goopUnresolvedOpIds.Contains(1) && !p.IsGoopOpApplied(1),
                    "snapshot requirement defers removal kind=" + remove);
                p.goopSnapshotRequired = false;
                p.Receive(1, true, Op(1, remove));
                Check(m.Calls.Count == 1 && p.GoopCut() == 1 && !p.goopRepairPending,
                    "snapshot gate release retries removal kind=" + remove);

                p = Client(); m = DeadlyDeadlyGoopManager.Current; GameManager.Instance.IsLoadingLevel = true;
                p.Receive(1, false, Op(1, remove));
                Check(m.Calls.Count == 0 && !p.IsGoopOpApplied(1) && p.goopUnresolvedOpIds.Contains(1)
                    && p.goopOpsDeferredWhileLoading == 1, "loading removal is repairable kind=" + remove);
                GameManager.Instance.IsLoadingLevel = false;
                p.Receive(1, true, Op(1, remove));
                Check(m.Calls.Count == 1 && p.appliedGoopOpPrefix == 1 && !p.goopRepairPending,
                    "loading release retries removal kind=" + remove);

                p = Client(); m = DeadlyDeadlyGoopManager.Current; p.goopDefinitions.Clear();
                p.Receive(1, false, Op(1, remove));
                if (remove == GoopWire.OpForceClearCell)
                    Check(m.Calls.Count == 1 && p.appliedGoopOpPrefix == 1 && p.goopUnknownDefinitions == 0,
                        "force-clear retains definition-free native path");
                else
                {
                    Check(m.Calls.Count == 0 && p.goopUnknownDefinitions == 1 && !p.IsGoopOpApplied(1)
                        && p.goopUnresolvedOpIds.Contains(1), "unknown definition defers removal kind=" + remove);
                    p.goopDefinitions.Add(m.goopDefinition);
                    p.Receive(1, true, Op(1, remove));
                    Check(m.Calls.Count == 1 && p.GoopCut() == 1, "definition arrival repairs removal kind=" + remove);
                }
                p = Client(); m = DeadlyDeadlyGoopManager.Current;
                if (remove == GoopWire.OpForceClearCell) goopLens.supported = false;
                else DeadlyDeadlyGoopManager.Current = null;
                p.Receive(1, false, Op(1, remove));
                Check(m.Calls.Count == 0 && !p.IsGoopOpApplied(1) && p.goopUnresolvedOpIds.Contains(1),
                    "missing manager or adapter remains repairable kind=" + remove);
                DeadlyDeadlyGoopManager.Current = m; goopLens.supported = true;
                p.Receive(1, true, Op(1, remove));
                Check(m.Calls.Count == 1 && p.GoopCut() == 1, "native owner availability repairs removal kind=" + remove);

                p = Client(); m = DeadlyDeadlyGoopManager.Current; m.ThrowNext = true;
                p.Receive(1, false, Op(1, remove));
                Check(m.Calls.Count == 0 && !p.applyingNetworkGoop && !p.IsGoopOpApplied(1)
                    && p.goopUnresolvedOpIds.Contains(1), "native removal fault preserves scope and hole kind=" + remove);
                p.Receive(1, true, Op(1, remove));
                Check(m.Calls.Count == 1 && !p.applyingNetworkGoop && p.GoopCut() == 1,
                    "native removal fault can retry kind=" + remove);
            }
            foreach (byte add in new byte[] { GoopWire.OpCircle, GoopWire.OpRing, GoopWire.OpLine,
                GoopWire.OpRect, GoopWire.OpAddCell })
            {
                EtgMultiplayerPlugin p = Client(); DeadlyDeadlyGoopManager m = DeadlyDeadlyGoopManager.Current;
                p.Receive(2, false, Op(2, add));
                Check(m.Calls.Count == 1 && m.Exists && p.IsGoopOpApplied(2) && !p.IsGoopOpApplied(1)
                    && p.appliedGoopOpPrefix == 0 && p.GoopCut() == 0 && p.goopUnresolvedOpIds.Contains(1),
                    "new terrain crosses unrelated old hole without clearing it kind=" + add);
                GoopOpWire expired = Op(1, GoopWire.OpCircle); expired.remainingTicks = GoopWire.MissingRemainingTicks;
                p.Receive(1, true, expired);
                Check(m.Calls.Count == 1 && p.appliedGoopOpPrefix == 2 && p.GoopCut() == 2 && !p.goopRepairPending,
                    "settled unrelated hole folds already-live terrain into prefix kind=" + add);
                p = Client(); m = DeadlyDeadlyGoopManager.Current;
                p.goopSnapshotRequired = true; p.clientGoopBaselinePhase = GoopBaselinePhaseInstalling;
                p.Receive(1, false, Op(1, add));
                Check(m.Calls.Count == 1 && m.Exists && p.IsGoopOpApplied(1),
                    "new terrain retains snapshot and install exception kind=" + add);
            }
            foreach (byte transform in new byte[] { GoopWire.OpIgniteCircle, GoopWire.OpFreezeCircle,
                GoopWire.OpElectrifyCircle, GoopWire.OpIgniteLine, GoopWire.OpFreezeLine, GoopWire.OpElectrifyLine })
            {
                EtgMultiplayerPlugin p = Client(); DeadlyDeadlyGoopManager m = DeadlyDeadlyGoopManager.Current;
                p.Receive(2, false, Op(2, transform));
                Check(m.Calls.Count == 0 && p.goopUnresolvedOpIds.Contains(1) && !p.IsGoopOpApplied(2),
                    "existing transformation dependency retained kind=" + transform);
                p.Receive(1, true, Op(1, GoopWire.OpCircle), Op(2, transform));
                Check(m.Calls.Count == 2 && m.Calls[0] == GoopWire.OpCircle && m.Calls[1] == transform
                    && p.appliedGoopOpPrefix == 2, "existing transformation replay order retained kind=" + transform);
            }
        }
#endif
        public static int Main(string[] args)
        {
#if GOOP_HOTPATH
            GoopHotpathCases();
            GoopReceiveSchedulingCases();
            Console.WriteLine("GOOP_HOTPATH checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
#else
#if GOOP_REMOVE_ORDER
            if (args.Length == 1 && args[0] == "--interleaved-remove")
            {
                InterleavedRemoveCases();
                Console.WriteLine("GOOP_INTERLEAVED_REMOVE checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
                return failures == 0 ? 0 : 1;
            }
            if (args.Length == 1 && args[0] == "--remove-order")
            {
                RemoveOrderCases();
                Console.WriteLine("GOOP_REMOVE_ORDER checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
                return failures == 0 ? 0 : 1;
            }
#endif
            EtgMultiplayerPlugin p = Client();
            DeadlyDeadlyGoopManager m = DeadlyDeadlyGoopManager.Current;
            p.Receive(1, false, Op(1, GoopWire.OpCircle), Op(2, GoopWire.OpIgniteCircle), Op(3, GoopWire.OpRemoveCircle));
            Check(m.Calls.Count == 3 && !m.Exists && p.appliedGoopOpPrefix == 3, "create-transform-end product chain");
            p.Receive(2, true, Op(1, GoopWire.OpCircle));
            Check(m.Calls.Count == 3 && !m.Exists, "duplicate create after end cannot resurrect");
            p.Receive(3, true, Op(2, GoopWire.OpFreezeCircle));
            Check(m.Calls.Count == 3, "conflicting applied id cannot mutate");

            p = Client(); m = DeadlyDeadlyGoopManager.Current;
            p.Receive(2, false, Op(2, GoopWire.OpRemoveCircle));
            p.Receive(1, true, Op(1, GoopWire.OpCircle), Op(2, GoopWire.OpRemoveCircle));
            Check(!m.Exists && m.Calls.Count == 2 && m.Calls[0] == GoopWire.OpCircle,
                "lost create repaired before later remove");
            Check(p.goopUnresolvedOpIds.Count == 0 && !p.goopRepairPending, "ordered recovery settles holes");

            p = Client(); m = DeadlyDeadlyGoopManager.Current;
            p.Receive(uint.MaxValue, false, Op(1, GoopWire.OpCircle));
            p.Receive(0, false, Op(2, GoopWire.OpRemoveCircle));
            Check(m.Calls.Count == 2 && !m.Exists, "datagram wrap accepts zero after max");
            int beforeStale = m.Calls.Count;
            p.Receive(uint.MaxValue - 1, false, Op(3, GoopWire.OpCircle));
            Check(m.Calls.Count == beforeStale, "prewrap stale datagram remains stale");

            p = Client(); m = DeadlyDeadlyGoopManager.Current;
            p.Receive(1, false, Op(100000, GoopWire.OpCircle));
            Check(p.goopUnresolvedOpIds.Count <= GoopUnresolvedCapacity && p.goopUnresolvedDropped <= 2,
                "gap scanning bounded by unresolved capacity");
            Check(p.goopBaselineRequested, "gap beyond journal requests snapshot");
            Check(m.Calls.Count == 0, "saturated gap cannot apply later terrain before snapshot");
            for (ulong id = 1; id <= (ulong)GoopUnresolvedCapacity; id++)
            {
                GoopOpWire terminal = Op(id, GoopWire.OpCircle); terminal.remainingTicks = 0;
                p.Receive(1, true, terminal);
            }
            Check(p.goopBaselineRequested && p.goopRepairPending,
                "settling tracked prefix cannot clear untracked snapshot gap");

            p = Client(); m = DeadlyDeadlyGoopManager.Current;
            GoopOpWire expired = Op(1, GoopWire.OpCircle); expired.remainingTicks = 0;
            p.Receive(1, true, expired);
            Check(p.GoopCut() == 1, "expired terminal advances contiguous replay cut");
            p.Receive(2, true, Op(1, GoopWire.OpCircle));
            Check(m.Calls.Count == 0, "expired settled id cannot resurrect via old replay");

            p = Client(); m = DeadlyDeadlyGoopManager.Current;
            GameManager.Instance.IsLoadingLevel = true;
            p.Receive(1, false, Op(1, GoopWire.OpCircle));
            Check(m.Calls.Count == 0 && p.goopUnresolvedOpIds.Contains(1), "loading defers native mutation");
            GameManager.Instance.IsLoadingLevel = false;
            p.Receive(1, true, Op(1, GoopWire.OpCircle));
            Check(m.Calls.Count == 1 && p.goopUnresolvedOpIds.Count == 0, "loading recovery retries");

            p = Client(); m = DeadlyDeadlyGoopManager.Current;
            DeadlyDeadlyGoopManager.Current = null;
            p.Receive(1, false, Op(1, GoopWire.OpCircle));
            Check(p.goopMissingManagerRejects == 1 && !p.IsGoopOpApplied(1), "missing owner is not marked applied");
            DeadlyDeadlyGoopManager.Current = m;
            p.Receive(2, true, Op(1, GoopWire.OpCircle));
            Check(m.Calls.Count == 1, "late manager can repair");

            p = Client(); m = DeadlyDeadlyGoopManager.Current;
            m.ThrowNext = true;
            p.Receive(1, false, Op(1, GoopWire.OpCircle));
            Check(!p.applyingNetworkGoop && p.goopOpApplyFaults == 1 && !p.IsGoopOpApplied(1),
                "native exception restores scope and remains repairable");
            bool scoped = false; m.OnEntry = delegate { scoped = p.applyingNetworkGoop; };
            p.Receive(2, true, Op(1, GoopWire.OpCircle));
            Check(scoped && !p.applyingNetworkGoop, "replay uses controlled native scope");

            p = Client(); m = DeadlyDeadlyGoopManager.Current;
            m.goopDefinition.usesLifespan = true;
            GoopOpWire aged = Op(1, GoopWire.OpCircle); aged.remainingTicks = 2 * GoopWire.TicksPerSecond;
            p.Receive(1, true, aged);
            Check(Math.Abs(m.Age - 3) < .01f, "replay uses remaining lifetime instead of restarting");

            p = Client(); m = DeadlyDeadlyGoopManager.Current; p.hosting = true;
            for (int i = 0; i < 700; i++)
                GoopRecord(p, m, GoopWire.OpCircle, 1, 1, 2, 0, 0, GoopWire.SourceCauseNone, false);
            Check(p.goopJournal.Count <= GoopJournalCapacity + GoopJournalPruneSlack && p.sent.Count == 0,
                "capture immediately journals before paced send");
            p.TickGoop();
            Check(p.sent.Count == GoopLiveDatagramsPerFrame && p.baselines == 1, "saturation paced and baseline offered");
            int ticks = 0;
            while (p.goopBatch.Count != 0 && ticks++ < 100) { int n = p.sent.Count; p.TickGoop(); Check(p.sent.Count - n <= 2, "flush budget " + ticks); }
            Check(p.goopBatch.Count == 0, "paced batch eventually drains");
            int count = m.Calls.Count;
            p.Receive(1, true, Op(1000, GoopWire.OpCircle));
            Check(m.Calls.Count == count, "host never consumes client apply path");
            Console.WriteLine("GOOP_OPS checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
#endif
        }
    }
}
