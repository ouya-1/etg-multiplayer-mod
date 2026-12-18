using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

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
    public partial class EtgMultiplayerPlugin
    {
        // ---- 常量 ----
        private const float DeathAckMinInterval = 0.1f;     // 客户端 ACK 最小间隔（防每包一发）
        private const float DeathAckKeepalive = 5f;         // ACK 兜底重发（covers "terminal 不再变化"）
        private const float DeathRedeliverInterval = 0.5f;  // 主机 per-peer 补发节流（沿用旧重发节奏）
        private const int DeathRedeliverPerPass = 8;        // 每 peer 每轮最多补几条（正序 ⇒ 最小 seq 优先）
        private const float DeathStreamGapGrace = 3f;       // 前缀空洞超时（6 个补发窗口；环 15s 有界）
        private const int DeathStreamHoldCapacity = 512;    // 挂起表硬上限（Receive 的 GapWindow=256 先挡一道）

        private sealed class DeathStreamState
        {
            // ---- 主机状态 ----
            // 本层已分配的最后一个流序号（换层归 0；每发一包 ++；seq 0 保留不用）。
            public uint deathStreamSeq;
            // 每槽位已回报的 terminal 与该槽位下一次允许补发的时刻。
            public readonly Dictionary<int, uint> deathAckBySlot = new Dictionary<int, uint>();
            public readonly Dictionary<int, float> deathRedeliverNextAt = new Dictionary<int, float>();

            // ---- 客户端状态 ----
            // 下一个要按序消费的 seq；新流从 1 开始，重连窗口外的基线单独计时。
            public ulong nextDeathConsume = 1UL;
            // 空洞之后整包挂起的载荷（Receive 已按 GapWindow 挡超前，本表天然有界）。
            public readonly Dictionary<ulong, byte[]> deathStreamHold = new Dictionary<ulong, byte[]>();
            // 前缀空洞的起始时刻（-1 = 无洞）。
            public float deathStreamGapSince = -1f;
            public float deathStreamBaselineSince = -1f;
            public ulong deathStreamMinObservedSeq;
            public byte[] deathStreamBaselinePacket;
            // terminal 是否变过 / 下一次允许发 ACK 的时刻 / 上次真正发出的时刻。
            public bool deathAckDirty;
            public float deathAckNextSendAt;
            public float deathAckLastSent = -9999f;

            // ---- 计数（全部有界：计数器进 diag 行，不产生变长日志）----
            public long deathStreamAccepted, deathStreamDuplicates, deathStreamRefused;
            public long deathStreamHeld, deathStreamConsumed, deathStreamAbandons;
            public long deathStreamRedeliveries, deathStreamRedeliverPasses;
            public long deathStreamAcksSent, deathStreamAcksReceived, deathStreamAckRegressions;

            // 复用一个 StringBuilder（diag 每帧拼接，不新增每帧分配）。
            public readonly StringBuilder deathStreamDiagScratch = new StringBuilder(96);
        }

        private readonly DeathStreamState deathStreamState = new DeathStreamState();

        // ---- 命名空间与接收器 ----

        // ONE host broadcast stream per floor（binding=0 = host 广播域，同 `BlankRelayReceiver`）。
        private ReliableStreamRegistry.NamespaceKey DeathStreamNamespace(ushort floor)
        {
            return new ReliableStreamRegistry.NamespaceKey(
                wireSessionId, WireProtocol.OriginKey(0u), floor, TransactionDomains.Death);
        }

        private ushort NormalizedDeathFloor()
        {
            int floor = IsClient ? myFloor : hostFloorCounter;
            return floor <= 0 ? (ushort)0 : (ushort)floor;
        }

        private ReliableTransactionReceiver DeathStreamReceiver()
        {
            return blankStreams.ReceiverFor(DeathStreamNamespace(NormalizedDeathFloor()));
        }

        // 主机：本层下一个流序号。
        private uint NextDeathStreamSeq()
        {
            return ++deathStreamState.deathStreamSeq;
        }

        // ---- 客户端：接收与按序消费 ----

        // `HandleEnemyDeath` 的流半边：Observe → 去重/挂起 → 游标命中才解析。
        private void OfferDeathPacketToStream(byte[] data)
        {
            if (!IsClient) return;
            uint seq = DeathStreamWire.ReadStreamSeq(data);
            if (seq == 0) { deathStreamState.deathStreamRefused++; return; }
            ReliableTransactionReceiver stream = DeathStreamReceiver();
            TransactionReceiveResult result = stream.Receive(seq,
                new TransactionKey(CurrentBranchId(), WireProtocol.OriginKey(0u),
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
                ConsumeDeathHoldInOrder(stream);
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
        private void ConsumeDeathHoldInOrder(ReliableTransactionReceiver stream)
        {
            byte[] packet;
            while (deathStreamState.deathStreamHold.TryGetValue(deathStreamState.nextDeathConsume, out packet))
            {
                deathStreamState.deathStreamHold.Remove(deathStreamState.nextDeathConsume);
                stream.Commit(deathStreamState.nextDeathConsume, DeathStreamWire.PayloadHash(packet));
                ParseDeathRecords(packet);
                deathStreamState.nextDeathConsume++;
                deathStreamState.deathStreamConsumed++;
                deathStreamState.deathAckDirty = true;
                deathStreamState.deathStreamGapSince = -1f;
                if (deathStreamState.deathStreamBaselineSince >= 0f) deathStreamState.deathStreamBaselineSince = Time.unscaledTime;
            }
        }

        // 客户端每帧：有跟踪内容而游标处是洞 ⇒ 计时；超时显式放弃（前缀越过），继续消费。
        private void TickDeathStreamGap(float dt)
        {
            if (!IsClient || !sessionStarted)
            {
                deathStreamState.deathStreamGapSince = -1f;
                deathStreamState.deathStreamBaselineSince = -1f;
                deathStreamState.deathStreamMinObservedSeq = 0UL;
                deathStreamState.deathStreamBaselinePacket = null;
                return;
            }
            ReliableTransactionReceiver stream = DeathStreamReceiver();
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
                if (!covered) OfferDeathPacketToStream(packet);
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
            ConsumeDeathHoldInOrder(stream);
            deathStreamState.deathStreamGapSince = -1f;
        }

        // 客户端：水位回报。terminal 变化即发（≥0.1s 节流）；另加 5s keepalive 兜底
        // （covers "terminal 不再变化但上一发 ACK 丢了"的静默卡水位）。
        private void SendDeathAckIfDue()
        {
            if (!IsClient || !HasManualPeer || !sessionStarted) return;
            float now = Time.unscaledTime;
            if (now < deathStreamState.deathAckNextSendAt) return;
            if (!deathStreamState.deathAckDirty && now - deathStreamState.deathAckLastSent < DeathAckKeepalive) return;
            uint terminal = deathStreamState.nextDeathConsume > 1UL ? (uint)(deathStreamState.nextDeathConsume - 1UL) : 0u;
            // `SendWorldPacket` 是 void：会话闸门挡掉时内部计入 `worldPacketsDroppedNoSession`，
            // 这里照发不误 —— keepalive 兜底，下一拍再来；不会因为一发失败而静默卡死。
            SendWorldPacket(DeathStreamWire.BuildAck(mySlot, terminal), manualPeer);
            deathStreamState.deathAckDirty = false;
            deathStreamState.deathAckLastSent = now;
            deathStreamState.deathAckNextSendAt = now + DeathAckMinInterval;
            deathStreamState.deathStreamAcksSent++;
        }

        // ---- 主机：ACK 接收与定向补发 ----

        // `HandleClientWorldPacket` 的 0xA4 分支：槽位取**连接的分配结果**，不信包内自称；
        // terminal 取最大（乱序/迟到的旧 ACK 不倒退水位）。
        private void HandleDeathAckPacket(byte[] data, Peer connection)
        {
            byte slotInPacket;
            uint terminal;
            if (!DeathStreamWire.ReadAck(data, ProtocolRevision, out slotInPacket, out terminal))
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
        private void DrainDeathStreamRedelivery(float now)
        {
            if (recentDeathDescriptors.Count == 0) return;
            foreach (Peer peer in peers.Values)
            {
                if (peer == null || peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout) continue;
                float nextAt;
                if (deathStreamState.deathRedeliverNextAt.TryGetValue(peer.assignedSlot, out nextAt) && now < nextAt)
                    continue;
                uint terminal;
                if (!deathStreamState.deathAckBySlot.TryGetValue(peer.assignedSlot, out terminal)) terminal = 0u;
                int sent = 0;
                for (int i = 0; i < recentDeathDescriptors.Count && sent < DeathRedeliverPerPass; i++)
                {
                    PendingDeathResend entry = recentDeathDescriptors[i];
                    if (entry.packet == null || entry.seq <= terminal) continue;
                    SendWorldPacket(entry.packet, peer.handle);
                    deathStreamState.deathStreamRedeliveries++;
                    // 沿用 diag 的 `:res` 字段（语义改为"按水位补发次数"，字段与行名不动）。
                    deathDescriptorResendsSent++;
                    sent++;
                }
                if (sent > 0) deathStreamState.deathStreamRedeliverPasses++;
                deathStreamState.deathRedeliverNextAt[peer.assignedSlot] = now + DeathRedeliverInterval;
            }
        }

        // 断连（`Session.DropConnection`）：该槽位的水位与补发节流作废，重连后从 0 重新报。
        private void ForgetDeathAckForSlot(int slot)
        {
            deathStreamState.deathAckBySlot.Remove(slot);
            deathStreamState.deathRedeliverNextAt.Remove(slot);
        }

        // ---- 换层/重置（由 `ClearDeathDescriptorResends` 调用，`ClearEnemies` 的楼层级清理路径）----

        private void ClearDeathStreamState()
        {
            // Death 域的 receiver 命名空间整域丢弃（floor=0 通配）：旧层前缀/挂起记录不进新层，
            // 新层从序号 1 开始等待首包。
            int dropped = blankStreams.DropWhere(wireSessionId, Guid.Empty, 0, TransactionDomains.Death);
            if (dropped > 0) LogBoth("Death stream namespaces dropped on floor reset: " + dropped);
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
            recentDeathDescriptors.Clear();
        }

        // ---- 诊断（有界：6 个定长计数器，进周期 diag 行）----

        private string DescribeDeathStream()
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

        // CacheCensus uses this exact nested type and its declared collections.
        internal sealed class EnemyHealthState
        {
            public readonly Dictionary<int, EnemyHealthReplication.EnemyHealthLast> enemyHealthSent =
                new Dictionary<int, EnemyHealthReplication.EnemyHealthLast>();
            public readonly EnemyHealthReplication.EnemyHealthBatch enemyHealthSpawnBatch = new EnemyHealthReplication.EnemyHealthBatch();
            public readonly EnemyHealthReplication.EnemyHealthBatch enemyHealthDeltaBatch = new EnemyHealthReplication.EnemyHealthBatch();
            public readonly EnemyHealthReplication.EnemyHealthBatch enemyHealthSnapshotBatch = new EnemyHealthReplication.EnemyHealthBatch();
            // 接收端：这一具最后一次被主机读数覆盖到的值（Jam 重放改过上限之后按它写回去）。
            public readonly Dictionary<int, EnemyHealthReplication.EnemyHealthLast> enemyHealthMirrored =
                new Dictionary<int, EnemyHealthReplication.EnemyHealthLast>();
            public readonly Dictionary<int, uint> enemyHealthSeqSeen = new Dictionary<int, uint>();
            public readonly Dictionary<int, EnemyHealthReplication.PendingEnemyHealth> enemyHealthPending =
                new Dictionary<int, EnemyHealthReplication.PendingEnemyHealth>();
            public readonly List<int> enemyHealthScratchIds = new List<int>();
            public readonly List<int> enemyHealthPendingScratch = new List<int>();
            public readonly Dictionary<int, float> enemyHealthLogAt = new Dictionary<int, float>();
            public readonly HashSet<int> enemyHealthLoggedOnce = new HashSet<int>();
            public float enemyHealthTimer;
            public float enemyHealthSnapshotTimer;
            public float enemyHealthPendingTimer;
            public long enemyHealthSentRecords, enemyHealthSpawnRecords, enemyHealthDeltaRecords,
                enemyHealthSnapshotRecords;
            public long enemyHealthReceived, enemyHealthApplied, enemyHealthStale, enemyHealthMissing,
                enemyHealthFailed;
            public long enemyHealthDeferred, enemyHealthDeferredApplied, enemyHealthDeferredExpired;
            public long enemyHealthLogLines, enemyHealthHostLogs, enemyHealthReapplied;
            public bool enemyHealthLogCapLogged;
        }

        private readonly EnemyHealthState enemyHealthState = new EnemyHealthState();

        // The registry entry is private to the plugin. Project it without copying the
        // dictionary, boxing its enumerator or capturing a delegate on each frame.
        internal struct EnemyHealthPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal EnemyHealthPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal const byte Revision = ProtocolRevision;
            internal EnemyHealthState State { get { return owner.enemyHealthState; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool Verbose { get { return owner.verboseLogs; } }
            internal int EnemyCount { get { return owner.enemyStates.Count; } }
            internal bool ContainsEnemy(int id) { return owner.enemyStates.ContainsKey(id); }
            internal bool Broadcast(byte[] packet) { return owner.BroadcastWorldPacket(packet); }
            internal void Log(string line) { owner.LogBoth(line); }
            internal static bool IsNewer(uint seq, uint previous) { return IsEnemySampleNewer(seq, previous); }

            internal AIActor FindActor(int id)
            {
                EnemyState state;
                return owner.enemyStates.TryGetValue(id, out state) && state != null ? state.actor : null;
            }

            internal void SampleEnemies(bool snapshot)
            {
                foreach (KeyValuePair<int, EnemyState> kv in owner.enemyStates)
                {
                    EnemyState state = kv.Value;
                    if (state == null) continue;
                    AIActor actor = state.actor;
                    if (actor == null) continue;
                    if (owner.sessionStarted && state.floor != owner.hostFloorCounter) continue;
                    EnemyHealthReplication.SampleEnemy(owner.enemyHealthState, kv.Key, actor, snapshot);
                }
            }
        }

        private void TickEnemyHealth(float dt) { EnemyHealthReplication.Tick(new EnemyHealthPort(this), dt); }
        private void HandleEnemyHealth(byte[] data) { EnemyHealthReplication.Receive(new EnemyHealthPort(this), data); }
        private void ApplyPendingEnemyHealth(int id, AIActor actor) { EnemyHealthReplication.ApplyPending(new EnemyHealthPort(this), id, actor); }
        private void TickPendingEnemyHealth(float dt) { EnemyHealthReplication.TickPending(new EnemyHealthPort(this), dt); }
        private void ReapplyEnemyHealthMirror(int id, AIActor actor) { EnemyHealthReplication.Reapply(new EnemyHealthPort(this), id, actor); }
        private void ResetEnemyHealthState() { EnemyHealthReplication.Reset(enemyHealthState); }
        private string DescribeEnemyHealth() { return EnemyHealthReplication.Describe(enemyHealthState); }
    }
}
