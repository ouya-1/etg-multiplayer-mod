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

    public partial class EtgMultiplayerPlugin
    {
        private static IList<SimpleSecretRoomTrigger> cachedSimpleSecretSwitches
        { get { return HiddenFloorSceneCache.Shared.SimpleSecretSwitches; } }
        private static IList<InteractableDoorController> cachedInteractableDoors
        { get { return HiddenFloorSceneCache.Shared.Candidates<InteractableDoorController>(); } }
        private static IList<ComplexSecretRoomTrigger> cachedComplexSecretTriggers
        { get { return HiddenFloorSceneCache.Shared.Candidates<ComplexSecretRoomTrigger>(); } }
        private static IList<BabyDragunJailController> cachedBabyDragunJails
        { get { return HiddenFloorSceneCache.Shared.BabyDragunJails; } }
        private static IList<InvisibleBridgeMaker> cachedInvisibleBridges
        { get { return HiddenFloorSceneCache.Shared.Candidates<InvisibleBridgeMaker>(); } }
        private static IList<GungeonEggItem> cachedGungeonEggs
        { get { return HiddenFloorSceneCache.Shared.Candidates<GungeonEggItem>(); } }

        private static void ClearExtraTrapLookupCaches()
        {
            HiddenFloorSceneCache.Shared.Clear();
        }

        private static bool EnsureExtraTrapLookupCache()
        {
            Dungeon dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
            return EnsureHiddenFloorSceneCache(dungeon);
        }

        private static T FindExtraTrapInCache<T>(IList<T> cache, int id, Vector2 position, float maxSq,
            bool includeInactiveValidScene)
            where T : Component
        {
            T nearest = null;
            float best = maxSq;
            for (int i = 0; i < cache.Count; i++)
            {
                T item = cache[i];
                if (item == null || item.transform == null || !item.gameObject.activeInHierarchy) continue;
                if (EnvironmentId(EnvironmentTrap, item) == id) return item;
                float sq = ((Vector2)item.transform.position - position).sqrMagnitude;
                if (sq <= best) { best = sq; nearest = item; }
            }
            if (nearest != null || !includeInactiveValidScene) return nearest;
            for (int i = 0; i < cache.Count; i++)
            {
                T item = cache[i];
                if (item == null || item.transform == null || item.gameObject.activeInHierarchy
                    || !item.gameObject.scene.IsValid()) continue;
                if (EnvironmentId(EnvironmentTrap, item) == id) return item;
                float sq = ((Vector2)item.transform.position - position).sqrMagnitude;
                if (sq <= best) { best = sq; nearest = item; }
            }
            return nearest;
        }
    }
}
