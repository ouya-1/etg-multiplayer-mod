using System;

namespace EtgMultiplayer
{
    // Bounded memory for tombstones that had to leave the fixed-size dictionary.
    //
    // The plan (section 6.4) forbids silently forgetting a tombstone: a late
    // spawn or snapshot for an id that was already removed must never resurrect
    // the entity, even after the tombstone cache hits its cap.  The old code
    // evicted the oldest tombstone and lost the fact entirely (review P1-08).
    //
    // This is a fixed-size Bloom filter over evicted ids.  It is pure System
    // code so the rule ("evict 8193 ids, then a definition for the oldest one
    // is still rejected") is verified without the game.  False positives only
    // suppress a *new* spawn for an id that happens to hash into the set, which
    // is the safe direction: the invariant is "never resurrect a removed
    // entity"; the cost is a bounded, counted chance of skipping an id nobody
    // has seen.  At 32 bits per entry and four hashes the false-positive rate
    // is about 1/5000.
    public sealed class TombstoneBloomFilter
    {
        private readonly int bitsPerEntry;
        private readonly int hashCount;
        private readonly uint[] words;
        private int inserted;

        public TombstoneBloomFilter(int capacity, int bitsPerEntry, int hashCount)
        {
            if (capacity < 1) capacity = 1;
            if (bitsPerEntry < 8) bitsPerEntry = 8;
            if (hashCount < 1) hashCount = 1;
            this.bitsPerEntry = bitsPerEntry;
            this.hashCount = hashCount;
            long bits = (long)capacity * bitsPerEntry;
            words = new uint[(int)((bits + 31) / 32)];
        }

        public static TombstoneBloomFilter ForTombstones(int capacity)
        {
            return new TombstoneBloomFilter(capacity, 32, 4);
        }

        public int Count { get { return inserted; } }
        public int WordCount { get { return words.Length; } }

        private void SetBit(long bit)
        {
            words[(int)(bit >> 5)] |= 1u << (int)(bit & 31);
        }

        private bool GetBit(long bit)
        {
            return (words[(int)(bit >> 5)] & (1u << (int)(bit & 31))) != 0;
        }

        private long BitCount { get { return (long)words.Length * 32; } }

        // Two independent 32-bit mixes (FNV-style and a 32-bit murmur finaliser)
        // give four decorrelated bit positions without extra state.
        private void Positions(int id, out long first, out long second, out long third, out long fourth)
        {
            uint value = unchecked((uint)id);
            uint h1 = 2166136261u;
            h1 = (h1 ^ (value & 0xFFu)) * 16777619u;
            h1 = (h1 ^ ((value >> 8) & 0xFFu)) * 16777619u;
            h1 = (h1 ^ ((value >> 16) & 0xFFu)) * 16777619u;
            h1 = (h1 ^ ((value >> 24) & 0xFFu)) * 16777619u;
            uint h2 = value * 2654435761u;
            h2 ^= h2 >> 16;
            h2 *= 2246822519u;
            h2 ^= h2 >> 13;
            long bits = BitCount;
            first = h1 % bits;
            second = (h1 + h2) % bits;
            third = (h1 + 2L * h2) % bits;
            fourth = (h1 + 3L * h2) % bits;
        }

        public void Add(int id)
        {
            long a, b, c, d;
            Positions(id, out a, out b, out c, out d);
            SetBit(a); SetBit(b); SetBit(c); SetBit(d);
            inserted++;
        }

        // True when the id may have been evicted (never a false negative for an
        // inserted id).
        public bool MightContain(int id)
        {
            long a, b, c, d;
            Positions(id, out a, out b, out c, out d);
            return GetBit(a) && GetBit(b) && GetBit(c) && GetBit(d);
        }

        public void Clear()
        {
            Array.Clear(words, 0, words.Length);
            inserted = 0;
        }
    }
}
