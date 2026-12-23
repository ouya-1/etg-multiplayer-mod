using System;
using System.Security.Cryptography;

namespace EtgMultiplayer
{
    // Candidate lane: authority/session/floor must be checked by the world
    // envelope before assembly. The digest detects mixed/corrupt fragments,
    // not the sender's authority.
    public static class CannonbalrogSmokeWire
    {
        public const byte Message = 0xBD;
        public const int HeaderSize = 56;
        public const int ChunkBytes = WireProtocol.MaxInnerPayload - HeaderSize;
        public const int MaxChunks = (CannonbalrogSmokeCodec.MaxEncodedSize + ChunkBytes - 1) / ChunkBytes;

        internal struct Header
        {
            public ushort EnemyId;
            public uint Sequence;
            public bool Ended;
            public int Length, Chunk, Chunks;
        }

        // Encode once, then let a budgeted sender request individual datagrams.
        // The prepared payload owns the codec's output, never the sampler's buffers.
        public sealed class Prepared
        {
            internal Header Header;
            internal byte[] Bytes, Digest;
            public int Chunks { get { return Header.Chunks; } }
            public int EncodedBytes { get { return Header.Length; } }
            public byte[] Packet(int chunk, byte revision)
            {
                if (chunk < 0 || chunk >= Header.Chunks) return null;
                int offset = chunk * ChunkBytes;
                int count = Math.Min(ChunkBytes, Header.Length - offset);
                var data = new byte[HeaderSize + count];
                Put32(data, 0, WireProtocol.Magic);
                data[4] = Message; data[5] = revision;
                data[6] = Header.Ended ? (byte)1 : (byte)0;
                Put32(data, 8, Header.Sequence);
                Put16(data, 12, Header.EnemyId);
                Put16(data, 14, chunk);
                Put16(data, 16, Header.Chunks);
                Put32(data, 20, (uint)Header.Length);
                Buffer.BlockCopy(Digest, 0, data, 24, Digest.Length);
                Buffer.BlockCopy(Bytes, offset, data, HeaderSize, count);
                return data;
            }
        }

        public static bool TryPrepare(CannonbalrogSmokeCodec codec, CannonbalrogSmokeCodec.Frame frame,
            out Prepared prepared)
        {
            prepared = null;
            byte[] bytes;
            if (codec == null || !codec.TryEncode(frame, out bytes)) return false;
            byte[] digest;
            using (SHA256 sha = SHA256.Create()) digest = sha.ComputeHash(bytes);
            prepared = new Prepared {
                Header = new Header { EnemyId = frame.EnemyId, Sequence = frame.Sequence, Ended = frame.Ended,
                    Length = bytes.Length, Chunks = (bytes.Length + ChunkBytes - 1) / ChunkBytes },
                Bytes = bytes, Digest = digest
            };
            return true;
        }

        public static bool Validate(byte[] data, byte revision)
        {
            Header header;
            return TryHeader(data, revision, out header);
        }

        internal static bool TryHeader(byte[] data, byte revision, out Header header)
        { return TryHeader(data, 0, data == null ? 0 : data.Length, revision, out header); }

        internal static bool ValidateRange(byte[] data, int offset, int length, byte revision)
        { Header ignored; return TryHeader(data, offset, length, revision, out ignored); }

        private static bool TryHeader(byte[] data, int offset, int count, byte revision, out Header header)
        {
            header = new Header();
            if (count < HeaderSize + 1 || count > WireProtocol.MaxInnerPayload
                || Get32(data, offset) != WireProtocol.Magic || data[offset + 4] != Message || data[offset + 5] != revision
                || data[offset + 6] > 1 || data[offset + 7] != 0 || data[offset + 18] != 0 || data[offset + 19] != 0) return false;
            uint length = Get32(data, offset + 20), sequence = Get32(data, offset + 8);
            if (sequence == 0 || length < CannonbalrogSmokeCodec.HeaderSize + 1
                || length > CannonbalrogSmokeCodec.MaxEncodedSize) return false;
            int chunks = Get16(data, offset + 16), chunk = Get16(data, offset + 14);
            if (chunks != (length + ChunkBytes - 1) / ChunkBytes || chunks > MaxChunks
                || chunk >= chunks || count != HeaderSize + Math.Min(ChunkBytes, (int)length - chunk * ChunkBytes)
                || (data[offset + 6] == 1 && length > CannonbalrogSmokeCodec.HeaderSize + CannonbalrogSmokeCodec.PrefixSize))
                return false;
            header = new Header { EnemyId = Get16(data, offset + 12), Sequence = sequence, Ended = data[offset + 6] == 1,
                Length = (int)length, Chunk = chunk, Chunks = chunks };
            return true;
        }

        internal static bool Same(Header a, Header b)
        {
            return a.EnemyId == b.EnemyId && a.Sequence == b.Sequence && a.Ended == b.Ended
                && a.Length == b.Length && a.Chunks == b.Chunks;
        }
        internal static bool DigestEquals(byte[] expected, byte[] source, int offset)
        {
            for (int i = 0; i < 32; i++) if (expected[i] != source[offset + i]) return false;
            return true;
        }
        internal static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static ushort Get16(byte[] data, int at) { return (ushort)(data[at] | data[at + 1] << 8); }
        private static uint Get32(byte[] data, int at)
        { return (uint)data[at] | (uint)data[at + 1] << 8 | (uint)data[at + 2] << 16 | (uint)data[at + 3] << 24; }
        private static void Put16(byte[] data, int at, int value)
        { data[at] = (byte)value; data[at + 1] = (byte)(value >> 8); }
        private static void Put32(byte[] data, int at, uint value)
        {
            data[at] = (byte)value; data[at + 1] = (byte)(value >> 8);
            data[at + 2] = (byte)(value >> 16); data[at + 3] = (byte)(value >> 24);
        }
    }
}
