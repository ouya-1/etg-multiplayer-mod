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
}
