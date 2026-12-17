using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // The descriptor stays with the native loader. Only its connection binding
        // and the last advertised ready generation belong to this instance.
        private sealed class FloorReadyCore
        {
            private uint clientReadyAdvertisedEpoch;
            private int clientReadyAdvertisedFloor = -1;
            private Guid clientFloorWaitWire;
            private PeerHandle clientFloorWaitHost;
            private byte clientFloorWaitSlot;

            internal void BeginWait(Guid wire, PeerHandle host, byte slot)
            {
                clientFloorWaitWire = wire;
                clientFloorWaitHost = host;
                clientFloorWaitSlot = slot;
            }

            // Only a validated assignment may replace the wire during reconnect.
            internal void RebindWait(FloorDescriptor wait, uint epoch, int floor,
                PeerHandle host, Guid wire, byte slot)
            {
                if (wait == null || wait.epoch != epoch || wait.generation != floor) return;
                clientFloorWaitHost = host;
                clientFloorWaitWire = wire;
                clientFloorWaitSlot = slot;
            }

            internal bool MatchesWait(Guid wire, PeerHandle host, byte slot, bool allowUnassigned)
            {
                return clientFloorWaitWire == wire && clientFloorWaitHost.Equals(host)
                    && (clientFloorWaitSlot == slot || (allowUnassigned && slot == 0));
            }

            internal bool HasAdvertised(uint epoch, int floor)
            {
                return clientReadyAdvertisedEpoch == epoch && clientReadyAdvertisedFloor == floor;
            }

            internal void RecordReadySent(uint epoch, int floor)
            {
                clientReadyAdvertisedEpoch = epoch;
                clientReadyAdvertisedFloor = floor;
            }

            internal void ForgetAdvertisement()
            {
                clientReadyAdvertisedEpoch = 0u;
                clientReadyAdvertisedFloor = -1;
            }

            internal void ClearWait()
            {
                clientFloorWaitWire = Guid.Empty;
                clientFloorWaitHost = default(PeerHandle);
                clientFloorWaitSlot = 0;
            }
        }
    }
}
