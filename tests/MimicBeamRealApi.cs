using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Only plugin-owned integration dependencies are stubbed; Unity/game APIs are real.
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting, sessionStarted;
        private int myFloor, hostFloorCounter;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private sealed class EnemyState
        {
            public bool hasCapturedBeam;
            public AIActor actor;
            public int floor;
            public bool visible, gunHidden;
        }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private bool CanCreateEnemyDummies() { return false; }
        private bool IsEnemyTombstoned(int id) { return false; }
        private bool TryFindEnemyActor(AIActor actor, out int id) { id = 0; return false; }
        private bool BroadcastWorldPacket(byte[] packet) { return false; }
        private void LogBoth(string text) { }
        private struct StatusLogSample { }
        private void LogStatusSample(ref StatusLogSample sample, string message, float now, bool canRepeat) { LogBoth(message); }
    }
}
