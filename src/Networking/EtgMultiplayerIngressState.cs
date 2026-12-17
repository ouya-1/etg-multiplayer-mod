namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerIngressState
    {
        internal readonly StateFrameCoalesceWire.CoalescedSubPacket[] UnpackScratch =
            new StateFrameCoalesceWire.CoalescedSubPacket[StateFrameCoalesceWire.MaxSubPackets];
        internal readonly byte[][] RealtimeBuffers = new byte[StateFrameCoalesceWire.MaxSubPacketBytes + 1][];
    }
}
