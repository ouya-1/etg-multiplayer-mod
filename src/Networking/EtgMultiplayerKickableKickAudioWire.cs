// #642 可踢物 `KickableObject.Interact` 的那一声 `Play_OBJ_table_flip_01`。
//
// 原生 producer（`decompiled/KickableObject.cs:175-185`）：
//   public void Interact(PlayerController player) {
//       ... Kick(player.specRigidbody);
//       AkSoundEngine.PostEvent("Play_OBJ_table_flip_01", player.gameObject); ... }
//
// 这条链在现役多人里**只在主机上执行**：客机的 `KickableInteractPrefix`
// （`src/EtgMultiplayerKickable.cs:121-137`）发出请求后无条件 `return false`，
// 客机本地的原生 `Interact` 根本不跑，所以客机自己永远不会发出这一声。
//
// 于是主机上只有两种情形，而且**两种的 emitter 都是同一具身体**：
//   A. 主机自己踢：`Interact(hostPlayer)`，emitter = host primary，requestedKickable 未置位；
//   B. 远端请求踢：`ApplyKickableRequest` 里 `binding.item.Interact(gm.PrimaryPlayer)`，
//      emitter **仍然是 host primary**，不是远端请求者。
// 这就是票面 S1 要求分清的 "remote requester vs 当前 hostPrimary actual emitter"：
// 两者在 B 情形下不是同一具身体，而原生把声音挂在 host primary 上。
//
// 因此本通道只传两件事实 + 一个对象身份，位置由接收端按 **slot 0（host primary）**
// 解析 —— 与原生 emitter 同一具身体，不按请求者算、也不自带坐标（自带的坐标反而会让
// 接收端放错地方）。`requesterSlot` 单独记下来，因为 S1 明确要求区分这两种情形。
//
// 同名不同源：`decompiled/FlippableCover.cs:526,668` 也用同一个音名，但 emitter 是
// `base.gameObject`（桌子自己），是另一条 source，不在本票、也不走这条通道。
//
// 布局（真源就是本文件，tests/KickableKickAudioWireTests.cs 离线复算）：
//   头 8B：[0..3] magic | [4] 0xDA | [5] count（1..MaxRecords）| [6] ownerSlot | [7] revision
//   记录 16B：kickId u32@0（被踢桶的 wire id，非 0）| eventSeq u32@4（发送端单调，收端去重）
//             | requesterSlot u8@8（0..3；0 = 主机自己踢）| reserved[3]@9 必须全 0
using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    public static class KickableKickAudioWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct KickableKickAudioWireBits
        {
            [FieldOffset(0)] public uint Word;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        public const byte Message = 0xDA;
        public const int HeaderSize = 8;
        public const int RecordSize = 16;
        public const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;
        public const int MaxOwnerSlot = 3;
        // 原生音名。收端按这个名字重放，不接受包内自带任意字符串。
        public const string EventName = "Play_OBJ_table_flip_01";

        public struct Record
        {
            public uint kickId;
            public uint eventSeq;
            public byte requesterSlot;
        }

        public static bool ValidRecord(Record record)
        {
            return record.kickId != 0 && record.eventSeq != 0 && record.requesterSlot <= MaxOwnerSlot;
        }

        public static byte[] Build(byte ownerSlot, Record[] records, int start, int count, byte revision)
        {
            if (records == null || count <= 0 || count > MaxRecords || start < 0
                || start > records.Length - count || ownerSlot > MaxOwnerSlot) return null;
            byte[] data = new byte[HeaderSize + RecordSize * count];
            new KickableKickAudioWireBits { Word = WireProtocol.Magic }.Write(data, 0);
            data[4] = Message;
            data[5] = (byte)count;
            data[6] = ownerSlot;
            data[7] = revision;
            for (int i = 0; i < count; i++)
            {
                Record record = records[start + i];
                if (!ValidRecord(record)) return null;
                int at = HeaderSize + i * RecordSize;
                new KickableKickAudioWireBits { Word = record.kickId }.Write(data, at);
                new KickableKickAudioWireBits { Word = record.eventSeq }.Write(data, at + 4);
                data[at + 8] = record.requesterSlot;
                data[at + 9] = 0;
                data[at + 10] = 0;
                data[at + 11] = 0;
            }
            return data;
        }

        public static bool Validate(byte[] data, byte revision)
        {
            return ValidateRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidateRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            byte ownerSlot;
            Record[] records;
            return TryReadRange(data, packetOffset, packetLength, revision, out ownerSlot, out records);
        }

        public static bool TryRead(byte[] data, byte revision, out byte ownerSlot, out Record[] records)
        {
            return TryReadRange(data, 0, data == null ? 0 : data.Length, revision, out ownerSlot, out records);
        }

        private static bool TryReadRange(byte[] data, int packetOffset, int packetLength, byte revision, out byte ownerSlot, out Record[] records)
        {
            ownerSlot = 0;
            records = null;
            if (data == null || packetLength < HeaderSize + RecordSize
                || BitConverter.ToUInt32(data, packetOffset + 0) != WireProtocol.Magic || data[packetOffset + 4] != Message
                || data[packetOffset + 7] != revision || data[packetOffset + 6] > MaxOwnerSlot) return false;
            int count = data[packetOffset + 5];
            if (count < 1 || count > MaxRecords || packetLength != HeaderSize + RecordSize * count) return false;
            Record[] list = new Record[count];
            for (int i = 0; i < count; i++)
            {
                int at = HeaderSize + i * RecordSize;
                if (data[packetOffset + at + 9] != 0 || data[packetOffset + at + 10] != 0 || data[packetOffset + at + 11] != 0) return false;
                Record record;
                record.kickId = BitConverter.ToUInt32(data, packetOffset + at);
                record.eventSeq = BitConverter.ToUInt32(data, packetOffset + at + 4);
                record.requesterSlot = data[packetOffset + at + 8];
                if (!ValidRecord(record)) return false;
                list[i] = record;
            }
            ownerSlot = data[packetOffset + 6];
            records = list;
            return true;
        }
    }
}
