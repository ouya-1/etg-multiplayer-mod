using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool HoldPlayerExplosionHit(int id, byte[] packet, PendingEnemyHit pending)
        {
            if ((packet[6] & 0xFC) == 0x04
                && (packet.Length != 32 || BitConverter.ToSingle(packet, 16) == 0f))
                throw new NotSupportedException("Explosion freeze hits are outside this fixture.");
            return false;
        }
    }
}
