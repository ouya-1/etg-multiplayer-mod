using System;

namespace EtgMultiplayer
{
    public static class PlayerPoseBatchWire
    {
        public const byte Message = WireProtocol.MsgPlayerPoseBatch;
        public const int Header = 8, Prefix = 6, Limit = 4;

        private static void Put(byte[] b, int p, uint n)
        {
            for (int i = 0; i < 4; i++, n >>= 8) b[p + i] = (byte)(n & 255u);
        }

        public static uint Origin(byte[] b, int p)
        {
            return (uint)b[p] | ((uint)b[p + 1] << 8) | ((uint)b[p + 2] << 16) | ((uint)b[p + 3] << 24);
        }

        private static bool Fits(byte[] b, int count, int size)
        {
            return b != null && count >= 1 && count <= Limit && size >= 8
                && size <= WireProtocol.MaxInnerPayload && b.Length <= WireProtocol.MaxInnerPayload
                && b.Length == Header + count * (Prefix + size);
        }

        public static bool Valid(byte[] b, int size)
        {
            if (b == null || b.Length < Header || !Fits(b, b[6], size)
                || Origin(b, 0) != WireProtocol.Magic || b[4] != Message || b[5] != 0
                || b[7] != WireProtocol.Revision) return false;
            for (int p = Header; p < b.Length; p += Prefix + size)
                if (Origin(b, p) == 0 || (b[p + 4] | (b[p + 5] << 8)) != size
                    || Origin(b, p + Prefix) != WireProtocol.Magic || b[p + Prefix + 4] != 1) return false;
            return true;
        }

        public static bool TryEncodeBatch(byte[] b, byte[][] poses, uint[] origins, int count, int size)
        {
            if (!Fits(b, count, size) || poses == null || origins == null
                || poses.Length < count || origins.Length < count) return false;
            Put(b, 0, WireProtocol.Magic);
            b[4] = Message;
            b[5] = 0;
            b[6] = (byte)count;
            b[7] = WireProtocol.Revision;
            for (int i = 0, p = Header; i < count; i++, p += Prefix + size)
            {
                if (poses[i] == null || poses[i].Length != size) return false;
                Put(b, p, origins[i]);
                b[p + 4] = (byte)(size & 255);
                b[p + 5] = (byte)(size >> 8);
                Array.Copy(poses[i], 0, b, p + Prefix, size);
            }
            return Valid(b, size);
        }
    }
}
