using System;
using System.Collections.Generic;
using System.Text;

namespace EtgMultiplayer
{
    /// <summary>
    /// Pluggable local visual asset resolver seam (PR12 style).
    /// When PR12 merges CompatApi.VisualAssets, it can register itself via
    /// CompatApi.SetVisualAssetResolver without changing PR16 wire or controller logic.
    /// </summary>
    public interface ICompatVisualAssetResolver
    {
        bool TryResolve(string key, out object asset);
        bool TryGetKey(object asset, out string key);
    }

    /// <summary>
    /// Lightweight default local registry for persistent attached visual assets.
    /// Resolves ONLY locally registered stable keys; never accepts remote paths or type names.
    /// </summary>
    public sealed class CompatPersistentVisualAssetRegistry : ICompatVisualAssetResolver
    {
        internal const int MinKeyBytes = 3;
        internal const int MaxKeyBytes = 128;

        private readonly Dictionary<string, object> byKey = new Dictionary<string, object>(StringComparer.Ordinal);
        private readonly Dictionary<object, string> byAsset = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);

        private sealed class ReferenceEqualityComparer : IEqualityComparer<object>
        {
            internal static readonly ReferenceEqualityComparer Instance = new ReferenceEqualityComparer();
            public new bool Equals(object x, object y) { return ReferenceEquals(x, y); }
            public int GetHashCode(object obj) { return obj == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj); }
        }

        /// <summary>
        /// Validates a PR12-style local stable key: "namespace:asset_name", ASCII [a-zA-Z0-9._-],
        /// single colon, no path separators, no "..", no whitespace/type-name punctuation.
        /// </summary>
        public static bool IsValidStableKey(string key)
        {
            if (key == null || key.Length < MinKeyBytes || key.Length > MaxKeyBytes) return false;
            int colon = -1;
            char prev = '\0';
            for (int i = 0; i < key.Length; ++i)
            {
                char c = key[i];
                if (c == ':')
                {
                    if (colon >= 0) return false;
                    colon = i;
                }
                else if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                         (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_')
                {
                    if (c == '.' && prev == '.') return false;
                }
                else
                {
                    return false;
                }
                prev = c;
            }
            return colon > 0 && colon < key.Length - 1;
        }

        /// <summary>Zero-allocation wire-byte validator for ASCII stable keys.</summary>
        internal static bool IsValidStableKeyBytes(byte[] data, int offset, int length)
        {
            if (data == null || length < MinKeyBytes || length > MaxKeyBytes ||
                offset < 0 || offset > data.Length - length) return false;
            int colon = -1;
            byte prev = 0;
            for (int i = 0; i < length; ++i)
            {
                byte b = data[offset + i];
                if (b == (byte)':')
                {
                    if (colon >= 0) return false;
                    colon = i;
                }
                else if ((b >= (byte)'a' && b <= (byte)'z') || (b >= (byte)'A' && b <= (byte)'Z') ||
                         (b >= (byte)'0' && b <= (byte)'9') || b == (byte)'.' || b == (byte)'-' || b == (byte)'_')
                {
                    if (b == (byte)'.' && prev == (byte)'.') return false;
                }
                else
                {
                    return false;
                }
                prev = b;
            }
            return colon > 0 && colon < length - 1;
        }

        public bool Register(string key, object asset)
        {
            if (asset == null || !IsValidStableKey(key)) return false;
            object priorAsset;
            if (byKey.TryGetValue(key, out priorAsset))
                return ReferenceEquals(priorAsset, asset);
            string priorKey;
            if (byAsset.TryGetValue(asset, out priorKey))
                return string.Equals(priorKey, key, StringComparison.Ordinal);
            byKey.Add(key, asset);
            byAsset.Add(asset, key);
            return true;
        }

        public bool TryResolve(string key, out object asset)
        {
            asset = null;
            if (!IsValidStableKey(key)) return false;
            return byKey.TryGetValue(key, out asset);
        }

        public bool TryGetKey(object asset, out string key)
        {
            key = null;
            if (asset == null) return false;
            return byAsset.TryGetValue(asset, out key);
        }

        public void Clear()
        {
            byKey.Clear();
            byAsset.Clear();
        }
    }

    public static partial class CompatApi
    {
        internal static readonly CompatPersistentVisualAssetRegistry DefaultVisualAssets = new CompatPersistentVisualAssetRegistry();
        private static ICompatVisualAssetResolver customVisualAssetResolver;

        internal static ICompatVisualAssetResolver ActiveVisualAssetResolver
        {
            get { return customVisualAssetResolver != null ? customVisualAssetResolver : (ICompatVisualAssetResolver)DefaultVisualAssets; }
        }

        /// <summary>
        /// Plugs an external resolver (such as PR12 CompatApi.VisualAssets) into PR16.
        /// Pass null to restore the lightweight default local registry.
        /// </summary>
        public static void SetVisualAssetResolver(ICompatVisualAssetResolver resolver)
        {
            customVisualAssetResolver = resolver;
        }

        /// <summary>Registers a local persistent visual prefab/asset under a PR12-style stable key.</summary>
        public static bool RegisterPersistentVisualAsset(string key, object asset)
        {
            return DefaultVisualAssets.Register(key, asset);
        }

        public static bool TryResolvePersistentVisualAsset(string key, out object asset)
        {
            return ActiveVisualAssetResolver.TryResolve(key, out asset);
        }

        public static bool TryGetPersistentVisualAssetKey(object asset, out string key)
        {
            return ActiveVisualAssetResolver.TryGetKey(asset, out key);
        }
    }

    /// <summary>
    /// Pure visual state for one persistent character-attached visual (e.g., aura).
    /// Carries no gameplay buff, stat modifier, item callback, or one-shot VFX trigger.
    /// </summary>
    public struct CompatPersistentVisualRecord
    {
        public byte Slot;
        public byte Flags;
        public uint InstanceId;
        public float OffsetX;
        public float OffsetY;
        public float OffsetZ;
        public float ScaleX;
        public float ScaleY;
        public float ScaleZ;
        public byte ColorR;
        public byte ColorG;
        public byte ColorB;
        public byte ColorA;
        public short SortingOrder;
        public string AssetKey;
    }

    /// <summary>
    /// Wire codec for PR16 persistent attached visuals (Attach / Detach / Reconnect Snapshot).
    /// </summary>
    internal static class CompatPersistentVisualWire
    {
        // 最终定号（PR16 持续附着角色外观）：锁定 0x3E，避开 0x38–0x3A 与作废号 0xC5。
        internal const byte Message = 0x3E;

        internal const uint PacketMagic = 0x4D475445u; // "ETGM" LE (matches WireProtocol.Magic)

        internal const byte KindAttach = 1;
        internal const byte KindDetach = 2;
        internal const byte KindSnapshot = 3; // legacy, always a complete replacement
        internal const byte KindSnapshotPage = 4;
        internal const byte KindOwnerPage = 5; // only the bound sender's slot
        internal const byte KindBoundPage = 6; // host envelope + peer cut origins

        internal static bool HostSnapshot(byte kind)
        {
            return kind == KindSnapshot || kind == KindSnapshotPage || kind == KindBoundPage;
        }

        internal const byte FlagVisible = 0x01;
        internal const byte FlagFlipX = 0x02;
        internal const byte FlagFlipY = 0x04;
        internal const byte FlagAttachToBody = 0x08;
        internal const byte KnownFlagsMask = 0x0F;

        internal const byte MaxSlot = 3;
        internal const int MaxEntriesPerSlot = 16;
        internal const int MaxSnapshotEntries = (MaxSlot + 1) * MaxEntriesPerSlot;
        private const int LegacySnapshotLimit = 32;

        internal const int HeaderSize = 12;
        internal const int DetachPacketSize = 16;
        internal const int SnapshotHeaderSize = 16;
        internal const int EntryFixedSize = 38;
        // [8] batch, [12..15] rows/index/pages/total, [16..31] four source cutoffs.
        internal const int PageHeaderSize = SnapshotHeaderSize + (MaxSlot + 1) * 4;
        // A nonzero peer cutoff, including a final Detach, carries the binding
        // that produced it. Slot 0 already has a binding in the floor envelope.
        internal const int BoundPageHeaderSize = PageHeaderSize + MaxSlot * 4;
        private const int RowsPerWorstPage = (WireProtocol.MaxInnerPayload - BoundPageHeaderSize)
            / (EntryFixedSize + CompatPersistentVisualAssetRegistry.MaxKeyBytes);
        internal const int MaxPages = (MaxSnapshotEntries + RowsPerWorstPage - 1) / RowsPerWorstPage;

        internal const float MaxOffsetAbs = 64f;
        internal const float MinScale = 0.01f;
        internal const float MaxScaleAbs = 32f;

        internal static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        internal static bool IsValidTransform(float ox, float oy, float oz, float sx, float sy, float sz)
        {
            if (!IsFinite(ox) || !IsFinite(oy) || !IsFinite(oz)) return false;
            if (!IsFinite(sx) || !IsFinite(sy) || !IsFinite(sz)) return false;
            if (Math.Abs(ox) > MaxOffsetAbs || Math.Abs(oy) > MaxOffsetAbs || Math.Abs(oz) > MaxOffsetAbs) return false;
            if (sx < MinScale || sy < MinScale || sz < MinScale) return false;
            if (sx > MaxScaleAbs || sy > MaxScaleAbs || sz > MaxScaleAbs) return false;
            return true;
        }

        internal static bool IsValidRecord(ref CompatPersistentVisualRecord record)
        {
            if (record.Slot > MaxSlot) return false;
            if (record.InstanceId == 0u) return false;
            if ((record.Flags & ~KnownFlagsMask) != 0) return false;
            if (!CompatPersistentVisualAssetRegistry.IsValidStableKey(record.AssetKey)) return false;
            return IsValidTransform(record.OffsetX, record.OffsetY, record.OffsetZ,
                record.ScaleX, record.ScaleY, record.ScaleZ);
        }

        internal static byte[] EncodeAttach(ref CompatPersistentVisualRecord record, uint sequence, byte revision)
        {
            if (!IsValidRecord(ref record)) return null;
            int keyLen = record.AssetKey.Length;
            byte[] packet = new byte[HeaderSize + EntryFixedSize + keyLen];
            WriteHeader(packet, record.Slot, revision, KindAttach, sequence);
            WriteEntry(packet, HeaderSize, ref record);
            return packet;
        }

        internal static byte[] EncodeDetach(byte slot, uint instanceId, uint sequence, byte revision)
        {
            if (slot > MaxSlot || instanceId == 0u) return null;
            byte[] packet = new byte[DetachPacketSize];
            WriteHeader(packet, slot, revision, KindDetach, sequence);
            WriteUInt32(packet, 12, instanceId);
            return packet;
        }

        internal static byte[] EncodeSnapshot(IList<CompatPersistentVisualRecord> records, uint sequence, byte revision)
        {
            int count = records == null ? 0 : records.Count;
            if (count > LegacySnapshotLimit) return null;
            int total = SnapshotHeaderSize;
            for (int i = 0; i < count; ++i)
            {
                CompatPersistentVisualRecord rec = records[i];
                if (!IsValidRecord(ref rec)) return null;
                total += EntryFixedSize + rec.AssetKey.Length;
                if (total > WireProtocol.MaxInnerPayload) return null;
            }
            byte[] packet = new byte[total];
            WriteHeader(packet, 0, revision, KindSnapshot, sequence);
            packet[12] = (byte)count;
            packet[13] = 0;
            packet[14] = 0;
            packet[15] = 0;
            int offset = SnapshotHeaderSize;
            for (int i = 0; i < count; ++i)
            {
                CompatPersistentVisualRecord rec = records[i];
                offset += WriteEntry(packet, offset, ref rec);
            }
            return packet;
        }

        // The caller owns the exact-size buffers until all synchronous sends finish.
        internal static int EncodePages(List<CompatPersistentVisualRecord> records, byte source, uint[] cuts,
            uint sequence, byte revision, byte[][] pages, uint[] origins = null)
        {
            bool bound = false;
            if (source == 0 && origins != null)
                for (int s = 1; s <= MaxSlot; s++)
                    if (cuts[s] != 0)
                    {
                        if (origins[s] == 0) return 0;
                        bound = true;
                    }
            byte kind = source != 0 ? KindOwnerPage : bound ? KindBoundPage : KindSnapshotPage;
            int header = bound ? BoundPageHeaderSize : PageHeaderSize;
            int index = 0, page = 0;
            do
            {
                int first = index, size = header;
                while (index < records.Count)
                {
                    int bytes = EntryFixedSize + records[index].AssetKey.Length;
                    if (size + bytes > WireProtocol.MaxInnerPayload) break;
                    size += bytes;
                    index++;
                }
                byte[] packet = pages[page];
                if (packet == null || packet.Length != size) pages[page] = packet = new byte[size];
                WriteHeader(packet, source, revision, kind, sequence);
                packet[12] = (byte)(index - first);
                packet[13] = (byte)page++;
                packet[15] = (byte)records.Count;
                for (int s = 0; s <= MaxSlot; s++)
                    WriteUInt32(packet, SnapshotHeaderSize + 4 * s, source == 0 || s == source ? cuts[s] : 0u);
                if (bound)
                    for (int s = 1; s <= MaxSlot; s++)
                        WriteUInt32(packet, PageHeaderSize + 4 * (s - 1), cuts[s] == 0 ? 0u : origins[s]);
                int offset = header;
                for (int i = first; i < index; i++)
                {
                    CompatPersistentVisualRecord record = records[i];
                    offset += WriteEntry(packet, offset, ref record);
                }
            } while (index < records.Count);
            for (int i = 0; i < page; i++) pages[i][14] = (byte)page;
            return page;
        }

        /// <summary>Zero-allocation structural and bounds validation for inbound packets.</summary>
        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int start, int packetLength, byte revision)
        {
            if (packet == null || packetLength < HeaderSize || packetLength > WireProtocol.MaxInnerPayload
                || start < 0 || start > packet.Length - packetLength) return false;
            if (ReadUInt32(packet, start) != PacketMagic) return false;
            if (packet[start + 4] != Message) return false;
            if (packet[start + 5] > MaxSlot) return false;
            if (packet[start + 6] != revision) return false;
            byte kind = packet[start + 7];
            if (kind == KindDetach)
            {
                if (packetLength != DetachPacketSize) return false;
                return ReadUInt32(packet, start + 12) != 0u;
            }
            if (kind == KindAttach)
            {
                int next;
                if (!ValidateEntryBytesRange(packet, start, packetLength, HeaderSize, out next)) return false;
                if (next != packetLength) return false;
                return packet[start + HeaderSize] == packet[start + 5];
            }
            bool owner = kind == KindOwnerPage;
            if (!HostSnapshot(kind) && !owner) return false;
            int offset = kind == KindSnapshot ? SnapshotHeaderSize : kind == KindBoundPage ? BoundPageHeaderSize : PageHeaderSize;
            byte source = packet[start + 5];
            if (packetLength < offset || owner != (source != 0) || ReadUInt32(packet, start + 8) == 0u) return false;
            int count = packet[start + 12], page = packet[start + 13], pages = packet[start + 14], total = packet[start + 15];
            if (kind == KindSnapshot)
            {
                if (page != 0 || pages != 0 || total != 0 || count > LegacySnapshotLimit) return false;
            }
            else
            {
                if (pages > MaxPages || page >= pages || total > (owner ? MaxEntriesPerSlot : MaxSnapshotEntries)
                    || count + pages - 1 > total || (pages == 1 && total != count) || (pages > 1 && count == 0)) return false;
                if (owner)
                    for (int s = 0; s <= MaxSlot; s++)
                        if ((s == source) != (ReadUInt32(packet, start + SnapshotHeaderSize + 4 * s) != 0u)) return false;
                if (kind == KindBoundPage)
                    for (int s = 1; s <= MaxSlot; s++)
                        if ((ReadUInt32(packet, start + SnapshotHeaderSize + 4 * s) != 0u)
                            != (ReadUInt32(packet, start + PageHeaderSize + 4 * (s - 1)) != 0u)) return false;
            }
            for (int i = 0; i < count; ++i)
            {
                int next;
                if (!ValidateEntryBytesRange(packet, start, packetLength, offset, out next)) return false;
                byte slot = packet[start + offset];
                if (owner && slot != source) return false;
                if (kind != KindSnapshot && ReadUInt32(packet, start + SnapshotHeaderSize + 4 * slot) == 0u) return false;
                offset = next;
            }
            return offset == packetLength;
        }

        internal static bool TryReadAttach(byte[] packet, out uint sequence, out CompatPersistentVisualRecord record)
        {
            sequence = 0u;
            record = new CompatPersistentVisualRecord();
            if (packet == null || packet.Length < HeaderSize + EntryFixedSize || packet[7] != KindAttach) return false;
            sequence = ReadUInt32(packet, 8);
            int next;
            return ReadEntry(packet, HeaderSize, out record, out next) && next == packet.Length;
        }

        internal static bool TryReadDetach(byte[] packet, out byte slot, out uint sequence, out uint instanceId)
        {
            slot = 0;
            sequence = 0u;
            instanceId = 0u;
            if (packet == null || packet.Length != DetachPacketSize || packet[7] != KindDetach) return false;
            slot = packet[5];
            sequence = ReadUInt32(packet, 8);
            instanceId = ReadUInt32(packet, 12);
            return instanceId != 0u;
        }

        internal static bool TryReadSnapshot(byte[] packet, List<CompatPersistentVisualRecord> dst, out uint sequence)
        {
            sequence = 0u;
            if (dst == null || packet == null || packet.Length < SnapshotHeaderSize || packet[7] != KindSnapshot) return false;
            dst.Clear();
            sequence = ReadUInt32(packet, 8);
            int count = packet[12];
            if (count > LegacySnapshotLimit) return false;
            int offset = SnapshotHeaderSize;
            for (int i = 0; i < count; ++i)
            {
                CompatPersistentVisualRecord rec;
                int next;
                if (!ReadEntry(packet, offset, out rec, out next)) { dst.Clear(); return false; }
                dst.Add(rec);
                offset = next;
            }
            return offset == packet.Length;
        }

        private static bool ValidateEntryBytes(byte[] packet, int offset, out int nextOffset)
        {
            return ValidateEntryBytesRange(packet, 0, packet.Length, offset, out nextOffset);
        }

        private static bool ValidateEntryBytesRange(byte[] packet, int start, int packetLength, int offset, out int nextOffset)
        {
            nextOffset = offset;
            if (offset < 0 || offset > packetLength - EntryFixedSize) return false;
            byte slot = packet[start + offset];
            byte flags = packet[start + offset + 1];
            byte keyLen = packet[start + offset + 2];
            byte reserved = packet[start + offset + 3];
            if (slot > MaxSlot || (flags & ~KnownFlagsMask) != 0 || reserved != 0) return false;
            if (keyLen < CompatPersistentVisualAssetRegistry.MinKeyBytes || keyLen > CompatPersistentVisualAssetRegistry.MaxKeyBytes) return false;
            if (offset + EntryFixedSize + keyLen > packetLength) return false;
            uint instanceId = ReadUInt32(packet, start + offset + 4);
            if (instanceId == 0u) return false;
            float ox = BitConverter.ToSingle(packet, start + offset + 8);
            float oy = BitConverter.ToSingle(packet, start + offset + 12);
            float oz = BitConverter.ToSingle(packet, start + offset + 16);
            float sx = BitConverter.ToSingle(packet, start + offset + 20);
            float sy = BitConverter.ToSingle(packet, start + offset + 24);
            float sz = BitConverter.ToSingle(packet, start + offset + 28);
            if (!IsValidTransform(ox, oy, oz, sx, sy, sz)) return false;
            if (!CompatPersistentVisualAssetRegistry.IsValidStableKeyBytes(packet, start + offset + EntryFixedSize, keyLen)) return false;
            nextOffset = offset + EntryFixedSize + keyLen;
            return true;
        }

        private static int WriteEntry(byte[] packet, int offset, ref CompatPersistentVisualRecord record)
        {
            int keyLen = record.AssetKey.Length;
            packet[offset] = record.Slot;
            packet[offset + 1] = record.Flags;
            packet[offset + 2] = (byte)keyLen;
            packet[offset + 3] = 0;
            WriteUInt32(packet, offset + 4, record.InstanceId);
            WriteSingle(packet, offset + 8, record.OffsetX);
            WriteSingle(packet, offset + 12, record.OffsetY);
            WriteSingle(packet, offset + 16, record.OffsetZ);
            WriteSingle(packet, offset + 20, record.ScaleX);
            WriteSingle(packet, offset + 24, record.ScaleY);
            WriteSingle(packet, offset + 28, record.ScaleZ);
            packet[offset + 32] = record.ColorR;
            packet[offset + 33] = record.ColorG;
            packet[offset + 34] = record.ColorB;
            packet[offset + 35] = record.ColorA;
            packet[offset + 36] = (byte)(record.SortingOrder & 0xFF);
            packet[offset + 37] = (byte)((record.SortingOrder >> 8) & 0xFF);
            for (int i = 0; i < keyLen; ++i)
                packet[offset + EntryFixedSize + i] = (byte)record.AssetKey[i];
            return EntryFixedSize + keyLen;
        }

        private static bool ReadEntry(byte[] packet, int offset, out CompatPersistentVisualRecord record, out int nextOffset)
        {
            record = new CompatPersistentVisualRecord();
            if (!ValidateEntryBytes(packet, offset, out nextOffset)) return false;
            record = ReadValidatedEntry(packet, offset, null);
            return true;
        }

        internal static CompatPersistentVisualRecord ReadValidatedEntry(byte[] packet, int offset, string cachedKey)
        {
            CompatPersistentVisualRecord record = new CompatPersistentVisualRecord();
            byte keyLen = packet[offset + 2];
            record.Slot = packet[offset];
            record.Flags = packet[offset + 1];
            record.InstanceId = ReadUInt32(packet, offset + 4);
            record.OffsetX = BitConverter.ToSingle(packet, offset + 8);
            record.OffsetY = BitConverter.ToSingle(packet, offset + 12);
            record.OffsetZ = BitConverter.ToSingle(packet, offset + 16);
            record.ScaleX = BitConverter.ToSingle(packet, offset + 20);
            record.ScaleY = BitConverter.ToSingle(packet, offset + 24);
            record.ScaleZ = BitConverter.ToSingle(packet, offset + 28);
            record.ColorR = packet[offset + 32];
            record.ColorG = packet[offset + 33];
            record.ColorB = packet[offset + 34];
            record.ColorA = packet[offset + 35];
            record.SortingOrder = (short)(packet[offset + 36] | (packet[offset + 37] << 8));
            if (cachedKey != null && cachedKey.Length == keyLen)
            {
                int i = 0;
                while (i < keyLen && cachedKey[i] == packet[offset + EntryFixedSize + i]) i++;
                if (i == keyLen) record.AssetKey = cachedKey;
            }
            if (record.AssetKey == null) record.AssetKey = Encoding.ASCII.GetString(packet, offset + EntryFixedSize, keyLen);
            return record;
        }

        private static void WriteHeader(byte[] packet, byte slot, byte revision, byte kind, uint sequence)
        {
            WriteUInt32(packet, 0, PacketMagic);
            packet[4] = Message;
            packet[5] = slot;
            packet[6] = revision;
            packet[7] = kind;
            WriteUInt32(packet, 8, sequence);
        }

        private static void WriteUInt32(byte[] packet, int offset, uint value)
        {
            packet[offset] = (byte)(value & 0xFFu);
            packet[offset + 1] = (byte)((value >> 8) & 0xFFu);
            packet[offset + 2] = (byte)((value >> 16) & 0xFFu);
            packet[offset + 3] = (byte)((value >> 24) & 0xFFu);
        }

        private static uint ReadUInt32(byte[] packet, int offset)
        {
            return (uint)packet[offset]
                | ((uint)packet[offset + 1] << 8)
                | ((uint)packet[offset + 2] << 16)
                | ((uint)packet[offset + 3] << 24);
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct CompatPersistentVisualBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] internal float Value;
            [System.Runtime.InteropServices.FieldOffset(0)] internal byte B0;
            [System.Runtime.InteropServices.FieldOffset(1)] internal byte B1;
            [System.Runtime.InteropServices.FieldOffset(2)] internal byte B2;
            [System.Runtime.InteropServices.FieldOffset(3)] internal byte B3;
        }

        private static void WriteSingle(byte[] packet, int offset, float value)
        {
            CompatPersistentVisualBytes bytes = new CompatPersistentVisualBytes();
            bytes.Value = value;
            packet[offset] = bytes.B0;
            packet[offset + 1] = bytes.B1;
            packet[offset + 2] = bytes.B2;
            packet[offset + 3] = bytes.B3;
        }
    }

    /// <summary>
    /// Pure-visual host adapter for attaching and destroying persistent character visuals.
    /// Implementations must NEVER execute buffs, stat modifiers, item callbacks, or one-shot VFX.
    /// </summary>
    public interface ICompatPersistentVisualHost
    {
        bool AttachOrUpdateVisual(byte slot, uint instanceId, object localAsset, ref CompatPersistentVisualRecord record);
        void DetachVisual(byte slot, uint instanceId);
        void ClearSlotVisuals(byte slot);
        void ClearAllVisuals();
    }

    // The network adapter tracks the identity that produced each cutoff separately
    // from the current roster. Never relabel cached state with a later occupant.
    internal interface ICompatPersistentVisualOrigins
    {
        uint[] Bindings { get; }
        bool Current(int slot, uint binding);
        uint LegacyBinding(int slot);
        void Adopt(int slot, uint binding);
    }

    /// <summary>
    /// Authoritative + receiver state machine for PR16 persistent attached character visuals.
    /// Handles Attach (idempotent update), Detach, reconnect full snapshots (active-only),
    /// slot/floor cleanup, local key resolution, and replay reentrancy guard.
    /// </summary>
    public sealed class CompatPersistentVisualController
    {
        private readonly ICompatVisualAssetResolver resolver;
        private readonly ICompatPersistentVisualHost host;
        private readonly ICompatPersistentVisualOrigins origins;
        private const int Slots = CompatPersistentVisualWire.MaxSlot + 1;
        private const int Capacity = CompatPersistentVisualWire.MaxSnapshotEntries;
        private Dictionary<ulong, CompatPersistentVisualRecord> activeByKey = new Dictionary<ulong, CompatPersistentVisualRecord>();
        private Dictionary<ulong, CompatPersistentVisualRecord> replacement = new Dictionary<ulong, CompatPersistentVisualRecord>();
        private readonly List<CompatPersistentVisualRecord> snapshotScratch = new List<CompatPersistentVisualRecord>(Capacity);
        private readonly List<ulong> keysScratch = new List<ulong>(Capacity);
        // A high observation is not a completed cut. In particular B:11 says nothing about A:10.
        private readonly uint[] slotSequences = new uint[Slots], covered = new uint[Slots];
        private readonly uint[] hostOnlyCuts = new uint[Slots];
        private readonly Dictionary<ulong, uint> versions = new Dictionary<ulong, uint>();
        // Legacy senders never supply cuts. Bound their detached-ID history per slot.
        private const int RemovedWindow = 128;
        private struct Removal { internal ulong key; internal uint sequence; }
        private readonly Removal[] removals = new Removal[Slots * RemovedWindow];
        private readonly int[] removalIndex = new int[Slots];
        private readonly uint[] removedThrough = new uint[Slots];

        private sealed class Incoming
        {
            internal uint sequence;
            internal int pages, mask, total, replaceSlots;
            internal byte receiver, kind;
            internal bool closed;
            internal readonly uint[] bindings = new uint[Slots];
            internal readonly uint[] cuts = new uint[Slots];
            internal readonly int[] counts = new int[Slots];
            internal readonly HashSet<ulong> seen = new HashSet<ulong>();
            internal readonly List<CompatPersistentVisualRecord> records = new List<CompatPersistentVisualRecord>(Capacity);
            internal void Discard()
            {
                closed = true;
                seen.Clear();
                records.Clear();
                Array.Clear(counts, 0, Slots);
            }
        }
        private readonly Incoming[] pending = new Incoming[Slots];
        private readonly uint[] pageBindings = new uint[Slots];
        private readonly object[] assets = new object[Capacity];
        private bool boundHost;
        internal bool PagedHost { get; private set; }
        internal bool HasSource(byte slot) { return slot < Slots && slotSequences[slot] != 0u; }

        private uint localSequence;
        private uint hostSnapshotSequence;
        private int replayDepth;
        private int replayGuardBlockedCount;

        public CompatPersistentVisualController(ICompatVisualAssetResolver resolver, ICompatPersistentVisualHost host)
        {
            this.resolver = resolver;
            this.host = host;
            origins = host as ICompatPersistentVisualOrigins;
        }

        public bool IsReplaying { get { return replayDepth > 0; } }
        public int ActiveCount { get { return activeByKey.Count; } }
        public int ReplayGuardBlockedCount { get { return replayGuardBlockedCount; } }

        private ICompatVisualAssetResolver EffectiveResolver
        {
            get { return resolver != null ? resolver : CompatApi.ActiveVisualAssetResolver; }
        }

        private static ulong MakeKey(byte slot, uint instanceId)
        {
            return ((ulong)slot << 32) | instanceId;
        }

        public bool TryGetActive(byte slot, uint instanceId, out CompatPersistentVisualRecord record)
        {
            return activeByKey.TryGetValue(MakeKey(slot, instanceId), out record);
        }

        private int CountForSlot(byte slot)
        {
            int count = 0;
            foreach (ulong k in activeByKey.Keys)
                if ((byte)(k >> 32) == slot) count++;
            return count;
        }

        /// <summary>
        /// Local player attaches or updates a persistent visual. Blocked during replay to prevent
        /// secondary forwarding loops. Validates local stable key registration before encoding.
        /// </summary>
        public bool TryLocalAttach(ref CompatPersistentVisualRecord record, byte revision, out byte[] packet)
        {
            packet = null;
            if (IsReplaying)
            {
                replayGuardBlockedCount++;
                return false;
            }
            if (!CompatPersistentVisualWire.IsValidRecord(ref record)) return false;
            object resolved;
            if (!EffectiveResolver.TryResolve(record.AssetKey, out resolved) || resolved == null) return false;

            ulong key = MakeKey(record.Slot, record.InstanceId);
            if (!activeByKey.ContainsKey(key) && CountForSlot(record.Slot) >= CompatPersistentVisualWire.MaxEntriesPerSlot)
                return false;

            uint seq = Next(ref localSequence);
            byte[] encoded = CompatPersistentVisualWire.EncodeAttach(ref record, seq, revision);
            if (encoded == null) return false;

            activeByKey[key] = record;
            slotSequences[record.Slot] = seq;
            packet = encoded;
            return true;
        }

        /// <summary>
        /// Local player detaches an active persistent visual. Blocked during replay.
        /// </summary>
        public bool TryLocalDetach(byte slot, uint instanceId, byte revision, out byte[] packet)
        {
            packet = null;
            if (IsReplaying)
            {
                replayGuardBlockedCount++;
                return false;
            }
            if (slot > CompatPersistentVisualWire.MaxSlot || instanceId == 0u) return false;
            ulong key = MakeKey(slot, instanceId);
            if (!activeByKey.ContainsKey(key)) return false;

            uint seq = Next(ref localSequence);
            byte[] encoded = CompatPersistentVisualWire.EncodeDetach(slot, instanceId, seq, revision);
            if (encoded == null) return false;

            activeByKey.Remove(key);
            slotSequences[slot] = seq;
            packet = encoded;
            return true;
        }

        /// <summary>
        /// Host validates and applies an uplink packet from a client slot.
        /// Rejects spoofed slots, client-forged snapshots, unregistered keys, and stale sequences.
        /// </summary>
        public bool HandleHostUplink(byte[] packet, byte expectedSlot, byte revision, out bool shouldRelay)
        {
            shouldRelay = false;
            if (IsReplaying || expectedSlot < 1 || expectedSlot >= Slots) return false;
            if (!CompatPersistentVisualWire.Valid(packet, revision) || packet[5] != expectedSlot) return false;
            // Only the owner's own records may be repaired upstream. Never relay a client page.
            if (packet[7] == CompatPersistentVisualWire.KindOwnerPage) return ApplySnapshot(packet, 0);
            shouldRelay = ApplyDelta(packet, 0);
            return shouldRelay;
        }

        public bool ApplyFromHost(byte[] packet, byte localSlot, byte revision)
        {
            if (IsReplaying || localSlot >= Slots || !CompatPersistentVisualWire.Valid(packet, revision)) return false;
            if (CompatPersistentVisualWire.HostSnapshot(packet[7]))
                return ApplySnapshot(packet, localSlot);
            return ApplyDelta(packet, localSlot);
        }

        private bool ApplyDelta(byte[] packet, byte localSlot)
        {
            byte slot = packet[5];
            if (slot == localSlot) return false;
            bool attach = packet[7] == CompatPersistentVisualWire.KindAttach;
            if (!attach && packet[7] != CompatPersistentVisualWire.KindDetach) return false;
            uint seq = BitConverter.ToUInt32(packet, 8);
            uint id = BitConverter.ToUInt32(packet, attach ? 16 : 12);
            ulong key = MakeKey(slot, id);
            uint prior;
            if (!Newer(seq, covered[slot]) || (versions.TryGetValue(key, out prior) && !Newer(seq, prior))) return false;
            CompatPersistentVisualRecord rec;
            bool active = activeByKey.TryGetValue(key, out rec);
            if (!active && !Newer(seq, removedThrough[slot])) return false;
            object asset = null;
            if (attach)
            {
                if (!active && CountForSlot(slot) >= CompatPersistentVisualWire.MaxEntriesPerSlot) return false;
                rec = CompatPersistentVisualWire.ReadValidatedEntry(packet, CompatPersistentVisualWire.HeaderSize, rec.AssetKey);
                uint binding = origins == null ? 0u : origins.Bindings[slot];
                if (!EffectiveResolver.TryResolve(rec.AssetKey, out asset) || asset == null) return false;
                // Do not capture the result of an old resolver under a replacement sender.
                if (origins != null && (binding != origins.Bindings[slot] || !origins.Current(slot, binding))) return false;
                activeByKey[key] = rec;
            }
            else
            {
                activeByKey.Remove(key);
                int i = slot * RemovedWindow + removalIndex[slot];
                removalIndex[slot] = (removalIndex[slot] + 1) % RemovedWindow;
                Removal old = removals[i];
                if (old.sequence != 0 && versions.TryGetValue(old.key, out prior) && prior == old.sequence)
                {
                    versions.Remove(old.key);
                    if (Newer(prior, removedThrough[slot])) removedThrough[slot] = prior;
                }
                removals[i] = new Removal { key = key, sequence = seq };
            }
            versions[key] = seq;
            if (Newer(seq, slotSequences[slot])) slotSequences[slot] = seq;
            if (host == null) return true;
            replayDepth++;
            try
            {
                if (attach) host.AttachOrUpdateVisual(slot, id, asset, ref rec);
                else host.DetachVisual(slot, id);
            }
            finally { replayDepth--; }
            return true;
        }

        // Never send a partial legacy replacement: it would delete every omitted visual.
        public byte[] BuildSnapshotPacket(byte revision)
        {
            CopyActiveRecords(snapshotScratch);
            byte[] encoded = CompatPersistentVisualWire.EncodeSnapshot(snapshotScratch, Next(ref hostSnapshotSequence), revision);
            snapshotScratch.Clear();
            return encoded;
        }

        internal int BuildSnapshotPages(byte revision, byte source, byte[][] pages, bool hostOnly = false)
        {
            if (source >= Slots || (source != 0 && !HasSource(source))) return 0;
            snapshotScratch.Clear();
            foreach (CompatPersistentVisualRecord rec in activeByKey.Values)
                if ((source == 0 && !hostOnly) || rec.Slot == source) snapshotScratch.Add(rec);
            // Project the cuts as well as the rows, including an empty final Detach.
            if (hostOnly) hostOnlyCuts[0] = slotSequences[0];
            int count = CompatPersistentVisualWire.EncodePages(snapshotScratch, source, hostOnly ? hostOnlyCuts : slotSequences,
                Next(ref hostSnapshotSequence), revision, pages, origins == null ? null : origins.Bindings);
            snapshotScratch.Clear();
            return count;
        }

        private static uint Next(ref uint value)
        {
            value = value == uint.MaxValue ? 1u : value + 1u;
            return value;
        }

        private static bool Newer(uint value, uint previous)
        {
            return value != 0u && (previous == 0u || unchecked((int)(value - previous)) > 0);
        }

        private bool OriginsCurrent(uint[] bindings)
        {
            for (int s = 0; s < Slots; s++)
                if (bindings[s] != 0 && !origins.Current(s, bindings[s])) return false;
            return true;
        }

        private bool ApplySnapshot(byte[] packet, byte localSlot)
        {
            byte source = packet[5], kind = packet[7];
            bool legacy = kind == CompatPersistentVisualWire.KindSnapshot;
            bool bound = kind == CompatPersistentVisualWire.KindBoundPage;
            if (legacy && PagedHost) return false;
            uint sequence = BitConverter.ToUInt32(packet, 8);
            int pages = legacy ? 1 : packet[14], total = legacy ? packet[12] : packet[15];
            // The floor envelope authenticates slot zero, not a kind-4 peer row.
            // Validate the entire old batch but publish only its host projection.
            bool unbound = origins != null && kind == CompatPersistentVisualWire.KindSnapshotPage;
            if (bound && origins == null) return false;
            if (origins != null)
            {
                Array.Clear(pageBindings, 0, Slots);
                pageBindings[source] = origins.Bindings[source];
                if (pageBindings[source] == 0) return false;
                // Even a page whose peer has since left proves the host speaks kind 6.
                // A delayed unbound peer batch must not supersede its bound repair.
                if (bound) boundHost = true;
                for (int s = 1; s < Slots; s++)
                {
                    if (bound)
                        pageBindings[s] = BitConverter.ToUInt32(packet, CompatPersistentVisualWire.PageHeaderSize + 4 * (s - 1));
                    else if (unbound && boundHost && BitConverter.ToUInt32(packet, 16 + 4 * s) != 0) return false;
                }
                if (!OriginsCurrent(pageBindings)) return false;
            }
            Incoming batch = pending[source];
            if (batch == null) pending[source] = batch = new Incoming();
            bool first = sequence != batch.sequence;
            if (first)
            {
                if (!Newer(sequence, batch.sequence)) return false;
                batch.Discard();
                batch.sequence = sequence;
                batch.closed = false;
                batch.mask = 0;
                batch.pages = pages;
                batch.total = total;
                batch.receiver = localSlot;
                batch.kind = kind;
                batch.replaceSlots = (source != 0 || unbound ? 1 << source : (1 << Slots) - 1) & ~(1 << localSlot);
                Array.Copy(pageBindings, batch.bindings, Slots);
            }
            if (batch.closed || batch.kind != kind || batch.pages != pages || batch.total != total || batch.receiver != localSlot) return false;
            for (int s = 0; s < Slots; s++)
            {
                // A legacy snapshot has no authority to undo an observed delta.
                uint cut = legacy ? 0u : BitConverter.ToUInt32(packet, 16 + 4 * s);
                if (!first && (batch.cuts[s] != cut || batch.bindings[s] != pageBindings[s])) return false;
                batch.cuts[s] = cut;
            }
            int bit = 1 << packet[13];
            if ((batch.mask & bit) != 0 || batch.seen.Count + packet[12] > total) return false;
            int offset = legacy ? CompatPersistentVisualWire.SnapshotHeaderSize
                : bound ? CompatPersistentVisualWire.BoundPageHeaderSize : CompatPersistentVisualWire.PageHeaderSize;
            for (int i = 0; i < packet[12]; i++)
            {
                byte slot = packet[offset];
                ulong key = MakeKey(slot, BitConverter.ToUInt32(packet, offset + 4));
                if (!batch.seen.Add(key) || ++batch.counts[slot] > CompatPersistentVisualWire.MaxEntriesPerSlot)
                {
                    batch.Discard();
                    return false;
                }
                // Legacy full snapshots have no peer cut or binding. A retired
                // slot can never safely be restored from this format. Still
                // count skipped rows, just as for the receiver's own visuals.
                if (legacy && origins != null && slot != 0 && slot != localSlot && batch.counts[slot] == 1)
                    batch.bindings[slot] = origins.LegacyBinding(slot);
                if ((batch.replaceSlots & (1 << slot)) != 0 && (!legacy || origins == null || batch.bindings[slot] != 0))
                {
                    CompatPersistentVisualRecord prior;
                    activeByKey.TryGetValue(key, out prior);
                    batch.records.Add(CompatPersistentVisualWire.ReadValidatedEntry(packet, offset, prior.AssetKey));
                }
                offset += CompatPersistentVisualWire.EntryFixedSize + packet[offset + 2];
            }
            batch.mask |= bit;
            if (batch.mask != (1 << pages) - 1) return true;
            replayDepth++;
            try
            {
                if (batch.seen.Count != total || !PublishSnapshot(batch, source)) return false;
                if (source == 0 && !legacy && !batch.closed) PagedHost = true;
                return true;
            }
            finally
            {
                replayDepth--;
                batch.Discard();
                replacement.Clear();
                keysScratch.Clear();
                Array.Clear(assets, 0, assets.Length);
            }
        }

        private bool PublishSnapshot(Incoming batch, byte source)
        {
            int changed = 0;
            for (int s = 0; s < Slots; s++)
            {
                if ((batch.replaceSlots & (1 << s)) == 0) continue;
                if (batch.bindings[s] != 0 && batch.bindings[s] != origins.Bindings[s])
                {
                    changed |= 1 << s;
                    continue; // A different incarnation starts its own sequence space.
                }
                // Do not restore an instance from a cut older than an evicted removal.
                uint cut = batch.cuts[s];
                if ((cut != covered[s] && !Newer(cut, covered[s]))
                    || (cut != removedThrough[s] && !Newer(cut, removedThrough[s]))) return false;
            }

            // Preserve local/unrelated slots and newer changes first. A full slot may replace
            // all 16 keys; testing against the previous set would drop every replacement.
            Array.Clear(batch.counts, 0, Slots);
            uint version;
            foreach (var pair in activeByKey)
            {
                byte slot = pair.Value.Slot;
                if ((batch.replaceSlots & (1 << slot)) == 0
                    || ((changed & (1 << slot)) == 0 && versions.TryGetValue(pair.Key, out version) && Newer(version, batch.cuts[slot])))
                {
                    replacement.Add(pair.Key, pair.Value);
                    batch.counts[slot]++;
                }
            }
            for (int i = 0; i < batch.records.Count; i++)
            {
                CompatPersistentVisualRecord rec = batch.records[i];
                ulong key = MakeKey(rec.Slot, rec.InstanceId);
                // Includes removals newer than this cut, even if no active record exists.
                if ((changed & (1 << rec.Slot)) == 0 && versions.TryGetValue(key, out version)
                    && Newer(version, batch.cuts[rec.Slot])) continue;
                object asset;
                if (!EffectiveResolver.TryResolve(rec.AssetKey, out asset) || asset == null)
                {
                    if (source != 0) return false;
                    continue;
                }
                if (batch.closed || ++batch.counts[rec.Slot] > CompatPersistentVisualWire.MaxEntriesPerSlot) return false;
                replacement.Add(key, rec);
                assets[i] = asset;
            }
            // Asset resolvers can run mod callbacks. Recheck the entire roster
            // after the last one, before changing any record, history or cutoff.
            if (batch.closed || (origins != null && !OriginsCurrent(batch.bindings))) return false;
            foreach (var pair in versions)
            {
                byte slot = (byte)(pair.Key >> 32);
                if ((batch.replaceSlots & (1 << slot)) != 0
                    && ((changed & (1 << slot)) != 0 || !Newer(pair.Value, batch.cuts[slot])))
                    keysScratch.Add(pair.Key);
            }
            for (int i = 0; i < keysScratch.Count; i++) versions.Remove(keysScratch[i]);
            keysScratch.Clear();
            for (int s = 0; s < Slots; s++)
            {
                if ((batch.replaceSlots & (1 << s)) == 0) continue;
                if ((changed & (1 << s)) != 0)
                {
                    ResetHistory(s);
                    origins.Adopt(s, batch.bindings[s]);
                }
                covered[s] = batch.cuts[s];
                if (Newer(covered[s], slotSequences[s])) slotSequences[s] = covered[s];
            }
            // Publish before the first presentation callback, never one page at a time.
            var old = activeByKey;
            activeByKey = replacement;
            replacement = old;
            if (host == null) return true;
            // A replacement player may restart at the same instance ID.
            foreach (ulong key in old.Keys)
                if ((changed & (1 << (int)(key >> 32))) != 0 || !activeByKey.ContainsKey(key)) keysScratch.Add(key);
            for (int i = 0; i < keysScratch.Count; i++)
                host.DetachVisual((byte)(keysScratch[i] >> 32), (uint)keysScratch[i]);
            for (int i = 0; i < batch.records.Count; i++)
            {
                if (assets[i] == null) continue;
                CompatPersistentVisualRecord rec = batch.records[i];
                host.AttachOrUpdateVisual(rec.Slot, rec.InstanceId, assets[i], ref rec);
            }
            return true;
        }

        public void CopyActiveRecords(List<CompatPersistentVisualRecord> destination)
        {
            if (destination == null) return;
            destination.Clear();
            foreach (CompatPersistentVisualRecord rec in activeByKey.Values)
                destination.Add(rec);
        }

        private void ResetHistory(int slot)
        {
            slotSequences[slot] = covered[slot] = removedThrough[slot] = 0u;
            removalIndex[slot] = 0;
            Array.Clear(removals, slot * RemovedWindow, RemovedWindow);
        }

        public void ClearSlot(byte slot)
        {
            if (slot > CompatPersistentVisualWire.MaxSlot) return;
            ResetHistory(slot);
            if (pending[0] != null) pending[0].Discard();
            if (slot != 0 && pending[slot] != null) pending[slot].Discard();
            pending[slot] = null;
            if (slot == 0) PagedHost = boundHost = false;
            keysScratch.Clear();
            foreach (ulong k in versions.Keys)
                if ((byte)(k >> 32) == slot) keysScratch.Add(k);
            for (int i = 0; i < keysScratch.Count; ++i) versions.Remove(keysScratch[i]);
            keysScratch.Clear();
            foreach (ulong k in activeByKey.Keys)
                if ((byte)(k >> 32) == slot) keysScratch.Add(k);
            for (int i = 0; i < keysScratch.Count; ++i)
                activeByKey.Remove(keysScratch[i]);
            keysScratch.Clear();

            if (host != null)
            {
                replayDepth++;
                try
                {
                    host.ClearSlotVisuals(slot);
                }
                finally
                {
                    replayDepth--;
                }
            }
        }

        public void ClearAll()
        {
            activeByKey.Clear();
            Array.Clear(slotSequences, 0, slotSequences.Length);
            keysScratch.Clear();
            snapshotScratch.Clear();
            versions.Clear();
            Array.Clear(covered, 0, Slots);
            Array.Clear(removals, 0, removals.Length);
            Array.Clear(removedThrough, 0, Slots);
            Array.Clear(removalIndex, 0, Slots);
            for (int s = 0; s < Slots; s++)
                if (pending[s] != null) pending[s].Discard();
            Array.Clear(pending, 0, Slots);
            PagedHost = boundHost = false;

            if (host != null)
            {
                replayDepth++;
                try
                {
                    host.ClearAllVisuals();
                }
                finally
                {
                    replayDepth--;
                }
            }
        }
    }
}
