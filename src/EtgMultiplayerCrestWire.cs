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
        public const byte EnvironmentKind = 11;
        public const int Size = 40;

        public static byte[] Build(uint magic, byte revision, CrestDoorEvent value)
        {
            byte[] packet = new byte[Size];
            Array.Copy(BitConverter.GetBytes(magic), packet, 4);
            packet[4] = 0x7D;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(value.Id), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(value.Sequence), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(value.X), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(value.Y), 0, packet, 20, 4);
            packet[24] = 5;
            packet[25] = EnvironmentKind;
            packet[26] = 1;
            return packet;
        }

        public static bool TryRead(byte[] packet, uint magic, byte revision, out CrestDoorEvent value)
        {
            value = new CrestDoorEvent();
            if (packet == null || packet.Length != Size || BitConverter.ToUInt32(packet, 0) != magic
                || packet[4] != 0x7D || packet[5] != 0 || packet[6] != 0 || packet[7] != revision
                || packet[24] != 5 || packet[25] != EnvironmentKind || packet[26] != 1) return false;
            for (int i = 27; i < Size; i++) if (packet[i] != 0) return false;
            value.Id = BitConverter.ToInt32(packet, 8);
            value.Sequence = BitConverter.ToUInt32(packet, 12);
            value.X = BitConverter.ToSingle(packet, 16);
            value.Y = BitConverter.ToSingle(packet, 20);
            return value.Id > 0 && value.Sequence != 0
                && !float.IsNaN(value.X) && !float.IsInfinity(value.X)
                && !float.IsNaN(value.Y) && !float.IsInfinity(value.Y);
        }

        public static bool Supersedes(CrestDoorEvent previous, CrestDoorEvent next)
        {
            return previous.Id == next.Id && previous.X == next.X && previous.Y == next.Y
                && unchecked((int)(next.Sequence - previous.Sequence)) > 0;
        }
    }
}
