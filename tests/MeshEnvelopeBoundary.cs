using System;

namespace EtgMultiplayer
{
    internal static class StateFrameCoalesceWire
    {
        internal const byte Message = 0x2C;
        internal const int MaxSubPackets = 64;

        internal struct CoalescedSubPacket
        {
            public int Offset;
            public int Length;
            public byte Opcode;
        }

        internal static bool TryUnpackSlices(byte[] data, int offset, int length,
            CoalescedSubPacket[] output, out int count)
        {
            throw new NotSupportedException("Unexpected coalesced mesh batch");
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private readonly StateFrameCoalesceWire.CoalescedSubPacket[] coalescedUnpackScratch = new StateFrameCoalesceWire.CoalescedSubPacket[StateFrameCoalesceWire.MaxSubPackets];
        private static bool IsWorldPayload(byte type) { return type == MsgPlayerMesh || type == MsgPlayerMeshEnds; }
        private static bool TryValidatePacketRange(byte[] data, int start, int length, out bool valid)
        {
            PacketSlice packet = new PacketSlice(data, start, length);
            if (packet[4] == MsgPlayerMesh) valid = IsCompletePlayerMeshSlice(packet);
            else if (packet[4] == MsgPlayerMeshEnds) valid = length >= 8 && packet[6] > 0 && packet[6] <= 240
                && packet[7] == ProtocolRevision && length == 8 + packet[6] * 4;
            else throw new NotSupportedException("Only mesh frame and end payloads belong to this fixture");
            return true;
        }
        private static bool IsCompletePacket(byte[] packet) { throw new NotSupportedException("Unexpected range fallback"); }
        private static bool CanBorrowEnvelopeInner(byte type) { return false; }
        private byte[] BorrowEnvelopeInnerBuffer(int length) { throw new NotSupportedException("Non-mesh buffer"); }
        private bool TryGetClientWorldSender(PeerHandle source, byte type, out Peer peer) { throw new NotSupportedException("Unexpected batch sender"); }
        private void DispatchStateCoalescedBatch(byte[] packet, PeerHandle source, bool client, int count) { throw new NotSupportedException("Unexpected coalesced mesh batch"); }
    }
}
