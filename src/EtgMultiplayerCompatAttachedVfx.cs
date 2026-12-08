// PR15: External item-triggered one-shot character-attached VFX relay.
//
// Transmits only source identity (ownerSlot + external wire item ID), registered
// effect key, sequence, and pure visual placement parameters (offset, rotation,
// flags). Never invokes item callbacks on replay.
//
// Integrated with PR12: uses ICompatAttachedVfxResolver / CompatAttachedVfxLocalResolver
// with default fallback wired to PR12 CompatApi local visual asset registry
// (src/EtgMultiplayerCompatVisualAssets.cs) in the Unity build, while staying
// Unity-free for offline CLR tests.
//
// Wire layout (final opcode 0x3B, floor-scoped event; avoids 0x38-0x3A and 0xC5):
//   Header 8B: [0..3] magic | [4] 0x3B | [5] count (1..MaxRecords)
//              | [6] ownerSlot (0..3) | [7] revision
//   Record 96B:
//     [0..1]   sourceWireItemId u16 (FirstExternal..65534)
//     [2]      flags u8 (bits 0..3 only; bits 4..7 must be 0)
//     [3]      keyLen u8 (3..KeyMax)
//     [4..7]   eventSeq u32 (non-zero, monotonic per sender)
//     [8..11]  offsetX f32 (finite, |x| <= MaxOffset)
//     [12..15] offsetY f32 (finite, |y| <= MaxOffset)
//     [16..19] offsetZ f32 (finite, |z| <= MaxOffset)
//     [20..23] rotationZ f32 (finite, |rot| <= MaxRotation)
//     [24..31] reserved[8] (must be all 0)
//     [32..95] effectKey[64] (ASCII namespace:name, trailing bytes NUL)
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    public static partial class CompatApi
    {
        internal static readonly CompatAttachedVfxLocalResolver DefaultAttachedVfxResolver
            = new CompatAttachedVfxLocalResolver();
        private static ICompatAttachedVfxResolver attachedVfxResolver = DefaultAttachedVfxResolver;

        internal static ICompatAttachedVfxResolver AttachedVfxResolver
        {
            get { return attachedVfxResolver ?? DefaultAttachedVfxResolver; }
        }

        /// <summary>Register a local attached VFX prefab by stable key (namespace:name).
        /// Unregistered prefabs automatically fall back to the PR12 CompatApi visual asset registry.</summary>
        public static bool RegisterAttachedVfx(string effectKey, object prefab, bool coveredByExistingChannel)
        {
            return DefaultAttachedVfxResolver.Register(effectKey, prefab, coveredByExistingChannel);
        }

        public static bool RegisterAttachedVfx(string effectKey, object prefab)
        {
            return DefaultAttachedVfxResolver.Register(effectKey, prefab, false);
        }

        public static bool MarkAttachedVfxCoveredByExistingChannel(string effectKey)
        {
            return DefaultAttachedVfxResolver.MarkCoveredByExistingChannel(effectKey);
        }

        /// <summary>Replace the active resolver. Passing null restores the default local resolver
        /// (with PR12 visual asset registry fallback).</summary>
        public static void SetAttachedVfxResolver(ICompatAttachedVfxResolver resolver)
        {
            attachedVfxResolver = resolver ?? DefaultAttachedVfxResolver;
        }
    }

    public interface ICompatAttachedVfxResolver
    {
        bool TryResolveEffectKey(object prefab, out string effectKey);
        bool TryResolvePrefab(string effectKey, out object prefab);
        bool TryResolveKeyBytes(byte[] buffer, int offset, int length, out string effectKey, out object prefab);
        bool IsCoveredByExistingChannel(object prefab, string effectKey);
    }

    public sealed class CompatAttachedVfxLocalResolver : ICompatAttachedVfxResolver
    {
        private sealed class Entry
        {
            public string Key;
            public byte[] KeyBytes;
            public object Prefab;
            public bool CoveredByExistingChannel;
        }

        private readonly List<Entry> entries = new List<Entry>();
        private readonly Dictionary<string, Entry> byKey = new Dictionary<string, Entry>(StringComparer.Ordinal);
        private readonly Dictionary<object, Entry> byPrefab = new Dictionary<object, Entry>();

        public delegate bool ExternalKeyBytesLookupHandler(byte[] buffer, int offset, int length,
            out string effectKey, out object prefab);

        public Func<object, string> ExternalKeyLookup;
        public Func<string, object> ExternalPrefabLookup;
        public ExternalKeyBytesLookupHandler ExternalKeyBytesLookup;
        public Func<object, string, bool> ExternalCoveredCheck;

        public bool Register(string effectKey, object prefab, bool coveredByExistingChannel)
        {
            if (prefab == null || !CompatAttachedVfxWire.IsValidEffectKey(effectKey)) return false;
            Entry existing;
            if (byKey.TryGetValue(effectKey, out existing))
            {
                if (!ReferenceEquals(existing.Prefab, prefab)) return false;
                if (coveredByExistingChannel) existing.CoveredByExistingChannel = true;
                return true;
            }
            if (byPrefab.ContainsKey(prefab)) return false;

            byte[] keyBytes = new byte[effectKey.Length];
            for (int i = 0; i < effectKey.Length; i++) keyBytes[i] = (byte)effectKey[i];
            Entry entry = new Entry
            {
                Key = effectKey,
                KeyBytes = keyBytes,
                Prefab = prefab,
                CoveredByExistingChannel = coveredByExistingChannel
            };
            entries.Add(entry);
            byKey.Add(effectKey, entry);
            byPrefab.Add(prefab, entry);
            return true;
        }

        public bool Register(string effectKey, object prefab)
        {
            return Register(effectKey, prefab, false);
        }

        public bool MarkCoveredByExistingChannel(string effectKey)
        {
            if (string.IsNullOrEmpty(effectKey)) return false;
            Entry entry;
            if (!byKey.TryGetValue(effectKey, out entry)) return false;
            entry.CoveredByExistingChannel = true;
            return true;
        }

        public bool MarkCoveredByExistingChannel(object prefab)
        {
            if (prefab == null) return false;
            Entry entry;
            if (!byPrefab.TryGetValue(prefab, out entry)) return false;
            entry.CoveredByExistingChannel = true;
            return true;
        }

        public void Clear()
        {
            entries.Clear();
            byKey.Clear();
            byPrefab.Clear();
        }

        public bool TryResolveEffectKey(object prefab, out string effectKey)
        {
            effectKey = null;
            if (prefab == null) return false;
            Entry entry;
            if (byPrefab.TryGetValue(prefab, out entry))
            {
                effectKey = entry.Key;
                return true;
            }
            Func<object, string> external = ExternalKeyLookup;
            if (external != null)
            {
                string key = external(prefab);
                if (CompatAttachedVfxWire.IsValidEffectKey(key))
                {
                    effectKey = key;
                    return true;
                }
            }
            return false;
        }

        public bool TryResolvePrefab(string effectKey, out object prefab)
        {
            prefab = null;
            if (string.IsNullOrEmpty(effectKey)) return false;
            Entry entry;
            if (byKey.TryGetValue(effectKey, out entry))
            {
                prefab = entry.Prefab;
                return prefab != null;
            }
            Func<string, object> external = ExternalPrefabLookup;
            if (external != null)
            {
                object resolved = external(effectKey);
                if (resolved != null)
                {
                    prefab = resolved;
                    return true;
                }
            }
            return false;
        }

        public bool TryResolveKeyBytes(byte[] buffer, int offset, int length, out string effectKey, out object prefab)
        {
            effectKey = null;
            prefab = null;
            if (buffer == null || offset < 0 || length < CompatAttachedVfxWire.KeyMin
                || length > CompatAttachedVfxWire.KeyMax || offset > buffer.Length - length)
                return false;

            // Zero-allocation match against registered local ASCII keys.
            for (int i = 0; i < entries.Count; i++)
            {
                Entry entry = entries[i];
                byte[] candidate = entry.KeyBytes;
                if (candidate.Length != length) continue;
                bool match = true;
                for (int j = 0; j < length; j++)
                {
                    if (candidate[j] != buffer[offset + j])
                    {
                        match = false;
                        break;
                    }
                }
                if (match)
                {
                    effectKey = entry.Key;
                    prefab = entry.Prefab;
                    return prefab != null;
                }
            }

            ExternalKeyBytesLookupHandler externalBytes = ExternalKeyBytesLookup;
            if (externalBytes != null)
            {
                string resolvedKey;
                object resolvedPrefab;
                if (externalBytes(buffer, offset, length, out resolvedKey, out resolvedPrefab)
                    && resolvedPrefab != null && CompatAttachedVfxWire.IsValidEffectKey(resolvedKey))
                {
                    effectKey = resolvedKey;
                    prefab = resolvedPrefab;
                    return true;
                }
                return false;
            }

            Func<string, object> external = ExternalPrefabLookup;
            if (external != null)
            {
                char[] chars = new char[length];
                for (int i = 0; i < length; i++) chars[i] = (char)buffer[offset + i];
                string key = new string(chars);
                if (CompatAttachedVfxWire.IsValidEffectKey(key))
                {
                    object resolved = external(key);
                    if (resolved != null)
                    {
                        effectKey = key;
                        prefab = resolved;
                        return true;
                    }
                }
            }
            return false;
        }

        public bool IsCoveredByExistingChannel(object prefab, string effectKey)
        {
            Entry entry;
            if (prefab != null && byPrefab.TryGetValue(prefab, out entry) && entry.CoveredByExistingChannel)
                return true;
            if (!string.IsNullOrEmpty(effectKey) && byKey.TryGetValue(effectKey, out entry)
                && entry.CoveredByExistingChannel)
                return true;
            Func<object, string, bool> external = ExternalCoveredCheck;
            return external != null && external(prefab, effectKey);
        }
    }

    public struct CompatAttachedVfxPlaybackRequest
    {
        public byte OwnerSlot;
        public ushort SourceWireItemId;
        public uint EventSeq;
        public string EffectKey;
        public object Prefab;
        public float OffsetX;
        public float OffsetY;
        public float OffsetZ;
        public float RotationZ;
        public byte Flags;

        public bool AlreadyMiddleCenter
        {
            get { return (Flags & CompatAttachedVfxWire.FlagAlreadyMiddleCenter) != 0; }
        }

        public bool UseHitbox
        {
            get { return (Flags & CompatAttachedVfxWire.FlagUseHitbox) != 0; }
        }

        public bool FlipX
        {
            get { return (Flags & CompatAttachedVfxWire.FlagFlipX) != 0; }
        }

        public bool FlipY
        {
            get { return (Flags & CompatAttachedVfxWire.FlagFlipY) != 0; }
        }
    }

    public static class CompatAttachedVfxWire
    {
        public const byte Message = 0x3B;
        public const int HeaderSize = 8;
        public const int RecordSize = 96;
        public const int KeyOffset = 32;
        public const int KeyMin = 3;
        public const int KeyMax = 64;
        public const int MaxOwnerSlot = 3;
        public const int FirstExternalItemWireId = 824;
        public const int InvalidWireItemId = 0xFFFF;
        public const float MaxOffset = 64f;
        public const float MaxRotation = 360f;
        public const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;

        public const byte FlagAlreadyMiddleCenter = 1 << 0;
        public const byte FlagUseHitbox = 1 << 1;
        public const byte FlagFlipX = 1 << 2;
        public const byte FlagFlipY = 1 << 3;
        public const byte ValidFlagsMask = FlagAlreadyMiddleCenter | FlagUseHitbox | FlagFlipX | FlagFlipY;

        public struct Record
        {
            public ushort sourceWireItemId;
            public byte flags;
            public uint eventSeq;
            public float offsetX;
            public float offsetY;
            public float offsetZ;
            public float rotationZ;
            public string effectKey;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct FloatIntUnion
        {
            [FieldOffset(0)] public float FloatValue;
            [FieldOffset(0)] public uint UIntValue;
        }

        public static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        public static bool IsValidOffset(float value)
        {
            return IsFinite(value) && value >= -MaxOffset && value <= MaxOffset;
        }

        public static bool IsValidRotation(float value)
        {
            return IsFinite(value) && value >= -MaxRotation && value <= MaxRotation;
        }

        public static bool IsValidSourceWireItemId(int wireItemId)
        {
            return wireItemId >= FirstExternalItemWireId && wireItemId < InvalidWireItemId;
        }

        private static bool IsKeyChar(char c)
        {
            return (c >= 'a' && c <= 'z')
                || (c >= 'A' && c <= 'Z')
                || (c >= '0' && c <= '9')
                || c == '.' || c == '-' || c == '_';
        }

        public static bool IsValidEffectKey(string key)
        {
            if (key == null || key.Length < KeyMin || key.Length > KeyMax) return false;
            int colon = -1;
            for (int i = 0; i < key.Length; i++)
            {
                char c = key[i];
                if (c == ':' && colon < 0) colon = i;
                else if (!IsKeyChar(c)) return false;
            }
            return colon > 0 && colon < key.Length - 1;
        }

        private static bool IsValidEffectKeyBytes(byte[] data, int offset, int length)
        {
            if (length < KeyMin || length > KeyMax) return false;
            int colon = -1;
            for (int i = 0; i < length; i++)
            {
                byte b = data[offset + i];
                if (b == (byte)':' && colon < 0) colon = i;
                else if (!IsKeyChar((char)b)) return false;
            }
            return colon > 0 && colon < length - 1;
        }

        public static bool ValidRecord(Record record)
        {
            if (!IsValidSourceWireItemId(record.sourceWireItemId)) return false;
            if (record.eventSeq == 0) return false;
            if ((record.flags & ~ValidFlagsMask) != 0) return false;
            if (!IsValidOffset(record.offsetX) || !IsValidOffset(record.offsetY) || !IsValidOffset(record.offsetZ))
                return false;
            if (!IsValidRotation(record.rotationZ)) return false;
            return IsValidEffectKey(record.effectKey);
        }

        private static void WriteUInt16(byte[] dst, int offset, ushort value)
        {
            dst[offset] = (byte)value;
            dst[offset + 1] = (byte)(value >> 8);
        }

        private static void WriteUInt32(byte[] dst, int offset, uint value)
        {
            dst[offset] = (byte)value;
            dst[offset + 1] = (byte)(value >> 8);
            dst[offset + 2] = (byte)(value >> 16);
            dst[offset + 3] = (byte)(value >> 24);
        }

        private static void WriteSingle(byte[] dst, int offset, float value)
        {
            FloatIntUnion u = new FloatIntUnion();
            u.FloatValue = value;
            WriteUInt32(dst, offset, u.UIntValue);
        }

        private static ushort ReadUInt16(byte[] src, int offset)
        {
            return (ushort)(src[offset] | (src[offset + 1] << 8));
        }

        private static uint ReadUInt32(byte[] src, int offset)
        {
            return (uint)(src[offset]
                | (src[offset + 1] << 8)
                | (src[offset + 2] << 16)
                | (src[offset + 3] << 24));
        }

        private static float ReadSingle(byte[] src, int offset)
        {
            FloatIntUnion u = new FloatIntUnion();
            u.UIntValue = ReadUInt32(src, offset);
            return u.FloatValue;
        }

        public static bool TryWritePacket(byte ownerSlot, Record[] records, int start, int count,
            byte revision, byte[] destination)
        {
            if (records == null || destination == null || count <= 0 || count > MaxRecords
                || start < 0 || start > records.Length - count || ownerSlot > MaxOwnerSlot)
                return false;
            int required = HeaderSize + RecordSize * count;
            if (destination.Length != required) return false;

            WriteUInt32(destination, 0, WireProtocol.Magic);
            destination[4] = Message;
            destination[5] = (byte)count;
            destination[6] = ownerSlot;
            destination[7] = revision;

            for (int i = 0; i < count; i++)
            {
                Record record = records[start + i];
                if (!ValidRecord(record)) return false;
                int at = HeaderSize + i * RecordSize;
                WriteUInt16(destination, at, record.sourceWireItemId);
                destination[at + 2] = record.flags;
                destination[at + 3] = (byte)record.effectKey.Length;
                WriteUInt32(destination, at + 4, record.eventSeq);
                WriteSingle(destination, at + 8, record.offsetX);
                WriteSingle(destination, at + 12, record.offsetY);
                WriteSingle(destination, at + 16, record.offsetZ);
                WriteSingle(destination, at + 20, record.rotationZ);
                for (int r = 0; r < 8; r++) destination[at + 24 + r] = 0;
                int keyLen = record.effectKey.Length;
                for (int n = 0; n < keyLen; n++)
                    destination[at + KeyOffset + n] = (byte)record.effectKey[n];
                for (int n = keyLen; n < KeyMax; n++)
                    destination[at + KeyOffset + n] = 0;
            }
            return true;
        }

        public static byte[] Build(byte ownerSlot, Record[] records, int start, int count, byte revision)
        {
            if (records == null || count <= 0 || count > MaxRecords || start < 0
                || start > records.Length - count || ownerSlot > MaxOwnerSlot)
                return null;
            byte[] packet = new byte[HeaderSize + RecordSize * count];
            return TryWritePacket(ownerSlot, records, start, count, revision, packet) ? packet : null;
        }

        public static bool Validate(byte[] data, byte revision)
        {
            return ValidateRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidateRange(byte[] data, int start, int packetLength, byte revision)
        {
            if (data == null || packetLength < HeaderSize + RecordSize) return false;
            if (ReadUInt32(data, start) != WireProtocol.Magic || data[start + 4] != Message
                || data[start + 7] != revision || data[start + 6] > MaxOwnerSlot)
                return false;
            int count = data[start + 5];
            if (count < 1 || count > MaxRecords || packetLength != HeaderSize + RecordSize * count)
                return false;

            for (int i = 0; i < count; i++)
            {
                int at = HeaderSize + i * RecordSize;
                ushort sourceWireItemId = ReadUInt16(data, start + at);
                if (!IsValidSourceWireItemId(sourceWireItemId)) return false;
                if ((data[start + at + 2] & ~ValidFlagsMask) != 0) return false;
                int keyLen = data[start + at + 3];
                if (keyLen < KeyMin || keyLen > KeyMax) return false;
                if (ReadUInt32(data, start + at + 4) == 0) return false;
                if (!IsValidOffset(ReadSingle(data, start + at + 8))
                    || !IsValidOffset(ReadSingle(data, start + at + 12))
                    || !IsValidOffset(ReadSingle(data, start + at + 16)))
                    return false;
                if (!IsValidRotation(ReadSingle(data, start + at + 20))) return false;
                for (int r = 0; r < 8; r++)
                    if (data[start + at + 24 + r] != 0) return false;
                if (!IsValidEffectKeyBytes(data, start + at + KeyOffset, keyLen)) return false;
                for (int n = keyLen; n < KeyMax; n++)
                    if (data[start + at + KeyOffset + n] != 0) return false;
            }
            return true;
        }

        public static bool TryReadInto(byte[] data, byte revision, out byte ownerSlot,
            Record[] destination, out int recordCount, ICompatAttachedVfxResolver resolver,
            object[] resolvedPrefabs)
        {
            ownerSlot = 0;
            recordCount = 0;
            if (!Validate(data, revision)) return false;
            int count = data[5];
            if (destination == null || destination.Length < count) return false;
            if (resolvedPrefabs != null && resolvedPrefabs.Length < count) return false;

            for (int i = 0; i < count; i++)
            {
                int at = HeaderSize + i * RecordSize;
                int keyLen = data[at + 3];
                string effectKey = null;
                object prefab = null;
                if (resolver != null)
                {
                    resolver.TryResolveKeyBytes(data, at + KeyOffset, keyLen, out effectKey, out prefab);
                }
                else
                {
                    char[] chars = new char[keyLen];
                    for (int n = 0; n < keyLen; n++) chars[n] = (char)data[at + KeyOffset + n];
                    effectKey = new string(chars);
                }

                Record record;
                record.sourceWireItemId = ReadUInt16(data, at);
                record.flags = data[at + 2];
                record.eventSeq = ReadUInt32(data, at + 4);
                record.offsetX = ReadSingle(data, at + 8);
                record.offsetY = ReadSingle(data, at + 12);
                record.offsetZ = ReadSingle(data, at + 16);
                record.rotationZ = ReadSingle(data, at + 20);
                record.effectKey = effectKey;
                destination[i] = record;
                if (resolvedPrefabs != null) resolvedPrefabs[i] = prefab;
            }
            ownerSlot = data[6];
            recordCount = count;
            return true;
        }

        public static bool TryRead(byte[] data, byte revision, out byte ownerSlot, out Record[] records)
        {
            ownerSlot = 0;
            records = null;
            if (!Validate(data, revision)) return false;
            int count = data[5];
            Record[] list = new Record[count];
            int parsedCount;
            if (!TryReadInto(data, revision, out ownerSlot, list, out parsedCount, null, null))
                return false;
            records = list;
            return true;
        }
    }

    public sealed class CompatAttachedVfxRelay
    {
        public const int QueueLimit = 32;

        private readonly CompatAttachedVfxWire.Record[] queue = new CompatAttachedVfxWire.Record[QueueLimit];
        private int queueHead;
        private int queueCount;

        private readonly CompatAttachedVfxWire.Record[] sendScratch
            = new CompatAttachedVfxWire.Record[CompatAttachedVfxWire.MaxRecords];
        private readonly byte[][] sendBuffers
            = new byte[CompatAttachedVfxWire.MaxRecords + 1][];
        private readonly CompatAttachedVfxWire.Record[] readScratch
            = new CompatAttachedVfxWire.Record[CompatAttachedVfxWire.MaxRecords];
        private readonly object[] readPrefabScratch
            = new object[CompatAttachedVfxWire.MaxRecords];

        private readonly uint[] highestSeenSeq = new uint[CompatAttachedVfxWire.MaxOwnerSlot + 1];
        private readonly bool[] hasSeenSeq = new bool[CompatAttachedVfxWire.MaxOwnerSlot + 1];

        private ICompatAttachedVfxResolver resolverOverride;
        private uint nextEventSeq;
        private int replayDepth;
        private int existingChannelDepth;

        public long CapturedCount { get; private set; }
        public long SentCount { get; private set; }
        public long ReceivedCount { get; private set; }
        public long ReplayedCount { get; private set; }
        public long ForwardedCount { get; private set; }
        public long RejectedPackets { get; private set; }
        public long RejectedNotAttached { get; private set; }
        public long RejectedInvalidSource { get; private set; }
        public long RejectedInvalidParams { get; private set; }
        public long RejectedUnregistered { get; private set; }
        public long RejectedSpoofedSlot { get; private set; }
        public long SuppressedExistingChannel { get; private set; }
        public long SuppressedDuplicateSeq { get; private set; }
        public long SuppressedReentry { get; private set; }
        public long IgnoredOwnSlot { get; private set; }
        public long QueueDropped { get; private set; }

        public int QueuedCount { get { return queueCount; } }
        public bool IsReplaying { get { return replayDepth > 0; } }
        public bool IsExistingChannelSuppressed { get { return existingChannelDepth > 0; } }

        public CompatAttachedVfxRelay() : this(null) { }

        public CompatAttachedVfxRelay(ICompatAttachedVfxResolver resolver)
        {
            resolverOverride = resolver;
        }

        public ICompatAttachedVfxResolver Resolver
        {
            get { return resolverOverride ?? CompatApi.AttachedVfxResolver; }
            set { resolverOverride = value; }
        }

        public void BeginExistingChannelSuppression()
        {
            existingChannelDepth++;
        }

        public void EndExistingChannelSuppression()
        {
            if (existingChannelDepth > 0) existingChannelDepth--;
        }

        public void ResetSession()
        {
            queueHead = 0;
            queueCount = 0;
            nextEventSeq = 0;
            replayDepth = 0;
            existingChannelDepth = 0;
            for (int i = 0; i < hasSeenSeq.Length; i++)
            {
                hasSeenSeq[i] = false;
                highestSeenSeq[i] = 0;
            }
            for (int i = 0; i < readPrefabScratch.Length; i++) readPrefabScratch[i] = null;
        }

        public void ResetSlot(int slot)
        {
            if (slot < 0 || slot >= hasSeenSeq.Length) return;
            hasSeenSeq[slot] = false;
            highestSeenSeq[slot] = 0;
        }

        public bool TryCapture(byte ownerSlot, int sourceWireItemId, object effectPrefab,
            float offsetX, float offsetY, float offsetZ, float rotationZ, byte flags, bool attached)
        {
            if (!attached)
            {
                RejectedNotAttached++;
                return false;
            }
            if (replayDepth > 0)
            {
                SuppressedReentry++;
                return false;
            }
            if (existingChannelDepth > 0)
            {
                SuppressedExistingChannel++;
                return false;
            }
            if (ownerSlot > CompatAttachedVfxWire.MaxOwnerSlot
                || !CompatAttachedVfxWire.IsValidSourceWireItemId(sourceWireItemId))
            {
                RejectedInvalidSource++;
                return false;
            }

            ICompatAttachedVfxResolver resolver = Resolver;
            string effectKey;
            if (resolver == null || effectPrefab == null || !resolver.TryResolveEffectKey(effectPrefab, out effectKey))
            {
                RejectedUnregistered++;
                return false;
            }
            if (resolver.IsCoveredByExistingChannel(effectPrefab, effectKey))
            {
                SuppressedExistingChannel++;
                return false;
            }

            if ((flags & ~CompatAttachedVfxWire.ValidFlagsMask) != 0
                || !CompatAttachedVfxWire.IsValidOffset(offsetX)
                || !CompatAttachedVfxWire.IsValidOffset(offsetY)
                || !CompatAttachedVfxWire.IsValidOffset(offsetZ)
                || !CompatAttachedVfxWire.IsValidRotation(rotationZ))
            {
                RejectedInvalidParams++;
                return false;
            }

            if (++nextEventSeq == 0) ++nextEventSeq;
            CompatAttachedVfxWire.Record record;
            record.sourceWireItemId = (ushort)sourceWireItemId;
            record.flags = flags;
            record.eventSeq = nextEventSeq;
            record.offsetX = offsetX;
            record.offsetY = offsetY;
            record.offsetZ = offsetZ;
            record.rotationZ = rotationZ;
            record.effectKey = effectKey;

            if (!CompatAttachedVfxWire.ValidRecord(record))
            {
                RejectedInvalidParams++;
                return false;
            }

            if (queueCount >= QueueLimit)
            {
                queueHead = (queueHead + 1) % QueueLimit;
                queueCount--;
                QueueDropped++;
            }
            int tail = (queueHead + queueCount) % QueueLimit;
            queue[tail] = record;
            queueCount++;
            CapturedCount++;
            return true;
        }

        public bool TryBuildNextPacket(byte ownerSlot, byte revision, out byte[] packet, out int recordCount)
        {
            packet = null;
            recordCount = 0;
            if (queueCount == 0 || ownerSlot > CompatAttachedVfxWire.MaxOwnerSlot) return false;

            int count = queueCount < CompatAttachedVfxWire.MaxRecords
                ? queueCount : CompatAttachedVfxWire.MaxRecords;
            for (int i = 0; i < count; i++)
            {
                sendScratch[i] = queue[queueHead];
                queueHead = (queueHead + 1) % QueueLimit;
                queueCount--;
            }

            byte[] buffer = sendBuffers[count];
            if (buffer == null)
            {
                buffer = new byte[CompatAttachedVfxWire.HeaderSize + CompatAttachedVfxWire.RecordSize * count];
                sendBuffers[count] = buffer;
            }

            if (!CompatAttachedVfxWire.TryWritePacket(ownerSlot, sendScratch, 0, count, revision, buffer))
                return false;

            packet = buffer;
            recordCount = count;
            SentCount += count;
            return true;
        }

        public bool HandleDownlink(byte[] data, byte revision, byte localSlot,
            Action<CompatAttachedVfxPlaybackRequest> replayVisual)
        {
            ICompatAttachedVfxResolver resolver = Resolver;
            byte ownerSlot;
            int count;
            if (!CompatAttachedVfxWire.TryReadInto(data, revision, out ownerSlot, readScratch,
                out count, resolver, readPrefabScratch))
            {
                RejectedPackets++;
                return false;
            }
            if (ownerSlot == localSlot)
            {
                IgnoredOwnSlot += count;
                ClearReadPrefabs(count);
                return true;
            }
            ReplayParsedRecords(ownerSlot, count, resolver, replayVisual);
            ClearReadPrefabs(count);
            return true;
        }

        public bool HandleUplink(byte[] data, byte revision, byte expectedSenderSlot,
            Action<CompatAttachedVfxPlaybackRequest> replayVisual, Action<byte[]> forwardToOthers)
        {
            ICompatAttachedVfxResolver resolver = Resolver;
            byte ownerSlot;
            int count;
            if (!CompatAttachedVfxWire.TryReadInto(data, revision, out ownerSlot, readScratch,
                out count, resolver, readPrefabScratch))
            {
                RejectedPackets++;
                return false;
            }
            if (ownerSlot != expectedSenderSlot)
            {
                RejectedSpoofedSlot++;
                ClearReadPrefabs(count);
                return false;
            }
            int replayed = ReplayParsedRecords(ownerSlot, count, resolver, replayVisual);
            ClearReadPrefabs(count);
            if (replayed > 0 && forwardToOthers != null)
            {
                forwardToOthers(data);
                ForwardedCount += replayed;
            }
            return true;
        }

        private int ReplayParsedRecords(byte ownerSlot, int count, ICompatAttachedVfxResolver resolver,
            Action<CompatAttachedVfxPlaybackRequest> replayVisual)
        {
            int played = 0;
            for (int i = 0; i < count; i++)
            {
                CompatAttachedVfxWire.Record record = readScratch[i];
                object prefab = readPrefabScratch[i];
                ReceivedCount++;

                if (hasSeenSeq[ownerSlot]
                    && unchecked((int)(record.eventSeq - highestSeenSeq[ownerSlot])) <= 0)
                {
                    SuppressedDuplicateSeq++;
                    continue;
                }
                hasSeenSeq[ownerSlot] = true;
                highestSeenSeq[ownerSlot] = record.eventSeq;

                if (prefab == null || string.IsNullOrEmpty(record.effectKey))
                {
                    RejectedUnregistered++;
                    continue;
                }
                if (existingChannelDepth > 0
                    || (resolver != null && resolver.IsCoveredByExistingChannel(prefab, record.effectKey)))
                {
                    SuppressedExistingChannel++;
                    continue;
                }
                if (replayVisual == null) continue;

                CompatAttachedVfxPlaybackRequest request;
                request.OwnerSlot = ownerSlot;
                request.SourceWireItemId = record.sourceWireItemId;
                request.EventSeq = record.eventSeq;
                request.EffectKey = record.effectKey;
                request.Prefab = prefab;
                request.OffsetX = record.offsetX;
                request.OffsetY = record.offsetY;
                request.OffsetZ = record.offsetZ;
                request.RotationZ = record.rotationZ;
                request.Flags = record.flags;

                replayDepth++;
                try
                {
                    replayVisual(request);
                    ReplayedCount++;
                    played++;
                }
                finally
                {
                    replayDepth--;
                }
            }
            return played;
        }

        private void ClearReadPrefabs(int count)
        {
            for (int i = 0; i < count; i++) readPrefabScratch[i] = null;
        }
    }
}
