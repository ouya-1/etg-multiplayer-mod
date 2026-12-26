using System;
using System.Runtime.InteropServices;
using System.Text;

namespace EtgMultiplayer
{
    public static class RatTheftRules
    {
        public static bool ShouldAllowHostRatTheftOnTrackedPickup(
            bool isHost,
            bool sessionActive,
            byte pedestalVariant,
            bool claimed,
            bool isBeingSold,
            bool hasRainbowGroup,
            bool hasOwner,
            bool isDroppedByPlayer,
            bool nativeIgnoredByRat,
            bool registeringRatReplacement)
        {
            if (!isHost || !sessionActive) return false;
            if (pedestalVariant != 0 || claimed || isBeingSold || hasRainbowGroup) return false;
            if (nativeIgnoredByRat || registeringRatReplacement) return false;
            // Allow public world drops (owner == Guid.Empty) and player-dropped items (state.flags & 1 != 0).
            // Never allow hidden personal copies of other players' chest/boss rewards.
            return !hasOwner || isDroppedByPlayer;
        }

        public static bool HasUnusedRatRingCharge(int teamRingCount, int usedOnFloor)
        {
            return teamRingCount > 0 && usedOnFloor < teamRingCount;
        }
    }

    public static class RatTheftVisualWire
    {
        public const byte Message = 0x38;
        public const byte KindStart = 1;
        public const byte KindCancel = 2;
        public const byte KindComplete = 3;
        public const byte FlagUsedRing = 0x01;
        public const int HeaderSize = 22;
        public const int MaxNameBytes = 128;
        private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

        public struct Frame
        {
            public byte Kind;
            public byte Flags;
            public int NetId;
            public float X;
            public float Y;
            public string TargetItemName;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [FieldOffset(0)] public float F32;
            [FieldOffset(0)] public int I32;
            [FieldOffset(0)] public uint U32;
            [FieldOffset(0)] public ushort U16;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write2(byte[] data, int offset)
            {
                data[offset] = b0;
                data[offset + 1] = b1;
            }

            public void Write4(byte[] data, int offset)
            {
                data[offset] = b0;
                data[offset + 1] = b1;
                data[offset + 2] = b2;
                data[offset + 3] = b3;
            }
        }

        public static byte[] Write(byte revision, byte kind, byte flags, int netId, float x, float y, string targetItemName)
        {
            if (kind < KindStart || kind > KindComplete) return null;
            if ((flags & ~FlagUsedRing) != 0) return null;
            if (netId <= 0 || !IsFinite(x) || !IsFinite(y)) return null;
            byte[] nameBytes = string.IsNullOrEmpty(targetItemName)
                ? new byte[0]
                : Encoding.UTF8.GetBytes(targetItemName);
            int nameLen = nameBytes.Length;
            if (nameLen > MaxNameBytes)
            {
                // Truncate safely on UTF-8 character boundary.
                nameLen = MaxNameBytes;
                while (nameLen > 0 && (nameBytes[nameLen] & 0xC0) == 0x80) nameLen--;
            }
            byte[] packet = new byte[HeaderSize + nameLen];
            new NativeBytes { U32 = WireProtocol.Magic }.Write4(packet, 0);
            packet[4] = Message;
            packet[5] = kind;
            packet[6] = flags;
            packet[7] = revision;
            new NativeBytes { I32 = netId }.Write4(packet, 8);
            new NativeBytes { F32 = x }.Write4(packet, 12);
            new NativeBytes { F32 = y }.Write4(packet, 16);
            new NativeBytes { U16 = (ushort)nameLen }.Write2(packet, 20);
            if (nameLen > 0) Array.Copy(nameBytes, 0, packet, HeaderSize, nameLen);
            return packet;
        }

        public static bool IsCompletePacket(byte[] data, int offset, int length, byte expectedRevision)
        {
            Frame ignored;
            return TryRead(data, offset, length, expectedRevision, out ignored);
        }

        public static bool IsCompletePacket(byte[] data, byte expectedRevision)
        {
            if (data == null) return false;
            return IsCompletePacket(data, 0, data.Length, expectedRevision);
        }

        public static bool TryRead(byte[] data, byte expectedRevision, out Frame frame)
        {
            if (data == null)
            {
                frame = default(Frame);
                return false;
            }
            return TryRead(data, 0, data.Length, expectedRevision, out frame);
        }

        public static bool TryRead(byte[] data, int offset, int length, byte expectedRevision, out Frame frame)
        {
            frame = default(Frame);
            if (data == null || offset < 0 || length < HeaderSize || offset + length > data.Length) return false;
            if (BitConverter.ToUInt32(data, offset) != WireProtocol.Magic) return false;
            if (data[offset + 4] != Message) return false;
            byte kind = data[offset + 5];
            byte flags = data[offset + 6];
            byte revision = data[offset + 7];
            if (revision != expectedRevision) return false;
            if (kind < KindStart || kind > KindComplete) return false;
            if ((flags & ~FlagUsedRing) != 0) return false;
            int netId = BitConverter.ToInt32(data, offset + 8);
            float x = BitConverter.ToSingle(data, offset + 12);
            float y = BitConverter.ToSingle(data, offset + 16);
            int nameLen = BitConverter.ToUInt16(data, offset + 20);
            if (netId <= 0 || !IsFinite(x) || !IsFinite(y)) return false;
            if (nameLen > MaxNameBytes || length != HeaderSize + nameLen) return false;
            string name;
            try
            {
                name = nameLen > 0 ? StrictUtf8.GetString(data, offset + HeaderSize, nameLen) : string.Empty;
            }
            catch (DecoderFallbackException)
            {
                return false;
            }
            frame.Kind = kind;
            frame.Flags = flags;
            frame.NetId = netId;
            frame.X = x;
            frame.Y = y;
            frame.TargetItemName = name;
            return true;
        }
    }
}
