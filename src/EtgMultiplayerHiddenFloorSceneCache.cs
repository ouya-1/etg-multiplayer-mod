using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class HiddenFloorSceneCache
    {
        internal CrestDoorController[] CrestDoors { get; private set; }
        internal SecretFloorInteractableController[] SecretInteractables { get; private set; }
        internal FireplaceController[] Fireplaces { get; private set; }
        internal SellCellController[] SellCells { get; private set; }
        internal HellDragZoneController[] HellDragZones { get; private set; }
        internal ResourcefulRatMinesHiddenTrapdoor[] RatTrapdoors { get; private set; }
        internal SimpleSecretRoomTrigger[] SimpleSecretSwitches { get; private set; }
        internal BabyDragunJailController[] BabyDragunJails { get; private set; }
        internal DemonFaceController[] DemonFaces { get; private set; }

        private int? floor;
        private int roomCount;

        internal HiddenFloorSceneCache() { Clear(); }

        internal void Clear()
        {
            floor = null;
            CrestDoors = new CrestDoorController[0];
            SecretInteractables = new SecretFloorInteractableController[0];
            Fireplaces = new FireplaceController[0];
            SellCells = new SellCellController[0];
            HellDragZones = new HellDragZoneController[0];
            RatTrapdoors = new ResourcefulRatMinesHiddenTrapdoor[0];
            SimpleSecretSwitches = new SimpleSecretRoomTrigger[0];
            BabyDragunJails = new BabyDragunJailController[0];
            DemonFaces = new DemonFaceController[0];
        }

        internal bool IsCurrent(int currentFloor, int currentRoomCount)
        {
            return floor == currentFloor && roomCount == currentRoomCount;
        }

        internal void RefreshIfNeeded(int currentFloor, int currentRoomCount)
        {
            if (IsCurrent(currentFloor, currentRoomCount)) return;

            CrestDoors = Resources.FindObjectsOfTypeAll<CrestDoorController>();
            SecretInteractables = Resources.FindObjectsOfTypeAll<SecretFloorInteractableController>();
            Fireplaces = Resources.FindObjectsOfTypeAll<FireplaceController>();
            RefreshSellCells();
            HellDragZones = Resources.FindObjectsOfTypeAll<HellDragZoneController>();
            RatTrapdoors = Resources.FindObjectsOfTypeAll<ResourcefulRatMinesHiddenTrapdoor>();
            SimpleSecretSwitches = Resources.FindObjectsOfTypeAll<SimpleSecretRoomTrigger>();
            BabyDragunJails = Resources.FindObjectsOfTypeAll<BabyDragunJailController>();
            DemonFaces = Resources.FindObjectsOfTypeAll<DemonFaceController>();
            floor = currentFloor;
            roomCount = currentRoomCount;
        }

        internal SellCellController[] RefreshSellCells()
        {
            SellCells = Resources.FindObjectsOfTypeAll<SellCellController>();
            return SellCells;
        }
    }
}
