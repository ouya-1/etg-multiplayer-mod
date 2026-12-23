#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System;
using System.Threading;

namespace EtgMultiplayer
{
    internal enum EtgCleanupReason
    {
        Disconnect,
        Rebind,
        FloorTransition,
        Destroy
    }

    // Each implementation keeps the reason's existing step order, fault isolation
    // and retained state. A failure must never fall through to a different reason.
    internal interface IEtgCleanupRoute
    {
        void OnDisconnect();
        void OnRebind();
        void OnFloorTransition();
        void OnDestroy();
    }

    // Synchronous calls. Do not retain or replace borrowed buffers. Admission,
    // recovery gates, nested leases and the physical HandleWorldPacket Harmony
    // entry remain in their original owners; this is not an alternate ingress.
    internal interface IEtgWorldPacketRoute
    {
        void SendWorldPacket(byte[] packet, PeerHandle target);
        bool BroadcastWorldPacket(byte[] packet);
        void HandleAdmittedUpstream(byte[] packet, PeerHandle source);
        void HandleAdmittedDownstream(byte[] packet, PeerHandle source);
    }

    internal interface IEtgEnemyLifecycleRoute
    {
        void TickEnemy(float dt);
        void EnableEnemy(AIActor actor);
        void SpawnEnemy(byte[] packet);
        void RetireEnemy(byte[] packet);
    }

    // The caller owns one private slot per plugin instance. Publish only a fully
    // validated binding; a failed or duplicate bind cannot alter an existing one.
    internal sealed class EtgDomainRouteBinding
    {
        private readonly IEtgCleanupRoute cleanup;
        private readonly IEtgWorldPacketRoute world;
        private readonly IEtgEnemyLifecycleRoute enemies;

        private EtgDomainRouteBinding(IEtgCleanupRoute cleanup, IEtgWorldPacketRoute world,
            IEtgEnemyLifecycleRoute enemies)
        {
            this.cleanup = cleanup;
            this.world = world;
            this.enemies = enemies;
        }

        internal static void BindOnce(ref EtgDomainRouteBinding slot, IEtgCleanupRoute cleanup,
            IEtgWorldPacketRoute world, IEtgEnemyLifecycleRoute enemies)
        {
            if (cleanup == null) throw new ArgumentNullException("cleanup");
            if (world == null) throw new ArgumentNullException("world");
            if (enemies == null) throw new ArgumentNullException("enemies");
            var binding = new EtgDomainRouteBinding(cleanup, world, enemies);
            if (Interlocked.CompareExchange(ref slot, binding, null) != null)
                throw new InvalidOperationException("Domain routes are already bound.");
        }

        internal void Cleanup(EtgCleanupReason reason)
        {
            switch (reason)
            {
                case EtgCleanupReason.Disconnect: cleanup.OnDisconnect(); return;
                case EtgCleanupReason.Rebind: cleanup.OnRebind(); return;
                case EtgCleanupReason.FloorTransition: cleanup.OnFloorTransition(); return;
                case EtgCleanupReason.Destroy: cleanup.OnDestroy(); return;
                default: throw new ArgumentOutOfRangeException("reason");
            }
        }

        internal void SendWorldPacket(byte[] packet, PeerHandle target) { world.SendWorldPacket(packet, target); }
        internal bool BroadcastWorldPacket(byte[] packet) { return world.BroadcastWorldPacket(packet); }
        internal void HandleAdmittedUpstream(byte[] packet, PeerHandle source) { world.HandleAdmittedUpstream(packet, source); }
        internal void HandleAdmittedDownstream(byte[] packet, PeerHandle source) { world.HandleAdmittedDownstream(packet, source); }

        internal void TickEnemy(float dt) { enemies.TickEnemy(dt); }
        internal void EnableEnemy(AIActor actor) { enemies.EnableEnemy(actor); }
        internal void SpawnEnemy(byte[] packet) { enemies.SpawnEnemy(packet); }
        internal void RetireEnemy(byte[] packet) { enemies.RetireEnemy(packet); }
    }
}
#endif
