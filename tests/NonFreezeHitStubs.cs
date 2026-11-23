using System;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnemyHitFreeze = 0x2C;
        private const byte EnemyHitWolf = 0x30;
        private int? healthEffectDamageSlot = null;

        private struct FreezeEffectSource
        {
            public ushort pickup;
            public byte kind, projectileKind, module, variant, component;
        }

        private sealed class FreezeHitAction
        {
            public Guid target;
            public byte kind;
            public FreezeEffectSource source;
            public float amount, partial;
        }

        private void InstallFreezeHitHooks(Harmony harmony) { }
        private void InstallStunHitHooks(Harmony harmony) { }
        private void InstallHealthEffectHooks(Harmony harmony) { }
        private void InstallWolfHitHooks(Harmony harmony) { }

        private bool HoldWolfHit(int id, byte[] packet, PendingEnemyHit pending)
        {
            if ((packet[6] & 0xFC) == EnemyHitWolf)
                throw new NotSupportedException("Wolf hits are outside this regression fixture.");
            return false;
        }

        private static byte[] BuildFreezeHitPacket(object hit, byte hitKind = EnemyHitFreeze)
        {
            throw new NotSupportedException("Freeze, stun and health/fire hits are outside this regression fixture.");
        }

        private static bool FreezeHitPacketValid(byte[] packet)
        {
            throw new NotSupportedException("Freeze, stun and health/fire hits are outside this regression fixture.");
        }

        private static FreezeHitAction[] ReadFreezeHitActions(byte[] packet)
        {
            if ((packet[6] & 0xFC) == EnemyHitWolf)
                throw new NotSupportedException("Wolf hits are outside this regression fixture.");
            if ((packet[6] & 0xFC) == EnemyHitFreeze || ((packet[6] & 0xFC) == 0x04 && packet.Length > 32))
                throw new NotSupportedException("Freeze, stun and health/fire hits are outside this regression fixture.");
            return null;
        }

        private void ApplyRemoteFreezeHits(AIActor actor, FreezeHitAction[] actions, int slot)
        {
            if (actions != null)
                throw new NotSupportedException("Freeze, stun and health/fire hits are outside this regression fixture.");
        }
    }
}
