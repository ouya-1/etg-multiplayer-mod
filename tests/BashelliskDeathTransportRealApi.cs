using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = WireProtocol.Revision;
        private bool IsClient, hosting, sessionStarted;
        private sealed class EnemyState { public AIActor actor; public Vector2 net; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private sealed class BashelliskDeathCapture { public BashelliskDeathWire.Frame frame; }
        private bool BashelliskCaptureCurrent(BashelliskDeathCapture capture) { return capture != null; }
        private void BroadcastWorldPacket(byte[] packet) { }
        private static AIActor ResolveEnemyResourcePrefab(string guid) { return EnemyDatabase.GetOrLoadByGuid(guid); }
        private void LogBoth(string message) { }
    }
}
