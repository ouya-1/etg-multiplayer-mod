using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    // P5-19①（Revision 65 批次）：地图点选传送的两条加法型消息（UnityEngine-free，离线可断言）。
    //
    // 授权语义（2026-09-22 用户裁定："只允许跳到已访问房间"）：
    //   · "本端已访问"由**发起端**断言 —— `MinimapUIController.AttemptTeleport` 的 prefix 要求
    //     `RoomHandler.RevealedOnMap`（迷雾状态只在本端，主机不知道各端的迷雾）；
    //   · **主机侧目标校验** —— 目标格必须在本层房间表里解析得出同一房间（`Dungeon.data` 查），
    //     回 `MsgMapTeleportVerdict` 放行/拒绝；客户端 fail closed（不放行就不传送，超时放弃）。
    // 传送执行仍是原生 `AttemptTeleportToRoom`（每进程只传本端玩家；主机自己的传送不经事务）。
    public static class MapTeleportWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct MapTeleportWireNative
        {
            [FieldOffset(0)] internal uint U;
            [FieldOffset(0)] internal float F;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void Copy4(byte[] target, int at)
            {
                target[at + 0] = b0;
                target[at + 1] = b1;
                target[at + 2] = b2;
                target[at + 3] = b3;
            }
        }

        public const byte MsgMapTeleportRequest = 0xA2;
        public const byte MsgMapTeleportVerdict = 0xA3;

        // Request（client → host，floor）：32 字节，与 `DoorLockWire` 的请求同宽同排法。
        //   [0..3] magic | [4] 0xA2 | [5] slot | [6] flags(=0) | [7] ProtocolRevision
        //   [8..11] txn u32 | [12..15] roomX f32 | [16..19] roomY f32 | [20..31] 保留 0
        //   roomX/roomY = 目标房基准格坐标（`RoomHandler.area.basePosition` 口径 = 绝对格，
        //   f32 存整数格；主机用 `Dungeon.data.GetAbsoluteRoomFromPosition` 反查同一坐标系）。
        public const int RequestSize = 32;
        public const int RequestTxnOffset = 8;
        public const int RequestRoomXOffset = 12;
        public const int RequestRoomYOffset = 16;

        // Verdict（host → client，floor）：16 字节。
        //   [0..3] magic | [4] 0xA3 | [5] 0 | [6] verdict(1 放行 / 0 拒绝) | [7] ProtocolRevision
        //   [8..11] txn u32 | [12] reason u8 | [13..15] 保留 0
        public const int VerdictSize = 16;
        public const int VerdictValueOffset = 6;
        public const int VerdictTxnOffset = 8;
        public const int VerdictReasonOffset = 12;

        public const byte VerdictReject = 0;
        public const byte VerdictGrant = 1;

        public const byte ReasonNone = 0;
        public const byte ReasonUnknownRoom = 1;   // 目标格在本层房间表里解析不出房间
        public const byte ReasonMalformed = 2;     // 主机形状/数值校验失败（防御性，正常客户端不会触发）

        // ---------------------------------------------------------------- Request 0xA2

        public static byte[] BuildRequest(byte slot, uint txn, float roomX, float roomY)
        {
            byte[] packet = new byte[RequestSize];
            new MapTeleportWireNative { U = WireProtocol.Magic }.Copy4(packet, 0);
            packet[4] = MsgMapTeleportRequest;
            packet[5] = slot;
            packet[6] = 0;                        // flags 保留 0
            packet[7] = WireProtocol.Revision;
            new MapTeleportWireNative { U = txn }.Copy4(packet, RequestTxnOffset);
            new MapTeleportWireNative { F = roomX }.Copy4(packet, RequestRoomXOffset);
            new MapTeleportWireNative { F = roomY }.Copy4(packet, RequestRoomYOffset);
            return packet;
        }

        public static bool IsRequest(byte[] data, byte revision)
        {
            return IsRequestSlice(new PacketSlice(data), revision);
        }

        internal static bool IsRequestSlice(PacketSlice data, byte revision)
        {
            if (data.Length != RequestSize) return false;
            if (data.ReadUInt32(0) != WireProtocol.Magic) return false;
            if (data[4] != MsgMapTeleportRequest || data[6] != 0 || data[7] != revision) return false;
            for (int i = 20; i < RequestSize; i++)
                if (data[i] != 0) return false;   // 保留位必须 0（畸形即拒，C16 同款）
            return true;
        }

        public static bool ReadRequest(byte[] data, byte revision, out byte slot, out uint txn,
            out float roomX, out float roomY)
        {
            slot = 0;
            txn = 0u;
            roomX = 0f;
            roomY = 0f;
            if (!IsRequest(data, revision)) return false;
            slot = data[5];
            txn = BitConverter.ToUInt32(data, RequestTxnOffset);
            roomX = BitConverter.ToSingle(data, RequestRoomXOffset);
            roomY = BitConverter.ToSingle(data, RequestRoomYOffset);
            if (txn == 0u) return false;
            if (float.IsNaN(roomX) || float.IsInfinity(roomX) || float.IsNaN(roomY)
                || float.IsInfinity(roomY)) return false;
            return true;
        }

        // ---------------------------------------------------------------- Verdict 0xA3

        public static byte[] BuildVerdict(uint txn, byte verdict, byte reason)
        {
            byte[] packet = new byte[VerdictSize];
            new MapTeleportWireNative { U = WireProtocol.Magic }.Copy4(packet, 0);
            packet[4] = MsgMapTeleportVerdict;
            packet[5] = 0;                        // 主机槽位恒 0
            packet[6] = verdict;
            packet[7] = WireProtocol.Revision;
            new MapTeleportWireNative { U = txn }.Copy4(packet, VerdictTxnOffset);
            packet[VerdictReasonOffset] = reason;
            return packet;
        }

        public static bool IsVerdict(byte[] data, byte revision)
        {
            return IsVerdictSlice(new PacketSlice(data), revision);
        }

        internal static bool IsVerdictSlice(PacketSlice data, byte revision)
        {
            if (data.Length != VerdictSize) return false;
            if (data.ReadUInt32(0) != WireProtocol.Magic) return false;
            if (data[4] != MsgMapTeleportVerdict || data[7] != revision) return false;
            if (data[6] != VerdictGrant && data[6] != VerdictReject) return false;
            for (int i = 13; i < VerdictSize; i++)
                if (data[i] != 0) return false;
            return true;
        }

        public static bool ReadVerdict(byte[] data, byte revision, out uint txn, out byte verdict,
            out byte reason)
        {
            txn = 0u;
            verdict = VerdictReject;
            reason = ReasonNone;
            if (!IsVerdict(data, revision)) return false;
            txn = BitConverter.ToUInt32(data, VerdictTxnOffset);
            verdict = data[VerdictValueOffset];
            reason = data[VerdictReasonOffset];
            return txn != 0u;
        }

        // ---------------------------------------------------------------- 离线夹具

        public static byte[] RequestForTest(uint txn, float roomX, float roomY)
        {
            return BuildRequest(1, txn, roomX, roomY);
        }

        public static byte[] VerdictForTest(uint txn, byte verdict, byte reason)
        {
            return BuildVerdict(txn, verdict, reason);
        }
    }
}
