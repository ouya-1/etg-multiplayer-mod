using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting, sessionStarted;
        private int hostFloorCounter, myFloor;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private sealed class EnemyState { public AIActor actor; public int floor; public bool visible; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private bool CanCreateEnemyDummies() { return true; }
        private bool IsEnemyTombstoned(int id) { return false; }
        private void LogBoth(string message) { }
        private bool BroadcastWorldPacket(byte[] packet) { return true; }
        private bool TryFindEnemyActor(AIActor actor, out int id) { id = -1; return false; }
    }
}
