using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgProjectileSnapshot = 0x30;
        private const byte MsgProjectileRemove = 0x31;
        // #246（Revision 135）：0x30 头 12→16B，尾部追加 sourceMillis；[5]=ProtocolRevision、
        // #2311 [7] bit0 只标记出生组片，此时 sourceMillis 为非零 BatchKey。记录 52B。
        private const int ProjectileHeaderSize = 16;
        private const int ProjectileSourceOffset = 12;
        private const int ProjectileRecordSize = 52;
        // #246 native 回归修复：0x30 头 12→16B 后单包 24 记录 = 16 + 24*48 = 1168 > MaxInnerPayload(1164)，
        // 会在 WireProtocol.Write 抛 v18 datagram budget 异常。按预算向下取整 = 23 记录/包
        // 当前 52B 记录取 22 条（16 + 22*52 = 1160 ≤ 1164）；一个采样 tick 的 live 弹丸仍由多包完整覆盖。
        private const int MaxProjectileSnapshotRecords = 22;
        private const float ProjectileSnapshotInterval = 0.05f;
        private const float HostProjectileDriftUnits = 0.18f;
        private const float PendingProjectileExpirySeconds = 2.0f;
        private const float RemoteProjectileExpirySeconds = 10.0f;
        private const float RemoteProjectileExtrapolationLimit = 0.5f;
        private const float HostProjectileKeepaliveSeconds = 0.4f;
        private readonly Dictionary<AIBulletBank, int> enemyScriptOwners = new Dictionary<AIBulletBank, int>();
        // ------------------------------------------------------------------
        // 陷阱/建筑类炮塔弹丸的唯一权威（缺陷：四端各发一份）
        // ------------------------------------------------------------------
        // 缺陷：`CartTurretController`/`SimpleTurretController` 都从**无主** `AIBulletBank` 开火
        // （`decompiled/CartTurretController.cs:111-117`、`decompiled/SimpleTurretController.cs:93-97`），
        // 而 `CreateProjectileFromBank`（`decompiled/AIBulletBank.cs:319-463`）只在
        // `base.gameActor` 非空时 `SetOwnerSafe(base.gameActor, ...)` ⇒ 这类弹丸 `Owner == null`，
        // 于是本 mod 的两条捕获链都不认它：bank postfix 见 `aiActor == null` 直接返回
        // （`src/EtgMultiplayerProjectiles.cs` 的 `EnemyBankProjectileCreated`），活体重扫
        // （`CaptureEnemyProjectile`）要求 `projectile.Owner as AIActor` 非空 ⇒ 四端各自开火、
        // 各端只打得到本端玩家（夹具侧旁证：危险弹体计数 4/4/5）。
        //
        // 修法（**零新增消息、Revision 不动**）：复用既有 `0x30/0x31` + 既有 template 描述符，
        // 用一个 owner 家族把这类弹丸区分出来：
        //   * `owner = TrapOwnerFamily`（`0xFFFF`）——全 16 位 id 空间里唯一"只差一次分配即耗尽"的值
        //     （`EntityIdAllocator.Capacity = 65536`，`src/EtgMultiplayerEntityIds.cs:15`），
        //     客户端解析时**先走敌人那条路、失败才走陷阱索引**，所以真有敌人拿到 65535 也不会被误判；
        //   * `template`/`module`/`variant` 三个位段拼成 **32 位内容指纹**，指代"哪一颗 prefab"
        //     （两端从同一份 prefab 资源算哈希 ⇒ 同值；不占用新的包体字节，也不动 `Revision`）。
        private const int TrapOwnerFamily = 0xFFFF, CorpseProjectileKind = 5;
        // 客户端解析陷阱弹丸的内容指纹索引（本场景里 `aiActor == null && gameActor == null` 的 bank）。
        private const int TrapBulletTemplateCapacity = 64;
        private const float TrapBulletIndexCooldownSeconds = 1f;
        // 主机最近一次"打出了可用的陷阱弹丸"之后，本端才抑制自己的本地开火（fail-open）：
        // 主机没在打（例如主机那位玩家没进这间房、炮塔没激活）⇒ 本端照旧自己开火，行为与修复前一致。
        // 取值 0.8s 的来历：主机炮塔的开火节拍是 `TimeBetweenShots = 0.2s`
        // （`decompiled/CartTurretController.cs:9`、`decompiled/SimpleTurretController.cs:9`），
        // 0.8s = **4 发 = 3 个间隔**，即连丢/连迟 3 发都还开着窗；又远大于快照节奏
        // `ProjectileSnapshotInterval = 0.05s`（本文件）与客户端副本的逐帧刷新。
        // 上一版取 5s（= 25 发），主机一停火本端要哑 5s —— 那 5s 就是"炮口有火花、没有弹"的窗口。
        private const float TrapAuthorityWindowSeconds = 0.8f;
        private readonly Dictionary<uint, NetworkProjectile> hostProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        private readonly HashSet<int> meduziBankCaptureLogs = new HashSet<int>();
        private readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<uint, NetworkProjectile> pendingProjectiles = new Dictionary<uint, NetworkProjectile>();
        private HashSet<uint> removedProjectileIds = new HashSet<uint>();
        // #70 momus-70 B 判定（2026-10-20）：0x31 remove 是 ReliableNoNagle、0x30 create 快照是
        // UnreliableNoDelay；短命节点只活 3-4 tick（50-66ms），它的 create 可能晚于 remove 到达。
        // 原实现在确认「这个 id 本端是否真的收到过」之前就写永久墓碑（DestroyRemoteProjectile），
        // 于是从没创建过的 id 被永久毒化：快照被跳过、create 被拒绝，晚到的 create 永远丢。修法：
        // remove 只对「本端确实收到过（活/待建）」的 id 落永久墓碑；未知 id 只记入有界的 late-create
        // 标记（带 2s 超时、256 上限），让晚到 create 恢复一次；id 不复用，永久墓碑仍用于已知 id。
        private readonly Dictionary<uint, float> lateCreateProjectileIds = new Dictionary<uint, float>();
        private readonly Queue<uint> lateCreateProjectileOrder = new Queue<uint>();
        private const int LateCreateProjectileCapacity = 256;
        private const float LateCreateProjectileSeconds = 2f;
        // #70 可观测计数（B 端证据发布，供核墓碑毒化是否消失）：
        // tombstoneSkips=快照因永久墓碑被跳过；createTombstoneSkips=create 因永久墓碑被拒；
        // unknownRemovals=remove 落在从未创建过的 id 上；lateCreateAttempted=带标记的快照记录数
        // （只是尝试，随后可能被 kind/队列/模板拒绝）；lateCreateRecovered=**实际创建成功**的恢复数
        // （只在 pending pass 创建成功处计数，momus-70b）；lateCreateExpired=带标记但超时未恢复数。
        private long projectileTombstoneSkips, projectileCreateTombstoneSkips;
        private long projectileUnknownRemovals, projectileLateCreateAttempted;
        private long projectileLateCreateRecovered, projectileLateCreateExpired;
        private readonly HashSet<Projectile> watchedProjectiles = new HashSet<Projectile>();
        private readonly Dictionary<AIShooter, Action<Projectile>> projectileShooterHooks = new Dictionary<AIShooter, Action<Projectile>>();
        private readonly HashSet<string> unknownProjectileTemplates = new HashSet<string>();
        private const int EnemyRescanVisitBudget = 256;
        private const int EnemyRescanLookupBudget = 32;
        private int enemyRescanFrame = -1, enemyRescanCursor, enemyRescanVisits, enemyRescanLookups;
        // Reused by the per-tick sync pass instead of allocating every cycle.
        private readonly List<uint> scratchRemovedProjectiles = new List<uint>();
        private readonly List<NetworkProjectile> scratchLiveProjectiles = new List<NetworkProjectile>();
        private readonly List<uint> scratchPendingProjectileIds = new List<uint>();
        private readonly List<uint> scratchExpiredProjectileIds = new List<uint>();
        private readonly List<NetworkProjectile> scratchRemoteProjectileStates = new List<NetworkProjectile>();
        private readonly List<NetworkProjectile> scratchSingleHostProjectile = new List<NetworkProjectile>(1);
        private readonly List<Rigidbody2D> scratchProjectileRigidbodies = new List<Rigidbody2D>();
        private readonly List<MonoBehaviour> scratchProjectileBehaviours = new List<MonoBehaviour>();
        private readonly List<Renderer> scratchProjectileRenderers = new List<Renderer>();
        private readonly List<Collider> scratchProjectileColliders = new List<Collider>();
        private readonly Stack<PreparedHideState> preparedHidePool = new Stack<PreparedHideState>();
        private readonly byte[][] projectileChunks = new byte[MaxProjectileSnapshotRecords + 1][];
        private readonly byte[][] packedProjectileChunks = new byte[(ProjectileHeaderSize + MaxProjectileSnapshotRecords * ProjectileRecordSize) / 4 + 1][];
        private readonly byte[] projectileRemovePacket = new byte[12];
        private readonly byte[] projectileImpactPacket = new byte[28];
        private readonly byte[] projectileExplosionPacket = new byte[44];
        private bool remoteProjectileTickActive;
        private Comparison<uint> pendingProjectileOrder;
        private uint nextProjectileId;
        private uint projectileSequence;
        private float projectileSendTimer;
        private long projectileSnapshotsReceived;
        // #246：0x30 的源时钟 offset 按 host 单份（前 8 包取 min、之后常数），以及精确门拒绝计数。
        private SourceOffsetEstimator projectileSourceOffset;
        private long projectileSnapshotShapeRejected;
        // 陷阱/建筑类炮塔弹丸：本端内容指纹索引 + 权威/抑制/重放读数。
        private readonly Dictionary<uint, Projectile> trapBulletTemplates = new Dictionary<uint, Projectile>();
        private float trapBulletIndexNextScanAt;
        private float trapAuthoritySeenAt;
        private long trapBulletIndexScans, trapBulletIndexEntries, trapBulletIndexMisses;
        private long hostTrapShots, clientTrapSuppressed, clientTrapReplicas;
        // 逐发 fail-open：窗口开着但本端解析不出这一发 ⇒ 不抑制（宁可多一发，不要炮塔空转）。
        private long clientTrapSuppressSkipped;
        private float trapAuthorityLogAt;
        private readonly Dictionary<string, float> trapAuthorityLogLast = new Dictionary<string, float>();
        private long trapAuthorityLogSuppressed;
        // #73：ProjectileTrapController 的机关弹走它自己的 ProjectileModule，Owner=null 且没有
        // AIBulletBank，既到不了 EnemyBankProjectileCreated 也过不了 CaptureEnemyProjectile；它的
        // TriggerTrap 会同步调 SpawnManager.SpawnProjectile（decompiled/ProjectileTrapController.cs:33-58）。
        // 因此在这个入口置 host 上下文，用同一次调用内的 spawn 后缀捕获真实对象，再复用既有
        // TrapOwnerFamily 通道（kind=0 + 内容指纹）登记广播；客户端索引追加同一模块的弹 prefab。
        // 不改 kind/接收校验/0x30/0x31/Revision，也不做客户端本地抑制（D6 修订）。
        private int trapModuleShotDepth;
        private int trapModuleShotFrame = -1;
        private readonly List<Projectile> trapModuleShotSpawns = new List<Projectile>();
        private readonly List<GameObject> trapModuleShotPrefabs = new List<GameObject>();
        private readonly List<uint> trapModuleShotHashes = new List<uint>();
        private long hostTrapModuleShots, clientTrapModuleReplicas;
        // 与内容指纹并行的类别索引：0=bank（炮塔/LotJ/四柱），1=ProjectileTrapController 的模块弹。
        // 只有 bank 类复制体可以更新炮塔 authority 窗口；模块弹不能把炮塔的 fail-open 抑制门撑开。
        private const byte TrapBulletKindBank = 0;
        private const byte TrapBulletKindModule = 1;
        private readonly Dictionary<uint, byte> trapBulletKinds = new Dictionary<uint, byte>();
        // ------------------------------------------------------------------
        // #248 出生组（0x30 同源帧组）：发送帧批/封口 + 接收账本/两阶段 prepare-commit
        // ------------------------------------------------------------------
        private static readonly bool birthGroupOff =
            BirthGroupPolicy.IsOff(Environment.GetEnvironmentVariable(BirthGroupPolicy.OffEnvironmentVariable));
        private static readonly bool birthGroupTrace =
            Environment.GetEnvironmentVariable("ETGM_BIRTH_GROUP_TRACE") == "1";
        private static readonly bool birthGroupDiag =
            Environment.GetEnvironmentVariable("ETGM_BIRTH_GROUP_DIAG") == "1";
        private const int BirthGroupTraceCapacity = 4096;
        private readonly BirthBatchPlan birthBatchPlan = new BirthBatchPlan();
        private readonly BirthBatchMember[] birthSlots = new BirthBatchMember[BirthGroupPolicy.MaxGroupMembers];
        private readonly List<BirthBatchMember> birthBatchMembers = new List<BirthBatchMember>();
        private readonly List<BirthBatchMember> scratchBirthBatchMembers = new List<BirthBatchMember>();
        private readonly Dictionary<uint, NetworkProjectile> preparedProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> preparedProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<uint, PreparedHideState> preparedHideStates = new Dictionary<uint, PreparedHideState>();
        private readonly BirthGroupLedger birthGroupLedger = new BirthGroupLedger(!birthGroupOff);
        private readonly List<uint> scratchBirthGroupKeys = new List<uint>();
        private readonly List<uint> scratchBirthGroupMemberIds = new List<uint>();
        // #266 W2：Tick 取淘汰成员 id 的复用列表，避免每帧分配。
        private readonly List<uint> scratchEvictedMemberIds = new List<uint>();

        private readonly List<NetworkProjectile> scratchBirthGroupStates = new List<NetworkProjectile>();
        private readonly byte[] birthGroupSealScratch = new byte[BirthGroupPolicy.SealPacketSize];
        private readonly BirthGroupTraceRow[] birthGroupTraceRows = new BirthGroupTraceRow[BirthGroupTraceCapacity];
        private int birthGroupTraceHead, birthGroupTraceCount;
        private float birthGroupDiagAt;
        private bool birthGroupScanCapture;
        // 发送侧计数（[diag] birthgroup send= 1s 汇总 + native 回执）
        private long birthGroupBatchesSent, birthGroupMembersSent, birthGroupPacketsSent;
        private long birthGroupSealsSent, birthGroupBytesSent, birthGroupMaxBatch, birthGroupLateCaptures;
        private long birthGroupFlushFailures, birthGroupFlushAbandoned, birthGroupFallbackFlushes;
        private long birthGroupOversizeSplits;
        private float birthGroupLastBatchMillis;
        // 接收侧计数（封口/组/准备/提交/降级，全部与 missing 分账）
        private long birthGroupSealsReceived, birthGroupSealsRejected, birthGroupSealLateIgnored;
        private long birthGroupPrepareFailures, birthGroupPrepareSpreadFrames;
        private long birthGroupOrphanPreparedMissingProjectiles, birthGroupOrphanPreparedNullStates;
        private long birthGroupCommitSplitMembers { get { return birthGroupLedger.SplitMembers; } }
        private long birthGroupCommitSplitFrames { get { return birthGroupLedger.SplitFrames; } }
        private long birthGroupCommitTombstoned;
        private double birthGroupCommitEnableTotalMs, birthGroupCommitEnableMaxMs;
        private long birthGroupCommitFrames;

        // WD-G2：槽位跨批/跨楼层复用，只保留值和快照字节，不持有 Projectile 或 NetworkProjectile 引用。
        private sealed class BirthBatchMember
        {
            public uint id;
            public int ordinal;
            public int captureFrame;
            public uint captureMillis;
            public readonly byte[] record = new byte[ProjectileRecordSize];
        }

        // F4/P2：只记录"本端为准备期隐藏而关掉的项"的 was-enabled 值；与
        // BeginDisabledComponentTracking 的跟踪列表互相独立（P2 pin）。
        private sealed class PreparedHideState
        {
            public Projectile projectile;
            public readonly List<Renderer> renderers = new List<Renderer>();
            public readonly List<Collider> colliders = new List<Collider>();
            public readonly List<Rigidbody2D> bodies = new List<Rigidbody2D>();
            public bool projectileEnabled;
            public bool rigidbodyEnabled;
        }

        internal enum ClientReflectionPredictionPhase : byte
        {
            Idle = 0,
            Hitstop = 1,
            Flying = 2,
            Converging = 3
        }

        internal struct ClientReflectionPredictionState
        {
            public ClientReflectionPredictionPhase Phase;
            public int PredictedSlashId;
            public ulong ExpectedLeaseVersion;
            public float PredictedStartUnscaledTime;
            public float HitstopEndUnscaledTime;
            public float TimeoutUnscaledTime;
            public Vector2 SavedPos;
            public Vector2 SavedVel;
            public Vector2 PredictedPos;
            public Vector2 PredictedVel;
            public Vector2 VisualOffset;
            public float VisualDecayTau;
            public byte FeedbackPlayedMask;
            public bool IsTier0;

            public bool Predicting
            {
                get { return Phase == ClientReflectionPredictionPhase.Hitstop || Phase == ClientReflectionPredictionPhase.Flying; }
            }

            public bool Active { get { return Phase != ClientReflectionPredictionPhase.Idle; } }
        }

        private sealed partial class NetworkProjectile
        {
            public uint id;
            public Projectile projectile;
            public uint replicaGeneration; // Local borrow identity; intentionally survives ResetForPool.
            public int owner;
            public bool destroyAudioPosted;
            public byte kind;
            public ushort template;
            public byte module;
            public byte variant;
            public byte flags;
            public Vector3 position;
            public Vector2 velocity;
            public float damage;
            public CoreDamageTypes damageTypes;
            public ushort spriteId;
            public float angle;
            public Vector2 scale = Vector2.one;
            public float stoppingTrailLifetime;
            public uint sequence;
            // #246：该样本在发送端的源采样时刻（Time.unscaledTime 毫秒，LE 上线）；0=未知/旧包。
            public uint sourceMillis;
            // #248：接收端首见时记录的 0x30 包 sourceMillis（=发送端组键）；0=非组成员/已释放。
            public uint birthGroupKey;
            // #248 发送端：已收入当前帧出生批、尚未 flush（tick 普通分包排除用）。
            public bool birthBatchPending;
            // #246：共享表现钟与取样模式（逐实体）；relocateFrame 让 SOURCE_RELOCATED 帧豁免一次回正限速。
            public SourceSampleClock clock;
            public int clockCalibration;
            public int committedFrame = -1;
            public float silence;
            public int silenceFrame = -1;
            public float AdvanceSilence(float gameDelta, int frame)
            {
                if (silenceFrame != frame)
                {
                    silenceFrame = frame;
                    silence += gameDelta;
                }
                return silence;
            }
            public bool relocateFrame;
            public ProjectileReflectionReplicaState reflection;
            public ProjectileReflectionObservation reflectionObservation;
            public ProjectileReflectionAgunimState reflectionAgunim;
            public Projectile reflectionAppliedTo;
            public bool reflectionComponentsRestored;
            public bool reflectionMotionRestored;
            public ProjectileReflectionLeaseLookup reflectionLease;
            public ProjectileReflectionMessageDelivery reflectionLeaseChannel;
            public Projectile reflectionLeaseProjectile;
            public float reflectionLeaseAttemptAt;
            public bool reflectionLeaseRetired;
            public bool? reflectionLeaseNativeSource;
            public float reflectionLeaseDemandUntil;
            public bool isTier0Reflectable;
            public ClientReflectionPredictionState reflectionPrediction;
            public float lastPacket;
            // Review P1-06/P2-10: dangerous-projectile creation and terminal
            // latency are measured per replica, not inferred from a queue.
            public float receivedAt;
            public float createdAt;
            public ProjectileMotionHistory motion;
            public byte terminalEffects;
            public RemoteProjectileCollision terminalCollision;
            public RemoteProjectileExplosion terminalExplosion;
            public int hostSendCount;
            public bool hostConfirmSend;
            public bool hostPaused;
            public Vector2 hostAnchorPos, hostAnchorVel, hostAnchorScale, hostLastReadPos;
            public float hostAnchorTime, hostLastReadTime, hostAnchorAngle, hostAnchorStoppingTrail;
            public float hostKeepaliveAt, hostResumeAt;
            public byte hostAnchorFlags;
            public ushort hostAnchorSpriteId;
            public Vector2 clientSmoothVel;
            public bool clientSnapped;
            public float clientPendingSampleTime;
            public bool clientHasPendingSample;
            public float clientVisualAngle;
            public bool clientVisualAngleInit;
            public bool visualPrimed;
            public byte appliedFlags;
            public float appliedDamage;
            public CoreDamageTypes appliedDamageTypes;
            public Vector2 appliedScale;
            public float appliedAngle;
            public float appliedStoppingTrailLifetime;
            public bool appliedStoppingTrail;

            public void ResetForPool()
            {
                id = 0u;
                projectile = null;
                owner = 0;
                destroyAudioPosted = false;
                kind = 0;
                template = 0;
                module = 0;
                variant = 0;
                flags = 0;
                position = default(Vector3);
                velocity = default(Vector2);
                damage = 0f;
                damageTypes = (CoreDamageTypes)0;
                spriteId = 0;
                angle = 0f;
                scale = Vector2.one;
                stoppingTrailLifetime = 0f;
                sequence = 0u;
                sourceMillis = 0u;
                birthGroupKey = 0u;
                birthBatchPending = false;
                clock = default(SourceSampleClock);
                clockCalibration = 0;
                committedFrame = -1;
                silence = 0f;
                silenceFrame = -1;
                relocateFrame = false;
                reflection = null;
                reflectionObservation = default(ProjectileReflectionObservation);
                reflectionAgunim = null;
                reflectionAppliedTo = null;
                reflectionComponentsRestored = false;
                reflectionMotionRestored = false;
                reflectionLease = null;
                reflectionLeaseChannel = null;
                reflectionLeaseProjectile = null;
                reflectionLeaseAttemptAt = 0f;
                reflectionLeaseRetired = false;
                reflectionLeaseNativeSource = null;
                reflectionLeaseDemandUntil = 0f;
                isTier0Reflectable = false;
                reflectionPrediction = default(ClientReflectionPredictionState);
                lastPacket = 0f;
                receivedAt = 0f;
                createdAt = 0f;
                motion = default(ProjectileMotionHistory);
                terminalEffects = 0;
                terminalCollision = null;
                terminalExplosion = null;
                hostSendCount = 0;
                hostConfirmSend = false;
                hostPaused = false;
                hostAnchorPos = hostAnchorVel = hostAnchorScale = hostLastReadPos = Vector2.zero;
                hostAnchorTime = hostLastReadTime = hostAnchorAngle = hostAnchorStoppingTrail = 0f;
                hostKeepaliveAt = hostResumeAt = 0f;
                hostAnchorFlags = 0;
                hostAnchorSpriteId = 0; hostLoopAnchor = clientLoopClip = null; loopAnimElapsed = 0f;
                clientSmoothVel = Vector2.zero;
                clientSnapped = false;
                clientPendingSampleTime = 0f;
                clientHasPendingSample = false;
                clientVisualAngle = 0f;
                clientVisualAngleInit = false;
                visualPrimed = false;
                appliedFlags = 0;
                appliedDamage = 0f;
                appliedDamageTypes = (CoreDamageTypes)0;
                appliedScale = Vector2.zero;
                appliedAngle = 0f;
                appliedStoppingTrailLifetime = 0f;
                appliedStoppingTrail = false;
            }
        }

        private const int MaxPooledNetworkProjectiles = 512;
        private readonly Stack<NetworkProjectile> clientProjectileStatePool = new Stack<NetworkProjectile>();
        private readonly Stack<NetworkProjectile> hostProjectileStatePool = new Stack<NetworkProjectile>();
        private readonly List<NetworkProjectile> retiredHostProjectileStates = new List<NetworkProjectile>();
        private int hostProjectileRetirementFrame = -1;

        private NetworkProjectile RentHostNetworkProjectile()
        {
            RecycleHostProjectileStates();
            return hostProjectileStatePool.Count > 0 ? hostProjectileStatePool.Pop() : new NetworkProjectile();
        }

        private void ReturnHostNetworkProjectile(NetworkProjectile state)
        {
            RecycleHostProjectileStates();
            if (hostProjectileStatePool.Count + retiredHostProjectileStates.Count < MaxPooledNetworkProjectiles)
                retiredHostProjectileStates.Add(state);
        }

        private void RecycleHostProjectileStates()
        {
            int frame = Time.frameCount;
            if (hostProjectileRetirementFrame == frame) return;
            hostProjectileRetirementFrame = frame;
            foreach (NetworkProjectile state in retiredHostProjectileStates)
            {
                state.ResetForPool();
                hostProjectileStatePool.Push(state);
            }
            retiredHostProjectileStates.Clear();
        }

        private NetworkProjectile RentClientNetworkProjectile()
        {
            return clientProjectileStatePool.Count > 0 ? clientProjectileStatePool.Pop() : new NetworkProjectile();
        }

        private void ReturnClientNetworkProjectile(NetworkProjectile state)
        {
            if (state == null || !IsClient) return;
            uint id = state.id;
            if (remoteProjectiles.ContainsKey(id) || pendingProjectiles.ContainsKey(id)
                || preparedProjectiles.ContainsKey(id) || hostProjectiles.ContainsKey(id))
                return;
            state.ResetForPool();
            if (clientProjectileStatePool.Count < MaxPooledNetworkProjectiles)
                clientProjectileStatePool.Push(state);
        }

        private sealed class RemoteProjectileExplosion
        {
            public Vector2 position, sourceNormal;
        }

        private sealed class RemoteProjectileCollision
        {
            public float x, y, normalX, normalY;
            public Vector2 Contact { get { return new Vector2(x, y); } }
        }

        private void InstallProjectileHooks(Harmony harmony)
        {
            InstallProjectileDestroyAudioHooks(harmony);
            InstallProjectileReflectionHooks(harmony);
            InstallMeleeBlankHooks(harmony);
            InstallNativeCombatOwnerHooks(harmony);
            harmony.Patch(typeof(AIBulletBank).GetMethod("CreateProjectileFromBank", new Type[] {
                typeof(Vector2), typeof(float), typeof(string), typeof(string), typeof(bool), typeof(bool), typeof(bool) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("EnemyBankProjectileCreated")));
            harmony.Patch(AccessTools.Method(typeof(AIBulletBank), "BulletSpawnedHandler"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("MeduziBulletSpawned")));
            harmony.Patch(AccessTools.Method(typeof(BulletScriptSource), "Initialize"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("EnemyBulletScriptInitializing")));
            harmony.Patch(AccessTools.Method(typeof(BulletScriptSource), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("EnemyBulletScriptDestroyed")));
            InstallMeduziProjectileHooks(harmony);
            harmony.Patch(typeof(Projectile).GetMethod("Update"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("NetworkProjectileUpdate")));
            harmony.Patch(AccessTools.Method(typeof(Projectile), "DieInAir"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveRemoteProjectileAirDeath"));
            harmony.Patch(AccessTools.Method(typeof(Projectile), "HandleDestruction"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveRemoteProjectileDestruction"));
            harmony.Patch(AccessTools.Method(typeof(ExplosiveModifier), "Explode"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveRemoteProjectileExplosion"));
            harmony.Patch(AccessTools.Method(typeof(Projectile), "HandleHitEffectsTileMap"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveRemoteProjectileTileImpact"));
            harmony.Patch(AccessTools.Method(typeof(Projectile), "HandleHitEffectsEnemy"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveRemoteProjectileEnemyImpact"));
            harmony.Patch(AccessTools.Method(typeof(Projectile), "HandleHitEffectsObject"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveRemoteProjectileObjectImpact"));
            var observeShot = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveGunShotModule");
            harmony.Patch(AccessTools.Method(typeof(Gun), "ShootSingleProjectile"), transpiler: observeShot);
            harmony.Patch(AccessTools.Method(typeof(Gun), "BeginFiringBeam"), transpiler: observeShot);
            harmony.Patch(AccessTools.Method(typeof(Projectile), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "OnWatchedProjectileDestroying"));
            var poolBoundary = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NetworkProjectilePoolBoundary");
            harmony.Patch(typeof(Projectile).GetMethod("OnSpawned"), prefix: poolBoundary);
            harmony.Patch(typeof(Projectile).GetMethod("OnDespawned"), prefix: poolBoundary);
            // 矿车炮塔的朝向复述（0 协议）：挂在原生 `Update` **之后**，只改最终朝向，不碰计时/开火。
            MethodInfo turretUpdate = AccessTools.Method(typeof(CartTurretController), "Update");
            if (turretUpdate != null)
                harmony.Patch(turretUpdate, postfix: new HarmonyMethod(
                    typeof(EtgMultiplayerPlugin).GetMethod("CartTurretUpdatePostfix")));
            // #73：ProjectileTrapController 的模块弹。原生 Update 直接调 TriggerTrap(null)，不经过
            // 产品已挂的 public Trigger()（decompiled/BasicTrapController.cs:190-200、
            // decompiled/ProjectileTrapController.cs:33-58）；这里在它自己的 TriggerTrap 上置上下文，
            // 用同一次触发里同步完成的 SpawnManager.SpawnProjectile 捕获真实 spawn。SpawnProjectile
            // 是全游戏弹丸热路径，后缀必须在上下文为空时第一行返回，本票不把该钩子当性能证据。
            MethodInfo projectileTrapFire = AccessTools.Method(typeof(ProjectileTrapController), "TriggerTrap",
                new Type[] { typeof(SpeculativeRigidbody) });
            if (projectileTrapFire != null)
                harmony.Patch(projectileTrapFire,
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileTrapFirePrefix")),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileTrapFirePostfix")),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjectileTrapFireFinalizer")));
            else
                LogBoth("ProjectileTrapController.TriggerTrap missing: module-shot capture disabled.");
            MethodInfo spawnProjectile = AccessTools.Method(typeof(SpawnManager), "SpawnProjectile",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) });
            if (spawnProjectile != null)
                harmony.Patch(spawnProjectile,
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("SpawnProjectileCapturePostfix")));
            else
                LogBoth("SpawnManager.SpawnProjectile missing: module-shot capture disabled.");
            LogBoth("Enemy projectile capture and replica hooks applied"
                + (turretUpdate != null ? "" : " [CartTurretController.Update missing]") + ".");
        }

        // SpawnManager.SpawnBulletScript clones the authored bank into a temporary
        // spawner, then BulletSpawnedHandler calls CreateProjectileFromBank.  Capture
        // that same native callback too: Owner may later be cleared while the bullet
        // script is still animating, so the generic Owner-based scan cannot recover it.
        public static void MeduziBulletSpawned(AIBulletBank __instance, Brave.BulletScript.Bullet bullet)
        {
            Projectile projectile = bullet != null ? bullet.Projectile : null;
            if (projectile == null || __instance == null) return;
            EnemyBankProjectileCreated(__instance, bullet.BankName, projectile.gameObject);
        }

        public static void EnemyBulletScriptInitializing(BulletScriptSource __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted) return;
            AIBulletBank bank = __instance.BulletManager;
            AIActor actor = bank != null ? bank.aiActor : null;
            if (actor == null || bank == actor.bulletBank) return;
            int owner;
            if (!plugin.TryFindEnemyActor(actor, out owner)) owner = plugin.EnemyVfxDyingIdFor(actor);
            if (owner >= 0) plugin.enemyScriptOwners[bank] = owner;
        }

        public static void EnemyBulletScriptDestroyed(BulletScriptSource __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && !ReferenceEquals(__instance.BulletManager, null))
                plugin.enemyScriptOwners.Remove(__instance.BulletManager);
        }

        private static int MeduziBankProjectileIndex(AIBulletBank bank, string bulletName, Projectile projectile)
        {
            AIBulletBank original = bank != null && bank.aiActor != null ? bank.aiActor.bulletBank : null;
            if (original == null || projectile == null) return -1;
            // The authored bank, not the temporary copy, defines the client template.
            // Match its exact prefab (including native pooled Clone### suffixes) so a
            // missing requested bank entry cannot masquerade as GetBullet's default.
            for (int i = 0; i < original.Bullets.Count; i++)
            {
                AIBulletBank.Entry entry = original.Bullets[i];
                if (entry.BulletObject != null
                    && ProjectileMatches(entry.BulletObject.GetComponent<Projectile>(), projectile, true))
                    return i;
            }
            return -1;
        }

        public static void EnemyBankProjectileCreated(AIBulletBank __instance, string bulletName, GameObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __result == null || __instance == null) return;
            if (plugin.TryCaptureForgeHammerProjectile(__instance, bulletName, __result)) return;
            // P5-19②（用户裁定 2026-09-22）："LotJ 镰刀弹幕纳入敌人弹丸通道"。`SuperReaperController`
            // 不登记进 `enemyStates`，它的 bank 走**无主**形态那条路（炮塔同款的登记/抑制/指纹索引），
            // 所以在两个分支之前统一短路：`IsLotJBank` 按父子链判、不依赖 `aiActor`/`gameActor` 的
            // 取值 ⇒ prefab 带不带 AIActor（`LOTJ-PROBE: aiactor=0/1` 的两种实机形态）都由这一处覆盖。
            if (plugin.IsLotJBank(__instance))
            {
                plugin.HandleTrapBankProjectile(__instance, bulletName, __result, true);
                return;
            }
            if (IsStatueRootBank(__instance))
            {
                plugin.HandleTrapBankProjectile(__instance, bulletName, __result, false);
                return;
            }
            int owner;
            bool scriptOwner = plugin.enemyScriptOwners.TryGetValue(__instance, out owner);
            if (__instance.aiActor == null && !scriptOwner)
            {
                plugin.HandleTrapBankProjectile(__instance, bulletName, __result, false);
                return;
            }
            if (plugin.IsClient || !plugin.hosting) return;
            if (!scriptOwner && !plugin.TryFindEnemyActor(__instance.aiActor, out owner))
            {
                owner = plugin.EnemyVfxDyingIdFor(__instance.aiActor);
                if (owner < 0) return;
            }
            int index = __instance.Bullets.IndexOf(__instance.GetBullet(bulletName));
            if (__instance.aiActor != null && __instance.aiActor.EnemyGuid == "c367f00240a64d5d9f3c26484dc35833")
            {
                // GetBullet can fall back to `default` when a requested name is missing.
                // A temporary bank shares BulletObject with the authored bank: use that
                // exact resource reference rather than silently using the fallback entry.
                Projectile actual = __result.GetComponent<Projectile>();
                index = MeduziBankProjectileIndex(__instance, bulletName, actual);
                if (plugin.meduziBankCaptureLogs.Add(__instance.GetInstanceID()))
                    plugin.LogBoth("meduzi bank projectile host bank=" + __instance.name + " aiActor=" + __instance.aiActor.name
                        + " bullet=" + bulletName + " index=" + index + " owner=" + (actual != null && actual.Owner != null ? 1 : 0));
            }
            if (index < 0 || index > ushort.MaxValue) return;
            plugin.RegisterHostProjectile(__result.GetComponent<Projectile>(), owner, 0, (ushort)index, 0, 0);
        }

        // Only the controller's own serialized root bank owns the opening rings/cross.
        // A child statue's bank must retain its ordinary enemy identity and template index.
        private static bool IsStatueRootBank(AIBulletBank bank)
        {
            if (bank == null) return false;
            BossStatuesController root = bank.GetComponent<BossStatuesController>();
            return root != null && root.bulletBank == bank;
        }

        // 无主 bank（陷阱/建筑类炮塔）的那一支：主机登记并广播，客户端按上面的 fail-open 规则
        // 抑制本端那一份。两条路都不引入新消息，也不改 `Revision`。
        // `lotjBank=true` ⇒ 调用方（`EnemyBankProjectileCreated` 的短路）已用 `IsLotJBank` 判过
        // 身份：入口两道门（`gameActor` / 炮塔父子链）对 LotJ 不适用——它们筛的是"炮塔形态"，
        // 而 LotJ 的 prefab 形态（带不带 AIActor）不该由它们决定；登记、抑制、指纹索引、
        // fail-open 双条件全部与炮塔同一套（同通道 = 裁定原文"纳入敌人弹丸通道"）。
        // 计数（`hostTrapShots`/`clientTrapSuppressed`/`clientTrapReplicas`）**合并**记账：
        // `[env-vis trap]` 的关系式（客户端 `replicaTotal` 对主机 `hostShots`、`suppress` 需有对应
        // replay）对 LotJ 弹同构成立（同一条登记/重放链），因此不拆列、不加消息、不动 Revision；
        // 读数解释：`hostTrapShots` 含 LotJ 弹，日志文本带 `bank.name` 可逐条分辨。
        private void HandleTrapBankProjectile(AIBulletBank bank, string bulletName, GameObject created, bool lotjBank)
        {
            if (!sessionStarted) return;
            bool statueRoot = IsStatueRootBank(bank);
            // Shared counters include turret, LotJ and exact Kill Pillars root shots;
            // per-shot bounded logs retain the source category. No new owner/wire layout.
            string what = lotjBank ? "LotJ bullet" : statueRoot ? "Kill Pillars root bullet" : "Trap turret shot";
            if (!lotjBank && !statueRoot)
            {
                // 只认**陷阱/建筑类炮塔**（本票的范围）：`CartTurretController` 与 `SimpleTurretController`。
                // bank 与炮塔同物件或在子物件上（`decompiled/SimpleTurretController.cs:34-38` 走
                // `GetComponentInChildren<AIBulletBank>()`），所以按父子链找。
                // `SpawnManager.SpawnBulletScript` 造的那种 bank 有 `gameActor`（`decompiled/SpawnManager.cs:367`），
                // 既不属于这里、也不会被误判成无主（下面那一行直接排除）。
                if (bank.gameActor != null) return;
                if (bank.GetComponentInParent<CartTurretController>() == null
                    && bank.GetComponentInParent<SimpleTurretController>() == null) return;
            }
            if (IsClient)
            {
                // fail-open 两个条件（**缺一不可**，判定见下面的纯函数 `TrapSuppressionAllowed`）：
                //   ① 主机在打这批弹丸（最近 `TrapAuthorityWindowSeconds` 内成功重放过一发）；
                //   ② 本端索引**能解析这一发**的 prefab —— 解析不出来就说明"主机那一份在客户端也不会
                //      出现"（同一条解析路径），此时抑制只会让那台炮长期空转（炮口有火花、没有弹）。
                //      上一版只判 ①，就有了这个洞：`[env-vis trap] misses>0` 与 `suppress>0` 同时成立。
                bool authorityOpen = Time.unscaledTime - trapAuthoritySeenAt <= TrapAuthorityWindowSeconds;
                AIBulletBank.Entry localEntry = bank.GetBullet(bulletName);
                GameObject localPrefab = localEntry != null ? localEntry.BulletObject : null;
                uint localHash = localPrefab != null ? TrapBulletResourceHash(localPrefab) : 0u;
                bool resolvable = localHash != 0u && LookupTrapBulletPrefab(localHash) != null;
                // 索引没命中时给它一次（限频的）重建机会再判，避免"房间刚加载、索引还没建"被当成解析不了。
                if (!resolvable && localHash != 0u && EnsureTrapBulletIndex())
                    resolvable = LookupTrapBulletPrefab(localHash) != null;
                if (!TrapSuppressionAllowed(authorityOpen, resolvable))
                {
                    if (authorityOpen) clientTrapSuppressSkipped++;
                    return;
                }
                clientTrapSuppressed++;
                // 直接销毁刚生成的那一份：`CreateProjectileFromBank` 里已经放过的枪口火花与音效
                // （`decompiled/AIBulletBank.cs:353-395`）留着，被拿掉的只有"实体"本身 —— 这正是
                // 权威端与旁观端的差别所在。先关掉刚体（同一帧内不可能再参与碰撞），再 `Destroy`；
                // 后者到帧末才生效，所以调用者（`FireBullet`）之后那两行对这个仍活着的对象照常可用。
                Projectile local = created.GetComponent<Projectile>();
                if (local != null && local.specRigidbody != null) local.specRigidbody.enabled = false;
                UnityEngine.Object.Destroy(created);
                TrapAuthorityLog("client-suppress", what + " suppressed on this end (" + bank.name
                    + "): the host owns this bullet, suppress=" + clientTrapSuppressed
                    + " replicaTotal=" + clientTrapReplicas + " skip=" + clientTrapSuppressSkipped
                    + " hash=" + localHash);
                return;
            }
            if (!hosting) return;
            // 主机：登记 + 广播（这一份就是四端唯一的那一份实体）。
            AIBulletBank.Entry entry = bank.GetBullet(bulletName);
            GameObject prefab = entry != null ? entry.BulletObject : null;
            if (prefab == null) return;
            uint hash = TrapBulletResourceHash(prefab);
            if (hash == 0u) return;
            hostTrapShots++;
            TrapAuthorityLog("host-shot", what + " authored by the host (" + bank.name
                + "): hash=" + hash + " shots=" + hostTrapShots);
            RegisterHostProjectile(created.GetComponent<Projectile>(), TrapOwnerFamily, 0,
                (ushort)hash, (byte)(hash >> 16), (byte)(hash >> 24));
        }

        // P5-19②（用户裁定 2026-09-22）："LotJ 镰刀弹幕纳入敌人弹丸通道"的入口判定。
        // `SuperReaperController` 的 bank 按父子链判（同件或子件），**不看** `aiActor`/`gameActor`
        // ——那两个值由 prefab 形态决定，两种实机形态（`LOTJ-PROBE: aiactor=0/1`）都由这一处统一
        // 覆盖；单例为 null 时返回 false = 维持现状（该发弹不登记，不比今天差）。
        private bool IsLotJBank(AIBulletBank bank)
        {
            SuperReaperController reaper = SuperReaperController.Instance;
            if (bank == null || reaper == null) return false;
            return bank.gameObject == reaper.gameObject || bank.transform.IsChildOf(reaper.transform);
        }

        // #73：机关模块弹的 host 捕获上下文。TriggerTrap 前缀只在 host 的会话里置位；后缀登记并清零；
        // 上下文带帧号，跨帧即视为陈旧（异常路径残留），SpawnProjectile 后缀会先在第一行返回。
        public static void ProjectileTrapFirePrefix(out bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            __state = plugin != null && plugin.sessionStarted && (plugin.hosting || plugin.IsClient);
            if (!__state) return;
            plugin.trapModuleShotDepth++;
            plugin.trapModuleShotFrame = Time.frameCount;
        }

        public static void ProjectileTrapFirePostfix(bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (!__state) return;
            plugin.RegisterProjectileTrapModuleShots();
        }

        public static Exception ProjectileTrapFireFinalizer(bool __state, Exception __exception)
        {
            if (__state && __exception != null)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null)
                {
                    plugin.trapModuleShotDepth = 0;
                    plugin.trapModuleShotSpawns.Clear();
                    plugin.trapModuleShotPrefabs.Clear();
                    plugin.trapModuleShotHashes.Clear();
                }
            }
            return __exception;
        }

        // 全游戏弹丸热路径：触发上下文为空时第一行返回（一次 null 判断 + 一次 int 判断）。
        public static void SpawnProjectileCapturePostfix(GameObject __0, GameObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.trapModuleShotDepth == 0) return;
            plugin.NoteProjectileTrapModuleSpawn(__0, __result);
        }

        private void NoteProjectileTrapModuleSpawn(GameObject prefab, GameObject created)
        {
            if (created == null || prefab == null) return;
            // 陈旧上下文（只在置位那一帧内有效）：清掉，避免影响后续无关 spawn。
            if (trapModuleShotDepth <= 0 || Time.frameCount != trapModuleShotFrame)
            {
                trapModuleShotDepth = 0;
                trapModuleShotSpawns.Clear();
                trapModuleShotPrefabs.Clear();
                trapModuleShotHashes.Clear();
                return;
            }
            if (!sessionStarted) return;
            Projectile projectile = created.GetComponent<Projectile>();
            if (projectile == null) return;
            if (IsClient)
            {
                // #2293: 主机侧现已为远端客机唤醒 ProjectileTrapController 并广播模块弹，
                // 客机侧须与 HandleTrapBankProjectile 对齐走 fail-open 抑制，防止双份不同步弹幕。
                bool authorityOpen = Time.unscaledTime - trapAuthoritySeenAt <= TrapAuthorityWindowSeconds;
                uint localHash = TrapBulletResourceHash(prefab);
                bool resolvable = localHash != 0u && LookupTrapBulletPrefab(localHash) != null;
                if (!resolvable && localHash != 0u && EnsureTrapBulletIndex())
                    resolvable = LookupTrapBulletPrefab(localHash) != null;
                if (!TrapSuppressionAllowed(authorityOpen, resolvable))
                {
                    if (authorityOpen) clientTrapSuppressSkipped++;
                    return;
                }
                clientTrapSuppressed++;
                if (projectile.specRigidbody != null) projectile.specRigidbody.enabled = false;
                UnityEngine.Object.Destroy(created);
                TrapAuthorityLog("client-suppress", "ProjectileTrap module shot suppressed on this end ("
                    + prefab.name + "): the host owns this bullet, suppress=" + clientTrapSuppressed
                    + " replicaTotal=" + clientTrapReplicas + " skip=" + clientTrapSuppressSkipped
                    + " hash=" + localHash);
                return;
            }
            if (!hosting) return;
            // 内容指纹取 SpawnProjectile 的 prefab 实参：spawn 出的 clone 名带 "(Clone)"，
            // 与客户端索引里的 prefab 名不一致（TrapBulletResourceHash 吃 prefab.name）。
            uint hash = TrapBulletResourceHash(prefab);
            if (hash == 0u) return;
            trapModuleShotSpawns.Add(projectile);
            trapModuleShotPrefabs.Add(prefab);
            trapModuleShotHashes.Add(hash);
        }

        private void RegisterProjectileTrapModuleShots()
        {
            if (!sessionStarted || !hosting || IsClient)
            {
                trapModuleShotDepth = 0;
                trapModuleShotSpawns.Clear();
                trapModuleShotPrefabs.Clear();
                trapModuleShotHashes.Clear();
                return;
            }
            for (int i = 0; i < trapModuleShotSpawns.Count; i++)
            {
                Projectile projectile = trapModuleShotSpawns[i];
                if (projectile == null) continue;
                uint hash = trapModuleShotHashes[i];
                if (hash == 0u) continue;
                hostTrapShots++;
                hostTrapModuleShots++;
                TrapAuthorityLog("host-shot", "ProjectileTrap module shot authored by the host ("
                    + (trapModuleShotPrefabs[i] != null ? trapModuleShotPrefabs[i].name : "?")
                    + "): hash=" + hash + " shots=" + hostTrapShots);
                // 与炮塔/LotJ 同一通道：kind=0 + 32 位内容指纹；在 TriggerTrap 返回后才登记，
                // 这样首次广播读到的是 overrideProjectileData 生效后的 baseData。
                RegisterHostProjectile(projectile, TrapOwnerFamily, 0,
                    (ushort)hash, (byte)(hash >> 16), (byte)(hash >> 24));
            }
            trapModuleShotDepth = 0;
            trapModuleShotSpawns.Clear();
            trapModuleShotPrefabs.Clear();
            trapModuleShotHashes.Clear();
        }

        // 抑制决策（**纯函数，可离线判**）：只有"主机在打（窗口内）"**且**"本端索引能解析这一发"
        // 同时成立才允许销毁本端那一份。`(true, false) => false` 就是"上一版那个洞"的反例：
        // 离线层直接断言这一条，就能在不起游戏的情况下把"抑制未解析弹丸"判出来
        // （`internal`：与 `PerfResetAppliedWindow` 同一套夹具入口约定）。
        internal static bool TrapSuppressionAllowed(bool authorityWindowOpen, bool locallyResolvable)
        {
            return authorityWindowOpen && locallyResolvable;
        }

        // ------------------------------------------------------------------
        // 陷阱弹丸的内容指纹与客户端索引
        // ------------------------------------------------------------------
        // 指纹只吃**资源本身**的字段（prefab 名 + 精灵集合名 + 精灵 id），四端从同一份 prefab 算
        // ⇒ 同值。用自写的 FNV-1a（与 `MineCartKey`/`EnvironmentId` 同一形状）而不是
        // `string.GetHashCode()`：后者在不同运行时之间不保证稳定。
        private static uint TrapBulletResourceHash(GameObject prefab)
        {
            if (prefab == null) return 0u;
            unchecked
            {
                uint hash = 2166136261u;
                string name = prefab.name;
                if (string.IsNullOrEmpty(name)) return 0u;
                for (int i = 0; i < name.Length; i++) hash = (hash ^ name[i]) * 16777619u;
                Projectile projectile = prefab.GetComponent<Projectile>();
                if (projectile != null && projectile.sprite != null)
                {
                    tk2dSpriteCollectionData collection = projectile.sprite.Collection;
                    if (collection != null && !string.IsNullOrEmpty(collection.name))
                    {
                        hash = (hash ^ 0x5Bu) * 16777619u;
                        for (int i = 0; i < collection.name.Length; i++)
                            hash = (hash ^ collection.name[i]) * 16777619u;
                    }
                    hash = (hash ^ (uint)projectile.sprite.spriteId) * 16777619u;
                }
                return hash == 0u ? 1u : hash;
            }
        }

        private static bool IsTrapOwner(int owner)
        {
            return owner == TrapOwnerFamily;
        }

        // 线上那 32 位由 `template`/`module`/`variant` 三个位段拼回（kind 0 的这三个字段在陷阱记录里
        // 由本文件独占，敌人记录里的 `module`/`variant` 恒为 0，两者靠 owner 家族区分）。
        private static uint TrapBulletHash(NetworkProjectile state)
        {
            return (uint)state.template | ((uint)state.module << 16) | ((uint)state.variant << 24);
        }

        private Projectile LookupTrapBulletPrefab(NetworkProjectile state)
        {
            return LookupTrapBulletPrefab(TrapBulletHash(state));
        }

        private Projectile LookupTrapBulletPrefab(uint hash)
        {
            Projectile prefab;
            if (hash == 0u || !trapBulletTemplates.TryGetValue(hash, out prefab)) return null;
            return prefab != null ? prefab : null;
        }

        // 索引来源：本端**已加载场景**里那些 `aiActor == null && gameActor == null` 的 bank
        // （= 陷阱/建筑类炮塔的 bank），外加精确四柱根 bank（不含单柱有主 bank），
        // **外加 LotJ 的 bank**（P5-19②：它可能带 AIActor，
        // `LOTJ-PROBE: aiactor=0/1` 两种实机形态都由 `IsLotJBank` 统一放行——主机那份 LotJ 弹的
        // 解析真源就是它的 `Bullets`；其余有主 bank 维持原过滤，如 `SpawnManager.SpawnBulletScript`
        // 的 `gameActor` bank）。与 `EnvironmentScanAllowed()` 共用每帧扫描预算，
        // 一次 `FindObjectsOfType` 之后 1s 内不再重扫（与 `MineCartIndexSeconds` 同一取舍）。
        // 返回 true 表示这一拍真的重扫过（调用方据此决定要不要再查一次）。
        private bool EnsureTrapBulletIndex()
        {
            if (Time.unscaledTime < trapBulletIndexNextScanAt) return false;
            if (!EnvironmentScanAllowed()) return false;
            trapBulletIndexNextScanAt = Time.unscaledTime + TrapBulletIndexCooldownSeconds;
            trapBulletIndexScans++;
            trapBulletTemplates.Clear();
            trapBulletKinds.Clear();
            foreach (AIBulletBank bank in UnityEngine.Object.FindObjectsOfType<AIBulletBank>())
            {
                if (bank == null || bank.Bullets == null) continue;
                if (!IsLotJBank(bank) && !IsStatueRootBank(bank)
                    && (bank.aiActor != null || bank.gameActor != null)) continue;
                for (int i = 0; i < bank.Bullets.Count; i++)
                {
                    GameObject bullet = bank.Bullets[i].BulletObject;
                    if (bullet == null) continue;
                    uint hash = TrapBulletResourceHash(bullet);
                    if (hash == 0u || trapBulletTemplates.ContainsKey(hash)) continue;
                    Projectile prefab = bullet.GetComponent<Projectile>();
                    if (prefab == null) continue;
                    if (trapBulletTemplates.Count >= TrapBulletTemplateCapacity) break;
                    trapBulletTemplates[hash] = prefab;
                    trapBulletKinds[hash] = TrapBulletKindBank;
                }
            }
            // #73：ProjectileTrapController 的模块弹不是 bank，上面的扫描收不到它；这里从场景里的
            // 活机关追加 module.projectiles 与 chargeProjectiles[].Projectile（decompiled/ProjectileModule.cs:97/103），
            // 并按 bank/module 记类别（bank 已有同 hash 时 bank 优先）。
            foreach (ProjectileTrapController trap in UnityEngine.Object.FindObjectsOfType<ProjectileTrapController>())
            {
                if (trap == null || trap.projectileModule == null) continue;
                List<Projectile> moduleShots = trap.projectileModule.projectiles;
                if (moduleShots != null)
                    for (int i = 0; i < moduleShots.Count; i++)
                        AddTrapModuleBullet(moduleShots[i]);
                List<ProjectileModule.ChargeProjectile> charges = trap.projectileModule.chargeProjectiles;
                if (charges != null)
                    for (int i = 0; i < charges.Count; i++)
                        if (charges[i] != null) AddTrapModuleBullet(charges[i].Projectile);
            }
            trapBulletIndexEntries = trapBulletTemplates.Count;
            return true;
        }

        // #73：把一台活机关的模块弹加入内容指纹索引（容量与 bank 共用，bank 已有同 hash 时 bank 优先）。
        private bool AddTrapModuleBullet(Projectile prefab)
        {
            if (prefab == null || prefab.gameObject == null) return false;
            uint hash = TrapBulletResourceHash(prefab.gameObject);
            if (hash == 0u) return false;
            if (trapBulletTemplates.ContainsKey(hash)) return false;
            if (trapBulletTemplates.Count >= TrapBulletTemplateCapacity) return false;
            trapBulletTemplates[hash] = prefab;
            trapBulletKinds[hash] = TrapBulletKindModule;
            return true;
        }

        // #73：复制体类别（未知按 bank 处理，保持既有炮塔行为）。
        private byte TrapBulletKindOf(uint hash)
        {
            byte kind;
            return trapBulletKinds.TryGetValue(hash, out kind) ? kind : TrapBulletKindBank;
        }

        // 与 `MineCartLog` 同一套有界日志：每条通道 1s 最多一行，其余只计数。
        private void TrapAuthorityLog(string channel, string message)
        {
            float last;
            if (trapAuthorityLogLast.TryGetValue(channel, out last) && Time.unscaledTime - last < 1f)
            {
                trapAuthorityLogSuppressed++;
                return;
            }
            trapAuthorityLogLast[channel] = Time.unscaledTime;
            LogBoth("[env-vis trap] " + message
                + (trapAuthorityLogSuppressed > 0 ? " (+" + trapAuthorityLogSuppressed + " suppressed)" : ""));
            trapAuthorityLogSuppressed = 0;
        }

        // 每 ~2s 一行汇总：主机开火数 / 本端抑制数 / 本端重放数 / 索引规模与命中率。
        // 判据（下一跑，修复后三条必须都不出现）：
        //   ① `misses>0` 与 `suppress>0` 同时成立 ⇒ 有"只销毁不重放"的洞（判红）；
        //   ② 任一 2s 窗口 `Δ(suppress) > Δ(replica)`（两列都是累计量）⇒ 同上（判红）；
        //   ③ `authority=1` 连续 ≥3 个窗口而 `replica` 零增长 ⇒ 炮塔空转（判红）。
        // `skip=` 是逐发 fail-open 的次数（窗口开着但本端解析不出这一发 ⇒ 不抑制）：它是**允许**
        // 出现的（宁可多一发），但它与 `misses>0` 一起说明"主机那份在客户端看不见"，要单独记账。
        private void LogTrapAuthority()
        {
            if (!verboseLogs) return;
            if (!sessionStarted) return;
            if (Time.unscaledTime - trapAuthorityLogAt < 2f) return;
            if (hostTrapShots == 0 && clientTrapSuppressed == 0 && clientTrapReplicas == 0
                && clientTrapSuppressSkipped == 0 && trapBulletIndexScans == 0) return;
            trapAuthorityLogAt = Time.unscaledTime;
            int replicas = 0;
            foreach (KeyValuePair<uint, NetworkProjectile> entry in remoteProjectiles)
                if (IsTrapOwner(entry.Value.owner)) replicas++;
            LogBoth("[env-vis trap] tag=" + EnvVisTag() + " role=" + (IsClient ? "client" : "host")
                + " hostShots=" + hostTrapShots + " suppress=" + clientTrapSuppressed
                + " replicaTotal=" + clientTrapReplicas + " skip=" + clientTrapSuppressSkipped
                + " replicas=" + replicas + " index=" + trapBulletIndexEntries
                + " scans=" + trapBulletIndexScans + " misses=" + trapBulletIndexMisses
                + " moduleShots=" + hostTrapModuleShots + " moduleReplicas=" + clientTrapModuleReplicas
                + " authority=" + (Time.unscaledTime - trapAuthoritySeenAt <= TrapAuthorityWindowSeconds ? 1 : 0));
        }

        // ------------------------------------------------------------------
        // 矿车炮塔的朝向复述（0 协议）：四端都朝**主机那一位玩家**（slot 0）
        // ------------------------------------------------------------------
        // 原生 `CartTurretController.AcquireTarget` 用
        // `GameManager.Instance.GetActivePlayerClosestToPoint(...)`
        // （`decompiled/CartTurretController.cs:105-109`）取目标，而这个查询只看得见**本进程的真实玩家**
        // （每进程只有一位真人，其余是只留贴图的 ghost）⇒ 四端各朝各的玩家，四个窗口里枪口指四个方向。
        // 主机是弹丸的唯一权威（见上），主机的目标永远是它自己那一位 = slot 0，所以"两端一致"的
        // 确定性来源就是**slot 0 的位置**：主机用本端玩家、客户端用姿态流里 slot 0 的样本
        // （`TryRiderPosition`，与矿车契约同一个位置口径）。
        // 复述点 = 原生 `Update` 之后（postfix）：原生自己那一次 `FaceTarget` 保留（它决定开火方向，
        // 也是主机那一端的真值），本段只把最终朝向改到共享目标上；角度没变就一个字节都不写。
        // 单方向炮塔（`SimpleTurretController`，固定 `ShootDirection`，`decompiled/SimpleTurretController.cs:9,91-96`）
        // 本来四端方向就相同 ⇒ 不需要复述，本段只处理矿车炮塔。
        private const float TrapTurretAimStepDegrees = 0.5f;
        private readonly Dictionary<int, float> cartTurretAimLogAt = new Dictionary<int, float>();
        private long cartTurretAimWrites;
        // A-2（第 22 轮裁定）：`m_active` 是 `CartTurretController` 的私有闩，客户端复述时用反射写它。
        private static FieldInfo cartTurretActiveField;
        private static FieldInfo cartTurretAwakeField;

        public static void CartTurretUpdatePostfix(CartTurretController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.PrimaryPlayer == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            Dungeonator.RoomHandler turretRoom = gm.Dungeon.data.GetAbsoluteRoomFromPosition(__instance.transform.position.IntXY());
            if (turretRoom == null || gm.PrimaryPlayer.CurrentRoom != turretRoom) return;
            plugin.RestateCartTurretActive(__instance);
            plugin.RestateCartTurretAim(__instance);
        }

        // A-2（第 22 轮裁定）：`CartTurretController.m_active` 是**每端一次性闩** —— 原生只在房间
        // `Entered`（且 `HasActiveEnemies(RoomClear)` 为真）时置真、在 `OnEnemiesCleared` 时置假
        // （`decompiled/CartTurretController.cs:17,29,36-51`），各端按**自己的**进房时刻落地 ⇒ 跨端
        // `active=` 可能漂。零协议做法：客户端每帧把闩复述成**共享条件**（房间与敌情本身是同步的），
        // 并在 false→true 时一并联上 `m_awakeTimer = AwakeTimer`，保住原生"激活后 3 秒才开火"的语义。
        // **主机侧不动**（它是权威，它的闩就是原生行为）。
        // 残差（如实记）：若主机的闩与共享条件不一致（例如进房时无敌人、之后才刷怪），四端 `active=`
        // 仍可能不一致 —— 那需要新协议字段，超出 A 的范围。
        private void RestateCartTurretActive(CartTurretController turret)
        {
            if (!IsClient || turret == null) return;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            Dungeonator.RoomHandler room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(turret.transform.position.IntXY());
            if (room == null) return;
            if (cartTurretActiveField == null)
                cartTurretActiveField = AccessTools.Field(typeof(CartTurretController), "m_active");
            if (cartTurretActiveField == null) return;
            bool active = room.HasActiveEnemies(Dungeonator.RoomHandler.ActiveEnemyType.RoomClear);
            object current = cartTurretActiveField.GetValue(turret);
            if (current is bool && (bool)current == active) return;
            cartTurretActiveField.SetValue(turret, active);
            if (!active) return;
            if (cartTurretAwakeField == null)
                cartTurretAwakeField = AccessTools.Field(typeof(CartTurretController), "m_awakeTimer");
            if (cartTurretAwakeField != null) cartTurretAwakeField.SetValue(turret, turret.AwakeTimer);
        }

        private void RestateCartTurretAim(CartTurretController turret)
        {
            if (turret == null || turret.Inactive) return;   // 原生没激活时不朝向（与原生同一道门）
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            Dungeonator.RoomHandler turretRoom = gm.Dungeon.data.GetAbsoluteRoomFromPosition(turret.transform.position.IntXY());
            if (turretRoom == null) return;

            Vector2 here = turret.transform.position;
            Vector2 target = Vector2.zero;
            bool found = false;
            Vector2 slot0Pos;
            if (!IsCoopDown(0) && TryRiderPosition(0, out slot0Pos))
            {
                if (LocalCartSlot != 0)
                {
                    PlayerVitals v0;
                    if (playerVitals.TryGetValue(0, out v0)) slot0Pos += v0.hitboxOffset;
                }
                if (gm.Dungeon.data.GetAbsoluteRoomFromPosition(slot0Pos.ToIntVector2(VectorConversions.Floor)) == turretRoom)
                {
                    target = slot0Pos;
                    found = true;
                }
            }
            if (!found)
            {
                float bestDistSq = float.MaxValue;
                PlayerController lp = gm.PrimaryPlayer;
                if (lp != null && !lp.IsGhost && lp.healthHaver != null && lp.healthHaver.IsAlive
                    && lp.CurrentRoom == turretRoom)
                {
                    target = lp.CenterPosition;
                    bestDistSq = (target - here).sqrMagnitude;
                    found = true;
                }
                foreach (KeyValuePair<int, Peer> kv in remotePlayers)
                {
                    Peer peer = kv.Value;
                    if (peer == null || !peer.hasPos || IsCoopDown(kv.Key)) continue;
                    int peerFloor = IsClient ? myFloor : hostFloorCounter;
                    if (peer.floor != peerFloor) continue;
                    if (gm.Dungeon.data.GetAbsoluteRoomFromPosition(
                        ((Vector2)peer.netPos).ToIntVector2(VectorConversions.Floor)) != turretRoom) continue;
                    Vector2 candidate = peer.netPos;
                    PlayerVitals vp;
                    if (playerVitals.TryGetValue(kv.Key, out vp) && vp != null) candidate += vp.hitboxOffset;
                    float d2 = (candidate - here).sqrMagnitude;
                    if (d2 < bestDistSq) { bestDistSq = d2; target = candidate; found = true; }
                }
            }
            if (!found) return;
            float angle = BraveMathCollege.Atan2Degrees(target - here);
            if (float.IsNaN(angle) || float.IsInfinity(angle)) return;
            float current = turret.transform.eulerAngles.z;
            if (Mathf.Abs(Mathf.DeltaAngle(current, angle)) < TrapTurretAimStepDegrees)
            {
                LogCartTurretAim(turret, angle, false);
                return;
            }
            turret.transform.rotation = Quaternion.Euler(0f, 0f, angle);
            cartTurretAimWrites++;
            LogCartTurretAim(turret, angle, true);
        }

        // 判据（下一跑，能红）：四端 `[env-vis turret] ... active=1 aim=<度>` 必须同值
        // （量化到 0.1°；四端的位置样本有亚像素差，取了 0.5° 的死区）。`writes=` 是累计改写数。
        private void LogCartTurretAim(CartTurretController turret, float angle, bool wrote)
        {
            if (turret == null) return;
            int id = turret.GetInstanceID();
            float last;
            if (cartTurretAimLogAt.TryGetValue(id, out last) && Time.unscaledTime - last < 2f) return;
            if (cartTurretAimLogAt.Count > 64) cartTurretAimLogAt.Clear();
            cartTurretAimLogAt[id] = Time.unscaledTime;
            Vector2 at = turret.transform.position;
            LogBoth("[env-vis turret] tag=" + EnvVisTag() + " name=" + turret.name
                + " at=" + at.x.ToString("0.0") + "," + at.y.ToString("0.0")
                + " active=" + (turret.Inactive ? 0 : 1)
                + " aim=" + angle.ToString("0.0")
                + " wrote=" + (wrote ? 1 : 0)
                + " aimSlot=0 writes=" + cartTurretAimWrites
                + " fires=" + hostTrapShots + " suppress=" + clientTrapSuppressed
                + " replicaTotal=" + clientTrapReplicas + " skip=" + clientTrapSuppressSkipped);
        }

        public static bool NetworkProjectileUpdate(Projectile __instance)
        {
            if (Instance != null && !Instance.HostReflectionAllowsUpdate(__instance)) return false;
            return Instance == null || !Instance.remoteProjectileIds.ContainsKey(__instance);
        }

        // Keep the exact data object we changed: a native reset may replace baseData.
        private struct ReplicaRangeOverride
        {
            public ProjectileData Data;
            public float Range;
            public bool PendingSpawn;
        }

        private readonly Dictionary<Projectile, ReplicaRangeOverride> replicaRangeOverrides =
            new Dictionary<Projectile, ReplicaRangeOverride>();

        private void ExtendReplicaRange(Projectile projectile, bool pendingSpawn = true)
        {
            if (!replicaRangeOverrides.ContainsKey(projectile))
                replicaRangeOverrides.Add(projectile, new ReplicaRangeOverride {
                    Data = projectile.baseData, Range = projectile.baseData.range, PendingSpawn = pendingSpawn
                });
            projectile.baseData.range = 10000f;
        }

        private void RestoreProjectileRange(Projectile projectile)
        {
            if (ReferenceEquals(projectile, null)) return;
            if (playerShotRangeOverrides.Remove(projectile) && projectile != null)
                projectile.SkipDistanceElapsedCheck = false;
            ReplicaRangeOverride saved;
            if (!replicaRangeOverrides.TryGetValue(projectile, out saved)) return;
            replicaRangeOverrides.Remove(projectile);
            saved.Data.range = saved.Range;
        }

        private static void NetworkProjectilePoolBoundary(Projectile __instance, MethodBase __originalMethod)
        {
            // Consume only this borrow's manual OnSpawned, before native Start can re-enter
            // the pool. Despawns and other objects in the same spawn scope are real boundaries.
            ReplicaRangeOverride saved;
            if (Instance != null && Instance.spawningRemoteProjectileReplica > 0 && __originalMethod.Name == "OnSpawned"
                && Instance.replicaRangeOverrides.TryGetValue(__instance, out saved) && saved.PendingSpawn)
            {
                saved.PendingSpawn = false;
                Instance.replicaRangeOverrides[__instance] = saved;
                return;
            }
            if (Instance != null) Instance.RestoreProjectileRange(__instance);
            NetworkProjectileReused(__instance);
        }

        public static void NetworkProjectileReused(Projectile __instance)
        {
            ForgetShadowProjectile(__instance);
            if (Instance == null) return;
            // Retire this borrow's source, including the forced-relay sentinel.
            Instance.firedShotSources.Remove(__instance);
            if (__instance != null)
            {
                if (Instance.cachedOnNetworkProjectileDestroyed != null)
                    __instance.OnDestruction -= Instance.cachedOnNetworkProjectileDestroyed;
                Instance.watchedProjectiles.Remove(__instance);
            }
            Instance.RetireProjectileReflectionLease(__instance);
            Instance.RetireHostProjectileReflection(__instance, false);
            // The pool may already have moved this object to its next spawn.
            Instance.ForgetLocalPlayerShot(__instance, false);
            Instance.ForgetReusedPlayerMeshes(__instance);
            if (Instance.unresolvedEnemyProjectiles.Count != 0) Instance.unresolvedEnemyProjectiles.Remove(__instance);
            uint id;
            if (Instance.hostProjectileIds.TryGetValue(__instance, out id)) Instance.RemoveHostProjectile(id);
        }

        private bool TryFindEnemyActor(AIActor actor, out int id)
        {
            EnemyState state, current;
            if (TryGetEnemyStateByActor(actor, out state) && state != null && state.actor == actor
                && (!sessionStarted || state.floor == hostFloorCounter) && enemyStatesByActor.Count == enemyStates.Count
                && enemyStates.TryGetValue(state.wireId, out current) && object.ReferenceEquals(current, state))
            { id = state.wireId; return true; } else return ScanProjectileOwner(actor, out id);
        }

        private void ObserveEnemyShooter(AIActor actor)
        {
            AIShooter shooter = actor != null ? actor.aiShooter : null;
            if (shooter == null || projectileShooterHooks.ContainsKey(shooter)) return;
            Action<Projectile> observer = delegate(Projectile projectile) { CaptureEnemyProjectile(projectile); };
            shooter.PostProcessProjectile += observer;
            projectileShooterHooks[shooter] = observer;
        }

        // Kind 5 has no native owner. The owner field is only a victim resource
        // hint; the descriptor carries the actual atlas fingerprint, not gun 539.
        private static uint CorpseCollectionKey(tk2dSpriteCollectionData collection)
        {
            if (collection == null) return 0;
            string key = collection.spriteCollectionGUID;
            if (string.IsNullOrEmpty(key)) key = collection.spriteCollectionName;
            if (string.IsNullOrEmpty(key)) key = collection.name;
            if (string.IsNullOrEmpty(key)) return 0;
            unchecked
            {
                uint hash = 2166136261u;
                for (int i = 0; i < key.Length; i++) hash = (hash ^ key[i]) * 16777619u;
                return hash == 0 ? 1u : hash;
            }
        }

        private bool CaptureCorpseProjectile(Projectile shot, SpeculativeRigidbody victim)
        {
            if (shot == null || shot.Owner != null || shot.Shooter != null || shot.sprite == null
                || hostProjectileIds.ContainsKey(shot)) return false;
            int spriteId = shot.sprite.spriteId;
            if (spriteId < 0 || spriteId > ushort.MaxValue) return false;
            uint key = CorpseCollectionKey(shot.sprite.Collection);
            if (key == 0) return false;
            int hint;
            if (victim == null || victim.aiActor == null || !TryFindEnemyActor(victim.aiActor, out hint))
                hint = TrapOwnerFamily;
            RegisterHostProjectile(shot, hint, CorpseProjectileKind,
                (ushort)key, (byte)(key >> 16), (byte)(key >> 24));
            uint id;
            NetworkProjectile state;
            return hostProjectileIds.TryGetValue(shot, out id) && hostProjectiles.TryGetValue(id, out state)
                && state.projectile == shot && state.kind == CorpseProjectileKind
                && TrapBulletHash(state) == key && state.spriteId == spriteId;
        }

        private void DiscardCorpseProjectile(GameObject clone, Projectile shot)
        {
            try
            {
                if (shot == null) return;
                OnNetworkProjectileDestroyed(shot);
                // Registration can throw after indexing, before WatchProjectile.
                uint id;
                if (hostProjectileIds.TryGetValue(shot, out id)) RemoveHostProjectile(id);
            }
            finally { UnityEngine.Object.Destroy(clone); }
        }

        private static bool HasValidCorpseSpriteFrame(tk2dSpriteCollectionData atlas, int id)
        {
            if (atlas == null || id < 0) return false;
            tk2dSpriteCollectionData inst = atlas.inst;
            if (inst == null || inst.spriteDefinitions == null || id >= inst.spriteDefinitions.Length) return false;
            tk2dSpriteDefinition def = inst.spriteDefinitions[id];
            // tk2dSpriteDefinition.Valid reads name.Length without a null check.
            return def != null && !string.IsNullOrEmpty(def.name) && def.Valid;
        }

        private static bool MatchesCorpseSprite(tk2dSpriteCollectionData atlas, uint key, ushort id)
        {
            if (atlas == null || key == 0 || CorpseCollectionKey(atlas) != key) return false;
            // A missing platform asset can throw from inst.Init(). Keep looking
            // for another matching collection or let the normal pending pass retry.
            try { return HasValidCorpseSpriteFrame(atlas, id); }
            catch (Exception) { return false; }
        }

        private readonly Dictionary<uint, List<tk2dSpriteCollectionData>> corpseCollections =
            new Dictionary<uint, List<tk2dSpriteCollectionData>>();
        private float nextCorpseCollectionScan;

        private tk2dSpriteCollectionData CachedCorpseCollection(uint key, ushort spriteId)
        {
            List<tk2dSpriteCollectionData> candidates;
            if (!corpseCollections.TryGetValue(key, out candidates)) return null;
            for (int i = 0; i < candidates.Count; i++)
            {
                tk2dSpriteCollectionData atlas = candidates[i];
                if (!MatchesCorpseSprite(atlas, key, spriteId)) continue;
                // Try the working instance first next time, ahead of any throwing duplicates.
                if (i != 0) { candidates[i] = candidates[0]; candidates[0] = atlas; }
                return atlas;
            }
            return null;
        }

        private tk2dSpriteCollectionData ResolveCorpseCollection(NetworkProjectile state, EnemyState hint)
        {
            uint key = TrapBulletHash(state);
            tk2dSpriteCollectionData atlas = CachedCorpseCollection(key, state.spriteId);
            if (atlas != null) return atlas;
            AIActor actor = hint != null ? hint.actor : null;
            if (actor == null && !IsTrapOwner(state.owner)) actor = ResolveEnemyTemplate(state.owner);
            if (actor != null && actor.sprite != null && MatchesCorpseSprite(actor.sprite.Collection, key, state.spriteId))
                return actor.sprite.Collection;
            // A death frame may use a different atlas than the default actor.
            // Throttle the fallback across pending retries, not once per projectile.
            if (Time.unscaledTime < nextCorpseCollectionScan) return null;
            nextCorpseCollectionScan = Time.unscaledTime + 0.25f;
            foreach (tk2dSpriteCollectionData candidate in Resources.FindObjectsOfTypeAll<tk2dSpriteCollectionData>())
            {
                // Same-GUID platform collections can differ by frame or throw from inst.
                // Keep alternatives without initializing every unrelated atlas during a scan.
                uint hash = CorpseCollectionKey(candidate);
                if (hash == 0) continue;
                List<tk2dSpriteCollectionData> candidates;
                if (!corpseCollections.TryGetValue(hash, out candidates))
                    corpseCollections[hash] = candidates = new List<tk2dSpriteCollectionData>(1);
                if (!candidates.Contains(candidate)) candidates.Add(candidate);
            }
            return CachedCorpseCollection(key, state.spriteId);
        }

        private void CaptureEnemyProjectile(Projectile projectile, bool rescan = false)
        {
            if (projectile == null || hostProjectileIds.ContainsKey(projectile) || remoteProjectileIds.ContainsKey(projectile)
                || unresolvedEnemyProjectiles.Contains(projectile)) return;
            // 不变量：本地玩家弹道通道（`localPlayerShots`）已认领的对象属于 0x77 通道，敌方弹道通道
            // 不得再认领。否则会铸出新的敌方网络 id、写进 `hostProjectileIds`，随后池复用时的
            // `ForgetLocalPlayerShot` 又丢掉玩家通道条目，对象被两条通道各复制一次且都不落定。
            if (localPlayerShots.ContainsKey(projectile)) return;
            if (projectile.GetComponent<BeamController>() != null) return;
            AIActor actor = projectile.Owner as AIActor;
            if (actor == null && projectile.Owner == null && projectile.Shooter != null)
                actor = projectile.Shooter.aiActor;
            int owner;
            if (actor == null || actor.CompanionOwner != null) return;
            if (rescan) enemyRescanLookups++;
            if (!TryFindEnemyActor(actor, out owner)) return;
            AIBulletBank bank = actor.bulletBank;
            if (bank != null)
            {
                for (int pass = 0; pass < 2; pass++)
                    for (int i = 0; i < bank.Bullets.Count; i++)
                    {
                        GameObject bullet = bank.Bullets[i].BulletObject;
                        if (bullet != null && ProjectileMatches(bullet.GetComponent<Projectile>(), projectile, pass == 0))
                        { RegisterHostProjectile(projectile, owner, 0, (ushort)i, 0, 0); return; }
                    }
            }
            Gun gun = actor.aiShooter != null ? actor.aiShooter.CurrentGun : null;
            if (gun != null)
            {
                for (int matchMode = 0; matchMode < 2; matchMode++)
                {
                    NetworkProjectile description = DescribeGunShot(gun, projectile, matchMode, false);
                    if (description == null) continue;
                    RegisterHostProjectile(projectile, owner, description.kind, description.template,
                        description.module, description.variant);
                    return;
                }
            }
            unresolvedEnemyProjectiles.Add(projectile);
            if (unknownProjectileTemplates.Count < 20)
            {
                string key = actor.EnemyGuid + ":" + projectile.name;
                if (unknownProjectileTemplates.Add(key)) LogBoth("Projectile template unresolved: " + key);
            }
        }

        // Only the periodic fallback shares this budget. Shooter and reflection hooks
        // need synchronous capture. Resume after the last visit even if a lookup failed.
        private void RescanEnemyProjectiles()
        {
            int frame = Time.frameCount;
            if (enemyRescanFrame != frame)
            {
                enemyRescanFrame = frame;
                enemyRescanVisits = enemyRescanLookups = 0;
            }
            var all = StaticReferenceManager.AllProjectiles;
            int remaining = all.Count;
            while (remaining-- > 0 && all.Count != 0 && enemyRescanVisits < EnemyRescanVisitBudget
                && enemyRescanLookups < EnemyRescanLookupBudget)
            {
                if (enemyRescanCursor >= all.Count) enemyRescanCursor = 0;
                Projectile projectile = all[enemyRescanCursor++];
                enemyRescanVisits++;
                if (projectile != null && projectile.gameObject.activeInHierarchy)
                    CaptureEnemyProjectile(projectile, true);
            }
        }

        private static bool ProjectileMatches(Projectile prefab, Projectile live, bool nameOnly)
        {
            if (prefab == null || live == null) return false;
            string prefabName = prefab.name;
            string liveName = live.name;
            if (liveName == prefabName) return true;
            // PrefabPool.nameInstance appends (totalCount + 1).ToString("#000").
            // Match that suffix before the sprite fallback, which fails after an animated bullet advances.
            const string cloneSuffix = "(Clone)";
            int prefixLength = prefabName == null ? 0 : prefabName.Length;
            int cloneLength = prefixLength + cloneSuffix.Length;
            if (liveName != null && (liveName.Length == cloneLength || liveName.Length >= cloneLength + 3)
                && (prefabName == null || liveName.StartsWith(prefabName, StringComparison.Ordinal))
                && string.CompareOrdinal(liveName, prefixLength, cloneSuffix, 0, cloneSuffix.Length) == 0)
            {
                if (liveName.Length == cloneLength) return true;
                bool digits = true, positive = false;
                for (int i = cloneLength; i < liveName.Length; i++)
                {
                    char digit = liveName[i];
                    if (digit < '0' || digit > '9') { digits = false; break; }
                    if (digit != '0') positive = true;
                }
                if (digits && positive) return true;
            }
            return !nameOnly && prefab.sprite != null && live.sprite != null
                && prefab.sprite.Collection == live.sprite.Collection && prefab.sprite.spriteId == live.sprite.spriteId;
        }

        private void RegisterHostProjectile(Projectile projectile, int owner, byte kind, ushort template, byte module, byte variant)
        {
            if (projectile == null || NativeReflectionQuarantined(projectile)
                || hostProjectileIds.ContainsKey(projectile)) return;
            NetworkProjectile state = RentHostNetworkProjectile();
            state.id = ++nextProjectileId;
            if (state.id == 0) state.id = ++nextProjectileId;
            state.projectile = projectile;
            state.owner = owner;
            state.kind = kind;
            state.template = template;
            state.module = module;
            state.variant = variant;
            bool isTier0Reflectable = ProjectileReflectionAgunimNative.IsReflectable(projectile);
            state.isTier0Reflectable = isTier0Reflectable;
            if (isTier0Reflectable) projectile.IsReflectedBySword = true;
            hostProjectiles[state.id] = state;
            hostProjectileIds[projectile] = state.id;
            if (isTier0Reflectable || projectile.IsReflectedBySword)
                EnsureHostProjectileReflection(projectile);
            WatchProjectile(projectile);
            ReadHostProjectile(state);
            uint captureMillis = SourceMillisNow();
            state.sourceMillis = captureMillis;
            if (birthGroupOff || birthGroupScanCapture)
            {
                // OFF 或 50ms 扫描补捕获（帧不可证）：保持旧逐弹单条包路径，不入组/不封口。
                if (birthGroupScanCapture) birthGroupLateCaptures++;
                scratchSingleHostProjectile.Clear();
                scratchSingleHostProjectile.Add(state);
                BroadcastProjectileChunk(scratchSingleHostProjectile, 0, 1, captureMillis);
                scratchSingleHostProjectile.Clear();
                MarkHostProjectileSent(state, Time.unscaledTime);
                return;
            }
            CaptureBirthGroupMember(state, captureMillis);
            MarkHostProjectileSent(state, Time.unscaledTime);
        }

        // One miss per live borrow. Release at pool boundaries, native destruction
        // (including unwatched shots) and floor teardown, not at a fixed shot count.
        private readonly HashSet<Projectile> unresolvedEnemyProjectiles = new HashSet<Projectile>();
        private Action<Projectile> cachedOnNetworkProjectileDestroyed;

        private Action<Projectile> NetworkProjectileDestroyedHandler()
        {
            if (cachedOnNetworkProjectileDestroyed == null)
                cachedOnNetworkProjectileDestroyed = OnNetworkProjectileDestroyed;
            return cachedOnNetworkProjectileDestroyed;
        }

        private void WatchProjectile(Projectile projectile)
        {
            if (watchedProjectiles.Add(projectile)) projectile.OnDestruction += NetworkProjectileDestroyedHandler();
        }

        private static void OnWatchedProjectileDestroying(Projectile __instance)
        {
            ForgetFiredShot(__instance);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.OnNetworkProjectileDestroyed(__instance);
        }

        private void OnNetworkProjectileDestroyed(Projectile projectile)
        {
            // Player post-processing can uncap a shot before capture decides not to watch it.
            RestoreProjectileRange(projectile);
            unresolvedEnemyProjectiles.Remove(projectile);
            if (!watchedProjectiles.Remove(projectile)) return;
            if (cachedOnNetworkProjectileDestroyed != null)
                projectile.OnDestruction -= cachedOnNetworkProjectileDestroyed;
            ForgetShadowProjectile(projectile);
            RetireHostProjectileReflection(projectile, false);
            ForgetLocalPlayerShot(projectile);
            uint preparedId;
            if (preparedProjectileIds.TryGetValue(projectile, out preparedId))
            {
                // §19.3-F4：准备期被原生销毁 ⇒ 只清 prepared 表并计数，不写墓碑/不 QueueContact/不登记租约；
                // 对象仍可能回池复用，需恢复 F4 隐藏项（不强开刚体）与组件/忽略位状态。
                preparedProjectileIds.Remove(projectile);
                NetworkProjectile prepared;
                if (preparedProjectiles.TryGetValue(preparedId, out prepared))
                {
                    prepared.projectile = null;
                    preparedProjectiles.Remove(preparedId);
                    // #266 F2b：prepared 被原生提前销毁也让账本结案（prepared-only Failed，不扣 held）。
                    birthGroupLedger.NotePrepareFailed(prepared.birthGroupKey, preparedId, Time.unscaledTime);
                }
                RestorePreparedDestroyedState(preparedId, projectile);
                birthGroupPrepareFailures++;
                return;
            }
            uint id;
            if (remoteProjectileIds.TryGetValue(projectile, out id))
            {
                if (localProjectileContacts.Remove(id))
                    QueueProjectileContact(id, (remoteProjectiles[id].terminalEffects & 128) != 0);
                removedProjectileIds.Add(id);
                RetireMineFlayerTrail(id);
                ForgetMeduziProjectileVisual(id);
                DrawSmoothing.Clear(projectile);
                // Same boundary from the object's own destruction path: the
                // reflection identity is retired while `projectile` and `id` are
                // still paired, so a bare teardown can never re-localise it.
                RememberClientReflectionProjection(projectile, id);
                StopRemoteProjectilePresentation(projectile, false, 0, true);
                RestoreReusedComponentState(projectile);
                remoteProjectileIds.Remove(projectile);
                remoteProjectiles.Remove(id);
            }
            else if (hostProjectileIds.TryGetValue(projectile, out id)) RemoveHostProjectile(id);
        }

        private static void ObserveRemoteProjectileAirDeath(Projectile __instance, bool suppressInAirEffects, bool killedEarly)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            uint id;
            if (plugin.IsClient)
            {
                if (plugin.remoteProjectileIds.TryGetValue(__instance, out id))
                    plugin.remoteProjectiles[id].terminalEffects = (byte)(killedEarly ? 128 : 0);
                return;
            }
            if (!plugin.hosting || suppressInAirEffects) return;
            if (plugin.hostProjectileIds.TryGetValue(__instance, out id)
                && __instance.hitEffects != null
                && ((killedEarly && __instance.hitEffects.overrideEarlyDeathVfx != null)
                    || !__instance.hitEffects.suppressMidairDeathVfx))
                plugin.hostProjectiles[id].terminalEffects |= (byte)(2 | (killedEarly ? 128 : 0));
        }

        private static void ObserveRemoteProjectileDestruction(Projectile __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || __instance == null
                || __instance.hitEffects == null || !__instance.hitEffects.HasProjectileDeathVFX) return;
            uint id;
            if (plugin.hostProjectileIds.TryGetValue(__instance, out id))
                plugin.hostProjectiles[id].terminalEffects |= 4;
        }

        private static void ObserveRemoteProjectileExplosion(ExplosiveModifier __instance,
            Vector2 sourceNormal, CollisionData cd)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || __instance == null || !__instance.doExplosion) return;
            Projectile projectile = __instance.projectile;
            uint id;
            if (projectile != null && plugin.hostProjectileIds.TryGetValue(projectile, out id))
            {
                NetworkProjectile state = plugin.hostProjectiles[id];
                state.terminalEffects |= 1;
                state.terminalExplosion = new RemoteProjectileExplosion {
                    position = cd != null ? cd.Contact : __instance.specRigidbody.UnitCenter,
                    sourceNormal = sourceNormal
                };
            }
        }

        private static void ObserveRemoteProjectileTileImpact(Projectile __instance, CollisionData lcr,
            bool playProjectileDeathVfx)
        {
            NoteRemoteProjectileImpact(__instance, lcr, 8, playProjectileDeathVfx);
        }

        private static void ObserveRemoteProjectileEnemyImpact(Projectile __instance, CollisionData lcr,
            bool playProjectileDeathVfx)
        {
            NoteRemoteProjectileImpact(__instance, lcr, 16, playProjectileDeathVfx);
        }

        private static void ObserveRemoteProjectileObjectImpact(Projectile __instance, CollisionData lcr,
            bool playProjectileDeathVfx)
        {
            NoteRemoteProjectileImpact(__instance, lcr, 32, playProjectileDeathVfx);
        }

        private static void NoteRemoteProjectileImpact(Projectile projectile, CollisionData collision,
            byte kind, bool projectileDeath)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || projectile == null || collision == null) return;
            uint id;
            if (!plugin.hostProjectileIds.TryGetValue(projectile, out id)) return;
            NetworkProjectile state = plugin.hostProjectiles[id];
            if (state.terminalCollision != null) return;
            state.terminalCollision = new RemoteProjectileCollision {
                x = collision.Contact.x, y = collision.Contact.y,
                normalX = collision.Normal.x, normalY = collision.Normal.y
            };
            state.terminalEffects |= kind;
            if (projectileDeath) state.terminalEffects |= 64;
        }

        // A forced host retirement (client-reported contact, active-item shield, room escape)
        // must let the native death run first. DieInAir is the only place the midair, explosion
        // and death visuals are observed; retiring first published 0x31 with effects=0 while the
        // host still played the impact a frame later, so the client silently lost it.
        private void RetireHostProjectileAfterNativeDeath(uint id, bool suppressInAirEffects = false, bool killedEarly = false)
        {
            NetworkProjectile state;
            bool died = hostProjectiles.TryGetValue(id, out state) && state.projectile != null;
            if (died) state.projectile.DieInAir(suppressInAirEffects, true, true, killedEarly);
            RemoveHostProjectile(id);
        }

        private void RemoveHostProjectile(uint id)
        {
            NetworkProjectile state;
            if (!hostProjectiles.TryGetValue(id, out state)) return;
            UnlinkHostProjectile(id, state.projectile);
            bool hasExplosion = (state.terminalEffects & 1) != 0 && state.terminalExplosion != null;
            byte[] packet = hasExplosion ? projectileExplosionPacket
                : state.terminalCollision == null ? projectileRemovePacket : projectileImpactPacket;
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgProjectileRemove;
            packet[5] = 0;
            packet[6] = 1;
            packet[7] = state.terminalEffects;
            ProjectileWire.WriteUInt32(packet, 8, id);
            if (state.terminalCollision != null)
            {
                ProjectileWire.WriteSingle(packet, 12, state.terminalCollision.x);
                ProjectileWire.WriteSingle(packet, 16, state.terminalCollision.y);
                ProjectileWire.WriteSingle(packet, 20, state.terminalCollision.normalX);
                ProjectileWire.WriteSingle(packet, 24, state.terminalCollision.normalY);
            }
            if (hasExplosion)
            {
                if (state.terminalCollision == null) Array.Clear(packet, 12, 16);
                ProjectileWire.WriteSingle(packet, 28, state.terminalExplosion.position.x);
                ProjectileWire.WriteSingle(packet, 32, state.terminalExplosion.position.y);
                ProjectileWire.WriteSingle(packet, 36, state.terminalExplosion.sourceNormal.x);
                ProjectileWire.WriteSingle(packet, 40, state.terminalExplosion.sourceNormal.y);
            }
            ReturnHostNetworkProjectile(state);
            BroadcastProjectilePacket(packet);
        }

        private static void ClearHostReflectionFlags(Projectile projectile)
        {
            if (projectile == null) return;
            projectile.IsReflectedBySword = false;
            projectile.LastReflectedSlashId = 0;
        }

        private void UnlinkHostProjectile(uint id, Projectile projectile)
        {
            uint bound;
            if (!ReferenceEquals(projectile, null) && hostProjectileIds.TryGetValue(projectile, out bound) && bound == id)
            {
                // An unsettled lease can call DieInAir and reissue this object. Retire
                // while the pair is readable, without erasing the next borrow.
                ClearHostReflectionFlags(projectile);
                RetireHostProjectileReflection(projectile);
                if (hostProjectileIds.TryGetValue(projectile, out bound) && bound == id)
                    hostProjectileIds.Remove(projectile);
            }
            RemoveMineFlayerTrailCapture(id);
            hostProjectiles.Remove(id);
            ForgetMeduziProjectileVisual(id);
        }

        private readonly List<uint> scratchPlainRemoveIds = new List<uint>(64);
        private readonly byte[][] plainProjectileRemovePackets = new byte[65][];

        private void RemoveHostProjectilesBatched(List<uint> ids)
        {
            if (ids == null || ids.Count == 0) return;
            if (ids.Count == 1)
            {
                RemoveHostProjectile(ids[0]);
                return;
            }
            scratchPlainRemoveIds.Clear();
            for (int i = 0; i < ids.Count; i++)
            {
                uint id = ids[i];
                NetworkProjectile state;
                if (!hostProjectiles.TryGetValue(id, out state)) continue;
                bool hasSpecial = state.terminalEffects != 0 || state.terminalCollision != null || state.terminalExplosion != null;
                if (hasSpecial)
                {
                    RemoveHostProjectile(id);
                    continue;
                }
                UnlinkHostProjectile(id, state.projectile);
                ReturnHostNetworkProjectile(state);
                scratchPlainRemoveIds.Add(id);
                if (scratchPlainRemoveIds.Count == 64) FlushPlainProjectileRemoves();
            }
            if (scratchPlainRemoveIds.Count > 0) FlushPlainProjectileRemoves();
        }

        private void FlushPlainProjectileRemoves()
        {
            int count = scratchPlainRemoveIds.Count;
            if (count <= 0) return;
            byte[] packet = plainProjectileRemovePackets[count] ?? new byte[8 + count * 4];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgProjectileRemove;
            packet[5] = 0;
            packet[6] = (byte)count;
            packet[7] = 0;
            for (int i = 0; i < count; i++)
                ProjectileWire.WriteUInt32(packet, 8 + i * 4, scratchPlainRemoveIds[i]);
            scratchPlainRemoveIds.Clear();
            // World sends copy into an envelope (or clone for reset). A nested
            // flush must not overwrite this exact-size packet during the call.
            plainProjectileRemovePackets[count] = null;
            try { BroadcastProjectilePacket(packet); }
            finally { plainProjectileRemovePackets[count] = packet; }
        }

        internal const int HostProjectileDensityMidThreshold = 60;
        internal const int HostProjectileDensityHighThreshold = 140;
        internal const float HostProjectileBaseMinInterval = 0.0329f;
        internal const float HostProjectileMidDensityInterval = 0.050f;
        internal const float HostProjectileHighDensityInterval = 0.066f;

        internal static float HostProjectileMinCorrectionInterval(int activeHostProjectileCount)
        {
            if (activeHostProjectileCount > HostProjectileDensityHighThreshold) return HostProjectileHighDensityInterval;
            if (activeHostProjectileCount > HostProjectileDensityMidThreshold) return HostProjectileMidDensityInterval;
            return HostProjectileBaseMinInterval;
        }

        // Positive decisions on the game thread, not per-peer deliveries.
        internal struct EnemySendReasons
        {
            internal long first, velocity, sprite, drift, other, keepalive, confirm, tier0;
        }
        internal static EnemySendReasons enemySendReasons;
        internal static void ResetEnemySendReasons() { enemySendReasons = new EnemySendReasons(); }

        private static bool HostProjectileNeedsSend(NetworkProjectile state, float now, int activeHostProjectileCount = 0)
        {
            float gameDelta = BraveTime.DeltaTime;
            if (!(gameDelta > 0f))
            {
                if (!state.hostPaused)
                    state.hostKeepaliveAt = now + (state.id % 16u) * (HostProjectileKeepaliveSeconds / 16f);
                state.hostPaused = true;
                state.hostResumeAt = 0f;
                state.hostAnchorTime += now - state.hostLastReadTime;
                state.hostLastReadPos = (Vector2)state.position;
                state.hostLastReadTime = now;
                if (!(now >= state.hostKeepaliveAt)) return false;
                enemySendReasons.keepalive++;
                return true;
            }
            state.hostLastReadPos = (Vector2)state.position;
            state.hostLastReadTime = now;
            bool velocityChanged = (state.velocity - state.hostAnchorVel).sqrMagnitude > 0.0625f;
            if (state.hostSendCount < 1 || (state.hostSendCount == 1 && velocityChanged))
            {
                state.hostPaused = false;
                state.hostResumeAt = 0f;
                state.hostConfirmSend = state.hostSendCount == 1;
                if (state.hostConfirmSend) enemySendReasons.velocity++;
                else enemySendReasons.first++;
                return true;
            }
            if (state.hostPaused)
            {
                if (state.hostResumeAt <= 0f)
                    state.hostResumeAt = now + (state.id % 16u) * (HostProjectileKeepaliveSeconds / 16f);
                if (now < state.hostResumeAt) return false;
                state.hostPaused = false;
                state.hostResumeAt = 0f;
                enemySendReasons.keepalive++;
                return true;
            }
            // #13: Tier-0 high-interaction reflectable projectiles (e.g. Agunim ball / sword-reflectable)
            // run at 60Hz (16ms) and bypass the 0.4s straight-line keepalive so clients stay in ModeInterp.
            bool tier0Reflectable = state.isTier0Reflectable || (state.flags & 0x40) != 0;
            if (tier0Reflectable)
            {
                if (velocityChanged)
                {
                    enemySendReasons.velocity++;
                    state.hostConfirmSend = true;
                    return true;
                }
                if (now - state.hostAnchorTime < 0.016f) return false;
                enemySendReasons.tier0++;
                return true;
            }
            // 按活跃敌弹海密度自适应纠偏上限（<=60 弹 30Hz / 61~140 弹 20Hz / >140 弹 15Hz），
            // 防止 Boss 满屏变速/曲率弹幕海在 30Hz 纠偏下爆包。
            float minInterval = HostProjectileMinCorrectionInterval(activeHostProjectileCount);
            if (now - state.hostAnchorTime < minInterval) return false;
            if (velocityChanged)
            {
                enemySendReasons.velocity++;
                state.hostConfirmSend = true;
                return true;
            }
            if (state.flags != state.hostAnchorFlags
                || (state.scale - state.hostAnchorScale).sqrMagnitude > 0.0001f
                || Mathf.Abs(state.stoppingTrailLifetime - state.hostAnchorStoppingTrail) > 0.01f) { enemySendReasons.other++; return true; }
            if (Mathf.Abs(Mathf.DeltaAngle(state.angle, state.hostAnchorAngle)) > 2.0f) { enemySendReasons.velocity++; return true; }
            Vector2 predicted = state.hostAnchorPos + state.hostAnchorVel * (now - state.hostAnchorTime);
            bool drift = ((Vector2)state.position - predicted).sqrMagnitude > HostProjectileDriftUnits * HostProjectileDriftUnits;
            // Sprite changes bypass the drift confirmation mutation even if both changed.
            if (LoopSpriteDirty(state, drift, now))
            {
                if (drift) enemySendReasons.drift++;
                else enemySendReasons.sprite++;
                return true;
            }
            if (drift)
            {
                enemySendReasons.drift++;
                state.hostConfirmSend = true;
                return true;
            }
            if (state.hostConfirmSend) { state.hostConfirmSend = false; enemySendReasons.confirm++; return true; }
            if (!(now >= state.hostKeepaliveAt)) return false;
            enemySendReasons.keepalive++;
            return true;
        }

        private static void MarkHostProjectileSent(NetworkProjectile state, float now)
        {
            Vector2 pos = (Vector2)state.position;
            if (state.hostSendCount == 0 || BraveTime.DeltaTime > 0f)
                state.hostAnchorVel = state.velocity;
            if (state.hostSendCount == 0 || BraveTime.DeltaTime > 0f) state.hostSendCount++;
            state.hostAnchorPos = pos;
            state.hostAnchorTime = now;
            float interval = BraveTime.DeltaTime > 0f ? HostProjectileKeepaliveSeconds : 2f;
            float phase = (state.id % 16u) * (interval / 16f);
            state.hostKeepaliveAt = (float)((Math.Floor((now - phase) / interval) + 1.0) * interval + phase);
            if (state.hostKeepaliveAt - now < 0.0329f) state.hostKeepaliveAt += interval;
            state.hostLastReadPos = pos;
            state.hostLastReadTime = now;
            state.hostAnchorAngle = state.angle;
            state.hostAnchorStoppingTrail = state.stoppingTrailLifetime;
            state.hostAnchorScale = state.scale;
            state.hostAnchorFlags = state.flags;
            state.hostAnchorSpriteId = state.spriteId; state.hostLoopAnchor = HostLoop(state);
        }

        private void ReadHostProjectile(NetworkProjectile state)
        {
            Projectile projectile = state.projectile;
            Vector3 currentPos = projectile.transform.position;
            Vector2 rawVelocity = projectile.specRigidbody != null ? projectile.specRigidbody.Velocity : Vector2.zero;
            // ManualControl bullets (e.g. BossFinalMarineBelch1.SnakeBullet) move by directly writing transform.position
            // while leaving specRigidbody.Velocity == Vector2.zero; synthesize velocity from position delta so clients
            // interpolate smoothly instead of stalling at zero velocity.
            bool synthesizedWallVelocity = false;
            Vector2 synthesizedVelocity = Vector2.zero;
            if (rawVelocity.sqrMagnitude < 0.0001f && state.hostLastReadTime > 0f
                && BraveTime.DeltaTime > 0f && !state.hostPaused)
            {
                float readDt = Time.unscaledTime - state.hostLastReadTime;
                if (readDt > 0.001f && readDt < 0.25f)
                {
                    Vector2 delta = new Vector2(currentPos.x - state.hostLastReadPos.x, currentPos.y - state.hostLastReadPos.y);
                    float deltaSqr = delta.sqrMagnitude;
                    // Ignore tiny jitter (<0.01u) and teleport jumps (>5u in a single sample window).
                    if (deltaSqr > 0.0001f && deltaSqr <= 25f)
                    {
                        synthesizedVelocity = delta / readDt;
                        float maxSpeed = projectile.baseData != null && projectile.baseData.speed > 0f
                            ? Mathf.Max(projectile.baseData.speed * 2.5f, 40f)
                            : 60f;
                        if (synthesizedVelocity.sqrMagnitude > maxSpeed * maxSpeed)
                            synthesizedVelocity = synthesizedVelocity.normalized * maxSpeed;
                        synthesizedWallVelocity = true;
                    }
                }
            }
            state.position = currentPos;
            // delta / readDt uses wall-clock unscaledTime so it is already scaled by Time.timeScale;
            // do not multiply by Time.timeScale a second time.
            state.velocity = synthesizedWallVelocity
                ? synthesizedVelocity
                : rawVelocity * (BraveTime.DeltaTime > 0f ? Time.timeScale : 0f);
            state.damage = projectile.baseData != null ? projectile.baseData.damage : 0.5f;
            state.damageTypes = projectile.damageTypes;
            state.angle = projectile.transform.eulerAngles.z;
            state.flags = (byte)((projectile.IsBlackBullet ? 1 : 0) | (projectile.collidesWithPlayer ? 2 : 0)
                | (projectile.IsReflectedBySword ? 0x40 : 0));
            state.stoppingTrailLifetime = 0f;
            ProjectileTrailRendererController trailController = projectile.TrailRendererController;
            if (trailController != null && trailController.customTrailRenderer != null
                && trailController.isStopping)
            {
                state.flags |= 0x10;
                state.stoppingTrailLifetime = trailController.customTrailRenderer.lifeTime;
                if (trailController.customTrailRenderer.emit) state.flags |= 0x20;
            }
            if (projectile.sprite != null)
            {
                state.spriteId = (ushort)Mathf.Clamp(projectile.sprite.spriteId, 0, ushort.MaxValue);
                state.scale = projectile.sprite.scale;
                if (projectile.sprite.FlipX) state.flags |= 4;
                if (projectile.sprite.FlipY) state.flags |= 8;
            }
        }

        // 对照开关（默认关，测试专用）：恢复 2026-10-19 之前的采样口径——查询时间就是
        // "真实时间 - Delay"，本端 hit-stop 期间照样前进。用来在同一 DLL 上做同场 A/B。
        internal static readonly bool legacyReplicaClock =
            Environment.GetEnvironmentVariable("ETGM_REPLICA_LEGACY_CLOCK") == "1";

        // 诊断（默认关，ETGM_REPLICA_STARVE_DIAG=1）：统计「查询时间超过最新样本」的复制体，
        // 用来判定剩余冻结是不是样本饥饿。只有开关打开时才进入这段代码。
        internal static readonly bool replicaStarveDiag =
            Environment.GetEnvironmentVariable("ETGM_REPLICA_STARVE_DIAG") == "1";
        // 单帧修正限速（默认开）。ETGM_REPLICA_NO_JUMP_CAP=1 用于同 DLL A/B。
        internal static readonly bool replicaJumpCap =
            Environment.GetEnvironmentVariable("ETGM_REPLICA_NO_JUMP_CAP") != "1";
        private bool replicaStarveActive;
        private float replicaStarveSince, replicaStarveMaxAge;
        private int replicaStarveEvents, replicaStarveFrames, replicaStarveCoalesced, replicaStarveLogs;

        private float replicaPresentationTime = -1f;
        private bool replicaClockLogged;
        private void AdvanceReplicaPresentationClock()
        {
            if (legacyReplicaClock)
            {
                if (!replicaClockLogged) { replicaClockLogged = true; LogBoth("REPLICA-CLOCK legacy=1"); }
                replicaPresentationTime = Time.unscaledTime - ProjectileMotionHistory.Delay;
                return;
            }
            float real = Time.unscaledTime;
            if (!IsFinite(real)) return;
            float goal = real - ProjectileMotionHistory.Delay;
            if (replicaPresentationTime < 0f || replicaPresentationTime > goal + 1f)
            {
                replicaPresentationTime = goal;
                return;
            }
            if (!(BraveTime.DeltaTime > 0f)) return;
            if (Math.Abs(replicaPresentationTime - goal) > 1f)
            {
                replicaPresentationTime = goal;
                return;
            }
            float gap = goal - replicaPresentationTime;
            if (gap <= 0f) { replicaPresentationTime = goal; return; }
            float delta = BraveTime.DeltaTime > 0f ? Time.unscaledDeltaTime : 0f;
            if (!IsFinite(delta) || delta < 0f) delta = 0f;
            if (delta > gap) delta = gap;
            float rate = gap > 0.25f ? 2f : 1.15f;
            float step = delta * rate;
            replicaPresentationTime += step > gap ? gap : step;
        }

        private void ReplicaStarveObserve(int starved, float maxAge)
        {
            float now = Time.unscaledTime;
            if (starved > 0)
            {
                replicaStarveFrames++;
                if (maxAge > replicaStarveMaxAge) replicaStarveMaxAge = maxAge;
                if (replicaStarveActive) return;
                replicaStarveActive = true; replicaStarveSince = now; replicaStarveEvents++;
                if (replicaStarveLogs < 300)
                {
                    replicaStarveLogs++;
                    LogBoth("REPLICA-STARVE begin t=" + now + " starved=" + starved
                        + " ageMs=" + Mathf.RoundToInt(maxAge * 1000f)
                        + " scale=" + Time.timeScale);
                }
                return;
            }
            if (!replicaStarveActive) return;
            replicaStarveActive = false;
            if (replicaStarveLogs < 300)
            {
                replicaStarveLogs++;
                LogBoth("REPLICA-STARVE end t=" + now
                    + " durMs=" + Mathf.RoundToInt((now - replicaStarveSince) * 1000f)
                    + " maxAgeMs=" + Mathf.RoundToInt(replicaStarveMaxAge * 1000f)
                    + " coalesced=" + replicaStarveCoalesced
                    + " events=" + replicaStarveEvents + " frames=" + replicaStarveFrames);
            }
            replicaStarveMaxAge = 0f; replicaStarveCoalesced = 0;
        }

        private void TickProjectileSync(float dt)
        {
            RecycleHostProjectileStates();
            AdvanceReplicaPresentationClock();
            SourceClockDiagLog();
            LogTrapAuthority();
            BirthGroupDiagLog();
            if (hosting && !IsClient)
            {
                // F1 兜底：LateUpdate 未执行/异常时在 Tick 入口 flush（有界延迟 <=1 帧）；正常路径空操作。
                FlushBirthGroupBatch(true);
                projectileSendTimer -= dt;
                if (projectileSendTimer <= 0f)
                {
                    projectileSendTimer = ProjectileSnapshotInterval;
                    birthGroupScanCapture = true;
                    try
                    {
                        RescanEnemyProjectiles();
                    }
                    finally { birthGroupScanCapture = false; }
                }
                scratchRemovedProjectiles.Clear();
                List<uint> removed = scratchRemovedProjectiles;
                scratchLiveProjectiles.Clear();
                List<NetworkProjectile> live = scratchLiveProjectiles;
                float now = Time.unscaledTime;
                foreach (KeyValuePair<uint, NetworkProjectile> entry in hostProjectiles)
                {
                    // #248：本帧未 flush 的出生批成员由 LateUpdate 首发（组包+封口），tick 普通分包不抢先，
                    // 否则收端会先以普通更新包看到新 id、组键不匹配。
                    if (entry.Value.birthBatchPending) continue;
                    Projectile projectile = entry.Value.projectile;
                    if (projectile == null || !projectile.gameObject.activeInHierarchy || projectile.specRigidbody == null)
                    { removed.Add(entry.Key); continue; }
                    if (!projectile.specRigidbody.enabled)
                    {
                        HostProjectileReflection reflection;
                        bool awaiting = false;
                        if (hostProjectileReflections.TryGetValue(projectile, out reflection)
                            && HostReflectionCurrent(reflection)
                            && reflection.authority.Phase == ProjectileReflectionPhase.AwaitingApplication
                            && now < reflection.applicationDeadline && !reflection.endpoint.CanSimulate)
                        {
                            foreach (ReflectionTransportPeer peer in reflectionTransportPeers.Values)
                            {
                                if (!ReflectionTransportPeerCurrent(peer) || !peer.ready || peer.delivery == null
                                    || peer.delivery.Closed
                                    || !peer.delivery.Route.Remote.Equals(reflection.authority.Holder)
                                    || !peer.delivery.Route.Contains(reflection.authority.CurrentLease)) continue;
                                awaiting = true;
                                break;
                            }
                        }
                        // On expiry use normal unsettled removal (quarantine + Retire),
                        // never resume simulation without a matching Applied.
                        if (awaiting)
                        {
                            if (now < reflection.nextStoppedSample) continue;
                            reflection.nextStoppedSample = now + HostProjectileKeepaliveSeconds;
                            entry.Value.velocity = Vector2.zero;
                            entry.Value.hostSendCount = 0;
                            entry.Value.hostConfirmSend = false;
                            live.Add(entry.Value);
                        }
                        else removed.Add(entry.Key);
                        continue;
                    }
                    ReadHostProjectile(entry.Value);
                    if (HostProjectileNeedsSend(entry.Value, now, hostProjectiles.Count))
                    {
                        MarkHostProjectileSent(entry.Value, now);
                        live.Add(entry.Value);
                    }
                }
                RemoveHostProjectilesBatched(removed);
                // #246：本采样 tick 只取一次源时刻，该 tick 的所有分包共用（plan B.3）。
                if (live.Count > 0)
                {
                    uint sourceMillis = SourceMillisNow();
                    for (int start = 0; start < live.Count; start += MaxProjectileSnapshotRecords)
                        BroadcastProjectileChunk(live, start, Math.Min(MaxProjectileSnapshotRecords, live.Count - start), sourceMillis);
                    live.Clear();
                }
            }
            else if (IsClient) TickRemoteProjectiles();
        }

        private int ComparePendingProjectiles(uint left, uint right)
        {
            NetworkProjectile a, b;
            bool hasA = pendingProjectiles.TryGetValue(left, out a);
            bool hasB = pendingProjectiles.TryGetValue(right, out b);
            if (!hasA || !hasB) return hasA ? -1 : hasB ? 1 : left.CompareTo(right);
            int order = a.receivedAt.CompareTo(b.receivedAt);
            return order != 0 ? order : left.CompareTo(right);
        }

        private void TickRemoteProjectiles()
        {
            TickMeduziProjectileVisuals();
            if (!CanCreateEnemyDummies() || remoteProjectileTickActive) return;
            remoteProjectileTickActive = true;
            try
            {
                // #248：先处理组账本（prepare/commit/释放），再走普通 pending。
                TickBirthGroups();
                List<uint> queued = scratchPendingProjectileIds;
                foreach (uint id in pendingProjectiles.Keys) queued.Add(id);
                if (queued.Count > 1)
                {
                    if (pendingProjectileOrder == null) pendingProjectileOrder = ComparePendingProjectiles;
                    queued.Sort(pendingProjectileOrder);
                }
                // P1 pin：容量/TTL/主循环一律按"非组 pending 数"计；held 成员由组账本处理。
                int nonGroupPending = pendingProjectiles.Count - birthGroupLedger.HeldInPendingCount;
                if (nonGroupPending < 0) nonGroupPending = 0;
                int ordinaryProcessed = 0;
                for (int i = 0; i < queued.Count && ordinaryProcessed < PendingProjectilePolicy.PendingCapacity; i++)
                {
                    NetworkProjectile state;
                    if (!pendingProjectiles.TryGetValue(queued[i], out state)) continue;
                    if (state.birthGroupKey != 0u || preparedProjectiles.ContainsKey(state.id)) continue;
                    ordinaryProcessed++;
                    if (state.AdvanceSilence(BraveTime.DeltaTime, Time.frameCount) > PendingProjectileExpirySeconds) { pendingProjectiles.Remove(state.id); ReturnClientNetworkProjectile(state); continue; }
                    // R5 (plan 8.2.3/8.2.6): a snapshot refresh must not extend
                    // the life of a spawn whose template never arrived.  The
                    // window is measured from the first sighting and ends with
                    // an explicit record, so no invisible dangerous bullet can
                    // stay pending forever.
                    EnemyState owner;
                    enemyStates.TryGetValue(state.owner, out owner);
                    bool templateResolved = ResolveProjectilePrefab(state, owner) != null;
                    if (!templateResolved && owner != null && owner.actor != null)
                        templateResolved = ResolveProjectilePrefab(state, null) != null;
                    // The prefab alone cannot spawn a corpse. Keep missing frames on
                    // the same first-sighting deadline and capacity as missing prefabs.
                    if (templateResolved && state.kind == CorpseProjectileKind)
                        templateResolved = ResolveCorpseCollection(state, owner) != null;
                    PendingProjectilePolicy.Decision decision = PendingProjectilePolicy.Decide(templateResolved,
                        Time.unscaledTime - state.receivedAt, nonGroupPending);
                    if (decision == PendingProjectilePolicy.Decision.DropTemplateMissing)
                    {
                        pendingProjectiles.Remove(state.id);
                        pendingProjectileTemplateDrops++;
                        // 陷阱家族的 owner 不是敌人 id：它没有"实体 guid 描述符"可要，
                        // 别把它塞进 `missingEnemyIds` 让权威端去查一个不存在的敌人。
                        if (!IsTrapOwner(state.owner)) missingEnemyIds.Add(state.owner);
                        else trapBulletIndexMisses++;
                        ReturnClientNetworkProjectile(state);
                        continue;
                    }
                    if (decision == PendingProjectilePolicy.Decision.DropOverflow)
                    {
                        pendingProjectiles.Remove(state.id);
                        pendingProjectileOverflowDrops++;
                        ReturnClientNetworkProjectile(state);
                        continue;
                    }
                    if (!templateResolved) { pendingProjectileTemplateRetries++; continue; }
                    // Unresolved templates spend no native creation slot. Refusal
                    // preserves the original arrival time and the latest sample.
                    if (CreateRemoteProjectile(state))
                    {
                        pendingProjectiles.Remove(state.id);
                        // #70 momus-70b: count the recovery HERE, after the create really materialized,
                        // not at snapshot decode time.
                        if (lateCreateProjectileIds.Remove(state.id)) projectileLateCreateRecovered++;
                    }
                }
                List<uint> expired = scratchExpiredProjectileIds;
                foreach (NetworkProjectile state in remoteProjectiles.Values) scratchRemoteProjectileStates.Add(state);
                float nativeDelta = BraveTime.DeltaTime;
                int starvedNow = 0;
                float starvedMaxAge = 0f;
                foreach (NetworkProjectile state in scratchRemoteProjectileStates)
                {
                    NetworkProjectile current;
                    if (!remoteProjectiles.TryGetValue(state.id, out current) || !ReferenceEquals(current, state)) continue;
                    float silence = state.AdvanceSilence(nativeDelta, Time.frameCount);
                    if (state.projectile == null || (state.motion.Count < 1 && silence > PendingProjectileExpirySeconds)
                        || silence > RemoteProjectileExpirySeconds)
                    { expired.Add(state.id); continue; }
                    ApplyProjectileVisual(state, nativeDelta);
                    Projectile projectile = state.projectile;
                    TickRemoteProjectilePresentation(projectile, nativeDelta);
                    if (projectile == null || !remoteProjectiles.TryGetValue(state.id, out current)
                        || !ReferenceEquals(current, state)) continue;
                    if (state.committedFrame == Time.frameCount) continue;
                    // #13: Client optimistic reflection prediction (Hitstop / Flying / timeout rollback).
                    if (state.reflectionPrediction.Active
                        && TickClientReflectionPrediction(state, projectile, Time.unscaledTime, nativeDelta))
                        continue;
                    if (replicaStarveDiag)
                    {
                        float newest = state.motion.NewestTime;
                        float age = newest < 0f ? 0f : replicaPresentationTime - newest;
                        if (age > 0.002f)
                        {
                            starvedNow++;
                            if (age > starvedMaxAge) starvedMaxAge = age;
                        }
                        if (state.motion.coalescedArrivals != 0)
                        {
                            replicaStarveCoalesced += state.motion.coalescedArrivals;
                            state.motion.coalescedArrivals = 0;
                        }
                    }
                    float x, y, z;
                    Vector2 target;
                    byte sampleMode = SourceSampleClock.ModeHold;
                    if (!SourceClock.Legacy && state.motion.Count > 0)
                    {
                        // #246 共享取样合同（两通道一致）：表现钟按 BraveTime.DeltaTime 推进（本地 hit-stop
                        // 停钟）；历史覆盖内插值，超过最新样本有界外推，超限 HOLD 不再前进。
                        // 二次对照（ETGM_REPLICA_LEGACY_CLOCK=1）：查询用墙钟；默认按游戏时间推进。
                        float sampleDelay = ProjectileMotionHistory.Delay;
                        if ((state.flags & 0x40) != 0
                            || (state.reflectionLeaseNativeSource.HasValue && state.reflectionLeaseNativeSource.Value))
                            sampleDelay = Tier0ReflectionPresentationDelay();
                        if (legacyReplicaClock) state.clock.Align(Time.unscaledTime - sampleDelay);
                        else state.clock.Advance(Time.unscaledTime - sampleDelay,
                            nativeDelta > 0f ? Time.unscaledDeltaTime : 0f, Time.frameCount);
                        sampleMode = state.clock.SampleTarget(ref state.motion, RemoteProjectileExtrapolationLimit,
                            state.velocity.x, state.velocity.y, out x, out y, out z);
                        SourceClockCountMode(sampleMode);
                        SourceClockTraceRecord(0, state.owner, state.id, state.sourceMillis, state.lastPacket,
                            state.clock.DisplayTime, sampleMode, state.flags);
                        target = new Vector2(x, y);
                    }
                    else
                    {
                        target = state.motion.TrySample(replicaPresentationTime, out x, out y, out z)
                            ? new Vector2(x, y) : (Vector2)state.position;
                    }
                    if (state.reflectionPrediction.Phase == ClientReflectionPredictionPhase.Converging)
                    {
                        target += state.reflectionPrediction.VisualOffset;
                    }
                    if (visualOnlyReplicas)
                    {
                        // Visual-only: the same sampled target, written straight into the
                        // transform. No physics step, no swept collision, no native movement.
                        Vector3 placed = projectile.transform.position;
                        placed.x = target.x;
                        placed.y = target.y;
                        projectile.transform.position = placed;
                        state.clientSnapped = false;
                        state.clientHasPendingSample = false;
                        continue;
                    }
                    // #23：单帧修正限速。冻结/断包恢复时，目标可能一次领先好几个帧；原来直接
                    // 用「(target - pos) / dt」会把它写成一次瞬移。这里把单帧位移限制在
                    // 「历史平均速度 × dt × 2」以内，余量在随后几帧里按同样上限追上，
                    // 正常运动（误差 < 一半）完全不受影响。
                    if (!SourceClock.Legacy)
                    {
                        // #246：回正同样有界——单帧位移 ≤ max(recentSpeed×dt×2, 0.02px)，余量后续帧追，
                        // 不一次补完；SOURCE_RELOCATED 帧豁免一次。
                        if (state.relocateFrame) state.relocateFrame = false;
                        else if (replicaJumpCap)
                        {
                            float tx = target.x, ty = target.y;
                            // #279：#246 回正限速改为表现钟实例内的 distance-ring 长帧拆分预算。
                            state.clock.ClampCorrection(ref tx, ref ty,
                                projectile.transform.position.x, projectile.transform.position.y,
                                state.motion.RecentSpeed(), nativeDelta > 0f ? Time.unscaledDeltaTime : 0f, state.velocity.magnitude);
                            target = new Vector2(tx, ty);
                        }
                    }
                    else if (replicaJumpCap && state.motion.Count >= 3)
                    {
                        Vector2 here = projectile.transform.position;
                        float recent = state.motion.RecentSpeed();
                        float limit = recent * nativeDelta * 2f;
                        if (!(limit > 0.02f)) limit = 0.02f;
                        Vector2 delta = target - here;
                        float distance = delta.magnitude;
                        if (distance > limit) target = here + delta * (limit / distance);
                    }
                    Vector2 hereNow = projectile.transform.position;
                    if (IsFinite(nativeDelta) && nativeDelta > 0.0001f)
                    {
                        float queryTime = !SourceClock.Legacy ? state.clock.DisplayTime : replicaPresentationTime;
                        Vector2 expected = hereNow + state.clientSmoothVel * nativeDelta;
                        float corrSq = (expected - target).sqrMagnitude;
                        bool sampleReached = state.clientHasPendingSample && queryTime >= state.clientPendingSampleTime;
                        if (corrSq > 0.0016f && corrSq < 2.25f)
                        {
                            DrawSmoothing.Corrected(projectile, expected, target);
                            if (sampleReached)
                            {
                                state.clientHasPendingSample = false;
                                state.clientSnapped = false;
                            }
                        }
                        else if (sampleReached)
                        {
                            state.clientHasPendingSample = false;
                            state.clientSnapped = false;
                        }
                    }
                    // Use the native step for swept collision, including slow motion
                    // and pause. Do not teleport/reinitialize to repair prediction drift.
                    if (IsFinite(nativeDelta) && nativeDelta > 0f)
                    {
                        Vector2 vel = (target - hereNow) / nativeDelta;
                        projectile.specRigidbody.Velocity = vel;
                        state.clientSmoothVel = Vector2.Lerp(state.clientSmoothVel, vel, 0.5f);
                    }
                    else
                    {
                        projectile.specRigidbody.Velocity = Vector2.zero;
                    }
                }
                if (replicaStarveDiag) ReplicaStarveObserve(starvedNow, starvedMaxAge);
                foreach (uint id in expired) DestroyRemoteProjectile(id, false);
            }
            finally
            {
                scratchPendingProjectileIds.Clear();
                scratchExpiredProjectileIds.Clear();
                scratchRemoteProjectileStates.Clear();
                remoteProjectileTickActive = false;
            }
        }

        // #246：sourceMillis 由调用方在"采样 tick"取一次并传给本 tick 的所有分包（不得在 send 时
        // 重取）；包体一旦构建，源时刻随包保存，跨帧排队时不会改变。
        private void BroadcastProjectileChunk(List<NetworkProjectile> states, int start, int count,
            uint sourceMillis)
        {
            byte[] packet = ProjectileChunkScratch(count);
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgProjectileSnapshot;
            packet[5] = ProtocolRevision;   // #246：版本字节（原来恒 0 的保留位）
            packet[6] = (byte)count;
            packet[7] = 0x00; // 扫描、OFF、失败重发均复用组片缓冲，显式清标记。
            ProjectileWire.WriteUInt32(packet, 8, ++projectileSequence);
            ProjectileWire.WriteUInt32(packet, ProjectileSourceOffset, sourceMillis);
            for (int i = 0; i < count; i++)
            {
                NetworkProjectile state = states[start + i];
                state.sourceMillis = sourceMillis;
                WriteProjectileRecord(packet, ProjectileHeaderSize + i * ProjectileRecordSize, state);
            }
            int mask;
            int packedLength = ProjectileWire.GetPackedRecordsLength(packet, ProjectileHeaderSize, out mask);
            if (packedLength != 0)
            {
                int slot = packedLength / 4;
                byte[] packed = packedProjectileChunks[slot];
                if (packed == null) packedProjectileChunks[slot] = packed = new byte[packedLength];
                ProjectileWire.PackRecordsInto(packet, ProjectileHeaderSize, mask, packed);
                packet = packed;
            }
            BroadcastProjectilePacket(packet);
        }

        private bool BroadcastProjectilePacket(byte[] packet)
        {
            return BroadcastWorldPacket(packet);
        }

        private byte[] ProjectileChunkScratch(int count)
        {
            byte[] packet = projectileChunks[count];
            if (packet == null) projectileChunks[count] = packet = new byte[ProjectileHeaderSize + count * ProjectileRecordSize];
            return packet;
        }

        // #248：52B 记录编码（原 BroadcastProjectileChunk 循环内联体抽取）；发送帧批在抓取时刻
        // 用它写捕获快照，flush 只复制字节、不重读 state（保 #246 样本值=样本时刻语义）。
        private void WriteProjectileRecord(byte[] packet, int offset, NetworkProjectile state)
        {
            ProjectileWire.WriteUInt32(packet, offset, state.id);
            ProjectileWire.WriteUInt16(packet, offset + 4, (ushort)state.owner);
            packet[offset + 6] = state.kind;
            packet[offset + 7] = state.flags;
            ProjectileWire.WriteUInt16(packet, offset + 8, state.template);
            packet[offset + 10] = state.module;
            packet[offset + 11] = state.variant;
            ProjectileWire.WriteSingle(packet, offset + 12, state.position.x);
            ProjectileWire.WriteSingle(packet, offset + 16, state.position.y);
            ProjectileWire.WriteSingle(packet, offset + 20, state.velocity.x);
            ProjectileWire.WriteSingle(packet, offset + 24, state.velocity.y);
            ProjectileWire.WriteSingle(packet, offset + 28, state.damage);
            ProjectileWire.WriteUInt32(packet, offset + 32, unchecked((uint)(int)state.damageTypes));
            ProjectileWire.WriteUInt16(packet, offset + 36, state.spriteId);
            ProjectileWire.WriteUInt16(packet, offset + 38, (ushort)(Mathf.Repeat(state.angle, 360f) * 65535f / 360f));
            ProjectileWire.WriteSingle(packet, offset + 40, state.scale.x);
            ProjectileWire.WriteSingle(packet, offset + 44, state.scale.y);
            ProjectileWire.WriteSingle(packet, offset + 48, state.stoppingTrailLifetime);
        }

        // Sequence comparison for one entity, correct across uint wrap-around:
        // the signed difference of the two unsigned values is positive exactly
        // when `incoming` is logically newer than `previous`.
        private static bool IsProjectileSampleNewer(uint incoming, uint previous)
        {
            return unchecked((int)(incoming - previous)) > 0;
        }

        private void HandleProjectileSnapshot(byte[] packet)
        {
            if (packet == null || !ShotRecordLayout.IsCompleteProjectileAt(packet, 0, packet.Length))
            {
                projectileSnapshotShapeRejected++;
                return;
            }
            if (packet[6] == 0)
            {
                // #248：count=0 是出生组封口（[8..11]=totalMembers、[12..15]=组键）。
                // 必须在 ProfileEntityRecords/Observe/Classify 之前分流（§19.2/§21.2）：
                // 封口不计 projectileSnapshotsReceived、不进 offset 估计、不进记录循环。
                HandleBirthGroupSeal(packet);
                return;
            }
            bool explicitBirth = packet[7] == ShotRecordLayout.BirthMemberPacket;
            ProfileEntityRecords(packet[6]);
            uint sequence = BitConverter.ToUInt32(packet, 8);
            // #246：16B 头的源采样时刻（本次采样 tick 共用）；经 host 常数 offset 映射到本地真实时间轴。
            // legacy 开关下退回 134 语义（到达时间 key、无外推）。
            uint sourceMillis = BitConverter.ToUInt32(packet, ProjectileSourceOffset);
            float arrivedAt = SampleArrivalTime();
            float mappedTime = arrivedAt;
            if (!SourceClock.Legacy)
            {
                if (!projectileSourceOffset.Observe(sourceMillis, arrivedAt, sequence))
                {
                    sourceClockAnomalies++;
                    return;
                }
                mappedTime = projectileSourceOffset.Map(sourceMillis);
                // #246 分类计数：源端停顿与网络缺口分开（只读，有界日志见 SourceClockDiagLog）。
                byte gapKind = projectileSourceOffset.Classify(sourceMillis, arrivedAt);
                if (gapKind == 1) sourceClockNetGaps++;
                else if (gapKind == 2) sourceClockSourceStalls++;
            }
            projectileSnapshotsReceived++;
            PruneLateCreateProjectiles();
            for (int i = 0; i < packet[6]; i++)
            {
                int offset = ProjectileHeaderSize + i * ProjectileRecordSize;
                uint id = BitConverter.ToUInt32(packet, offset);
                bool tombstoned = removedProjectileIds.Contains(id);
                if (tombstoned)
                {
                    projectileTombstoneSkips++;
                    if (!explicitBirth) continue;
                }
                else if (lateCreateProjectileIds.ContainsKey(id))
                {
                    // #70: the remove arrived before this create（短命弹：可靠 remove 追上了不可靠的
                    // 首个快照）. The marker is consumed only where the create really materializes (the
                    // pending pass), so a record this run later refuses (kind/queue/template) counts as
                    // an attempt here and is never reported as a recovered create (momus-70b).
                    projectileLateCreateAttempted++;
                }
                // Decode and validate from the packet before touching any state
                // object, so an existing sample can be updated in place instead
                // of allocating a replacement every 50ms for every bullet.
                ushort owner = BitConverter.ToUInt16(packet, offset + 4);
                byte kind = packet[offset + 6];
                byte flags = packet[offset + 7];
                ushort template = BitConverter.ToUInt16(packet, offset + 8);
                byte module = packet[offset + 10];
                byte variant = packet[offset + 11];
                Vector3 position = new Vector3(BitConverter.ToSingle(packet, offset + 12),
                    BitConverter.ToSingle(packet, offset + 16), -1f);
                Vector2 velocity = new Vector2(BitConverter.ToSingle(packet, offset + 20),
                    BitConverter.ToSingle(packet, offset + 24));
                float damage = BitConverter.ToSingle(packet, offset + 28);
                CoreDamageTypes damageTypes = (CoreDamageTypes)BitConverter.ToInt32(packet, offset + 32);
                ushort spriteId = BitConverter.ToUInt16(packet, offset + 36);
                float angle = BitConverter.ToUInt16(packet, offset + 38) * 360f / 65535f;
                Vector2 scale = new Vector2(BitConverter.ToSingle(packet, offset + 40),
                    BitConverter.ToSingle(packet, offset + 44));
                float stoppingTrailLifetime = BitConverter.ToSingle(packet, offset + 48);
                if (id == 0 || (kind > 3 && !(IsTrapOwner(owner) && kind == RoomChallengeProjectileKind)
                        && kind != CorpseProjectileKind)
                    || (kind == CorpseProjectileKind && template == 0 && module == 0 && variant == 0)
                    || damage < 0f
                    || !IsFinite(position.x) || !IsFinite(position.y) || !IsFinite(velocity.x)
                    || !IsFinite(velocity.y) || !IsFinite(damage) || !IsFinite(scale.x)
                    || !IsFinite(scale.y) || !IsFinite(stoppingTrailLifetime)
                    || stoppingTrailLifetime < 0f) continue;
                if (tombstoned)
                {
                    birthGroupLedger.NoteTombstonedMember(sourceMillis, id, Time.unscaledTime, explicitBirth);
                    continue;
                }
                NetworkProjectile previous;
                bool existed = remoteProjectiles.TryGetValue(id, out previous)
                    || pendingProjectiles.TryGetValue(id, out previous)
                    || preparedProjectiles.TryGetValue(id, out previous);
                if (existed && !IsProjectileSampleNewer(sequence, previous.sequence)) continue;
                if (existed && (previous.kind == CorpseProjectileKind || kind == CorpseProjectileKind)
                    && (previous.kind != kind || previous.template != template || previous.module != module
                        || previous.variant != variant || previous.owner != owner)) continue;
                NetworkProjectile state = existed ? previous : (IsClient ? RentClientNetworkProjectile() : new NetworkProjectile());
                if (!existed)
                {
                    state.receivedAt = Time.unscaledTime;
                    state.clockCalibration = projectileSourceOffset.Recalibrations;
                }
                if (!SourceClock.Legacy)
                {
                    // #246/#829/#920：写历史前只拒源时间领先表现钟 >250ms；负漂移的迟到样本仍按 seq 入历史。
                    // bit7 明确重定位则对齐表现钟并豁免一次回正限速。
                    bool relocated = (flags & 0x80) != 0;
                    // 首样本只做锚定、不做异常判定（首个包延迟大时不会让该 id 永久被丢）。
                    bool firstSample = !state.clock.Seeded;
                    if (firstSample) state.clock.Seed(SourceClock.InitialDisplayTime(replicaPresentationTime, Time.unscaledTime));
                    if (state.clockCalibration != projectileSourceOffset.Recalibrations)
                    {
                        state.clockCalibration = projectileSourceOffset.Recalibrations;
                        state.motion = default(ProjectileMotionHistory);
                        state.clock.Align(Time.unscaledTime - ProjectileMotionHistory.Delay);
                    }
                    if (relocated)
                    {
                        state.clock.Relocate(Time.unscaledTime - ProjectileMotionHistory.Delay);
                        state.relocateFrame = true;
                        sourceClockRelocations++;
                    }
                    else if (!firstSample)
                    {
                        if (SourceClock.IsFutureSampleAnomaly(mappedTime, state.clock.DisplayTime, arrivedAt))
                        {
                            state.clock.Anomaly();
                            sourceClockAnomalies++;
                            continue;
                        }
                    }
                }
                state.id = id;
                state.owner = owner;
                state.kind = kind;
                state.flags = flags;
                state.template = template;
                state.module = module;
                state.variant = variant;
                state.position = position;
                state.velocity = velocity;
                state.damage = damage;
                state.damageTypes = damageTypes;
                AcceptLoopSnapshot(state, spriteId);
                state.angle = angle;
                state.scale = scale;
                state.stoppingTrailLifetime = stoppingTrailLifetime;
                state.sequence = sequence;
                state.sourceMillis = sourceMillis;
                // TTL/新鲜度仍用到达时间（lastPacket），历史 key 用源时间映射值；两者不混。
                state.lastPacket = arrivedAt;
                state.silence = 0f;
                if (existed && state.projectile != null)
                {
                    state.clientSnapped = true;
                    state.clientPendingSampleTime = mappedTime;
                    state.clientHasPendingSample = true;
                }
                state.motion.Add(position.x, position.y, position.z, mappedTime, sequence, velocity.x, velocity.y);
                if (!existed)
                {
                    // 普通首见不碰组账本（即使同毫秒）；后续更新不清除已有归属。
                    BirthGroupLedger.MemberAction groupAction = explicitBirth
                        ? birthGroupLedger.NoteMember(sourceMillis, id, Time.unscaledTime, explicitBirth)
                        : BirthGroupLedger.MemberAction.Passthrough;
                    if (groupAction == BirthGroupLedger.MemberAction.Claim
                        || groupAction == BirthGroupLedger.MemberAction.Candidate)
                    {
                        state.birthGroupKey = sourceMillis;
                        BirthGroupTraceRecord(BirthGroupTraceRow.StageReceive, id, sourceMillis, 0, 0, 0);
                    }
                    else
                    {
                        state.birthGroupKey = 0u;
                    }
                }
                if (state.projectile == null) pendingProjectiles[id] = state;
                else if (!preparedProjectiles.ContainsKey(id)) remoteProjectiles[id] = state;
                // prepared 成员的逐 tick 更新只原地更新 state，不写 live 两表（§22.1③）。
            }
        }

        // Plan 6.4/R5 (8.2.4): a bullet that arrives after its owner died must
        // still resolve its template, and the cache must name the *resource*
        // rather than the owner.  The key is the content (enemy guid + bullet
        // index, or gun id + tuple) with field equality; the owner id lives in a
        // separate association index, so two identical owners share one entry and
        // an eviction can never drop a template another live owner still needs.
        private readonly Dictionary<ProjectileResourceKey, Projectile> enemyBulletTemplates =
            new Dictionary<ProjectileResourceKey, Projectile>();
        private const int EnemyBulletTemplateCapacity = ProjectileTemplateCachePolicy.ResourceCapacity;
        private long deadOwnerBulletSpawns;
        private long enemyBulletTemplateEvictions, enemyBulletTemplatePinned;
        // Resource-keyed telemetry, derived from the authoritative live/pending
        // maps (never a separately maintained count that can drift or go negative).
        private long enemyBulletTemplateResources, enemyBulletTemplateLiveRefs, enemyBulletTemplatePendingRefs;
        private long ownerResourceIndexSize;
        private readonly Dictionary<int, ProjectileResourceKey> ownerResourceKeys =
            new Dictionary<int, ProjectileResourceKey>();
        private const int OwnerResourceIndexCapacity = 2048;
        private readonly int[] scratchResourceOwners = new int[64];
        // F1: creations that failed after the object existed.  The object is
        // destroyed, so a retry can succeed without leaving an unregistered,
        // unstoppable half-created bullet behind.
        private long projectileCreationFailures;
        // R5 (plan 8.2.3/8.2.6): the bounded pending path for a spawn whose
        // template descriptor has not arrived yet.
        private long pendingProjectileTemplateRetries, pendingProjectileTemplateDrops, pendingProjectileOverflowDrops;

        // A shared actor collapses multiple IDs into one index entry. On count mismatch
        // or an invalid hit, preserve first-match order and Unity null equality.
        private bool ScanProjectileOwner(AIActor actor, out int id)
        {
            foreach (KeyValuePair<int, EnemyState> entry in enemyStates)
                if (entry.Value.actor == actor && (!sessionStarted || entry.Value.floor == hostFloorCounter))
                { id = entry.Key; return true; }
            id = -1;
            return false;
        }

        // Bank and Beholster override templates are named by the live or terminal enemy GUID.
        private string ResourceGuidFor(int ownerId)
        {
            EnemyState state;
            if (enemyStates.TryGetValue(ownerId, out state) && !string.IsNullOrEmpty(state.guid)) return state.guid;
            string terminal = DeadEnemyGuid(ownerId);
            if (!string.IsNullOrEmpty(terminal)) return terminal;
            return null;
        }

        private bool ResolveResourceKey(NetworkProjectile state, out ProjectileResourceKey key)
        {
            if (state.kind == CorpseProjectileKind
                || (IsTrapOwner(state.owner) && (state.kind == RoomChallengeProjectileKind || state.kind == ForgeHammerProjectileKind)))
            { key = default(ProjectileResourceKey); return false; }
            bool needsGuid = state.kind == 0 || state.kind == BeholsterOverrideProjectileKind;
            string guid = needsGuid ? ResourceGuidFor(state.owner) : null;
            if (needsGuid && string.IsNullOrEmpty(guid)) { key = default(ProjectileResourceKey); return false; }
            ProjectileResourceKey candidate = new ProjectileResourceKey(guid, state.template, state.kind,
                state.module, state.variant);
            ProjectileResourceKey indexed;
            if (ownerResourceKeys.TryGetValue(state.owner, out indexed) && indexed.Equals(candidate))
            {
                key = indexed;
                return true;
            }
            if (ownerResourceKeys.Count >= OwnerResourceIndexCapacity && !ownerResourceKeys.ContainsKey(state.owner))
            {
                // Bounded: the association index is an optimisation, never the
                // identity.  Dropping the oldest alias cannot change resolution.
                int count = 0;
                foreach (int owner in ownerResourceKeys.Keys)
                {
                    scratchResourceOwners[count++] = owner;
                    if (count == scratchResourceOwners.Length) break;
                }
                for (int i = 0; i < count; i++) ownerResourceKeys.Remove(scratchResourceOwners[i]);
            }
            ownerResourceKeys[state.owner] = candidate;
            ownerResourceIndexSize = ownerResourceKeys.Count;
            key = candidate;
            return true;
        }

        private Projectile ResolveProjectilePrefab(NetworkProjectile state, EnemyState owner)
        {
            if (state.kind == CorpseProjectileKind)
            {
                KilledEnemiesBecomeProjectileModifier modifier = FullStarModifier();
                return modifier != null ? modifier.BaseProjectile : null;
            }
            if (IsTrapOwner(state.owner) && state.kind == RoomChallengeProjectileKind)
                return ResolveRoomChallengeProjectile(state);
            if (IsTrapOwner(state.owner) && state.kind == ForgeHammerProjectileKind)
                return ResolveForgeHammerProjectilePrefab(state);
            ProjectileResourceKey cacheKey;
            bool named = ResolveResourceKey(state, out cacheKey);
            Projectile cached;
            if (named && enemyBulletTemplates.TryGetValue(cacheKey, out cached) && cached != null) return cached;
            // 陷阱/建筑类炮塔的弹丸（owner 家族 + 32 位内容指纹）。放在敌人那一路**之后**：
            // 万一真有敌人拿到 `0xFFFF` 这个 id，它自己的 bank 解析先跑，只有解析不出来才落到这里。
            if (IsTrapOwner(state.owner))
            {
                Projectile trapPrefab = LookupTrapBulletPrefab(state);
                if (trapPrefab == null && EnsureTrapBulletIndex()) trapPrefab = LookupTrapBulletPrefab(state);
                if (trapPrefab == null) trapBulletIndexMisses++;
                return trapPrefab;
            }
            if (state.kind == 0)
            {
                // The owner's live actor is the fast path; when it is gone the same
                // bullet bank is reachable from the enemy *prefab* the guid names, so a
                // late projectile resolves its real template without reviving the owner
                // or running any AI (plan 8.2 step 3).
                AIActor bankSource = owner != null && owner.actor != null ? owner.actor : ResolveEnemyTemplate(state.owner);
                if (bankSource == null) return null;
                AIBulletBank bank = bankSource.bulletBank;
                if (bank == null || state.template >= bank.Bullets.Count) return null;
                GameObject prefab = bank.Bullets[state.template].BulletObject;
                if (prefab != null) return prefab.GetComponent<Projectile>();
                Gun gun = bankSource.aiShooter != null ? bankSource.aiShooter.EquippedGun : null;
                return gun != null ? gun.DefaultModule.projectiles[0] : null;
            }
            if (state.kind == BeholsterOverrideProjectileKind)
            {
                Projectile overridePrefab = ResolveBeholsterProjectilePrefab(state, owner);
                if (overridePrefab == null) return null;
                if (owner == null || owner.actor == null)
                {
                    // Glitch DoubleBeholster duplicates tentacles. Select the same prefab
                    // the authority selected, not whichever duplicate Unity enumerated first.
                    NetworkProjectile sourceState;
                    if (hostProjectiles.TryGetValue(state.id, out sourceState))
                        RememberBulletTemplate(sourceState, overridePrefab);
                }
                return overridePrefab;
            }
            return ResolvePlayerShotPrefab(state);
        }

        // The enemy prefab named by the guid, loaded from the database without
        // instantiating it: used only as a template source for a dead owner's bullets.
        private readonly Dictionary<string, AIActor> enemyTemplateCache = new Dictionary<string, AIActor>();

        private AIActor ResolveEnemyTemplate(int ownerId)
        {
            string guid = null;
            EnemyState state;
            if (enemyStates.TryGetValue(ownerId, out state) && !string.IsNullOrEmpty(state.guid)) guid = state.guid;
            if (guid == null) guid = DeadEnemyGuid(ownerId);
            if (guid == null) return null;
            AIActor cached;
            if (enemyTemplateCache.TryGetValue(guid, out cached)) return cached;
            AIActor prefab = null;
            try { prefab = ResolveEnemyResourcePrefab(guid); } catch { }
            if (prefab == null) return null;
            enemyTemplateCache[guid] = prefab;
            return prefab;
        }

        // #23 attribution only: ETGM_REPLICA_NO_PROJECTILE=1 stops the native Projectile component on
        // client replicas, and ETGM_REPLICA_NO_ANIMATOR=1 stops their tk2d animator. Both split
        // ALLOC-ATTR's "other" bucket into "the native replica object itself" vs "the rest".
        // Replicas visibly stop moving/animating in these modes; they are never used for a verdict.
        private static readonly bool auditNoReplicaProjectile =
            Environment.GetEnvironmentVariable("ETGM_REPLICA_NO_PROJECTILE") == "1";
        private static readonly bool auditNoReplicaAnimator =
            Environment.GetEnvironmentVariable("ETGM_REPLICA_NO_ANIMATOR") == "1";
        // Measurement only: switches every Renderer on the replica off, so the render-phase allocation
        // can be attributed to "rendering the replica objects" vs "everything else".
        private static readonly bool auditNoReplicaRender =
            Environment.GetEnvironmentVariable("ETGM_REPLICA_NO_RENDER") == "1";
        // Measurement only: the last component still enabled on a replica is SpeculativeRigidbody (plus
        // its colliders). Switching it off isolates "per-replica physics/late update" from the engine's
        // own pre-render work. Replicas stop colliding in this mode.
        private static readonly bool auditNoReplicaRigidbody =
            Environment.GetEnvironmentVariable("ETGM_REPLICA_NO_RIGIDBODY") == "1";
        // Measurement only: no replica bullet GameObject is created at all. This is the decisive test for
        // "is the client's extra pre-render allocation driven by the number of extra GameObjects".
        // No replica is visible and no replica hit can be reported in this mode.
        private static readonly bool auditNoReplicaCreation =
            Environment.GetEnvironmentVariable("ETGM_REPLICA_OFF") == "1";
        // Visual-only replicas (ETGM_REPLICA_VISUAL_ONLY=1): the same prefab and the same sampled
        // positions, but the native movement and the physics body are switched off and this mod
        // writes the transform itself. Every bullet stays visible and keeps its sprite; what goes
        // away is the per-bullet Projectile.Update and Rigidbody2D physics step that the client
        // pays on top of the host's own bullets (the measured 45% allocation share of replicas).
        internal static readonly bool visualOnlyReplicas =
            Environment.GetEnvironmentVariable("ETGM_REPLICA_VISUAL_ONLY") == "1";
        private static bool auditLogged;

        // Both the native object and the network state can be reissued inside Start.
        // A pool boundary also removes the watch/range without necessarily firing OnDestruction.
        private bool ReplicaBorrowCurrent(NetworkProjectile state, uint id, uint generation, Projectile projectile, bool staged)
        {
            if (state.replicaGeneration != generation || state.id != id || !ReferenceEquals(state.projectile, projectile))
                return false;
            var states = staged ? preparedProjectiles : remoteProjectiles;
            var ids = staged ? preparedProjectileIds : remoteProjectileIds;
            NetworkProjectile current;
            uint mapped;
            if (!states.TryGetValue(id, out current) || !ReferenceEquals(current, state)) return false;
            bool paired = ids.TryGetValue(projectile, out mapped) && mapped == id;
            if (paired && projectile != null && watchedProjectiles.Contains(projectile)
                && replicaRangeOverrides.ContainsKey(projectile)) return true;

            // Unlink only this stale pair. Never destroy, restart or reset the next borrow.
            states.Remove(id);
            if (paired) ids.Remove(projectile);
            state.projectile = null;
            return false;
        }

        private bool CreateRemoteProjectile(NetworkProjectile state)
        {
            return CreateRemoteProjectileCore(state, false);
        }

        private static Vector2 InitialRemoteProjectileVelocity(NetworkProjectile state, Vector3 position)
        {
            if (!(BraveTime.DeltaTime > 0f) || !(Time.timeScale > 0f)) return Vector2.zero;
            Vector2 velocity = state.velocity / Time.timeScale;
            float nextX = position.x + velocity.x * BraveTime.DeltaTime;
            float nextY = position.y + velocity.y * BraveTime.DeltaTime;
            if (!SourceClock.Legacy && replicaJumpCap)
                state.clock.ClampCorrection(ref nextX, ref nextY, position.x, position.y,
                    state.motion.RecentSpeed(), Time.unscaledDeltaTime, state.velocity.magnitude);
            return new Vector2(nextX - position.x, nextY - position.y) / BraveTime.DeltaTime;
        }

        // #248 F3：创建路径核心；staged=true 时创建后隐藏、写 prepared 表（不进 live），
        // staged=false 逐字保持现行行为。调用方随后按组账本 prepare/commit。
        private bool CreateRemoteProjectileCore(NetworkProjectile state, bool staged)
        {
            if (auditNoReplicaCreation) return true;
            if (removedProjectileIds.Contains(state.id))
            {
                projectileCreateTombstoneSkips++;
                return true;
            }
            // Alive-set convergence (plan V-6 / user ruling #7) does not change this path,
            // and must not: the bullet's own snapshot carries everything that decides
            // whether it can hit a player - damage, damageTypes and the collidesWithPlayer
            // flag are written from `state` further down, independently of the owner - so
            // an enemy bullet still damages the local player with its owner's replica
            // absent, out of scope, or already removed.
            //
            // What convergence changes is how often the owner is missing at all.  The trim
            // stops poses for an out-of-scope enemy, and the client side of that
            // (EnemyReplicaParked) deliberately keeps such a replica - and its guid - alive
            // instead of expiring it, so ResourceGuidFor keeps naming the template.  The
            // owner-absent branches below are therefore reached for the same reasons they
            // always were (a genuinely removed owner, or an owner this client never
            // replicated), not because a live enemy went quiet.  missingEnemyIds.Add stays
            // the recovery of last resort: it asks the authority for the definition only
            // when neither the live state, the terminal descriptor nor the resource cache
            // can name a template.
            EnemyState owner;
            bool liveOwner = enemyStates.TryGetValue(state.owner, out owner) && owner.actor != null;
            bool corpse = state.kind == CorpseProjectileKind;
            tk2dSpriteCollectionData corpseAtlas = null;
            if (corpse)
            {
                liveOwner = false;
                corpseAtlas = ResolveCorpseCollection(state, owner);
                if (corpseAtlas == null)
                {
                    if (!IsTrapOwner(state.owner) && ResourceGuidFor(state.owner) == null) missingEnemyIds.Add(state.owner);
                    if (staged) ReleaseBirthGroupMember(state, true);
                    return false;
                }
            }
            Projectile prefab = null;
            bool fromTerminalCache = false;
            if (liveOwner) prefab = ResolveProjectilePrefab(state, owner);
            if (prefab == null)
            {
                // No live actor: resolve from the owner's guid descriptor (a removed
                // owner keeps its terminal slot), then from the template cache.  The
                // first late bullet of a dead owner is exactly the case the old code
                // lost, because the cache could only be filled by a *successful*
                // earlier create (R1 preserved FAIL T03-02).
                prefab = ResolveProjectilePrefab(state, null);
            }
            if (prefab == null)
            {
                ProjectileResourceKey key;
                if (!ResolveResourceKey(state, out key) || !enemyBulletTemplates.TryGetValue(key, out prefab)
                    || prefab == null)
                {
                    // 陷阱家族的 owner 不是敌人 id（见 `TrapOwnerFamily`）：没有实体描述符可要。
                    if (IsTrapOwner(state.owner)) trapBulletIndexMisses++;
                    else missingEnemyIds.Add(state.owner);
                    if (staged) ReleaseBirthGroupMember(state, true);
                    return false;
                }
                fromTerminalCache = true;
            }
            double createStarted = (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            if (!workGovernor.TryConsumeCreate(FrameWorkGovernor.CreateClassProjectile, createStarted))
            {
                workGovernor.NoteCreateDeferred(FrameWorkGovernor.CreateClassProjectile);
                if (staged) birthGroupLastCreateDeferred = true;
                return false;
            }
            if (fromTerminalCache || !liveOwner) deadOwnerBulletSpawns++;
            workGovernor.Enter(FrameWorkGovernor.PhaseCreate, createStarted);
            GameObject go = null;
            uint spawnId = state.id, generation = 0;
            Projectile borrowed = null;
            try
            {
                if (remoteProjectiles.ContainsKey(state.id)) DestroyRemoteProjectile(state.id, false);
                float spawnX, spawnY, spawnZ;
                Vector3 spawnPosition = state.motion.TrySample(replicaPresentationTime,
                    out spawnX, out spawnY, out spawnZ) ? new Vector3(spawnX, spawnY, spawnZ) : state.position;
                if (!SourceClock.Legacy && state.motion.Count > 0)
                {
                    state.clock.Align(SourceClock.InitialDisplayTime(replicaPresentationTime, Time.unscaledTime));
                    state.clock.SampleTarget(ref state.motion, RemoteProjectileExtrapolationLimit,
                        state.velocity.x, state.velocity.y, out spawnX, out spawnY, out spawnZ);
                    spawnPosition = new Vector3(spawnX, spawnY, spawnZ);
                }
                // Issue #25 / g178: the fourth argument is `ignoresPools`
                // (decompiled/SpawnManager.cs:233).  Passing `true` forced a raw
                // Instantiate for every replica, which is the per-bullet allocation the
                // dense-barrage budget could not absorb.  `false` routes the borrow
                // through the pool the game already owns; a resource the engine never
                // pooled still gets a real creation, so this is reuse where reuse
                // exists rather than a claim that `false` alone pools anything.
                //
                // #323: `false` is only safe for a prefab whose Start tolerates the state
                // order the pool imposes.  `PoolManager.Spawn` broadcasts `OnSpawned`
                // inside this call (decompiled/PathologicalGames/SpawnPool.cs:230,246),
                // the native `Projectile.OnSpawned` calls the virtual Start right there
                // (decompiled/Projectile.cs:2871), and only then does this method write
                // Owner/Shooter (:1866-1875) and the damage/collision fields (:1876-1882).
                // A subclass Start cannot be proven owner-null safe - the worst case reads
                // `base.Owner.transform` (decompiled/RobotechProjectile.cs:106) and threw
                // the 11 NullReferenceExceptions of window native-89-20261025-092617.
                // The engine's own rule for those prefabs is the deferred pair in
                // `AIBulletBank`: raw Instantiate + a manual `OnSpawned` after the owner is
                // set (decompiled/AIBulletBank.cs:327-333,341-352).  Replicas follow the
                // same contract; plain Projectile keeps the #25 pool borrow unchanged.
                bool deferredReplicaInit = corpse || PrefabNeedsDeferredReplicaInit(prefab);
                spawningRemoteProjectileReplica++;
                try
                {
                    go = SpawnManager.SpawnProjectile(prefab.gameObject, spawnPosition,
                        Quaternion.Euler(0f, 0f, state.angle), deferredReplicaInit);
                }
                finally
                {
                    spawningRemoteProjectileReplica--;
                }
                Projectile projectile = go != null ? go.GetComponent<Projectile>() : null;
                if (projectile == null)
                {
                    if (go != null) UnityEngine.Object.Destroy(go);
                    return false;
                }
                // A re-issued object may still carry the previous network id's identity
                // (mapping and reflection projection), so retire that before native
                // consumers see it and the new shot keeps its own initialization contract.
                ForgetReusedProjectileIdentity(projectile, state.id);
                RestoreProjectileRange(projectile);
                // Raw instantiation skipped the pool prefix. Retire the old borrow before
                // installing the new identity and destruction watcher, not inside Start.
                if (deferredReplicaInit) NetworkProjectileReused(projectile);
                CapturePooledVisualBaseline(projectile);
                RememberBulletTemplate(state, prefab);
                // Register before native initialization, so failure can retire the
                // exact projection rather than leave an untracked dangerous object.
                state.createdAt = Time.unscaledTime;
                Vector2 nativeVelocity = BraveTime.DeltaTime > 0f && Time.timeScale > 0f
                    ? state.velocity / Time.timeScale : Vector2.zero;
                Vector2 initialVelocity = staged
                    ? nativeVelocity
                    : InitialRemoteProjectileVelocity(state, spawnPosition);
                state.clientSmoothVel = initialVelocity;
                state.clientSnapped = false;
                state.clientHasPendingSample = false;
                state.clientPendingSampleTime = 0f;
                state.clientVisualAngle = state.angle;
                state.clientVisualAngleInit = true;
                state.visualPrimed = false;
                state.appliedStoppingTrail = false;
                state.projectile = projectile;
                if (staged)
                {
                    // 准备期不进 live 映射（§22.1①）；反射投影延后到 commit（§19.3-R3）。
                    preparedProjectiles[state.id] = state;
                    preparedProjectileIds[projectile] = state.id;
                }
                else
                {
                    remoteProjectiles[state.id] = state;
                    remoteProjectileIds[projectile] = state.id;
                    RememberClientReflectionProjection(projectile, state.id);
                }
                if (!corpse && IsTrapOwner(state.owner) && state.kind != RoomChallengeProjectileKind && state.kind != ForgeHammerProjectileKind)
                {
                    // 陷阱家族复制体都计入 materialize 计数（[env-vis trap] 的 hostShots/replicaTotal
                    // 关系式保持成立）；但只有 bank 类（炮塔/LotJ/四柱）才更新炮塔 authority 窗口：
                    // 机关模块弹不是炮塔开火，不能把它的 fail-open 抑制门撑开（#73 D6 修订）。
                    clientTrapReplicas++;
                    if (TrapBulletKindOf(TrapBulletHash(state)) == TrapBulletKindModule)
                        clientTrapModuleReplicas++;
                    else
                        trapAuthoritySeenAt = Time.unscaledTime;
                }
                if (!staged)
                {
                    // 首显计时点在 commit（§19.4-6），prepare 阶段不记。
                    if (state.receivedAt > 0f) PerfDangerSpawn((state.createdAt - state.receivedAt) * 1000.0);
                    PerfRemoteProjectileSpawn();
                }
                // F1: a dead owner provides neither an actor nor a rigidbody.
                // The old code still read owner.actor.specRigidbody here and
                // threw after the object already existed.  Owner-independent
                // initialisation keeps the network damage, collision flags and
                // the removal path authoritative; only the owner links are
                // absent, exactly like a natively ownerless projectile.
                if (liveOwner)
                {
                    projectile.Owner = owner.actor;
                    projectile.Shooter = owner.actor.specRigidbody;
                }
                else
                {
                    projectile.Owner = null;
                    projectile.Shooter = null;
                }
                projectile.baseData.damage = state.damage;
                projectile.damageTypes = state.damageTypes;
                if (!deferredReplicaInit) ExtendReplicaRange(projectile, pendingSpawn: false);
                projectile.baseData.speed = nativeVelocity.magnitude;
                projectile.collidesWithPlayer = (state.flags & 2) != 0;
                if (corpse)
                {
                    projectile.sprite.SetSprite(corpseAtlas, state.spriteId);
                    projectile.shouldRotate = true;
                }
                else ApplyBelloProjectileOwner(state);
                projectile.collidesWithEnemies = false;
                projectile.collidesWithProjectiles = false;
                WatchProjectile(projectile);
                borrowed = projectile;
                generation = unchecked(++state.replicaGeneration);
                if (deferredReplicaInit)
                {
                    // #323 deferred-init replicas: seed the subclass state that Start cannot
                    // derive without a shooter, then let the native OnSpawned run the virtual
                    // Start the same way the engine does for these prefabs
                    // (decompiled/AIBulletBank.cs:349-352).  Owner/Shooter/damage/collision
                    // were written above, so this is the first and only Start.
                    SeedReplicaSubclassState(state, projectile, spawnPosition, liveOwner);
                    spawningRemoteProjectileReplica++;
                    try
                    {
                        ExtendReplicaRange(projectile);
                        projectile.OnSpawned();
                    }
                    finally
                    {
                        spawningRemoteProjectileReplica--;
                    }
                }
                else
                {
                    projectile.Start();
                }
                if (!ReplicaBorrowCurrent(state, spawnId, generation, projectile, staged)) return false;
                // OnSpawned skips Start for a disabled prefab (Projectile.cs:2869).
                // A disabled object may instead have retired inside the callback.
                if (deferredReplicaInit && !projectile.enabled)
                {
                    projectile.Start();
                    if (!ReplicaBorrowCurrent(state, spawnId, generation, projectile, staged)) return false;
                }
                if (auditNoReplicaProjectile) projectile.enabled = false;
                if (auditNoReplicaRender)
                {
                    go.GetComponentsInChildren<Renderer>(true, scratchProjectileRenderers);
                    for (int i = 0; i < scratchProjectileRenderers.Count; i++) scratchProjectileRenderers[i].enabled = false;
                    scratchProjectileRenderers.Clear();
                }
                if ((auditNoReplicaProjectile || auditNoReplicaAnimator || auditNoReplicaRender
                    || auditNoReplicaRigidbody) && !auditLogged)
                {
                    auditLogged = true;
                    LogBoth("REPLICA-AUDIT noProjectile=" + (auditNoReplicaProjectile ? 1 : 0)
                        + " noAnimator=" + (auditNoReplicaAnimator ? 1 : 0)
                        + " noRender=" + (auditNoReplicaRender ? 1 : 0)
                        + " noRigidbody=" + (auditNoReplicaRigidbody ? 1 : 0) + " applied to a client replica");
                }
                // g179: record exactly the components this replica turns off, so the retire
                // path can restore only those.  A component the prefab ships disabled is
                // skipped and never listed, so a parked object keeps the shape it was
                // borrowed in instead of having every disabled component switched on.
                List<MonoBehaviour> disabled = BeginDisabledComponentTracking(projectile);
                go.GetComponentsInChildren<MonoBehaviour>(true, scratchProjectileBehaviours);
                for (int index = 0; index < scratchProjectileBehaviours.Count; index++)
                {
                    MonoBehaviour behavior = scratchProjectileBehaviours[index];
                    if (!(behavior is Projectile) && !(behavior is SpeculativeRigidbody)
                        && !(behavior is tk2dBaseSprite) && behavior.enabled)
                    {
                        behavior.enabled = false;
                        if (disabled != null) disabled.Add(behavior);
                    }
                }
                if (auditNoReplicaAnimator)
                    for (int index = 0; index < scratchProjectileBehaviours.Count; index++)
                        if (scratchProjectileBehaviours[index] is tk2dSpriteAnimator) scratchProjectileBehaviours[index].enabled = false;
                scratchProjectileBehaviours.Clear();
                if (!ReplicaBorrowCurrent(state, spawnId, generation, projectile, staged)) return false;
                if (!staged) StartRemoteProjectilePresentation(projectile);
                if (staged)
                {
                    // P2 pin：上面的 g179 组件禁用/跟踪块照常执行（tracked 列表留退役恢复）；
                    // 这里只做 F4 额外隐藏（renderer/collider/物理/projectile.enabled），跳过正常启用段。
                    ApplyPreparedHide(state, projectile, go);
                    return ReplicaBorrowCurrent(state, spawnId, generation, projectile, true);
                }
                int replicaIgnoreMask = CollisionMask.LayerToMask(
                    CollisionLayer.HighObstacle, CollisionLayer.LowObstacle, CollisionLayer.EnemyCollider, CollisionLayer.EnemyHitBox);
                if (!projectile.collidesWithPlayer)
                    replicaIgnoreMask |= CollisionMask.LayerToMask(CollisionLayer.PlayerHitBox);
                AddTrackedCollisionLayerIgnoreOverride(projectile, replicaIgnoreMask);
                projectile.UpdateCollisionMask();
                if (!ReplicaBorrowCurrent(state, spawnId, generation, projectile, false)) return false;
                projectile.specRigidbody.enabled = true;
                projectile.specRigidbody.CollideWithTileMap = false;
                projectile.specRigidbody.Reinitialize();
                // #13: O(1) reflection projection registration & immediate Tier-0 LeaseQuery prefetch.
                RememberClientReflectionProjection(projectile, state.id);
                ApplyProjectileVisual(state);
                if (projectile.IsReflectedBySword)
                {
                    PrefetchTier0Reflection(state, projectile);
                    if (!ReplicaBorrowCurrent(state, spawnId, generation, projectile, false)) return false;
                }
                if (auditNoReplicaRigidbody)
                {
                    projectile.specRigidbody.enabled = false;
                    go.GetComponentsInChildren<Collider>(true, scratchProjectileColliders);
                    for (int i = 0; i < scratchProjectileColliders.Count; i++) scratchProjectileColliders[i].enabled = false;
                    scratchProjectileColliders.Clear();
                }
                projectile.specRigidbody.Velocity = visualOnlyReplicas ? Vector2.zero : initialVelocity;
                state.committedFrame = Time.frameCount;
                if (visualOnlyReplicas)
                {
                    projectile.specRigidbody.enabled = false;
                    scratchProjectileRigidbodies.Clear();
                    go.GetComponentsInChildren<Rigidbody2D>(true, scratchProjectileRigidbodies);
                    for (int i = 0; i < scratchProjectileRigidbodies.Count; i++)
                        if (scratchProjectileRigidbodies[i] != null) scratchProjectileRigidbodies[i].simulated = false;
                    scratchProjectileRigidbodies.Clear();
                    projectile.enabled = false;
                }
                return true;
            }
            catch (Exception e)
            {
                projectileCreationFailures++;
                if (!ReferenceEquals(borrowed, null)
                    && !ReplicaBorrowCurrent(state, spawnId, generation, borrowed, staged)) return false;
                RestoreProjectileRange(state.projectile);
                LogBoth("Remote projectile " + state.id + " initialisation failed; destroying the half-created object: "
                    + e.GetType().Name + " " + e.Message);
                if (staged)
                {
                    // prepare 失败：不写永久墓碑/不 QueueContact/不登记租约（§19.3-F4/F3）；
                    // F4 隐藏项先恢复，半初始化对象按既有"原生状态未知"口径销毁、不归还池。
                    preparedProjectiles.Remove(state.id);
                    if (!ReferenceEquals(state.projectile, null))
                    {
                        preparedProjectileIds.Remove(state.projectile);
                        ForgetPooledProjectileState(state.projectile);
                    }
                    AbandonPreparedHideState(state.id, state.projectile);
                    if (go != null) UnityEngine.Object.Destroy(go);
                    state.projectile = null;
                    birthGroupPrepareFailures++;
                    return false;
                }
                NetworkProjectile current;
                if (remoteProjectiles.TryGetValue(state.id, out current) && ReferenceEquals(current, state))
                {
                    // A half-initialised object must never go back to the pool: its native
                    // state is unknown (Start already threw), so it is destroyed rather
                    // than parked for a later borrow.  This is the one retire path that
                    // deliberately bypasses the pool.
                    if (!ReferenceEquals(state.projectile, null))
                    {
                        StopRemoteProjectilePresentation(state.projectile, false, 0);
                        remoteProjectileIds.Remove(state.projectile);
                        ForgetPooledProjectileState(state.projectile);
                    }
                    remoteProjectiles.Remove(state.id);
                    if (!ReferenceEquals(state.projectile, null))
                        UnityEngine.Object.Destroy(state.projectile.gameObject);
                }
                else if (go != null) UnityEngine.Object.Destroy(go);
                return false;
            }
            finally
            {
                double finished = (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                workGovernor.Exit(finished);
                workGovernor.SettleProjectileCreate(finished - createStarted);
            }
        }

        // #323: may this prefab be handed to the engine pool at all?  `Projectile.Start`
        // itself is owner-null safe (decompiled/Projectile.cs:698-843 only `is`-tests and
        // null guards), a subclass override is not provably so - the worst case dereferences
        // `base.Owner.transform` with a null owner (decompiled/RobotechProjectile.cs:106),
        // which is exactly the client crash this ticket fixes.  The engine's own answer for
        // such prefabs is `BulletScriptSettings.preventPooling` + a manual OnSpawned after
        // the owner exists (decompiled/AIBulletBank.cs:327-333,341-352); replicas reuse the
        // same predicate instead of inventing a second rule.
        private static bool PrefabNeedsDeferredReplicaInit(Projectile prefab)
        {
            if (prefab == null) return false;
            if (prefab.BulletScriptSettings != null && prefab.BulletScriptSettings.preventPooling) return true;
            return HasCustomStart(prefab.GetType());
        }

        // One reflection question per prefab type, cached: "is Start a subclass override?".
        // The counter exists so the offline gate can prove the per-spawn path performs no
        // reflection and no allocation: it may only move on the first sighting of a Type.
        // Diagnostic only (monotonic, no log, no wire, never reset in product code).
        private static readonly Dictionary<Type, bool> customStartTypes = new Dictionary<Type, bool>();
        internal static long customStartTypeReflections;

        private static bool HasCustomStart(Type type)
        {
            if (type == null || type == typeof(Projectile)) return false;
            bool cached;
            if (customStartTypes.TryGetValue(type, out cached)) return cached;
            MethodInfo start = type.GetMethod("Start", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            customStartTypeReflections++;
            bool custom = start != null && start.DeclaringType != typeof(Projectile);
            customStartTypes[type] = custom;
            return custom;
        }

        // #323: an ownerless replica cannot use `RobotechProjectile.Start`'s owner branches
        // (it would read `base.Owner.transform`, decompiled/RobotechProjectile.cs:106); the
        // native way to give such a robotech bullet a heading is `initialOverrideTargetPoint`
        // (decompiled/RobotechProjectile.cs:76-80).  `SpawnProjModifier` seeds it as
        // "spawn position + 10 units along the spawn angle" right after the spawn
        // (decompiled/SpawnProjModifier.cs:304-308); the replica uses the same arithmetic so
        // the native Start takes the override branch and never touches a null owner.  Local
        // initial state only: no wire, no host path.
        private static void SeedReplicaSubclassState(NetworkProjectile state, Projectile projectile,
            Vector3 spawnPosition, bool liveOwner)
        {
            if (liveOwner || projectile == null || state == null) return;
            RobotechProjectile robotech = projectile as RobotechProjectile;
            if (robotech == null || robotech.initialOverrideTargetPoint.HasValue) return;
            Vector3 aim = Quaternion.Euler(0f, 0f, state.angle) * Vector3.right;
            robotech.initialOverrideTargetPoint =
                new Vector2(spawnPosition.x + aim.x * 10f, spawnPosition.y + aim.y * 10f);
        }

        // Loop visuals: catalog clips are immutable for one floor.
        private sealed partial class NetworkProjectile
        {
            public tk2dSpriteAnimationClip hostLoopAnchor, clientLoopClip;
            public float loopAnimElapsed;
        }

        private sealed class LoopFrames
        {
            public tk2dSpriteCollectionData collection;
            public readonly Dictionary<int, int> indices = new Dictionary<int, int>();
        }

        internal static long hostLoopAnimSuppressedResends;
        private static readonly Dictionary<tk2dSpriteAnimationClip, LoopFrames> loopCache =
            new Dictionary<tk2dSpriteAnimationClip, LoopFrames>();

        private static bool EqualLoopCollider(tk2dSpriteDefinition a, tk2dSpriteDefinition b)
        {
            if (a.colliderType != b.colliderType ||
                a.colliderSmoothSphereCollisions != b.colliderSmoothSphereCollisions) return false;
            var x = a.colliderVertices;
            var y = b.colliderVertices;
            if (x == null || y == null) return x == y;
            if (x.Length != y.Length) return false;
            for (int i = 0; i < x.Length; ++i)
                if (!((x[i] - y[i]).sqrMagnitude <= 1e-8f)) return false;
            return true;
        }

        private static LoopFrames ClassifyLoop(tk2dSpriteAnimationClip clip)
        {
            if (clip == null || clip.wrapMode != tk2dSpriteAnimationClip.WrapMode.Loop ||
                !(clip.fps > 0f) || float.IsInfinity(clip.fps) ||
                clip.frames == null || clip.frames.Length < 2) return null;
            LoopFrames result = new LoopFrames();
            tk2dSpriteDefinition first = null;
            for (int i = 0; i < clip.frames.Length; ++i)
            {
                var f = clip.frames[i];
                if (f == null || f.triggerEvent || !string.IsNullOrEmpty(f.eventAudio) ||
                    !string.IsNullOrEmpty(f.eventVfx) || f.spriteCollection == null) return null;
                if (i == 0) result.collection = f.spriteCollection;
                if (result.collection != f.spriteCollection) return null;
                var defs = result.collection.spriteDefinitions;
                if (defs == null || f.spriteId < 0 || f.spriteId >= defs.Length ||
                    f.spriteId > ushort.MaxValue || defs[f.spriteId] == null) return null;
                if (i == 0) first = defs[f.spriteId];
                // Require invariant colliders even for bodies that rotate their colliders.
                else if (!EqualLoopCollider(first, defs[f.spriteId])) return null;
                // Require unique spriteId per frame so every authoritative spriteId maps to an unambiguous phase index.
                if (result.indices.ContainsKey(f.spriteId)) return null;
                result.indices.Add(f.spriteId, i);
            }
            return result;
        }

        private static tk2dSpriteAnimationClip FindLoop(Projectile p, int id, bool host, out int index)
        {
            index = 0;
            if (p == null || p.sprite == null || p.sprite.Collection == null || p.spriteAnimator == null) return null;
            var animator = p.spriteAnimator;
            if (animator.Library == null || animator.DefaultClipId < 0 ||
                animator.Library.clips == null || animator.DefaultClipId >= animator.Library.clips.Length) return null;
            var defaultClip = animator.Library.clips[animator.DefaultClipId];
            if (defaultClip == null) return null;
            if (host && (!animator.enabled || !animator.Playing || animator.CurrentClip != defaultClip || p.sprite.spriteId != id)) return null;
            var clip = defaultClip;
            LoopFrames frames;
            if (!loopCache.TryGetValue(clip, out frames))
            {
                if (loopCache.Count >= 512) return null;
                frames = ClassifyLoop(clip);
                loopCache.Add(clip, frames);
            }
            if (frames == null || frames.collection != p.sprite.Collection ||
                !frames.indices.TryGetValue(id, out index) ||
                p.GetComponent("ChallengeFriendlyFire") != null || p.GetComponent("CoopPastDuel") != null) return null;
            return clip;
        }

        private static tk2dSpriteAnimationClip HostLoop(NetworkProjectile state)
        {
            int index;
            return FindLoop(state.projectile, state.spriteId, true, out index);
        }

        private static bool LoopSpriteDirty(NetworkProjectile state, bool drift, float now)
        {
            var clip = HostLoop(state);
            if (clip != state.hostLoopAnchor) return true;
            if (state.spriteId == state.hostAnchorSpriteId) return false;
            if (clip == null || drift || !loopCache[clip].indices.ContainsKey(state.hostAnchorSpriteId)) return true;
            if (!state.hostConfirmSend && now < state.hostKeepaliveAt) ++hostLoopAnimSuppressedResends;
            return false;
        }

        private static void AcceptLoopSnapshot(NetworkProjectile state, ushort spriteId)
        {
            var p = state.projectile;
            // Pending records need the requested frame for atlas resolution. For
            // live replicas validate before changing either the anchor or tk2d.
            if (state.kind == CorpseProjectileKind && p != null
                && (p.sprite == null || !MatchesCorpseSprite(p.sprite.Collection, TrapBulletHash(state), spriteId))) return;
            state.loopAnimElapsed = 0f;
            if (state.spriteId != spriteId) state.clientLoopClip = null;
            state.spriteId = spriteId;
            if (p != null && p.sprite != null && p.sprite.Collection != null)
            {
                if (state.kind == CorpseProjectileKind)
                    p.sprite.spriteId = spriteId;
                else if (p.sprite.Collection.spriteDefinitions != null && spriteId < p.sprite.Collection.spriteDefinitions.Length)
                    p.sprite.spriteId = spriteId;
            }
        }

        private static void ApplyLoopSprite(NetworkProjectile state, float dt)
        {
            var p = state.projectile;
            if (state.kind == CorpseProjectileKind)
            {
                if (p != null && p.sprite != null && p.sprite.spriteId != state.spriteId
                    && MatchesCorpseSprite(p.sprite.Collection, TrapBulletHash(state), state.spriteId))
                    p.sprite.spriteId = state.spriteId;
                return;
            }
            int anchor;
            var clip = FindLoop(p, state.spriteId, false, out anchor);
            int id = state.spriteId;
            if (clip == null || clip != state.clientLoopClip) state.loopAnimElapsed = 0f;
            state.clientLoopClip = clip;
            if (clip != null)
            {
                if (dt > 0f) state.loopAnimElapsed += dt;
                int idx = (anchor + (int)(state.loopAnimElapsed * clip.fps)) % clip.frames.Length;
                id = clip.frames[idx].spriteId;
            }
            if (p.sprite.Collection.spriteDefinitions != null && id < p.sprite.Collection.spriteDefinitions.Length &&
                p.sprite.spriteId != id) p.sprite.spriteId = id;
        }
        // End loop visuals.

        private void ApplyProjectilePlayerCollision(NetworkProjectile state, Projectile projectile)
        {
            bool predicting = state.reflectionPrediction.Predicting;
            bool collides = !predicting && (state.flags & 2) != 0;
            if (projectile.collidesWithPlayer == collides) return;
            projectile.collidesWithPlayer = collides;
            // Pool-lifetime ignores must never be installed for a temporary prediction.
            if (!collides && !predicting)
                AddTrackedCollisionLayerIgnoreOverride(projectile,
                    CollisionMask.LayerToMask(CollisionLayer.PlayerHitBox));
            projectile.UpdateCollisionMask();
        }

        private void ApplyProjectileVisual(NetworkProjectile state, float loopDelta = 0f)
        {
            Projectile projectile = state.projectile;
            if (projectile == null) return;
            bool primed = state.visualPrimed;
            if (!primed || ((state.flags ^ state.appliedFlags) & 0x40) != 0)
                projectile.IsReflectedBySword = (state.flags & 0x40) != 0
                    || ProjectileReflectionAgunimNative.IsReflectable(projectile);
            if (!primed || state.appliedDamage != state.damage)
            {
                projectile.baseData.damage = state.damage;
                state.appliedDamage = state.damage;
            }
            if (!primed || state.appliedDamageTypes != state.damageTypes)
            {
                projectile.damageTypes = state.damageTypes;
                state.appliedDamageTypes = state.damageTypes;
            }
            ApplyProjectilePlayerCollision(state, projectile);
            if (state.reflection != null) ApplyProjectileReflectionComponents(state);
            ApplyMeduziProjectileVisual(state.id, projectile);
            if (hosting) CaptureMeduziProjectileVisual(state.id, projectile);
            if ((state.flags & 0x10) != 0)
            {
                ProjectileTrailRendererController trailController = projectile.TrailRendererController;
                if (trailController != null && trailController.customTrailRenderer != null)
                {
                    if (!state.appliedStoppingTrail)
                    {
                        trailController.isStopping = true;
                        state.appliedStoppingTrail = true;
                    }
                    if (!primed || state.appliedStoppingTrailLifetime != state.stoppingTrailLifetime)
                    {
                        trailController.customTrailRenderer.lifeTime = state.stoppingTrailLifetime;
                        state.appliedStoppingTrailLifetime = state.stoppingTrailLifetime;
                    }
                    bool emit = (state.flags & 0x20) != 0;
                    if (!primed || ((state.appliedFlags & 0x20) != 0) != emit)
                        trailController.customTrailRenderer.emit = emit;
                }
            }
            if (projectile.sprite == null || projectile.sprite.Collection == null)
            {
                state.appliedFlags = state.flags;
                state.visualPrimed = true;
                return;
            }
            float visualAngle = state.angle;
            if (state.clientVisualAngleInit)
            {
                float diff = (state.angle - state.clientVisualAngle) % 360f;
                if (diff > 180f) diff -= 360f;
                else if (diff < -180f) diff += 360f;
                if (diff > 90f || diff < -90f || (diff > -0.01f && diff < 0.01f))
                    visualAngle = state.angle;
                else
                    visualAngle = state.clientVisualAngle + diff * 0.35f;
            }
            state.clientVisualAngle = visualAngle;
            state.clientVisualAngleInit = true;
            if (!primed || Mathf.Abs(visualAngle - state.appliedAngle) > 0.001f)
            {
                projectile.transform.rotation = Quaternion.Euler(0f, 0f, visualAngle);
                state.appliedAngle = visualAngle;
            }
            ApplyLoopSprite(state, loopDelta);

            if (!primed || state.appliedScale.x != state.scale.x || state.appliedScale.y != state.scale.y)
            {
                projectile.sprite.scale = new Vector3(state.scale.x, state.scale.y, 1f);
                state.appliedScale = state.scale;
            }
            bool flipX = (state.flags & 4) != 0;
            if (!primed || projectile.sprite.FlipX != flipX) projectile.sprite.FlipX = flipX;
            bool flipY = (state.flags & 8) != 0;
            if (!primed || projectile.sprite.FlipY != flipY) projectile.sprite.FlipY = flipY;
            if ((state.flags & 1) != 0 && !projectile.IsBlackBullet) projectile.BecomeBlackBullet();
            else if ((state.flags & 1) == 0 && projectile.IsBlackBullet) projectile.ReturnFromBlackBullet();
            state.appliedFlags = state.flags;
            state.visualPrimed = true;
        }

        private void HandleProjectileRemove(byte[] packet)
        {
            if (packet[6] == 1 && (packet.Length == 28 || packet.Length == 44))
            {
                uint id = BitConverter.ToUInt32(packet, 8);
                NetworkProjectile state;
                if (!remoteProjectiles.TryGetValue(id, out state)
                    && !pendingProjectiles.TryGetValue(id, out state)
                    && !preparedProjectiles.TryGetValue(id, out state)) state = null;
                if (state != null && (packet[7] & 56) != 0)
                {
                    state.terminalCollision = new RemoteProjectileCollision {
                        x = BitConverter.ToSingle(packet, 12), y = BitConverter.ToSingle(packet, 16),
                        normalX = BitConverter.ToSingle(packet, 20), normalY = BitConverter.ToSingle(packet, 24)
                    };
                }
                if (state != null && packet.Length == 44)
                {
                    state.terminalExplosion = new RemoteProjectileExplosion {
                        position = new Vector2(BitConverter.ToSingle(packet, 28), BitConverter.ToSingle(packet, 32)),
                        sourceNormal = new Vector2(BitConverter.ToSingle(packet, 36), BitConverter.ToSingle(packet, 40))
                    };
                }
            }
            for (int i = 0; i < packet[6]; i++)
                DestroyRemoteProjectile(BitConverter.ToUInt32(packet, 8 + i * 4), true, packet[7]);
        }

        private void DestroyRemoteProjectile(uint id, bool tombstone, byte terminalEffects = 0)
        {
            NetworkProjectile state;
            NetworkProjectile pending = null;
            NetworkProjectile prepared = null;
            bool known = remoteProjectiles.TryGetValue(id, out state)
                || pendingProjectiles.TryGetValue(id, out pending)
                || preparedProjectiles.TryGetValue(id, out prepared);
            if (tombstone)
            {
                // #920：可靠 remove 是生命周期终点，未知 id 也入墓碑；已结束短命弹不再危险补首显。
                // 保留已有纯终点效果/投影退休路径，不恢复权威活体；集合沿用楼层/会话清理。
                removedProjectileIds.Add(id);
                if (!known) projectileUnknownRemovals++;
                if (pending != null && pending.birthGroupKey != 0u)
                    birthGroupLedger.NoteReleased(pending.birthGroupKey, id, Time.unscaledTime);
                else if (prepared != null)
                {
                    birthGroupLedger.NoteCommitTombstoned(prepared.birthGroupKey, id, Time.unscaledTime);
                    ReplayPreparedRemoteProjectileTerminal(id, prepared, terminalEffects);
                    AbandonPreparedProjectile(prepared, false);
                }
            }
            RetireMineFlayerTrail(id);
            ForgetMeduziProjectileVisual(id);
            pendingProjectiles.Remove(id);
            if (!known || !remoteProjectiles.TryGetValue(id, out state))
            {
                ReturnClientNetworkProjectile(pending);
                return;
            }
            if (state.createdAt > 0f) PerfDangerTerminal((Time.unscaledTime - state.createdAt) * 1000.0);
            // Retire the reflection identity while the mapping is still readable:
            // the host did tell us about this projectile, so it must remain a
            // retired projection instead of becoming locally authoritative.
            RememberClientReflectionProjection(state.projectile, id);
            if (!ReferenceEquals(state.projectile, null)) remoteProjectileIds.Remove(state.projectile);
            // Issue #25 / g178: hand the object back to the engine pool instead of
            // destroying it.  SpawnManager.Despawn broadcasts OnDespawned (so the native
            // Projectile.OnDespawned -> Cleanup runs and the object is deactivated and
            // parked) and returns false for anything the engine never pooled, in which
            // case the real Destroy below still runs unchanged.
            // The disabled-component state this mod wrote is put back *before* the object
            // is parked, so the pool only ever holds a clean object and the next borrow
            // starts from the prefab's own state rather than the previous shot's.
            if (state.reflectionPrediction.Active)
                AbortClientReflectionPrediction(state, "destroyed");
            Projectile retired = state.projectile;
            if (retired != null)
            {
                retired.LastReflectedSlashId = 0;
                retired.IsReflectedBySword = false;
                if (cachedOnNetworkProjectileDestroyed != null)
                    retired.OnDestruction -= cachedOnNetworkProjectileDestroyed;
                watchedProjectiles.Remove(retired);
            }
            DrawSmoothing.Clear(retired);
            StopRemoteProjectilePresentation(retired, tombstone, terminalEffects);
            RestoreProjectileRange(retired);
            RestoreReusedComponentState(retired);
            if (retired != null && !TryReturnProjectileToPool(retired))
                UnityEngine.Object.Destroy(retired.gameObject);
            remoteProjectiles.Remove(id);
            ReturnClientNetworkProjectile(state);
        }

        // #70: bounded "removal before create" markers. The capacity + 2s deadline keep a long
        // session from growing the set; a recovered id is removed immediately, and a stale marker is
        // pruned lazily so it can never suppress an unrelated later create.
        private void RememberLateCreateProjectile(uint id)
        {
            projectileUnknownRemovals++;
            PruneLateCreateProjectiles();
            float existing;
            if (lateCreateProjectileIds.TryGetValue(id, out existing))
            {
                // #70 momus-70b: a repeated unknown remove for the same id only refreshes the deadline;
                // re-enqueueing it would break the queue's deadline order and leave duplicate entries.
                lateCreateProjectileIds[id] = Time.unscaledTime + LateCreateProjectileSeconds;
                return;
            }
            // Strict capacity: dequeue until one entry really leaves the map, so stale/duplicate queue
            // entries can never let the set grow past LateCreateProjectileCapacity.
            while (lateCreateProjectileIds.Count >= LateCreateProjectileCapacity
                && lateCreateProjectileOrder.Count > 0)
            {
                uint oldest = lateCreateProjectileOrder.Dequeue();
                if (lateCreateProjectileIds.Remove(oldest)) projectileLateCreateExpired++;
            }
            lateCreateProjectileIds[id] = Time.unscaledTime + LateCreateProjectileSeconds;
            lateCreateProjectileOrder.Enqueue(id);
        }

        private void PruneLateCreateProjectiles()
        {
            if (lateCreateProjectileOrder.Count == 0) return;
            float now = Time.unscaledTime;
            while (lateCreateProjectileOrder.Count > 0)
            {
                uint head = lateCreateProjectileOrder.Peek();
                float deadline;
                if (!lateCreateProjectileIds.TryGetValue(head, out deadline))
                {
                    lateCreateProjectileOrder.Dequeue();
                    continue;
                }
                if (deadline > now) break;
                lateCreateProjectileOrder.Dequeue();
                lateCreateProjectileIds.Remove(head);
                projectileLateCreateExpired++;
            }
        }

        // #70: the tombstone/late-create counts, read by the native probe through the same reflection
        // call bridge every other mod-side counter uses (only called when evidence is written).
        internal static string ProjectileTombstoneCounters()
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null) return null;
            return "tombstoneSkips=" + inst.projectileTombstoneSkips
                + ";createTombstoneSkips=" + inst.projectileCreateTombstoneSkips
                + ";unknownRemovals=" + inst.projectileUnknownRemovals
                + ";lateCreateAttempted=" + inst.projectileLateCreateAttempted
                + ";lateCreateRecovered=" + inst.projectileLateCreateRecovered
                + ";lateCreateExpired=" + inst.projectileLateCreateExpired
                + ";lateCreatePending=" + inst.lateCreateProjectileIds.Count;
        }

        private readonly Dictionary<ProjectileResourceKey, float> enemyBulletTemplateUse =
            new Dictionary<ProjectileResourceKey, float>();

        private void RememberBulletTemplate(NetworkProjectile state, Projectile prefab)
        {
            NoteRemoteProjectile(state, prefab);
            if (prefab == null) return;
            ProjectileResourceKey key;
            if (!ResolveResourceKey(state, out key)) return;
            if (enemyBulletTemplates.Count >= EnemyBulletTemplateCapacity
                && !enemyBulletTemplates.ContainsKey(key))
            {
                // Bounded, but never by deleting half the table (plan 8.2 step 5):
                // templates a live or pending projectile still needs are pinned, and
                // only the least recently used unpinned entry is evicted.  Pinning is
                // derived from the authoritative live/pending maps (R5 8.2.5), so the
                // reference counts can never drift or go negative.
                int liveRefs, pendingRefs;
                HashSet<ProjectileResourceKey> pinned = ReferencedResourceKeys(out liveRefs, out pendingRefs);
                if (evictionKeys == null)
                {
                    evictionKeys = new ProjectileResourceKey[EnemyBulletTemplateCapacity];
                    evictionUse = new float[EnemyBulletTemplateCapacity];
                    evictionRefs = new int[EnemyBulletTemplateCapacity];
                }
                int index = 0;
                foreach (KeyValuePair<ProjectileResourceKey, Projectile> entry in enemyBulletTemplates)
                {
                    float used;
                    if (!enemyBulletTemplateUse.TryGetValue(entry.Key, out used)) used = -1f;
                    evictionKeys[index] = entry.Key;
                    evictionUse[index] = used;
                    evictionRefs[index++] = pinned.Contains(entry.Key) ? 1 : 0;
                }
                int victim = ProjectileTemplateCachePolicy.SelectVictim(evictionKeys, evictionUse, evictionRefs);
                if (victim < 0)
                {
                    // The caller already resolved this spawn. Skip caching it, not the spawn.
                    enemyBulletTemplatePinned++;
                    return;
                }
                ProjectileResourceKey evicted = evictionKeys[victim];
                enemyBulletTemplates.Remove(evicted);
                enemyBulletTemplateUse.Remove(evicted);
                enemyBulletTemplateEvictions++;
            }
            enemyBulletTemplates[key] = prefab;
            enemyBulletTemplateUse[key] = Time.unscaledTime;
            ProjectileResourceKey indexed;
            if (ownerResourceKeys.TryGetValue(state.owner, out indexed) && indexed.Equals(key))
                ownerResourceKeys[state.owner] = key;
            // Telemetry is *not* refreshed here: at this point the state is not yet
            // in remoteProjectiles and the caller has not removed it from
            // pendingProjectiles, so a refresh would publish a half-registered
            // view (measured live as liveRefs=2/pendingRefs=1 with three live
            // bullets) and never converge because nothing later recomputed it.
            // The per-tick refresh after TickProjectileSync sees the settled maps.
        }

        // Derived from the authoritative maps: distinct cached resources, the live
        // and pending references that pin them, and how many owners share them.
        // Not called per frame in Update (#1507); observation fixtures invoke it
        // reflectively on demand before asserting these counters.
        private void RefreshResourceTelemetry()
        {
            int liveRefs, pendingRefs;
            ReferencedResourceKeys(out liveRefs, out pendingRefs);
            enemyBulletTemplateResources = enemyBulletTemplates.Count;
            enemyBulletTemplateLiveRefs = liveRefs;
            enemyBulletTemplatePendingRefs = pendingRefs;
            ownerResourceIndexSize = ownerResourceKeys.Count;
        }

        private readonly HashSet<ProjectileResourceKey> scratchReferencedResources =
            new HashSet<ProjectileResourceKey>();
        private ProjectileResourceKey[] evictionKeys;
        private float[] evictionUse;
        private int[] evictionRefs;

        // R5 (8.2.5): pinning comes from the maps that own the objects, keyed by
        // resource, so two identical owners pin the same entry once.
        private HashSet<ProjectileResourceKey> ReferencedResourceKeys(out int liveRefs, out int pendingRefs)
        {
            scratchReferencedResources.Clear();
            liveRefs = 0;
            pendingRefs = 0;
            foreach (KeyValuePair<uint, NetworkProjectile> entry in remoteProjectiles)
            {
                ProjectileResourceKey key;
                if (!ResolveResourceKey(entry.Value, out key) || !enemyBulletTemplates.ContainsKey(key)) continue;
                scratchReferencedResources.Add(key);
                liveRefs++;
            }
            foreach (KeyValuePair<uint, NetworkProjectile> entry in pendingProjectiles)
            {
                ProjectileResourceKey key;
                if (!ResolveResourceKey(entry.Value, out key) || !enemyBulletTemplates.ContainsKey(key)) continue;
                scratchReferencedResources.Add(key);
                pendingRefs++;
            }
            return scratchReferencedResources;
        }

        private static void ResetFloorProjectileList<T>(List<T> list)
        {
            list.Clear();
            // Keep modest floors warm; a 512-shot burst need not size every later floor.
            if (list.Capacity > 256) list.Capacity = 128;
        }

        private void ClearProjectileState()
        {
            corpseCollections.Clear();
            nextCorpseCollectionScan = 0f;
            ClearProjectileDestroyAudio();
            ClearRemoteProjectilePresentation();
            ClearMineFlayerTrailCaptures();
            ClearHostProjectileReflections();
            ClearProjectileReflectionTransport();
            ClearMineFlayerTrailStreams();
            ClearMineFlayerTrailSender();
            ClearPlayerShotState();
            foreach (ReplicaRangeOverride saved in replicaRangeOverrides.Values) saved.Data.range = saved.Range;
            replicaRangeOverrides.Clear();
            pendingProjectileContacts.Clear();
            localProjectileContacts.Clear();
            if (cachedOnNetworkProjectileDestroyed != null)
                foreach (Projectile projectile in watchedProjectiles)
                    if (projectile != null) projectile.OnDestruction -= cachedOnNetworkProjectileDestroyed;
            watchedProjectiles.Clear();
            foreach (KeyValuePair<AIShooter, Action<Projectile>> entry in projectileShooterHooks)
                if (entry.Key != null) entry.Key.PostProcessProjectile -= entry.Value;
            projectileShooterHooks.Clear();
            foreach (NetworkProjectile state in remoteProjectiles.Values)
                if (state.projectile != null)
                {
                    RetireMeduziArc(state.id, state.projectile);
                    if (SpawnManager.HasInstance && SpawnManager.Instance != null && SpawnManager.PoolManager != null)
                        SpawnManager.PoolManager.Remove(state.projectile.transform);
                    UnityEngine.Object.Destroy(state.projectile.gameObject);
                }
            remoteProjectiles.Clear();
            remoteProjectileIds.Clear();
            unresolvedEnemyProjectiles.Clear();
            enemyRescanFrame = -1;
            enemyRescanCursor = enemyRescanVisits = enemyRescanLookups = 0;
            ClearMeduziProjectileVisuals();
            loopCache.Clear(); hostLoopAnimSuppressedResends = 0;
            foreach (Projectile projectile in hostProjectileIds.Keys) ClearHostReflectionFlags(projectile);
            hostProjectiles.Clear();
            hostProjectileIds.Clear();
            retiredHostProjectileStates.Clear();
            hostProjectileStatePool.Clear();
            enemyScriptOwners.Clear();
            enemyTemplateCache.Clear();
            ClearEnemyResourcePrefabCache();
            meduziBankCaptureLogs.Clear();
            pendingProjectiles.Clear();
            clientProjectileStatePool.Clear();
            ResetFloorProjectileList(scratchLiveProjectiles);
            ResetFloorProjectileList(scratchRemovedProjectiles);
            ResetFloorProjectileList(scratchRemoteProjectileStates);
            // Tombstones only accumulate until this reset. The game's Mono has no capacity
            // constructor, and its HashSet.TrimExcess grows the backing arrays instead.
            if (removedProjectileIds.Count > 1024) removedProjectileIds = new HashSet<uint>();
            else removedProjectileIds.Clear();
            ClearBirthGroupState();
            ClearPooledProjectileState();
            lateCreateProjectileIds.Clear();
            lateCreateProjectileOrder.Clear();
            projectileTombstoneSkips = 0;
            projectileSourceOffset.Reset();
            projectileSnapshotShapeRejected = 0;
            // #246：源时钟诊断/TRACE 环随会话清理复位（计数不跨会话累计）。
            sourceClockNetGaps = sourceClockSourceStalls = sourceClockAnomalies = 0;
            sourceClockRelocations = sourceClockExtrapFrames = sourceClockHoldFrames = sourceClockRecoverFrames = 0;
            sourceClockTraceHead = sourceClockTraceCount = 0;
            sourceClockDiagAt = 0f;
            projectileCreateTombstoneSkips = 0;
            projectileUnknownRemovals = 0;
            projectileLateCreateAttempted = 0;
            projectileLateCreateRecovered = 0;
            projectileLateCreateExpired = 0;
            enemyBulletTemplates.Clear();
            enemyBulletTemplateUse.Clear();
            scratchReferencedResources.Clear();
            if (evictionKeys != null) Array.Clear(evictionKeys, 0, evictionKeys.Length);
            // R5 (plan 8.2.1): the descriptor catalog is floor scoped.  Clearing it
            // makes the fingerprint change, so peers re-request instead of resolving
            // ids from a table that belongs to the previous floor.
            descriptorCatalog.Clear();
            ClearCatalogSendCursors();
            descriptorCatalogFingerprint = 0u;
            catalogAssembly = null;
            ownerResourceKeys.Clear();
            ownerResourceIndexSize = 0;
            trapBulletTemplates.Clear();
            trapBulletKinds.Clear();
            trapBulletIndexEntries = 0;
            trapBulletIndexNextScanAt = 0f;
            trapAuthoritySeenAt = 0f;
            trapModuleShotDepth = 0;
            trapModuleShotFrame = -1;
            trapModuleShotSpawns.Clear();
            trapModuleShotPrefabs.Clear();
            trapModuleShotHashes.Clear();
            trapAuthorityLogLast.Clear();
            trapAuthorityLogSuppressed = 0;
            cartTurretAimLogAt.Clear();
            enemyBulletTemplateResources = 0;
            enemyBulletTemplateLiveRefs = 0;
            enemyBulletTemplatePendingRefs = 0;
            projectileSendTimer = 0f;
            // 2026-10-27（长局卡顿）：客机弹丸反射身份记忆只摘已销毁的实例（见 PruneClientReflectionSeenProjects）。
            PruneClientReflectionSeenProjects();
        }

        // ==================================================================
        // #248 出生组：发送帧批/flush/封口；接收账本接线/prepare/commit/清理/TRACE/计数
        // ==================================================================
        private bool birthGroupLastCreateDeferred;

        private static double BirthGroupNowMs()
        {
            return System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        private void BirthGroupTraceRecord(byte stage, uint id, uint groupKey, int ordinal, int total, int chunkIndex)
        {
            if (!birthGroupTrace) return;
            BirthGroupTraceRow row = new BirthGroupTraceRow();
            row.stage = stage;
            row.frame = Time.frameCount;
            row.id = id;
            row.groupKey = groupKey;
            row.ordinal = ordinal;
            row.total = total;
            row.chunkIndex = chunkIndex;
            row.time = Time.unscaledTime;
            birthGroupTraceRows[birthGroupTraceHead] = row;
            birthGroupTraceHead++;
            if (birthGroupTraceHead >= BirthGroupTraceCapacity) birthGroupTraceHead = 0;
            if (birthGroupTraceCount < BirthGroupTraceCapacity) birthGroupTraceCount++;
        }

        // 发送端捕获快照：记录 52B 字节 + captureMillis，入当前帧批；不即时广播（同帧末 flush）。
        private void CaptureBirthGroupMember(NetworkProjectile state, uint captureMillis)
        {
            if (state == null) return;
            if (birthBatchMembers.Count >= BirthGroupPolicy.MaxGroupMembers)
            {
                // F17：一帧 >512 按捕获序拆子批（先 flush 当前子批），不截断/不减弹。
                birthGroupOversizeSplits++;
                FlushBirthGroupBatch(false);
            }
            if (!birthBatchPlan.TryAdd(state.id, captureMillis, true)) return;
            int ordinal = birthBatchMembers.Count;
            BirthBatchMember member = birthSlots[ordinal];
            if (member == null) birthSlots[ordinal] = member = new BirthBatchMember();
            member.id = state.id;
            member.ordinal = ordinal;
            member.captureFrame = Time.frameCount;
            member.captureMillis = captureMillis;
            WriteProjectileRecord(member.record, 0, state);
            birthBatchMembers.Add(member);
            state.birthBatchPending = true;
            BirthGroupTraceRecord(BirthGroupTraceRow.StageCapture, state.id, birthBatchPlan.BatchKey,
                member.ordinal, birthBatchMembers.Count, -1);
        }

        // 帧尾 flush：成员包（22 记录/包，共用批源时刻）+ 16B count=0 封口（不占 projectileSequence）。
        // 失败整组放弃、不重试（避免序号已消耗导致成员首见序号漂移），成员交下一 tick 普通包。
        private bool FlushBirthGroupBatch(bool fallback)
        {
            if (birthGroupOff || birthBatchMembers.Count == 0) return false;
            if (fallback) birthGroupFallbackFlushes++;
            double started = BirthGroupNowMs();
            scratchBirthBatchMembers.Clear();
            for (int i = 0; i < birthBatchMembers.Count; i++)
            {
                BirthBatchMember member = birthBatchMembers[i];
                NetworkProjectile live;
                if (!hostProjectiles.TryGetValue(member.id, out live) || live.projectile == null) continue;
                scratchBirthBatchMembers.Add(member);
            }
            int total = scratchBirthBatchMembers.Count;
            uint batchKey = birthBatchPlan.BatchKey;
            bool ok = total > 0;
            int packets = 0;
            int bytes = 0;
            if (ok)
            {
                int chunks = (total + MaxProjectileSnapshotRecords - 1) / MaxProjectileSnapshotRecords;
                for (int chunk = 0; chunk < chunks && ok; chunk++)
                {
                    int start = chunk * MaxProjectileSnapshotRecords;
                    int count = total - start;
                    if (count > MaxProjectileSnapshotRecords) count = MaxProjectileSnapshotRecords;
                    byte[] packet = ProjectileChunkScratch(count);
                    ProjectileWire.WriteUInt32(packet, 0, Magic);
                    packet[4] = MsgProjectileSnapshot;
                    packet[5] = ProtocolRevision;
                    packet[6] = (byte)count;
                    packet[7] = ShotRecordLayout.BirthMemberPacket;
                    ProjectileWire.WriteUInt32(packet, 8, ++projectileSequence);
                    ProjectileWire.WriteUInt32(packet, ProjectileSourceOffset, batchKey);
                    for (int i = 0; i < count; i++)
                    {
                        BirthBatchMember member = scratchBirthBatchMembers[start + i];
                        Array.Copy(member.record, 0, packet, ProjectileHeaderSize + i * ProjectileRecordSize,
                            ProjectileRecordSize);
                        BirthGroupTraceRecord(BirthGroupTraceRow.StageSend, member.id, batchKey,
                            member.ordinal, total, chunk);
                    }
                    if (!BroadcastProjectilePacket(packet)) { ok = false; break; }
                    packets++;
                    bytes += packet.Length;
                }
                if (ok)
                {
                    if (birthBatchPlan.WriteSealPacket(birthGroupSealScratch, ProtocolRevision, total)
                        == BirthGroupPolicy.SealPacketSize && BroadcastProjectilePacket(birthGroupSealScratch))
                    {
                        birthGroupSealsSent++;
                        bytes += BirthGroupPolicy.SealPacketSize;
                    }
                    else ok = false;
                }
            }
            // 无论成败，成员的首发标记都要清掉（失败时交下一 tick 普通分包）。
            for (int i = 0; i < birthBatchMembers.Count; i++)
            {
                NetworkProjectile state;
                if (hostProjectiles.TryGetValue(birthBatchMembers[i].id, out state)) state.birthBatchPending = false;
            }
            if (ok)
            {
                birthGroupBatchesSent++;
                birthGroupMembersSent += total;
                birthGroupPacketsSent += packets;
                birthGroupBytesSent += bytes;
                if (total > birthGroupMaxBatch) birthGroupMaxBatch = total;
                double elapsed = BirthGroupNowMs() - started;
                if (elapsed > birthGroupLastBatchMillis) birthGroupLastBatchMillis = (float)elapsed;
            }
            else
            {
                birthGroupFlushFailures++;
                if (total > 0) birthGroupFlushAbandoned++;
            }
            birthBatchPlan.ResetBatch();
            birthBatchMembers.Clear();
            scratchBirthBatchMembers.Clear();
            return ok;
        }

        // 接收端封口分支（在形状门之后、ProfileEntityRecords/Observe/Classify 之前调用）。
        private void HandleBirthGroupSeal(byte[] packet)
        {
            uint groupKey;
            int total;
            if (!BirthGroupPolicy.TryDecodeSeal(packet, ProtocolRevision, out groupKey, out total))
            {
                birthGroupSealsRejected++;
                return;
            }
            birthGroupSealsReceived++;
            BirthGroupLedger.SealAction action = birthGroupLedger.NoteSeal(groupKey, total, Time.unscaledTime);
            if (action == BirthGroupLedger.SealAction.RejectedTotal
                || action == BirthGroupLedger.SealAction.RejectedStale
                || action == BirthGroupLedger.SealAction.RejectedInconsistent)
                birthGroupSealsRejected++;
            else if (action == BirthGroupLedger.SealAction.LateIgnored) birthGroupSealLateIgnored++;
        }

        // 接收端组处理（每帧在普通 pending pass 之前）：逐组决策 prepare/commit/释放/结束。
        private void TickBirthGroups()
        {
            float now = Time.unscaledTime;
            int frameCommitted = 0;
            // Pending members return immediately, even when admission is full.
            scratchEvictedMemberIds.Clear();
            birthGroupLedger.CopyEvictedMemberIds(scratchEvictedMemberIds);
            birthGroupLedger.ClearEvictedMemberIds();
            for (int i = 0; i < scratchEvictedMemberIds.Count; i++)
            {
                uint id = scratchEvictedMemberIds[i];
                NetworkProjectile state;
                if (pendingProjectiles.TryGetValue(id, out state) && state != null
                    && state.birthGroupKey != 0u && !birthGroupLedger.IsPending(state.birthGroupKey, id))
                    state.birthGroupKey = 0u;
            }
            // Eviction closes collection, not the group accounting. Drain FIFO
            // ahead of open groups, sharing their exact admission and frame budget.
            scratchBirthGroupKeys.Clear();
            birthGroupLedger.CopyEvictedGroupKeys(scratchBirthGroupKeys);
            for (int i = 0; i < scratchBirthGroupKeys.Count; i++)
            {
                if (frameCommitted >= BirthGroupPolicy.CommitWindowPerFrame) break;
                CommitBirthGroupMembers(scratchBirthGroupKeys[i], now, true, ref frameCommitted);
            }
            scratchBirthGroupKeys.Clear();
            birthGroupLedger.CopyOpenGroupKeys(scratchBirthGroupKeys);
            for (int i = 0; i < scratchBirthGroupKeys.Count; i++)
            {
                uint key = scratchBirthGroupKeys[i];
                BirthGroupLedger.GroupDecision decision = birthGroupLedger.DecideGroup(key, now);
                if (decision == BirthGroupLedger.GroupDecision.Absent
                    || decision == BirthGroupLedger.GroupDecision.WaitOlder) continue;
                if (decision == BirthGroupLedger.GroupDecision.WaitSeal
                    || decision == BirthGroupLedger.GroupDecision.WaitMissing
                    || decision == BirthGroupLedger.GroupDecision.ContinuePrepare)
                {
                    int preparedNow = PrepareBirthGroupMembers(key, now);
                    decision = birthGroupLedger.DecideGroup(key, now);
                    if (preparedNow == 0 && decision != BirthGroupLedger.GroupDecision.CommitSameFrame
                        && decision != BirthGroupLedger.GroupDecision.CommitPartial
                        && decision != BirthGroupLedger.GroupDecision.CommitUnsealed) continue;
                }
                if (decision == BirthGroupLedger.GroupDecision.CommitSameFrame)
                    CommitBirthGroupMembers(key, now, false, ref frameCommitted);
                else if (decision == BirthGroupLedger.GroupDecision.CommitPartial
                    || decision == BirthGroupLedger.GroupDecision.CommitUnsealed)
                    CommitBirthGroupMembers(key, now, true, ref frameCommitted);
            }
        }

        private int PrepareBirthGroupMembers(uint key, float now)
        {
            scratchBirthGroupMemberIds.Clear();
            birthGroupLedger.CopyGroupMemberIds(key, scratchBirthGroupMemberIds);
            int preparedNow = 0;
            for (int i = 0; i < scratchBirthGroupMemberIds.Count; i++)
            {
                uint id = scratchBirthGroupMemberIds[i];
                if (!birthGroupLedger.IsPending(key, id) || preparedProjectiles.ContainsKey(id)) continue;
                NetworkProjectile state;
                if (!pendingProjectiles.TryGetValue(id, out state) || state == null || state.birthGroupKey != key) continue;
                if (state.projectile != null) continue;
                if (removedProjectileIds.Contains(id))
                {
                    birthGroupLedger.NoteCommitTombstoned(key, id, now);
                    pendingProjectiles.Remove(id);
                    ReturnClientNetworkProjectile(state);
                    continue;
                }
                if (PrepareRemoteProjectile(state)) preparedNow++;
                else if (birthGroupLastCreateDeferred)
                {
                    // 创建配额不足：保留待 prepare 状态，下一帧继续（按组序，不插队）。
                    birthGroupPrepareSpreadFrames++;
                    break;
                }
                else if (state.birthGroupKey == key)
                {
                    // 模板缺失已单独释放；其他创建失败退回普通 pending。
                    ReleaseBirthGroupMember(state, false);
                }
            }
            return preparedNow;
        }

        private bool PrepareRemoteProjectile(NetworkProjectile state)
        {
            if (state == null || state.projectile != null) return false;
            birthGroupLastCreateDeferred = false;
            bool ok = CreateRemoteProjectileCore(state, true);
            if (!ok)
            {
                if (birthGroupLastCreateDeferred || state.birthGroupKey == 0u) return false;
                birthGroupPrepareFailures++;
                return false;
            }
            if (state.projectile == null)
            {
                // auditNoReplicaCreation 等环境开关：没有对象可 prepare，按失败处理。
                birthGroupPrepareFailures++;
                return false;
            }
            pendingProjectiles.Remove(state.id);
            birthGroupLedger.NotePrepared(state.birthGroupKey, state.id, Time.unscaledTime);
            BirthGroupTraceRecord(BirthGroupTraceRow.StagePrepare, state.id, state.birthGroupKey, 0, 0, 0);
            return true;
        }

        // 未 prepare/未提交成员释放回普通 pending：保留 state/id/已收样本，清除组键，由旧路径创建。
        private void ReleaseBirthGroupMember(NetworkProjectile state, bool templateDeferred)
        {
            if (state == null) return;
            uint key = state.birthGroupKey;
            if (key == 0u) return;
            state.birthGroupKey = 0u;
            if (templateDeferred) birthGroupLedger.NoteTemplateDeferred(key, state.id, Time.unscaledTime);
            else birthGroupLedger.NoteReleased(key, state.id, Time.unscaledTime);
        }

        private void CommitBirthGroupMembers(uint key, float now, bool releaseUnprepared, ref int frameCommitted)
        {
            if (!releaseUnprepared && !birthGroupLedger.GroupReceivedComplete(key)) return;
            bool nested = deferTier0LeaseFlush;
            deferTier0LeaseFlush = true;
            ReflectionTransportPeer queued;
            try
            {
                CommitBirthGroupBatch(key, now, releaseUnprepared, ref frameCommitted);
                queued = pendingTier0LeaseFlush;
            }
            finally
            {
                deferTier0LeaseFlush = nested;
                if (!nested) pendingTier0LeaseFlush = null;
            }
            // Only the client's current authority can receive lease queries.
            // A send can re-enter: finish the ledger and leave the batch first.
            if (!nested && queued != null && ReflectionTransportPeerCurrent(queued))
                FlushReflectionTransportBatch(queued.handle, 4);
        }

        private void CommitBirthGroupBatch(uint key, float now, bool releaseUnprepared, ref int frameCommitted)
        {
            int ready = birthGroupLedger.GroupPreparedOutstanding(key);
            bool admitted = BirthGroupPolicy.CanCommitWholeGroup(frameCommitted, ready);
            // Leave a deferred group hidden and intact. Reserve the rest of this
            // frame so smaller groups cannot continually jump ahead. Deadline
            // releases still happen now, even if presentation must wait.
            if (!admitted)
            {
                if (frameCommitted < BirthGroupPolicy.CommitWindowPerFrame)
                    frameCommitted = BirthGroupPolicy.CommitWindowPerFrame;
                if (!releaseUnprepared) return;
            }
            else frameCommitted += ready; // Charge attempts, including tombstones.
            scratchBirthGroupMemberIds.Clear();
            birthGroupLedger.CopyGroupMemberIds(key, scratchBirthGroupMemberIds);
            for (int i = 0; i < scratchBirthGroupMemberIds.Count; i++)
            {
                uint id = scratchBirthGroupMemberIds[i];
                NetworkProjectile state;
                if (preparedProjectiles.TryGetValue(id, out state) && state == null)
                {
                    birthGroupOrphanPreparedNullStates++;
                    preparedProjectiles.Remove(id);
                }
                if (state != null && state.birthGroupKey == key)
                {
                    if (!admitted) continue;
                    if (state.projectile == null)
                    {
                        birthGroupOrphanPreparedMissingProjectiles++;
                        birthGroupLedger.NotePrepareFailed(key, id, now);
                        AbandonPreparedProjectile(state, false);
                    }
                    else CommitPreparedGroupMember(state, now);
                    continue;
                }
                // 正常结束和超时结束都要清掉残留 pending 的组键，释放不占提交预算。
                if (pendingProjectiles.TryGetValue(id, out state) && state != null && state.birthGroupKey == key)
                {
                    ReleaseBirthGroupMember(state, false);
                    continue;
                }
                // 账本标为 Prepared 但本地已无对应对象时按失败核销，避免 GroupPreparedOutstanding 卡正。
                if (birthGroupLedger.IsMemberPrepared(key, id))
                    birthGroupLedger.NotePrepareFailed(key, id, now);
            }
            if (birthGroupLedger.GroupPreparedOutstanding(key) == 0) birthGroupLedger.NoteGroupFinished(key);
        }


        private bool CommitPreparedGroupMember(NetworkProjectile state, float now)
        {
            if (state == null || state.projectile == null) return false;
            uint id = state.id;
            uint committedKey = state.birthGroupKey;
            double started = BirthGroupNowMs();
            if (removedProjectileIds.Contains(id))
            {
                birthGroupCommitTombstoned++;
                birthGroupLedger.NoteCommitTombstoned(state.birthGroupKey, id, now);
                AbandonPreparedProjectile(state, true);
                return false;
            }
            Projectile projectile = state.projectile;
            PreparedHideState hide;
            preparedHideStates.TryGetValue(id, out hide);
            // B19/§19.4-2：commit 必须按当前 displayTime/最新样本重新取样，不沿用 prepare 时采样。
            float newest = state.motion.Count > 0 ? state.motion.NewestTime : 0f;
            BirthCommitSample.Plan(state.clock.Seeded, replicaPresentationTime, newest);
            if (!state.clock.Seeded) state.clock.Align(replicaPresentationTime);
            state.clock.Advance(Time.unscaledTime - ProjectileMotionHistory.Delay,
                BraveTime.DeltaTime > 0f ? Time.unscaledDeltaTime : 0f, Time.frameCount);
            float x, y, z;
            state.clock.SampleTarget(ref state.motion, RemoteProjectileExtrapolationLimit,
                state.velocity.x, state.velocity.y, out x, out y, out z);
            Vector2 initialVelocity = InitialRemoteProjectileVelocity(state, new Vector3(x, y, z));
            state.clientSmoothVel = initialVelocity;
            state.clientSnapped = false;
            state.clientHasPendingSample = false;
            state.clientPendingSampleTime = 0f;
            state.clientVisualAngle = state.angle;
            state.clientVisualAngleInit = true;
            projectile.transform.position = new Vector3(x, y, z);
            state.committedFrame = Time.frameCount;
            // F4 恢复顺序（P2 pin）：collider/rb -> 掩码/Reinitialize -> renderer -> projectile.enabled 最后。
            RestorePreparedHideColliders(hide);
            projectile.collidesWithPlayer = (state.flags & 2) != 0;
            int commitIgnoreMask = CollisionMask.LayerToMask(
                CollisionLayer.HighObstacle, CollisionLayer.LowObstacle, CollisionLayer.EnemyCollider,
                CollisionLayer.EnemyHitBox);
            if (!projectile.collidesWithPlayer)
                commitIgnoreMask |= CollisionMask.LayerToMask(CollisionLayer.PlayerHitBox);
            AddTrackedCollisionLayerIgnoreOverride(projectile, commitIgnoreMask);
            projectile.UpdateCollisionMask();
            projectile.specRigidbody.CollideWithTileMap = false;
            projectile.specRigidbody.Velocity = initialVelocity;
            projectile.specRigidbody.Reinitialize();
            RestorePreparedHideRenderers(hide);
            ApplyProjectileVisual(state);
            if (hide != null) projectile.enabled = hide.projectileEnabled;
            else projectile.enabled = true;
            preparedHideStates.Remove(id);
            ReturnPreparedHideState(hide);
            preparedProjectiles.Remove(id);
            preparedProjectileIds.Remove(projectile);
            // #266 F1：提交成功必须记账；漏调 NoteCommitted ⇒ group.Committed 恒 0 ⇒ 组永不 finish。
            birthGroupLedger.NoteCommitted(state.birthGroupKey, id, now); // key 在下一行被清 0，必须先取
            state.birthGroupKey = 0u;
            remoteProjectiles[id] = state;
            remoteProjectileIds[projectile] = id;
            RememberClientReflectionProjection(projectile, id);
            StartRemoteProjectilePresentation(projectile);
            if (state.receivedAt > 0f) PerfDangerSpawn((now - state.receivedAt) * 1000.0);
            PerfRemoteProjectileSpawn();
            BirthGroupTraceRecord(BirthGroupTraceRow.StageCommit, id, committedKey, 0, 0, 0);
            double enableMs = BirthGroupNowMs() - started;
            birthGroupCommitFrames++;
            birthGroupCommitEnableTotalMs += enableMs;
            if (enableMs > birthGroupCommitEnableMaxMs) birthGroupCommitEnableMaxMs = enableMs;
            // A lease flush may re-enter. Publish and finish the whole commit first.
            if (projectile.IsReflectedBySword) PrefetchTier0Reflection(state, projectile);
            return true;
        }

        // The first visual pass combines the host 0x40 bit with the native tier probe.
        private void PrefetchTier0Reflection(NetworkProjectile state, Projectile projectile)
        {
            state.isTier0Reflectable = true;
            state.reflectionLeaseNativeSource = true;
            NoteProjectileReflectionLeaseDemand(state.id, projectile);
            TryEnqueueImmediateTier0LeaseQuery(state);
        }

        // F4：准备期额外隐藏（只记录本端关掉的项）；g179 tracked 列表保持独立。
        private void ApplyPreparedHide(NetworkProjectile state, Projectile projectile, GameObject go)
        {
            PreparedHideState hide = preparedHidePool.Count > 0 ? preparedHidePool.Pop() : new PreparedHideState();
            hide.projectile = projectile;
            hide.projectileEnabled = projectile.enabled;
            hide.rigidbodyEnabled = projectile.specRigidbody != null && projectile.specRigidbody.enabled;
            preparedHideStates[state.id] = hide;
            go.GetComponentsInChildren<Renderer>(true, scratchProjectileRenderers);
            for (int i = 0; i < scratchProjectileRenderers.Count; i++)
            {
                Renderer renderer = scratchProjectileRenderers[i];
                if (!renderer.enabled) continue;
                hide.renderers.Add(renderer);
                renderer.enabled = false;
            }
            scratchProjectileRenderers.Clear();
            go.GetComponentsInChildren<Collider>(true, scratchProjectileColliders);
            for (int i = 0; i < scratchProjectileColliders.Count; i++)
            {
                Collider collider = scratchProjectileColliders[i];
                if (!collider.enabled) continue;
                hide.colliders.Add(collider);
                collider.enabled = false;
            }
            scratchProjectileColliders.Clear();
            go.GetComponentsInChildren<Rigidbody2D>(true, scratchProjectileRigidbodies);
            for (int i = 0; i < scratchProjectileRigidbodies.Count; i++)
            {
                Rigidbody2D body = scratchProjectileRigidbodies[i];
                if (!body.simulated) continue;
                hide.bodies.Add(body);
                body.simulated = false;
            }
            scratchProjectileRigidbodies.Clear();
            if (projectile.specRigidbody != null)
            {
                projectile.specRigidbody.enabled = false;
                projectile.specRigidbody.Velocity = Vector2.zero;
            }
            projectile.collidesWithPlayer = false;
            projectile.enabled = false;
        }

        private void RestorePreparedHideColliders(PreparedHideState hide, bool restoreRigidbodyEnabled = true)
        {
            if (hide == null) return;
            for (int i = 0; i < hide.colliders.Count; i++)
                if (hide.colliders[i] != null) hide.colliders[i].enabled = true;
            for (int i = 0; i < hide.bodies.Count; i++)
                if (hide.bodies[i] != null) hide.bodies[i].simulated = true;
            if (restoreRigidbodyEnabled && hide.projectile != null && hide.projectile.specRigidbody != null)
                hide.projectile.specRigidbody.enabled = hide.rigidbodyEnabled;
        }

        private void RestorePreparedHideRenderers(PreparedHideState hide)
        {
            if (hide == null) return;
            for (int i = 0; i < hide.renderers.Count; i++)
                if (hide.renderers[i] != null) hide.renderers[i].enabled = true;
        }

        private void ReturnPreparedHideState(PreparedHideState hide)
        {
            if (hide == null) return;
            hide.projectile = null;
            hide.renderers.Clear();
            hide.colliders.Clear();
            hide.bodies.Clear();
            preparedHidePool.Push(hide);
        }

        // abort/abandon：先恢复 F4 隐藏项，再 RestoreReusedComponentState（tracked 列表），最后归还池/销毁。
        private void AbandonPreparedHideState(uint id, Projectile projectile, bool restoreRigidbodyEnabled = true)
        {
            PreparedHideState hide;
            if (!preparedHideStates.TryGetValue(id, out hide)) return;
            preparedHideStates.Remove(id);
            if (hide == null || !ReferenceEquals(hide.projectile, projectile)) return;
            RestorePreparedHideColliders(hide, restoreRigidbodyEnabled);
            RestorePreparedHideRenderers(hide);
            hide.projectile.enabled = hide.projectileEnabled;
            ReturnPreparedHideState(hide);
        }

        private void RestorePreparedDestroyedState(uint preparedId, Projectile projectile)
        {
            AbandonPreparedHideState(preparedId, projectile, false);
            RetireMeduziArc(preparedId, projectile);
            StopRemoteProjectilePresentation(projectile, false, 0, true);
            RestoreReusedComponentState(projectile);
        }

        private void AbandonPreparedProjectile(NetworkProjectile state, bool destroy)
        {
            if (state == null) return;
            Projectile projectile = state.projectile;
            if (projectile != null)
            {
                if (cachedOnNetworkProjectileDestroyed != null)
                    projectile.OnDestruction -= cachedOnNetworkProjectileDestroyed;
                watchedProjectiles.Remove(projectile);
                AbandonPreparedHideState(state.id, projectile);
                RetireMeduziArc(state.id, projectile);
                StopRemoteProjectilePresentation(projectile, false, 0);
                RestoreProjectileRange(projectile);
                if (projectile is ArcProjectile) projectile.OnDespawned();
                RestoreReusedComponentState(projectile);
                preparedProjectileIds.Remove(projectile);
            }
            preparedProjectiles.Remove(state.id);
            state.projectile = null;
            if (projectile != null)
            {
                if (destroy) UnityEngine.Object.Destroy(projectile.gameObject);
                else if (!TryReturnProjectileToPool(projectile)) UnityEngine.Object.Destroy(projectile.gameObject);
            }
            ReturnClientNetworkProjectile(state);
        }

        private void ClearBirthGroupState()
        {
            // 先恢复 F4 隐藏 + tracked 组件再归还池/销毁（P2 pin abort 顺序）。
            scratchBirthGroupStates.Clear();
            foreach (NetworkProjectile state in preparedProjectiles.Values) scratchBirthGroupStates.Add(state);
            for (int i = 0; i < scratchBirthGroupStates.Count; i++) AbandonPreparedProjectile(scratchBirthGroupStates[i], false);
            preparedProjectiles.Clear();
            preparedProjectileIds.Clear();
            preparedHideStates.Clear();
            scratchBirthGroupStates.Clear();
            for (int i = 0; i < birthBatchMembers.Count; i++)
            {
                NetworkProjectile state;
                if (hostProjectiles.TryGetValue(birthBatchMembers[i].id, out state)) state.birthBatchPending = false;
            }
            birthBatchMembers.Clear();
            scratchBirthBatchMembers.Clear();
            birthBatchPlan.Reset();
            foreach (NetworkProjectile state in pendingProjectiles.Values) state.birthGroupKey = 0u;
            birthGroupLedger.Reset();
            birthGroupLedger.SetEnabled(!birthGroupOff);
            birthGroupTraceHead = 0;
            birthGroupTraceCount = 0;
            birthGroupDiagAt = 0f;
            birthGroupScanCapture = false;
            birthGroupLastCreateDeferred = false;
            birthGroupSealsReceived = birthGroupSealsRejected = birthGroupSealLateIgnored = 0;
            birthGroupPrepareFailures = birthGroupPrepareSpreadFrames = 0;
            birthGroupCommitTombstoned = 0;
            birthGroupCommitEnableTotalMs = birthGroupCommitEnableMaxMs = 0.0;
            birthGroupCommitFrames = 0;
            birthGroupBatchesSent = birthGroupMembersSent = birthGroupPacketsSent = 0;
            birthGroupSealsSent = birthGroupBytesSent = birthGroupMaxBatch = birthGroupLateCaptures = 0;
            birthGroupFlushFailures = birthGroupFlushAbandoned = birthGroupFallbackFlushes = 0;
            birthGroupOversizeSplits = 0;
            birthGroupLastBatchMillis = 0f;
        }

        private void BirthGroupDiagLog()
        {
            if (!birthGroupDiag) return;
            float now = Time.unscaledTime;
            if (now - birthGroupDiagAt < 1f) return;
            birthGroupDiagAt = now;
            LogBoth("[diag] birthgroup send= batches/" + birthGroupBatchesSent + " members/" + birthGroupMembersSent
                + " packets/" + birthGroupPacketsSent + " seals/" + birthGroupSealsSent + " bytes/" + birthGroupBytesSent
                + " maxBatch/" + birthGroupMaxBatch + " fallback/" + birthGroupFallbackFlushes
                + " lateCaptures/" + birthGroupLateCaptures + " flushFail/" + birthGroupFlushFailures
                + " flushMs/" + birthGroupLastBatchMillis.ToString("0.00")
                + " | recv= seals/" + birthGroupSealsReceived + " sealRej/" + birthGroupSealsRejected
                + " groups/" + birthGroupLedger.GroupsOpened + " prepares/" + birthGroupLedger.CommittedMembers
                + " prepareFail/" + birthGroupPrepareFailures + " tombstone/" + birthGroupCommitTombstoned
                + " overflowGroups/" + birthGroupLedger.OverflowEvictedGroups + " overflowMembers/" + birthGroupLedger.OverflowEvictedMembers
                + " missing/" + birthGroupLedger.MissingMembers + " unsealed/" + birthGroupLedger.UnsealedGroups
                + " unprepared/" + birthGroupLedger.UnpreparedAtDeadline
                + " split/" + birthGroupCommitSplitMembers + "/" + birthGroupCommitSplitFrames
                + " held/" + birthGroupLedger.HeldInPendingCount + " prepared/" + preparedProjectiles.Count
                + " commitMs/" + birthGroupCommitEnableMaxMs.ToString("0.00"));
        }

        // native 诊断桥（#25 tombstone 计数先例）：返回一行有界计数，不改变行为。
        internal static string ProjectileBirthGroupCounters()
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null) return null;
            return "off=" + (birthGroupOff ? 1 : 0)
                + ";batches=" + inst.birthGroupBatchesSent + ";members=" + inst.birthGroupMembersSent
                + ";packets=" + inst.birthGroupPacketsSent + ";sealsSent=" + inst.birthGroupSealsSent
                + ";bytes=" + inst.birthGroupBytesSent + ";maxBatch=" + inst.birthGroupMaxBatch
                + ";fallback=" + inst.birthGroupFallbackFlushes + ";lateCaptures=" + inst.birthGroupLateCaptures
                + ";flushFail=" + inst.birthGroupFlushFailures + ";abandoned=" + inst.birthGroupFlushAbandoned
                + ";sealsRecv=" + inst.birthGroupSealsReceived + ";sealsRej=" + inst.birthGroupSealsRejected
                + ";ledgerSeals=" + inst.birthGroupLedger.SealsAccepted
                + ";groups=" + inst.birthGroupLedger.GroupsOpened
                + ";committedGroups=" + inst.birthGroupLedger.CommittedGroups
                + ";committedMembers=" + inst.birthGroupLedger.CommittedMembers
                + ";overflowGroups=" + inst.birthGroupLedger.OverflowEvictedGroups + ";overflowMembers=" + inst.birthGroupLedger.OverflowEvictedMembers
                + ";missing=" + inst.birthGroupLedger.MissingMembers
                + ";unsealed=" + inst.birthGroupLedger.UnsealedGroups
                + ";prepareFail=" + inst.birthGroupPrepareFailures
                + ";tombstone=" + inst.birthGroupCommitTombstoned
                + ";unprepared=" + inst.birthGroupLedger.UnpreparedAtDeadline
                + ";splitMembers=" + inst.birthGroupCommitSplitMembers
                + ";splitFrames=" + inst.birthGroupCommitSplitFrames
                + ";prepared=" + inst.preparedProjectiles.Count
                + ";held=" + inst.birthGroupLedger.HeldInPendingCount
                + ";commitMaxMs=" + inst.birthGroupCommitEnableMaxMs.ToString("0.00");
        }
    }
}
