// PR17：固定世界坐标的一次性物品特效（通用兼容通道）。
//
// 选定的真实生成点（现有专用通道均未覆盖）：
//   `LootEngine.DoDefaultItemPoof(Vector2 worldPosition, bool ignoreTimeScale, bool muteAudio)`
//   - 与现有 `PlayerItemPoof`（0xD8，仅覆盖 GameActor.PlayEffectOnActor 4 个白名单道具）、
//     `ConsumablePickupVfx`（PlayEffectOnActor）、`InstantSingleVisual`（InstantDamageOneEnemyProjectile.Move）、
//     `Weapons`（枪口/换弹 VFXPool）、`NativeExplosionCapture`（Exploder.HandleExplosion）完全正交；
//   - 全仓此前对 `LootEngine.DoDefaultItemPoof` 无任何 Harmony 补丁，仅挂载无 `__state` 的 Postfix；
//   - 硬红线：绝不全局拦截 `UnityEngine.Object.Instantiate`，绝不执行任何物品回调。
//
// 协议与扩展边界：
//   - 正式消息号 `0x3F`（避开 0x38–0x3A 及作废号 0xC5；不升 CompatibilityRevision）；
//   - 通过可插拔 `ICompatWorldPointVfxResolver` 按本地已登记稳定键解析 prefab，
//     默认解析器优先查本地表并回退到已合入 main 的 PR12 `CompatApi`（`EtgMultiplayerCompatVisualAssets.cs`），
//     线上传输的仅是受限 ASCII 稳定键（namespace:name），接收端拒收未登记键、路径或类型名；
//   - 每槽位 128 宽窗口严格去重，保证同一事件/重发在远端只播一次；
//   - 远端纯视觉回放全程受 `CompatWorldPointVfxGuard` 回放深度守卫保护，防止二次转发，
//     并显式抑制角色附着（PR15/16）、弹丸命中/消亡（PR18）、爆炸（PR20）与影子回放期间的采集。
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    /// <summary>
    /// 本地已登记的固定世界坐标 VFX 稳定键解析器接口（可插拔，默认实现已回退对接 PR12 CompatApi 表现资源目录）。
    /// 只允许解析本地已登记的资源，绝不接受任意路径或类型名。
    /// </summary>
    public interface ICompatWorldPointVfxResolver
    {
        bool TryResolvePrefab(string stableKey, out GameObject prefab);
        bool TryGetStableKey(GameObject prefab, out string stableKey);
    }

    /// <summary>
    /// 排除通道标记：用于在角色附着（PR15/16）、弹丸命中/消亡（PR18）、爆炸（PR20）
    /// 或影子播放期间抑制 PR17 重复转发。
    /// </summary>
    [Flags]
    public enum CompatWorldPointVfxExclusion
    {
        None = 0,
        CharacterAttached = 1 << 0,
        ProjectileImpactOrDeath = 1 << 1,
        Explosion = 1 << 2,
        ShadowPlayback = 1 << 3
    }

    public static partial class CompatApi
    {
        private static readonly CompatWorldPointVfxRegistry defaultWorldPointVfxRegistry
            = new CompatWorldPointVfxRegistry();
        private static ICompatWorldPointVfxResolver activeWorldPointVfxResolver;

        internal static ICompatWorldPointVfxResolver WorldPointVfxResolver
        {
            get { return activeWorldPointVfxResolver ?? defaultWorldPointVfxRegistry; }
        }

        internal static CompatWorldPointVfxRegistry DefaultWorldPointVfxRegistry
        {
            get { return defaultWorldPointVfxRegistry; }
        }

        /// <summary>
        /// 在本机内容加载阶段登记一个固定世界坐标 VFX 的稳定键与 prefab 引用。
        /// </summary>
        public static bool RegisterWorldPointVfx(string stableKey, GameObject prefab)
        {
            return defaultWorldPointVfxRegistry.Register(stableKey, prefab);
        }

        /// <summary>
        /// 替换或恢复本地稳定键解析器（传 null 恢复默认解析器：本地表 + PR12 CompatApi 表现资源目录回退）。
        /// </summary>
        public static void SetWorldPointVfxResolver(ICompatWorldPointVfxResolver resolver)
        {
            activeWorldPointVfxResolver = resolver;
        }
    }

    internal sealed class CompatWorldPointVfxRegistry : ICompatWorldPointVfxResolver
    {
        private sealed class ReferenceComparer : IEqualityComparer<GameObject>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();

            public bool Equals(GameObject x, GameObject y)
            {
                return ReferenceEquals(x, y);
            }

            public int GetHashCode(GameObject obj)
            {
                return RuntimeHelpers.GetHashCode(obj);
            }
        }

        private readonly Dictionary<string, GameObject> byKey
            = new Dictionary<string, GameObject>(StringComparer.Ordinal);
        private readonly Dictionary<GameObject, string> byPrefab
            = new Dictionary<GameObject, string>(ReferenceComparer.Instance);

        internal bool Register(string stableKey, GameObject prefab)
        {
            if (prefab == null || !CompatWorldPointVfxWire.IsValidStableKey(stableKey))
                return false;
            GameObject existingPrefab;
            if (byKey.TryGetValue(stableKey, out existingPrefab))
                return ReferenceEquals(existingPrefab, prefab);
            string existingKey;
            if (byPrefab.TryGetValue(prefab, out existingKey))
                return string.Equals(existingKey, stableKey, StringComparison.Ordinal);
            byKey.Add(stableKey, prefab);
            byPrefab.Add(prefab, stableKey);
            return true;
        }

        public bool TryResolvePrefab(string stableKey, out GameObject prefab)
        {
            prefab = null;
            if (!CompatWorldPointVfxWire.IsValidStableKey(stableKey))
                return false;
            if (byKey.TryGetValue(stableKey, out prefab) && prefab != null)
                return true;
            // 默认回退到 PR12 统一表现资源目录（CompatApi.VisualAssets）。
            return CompatApi.TryResolveVisualAsset<GameObject>(stableKey, out prefab) && prefab != null;
        }

        public bool TryGetStableKey(GameObject prefab, out string stableKey)
        {
            stableKey = null;
            if (prefab == null)
                return false;
            if (byPrefab.TryGetValue(prefab, out stableKey))
                return true;
            return CompatApi.TryGetVisualAssetKey(prefab, out stableKey)
                && CompatWorldPointVfxWire.IsValidStableKey(stableKey);
        }

        internal void Clear()
        {
            byKey.Clear();
            byPrefab.Clear();
        }
    }

    /// <summary>
    /// 零 GC 深度守卫：防止远端纯视觉回放二次转发，并抑制 PR15/16/18/20 与影子回放通道。
    /// </summary>
    internal static class CompatWorldPointVfxGuard
    {
        private static int replayDepth;
        private static int characterAttachedDepth;
        private static int projectileImpactDepth;
        private static int explosionDepth;
        private static int shadowPlaybackDepth;

        internal static bool IsReplaying
        {
            get { return replayDepth > 0; }
        }

        internal static void BeginReplay()
        {
            replayDepth++;
        }

        internal static void EndReplay()
        {
            if (replayDepth > 0) replayDepth--;
        }

        internal static void EnterExclusion(CompatWorldPointVfxExclusion category)
        {
            if ((category & CompatWorldPointVfxExclusion.CharacterAttached) != 0) characterAttachedDepth++;
            if ((category & CompatWorldPointVfxExclusion.ProjectileImpactOrDeath) != 0) projectileImpactDepth++;
            if ((category & CompatWorldPointVfxExclusion.Explosion) != 0) explosionDepth++;
            if ((category & CompatWorldPointVfxExclusion.ShadowPlayback) != 0) shadowPlaybackDepth++;
        }

        internal static void ExitExclusion(CompatWorldPointVfxExclusion category)
        {
            if ((category & CompatWorldPointVfxExclusion.CharacterAttached) != 0 && characterAttachedDepth > 0)
                characterAttachedDepth--;
            if ((category & CompatWorldPointVfxExclusion.ProjectileImpactOrDeath) != 0 && projectileImpactDepth > 0)
                projectileImpactDepth--;
            if ((category & CompatWorldPointVfxExclusion.Explosion) != 0 && explosionDepth > 0)
                explosionDepth--;
            if ((category & CompatWorldPointVfxExclusion.ShadowPlayback) != 0 && shadowPlaybackDepth > 0)
                shadowPlaybackDepth--;
        }

        internal static bool ShouldSuppressCapture(bool externalShadowActive, bool externalExplosionActive)
        {
            return replayDepth > 0
                || characterAttachedDepth > 0
                || projectileImpactDepth > 0
                || explosionDepth > 0
                || shadowPlaybackDepth > 0
                || externalShadowActive
                || externalExplosionActive;
        }

        internal static void ResetAll()
        {
            replayDepth = 0;
            characterAttachedDepth = 0;
            projectileImpactDepth = 0;
            explosionDepth = 0;
            shadowPlaybackDepth = 0;
        }
    }

    /// <summary>
    /// 每槽位 128 宽位图严格去重器（热路径 0 GC 分配）：保证同一 (ownerSlot, eventSeq) 远端只播一次。
    /// </summary>
    internal sealed class CompatWorldPointVfxDeduplicator
    {
        private const int SlotCount = CompatWorldPointVfxWire.MaxOwnerSlot + 1;
        internal const int WindowSize = 128;

        private readonly bool[] hasSeen = new bool[SlotCount];
        private readonly uint[] highestSeq = new uint[SlotCount];
        private readonly ulong[] lowMask = new ulong[SlotCount];
        private readonly ulong[] highMask = new ulong[SlotCount];

        internal bool TryAccept(byte ownerSlot, uint eventSeq)
        {
            if (ownerSlot >= SlotCount || eventSeq == 0)
                return false;
            int slot = ownerSlot;
            if (!hasSeen[slot])
            {
                hasSeen[slot] = true;
                highestSeq[slot] = eventSeq;
                lowMask[slot] = 1UL;
                highMask[slot] = 0UL;
                return true;
            }
            uint highest = highestSeq[slot];
            if (eventSeq == highest)
                return false;
            if (eventSeq > highest)
            {
                uint delta = eventSeq - highest;
                if (delta >= WindowSize)
                {
                    lowMask[slot] = 1UL;
                    highMask[slot] = 0UL;
                }
                else if (delta >= 64)
                {
                    highMask[slot] = lowMask[slot] << (int)(delta - 64);
                    lowMask[slot] = 1UL;
                }
                else
                {
                    highMask[slot] = (highMask[slot] << (int)delta) | (lowMask[slot] >> (int)(64 - delta));
                    lowMask[slot] = (lowMask[slot] << (int)delta) | 1UL;
                }
                highestSeq[slot] = eventSeq;
                return true;
            }
            uint age = highest - eventSeq;
            if (age >= WindowSize)
                return false;
            if (age < 64)
            {
                ulong bit = 1UL << (int)age;
                if ((lowMask[slot] & bit) != 0)
                    return false;
                lowMask[slot] |= bit;
                return true;
            }
            ulong highBit = 1UL << (int)(age - 64);
            if ((highMask[slot] & highBit) != 0)
                return false;
            highMask[slot] |= highBit;
            return true;
        }

        internal void ResetSlot(int slot)
        {
            if (slot < 0 || slot >= SlotCount) return;
            hasSeen[slot] = false;
            highestSeq[slot] = 0;
            lowMask[slot] = 0UL;
            highMask[slot] = 0UL;
        }

        internal void Reset()
        {
            for (int i = 0; i < SlotCount; i++)
                ResetSlot(i);
        }
    }

    /// <summary>
    /// PR17 固定世界坐标一次性物品特效编解码器（纯 C# 5，无 Unity 依赖）。
    ///
    /// 包布局：
    ///   头 8B：[0..3] Magic | [4] 0x3F | [5] count (1..MaxRecords)
    ///          | [6] ownerSlot (0..3) | [7] revision
    ///   每条记录（24 + keyLen 字节）：
    ///     eventSeq u32@0（非 0）| x f32@4 | y f32@8 | z f32@12 | rotZ f32@16
    ///     | keyLen u8@20（1..128）| reserved[3]@21（必须全 0）| key[keyLen]@24（ASCII 稳定键）
    /// </summary>
    public static class CompatWorldPointVfxWire
    {
        // PR17 正式消息号（0x3F）：避开 0x38–0x3A 及作废号 0xC5。
        public const byte Message = 0x3F;
        public const string DefaultItemPoofKey = "vanilla:vfx/loot_default_item_poof";
        public const string DefaultItemPoofResourcePath = "Global VFX/VFX_Item_Pickup";

        public const int HeaderSize = 8;
        public const int RecordFixedSize = 24;
        public const int MaxKeyBytes = 128;
        public const int MaxRecords = 16;
        public const int MaxOwnerSlot = 3;
        public const float MaxCoordAbs = 16384f;

        [StructLayout(LayoutKind.Explicit)]
        private struct FloatBits
        {
            [FieldOffset(0)] public float Value;
            [FieldOffset(0)] public uint Bits;
        }

        public struct Record
        {
            public uint eventSeq;
            public float x;
            public float y;
            public float z;
            public float rotZ;
            public string stableKey;
        }

        public static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        public static bool IsValidCoordinate(float value)
        {
            return IsFinite(value) && value >= -MaxCoordAbs && value <= MaxCoordAbs;
        }

        /// <summary>
        /// 稳定键格式：namespace:name（ASCII，长度 1..128），仅允许 [A-Za-z0-9._-]（冒号后允许单斜杠 /）。
        /// 显式拒绝路径穿越（..）、反斜杠、首尾斜杠、连续斜杠以及类型名字符（逗号、空格、泛型反引号等）。
        /// </summary>
        public static bool IsValidStableKey(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length > MaxKeyBytes)
                return false;
            int colon = -1;
            char prev = '\0';
            for (int i = 0; i < key.Length; i++)
            {
                char c = key[i];
                if (c == ':')
                {
                    if (colon >= 0 || i == 0 || i == key.Length - 1)
                        return false;
                    colon = i;
                    prev = c;
                    continue;
                }
                if (c == '/')
                {
                    if (colon < 0 || i == colon + 1 || i == key.Length - 1 || prev == '/')
                        return false;
                    prev = c;
                    continue;
                }
                if (!IsKeyTokenChar(c))
                    return false;
                if (c == '.' && prev == '.')
                    return false;
                prev = c;
            }
            return colon > 0;
        }

        private static bool IsValidStableKeyBytes(byte[] data, int offset, int length)
        {
            if (data == null || length <= 0 || length > MaxKeyBytes
                || offset < 0 || offset > data.Length - length)
                return false;
            int colon = -1;
            byte prev = 0;
            for (int i = 0; i < length; i++)
            {
                byte b = data[offset + i];
                if (b == (byte)':')
                {
                    if (colon >= 0 || i == 0 || i == length - 1)
                        return false;
                    colon = i;
                    prev = b;
                    continue;
                }
                if (b == (byte)'/')
                {
                    if (colon < 0 || i == colon + 1 || i == length - 1 || prev == (byte)'/')
                        return false;
                    prev = b;
                    continue;
                }
                if (!IsKeyTokenChar((char)b))
                    return false;
                if (b == (byte)'.' && prev == (byte)'.')
                    return false;
                prev = b;
            }
            return colon > 0;
        }

        private static bool IsKeyTokenChar(char c)
        {
            return (c >= 'a' && c <= 'z')
                || (c >= 'A' && c <= 'Z')
                || (c >= '0' && c <= '9')
                || c == '.' || c == '-' || c == '_';
        }

        public static bool ValidRecord(Record record)
        {
            if (record.eventSeq == 0) return false;
            if (!IsValidCoordinate(record.x) || !IsValidCoordinate(record.y) || !IsValidCoordinate(record.z))
                return false;
            if (!IsFinite(record.rotZ)) return false;
            return IsValidStableKey(record.stableKey);
        }

        public static int MeasurePacketLength(Record[] records, int start, int count)
        {
            if (records == null || count <= 0 || count > MaxRecords
                || start < 0 || start > records.Length - count)
                return -1;
            int total = HeaderSize;
            for (int i = 0; i < count; i++)
            {
                Record record = records[start + i];
                if (!ValidRecord(record)) return -1;
                total += RecordFixedSize + record.stableKey.Length;
                if (total > WireProtocol.MaxInnerPayload) return -1;
            }
            return total;
        }

        public static byte[] Build(byte ownerSlot, Record[] records, int start, int count, byte revision)
        {
            if (ownerSlot > MaxOwnerSlot) return null;
            int total = MeasurePacketLength(records, start, count);
            if (total < 0) return null;
            byte[] data = new byte[total];
            int written;
            if (!TryBuildInto(ownerSlot, records, start, count, revision, data, out written) || written != total)
                return null;
            return data;
        }

        public static bool TryBuildInto(byte ownerSlot, Record[] records, int start, int count,
            byte revision, byte[] destination, out int written)
        {
            written = 0;
            if (destination == null || ownerSlot > MaxOwnerSlot) return false;
            int total = MeasurePacketLength(records, start, count);
            if (total < 0 || destination.Length < total) return false;

            WriteUInt32(destination, 0, WireProtocol.Magic);
            destination[4] = Message;
            destination[5] = (byte)count;
            destination[6] = ownerSlot;
            destination[7] = revision;

            int cursor = HeaderSize;
            for (int i = 0; i < count; i++)
            {
                Record record = records[start + i];
                string key = record.stableKey;
                int keyLen = key.Length;
                WriteUInt32(destination, cursor, record.eventSeq);
                WriteSingle(destination, cursor + 4, record.x);
                WriteSingle(destination, cursor + 8, record.y);
                WriteSingle(destination, cursor + 12, record.z);
                WriteSingle(destination, cursor + 16, record.rotZ);
                destination[cursor + 20] = (byte)keyLen;
                destination[cursor + 21] = 0;
                destination[cursor + 22] = 0;
                destination[cursor + 23] = 0;
                int keyOffset = cursor + RecordFixedSize;
                for (int k = 0; k < keyLen; k++)
                    destination[keyOffset + k] = (byte)key[k];
                cursor = keyOffset + keyLen;
            }
            written = cursor;
            return true;
        }

        /// <summary>
        /// 零分配包校验：用于入口闸门，不分配 Record 数组或 string。
        /// </summary>
        public static bool Validate(byte[] data, byte revision)
        {
            return ValidateRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidateRange(byte[] data, int start, int packetLength, byte revision)
        {
            if (data == null || packetLength < HeaderSize + RecordFixedSize + 1
                || packetLength > WireProtocol.MaxInnerPayload)
                return false;
            if (ReadUInt32(data, start) != WireProtocol.Magic
                || data[start + 4] != Message
                || data[start + 7] != revision
                || data[start + 6] > MaxOwnerSlot)
                return false;
            int count = data[start + 5];
            if (count < 1 || count > MaxRecords)
                return false;
            int cursor = HeaderSize;
            for (int i = 0; i < count; i++)
            {
                if (cursor > packetLength - RecordFixedSize)
                    return false;
                if (data[start + cursor + 21] != 0 || data[start + cursor + 22] != 0 || data[start + cursor + 23] != 0)
                    return false;
                uint seq = ReadUInt32(data, start + cursor);
                if (seq == 0) return false;
                float x = ReadSingle(data, start + cursor + 4);
                float y = ReadSingle(data, start + cursor + 8);
                float z = ReadSingle(data, start + cursor + 12);
                float rotZ = ReadSingle(data, start + cursor + 16);
                if (!IsValidCoordinate(x) || !IsValidCoordinate(y) || !IsValidCoordinate(z) || !IsFinite(rotZ))
                    return false;
                int keyLen = data[start + cursor + 20];
                if (keyLen < 1 || keyLen > MaxKeyBytes)
                    return false;
                int keyOffset = cursor + RecordFixedSize;
                if (keyOffset > packetLength - keyLen)
                    return false;
                if (!IsValidStableKeyBytes(data, start + keyOffset, keyLen))
                    return false;
                cursor = keyOffset + keyLen;
            }
            return cursor == packetLength;
        }

        public static bool TryRead(byte[] data, byte revision, out byte ownerSlot, out Record[] records)
        {
            ownerSlot = 0;
            records = null;
            if (!Validate(data, revision))
                return false;
            int count = data[5];
            Record[] list = new Record[count];
            int decoded;
            if (!TryReadInto(data, revision, list, out ownerSlot, out decoded) || decoded != count)
                return false;
            records = list;
            return true;
        }

        public static bool TryReadInto(byte[] data, byte revision, Record[] destination,
            out byte ownerSlot, out int count)
        {
            ownerSlot = 0;
            count = 0;
            if (destination == null || !Validate(data, revision))
                return false;
            int recordCount = data[5];
            if (destination.Length < recordCount)
                return false;
            int cursor = HeaderSize;
            for (int i = 0; i < recordCount; i++)
            {
                int keyLen = data[cursor + 20];
                int keyOffset = cursor + RecordFixedSize;
                Record record;
                record.eventSeq = ReadUInt32(data, cursor);
                record.x = ReadSingle(data, cursor + 4);
                record.y = ReadSingle(data, cursor + 8);
                record.z = ReadSingle(data, cursor + 12);
                record.rotZ = ReadSingle(data, cursor + 16);
                record.stableKey = DecodeAsciiKey(data, keyOffset, keyLen);
                destination[i] = record;
                cursor = keyOffset + keyLen;
            }
            ownerSlot = data[6];
            count = recordCount;
            return true;
        }

        private static string DecodeAsciiKey(byte[] data, int offset, int length)
        {
            // 内置默认键直接复用静态字符串常量，避免热路径重复分配 string。
            if (length == DefaultItemPoofKey.Length && MatchesAscii(data, offset, DefaultItemPoofKey))
                return DefaultItemPoofKey;
            char[] chars = new char[length];
            for (int i = 0; i < length; i++)
                chars[i] = (char)data[offset + i];
            return new string(chars);
        }

        private static bool MatchesAscii(byte[] data, int offset, string expected)
        {
            for (int i = 0; i < expected.Length; i++)
                if (data[offset + i] != (byte)expected[i])
                    return false;
            return true;
        }

        private static void WriteUInt32(byte[] data, int offset, uint value)
        {
            data[offset] = (byte)value;
            data[offset + 1] = (byte)(value >> 8);
            data[offset + 2] = (byte)(value >> 16);
            data[offset + 3] = (byte)(value >> 24);
        }

        private static uint ReadUInt32(byte[] data, int offset)
        {
            return (uint)data[offset]
                | ((uint)data[offset + 1] << 8)
                | ((uint)data[offset + 2] << 16)
                | ((uint)data[offset + 3] << 24);
        }

        private static void WriteSingle(byte[] data, int offset, float value)
        {
            FloatBits bits = new FloatBits();
            bits.Value = value;
            WriteUInt32(data, offset, bits.Bits);
        }

        private static float ReadSingle(byte[] data, int offset)
        {
            FloatBits bits = new FloatBits();
            bits.Bits = ReadUInt32(data, offset);
            return bits.Value;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const int CompatWorldPointVfxQueueLimit = 32;

        private sealed class CompatWorldPointVfxState
        {
            public readonly CompatWorldPointVfxWire.Record[] compatWorldPointVfxQueue
                = new CompatWorldPointVfxWire.Record[CompatWorldPointVfxQueueLimit];
            public readonly CompatWorldPointVfxWire.Record[] compatWorldPointVfxSendScratch
                = new CompatWorldPointVfxWire.Record[CompatWorldPointVfxWire.MaxRecords];
            public readonly CompatWorldPointVfxWire.Record[] compatWorldPointVfxRecvScratch
                = new CompatWorldPointVfxWire.Record[CompatWorldPointVfxWire.MaxRecords];
            public readonly CompatWorldPointVfxDeduplicator compatWorldPointVfxDedup
                = new CompatWorldPointVfxDeduplicator();

            public int compatWorldPointVfxQueueHead;
            public int compatWorldPointVfxQueueCount;
            public uint compatWorldPointVfxNextSeq;
            public bool compatWorldPointVfxDefaultRegistered;

            public long compatWorldPointVfxCaptured;
            public long compatWorldPointVfxSuppressed;
            public long compatWorldPointVfxUnregistered;
            public long compatWorldPointVfxQueueFull;
            public long compatWorldPointVfxSent;
            public long compatWorldPointVfxSendFailed;
            public long compatWorldPointVfxSendNotConnected;
            public long compatWorldPointVfxReceived;
            public long compatWorldPointVfxReplayed;
            public long compatWorldPointVfxRejected;
            public long compatWorldPointVfxOwnSlot;
            public long compatWorldPointVfxDuplicate;
            public long compatWorldPointVfxReplayFailures;
        }

        private readonly CompatWorldPointVfxState pointVfx = new CompatWorldPointVfxState();


        private static bool compatWorldPointVfxHooksReady;
        internal static MethodInfo compatWorldPointVfxTargetMethod;

        private void InstallCompatWorldPointVfxHooks(Harmony harmony)
        {
            compatWorldPointVfxHooksReady = false;
            pointVfx.compatWorldPointVfxDefaultRegistered = false;
            MethodInfo poof = AccessTools.Method(typeof(LootEngine), "DoDefaultItemPoof",
                new Type[] { typeof(Vector2), typeof(bool), typeof(bool) });
            if (poof == null)
                throw new MissingMemberException("LootEngine.DoDefaultItemPoof(Vector2,bool,bool)");
            compatWorldPointVfxTargetMethod = poof;
            // 仅挂载无 __state 的 Postfix，绝不全局拦截 UnityEngine.Object.Instantiate。
            harmony.Patch(poof,
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompatWorldPointVfxDoDefaultItemPoofPostfix"));
            compatWorldPointVfxHooksReady = true;
            LogBoth("[compat-world-vfx] hooks ready target=LootEngine.DoDefaultItemPoof opcode=0x3F");
        }

        private void EnsureDefaultCompatWorldPointVfxRegistered()
        {
            if (pointVfx.compatWorldPointVfxDefaultRegistered) return;
            GameObject existing;
            if (CompatApi.WorldPointVfxResolver.TryResolvePrefab(CompatWorldPointVfxWire.DefaultItemPoofKey, out existing))
            {
                pointVfx.compatWorldPointVfxDefaultRegistered = true;
                return;
            }
            GameObject prefab = ResourceCache.Acquire(CompatWorldPointVfxWire.DefaultItemPoofResourcePath) as GameObject;
            if (prefab != null)
            {
                CompatApi.RegisterWorldPointVfx(CompatWorldPointVfxWire.DefaultItemPoofKey, prefab);
                pointVfx.compatWorldPointVfxDefaultRegistered = true;
            }
        }

        // 绝不抛异常穿透到原生帧。
        public static void CompatWorldPointVfxDoDefaultItemPoofPostfix(Vector2 worldPosition,
            bool ignoreTimeScale, bool muteAudio)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !compatWorldPointVfxHooksReady || !plugin.sessionStarted) return;
            if (CompatWorldPointVfxGuard.ShouldSuppressCapture(
                shadowActionDepth > 0 || shadowEffectDepth > 0,
                nativeExplosionScope != null))
            {
                plugin.pointVfx.compatWorldPointVfxSuppressed++;
                return;
            }
            plugin.EnsureDefaultCompatWorldPointVfxRegistered();
            plugin.CaptureCompatWorldPointVfx(CompatWorldPointVfxWire.DefaultItemPoofKey,
                worldPosition.x, worldPosition.y, worldPosition.y, 0f);
        }

        internal bool CaptureCompatWorldPointVfx(string stableKey, float x, float y, float z, float rotZ)
        {
            if (!sessionStarted) return false;
            if (!hosting && !IsClient) return false;
            if (IsClient && mySlot <= 0) return false;
            if (CompatWorldPointVfxGuard.ShouldSuppressCapture(
                shadowActionDepth > 0 || shadowEffectDepth > 0,
                nativeExplosionScope != null))
            {
                pointVfx.compatWorldPointVfxSuppressed++;
                return false;
            }
            GameObject prefab;
            if (!CompatApi.WorldPointVfxResolver.TryResolvePrefab(stableKey, out prefab))
            {
                pointVfx.compatWorldPointVfxUnregistered++;
                return false;
            }
            CompatWorldPointVfxWire.Record record;
            record.eventSeq = ++pointVfx.compatWorldPointVfxNextSeq;
            if (record.eventSeq == 0) record.eventSeq = ++pointVfx.compatWorldPointVfxNextSeq;
            record.x = x;
            record.y = y;
            record.z = z;
            record.rotZ = rotZ;
            record.stableKey = stableKey;
            if (!CompatWorldPointVfxWire.ValidRecord(record))
            {
                pointVfx.compatWorldPointVfxRejected++;
                return false;
            }
            if (pointVfx.compatWorldPointVfxQueueCount >= CompatWorldPointVfxQueueLimit)
            {
                pointVfx.compatWorldPointVfxQueueHead = (pointVfx.compatWorldPointVfxQueueHead + 1) % CompatWorldPointVfxQueueLimit;
                pointVfx.compatWorldPointVfxQueueCount--;
                pointVfx.compatWorldPointVfxQueueFull++;
            }
            int tail = (pointVfx.compatWorldPointVfxQueueHead + pointVfx.compatWorldPointVfxQueueCount) % CompatWorldPointVfxQueueLimit;
            pointVfx.compatWorldPointVfxQueue[tail] = record;
            pointVfx.compatWorldPointVfxQueueCount++;
            pointVfx.compatWorldPointVfxCaptured++;
            return true;
        }

        private int LocalCompatWorldPointVfxSlot()
        {
            return IsClient ? mySlot : 0;
        }

        private void TickCompatWorldPointVfx()
        {
            if (sessionStarted) TickCompatExploderIndex();
            if (pointVfx.compatWorldPointVfxQueueCount == 0) return;
            if (!sessionStarted || sessionEpoch == 0 || wireSessionId == Guid.Empty
                || (IsClient && (mySlot <= 0 || !HasManualPeer)))
            {
                pointVfx.compatWorldPointVfxSendNotConnected += pointVfx.compatWorldPointVfxQueueCount;
                pointVfx.compatWorldPointVfxQueueHead = 0;
                pointVfx.compatWorldPointVfxQueueCount = 0;
                return;
            }
            int count = pointVfx.compatWorldPointVfxQueueCount < CompatWorldPointVfxWire.MaxRecords
                ? pointVfx.compatWorldPointVfxQueueCount : CompatWorldPointVfxWire.MaxRecords;
            for (int i = 0; i < count; i++)
            {
                pointVfx.compatWorldPointVfxSendScratch[i] = pointVfx.compatWorldPointVfxQueue[pointVfx.compatWorldPointVfxQueueHead];
                pointVfx.compatWorldPointVfxQueue[pointVfx.compatWorldPointVfxQueueHead] = default(CompatWorldPointVfxWire.Record);
                pointVfx.compatWorldPointVfxQueueHead = (pointVfx.compatWorldPointVfxQueueHead + 1) % CompatWorldPointVfxQueueLimit;
                pointVfx.compatWorldPointVfxQueueCount--;
            }
            byte[] packet = CompatWorldPointVfxWire.Build((byte)LocalCompatWorldPointVfxSlot(),
                pointVfx.compatWorldPointVfxSendScratch, 0, count, ProtocolRevision);
            if (packet == null)
            {
                pointVfx.compatWorldPointVfxSendFailed += count;
                return;
            }
            if (IsClient)
            {
                SendResult result = TrySendWorldPacketToPeer(packet, manualPeer);
                if (result != SendResult.Sent && result != SendResult.BufferConsumed)
                {
                    pointVfx.compatWorldPointVfxSendFailed += count;
                    return;
                }
            }
            else if (!BroadcastWorldPacket(packet))
            {
                pointVfx.compatWorldPointVfxSendNotConnected += count;
                return;
            }
            pointVfx.compatWorldPointVfxSent += count;
        }

        private void HandleCompatWorldPointVfx(byte[] data)
        {
            if (!IsClient) return;
            byte ownerSlot;
            int count;
            if (!CompatWorldPointVfxWire.TryReadInto(data, ProtocolRevision,
                pointVfx.compatWorldPointVfxRecvScratch, out ownerSlot, out count))
            {
                pointVfx.compatWorldPointVfxRejected++;
                return;
            }
            if (ownerSlot == mySlot)
            {
                pointVfx.compatWorldPointVfxOwnSlot += count;
                return;
            }
            if (!AcceptCompatVisualOrigin(ownerSlot, null)) return;
            ReplayCompatWorldPointVfxBatch(pointVfx.compatWorldPointVfxRecvScratch, count, ownerSlot);
        }

        private void HandleCompatWorldPointVfxUplink(byte[] data, Peer connection)
        {
            if (!hosting || IsClient || connection == null) return;
            byte ownerSlot;
            int count;
            if (!CompatWorldPointVfxWire.TryReadInto(data, ProtocolRevision,
                pointVfx.compatWorldPointVfxRecvScratch, out ownerSlot, out count))
            {
                pointVfx.compatWorldPointVfxRejected++;
                return;
            }
            if (!AcceptCompatVisualOrigin(ownerSlot, connection))
            {
                pointVfx.compatWorldPointVfxRejected++;
                return;
            }
            uint binding = currentEnvelopeBinding;
            if (ReplayCompatWorldPointVfxBatch(pointVfx.compatWorldPointVfxRecvScratch, count, ownerSlot) > 0)
                RelayCompatVisual(data, connection, binding);
        }

        internal int ReplayCompatWorldPointVfxBatch(CompatWorldPointVfxWire.Record[] records, int count, byte ownerSlot)
        {
            if (records == null || count <= 0) return 0;
            EnsureDefaultCompatWorldPointVfxRegistered();
            int replayedNow = 0;
            for (int i = 0; i < count; i++)
            {
                CompatWorldPointVfxWire.Record record = records[i];
                pointVfx.compatWorldPointVfxReceived++;
                if (!pointVfx.compatWorldPointVfxDedup.TryAccept(ownerSlot, record.eventSeq))
                {
                    pointVfx.compatWorldPointVfxDuplicate++;
                    continue;
                }
                GameObject prefab;
                if (!CompatApi.WorldPointVfxResolver.TryResolvePrefab(record.stableKey, out prefab))
                {
                    pointVfx.compatWorldPointVfxUnregistered++;
                    continue;
                }
                CompatWorldPointVfxGuard.BeginReplay();
                try
                {
                    // 纯视觉回放：绝不执行物品回调或游戏玩法逻辑；深度守卫防二次转发。
                    SpawnManager.SpawnVFX(prefab,
                        new Vector3(record.x, record.y, record.z),
                        Quaternion.Euler(0f, 0f, record.rotZ));
                    pointVfx.compatWorldPointVfxReplayed++;
                    replayedNow++;
                }
                catch (Exception)
                {
                    pointVfx.compatWorldPointVfxReplayFailures++;
                }
                finally
                {
                    CompatWorldPointVfxGuard.EndReplay();
                }
            }
            return replayedNow;
        }

        private void ResetCompatWorldPointVfxState(bool clearDedup)
        {
            if (clearDedup)
            {
                pointVfx.compatWorldPointVfxDedup.Reset();
                compatExploderVfxGate.ClearReceiver();
                for (int slot = 0; slot < compatVisualBindings.Length; ++slot)
                    compatAttachedVfxRelay.ResetSlot(slot);
                Array.Clear(compatVisualBindings, 0, compatVisualBindings.Length);
            }
            pointVfx.compatWorldPointVfxSendNotConnected += pointVfx.compatWorldPointVfxQueueCount;
            for (int i = 0; i < CompatWorldPointVfxQueueLimit; i++)
                pointVfx.compatWorldPointVfxQueue[i] = default(CompatWorldPointVfxWire.Record);
            pointVfx.compatWorldPointVfxQueueHead = 0;
            pointVfx.compatWorldPointVfxQueueCount = 0;
        }

        internal void ClearCompatWorldPointVfxSlot(int slot)
        {
            pointVfx.compatWorldPointVfxDedup.ResetSlot(slot);
            if (slot >= 0 && slot < compatVisualBindings.Length) compatVisualBindings[slot] = 0;
        }
    }
}
