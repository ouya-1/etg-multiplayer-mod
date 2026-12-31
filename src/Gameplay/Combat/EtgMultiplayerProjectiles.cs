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
        internal const int ProjectileHeaderSize = 16;
        private const int ProjectileSourceOffset = 12;
        internal const int ProjectileRecordSize = 52;
        // #246 native 回归修复：0x30 头 12→16B 后单包 24 记录 = 16 + 24*48 = 1168 > MaxInnerPayload(1164)，
        // 会在 WireProtocol.Write 抛 v18 datagram budget 异常。按预算向下取整 = 23 记录/包
        // 当前 52B 记录取 22 条（16 + 22*52 = 1160 ≤ 1164）；一个采样 tick 的 live 弹丸仍由多包完整覆盖。
        internal const int MaxProjectileSnapshotRecords = 22;
        private const float ProjectileSnapshotInterval = 0.05f;
        private const float HostProjectileDriftUnits = 0.18f;
        private const float PendingProjectileExpirySeconds = 2.0f;
        private const float RemoteProjectileExpirySeconds = 10.0f;
        private const float RemoteProjectileExtrapolationLimit = 0.5f;
        private const float HostProjectileKeepaliveSeconds = 0.4f;
        private readonly EtgMultiplayerProjectilesState projectilesState = new EtgMultiplayerProjectilesState();

        internal sealed class ProjectileDestroyAudioState
        {
            public readonly HashSet<uint> projectileDestroyAudioSeen = new HashSet<uint>();
            public readonly List<GameObject> projectileDestroyAudioEmitters = new List<GameObject>();
            public readonly ProjectileDestroyAudioBurstLimiter projectileDestroyAudioReceiverLimiter =
                new ProjectileDestroyAudioBurstLimiter(12);
            public long projectileDestroyAudioReplayed, projectileDestroyAudioDuplicates, projectileDestroyAudioReplayFailed, projectileDestroyAudioReceiveThrottled;
        }

        private readonly ProjectileDestroyAudioState destroyAudio = new ProjectileDestroyAudioState();

        private void HandleProjectileDestroyAudio(byte[] packet)
        {
            ProjectileDestroyAudio.Handle(destroyAudio, packet);
        }

        private void ClearProjectileDestroyAudio()
        {
            ProjectileDestroyAudio.Clear(destroyAudio, projectileDestroyAudioSenderLimiter);
        }

        // ------------------------------------------------------------------
        // 陷阱/建筑类炮塔弹丸的唯一权威（缺陷：四端各发一份）
        // ------------------------------------------------------------------
        // 缺陷：`CartTurretController`/`SimpleTurretController` 都从**无主** `AIBulletBank` 开火
        // （`decompiled/CartTurretController.cs:111-117`、`decompiled/SimpleTurretController.cs:93-97`），
        // 而 `CreateProjectileFromBank`（`decompiled/AIBulletBank.cs:319-463`）只在
        // `base.gameActor` 非空时 `SetOwnerSafe(base.gameActor, ...)` ⇒ 这类弹丸 `Owner == null`，
        // 于是本 mod 的两条捕获链都不认它：bank postfix 见 `aiActor == null` 直接返回
        // （`src/EtgMultiplayerProjectileNativeCapture.cs` 的 `EnemyBankProjectileCreated`），活体重扫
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
        private const int LateCreateProjectileCapacity = 256;
        private const float LateCreateProjectileSeconds = 2f;
        // 与内容指纹并行的类别索引：0=bank（炮塔/LotJ/四柱），1=ProjectileTrapController 的模块弹。
        // 只有 bank 类复制体可以更新炮塔 authority 窗口；模块弹不能把炮塔的 fail-open 抑制门撑开。
        private const byte TrapBulletKindBank = 0;
        private const byte TrapBulletKindModule = 1;
        // ------------------------------------------------------------------
        // #248 出生组（0x30 同源帧组）：发送帧批/封口 + 接收账本/两阶段 prepare-commit
        // ------------------------------------------------------------------
        internal static readonly bool birthGroupOff =
            BirthGroupPolicy.IsOff(Environment.GetEnvironmentVariable(BirthGroupPolicy.OffEnvironmentVariable));
        private static readonly bool birthGroupTrace =
            Environment.GetEnvironmentVariable("ETGM_BIRTH_GROUP_TRACE") == "1";
        private static readonly bool birthGroupDiag =
            Environment.GetEnvironmentVariable("ETGM_BIRTH_GROUP_DIAG") == "1";
        internal const int BirthGroupTraceCapacity = 4096;
        private long birthGroupCommitSplitMembers { get { return projectilesState.birthGroupLedger.SplitMembers; } }
        private long birthGroupCommitSplitFrames { get { return projectilesState.birthGroupLedger.SplitFrames; } }

        // WD-G2：槽位跨批/跨楼层复用，只保留值和快照字节，不持有 Projectile 或 NetworkProjectile 引用。
        internal sealed class BirthBatchMember
        {
            public uint id;
            public int ordinal;
            public int captureFrame;
            public uint captureMillis;
            public readonly byte[] record = new byte[ProjectileRecordSize];
        }

        // F4/P2：只记录"本端为准备期隐藏而关掉的项"的 was-enabled 值；与
        // BeginDisabledComponentTracking 的跟踪列表互相独立（P2 pin）。
        internal sealed class PreparedHideState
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

        internal sealed partial class NetworkProjectile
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
            public int lastAttemptedReflectionSlashId;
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
                lastAttemptedReflectionSlashId = 0;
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

        internal sealed class RemoteProjectileExplosion
        {
            public Vector2 position, sourceNormal;
        }

        internal sealed class RemoteProjectileCollision
        {
            public float x, y, normalX, normalY;
            public Vector2 Contact { get { return new Vector2(x, y); } }
        }

        private const float TrapTurretAimStepDegrees = 0.5f;
        // A-2（第 22 轮裁定）：`m_active` 是 `CartTurretController` 的私有闩，客户端复述时用反射写它。
        private static FieldInfo cartTurretActiveField;
        private static FieldInfo cartTurretAwakeField;

        // Keep the exact data object we changed: a native reset may replace baseData.
        internal struct ReplicaRangeOverride
        {
            public ProjectileData Data;
            public float Range;
            public bool PendingSpawn;
        }

        // Positive decisions on the game thread, not per-peer deliveries.
        internal struct EnemySendReasons
        {
            internal long first, velocity, sprite, drift, other, keepalive, confirm, tier0;
        }
        internal static EnemySendReasons enemySendReasons;
        internal static void ResetEnemySendReasons() { enemySendReasons = new EnemySendReasons(); }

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
        private const int EnemyBulletTemplateCapacity = ProjectileTemplateCachePolicy.ResourceCapacity;
        private const int OwnerResourceIndexCapacity = 2048;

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

        // One reflection question per prefab type, cached: "is Start a subclass override?".
        // The counter exists so the offline gate can prove the per-spawn path performs no
        // reflection and no allocation: it may only move on the first sighting of a Type.
        // Diagnostic only (monotonic, no log, no wire, never reset in product code).
        private static readonly Dictionary<Type, bool> customStartTypes = new Dictionary<Type, bool>();
        internal static long customStartTypeReflections;

        // Loop visuals: catalog clips are immutable for one floor.
        internal sealed partial class NetworkProjectile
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
                projectilesState.projectileSendTimer -= dt;
                if (projectilesState.projectileSendTimer <= 0f)
                {
                    projectilesState.projectileSendTimer = ProjectileSnapshotInterval;
                    projectilesState.captureLedger.BeginScan();
                    try
                    {
                        RescanEnemyProjectiles();
                    }
                    finally { projectilesState.captureLedger.EndScan(); }
                }
                projectilesState.scratchRemovedProjectiles.Clear();
                List<uint> removed = projectilesState.scratchRemovedProjectiles;
                projectilesState.scratchLiveProjectiles.Clear();
                List<NetworkProjectile> live = projectilesState.scratchLiveProjectiles;
                float now = Time.unscaledTime;
                foreach (KeyValuePair<uint, NetworkProjectile> entry in projectilesState.hostProjectiles)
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
                    if (HostProjectileNeedsSend(entry.Value, now, projectilesState.hostProjectiles.Count))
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

        private static void ResetFloorProjectileList<T>(List<T> list)
        {
            list.Clear();
            // Keep modest floors warm; a 512-shot burst need not size every later floor.
            if (list.Capacity > 256) list.Capacity = 128;
        }

        private void ClearProjectileState()
        {
            projectilesState.corpseCollections.Clear();
            projectilesState.ResetCorpseScan();
            ClearProjectileDestroyAudio();
            ClearRemoteProjectilePresentation();
            ClearMineFlayerTrailCaptures();
            ClearHostProjectileReflections();
            ClearProjectileReflectionTransport();
            ClearMineFlayerTrailStreams();
            ClearMineFlayerTrailSender();
            ClearPlayerShotState();
            foreach (ReplicaRangeOverride saved in projectilesState.replicaRangeOverrides.Values) saved.Data.range = saved.Range;
            projectilesState.replicaRangeOverrides.Clear();
            pendingProjectileContacts.Clear();
            localProjectileContacts.Clear();
            if (projectilesState.cachedOnNetworkProjectileDestroyed != null)
                foreach (Projectile projectile in projectilesState.watchedProjectiles)
                    if (projectile != null) projectile.OnDestruction -= projectilesState.cachedOnNetworkProjectileDestroyed;
            projectilesState.watchedProjectiles.Clear();
            foreach (KeyValuePair<AIShooter, Action<Projectile>> entry in projectilesState.projectileShooterHooks)
                if (entry.Key != null) entry.Key.PostProcessProjectile -= entry.Value;
            projectilesState.projectileShooterHooks.Clear();
            foreach (NetworkProjectile state in projectilesState.remoteProjectiles.Values)
                if (state.projectile != null)
                {
                    RetireMeduziArc(state.id, state.projectile);
                    if (SpawnManager.HasInstance && SpawnManager.Instance != null && SpawnManager.PoolManager != null)
                        SpawnManager.PoolManager.Remove(state.projectile.transform);
                    UnityEngine.Object.Destroy(state.projectile.gameObject);
                }
            projectilesState.remoteProjectiles.Clear();
            projectilesState.remoteProjectileIds.Clear();
            projectilesState.unresolvedEnemyProjectiles.Clear();
            projectilesState.ResetEnemyRescan();
            ClearMeduziProjectileVisuals();
            loopCache.Clear(); hostLoopAnimSuppressedResends = 0;
            foreach (Projectile projectile in projectilesState.hostProjectileIds.Keys) ClearHostReflectionFlags(projectile);
            projectilesState.hostProjectiles.Clear();
            projectilesState.hostProjectileIds.Clear();
            projectilesState.retiredHostProjectileStates.Clear();
            projectilesState.hostProjectileStatePool.Clear();
            projectilesState.enemyScriptOwners.Clear();
            projectilesState.enemyTemplateCache.Clear();
            ClearEnemyResourcePrefabCache();
            projectilesState.meduziBankCaptureLogs.Clear();
            projectilesState.pendingProjectiles.Clear();
            projectilesState.clientProjectileStatePool.Clear();
            ResetFloorProjectileList(projectilesState.scratchLiveProjectiles);
            ResetFloorProjectileList(projectilesState.scratchRemovedProjectiles);
            ResetFloorProjectileList(projectilesState.scratchRemoteProjectileStates);
            // Tombstones only accumulate until this reset. The game's Mono has no capacity
            // constructor, and its HashSet.TrimExcess grows the backing arrays instead.
            if (projectilesState.removedProjectileIds.Count > 1024) projectilesState.removedProjectileIds = new HashSet<uint>();
            else projectilesState.removedProjectileIds.Clear();
            ClearBirthGroupState();
            ClearPooledProjectileState();
            projectilesState.lateCreateProjectileIds.Clear();
            projectilesState.lateCreateProjectileOrder.Clear();
            projectilesState.captureLedger.ResetTombstoneSkips();
            projectilesState.projectileSourceOffset.Reset();
            projectilesState.captureLedger.ResetShapeRejections();
            // #246：源时钟诊断/TRACE 环随会话清理复位（计数不跨会话累计）。
            playerShotSourceClock.ResetCounters();
            sourceClockDiagnostics.Reset();
            projectilesState.ResetRemovalEvents();
            projectilesState.captureLedger.ResetLateCreateAttempts();
            projectilesState.ResetLateCreateEvents();
            projectilesState.enemyBulletTemplates.Clear();
            projectilesState.enemyBulletTemplateUse.Clear();
            projectilesState.scratchReferencedResources.Clear();
            if (projectilesState.evictionKeys != null) Array.Clear(projectilesState.evictionKeys, 0, projectilesState.evictionKeys.Length);
            // R5 (plan 8.2.1): the descriptor catalog is floor scoped.  Clearing it
            // makes the fingerprint change, so peers re-request instead of resolving
            // ids from a table that belongs to the previous floor.
            descriptorCatalog.Clear();
            ClearCatalogSendCursors();
            projectileCatalogAssembly.ResetFloor();
            projectilesState.ownerResourceKeys.Clear();
            projectilesState.ResetOwnerIndex();
            projectilesState.trapBulletTemplates.Clear();
            projectilesState.trapBulletKinds.Clear();
            projectilesState.captureLedger.ResetTrapIndex();
            projectilesState.ResetTrapAuthority();
            projectilesState.captureLedger.EndTrapShot();
            projectilesState.trapModuleShotSpawns.Clear();
            projectilesState.trapModuleShotPrefabs.Clear();
            projectilesState.trapModuleShotHashes.Clear();
            projectilesState.trapAuthorityLogLast.Clear();
            projectilesState.captureLedger.ClearSuppressedLogs();
            projectilesState.cartTurretAimLogAt.Clear();
            projectilesState.ResetTemplates();
            projectilesState.projectileSendTimer = 0f;
            // 2026-10-27（长局卡顿）：客机弹丸反射身份记忆只摘已销毁的实例（见 PruneClientReflectionSeenProjects）。
            PruneClientReflectionSeenProjects();
        }

        // The engine's pool is shared; replica bookkeeping belongs to this plugin instance.
        private readonly ProjectilePooling projectilePooling = new ProjectilePooling();

        internal void CapturePooledVisualBaseline(Projectile projectile) { projectilePooling.CapturePooledVisualBaseline(projectile); }
        internal void RestorePooledVisualBaseline(Projectile projectile) { projectilePooling.RestorePooledVisualBaseline(projectile); }
        internal void AddTrackedCollisionLayerIgnoreOverride(Projectile projectile, int mask) { projectilePooling.AddTrackedCollisionLayerIgnoreOverride(projectile, mask); }
        internal void RestorePooledCollisionIgnoreDeltas(Projectile projectile) { projectilePooling.RestorePooledCollisionIgnoreDeltas(projectile); }
        internal List<MonoBehaviour> BeginDisabledComponentTracking(Projectile projectile) { return projectilePooling.BeginDisabledComponentTracking(projectile); }
        internal void ForgetReusedProjectileIdentity(Projectile projectile, uint newId) { projectilePooling.ForgetReusedProjectileIdentity(this, projectilesState, projectile, newId); }
        internal bool TryReturnProjectileToPool(Projectile projectile) { return projectilePooling.TryReturnProjectileToPool(projectile); }

        internal void RestoreReusedComponentState(Projectile projectile)
        {
            RetireClientReflectionExecution(projectile);
            projectilePooling.RestoreReusedComponentState(projectilesState, visualOnlyReplicas, projectile);
        }

        internal void ForgetPooledProjectileState(Projectile projectile)
        {
            RetireClientReflectionExecution(projectile);
            projectilePooling.ForgetPooledProjectileState(projectile);
        }

        internal void ClearPooledProjectileState()
        {
            foreach (ClientReflectionPending pending in clientReflectionPending)
                if (pending.endpoint != null) pending.endpoint.Close();
            clientReflectionPending.Clear();
            projectilePooling.ClearPooledProjectileState();
        }

        internal void StopPooledProjectilePresentation(Projectile projectile) { StopRemoteProjectilePresentation(projectile, false, 0); }
        internal void RetirePooledReflection(Projectile projectile) { RetireClientReflectionExecution(projectile); }
        internal void RetirePooledPresentationIdentity(Projectile projectile, uint previous)
        {
            RetireMineFlayerTrail(previous);
            ForgetMeduziProjectileVisual(previous);
            RememberClientReflectionProjection(projectile, previous);
        }
        // End projectile pooling adapter.
    }
}
