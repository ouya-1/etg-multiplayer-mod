namespace EtgMultiplayer
{
    internal sealed class HiddenFloorEntryDwell
    {
        private readonly float[] abbey;
        private readonly float[] secretStairs;
        private readonly float[] sellPit;

        internal HiddenFloorEntryDwell(int slotCount)
        {
            abbey = new float[slotCount];
            secretStairs = new float[slotCount];
            sellPit = new float[slotCount];
        }

        internal float AddAbbey(int slot, float elapsed)
        {
            abbey[slot] += elapsed;
            return abbey[slot];
        }

        internal float AddSecretStairs(int slot, float elapsed)
        {
            secretStairs[slot] += elapsed;
            return secretStairs[slot];
        }

        internal float AddSellPit(int slot, float elapsed)
        {
            sellPit[slot] += elapsed;
            return sellPit[slot];
        }

        internal void ClearUnseenAbbey(uint seenMask)
        {
            ClearUnseen(abbey, seenMask);
        }

        internal void ClearUnseenSecretStairs(uint seenMask)
        {
            ClearUnseen(secretStairs, seenMask);
        }

        internal void ClearUnseenSellPit(uint seenMask)
        {
            ClearUnseen(sellPit, seenMask);
        }

        internal void ClearSellPit(int slot)
        {
            sellPit[slot] = 0f;
        }

        internal void ClearAll()
        {
            System.Array.Clear(abbey, 0, abbey.Length);
            System.Array.Clear(secretStairs, 0, secretStairs.Length);
            System.Array.Clear(sellPit, 0, sellPit.Length);
        }

        private static void ClearUnseen(float[] values, uint seenMask)
        {
            // Slot 0 is local and is not part of a remote-entry scan.
            for (int slot = 1; slot < values.Length; slot++)
            {
                if ((seenMask & (1u << slot)) == 0u) values[slot] = 0f;
            }
        }
    }
}
