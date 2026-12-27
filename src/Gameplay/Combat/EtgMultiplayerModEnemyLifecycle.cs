#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : IEtgEnemyLifecycleRoute, IReplicaDiscardHost
    {
        // The hook keeps its observation/audio prelude. The route uses this owner's
        // lifecycle operation, not the static Harmony entry or a second registry.
        void IEtgEnemyLifecycleRoute.EnableEnemy(AIActor actor) { OnEnemyEnabled(actor); }
        void IEtgEnemyLifecycleRoute.SpawnEnemy(byte[] packet) { HandleEnemySpawn(packet); }
        void IEtgEnemyLifecycleRoute.TickEnemy(float dt) { TickEnemySync(dt); }
        void IEtgEnemyLifecycleRoute.RetireEnemy(byte[] packet) { HandleEnemyRemove(packet); }

        private readonly ReplicaDiscardManager replicaDiscards = new ReplicaDiscardManager();

        bool IReplicaDiscardHost.HasGunonReplay(AIActor actor) { return HasActiveGunonReplayLease(actor); }

        void IReplicaDiscardHost.DropBodyParts(AIActor actor) { DropReplicaBodyPartsFor(actor); }

        bool IReplicaDiscardHost.IsPresenting(AIActor actor)
        {
            bool aliveNonTerminal = false;
            bool pendingDeathVisual = false;
            bool activeGunonReplay = false;
            foreach (EnemyState current in enemyStates.Values)
                if (current != null && ReferenceEquals(current.actor, actor) && !current.clientTerminal) { aliveNonTerminal = true; break; }
            EnemyDeathPlayback playback;
            bool activeDeathPlayback = activeEnemyDeaths.TryGetValue(actor.gameObject.GetInstanceID(), out playback)
                && playback.body == actor.gameObject;
            if (!aliveNonTerminal && !activeDeathPlayback)
                foreach (PendingEnemyDeathVisual pending in pendingEnemyDeathVisuals)
                    if (pending.state != null && ReferenceEquals(pending.state.actor, actor)) { pendingDeathVisual = true; break; }
            if (!aliveNonTerminal && !activeDeathPlayback && !pendingDeathVisual)
                activeGunonReplay = HasActiveGunonReplayLease(actor);
            return ReplicaDiscardManager.ShouldExemptReplicaDiscard(aliveNonTerminal, activeDeathPlayback,
                pendingDeathVisual, activeGunonReplay);
        }

        private const float EnemySnapInterval = 1f / 60f; // 60Hz delta enemy snapshots
        private const float EnemyIdleRefreshInterval = 0.4f;
        private const float EnemyChildPoseInterval = 0.1f;
        private const float EnemySnapshotTimeout = 3f;
        private long enemyReplicasHeldInOutage;

        // Compact variable-length 0x10 format: 12B header (with packet-level batchSeq) +
        // 10B base record + optMask optional tail (10..26B/enemy), dynamically packed <= 1164B.
        private const int EnemySnapshotRecordSize = EnemySnapWire.BaseRecordSize;
        private const int EnemySnapshotChunkSize =
            (WireProtocol.MaxInnerPayload - EnemySnapWire.HeaderSize) / EnemySnapWire.BaseRecordSize;

        private sealed class EnemyLifecycleState
        {
            // One buffer per pass (not shared) so a future edit cannot alias two
            // live lists onto the same storage.
            public readonly List<int> scratchGoneIds = new List<int>();
            public readonly List<int> scratchRemoveIds = new List<int>();
            public readonly List<int> scratchBossDeathIds = new List<int>();
            public readonly List<int> scratchDisplacerImageIds = new List<int>();
            // R81：客户端收到 0x04 静默退役后收掉复制体的次数。
            public long companionReplicaRetiredClient;
            public readonly List<EnemyDeathDescriptor> scratchDeaths = new List<EnemyDeathDescriptor>();
            public readonly List<KeyValuePair<int, EnemyState>> scratchAliveEnemies =
                new List<KeyValuePair<int, EnemyState>>();
            public readonly List<KeyValuePair<int, EnemyState>> scratchChangedEnemies =
                new List<KeyValuePair<int, EnemyState>>();
            public float enemyChildPoseTimer;
            public float enemySnapTimer;
            public int lastActiveEnemySnapCount;
            public uint lastObservedDatagramLoss;
            public int unseenSnapWarnings;
            public long enemyTickLog;
            public readonly HashSet<string> loggedDummyTypes = new HashSet<string>();
            // 已流放的本地生成实体（实例 id）：`AIActor.OnEnable` 会重复触发，位移只能叠加一次。
            public readonly HashSet<int> exiledActors = new HashSet<int>();
            // 条目是 `AIActorDummy` 的 guid 在复制体侧换成 `realPrefab` 的次数（原生同一处理，见 `HandleEnemySpawn`）。
            public long replicaDummyPrefabsResolved;
            // 复制体的 prefab 模板是未激活的、被我们显式激活的次数（见 `HandleEnemySpawn` 的 `replica activated`）。
            public long replicaBodiesActivated;
            // 前几只复制体的解析诊断（有界 6 条）：条目 prefab / 是否 dummy / 定义包的 realBody 位 / 包长。
            public long replicaSpawnDiag;
            // #81：`HandleEnemySpawn` 的有界接收回执（见该方法的注释）。只增计数与日志。
            public long spawnReceiveDiag;
            // Grow-only pool: the decode phase runs at 10Hz per entity and must not
            // allocate per datagram.
            public readonly List<EnemySample> enemySamplePool = new List<EnemySample>();
            // R10.3 (plan 13.4): the deaths the authority's own chain ran this tick, keyed by the actor's
            // instance id - the id the native call handed us - consumed by the removal sweep in the same tick.
            // Bounded and cleared with the cap: a stale entry can only waste a lookup.
            public readonly Dictionary<int, byte> hostDeathAngles = new Dictionary<int, byte>();
            public readonly Dictionary<int, int> hostDeathCauses = new Dictionary<int, int>();
            public int enemyRemovalSweepLogs;
            public int enemyRemovalSendLogs;
            public long deathPolicyCorpseAuthoritative;
            public long deathPolicyCorpseByRegistry, deathPolicyCorpseByPrefab;
            // R10.3 (plan 13.5, fire row): how many terminals carried the corpse colour the authority's own
            // corpse path wrote (the burn death tint is the one this row's counterexample is about).
            public long deathTintCarried;
            // R10.3 (plan 13.5, explosion row): the explosion half's own accounting on the authority - how
            // many terminals carried the flag, and how many armed exploders had no effect to present (the
            // latter must never be silently claimed as "the explosion was sent").
            public long deathPublishesExplosion, deathExplosionArmedNoEffect;
            public bool eraseHookLogged;
            public bool finalizedDeathHookLogged;
            public int replicaStrictOffCount;
            public readonly List<MonoBehaviour> enemySpawnBehaviours = new List<MonoBehaviour>();
            public RoomHandler enemyDummiesRoom;
            public List<RoomHandler> enemyDummiesRooms;
            public bool canCreateEnemyDummiesThisFrame;
        }

        private readonly EnemyLifecycleState enemyLifecycleState = new EnemyLifecycleState();
        private readonly List<int> scratchDeadIds = new List<int>();
        // R81：主机把"已经变成同伴的存量登记"静默退役的次数（无死亡描述符/掉落/统计）。
        private long companionReplicaRetired;
        private readonly EnemyReplicaAdmissionRuntimeCore enemyReplicaAdmission = new EnemyReplicaAdmissionRuntimeCore();
        // R12（计划 14.4）：这一局里权威端**原生**判定为首领的身体死掉的次数（结算面板的首领数）。
        private long bossesKilled;

        // ----         // ---- enemy sync (v0.6.11): registration via AIActor.OnEnable ----
        private int nextEnemyId;
        // E03: how often the host refused to allocate because the ushort id space was
        // exhausted.  A refusal is an explicit error path (logged), never a wrap.
        private long enemyIdSpaceExhausted;
        private uint enemySnapBatchSeq;

        private long snapRxCount;
        // Enemy-snapshot delivery, counted at both ends: how many chunks the host built and
        // how many the client accepted.  Without both numbers "the client shows no enemies"
        // cannot be split into "never sent" and "sent but not accepted", and the per-type
        // PROFILE table only lists its top six types, so its silence proves nothing.
        private long snapChunksSent, snapInvalidCount;
        // Records rejected because their flag byte carried a bit this build does not define,
        // counted apart from `snapInvalidCount` (truncation, missing spawn, non-newer seq):
        // a mixed-version pair and a corrupt datagram need different explanations, and one
        // merged number cannot be split after the fact.
        private long snapUndefinedFlagCount;

        private sealed class EnemyState
        {
            public bool beamHoldActive;
            public byte wizardSpinPhase;
            public bool wizardSpinCharmed;
            public AIBeamShooter[] hostBeamHoldShooters;
            public bool hasCapturedBeam;
            public AIActor actor;
            public AIActor formActor;
            public byte formAdapter;
            public object formSource;
            public NetworkEnemyReplica replica;
            public object authoredAudioLease = new object();
            public bool deathObserved;
            public bool clientTerminal;
            public bool displacerImage;
            public bool touchDamageNeutralized;
            public bool predictedEaten;
            public Guid deathParticipant;
            public bool roomDeathRecorded;
            public string guid;
            // P6-1：动画器缓存（原来每帧每副本两次 GetComponent）。见 `ApplyEnemyBodyFrame`。
            public tk2dSpriteAnimator animator;
            // #937：每具复制体独立限流，不让同一 Tick 的其他敌人抢走纠偏机会。
            public float replicaFrameNudgeAt = -1000f;
            // P6-1：上一帧施加过的碰撞态与"是否已初置"。`Reinitialize()` 只在**状态真的变化**时调用。
            public bool collideWithOthers;
            public bool collisionPrimed;
            // R11：这一具在线上用的实体 id（尸体运动跟随按它对齐）。
            public ushort wireId;
            public int floor;
            public Vector3 prev;
            public Vector3 net;
            public float createdAt;
            public float lastPacket = -99f;
            public float positionReceivedAt = -99f;
            // P3-2：姿态记录应用到 state 的本地时间；lastPacket 保存该记录的接收时间。
            public float lastPoseAt;
            // P3-2：该复制体**收到过多少次姿态**（用于分辨“主机还在发”与“早已停发”）。
            public long poses;
            public bool flip;
            public byte clipIndex;
            public byte frameIndex;
            public bool bodyFrameRewound;
            // v3（DoD §7-3）：影子的精灵 id。主机上有些敌人的影子由**行为脚本**播动画
            // （`AttackMoveBehavior.shadowInAnim/shadowOutAnim`、`GripMasterBehavior`、
            // `GatlingGullIntroDoer`、`BloodbulonController` …，见 `decompiled/AttackMoveBehavior.cs:231/482`），
            // 复制体不跑行为 ⇒ 只跟着 prefab 的默认贴片（实测 Bullet Shark：主机 `shadow_east` sid=14、
            // 客户端恒 4）⇒ 影子形状不一样。线上带 `ShadowObject.spriteId`，接收端照抄。
            public byte shadowSprite = 255;
            public bool hittable = true;
            public bool visible = true;
            public float bodyHeight;
            public Renderer[] visibilityRenderers;
            public Renderer[] visibilityBodyRenderers;
            public readonly List<Renderer> visibilityScratch = new List<Renderer>();
            public tk2dBaseSprite visibilitySprite;
            public GameObject visibilityShadowObject;
            public Renderer visibilityOutline;
            public Renderer visibilityShadow;
            public int visibilityHierarchyCount;
            public float visibilityRefreshAt;
            public bool visibilityHasShooter;
            public bool visibilityHasGunHandController;
            public bool visibilityPrimed;
            public bool visibilityApplied;
            public Vector3 visibilityDepthPosition;
            public float visibilityDepthOffset;
            public Dictionary<Renderer, bool> visibilityChildren;
            public float clipFps;
            public float rootTimeScale = 1f;
            public bool gone;
            public bool inactive;
            public bool engaged;
            public bool sniperWolfChecked;
            // Authority-side weapon visibility (enemy-pose flag bits 3-4, negative
            // polarity: set = the authority is not drawing it).  False means "no
            // information" as well as "not hidden", which is exactly what the
            // consumer's clip-based rule already assumed.
            public bool gunHidden;
            public bool handHidden;
            public EnemyGunPose gunPose;
            // Full snapshots and position-only corrections use separate receive watermarks.
            public uint sampleSeq;
            public bool hasSampleSeq;
            public bool wasParked;
            public float unparkedAt;
            public uint positionSeq;
            public bool hasPositionSeq;
            public Vector3 publishedPosition;
            public bool hasPublishedPosition;
            // Plan 6.2/6.3: three timestamped render samples per entity, so
            // interpolation uses the real sample spacing instead of a fixed
            // send interval.  F2: enemy snapshots run at 10Hz, so same-frame
            // backlog drains keep 100ms of source spacing between samples.
            public readonly PositionSampleHistory history = new PositionSampleHistory(1f / 60f);
            public bool hostSnapMoved;
            public Vector2 smoothVel;
            public float hostSnapSentAt = -100f;
            public short hostSnapQuantX, hostSnapQuantY;
            public byte hostSnapFlags, hostSnapClip, hostSnapFrame;
            public byte hostSnapShadow = EnemySnapWire.DefaultShadowSprite;
            public byte hostSnapBeamHold;
            public float hostSnapHeight, hostSnapClipFps;
            public float hostSnapTimeScale = EnemySnapWire.DefaultTimeScale;
            public EnemyGunPose hostSnapGunPose;
            // Host hot-path caches (zero GetComponent, zero reflection, zero GC per tick).
            public GameObject hostShadowObject;
            public tk2dBaseSprite hostShadowSprite;
            public tk2dSpriteAnimation hostClipLibrary;
            public tk2dSpriteAnimationClip hostLastClip;
            public byte hostLastClipIdx;
            public Dictionary<tk2dSpriteAnimationClip, byte> hostClipIndexMap;
            public object hostWeaponCache;
            // #207：SnakeGuy vfx 子物体的独立相位（主机 = 最后发出的采样，客机 = 最后施加的采样；
            // seq wrap-safe）。Transform/Animator/Sprite 是两端的解析缓存；x/y/z/rot/scale 是线上
            // 量化后的 last-sent/last-applied 值，也是证据里子相位行的真源。
            public uint childAnimPathHash;
            public string hostChildAnimPath;
            public AIActor childAnimActor;
            public Transform childAnimTransform;
            public tk2dSpriteAnimator childAnimAnimator;
            public tk2dBaseSprite childAnimSprite;
            public tk2dSpriteAnimationClip childAnimLastClip;
            public tk2dSpriteAnimationClip[] childAnimLastClips;
            public string childAnimLastClipName;
            public uint childAnimLastClipHash;
            public byte childAnimLastClipIndex;
            public uint childAnimSeq;
            public uint childAnimHostUtcMs;
            public uint childAnimAppliedUtcMs;
            public uint childAnimClipHash;
            public byte childAnimClipIndex;
            public byte childAnimFrame;
            public bool childAnimVisible;
            public bool childAnimPrimed;
            public int childAnimSentFrame;
            public short childAnimX, childAnimY, childAnimZ, childAnimRot, childAnimScale;
        }

        // Plain-data copy of one enemy record.  The decode phase fills these
        // before any state or Unity object is touched, so a truncated or
        // reordered datagram can never leave a half-applied pose behind.
        private sealed class EnemySample
        {
            public bool beamHoldActive;
            public int id;
            public uint seq;
            public float x;
            public float y;
            public bool flip;
            public bool hittable;
            public bool visible;
            public bool gone;
            public bool inactive;
            public bool engaged;
            // Authority-side weapon visibility (bits 3-4 of the pose flag byte).  False is
            // also what an older sender reports, and the consumer treats false as "no
            // information" - the same value it would have used before this bit existed.
            public bool gunHidden;
            public bool handHidden;
            public EnemyGunPose gunPose;
            public byte clip;
            public byte frame;
            // 影子的精灵（`MsgEnemySnap` 记录里原来那个"保留字节"，revision 67→68 起是
            // `ShadowObject.spriteId`）。255 = 权威端这一刻没有影子对象 ⇒ 接收端不动。
            public byte shadowSprite = 255;
            public float height;
            public float clipFps;
            public float rootTimeScale;
        }
        private const int MaxHostDeathRecords = 512;
        // The receiver's side of the same contract: a descriptor that arrives before its terminal waits
        // here, and one whose terminal never comes is dropped by the TTL.
        private readonly Dictionary<int, EnemyDeathDescriptor> pendingDeathDescriptors =
            new Dictionary<int, EnemyDeathDescriptor>();
        private const int MaxPendingDeathDescriptors = 256;
        private const float DeathDescriptorTtl = 5f;
        private long deathDescriptorsSent, deathDescriptorsReceived, deathDescriptorsDropped;
        // P3-1: a death descriptor is the authority's own choice of clip/direction/corpse, and it
        // used to ride one unreliable datagram with no retry - a single loss under a combat burst
        // degraded the whole death animation to the legacy order ("the animation plays half, plays
        // wrong, or vanishes").  Each descriptor datagram is therefore re-broadcast a bounded number
        // of times over a short window (redundancy, not a new protocol): a receiver that already has
        // it ignores the repeat (the descriptor map is keyed by enemy id), so the repeats only help
        // a receiver that lost the first copy.
        private struct PendingDeathResend
        {
            public byte[] packet;
            public float at;
            public int remaining;
            // W-1：死亡环条目的流序号（移除包半边不使用，恒 0）——水位补发按 `seq > terminal` 过滤。
            public uint seq;
        }
        // E7 fix (2026-09-19): most recent death descriptors. Broadcasts skip peers whose
        // `assignedSlot <= 0` or `lastRx >= PeerTimeout` (see BroadcastPacket); the case's own
        // client-kick/reset stage puts C/D exactly there. Measured under the weak-net profile:
        // B received the poison descriptor (recvTotal=1 applied=1 causePoison=1) while C/D got none.
        // A fixed number of timed repeats cannot outlast that window, so on a peer's recovery
        // handshake completion the recent descriptors are replayed once.
        private readonly List<PendingDeathResend> recentDeathDescriptors = new List<PendingDeathResend>();
        private const int RecentDeathDescriptorCapacity = 24;
        private const float RecentDeathDescriptorSeconds = 15f;
        // P3-2：**移除播报原先是单发的**（`BroadcastWorldPacket(BuildEnemyRemovalPacket(...))` 只发一次）
        // ⇒ UDP 丢一次，客户端就永久留一具活的幽灵复制体。实测 `r1-20260920-093407-080`：
        // 权威端 `enemyStates` 已无该 id（`state=none`）、客户端 `replica=alive` 且墓碑账 `buried=0`。
        // 照 E7 死亡描述符的做法，给移除也加一条**有界**重发环（每次终结最多 3 个小数据报）。
        private const int EnemyRemovalResendCount = 6;
        private const float EnemyRemovalResendInterval = 0.5f;
        private const float RecentEnemyRemovalSeconds = 10f;
        private readonly List<PendingDeathResend> pendingEnemyRemovals = new List<PendingDeathResend>();
        // 最近发过的移除包：对端重连/晚加入时按 E7 的做法补播一次（环内的包都在 TTL 内）。
        private readonly List<PendingDeathResend> recentEnemyRemovals = new List<PendingDeathResend>();
        private const int RecentEnemyRemovalCapacity = 24;
        private long enemyRemovalResendsSent;
        private int enemyRemoveArrivals;
        // diag `:res`。W-1（Revision 65）后语义 = **按水位补发的次数**（P3-1 盲重发已退役）。
        private long deathDescriptorResendsSent;
        // #1447：deathDescriptorResendDeferred（:rdef）已退役——W-1 退役盲重发队列后改走 DrainDeathStreamRedelivery 水位补发，已无对应推迟分支。
        // E7: count of recovery-driven replays of recent descriptors.
        private long deathDescriptorRecoveryReplays;
        // 收到的死亡描述里带毒因位的条数：证明毒死的原因位真的到达了对端，
        // 而不是只证明收到了一条死亡。
        private long deathCausePoisonedReceived;
        // R10.3 (plan 13.5, fire row): how many received descriptors carried the corpse colour the
        // authority's own corpse path wrote (the burn death tint is the measured counterexample).
        private long deathCauseTintReceived;
        // R10.3 (plan 13.4.6): what the authority's own chain said about the corpse, per descriptor.
        // Counted on both sides: a receiving end counts what arrived (`HandleEnemyDeath`), and the
        // authority counts what it published - the two together say whether a disagreement is in the
        // decision or on the wire, which is exactly what a four-end run needs to see.
        private long deathDescriptorsCorpseNone, deathDescriptorsCorpseVisual;
        // 尸体登记的扫描半径：尸体就落在死亡位置的原地（原生用 `actor.transform.position`），
        // 半径只用来排除同房里别的旧尸体。
        private const float CorpseScanRadius = 1.5f;
        // R10.3 (plan 13.4.1 / 13.5): what the authority's own chain really ran per death, and the status
        // the victim really carried - the two facts the terminal descriptor now publishes.
        private long deathVariantNormal, deathVariantFreeze, deathVariantShatter, deathVariantQuickShatter;
        private long deathVariantDissolve, deathStatusFrozen, deathStatusBurning, deathStatusPoisoned;
        private long deathPublishesErased, deathPublishesCorpse;
        // Why a body was or was not published as erased: the assembly path's own outcomes, so a run can
        // tell "the erase hook never fired for this body" from "it fired for a different object".
        // `deathPolicyNoActor` counts the records the assembly could only honour from the record itself,
        // because the game's own erase had already destroyed the actor object by then.
        private long deathPolicyEraseHits, deathPolicyNoActor, deathEraseHookFires;
        // The bodies whose native removal was `AIActor.EraseFromExistence` (the dissolving path that
        // registers no corpse), recorded by the entity's own wire id - resolved in the hook, where the
        // actor is in hand.  Two earlier keyings were wrong and four-end runs showed both: Unity instance
        // ids are reused (a lingering entry marked a *fresh* body erased), and matching the actor
        // *reference* in the sweep never hit, because the entry the sweep holds is a different object than
        // the one the erase call arrives on.  Wire ids are assigned once and never reused.
        private struct ErasedEnemy
        {
            public float at;
            public bool displacerImage;
        }
        private readonly Dictionary<int, ErasedEnemy> erasedEntities = new Dictionary<int, ErasedEnemy>();
        // #205/#212：原生 `HealthHaver.FinalizeDeath` 同步跑完的死亡（没有死亡剪辑的敌人：Mouser、
        // Chicken、Snake）。`FinalizeDeath` 先触发 `OnDeath`（原生尸体在这一刻登记），紧接着
        // `Destroy(gameObject)` —— 身体在当帧末就没了，扫描只会看到一个没有 erase 记录的已销毁
        // actor，0x11 于是带不出任何描述符，客户端只能在 1.5s 尸体宽限期里继续画最后一个移动剪辑。
        // 捕获放在那个 postfix 上，由扫描在同一帧（`dead` 分支）或下一帧（空 actor 分支）取走。
        private sealed class FinalizedHostDeath
        {
            public EnemyDeathDescriptor descriptor;
            public bool manual;
            public float at;
        }
        private readonly Dictionary<int, FinalizedHostDeath> finalizedHostDeaths =
            new Dictionary<int, FinalizedHostDeath>();
        private const int MaxFinalizedHostDeaths = 512;
        private long finalizedDeathCaptures, finalizedDeathPublishes;
        private long deathDescriptorsApplied, deathDescriptorMisses;
        // Where the descriptor's own inputs came from: a death whose direction the host never saw (the
        // enemy was already dead when the hooks started, a non-enemy health haver, a floor change between
        // the kill and the sweep) sends AngleUnknown on purpose, and the receiver counts that path.
        private long deathAnglesRecorded, deathAnglesMissing;
        private long deathDescriptorsTombstoned;

        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly PendingCreationQueue<int, byte[]> pendingEnemySpawns = new PendingCreationQueue<int, byte[]>();

        // Client enemy replicas. Below PeerTimeout the outage has to explain the replica's own silence; from
        // PeerTimeout on the link counts as lost (the reconnect paths also park sinceLastRx there) and every
        // replica waits frozen for the recovery, as under the 2026-10-27 rule.
        private bool EnemyReplicaHeldByOutage(float replicaSilence)
        {
            return IsClient && (sinceLastRx >= PeerTimeout || ReplicaHeldByOutage(replicaSilence, sinceLastRx,
                lastDownlinkGap, Time.unscaledTime - lastDownlinkGapEndedAt));
        }

        // R10.3 (plan 13.4.6): the erase path is recorded by *object reference* (bounded by the same TTL
        // sweep as the descriptor cache), so a body that is dissolved carries `CorpseNone` on the wire and
        // every end honours it instead of guessing from a flag nothing sets - and a reused Unity instance
        // id can never make a fresh actor look erased.
        public static void EnemyErasePrefix(AIActor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            plugin.deathEraseHookFires++;
            if (plugin.erasedEntities.Count >= 512) return;
            int wireId = plugin.EnemyIdForActor(__instance);
            // Say what the hook really saw, once per process: whether the erased actor is the one the
            // table holds is exactly what a four-end run could not tell from a match count alone.
            if (!plugin.enemyLifecycleState.eraseHookLogged)
            {
                plugin.enemyLifecycleState.eraseHookLogged = true;
                string guid = null;
                try { guid = __instance.EnemyGuid; } catch (Exception) { }
                plugin.LogBoth("erase hook: actor=" + __instance.name + " guid=" + guid
                    + " table=" + plugin.enemyStates.Count + " wireId=" + wireId
                    + " dead=" + (__instance.healthHaver != null && __instance.healthHaver.IsDead));
            }
            if (wireId < 0) return;
            EnemyState state;
            bool displacerImage = plugin.enemyStates.TryGetValue(wireId, out state)
                && IsDisplacerImage(state, __instance);
            plugin.erasedEntities[wireId] = new ErasedEnemy
            {
                at = Time.unscaledTime,
                displacerImage = displacerImage
            };
        }

        private bool? CorpseExpectedNatively(AIActor actor)
        {
            try
            {
                if (actor == null) return null;
                if (actor.CorpseObject == null || actor.StealthDeath || actor.IsFalling || actor.IsBlackPhantom) return false;
                NativeCorpsePolicy policy = actor.GetComponent<NativeCorpsePolicy>();
                if (policy != null && !policy.allowCorpse) return false;
                if (CorpseRegisteredNear(actor)) enemyLifecycleState.deathPolicyCorpseByRegistry++;
                else enemyLifecycleState.deathPolicyCorpseByPrefab++;
                return true;
            }
            catch (Exception) { return null; }
        }

        // 权威端自己的"这次死亡真的留了尸体吗"：读原生注册表里、死亡位置附近、带
        // `DebrisObject.IsCorpse` 的条目。只读，不做任何写；读不到就回答 false（调用方回退到旧策略）。
        private bool CorpseRegisteredNear(AIActor actor)
        {
            try
            {
                if (actor == null) return false;
                Vector2 at = actor.transform.position;
                List<GameObject> corpses = StaticReferenceManager.AllCorpses;
                if (corpses == null) return false;
                for (int i = 0; i < corpses.Count; i++)
                {
                    GameObject go = corpses[i];
                    if (go == null) continue;
                    if (((Vector2)go.transform.position - at).sqrMagnitude > CorpseScanRadius * CorpseScanRadius)
                        continue;
                    DebrisObject debris = go.GetComponent<DebrisObject>();
                    if (debris != null && debris.IsCorpse) return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        private static byte NativeStatusFlags(AIActor actor)
        {
            byte flags = 0;
            if (actor == null) return flags;
            try { if (actor.IsFrozen) flags |= EnemyDeathProfiles.StatusFrozen; } catch (Exception) { }
            try
            {
                FieldInfo field = typeof(GameActor).GetField("m_activeEffects",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                System.Collections.IList effects = field != null
                    ? field.GetValue(actor) as System.Collections.IList : null;
                if (effects != null)
                    foreach (object entry in effects)
                    {
                        if (entry == null) continue;
                        // 火按类名（本版确有 `GameActorFireEffect`）。
                        if (entry.GetType().Name == "GameActorFireEffect")
                            flags |= EnemyDeathProfiles.StatusBurning;
                    }
            }
            catch (Exception) { }
            // 毒没有专属的 effect 类可读（本版 Effect 家族只有 Bleed / Charm / Cheese / Fire /
            // Freeze / Health / MaxHealth / Speed，毒水的 DOT 是 `GameActorHealthEffect`，抗性 None、
            // 伤害类型 None——两次实测把"按类名"和"按抗性"两个假信号都撤掉了）。可读的真实信号在
            // **角色身上**：`GameActor.CurrentGoop` 是 `HandleGoopChecks` 每帧按
            // `IsPositionInGoop(rigidbody.UnitCenter)`（要求格子 `remainingLifespan > fadePeriod`）
            // 写下的当前所在 goop 定义，而毒这份定义的身份就在它自己的 `damageTypes`
            // （实测 `Poison Goop` 的 damageTypes = Poison，见 §11.60）。死亡当帧仍站在这样的格子里，
            // 才是可归属的毒死——按定义身份读，不按名字、不按抗性猜。
            try
            {
                GoopDefinition goop = actor.CurrentGoop;
                if (goop != null && (goop.damageTypes & CoreDamageTypes.Poison) != 0)
                    flags |= EnemyDeathProfiles.StatusPoisoned;
            }
            catch (Exception) { }
            return flags;
        }

        // R10.3（计划 13.5「火死」行）：原生 `AIActor.ForceDeath` 给尸体上色的那条规则
        // （`decompiled/AIActor.cs:3085-3125`）读的是**死者身上的效果**，而镜像身上没有效果在跑，
        // 所以"这一死有没有死亡色、是什么色"只能由跑过那条链的这一端读出来送上线路。
        //   1. 只有当身体材质的 `_OverrideColor` 透明度 > 0 时才走"带色尸体"这条路（否则是素色尸体）；
        //   2. 颜色先是 `CurrentOverrideColor`；
        //   3. 死者身上任何带 `AppliesDeathTint` 的效果会用**它自己的** `DeathTintColor` 覆盖它
        //      （燃烧的死亡色是灰烬色 0.388，不是火红）。
        private static void NativeDeathTint(AIActor actor, out byte tintFlags, out Color tint)
        {
            tintFlags = 0;
            tint = new Color(1f, 1f, 1f, 0f);
            if (actor == null) return;
            try
            {
                tk2dBaseSprite sprite = actor.sprite;
                if (sprite == null || sprite.renderer == null) return;
                Material shared = sprite.renderer.sharedMaterial;
                if (shared == null || !shared.HasProperty("_OverrideColor")) return;
                if (shared.GetColor("_OverrideColor").a <= 0f) return;
                tint = actor.CurrentOverrideColor;
                tintFlags = EnemyDeathProfiles.TintDeathTint;
                FieldInfo field = typeof(GameActor).GetField("m_activeEffects",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                System.Collections.IList effects = field != null
                    ? field.GetValue(actor) as System.Collections.IList : null;
                if (effects == null) return;
                foreach (object entry in effects)
                {
                    GameActorEffect effect = entry as GameActorEffect;
                    if (effect == null || !effect.AppliesDeathTint) continue;
                    tint = effect.DeathTintColor;
                }
            }
            catch (Exception) { }
        }

        // The variant the authority's own chain ran for this death, in the game's own terms: the body's
        // `FreezeOnDeath` controller reports which branch it took, and the animation it selected says
        // which of the three freeze-family clips is the one playing.
        private static byte NativeDeathVariant(AIActor actor)
        {
            if (actor == null || actor.gameObject == null) return EnemyDeathProfiles.VariantNormal;
            FreezeOnDeath controller = null;
            try
            {
                FreezeOnDeath[] found = actor.gameObject.GetComponentsInChildren<FreezeOnDeath>(true);
                if (found != null && found.Length > 0) controller = found[0];
            }
            catch (Exception) { }
            if (controller == null) return EnemyDeathProfiles.VariantNormal;
            try
            {
                if (controller.IsDeathFrozen) return EnemyDeathProfiles.VariantFreeze;
            }
            catch (Exception) { }
            try
            {
                if (controller.IsDisintegrating) return EnemyDeathProfiles.VariantShatter;
            }
            catch (Exception) { }
            string playing = null;
            try
            {
                tk2dSpriteAnimator animator = actor.sprite != null
                    ? actor.sprite.GetComponent<tk2dSpriteAnimator>() : null;
                if (animator == null) animator = actor.GetComponentInChildren<tk2dSpriteAnimator>();
                if (animator != null && animator.CurrentClip != null) playing = animator.CurrentClip.name;
            }
            catch (Exception) { }
            if (string.IsNullOrEmpty(playing)) return EnemyDeathProfiles.VariantNormal;
            if (playing == controller.deathFreezeAnim) return EnemyDeathProfiles.VariantFreeze;
            if (playing == controller.deathShatterAnim) return EnemyDeathProfiles.VariantShatter;
            if (playing == controller.deathInstantShatterAnim) return EnemyDeathProfiles.VariantQuickShatter;
            return EnemyDeathProfiles.VariantNormal;
        }

        // The entity id this process published for an actor, found through the same table the sweep and
        // the removal path use, so the erase record and the descriptor meet on one key.
        private int EnemyIdForActor(AIActor actor)
        {
            EnemyState state;
            return TryGetEnemyStateByActor(actor, out state) ? (int)state.wireId : -1;
        }

        private void PruneErasedActors()
        {
            if (erasedEntities.Count == 0) return;
            float now = Time.unscaledTime;
            List<int> stale = null;
            foreach (KeyValuePair<int, ErasedEnemy> kv in erasedEntities)
            {
                if (now - kv.Value.at <= DeathDescriptorTtl) continue;
                if (stale == null) stale = new List<int>();
                stale.Add(kv.Key);
            }
            if (stale == null) return;
            for (int i = 0; i < stale.Count; i++) erasedEntities.Remove(stale[i]);
        }

        // #205/#212：与 `erasedEntities` 同一条 TTL 口径 —— 一条没被扫描取走的捕获只会白占一个
        // 位置，过期即丢。TTL 只覆盖同一楼层内扫描始终没再看到那具身体的残条；跨楼层不靠它，
        // 那里 id 会从 0 重新分配，整张表由 `ClearEnemies` 随 `enemyStates` 一起清空（见那处注释）。
        private void PruneFinalizedHostDeaths()
        {
            if (finalizedHostDeaths.Count == 0) return;
            float now = Time.unscaledTime;
            List<int> stale = null;
            foreach (KeyValuePair<int, FinalizedHostDeath> kv in finalizedHostDeaths)
            {
                if (now - kv.Value.at <= DeathDescriptorTtl) continue;
                if (stale == null) stale = new List<int>();
                stale.Add(kv.Key);
            }
            if (stale == null) return;
            for (int i = 0; i < stale.Count; i++) finalizedHostDeaths.Remove(stale[i]);
        }

        // #205/#212：`FinalizeDeath` 的 postfix。到这一刻 `OnDeath` 已经跑过（原生尸体已登记），
        // `Destroy` 已经请求但对象要到帧末才真的消失 —— 身体与它的组件都还在手，描述符可以在这里
        // 按与扫描完全相同的判据装配一次，而不是等扫描看到一个已销毁、又没有 erase 记录的 actor。
        public static void HealthHaverFinalizeDeathPostfix(HealthHaver __instance)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null || !inst.hosting) return;
            try { inst.CaptureFinalizedDeath(__instance); }
            catch (Exception) { }
            try { inst.CaptureNpcTutorialKill(__instance); }
            catch (Exception) { }
        }

        private void CaptureFinalizedDeath(HealthHaver health)
        {
            AIActor actor = null;
            try { actor = health != null ? health.aiActor : null; } catch (Exception) { }
            if (actor == null) return;
            // 身体留下的死亡由扫描的 `dead` 分支按今天的口径处理，不需要这条记录。
            if (health.persistsOnDeath) return;
            int id = EnemyIdForActor(actor);
            if (id < 0) return;
            // erase 路径自己已经有一条空 actor 的溶解描述符，保持原样。
            if (erasedEntities.ContainsKey(id)) return;
            if (finalizedHostDeaths.ContainsKey(id)) return;
            if (finalizedHostDeaths.Count >= MaxFinalizedHostDeaths) return;
            EnemyState state;
            if (!enemyStates.TryGetValue(id, out state) || state == null) return;
            // 同伴由扫描静默退役（那边会 `TryRetireCompanionEnemy`，那份调用带有状态变更，不在这里做）。
            if (silentRetiredEnemyIds.Contains(id) || CompanionAdmission.ActorIsCompanion(actor)) return;
            bool manual;
            EnemyDeathDescriptor descriptor = AssembleHostDeath(id, state, actor, out manual);
            FinalizedHostDeath record = new FinalizedHostDeath();
            record.descriptor = descriptor;
            record.manual = manual;
            record.at = Time.unscaledTime;
            finalizedHostDeaths[id] = record;
            finalizedDeathCaptures++;
            // 每进程说一次钩子真正看到了什么，与 erase 钩子那一行同一形态。
            if (!enemyLifecycleState.finalizedDeathHookLogged)
            {
                enemyLifecycleState.finalizedDeathHookLogged = true;
                string guid = null;
                try { guid = actor.EnemyGuid; } catch (Exception) { }
                LogBoth("finalize hook: actor=" + actor.name + " guid=" + guid
                    + " wireId=" + id + " corpsePolicy=" + descriptor.corpsePolicy);
            }
        }

        public static void HealthHaverDieHook(HealthHaver __instance, Vector2 finalDamageDirection)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null || !inst.hosting) return;
            inst.RecordDeathDirection(__instance, finalDamageDirection);
        }

        public static void HealthHaverDamageHook(HealthHaver __instance, string sourceName,
            CoreDamageTypes damageTypes, DamageCategory damageCategory)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null || !inst.hosting) return;
            if (inst.IsGhostDamage(__instance, sourceName)) return;
            inst.RecordDamageCause(__instance, damageTypes, damageCategory);
        }

        internal void RecordDeathDirection(HealthHaver health, Vector2 direction)
        {
            AIActor actor = null;
            try { actor = health != null ? health.aiActor : null; } catch { }
            if (actor == null || actor.gameObject == null) return;
            if (enemyLifecycleState.hostDeathAngles.Count >= MaxHostDeathRecords)
            {
                enemyLifecycleState.hostDeathAngles.Clear();
                enemyLifecycleState.hostDeathCauses.Clear();
            }
            // A lethal hit may be applied more than once (a repeat call with health already at zero
            // returns early in the native method); the last direction that reached `Die` is the one the
            // clip was selected with, so recording it again is the correct behaviour, not a conflict.
            enemyLifecycleState.hostDeathAngles[actor.gameObject.GetInstanceID()] =
                EnemyDeathProfiles.QuantiseAngle(direction.ToAngle());
        }

        internal void RecordDamageCause(HealthHaver health, CoreDamageTypes damageTypes,
            DamageCategory damageCategory)
        {
            AIActor actor = null;
            try { actor = health != null ? health.aiActor : null; } catch { }
            if (actor == null || actor.gameObject == null) return;
            if (enemyLifecycleState.hostDeathCauses.Count >= MaxHostDeathRecords) enemyLifecycleState.hostDeathCauses.Clear();
            enemyLifecycleState.hostDeathCauses[actor.gameObject.GetInstanceID()] =
                (int)damageTypes | ((int)damageCategory << 8);
        }

        public static void EnemyEnableHook(AIActor __instance)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null) return;
            inst.ObserveOldKingActor(__instance);
            inst.RenewAuthoredAudioEnemyLease(__instance);
            inst.OnEnemyEnabled(__instance);
        }

        internal void OnEnemyEnabled(AIActor actor)
        {
            if (enemyReplicaAdmission.IsSpawningDummy) return;           // our own dummies activating
            try
            {
                // P5-5：Lord of the Jammed 是本 mod 里唯一"每端本地权威"的实体（原生
                // `SuperReaperController`）：他按原版跟随**本端**玩家、锁**本端**商店，因此客户端
                // 不能流放他、主机也不能把他登记进 `enemyStates`（那会给另外三端各造一只复制体）。
                // 这条分支只在原生 prefab 带 `AIActor` 时才会被走到（实测值见 `LOTJ-PROBE:`）；
                // 详见 `EtgMultiplayerLordOfTheJammed.cs` 的模块头。
                if (actor.GetComponent<SuperReaperController>() != null)
                {
                    NoteLordOfTheJammedActor(actor);
                    return;
                }
                // Native companion creation assigns ownership after Instantiate's OnEnable.
                if (DeferCompanionAdmission(actor)) return;
                if (CompanionAdmission.ActorIsCompanion(actor))
                {
                    enemyReplicaAdmission.RecordSuppressedCompanion();
                    return;
                }
                if (IsClient)
                {
                    // local generation is authoritative for NOTHING on the
                    // client: freeze it, hide it, and move it far away so it
                    // can never be seen or fought. Real enemies arrive via
                    // host SPAWN events keyed by id.
                    //
                    // 只流放**一次**（实测 2026-09-22：`AIActor.OnEnable` 对同一具身体会走两次，
                    // 位移叠加成 +1000,+1000；虽然都在屏外，但按位置反查实体的路径会读到一个更离谱的
                    // 坐标）。按实例 id 记账，换层时随 `ClearEnemies` 清空。
                    int exiledInstance = actor.gameObject.GetInstanceID();
                    bool firstExile = enemyLifecycleState.exiledActors.Add(exiledInstance);
                    MonoBehaviour[] comps = actor.GetComponentsInChildren<MonoBehaviour>(true);
                    for (int i = 0; i < comps.Length; i++)
                    {
                        MonoBehaviour mb = comps[i];
                        if (mb is tk2dBaseSprite || mb is tk2dSpriteAnimator || mb is NativeEnemyQuarantine) continue;
                        mb.enabled = false;
                    }
                    Collider[] cols = actor.GetComponentsInChildren<Collider>(true);
                    for (int i = 0; i < cols.Length; i++) cols[i].enabled = false;
                    // Spawn places the actor after OnEnable, so exile alone cannot
                    // hide it. Guns, hands and outlines have their own renderers.
                    Renderer[] renderers = actor.GetComponentsInChildren<Renderer>(true);
                    for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = false;
                    NativeEnemyQuarantine quarantine = actor.GetComponent<NativeEnemyQuarantine>();
                    if (quarantine == null) quarantine = actor.gameObject.AddComponent<NativeEnemyQuarantine>();
                    quarantine.enabled = true;
                    quarantine.Suppress();
                    actor.IsGone = true;
                    if (StaticReferenceManager.AllEnemies != null)
                        StaticReferenceManager.AllEnemies.Remove(actor);
                    if (firstExile)
                    {
                        actor.transform.position += NativeEnemyExileOffset;
                        quarantine.ExileOffset += NativeEnemyExileOffset;
                    }
                    return;
                }

                string guid = EnemyResourceIdentity(actor);
                if (string.IsNullOrEmpty(guid)) return;
                // #93：金化换体先 Spawn 高级体再 Destroy 旧体（decompiled/DraGunController.cs:506,510），旧体不是战死。
                if (IsAdvancedDragunActor(actor)) MarkReplacedDragunBodiesSilentRetired(actor);
                EnemyState existing;
                if (TryGetEnemyStateByActor(actor, out existing) && existing.floor == hostFloorCounter)
                {
                    int existingId = existing.wireId;
                    TrackHostBossCandidate(existingId, existing);
                    RegisterMimicBeamOwner(existingId, existing);
                    RegisterChargeCandidate(existingId, existing);
                    RegisterEnemyLaserCandidate(existingId, existing);
                    BroadcastWorldPacket(BuildEnemyDefinition(existingId, existing));
                    return;
                }

                EnemyState st = new EnemyState();
                st.actor = actor;
                st.guid = guid;
                st.floor = hostFloorCounter;
                st.prev = st.net = actor.transform.position;
                // F5: the wire id is a ushort.  Refusing to allocate past
                // 65535 keeps the id space from silently wrapping and reusing
                // ids the clients still hold exact tombstones for.  The decision
                // itself lives in the Unity-free allocator (E03) so the boundary
                // and the no-reuse property are offline-tested.
                ushort wireId;
                if (!EntityIdAllocator.TryAllocate(ref nextEnemyId, out wireId))
                {
                    enemyIdSpaceExhausted++;
                    LogBoth("Enemy id space exhausted on floor " + hostFloorCounter
                        + "; refusing to reuse a buried id for " + guid);
                    return;
                }
                int id = wireId;
                st.wireId = wireId;
                BindEnemyState(id, st);
                TrackHostEnemyChild(id, st);
                TrackHostBossCandidate(id, st);
                RegisterMimicBeamOwner(id, st);
                RegisterChargeCandidate(id, st);
                RegisterEnemyLaserCandidate(id, st);
                NoteTransmogrifySpawnedEnemy(id, guid);
                ObserveEnemyShooter(actor);
                BroadcastWorldPacket(BuildEnemyDefinition(id, st));
            }
            catch (Exception e) { LogBoth("OnEnemyEnabled failed: " + e.Message); }
        }
        private readonly List<Collider> enemySpawnColliders = new List<Collider>();

        private void HandleEnemySpawn(byte[] data)
        {
            int id = BitConverter.ToUInt16(data, 6);
            int guidLen = data[8];
            if (guidLen == 0 || 9 + guidLen > data.Length) return;
            // #81：客机到底有没有收到主机的敌人出生包。主机侧实测 crawler 进了 `enemyStates`
            // （`inEnemyStates=1`），客机却始终没有那个对象；此前只有 dummy 条目会打日志，
            // 普通 guid 一律静默，无法区分「没收到包」与「收到了但被某道闸门挡掉」。
            // 有界 8 条，只读，不改任何分支。
            if (enemyLifecycleState.spawnReceiveDiag < 8)
            {
                enemyLifecycleState.spawnReceiveDiag++;
                LogBoth("SPAWN-RX id=" + id + " guid=" + EnemyGuidFromSpawnPacket(data) + " len=" + data.Length
                    + " tombstoned=" + (IsEnemyTombstoned(id) ? 1 : 0)
                    + " existing=" + (enemyStates.ContainsKey(id) ? 1 : 0)
                    + " canCreate=" + (CanCreateEnemyDummies() ? 1 : 0));
            }
            int positionOffset = 9 + guidLen;
            uint spawnSampleSequence;
            bool haveSpawnSampleSequence = TryReadEnemyDefinitionSampleSequence(data, positionOffset,
                out spawnSampleSequence);
            if (IsEnemyTombstoned(id))
            {
                pendingEnemySpawns.Remove(id);
                if (pendingEnemySpawnAt.Remove(id)) NoteClientRoomClearTerminal(id, true);
                return;
            }
            byte[] previous;
            if (enemyDefinitionsById.TryGetValue(id, out previous))
            {
                uint sequence;
                if (TryReadEnemyDefinitionSampleSequence(previous, 9 + previous[8], out sequence)
                    && (!haveSpawnSampleSequence || !IsEnemySampleNewer(spawnSampleSequence, sequence)))
                {
                    data = previous;
                    positionOffset = 9 + data[8];
                    haveSpawnSampleSequence = true;
                    spawnSampleSequence = sequence;
                }
                else if (pendingToadieEvents.ContainsKey(id)
                    && EnemyGuidFromSpawnPacket(previous) != EnemyGuidFromSpawnPacket(data)) pendingToadieEvents.Remove(id);
            }
            if (!pendingDeathDescriptors.ContainsKey(id)) enemyDefinitionsById[id] = data;
            missingEnemyIds.Remove(id);
            EnemyState existing;
            if (enemyStates.TryGetValue(id, out existing) && existing.actor != null)
            {
                pendingEnemySpawns.Remove(id);
                pendingEnemySpawnAt.Remove(id);
                pendingClientRoomClearBirths.Remove(id);
                if (haveSpawnSampleSequence)
                {
                    Vector3 spawnPosition = new Vector3(BitConverter.ToSingle(data, positionOffset),
                        BitConverter.ToSingle(data, positionOffset + 4), BitConverter.ToSingle(data, positionOffset + 8));
                    ApplyEnemySpawnDefinitionPosition(existing, spawnPosition, spawnSampleSequence);
                }
                return;
            }
            QueueEnemyDefinition(id, data);
        }

        private void QueueEnemyDefinition(int id, byte[] data)
        {
            if (pendingEnemySpawns.Set(id, data)) pendingEnemySpawnAt[id] = Time.unscaledTime;
            TrimPendingEnemySpawns();
            RegisterRoomEnemyArrival(id, data, 9 + data[8]);
        }

        private bool EnsureEnemySpawnQueued(int id)
        {
            if (pendingEnemySpawns.ContainsKey(id)) return true;
            byte[] data;
            if (!enemyDefinitionsById.TryGetValue(id, out data)) return false;
            QueueEnemyDefinition(id, data);
            return true;
        }

        private void RegisterRoomEnemyArrival(int id, byte[] data, int positionOffset)
        {
            Vector3 position;
            if (!sessionStarted || clientRoomClearEnemyRooms.ContainsKey(id) || pendingClientRoomClearBirths.ContainsKey(id)
                || !TryReadRoomClearSpawnPosition(data, positionOffset, out position)) return;
            ClientRoomClearBirthStamp stamp = CaptureClientRoomClearBirth(position);
            pendingClientRoomClearBirths.Add(id, stamp);
            if (stamp.hasRoom && CanCreateEnemyDummies())
            {
                AIActor prefab = FindLoadedEnemyRoomClearPrefab(EnemyGuidFromSpawnPacket(data));
                AIActorDummy dummy = prefab as AIActorDummy;
                if (dummy != null && data.Length > positionOffset + 12 && (data[positionOffset + 12] & 1) != 0)
                {
                    AIActor realBody = FindEnemyDummyRealBody(dummy);
                    if (realBody != null) prefab = realBody;
                }
                NoteClientRoomClearBirth(id, prefab, position);
            }
        }

        private void DrainPendingEnemySpawns()
        {
            KeyValuePair<int, byte[]> spawn;
            if (pendingClientRoomClearTerminals.Count == 0 && pendingEnemySpawns.Count == 0) return;
            if (!CanCreateEnemyDummies()) return;
            if (pendingClientRoomClearTerminals.Count != 0) DrainPendingClientRoomClearTerminals();
            // Resolve before spending the single create token. Rotate blocked templates
            // without renewing their TTL; never probe the same entry twice per pass.
            AIActor prefab;
            if (!TryPeekReadyEnemySpawn(out spawn, out prefab)) return;
            if (!workGovernor.TryConsumeCreate(FrameWorkGovernor.CreateClassEnemy))
            {
                workGovernor.NoteCreateDeferred(FrameWorkGovernor.CreateClassEnemy);
                return;
            }
            workGovernor.Enter(FrameWorkGovernor.PhaseCreate, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            bool materialized = false;
            try
            {
                int id = spawn.Key;
                float spawnReceivedAt = pendingEnemySpawnAt[id];
                List<BulletKingToadieWire.Record> toadieEvents;
                if (pendingToadieEvents.TryGetValue(id, out toadieEvents)) pendingToadieEvents.Remove(id);
                pendingEnemySpawns.Remove(id);
                pendingEnemySpawnAt.Remove(id);
                materialized = MaterializeEnemySpawn(id, spawn.Value, spawnReceivedAt, toadieEvents, prefab);
            }
            finally
            {
                if (materialized || enemyStates.ContainsKey(spawn.Key)) pendingClientRoomClearBirths.Remove(spawn.Key);
                else NoteClientRoomClearTerminal(spawn.Key, true);
                workGovernor.Exit((System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            }
        }

        private bool TryPeekReadyEnemySpawn(out KeyValuePair<int, byte[]> spawn, out AIActor prefab)
        {
            spawn = default(KeyValuePair<int, byte[]>);
            prefab = null;
            int probes = Math.Min(16, pendingEnemySpawns.Count);
            while (probes-- > 0 && pendingEnemySpawns.TryPeek(out spawn))
            {
                if (IsEnemyTombstoned(spawn.Key))
                {
                    pendingEnemySpawns.Remove(spawn.Key);
                    pendingEnemySpawnAt.Remove(spawn.Key);
                    pendingToadieEvents.Remove(spawn.Key);
                    NoteClientRoomClearTerminal(spawn.Key, true);
                    continue;
                }
                try { prefab = ResolveEnemyResourcePrefab(EnemyGuidFromSpawnPacket(spawn.Value)); }
                catch { prefab = null; }
                byte[] currentPacket;
                if (IsEnemyTombstoned(spawn.Key)
                    || !pendingEnemySpawns.TryGetValue(spawn.Key, out currentPacket)
                    || !ReferenceEquals(currentPacket, spawn.Value))
                    continue;
                if (prefab != null) return true;
                pendingEnemySpawns.Remove(spawn.Key);
                pendingEnemySpawns.Set(spawn.Key, spawn.Value);
            }
            return false;
        }

        private bool MaterializeEnemySpawn(int id, byte[] data, float spawnReceivedAt, List<BulletKingToadieWire.Record> toadieEvents, AIActor prefab)
        {
            int guidLen = data[8];
            string guid = System.Text.Encoding.ASCII.GetString(data, 9, guidLen);
            int positionOffset = 9 + guidLen;
            bool haveSpawnPosition = data.Length >= positionOffset + 12;
            Vector3 spawnPosition = haveSpawnPosition ? new Vector3(BitConverter.ToSingle(data, positionOffset),
                BitConverter.ToSingle(data, positionOffset + 4), BitConverter.ToSingle(data, positionOffset + 8)) : Vector3.zero;
            uint spawnSampleSequence;
            bool haveSpawnSampleSequence = TryReadEnemyDefinitionSampleSequence(data, positionOffset,
                out spawnSampleSequence);


            // Preserve the dummy/body flag for existing database identities. Native four-pillar
            // children instead resolve to their own templates through EnemyResourceIdentity.
            bool hostRealBody = data.Length >= 22 + guidLen && (data[21 + guidLen] & 1) != 0;
            // 只对"条目是 dummy"这一类打（有界 6 条）——普通条目这里没有可判定性，打出来只会淹日志。
            if (prefab is AIActorDummy && enemyLifecycleState.replicaSpawnDiag < 6)
            {
                enemyLifecycleState.replicaSpawnDiag++;
                LogBoth("replica spawn diag id=" + id + " guid=" + guid
                    + " entry=" + prefab.name + " realBodyFlag=" + (hostRealBody ? 1 : 0)
                    + " len=" + data.Length + " resolved=" + prefab.name);
            }
            if (hostRealBody && prefab is AIActorDummy)
            {
                AIActorDummy dummy = (AIActorDummy)prefab;
                // 本体的 `AIActor` 可能在**子节点**上（夹具生成同一条路径就是这么兜的：先 `GetComponent`
                // 再 `GetComponentInChildren`）。少了这一步：`realActor` 为 null ⇒ 换体失败 ⇒ 客户端仍然
                // 实例化**雕像** ⇒ 雕像没有 `HealthHaver` ⇒ 原生 `GameActor.Awake → RegisterOverrideColor
                // → OnOverrideColorsChanged` 空引用（`healthHaver.bodySprites`）⇒ 复制体半初始化
                // （`active=0 / sprite=-`）⇒ 客户端看不到 Boss。实测 `run=20260923-032219-760` B 端栈：
                // `GameActor.OnOverrideColorsChanged ← GameActor.RegisterOverrideColor ← GameActor.Awake ← AIActor.Awake ← Instantiate`。
                AIActor realActor = FindEnemyDummyRealBody(dummy);
                if (realActor != null)
                {
                    prefab = realActor;
                    enemyLifecycleState.replicaDummyPrefabsResolved++;
                    if (enemyLifecycleState.replicaDummyPrefabsResolved <= 3)
                        LogBoth("replica dummy resolved guid=" + guid + " -> " + dummy.realPrefab.name);
                }
            }

            enemyReplicaAdmission.BeginDummySpawn();
            GameObject go = null;
            try
            {
                go = UnityEngine.Object.Instantiate(prefab.gameObject);
                if (go != null) go.AddComponent<NetworkEnemyReplica>();
                // prefab 模板本身可能是**未激活**的（实测 Kill Pillars 的条目 `BossStatuesDummy`：
                // 客户端 `active=0 / sprite=-`，主机 `active=1 / sprite=77` ⇒ 客户端整具不可见，
                // 用户报的"客户端看不到 Boss"这一族里的一条具体成因）。主机的 AIActor 由原生生成路径
                // 激活，复制体是裸 `Instantiate` ⇒ 这里补上，只翻 GameObject 的激活位（组件与游戏状态
                // 一律不碰；可见性仍由 pose 的 `visible` 通道控制渲染器）。
                // 必须在 `spawningDummy` 窗口内做：激活会触发 `OnEnable` ⇒ 产品的 `OnEnemyEnabled`
                // 靠这个标志区分"我们自己造的复制体"与"本端本地生成的敌人"（`EtgMultiplayerMod.cs:1910`）。
                if (go != null && !go.activeSelf)
                {
                    go.SetActive(true);
                    enemyLifecycleState.replicaBodiesActivated++;
                    if (enemyLifecycleState.replicaBodiesActivated <= 3)
                        LogBoth("replica activated id=" + id + " name=" + go.name + " guid=" + guid);
                }
            }
            finally { enemyReplicaAdmission.EndDummySpawn(); }
            ProfileSpawn();
            PerfEnemyReplicaSpawn();
            if (go == null)
            {
                LogBoth("SPAWN: instantiate failed for '" + guid + "'");
                return false;
            }
            go.name = "EtgmEnemy_" + id;
            // P3-2：D 端残留的最后一处分岔 —— 这具复制体是**何时**被创建的（在移除之后创建 ⇒ id 复用/重建）。
            if (id >= 20 && replicaSpawnLogs < 24)
            {
                replicaSpawnLogs++;
                LogBoth("replica spawn id=" + id + " name=" + go.name + " at=" + Time.unscaledTime.ToString("F1"));
            }
            // Born where the authority has it: a terminal that arrives before the first pose still
            // presents at the right place.  A pose that already arrived wins below - it is newer.
            if (haveSpawnPosition) go.transform.position = spawnPosition;

            // Keep sprite geometry, but never replay native AI or animation events.
            List<MonoBehaviour> comps = enemyLifecycleState.enemySpawnBehaviours;
            go.GetComponentsInChildren(true, comps);
            for (int i = 0; i < comps.Count; i++)
            {
                MonoBehaviour mb = comps[i];
                // 诊断开关（#23 分配归因）：ALLOC-ATTR 实测插件 Update 只占客机总分配的 0.1%~5%，
                // 剩下 95% 在插件 Update 之外。副本上唯一**还活着**的原生组件就是下面两个例外项
                // （`PlayParticleSystemDuringBossIntro` 每帧手动推进粒子、`AdditionalBraveLight`
                // 进像素光照列表），它们是客户端比主机多出来的、不受本插件 Update 计时的负载。
                // `ETGM_REPLICA_STRICT_OFF=1` 把它们也一起关掉，用来 A/B 判定"多出来的对象是不是
                // 分配/耗时的源头"。默认关，不改变正式行为。
                if (replicaStrictOff) { mb.enabled = false; enemyLifecycleState.replicaStrictOffCount++; continue; }
                if (mb is tk2dBaseSprite) continue;
                // 演出期光效（用户 2026-09-22 报"入场动画开始四个画面就不同步、左上角的 Boss 明显不一样"）：
                // 原生 `PlayParticleSystemDuringBossIntro` 在 `GameManager.IsBossIntro` 期间**手动推进**
                // 粒子系统（时间倍率是 0，粒子不会自己走），演出结束再 `Play()`。把它一起关掉 ⇒ 客户端
                // Boss 复制体上的那套光效永远不模拟 ⇒ 主机 Boss 亮、客户端 Boss 暗（实测量化：
                // 同一屏幕区域主机 avg=46.1/hot=620，客户端 avg=19.5/hot=0）。
                // 它只读 `GameManager.IsBossIntro`（客户端演出期同样为 true）⇒ 打开即四端同效。
                if (mb is PlayParticleSystemDuringBossIntro) continue;
                // 灯光：`AdditionalBraveLight` 在 `Start()` 里把自己注册进
                // `Pixelator.Instance.AdditionalBraveLights`（`decompiled/AdditionalBraveLight.cs:81`）——
                // 关掉它 ⇒ 复制体**不进光照列表** ⇒ 像素光照下就是一具暗剪影（用户 2026-09-22 实测：
                // "主机 Boss 模型周围有微弱的光芒，但是非主机是没有的"，截图里客户端 Boss 全黑）。
                if (mb is AdditionalBraveLight) continue;
                // #368：`tk2dSpriteAttachPoint` 在 OnEnable 订阅 SpriteChanged，按当前精灵帧的 attach point
                // 摆放子变换（decompiled/tk2dSpriteAttachPoint.cs:67-79,120）；具名 VFX 池的 anchorTransform
                // 多半就是这些子变换。关掉它 ⇒ 挂点停在生成那一帧，客机上帧事件与 0xD1 重放的 VFX 全落在
                // 旧挂点上（实测 GunNut slam：主机相对根 3.25,0.81 / 1.63,2.06 / 2.31,3.13，客机恒为 1.69,1.06）。
                // 它只摆变换、开关挂点粒子的发射，不跑 AI，也不发动画事件。
                if (mb is tk2dSpriteAttachPoint) continue;
                // #182：`PowderSkullParticleController.LateUpdate` 把「这一帧的身体位移 × VelocityFraction」
                // 加到已有粒子上（decompiled/PowderSkullParticleController.cs:35-52）。粒子系统是
                // `simulationSpace=World` + `moveWithTransform=1`，在世界空间里它**不会**跟着身体走，
                // 所以这个控制器是那套 vfx_particles 跟随身体的唯一来源；关掉它 ⇒ 客机粒子留在原地。
                // 实测（窗口 goal-20261103-i182move，身体位移 10.46 单位）：主机 pdx p5..p95 = 1.005..1.342，
                // 客机 = -1.274..2.681，抖动幅度是主机的 10 倍。
                // 它只挪粒子位置，不发射、不清除、不跑 AI、不发动画事件（`:35-52` 全文）。
                if (mb is PowderSkullParticleController) continue;
                mb.enabled = false;
            }
            // 放在组件循环**之后**：计数在循环里累加，放在前面永远是 0（本轮踩过一次）。
            if (replicaStrictOff && enemyLifecycleState.replicaStrictOffCount > 0 && enemyLifecycleState.replicaStrictOffCount <= 3)
                LogBoth("replica strict-off applied count=" + enemyLifecycleState.replicaStrictOffCount + " name=" + go.name);
            comps.Clear();
            go.GetComponentsInChildren(true, enemySpawnColliders);
            for (int i = 0; i < enemySpawnColliders.Count; i++) enemySpawnColliders[i].enabled = false;
            enemySpawnColliders.Clear();

            EnemyState st = new EnemyState();
            st.replica = go.GetComponent<NetworkEnemyReplica>();
            st.actor = go.GetComponent<AIActor>();
            if (st.actor == null) st.actor = go.GetComponentInChildren<AIActor>(true);
            // #612：`AIActor.Start()` 在 `forceUsesTrimmedBounds`（默认 true，`AIActor.cs:220`）下把
            // `sprite.depthUsesTrimmedBounds` 置 true（`:976-980`）。复制体关掉了 AIActor，这个副作用不会发生，
            // 于是 `UpdateZDepth` 走非 trimmed 分支：实测挑战墙狙击手两端 `HeightOffGround` 都是 7.000、
            // `IsPerpendicular` 都是 1，但 A 端 `y-z=6.750`（=7−2×0.125 的 bounds.min.y）、B 端 `y-z=7.000`。
            // 补这一位不改任何其它字段：非 trimmed 的 prefab 拿到 true 也只是把 `GetBounds().min.y` 计入，
            // 而这正是主机那一具的算法。
            if (st.actor != null && st.actor.forceUsesTrimmedBounds && st.actor.sprite != null)
                st.actor.sprite.depthUsesTrimmedBounds = true;
            // Hide newly spawned replica sprite until the first authoritative visibility/pose
            // update arrives so reinforcement ground markers appear before the enemy model.
            if (st.actor != null && st.actor.sprite != null && st.actor.sprite.renderer != null)
                st.actor.sprite.renderer.enabled = false;
            st.visible = false;
            st.bodyHeight = st.actor.sprite != null ? st.actor.sprite.HeightOffGround : 0f;
            st.guid = guid;
            st.floor = myFloor;
            st.wireId = (ushort)id;
            st.lastPoseAt = Time.unscaledTime;
            st.sampleSeq = 0;
            st.hasSampleSeq = false;
            st.positionSeq = haveSpawnSampleSequence ? spawnSampleSequence : 0;
            st.hasPositionSeq = haveSpawnSampleSequence;
            st.hittable = !sessionStarted;
            st.prev = st.net = go.transform.position;
            st.createdAt = Time.unscaledTime;
            // One real sample at the authoritative spawn point, so interpolation between it and the
            // first pose ramps from the truth instead of from the prefab origin.
            if (haveSpawnPosition)
            {
                st.positionReceivedAt = Time.unscaledTime;
                st.history.Add(spawnPosition.x, spawnPosition.y, st.positionReceivedAt,
                    st.hasPositionSeq ? st.positionSeq : 0);
            }
            BindEnemyState(id, st);
            if (pendingDeathDescriptors.ContainsKey(id))
            {
                st.replica.wireId = st.wireId;
                ApplyEnemyTerminal(st, 0L);
            }
            NoteClientRoomClearBirth(id, st.actor, haveSpawnPosition ? spawnPosition : go.transform.position);
            if (pendingTransmogrifiedIds.Remove(id) && st.actor != null)
                st.actor.IsTransmogrified = true;
            missingEnemyIds.Remove(id);
            // 状态记录可能比定义先到（新生成实体的定义晚一个往返）：建出镜像的这一刻把它落上去，
            // 否则那条记录在接收端会被丢掉，稳态状态就永远不显示（`EtgMultiplayerEnemyStatus.cs`）。
            ApplyPendingEnemyStatus(id, st.actor);
            EnemyFormWire.Record pendingForm;
            if (enemyFormState.Pending.TryTake(id, Time.unscaledTime, out pendingForm)) ApplyEnemyForm(st, pendingForm);
            // #240：血量读数可能比定义先到（新实体的定义晚一个往返）——建出镜像的这一刻落上去，
            // 否则这一具会一直停在 prefab 的满血值上（实测 B 端 key=33 恒 90/90 的成因之一）。
            ApplyPendingEnemyHealth(id, st.actor);
            // #207：子相位读数可能比定义先到（新实体的定义晚一个往返）——建出镜像的这一刻落上去。
            ApplyPendingEnemyChildAnim(id, st.actor);
            // #196：eyes 子相位读数可能比定义先到——建出镜像的这一刻落上去。
            ApplyPendingEnemyChildAnimation(id, st.actor);
            ApplyPendingLichCosmics();
            bool appliedPendingPose = ApplyPendingEnemyPoseAfterSpawn(id, st, go);
            if (!appliedPendingPose && IsClient && st.actor != null)
            {
                // 2026-09-26 实测：客户端"不会动的小怪贴图"。只有定义、还没收到过任何姿态的复制体
                // `visible` 默认为 true，停在出生点原样画出来；而主机从不给它发姿态（不在发布范围，
                // 原生那边可能根本没显示），它就一直静止可见。现在：没有姿态就不显示，
                // 第一帧姿态到达时由 tick 按主机的 visible 位打开。
                st.visible = false;
                ApplyEnemyVisibility(st);
            }
            if (!st.clientTerminal) ConfigureEnemyHitCollider(st);
            RestoreReplicaNativeVisuals(st);
            RestoreReplicaGlitchBeholsterVisuals(st);
            // #1: Always re-assert visibility after RestoreReplicaNativeVisuals (even when
            // appliedPendingPose == true with visible == false) so BraveOutlineSprite / ShadowObject
            // created during RestoreReplicaNativeVisuals stay hidden until host unhides the actor.
            if (IsClient && st.actor != null)
            {
                if (!appliedPendingPose) st.visible = false;
                ApplyEnemyVisibility(st);
            }
            // 多部件 Boss（Ammoconda 等）：身体节是运行时由头控制器 `Instantiate` 出来的，复制体不跑
            // 原生控制器 ⇒ 客户端只剩头。这里排一次"纯视觉补件"（见 `EtgMultiplayerReplicaParts.cs`）。
            if (IsClient) ScheduleReplicaBodyParts(st.actor);
            if (toadieEvents != null)
                foreach (BulletKingToadieWire.Record record in toadieEvents) ReplayToadieRecord(record);
            // R5 (plan 8.6): spawnReceived -> renderer/colliderReady.  Measured from
            // the spawn packet's arrival to this replica being fully usable, so a
            // long deferred spawn shows up as a long latency instead of hiding.
            enemySpawnToReadyMs = (Time.unscaledTime - spawnReceivedAt) * 1000f;
            if (enemySpawnToReadyMs > enemySpawnToReadyMaxMs) enemySpawnToReadyMaxMs = enemySpawnToReadyMs;
            LogDummyStructure(go, id, guid);
            return true;
        }

        private void ApplyEnemyPresence(EnemyState state)
        {
            if (!IsClient || state == null || state.clientTerminal || state.actor == null
                || state.floor != myFloor || state.lastPacket < -50f) return;
            GameObject body = state.actor.gameObject;
            if (body != null && body.activeSelf == state.inactive)
            {
                // Keep the id/sequence while dormant; reactivation is still a replica,
                // not a new local spawn. Native AI components remain disabled.
                bool previousSpawningDummy = enemyReplicaAdmission.IsSpawningDummy;
                enemyReplicaAdmission.BeginDummySpawn();
                try { body.SetActive(!state.inactive); }
                finally { enemyReplicaAdmission.EndDummySpawn(previousSpawningDummy); }
                state.collisionPrimed = false;
                state.visibilityPrimed = false;
            }
            // Frozen replicas cannot run native wake-up/burrow transitions.
            // Collision-disabled is not equivalent to gone (for example, invulnerability).
            state.actor.IsGone = state.gone;
        }

        private void LogDummyStructure(GameObject go, int id, string guid)
        {
            if (enemyLifecycleState.loggedDummyTypes.Count >= 4 || !enemyLifecycleState.loggedDummyTypes.Add(guid)) return;
            StringBuilder tree = new StringBuilder("dummy[" + id + "] tree guid=" + guid + ": ");
            Transform[] nodes = go.GetComponentsInChildren<Transform>(true);
            int count = Math.Min(nodes.Length, 32);
            for (int i = 0; i < count; i++)
            {
                Transform node = nodes[i];
                tree.Append(node.name).Append("<-")
                    .Append(node.parent != null ? node.parent.name : "root");
                tk2dBaseSprite sprite = node.GetComponent<tk2dBaseSprite>();
                if (sprite != null)
                    tree.Append("[sprite=").Append(sprite.spriteId)
                        .Append(",rendered=").Append(sprite.renderer != null && sprite.renderer.enabled).Append("]");
                Gun gun = node.GetComponent<Gun>();
                if (gun != null) tree.Append("[gun=").Append(gun.PickupObjectId).Append("]");
                tree.Append(" ");
            }
            if (nodes.Length > count) tree.Append("...");
            LogBoth(tree.ToString());
        }

        // P3-1: bounded redundant re-broadcast of the death descriptor datagrams sent this tick.
        // The descriptor carries the authority's own clip/direction/corpse choices; a single lost
        // datagram used to degrade the whole death to the legacy order, which is why the wrong
        // animation was "more common the harder the fight".  A receiver that already has the
        // descriptor ignores the repeat (the map is keyed by enemy id).
        private void DrainDeathDescriptorResends()
        {
            // E7: age out the recent-descriptor ring first (independent of the pending queue).
            float pruneNow = Time.unscaledTime;
            while (recentDeathDescriptors.Count > 0
                && pruneNow - recentDeathDescriptors[0].at > RecentDeathDescriptorSeconds)
                recentDeathDescriptors.RemoveAt(0);
            // W-1（Revision 65）：P3-1 的 6 次盲重发队列（`deathDescriptorResends`）已整体退役 ——
            // 死亡描述符改由**水位驱动的定向补发**：环内 seq > 该 peer 已回报 terminal 的包、
            // 最小 seq 优先（先推进前缀）、per-peer 0.5s 节流、每轮 ≤8 条（见 DeathStream.cs）。
            // 补发计数沿用 `deathDescriptorResendsSent`（diag 的 `:res` 语义从"盲发次数"变为
            // "按水位补发次数"，字段名与 diag 行不动）。
            DrainDeathStreamRedelivery(Time.unscaledTime);
        }

        // P3-2：移除环的有界重发。与死亡描述符同形：只有**真的发出**才消耗预算。
        private void DrainEnemyRemovalResends()
        {
            float pruneNow = Time.unscaledTime;
            while (recentEnemyRemovals.Count > 0
                && pruneNow - recentEnemyRemovals[0].at > RecentEnemyRemovalSeconds)
                recentEnemyRemovals.RemoveAt(0);
            if (pendingEnemyRemovals.Count == 0) return;
            float now = Time.unscaledTime;
            for (int i = pendingEnemyRemovals.Count - 1; i >= 0; i--)
            {
                PendingDeathResend resend = pendingEnemyRemovals[i];
                if (now < resend.at) continue;
                if (resend.remaining <= 0 || resend.packet == null)
                {
                    pendingEnemyRemovals.RemoveAt(i);
                    continue;
                }
                resend.at = now + EnemyRemovalResendInterval;
                if (!BroadcastWorldPacket(resend.packet))
                {
                    pendingEnemyRemovals[i] = resend;
                    continue;
                }
                enemyRemovalResendsSent++;
                resend.remaining--;
                pendingEnemyRemovals[i] = resend;
            }
        }

        // E7: queue the recent removals once for a peer that just came back.
        // W-1 之后**死亡描述符不再需要这里补播**：重连/晚加入的 peer 其水位被清
        // （`ForgetDeathAckForSlot`），主机的水位补发会把环内
        // 15s 的全部死亡按缺口重新推给它 —— 比"补播一次"更强（按缺口补，不是盲目重放）。
        // 这里只剩移除包的 E7 补播（移除包仍走 P3-2 的有界重发族，本批未迁流）。
        public void ReplayRecentDeathDescriptors()
        {
            if (recentEnemyRemovals.Count == 0) return;
            for (int i = 0; i < recentEnemyRemovals.Count; i++)
            {
                PendingDeathResend replayRemoval = new PendingDeathResend();
                replayRemoval.packet = recentEnemyRemovals[i].packet;
                replayRemoval.at = Time.unscaledTime;
                replayRemoval.remaining = 1;
                pendingEnemyRemovals.Add(replayRemoval);
            }
            deathDescriptorRecoveryReplays++;
        }

        private void ClearDeathDescriptorResends()
        {
            pendingEnemyRemovals.Clear();   // P3-2：换层/重置时与死亡环一起清
            recentEnemyRemovals.Clear();
            // W-1：死亡可靠流是楼层级 —— Death 域 namespace 整域丢弃、发送序号归 0、消费游标
            // 归 1、挂起表/水位表清空、recent 环清（见 DeathStream.cs；`ClearEnemies` 的楼层级
            // 清理路径统一走这里）。
            ClearDeathStreamState();
        }

        private void TickEnemySync(float dt)
        {
            if (hosting)
            {
                // P3-1: re-broadcast queued death descriptors a bounded number of times.
                DrainDeathDescriptorResends();
                // P3-2: 移除播报同样有界重发（否则一次丢包 = 客户端永久幽灵）。
                DrainEnemyRemovalResends();
                enemyLifecycleState.enemySnapTimer -= dt;
                if (enemyLifecycleState.enemySnapTimer <= 0f)
                {
                    BroadcastEnemySnap();
                    enemyLifecycleState.enemySnapTimer = SelectCurrentEnemySnapInterval();
                }
                // #203：独立子物体相位的采样/广播（本票 GUID 的 vfx/shadow 路径/挂点 + clip 名
                // + frame + 局部变换；10 Hz 与 0x10 同节拍，加法型、不改根通道）。
                BroadcastEnemySubParts();
                // #240：血量镜像的采样/快照（只读本端 `HealthHaver`，不改变任何伤害链）。
                TickEnemyHealth(dt);
                // #207：SnakeGuy vfx 子物体相位的采样（变化即发 + 30 帧心跳；不改根 0x10）。
                TickEnemyChildAnim();
                // #196：CoalGuy eyes 子物体相位的采样（10 Hz 与 0x10 同节拍；不改根 0x10）。
                TickEnemyChildAnimation();
                // #369：其余非 Boss 敌人的子动画器（clip/标志变化即发，变换隔 2 帧，15 帧心跳）。
                TickEnemyChildAnimator();
                // #370：本帧捕获的死亡附属物事实按 ≤8 条一包可靠发出。
                FlushDeathDropBatch();
                LogEnemyDeathDrop();
                // #371：形态状态（每个控制器一个适配器）低频采样，状态真正变化才发。
                TickEnemyForm();
                LogEnemyForm();
                // #368：本帧捕获的行为侧具名 VFX 播/停/清空，按 ≤32 条一包可靠发出。
                FlushEnemyVfx();
                LogEnemyVfxSummary();
            }
            else if (IsClient)
            {
                // W-1：水位回报（terminal 变化即发 + 5s 兜底）与空洞超时（超时显式越过前缀）。
                SendDeathAckIfDue();
                TickDeathStreamGap(dt);
                TickEnemyRecovery(dt);
                // #240：等定义时先存下的血量读数按寿命过期（实体一直没来的那种）。
                TickPendingEnemyHealth(dt);
                // #207：等定义时先存下的子相位记录同样按寿命过期（实体/路径一直没来的那种）。
                TickPendingEnemyChildAnim(dt);
                // #196：CoalGuy eyes 子相位的 pending 记录同样按寿命过期。
                TickPendingEnemyChildAnimation(dt);
                // #205：客机碎片事实的 pending（prefab/资源未就绪时暂存）按 6s 寿命过期。
                TickEnemyShardFx();
                // #368：具名 VFX 记录在实体到达前先排队（1.5s 寿命，按敌人保序）。
                TickEnemyVfx();
                // #369：子动画器记录在实体到达前先排队（1.5s 寿命，按 id+槽位只留最新）。
                TickEnemyChildAnimatorClient();
                // #194：炸药族子相位（0xC6）客机侧的 10 s 汇总 + 视图表修剪。
                TickEnemyChildPoseClient();
                // #370：死亡附属物记录在身体到达前先排队（6s 寿命，逐条按到达顺序重放）。
                TickEnemyDeathDrop();
                // #371：客机形态计数器的读出行（变化才打，与夹具同时标）。
                TickEnemyFormClient();
                // #371/#202：钥匙子弹离场时的 alpha 淡出是连续量，按本端帧推进。
                TickKeybulletFades();
                DrainPendingEnemySpawns();
                GameManager gm = GameManager.Instance;
                if (gm != null && !gm.IsLoadingLevel && !pendingStartSeen && followLoadTimer < 0f)
                {
                    if (!corpseShadersPrewarmed && sessionStarted && !gm.IsFoyer
                        && gm.Dungeon != null && !Dungeonator.Dungeon.IsGenerating) PrewarmCorpseShaders();
                    TickEnemyGhosts(dt);
                    RefreshReplicaAimTargets(gm.PrimaryPlayer);
                    TickEnemyDeathPresentations();
                }
            }
        }

        private bool CanCreateEnemyDummies()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || Dungeonator.Dungeon.IsGenerating) return false;
            if (gm.IsFoyer && enemyLifecycleState.enemyDummiesRooms != null) ClearEnemyDummiesRoomCache();
            if (!sessionStarted) return true;
            if (pendingStartSeen || followLoadTimer >= 0f || gm.IsFoyer || gm.Dungeon == null
                || gm.Dungeon.data == null || gm.PrimaryPlayer == null) return false;
            PlayerController player = gm.PrimaryPlayer;
            RoomHandler room = player.CurrentRoom;
            if (localMidRunGhostWaiting && room != null)
                return true;
            if (player.IsFalling || room == null) return false;
            List<RoomHandler> rooms = gm.Dungeon.data.rooms;
            if (enemyReplicaAdmission.NeedsDummyRoomCheck(Time.frameCount) || room != enemyLifecycleState.enemyDummiesRoom || rooms != enemyLifecycleState.enemyDummiesRooms)
            {
                enemyReplicaAdmission.CacheDummyRoomFrame(Time.frameCount);
                enemyLifecycleState.enemyDummiesRoom = room;
                enemyLifecycleState.enemyDummiesRooms = rooms;
                enemyLifecycleState.canCreateEnemyDummiesThisFrame = rooms.Contains(room);
            }
            return enemyLifecycleState.canCreateEnemyDummiesThisFrame;
        }

        // Both observations start at a death in a running host session; neither needs
        // earlier actor Start events. The patches survive leaving or restarting a run.
        private static bool hostDeathHooksAttempted;

        private void EnsureHostDeathHooks()
        {
            if (hostDeathHooksAttempted) return;
            hostDeathHooksAttempted = true;
            Harmony h = new Harmony(PluginGuid);
            try { InstallDemonWallDeathCapture(h); }
            catch (Exception e) { LogBoth("DemonWall death hooks failed: " + e); }
            try { InstallEnemySpawnPositionHooks(h); }
            catch (Exception e) { LogBoth("Enemy spawn position hooks failed: " + e.Message); }
        }

        private static Vector3 InterpEnemyHistory(EnemyState state, float interval)
        {
            // TrySampleFromAge holds the latest position until two continuous
            // segments establish velocity. A single spawn correction can be a teleport.
            float x, y, vx, vy;
            if (state.history != null
                && state.history.TrySampleFromAge(Time.unscaledTime - state.positionReceivedAt,
                    out x, out y, out vx, out vy))
                return new Vector3(x, y, state.net.z);
            return InterpEntityHistory(state.history, state.prev, state.net, state.positionReceivedAt, interval);
        }

        private void BroadcastEnemySnap()
        {
            if (!TransportReady || enemyStates.Count == 0) return;

            enemyLifecycleState.scratchRemoveIds.Clear();
            List<int> removeIds = enemyLifecycleState.scratchRemoveIds;
            enemyLifecycleState.scratchAliveEnemies.Clear();
            List<KeyValuePair<int, EnemyState>> alive = enemyLifecycleState.scratchAliveEnemies;
            enemyLifecycleState.scratchBossDeathIds.Clear();
            List<int> removeBossDeathIds = enemyLifecycleState.scratchBossDeathIds;
            enemyLifecycleState.scratchDisplacerImageIds.Clear();
            scratchPrunedDeadIds.Clear();
            enemyLifecycleState.scratchDeaths.Clear();
            List<EnemyDeathDescriptor> deaths = enemyLifecycleState.scratchDeaths;
            int viewportCount = sessionStarted ? CollectEnemyScopeViewports() : 0;
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
            {
                if (TryRetireCompanionEnemy(kv.Key, kv.Value))
                {
                    removeIds.Add(kv.Key);
                    continue;
                }
                AIActor a = kv.Value.actor;
                if (a == null)
                {
                    FinalizedHostDeath finalized;
                    // The erase path (`AIActor.EraseFromExistence`, the game's own dissolve entry point)
                    // destroys the body itself, so this sweep usually meets it only as a null actor - and a
                    // removal with no descriptor is exactly what makes a receiver fall back to building a
                    // corpse.  The hook's record is the last evidence on this end, so the terminal
                    // descriptor is assembled here, from that record, as `CorpseNone`.
                    ErasedEnemy erased;
                    if (erasedEntities.TryGetValue(kv.Key, out erased))
                    {
                        erasedEntities.Remove(kv.Key);
                        deathPolicyEraseHits++;
                        deathPolicyNoActor++;
                        deathPublishesErased++;
                        EnemyDeathDescriptor erasedDeath = new EnemyDeathDescriptor();
                        erasedDeath.id = kv.Key;
                        erasedDeath.angle = EnemyDeathProfiles.AngleUnknown;
                        erasedDeath.cause = 0;
                        erasedDeath.category = 0;
                        erasedDeath.flags = erased.displacerImage ? EnemyDeathProfiles.FlagDisplacerImage : (byte)0;
                        erasedDeath.corpsePolicy = EnemyDeathProfiles.CorpseNone;
                        erasedDeath.causeFlags = 0;
                        erasedDeath.variant = EnemyDeathProfiles.VariantDissolve;
                        deathVariantDissolve++;
                        deaths.Add(erasedDeath);
                    }
                    // #205/#212：没有死亡剪辑的同步终局在这里才被扫描看到 —— 身体已在帧末销毁，
                    // 也没有 erase 记录。描述符是 `FinalizeDeath` 的 postfix 在身体还在时装配的，
                    // 这里取走它，这一条移除于是带上权威端自己的死亡事实。
                    else if (finalizedHostDeaths.TryGetValue(kv.Key, out finalized))
                    {
                        finalizedHostDeaths.Remove(kv.Key);
                        deaths.Add(finalized.descriptor);
                        if (finalized.manual) removeBossDeathIds.Add(kv.Key);
                        finalizedDeathPublishes++;
                    }
                    if (kv.Value.displacerImage || (deaths.Count > 0
                        && deaths[deaths.Count - 1].id == kv.Key
                        && (deaths[deaths.Count - 1].flags & EnemyDeathProfiles.FlagDisplacerImage) != 0))
                        enemyLifecycleState.scratchDisplacerImageIds.Add(kv.Key);
                    removeIds.Add(kv.Key);
                    continue;
                }
                bool dead = false;
                try
                {
                    HealthHaver health = a.healthHaver;
                    dead = health != null && health.IsDead;
                    if (!dead && health != null && health.HasHealthBar && !hostBossCandidates.ContainsKey(kv.Key))
                        TrackHostBossState(kv.Key, kv.Value);
                }
                catch { dead = true; }
                if (dead)
                {
                    // #205/#212：这一具的同步终局（`HealthHaver.FinalizeDeath`）已经在本帧扫描之前
                    // 跑过，描述符与它的副作用都记在捕获里 —— 这里只取走，不重装配（装配的副作用
                    // 一具只该发生一次）。走到这里说明 `Destroy` 还没到帧末生效。
                    FinalizedHostDeath finalized;
                    if (finalizedHostDeaths.TryGetValue(kv.Key, out finalized))
                    {
                        finalizedHostDeaths.Remove(kv.Key);
                        removeIds.Add(kv.Key);
                        deaths.Add(finalized.descriptor);
                        if (finalized.manual) removeBossDeathIds.Add(kv.Key);
                        finalizedDeathPublishes++;
                    }
                    else
                    {
                        bool manual;
                        EnemyDeathDescriptor death = AssembleHostDeath(kv.Key, kv.Value, a, out manual);
                        removeIds.Add(kv.Key);
                        if (manual) removeBossDeathIds.Add(kv.Key);
                        deaths.Add(death);
                    }
                    if (IsDisplacerImage(kv.Value, a)) enemyLifecycleState.scratchDisplacerImageIds.Add(kv.Key);
                    // #94：死亡到移除之间，主机还会让尸体继续移动（`IsDead` 之后
                    // `AIActor` 仍写 `m_knockbackVelocity`，#412 量到 5.3 单位）。
                    // 快照只发 `alive`，所以客机永远收不到那一帧 —— 尸体会停在死亡瞬间。
                    // 快照在移除包之前发（见本函数末尾），这一具于是能带出最后一帧位置。
                    // `a.transform` 在对象已销毁时会抛，快照构建没有保护，所以这里先确认还能读。
                    try { Vector3 last = a.transform.position; kv.Value.hostSnapSentAt = -100f; alive.Add(kv); }
                    catch (Exception) { }
                }
                else
                {
                    AIActor live = kv.Value != null ? kv.Value.actor : null;
                    if (kv.Value == null || live == null || live.gameObject == null)
                    {
                        // P3-2 根因：Unity 对象被销毁后 C# 引用仍非 null，旧判据把它当“活体”
                        // ⇒ 主机一直为该 id 发姿态 ⇒ 客户端永远判不出陈旧（幽灵敌人）。
                        scratchPrunedDeadIds.Add(kv.Key);
                        continue;
                    }
                    if (ShouldSyncEnemy(kv.Value, viewportCount)) alive.Add(kv);
                }
            }
            for (int i = 0; i < scratchPrunedDeadIds.Count; i++)
            {
                int prunedId = scratchPrunedDeadIds[i];
                EnemyState pruned;
                if (enemyStates.TryGetValue(prunedId, out pruned) && pruned != null && pruned.displacerImage)
                    enemyLifecycleState.scratchDisplacerImageIds.Add(prunedId);
                if (RemoveEnemyState(prunedId)) hostDeadReplicaPruned++;
                if (!removeIds.Contains(prunedId)) removeIds.Add(prunedId);
                BuryEnemyId(prunedId);
            }
            if (scratchPrunedDeadIds.Count > 0) scratchPrunedDeadIds.Clear();
            for (int i = 0; i < removeIds.Count; i++)
            {
                // R5 (plan 8.2.3): the host captured the guid on the client path
                // but not on its own removal sweep, so it could not answer a
                // directed descriptor request for an owner it had removed
                // itself.  Capture before the state disappears.
                EnemyState removed;
                if (enemyStates.TryGetValue(removeIds[i], out removed) && !string.IsNullOrEmpty(removed.guid))
                    RememberDeadEnemyGuid(removeIds[i], removed.guid);
                RemoveEnemyState(removeIds[i]);
                hostEnemyChildAnimCandidates.Remove(removeIds[i]);
                enemyStatusState.LastSent.Remove(removeIds[i]);
                enemyFormState.LastSent.Remove(removeIds[i]);
                enemyFormState.Skipped.Remove(removeIds[i]);
                lichCosmicsState.lichCosmics.Remove(removeIds[i]);
                RemoveHostBossCandidate(removeIds[i]);
            }

            // [6]=count, then 3B/entry: 2B id + 1B flags (bit0 = manual
            // death-show enemy, the client replays its native death show).
            // Built by the one shared constructor so this and the ENEMY
            // request compensation reply can never drift apart again.
            // The descriptors go out first, in the same tick as the terminals they belong to: a receiver
            // that has the descriptor when the terminal arrives presents the authority's own death, and one
            // that does not falls back to the legacy order and counts it.
            // W-7（2026-09-22，本批同一改动面顺手修）：这里原来按 `/ 9` 估记录数 —— 那是 Rev 45
            // 之前 9 字节记录时代的遗留；记录自 Rev 54 起是 14 字节 ⇒ 单包容量被高估 56%，
            // 一波 ≥83 条死亡就会组出超过 `MaxInnerPayload` 的数据报（信封层整包拒 ⇒ 描述符静默丢）。
            // 按真实记录尺寸 + 包尾 4 字节（W-1 起包尾带流序号）算。
            int maxDeathRecords = (WireProtocol.MaxInnerPayload - DeathStreamWire.DeathHeaderSize
                - DeathStreamWire.StreamSeqSize) / EnemyDeathProfiles.WireRecordSize;
            for (int start = 0; start < deaths.Count; start += maxDeathRecords)
            {
                int count = Math.Min(maxDeathRecords, deaths.Count - start);
                uint deathStreamSeqValue = NextDeathStreamSeq();
                byte[] deathDatagram = BuildEnemyDeathPacket(deaths, start, count, deathStreamSeqValue);
                BroadcastWorldPacket(deathDatagram);
                deathDescriptorsSent += count;
                // W-1：入 recent 环（带 seq，供按水位定向补发）。P3-1 的 6 次盲重发队列已退役 ——
                // 送达由"初始广播 + 环内按缺口补发 + 客户端按序消费"共同保证。
                if (deathDatagram != null)
                {
                    PendingDeathResend recent = new PendingDeathResend();
                    recent.packet = deathDatagram;
                    recent.at = Time.unscaledTime;
                    recent.remaining = 1;
                    recent.seq = deathStreamSeqValue;
                    recentDeathDescriptors.Add(recent);
                    if (recentDeathDescriptors.Count > RecentDeathDescriptorCapacity)
                        recentDeathDescriptors.RemoveAt(0);
                }
            }
            // #94：快照必须先于移除包提交。这一帧的 `alive` 里包含刚判死的那几具
            // （见上面 dead 分支），客机要先把它们的最终位置记进 `EnemyState`，才能让尸体停对地方；
            // 一旦移除包先到，客机会为这个 id 建墓碑，之后所有快照都被 `IsEnemyTombstoned` 丢弃。
            enemyLifecycleState.lastActiveEnemySnapCount = alive.Count;
            enemyLifecycleState.scratchChangedEnemies.Clear();
            SampleAndFilterEnemySnapshots(alive, enemyLifecycleState.scratchChangedEnemies);
            int snapStart = 0;
            while (snapStart < enemyLifecycleState.scratchChangedEnemies.Count)
            {
                int count = PackEnemySnapshotChunkCount(enemyLifecycleState.scratchChangedEnemies, snapStart);
                BroadcastEnemySnapshotChunk(enemyLifecycleState.scratchChangedEnemies, snapStart, count);
                snapStart += count;
            }

            for (int start = 0; start < removeIds.Count; start += 255)
            {
                int count = Math.Min(255, removeIds.Count - start);
                byte[] removalPacket = BuildEnemyRemovalPacket(removeIds, start, count, removeBossDeathIds,
                    enemyLifecycleState.scratchDisplacerImageIds);

                BroadcastWorldPacket(removalPacket);
                // P3-2：登记一次有界重发（与死亡描述符同一条环的形状）。
                PendingDeathResend removalResend = new PendingDeathResend();
                removalResend.packet = removalPacket;
                removalResend.at = Time.unscaledTime + EnemyRemovalResendInterval;
                removalResend.remaining = EnemyRemovalResendCount;
                pendingEnemyRemovals.Add(removalResend);
                if (pendingEnemyRemovals.Count > RecentEnemyRemovalCapacity)
                    pendingEnemyRemovals.RemoveAt(0);
                PendingDeathResend recentRemoval = new PendingDeathResend();
                recentRemoval.packet = removalPacket;
                recentRemoval.at = Time.unscaledTime;
                recentRemoval.remaining = 0;
                recentEnemyRemovals.Add(recentRemoval);
                if (recentEnemyRemovals.Count > RecentEnemyRemovalCapacity)
                    recentEnemyRemovals.RemoveAt(0);
            }

            if (Time.unscaledTime >= enemyLifecycleState.enemyChildPoseTimer)
            {
                enemyLifecycleState.enemyChildPoseTimer = Time.unscaledTime + EnemyChildPoseInterval;
                BroadcastEnemyChildPose(alive);
            }
        }

        private uint NextEnemySnapSeq()
        {
            enemySnapBatchSeq++;
            if (enemySnapBatchSeq == 0u) enemySnapBatchSeq = 1u;
            return enemySnapBatchSeq;
        }

        private float SelectCurrentEnemySnapInterval()
        {
            float now = Time.unscaledTime;
            bool peerCongested = false;
            uint totalLoss = 0u;
            IPeerCongestionProbe congestion = activeTransport as IPeerCongestionProbe;
            foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
            {
                Peer peer = kv.Value;
                if (peer == null || peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout) continue;
                if (congestion != null && congestion.IsPeerCongested(kv.Key)) peerCongested = true;
                if (peer.hasDatagramBaseline) totalLoss += DatagramLossOf(peer);
            }
            if (totalLoss > enemyLifecycleState.lastObservedDatagramLoss)
            {
                enemyLifecycleState.lastObservedDatagramLoss = totalLoss;
                enemyReplicaAdmission.RecordStateBackpressure(now);
            }
            else if (totalLoss < enemyLifecycleState.lastObservedDatagramLoss)
            {
                enemyLifecycleState.lastObservedDatagramLoss = totalLoss;
            }
            return EnemySnapRatePolicy.SelectInterval(enemyLifecycleState.lastActiveEnemySnapCount, now, enemyReplicaAdmission.StateBackpressureAt, peerCongested);
        }

        private static byte ResolveHostClipIndex(EnemyState state, tk2dSpriteAnimation library, tk2dSpriteAnimationClip currentClip)
        {
            if (ReferenceEquals(library, state.hostClipLibrary) && ReferenceEquals(currentClip, state.hostLastClip))
                return state.hostLastClipIdx;
            if (!ReferenceEquals(library, state.hostClipLibrary))
            {
                state.hostClipLibrary = library;
                state.hostLastClip = null;
                state.hostLastClipIdx = 0;
                if (state.hostClipIndexMap == null)
                    state.hostClipIndexMap = new Dictionary<tk2dSpriteAnimationClip, byte>(32);
                else
                    state.hostClipIndexMap.Clear();
                tk2dSpriteAnimationClip[] clips = library.clips;
                int limit = clips.Length < 256 ? clips.Length : 256;
                for (int k = 0; k < limit; k++)
                {
                    tk2dSpriteAnimationClip c = clips[k];
                    if (c != null && !state.hostClipIndexMap.ContainsKey(c))
                        state.hostClipIndexMap[c] = (byte)k;
                }
            }
            byte idx;
            if (!state.hostClipIndexMap.TryGetValue(currentClip, out idx)) idx = 0;
            state.hostLastClip = currentClip;
            state.hostLastClipIdx = idx;
            return idx;
        }

        private static int PackEnemySnapshotChunkCount(List<KeyValuePair<int, EnemyState>> alive, int start)
        {
            int bytes = EnemySnapWire.HeaderSize;
            int count = 0;
            int maxCount = Math.Min(255, alive.Count - start);
            for (int i = 0; i < maxCount; i++)
            {
                EnemyState state = alive[start + i].Value;
                int recSize = EnemySnapWire.RecordSizeFor(state.hostSnapShadow, state.hostSnapHeight,
                    state.hostSnapGunPose, state.hostSnapBeamHold, state.hostSnapClipFps, state.hostSnapTimeScale);
                if (count > 0 && bytes + recSize > WireProtocol.MaxInnerPayload) break;
                bytes += recSize;
                count++;
            }
            return count;
        }

        private void SampleAndFilterEnemySnapshots(List<KeyValuePair<int, EnemyState>> alive,
            List<KeyValuePair<int, EnemyState>> changed)
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < alive.Count; i++)
            {
                EnemyState state = alive[i].Value;
                AIActor a = state.actor;
                Vector3 p = a.transform.position;
                short qx = (short)Mathf.Clamp(Mathf.Round(p.x * 16f), -32000f, 32000f);
                short qy = (short)Mathf.Clamp(Mathf.Round(p.y * 16f), -32000f, 32000f);
                bool flip = false;
                try { flip = a.sprite != null && a.sprite.FlipX; } catch { }
                byte clipIdx = 0, frameIdx = 255;
                float clipFps = 0f;
                try
                {
                    tk2dSpriteAnimator pa = state.animator;
                    if (pa == null || pa.gameObject != a.gameObject)
                    {
                        pa = a.GetComponent<tk2dSpriteAnimator>();
                        if (pa == null) pa = a.GetComponentInChildren<tk2dSpriteAnimator>();
                        state.animator = pa;
                    }
                    if (pa != null && pa.CurrentClip != null && pa.Library != null && pa.Library.clips != null)
                    {
                        clipIdx = ResolveHostClipIndex(state, pa.Library, pa.CurrentClip);
                        int frame = pa.CurrentFrame;
                        if (pa.CurrentClip.wrapMode == tk2dSpriteAnimationClip.WrapMode.Once && !pa.Playing
                            && frame > 0 && frame == pa.CurrentClip.frames.Length) frame--;
                        frameIdx = (byte)Mathf.Clamp(frame, 0, 255);
                        clipFps = pa.ClipFps;
                    }
                }
                catch { }
                bool inactive = !a.gameObject.activeInHierarchy;
                bool hittable = !inactive && a.specRigidbody != null && a.specRigidbody.enabled
                    && a.specRigidbody.CollideWithOthers && !a.IsGone;
                bool visible = a.sprite != null && a.sprite.renderer != null
                    && a.sprite.renderer.enabled && a.sprite.gameObject.activeInHierarchy;
                bool gunDrawn, handDrawn;
                EnemyGunPose weaponPose = SampleAuthorityWeaponRenderBits(state, a, out gunDrawn, out handDrawn);
                byte snapFlags = (byte)((flip ? 1 : 0) | (hittable ? 2 : 0) | (visible ? 4 : 0)
                    | (gunDrawn ? 0 : EnemySnapFlagGunHidden) | (handDrawn ? 0 : EnemySnapFlagHandHidden)
                    | (a.IsGone ? EnemySnapFlagGone : 0) | (inactive ? EnemySnapFlagInactive : 0)
                    | (a.HasBeenEngaged ? EnemySnapFlagEngaged : 0));
                byte shadowSprite = EnemySnapWire.DefaultShadowSprite;
                try
                {
                    GameObject shadowObj = a.ShadowObject;
                    if (shadowObj != state.hostShadowObject)
                    {
                        state.hostShadowObject = shadowObj;
                        state.hostShadowSprite = shadowObj != null ? shadowObj.GetComponent<tk2dBaseSprite>() : null;
                    }
                    tk2dBaseSprite shadowSpriteObj = state.hostShadowSprite;
                    if (shadowSpriteObj != null) shadowSprite = (byte)Mathf.Clamp(shadowSpriteObj.spriteId, 0, 254);
                }
                catch { }
                float height = a.sprite != null ? a.sprite.HeightOffGround : 0f;
                byte beamHold = SampleEnemyBeamHoldActive(state) ? (byte)1 : (byte)0;
                float timeScale = a.LocalTimeScale;

                bool posMoved = qx != state.hostSnapQuantX || qy != state.hostSnapQuantY;
                bool dirty = EnemySnapWire.ShouldMarkDirty(
                    state.hasPublishedPosition, now, state.hostSnapSentAt, EnemyIdleRefreshInterval,
                    posMoved, state.hostSnapMoved,
                    snapFlags, state.hostSnapFlags,
                    clipIdx, state.hostSnapClip,
                    frameIdx, state.hostSnapFrame,
                    shadowSprite, state.hostSnapShadow,
                    beamHold, state.hostSnapBeamHold,
                    height, state.hostSnapHeight,
                    clipFps, state.hostSnapClipFps,
                    timeScale, state.hostSnapTimeScale,
                    weaponPose, state.hostSnapGunPose);
                if (!dirty) continue;

                state.hostSnapSentAt = now;
                state.hostSnapMoved = posMoved;
                state.hostSnapQuantX = qx;
                state.hostSnapQuantY = qy;
                state.hostSnapFlags = snapFlags;
                state.hostSnapClip = clipIdx;
                state.hostSnapFrame = frameIdx;
                state.hostSnapShadow = shadowSprite;
                state.hostSnapBeamHold = beamHold;
                state.hostSnapHeight = height;
                state.hostSnapClipFps = clipFps;
                state.hostSnapTimeScale = timeScale;
                state.hostSnapGunPose = weaponPose;
                state.publishedPosition = p;
                state.hasPublishedPosition = true;
                changed.Add(alive[i]);
            }
        }

        // #205/#212：扫描 `dead` 分支（以及 `FinalizeDeath` 的 postfix）共用的描述符装配。装配带着
        // 副作用 —— 首领孩子的保留、房间击杀账、碎片/骨屑/VFX 的登记、尸体认领、以及各条计数 —— 所以
        // 一具身体只经过这里一次：同步终局的捕获在身体还在时装配，扫描只取走成品，不重跑。
        private EnemyDeathDescriptor AssembleHostDeath(int id, EnemyState state, AIActor a, out bool manual)
        {
            if (!erasedEntities.ContainsKey(id)) RetainBossChildrenForDeath(id, a, false);
            if (a == null) deathPolicyNoActor++;
            // R12（计划 14.4 的"首领数"）：`HealthHaver.IsBoss` 是原生自己的判据
            // （`bossHealthBar != BossBarType.None`），一具身体只会从这里走一次。
            bool wasBoss = false;
            try { wasBoss = a != null && a.healthHaver != null && a.healthHaver.IsBoss; }
            catch { wasBoss = false; }
            if (wasBoss) bossesKilled++;
            // R11（计划 14.4 的"房间"页签）：这一具身体死在哪个房间，就把那次击杀记在那个
            // 房间的账上（首领另记一笔）。权威端在这里已经握着身体与它的 `ParentRoom`。
            if (a != null) RecordEnemyRoomDeath(state, a.healthHaver, wasBoss);
            if (!IsClient && a != null && a.IsMimicEnemy && a.ParentRoom != null)
                PublishNetworkRoom(a.ParentRoom);
            manual = HasManualDeathShow(a);
            // The death's own descriptor, assembled here where the wire id and the actor meet: the
            // direction and cause were recorded by the two hooks above, on this process, from the
            // game's own parameters.
            EnemyDeathDescriptor death = new EnemyDeathDescriptor();
            death.id = id;
            death.angle = EnemyDeathProfiles.AngleUnknown;
            death.cause = 0;
            death.category = 0;
            death.flags = manual ? EnemyDeathProfiles.FlagManualShow : (byte)0;
            if (IsDisplacerImage(state, a)) death.flags |= EnemyDeathProfiles.FlagDisplacerImage;
            death.corpsePolicy = EnemyDeathProfiles.CorpseVisualOnly;
            int deathInstance = a != null && a.gameObject != null
                ? a.gameObject.GetInstanceID() : 0;
            // #205：把这次死亡的原生 actor 实例→线上 id 交给碎片事实捕获（上限 512，含合法 id 0）。
            if (deathInstance != 0) NoteDeathShardOwner(deathInstance, (ushort)id);
            // #318/dragun-spawnbones-debris：同一次死亡扫描把 实例→线上 id 交给骨屑捕获。
            // 骨屑捕获保有独立的死亡实例记账（含 id 0、30 秒），不与碎片表合并。
            if (deathInstance != 0) NoteDeathDropDeathId(deathInstance, id);
            // #368：同一处登记这具身体（含 id 0），死亡剪辑帧事件与死亡控制器的具名 VFX 继续按它转发。
            NoteEnemyVfxDying(id, a);
            if (a != null) TrackHostEnemyChildAnimator((ushort)id, a.EnemyGuid);
            if (deathInstance != 0)
            {
                byte angle;
                if (enemyLifecycleState.hostDeathAngles.TryGetValue(deathInstance, out angle))
                {
                    death.angle = angle;
                    deathAnglesRecorded++;
                }
                else deathAnglesMissing++;
                int cause;
                if (enemyLifecycleState.hostDeathCauses.TryGetValue(deathInstance, out cause))
                {
                    death.cause = (byte)(cause & 0xFF);
                    death.category = (byte)((cause >> 8) & 0xFF);
                }
                enemyLifecycleState.hostDeathAngles.Remove(deathInstance);
                enemyLifecycleState.hostDeathCauses.Remove(deathInstance);
                // R10.3 (plan 13.4.6): the corpse is a *native* fact of this end's own chain.
                // `persistsOnDeath` is not it - no enemy prefab in this build sets that flag
                // (measured over all 257 database entries) - while the game really does register
                // a kickable corpse for an ordinary removal and none for `EraseFromExistence`.
                bool erased = erasedEntities.Remove(id);
                if (erased) deathPolicyEraseHits++;
                // R10.3 (plan 13.4.6 / 13.5 "延迟销毁/交互尸体"): the authority decides from its
                // own world whether this death really left a corpse *the game registers* -
                // `StaticReferenceManager.AllCorpses` is the registry corpse gameplay reads
                // (`CorpseExplodeActiveItem` iterates it), and the native corpse path
                // (`AIActor.ForceDeath`, decompiled 3065-3078) is the only thing that puts an
                // entry there with `DebrisObject.IsCorpse`.  A death that registered one is sent
                // as `CorpseAuthoritative` so every receiver builds the same native corpse
                // instead of a fading clone that can be neither kicked nor eaten.  A scan that
                // cannot answer keeps the previous policy: unknown is never written as the new
                // behaviour.
                bool? nativeCorpse = erased ? false : CorpseExpectedNatively(a);
                bool corpseLeft = nativeCorpse == true;
                if (corpseLeft) enemyLifecycleState.deathPolicyCorpseAuthoritative++;
                // R11：这一具的尸体运动会广播出去，所以在这里把实体 id 与死亡位置记成一条认领，
                // 由尸体同步 tick 在自己的注册表里绑到那一具体的对象上（一具只绑一次）。
                if (corpseLeft && a != null)
                    NoteCorpseClaim((ushort)id, a.transform.position);
                death.corpsePolicy = corpseLeft ? EnemyDeathProfiles.CorpseAuthoritative
                    : nativeCorpse == false ? EnemyDeathProfiles.CorpseNone : EnemyDeathProfiles.CorpseVisualOnly;
                // The cause branch's own inputs, read from the game's objects here: the status the
                // victim carried (`GameActor.IsFrozen`, its running effects) and the variant its
                // own `FreezeOnDeath` controller took.  A receiver that has both can present the
                // timeline the authority really ran instead of always the ordinary one.
                death.causeFlags = NativeStatusFlags(a);
                // 尸体颜色：原生尸体路径给这一具上的色（见 `NativeDeathTint`）。
                NativeDeathTint(a, out death.tintFlags, out death.deathTint);
                if (death.tintFlags != 0) enemyLifecycleState.deathTintCarried++;
                if (death.causeFlags != 0)
                {
                    if ((death.causeFlags & EnemyDeathProfiles.StatusFrozen) != 0) deathStatusFrozen++;
                    if ((death.causeFlags & EnemyDeathProfiles.StatusBurning) != 0) deathStatusBurning++;
                    if ((death.causeFlags & EnemyDeathProfiles.StatusPoisoned) != 0) deathStatusPoisoned++;
                }
                death.variant = erased ? EnemyDeathProfiles.VariantDissolve : NativeDeathVariant(a);
                HealthHaver deathHealth = a.healthHaver;
                tk2dSpriteAnimator deathAnimator = a.spriteAnimator;
                if (death.variant == EnemyDeathProfiles.VariantNormal && deathHealth != null
                    && deathHealth.spawnBulletScript && !string.IsNullOrEmpty(deathHealth.overrideDeathAnimBulletScript)
                    && deathAnimator != null && deathAnimator.CurrentClip != null
                    && ReferenceEquals(deathAnimator.CurrentClip, deathAnimator.GetClipByName(deathHealth.overrideDeathAnimBulletScript)))
                    death.flags |= EnemyDeathProfiles.FlagBulletScriptDeath;
                if (death.variant == EnemyDeathProfiles.VariantNormal && a.HasOverrideDodgeRollDeath
                    && deathAnimator != null && deathAnimator.CurrentClip != null
                    && ReferenceEquals(deathAnimator.CurrentClip, deathAnimator.GetClipByName(a.OverrideDodgeRollDeath)))
                    death.flags |= EnemyDeathProfiles.FlagDodgeRollDeath;
                CaptureCorpsePresentation(a, ref death);
                if (death.variant == EnemyDeathProfiles.VariantFreeze) deathVariantFreeze++;
                else if (death.variant == EnemyDeathProfiles.VariantShatter) deathVariantShatter++;
                else if (death.variant == EnemyDeathProfiles.VariantQuickShatter)
                    deathVariantQuickShatter++;
                else if (death.variant == EnemyDeathProfiles.VariantDissolve) deathVariantDissolve++;
                else deathVariantNormal++;
                if (erased) deathPublishesErased++;
                else if (corpseLeft) { deathPublishesCorpse++; death.flags |= EnemyDeathProfiles.FlagCorpse; }
                // Explosion visuals are emitted only when native Exploder/chain
                // actually spawns the effect. Component presence/death type here
                // is not evidence: PreDeath, animation and canceled paths differ.
            }
            return death;
        }

        private readonly byte[][] enemySnapshotBuffers = new byte[WireProtocol.MaxInnerPayload + 1][];

        private void BroadcastEnemySnapshotChunk(List<KeyValuePair<int, EnemyState>> alive, int start, int n)
        {
            int totalBytes = EnemySnapWire.HeaderSize;
            for (int i = 0; i < n; i++)
            {
                EnemyState state = alive[start + i].Value;
                totalBytes += EnemySnapWire.RecordSizeFor(state.hostSnapShadow, state.hostSnapHeight,
                    state.hostSnapGunPose, state.hostSnapBeamHold, state.hostSnapClipFps, state.hostSnapTimeScale);
            }
            byte[] pkt = enemySnapshotBuffers[totalBytes];
            if (pkt == null) enemySnapshotBuffers[totalBytes] = pkt = new byte[totalBytes];
            uint batchSeq = NextEnemySnapSeq();
            ProjectileWire.WriteUInt32(pkt, 0, Magic);
            pkt[4] = MsgEnemySnap;
            pkt[5] = 0;
            pkt[6] = (byte)n;
            pkt[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(pkt, 8, batchSeq);
            snapChunksSent++;
            int off = EnemySnapWire.HeaderSize;
            for (int i = 0; i < n; i++)
            {
                EnemyState state = alive[start + i].Value;
                off = EnemySnapWire.WriteRecord(pkt, off,
                    (ushort)alive[start + i].Key, state.hostSnapQuantX, state.hostSnapQuantY,
                    state.hostSnapFlags, state.hostSnapClip, state.hostSnapFrame,
                    state.hostSnapShadow, state.hostSnapHeight, state.hostSnapGunPose,
                    state.hostSnapBeamHold, state.hostSnapClipFps, state.hostSnapTimeScale);
                state.sampleSeq = batchSeq;
            }
            BroadcastWorldPacket(pkt);
        }

        // Sequence comparison for one entity, correct across uint wrap-around:
        // the signed difference of the two unsigned values is positive exactly
        // when `incoming` is logically newer than `previous`.
        private static bool IsEnemySampleNewer(uint incoming, uint previous)
        {
            return unchecked((int)(incoming - previous)) > 0;
        }

        private void ApplyEnemySpawnDefinitionPosition(EnemyState state, Vector3 position, uint sequence)
        {
            if (state.hasPositionSeq && !IsEnemySampleNewer(sequence, state.positionSeq)) return;
            float arrivalTime = SampleArrivalTime();
            state.positionSeq = sequence;
            state.hasPositionSeq = true;
            if (state.lastPacket < -50f) state.prev = state.net = position;
            else
            {
                state.prev = state.net;
                state.net = position;
            }
            state.history.Add(position.x, position.y, arrivalTime, sequence);
            state.positionReceivedAt = arrivalTime;
            state.lastPacket = arrivalTime;
            state.lastPoseAt = Time.unscaledTime;
            state.poses++;
        }

        private bool ApplyEnemySnapSample(EnemyState state, EnemySample sample, float arrivalTime)
        {
            if (state.hasSampleSeq && !IsEnemySampleNewer(sample.seq, state.sampleSeq)) return false;
            state.sampleSeq = sample.seq;
            state.hasSampleSeq = true;
            state.lastPoseAt = Time.unscaledTime;
            state.poses++;
            if (!state.hasPositionSeq || IsEnemySampleNewer(sample.seq, state.positionSeq))
            {
                state.positionSeq = sample.seq;
                state.hasPositionSeq = true;
                state.history.Add(sample.x, sample.y, arrivalTime, sample.seq);
                state.positionReceivedAt = arrivalTime;
                if (state.lastPacket < -50f)
                {
                    state.prev = new Vector3(sample.x, sample.y, sample.y);
                    state.net = state.prev;
                }
                else
                {
                    state.prev = state.net;
                    state.net = new Vector3(sample.x, sample.y, sample.y);
                }
            }
            else
            {
                state.prev = state.net;
            }
            state.lastPacket = arrivalTime;
            state.flip = sample.flip;
            state.bodyFrameRewound = state.clipIndex == sample.clip && state.frameIndex != 255 && sample.frame != 255
                && (state.bodyFrameRewound || sample.frame < state.frameIndex);
            state.clipIndex = sample.clip;
            state.clipFps = sample.clipFps;
            state.rootTimeScale = sample.rootTimeScale;
            state.frameIndex = sample.frame;
            state.shadowSprite = sample.shadowSprite;
            state.bodyHeight = sample.height;
            state.gunPose = sample.gunPose;
            state.beamHoldActive = sample.beamHoldActive;
            state.hittable = !state.clientTerminal && sample.hittable;
            state.visible = sample.visible;
            state.gone = state.clientTerminal || sample.gone;
            state.inactive = sample.inactive;
            state.engaged = !state.clientTerminal && sample.engaged;
            state.replica.engaged = state.engaged;
            state.gunHidden = sample.gunHidden;
            state.handHidden = sample.handHidden;
            return true;
        }

        private bool ApplyPendingEnemyPoseAfterSpawn(int id, EnemyState state, GameObject gameObject)
        {
            PendingEnemyPose pose;
            if (!pendingEnemyPoses.TryGetValue(id, out pose)) return false;
            bool applied = false;
            // 建体可能落在两次缓存清理之间，按回放时刻判断待定姿态是否仍有效。
            if (Time.unscaledTime - pose.receivedAt > PendingEnemyPoseSeconds)
                enemyPoseExpiries++;
            else if (!state.hasSampleSeq || IsEnemySampleNewer(pose.seq, state.sampleSeq))
            {
                state.lastPacket = pose.receivedAt;
                state.flip = pose.flip;
                state.clipIndex = pose.clip;
                state.clipFps = pose.clipFps;
                state.rootTimeScale = pose.rootTimeScale;
                state.frameIndex = pose.frame;
                state.shadowSprite = pose.shadowSprite;
                state.bodyHeight = pose.height;
                state.gunPose = pose.gunPose;
                state.beamHoldActive = pose.beamHoldActive;
                state.gunHidden = pose.gunHidden;
                state.handHidden = pose.handHidden;
                state.hittable = !state.clientTerminal && pose.hittable;
                state.visible = pose.visible;
                state.gone = state.clientTerminal || pose.gone;
                state.inactive = pose.inactive;
                state.engaged = !state.clientTerminal && pose.engaged;
                state.replica.engaged = state.engaged;
                state.sampleSeq = pose.seq;
                state.hasSampleSeq = true;
                if (!state.hasPositionSeq || IsEnemySampleNewer(pose.seq, state.positionSeq))
                {
                    state.positionSeq = pose.seq;
                    state.hasPositionSeq = true;
                    state.positionReceivedAt = pose.receivedAt;
                    state.prev = state.net = pose.position;
                    state.history.Add(pose.position.x, pose.position.y, pose.receivedAt, pose.seq);
                    gameObject.transform.position = pose.position;
                }
                else
                {
                    state.prev = state.net;
                }
                ApplyEnemyPresence(state);
                ApplyEnemyVisibility(state);
                applied = true;
            }
            pendingEnemyPoses.Remove(id);
            return applied;
        }

        private EnemySample GetEnemySample(int index)
        {
            while (enemyLifecycleState.enemySamplePool.Count <= index) enemyLifecycleState.enemySamplePool.Add(new EnemySample());
            return enemyLifecycleState.enemySamplePool[index];
        }

        // B1 (plan 6.1): decode the whole datagram into plain data first, then
        // apply.  The decode phase touches no state and no Unity object, so a
        // truncated, reordered or hostile datagram cannot leave a half-applied
        // pose behind; the apply phase drops any record whose per-entity
        // sequence is not newer than the last one applied for that entity.
        private void HandleEnemySnap(byte[] data)
        {
            if (data == null || data.Length < EnemySnapWire.HeaderSize || data[5] != 0)
            {
                ProfileInvalidPacket(MsgEnemySnap);
                snapInvalidCount++;
                return;
            }
            ProfileEntityRecords(data[6]);
            float arrivalTime = SampleArrivalTime();
            int n = data[6];
            uint batchSeq = BitConverter.ToUInt32(data, 8);
            int missing = 0;
            int invalid = 0;
            int stale = 0;
            snapRxCount++;
            if (verboseLogs && snapRxCount % 50 == 1)
                LogBoth("snap rx #" + snapRxCount + ": n=" + n + ", tracked=" + enemyStates.Count +
                        ", hostAck=" + !listenFailed);
            int decoded = 0;
            int off = EnemySnapWire.HeaderSize;
            for (int i = 0; i < n; i++)
            {
                ushort id;
                short qx, qy;
                byte flags, clip, frame, shadowSprite;
                float height, clipFps, timeScale;
                EnemyGunPose gunPose;
                bool beamHold, recordValid, undefined;
                if (!EnemySnapWire.TryReadRecord(data, data.Length, ref off,
                    out id, out qx, out qy, out flags, out clip, out frame,
                    out shadowSprite, out height, out gunPose, out beamHold,
                    out clipFps, out timeScale, out recordValid, out undefined))
                {
                    if (undefined) snapUndefinedFlagCount++;
                    ProfileInvalidPacket(MsgEnemySnap);
                    snapInvalidCount++;
                    return;
                }
                if (!recordValid)
                {
                    if (undefined) snapUndefinedFlagCount++;
                    invalid++;
                    continue;
                }
                EnemySample s = GetEnemySample(decoded);
                s.id = id;
                s.seq = batchSeq;
                s.x = qx / 16f;
                s.y = qy / 16f;
                s.flip = (flags & EnemySnapFlagFlip) != 0;
                s.hittable = (flags & EnemySnapFlagHittable) != 0;
                s.visible = (flags & EnemySnapFlagVisible) != 0;
                s.gone = (flags & EnemySnapFlagGone) != 0;
                s.inactive = (flags & EnemySnapFlagInactive) != 0;
                s.engaged = (flags & EnemySnapFlagEngaged) != 0;
                s.gunHidden = (flags & EnemySnapFlagGunHidden) != 0;
                s.handHidden = (flags & EnemySnapFlagHandHidden) != 0;
                s.clip = clip;
                s.frame = frame;
                s.shadowSprite = shadowSprite;
                s.height = height;
                s.gunPose = gunPose;
                s.beamHoldActive = beamHold;
                s.clipFps = clipFps;
                s.rootTimeScale = timeScale;
                decoded++;
            }
            if (off != data.Length)
            {
                ProfileInvalidPacket(MsgEnemySnap);
                snapInvalidCount++;
                return;
            }
            if (invalid > 0) { ProfileInvalidPacket(MsgEnemySnap); snapInvalidCount += invalid; }
            for (int i = 0; i < decoded; i++)
            {
                EnemySample s = enemyLifecycleState.enemySamplePool[i];
                if (IsEnemyTombstoned(s.id)) continue;
                EnemyState st;
                if (!enemyStates.TryGetValue(s.id, out st) || st.actor == null)
                {
                    PendingEnemyPose pose;
                    bool existed = pendingEnemyPoses.TryGetValue(s.id, out pose);
                    bool stored = true;
                    if (!existed && pendingEnemyPoses.Count >= MaxPendingEnemyPoses)
                    {
                        // Hard bound (plan 7.1): an id that cannot be held is
                        // not queued at all, so the cache never exceeds its cap
                        // between maintenance passes.  The missing ledger below
                        // still carries the request, so a real entity recovers
                        // through the definition reply instead of being lost.
                        enemyPoseRejects++;
                        stored = false;
                    }
                    if (missingEnemyIds.Count >= MaxMissingEnemyIds)
                    {
                        missingEnemyIds.Clear();
                        enemyReplicaRecovery.RecordMissingClear();
                    }
                    if (stored)
                    {
                        if (existed)
                        {
                            if (!IsEnemySampleNewer(s.seq, pose.seq)) { stale++; continue; }
                        }
                        else pose = new PendingEnemyPose();
                        pose.position = new Vector3(s.x, s.y, s.y);
                        pose.receivedAt = arrivalTime;
                        pose.seq = s.seq;
                        pose.flip = s.flip;
                        pose.clip = s.clip;
                        pose.clipFps = s.clipFps;
                        pose.rootTimeScale = s.rootTimeScale;
                        pose.frame = s.frame;
                        pose.shadowSprite = s.shadowSprite;
                        pose.height = s.height;
                        pose.gunPose = s.gunPose;
                        pose.beamHoldActive = s.beamHoldActive;
                        pose.gunHidden = s.gunHidden;
                        pose.handHidden = s.handHidden;
                        pose.hittable = s.hittable;
                        pose.visible = s.visible;
                        pose.gone = s.gone;
                        pose.inactive = s.inactive;
                        pose.engaged = s.engaged;
                        if (existed) ProfileMergedSample();
                        pendingEnemyPoses[s.id] = pose;
                    }
                    if (!EnsureEnemySpawnQueued(s.id))
                    {
                        missing++;
                        missingEnemyIds.Add(s.id);
                    }
                    continue;
                }
                if (!ApplyEnemySnapSample(st, s, arrivalTime)) { stale++; continue; }
            }
            if (stale > 0)
            {
                ProfileStaleSample(stale);
                enemyStaleRejects += stale;
            }
            if (missing > 0)
            {
                enemyLifecycleState.unseenSnapWarnings++;
                if (enemyLifecycleState.unseenSnapWarnings == 1 || enemyLifecycleState.unseenSnapWarnings % 50 == 0)
                    LogBoth("snap: " + missing + "/" + n + " unknown ids, warnings=" + enemyLifecycleState.unseenSnapWarnings);
            }
        }

        private void ApplyEnemyTerminal(EnemyState state, long terminalStarted)
        {
            if (state == null) return;
            bool firstTerminal = !state.clientTerminal;
            state.clientTerminal = true;
            state.hittable = false;
            state.gone = true;
            state.engaged = false;
            if (state.replica != null) state.replica.engaged = false;
            AIActor actor = state.actor;
            if (actor == null) return;
            actor.IsGone = true;
            HideTerminalMuleShadow(state);
            SpeculativeRigidbody body = actor.specRigidbody;
            if (body == null) return;
            body.CollideWithOthers = false;
            body.CollideWithTileMap = false;
            body.Velocity = Vector2.zero;
            body.enabled = false;
            if (!firstTerminal || terminalStarted == 0L) return;
            terminalToCollisionOffMs = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - terminalStarted)
                * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            if (terminalToCollisionOffMs > terminalToCollisionOffMaxMs)
                terminalToCollisionOffMaxMs = terminalToCollisionOffMs;
        }

        private void DiscardPendingEnemyUpdates(int id)
        {
            pendingToadieEvents.Remove(id);
            pendingTransmogrifiedIds.Remove(id);
            pendingEnemySpawnAt.Remove(id);
            pendingEnemyPoses.Remove(id);
            // 仅永久退场释放血量记录。超时解绑后同一 ID 重建仍要拒绝旧包、恢复镜像。
            enemyHealthState.enemyHealthPending.Remove(id);
            enemyHealthState.enemyHealthSeqSeen.Remove(id);
            enemyHealthState.enemyHealthMirrored.Remove(id);
            enemyHealthState.enemyHealthLogAt.Remove(id);
            enemyFormState.Pending.Remove(id);
            enemyFormState.SeqSeen.Remove(id);
            enemyStatusPending.Remove(id);
            enemyStatusSequenceSeen.Remove(id);
        }

        private void HandleEnemyRemove(byte[] data)
        {
            long terminalStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            int n = data[6];
            ProfileEntityRecords(n);
            for (int i = 0, terminalOffset = 8; i < n && terminalOffset + 3 <= data.Length; i++, terminalOffset += 3)
            {
                EnemyState state;
                if (enemyStates.TryGetValue(BitConverter.ToUInt16(data, terminalOffset), out state))
                    ApplyEnemyTerminal(state, terminalStarted);
            }
            int off = 8;
            for (int i = 0; i < n && off + 3 <= data.Length; i++, off += 3)
            {
                int id = BitConverter.ToUInt16(data, off);
                byte flags = data[off + 2];
                EnemyState st;
                bool hadState = enemyStates.TryGetValue(id, out st);
                if (hadState && st != null && (flags & CompanionAdmission.DeathFlagsDisplacerImage) != 0)
                    st.displacerImage = true;
                // #94：尸体位置。主机在判死那一帧把这一具也放进快照（见 `BroadcastEnemySnap` 的
                // dead 分支），所以 `st.net` 已经是它的最终位置；但客机的渲染位置是逐帧插值过去的，
                // 而收包与 tick 不同步 —— 移除包一到就把 actor 销毁/交给死亡重放时，
                // actor 很可能还停在插值中途。这里在交出身体之前把最后一个权威位置写进去，
                // 死亡重放读 `st.actor.transform.position` 时拿到的就是主机停下的地方。
                if (hadState && st != null && st.actor != null && st.actor.gameObject != null)
                {
                    DrawSmoothing.Clear(st.actor);
                    if (st.lastPacket > -50f)
                        try { st.actor.transform.position = st.net; }
                        catch (Exception) { }
                }
                // The terminal descriptor is captured before anything is removed: a
                // late projectile for this owner resolves its template from the guid,
                // never from the (now dead) actor.
                string spawnGuid = hadState ? st.guid : null;
                byte[] deferred = null;
                if (string.IsNullOrEmpty(spawnGuid) && (enemyDefinitionsById.TryGetValue(id, out deferred) || pendingEnemySpawns.TryGetValue(id, out deferred)))
                    spawnGuid = EnemyGuidFromSpawnPacket(deferred);
                if (!hadState && deferred != null && (flags & CompanionAdmission.DeathFlagsSilentRetire) == 0)
                    QueuePendingClientRoomClearTerminal(id, deferred, spawnGuid);
                NoteClientRoomClearTerminal(id, (flags & CompanionAdmission.DeathFlagsSilentRetire) != 0);
                RememberDeadEnemyGuid(id, spawnGuid);
                pendingEnemySpawns.Remove(id);
                DiscardPendingEnemyUpdates(id);
                if (string.IsNullOrEmpty(spawnGuid) && missingEnemyIds.Contains(id))
                {
                    // No resource identity exists for this owner: stop asking
                    // (plan 8.2.6 - a finite error path, not an endless request
                    // loop).  The pending projectile still ends with its own
                    // explicit drop record.
                    missingOwnerDescriptorDrops++;
                }
                missingEnemyIds.Remove(id);
                BuryEnemyId(id);
                DropEnemyFlash(id, hadState ? st.actor : null);
                DropEnemyStatusVfx(id);
                DropReplicaBodyParts(id);
                DropEnemyLaser(id);
                DropMeduziRoot(id);
                DropBossActorVisual(id);
                RestoreLichCosmic(id);
                DropMimicBeam(id);
                DropDaggerReticles(id);
                DropTreadnaughtPresentation(id);
                DropBeholsterCharge(id);
                if ((flags & CompanionAdmission.DeathFlagsSilentRetire) != 0)
                {
                    SilentRetireCompanionReplica(id, st, hadState);
                    continue;
                }
                bool wallDeath = hadState && TryRetainDemonWallDeath(id, st);
                if (wallDeath) DropBossChildren(id, true);
                bool streamedDeath = wallDeath || (hadState && (TryRetainPastSceneTerminal(id, st.actor) || TryBeginBashelliskDeathView(id, st.actor)
                    || TryRetainStreamedBossTerminal(id, st.actor, flags)));
                if (!streamedDeath && !bossChildrenRetirements.ContainsKey(id)) DropBossChildren(id, true);
                RemoveSpectreView(id);
                if (hadState)
                {
                    // #368：先登记这具正在演死亡的身体，主机按死亡映射发来的具名 VFX 才有落点，
                    // 下面死亡剪辑在本地触发的帧事件也据此让位给主机那一条。
                    NoteEnemyVfxDying(id, st != null ? st.actor : null);
                    // The host already played the authoritative death.  A
                    // manual-death-show enemy (flagged) replays its native
                    // staged death sequence; every other replica replays the
                    // clip the authority's own chain selected - from the
                    // descriptor that carried its direction and cause - and
                    // holds the body for that clip's own length.  The state
                    // goes away immediately so no snapshot ever targets the
                    // dying body again.
                    EnemyDeathDescriptor descriptor;
                    bool haveDescriptor = pendingDeathDescriptors.TryGetValue(id, out descriptor);
                    pendingDeathDescriptors.Remove(id);
                    if (!haveDescriptor) deathDescriptorMisses++;
                    st.wireId = (ushort)id;
                    if (!streamedDeath && (flags & DeathFlagsBoss) != 0) ReplayBossDeathShow(st);
                    else if (!streamedDeath && !haveDescriptor)
                    {
                        // P3-2 kept: a terminal with no descriptor must never leave a live body.
                        // Destroying it *here*, though, is what made a descriptor arriving a frame
                        // later worth nothing: the id is already buried, so `HandleEnemyDeath`
                        // writes the descriptor off as a tombstone hit and the end loses the corpse.
                        // The body is therefore held for a short grace with the gameplay terminal
                        // already applied (state removed, damage credited, id buried): a descriptor
                        // inside the window presents the death from it, otherwise `ExpireCorpseGraces`
                        // destroys the body exactly as before.
                        BeginCorpseGrace(id, st);
                    }
                    else if (!streamedDeath) QueueEnemyDeathVisuals(st, descriptor);
                    // #19: Stop looping boss/enemy movement/idle audio on BOTH the replica, GameManager,
                    // AND all authored-audio synthetic emitter GameObjects (0xBF) when boss dies so
                    // Ammoconda / Treadnaught / Helicopter / Door Lord / Beholster / Kill Pillars audio never leaks.
                    if (st != null && st.actor != null && st.actor.gameObject != null)
                    {
                        string stopEvent = null;
                        string stopEvent2 = null;
                        bool boss = st.actor.healthHaver != null && st.actor.healthHaver.IsBoss;
                        if (boss)
                        {
                            if (st.actor.GetComponent<BashelliskHeadController>() != null)
                            {
                                stopEvent = "Stop_BOSS_bashellisk_move_02";
                                stopEvent2 = "Stop_BOSS_bashellisk_move_01";
                            }
                            else if (st.actor.GetComponent<TankTreaderController>() != null)
                            {
                                stopEvent = "Stop_BOSS_tank_move_01";
                                stopEvent2 = "Stop_BOSS_tank_idle_01";
                            }
                            else if (st.actor.GetComponent<HelicopterIntroDoer>() != null)
                            {
                                stopEvent = "Stop_boss_helicopter_loop_01";
                                stopEvent2 = "Stop_State_Volume_Lower_01";
                            }
                            else if (st.actor.GetComponent<MetalGearRatController>() != null)
                            {
                                stopEvent = "Stop_BOSS_RatMech_Wizard_Spell_01";
                                stopEvent2 = "Stop_BOSS_RatMech_Ambience_01";
                            }
                            else if (st.actor.GetComponent<BeholsterController>() != null)
                                stopEvent = "Stop_ENM_deathray_loop_01";
                            else if (st.actor.GetComponent<BossStatueController>() != null)
                                stopEvent = "Stop_ENM_statue_ring_01";
                        }
                        if (stopEvent == null && st.actor.EnemyGuid == "9189f46c47564ed588b9108965f975c9") // Door Lord
                            stopEvent = "Stop_BOSS_doormimic_turn_01";
                        try
                        {
                            if (stopEvent != null)
                            {
                                AkSoundEngine.PostEvent(stopEvent, st.actor.gameObject);
                                if (stopEvent2 != null) AkSoundEngine.PostEvent(stopEvent2, st.actor.gameObject);
                                if (GameManager.HasInstance && GameManager.Instance.gameObject != null)
                                {
                                    AkSoundEngine.PostEvent(stopEvent, GameManager.Instance.gameObject);
                                    if (stopEvent2 != null) AkSoundEngine.PostEvent(stopEvent2, GameManager.Instance.gameObject);
                                }
                            }
                            if (boss)
                                AkSoundEngine.StopAll(st.actor.gameObject);
                            StopClientAuthoredAudioForEnemy((ushort)id, stopEvent, stopEvent2);
                        }
                        catch (Exception) { }
                    }
                    // Ensure Mimic death cleanup runs even on streamedDeath / corpse-grace paths
                    // so client restores out-of-combat speed and removes any leftover chest replica.
                    if (st != null && st.actor != null && st.actor.IsMimicEnemy)
                        HandleClientMimicDeathCleanup(st);
                    // P3-2：无论走了哪条可视化分支，都登记一次**兜底复核**（3s 后仍在且存活 ⇒ 强制销毁）。
                    if (!streamedDeath && !HasCorpseGrace(id))
                        replicaDiscards.Schedule(this, st != null ? st.actor : null);
                    DropClientSpecialEnemyReplica(id);
                    RemoveEnemyState(id);
                }
            }
        }

        private void SilentRetireCompanionReplica(int id, EnemyState st, bool hadState)
        {
            DropBossChildren(id, true);
            RemoveSpectreView(id);
            pendingDeathDescriptors.Remove(id);
            AIActor replica = st != null ? st.actor : null;
            if (replica != null && replica.gameObject != null)
            {
                DropReplicaBodyPartsFor(replica);
                try
                {
                    if (!SpawnManager.Despawn(replica.gameObject))
                        UnityEngine.Object.Destroy(replica.gameObject);
                }
                catch (Exception) { UnityEngine.Object.Destroy(replica.gameObject); }
            }
            else
            {
                // 没有活体（已销毁/未落地）：仍执行关卡内其余按 id 记账的清理。
                DropReplicaBodyParts(id);
            }
            DropClientSpecialEnemyReplica(id);
            if (hadState && RemoveEnemyState(id)) enemyLifecycleState.companionReplicaRetiredClient++;
        }

        // The spawn packet's guid field, read without decoding the rest: the deferred
        // spawn case needs only the identity, and it must not consume the packet.
        private static string EnemyGuidFromSpawnPacket(byte[] packet)
        {
            if (packet == null || packet.Length < 10) return null;
            int guidLen = packet[8];
            if (guidLen == 0 || 9 + guidLen > packet.Length) return null;
            return System.Text.Encoding.ASCII.GetString(packet, 9, guidLen);
        }

        private void TickEnemyGhosts(float dt)
        {
            if (IsClient && corpseGraces.Count > 0) ExpireCorpseGraces();
            replicaDiscards.Tick(this, IsClient, ref replicaDiscardFallbacks);
            if (enemyStates.Count == 0) { TickReplicaBodyParts(); return; }
            enemyLifecycleState.enemyTickLog++;
            if (verboseLogs && enemyLifecycleState.enemyTickLog % 300 == 1)
                LogBoth("enemy tick: driving " + enemyStates.Count + " frozen enemies");
            float interval = EnemySnapInterval;
            enemyLifecycleState.scratchGoneIds.Clear();
            List<int> gone = enemyLifecycleState.scratchGoneIds;
            Rect localViewport;
            bool hasViewport = LocalGameplayViewport(out localViewport);
            float now = Time.unscaledTime;
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
            {
                EnemyState st = kv.Value;
                if (st.actor == null || st.actor.gameObject == null) { gone.Add(kv.Key); continue; }
                st.actor.BeamStatusAmount = Mathf.Max(0f, st.actor.BeamStatusAmount - BraveTime.DeltaTime / 2f);
                float lastSeen = st.lastPacket < -50f ? st.createdAt : st.lastPacket;
                bool parked = now - st.lastPoseAt > EnemyReplicaStaleSeconds
                    && EnemyReplicaParked(st, localViewport, hasViewport);
                if (!st.clientTerminal)
                {
                    // 缓存姿态可能早于创建，首姿态也可能尚未到达。两者都只在解除停放时重启宽限，不改收包时间。
                    if (st.wasParked && !parked) st.unparkedAt = now;
                    st.wasParked = parked;
                    lastSeen = Mathf.Max(lastSeen, Mathf.Max(st.createdAt, st.unparkedAt));
                }
                if (now - lastSeen >= EnemySnapshotTimeout)
                {
                    // 规格 A（用户已裁定采纳）：已收敛出"已唤醒房间 ∪ 任一玩家视口"的活体副本停在原地，
                    // 不销毁也不回收——它只是不再收姿态；一有姿态回来（lastPoseAt 刷新）就自动解除停放。
                    if (parked) continue;
                    // 2026-10-27（客机体验）：整条下行都停了说明是断流，不是这只敌人没了 —— 冻在原地等链路恢复，
                    // 不把屏幕里的敌人删掉再靠 0x14 一只只补回来。链路活着却单独收不到它，才按原规则销毁。
                    // 判定见 EnemyReplicaHeldByOutage（#366：按「断流能解释它的静默」判，不与同一时限比；
                    // 下行静默到 PeerTimeout 即视为掉线，全部冻住等恢复）。
                    if (EnemyReplicaHeldByOutage(now - lastSeen)) { enemyReplicasHeldInOutage++; continue; }
                    DrawSmoothing.Clear(st.actor);
                    UnityEngine.Object.Destroy(st.actor.gameObject);
                    gone.Add(kv.Key);
                    continue;
                }
                if (st.lastPacket < -50f) continue; // no snapshot yet
                ApplyEnemyPresence(st);
                if (st.engaged && !st.sniperWolfChecked && !st.inactive && !st.gone)
                {
                    st.sniperWolfChecked = true;
                    if (st.actor.IdentifierForEffects == AIActor.EnemyTypeIdentifier.SNIPER_TYPE)
                        SendSniperWolfOnEngagement(st);
                }
                Vector3 target = InterpEnemyHistory(st, interval);
                Vector3 cur = st.actor.transform.position;
                float distSq = (cur - target).sqrMagnitude;
                st.actor.transform.position = target;
                if (distSq >= 2.25f)
                {
                    st.smoothVel = Vector2.zero;
                    DrawSmoothing.Clear(st.actor);
                }
                else if (distSq > 0.000004f && dt > 0.0001f)
                {
                    Vector2 expected = (Vector2)cur + st.smoothVel * dt;
                    Vector2 err = expected - (Vector2)target;
                    if (err.sqrMagnitude > 0.0004f)
                        DrawSmoothing.Corrected(st.actor, expected, target);
                    Vector2 stepVel = ((Vector2)target - (Vector2)cur) / dt;
                    st.smoothVel = Vector2.Lerp(st.smoothVel, stepVel, 0.5f);
                }
                else
                {
                    st.smoothVel *= 0.5f;
                }
                if (st.actor.specRigidbody != null && st.actor.specRigidbody.enabled)
                {
                    // P6-1：`Velocity` 每帧归零是廉价的字段写（防止副本自己漂），保留；
                    // 昂贵的是 `Reinitialize()`（重建碰撞体内部状态），它只在**碰撞态真的变化**或
                    // 首次施加时调用。原来每帧每副本都调用，86 个副本就是每帧 86 次纯浪费。
                    //
                    // v4 F.239（P6-1 的回归，"Boss 不同步"的主因）：`Reinitialize()` 同时也是**唯一**把
                    // 刚体内部位置 `m_position` 对齐到 transform 的地方（`decompiled/SpeculativeRigidbody.cs:634`）。
                    // P6-1 之后它只在碰撞态变化时跑 ⇒ 副本的 `m_position` 停在出生点（或上一次碰撞态变化处）：
                    //   ① **42 个 prefab 的刚体带 `ForceAlwaysUpdate=1`**（几乎全部 Boss/小 Boss，资产实测，
                    //      台账 F.239 附清单）——物理引擎对它们**每帧**跑移动步并在收尾写
                    //      `transform.position = m_position`（`decompiled/PhysicsEngine.cs:1263/1706`），
                    //      于是上面插值写好的位置在 `LateUpdate` 又被拽回旧点：客户端的 Boss **钉在出生点**，
                    //      夹具读到的恰是 `出生点 + (1−e^(−16·dt))·(主机位置−出生点)`（run `20260924-084334-184`
                    //      三端按各自帧时逐位吻合）；
                    //   ② 其余副本的**命中盒**（`PixelCollider.Position` 由 `m_position` 推出）停在旧点 ⇒ 本端子弹
                    //      打的是看不见的旧位置。
                    // 修法：副本的位置只归网络插值管 —— 关掉 `ForceAlwaysUpdate`（零速度刚体从此不进移动步、
                    // 不再回写 transform），并在副本**真的移动过**（≥ 半像素）时照原生 `Reinitialize()` 把刚体
                    // 对齐到新位置（静止副本零开销，保住 P6-1 的初衷）。
                    SpeculativeRigidbody body = st.actor.specRigidbody;
                    body.CollideWithOthers = st.hittable;
                    body.Velocity = Vector2.zero;
                    if (body.ForceAlwaysUpdate)
                    {
                        body.ForceAlwaysUpdate = false;
                        replicaForceUpdateCleared++;
                    }
                    bool collisionChanged = !st.collisionPrimed || st.collideWithOthers != st.hittable;
                    Vector2 bodyAt = body.Position.UnitPosition;
                    Vector3 drawnAt = st.actor.transform.position;
                    bool bodyStale = Mathf.Abs(drawnAt.x - bodyAt.x) >= ReplicaBodyResyncEpsilon
                        || Mathf.Abs(drawnAt.y - bodyAt.y) >= ReplicaBodyResyncEpsilon;
                    if (collisionChanged || bodyStale)
                    {
                        st.collisionPrimed = true;
                        st.collideWithOthers = st.hittable;
                        body.Reinitialize();
                        if (collisionChanged) replicaReinitializes++;
                        else replicaBodyResyncs++;
                    }
                }
                tk2dBaseSprite spr = null;
                try { spr = st.actor.sprite; } catch { }
                if (spr != null && spr.FlipX != st.flip) spr.FlipX = st.flip;
                // E2: body animation applied on the frozen sprite (its own
                // animator stays disabled).  The native animator applies the
                // frame's collection and sprite id as a pair
                // (tk2dSpriteAnimator.cs:1128); applying only the id showed a
                // wrong or blank body whenever the clip crossed collections.
                ApplyEnemyBodyFrame(kv.Key, st, spr);
                ApplyEnemyVisibility(st);
                MeasureReplicaPresentation(spr, st);
            }
            // 多部件 Boss 的补件跟随（纯视觉，见 `EtgMultiplayerReplicaParts.cs`）。
            TickReplicaBodyParts();
            for (int i = 0; i < gone.Count; i++)
            {
                // 首包只记序号，不会进入 TickEnemyFlash 的播放列表。重建时须重新建立基线。
                DropEnemyFlash(gone[i], null);
                DropEnemyStatusVfx(gone[i]);
                DropEnemyLaser(gone[i]);
                DropMeduziRoot(gone[i]);
                DropBossActorVisual(gone[i]);
                RestoreLichCosmic(gone[i]);
                DropMimicBeam(gone[i]);
                DropDaggerReticles(gone[i]);
                DropTreadnaughtPresentation(gone[i]);
                DropBeholsterCharge(gone[i]);
                DropBossChildren(gone[i], true);
                RemoveSpectreView(gone[i]);
                DropReplicaBodyParts(gone[i]);
                DropClientSpecialEnemyReplica(gone[i]);
                RemoveEnemyState(gone[i]);
            }
        }

        // v4 F.239：因"副本移动过"而对齐刚体的次数 / 清掉 `ForceAlwaysUpdate` 的副本数（有界计数，打在 [diag]）。
        private long replicaBodyResyncs, replicaForceUpdateCleared;
        // 半像素：刚体命中盒按像素取整（`Position.PixelPosition`），小于半像素的偏差对命中与绘制都不可见。
        private const float ReplicaBodyResyncEpsilon = 1f / 32f;

        private void ClearEnemyDummiesRoomCache()
        {
            enemyReplicaAdmission.InvalidateDummyRoomFrame();
            enemyLifecycleState.enemyDummiesRoom = null;
            enemyLifecycleState.enemyDummiesRooms = null;
        }

        private void ClearEnemies()
        {
            RefreshReplicaAimTargets(null);
            ClearEnemyDummiesRoomCache();
            localPoseRefs.ClearRefs();
            DrawSmoothing.ClearAll();
            reconnectWait.Clear(this);
            shooterContactCue.Clear();
            ForceCleanupCheeseWheel(null, null);
            ClearCheeseSuckVisualPool();
            activeEffectsState.cheeseConsumedEnemies.Clear();
            ClearCoopPastDuel();
            playerDustCaptures.Clear();
            playerDustOwner = null;
            playerDustSequenceGate.Reset();
            consumablePickupVfxGate.Reset();
            ClearCompatAttachedVfx();
            ResetCompatWorldPointVfxState(false);
            ClearSuperhotClock();
            ClearAuthoredAudioCapture();
            ClearAuthoredAudioTransport();
            enemyScriptAudioPerId.Clear();
            enemyLifecycleState.exiledActors.Clear();
            ClearExitState();
            ClearMasteryAndHiddenFloorState();
            ClearRemoteTargets();
            ClearProjectileState();
            ClearEnemyLaserSights();
            ClearMimicBeams();
            ClearEnemyBeamHolds();
            ClearDragunIntroCaptures();
            ClearDragunIntroStreams();
            ClearCannonbalrogSmokeCaptures();
            ClearCannonbalrogSmokeStreams();
            ClearCannonbalrogSmokeSender();
            ClearDaggerReticles();
            ClearTreadnaughtPresentation();
            ClearBeholsterCharge();
            ClearBabyDragun();
            ClearEnemyVfx();
            ClearReinforcementVfx();
            ClearEnemyChildAnimator();
            ClearEnemySubPartsState();
            ClearEnemyDeathDrop();
            ClearEnemyShardFx();
            ClearEnemyForm();
            ClearEnemyTransmogrify();
            ClearStatusCrystals();
            ClearKeybulletFades();
            ClearEnemyExplosionVisuals();
            ClearCompatExploderVfx();
            ClearFuselierTraps();
            ClearBashelliskDeathCaptures();
            ClearDemonWallDeathCaptures();
            ClearDemonWallDeathStreams();
            ClearStatueEyeGlow();
            ClearRocketState();
            ClearMinigameAuthority(true);
            ClearBossState();
            ClearBossAssemblies();
            ClearDoorLordScene();
            ClearNetworkRooms();
            ClearEnvironmentState();
            ClearMovingHazards();
            ClearMineCartState();
            ClearSpectreState();
            ClearPlayerNames();
            ClearPickupState();
            ClearBlankTransactions();
            ResetNpcGunActions();
            ClearActiveItemState();
            ClearCheeseWheelLeaseState();
            ClearBigShotgunPresentation();
            ClearInstantSlow();
            HideSettlement();
            // 敌人状态（待定记录 + 上次发过的样本 + 挂在敌人身上的状态 VFX）同样是楼层级，
            // 必须在客户端销毁 enemyStates 里的 AIActor 之前回收，避免池化 stunVfx 随父对象销毁。
            ResetEnemyStatusState();
            if (IsClient)
            {
                foreach (KeyValuePair<int, EnemyState> kv in enemyStates)
                {
                    if (kv.Value.actor != null)
                        try { UnityEngine.Object.Destroy(kv.Value.actor.gameObject); } catch { }
                }
            }
            foreach (KeyValuePair<int, EnemyState> kv in enemyStates) kv.Value.history.Clear();
            DropAllReplicaBodyParts();
            ClearEnemyStates();
            enemyDefinitionsById.Clear();
            ClearReplicaStackViews();
            erasedEntities.Clear();
            // #370：终局捕获候选是楼层/会话作用域的暂存，不是历史。它只在扫描取走之前替一条已经
            // 装配好的描述符占位（同层内没被取走的由 TTL 过期，见 `PruneFinalizedHostDeaths`）；
            // 而 `nextEnemyId` 会在本方法末尾归零、id 在新楼层重新分配，捕获若跨层留下就会落到
            // 新楼层同号的敌人身上。所以这里与 `enemyStates` 一起丢弃，capture/sweep 的取用方式不变。
            finalizedHostDeaths.Clear();
            ClearEnemyChildPoseState();
            pendingEnemySpawns.Clear();
            pendingEnemySpawnAt.Clear();
            pendingClientRoomClearBirths.Clear();
            pendingClientRoomClearTerminals.Clear();
            pendingClientRoomClearKeys.Clear();
            networkRoomLedger.ResetClientRoomEvidence();
            pendingEnemyPoses.Clear();
            missingEnemyIds.Clear();
            removedEnemyIds.Clear();
            replicaDiscards.Clear();
            ClearCorpseGraces();
            // The evicted-tombstone memory is floor/session scoped as well;
            // a new floor's ids start over, so keeping the filter would reject
            // legitimate new spawns.  F5: the exact dead-id ledger is floor
            // scoped the same way.
            enemyReplicaRecovery.ResetFloorEvictions();
            exactDeadEnemyIds.Clear();
            deadEnemyGuids.Clear();
            silentRetiredEnemyIds.Clear();
            companionAdmissionGeneration++;
            ClearDeathFx();
            ClearPlayerCigarette();
            ClearPlayerDownwellAfterImage();
            ClearPlayerBurnBurst();
            ClearPlayerCosmic();
            ClearCompatPersistentVisuals();
            ClearPlayerBattleStandard();
            ClearPlayerRageFace();
            ClearPlayerJetpack();
            ClearGunLight();
            ClearTalkingGun();
            ClearBlackHolePresentation();
            ClearInstantSingleVisual();
            ClearCompatProjectileImpactVfx();
            // 尸体同步状态（认领/绑定/跟随者/移除墓碑）也是楼层级：换层或重开之后不许跟着进新楼层。
            ResetCorpseState("floor or session reset");
            // #240：血量镜像的逐实体表（上次发过的值/已见的序号/待定读数/日志节流）同样是楼层级。
            ResetEnemyHealthState();
            // #207：子相位通道的待定记录/日志节流也是楼层级（逐实体字段随 EnemyState 一起清）。
            ResetEnemyChildAnimState();
            // #196：eyes 子相位通道的逐实体表/待定读数/限流时间同样是楼层级。
            ResetEnemyChildAnimationState();
            // #77：侍从落杖/掉帽的去重表也按线上 id 记，必须与 `nextEnemyId` 归零同处清空。
            ResetBulletKingToadieState();
            // P5-26：Jammed 的镜像表/判定上下文/重发环也是楼层级（`nextEnemyId` 在同一处归零）。
            ResetJammedState("floor or session reset");
            // P5-5：LotJ 的 present/镜像/上报重发环同样是楼层级（原生 `Dungeon.CurseReaperActive`
            // 也是每个新 `Dungeon` 实例的字段，见 `decompiled/DungeonAutoLoader.cs:7-10`）。
            ResetLordOfTheJammedState("floor or session reset");
            enemyReplicaRecovery.ResetRecovery();
            ClearPendingEnemyHits();
            ClearDeferredHostHits();
            nextEnemyId = 0;
            currentRoomSealSnapshot.ClearOnEnemyReset();
            // Coins are floor-scoped world state: leaving a floor, restarting
            // or leaving the session clears them.  Established income already
            // lives in the ledger and survives (plan 3.6).
            ClearWorldCoins();
            // Goop primitives are floor state as well: the journal, the
            // watermark and any queued resend die with the floor.
            ClearGoopState();
            // P3-1: queued death-descriptor retransmissions name the floor's enemies.
            ClearDeathDescriptorResends();
            playerProjectileTargets.Clear();
            playerMeleeTargets.Clear();
            companionTargets.Clear();
            clientItemReplicaTargets.Clear();
            occDiagRoomBlack.Clear();
            occDiagRoomMapped.Clear();
            occDiagRooms.Clear();
            roomEventsLogged.Clear();
            enemyBodyDiagReported.Clear();
            viewportRejectLogAt.Clear();
            viewportGateLogAt.Clear();
            environmentState.environmentLogLast.Clear();
            chestCarryLogLast.Clear();
            environmentState.logSuppression.ResetAfterChestClear(chestCarryFloorPlan.ClearSuppressedLogs());
        }
    }
}
#endif
