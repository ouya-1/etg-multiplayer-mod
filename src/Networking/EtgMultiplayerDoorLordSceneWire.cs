using System;

namespace EtgMultiplayer
{
    public static class DoorLordSceneWire
    {
        public const byte Message = 0xF6;
        public const int PacketSize = 64;
        public const byte KindIntro = 1;
        public const byte KindFinished = 2;
        public const byte KindBlockerSealed = 3;
        public const byte KindBlockerUnsealed = 4;
        public const byte KindClear = 5;
        public const byte FlagHasBlocker = 1;
        public const byte FlagDoorVisible = 2;
        public const byte FlagEyeValid = 4;
        public const byte FlagEyeVisible = 8;
        public const byte FlagEyePlaying = 16;
        public const byte FlagEyePaused = 32;
        public const byte FlagRoomValid = 64;
        public const byte KnownFlags = 127;

        public struct Frame
        {
            public byte kind;
            public byte flags;
            public int enemy;
            public ushort ordinal;
            public uint sequence;
            public float doorX;
            public float doorY;
            public float doorZ;
            public float blockerX;
            public float blockerY;
            public float blockerZ;
            public float eyeTime;
            public int eyeClip;
            public int blockerVariant;
            public int roomX;
            public int roomY;
        }

        public static bool TryRead(byte[] data, byte revision, out Frame frame)
        {
            return TryReadSlice(new PacketSlice(data), revision, out frame);
        }

        internal static bool TryReadSlice(PacketSlice data, byte revision, out Frame frame)
        {
            frame = new Frame();
            if (data.Length != PacketSize || data.ReadUInt32(0) != WireProtocol.Magic
                || data[4] != Message || data[7] != revision)
                return false;
            for (int index = 60; index < PacketSize; index++)
                if (data[index] != 0) return false;
            Frame candidate = new Frame();
            candidate.kind = data[5];
            candidate.flags = data[6];
            candidate.enemy = data.ReadUInt16(8);
            candidate.ordinal = data.ReadUInt16(10);
            candidate.sequence = data.ReadUInt32(12);
            candidate.doorX = data.ReadSingle(16);
            candidate.doorY = data.ReadSingle(20);
            candidate.doorZ = data.ReadSingle(24);
            candidate.blockerX = data.ReadSingle(28);
            candidate.blockerY = data.ReadSingle(32);
            candidate.blockerZ = data.ReadSingle(36);
            candidate.eyeTime = data.ReadSingle(40);
            candidate.eyeClip = data.ReadInt32(44);
            candidate.blockerVariant = data.ReadInt32(48);
            candidate.roomX = data.ReadInt32(52);
            candidate.roomY = data.ReadInt32(56);
            if (candidate.kind < KindIntro || candidate.kind > KindClear
                || (candidate.flags & ~KnownFlags) != 0
                || candidate.sequence == 0 || candidate.ordinal == 0
                || candidate.eyeClip < -1 || candidate.blockerVariant < -1)
                return false;
            if (candidate.kind != KindClear
                && (!IsFinite(candidate.doorX) || !IsFinite(candidate.doorY)
                    || !IsFinite(candidate.doorZ) || !IsFinite(candidate.blockerX)
                    || !IsFinite(candidate.blockerY) || !IsFinite(candidate.blockerZ)
                    || !IsFinite(candidate.eyeTime) || candidate.eyeTime < 0f))
                return false;
            if ((candidate.kind == KindBlockerSealed || candidate.kind == KindBlockerUnsealed)
                && candidate.blockerVariant < 0)
                return false;
            frame = candidate;
            return true;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public ushort Short;
            [System.Runtime.InteropServices.FieldOffset(0)] public uint Unsigned;
            [System.Runtime.InteropServices.FieldOffset(0)] public int Signed;
            [System.Runtime.InteropServices.FieldOffset(0)] public float Single;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte B0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte B1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte B2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte B3;

            public void Write2(byte[] data, int offset)
            {
                data[offset] = B0;
                data[offset + 1] = B1;
            }

            public void Write4(byte[] data, int offset)
            {
                Write2(data, offset);
                data[offset + 2] = B2;
                data[offset + 3] = B3;
            }
        }

        public static byte[] Build(byte revision, Frame frame)
        {
            byte[] data = new byte[PacketSize];
            NativeBytes value = new NativeBytes();
            value.Unsigned = WireProtocol.Magic;
            value.Write4(data, 0);
            data[4] = Message;
            data[5] = frame.kind;
            data[6] = frame.flags;
            data[7] = revision;
            value.Short = (ushort)frame.enemy;
            value.Write2(data, 8);
            value.Short = frame.ordinal;
            value.Write2(data, 10);
            value.Unsigned = frame.sequence;
            value.Write4(data, 12);
            value.Single = frame.doorX;
            value.Write4(data, 16);
            value.Single = frame.doorY;
            value.Write4(data, 20);
            value.Single = frame.doorZ;
            value.Write4(data, 24);
            value.Single = frame.blockerX;
            value.Write4(data, 28);
            value.Single = frame.blockerY;
            value.Write4(data, 32);
            value.Single = frame.blockerZ;
            value.Write4(data, 36);
            value.Single = frame.eyeTime;
            value.Write4(data, 40);
            value.Signed = frame.eyeClip;
            value.Write4(data, 44);
            value.Signed = frame.blockerVariant;
            value.Write4(data, 48);
            value.Signed = frame.roomX;
            value.Write4(data, 52);
            value.Signed = frame.roomY;
            value.Write4(data, 56);
            return data;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
