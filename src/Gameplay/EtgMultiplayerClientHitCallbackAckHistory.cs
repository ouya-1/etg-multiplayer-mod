namespace EtgMultiplayer
{
    internal sealed class ClientHitCallbackAckHistory
    {
        private readonly uint[] ring = new uint[64];
        private int cursor;
        private uint epoch;

        internal int Cursor
        {
            get { return cursor; }
        }

        internal bool Contains(uint sequence)
        {
            for (int i = 0; i < ring.Length; i++)
            {
                if (ring[i] == sequence) return true;
            }
            return false;
        }

        internal bool SeenOrRecord(uint epoch, uint sequence)
        {
            if (this.epoch != epoch)
            {
                System.Array.Clear(ring, 0, ring.Length);
                cursor = 0;
                this.epoch = epoch;
            }

            // Keep the full ring for nested and out-of-order ACKs; duplicates do not refresh it.
            if (Contains(sequence)) return true;
            ring[cursor] = sequence;
            cursor = (cursor + 1) % ring.Length;
            return false;
        }
    }
}
