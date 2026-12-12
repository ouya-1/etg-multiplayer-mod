// #639 玩家着火跨阈值时的 12 粒红色径向爆点（`GlobalSparksDoer.DoRadialParticleBurst`）。
//
// 原生 producer 是 `PlayerController.LateUpdate` 的 fire 阈值分支
// （`decompiled/PlayerController.cs:2157-2190`，方法体 2026-2294）：`CurrentFireMeterValue`
// 跨过 1 时先减 1，然后**无条件**调用
//   DoRadialParticleBurst(12, HitboxPixelCollider.UnitBottomLeft.ToVector3ZisY(),
//                         HitboxPixelCollider.UnitTopRight.ToVector3ZisY(),
//                         15f, 2.25f, 1f, null, null, Color.red)
// `ApplyDamage(0.5f, ...)` 在 `!m_isFalling` 门里，**爆点不在门里**：下落中也会出现一次
// 爆点但没有任何伤害。捕获判据是这次实际调用本身，不从掉血/累计伤害反推。
//
// 客机以前完全没有这条消费者：持续火苗（`EtgMultiplayerMeters` 的 EmitBurningSparks /
// STRAIGHT_UP_FIRE）与身体 targetColor 都不是这个离散的 12 粒径向事件。
//
// 布局（真源就是本文件，tests/PlayerBurnBurstWireTests.cs 离线复算）：
//   头 8B：[0..3] magic | [4] 0xD7 | [5] count（1..MaxRecords）| [6] ownerSlot | [7] revision
//   记录 28B：eventId u32@0（发送端进程内单调，接收端据此去重）| minX/minY/minZ f32@4/8/12
//             | maxX/maxY/maxZ f32@16/20/24
// 区域就是原生那一对 `UnitBottomLeft/UnitTopRight` 的世界坐标；每粒的随机落点与方向由
// **接收端自己的** UnityEngine.Random 决定，与原生其它火星通道同一口径（原生本身就是随机的）。
using System;

namespace EtgMultiplayer
{
    public static class PlayerBurnBurstWire
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct PlayerBurnBurstWireBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint vuint;
            [System.Runtime.InteropServices.FieldOffset(0)] public int vint;
            [System.Runtime.InteropServices.FieldOffset(0)] public float vfloat;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte b3;

            public void Copy4(byte[] buffer, int offset)
            {
                buffer[offset] = b0;
                buffer[offset + 1] = b1;
                buffer[offset + 2] = b2;
                buffer[offset + 3] = b3;
            }
        }

        private static void PlayerBurnBurstWireWrite(byte[] buffer, int offset, uint value)
        {
            PlayerBurnBurstWireBits bits = new PlayerBurnBurstWireBits();
            bits.vuint = value;
            bits.Copy4(buffer, offset);
        }

        private static void PlayerBurnBurstWireWrite(byte[] buffer, int offset, int value)
        {
            PlayerBurnBurstWireBits bits = new PlayerBurnBurstWireBits();
            bits.vint = value;
            bits.Copy4(buffer, offset);
        }

        private static void PlayerBurnBurstWireWrite(byte[] buffer, int offset, float value)
        {
            PlayerBurnBurstWireBits bits = new PlayerBurnBurstWireBits();
            bits.vfloat = value;
            bits.Copy4(buffer, offset);
        }

        public const byte Message = 0xD7;
        public const int HeaderSize = 8;
        public const int RecordSize = 28;
        public const int MaxRecords = (WireProtocol.MaxInnerPayload - HeaderSize) / RecordSize;
        public const int MaxOwnerSlot = 3;

        public struct Record
        {
            public uint eventId;
            public float minX, minY, minZ;
            public float maxX, maxY, maxZ;
        }

        public static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        public static bool ValidRecord(Record record)
        {
            return record.eventId != 0
                && Finite(record.minX) && Finite(record.minY) && Finite(record.minZ)
                && Finite(record.maxX) && Finite(record.maxY) && Finite(record.maxZ);
        }

        public static byte[] Build(byte ownerSlot, Record[] records, int start, int count, byte revision)
        {
            if (records == null || count <= 0 || count > MaxRecords || start < 0
                || start > records.Length - count || ownerSlot > MaxOwnerSlot) return null;
            byte[] data = new byte[HeaderSize + RecordSize * count];
            PlayerBurnBurstWireWrite(data, 0, WireProtocol.Magic);
            data[4] = Message;
            data[5] = (byte)count;
            data[6] = ownerSlot;
            data[7] = revision;
            for (int i = 0; i < count; i++)
            {
                Record record = records[start + i];
                if (!ValidRecord(record)) return null;
                int at = HeaderSize + i * RecordSize;
                PlayerBurnBurstWireWrite(data, at, record.eventId);
                PlayerBurnBurstWireWrite(data, at + 4, record.minX);
                PlayerBurnBurstWireWrite(data, at + 8, record.minY);
                PlayerBurnBurstWireWrite(data, at + 12, record.minZ);
                PlayerBurnBurstWireWrite(data, at + 16, record.maxX);
                PlayerBurnBurstWireWrite(data, at + 20, record.maxY);
                PlayerBurnBurstWireWrite(data, at + 24, record.maxZ);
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
                Record record;
                record.eventId = BitConverter.ToUInt32(data, packetOffset + at);
                record.minX = BitConverter.ToSingle(data, packetOffset + at + 4);
                record.minY = BitConverter.ToSingle(data, packetOffset + at + 8);
                record.minZ = BitConverter.ToSingle(data, packetOffset + at + 12);
                record.maxX = BitConverter.ToSingle(data, packetOffset + at + 16);
                record.maxY = BitConverter.ToSingle(data, packetOffset + at + 20);
                record.maxZ = BitConverter.ToSingle(data, packetOffset + at + 24);
                if (!ValidRecord(record)) return false;
                list[i] = record;
            }
            ownerSlot = data[packetOffset + 6];
            records = list;
            return true;
        }
    }
}
