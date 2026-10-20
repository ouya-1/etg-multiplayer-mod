using System;
using System.Collections.Generic;

// #246 离线 smoke：F1/F2（0x77 24B 头 roundtrip/版本拒绝）+ F3（会话/楼层/绑定门）。
// Unity-free；正例走产品 BuildPlayerShotHeader/IsCompletePlayerShotPacket 抽取成员，
// fixture 只提供 Peer/owner 链的最小引导，不复制产品逻辑。
// F4/F5 只有 builder 级部分证据（header 字段/序列单调），收端去重与中继缓存路径 UNCOVERED；
// F6b/F7/F8-F17（0x30 头/handler 门/拆包/时钟语义）本 smoke 显式标 UNCOVERED（不冒充 PASS）。
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 4;
        private const uint Magic = 0x47544d50;
        // 产品 PlayerShotOwnerLease 引用这两个类型；smoke 只判断头字段，给最小声明。
        private sealed class Peer { }
        private struct PeerHandle { }
        private const byte MsgPlayerShots = 0x77, MsgPlayerShotEnds = 0x78;
        private const byte ProtocolRevision = /* REVISION */135;

        // 产品 BuildPlayerShotHeader 只调用本引导填写 localPlayerShotOwner（真实实现依赖 Peer/会话链）。
        private bool PrepareLocalPlayerShotOwner()
        {
            if (localPlayerShotOwner == null)
                localPlayerShotOwner = new PlayerShotOwnerLease { slot = 1, floor = 2, binding = 0xAABBCCDDu };
            return true;
        }

        private static int checks, failures;
        private static void Case(string name, Func<bool> body)
        {
            checks++;
            bool passed;
            try { passed = body(); }
            catch (Exception error) { Console.WriteLine("CASE_ERROR " + name + " " + error); passed = false; }
            if (!passed) failures++;
            Console.WriteLine((passed ? "PASS " : "FAIL ") + name);
        }

        private static bool SameHeader(byte[] packet, byte type, byte slot, byte count, uint sequence,
            int floor, uint binding, uint sourceMillis)
        {
            return packet != null && packet.Length == PlayerShotHeaderSize + count * PlayerShotRecordSize
                && BitConverter.ToUInt32(packet, 0) == Magic && packet[4] == type && packet[5] == slot
                && packet[6] == count && packet[7] == ProtocolRevision
                && BitConverter.ToUInt32(packet, 8) == sequence
                && BitConverter.ToInt32(packet, 12) == floor
                && BitConverter.ToUInt32(packet, 16) == binding
                && BitConverter.ToUInt32(packet, PlayerShotSourceOffset) == sourceMillis;
        }

        public static int Main(string[] args)
        {
            Case("F1", delegate
            {
                byte[] packet = BuildPlayerShotHeader(MsgPlayerShots, 1, PlayerShotRecordSize, 123456u);
                return SameHeader(packet, MsgPlayerShots, 1, 1, 1u, 2, 0xAABBCCDDu, 123456u)
                    && IsCompletePlayerShotPacket(packet, false);
            });
            Case("F2", delegate
            {
                byte[] packet = BuildPlayerShotHeader(MsgPlayerShots, 1, PlayerShotRecordSize, 123456u);
                packet[7] = 134;
                bool rejectLow = !IsCompletePlayerShotPacket(packet, false);
                packet[7] = 136;
                bool rejectHigh = !IsCompletePlayerShotPacket(packet, false);
                packet[7] = ProtocolRevision;
                byte[] shortPacket = new byte[PlayerShotHeaderSize + PlayerShotRecordSize - 1];
                Array.Copy(packet, shortPacket, shortPacket.Length);
                return rejectLow && rejectHigh && !IsCompletePlayerShotPacket(shortPacket, false)
                    && IsCompletePlayerShotPacket(packet, false);
            });
            Case("F3", delegate
            {
                byte[] packet = BuildPlayerShotHeader(MsgPlayerShots, 1, PlayerShotRecordSize, 1u);
                byte[] sequenceZero = (byte[])packet.Clone();
                sequenceZero[8] = sequenceZero[9] = sequenceZero[10] = sequenceZero[11] = 0;
                byte[] floorNegative = (byte[])packet.Clone();
                BitConverter.GetBytes(-1).CopyTo(floorNegative, 12);
                byte[] bindingZero = (byte[])packet.Clone();
                BitConverter.GetBytes(0u).CopyTo(bindingZero, 16);
                byte[] slotOutOfRange = (byte[])packet.Clone();
                slotOutOfRange[5] = (byte)(MaxPeers + 1);
                bool reject = !IsCompletePlayerShotPacket(sequenceZero, false)
                    && !IsCompletePlayerShotPacket(floorNegative, false)
                    && !IsCompletePlayerShotPacket(bindingZero, false)
                    && !IsCompletePlayerShotPacket(slotOutOfRange, false);
                // F3 的 host 归属路径（TryPlayerShotOwner/PlayerShotOwnerContextCurrent）依赖 Peer 会话链，本 smoke 不覆盖。
                return reject;
            });
            // F4/F5 部分证据（非 PASS 状态）：builder 级序列单调与同源头字段稳定性；
            // 收端去重（HandlePlayerShots）与中继缓存（EnqueuePlayerShotRelay/BuildPlayerShotProductionBatch）
            // 不在 Lease-only 抽取集，保持 UNCOVERED，交完整夹具窗口。
            try
            {
                byte[] first = BuildPlayerShotHeader(MsgPlayerShots, 1, PlayerShotRecordSize, 777u);
                byte[] second = BuildPlayerShotHeader(MsgPlayerShots, 1, PlayerShotRecordSize, 777u);
                uint firstSequence = BitConverter.ToUInt32(first, 8);
                uint secondSequence = BitConverter.ToUInt32(second, 8);
                bool monotonic = secondSequence == firstSequence + 1 && firstSequence != 0 && secondSequence != 0;
                bool headerTimeStable = BitConverter.ToUInt32(first, PlayerShotSourceOffset) == 777u
                    && BitConverter.ToUInt32(second, PlayerShotSourceOffset) == 777u
                    && BitConverter.ToInt32(first, 12) == BitConverter.ToInt32(second, 12)
                    && BitConverter.ToUInt32(first, 16) == BitConverter.ToUInt32(second, 16);
                Console.WriteLine((monotonic && headerTimeStable ? "PARTIAL F4" : "PARTIAL-FAIL F4")
                    + " builder-sequence-monotonic=header-time-stable; receiver-dedupe=UNCOVERED");
                Console.WriteLine((headerTimeStable ? "PARTIAL F5" : "PARTIAL-FAIL F5")
                    + " header-time-fields-stable; relay-copy-fidelity=UNCOVERED");
            }
            catch (Exception error) { Console.WriteLine("PARTIAL-FAIL F4/F5 " + error.Message); }
            Console.WriteLine("HYBRID-SOURCE-CLOCK checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
