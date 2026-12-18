using System;
using System.Collections.Generic;
using System.Globalization;
using Steamworks;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // R13（计划 16.1 / 16.3）：把旧 `ISteamNetworking`（本构建里**没有** SteamNetworkingSockets）
        // 的 P2P 映射成 R12 已经立好的 `ITransport`。映射关系是能力表 §5 第 2 条写下的那四条：
        //   `PeerHandle ↔ CSteamID`、`ChannelId(4) ↔ nChannel`、`SendResult ↔ SendP2PPacket 返回值`、
        //   `DisconnectReason ↔ P2PSessionConnectFail_t/m_eP2PSessionError`。
        //
        // 尺寸/通道/可靠性的**策略**在 Steam-free 的 `SteamTransportPolicy` 里（离线可测），
        // 这里只做真实调用与读数。规矩与 UDP 适配器一致：
        //   * 物理接收只有本类拥有者，`PhysicalReceives` 只在真的从 Steam 读到包时自增；
        //   * 超限**不截断**：读掉并计数，错误明确报出来；大到连探测缓冲都装不下的包视为不可读，
        //     关掉那条 P2P 会话（有界资源 + 明确错误），不让队列卡死；
        //   * `TrySend` 返回 `Sent` 表示 Steam 收下了这包（`SendP2PPacket` 返回 true），
        //     **不等于**对端已应用——应用层可靠/ACK 仍是既有那套（计划 16.3 第 1 条）。
        // 传输实例：与 lobby 一样按需安装（Steam 不可用时不创建，也不注册任何东西）。
        private readonly SteamBackendTransportSlotsCore steamBackendTransportSlots = new SteamBackendTransportSlotsCore();
        private SteamP2PTransport steamTransport { get { return steamBackendTransportSlots.Legacy; } }
        // 计划 5.3：Sockets 后端的传输实例。它与 Legacy 实例**不同时存在**：装哪个由
        // `SelectedSteamBackendKind()` 决定，且只有在 bridge 与 context 都就绪后才建得出来。
        private SteamSocketsTransport steamSocketsTransport { get { return steamBackendTransportSlots.Sockets; } }

        // 计划 5.3/6.1 第 4 步：传输工厂。Sockets 分支只使用已经装好的 bridge/context，
        // 不假装 Listening/Connected，也不在失败时退回 Legacy（计划 4.2）。
        private void InstallSteamTransport()
        {
            if (SelectedSteamBackendKind() == SteamBackendKind.Sockets)
            {
                if (steamSocketsTransport != null) return;
                if (!SteamSocketsBackendReady)
                {
                    LogBoth("Steam sockets transport not installed: the bridge backend is not ready ("
                        + (steamSocketsFailure.Length == 0 ? "not attempted" : steamSocketsFailure) + ").");
                    return;
                }
                // R09（细则 §10.3）：adapter 的 clock 必须与 `ProfileSeconds` 用的是同一口钟
                // （`profileClock` 是 Stopwatch），否则 SDK 时间戳换算出的 `receivedAt`
                // 与 profiler 的 receivedAt→appliedAt 落在两个时间轴上，延迟统计整体偏移。
                steamBackendTransportSlots.InstallSockets(steamSocketsNative.Exports,
                    steamSocketsContextToken, delegate { return profileClock.Elapsed.TotalSeconds; });
                LogBoth("Steam sockets transport installed: backend=" + TransportName(TransportKind.Steam)
                    + " capability=" + ActiveSteamTransportCapability
                    + " limit=" + steamSocketsTransport.MaxDatagramBytes + "B"
                    + " lanes=" + EtgMultiplayerTransportPolicy.LaneCount
                    + " context=" + steamSocketsContextToken);
                return;
            }
            if (steamTransport != null) return;
            steamBackendTransportSlots.InstallLegacy();
            // 后端与能力串都要写进日志：迁移期两种后端同时在世，room metadata 的 `t=` 与实际
            // 收发实现必须是同一处取值，日志里对不上就能立刻看出来（计划 11.1）。
            LogBoth("Steam P2P transport installed: backend=" + TransportName(TransportKind.Steam)
                + " capability=" + ActiveSteamTransportCapability
                + " limit=" + SteamTransportPolicy.StartDatagramBytes
                + "B mode=per-policy"
                + " channels=" + SteamTransportPolicy.ChannelCount);
        }

        // 计划 5.3：当前后端对应的传输实例。**只有一处映射**，UDP/Steam 的切换点
        // （`UseSteamTransport`）与诊断都取它，避免"日志说 sockets、实际发的是 p2p"。
        private ITransport SelectedSteamTransportInstance()
        {
            if (SelectedSteamBackendKind() == SteamBackendKind.Sockets) return steamSocketsTransport;
            return steamTransport;
        }

        // 计划 6.5：身份查询必须是 transport-neutral 的。Sockets 与 Legacy 各自维护自己的
        // 句柄→身份表，上层继续直接读 `steamTransport` 字段会让 Sockets 后端整条链路因为
        // 一个 null 字段而静默失效（"日志说 sockets、实际谁也没认出来"）。
        private string SteamIdOfPeer(PeerHandle handle)
        {
            if (!UsesSteamTransport || !handle.IsValid) return "";
            if (SelectedSteamBackendKind() == SteamBackendKind.Sockets)
            {
                if (steamSocketsTransport == null) return "";
                ulong steamId;
                return steamSocketsTransport.TryGetSteamId(handle, out steamId) && steamId != 0UL
                    ? steamId.ToString(CultureInfo.InvariantCulture) : "";
            }
            return steamTransport == null ? "" : steamTransport.SteamIdOf(handle);
        }

        // 计划 6.5/7.4：忘记一个 peer 身份（离场、被移除、lobby 清理）。两个后端各自的簿记都要
        // 照顾到，否则重连时旧 id 会把人认成"上一次已经失败过的 peer"。
        private void ForgetSteamPeerRecord(string steamId)
        {
            if (string.IsNullOrEmpty(steamId)) return;
            if (steamSocketsTransport != null)
            {
                ulong id;
                if (ulong.TryParse(steamId, NumberStyles.Integer, CultureInfo.InvariantCulture, out id))
                {
                    PeerHandle peer;
                    if (steamSocketsTransport.HasLivePeerForSteamId(id, out peer))
                        steamSocketsTransport.Close(peer, DisconnectReason.LocalClose);
                }
            }
            if (steamTransport != null) steamTransport.ForgetPeer(steamId);
        }

        internal sealed class SteamP2PTransport : ITransport, IReceiveBacklogProbe
        {
            // 探测缓冲：比业务上限大，用来把超限包**读掉**（读不掉就会永远排在 Steam 队列里）。
            public const int ProbeBufferBytes = 1024 * 1024;

            public Func<double> Clock = delegate { return Time.realtimeSinceStartup; };
            public Func<string, bool> Authorize;

            private sealed class PeerRecord
            {
                public CSteamID SteamId;
                public string Text;
            }

            private readonly Dictionary<ulong, int> handleIds = new Dictionary<ulong, int>();
            private readonly Dictionary<int, PeerRecord> peersById = new Dictionary<int, PeerRecord>();
            private readonly Dictionary<ulong, string> failedPeers = new Dictionary<ulong, string>();
            private readonly byte[] probe = new byte[ProbeBufferBytes];
            private TransportState state = TransportState.Closed;
            private int nextReceiveChannel;

            public long PhysicalReceives;
            // R14（计划 5.2）：`NotConnected`（对端没有可用连接）与 `InvalidPacket`（包/策略本身不合法）
            // 各自计数，不再混进 `SendsFailed`——上层要靠这个区分"重试有没有意义"。
            public long SendsAttempted, SendsSent, SendsFailed, SendsRefusedOversize;
            public long SendsNotConnected, SendsInvalidPackets;
            public long OversizeDrained, OversizeUnreadable, ReceiveErrors;
            public string LastError = "";
            public string LastReceiveError = "";

            public TransportState State { get { return state; } }
            public int MaxDatagramBytes { get { return SteamTransportPolicy.StartDatagramBytes; } }

            // 接收泵的循环条件。Steam 没有"OS 里还剩多少字节"这种读数，所以这里真的去问
            // 每个 channel 有没有可读包：返回第一个可用包的字节数，没有就 0。
            // 它只是循环守卫，**不是**接收计数——物理收包仍只在 `TryReceiveSteam` 里自增。
            // R14（计划 5.2）：`PendingBytes` 已退出 `ITransport` 控制流契约，这里只当本实现的
            // 诊断读数（`0` 不等于"Sockets 队列里没包"，那要问 SDK 的 stats）。
            public int PendingBytes
            {
                get
                {
                    if (state == TransportState.Closed || state == TransportState.Failed) return 0;
                    for (int channel = 0; channel < SteamTransportPolicy.ChannelCount; channel++)
                    {
                        try
                        {
                            uint size;
                            if (SteamNetworking.IsP2PPacketAvailable(out size, channel))
                                return Math.Max(1, (int)Math.Min(size, (uint)int.MaxValue));
                        }
                        catch (Exception) { return 0; }
                    }
                    return 0;
                }
            }

            public bool HasPendingReceive { get { return PendingBytes > 0; } }

            public int PeerCount { get { return peersById.Count; } }

            public bool Accept(CSteamID peer, out string error)
            {
                error = "";
                if (peer.m_SteamID == 0UL) { error = "empty-peer"; return false; }
                try
                {
                    if (!SteamNetworking.AcceptP2PSessionWithUser(peer)) { error = "accept-refused"; return false; }
                }
                catch (Exception failure) { error = "accept-exception:" + failure.Message; return false; }
                if (failedPeers.Remove(peer.m_SteamID)) LastError = "";
                HandleFor(peer);
                state = TransportState.Connected;
                return true;
            }

            public bool Reject(CSteamID peer, out string error)
            {
                error = "";
                try
                {
                    SteamNetworking.CloseP2PSessionWithUser(peer);
                    return true;
                }
                catch (Exception failure) { error = "close-exception:" + failure.Message; return false; }
            }

            // 主机开局：还没有任何对端，但这一局已经选定 Steam 通道。
            // 没有这一步 `TransportReady` 会一直是假，主机会保持沉默（等价于旧代码里"还没 bind"）。
            public bool Listen()
            {
                if (state == TransportState.Connected || state == TransportState.Listening) return true;
                if (state == TransportState.Failed) return false;
                state = TransportState.Listening;
                return true;
            }

            public PeerHandle HandleFor(CSteamID peer, string steamIdText = null)
            {
                PeerHandle handle = default(PeerHandle);
                if (peer.m_SteamID == 0UL) return handle;
                int id;
                if (!handleIds.TryGetValue(peer.m_SteamID, out id))
                {
                    if (handleIds.Count >= 8) return handle;
                    // 计划 §5.4：编号来自**进程级**分配器（Legacy 与 Sockets/UDP 共用同一空间）。
                    id = PeerHandleAllocator.Next();
                    handleIds[peer.m_SteamID] = id;
                    peersById[id] = new PeerRecord {
                        SteamId = peer,
                        Text = steamIdText ?? peer.m_SteamID.ToString(CultureInfo.InvariantCulture)
                    };
                }
                handle.id = id;
                handle.endpoint = null;   // Steam 实现里句柄**没有** IP 形状（计划 15.2）
                return handle;
            }

            public bool TryPeerId(PeerHandle handle, out CSteamID peer)
            {
                PeerRecord record;
                bool found = peersById.TryGetValue(handle.id, out record);
                peer = found ? record.SteamId : default(CSteamID);
                return found;
            }

            public string SteamIdOf(PeerHandle handle)
            {
                PeerRecord record;
                return peersById.TryGetValue(handle.id, out record) ? record.Text : "";
            }

            public void NotePeerFailed(string steamId)
            {
                ulong id;
                if (!ulong.TryParse(steamId, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return;
                failedPeers[id] = "p2p-connect-fail";
            }

            public void ForgetPeer(string steamId)
            {
                ulong id;
                int handleId;
                if (!ulong.TryParse(steamId, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return;
                failedPeers.Remove(id);
                if (!handleIds.TryGetValue(id, out handleId)) return;
                PeerHandle handle = default(PeerHandle);
                handle.id = handleId;
                Close(handle, DisconnectReason.LocalClose);
            }

            public bool PeerFailed(string steamId)
            {
                ulong id;
                return ulong.TryParse(steamId, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)
                    && failedPeers.ContainsKey(id);
            }

            // `GetP2PSessionState` 是计划 16.3 唯一可得的"SDK 实际 session 状态"读数来源。
            // `relay=1` 才是真的中继过；`AllowP2PPacketRelay(true)` 只表示允许（能力表 §3.3）。
            public string SessionReadings(string steamId)
            {
                ulong id;
                if (!ulong.TryParse(steamId, NumberStyles.Integer, CultureInfo.InvariantCulture, out id))
                    return "peer=bad-id";
                try
                {
                    P2PSessionState_t session;
                    if (!SteamNetworking.GetP2PSessionState(new CSteamID(id), out session)) return "peer=no-session";
                    return "peer=" + steamId
                        + " active=" + session.m_bConnectionActive
                        + " connecting=" + session.m_bConnecting
                        + " relay=" + session.m_bUsingRelay
                        + " queuedBytes=" + session.m_nBytesQueuedForSend
                        + " queuedPackets=" + session.m_nPacketsQueuedForSend
                        + " error=" + session.m_eP2PSessionError
                        + " remote=" + session.m_nRemoteIP + ":" + session.m_nRemotePort;
                }
                catch (Exception failure) { return "peer=" + steamId + " state-exception=" + failure.Message; }
            }

            // R14（计划 5.2）：把 Steam 侧**既有**的结果翻成四态，不改变任何判定：
            //   * 真的读到包 ⇒ `Packet`；
            //   * 包被读掉却没交给业务层（sender 解析不出、被授权拒绝）⇒ `Rejected`
            //     ——条目确实被消费了，调用方可以继续排空本帧；
            //   * adapter 自己已经不可继续（Closed/Failed，含"不可读的超限包"把 adapter 打成 Failed
            //     以及排空时的 oversize 读掉）⇒ `Fatal`；
            //   * 其余没有产出的情况（没有 channel 有包、读被拒或抛错）⇒ `Empty`：本帧到此为止，
            //     计数照旧——**不**谎报成 `Rejected`，否则就是"没有进展还让调用方继续转"。
            public ReceiveResult Receive(out ReceivedPacket packet)
            {
                packet = null;
                long drainedBefore = OversizeDrained;
                SteamPacket steam;
                CSteamID sender;
                if (!TryReadSteamPacket(out steam, out sender))
                {
                    if (state == TransportState.Closed || state == TransportState.Failed)
                        return ReceiveResult.Fatal;
                    if (OversizeDrained != drainedBefore) return ReceiveResult.Rejected;
                    return ReceiveResult.Empty;
                }
                packet = new ReceivedPacket();
                // Steam 的业务来源只能是 ReadP2PPacket 返回的真实 sender。
                // `sender` 继续留空，避免把 SteamID 伪装成 IPEndPoint；调用方使用 `peer`。
                packet.sender = null;
                if (sender.m_SteamID == 0UL)
                {
                    ReceiveErrors++;
                    LastReceiveError = "bad-sender-id";
                    packet = null;
                    return ReceiveResult.Rejected;
                }
                if (Authorize != null && !Authorize(steam.senderSteamId))
                {
                    string ignored;
                    Reject(sender, out ignored);
                    packet = null;
                    return ReceiveResult.Rejected;
                }
                packet.peer = HandleFor(sender, steam.senderSteamId);
                packet.synthetic = false;
                packet.receivedAt = steam.receivedAt;
                packet.buffer = steam.buffer;
                packet.offset = steam.offset;
                packet.count = steam.count;
                return ReceiveResult.Packet;
            }

            // lobby/会话层用的形态：带**真实 SteamID**（计划 16.2 第 6 条要求的不可伪报身份）。
            public bool TryReceiveSteam(out SteamPacket packet)
            {
                CSteamID sender;
                return TryReadSteamPacket(out packet, out sender);
            }

            private bool TryReadSteamPacket(out SteamPacket packet, out CSteamID sender)
            {
                packet = default(SteamPacket);
                sender = default(CSteamID);
                if (state == TransportState.Closed || state == TransportState.Failed)
                {
                    ReceiveErrors++;
                    LastReceiveError = "transport-closed";
                    return false;
                }
                for (int attempt = 0; attempt < SteamTransportPolicy.ChannelCount; attempt++)
                {
                    // Carry fairness across receive-pump calls, including rejected reads.
                    int channel = nextReceiveChannel;
                    nextReceiveChannel = (channel + 1) % SteamTransportPolicy.ChannelCount;
                    uint size;
                    try
                    {
                        if (!SteamNetworking.IsP2PPacketAvailable(out size, channel)) continue;
                    }
                    catch (Exception failure)
                    {
                        ReceiveErrors++;
                        LastReceiveError = "available-exception:" + failure.Message;
                        return false;
                    }
                    string error;
                    if (!SteamTransportPolicy.AcceptIncomingSize((int)Math.Min(size, int.MaxValue), out error))
                    {
                        // 超限：读掉它（有界），计数，错误明确；**不**交给业务层，也不截断。
                        if (size > (uint)ProbeBufferBytes)
                        {
                            OversizeUnreadable++;
                            LastReceiveError = error + ":unreadable:" + size;
                            // Legacy Steam messages are at most 1 MiB. An impossible queue head
                            // fails this adapter explicitly; never spin or allocate from packet size.
                            CloseAll(DisconnectReason.LocalClose);
                            state = TransportState.Failed;
                            return false;
                        }
                        uint drained;
                        CSteamID remote;
                        try
                        {
                            if (!SteamNetworking.ReadP2PPacket(probe, (uint)ProbeBufferBytes, out drained, out remote, channel))
                            { ReceiveErrors++; LastReceiveError = "drain-refused"; continue; }
                            SteamNetworking.CloseP2PSessionWithUser(remote);
                        }
                        catch (Exception failure) { ReceiveErrors++; LastReceiveError = "drain-exception:" + failure.Message; return false; }
                        OversizeDrained++;
                        LastReceiveError = error + ":" + size;
                        continue;
                    }
                    uint read;
                    try
                    {
                        if (!SteamNetworking.ReadP2PPacket(probe, (uint)MaxDatagramBytes, out read, out sender, channel))
                        {
                            ReceiveErrors++;
                            LastReceiveError = "read-refused";
                            return false;
                        }
                    }
                    catch (Exception failure)
                    {
                        ReceiveErrors++;
                        LastReceiveError = "read-exception:" + failure.Message;
                        return false;
                    }
                    if (read == 0u || read > (uint)MaxDatagramBytes)
                    {
                        ReceiveErrors++;
                        LastReceiveError = "read-size:" + read;
                        return false;
                    }
                    byte[] copy = new byte[read];
                    Array.Copy(probe, copy, (int)read);
                    PhysicalReceives++;
                    LastReceiveError = "";
                    int knownId;
                    packet.senderSteamId = handleIds.TryGetValue(sender.m_SteamID, out knownId)
                        ? peersById[knownId].Text : sender.m_SteamID.ToString(CultureInfo.InvariantCulture);
                    packet.channel = (ChannelId)channel;
                    packet.buffer = copy;
                    packet.offset = 0;
                    packet.count = (int)read;
                    packet.receivedAt = Clock == null ? 0d : Clock();
                    packet.synthetic = false;
                    return true;
                }
                return false;
            }

            public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer, int offset, int count)
            {
                SendsAttempted++;
                CSteamID target;
                if (!TryPeerId(peer, out target))
                {
                    // R14（计划 5.2）：句柄不认识 ⇒ 这个对端**没有可用的连接状态**，
                    // 与"发送失败"分开（调用方据此判断要不要重试）。
                    SendsNotConnected++;
                    LastError = "unknown-peer:" + peer.id;
                    return SendResult.NotConnected;
                }
                string error;
                if (!SteamTransportPolicy.AcceptChannel(policy.Channel, out error))
                {
                    // 没有对应的投递策略 ⇒ 包本身不合法（不是 adapter 出错）。
                    SendsInvalidPackets++;
                    LastError = error;
                    return SendResult.InvalidPacket;
                }
                if (!SteamTransportPolicy.AcceptSendSize(count, out error))
                {
                    // 计划 16.3 第 2 条：超限明确报错，不截断。
                    SendsRefusedOversize++;
                    LastError = error + ":" + count;
                    return SendResult.InvalidPacket;
                }
                if (buffer == null || offset < 0 || count < 0 || offset > buffer.Length - count)
                {
                    // `count < 0` 以前会一路走到 `(uint)count`：那是把负数当成长度，必须在这里拦住。
                    SendsInvalidPackets++;
                    LastError = "bad-buffer";
                    return SendResult.InvalidPacket;
                }
                byte[] payload;
                if (offset == 0 && count <= buffer.Length) payload = buffer;
                else
                {
                    payload = new byte[count];
                    Array.Copy(buffer, offset, payload, 0, count);
                }
                // 按本次请求映射，不用全局探针档覆盖 opcode 策略。
                // Legacy Reliable 本身不做 Nagle 合包；WithBuffering 才允许攒到 MTU / 约 200ms。
                EP2PSend sendType;
                switch (policy.Delivery)
                {
                    case DeliveryKind.Unreliable: sendType = EP2PSend.k_EP2PSendUnreliable; break;
                    case DeliveryKind.UnreliableNoDelay: sendType = EP2PSend.k_EP2PSendUnreliableNoDelay; break;
                    case DeliveryKind.Reliable: sendType = EP2PSend.k_EP2PSendReliableWithBuffering; break;
                    case DeliveryKind.ReliableNoNagle: sendType = EP2PSend.k_EP2PSendReliable; break;
                    default:
                        SendsInvalidPackets++;
                        LastError = "bad-delivery";
                        return SendResult.InvalidPacket;
                }
                try
                {
                    if (!SteamNetworking.SendP2PPacket(target, payload, (uint)count,
                        sendType, SteamTransportPolicy.ChannelIndex(policy.Channel)))
                    {
                        SendsFailed++;
                        LastError = "send-refused";
                        return SendResult.Failed;
                    }
                }
                catch (Exception failure)
                {
                    SendsFailed++;
                    LastError = "send-exception:" + failure.Message;
                    return SendResult.Failed;
                }
                SendsSent++;
                LastError = "";
                // `Sent` = Steam 收下了这包；对端是否应用由应用层可靠层决定（不是 DurableApplied）。
                return SendResult.Sent;
            }

            public void Close(PeerHandle peer, DisconnectReason reason)
            {
                CSteamID target;
                if (!TryPeerId(peer, out target)) return;
                try { SteamNetworking.CloseP2PSessionWithUser(target); }
                catch (Exception failure) { LastError = "close-exception:" + failure.Message; }
                if (handleIds.ContainsKey(target.m_SteamID)) handleIds.Remove(target.m_SteamID);
                peersById.Remove(peer.id);
                if (peersById.Count == 0 && state == TransportState.Connected) state = TransportState.Listening;
            }

            public void CloseAll(DisconnectReason reason)
            {
                List<int> ids = new List<int>(peersById.Keys);
                foreach (int id in ids)
                {
                    PeerHandle handle = default(PeerHandle);
                    handle.id = id;
                    Close(handle, reason);
                }
                failedPeers.Clear();
                state = TransportState.Closed;
            }

            public string Diagnostics()
            {
                return "peers=" + peersById.Count + ":rx=" + PhysicalReceives
                    + ":tx=" + SendsSent + "/" + SendsAttempted + ":txFail=" + SendsFailed
                    + ":notConn=" + SendsNotConnected + ":badPkt=" + SendsInvalidPackets
                    + ":oversize=" + SendsRefusedOversize + ":drained=" + OversizeDrained
                    + ":unreadable=" + OversizeUnreadable + ":rxErr=" + ReceiveErrors
                    + ":limit=" + MaxDatagramBytes + "B"
                    + ":mode=per-policy"
                    + (LastError.Length == 0 ? "" : ":last=" + LastError);
            }

            public void Dispose()
            {
                CloseAll(DisconnectReason.LocalClose);
                handleIds.Clear();
                peersById.Clear();
            }
        }
    }
}
