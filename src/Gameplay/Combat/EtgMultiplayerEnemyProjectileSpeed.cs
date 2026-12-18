using System.Reflection;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo EnemyProjectileTurboModifier =
            AccessTools.Field(typeof(PlayerController), "m_turboEnemyBulletModifier");

        private void InstallEnemyProjectileSpeedHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(PlayerStats), "GetTotalEnemyProjectileSpeedMultiplier"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyProjectileSpeedPostfix"));
        }

        private IEtgSessionRoleView enemyProjectileSpeedRole;

        public static void EnemyProjectileSpeedPostfix(ref float __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (plugin.enemyProjectileSpeedRole == null)
                plugin.enemyProjectileSpeedRole = plugin.CreateSessionRoleView();
            EnemyProjectileSpeed.Apply(plugin.enemyProjectileSpeedRole, new EnemyProjectileSpeedSeats(plugin), ref __result);
        }

        private void BirthGroupTraceRecord(byte stage, uint id, uint groupKey, int ordinal, int total, int chunkIndex)
        {
            ProjectileBirthGroupFlow.BirthGroupTraceRecord(projectilesState, stage, id, groupKey, ordinal, total, chunkIndex);
        }

        private void CaptureBirthGroupMember(NetworkProjectile state, uint captureMillis)
        {
            ProjectileBirthGroupFlow.CaptureBirthGroupMember(new ProjectileBirthHost(this), state, captureMillis);
        }

        private bool FlushBirthGroupBatch(bool fallback)
        {
            return ProjectileBirthGroupFlow.FlushBirthGroupBatch(new ProjectileBirthHost(this), fallback);
        }

        private void HandleBirthGroupSeal(byte[] packet)
        {
            ProjectileBirthGroupFlow.HandleBirthGroupSeal(projectilesState, packet);
        }

        private void TickBirthGroups()
        {
            ProjectileBirthGroupFlow.TickBirthGroups(new ProjectileBirthHost(this));
        }

        private void ReleaseBirthGroupMember(NetworkProjectile state, bool templateDeferred)
        {
            ProjectileBirthGroupFlow.ReleaseBirthGroupMember(projectilesState, state, templateDeferred);
        }

        private void PrefetchTier0Reflection(NetworkProjectile state, Projectile projectile)
        {
            ProjectileBirthGroupFlow.PrefetchTier0Reflection(new ProjectileBirthHost(this), state, projectile);
        }

        private void ApplyPreparedHide(NetworkProjectile state, Projectile projectile, UnityEngine.GameObject go)
        {
            ProjectileBirthGroupFlow.ApplyPreparedHide(projectilesState, state, projectile, go);
        }

        private void AbandonPreparedHideState(uint id, Projectile projectile, bool restoreRigidbodyEnabled = true)
        {
            ProjectileBirthGroupFlow.AbandonPreparedHideState(projectilesState, id, projectile, restoreRigidbodyEnabled);
        }

        private void RestorePreparedDestroyedState(uint preparedId, Projectile projectile)
        {
            ProjectileBirthGroupFlow.RestorePreparedDestroyedState(new ProjectileBirthHost(this), preparedId, projectile);
        }

        private void AbandonPreparedProjectile(NetworkProjectile state, bool destroy)
        {
            ProjectileBirthGroupFlow.AbandonPreparedProjectile(new ProjectileBirthHost(this), state, destroy);
        }

        private void ClearBirthGroupState()
        {
            ProjectileBirthGroupFlow.ClearBirthGroupState(new ProjectileBirthHost(this));
        }

        private void BirthGroupDiagLog()
        {
            ProjectileBirthGroupFlow.BirthGroupDiagLog(new ProjectileBirthHost(this));
        }

        internal static string ProjectileBirthGroupCounters()
        {
            EtgMultiplayerPlugin inst = Instance;
            return inst == null ? null : ProjectileBirthGroupFlow.ProjectileBirthGroupCounters(inst.projectilesState);
        }

        // Borrow the owning plug-in for native calls only; batching and visibility state stay per instance.
        internal struct ProjectileBirthHost
        {
            private readonly EtgMultiplayerPlugin owner;
            internal ProjectileBirthHost(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal EtgMultiplayerProjectilesState State { get { return owner.projectilesState; } }

            internal const uint Magic = EtgMultiplayerPlugin.Magic;
            internal const byte SnapshotType = MsgProjectileSnapshot;
            internal const byte Revision = ProtocolRevision;
            internal const int SourceOffset = ProjectileSourceOffset;
            internal const float ExtrapolationLimit = RemoteProjectileExtrapolationLimit;
            internal static bool TraceEnabled { get { return birthGroupTrace; } }
            internal static bool DiagEnabled { get { return birthGroupDiag; } }
            internal static int Frame { get { return UnityEngine.Time.frameCount; } }
            internal static float Now { get { return UnityEngine.Time.unscaledTime; } }
            internal static float UnpausedDelta
            {
                get { return BraveTime.DeltaTime > 0f ? UnityEngine.Time.unscaledDeltaTime : 0f; }
            }

            internal static double NowMs()
            {
                return System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            }

            internal void WriteRecord(byte[] record, NetworkProjectile state) { owner.WriteProjectileRecord(record, 0, state); }
            internal byte[] ChunkScratch(int count) { return owner.ProjectileChunkScratch(count); }
            internal bool Broadcast(byte[] packet) { return owner.BroadcastProjectilePacket(packet); }
            internal bool CreatePrepared(NetworkProjectile state) { return owner.CreateRemoteProjectileCore(state, true); }
            internal void ReturnState(NetworkProjectile state) { owner.ReturnClientNetworkProjectile(state); }

            internal void CommitWithLeaseDeferral(uint key, float now, bool releaseUnprepared, ref int frameCommitted)
            {
                bool nested = owner.deferTier0LeaseFlush;
                owner.deferTier0LeaseFlush = true;
                ReflectionTransportPeer queued;
                try
                {
                    ProjectileBirthGroupFlow.CommitBirthGroupBatch(this, key, now, releaseUnprepared, ref frameCommitted);
                    queued = owner.tier0LeaseFlush.CaptureAfterCommit();
                }
                finally
                {
                    owner.deferTier0LeaseFlush = nested;
                    owner.tier0LeaseFlush.LeaveBirthBatch(nested);
                }
                // The send can re-enter: finish the ledger and leave the batch before calling the current peer.
                if (!nested && queued != null && owner.ReflectionTransportPeerCurrent(queued))
                    owner.FlushReflectionTransportBatch(queued.handle, 4);
            }

            internal static UnityEngine.Vector2 InitialVelocity(NetworkProjectile state, UnityEngine.Vector3 position)
            {
                return InitialRemoteProjectileVelocity(state, position);
            }

            internal void IgnoreCollisionLayers(Projectile projectile, int mask) { owner.AddTrackedCollisionLayerIgnoreOverride(projectile, mask); }
            internal void ApplyVisual(NetworkProjectile state) { owner.ApplyProjectileVisual(state); }
            internal void StartPresentation(Projectile projectile, uint id)
            {
                owner.RememberClientReflectionProjection(projectile, id);
                owner.StartRemoteProjectilePresentation(projectile);
            }

            internal void RecordSpawn(NetworkProjectile state, float now)
            {
                if (state.receivedAt > 0f) owner.PerfDangerSpawn((now - state.receivedAt) * 1000.0);
                owner.PerfRemoteProjectileSpawn();
            }

            internal void QueueTier0(NetworkProjectile state, Projectile projectile)
            {
                owner.NoteProjectileReflectionLeaseDemand(state.id, projectile);
                owner.TryEnqueueImmediateTier0LeaseQuery(state);
            }

            internal void StopPresentation(uint id, Projectile projectile, bool nativeDestruction)
            {
                owner.RetireMeduziArc(id, projectile);
                owner.StopRemoteProjectilePresentation(projectile, false, 0, nativeDestruction);
            }

            internal void RestoreRange(Projectile projectile) { owner.RestoreProjectileRange(projectile); }
            internal void RestoreReused(Projectile projectile) { owner.RestoreReusedComponentState(projectile); }
            internal void RecycleOrDestroy(Projectile projectile, bool destroy)
            {
                if (destroy || !owner.TryReturnProjectileToPool(projectile)) UnityEngine.Object.Destroy(projectile.gameObject);
            }

            internal void Log(string message) { owner.LogBoth(message); }
        }

        // A borrowed, unboxed view. The stats table and peer identities stay in their owners.
        internal struct EnemyProjectileSpeedSeats
        {
            private readonly EtgMultiplayerPlugin plugin;
            internal EnemyProjectileSpeedSeats(EtgMultiplayerPlugin plugin) { this.plugin = plugin; }
            internal void RefreshFloor() { plugin.RefreshPlayerStatsFloor(); }
            internal bool Connected(int slot) { return plugin.CoopSlotConnected(slot); }
            internal bool HasCurrentReport(int slot)
            {
                Peer owner;
                return plugin.statsReportOwners.TryGetValue(slot, out owner) && owner == plugin.FindPeerBySlot(slot);
            }
            internal float Multiplier(int slot)
            {
                return plugin.statsTable.ValueFor(slot, PlayerStatsWire.EnemyProjectileSpeedPosition, 1f);
            }
        }
    }

    internal static class EnemyProjectileSpeed
    {
        internal static void Apply(IEtgSessionRoleView role, EtgMultiplayerPlugin.EnemyProjectileSpeedSeats seats,
            ref float result)
        {
            if (!role.SessionStarted || !role.Hosting || role.IsClient) return;
            seats.RefreshFloor();
            for (int slot = 1; slot <= EtgMultiplayerPlugin.MaxPeers; slot++)
                if (seats.Connected(slot) && seats.HasCurrentReport(slot))
                    result *= seats.Multiplier(slot);
        }
    }
}
