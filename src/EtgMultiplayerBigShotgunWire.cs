using System;

namespace EtgMultiplayer
{
    internal sealed class BigShotgunFrame
    {
        internal byte Slot;
        internal bool End;
        internal uint Id, Sequence;
        internal int Floor, SpriteId, Layer;
        internal Guid Enemy;
        internal float X, Y, Z, Rotation, ScaleX, ScaleY, ScaleZ, OffsetX, OffsetY, OffsetZ, Height;
    }

    internal static class BigShotgunWire
    {
        internal const byte Message = 0x6E;
        internal const int Size = 88;

        internal static byte[] Build(BigShotgunFrame frame, byte revision)
        {
            byte[] packet = new byte[Size];
            BitConverter.GetBytes(WireProtocol.Magic).CopyTo(packet, 0);
            packet[4] = Message;
            packet[5] = frame.Slot;
            packet[6] = frame.End ? (byte)1 : (byte)0;
            packet[7] = revision;
            BitConverter.GetBytes(frame.Id).CopyTo(packet, 8);
            BitConverter.GetBytes(frame.Sequence).CopyTo(packet, 12);
            BitConverter.GetBytes(frame.Floor).CopyTo(packet, 16);
            frame.Enemy.ToByteArray().CopyTo(packet, 20);
            BitConverter.GetBytes(frame.SpriteId).CopyTo(packet, 36);
            BitConverter.GetBytes(frame.X).CopyTo(packet, 40);
            BitConverter.GetBytes(frame.Y).CopyTo(packet, 44);
            BitConverter.GetBytes(frame.Z).CopyTo(packet, 48);
            BitConverter.GetBytes(frame.Rotation).CopyTo(packet, 52);
            BitConverter.GetBytes(frame.ScaleX).CopyTo(packet, 56);
            BitConverter.GetBytes(frame.ScaleY).CopyTo(packet, 60);
            BitConverter.GetBytes(frame.ScaleZ).CopyTo(packet, 64);
            BitConverter.GetBytes(frame.OffsetX).CopyTo(packet, 68);
            BitConverter.GetBytes(frame.OffsetY).CopyTo(packet, 72);
            BitConverter.GetBytes(frame.OffsetZ).CopyTo(packet, 76);
            BitConverter.GetBytes(frame.Height).CopyTo(packet, 80);
            BitConverter.GetBytes(frame.Layer).CopyTo(packet, 84);
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int start, int packetLength, byte revision)
        {
            if (packet == null || packetLength != Size
                || BitConverter.ToUInt32(packet, start) != WireProtocol.Magic
                || packet[start + 4] != Message || packet[start + 5] > 3 || packet[start + 6] > 1 || packet[start + 7] != revision
                || BitConverter.ToUInt32(packet, start + 8) == 0 || BitConverter.ToUInt32(packet, start + 12) == 0
                || BitConverter.ToInt32(packet, start + 16) < 0 || BitConverter.ToInt32(packet, start + 16) > ushort.MaxValue
                || BitConverter.ToInt32(packet, start + 36) < 0
                || BitConverter.ToInt32(packet, start + 84) < 0 || BitConverter.ToInt32(packet, start + 84) > 31) return false;
            bool hasGuid = false;
            for (int offset = 20; offset < 36; offset++) hasGuid |= packet[start + offset] != 0;
            if (!hasGuid) return false;
            for (int offset = 40; offset <= 80; offset += 4)
            {
                float value = BitConverter.ToSingle(packet, start + offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            return true;
        }

        internal static BigShotgunFrame ReadValidated(byte[] packet)
        {
            byte[] guid = new byte[16];
            Array.Copy(packet, 20, guid, 0, guid.Length);
            Guid enemy = new Guid(guid);
            if (enemy == Guid.Empty) return null;
            return new BigShotgunFrame {
                Slot = packet[5], End = packet[6] != 0,
                Id = BitConverter.ToUInt32(packet, 8), Sequence = BitConverter.ToUInt32(packet, 12),
                Floor = BitConverter.ToInt32(packet, 16), Enemy = enemy,
                SpriteId = BitConverter.ToInt32(packet, 36),
                X = BitConverter.ToSingle(packet, 40), Y = BitConverter.ToSingle(packet, 44),
                Z = BitConverter.ToSingle(packet, 48), Rotation = BitConverter.ToSingle(packet, 52),
                ScaleX = BitConverter.ToSingle(packet, 56), ScaleY = BitConverter.ToSingle(packet, 60),
                ScaleZ = BitConverter.ToSingle(packet, 64), OffsetX = BitConverter.ToSingle(packet, 68),
                OffsetY = BitConverter.ToSingle(packet, 72), OffsetZ = BitConverter.ToSingle(packet, 76),
                Height = BitConverter.ToSingle(packet, 80), Layer = BitConverter.ToInt32(packet, 84)
            };
        }
    }
}
