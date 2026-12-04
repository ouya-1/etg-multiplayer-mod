using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EtgMultiplayer
{
    internal sealed class HiddenFloorSceneCache
    {
        internal static readonly HiddenFloorSceneCache Shared = new HiddenFloorSceneCache();
        internal const float RefreshSeconds = 2f;

        internal CrestDoorController[] CrestDoors { get { return Candidates<CrestDoorController>(); } }
        internal SecretFloorInteractableController[] SecretInteractables { get { return Candidates<SecretFloorInteractableController>(); } }
        internal FireplaceController[] Fireplaces { get { return Candidates<FireplaceController>(); } }
        internal SellCellController[] SellCells { get { return Candidates<SellCellController>(); } }
        internal HellDragZoneController[] HellDragZones { get { return Candidates<HellDragZoneController>(); } }
        internal ResourcefulRatMinesHiddenTrapdoor[] RatTrapdoors { get { return Candidates<ResourcefulRatMinesHiddenTrapdoor>(); } }
        internal SimpleSecretRoomTrigger[] SimpleSecretSwitches { get { return Candidates<SimpleSecretRoomTrigger>(); } }
        internal BabyDragunJailController[] BabyDragunJails { get { return Candidates<BabyDragunJailController>(); } }
        internal DemonFaceController[] DemonFaces { get { return Candidates<DemonFaceController>(); } }

        private Dungeon dungeon;
        private int floor;
        private Scene dungeonScene;
        private int roomCount;
        private float refreshAt;
        private Dungeon goopCatalogDungeon;
        private int goopCatalogFloor;
        private float goopCatalogRefreshAt;
        private AppliesGoopDoerModifier[] goopCatalog;
        private readonly List<GameObject> roots = new List<GameObject>();
        private readonly List<MonoBehaviour> rootComponents = new List<MonoBehaviour>();
        private readonly List<MonoBehaviour> components = new List<MonoBehaviour>();
        private readonly Dictionary<Type, Array> typed = new Dictionary<Type, Array>();

        internal void Clear()
        {
            dungeon = null;
            components.Clear();
            typed.Clear();
            goopCatalogDungeon = null;
            goopCatalog = null;
        }

        internal bool RefreshIfNeeded(Dungeon current, int currentFloor, float now, bool refreshSameFloor)
        {
            if (current == null || current.data == null || !current.gameObject.scene.IsValid())
            {
                if (!ReferenceEquals(dungeon, null)) Clear();
                return false;
            }
            var scene = current.gameObject.scene;
            int currentRoomCount = current.data.rooms == null ? 0 : current.data.rooms.Count;
            bool sameFloor = ReferenceEquals(dungeon, current) && dungeonScene == scene && floor == currentFloor;
            if (sameFloor && roomCount == currentRoomCount && (!refreshSameFloor || now < refreshAt)) return true;

            dungeon = current;
            dungeonScene = scene;
            floor = currentFloor;
            roomCount = currentRoomCount;
            refreshAt = now + RefreshSeconds;
            typed.Clear();
            components.Clear();
            FloorScenes scenes = new FloorScenes(current);
            for (int pass = 0; scenes.ReadRoots(pass, roots); pass++)
            {
                foreach (GameObject root in roots)
                {
                    if (root == null) continue;
                    root.GetComponentsInChildren(true, rootComponents);
                    components.AddRange(rootComponents);
                }
            }
            rootComponents.Clear();
            roots.Clear();
            return true;
        }

        internal T[] Candidates<T>() where T : Component
        {
            Array snapshot;
            if (typed.TryGetValue(typeof(T), out snapshot)) return (T[])snapshot;
            List<T> matches = null;
            for (int index = 0; index < components.Count; index++)
            {
                T item = components[index] as T;
                if (item == null) continue;
                if (matches == null) matches = new List<T>();
                matches.Add(item);
            }
            T[] result = matches == null ? Empty<T>.Items : matches.ToArray();
            typed.Add(typeof(T), result);
            return result;
        }

        internal AppliesGoopDoerModifier[] LoadedGoopCatalog(Dungeon current, int currentFloor, float now)
        {
            if (goopCatalog == null || !ReferenceEquals(goopCatalogDungeon, current)
                || goopCatalogFloor != currentFloor || now >= goopCatalogRefreshAt)
            {
                goopCatalog = Resources.FindObjectsOfTypeAll<AppliesGoopDoerModifier>();
                goopCatalogDungeon = current;
                goopCatalogFloor = currentFloor;
                goopCatalogRefreshAt = now + RefreshSeconds;
            }
            return goopCatalog;
        }

        internal static class Empty<T>
        {
            internal static readonly T[] Items = new T[0];
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static bool EnsureHiddenFloorSceneCache(Dungeon dungeon)
        {
            EtgMultiplayerPlugin plugin = Instance;
            int floor = plugin == null ? 0 : plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter;
            return HiddenFloorSceneCache.Shared.RefreshIfNeeded(dungeon, floor, Time.unscaledTime, true);
        }

        private static T[] HiddenFloorCandidates<T>() where T : Component
        {
            Dungeon dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
            return EnsureHiddenFloorSceneCache(dungeon)
                ? HiddenFloorSceneCache.Shared.Candidates<T>() : HiddenFloorSceneCache.Empty<T>.Items;
        }
    }
}
