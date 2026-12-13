using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    public static class BashelliskDeathWire
    {
        public const byte Message = 0xB9;
        public const int HeaderSize = 20, RecordSize = 80, PerPacket = 14, MaxParts = 255;
        public const byte End = 1;
        // #347: a legacy part (no material descriptor) used to inherit the authored prefab's
        // layer/sorting on the client, so a native effect that re-sorts itself at runtime could not
        // be represented at all. Runtime presentation travels in the record's free bytes at
        // +52..+76, which only particle/clipped-sprite parts use. Bit 5 of Flags is the marker;
        // it is off in every pre-#347 record, so old packets decode exactly as before.
        public const byte FlagRuntimePresentation = 32;
        public const byte KindSprite = 0, KindParticle = 1, KindClippedSprite = 2;
        // KindParticle reuses the Collection field as a resource key. Authored
        // particle effects are keyed under this prefix so their key space can never
        // collide with a tk2d collection name.
        public const string ParticleKeyPrefix = "particle/";
        public const int MaterialSize = 160, MaterialValues = 34;
        public const byte MaterialFormat = 1;
        public const int MaterialRecordSize = RecordSize + MaterialSize;
        public const int MaterialPerPacket = (WireProtocol.MaxInnerPayload - HeaderSize) / MaterialRecordSize;
        public sealed class MaterialState
        {
            public ushort MaterialId, Keywords;
            public byte Kind, Layer;
            public bool IgnoreTilt;
            public int SortingLayer, SortingOrder, Queue;
            // Main/palette scale+offset, atlas vector, ten scalars, three RGBA colors.
            public readonly float[] Values = new float[MaterialValues];
        }

        // Kind 4 保存幻影材质的朝向、渐变、对比度和淡出，使用现有标量槽。
        private static bool MaterialHeader(byte kind, byte layer, int order, int queue, ushort keywords)
        {
            if (kind > 4 || layer > 31 || order < short.MinValue || order > short.MaxValue
                || queue < -1 || queue > 5000 || (keywords & ~1023) != 0) return false;
            int allowed = kind == 0 || kind == 4 ? 255 : kind == 1 ? 768 : 0;
            if ((keywords & ~allowed) != 0) return false;
            for (int i = 0; i < 10; i += 2)
                if ((keywords & (3 << i)) == (3 << i)) return false;
            return true;
        }

        private static bool MaterialValue(byte kind, int index, float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            bool unused = (index >= 4 && index < 8 && kind != 0)
                || (index >= 8 && index < 12 && kind != 1)
                || (index >= 12 && index < 22 && index - 12 >= (kind == 0 ? 10 : kind == 1 ? 4 : kind == 4 ? 4 : 2))
                || (index >= 26 && kind != 0);
            return !unused || value == 0f;
        }

        public static bool ValidMaterial(MaterialState state)
        {
            if (state == null || !MaterialHeader(state.Kind, state.Layer, state.SortingOrder,
                state.Queue, state.Keywords)) return false;
            for (int i = 0; i < MaterialValues; i++)
                if (!MaterialValue(state.Kind, i, state.Values[i])) return false;
            return true;
        }

        private static bool MaterialRange(byte[] data, int offset)
        { return data != null && offset >= 0 && offset <= data.Length - MaterialSize; }

        [StructLayout(LayoutKind.Explicit)]
        private struct MaterialBits { [FieldOffset(0)] public uint U; [FieldOffset(0)] public float F; }
        private static void Material16(byte[] data, int at, ushort value)
        { data[at] = (byte)value; data[at + 1] = (byte)(value >> 8); }
        private static ushort Material16(byte[] data, int at)
        { return (ushort)(data[at] | data[at + 1] << 8); }
        private static void Material32(byte[] data, int at, uint value)
        {
            data[at] = (byte)value; data[at + 1] = (byte)(value >> 8);
            data[at + 2] = (byte)(value >> 16); data[at + 3] = (byte)(value >> 24);
        }
        private static uint Material32(byte[] data, int at)
        { return (uint)data[at] | (uint)data[at + 1] << 8 | (uint)data[at + 2] << 16 | (uint)data[at + 3] << 24; }
        private static void MaterialFloat(byte[] data, int at, float value)
        { Material32(data, at, new MaterialBits { F = value }.U); }
        private static float MaterialFloat(byte[] data, int at)
        { return new MaterialBits { U = Material32(data, at) }.F; }

        public static bool WriteMaterial(MaterialState state, byte[] data, int offset)
        {
            if (!MaterialRange(data, offset) || !ValidMaterial(state)) return false;
            Material16(data, offset, state.MaterialId);
            data[offset + 2] = state.Kind; data[offset + 3] = state.Layer;
            Material32(data, offset + 4, unchecked((uint)state.SortingLayer));
            Material32(data, offset + 8, unchecked((uint)state.SortingOrder));
            Material32(data, offset + 12, unchecked((uint)state.Queue));
            Material16(data, offset + 16, state.Keywords);
            data[offset + 18] = state.IgnoreTilt ? (byte)1 : (byte)0;
            Array.Clear(data, offset + 19, 5);
            for (int i = 0; i < MaterialValues; i++)
                MaterialFloat(data, offset + 24 + i * 4, state.Values[i]);
            return true;
        }

        public static bool ValidMaterial(byte[] data, int offset)
        {
            if (!MaterialRange(data, offset)
                || !MaterialHeader(data[offset + 2], data[offset + 3],
                    unchecked((int)Material32(data, offset + 8)), unchecked((int)Material32(data, offset + 12)),
                    Material16(data, offset + 16))
                || data[offset + 18] > 1) return false;
            for (int i = 19; i < 24; i++) if (data[offset + i] != 0) return false;
            for (int i = 0; i < MaterialValues; i++)
                if (!MaterialValue(data[offset + 2], i, MaterialFloat(data, offset + 24 + i * 4)))
                    return false;
            return true;
        }

        public static bool ReadMaterial(byte[] data, int offset, out MaterialState state)
        {
            state = null;
            if (!ValidMaterial(data, offset)) return false;
            state = new MaterialState { MaterialId = Material16(data, offset),
                Kind = data[offset + 2], Layer = data[offset + 3],
                SortingLayer = unchecked((int)Material32(data, offset + 4)),
                SortingOrder = unchecked((int)Material32(data, offset + 8)),
                Queue = unchecked((int)Material32(data, offset + 12)),
                Keywords = Material16(data, offset + 16), IgnoreTilt = data[offset + 18] != 0 };
            for (int i = 0; i < MaterialValues; i++)
                state.Values[i] = MaterialFloat(data, offset + 24 + i * 4);
            return true;
        }

        public sealed class Part
        {
            // Kind is the part discriminator carried in the record's reserved byte
            // (previously forced to zero). KindSprite keeps the original sprite
            // layout: Collection is the tk2d collection key and Sprite the frame.
            // KindParticle reuses Collection as the exact authored-particle
            // resource key; the pose floats carry the particle root's world
            // transform. The final 12 bytes carry its X/Y rotation and Z scale;
            // sprite parts leave that extension zero.
            public byte Kind;
            public ushort Id, Sprite;
            public byte Flags, R, G, B, A;
            public uint Collection;
            public float X, Y, Z, Angle, ScaleX, ScaleY, SpriteScaleX, SpriteScaleY, Height;
            // KindParticle only: the effect's authoritative host age in seconds and a
            // deterministic 32-bit seed. A late joiner or a reordered/gapped stream
            // seats the client effect at this age instead of replaying from t=0, and
            // repeated snapshots never restart it. The seed is carried as a raw uint
            // (NOT bit-reinterpreted as float) so every legal seed - including values
            // whose float bit pattern is NaN/Infinity, e.g. 0x7FC00000, or 0xFFFFFFFF -
            // survives the wire untouched. Sprite parts leave both at zero; the earlier
            // +6 indicates a material descriptor only in MaterialFormat packets;
            // particle records always leave it zero.
            public float Age;
            public uint Seed;
            public float AngleX, AngleY, ScaleZ = 1f;
            public float ClipLeft, ClipBottom, ClipRight = 1f, ClipTop = 1f;
            // Only meaningful when (Flags & FlagRuntimePresentation) != 0. SortingLayer is a raw
            // int (Unity sorting layer ids are negative hashes, e.g. -1981987969), SortingOrder a
            // short, IgnoreTilt one byte at +62, Layer a 0..31 byte at +53. The extension ends
            // at +63: +64..+76 are the clipped-sprite clip floats, never reserved bytes.
            // HasPresentation distinguishes
            // "authoritative layer 0" from "no runtime presentation carried".
            public bool HasPresentation;
            public int SortingLayer;
            public short SortingOrder;
            public bool IgnoreTilt;
            public byte Layer;
            // Null retains exact authored-resource resolution. Runtime sprite
            // overrides carry their admitted material and rendering state here.
            public MaterialState Material;
        }
        public sealed class Frame
        {
            public ushort Enemy;
            public uint Sequence;
            public bool Ended;
            public Part[] Parts;
        }
        private static bool Finite(float value)
        { return !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= 10000f; }

        // Complete snapshots replace prior parts only after all chunks arrive.
        // An empty nonterminal frame is distinct from a final release.
        private static bool ValidIdentity(byte kind, byte flags, uint collection)
        { return kind <= KindClippedSprite && flags <= 63 && collection != 0; }

        private static bool ValidPose(byte kind, ushort sprite, float x, float y, float z, float angle,
            float scaleX, float scaleY, float localXOrAge, float localYOrSeed, float height)
        {
            if (!Finite(x) || !Finite(y) || !Finite(z) || !Finite(angle) || !Finite(scaleX)
                || !Finite(scaleY) || !Finite(localXOrAge) || !Finite(height)) return false;
            if (kind == KindParticle) return sprite == 0 && localXOrAge >= 0 && height == 0;
            return Finite(localYOrSeed);
        }

        private static bool ValidExtension(byte kind, float value)
        { return Finite(value) && (kind == KindParticle || value == 0f); }

        private static bool ValidClip(byte kind, float left, float bottom, float right, float top)
        {
            return Finite(left) && Finite(bottom) && Finite(right) && Finite(top)
                && (kind == KindClippedSprite ? left <= right && bottom <= top
                    : left == 0f && bottom == 0f && right == 0f && top == 0f);
        }

        internal static bool ValidFrame(Frame frame, out bool materials)
        {
            LastRejection = null;
            materials = false;
            if (frame == null || frame.Sequence == 0 || frame.Parts == null
                || frame.Parts.Length > MaxParts || (frame.Ended && frame.Parts.Length != 0)) return false;
            var ids = new HashSet<ushort>();
            foreach (Part part in frame.Parts)
            {
                if (part == null || !ids.Add(part.Id) || !ValidIdentity(part.Kind, part.Flags, part.Collection))
                    return FrameReject(part, "identity");
                bool particle = part.Kind == KindParticle;
                if (!ValidPose(part.Kind, part.Sprite, part.X, part.Y, part.Z, part.Angle, part.ScaleX,
                    part.ScaleY, particle ? part.Age : part.SpriteScaleX, part.SpriteScaleY, part.Height))
                    return FrameReject(part, "pose");
                if (particle && (!ValidExtension(part.Kind, part.AngleX) || !ValidExtension(part.Kind, part.AngleY)
                    || !ValidExtension(part.Kind, part.ScaleZ))) return FrameReject(part, "particle-transform");
                if (((part.Flags & FlagRuntimePresentation) != 0) != (!particle && part.HasPresentation)
                    || (!particle && part.HasPresentation && part.Layer > 31)) return FrameReject(part, "presentation");
                if (part.Kind == KindClippedSprite && !ValidClip(part.Kind, part.ClipLeft, part.ClipBottom,
                    part.ClipRight, part.ClipTop)) return FrameReject(part, "clip");
                if (part.Material == null) continue;
                if (particle || !ValidMaterial(part.Material))
                    return FrameReject(part, "material kind=" + part.Material.Kind
                        + " layer=" + part.Material.Layer + " order=" + part.Material.SortingOrder
                        + " queue=" + part.Material.Queue + " keywords=" + part.Material.Keywords);
                materials = true;
            }
            return true;
        }

        // Unlike material descriptors, these fields use native byte order.
        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBits
        {
            [FieldOffset(0)] public ushort U16;
            [FieldOffset(0)] public uint U32;
            [FieldOffset(0)] public float F;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;
        }

        private static void Put16(byte[] data, int at, ushort value)
        {
            NativeBits bits = new NativeBits { U16 = value };
            data[at] = bits.B0; data[at + 1] = bits.B1;
        }

        private static void Put32(byte[] data, int at, uint value)
        { PutWord(data, at, new NativeBits { U32 = value }); }

        private static void PutFloat(byte[] data, int at, float value)
        { PutWord(data, at, new NativeBits { F = value }); }

        private static void PutWord(byte[] data, int at, NativeBits bits)
        {
            data[at] = bits.B0; data[at + 1] = bits.B1;
            data[at + 2] = bits.B2; data[at + 3] = bits.B3;
        }

        public static byte[][] Encode(Frame frame, byte revision)
        {
            bool materials;
            if (!ValidFrame(frame, out materials)) return null;
            int stride = materials ? MaterialRecordSize : RecordSize;
            int capacity = materials ? MaterialPerPacket : PerPacket;
            int chunks = Math.Max(1, (frame.Parts.Length + capacity - 1) / capacity);
            byte[][] result = new byte[chunks][];
            for (int c = 0; c < chunks; c++)
            {
                int count = Math.Min(capacity, frame.Parts.Length - c * capacity);
                byte[] packet = new byte[HeaderSize + count * stride];
                Put32(packet, 0, unchecked((uint)WireProtocol.Magic));
                packet[4] = Message; packet[5] = frame.Ended ? End : (byte)0;
                Put16(packet, 6, (ushort)frame.Parts.Length);
                Put32(packet, 8, frame.Sequence);
                Put16(packet, 12, frame.Enemy);
                packet[14] = (byte)c; packet[15] = (byte)chunks;
                Put16(packet, 16, (ushort)count);
                packet[18] = revision;
                packet[19] = materials ? MaterialFormat : (byte)0;
                for (int i = 0; i < count; i++)
                {
                    Part p = frame.Parts[c * capacity + i];
                    int at = HeaderSize + i * stride;
                    Put16(packet, at, p.Id);
                    packet[at + 2] = p.Flags;
                    packet[at + 3] = p.Kind;
                    Put16(packet, at + 4, p.Sprite);
                    Put32(packet, at + 8, p.Collection);
                    if (p.Material != null)
                    {
                        packet[at + 6] = 1;
                        WriteMaterial(p.Material, packet, at + RecordSize);
                    }
                    // +36/+40 carry SpriteScaleX/SpriteScaleY for sprite parts and the
                    // particle age/seed for KindParticle parts; the kind byte (+3)
                    // disambiguates, so the same bytes are never read as both. The
                    // seed is written raw (uint) so no legal seed is lost to float
                    // NaN/Infinity bit patterns.
                    PutFloat(packet, at + 12, p.X);
                    PutFloat(packet, at + 16, p.Y);
                    PutFloat(packet, at + 20, p.Z);
                    PutFloat(packet, at + 24, p.Angle);
                    PutFloat(packet, at + 28, p.ScaleX);
                    PutFloat(packet, at + 32, p.ScaleY);
                    PutFloat(packet, at + 36, p.Kind == KindParticle ? p.Age : p.SpriteScaleX);
                    if (p.Kind == KindParticle)
                        Put32(packet, at + 40, p.Seed);
                    else
                        PutFloat(packet, at + 40, p.SpriteScaleY);
                    PutFloat(packet, at + 44, p.Height);
                    packet[at + 48] = p.R; packet[at + 49] = p.G;
                    packet[at + 50] = p.B; packet[at + 51] = p.A;
                    if (p.Kind == KindParticle)
                    {
                        PutFloat(packet, at + 52, p.AngleX);
                        PutFloat(packet, at + 56, p.AngleY);
                        PutFloat(packet, at + 60, p.ScaleZ);
                    }
                    if (p.HasPresentation && p.Kind != KindParticle)
                    {
                        packet[at + 52] = 1;
                        Put32(packet, at + 56, unchecked((uint)p.SortingLayer));
                        Put16(packet, at + 60, unchecked((ushort)p.SortingOrder));
                        packet[at + 62] = p.IgnoreTilt ? (byte)1 : (byte)0;
                        packet[at + 53] = p.Layer;
                    }
                    if (p.Kind == KindClippedSprite)
                    {
                        PutFloat(packet, at + 64, p.ClipLeft);
                        PutFloat(packet, at + 68, p.ClipBottom);
                        PutFloat(packet, at + 72, p.ClipRight);
                        PutFloat(packet, at + 76, p.ClipTop);
                    }
                }
                result[c] = packet;
            }
            return result;
        }
        private static bool FrameReject(Part part, string rule)
        {
            LastRejection = "encode id=" + (part == null ? -1 : part.Id) + " kind="
                + (part == null ? -1 : (int)part.Kind) + " collection="
                + (part == null ? 0 : part.Collection).ToString("X8") + " sprite="
                + (part == null ? -1 : (int)part.Sprite) + " " + rule;
            return false;
        }

        public static string LastRejection { get; private set; }
        private static int rejectionPart = -1;
        private static int rejectionKind = -1;
        // Diagnostic-only: records which existing rule refused a packet. Every rule below is
        // unchanged; a native "sampled pose rejected" otherwise names no field at all.
        public static bool Valid(byte[] packet, byte revision)
        { return ValidCore(packet, 0, packet == null ? 0 : packet.Length, revision, true); }

        internal static bool ValidRange(byte[] packet, int offset, int length, byte revision)
        { return ValidCore(packet, offset, length, revision, false); }

        private static bool ValidCore(byte[] packet, int offset, int length, byte revision, bool diagnostic)
        {
            if (diagnostic) { LastRejection = null; rejectionPart = -1; }
            if (length < HeaderSize || length > WireProtocol.MaxInnerPayload
                || BitConverter.ToUInt32(packet, offset) != WireProtocol.Magic || packet[offset + 4] != Message
                || (packet[offset + 5] & ~End) != 0 || packet[offset + 18] != revision || packet[offset + 19] > MaterialFormat
                || BitConverter.ToUInt32(packet, offset + 8) == 0) return diagnostic && Reject("header");
            bool materials = packet[offset + 19] == MaterialFormat;
            int stride = materials ? MaterialRecordSize : RecordSize;
            int capacity = materials ? MaterialPerPacket : PerPacket;
            int total = BitConverter.ToUInt16(packet, offset + 6), count = BitConverter.ToUInt16(packet, offset + 16);
            if (total > MaxParts || count > capacity || ((packet[offset + 5] & End) != 0 && total != 0)
                || (materials && total == 0)
                || length != HeaderSize + count * stride
                || packet[offset + 15] != Math.Max(1, (total + capacity - 1) / capacity)
                || packet[offset + 14] >= packet[offset + 15]
                || count != Math.Min(capacity, total - packet[offset + 14] * capacity)) return diagnostic && Reject("counts");
            int start = offset + HeaderSize;
            for (int i = 0; i < count; i++)
            {
                int at = start + i * stride;
                byte kind = packet[at + 3];
                if (diagnostic) { rejectionPart = i; rejectionKind = kind; }
                ushort sprite = BitConverter.ToUInt16(packet, at + 4);
                ushort id = BitConverter.ToUInt16(packet, at);
                bool duplicate = false;
                for (int earlier = start; earlier < at; earlier += stride)
                    if (BitConverter.ToUInt16(packet, earlier) == id) { duplicate = true; break; }
                if (duplicate || packet[at + 7] != 0 || packet[at + 6] > (materials ? 1 : 0)
                    || !ValidIdentity(kind, packet[at + 2], BitConverter.ToUInt32(packet, at + 8)))
                    return diagnostic && Reject("identity flags=" + packet[at + 2] + " sprite=" + sprite
                        + " collection=" + BitConverter.ToUInt32(packet, at + 8).ToString("X8"));
                if (materials)
                {
                    if (packet[at + 6] != 0)
                    {
                        if (kind == KindParticle || !ValidMaterial(packet, at + RecordSize)) return diagnostic && Reject("material kind=" + kind + " valid=" + ValidMaterial(packet, at + RecordSize));
                    }
                    else
                        for (int n = RecordSize; n < MaterialRecordSize; n++)
                            if (packet[at + n] != 0) return diagnostic && Reject("material-reserved+" + n);
                }
                // A particle part is a single authored effect root: the sprite frame
                // channel must stay empty so a particle can never be reinterpreted as,
                // or silently mixed with, a sprite part. +36 is the particle's
                // authoritative age (must be finite and non-negative) and +40 is a raw
                // uint seed that is deliberately NOT float-validated: values like
                // 0x7FC00000 or 0xFFFFFFFF are legal seeds whose float bit pattern is
                // NaN, so they must roundtrip untouched. +44 (height) stays zero.
                if (!ValidPose(kind, sprite, MaterialFloat(packet, at + 12), MaterialFloat(packet, at + 16),
                    MaterialFloat(packet, at + 20), MaterialFloat(packet, at + 24), MaterialFloat(packet, at + 28),
                    MaterialFloat(packet, at + 32), MaterialFloat(packet, at + 36), MaterialFloat(packet, at + 40),
                    MaterialFloat(packet, at + 44))) return diagnostic && Reject("pose");
                bool presentation = (packet[at + 2] & FlagRuntimePresentation) != 0;
                if (presentation && kind == KindParticle) return diagnostic && Reject("presentation-on-particle");
                if (presentation)
                {
                    // The presentation extension is exactly +52..+63. +64..+76 belong to a
                    // CLIPPED sprite's four clip floats, so they must NOT be zero-checked here:
                    // native85l failed with kind=2, +75=63 (ClipTop=0.875f) and dropped the
                    // whole stream. The clip range/finite checks below still cover those bytes.
                    if (packet[at + 52] != 1 || packet[at + 53] > 31 || packet[at + 54] != 0
                        || packet[at + 55] != 0 || packet[at + 62] > 1 || packet[at + 63] != 0)
                    return diagnostic && Reject("presentation-bytes 52=" + packet[at + 52] + " 53=" + packet[at + 53]
                        + " 54=" + packet[at + 54] + " 55=" + packet[at + 55] + " 62=" + packet[at + 62]
                        + " 63=" + packet[at + 63] + " 75=" + packet[at + 75] + " 76=" + packet[at + 76]
                        + " sortingLayer=" + BitConverter.ToInt32(packet, at + 56)
                        + " order=" + BitConverter.ToInt16(packet, at + 60));
                }
                else
                    for (int n = 52; n <= 60; n += 4)
                    {
                        float value = BitConverter.ToSingle(packet, at + n);
                        if (!ValidExtension(kind, value)) return diagnostic && Reject("pose52+" + n + "=" + value);
                    }
                if (!ValidClip(kind, MaterialFloat(packet, at + 64), MaterialFloat(packet, at + 68),
                    MaterialFloat(packet, at + 72), MaterialFloat(packet, at + 76))) return diagnostic && Reject("clip");
            }
            return true;
        }
        private static bool Reject(string rule)
        {
            LastRejection = "part=" + rejectionPart + " kind=" + rejectionKind + " " + rule;
            return false;
        }

        public sealed class Assembler
        {
            private readonly ushort enemy;
            private uint sequence, applied;
            private int total;
            private byte format;
            private bool ended, rejected;
            private byte[][] chunks;
            public Assembler(ushort enemy) { this.enemy = enemy; }
            public Frame Accept(byte[] packet, byte revision)
            {
                if (ended || !Valid(packet, revision) || BitConverter.ToUInt16(packet, 12) != enemy)
                    return null;
                uint incoming = BitConverter.ToUInt32(packet, 8);
                if (!BossChildrenWire.IsNewer(incoming, applied)) return null;
                if (incoming != sequence)
                {
                    if (!BossChildrenWire.IsNewer(incoming, sequence)) return null;
                    sequence = incoming; total = BitConverter.ToUInt16(packet, 6); format = packet[19];
                    rejected = false;
                    chunks = new byte[packet[15]][];
                }
                if (rejected) return null;
                if (format != packet[19] || total != BitConverter.ToUInt16(packet, 6) || chunks.Length != packet[15])
                    return RejectPending();
                byte[] previous = chunks[packet[14]];
                if (previous != null)
                {
                    if (previous.Length != packet.Length) return RejectPending();
                    for (int i = 0; i < previous.Length; i++)
                        if (previous[i] != packet[i]) return RejectPending();
                    return null;
                }
                chunks[packet[14]] = (byte[])packet.Clone();
                foreach (byte[] chunk in chunks) if (chunk == null) return null;
                var parts = new Part[total];
                var ids = new HashSet<ushort>();
                int index = 0;
                int stride = format == MaterialFormat ? MaterialRecordSize : RecordSize;
                foreach (byte[] chunk in chunks)
                    for (int i = 0; i < BitConverter.ToUInt16(chunk, 16); i++)
                    {
                        int at = HeaderSize + i * stride;
                        ushort id = BitConverter.ToUInt16(chunk, at);
                        if (!ids.Add(id)) return null;
                        MaterialState material = null;
                        if (chunk[at + 6] != 0 && !ReadMaterial(chunk, at + RecordSize, out material)) return null;
                        parts[index++] = new Part { Id = id, Kind = chunk[at + 3], Flags = chunk[at + 2], Material = material,
                            Sprite = BitConverter.ToUInt16(chunk, at + 4), Collection = BitConverter.ToUInt32(chunk, at + 8),
                            X = BitConverter.ToSingle(chunk, at + 12), Y = BitConverter.ToSingle(chunk, at + 16),
                            Z = BitConverter.ToSingle(chunk, at + 20), Angle = BitConverter.ToSingle(chunk, at + 24),
                            ScaleX = BitConverter.ToSingle(chunk, at + 28), ScaleY = BitConverter.ToSingle(chunk, at + 32),
                            SpriteScaleX = BitConverter.ToSingle(chunk, at + 36), SpriteScaleY = BitConverter.ToSingle(chunk, at + 40),
                            Height = BitConverter.ToSingle(chunk, at + 44),
                            Age = chunk[at + 3] == KindParticle ? BitConverter.ToSingle(chunk, at + 36) : 0f,
                            Seed = chunk[at + 3] == KindParticle ? BitConverter.ToUInt32(chunk, at + 40) : 0u,
                            AngleX = BitConverter.ToSingle(chunk, at + 52),
                            AngleY = BitConverter.ToSingle(chunk, at + 56),
                            ScaleZ = BitConverter.ToSingle(chunk, at + 60),
                            ClipLeft = BitConverter.ToSingle(chunk, at + 64),
                            ClipBottom = BitConverter.ToSingle(chunk, at + 68),
                            ClipRight = BitConverter.ToSingle(chunk, at + 72),
                            ClipTop = BitConverter.ToSingle(chunk, at + 76),
                            HasPresentation = (chunk[at + 2] & FlagRuntimePresentation) != 0,
                            SortingLayer = (chunk[at + 2] & FlagRuntimePresentation) != 0
                                ? BitConverter.ToInt32(chunk, at + 56) : 0,
                            SortingOrder = (chunk[at + 2] & FlagRuntimePresentation) != 0
                                ? BitConverter.ToInt16(chunk, at + 60) : (short)0,
                            IgnoreTilt = (chunk[at + 2] & FlagRuntimePresentation) != 0 && chunk[at + 62] != 0,
                            Layer = (chunk[at + 2] & FlagRuntimePresentation) != 0 ? chunk[at + 53] : (byte)0,
                            R = chunk[at + 48], G = chunk[at + 49], B = chunk[at + 50], A = chunk[at + 51] };
                    }
                applied = incoming;
                ended = (packet[5] & End) != 0;
                return new Frame { Enemy = enemy, Sequence = incoming, Ended = ended, Parts = parts };
            }
            private Frame RejectPending()
            {
                // Keep the sequence barrier after discarding contradictory fragments.
                rejected = true;
                chunks = null;
                return null;
            }
        }
    }
}
