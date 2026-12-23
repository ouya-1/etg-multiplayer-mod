using System;

namespace EtgMultiplayer
{
    public struct CrestDoorEvent
    {
        public int Id;
        public uint Sequence;
        public float X, Y;
    }

    public static class CrestDoorWire
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct CrestWireBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint U;
            [System.Runtime.InteropServices.FieldOffset(0)] public float F;
            [System.Runtime.InteropServices.FieldOffset(0)] public int I;
            [System.Runtime.InteropServices.FieldOffset(0)] private byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] private byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] private byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] private byte b3;

            public void Write4(byte[] data, int at)
            {
                data[at] = b0;
                data[at + 1] = b1;
                data[at + 2] = b2;
                data[at + 3] = b3;
            }
        }

        public const byte EnvironmentKind = 11;
        public const int Size = 40;
        // Client -> host only.  [24] is the request status and [26] is the
        // requester's slot (the crest holder in that process's inventory).
        public const byte RequestStatus = 7;
        public const int StatusOffset = 24;
        public const int SlotOffset = 26;

        public static byte[] Build(uint magic, byte revision, CrestDoorEvent value)
        {
            byte[] packet = new byte[Size];
            new CrestWireBits { U = magic }.Write4(packet, 0);
            packet[4] = 0x7D;
            packet[7] = revision;
            new CrestWireBits { I = value.Id }.Write4(packet, 8);
            new CrestWireBits { U = value.Sequence }.Write4(packet, 12);
            new CrestWireBits { F = value.X }.Write4(packet, 16);
            new CrestWireBits { F = value.Y }.Write4(packet, 20);
            packet[24] = 5;
            packet[25] = EnvironmentKind;
            packet[26] = 1;
            return packet;
        }

        public static bool TryRead(byte[] packet, uint magic, byte revision, out CrestDoorEvent value)
        {
            return TryReadSlice(new PacketSlice(packet), magic, revision, out value);
        }

        private static bool TryReadSlice(PacketSlice packet, uint magic, byte revision, out CrestDoorEvent value)
        {
            value = new CrestDoorEvent();
            if (packet.Length != Size || packet.ReadUInt32(0) != magic
                || packet[4] != 0x7D || packet[5] != 0 || packet[6] != 0 || packet[7] != revision
                || packet[24] != 5 || packet[25] != EnvironmentKind || packet[26] != 1) return false;
            for (int i = 27; i < Size; i++) if (packet[i] != 0) return false;
            value.Id = packet.ReadInt32(8);
            value.Sequence = packet.ReadUInt32(12);
            value.X = packet.ReadSingle(16);
            value.Y = packet.ReadSingle(20);
            return value.Id > 0 && value.Sequence != 0
                && !float.IsNaN(value.X) && !float.IsInfinity(value.X)
                && !float.IsNaN(value.Y) && !float.IsInfinity(value.Y);
        }

        public static byte[] BuildRequest(uint magic, byte revision, byte slot,
            int id, uint txn, float x, float y)
        {
            byte[] packet = new byte[Size];
            new CrestWireBits { U = magic }.Write4(packet, 0);
            packet[4] = 0x7D;
            packet[5] = slot;
            packet[7] = revision;
            new CrestWireBits { I = id }.Write4(packet, 8);
            new CrestWireBits { U = txn }.Write4(packet, 12);
            new CrestWireBits { F = x }.Write4(packet, 16);
            new CrestWireBits { F = y }.Write4(packet, 20);
            packet[24] = RequestStatus;
            packet[25] = EnvironmentKind;
            packet[26] = slot;
            return packet;
        }

        public static bool TryReadRequest(byte[] packet, uint magic, byte revision, byte senderSlot,
            out CrestDoorEvent value)
        {
            return TryReadRequestSlice(new PacketSlice(packet), magic, revision, senderSlot, out value);
        }

        private static bool TryReadRequestSlice(PacketSlice packet, uint magic, byte revision, byte senderSlot,
            out CrestDoorEvent value)
        {
            value = new CrestDoorEvent();
            if (packet.Length != Size || packet.ReadUInt32(0) != magic
                || packet[4] != 0x7D || packet[5] != senderSlot || packet[6] != 0
                || packet[7] != revision || packet[24] != RequestStatus
                || packet[25] != EnvironmentKind || packet[26] != senderSlot || senderSlot > 3) return false;
            for (int i = 27; i < Size; i++) if (packet[i] != 0) return false;
            value.Id = packet.ReadInt32(8);
            value.Sequence = packet.ReadUInt32(12);
            value.X = packet.ReadSingle(16);
            value.Y = packet.ReadSingle(20);
            return value.Id > 0 && value.Sequence != 0
                && !float.IsNaN(value.X) && !float.IsInfinity(value.X)
                && !float.IsNaN(value.Y) && !float.IsInfinity(value.Y);
        }

        public static bool Supersedes(CrestDoorEvent previous, CrestDoorEvent next)
        {
            return previous.Id == next.Id && previous.X == next.X && previous.Y == next.Y
                && unchecked((int)(next.Sequence - previous.Sequence)) > 0;
        }

        // The envelope gate sees both directions of kind 11: the host's
        // completed-state event and the client's request.
        public static bool IsCompletePacket(byte[] packet, uint magic, byte revision)
        {
            return IsCompletePacketSlice(new PacketSlice(packet), magic, revision);
        }

        internal static bool IsCompletePacketSlice(PacketSlice packet, uint magic, byte revision)
        {
            if (packet.Length != Size || packet.ReadUInt32(0) != magic
                || packet[4] != 0x7D || packet[7] != revision) return false;
            if (packet[StatusOffset] == RequestStatus)
            {
                CrestDoorEvent request;
                return TryReadRequestSlice(packet, magic, revision, packet[5], out request);
            }
            CrestDoorEvent state;
            return TryReadSlice(packet, magic, revision, out state);
        }
    }
}
