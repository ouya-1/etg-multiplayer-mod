using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // #207「SnakeGuy：入场 / 战斗 / 离场：独立子动画与挂点」的线上契约（**加法型**通道，
    // 主机 → 全体，floor 作用域）。
    //
    // 为什么必须是一条新通道，而不是往既有的 0x10 里塞字段：
    //   * `MsgEnemySnap`（0x10）的 16 字节记录已经排满（pos/flags/clip/frame/shadow/sampleSeq），
    //     它记录的是 **根** `tk2dSpriteAnimator` 的 clip 下标 + 帧（`src/EtgMultiplayerMod.cs`
    //     的 `BroadcastEnemySnapshotChunk`），既没有"子物体路径/挂点"，也没有子动画自己的
    //     clip 名与局部变换；票面 5327 的退回原文明确要求"补一条独立子物体相位通道：子物体路径/
    //     挂点 + clip 名 + frame（含局部变换）…不得用根 0x10 顶替"，且失败条含"用根身体 0x10
    //     记录代替子物体相位" ⇒ 根通道不能顶替子通道。
    //   * SnakeGuy（GUID `e861e59012954ab2b9b6977da85cb83c`）的 vfx 子物体上另有一个
    //     `tk2dSpriteAnimator`（可渲染 clip 仅 `attack_vfx`，19 帧 @ 12fps；根是 `attack`
    //     15 帧 @ 12fps），它是独立于根身体的相位。本类只描述这一条子相位通道。
    //
    // 新 opcode 是**加法型**：既有报文一个字节都不变；旧端在 `IsCompletePacket` 的
    // `default: return false` 与 `IsWorldPayload` 白名单两处静默丢掉它（行为退回到今天），
    // 不会错读。opcode 取值按 2026-10-20 的协议统一裁定：#203=0xC3、#207=**0xC4**、
    // #205=0x1B、#208=0x1C、#196=0x1D；**0xC5 作废、任何票不得使用**。本类只使用 0xC4。
    //
    // 布局（长度/偏移的真源就是本类，`tests/*` 与 `IsCompletePacket` 都引用这里的常量）：
    //   [0..3] magic | [4] 0xC4 | [5] count（≤ MaxRecords）| [6] ProtocolRevision | [7] 保留(=0)
    //   记录 32 字节（按字段表逐项相加；计划文字里写的"28 字节"少算了 hostSendUtcMs/seq 两个 u32）：
    //     id u16 @0..1 | pathHash u32 @2..5 | clipNameHash u32 @6..9
    //     | clipIndex u8 @10 | frame u8 @11 | flags u8 @12 | 保留(=0) u8 @13
    //     | localPos.x i16 @14..15 | localPos.y i16 @16..17 | localPos.z i16 @18..19
    //     | rotZ i16 @20..21 | scale i16 @22..23
    //     | seq u32 @24..27 | hostSendUtcMs u32 @28..31
    //
    // 键是**实例级的线上 id**（客户端那具复制体的 `EtgmEnemy_<id>` 名字里的数字），不是 guid：
    // guid 是 prefab/类型级共享值，一具敌人一条记录。
    //
    // `pathHash` / `clipNameHash` 是 UTF-16 文本的 FNV-1a 32 位哈希（本类 `HashText`）：
    // 两端用同一个函数，所以"子物体路径"与"clip 名"在线上只需要 4 字节；接收端再用本端动画库
    // 逐 clip 反查同名 clip，并拿 `clipIndex` 做交叉校验。注册表只登记本票的一个 prefab（见
    // `TryGetChildPath`），其它 guid 一律不采样、不发送、不施加。
    //
    // 量化：局部位置 ×16（同 0x10 的 1/16 单位）、rotZ ×100（度，折叠到 ±180）、scale ×1000。
    // `seq` 是**逐实体**的逻辑时钟：权威端每发出一条记录加一，接收端只接受更新的一条
    // （与 `MsgEnemySnap` 的 `sampleSeq` 同一个判据），所以乱序/重复的数据报不会把子相位往回滚；
    // 每 30 帧的心跳重发用新的 seq 重放当前值，丢一次由下一次心跳补回。
    public static class EnemyChildAnimWire
    {
        public const byte Message = 0xC4;
        public const int HeaderSize = 8;
        public const int RecordSize = 32;
        // 单包上限由线上预算推出（1164 字节内层）：8 + 32×36 = 1160 ≤ 1164。
        public const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;
        public const byte FlagClipValid = 1;
        public const byte FlagVisible = 2;
        public const byte FlagTransformValid = 4;
        public const byte KnownFlags = FlagClipValid | FlagVisible | FlagTransformValid;
        public const int CountOffset = 5;
        public const int RevisionOffset = 6;
        public const int ReservedOffset = 7;
        public const int IdOffset = 0;
        public const int PathHashOffset = 2;
        public const int ClipHashOffset = 6;
        public const int ClipIndexOffset = 10;
        public const int FrameOffset = 11;
        public const int FlagsOffset = 12;
        public const int RecordReservedOffset = 13;
        public const int PosXOffset = 14;
        public const int PosYOffset = 16;
        public const int PosZOffset = 18;
        public const int RotZOffset = 20;
        public const int ScaleOffset = 22;
        public const int SeqOffset = 24;
        public const int HostUtcMsOffset = 28;
        public const float PositionUnits = 16f;
        public const float RotationUnits = 100f;
        public const float ScaleUnits = 1000f;
        // 本票唯一的注册项：SnakeGuy 的 vfx 子物体。路径是相对 AIActor 根的 GameObject 路径，
        // 与 prefab 层级一致（"vfx" 是直接子物体）。
        public const string SnakeGuyGuid = "e861e59012954ab2b9b6977da85cb83c";
        public const string SnakeGuyChildPath = "vfx";
        // #110: WolfBot's root animator only draws its legs. The authored upper body
        // has its own AIAnimator/tk2dSpriteAnimator (clap/sword/buff targets), so the
        // root 0x10 clip cannot describe it. The existing 32-byte record is unchanged;
        // this is one additional prefab/path registration, not a new wire layout.
        public const string GuideBossGuid = "8d441ad4e9924d91b6070d5b3438d066";
        public const string GuideBossChildPath = "top half";

        // 组包/收包用的可变记录（调用方复用同一批对象，稳态不产生垃圾）。
        public sealed class Record
        {
            public ushort id;
            public uint pathHash;
            public uint clipHash;
            public byte clipIndex;
            public byte frame;
            public byte flags;
            public short x;
            public short y;
            public short z;
            public short rot;
            public short scale;
            public uint seq;
            public uint hostUtcMs;
        }

        // UTF-16 FNV-1a 32 位：子物体路径与 clip 名共用，两端函数一致。
        public static uint HashText(string text)
        {
            if (text == null) return 0u;
            uint hash = 2166136261u;
            for (int i = 0; i < text.Length; i++)
            {
                hash ^= text[i];
                hash *= 16777619u;
            }
            return hash;
        }

        // 本票的唯一登记表：guid → 子物体路径。返回值 false 表示"这一具不在本票通道里"，
        // 调用方必须直接跳过（不采样、不发送、不施加），不得退化成根 0x10 或其它敌人通道。
        public static bool TryGetChildPath(string guid, out string path)
        {
            path = null;
            if (string.IsNullOrEmpty(guid)) return false;
            if (string.Equals(guid, SnakeGuyGuid, StringComparison.OrdinalIgnoreCase))
            {
                path = SnakeGuyChildPath;
                return true;
            }
            if (string.Equals(guid, GuideBossGuid, StringComparison.OrdinalIgnoreCase))
            {
                path = GuideBossChildPath;
                return true;
            }
            return false;
        }

        public static bool IsRegisteredGuid(string guid)
        {
            string path;
            return TryGetChildPath(guid, out path);
        }

        private static float WrapDegrees(float value)
        {
            float wrapped = value % 360f;
            if (wrapped > 180f) wrapped -= 360f;
            else if (wrapped < -180f) wrapped += 360f;
            return wrapped;
        }

        public static short QuantizePosition(float value)
        {
            return (short)Math.Max(-32000f, Math.Min(32000f, (float)Math.Round(value * PositionUnits)));
        }

        public static short QuantizeRotationZ(float degrees)
        {
            return (short)Math.Max(-18000f, Math.Min(18000f,
                (float)Math.Round(WrapDegrees(degrees) * RotationUnits)));
        }

        public static short QuantizeScale(float value)
        {
            return (short)Math.Max(-32000f, Math.Min(32000f, (float)Math.Round(value * ScaleUnits)));
        }

        public static float DequantizePosition(short value)
        {
            return value / PositionUnits;
        }

        public static float DequantizeRotationZ(short value)
        {
            return value / RotationUnits;
        }

        public static float DequantizeScale(short value)
        {
            return value / ScaleUnits;
        }

        // 组包：只用调用方给的定长记录列表，不分配记录对象（采样路径上不产生垃圾）。
        // 每条记录自带 hostUtcMs（权威端采样/发出时的 UTC 毫秒，截断为 u32），接收端照抄进证据，
        // 两端进程在同一台机器上时可直接相减得到时延。
        public static byte[] Build(byte revision, IList<Record> records, int start, int count)
        {
            if (records == null) return null;
            if (count <= 0 || count > MaxRecords) return null;
            if (start < 0 || start + count > records.Count) return null;
            byte[] packet = new byte[HeaderSize + RecordSize * count];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = Message;
            packet[CountOffset] = (byte)count;
            packet[RevisionOffset] = revision;
            packet[ReservedOffset] = 0;
            for (int i = 0; i < count; i++)
            {
                int off = HeaderSize + i * RecordSize;
                Record record = records[start + i];
                if (record == null) return null;
                ProjectileWire.WriteUInt16(packet, off + IdOffset, record.id);
                ProjectileWire.WriteUInt32(packet, off + PathHashOffset, record.pathHash);
                ProjectileWire.WriteUInt32(packet, off + ClipHashOffset, record.clipHash);
                packet[off + ClipIndexOffset] = record.clipIndex;
                packet[off + FrameOffset] = record.frame;
                packet[off + FlagsOffset] = (byte)(record.flags & KnownFlags);
                packet[off + RecordReservedOffset] = 0;
                ProjectileWire.WriteUInt16(packet, off + PosXOffset, unchecked((ushort)record.x));
                ProjectileWire.WriteUInt16(packet, off + PosYOffset, unchecked((ushort)record.y));
                ProjectileWire.WriteUInt16(packet, off + PosZOffset, unchecked((ushort)record.z));
                ProjectileWire.WriteUInt16(packet, off + RotZOffset, unchecked((ushort)record.rot));
                ProjectileWire.WriteUInt16(packet, off + ScaleOffset, unchecked((ushort)record.scale));
                ProjectileWire.WriteUInt32(packet, off + SeqOffset, record.seq);
                ProjectileWire.WriteUInt32(packet, off + HostUtcMsOffset, record.hostUtcMs);
            }
            return packet;
        }

        // 收包：把第 index 条记录写进调用方给的复用对象；截断记录绝不半解码。
        public static bool ReadRecord(byte[] data, int index, Record target)
        {
            if (data == null || target == null || index < 0) return false;
            int off = HeaderSize + index * RecordSize;
            if (off + RecordSize > data.Length) return false;
            target.id = BitConverter.ToUInt16(data, off + IdOffset);
            target.pathHash = BitConverter.ToUInt32(data, off + PathHashOffset);
            target.clipHash = BitConverter.ToUInt32(data, off + ClipHashOffset);
            target.clipIndex = data[off + ClipIndexOffset];
            target.frame = data[off + FrameOffset];
            target.flags = data[off + FlagsOffset];
            target.x = BitConverter.ToInt16(data, off + PosXOffset);
            target.y = BitConverter.ToInt16(data, off + PosYOffset);
            target.z = BitConverter.ToInt16(data, off + PosZOffset);
            target.rot = BitConverter.ToInt16(data, off + RotZOffset);
            target.scale = BitConverter.ToInt16(data, off + ScaleOffset);
            target.seq = BitConverter.ToUInt32(data, off + SeqOffset);
            target.hostUtcMs = BitConverter.ToUInt32(data, off + HostUtcMsOffset);
            return (target.flags & ~KnownFlags) == 0;
        }

        // `IsCompletePacket` 的真源：magic/type/count/revision/保留位与**严格长度**同时成立。
        // 严格长度是刻意的——截断的数据报绝不能被半解码成"某几个敌人的子相位"。
        public static bool Validate(byte[] data, byte revision)
        {
            return ValidateRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidateRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            if (data == null || packetLength < HeaderSize) return false;
            if (BitConverter.ToUInt32(data, packetOffset + 0) != WireProtocol.Magic) return false;
            if (data[packetOffset + 4] != Message || data[packetOffset + RevisionOffset] != revision) return false;
            if (data[packetOffset + ReservedOffset] != 0) return false;
            int count = data[packetOffset + CountOffset];
            if (count <= 0 || count > MaxRecords) return false;
            if (packetLength != HeaderSize + RecordSize * count) return false;
            for (int i = 0; i < count; i++)
            {
                int off = HeaderSize + i * RecordSize;
                if (data[packetOffset + off + RecordReservedOffset] != 0) return false;
                if ((data[packetOffset + off + FlagsOffset] & ~KnownFlags) != 0) return false;
            }
            return true;
        }
    }
}
