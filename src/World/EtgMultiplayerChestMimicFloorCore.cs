using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Each domain advances independently, only after its caller's guards.
        private sealed class ChestMimicFloorCore
        {
            private int remoteMimicPassiveTrackedFloor = int.MinValue;
            private bool remoteMimicRingHeldOnFloor;
            private bool remoteMimicToothHeldOnFloor;
            private int clientMimicChestBrokenFloor = int.MinValue;
            private readonly HashSet<int> clientMimicChestBrokenIds = new HashSet<int>();
            private int clientLocalGunDepletionChestFloor = int.MinValue;
            private readonly HashSet<int> clientLocalGunDepletionChestIds = new HashSet<int>();

            internal void EnsureHostFloor(int floor)
            {
                if (remoteMimicPassiveTrackedFloor == floor) return;
                remoteMimicPassiveTrackedFloor = floor;
                RecordHeld(false, false);
            }

            internal bool RingHeld { get { return remoteMimicRingHeldOnFloor; } }
            internal bool ToothHeld { get { return remoteMimicToothHeldOnFloor; } }

            internal void RecordHeld(bool ring, bool tooth)
            {
                remoteMimicRingHeldOnFloor = ring;
                remoteMimicToothHeldOnFloor = tooth;
            }

            internal void EnsureBrokenFloor(int floor)
            {
                if (clientMimicChestBrokenFloor == floor) return;
                clientMimicChestBrokenFloor = floor;
                clientMimicChestBrokenIds.Clear();
            }

            internal bool HasBroken(int actorId)
            {
                return clientMimicChestBrokenIds.Contains(actorId);
            }

            internal void MarkBroken(int actorId)
            {
                clientMimicChestBrokenIds.Add(actorId);
            }

            internal void EnsureLocalFloor(int floor)
            {
                if (clientLocalGunDepletionChestFloor == floor) return;
                clientLocalGunDepletionChestFloor = floor;
                clientLocalGunDepletionChestIds.Clear();
            }

            internal void TrackLocal(int chestId)
            {
                clientLocalGunDepletionChestIds.Add(chestId);
            }

            internal bool IsLocal(int chestId)
            {
                return clientLocalGunDepletionChestIds.Contains(chestId);
            }

            internal void ForgetLocal(int chestId)
            {
                clientLocalGunDepletionChestIds.Remove(chestId);
            }

            internal void ResetMimics()
            {
                remoteMimicPassiveTrackedFloor = int.MinValue;
                remoteMimicRingHeldOnFloor = false;
                remoteMimicToothHeldOnFloor = false;
                clientMimicChestBrokenFloor = int.MinValue;
                clientMimicChestBrokenIds.Clear();
            }

            internal void ResetLocalChests()
            {
                clientLocalGunDepletionChestFloor = int.MinValue;
                clientLocalGunDepletionChestIds.Clear();
            }
        }
    }
}
