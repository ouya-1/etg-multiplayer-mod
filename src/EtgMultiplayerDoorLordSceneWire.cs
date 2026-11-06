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
            frame = new Frame();
            if (data == null || data.Length != PacketSize
                || BitConverter.ToUInt32(data, 0) != WireProtocol.Magic
                || data[4] != Message || data[7] != revision)
                return false;
            for (int index = 60; index < PacketSize; index++)
                if (data[index] != 0) return false;
            Frame candidate = new Frame();
            candidate.kind = data[5];
            candidate.flags = data[6];
            candidate.enemy = BitConverter.ToUInt16(data, 8);
            candidate.ordinal = BitConverter.ToUInt16(data, 10);
            candidate.sequence = BitConverter.ToUInt32(data, 12);
            candidate.doorX = BitConverter.ToSingle(data, 16);
            candidate.doorY = BitConverter.ToSingle(data, 20);
            candidate.doorZ = BitConverter.ToSingle(data, 24);
            candidate.blockerX = BitConverter.ToSingle(data, 28);
            candidate.blockerY = BitConverter.ToSingle(data, 32);
            candidate.blockerZ = BitConverter.ToSingle(data, 36);
            candidate.eyeTime = BitConverter.ToSingle(data, 40);
            candidate.eyeClip = BitConverter.ToInt32(data, 44);
            candidate.blockerVariant = BitConverter.ToInt32(data, 48);
            candidate.roomX = BitConverter.ToInt32(data, 52);
            candidate.roomY = BitConverter.ToInt32(data, 56);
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

        public static byte[] Build(byte revision, Frame frame)
        {
            byte[] data = new byte[PacketSize];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, data, 0, 4);
            data[4] = Message;
            data[5] = frame.kind;
            data[6] = frame.flags;
            data[7] = revision;
            Array.Copy(BitConverter.GetBytes((ushort)frame.enemy), 0, data, 8, 2);
            Array.Copy(BitConverter.GetBytes(frame.ordinal), 0, data, 10, 2);
            Array.Copy(BitConverter.GetBytes(frame.sequence), 0, data, 12, 4);
            Array.Copy(BitConverter.GetBytes(frame.doorX), 0, data, 16, 4);
            Array.Copy(BitConverter.GetBytes(frame.doorY), 0, data, 20, 4);
            Array.Copy(BitConverter.GetBytes(frame.doorZ), 0, data, 24, 4);
            Array.Copy(BitConverter.GetBytes(frame.blockerX), 0, data, 28, 4);
            Array.Copy(BitConverter.GetBytes(frame.blockerY), 0, data, 32, 4);
            Array.Copy(BitConverter.GetBytes(frame.blockerZ), 0, data, 36, 4);
            Array.Copy(BitConverter.GetBytes(frame.eyeTime), 0, data, 40, 4);
            Array.Copy(BitConverter.GetBytes(frame.eyeClip), 0, data, 44, 4);
            Array.Copy(BitConverter.GetBytes(frame.blockerVariant), 0, data, 48, 4);
            Array.Copy(BitConverter.GetBytes(frame.roomX), 0, data, 52, 4);
            Array.Copy(BitConverter.GetBytes(frame.roomY), 0, data, 56, 4);
            return data;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
