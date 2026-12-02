using System;

namespace EtgMultiplayer
{
    // #368：通用「敌人具名 VFX」事件通道（加法型，主机 → 全体，Event/ReliableNoNagle）。
    //
    // 原生 `AIAnimator.PlayVfx/StopVfx` 按名字驱动 `OtherVFX` 同名池、子动画器与屏幕震动
    // （`decompiled/AIAnimator.cs:923-986`），对所有敌人通用。客机副本不跑行为，行为脚本调的
    // PlayVfx（ShootBehavior 的 Tell/Charge/Fire、SpinAttack、Summon……）在客机上一条都不出现；
    // 动画帧事件（`tk2dSpriteAnimator` 的 eventVfx/eventStopVfx）也由主机转发，客机副本在同一批
    // 敌人上让位，不再自己触发（判据见 `EtgMultiplayerEnemyVfx.cs`）。
    //
    // 布局（真源就是本文件，tests/EnemyVfxWireTests.cs 离线复算）：
    //   头 12B：[0..3] magic | [4] 0xD1 | [5] count（1..MaxRecords）| [6] 保留 0 | [7] revision
    //           | [8..11] 批次序号 u32（非 0，发送端单调）
    //   记录 36B：id u16@0 | kind u8@2（1 播 / 2 停 / 3 死亡清空）| flags u8@3 | 名字 FNV-1a u32@4
    //           （kind=3 为 0，其余非 0）| 主机毫秒 u32@8 | 位置 f32×2@12 | 法线 f32×2@20 | 速度 f32×2@28
    //   flags bit0-3 只允许 kind=1：bit0 原调用给的世界位置 / bit1 法线 / bit2 速度 /
    //   bit3 「相对目标动画器变换的偏移」（原调用没给位置、名字只命中无挂点的池时，主机按原生
    //   `specRigidbody.UnitCenter` 算出的落点减去该动画器的位置；与 bit0 互斥，共用位置字段）。
    //   flags bit4-6 三种 kind 都可带：调用打在根动画器 ChildAnimator 链的第几层（0 = 根本身，最多 7）；
    //   bit7 保留为 0。没有标志位的向量字段必须逐字节为 0。
    // 名字只传哈希：客机按副本自己的 `OtherVFX/OtherScreenShake` 名字（含子动画器链）反查，
    // 撞名或查不到就不播，不猜。
    public static class EnemyVfxWire
    {
        public const byte Message = 0xD1;
        public const int HeaderSize = 12;
        public const int RecordSize = 36;
        public const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;
        public const byte Play = 1, Stop = 2, KillAll = 3;
        public const byte HasPosition = 1, HasNormal = 2, HasVelocity = 4, HasRootOffset = 8;
        public const byte FlagMask = HasPosition | HasNormal | HasVelocity | HasRootOffset;
        public const byte ChainMask = 0x70;
        public const int ChainShift = 4;
        public const int ChainMax = 7;
        public const float VectorBound = 100000f;

        public struct Record
        {
            public ushort id;
            public byte kind;
            public byte flags;
            public uint nameHash;
            public uint hostMillis;
            public float positionX, positionY;
            public float normalX, normalY;
            public float velocityX, velocityY;
        }

        public static uint HashName(string name)
        {
            if (String.IsNullOrEmpty(name)) return 0u;
            uint hash = 2166136261u;
            for (int i = 0; i < name.Length; i++)
            {
                hash ^= name[i];
                hash *= 16777619u;
            }
            // 0 是「无名字」的保留值；真名字撞到 0 时折到 1，两端算法一致。
            return hash == 0u ? 1u : hash;
        }

        public static int ChainDepth(byte flags)
        {
            return (flags & ChainMask) >> ChainShift;
        }

        public static byte WithChainDepth(byte flags, int depth)
        {
            if (depth < 0 || depth > ChainMax) throw new ArgumentOutOfRangeException("depth");
            return (byte)((flags & ~ChainMask) | (depth << ChainShift));
        }

        public static byte[] Build(Record[] records, int start, int count, uint sequence, byte revision)
        {
            if (records == null || count <= 0 || count > MaxRecords || start < 0
                || start + count > records.Length || sequence == 0u) return null;
            byte[] data = new byte[HeaderSize + RecordSize * count];
            ProjectileWire.WriteUInt32(data, 0, WireProtocol.Magic);
            data[4] = Message;
            data[5] = (byte)count;
            data[6] = 0;
            data[7] = revision;
            ProjectileWire.WriteUInt32(data, 8, sequence);
            for (int i = 0; i < count; i++)
            {
                Record record = records[start + i];
                if (!ValidRecord(record)) return null;
                int at = HeaderSize + i * RecordSize;
                ProjectileWire.WriteUInt16(data, at, record.id);
                data[at + 2] = record.kind;
                data[at + 3] = record.flags;
                ProjectileWire.WriteUInt32(data, at + 4, record.nameHash);
                ProjectileWire.WriteUInt32(data, at + 8, record.hostMillis);
                ProjectileWire.WriteSingle(data, at + 12, record.positionX);
                ProjectileWire.WriteSingle(data, at + 16, record.positionY);
                ProjectileWire.WriteSingle(data, at + 20, record.normalX);
                ProjectileWire.WriteSingle(data, at + 24, record.normalY);
                ProjectileWire.WriteSingle(data, at + 28, record.velocityX);
                ProjectileWire.WriteSingle(data, at + 32, record.velocityY);
            }
            return data;
        }

        public static bool Valid(byte[] data, byte revision)
        {
            return ValidRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            if (data == null || packetLength < HeaderSize + RecordSize
                || BitConverter.ToUInt32(data, packetOffset + 0) != WireProtocol.Magic || data[packetOffset + 4] != Message
                || data[packetOffset + 6] != 0 || data[packetOffset + 7] != revision || BitConverter.ToUInt32(data, packetOffset + 8) == 0u) return false;
            int count = data[packetOffset + 5];
            if (count < 1 || count > MaxRecords || packetLength != HeaderSize + RecordSize * count) return false;
            for (int i = 0; i < count; i++)
            {
                Record record;
                if (!TryReadRange(data, packetOffset, packetLength, i, out record) || !ValidRecord(record)) return false;
            }
            return true;
        }

        public static int Count(byte[] data) { return data[5]; }
        public static uint ReadSequence(byte[] data) { return BitConverter.ToUInt32(data, 8); }

        public static bool TryRead(byte[] data, int index, out Record record)
        {
            return TryReadRange(data, 0, data == null ? 0 : data.Length, index, out record);
        }

        private static bool TryReadRange(byte[] data, int packetOffset, int packetLength, int index, out Record record)
        {
            record = new Record();
            if (data == null || index < 0) return false;
            int at = HeaderSize + index * RecordSize;
            if (at + RecordSize > packetLength) return false;
            record.id = BitConverter.ToUInt16(data, packetOffset + at);
            record.kind = data[packetOffset + at + 2];
            record.flags = data[packetOffset + at + 3];
            record.nameHash = BitConverter.ToUInt32(data, packetOffset + at + 4);
            record.hostMillis = BitConverter.ToUInt32(data, packetOffset + at + 8);
            record.positionX = BitConverter.ToSingle(data, packetOffset + at + 12);
            record.positionY = BitConverter.ToSingle(data, packetOffset + at + 16);
            record.normalX = BitConverter.ToSingle(data, packetOffset + at + 20);
            record.normalY = BitConverter.ToSingle(data, packetOffset + at + 24);
            record.velocityX = BitConverter.ToSingle(data, packetOffset + at + 28);
            record.velocityY = BitConverter.ToSingle(data, packetOffset + at + 32);
            return true;
        }

        public static bool ValidRecord(Record record)
        {
            if ((record.flags & ~(FlagMask | ChainMask)) != 0) return false;
            int vectors = record.flags & FlagMask;
            if (record.kind == Play)
            {
                if (record.nameHash == 0u) return false;
                if ((record.flags & HasPosition) != 0 && (record.flags & HasRootOffset) != 0) return false;
            }
            else if (record.kind == Stop)
            {
                if (vectors != 0 || record.nameHash == 0u) return false;
            }
            else if (record.kind == KillAll)
            {
                if (vectors != 0 || record.nameHash != 0u) return false;
            }
            else return false;
            byte position = (byte)(HasPosition | HasRootOffset);
            return Pair((record.flags & position) != 0, record.positionX, record.positionY)
                && Pair((record.flags & HasNormal) != 0, record.normalX, record.normalY)
                && Pair((record.flags & HasVelocity) != 0, record.velocityX, record.velocityY);
        }

        // 有标志位的向量必须是有界有限值；没有标志位的向量必须逐字节为 0（不是 -0f，不是 NaN）。
        private static bool Pair(bool present, float x, float y)
        {
            if (!present) return Zero(x) && Zero(y);
            return Finite(x) && Finite(y);
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= VectorBound;
        }

        private static bool Zero(float value)
        {
            return value == 0f && float.IsPositiveInfinity(1f / value);
        }
    }
}
