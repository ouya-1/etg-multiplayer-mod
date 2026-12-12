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
        internal const byte KindSnapshot = 3;

        internal const byte FlagVisible = 0x01;
        internal const byte FlagFlipX = 0x02;
        internal const byte FlagFlipY = 0x04;
        internal const byte FlagAttachToBody = 0x08;
        internal const byte KnownFlagsMask = 0x0F;

        internal const byte MaxSlot = 3;
        internal const int MaxEntriesPerSlot = 16;
        internal const int MaxSnapshotEntries = 32;

        internal const int HeaderSize = 12;
        internal const int DetachPacketSize = 16;
        internal const int SnapshotHeaderSize = 16;
        internal const int EntryFixedSize = 38;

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
            if (count > MaxSnapshotEntries) return null;
            int total = SnapshotHeaderSize;
            for (int i = 0; i < count; ++i)
            {
                CompatPersistentVisualRecord rec = records[i];
                if (!IsValidRecord(ref rec)) return null;
                total += EntryFixedSize + rec.AssetKey.Length;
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

        /// <summary>Zero-allocation structural and bounds validation for inbound packets.</summary>
        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int start, int packetLength, byte revision)
        {
            if (packet == null || packetLength < HeaderSize) return false;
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
            if (kind == KindSnapshot)
            {
                if (packetLength < SnapshotHeaderSize) return false;
                if (packet[start + 5] != 0) return false;
                if (packet[start + 13] != 0 || packet[start + 14] != 0 || packet[start + 15] != 0) return false;
                int count = packet[start + 12];
                if (count > MaxSnapshotEntries) return false;
                int offset = SnapshotHeaderSize;
                for (int i = 0; i < count; ++i)
                {
                    int next;
                    if (!ValidateEntryBytesRange(packet, start, packetLength, offset, out next)) return false;
                    offset = next;
                }
                return offset == packetLength;
            }
            return false;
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
            if (count > MaxSnapshotEntries) return false;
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
            nextOffset = offset;
            if (!ValidateEntryBytes(packet, offset, out nextOffset)) return false;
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
            record.AssetKey = Encoding.ASCII.GetString(packet, offset + EntryFixedSize, keyLen);
            return true;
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

    /// <summary>
    /// Authoritative + receiver state machine for PR16 persistent attached character visuals.
    /// Handles Attach (idempotent update), Detach, reconnect full snapshots (active-only),
    /// slot/floor cleanup, local key resolution, and replay reentrancy guard.
    /// </summary>
    public sealed class CompatPersistentVisualController
    {
        private readonly ICompatVisualAssetResolver resolver;
        private readonly ICompatPersistentVisualHost host;
        private readonly Dictionary<ulong, CompatPersistentVisualRecord> activeByKey = new Dictionary<ulong, CompatPersistentVisualRecord>();
        private readonly uint[] slotSequences = new uint[CompatPersistentVisualWire.MaxSlot + 1];
        private readonly List<CompatPersistentVisualRecord> snapshotScratch = new List<CompatPersistentVisualRecord>();
        private readonly List<ulong> keysScratch = new List<ulong>();
        private readonly HashSet<ulong> snapshotSeenScratch = new HashSet<ulong>();

        private uint localSequence;
        private uint hostSnapshotSequence;
        private int replayDepth;
        private int replayGuardBlockedCount;

        public CompatPersistentVisualController(ICompatVisualAssetResolver resolver, ICompatPersistentVisualHost host)
        {
            this.resolver = resolver;
            this.host = host;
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

            uint seq = ++localSequence;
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

            uint seq = ++localSequence;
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
            if (expectedSlot < 1 || expectedSlot > CompatPersistentVisualWire.MaxSlot) return false;
            if (!CompatPersistentVisualWire.Valid(packet, revision)) return false;
            byte kind = packet[7];
            // Clients may never forge a Snapshot uplink.
            if (kind == CompatPersistentVisualWire.KindSnapshot) return false;
            if (packet[5] != expectedSlot) return false;

            if (kind == CompatPersistentVisualWire.KindAttach)
            {
                uint seq;
                CompatPersistentVisualRecord rec;
                if (!CompatPersistentVisualWire.TryReadAttach(packet, out seq, out rec)) return false;
                if (rec.Slot != expectedSlot) return false;
                if (!ApplyRemoteAttach(ref rec, seq, 0)) return false;
                shouldRelay = true;
                return true;
            }
            if (kind == CompatPersistentVisualWire.KindDetach)
            {
                byte slot;
                uint seq;
                uint instanceId;
                if (!CompatPersistentVisualWire.TryReadDetach(packet, out slot, out seq, out instanceId)) return false;
                if (slot != expectedSlot) return false;
                if (!ApplyRemoteDetach(slot, instanceId, seq, 0)) return false;
                shouldRelay = true;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Client receives an Attach, Detach, or Snapshot packet from the host.
        /// </summary>
        public bool ApplyFromHost(byte[] packet, byte localSlot, byte revision)
        {
            if (localSlot > CompatPersistentVisualWire.MaxSlot) return false;
            if (!CompatPersistentVisualWire.Valid(packet, revision)) return false;
            byte kind = packet[7];
            if (kind == CompatPersistentVisualWire.KindAttach)
            {
                uint seq;
                CompatPersistentVisualRecord rec;
                if (!CompatPersistentVisualWire.TryReadAttach(packet, out seq, out rec)) return false;
                return ApplyRemoteAttach(ref rec, seq, localSlot);
            }
            if (kind == CompatPersistentVisualWire.KindDetach)
            {
                byte slot;
                uint seq;
                uint instanceId;
                if (!CompatPersistentVisualWire.TryReadDetach(packet, out slot, out seq, out instanceId)) return false;
                return ApplyRemoteDetach(slot, instanceId, seq, localSlot);
            }
            if (kind == CompatPersistentVisualWire.KindSnapshot)
            {
                return ApplySnapshot(packet, localSlot);
            }
            return false;
        }

        /// <summary>
        /// Host builds a full reconnect/late-join snapshot containing ONLY currently active visuals.
        /// Detached visuals are not in activeByKey and are therefore never restored.
        /// </summary>
        public byte[] BuildSnapshotPacket(byte revision)
        {
            snapshotScratch.Clear();
            foreach (KeyValuePair<ulong, CompatPersistentVisualRecord> pair in activeByKey)
            {
                if (snapshotScratch.Count >= CompatPersistentVisualWire.MaxSnapshotEntries) break;
                snapshotScratch.Add(pair.Value);
            }
            uint seq = ++hostSnapshotSequence;
            byte[] encoded = CompatPersistentVisualWire.EncodeSnapshot(snapshotScratch, seq, revision);
            snapshotScratch.Clear();
            return encoded;
        }

        private bool ApplyRemoteAttach(ref CompatPersistentVisualRecord rec, uint seq, byte localSlot)
        {
            if (rec.Slot == localSlot) return false;
            if (!IsSequenceNewer(rec.Slot, seq)) return false;

            object resolved;
            if (!EffectiveResolver.TryResolve(rec.AssetKey, out resolved) || resolved == null) return false;

            ulong key = MakeKey(rec.Slot, rec.InstanceId);
            if (!activeByKey.ContainsKey(key) && CountForSlot(rec.Slot) >= CompatPersistentVisualWire.MaxEntriesPerSlot)
                return false;

            slotSequences[rec.Slot] = seq;
            activeByKey[key] = rec;

            if (host != null)
            {
                replayDepth++;
                try
                {
                    host.AttachOrUpdateVisual(rec.Slot, rec.InstanceId, resolved, ref rec);
                }
                finally
                {
                    replayDepth--;
                }
            }
            return true;
        }

        private bool ApplyRemoteDetach(byte slot, uint instanceId, uint seq, byte localSlot)
        {
            if (slot == localSlot) return false;
            if (!IsSequenceNewer(slot, seq)) return false;
            slotSequences[slot] = seq;

            ulong key = MakeKey(slot, instanceId);
            activeByKey.Remove(key);

            if (host != null)
            {
                replayDepth++;
                try
                {
                    host.DetachVisual(slot, instanceId);
                }
                finally
                {
                    replayDepth--;
                }
            }
            return true;
        }

        private bool ApplySnapshot(byte[] packet, byte localSlot)
        {
            uint snapshotSeq;
            if (!CompatPersistentVisualWire.TryReadSnapshot(packet, snapshotScratch, out snapshotSeq)) return false;

            snapshotSeenScratch.Clear();
            replayDepth++;
            try
            {
                for (int i = 0; i < snapshotScratch.Count; ++i)
                {
                    CompatPersistentVisualRecord rec = snapshotScratch[i];
                    if (rec.Slot == localSlot) continue;
                    object resolved;
                    if (!EffectiveResolver.TryResolve(rec.AssetKey, out resolved) || resolved == null) continue;
                    ulong key = MakeKey(rec.Slot, rec.InstanceId);
                    if (!activeByKey.ContainsKey(key) && CountForSlot(rec.Slot) >= CompatPersistentVisualWire.MaxEntriesPerSlot)
                        continue;
                    activeByKey[key] = rec;
                    snapshotSeenScratch.Add(key);
                    if (host != null)
                        host.AttachOrUpdateVisual(rec.Slot, rec.InstanceId, resolved, ref rec);
                }

                // Remove any previously tracked remote visuals not present in the authoritative snapshot.
                keysScratch.Clear();
                foreach (ulong existingKey in activeByKey.Keys)
                {
                    byte slot = (byte)(existingKey >> 32);
                    if (slot == localSlot) continue;
                    if (!snapshotSeenScratch.Contains(existingKey))
                        keysScratch.Add(existingKey);
                }
                for (int i = 0; i < keysScratch.Count; ++i)
                {
                    ulong staleKey = keysScratch[i];
                    activeByKey.Remove(staleKey);
                    if (host != null)
                        host.DetachVisual((byte)(staleKey >> 32), (uint)(staleKey & 0xFFFFFFFFu));
                }
            }
            finally
            {
                replayDepth--;
                snapshotScratch.Clear();
                keysScratch.Clear();
                snapshotSeenScratch.Clear();
            }
            return true;
        }

        private bool IsSequenceNewer(byte slot, uint seq)
        {
            uint prev = slotSequences[slot];
            if (prev == 0u) return seq != 0u;
            return unchecked((int)(seq - prev)) > 0;
        }

        public void CopyActiveRecords(List<CompatPersistentVisualRecord> destination)
        {
            if (destination == null) return;
            destination.Clear();
            foreach (CompatPersistentVisualRecord rec in activeByKey.Values)
                destination.Add(rec);
        }

        public void ClearSlot(byte slot)
        {
            if (slot > CompatPersistentVisualWire.MaxSlot) return;
            slotSequences[slot] = 0u;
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
            snapshotSeenScratch.Clear();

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
