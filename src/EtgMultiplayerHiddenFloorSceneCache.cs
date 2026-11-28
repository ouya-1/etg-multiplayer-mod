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

        private const int KindCount = 9;
        internal const double CycleSeconds = 2.5;
        private int? floor;
        private double scanStart;
        private int scanSlot;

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

        internal bool Invalidate()
        {
            bool wasCurrent = floor.HasValue;
            floor = null;
            return wasCurrent;
        }

        internal bool IsCurrent(int currentFloor) { return floor == currentFloor; }

        internal void RefreshIfNeeded(int currentFloor, bool force)
        {
            double now = Time.unscaledTime;
            int dueSlot = (int)((now - scanStart) * (KindCount / CycleSeconds));
            if (force || floor != currentFloor || dueSlot - scanSlot >= KindCount)
            {
                // Cold floor, explicit refresh, or an entire missed cycle: one current snapshot per kind.
                for (int kind = 0; kind < KindCount; kind++) RefreshKind(kind);
                floor = currentFloor;
                scanStart = now;
                scanSlot = 0;
                return;
            }
            // Split the original half-second cycle across ticks. Catch up *all* due kinds on a late tick.
            while (scanSlot < dueSlot) RefreshKind(scanSlot++ % KindCount);
        }

        internal SellCellController[] RefreshSellCells()
        {
            SellCells = Resources.FindObjectsOfTypeAll<SellCellController>();
            return SellCells;
        }

        private void RefreshKind(int kind)
        {
            // Room registries/Start omit sleeping objects. The rat grate can also add rooms after generation.
            switch (kind)
            {
                case 0: CrestDoors = Resources.FindObjectsOfTypeAll<CrestDoorController>(); break;
                case 1: SecretInteractables = Resources.FindObjectsOfTypeAll<SecretFloorInteractableController>(); break;
                case 2: Fireplaces = Resources.FindObjectsOfTypeAll<FireplaceController>(); break;
                case 3: RefreshSellCells(); break;
                case 4: HellDragZones = Resources.FindObjectsOfTypeAll<HellDragZoneController>(); break;
                case 5: RatTrapdoors = Resources.FindObjectsOfTypeAll<ResourcefulRatMinesHiddenTrapdoor>(); break;
                case 6: SimpleSecretSwitches = Resources.FindObjectsOfTypeAll<SimpleSecretRoomTrigger>(); break;
                case 7: BabyDragunJails = Resources.FindObjectsOfTypeAll<BabyDragunJailController>(); break;
                case 8: DemonFaces = Resources.FindObjectsOfTypeAll<DemonFaceController>(); break;
            }
        }
    }
}
