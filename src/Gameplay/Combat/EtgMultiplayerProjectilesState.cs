using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerProjectilesState
    {
        // Keep field initializers in declaration order across all five projectile roles.
        internal readonly Dictionary<AIBulletBank, int> enemyScriptOwners = new Dictionary<AIBulletBank, int>();
        internal readonly Dictionary<GameObject, Projectile> bankProjectileComponents = new Dictionary<GameObject, Projectile>();
        internal AIBulletBank inspectedBank;
        internal ForgeHammerController bankHammer;
        internal BossStatuesController bankStatue;

        internal readonly Dictionary<uint, EtgMultiplayerPlugin.NetworkProjectile> hostProjectiles = new Dictionary<uint, EtgMultiplayerPlugin.NetworkProjectile>();
        internal readonly Dictionary<uint, EtgMultiplayerPlugin.NetworkProjectile> remoteProjectiles = new Dictionary<uint, EtgMultiplayerPlugin.NetworkProjectile>();
        internal readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        internal readonly HashSet<int> meduziBankCaptureLogs = new HashSet<int>();
        internal readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        internal readonly Dictionary<uint, EtgMultiplayerPlugin.NetworkProjectile> pendingProjectiles = new Dictionary<uint, EtgMultiplayerPlugin.NetworkProjectile>();
        internal HashSet<uint> removedProjectileIds = new HashSet<uint>();
        // #920 已替代下述 #70 旧策略：可靠 remove 对未知 id 也落永久墓碑，直至清层。
        // #70 momus-70 B 判定（2026-10-20）：0x31 remove 是 ReliableNoNagle、0x30 create 快照是
        // UnreliableNoDelay；短命节点只活 3-4 tick（50-66ms），它的 create 可能晚于 remove 到达。
        // 原实现在确认「这个 id 本端是否真的收到过」之前就写永久墓碑（DestroyRemoteProjectile），
        // 于是从没创建过的 id 被永久毒化：快照被跳过、create 被拒绝，晚到的 create 永远丢。修法：
        // remove 只对「本端确实收到过（活/待建）」的 id 落永久墓碑；未知 id 只记入有界的 late-create
        // 标记（带 2s 超时、256 上限），让晚到 create 恢复一次；id 不复用，永久墓碑仍用于已知 id。
        internal readonly Dictionary<uint, float> lateCreateProjectileIds = new Dictionary<uint, float>();
        internal readonly Queue<uint> lateCreateProjectileOrder = new Queue<uint>();

        // #70 可观测计数（B 端证据发布，供核墓碑毒化是否消失）：
        // tombstoneSkips=快照因永久墓碑被跳过；createTombstoneSkips=create 因永久墓碑被拒；
        // unknownRemovals=remove 落在从未创建过的 id 上；lateCreateAttempted=带标记的快照记录数
        // （只是尝试，随后可能被 kind/队列/模板拒绝）；lateCreateRecovered=**实际创建成功**的恢复数
        // （只在 pending pass 创建成功处计数，momus-70b）；lateCreateExpired=带标记但超时未恢复数。
        internal long projectileTombstoneSkips, projectileLateCreateAttempted;

        private readonly ProjectileReplicaMetricsCore replicaMetrics = new ProjectileReplicaMetricsCore();

        private sealed class ProjectileReplicaMetricsCore
        {
            private long projectileCreateTombstoneSkips, projectileUnknownRemovals;
            private long projectileLateCreateRecovered, projectileLateCreateExpired;
            private long ownerResourceIndexSize;
            private float trapAuthoritySeenAt;
            private long enemyBulletTemplateResources, enemyBulletTemplateLiveRefs, enemyBulletTemplatePendingRefs;

            internal long CreateTombstoneSkips { get { return projectileCreateTombstoneSkips; } }
            internal long UnknownRemovals { get { return projectileUnknownRemovals; } }
            internal long LateCreateRecovered { get { return projectileLateCreateRecovered; } }
            internal long LateCreateExpired { get { return projectileLateCreateExpired; } }
            internal long OwnerIndexSize { get { return ownerResourceIndexSize; } }
            internal float TrapAuthoritySeenAt { get { return trapAuthoritySeenAt; } }
            internal long TemplateResources { get { return enemyBulletTemplateResources; } }
            internal long TemplateLiveRefs { get { return enemyBulletTemplateLiveRefs; } }
            internal long TemplatePendingRefs { get { return enemyBulletTemplatePendingRefs; } }

            internal void RecordCreateTombstoneSkip() { projectileCreateTombstoneSkips++; }
            internal void RecordUnknownRemoval() { projectileUnknownRemovals++; }
            internal void RecordLateCreateRecovery() { projectileLateCreateRecovered++; }
            internal void RecordLateCreateExpiry() { projectileLateCreateExpired++; }
            internal void ObserveTrapAuthority() { trapAuthoritySeenAt = Time.unscaledTime; }
            internal void SampleOwnerIndex(int owners) { ownerResourceIndexSize = owners; }

            // Samples replace the previous view; shared templates can have many references.
            internal void SampleTemplates(int resources, int liveRefs, int pendingRefs)
            {
                enemyBulletTemplateResources = resources;
                enemyBulletTemplateLiveRefs = liveRefs;
                enemyBulletTemplatePendingRefs = pendingRefs;
            }

            // Floor teardown interleaves these resets with clearing the underlying maps.
            internal void ResetRemovalEvents()
            {
                projectileCreateTombstoneSkips = 0;
                projectileUnknownRemovals = 0;
            }

            internal void ResetLateCreateEvents()
            {
                projectileLateCreateRecovered = 0;
                projectileLateCreateExpired = 0;
            }

            internal void ResetOwnerIndex() { ownerResourceIndexSize = 0; }
            internal void ResetTrapAuthority() { trapAuthoritySeenAt = 0f; }

            internal void ResetTemplates()
            {
                enemyBulletTemplateResources = 0;
                enemyBulletTemplateLiveRefs = 0;
                enemyBulletTemplatePendingRefs = 0;
            }
        }

        internal long projectileCreateTombstoneSkips { get { return replicaMetrics.CreateTombstoneSkips; } }
        internal long projectileUnknownRemovals { get { return replicaMetrics.UnknownRemovals; } }
        internal long projectileLateCreateRecovered { get { return replicaMetrics.LateCreateRecovered; } }
        internal long projectileLateCreateExpired { get { return replicaMetrics.LateCreateExpired; } }

        internal void RecordCreateTombstoneSkip() { replicaMetrics.RecordCreateTombstoneSkip(); }
        internal void RecordUnknownRemoval() { replicaMetrics.RecordUnknownRemoval(); }
        internal void RecordLateCreateRecovery() { replicaMetrics.RecordLateCreateRecovery(); }
        internal void RecordLateCreateExpiry() { replicaMetrics.RecordLateCreateExpiry(); }
        internal void ObserveTrapAuthority() { replicaMetrics.ObserveTrapAuthority(); }
        internal void SampleOwnerIndex() { replicaMetrics.SampleOwnerIndex(ownerResourceKeys.Count); }
        internal void SampleTemplates(int liveRefs, int pendingRefs)
        {
            replicaMetrics.SampleTemplates(enemyBulletTemplates.Count, liveRefs, pendingRefs);
        }

        internal void ResetRemovalEvents() { replicaMetrics.ResetRemovalEvents(); }
        internal void ResetLateCreateEvents() { replicaMetrics.ResetLateCreateEvents(); }
        internal void ResetOwnerIndex() { replicaMetrics.ResetOwnerIndex(); }
        internal void ResetTrapAuthority() { replicaMetrics.ResetTrapAuthority(); }
        internal void ResetTemplates() { replicaMetrics.ResetTemplates(); }

        internal readonly HashSet<Projectile> watchedProjectiles = new HashSet<Projectile>();
        internal readonly Dictionary<AIShooter, Action<Projectile>> projectileShooterHooks = new Dictionary<AIShooter, Action<Projectile>>();
        internal readonly HashSet<string> unknownProjectileTemplates = new HashSet<string>();

        private readonly ProjectileRescanCore projectileRescan = new ProjectileRescanCore();

        private sealed class ProjectileRescanCore
        {
            private const int EnemyRescanVisitBudget = 256;
            private const int EnemyRescanLookupBudget = 32;
            private int enemyRescanFrame = -1, enemyRescanCursor, enemyRescanVisits, enemyRescanLookups;
            private float nextCorpseCollectionScan;

            internal void BeginFrame(int frame)
            {
                if (enemyRescanFrame == frame) return;
                enemyRescanFrame = frame;
                enemyRescanVisits = enemyRescanLookups = 0;
            }

            internal int TakeIndex(int count)
            {
                if (count == 0 || enemyRescanVisits >= EnemyRescanVisitBudget
                    || enemyRescanLookups >= EnemyRescanLookupBudget) return -1;
                if (enemyRescanCursor >= count) enemyRescanCursor = 0;
                return enemyRescanCursor++;
            }

            // Indexing advances the cursor; only a completed read counts as a visit.
            internal void RecordVisit() { enemyRescanVisits++; }
            internal void RecordLookup() { enemyRescanLookups++; }

            internal bool TryBeginCorpseScan()
            {
                if (Time.unscaledTime < nextCorpseCollectionScan) return false;
                nextCorpseCollectionScan = Time.unscaledTime + 0.25f;
                return true;
            }

            internal void ResetCorpseScan() { nextCorpseCollectionScan = 0f; }

            internal void ResetEnemyScan()
            {
                enemyRescanFrame = -1;
                enemyRescanCursor = enemyRescanVisits = enemyRescanLookups = 0;
            }
        }

        internal void BeginEnemyRescan(int frame) { projectileRescan.BeginFrame(frame); }
        internal int TakeEnemyRescanIndex(int count) { return projectileRescan.TakeIndex(count); }
        internal void RecordEnemyRescanVisit() { projectileRescan.RecordVisit(); }
        internal void RecordEnemyRescanLookup() { projectileRescan.RecordLookup(); }
        internal bool TryBeginCorpseScan() { return projectileRescan.TryBeginCorpseScan(); }
        internal void ResetCorpseScan() { projectileRescan.ResetCorpseScan(); }
        internal void ResetEnemyRescan() { projectileRescan.ResetEnemyScan(); }

        // Reused by the per-tick sync pass instead of allocating every cycle.
        internal readonly List<uint> scratchRemovedProjectiles = new List<uint>();
        internal readonly List<EtgMultiplayerPlugin.NetworkProjectile> scratchLiveProjectiles = new List<EtgMultiplayerPlugin.NetworkProjectile>();
        internal readonly List<uint> scratchPendingProjectileIds = new List<uint>();
        internal readonly List<uint> scratchExpiredProjectileIds = new List<uint>();
        internal readonly List<EtgMultiplayerPlugin.NetworkProjectile> scratchRemoteProjectileStates = new List<EtgMultiplayerPlugin.NetworkProjectile>();
        internal readonly List<EtgMultiplayerPlugin.NetworkProjectile> scratchSingleHostProjectile = new List<EtgMultiplayerPlugin.NetworkProjectile>(1);
        internal readonly List<Rigidbody2D> scratchProjectileRigidbodies = new List<Rigidbody2D>();
        internal readonly List<MonoBehaviour> scratchProjectileBehaviours = new List<MonoBehaviour>();
        internal readonly List<Renderer> scratchProjectileRenderers = new List<Renderer>();
        internal readonly List<Collider> scratchProjectileColliders = new List<Collider>();
        internal readonly Stack<EtgMultiplayerPlugin.PreparedHideState> preparedHidePool = new Stack<EtgMultiplayerPlugin.PreparedHideState>();
        internal readonly byte[][] projectileChunks = new byte[EtgMultiplayerPlugin.MaxProjectileSnapshotRecords + 1][];
        internal readonly byte[][] packedProjectileChunks = new byte[(EtgMultiplayerPlugin.ProjectileHeaderSize + EtgMultiplayerPlugin.MaxProjectileSnapshotRecords * EtgMultiplayerPlugin.ProjectileRecordSize) / 4 + 1][];
        internal readonly byte[] projectileRemovePacket = new byte[12];
        internal readonly byte[] projectileImpactPacket = new byte[28];
        internal readonly byte[] projectileExplosionPacket = new byte[44];
        internal bool remoteProjectileTickActive;
        internal Comparison<uint> pendingProjectileOrder;
        internal uint nextProjectileId;
        internal uint projectileSequence;
        internal float projectileSendTimer;
        internal long projectileSnapshotsReceived;
        // #246：0x30 的源时钟 offset 按 host 单份（前 8 包取 min、之后常数），以及精确门拒绝计数。
        internal SourceOffsetEstimator projectileSourceOffset;
        internal long projectileSnapshotShapeRejected;
        // 陷阱/建筑类炮塔弹丸：本端内容指纹索引 + 权威/抑制/重放读数。
        internal readonly Dictionary<uint, Projectile> trapBulletTemplates = new Dictionary<uint, Projectile>();
        internal float trapBulletIndexNextScanAt;
        internal float trapAuthoritySeenAt { get { return replicaMetrics.TrapAuthoritySeenAt; } }
        internal long trapBulletIndexScans, trapBulletIndexEntries, trapBulletIndexMisses;
        internal long hostTrapShots, clientTrapSuppressed, clientTrapReplicas;
        // 逐发 fail-open：窗口开着但本端解析不出这一发 ⇒ 不抑制（宁可多一发，不要炮塔空转）。
        internal long clientTrapSuppressSkipped;
        internal float trapAuthorityLogAt;
        internal readonly Dictionary<string, float> trapAuthorityLogLast = new Dictionary<string, float>();
        internal long trapAuthorityLogSuppressed;
        // #73：ProjectileTrapController 的机关弹走它自己的 ProjectileModule，Owner=null 且没有
        // AIBulletBank，既到不了 EnemyBankProjectileCreated 也过不了 CaptureEnemyProjectile；它的
        // TriggerTrap 会同步调 SpawnManager.SpawnProjectile（decompiled/ProjectileTrapController.cs:33-58）。
        // 因此在这个入口置 host 上下文，用同一次调用内的 spawn 后缀捕获真实对象，再复用既有
        // TrapOwnerFamily 通道（kind=0 + 内容指纹）登记广播；客户端索引追加同一模块的弹 prefab。
        // 不改 kind/接收校验/0x30/0x31/Revision，也不做客户端本地抑制（D6 修订）。
        internal int trapModuleShotDepth;
        internal int trapModuleShotFrame = -1;
        internal readonly List<Projectile> trapModuleShotSpawns = new List<Projectile>();
        internal readonly List<GameObject> trapModuleShotPrefabs = new List<GameObject>();
        internal readonly List<uint> trapModuleShotHashes = new List<uint>();
        internal long hostTrapModuleShots, clientTrapModuleReplicas;

        internal readonly Dictionary<uint, byte> trapBulletKinds = new Dictionary<uint, byte>();

        internal readonly BirthBatchPlan birthBatchPlan = new BirthBatchPlan();
        internal readonly EtgMultiplayerPlugin.BirthBatchMember[] birthSlots = new EtgMultiplayerPlugin.BirthBatchMember[BirthGroupPolicy.MaxGroupMembers];
        internal readonly List<EtgMultiplayerPlugin.BirthBatchMember> birthBatchMembers = new List<EtgMultiplayerPlugin.BirthBatchMember>(BirthGroupPolicy.MaxGroupMembers);
        internal readonly List<EtgMultiplayerPlugin.BirthBatchMember> scratchBirthBatchMembers = new List<EtgMultiplayerPlugin.BirthBatchMember>(BirthGroupPolicy.MaxGroupMembers);
        internal readonly Dictionary<uint, EtgMultiplayerPlugin.NetworkProjectile> preparedProjectiles = new Dictionary<uint, EtgMultiplayerPlugin.NetworkProjectile>();
        internal readonly Dictionary<Projectile, uint> preparedProjectileIds = new Dictionary<Projectile, uint>();
        internal readonly Dictionary<uint, EtgMultiplayerPlugin.PreparedHideState> preparedHideStates = new Dictionary<uint, EtgMultiplayerPlugin.PreparedHideState>();
        internal readonly BirthGroupLedger birthGroupLedger = new BirthGroupLedger(!EtgMultiplayerPlugin.birthGroupOff);
        internal readonly List<uint> scratchBirthGroupKeys = new List<uint>();
        internal readonly List<uint> scratchBirthGroupMemberIds = new List<uint>();
        // #266 W2：Tick 取淘汰成员 id 的复用列表，避免每帧分配。
        internal readonly List<uint> scratchEvictedMemberIds = new List<uint>();

        internal readonly List<EtgMultiplayerPlugin.NetworkProjectile> scratchBirthGroupStates = new List<EtgMultiplayerPlugin.NetworkProjectile>();
        internal readonly byte[] birthGroupSealScratch = new byte[BirthGroupPolicy.SealPacketSize];
        internal readonly BirthGroupTraceRow[] birthGroupTraceRows = new BirthGroupTraceRow[EtgMultiplayerPlugin.BirthGroupTraceCapacity];
        internal int birthGroupTraceHead, birthGroupTraceCount;
        internal float birthGroupDiagAt;
        internal bool birthGroupScanCapture;
        // 发送侧计数（[diag] birthgroup send= 1s 汇总 + native 回执）
        internal long birthGroupBatchesSent, birthGroupMembersSent, birthGroupPacketsSent;
        internal long birthGroupSealsSent, birthGroupBytesSent, birthGroupMaxBatch, birthGroupLateCaptures;
        internal long birthGroupFlushFailures, birthGroupFlushAbandoned, birthGroupFallbackFlushes;
        internal long birthGroupOversizeSplits;
        internal float birthGroupLastBatchMillis;
        // 接收侧计数（封口/组/准备/提交/降级，全部与 missing 分账）
        internal long birthGroupSealsReceived, birthGroupSealsRejected, birthGroupSealLateIgnored;
        internal long birthGroupPrepareFailures, birthGroupPrepareSpreadFrames;
        internal long birthGroupOrphanPreparedMissingProjectiles, birthGroupOrphanPreparedNullStates;

        internal long birthGroupCommitTombstoned;
        internal double birthGroupCommitEnableTotalMs, birthGroupCommitEnableMaxMs;
        internal long birthGroupCommitFrames;
        internal double birthGroupCommitBatchLastMs, birthGroupCommitBatchMaxMs;
        internal uint birthGroupCommitBatchKey;
        internal int birthGroupCommitBatchMembers;

        internal readonly Stack<EtgMultiplayerPlugin.NetworkProjectile> clientProjectileStatePool = new Stack<EtgMultiplayerPlugin.NetworkProjectile>();
        internal readonly Stack<EtgMultiplayerPlugin.NetworkProjectile> hostProjectileStatePool = new Stack<EtgMultiplayerPlugin.NetworkProjectile>();
        internal readonly List<EtgMultiplayerPlugin.NetworkProjectile> retiredHostProjectileStates = new List<EtgMultiplayerPlugin.NetworkProjectile>();
        internal int hostProjectileRetirementFrame = -1;

        internal readonly Dictionary<int, float> cartTurretAimLogAt = new Dictionary<int, float>();
        internal long cartTurretAimWrites;

        internal readonly Dictionary<Projectile, EtgMultiplayerPlugin.ReplicaRangeOverride> replicaRangeOverrides =
            new Dictionary<Projectile, EtgMultiplayerPlugin.ReplicaRangeOverride>();

        internal readonly Dictionary<uint, List<tk2dSpriteCollectionData>> corpseCollections =
            new Dictionary<uint, List<tk2dSpriteCollectionData>>();

        // One miss per live borrow. Release at pool boundaries, native destruction
        // (including unwatched shots) and floor teardown, not at a fixed shot count.
        internal readonly HashSet<Projectile> unresolvedEnemyProjectiles = new HashSet<Projectile>();
        internal Action<Projectile> cachedOnNetworkProjectileDestroyed;

        internal int plainRemoveFrame = -1;
        internal readonly List<uint> scratchPlainRemoveIds = new List<uint>(64);
        internal readonly byte[][] plainProjectileRemovePackets = new byte[65][];

        internal bool replicaStarveActive;
        internal float replicaStarveSince, replicaStarveMaxAge;
        internal int replicaStarveEvents, replicaStarveFrames, replicaStarveCoalesced, replicaStarveLogs;

        internal float replicaPresentationTime = -1f;
        internal bool replicaClockLogged;

        // Plan 6.4/R5 (8.2.4): a bullet that arrives after its owner died must
        // still resolve its template, and the cache must name the *resource*
        // rather than the owner.  The key is the content (enemy guid + bullet
        // index, or gun id + tuple) with field equality; the owner id lives in a
        // separate association index, so two identical owners share one entry and
        // an eviction can never drop a template another live owner still needs.
        internal readonly Dictionary<ProjectileResourceKey, Projectile> enemyBulletTemplates =
            new Dictionary<ProjectileResourceKey, Projectile>();

        internal long deadOwnerBulletSpawns;
        internal long enemyBulletTemplateEvictions, enemyBulletTemplatePinned;
        // Resource-keyed telemetry, derived from the authoritative live/pending
        // maps (never a separately maintained count that can drift or go negative).
        internal long enemyBulletTemplateResources { get { return replicaMetrics.TemplateResources; } }
        internal long enemyBulletTemplateLiveRefs { get { return replicaMetrics.TemplateLiveRefs; } }
        internal long enemyBulletTemplatePendingRefs { get { return replicaMetrics.TemplatePendingRefs; } }
        internal long ownerResourceIndexSize { get { return replicaMetrics.OwnerIndexSize; } }
        internal readonly Dictionary<int, ProjectileResourceKey> ownerResourceKeys =
            new Dictionary<int, ProjectileResourceKey>();

        internal readonly int[] scratchResourceOwners = new int[64];
        // F1: creations that failed after the object existed.  The object is
        // destroyed, so a retry can succeed without leaving an unregistered,
        // unstoppable half-created bullet behind.
        internal long projectileCreationFailures;
        // R5 (plan 8.2.3/8.2.6): the bounded pending path for a spawn whose
        // template descriptor has not arrived yet.
        internal long pendingProjectileTemplateRetries, pendingProjectileTemplateDrops, pendingProjectileOverflowDrops;

        // The enemy prefab named by the guid, loaded from the database without
        // instantiating it: used only as a template source for a dead owner's bullets.
        internal readonly Dictionary<string, AIActor> enemyTemplateCache = new Dictionary<string, AIActor>();

        internal readonly Dictionary<ProjectileResourceKey, float> enemyBulletTemplateUse =
            new Dictionary<ProjectileResourceKey, float>();

        internal readonly HashSet<ProjectileResourceKey> scratchReferencedResources =
            new HashSet<ProjectileResourceKey>();
        internal ProjectileResourceKey[] evictionKeys;
        internal float[] evictionUse;
        internal int[] evictionRefs;

        internal bool birthGroupLastCreateDeferred;
    }
}
