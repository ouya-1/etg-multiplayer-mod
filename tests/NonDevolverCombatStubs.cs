using System;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnemyHitDevolver = 0x28;
        private HealthHaver devolvingHealth = null;

        private bool HoldDevolverHit(int id, byte[] packet, PendingEnemyHit pending)
        {
            if ((packet[6] & 0xFC) == EnemyHitDevolver)
                throw new NotSupportedException("Devolver is outside this regression fixture.");
            if ((packet[6] & 0xFC) == EnemyHitFreeze)
                throw new NotSupportedException("Freeze hits are outside this regression fixture.");
            return false;
        }

        private static string[] ReadDevolverTargets(byte[] packet)
        {
            if ((packet[6] & 0xFC) == EnemyHitDevolver)
                throw new NotSupportedException("Devolver is outside this regression fixture.");
            return null;
        }

        private void ApplyRemoteDevolver(AIActor actor, string[] targets, int slot)
        {
            if (targets != null)
                throw new NotSupportedException("Devolver is outside this regression fixture.");
        }

        private static bool DevolverHitPacketValid(byte[] packet)
        {
            throw new NotSupportedException("Devolver is outside this regression fixture.");
        }

        private void InstallDevolverHooks(Harmony harmony) { }
    }
}
