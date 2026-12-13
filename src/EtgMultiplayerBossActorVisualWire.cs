using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    // #79/#332: current-state authority for authored boss presentation that cannot be
    // inferred from the body clip. The first kind is BroController's persistent enrage VFX;
    // this is deliberately not a health, movement or behavior command.
    // [0..3] magic | [4] 0xD0 | [5] kind | [6] flags | [7] revision
    // [8..9] enemy id | [10..13] per-entity sequence | [14] face phase | [15] reserved zero
    // [16..19] native face elapsed | [20..23] actual face clip time in seconds.
    public static class BossActorVisualWire
    {
        public const byte Message = 0xD0;
        public const byte BroEnrage = 1;
        public const byte Active = 1;
        public const byte FaceNone = 0;
        public const byte FaceHold = 1;
        public const byte FaceOut = 2;
        public const int Size = 24;

        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [FieldOffset(0)] public float F32;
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

        public static byte[] Build(byte kind, bool active, ushort id, uint sequence, byte revision,
            byte facePhase = FaceNone, float faceElapsed = 0f, float faceClipTime = 0f)
        {
            byte[] data = new byte[Size];
            new NativeBytes { U32 = WireProtocol.Magic }.Write4(data, 0);
            data[4] = Message;
            data[5] = kind;
            data[6] = active ? Active : (byte)0;
            data[7] = revision;
            new NativeBytes { U16 = id }.Write2(data, 8);
            new NativeBytes { U32 = sequence }.Write4(data, 10);
            data[14] = facePhase;
            new NativeBytes { F32 = faceElapsed }.Write4(data, 16);
            new NativeBytes { F32 = faceClipTime }.Write4(data, 20);
            return data;
        }

        public static bool Valid(byte[] data, byte revision)
        {
            return ValidRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            if (!(data != null && packetLength == Size
                && BitConverter.ToUInt32(data, packetOffset + 0) == WireProtocol.Magic
                && data[packetOffset + 4] == Message && data[packetOffset + 5] == BroEnrage && (data[packetOffset + 6] & ~Active) == 0
                // Id 0 is a valid enemy id (`EntityIdAllocator`: ids start at 0 and 0 is never a
                // sentinel), so only the sequence must be nonzero here.
                && data[packetOffset + 7] == revision && BitConverter.ToUInt32(data, packetOffset + 10) != 0
                && data[packetOffset + 14] <= FaceOut && data[packetOffset + 15] == 0)) return false;
            float elapsed = BitConverter.ToSingle(data, packetOffset + 16);
            float clipTime = BitConverter.ToSingle(data, packetOffset + 20);
            return elapsed >= 0f && !float.IsInfinity(elapsed)
                && clipTime >= 0f && !float.IsInfinity(clipTime)
                && ((data[packetOffset + 6] & Active) != 0 || data[packetOffset + 14] == FaceNone);
        }

        public static bool IsActive(byte[] data) { return (data[6] & Active) != 0; }
        public static ushort ReadId(byte[] data) { return BitConverter.ToUInt16(data, 8); }
        public static uint ReadSequence(byte[] data) { return BitConverter.ToUInt32(data, 10); }
        public static byte ReadFacePhase(byte[] data) { return data[14]; }
        public static float ReadFaceElapsed(byte[] data) { return BitConverter.ToSingle(data, 16); }
        public static float ReadFaceClipTime(byte[] data) { return BitConverter.ToSingle(data, 20); }
    }
}
