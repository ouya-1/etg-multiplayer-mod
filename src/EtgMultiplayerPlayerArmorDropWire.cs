using System;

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

        public static byte[] Build(PlayerArmorDropEvent value, byte revision)
        {
            byte[] packet = new byte[Size];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4);
            packet[4] = Message;
            packet[5] = value.Slot;
            packet[6] = value.Alternate ? (byte)1 : (byte)0;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(value.Sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(value.X), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(value.Y), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(value.Z), 0, packet, 20, 4);
            Array.Copy(BitConverter.GetBytes(value.Height), 0, packet, 24, 4);
            Array.Copy(BitConverter.GetBytes(value.Spin), 0, packet, 28, 4);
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
