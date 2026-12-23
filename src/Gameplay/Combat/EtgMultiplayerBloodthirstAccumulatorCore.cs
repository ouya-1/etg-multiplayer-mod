using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerBloodthirstAccumulatorCore
    {
        private int clientBloodthirstFloor = int.MinValue;
        private readonly Dictionary<int, float> clientBloodthirstPendingDamage = new Dictionary<int, float>();
        private readonly Dictionary<int, float> clientBloodthirstLastFlushAt = new Dictionary<int, float>();

        internal int AuraFloor { get { return clientBloodthirstFloor; } }

        internal void Reset(int floor)
        {
            clientBloodthirstFloor = floor;
            clientBloodthirstPendingDamage.Clear();
            clientBloodthirstLastFlushAt.Clear();
        }

        internal bool TryAccumulate(int id, float frameDamage, float now, out float damage)
        {
            float acc;
            if (!clientBloodthirstPendingDamage.TryGetValue(id, out acc)) acc = 0f;
            acc += frameDamage;
            float lastFlush;
            if (!clientBloodthirstLastFlushAt.TryGetValue(id, out lastFlush)) lastFlush = -999f;
            if (MasteryHiddenFloorRules.ShouldFlushAuraAccumulatedDamage(acc, now - lastFlush, 1.0f, 0.2f, 0.05f))
            {
                clientBloodthirstPendingDamage[id] = 0f;
                clientBloodthirstLastFlushAt[id] = now;
                damage = acc;
                return true;
            }
            clientBloodthirstPendingDamage[id] = acc;
            damage = 0f;
            return false;
        }
    }
}
