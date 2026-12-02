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
    partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private bool hosting = true;
        private bool applyingNetworkGoop;
        private bool goopNativeInstalling;
        private int goopPrimitiveDepth, goopTransformDepth, goopAddPointsDepth, goopAddPositionDepth,
            goopForceClearDepth, goopCellReplayGuard;
        private bool goopRemoveCellPublishable, goopForceClearPublishable, goopPrimitiveChanged;
        private long goopNativeCellForceClears, goopNativeCellRemoves, goopCellRmForceClear,
            goopCellRmReadd, goopCellRmOp4, goopCellRmOther, goopCellRmAbsent,
            goopLocalAuthorRejects, goopCellApplySuppressed, goopCellInstallSuppressed,
            goopCellPublishedAdd, goopCellPublishedRemove, goopCellPublishedIgnite, goopCellPublishedForceClear,
            goopCellNoDefinition, goopDefinitionOverflow, goopExpiredReplayRejects;
        private uint goopHostTick = 1u;
        private ulong nextGoopOpId = 1UL;
        private float goopFlushAt = -1f;
        private bool goopCutCollecting;
        private readonly List<GoopOp> goopBatch = new List<GoopOp>();
        private readonly List<GoopOp> goopJournal = new List<GoopOp>();
        private const int GoopJournalCapacity = 512;
        private const int GoopJournalPruneSlack = 64;
        private readonly List<GoopDefinition> goopDefinitions = new List<GoopDefinition>();
        public bool mockAdapterSupported = true;

        private readonly Dictionary<int, byte[]> pendingEnvironmentReplays = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, float> pendingEnvironmentReplayAt = new Dictionary<int, float>();
        private readonly Dictionary<int, float> pendingEnvironmentReplayDeferredAt = new Dictionary<int, float>();
        private readonly Dictionary<int, int> pendingEnvironmentReplayAttempts = new Dictionary<int, int>();
        private readonly Dictionary<int, float> pendingEnvironmentReplayFirstAt = new Dictionary<int, float>();
        private readonly Dictionary<int, uint> pendingEnvironmentReplayEpoch = new Dictionary<int, uint>();
        private readonly Dictionary<int, int> pendingEnvironmentReplayFloor = new Dictionary<int, int>();
        private uint sessionEpoch = 1u;
        private int myFloor = 2;
        private int environmentReplaysDeferred, environmentReplaysPendingMax;

        private ushort GoopDefinitionIndexFor(GoopDefinition definition)
        {
            int idx = goopDefinitions.IndexOf(definition);
            if (idx >= 0) return (ushort)idx;
            goopDefinitions.Add(definition);
            return (ushort)(goopDefinitions.Count - 1);
        }

        private void NoteGoopCutManagerOp(DeadlyDeadlyGoopManager manager, ulong opId) { }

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

            // 1. DeferEnvironmentReplay backoff checks: attempts 1..7 use 0.25s, attempts >= 8 back off to 5.0s.
            byte[] pkt = new byte[40];
            for (int attempt = 1; attempt <= 7; attempt++)
            {
                Time.unscaledTime = 100f + attempt * 0.4f;
                p.DeferEnvironmentReplay(9001, pkt);
                float scheduled = p.pendingEnvironmentReplayAt[9001];
                check(Math.Abs((scheduled - Time.unscaledTime) - 0.25f) < 0.001f,
                    "defer-fast-attempt-" + attempt);
            }
            for (int attempt = 8; attempt <= 12; attempt++)
            {
                Time.unscaledTime = 110f + attempt * 5.0f;
                p.DeferEnvironmentReplay(9001, pkt);
                float scheduled = p.pendingEnvironmentReplayAt[9001];
                check(Math.Abs((scheduled - Time.unscaledTime) - 5.0f) < 0.001f,
                    "defer-slow-backoff-attempt-" + attempt);
            }

            // 2. ForceClearGoopsInCell with 0 managers -> 0 OpForceClearCell emitted.
            DeadlyDeadlyGoopManager.AllGoops.Clear();
            p.goopBatch.Clear();
            p.goopCellPublishedForceClear = 0;
            for (int i = 0; i < 1000; i++)
                DeadlyDeadlyGoopManager.ForceClearGoopsInCell(new IntVector2(i % 20, i / 20));
            check(p.goopBatch.Count == 0 && p.goopCellPublishedForceClear == 0 && p.goopNativeCellForceClears == 1000,
                "force-clear-zero-managers-emits-zero-ops");

            // 3. ForceClearGoopsInCell on live manager with ONLY empty cells -> 0 OpForceClearCell emitted.
            DeadlyDeadlyGoopManager mgr = new DeadlyDeadlyGoopManager();
            mgr.activeCells.Add(new IntVector2(99, 99));
            DeadlyDeadlyGoopManager.AllGoops.Add(mgr);
            for (int i = 0; i < 1000; i++)
                DeadlyDeadlyGoopManager.ForceClearGoopsInCell(new IntVector2(i % 10, i / 10));
            check(p.goopBatch.Count == 0 && p.goopCellPublishedForceClear == 0 && p.goopCellRmForceClear == 1000,
                "force-clear-empty-cells-emits-zero-ops");

            // 4. ForceClearGoopsInCell hitting at least 1 occupied cell -> emits 1 OpForceClearCell!
            DeadlyDeadlyGoopManager.ForceClearGoopsInCell(new IntVector2(99, 99));
            check(p.goopBatch.Count == 1 && p.goopCellPublishedForceClear == 1
                && p.goopBatch[0].op == GoopWire.OpForceClearCell
                && (int)p.goopBatch[0].ax == 99 && (int)p.goopBatch[0].ay == 99,
                "force-clear-occupied-cell-emits-one-op");

            // 5. Unsupported adapter fail-open -> still publishes OpForceClearCell.
            p.mockAdapterSupported = false;
            DeadlyDeadlyGoopManager.ForceClearGoopsInCell(new IntVector2(5, 6));
            check(p.goopBatch.Count == 2 && p.goopCellPublishedForceClear == 2
                && p.goopBatch[1].op == GoopWire.OpForceClearCell,
                "force-clear-unsupported-adapter-fail-open");

            // 6. Regular RemoveGoopPosition outside ForceClear depth keeps normal OpRemoveCell behavior.
            p.mockAdapterSupported = true;
            p.hosting = true;
            p.sessionStarted = true;
            p.applyingNetworkGoop = false;
            p.goopNativeInstalling = false;
            GoopRemovePositionPrefix(mgr, new IntVector2(99, 99));
            check(p.goopRemoveCellPublishable, "normal-remove-occupied-cell-publishable");
            GoopRemovePositionPrefix(mgr, new IntVector2(1, 1));
            check(!p.goopRemoveCellPublishable, "normal-remove-absent-cell-suppressed");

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
