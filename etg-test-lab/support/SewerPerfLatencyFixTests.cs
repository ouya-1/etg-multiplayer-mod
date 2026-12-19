using System;
using System.Collections.Generic;
using UnityEngine;
using EtgMultiplayer;

namespace UnityEngine
{
    public static class Time
    {
        public static float unscaledTime;
    }
}

public static class BraveTime
{
    public static float ScaledTimeSinceStartup { get { return Time.unscaledTime; } }
}

public struct IntVector2 : IEquatable<IntVector2>
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
    public bool Equals(IntVector2 other) { return x == other.x && y == other.y; }
    public override bool Equals(object obj) { return obj is IntVector2 && Equals((IntVector2)obj); }
    public override int GetHashCode() { return (x * 397) ^ y; }
}

public class GoopDefinition { }

public class DeadlyDeadlyGoopManager
{
    public GoopDefinition goopDefinition = new GoopDefinition();
    public readonly HashSet<IntVector2> activeCells = new HashSet<IntVector2>();
    public static readonly List<DeadlyDeadlyGoopManager> AllGoops = new List<DeadlyDeadlyGoopManager>();

    public static void ForceClearGoopsInCell(IntVector2 cellPos)
    {
        EtgMultiplayerPlugin.GoopForceClearPrefix(cellPos);
        try
        {
            for (int i = 0; i < AllGoops.Count; i++)
            {
                DeadlyDeadlyGoopManager mgr = AllGoops[i];
                if (mgr == null) continue;
                EtgMultiplayerPlugin.GoopRemovePositionPrefix(mgr, cellPos);
            }
        }
        finally
        {
            EtgMultiplayerPlugin.GoopForceClearPostfix(cellPos);
        }
    }
}

public class GoopOp
{
    public int references;
    public bool friendlySource;
    public float burnRefreshSeconds;
    public void Release(Stack<GoopOp> pool) { throw new InvalidOperationException("Unexpected journal trim"); }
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

namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerGoopState
    {
        internal readonly GoopCaptureReplayCore Capture = new GoopCaptureReplayCore();
        internal readonly List<GoopOp> goopBatch = new List<GoopOp>();
        internal readonly List<GoopOp> goopJournal = new List<GoopOp>();
        internal readonly Stack<GoopOp> goopFreeCells = new Stack<GoopOp>();
        internal bool applyingNetworkGoop;
        internal int goopCellReplayGuard;
        internal long goopCellRmForceClear, goopCellRmReadd, goopCellRmOp4, goopCellRmOther, goopCellRmAbsent,
            goopLocalAuthorRejects, goopCellApplySuppressed, goopCellInstallSuppressed, goopGlobalClearWatermark,
            goopCellPublishedAdd, goopCellPublishedRemove, goopCellPublishedIgnite, goopCellPublishedForceClear, goopCellNoDefinition;
    }

    internal static class GoopDefinitionCatalog
    {
        internal static ushort IndexFor(EtgMultiplayerGoopState state, GoopDefinition definition)
        { throw new InvalidOperationException("Force clear must not need a definition"); }
    }

    partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private bool hosting = true;
        private bool goopNativeInstalling;
        private long goopNativeCellForceClears, goopNativeCellRemoves;
        private readonly EtgMultiplayerGoopState goopState = new EtgMultiplayerGoopState();
        internal struct GoopLiveJournalPort
        {
            internal readonly EtgMultiplayerGoopState State;
            internal GoopLiveJournalPort(EtgMultiplayerPlugin owner) { State = owner.goopState; }
            internal const int LiveLimit = GoopLiveLimit, JournalCapacity = GoopJournalCapacity, PruneSlack = GoopJournalPruneSlack;
            internal uint HostTick { get { return 1; } }
            internal bool Friendly { get { return false; } }
            internal bool CutActive { get { return false; } }
            internal void NoteCutMutation(DeadlyDeadlyGoopManager manager) { throw new InvalidOperationException("Unexpected cut"); }
            internal static float TransformLifespan(byte op, GoopDefinition definition) { throw new InvalidOperationException("Unexpected transform"); }
        }
        public bool mockAdapterSupported = true;

        private sealed class ReplayState
        {
            internal readonly Dictionary<int, byte[]> pendingEnvironmentReplays = new Dictionary<int, byte[]>();
            internal readonly Dictionary<int, float> pendingEnvironmentReplayAt = new Dictionary<int, float>();
            internal readonly Dictionary<int, float> pendingEnvironmentReplayDeferredAt = new Dictionary<int, float>();
            internal readonly Dictionary<int, int> pendingEnvironmentReplayAttempts = new Dictionary<int, int>();
            internal readonly Dictionary<int, float> pendingEnvironmentReplayFirstAt = new Dictionary<int, float>();
            internal readonly Dictionary<int, uint> pendingEnvironmentReplayEpoch = new Dictionary<int, uint>();
            internal readonly Dictionary<int, int> pendingEnvironmentReplayFloor = new Dictionary<int, int>();
            internal int environmentReplaysDeferred, environmentReplaysPendingMax;
        }
        private readonly ReplayState environmentState = new ReplayState();
        private uint sessionEpoch = 1u;
        private int myFloor = 2;
        private void NoteGoopCutManagerMutation(DeadlyDeadlyGoopManager manager) { throw new InvalidOperationException("Unexpected mutation"); }

        private bool GoopNativeCellState(DeadlyDeadlyGoopManager manager, IntVector2 cell, out bool exists, out bool onFire)
        {
            exists = false;
            onFire = false;
            if (!mockAdapterSupported || manager == null) return false;
            exists = manager.activeCells.Contains(cell);
            return true;
        }

        public static void RunExtractedChecks()
        {
            int checks = 0;
            Action<bool, string> check = delegate(bool cond, string name)
            {
                if (!cond) throw new InvalidOperationException("FAIL " + name);
                checks++;
            };

            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            Instance = p;
            var state = p.goopState;

            // 1. DeferEnvironmentReplay backoff checks: attempts 1..7 use 0.25s, attempts >= 8 back off to 5.0s.
            byte[] pkt = new byte[40];
            for (int attempt = 1; attempt <= 7; attempt++)
            {
                Time.unscaledTime = 100f + attempt * 0.4f;
                p.DeferEnvironmentReplay(9001, pkt);
                float scheduled = p.environmentState.pendingEnvironmentReplayAt[9001];
                check(Math.Abs((scheduled - Time.unscaledTime) - 0.25f) < 0.001f,
                    "defer-fast-attempt-" + attempt);
            }
            for (int attempt = 8; attempt <= 12; attempt++)
            {
                Time.unscaledTime = 110f + attempt * 5.0f;
                p.DeferEnvironmentReplay(9001, pkt);
                float scheduled = p.environmentState.pendingEnvironmentReplayAt[9001];
                check(Math.Abs((scheduled - Time.unscaledTime) - 5.0f) < 0.001f,
                    "defer-slow-backoff-attempt-" + attempt);
            }

            // 2. ForceClearGoopsInCell with 0 managers -> 0 OpForceClearCell emitted.
            DeadlyDeadlyGoopManager.AllGoops.Clear();
            state.goopBatch.Clear();
            state.goopCellPublishedForceClear = 0;
            for (int i = 0; i < 1000; i++)
                DeadlyDeadlyGoopManager.ForceClearGoopsInCell(new IntVector2(i % 20, i / 20));
            check(state.goopBatch.Count == 0 && state.goopCellPublishedForceClear == 0 && p.goopNativeCellForceClears == 1000,
                "force-clear-zero-managers-emits-zero-ops");

            // 3. ForceClearGoopsInCell on live manager with ONLY empty cells -> 0 OpForceClearCell emitted.
            DeadlyDeadlyGoopManager mgr = new DeadlyDeadlyGoopManager();
            mgr.activeCells.Add(new IntVector2(99, 99));
            DeadlyDeadlyGoopManager.AllGoops.Add(mgr);
            for (int i = 0; i < 1000; i++)
                DeadlyDeadlyGoopManager.ForceClearGoopsInCell(new IntVector2(i % 10, i / 10));
            check(state.goopBatch.Count == 0 && state.goopCellPublishedForceClear == 0 && state.goopCellRmForceClear == 1000,
                "force-clear-empty-cells-emits-zero-ops");

            // 4. ForceClearGoopsInCell hitting at least 1 occupied cell -> emits 1 OpForceClearCell!
            DeadlyDeadlyGoopManager.ForceClearGoopsInCell(new IntVector2(99, 99));
            check(state.goopBatch.Count == 1 && state.goopCellPublishedForceClear == 1
                && state.goopBatch[0].op == GoopWire.OpForceClearCell
                && (int)state.goopBatch[0].ax == 99 && (int)state.goopBatch[0].ay == 99,
                "force-clear-occupied-cell-emits-one-op");

            // 5. Unsupported adapter fail-open -> still publishes OpForceClearCell.
            p.mockAdapterSupported = false;
            DeadlyDeadlyGoopManager.ForceClearGoopsInCell(new IntVector2(5, 6));
            check(state.goopBatch.Count == 2 && state.goopCellPublishedForceClear == 2
                && state.goopBatch[1].op == GoopWire.OpForceClearCell,
                "force-clear-unsupported-adapter-fail-open");

            // 6. Regular RemoveGoopPosition outside ForceClear depth keeps normal OpRemoveCell behavior.
            p.mockAdapterSupported = true;
            p.hosting = true;
            p.sessionStarted = true;
            state.applyingNetworkGoop = false;
            p.goopNativeInstalling = false;
            GoopRemovePositionPrefix(mgr, new IntVector2(99, 99));
            check(state.Capture.RemoveCellPublishable, "normal-remove-occupied-cell-publishable");
            GoopRemovePositionPrefix(mgr, new IntVector2(1, 1));
            check(!state.Capture.RemoveCellPublishable, "normal-remove-absent-cell-suppressed");

            Console.WriteLine("EXTRACTED_CHECKS=" + checks);
        }
    }
}

public static class Program
{
    public static int Main(string[] args)
    {
        EtgMultiplayer.EtgMultiplayerPlugin.RunExtractedChecks();
        return 0;
    }
}
