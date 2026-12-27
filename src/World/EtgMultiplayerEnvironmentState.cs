using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class EnvironmentReplayQueueCore
    {
        private long environmentColumnRegressions;
        private long environmentSendsPaced;
        private int pendingHostEnvironmentCount;
        private int pendingHostEnvironmentCursor;
        private int environmentReplaysThisFrame;
        private bool replayingTableFlip;
        private FlippableCover playerTableFlipSource;
        private bool replayingTrap;
        private bool replayingEnvironment;
        private bool replayingChestFuse;
        private uint terminalAudience;

        internal long ColumnRegressions { get { return environmentColumnRegressions; } }
        internal long PacedSends { get { return environmentSendsPaced; } }
        internal int PendingCount { get { return pendingHostEnvironmentCount; } }
        internal int HostCursor { get { return pendingHostEnvironmentCursor; } }
        internal int RemainingReplays { get { return environmentReplaysThisFrame; } }
        internal bool ReplayingTableFlip { get { return replayingTableFlip; } }
        internal FlippableCover PlayerTableFlipSource { get { return playerTableFlipSource; } }
        internal bool ReplayingTrap { get { return replayingTrap; } }
        internal bool ReplayingEnvironment { get { return replayingEnvironment; } }
        internal bool ReplayingChestFuse { get { return replayingChestFuse; } }
        internal uint TerminalAudience { get { return terminalAudience; } }

        internal void HostRequestQueued() { pendingHostEnvironmentCount++; }

        internal void SkipHostQueue()
        {
            // A crest-only scan wraps on the next probe, not on the skip itself.
            pendingHostEnvironmentCursor++;
        }

        internal void WrapHostCursor(int queueCount)
        {
            if (pendingHostEnvironmentCursor >= queueCount) pendingHostEnvironmentCursor = 0;
        }

        internal void HostRequestDequeued(int queueCount)
        {
            pendingHostEnvironmentCount--;
            pendingHostEnvironmentCursor++;
            WrapHostCursor(queueCount);
        }

        internal void DiscardHostRequests(int count)
        {
            pendingHostEnvironmentCount -= count;
            if (pendingHostEnvironmentCount < 0) pendingHostEnvironmentCount = 0;
        }

        internal void ClearHostQueue()
        {
            pendingHostEnvironmentCount = 0;
            pendingHostEnvironmentCursor = 0;
        }

        internal void BeginReceiveFrame() { environmentReplaysThisFrame = EtgMultiplayerPlugin.EnvironmentReplaysPerFrame; }
        internal void BeginEnvironmentTick() { environmentReplaysThisFrame = 1; }
        internal void ConsumeReplay() { environmentReplaysThisFrame--; }
        internal void RecordPacedSend() { environmentSendsPaced++; }
        internal void RecordColumnRegression() { environmentColumnRegressions++; }
        internal void ClearColumnRegressions() { environmentColumnRegressions = 0; }
        internal void TerminalPeerChanged() { terminalAudience++; }
        internal void ClearTerminalAudience() { terminalAudience = 0; }

        internal void BeginTableFlip(FlippableCover table, bool byPlayer)
        {
            playerTableFlipSource = byPlayer ? table : null;
        }

        internal void RestoreTableFlipSource(FlippableCover previous) { playerTableFlipSource = previous; }

        // Nested replays restore their saved flag. Non-nested paths always clear it.
        internal void BeginTableReplay() { replayingTableFlip = true; }
        internal void EndTableReplay(bool previous = false) { replayingTableFlip = previous; }
        internal void BeginTrapReplay() { replayingTrap = true; }
        internal void EndTrapReplay(bool previous = false) { replayingTrap = previous; }
        internal void BeginEnvironmentReplay() { replayingEnvironment = true; }
        internal void EndEnvironmentReplay(bool previous = false) { replayingEnvironment = previous; }
        internal void BeginChestFuseReplay() { replayingChestFuse = true; }
        internal void EndChestFuseReplay() { replayingChestFuse = false; }

        internal void ClearFloorReplay()
        {
            replayingTableFlip = false;
            playerTableFlipSource = null;
            replayingEnvironment = false;
            replayingChestFuse = false;
        }
    }

    internal sealed class EtgMultiplayerEnvironmentState
    {
        internal readonly EnvironmentReplayQueueCore replayQueue = new EnvironmentReplayQueueCore();
        internal readonly HashSet<int> completedMimicChestSources = new HashSet<int>();
        internal readonly HashSet<int> completedMimicPedestalSources = new HashSet<int>();

        // Diagnostics: cracked-after-broken column packets the regression gate
        // refused. Non-zero only on a broken/reordered host.
        internal long environmentColumnRegressions { get { return replayQueue.ColumnRegressions; } }

        internal readonly Dictionary<int, uint> tableRevisions = new Dictionary<int, uint>();
        internal readonly Dictionary<int, byte> tableDirections = new Dictionary<int, byte>();
        internal readonly Dictionary<int, Vector2> tableFlipPositions = new Dictionary<int, Vector2>();
        internal readonly Dictionary<int, byte> tablePushAuthors = new Dictionary<int, byte>();
        internal readonly Dictionary<int, uint> tablePendingPushRevisions = new Dictionary<int, uint>();
        internal readonly Dictionary<int, float> tableFlipSentAt = new Dictionary<int, float>();
        internal readonly EtgMultiplayerPlugin.EnvironmentLedger environmentStates =
            new EtgMultiplayerPlugin.EnvironmentLedger();

        internal readonly EtgMultiplayerPlugin.EnvironmentDue flipDue = new EtgMultiplayerPlugin.EnvironmentDue();
        internal uint scannedAudience;
        internal int scannedPeerCount;
        internal int environmentSweepResetGen;
        internal readonly Dictionary<int, byte[]> pendingEnvironmentStates = new Dictionary<int, byte[]>();
        internal readonly Dictionary<int, byte[]> pendingTableFlips = new Dictionary<int, byte[]>();
        internal readonly Dictionary<int, float> pendingTableFlipRetryAt = new Dictionary<int, float>();
        internal readonly List<KeyValuePair<int, byte[]>> pendingEnvironmentScratch = new List<KeyValuePair<int, byte[]>>();
        internal readonly List<KeyValuePair<int, byte[]>> pendingTableFlipScratch = new List<KeyValuePair<int, byte[]>>();

        internal readonly List<KeyValuePair<int, Vector2>> environmentFlipBroadcastScratch = new List<KeyValuePair<int, Vector2>>();
        internal readonly Dictionary<int, float> environmentFlipConvergenceUntil = new Dictionary<int, float>();
        internal readonly Dictionary<int, uint> environmentFlipConvergenceRevision = new Dictionary<int, uint>();
        internal int environmentFlipBroadcastCursor, environmentPushCursor;

        internal readonly Dictionary<uint, EtgMultiplayerPlugin.ClientEnvironmentRequest> pendingEnvironmentRequests =
            new Dictionary<uint, EtgMultiplayerPlugin.ClientEnvironmentRequest>();

        internal readonly Dictionary<uint, EtgMultiplayerPlugin.ChestKeyEscrow> chestKeyEscrows =
            new Dictionary<uint, EtgMultiplayerPlugin.ChestKeyEscrow>();
        internal readonly EtgMultiplayerEnvTransactionCursor environmentRequestCursor = new EtgMultiplayerEnvTransactionCursor();

        internal float environmentSendTokens = EtgMultiplayerPlugin.EnvironmentSendBurst;
        internal float environmentSendTokenAt;
        internal readonly List<byte[]> pendingEnvironmentSends = new List<byte[]>();

        internal long environmentSendsPaced { get { return replayQueue.PacedSends; } }

        internal long environmentRequestRetries;
        internal long environmentRequestExpired;
        internal long environmentRequestAcks;
        internal long environmentRequestUnknown;
        // P2-2: how many times a floor change reset the client transaction counter and the
        // per-connection ledgers together.  Non-zero after a floor transition proves the two
        // halves of the transaction namespace shared their lifecycle.
        internal long environmentRequestCounterResets;
        internal long environmentTerminalReplies;
        internal long tablePushReports;
        internal long environmentUnknownReplies;
        // 第 26 轮（裁定 #15 选项 C）：主机**本帧解析不出**该 id 时回 Busy 的次数（与真·Unknown 分开记）。
        internal long environmentResolveBusyReplies;
        // 第 26 轮：`AnswersWithoutWork` 因负缓存（`environmentIndexMissingUntil`）命中的次数。
        internal long environmentNoWorkMissingCache;

        // Live environment objects keyed by their stable id.  A lookup first
        // consults this index; only a miss runs one scene scan, which also
        // refreshes the index for every object of the same kind.  Destroyed or
        // pool-reused entries are detected by re-deriving the id before use.
        internal readonly Dictionary<int, Component> environmentIndex = new Dictionary<int, Component>();
        internal readonly Dictionary<int, float> environmentIndexMissingUntil = new Dictionary<int, float>();

        // R6-P14: the query-cache side of the environment index.  `environmentIdIndexSeeded`
        // counts entries the single per-kind scene walk put into the id index,
        // `environmentListWalkItems` counts the EnvironmentId computations the linear search
        // still performs (each of which does a room lookup), and the invalidation/table-move
        // counters are the dirty updates for objects whose pose changed under our own hands.
        internal long environmentIdIndexSeeded;
        internal long environmentListWalkItems;
        // #1447：environmentIndexInvalidated 已退役——桌子与可破坏物身份均已冻结（移动不再使旧 id 失效），
        // 销毁对象的过期条目按需在查表时惰性驱逐并记入 environmentIndexStale（/st），冻结表修剪记入 :fzP。
        internal long environmentTableReindexes;
        internal readonly Dictionary<int, int> environmentTableIdByInstance = new Dictionary<int, int>();

        internal readonly Dictionary<int, EtgMultiplayerPlugin.FrozenEnvironmentId> environmentFrozenIdByInstance =
            new Dictionary<int, EtgMultiplayerPlugin.FrozenEnvironmentId>();
        internal readonly Dictionary<Chest, EtgMultiplayerPlugin.ChestTerminalView> chestTerminalViews =
            new Dictionary<Chest, EtgMultiplayerPlugin.ChestTerminalView>();
        internal readonly Dictionary<int, int> chestFrozenIdByInstance = new Dictionary<int, int>(256);
        internal readonly Dictionary<int, int> chestIdAliases = new Dictionary<int, int>(64);
        internal readonly Dictionary<int, Vector2> confirmedChestOpenPositions = new Dictionary<int, Vector2>();
        internal readonly Dictionary<int, float> pendingUnlockedChestOpens = new Dictionary<int, float>();
        internal readonly HashSet<int> hostOpeningChestInstances = new HashSet<int>();
        internal readonly HashSet<uint> settledChestKeyTxnTombstones = new HashSet<uint>();
        internal readonly List<uint> chestKeyEscrowCleanupScratch = new List<uint>();
        internal float chestDiagLogAt;

        internal readonly HashSet<int> environmentFrozenIdLiveScratch = new HashSet<int>();
        internal readonly List<int> environmentFrozenIdKeyScratch = new List<int>();
        internal readonly HashSet<int> environmentMissLoggedIds = new HashSet<int>();

        // 第 27 轮诊断（只读、有界）：miss 现场的"实例 → 冻结 id @ 位置"逐条点名。存在的唯一理由是把
        // F.168 ⑯/⑲ 的两个悬案从推断变成证据 —— ①请求 id 与主机同一具实例的冻结 id 是否分叉；
        // ②`ENV-IDS` 里的重复 id 是"同一具登记两次"（旧键未清）还是"两具撞哈希"。两者都只能看逐实例读数。
        // 复用缓冲，稳态零分配；调用点已被 `environmentMissLoggedIds` 按 id 限流（每层 ≤8 条）。
        internal readonly HashSet<int> environmentIdDetailSeen = new HashSet<int>();
        internal readonly List<int> environmentIdDetailDupes = new List<int>();

        internal long environmentIdDetailDumps;
        // 解析失败的现场（`FindEnvironmentObject` 每次调用开头重置、miss 时读）：只为那行一次性诊断存在，
        // 都是 int/bool 存储，不分配。
        internal int environmentResolveListLive;
        internal int environmentResolveNearestX1000 = -1;
        internal bool environmentResolveIndexStale;
        internal long environmentFrozenIdHits;
        internal long environmentFrozenIdPruned;
        internal long environmentFrozenIdOverflows;
        internal long environmentResolveMisses;

        // Missing identities are retried within a bounded episode, never rebound by proximity.
        internal readonly Dictionary<int, int> pendingTableFlipAttempts = new Dictionary<int, int>();
        internal readonly Dictionary<int, float> pendingTableFlipFirstAt = new Dictionary<int, float>();

        internal long tableFlipsGaveUp;
        internal int environmentTableFlipsGiveUpLogged;

        internal byte environmentResolveSource;

        internal readonly EnvironmentWarmupCore warmup = new EnvironmentWarmupCore();
        internal readonly List<int> environmentIdsDumpScratch = new List<int>();
        internal readonly List<string> environmentProbeNameScratch = new List<string>();
        internal readonly List<string> environmentProbeEntryScratch = new List<string>();
        internal long environmentIdsDumpSkips;
        // R3（第 20 轮裁定）：同一个 id 的排队重放尝试次数与首次尝试时刻 ⇒ "8 次 / 2 秒"的热循环上限。
        internal readonly Dictionary<int, int> pendingEnvironmentReplayAttempts = new Dictionary<int, int>();
        internal readonly Dictionary<int, float> pendingEnvironmentReplayFirstAt = new Dictionary<int, float>();

        internal long environmentReplaysGaveUp;
        internal int environmentReplaysGiveUpLogged;

        // 诊断修正（第 20 轮）：miss 时"这个 id 曾有过负缓存条目、但已过期"（= 重试间隔超过 0.5s 窗口）。
        internal bool environmentResolveCacheExpired;
        internal long environmentIndexHits;
        internal long environmentIndexScans;
        internal long environmentIndexMisses;
        internal long environmentIndexStale;
        internal readonly Dictionary<string, float> environmentLogLast = new Dictionary<string, float>();
        internal readonly EnvironmentLogSuppressionCore logSuppression = new EnvironmentLogSuppressionCore();

        // Per-floor cached object lists.  FindObjectsOfType walks the whole
        // scene graph (~4.6ms per call measured on a live floor), so lookups
        // read these instead and only rebuild on a miss, rate limited.
        internal readonly List<MinorBreakable> minorList = new List<MinorBreakable>();
        internal readonly List<MajorBreakable> majorList = new List<MajorBreakable>();
        internal readonly List<BreakableObject> breakableList = new List<BreakableObject>();
        internal readonly List<FlippableCover> tableList = new List<FlippableCover>();
        internal readonly HashSet<Component> environmentSceneObjects = new HashSet<Component>();

        // Per-kind warm-up and cooldown: a miss for pots must never pay for a
        // scene walk over tables, majors and breakables as well.  Measured at
        // ~4.6ms per FindObjectsOfType on a live floor, so the four-in-one
        // rebuild used to cost ~20ms in a single frame.
        internal readonly bool[] environmentKindWarm = new bool[8];
        internal readonly float[] environmentKindNextRebuildAt = new float[8];
        internal long environmentIndexRebuilds;

        internal EtgMultiplayerPlugin.PendingEnvironmentRequest resolvingEnvironmentTrap;

        internal readonly List<EtgMultiplayerPlugin.HostEnvironmentQueue> pendingHostEnvironmentRequests =
            new List<EtgMultiplayerPlugin.HostEnvironmentQueue>();
        internal int pendingHostEnvironmentCount { get { return replayQueue.PendingCount; } }
        internal int pendingHostEnvironmentCursor { get { return replayQueue.HostCursor; } }

        internal long environmentRequestsDeferred;
        internal long environmentRequestDuplicates;
        internal long environmentAcksSent;
        internal long environmentQueueRejects;
        // Requests answered in the pump from the terminal-state ledger instead
        // of occupying a deferred-apply slot (plan 7.2: reliable queues must not
        // overflow on a normal or 2x tier).
        internal long environmentTerminalAtAdmission;
        internal long environmentRequestsApplied;
        internal long environmentRequestsStale;
        internal long environmentFlipRequests;
        internal long environmentFlipRejects;
        internal long environmentFlipsApplied;

        internal int environmentScansThisFrame;
        internal int environmentMaintenanceStage = -1;
        internal long environmentScanBudgetHits;
        internal int environmentReplaysThisFrame { get { return replayQueue.RemainingReplays; } }
        internal long environmentReplaysDeferred;
        internal readonly Dictionary<int, byte[]> pendingEnvironmentReplays = new Dictionary<int, byte[]>();
        internal readonly Dictionary<int, float> pendingEnvironmentReplayAt = new Dictionary<int, float>();
        // Admission-time isolation identity for parked replays.
        internal readonly Dictionary<int, uint> pendingEnvironmentReplayEpoch = new Dictionary<int, uint>();
        internal readonly Dictionary<int, int> pendingEnvironmentReplayFloor = new Dictionary<int, int>();
        internal readonly Dictionary<int, float> pendingEnvironmentReplayDeferredAt = new Dictionary<int, float>();
        internal long environmentReplaysStale;

        internal long environmentReplaysPendingMax;
        internal bool replayingTableFlip { get { return replayQueue.ReplayingTableFlip; } }
        internal FlippableCover playerTableFlipSource { get { return replayQueue.PlayerTableFlipSource; } }
        internal bool replayingTrap { get { return replayQueue.ReplayingTrap; } }
        internal bool replayingEnvironment { get { return replayQueue.ReplayingEnvironment; } }
        // B-1（第 22 轮裁定）：PathingTrap 读数（现状"零同步零读数"先量化；2s 节流）。
        internal float pathingTrapVisAt;
        internal Dungeon pathingTrapVisDungeon;
        internal PathingTrapController[] pathingTrapVisCache;
        // D（第 22 轮裁定）：悬挂物触发事件同步 —— 主机发布计数 / 客户端重放计数 + 反射入口。
        internal long hangingTriggerPublishes;
        internal long hangingTriggerReplays;

        internal readonly Dictionary<int, float> flamePipeRequestAt = new Dictionary<int, float>();
        internal readonly Dictionary<int, float> alarmMushroomRequestAt = new Dictionary<int, float>();
        internal readonly Dictionary<int, int> hostBabyDragunEatenPublished = new Dictionary<int, int>();
        internal readonly Dictionary<int, System.Guid?> hostBabyDragunFeeder = new Dictionary<int, System.Guid?>();
        internal readonly Dictionary<int, int> invisibleBridgeGeneration = new Dictionary<int, int>();
        internal readonly Dictionary<int, float> invisibleBridgeRequestAt = new Dictionary<int, float>();
        internal EtgMultiplayerPlugin.EnvironmentState lightingClientChest;
        internal bool replayingChestFuse { get { return replayQueue.ReplayingChestFuse; } }
        internal float environmentSnapshotTimer;

        private sealed class EnvironmentReceipts
        {
            internal readonly EtgMultiplayerPlugin.Peer owner;
            private readonly uint binding;
            private readonly System.Guid attempt;
            internal readonly bool recovering;
            internal readonly Dictionary<int, long> applied = new Dictionary<int, long>();

            internal EnvironmentReceipts(EtgMultiplayerPlugin.Peer peer, bool recovering)
            {
                owner = peer;
                binding = peer.originBinding;
                attempt = peer.admissionAttempt;
                this.recovering = recovering;
            }

            internal bool Matches(EtgMultiplayerPlugin.Peer peer)
            {
                return owner == peer && binding == peer.originBinding && attempt == peer.admissionAttempt;
            }
        }

        private readonly EnvironmentReceipts[] terminalPeers = new EnvironmentReceipts[EtgMultiplayerPlugin.MaxPeers + 1];
        internal uint terminalAudience { get { return replayQueue.TerminalAudience; } }

        internal void ObserveTerminalPeer(EtgMultiplayerPlugin.Peer peer)
        {
            int slot = peer.assignedSlot;
            EnvironmentReceipts entry = terminalPeers[slot];
            bool recovering = peer.recoveryRequired || peer.hostResumeRequired;
            if (entry != null && entry.Matches(peer) && entry.recovering == recovering) return;
            terminalPeers[slot] = new EnvironmentReceipts(peer, recovering);
            replayQueue.TerminalPeerChanged();
        }

        internal int FinishTerminalRefresh(int seenSlots)
        {
            int count = 0;
            for (int slot = 1; slot < terminalPeers.Length; slot++)
            {
                if ((seenSlots & (1 << slot)) == 0) terminalPeers[slot] = null;
                else count++;
            }
            return count;
        }

        internal void ForgetTerminalPeer(EtgMultiplayerPlugin.Peer peer)
        {
            for (int slot = 1; slot < terminalPeers.Length; slot++)
                if (terminalPeers[slot] != null && terminalPeers[slot].owner == peer) terminalPeers[slot] = null;
        }

        internal void ClearTerminalAudience()
        {
            System.Array.Clear(terminalPeers, 0, terminalPeers.Length);
            replayQueue.ClearTerminalAudience();
        }

        internal bool AllTerminalPeersApplied(EtgMultiplayerPlugin.EnvironmentState state)
        {
            long stamp = EnvironmentRefactorRules.TerminalStamp(state.kind, state.lastStatus, state.revision);
            bool any = false;
            for (int slot = 1; slot < terminalPeers.Length; slot++)
            {
                EnvironmentReceipts entry = terminalPeers[slot];
                if (entry == null) continue;
                long confirmed;
                if (entry.recovering || !entry.applied.TryGetValue(state.id, out confirmed) || confirmed != stamp)
                    return false;
                any = true;
            }
            return any;
        }

        internal void RecordTerminalReceipt(EtgMultiplayerPlugin.Peer peer, int id, long stamp)
        {
            EnvironmentReceipts entry = terminalPeers[peer.assignedSlot];
            if (entry != null && !entry.recovering && entry.Matches(peer)) entry.applied[id] = stamp;
        }

        internal readonly Dictionary<long, float> clientKnownUnknownBreakables = new Dictionary<long, float>();

        internal readonly List<uint> environmentAnsweredScratch = new List<uint>();

        internal readonly List<KeyValuePair<int, Vector2>> tablePushScratch =
            new List<KeyValuePair<int, Vector2>>();
    }

    // 每层三类各重建一次，借用既有扫描预算；主动预热和按需重建共用一次 ENV-IDS。
    internal sealed class EnvironmentWarmupCore
    {
        private bool environmentIdsDumped;
        private byte environmentKindsRebuiltMask;
        private bool environmentIdsWarmPending = true;
        private float environmentIdsWarmDeadline;
        private bool environmentProbeDumped;

        internal bool Pending { get { return !environmentIdsDumped && environmentIdsWarmPending; } }
        internal bool AllKindsRebuilt { get { return (environmentKindsRebuiltMask & 0x0e) == 0x0e; } }

        internal bool TryArmDeadline(float now, float duration)
        {
            if (environmentIdsWarmDeadline <= 0f)
            {
                environmentIdsWarmDeadline = now + duration;
                return true;
            }
            return false;
        }

        internal bool TryReportTimeout(float now)
        {
            return now >= environmentIdsWarmDeadline && TryClaimIdsDump();
        }

        internal bool HasRebuilt(byte kind)
        {
            return (environmentKindsRebuiltMask & (byte)(1 << kind)) != 0;
        }

        internal bool RecordRebuild(byte kind)
        {
            environmentKindsRebuiltMask |= (byte)(1 << kind);
            return AllKindsRebuilt && TryClaimIdsDump();
        }

        private bool TryClaimIdsDump()
        {
            if (environmentIdsDumped) return false;
            environmentIdsDumped = true;
            environmentIdsWarmPending = false;
            return true;
        }

        internal void FinishScanPass()
        {
            environmentIdsWarmPending = false;
        }

        internal bool TryBeginProbe()
        {
            if (environmentProbeDumped) return false;
            environmentProbeDumped = true;
            return true;
        }

        internal void ResetForFloor(List<int> idsDumpScratch)
        {
            environmentIdsDumped = false;
            environmentKindsRebuiltMask = 0;
            idsDumpScratch.Clear();
            environmentIdsWarmPending = true;
            environmentIdsWarmDeadline = 0f;
            environmentProbeDumped = false;
        }
    }

    internal sealed class EnvironmentLogSuppressionCore
    {
        private long environmentLogSuppressed;

        internal void CountSuppressedLog() { environmentLogSuppressed++; }

        internal string SuppressionSuffix
        {
            get { return environmentLogSuppressed > 0 ? " (+" + environmentLogSuppressed + " suppressed)" : ""; }
        }

        internal void LogEmitted() { environmentLogSuppressed = 0; }
        internal void ResetAfterChestClear(long remaining) { environmentLogSuppressed = remaining; }
    }
}
