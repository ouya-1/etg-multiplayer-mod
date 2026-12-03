using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    // Partial plugin fixture: only the members the shipped statue-trail runtime calls.
    // Mirrors tests/BeholsterChargeTests.cs; no product behaviour is copied.
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient, hosting, sessionStarted = true, ready = true;
        public int hostFloorCounter = 7, myFloor = 7;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private sealed class EnemyState { public AIActor actor = null; public int floor = 7; public bool visible = true; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, EnemyState> hostBossCandidates = new Dictionary<int, EnemyState>();
        internal readonly HashSet<int> tombstones = new HashSet<int>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<string> logs = new List<string>();
        private bool CanCreateEnemyDummies() { return ready; }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        private void LogBoth(string message) { logs.Add(message); }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }
        private static bool StatueEyeReplicaInRoom(EnemyState state, Dungeonator.RoomHandler room) { return room != null; }
    }
}
