using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // Statue-eye COMBAT trail wire codec (r87, WORLD-point revision).  This is a
    // *separate* codec from the intro-eye BeholsterChargeWire shape, but it rides
    // the SAME opcode (StatueEyeWire.Message == 0xB6) by claiming the previously
    // reserved variant byte at offset [5].  The intro (variant 0) frame is
    // byte-identical to the old BeholsterChargeWire layout and keeps working
    // untouched; variant 0 always has header byte [5] == 0, so a packet authored
    // as variant 1 is rejected by the intro decoder, never silently mis-read as
    // intro eyes.
    //
    // AUTHORITATIVE GEOMETRY, NOT LOCAL OFFSETS.  An earlier revision shipped each
    // trail child's local offset and let the client's own TrailRenderer invent the
    // motion history, which is not equivalent: the client emitter never moved the
    // way the host emitter did, so the ribbon was wrong.  This revision instead
    // samples the LIVE host TrailRenderer with the real Unity API -
    // TrailRenderer.GetPositions(Vector3[]) - and ships those WORLD-space points
    // verbatim.  The client then draws them with a FRESH pure LineRenderer
    // (LineRenderer.SetPositions, world points, useWorldSpace = true) using the
    // exact authored widthCurve / colour gradient / material / alignment / texture
    // mode / caps / corners.  Trail history therefore travels on the wire; the
    // client never re-simulates a trail solver.  (This Unity build exposes
    // TrailRenderer.GetPositions / GetPosition / Clear but NO BakeMesh and NO
    // SetPositions, which is exactly why the client authors a LineRenderer.)
    //
    // MULTIPART.  A multi-point world trail can be far larger than a header + a
    // few floats, so a snapshot is split into bounded chunks and only applied once
    // EVERY chunk has arrived (the same complete-snapshot reassembly shape as
    // BashelliskDeathWire).  A partial snapshot is never drawn.
    //
    // Header (20 bytes, same size class as the other multipart codecs):
    //   [0-3]   Magic (WireProtocol.Magic)
    //   [4]     Message (StatueEyeWire.Message == 0xB6)
    //   [5]     Variant (1 == combat trail)
    //   [6-7]   TrailNode count (LE ushort, <= MaxTrails)
    //   [8-11]  Sequence (uint32)
    //   [12-13] Enemy (ushort)
    //   [14]    Level (0..3, the BossStatueController m_level)
    //   [15]    Flags (bit0 == visible)
    //   [16]    Chunk index (0-based)
    //   [17]    Chunk count (>=1)
    //   [18]    Revision
    //   [19]    Reserved (must be 0)
    //
    // Chunk body: a series of TrailNode records (44 bytes each) for the trails
    // assigned to this chunk.  A node is a whole trail; a trail is never split
    // across chunks, so the count byte in the header is authoritative and a chunk
    // simply carries the next node:
    //   [0-3]   NodeId (uint32, nonzero, unique, == authored child id)
    //   [4-7]   PointCount (uint32, 0..MaxPoints, the host GetPositions count)
    //   [8-11]  MaterialIndex (uint32; 0 == "no material hint", else 1-based into
    //           the frame's bounded material-name table)
    //   [12-15] Enabled (uint32; 0/1 mirror of the authored renderer.enabled)
    //   [16-19] StartWidth  (float, the node's startWidth)
    //   [20-23] EndWidth    (float)
    //   [24-27] WidthMultiplier (float)
    //   [28-31] NumCornerVertices (uint32)
    //   [32-35] NumCapVertices (uint32)
    //   [36-39] Alignment (uint32, LineAlignment: 0 View, 1 Local)
    //   [40-43] TextureMode (uint32, LineTextureMode)
    //   then PointCount * 12 bytes of WORLD-space points (float x, y, z)
    //
    // After the nodes comes the bounded authored-material-name table, carried
    // ONCE per snapshot (in the FIRST chunk only, so it is not duplicated):
    //   [0]        MaterialCount (byte, <= MaxMaterials)
    //   then for each entry: [0-1] uint16 byteLength, [2..] UTF-8 bytes (<= MaxMaterialBytes)
    //   then [0]   PadZero (reserved byte, must be 0) so trailing garbage is rejected.
    //
    // Cap: every chunk is bounded to WireProtocol.MaxInnerPayload (1164 bytes) so a
    // snapshot always fits one datagram-budget inner payload. Oversized histories
    // fail validation; points are never truncated or subsampled.
    public static class StatueTrailWire
    {
        public const byte Message = 0xB6;
        public const byte Variant = 1;

        public const int HeaderSize = 20;
        public const int RecordSize = 44;
        public const int MaxTrails = 4;      // authored roots have 1..3 children
        public const int LevelCount = 4;     // BossStatueController.levelData[0..3]

        // World history bounds.  MaxPoints is the most points one trail may carry;
        // MaxPointBytes is the total point budget per snapshot (across all its
        // trails), so a 4-trail snapshot stays a handful of small chunks.
        public const int MaxPoints = 64;
        public const int MaxPointBytes = 2400;

        // The bounded material-name table carried once per snapshot.
        public const int MaxMaterials = 4;
        public const int MaxMaterialBytes = 64;

        public const float MaxWorld = 10000f;   // world coordinate magnitude bound
        public const float MaxWidth = 100f;
        public const float MaxWidthMultiplier = 16f;
        public const int MaxCapVertices = 64;

        public const float SampleInterval = 0.05f;
        public const float StaleAfter = 0.35f;
        public const float EndReplayFor = 0.75f;
        public const int MaxOwners = 32;

        public sealed class TrailNode
        {
            public uint Id;
            public uint MaterialIndex;              // 0 == no hint; else 1-based table slot
            public bool Enabled = true;
            public float StartWidth, EndWidth, WidthMultiplier;
            public uint NumCornerVertices, NumCapVertices;
            public uint Alignment;                  // LineAlignment: 0 View, 1 Local
            public uint TextureMode;                // LineTextureMode
            // WORLD-space polyline sampled from the host TrailRenderer.GetPositions.
            public float[] WorldPoints;             // length == 3 * pointCount
            // Node ids are alphabetically sorted before chunking so they can be
            // reordered by the wire and still reassemble deterministically.
            public int PointCount { get { return WorldPoints == null ? 0 : WorldPoints.Length / 3; } }
        }

        public sealed class Frame
        {
            public byte Level;
            public ushort Enemy;
            public uint Sequence;
            public bool Visible = true;
            public TrailNode[] Trails = new TrailNode[0];
            // Bounded authored material names; index 0 here is MaterialIndex 1.
            public string[] Materials = new string[0];
        }

        private static bool Finite(float value, float limit)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= limit;
        }

        private static int NodeBytes(TrailNode node)
        {
            return RecordSize + node.PointCount * 12;
        }

        private static int TableBytes(string[] materials)
        {
            int size = 1 + 1;   // count byte + pad byte
            if (materials == null) return size;
            for (int i = 0; i < materials.Length; i++)
            {
                string name = materials[i];
                size += 2 + (name == null ? 0 : System.Text.Encoding.UTF8.GetByteCount(name));
            }
            return size;
        }

        // Splits a snapshot into bounded chunks.  Trail nodes are emitted in sorted
        // id order so a reordered chunk stream still reassembles identically; the
        // material table is appended to the FIRST chunk only (chunk 0's byte budget
        // is reduced by TableBytes so no node overlaps the table).
        public static byte[][] Encode(Frame frame, byte revision)
        {
            if (!ValidFrame(frame, revision, true)) return null;
            int[] order = SortedOrder(frame.Trails);
            string[] table = frame.Materials == null ? new string[0] : frame.Materials;
            int tableSize = TableBytes(table);
            List<byte[]> chunks = new List<byte[]>();
            byte[] current = NewChunk(frame, revision, chunks.Count, 0);
            int used = HeaderSize;
            int firstUsed = -1;                                  // used bytes of chunk 0 after its nodes
            for (int k = 0; k < order.Length; k++)
            {
                TrailNode node = frame.Trails[order[k]];
                int need = NodeBytes(node);
                // The first chunk must also leave room for the whole material table.
                int limit = chunks.Count == 0 ? WireProtocol.MaxInnerPayload - tableSize : WireProtocol.MaxInnerPayload;
                if (used + need > limit && used > HeaderSize)
                {
                    if (chunks.Count == 0) firstUsed = used;
                    chunks.Add(current);
                    current = NewChunk(frame, revision, chunks.Count, 0);
                    used = HeaderSize;
                }
                WriteNode(current, used, node);
                used += need;
            }
            if (chunks.Count == 0) firstUsed = used;
            chunks.Add(current);
            WriteTable(chunks[0], firstUsed, table);             // table trails chunk 0's nodes
            // Trim each chunk to its exact byte length and stamp chunk index/count.
            byte[][] result = new byte[chunks.Count][];
            for (int c = 0; c < chunks.Count; c++)
            {
                byte[] full = chunks[c];
                int len = ExactLength(full, frame, revision, c);
                byte[] exact = new byte[len];
                Array.Copy(full, exact, len);
                exact[16] = (byte)c; exact[17] = (byte)chunks.Count;
                result[c] = exact;
            }
            return result;
        }

        private static byte[] NewChunk(Frame frame, byte revision, int index, int count)
        {
            byte[] packet = new byte[WireProtocol.MaxInnerPayload];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = Message; packet[5] = Variant;
            Array.Copy(BitConverter.GetBytes((ushort)frame.Trails.Length), 0, packet, 6, 2);
            Array.Copy(BitConverter.GetBytes(frame.Sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(frame.Enemy), 0, packet, 12, 2);
            packet[14] = frame.Level; packet[15] = (byte)(frame.Visible ? 1 : 0);
            packet[16] = (byte)index; packet[17] = (byte)count;
            packet[18] = revision; packet[19] = 0;
            return packet;
        }

        private static void WriteNode(byte[] packet, int at, TrailNode node)
        {
            Array.Copy(BitConverter.GetBytes(node.Id), 0, packet, at, 4);
            Array.Copy(BitConverter.GetBytes((uint)node.PointCount), 0, packet, at + 4, 4);
            Array.Copy(BitConverter.GetBytes(node.MaterialIndex), 0, packet, at + 8, 4);
            Array.Copy(BitConverter.GetBytes(node.Enabled ? 1u : 0u), 0, packet, at + 12, 4);
            float[] values = { node.StartWidth, node.EndWidth, node.WidthMultiplier };
            for (int n = 0; n < values.Length; n++)
                Array.Copy(BitConverter.GetBytes(values[n]), 0, packet, at + 16 + n * 4, 4);
            Array.Copy(BitConverter.GetBytes(node.NumCornerVertices), 0, packet, at + 28, 4);
            Array.Copy(BitConverter.GetBytes(node.NumCapVertices), 0, packet, at + 32, 4);
            Array.Copy(BitConverter.GetBytes(node.Alignment), 0, packet, at + 36, 4);
            Array.Copy(BitConverter.GetBytes(node.TextureMode), 0, packet, at + 40, 4);
            for (int p = 0; p < node.PointCount; p++)
            {
                int pat = at + RecordSize + p * 12;
                Array.Copy(BitConverter.GetBytes(node.WorldPoints[p * 3]), 0, packet, pat, 4);
                Array.Copy(BitConverter.GetBytes(node.WorldPoints[p * 3 + 1]), 0, packet, pat + 4, 4);
                Array.Copy(BitConverter.GetBytes(node.WorldPoints[p * 3 + 2]), 0, packet, pat + 8, 4);
            }
        }

        private static void WriteTable(byte[] packet, int at, string[] materials)
        {
            int count = materials == null ? 0 : materials.Length;
            packet[at] = (byte)count;
            int cursor = at + 1;
            for (int i = 0; i < count; i++)
            {
                string name = materials[i];
                byte[] utf8 = name == null ? new byte[0] : System.Text.Encoding.UTF8.GetBytes(name);
                Array.Copy(BitConverter.GetBytes((ushort)utf8.Length), 0, packet, cursor, 2);
                Array.Copy(utf8, 0, packet, cursor + 2, utf8.Length);
                cursor += 2 + utf8.Length;
            }
            packet[cursor] = 0;
        }

        // The exact byte length of chunk c: header + the nodes it holds + (chunk 0
        // only) the material table.  Mirrors the encoder split so nothing is padded.
        private static int ExactLength(byte[] full, Frame frame, byte revision, int c)
        {
            int[] order = SortedOrder(frame.Trails);
            List<int> perChunk = new List<int>();
            List<int> nodeIndex = new List<int>();
            string[] table = frame.Materials == null ? new string[0] : frame.Materials;
            int tableSize = TableBytes(table);
            int used = HeaderSize; int current = 0; int count = 0;
            for (int k = 0; k < order.Length; k++)
            {
                TrailNode node = frame.Trails[order[k]];
                int need = NodeBytes(node);
                int limit = current == 0 ? WireProtocol.MaxInnerPayload - tableSize : WireProtocol.MaxInnerPayload;
                if (used + need > limit && used > HeaderSize)
                {
                    perChunk.Add(used + (current == 0 ? tableSize : 0)); nodeIndex.Add(count);
                    current++; used = HeaderSize; count = 0;
                }
                used += need; count++;
            }
            if (c == 0) used += tableSize;
            perChunk.Add(used); nodeIndex.Add(count);
            return perChunk[c];
        }

        private static int[] SortedOrder(TrailNode[] trails)
        {
            int[] order = new int[trails.Length];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            for (int i = 1; i < order.Length; i++)
            {
                int key = order[i]; uint id = trails[key].Id; int j = i - 1;
                while (j >= 0 && trails[order[j]].Id > id) { order[j + 1] = order[j]; j--; }
                order[j + 1] = key;
            }
            return order;
        }

        private static bool ReadNode(byte[] data, int at, int end, bool materialize, out TrailNode node, out int consumed)
        {
            node = null; consumed = 0;
            if (end - at < RecordSize) return false;
            uint count = BitConverter.ToUInt32(data, at + 4);
            if (count > MaxPoints || BitConverter.ToUInt32(data, at + 12) > 1) return false;
            int total = RecordSize + (int)count * 12;
            if (end - at < total) return false;
            uint id = BitConverter.ToUInt32(data, at);
            float startWidth = BitConverter.ToSingle(data, at + 16), endWidth = BitConverter.ToSingle(data, at + 20);
            float multiplier = BitConverter.ToSingle(data, at + 24);
            uint corners = BitConverter.ToUInt32(data, at + 28), caps = BitConverter.ToUInt32(data, at + 32);
            uint alignment = BitConverter.ToUInt32(data, at + 36), texture = BitConverter.ToUInt32(data, at + 40);
            if (!ValidNodeSettings(id, startWidth, endWidth, multiplier, corners, caps, alignment, texture)) return false;
            TrailNode value = materialize ? new TrailNode {
                Id = id,
                MaterialIndex = BitConverter.ToUInt32(data, at + 8),
                Enabled = BitConverter.ToUInt32(data, at + 12) != 0,
                StartWidth = startWidth, EndWidth = endWidth, WidthMultiplier = multiplier,
                NumCornerVertices = corners, NumCapVertices = caps, Alignment = alignment, TextureMode = texture,
                WorldPoints = new float[count * 3] } : null;
            for (int p = 0; p < count; p++)
            {
                int pat = at + RecordSize + p * 12;
                float x = BitConverter.ToSingle(data, pat), y = BitConverter.ToSingle(data, pat + 4),
                    z = BitConverter.ToSingle(data, pat + 8);
                if (!Finite(x, MaxWorld) || !Finite(y, MaxWorld) || !Finite(z, MaxWorld)) return false;
                if (materialize)
                { value.WorldPoints[p * 3] = x; value.WorldPoints[p * 3 + 1] = y; value.WorldPoints[p * 3 + 2] = z; }
            }
            node = value; consumed = total; return true;
        }

        private static bool ValidNodeSettings(uint id, float start, float end, float multiplier,
            uint corners, uint caps, uint alignment, uint texture)
        {
            return id != 0 && Finite(start, MaxWidth) && Finite(end, MaxWidth) && Finite(multiplier, MaxWidthMultiplier)
                && start >= 0f && end >= 0f && (start > 0f || end > 0f)
                && corners <= MaxCapVertices && caps <= MaxCapVertices && alignment <= 1 && texture <= 3;
        }

        private static bool ValidNode(TrailNode node)
        {
            if (node == null || node.WorldPoints == null || node.WorldPoints.Length % 3 != 0 || node.PointCount > MaxPoints
                || !ValidNodeSettings(node.Id, node.StartWidth, node.EndWidth, node.WidthMultiplier,
                    node.NumCornerVertices, node.NumCapVertices, node.Alignment, node.TextureMode)) return false;
            for (int p = 0; p < node.PointCount; p++)
            {
                if (!Finite(node.WorldPoints[p * 3], MaxWorld)
                    || !Finite(node.WorldPoints[p * 3 + 1], MaxWorld)
                    || !Finite(node.WorldPoints[p * 3 + 2], MaxWorld)) return false;
            }
            return true;
        }

        private static bool ReadTable(byte[] data, int at, int length, bool materialize, out string[] materials)
        {
            materials = null;
            if (at < 0 || at + 1 > length) return false;
            int count = data[at];
            if (count > MaxMaterials) return false;
            string[] result = materialize ? new string[count] : null;
            int cursor = at + 1;
            for (int i = 0; i < count; i++)
            {
                if (cursor + 2 > length) return false;
                int byteLen = BitConverter.ToUInt16(data, cursor);
                cursor += 2;
                if (byteLen > MaxMaterialBytes || cursor + byteLen > length) return false;
                if (materialize) result[i] = byteLen == 0 ? "" : System.Text.Encoding.UTF8.GetString(data, cursor, byteLen);
                cursor += byteLen;
            }
            if (cursor + 1 != length || data[cursor] != 0) return false;
            materials = result;
            return true;
        }

        // Parses a SINGLE chunk.  The material table is present in chunk 0 only;
        // other chunks end exactly at their last node.
        public static bool TryReadChunk(byte[] data, byte revision, out Frame frame, out byte index,
            out byte count, out string[] materials)
        {
            return TryReadChunk(data, 0, data == null ? 0 : data.Length, revision, true,
                out frame, out index, out count, out materials);
        }

        internal static bool ValidChunkRange(byte[] data, int offset, int length, byte revision)
        {
            Frame frame; byte index, count; string[] materials;
            return TryReadChunk(data, offset, length, revision, false, out frame, out index, out count, out materials);
        }

        private static bool TryReadChunk(byte[] data, int offset, int length, byte revision, bool materialize,
            out Frame frame, out byte index, out byte count, out string[] materials)
        {
            frame = null; index = 0; count = 0; materials = null;
            if (length < HeaderSize || length > WireProtocol.MaxInnerPayload) return false;
            if (BitConverter.ToUInt32(data, offset) != WireProtocol.Magic || data[offset + 4] != Message
                || data[offset + 5] != Variant || data[offset + 18] != revision || data[offset + 19] != 0
                || (data[offset + 15] & ~1) != 0 || data[offset + 14] >= LevelCount) return false;
            int total = BitConverter.ToUInt16(data, offset + 6);
            if (total > MaxTrails) return false;
            index = data[offset + 16]; count = data[offset + 17];
            if (count == 0 || count > Math.Max(1, total) || index >= count
                || BitConverter.ToUInt32(data, offset + 8) == 0) return false;
            int cursor = offset + HeaderSize, end = offset + length;
            List<TrailNode> nodes = materialize ? new List<TrailNode>() : null;
            int pointBytes = 0, nodeCount = 0;
            while (cursor < end)
            {
                TrailNode node;
                int consumed;
                if (!ReadNode(data, cursor, end, materialize, out node, out consumed)) break;
                pointBytes += consumed - RecordSize;
                if (pointBytes > MaxPointBytes) return false;
                if (materialize) nodes.Add(node);
                nodeCount++;
                cursor += consumed;
            }
            if (index == 0)
            {
                string[] table;
                if (!ReadTable(data, cursor, end, materialize, out table)) return false;
                materials = table;
            }
            else if (cursor != end) return false;
            if (nodeCount > total || (count == 1 && nodeCount != total)) return false;
            if (materialize)
                frame = new Frame { Level = data[offset + 14], Enemy = BitConverter.ToUInt16(data, offset + 12),
                    Sequence = BitConverter.ToUInt32(data, offset + 8), Visible = (data[offset + 15] & 1) != 0,
                    Trails = nodes.ToArray() };
            return true;
        }

        // Convenience: a single-chunk snapshot decodes as a whole frame (also keeps
        // the plain roundtrip tests simple).
        public static bool TryRead(byte[] data, byte revision, out Frame frame)
        {
            frame = null;
            byte index, count; string[] materials;
            Frame part;
            if (!TryReadChunk(data, revision, out part, out index, out count, out materials)) return false;
            if (count != 1 || index != 0) return false;
            part.Materials = materials == null ? new string[0] : materials;
            if (!ValidFrame(part, revision, false)) return false;
            frame = part; return true;
        }

        public static bool Valid(byte[] data, byte revision)
        {
            Frame ignored; return TryRead(data, revision, out ignored);
        }

        // Whole-frame value validation (authoring + decode).  Every field the
        // encoder would have produced is re-checked, so a corrupt but
        // structurally-length-valid packet is still rejected by value.
        public static bool ValidFrame(Frame frame, byte revision, bool authoring)
        {
            if (frame == null) return false;
            if (frame.Level >= LevelCount) return false;
            if (frame.Sequence == 0) return false;
            int count = frame.Trails == null ? 0 : frame.Trails.Length;
            if (count > MaxTrails) return false;
            int materialCount = frame.Materials == null ? 0 : frame.Materials.Length;
            if (materialCount > MaxMaterials) return false;
            int pointBytes = 0;
            for (int i = 0; i < materialCount; i++)
            {
                string name = frame.Materials[i];
                if (name != null && System.Text.Encoding.UTF8.GetByteCount(name) > MaxMaterialBytes) return false;
            }
            if (count == 0) return true;   // explicit end frame
            HashSet<uint> ids = new HashSet<uint>();
            for (int i = 0; i < count; i++)
            {
                TrailNode node = frame.Trails[i];
                if (!ValidNode(node) || !ids.Add(node.Id)) return false;
                if (node.MaterialIndex > (uint)materialCount) return false;
                pointBytes += node.PointCount * 12;
            }
            if (pointBytes > MaxPointBytes) return false;
            return true;
        }

        // Per-enemy replay bookkeeping, the same shape as BeholsterChargeWire.Replay.
        public sealed class Replay
        {
            public sealed class Entry
            {
                public uint Sequence;
                public float At;
                public Frame Frame;
            }
            private readonly Dictionary<ushort, Entry> entries = new Dictionary<ushort, Entry>();

            public int Count { get { return entries.Count; } }

            public IEnumerable<KeyValuePair<ushort, Entry>> Entries { get { return entries; } }

            public bool Accept(Frame frame, float now, bool tombstoned)
            {
                if (!ValidFrame(frame, WireProtocol.Revision, true) || tombstoned || !Finite(now, float.MaxValue)) return false;
                Entry prior;
                if (entries.TryGetValue(frame.Enemy, out prior))
                {
                    if (unchecked((int)(frame.Sequence - prior.Sequence)) <= 0) return false;
                    prior.Sequence = frame.Sequence; prior.At = now; prior.Frame = frame;
                    return true;
                }
                if (entries.Count >= MaxOwners) return false;
                entries[frame.Enemy] = new Entry { Sequence = frame.Sequence, At = now, Frame = frame };
                return true;
            }

            public bool TryGet(ushort enemy, out Entry entry) { return entries.TryGetValue(enemy, out entry); }

            public void Remove(ushort enemy) { entries.Remove(enemy); }

            public void Clear() { entries.Clear(); }
        }

        public static bool Fresh(float at, float now)
        {
            return Finite(at, float.MaxValue) && Finite(now, float.MaxValue)
                && now >= at && now - at <= StaleAfter;
        }
    }
}
