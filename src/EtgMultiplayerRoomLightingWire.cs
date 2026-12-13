using System;

namespace EtgMultiplayer
{
    // Display-only snapshot. The caller must authenticate the floor envelope first.
    public static class RoomLightingWire
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct RoomLightingWireBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint U;
            [System.Runtime.InteropServices.FieldOffset(0)] public int I;
            [System.Runtime.InteropServices.FieldOffset(0)] private byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] private byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] private byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] private byte b3;

            public void Write(byte[] target, int offset)
            {
                target[offset] = b0; target[offset + 1] = b1;
                target[offset + 2] = b2; target[offset + 3] = b3;
            }
        }

        public const byte Message = 0xB8;
        public const int Size = 52;
        public const byte Active = 1, Dark = 2, PlayerLight = 4;
        public const float LeaseSeconds = 2f;

        // Header: magic/type/flags/reserved/revision/sequence/roomX/roomY.
        // Floats: ambient, player radius, player intensity, point multiplier, RGBA.
        public static bool Valid(byte[] data, byte revision)
        {
            return data != null && ValidRange(data, 0, data.Length, revision);
        }
        internal static bool ValidRange(byte[] data, int offset, int length, byte revision)
        {
            if (length != Size || BitConverter.ToUInt32(data, offset) != WireProtocol.Magic
                || data[offset + 4] != Message || data[offset + 6] != 0 || data[offset + 7] != revision
                || (data[offset + 5] & ~7) != 0 || ((data[offset + 5] & Dark) != 0 && (data[offset + 5] & Active) == 0)
                || BitConverter.ToUInt32(data, offset + 8) == 0) return false;
            for (int at = 12; at <= 16; at += 4)
            {
                int value = BitConverter.ToInt32(data, offset + at);
                if (value < 0 || value > 10000) return false;
            }
            for (int i = 0; i < 8; i++)
            {
                float value = BitConverter.ToSingle(data, offset + 20 + i * 4);
                float max = i == 1 ? 128f : i == 2 ? 64f : i < 4 ? 8f : 16f;
                if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f || value > max)
                    return false;
            }
            return true;
        }

        public static byte[] Encode(byte revision, uint sequence, int roomX, int roomY,
            byte flags, float[] values)
        {
            if (values == null || values.Length != 8) return null;
            byte[] data = new byte[Size];
            new RoomLightingWireBytes { U = WireProtocol.Magic }.Write(data, 0);
            data[4] = Message; data[5] = flags; data[7] = revision;
            new RoomLightingWireBytes { U = sequence }.Write(data, 8);
            new RoomLightingWireBytes { I = roomX }.Write(data, 12);
            new RoomLightingWireBytes { I = roomY }.Write(data, 16);
            Buffer.BlockCopy(values, 0, data, 20, values.Length * sizeof(float));
            return Valid(data, revision) ? data : null;
        }
    }

    // Retain the high-water mark after release/expiry so stale darkness cannot revive.
    // Lifetime is one room in one authenticated world; discard on world/session reset.
    public sealed class RoomLightingStream
    {
        public readonly int RoomX, RoomY;
        private uint sequence;
        private float receivedAt;
        private byte[] frame;

        public RoomLightingStream(int roomX, int roomY)
        {
            RoomX = roomX; RoomY = roomY;
        }

        public bool Accept(byte[] data, byte revision, float now)
        {
            if (float.IsNaN(now) || float.IsInfinity(now) || now < 0f
                || !RoomLightingWire.Valid(data, revision)
                || BitConverter.ToInt32(data, 12) != RoomX || BitConverter.ToInt32(data, 16) != RoomY)
                return false;
            uint incoming = BitConverter.ToUInt32(data, 8);
            if (sequence != 0 && (unchecked((int)(incoming - sequence)) <= 0 || now < receivedAt))
                return false;
            sequence = incoming;
            receivedAt = now;
            frame = (byte[])data.Clone();
            return true;
        }

        // Returns a read-only borrowed reference to the latest snapshot; callers must not mutate it.
        // frame is only replaced with a fresh clone in Accept and is never modified in place.
        public bool TryGet(float now, out byte[] snapshot)
        {
            snapshot = null;
            if (frame == null || float.IsNaN(now) || float.IsInfinity(now)
                || now < receivedAt || now - receivedAt >= RoomLightingWire.LeaseSeconds) return false;
            // A terminal snapshot carries the actual recovered values as well as Active=0.
            snapshot = frame;
            return true;
        }
    }
}
