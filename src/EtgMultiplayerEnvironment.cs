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

        // Drains queued host-side request applications, up to two per frame,
        // rotating between connections (least-recently-served first) so one
        // flooding client cannot monopolise the queue.  Two per frame is the
        // same budget the blank queue uses: a legitimate burst (an explosive
        // barrel's chain breaking several props at once) must not leave its
        // last request older than the plan's queue bound (7.1: a message may
        // not sit 200ms just because the queue is not full), and a request
        // whose object is already terminal never reaches this queue at all.
        private void TickHostEnvironmentRequests(bool crestOnly = false)
        {
            int attempts = Math.Min(HostEnvironmentRequestsPerFrame, pendingHostEnvironmentCount);
            for (int budget = 0; budget < attempts; budget++)
            {
                if (pendingHostEnvironmentCount == 0) return;
                HostEnvironmentQueue queue = null;
                PendingEnvironmentRequest crestRequest = null;
                int scanned = 0;
                int total = pendingHostEnvironmentRequests.Count;
                while (scanned <= total && queue == null)
                {
                    if (pendingHostEnvironmentCursor >= pendingHostEnvironmentRequests.Count)
                        pendingHostEnvironmentCursor = 0;
                    if (pendingHostEnvironmentRequests.Count == 0) break;
                    HostEnvironmentQueue candidate = pendingHostEnvironmentRequests[pendingHostEnvironmentCursor];
                    if (candidate.requests.Count > 0)
                    {
                        if (!crestOnly) { queue = candidate; break; }
                        int queued = candidate.requests.Count;
                        for (int index = 0; index < queued; index++)
                        {
                            PendingEnvironmentRequest candidateRequest = candidate.requests.Dequeue();
                            if (crestRequest == null && candidateRequest.crestOffering != null) crestRequest = candidateRequest;
                            else candidate.requests.Enqueue(candidateRequest);
                        }
                        if (crestRequest != null) { queue = candidate; break; }
                        pendingHostEnvironmentCursor++;
                        scanned++;
                        continue;
                    }
                    pendingHostEnvironmentRequests.RemoveAt(pendingHostEnvironmentCursor);
                    if (pendingHostEnvironmentCursor >= pendingHostEnvironmentRequests.Count)
                        pendingHostEnvironmentCursor = 0;
                    scanned++;
                }
                if (queue == null) return;
                PendingEnvironmentRequest request = crestRequest ?? queue.requests.Dequeue();
                pendingHostEnvironmentCount--;
                pendingHostEnvironmentCursor++;
                if (pendingHostEnvironmentCursor >= pendingHostEnvironmentRequests.Count)
                    pendingHostEnvironmentCursor = 0;
                // The retained Peer can be rebound in place. Do not settle an old
                // request (even as Unknown) against the new ledger or its in-flight count.
                if (request.bigShotgunBinding != 0u && !CurrentBigShotgunOwner(request, queue.connection))
                {
                    environmentRequestsStale++;
                    continue;
                }
                // Isolation re-check at apply time: a request admitted before a floor
                // change, a reconnect or a new session must not run against the new
                // world.
                if (request.epoch != sessionEpoch || request.floor != hostFloorCounter
                    || (request.connectionGeneration != 0
                        && (queue.connection == null
                            || queue.connection.connectionGeneration != request.connectionGeneration)))
                {
                    environmentRequestsStale++;
                    if (queue.connection != null && queue.connection.environmentInFlight > 0)
                        queue.connection.environmentInFlight--;
                    if (request.crestOffering != null)
                    {
                        CrestOfferingTransaction transaction;
                        if (crestOfferings.TryGetValue(request.crestOffering.operation, out transaction))
                            RejectCrestOffering(transaction);
                        continue;
                    }
                    if (queue.connection != null)
                        queue.connection.environmentLedger.Update(request.txn, EnvironmentAckUnknown);
                    SendEnvironmentAck(request.source, EnvironmentAckUnknown, request.txn,
                        BitConverter.ToInt32(request.packet, 8), 0f);
                    continue;
                }
                if (queue.connection != null && queue.connection.environmentInFlight > 0)
                    queue.connection.environmentInFlight--;
                long deferredStart = profileClock.ElapsedTicks;
                if (request.crestOffering != null)
                {
                    CrestOfferingTransaction transaction;
                    if (crestOfferings.TryGetValue(request.crestOffering.operation, out transaction))
                        BeginCrestOffering(transaction, request.slot);
                }
                else if (request.packet[25] == EnvironmentChest && request.packet[24] == EnvironmentTruthChestUnsealed)
                {
                    int id = BitConverter.ToInt32(request.packet, 8);
                    byte answer = ApplyTruthChestRequest(id);
                    if (answer == EnvironmentAckBusy && Time.unscaledTime - request.receivedAt < EnvironmentRequestTotalTimeout)
                    {
                        queue.requests.Enqueue(request);
                        pendingHostEnvironmentCount++;
                        queue.connection.environmentInFlight++;
                        continue;
                    }
                    if (answer == EnvironmentAckBusy) answer = EnvironmentAckUnknown;
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn, id, 0f);
                }
                else if (request.packet[25] == BigShotgunEnvironmentKind)
                {
                    byte answer = ApplyBigShotgunRequest(request.packet, request.slot);
                    if (!CurrentBigShotgunOwner(request, queue.connection)) continue; // Native callbacks can retire the owner.
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn, BitConverter.ToInt32(request.packet, 8), 0f);
                }
                else if (request.packet[25] == RatTrapdoorWire.EnvironmentKind)
                {
                    byte answer = ApplyRatTrapdoorRequest(RatTrapdoorWire.Read(request.packet));
                    if (answer == EnvironmentAckBusy && Time.unscaledTime - request.receivedAt < EnvironmentRequestTotalTimeout)
                    {
                        queue.requests.Enqueue(request);
                        pendingHostEnvironmentCount++;
                        queue.connection.environmentInFlight++;
                        continue;
                    }
                    if (answer == EnvironmentAckBusy) answer = EnvironmentAckUnknown;
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn, BitConverter.ToInt32(request.packet, 8), 0f);
                }
                else if (request.packet[25] == NpcBlocknerWire.EnvironmentKind)
                {
                    byte answer = ApplyNpcBlocknerRequest(request.packet, request.slot);
                    if (answer == EnvironmentAckBusy && Time.unscaledTime - request.receivedAt < EnvironmentRequestTotalTimeout)
                    {
                        queue.requests.Enqueue(request);
                        pendingHostEnvironmentCount++;
                        queue.connection.environmentInFlight++;
                        continue;
                    }
                    if (answer == EnvironmentAckBusy) answer = EnvironmentAckUnknown;
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn, BitConverter.ToInt32(request.packet, 8), 0f);
                }
                else if (request.packet[25] == FireplaceWire.EnvironmentKind)
                {
                    byte answer = ApplyFireplaceRequest(request.packet, request.slot,
                        Time.unscaledTime - request.receivedAt < FireplacePositionWaitSeconds);
                    if (answer == EnvironmentAckBusy)
                    {
                        queue.requests.Enqueue(request);
                        pendingHostEnvironmentCount++;
                        queue.connection.environmentInFlight++;
                        continue;
                    }
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn,
                        BitConverter.ToInt32(request.packet, 8), 0f);
                }
                else if (request.packet[25] == KickableWire.EnvironmentKind)
                {
                    byte answer = ApplyKickableRequest(request.packet, request.slot);
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn,
                        BitConverter.ToInt32(request.packet, 8), 0f);
                }
                else if (request.packet[25] == TorchWire.EnvironmentKind)
                {
                    byte answer = ApplyTorchRequest(request.torch);
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn, request.torch.Id, 0f);
                }
                else if (request.packet[25] == DemonFaceWaterWire.EnvironmentKind)
                {
                    byte answer = ApplyDemonFaceWaterRequest(request.demonFaceWater);
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn, request.demonFaceWater.Id, 0f);
                }
                else if (request.packet[25] == CrestDoorWire.EnvironmentKind)
                {
                    queue.connection.environmentLedger.Update(request.txn, EnvironmentAckUnknown);
                    SendEnvironmentAck(request.source, EnvironmentAckUnknown, request.txn,
                        BitConverter.ToInt32(request.packet, 8), 0f);
                }
                else if (request.packet[24] == EnvironmentHangingRequest)
                {
                    byte answer = ApplyHangingInteractionRequest(request.packet, request.slot);
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn,
                        BitConverter.ToInt32(request.packet, 8), 0f);
                }
                else if (request.personalVariant != null)
                {
                    byte answer = ApplyNpcPersonalVariant(request.personalVariant, queue.connection.participantId);
                    queue.connection.environmentLedger.Update(request.txn, answer);
                    SendEnvironmentAck(request.source, answer, request.txn, request.personalVariant.source, 0f);
                }
                else if (request.packet[24] == EnvironmentTrapRequest)
                {
                    if (!TryApplyQueuedEnvironmentTrapRequest(request, queue.connection.environmentLedger))
                    {
                        queue.requests.Enqueue(request);
                        pendingHostEnvironmentCount++;
                        queue.connection.environmentInFlight++;
                        continue;
                    }
                }
                else
                {
                    byte answer = ApplyEnvironmentRequest(request.packet, request.slot, request.txn, request.source);
                    queue.connection.environmentLedger.Update(request.txn,
                        answer == EnvironmentAckBusy ? EnvironmentLedgerRetryable : answer);
                }
                // The native Break()/damage is 5-8ms and runs here, not in the pump:
                // it belongs to the receive-path budget the gate reads.
                PerfDeferredWork(ProfileSeconds(profileClock.ElapsedTicks - deferredStart) * 1000.0,
                    "env-request");
                PerfBusinessApplied(request.receivedAt, "env-request");
            }
        }

        private void ResetEnvironmentScanBudget()
        {
            environmentScansThisFrame = 0;
            environmentReplaysThisFrame = EnvironmentReplaysPerFrame;
        }

        // Remaining allowance for the dedicated replay paths; the general queue has its own drain budget.
        private bool EnvironmentReplayAllowed()
        {
            if (environmentReplaysThisFrame <= 0 || !EnvironmentSceneReady() || ClientRecoveryEnvironmentHeld()) return false;
            environmentReplaysThisFrame--;
            return true;
        }

        private bool ClientRecoveryEnvironmentHeld()
        {
            return IsClient && (clientRecoveryRequired || clientHostResumeRequired
                || gunSoulWorldRecovering) && !gunSoulWorldRecoveryReady;
        }

        private void DeferEnvironmentReplay(int id, byte[] packet, bool readyForUpdate = false)
        {
            if (!pendingEnvironmentReplays.ContainsKey(id) && pendingEnvironmentReplays.Count >= EnvironmentIndexCapacity) return;
            if (!pendingEnvironmentReplays.ContainsKey(id)) environmentReplaysDeferred++;
            pendingEnvironmentReplays[id] = (byte[])packet.Clone();
            pendingEnvironmentReplayDeferredAt[id] = Time.unscaledTime;
            // R3：记这一次尝试。首次排队开始一个"重放 episode"，随后的重排继续累加。
            int replayAttempts;
            if (!pendingEnvironmentReplayAttempts.TryGetValue(id, out replayAttempts))
            {
                replayAttempts = 0;
                pendingEnvironmentReplayFirstAt[id] = Time.unscaledTime;
            }
            pendingEnvironmentReplayAttempts[id] = replayAttempts + 1;
            pendingEnvironmentReplayAt[id] = Time.unscaledTime + (readyForUpdate ? 0f : EnvironmentReplayRetrySeconds);
            if (pendingEnvironmentReplayAttempts[id] >= EnvironmentReplayMaxAttempts)
                pendingEnvironmentReplayAt[id] = Time.unscaledTime + EnvironmentTerminalReplayRetrySeconds;
            // Isolation identity at admission: the drain re-checks it before
            // replaying, so a packet parked before a floor change or a new
            // session can never be applied to the next world (review P1-02).
            pendingEnvironmentReplayEpoch[id] = sessionEpoch;
            pendingEnvironmentReplayFloor[id] = myFloor;
            if (pendingEnvironmentReplays.Count > environmentReplaysPendingMax)
                environmentReplaysPendingMax = pendingEnvironmentReplays.Count;
        }

        // 终态另走低频重放。普通状态至少给满时间和次数，再结束这一轮。
        private bool EnvironmentReplayEpisodeExhausted(int id)
        {
            int attempts;
            float first;
            if (!pendingEnvironmentReplayAttempts.TryGetValue(id, out attempts)) return false;
            if (!pendingEnvironmentReplayFirstAt.TryGetValue(id, out first)) return false;
            if (attempts < EnvironmentReplayMaxAttempts) return false;
            return Time.unscaledTime - first >= EnvironmentReplayAttemptWindowSeconds;
        }

        private void EnvironmentReplayEpisodeClear(int id)
        {
            pendingEnvironmentReplayAttempts.Remove(id);
            pendingEnvironmentReplayFirstAt.Remove(id);
        }

        private void ClearPendingEnvironmentReplay(int id)
        {
            pendingEnvironmentReplays.Remove(id);
            pendingEnvironmentReplayAt.Remove(id);
            pendingEnvironmentReplayDeferredAt.Remove(id);
            pendingEnvironmentReplayEpoch.Remove(id);
            pendingEnvironmentReplayFloor.Remove(id);
            EnvironmentReplayEpisodeClear(id);
        }

        // Drains parked replays a couple per frame, ahead of the slow 0.75s
        // environment tick, so a room-entry burst is spread over frames instead
        // of landing in one.
        private void DrainEnvironmentReplays(int budget)
        {
            if (ClientRecoveryEnvironmentHeld() || pendingEnvironmentReplays.Count == 0) return;
            while (budget > 0 && pendingEnvironmentReplays.Count > 0)
            {
                int id = 0;
                bool ready = false;
                foreach (int key in pendingEnvironmentReplays.Keys)
                {
                    float due;
                    if (pendingEnvironmentReplayAt.TryGetValue(key, out due) && Time.unscaledTime < due) continue;
                    id = key;
                    ready = true;
                    break;
                }
                if (!ready) return;
                byte[] packet = pendingEnvironmentReplays[id];
                pendingEnvironmentReplays.Remove(id);
                pendingEnvironmentReplayAt.Remove(id);
                pendingEnvironmentReplayDeferredAt.Remove(id);
                uint pendingEpoch;
                int pendingFloor;
                pendingEnvironmentReplayEpoch.TryGetValue(id, out pendingEpoch);
                pendingEnvironmentReplayFloor.TryGetValue(id, out pendingFloor);
                pendingEnvironmentReplayEpoch.Remove(id);
                pendingEnvironmentReplayFloor.Remove(id);
                budget--;
                // Isolation re-check: a replay parked before the floor changed
                // must be dropped, not applied to the new floor's objects.
                if (pendingEpoch != sessionEpoch || pendingFloor != myFloor)
                {
                    environmentReplaysStale++;
                    EnvironmentReplayEpisodeClear(id);
                    continue;
                }
                long replayStart = profileClock.ElapsedTicks;
                byte status = packet[24], kind = packet[25];
                bool done;
                if (kind == EnvironmentChest && !TryReplayBossRewardChestBirth(id)) done = false;
                else if (status == EnvironmentSpawned && kind == EnvironmentChest) done = true;
                else if (status == EnvironmentSpawned && kind == EnvironmentTableSpawn)
                    done = TrySpawnFoldingTable(environmentStates[id]);
                else if (status == EnvironmentOpened && kind == EnvironmentChest)
                    done = TryReplayChestOpen(id, new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20)));
                else if (status == EnvironmentAlive && kind == EnvironmentMajor)
                    done = TryReplayMajorHitPoints(id, new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20)),
                        BitConverter.ToSingle(packet, 28));
                else if (status == EnvironmentAlive) done = true;
                else done = TryReplayEnvironmentState(packet);
                if (done) ConfirmEnvironmentApplied(packet);
                // Still not resolvable: park it again unless it is a plain
                // "alive" state, which needs no replay at all.
                if (!done)
                {
                    int attempts;
                    if ((IsColumnTerminalStatus(kind, status)
                            || (status == EnvironmentBroken && kind == EnvironmentChest)
                            || (kind == EnvironmentChest && (status == EnvironmentChestCarried
                                || status == EnvironmentChestMimicTransformed || (packet[27] & 12) != 0))
                            || (kind == EnvironmentPedestal && status == EnvironmentBroken))
                        && pendingEnvironmentReplayAttempts.TryGetValue(id, out attempts)
                        && attempts >= EnvironmentReplayMaxAttempts)
                    {
                        // Host snapshots repeat the same revision, so dropping an unresolved
                        // break here would make it permanently invisible to the deduplicator.
                        DeferEnvironmentReplay(id, packet);
                        pendingEnvironmentReplayAt[id] = Time.unscaledTime + EnvironmentTerminalReplayRetrySeconds;
                    }
                    else if (EnvironmentReplayEpisodeExhausted(id))
                    {
                        // R3：掐掉热循环（计数 + 首批 8 条一行日志，之后只计数）。
                        EnvironmentReplayEpisodeClear(id);
                        EnvironmentState unresolved;
                        if (environmentStates.TryGetValue(id, out unresolved))
                        {
                            int shift = unresolved.snapshotReplayCycles < 4 ? unresolved.snapshotReplayCycles : 4;
                            float backoff = EnvironmentTerminalReplayRetrySeconds * (1 << shift);
                            if (backoff > EnvironmentSnapshotReplayMaxBackoffSeconds)
                                backoff = EnvironmentSnapshotReplayMaxBackoffSeconds;
                            unresolved.snapshotReplayCycles++;
                            unresolved.replayOnSnapshotAt = Time.unscaledTime + backoff;
                        }
                        environmentReplaysGaveUp++;
                        if (environmentReplaysGiveUpLogged < EnvironmentReplayGiveUpLogCap)
                        {
                            environmentReplaysGiveUpLogged++;
                            LogBoth("ENV-REPLAY-GIVEUP id=" + id + " kind=" + kind + " status=" + status
                                + " attempts=" + EnvironmentReplayMaxAttempts);
                        }
                    }
                    else DeferEnvironmentReplay(id, packet);
                }
                else EnvironmentReplayEpisodeClear(id);
                PerfDeferredWork(ProfileSeconds(profileClock.ElapsedTicks - replayStart) * 1000.0,
                    "env-replay");
            }
        }

        private bool EnvironmentScanAllowed()
        {
            if (environmentScansThisFrame >= EnvironmentScansPerFrame)
            {
                environmentScanBudgetHits++;
                return false;
            }
            environmentScansThisFrame++;
            return true;
        }

        private void EnvironmentLogThrottled(string channel, string message)
        {
            float last;
            if (environmentLogLast.TryGetValue(channel, out last) && Time.unscaledTime - last < 1f)
            {
                environmentLogSuppressed++;
                return;
            }
            environmentLogLast[channel] = Time.unscaledTime;
            LogBoth(message + (environmentLogSuppressed > 0 ? " (+" + environmentLogSuppressed + " suppressed)" : ""));
            environmentLogSuppressed = 0;
        }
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

        // B-1（第 22 轮裁定）：`PathingTrapController` 读数 —— 本端每 2s 一行（口径同 `[env-vis trap]`，
        // 有界）。判据面：四端 `param`/`index`/`pos` 是否一致；若一致就不必做 B-2 的相位复述。
        // `decompiled/PathingTrapController.cs:78,87,212-260`：它自己由 `PathMover` 沿路径推进，
        // 朝向/动画由 `specRigidbody.Velocity` 决定；`PathMover` 的公开面见 `decompiled/PathMover.cs:8,46,69,137,209,217`。
        private void LogPathingTrapVis()
        {
            if (!verboseLogs || !sessionStarted) return;
            if (Time.unscaledTime - pathingTrapVisAt < 2f) return;
            pathingTrapVisAt = Time.unscaledTime;
            Dungeon dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
            if (dungeon == null || Dungeon.IsGenerating) return;
            if (!ReferenceEquals(pathingTrapVisDungeon, dungeon) || pathingTrapVisCache == null)
            {
                pathingTrapVisDungeon = dungeon;
                pathingTrapVisCache = UnityEngine.Object.FindObjectsOfType<PathingTrapController>();
            }
            for (int i = 0; i < pathingTrapVisCache.Length; i++)
            {
                PathingTrapController trap = pathingTrapVisCache[i];
                if (trap == null) continue;
                PathMover mover = trap.GetComponent<PathMover>();
                if (mover == null) continue;
                Vector2 position = trap.transform.position;
                Vector2 velocity = trap.specRigidbody != null ? trap.specRigidbody.Velocity : Vector2.zero;
                LogBoth("[env-vis pathing] tag=" + EnvVisTag() + " id=" + EnvironmentId(EnvironmentTrap, trap)
                    + " param=" + mover.GetParametrizedPathPosition().ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                    + " index=" + mover.CurrentIndex
                    + " pos=" + position.x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                    + "," + position.y.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                    + " paused=" + (mover.Paused ? 1 : 0)
                    + " vel=" + velocity.magnitude.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                    + " nodes=" + (mover.Path != null && mover.Path.nodes != null ? mover.Path.nodes.Count : 0));
            }
        }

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

        public static void TablePlayerFlipPrefix(FlippableCover __instance, SpeculativeRigidbody flipperRigidbody, out FlippableCover __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            __state = plugin != null ? plugin.playerTableFlipSource : null;
            if (plugin == null || !plugin.sessionStarted) return;
            plugin.playerTableFlipSource = flipperRigidbody.gameActor is PlayerController ? __instance : null;
        }

        public static void TablePlayerFlipFinalizer(FlippableCover __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.playerTableFlipSource = __state;
        }

        // R9.9b: a client still never decides the table's state in its own world, but the flip its own
        // trigger resolved is submitted as a transaction instead of being dropped.  Silently returning
        // false (the old behaviour) meant a client's roll, Table Tech chain or native call left the
        // table upright in *every* world - measured on the previous candidates as the dedicated
        // room-object case reporting `flipped=False potBroken=True` on all four ends, i.e. the break
        // half of the same contract worked and the flip half never happened at all.
        public static bool TableFlipPrefix(FlippableCover __instance, DungeonData.Direction flipDirection)
        {
            // Freeze the network identity before native flip/push changes the pose.
            TableId(__instance);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.replayingTableFlip) return true;
            if (!plugin.IsClient)
            {
                plugin.CaptureTableFlipOrigin(__instance);
                return true;
            }
            if (__instance == null || __instance.IsFlipped) return true;
            plugin.SendEnvironmentFlipRequest(__instance, (byte)flipDirection, plugin.playerTableFlipSource == __instance);
            return false;
        }

        // P5-23：陷阱触发的**铰链**。设计取舍与桌子翻转不同，必须写清原因：
        //  * 本端**保留**原生触发（返回 true）—— 陷阱对本端玩家的伤害是**本地结算**的
        //    （玩家受伤走 `MsgVitalsReport` 那条链），若像翻桌那样 `return false`，
        //    踩到尖刺的玩家将**永远不会受伤**；
        //  * 客户端**同时**发一条上行，让主机把"这台陷阱已触发"广播出去，其它端据此回放；
        //  * 回放侧自带幂等：原生 `Trigger()` 只在 `m_state == State.Ready` 时生效
        //    （`decompiled/BasicTrapController.cs:243`），所以"本端已触发 + 收到广播"不会二次触发。
        private bool IsRegularBasicTrap(BasicTrapController trap)
        {
            return trap != null && !(trap is ProjectileTrapController) && !challengeFlameTraps.ContainsKey(trap);
        }

        private bool IsPointNearDownedTeammate(Vector2 pos)
        {
            if (!sessionStarted) return false;
            const float SuppressRadiusSq = 2.6f * 2.6f;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (!IsCoopDown(slot)) continue;
                Vector2 downPos;
                if (TryCoopPosition(slot, out downPos) && (downPos - pos).sqrMagnitude <= SuppressRadiusSq)
                    return true;
            }
            return false;
        }

        private bool IsTrapNearDownedTeammate(Vector2 trapPos)
        {
            return IsPointNearDownedTeammate(trapPos);
        }

        private bool IsSegmentNearDownedTeammate(Vector2 start, Vector2 end)
        {
            if (!sessionStarted) return false;
            const float SuppressRadiusSq = 2.6f * 2.6f;
            Vector2 seg = end - start;
            float segLenSq = seg.sqrMagnitude;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (!IsCoopDown(slot)) continue;
                Vector2 downPos;
                if (!TryCoopPosition(slot, out downPos)) continue;
                float t = segLenSq > 0.0001f ? Mathf.Clamp01(Vector2.Dot(downPos - start, seg) / segLenSq) : 0f;
                Vector2 closest = start + seg * t;
                if ((downPos - closest).sqrMagnitude <= SuppressRadiusSq)
                    return true;
            }
            return false;
        }

        private bool ShouldSuppressTrapDamageForRescue(HealthHaver health, string sourceName, DamageCategory category)
        {
            if (!sessionStarted || health == null) return false;
            PlayerController player = health.GetComponent<PlayerController>();
            if (player == null) return false;
            if (!string.IsNullOrEmpty(sourceName) && (
                string.Equals(sourceName, StringTableManager.GetEnemiesString("#SHRINE"), StringComparison.Ordinal)
                || string.Equals(sourceName, StringTableManager.GetEnemiesString("#DEMONFACE"), StringComparison.Ordinal)))
                return false;
            bool isTrapDamage = category == DamageCategory.Environment
                || (!string.IsNullOrEmpty(sourceName) && string.Equals(sourceName, StringTableManager.GetEnemiesString("#TRAP"), StringComparison.Ordinal));
            return isTrapDamage && IsPointNearDownedTeammate(player.CenterPosition);
        }

        public static bool BasicTrapDamageRescueGuardPrefix(BasicTrapController __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __0 == null) return true;
            if (__0.GetComponent<PlayerController>() != null
                && (plugin.IsPointNearDownedTeammate(__0.UnitCenter)
                    || plugin.IsTrapNearDownedTeammate((Vector2)__instance.transform.position)))
                return false;
            return true;
        }

        public static bool ProjectileTrapRescueGuardPrefix(ProjectileTrapController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            if (plugin.IsTrapNearDownedTeammate((Vector2)__instance.transform.position))
                return false;
            Vector2 origin = __instance.shootPoint != null
                ? (Vector2)__instance.shootPoint.position
                : (Vector2)__instance.transform.position;
            Vector2 dir = DungeonData.GetIntVector2FromDirection(__instance.shootDirection).ToVector2();
            if (plugin.IsSegmentNearDownedTeammate(origin, origin + dir * 24f))
                return false;
            return true;
        }

        public static bool PitTrapBeginStateRescuePrefix(PitTrapController __instance, object __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __0 == null) return true;
            Vector2 center = __instance.specRigidbody != null
                ? __instance.specRigidbody.UnitCenter
                : (Vector2)__instance.transform.position + new Vector2(__instance.placeableWidth * 0.5f, __instance.placeableHeight * 0.5f);
            if (Convert.ToInt32(__0) == 2 && plugin.IsTrapNearDownedTeammate(center))
                return false;
            return true;
        }

        public static bool PathingTrapDamageRescueGuardPrefix(PathingTrapController __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __0 == null) return true;
            if (__0.gameActor is PlayerController
                && (plugin.IsPointNearDownedTeammate(__0.UnitCenter)
                    || plugin.IsTrapNearDownedTeammate((Vector2)__instance.transform.position)))
                return false;
            return true;
        }

        public static bool SimpleTurretUpdatePrefix(SimpleTurretController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            // Sibling of #16: SimpleTurretController is host-authoritative; never run local
            // unsynced firing on clients, and gate host firing on a living player in m_parentRoom.
            if (plugin.IsClient) return false;
            RoomHandler parentRoom = __instance.m_parentRoom;
            if (parentRoom == null) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController host = gm != null ? gm.PrimaryPlayer : null;
            if (host != null && !host.healthHaver.IsDead && !host.IsGhost && host.CurrentRoom == parentRoom)
                return true;
            bool anyRemoteInRoom = false;
            if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
            {
                foreach (KeyValuePair<int, Peer> kv in plugin.remotePlayers)
                {
                    Peer peer = kv.Value;
                    if (peer == null || !peer.hasPos || peer.floor != plugin.hostFloorCounter
                        || plugin.IsCoopDown(kv.Key)) continue;
                    RoomHandler peerRoom = gm.Dungeon.data.GetAbsoluteRoomFromPosition(
                        ((Vector2)peer.netPos).ToIntVector2(VectorConversions.Floor));
                    if (peerRoom == parentRoom) { anyRemoteInRoom = true; break; }
                }
            }
            if (!anyRemoteInRoom) return false;
            if (!__instance.m_active) return false;
            float awake = __instance.m_awakeTimer - BraveTime.DeltaTime;
            __instance.m_awakeTimer = awake;
            if (awake > 0f) return false;
            float fireTimer = __instance.m_fireTimer - BraveTime.DeltaTime;
            if (fireTimer <= 0f && __instance.BarrelTransform != null)
            {
                __instance.FireBullet(__instance.BarrelTransform, __instance.ShootDirection, "default");
                fireTimer = __instance.TimeBetweenShots;
            }
            __instance.m_fireTimer = fireTimer;
            return false;
        }

        public static bool CartTurretUpdatePrefix(CartTurretController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            // Cart turrets are host-authoritative; never run local turret AI / unsynced firing on clients.
            if (plugin.IsClient) return false;
            RoomHandler parentRoom = __instance.m_parentRoom;
            if (parentRoom == null) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            PlayerController host = gm.PrimaryPlayer;
            if (host != null && !host.healthHaver.IsDead && !host.IsGhost && host.CurrentRoom == parentRoom)
                return true;

            Vector2 turretPos = __instance.transform.position;
            bool hasRemoteTarget = false;
            Vector2 bestTargetPos = Vector2.zero;
            float bestDistSq = float.MaxValue;
            foreach (KeyValuePair<int, Peer> kv in plugin.remotePlayers)
            {
                Peer peer = kv.Value;
                if (peer == null || !peer.hasPos || peer.floor != plugin.hostFloorCounter
                    || plugin.IsCoopDown(kv.Key)) continue;
                RoomHandler peerRoom = gm.Dungeon.data.GetAbsoluteRoomFromPosition(
                    ((Vector2)peer.netPos).ToIntVector2(VectorConversions.Floor));
                if (peerRoom != parentRoom) continue;
                Vector2 aimPos = peer.netPos;
                PlayerVitals vitals;
                if (plugin.playerVitals.TryGetValue(kv.Key, out vitals)) aimPos += vitals.hitboxOffset;
                float distSq = (aimPos - turretPos).sqrMagnitude;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestTargetPos = aimPos;
                    hasRemoteTarget = true;
                }
            }

            if (!hasRemoteTarget)
            {
                __instance.m_targetPlayer = null;
                return false;
            }

            if (!__instance.m_active)
                return false;

            float awake = __instance.m_awakeTimer - BraveTime.DeltaTime;
            __instance.m_awakeTimer = awake;
            if (awake > 0f) return false;

            float angle = BraveMathCollege.Atan2Degrees(bestTargetPos - turretPos);
            if (!float.IsNaN(angle) && !float.IsInfinity(angle))
            {
                __instance.transform.rotation = Quaternion.Euler(0f, 0f, angle);
                float fireTimer = __instance.m_fireTimer - BraveTime.DeltaTime;
                if (fireTimer <= 0f && __instance.BarrelTransform != null)
                {
                    __instance.FireBullet(__instance.BarrelTransform, angle, "default");
                    fireTimer = __instance.TimeBetweenShots;
                }
                __instance.m_fireTimer = fireTimer;
            }
            return false;
        }

        public static bool BasicTrapTriggerTrapPrefix(BasicTrapController __instance, SpeculativeRigidbody __0, out bool __state)
        {
            int state = (__instance != null && ChallengeTrapPhase != null)
                ? Convert.ToInt32(ChallengeTrapPhase.GetValue(__instance)) : -1;
            float disabled = (__instance != null && ChallengeTrapDisabledTimer != null)
                ? (float)ChallengeTrapDisabledTimer.GetValue(__instance) : 0f;
            __state = state == 0 && disabled <= 0f;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (__instance != null && (plugin.IsTrapNearDownedTeammate((Vector2)__instance.transform.position)
                || (__0 != null && __0.gameActor is PlayerController && plugin.IsPointNearDownedTeammate(__0.UnitCenter))))
            {
                if (__instance.triggerMethod == BasicTrapController.TriggerMethod.Timer && ChallengeTrapTriggerTimer != null)
                {
                    object curObj = ChallengeTrapTriggerTimer.GetValue(__instance);
                    float cur = curObj is float ? (float)curObj : 0f;
                    ChallengeTrapTriggerTimer.SetValue(__instance, Mathf.Max(cur, 1.5f));
                }
                __state = false;
                return false;
            }
            if (!plugin.IsRegularBasicTrap(__instance)) return true;
            if (plugin.replayingTrap) return true;
            if (__0 != null)
            {
                PlayerController actor = __0.gameActor as PlayerController;
                if (actor != null && IsNetworkGhost(actor)) return false;
            }
            if (plugin.IsClient)
            {
                if (__instance.triggerMethod == BasicTrapController.TriggerMethod.Timer) return false;
                if (__state) plugin.SendEnvironmentTrapRequest(__instance);
                return true;
            }
            return true;
        }

        public static void BasicTrapTriggerTrapPostfix(BasicTrapController __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.replayingTrap
                || !__state || !plugin.IsRegularBasicTrap(__instance)) return;
            if (ChallengeTrapPhase != null && Convert.ToInt32(ChallengeTrapPhase.GetValue(__instance)) != 0)
            {
                if (__instance.triggerMethod == BasicTrapController.TriggerMethod.Timer)
                {
                    Dungeonator.RoomHandler trapRoom = __instance.transform != null
                        ? __instance.transform.position.GetAbsoluteRoom() : null;
                    if (trapRoom != null && !plugin.IsAnyPlayerInRoomOrAdjacent(trapRoom)) return;
                }
                plugin.PublishTrapTriggered(__instance);
            }
        }

        private static bool IsRoomOrAdjacent(Dungeonator.RoomHandler playerRoom, Dungeonator.RoomHandler targetRoom)
        {
            if (playerRoom == null || targetRoom == null) return false;
            if (playerRoom == targetRoom) return true;
            if (playerRoom.connectedRooms != null)
            {
                for (int i = 0; i < playerRoom.connectedRooms.Count; i++)
                    if (playerRoom.connectedRooms[i] == targetRoom) return true;
            }
            if (targetRoom.connectedRooms != null)
            {
                for (int i = 0; i < targetRoom.connectedRooms.Count; i++)
                    if (targetRoom.connectedRooms[i] == playerRoom) return true;
            }
            return false;
        }

        private bool IsAnyPlayerInRoomOrAdjacent(Dungeonator.RoomHandler room)
        {
            if (room == null) return true;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm != null && gm.PrimaryPlayer != null && IsRoomOrAdjacent(gm.PrimaryPlayer.CurrentRoom, room))
                return true;
            if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
            {
                foreach (Peer peer in remotePlayers.Values)
                {
                    if (peer == null || !peer.hasPos) continue;
                    Dungeonator.RoomHandler pr = gm.Dungeon.data.GetAbsoluteRoomFromPosition(
                        new IntVector2(Mathf.FloorToInt(peer.netPos.x), Mathf.FloorToInt(peer.netPos.y)));
                    if (IsRoomOrAdjacent(pr, room)) return true;
                }
            }
            return false;
        }

        public static bool MineCartSwitchCollisionPrefix(MineCartSwitch __instance, CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __0 == null
                || __0.OtherRigidbody == null || __0.OtherRigidbody.projectile == null) return true;
            Projectile proj = __0.OtherRigidbody.projectile;
            if (plugin.remoteProjectileIds.ContainsKey(proj)) return false;
            if (plugin.IsClient)
            {
                PlayerController owner = proj.Owner as PlayerController;
                if (owner != null && !IsNetworkGhost(owner))
                {
                    int key = __instance.GetInstanceID();
                    float lastAt;
                    float now = Time.unscaledTime;
                    if (!plugin.mineCartSwitchRequestAt.TryGetValue(key, out lastAt) || now - lastAt >= 0.15f)
                    {
                        plugin.mineCartSwitchRequestAt[key] = now;
                        plugin.SendEnvironmentTrapRequest(__instance);
                    }
                }
                return false;
            }
            return true;
        }

        public static void MineCartSwitchCollisionPostfix(MineCartSwitch __instance, CollisionData __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null || __0 == null
                || __0.OtherRigidbody == null || __0.OtherRigidbody.projectile == null) return;
            if (plugin.remoteProjectileIds.ContainsKey(__0.OtherRigidbody.projectile)) return;
            RoomHandler room = __instance.GetAbsoluteParentRoom();
            if (room == null) return;
            List<PathMover> movers = room.GetComponentsInRoom<PathMover>();
            if (movers == null || movers.Count == 0 || movers[0] == null) return;
            plugin.PublishMineCartSwitchState(__instance, movers[0].IsUsingAlternateTargets);
        }

        public static void ChestRoomEnteredPrefix(Chest __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || __instance == null
                || IsNpcPersonalReward(__instance)) return;
            __instance.m_hasBeenCheckedForFuses = true;
        }

        public static void ChestTriggerCountdownPostfix(Chest __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null
                || IsNpcPersonalReward(__instance)) return;
            if (__instance.extantFuse != null)
                plugin.PublishChestFuseState(__instance, EnvironmentChestFuseLit);
        }

        public static void ChestFuseCountdownPostfix(Chest __instance, ref System.Collections.IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __result == null) return;
            if (plugin.IsClient)
            {
                // Keep the native prefab, but never advance its gameplay countdown on a network replay.
                EnvironmentState state = plugin.lightingClientChest;
                if (state != null && state.fuseChest == __instance)
                    __result = PlayClientChestFuse(state, __instance.extantFuse);
            }
            else if (!IsNpcPersonalReward(__instance))
                __result = plugin.ObserveHostChestFuse(__instance, __result);
        }

        private static System.Collections.IEnumerator PlayClientChestFuse(EnvironmentState state, ChestFuseController fuse)
        {
            Chest chest = state.fuseChest;
            float length = 0f;
            foreach (tk2dTiledSprite segment in fuse.fuseSegmentsInOrderOfAppearance)
                length += segment.dimensions.x;
            float previousEnd = float.PositiveInfinity;
            while (state.ledger != null && chest != null && !chest.IsBroken && !chest.IsOpen
                && !chest.PreventFuse && fuse != null && chest.extantFuse == fuse)
            {
                float remaining = state.fuseEndsAt - BraveTime.ScaledTimeSinceStartup;
                float progress = Mathf.Clamp01(1f - remaining / ChestFuseDuration);
                fuse.SetFuseCompletion(progress);
                if (previousEnd != state.fuseEndsAt)
                {
                    // Native playback shortens segments gradually. A seek can skip whole trailing segments.
                    float left = (1f - progress) * length;
                    foreach (tk2dTiledSprite segment in fuse.fuseSegmentsInOrderOfAppearance)
                    {
                        if (left <= 0f) segment.dimensions = segment.dimensions.WithX(0f);
                        else left -= segment.dimensions.x;
                    }
                    previousEnd = state.fuseEndsAt;
                }
                if (remaining <= 0f) yield break;
                yield return null;
            }
        }

        private System.Collections.IEnumerator ObserveHostChestFuse(Chest chest, System.Collections.IEnumerator inner)
        {
            while (inner != null && inner.MoveNext())
                yield return inner.Current;
            if (chest == null || !sessionStarted || IsClient) yield break;
            if (!chest.IsBroken && !chest.IsOpen)
                PublishChestFuseState(chest, EnvironmentChestFuseKilled);
            else
            {
                int id = EnvironmentId(EnvironmentChest, chest);
                EnvironmentState state;
                if (id > 0 && environmentStates.TryGetValue(id, out state)
                    && state.lastStatus == EnvironmentChestFuseLit)
                {
                    if (chest.IsBroken) { state.destroyed = true; state.lastStatus = EnvironmentBroken; }
                    else state.lastStatus = EnvironmentOpened;
                }
            }
        }

        public static void ChestForceKillFusePrefix(Chest __instance, out bool __state)
        {
            __state = __instance != null && __instance.extantFuse != null;
        }

        public static void ChestForceKillFusePostfix(Chest __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!__state || plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null
                || __instance.IsBroken || __instance.IsOpen || IsNpcPersonalReward(__instance)) return;
            plugin.PublishChestFuseState(__instance, EnvironmentChestFuseKilled);
        }

        public static bool ChestExplodeInSadnessPrefix(Chest __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.replayingChestFuse
                || __instance == null || IsNpcPersonalReward(__instance)) return true;
            return false;
        }

        public static void ChestExplodeInSadnessPostfix(Chest __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null
                || !__instance.IsBroken || IsNpcPersonalReward(__instance)) return;
            plugin.PublishChestFuseState(__instance, EnvironmentChestFuseExploded);
        }

        public static bool FlamePipeCollisionPrefix(ForgeFlamePipeController __instance, CollisionData __0, out bool __state)
        {
            __state = __instance != null && __instance.m_hasBurst;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __0 == null
                || __0.OtherRigidbody == null || __0.OtherRigidbody.projectile == null) return true;
            Projectile proj = __0.OtherRigidbody.projectile;
            if (plugin.remoteProjectileIds.ContainsKey(proj)) return false;
            if (plugin.IsClient)
            {
                if (!__state)
                {
                    PlayerController owner = proj.Owner as PlayerController;
                    if (owner != null && !IsNetworkGhost(owner))
                    {
                        int key = __instance.GetInstanceID();
                        float lastAt;
                        float now = Time.unscaledTime;
                        if (!plugin.flamePipeRequestAt.TryGetValue(key, out lastAt) || now - lastAt >= 0.25f)
                        {
                            plugin.flamePipeRequestAt[key] = now;
                            plugin.SendEnvironmentTrapRequest(__instance);
                        }
                    }
                }
                return false;
            }
            return true;
        }

        public static void FlamePipeCollisionPostfix(ForgeFlamePipeController __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __state || __instance == null) return;
            if (__instance.m_hasBurst)
                plugin.PublishFlamePipeBurst(__instance);
        }

        public static bool FlamePipeBeamPrefix(ForgeFlamePipeController __instance, BeamController __0, out bool __state)
        {
            __state = __instance != null && __instance.m_hasBurst;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            PlayerController owner = __0 != null ? __0.Owner as PlayerController : null;
            if (owner != null && IsNetworkGhost(owner)) return false;
            if (plugin.IsClient)
            {
                if (!__state && owner != null)
                {
                    int key = __instance.GetInstanceID();
                    float lastAt;
                    float now = Time.unscaledTime;
                    if (!plugin.flamePipeRequestAt.TryGetValue(key, out lastAt) || now - lastAt >= 0.25f)
                    {
                        plugin.flamePipeRequestAt[key] = now;
                        plugin.SendEnvironmentTrapRequest(__instance);
                    }
                }
                return false;
            }
            return true;
        }

        public static void FlamePipeBeamPostfix(ForgeFlamePipeController __instance, bool __state)
        {
            FlamePipeCollisionPostfix(__instance, __state);
        }

        public static bool BrazierInteractPrefix(BrazierController __instance, PlayerController __0, out bool __state)
        {
            __state = __instance != null && __instance.m_flipped;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.replayingTrap || __instance == null) return true;
            if (__0 == null || IsNetworkGhost(__0)) return false;
            if (plugin.IsClient)
            {
                if (!__state && __instance.specRigidbody != null && __0.specRigidbody != null)
                {
                    Vector2 d = __instance.specRigidbody.UnitCenter - __0.specRigidbody.UnitCenter;
                    plugin.SendEnvironmentTrapRequest(__instance, EncodeBrazierFlipVector(d.x, d.y));
                }
                return false;
            }
            return true;
        }

        public static void BrazierInteractPostfix(BrazierController __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.replayingTrap
                || __state || __instance == null) return;
            if (__instance.m_flipped)
            {
                Vector2 v = __instance.m_cachedFlipVector;
                plugin.PublishBrazierState(__instance, EncodeBrazierFlipVector(v.x, v.y), false);
            }
        }

        public static bool BrazierCollisionPrefix(BrazierController __instance, PlayerController __0, out bool __state)
        {
            __state = __instance != null && __instance.specRigidbody != null && __instance.specRigidbody.enabled;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.replayingTrap || __instance == null) return true;
            if (__0 == null || IsNetworkGhost(__0)) return false;
            if (plugin.IsClient && __state)
            {
                bool flipped = __instance.m_flipped;
                float flipTime = __instance.m_flipTime;
                if ((__0.IsDodgeRolling || flipped) && (__0.IsDodgeRolling || !(Time.realtimeSinceStartup - flipTime < 0.25f)))
                    plugin.SendEnvironmentTrapRequest(__instance, BrazierActionBreak);
                return true;
            }
            return true;
        }

        public static void BrazierCollisionPostfix(BrazierController __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.replayingTrap
                || !__state || __instance == null) return;
            if (__instance.specRigidbody == null || !__instance.specRigidbody.enabled)
                plugin.PublishBrazierState(__instance, BrazierActionBreak, true);
        }

        public static bool WarpWingTriggerPrefix(SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null) return true;
            PlayerController p = __0.GetComponent<PlayerController>();
            return p == null || !IsNetworkGhost(p);
        }

        public static bool WarpWingTeleportPrefix(PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null) return true;
            return !IsNetworkGhost(__0);
        }

        public static bool MarineLavaTriggerPrefix(SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            PlayerController p = __0 != null ? __0.GetComponent<PlayerController>() : null;
            return p != null && !IsNetworkGhost(p);
        }

        public static bool AlarmMushroomCollisionPrefix(AlarmMushroom __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __0 == null) return true;
            PlayerController p = __0.GetComponent<PlayerController>();
            if (p == null || IsNetworkGhost(p)) return false;
            if (plugin.IsClient)
            {
                if (!__instance.m_triggered)
                {
                    int key = __instance.GetInstanceID();
                    float lastAt;
                    float now = Time.unscaledTime;
                    if (!plugin.alarmMushroomRequestAt.TryGetValue(key, out lastAt) || now - lastAt >= 0.5f)
                    {
                        plugin.alarmMushroomRequestAt[key] = now;
                        plugin.SendEnvironmentTrapRequest(__instance);
                    }
                }
                return false;
            }
            return true;
        }

        public static bool AlarmMushroomTriggerPrefix(AlarmMushroom __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            if (plugin.IsClient) return false;
            if (!__instance.m_triggered) plugin.PublishAlarmMushroomTriggered(__instance);
            return true;
        }

        public static bool WarpPointTriggerPrefix(SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null) return true;
            PlayerController p = __0.GetComponent<PlayerController>();
            return p == null || !IsNetworkGhost(p);
        }

        public static bool BabyDragunJailUpdatePrefix(BabyDragunJailController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            if (plugin.IsClient) return false;
            if (Dungeon.IsGenerating) return true;
            RoomHandler room = __instance.m_room;
            int eaten = __instance.m_itemsEaten;
            if (room == null || eaten >= __instance.RequiredItems) return true;
            if (GameManager.HasInstance && GameManager.Instance.AllPlayers != null)
            {
                for (int i = 0; i < GameManager.Instance.AllPlayers.Length; i++)
                {
                    PlayerController p = GameManager.Instance.AllPlayers[i];
                    if (p != null && !IsNetworkGhost(p) && p.CurrentRoom == room) return true;
                }
            }
            bool remoteInRoom = false;
            foreach (Peer peer in plugin.remotePlayers.Values)
            {
                if (plugin.ResolveRemoteRoom(peer) == room) { remoteInRoom = true; break; }
            }
            if (!remoteInRoom) return true;

            for (int j = 0; j < StaticReferenceManager.AllDebris.Count; j++)
            {
                DebrisObject debris = StaticReferenceManager.AllDebris[j];
                if ((bool)debris && debris.IsPickupObject && debris.Static)
                {
                    PickupObject pickup = debris.GetComponentInChildren<PickupObject>();
                    if ((bool)pickup && !(pickup is GungeonEggItem))
                        __instance.AttemptSellItem(pickup);
                }
            }
            if (!__instance.m_currentlySellingAnItem && __instance.CagedBabyDragun != null)
            {
                for (int k = 0; k < StaticReferenceManager.AllNpcs.Count; k++)
                {
                    TalkDoerLite npc = StaticReferenceManager.AllNpcs[k];
                    if ((bool)npc && npc.name.Contains("ResourcefulRat_Beaten") && npc.specRigidbody != null)
                    {
                        float dist = (npc.specRigidbody.UnitCenter - __instance.CagedBabyDragun.WorldCenter).magnitude;
                        if (dist < 3f)
                        {
                            RoomHandler.unassignedInteractableObjects.Remove(npc);
                            __instance.StartCoroutine(__instance.EatCorpse(npc));
                        }
                    }
                }
            }
            return false;
        }

        public static void BabyDragunJailUpdatePostfix(BabyDragunJailController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            int key = __instance.GetInstanceID();
            int eaten = __instance.m_itemsEaten;
            int prev = 0;
            plugin.hostBabyDragunEatenPublished.TryGetValue(key, out prev);
            if (eaten > prev)
            {
                plugin.hostBabyDragunEatenPublished[key] = eaten;
                plugin.PublishBabyDragunJailState(__instance, eaten, false);
            }
        }

        public static void BabyDragunJailDestroyPrefix(BabyDragunJailController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            int eaten = __instance.m_itemsEaten;
            if (eaten >= __instance.RequiredItems)
                plugin.PublishBabyDragunJailState(__instance, eaten, true);
        }

        public static bool SimpleSecretSwitchInteractPrefix(SimpleSecretRoomTrigger __instance, PlayerController __0, out bool __state)
        {
            __state = __instance != null && __instance.referencedSecretRoom != null && __instance.referencedSecretRoom.IsOpen;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.replayingTrap || __instance == null) return true;
            if (__0 == null || IsNetworkGhost(__0)) return false;
            if (plugin.IsClient)
            {
                if (!__state) plugin.SendEnvironmentTrapRequest(__instance);
                return false;
            }
            return true;
        }

        public static void SimpleSecretSwitchInteractPostfix(SimpleSecretRoomTrigger __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.replayingTrap
                || __state || __instance == null) return;
            if (__instance.referencedSecretRoom != null && __instance.referencedSecretRoom.IsOpen)
                plugin.PublishSimpleSecretSwitch(__instance);
        }

        public static bool SimpleSecretSwitchTriggerPrefix(SimpleSecretRoomTrigger __instance, SpeculativeRigidbody __0, out bool __state)
        {
            __state = __instance != null && __instance.referencedSecretRoom != null && __instance.referencedSecretRoom.IsOpen;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.replayingTrap || __instance == null) return true;
            if (__0 == null || __0.projectile == null) return true;
            if (plugin.remoteProjectileIds.ContainsKey(__0.projectile)) return false;
            if (plugin.IsClient)
            {
                if (!__state) plugin.SendEnvironmentTrapRequest(__instance);
                return false;
            }
            return true;
        }

        public static void SimpleSecretSwitchTriggerPostfix(SimpleSecretRoomTrigger __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.replayingTrap
                || __state || __instance == null) return;
            if (__instance.referencedSecretRoom != null && __instance.referencedSecretRoom.IsOpen)
                plugin.PublishSimpleSecretSwitch(__instance);
        }

        private static bool InteractableDoorIsOpen(InteractableDoorController door)
        {
            return door != null && door.m_hasOpened;
        }

        private static bool InteractableDoorCanOpen(InteractableDoorController door)
        {
            if (door == null || door.m_hasOpened) return false;
            try { return door.IsValidForUse(); }
            catch (Exception) { }
            return true;
        }

        public static bool InteractableDoorInteractPrefix(InteractableDoorController __instance, PlayerController __0, out bool __state)
        {
            __state = InteractableDoorIsOpen(__instance);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.replayingTrap || __instance == null) return true;
            if (__0 == null || IsNetworkGhost(__0)) return false;
            if (plugin.IsClient)
            {
                if (!__state && InteractableDoorCanOpen(__instance)) plugin.SendEnvironmentTrapRequest(__instance);
                return false;
            }
            return true;
        }

        public static void InteractableDoorInteractPostfix(InteractableDoorController __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.replayingTrap
                || __state || __instance == null) return;
            if (InteractableDoorIsOpen(__instance)) plugin.PublishInteractableDoor(__instance);
        }

        public static void InteractableDoorOpenPostfix(InteractableDoorController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.replayingTrap
                || __instance == null) return;
            if (InteractableDoorIsOpen(__instance)) plugin.PublishInteractableDoor(__instance);
        }

        public static void ComplexSecretDoorOpenPostfix(SecretRoomManager __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.replayingTrap
                || __instance == null || !__instance.IsOpen
                || __instance.revealStyle != SecretRoomManager.SecretRoomRevealStyle.ComplexPuzzle) return;
            ComplexSecretRoomTrigger trigger = FindComplexSecretTriggerForRoom(__instance);
            if (trigger != null) plugin.PublishComplexSecretTrigger(trigger);
        }

        public static bool PortalGunTriggerPrefix(SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __0 == null) return true;
            if (__0.projectile != null && plugin.remoteProjectileIds.ContainsKey(__0.projectile)) return false;
            PlayerController p = __0.gameActor as PlayerController;
            if (p != null && IsNetworkGhost(p)) return false;
            if (plugin.IsClient && __0.gameActor is AIActor) return false;
            return true;
        }

        public static bool SlideSurfaceCollisionPrefix(SpeculativeRigidbody __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __2 == null) return true;
            PlayerController p = __2.GetComponent<PlayerController>();
            return p == null || !IsNetworkGhost(p);
        }

        public static void InvisibleBridgeRegeneratePrefix(InvisibleBridgeMaker __instance, out UnityEngine.Random.State __state)
        {
            __state = UnityEngine.Random.state;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return;
            int id = EnvironmentId(EnvironmentTrap, __instance);
            int gen = 0;
            if (id > 0) plugin.invisibleBridgeGeneration.TryGetValue(id, out gen);
            int floorSeed = (plugin.currentFloorDescriptor != null && plugin.currentFloorDescriptor.seed != 0)
                ? plugin.currentFloorDescriptor.seed
                : (plugin.sessionSeedCache != 0 ? plugin.sessionSeedCache : unchecked((int)plugin.sessionEpoch));
            IntVector2 basePos = __instance.transform.position.IntXY(VectorConversions.Floor);
            UnityEngine.Random.InitState(ComputeInvisibleBridgeSeed(floorSeed, basePos.x, basePos.y, gen));
        }

        public static void InvisibleBridgeRegeneratePostfix(UnityEngine.Random.State __state)
        {
            UnityEngine.Random.state = __state;
        }

        public static bool InvisibleBridgeDamagedPrefix(InvisibleBridgeMaker __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || __0 == null) return true;
            if (IsNetworkGhost(__0)) return false;
            if (__0.CurrentRoom != __instance.GetAbsoluteParentRoom()) return false;
            if (plugin.IsClient)
            {
                int key = __instance.GetInstanceID();
                float lastAt;
                float now = Time.unscaledTime;
                if (!plugin.invisibleBridgeRequestAt.TryGetValue(key, out lastAt) || now - lastAt >= 0.5f)
                {
                    plugin.invisibleBridgeRequestAt[key] = now;
                    plugin.SendEnvironmentTrapRequest(__instance);
                }
                return false;
            }
            plugin.AdvanceHostInvisibleBridge(__instance);
            return false;
        }

        public static bool TrapEnemyActivatePrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient;
        }

        public static bool TrapEnemyUpdatePrefix(TrapEnemyConfigurator __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            if (plugin.IsClient) return false;
            if (__instance.m_isActive)
            {
                RoomHandler room = __instance.m_parentRoom;
                if (room != null)
                {
                    foreach (Peer peer in plugin.remotePlayers.Values)
                        if (plugin.ResolveRemoteRoom(peer) == room) return false;
                }
            }
            return true;
        }

        public static bool GungeonEggTriggerPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient;
        }

        public static bool GungeonEggHatchPrefix(GungeonEggItem __instance, out bool __state)
        {
            __state = __instance != null && __instance.m_isBroken;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.replayingTrap || __instance == null) return true;
            return !plugin.IsClient;
        }

        public static void GungeonEggHatchPostfix(GungeonEggItem __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.replayingTrap
                || __state || __instance == null) return;
            if (__instance.m_isBroken)
                plugin.PublishGungeonEggHatched(__instance);
        }

        public static bool CrushDoorTriggerPrefix(ForgeCrushDoorController __instance, SpeculativeRigidbody __0, out bool __state)
        {
            __state = __instance != null && !__instance.m_isCrushing;
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null || !plugin.sessionStarted || plugin.replayingTrap)
                return true;
            if (plugin.IsClient)
            {
                PlayerController player = __0 != null ? __0.gameActor as PlayerController : null;
                if (player == null || IsNetworkGhost(player) || !__state) return false;
                plugin.SendEnvironmentTrapRequest(__instance);
                return true;
            }
            return true;
        }

        public static void CrushDoorTriggerPostfix(ForgeCrushDoorController __instance, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || plugin.replayingTrap) return;
            if (__instance == null || !__state) return;
            if (__instance.m_isCrushing) plugin.PublishTrapTriggered(__instance);
        }

        public static bool CrushDoorImpactPrefix(ForgeCrushDoorController __instance,
            tk2dSpriteAnimationClip __1, int __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient) return true;
            if (__instance == null || __1 == null || __2 < 0 || __2 >= __1.frames.Length
                || __1.frames[__2].eventInfo != "impact")
                return false;

            // Sibling of #20261129-9: Only shake the local client's camera for Forge crush doors in the
            // player's current room, not doors triggered by teammates elsewhere on the floor.
            PlayerController localPlayer = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (__instance.DoScreenShake && localPlayer != null
                && localPlayer.CurrentRoom == __instance.GetAbsoluteParentRoom()
                && GameManager.Instance.MainCameraController != null && __instance.specRigidbody != null)
            {
                GameManager.Instance.MainCameraController.DoScreenShake(
                    __instance.ScreenShake, __instance.specRigidbody.UnitCenter);
            }
            if (__instance.specRigidbody != null)
            {
                if (__instance.specRigidbody.PixelColliders != null && __instance.specRigidbody.PixelColliders.Count > 1)
                    __instance.specRigidbody.PixelColliders[1].Enabled = true;
                __instance.specRigidbody.Reinitialize();
                if (PhysicsEngine.HasInstance)
                {
                    List<SpeculativeRigidbody> overlapping = PhysicsEngine.Instance.GetOverlappingRigidbodies(__instance.specRigidbody);
                    for (int i = 0; i < overlapping.Count; i++)
                    {
                        SpeculativeRigidbody other = overlapping[i];
                        if (other == null) continue;
                        PlayerController player = other.gameActor as PlayerController;
                        if (player == null || IsNetworkGhost(player)) continue;
                        Vector2 direction = other.UnitCenter - __instance.specRigidbody.UnitCenter;
                        if (other.healthHaver != null)
                            other.healthHaver.ApplyDamage(0.5f, direction, StringTableManager.GetEnemiesString("#TRAP"));
                        if (other.knockbackDoer != null)
                            other.knockbackDoer.ApplyKnockback(direction, __instance.KnockbackForcePlayers);
                    }
                    PhysicsEngine.Instance.RegisterOverlappingGhostCollisionExceptions(__instance.specRigidbody);
                }
            }
            return false;
        }

        // 本次修复的入口：**冻结身份优先**。`EnvironmentId` 的哈希把**调用时刻的坐标**盖进去，所以一口
        // 被 destabilize 的锅漂移之后重算出来的 id 就变了 ——
        //   · 索引里那条被 `IsLiveEnvironmentTarget` 判 stale 剔除（`:1799-1804`）；
        //   · 列表线性查的 `EnvironmentId(item) == id` 必然失配（重算的是**新位置**的哈希）；
        //   · 只剩"同类型最近活体、半径 3f"的兜底（`:1969-1977`），而主机端 3 单位内可能没有活体
        //     —— 第 18 轮 `ENV-RESOLVE` A 端 `found=0` / `nearestUnits=none` 就是这个形状。
        // 这里改成读**首次登记时冻结**的 id（见 `FreezeEnvironmentId`：列表重建那一次登记，对象那时
        // 还在作者位置上），于是请求端与主机端用的是同一个**作者位置**算出来的数，与漂移无关。
        private static int EnvironmentId(byte kind, Component component)
        {
            if (component == null || component.transform == null) return 0;
            if (IsNpcPersonalReward(component)) return 0;
            EtgMultiplayerPlugin plugin = Instance;
            if (kind == EnvironmentMajor && plugin != null && plugin.IsExcludedMajorEnvironmentView(component)) return 0;
            if (kind == EnvironmentPedestal && plugin != null && plugin.IsReplicaOrConvertedPedestal(component as RewardPedestal)) return 0;
            if (kind == EnvironmentMinor)
            {
                int kickable = KickableEnvironmentId(component);
                if (kickable > 0) return kickable;
            }
            if (kind == EnvironmentTableSpawn) return TableId(component as FlippableCover);
            if (kind == EnvironmentMinor || kind == EnvironmentMajor || kind == EnvironmentObject
                || kind == EnvironmentChest || kind == EnvironmentPedestal)
            {
                if (plugin != null)
                {
                    int frozen = plugin.FrozenEnvironmentIdOf(kind, component);
                    if (frozen > 0) return frozen;
                }
            }
            return ComputeEnvironmentId(kind, component);
        }

        // 冻结 id 的读取：命中就返回冻结值（并计数），未命中返回 0（调用方退回现算）。
        private int FrozenEnvironmentIdOf(byte kind, Component component)
        {
            if (component == null || component.transform == null) return 0;
            int instance = component.GetInstanceID();
            if (kind == EnvironmentChest)
            {
                int chestId;
                if (chestFrozenIdByInstance.TryGetValue(instance, out chestId) && chestId > 0)
                {
                    environmentFrozenIdHits++;
                    return chestId;
                }
                return 0;
            }
            FrozenEnvironmentId frozen;
            if (environmentFrozenIdByInstance.TryGetValue(instance, out frozen)
                && frozen != null && frozen.kind == kind && frozen.id > 0)
            {
                environmentFrozenIdHits++;
                return frozen.id;
            }
            return 0;
        }

        // 冻结（**只在列表重建时**调用）：已登记的不覆盖 —— 那才是"冻结"的意义。
        private bool IsReplicaOrConvertedPedestal(RewardPedestal pedestal)
        {
            if (pedestal == null) return false;
            if (convertedBossPedestals.Contains(pedestal.GetInstanceID())) return true;
            for (int i = 0; i < replicaPedestals.Count; i++)
                if (ReferenceEquals(replicaPedestals[i], pedestal)) return true;
            return false;
        }

        internal static bool ShouldExcludeMajorEnvironmentSync(bool isNpcPersonal,
            bool isReplicaOrConvertedPedestal, bool isBashelliskBodySegment)
        {
            return isNpcPersonal || isReplicaOrConvertedPedestal || isBashelliskBodySegment;
        }

        private bool IsExcludedMajorEnvironmentView(Component component)
        {
            if (component == null) return false;
            bool isBashelliskBody = component.GetComponent<BashelliskBodyController>() != null;
            RewardPedestal pedestal = component as RewardPedestal;
            if (pedestal == null) pedestal = component.GetComponent<RewardPedestal>();
            bool isConvertedOrReplicaPedestal = pedestal != null && IsReplicaOrConvertedPedestal(pedestal);
            return ShouldExcludeMajorEnvironmentSync(false, isConvertedOrReplicaPedestal, isBashelliskBody);
        }

        private bool IsExcludedMajorBreakable(Component component)
        {
            if (component == null) return false;
            return IsNpcPersonalReward(component) || IsExcludedMajorEnvironmentView(component);
        }

        private void FreezeEnvironmentId(byte kind, Component component)
        {
            if (component == null || component.transform == null) return;
            if (IsNpcPersonalReward(component)) return;
            if (kind == EnvironmentPedestal && IsReplicaOrConvertedPedestal(component as RewardPedestal)) return;
            if (kind == EnvironmentMajor && IsExcludedMajorEnvironmentView(component)) return;
            int instance = component.GetInstanceID();
            if (kind == EnvironmentChest)
            {
                if (chestFrozenIdByInstance.ContainsKey(instance)) return;
                int chestId = ComputeEnvironmentId(EnvironmentChest, component);
                if (chestId > 0) chestFrozenIdByInstance[instance] = chestId;
                return;
            }
            if (environmentFrozenIdByInstance.ContainsKey(instance)) return;
            if (environmentFrozenIdByInstance.Count >= EnvironmentFrozenIdCapacity)
            {
                // 有界：溢出就整体丢弃（下一次重建会重新冻结），并把这件事计数出来。
                environmentFrozenIdByInstance.Clear();
                environmentFrozenIdOverflows++;
            }
            FrozenEnvironmentId frozen = new FrozenEnvironmentId();
            frozen.kind = kind;
            frozen.id = ComputeEnvironmentId(kind, component);
            environmentFrozenIdByInstance[instance] = frozen;
        }

        internal void ReFreezeEnvironmentChestId(Chest chest)
        {
            if (chest == null || chest.transform == null || IsNpcPersonalReward(chest)) return;
            int instance = chest.GetInstanceID();
            int oldId = 0;
            chestFrozenIdByInstance.TryGetValue(instance, out oldId);
            int newId = ComputeEnvironmentId(EnvironmentChest, chest);
            if (newId <= 0) return;
            chestFrozenIdByInstance[instance] = newId;
            if (oldId > 0 && oldId != newId)
            {
                chestIdAliases[oldId] = newId;
                LogChestDiagThrottled("alias", "[chest-diag][freeze] alias " + oldId + " -> " + newId
                    + " pos=" + chest.transform.position);
            }
            if (chest.majorBreakable != null)
            {
                int majorInst = chest.majorBreakable.GetInstanceID();
                int majorId = ComputeEnvironmentId(EnvironmentMajor, chest.majorBreakable);
                if (majorId > 0)
                {
                    environmentFrozenIdByInstance[majorInst] = new FrozenEnvironmentId
                    {
                        kind = EnvironmentMajor,
                        id = majorId
                    };
                }
            }
        }

        public static void FloorChestPlacerPrefix(out int __state)
        {
            __state = StaticReferenceManager.AllChests != null ? StaticReferenceManager.AllChests.Count : 0;
        }

        public static void FloorChestPlacerPostfix(int __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || StaticReferenceManager.AllChests == null) return;
            for (int i = __state; i < StaticReferenceManager.AllChests.Count; i++)
            {
                Chest placed = StaticReferenceManager.AllChests[i];
                if (placed != null) plugin.ReFreezeEnvironmentChestId(placed);
            }
        }

        // 重建时清掉"这一层已经不存在"的冻结项：用重建后的活体集合做差集，不去碰已销毁的引用。
        private void PruneFrozenEnvironmentIds(byte kind)
        {
            environmentFrozenIdKeyScratch.Clear();
            foreach (KeyValuePair<int, FrozenEnvironmentId> pair in environmentFrozenIdByInstance)
                if (pair.Value != null && pair.Value.kind == kind
                    && !environmentFrozenIdLiveScratch.Contains(pair.Key))
                    environmentFrozenIdKeyScratch.Add(pair.Key);
            for (int i = 0; i < environmentFrozenIdKeyScratch.Count; i++)
            {
                environmentFrozenIdByInstance.Remove(environmentFrozenIdKeyScratch[i]);
                environmentFrozenIdPruned++;
            }
        }

        // 原来的"按当前姿态现算"：保持原样，作为冻结未命中的回退与冻结时的取值来源。
        private static int ComputeEnvironmentId(byte kind, Component component)
        {
            if (component == null || component.transform == null) return 0;
            RoomHandler room = component.transform.position.GetAbsoluteRoom();
            IntVector2 origin = room != null ? room.area.basePosition : IntVector2.Zero;
            // Small props can share a half-cell (two tabletop candles did). Preserve
            // sprite-pixel placement for breakables; table/chest/trap IDs stay unchanged.
            float precision = kind >= EnvironmentMinor && kind <= EnvironmentObject ? 16f : 2f;
            int x = Mathf.RoundToInt(component.transform.position.x * precision);
            int y = Mathf.RoundToInt(component.transform.position.y * precision);
            unchecked
            {
                uint hash = 2166136261u;
                hash = (hash ^ kind) * 16777619u;
                hash = (hash ^ (uint)origin.x) * 16777619u;
                hash = (hash ^ (uint)origin.y) * 16777619u;
                hash = (hash ^ (uint)x) * 16777619u;
                hash = (hash ^ (uint)y) * 16777619u;
                return (int)(hash & 0x7fffffff);
            }
        }

        private static int TableId(FlippableCover cover)
        {
            if (cover == null) return 0;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return ComputeEnvironmentId(EnvironmentTableSpawn, cover);
            int instance = cover.GetInstanceID();
            int id;
            if (plugin.environmentTableIdByInstance.TryGetValue(instance, out id)) return id;
            id = ComputeEnvironmentId(EnvironmentTableSpawn, cover);
            if (id > 0) plugin.environmentTableIdByInstance[instance] = id;
            return id;
        }

        private static bool IsEnvironmentDirection(byte direction)
        {
            return direction == (byte)DungeonData.Direction.NORTH
                || direction == (byte)DungeonData.Direction.EAST
                || direction == (byte)DungeonData.Direction.SOUTH
                || direction == (byte)DungeonData.Direction.WEST;
        }

        private static Vector2 TableWorldPosition(FlippableCover cover)
        {
            return cover.specRigidbody != null ? (Vector2)cover.specRigidbody.transform.position
                : (Vector2)cover.transform.position;
        }

        private static bool TablePushInReach(FlippableCover cover, Vector2 bodyPosition, Vector2 playerPosition)
        {
            if (cover == null || cover.specRigidbody == null) return false;
            // Authored tables can have a distant body origin. Test the collision
            // bounds at the reported pose, not the origin or the old host pose.
            Vector2 minimum = cover.specRigidbody.UnitBottomLeft + bodyPosition - TableWorldPosition(cover);
            Vector2 maximum = minimum + cover.specRigidbody.UnitDimensions;
            float dx = Math.Max(minimum.x - playerPosition.x, Math.Max(0f, playerPosition.x - maximum.x));
            float dy = Math.Max(minimum.y - playerPosition.y, Math.Max(0f, playerPosition.y - maximum.y));
            return dx * dx + dy * dy <= 16f;
        }

        private static void MoveTableToWorldPosition(FlippableCover cover, Vector2 position)
        {
            // Native pushes move the child rigidbody while FlippableCover's root stays put.
            // Translate the hierarchy by the body delta, preserving local sprite/shadow offsets.
            Vector2 delta = position - TableWorldPosition(cover);
            Vector3 root = cover.transform.position;
            cover.transform.position = new Vector3(root.x + delta.x, root.y + delta.y, root.z);
            cover.specRigidbody.Reinitialize();
            OnTeleportedObstacleReinitialized(cover.specRigidbody);
            cover.specRigidbody.Velocity = Vector2.zero;
        }

        public static void TableFlipPostfix(FlippableCover __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.replayingTableFlip || plugin.IsClient ||
                !plugin.sessionStarted || __instance == null) return;
            plugin.PublishTableFlip(__instance);
        }

        private void PublishTableFlip(FlippableCover cover, byte pushingSlot = 0)
        {
            if (cover == null || !cover.IsFlipped) return;
            int id = TableId(cover);
            if (id <= 0 || !IsEnvironmentDirection((byte)cover.DirectionFlipped)) return;
            byte direction = (byte)cover.DirectionFlipped;
            uint previous;
            uint revision = tableRevisions.TryGetValue(id, out previous) ? previous + 1u : 1u;
            if (revision == 0) revision = 1;
            tableRevisions[id] = revision;
            tableDirections[id] = direction;
            Vector2 position = TableWorldPosition(cover);
            tableFlipPositions[id] = position;
            tablePushDirty = true;
            flipDue.Wake();
            tablePushAuthors[id] = pushingSlot;
            tableFlipSentAt[id] = Time.unscaledTime;
            byte[] packet = new byte[TableFlipPacketSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgTableFlip;
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, unchecked((uint)id));
            ProjectileWire.WriteUInt32(packet, 12, revision);
            ProjectileWire.WriteSingle(packet, 16, position.x);
            ProjectileWire.WriteSingle(packet, 20, position.y);
            packet[24] = direction;
            packet[25] = cover.IsFlipped ? (byte)1 : (byte)0;
            packet[26] = pushingSlot;
            WriteTableFlipOrigin(packet, id);
            BroadcastWorldPacket(packet);
            // R6-P14: the pose just changed, so the table's index entry is dirty.
            ReindexTableAfterMove(cover);
        }

        private void HandleTableFlip(byte[] packet)
        {
            if (!IsClient || packet.Length != TableFlipPacketSize || packet[7] != ProtocolRevision) return;
            int id = BitConverter.ToInt32(packet, 8);
            uint revision = BitConverter.ToUInt32(packet, 12);
            byte direction = packet[24];
            if (id <= 0 || revision == 0 || packet[25] != 1 || packet[26] > MaxPeers
                || !IsEnvironmentDirection(direction)) return;
            uint previous;
            if (tableRevisions.TryGetValue(id, out previous)
                && (unchecked((int)(revision - previous)) < 0
                    || (revision == previous && !pendingTableFlips.ContainsKey(id)
                        && !pendingTableFlipRetryAt.ContainsKey(id)))) return;
            float retryAt;
            if (revision == previous && pendingTableFlipRetryAt.TryGetValue(id, out retryAt)
                && Time.unscaledTime < retryAt) return;
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            if (!IsFinite(position.x) || !IsFinite(position.y)) return;
            if (revision != previous) EnvironmentTableFlipEpisodeClear(id);
            FlippableCover target = FindTable(id, position, EnvironmentSourceState);
            uint pendingRevision;
            // An echo acknowledges our earlier body position, not a teleport back into
            // the pushing player (native overlap would disable further collisions).
            bool ownPushAck = packet[26] == mySlot && mySlot != 0 && target != null
                && target.IsFlipped && (byte)target.DirectionFlipped == direction
                && tablePendingPushRevisions.TryGetValue(id, out pendingRevision)
                && pendingRevision == previous && revision == (previous == uint.MaxValue ? 1u : previous + 1u)
                && (TableWorldPosition(target) - position).sqrMagnitude < 4f;
            if (target == null && !pendingTableFlips.ContainsKey(id) && pendingTableFlips.Count >= EnvironmentIndexCapacity) return;
            tableFlipOrigins[id] = new TableFlipOrigin { slot = packet[27], binding = BitConverter.ToUInt32(packet, 28) };
            bool needsReplay = target == null || (!ownPushAck && !TryApplyTableFlip(target, position, direction));
            if (needsReplay && !pendingTableFlips.ContainsKey(id) && pendingTableFlips.Count >= EnvironmentIndexCapacity) return;
            tablePendingPushRevisions.Remove(id);
            tableRevisions[id] = revision;
            tableDirections[id] = direction;
            tableFlipPositions[id] = position;
            tablePushDirty = true;
            flipDue.Wake();
            if (needsReplay)
            {
                byte[] retained;
                if (!pendingTableFlips.TryGetValue(id, out retained) || !ReferenceEquals(packet, retained))
                    pendingTableFlips[id] = (byte[])packet.Clone();
                EnvironmentTableFlipEpisodeStart(id);
                EnvironmentLogThrottled("table-deferred", "Table flip deferred: missing or unapplied table id=" + id + " pos=" + position);
                return;
            }
            pendingTableFlips.Remove(id);
            EnvironmentTableFlipEpisodeClear(id);
        }

        private bool IsRemoteBlankTable(FlippableCover table)
        {
            TableFlipOrigin origin;
            if (!tableFlipOrigins.TryGetValue(TableId(table), out origin)) return replayingTableFlip;
            return mySlot == 0 || origin.slot != mySlot || origin.binding != LocalOriginBinding();
        }

        private bool TryApplyTableFlip(FlippableCover target, Vector2 position, byte direction)
        {
            bool previousReplay = replayingTableFlip;
            FlippableCover previousTable = remoteBlankTable;
            try
            {
                replayingTableFlip = true;
                if (!target.IsFlipped)
                {
                    // The host also echoes our own authorized flip. Only other
                    // origins are replays: capture the actual cover before Flip
                    // can schedule the Table Tech coroutine or move the table.
                    remoteBlankTable = IsRemoteBlankTable(target) ? target : null;
                    target.ForceSetFlipper(GameManager.Instance.PrimaryPlayer);
                    target.Flip((DungeonData.Direction)direction);
                }
                if (!target.IsFlipped || (byte)target.DirectionFlipped != direction
                    || target.specRigidbody == null) return false;
                // The first received packet may already describe a pushed table
                // if the original flip was lost. Apply its pose after either path.
                MoveTableToWorldPosition(target, position);
                ReindexTableAfterMove(target);
                return true;
            }
            catch (Exception e)
            {
                EnvironmentLogThrottled("table-replay-failed", "Table flip replay failed: " + e.Message);
                return false;
            }
            finally
            {
                remoteBlankTable = previousTable;
                replayingTableFlip = previousReplay;
            }
        }

        private FlippableCover FindTable(int id, Vector2 position, byte source)
        {
            // Same identity rules as the generic lookup (id first, nearest
            // same-id as tie-breaker), but shared with the environment index.
            return FindEnvironmentObject(id, EnvironmentTableSpawn, position, source) as FlippableCover;
        }

        private bool IsRemotePlayerBody(SpeculativeRigidbody body)
        {
            if (body == null) return false;
            foreach (KeyValuePair<int, SpeculativeRigidbody> pair in remoteTargetBodies)
                if (pair.Value == body) return true;
            return false;
        }

        public static bool MinorProjectileCollisionPrefix(MinorBreakable __instance, SpeculativeRigidbody otherRigidbody)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || otherRigidbody == null
                || __instance.IsBroken) return true;
            if (!plugin.IsClient && otherRigidbody.gameActor == null && plugin.IsRemoteTargetBody(otherRigidbody))
            {
                // Remote client shadow rigidbodies have gameActor == null, which would bypass
                // MinorBreakable.OnPreCollision's isInvulnerableToGameActors / isImpermeableToGameActors
                // guards and smash water barrels (KickableObject) on normal walking contact.
                if (__instance.isImpermeableToGameActors)
                {
                    PhysicsEngine.SkipCollision = true;
                    return false;
                }
                if (__instance.isInvulnerableToGameActors || FindKickable(__instance) != null)
                    return false;
            }
            Projectile projectile = otherRigidbody.projectile;
            if (!plugin.IsClient || projectile == null || !plugin.remoteProjectileIds.ContainsKey(projectile)) return true;
            // Replicas retain local player hits, but only the host's bullet may
            // destroy scenery. Skip this contact before native Break sends a request.
            PhysicsEngine.SkipCollision = true;
            return false;
        }

        public static IEnumerable<CodeInstruction> BeamTargetMinorTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo directionalBreak = AccessTools.Method(typeof(MinorBreakable), "Break", new[] { typeof(Vector2) });
            foreach (CodeInstruction instruction in instructions)
            {
                if (!instruction.Calls(directionalBreak))
                {
                    yield return instruction;
                    continue;
                }
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "BreakBeamTargetMinor"));
            }
        }

        public static void BreakBeamTargetMinor(MinorBreakable minor, Vector2 direction, BasicBeamController beam)
        {
            if (!IsShadowBeam(beam)) minor.Break(direction);
        }

        public static IEnumerable<CodeInstruction> BeamFrameMinorTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> code = new List<CodeInstruction>(instructions);
            MethodInfo toArray = AccessTools.Method(typeof(List<SpeculativeRigidbody>), "ToArray");
            MethodInfo getMinor = AccessTools.PropertyGetter(typeof(BraveBehaviour), "minorBreakable");
            MethodInfo directionalBreak = AccessTools.Method(typeof(MinorBreakable), "Break", new[] { typeof(Vector2) });
            int queryArray = code.FindIndex(instruction => instruction.Calls(toArray));
            int minorCheck = code.FindIndex(queryArray, instruction => instruction.Calls(getMinor));
            int branch = code.FindIndex(minorCheck, instruction => instruction.opcode.FlowControl == FlowControl.Cond_Branch);
            int breakCall = code.FindIndex(branch, instruction => instruction.Calls(directionalBreak));
            code.InsertRange(branch + 1, new[] {
                new CodeInstruction(OpCodes.Ldarg_0),
                code[minorCheck - 1].Clone(),
                code[queryArray - 1].Clone(),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(EtgMultiplayerPlugin), "ShouldBreakBeamFrameMinor")),
                new CodeInstruction(OpCodes.Brfalse, code[breakCall + 1].operand)
            });
            return code;
        }

        public static bool ShouldBreakBeamFrameMinor(BasicBeamController beam, SpeculativeRigidbody hit,
            List<SpeculativeRigidbody> ignored)
        {
            bool shadow = IsShadowBeam(beam);
            EtgMultiplayerPlugin plugin = Instance;
            if (!shadow && (plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.replayingEnvironment))
                return true;
            ignored.Add(hit);
            return !shadow && hit.minorBreakable.OnlyBrokenByCode;
        }

        public static bool MinorBreakPrefix(MinorBreakable __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.replayingEnvironment) return true;
            if (!plugin.EnvironmentSceneReady()) return false;
            // A client never destroys locally: it asks the host, whose native
            // break then publishes the authoritative destroyed state.
            plugin.SendEnvironmentRequest(__instance, EnvironmentMinor, 100000f);
            return false;
        }

        public static bool MajorBreakPrefix(MajorBreakable __instance, Vector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            NpcPersonalRewardSource personal = NpcPersonalSource(__instance);
            if (personal != null) return personal.variantRequest == 0;
            if (plugin.IsExcludedMajorEnvironmentView(__instance))
            {
                if (plugin.IsClient && !plugin.replayingEnvironment && __instance != null)
                {
                    RewardPedestal pedestal = __instance.GetComponent<RewardPedestal>();
                    if (pedestal != null && plugin.IsReplicaOrConvertedPedestal(pedestal)) return false;
                }
                return true;
            }
            Chest chest = __instance.GetComponent<Chest>();
            if (chest != null && plugin.IsChestCarrySourceTerminal(EnvironmentId(EnvironmentChest, chest))) return false;
            if (!plugin.IsClient || plugin.replayingEnvironment) return true;
            if (!plugin.EnvironmentSceneReady()) return false;
            plugin.SendEnvironmentRequest(__instance, EnvironmentMajor, 100000f, __0, false, false, true);
            return false;
        }

        public static void MinorBreakPostfix(MinorBreakable __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && __instance != null && __instance.IsBroken)
                plugin.DropCursePotState(__instance);
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null || !__instance.IsBroken) return;
            plugin.PublishBreakable(__instance, EnvironmentMinor, true, 0f);
            plugin.CaptureKickableBreak(__instance);
        }

        public static void MajorBreakPostfix(MajorBreakable __instance, Vector2 __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            if (plugin.IsExcludedMajorBreakable(__instance)) return;
            Chest chest = __instance.GetComponent<Chest>();
            if (chest != null && plugin.IsChestCarrySourceTerminal(EnvironmentId(EnvironmentChest, chest))) return;
            plugin.PublishBreakable(__instance, EnvironmentMajor, true, 0f, ClampMajorBreakDirection(__0));
        }

        private static Vector2? ClampMajorBreakDirection(Vector2 direction)
        {
            if (!IsFinite(direction.x) || !IsFinite(direction.y)) return null;
            // Square in double so even extreme finite inputs retain their heading.
            const float maxSpeed = 256f;
            double x = direction.x, y = direction.y;
            double speed = Math.Sqrt(x * x + y * y);
            if (speed > maxSpeed) direction *= (float)(maxSpeed / speed);
            return direction;
        }

        public static bool MajorDamagePrefix(MajorBreakable __instance, float __0, Vector2 __1, bool __2,
            bool __3, bool __4)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.replayingEnvironment) return true;
            NpcPersonalRewardSource personal = NpcPersonalSource(__instance);
            if (personal != null) return personal.variantRequest == 0;
            if (plugin.IsExcludedMajorEnvironmentView(__instance)) return true;
            // Client-side bullet/explosion damage on a major breakable becomes
            // a host request; the host applies it natively and broadcasts the
            // resulting HP stage back to everyone.
            plugin.SendEnvironmentRequest(__instance, EnvironmentMajor, __0, __1, __2, __3, __4);
            return false;
        }

        public static void BreakableObjectPostfix(BreakableObject __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null) return;
            plugin.PublishBreakable(__instance, EnvironmentObject, true, 0f);
        }

        // 0x85 only flows host -> client (request transactions). Use the existing
        // 40-byte 0x7D return path with kind zero and a reserved status: C399
        // hosts ignore it before transaction admission. Never infer ACKs from order.
        private const byte EnvironmentAppliedReceipt = 254;
        private sealed class EnvironmentReceipts
        {
            public Peer owner;
            public uint binding;
            public Guid attempt;
            public bool recovering, active;
            public readonly Dictionary<int, long> applied = new Dictionary<int, long>();
        }

        private readonly EnvironmentReceipts[] terminalPeers = new EnvironmentReceipts[MaxPeers + 1];
        private uint terminalAudience;

        private static long TerminalStamp(byte kind, byte status, uint revision)
        {
            return ((long)revision << 16) | ((long)kind << 8) | status;
        }

        private static bool IsReceiptTerminal(byte kind, byte status)
        {
            // Only irreversible outcomes with an application result. Triggered traps
            // can also be repeatable; only the host knows which are terminal.
            return (status == EnvironmentBroken && (kind == EnvironmentMinor || kind == EnvironmentMajor
                    || kind == EnvironmentObject || kind == EnvironmentColumn || kind == EnvironmentPedestal
                    || kind == EnvironmentChest))
                || (kind == EnvironmentChest && (status == EnvironmentOpened || status == EnvironmentChestMimicTransformed
                    || status == EnvironmentChestFuseExploded))
                || (kind == EnvironmentTrap && status == EnvironmentTriggered);
        }

        private static bool IsReceiptTerminal(EnvironmentState state)
        {
            return IsReceiptTerminal(state.kind, state.lastStatus)
                && (state.kind != EnvironmentTrap || state.terminalTrigger);
        }

        private void RefreshTerminalPeers()
        {
            for (int i = 1; i < terminalPeers.Length; i++)
                if (terminalPeers[i] != null) terminalPeers[i].active = false;
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                Peer peer = pair.Value;
                int slot = peer.assignedSlot;
                if (slot <= 0 || slot > MaxPeers || peer.lastRx >= PeerTimeout || !PeerSendable(pair.Key)) continue;
                EnvironmentReceipts entry = terminalPeers[slot];
                bool recovering = peer.recoveryRequired || peer.hostResumeRequired;
                if (entry == null || entry.owner != peer || entry.binding != peer.originBinding
                    || entry.attempt != peer.admissionAttempt || entry.recovering != recovering)
                {
                    terminalPeers[slot] = entry = new EnvironmentReceipts { owner = peer, binding = peer.originBinding,
                        attempt = peer.admissionAttempt, recovering = recovering };
                    terminalAudience++;
                }
                entry.active = true;
            }
            for (int i = 1; i < terminalPeers.Length; i++)
                if (terminalPeers[i] != null && !terminalPeers[i].active) terminalPeers[i] = null;
        }

        private bool AllTerminalPeersApplied(EnvironmentState state)
        {
            long stamp = TerminalStamp(state.kind, state.lastStatus, state.revision);
            bool any = false;
            for (int i = 1; i < terminalPeers.Length; i++)
            {
                EnvironmentReceipts entry = terminalPeers[i];
                if (entry == null) continue;
                long confirmed;
                if (entry.recovering || !entry.applied.TryGetValue(state.id, out confirmed) || confirmed != stamp)
                    return false;
                any = true;
            }
            return any;
        }

        private void HandleTerminalReceipt(byte[] packet, Peer connection)
        {
            int slot = connection.assignedSlot;
            if (slot <= 0 || slot > MaxPeers || packet[5] != slot) return;
            EnvironmentReceipts entry = terminalPeers[slot];
            if (entry == null || entry.owner != connection || entry.binding != connection.originBinding
                || entry.attempt != connection.admissionAttempt || entry.recovering) return;
            EnvironmentState state;
            int id = BitConverter.ToInt32(packet, 8);
            if (!environmentStates.TryGetValue(id, out state) || !IsReceiptTerminal(state)
                || state.revision != BitConverter.ToUInt32(packet, 12)
                || state.kind != packet[26] || state.lastStatus != packet[27]) return;
            entry.applied[id] = TerminalStamp(state.kind, state.lastStatus, state.revision);
        }

        private void ConfirmEnvironmentApplied(byte[] packet)
        {
            if (!IsClient || !IsReceiptTerminal(packet[25], packet[24])) return;
            EnvironmentState state;
            if (!environmentStates.TryGetValue(BitConverter.ToInt32(packet, 8), out state)
                || state.revision != BitConverter.ToUInt32(packet, 12)
                || state.kind != packet[25] || state.lastStatus != packet[24]) return;
            state.terminalApplied = true;
            if (!HasManualPeer || mySlot == 0 || ClientRecoveryEnvironmentHeld()) return;
            byte[] receipt = new byte[EnvironmentPacketSize];
            ProjectileWire.WriteUInt32(receipt, 0, Magic);
            receipt[4] = MsgEnvironmentState;
            receipt[5] = mySlot;
            receipt[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(receipt, 8, unchecked((uint)state.id));
            ProjectileWire.WriteUInt32(receipt, 12, state.revision);
            receipt[24] = EnvironmentAppliedReceipt;
            receipt[26] = state.kind;
            receipt[27] = state.lastStatus;
            SendWorldPacket(receipt, manualPeer);
        }


        // Host side: validate a client's environment damage/break/chest request
        // inside the receive pump and queue it.  The native work (a Break() with
        // VFX and debris, measured 5-8ms) runs in ApplyEnvironmentRequest from
        // the per-frame tick, so it cannot inflate the receive budget.
        private void HandleEnvironmentRequest(byte[] packet, Peer connection)
        {
            if (IsClient || !hosting || connection == null || connection.assignedSlot <= 0) return;
            if (IsNpcPersonalVariantPacket(packet))
            {
                HandleNpcPersonalVariantRequest(packet, connection);
                return;
            }
            if (packet == null || packet.Length < EnvironmentPacketSize || packet[7] != ProtocolRevision
                || packet.Length != EnvironmentPacketSize && packet[25] != RatTrapdoorWire.EnvironmentKind) return;
            if (packet.Length == EnvironmentPacketSize && packet[25] == 0 && packet[24] == EnvironmentAppliedReceipt)
            {
                HandleTerminalReceipt(packet, connection);
                return;
            }
            if (packet[25] == RatMazeWire.EnvironmentKind)
            {
                HandleRatMazeInput(packet, connection);
                return;
            }
            bool ratTrapdoor = packet[25] == RatTrapdoorWire.EnvironmentKind;
            if (ratTrapdoor && (packet[24] == RatTrapdoorWire.State || packet[5] != connection.assignedSlot)) return;
            if (packet[25] == EnvironmentCursePot)
            {
                HandleCursePotRequest(packet, connection);
                return;
            }
            bool fireplace = packet[25] == FireplaceWire.EnvironmentKind;
            bool blockner = packet[25] == NpcBlocknerWire.EnvironmentKind;
            bool bigShotgun = packet[25] == BigShotgunEnvironmentKind;
            uint bigShotgunBinding = bigShotgun ? currentEnvelopeBinding : 0u;
            if (bigShotgun && (packet[5] != connection.assignedSlot || bigShotgunBinding == 0u
                || bigShotgunBinding != connection.originBinding)) return;
            if (blockner && (packet[24] != EnvironmentTrapRequest || packet[5] != connection.assignedSlot)) return;
            bool crest = packet[25] == CrestDoorWire.EnvironmentKind;
            if (crest && (packet[24] != CrestDoorWire.RequestStatus
                || packet[5] != connection.assignedSlot)) return;
            bool kickable = packet[25] == KickableWire.EnvironmentKind;
            bool torch = packet[25] == TorchWire.EnvironmentKind;
            TorchEvent torchValue = torch ? TorchWire.Read(packet) : new TorchEvent();
            if (torch && (!torchValue.Request || torchValue.Slot != connection.assignedSlot)) return;
            bool demonFace = packet[25] == DemonFaceWaterWire.EnvironmentKind;
            DemonFaceWaterEvent water = demonFace ? DemonFaceWaterWire.Read(packet) : new DemonFaceWaterEvent();
            if (demonFace && (!water.Request || water.Slot != connection.assignedSlot)) return;
            FireplaceEvent fireplaceValue;
            if (fireplace && (!FireplaceWire.TryRead(packet, Magic, ProtocolRevision, true, out fireplaceValue)
                || fireplaceValue.Slot != connection.assignedSlot)) return;
            KickableEvent kickableValue;
            if (kickable && (!KickableWire.TryRead(packet, Magic, ProtocolRevision, true, out kickableValue)
                || kickableValue.Slot != connection.assignedSlot)) return;
            byte status = packet[24];
            bool hanging = status == EnvironmentHangingRequest;
            if (hanging && (packet[25] != EnvironmentTrap || packet[5] != connection.assignedSlot)) return;
            bool truthChest = packet[25] == EnvironmentChest && status == EnvironmentTruthChestUnsealed;
            if (!torch && !demonFace && !crest && !ratTrapdoor && !hanging && status != EnvironmentDamaged && status != EnvironmentFlipRequest
                && status != EnvironmentTrapRequest && !truthChest) return;
            CrestDoorEvent crestValue = new CrestDoorEvent();
            if (crest && !CrestDoorWire.TryReadRequest(packet, Magic, ProtocolRevision,
                (byte)connection.assignedSlot, out crestValue)) return;
            int id = torch ? torchValue.Id : demonFace ? water.Id : crest ? crestValue.Id
                : BitConverter.ToInt32(packet, 8);
            byte kind = packet[25];
            float damage = torch || demonFace || ratTrapdoor ? 0f : BitConverter.ToSingle(packet, 28);
            uint txn = torch ? torchValue.Revision : demonFace ? water.Sequence : crest ? crestValue.Sequence
                : BitConverter.ToUInt32(packet, 12);
            Vector2 position = torch ? new Vector2(torchValue.X, torchValue.Y)
                : demonFace ? new Vector2(water.X, water.Y)
                : crest ? new Vector2(crestValue.X, crestValue.Y)
                : new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            if (!torch && !demonFace && !crest && !ratTrapdoor && ((bigShotgun ? id < 0 : id <= 0) || kind < EnvironmentMinor || (!fireplace && !kickable && !blockner && !bigShotgun && kind > EnvironmentTrap) || txn == 0
                || !IsFinite(position.x) || !IsFinite(position.y))) return;
            if (status == EnvironmentTrapRequest && kind != EnvironmentTrap && !fireplace && !kickable && !demonFace && !blockner && !bigShotgun && !ratTrapdoor) return;
            if (status == EnvironmentFlipRequest)
            {
                // A flip names its object kind and the direction its own trigger resolved; anything else
                // in this status is not a flip and is refused rather than half-applied.
                if (kind != EnvironmentTableSpawn
                    || !IsEnvironmentDirection(packet[EnvironmentFlipDirectionOffset]) || packet[27] > 1
                    || packet[28] > 1) return;
            }
            // Trap/flip actions carry no damage. Only damage requests require a positive amount.
            else if (status == EnvironmentDamaged
                && (float.IsNaN(damage) || float.IsInfinity(damage) || damage <= 0f)) return;
            if (status == EnvironmentDamaged && kind == EnvironmentMajor
                && ((packet[27] & ~7) != 0 || !IsFinite(BitConverter.ToSingle(packet, 32))
                    || !IsFinite(BitConverter.ToSingle(packet, 36)))) return;
            // Transaction de-duplication: the retry loop is allowed to re-send
            // the same request until it is answered, and a duplicated datagram
            // must not damage the object twice.  The ledger answers duplicates
            // without re-applying, and a queue-full rejection is answered
            // "busy" *without* registering the transaction, so the client's
            // retry can still be admitted later (review P1-05 / plan 7.2).
            EnvironmentTransactionLedger ledger = connection.environmentLedger;
            byte known = ledger.StatusOf(txn);
            if (known != EnvironmentLedgerRetryable && (known != TransactionLedger.Unknown
                || !ledger.IsNew(txn) && unchecked(ledger.Highest - txn) >= EnvironmentTransactionLedger.RecentCapacity))
            {
                if (known != TransactionLedger.Unknown)
                {
                    environmentRequestDuplicates++;
                    SendEnvironmentAck(source: connection.handle, status: known, txn: txn, id: id, applied: 0f);
                }
                else
                {
                    environmentRequestsStale++;
                    SendEnvironmentAck(source: connection.handle, status: EnvironmentAckUnknown, txn: txn, id: id, applied: 0f);
                }
                return;
            }
            // Cheap admission-time classification, before a queue slot is taken.
            // The queued path exists for the *native* work (Break(), measured
            // 5-8ms); a request the apply path would answer with a terminal ACK
            // (the object is already broken here, the id is already known
            // terminal, or a recent lookup proved it missing) is answered right
            // away in the pump.  Without this, the echoes of a break that the
            // host already applied-filled the queue and made a normal tier
            // overflow its reliable capacity (plan 7.2) while honest requests
            // waited a frame each behind dead work.  No native call runs here:
            // every branch is a dictionary lookup or a flag test.
            if (!fireplace && !kickable && !torch && !demonFace && !truthChest && !blockner && !bigShotgun && !crest && !ratTrapdoor && !hanging
                && EnvironmentRequestAnswersWithoutWork(id, kind))
            {
                environmentTerminalAtAdmission++;
                byte answer = ReplyEnvironmentTerminalState(id, txn, connection.handle);
                if (answer != EnvironmentAckBusy) ledger.Update(txn, answer);
                return;
            }
            if (pendingHostEnvironmentCount >= PendingHostRequestCapacity
                || connection.environmentInFlight >= PendingHostRequestPerConnection)
            {
                environmentQueueRejects++;
                SendEnvironmentAck(source: connection.handle, status: EnvironmentAckBusy, txn: txn, id: id, applied: 0f);
                return;
            }
            environmentRequestsDeferred++;
            connection.environmentInFlight++;
            ledger.Admit(txn, EnvironmentAckBusy);
            PendingEnvironmentRequest pending = new PendingEnvironmentRequest();
            pending.torch = torchValue;
            pending.demonFaceWater = water;
            pending.packet = (byte[])packet.Clone();
            pending.slot = connection.assignedSlot;
            pending.txn = txn;
            pending.floor = hostFloorCounter;
            pending.epoch = sessionEpoch;
            pending.connectionGeneration = connection.connectionGeneration;
            pending.bigShotgunBinding = bigShotgunBinding;
            pending.receivedAt = Time.unscaledTime;
            pending.source = connection.handle;
            HostEnvironmentQueue queue = HostEnvironmentQueueFor(connection);
            queue.requests.Enqueue(pending);
            pendingHostEnvironmentCount++;
        }

        // Drops a departing connection's queued environment requests.
        private void DiscardHostEnvironmentQueue(Peer connection)
        {
            for (int i = 1; i < terminalPeers.Length; i++)
                if (terminalPeers[i] != null && terminalPeers[i].owner == connection) terminalPeers[i] = null;
            cursePotReportLedgers.Remove(connection);
            for (int i = pendingHostEnvironmentRequests.Count - 1; i >= 0; i--)
            {
                if (pendingHostEnvironmentRequests[i].connection != connection) continue;
                pendingHostEnvironmentCount -= pendingHostEnvironmentRequests[i].requests.Count;
                if (pendingHostEnvironmentCount < 0) pendingHostEnvironmentCount = 0;
                pendingHostEnvironmentRequests.RemoveAt(i);
                if (pendingHostEnvironmentCursor >= pendingHostEnvironmentRequests.Count)
                    pendingHostEnvironmentCursor = 0;
            }
        }

        private HostEnvironmentQueue HostEnvironmentQueueFor(Peer connection)
        {
            for (int i = 0; i < pendingHostEnvironmentRequests.Count; i++)
                if (pendingHostEnvironmentRequests[i].connection == connection)
                    return pendingHostEnvironmentRequests[i];
            HostEnvironmentQueue queue = new HostEnvironmentQueue();
            queue.connection = connection;
            pendingHostEnvironmentRequests.Add(queue);
            return queue;
        }

        // Precise per-transaction answer.  The old client cleared a pending
        // request when *any* authoritative state arrived within 3 units, so a
        // neighbouring object's update could confirm a request the host never
        // accepted; the ACK names the transaction it answers.
        private void LogChestDiagThrottled(string tag, string message)
        {
            float now = Time.unscaledTime;
            if (now < chestDiagLogAt) return;
            chestDiagLogAt = now + 0.35f;
            LogBoth(message);
        }

        private void SendEnvironmentAck(PeerHandle source, byte status, uint txn, int id, float applied,
            byte rejectReason = 0, int resolvedId = 0)
        {
            if (source.IsValid == false) return;
            PendingEnvironmentRequest request = resolvingEnvironmentTrap;
            if (request != null && request.txn == txn && request.source.Equals(source))
            {
                if (status == EnvironmentAckBusy && !(Time.unscaledTime < request.receivedAt + EnvironmentRequestTotalTimeout))
                    status = EnvironmentAckUnknown;
                request.trapAck = status;
            }
            byte[] packet = new byte[EnvironmentPacketSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgEnvironmentAck;
            packet[6] = status;
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, txn);
            ProjectileWire.WriteUInt32(packet, 12, unchecked((uint)id));
            ProjectileWire.WriteSingle(packet, 16, applied);
            packet[20] = rejectReason;
            ProjectileWire.WriteUInt32(packet, 21, unchecked((uint)resolvedId));
            SendWorldPacket(packet, source);
            environmentAcksSent++;
        }

        // The authoritative half of a client's table flip.  The host resolves the table in its own world,
        // checks that the reporting player really is at it (the same 4-unit bound the push report uses,
        // and the only bound available: the host has no collider for a remote body and cannot re-derive a
        // roll from a roll vector it never receives), and then runs the game's own `Flip` - whose postfix
        // publishes the authoritative flip to every peer through the contract that already carries table
        // state.  No direction is invented: the requester's own trigger resolved it, and a requester that
        // is not at the table it names is refused instead of being trusted.
        private byte ApplyEnvironmentFlipRequest(byte[] packet, int id, int slot, uint txn, PeerHandle source)
        {
            byte direction = packet[EnvironmentFlipDirectionOffset];
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            FlippableCover table = FindTable(id, position, EnvironmentSourceHostRequest);
            if (table == null)
            {
                // The object is not (or no longer) in this world: answer with the terminal state so the
                // requester's retry loop stops instead of timing out.
                return ReplyEnvironmentTerminalState(id, txn, source);
            }
            Peer remote;
            bool flipInReach = false;
            if (remotePlayers.TryGetValue(slot, out remote) && remote.hasPos)
            {
                Vector2 playerPos = remote.netPos;
                if (table.specRigidbody != null)
                {
                    Vector2 minimum = table.specRigidbody.UnitBottomLeft;
                    float maxX = minimum.x + table.specRigidbody.UnitDimensions.x;
                    float maxY = minimum.y + table.specRigidbody.UnitDimensions.y;
                    float dx = Math.Max(minimum.x - playerPos.x, Math.Max(0f, playerPos.x - maxX));
                    float dy = Math.Max(minimum.y - playerPos.y, Math.Max(0f, playerPos.y - maxY));
                    flipInReach = dx * dx + dy * dy <= 16f;
                }
                else
                {
                    flipInReach = (playerPos - (Vector2)table.transform.position).sqrMagnitude <= 16f;
                }
            }
            if (!flipInReach)
            {
                environmentFlipRejects++;
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return EnvironmentAckUnknown;
            }
            if (table.IsFlipped)
            {
                // Already flipped here (a duplicate, or the authority decided it first): the requester is
                // answered, never flipped twice.
                SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
                return EnvironmentAckApplied;
            }
            try
            {
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                tableFlipOrigins[id] = packet[28] != 0
                    ? new TableFlipOrigin { slot = (byte)slot, binding = remote.originBinding }
                    : new TableFlipOrigin { slot = 255 };
                table.ForceSetFlipper(gm != null ? gm.PrimaryPlayer : null);
                if (packet[27] != 0) table.ForceBlank(2f);
                table.Flip((DungeonData.Direction)direction);
                environmentFlipsApplied++;
                LogBoth("Environment flip request applied: id=" + id + " slot=" + slot + " direction="
                    + direction + " at " + table.transform.position);
            }
            catch (Exception error)
            {
                LogBoth("Environment flip request failed: " + error.Message);
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return EnvironmentAckUnknown;
            }
            SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return EnvironmentAckApplied;
        }

        private bool TryApplyQueuedEnvironmentTrapRequest(PendingEnvironmentRequest request, EnvironmentTransactionLedger ledger)
        {
            float now = Time.unscaledTime;
            if (now < request.trapRetryAt) return false;
            float deadline = request.receivedAt + EnvironmentRequestTotalTimeout;
            byte[] packet = request.packet;
            int id = BitConverter.ToInt32(packet, 8);
            environmentActorSlot = request.slot;
            environmentActorExpiresAt = now + 4f;
            PendingEnvironmentRequest previous = resolvingEnvironmentTrap;
            request.trapAck = EnvironmentAckBusy;
            resolvingEnvironmentTrap = request;
            try
            {
                ApplyEnvironmentTrapRequest(id, request.slot, request.txn, request.source,
                    new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20)),
                    packet[EnvironmentFlipDirectionOffset], packet, now < deadline);
            }
            finally { resolvingEnvironmentTrap = previous; }
            if (request.trapDeferredToExternalQueue)
            {
                return true;
            }
            if (request.trapAck == EnvironmentAckBusy)
            {
                if (now < deadline)
                {
                    request.trapRetryAt = Math.Min(deadline, trapIndexRefreshAt > now ? trapIndexRefreshAt : now + TrapIndexRefreshSeconds);
                    return false;
                }
                request.trapAck = EnvironmentAckUnknown;
                SendEnvironmentAck(request.source, request.trapAck, request.txn, id, 0f);
            }
            ledger.Update(request.txn, request.trapAck);
            return true;
        }

        private void ClearPredictedCheeseEat(byte[] packet, int id)
        {
            if (packet != null && packet.Length >= EnvironmentPacketSize
                && packet[25] == EnvironmentTrap
                && packet[EnvironmentFlipDirectionOffset] == CheeseWheelEatEnemyTrapAction)
            {
                EnemyState est;
                if (enemyStates.TryGetValue(id, out est) && est != null)
                    est.predictedEaten = false;
            }
        }

        // Host side: a client stepped on (or shot, or rolled through) a trap.  The trap's own
        // *damage* stays local to whichever end it happens on; what the authority owns here is the
        // shared visual state, so every end shows the same trap at the same moment.
        private void ApplyEnvironmentTrapRequest(int id, int slot, uint txn, PeerHandle source, Vector2 position,
            byte direction, byte[] packet, bool retryOnIndexMiss)
        {
            float lookupRefreshAt = trapIndexRefreshAt;
            bool wakeSleeping = MasteryHiddenFloorRules.ShouldWakeSleepingTargetOnHost(!IsClient && hosting, sessionStarted, false);
            BasicTrapController trap = FindFloorTrap(cachedBasicTraps, id, position, wakeSleeping, lookupRefreshAt);
            ForgeCrushDoorController crushDoor = trap == null ? FindFloorTrap(cachedCrushDoors, id, position, wakeSleeping, lookupRefreshAt) : null;
            MineCartSwitch mineSwitch = (trap == null && crushDoor == null)
                ? FindFloorTrap(cachedMineCartSwitches, id, position, wakeSleeping, lookupRefreshAt) : null;
            ForgeFlamePipeController flamePipe = (trap == null && crushDoor == null && mineSwitch == null)
                ? FindFloorTrap(cachedFlamePipes, id, position, wakeSleeping, lookupRefreshAt) : null;
            BrazierController brazier = (trap == null && crushDoor == null && mineSwitch == null && flamePipe == null)
                ? FindFloorTrap(cachedBraziers, id, position, wakeSleeping, lookupRefreshAt) : null;
            AlarmMushroom alarm = (trap == null && crushDoor == null && mineSwitch == null && flamePipe == null && brazier == null)
                ? FindFloorTrap(cachedAlarmMushrooms, id, position, wakeSleeping, lookupRefreshAt) : null;
            SimpleSecretRoomTrigger secretSwitch = (trap == null && crushDoor == null && mineSwitch == null
                && flamePipe == null && brazier == null && alarm == null) ? FindSimpleSecretSwitch(id, position) : null;
            InteractableDoorController interactableDoor = (trap == null && crushDoor == null && mineSwitch == null
                && flamePipe == null && brazier == null && alarm == null && secretSwitch == null)
                ? FindInteractableDoor(id, position) : null;
            InvisibleBridgeMaker bridge = (trap == null && crushDoor == null && mineSwitch == null
                && flamePipe == null && brazier == null && alarm == null && secretSwitch == null
                && interactableDoor == null)
                ? FindInvisibleBridge(id, position) : null;
            Component target = (Component)trap ?? (Component)crushDoor ?? (Component)mineSwitch
                ?? (Component)flamePipe ?? (Component)brazier ?? (Component)alarm ?? (Component)secretSwitch
                ?? (Component)interactableDoor ?? bridge;
            if (target == null)
            {
                EnvironmentState known;
                if (retryOnIndexMiss && lookupRefreshAt == trapIndexRefreshAt && trapIndexDungeon != null
                    && (!environmentStates.TryGetValue(id, out known) || !known.destroyed)) return;
                ReplyEnvironmentTerminalState(id, txn, source);
                return;
            }
            Peer remote;
            float maxDistSq = (mineSwitch != null || flamePipe != null || bridge != null || secretSwitch != null) ? 1600f : 64f;
            if (!remotePlayers.TryGetValue(slot, out remote) || !remote.hasPos
                || ((Vector2)remote.netPos - (Vector2)target.transform.position).sqrMagnitude > maxDistSq)
            {
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return;
            }
            try
            {
                // The native Ready guard makes a duplicate harmless, so no extra dedup is needed.
                if (trap != null) trap.Trigger();
                else if (crushDoor != null && TryStartCrushDoor(crushDoor)) PublishTrapTriggered(crushDoor);
                else if (mineSwitch != null)
                {
                    RoomHandler room = mineSwitch.GetAbsoluteParentRoom();
                    if (room != null)
                    {
                        List<PathMover> movers = room.GetComponentsInRoom<PathMover>();
                        bool hasAny = false;
                        bool altState = false;
                        for (int i = 0; i < movers.Count; i++)
                        {
                            if (movers[i] == null) continue;
                            movers[i].IsUsingAlternateTargets = !movers[i].IsUsingAlternateTargets;
                            if (!hasAny) { altState = movers[i].IsUsingAlternateTargets; hasAny = true; }
                        }
                        if (hasAny) PublishMineCartSwitchState(mineSwitch, altState);
                    }
                }
                else if (flamePipe != null)
                {
                    if (!flamePipe.m_hasBurst && TryBurstFlamePipe(flamePipe)) PublishFlamePipeBurst(flamePipe);
                }
                else if (brazier != null)
                {
                    bool isBreak;
                    float dx, dy;
                    if (TryDecodeBrazierAction(direction, out isBreak, out dx, out dy))
                    {
                        if (isBreak)
                        {
                            bool wasEnabled = brazier.specRigidbody != null && brazier.specRigidbody.enabled;
                            if (wasEnabled && ApplyBrazierBreak(brazier))
                                PublishBrazierState(brazier, BrazierActionBreak, true);
                        }
                        else
                        {
                            Vector2 dir = new Vector2(dx, dy);
                            if (!brazier.m_flipped && ApplyBrazierFlip(brazier, dir, true))
                                PublishBrazierState(brazier, EncodeBrazierFlipVector(dir.x, dir.y), false);
                        }
                    }
                }
                else if (alarm != null)
                {
                    TryStartHostAlarmMushroom(alarm);
                }
                else if (secretSwitch != null)
                {
                    bool wasOpen = secretSwitch.referencedSecretRoom != null && secretSwitch.referencedSecretRoom.IsOpen;
                    if (!wasOpen && ApplySimpleSecretSwitch(secretSwitch))
                        PublishSimpleSecretSwitch(secretSwitch);
                }
                else if (interactableDoor != null)
                {
                    if (!InteractableDoorIsOpen(interactableDoor) && InteractableDoorCanOpen(interactableDoor)
                        && ApplyInteractableDoor(interactableDoor))
                        PublishInteractableDoor(interactableDoor);
                }
                else if (bridge != null)
                {
                    AdvanceHostInvisibleBridge(bridge);
                }
                LogBoth("Environment trap request applied: id=" + id + " slot=" + slot
                    + " at " + target.transform.position);
            }
            catch (Exception error) { LogBoth("Environment trap request failed: " + error.Message); }
            SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
        }

        private void PublishFlamePipeBurst(ForgeFlamePipeController pipe)
        {
            if (pipe == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, pipe);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = pipe.transform.position };
                environmentStates[id] = state;
            }
            if (state.terminalTrigger) return;
            state.terminalTrigger = true;
            state.kind = EnvironmentTrap;
            state.position = pipe.transform.position;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            if (verboseLogs) LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " flamePipeBurst revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered);
        }

        private void PublishBrazierState(BrazierController brazier, byte action, bool terminal)
        {
            if (brazier == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, brazier);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = brazier.transform.position };
                environmentStates[id] = state;
            }
            if (state.lastStatus == EnvironmentTriggered && state.switchDirection == action && state.terminalTrigger == terminal)
                return;
            state.kind = EnvironmentTrap;
            state.position = brazier.transform.position;
            state.switchDirection = action;
            state.terminalTrigger = state.terminalTrigger || terminal;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            if (verboseLogs)
                LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " brazierAction=" + action
                    + " revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered, action);
        }

        private void PublishMineCartSwitchState(MineCartSwitch sw, bool useAlternate)
        {
            if (sw == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, sw);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = sw.transform.position };
                environmentStates[id] = state;
            }
            state.kind = EnvironmentTrap;
            state.position = sw.transform.position;
            state.switchDirection = EncodeMineCartSwitchDirection(useAlternate);
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            if (verboseLogs)
                LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " mineSwitch alt="
                    + (useAlternate ? 1 : 0) + " revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered, state.switchDirection);
        }

        private void PublishTrapTriggered(Component trap)
        {
            if (trap == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, trap);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = trap.transform.position };
                environmentStates[id] = state;
            }
            state.kind = EnvironmentTrap;
            state.position = trap.transform.position;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            if (verboseLogs)
                EnvironmentLogThrottled("trap-pub", "Environment publish id=" + id + " kind=" + EnvironmentTrap
                    + " triggered revision=" + state.revision + " pos=" + state.position);
            PublishEnvironmentState(state, EnvironmentTriggered);
        }

        // D（第 22 轮裁定）：悬挂物触发事件的**主机发布**。id 口径与别的环境对象一致（kind=6 + 位置哈希，
        // 悬挂物不移动 => id 稳定，不需要进冻结表）；`index` 走已预留的 `packet[26]`（`PublishEnvironmentState`
        // :1999 本来就会在 `direction != 0` 时写它）=> **零升版、不动字节布局**。
        // 说明（如实记）：原生 `Trigger(int index)` 自己**并不使用** index（`decompiled/HangingObjectController.cs:118-124`
        // 只判断 `triggerObjectPrefab`），所以这个字节在这里是"照接口带上、重放端不依赖它"。
        public static bool HangingObjectTriggerPrefix(HangingObjectController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.replayingTrap) return true;
            return !plugin.IsClient;
        }

        public static void HangingObjectTriggerPostfix(HangingObjectController __instance, int __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            plugin.PublishHangingTriggered(__instance, (byte)Mathf.Clamp(__0, 0, 255));
        }

        public static void HangingObjectInteractPostfix(HangingObjectController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            plugin.PublishHangingTriggered(__instance, 0);
        }

        private void PublishHangingTriggered(HangingObjectController hanging, byte index)
        {
            if (hanging == null || !sessionStarted || IsClient) return;
            if (!hanging.m_hasFallen) return;
            int id = EnvironmentId(EnvironmentTrap, hanging);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = hanging.transform.position };
                environmentStates[id] = state;
            }
            if (state.terminalTrigger) return;
            state.terminalTrigger = true;
            state.kind = EnvironmentTrap;
            state.position = hanging.transform.position;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            hangingTriggerPublishes++;
            if (verboseLogs)
                EnvironmentLogThrottled("hanging-trigger", "Environment publish id=" + id + " kind=" + EnvironmentTrap
                    + " triggered(hanging) revision=" + state.revision + " index=" + index);
            PublishEnvironmentState(state, EnvironmentTriggered, index);
        }

        // D-3：客户端重放。原生 `TriggerFallInteracted()`（`decompiled/HangingObjectController.cs:384-404`）
        // 是两条路的公共落点（销毁触发物 + `Fall()`），且天然被 `m_hasFallen` 守成幂等 ⇒ 重放端只调它一个。
        private bool CallHangingFall(HangingObjectController hanging)
        {
            if (hanging == null) return false;
            if (hangingFallInteracted == null)
                hangingFallInteracted = AccessTools.Method(typeof(HangingObjectController), "TriggerFallInteracted");
            if (hangingFallInteracted == null) return false;
            hangingFallInteracted.Invoke(hanging, null);
            hangingTriggerReplays++;
            return true;
        }

        private sealed class FloorTrapTargets<T> where T : Component
        {
            private struct Entry
            {
                public T item;
                public int previous;
                public Vector3 position;
            }

            private readonly Dictionary<int, int> byId = new Dictionary<int, int>();
            private readonly List<Entry> entries = new List<Entry>();
            private readonly bool allowNearest;
            private readonly bool preferFirstExact;

            public FloorTrapTargets(bool allowNearest, bool preferFirstExact = false)
            {
                this.allowNearest = allowNearest;
                this.preferFirstExact = preferFirstExact;
            }

            public void Clear()
            {
                byId.Clear();
                entries.Clear();
            }

            public void Add(T item)
            {
                int id = EnvironmentId(EnvironmentTrap, item);
                int previous;
                byId.TryGetValue(id, out previous);
                for (int index = previous; index != 0; index = entries[index - 1].previous)
                    if (ReferenceEquals(entries[index - 1].item, item)) return;
                entries.Add(new Entry { item = item, previous = previous, position = item.transform.position });
                byId[id] = entries.Count;
            }

            public int Count { get { return entries.Count; } }

            public bool ContainsId(int id) { return byId.ContainsKey(id); }

            private static Transform LiveTransform(T item, bool active)
            {
                return item != null && item.gameObject.activeInHierarchy == active ? item.transform : null;
            }

            public T FindExact(int id, Vector2 position, bool active)
            {
                int index;
                if (!byId.TryGetValue(id, out index)) return null;
                T match = null;
                while (index != 0)
                {
                    Entry entry = entries[index - 1];
                    index = entry.previous;
                    Transform transform = LiveTransform(entry.item, active);
                    if (transform == null) continue;
                    Vector3 current = transform.position;
                    if ((!allowNearest && ((Vector2)current - position).sqrMagnitude > 64f)
                        || ((current.x != entry.position.x || current.y != entry.position.y || current.z != entry.position.z)
                            && EnvironmentId(EnvironmentTrap, entry.item) != id)) continue;
                    if (match == null || (preferFirstExact || !active ? entry.item.GetInstanceID() < match.GetInstanceID()
                        : entry.item.GetInstanceID() > match.GetInstanceID())) match = entry.item;
                }
                return match;
            }

            public T FindNearest(Vector2 position, bool active)
            {
                if (!allowNearest) return null;
                T nearest = null;
                float best = 4f;
                foreach (Entry entry in entries)
                {
                    Transform transform = LiveTransform(entry.item, active);
                    if (transform == null) continue;
                    float distance = ((Vector2)transform.position - position).sqrMagnitude;
                    if (distance < best || (distance == best && (nearest == null || entry.item.GetInstanceID() > nearest.GetInstanceID())))
                    {
                        best = distance;
                        nearest = entry.item;
                    }
                }
                return nearest;
            }
        }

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

        private static void ClearTrapLookupCaches()
        {
            trapIndexDungeon = null;
            trapIndexScenes = default(FloorScenes);
            trapIndexRefreshAt = 0f;
            FloorTrapIndexBackoff.Reset();
            cachedHangingTraps.Clear();
            cachedBasicTraps.Clear();
            cachedCrushDoors.Clear();
            cachedMineCartSwitches.Clear();
            cachedFlamePipes.Clear();
            cachedBraziers.Clear();
            cachedAlarmMushrooms.Clear();
        }

        private static void RebuildTrapLookupCaches(Dungeon dungeon, float now)
        {
            bool sameDungeon = ReferenceEquals(trapIndexDungeon, dungeon);
            int prevTotal = sameDungeon
                ? (cachedHangingTraps.Count + cachedBasicTraps.Count + cachedCrushDoors.Count
                    + cachedMineCartSwitches.Count + cachedFlamePipes.Count + cachedBraziers.Count
                    + cachedAlarmMushrooms.Count)
                : -1;
            cachedHangingTraps.Clear();
            cachedBasicTraps.Clear();
            cachedCrushDoors.Clear();
            cachedMineCartSwitches.Clear();
            cachedFlamePipes.Clear();
            cachedBraziers.Clear();
            cachedAlarmMushrooms.Clear();
            if (!sameDungeon) FloorTrapIndexBackoff.MissStreak = 0;
            trapIndexDungeon = dungeon;
            trapIndexScenes = new FloorScenes(dungeon);
            for (int pass = 0; trapIndexScenes.ReadRoots(pass, trapIndexRoots); pass++)
            {
                foreach (GameObject root in trapIndexRoots)
                {
                    root.GetComponentsInChildren(true, trapIndexScratch);
                    foreach (BraveBehaviour item in trapIndexScratch) IndexFloorTrap(item);
                }
            }
            trapIndexScratch.Clear();
            trapIndexRoots.Clear();
            if (FloorTrapIndexBackoff.PendingEarlyTraps.Count > 0)
            {
                for (int i = 0; i < FloorTrapIndexBackoff.PendingEarlyTraps.Count; i++)
                {
                    BraveBehaviour early = FloorTrapIndexBackoff.PendingEarlyTraps[i] as BraveBehaviour;
                    if (early != null && early.gameObject != null && trapIndexScenes.Contains(early.gameObject))
                        IndexFloorTrap(early);
                }
                FloorTrapIndexBackoff.PendingEarlyTraps.Clear();
            }
            int newTotal = cachedHangingTraps.Count + cachedBasicTraps.Count + cachedCrushDoors.Count
                + cachedMineCartSwitches.Count + cachedFlamePipes.Count + cachedBraziers.Count
                + cachedAlarmMushrooms.Count;
            float interval = FloorTrapIndexBackoff.NextRefreshInterval(
                TrapIndexRefreshSeconds, !sameDungeon || newTotal != prevTotal);
            trapIndexRefreshAt = now + interval;
        }

        public static void FloorTrapStartedPostfix(BraveBehaviour __instance)
        {
            if (__instance == null) return;
            if (trapIndexDungeon == null)
            {
                FloorTrapIndexBackoff.QueueEarly(__instance);
                return;
            }
            if (GameManager.HasInstance && GameManager.Instance.Dungeon == trapIndexDungeon
                && trapIndexScenes.Contains(__instance.gameObject))
            {
                IndexFloorTrap(__instance);
                FloorTrapIndexBackoff.OnTrapIndexed(EnvironmentId(EnvironmentTrap, __instance));
            }
        }

        private static void IndexFloorTrap(BraveBehaviour item)
        {
            if (item == null || item.transform == null) return;
            if (item is BasicTrapController) cachedBasicTraps.Add((BasicTrapController)item);
            else if (item is HangingObjectController) cachedHangingTraps.Add((HangingObjectController)item);
            else if (item is ForgeCrushDoorController) cachedCrushDoors.Add((ForgeCrushDoorController)item);
            else if (item is MineCartSwitch) cachedMineCartSwitches.Add((MineCartSwitch)item);
            else if (item is ForgeFlamePipeController) cachedFlamePipes.Add((ForgeFlamePipeController)item);
            else if (item is BrazierController) cachedBraziers.Add((BrazierController)item);
            else if (item is AlarmMushroom) cachedAlarmMushrooms.Add((AlarmMushroom)item);
        }

        private static bool IsFloorTrapIdIndexed(int id)
        {
            return cachedBasicTraps.ContainsId(id) || cachedHangingTraps.ContainsId(id)
                || cachedCrushDoors.ContainsId(id) || cachedMineCartSwitches.ContainsId(id)
                || cachedFlamePipes.ContainsId(id) || cachedBraziers.ContainsId(id) || cachedAlarmMushrooms.ContainsId(id);
        }

        private static T FindFloorTrap<T>(FloorTrapTargets<T> targets, int id, Vector2 position, bool wakeSleeping,
            float lookupRefreshAt = float.NaN)
            where T : Component
        {
            Dungeon dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
            if (dungeon == null) return null;
            if (float.IsNaN(lookupRefreshAt)) lookupRefreshAt = trapIndexRefreshAt;
            if (trapIndexDungeon != dungeon) RebuildTrapLookupCaches(dungeon, Time.unscaledTime);
            T match = targets.FindExact(id, position, true);
            if (match != null) return match;
            float now = Time.unscaledTime;
            if (now >= trapIndexRefreshAt && !FloorTrapIndexBackoff.IsNegativelyCached(id, now))
            {
                RebuildTrapLookupCaches(dungeon, now);
                match = targets.FindExact(id, position, true);
                if (match != null) return match;
            }
            if (wakeSleeping) match = targets.FindExact(id, position, false);
            if (match == null && lookupRefreshAt != trapIndexRefreshAt && !IsFloorTrapIdIndexed(id))
            {
                match = targets.FindNearest(position, true);
                if (match != null) return match;
                if (wakeSleeping) match = targets.FindNearest(position, false);
            }
            if (match == null && !IsFloorTrapIdIndexed(id) && FloorTrapIndexBackoff.MissStreak >= 2)
                FloorTrapIndexBackoff.RecordMiss(id, now);
            if (match != null)
                Instance.WakeHiddenFloorRoom(ResolveHiddenFloorRoom(match, dungeon), match.transform);
            return match;
        }

        private static HangingObjectController FindHanging(int id, Vector2 position)
        {
            return FindFloorTrap(cachedHangingTraps, id, position, false);
        }

        private static BasicTrapController FindTrap(int id, Vector2 position)
        {
            return FindFloorTrap(cachedBasicTraps, id, position, false);
        }

        private static ForgeCrushDoorController FindCrushDoor(int id, Vector2 position, float lookupRefreshAt = float.NaN)
        {
            return FindFloorTrap(cachedCrushDoors, id, position, false, lookupRefreshAt);
        }

        private void PublishSimpleSecretSwitch(SimpleSecretRoomTrigger sw)
        {
            if (sw == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, sw);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = sw.transform.position };
                environmentStates[id] = state;
            }
            if (state.terminalTrigger) return;
            state.terminalTrigger = true;
            state.kind = EnvironmentTrap;
            state.position = sw.transform.position;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " secretSwitchOpen revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered);
        }

        private void PublishAlarmMushroomTriggered(AlarmMushroom mushroom)
        {
            if (mushroom == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, mushroom);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = mushroom.transform.position };
                environmentStates[id] = state;
            }
            if (state.terminalTrigger) return;
            state.terminalTrigger = true;
            state.kind = EnvironmentTrap;
            state.position = mushroom.transform.position;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " alarmMushroom revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered);
        }

        private void PublishBabyDragunJailState(BabyDragunJailController jail, int itemsEaten, bool released)
        {
            if (jail == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, jail);
            if (id <= 0) return;
            byte action = EncodeBabyDragunJailAction(itemsEaten, released);
            EnvironmentState state;
            if (!environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = jail.transform.position };
                environmentStates[id] = state;
            }
            if (state.lastStatus == EnvironmentTriggered && state.switchDirection == action && state.terminalTrigger == released)
                return;
            state.kind = EnvironmentTrap;
            state.position = jail.transform.position;
            state.switchDirection = action;
            state.terminalTrigger = state.terminalTrigger || released;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " babyDragun action=" + action
                + " revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered, action);
        }

        private static AlarmMushroom FindAlarmMushroom(int id, Vector2 position, float lookupRefreshAt = float.NaN)
        {
            return FindFloorTrap(cachedAlarmMushrooms, id, position, false, lookupRefreshAt);
        }

        private static bool TryStartHostAlarmMushroom(AlarmMushroom mushroom)
        {
            if (mushroom == null) return false;
            if (mushroom.m_triggered) return true;
            mushroom.StartCoroutine(mushroom.Trigger());
            return true;
        }

        private static bool TryReplayAlarmMushroomVisuals(AlarmMushroom mushroom)
        {
            if (mushroom == null) return false;
            if (mushroom.m_triggered) return true;
            mushroom.m_triggered = true;
            if (mushroom.spriteAnimator != null) mushroom.spriteAnimator.Play("alarm_mushroom_alarm");
            if (mushroom.TriggerVFX != null && mushroom.specRigidbody != null)
                SpawnManager.SpawnVFX(mushroom.TriggerVFX, mushroom.specRigidbody.UnitCenter + new Vector2(0f, 2f), Quaternion.identity);
            mushroom.StartCoroutine(ClientAlarmMushroomDestroyRoutine(mushroom));
            return true;
        }

        private static System.Collections.IEnumerator ClientAlarmMushroomDestroyRoutine(AlarmMushroom mushroom)
        {
            yield return new WaitForSeconds(2f);
            if (mushroom != null)
                mushroom.DestroyMushroom();
        }

        private static BabyDragunJailController FindBabyDragunJail(int id, Vector2 position)
        {
            if (!EnsureExtraTrapLookupCache()) return null;
            return FindExtraTrapInCache(cachedBabyDragunJails, id, position, 4f, false);
        }

        private static bool ApplyBabyDragunJailState(BabyDragunJailController jail, int itemsEaten, bool released)
        {
            if (jail == null) return false;
            int prev = jail.m_itemsEaten;
            if (itemsEaten > prev)
            {
                jail.m_itemsEaten = itemsEaten;
                if (jail.CagedBabyDragun != null && jail.CagedBabyDragun.spriteAnimator != null)
                    jail.CagedBabyDragun.spriteAnimator.PlayForDuration("baby_dragun_weak_eat", -1f, "baby_dragun_weak_idle");
                AkSoundEngine.PostEvent("Play_NPC_BabyDragun_Munch_01", jail.gameObject);
            }
            if (released)
            {
                if (jail.CagedBabyDragun != null) LootEngine.DoDefaultPurplePoof(jail.CagedBabyDragun.WorldCenter);
                UnityEngine.Object.Destroy(jail.gameObject);
            }
            return true;
        }

        private static SimpleSecretRoomTrigger FindSimpleSecretSwitch(int id, Vector2 position)
        {
            if (!EnsureExtraTrapLookupCache()) return null;
            return FindExtraTrapInCache(cachedSimpleSecretSwitches, id, position, 4f, false);
        }

        private static bool ApplySimpleSecretSwitch(SimpleSecretRoomTrigger sw)
        {
            if (sw == null || sw.referencedSecretRoom == null) return false;
            if (sw.parentRoom != null) sw.parentRoom.DeregisterInteractable(sw);
            if (!sw.referencedSecretRoom.IsOpen)
            {
                if (sw.spriteAnimator != null) sw.spriteAnimator.Play();
                sw.referencedSecretRoom.OpenDoor();
            }
            return true;
        }

        private void PublishInteractableDoor(InteractableDoorController door)
        {
            if (door == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, door);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = door.transform.position };
                environmentStates[id] = state;
            }
            if (state.terminalTrigger) return;
            state.terminalTrigger = true;
            state.kind = EnvironmentTrap;
            state.position = door.transform.position;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " interactableDoorOpen revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered);
        }

        private static InteractableDoorController FindInteractableDoor(int id, Vector2 position)
        {
            if (!EnsureExtraTrapLookupCache()) return null;
            return FindExtraTrapInCache(cachedInteractableDoors, id, position, 4f, true);
        }

        private bool ApplyInteractableDoor(InteractableDoorController door)
        {
            if (door == null) return false;
            if (!InteractableDoorIsOpen(door))
            {
                bool prev = replayingTrap;
                replayingTrap = true;
                try
                {
                    door.Open();
                }
                finally { replayingTrap = prev; }
            }
            else if (door.specRigidbody != null && door.specRigidbody.enabled)
            {
                door.specRigidbody.enabled = false;
            }
            return true;
        }

        private void PublishComplexSecretTrigger(ComplexSecretRoomTrigger trigger)
        {
            if (trigger == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, trigger);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = trigger.transform.position };
                environmentStates[id] = state;
            }
            if (state.terminalTrigger) return;
            state.terminalTrigger = true;
            state.kind = EnvironmentTrap;
            state.position = trigger.transform.position;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " complexSecretOpen revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered);
        }

        private static ComplexSecretRoomTrigger FindComplexSecretTriggerForRoom(SecretRoomManager room)
        {
            if (room == null || !EnsureExtraTrapLookupCache()) return null;
            for (int i = 0; i < cachedComplexSecretTriggers.Count; i++)
            {
                ComplexSecretRoomTrigger trigger = cachedComplexSecretTriggers[i];
                if (trigger == null || !trigger.gameObject.scene.IsValid()) continue;
                if (trigger.referencedSecretRoom == room) return trigger;
            }
            return null;
        }

        private static ComplexSecretRoomTrigger FindComplexSecretTrigger(int id, Vector2 position)
        {
            if (!EnsureExtraTrapLookupCache()) return null;
            return FindExtraTrapInCache(cachedComplexSecretTriggers, id, position, 4f, true);
        }

        private bool ApplyComplexSecretTrigger(ComplexSecretRoomTrigger trigger)
        {
            if (trigger == null || trigger.referencedSecretRoom == null) return false;
            if (trigger.parentRoom != null) trigger.parentRoom.DeregisterInteractable(trigger);
            if (!trigger.referencedSecretRoom.IsOpen)
            {
                bool prev = replayingTrap;
                replayingTrap = true;
                try { trigger.referencedSecretRoom.OpenDoor(); }
                finally { replayingTrap = prev; }
            }
            return true;
        }

        private void AdvanceHostInvisibleBridge(InvisibleBridgeMaker bridge)
        {
            if (bridge == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, bridge);
            if (id <= 0) return;
            int prev = 0;
            invisibleBridgeGeneration.TryGetValue(id, out prev);
            int next = (prev + 1) % InvisibleBridgeGenMod;
            invisibleBridgeGeneration[id] = next;
            bridge.RegenerateBridge();
            EnvironmentState state;
            if (!environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = bridge.transform.position };
                environmentStates[id] = state;
            }
            state.kind = EnvironmentTrap;
            state.position = bridge.transform.position;
            state.switchDirection = EncodeInvisibleBridgeGeneration(next);
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " invisibleBridgeGen=" + next
                + " revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered, state.switchDirection);
        }

        private void PublishGungeonEggHatched(GungeonEggItem egg)
        {
            if (egg == null || !sessionStarted || IsClient) return;
            int id = EnvironmentId(EnvironmentTrap, egg);
            if (id <= 0) return;
            EnvironmentState state;
            if (!environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = egg.transform.position };
                environmentStates[id] = state;
            }
            if (state.terminalTrigger) return;
            state.terminalTrigger = true;
            state.kind = EnvironmentTrap;
            state.position = egg.transform.position;
            state.switchDirection = GungeonEggActionHatch;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            LogBoth("Environment publish id=" + id + " kind=" + EnvironmentTrap + " gungeonEggHatched revision=" + state.revision);
            PublishEnvironmentState(state, EnvironmentTriggered, GungeonEggActionHatch);
        }

        private static InvisibleBridgeMaker FindInvisibleBridge(int id, Vector2 position)
        {
            if (!EnsureExtraTrapLookupCache()) return null;
            return FindExtraTrapInCache(cachedInvisibleBridges, id, position, 4f, false);
        }

        private bool ApplyClientInvisibleBridge(InvisibleBridgeMaker bridge, int id, int gen)
        {
            if (bridge == null) return false;
            int curGen = 0;
            if (invisibleBridgeGeneration.TryGetValue(id, out curGen) && curGen == gen) return true;
            invisibleBridgeGeneration[id] = gen;
            bridge.RegenerateBridge();
            return true;
        }

        private static GungeonEggItem FindGungeonEgg(int id, Vector2 position)
        {
            if (!EnsureExtraTrapLookupCache()) return null;
            GungeonEggItem nearest = null;
            float best = 9f;
            for (int i = 0; i < cachedGungeonEggs.Count; i++)
            {
                GungeonEggItem egg = cachedGungeonEggs[i];
                if (egg == null || egg.transform == null || !egg.gameObject.activeInHierarchy) continue;
                if (EnvironmentId(EnvironmentTrap, egg) == id) return egg;
                if (egg.m_isBroken) continue;
                float sq = ((Vector2)egg.transform.position - position).sqrMagnitude;
                if (sq <= best) { best = sq; nearest = egg; }
            }
            return nearest;
        }

        private bool TryReplayGungeonEggHatch(GungeonEggItem egg)
        {
            if (egg == null) return false;
            if (egg.m_isBroken) return true;
            try
            {
                replayingTrap = true;
                egg.HatchToDragun();
                return true;
            }
            finally { replayingTrap = false; }
        }

        private static ForgeFlamePipeController FindFlamePipe(int id, Vector2 position, float lookupRefreshAt = float.NaN)
        {
            return FindFloorTrap(cachedFlamePipes, id, position, false, lookupRefreshAt);
        }

        private static bool TryBurstFlamePipe(ForgeFlamePipeController pipe)
        {
            if (pipe == null) return false;
            if (pipe.m_hasBurst) return true;
            pipe.m_hasBurst = true;
            pipe.StartCoroutine(pipe.HandleBurst());
            return true;
        }

        private static BrazierController FindBrazier(int id, Vector2 position, float lookupRefreshAt = float.NaN)
        {
            return FindFloorTrap(cachedBraziers, id, position, false, lookupRefreshAt);
        }

        private static bool ApplyBrazierFlip(BrazierController brazier, Vector2 dir, bool spawnGoop)
        {
            if (brazier == null) return false;
            if (brazier.m_flipped) return true;
            if (dir.sqrMagnitude <= 0.0001f) dir = Vector2.right;
            else dir.Normalize();
            brazier.m_flipped = true;
            brazier.m_cachedFlipVector = dir;
            brazier.m_flipTime = Time.realtimeSinceStartup;
            if (GameManager.HasInstance && GameManager.Instance.Dungeon != null)
            {
                RoomHandler room = GameManager.Instance.Dungeon.GetRoomFromPosition(brazier.transform.position.IntXY());
                if (room != null && room.IsRegistered(brazier)) room.DeregisterInteractable(brazier);
            }
            if (brazier.spriteAnimator != null && brazier.directionalAnimationInfo != null)
                brazier.spriteAnimator.Play(brazier.directionalAnimationInfo.GetAnimationForVector(dir));
            if (brazier.specRigidbody != null
                && GameManager.Options.ShaderQuality != GameOptions.GenericHighMedLowOption.LOW
                && GameManager.Options.ShaderQuality != GameOptions.GenericHighMedLowOption.VERY_LOW)
            {
                GlobalSparksDoer.DoRandomParticleBurst(UnityEngine.Random.Range(25, 40),
                    brazier.specRigidbody.UnitBottomLeft.ToVector3ZisY(),
                    brazier.specRigidbody.UnitTopRight.ToVector3ZisY(),
                    Vector3.up, 120f, 0.5f, null, null, null, GlobalSparksDoer.SparksType.EMBERS_SWIRLING);
            }
            if (spawnGoop && brazier.specRigidbody != null && brazier.goop != null)
            {
                Vector2 majorAxis = BraveUtility.GetMajorAxis(dir).normalized;
                Vector2 startPos = brazier.specRigidbody.UnitCenter + majorAxis;
                DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(brazier.goop).TimedAddGoopLine(
                    startPos, startPos + majorAxis * brazier.goopLength, brazier.goopWidth / 2f, brazier.goopTime);
                DeadlyDeadlyGoopManager.IgniteGoopsCircle(startPos, 1.5f);
            }
            return true;
        }

        private static bool ApplyBrazierBreak(BrazierController brazier)
        {
            if (brazier == null) return false;
            if (brazier.specRigidbody == null || !brazier.specRigidbody.enabled) return true;
            bool flipped = brazier.m_flipped;
            Vector2 cachedVec = brazier.m_cachedFlipVector;
            if (brazier.spriteAnimator != null)
            {
                string clip = flipped && brazier.directionalBreakAnims != null
                    ? brazier.directionalBreakAnims.GetAnimationForVector(cachedVec)
                    : brazier.BreakAnimName;
                if (!string.IsNullOrEmpty(clip)) brazier.spriteAnimator.Play(clip);
            }
            if (brazier.sprite != null)
            {
                brazier.sprite.IsPerpendicular = false;
                brazier.sprite.HeightOffGround = -1.25f;
                brazier.sprite.UpdateZDepth();
            }
            brazier.specRigidbody.enabled = false;
            RoomHandler room = brazier.transform.position.GetAbsoluteRoom();
            if (room != null && room.IsRegistered(brazier)) room.DeregisterInteractable(brazier);
            return true;
        }

        private static MineCartSwitch FindMineCartSwitch(int id, Vector2 position, float lookupRefreshAt = float.NaN)
        {
            return FindFloorTrap(cachedMineCartSwitches, id, position, false, lookupRefreshAt);
        }

        private static bool ApplyMineCartSwitchRoomState(MineCartSwitch sw, bool useAlternate)
        {
            if (sw == null) return false;
            RoomHandler room = sw.GetAbsoluteParentRoom();
            if (room == null) return false;
            List<PathMover> movers = room.GetComponentsInRoom<PathMover>();
            for (int i = 0; i < movers.Count; i++)
                if (movers[i] != null) movers[i].IsUsingAlternateTargets = useAlternate;
            return true;
        }

        private void PublishChestFuseState(Chest chest, byte status)
        {
            if (chest == null || !sessionStarted || IsClient || !IsChestFuseStatus(status)) return;
            if (IsNpcPersonalReward(chest)) return;
            int id = EnvironmentId(EnvironmentChest, chest);
            if (id <= 0 || IsChestCarrySourceTerminal(id)) return;
            EnvironmentState state;
            if (!environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentChest, position = chest.transform.position };
                environmentStates[id] = state;
            }
            if (state.lastStatus == status) return;
            if (!ShouldApplyChestFuseTransition(chest.IsBroken && status != EnvironmentChestFuseExploded,
                chest.IsOpen, state.lastStatus, status)) return;
            state.kind = EnvironmentChest;
            state.position = chest.transform.position;
            state.fuseChest = chest;
            // StartCoroutine has already consumed the first BraveTime.DeltaTime in TriggerCountdownTimer.
            if (status == EnvironmentChestFuseLit)
                state.fuseEndsAt = BraveTime.ScaledTimeSinceStartup - BraveTime.DeltaTime + ChestFuseDuration;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            if (status == EnvironmentChestFuseExploded) state.destroyed = true;
            else if (status == EnvironmentChestFuseKilled) state.fuseKillRepublishUntil = Time.unscaledTime + 3f;
            if (verboseLogs)
                LogBoth("Environment publish id=" + id + " kind=" + EnvironmentChest + " fuseStatus=" + status
                    + " revision=" + state.revision);
            PublishEnvironmentState(state, status);
        }

        private bool TryReplayChestFuse(int id, Vector2 position, byte status)
        {
            int resolvedAliasId = ResolveChestIdAlias(id);
            if (!IsChestFuseStatus(status) || IsChestCarrySourceTerminal(id)) return true;
            Chest chest = FindTruthChest(resolvedAliasId) ?? FindChestCarrySource(resolvedAliasId, position);
            if (chest == null)
            {
                foreach (Chest candidate in StaticReferenceManager.AllChests)
                {
                    if (candidate == null) continue;
                    int cid = EnvironmentId(EnvironmentChest, candidate);
                    if (cid == id || cid == resolvedAliasId)
                    {
                        chest = candidate;
                        break;
                    }
                }
            }
            if (chest == null) return false;
            if (status == EnvironmentChestFuseLit)
            {
                if (chest.IsBroken || chest.IsOpen || chest.pickedUp) return true;
                chest.m_hasBeenCheckedForFuses = true;
                if (chest.extantFuse != null) return true;
                lightingClientChest = environmentStates[id];
                lightingClientChest.fuseChest = chest;
                try { chest.TriggerCountdownTimer(); }
                finally { lightingClientChest = null; }
                AkSoundEngine.PostEvent("Play_OBJ_fuse_loop_01", chest.gameObject);
                return true;
            }
            if (status == EnvironmentChestFuseKilled)
            {
                chest.ForceKillFuse();
                AkSoundEngine.PostEvent("stop_obj_fuse_loop_01", chest.gameObject);
                return true;
            }
            if (chest.IsBroken) return true;
            chest.ForceKillFuse();
            try
            {
                replayingChestFuse = true;
                chest.ExplodeInSadness();
                return chest.IsBroken;
            }
            catch (Exception e) { LogBoth("Chest fuse explode replay failed: " + e.Message); return false; }
            finally { replayingChestFuse = false; }
        }

        private static bool TryStartCrushDoor(ForgeCrushDoorController door)
        {
            if (door == null) return false;
            if (door.m_isCrushing) return true;
            door.m_isCrushing = true;
            door.StartCoroutine(door.HandleCrush());
            return true;
        }

        // Host side: apply a client's environment damage/break/chest request
        // through the native path.  The postfix hooks then publish the new
        // authoritative HP or destroyed state to everyone, and the transaction
        // ACK tells the requesting client exactly which request was answered.
        private byte ApplyEnvironmentRequest(byte[] packet, int slot, uint txn, PeerHandle source)
        {
            int id = BitConverter.ToInt32(packet, 8);
            byte kind = packet[25];
            float damage = BitConverter.ToSingle(packet, 28);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            // Chained effects (an explosive barrel's blast damaging enemies)
            // arrive as unattributed native damage shortly after the request;
            // credit them to the player whose request caused the chain.
            environmentActorSlot = slot;
            environmentActorExpiresAt = Time.unscaledTime + 4f;
            if (packet[24] == EnvironmentFlipRequest)
                return ApplyEnvironmentFlipRequest(packet, id, slot, txn, source);
            if (kind == EnvironmentChest)
            {
                bool hasPaidKey = packet[6] != 0;
                int resolvedId;
                ChestRejectReason reason;
                if (IsChestCarrySourceTerminal(id))
                    return ReplyEnvironmentTerminalState(id, txn, source);
                byte answer = OpenChestForClient(id, position, hasPaidKey, slot, out resolvedId, out reason);
                EnvironmentState state;
                if ((answer == EnvironmentAckBusy || answer == EnvironmentAckTerminal)
                    && (reason == ChestRejectReason.None
                        || reason == ChestRejectReason.NotFound
                        || reason == ChestRejectReason.Terminal)
                    && environmentStates.TryGetValue(resolvedId > 0 ? resolvedId : id, out state)
                    && (state.destroyed || state.lastStatus == EnvironmentOpened || state.lastStatus == EnvironmentChestCarried))
                {
                    return ReplyEnvironmentTerminalState(resolvedId > 0 ? resolvedId : id, txn, source);
                }
                SendEnvironmentAck(source, answer, txn, id, 0f, (byte)reason, resolvedId);
                if (answer == EnvironmentAckApplied) environmentRequestsApplied++;
                return answer;
            }
            Component target = FindEnvironmentObject(id, kind, position, EnvironmentSourceHostRequest);
            if (target == null)
            {
                // The client keeps retrying until it hears an authoritative
                // answer or the 5s deadline expires.  An already-terminal
                // object must therefore answer immediately with its terminal
                // state instead of leaving the requester to time out.
                return ReplyEnvironmentTerminalState(id, txn, source);
            }
            float applied = 0f;
            try
            {
                if (kind == EnvironmentMajor)
                {
                    MajorBreakable major = (MajorBreakable)target;
                    if (IsExcludedMajorBreakable(major))
                    {
                        SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                        return EnvironmentAckUnknown;
                    }
                    if (major.IsDestroyed)
                    {
                        SendEnvironmentAck(source, EnvironmentAckTerminal, txn, id, 0f);
                        return EnvironmentAckTerminal;
                    }
                    float before = major.HitPoints;
                    Vector2 sourceDirection = new Vector2(BitConverter.ToSingle(packet, 32), BitConverter.ToSingle(packet, 36));
                    byte damageFlags = packet[27];
                    major.ApplyDamage(Mathf.Min(damage, 100000f), sourceDirection, (damageFlags & 1) != 0,
                        (damageFlags & 2) != 0, (damageFlags & 4) != 0);
                    applied = Mathf.Max(0f, before - major.HitPoints);
                }
                else if (kind == EnvironmentMinor)
                {
                    MinorBreakable minor = (MinorBreakable)target;
                    if (minor.IsBroken)
                    {
                        SendEnvironmentAck(source, EnvironmentAckTerminal, txn, id, 0f);
                        return EnvironmentAckTerminal;
                    }
                    minor.Break();
                    applied = 1f;
                }
                else if (kind == EnvironmentObject)
                {
                    ((BreakableObject)target).Break();
                    applied = 1f;
                }
                else
                {
                    SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                    return EnvironmentAckUnknown;
                }
            }
            catch (Exception e)
            {
                LogBoth("Environment request failed: " + e.Message);
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return EnvironmentAckUnknown;
            }
            environmentRequestsApplied++;
            SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, applied);
            return EnvironmentAckApplied;
        }

        // True when the apply path would answer this request without any native
        // work: an indexed object already in its terminal state, an id whose
        // floor ledger already says destroyed, or an id a recent lookup proved
        // missing.  Everything else (a live object, an id never looked up, a
        // chest, a table spawn) keeps the queued apply path.  All branches are
        // dictionary lookups or flag tests, so this is safe inside the pump.
        private bool EnvironmentRequestAnswersWithoutWork(int id, byte kind)
        {
            if (kind == EnvironmentChest) return IsChestCarrySourceTerminal(id);
            if (kind == EnvironmentTableSpawn) return false;
            Component indexed;
            if (environmentIndex.TryGetValue(id, out indexed))
            {
                MinorBreakable minor = indexed as MinorBreakable;
                if (minor != null) return minor.IsBroken;
                MajorBreakable major = indexed as MajorBreakable;
                if (major != null) return major.IsDestroyed;
                return false;
            }
            EnvironmentState state;
            if (environmentStates.TryGetValue(id, out state) && state.destroyed) return true;
            float missingUntil;
            if (environmentIndexMissingUntil.TryGetValue(id, out missingUntil)
                && Time.unscaledTime < missingUntil) { environmentNoWorkMissingCache++; return true; }
            return false;
        }

        // Host side: the requested object is not present locally.  If the
        // floor ledger says it reached a terminal state, replay that state so
        // the client's pending request is acknowledged and cleared at once,
        // instead of the client retrying until the 5s deadline.  An id that
        // was never registered here gets a precise "unknown" ACK: the client
        // can then fail the request visibly instead of retrying blindly.
        private byte ReplyEnvironmentTerminalState(int id, uint txn, PeerHandle source)
        {
            EnvironmentState state;
            if (environmentStates.TryGetValue(id, out state) && !state.destroyed)
            {
                if (state.lastStatus == EnvironmentOpened || state.lastStatus == EnvironmentChestCarried)
                {
                    PublishEnvironmentState(state, state.lastStatus);
                    SendEnvironmentAck(source, EnvironmentAckTerminal, txn, id, 0f);
                    return EnvironmentAckTerminal;
                }
                environmentUnknownReplies++;
                EnvironmentLogThrottled("unknown-reply", "Environment request for a non-terminal missing id=" + id);
                SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return EnvironmentAckUnknown;
            }
            if (state != null)
            {
                environmentTerminalReplies++;
                PublishEnvironmentState(state, EnvironmentBroken);
                SendEnvironmentAck(source, EnvironmentAckTerminal, txn, id, 0f);
                return EnvironmentAckTerminal;
            }
            // 第 26 轮：**索引显示这具对象在本机已碎/已销毁，但终态台账里没有它** —— 这正是
            // `EnvironmentRequestAnswersWithoutWork` 判"无需干活"的那条分支（indexed && IsBroken）。
            // 旧行为落到下面那个 `state == null` 分支回 **Unknown**，请求方 `HandleEnvironmentAck`
            // 收到 Unknown 会立刻停掉重试（`:1735`）⇒ **本端这具永不收敛**（environment 档稳定红的根因，
            // 实测 A 端 `Environment request for an unregistered id=561098486`）。这里补上终态：
            // 用索引里那具对象的当前状态建一条台账并 `PublishEnvironmentState(Broken)` —— 结论与
            // "台账里已有 destroyed 记录"完全一致（Terminal + 广播），请求方据此按既有重放路径把本端
            // 那具也碎掉。**不减任何断言、不放松任何门**：只是把"已知已碎"这件事如实告知请求方。
            Component indexedBroken;
            if (environmentIndex.TryGetValue(id, out indexedBroken) && EnvironmentIndexedTerminal(indexedBroken))
            {
                EnvironmentState synthesized = new EnvironmentState();
                synthesized.id = id;
                synthesized.kind = indexedBroken is MajorBreakable ? EnvironmentMajor : EnvironmentMinor;
                synthesized.position = indexedBroken != null ? (Vector2)indexedBroken.transform.position : Vector2.zero;
                synthesized.destroyed = true;
                synthesized.lastStatus = EnvironmentBroken;
                synthesized.revision = 1;
                environmentStates[id] = synthesized;
                environmentTerminalReplies++;
                EnvironmentLogThrottled("synthesized-terminal", "Environment synthesized terminal id=" + id
                    + " kind=" + synthesized.kind + " txn=" + txn + " revision=" + synthesized.revision);
                PublishEnvironmentState(synthesized, EnvironmentBroken);
                SendEnvironmentAck(source, EnvironmentAckTerminal, txn, id, 0f);
                return EnvironmentAckTerminal;
            }
            // 第 26 轮（裁定 #15 的**保守选项 C**，不改任何权威解析语义、不改协议）：
            // 走到这里 = 主机**当前这一帧**既没有终态台账、也没在索引里找到这具对象
            // （`FindEnvironmentObject` 落空，实测 `ENV-MISS ... listLive=238 nearest=none`）。
            // 旧行为回 **Unknown** ⇒ 请求方 `HandleEnvironmentAck` **立刻停掉重试**（`:1735`），
            // 于是"主机晚一帧才把该 id 编进列表"这种**瞬态**也会被当成永久失败 ⇒ 本端永不收敛。
            // 选项 C：改回 **Busy** ⇒ 请求方按既有重试语义在 5s 截止前继续重发（`:1760` 起），
            // 给主机侧列表重建/索引补齐一个窗口；截止前仍解析不出来才按原路径过期失败（终态后果相同）。
            // **这不是放松门**：不猜"哪一具"是对的（那是选项 A/B 的判定，仍需用户裁定），
            // 只是不把"暂时找不到"当成"永久不存在"。诊断计数器 `environmentResolveBusyReplies`
            // 与既有 `environmentUnknownReplies` 分开记，便于对比重试是否真救回。
            environmentResolveBusyReplies++;
            EnvironmentLogThrottled("resolve-busy", "Environment request for an id not resolvable this frame=" + id);
            SendEnvironmentAck(source, EnvironmentAckBusy, txn, id, 0f);
            return EnvironmentAckBusy;
        }

        // 第 26 轮：与 `EnvironmentRequestAnswersWithoutWork` 的 (a) 分支同义 —— 索引里这具对象在本机已是终态
        // （Minor 已碎 / Major 已销毁）。用于把"索引已知终态但无台账"的请求补成真实的 Terminal+广播。
        private static bool EnvironmentIndexedTerminal(Component indexed)
        {
            if (indexed == null) return false;
            MinorBreakable minor = indexed as MinorBreakable;
            if (minor != null) return minor.IsBroken;
            MajorBreakable major = indexed as MajorBreakable;
            if (major != null) return major.IsDestroyed;
            return false;
        }

        private bool IsDrillInProgress(Chest chest)
        {
            if (chest == null) return false;
            foreach (DrillTransitionContext ctx in drillHostRooms.Values)
            {
                if (ctx != null && ctx.Chest == chest && !ctx.Completed) return true;
            }
            return false;
        }

        private static bool HasVisibleLockAnimator(Chest chest)
        {
            return chest != null && chest.LockAnimator != null
                && chest.LockAnimator.renderer != null && chest.LockAnimator.renderer.enabled;
        }

        private int ResolveChestIdAlias(int id)
        {
            int lookupId = id;
            int hops = 0;
            int aliased;
            while (hops < 4 && chestIdAliases.TryGetValue(lookupId, out aliased) && aliased > 0 && aliased != lookupId)
            {
                lookupId = aliased;
                hops++;
            }
            return lookupId;
        }

        private Chest ResolveAuthoritativeChest(int id, Vector2 position, out int resolvedId, out ChestRejectReason reason)
        {
            resolvedId = id;
            reason = ChestRejectReason.None;
            int lookupId = ResolveChestIdAlias(id);
            resolvedId = lookupId;

            // L0: BossRewardChest instance + TruthChest
            EnvironmentState envState;
            if (environmentStates.TryGetValue(lookupId, out envState)
                && envState.bossRewardChestInstance != null)
            {
                return envState.bossRewardChestInstance;
            }
            Chest truth = FindTruthChest(lookupId);
            if (truth != null) return truth;

            // L1: Index loop over StaticReferenceManager.AllChests matching exact ID
            if (StaticReferenceManager.AllChests != null)
            {
                Chest bestL1 = null;
                float bestL1Sqr = float.MaxValue;
                for (int i = 0; i < StaticReferenceManager.AllChests.Count; i++)
                {
                    Chest c = StaticReferenceManager.AllChests[i];
                    if (c == null || c.gameObject == null) continue;
                    if (EnvironmentId(EnvironmentChest, c) != lookupId) continue;
                    float sqr = ((Vector2)c.transform.position - position).sqrMagnitude;
                    if (bestL1 == null || sqr < bestL1Sqr)
                    {
                        bestL1 = c;
                        bestL1Sqr = sqr;
                    }
                }
                if (bestL1 != null) return bestL1;

                // L2: Same-room unique-neighbor fallback within <= 1.5f (sqr <= 2.25f)
                RoomHandler reqRoom = position.GetAbsoluteRoom();
                Chest uniqueNeighbor = null;
                int neighborCount = 0;
                for (int i = 0; i < StaticReferenceManager.AllChests.Count; i++)
                {
                    Chest c = StaticReferenceManager.AllChests[i];
                    if (c == null || c.gameObject == null) continue;
                    if (reqRoom != null && c.transform.position.GetAbsoluteRoom() != reqRoom) continue;
                    float sqr = ((Vector2)c.transform.position - position).sqrMagnitude;
                    if (sqr <= 2.25f)
                    {
                        uniqueNeighbor = c;
                        neighborCount++;
                        if (neighborCount > 1) break;
                    }
                }
                if (neighborCount == 1 && uniqueNeighbor != null)
                {
                    int actualId = EnvironmentId(EnvironmentChest, uniqueNeighbor);
                    if (actualId > 0)
                    {
                        resolvedId = actualId;
                        chestIdAliases[id] = actualId;
                        if (lookupId != id) chestIdAliases[lookupId] = actualId;
                    }
                    LogChestDiagThrottled("l2", "[chest-diag][host] L2 unique-neighbor id=" + id
                        + " -> resolvedId=" + resolvedId + " pos=" + position);
                    return uniqueNeighbor;
                }
                if (neighborCount > 1)
                {
                    reason = ChestRejectReason.Busy;
                    LogChestDiagThrottled("l2-ambig", "[chest-diag][host] L2 ambiguous neighbors=" + neighborCount
                        + " id=" + id + " pos=" + position);
                    return null;
                }
            }

            // L3: Sleeping / Mirror chest wake via FindChestCarrySource
            Chest sleeping = FindChestCarrySource(lookupId, position);
            if (sleeping != null)
            {
                int actualId = EnvironmentId(EnvironmentChest, sleeping);
                if (actualId > 0) resolvedId = actualId;
                return sleeping;
            }
            reason = ChestRejectReason.NotFound;
            return null;
        }

        private byte OpenChestForClient(int id, Vector2 position, bool hasPaidKey, int slot,
            out int resolvedId, out ChestRejectReason reason)
        {
            Chest chest = ResolveAuthoritativeChest(id, position, out resolvedId, out reason);
            if (chest == null)
            {
                LogChestDiagThrottled("missing", "[chest-diag][host] reject id=" + id
                    + " reason=" + reason + " pos=" + position);
                return EnvironmentAckBusy;
            }
            int instId = chest.GetInstanceID();
            if (!hostOpeningChestInstances.Add(instId))
            {
                reason = ChestRejectReason.Busy;
                LogChestDiagThrottled("busy", "[chest-diag][host] reject id=" + resolvedId + " reason=Busy");
                return EnvironmentAckBusy;
            }
            try
            {
                if (chest.TemporarilyUnopenable)
                {
                    reason = ChestRejectReason.TemporarilyUnopenable;
                    LogChestDiagThrottled("temp-unopen", "[chest-diag][host] reject id=" + resolvedId + " reason=TemporarilyUnopenable");
                    return EnvironmentAckTerminal;
                }
                if (IsDrillInProgress(chest))
                {
                    reason = ChestRejectReason.DrillInProgress;
                    LogChestDiagThrottled("drill", "[chest-diag][host] reject id=" + resolvedId + " reason=DrillInProgress");
                    return EnvironmentAckTerminal;
                }
                if (chest.pickedUp || chest.IsOpen || chest.IsBroken)
                {
                    reason = ChestRejectReason.Terminal;
                    LogChestDiagThrottled("term", "[chest-diag][host] reject id=" + resolvedId + " reason=Terminal");
                    return EnvironmentAckTerminal;
                }
                if (chest.IsSealed)
                {
                    reason = ChestRejectReason.Sealed;
                    LogChestDiagThrottled("sealed", "[chest-diag][host] reject id=" + resolvedId + " reason=Sealed");
                    return EnvironmentAckTerminal;
                }
                if (chest.IsLockBroken)
                {
                    reason = ChestRejectReason.LockBroken;
                    LogChestDiagThrottled("lockbroken", "[chest-diag][host] reject id=" + resolvedId + " reason=LockBroken");
                    return EnvironmentAckTerminal;
                }
                if (chest.IsLocked && !hasPaidKey && HasVisibleLockAnimator(chest))
                {
                    reason = ChestRejectReason.KeyRequired;
                    LogChestDiagThrottled("keyreq", "[chest-diag][host] reject id=" + resolvedId + " reason=KeyRequired");
                    return EnvironmentAckTerminal;
                }
                GameManager gm = GameManager.Instance;
                PlayerController opener = gm != null ? gm.PrimaryPlayer : null;
                if (opener == null)
                {
                    reason = ChestRejectReason.Busy;
                    return EnvironmentAckUnknown;
                }
                if (!CompatCustomChestAdapters.AllowsClientOpen(chest, opener))
                {
                    reason = ChestRejectReason.CustomBlocked;
                    LogChestDiagThrottled("custom", "[chest-diag][host] reject id=" + resolvedId + " reason=CustomBlocked");
                    return EnvironmentAckTerminal;
                }
                // The old wire bit expresses intent, not proof of a debit.
                SharedKeyTxOutcome hold = new SharedKeyTxOutcome();
                if (chest.IsLocked && chest.ChestIdentifier != Chest.SpecialChestIdentifier.RAT
                    && HasVisibleLockAnimator(chest))
                {
                    Vector2 at;
                    if (!TryCoopPosition(slot, out at) || (at - (Vector2)chest.transform.position).sqrMagnitude > 36f
                        || !ReserveSharedKeys(slot, SharedKeyTarget(SharedKeyCategory.Chest, resolvedId),
                            1, SharedKeyCategory.Chest, true, out hold))
                    {
                        reason = ChestRejectReason.KeyRequired;
                        return EnvironmentAckTerminal;
                    }
                }
                try
                {
                    if (chest.IsLocked) chest.Unlock();
                    PrepareRatChestBeforeClientOpen(chest);
                    chest.Open(opener);
                }
                finally
                {
                    // Charge the actual unlock once even if a native Open callback throws.
                    SettleSharedKeys(hold, chest != null && !chest.IsLocked);
                }
                if (!chest.pickedUp && !chest.IsOpen && !chest.IsGlitched && !ChestBecameMimic(chest))
                {
                    reason = ChestRejectReason.Terminal;
                    LogChestDiagThrottled("open-noop", "[chest-diag][host] open-noop id=" + resolvedId + " reason=Terminal");
                    return EnvironmentAckTerminal;
                }
                if (chest.IsGlitched)
                {
                    EnvironmentState glitchState;
                    if (!environmentStates.TryGetValue(resolvedId, out glitchState))
                    {
                        glitchState = new EnvironmentState { id = resolvedId, kind = EnvironmentChest, position = chest.transform.position };
                        environmentStates[resolvedId] = glitchState;
                    }
                    glitchState.lastStatus = EnvironmentOpened;
                    glitchState.revision++;
                    if (glitchState.revision == 0) glitchState.revision = 1;
                }
                reason = ChestRejectReason.None;
                LogBoth("Chest opened for remote participant id=" + resolvedId + (resolvedId != id ? " (alias of " + id + ")" : ""));
                return EnvironmentAckApplied;
            }
            catch (Exception e)
            {
                reason = ChestRejectReason.Busy;
                LogBoth("Chest request failed: " + e.Message);
                return EnvironmentAckUnknown;
            }
            finally
            {
                hostOpeningChestInstances.Remove(instId);
            }
        }

        private static IEnumerable<CodeInstruction> RatChestInteractTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo hasPickup = AccessTools.Method(typeof(PlayerController), "HasPickupID", new Type[] { typeof(int) });
            MethodInfo replace = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ShouldReplaceWholeRatChest");
            foreach (CodeInstruction instruction in instructions)
            {
                if (hasPickup != null && replace != null && instruction.Calls(hasPickup))
                {
                    // Supply the actual chest as well as the queried player and ID.
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replace;
                }
                yield return instruction;
            }
        }

        private static bool ShouldReplaceWholeRatChest(PlayerController player, int pickupId, Chest chest)
        {
            if (pickupId > 0 && Instance != null && Instance.sessionStarted && !Instance.IsClient
                && !Instance.replayingEnvironment && FixedRatChestPiece(chest) == pickupId
                && NpcPersonalSource(chest) == null)
                return false;
            return player.HasPickupID(pickupId);
        }

        private static void PrepareRatChestBeforeClientOpen(Chest chest)
        {
            if (chest == null || chest.ChestIdentifier != Chest.SpecialChestIdentifier.RAT
                || chest.forceContentIds == null || chest.forceContentIds.Count != 1
                || !GameManager.HasInstance || GameManager.Instance == null
                || GameManager.Instance.AllPlayers == null || GameManager.Instance.RewardManager == null)
            {
                return;
            }
            PlayerController[] players = GameManager.Instance.AllPlayers;
            for (int i = 0; i < players.Length; i++)
            {
                PlayerController p = players[i];
                if (p != null && ShouldReplaceWholeRatChest(p, chest.forceContentIds[0], chest))
                {
                    chest.forceContentIds.Clear();
                    chest.ChestType = SelectRatChestDuplicateTable(chest.lootTable);
                    break;
                }
            }
        }

        private static Chest.GeneralChestType SelectRatChestDuplicateTable(LootData loot)
        {
            bool weapon = UnityEngine.Random.value < 0.5f;
            RewardManager rewards = GameManager.Instance.RewardManager;
            loot.lootTable = weapon ? rewards.GunsLootTable : rewards.ItemsLootTable;
            return weapon ? Chest.GeneralChestType.WEAPON : Chest.GeneralChestType.ITEM;
        }

        private static int FixedRatChestPiece(Chest chest)
        {
            if (chest == null || chest.ChestIdentifier != Chest.SpecialChestIdentifier.RAT
                || chest.IsRainbowChest || chest.IsGlitched
                || chest.forceContentIds == null || chest.forceContentIds.Count != 1) return 0;
            int pieceId = chest.forceContentIds[0];
            return PersonalLootDedupRules.IsRatChestExactCopyItem(pieceId) ? pieceId : 0;
        }

        private static bool ChestBecameMimic(Chest chest)
        {
            return chest == null || chest.IsMimic;
        }

        public static Exception ChestSharedKeyFinalizer(Chest __instance, SharedKeyTxOutcome __state, Exception __exception)
        {
            if (Instance != null && __state.Phase == SharedKeyPhase.Reserved)
                Instance.SettleSharedKeys(__state, __instance != null && !__instance.IsLocked);
            return __exception;
        }

        public static bool ChestKeyInteractPrefix(Chest __instance, PlayerController __0, out SharedKeyTxOutcome __state)
        {
            __state = new SharedKeyTxOutcome();
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.replayingEnvironment
                || __instance == null || NpcPersonalSource(__instance) != null) return true;
            if (!plugin.IsClient)
            {
                if (!plugin.SharedKeysActive || !__instance.IsLocked || __instance.IsLockBroken || __instance.IsSealed
                    || __instance.ChestIdentifier == Chest.SpecialChestIdentifier.RAT
                    || !HasVisibleLockAnimator(__instance)) return true;
                if (__0 == null || !GameManager.HasInstance || __0 != GameManager.Instance.PrimaryPlayer
                    || __instance.pickedUp || __instance.IsOpen || __instance.IsBroken || __instance.TemporarilyUnopenable)
                    return false;
                if (__0.carriedConsumables.KeyBullets <= 0 && !__0.carriedConsumables.InfiniteKeys)
                    return true; // Preserve the no-key animation.
                return plugin.ReserveSharedKeys(0, SharedKeyTarget(SharedKeyCategory.Chest,
                    EnvironmentId(EnvironmentChest, __instance)), 1, SharedKeyCategory.Chest, true, out __state);
            }
            if (__instance.TemporarilyUnopenable)
            {
                plugin.LogChestDiagThrottled("client-temp", "[chest-diag][client] blocked TemporarilyUnopenable");
                return false;
            }
            int id = EnvironmentId(EnvironmentChest, __instance);
            if (plugin.IsChestCarrySourceTerminal(id))
            {
                plugin.LogChestDiagThrottled("client-term", "[chest-diag][client] blocked terminal id=" + id);
                return false;
            }
            foreach (ChestKeyEscrow escrow in plugin.chestKeyEscrows.Values)
            {
                if (escrow.id == id)
                {
                    plugin.LogChestDiagThrottled("client-escrow", "[chest-diag][client] blocked escrow-in-flight id=" + id);
                    return false;
                }
            }
            if (!__instance.IsLocked || __instance.IsSealed || __instance.IsLockBroken) return true;
            if (__instance.pickedUp || __instance.IsOpen || __instance.IsBroken || !DrillChestInteractPrefix(__instance))
            {
                plugin.LogChestDiagThrottled("client-state", "[chest-diag][client] blocked state/drill id=" + id);
                return false;
            }
            if (!CompatCustomChestAdapters.AllowsClientOpen(__instance, __0))
            {
                plugin.LogChestDiagThrottled("client-custom", "[chest-diag][client] blocked custom-adapter id=" + id);
                return false;
            }

            PlayerConsumables payer = __0.carriedConsumables;
            bool ratKey = __instance.ChestIdentifier == Chest.SpecialChestIdentifier.RAT;
            bool phantomLock = false;
            if (ratKey)
            {
                if (payer.ResourcefulRatKeys <= 0) return true;
            }
            else if (!HasVisibleLockAnimator(__instance))
            {
                // PhantomLock: locked chest without visible LockAnimator; never return true to vanilla Unlock(),
                // route to host with hasPaidKey=false for authoritative adjudication.
                phantomLock = true;
            }
            else if (!payer.InfiniteKeys && payer.KeyBullets <= 0)
            {
                return true;
            }

            if (id <= 0 || !plugin.ChestRequestConnectionReady
                || plugin.pendingEnvironmentSends.Count >= PendingEnvironmentSendsCapacity)
            {
                plugin.LogChestDiagThrottled("client-conn", "[chest-diag][client] blocked id=" + id
                    + " connReady=" + plugin.ChestRequestConnectionReady
                    + " queue=" + plugin.pendingEnvironmentSends.Count);
                return false;
            }
            Vector2 position = __instance.transform.position;
            if (!IsFinite(position.x) || !IsFinite(position.y)) return false;
            uint txn = plugin.ResolveEnvironmentTransaction();
            byte[] pkt = plugin.BuildEnvironmentRequestPacket(id, EnvironmentChest, 1f, position, txn);
            bool hasPaidKey = !phantomLock;
            pkt[6] = hasPaidKey ? (byte)1 : (byte)0;
            plugin.pendingEnvironmentSends.Add(pkt);
            plugin.environmentSendsPaced++;
            if (hasPaidKey)
            {
                // For ordinary keys retain only the in-flight request marker.
                plugin.chestKeyEscrows.Add(txn, new ChestKeyEscrow { id = id, payer = ratKey ? payer : null,
                    ratKey = ratKey, queuedAt = Time.unscaledTime });
                if (ratKey) payer.ResourcefulRatKeys--;
            }
            return false;
        }

        private void SettleChestKey(uint txn, byte status)
        {
            ChestKeyEscrow escrow;
            if (!chestKeyEscrows.TryGetValue(txn, out escrow)) return;
            chestKeyEscrows.Remove(txn);
            if (!settledChestKeyTxnTombstones.Add(txn)) return;
            if (status != EnvironmentAckApplied) escrow.Refund();
            else if (!escrow.ratKey) GameStatsManager.Instance.RegisterStatChange(TrackedStats.CHESTS_UNLOCKED_WITH_KEY_BULLETS, 1f);
        }

        private bool ChestRequestConnectionReady
        {
            get { return sessionStarted && TransportReady && HasManualPeer && link == LinkState.Connected && mySlot != 0; }
        }

        private bool HasChestKeyEscrow(uint txn)
        {
            return chestKeyEscrows.ContainsKey(txn);
        }

        private bool TrySendQueuedEnvironmentRequest(byte[] packet)
        {
            if (packet[25] == EnvironmentChest && HasChestKeyEscrow(BitConverter.ToUInt32(packet, 12)))
            {
                SendResult result = TrySendWorldPacketToPeer(packet, manualPeer);
                return result == SendResult.Sent || result == SendResult.BufferConsumed;
            }
            SendWorldPacket(packet, manualPeer);
            return true;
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

        public static bool ChestOpenPrefix(Chest __instance, PlayerController __0 = null)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return true;
            NpcPersonalRewardSource personalSource = NpcPersonalSource(__instance);
            if (personalSource != null)
            {
                if (personalSource.variantApplying && !plugin.IsClient) return true;
                if (personalSource.variantRequest != 0) return false;
                if (personalSource.player != __0 || !plugin.CanUseLocalNpc(__0)) return false;
                if (plugin.IsClient && __instance.IsGlitched)
                {
                    plugin.RequestNpcPersonalVariant(__instance, null, true);
                    return false;
                }
                return true;
            }
            if (plugin.IsChestCarrySourceTerminal(EnvironmentId(EnvironmentChest, __instance))) return false;
            if (plugin.replayingEnvironment) return true;
            if (!plugin.IsClient)
            {
                // OpenChestForClient also passes PrimaryPlayer. Never let that proxy
                // replace the shared source. Remember the ID before native Open consumes it.
                int pieceId = FixedRatChestPiece(__instance);
                if (pieceId != 0) plugin.pendingRatChests[__instance] = pieceId;
                plugin.UpdateCoopChestMode();
                int id = EnvironmentId(EnvironmentChest, __instance);
                EnvironmentState state;
                if (!plugin.environmentStates.TryGetValue(id, out state))
                {
                    state = new EnvironmentState { id = id, kind = EnvironmentChest, position = __instance.transform.position };
                    plugin.environmentStates[id] = state;
                }
                state.chestRevival = plugin.coopChestMode && !__instance.IsGlitched
                    && __instance.ChestIdentifier == Chest.SpecialChestIdentifier.NORMAL;
                return true;
            }
            if (__instance.TemporarilyUnopenable)
            {
                plugin.LogChestDiagThrottled("open-temp", "[chest-diag][client] ChestOpenPrefix blocked TemporarilyUnopenable");
                return false;
            }
            int clientOpenId = EnvironmentId(EnvironmentChest, __instance);
            float openUntil;
            if (plugin.pendingUnlockedChestOpens.TryGetValue(clientOpenId, out openUntil)
                && Time.unscaledTime < openUntil)
                return false;
            if (!CompatCustomChestAdapters.AllowsClientOpen(__instance, __0)) return false;
            if (clientOpenId <= 0 || !plugin.ChestRequestConnectionReady
                || plugin.pendingEnvironmentSends.Count >= PendingEnvironmentSendsCapacity)
                return false;
            plugin.pendingUnlockedChestOpens[clientOpenId] = Time.unscaledTime + 1.5f;
            plugin.SendEnvironmentRequest(__instance, EnvironmentChest, 1f);
            return false;
        }

        public static void ChestOpenPostfix(Chest __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted
                || __instance == null || !__instance.IsOpen) return;
            if (IsNpcPersonalReward(__instance)) return;
            int id = EnvironmentId(EnvironmentChest, __instance);
            if (id <= 0 || plugin.IsChestCarrySourceTerminal(id)) return;
            EnvironmentState state;
            if (!plugin.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentChest,
                    position = __instance.transform.position };
                plugin.environmentStates[id] = state;
            }
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            state.coopChest = __instance.overrideOpenAnimName == "coop_chest_open";
            state.truthChest = __instance.IsTruthChest;
            plugin.PublishEnvironmentState(state, EnvironmentOpened);
            plugin.NotifyCustomChestOpenChanged(id, true);
            plugin.NotifyCompatChestReconnectOpenChanged(id, true);
        }

        private bool TryReplayChestMimicTransformed(int id, Vector2 position)
        {
            if (completedMimicChestSources.Contains(id)) return true;
            if (IsChestCarrySourceTerminal(id)) return true;
            Chest chest = FindTruthChest(id) ?? FindChestCarrySource(id, position);
            if (chest == null) return false;
            try
            {
                if (chest.specRigidbody != null && chest.specRigidbody.PrimaryPixelCollider != null
                    && GameManager.HasInstance && GameManager.Instance != null
                    && GameManager.Instance.Dungeon != null && GameManager.Instance.Dungeon.data != null)
                {
                    IntVector2 bl = chest.specRigidbody.UnitBottomLeft.ToIntVector2(VectorConversions.Floor);
                    IntVector2 tr = chest.specRigidbody.UnitTopRight.ToIntVector2(VectorConversions.Floor);
                    for (int x = bl.x; x <= tr.x; x++)
                        for (int y = bl.y; y <= tr.y; y++)
                            if (GameManager.Instance.Dungeon.data.CheckInBoundsAndValid(x, y))
                                GameManager.Instance.Dungeon.data[x, y].isOccupied = false;
                }
            }
            catch (Exception) { }
            try
            {
                chest.pickedUp = true;
                RoomHandler room = chest.transform.position.GetAbsoluteRoom();
                if (room != null && room.IsRegistered(chest)) room.DeregisterInteractable(chest);
                chest.DeregisterChestOnMinimap();
                UnityEngine.Object.Destroy(chest.gameObject);
                completedMimicChestSources.Add(id);
            }
            catch (Exception) { return false; }
            return true;
        }

        private RewardPedestal FindNativeRewardPedestal(int id)
        {
            if (id <= 0) return null;
            RewardPedestal[] all = UnityEngine.Object.FindObjectsOfType<RewardPedestal>();
            RewardPedestal found = null;
            for (int i = 0; i < all.Length; i++)
            {
                RewardPedestal candidate = all[i];
                if (candidate == null || candidate.pickedUp || IsNpcPersonalReward(candidate)
                    || IsReplicaOrConvertedPedestal(candidate)) continue;
                if (EnvironmentId(EnvironmentPedestal, candidate) != id) continue;
                if (found != null) return null;
                found = candidate;
            }
            return found;
        }

        private bool TryReplayPedestalMimicTransformed(int id, Vector2 position)
        {
            if (completedMimicPedestalSources.Contains(id)) return true;
            RewardPedestal pedestal = FindNativeRewardPedestal(id);
            if (pedestal == null) return false;
            try
            {
                if (pedestal.specRigidbody != null && pedestal.specRigidbody.PrimaryPixelCollider != null
                    && GameManager.HasInstance && GameManager.Instance != null
                    && GameManager.Instance.Dungeon != null && GameManager.Instance.Dungeon.data != null)
                {
                    IntVector2 bl = pedestal.specRigidbody.UnitBottomLeft.ToIntVector2(VectorConversions.Floor);
                    IntVector2 tr = pedestal.specRigidbody.UnitTopRight.ToIntVector2(VectorConversions.Floor);
                    for (int x = bl.x; x <= tr.x; x++)
                        for (int y = bl.y; y <= tr.y; y++)
                            if (GameManager.Instance.Dungeon.data.CheckInBoundsAndValid(x, y))
                                GameManager.Instance.Dungeon.data[x, y].isOccupied = false;
                }
            }
            catch (Exception) { }
            try
            {
                pedestal.pickedUp = true;
                RoomHandler room = pedestal.transform.position.GetAbsoluteRoom();
                if (room != null && room.IsRegistered(pedestal)) room.DeregisterInteractable(pedestal);
                UnityEngine.Object.Destroy(pedestal.gameObject);
                completedMimicPedestalSources.Add(id);
            }
            catch (Exception) { return false; }
            return true;
        }

        private bool TryReplayChestOpen(int id, Vector2 position)
        {
            if (IsChestCarrySourceTerminal(id)) return true;
            int resolvedId;
            ChestRejectReason unusedReason;
            Chest chest = ResolveAuthoritativeChest(id, position, out resolvedId, out unusedReason);
            if (chest == null) return false;
            if (chest.IsTruthChest)
            {
                if (chest.IsBroken) return true;
                ApplyTruthChestUnseal(chest);
            }
            if (chest.pickedUp && chest.IsOpen) return true;
            EnvironmentState chestState;
            environmentStates.TryGetValue(id, out chestState);
            if (chestState == null && resolvedId > 0 && resolvedId != id)
                environmentStates.TryGetValue(resolvedId, out chestState);
            bool isCoopChest = chestState != null && chestState.coopChest;
            bool isChestRevival = chestState != null && chestState.chestRevival;
            if (ChangeCoopChest(chest, isCoopChest).routine != null) return false;
            // Visual-only replay.  The authoritative loot arrives through the
            // host's personal-reward path; running the native Open here would
            // roll the client's own DetermineContents, duplicate (destroyed)
            // ground loot and diverge on gamble-chest results and mimic
            // transformations, all of which the host already decides.
            try
            {
                if (chest.ChestIdentifier == Chest.SpecialChestIdentifier.SECRET_RAINBOW)
                    chest.RevealSecretRainbow();
                chest.pickedUp = true;
                chest.IsOpen = true;
                ClearReplayChestLock(chest);
                RoomHandler room = chest.transform.position.GetAbsoluteRoom();
                if (room != null && room.IsRegistered(chest)) room.DeregisterInteractable(chest);
                MajorBreakable major = chest.GetComponent<MajorBreakable>();
                if (major != null) major.usesTemporaryZeroHitPointsState = false;
                string anim = chest.overrideOpenAnimName;
                if (string.IsNullOrEmpty(anim)) anim = chest.openAnimName;
                string customOpenAnim;
                if (!isCoopChest
                    && (TryApplyCustomChestOpenVisual(id, chest, out customOpenAnim)
                        || (resolvedId > 0 && resolvedId != id && TryApplyCustomChestOpenVisual(resolvedId, chest, out customOpenAnim))))
                    anim = customOpenAnim;
                if (!string.IsNullOrEmpty(anim) && chest.spriteAnimator != null)
                    chest.spriteAnimator.Play(anim);
                if (isChestRevival) chest.StartCoroutine(RunChestExchange(chest, true));
                else AkSoundEngine.PostEvent("play_obj_chest_open_01", chest.gameObject);
                if (chest.ChestIdentifier == Chest.SpecialChestIdentifier.RAT)
                    foreach (tk2dSpriteAnimator subAnimator in chest.SubAnimators)
                        subAnimator.Play();
                return chest.IsOpen;
            }
            catch (Exception e) { LogBoth("Chest replay failed: " + e.Message); return false; }
        }

        private static void ClearReplayChestLock(Chest chest)
        {
            if (chest == null) return;
            if (chest.IsLocked) chest.IsLocked = false;
            if (chest.LockAnimator != null) chest.LockAnimator.PlayAndDestroyObject(chest.LockOpenAnim);
        }

        private bool TryReplayMajorHitPoints(int id, Vector2 position, float hitPoints, Component target = null)
        {
            if (target == null) target = FindEnvironmentObject(id, EnvironmentMajor, position, EnvironmentSourceState);
            if (target == null) return false;
            MajorBreakable major = (MajorBreakable)target;
            if (BossRewardChestSpawning(major.GetComponent<Chest>())) return false;
            if (major.IsDestroyed) return true;
            float delta = major.HitPoints - hitPoints;
            if (delta <= 0f) return true;
            try
            {
                replayingEnvironment = true;
                major.ApplyDamage(delta, Vector2.zero, false, false, true);
                return major.IsDestroyed || major.HitPoints <= hitPoints;
            }
            catch (Exception e) { LogBoth("Major HP replay failed: " + e.Message); return false; }
            finally { replayingEnvironment = false; }
        }

        public static bool BreakableObjectPrefix(BreakableObject __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.replayingEnvironment) return true;
            plugin.SendEnvironmentRequest(__instance, EnvironmentObject, 100000f);
            return false;
        }

        // Client -> host request.  Damage carries the requested amount; the
        // break styles send an unbreakable amount so the host's native path
        // destroys the object in one step.
        private void SendEnvironmentRequest(Component component, byte kind, float damage,
            Vector2 sourceDirection = default(Vector2), bool isSourceEnemy = false, bool isExplosion = false,
            bool forceDamageOverride = false)
        {
            if (component == null || !TransportReady || !HasManualPeer) return;
            int id = EnvironmentId(kind, component);
            if (id <= 0) return;
            Vector2 position = component.transform.position;
            if (!IsFinite(position.x) || !IsFinite(position.y)
                || float.IsNaN(damage) || float.IsInfinity(damage)) return;
            uint txn = ResolveEnvironmentTransaction();
            byte[] packet = BuildEnvironmentRequestPacket(id, kind, damage, position, txn, sourceDirection,
                isSourceEnemy, isExplosion, forceDamageOverride);
            DispatchEnvironmentRequest(packet, id, txn);
        }

        // The flip transaction: the same packet shape, the same retry/ACK machinery and the same
        // pacing as the damage/break requests, so a lost datagram is retried until the host answers for
        // this transaction or the deadline expires - a flip the client's own world decided is a real
        // action and cannot be fire-and-forget.
        private void SendEnvironmentTrapRequest(Component trap, byte direction = 0)
        {
            if (trap == null || !TransportReady || !HasManualPeer) return;
            int id = EnvironmentId(EnvironmentTrap, trap);
            if (id <= 0) return;
            Vector2 position = trap.transform.position;
            if (!IsFinite(position.x) || !IsFinite(position.y)) return;
            uint txn = ResolveEnvironmentTransaction();
            byte[] packet = BuildEnvironmentTrapRequestPacket(id, position, txn, direction);
            DispatchEnvironmentRequest(packet, id, txn);
        }

        private byte[] BuildEnvironmentTrapRequestPacket(int id, Vector2 position, uint txn, byte direction = 0)
        {
            byte[] packet = new byte[EnvironmentPacketSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgEnvironmentState;
            packet[5] = mySlot;
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, unchecked((uint)id));
            ProjectileWire.WriteUInt32(packet, 12, txn);
            ProjectileWire.WriteSingle(packet, 16, position.x);
            ProjectileWire.WriteSingle(packet, 20, position.y);
            packet[24] = EnvironmentTrapRequest;
            packet[25] = EnvironmentTrap;
            if (direction != 0) packet[EnvironmentFlipDirectionOffset] = direction;
            return packet;
        }

        private void SendEnvironmentFlipRequest(FlippableCover cover, byte direction, bool playerMicroBlank)
        {
            if (cover == null || cover.IsFlipped || !TransportReady || !HasManualPeer) return;
            if (!IsEnvironmentDirection(direction)) return;
            int id = TableId(cover);
            if (id <= 0) return;
            Vector2 position = cover.transform.position;
            if (!IsFinite(position.x) || !IsFinite(position.y)) return;
            uint txn = ResolveEnvironmentTransaction();
            byte[] packet = BuildEnvironmentFlipRequestPacket(id, direction, position, txn, playerMicroBlank);
            packet[28] = ReferenceEquals(TableNativeFlipper.GetValue(cover), GameManager.Instance.PrimaryPlayer) ? (byte)1 : (byte)0;
            environmentFlipRequests++;
            DispatchEnvironmentRequest(packet, id, txn);
        }

        private byte[] BuildEnvironmentFlipRequestPacket(int id, byte direction, Vector2 position, uint txn, bool playerMicroBlank = false)
        {
            byte[] packet = new byte[EnvironmentPacketSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgEnvironmentState;
            packet[5] = mySlot;
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, unchecked((uint)id));
            ProjectileWire.WriteUInt32(packet, 12, txn);
            ProjectileWire.WriteSingle(packet, 16, position.x);
            ProjectileWire.WriteSingle(packet, 20, position.y);
            packet[24] = EnvironmentFlipRequest;
            packet[25] = EnvironmentTableSpawn;
            packet[EnvironmentFlipDirectionOffset] = direction;
            packet[27] = playerMicroBlank ? (byte)1 : (byte)0;
            return packet;
        }

        // One place owns the pacing and the registration, so the two request kinds cannot drift apart.
        private bool IsTerminalEnvironmentRequest(byte[] packet)
        {
            if (packet == null || packet.Length != EnvironmentPacketSize
                || packet[24] != EnvironmentDamaged) return false;
            byte kind = packet[25];
            EnvironmentState state;
            return kind >= EnvironmentMinor && kind <= EnvironmentObject
                && environmentStates.TryGetValue(BitConverter.ToInt32(packet, 8), out state)
                && state.kind == kind && state.destroyed && state.revision != 0;
        }

        private void DispatchEnvironmentRequest(byte[] packet, int id, uint txn)
        {
            if (IsKnownUnknownBreakableRequest(packet)) return;
            if (IsTerminalEnvironmentRequest(packet))
            {
                EnvironmentLogThrottled("terminal-send-suppressed", "Environment terminal suppress source=dispatch id="
                    + id + " txn=" + txn);
                return;
            }
            float now = Time.unscaledTime;
            RefillEnvironmentSendTokens(now);
            if (environmentSendTokens >= 1f)
            {
                environmentSendTokens -= 1f;
                SendWorldPacket(packet, manualPeer);
                RegisterEnvironmentRequest(packet, id, txn, now);
            }
            else if (pendingEnvironmentSends.Count < PendingEnvironmentSendsCapacity)
            {
                // Spread over the next few frames instead of overflowing the
                // host's admission queue in one burst.
                pendingEnvironmentSends.Add(packet);
                environmentSendsPaced++;
            }
        }

        private void RefillEnvironmentSendTokens(float now)
        {
            if (environmentSendTokenAt <= 0f) environmentSendTokenAt = now;
            float elapsed = Mathf.Max(0f, now - environmentSendTokenAt);
            environmentSendTokenAt = now;
            environmentSendTokens = Mathf.Min(EnvironmentSendBurst,
                environmentSendTokens + elapsed * EnvironmentSendRatePerSecond);
        }

        // Fire-and-forget loses actions under packet loss; retry until the
        // host's precise ACK for this transaction arrives (or the request
        // expires).  Keyed by transaction, so a second attack on the same
        // object is its own transaction instead of overwriting the first.  The
        // deadline starts when the request is really sent, not when it was
        // queued behind the pacer.
        private void RegisterEnvironmentRequest(byte[] packet, int id, uint txn, float now)
        {
            ClientEnvironmentRequest pending = new ClientEnvironmentRequest();
            pending.packet = packet;
            pending.id = id;
            pending.txn = txn;
            pending.firstSentAt = now;
            pending.nextRetryAt = now + EnvironmentRequestRetryInterval;
            pending.attempts = 1;
            pendingEnvironmentRequests[txn] = pending;
        }

        private void TickEnvironmentSends(byte onlyKind = 0)
        {
            if (!IsClient || pendingEnvironmentSends.Count == 0) return;
            float now = Time.unscaledTime;
            RefillEnvironmentSendTokens(now);
            for (int index = 0; environmentSendTokens >= 1f && index < pendingEnvironmentSends.Count;)
            {
                byte[] packet = pendingEnvironmentSends[index];
                if (onlyKind != 0 && packet[25] != onlyKind) { index++; continue; }
                if (IsKnownUnknownBreakableRequest(packet))
                {
                    pendingEnvironmentSends.RemoveAt(index);
                    continue;
                }
                if (IsTerminalEnvironmentRequest(packet))
                {
                    pendingEnvironmentSends.RemoveAt(index);
                    if (packet[25] == EnvironmentChest)
                        SettleChestKey(BitConverter.ToUInt32(packet, 12), EnvironmentAckTerminal);
                    EnvironmentLogThrottled("terminal-send-suppressed", "Environment terminal suppress source=dequeue id="
                        + BitConverter.ToInt32(packet, 8) + " txn=" + BitConverter.ToUInt32(packet, 12));
                    continue;
                }
                environmentSendTokens -= 1f;
                if (!TrySendQueuedEnvironmentRequest(packet)) { index++; continue; }
                pendingEnvironmentSends.RemoveAt(index);
                RegisterEnvironmentRequest(packet, BitConverter.ToInt32(packet, 8),
                    BitConverter.ToUInt32(packet, 12), now);
            }
        }

        private byte[] BuildEnvironmentRequestPacket(int id, byte kind, float damage, Vector2 position, uint txn,
            Vector2 sourceDirection = default(Vector2), bool isSourceEnemy = false, bool isExplosion = false,
            bool forceDamageOverride = false)
        {
            byte[] packet = new byte[EnvironmentPacketSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgEnvironmentState;
            packet[5] = mySlot;
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, unchecked((uint)id));
            ProjectileWire.WriteUInt32(packet, 12, txn);
            ProjectileWire.WriteSingle(packet, 16, position.x);
            ProjectileWire.WriteSingle(packet, 20, position.y);
            packet[24] = EnvironmentDamaged;
            packet[25] = kind;
            if (kind == EnvironmentMajor)
            {
                packet[27] = (byte)((isSourceEnemy ? 1 : 0) | (isExplosion ? 2 : 0) | (forceDamageOverride ? 4 : 0));
                ProjectileWire.WriteSingle(packet, 32, sourceDirection.x);
                ProjectileWire.WriteSingle(packet, 36, sourceDirection.y);
            }
            ProjectileWire.WriteSingle(packet, 28, damage);
            return packet;
        }

        // Test entry: registers a pending environment request exactly as
        // SendEnvironmentRequest does, without needing a live component.
        private void QueueEnvironmentRequestForTest(int id, byte kind, float damage, Vector2 position)
        {
            QueueEnvironmentRequestForTest(id, kind, damage, position, 0u);
        }

        // P2-3 遗留①（跨层事务反例）：夹具必须能**显式指定事务号**，才能在
        // "旧层被 Admit → 换层 → 新层重发**同一个** txn" 里复用同一号，验证新层的请求
        // 仍然**真执行**（而不是被上一层的终态台账当成重复/过期答案吞掉）。
        // `txn == 0` 保留原有语义（自增取号）。
        private void QueueEnvironmentRequestForTest(int id, byte kind, float damage, Vector2 position, uint txn)
        {
            txn = ResolveEnvironmentTransaction(txn);
            byte[] packet = BuildEnvironmentRequestPacket(id, kind, damage, position, txn);
            ClientEnvironmentRequest pending = new ClientEnvironmentRequest();
            pending.packet = packet;
            pending.id = id;
            pending.txn = txn;
            pending.firstSentAt = Time.unscaledTime;
            pending.nextRetryAt = Time.unscaledTime + EnvironmentRequestRetryInterval;
            pending.attempts = 1;
            pendingEnvironmentRequests[txn] = pending;
        }

        private void HandleEnvironmentAck(byte[] packet)
        {
            if (!IsClient || packet.Length < EnvironmentPacketSize || packet[7] != ProtocolRevision) return;
            uint txn = BitConverter.ToUInt32(packet, 8);
            byte status = packet[6];
            if (status < EnvironmentAckApplied || status > EnvironmentAckBusy) return;
            ChestRejectReason chestReason = (ChestRejectReason)packet[20];
            int resolvedId = BitConverter.ToInt32(packet, 21);
            ClientEnvironmentRequest pending;
            if (status == EnvironmentAckBusy) return;
            if (!pendingEnvironmentRequests.TryGetValue(txn, out pending)) return;
            pendingEnvironmentRequests.Remove(txn);
            pendingUnlockedChestOpens.Remove(pending.id);
            if (resolvedId > 0) pendingUnlockedChestOpens.Remove(resolvedId);
            if (pending.packet[25] == EnvironmentChest && resolvedId > 0 && resolvedId != pending.id)
                chestIdAliases[resolvedId] = pending.id;
            SettleChestKey(txn, status);
            if (pending.packet[25] == EnvironmentChest && status != EnvironmentAckApplied)
            {
                LogChestDiagThrottled("ack-rej", "[chest-diag][client] ack status=" + status
                    + " reason=" + chestReason + " id=" + pending.id + " resolvedId=" + resolvedId + " txn=" + txn);
            }
            if (pending.packet[25] == BigShotgunEnvironmentKind) CompleteBigShotgun(txn, status);
            if (IsNpcPersonalVariantPacket(pending.packet)) CompleteNpcPersonalVariant(txn, status);
            if (status == EnvironmentAckApplied || status == EnvironmentAckTerminal)
            {
                environmentRequestAcks++;
                return;
            }
            // Unknown: the host does not know the object and has no terminal
            // record.  Fail the request now instead of retrying to the deadline.
            ClearPredictedCheeseEat(pending.packet, pending.id);
            RecordKnownUnknownBreakable(pending.packet, pending.id);
            environmentRequestUnknown++;
            EnvironmentLogThrottled("unknown", "Environment request for unknown id=" + pending.id
                + " was rejected by the host (txn=" + txn + ")");
        }

        private const float UnknownBreakableCooldownSeconds = 2.0f;
        private readonly Dictionary<long, float> clientKnownUnknownBreakables = new Dictionary<long, float>();

        private static bool IsBreakableEnvironmentKind(byte kind)
        {
            return kind == EnvironmentMinor || kind == EnvironmentMajor || kind == EnvironmentObject;
        }

        private static long UnknownBreakableKey(byte kind, int id)
        {
            return ((long)kind << 32) | (uint)id;
        }

        private void RecordKnownUnknownBreakable(byte[] packet, int id)
        {
            if (packet == null || packet.Length <= 25) return;
            byte kind = packet[25];
            if (!IsBreakableEnvironmentKind(kind)) return;
            long key = UnknownBreakableKey(kind, id);
            if (clientKnownUnknownBreakables.ContainsKey(key) || clientKnownUnknownBreakables.Count < 4096)
                clientKnownUnknownBreakables[key] = Time.unscaledTime + UnknownBreakableCooldownSeconds;
        }

        private bool IsKnownUnknownBreakableRequest(byte[] packet)
        {
            if (packet == null || packet.Length <= 25 || clientKnownUnknownBreakables.Count == 0) return false;
            byte kind = packet[25];
            if (!IsBreakableEnvironmentKind(kind)) return false;
            long key = UnknownBreakableKey(kind, BitConverter.ToInt32(packet, 8));
            float until;
            if (!clientKnownUnknownBreakables.TryGetValue(key, out until)) return false;
            if (Time.unscaledTime >= until)
            {
                clientKnownUnknownBreakables.Remove(key);
                return false;
            }
            return true;
        }

        private readonly List<uint> environmentAnsweredScratch = new List<uint>();

        private void ClearPendingEnvironmentRequestsForObject(int id, byte status = 0)
        {
            List<uint> answered = environmentAnsweredScratch;
            answered.Clear();
            foreach (KeyValuePair<uint, ClientEnvironmentRequest> request in pendingEnvironmentRequests)
                if (request.Value.id == id && !IsNpcPersonalVariantPacket(request.Value.packet)
                    && request.Value.packet[25] != BigShotgunEnvironmentKind
                    && !HasChestKeyEscrow(request.Key)
                    && (status == 0 || request.Value.packet[24] == status))
                {
                    answered.Add(request.Key);
                }
            int clearedQueued = 0;
            for (int i = pendingEnvironmentSends.Count - 1; i >= 0; i--)
            {
                byte[] packet = pendingEnvironmentSends[i];
                if (BitConverter.ToInt32(packet, 8) == id
                    && packet[25] != BigShotgunEnvironmentKind
                    && !HasChestKeyEscrow(BitConverter.ToUInt32(packet, 12))
                    && (status != 0 ? packet[24] == status : IsTerminalEnvironmentRequest(packet)))
                {
                    pendingEnvironmentSends.RemoveAt(i);
                    clearedQueued++;
                }
            }
            for (int i = 0; i < answered.Count; i++) pendingEnvironmentRequests.Remove(answered[i]);
            if (clearedQueued > 0)
                EnvironmentLogThrottled("terminal-queue-cleared", "Environment terminal clear id=" + id
                    + " queued=" + clearedQueued + " sent=" + answered.Count);
        }

        // Pure decision seam for the retry loop, so the "a retry never extends
        // the deadline" rule is testable without waiting on the wall clock.
        //   0 = keep waiting, 1 = resend now, 2 = give up (failure).
        private const int EnvironmentRequestWait = 0;
        private const int EnvironmentRequestResend = 1;
        private const int EnvironmentRequestExpire = 2;

        private static int ClassifyEnvironmentRequest(float now, float firstSentAt, float nextRetryAt)
        {
            if (now - firstSentAt >= EnvironmentRequestTotalTimeout) return EnvironmentRequestExpire;
            return now >= nextRetryAt ? EnvironmentRequestResend : EnvironmentRequestWait;
        }

        // Client -> host: "my player pushed this flipped table here".  The
        // packet reuses the table-flip format with [6]=1 marking a push
        // report, so no protocol version change is needed.
        private const float TablePushReportInterval = 0.1f;
        private const float TablePushDistanceSq = 0.04f;
        private float tablePushReportTimer;
        private float hostTablePushTimer;
        private readonly List<KeyValuePair<int, Vector2>> tablePushScratch =
            new List<KeyValuePair<int, Vector2>>();

        // R4c（第 22 轮裁定）：翻桌包的"热循环"上限（与 R3 同口径 8 次 / 2 秒）。包按旧 id 落库、
        // 解析又永远落空时，排空循环每慢 tick 白撞一次 —— 这里给出放弃上限与计数。
        private void EnvironmentTableFlipEpisodeStart(int id)
        {
            if (pendingTableFlipAttempts.ContainsKey(id)) return;
            pendingTableFlipAttempts[id] = 1;
            pendingTableFlipFirstAt[id] = Time.unscaledTime;
        }

        private bool EnvironmentTableFlipEpisodeExhausted(int id)
        {
            int attempts;
            float first;
            if (!pendingTableFlipAttempts.TryGetValue(id, out attempts)) return false;
            if (!pendingTableFlipFirstAt.TryGetValue(id, out first)) return false;
            if (attempts < EnvironmentTableFlipMaxAttempts) return false;
            return Time.unscaledTime - first >= EnvironmentReplayAttemptWindowSeconds;
        }

        private void EnvironmentTableFlipEpisodeClear(int id)
        {
            pendingTableFlipAttempts.Remove(id);
            pendingTableFlipFirstAt.Remove(id);
            pendingTableFlipRetryAt.Remove(id);
        }

        private void DrainPendingEnvironmentObjects(int budget)
        {
            pendingEnvironmentScratch.Clear();
            foreach (KeyValuePair<int, byte[]> pending in pendingEnvironmentStates) pendingEnvironmentScratch.Add(pending);
            int count = pendingEnvironmentScratch.Count;
            int scans = 0;
            while (scans++ < count && budget > 0)
            {
                if (pendingEnvironmentCursor >= count) pendingEnvironmentCursor = 0;
                KeyValuePair<int, byte[]> pending = pendingEnvironmentScratch[pendingEnvironmentCursor++];
                budget--;
                byte[] packet = pending.Value;
                bool done = packet[24] == EnvironmentSpawned && packet[25] == EnvironmentTableSpawn
                    ? TrySpawnFoldingTable(environmentStates[pending.Key])
                    : packet[24] == EnvironmentBroken && TryReplayEnvironmentState(packet);
                if (done) pendingEnvironmentStates.Remove(pending.Key);
                if (done) ConfirmEnvironmentApplied(packet);
            }
            pendingEnvironmentScratch.Clear();
        }

        private void DrainPendingTableFlips(int budget)
        {
            if (pendingTableFlipCursor >= pendingTableFlipScratch.Count)
            {
                pendingTableFlipScratch.Clear();
                foreach (KeyValuePair<int, byte[]> pending in pendingTableFlips) pendingTableFlipScratch.Add(pending);
                pendingTableFlipCursor = 0;
            }
            while (pendingTableFlipCursor < pendingTableFlipScratch.Count && budget > 0)
            {
                int id = pendingTableFlipScratch[pendingTableFlipCursor++].Key;
                byte[] packet;
                if (!pendingTableFlips.TryGetValue(id, out packet)) continue;
                float retryAt;
                if (pendingTableFlipRetryAt.TryGetValue(id, out retryAt) && Time.unscaledTime < retryAt) continue;
                budget--;
                int attempts;
                pendingTableFlipAttempts.TryGetValue(id, out attempts);
                pendingTableFlipAttempts[id] = attempts + 1;
                HandleTableFlip(packet);
                if (!pendingTableFlips.ContainsKey(id)) continue;
                if (EnvironmentTableFlipEpisodeExhausted(id))
                {
                    pendingTableFlips.Remove(id);
                    EnvironmentTableFlipEpisodeClear(id);
                    pendingTableFlipRetryAt[id] = Time.unscaledTime + EnvironmentTerminalReplayRetrySeconds;
                    tableFlipsGaveUp++;
                    if (environmentTableFlipsGiveUpLogged < EnvironmentReplayGiveUpLogCap)
                    {
                        environmentTableFlipsGiveUpLogged++;
                        LogBoth("ENV-FLIP-GIVEUP id=" + id);
                    }
                }
                else pendingTableFlipRetryAt[id] = Time.unscaledTime + 0.75f;
            }
        }

        private static string EnvironmentSourceName(byte source)
        {
            if (source == EnvironmentSourceReporter) return "reporter";
            if (source == EnvironmentSourceDrain) return "drain";
            if (source == EnvironmentSourceHostPush) return "hostpush";
            if (source == EnvironmentSourceHostRequest) return "hostreq";
            return "state";
        }

        // R5（第 22 轮裁定）：每层开局主动把三类各重建/冻结一次 —— 复用 `EnvironmentIndexRebuild`
        // （它内部就是"一次 FindObjectsOfType + 冻结 id + 播种索引"，且自带 `EnvironmentScanAllowed()`
        // 预算闸），`cooldown = 0f` 让本层三类各只做一次不会被冷却挡住；每 tick 只做一类，摊到多帧。
        // 三类的掩码在重建末尾置位（`EnvironmentIndexRebuild` 里），齐了就会在那一处打 ENV-IDS；
        // 若到 `EnvironmentIdsWarmDeadlineSeconds` 还没齐（预算一直被占）⇒ 带 `skipped=budget` 照打一次。
        private void WarmEnvironmentKindsForIdsDump()
        {
            if (environmentIdsDumped || !environmentIdsWarmPending) return;
            float now = Time.unscaledTime;
            if (environmentIdsWarmDeadline <= 0f)
            {
                environmentIdsWarmDeadline = now + EnvironmentIdsWarmDeadlineSeconds;
                return;
            }
            if (now >= environmentIdsWarmDeadline)
            {
                environmentIdsDumped = true;
                environmentIdsWarmPending = false;
                environmentIdsDumpSkips++;
                DumpEnvironmentIds(true);
                return;
            }
            for (byte kind = EnvironmentMinor; kind <= EnvironmentObject; kind++)
            {
                if ((environmentKindsRebuiltMask & (byte)(1 << kind)) != 0) continue;
                bool budgetBlocked;
                if (EnvironmentIndexRebuild(kind, 0f, out budgetBlocked) || budgetBlocked)
                    return;   // 本 tick 只做一类；被预算挡下也一样，下一 tick 继续
            }
            // 三类都已在掩码里（ENV-IDS 已在重建内部打过）。
            environmentIdsWarmPending = false;
        }

        // R4 诊断（第 22 轮）：本层三类（锅/大件/可破坏物）都重建过之后，打**一次**有界 ENV-IDS 转储：
        // 按 kind 排序的冻结 id 列表（每类上限 `EnvironmentIdsDumpPerKindCap`），供四份日志直接差集点名
        // "哪一件物体只在某一端存在"。上限被触发时打印 `<截断> n=<总数>`，不会悄悄吃掉日志预算。
        // C-1（第 22 轮裁定）：每层一次、**有界**的 `ENV-PROBE` —— 把本层三类可破坏物的
        // `name(type)` 去重后打出来（每类 ≤32，超限 `<截断> n=`），用于判定"可破坏柱"是否本来就是
        // `MajorBreakable`/`BreakableObject`（若是 ⇒ 零产品改动，复用既有 kind=2/3 契约）。
        // 只遍历 ENV-IDS 同一时刻已经建好的列表，**不新增场景扫描**；掩码没齐（预算跳过）时照实写明。
        private void ProbeEnvironmentDestructibles()
        {
            if (environmentProbeDumped) return;
            environmentProbeDumped = true;
            StringBuilder sb = new StringBuilder();
            sb.Append("ENV-PROBE floor=").Append(myFloor);
            if ((environmentKindsRebuiltMask & 0x0e) != 0x0e)
            {
                sb.Append(" skipped=budget");
                LogBoth(sb.ToString());
                return;
            }
            AppendEnvironmentProbeKind(sb, "minor", EnvironmentProbeKind.Minor);
            AppendEnvironmentProbeKind(sb, "major", EnvironmentProbeKind.Major);
            AppendEnvironmentProbeKind(sb, "object", EnvironmentProbeKind.Object);
            AppendEnvironmentProbeColumns(sb);
            LogBoth(sb.ToString());
        }

        private enum EnvironmentProbeKind { Minor, Major, Object }

        // C-1：`BreakableColumn`（可破坏柱）的读数段。它的"已损坏/已摧毁"是私有 `m_state`，
        // 外部读不到 ⇒ 取**原生就存在的可观测等价物**：`sprite.spriteId`（原版就是换 sprite）
        // 加身份 `name` + `PlacedPosition`（房间内稳定、可跨端逐字比对）。
        // 有界：每层一次、≤`EnvironmentProbePerKindCap` 条去重（超限 `<截断> n=`），
        // 是本层唯一一次独立场景扫描（ENV-IDS 那三条列表读不到这个类）。
        private void AppendEnvironmentProbeColumns(StringBuilder sb)
        {
            environmentProbeEntryScratch.Clear();
            BreakableColumn[] columns = null;
            try { columns = FindObjectsOfType<BreakableColumn>(); }
            catch { columns = null; }
            int total = 0;
            if (columns != null)
            {
                for (int i = 0; i < columns.Length; i++)
                {
                    BreakableColumn column = columns[i];
                    if (column == null) continue;
                    total++;
                    IntVector2 placed = column.PlacedPosition;
                    string spriteId = "?";
                    tk2dBaseSprite sprite = column.sprite;
                    if (sprite != null) spriteId = sprite.spriteId.ToString();
                    string entry = column.name + "@" + placed.x + "," + placed.y + ":" + spriteId;
                    if (environmentProbeEntryScratch.Contains(entry)) continue;
                    if (environmentProbeEntryScratch.Count < EnvironmentProbePerKindCap)
                        environmentProbeEntryScratch.Add(entry);
                }
            }
            sb.Append(" col=").Append(total).Append(" [");
            for (int i = 0; i < environmentProbeEntryScratch.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(environmentProbeEntryScratch[i]);
            }
            if (environmentProbeEntryScratch.Count >= EnvironmentProbePerKindCap)
                sb.Append("...<截断> n=").Append(total);
            sb.Append(']');
        }

        private void AppendEnvironmentProbeKind(StringBuilder sb, string label, EnvironmentProbeKind kind)
        {
            environmentProbeNameScratch.Clear();
            int total = 0;
            int count = kind == EnvironmentProbeKind.Minor ? minorList.Count
                : kind == EnvironmentProbeKind.Major ? majorList.Count : breakableList.Count;
            for (int i = 0; i < count; i++)
            {
                string name = null;
                string type = null;
                Component component = null;
                if (kind == EnvironmentProbeKind.Minor)
                {
                    MinorBreakable item = minorList[i];
                    component = item;
                    if (item != null) { name = item.name; type = "MinorBreakable"; }
                }
                else if (kind == EnvironmentProbeKind.Major)
                {
                    MajorBreakable item = majorList[i];
                    component = item;
                    if (item != null) { name = item.name; type = "MajorBreakable"; }
                }
                else
                {
                    BreakableObject item = breakableList[i];
                    component = item;
                    if (item != null) { name = item.name; type = item.GetType().Name; }
                }
                if (component == null) continue;
                total++;
                string entry = name + "(" + type + ")";
                if (environmentProbeNameScratch.Contains(entry)) continue;
                if (environmentProbeNameScratch.Count < EnvironmentProbePerKindCap)
                    environmentProbeNameScratch.Add(entry);
            }
            sb.Append(' ').Append(label).Append('=').Append(total).Append(" [");
            for (int i = 0; i < environmentProbeNameScratch.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(environmentProbeNameScratch[i]);
            }
            if (environmentProbeNameScratch.Count >= EnvironmentProbePerKindCap)
                sb.Append("...<截断> n=").Append(total);
            sb.Append(']');
        }

        private void DumpEnvironmentIds(bool budgetSkipped)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("ENV-IDS floor=").Append(myFloor);
            for (byte kind = EnvironmentMinor; kind <= EnvironmentObject; kind++)
            {
                environmentIdsDumpScratch.Clear();
                foreach (KeyValuePair<int, FrozenEnvironmentId> pair in environmentFrozenIdByInstance)
                    if (pair.Value != null && pair.Value.kind == kind && pair.Value.id > 0)
                        environmentIdsDumpScratch.Add(pair.Value.id);
                environmentIdsDumpScratch.Sort();
                int total = environmentIdsDumpScratch.Count;
                int shown = total <= EnvironmentIdsDumpPerKindCap ? total : EnvironmentIdsDumpPerKindCap;
                sb.Append(" k").Append(kind).Append('=').Append(total).Append(" [");
                for (int i = 0; i < shown; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(environmentIdsDumpScratch[i]);
                }
                if (shown < total) sb.Append("...<截断> n=").Append(total);
                sb.Append(']');
            }
            // 预算一直不够（战斗中的查找把扫描额度占满）时，某些 kind 根本没重建过 —— 那种情况
            // 必须写明白：`skipped=budget` 表示 k1/k2/k3 里至少有一类是"没扫到"而不是"本层没有"。
            if (budgetSkipped) sb.Append(" skipped=budget");
            LogBoth(sb.ToString());
            // C-1：同一时刻（三类都重建过 / 或预算跳过）打一次 ENV-PROBE。
            ProbeEnvironmentDestructibles();
        }

        private void RefreshPushScratch()
        {
            if (!tablePushDirty) return;
            tablePushScratch.Clear();
            tablePushScratch.AddRange(tableFlipPositions);
            tablePushDirty = false;
        }

        private void TickHostTablePush(float dt)
        {
            hostTablePushTimer -= dt;
            if (hostTablePushTimer > 0f) return;
            hostTablePushTimer = TablePushReportInterval;
            RefreshPushScratch();
            foreach (KeyValuePair<int, Vector2> flip in tablePushScratch)
            {
                FlippableCover table = FindTable(flip.Key, flip.Value, EnvironmentSourceDrain);
                if (table == null || !table.IsFlipped) continue;
                if ((TableWorldPosition(table) - flip.Value).sqrMagnitude > TablePushDistanceSq)
                    PublishTableFlip(table);
            }
        }

        private void TickClientTablePush(float dt)
        {
            tablePushReportTimer -= dt;
            if (tablePushReportTimer > 0f) return;
            tablePushReportTimer = TablePushReportInterval;
            if (tableFlipPositions.Count == 0 || !HasManualPeer) return;
            GameManager gm = GameManager.Instance;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || player.healthHaver == null || player.healthHaver.IsDead) return;
            Vector2 playerPosition = player.CenterPosition;
            RefreshPushScratch();
            foreach (KeyValuePair<int, Vector2> flip in tablePushScratch)
            {
                byte direction;
                uint revision;
                if (!tableDirections.TryGetValue(flip.Key, out direction)
                    || !tableRevisions.TryGetValue(flip.Key, out revision)) continue;
                FlippableCover table = FindTable(flip.Key, flip.Value, EnvironmentSourceReporter);
                if (table == null || !table.IsFlipped || table.specRigidbody == null) continue;
                Vector2 now = TableWorldPosition(table);
                if (((Vector2)now - flip.Value).sqrMagnitude <= TablePushDistanceSq) continue;
                // Only a player standing at the table can move it, which also
                // filters physics jitter and remote-caused drift.
                if (!TablePushInReach(table, now, playerPosition)) continue;
                // Keep the last host pose until an authoritative reply arrives.
                // Advancing it on send makes one dropped report lose the push forever.
                SendTablePushReport(flip.Key, direction, revision, now);
            }
        }

        private void SendTablePushReport(int id, byte direction, uint revision, Vector2 position)
        {
            if (!HasManualPeer) return;
            byte[] packet = new byte[TableFlipPacketSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgTableFlip;
            packet[6] = 1;  // push report, not an authoritative flip
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, unchecked((uint)id));
            ProjectileWire.WriteUInt32(packet, 12, revision);
            ProjectileWire.WriteSingle(packet, 16, position.x);
            ProjectileWire.WriteSingle(packet, 20, position.y);
            packet[24] = direction;
            packet[25] = 1;
            tablePendingPushRevisions[id] = revision;
            SendWorldPacket(packet, manualPeer);
        }

        // Test entry: reports a pushed pose exactly as the drift reporter does,
        // so the client->host->everyone path can be exercised without relying
        // on native push physics inside a scripted run.
        public void ReportTablePushForTest(int id, Vector2 position)
        {
            if (!sessionStarted || !IsClient || id <= 0) return;
            byte direction;
            uint revision;
            if (!tableDirections.TryGetValue(id, out direction)
                || !tableRevisions.TryGetValue(id, out revision)) return;
            SendTablePushReport(id, direction, revision, position);
        }

        // Host: apply a teammate's reported push to the authoritative table
        // and rebroadcast it, so every process converges on one pose.
        private void HandleClientTablePush(byte[] packet, Peer connection)
        {
            if (packet.Length != TableFlipPacketSize || packet[6] != 1
                || packet[7] != ProtocolRevision) return;
            int id = BitConverter.ToInt32(packet, 8);
            uint reportedRevision = BitConverter.ToUInt32(packet, 12);
            byte direction = packet[24];
            if (id <= 0 || reportedRevision == 0 || packet[25] != 1 || !IsEnvironmentDirection(direction)) return;
            uint currentRevision;
            if (!tableRevisions.TryGetValue(id, out currentRevision) || reportedRevision != currentRevision) return;
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            if (!IsFinite(position.x) || !IsFinite(position.y)) return;
            FlippableCover table = FindTable(id, position, EnvironmentSourceHostPush);
            if (table == null || !table.IsFlipped || table.specRigidbody == null) return;
            if ((byte)table.DirectionFlipped != direction) return;
            // The reporting player has to be at the table they claim to push.
            Peer remote;
            if (connection == null || !remotePlayers.TryGetValue(connection.assignedSlot, out remote)
                || !remote.hasPos || !TablePushInReach(table, position, remote.netPos)) return;
            Vector3 previousPosition = table.transform.position;
            try
            {
                replayingTableFlip = true;
                MoveTableToWorldPosition(table, position);
            }
            catch (Exception e)
            {
                // Do not let the movement scanner publish a half-applied pose.
                table.transform.position = previousPosition;
                EnvironmentLogThrottled("table-push-apply", "Table push apply failed: " + e.Message);
                return;
            }
            finally { replayingTableFlip = false; }
            tablePushReports++;
            PublishTableFlip(table, (byte)connection.assignedSlot);
            EnvironmentLogThrottled("table-push-report", "Pushed table id=" + id + " accepted from slot "
                + connection.assignedSlot + " at " + position);
        }

        private void TickEnvironmentRequests(byte onlyKind = 0)
        {
            if (!IsClient) return;
            float now = Time.unscaledTime;
            if (onlyKind == 0) CancelUnsentChestKeys(now);
            TickEnvironmentSends(onlyKind);
            List<uint> expired = null;
            foreach (KeyValuePair<uint, ClientEnvironmentRequest> entry in pendingEnvironmentRequests)
            {
                ClientEnvironmentRequest request = entry.Value;
                if (onlyKind != 0 && request.packet[25] != onlyKind) continue;
                int action = ClassifyEnvironmentRequest(now, request.firstSentAt, request.nextRetryAt);
                if (action == EnvironmentRequestExpire)
                {
                    if (expired == null) expired = new List<uint>();
                    expired.Add(entry.Key);
                    continue;
                }
                if (action != EnvironmentRequestResend) continue;
                request.attempts++;
                // Retry backoff (plan 8.1 keeps the ~0.35s initial pace and the
                // 5s deadline; only nextRetryAt moves): a request the host has
                // not admitted yet must not keep re-filling the admission queue
                // every 0.35s - that storm is what turned one busy answer into
                // a thousand rejected datagrams.
                float backoff = Mathf.Min(1.6f,
                    EnvironmentRequestRetryInterval * Mathf.Pow(1.6f, request.attempts - 1));
                request.nextRetryAt = now + backoff;
                environmentRequestRetries++;
                ProfileRetry();
                SendWorldPacket(request.packet, manualPeer);
            }
            if (expired == null) return;
            for (int i = 0; i < expired.Count; i++)
            {
                ClientEnvironmentRequest request = pendingEnvironmentRequests[expired[i]];
                pendingEnvironmentRequests.Remove(expired[i]);
                ClearPredictedCheeseEat(request.packet, request.id);
                SettleChestKey(request.txn, 0);
                if (request.packet[25] == BigShotgunEnvironmentKind) CompleteBigShotgun(request.txn, 0);
                if (IsNpcPersonalVariantPacket(request.packet)) CompleteNpcPersonalVariant(request.txn, 0);
                // A request that ran out of time is a failure, not a success:
                // count it and report it without pretending the host answered.
                environmentRequestExpired++;
                EnvironmentLogThrottled("expired", "Environment request expired without a host response, id="
                    + request.id + " txn=" + request.txn + " attempts=" + request.attempts);
            }
        }

        public static void MajorDamagePostfix(MajorBreakable __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted || __instance == null || __instance.IsDestroyed) return;
            plugin.PublishBreakable(__instance, EnvironmentMajor, false, __instance.HitPoints);
        }

        private void PublishBreakable(Component component, byte kind, bool destroyed, float hitPoints,
            Vector2? majorBreakDirection = null)
        {
            if (component == null || !sessionStarted || IsClient) return;
            if (IsNpcPersonalReward(component)) return;
            if (kind == EnvironmentMajor && IsExcludedMajorEnvironmentView(component)) return;
            int id = EnvironmentId(kind, component);
            if (id <= 0) return;
            EnvironmentState state;
            if (environmentStates.TryGetValue(id, out state))
            {
                if (destroyed && state.destroyed && state.kind == kind) return;
            }
            else
            {
                state = new EnvironmentState { id = id, kind = kind, position = component.transform.position };
                environmentStates[id] = state;
            }
            state.kind = kind;
            state.position = component.transform.position;
            state.hitPoints = hitPoints;
            if (destroyed) state.majorBreakDirection = majorBreakDirection;
            Chest chest = component.GetComponent<Chest>();
            state.coopChest = chest != null
                && chest.overrideOpenAnimName == "coop_chest_open";
            state.destroyed |= destroyed;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            // One line per authoritative publication: the audit needs the
            // host's own view of what it published, not only what the clients
            // logged receiving.
            if (verboseLogs)
                LogBoth("Environment publish id=" + id + " kind=" + kind + " destroyed=" + destroyed
                    + " revision=" + state.revision + " pos=" + state.position);
            PublishEnvironmentState(state, state.destroyed ? EnvironmentBroken : EnvironmentAlive);
        }

        // direction 携带悬挂物的 Trigger index；只有 Chest/Carried 用同一偏移携带 owner slot。
        private void PublishEnvironmentState(EnvironmentState state, byte status, byte direction = 0)
        {
            byte[] packet = BuildEnvironmentStatePacket(state, status, direction);
            if (state.kind == EnvironmentSellPit) SendSellPitSnapshot(state, packet);
            else BroadcastWorldPacket(packet);
            state.lastStatus = status;
            state.lastPublished = Time.unscaledTime;
            state.publishedAudience = terminalAudience;
        }

        private byte[] BuildEnvironmentStatePacket(EnvironmentState state, byte status, byte direction = 0)
        {
            ShrineChestResult birth = state.bossRewardChest;
            byte[] packet = new byte[birth == null ? EnvironmentPacketSize : BossRewardChestPacketSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgEnvironmentState;
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, unchecked((uint)state.id));
            ProjectileWire.WriteUInt32(packet, 12, state.revision);
            ProjectileWire.WriteSingle(packet, 16, state.position.x);
            ProjectileWire.WriteSingle(packet, 20, state.position.y);
            packet[24] = status;
            packet[25] = state.kind;
            packet[27] = (byte)((state.coopChest ? 1 : 0) | (state.chestRevival ? 2 : 0) | (state.truthChest ? 4 : 0)
                | (birth != null ? 8 : 0));
            ProjectileWire.WriteSingle(packet, 28, state.hitPoints);
            if (direction != 0) packet[EnvironmentFlipDirectionOffset] = direction;
            if (state.kind == EnvironmentChest && status == EnvironmentChestCarried)
            {
                packet[EnvironmentFlipDirectionOffset] = state.chestCarrySlot;
                ProjectileWire.WriteUInt32(packet, 32, state.chestCarryToken);
            }
            else if (state.kind == EnvironmentChest && status == EnvironmentChestFuseLit)
            {
                // Lit-only extension inside the original 40 bytes. Legacy senders leave @32 zero.
                packet[32] = 1;
                ProjectileWire.WriteSingle(packet, 36,
                    Mathf.Clamp(state.fuseEndsAt - BraveTime.ScaledTimeSinceStartup, 0f, ChestFuseDuration));
            }
            else if (state.kind == EnvironmentMajor && status == EnvironmentBroken && state.majorBreakDirection.HasValue)
            {
                // Major/Broken only: @26 distinguishes explicit zero velocity from a legacy packet.
                packet[26] = 1;
                ProjectileWire.WriteSingle(packet, 32, state.majorBreakDirection.Value.x);
                ProjectileWire.WriteSingle(packet, 36, state.majorBreakDirection.Value.y);
            }
            // Table births use @32 for their stable pickup source, never the environment ID at @8.
            else if (state.kind == EnvironmentTableSpawn && status == EnvironmentSpawned)
                ProjectileWire.WriteUInt32(packet, 32, unchecked((uint)state.tableSourceWire));
            if (birth != null)
            {
                packet[40] = birth.prefab; packet[41] = birth.lootKind;
                packet[42] = birth.chestType; packet[43] = birth.identifier;
                ProjectileWire.WriteUInt16(packet, 44, birth.flags);
                ProjectileWire.WriteSingle(packet, 46, birth.z);
            }
            return packet;
        }

        private void HandleEnvironmentState(byte[] packet)
        {
            if (IsClient && packet.Length >= RatTrapdoorWire.Header && packet[25] == RatTrapdoorWire.EnvironmentKind)
            {
                if (packet[24] == RatTrapdoorWire.State) HandleRatTrapdoorState(RatTrapdoorWire.Read(packet));
                return;
            }
            if (IsClient && packet.Length >= CompatCustomChestWire.Header && packet[25] == CompatCustomChestWire.EnvironmentKind)
            {
                HandleCustomChestVisualState(packet);
                return;
            }
            if (IsClient && packet.Length >= CompatChestReconnectWire.Header && packet[25] == CompatChestReconnectWire.EnvironmentKind)
            {
                HandleCompatChestReconnectSnapshot(packet);
                return;
            }
            if (!IsClient || (packet.Length != EnvironmentPacketSize && packet.Length != BossRewardChestPacketSize)
                || packet[7] != ProtocolRevision) return;
            bool hasBirth = packet[25] == EnvironmentChest && (packet[27] & 8) != 0;
            if (hasBirth != (packet.Length == BossRewardChestPacketSize)) return;
            if (hasBirth && (packet[40] < 1 || packet[41] < 1 || packet[41] > 2
                || packet[42] > 2 || packet[43] > 2 || BitConverter.ToUInt16(packet, 44) > 127
                || !IsFinite(BitConverter.ToSingle(packet, 46)))) return;
            if (packet[25] == RatMazeWire.EnvironmentKind)
            {
                HandleRatMazeState(packet);
                return;
            }
            if (packet[25] == RatBossRoomWire.EnvironmentKind)
            {
                HandleRatBossRoomPacket(packet);
                return;
            }
            if (packet[25] == NpcBlocknerWire.EnvironmentKind)
            {
                HandleNpcBlocknerState(packet);
                return;
            }
            if (packet[25] == EnvironmentSellPit)
            {
                HandleSellPitState(packet);
                return;
            }
            if (packet[25] == EnvironmentCursePot)
            {
                HandleCursePotState(packet);
                return;
            }
            if (packet[25] == DemonFaceWaterWire.EnvironmentKind)
            {
                HandleDemonFaceWaterState(DemonFaceWaterWire.Read(packet));
                return;
            }
            if (packet[25] == CrestDoorWire.EnvironmentKind)
            {
                HandleCrestDoorState(packet);
                return;
            }
            if (packet[25] == KickableWire.EnvironmentKind)
            {
                HandleKickableState(packet);
                return;
            }
            if (packet[25] == FireplaceWire.EnvironmentKind)
            {
                HandleFireplaceState(packet);
                return;
            }
            if (packet[25] == PressureDoorWire.EnvironmentKind)
            {
                HandlePressureDoorState(packet);
                return;
            }
            if (packet[25] == TorchWire.EnvironmentKind)
            {
                HandleTorchState(TorchWire.Read(packet));
                return;
            }
            int id = BitConverter.ToInt32(packet, 8);
            uint revision = BitConverter.ToUInt32(packet, 12);
            byte status = packet[24], kind = packet[25];
            // Damaged is a client->host request direction only; clients only
            // ever receive alive/broken/spawned/opened broadcasts.  R87 adds one
            // more host->client status for the column's cracked intermediate
            // stage, which is why that one (kind,status) pair is carved out of
            // the "status > EnvironmentTriggered" ceiling.  A column admits ONLY
            // its two authoritative statuses (cracked / broken); any other
            // status for that kind is rejected here and again at replay.
            if (id <= 0 || revision == 0 || packet[27] > (kind == EnvironmentChest ? 15 : 3)
                || (status > EnvironmentTriggered && !(kind == EnvironmentColumn && status == EnvironmentColumnCracked)
                    && !(kind == EnvironmentChest && (status == EnvironmentChestCarried
                        || status == EnvironmentTruthChestUnsealed || IsChestFuseStatus(status)
                        || status == EnvironmentChestMimicTransformed)))
                || (kind != EnvironmentPedestal && (kind < EnvironmentMinor || kind > EnvironmentColumn))
                || (kind == EnvironmentColumn && status != EnvironmentColumnCracked && status != EnvironmentBroken)
                || (kind == EnvironmentDragunBridge && status != EnvironmentTriggered)) return;
            if (kind == EnvironmentChest && status == EnvironmentChestMimicTransformed
                && (packet[EnvironmentFlipDirectionOffset] != 0 || (packet[27] & 4) != 0)) return;
            if (kind == EnvironmentPedestal
                && (status != EnvironmentBroken || packet[EnvironmentFlipDirectionOffset] != 0 || packet[27] != 0)) return;
            if (kind == EnvironmentChest && status == EnvironmentChestCarried
                && (packet[EnvironmentFlipDirectionOffset] > MaxPeers || BitConverter.ToUInt32(packet, 32) == 0u)) return;
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            float hitPoints = BitConverter.ToSingle(packet, 28);
            if (!IsFinite(position.x) || !IsFinite(position.y) || float.IsNaN(hitPoints) || float.IsInfinity(hitPoints)) return;
            EnvironmentState old;
            environmentStates.TryGetValue(id, out old);
            float fuseEndsAt = 0f;
            if (kind == EnvironmentChest && status == EnvironmentChestFuseLit)
            {
                float remaining = packet[32] == 1 ? BitConverter.ToSingle(packet, 36) : ChestFuseDuration;
                fuseEndsAt = BraveTime.ScaledTimeSinceStartup
                    + (float.IsNaN(remaining) ? ChestFuseDuration : Mathf.Clamp(remaining, 0f, ChestFuseDuration));
                // Same-revision snapshots can advance an active or deferred fuse, never rewind or relight it.
                if (old != null && old.kind == kind && old.lastStatus == status && old.revision == revision)
                    old.fuseEndsAt = Mathf.Min(old.fuseEndsAt, fuseEndsAt);
            }
            ShrineChestResult birth = hasBirth ? new ShrineChestResult {
                prefab = packet[40], lootKind = packet[41], chestType = packet[42], identifier = packet[43],
                flags = BitConverter.ToUInt16(packet, 44), x = position.x, y = position.y,
                z = BitConverter.ToSingle(packet, 46) } : old == null ? null : old.bossRewardChest;
            if (ClientRecoveryEnvironmentHeld())
            {
                bool affected = kind == EnvironmentMajor || kind == EnvironmentMinor || kind == EnvironmentObject
                    || kind == EnvironmentColumn
                    || (kind == EnvironmentPedestal && status == EnvironmentBroken)
                    || kind == EnvironmentChest && (hasBirth || status == EnvironmentOpened
                        || status == EnvironmentChestCarried || (packet[27] & 4) != 0
                        || status == EnvironmentBroken || status == EnvironmentChestFuseExploded
                        || status == EnvironmentChestMimicTransformed);
                if (!affected) return;
                if (old != null && (old.kind != kind || unchecked((int)(revision - old.revision)) <= 0)) return;
                DeferEnvironmentReplay(id, packet);
                environmentStates[id] = new EnvironmentState {
                    id = id, kind = kind, revision = revision, position = position,
                    hitPoints = hitPoints, fuseEndsAt = fuseEndsAt,
                    destroyed = status == EnvironmentBroken
                        || (kind == EnvironmentChest && (status == EnvironmentChestFuseExploded || status == EnvironmentChestMimicTransformed)),
                    lastStatus = status,
                    terminalTrigger = kind == EnvironmentDragunBridge && old != null && old.terminalTrigger,
                    coopChest = (packet[27] & 1) != 0, chestRevival = (packet[27] & 2) != 0,
                    truthChest = (packet[27] & 4) != 0,
                    bossRewardChest = birth,
                    bossRewardChestSpawned = old != null && old.bossRewardChestSpawned,
                    bossRewardChestInstance = old == null ? null : old.bossRewardChestInstance,
                    chestCarrySlot = packet[EnvironmentFlipDirectionOffset],
                    chestCarryToken = status == EnvironmentChestCarried ? BitConverter.ToUInt32(packet, 32) : 0u
                };
                return;
            }
            if (environmentStates.TryGetValue(id, out old))
            {
                if (old.kind != kind) return;
                if (kind == EnvironmentChest && old.lastStatus == EnvironmentChestCarried)
                {
                    if (status == EnvironmentChestCarried && !old.chestCarryApplied
                        && !pendingEnvironmentReplays.ContainsKey(id))
                    {
                        if (!EnvironmentReplayAllowed()) DeferEnvironmentReplay(id, packet, readyForUpdate: true);
                        else if (!TryReplayChestCarrySource(id, old.position)) DeferEnvironmentReplay(id, packet);
                    }
                    return;
                }
                // R87 column regression gate: a column's destroyed ledger entry is
                // the irreversible terminal. A *newer* cracked revision after a
                // broken one is a broken host/reorder artifact and must not
                // regress the client back to the cracked visual (the destruction
                // still owns collision/passable/debris). Columns share the
                // EnvironmentBroken ledger, so this is the only place the
                // cracked-after-broken ordering can be tightened without a
                // per-kind revision space.
                if (kind == EnvironmentColumn && old.destroyed && status == EnvironmentColumnCracked)
                {
                    environmentColumnRegressions++;
                    return;
                }
                if (unchecked((int)(revision - old.revision)) <= 0)
                {
                    // Retry a lost receipt, never a failed or deferred native application.
                    if (old.terminalApplied && revision == old.revision && status == old.lastStatus)
                        ConfirmEnvironmentApplied(packet);
                    if (revision == old.revision && status == old.lastStatus && old.replayOnSnapshotAt > 0f
                        && Time.unscaledTime >= old.replayOnSnapshotAt)
                    {
                        old.replayOnSnapshotAt = 0f;
                        DeferEnvironmentReplay(id, packet);
                    }
                    // ͬ版本的可信不可逆终态仍能结束遗留事务，但不得二次重放原生 Break。
                    if (revision == old.revision && old.destroyed && status == EnvironmentBroken
                        && kind >= EnvironmentMinor && kind <= EnvironmentObject)
                        ClearPendingEnvironmentRequestsForObject(id);
                    return;
                }
            }
            if (verboseLogs)
            {
                if (kind == EnvironmentTrap)
                    EnvironmentLogThrottled("trap-state", "Environment state id=" + id + " kind=" + kind
                        + " status=" + status + " revision=" + revision + " pos=" + position);
                else
                    LogBoth("Environment state id=" + id + " kind=" + kind + " status=" + status
                        + " revision=" + revision + " pos=" + position);
            }
            EnvironmentState state = new EnvironmentState { id = id, kind = kind, revision = revision,
                position = position, hitPoints = hitPoints, fuseEndsAt = fuseEndsAt,
                destroyed = status == EnvironmentBroken
                    || (kind == EnvironmentChest && (status == EnvironmentChestFuseExploded || status == EnvironmentChestMimicTransformed)),
                lastStatus = status,
                terminalTrigger = kind == EnvironmentDragunBridge && old != null && old.terminalTrigger,
                coopChest = (packet[27] & 1) != 0, chestRevival = (packet[27] & 2) != 0, truthChest = (packet[27] & 4) != 0,
                bossRewardChest = birth, bossRewardChestSpawned = old != null && old.bossRewardChestSpawned,
                bossRewardChestInstance = old == null ? null : old.bossRewardChestInstance };
            if (kind == EnvironmentChest && status == EnvironmentChestCarried)
            {
                state.chestCarrySlot = packet[EnvironmentFlipDirectionOffset];
                state.chestCarryToken = BitConverter.ToUInt32(packet, 32);
            }
            else if (kind == EnvironmentChest)
            {
                state.chestCarrySlot = old == null ? (byte)0 : old.chestCarrySlot;
                state.chestCarryToken = old == null ? 0u : old.chestCarryToken;
                state.chestCarryApplied = old != null && old.chestCarryApplied;
            }
            if (kind == EnvironmentTableSpawn && status == EnvironmentSpawned
                && !ReadFoldingTableSource(state, BitConverter.ToInt32(packet, 32))) return;
            // A newer accepted revision owns replay, even when it applies immediately.
            // Retaining the older packet would let the deferred drain undo this state.
            ClearPendingEnvironmentReplay(id);
            environmentStates[id] = state;
            if (kind == EnvironmentDragunBridge)
            {
                if (old != null && old.kind == kind)
                {
                    state.waitingDragunBridge = old.waitingDragunBridge;
                    state.dragunBridgeDiscoveryAt = old.dragunBridgeDiscoveryAt;
                }
                TryReplayDragunBridge(state);
                return;
            }
            // Alive synchronizes HP, not unacknowledged damage transactions.
            // Preserve object-wide cleanup for the existing non-Alive states.
            if (status != EnvironmentAlive)
                ClearPendingEnvironmentRequestsForObject(id, status == EnvironmentTruthChestUnsealed ? status : (byte)0);
            if (status == EnvironmentAlive && kind != EnvironmentMajor) return;
            if (!EnvironmentReplayAllowed())
            {
                DeferEnvironmentReplay(id, packet, readyForUpdate: true);
                return;
            }
            Component indexed = null;
            if (kind <= EnvironmentObject)
            {
                indexed = FindEnvironmentObject(id, kind, position, EnvironmentSourceState, indexedOnly: true);
                if (indexed == null)
                {
                    DeferEnvironmentReplay(id, packet, readyForUpdate: true);
                    return;
                }
            }
            if (kind == EnvironmentChest && !TryReplayBossRewardChestBirth(id))
            {
                DeferEnvironmentReplay(id, packet);
                return;
            }
            if (status == EnvironmentSpawned && kind == EnvironmentChest) return;
            if (status == EnvironmentSpawned && kind == EnvironmentTableSpawn)
            {
                if (!environmentKindWarm[EnvironmentTableSpawn]) DeferEnvironmentReplay(id, packet, readyForUpdate: true);
                else if (!TrySpawnFoldingTable(state)) DeferEnvironmentReplay(id, packet);
                else pendingEnvironmentStates.Remove(id);
                return;
            }
            if (status == EnvironmentOpened && kind == EnvironmentChest)
            {
                if (!TryReplayChestOpen(id, position)) DeferEnvironmentReplay(id, packet);
                else { pendingEnvironmentStates.Remove(id); ConfirmEnvironmentApplied(packet); }
                return;
            }
            if (kind == EnvironmentChest && IsChestFuseStatus(status))
            {
                if (!TryReplayChestFuse(id, position, status)) DeferEnvironmentReplay(id, packet);
                else { pendingEnvironmentStates.Remove(id); ConfirmEnvironmentApplied(packet); }
                return;
            }
            if (status == EnvironmentTriggered && kind == EnvironmentTrap)
            {
                if (!TryReplayEnvironmentState(packet)) DeferEnvironmentReplay(id, packet);
                else { pendingEnvironmentStates.Remove(id); ConfirmEnvironmentApplied(packet); }
                return;
            }
            if (status == EnvironmentAlive && kind == EnvironmentMajor)
            {
                if (!TryReplayMajorHitPoints(id, position, hitPoints, indexed)) DeferEnvironmentReplay(id, packet);
                else pendingEnvironmentStates.Remove(id);
                return;
            }
            if (!TryReplayEnvironmentState(packet, indexed, indexedOnly: true)) DeferEnvironmentReplay(id, packet);
            else ConfirmEnvironmentApplied(packet);
        }

        private bool TryReplayEnvironmentState(byte[] packet, Component target = null, bool indexedOnly = false)
        {
            int id = BitConverter.ToInt32(packet, 8);
            byte kind = packet[25];
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            if (kind == EnvironmentChest && packet[24] == EnvironmentChestCarried)
                return TryReplayChestCarrySource(id, position);
            if (kind == EnvironmentChest && packet[24] == EnvironmentTruthChestUnsealed)
                return TryReplayTruthChestUnseal(id);
            if (kind == EnvironmentChest && IsChestFuseStatus(packet[24]))
                return TryReplayChestFuse(id, position, packet[24]);
            if (kind == EnvironmentChest && packet[24] == EnvironmentBroken) return true;
            if (kind == EnvironmentChest && packet[24] == EnvironmentChestMimicTransformed)
                return TryReplayChestMimicTransformed(id, position);
            if (kind == EnvironmentPedestal && packet[24] == EnvironmentBroken)
                return TryReplayPedestalMimicTransformed(id, position);
            if (kind == EnvironmentTrap)
            {
                float lookupRefreshAt = trapIndexRefreshAt;
                BasicTrapController trap = FindTrap(id, position);
                if (trap != null)
                {
                    int curState = ChallengeTrapPhase != null ? Convert.ToInt32(ChallengeTrapPhase.GetValue(trap)) : 0;
                    int action = ClassifyBasicTrapReplayState(curState,
                        trap.triggerMethod == BasicTrapController.TriggerMethod.Timer);
                    if (action == 0) return true;
                    try
                    {
                        replayingTrap = true;
                        if (action == 2 && ChallengeTrapSetState != null && ChallengeTrapPhase != null)
                            ChallengeTrapSetState.Invoke(trap, new object[] { Enum.ToObject(ChallengeTrapPhase.FieldType, 0) });
                        trap.Trigger();
                        return true;
                    }
                    finally { replayingTrap = false; }
                }
                HangingObjectController hanging = FindHanging(id, position);
                if (hanging != null)
                {
                    try
                    {
                        replayingTrap = true;
                        if (CallHangingFall(hanging))
                        {
                            EnvironmentLogThrottled("hanging-replay", "Environment replay id=" + id
                                + " hanging fall index=" + packet[EnvironmentFlipDirectionOffset]);
                            return true;
                        }
                    }
                    finally { replayingTrap = false; }
                }
                ForgeCrushDoorController crushDoor = FindCrushDoor(id, position, lookupRefreshAt);
                if (crushDoor != null)
                {
                    try { replayingTrap = true; return TryStartCrushDoor(crushDoor); }
                    finally { replayingTrap = false; }
                }
                MineCartSwitch mineSwitch = FindMineCartSwitch(id, position, lookupRefreshAt);
                bool altState;
                if (mineSwitch != null && TryDecodeMineCartSwitchDirection(packet[EnvironmentFlipDirectionOffset], out altState))
                    return ApplyMineCartSwitchRoomState(mineSwitch, altState);
                ForgeFlamePipeController flamePipe = FindFlamePipe(id, position, lookupRefreshAt);
                if (flamePipe != null) return TryBurstFlamePipe(flamePipe);
                BrazierController brazier = FindBrazier(id, position, lookupRefreshAt);
                bool brazierBreak;
                float bx, by;
                if (brazier != null && TryDecodeBrazierAction(packet[EnvironmentFlipDirectionOffset], out brazierBreak, out bx, out by))
                {
                    try
                    {
                        replayingTrap = true;
                        return brazierBreak ? ApplyBrazierBreak(brazier) : ApplyBrazierFlip(brazier, new Vector2(bx, by), false);
                    }
                    finally { replayingTrap = false; }
                }
                AlarmMushroom alarm = FindAlarmMushroom(id, position, lookupRefreshAt);
                if (alarm != null) return TryReplayAlarmMushroomVisuals(alarm);
                SimpleSecretRoomTrigger secretSwitch = FindSimpleSecretSwitch(id, position);
                if (secretSwitch != null) return ApplySimpleSecretSwitch(secretSwitch);
                InteractableDoorController interactableDoor = FindInteractableDoor(id, position);
                if (interactableDoor != null) return ApplyInteractableDoor(interactableDoor);
                ComplexSecretRoomTrigger complexSecret = FindComplexSecretTrigger(id, position);
                if (complexSecret != null) return ApplyComplexSecretTrigger(complexSecret);
                BabyDragunJailController jail = FindBabyDragunJail(id, position);
                int jailEaten;
                bool jailReleased;
                if (jail != null && TryDecodeBabyDragunJailAction(packet[EnvironmentFlipDirectionOffset], out jailEaten, out jailReleased))
                    return ApplyBabyDragunJailState(jail, jailEaten, jailReleased);
                int bridgeGen;
                if (TryDecodeInvisibleBridgeGeneration(packet[EnvironmentFlipDirectionOffset], out bridgeGen))
                {
                    InvisibleBridgeMaker bridge = FindInvisibleBridge(id, position);
                    if (bridge != null) return ApplyClientInvisibleBridge(bridge, id, bridgeGen);
                }
                if (packet[EnvironmentFlipDirectionOffset] == GungeonEggActionHatch)
                {
                    GungeonEggItem egg = FindGungeonEgg(id, position);
                    if (egg != null) return TryReplayGungeonEggHatch(egg);
                }
                return false;
            }
            if (kind == EnvironmentColumn)
            {
                // Columns use a dedicated find (not the generic index); replay
                // applies only visual/collision/passable/debris, never the native
                // Destroyed branch's Exploder.Explode (the damage authority).
                byte columnStatus = packet[24];
                BreakableColumn column = FindColumn(id, position);
                if (column == null) return false;
                return ReplayColumnState(column, columnStatus);
            }
            if (target == null) target = FindEnvironmentObject(id, kind, position, EnvironmentSourceState, indexedOnly);
            if (verboseLogs)
                EnvironmentLogThrottled("env-target", "Environment target id=" + id + " kind=" + kind + " found=" + (target != null));
            if (target == null) return false;
            try
            {
                replayingEnvironment = true;
                if (kind == EnvironmentMinor)
                {
                    MinorBreakable minor = (MinorBreakable)target;
                    bool goop = minor.goopsOnBreak;
                    if (!PrepareKickableBreak(minor, position)) return false;
                    // The host's fairy (if any) arrives through enemy sync; a
                    // local replay must not roll its own pot-fairy spawn.
                    bool fairy = minor.canSpawnFairy;
                    minor.canSpawnFairy = false;
                    try { minor.Break(); }
                    finally
                    {
                        minor.canSpawnFairy = fairy;
                        if (!minor.IsBroken) minor.goopsOnBreak = goop;
                    }
                    return minor.IsBroken;
                }
                else if (kind == EnvironmentMajor)
                {
                    MajorBreakable major = (MajorBreakable)target;
                    if (major.IsDestroyed) return true;
                    Chest chest = major.GetComponent<Chest>();
                    if (BossRewardChestSpawning(chest)) return false;
                    if (chest != null && ChangeCoopChest(chest, environmentStates[id].coopChest).routine != null) return false;
                    replayingCoopChestBreak = chest != null && environmentStates[id].chestRevival;
                    Vector2? direction = null;
                    if (packet[24] == EnvironmentBroken && packet[26] == 1)
                        direction = ClampMajorBreakDirection(new Vector2(BitConverter.ToSingle(packet, 32), BitConverter.ToSingle(packet, 36)));
                    major.Break(direction ?? position - (Vector2)target.transform.position);
                    return major.IsDestroyed;
                }
                else if (kind == EnvironmentObject)
                    ((BreakableObject)target).Break();
                return true;
            }
            catch (Exception e) { LogBoth("Environment replay failed: " + e.Message); return false; }
            finally { replayingEnvironment = false; replayingCoopChestBreak = false; }
        }

        private Component FindEnvironmentObject(int id, byte kind, Vector2 position, byte source, bool indexedOnly = false)
        {
            if (id <= 0 || !EnvironmentSceneReady()) return null;
            ProfileLookup();
            // 诊断（第 22 轮）：本次查找是谁发起的（ENV-MISS 里打 src=…），用于把"同一个 id 反复 miss"
            // 直接定位到调用者，而不用再靠排除法。
            environmentResolveSource = source;
            // 这一次查找的现场（给 `LogEnvironmentResolveMiss` 读）：列表里有多少活体、最近的活体多远、
            // 索引里那个 id 是否曾因"活体不符"被剔除。都是标量写入，不分配。
            environmentResolveListLive = 0;
            environmentResolveNearestX1000 = -1;
            environmentResolveIndexStale = false;
            environmentResolveCacheExpired = false;
            // A recent miss is cached briefly so a retry storm cannot rescan
            // the whole scene for an object that no longer exists.  The entry
            // expires so an object created later is still discoverable.  Table
            // flips skip it: a table can legitimately appear right after a
            // floor load and must be matched on the next retry, not 0.5s later.
            if (kind != EnvironmentTableSpawn)
            {
                float missingUntil;
                if (environmentIndexMissingUntil.TryGetValue(id, out missingUntil))
                {
                    if (Time.unscaledTime < missingUntil) { environmentIndexMisses++; return null; }
                    environmentResolveCacheExpired = true;
                    environmentIndexMissingUntil.Remove(id);
                }
            }

            Component indexed;
            if (environmentIndex.TryGetValue(id, out indexed))
            {
                if (IsLiveEnvironmentTarget(indexed, id, kind)) { environmentIndexHits++; return indexed; }
                environmentIndex.Remove(id);
                environmentIndexStale++;
                environmentResolveIndexStale = true;   // 诊断：这个 id 曾进过索引、但被判"活体不符"
            }
            if (indexedOnly) return null;

            // The cached per-floor lists first: this is the path every request
            // actually takes, and it must not walk the scene graph.
            Component found = SearchEnvironmentLists(id, kind, position);
            if (found != null)
            {
                IndexEnvironmentObject(id, found);
                environmentIndexHits++;
                return found;
            }

            // Miss: the object may have been created after the list was built
            // (or this is the first lookup of the floor).  Rebuilding walks the
            // scene graph once per kind, so it is rate limited rather than run
            // per request - a request storm for a vanished object used to cost
            // a full scene scan each time.
            bool budgetBlocked;
            if (EnvironmentIndexRebuild(kind, EnvironmentIndexRebuildSeconds, out budgetBlocked))
            {
                found = SearchEnvironmentLists(id, kind, position);
                if (found != null)
                {
                    IndexEnvironmentObject(id, found);
                    environmentIndexHits++;
                    return found;
                }
            }
            if (budgetBlocked)
            {
                // Out of frame budget, not a miss: leave the request pending so
                // the next frame can still resolve it, and do not poison the
                // negative cache with an answer we never looked for.
                environmentIndexMisses++;
                return null;
            }

            if (kind != EnvironmentTableSpawn)
            {
                if (environmentIndexMissingUntil.Count >= EnvironmentMissingCacheCapacity)
                    environmentIndexMissingUntil.Clear();
                environmentIndexMissingUntil[id] = Time.unscaledTime + EnvironmentMissingCacheSeconds;
            }
            environmentIndexMisses++;
            LogEnvironmentResolveMiss(id, kind, position);
            return null;
        }

        // One scene walk for the kind that actually missed, kept for the whole
        // floor.  Unity object references go null when the object is destroyed,
        // so entries are pruned on use instead of needing destroy
        // notifications.
        private bool EnvironmentIndexRebuild(byte kind, float cooldown)
        {
            bool budgetBlocked;
            return EnvironmentIndexRebuild(kind, cooldown, out budgetBlocked);
        }

        private static void EnvironmentObjectStarted(Component __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return;
            MinorBreakable minor = __instance as MinorBreakable;
            MajorBreakable major = __instance as MajorBreakable;
            BreakableObject breakable = __instance as BreakableObject;
            FlippableCover table = __instance as FlippableCover;
            if (minor == null && major == null && breakable == null && table == null) return;
            if (!plugin.environmentSceneObjects.Add(__instance)) return;
            if (minor != null) plugin.minorList.Add(minor);
            else if (major != null) plugin.majorList.Add(major);
            else if (breakable != null) plugin.breakableList.Add(breakable);
            else plugin.tableList.Add(table);
            plugin.environmentIndexMissingUntil.Clear();
        }

        private bool EnvironmentIndexRebuild(byte kind, float cooldown, out bool budgetBlocked)
        {
            budgetBlocked = false;
            if (kind >= environmentKindWarm.Length) return false;
            float now = Time.unscaledTime;
            if (now < environmentKindNextRebuildAt[kind]) return false;
            if (!EnvironmentScanAllowed())
            {
                budgetBlocked = true;
                return false;
            }
            environmentKindNextRebuildAt[kind] = now + cooldown;
            bool cold = !environmentKindWarm[kind];
            environmentKindWarm[kind] = true;
            environmentIndexRebuilds++;
            environmentSceneObjects.RemoveWhere(item => item == null);
            if (cold) environmentIndexScans++;
            if (kind == EnvironmentMinor)
            {
                if (cold) CollectEnvironmentSceneObjects(minorList);
                minorList.RemoveAll(item => item == null);
                environmentFrozenIdLiveScratch.Clear();
                foreach (MinorBreakable item in minorList)
                    if (item != null)
                    {
                        environmentFrozenIdLiveScratch.Add(item.GetInstanceID());
                        FreezeEnvironmentId(EnvironmentMinor, item);
                    }
                PruneFrozenEnvironmentIds(EnvironmentMinor);
            }
            else if (kind == EnvironmentMajor)
            {
                if (cold) CollectEnvironmentSceneObjects(majorList);
                majorList.RemoveAll(item => item == null);
                environmentFrozenIdLiveScratch.Clear();
                foreach (MajorBreakable item in majorList)
                    if (item != null)
                    {
                        environmentFrozenIdLiveScratch.Add(item.GetInstanceID());
                        FreezeEnvironmentId(EnvironmentMajor, item);
                    }
                PruneFrozenEnvironmentIds(EnvironmentMajor);
            }
            else if (kind == EnvironmentObject)
            {
                if (cold) CollectEnvironmentSceneObjects(breakableList);
                breakableList.RemoveAll(item => item == null);
                environmentFrozenIdLiveScratch.Clear();
                foreach (BreakableObject item in breakableList)
                    if (item != null)
                    {
                        environmentFrozenIdLiveScratch.Add(item.GetInstanceID());
                        FreezeEnvironmentId(EnvironmentObject, item);
                    }
                PruneFrozenEnvironmentIds(EnvironmentObject);
            }
            else if (kind == EnvironmentTableSpawn)
            {
                if (cold) CollectEnvironmentSceneObjects(tableList);
                tableList.RemoveAll(item => item == null);
            }
            // R6-P14 (plan 9.4 step 6 "index updates by dirty marks, not full walks"):
            // the same single scene walk that fills the list also seeds the id -> object
            // index, so the first lookup of any object of this kind is a dictionary hit
            // instead of a linear walk that recomputes EnvironmentId - and therefore a
            // room lookup - for every element.  Measured list-walk items are reported next
            // to the seeded entries, so the saving is a number, not a claim.
            // R4 诊断：本层该 kind 的冻结表刚建齐 —— 三类都重建过之后打一次 ENV-IDS（每层一次）。
            environmentKindsRebuiltMask |= (byte)(1 << kind);
            if (!environmentIdsDumped && (environmentKindsRebuiltMask & 0x0e) == 0x0e)
            {
                environmentIdsDumped = true;
                environmentIdsWarmPending = false;
                DumpEnvironmentIds(false);
            }
            SeedEnvironmentKindIndex(kind);
            return true;
        }

        private void CollectEnvironmentSceneObjects<T>(List<T> target) where T : Component
        {
            foreach (T item in target) environmentSceneObjects.Remove(item);
            target.Clear();
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null && gm.Dungeon.data.rooms != null)
                foreach (RoomHandler room in gm.Dungeon.data.rooms)
                    if (room.hierarchyParent != null)
                        foreach (T item in room.hierarchyParent.GetComponentsInChildren<T>(true))
                            if (item != null && environmentSceneObjects.Add(item)) target.Add(item);
            foreach (T item in UnityEngine.Object.FindObjectsOfType<T>())
                if (item != null && environmentSceneObjects.Add(item)) target.Add(item);
        }

        private void FreezeGeneratedEnvironmentIdentities()
        {
            // Native Break may move a prop before its postfix publishes. Register the
            // completed scene, including inactive rooms, before gameplay can do that.
            CollectEnvironmentSceneObjects(minorList);
            CollectEnvironmentSceneObjects(majorList);
            CollectEnvironmentSceneObjects(breakableList);
            CollectEnvironmentSceneObjects(tableList);
            foreach (MinorBreakable item in minorList) FreezeEnvironmentId(EnvironmentMinor, item);
            foreach (MajorBreakable item in majorList) FreezeEnvironmentId(EnvironmentMajor, item);
            foreach (BreakableObject item in breakableList) FreezeEnvironmentId(EnvironmentObject, item);
            foreach (FlippableCover item in tableList) TableId(item);
            if (StaticReferenceManager.AllChests != null)
            {
                for (int i = 0; i < StaticReferenceManager.AllChests.Count; i++)
                    FreezeEnvironmentId(EnvironmentChest, StaticReferenceManager.AllChests[i]);
            }
            RewardPedestal[] pedestals = UnityEngine.Object.FindObjectsOfType<RewardPedestal>();
            for (int i = 0; i < pedestals.Length; i++)
                FreezeEnvironmentId(EnvironmentPedestal, pedestals[i]);
            environmentIndexMissingUntil.Clear();
            for (byte kind = EnvironmentMinor; kind <= EnvironmentTableSpawn; kind++)
            {
                environmentKindWarm[kind] = true;
                SeedEnvironmentKindIndex(kind);
            }
            LogBoth("DUNGEON-OBJECTS registered minor=" + minorList.Count + " major=" + majorList.Count
                + " breakable=" + breakableList.Count + " tables=" + tableList.Count);
        }

        private void SeedEnvironmentKindIndex(byte kind)
        {
            int seeded = 0;
            if (kind == EnvironmentMinor)
            {
                for (int i = 0; i < minorList.Count; i++)
                {
                    MinorBreakable item = minorList[i];
                    if (item == null) continue;
                    if (IndexEnvironmentObject(EnvironmentId(kind, item), item)) seeded++;
                }
            }
            else if (kind == EnvironmentMajor)
            {
                for (int i = 0; i < majorList.Count; i++)
                {
                    MajorBreakable item = majorList[i];
                    if (item == null || IsExcludedMajorBreakable(item)) continue;
                    if (IndexEnvironmentObject(EnvironmentId(kind, item), item)) seeded++;
                }
            }
            else if (kind == EnvironmentObject)
            {
                for (int i = 0; i < breakableList.Count; i++)
                {
                    BreakableObject item = breakableList[i];
                    if (item == null) continue;
                    if (IndexEnvironmentObject(EnvironmentId(kind, item), item)) seeded++;
                }
            }
            else if (kind == EnvironmentTableSpawn)
            {
                for (int i = 0; i < tableList.Count; i++)
                {
                    FlippableCover item = tableList[i];
                    if (item == null) continue;
                    if (IndexEnvironmentObject(TableId(item), item))
                    {
                        environmentTableIdByInstance[item.GetInstanceID()] = TableId(item);
                        seeded++;
                    }
                }
            }
            environmentIdIndexSeeded += seeded;
        }

        // 解析失败**为什么**失败：每个 id 只记一行、全局最多 `EnvironmentMissLogCap` 行。
        // 第 18 轮的 `ENV-RESOLVE` 只说明"这一端没解析出来"，这行把原因钉死：
        //   ledgerDestroyed=1 ⇒ 这个 id 在本端台账里已经终态（对象早被销毁，请求是陈旧的）；
        //   indexStale=1     ⇒ 索引里曾有过它、但 `IsLiveEnvironmentTarget` 判活体不符（漂移的典型形状）；
        //   missingCache=1   ⇒ 命中"最近 miss"的负缓存（0.5 秒内不重扫）；
        //   listLive=0       ⇒ 同类活体一个都没有；nearest=none ⇒ 3 单位内没有活体。
        private void LogEnvironmentResolveMiss(int id, byte kind, Vector2 position)
        {
            environmentResolveMisses++;
            if (environmentMissLoggedIds.Count >= EnvironmentMissLogCap || environmentMissLoggedIds.Contains(id)) return;
            environmentMissLoggedIds.Add(id);
            EnvironmentState state;
            bool ledgerDestroyed = environmentStates.TryGetValue(id, out state) && state != null && state.destroyed;
            // 诊断修正（第 20 轮）：旧字段读的是"尾部分支刚写进缓存"，恒为 1、没有信息量；
            // 真正要报的是"这条 id 曾有过负缓存条目、但已经过期"（= 重试间隔超过 0.5s 的缓存窗口）。
            bool cacheExpired = environmentResolveCacheExpired;
            float nearest = environmentResolveNearestX1000 < 0 ? -1f : environmentResolveNearestX1000 / 1000f;
            LogBoth("ENV-MISS id=" + id + " kind=" + kind + " src=" + EnvironmentSourceName(environmentResolveSource)
                + " ledgerDestroyed=" + (ledgerDestroyed ? 1 : 0)
                + " indexStale=" + (environmentResolveIndexStale ? 1 : 0)
                + " cacheExpired=" + (cacheExpired ? 1 : 0)
                + " listLive=" + environmentResolveListLive + " nearest="
                + (nearest < 0f ? "none" : nearest.ToString("0.###")));
            DumpEnvironmentIdDetail(id, kind, position);
        }

        // 第 27 轮诊断（只读、有界）：把 miss 现场逐实例点名 —— 本端这一层、这个 kind 的活体里
        // **离 miss 位置 8 单位内**的最多 6 具，逐条打 `实例 id:冻结 id@x,y`，并给出总数/重复 id 数/
        // 冻结表条数/"同一具被登记两次"的判据（liveFrozen 与 frozen 的差）。
        // 为什么必须这样（F.168 ⑯/⑲ 只能靠它定案）：
        //   ① 请求带的 id 与主机同一具实例的冻结 id 是否**分叉** ⇒ 看最近活体各自的 id 即可判定
        //      （若最近那具的位置就是请求位置、而它的 id ≠ missId，分叉成立且两个值都在手上）；
        //   ② `ENV-IDS` 里的**重复 id** 是"同一具登记两次"（旧键未清）还是"两具撞哈希" ⇒ 看 `dups` 与
        //      `live`/`frozen` 三个数即可区分。
        // 上限：调用点已按 id 限流（`environmentMissLoggedIds`，每层 ≤8 条），且本函数不分配新集合。
        private void DumpEnvironmentIdDetail(int missId, byte kind, Vector2 position)
        {
            environmentIdDetailDumps++;
            environmentIdDetailSeen.Clear();
            environmentIdDetailDupes.Clear();
            int live = 0, liveFrozen = 0, frozenForKind = 0, sameId = 0, near = 0;
            foreach (KeyValuePair<int, FrozenEnvironmentId> pair in environmentFrozenIdByInstance)
                if (pair.Value != null && pair.Value.kind == kind && pair.Value.id > 0) frozenForKind++;
            StringBuilder sb = new StringBuilder(160);
            if (kind == EnvironmentMinor)
            {
                for (int i = 0; i < minorList.Count; i++)
                    NoteEnvironmentIdDetail(minorList[i], missId, kind, position, sb,
                        ref live, ref liveFrozen, ref sameId, ref near);
            }
            else if (kind == EnvironmentMajor)
            {
                for (int i = 0; i < majorList.Count; i++)
                    NoteEnvironmentIdDetail(majorList[i], missId, kind, position, sb,
                        ref live, ref liveFrozen, ref sameId, ref near);
            }
            else if (kind == EnvironmentObject)
            {
                for (int i = 0; i < breakableList.Count; i++)
                    NoteEnvironmentIdDetail(breakableList[i], missId, kind, position, sb,
                        ref live, ref liveFrozen, ref sameId, ref near);
            }
            else if (kind == EnvironmentTableSpawn)
            {
                for (int i = 0; i < tableList.Count; i++)
                    NoteEnvironmentIdDetail(tableList[i], missId, kind, position, sb,
                        ref live, ref liveFrozen, ref sameId, ref near);
            }
            LogBoth("ENV-IDS-DETAIL floor=" + myFloor + " kind=" + kind + " missId=" + missId
                + " missAt=(" + position.x.ToString("0.#") + "," + position.y.ToString("0.#") + ")"
                + " live=" + live + " frozen=" + frozenForKind + " liveFrozen=" + liveFrozen
                + " sameId=" + sameId + " dups=" + environmentIdDetailDupes.Count
                + " near8=[" + sb.ToString() + "]");
        }

        // 逐实例取数（`DumpEnvironmentIdDetail` 的循环体；`ref` 累计，不分配）。
        // 冻结值**直接查表**而不调 `FrozenEnvironmentIdOf`：后者会累加 `environmentFrozenIdHits`，
        // 诊断不该改产品的计数器读数。
        private void NoteEnvironmentIdDetail(Component item, int missId, byte kind, Vector2 position,
            StringBuilder sb, ref int live, ref int liveFrozen, ref int sameId, ref int near)
        {
            if (item == null || item.transform == null) return;
            live++;
            FrozenEnvironmentId frozen;
            if (environmentFrozenIdByInstance.TryGetValue(item.GetInstanceID(), out frozen)
                && frozen != null && frozen.kind == kind && frozen.id > 0) liveFrozen++;
            int id = EnvironmentId(kind, item);
            if (id == missId) sameId++;
            if (!environmentIdDetailSeen.Add(id) && !environmentIdDetailDupes.Contains(id))
                environmentIdDetailDupes.Add(id);
            Vector3 p = item.transform.position;
            if (((Vector2)p - position).sqrMagnitude > EnvironmentIdDetailNearSq) return;
            if (near >= EnvironmentIdDetailNearCap) return;
            near++;
            sb.Append(' ').Append(item.GetInstanceID()).Append(':').Append(id)
              .Append('@').Append(p.x.ToString("0.#")).Append(',').Append(p.y.ToString("0.#"));
        }

        private Component SearchEnvironmentLists(int id, byte kind, Vector2 position)
        {
            if (kind >= environmentKindWarm.Length || !environmentKindWarm[kind]) return null;
            if (kind == EnvironmentMinor)
            {
                // Frozen IDs survive native drift. A missing prop must never
                // resolve to its neighbor; distance is diagnostic only.
                float distance = 3f;
                for (int i = 0; i < minorList.Count; i++)
                {
                    MinorBreakable item = minorList[i];
                    if (item == null) { environmentSceneObjects.Remove(item); minorList.RemoveAt(i--); continue; }
                    environmentListWalkItems++;
                    if (EnvironmentId(kind, item) == id) return item;
                    if (!item.enabled || item.IsBroken) continue;
                    environmentResolveListLive++;
                    float d = ((Vector2)item.transform.position - position).sqrMagnitude;
                    if (d <= distance * distance)
                    {
                        distance = Mathf.Sqrt(d);
                        environmentResolveNearestX1000 = (int)(distance * 1000f);
                    }
                }
                return null;
            }
            if (kind == EnvironmentMajor)
            {
                for (int i = 0; i < majorList.Count; i++)
                {
                    MajorBreakable item = majorList[i];
                    if (item == null) { environmentSceneObjects.Remove(item); majorList.RemoveAt(i--); continue; }
                    if (IsExcludedMajorBreakable(item)) continue;
                    environmentListWalkItems++;
                    environmentResolveListLive++;
                    if (EnvironmentId(kind, item) == id) return item;
                }
                return null;
            }
            if (kind == EnvironmentObject)
            {
                for (int i = 0; i < breakableList.Count; i++)
                {
                    BreakableObject item = breakableList[i];
                    if (item == null) { environmentSceneObjects.Remove(item); breakableList.RemoveAt(i--); continue; }
                    environmentListWalkItems++;
                    environmentResolveListLive++;
                    if (EnvironmentId(kind, item) == id) return item;
                }
                return null;
            }
            if (kind == EnvironmentTableSpawn)
            {
                // Pushed tables drift arbitrarily far from the last published
                // pose, so the id match does the identity work and position is
                // only a tie-breaker between same-id candidates.
                FlippableCover nearest = null;
                FlippableCover anyMatch = null;
                float distance = float.MaxValue;
                for (int i = 0; i < tableList.Count; i++)
                {
                    FlippableCover cover = tableList[i];
                    if (cover == null) { environmentSceneObjects.Remove(cover); tableList.RemoveAt(i--); continue; }
                    // 诊断修正（第 20 轮）：桌分支此前不给 `listLive` 计数 ⇒ ENV-MISS 里桌类恒报 0。
                    // （`environmentListWalkItems` 在桌分支依旧不计：那是既有读数口径，不改。）
                    environmentResolveListLive++;
                    if (TableId(cover) != id) continue;
                    if (anyMatch == null) anyMatch = cover;
                    float d = ((Vector2)cover.transform.position - position).sqrMagnitude;
                    if (d <= distance) { distance = d; nearest = cover; }
                }
                if (nearest != null && distance <= 1.5f * 1.5f) return nearest;
                return anyMatch;
            }
            return null;
        }

        private static bool IsLiveEnvironmentTarget(Component target, int id, byte kind)
        {
            if (target == null) return false;
            MinorBreakable minor = target as MinorBreakable;
            if (minor != null) return kind == EnvironmentMinor && EnvironmentId(EnvironmentMinor, minor) == id;
            MajorBreakable major = target as MajorBreakable;
            if (major != null) return kind == EnvironmentMajor && EnvironmentId(EnvironmentMajor, major) == id;
            BreakableObject obj = target as BreakableObject;
            if (obj != null) return kind == EnvironmentObject && EnvironmentId(EnvironmentObject, obj) == id;
            FlippableCover cover = target as FlippableCover;
            if (cover != null) return kind == EnvironmentTableSpawn && TableId(cover) == id;
            BasicTrapController trap = target as BasicTrapController;
            if (trap != null) return kind == EnvironmentTrap && EnvironmentId(EnvironmentTrap, trap) == id;
            // D-1（第 22 轮裁定）：悬挂物（吊灯/塌方）也归 kind=6，必须能被身份判定认出来，
            // 否则它的触发状态在索引/负缓存里都会被判"活体不符"。
            HangingObjectController hanging = target as HangingObjectController;
            if (hanging != null) return kind == EnvironmentTrap && EnvironmentId(EnvironmentTrap, hanging) == id;
            return false;
        }

        private bool IndexEnvironmentObject(int id, Component component)
        {
            if (id <= 0 || component == null) return false;
            if (environmentIndex.Count >= EnvironmentIndexCapacity) environmentIndex.Clear();
            environmentIndex[id] = component;
            return true;
        }

        // R6-P14: a table that our own flip moved gets a dirty index update - the id is a
        // function of the pose, so the pre-move entry is dead the moment the body moves.
        // Before this, the stale entry was only discovered on the next lookup of the old id
        // (counted as environmentIndexStale) and the new id waited for a scene rebuild.
        private string DescribeEnvironmentIndex()
        {
            return "hit" + environmentIndexHits + "/ms" + environmentIndexMisses + "/st" + environmentIndexStale
                + ":rb" + environmentIndexRebuilds + "/sc" + environmentIndexScans
                + ":seed" + environmentIdIndexSeeded + ":walk" + environmentListWalkItems
                + ":tre" + environmentTableReindexes
                + ":live" + environmentIndex.Count
                // 身份锚定的读数：`fz` = 本层冻结了几个对象、`fzHit` = 有多少次命中冻结值、
                // `fzP` = 重建时清掉多少、`fzOv` = 容量溢出次数（应为 0）、`rmiss` = 解析 miss 次数。
                + ":fz" + environmentFrozenIdByInstance.Count + "/" + environmentFrozenIdHits
                + ":fzP" + environmentFrozenIdPruned + ":fzOv" + environmentFrozenIdOverflows
                + ":rmiss" + environmentResolveMisses
                // 第 20 轮新增：`trk` = 推桌上报器迁移过的键数（R1 生效的直接证据）、
                // `rgive` = 排队重放被掐掉的热循环次数（R3）。
                + ":trk" + tableReKeys + ":rgive" + environmentReplaysGaveUp
                // 第 22 轮：`tfr` = 排空循环里被改写 id 后成功处理的翻桌包数（R4b 生效的直接证据）、
                // `tfg` = 翻桌包被放弃的条数（R4c）。
                + ":tfr" + tableFlipsReKeyed + ":tfg" + tableFlipsGaveUp
                // 第 22 轮：`idsSkip` = 因为扫描预算一直不够而"带 skipped=budget 照打"的层数。
                + ":idsSkip" + environmentIdsDumpSkips
                // 第 26 轮：**环境请求（client→host）链路**的定向读数 —— 用于定位"客户端打碎物件在某端不收敛"
                // （environment 档稳定红）。`rsnd`=重发次数、`rept`=过期次数、`rack`=收到 ACK 次数、
                // `runk`=host 回 Unknown、`radm`=host 受理并应用（含去重）、`rdup`=重复请求数、`rackS`=host 发出 ACK 数。
                + ":r" + environmentRequestRetries + ":rept" + environmentRequestExpired
                + ":rq" + environmentRequestsApplied + ":rdup" + environmentRequestDuplicates
                + ":radm" + environmentRequestsDeferred + ":runk" + environmentRequestUnknown
                + ":rack" + environmentRequestAcks + ":rackS" + environmentAcksSent
                // 第 26 轮追加：把 Unknown 的**两个来源**分开 —— `runkN`=受理期"查不到/已终态"直接回 Unknown
                // （`ReplyEnvironmentTerminalState` 的非终态分支，`environmentUnknownReplies`）、
                // `rstale`=隔离重检（epoch/floor/generation 不匹配）、`rnoWork`=受理期"无需干活"命中次数。
                + ":runkN" + environmentUnknownReplies + ":rnwBusy" + environmentResolveBusyReplies + ":idd" + environmentIdDetailDumps + ":rstale" + environmentRequestsStale
                + ":rnoWork" + environmentTerminalAtAdmission
                // 第 26 轮：`rnwMiss` = `AnswersWithoutWork` 因**负缓存**命中的次数（对象其实还在、只是漂移）
                // —— 若这数 >0 且 Unknown 与之吻合，即坐实"漂移物体被毒化"这条根因。
                + ":rnwMiss" + environmentNoWorkMissingCache;
        }

        private void ReindexTableAfterMove(FlippableCover cover)
        {
            if (cover == null) return;
            int id = TableId(cover);
            // Movement does not invalidate identity. Refresh only the lookup entry.
            if (id > 0 && IndexEnvironmentObject(id, cover)) environmentTableReindexes++;
        }

        private bool ReadFoldingTableSource(EnvironmentState state, int wire)
        {
            FoldingTableItem item = ReadActiveItem(wire) as FoldingTableItem;
            if (item == null || item.TableToSpawn == null) return false;
            state.tableSourceWire = wire;
            state.tablePrefab = item.TableToSpawn;
            return true;
        }

        private bool TrySpawnFoldingTable(EnvironmentState state)
        {
            int id = state.id;
            Vector2 position = state.position;
            // Repeated births match the same table even after a push. A nearby scene table is not it.
            if (!environmentKindWarm[EnvironmentTableSpawn])
            {
                if (!EnvironmentIndexRebuild(EnvironmentTableSpawn, EnvironmentIndexRebuildSeconds)) return false;
            }
            else if (!EnvironmentScanAllowed()) return false;
            int replicaTables = 0;
            foreach (FlippableCover tableCover in tableList)
            {
                if (tableCover == null) continue;
                if (TableId(tableCover) == id) return true;
                if (tableCover.name.StartsWith("EtgmReplicaTable")) replicaTables++;
            }
            if (replicaTables >= 4)
            {
                LogBoth("Environment table spawn capped at " + replicaTables + " replica tables.");
                return true;
            }
            GameObject go = UnityEngine.Object.Instantiate(state.tablePrefab.gameObject, position, Quaternion.identity);
            // Mark this as a network replica: the cap below must only ever
            // limit replicas we spawned, never the floor's own native tables
            // (whose names are asset-defined and would not match anyway).
            go.name = "EtgmReplicaTable";
            FlippableCover cover = go.GetComponent<FlippableCover>();
            if (cover == null) return false;
            if (environmentSceneObjects.Add(cover)) tableList.Add(cover);
            RoomHandler room = null;
            try
            {
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
                    room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(position.ToIntVector2(VectorConversions.Floor));
            }
            catch { }
            if (room == null) { UnityEngine.Object.Destroy(go); LogBoth("Environment table spawn deferred: room unavailable at " + position); return false; }
            try
            {
                room.RegisterInteractable(cover);
                cover.ConfigureOnPlacement(room);
                SpeculativeRigidbody body = go.GetComponentInChildren<SpeculativeRigidbody>();
                if (body != null)
                {
                    body.Initialize();
                    OnTeleportedObstacleReinitialized(body);
                }
                if (cover.sprite == null || cover.spriteAnimator == null)
                    cover.Start();
            }
            catch { return false; }
            if (cover.sprite == null || cover.spriteAnimator == null) return false;
            environmentTableIdByInstance[cover.GetInstanceID()] = id;
            IndexEnvironmentObject(id, cover);
            return true;
        }

        // The authoritative creation of a *room object* that an active item asked for (R9.9, profile 9).
        // It is the same object the item's own `DoEffect` creates and it is made with the same calls the
        // item makes (instantiate the item's own prefab at the resolved cell, register it as the room's
        // interactable, configure it on placement, initialize its body, register the overlapping
        // ghost-collision exceptions), and it is then published through the *existing* environment
        // contract: the same ledger entry, the same kind and the same stable id the flip and break paths
        // already use.  That is the point of the profile - the created object is a first-class member of
        // the contract from the moment it exists, not a special case with its own channel.
        private FlippableCover SpawnFoldingTableAuthoritative(Vector2 cell, FoldingTableItem asset)
        {
            int wire = ActiveItemWireId(asset.PickupObjectId);
            if (wire < 0) return null;
            GameObject go;
            try { go = UnityEngine.Object.Instantiate(asset.TableToSpawn.gameObject, cell, Quaternion.identity); }
            catch (Exception error)
            {
                LogBoth("Authoritative room object instantiate failed: " + error.Message);
                return null;
            }
            FlippableCover cover = go.GetComponent<FlippableCover>();
            if (cover == null)
            {
                UnityEngine.Object.Destroy(go);
                LogBoth("Authoritative room object failed: the item's own prefab is not a folding table");
                return null;
            }
            RoomHandler room = null;
            try
            {
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                if (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
                    room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell.ToIntVector2(VectorConversions.Floor));
            }
            catch { }
            if (room == null)
            {
                UnityEngine.Object.Destroy(go);
                LogBoth("Authoritative room object failed: no room at " + cell);
                return null;
            }
            try
            {
                room.RegisterInteractable(cover);
                cover.ConfigureOnPlacement(room);
                SpeculativeRigidbody body = go.GetComponentInChildren<SpeculativeRigidbody>();
                if (body != null)
                {
                    body.Initialize();
                    PhysicsEngine engine = PhysicsEngine.Instance;
                    if (engine != null) engine.RegisterOverlappingGhostCollisionExceptions(body);
                }
            }
            catch (Exception error)
            {
                UnityEngine.Object.Destroy(go);
                LogBoth("Authoritative room object setup failed: " + error.Message);
                return null;
            }
            PublishFoldingTable(cover, wire);
            ReindexTableAfterMove(cover);
            LogBoth("Authoritative room object created id=" + TableId(cover) + " at " + cover.transform.position
                + " room=" + (room.area != null && room.area.PrototypeRoomName != null
                    ? room.area.PrototypeRoomName : "unknown"));
            return cover;
        }

        private void PublishFoldingTable(FlippableCover cover, int wire)
        {
            EnvironmentState state = new EnvironmentState { id = TableId(cover), kind = EnvironmentTableSpawn,
                revision = 1, position = cover.transform.position, tableSourceWire = wire };
            environmentStates[state.id] = state;
            PublishEnvironmentState(state, EnvironmentSpawned);
        }

        public void PublishExistingTableForTest(FlippableCover cover, FoldingTableItem source)
        {
            if (cover == null || source == null || IsClient || !sessionStarted) return;
            int wire = ActiveItemWireId(source.PickupObjectId);
            if (wire >= 0) PublishFoldingTable(cover, wire);
        }

        // The old postfix picked the table nearest the player within 3
        // units - usually one the floor already shipped.  Clients then
        // spawned a duplicate next to it whenever their native copy had
        // drifted out of the 1.5-unit match radius (the stray silver
        // tables).  Publish only tables DoEffect actually created, by
        // diffing the table set before and after the native call.
        private static readonly System.Collections.Generic.HashSet<FlippableCover> tablesBeforeFoldingEffect =
            new System.Collections.Generic.HashSet<FlippableCover>();

        public static void FoldingTablePrePrefix()
        {
            tablesBeforeFoldingEffect.Clear();
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted) return;
            foreach (FlippableCover cover in UnityEngine.Object.FindObjectsOfType<FlippableCover>())
                if (cover != null) tablesBeforeFoldingEffect.Add(cover);
        }

        public static void FoldingTablePostfix(FoldingTableItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.sessionStarted)
            {
                tablesBeforeFoldingEffect.Clear();
                return;
            }
            int wire = plugin.ActiveItemWireId(__instance.PickupObjectId);
            if (wire >= 0)
                foreach (FlippableCover cover in UnityEngine.Object.FindObjectsOfType<FlippableCover>())
                {
                    if (cover == null || tablesBeforeFoldingEffect.Contains(cover)) continue;
                    plugin.PublishFoldingTable(cover, wire);
                    plugin.LogBoth("Folding table spawned published at " + cover.transform.position);
                }
            tablesBeforeFoldingEffect.Clear();
        }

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
