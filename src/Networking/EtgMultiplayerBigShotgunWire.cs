using System;
using System.Runtime.InteropServices;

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

        // Environment request (0x7D/kind 18), distinct from the 0x6E presentation frame.
        internal static bool ValidRequestSlice(PacketSlice packet, byte revision)
        {
            return packet.Length == 40
                && packet.ReadUInt32(0) == WireProtocol.Magic && packet[4] == 0x7D
                && packet[5] >= 1 && packet[5] <= 3 && packet[6] == 0 && packet[7] == revision
                && packet.ReadInt32(8) >= 0 && packet.ReadInt32(8) <= ushort.MaxValue
                && packet.ReadUInt32(12) != 0 && IsFinite(packet.ReadSingle(16))
                && IsFinite(packet.ReadSingle(20)) && packet[24] == 6
                && packet[25] == 18 && packet[26] == 0 && packet[27] == 0
                && IsFinite(packet.ReadSingle(36));
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct NativeWord
        {
            [FieldOffset(0)] internal uint UInt;
            [FieldOffset(0)] internal int Int;
            [FieldOffset(0)] internal float Float;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void Write(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        internal static byte[] Build(BigShotgunFrame frame, byte revision)
        {
            byte[] packet = new byte[Size];
            new NativeWord { UInt = WireProtocol.Magic }.Write(packet, 0);
            packet[4] = Message;
            packet[5] = frame.Slot;
            packet[6] = frame.End ? (byte)1 : (byte)0;
            packet[7] = revision;
            new NativeWord { UInt = frame.Id }.Write(packet, 8);
            new NativeWord { UInt = frame.Sequence }.Write(packet, 12);
            new NativeWord { Int = frame.Floor }.Write(packet, 16);
            frame.Enemy.ToByteArray().CopyTo(packet, 20);
            new NativeWord { Int = frame.SpriteId }.Write(packet, 36);
            new NativeWord { Float = frame.X }.Write(packet, 40);
            new NativeWord { Float = frame.Y }.Write(packet, 44);
            new NativeWord { Float = frame.Z }.Write(packet, 48);
            new NativeWord { Float = frame.Rotation }.Write(packet, 52);
            new NativeWord { Float = frame.ScaleX }.Write(packet, 56);
            new NativeWord { Float = frame.ScaleY }.Write(packet, 60);
            new NativeWord { Float = frame.ScaleZ }.Write(packet, 64);
            new NativeWord { Float = frame.OffsetX }.Write(packet, 68);
            new NativeWord { Float = frame.OffsetY }.Write(packet, 72);
            new NativeWord { Float = frame.OffsetZ }.Write(packet, 76);
            new NativeWord { Float = frame.Height }.Write(packet, 80);
            new NativeWord { Int = frame.Layer }.Write(packet, 84);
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
