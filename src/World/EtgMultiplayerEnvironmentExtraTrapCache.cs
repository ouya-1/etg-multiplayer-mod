using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public static class ExtraTrapLookupPolicy
    {
        public const float RefreshSeconds = HiddenFloorSceneCache.RefreshSeconds;

        public static bool NeedsRefresh(bool sameDungeon, float now, float refreshAt)
        {
            return !sameDungeon || now >= refreshAt;
        }

        public static float NextRefreshAt(float now)
        {
            return now + RefreshSeconds;
        }

        public static float ResolveReplayDelay(int attempts, int maxAttempts, float fastDelay, float slowDelay)
        {
            return attempts >= maxAttempts ? slowDelay : fastDelay;
        }
    }

    internal static class ExtraTrapLookupCache
    {
        internal static IList<SimpleSecretRoomTrigger> SimpleSecretSwitches
        { get { return HiddenFloorSceneCache.Shared.SimpleSecretSwitches; } }
        internal static IList<InteractableDoorController> InteractableDoors
        { get { return HiddenFloorSceneCache.Shared.Candidates<InteractableDoorController>(); } }
        internal static IList<ComplexSecretRoomTrigger> ComplexSecretTriggers
        { get { return HiddenFloorSceneCache.Shared.Candidates<ComplexSecretRoomTrigger>(); } }
        internal static IList<BabyDragunJailController> BabyDragunJails
        { get { return HiddenFloorSceneCache.Shared.BabyDragunJails; } }
        internal static IList<InvisibleBridgeMaker> InvisibleBridges
        { get { return HiddenFloorSceneCache.Shared.Candidates<InvisibleBridgeMaker>(); } }
        internal static IList<GungeonEggItem> GungeonEggs
        { get { return HiddenFloorSceneCache.Shared.Candidates<GungeonEggItem>(); } }

        internal static void Clear()
        {
            HiddenFloorSceneCache.Shared.Clear();
        }

        internal static T Find<T>(IList<T> cache, int id, Vector2 position, float maxSq,
            bool includeInactiveValidScene, Func<Component, int> networkId)
            where T : Component
        {
            T nearest = null;
            float best = maxSq;
            for (int i = 0; i < cache.Count; i++)
            {
                T item = cache[i];
                if (item == null || item.transform == null || !item.gameObject.activeInHierarchy) continue;
                if (networkId(item) == id) return item;
                float sq = ((Vector2)item.transform.position - position).sqrMagnitude;
                if (sq <= best) { best = sq; nearest = item; }
            }
            if (!includeInactiveValidScene) return nearest;
            // A sleeping exact ID outranks proximity, but active neighbors win distance fallback.
            bool hasActiveNeighbor = nearest != null;
            for (int i = 0; i < cache.Count; i++)
            {
                T item = cache[i];
                if (item == null || item.transform == null || item.gameObject.activeInHierarchy
                    || !item.gameObject.scene.IsValid()) continue;
                if (networkId(item) == id) return item;
                if (hasActiveNeighbor) continue;
                float sq = ((Vector2)item.transform.position - position).sqrMagnitude;
                if (sq <= best) { best = sq; nearest = item; }
            }
            return nearest;
        }

        internal static T FindExact<T>(IList<T> cache, int id, bool includeInactiveValidScene,
            Func<Component, int> networkId)
            where T : Component
        {
            for (int i = 0; i < cache.Count; i++)
            {
                T item = cache[i];
                if (item == null || item.transform == null || !item.gameObject.activeInHierarchy) continue;
                if (networkId(item) == id) return item;
            }
            if (!includeInactiveValidScene) return null;
            for (int i = 0; i < cache.Count; i++)
            {
                T item = cache[i];
                if (item == null || item.transform == null || item.gameObject.activeInHierarchy
                    || !item.gameObject.scene.IsValid()) continue;
                if (networkId(item) == id) return item;
            }
            return null;
        }
    }
}
