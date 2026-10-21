using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public static class Time { public static float unscaledTime; }
}
public class GameManager { public static GameManager Instance = new GameManager(); public bool IsLoadingLevel; }
public class GoopDefinition { public bool usesLifespan; public float lifespan = 5, fadePeriod; }
public class DeadlyDeadlyGoopManager
{
    public static DeadlyDeadlyGoopManager Current;
    public GoopDefinition goopDefinition = new GoopDefinition();
    public readonly List<byte> Calls = new List<byte>();
    public bool Exists, ThrowNext;
    public float Age;
    public Action OnEntry;
    public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(GoopDefinition d) { return Current; }
    private void Enter(byte kind)
    {
        if (ThrowNext) { ThrowNext = false; throw new InvalidOperationException("native-boundary-fault"); }
        if (OnEntry != null) OnEntry();
        Calls.Add(kind);
        if (kind == EtgMultiplayer.GoopWire.OpCircle) Exists = true;
        if (kind == EtgMultiplayer.GoopWire.OpRemoveCircle) Exists = false;
    }
    // Signatures mirror the shipping Assembly-CSharp, optional parameters included, so the
    // extracted product members bind exactly as they do against the real type.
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
}
namespace EtgMultiplayer
{
    // Only native storage, catalog and transport boundaries are stand-ins.
    partial class EtgMultiplayerPlugin
    {
        const byte ProtocolRevision = WireProtocol.Revision;
        bool hosting, sessionStarted = true, applyingNetworkGoop;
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
        bool goopDeferredPrompt, goopRepairExhausted, goopRepairPending, goopBaselineRequested;
        long goopSourceCauseZeroCaptured, goopSourceCauseReplays, goopCauseFormUnknowns;
        string goopRepairReason;
        List<byte[]> sent = new List<byte[]>();
        int baselines;
        void LogBoth(string text) { }
        void TickGoopDefinitions() { }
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
        void RequestGoopBaseline(string reason) { goopBaselineRequested = true; }
        // #253 fixture boundaries: the repair bookkeeping and floor-end residual are covered by
        // the dedicated convergence suite; this fixture only needs the symbols to compile.
        void NoteGoopDefinitionNeed() { }
        void CheckGoopRepairResidual() { }
        ushort GoopDefinitionIndexFor(GoopDefinition d) { return (ushort)goopDefinitions.IndexOf(d); }
        GoopDefinition GoopDefinitionByIndex(ushort i) { return i < goopDefinitions.Count ? goopDefinitions[i] : null; }
        int GoopNativeAgeCells(DeadlyDeadlyGoopManager m, GoopOpWire op, float age, float life) { m.Age = age; return 1; }

        static int checks, failures;
        static void Check(bool ok, string name) { checks++; if (!ok) failures++; Console.WriteLine((ok ? "PASS " : "FAIL ") + name); }
        static EtgMultiplayerPlugin Client()
        {
            Time.unscaledTime = 1;
            GameManager.Instance = new GameManager();
            DeadlyDeadlyGoopManager.Current = new DeadlyDeadlyGoopManager();
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.goopDefinitions.Add(DeadlyDeadlyGoopManager.Current.goopDefinition);
            return p;
        }
        static GoopOpWire Op(ulong id, byte kind)
        {
            return new GoopOpWire { opId = id, kind = kind, tick = 1, remainingTicks = GoopWire.EternalRemainingTicks,
                ax = 1, ay = 1, bx = 2, by = 2, cx = 1 };
        }
        void Receive(uint sequence, bool replay, params GoopOpWire[] ops)
        {
            HandleGoopOps(GoopWire.BuildOps(new List<GoopOpWire>(ops), sequence, 1, replay, ProtocolRevision));
        }
        public static int Main()
        {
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
        }
    }
}
