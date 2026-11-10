using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool hosting, sessionStarted;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private sealed class EnemyState { public AIActor actor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private int EnemyIdForActor(AIActor actor) { return -1; }
        private bool IsEnemyTombstoned(int enemyId) { return false; }
        private bool BroadcastWorldPacket(byte[] packet) { return false; }
        private void LogBoth(string text) { }
    }
}
