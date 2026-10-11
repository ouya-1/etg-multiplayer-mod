namespace EtgMultiplayer
{
    // F5: exact per-floor terminal-state memory.  The wire enemy id is a
    // ushort, so a floor's whole dead-id space is 65536 bits = 8 KiB.  Every
    // buried id is recorded here exactly, and a tombstone that expires out of
    // the timestamped dictionary stays in this ledger, so "over 600 seconds
    // old" can never resurrect an enemy and no live id is ever rejected by a
    // probabilistic guess (the Bloom filter produced 7 such false rejections
    // on the plan's stress shape).  The Bloom remains for the bounded-eviction
    // diagnostics only; it no longer decides spawns.
    public sealed class TombstoneLedger
    {
        public const int IdSpace = 65536;
        private readonly ulong[] words = new ulong[IdSpace / 64];
        private int count;

        public int Count { get { return count; } }

        public void Add(int id)
        {
            if (id < 0 || id >= IdSpace) return;
            ulong before = words[id >> 6];
            words[id >> 6] = before | 1ul << (id & 63);
            if (words[id >> 6] != before) count++;
        }

        public bool Contains(int id)
        {
            if (id < 0 || id >= IdSpace) return false;
            return (words[id >> 6] & 1ul << (id & 63)) != 0;
        }

        public void Clear()
        {
            System.Array.Clear(words, 0, words.Length);
            count = 0;
        }
    }
}
