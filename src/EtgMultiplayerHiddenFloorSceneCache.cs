using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private CrestDoorController[] cachedCrestDoors = new CrestDoorController[0];
        private SecretFloorInteractableController[] cachedSecretInteractables = new SecretFloorInteractableController[0];
        private FireplaceController[] cachedFireplaces = new FireplaceController[0];
        private SellCellController[] cachedSellCells = new SellCellController[0];
        private HellDragZoneController[] cachedHellDragZones = new HellDragZoneController[0];
        private ResourcefulRatMinesHiddenTrapdoor[] cachedRatTrapdoors = new ResourcefulRatMinesHiddenTrapdoor[0];
        private SimpleSecretRoomTrigger[] cachedSimpleSecretSwitches = new SimpleSecretRoomTrigger[0];
        private BabyDragunJailController[] cachedBabyDragunJails = new BabyDragunJailController[0];
        private DemonFaceController[] cachedDemonFaces = new DemonFaceController[0];

        private const int HiddenFloorKindCount = 9;
        private int hiddenFloorCacheFloor = int.MinValue;
        private double hiddenFloorScanStart;
        private int hiddenFloorScanSlot;

        private void TickHiddenFloorForLivingRemotes(GameManager gm)
        {
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                Peer remote;
                if (!TryLivingRemotePos(slot, out remote)) continue;
                RefreshHiddenFloorCacheIfNeeded(false);
                WakeOccupiedHiddenFloorRooms(gm.Dungeon);
                TickRemoteHiddenFloorEntries(gm, gm.Dungeon);
                return;
            }
            if (hiddenFloorCacheFloor == int.MinValue) return;
            // No consumer until a living peer returns; don't carry partial stair dwell across the gap.
            hiddenFloorCacheFloor = int.MinValue;
            Array.Clear(abbeyRemoteDwell, 0, abbeyRemoteDwell.Length);
            Array.Clear(secretStairsRemoteDwell, 0, secretStairsRemoteDwell.Length);
        }

        private void RefreshHiddenFloorCacheIfNeeded(bool force)
        {
            double now = Time.unscaledTime;
            int dueSlot = (int)((now - hiddenFloorScanStart) * (HiddenFloorKindCount / 0.5));
            if (force || hiddenFloorCacheFloor != hostFloorCounter || dueSlot - hiddenFloorScanSlot >= HiddenFloorKindCount)
            {
                // Cold floor, explicit refresh, or an entire missed cycle: one current snapshot per kind.
                for (int kind = 0; kind < HiddenFloorKindCount; kind++) RefreshHiddenFloorKind(kind);
                hiddenFloorCacheFloor = hostFloorCounter;
                hiddenFloorScanStart = now;
                hiddenFloorScanSlot = 0;
                return;
            }
            // Split the original half-second cycle across ticks. Catch up *all* due kinds on a late tick.
            while (hiddenFloorScanSlot < dueSlot) RefreshHiddenFloorKind(hiddenFloorScanSlot++ % HiddenFloorKindCount);
        }

        private void RefreshHiddenFloorKind(int kind)
        {
            // Room registries/Start omit sleeping objects. The rat grate can also add rooms after generation.
            switch (kind)
            {
                case 0: cachedCrestDoors = Resources.FindObjectsOfTypeAll<CrestDoorController>(); break;
                case 1: cachedSecretInteractables = Resources.FindObjectsOfTypeAll<SecretFloorInteractableController>(); break;
                case 2: cachedFireplaces = Resources.FindObjectsOfTypeAll<FireplaceController>(); break;
                case 3: cachedSellCells = Resources.FindObjectsOfTypeAll<SellCellController>(); break;
                case 4: cachedHellDragZones = Resources.FindObjectsOfTypeAll<HellDragZoneController>(); break;
                case 5: cachedRatTrapdoors = Resources.FindObjectsOfTypeAll<ResourcefulRatMinesHiddenTrapdoor>(); break;
                case 6: cachedSimpleSecretSwitches = Resources.FindObjectsOfTypeAll<SimpleSecretRoomTrigger>(); break;
                case 7: cachedBabyDragunJails = Resources.FindObjectsOfTypeAll<BabyDragunJailController>(); break;
                case 8: cachedDemonFaces = Resources.FindObjectsOfTypeAll<DemonFaceController>(); break;
            }
        }
    }
}
