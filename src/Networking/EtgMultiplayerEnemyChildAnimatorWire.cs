using System;
using System.Globalization;

namespace EtgMultiplayer
{
    // #369：通用「敌人子动画器」状态通道（加法型，主机 → 全体，State/UnreliableNoDelay）。
    //
    // 敌人身上根以外的 `tk2dSpriteAnimator`（AIAnimator 的 ChildAnimator 链，以及独立的子动画器）在
    // 客机副本上不会动：副本的 MonoBehaviour 全部关掉，根 0x10 只贴根动画器（`liveAnim.Play` 不经
    // AIAnimator，不会递归到 ChildAnimator）。本通道按「槽位」逐个同步这些子动画器的 clip、帧、
    // 播放/可见/翻转位与局部变换。
    //
    // 槽位表两端各自从同一个预制体算出（`BuildEnemyChildTable`）：按层级顺序枚举根以外的
    // 子动画器，路径是相对 AIActor 的 `转义名字#同名序号/…`。线上只传槽位号与路径哈希，接收端用本端
    // 槽位表交叉校验，对不上就丢。运行时挂上去的对象（具名 VFX 池实例等）不在预制体里，天然排除。
    //
    // 布局（真源就是本文件，tests/EnemyChildAnimatorWireTests.cs 离线复算）：
    //   头 8B：[0..3] magic | [4] 0xD2 | [5] count（1..MaxRecords）| [6] revision | [7] 保留 0
    //   记录 44B：id u16@0 | slot u8@2 | flags u8@3 | 路径 FNV-1a u32@4（非 0）
    //           | clip 名 FNV-1a u32@8（有 clip 时非 0，否则 0）| clip 下标 u16@12 | 帧 u8@14 | 播放代次 u8@15
    //           | 局部位置 x/y/z i16@16/18/20（×16）| rotZ i16@22（度 ×100，折到 ±180）
    //           | scale x/y i16@24/26（×1000）| seq u32@28（逐槽位单调，非 0）| ClipFps f32@32
    //           | HeightOffGround f32@36 | _EmissivePower f32@40（材质无该属性时为 0）
    //   flags：bit0 有 clip / bit1 可见 / bit2 FlipX / bit3 正在播放 / bit4 有局部变换 / bit5 死亡窗口内
    //          （身体已经离开活体表，取自死亡表）；bit6 节点在层级中激活 / bit7 发光材质使用原生覆盖模式。没有 clip 时 clip 名、下标、帧都必须为 0；
    //          没有局部变换时六个变换字段都必须为 0。播放代次在同一 Once 剪辑重新开始时递增，
    //          随心跳保留，丢掉首次重播包也能在下一条状态恢复；不是可靠事件计数。
    public static class EnemyChildAnimatorWire
    {
        public const byte Message = 0xD2;
        public const int HeaderSize = 8;
        public const int RecordSize = 44;
        public const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;
        public const int MaxSlots = 16;
        public const byte HasClip = 1, Visible = 2, FlipX = 4, Playing = 8, HasTransform = 16, Dying = 32, Active = 64, EmissiveOverride = 128;
        public const float PositionScale = 16f;
        public const float RotationScale = 100f;
        public const float ScaleScale = 1000f;

        public struct Record
        {
            public ushort id;
            public byte slot;
            public byte flags;
            public uint pathHash;
            public uint clipHash;
            public ushort clipIndex;
            public byte frame, generation;
            public short x, y, z;
            public short rotation;
            public short scaleX, scaleY;
            public uint seq;
            public float clipFps;
            public float height, emissivePower;
        }

        // UTF-16 码元的 FNV-1a 32 位；0 留给「无」，真文本撞到 0 时折到 1，两端一致。
        public static uint HashText(string text)
        {
            if (String.IsNullOrEmpty(text)) return 0u;
            uint hash = 2166136261u;
            for (int i = 0; i < text.Length; i++)
            {
                hash ^= text[i];
                hash *= 16777619u;
            }
            return hash == 0u ? 1u : hash;
        }

        // 名字中的 /、#、%、空格等均先转义；序号永远写在最后，空名字也可往返。
        public static string PathSegment(string name, int ordinal)
        {
            if (name == null || ordinal < 0) throw new ArgumentOutOfRangeException();
            return Uri.EscapeDataString(name) + "#" + ordinal.ToString(CultureInfo.InvariantCulture);
        }

        public static bool TryPathSegment(string segment, out string name, out int ordinal)
        {
            name = null;
            ordinal = 0;
            if (segment == null) return false;
            int mark = segment.LastIndexOf('#');
            if (mark < 0 || !Int32.TryParse(segment.Substring(mark + 1), NumberStyles.None,
                CultureInfo.InvariantCulture, out ordinal) || ordinal < 0) return false;
            name = Uri.UnescapeDataString(segment.Substring(0, mark));
            // 拒绝非规范转义，不能把一个名字错认成另一个路径。
            return PathSegment(name, ordinal) == segment;
        }

        public static short QuantizePosition(float value) { return Clamp16(value * PositionScale); }
        public static float DequantizePosition(short value) { return value / PositionScale; }
        public static short QuantizeScale(float value) { return Clamp16(value * ScaleScale); }
        public static float DequantizeScale(short value) { return value / ScaleScale; }

        public static short QuantizeRotation(float degrees)
        {
            if (float.IsNaN(degrees) || float.IsInfinity(degrees)) return 0;
            float folded = degrees % 360f;
            if (folded > 180f) folded -= 360f;
            if (folded <= -180f) folded += 360f;
            return Clamp16(folded * RotationScale);
        }

        public static float DequantizeRotation(short value) { return value / RotationScale; }

        private static short Clamp16(float value)
        {
            if (float.IsNaN(value)) return 0;
            double rounded = Math.Round((double)value, MidpointRounding.AwayFromZero);
            if (rounded > short.MaxValue) return short.MaxValue;
            if (rounded < short.MinValue) return short.MinValue;
            return (short)rounded;
        }

        // seq 逐槽位单调；按 u32 半区间判新，回绕后仍然成立。
        public static bool IsNewer(uint candidate, uint current)
        {
            return candidate != current && (int)(candidate - current) > 0;
        }

        public static byte[] Build(Record[] records, int start, int count, byte revision)
        {
            if (records == null || count <= 0 || count > MaxRecords || start < 0
                || start + count > records.Length) return null;
            byte[] data = new byte[HeaderSize + RecordSize * count];
            // 复用既有小端 writer；每条记录只写入返回的数据报，不再生成字段临时数组。
            ProjectileWire.WriteUInt32(data, 0, WireProtocol.Magic);
            data[4] = Message;
            data[5] = (byte)count;
            data[6] = revision;
            data[7] = 0;
            for (int i = 0; i < count; i++)
            {
                Record record = records[start + i];
                if (!ValidRecord(record)) return null;
                int at = HeaderSize + i * RecordSize;
                ProjectileWire.WriteUInt16(data, at, record.id);
                data[at + 2] = record.slot;
                data[at + 3] = record.flags;
                ProjectileWire.WriteUInt32(data, at + 4, record.pathHash);
                ProjectileWire.WriteUInt32(data, at + 8, record.clipHash);
                ProjectileWire.WriteUInt16(data, at + 12, record.clipIndex);
                data[at + 14] = record.frame;
                data[at + 15] = record.generation;
                ProjectileWire.WriteUInt16(data, at + 16, unchecked((ushort)record.x));
                ProjectileWire.WriteUInt16(data, at + 18, unchecked((ushort)record.y));
                ProjectileWire.WriteUInt16(data, at + 20, unchecked((ushort)record.z));
                ProjectileWire.WriteUInt16(data, at + 22, unchecked((ushort)record.rotation));
                ProjectileWire.WriteUInt16(data, at + 24, unchecked((ushort)record.scaleX));
                ProjectileWire.WriteUInt16(data, at + 26, unchecked((ushort)record.scaleY));
                ProjectileWire.WriteUInt32(data, at + 28, record.seq);
                ProjectileWire.WriteSingle(data, at + 32, record.clipFps);
                ProjectileWire.WriteSingle(data, at + 36, record.height);
                ProjectileWire.WriteSingle(data, at + 40, record.emissivePower);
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
                || data[packetOffset + 6] != revision || data[packetOffset + 7] != 0) return false;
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
            record.slot = data[packetOffset + at + 2];
            record.flags = data[packetOffset + at + 3];
            record.pathHash = BitConverter.ToUInt32(data, packetOffset + at + 4);
            record.clipHash = BitConverter.ToUInt32(data, packetOffset + at + 8);
            record.clipIndex = BitConverter.ToUInt16(data, packetOffset + at + 12);
            record.frame = data[packetOffset + at + 14];
            record.generation = data[packetOffset + at + 15];
            record.x = BitConverter.ToInt16(data, packetOffset + at + 16);
            record.y = BitConverter.ToInt16(data, packetOffset + at + 18);
            record.z = BitConverter.ToInt16(data, packetOffset + at + 20);
            record.rotation = BitConverter.ToInt16(data, packetOffset + at + 22);
            record.scaleX = BitConverter.ToInt16(data, packetOffset + at + 24);
            record.scaleY = BitConverter.ToInt16(data, packetOffset + at + 26);
            record.seq = BitConverter.ToUInt32(data, packetOffset + at + 28);
            record.clipFps = ProjectileWire.ReadSingle(data, packetOffset + at + 32);
            record.height = ProjectileWire.ReadSingle(data, packetOffset + at + 36);
            record.emissivePower = ProjectileWire.ReadSingle(data, packetOffset + at + 40);
            return true;
        }

        public static bool ValidRecord(Record record)
        {
            if (float.IsNaN(record.clipFps) || float.IsInfinity(record.clipFps)) return false;
            if (float.IsNaN(record.height) || float.IsInfinity(record.height)
                || float.IsNaN(record.emissivePower) || float.IsInfinity(record.emissivePower)) return false;
            if (record.slot >= MaxSlots || record.pathHash == 0u || record.seq == 0u) return false;
            if ((record.flags & HasClip) != 0)
            {
                if (record.clipHash == 0u) return false;
            }
            else if (record.clipHash != 0u || record.clipIndex != 0 || record.frame != 0 || record.clipFps != 0f
                || (record.flags & Playing) != 0) return false;
            if ((record.flags & HasTransform) == 0
                && (record.x != 0 || record.y != 0 || record.z != 0 || record.rotation != 0
                    || record.scaleX != 0 || record.scaleY != 0)) return false;
            return true;
        }
    }
}
