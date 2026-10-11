using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : MonoBehaviour
    {
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient, hosting = true, sessionStarted = true, ready = true;
        public uint sessionEpoch = 1;
        public Guid wireSessionId = Guid.NewGuid();
        public int hostFloorCounter = 1, myFloor = 1;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float PeerTimeout = 8f;
        private sealed class Peer { public int assignedSlot; public float lastRx; }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        public readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        public readonly List<byte[]> sentWall = new List<byte[]>();
        public readonly List<PeerHandle> sentWallPeers = new List<PeerHandle>();
        public Func<PeerHandle, byte[], SendResult> adapter;
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle peer)
        {
            sentWall.Add(packet); sentWallPeers.Add(peer);
            return adapter == null ? SendResult.Sent : adapter(peer, packet);
        }
        public AIActor testPrefab;
        private AIActor ResolveEnemyResourcePrefab(string guid) { return testPrefab; }
        private sealed class EnemyState { public AIActor actor; public int floor; public Vector3 net; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        public readonly HashSet<int> tombstones = new HashSet<int>();
        public readonly List<string> messages = new List<string>();
        private bool CanCreateEnemyDummies() { return ready; }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        private void LogBoth(string text) { messages.Add(text); }
    }
}
