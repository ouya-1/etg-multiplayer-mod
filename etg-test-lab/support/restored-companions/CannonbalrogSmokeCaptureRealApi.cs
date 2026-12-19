using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : MonoBehaviour
    {
        private bool IsClient, hosting, sessionStarted;
        private uint sessionEpoch;
        private System.Guid wireSessionId;
        private const float PeerTimeout = 8;
        private sealed class Peer { public int assignedSlot; public float lastRx; }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle peer) { return SendResult.Sent; }
        private int hostFloorCounter, myFloor;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private sealed class EnemyState { public AIActor actor; public int floor; public Vector3 net; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private bool HasLiveBosses { get { return enemyStates.Count != 0; } }
        private bool CanCreateEnemyDummies() { return true; }
        private bool IsEnemyTombstoned(int id) { return false; }
        private void LogBoth(string message) { }
        private UnityEngine.Object ResolveEnemyResourcePrefab(string guid) { return null; }
    }
}
