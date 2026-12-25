using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerIngressState
    {
        private readonly List<StateFrameCoalesceWire.CoalescedSubPacket[]> batches =
            new List<StateFrameCoalesceWire.CoalescedSubPacket[]>();
        internal int BatchDepth;
        internal StateFrameCoalesceWire.CoalescedSubPacket[] UnpackScratch
        {
            get
            {
                if (batches.Count == BatchDepth)
                    batches.Add(new StateFrameCoalesceWire.CoalescedSubPacket[StateFrameCoalesceWire.MaxSubPackets]);
                return batches[BatchDepth];
            }
        }
        internal readonly byte[][] RealtimeBuffers = new byte[StateFrameCoalesceWire.MaxSubPacketBytes + 1][];
        internal readonly Dictionary<int, Stack<byte[]>> ClientDeliveryBuffers = new Dictionary<int, Stack<byte[]>>();
    }
}
