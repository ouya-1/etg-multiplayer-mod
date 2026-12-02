using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace EtgMultiplayer
{
    // Exact connected-strip geometry. The world envelope must validate sender,
    // session and floor before this lane is admitted.
    public static class MineFlayerTrailWire
    {
        public const byte Message = 0xBC;
        public const int HeaderSize = 32, VertexSize = 36, ChunkVertices = 31;
        public const int MaxChunks = 67;

        public sealed class Frame
        {
            public uint ProjectileId, Sequence;
            public ushort Owner, Template;
            public bool Ended;
            public MineFlayerTrailSampler.Snapshot Mesh;
        }

        internal struct Header
        {
            public uint ProjectileId, Sequence;
            public ushort Owner, Template;
            public int Count, Chunk, Chunks, Layer, SortingLayer, SortingOrder;
            public bool Ended;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct FloatBits
        {
            [FieldOffset(0)] public float Value;
            [FieldOffset(0)] public uint Bits;
        }

        public static bool TryEncode(Frame frame, byte revision, out byte[][] packets)
        {
            packets = null;
            if (frame == null || frame.ProjectileId == 0 || frame.Sequence == 0
                || (frame.Ended ? frame.Mesh != null : !MineFlayerTrailSampler.Valid(frame.Mesh))) return false;
            int count = frame.Ended ? 0 : frame.Mesh.Count;
            int chunks = ChunkCount(count);
            var encoded = new byte[chunks][];
            for (int chunk = 0; chunk < chunks; chunk++)
            {
                int start = chunk * ChunkVertices, size = Math.Min(ChunkVertices, count - start);
                var data = new byte[HeaderSize + size * VertexSize];
                if (data.Length > WireProtocol.MaxInnerPayload) return false;
                Put32(data, 0, WireProtocol.Magic);
                data[4] = Message;
                data[5] = revision;
                data[6] = frame.Ended ? (byte)2 : count != 0 ? (byte)1 : (byte)0;
                data[7] = (byte)chunk;
                Put32(data, 8, frame.Sequence);
                Put32(data, 12, frame.ProjectileId);
                Put16(data, 16, frame.Owner);
                Put16(data, 18, frame.Template);
                Put16(data, 20, count);
                data[22] = (byte)chunks;
                if (!frame.Ended)
                {
                    Put32(data, 24, unchecked((uint)frame.Mesh.SortingLayer));
                    Put16(data, 28, frame.Mesh.SortingOrder);
                    data[30] = (byte)frame.Mesh.Layer;
                }
                for (int i = 0, at = HeaderSize; i < size; i++, at += VertexSize)
                {
                    Vector3 p = frame.Mesh.Positions[start + i];
                    Vector2 uv = frame.Mesh.UV[start + i];
                    Color c = frame.Mesh.Colors[start + i];
                    PutFloat(data, at, p.x); PutFloat(data, at + 4, p.y); PutFloat(data, at + 8, p.z);
                    PutFloat(data, at + 12, uv.x); PutFloat(data, at + 16, uv.y);
                    PutFloat(data, at + 20, c.r); PutFloat(data, at + 24, c.g);
                    PutFloat(data, at + 28, c.b); PutFloat(data, at + 32, c.a);
                }
                encoded[chunk] = data;
            }
            packets = encoded;
            return true;
        }

        internal static int ChunkCount(int count) { return Math.Max(1, (count + ChunkVertices - 1) / ChunkVertices); }

        public static bool Validate(byte[] data, byte revision)
        {
            Header header;
            return TryHeader(data, revision, out header);
        }

        internal static bool TryHeader(byte[] data, byte revision, out Header header)
        { return TryHeader(data, 0, data == null ? 0 : data.Length, revision, out header); }

        internal static bool ValidateRange(byte[] data, int offset, int length, byte revision)
        { Header ignored; return TryHeader(data, offset, length, revision, out ignored); }

        private static bool TryHeader(byte[] data, int offset, int length, byte revision, out Header header)
        {
            header = new Header();
            if (length < HeaderSize || length > WireProtocol.MaxInnerPayload
                || Get32(data, offset) != WireProtocol.Magic || data[offset + 4] != Message || data[offset + 5] != revision
                || data[offset + 6] > 2 || data[offset + 23] != 0 || data[offset + 31] != 0) return false;
            int count = Get16(data, offset + 20), chunk = data[offset + 7], chunks = data[offset + 22];
            if (Get32(data, offset + 8) == 0 || Get32(data, offset + 12) == 0
                || count > MineFlayerTrailSampler.MaxVertices
                || (count != 0 && (count < 4 || count % 2 != 0))
                || (data[offset + 6] == 1) != (count != 0)
                || chunks != ChunkCount(count) || chunk >= chunks || data[offset + 30] > 31) return false;
            int size = Math.Min(ChunkVertices, count - chunk * ChunkVertices);
            if (length != HeaderSize + size * VertexSize) return false;
            if (data[offset + 6] == 2 && (Get32(data, offset + 24) != 0 || Get16(data, offset + 28) != 0 || data[offset + 30] != 0)) return false;
            for (int at = offset + HeaderSize; at < offset + length; at += 4)
                if (!Finite(GetFloat(data, at))) return false;
            header = new Header {
                ProjectileId = Get32(data, offset + 12), Sequence = Get32(data, offset + 8),
                Owner = (ushort)Get16(data, offset + 16), Template = (ushort)Get16(data, offset + 18),
                Count = count, Chunk = chunk, Chunks = chunks, Ended = data[offset + 6] == 2,
                Layer = data[offset + 30], SortingLayer = unchecked((int)Get32(data, offset + 24)),
                SortingOrder = unchecked((short)Get16(data, offset + 28))
            };
            return true;
        }

        internal static bool Same(Header a, Header b)
        {
            return a.ProjectileId == b.ProjectileId && a.Sequence == b.Sequence
                && a.Owner == b.Owner && a.Template == b.Template && a.Count == b.Count
                && a.Chunks == b.Chunks && a.Ended == b.Ended && a.Layer == b.Layer
                && a.SortingLayer == b.SortingLayer && a.SortingOrder == b.SortingOrder;
        }

        internal static MineFlayerTrailSampler.Snapshot Allocate(Header header)
        {
            return new MineFlayerTrailSampler.Snapshot {
                Visible = header.Count != 0, Count = header.Count, Layer = header.Layer,
                SortingLayer = header.SortingLayer, SortingOrder = header.SortingOrder,
                Positions = new Vector3[header.Count], UV = new Vector2[header.Count], Colors = new Color[header.Count]
            };
        }

        internal static void DecodeSlice(byte[] data, Header header, MineFlayerTrailSampler.Snapshot mesh)
        {
            for (int at = HeaderSize, i = header.Chunk * ChunkVertices; at < data.Length; at += VertexSize, i++)
            {
                mesh.Positions[i] = new Vector3(GetFloat(data, at), GetFloat(data, at + 4), GetFloat(data, at + 8));
                mesh.UV[i] = new Vector2(GetFloat(data, at + 12), GetFloat(data, at + 16));
                mesh.Colors[i] = new Color(GetFloat(data, at + 20), GetFloat(data, at + 24),
                    GetFloat(data, at + 28), GetFloat(data, at + 32));
            }
        }

        // Header and slice bounds have already been validated; compare without writes or retained packets.
        internal static bool MatchesSlice(byte[] data, Header header, MineFlayerTrailSampler.Snapshot mesh)
        {
            for (int at = HeaderSize, i = header.Chunk * ChunkVertices; at < data.Length; at += VertexSize, i++)
            {
                Vector3 p = mesh.Positions[i];
                Vector2 uv = mesh.UV[i];
                Color c = mesh.Colors[i];
                if (!SameBits(p.x, data, at) || !SameBits(p.y, data, at + 4)
                    || !SameBits(p.z, data, at + 8) || !SameBits(uv.x, data, at + 12)
                    || !SameBits(uv.y, data, at + 16) || !SameBits(c.r, data, at + 20)
                    || !SameBits(c.g, data, at + 24) || !SameBits(c.b, data, at + 28)
                    || !SameBits(c.a, data, at + 32)) return false;
            }
            return true;
        }

        private static bool SameBits(float value, byte[] data, int at)
        { return new FloatBits { Value = value }.Bits == Get32(data, at); }

        internal static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static void Put16(byte[] data, int at, int value)
        { data[at] = (byte)value; data[at + 1] = (byte)(value >> 8); }
        private static int Get16(byte[] data, int at) { return data[at] | data[at + 1] << 8; }
        private static void Put32(byte[] data, int at, uint value)
        {
            data[at] = (byte)value; data[at + 1] = (byte)(value >> 8);
            data[at + 2] = (byte)(value >> 16); data[at + 3] = (byte)(value >> 24);
        }
        private static uint Get32(byte[] data, int at)
        { return (uint)(data[at] | data[at + 1] << 8 | data[at + 2] << 16 | data[at + 3] << 24); }
        private static void PutFloat(byte[] data, int at, float value)
        { Put32(data, at, new FloatBits { Value = value }.Bits); }
        private static float GetFloat(byte[] data, int at) { return new FloatBits { Bits = Get32(data, at) }.Value; }
    }
}
