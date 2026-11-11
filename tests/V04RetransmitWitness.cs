using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // V04 重传见证（0x9D `MsgChestCarryRemove` / 0x5A `MsgPickupRetract`）。
    //
    // 抽取自产品的**真实**方法与常量（由 tests/test_v04_retransmit.ps1 抽取，命中数不等于 1 直接失败）：
    //   src/EtgMultiplayerPickups.cs    : RemovePendingRetract / TickPendingDropRetracts / SendPickupRetract
    //                                     + class PendingDrop + PickupRetractResendCount / PickupRetractResendInterval
    //                                       / MsgPickupRetract / pickupRetractResends,...
    //   src/EtgMultiplayerChestCarry.cs : TickChestCarryResolve / ChestCarryPendingHasUnresolved
    //                                     / RememberHostCarryResolve / ResendHostCarryResolve
    //                                     + class PendingChestCarry + ChestCarryResolvedTokenLimit
    //                                       / hostCarryResolvePackets / hostCarryResolvePacketOrder / chestCarryResolveResends,...
    //
    // 诚实边界：
    //   * 不加载 Unity、不连 Steam、不跑游戏；"线上丢包"由夹具**不投递回执**来模拟（这里只驱动发送侧的
    //     待发队列与有界窗口；主机判重/定向补发是主机侧的既有幂等代码，未在此驱动，见策略审计文档）。
    //   * `BuildPickupControl` / `SendRunPacket` / `SendWorldPacket` / `LogBoth` / `ChestCarryLog` 是夹具桩；
    //     runner 另用**源文本 pin** 断死产品真的把 id 写在第 8..11 字节、真的挂上了新入口、且修前反例已消失。
    //   * `pendingDrops` / `manualPeer` 由夹具建立（状态注入）；产品同名成员未抽取。
    internal static partial class Time
    {
        internal static float unscaledTime;
    }

    internal struct PeerHandle
    {
        public uint value;
    }

    internal sealed class LocalDrop { }
    internal sealed class PickupState { }
    internal sealed class CachedChestData { }
    internal sealed class ChestTeleporterItem { }
    internal sealed class Chest { }

    internal static class V04RetransmitChecks
    {
        internal static int Checks;
        internal static int Failures;
        internal static readonly List<string> FailLog = new List<string>();

        internal static void True(bool value, string message)
        {
            Checks++;
            if (value) return;
            Failures++;
            FailLog.Add(message);
            Console.WriteLine("FAIL " + message);
        }

        internal static void Same(long expected, long actual, string message)
        {
            True(expected == actual, message + " (expected=" + expected + " actual=" + actual + ")");
        }

        internal static void Contains(List<string> lines, string needle, string message)
        {
            for (int i = 0; i < lines.Count; i++)
                if (lines[i].IndexOf(needle, StringComparison.Ordinal) >= 0) { Checks++; return; }
            True(false, message + " (no line contains \"" + needle + "\")");
        }

        internal static void CountLinesContaining(List<string> lines, string needle, int expected, string message)
        {
            int found = 0;
            for (int i = 0; i < lines.Count; i++)
                if (lines[i].IndexOf(needle, StringComparison.Ordinal) >= 0) found++;
            Same(expected, found, message);
        }

        internal static void LastStartsWith(List<string> lines, string prefix, string message)
        {
            True(lines.Count > 0 && lines[lines.Count - 1].StartsWith(prefix, StringComparison.Ordinal),
                message + " (last=\"" + (lines.Count > 0 ? lines[lines.Count - 1] : "<none>") + "\")");
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        // 夹具侧的接线与状态（产品同名成员未抽取）。
        private readonly Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
        internal PeerHandle manualPeer = new PeerHandle();

        internal readonly List<string> witnessRunPackets = new List<string>();
        internal readonly List<string> witnessWorldPackets = new List<string>();
        internal readonly List<uint> witnessWorldTargets = new List<uint>();
        internal readonly List<string> witnessPluginLogs = new List<string>();
        internal readonly List<string> witnessCarryLogs = new List<string>();

        // 产品 `BuildPickupControl(byte type, int id)` 把 id 写在第 8..11 字节；`SendPickupRetract` 把
        // operation 写在第 12..15 字节。runner 用源文本 pin 断死这两条偏移。
        private byte[] BuildPickupControl(byte type, int id)
        {
            byte[] packet = new byte[16];
            packet[4] = type;
            Array.Copy(BitConverter.GetBytes(id), 0, packet, 8, 4);
            return packet;
        }

        private void SendRunPacket(byte[] packet, PeerHandle target)
        {
            witnessRunPackets.Add("0x" + packet[4].ToString("X2")
                + ":net=" + BitConverter.ToInt32(packet, 8)
                + ":op=" + BitConverter.ToInt32(packet, 12));
        }

        private void SendWorldPacket(byte[] packet, PeerHandle target)
        {
            witnessWorldPackets.Add("0x" + packet[4].ToString("X2") + ":len=" + packet.Length);
            witnessWorldTargets.Add(target.value);
        }

        private void LogBoth(string message)
        {
            witnessPluginLogs.Add(message);
        }

        private void ChestCarryLog(string channel, string message)
        {
            witnessCarryLogs.Add(channel + "|" + message);
        }

        private static EtgMultiplayerPlugin witness;

        private static EtgMultiplayerPlugin Witness
        {
            get
            {
                if (witness == null) witness = new EtgMultiplayerPlugin();
                return witness;
            }
        }

        // 每个用例自带干净状态：捕获列表与计数器不允许靠上一条用例的残留来判读。
        private static void ResetWitness()
        {
            EtgMultiplayerPlugin p = Witness;
            p.pendingDrops.Clear();
            p.hostCarryResolvePackets.Clear();
            p.hostCarryResolvePacketOrder.Clear();
            p.witnessRunPackets.Clear();
            p.witnessWorldPackets.Clear();
            p.witnessWorldTargets.Clear();
            p.witnessPluginLogs.Clear();
            p.witnessCarryLogs.Clear();
            p.dropRetractsSent = 0;
            p.pickupRetractResends = 0;
            p.pickupRetractConfirmed = 0;
            p.pickupRetractTimeouts = 0;
            p.chestCarryResolveResends = 0;
            p.chestCarryResolveResent = 0;
            p.chestCarryResolveTimeouts = 0;
        }

        // 与产品 `ProcessHostCarry` 广播的那条 0x9D 同形（长度足够、`[4]` 是 opcode），
        // 这样 `SendWorldPacket` 桩读 `packet[4]` 时不会越界。
        private static byte[] ResolvePacket(uint token, ushort ordinal)
        {
            return ChestCarryWire.BuildRemove(token, new List<ChestCarryWire.RemoveRecord> {
                new ChestCarryWire.RemoveRecord { ordinal = ordinal, quality = 1 } });
        }

        private static PendingDrop NewRetractDrop(int netId, int attempts, float at, int operation)
        {
            PendingDrop drop = new PendingDrop();
            drop.retractNetId = netId;
            drop.retractAttempts = attempts;
            drop.retractAt = at;
            Witness.pendingDrops[operation] = drop;
            return drop;
        }

        private static PendingChestCarry NewCarry(uint token, bool acknowledged, bool unresolved)
        {
            PendingChestCarry carry = new PendingChestCarry();
            carry.token = token;
            carry.packet = new byte[24];
            carry.packet[4] = 0x9D;
            carry.acknowledged = acknowledged;
            // 语义：全部落地 ⇒ `resolved` 全为 true；还有未落地 ⇒ 至少一个 false。
            carry.resolved.Add(!unresolved);
            if (unresolved) carry.resolved.Add(false);
            carry.firstSentAt = 0f;
            return carry;
        }

        private static void CaseW01()
        {
            ResetWitness();
            EtgMultiplayerPlugin p = Witness;
            Time.unscaledTime = 0f;
            PendingDrop drop = NewRetractDrop(0x51, 1, 0.5f, 7);
            // 与产品 `HandlePickupDropAck` 的 LocalGameReclaimed 分支同一调用：立刻发第一份撤回。
            p.SendPickupRetract(drop.retractNetId, 7);
            V04RetransmitChecks.Same(1, p.witnessRunPackets.Count, "0x5A first retract goes out with the ack");
            // 三拍：首发已计入总预算（=PickupRetractResendCount），0.5 / 1.0 各补发一次，1.5 时预算用尽 ⇒ 明确放弃。
            for (int i = 0; i < 4; i++) { Time.unscaledTime += 0.5f; p.TickPendingDropRetracts(); }
            V04RetransmitChecks.Same(PickupRetractResendCount, p.witnessRunPackets.Count,
                "0x5A retract attempts stay inside PickupRetractResendCount");
            V04RetransmitChecks.Same(PickupRetractResendCount - 1, p.pickupRetractResends,
                "0x5A resend counter matches the bounded attempts");
            V04RetransmitChecks.Same(1, p.pickupRetractTimeouts, "0x5A logs exactly one explicit give-up");
            V04RetransmitChecks.Same(0, p.pendingDrops.Count, "0x5A gives up and removes the pending entry");
            V04RetransmitChecks.Contains(p.witnessPluginLogs, "Pickup retract gave up net=81 operation=7 attempts=3",
                "0x5A give-up is logged with net/operation/attempts");
            // 预算用尽后再 tick：不再发、不再记。
            Time.unscaledTime += 5f;
            p.TickPendingDropRetracts();
            V04RetransmitChecks.Same(PickupRetractResendCount, p.witnessRunPackets.Count,
                "0x5A stops sending after the attempts run out");
            V04RetransmitChecks.Same(1, p.pickupRetractTimeouts, "0x5A give-up is not repeated every tick");
            int retractOnly = 0;
            for (int i = 0; i < p.witnessRunPackets.Count; i++)
                if (p.witnessRunPackets[i].StartsWith("0x5A:", StringComparison.Ordinal)) retractOnly++;
            V04RetransmitChecks.Same(p.witnessRunPackets.Count, retractOnly, "0x5A never re-sends the drop packet (0x50)");
            V04RetransmitChecks.Contains(p.witnessRunPackets, "0x5A:net=81:op=7",
                "0x5A resend carries the same net id and operation id");
        }

        private static void CaseW02()
        {
            ResetWitness();
            EtgMultiplayerPlugin p = Witness;
            Time.unscaledTime = 100f;
            NewRetractDrop(12, 1, 200f, 9);
            PendingDrop plain = new PendingDrop();
            plain.sentAt = 0f;
            p.pendingDrops[10] = plain;
            // 主机的移除广播落地 ⇒ 待发条目收工。
            p.RemovePendingRetract(12);
            V04RetransmitChecks.Same(1, p.pickupRetractConfirmed, "0x5A removal broadcast confirms the pending retract");
            V04RetransmitChecks.Same(1, p.pendingDrops.Count, "0x5A confirms only the matching entry");
            V04RetransmitChecks.True(p.pendingDrops.ContainsKey(10), "0x5A leaves unrelated pending entries alone");
            p.TickPendingDropRetracts();
            V04RetransmitChecks.Same(0, p.witnessRunPackets.Count, "0x5A confirmed retract never re-sends");
            p.RemovePendingRetract(0);
            p.RemovePendingRetract(999);
            V04RetransmitChecks.Same(1, p.pickupRetractConfirmed, "0x5A unknown/zero net id never confirms anything");
        }

        private static void CaseW03()
        {
            ResetWitness();
            EtgMultiplayerPlugin p = Witness;
            Time.unscaledTime = 0f;
            p.manualPeer = new PeerHandle();
            p.manualPeer.value = 0xABCDu;
            PendingChestCarry carry = NewCarry(0xC0FFEEu, true, true);
            V04RetransmitChecks.True(p.TickChestCarryResolve(carry, carry.token, 0f), "0x9D unresolved carry takes over the tick");
            V04RetransmitChecks.Same(1, p.witnessWorldPackets.Count, "0x9D re-asks once");
            V04RetransmitChecks.Same(1, p.chestCarryResolveResends, "0x9D re-ask counter advances");
            V04RetransmitChecks.Same(0, p.chestCarryResolveTimeouts, "0x9D is still inside the window");
            V04RetransmitChecks.Same(0xABCD, p.witnessWorldTargets[0], "0x9D re-ask is addressed to the manual peer");
            V04RetransmitChecks.Contains(p.witnessCarryLogs,
                "resolve|CHESTCARRY: token=12648430 registered but unresolved; re-asking", "0x9D re-ask is logged");
            V04RetransmitChecks.True(p.TickChestCarryResolve(carry, carry.token, ChestCarryRemoveResendInterval),
                "0x9D still owns the tick inside the window");
            V04RetransmitChecks.Same(2, p.witnessWorldPackets.Count, "0x9D keeps re-asking inside the window");
            float late = ChestCarryRemoveResendWindow + 1f;
            V04RetransmitChecks.True(p.TickChestCarryResolve(carry, carry.token, late), "0x9D window expiry still consumes the tick");
            V04RetransmitChecks.Same(2, p.witnessWorldPackets.Count, "0x9D stops re-asking after the window");
            V04RetransmitChecks.Same(1, p.chestCarryResolveTimeouts, "0x9D window expiry is counted once");
            V04RetransmitChecks.CountLinesContaining(p.witnessCarryLogs, "unresolved for", 1, "0x9D give-up is logged once");
            p.TickChestCarryResolve(carry, carry.token, late + 10f);
            V04RetransmitChecks.Same(1, p.chestCarryResolveTimeouts, "0x9D give-up is not repeated every tick");
            V04RetransmitChecks.Same(2, p.witnessWorldPackets.Count, "0x9D never re-asks after giving up");
        }

        private static void CaseW04()
        {
            ResetWitness();
            EtgMultiplayerPlugin p = Witness;
            PendingChestCarry resolved = NewCarry(0x11u, true, false);
            V04RetransmitChecks.True(!p.TickChestCarryResolve(resolved, resolved.token, 1000f),
                "0x9D fully resolved carry falls through to the normal path");
            PendingChestCarry slow = NewCarry(0x12u, true, true);
            slow.slow = true;
            V04RetransmitChecks.True(!p.TickChestCarryResolve(slow, slow.token, 1000f), "0x9D slow-retry carry keeps its own path");
            PendingChestCarry unacked = NewCarry(0x13u, false, true);
            V04RetransmitChecks.True(!p.TickChestCarryResolve(unacked, unacked.token, 1000f),
                "0x9D unacknowledged carry keeps the announce path");
            V04RetransmitChecks.Same(0, p.chestCarryResolveResends, "0x9D neither path counts as a resolve re-ask");
        }

        private static void CaseW05()
        {
            ResetWitness();
            EtgMultiplayerPlugin p = Witness;
            for (uint token = 1; token <= 130u; token++) p.RememberHostCarryResolve(token, ResolvePacket(token, 0));
            V04RetransmitChecks.Same(ChestCarryResolvedTokenLimit, p.hostCarryResolvePackets.Count,
                "0x9D host memory is bounded by ChestCarryResolvedTokenLimit");
            V04RetransmitChecks.Same(ChestCarryResolvedTokenLimit, p.hostCarryResolvePacketOrder.Count,
                "0x9D host order list stays in step with the map");
            p.RememberHostCarryResolve(130u, ResolvePacket(130u, 1));
            p.RememberHostCarryResolve(130u, ResolvePacket(130u, 2));
            p.RememberHostCarryResolve(130u, ResolvePacket(130u, 3));
            p.RememberHostCarryResolve(130u, ResolvePacket(130u, 1));
            uint cachedToken;
            List<ChestCarryWire.RemoveRecord> cached;
            V04RetransmitChecks.True(ChestCarryWire.ReadRemove(p.hostCarryResolvePackets[130u],
                out cachedToken, out cached), "cached cumulative packet is valid wire");
            V04RetransmitChecks.Same(4, cached.Count, "all four ordinals survive multiple batches and duplicates");
            for (int i = 0; i < 4; i++)
                V04RetransmitChecks.Same(i, cached[i].ordinal, "cached ordinal preserved");
            V04RetransmitChecks.Same(ChestCarryResolvedTokenLimit, p.hostCarryResolvePackets.Count,
                "0x9D remembering the same token again does not grow the map");
            int before = p.witnessWorldPackets.Count;
            p.ResendHostCarryResolve(p.manualPeer, 1u);   // 已被淘汰
            V04RetransmitChecks.Same(before, p.witnessWorldPackets.Count, "0x9D an evicted token cannot be re-sent");
            p.ResendHostCarryResolve(p.manualPeer, 130u);
            V04RetransmitChecks.Same(before + 1, p.witnessWorldPackets.Count, "0x9D a known token is re-sent once");
            V04RetransmitChecks.Same(1, p.chestCarryResolveResent, "0x9D host resend counter advances");
            V04RetransmitChecks.Contains(p.witnessCarryLogs, "resolve|CHESTCARRY: resolve re-sent token=130",
                "0x9D host resend is logged");
            V04RetransmitChecks.LastStartsWith(p.witnessWorldPackets, "0x9D:", "0x9D host resend ships the remembered 0x9D packet");
            V04RetransmitChecks.Same(0xABCD, p.witnessWorldTargets[p.witnessWorldTargets.Count - 1],
                "0x9D host resend goes to the announce retry's peer");
        }

        internal static int RunWitness(string[] args)
        {
            bool smoke = false;
            for (int i = 0; i < args.Length; i++) if (args[i] == "--smoke") smoke = true;
            Console.WriteLine("V04_RETRANSMIT mode=" + (smoke ? "smoke" : "full"));
            CaseW01();
            CaseW02();
            CaseW03();
            CaseW04();
            CaseW05();
            Console.WriteLine("V04_RETRANSMIT checks=" + V04RetransmitChecks.Checks + " failures=" + V04RetransmitChecks.Failures);
            return V04RetransmitChecks.Failures == 0 ? 0 : 1;
        }
    }

    internal static class V04RetransmitMain
    {
        private static int Main(string[] args)
        {
            return EtgMultiplayerPlugin.RunWitness(args);
        }
    }
}
