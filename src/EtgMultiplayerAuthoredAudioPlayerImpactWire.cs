using System;
using System.Text;

namespace EtgMultiplayer
{
    // #250：玩家弹 impact one-shot 事件的 wire 形状（Unity-free，离线 harness 可直接编译）。
    // 头 12B：Magic u32 | opcode u8 | ownerSlot u8 | count u8 | revision u8 | generation u16 | reserved u16=0
    // 记录 72B：shotId u32 | ordinal u16 | nameLen u8 | flags u8=0 | sourceMillis u32 | x,y,z f32 | token[48]
    internal struct PlayerImpactAudioRecord
    {
        internal uint shotId;
        internal ushort ordinal;
        internal uint sourceMillis;
        internal float x, y, z;
        internal string token;
    }

    internal struct PlayerImpactAudioPacket
    {
        internal byte ownerSlot;
        internal ushort generation;
        internal PlayerImpactAudioRecord[] records;
    }

    internal static class PlayerImpactAudioWire
    {
        // sisyphus S1 分配：0xC9（State/UnreliableNoDelay，无 ACK、不重传）。
        internal const byte Message = 0xC9;
        internal const int HeaderSize = 12;
        internal const int RecordSize = 72;
        internal const int MaxRecords = 15;
        internal const int TokenMax = 48;
        internal const int MaxOwnerSlot = 3;
        private const int TokenOffset = 24;
        private const uint Magic = 0x4D475445; // "ETGM" LE

        private static bool IsTokenChar(char value)
        {
            return (value >= 'a' && value <= 'z') || (value >= 'A' && value <= 'Z')
                || (value >= '0' && value <= '9') || value == '_';
        }

        private static bool IsTokenByte(byte value)
        {
            return IsTokenChar((char)value);
        }

        // 原生名恒为 "Play_WPN_" + <token> + "_impact_01"（decompiled/Projectile.cs:1979/:1987/:2182）。
        // 只接受该常量形状；token 字符集 [A-Za-z0-9_]，长度 1..TokenMax。
        internal static bool TryExtractToken(string eventName, out string token)
        {
            token = null;
            if (string.IsNullOrEmpty(eventName)) return false;
            const string prefix = "Play_WPN_";
            const string suffix = "_impact_01";
            if (!eventName.StartsWith(prefix, StringComparison.Ordinal)
                || !eventName.EndsWith(suffix, StringComparison.Ordinal)) return false;
            int length = eventName.Length - prefix.Length - suffix.Length;
            if (length <= 0 || length > TokenMax) return false;
            for (int i = 0; i < length; i++)
                if (!IsTokenChar(eventName[prefix.Length + i])) return false;
            token = eventName.Substring(prefix.Length, length);
            return true;
        }

        internal static string BuildEventName(string token)
        {
            return "Play_WPN_" + token + "_impact_01";
        }

        // 只做常量形状判断（用于把"非 impact 名"与"impact 名但 token 非法"分开统计）。
        internal static bool HasImpactNameShape(string eventName)
        {
            if (string.IsNullOrEmpty(eventName)) return false;
            const string prefix = "Play_WPN_";
            const string suffix = "_impact_01";
            return eventName.StartsWith(prefix, StringComparison.Ordinal)
                && eventName.EndsWith(suffix, StringComparison.Ordinal);
        }

        internal static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        // generation 比较：有符号差 wrap-safe（先例 src/EtgMultiplayerProjectiles.cs:1213-1216）。
        internal static int SignedGenerationDelta(ushort newer, ushort older)
        {
            return unchecked((short)(newer - older));
        }

        internal static byte[] Encode(byte ownerSlot, ushort generation, PlayerImpactAudioRecord[] records,
            int start, int count, byte revision)
        {
            if (records == null || start < 0 || count <= 0 || count > MaxRecords
                || start > records.Length - count || ownerSlot > MaxOwnerSlot) return null;
            byte[] packet = new byte[HeaderSize + count * RecordSize];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = Message;
            packet[5] = ownerSlot;
            packet[6] = (byte)count;
            packet[7] = revision;
            packet[8] = (byte)generation;
            packet[9] = (byte)(generation >> 8);
            packet[10] = 0;
            packet[11] = 0;
            for (int i = 0; i < count; i++)
            {
                PlayerImpactAudioRecord record = records[start + i];
                if (record.shotId == 0 || string.IsNullOrEmpty(record.token)
                    || record.token.Length > TokenMax) return null;
                for (int n = 0; n < record.token.Length; n++)
                    if (!IsTokenChar(record.token[n])) return null;
                int o = HeaderSize + i * RecordSize;
                Array.Copy(BitConverter.GetBytes(record.shotId), 0, packet, o, 4);
                packet[o + 4] = (byte)record.ordinal;
                packet[o + 5] = (byte)(record.ordinal >> 8);
                packet[o + 6] = (byte)record.token.Length;
                packet[o + 7] = 0;
                Array.Copy(BitConverter.GetBytes(record.sourceMillis), 0, packet, o + 8, 4);
                Array.Copy(BitConverter.GetBytes(record.x), 0, packet, o + 12, 4);
                Array.Copy(BitConverter.GetBytes(record.y), 0, packet, o + 16, 4);
                Array.Copy(BitConverter.GetBytes(record.z), 0, packet, o + 20, 4);
                for (int n = 0; n < record.token.Length; n++)
                    packet[o + TokenOffset + n] = (byte)record.token[n];
            }
            return packet;
        }

        internal static bool Validate(byte[] data, byte revision)
        {
            return Validate(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool Validate(byte[] data, int offset, int length, byte revision)
        {
            PlayerImpactAudioPacket packet;
            return TryRead(data, offset, length, revision, false, out packet);
        }

        internal static bool TryRead(byte[] data, byte revision, out PlayerImpactAudioPacket packet)
        {
            return TryRead(data, 0, data == null ? 0 : data.Length, revision, true, out packet);
        }

        private static bool TryRead(byte[] data, int offset, int length, byte revision, bool materialize,
            out PlayerImpactAudioPacket packet)
        {
            packet = default(PlayerImpactAudioPacket);
            if (data == null || offset < 0 || length < HeaderSize + RecordSize
                || length > HeaderSize + MaxRecords * RecordSize || offset > data.Length - length) return false;
            if (BitConverter.ToUInt32(data, offset) != Magic || data[offset + 4] != Message) return false;
            int count = data[offset + 6];
            if (count <= 0 || count > MaxRecords) return false;
            if (data[offset + 7] != revision || data[offset + 10] != 0 || data[offset + 11] != 0) return false;
            if (data[offset + 5] > MaxOwnerSlot) return false;
            if (length != HeaderSize + count * RecordSize) return false;
            PlayerImpactAudioRecord[] records = materialize ? new PlayerImpactAudioRecord[count] : null;
            for (int i = 0; i < count; i++)
            {
                int o = offset + HeaderSize + i * RecordSize;
                // exact shape gate：flags 与 reserved 必须 0，token 尾部必须 NUL 填充。
                if (data[o + 7] != 0) return false;
                int nameLen = data[o + 6];
                if (nameLen <= 0 || nameLen > TokenMax) return false;
                uint shotId = BitConverter.ToUInt32(data, o);
                if (shotId == 0) return false;
                float x = BitConverter.ToSingle(data, o + 12);
                float y = BitConverter.ToSingle(data, o + 16);
                float z = BitConverter.ToSingle(data, o + 20);
                if (!IsFinite(x) || !IsFinite(y) || !IsFinite(z)) return false;
                for (int n = 0; n < nameLen; n++)
                    if (!IsTokenByte(data[o + TokenOffset + n])) return false;
                for (int n = nameLen; n < TokenMax; n++)
                    if (data[o + TokenOffset + n] != 0) return false;
                if (materialize)
                    records[i] = new PlayerImpactAudioRecord { shotId = shotId,
                        ordinal = (ushort)(data[o + 4] | (data[o + 5] << 8)),
                        sourceMillis = BitConverter.ToUInt32(data, o + 8), x = x, y = y, z = z,
                        token = Encoding.ASCII.GetString(data, o + TokenOffset, nameLen) };
            }
            packet.ownerSlot = data[offset + 5];
            packet.generation = (ushort)(data[offset + 8] | (data[offset + 9] << 8));
            packet.records = records;
            return true;
        }
    }
}
