using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // #203「Tarnisher：入场 / 战斗 / 离场：独立子动画与挂点」的线上契约（**加法型**通道，
    // 主机 → 全体，floor 作用域）。
    //
    // 为什么必须是一条新通道，而不是往既有的 0x10 里塞字段：
    //   * `MsgEnemySnap`（0x10）的 16 字节记录已经排满（pos/flags/clip/frame/shadow/sampleSeq），
    //     它记录的是 **根** `tk2dSpriteAnimator` 的 clip 下标 + 帧（`src/EtgMultiplayerMod.cs`
    //     的 `BroadcastEnemySnapshotChunk`），既没有"子物体路径/挂点"，也没有子动画自己的
    //     clip 名、子 spriteId 与局部变换；票面 5325 的退回原文明确要求"补一条独立子物体相位通道：
    //     子物体路径/挂点 + clip 名 + frame（含局部变换）…不得用根 0x10 顶替"，且失败条含
    //     "用根身体 0x10 记录代替子物体相位" ⇒ 根通道不能顶替子通道。
    //   * Tarnisher（GUID `475c20c1fd474dfbad54954e7cba29c1`）的 `vfx` 子物体上另有一个
    //     `tk2dSpriteAnimator`（clip 名形如 bite_vfx / bite_miss_vfx / blank）与一个 AIAnimator
    //     （票面未具名的原生子物体控制器，根 `AIAnimator.ChildAnimator` 同名转发链）；
    //     `shadow` 子物体只有 `tk2dSprite`。子相位独立于根身体，本类只描述这两条子轨道。
    //
    // 新 opcode 是**加法型**：既有报文一个字节都不变；旧端在 `IsCompletePacket` 的
    // `default: return false` 与 `IsWorldPayload` 白名单两处静默丢掉它（行为退回到今天），
    // 不会错读。opcode 取值按 2026-10-20 的协议统一裁定：#203=0xC3、#207=0xC4、
    // #205=0x1B、#208=0x1C、#196=0x1D；**0xC5 作废、任何票不得使用**。本类只使用 0xC3。
    // 本批的 ProtocolRevision 已由最先落地的 #207 一次性升到 133，本票只按运行时值适配，
    // 不再二次升版。
    //
    // 布局（长度/偏移的真源就是本类，`tests/*` 与 `IsCompletePacket` 都引用这里的常量）：
    //   [0..3] magic | [4] 0xC3 | [5] 保留(=0) | [6] count（≤ MaxRecords）| [7] ProtocolRevision
    //   compat320 记录 30 字节：
    //     id u16 @0..1 | part u8 @2 | flags u8 @3 | clipKey u32 @4..7
    //     | frame u16 @8..9 | spriteId u16 @10..11
    //     | localX i16 @12..13 | localY i16 @14..15 | angle i16 @16..17
    //     | scaleX u16 @18..19 | scaleY u16 @20..21 | seq u32 @22..25 | vfx ClipFps f32 @26..29
    //
    // 键是**实例级的线上 id**（客户端那具复制体的 `EtgmEnemy_<id>` 名字里的数字），不是 guid：
    // guid 是 prefab/类型级共享值，一具敌人一条记录。part 0=vfx（子动画相位）、1=shadow
    // （影子贴片）；已批准的 metis-203 计划 §3.1 用这个 part 索引而不是路径 hash——路径集合
    // 由本类的 `TryGetPartPath` 固定，接收端按 part 解析本端同一 prefab 的同一子物体。
    // （#207 的 0xC4 用 pathHash/clipHash 且 header 为 count[5]/revision[6]/reserved[7]；
    // 本票按已批计划取 reserved[5]/count[6]/revision[7]，与 0xC2 同例。差异已在交付说明
    // 单列交 momus-203 A 段裁定，不得把两条通道互相解释。）
    //
    // `clipKey` 是 clip 名的 FNV-1a 32 位键（`BossChildrenWire.Key`，两端同一个函数）：
    // 两端用同一函数，所以"clip 名"在线上只需要 4 字节；接收端用本端动画库逐 clip 反查同名
    // clip，并用 `spriteId` 与该帧 sprite 交叉校验。
    //
    // 量化：局部位置 ×16（同 0x10 的 1/16 单位）、角度折叠到 ±180 后 ×16、缩放 ×1000。
    // `seq` 是**逐实体逐轨道**的逻辑时钟：权威端每发出一条记录加一，接收端只接受更新的一条
    // （与 `MsgEnemySnap` 的 `sampleSeq` 同一个判据），所以乱序/重复的数据报不会把子相位往回滚；
    // 10 Hz 的连续快照让丢一次由下一拍补回（每拍重发当前值，不需要单独的心跳分支）。
    public static class EnemySubPartsWire
    {
        public const byte Message = 0xC3;
        public const int HeaderSize = 8;
        public const int RecordSize = 30;
        public const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;
        public const byte FlagClipPresent = 1;
        public const byte FlagSpritePresent = 2;
        public const byte FlagPlaying = 4;
        public const byte FlagVisible = 8;
        public const byte KnownFlags = FlagClipPresent | FlagSpritePresent | FlagPlaying | FlagVisible;
        public const byte PartVfx = 0;
        public const byte PartShadow = 1;
        public const int ReservedOffset = 5;
        public const int CountOffset = 6;
        public const int RevisionOffset = 7;
        public const int IdOffset = 0;
        public const int PartOffset = 2;
        public const int FlagsOffset = 3;
        public const int ClipKeyOffset = 4;
        public const int FrameOffset = 8;
        public const int SpriteIdOffset = 10;
        public const int PosXOffset = 12;
        public const int PosYOffset = 14;
        public const int AngleOffset = 16;
        public const int ScaleXOffset = 18;
        public const int ScaleYOffset = 20;
        public const int SeqOffset = 22;
        public const int ClipFpsOffset = 26;
        public const float PositionUnits = 16f;
        public const float RotationUnits = 16f;
        public const float ScaleUnits = 1000f;
        // #203 的注册项：Tarnisher 的 vfx / shadow 两个子物体（相对 AIActor 根的路径）。
        public const string TarnisherGuid = "475c20c1fd474dfbad54954e7cba29c1";
        public const string VfxPath = "vfx";
        public const string ShadowPath = "shadow";
        // #77 的**尾追加**第 3 个部件：子弹王侍从的权杖（scepter_idle 循环相位）。
        // 取值走序列化字段 BulletKingToadieController.scepterAnimator（不猜路径），
        // 名字只做客户端兜底核对；权杖被 DropScepter reparent 之后本通道立刻停采。
        public const byte PartToadieScepter = 2;
        public const string ToadieScepterPath = "ToadieScepter";
        public const string ToadieGuid = "b5e699a0abb94666bda567ab23bd91c4";
        public const string AngryToadieGuid = "d4dd2b2bbda64cc9bcec534b4e920518";

        // 组包/收包用的可变记录（调用方复用同一批对象，稳态不产生垃圾）。
        public sealed class Record
        {
            public ushort id;
            public byte part;
            public byte flags;
            public uint clipKey;
            public ushort frame;
            public ushort spriteId;
            public short x;
            public short y;
            public short angle;
            public ushort scaleX;
            public ushort scaleY;
            public uint seq;
            public float clipFps;
        }

        // clip 名的 FNV-1a 32 位键：复用 BossChildrenWire.Key（两端同一个函数）。
        public static uint Key(string value)
        {
            return BossChildrenWire.Key(value);
        }

        public static bool IsRegisteredGuid(string guid)
        {
            return !String.IsNullOrEmpty(guid)
                && String.Equals(guid, TarnisherGuid, StringComparison.OrdinalIgnoreCase);
        }

        // #77：侍从（普通 + 愤怒）走 part 2 的独立路径；**不**放进 IsRegisteredGuid，
        // 否则它们会被既有的 vfx+shadow 绑定路径接住并每拍记 resolveFailed（裁定④）。
        public static bool IsToadieGuid(string guid)
        {
            if (String.IsNullOrEmpty(guid)) return false;
            return String.Equals(guid, ToadieGuid, StringComparison.OrdinalIgnoreCase)
                || String.Equals(guid, AngryToadieGuid, StringComparison.OrdinalIgnoreCase);
        }

        // 本票的固定 part → 子物体路径表。返回值 false 表示"这个 part 不在本票通道里"，
        // 调用方必须直接丢弃（不猜测挂点、不退化成根动画器）。
        public static bool TryGetPartPath(byte part, out string path)
        {
            path = null;
            if (part == PartVfx) { path = VfxPath; return true; }
            if (part == PartShadow) { path = ShadowPath; return true; }
            if (part == PartToadieScepter) { path = ToadieScepterPath; return true; }
            return false;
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

        public static short QuantizeAngle(float degrees)
        {
            return (short)Math.Max(-18000f, Math.Min(18000f,
                (float)Math.Round(WrapDegrees(degrees) * RotationUnits)));
        }

        public static ushort QuantizeScale(float value)
        {
            return (ushort)Math.Max(0f, Math.Min(65000f, (float)Math.Round(value * ScaleUnits)));
        }

        public static float DequantizePosition(short value)
        {
            return value / PositionUnits;
        }

        public static float DequantizeAngle(short value)
        {
            return value / RotationUnits;
        }

        public static float DequantizeScale(ushort value)
        {
            return value / ScaleUnits;
        }

        // 组包：只用调用方给的定长记录列表，不分配记录对象。
        public static byte[] Build(byte revision, IList<Record> records, int start, int count)
        {
            if (records == null) return null;
            if (count <= 0 || count > MaxRecords) return null;
            if (start < 0 || start + count > records.Count) return null;
            byte[] packet = new byte[HeaderSize + RecordSize * count];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = Message;
            packet[ReservedOffset] = 0;
            packet[CountOffset] = (byte)count;
            packet[RevisionOffset] = revision;
            for (int i = 0; i < count; i++)
            {
                int off = HeaderSize + i * RecordSize;
                Record record = records[start + i];
                if (record == null) return null;
                ProjectileWire.WriteUInt16(packet, off + IdOffset, record.id);
                packet[off + PartOffset] = record.part;
                packet[off + FlagsOffset] = (byte)(record.flags & KnownFlags);
                ProjectileWire.WriteUInt32(packet, off + ClipKeyOffset, record.clipKey);
                ProjectileWire.WriteUInt16(packet, off + FrameOffset, record.frame);
                ProjectileWire.WriteUInt16(packet, off + SpriteIdOffset, record.spriteId);
                ProjectileWire.WriteUInt16(packet, off + PosXOffset, unchecked((ushort)record.x));
                ProjectileWire.WriteUInt16(packet, off + PosYOffset, unchecked((ushort)record.y));
                ProjectileWire.WriteUInt16(packet, off + AngleOffset, unchecked((ushort)record.angle));
                ProjectileWire.WriteUInt16(packet, off + ScaleXOffset, record.scaleX);
                ProjectileWire.WriteUInt16(packet, off + ScaleYOffset, record.scaleY);
                ProjectileWire.WriteUInt32(packet, off + SeqOffset, record.seq);
                ProjectileWire.WriteSingle(packet, off + ClipFpsOffset, record.clipFps);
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
            target.part = data[off + PartOffset];
            target.flags = data[off + FlagsOffset];
            target.clipKey = BitConverter.ToUInt32(data, off + ClipKeyOffset);
            target.frame = BitConverter.ToUInt16(data, off + FrameOffset);
            target.spriteId = BitConverter.ToUInt16(data, off + SpriteIdOffset);
            target.x = BitConverter.ToInt16(data, off + PosXOffset);
            target.y = BitConverter.ToInt16(data, off + PosYOffset);
            target.angle = BitConverter.ToInt16(data, off + AngleOffset);
            target.scaleX = BitConverter.ToUInt16(data, off + ScaleXOffset);
            target.scaleY = BitConverter.ToUInt16(data, off + ScaleYOffset);
            target.seq = BitConverter.ToUInt32(data, off + SeqOffset);
            target.clipFps = ProjectileWire.ReadSingle(data, off + ClipFpsOffset);
            return !float.IsNaN(target.clipFps) && !float.IsInfinity(target.clipFps) && (target.flags & ~KnownFlags) == 0
                && (target.part == PartVfx || target.part == PartShadow
                    || target.part == PartToadieScepter);
        }

        // `IsCompletePacket` 的真源：magic/type/保留位/count/revision 与**严格长度**同时成立。
        // 严格长度是刻意的——截断的数据报绝不能被半解码成"某几个子相位"。
        public static bool Validate(byte[] data, byte revision)
        {
            return ValidateRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidateRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            if (data == null || packetLength < HeaderSize) return false;
            if (BitConverter.ToUInt32(data, packetOffset + 0) != WireProtocol.Magic) return false;
            if (data[packetOffset + 4] != Message) return false;
            if (data[packetOffset + ReservedOffset] != 0) return false;
            int count = data[packetOffset + CountOffset];
            if (count <= 0 || count > MaxRecords) return false;
            if (data[packetOffset + RevisionOffset] != revision) return false;
            if (packetLength != HeaderSize + RecordSize * count) return false;
            for (int i = 0; i < count; i++)
            {
                int off = HeaderSize + i * RecordSize;
                byte part = data[packetOffset + off + PartOffset];
                if (part != PartVfx && part != PartShadow && part != PartToadieScepter) return false;
                if ((data[packetOffset + off + FlagsOffset] & ~KnownFlags) != 0) return false;
            }
            return true;
        }
    }
}
