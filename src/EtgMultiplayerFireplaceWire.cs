using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    public struct FireplaceEvent
    {
        public int Id;
        public uint Sequence;
        public float X, Y;
        public byte Flags, Slot;
    }

    public static class FireplaceWire
    {
        public const byte EnvironmentKind = 9;
        public const byte Extinguished = 1, Flipped = 2;
        public const int Size = 40;

        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [FieldOffset(0)] public float F32;
            [FieldOffset(0)] public int I32;
            [FieldOffset(0)] public uint U32;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write4(byte[] data, int offset)
            {
                data[offset] = b0;
                data[offset + 1] = b1;
                data[offset + 2] = b2;
                data[offset + 3] = b3;
            }
        }

        public static byte[] Build(uint magic, byte revision, bool request, FireplaceEvent value)
        {
            byte[] packet = new byte[Size];
            new NativeBytes { U32 = magic }.Write4(packet, 0);
            packet[4] = 0x7D;
            packet[5] = value.Slot;
            packet[7] = revision;
            new NativeBytes { I32 = value.Id }.Write4(packet, 8);
            new NativeBytes { U32 = value.Sequence }.Write4(packet, 12);
            new NativeBytes { F32 = value.X }.Write4(packet, 16);
            new NativeBytes { F32 = value.Y }.Write4(packet, 20);
            packet[24] = request ? (byte)6 : (byte)5;
            packet[25] = EnvironmentKind;
            packet[26] = value.Flags;
            return packet;
        }

        public static bool TryRead(byte[] packet, uint magic, byte revision, bool request,
            out FireplaceEvent value)
        {
            value = new FireplaceEvent();
            if (packet == null || packet.Length != Size || BitConverter.ToUInt32(packet, 0) != magic
                || packet[4] != 0x7D || packet[7] != revision || packet[6] != 0
                || packet[24] != (request ? 6 : 5) || packet[25] != EnvironmentKind
                || (request ? packet[5] < 1 || packet[5] > 3 || packet[26] != 0
                    : packet[5] != 0 || packet[26] > 3)) return false;
            for (int i = 27; i < Size; i++) if (packet[i] != 0) return false;
            value.Id = BitConverter.ToInt32(packet, 8);
            value.Sequence = BitConverter.ToUInt32(packet, 12);
            value.X = BitConverter.ToSingle(packet, 16);
            value.Y = BitConverter.ToSingle(packet, 20);
            value.Flags = packet[26];
            value.Slot = packet[5];
            return value.Id > 0 && value.Sequence != 0
                && !float.IsNaN(value.X) && !float.IsInfinity(value.X)
                && !float.IsNaN(value.Y) && !float.IsInfinity(value.Y);
        }

        public static bool Supersedes(FireplaceEvent previous, FireplaceEvent next)
        {
            return previous.Id == next.Id && previous.X == next.X && previous.Y == next.Y
                && unchecked((int)(next.Sequence - previous.Sequence)) > 0
                && (next.Flags & previous.Flags) == previous.Flags;
        }
    }
}
