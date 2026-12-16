using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Host-authored BossDoorMimic AIBeamShooter beam, transported as the ACTUAL
    // native MeshFilter geometry the native BasicBeamController already built this
    // frame. This is a pure mesh lane: the client never instantiates the authored
    // beam Projectile, never creates a BasicBeamController/AIBeamShooter, and never
    // runs beam collision, damage, goop or raycasts. The record carries the exact
    // per-tile vertices/UVs/colors and the exact index buffer (so nonuniform UVs,
    // the first-tile `shelleton_beam_flare` swap and the native rotation are all
    // reproduced verbatim), chunked across bounded multipart packets.
    //
    // The enclosing world envelope owns session/floor/source validation; every
    // record also carries an entity-local watermark so duplicate/reordered packets
    // cannot revive a ceased beam within one process.
    // A single captured mesh vertex, kept as plain floats/bytes so this wire file
    // compiles with no UnityEngine reference (the runtime lane converts to
    // Vector3/Vector2/Color32 when it uploads the mesh).
    public struct MimicBeamVertex
    {
        public float X, Y, Z;
        public float U, V;
        public float NX, NY, NZ;
        public byte R, G, B, A;
    }

    public static class MimicBeamWire
    {
        // A free host -> clients State-scope id, distinct from the player-mesh
        // (0x79/0x7A), enemy-laser (0xB0) and Bashellisk death (0xB9) lanes.
        public const byte Message = 0xBA;

        // Header layout (104 bytes):
        //  0..3   magic                48     layer
        //  4      type                 49     shader
        //  5      flags                50..73 sortingLayerName (24 bytes, ASCII, zero padded)
        //  6      revision             74..75 sortingOrder (int16)
        //  7      chunks               76..79 colorRGBA (4 bytes)
        //  8..11  sequence             80     chunkIndex
        //  12..13 enemyId              81     emitterSlot
        //  14..15 spriteId             82..83 totalVertices
        //  16..19 collection           84..85 totalIndices
        //  20..23 x                    86..87 startVertex
        //  24..27 y                    88..89 startIndex
        //  28..31 z                    90..91 countVertex
        //  32..35 radius               92..93 countIndex
        //  36..39 scaleX               94..103 reserved
        //  40..43 scaleY
        //  44..47 scaleZ
        public const int HeaderSize = 104;
        public const int SortingLayerNameSize = 24;
        public const int VertexSize = 20;   // int16 xyz, uint16 uv, rgba, int16 normal xyz
        public const int IndexSize = 2;     // uint16 triangle index
        // Multipart bound: 104 + 44*20 + 66*2 = 1116 bytes, inside
        // WireProtocol.MaxInnerPayload (1164). Native vertex/index capacities grow
        // independently; either slice can be empty once its array is exhausted.
        public const int ChunkVertices = 44;
        public const int ChunkIndices = 66;
        public const int MaxVertices = 1024;
        public const int MaxIndices = 1536;
        public const int MaxPendingFrames = 384;
        public const int MaxPendingFramesPerEmitter = 8;
        public const int MaxPendingBytes = 4 * 1024 * 1024;
        public const float PendingReassemblySeconds = 0.25f;

        // Visible set means "the native beam mesh is being drawn this frame". A frame
        // with Visible clear is the host's explicit cease/release edge.
        public const byte Visible = 1;
        public const byte FlipX = 2;
        public const byte FlipY = 4;
        public const byte Perpendicular = 8;
        public const byte Damaging = 16;
        public const float SampleInterval = 0.05f;
        public const float StaleAfter = 0.35f;
        public const float EndReplayFor = 0.75f;
        public const int MaxTracked = 512;

        public sealed class Frame
        {
            // The owning mimic's authority entity id.
            public ushort EnemyId;
            public byte EmitterSlot;
            public int BeamId { get { return EnemyId | (EmitterSlot << 16); } }
            public uint Sequence;
            public byte Flags;
            // The native authored tk2dTiledSprite asset identity. The client resolves
            // the authored material from its own registered collection; it never loads
            // or instances the authored beam prefab.
            public ushort SpriteId;
            public uint Collection;
            // The native beam is a separate world object, so the mesh pivot (the
            // MeshFilter transform) is captured in WORLD axes and replayed verbatim.
            // It is NOT re-derived from the client's own actor aim.
            public float X, Y, Z;
            // Relative-to-pivot extent (max |local vertex| component) and host local
            // scale at capture time, used to bound the incoming vertex payload.
            public float Radius;
            public float ScaleX = 1f, ScaleY = 1f, ScaleZ = 1f;
            // Renderer identity: the exact authored sorting layer name, layer and
            // sorting order, never borrowed material or layer.
            public byte Layer;
            public byte Shader;
            public string SortingLayerName;
            public float SortingOrder;
            public byte ColorR = 255, ColorG = 255, ColorB = 255, ColorA = 255;

            // The geometry itself.
            public MimicBeamVertex[] Vertices;
            public ushort[] Indices;

            public bool IsVisible { get { return (Flags & Visible) != 0; } }
        }

        internal static bool Finite(float value, float limit)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= limit;
        }

        public static bool ValidFrame(Frame frame)
        {
            if (frame == null || frame.Sequence == 0) return false;
            return ValidGeometry(frame);
        }

        // The geometry/pose/identity portion of a frame, WITHOUT the sequence
        // requirement. The host builds and validates a frame before it stamps the
        // monotonic sequence, so it validates through this entry point.
        public static bool ValidGeometry(Frame frame)
        {
            if (!ValidHeader(frame)) return false;
            if ((frame.Flags & Visible) == 0) return true;
            // A visible frame must carry a coherent, bounded, index-consistent mesh.
            if (frame.Vertices == null || frame.Indices == null) return false;
            int count = frame.Vertices.Length;
            if (count < 4 || count > MaxVertices || count % 4 != 0) return false;
            if (frame.Indices.Length < 6 || frame.Indices.Length > MaxIndices
                || frame.Indices.Length % 3 != 0) return false;
            for (int i = 0; i < frame.Indices.Length; i++)
                if (frame.Indices[i] >= count) return false;
            for (int i = 0; i < count; i++)
            {
                MimicBeamVertex v = frame.Vertices[i];
                if (!Position(v.X) || !Position(v.Y) || !Position(v.Z)) return false;
                if (!Finite(v.NX, 1f) || !Finite(v.NY, 1f) || !Finite(v.NZ, 1f)) return false;
                if (!Finite(v.U, 1f) || !Finite(v.V, 1f) || v.U < 0f || v.V < 0f) return false;
            }
            return true;
        }

        private static bool Position(float value)
        {
            return Finite(value, 512f) && value <= 32767f / 64f;
        }

        internal static bool ValidHeader(Frame frame)
        {
            if (frame == null || !ValidPresentation(frame.Flags, frame.Collection, frame.X, frame.Y, frame.Z,
                frame.Radius, frame.ScaleX, frame.ScaleY, frame.ScaleZ, frame.Layer, frame.SortingOrder)) return false;
            if (frame.SortingLayerName != null)
                for (int i = 0; i < frame.SortingLayerName.Length; i++)
                    if (i >= SortingLayerNameSize || frame.SortingLayerName[i] == 0 || frame.SortingLayerName[i] > 127) return false;
            return true;
        }

        private static bool ValidPresentation(byte flags, uint collection, float x, float y, float z,
            float radius, float scaleX, float scaleY, float scaleZ, byte layer, float sortingOrder)
        {
            return (flags & ~31) == 0 && ((flags & Visible) == 0 || collection != 0)
                && Finite(x, 4096f) && Finite(y, 4096f) && Finite(z, 4096f)
                && Finite(radius, 16384f) && radius >= 0f
                && Finite(scaleX, 32f) && Finite(scaleY, 32f) && Finite(scaleZ, 32f)
                && layer <= 31 && Finite(sortingOrder, 32768f) && sortingOrder <= 32767f;
        }

        // Number of multipart fragments a frame needs. A cease frame (Visible clear,
        // no geometry) needs exactly one.
        public static int FragmentCount(Frame frame)
        {
            return ValidFrame(frame) ? FragmentCountValidated(frame) : 0;
        }

        // Host-only fast path after BuildFrame's single geometry check and sequence stamp.
        internal static int FragmentCountValidated(Frame frame)
        {
            if (!frame.IsVisible) return 1;
            int vertexChunks = (frame.Vertices.Length + ChunkVertices - 1) / ChunkVertices;
            int indexChunks = (frame.Indices.Length + ChunkIndices - 1) / ChunkIndices;
            int chunks = Math.Max(vertexChunks, indexChunks);
            return chunks < 1 ? 1 : chunks;
        }

        private static void WriteShort(byte[] data, int offset, int value)
        {
            data[offset] = (byte)value; data[offset + 1] = (byte)(value >> 8);
        }

        // Pure-C# float rounding so this file never references UnityEngine.
        internal static int RoundToInt(float value)
        {
            return value >= 0f ? (int)(value + 0.5f) : (int)(value - 0.5f);
        }

        // One exclusive sender owns these arrays. Keep a small fixed number of exact
        // sizes: geometry lengths are significant, as is the entire broadcast byte[].
        internal sealed class ExactBuffers<T>
        {
            private readonly T[][] slots;
            private int next;

            internal ExactBuffers(int capacity) { slots = new T[capacity][]; }

            internal T[] Get(int length)
            {
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i] != null && slots[i].Length == length) return slots[i];
                T[] value = new T[length];
                slots[next] = value;
                next = (next + 1) % slots.Length;
                return value;
            }
        }

        // Public callers always get a validated, independently owned packet.
        public static byte[] Encode(Frame frame, byte revision, int chunk)
        {
            if (chunk < 0) return null;
            return EncodeInto(frame, revision, chunk, FragmentCount(frame), null);
        }

        // The frame must stay unchanged from validation through the last fragment.
        // A borrowed result is only valid until the next write to the same scratch.
        internal static byte[] EncodeInto(Frame frame, byte revision, int chunk, int chunks,
            ExactBuffers<byte> packets)
        {
            if (chunk < 0 || chunk >= chunks || chunks > byte.MaxValue || frame == null || frame.Sequence == 0)
                return null;
            int totalVertices = frame.IsVisible ? frame.Vertices.Length : 0;
            int totalIndices = frame.IsVisible ? frame.Indices.Length : 0;
            int startVertex = Math.Min(chunk * ChunkVertices, totalVertices);
            int vertexCount = Math.Min(ChunkVertices, totalVertices - startVertex);
            int startIndex = Math.Min(chunk * ChunkIndices, totalIndices);
            int indexCount = Math.Min(ChunkIndices, totalIndices - startIndex);
            int size = HeaderSize + vertexCount * VertexSize + indexCount * IndexSize;
            if (size > WireProtocol.MaxInnerPayload) return null;
            byte[] data = packets == null ? new byte[size] : packets.Get(size);
            ProjectileWire.WriteUInt32(data, 0, WireProtocol.Magic);
            data[4] = Message; data[5] = frame.Flags; data[6] = revision; data[7] = (byte)chunks;
            ProjectileWire.WriteUInt32(data, 8, frame.Sequence);
            WriteShort(data, 12, frame.EnemyId);
            WriteShort(data, 14, frame.SpriteId);
            ProjectileWire.WriteUInt32(data, 16, frame.Collection);
            ProjectileWire.WriteSingle(data, 20, frame.X);
            ProjectileWire.WriteSingle(data, 24, frame.Y);
            ProjectileWire.WriteSingle(data, 28, frame.Z);
            ProjectileWire.WriteSingle(data, 32, frame.Radius);
            ProjectileWire.WriteSingle(data, 36, frame.ScaleX);
            ProjectileWire.WriteSingle(data, 40, frame.ScaleY);
            ProjectileWire.WriteSingle(data, 44, frame.ScaleZ);
            data[48] = frame.Layer; data[49] = frame.Shader;
            int nameLength = frame.SortingLayerName == null ? 0 : frame.SortingLayerName.Length;
            if (nameLength > SortingLayerNameSize) nameLength = SortingLayerNameSize;
            for (int i = 0; i < nameLength; i++) data[50 + i] = (byte)frame.SortingLayerName[i];
            Array.Clear(data, 50 + nameLength, SortingLayerNameSize - nameLength);
            WriteShort(data, 74, RoundToInt(frame.SortingOrder));
            data[76] = frame.ColorR; data[77] = frame.ColorG; data[78] = frame.ColorB; data[79] = frame.ColorA;
            data[80] = (byte)chunk;
            data[81] = frame.EmitterSlot;
            WriteShort(data, 82, totalVertices);
            WriteShort(data, 84, totalIndices);
            WriteShort(data, 86, startVertex);
            WriteShort(data, 88, startIndex);
            WriteShort(data, 90, vertexCount);
            WriteShort(data, 92, indexCount);
            Array.Clear(data, 94, HeaderSize - 94);
            for (int i = 0; i < vertexCount; i++)
            {
                int offset = HeaderSize + i * VertexSize, index = startVertex + i;
                MimicBeamVertex v = frame.Vertices[index];
                WriteShort(data, offset, RoundToInt(v.X * 64f));
                WriteShort(data, offset + 2, RoundToInt(v.Y * 64f));
                WriteShort(data, offset + 4, RoundToInt(v.Z * 64f));
                WriteShort(data, offset + 6, RoundToInt(v.U * 65535f));
                WriteShort(data, offset + 8, RoundToInt(v.V * 65535f));
                data[offset + 10] = v.R; data[offset + 11] = v.G; data[offset + 12] = v.B; data[offset + 13] = v.A;
                WriteShort(data, offset + 14, RoundToInt(v.NX * 32767f));
                WriteShort(data, offset + 16, RoundToInt(v.NY * 32767f));
                WriteShort(data, offset + 18, RoundToInt(v.NZ * 32767f));
            }
            int indexBase = HeaderSize + vertexCount * VertexSize;
            for (int i = 0; i < indexCount; i++)
                WriteShort(data, indexBase + i * IndexSize, frame.Indices[startIndex + i]);
            return data;
        }

        public static bool TryRead(byte[] data, byte revision, out Frame frame)
        {
            frame = null;
            if (!ValidFragment(data, revision)) return false;
            if (data == null || data.Length < HeaderSize
                || BitConverter.ToUInt32(data, 0) != WireProtocol.Magic
                || data[4] != Message || data[6] != revision) return false;
            byte chunks = data[7];
            int chunk = data[80];
            if (chunks == 0 || chunk >= chunks) return false;
            int totalVertices = BitConverter.ToUInt16(data, 82);
            int totalIndices = BitConverter.ToUInt16(data, 84);
            int startVertex = BitConverter.ToUInt16(data, 86);
            int startIndex = BitConverter.ToUInt16(data, 88);
            int vertexCount = BitConverter.ToUInt16(data, 90);
            int indexCount = BitConverter.ToUInt16(data, 92);
            Frame value = HeaderOnly(data);
            if ((value.Flags & Visible) == 0)
            {
                value.Vertices = new MimicBeamVertex[0]; value.Indices = new ushort[0];
                bool valid = ValidFrame(value) && vertexCount == 0 && indexCount == 0
                    && totalVertices == 0 && totalIndices == 0
                    && data.Length == HeaderSize;
                if (valid) frame = value;
                return valid;
            }
            if (totalVertices < 4 || totalVertices > MaxVertices || totalVertices % 4 != 0) return false;
            if (totalIndices < 6 || totalIndices > MaxIndices || totalIndices % 3 != 0) return false;
            if (startVertex != Math.Min(chunk * ChunkVertices, totalVertices)
                || startIndex != Math.Min(chunk * ChunkIndices, totalIndices)) return false;
            if (vertexCount > ChunkVertices || vertexCount % 4 != 0
                || vertexCount != Math.Min(ChunkVertices, totalVertices - startVertex)) return false;
            if (indexCount > ChunkIndices || indexCount % 3 != 0
                || indexCount != Math.Min(ChunkIndices, totalIndices - startIndex)) return false;
            int expectedChunks = Math.Max((totalVertices + ChunkVertices - 1) / ChunkVertices,
                (totalIndices + ChunkIndices - 1) / ChunkIndices);
            if (expectedChunks < 1 || chunks != expectedChunks) return false;
            if (data.Length != HeaderSize + vertexCount * VertexSize + indexCount * IndexSize) return false;
            value.Vertices = new MimicBeamVertex[totalVertices]; value.Indices = new ushort[totalIndices];
            DecodeSlice(data, value, startVertex, vertexCount, startIndex, indexCount);
            frame = value;
            return true;
        }

        // Callers validate the entire fragment before touching destination geometry.
        private static bool DecodeSlice(byte[] data, Frame target, int startVertex,
            int vertexCount, int startIndex, int indexCount, bool compareOnly = false)
        {
            for (int i = 0; i < vertexCount; i++)
            {
                int offset = HeaderSize + i * VertexSize, index = startVertex + i;
                var value = new MimicBeamVertex {
                    X = BitConverter.ToInt16(data, offset) / 64f,
                    Y = BitConverter.ToInt16(data, offset + 2) / 64f,
                    Z = BitConverter.ToInt16(data, offset + 4) / 64f,
                    U = BitConverter.ToUInt16(data, offset + 6) / 65535f,
                    V = BitConverter.ToUInt16(data, offset + 8) / 65535f,
                    R = data[offset + 10], G = data[offset + 11], B = data[offset + 12], A = data[offset + 13],
                    NX = BitConverter.ToInt16(data, offset + 14) / 32767f,
                    NY = BitConverter.ToInt16(data, offset + 16) / 32767f,
                    NZ = BitConverter.ToInt16(data, offset + 18) / 32767f,
                };
                if (compareOnly)
                {
                    var previous = target.Vertices[index];
                    if (previous.X != value.X || previous.Y != value.Y || previous.Z != value.Z
                        || previous.U != value.U || previous.V != value.V
                        || previous.R != value.R || previous.G != value.G || previous.B != value.B || previous.A != value.A
                        || previous.NX != value.NX || previous.NY != value.NY || previous.NZ != value.NZ) return false;
                }
                else target.Vertices[index] = value;
            }
            int indexBase = HeaderSize + vertexCount * VertexSize;
            for (int i = 0; i < indexCount; i++)
            {
                ushort value = BitConverter.ToUInt16(data, indexBase + i * IndexSize);
                if (compareOnly)
                {
                    if (target.Indices[startIndex + i] != value) return false;
                }
                else target.Indices[startIndex + i] = value;
            }
            return true;
        }

        // A complete fragment (all slices present) validates the whole frame.
        public static bool Valid(byte[] data, byte revision)
        {
            Frame frame;
            return TryRead(data, revision, out frame) && ValidFrame(frame);
        }

        // Read the multipart envelope without decoding the geometry slice. Used by the
        // client reassembler to route fragments before a full TryRead.
        public static bool TryReadFragment(byte[] data, byte revision, out ushort enemyId,
            out uint sequence, out int chunk, out int chunks, out int totalVertices, out int totalIndices)
        {
            return TryReadFragment(data, 0, data == null ? 0 : data.Length, revision, out enemyId,
                out sequence, out chunk, out chunks, out totalVertices, out totalIndices);
        }

        private static bool TryReadFragment(byte[] data, int offset, int length, byte revision, out ushort enemyId,
            out uint sequence, out int chunk, out int chunks, out int totalVertices, out int totalIndices)
        {
            enemyId = 0; sequence = 0; chunk = 0; chunks = 0; totalVertices = 0; totalIndices = 0;
            if (length < HeaderSize || BitConverter.ToUInt32(data, offset) != WireProtocol.Magic
                || data[offset + 4] != Message || data[offset + 6] != revision) return false;
            chunks = data[offset + 7]; chunk = data[offset + 80];
            if (chunks == 0 || chunk >= chunks) return false;
            enemyId = BitConverter.ToUInt16(data, offset + 12);
            sequence = BitConverter.ToUInt32(data, offset + 8);
            if (sequence == 0) return false;
            totalVertices = BitConverter.ToUInt16(data, offset + 82);
            totalIndices = BitConverter.ToUInt16(data, offset + 84);
            return true;
        }

        // Validate a fragment (envelope + slice bounds) WITHOUT allocating a frame.
        // The reassembler uses this so a malformed fragment never grows pending state.
        public static bool ValidFragment(byte[] data, byte revision)
        { return data != null && ValidRange(data, 0, data.Length, revision); }

        internal static bool ValidRange(byte[] data, int offset, int length, byte revision)
        {
            int chunk, chunks, totalVertices, totalIndices; ushort enemyId; uint sequence;
            if (!TryReadFragment(data, offset, length, revision, out enemyId, out sequence, out chunk, out chunks,
                out totalVertices, out totalIndices)) return false;
            byte flags = data[offset + 5];
            if (!ValidPresentation(flags, BitConverter.ToUInt32(data, offset + 16), BitConverter.ToSingle(data, offset + 20),
                BitConverter.ToSingle(data, offset + 24), BitConverter.ToSingle(data, offset + 28),
                BitConverter.ToSingle(data, offset + 32), BitConverter.ToSingle(data, offset + 36),
                BitConverter.ToSingle(data, offset + 40), BitConverter.ToSingle(data, offset + 44),
                data[offset + 48], BitConverter.ToInt16(data, offset + 74))) return false;
            for (int i = 94; i < HeaderSize; i++) if (data[offset + i] != 0) return false;
            bool endedName = false;
            for (int i = 50; i < 74; i++)
            {
                if (data[offset + i] == 0) endedName = true;
                else if (endedName || data[offset + i] > 127) return false;
            }
            if ((flags & Visible) == 0)
                return chunks == 1 && chunk == 0 && totalVertices == 0 && totalIndices == 0
                    && BitConverter.ToUInt16(data, offset + 86) == 0 && BitConverter.ToUInt16(data, offset + 88) == 0
                    && BitConverter.ToUInt16(data, offset + 90) == 0 && BitConverter.ToUInt16(data, offset + 92) == 0
                    && length == HeaderSize;
            if (totalVertices < 4 || totalVertices > MaxVertices || totalVertices % 4 != 0) return false;
            if (totalIndices < 6 || totalIndices > MaxIndices || totalIndices % 3 != 0) return false;
            int startVertex = BitConverter.ToUInt16(data, offset + 86);
            int startIndex = BitConverter.ToUInt16(data, offset + 88);
            int vertexCount = BitConverter.ToUInt16(data, offset + 90);
            int indexCount = BitConverter.ToUInt16(data, offset + 92);
            if (startVertex != Math.Min(chunk * ChunkVertices, totalVertices)
                || startIndex != Math.Min(chunk * ChunkIndices, totalIndices)) return false;
            if (vertexCount > ChunkVertices || vertexCount % 4 != 0
                || vertexCount != Math.Min(ChunkVertices, totalVertices - startVertex)) return false;
            if (indexCount > ChunkIndices || indexCount % 3 != 0
                || indexCount != Math.Min(ChunkIndices, totalIndices - startIndex)) return false;
            int expectedChunks = Math.Max((totalVertices + ChunkVertices - 1) / ChunkVertices,
                (totalIndices + ChunkIndices - 1) / ChunkIndices);
            if (chunks != expectedChunks) return false;
            if (length != HeaderSize + vertexCount * VertexSize + indexCount * IndexSize) return false;
            for (int i = 0; i < vertexCount; i++)
                for (int n = 14; n < VertexSize; n += 2)
                    if (BitConverter.ToInt16(data, offset + HeaderSize + i * VertexSize + n) == short.MinValue) return false;
            int indexBase = offset + HeaderSize + vertexCount * VertexSize;
            for (int i = 0; i < indexCount; i++)
                if (BitConverter.ToUInt16(data, indexBase + i * IndexSize) >= totalVertices) return false;
            return true;
        }

        // Copy one validated fragment's slice into `target`, which must already be
        // sized to totalVertices/totalIndices. Fills only the fragment's own range.
        public static bool ReadInto(byte[] data, byte revision, Frame target,
            out int startVertex, out int vertexCount, out int startIndex, out int indexCount)
        {
            return ReadSlice(data, revision, target, out startVertex, out vertexCount, out startIndex, out indexCount, false);
        }

        public static bool MatchesSlice(byte[] data, byte revision, Frame target)
        {
            int sv, vc, si, ic;
            return ReadSlice(data, revision, target, out sv, out vc, out si, out ic, true);
        }

        private static bool ReadSlice(byte[] data, byte revision, Frame target,
            out int startVertex, out int vertexCount, out int startIndex, out int indexCount, bool compareOnly)
        {
            startVertex = vertexCount = startIndex = indexCount = 0;
            if (target == null || !ValidFragment(data, revision)) return false;
            return ReadValidatedSlice(data, target, out startVertex, out vertexCount, out startIndex, out indexCount, compareOnly);
        }

        // The live reassembler already validated the packet before admission.
        internal static bool ReadValidatedSlice(byte[] data, Frame target,
            out int startVertex, out int vertexCount, out int startIndex, out int indexCount, bool compareOnly)
        {
            startVertex = vertexCount = startIndex = indexCount = 0;
            if (!SameHeader(data, target)) return false;
            if ((data[5] & Visible) == 0)
                return (target.Vertices == null || target.Vertices.Length == 0)
                    && (target.Indices == null || target.Indices.Length == 0);
            int totalVertices = BitConverter.ToUInt16(data, 82);
            int totalIndices = BitConverter.ToUInt16(data, 84);
            if (target.Vertices == null || target.Indices == null
                || target.Vertices.Length != totalVertices || target.Indices.Length != totalIndices) return false;
            startVertex = BitConverter.ToUInt16(data, 86);
            startIndex = BitConverter.ToUInt16(data, 88);
            vertexCount = BitConverter.ToUInt16(data, 90);
            indexCount = BitConverter.ToUInt16(data, 92);
            return DecodeSlice(data, target, startVertex, vertexCount, startIndex, indexCount, compareOnly);
        }

        private static bool SameHeader(byte[] data, Frame frame)
        {
            return frame.Flags == data[5] && frame.Sequence == BitConverter.ToUInt32(data, 8)
                && frame.EnemyId == BitConverter.ToUInt16(data, 12) && frame.EmitterSlot == data[81]
                && frame.SpriteId == BitConverter.ToUInt16(data, 14) && frame.Collection == BitConverter.ToUInt32(data, 16)
                && frame.X == BitConverter.ToSingle(data, 20) && frame.Y == BitConverter.ToSingle(data, 24)
                && frame.Z == BitConverter.ToSingle(data, 28) && frame.Radius == BitConverter.ToSingle(data, 32)
                && frame.ScaleX == BitConverter.ToSingle(data, 36) && frame.ScaleY == BitConverter.ToSingle(data, 40)
                && frame.ScaleZ == BitConverter.ToSingle(data, 44)
                && frame.Layer == data[48] && frame.Shader == data[49] && frame.SortingOrder == BitConverter.ToInt16(data, 74)
                && SameLayerName(data, frame.SortingLayerName)
                && frame.ColorR == data[76] && frame.ColorG == data[77] && frame.ColorB == data[78] && frame.ColorA == data[79];
        }

        // ValidFragment already checked ASCII and all zero padding.
        internal static bool SameLayerName(byte[] data, string name)
        {
            if (name == null || name.Length > SortingLayerNameSize) return false;
            for (int i = 0; i < name.Length; i++)
                if (data[50 + i] == 0 || name[i] != data[50 + i]) return false;
            return name.Length == SortingLayerNameSize || data[50 + name.Length] == 0;
        }

        // A header-only frame (no geometry) preserving the renderer identity, used as
        // the leader of a fresh multipart reassembly.
        public static Frame HeaderOnly(byte[] data)
        {
            if (data == null || data.Length < HeaderSize) return null;
            int nameLength = 0;
            while (nameLength < SortingLayerNameSize && data[50 + nameLength] != 0) nameLength++;
            Frame frame = new Frame { SortingLayerName = System.Text.Encoding.ASCII.GetString(data, 50, nameLength) };
            ReadHeaderFields(data, frame);
            return frame;
        }

        // SortingLayerName is decoded once for a new leader, or matched on rent.
        internal static void ReadHeaderFields(byte[] data, Frame frame)
        {
            frame.Flags = data[5]; frame.Sequence = BitConverter.ToUInt32(data, 8);
            frame.EnemyId = BitConverter.ToUInt16(data, 12); frame.EmitterSlot = data[81];
            frame.SpriteId = BitConverter.ToUInt16(data, 14); frame.Collection = BitConverter.ToUInt32(data, 16);
            frame.X = BitConverter.ToSingle(data, 20); frame.Y = BitConverter.ToSingle(data, 24);
            frame.Z = BitConverter.ToSingle(data, 28); frame.Radius = BitConverter.ToSingle(data, 32);
            frame.ScaleX = BitConverter.ToSingle(data, 36); frame.ScaleY = BitConverter.ToSingle(data, 40);
            frame.ScaleZ = BitConverter.ToSingle(data, 44);
            frame.Layer = data[48]; frame.Shader = data[49]; frame.SortingOrder = BitConverter.ToInt16(data, 74);
            frame.ColorR = data[76]; frame.ColorG = data[77]; frame.ColorB = data[78]; frame.ColorA = data[79];
        }

        public static bool CanDraw(Frame frame, float receivedAt, float now,
            bool actorPresent, bool tombstoned, bool actorVisible)
        {
            return frame != null && actorPresent && !tombstoned && actorVisible
                && (frame.Flags & Visible) != 0
                && !float.IsNaN(now) && !float.IsInfinity(now)
                && now >= receivedAt && now - receivedAt <= StaleAfter;
        }

        public sealed class Replay
        {
            public sealed class Entry
            {
                public Frame Frame;
                public uint Sequence;
                public float ReceivedAt;
            }

            private readonly Dictionary<int, Entry> frames = new Dictionary<int, Entry>();
            public IEnumerable<KeyValuePair<int, Entry>> Entries { get { return frames; } }
            public Dictionary<int, Entry>.Enumerator GetEnumerator() { return frames.GetEnumerator(); }
            public int Count { get { return frames.Count; } }

            public bool CanAcceptSequence(int beamId, uint sequence)
            {
                if (sequence == 0) return false;
                Entry previous;
                if (frames.TryGetValue(beamId, out previous))
                {
                    if (unchecked((int)(sequence - previous.Sequence)) <= 0) return false;
                }
                else if (frames.Count >= MaxTracked) return false;
                return true;
            }

            public bool Accept(Frame frame, float now, bool tombstoned)
            {
                Frame previous;
                return Accept(frame, now, tombstoned, out previous);
            }

            internal bool Accept(Frame frame, float now, bool tombstoned, out Frame previous)
            {
                previous = null;
                if (!ValidFrame(frame) || tombstoned || float.IsNaN(now) || float.IsInfinity(now)
                    || !CanAcceptSequence(frame.BeamId, frame.Sequence)) return false;
                Entry entry;
                if (!frames.TryGetValue(frame.BeamId, out entry))
                    frames[frame.BeamId] = entry = new Entry();
                previous = entry.Frame;
                entry.Frame = frame;
                entry.Sequence = frame.Sequence;
                entry.ReceivedAt = now;
                return true;
            }

            // Retain ordering without renewing or discarding the last complete view.
            public void RejectThrough(int beamId, uint sequence)
            {
                if (!CanAcceptSequence(beamId, sequence)) return;
                Entry entry;
                if (!frames.TryGetValue(beamId, out entry))
                    frames[beamId] = entry = new Entry();
                entry.Sequence = sequence;
            }

            public void Remove(int beamId) { frames.Remove(beamId); }
            public void Clear() { frames.Clear(); }
        }
    }
}
