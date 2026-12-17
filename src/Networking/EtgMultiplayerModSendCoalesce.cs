#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // A send that throws is a datagram the peer never sees, and the silent catch made
        // exactly that invisible.  Counted and reported once with its real reason, so
        // "the host built it" and "the peer received it" can be reconciled.
        private long sendErrors, sendAttempts;
        // R14（计划 5.2）：`SendResult` 拆开之后，`NotConnected`/`WouldBlock`/`Dropped` 不再算"发送错误"
        // ——它们分别表示"这个对端还没有可用的连接""现在塞不进去、该由调用方稍后重试""按设计丢掉（过期/不可靠）"。
        // 混进 `sendErrors` 就再也分不出"我们连不上对端"和"socket 真的出错了"。
        private long sendNotConnected, sendWouldBlock, sendDropped, sendNotAttempted;
        private readonly SteamSocketSend[] broadcastSends = new SteamSocketSend[MaxPeers];
        // `InvalidPacket`（通道没有映射 / 尺寸超限 / buffer 参数非法）是**缺陷类**读数，单独记并立即报一条。
        private long sendInvalidPackets;
        // 计划 §9.3（P3）：opcode 在策略表里**没有行** = 我们不认识这个包。它和"长度非法"分开记：
        // 长度非法说明构造错了，没有策略行说明有个 opcode 从没进过审计（或包被写歪到读不出 opcode）。
        // 稳态必须是 0 —— 一旦非零，就是"我们把一个不认识的东西交给了传输层"。
        private long sendUnknownOpcodes;
        // "传输层还没起来就被要求发送"的次数（会话未开）。与 socket 发送失败分开记。
        private long packetsOutDroppedNoTransport;
        // Builds are not deliveries: BroadcastPacket walks the peer map with a liveness
        // filter, so a snapshot can be constructed, "sent" by every counter, and still reach
        // nobody.  These two numbers say which of the two happened.
        private long broadcastPeerSends, broadcastPeerSkips;
        private bool broadcastSkipLogged;
        // P3 §8.4：本地丢掉的**不可丢**数据报总量，与由此升级（断开/重同步）的次数。
        // 这两条是"有没有静默丢不可恢复事务"的唯一读数来源；稳态允许非零，但必须可见且可归因。
        private long untoleratedDrops, untoleratedDropEscalations;
        // 同一条连接累计多少个不可丢数据报被本地丢掉就升级：一次突发溢出通常就是整批
        // （基线分片/事务），再让这条连接跑下去只会产生更多空洞。
        private const uint UntoleratedDropLimit = 32;
        private readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery =
            new Dictionary<PeerHandle, Peer>();
        // P3 §8.4/§10.2：因目标连接正被 SDK 回压而**暂停加入**的新 Bulk 数量（返回 WouldBlock，
        // 调用方稍后重试；不丢包，只是不再往慢端继续加 bulk）。
        private long sendBulkPaused;

        // R06（细则 §7.2）：返回点表 …… 见下面 `TrySendTo` 的注释。
        // §9.6（P3）：`void SendTo` → `SendResult SendTo`：结果必须在每个调用点**可得**（调用方可以忽略，
        // 但需要背压的路径不再被迫绕过包装去直调 `TrySendTo`）。统计**只有一份**，全在 `TrySendTo` 里；
        // wrapper 不再计 attempts，避免一处发送被记两次。
        private SendResult SendTo(byte[] pkt, PeerHandle to)
        {
            return TrySendTo(pkt, to);
        }

        // R06（细则 §7.2）：返回点表
        //   原生"离开"闸门        → NotConnected（保留 nativeLeaveSendsBlocked）
        //   包为空/短于最小信封    → InvalidPacket（**不再**继续访问 pkt[4]）
        //   没有 transport/无效 peer → NotConnected（保留 sendErrors/packetsOutDroppedNoTransport）
        //   Sent/BufferConsumed   → 记账后原样返回
        //   WouldBlock/NotConnected/InvalidPacket/Dropped → 各自分账后原样返回
        //   其它                  → 原错误统计后原样返回
        private SendResult TrySendTo(byte[] pkt, PeerHandle to)
        {
            TransportSendPolicy policy;
            SendResult? rejection = RejectSendTo(pkt, to, out policy);
            if (rejection.HasValue) return rejection.Value;
            if (pkt[4] == MsgHello || pkt[4] == MsgSlotAssign) StampSessionOffer(pkt);
            return CompleteSendTo(pkt, to, policy, activeTransport.TrySend(to, policy, pkt, 0, pkt.Length));
        }

        private SendResult? RejectSendTo(byte[] pkt, PeerHandle to, out TransportSendPolicy policy)
        {
            policy = default(TransportSendPolicy);
            // 规格 B②（第 24 轮，M1 的正确收口）：本端已按原生"保存并退出"离开本局 ⇒ 一切上行立即静默。
            // 原先只有 `TickSend` 一处闸门，而它是**姿态/心跳**那一路的 tick；Hello（`TickParticipantHello`
            // 每 0.5s）、检查点分片、名字、血量、救援、收入等各有自己的 tick，全都绕过它 ⇒ 离开端的
            // Hello 会刷新主机的 `lastRx`（8s 超时兜底失效），而且主机的 `HandleParticipantHello` 会把
            // 刚被摘掉的连接**重新挂回名册**（离开被自己撤销）。所有上行最终都经这里，闸门放在收口处，
            // "停发"就不再取决于逐 tick 的守卫。leave 本身在置位**之前**发出（见 `TickNativeSessionExit`）。
            if (localSessionLeftNatively)
            {
                nativeLeaveSendsBlocked++;
                return SendResult.NotConnected;
            }
            sendAttempts++;
            Peer recoveryPeer;
            if (peers.TryGetValue(to, out recoveryPeer) && recoveryPeer != null
                && recoveryPeer.transportRecoveryPending)
            {
                sendNotConnected++;
                return SendResult.NotConnected;
            }
            // R06：内层信封至少要有一个 opcode 字节（下面记账与 NotePeerTrace 都读 pkt[4]）；
            // 以前长度不足的包会一路走到 adapter 才被判无效，这里直接拒绝并留下可见计数。
            if (pkt == null || pkt.Length < 5)
            {
                sendInvalidPackets++;
                if (sendInvalidPackets == 1 || sendInvalidPackets % 500 == 0)
                    LogBoth("SEND REJECTED type=<none> len=" + (pkt == null ? 0 : pkt.Length)
                        + " result=" + SendResult.InvalidPacket + " rejected=" + sendInvalidPackets);
                return SendResult.InvalidPacket;
            }
            // R12（计划 15.2 第 2 条）：发送走 adapter。socket 类型在 gameplay 代码里彻底消失
            // （`UdpClient`/`SocketError` 只留在 `EtgMultiplayerUdpTransport.cs` 与这里的 bind 结果解析），
            // 端口/拓扑不变，只是拥有者换了。
            // R13.3：目标已经是 transport-neutral 句柄——UDP 与 Steam 共用这一条发送路径。
            if (activeTransport == null || !to.IsValid)
            {
                sendErrors++;
                packetsOutDroppedNoTransport++;
                return SendResult.NotConnected;
            }
            // 计划 §9.3（P3）：发送策略**只**来自统一策略表，不再由通道反推可靠性。没有行 = 我们不认识
            // 这个 opcode：在发送边界显式拒绝并计数，不猜通道、不静默降级（表里没有的东西不该上线路）。
            // 通道与投递一起决定 SDK lane 与 send flags，所以"表里没有"必须在**一次**查表里判掉。
            TransportOpcodePolicy sendRow;
            if (!EtgMultiplayerTransportPolicy.TryGet(InnerTypeOf(pkt), out sendRow))
            {
                sendUnknownOpcodes++;
                if (sendUnknownOpcodes == 1 || sendUnknownOpcodes % 500 == 0)
                    LogBoth("SEND REJECTED type=0x" + pkt[4].ToString("X2") + " len=" + pkt.Length
                        + " result=" + SendResult.InvalidPacket + " unknownOpcodes=" + sendUnknownOpcodes);
                return SendResult.InvalidPacket;
            }
            policy.Channel = sendRow.Channel;
            policy.Delivery = sendRow.Delivery;
            // P3 §8.4/§10.2：慢端不能拖住别的 peer，也不能让 Bulk 把不可丢的东西挤掉。目标连接正被
            // SDK 回压（`LimitExceeded`/`WouldBlock`）时，**新的** Bulk 就地返回 `WouldBlock`：调用方
            // （检查点游标、基线 outbox、mesh 队列）各自按既有纪律稍后重试、不推进游标，而
            // Control/State/Event 照常走 —— 只暂停往慢端继续加 bulk，不停链、不丢包。
            // 这条路径**不**计入"本地丢弃"（没有包被丢掉），只计数，并让调用方看见 WouldBlock。
            if (policy.Channel == ChannelId.Bulk)
            {
                IPeerCongestionProbe congestionProbe = activeTransport as IPeerCongestionProbe;
                bool pausedBySdk = congestionProbe != null && congestionProbe.IsPeerCongested(to);
                // Local admission is enforced by the producer's bounded staging window.
                // Blocking its drain here would keep the local ledger permanently full.
                if (pausedBySdk)
                {
                    sendBulkPaused++;
                    if (sendBulkPaused == 1 || sendBulkPaused % 500 == 0)
                        LogBoth("BULK PAUSED by peer congestion: type=0x" + pkt[4].ToString("X2")
                            + " len=" + pkt.Length + " paused=" + sendBulkPaused + " peer=" + to.id
                            + " sdk=1");
                    return SendResult.WouldBlock;
                }
            }
            return null;
        }

        private SendResult CompleteSendTo(byte[] pkt, PeerHandle to, TransportSendPolicy policy, SendResult result)
        {
            if (result == SendResult.NotAttempted) { sendNotAttempted++; return result; }
            if (result == SendResult.Sent || result == SendResult.BufferConsumed)
            {
                packetsOut++;
                // V-1②：**这一条连接上**累计成功发送的数据报数（心跳尾部报的就是它，
                // 所以这是唯一一处"每连接"的发送计数；`packetsOut` 仍是全局读数）。
                // 第 16 轮：同一步里记下时刻与类型，`Connection expired` 时才能回答"我们还在发吗"。
                Peer sentPeer;
                if (peers.TryGetValue(to, out sentPeer) && sentPeer != null)
                {
                    sentPeer.lastTxAt = Time.unscaledTime;
                    NotePeerTrace(sentPeer, pkt[4], (byte)policy.Channel, true);
                    if (sentPeer.datagramsSentTo != uint.MaxValue)
                        sentPeer.datagramsSentTo++;
                }
                ProfileSend(pkt.Length);
                return result;
            }
            // R14（计划 5.2）：这几种结果**不是**"发送失败"——
            //   `NotConnected`：这个对端现在没有可用连接（重试要看上层什么时候把连接建起来）；
            //   `WouldBlock`：SDK 暂时收不下（调用方稍后重试；adapter 不替我们排队）；
            //   `Dropped`：按设计丢掉（过期/不可靠数据，不是故障）；
            //   `InvalidPacket`：包或策略本身不合法（缺陷，要能一眼看见）。
            // 混进 `sendErrors` 就分不出"连不上"和"socket 出错"，所以各自分账。
            if (result == SendResult.NotConnected || result == SendResult.WouldBlock
                || result == SendResult.InvalidPacket || result == SendResult.Dropped)
            {
                if (result == SendResult.NotConnected) sendNotConnected++;
                else if (result == SendResult.WouldBlock)
                {
                    sendWouldBlock++;
                    if (policy.Channel == ChannelId.State) enemyReplicaAdmission.RecordStateBackpressure(Time.unscaledTime);
                }
                else if (result == SendResult.InvalidPacket) sendInvalidPackets++;
                else
                {
                    sendDropped++;
                    if (policy.Channel == ChannelId.State) enemyReplicaAdmission.RecordStateBackpressure(Time.unscaledTime);
                }
                if (result == SendResult.InvalidPacket
                    && (sendInvalidPackets == 1 || sendInvalidPackets % 500 == 0))
                    LogBoth("SEND REJECTED type=0x" + pkt[4].ToString("X2") + " len=" + pkt.Length
                        + " result=" + result + " rejected=" + sendInvalidPackets);
                return result;
            }
            sendErrors++;
            if (sendErrors == 1 || sendErrors % 500 == 0)
                LogBoth("SEND FAILED type=0x" + pkt[4].ToString("X2") + " len=" + pkt.Length
                    + " result=" + result + " errors=" + sendErrors);
            return result;
        }

        // R14 历史兼容 helper（当前发送边界不调用）：由探针档构造请求。
        // 生产 TrySendTo 使用 opcode 策略表；Legacy 与 Sockets 均按本次 Delivery 翻译。
        private TransportSendPolicy TransportPolicyFor(byte[] pkt)
        {
            TransportSendPolicy policy = default(TransportSendPolicy);
            policy.Channel = ChannelIdOf(pkt);
            policy.Delivery = SteamTransportPolicy.ReliabilityFor(policy.Channel) == SteamReliability.Reliable
                ? DeliveryKind.ReliableNoNagle
                : DeliveryKind.UnreliableNoDelay;
            return policy;
        }

        // R12（计划 15.2 第 6 条）：channel 只是把既有 R2/R6 的规则**映射**过去，
        // adapter 不新建一套 ACK 或 ledger。分类按"这条消息本来就是什么优先级"来：
        // 控制/恢复走 Control（不可丢），快照与姿态走 State（可丢、按最新），
        // 事件类（命中/拾取/结算确认）走 Event，批量传输（基线分片）走 Bulk。
        //
        // P1.3（计划 §9.3）：规则本体搬到 `EtgMultiplayerTransportPolicy.LiveChannelFor`，这里只留
        // "拆信封 + 取内层 opcode"这一层薄包装。
        // P3（§9.3）：线上通道改为**先查策略表**（`TryGet`），未入表的包才落回迁移前的分类 ——
        // `ChannelIdOf` 只喂诊断（`NotePeerTrace` 的类型/channel 标签与 `NotePeerDatagramDecoded` 的计数），
        // 发送决策不在这里：`TrySendTo` 对"表里没有"的行是**拒绝**，不会拿兜底通道发出去。
        private ChannelId ChannelIdOf(byte[] pkt)
        {
            // 长度不足的包连内层 opcode 都取不到，按既有行为归 Control（不是新规则）。
            if (pkt == null || pkt.Length < 5) return ChannelId.Control;
            byte opcode = InnerTypeOf(pkt);
            TransportOpcodePolicy row;
            if (EtgMultiplayerTransportPolicy.TryGet(opcode, out row)) return row.Channel;
            return EtgMultiplayerTransportPolicy.LiveChannelFor(opcode);
        }

        // P3 §8.4：本地丢掉的**不可丢**数据报（`IsLossTolerant` 为假）SDK 不会补发，所以每一次
        // 都在 `untoleratedDrops` 里可见，并按连接累计；到阈值就**终止/重同步**，不静默继续：
        //   主机侧：复用超时清理那条路（先按大厅窗口保留席位，等它按既有重连/恢复回来），
        //           而不是调用显式离开的 `HandlePeerLeaveRequest`（那会释放本该保留的席位）。
        //   客户端侧：把会话标为需要恢复（Suspended），由既有退避重连重新握手并重开基线。
        // 这里不切 UDP/Legacy（§7.3e），也不在 `Bulk` 暂停时调用（暂停不是丢弃）。
        private void NoteUntoleratedDrop(Peer peer, byte opcode, string where)
        {
            untoleratedDrops++;
            if (peer == null || peer.transportRecoveryPending) return;
            if (peer.untoleratedDrops != uint.MaxValue) peer.untoleratedDrops++;
            long dropped = peer.untoleratedDrops;
            if (dropped == 1 || dropped % 16 == 0)
                LogBoth("Local drop of a reliable datagram: where=" + where + " type=0x"
                    + opcode.ToString("X2") + " peer=" + peer.handle.id + " dropped=" + dropped
                    + " total=" + untoleratedDrops);
            if (dropped < UntoleratedDropLimit) return;
            peer.untoleratedDrops = 0;
            untoleratedDropEscalations++;
            LogBoth("Local reliable drops exceeded the limit: where=" + where + " peer="
                + peer.handle.id + " limit=" + UntoleratedDropLimit
                + " escalations=" + untoleratedDropEscalations);
            peer.transportRecoveryPending = true;
            pendingTransportRecovery[peer.handle] = peer;
        }

        // Called only between top-level ticks, never while a broadcaster enumerates peers.
        private void ProcessTransportRecovery()
        {
            if (pendingTransportRecovery.Count == 0) return;
            List<KeyValuePair<PeerHandle, Peer>> pending =
                new List<KeyValuePair<PeerHandle, Peer>>(pendingTransportRecovery);
            pendingTransportRecovery.Clear();
            for (int i = 0; i < pending.Count; i++)
            {
                PeerHandle handle = pending[i].Key;
                Peer old = pending[i].Value;
                Peer current;
                if (!peers.TryGetValue(handle, out current) || !ReferenceEquals(current, old)
                    || !old.handle.Equals(handle)) continue;
                RemovePeerAndRetire(handle);
                DropDeferredPacketsFrom(handle);
                if (activeTransport != null) activeTransport.Close(handle, DisconnectReason.ProtocolError);
                if (IsClient)
                {
                    DiscardConnectionWork(old);
                    if (activeTransportKind == TransportKind.Udp)
                        SetManualPeer(udpTransport.HandleFor(handle.endpoint));
                    if (steamLobby != null) steamLobby.NoteSessionFailure("reliable-overflow");
                    connectionState.SetSinceLastRx(PeerTimeout);
                    connectionState.SetLinkWithError(LinkState.Connecting, "");
                }
                else if (!TryHoldLobbySeat(handle, old))
                    DropConnection(handle, old, "reliable-overflow");
            }
        }

        private void BroadcastPacket(byte[] pkt)
        {
            if (!TransportReady) return;
            if (IsClient)
            {
                if (HasManualPeer && PeerSendable(manualPeer)) SendTo(pkt, manualPeer);
                return;
            }
            // The same datagram is already ready for every live target. No deferred queue or
            // frame-end flush: controls stay on SendTo, and a one-target broadcast doesn't wait.
            IReadySendBatch batch = peers.Count > 1 ? activeTransport as IReadySendBatch : null;
            if (batch != null && ChannelIdOf(pkt) == ChannelId.Control) batch = null;
            int ready = 0;
            byte[] legacyPoof = null;
            foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
            {
                if (kv.Value.assignedSlot > 0 && kv.Value.lastRx < PeerTimeout && PeerSendable(kv.Key))
                {
                    broadcastPeerSends++;
                    byte[] outgoing = pkt;
                    if (!kv.Value.stablePoof && pkt[4] == MsgWorldEnvelope && pkt.Length >= WorldEnvelopeSize + EnemyTransmogrifyWire.HeaderSize
                        && pkt[WorldEnvelopeSize + 4] == EnemyTransmogrifyWire.Message
                        && (pkt[WorldEnvelopeSize + EnemyTransmogrifyWire.FlagsOffset] & EnemyTransmogrifyWire.FlagRegisteredVfx) != 0)
                    {
                        if (legacyPoof == null) legacyPoof = EnemyTransmogrifyWire.WithoutRegisteredVfx(pkt);
                        outgoing = legacyPoof;
                    }
                    if (batch == null) SendTo(outgoing, kv.Key);
                    else
                    {
                        TransportSendPolicy policy;
                        if (!RejectSendTo(outgoing, kv.Key, out policy).HasValue)
                            broadcastSends[ready++] = new SteamSocketSend {
                                Peer = kv.Key, Policy = policy, Buffer = outgoing, Count = outgoing.Length };
                    }
                    continue;
                }
                broadcastPeerSkips++;
                // P3 §8.4：这条连接在会话里还算"活着"（有座位、没超时），却是**发送闸门**判它不可发
                // ⇒ 这一批里给它的不可丢包就地没了。超时/未入座的对端走各自的清退路径（不在这里重复
                // 计数），所以只对"仍然活着却发不出去"的那种跳过做不可丢语义的计数与升级。
                if (kv.Value.assignedSlot > 0 && kv.Value.lastRx < PeerTimeout && pkt != null
                    && pkt.Length >= 8)
                {
                    byte skipType = InnerTypeOf(pkt);
                    if (!EtgMultiplayerTransportPolicy.IsLossTolerant(skipType))
                        NoteUntoleratedDrop(kv.Value, skipType, "broadcast-gate");
                }
                if (!broadcastSkipLogged && pkt[4] == MsgEnemySnap)
                {
                    broadcastSkipLogged = true;
                    LogBoth("BROADCAST SKIPPED 0x10 slot=" + kv.Value.assignedSlot
                        + " lastRx=" + kv.Value.lastRx.ToString("0.0") + "s peers=" + peers.Count);
                }
            }
            if (ready > 0) SubmitReadySends(batch, broadcastSends, ready, false);
        }

        private void SubmitReadySends(IReadySendBatch batch, SteamSocketSend[] sends, int count, bool continueSkipped)
        {
            try
            {
                batch.TrySendBatch(sends, count);
                for (int i = 0; i < count; i++)
                {
                    SteamSocketSend item = sends[i];
                    // The mesh sender used to try every chunk independently. SDK zero is the
                    // only definite skip; never replay an accepted, rejected or ambiguous entry.
                    if (continueSkipped && item.Result == SendResult.NotAttempted)
                    {
                        sendNotAttempted++;
                        item.Result = activeTransport.TrySend(item.Peer, item.Policy, item.Buffer, item.Offset, item.Count);
                    }
                    CompleteSendTo(item.Buffer, item.Peer, item.Policy, item.Result);
                }
            }
            finally { Array.Clear(sends, 0, count); }
        }

        private readonly StateFrameCoalescer stateCoalescer = new StateFrameCoalescer();

        private StateFrameCoalescer.SliceSendCallback cachedCoalesceSingleSend;
        private StateFrameCoalescer.BatchCompletionCallback cachedCoalesceBatchComplete;

        private bool TryCoalesceWorldBroadcast(byte[] inner)
        {
            if (localSessionLeftNatively || !TransportReady || inner == null) return false;
            if (!StateFrameCoalesceWire.IsEligible(inner, 0, inner.Length)) return false;

            EnsureCoalesceDelegates();
            ushort floor = (ushort)(IsClient ? myFloor : hostFloorCounter);
            uint originBinding = LocalOriginBinding();

            if (IsClient)
            {
                if (!HasManualPeer || !PeerSendable(manualPeer)) return true;
                return stateCoalescer.TryEnqueue(manualPeer, inner, 0, inner.Length,
                    floor, sessionEpoch, wireSessionId, originBinding, cachedCoalesceSingleSend);
            }

            bool allQueued = true;
            foreach (KeyValuePair<PeerHandle, Peer> kv in peers)
            {
                if (kv.Value.assignedSlot > 0 && kv.Value.lastRx < PeerTimeout && PeerSendable(kv.Key))
                {
                    broadcastPeerSends++;
                    if (!stateCoalescer.TryEnqueue(kv.Key, inner, 0, inner.Length,
                        floor, sessionEpoch, wireSessionId, originBinding, cachedCoalesceSingleSend))
                    {
                        allQueued = false;
                        byte[] fallback = WrapWorldPacket(inner);
                        if (fallback != null) SendTo(fallback, kv.Key);
                    }
                    continue;
                }
                broadcastPeerSkips++;
            }
            return allQueued || peers.Count > 0;
        }

        private bool TryCoalesceWorldSend(byte[] inner, PeerHandle target)
        {
            if (localSessionLeftNatively || !TransportReady || inner == null || !target.IsValid) return false;
            if (!StateFrameCoalesceWire.IsEligible(inner, 0, inner.Length)) return false;
            EnsureCoalesceDelegates();
            ushort floor = (ushort)(IsClient ? myFloor : hostFloorCounter);
            return stateCoalescer.TryEnqueue(target, inner, 0, inner.Length,
                floor, sessionEpoch, wireSessionId, LocalOriginBinding(), cachedCoalesceSingleSend);
        }

        private void FlushStateCoalescer()
        {
            if (localSessionLeftNatively || !TransportReady)
            {
                stateCoalescer.Clear();
                return;
            }
            EnsureCoalesceDelegates();
            IReadySendBatch batch = activeTransport as IReadySendBatch;
            stateCoalescer.FlushFrame(cachedCoalesceSingleSend, batch, cachedCoalesceBatchComplete);
        }

        private void EnsureCoalesceDelegates()
        {
            if (cachedCoalesceSingleSend == null)
                cachedCoalesceSingleSend = SendCoalescedSliceTo;
            if (cachedCoalesceBatchComplete == null)
                cachedCoalesceBatchComplete = CompleteCoalescedBatchItem;
        }

        private SendResult SendCoalescedSliceTo(PeerHandle to, TransportSendPolicy policy,
            byte[] buffer, int offset, int count)
        {
            if (localSessionLeftNatively)
            {
                nativeLeaveSendsBlocked++;
                return SendResult.NotConnected;
            }
            sendAttempts++;
            Peer recoveryPeer;
            if (peers.TryGetValue(to, out recoveryPeer) && recoveryPeer != null
                && recoveryPeer.transportRecoveryPending)
            {
                sendNotConnected++;
                return SendResult.NotConnected;
            }
            if (activeTransport == null || !to.IsValid)
            {
                sendErrors++;
                packetsOutDroppedNoTransport++;
                return SendResult.NotConnected;
            }
            SendResult result = activeTransport.TrySend(to, policy, buffer, offset, count);
            return CompleteCoalescedSliceSend(buffer, offset, count, to, policy, result);
        }

        private void CompleteCoalescedBatchItem(PeerHandle to, TransportSendPolicy policy,
            byte[] buffer, int count, SendResult result)
        {
            sendAttempts++;
            CompleteCoalescedSliceSend(buffer, 0, count, to, policy, result);
        }

        private SendResult CompleteCoalescedSliceSend(byte[] pkt, int offset, int count,
            PeerHandle to, TransportSendPolicy policy, SendResult result)
        {
            if (result == SendResult.NotAttempted) { sendNotAttempted++; return result; }
            if (result == SendResult.Sent || result == SendResult.BufferConsumed)
            {
                packetsOut++;
                Peer sentPeer;
                if (peers.TryGetValue(to, out sentPeer) && sentPeer != null)
                {
                    sentPeer.lastTxAt = Time.unscaledTime;
                    NotePeerTrace(sentPeer, pkt[offset + 4], (byte)policy.Channel, true);
                    if (sentPeer.datagramsSentTo != uint.MaxValue)
                        sentPeer.datagramsSentTo++;
                }
                ProfileSend(count);
                return result;
            }
            if (result == SendResult.NotConnected) { sendNotConnected++; return result; }
            if (result == SendResult.WouldBlock) { sendWouldBlock++; return result; }
            if (result == SendResult.InvalidPacket) { sendInvalidPackets++; return result; }
            if (result == SendResult.Dropped) { sendDropped++; return result; }
            sendErrors++;
            return result;
        }
    }
}
#endif
