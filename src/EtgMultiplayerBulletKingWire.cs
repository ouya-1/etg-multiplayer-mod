using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // #77「子弹王：王座、侍从与死亡灯光」的侍从一次性事件通道（**加法型** opcode 0xCE，
    // 主机 → 全体，floor 作用域）。
    //
    // 为什么必须是一条新通道：侍从的两个可见副作用都是一次性**生成**，现有通道都表达不了。
    //   * decompiled/BulletKingToadieController.cs:156-163 DropScepter()：
    //     scepterAnimator.Play("scepter_drop") + transform.parent = SpawnManager.Instance.VFX
    //     —— 权杖离开侍从根，0xC3/0xAD 的子件镜像只能重贴「仍在根下」的子物体 clip/frame/local，
    //     一旦 reparent 就没有可镜像的对象了；
    //   * :165-183 LoseHat(Vector2?)：SpawnManager.SpawnVFX(hatVfx, hatPoint.position) +
    //     DebrisObject（angularVelocity 270、bounceCount 3、Trigger(dir.normalized*10f, 1f)）
    //     —— 帽子在客户端**根本不存在**这个对象，镜像通道无从粘贴；方向来自受击方向，
    //     健康通道（0xC2）不带方向，AutoCrazeTime 路径（:85-99）甚至没有任何伤害事件。
    // 根 0x10 只有根 tk2dSpriteAnimator 的 clip 下标 + 帧，没有 spawn/物理/方向字段（#193 已把
    // 「用根 0x10 顶替子相位」列为失败条），因此这条事件必须独立成一条通道。
    //
    // 加法型：既有报文一个字节都不变；旧端在 IsCompletePacket 的 default、IsWorldPayload 白名单
    // 与 TransportPolicy 的 Row 三处静默丢弃它，行为退回到今天（权杖不落、帽子不飞）。opcode 按
    // 2026-10-25 sisyphus 裁定归 #77 唯一占用：0xCA/0xCB/0xCC/0xCD 已属 #84 Meduzi
    // （src/EtgMultiplayerMeduziPresentationWire.cs:12-15），0xC5 作废禁用，0xCE 此前无占用。
    // ProtocolRevision 保持运行时值 139（与 #84 的加法型先例一致，本票不升版）。
    //
    // 布局（长度/偏移的真源就是本类）：
    //   [0..3] magic | [4] 0xCE | [5] 保留(=0) | [6] count（≤ MaxRecords）| [7] ProtocolRevision
    //   记录 12 字节：
    //     id   u16 @0..1  | kind u8 @2 | flags u8 @3 | dirX i16 @4..5 | dirY i16 @6..7
    //     | seq u32 @8..11
    // 键是实例级线上 id（客机复制体 EtgmEnemy_<id> 名字里的数字）。kind 白名单只有两个：
    //   ScepterDrop = 1（接收端调用原生 DropScepter()）
    //   HatLoss     = 2（接收端调用原生 LoseHat(dir)）
    // 方向按归一化向量 ×1000 量化成 i16（原生内部再 normalized，量化误差不影响结果）；ScepterDrop
    // 必须不带方向。seq 是逐实体递增的逻辑时钟：接收端只接受「未回放过」的 (id, kind) 组合，
    // 乱序/重复数据报不会二次回放；主机在 0.2s 内重发 ResendCount 次，丢一次由重发补回。
    public static class BulletKingToadieWire
    {
        public const byte Message = 0xCE;
        public const int HeaderSize = 8;
        public const int RecordSize = 12;
        // 单包上限由线上预算推出（1164 字节内层）：8 + 12×96 = 1160 ≤ 1164。
        public const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;
        // 房内侍从只有 1–2 个；发送端再硬限一小批，给重发与将来扩展留余量。
        public const int MaxRecordsPerPacket = 8;
        public const byte ScepterDrop = 1;
        public const byte HatLoss = 2;
        public const byte FlagHasDirection = 1;
        public const byte KnownFlags = FlagHasDirection;
        public const int ReservedOffset = 5;
        public const int CountOffset = 6;
        public const int RevisionOffset = 7;
        public const int IdOffset = 0;
        public const int KindOffset = 2;
        public const int FlagsOffset = 3;
        public const int DirectionXOffset = 4;
        public const int DirectionYOffset = 6;
        public const int SequenceOffset = 8;
        // 归一化方向 ×1000：i16 的 ±1000 足以覆盖任意单位向量，且远不溢出。
        public const float DirectionScale = 1000f;
        public const int ResendCount = 3;
        public const float ResendInterval = 0.1f;
        // 本通道只服务这两个 prefab：普通侍从与「愤怒侍从」（后者只有 AutoCrazeTime 路径的丢帽）。
        public const string ToadieGuid = "b5e699a0abb94666bda567ab23bd91c4";
        public const string AngryToadieGuid = "d4dd2b2bbda64cc9bcec534b4e920518";

        public sealed class Record
        {
            public ushort Id;
            public byte Kind;
            public byte Flags;
            public short DirectionX;
            public short DirectionY;
            public uint Sequence;
        }

        public sealed class Batch
        {
            public Record[] Records = new Record[0];
        }

        public static bool IsRegisteredGuid(string guid)
        {
            return guid == ToadieGuid || guid == AngryToadieGuid;
        }

        public static bool HasDirection(byte flags)
        {
            return (flags & FlagHasDirection) != 0;
        }

        public static short QuantizeDirection(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return 0;
            float scaled = value * DirectionScale;
            if (scaled > 1000f) return 1000;
            if (scaled < -1000f) return -1000;
            return (short)Math.Round(scaled);
        }

        public static bool Valid(Batch batch)
        {
            if (batch == null || batch.Records == null || batch.Records.Length > MaxRecords) return false;
            for (int i = 0; i < batch.Records.Length; i++)
            {
                Record record = batch.Records[i];
                if (record == null || record.Sequence == 0) return false;
                if (record.Kind != ScepterDrop && record.Kind != HatLoss) return false;
                if ((record.Flags & ~KnownFlags) != 0) return false;
                if (record.DirectionX < -1000 || record.DirectionX > 1000) return false;
                if (record.DirectionY < -1000 || record.DirectionY > 1000) return false;
                // 权杖落地没有方向；帽子飞出允许无方向（AutoCrazeTime 路径）。
                if (record.Kind == ScepterDrop && HasDirection(record.Flags)) return false;
                if (record.Kind == ScepterDrop
                    && (record.DirectionX != 0 || record.DirectionY != 0)) return false;
            }
            return true;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [FieldOffset(0)] public short I16;
            [FieldOffset(0)] public uint U32;
            [FieldOffset(0)] public ushort U16;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write2(byte[] data, int offset)
            {
                data[offset] = b0;
                data[offset + 1] = b1;
            }

            public void Write4(byte[] data, int offset)
            {
                data[offset] = b0;
                data[offset + 1] = b1;
                data[offset + 2] = b2;
                data[offset + 3] = b3;
            }
        }

        public static byte[] Encode(Batch batch, byte revision)
        {
            if (!Valid(batch)) return null;
            byte[] data = new byte[HeaderSize + batch.Records.Length * RecordSize];
            new NativeBytes { U32 = WireProtocol.Magic }.Write4(data, 0);
            data[4] = Message;
            data[ReservedOffset] = 0;
            data[CountOffset] = (byte)batch.Records.Length;
            data[RevisionOffset] = revision;
            for (int i = 0; i < batch.Records.Length; i++)
            {
                Record record = batch.Records[i];
                int at = HeaderSize + i * RecordSize;
                new NativeBytes { U16 = record.Id }.Write2(data, at + IdOffset);
                data[at + KindOffset] = record.Kind;
                data[at + FlagsOffset] = record.Flags;
                new NativeBytes { I16 = record.DirectionX }.Write2(data, at + DirectionXOffset);
                new NativeBytes { I16 = record.DirectionY }.Write2(data, at + DirectionYOffset);
                new NativeBytes { U32 = record.Sequence }.Write4(data, at + SequenceOffset);
            }
            return data;
        }

        public static bool TryRead(byte[] data, byte revision, out Batch batch)
        {
            return TryReadRange(data, 0, data == null ? 0 : data.Length, revision, out batch);
        }

        private static bool TryReadRange(byte[] data, int packetOffset, int packetLength, byte revision, out Batch batch)
        {
            batch = null;
            if (data == null || packetLength < HeaderSize
                || BitConverter.ToUInt32(data, packetOffset + 0) != WireProtocol.Magic
                || data[packetOffset + 4] != Message || data[packetOffset + ReservedOffset] != 0 || data[packetOffset + RevisionOffset] != revision
                || data[packetOffset + CountOffset] > MaxRecords
                || packetLength != HeaderSize + data[packetOffset + CountOffset] * RecordSize) return false;
            Batch value = new Batch { Records = new Record[data[packetOffset + CountOffset]] };
            for (int i = 0; i < value.Records.Length; i++)
            {
                int at = HeaderSize + i * RecordSize;
                value.Records[i] = new Record
                {
                    Id = BitConverter.ToUInt16(data, packetOffset + at + IdOffset),
                    Kind = data[packetOffset + at + KindOffset],
                    Flags = data[packetOffset + at + FlagsOffset],
                    DirectionX = BitConverter.ToInt16(data, packetOffset + at + DirectionXOffset),
                    DirectionY = BitConverter.ToInt16(data, packetOffset + at + DirectionYOffset),
                    Sequence = BitConverter.ToUInt32(data, packetOffset + at + SequenceOffset)
                };
            }
            if (!Valid(value)) return false;
            batch = value;
            return true;
        }

        public static bool Valid(byte[] data, byte revision)
        {
            return ValidRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            Batch ignored;
            return TryReadRange(data, packetOffset, packetLength, revision, out ignored);
        }
    }
}
