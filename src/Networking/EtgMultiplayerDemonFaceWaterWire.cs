using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal struct DemonFaceWaterEvent
    {
        internal int Id;
        internal uint Sequence;
        internal float X, Y;
        internal byte Slot;
        internal bool Request;
    }

    internal static class DemonFaceWaterWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [FieldOffset(0)] internal uint U32;
            [FieldOffset(0)] internal int I32;
            [FieldOffset(0)] internal float F32;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void Write4(byte[] data, int offset)
            {
                data[offset] = b0;
                data[offset + 1] = b1;
                data[offset + 2] = b2;
                data[offset + 3] = b3;
            }
        }

        internal const byte EnvironmentKind = 15;
        internal const int Size = 40;

        internal static byte[] Build(DemonFaceWaterEvent value, byte revision)
        {
            byte[] packet = new byte[Size];
            new NativeBytes { U32 = WireProtocol.Magic }.Write4(packet, 0);
            packet[4] = 0x7D;
            packet[5] = value.Slot;
            packet[7] = revision;
            new NativeBytes { I32 = value.Id }.Write4(packet, 8);
            new NativeBytes { U32 = value.Sequence }.Write4(packet, 12);
            new NativeBytes { F32 = value.X }.Write4(packet, 16);
            new NativeBytes { F32 = value.Y }.Write4(packet, 20);
            packet[24] = value.Request ? (byte)6 : (byte)5;
            packet[25] = EnvironmentKind;
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidSlice(new PacketSlice(packet), revision);
        }

        internal static bool ValidSlice(PacketSlice packet, byte revision)
        {
            if (packet.Length != Size || packet.ReadUInt32(0) != WireProtocol.Magic
                || packet[4] != 0x7D || packet[6] != 0 || packet[7] != revision || packet[25] != EnvironmentKind
                || (packet[24] == 6 ? packet[5] < 1 || packet[5] > 3 : packet[24] != 5 || packet[5] != 0)
                || packet.ReadInt32(8) <= 0 || packet.ReadUInt32(12) == 0) return false;
            float horizontal = packet.ReadSingle(16), vertical = packet.ReadSingle(20);
            if (float.IsNaN(horizontal) || float.IsInfinity(horizontal)
                || float.IsNaN(vertical) || float.IsInfinity(vertical)) return false;
            for (int index = 26; index < Size; index++) if (packet[index] != 0) return false;
            return true;
        }

        internal static DemonFaceWaterEvent Read(byte[] packet)
        {
            return new DemonFaceWaterEvent { Id = BitConverter.ToInt32(packet, 8),
                Sequence = BitConverter.ToUInt32(packet, 12), X = BitConverter.ToSingle(packet, 16),
                Y = BitConverter.ToSingle(packet, 20), Slot = packet[5], Request = packet[24] == 6 };
        }
    }
}
