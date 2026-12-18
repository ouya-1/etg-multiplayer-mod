using System;
using System.Text;
using UnityEngine;
using DeathPort = EtgMultiplayer.EtgMultiplayerPlugin.DeathStreamPort;
using DeathState = EtgMultiplayer.EtgMultiplayerPlugin.DeathStreamState;

namespace EtgMultiplayer
{
    // W-1（Revision 65 批次）：死亡描述符的可靠流 —— 发送编号、接收按序消费、水位回报、定向补发。
    //
    // 形态（设计依据见 `WireProtocol` 的 65 段注释与 `DeathStreamWire` 文件头）：
    //   主机   每包分配本层流序号（`NextDeathStreamSeq`），入 recent 环（15s / 24 条，带 seq）；
    //          `DrainDeathDescriptorResends` 按**每槽位已回报的 terminal** 定向补发环内
    //          `seq > terminal` 的包（最小 seq 优先 ⇒ 先推进前缀），per-peer 0.5s 节流、每轮 ≤8 条。
    //   客户端 `OfferDeathPacketToStream` 整包 Observe 进 `ReliableStreamRegistry` 的 Death 域
    //          （ONE host broadcast stream per floor，同 Blank relay 的 binding=0 口径）：
    //          重复包去重、空洞之后整包挂起（`deathStreamHold`）、游标命中才 `ParseDeathRecords`；
    //          每次消费推进后 dirty，按 ≥0.1s 节流 + 5s keepalive 回 `MsgEnemyDeathAck`（0xA4）。
    //   空洞   超过 `DeathStreamGapGrace` 仍没补上 ⇒ `AbandonMissingHead` 显式越过
    //          （与 `TickBlankRelayGap` 同型）；被越过的死亡走 legacy 顺序回退 —— 与今天丢包的
    //          行为同型。环出环而客户端还没收到的包同理（15s > 3s ⇒ 先超时放弃）。
    //   换层   `ClearDeathDescriptorResends`（`ClearEnemies` 的楼层级清理）把 Death 域 namespace
    //          整域 DropWhere（floor=0 通配）、发送序号归 0、消费游标归 1、挂起表/水位表清空。
    //
    // 被取代的旧机制（保留失败面，不复用）：P3-1 的 6 次盲重发队列（`deathDescriptorResends`）
    // 与 E7 的"重连补播死亡环"（`ReplayRecentDeathDescriptors` 的死亡半边）——两者都由
    // "水位补发"覆盖：新 peer / 重连 peer 的 ACK 水位为 0 或被清 ⇒ 环内全量自动重推。
    internal static class DeathStreamReplication
    {
        // ---- 常量 ----
        private const float DeathAckMinInterval = 0.1f;     // 客户端 ACK 最小间隔（防每包一发）
        private const float DeathAckKeepalive = 5f;         // ACK 兜底重发（covers "terminal 不再变化"）
        private const float DeathRedeliverInterval = 0.5f;  // 主机 per-peer 补发节流（沿用旧重发节奏）
        private const int DeathRedeliverPerPass = 8;        // 每 peer 每轮最多补几条（正序 ⇒ 最小 seq 优先）
        private const float DeathStreamGapGrace = 3f;       // 前缀空洞超时（6 个补发窗口；环 15s 有界）
        private const int DeathStreamHoldCapacity = 512;    // 挂起表硬上限（Receive 的 GapWindow=256 先挡一道）

        // ---- 命名空间与接收器 ----

        // ONE host broadcast stream per floor（binding=0 = host 广播域，同 `BlankRelayReceiver`）。
        private static ReliableTransactionReceiver DeathStreamReceiver(DeathPort port)
        {
            int floor = port.Floor;
            var key = new ReliableStreamRegistry.NamespaceKey(port.Session, WireProtocol.OriginKey(0u),
                floor <= 0 ? (ushort)0 : (ushort)floor, TransactionDomains.Death);
            return port.Streams.ReceiverFor(key);
        }

        // 主机：本层下一个流序号。
        internal static uint NextDeathStreamSeq(DeathState deathStreamState)
        {
            return ++deathStreamState.deathStreamSeq;
        }

        // ---- 客户端：接收与按序消费 ----

        // `HandleEnemyDeath` 的流半边：Observe → 去重/挂起 → 游标命中才解析。
        internal static void OfferDeathPacketToStream(DeathPort port, byte[] data)
        {
            if (!port.IsClient) return;
            DeathState deathStreamState = port.State;
            uint seq = DeathStreamWire.ReadStreamSeq(data);
            if (seq == 0) { deathStreamState.deathStreamRefused++; return; }
            ReliableTransactionReceiver stream = DeathStreamReceiver(port);
            TransactionReceiveResult result = stream.Receive(seq,
                new TransactionKey(port.CurrentBranchId(), WireProtocol.OriginKey(0u),
                    TransactionDomains.Death, seq),
                DeathStreamWire.PayloadHash(data), Time.unscaledTime);
            if (result.Outcome == ReceiveOutcome.Duplicate)
            {
                // 补发重投已消费的包 / 同一包重复到达：静默去重（计数可见）。
                deathStreamState.deathStreamDuplicates++;
                return;
            }
            if (result.Outcome == ReceiveOutcome.AcceptedInOrder
                || result.Outcome == ReceiveOutcome.AcceptedOutOfOrder)
            {
                deathStreamState.deathStreamAccepted++;
                if (deathStreamState.deathStreamHold.Count >= DeathStreamHoldCapacity)
                {
                    // 硬上限兜底（理论到不了：GapWindow=256 先拒）——拒新不拒旧。
                    deathStreamState.deathStreamRefused++;
                    return;
                }
                deathStreamState.deathStreamHold[seq] = data;
                if (result.Outcome == ReceiveOutcome.AcceptedOutOfOrder) deathStreamState.deathStreamHeld++;
                ConsumeDeathHoldInOrder(port, stream);
                return;
            }
            if (result.Outcome == ReceiveOutcome.NeedBaseline)
            {
                if (deathStreamState.deathStreamBaselineSince < 0f) deathStreamState.deathStreamBaselineSince = Time.unscaledTime;
                if (deathStreamState.deathStreamMinObservedSeq == 0UL || seq < deathStreamState.deathStreamMinObservedSeq)
                {
                    deathStreamState.deathStreamMinObservedSeq = seq;
                    deathStreamState.deathStreamBaselinePacket = data;
                }
            }
            // NeedBaseline（超前前缀 ≥256）/ Busy / RejectInvalid / ProtocolError / Covered：拒收计数。
            // 超前只在"前缀卡死超过窗口"时出现，gap 超时把前缀推过去之后补发会重投。
            deathStreamState.deathStreamRefused++;
        }

        // 严格按序消费：游标命中 hold 才执行；执行完 Commit 推进 Receiver 前缀（窗口跟着走）。
        private static void ConsumeDeathHoldInOrder(DeathPort port, ReliableTransactionReceiver stream)
        {
            DeathState deathStreamState = port.State;
            byte[] packet;
            while (deathStreamState.deathStreamHold.TryGetValue(deathStreamState.nextDeathConsume, out packet))
            {
                deathStreamState.deathStreamHold.Remove(deathStreamState.nextDeathConsume);
                stream.Commit(deathStreamState.nextDeathConsume, DeathStreamWire.PayloadHash(packet));
                port.Parse(packet);
                deathStreamState.nextDeathConsume++;
                deathStreamState.deathStreamConsumed++;
                deathStreamState.deathAckDirty = true;
                deathStreamState.deathStreamGapSince = -1f;
                if (deathStreamState.deathStreamBaselineSince >= 0f) deathStreamState.deathStreamBaselineSince = Time.unscaledTime;
            }
        }

        // 客户端每帧：有跟踪内容而游标处是洞 ⇒ 计时；超时显式放弃（前缀越过），继续消费。
        internal static void TickDeathStreamGap(DeathPort port)
        {
            DeathState deathStreamState = port.State;
            if (!port.IsClient || !port.Started)
            {
                deathStreamState.deathStreamGapSince = -1f;
                deathStreamState.deathStreamBaselineSince = -1f;
                deathStreamState.deathStreamMinObservedSeq = 0UL;
                deathStreamState.deathStreamBaselinePacket = null;
                return;
            }
            ReliableTransactionReceiver stream = DeathStreamReceiver(port);
            if (stream.TrackedCount == 0 && deathStreamState.deathStreamBaselineSince >= 0f
                && deathStreamState.deathStreamMinObservedSeq >= stream.TerminalPrefix + ReliableTransactionReceiver.GapWindow
                && Time.unscaledTime - deathStreamState.deathStreamBaselineSince > DeathStreamGapGrace)
            {
                stream.SetBase(deathStreamState.deathStreamMinObservedSeq);
                deathStreamState.nextDeathConsume = stream.TerminalPrefix;
                deathStreamState.deathAckDirty = true;
            }
            if (deathStreamState.deathStreamBaselinePacket != null
                && deathStreamState.deathStreamMinObservedSeq < stream.TerminalPrefix + ReliableTransactionReceiver.GapWindow)
            {
                byte[] packet = deathStreamState.deathStreamBaselinePacket;
                bool covered = deathStreamState.deathStreamMinObservedSeq < stream.TerminalPrefix;
                deathStreamState.deathStreamBaselinePacket = null;
                deathStreamState.deathStreamBaselineSince = -1f;
                deathStreamState.deathStreamMinObservedSeq = 0UL;
                if (!covered) OfferDeathPacketToStream(port, packet);
            }
            bool hole = stream.TrackedCount > 0
                && stream.StateOfSequence(stream.TerminalPrefix) == TxnState.Unknown;
            if (!hole)
            {
                deathStreamState.deathStreamGapSince = -1f;
                return;
            }
            if (deathStreamState.deathStreamGapSince < 0f)
            {
                deathStreamState.deathStreamGapSince = Time.unscaledTime;
                return;
            }
            if (Time.unscaledTime - deathStreamState.deathStreamGapSince <= DeathStreamGapGrace) return;
            int remaining = ReliableTransactionReceiver.GapWindow;
            while (remaining-- > 0 && stream.TrackedCount > 0
                && stream.StateOfSequence(stream.TerminalPrefix) == TxnState.Unknown
                && stream.AbandonMissingHead(stream.TerminalPrefix, 1u))
            {
                deathStreamState.deathStreamAbandons++;
                // 游标与 Receiver 对齐（abandon 后 prefix = 旧 seq + 1），挂起表里越过的包继续按序消费。
                deathStreamState.nextDeathConsume = stream.TerminalPrefix;
                deathStreamState.deathAckDirty = true;
            }
            ConsumeDeathHoldInOrder(port, stream);
            deathStreamState.deathStreamGapSince = -1f;
        }

        // 客户端：水位回报。terminal 变化即发（≥0.1s 节流）；另加 5s keepalive 兜底
        // （covers "terminal 不再变化但上一发 ACK 丢了"的静默卡水位）。
        internal static void SendDeathAckIfDue(DeathPort port)
        {
            if (!port.IsClient || !port.HasManualPeer || !port.Started) return;
            DeathState deathStreamState = port.State;
            float now = Time.unscaledTime;
            if (now < deathStreamState.deathAckNextSendAt) return;
            if (!deathStreamState.deathAckDirty && now - deathStreamState.deathAckLastSent < DeathAckKeepalive) return;
            uint terminal = deathStreamState.nextDeathConsume > 1UL ? (uint)(deathStreamState.nextDeathConsume - 1UL) : 0u;
            // `SendWorldPacket` 是 void：会话闸门挡掉时内部计入 `worldPacketsDroppedNoSession`，
            // 这里照发不误 —— keepalive 兜底，下一拍再来；不会因为一发失败而静默卡死。
            port.Send(DeathStreamWire.BuildAck(port.Slot, terminal), port.Host);
            deathStreamState.deathAckDirty = false;
            deathStreamState.deathAckLastSent = now;
            deathStreamState.deathAckNextSendAt = now + DeathAckMinInterval;
            deathStreamState.deathStreamAcksSent++;
        }

        // ---- 主机：ACK 接收与定向补发 ----

        // `HandleClientWorldPacket` 的 0xA4 分支：槽位取**连接的分配结果**，不信包内自称；
        // terminal 取最大（乱序/迟到的旧 ACK 不倒退水位）。
        internal static void HandleDeathAckPacket(DeathState deathStreamState, byte[] data, EtgMultiplayerPlugin.Peer connection, byte revision)
        {
            byte slotInPacket;
            uint terminal;
            if (!DeathStreamWire.ReadAck(data, revision, out slotInPacket, out terminal))
            {
                deathStreamState.deathStreamRefused++;
                return;
            }
            if (connection == null || connection.assignedSlot <= 0) return;
            int slot = connection.assignedSlot;
            uint existing;
            if (deathStreamState.deathAckBySlot.TryGetValue(slot, out existing))
            {
                if (terminal < existing)
                {
                    deathStreamState.deathStreamAckRegressions++;
                    terminal = existing;
                }
            }
            deathStreamState.deathAckBySlot[slot] = terminal;
            deathStreamState.deathStreamAcksReceived++;
        }

        // 定向补发（由 `DrainDeathDescriptorResends` 调用，见 Mod.cs 的改体注释）：
        // 对每个健康 peer，把环内 seq > terminal 的包按**最小 seq 优先**补发（先推进前缀），
        // per-peer 0.5s 节流、每轮 ≤8 条；环 15s 出环即弃（届时客户端 gap 超时显式越过）。
        internal static void DrainDeathStreamRedelivery(DeathPort port, float now)
        {
            if (port.RecentCount == 0) return;
            DeathState deathStreamState = port.State;
            foreach (var peer in port.Peers)
            {
                if (peer == null || peer.assignedSlot <= 0 || peer.lastRx >= DeathPort.Timeout) continue;
                float nextAt;
                if (deathStreamState.deathRedeliverNextAt.TryGetValue(peer.assignedSlot, out nextAt) && now < nextAt)
                    continue;
                uint terminal;
                if (!deathStreamState.deathAckBySlot.TryGetValue(peer.assignedSlot, out terminal)) terminal = 0u;
                int sent = 0;
                for (int i = 0; i < port.RecentCount && sent < DeathRedeliverPerPass; i++)
                {
                    uint seq;
                    byte[] packet = port.RecentAt(i, out seq);
                    if (packet == null || seq <= terminal) continue;
                    port.Send(packet, peer.handle);
                    deathStreamState.deathStreamRedeliveries++;
                    // 沿用 diag 的 `:res` 字段（语义改为"按水位补发次数"，字段与行名不动）。
                    port.CountRedelivery();
                    sent++;
                }
                if (sent > 0) deathStreamState.deathStreamRedeliverPasses++;
                deathStreamState.deathRedeliverNextAt[peer.assignedSlot] = now + DeathRedeliverInterval;
            }
        }

        // 断连（`Session.DropConnection`）：该槽位的水位与补发节流作废，重连后从 0 重新报。
        internal static void ForgetDeathAckForSlot(DeathState deathStreamState, int slot)
        {
            deathStreamState.deathAckBySlot.Remove(slot);
            deathStreamState.deathRedeliverNextAt.Remove(slot);
        }

        // ---- 换层/重置（由 `ClearDeathDescriptorResends` 调用，`ClearEnemies` 的楼层级清理路径）----

        internal static void ClearDeathStreamState(DeathPort port)
        {
            DeathState deathStreamState = port.State;
            // Death 域的 receiver 命名空间整域丢弃（floor=0 通配）：旧层前缀/挂起记录不进新层，
            // 新层从序号 1 开始等待首包。
            int dropped = port.Streams.DropWhere(port.Session, Guid.Empty, 0, TransactionDomains.Death);
            if (dropped > 0) port.Log("Death stream namespaces dropped on floor reset: " + dropped);
            deathStreamState.deathStreamSeq = 0;
            deathStreamState.nextDeathConsume = 1UL;
            deathStreamState.deathStreamHold.Clear();
            deathStreamState.deathStreamGapSince = -1f;
            deathStreamState.deathStreamBaselineSince = -1f;
            deathStreamState.deathStreamMinObservedSeq = 0UL;
            deathStreamState.deathStreamBaselinePacket = null;
            deathStreamState.deathAckDirty = false;
            deathStreamState.deathAckBySlot.Clear();
            deathStreamState.deathRedeliverNextAt.Clear();
            // 环也换层清：补发只对**本层**负责（旧层死亡不进新层，新层实体 id 从 0 重新编号）。
            port.ClearRecent();
        }

        // ---- 诊断（有界：6 个定长计数器，进周期 diag 行）----

        internal static string DescribeDeathStream(DeathState deathStreamState)
        {
            StringBuilder sb = deathStreamState.deathStreamDiagScratch;
            sb.Length = 0;
            sb.Append("dstrm=");
            sb.Append(deathStreamState.deathStreamConsumed).Append('/').Append(deathStreamState.deathStreamHeld)
              .Append('/').Append(deathStreamState.deathStreamDuplicates).Append('/').Append(deathStreamState.deathStreamRefused)
              .Append('/').Append(deathStreamState.deathStreamRedeliveries).Append('/').Append(deathStreamState.deathStreamAbandons);
            sb.Append(":dack=").Append(deathStreamState.deathStreamAcksSent).Append('/').Append(deathStreamState.deathStreamAcksReceived)
              .Append('/').Append(deathStreamState.deathStreamAckRegressions);
            return sb.ToString();
        }
    }
}
