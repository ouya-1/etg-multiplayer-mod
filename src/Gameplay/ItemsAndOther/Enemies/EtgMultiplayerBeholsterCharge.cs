using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : IBeholsterProjectilePort
    {
        private readonly global::EtgMultiplayer.ProjectileReplicaLifecycle projectileReplicaLifecycle =
            new global::EtgMultiplayer.ProjectileReplicaLifecycle();

        // Beholster projectile adapter. NetworkProjectile and EnemyState stay private here.
        private BeholsterProjectileSources beholsterProjectileSources { get { return projectileReplicaLifecycle.BeholsterSources; } }
        private const byte BeholsterOverrideProjectileKind = 3;

        ushort IBeholsterProjectilePort.WireGun(int localId) { return ToWireGunId(localId); }
        ushort IBeholsterProjectilePort.LocalGun(ushort wireId) { return FromWireGunId(wireId); }

        private Projectile ResolveBeholsterProjectilePrefab(NetworkProjectile state, EnemyState owner)
        {
            if (state == null || state.kind != BeholsterOverrideProjectileKind || state.module != 0) return null;
            AIActor source = owner != null && owner.actor != null ? owner.actor : ResolveEnemyTemplate(state.owner);
            if (!IsBeholsterChildActor(source)) return null;
            return beholsterProjectileSources.ResolveOverride(source, state.template, state.variant,
                BeholsterChildTentacles, NoRemoteGun, this);
        }

        private void AttachBeholsterProjectileSources(AIActor actor)
        {
            if (!sessionStarted || !hosting || IsClient) return;
            int owner;
            if (!TryFindEnemyActor(actor, out owner)) return;
            if (!IsBeholsterChildActor(actor)) return;
            beholsterProjectileSources.Attach(actor, owner, BeholsterChildTentacles, NoRemoteGun, this);
        }

        void IBeholsterProjectilePort.Capture(BeholsterTentacleController tentacle, byte index, Projectile shot)
        {
            if (!sessionStarted || !hosting || IsClient || shot == null) return;
            if (shot.GetComponent<BeamController>() != null || localPlayerShots.ContainsKey(shot)
                || projectilesState.hostProjectileIds.ContainsKey(shot) || projectilesState.remoteProjectileIds.ContainsKey(shot)) return;
            Gun gun = tentacle != null ? tentacle.Gun : null;
            int owner;
            if (!beholsterProjectileSources.TryGetOwner(gun, out owner)) return;
            if (tentacle.OverrideProjectile != null && ProjectileMatches(tentacle.OverrideProjectile, shot, false))
            {
                ushort wireId = ToWireGunId(gun.PickupObjectId);
                if (wireId == NoRemoteGun) return;
                RegisterHostProjectile(shot, owner, BeholsterOverrideProjectileKind, wireId, 0, index);
                NoteBeholsterProjectileCapture(gun, shot);
                return;
            }
            for (int matchMode = 0; matchMode < 2; matchMode++)
            {
                NetworkProjectile description = DescribeGunShot(gun, shot, matchMode, false);
                if (description == null) continue;
                RegisterHostProjectile(shot, owner, description.kind, description.template,
                    description.module, description.variant);
                NoteBeholsterProjectileCapture(gun, shot);
                return;
            }
        }

        private void NoteBeholsterProjectileCapture(Gun gun, Projectile shot)
        {
            int number;
            if (!beholsterProjectileSources.TryCountCapture(out number)) return;
            uint id;
            projectilesState.hostProjectileIds.TryGetValue(shot, out id);
            LogBoth("BEHOLSTER-PROJECTILE captured id=" + id + " gun=" + gun.PickupObjectId
                + " name=" + shot.name + " logs=" + number);
        }

        private void ReleaseBeholsterProjectileSources(int actorInstanceId)
        {
            beholsterProjectileSources.Release(actorInstanceId);
        }

        private void ClearBeholsterProjectileSources()
        {
            beholsterProjectileSources.Clear();
        }
        // End Beholster projectile adapter.

        // A shared actor collapses multiple IDs into one index entry. On count mismatch
        // or an invalid hit, preserve first-match order and Unity null equality.
        private bool ScanProjectileOwner(AIActor actor, out int id)
        {
            foreach (System.Collections.Generic.KeyValuePair<int, EnemyState> entry in enemyStates)
                if (entry.Value.actor == actor && (!sessionStarted || entry.Value.floor == hostFloorCounter))
                { id = entry.Key; return true; }
            id = -1;
            return false;
        }

        internal sealed partial class NetworkProjectile
        {
            // Lazy once per borrow, reset at both host and replica assignment.
            internal bool? loopBlocked;

            // ResetForPool clears the active references. Retain only the numeric
            // storage, initialized lazily and fully overwritten on every reuse.
            private RemoteProjectileCollision impactScratch;
            private RemoteProjectileExplosion explosionScratch;

            internal void SetTerminalImpact(UnityEngine.Vector2 contact, UnityEngine.Vector2 normal)
            {
                if (impactScratch == null) impactScratch = new RemoteProjectileCollision();
                impactScratch.x = contact.x;
                impactScratch.y = contact.y;
                impactScratch.normalX = normal.x;
                impactScratch.normalY = normal.y;
                terminalCollision = impactScratch;
            }

            internal void SetTerminalExplosion(UnityEngine.Vector2 position, UnityEngine.Vector2 sourceNormal)
            {
                if (explosionScratch == null) explosionScratch = new RemoteProjectileExplosion();
                explosionScratch.position = position;
                explosionScratch.sourceNormal = sourceNormal;
                terminalExplosion = explosionScratch;
            }
        }

        private NetworkProjectile RentClientNetworkProjectile() { return projectileReplicaLifecycle.RentClientNetworkProjectile(new ProjectileLifecyclePort(this)); }
        private void ReturnClientNetworkProjectile(NetworkProjectile state) { projectileReplicaLifecycle.ReturnClientNetworkProjectile(new ProjectileLifecyclePort(this), state); }
        private void AdvanceReplicaPresentationClock() { projectileReplicaLifecycle.AdvanceReplicaPresentationClock(new ProjectileLifecyclePort(this)); }
        private void ReplicaStarveObserve(int starved, float maxAge) { projectileReplicaLifecycle.ReplicaStarveObserve(new ProjectileLifecyclePort(this), starved, maxAge); }
        private int ComparePendingProjectiles(uint left, uint right) { return projectileReplicaLifecycle.ComparePendingProjectiles(new ProjectileLifecyclePort(this), left, right); }
        private void TickRemoteProjectiles() { projectileReplicaLifecycle.TickRemoteProjectiles(new ProjectileLifecyclePort(this)); }
        private string ResourceGuidFor(int ownerId) { return projectileReplicaLifecycle.ResourceGuidFor(new ProjectileLifecyclePort(this), ownerId); }
        private bool ResolveResourceKey(NetworkProjectile state, out ProjectileResourceKey key) { return projectileReplicaLifecycle.ResolveResourceKey(new ProjectileLifecyclePort(this), state, out key); }
        private Projectile ResolveProjectilePrefab(NetworkProjectile state, EnemyState owner) { return projectileReplicaLifecycle.ResolveProjectilePrefab(new ProjectileLifecyclePort(this), state, owner); }
        private AIActor ResolveEnemyTemplate(int ownerId) { return projectileReplicaLifecycle.ResolveEnemyTemplate(new ProjectileLifecyclePort(this), ownerId); }
        private bool ReplicaBorrowCurrent(NetworkProjectile state, uint id, uint generation, Projectile projectile, bool staged) { return projectileReplicaLifecycle.ReplicaBorrowCurrent(new ProjectileLifecyclePort(this), state, id, generation, projectile, staged); }
        private bool CreateRemoteProjectile(NetworkProjectile state) { return projectileReplicaLifecycle.CreateRemoteProjectile(new ProjectileLifecyclePort(this), state); }
        private static UnityEngine.Vector2 InitialRemoteProjectileVelocity(NetworkProjectile state, UnityEngine.Vector3 position) { return global::EtgMultiplayer.ProjectileReplicaLifecycle.InitialRemoteProjectileVelocity(state, position); }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private bool CreateRemoteProjectileCore(NetworkProjectile state, bool staged) { return projectileReplicaLifecycle.CreateRemoteProjectileCore(new ProjectileLifecyclePort(this), state, staged); }
        private static bool PrefabNeedsDeferredReplicaInit(Projectile prefab) { return global::EtgMultiplayer.ProjectileReplicaLifecycle.PrefabNeedsDeferredReplicaInit(prefab); }
        private static bool HasCustomStart(System.Type type) { return global::EtgMultiplayer.ProjectileReplicaLifecycle.HasCustomStart(type); }
        private static void SeedReplicaSubclassState(NetworkProjectile state, Projectile projectile,
            UnityEngine.Vector3 spawnPosition, bool liveOwner) { global::EtgMultiplayer.ProjectileReplicaLifecycle.SeedReplicaSubclassState(state, projectile, spawnPosition, liveOwner); }
        private static bool EqualLoopCollider(tk2dSpriteDefinition a, tk2dSpriteDefinition b) { return global::EtgMultiplayer.ProjectileReplicaLifecycle.EqualLoopCollider(a, b); }
        private static tk2dSpriteAnimationClip FindLoop(NetworkProjectile state, int id, bool host, out int index) { return global::EtgMultiplayer.ProjectileReplicaLifecycle.FindLoop(state, id, host, out index); }
        private static tk2dSpriteAnimationClip HostLoop(NetworkProjectile state) { return global::EtgMultiplayer.ProjectileReplicaLifecycle.HostLoop(state); }
        private static bool LoopSpriteDirty(NetworkProjectile state, bool drift, float now) { return global::EtgMultiplayer.ProjectileReplicaLifecycle.LoopSpriteDirty(state, drift, now); }
        private static void AcceptLoopSnapshot(NetworkProjectile state, ushort spriteId) { global::EtgMultiplayer.ProjectileReplicaLifecycle.AcceptLoopSnapshot(state, spriteId); }
        private static void ApplyLoopSprite(NetworkProjectile state, float dt) { global::EtgMultiplayer.ProjectileReplicaLifecycle.ApplyLoopSprite(state, dt); }
        private void ApplyProjectilePlayerCollision(NetworkProjectile state, Projectile projectile) { projectileReplicaLifecycle.ApplyProjectilePlayerCollision(new ProjectileLifecyclePort(this), state, projectile); }
        private void ApplyProjectileVisual(NetworkProjectile state, float loopDelta = 0f) { projectileReplicaLifecycle.ApplyProjectileVisual(new ProjectileLifecyclePort(this), state, loopDelta); }
        private void HandleProjectileRemove(byte[] packet) { projectileReplicaLifecycle.HandleProjectileRemove(new ProjectileLifecyclePort(this), packet); }
        private void DestroyRemoteProjectile(uint id, bool tombstone, byte terminalEffects = 0) { projectileReplicaLifecycle.DestroyRemoteProjectile(new ProjectileLifecyclePort(this), id, tombstone, terminalEffects); }
        private void RememberLateCreateProjectile(uint id) { projectileReplicaLifecycle.RememberLateCreateProjectile(new ProjectileLifecyclePort(this), id); }
        private void PruneLateCreateProjectiles() { projectileReplicaLifecycle.PruneLateCreateProjectiles(new ProjectileLifecyclePort(this)); }
        internal static string ProjectileTombstoneCounters() { return global::EtgMultiplayer.ProjectileReplicaLifecycle.ProjectileTombstoneCounters(); }
        private void RememberBulletTemplate(NetworkProjectile state, Projectile prefab) { projectileReplicaLifecycle.RememberBulletTemplate(new ProjectileLifecyclePort(this), state, prefab); }
        private void RefreshResourceTelemetry() { projectileReplicaLifecycle.RefreshResourceTelemetry(new ProjectileLifecyclePort(this)); }
        private System.Collections.Generic.HashSet<ProjectileResourceKey> ReferencedResourceKeys(out int liveRefs, out int pendingRefs) { return projectileReplicaLifecycle.ReferencedResourceKeys(new ProjectileLifecyclePort(this), out liveRefs, out pendingRefs); }
        private void StartRemoteProjectilePresentation(Projectile projectile) { projectileReplicaLifecycle.StartRemoteProjectilePresentation(new ProjectileLifecyclePort(this), projectile); }
        private void TickRemoteProjectilePresentation(Projectile projectile, float delta) { projectileReplicaLifecycle.TickRemoteProjectilePresentation(new ProjectileLifecyclePort(this), projectile, delta); }
        private void StopRemoteProjectilePresentation(Projectile projectile, bool terminal, byte effects,
            bool nativeDestruction = false) { projectileReplicaLifecycle.StopRemoteProjectilePresentation(new ProjectileLifecyclePort(this), projectile, terminal, effects, nativeDestruction); }
        private void ReplayRemoteProjectileTerminal(Projectile projectile, byte effects) { projectileReplicaLifecycle.ReplayRemoteProjectileTerminal(new ProjectileLifecyclePort(this), projectile, effects); }
        private void ReplayPreparedRemoteProjectileTerminal(uint id, NetworkProjectile state, byte effects) { projectileReplicaLifecycle.ReplayPreparedRemoteProjectileTerminal(new ProjectileLifecyclePort(this), id, state, effects); }
        private void ClearRemoteProjectilePresentation() { projectileReplicaLifecycle.ClearRemoteProjectilePresentation(new ProjectileLifecyclePort(this)); }

        private static LoopFrames ClassifyLoop(tk2dSpriteAnimationClip clip)
        {
            if (clip == null || clip.wrapMode != tk2dSpriteAnimationClip.WrapMode.Loop ||
                !(clip.fps > 0f) || float.IsInfinity(clip.fps) ||
                clip.frames == null || clip.frames.Length < 2) return null;
            LoopFrames result = new LoopFrames();
            return global::EtgMultiplayer.ProjectileReplicaLifecycle.ClassifyLoop(clip, result.indices, out result.collection)
                ? result : null;
        }

        internal struct ProjectileLifecyclePort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal ProjectileLifecyclePort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal System.Comparison<uint> PendingComparison() { return owner.ComparePendingProjectiles; }
            internal bool TryEnemy(int id, out object entry)
            {
                EnemyState state;
                bool found = owner.enemyStates.TryGetValue(id, out state);
                entry = state;
                return found;
            }
            internal AIActor EnemyActor(object entry) { return ((EnemyState)entry).actor; }
            internal string EnemyGuid(object entry) { return ((EnemyState)entry).guid; }
            internal Projectile ResolveBeholsterProjectilePrefab(NetworkProjectile state, object entry) { return owner.ResolveBeholsterProjectilePrefab(state, (EnemyState)entry); }
            // Keep the existing Harmony target on the plug-in for all creations.
            internal bool CreatePatchedRemoteProjectileCore(NetworkProjectile state, bool staged) { return owner.CreateRemoteProjectileCore(state, staged); }
            internal static byte BeholsterOverrideProjectileKind { get { return EtgMultiplayerPlugin.BeholsterOverrideProjectileKind; } }
            internal static bool LoopHasFrame(tk2dSpriteAnimationClip clip, int id) { return loopCache[clip].indices.ContainsKey(id); }
            internal static bool TryResolveLoopFrame(tk2dSpriteAnimationClip clip, tk2dSpriteCollectionData collection, int id, out int index)
            {
                index = 0;
                LoopFrames frames;
                if (!loopCache.TryGetValue(clip, out frames))
                {
                    if (loopCache.Count >= 512) return false;
                    frames = EtgMultiplayerPlugin.ClassifyLoop(clip);
                    loopCache.Add(clip, frames);
                }
                return frames != null && frames.collection == collection && frames.indices.TryGetValue(id, out index);
            }
            internal static ushort NoRemoteGun { get { return EtgMultiplayerPlugin.NoRemoteGun; } }
            internal bool sessionStarted { get { return owner.sessionStarted; } }
            internal bool hosting { get { return owner.hosting; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal EtgMultiplayer.EtgMultiplayerProjectilesState State { get { return owner.projectilesState; } }
            internal static int MaxPooledNetworkProjectiles { get { return EtgMultiplayerPlugin.MaxPooledNetworkProjectiles; } }
            internal static bool legacyReplicaClock { get { return EtgMultiplayerPlugin.legacyReplicaClock; } }
            internal static float PendingProjectileExpirySeconds { get { return EtgMultiplayerPlugin.PendingProjectileExpirySeconds; } }
            internal static int CorpseProjectileKind { get { return EtgMultiplayerPlugin.CorpseProjectileKind; } }
            internal System.Collections.Generic.HashSet<int> missingEnemyIds { get { return owner.missingEnemyIds; } }
            internal static float RemoteProjectileExpirySeconds { get { return EtgMultiplayerPlugin.RemoteProjectileExpirySeconds; } }
            internal static bool replicaStarveDiag { get { return EtgMultiplayerPlugin.replicaStarveDiag; } }
            internal static float RemoteProjectileExtrapolationLimit { get { return EtgMultiplayerPlugin.RemoteProjectileExtrapolationLimit; } }
            internal static bool visualOnlyReplicas { get { return EtgMultiplayerPlugin.visualOnlyReplicas; } }
            internal static bool replicaJumpCap { get { return EtgMultiplayerPlugin.replicaJumpCap; } }
            internal int hostFloorCounter { get { return owner.hostFloorCounter; } }
            internal static byte RoomChallengeProjectileKind { get { return EtgMultiplayerPlugin.RoomChallengeProjectileKind; } }
            internal static byte ForgeHammerProjectileKind { get { return EtgMultiplayerPlugin.ForgeHammerProjectileKind; } }
            internal static int OwnerResourceIndexCapacity { get { return EtgMultiplayerPlugin.OwnerResourceIndexCapacity; } }
            internal static bool auditNoReplicaCreation { get { return EtgMultiplayerPlugin.auditNoReplicaCreation; } }
            internal EtgMultiplayer.FrameWorkGovernor workGovernor { get { return owner.workGovernor; } }
            internal int spawningRemoteProjectileReplica { get { return owner.spawningRemoteProjectileReplica; } set { owner.spawningRemoteProjectileReplica = value; } }
            internal static byte TrapBulletKindModule { get { return EtgMultiplayerPlugin.TrapBulletKindModule; } }
            internal static bool auditNoReplicaProjectile { get { return EtgMultiplayerPlugin.auditNoReplicaProjectile; } }
            internal static bool auditNoReplicaRender { get { return EtgMultiplayerPlugin.auditNoReplicaRender; } }
            internal static bool auditNoReplicaAnimator { get { return EtgMultiplayerPlugin.auditNoReplicaAnimator; } }
            internal static bool auditNoReplicaRigidbody { get { return EtgMultiplayerPlugin.auditNoReplicaRigidbody; } }
            internal static bool auditLogged { get { return EtgMultiplayerPlugin.auditLogged; } set { EtgMultiplayerPlugin.auditLogged = value; } }
            internal static System.Collections.Generic.Dictionary<System.Type, bool> customStartTypes { get { return EtgMultiplayerPlugin.customStartTypes; } }
            internal static long customStartTypeReflections { get { return EtgMultiplayerPlugin.customStartTypeReflections; } set { EtgMultiplayerPlugin.customStartTypeReflections = value; } }
            internal static long hostLoopAnimSuppressedResends { get { return EtgMultiplayerPlugin.hostLoopAnimSuppressedResends; } set { EtgMultiplayerPlugin.hostLoopAnimSuppressedResends = value; } }
            internal static float LateCreateProjectileSeconds { get { return EtgMultiplayerPlugin.LateCreateProjectileSeconds; } }
            internal static int LateCreateProjectileCapacity { get { return EtgMultiplayerPlugin.LateCreateProjectileCapacity; } }
            internal static int EnemyBulletTemplateCapacity { get { return EtgMultiplayerPlugin.EnemyBulletTemplateCapacity; } }
            internal void LogBoth(string a0) { owner.LogBoth(a0); }
            internal static bool IsFinite(float a0) { return EtgMultiplayerPlugin.IsFinite(a0); }
            internal void TickMeduziProjectileVisuals() { owner.TickMeduziProjectileVisuals(); }
            internal bool CanCreateEnemyDummies() { return owner.CanCreateEnemyDummies(); }
            internal void TickBirthGroups() { owner.TickBirthGroups(); }
            internal tk2dSpriteCollectionData ResolveCorpseCollection(NetworkProjectile a0, object a1) { return owner.ResolveCorpseCollection(a0, (EnemyState)a1); }
            internal static bool IsTrapOwner(int a0) { return EtgMultiplayerPlugin.IsTrapOwner(a0); }
            internal bool TickClientReflectionPrediction(NetworkProjectile a0, Projectile a1, float a2, float a3) { return owner.TickClientReflectionPrediction(a0, a1, a2, a3); }
            internal float Tier0ReflectionPresentationDelay() { return owner.Tier0ReflectionPresentationDelay(); }
            internal void SourceClockCountMode(byte a0) { owner.SourceClockCountMode(a0); }
            internal void SourceClockTraceRecord(byte a0, int a1, uint a2, uint a3, float a4, float a5, byte a6, byte a7) { owner.SourceClockTraceRecord(a0, a1, a2, a3, a4, a5, a6, a7); }
            internal string DeadEnemyGuid(int a0) { return owner.DeadEnemyGuid(a0); }
            internal static KilledEnemiesBecomeProjectileModifier FullStarModifier() { return EtgMultiplayerPlugin.FullStarModifier(); }
            internal Projectile ResolveRoomChallengeProjectile(NetworkProjectile a0) { return owner.ResolveRoomChallengeProjectile(a0); }
            internal Projectile ResolveForgeHammerProjectilePrefab(NetworkProjectile a0) { return owner.ResolveForgeHammerProjectilePrefab(a0); }
            internal Projectile LookupTrapBulletPrefab(NetworkProjectile a0) { return owner.LookupTrapBulletPrefab(a0); }
            internal bool EnsureTrapBulletIndex() { return owner.EnsureTrapBulletIndex(); }
            internal Projectile BankProjectileComponent(UnityEngine.GameObject a0) { return owner.BankProjectileComponent(a0); }
            internal Projectile ResolvePlayerShotPrefab(NetworkProjectile a0) { return owner.ResolvePlayerShotPrefab(a0); }
            internal static AIActor ResolveEnemyResourcePrefab(string a0) { return EtgMultiplayerPlugin.ResolveEnemyResourcePrefab(a0); }
            internal void ReleaseBirthGroupMember(NetworkProjectile a0, bool a1) { owner.ReleaseBirthGroupMember(a0, a1); }
            internal void ForgetReusedProjectileIdentity(Projectile a0, uint a1) { owner.ForgetReusedProjectileIdentity(a0, a1); }
            internal void RestoreProjectileRange(Projectile a0) { owner.RestoreProjectileRange(a0); }
            internal static void NetworkProjectileReused(Projectile a0) { EtgMultiplayerPlugin.NetworkProjectileReused(a0); }
            internal void CapturePooledVisualBaseline(Projectile a0) { owner.CapturePooledVisualBaseline(a0); }
            internal void RememberClientReflectionProjection(Projectile a0, uint a1) { owner.RememberClientReflectionProjection(a0, a1); }
            internal byte TrapBulletKindOf(uint a0) { return owner.TrapBulletKindOf(a0); }
            internal static uint TrapBulletHash(NetworkProjectile a0) { return EtgMultiplayerPlugin.TrapBulletHash(a0); }
            internal void PerfDangerSpawn(double a0) { owner.PerfDangerSpawn(a0); }
            internal void PerfRemoteProjectileSpawn() { owner.PerfRemoteProjectileSpawn(); }
            internal void ExtendReplicaRange(Projectile a0, bool pendingSpawn = true) { owner.ExtendReplicaRange(a0, pendingSpawn); }
            internal void ApplyBelloProjectileOwner(NetworkProjectile a0) { owner.ApplyBelloProjectileOwner(a0); }
            internal void WatchProjectile(Projectile a0) { owner.WatchProjectile(a0); }
            internal System.Collections.Generic.List<UnityEngine.MonoBehaviour> BeginDisabledComponentTracking(Projectile a0) { return owner.BeginDisabledComponentTracking(a0); }
            internal void ApplyPreparedHide(NetworkProjectile a0, Projectile a1, UnityEngine.GameObject a2) { owner.ApplyPreparedHide(a0, a1, a2); }
            internal void AddTrackedCollisionLayerIgnoreOverride(Projectile a0, int a1) { owner.AddTrackedCollisionLayerIgnoreOverride(a0, a1); }
            internal void PrefetchTier0Reflection(NetworkProjectile a0, Projectile a1) { owner.PrefetchTier0Reflection(a0, a1); }
            internal void ForgetPooledProjectileState(Projectile a0) { owner.ForgetPooledProjectileState(a0); }
            internal void AbandonPreparedHideState(uint a0, Projectile a1, bool a2 = true) { owner.AbandonPreparedHideState(a0, a1, a2); }
            internal static bool MatchesCorpseSprite(tk2dSpriteCollectionData a0, uint a1, ushort a2) { return EtgMultiplayerPlugin.MatchesCorpseSprite(a0, a1, a2); }
            internal void ApplyProjectileReflectionComponents(NetworkProjectile a0) { owner.ApplyProjectileReflectionComponents(a0); }
            internal void ApplyMeduziProjectileVisual(uint a0, Projectile a1) { owner.ApplyMeduziProjectileVisual(a0, a1); }
            internal void CaptureMeduziProjectileVisual(uint a0, Projectile a1) { owner.CaptureMeduziProjectileVisual(a0, a1); }
            internal void AbandonPreparedProjectile(NetworkProjectile a0, bool a1) { owner.AbandonPreparedProjectile(a0, a1); }
            internal void RetireMineFlayerTrail(uint a0) { owner.RetireMineFlayerTrail(a0); }
            internal void ForgetMeduziProjectileVisual(uint a0) { owner.ForgetMeduziProjectileVisual(a0); }
            internal void PerfDangerTerminal(double a0) { owner.PerfDangerTerminal(a0); }
            internal void AbortClientReflectionPrediction(NetworkProjectile a0, string a1) { owner.AbortClientReflectionPrediction(a0, a1); }
            internal void RestoreReusedComponentState(Projectile a0) { owner.RestoreReusedComponentState(a0); }
            internal bool TryReturnProjectileToPool(Projectile a0) { return owner.TryReturnProjectileToPool(a0); }
            internal void NoteRemoteProjectile(NetworkProjectile a0, Projectile a1) { owner.NoteRemoteProjectile(a0, a1); }
        }

        private sealed class ChargeSource
        {
            public uint id;
            public byte kind;
            public tk2dSprite sprite;
            public bool pending;
            public tk2dSpriteCollectionData collection;
            public readonly BeholsterChargeWire.Sprite sample = new BeholsterChargeWire.Sprite();
        }
        private sealed class ChargeOwner
        {
            public BeholsterController controller;
            public VFXPool meduziPool;
            public VFXPool cannonEyeFlashPool, cannonEyeLoopPool;
            public VFXPool mimicIntroPool;
            public AIActor actor;
            public uint nextId;
            public float sentAt = -1000f, visibleAt = -1000f;
            public int meduziLastSprites = -1;
            public readonly List<ChargeSource> sources = new List<ChargeSource>();
            private readonly List<ChargeSource> observed = new List<ChargeSource>();
            private readonly List<tk2dSprite> children = new List<tk2dSprite>();
            private readonly Action<GameObject> collect;
            private byte discovering;

            public ChargeOwner() { collect = Collect; }

            public void Refresh()
            {
                observed.Clear();
                if (controller != null)
                {
                    Discover(controller.chargeUpVfx, BeholsterChargeWire.Up);
                    Discover(controller.chargeDownVfx, BeholsterChargeWire.Down);
                }
                Discover(cannonEyeFlashPool, BeholsterChargeWire.CannonEyeFlash);
                Discover(cannonEyeLoopPool, BeholsterChargeWire.CannonEyeLoop);
                Discover(mimicIntroPool, BeholsterChargeWire.MimicIntro);
                // Retire objects that left the pool even if they were reused
                // elsewhere and are still active. Keep IDs for surviving sources.
                sources.Clear();
                sources.AddRange(observed);
                observed.Clear();
            }

            private void Discover(VFXPool pool, byte kind)
            {
                if (pool == null || pool.effects == null) return;
                discovering = kind;
                pool.ForEach(collect);
            }

            private void Collect(GameObject go)
            {
                if (go == null || !go.activeInHierarchy) return;
                // Ask the pool for live objects every time: the same hierarchy
                // can acquire a new sprite without changing its child count.
                go.GetComponentsInChildren<tk2dSprite>(true, children);
                foreach (tk2dSprite sprite in children)
                {
                    if (sprite == null || sprite.IsOutlineSprite || !sprite.gameObject.activeInHierarchy) continue;
                    bool known = false;
                    foreach (ChargeSource source in observed)
                        if (source.sprite == sprite) { known = true; break; }
                    if (known) continue;
                    if (observed.Count >= BeholsterChargeWire.MaxSprites)
                        throw new InvalidOperationException("Beholster charge source capacity");
                    ChargeSource cached = null;
                    foreach (ChargeSource source in sources)
                        if (source.kind == discovering && source.sprite == sprite) { cached = source; break; }
                    observed.Add(cached ?? new ChargeSource { id = NextChargeSourceId(this), kind = discovering, sprite = sprite });
                }
                children.Clear();
            }
        }
        private sealed class ChargeTemplate
        {
            public tk2dSprite source;
            public VFXPool pool;
            public GameObject prefab;
            public bool valid = true;
            public readonly Dictionary<uint, tk2dSpriteCollectionData> collections =
                new Dictionary<uint, tk2dSpriteCollectionData>();
        }
        private sealed class ChargeView
        {
            public readonly Dictionary<uint, ReplaySpriteMesh> meshes = new Dictionary<uint, ReplaySpriteMesh>();
            public AIActor actor;
            public uint sequence;
            public readonly Dictionary<uint, tk2dSprite> sprites = new Dictionary<uint, tk2dSprite>();
            public readonly Dictionary<byte, ChargeTemplate> templates = new Dictionary<byte, ChargeTemplate>();
            public readonly HashSet<uint> used = new HashSet<uint>();
            public readonly List<uint> removed = new List<uint>();
        }
        private readonly Dictionary<int, ChargeOwner> chargeOwners = new Dictionary<int, ChargeOwner>();
        private readonly Dictionary<int, ChargeView> chargeViews = new Dictionary<int, ChargeView>();
        private readonly HashSet<int> chargeCandidates = new HashSet<int>();
        private readonly List<int> chargeIds = new List<int>();
        private readonly BeholsterChargeWire.Replay chargeReplay = new BeholsterChargeWire.Replay();
        private sealed class ChargeSamples
        {
            public readonly List<BeholsterChargeWire.Sprite> Items = new List<BeholsterChargeWire.Sprite>();
            private readonly Dictionary<int, BeholsterChargeWire.Sprite[]> arrays = new Dictionary<int, BeholsterChargeWire.Sprite[]>();

            public BeholsterChargeWire.Sprite[] Snapshot()
            {
                int count = Items.Count;
                int key = count;
                BeholsterChargeWire.Sprite[] buffer;
                if (!arrays.TryGetValue(key, out buffer))
                {
                    buffer = new BeholsterChargeWire.Sprite[count];
                    if (count <= BeholsterChargeWire.MaxSprites) arrays.Add(key, buffer);
                }
                Items.CopyTo(buffer);
                return buffer;
            }
        }

        private readonly ChargeSamples chargeSamples = new ChargeSamples();
        private readonly BeholsterChargeWire.Frame chargeFrame = new BeholsterChargeWire.Frame();
        private readonly List<byte[][]> chargeSendBuffers = new List<byte[][]>();
        private int chargeSendDepth;
        private uint chargeSequence;
        private float chargeTimer;
        private int chargeErrors, chargeResourceErrors;

        private void InstallBeholsterChargeHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(BeholsterController), "ChargeFiringLaser"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BeholsterChargePostfix"));
        }
        public static void BeholsterChargePostfix(BeholsterController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted
                || !plugin.CanCreateEnemyDummies() || __instance == null) return;
            try
            {
                AIActor actor = __instance.aiActor;
                int id;
                if (actor == null || actor.CompanionOwner != null || actor.IsGone
                    || actor.healthHaver == null || actor.healthHaver.IsDead
                    || !plugin.TryFindEnemyActor(actor, out id) || id < 0 || id > ushort.MaxValue) return;
                EnemyState state;
                if (!plugin.enemyStates.TryGetValue(id, out state) || state.floor != plugin.hostFloorCounter
                    || plugin.IsEnemyTombstoned(id)) return;
                ChargeOwner owner;
                bool known = plugin.chargeOwners.TryGetValue(id, out owner);
                if (!known || owner.actor != actor || !object.ReferenceEquals(owner.controller, __instance))
                {
                    if (!known && plugin.chargeOwners.Count >= BeholsterChargeWire.MaxOwners) return;
                    uint nextId = known ? owner.nextId : 0;
                    plugin.chargeOwners[id] = owner = new ChargeOwner {
                        controller = __instance, actor = actor, nextId = nextId };
                }
                if (owner.actor == actor) plugin.SampleBeholsterCharge(id, owner, true);
            }
            catch (Exception e) { plugin.ChargeObservationFailed(e); }
        }
        private void ChargeObservationFailed(Exception e)
        {
            if (++chargeErrors <= 8) LogBoth("Beholster charge observation failed: " + e.Message);
        }
        private static uint NextChargeSourceId(ChargeOwner owner)
        {
            for (int attempt = 0; attempt <= owner.sources.Count; attempt++)
            {
                if (++owner.nextId == 0) owner.nextId++;
                bool used = false;
                foreach (ChargeSource source in owner.sources)
                    if (source.id == owner.nextId) { used = true; break; }
                if (!used) return owner.nextId;
            }
            throw new InvalidOperationException("Beholster charge identity capacity");
        }
        private void SampleBeholsterCharge(int id, ChargeOwner owner, bool edge)
        {
            EnemyState state;
            if (IsClient || !hosting || !sessionStarted || !CanCreateEnemyDummies()
                || id < 0 || id > ushort.MaxValue || IsEnemyTombstoned(id)
                || !enemyStates.TryGetValue(id, out state) || state.actor != owner.actor
                || state.floor != hostFloorCounter) return;
            float now = Time.unscaledTime;
            if (!edge && now - owner.sentAt < BeholsterChargeWire.SampleInterval) return;
            bool alive = owner.actor != null && owner.actor.healthHaver != null
                && !owner.actor.healthHaver.IsDead && !owner.actor.IsGone
                && (owner.controller != null || owner.meduziPool != null
                    || owner.cannonEyeFlashPool != null || owner.cannonEyeLoopPool != null
                    || owner.mimicIntroPool != null);
            if (alive) owner.Refresh();
            var sprites = chargeSamples.Items;
            sprites.Clear();
            foreach (ChargeSource source in owner.sources)
            {
                tk2dSprite sprite = source.sprite;
                if (source.pending) continue;
                if (!alive || sprite == null || !sprite.gameObject.activeInHierarchy || sprite.renderer == null
                    || !sprite.renderer.enabled || sprite.Collection == null || sprite.spriteId < 0
                    || sprite.spriteId > ushort.MaxValue) continue;
                Vector3 pos = sprite.transform.position, scale = sprite.transform.lossyScale;
                Color32 color = sprite.color;
                BeholsterChargeWire.Sprite part = source.sample;
                if (!object.ReferenceEquals(source.collection, sprite.Collection))
                {
                    source.collection = sprite.Collection;
                    part.Collection = BossChildrenWire.Key(source.collection.name);
                }
                part.Id = source.id; part.Kind = source.kind; part.Frame = (ushort)sprite.spriteId;
                part.Flags = (byte)((sprite.FlipX ? 1 : 0) | (sprite.FlipY ? 2 : 0) | (sprite.IsPerpendicular ? 4 : 0));
                part.X = pos.x; part.Y = pos.y; part.Z = pos.z; part.Angle = sprite.transform.eulerAngles.z;
                part.ScaleX = scale.x; part.ScaleY = scale.y; part.Height = sprite.HeightOffGround;
                part.R = color.r; part.G = color.g; part.B = color.b; part.A = color.a;
                sprites.Add(part);
            }
            if (sprites.Count != 0) owner.visibleAt = now;
            if (!edge && sprites.Count == 0 && now - owner.visibleAt > BeholsterChargeWire.EndReplayFor) return;
            if (++chargeSequence == 0) chargeSequence++;
            chargeFrame.Enemy = (ushort)id;
            chargeFrame.Sequence = chargeSequence;
            chargeFrame.Sprites = chargeSamples.Snapshot();
            int sampledCount = sprites.Count;
            // Broadcast copies or consumes the packet synchronously. A nested
            // send must not overwrite bytes still in use by its caller.
            if (chargeSendDepth == chargeSendBuffers.Count)
                chargeSendBuffers.Add(new byte[BeholsterChargeWire.MaxSprites + 1][]);
            byte[] packet = BeholsterChargeWire.Encode(chargeFrame, ProtocolRevision, chargeSendBuffers[chargeSendDepth]);
            if (packet != null)
            {
                chargeSendDepth++;
                try { if (BroadcastWorldPacket(packet)) owner.sentAt = now; }
                finally { chargeSendDepth--; }
            }
            if (owner.meduziPool != null && sampledCount != owner.meduziLastSprites)
            {
                owner.meduziLastSprites = sampledCount;
                LogBoth("meduzi muzzle host id=" + id + " sprites=" + sampledCount + " sequence=" + chargeSequence);
            }
        }
        private void HandleBeholsterCharge(byte[] packet)
        {
            if (!IsClient || !sessionStarted || !BeholsterChargeWire.Valid(packet, ProtocolRevision)
                || IsEnemyTombstoned(BitConverter.ToUInt16(packet, 12))) return;
            chargeReplay.AcceptValidated(packet, Time.unscaledTime);
        }
        private static void AddChargeCollection(ChargeTemplate template, tk2dSpriteCollectionData collection)
        {
            if (collection == null) return;
            uint key = BossChildrenWire.Key(collection.name);
            tk2dSpriteCollectionData prior;
            if (key == 0 || (template.collections.TryGetValue(key, out prior) && !object.ReferenceEquals(prior, collection)))
                template.valid = false;
            else template.collections[key] = collection;
        }
        private ChargeOwner TrackMimicIntroOwner(int id, AIActor actor)
        {
            EnemyState state;
            if (IsClient || !hosting || !sessionStarted || !CanCreateEnemyDummies()
                || !MimicIntro.HasMimicIntro(actor) || actor.CompanionOwner != null || actor.IsGone
                || actor.healthHaver == null || actor.healthHaver.IsDead
                || id < 0 || id > ushort.MaxValue || IsEnemyTombstoned(id)
                || !enemyStates.TryGetValue(id, out state) || !object.ReferenceEquals(state.actor, actor)
                || state.floor != hostFloorCounter) return null;
            VFXPool pool = MimicIntro.MimicIntroPool(actor);
            ChargeOwner owner;
            bool known = chargeOwners.TryGetValue(id, out owner);
            if (known && object.ReferenceEquals(owner.actor, actor)
                && object.ReferenceEquals(owner.mimicIntroPool, pool)) return owner;
            if (!known && (pool == null || chargeOwners.Count >= BeholsterChargeWire.MaxOwners)) return null;
            uint nextId = known ? owner.nextId : 0;
            float visibleAt = known ? owner.visibleAt : -1000f;
            chargeOwners[id] = owner = new ChargeOwner {
                actor = actor, mimicIntroPool = pool, nextId = nextId, visibleAt = visibleAt };
            return owner;
        }

        private void ObserveMimicIntro(int id, AIActor actor)
        {
            ChargeOwner owner = TrackMimicIntroOwner(id, actor);
            if (owner == null) return;
            // A completed native PlayVfx starts a new intro effect generation, even
            // when the pool reuses an object that was still active at the last sample.
            owner.sources.Clear();
            SampleBeholsterCharge(id, owner, true);
        }

        private void RegisterChargeCandidate(int id, EnemyState state)
        {
            MimicIntro.RegisterCandidate(chargeCandidates, id, state.actor, CannonbalrogEyeGuid);
        }

        private struct ChargeCandidateOwner : MimicIntro.ICandidateOwner
        {
            private readonly EtgMultiplayerPlugin plugin;
            internal ChargeCandidateOwner(EtgMultiplayerPlugin plugin) { this.plugin = plugin; }
            public AIActor FindActor(int id)
            {
                EnemyState state;
                return plugin.enemyStates.TryGetValue(id, out state) ? state.actor : null;
            }
            public void TrackCannon(int id, AIActor actor) { plugin.TrackCannonbalrogEyeOwner(id, actor); }
            public void TrackMimic(int id, AIActor actor) { plugin.TrackMimicIntroOwner(id, actor); }
            public void ObservationFailed(Exception error) { plugin.ChargeObservationFailed(error); }
        }

        private void TrackChargeCandidates()
        {
            MimicIntro.TrackCandidates(chargeCandidates, chargeIds, CannonbalrogEyeGuid, new ChargeCandidateOwner(this));
        }

        private ChargeTemplate GetChargeTemplate(ChargeView view, byte kind)
        {
            ChargeTemplate template;
            BeholsterController controller = view.actor.GetComponent<BeholsterController>();
            VFXPool pool = kind == BeholsterChargeWire.MeduziMuzzle
                ? null
                : (kind == BeholsterChargeWire.MimicIntro ? MimicIntro.MimicIntroPool(view.actor)
                : (kind == BeholsterChargeWire.CannonEyeFlash || kind == BeholsterChargeWire.CannonEyeLoop
                    ? CannonbalrogEyePool(view.actor, kind)
                    : (controller == null ? null : (kind == BeholsterChargeWire.Up ? controller.chargeUpVfx : controller.chargeDownVfx))));
            GameObject prefab = MimicIntro.SingleChargePrefab(pool);
            if (view.templates.TryGetValue(kind, out template)
                && object.ReferenceEquals(template.pool, pool) && object.ReferenceEquals(template.prefab, prefab))
                return template;
            view.templates[kind] = template = new ChargeTemplate { pool = pool, prefab = prefab };
            // The audited native resources each contain one plain sprite. Do not
            // silently substitute a different prefab if another asset pack changes this.
            if (pool == null || pool.effects == null || pool.effects.Length != 1
                || pool.effects[0] == null || pool.effects[0].effects == null || pool.effects[0].effects.Length != 1
                || pool.effects[0].effects[0] == null || pool.effects[0].effects[0].effect == null)
            { template.valid = false; return template; }
            tk2dBaseSprite[] sprites = prefab.GetComponentsInChildren<tk2dBaseSprite>(true);
            if (sprites.Length != 1 || !(sprites[0] is tk2dSprite) || sprites[0].renderer == null)
            { template.valid = false; return template; }
            template.source = (tk2dSprite)sprites[0];
            AddChargeCollection(template, template.source.Collection);
            tk2dSpriteAnimator animator = template.source.GetComponent<tk2dSpriteAnimator>();
            if (animator != null && animator.Library != null && animator.Library.clips != null)
                foreach (tk2dSpriteAnimationClip clip in animator.Library.clips)
                    if (clip != null && clip.frames != null)
                        foreach (tk2dSpriteAnimationFrame frame in clip.frames)
                            if (frame != null) AddChargeCollection(template, frame.spriteCollection);
            return template;
        }
        private static bool ChargeCreatesCollider(tk2dSpriteDefinition definition)
        {
            // tk2dSprite.Build -> CreateCollider can add a BoxCollider2D.
            return definition.physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics2D
                && definition.colliderType == tk2dSpriteDefinition.ColliderType.Box;
        }
        private bool DrawBeholsterCharge(int id, AIActor actor, BeholsterChargeWire.Frame frame)
        {
            ChargeView view;
            if (!chargeViews.TryGetValue(id, out view) || view.actor != actor)
            {
                DestroyChargeView(id);
                chargeViews[id] = view = new ChargeView { actor = actor };

            }
            if (view.sequence == frame.Sequence)
            {
                foreach (tk2dSprite sprite in view.sprites.Values)
                    if (sprite != null) sprite.renderer.enabled = true;
                return true;
            }
            foreach (BeholsterChargeWire.Sprite part in frame.Sprites)
            {
                ChargeTemplate template = GetChargeTemplate(view, part.Kind);
                tk2dSpriteCollectionData collection;
                if (!template.valid || !template.collections.TryGetValue(part.Collection, out collection)
                    || collection == null || collection.spriteDefinitions == null
                    || part.Frame >= collection.spriteDefinitions.Length || collection.spriteDefinitions[part.Frame] == null
                    || ChargeCreatesCollider(collection.spriteDefinitions[part.Frame]))
                {
                    HideChargeView(id);
                    if (++chargeResourceErrors <= 8) LogBoth("Beholster charge resource rejected enemy=" + id);
                    return false;
                }
            }
            view.used.Clear();
            foreach (BeholsterChargeWire.Sprite part in frame.Sprites)
            {
                view.used.Add(part.Id);
                ChargeTemplate template = view.templates[part.Kind];
                tk2dSprite sprite;
                if (!view.sprites.TryGetValue(part.Id, out sprite) || sprite == null)
                {
                    GameObject go = new GameObject("EtgmBeholsterCharge_" + id + "_" + part.Id);
                    go.layer = template.source.gameObject.layer;
                    sprite = go.AddComponent<tk2dSprite>();
                    sprite.renderer.enabled = false;
                    sprite.SetSprite(template.collections[part.Collection], part.Frame);
                    sprite.usesOverrideMaterial = template.source.usesOverrideMaterial;
                    if (sprite.usesOverrideMaterial) sprite.renderer.sharedMaterial = template.source.renderer.sharedMaterial;
                    sprite.ignoresTiltworldDepth = part.Kind == BeholsterChargeWire.MeduziMuzzle
                        || part.Kind == BeholsterChargeWire.CannonEyeFlash || part.Kind == BeholsterChargeWire.CannonEyeLoop
                        || part.Kind == BeholsterChargeWire.MimicIntro
                        ? template.source.ignoresTiltworldDepth : true;
                    view.sprites[part.Id] = sprite;
                }
                sprite.SetSprite(template.collections[part.Collection], part.Frame);
                sprite.transform.position = new Vector3(part.X, part.Y, part.Z);
                sprite.transform.rotation = Quaternion.Euler(0f, 0f, part.Angle);
                sprite.transform.localScale = new Vector3(part.ScaleX, part.ScaleY, 1f);
                sprite.HeightOffGround = part.Height;
                sprite.FlipX = (part.Flags & 1) != 0; sprite.FlipY = (part.Flags & 2) != 0;
                ReplaySpriteMesh.For(view.meshes, part.Id).Apply(sprite, (part.Flags & 4) != 0);
                sprite.color = new Color32(part.R, part.G, part.B, part.A);
                sprite.UpdateZDepthAttached(part.Z + part.Height, part.Y, sprite.IsPerpendicular);
                sprite.renderer.enabled = true;
            }
            view.removed.Clear();
            foreach (uint key in view.sprites.Keys)
                if (!view.used.Contains(key)) view.removed.Add(key);
            foreach (uint key in view.removed)
            {
                DestroyChargeSprite(view.sprites[key]);
                view.sprites.Remove(key);
                view.meshes.Remove(key);
            }
            view.sequence = frame.Sequence;
            return true;
        }
        private static void DestroyChargeSprite(tk2dSprite sprite)
        {
            if (sprite == null) return;
            sprite.renderer.enabled = false; UnityEngine.Object.Destroy(sprite.gameObject);
        }
        private void HideChargeView(int id)
        {
            ChargeView view;
            if (chargeViews.TryGetValue(id, out view))
                foreach (tk2dSprite sprite in view.sprites.Values)
                    if (sprite != null) sprite.renderer.enabled = false;
        }
        private void DestroyChargeView(int id)
        {
            ChargeView view;
            if (chargeViews.TryGetValue(id, out view))
                foreach (tk2dSprite sprite in view.sprites.Values) DestroyChargeSprite(sprite);
            chargeViews.Remove(id);
        }
        private void TickBeholsterCharge(float dt)
        {
            if (!sessionStarted || !CanCreateEnemyDummies())
            {
                foreach (int id in chargeViews.Keys) HideChargeView(id);
                return;
            }
            if (!IsClient)
            {
                if (!hosting) return;
                chargeTimer += dt;
                if (chargeTimer < BeholsterChargeWire.SampleInterval) return;
                chargeTimer = 0f;
                if (chargeCandidates.Count != 0) TrackChargeCandidates();
                if (chargeOwners.Count == 0) return;
                chargeIds.Clear();
                chargeIds.AddRange(chargeOwners.Keys);
                foreach (int id in chargeIds)
                {
                    EnemyState state;
                    ChargeOwner owner = chargeOwners[id];
                    if (!enemyStates.TryGetValue(id, out state) || state.actor != owner.actor
                        || state.floor != hostFloorCounter || IsEnemyTombstoned(id))
                    { DropBeholsterCharge(id); continue; }
                    try { SampleBeholsterCharge(id, owner, false); }
                    catch (Exception e) { ChargeObservationFailed(e); }
                }
                return;
            }
            foreach (BeholsterChargeWire.Replay.Entry entry in chargeReplay.Values)
            {
                int id = entry.Frame.Enemy;
                EnemyState state;
                if (!IsEnemyTombstoned(id) && BeholsterChargeWire.Fresh(entry.At, Time.unscaledTime)
                    && enemyStates.TryGetValue(id, out state) && state.floor == myFloor
                    && state.visible && state.actor != null && state.actor.gameObject.activeInHierarchy
                    && !state.actor.IsGone && state.actor.healthHaver != null && !state.actor.healthHaver.IsDead)
                    DrawBeholsterCharge(id, state.actor, entry.Frame);
                else DestroyChargeView(id);
            }
        }
        private void DropBeholsterCharge(int id)
        {
            chargeOwners.Remove(id);
            if (id >= 0 && id <= ushort.MaxValue) chargeReplay.Remove((ushort)id);
            DestroyChargeView(id);
        }
        private void ClearBeholsterCharge()
        {
            chargeIds.Clear();
            chargeIds.AddRange(chargeViews.Keys);
            foreach (int id in chargeIds) DestroyChargeView(id);
            chargeCandidates.Clear(); chargeOwners.Clear(); chargeReplay.Clear();
            chargeSequence = 0; chargeTimer = 0f;
        }
    }
}
