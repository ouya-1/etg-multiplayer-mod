using System;

namespace EtgMultiplayer
{
    public struct KickableEvent
    {
        public int Id, Slot, Sprite;
        public uint Sequence;
        public float X, Y, Z;
        public byte Flags;
    }

    public static class KickableWire
    {
        public const byte EnvironmentKind = 10, Rolling = 1, Broken = 2, Fusing = 4;
        public const int Size = 40;

        public static byte[] Build(uint magic, byte revision, bool request, KickableEvent value)
        {
            byte[] packet = new byte[Size];
            Array.Copy(BitConverter.GetBytes(magic), packet, 4);
            packet[4] = 0x7D;
            packet[6] = (byte)value.Slot;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(value.Id), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(value.Sequence), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(value.X), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(value.Y), 0, packet, 20, 4);
            packet[24] = request ? (byte)6 : (byte)5;
            packet[25] = EnvironmentKind;
            packet[26] = value.Flags;
            Array.Copy(BitConverter.GetBytes(value.Z), 0, packet, 28, 4);
            Array.Copy(BitConverter.GetBytes(value.Sprite), 0, packet, 32, 4);
            return packet;
        }

        public static bool TryRead(byte[] packet, uint magic, byte revision, bool request, out KickableEvent value)
        {
            value = new KickableEvent();
            if (packet == null || packet.Length != Size || BitConverter.ToUInt32(packet, 0) != magic
                || packet[4] != 0x7D || packet[5] != 0 || packet[7] != revision
                || packet[24] != (request ? 6 : 5) || packet[25] != EnvironmentKind
                || packet[27] != 0 || BitConverter.ToUInt32(packet, 36) != 0
                || (request ? packet[6] < 1 || packet[6] > 3 : packet[6] != 0)) return false;
            value = new KickableEvent {
                Id = BitConverter.ToInt32(packet, 8), Sequence = BitConverter.ToUInt32(packet, 12),
                Slot = packet[6], X = BitConverter.ToSingle(packet, 16), Y = BitConverter.ToSingle(packet, 20),
                Flags = packet[26], Z = BitConverter.ToSingle(packet, 28), Sprite = BitConverter.ToInt32(packet, 32)
            };
            return value.Id > 0 && value.Sequence != 0 && Finite(value.X) && Finite(value.Y) && Finite(value.Z)
                && (request ? value.Flags == 0 && value.Sprite == 0 && value.Z == 0f
                    : value.Flags <= (Broken | Fusing)
                        && (value.Flags & (Rolling | Broken)) != (Rolling | Broken) && value.Sprite >= 0);
        }

        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }

        public static bool Supersedes(KickableEvent previous, KickableEvent next)
        {
            return previous.Id == next.Id && unchecked((int)(next.Sequence - previous.Sequence)) > 0
                && ((previous.Flags & Broken) == 0 || (next.Flags & Broken) != 0);
        }
    }
}
