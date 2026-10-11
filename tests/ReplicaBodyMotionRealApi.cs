using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool IsClient, hosting, sessionStarted;
        private const uint Magic = 0x11223344;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private sealed class EnemyState { public AIActor actor; public bool hittable; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private bool IsEnemyTombstoned(int id) { return false; }
        private void BroadcastWorldPacket(byte[] packet) { }
        private static tk2dSprite CreateRocketSprite(tk2dBaseSprite source, string name) { return null; }
    }
}
