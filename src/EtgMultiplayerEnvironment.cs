using System;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgTableFlip = 0x7C;
        private const byte MsgEnvironmentState = 0x7D;
        private const int TableFlipPacketSize = 32;
        private const int EnvironmentPacketSize = 40;
        private const float ChestFuseDuration = 10f;
        private const byte EnvironmentMinor = 1;
        private const byte EnvironmentMajor = 2;
        private const byte EnvironmentObject = 3;
        private const byte EnvironmentTableSpawn = 4;
        private const byte EnvironmentChest = 5;
        // P5-23：场景陷阱（`TrapController` 家族）作为**第 6 类**环境对象参与事务。
        // 触发是"纯状态变化"（尖刺/活板门/火焰陷阱对本端玩家造成伤害属于各端本地结算），
        // 所以只需要把"这一台陷阱已被触发"广播到四端，让四端看到同一个动画状态。
        private const byte EnvironmentTrap = 6;
        private const byte EnvironmentAlive = 0;
        private const byte EnvironmentBroken = 1;
        private const byte EnvironmentSpawned = 2;
        private const byte EnvironmentOpened = 3;
        private const byte EnvironmentDamaged = 4;
        private const byte EnvironmentTriggered = 5;
        // Client -> host only (R9.9b): "my own trigger flipped this table, decide it authoritatively".
        // The status space is part of the environment packet's meaning, which is why this slice carries
        // its own protocol revision: an older host would ignore the status and the client's flip would
        // be dropped again, which is exactly the failure this transaction removes.
        private const byte EnvironmentFlipRequest = 5;
        private const byte EnvironmentTrapRequest = 6;
        // The direction the requester's own trigger resolved.  The damage field is unused by this
        // request and byte 26 was reserved, so no existing meaning moves.
        private const int EnvironmentFlipDirectionOffset = 26;
        // R87: TankTreader `BreakableColumn` is environment kind 12. Kinds 8..11
        // belong to pressure doors, fireplaces, kickables and crest doors. Local entry is
        // OnPreRigidbodyCollision (Default->Damaged->Destroyed); the native
        // Destroyed branch runs Exploder.Explode (the damage authority) which must
        // never be replayed on a client. Kind 12 exceeds the warm/index bitmask
        // range, so columns resolve via a dedicated FindObjectsOfType scan (like
        // FindTrap). The cracked intermediate state uses its own status, below.
        private const byte EnvironmentColumn = 12;
        private const byte EnvironmentPedestal = 24;
        private readonly HashSet<int> completedMimicChestSources = new HashSet<int>();
        private readonly HashSet<int> completedMimicPedestalSources = new HashSet<int>();
        // Host->client-only status for the "cracked but standing" state; it exceeds
        // EnvironmentTriggered, so HandleEnvironmentState explicitly admits
        // (kind==Column && status==ColumnCracked).
        private const byte EnvironmentColumnCracked = 6;
        // Diagnostics: cracked-after-broken column packets the regression gate
        // refused. Non-zero only on a broken/reordered host.
        private long environmentColumnRegressions;

        private sealed class EnvironmentState
        {
            public int id;
            public EnvironmentLedger ledger;
            private byte _kind;
            public byte kind
            {
                get { return _kind; }
                set { if (_kind != value) { _kind = value; if (ledger != null) ledger.Wake(this); } }
            }
            private uint _revision;
            public uint revision
            {
                get { return _revision; }
                set { if (_revision != value) { _revision = value; if (ledger != null) ledger.Wake(this); } }
            }
            private byte _lastStatus;
            public byte lastStatus
            {
                get { return _lastStatus; }
                set { if (_lastStatus != value) { _lastStatus = value; if (ledger != null) ledger.Wake(this); } }
            }
            private bool _terminalTrigger;
            public bool terminalTrigger
            {
                get { return _terminalTrigger; }
                set { if (_terminalTrigger != value) { _terminalTrigger = value; if (ledger != null) ledger.Wake(this); } }
            }
            private bool _destroyed;
            public bool destroyed
            {
                get { return _destroyed; }
                set { if (_destroyed != value) { _destroyed = value; if (ledger != null) ledger.Wake(this); } }
            }

            public Vector2 position;
            public float hitPoints;
            public Vector2? majorBreakDirection;
            public int tableSourceWire;
            public FlippableCover tablePrefab;
            public float lastPublished;
            public float convergenceUntil;
            public uint convergenceRevision;
            public float replayOnSnapshotAt;
            public int snapshotReplayCycles;
            public bool terminalApplied;
            public uint publishedAudience;
            public DraGunRoomPlaceable waitingDragunBridge;
            public float dragunBridgeDiscoveryAt;
            public byte chestCarrySlot;
            public uint chestCarryToken;
            public bool chestCarryApplied;
            public bool coopChest;
            public bool chestRevival;
            public bool truthChest;
            public ShrineChestResult bossRewardChest;
            public bool bossRewardChestSpawned;
            public Chest bossRewardChestInstance;
            public Chest fuseChest;
            public float fuseEndsAt;
            public float fuseKillRepublishUntil;
            public byte switchDirection;
        }

        private readonly Dictionary<int, uint> tableRevisions = new Dictionary<int, uint>();
        private readonly Dictionary<int, byte> tableDirections = new Dictionary<int, byte>();
        private readonly Dictionary<int, Vector2> tableFlipPositions = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, byte> tablePushAuthors = new Dictionary<int, byte>();
        private readonly Dictionary<int, uint> tablePendingPushRevisions = new Dictionary<int, uint>();
        private readonly Dictionary<int, float> tableFlipSentAt = new Dictionary<int, float>();
        private readonly EnvironmentLedger environmentStates = new EnvironmentLedger();

        // Track writes from all partial classes, including same-key replacements.
        // The ledger only grows until floor clear; stale queued instances are detached.
        private sealed class EnvironmentLedger : Dictionary<int, EnvironmentState>
        {
            public readonly Queue<EnvironmentState> pending = new Queue<EnvironmentState>();
            private readonly HashSet<EnvironmentState> queued = new HashSet<EnvironmentState>();
            public readonly EnvironmentDue due = new EnvironmentDue();

            public new EnvironmentState this[int id]
            {
                get { return base[id]; }
                set
                {
                    EnvironmentState old;
                    if (TryGetValue(id, out old)) old.ledger = null;
                    base[id] = value;
                    value.ledger = this;
                    Wake(value);
                }
            }

            public new void Add(int id, EnvironmentState value)
            {
                base.Add(id, value);
                value.ledger = this;
                Wake(value);
            }

            public void Wake(EnvironmentState state)
            {
                Retain(state);
                due.Wake();
            }

            public void Retain(EnvironmentState state)
            {
                if (queued.Add(state)) pending.Enqueue(state);
            }

            public EnvironmentState Take()
            {
                EnvironmentState state = pending.Dequeue();
                queued.Remove(state);
                return state;
            }

            public void Replay()
            {
                foreach (EnvironmentState state in Values) Retain(state);
                due.Wake();
            }

            public new void Clear()
            {
                foreach (EnvironmentState state in Values) state.ledger = null;
                base.Clear();
                queued.Clear();
                pending.Clear();
                due.Wake();
            }
        }

        // Sleep only after a complete bounded sweep. A mutation invalidates
        // the deadline without rewinding the round-robin order.
        private sealed class EnvironmentDue
        {
            private int remaining;
            private float next;
            public void Wake() { remaining = 0; next = 0f; }
            public void Schedule(float at) { if (at < next) next = at; }
            public int Budget(int count, int limit, float now)
            {
                if (remaining == 0)
                {
                    if (now < next) return 0;
                    next = float.PositiveInfinity;
                    remaining = count;
                }
                int n = Math.Min(limit, remaining);
                remaining -= n;
                return n;
            }
        }

        private readonly EnvironmentDue flipDue = new EnvironmentDue();
        private uint scannedAudience;
        private int scannedPeerCount;
        private bool tablePushDirty;
        private int environmentSweepResetGen;
        private readonly Dictionary<int, byte[]> pendingEnvironmentStates = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, byte[]> pendingTableFlips = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, float> pendingTableFlipRetryAt = new Dictionary<int, float>();
        private readonly List<KeyValuePair<int, byte[]>> pendingEnvironmentScratch = new List<KeyValuePair<int, byte[]>>();
        private readonly List<KeyValuePair<int, byte[]>> pendingTableFlipScratch = new List<KeyValuePair<int, byte[]>>();
        private int pendingEnvironmentCursor, pendingTableFlipCursor;

        private readonly List<KeyValuePair<int, Vector2>> environmentFlipBroadcastScratch = new List<KeyValuePair<int, Vector2>>();
        private readonly Dictionary<int, float> environmentFlipConvergenceUntil = new Dictionary<int, float>();
        private readonly Dictionary<int, uint> environmentFlipConvergenceRevision = new Dictionary<int, uint>();
        private int environmentFlipBroadcastCursor, environmentPushCursor;
        // Client-side pending requests are keyed by transaction, not by object:
        // two legitimate attacks on the same object are two transactions, and
        // the host's precise ACK names the one it answered.
        private sealed class ClientEnvironmentRequest
        {
            public byte[] packet;
            public int id;
            public uint txn;
            public float firstSentAt;
            public float nextRetryAt;
            public int attempts;
        }
        private readonly Dictionary<uint, ClientEnvironmentRequest> pendingEnvironmentRequests =
            new Dictionary<uint, ClientEnvironmentRequest>();
        private struct ChestKeyEscrow
        {
            public int id;
            public PlayerConsumables payer;
            public bool ratKey;
            public float queuedAt;

            public void Refund()
            {
                if (ratKey) payer.ResourcefulRatKeys++; // Only rat keys are locally escrowed.
            }
        }
        private readonly Dictionary<uint, ChestKeyEscrow> chestKeyEscrows = new Dictionary<uint, ChestKeyEscrow>();
        // Until Stage 2.7 other partials still increment this field, and probes access it by name.
        // Keep it as the single stored value; the cursor is a stack-local value on each call.
        private uint environmentRequestCounter;

        private uint ResolveEnvironmentTransaction(uint txn = 0u)
        {
            EnvTransactionCursor cursor = new EnvTransactionCursor(environmentRequestCounter);
            if (txn == 0u) txn = cursor.Next();
            else cursor.Observe(txn);
            environmentRequestCounter = cursor.Current;
            return txn;
        }

        // The request deadline is anchored to the first send and never moves:
        // retries get their own schedule so a host that never answers still
        // fails after the total timeout instead of being retried forever.
        private const float EnvironmentRequestRetryInterval = 0.35f;
        // Client-side send pacing.  A room full of breakables can break a dozen
        // objects in one frame; sending them all at once puts a burst into the
        // host's admission queue that no per-frame native scheduler can drain
        // inside the plan's queue bound (7.1: a message must not sit 200ms just
        // because the queue is not full).  The client therefore spreads its
        // own requests with a small token bucket; the host still sees every
        // transaction, just not all in one frame.
        private const float EnvironmentSendRatePerSecond = 20f;
        // The pacer's burst is deliberately no larger than a couple of frames
        // of the host's drain budget: a bigger burst would only build a queue
        // the host cannot drain inside the plan's queue bound.
        private const float EnvironmentSendBurst = 4f;
        private float environmentSendTokens = EnvironmentSendBurst;
        private float environmentSendTokenAt;
        private readonly List<byte[]> pendingEnvironmentSends = new List<byte[]>();
        private const int PendingEnvironmentSendsCapacity = 256;
        private long environmentSendsPaced;
        private const float EnvironmentRequestTotalTimeout = 5f;
        private long environmentRequestRetries;
        private long environmentRequestExpired;
        private long environmentRequestAcks;
        private long environmentRequestUnknown;
        // P2-2: how many times a floor change reset the client transaction counter and the
        // per-connection ledgers together.  Non-zero after a floor transition proves the two
        // halves of the transaction namespace shared their lifecycle.
        private long environmentRequestCounterResets;
        private long environmentTerminalReplies;
        private long tablePushReports;
        private long environmentUnknownReplies;
        // 第 26 轮（裁定 #15 选项 C）：主机**本帧解析不出**该 id 时回 Busy 的次数（与真·Unknown 分开记）。
        private long environmentResolveBusyReplies;
        // 第 26 轮：`AnswersWithoutWork` 因负缓存（`environmentIndexMissingUntil`）命中的次数。
        private long environmentNoWorkMissingCache;

        // Live environment objects keyed by their stable id.  A lookup first
        // consults this index; only a miss runs one scene scan, which also
        // refreshes the index for every object of the same kind.  Destroyed or
        // pool-reused entries are detected by re-deriving the id before use.
        private readonly Dictionary<int, Component> environmentIndex = new Dictionary<int, Component>();
        private readonly Dictionary<int, float> environmentIndexMissingUntil = new Dictionary<int, float>();
        private const float EnvironmentMissingCacheSeconds = 0.5f;
        private const int EnvironmentIndexCapacity = 4096;
        private const int EnvironmentMissingCacheCapacity = 512;
        // R6-P14: the query-cache side of the environment index.  `environmentIdIndexSeeded`
        // counts entries the single per-kind scene walk put into the id index,
        // `environmentListWalkItems` counts the EnvironmentId computations the linear search
        // still performs (each of which does a room lookup), and the invalidation/table-move
        // counters are the dirty updates for objects whose pose changed under our own hands.
        private long environmentIdIndexSeeded;
        private long environmentListWalkItems;
        // #1447：environmentIndexInvalidated 已退役——桌子与可破坏物身份均已冻结（移动不再使旧 id 失效），
        // 销毁对象的过期条目按需在查表时惰性驱逐并记入 environmentIndexStale（/st），冻结表修剪记入 :fzP。
        private long environmentTableReindexes;
        private readonly Dictionary<int, int> environmentTableIdByInstance = new Dictionary<int, int>();
        // 冻结的"作者位置"身份（本次修复的核心，仿表的 `environmentTableIdByInstance` 先例）。
        // `EnvironmentId` 的哈希把**调用时刻的坐标**盖进去 ⇒ 一口被 destabilize 的锅漂移后重算出的 id
        // 就变了：索引条目被判 stale、线性查必然失配、只剩半径 3f 的兜底。这里把 id 冻结在**列表重建**
        // 那一刻（那时对象还在作者位置上），之后一律读冻结值 ⇒ 请求端与主机端读到同一个数，与漂移无关。
        // 表 / 宝箱 / 陷阱**不参与**：表有自己的冻结与移动重索引（`ReindexTableAfterMove`），
        // 宝箱与陷阱不会漂移。
        private sealed class FrozenEnvironmentId
        {
            public byte kind;
            public int id;
        }

        private readonly Dictionary<int, FrozenEnvironmentId> environmentFrozenIdByInstance =
            new Dictionary<int, FrozenEnvironmentId>();
        private readonly Dictionary<int, int> chestFrozenIdByInstance = new Dictionary<int, int>(256);
        private readonly Dictionary<int, int> chestIdAliases = new Dictionary<int, int>(64);
        private readonly Dictionary<int, float> pendingUnlockedChestOpens = new Dictionary<int, float>();
        private readonly HashSet<int> hostOpeningChestInstances = new HashSet<int>();
        private readonly HashSet<uint> settledChestKeyTxnTombstones = new HashSet<uint>();
        private readonly List<uint> chestKeyEscrowCleanupScratch = new List<uint>();
        private float chestDiagLogAt;

        private enum ChestRejectReason : byte
        {
            None = 0,
            NotFound = 1,
            Terminal = 2,
            TemporarilyUnopenable = 3,
            DrillInProgress = 4,
            KeyRequired = 5,
            Mimic = 6,
            Busy = 7,
            LockBroken = 8,
            Sealed = 9,
            CustomBlocked = 10
        }
        private readonly HashSet<int> environmentFrozenIdLiveScratch = new HashSet<int>();
        private readonly List<int> environmentFrozenIdKeyScratch = new List<int>();
        private readonly HashSet<int> environmentMissLoggedIds = new HashSet<int>();
        private const int EnvironmentFrozenIdCapacity = 8192;
        private const int EnvironmentMissLogCap = 8;
        // 第 27 轮诊断（只读、有界）：miss 现场的"实例 → 冻结 id @ 位置"逐条点名。存在的唯一理由是把
        // F.168 ⑯/⑲ 的两个悬案从推断变成证据 —— ①请求 id 与主机同一具实例的冻结 id 是否分叉；
        // ②`ENV-IDS` 里的重复 id 是"同一具登记两次"（旧键未清）还是"两具撞哈希"。两者都只能看逐实例读数。
        // 复用缓冲，稳态零分配；调用点已被 `environmentMissLoggedIds` 按 id 限流（每层 ≤8 条）。
        private readonly HashSet<int> environmentIdDetailSeen = new HashSet<int>();
        private readonly List<int> environmentIdDetailDupes = new List<int>();
        private const int EnvironmentIdDetailNearCap = 6;
        private const float EnvironmentIdDetailNearSq = 64f;
        private long environmentIdDetailDumps;
        // 解析失败的现场（`FindEnvironmentObject` 每次调用开头重置、miss 时读）：只为那行一次性诊断存在，
        // 都是 int/bool 存储，不分配。
        private int environmentResolveListLive;
        private int environmentResolveNearestX1000 = -1;
        private bool environmentResolveIndexStale;
        private long environmentFrozenIdHits;
        private long environmentFrozenIdPruned;
        private long environmentFrozenIdOverflows;
        private long environmentResolveMisses;
        // Keep legacy diagnostic fields stable; protocol 77 never rekeys a table.
        private const long tableReKeys = 0;
        // Missing identities are retried within a bounded episode, never rebound by proximity.
        private readonly Dictionary<int, int> pendingTableFlipAttempts = new Dictionary<int, int>();
        private readonly Dictionary<int, float> pendingTableFlipFirstAt = new Dictionary<int, float>();
        private const int EnvironmentTableFlipMaxAttempts = 8;
        private const long tableFlipsReKeyed = 0;
        private long tableFlipsGaveUp;
        private int environmentTableFlipsGiveUpLogged;
        private const byte EnvironmentSourceState = 0;
        private const byte EnvironmentSourceReporter = 1;
        private const byte EnvironmentSourceDrain = 2;
        private const byte EnvironmentSourceHostPush = 3;
        private const byte EnvironmentSourceHostRequest = 4;
        private byte environmentResolveSource;
        // R4 诊断：每层一次的 ENV-IDS 转储（按 kind 排序的冻结 id 列表，供四端日志差集点名差额物体）。
        private const int EnvironmentIdsDumpPerKindCap = 64;
        private bool environmentIdsDumped;
        private byte environmentKindsRebuiltMask;
        private readonly List<int> environmentIdsDumpScratch = new List<int>();
        // C-1（第 22 轮裁定）：每层一次的 `ENV-PROBE`（本层可破坏装饰的 `name+type`），用来判定
        // "可破坏柱"落在哪一类原生组件上。有界：每类最多 32 个去重名字，超限打 `<截断> n=<总数>`。
        private const int EnvironmentProbePerKindCap = 32;
        private bool environmentProbeDumped;
        private readonly List<string> environmentProbeNameScratch = new List<string>();
        private readonly List<string> environmentProbeEntryScratch = new List<string>();
        // R5（第 22 轮裁定"做②"）：每层开局的"三类各重建一次"热身状态机。
        // 目的只有一个：让 ENV-IDS 在**四端**都出现（夹具靠四端列表做真差集点名差额物体）。
        // 代价 = 每层每端最多 3 次场景扫描、各一次；受既有扫描预算节流，被挡就下一 tick 再来。
        private bool environmentIdsWarmPending = true;
        private float environmentIdsWarmDeadline;
        private const float EnvironmentIdsWarmDeadlineSeconds = 15f;
        private long environmentIdsDumpSkips;
        // R3（第 20 轮裁定）：同一个 id 的排队重放尝试次数与首次尝试时刻 ⇒ "8 次 / 2 秒"的热循环上限。
        private readonly Dictionary<int, int> pendingEnvironmentReplayAttempts = new Dictionary<int, int>();
        private readonly Dictionary<int, float> pendingEnvironmentReplayFirstAt = new Dictionary<int, float>();
        private const int EnvironmentReplayMaxAttempts = 8;
        private const float EnvironmentTerminalReplayRetrySeconds = 5f;
        private const float EnvironmentSnapshotReplayMaxBackoffSeconds = 30f;
        private const float EnvironmentReplayAttemptWindowSeconds = 2f;
        private long environmentReplaysGaveUp;
        private int environmentReplaysGiveUpLogged;
        private const int EnvironmentReplayGiveUpLogCap = 8;
        // 诊断修正（第 20 轮）：miss 时"这个 id 曾有过负缓存条目、但已过期"（= 重试间隔超过 0.5s 窗口）。
        private bool environmentResolveCacheExpired;
        private long environmentIndexHits;
        private long environmentIndexScans;
        private long environmentIndexMisses;
        private long environmentIndexStale;
        private readonly Dictionary<string, float> environmentLogLast = new Dictionary<string, float>();
        private long environmentLogSuppressed;

        // Per-floor cached object lists.  FindObjectsOfType walks the whole
        // scene graph (~4.6ms per call measured on a live floor), so lookups
        // read these instead and only rebuild on a miss, rate limited.
        private readonly List<MinorBreakable> minorList = new List<MinorBreakable>();
        private readonly List<MajorBreakable> majorList = new List<MajorBreakable>();
        private readonly List<BreakableObject> breakableList = new List<BreakableObject>();
        private readonly List<FlippableCover> tableList = new List<FlippableCover>();
        private readonly HashSet<Component> environmentSceneObjects = new HashSet<Component>();
        private const float EnvironmentIndexRebuildSeconds = 1f;
        // Per-kind warm-up and cooldown: a miss for pots must never pay for a
        // scene walk over tables, majors and breakables as well.  Measured at
        // ~4.6ms per FindObjectsOfType on a live floor, so the four-in-one
        // rebuild used to cost ~20ms in a single frame.
        private readonly bool[] environmentKindWarm = new bool[8];
        private readonly float[] environmentKindNextRebuildAt = new float[8];
        private long environmentIndexRebuilds;
        // A scene walk is ~4.6ms, and entering a room delivers that room's whole
        // environment snapshot at once: replaying every state in one frame cost
        // 127ms on a client (STALL-OURS phases: world=127.3ms).  The work is now
        // bounded per frame; anything over budget stays pending and is retried on
        // the next frame, which is the plan's fair-budget rule.
        private const int EnvironmentScansPerFrame = 1;
        private const int EnvironmentStatesPerTick = 8;
        // Environment replay itself is the expensive part: a single
        // MsgEnvironmentState datagram costs 5-6ms because it runs a native
        // Break()/flip with VFX and debris (measured: SLOW PACKET inner=0x7D
        // len=52 ms=5.40-5.97). Receive only queues; native replay runs in TickEnvironment.
        private const int EnvironmentReplaysPerFrame = 0;
        private const int EnvironmentReplayDrainPerFrame = 2;
        // The host applies a client's damage request through the same native
        // break path (5-8ms with VFX and debris: RECV-SLOW samples of
        // 5.09-8.37ms@0x7D).  Running that inside the receive pump pushed the
        // host's receive p99 to 5.5-5.75ms against the plan's 4ms bar, so the
        // pump now only validates and queues; the tick applies one per frame.
        // One admitted host-side request.  It carries the isolation identity it
        // was received with (session epoch, floor, connection generation) so the
        // per-frame application can re-check it after a floor change or a
        // reconnect (review P1-02/P1-05).
        private sealed class PendingEnvironmentRequest
        {
            public CrestOfferingFrame crestOffering;
            public NpcPersonalVariant personalVariant;
            public TorchEvent torch;
            public DemonFaceWaterEvent demonFaceWater;
            public byte[] packet;
            public int slot;
            public uint txn;
            public int floor;
            public uint epoch;
            public uint connectionGeneration;
            public uint bigShotgunBinding;
            public float receivedAt;
            public float trapRetryAt;
            public byte trapAck;
            public bool trapDeferredToExternalQueue;
            public PeerHandle source;
        }
        private PendingEnvironmentRequest resolvingEnvironmentTrap;
        // Per-connection queues drained in a rotating order: a client that
        // floods requests cannot push another client's work behind its own
        // backlog (plan 7.1/7.2; review P2-12).
        private sealed class HostEnvironmentQueue
        {
            public Peer connection;
            public readonly Queue<PendingEnvironmentRequest> requests = new Queue<PendingEnvironmentRequest>();
        }
        private readonly List<HostEnvironmentQueue> pendingHostEnvironmentRequests =
            new List<HostEnvironmentQueue>();
        private int pendingHostEnvironmentCount;
        private int pendingHostEnvironmentCursor;
        // Plan 7.1 capacity for pending reliable events: 256 per connection
        // (the previous 16/64 was far below the plan's own initial value and
        // overflowed on a normal room-entry burst).
        private const int PendingHostRequestCapacity = 1024;
        private const int PendingHostRequestPerConnection = 256;
        // Native applies per frame on the host (see TickHostEnvironmentRequests).
        private const int HostEnvironmentRequestsPerFrame = 3;
        private long environmentRequestsDeferred;
        private long environmentRequestDuplicates;
        private long environmentAcksSent;
        private long environmentQueueRejects;
        // Requests answered in the pump from the terminal-state ledger instead
        // of occupying a deferred-apply slot (plan 7.2: reliable queues must not
        // overflow on a normal or 2x tier).
        private long environmentTerminalAtAdmission;
        private long environmentRequestsApplied;
        private long environmentRequestsStale;
        private long environmentFlipRequests;
        private long environmentFlipRejects;
        private long environmentFlipsApplied;
        private const byte MsgEnvironmentAck = 0x85;
        private const byte EnvironmentAckApplied = 1;
        private const byte EnvironmentAckTerminal = 2;
        private const byte EnvironmentAckUnknown = 3;
        private const byte EnvironmentAckBusy = 4;
        private const byte EnvironmentLedgerRetryable = 5;
        private int environmentScansThisFrame;
        private int environmentMaintenanceStage = -1;
        private long environmentScanBudgetHits;
        private int environmentReplaysThisFrame;
        private long environmentReplaysDeferred;
        private readonly Dictionary<int, byte[]> pendingEnvironmentReplays = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, float> pendingEnvironmentReplayAt = new Dictionary<int, float>();
        // Admission-time isolation identity for parked replays.
        private readonly Dictionary<int, uint> pendingEnvironmentReplayEpoch = new Dictionary<int, uint>();
        private readonly Dictionary<int, int> pendingEnvironmentReplayFloor = new Dictionary<int, int>();
        private readonly Dictionary<int, float> pendingEnvironmentReplayDeferredAt = new Dictionary<int, float>();
        private long environmentReplaysStale;
        // A parked replay whose object cannot be resolved yet is retried on a
        // slow cadence: retrying it every frame turned one unresolvable pot into
        // ~120 lookups and ~120 log lines per second on that client.
        private const float EnvironmentReplayRetrySeconds = 0.25f;
        private long environmentReplaysPendingMax;
        private bool replayingTableFlip;
        private FlippableCover playerTableFlipSource;
        private bool replayingTrap;
        private bool replayingEnvironment;
        // B-1（第 22 轮裁定）：PathingTrap 读数（现状"零同步零读数"先量化；2s 节流）。
        private float pathingTrapVisAt;
        private Dungeon pathingTrapVisDungeon;
        private PathingTrapController[] pathingTrapVisCache;
        // D（第 22 轮裁定）：悬挂物触发事件同步 —— 主机发布计数 / 客户端重放计数 + 反射入口。
        private long hangingTriggerPublishes;
        private long hangingTriggerReplays;
        private static MethodInfo hangingFallInteracted;
        // Retained for sibling partial files (EtgMultiplayerHangingInteraction / EtgMultiplayerMasteryHiddenFloor).
        private static readonly FieldInfo NativeHangingHasFallen = AccessTools.Field(typeof(HangingObjectController), "m_hasFallen");
        private static readonly FieldInfo ChestExtantFuseField = AccessTools.Field(typeof(Chest), "extantFuse");
        private static readonly MethodInfo ChestExplodeInSadnessMethod = AccessTools.Method(typeof(Chest), "ExplodeInSadness");
        private static readonly FieldInfo GungeonEggBrokenField = AccessTools.Field(typeof(GungeonEggItem), "m_isBroken");
        private static readonly MethodInfo GungeonEggHatchMethod = AccessTools.Method(typeof(GungeonEggItem), "HatchToDragun");
        private readonly Dictionary<int, float> mineCartSwitchRequestAt = new Dictionary<int, float>();
        private readonly Dictionary<int, float> flamePipeRequestAt = new Dictionary<int, float>();
        private readonly Dictionary<int, float> alarmMushroomRequestAt = new Dictionary<int, float>();
        private readonly Dictionary<int, int> hostBabyDragunEatenPublished = new Dictionary<int, int>();
        private readonly Dictionary<int, int> invisibleBridgeGeneration = new Dictionary<int, int>();
        private readonly Dictionary<int, float> invisibleBridgeRequestAt = new Dictionary<int, float>();
        private EnvironmentState lightingClientChest;
        private bool replayingChestFuse;
        private float environmentSnapshotTimer;

        private void InstallEnvironmentHooks(Harmony harmony)
        {
            foreach (Type type in new[] { typeof(MinorBreakable), typeof(MajorBreakable), typeof(BreakableObject), typeof(FlippableCover) })
                harmony.Patch(AccessTools.Method(type, "Start"),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnvironmentObjectStarted"));
            InstallTruthChestHooks(harmony);
            InstallMirrorShatterHooks(harmony);
            InstallFireplaceHooks(harmony);
            InstallKickableHooks(harmony);
            InstallCrestStateHooks(harmony);
            InstallTorchHooks(harmony);
            InstallDemonFaceWaterHooks(harmony);
            InstallSellPresentationHooks(harmony);
            InstallRatTheftHooks(harmony);
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(CursePotController), "Update"),
                prefix: new HarmonyMethod(hooks.GetMethod("CursePotUpdatePrefix")),
                postfix: new HarmonyMethod(hooks.GetMethod("CursePotUpdatePostfix")));
            MethodInfo flipDirection = AccessTools.Method(typeof(FlippableCover), "Flip",
                new Type[] { typeof(DungeonData.Direction) });
            if (flipDirection != null)
                harmony.Patch(flipDirection,
                    prefix: new HarmonyMethod(hooks.GetMethod("TableFlipPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("TableFlipPostfix")));
            MethodInfo flipBody = AccessTools.Method(typeof(FlippableCover), "Flip",
                new Type[] { typeof(SpeculativeRigidbody) });
            if (flipBody != null)
                harmony.Patch(flipBody,
                    prefix: new HarmonyMethod(hooks.GetMethod("TablePlayerFlipPrefix")),
                    finalizer: new HarmonyMethod(hooks.GetMethod("TablePlayerFlipFinalizer")));

            // D-2（第 22 轮裁定）：悬挂物（吊灯/塌方）的两条**纯本地**入口各挂一个 postfix ——
            //   `Trigger(int)`：`triggerObjectPrefab == null` 时落到 `TriggerFallBroken`（远端玩家踩触发区走这条）；
            //   `Interact(PlayerController)`：落到 `TriggerFallInteracted`（玩家按交互键走这条）。
            // 两条都只管"主机登记 + 发布"，客户端由 `HandleEnvironmentState` 重放（CallFallInteracted）。
            MethodInfo hangingTrigger = AccessTools.Method(typeof(HangingObjectController), "Trigger", new Type[] { typeof(int) });
            if (hangingTrigger != null)
                harmony.Patch(hangingTrigger,
                    prefix: new HarmonyMethod(hooks.GetMethod("HangingObjectTriggerPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("HangingObjectTriggerPostfix")));
            MethodInfo hangingInteract = AccessTools.Method(typeof(HangingObjectController), "Interact", new Type[] { typeof(PlayerController) });
            if (hangingInteract != null)
                harmony.Patch(hangingInteract,
                    prefix: new HarmonyMethod(hooks.GetMethod("HangingObjectInteractPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("HangingObjectInteractPostfix")));
            // Breakable callbacks bypass Trigger/Interact; observe the actual native fall too.
            foreach (string name in new string[] { "TriggerFallBroken", "TriggerFallInteracted" })
            {
                try
                {
                    MethodInfo fall = AccessTools.Method(typeof(HangingObjectController), name);
                    if (fall == null) { LogBoth("Hanging fall hook target missing: " + name); continue; }
                    harmony.Patch(fall, postfix: new HarmonyMethod(hooks.GetMethod("HangingObjectInteractPostfix")));
                }
                catch (Exception error) { LogBoth("Hanging fall hook failed: " + name + ": " + error.Message); }
            }

            MethodInfo trapTrigger = AccessTools.Method(typeof(BasicTrapController), "TriggerTrap",
                new Type[] { typeof(SpeculativeRigidbody) });
            if (trapTrigger != null)
                harmony.Patch(trapTrigger,
                    prefix: new HarmonyMethod(hooks.GetMethod("BasicTrapTriggerTrapPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("BasicTrapTriggerTrapPostfix")));

            MethodInfo trapDamage = AccessTools.Method(typeof(BasicTrapController), "Damage",
                new Type[] { typeof(SpeculativeRigidbody) });
            if (trapDamage != null)
                harmony.Patch(trapDamage,
                    prefix: new HarmonyMethod(hooks.GetMethod("BasicTrapDamageRescueGuardPrefix")));

            MethodInfo cartTurretUpdate = AccessTools.Method(typeof(CartTurretController), "Update", Type.EmptyTypes);
            if (cartTurretUpdate != null)
                harmony.Patch(cartTurretUpdate,
                    prefix: new HarmonyMethod(hooks.GetMethod("CartTurretUpdatePrefix")));

            MethodInfo simpleTurretUpdate = AccessTools.Method(typeof(SimpleTurretController), "Update", Type.EmptyTypes);
            if (simpleTurretUpdate != null)
                harmony.Patch(simpleTurretUpdate,
                    prefix: new HarmonyMethod(hooks.GetMethod("SimpleTurretUpdatePrefix")));

            MethodInfo projTrapTrigger = AccessTools.Method(typeof(ProjectileTrapController), "TriggerTrap",
                new Type[] { typeof(SpeculativeRigidbody) });
            if (projTrapTrigger != null)
                harmony.Patch(projTrapTrigger,
                    prefix: new HarmonyMethod(hooks.GetMethod("ProjectileTrapRescueGuardPrefix")));

            Type trapStateType = ChallengeTrapPhase != null
                ? ChallengeTrapPhase.FieldType
                : AccessTools.Inner(typeof(BasicTrapController), "State");
            MethodInfo pitTrapBeginState = trapStateType != null
                ? AccessTools.Method(typeof(PitTrapController), "BeginState", new Type[] { trapStateType })
                : null;
            if (pitTrapBeginState != null)
                harmony.Patch(pitTrapBeginState,
                    prefix: new HarmonyMethod(hooks.GetMethod("PitTrapBeginStateRescuePrefix")));

            MethodInfo pathingTrapDamage = AccessTools.Method(typeof(PathingTrapController), "Damage",
                new Type[] { typeof(SpeculativeRigidbody), typeof(float), typeof(float) });
            if (pathingTrapDamage != null)
                harmony.Patch(pathingTrapDamage,
                    prefix: new HarmonyMethod(hooks.GetMethod("PathingTrapDamageRescueGuardPrefix")));

            HarmonyMethod registerFloorTrap = new HarmonyMethod(hooks.GetMethod("FloorTrapStartedPostfix"));
            foreach (Type trapType in new[] { typeof(BasicTrapController), typeof(HangingObjectController),
                typeof(ForgeCrushDoorController), typeof(MineCartSwitch), typeof(ForgeFlamePipeController),
                typeof(BrazierController), typeof(AlarmMushroom) })
            {
                MethodInfo start = AccessTools.DeclaredMethod(trapType, "Start");
                if (start != null) harmony.Patch(start, postfix: registerFloorTrap);
            }

            MethodInfo mineCartSwitchCollision = AccessTools.Method(typeof(MineCartSwitch), "HandleRigidbodyCollision",
                new Type[] { typeof(CollisionData) });
            if (mineCartSwitchCollision != null)
                harmony.Patch(mineCartSwitchCollision,
                    prefix: new HarmonyMethod(hooks.GetMethod("MineCartSwitchCollisionPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("MineCartSwitchCollisionPostfix")));

            MethodInfo flamePipeCollision = AccessTools.Method(typeof(ForgeFlamePipeController), "HandleRigidbodyCollision",
                new Type[] { typeof(CollisionData) });
            if (flamePipeCollision != null)
                harmony.Patch(flamePipeCollision,
                    prefix: new HarmonyMethod(hooks.GetMethod("FlamePipeCollisionPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("FlamePipeCollisionPostfix")));
            MethodInfo flamePipeBeam = AccessTools.Method(typeof(ForgeFlamePipeController), "HandleBeamCollision",
                new Type[] { typeof(BeamController) });
            if (flamePipeBeam != null)
                harmony.Patch(flamePipeBeam,
                    prefix: new HarmonyMethod(hooks.GetMethod("FlamePipeBeamPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("FlamePipeBeamPostfix")));

            MethodInfo brazierInteract = AccessTools.Method(typeof(BrazierController), "Interact",
                new Type[] { typeof(PlayerController) });
            if (brazierInteract != null)
                harmony.Patch(brazierInteract,
                    prefix: new HarmonyMethod(hooks.GetMethod("BrazierInteractPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("BrazierInteractPostfix")));
            MethodInfo brazierCollision = AccessTools.Method(typeof(BrazierController), "OnPlayerCollision",
                new Type[] { typeof(PlayerController) });
            if (brazierCollision != null)
                harmony.Patch(brazierCollision,
                    prefix: new HarmonyMethod(hooks.GetMethod("BrazierCollisionPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("BrazierCollisionPostfix")));

            MethodInfo warpWingTrigger = AccessTools.Method(typeof(WarpWingPortalController), "HandleTriggerEntered",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (warpWingTrigger != null)
                harmony.Patch(warpWingTrigger, prefix: new HarmonyMethod(hooks.GetMethod("WarpWingTriggerPrefix")));
            MethodInfo warpWingTeleport = AccessTools.Method(typeof(WarpWingPortalController), "DoTeleport",
                new Type[] { typeof(PlayerController) });
            if (warpWingTeleport != null)
                harmony.Patch(warpWingTeleport, prefix: new HarmonyMethod(hooks.GetMethod("WarpWingTeleportPrefix")));
            MethodInfo marineLavaTrigger = AccessTools.Method(typeof(BossFinalMarineLavaController), "OnTriggerCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (marineLavaTrigger != null)
                harmony.Patch(marineLavaTrigger, prefix: new HarmonyMethod(hooks.GetMethod("MarineLavaTriggerPrefix")));

            MethodInfo alarmCollision = AccessTools.Method(typeof(AlarmMushroom), "HandleTriggerCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (alarmCollision != null)
                harmony.Patch(alarmCollision, prefix: new HarmonyMethod(hooks.GetMethod("AlarmMushroomCollisionPrefix")));
            MethodInfo alarmTrigger = AccessTools.Method(typeof(AlarmMushroom), "Trigger");
            if (alarmTrigger != null)
                harmony.Patch(alarmTrigger, prefix: new HarmonyMethod(hooks.GetMethod("AlarmMushroomTriggerPrefix")));

            MethodInfo warpPointTrigger = AccessTools.Method(typeof(WarpPointHandler), "HandleTriggerEntered",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (warpPointTrigger != null)
                harmony.Patch(warpPointTrigger, prefix: new HarmonyMethod(hooks.GetMethod("WarpPointTriggerPrefix")));

            MethodInfo babyDragunUpdate = AccessTools.Method(typeof(BabyDragunJailController), "Update");
            if (babyDragunUpdate != null)
                harmony.Patch(babyDragunUpdate,
                    prefix: new HarmonyMethod(hooks.GetMethod("BabyDragunJailUpdatePrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("BabyDragunJailUpdatePostfix")));
            MethodInfo babyDragunDestroy = AccessTools.Method(typeof(BabyDragunJailController), "OnDestroy");
            if (babyDragunDestroy != null)
                harmony.Patch(babyDragunDestroy, prefix: new HarmonyMethod(hooks.GetMethod("BabyDragunJailDestroyPrefix")));

            MethodInfo secretSwitchInteract = AccessTools.Method(typeof(SimpleSecretRoomTrigger), "Interact",
                new Type[] { typeof(PlayerController) });
            if (secretSwitchInteract != null)
                harmony.Patch(secretSwitchInteract,
                    prefix: new HarmonyMethod(hooks.GetMethod("SimpleSecretSwitchInteractPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("SimpleSecretSwitchInteractPostfix")));
            MethodInfo secretSwitchTrigger = AccessTools.Method(typeof(SimpleSecretRoomTrigger), "HandleTrigger",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody) });
            if (secretSwitchTrigger != null)
                harmony.Patch(secretSwitchTrigger,
                    prefix: new HarmonyMethod(hooks.GetMethod("SimpleSecretSwitchTriggerPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("SimpleSecretSwitchTriggerPostfix")));

            MethodInfo interactableDoorInteract = AccessTools.Method(typeof(InteractableDoorController), "Interact",
                new Type[] { typeof(PlayerController) });
            if (interactableDoorInteract != null)
                harmony.Patch(interactableDoorInteract,
                    prefix: new HarmonyMethod(hooks.GetMethod("InteractableDoorInteractPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("InteractableDoorInteractPostfix")));
            MethodInfo interactableDoorOpen = AccessTools.Method(typeof(InteractableDoorController), "Open");
            if (interactableDoorOpen != null)
                harmony.Patch(interactableDoorOpen,
                    postfix: new HarmonyMethod(hooks.GetMethod("InteractableDoorOpenPostfix")));

            MethodInfo secretRoomOpenDoor = AccessTools.Method(typeof(SecretRoomManager), "OpenDoor", Type.EmptyTypes);
            if (secretRoomOpenDoor != null)
                harmony.Patch(secretRoomOpenDoor,
                    postfix: new HarmonyMethod(hooks.GetMethod("ComplexSecretDoorOpenPostfix")));

            MethodInfo portalGunTrigger = AccessTools.Method(typeof(PortalGunPortalController), "HandleTriggerCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (portalGunTrigger != null)
                harmony.Patch(portalGunTrigger, prefix: new HarmonyMethod(hooks.GetMethod("PortalGunTriggerPrefix")));

            MethodInfo slideCollision = AccessTools.Method(typeof(SlideSurface), "OnPreRigidbodyCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                    typeof(SpeculativeRigidbody), typeof(PixelCollider) });
            if (slideCollision != null)
                harmony.Patch(slideCollision, prefix: new HarmonyMethod(hooks.GetMethod("SlideSurfaceCollisionPrefix")));

            MethodInfo bridgeRegen = AccessTools.Method(typeof(InvisibleBridgeMaker), "RegenerateBridge");
            if (bridgeRegen != null)
                harmony.Patch(bridgeRegen,
                    prefix: new HarmonyMethod(hooks.GetMethod("InvisibleBridgeRegeneratePrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("InvisibleBridgeRegeneratePostfix")));
            MethodInfo bridgeDamaged = AccessTools.Method(typeof(InvisibleBridgeMaker), "HandlePlayerDamaged",
                new Type[] { typeof(PlayerController) });
            if (bridgeDamaged != null)
                harmony.Patch(bridgeDamaged, prefix: new HarmonyMethod(hooks.GetMethod("InvisibleBridgeDamagedPrefix")));

            MethodInfo trapEnemyActivate = AccessTools.Method(typeof(TrapEnemyConfigurator), "Activate",
                new Type[] { typeof(PlayerController) });
            if (trapEnemyActivate != null)
                harmony.Patch(trapEnemyActivate, prefix: new HarmonyMethod(hooks.GetMethod("TrapEnemyActivatePrefix")));
            MethodInfo trapEnemyUpdate = AccessTools.Method(typeof(TrapEnemyConfigurator), "Update");
            if (trapEnemyUpdate != null)
                harmony.Patch(trapEnemyUpdate, prefix: new HarmonyMethod(hooks.GetMethod("TrapEnemyUpdatePrefix")));

            MethodInfo eggTrigger = AccessTools.Method(typeof(GungeonEggItem), "HandleTriggerCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(SpeculativeRigidbody), typeof(CollisionData) });
            if (eggTrigger != null)
                harmony.Patch(eggTrigger, prefix: new HarmonyMethod(hooks.GetMethod("GungeonEggTriggerPrefix")));
            MethodInfo eggHatch = AccessTools.Method(typeof(GungeonEggItem), "HatchToDragun");
            if (eggHatch != null)
                harmony.Patch(eggHatch,
                    prefix: new HarmonyMethod(hooks.GetMethod("GungeonEggHatchPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("GungeonEggHatchPostfix")));

            MethodInfo crushTrigger = AccessTools.Method(typeof(ForgeCrushDoorController), "HandleTrigger");
            if (crushTrigger != null)
                harmony.Patch(crushTrigger,
                    prefix: new HarmonyMethod(hooks.GetMethod("CrushDoorTriggerPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("CrushDoorTriggerPostfix")));
            MethodInfo crushImpact = AccessTools.Method(typeof(ForgeCrushDoorController), "HandleAnimationEvent");
            if (crushImpact != null)
                harmony.Patch(crushImpact,
                    prefix: new HarmonyMethod(hooks.GetMethod("CrushDoorImpactPrefix")));

            harmony.Patch(AccessTools.Method(typeof(BasicBeamController), "FindBeamTarget"),
                transpiler: new HarmonyMethod(hooks, "BeamTargetMinorTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(BasicBeamController), "HandleBeamFrame"),
                transpiler: new HarmonyMethod(hooks, "BeamFrameMinorTranspiler"));
            MethodInfo minorContact = AccessTools.Method(typeof(MinorBreakable), "OnPreCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                    typeof(SpeculativeRigidbody), typeof(PixelCollider) });
            if (minorContact != null)
                harmony.Patch(minorContact, prefix: new HarmonyMethod(hooks.GetMethod("MinorProjectileCollisionPrefix")));
            MethodInfo minorBreak = AccessTools.Method(typeof(MinorBreakable), "Break", Type.EmptyTypes);
            if (minorBreak != null)
                harmony.Patch(minorBreak, prefix: new HarmonyMethod(hooks.GetMethod("MinorBreakPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("MinorBreakPostfix")));
            MethodInfo minorBreakDirection = AccessTools.Method(typeof(MinorBreakable), "Break",
                new Type[] { typeof(Vector2) });
            if (minorBreakDirection != null)
                harmony.Patch(minorBreakDirection, prefix: new HarmonyMethod(hooks.GetMethod("MinorBreakPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("MinorBreakPostfix")));
            MethodInfo majorBreak = AccessTools.Method(typeof(MajorBreakable), "Break",
                new Type[] { typeof(Vector2) });
            if (majorBreak != null)
                harmony.Patch(majorBreak, prefix: new HarmonyMethod(hooks.GetMethod("MajorBreakPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("MajorBreakPostfix")));
            MethodInfo majorDamage = AccessTools.Method(typeof(MajorBreakable), "ApplyDamage",
                new Type[] { typeof(float), typeof(Vector2), typeof(bool), typeof(bool), typeof(bool) });
            if (majorDamage != null)
                harmony.Patch(majorDamage, prefix: new HarmonyMethod(hooks.GetMethod("MajorDamagePrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("MajorDamagePostfix")));
            MethodInfo objectBreak = AccessTools.Method(typeof(BreakableObject), "Break",
                Type.EmptyTypes);
            if (objectBreak != null)
                harmony.Patch(objectBreak, prefix: new HarmonyMethod(hooks.GetMethod("BreakableObjectPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("BreakableObjectPostfix")));
            MethodInfo foldingEffect = AccessTools.Method(typeof(FoldingTableItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (foldingEffect != null)
                harmony.Patch(foldingEffect,
                    prefix: new HarmonyMethod(hooks.GetMethod("FoldingTablePrePrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("FoldingTablePostfix")));
            MethodInfo tableFlocking = AccessTools.Method(typeof(TableFlipItem), "HandleTableFlocking");
            if (tableFlocking != null)
                harmony.Patch(tableFlocking, prefix: new HarmonyMethod(hooks.GetMethod("TableFlockingPrefix")),
                    finalizer: new HarmonyMethod(hooks.GetMethod("TableFlockingFinalizer")));
            MethodInfo tableRocket = AccessTools.Method(typeof(TableFlipItem), "HandleProjectileEffect");
            if (tableRocket != null)
                harmony.Patch(tableRocket, prefix: new HarmonyMethod(hooks.GetMethod("TableRocketPrefix")));
            InstallTableRageHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(Chest), "Interact", new Type[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(hooks, "ChestKeyInteractPrefix"),
                transpiler: new HarmonyMethod(hooks, "RatChestInteractTranspiler"),
                finalizer: new HarmonyMethod(hooks, "ChestSharedKeyFinalizer"));
            MethodInfo chestOpen = AccessTools.Method(typeof(Chest), "Open",
                new Type[] { typeof(PlayerController) });
            if (chestOpen != null)
                harmony.Patch(chestOpen, prefix: new HarmonyMethod(hooks.GetMethod("ChestOpenPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("ChestOpenPostfix")),
                    transpiler: new HarmonyMethod(hooks, "CoopChestTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "OnBroken"),
                prefix: new HarmonyMethod(hooks, "CoopChestBrokenPrefix"),
                transpiler: new HarmonyMethod(hooks, "CoopChestTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "Initialize"),
                prefix: new HarmonyMethod(hooks, "CoopChestInitializePrefix"),
                transpiler: new HarmonyMethod(hooks, "CoopChestTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "ConfigureOnPlacement"),
                postfix: new HarmonyMethod(hooks, "CoopChestPlacementPostfix"));
            MethodInfo floorChestPlacer = AccessTools.Method(typeof(FloorChestPlacer), "ConfigureOnPlacement",
                new Type[] { typeof(RoomHandler) });
            if (floorChestPlacer != null)
                harmony.Patch(floorChestPlacer,
                    prefix: new HarmonyMethod(hooks, "FloorChestPlacerPrefix"),
                    postfix: new HarmonyMethod(hooks, "FloorChestPlacerPostfix"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "ToggleCoopChests"),
                prefix: new HarmonyMethod(hooks, "CoopChestTogglePrefix"));
            foreach (string method in new string[] { "BecomeCoopChest", "UnbecomeCoopChest" })
                harmony.Patch(AccessTools.Method(typeof(Chest), method),
                    prefix: new HarmonyMethod(hooks, "CoopChestTransformPrefix"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "GiveCoopPartnerBack"),
                prefix: new HarmonyMethod(hooks, "CoopChestGivePrefix"));
            harmony.Patch(NativeChestResurrection,
                transpiler: new HarmonyMethod(hooks, "ChestResurrectionTranspiler"));
            MethodInfo chestRoomEntered = AccessTools.Method(typeof(Chest), "RoomEntered",
                new Type[] { typeof(PlayerController) });
            if (chestRoomEntered != null)
                harmony.Patch(chestRoomEntered, prefix: new HarmonyMethod(hooks.GetMethod("ChestRoomEnteredPrefix")));
            MethodInfo chestTriggerCountdown = AccessTools.Method(typeof(Chest), "TriggerCountdownTimer");
            if (chestTriggerCountdown != null)
                harmony.Patch(chestTriggerCountdown, postfix: new HarmonyMethod(hooks.GetMethod("ChestTriggerCountdownPostfix")));
            MethodInfo chestCountdown = AccessTools.Method(typeof(Chest), "HandleExplosionCountdown",
                new Type[] { typeof(ChestFuseController) });
            if (chestCountdown != null)
                harmony.Patch(chestCountdown, postfix: new HarmonyMethod(hooks.GetMethod("ChestFuseCountdownPostfix")));
            MethodInfo chestForceKillFuse = AccessTools.Method(typeof(Chest), "ForceKillFuse", Type.EmptyTypes);
            if (chestForceKillFuse != null)
                harmony.Patch(chestForceKillFuse,
                    prefix: new HarmonyMethod(hooks.GetMethod("ChestForceKillFusePrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("ChestForceKillFusePostfix")));
            if (ChestExplodeInSadnessMethod != null)
                harmony.Patch(ChestExplodeInSadnessMethod,
                    prefix: new HarmonyMethod(hooks.GetMethod("ChestExplodeInSadnessPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("ChestExplodeInSadnessPostfix")));
            // R87：TankTreader 石柱。原生 `OnPreRigidbodyCollision` 是唯一入口，且是**纯本地**
            // 状态机（Default/Damaged/Destroyed，Destroyed 时 `Exploder.Explode` 造成伤害）。
            // 主机 postfix 读 `m_state` 发布权威态；客户端 prefix 在远程 TankTreader 弹跳物命中时
            // 抑制本地原生转移（返回 false），由重放应用主机态 —— 绝不本地触发 Exploder。
            MethodInfo column = AccessTools.Method(typeof(BreakableColumn), "OnPreRigidbodyCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                    typeof(SpeculativeRigidbody), typeof(PixelCollider) });
            if (column != null)
                harmony.Patch(column,
                    prefix: new HarmonyMethod(hooks.GetMethod("BreakableColumnCollisionPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("BreakableColumnCollisionPostfix")));
            else LogBoth("Column hook target missing: BreakableColumn.OnPreRigidbodyCollision");
            LogBoth("Environment hooks applied: breakables, tables and chests are host-authoritative.");
        }

        // 0x85 only flows host -> client (request transactions). Use the existing
        // 40-byte 0x7D return path with kind zero and a reserved status: C399
        // hosts ignore it before transaction admission. Never infer ACKs from order.
        private const byte EnvironmentAppliedReceipt = 254;

        private readonly EnvironmentReceipts[] terminalPeers = new EnvironmentReceipts[MaxPeers + 1];
        private uint terminalAudience;

        private const float TrapIndexRefreshSeconds = 0.5f;
        private static Dungeon trapIndexDungeon;
        private static FloorScenes trapIndexScenes;
        private static float trapIndexRefreshAt;
        private static readonly List<GameObject> trapIndexRoots = new List<GameObject>();
        private static readonly List<BraveBehaviour> trapIndexScratch = new List<BraveBehaviour>();
        private static readonly FloorTrapTargets<HangingObjectController> cachedHangingTraps =
            new FloorTrapTargets<HangingObjectController>(false);
        private static readonly FloorTrapTargets<BasicTrapController> cachedBasicTraps =
            new FloorTrapTargets<BasicTrapController>(false);
        private static readonly FloorTrapTargets<ForgeCrushDoorController> cachedCrushDoors =
            new FloorTrapTargets<ForgeCrushDoorController>(true);
        private static readonly FloorTrapTargets<MineCartSwitch> cachedMineCartSwitches =
            new FloorTrapTargets<MineCartSwitch>(true, true);
        private static readonly FloorTrapTargets<ForgeFlamePipeController> cachedFlamePipes =
            new FloorTrapTargets<ForgeFlamePipeController>(true);
        private static readonly FloorTrapTargets<BrazierController> cachedBraziers =
            new FloorTrapTargets<BrazierController>(true);
        private static readonly FloorTrapTargets<AlarmMushroom> cachedAlarmMushrooms =
            new FloorTrapTargets<AlarmMushroom>(true, true);

        private void SettleChestKey(uint txn, byte status)
        {
            ChestKeyEscrow escrow;
            if (!chestKeyEscrows.TryGetValue(txn, out escrow)) return;
            chestKeyEscrows.Remove(txn);
            if (!settledChestKeyTxnTombstones.Add(txn)) return;
            if (status != EnvironmentAckApplied) escrow.Refund();
            else if (!escrow.ratKey) GameStatsManager.Instance.RegisterStatChange(TrackedStats.CHESTS_UNLOCKED_WITH_KEY_BULLETS, 1f);
        }

        private void CancelUnsentChestKeys(float now)
        {
            if (chestKeyEscrows.Count == 0) return;
            bool connected = ChestRequestConnectionReady;
            for (int index = pendingEnvironmentSends.Count - 1; index >= 0; index--)
            {
                byte[] packet = pendingEnvironmentSends[index];
                if (packet[25] != EnvironmentChest) continue;
                uint txn = BitConverter.ToUInt32(packet, 12);
                ChestKeyEscrow escrow;
                if (!chestKeyEscrows.TryGetValue(txn, out escrow)
                    || (connected && now < escrow.queuedAt + EnvironmentRequestTotalTimeout)) continue;
                pendingEnvironmentSends.RemoveAt(index);
                SettleChestKey(txn, EnvironmentAckUnknown);
            }
            if (chestKeyEscrows.Count == 0) return;
            chestKeyEscrowCleanupScratch.Clear();
            foreach (KeyValuePair<uint, ChestKeyEscrow> pair in chestKeyEscrows)
            {
                if (!pendingEnvironmentRequests.ContainsKey(pair.Key)
                    && ((!connected && now >= pair.Value.queuedAt + 0.5f)
                        || now >= pair.Value.queuedAt + 5.5f))
                {
                    chestKeyEscrowCleanupScratch.Add(pair.Key);
                }
            }
            for (int i = 0; i < chestKeyEscrowCleanupScratch.Count; i++)
            {
                uint orphanTxn = chestKeyEscrowCleanupScratch[i];
                pendingEnvironmentRequests.Remove(orphanTxn);
                SettleChestKey(orphanTxn, EnvironmentAckUnknown);
            }
            chestKeyEscrowCleanupScratch.Clear();
        }

        private void RefundChestKeyEscrows()
        {
            foreach (ChestKeyEscrow escrow in chestKeyEscrows.Values) escrow.Refund();
            chestKeyEscrows.Clear();
        }

        private const float UnknownBreakableCooldownSeconds = 2.0f;
        private readonly Dictionary<long, float> clientKnownUnknownBreakables = new Dictionary<long, float>();

        private readonly List<uint> environmentAnsweredScratch = new List<uint>();

        // Pure decision seam for the retry loop, so the "a retry never extends
        // the deadline" rule is testable without waiting on the wall clock.
        //   0 = keep waiting, 1 = resend now, 2 = give up (failure).
        private const int EnvironmentRequestWait = 0;
        private const int EnvironmentRequestResend = 1;
        private const int EnvironmentRequestExpire = 2;

        // Client -> host: "my player pushed this flipped table here".  The
        // packet reuses the table-flip format with [6]=1 marking a push
        // report, so no protocol version change is needed.
        private const float TablePushReportInterval = 0.1f;
        private const float TablePushDistanceSq = 0.04f;
        private float tablePushReportTimer;
        private float hostTablePushTimer;
        private readonly List<KeyValuePair<int, Vector2>> tablePushScratch =
            new List<KeyValuePair<int, Vector2>>();

        // The old postfix picked the table nearest the player within 3
        // units - usually one the floor already shipped.  Clients then
        // spawned a duplicate next to it whenever their native copy had
        // drifted out of the 1.5-unit match radius (the stray silver
        // tables).  Publish only tables DoEffect actually created, by
        // diffing the table set before and after the native call.
        private static readonly System.Collections.Generic.HashSet<FlippableCover> tablesBeforeFoldingEffect =
            new System.Collections.Generic.HashSet<FlippableCover>();

        private bool EnvironmentSceneReady()
        {
            return !generationAssemblyOpen && currentFloorDescriptor != null
                && !IsHostOrClientLoading() && NativeFloorReady(currentFloorDescriptor);
        }

        private void TickEnvironment(float dt)
        {
            TickNpcBlockner();
            TickNpcTutorial();
            if (!sessionStarted || !EnvironmentSceneReady())
            {
                if (chestKeyEscrows.Count != 0) CancelUnsentChestKeys(Time.unscaledTime);
                return;
            }
            environmentReplaysThisFrame = 1;
            TickRatMaze(dt);
            TickRatBossRooms(dt);
            TickRatTrapdoors(dt);
            TickSellPresentation();
            TickRatTheft();
            TickCursePotStates();
            TickPressureDoorTerminals(dt);
            TickFireplaces(dt);
            TickKickables(dt);
            TickCrestDoorStates(dt);
            TickCompatChestReconnect(dt);
            // Pushing a flipped table must feel continuous, so its report runs
            // on its own fast cadence instead of the 0.75s environment tick.
            if (IsClient) TickClientTablePush(dt);
            else TickHostTablePush(dt);
            DrainEnvironmentReplays(EnvironmentReplayDrainPerFrame);
            TickHostEnvironmentRequests();
            if (!IsClient) TickEnvironmentConvergence();
            environmentSnapshotTimer -= dt;
            if (environmentSnapshotTimer <= 0f && environmentMaintenanceStage < 0) environmentMaintenanceStage = 0;
            switch (environmentMaintenanceStage)
            {
                case 0: TickTorches(); break;
                case 1: TickDemonFaceWater(); break;
                case 2: WarmEnvironmentKindsForIdsDump(); break;
                case 3: LogPathingTrapVis(); break;
                case 4: if (IsClient) TickClientDragunBridge(); break;
            }
            if (environmentMaintenanceStage >= 0)
                environmentMaintenanceStage = environmentMaintenanceStage == 4 ? -1 : environmentMaintenanceStage + 1;
            if (environmentSnapshotTimer > 0f) return;
            environmentSnapshotTimer = 0.75f;
            if (IsClient)
            {
                foreach (EnvironmentState state in environmentStates.Values)
                    if (state.kind == EnvironmentSellPit && !state.terminalTrigger) ApplySellPitState(state);
                // Bounded per tick: a room's whole snapshot arrives at once and
                // replaying all of it in one frame is what produced the 127ms
                // client frame.  Leftovers stay pending for the next tick.
                DrainPendingEnvironmentObjects(EnvironmentStatesPerTick / 2);
                DrainPendingTableFlips(EnvironmentStatesPerTick / 2);
                TickEnvironmentRequests();
                return;
            }
            // Flipped tables stay pushable (native CanBePushed physics).
            // A player pushing one moves it only locally: republish the new
            // authoritative pose with a bumped revision until convergence.
            RefreshPushScratch();
            int hostProcessed = Math.Min(EnvironmentStatesPerTick, tablePushScratch.Count);
            while (hostProcessed-- > 0)
            {
                if (environmentPushCursor >= tablePushScratch.Count) environmentPushCursor = 0;
                KeyValuePair<int, Vector2> flip = tablePushScratch[environmentPushCursor++];
                FlippableCover pushed = FindTable(flip.Key, flip.Value, EnvironmentSourceDrain);
                if (pushed == null || !pushed.IsFlipped) continue;
                Vector2 now = TableWorldPosition(pushed);
                if (((Vector2)now - flip.Value).sqrMagnitude > 0.03f)
                {
                    tableFlipPositions[flip.Key] = now;
                    tablePushDirty = true;
                    flipDue.Wake();
                    uint bumped = tableRevisions[flip.Key] + 1u;
                    if (bumped == 0) bumped = 1;
                    tableRevisions[flip.Key] = bumped;
                    tablePushAuthors[flip.Key] = 0;
                    tableFlipSentAt[flip.Key] = -99f;  // resend immediately
                    LogBoth("Pushed table id=" + flip.Key + " moved to " + now.ToString("0.0"));
                }
            }
            RepublishCustomChestVisuals();
        }

        private void TickEnvironmentConvergence()
        {
            RefreshTerminalPeers();
            int peerCount = 0;
            for (int i = 1; i < terminalPeers.Length; i++)
                if (terminalPeers[i] != null) peerCount++;
            if (scannedAudience != terminalAudience || scannedPeerCount != peerCount)
            {
                scannedAudience = terminalAudience;
                scannedPeerCount = peerCount;
                environmentStates.Replay();
                flipDue.Wake();
            }
            // Keys are append-only until reset. Always fetch the live pose below.
            if (environmentFlipBroadcastScratch.Count != tableFlipPositions.Count)
            {
                environmentFlipBroadcastScratch.Clear();
                foreach (KeyValuePair<int, Vector2> flip in tableFlipPositions) environmentFlipBroadcastScratch.Add(flip);
            }
            int flipSweepGen = environmentSweepResetGen;
            int flipBudget = flipDue.Budget(environmentFlipBroadcastScratch.Count, 2, Time.unscaledTime);
            while (flipBudget-- > 0 && flipSweepGen == environmentSweepResetGen && environmentFlipBroadcastScratch.Count > 0)
            {
                if (environmentFlipBroadcastCursor >= environmentFlipBroadcastScratch.Count) environmentFlipBroadcastCursor = 0;
                KeyValuePair<int, Vector2> flip = environmentFlipBroadcastScratch[environmentFlipBroadcastCursor++];
                uint revision;
                byte direction;
                if (!tableRevisions.TryGetValue(flip.Key, out revision)
                    || !tableDirections.TryGetValue(flip.Key, out direction)) continue;
                uint sentRevision;
                if (!environmentFlipConvergenceRevision.TryGetValue(flip.Key, out sentRevision) || sentRevision != revision)
                {
                    environmentFlipConvergenceRevision[flip.Key] = revision;
                    environmentFlipConvergenceUntil[flip.Key] = Time.unscaledTime + 3f;
                }
                float sent;
                float interval = Time.unscaledTime < environmentFlipConvergenceUntil[flip.Key] ? 0.75f : 5f;
                if (!tableFlipSentAt.TryGetValue(flip.Key, out sent)) continue;
                if (Time.unscaledTime - sent <= interval)
                {
                    flipDue.Schedule(sent + interval);
                    continue;
                }
                flipDue.Schedule(Time.unscaledTime + interval);
                Vector2 position;
                if (!tableFlipPositions.TryGetValue(flip.Key, out position)) continue;
                tableFlipSentAt[flip.Key] = Time.unscaledTime;
                byte[] packet = new byte[TableFlipPacketSize];
                ProjectileWire.WriteUInt32(packet, 0, Magic);
                packet[4] = MsgTableFlip;
                packet[7] = ProtocolRevision;
                ProjectileWire.WriteUInt32(packet, 8, unchecked((uint)flip.Key));
                ProjectileWire.WriteUInt32(packet, 12, revision);
                ProjectileWire.WriteSingle(packet, 16, position.x);
                ProjectileWire.WriteSingle(packet, 20, position.y);
                packet[24] = direction;
                packet[25] = 1;
                byte pushingSlot;
                if (tablePushAuthors.TryGetValue(flip.Key, out pushingSlot)) packet[26] = pushingSlot;
                WriteTableFlipOrigin(packet, flip.Key);
                BroadcastWorldPacket(packet);
            }
            // Terminal states are lossy-UDP critical, exactly like flips: a
            // single lost datagram would otherwise leave a pot unbroken or a
            // chest closed on one client forever, so republish until every
            // client has converged (receivers dedupe by revision).
            EnvironmentDue due = environmentStates.due;
            int stateSweepGen = environmentSweepResetGen;
            int stateBudget = due.Budget(environmentStates.pending.Count, EnvironmentStatesPerTick - 2, Time.unscaledTime);
            while (stateBudget-- > 0 && stateSweepGen == environmentSweepResetGen && environmentStates.pending.Count > 0)
            {
                EnvironmentState state = environmentStates.Take();
                if (state.ledger != environmentStates) continue;
                bool terminal = IsReceiptTerminal(state);
                if (terminal && AllTerminalPeersApplied(state)) continue;
                environmentStates.Retain(state);
                if (state.kind == EnvironmentMinor && state.destroyed && HasCapturedKickableBreak(state.id))
                {
                    due.Schedule(0f);
                    continue;
                }
                if (state.convergenceRevision != state.revision)
                {
                    state.convergenceRevision = state.revision;
                    state.convergenceUntil = Time.unscaledTime + 3f;
                }
                if (state.lastStatus == EnvironmentChestFuseLit && (state.fuseChest == null || state.fuseChest.IsBroken || state.fuseChest.IsOpen))
                {
                    if (state.fuseChest != null && state.fuseChest.IsBroken) { state.destroyed = true; state.lastStatus = EnvironmentBroken; }
                    else state.lastStatus = EnvironmentOpened;
                    continue;
                }
                bool activeFuseRepublish = state.lastStatus == EnvironmentChestFuseLit
                    || (state.lastStatus == EnvironmentChestFuseKilled && Time.unscaledTime < state.fuseKillRepublishUntil);
                float interval = activeFuseRepublish || Time.unscaledTime < state.convergenceUntil ? 0.75f : 5f;
                if ((state.bossRewardChest != null || state.destroyed || state.lastStatus == EnvironmentOpened
                        || (state.kind == EnvironmentTableSpawn && state.lastStatus == EnvironmentSpawned)
                        || state.lastStatus == EnvironmentChestCarried
                        || state.lastStatus == EnvironmentTruthChestUnsealed
                        || activeFuseRepublish
                        || (state.terminalTrigger && state.lastStatus == EnvironmentTriggered)
                        || (state.kind == EnvironmentTrap && state.lastStatus == EnvironmentTriggered && state.switchDirection != 0))
                    && ((terminal && state.publishedAudience != terminalAudience)
                        || Time.unscaledTime - state.lastPublished > interval))
                    PublishEnvironmentState(state, state.lastStatus, state.switchDirection);
                // A lit fuse also depends on mutable Unity state, so poll it.
                due.Schedule(state.lastStatus == EnvironmentChestFuseLit ? 0f : state.lastPublished + interval);
            }
        }

        private void ClearEnvironmentState()
        {
            ClearBossLightHelpers();
            ClearCustomChestVisuals();
            ClearCompatChestReconnectState();
            ClearRatMaze();
            ClearRatBossRooms();
            ClearRatTrapdoors();
            ClearBigShotgun();
            ClearNpcBlockner();
            ClearNpcTutorial();
            ClearSellPresentation();
            ClearRatTheftState();
            mirrorShatters.Clear();
            remoteClientMirrorShatters.Clear();
            localClientMirrorCursePending.Clear();
            cursePotStates.Clear();
            cursePotReportLedgers.Clear();
            torchStates.Clear();
            ClearChestCarrySources();
            ClearDoorLockState();
            ClearPressureDoorTerminals();
            ClearFireplaces();
            ClearKickables();
            ClearCrestDoorStates();
            tablePushScratch.Clear();
            tablePushReportTimer = hostTablePushTimer = 0f;
            tableRevisions.Clear();
            tableDirections.Clear();
            tableFlipPositions.Clear();
            tablePushAuthors.Clear();
            tableFlipOrigins.Clear();
            tableChainOrigin = null;
            tableRageSource = null;
            tablePendingPushRevisions.Clear();
            tableFlipSentAt.Clear();
            ClearColumnState();
            RefundChestKeyEscrows();
            pendingEnvironmentRequests.Clear();
            clientKnownUnknownBreakables.Clear();
            // Review P1-02: the deferred host queue and the queued client
            // replays are part of the world generation too; a request admitted
            // before a floor change must not be applied to the next floor.
            pendingHostEnvironmentRequests.Clear();
            pendingHostEnvironmentCount = 0;
            pendingHostEnvironmentCursor = 0;
            // P2-1 (H1): the per-connection dedup ledger must share the queue's lifecycle.
            // Clearing the pending queue but not the ledger left every txn already Admitted
            // on the old floor "known" forever, so a fresh request that reused the txn number
            // after a floor change was answered `Applied` without the host ever executing the
            // break ("fresh ACK for a break the host never made").  Peers survive floor
            // changes, so their ledgers have to be cleared here.
            foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
                if (kv.Value != null && kv.Value.environmentLedger != null) kv.Value.environmentLedger.Clear();
            // P2-2 (H2): the client transaction counter is the other half of the same
            // lifecycle - it must not keep counting across a floor boundary that resets the
            // ledger, or the ledger and the counter stay permanently out of step.
            EnvTransactionCursor cursor = new EnvTransactionCursor(environmentRequestCounter);
            cursor.Reset();
            environmentRequestCounter = cursor.Current;
            // P2-3 (M12): a client's queued sends belong to the floor that produced them;
            // replaying them onto the next floor would break terrain the host rebuilt.
            pendingEnvironmentSends.Clear();
            environmentRequestCounterResets++;
            pendingEnvironmentReplays.Clear();
            pendingEnvironmentReplayAt.Clear();
            pendingEnvironmentReplayEpoch.Clear();
            pendingEnvironmentReplayFloor.Clear();
            pendingEnvironmentReplayDeferredAt.Clear();
            pendingEnvironmentReplayAttempts.Clear();
            pendingEnvironmentReplayFirstAt.Clear();
            pendingTableFlipAttempts.Clear();
            pendingTableFlipFirstAt.Clear();
            pendingTableFlipRetryAt.Clear();
            pendingEnvironmentScratch.Clear();
            pendingTableFlipScratch.Clear();
            pendingEnvironmentCursor = pendingTableFlipCursor = 0;
            flipDue.Wake();
            scannedAudience = 0;
            scannedPeerCount = 0;
            tablePushDirty = false;
            environmentSweepResetGen++;
            environmentFlipBroadcastScratch.Clear();
            environmentFlipConvergenceUntil.Clear();
            environmentFlipConvergenceRevision.Clear();
            environmentFlipBroadcastCursor = environmentPushCursor = 0;
            environmentIdsDumped = false;
            environmentKindsRebuiltMask = 0;
            environmentIdsDumpScratch.Clear();
            // R5：新的一层重新热身（截止时间在第一次调用时按当前时刻起算）。
            environmentIdsWarmPending = true;
            environmentIdsWarmDeadline = 0f;
            environmentProbeDumped = false;
            environmentIndex.Clear();
            environmentTableIdByInstance.Clear();
            if (bossRevival != null) RestoreCoopPlayer(bossRevivingPlayer.healthHaver.IsDead);
            if (chestRevival != null) RestoreCoopPlayer(chestRevivingPlayer.healthHaver.IsDead);
            if (cookieRevival != null) RestoreCoopPlayer(cookieRevivingPlayer != null && cookieRevivingPlayer.healthHaver.IsDead);
            if (coopChestMode)
            {
                coopChestMode = false;
                NativeCoopChestMode.SetValue(null, false);
            }
            foreach (KeyValuePair<Chest, CoopChestTransform> entry in coopChestTransforms)
            {
                CoopChestTransform transform = entry.Value;
                if (transform.routine != null)
                {
                    if (transform.owner != null) transform.owner.StopCoroutine(transform.routine);
                    ((IDisposable)transform.routine).Dispose();
                }
                if (entry.Key != null && transform.owner != null
                    && entry.Key.overrideOpenAnimName == "coop_chest_open")
                    transform.owner.StartCoroutine((System.Collections.IEnumerator)NativeChestTransform.Invoke(entry.Key, new object[] { true }));
            }
            coopChestTransforms.Clear();
            // 冻结 id 属于"这一层那些对象"：换层后实例全换，冻结表必须跟着换（否则新对象会继承旧 id）。
            environmentFrozenIdByInstance.Clear();
            chestFrozenIdByInstance.Clear();
            chestIdAliases.Clear();
            pendingUnlockedChestOpens.Clear();
            hostOpeningChestInstances.Clear();
            settledChestKeyTxnTombstones.Clear();
            completedMimicChestSources.Clear();
            completedMimicPedestalSources.Clear();
            environmentMissLoggedIds.Clear();
            environmentIndexMissingUntil.Clear();
            minorList.Clear();
            majorList.Clear();
            breakableList.Clear();
            tableList.Clear();
            environmentSceneObjects.Clear();
            for (int i = 0; i < environmentKindWarm.Length; i++)
            {
                environmentKindWarm[i] = false;
                environmentKindNextRebuildAt[i] = 0f;
            }
            Array.Clear(terminalPeers, 0, terminalPeers.Length);
            terminalAudience = 0;
            environmentStates.Clear();
            pendingEnvironmentStates.Clear();
            ClearTrapLookupCaches();
            ClearExtraTrapLookupCaches();
            pendingTableFlips.Clear();
            replayingTableFlip = false;
            playerTableFlipSource = null;
            replayingEnvironment = false;
            replayingChestFuse = false;
            mineCartSwitchRequestAt.Clear();
            flamePipeRequestAt.Clear();
            alarmMushroomRequestAt.Clear();
            hostBabyDragunEatenPublished.Clear();
            invisibleBridgeGeneration.Clear();
            invisibleBridgeRequestAt.Clear();
            environmentSnapshotTimer = 0f;
            environmentMaintenanceStage = -1;
        }
    }
}
