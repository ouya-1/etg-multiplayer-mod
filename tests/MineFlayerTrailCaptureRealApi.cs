using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : MonoBehaviour
    {
        private const float ProjectileSnapshotInterval = 0.05f;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private bool IsClient, hosting, sessionStarted;
        private int hostFloorCounter;
        private System.Guid wireSessionId;
        private uint sessionEpoch;
        private const float PeerTimeout = 8;
        private sealed class Peer { public int assignedSlot; public float lastRx; }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle peer) { return SendResult.Sent; }
        private sealed class EnemyState { public AIActor actor; public int floor; }
        private sealed class NetworkProjectile
        {
            public uint id;
            public int owner;
            public byte kind, module, variant;
            public ushort template;
            public Projectile projectile;
        }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private bool HasLiveBosses { get { return enemyStates.Count != 0; } }
        private readonly Dictionary<uint, NetworkProjectile> hostProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly HashSet<uint> removedProjectileIds = new HashSet<uint>();
        private bool BroadcastWorldPacket(byte[] packet) { return true; }
        private string ResourceGuidFor(int id) { return null; }
        private AIActor ResolveEnemyTemplate(int id) { return null; }
        private bool CanCreateEnemyDummies() { return true; }
        private bool IsEnemyTombstoned(int id) { return false; }
        private void LogBoth(string message) { }
    }
}
