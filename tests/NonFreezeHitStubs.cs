using System;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnemyHitFreeze = 0x2C;

        private sealed class FreezeHitAction
        {
            public Guid target;
        }

        private void InstallFreezeHitHooks(Harmony harmony) { }
        private void InstallStunHitHooks(Harmony harmony) { }

        private static byte[] BuildFreezeHitPacket(object hit)
        {
            throw new NotSupportedException("Freeze and stun hits are outside this regression fixture.");
        }

        private static bool FreezeHitPacketValid(byte[] packet)
        {
            throw new NotSupportedException("Freeze and stun hits are outside this regression fixture.");
        }

        private static FreezeHitAction[] ReadFreezeHitActions(byte[] packet)
        {
            if ((packet[6] & 0xFC) == EnemyHitFreeze)
                throw new NotSupportedException("Freeze and stun hits are outside this regression fixture.");
            return null;
        }

        private void ApplyRemoteFreezeHits(AIActor actor, FreezeHitAction[] actions, int slot)
        {
            if (actions != null)
                throw new NotSupportedException("Freeze and stun hits are outside this regression fixture.");
        }
    }
}
