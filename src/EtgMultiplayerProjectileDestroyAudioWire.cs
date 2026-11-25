using System;

namespace EtgMultiplayer
{
    internal static class ProjectileDestroyAudioWire
    {
        internal const byte Message = 0x67;
        internal const int Size = 24;
        internal const string EventName = "Play_BOSS_lichC_zap_01";

        internal static byte[] Build(uint projectileId, float positionX, float positionY, float positionZ, byte revision)
        {
            byte[] packet = new byte[Size];
            Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4);
            packet[4] = Message;
            packet[6] = 1;
            packet[7] = revision;
            Buffer.BlockCopy(BitConverter.GetBytes(projectileId), 0, packet, 8, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(positionX), 0, packet, 12, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(positionY), 0, packet, 16, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(positionZ), 0, packet, 20, 4);
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            if (packet == null || packet.Length != Size
                || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic
                || packet[4] != Message || packet[5] != 0 || packet[6] != 1
                || packet[7] != revision || BitConverter.ToUInt32(packet, 8) == 0) return false;
            for (int offset = 12; offset < Size; offset += 4)
            {
                float value = BitConverter.ToSingle(packet, offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            return true;
        }
    }
}
