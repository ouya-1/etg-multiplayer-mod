using System;

namespace EtgMultiplayer
{
    internal enum PlayerDustKind : byte
    {
        Run = 1, Water, Ripple, Cheese, Web, Table, Ghost, RatDoor, Custom,
        North, NorthEast, East, SouthEast, South, SouthWest, West, NorthWest, Land
    }

    internal struct PlayerDustEvent
    {
        internal PlayerDustKind Kind;
        internal byte Slot, Character, Flags;
        internal uint Sequence;
        internal float X, Y, Z, Height, Red, Green, Blue, Alpha;
    }

    internal static class PlayerDustWire
    {
        internal const byte Message = 0xDC;
        internal const int Size = 48;
        internal const byte FlipX = 1, FlipY = 2, IgnorePools = 4, WaterColor = 8;

        internal static byte[] Build(PlayerDustEvent value, byte revision)
        {
            byte[] packet = new byte[Size];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4);
            packet[4] = Message;
            packet[5] = value.Slot;
            packet[6] = (byte)value.Kind;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(value.Sequence), 0, packet, 8, 4);
            packet[12] = value.Character;
            packet[13] = value.Flags;
            float[] values = { value.X, value.Y, value.Z, value.Height, value.Red, value.Green, value.Blue, value.Alpha };
            for (int index = 0; index < values.Length; index++)
                Array.Copy(BitConverter.GetBytes(values[index]), 0, packet, 16 + index * 4, 4);
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            if (packet == null || packet.Length != Size || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic
                || packet[4] != Message || packet[5] > 3 || packet[6] < (byte)PlayerDustKind.Run
                || packet[6] > (byte)PlayerDustKind.Land || packet[7] != revision
                || BitConverter.ToUInt32(packet, 8) == 0 || packet[12] > 10
                || (packet[13] & ~15) != 0 || packet[14] != 0 || packet[15] != 0) return false;
            for (int offset = 16; offset < Size; offset += 4)
            {
                float value = BitConverter.ToSingle(packet, offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            return true;
        }

        internal static PlayerDustEvent Read(byte[] packet)
        {
            return new PlayerDustEvent { Slot = packet[5], Kind = (PlayerDustKind)packet[6],
                Sequence = BitConverter.ToUInt32(packet, 8), Character = packet[12], Flags = packet[13],
                X = BitConverter.ToSingle(packet, 16), Y = BitConverter.ToSingle(packet, 20), Z = BitConverter.ToSingle(packet, 24),
                Height = BitConverter.ToSingle(packet, 28), Red = BitConverter.ToSingle(packet, 32),
                Green = BitConverter.ToSingle(packet, 36), Blue = BitConverter.ToSingle(packet, 40), Alpha = BitConverter.ToSingle(packet, 44) };
        }
    }
}
