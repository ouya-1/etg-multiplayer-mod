using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal sealed class TrapLookupCache<T> where T : class
    {
        internal const float RebuildCooldownSeconds = 2f;

        private readonly Dictionary<int, T> byId = new Dictionary<int, T>();
        private object cachedDungeon;
        private bool warm;
        private float nextRebuildAt;

        internal int Count { get { return byId.Count; } }
        internal bool IsWarm { get { return warm; } }
        internal Dictionary<int, T>.ValueCollection Values { get { return byId.Values; } }

        internal void Clear()
        {
            byId.Clear();
            cachedDungeon = null;
            warm = false;
            nextRebuildAt = 0f;
        }

        internal void SyncDungeon(object dungeon)
        {
            if (object.ReferenceEquals(cachedDungeon, dungeon)) return;
            cachedDungeon = dungeon;
            byId.Clear();
            warm = false;
            nextRebuildAt = 0f;
        }

        internal bool TryGetCached(int id, out T item)
        {
            return byId.TryGetValue(id, out item);
        }

        internal void Remove(int id)
        {
            byId.Remove(id);
        }

        internal bool ShouldRebuild(float now)
        {
            return !warm || now == 0f || now >= nextRebuildAt;
        }

        internal void BeginRebuild(float now)
        {
            byId.Clear();
            warm = true;
            nextRebuildAt = now + RebuildCooldownSeconds;
        }

        internal void AddRebuilt(int id, T item)
        {
            if (id > 0 && item != null) byId[id] = item;
        }
    }

    internal static class TrapAndNpcLookupRules
    {
        internal static bool NeedsGunslingNpcRescan(object cachedDungeon, object currentDungeon,
            bool cacheExists, bool hasAliveEntry, float now, float nextEmptyScanAt)
        {
            if (!object.ReferenceEquals(cachedDungeon, currentDungeon) || !cacheExists) return true;
            return !hasAliveEntry && (now == 0f || now >= nextEmptyScanAt);
        }
    }

    // #E4: Exponential backoff, short-TTL negative cache, and early-start queue for floor trap indexing.
    // Kept in EtgMultiplayerTrapLookupCache.cs so offline TrapIndex slice tests compile cleanly.
    internal static class FloorTrapIndexBackoff
    {
        private const int MaxPendingEarly = 256;
        private const float NegativeCacheTtlSeconds = 1.5f;
        private const int NegativeCacheMask = 255;

        private struct NegativeSlot
        {
            public int id;
            public float expireAt;
        }

        internal static int MissStreak;
        internal static readonly List<object> PendingEarlyTraps = new List<object>(MaxPendingEarly);
        private static readonly NegativeSlot[] NegativeSlots = new NegativeSlot[NegativeCacheMask + 1];

        private static void ClearNegativeCache()
        {
            System.Array.Clear(NegativeSlots, 0, NegativeSlots.Length);
        }

        internal static void Reset()
        {
            MissStreak = 0;
            PendingEarlyTraps.Clear();
            ClearNegativeCache();
        }

        internal static void QueueEarly(object trap)
        {
            if (trap == null || PendingEarlyTraps.Count >= MaxPendingEarly) return;
            PendingEarlyTraps.Add(trap);
        }

        internal static void OnTrapIndexed(int id)
        {
            MissStreak = 0;
            if (id > 0)
            {
                int idx = id & NegativeCacheMask;
                if (NegativeSlots[idx].id == id) NegativeSlots[idx].id = 0;
            }
        }

        internal static bool IsNegativelyCached(int id, float now)
        {
            if (id <= 0) return false;
            int idx = id & NegativeCacheMask;
            if (NegativeSlots[idx].id != id) return false;
            if (now < NegativeSlots[idx].expireAt) return true;
            NegativeSlots[idx].id = 0;
            return false;
        }

        internal static void RecordMiss(int id, float now)
        {
            if (id <= 0) return;
            int idx = id & NegativeCacheMask;
            NegativeSlots[idx].id = id;
            NegativeSlots[idx].expireAt = now + NegativeCacheTtlSeconds;
        }

        internal static float NextRefreshInterval(float baseSeconds, bool discoveredChange)
        {
            if (discoveredChange)
            {
                MissStreak = 0;
                ClearNegativeCache();
                return baseSeconds;
            }
            MissStreak++;
            if (MissStreak <= 1) return baseSeconds;
            if (MissStreak == 2) return 2.0f;
            if (MissStreak == 3) return 5.0f;
            return 10.0f;
        }
    }
}
