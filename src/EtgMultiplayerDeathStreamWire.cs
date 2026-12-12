using System;

namespace EtgMultiplayer
{
    // W-1（Revision 65 批次）：死亡描述符迁可靠流的**线格式半边**（UnityEngine-free，离线可断言）。
    //
    // 两件事：
    //  1) `MsgEnemyDeath`（0x1A）的**包尾 +4 字节** `streamSeq u32` —— 每层一条 host→all 编号流
    //     （`TransactionDomains.Death`）：接收端按前缀提交、空洞整包挂起（"敌人消失会晚一点"是
    //     裁定接受的代价），取代 P3-1 的 6 次盲重发。
    //  2) `MsgEnemyDeathAck`（0xA4，client→host，floor，12 字节）—— 客户端回报"本层已按序消费到
    //     的 seq"（terminal 水位）；主机据此对每个 peer **定向补发**环内 `seq > terminal` 的包。
    //     客户端空洞超时走 `ReliableTransactionReceiver.AbandonMissingHead` 显式越过
    //     （与 `TickBlankRelayGap` 同型），越过之后的表现回退 legacy 顺序 —— 与今天丢包的行为同型。
    //
    // `DeathRecordSize` 是 `EnemyDeathProfiles.WireRecordSize`（=14，Rev 45/54 后稳定）的**按值镜像**：
    // 那个类 `using UnityEngine`、进不了 Unity-free 离线编译，判长公式只能在这里按值写；而消费公式
    // （`IsDeathPacket` 与 `DeathPacketForTest`）都在本文件内 ⇒ 单文件内自洽，不存在两处漂移面。
    public static class DeathStreamWire
    {
        // 真源（`EtgMultiplayerWorld.MsgEnemyDeath` 别名引用本常量；可达性门按别名解析）。
        public const byte MsgEnemyDeath = 0x1A;
        public const byte MsgDeathAck = 0xA4;

        public const int DeathHeaderSize = 8;    // [0..3] magic | [4] type | [5] slot | [6] count | [7] revision
        public const int DeathRecordSize = 14;   // 镜像 EnemyDeathProfiles.WireRecordSize
        public const int StreamSeqSize = 4;      // MsgEnemyDeath 包尾的 streamSeq
        public const int AckSize = 12;           // [8..11] terminal u32

        // ---------------------------------------------------------------- 包尾 streamSeq

        // 组包侧：seq 写在**包尾**（记录区之后）。补发走同一个 datagram 原样重发 ⇒ 字节完全一致。
        public static void WriteStreamSeq(byte[] packet, uint seq)
        {
            if (packet == null || packet.Length < StreamSeqSize) return;
            int offset = packet.Length - StreamSeqSize;
            packet[offset] = (byte)seq;
            packet[offset + 1] = (byte)(seq >> 8);
            packet[offset + 2] = (byte)(seq >> 16);
            packet[offset + 3] = (byte)(seq >> 24);
        }

        public static uint ReadStreamSeq(byte[] packet)
        {
            if (packet == null || packet.Length < DeathHeaderSize + StreamSeqSize) return 0u;
            return BitConverter.ToUInt32(packet, packet.Length - StreamSeqSize);
        }

        // Receiver 的 payloadHash：全包 FNV-1a（含 seq——补发是同一包，字节一致 ⇒ 同 hash；
        // `seq == 0` 与 `hash == 0` 都会被 `Receive` 判 malformed，所以 0 钳成 1）。
        public static uint PayloadHash(byte[] packet)
        {
            if (packet == null || packet.Length == 0) return 1u;
            uint hash = 2166136261u;
            for (int i = 0; i < packet.Length; i++) hash = (hash ^ packet[i]) * 16777619u;
            return hash == 0u ? 1u : hash;
        }

        // ---------------------------------------------------------------- MsgEnemyDeath 形状

        // `IsCompletePacket` 的 `case MsgEnemyDeath` 委托这里（Revision 65：判长 = 8 + 14×count + 4，
        // 仍**精确**匹配防截断 —— 旧的 `8 + 14×count` 在升版后一律拒绝，方向是安全的）。
        public static bool IsDeathPacket(byte[] data)
        {
            if (data == null || data.Length < DeathHeaderSize + StreamSeqSize) return false;
            if (BitConverter.ToUInt32(data, 0) != WireProtocol.Magic) return false;
            if (data[4] != MsgEnemyDeath) return false;
            int count = data[6];
            return data.Length == DeathHeaderSize + DeathRecordSize * count + StreamSeqSize;
        }

        // ---------------------------------------------------------------- MsgEnemyDeathAck 0xA4

        public static byte[] BuildAck(byte slot, uint terminal)
        {
            byte[] packet = new byte[AckSize];
            DeathStreamWireWrite(packet, 0, WireProtocol.Magic);
            packet[4] = MsgDeathAck;
            packet[5] = slot;
            packet[6] = 0;                        // flags 保留 0
            packet[7] = WireProtocol.Revision;
            DeathStreamWireWrite(packet, 8, terminal);
            return packet;
        }

        public static bool IsAck(byte[] data, byte revision)
        {
            return data != null && data.Length == AckSize
                && BitConverter.ToUInt32(data, 0) == WireProtocol.Magic
                && data[4] == MsgDeathAck
                && data[7] == revision;
        }

        public static bool ReadAck(byte[] data, byte revision, out byte slot, out uint terminal)
        {
            slot = 0;
            terminal = 0;
            if (!IsAck(data, revision)) return false;
            slot = data[5];
            terminal = BitConverter.ToUInt32(data, 8);
            return true;
        }

        // ---------------------------------------------------------------- 离线夹具

        // 组一条形状合法的死亡包（记录区全 0，够断言判长/seq 往返；`seq = 0` 是刻意的畸形样本位）。
        public static byte[] DeathPacketForTest(uint seq, int recordCount)
        {
            if (recordCount < 0) recordCount = 0;
            if (recordCount > 255) recordCount = 255;
            byte[] packet = new byte[DeathHeaderSize + DeathRecordSize * recordCount + StreamSeqSize];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4);
            packet[4] = MsgEnemyDeath;
            packet[6] = (byte)recordCount;
            packet[7] = WireProtocol.Revision;
            WriteStreamSeq(packet, seq);
            return packet;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct DeathStreamWireBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] internal uint Value;
            [System.Runtime.InteropServices.FieldOffset(0)] internal byte B0;
            [System.Runtime.InteropServices.FieldOffset(1)] internal byte B1;
            [System.Runtime.InteropServices.FieldOffset(2)] internal byte B2;
            [System.Runtime.InteropServices.FieldOffset(3)] internal byte B3;
        }

        private static void DeathStreamWireWrite(byte[] packet, int offset, uint value)
        {
            if (packet == null) throw new ArgumentNullException("destinationArray");
            if (offset < 0) throw new ArgumentOutOfRangeException("destinationIndex");
            if (offset > packet.Length - 4) throw new ArgumentException("Destination array is too short.", "destinationArray");
            DeathStreamWireBytes bytes = new DeathStreamWireBytes();
            bytes.Value = value;
            packet[offset] = bytes.B0;
            packet[offset + 1] = bytes.B1;
            packet[offset + 2] = bytes.B2;
            packet[offset + 3] = bytes.B3;
        }
    }
}
