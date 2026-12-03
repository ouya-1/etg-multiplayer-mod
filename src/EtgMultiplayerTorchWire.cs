using System;

namespace EtgMultiplayer
{
    internal struct TorchEvent
    {
        internal int Id, DamageTypes;
        internal uint Revision;
        internal float X, Y, VelocityX, VelocityY;
        internal byte Slot;
        internal bool Request, Lit;
    }

    internal static class TorchWire
    {
        internal const byte EnvironmentKind = 14;
        internal const byte HitRequest = 7, Lit = 1, Doused = 2;
        internal const int Size = 40;
        internal const int BeamHitFlag = 1 << 30;

        internal static byte[] Build(TorchEvent value, byte revision)
        {
            byte[] packet = new byte[Size];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4);
            packet[4] = 0x7D;
            packet[5] = value.Slot;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(value.Id), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(value.Revision), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(value.X), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(value.Y), 0, packet, 20, 4);
            packet[24] = value.Request ? HitRequest : value.Lit ? Lit : Doused;
            packet[25] = EnvironmentKind;
            Array.Copy(BitConverter.GetBytes(value.DamageTypes), 0, packet, 26, 4);
            Array.Copy(BitConverter.GetBytes(value.VelocityX), 0, packet, 30, 4);
            Array.Copy(BitConverter.GetBytes(value.VelocityY), 0, packet, 34, 4);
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
                || packet[38] != 0 || packet[39] != 0 || packet.ReadInt32(8) <= 0
                || packet.ReadUInt32(12) == 0) return false;
            if (packet[24] == HitRequest)
            {
                if (packet[5] < 1 || packet[5] > 3) return false;
            }
            else if ((packet[24] != Lit && packet[24] != Doused) || packet[5] != 0
                || packet.ReadInt32(26) != 0) return false;
            return Finite(packet.ReadSingle(16)) && Finite(packet.ReadSingle(20))
                && Finite(packet.ReadSingle(30)) && Finite(packet.ReadSingle(34));
        }

        private static bool Finite(float number)
        {
            return !float.IsNaN(number) && !float.IsInfinity(number);
        }

        internal static TorchEvent Read(byte[] packet)
        {
            return new TorchEvent { Id = BitConverter.ToInt32(packet, 8), Revision = BitConverter.ToUInt32(packet, 12),
                X = BitConverter.ToSingle(packet, 16), Y = BitConverter.ToSingle(packet, 20),
                DamageTypes = BitConverter.ToInt32(packet, 26), VelocityX = BitConverter.ToSingle(packet, 30),
                VelocityY = BitConverter.ToSingle(packet, 34), Slot = packet[5],
                Request = packet[24] == HitRequest, Lit = packet[24] == Lit };
        }
    }
}
