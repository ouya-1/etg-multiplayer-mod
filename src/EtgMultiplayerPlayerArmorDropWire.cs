using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    public struct PlayerArmorDropEvent
    {
        public byte Slot;
        public bool Alternate;
        public uint Sequence;
        public float X, Y, Z, Height, Spin;
    }

    public static class PlayerArmorDropWire
    {
        public const byte Message = 0xE1;
        public const int Size = 32;

        [StructLayout(LayoutKind.Explicit)]
        private struct NativeWord
        {
            [FieldOffset(0)] internal uint Unsigned;
            [FieldOffset(0)] internal int Signed;
            [FieldOffset(0)] internal float Single;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void CopyTo(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        public static byte[] Build(PlayerArmorDropEvent value, byte revision)
        {
            byte[] packet = new byte[Size];
            new NativeWord { Unsigned = WireProtocol.Magic }.CopyTo(packet, 0);
            packet[4] = Message;
            packet[5] = value.Slot;
            packet[6] = value.Alternate ? (byte)1 : (byte)0;
            packet[7] = revision;
            new NativeWord { Unsigned = value.Sequence }.CopyTo(packet, 8);
            new NativeWord { Single = value.X }.CopyTo(packet, 12);
            new NativeWord { Single = value.Y }.CopyTo(packet, 16);
            new NativeWord { Single = value.Z }.CopyTo(packet, 20);
            new NativeWord { Single = value.Height }.CopyTo(packet, 24);
            new NativeWord { Single = value.Spin }.CopyTo(packet, 28);
            return packet;
        }

        public static bool Valid(byte[] packet, byte revision)
        {
            return ValidSlice(new PacketSlice(packet), revision);
        }

        internal static bool ValidSlice(PacketSlice packet, byte revision)
        {
            if (packet.Length != Size || packet.ReadUInt32(0) != WireProtocol.Magic
                || packet[4] != Message || packet[5] > 3 || packet[6] > 1 || packet[7] != revision
                || packet.ReadUInt32(8) == 0) return false;
            for (int offset = 12; offset < Size; offset += 4)
            {
                float value = packet.ReadSingle(offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            return packet.ReadSingle(24) >= 0f;
        }

        public static PlayerArmorDropEvent Read(byte[] packet)
        {
            return new PlayerArmorDropEvent {
                Slot = packet[5], Alternate = packet[6] != 0, Sequence = BitConverter.ToUInt32(packet, 8),
                X = BitConverter.ToSingle(packet, 12), Y = BitConverter.ToSingle(packet, 16),
                Z = BitConverter.ToSingle(packet, 20), Height = BitConverter.ToSingle(packet, 24),
                Spin = BitConverter.ToSingle(packet, 28)
            };
        }
    }
}
