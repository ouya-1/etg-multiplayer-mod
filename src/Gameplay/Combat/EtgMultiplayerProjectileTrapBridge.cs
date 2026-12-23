using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // [BEAM-HOLD-OWNER]
        internal sealed class EnemyBeamSlot
        {
            public bool hasTip;
            public Vector2 tip;
            public float angle;
            public uint tipId;
            public GameObject go;
            public BasicBeamController beam;
            public int createdFrame = -1;
        }

        internal sealed class EnemyBeamHold
        {
            public int enemyId;
            public AIActor actor;
            public AIBeamShooter[] shooters = new AIBeamShooter[EtgMultiplayer.EnemyBeamHoldController.EnemyBeamHoldMaxViews];
            public EnemyBeamSlot[] slots = new EnemyBeamSlot[EtgMultiplayer.EnemyBeamHoldController.EnemyBeamHoldMaxViews];
            public Projectile beamPrefab;
            public float firingTime;
            public long firingTimeTicks;     // #286 r4 R2/R9: one conversion at arm, ticks everywhere
            public float tailPadSeconds;
            public long tailPadTicks;
            public int defaultTemplate;
            public List<int> acceptedTemplates = new List<int>();
            public int epoch;
            public bool armed;
            public bool authorityObserved;
            // #286 r4 W0: every F4 window endpoint lives in the UTC wall-clock domain
            // (DateTime.UtcNow.Ticks), the same clock as A's holdFirstUtcTicks and the
            // [beamhold] utc= tokens.  The r3 float fields were BraveTime scaled seconds.
            public long armUtc;
            public float scaledAtArm;
            public float realtimeAtArm;      // #286 r4 R12: monotonic step check cross-reference
            public long windowStartUtc;
            public long windowEndUtc;
            public long hardEndUtc;
            public bool hasLastTip;
            public long lastTipUtc;
            public bool lastTipSeen;
            public long lastEndUtc;          // #286 r4 R24: set on every End path (0 = never)
            public int tips;
            public int assigns;
            public int created;
            public int createdSlots;
            public int ceased;
            public int forced;
            public int live;
            public int maxLive;
            public int litFrames;
            public int aimLogs;
            public int skipLogs;
            public int rejectLogs;
            public int slotCoverage;
            public bool[] slotEverUsed = new bool[EtgMultiplayer.EnemyBeamHoldController.EnemyBeamHoldMaxViews];
            public int rejOwner;
            public int rejKind;
            public int rejTemplate;
            public int rejVelocity;
            public int rejDistance;
        }

        private readonly Dictionary<int, EnemyBeamHold> enemyBeamHolds = new Dictionary<int, EnemyBeamHold>();

        internal sealed class EnemyBeamHoldTailState
        {
            internal readonly List<int> enemyBeamHoldExpired = new List<int>();
            internal float enemyBeamHoldEnrollTimer;
            internal int enemyBeamHoldLogLines;
            internal bool enemyBeamHoldLogTruncated;
            internal int enemyBeamHoldInstantiateFail;
            internal int enemyBeamHoldSkipTotal;
        }

        private readonly EnemyBeamHoldTailState enemyBeamHoldTailState = new EnemyBeamHoldTailState();
        // [/BEAM-HOLD-OWNER]

        private static bool SampleEnemyBeamHoldActive(EnemyState state)
        {
            return EtgMultiplayer.EnemyBeamHoldController.SampleEnemyBeamHoldActive(state.guid, state.actor, ref state.hostBeamHoldShooters);
        }

        private void TickEnemyBeamHolds(float dt) { EtgMultiplayer.EnemyBeamHoldController.TickEnemyBeamHolds(this, dt); }
        private void NoteRemoteProjectile(NetworkProjectile state, Projectile prefab) { EtgMultiplayer.EnemyBeamHoldController.NoteRemoteProjectile(this, state, prefab); }
        private void ClearEnemyBeamHolds() { EtgMultiplayer.EnemyBeamHoldController.ClearEnemyBeamHolds(this); }

        internal bool BeamHoldClient { get { return IsClient; } }
        internal long BeamHoldUtc { get { return DateTime.UtcNow.Ticks; } }
        internal Dictionary<int, EnemyBeamHold> BeamHolds { get { return enemyBeamHolds; } }
        internal EnemyBeamHoldTailState BeamHoldTail { get { return enemyBeamHoldTailState; } }
        internal bool HasBeamHoldEnemy(int id) { return enemyStates.ContainsKey(id); }
        internal bool FreshBeamHold(int id)
        {
            EnemyState state;
            return enemyStates.TryGetValue(id, out state) && state.beamHoldActive
                && Time.unscaledTime - state.lastPacket < EnemySnapshotTimeout;
        }
        internal void BeamHoldLog(string line) { LogBoth(line); }

        // [BEAM-HOLD-ENROLL]
        internal void TryEnrollEnemyBeamHolds()
        {
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
            {
                EnemyState state = pair.Value;
                if (state == null || state.actor == null) continue;
                if (!string.Equals(state.guid, EtgMultiplayer.EnemyBeamHoldController.EnemyBeamHoldGuid, StringComparison.Ordinal)) continue;
                if (enemyBeamHolds.ContainsKey(pair.Key)) continue;
                EtgMultiplayer.EnemyBeamHoldController.TryEnrollEnemyBeamHold(this, pair.Key, state.actor);
            }
        }
        // [/BEAM-HOLD-ENROLL]

        // The transport keeps the concrete pending type; the flow owns its identity and queue order.
        internal sealed class PendingReflectionLeaseQuery
        {
            internal NetworkProjectile world;
            internal Projectile projectile;
            internal ProjectileReflectionMessageDelivery channel;
            internal ProjectileReflectionLeaseLookup query;
            internal float queuedAt;
            internal ulong epoch, birth;
        }

        internal long reflectionLeaseQueries, reflectionLeaseReplies, reflectionLeaseRejected, reflectionLeaseExpired;
        internal bool reflectionLeasePrefetch = true;

        private const float ReflectionLeaseQueryInterval = EtgMultiplayer.ReflectionLeaseDiscoveryFlow.ReflectionLeaseQueryInterval;
        private const float ReflectionLeaseQueryTimeout = EtgMultiplayer.ReflectionLeaseDiscoveryFlow.ReflectionLeaseQueryTimeout;
        private const float ReflectionLeaseDemandSeconds = EtgMultiplayer.ReflectionLeaseDiscoveryFlow.ReflectionLeaseDemandSeconds;

        private bool deferTier0LeaseFlush;
        private readonly TierZeroProjectileLeaseFlushCore tier0LeaseFlush = new TierZeroProjectileLeaseFlushCore();

        private sealed class TierZeroProjectileLeaseFlushCore
        {
            internal readonly EtgMultiplayer.ReflectionLeaseDiscoveryFlow discovery = new EtgMultiplayer.ReflectionLeaseDiscoveryFlow();
            private ReflectionTransportPeer pendingTier0LeaseFlush;

            internal bool TryDeferQueuedPeer(ReflectionTransportPeer peer, bool inBirthBatch)
            {
                if (!inBirthBatch) return false;
                pendingTier0LeaseFlush = peer;
                return true;
            }

            internal ReflectionTransportPeer CaptureAfterCommit() { return pendingTier0LeaseFlush; }

            internal void LeaveBirthBatch(bool nested)
            {
                if (!nested) pendingTier0LeaseFlush = null;
            }
        }

        private EtgMultiplayer.ReflectionLeaseDiscoveryFlow ReflectionLeases { get { return tier0LeaseFlush.discovery; } }
        internal bool LeaseDiscoveryClient { get { return IsClient; } }
        internal object LeaseDiscoveryLifetime { get { return projectileReflectionLifetime; } }
        internal System.Collections.Generic.Dictionary<uint, NetworkProjectile> LeaseRemoteProjectiles
        { get { return projectilesState.remoteProjectiles; } }

        internal bool TryGetLeaseProjectileId(Projectile projectile, out uint id)
        { return projectilesState.remoteProjectileIds.TryGetValue(projectile, out id); }

        internal bool LeasePeerCurrent(EtgMultiplayer.ReflectionTransportFlow.PeerState peer)
        { return ReflectionTransportPeerCurrent((ReflectionTransportPeer)peer); }

        internal bool IsManualLeasePeer(EtgMultiplayer.ReflectionTransportFlow.PeerState peer)
        {
            ReflectionTransportPeer current;
            return reflectionTransportPeers.TryGetValue(manualPeer, out current) && ReferenceEquals(peer, current);
        }

        internal static System.Collections.Generic.Dictionary<uint, PendingReflectionLeaseQuery> LeaseQueriesFor(
            EtgMultiplayer.ReflectionTransportFlow.PeerState peer)
        { return ((ReflectionTransportPeer)peer).leaseQueries; }

        internal bool ReadLeaseObjectIdentity(NetworkProjectile state, Projectile projectile)
        {
            NetworkProjectile current;
            uint id;
            return IsClient && state != null && !state.reflectionLeaseRetired
                && projectile != null && !NativeReflectionQuarantined(projectile)
                && ReferenceEquals(state.projectile, projectile) && !projectilesState.removedProjectileIds.Contains(state.id)
                && projectilesState.remoteProjectiles.TryGetValue(state.id, out current) && ReferenceEquals(current, state)
                && projectilesState.remoteProjectileIds.TryGetValue(projectile, out id) && id == state.id;
        }

        internal ProjectileReflectionMessage ReadHostProjectileReflectionLease(ProjectileReflectionLeaseLookup query,
            ProjectileReflectionDeliveryRoute route)
        {
            if (query == null || query.Status != ProjectileReflectionLeaseStatus.Query || route == null
                || IsClient || !hosting || !sessionStarted || route.Local.Slot != 0
                || route.WireSession != wireSessionId || route.Branch != CurrentBranchId()
                || route.AuthorityIncarnation != EnsureLocalIncarnation() || route.Floor != hostFloorCounter
                || route.Local.ConnectionGeneration != LocalOriginBinding()) return null;
            ProjectileReflectionLeaseStatus status = ProjectileReflectionLeaseStatus.Unavailable;
            ProjectileReflectionLease lease = default(ProjectileReflectionLease);
            ProjectileReflectionParticipant holder = default(ProjectileReflectionParticipant);
            NetworkProjectile world;
            if (projectilesState.hostProjectiles.TryGetValue(query.ProjectileId, out world) && world.projectile != null
                && world.projectile.enabled && world.projectile.specRigidbody != null
                && world.projectile.specRigidbody.enabled && !NativeReflectionQuarantined(world.projectile))
            {
                HostProjectileReflection entry;
                // A lookup never retires a stale native object or captures a new world projectile.
                bool existing = hostProjectileReflections.TryGetValue(world.projectile, out entry);
                if (!existing) entry = EnsureHostProjectileReflection(world.projectile);
                if (HostReflectionCurrent(entry) && entry.id == query.ProjectileId)
                {
                    status = ProjectileReflectionLeaseStatus.Busy;
                    if (entry.authority.Phase == ProjectileReflectionPhase.Stable
                        && entry.endpoint.ExecutionState != TxnState.Executing && entry.endpoint.CanSimulate
                        && entry.pendingCaller == null)
                    {
                        status = ProjectileReflectionLeaseStatus.Available;
                        lease = entry.authority.CurrentLease;
                        holder = entry.authority.Holder;
                    }
                }
            }
            return ProjectileReflectionMessageCodec.CreateLeaseReply(query, status, lease, holder);
        }

        private void TryEnqueueImmediateTier0LeaseQuery(NetworkProjectile state)
        {
            ReflectionTransportPeer peer;
            if (!IsClient || !reflectionTransportPeers.TryGetValue(manualPeer, out peer)
                || !ReflectionLeases.QueueImmediate(this, peer, state, UnityEngine.Time.unscaledTime)) return;
            if (!tier0LeaseFlush.TryDeferQueuedPeer(peer, deferTier0LeaseFlush))
                FlushReflectionTransportBatch(peer.handle, 4); // May retire the peer or reenter.
        }
        private bool ReflectionLeaseObjectCurrent(NetworkProjectile state, Projectile projectile)
        { return ReflectionLeases.ReflectionLeaseObjectCurrent(this, state, projectile); }

        private bool TryGetProjectileReflectionLease(ReflectionTransportPeer peer, NetworkProjectile state,
            out ProjectileReflectionLeaseLookup lookup)
        { return ReflectionLeases.TryGetProjectileReflectionLease(this, peer, state, out lookup); }

        partial void ReleaseLeaseChannel(ReflectionTransportPeer peer, ProjectileReflectionMessageDelivery channel)
        { ReflectionLeases.ReleaseLeaseChannel(peer, channel); }

        partial void ReleaseLeaseLifetime(object lifetime)
        { ReflectionLeases.ReleaseLeaseLifetime(lifetime); }

        partial void MarkLeaseTopologyDirty(uint id, Projectile projectile)
        { ReflectionLeases.MarkLeaseTopologyDirty(id, projectile); }

        private void RetireProjectileReflectionLease(Projectile projectile)
        { ReflectionLeases.RetireProjectileReflectionLease(this, projectile); }

        partial void CaptureLeaseBirth(NativeReflectionSpawn spawn)
        {
            if (!IsClient || ReferenceEquals(spawn.projectile, null)) return;
            spawn.remoteReplica = spawningRemoteProjectileReplica > 0;
            ReflectionLeases.CaptureLeaseBirth(this, spawn.projectile, ref spawn.leaseNode, ref spawn.leaseId,
                ref spawn.leaseWorld, ref spawn.previousLease);
        }

        partial void InvalidateLeaseBirth(Projectile projectile, NativeReflectionSpawn birth)
        {
            if (birth == null) ReflectionLeases.InvalidateLeaseBirth(this, projectile, false);
            else ReflectionLeases.InvalidateLeaseBirth(this, projectile, true, birth.leaseNode, birth.leaseId,
                birth.leaseWorld, birth.previousLease, birth.remoteReplica);
        }

        private void NoteProjectileReflectionLeaseDemand(uint id, Projectile projectile)
        { ReflectionLeases.NoteProjectileReflectionLeaseDemand(this, id, projectile); }

        partial void LeaseReplicaMaterialized(NetworkProjectile state)
        { ReflectionLeases.LeaseReplicaMaterialized(state); }

        partial void LeaseSnapshotChanged(NetworkProjectile state, ProjectileReflectionMessageDelivery channel)
        { ReflectionLeases.LeaseSnapshotChanged(this, state, channel); }

        private void SetReflectionLeasePrefetch(bool value) { reflectionLeasePrefetch = value; }

        private void QueueProjectileReflectionLeaseQueries(ReflectionTransportPeer peer, float now)
        { ReflectionLeases.QueueProjectileReflectionLeaseQueries(this, peer, now); }

        private bool ApplyProjectileReflectionLeaseReply(ReflectionTransportPeer peer, ProjectileReflectionLeaseLookup reply)
        { return ReflectionLeases.ApplyProjectileReflectionLeaseReply(this, peer, reply); }

        private bool HandleProjectileReflectionLeaseLookup(ReflectionTransportPeer peer, ProjectileReflectionMessage message)
        { return ReflectionLeases.HandleProjectileReflectionLeaseLookup(this, peer, message); }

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
                bool authorityOpen = Time.unscaledTime - projectilesState.trapAuthoritySeenAt <= TrapAuthorityWindowSeconds;
                AIBulletBank.Entry localEntry = bank.GetBullet(bulletName);
                GameObject localPrefab = localEntry != null ? localEntry.BulletObject : null;
                uint localHash = localPrefab != null ? TrapBulletResourceHash(localPrefab) : 0u;
                bool resolvable = localHash != 0u && LookupTrapBulletPrefab(localHash) != null;
                // 索引没命中时给它一次（限频的）重建机会再判，避免"房间刚加载、索引还没建"被当成解析不了。
                if (!resolvable && localHash != 0u && EnsureTrapBulletIndex())
                    resolvable = LookupTrapBulletPrefab(localHash) != null;
                if (!TrapSuppressionAllowed(authorityOpen, resolvable))
                {
                    if (authorityOpen) projectilesState.clientTrapSuppressSkipped++;
                    return;
                }
                projectilesState.clientTrapSuppressed++;
                // 直接销毁刚生成的那一份：`CreateProjectileFromBank` 里已经放过的枪口火花与音效
                // （`decompiled/AIBulletBank.cs:353-395`）留着，被拿掉的只有"实体"本身 —— 这正是
                // 权威端与旁观端的差别所在。先关掉刚体（同一帧内不可能再参与碰撞），再 `Destroy`；
                // 后者到帧末才生效，所以调用者（`FireBullet`）之后那两行对这个仍活着的对象照常可用。
                Projectile local = created.GetComponent<Projectile>();
                if (local != null && local.specRigidbody != null) local.specRigidbody.enabled = false;
                UnityEngine.Object.Destroy(created);
                TrapAuthorityLog("client-suppress", what + " suppressed on this end (" + bank.name
                    + "): the host owns this bullet, suppress=" + projectilesState.clientTrapSuppressed
                    + " replicaTotal=" + projectilesState.clientTrapReplicas + " skip=" + projectilesState.clientTrapSuppressSkipped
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
            projectilesState.hostTrapShots++;
            TrapAuthorityLog("host-shot", what + " authored by the host (" + bank.name
                + "): hash=" + hash + " shots=" + projectilesState.hostTrapShots);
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

        private ProjectileTrapController replayingModuleTrap;
        private uint replayingModuleHash;

        public static void ProjectileTrapFirePrefix(out bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            __state = plugin != null && plugin.sessionStarted && (plugin.hosting || plugin.IsClient);
            if (!__state) return;
            plugin.projectilesState.captureLedger.BeginTrapShot();
        }

        public static void ProjectileTrapFirePostfix(ProjectileTrapController __instance, bool __state, bool __runOriginal)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (!__state) return;
            uint hash = plugin.RegisterProjectileTrapModuleShots(plugin.replayingModuleTrap, plugin.replayingModuleHash);
            if (__runOriginal && plugin.hosting && !plugin.IsClient
                && __instance.triggerMethod != BasicTrapController.TriggerMethod.Timer
                && !plugin.challengeFlameTraps.ContainsKey(__instance))
                plugin.PublishTrapTriggered(__instance, hash);
        }

        public static Exception ProjectileTrapFireFinalizer(bool __state, Exception __exception)
        {
            if (__state && __exception != null)
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin != null)
                {
                    plugin.projectilesState.captureLedger.EndTrapShot();
                    plugin.projectilesState.trapModuleShotSpawns.Clear();
                    plugin.projectilesState.trapModuleShotPrefabs.Clear();
                    plugin.projectilesState.trapModuleShotHashes.Clear();
                }
            }
            return __exception;
        }

        // 全游戏弹丸热路径：触发上下文为空时第一行返回（一次 null 判断 + 一次 int 判断）。
        public static void SpawnProjectileCapturePostfix(GameObject __0, GameObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.projectilesState.captureLedger.TrapShotOpen) return;
            plugin.NoteProjectileTrapModuleSpawn(__0, __result);
        }

        private void NoteProjectileTrapModuleSpawn(GameObject prefab, GameObject created)
        {
            if (created == null || prefab == null) return;
            // 陈旧上下文（只在置位那一帧内有效）：清掉，避免影响后续无关 spawn。
            if (projectilesState.captureLedger.TrapShotStale)
            {
                projectilesState.captureLedger.EndTrapShot();
                projectilesState.trapModuleShotSpawns.Clear();
                projectilesState.trapModuleShotPrefabs.Clear();
                projectilesState.trapModuleShotHashes.Clear();
                return;
            }
            if (!sessionStarted) return;
            Projectile projectile = created.GetComponent<Projectile>();
            if (projectile == null) return;
            // 内容指纹取 SpawnProjectile 的 prefab 实参：spawn 出的 clone 名带 "(Clone)"，
            // 与客户端索引里的 prefab 名不一致（TrapBulletResourceHash 吃 prefab.name）。
            uint hash = TrapBulletResourceHash(prefab);
            if (hash == 0u) return;
            projectilesState.trapModuleShotSpawns.Add(projectile);
            projectilesState.trapModuleShotPrefabs.Add(prefab);
            projectilesState.trapModuleShotHashes.Add(hash);
        }

        private uint RegisterProjectileTrapModuleShots(ProjectileTrapController replayed = null, uint authoredHash = 0)
        {
            uint registeredHash = 0;
            if (!sessionStarted || (!hosting && !IsClient))
            {
                projectilesState.captureLedger.EndTrapShot();
                projectilesState.trapModuleShotSpawns.Clear();
                projectilesState.trapModuleShotPrefabs.Clear();
                projectilesState.trapModuleShotHashes.Clear();
                return 0;
            }
            for (int i = 0; i < projectilesState.trapModuleShotSpawns.Count; i++)
            {
                Projectile projectile = projectilesState.trapModuleShotSpawns[i];
                if (projectile == null) continue;
                uint hash = projectilesState.trapModuleShotHashes[i];
                if (hash == 0u) continue;
                if (IsClient)
                {
                    ProjectileTrapController trap = projectile.TrapOwner;
                    bool timer = trap != null && trap.triggerMethod == BasicTrapController.TriggerMethod.Timer;
                    bool hostDriven = timer || (trap != null && trap == replayed && authoredHash != 0);
                    uint replicaHash = timer ? hash : authoredHash;
                    bool resolvable = hostDriven && (LookupTrapBulletPrefab(replicaHash) != null
                        || (EnsureTrapBulletIndex() && LookupTrapBulletPrefab(replicaHash) != null));
                    if (!TrapSuppressionAllowed(hostDriven, resolvable))
                    {
                        if (hostDriven) projectilesState.clientTrapSuppressSkipped++;
                        continue;
                    }
                    projectilesState.clientTrapSuppressed++;
                    if (projectile.specRigidbody != null) projectile.specRigidbody.enabled = false;
                    UnityEngine.Object.Destroy(projectile.gameObject);
                    TrapAuthorityLog("client-suppress", "ProjectileTrap module shot suppressed on this end ("
                        + projectilesState.trapModuleShotPrefabs[i].name + "): the host owns this bullet, suppress="
                        + projectilesState.clientTrapSuppressed + " replicaTotal=" + projectilesState.clientTrapReplicas
                        + " skip=" + projectilesState.clientTrapSuppressSkipped + " hash=" + hash);
                    continue;
                }
                projectilesState.hostTrapShots++;
                projectilesState.hostTrapModuleShots++;
                TrapAuthorityLog("host-shot", "ProjectileTrap module shot authored by the host ("
                    + (projectilesState.trapModuleShotPrefabs[i] != null ? projectilesState.trapModuleShotPrefabs[i].name : "?")
                    + "): hash=" + hash + " shots=" + projectilesState.hostTrapShots);
                // 与炮塔/LotJ 同一通道：kind=0 + 32 位内容指纹；在 TriggerTrap 返回后才登记，
                // 这样首次广播读到的是 overrideProjectileData 生效后的 baseData。
                RegisterHostProjectile(projectile, TrapOwnerFamily, 0,
                    (ushort)hash, (byte)(hash >> 16), (byte)(hash >> 24));
                if (projectilesState.hostProjectileIds.ContainsKey(projectile)) registeredHash = hash;
            }
            projectilesState.captureLedger.EndTrapShot();
            projectilesState.trapModuleShotSpawns.Clear();
            projectilesState.trapModuleShotPrefabs.Clear();
            projectilesState.trapModuleShotHashes.Clear();
            return registeredHash;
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
            if (hash == 0u || !projectilesState.trapBulletTemplates.TryGetValue(hash, out prefab)) return null;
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
            if (projectilesState.captureLedger.TrapIndexCoolingDown) return false;
            if (!EnvironmentScanAllowed()) return false;
            projectilesState.captureLedger.BeginTrapIndexScan(TrapBulletIndexCooldownSeconds);
            projectilesState.trapBulletIndexScans++;
            projectilesState.trapBulletTemplates.Clear();
            projectilesState.trapBulletKinds.Clear();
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
                    if (hash == 0u || projectilesState.trapBulletTemplates.ContainsKey(hash)) continue;
                    Projectile prefab = bullet.GetComponent<Projectile>();
                    if (prefab == null) continue;
                    if (projectilesState.trapBulletTemplates.Count >= TrapBulletTemplateCapacity) break;
                    projectilesState.trapBulletTemplates[hash] = prefab;
                    projectilesState.trapBulletKinds[hash] = TrapBulletKindBank;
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
            projectilesState.captureLedger.FinishTrapIndexScan(projectilesState.trapBulletTemplates);
            return true;
        }

        // #73：把一台活机关的模块弹加入内容指纹索引（容量与 bank 共用，bank 已有同 hash 时 bank 优先）。
        private bool AddTrapModuleBullet(Projectile prefab)
        {
            if (prefab == null || prefab.gameObject == null) return false;
            uint hash = TrapBulletResourceHash(prefab.gameObject);
            if (hash == 0u) return false;
            if (projectilesState.trapBulletTemplates.ContainsKey(hash)) return false;
            if (projectilesState.trapBulletTemplates.Count >= TrapBulletTemplateCapacity) return false;
            projectilesState.trapBulletTemplates[hash] = prefab;
            projectilesState.trapBulletKinds[hash] = TrapBulletKindModule;
            return true;
        }

        // #73：复制体类别（未知按 bank 处理，保持既有炮塔行为）。
        private byte TrapBulletKindOf(uint hash)
        {
            byte kind;
            return projectilesState.trapBulletKinds.TryGetValue(hash, out kind) ? kind : TrapBulletKindBank;
        }

        // 与 `MineCartLog` 同一套有界日志：每条通道 1s 最多一行，其余只计数。
        private void TrapAuthorityLog(string channel, string message)
        {
            float last;
            if (projectilesState.trapAuthorityLogLast.TryGetValue(channel, out last) && Time.unscaledTime - last < 1f)
            {
                projectilesState.captureLedger.SuppressTrapLog();
                return;
            }
            projectilesState.trapAuthorityLogLast[channel] = Time.unscaledTime;
            LogBoth("[env-vis trap] " + message
                + (projectilesState.captureLedger.SuppressedLogs > 0 ? " (+" + projectilesState.captureLedger.SuppressedLogs + " suppressed)" : ""));
            projectilesState.captureLedger.ClearSuppressedLogs();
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
            if (Time.unscaledTime - projectilesState.trapAuthorityLogAt < 2f) return;
            if (projectilesState.hostTrapShots == 0 && projectilesState.clientTrapSuppressed == 0 && projectilesState.clientTrapReplicas == 0
                && projectilesState.clientTrapSuppressSkipped == 0 && projectilesState.trapBulletIndexScans == 0) return;
            projectilesState.trapAuthorityLogAt = Time.unscaledTime;
            int replicas = 0;
            foreach (KeyValuePair<uint, NetworkProjectile> entry in projectilesState.remoteProjectiles)
                if (IsTrapOwner(entry.Value.owner)) replicas++;
            LogBoth("[env-vis trap] tag=" + EnvVisTag() + " role=" + (IsClient ? "client" : "host")
                + " hostShots=" + projectilesState.hostTrapShots + " suppress=" + projectilesState.clientTrapSuppressed
                + " replicaTotal=" + projectilesState.clientTrapReplicas + " skip=" + projectilesState.clientTrapSuppressSkipped
                + " replicas=" + replicas + " index=" + projectilesState.captureLedger.TrapIndexEntries
                + " scans=" + projectilesState.trapBulletIndexScans + " misses=" + projectilesState.trapBulletIndexMisses
                + " moduleShots=" + projectilesState.hostTrapModuleShots + " moduleReplicas=" + projectilesState.clientTrapModuleReplicas
                + " authority=" + (Time.unscaledTime - projectilesState.trapAuthoritySeenAt <= TrapAuthorityWindowSeconds ? 1 : 0));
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
            projectilesState.cartTurretAimWrites++;
            LogCartTurretAim(turret, angle, true);
        }

        // 判据（下一跑，能红）：四端 `[env-vis turret] ... active=1 aim=<度>` 必须同值
        // （量化到 0.1°；四端的位置样本有亚像素差，取了 0.5° 的死区）。`writes=` 是累计改写数。
        private void LogCartTurretAim(CartTurretController turret, float angle, bool wrote)
        {
            if (turret == null) return;
            int id = turret.GetInstanceID();
            float last;
            if (projectilesState.cartTurretAimLogAt.TryGetValue(id, out last) && Time.unscaledTime - last < 2f) return;
            if (projectilesState.cartTurretAimLogAt.Count > 64) projectilesState.cartTurretAimLogAt.Clear();
            projectilesState.cartTurretAimLogAt[id] = Time.unscaledTime;
            Vector2 at = turret.transform.position;
            LogBoth("[env-vis turret] tag=" + EnvVisTag() + " name=" + turret.name
                + " at=" + at.x.ToString("0.0") + "," + at.y.ToString("0.0")
                + " active=" + (turret.Inactive ? 0 : 1)
                + " aim=" + angle.ToString("0.0")
                + " wrote=" + (wrote ? 1 : 0)
                + " aimSlot=0 writes=" + projectilesState.cartTurretAimWrites
                + " fires=" + projectilesState.hostTrapShots + " suppress=" + projectilesState.clientTrapSuppressed
                + " replicaTotal=" + projectilesState.clientTrapReplicas + " skip=" + projectilesState.clientTrapSuppressSkipped);
        }
    }
}
