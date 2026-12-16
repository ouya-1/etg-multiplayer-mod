using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    public static class BabyDragunWire
    {
        public const byte Message = 0xF4;
        public const byte MsgBabyDragunPose = 0x6F;
        public const int HeaderSize = 24;
        public const int BirthSize = 36;
        public const int PartSize = 32;
        public const int MaxSegments = 20;
        public const int MaxParts = MaxSegments + 1;
        public const byte Revision = WireProtocol.Revision;
        public const int OwnerSlotOffset = 20;
        public const int BirthItemOffset = 24;
        public const int BirthRoomXOffset = 28;
        public const int BirthRoomYOffset = 32;

        public const byte KindBirth = 1;
        public const byte KindPose = 2;
        public const byte KindTerminal = 3;

        public const byte PartHead = 0;
        public const byte FlagVisible = 1;
        public const byte FlagFlipX = 2;
        public const byte FlagFlipY = 4;
        private const byte FlagKnown = FlagVisible | FlagFlipX | FlagFlipY;

        public const int InstanceKeyOffset = 12;
        public const int CompanionKeyOffset = 16;
        public const int SequenceOffset = 8;
        public const int PartIndexOffset = 0;
        public const int PartFlagsOffset = 1;
        public const int PartSpriteOffset = 2;
        public const int PartXOffset = 4;
        public const int PartYOffset = 8;
        public const int PartZOffset = 12;
        public const int PartAngleOffset = 16;
        public const int PartScaleXOffset = 20;
        public const int PartScaleYOffset = 24;
        public const int PartHeightOffset = 28;

        public static byte[] BuildBirth(uint sequence, uint instanceKey, uint companionKey, int itemId,
            int segmentCount, int roomX, int roomY, byte ownerSlot, byte revision)
        {
            if (sequence == 0 || instanceKey == 0 || companionKey == 0 || itemId <= 0
                || segmentCount < 1 || segmentCount > MaxSegments || ownerSlot > 3) return null;
            byte[] packet = new byte[BirthSize];
            WriteHeader(packet, KindBirth, (byte)segmentCount, revision, sequence, instanceKey, companionKey,
                ownerSlot);
            new PartBytes { Word = unchecked((uint)(itemId)) }.Put32(packet, BirthItemOffset);
            new PartBytes { Word = unchecked((uint)(roomX)) }.Put32(packet, BirthRoomXOffset);
            new PartBytes { Word = unchecked((uint)(roomY)) }.Put32(packet, BirthRoomYOffset);
            return packet;
        }

        public static byte[] BuildTerminal(uint sequence, uint instanceKey, uint companionKey, byte ownerSlot,
            byte revision)
        {
            if (sequence == 0 || instanceKey == 0 || companionKey == 0 || ownerSlot > 3) return null;
            byte[] packet = new byte[HeaderSize];
            WriteHeader(packet, KindTerminal, 0, revision, sequence, instanceKey, companionKey, ownerSlot);
            return packet;
        }

        // Match BitConverter's native byte order without an array per field.
        [StructLayout(LayoutKind.Explicit)]
        private struct PartBytes
        {
            [FieldOffset(0)] public uint Word;
            [FieldOffset(0)] public ushort Sprite;
            [FieldOffset(0)] public float Single;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Put16(byte[] packet, int at)
            {
                packet[at] = b0;
                packet[at + 1] = b1;
            }

            public void Put32(byte[] packet, int at)
            {
                Put16(packet, at);
                packet[at + 2] = b2;
                packet[at + 3] = b3;
            }
        }

        public static byte[] BuildPose(uint sequence, uint instanceKey, uint companionKey,
            BabyDragunPart[] parts, int count, byte ownerSlot, byte revision)
        {
            if (sequence == 0 || instanceKey == 0 || companionKey == 0 || parts == null
                || count < 1 || count > MaxParts || count > parts.Length || ownerSlot > 3) return null;
            byte[] packet = new byte[HeaderSize + count * PartSize];
            WriteHeader(packet, KindPose, (byte)count, revision, sequence, instanceKey, companionKey, ownerSlot);
            for (int partIndex = 0; partIndex < count; partIndex++)
            {
                BabyDragunPart part = parts[partIndex];
                int at = HeaderSize + partIndex * PartSize;
                packet[at + PartIndexOffset] = part.Index;
                packet[at + PartFlagsOffset] = part.Flags;
                new PartBytes { Sprite = part.SpriteId }.Put16(packet, at + PartSpriteOffset);
                new PartBytes { Single = part.X }.Put32(packet, at + PartXOffset);
                new PartBytes { Single = part.Y }.Put32(packet, at + PartYOffset);
                new PartBytes { Single = part.Z }.Put32(packet, at + PartZOffset);
                new PartBytes { Single = part.Angle }.Put32(packet, at + PartAngleOffset);
                new PartBytes { Single = part.ScaleX }.Put32(packet, at + PartScaleXOffset);
                new PartBytes { Single = part.ScaleY }.Put32(packet, at + PartScaleYOffset);
                new PartBytes { Single = part.HeightOffGround }.Put32(packet, at + PartHeightOffset);
            }
            return packet;
        }

        private static void WriteHeader(byte[] packet, byte kind, byte count, byte revision, uint sequence,
            uint instanceKey, uint companionKey, byte ownerSlot)
        {
            new PartBytes { Word = unchecked((uint)(WireProtocol.Magic)) }.Put32(packet, 0);
            packet[4] = kind == KindPose ? MsgBabyDragunPose : Message;
            packet[5] = kind;
            packet[6] = count;
            packet[7] = revision;
            new PartBytes { Word = sequence }.Put32(packet, 8);
            new PartBytes { Word = instanceKey }.Put32(packet, 12);
            new PartBytes { Word = companionKey }.Put32(packet, 16);
            packet[20] = ownerSlot;
        }

        public static bool Valid(byte[] data, byte revision)
        {
            return ValidRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidRange(byte[] data, int start, int packetLength, byte revision)
        {
            if (data == null || packetLength < HeaderSize
                || BitConverter.ToUInt32(data, start) != WireProtocol.Magic
                || data[start + 4] != (data[start + 5] == KindPose ? MsgBabyDragunPose : Message) || data[start + 7] != revision
                || BitConverter.ToUInt32(data, start + 8) == 0
                || BitConverter.ToUInt32(data, start + 12) == 0
                || BitConverter.ToUInt32(data, start + 16) == 0
                || data[start + 20] > 3 || data[start + 21] != 0 || data[start + 22] != 0 || data[start + 23] != 0) return false;
            switch (data[start + 5])
            {
                case KindBirth:
                    return packetLength == BirthSize && data[start + 6] >= 1 && data[start + 6] <= MaxSegments
                        && BitConverter.ToInt32(data, start + BirthItemOffset) > 0;
                case KindTerminal:
                    return packetLength == HeaderSize && data[start + 6] == 0;
                case KindPose:
                {
                    int count = data[start + 6];
                    if (count < 1 || count > MaxParts || packetLength != HeaderSize + count * PartSize)
                        return false;
                    uint seen = 0;
                    for (int partIndex = 0; partIndex < count; partIndex++)
                    {
                        int at = HeaderSize + partIndex * PartSize;
                        int index = data[start + at + PartIndexOffset];
                        uint bit = 1u << index;
                        if (index >= count || (seen & bit) != 0 || (data[start + at + PartFlagsOffset] & ~FlagKnown) != 0)
                            return false;
                        seen |= bit;
                        for (int offset = PartXOffset; offset <= PartHeightOffset; offset += 4)
                            if (!Finite(BitConverter.ToSingle(data, start + at + offset)))
                                return false;
                    }
                    return true;
                }
            }
            return false;
        }

        public static int ReadSegmentCount(byte[] data)
        {
            if (data == null || data.Length < HeaderSize || data[5] != KindBirth) return 0;
            return data[6];
        }

        public static int ReadItemId(byte[] data)
        {
            if (data == null || data.Length != BirthSize || data[5] != KindBirth) return 0;
            return BitConverter.ToInt32(data, BirthItemOffset);
        }

        public static int ReadPartCount(byte[] data)
        {
            if (data == null || data.Length < HeaderSize || data[5] != KindPose) return 0;
            return data[6];
        }

        public static BabyDragunPart ReadPart(byte[] data, int partIndex)
        {
            if (data == null || partIndex < 0 || data.Length < HeaderSize || data[5] != KindPose
                || partIndex >= data[6]) return new BabyDragunPart();
            int at = HeaderSize + partIndex * PartSize;
            BabyDragunPart part = new BabyDragunPart();
            part.Index = data[at + PartIndexOffset];
            part.Flags = data[at + PartFlagsOffset];
            part.SpriteId = BitConverter.ToUInt16(data, at + PartSpriteOffset);
            part.X = BitConverter.ToSingle(data, at + PartXOffset);
            part.Y = BitConverter.ToSingle(data, at + PartYOffset);
            part.Z = BitConverter.ToSingle(data, at + PartZOffset);
            part.Angle = BitConverter.ToSingle(data, at + PartAngleOffset);
            part.ScaleX = BitConverter.ToSingle(data, at + PartScaleXOffset);
            part.ScaleY = BitConverter.ToSingle(data, at + PartScaleYOffset);
            part.HeightOffGround = BitConverter.ToSingle(data, at + PartHeightOffset);
            return part;
        }

        public static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }

    public struct BabyDragunPart
    {
        public byte Index;
        public byte Flags;
        public ushort SpriteId;
        public float X;
        public float Y;
        public float Z;
        public float Angle;
        public float ScaleX;
        public float ScaleY;
        public float HeightOffGround;
    }
}
