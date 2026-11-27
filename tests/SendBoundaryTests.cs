using System;
using System.Collections.Generic;
using EtgMultiplayer.SteamSocketsTests;

namespace EtgMultiplayer
{
    // 方案 §14.1 T20 + R06（细则 §7.2 返回点表）+ §9.3/§9.6（表驱动策略与发送边界）
    // + §8.4/§10.2（Bulk 暂停）的产品入口离线用例：沿用 `test_steam_binding.ps1` /
    // `test_checkpoint_sender.ps1` 的「产品方法抽取」手法。
    //
    // 缺口：决定「一个包能不能出去、出去时算哪一笔账、什么时候停加 Bulk」的是
    // `SendTo`/`TrySendTo`（上行唯一收口），它住在 `src/EtgMultiplayerMod.cs` —— 该文件依赖
    // UnityEngine（Time/GameManager/BepInEx），离线编不了。`test_send_boundary.ps1` 把**当前**
    // 源码里的
    //   SendTo / TrySendTo / InnerTypeOf / ChannelIdOf
    // 原样抽出来并校验抽取条数（每名恰好一条）；本文件只补它们引用的成员：`Time` 输入桩、
    // `Peer` 台账、三个日志/分析桩，以及两个可脚本化结果的传输（真 `SteamSocketsTransport`，
    // 其 native 层是 DTO 级假件；以及只回结果的 `ScriptedTransport`）。
    //
    // 诚实边界：这里没有 Steam、没有网络。夹具证明的是**发送边界自己**的行为（闸门顺序、
    // 每笔账的归属、Bulk 暂停、Sent 之后的记账），不等于真机联机可用；`BufferConsumed` 这一档
    // 只有脚本化传输能产生（Steam adapter 走 SDK 队列，返回 Sent），真机上它来自 UDP adapter
    // 的调用点。mod 侧其余路径（TickSend/OutSteamTransport/业务 tick）不在这里。

    internal static class Time
    {
        internal static float unscaledTime;
    }

    internal static class SendAssert
    {
        internal static void True(bool condition, string message)
        {
            if (!condition) throw new Exception("send boundary assertion failed: " + message);
        }

        internal static void Equal(long expected, long actual, string message)
        {
            if (expected != actual)
                throw new Exception("send boundary assertion failed: " + message
                    + " (expected " + expected.ToString() + ", got " + actual.ToString() + ")");
        }

        internal static void Equal(SendResult expected, SendResult actual, string message)
        {
            if (expected != actual)
                throw new Exception("send boundary assertion failed: " + message
                    + " (expected " + expected.ToString() + ", got " + actual.ToString() + ")");
        }

        internal static void EqualFloat(float expected, float actual, string message)
        {
            if (expected != actual)
                throw new Exception("send boundary assertion failed: " + message
                    + " (expected " + expected.ToString() + ", got " + actual.ToString() + ")");
        }

        internal static void EqualString(string expected, string actual, string message)
        {
            if (expected != actual)
                throw new Exception("send boundary assertion failed: " + message
                    + " (expected " + expected + ", got " + actual + ")");
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        // ---------------------------------------------------------------- 夹具提供的成员
        // 产品里的同形声明：`src/EtgMultiplayerMod.cs:374`（停发投票）、`:387`（活动传输）、
        // `:520`（peers 表）、`Peer.assignedSlot`（`:201`）、P4 §10.2 的 governor 句柄。
        private bool localSessionLeftNatively;
        private ITransport activeTransport;
        private FrameWorkGovernor workGovernor;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();

        internal sealed class Peer
        {
            public bool transportRecoveryPending;
            public int assignedSlot;
            public float lastTxAt = -1f;
            public uint datagramsSentTo;
        }

        // 抽取的方法会写这些计数：产品里分别声明在 `src/EtgMultiplayerMod.cs:625-635` 附近
        // （R06/R12 的分账）与 P3 §8.4 的 Bulk 暂停段。这里按同形声明，供断言。
        internal long nativeLeaveSendsBlocked, sendAttempts, sendInvalidPackets, sendUnknownOpcodes;
        internal long sendErrors, sendNotConnected, sendWouldBlock, sendDropped, packetsOut;
        internal long packetsOutDroppedNoTransport, sendBulkPaused, sendNotAttempted;
        // Kept only for compiling frozen pre-S2 send-boundary methods in the regression runner.
        internal long sendBulkPausedLocal;

        // 三个桩：产品里 `LogBoth` 写 BepInEx 日志（限频行带类型与读数）、`ProfileSend` 记分析器、
        // `NotePeerTrace` 往 peer 的环形缓冲写一条收发台账。夹具只留最后一笔供断言。
        internal string lastLog;
        private void LogBoth(string msg) { lastLog = msg; }
        internal int lastProfileSendBytes = -1;
        private void ProfileSend(int bytes) { lastProfileSendBytes = bytes; }
        internal static Peer lastTracePeer;
        internal static byte lastTraceType, lastTraceChannel;
        internal static bool lastTraceTx;
        private static void NotePeerTrace(Peer peer, byte type, byte channel, bool tx)
        {
            lastTracePeer = peer;
            lastTraceType = type;
            lastTraceChannel = channel;
            lastTraceTx = tx;
        }

        // 只回结果的传输：把每一种 `SendResult`（含 `BufferConsumed`）直接喂给发送边界，
        // 既证明"结果原样返回"，也让 D05/D06 的记账断言不依赖 native 假件的脚本能力。
        internal sealed class ScriptedTransport : ITransport
        {
            internal SendResult Next = SendResult.Sent;
            internal int SendCalls;
            internal int LastOffset = -1;
            internal int LastCount = -1;
            internal readonly List<byte[]> Sent = new List<byte[]>();
            internal readonly List<TransportSendPolicy> Policies = new List<TransportSendPolicy>();
            internal readonly List<PeerHandle> Targets = new List<PeerHandle>();
            internal Action AfterCopy;

            public TransportState State { get { return TransportState.Connected; } }
            public int MaxDatagramBytes { get { return WireProtocol.DatagramBudget; } }

            public ReceiveResult Receive(out ReceivedPacket packet)
            {
                packet = null;
                return ReceiveResult.Empty;
            }

            public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer,
                int offset, int count)
            {
                SendCalls++;
                LastOffset = offset;
                LastCount = count;
                Targets.Add(peer);
                Policies.Add(policy);
                byte[] copy = new byte[count];
                Array.Copy(buffer, offset, copy, 0, count);
                Sent.Add(copy);
                if (AfterCopy != null) AfterCopy();
                return Next;
            }

            public void Close(PeerHandle peer, DisconnectReason reason) { }
            public void Dispose() { }
        }

        // ---------------------------------------------------------------- 场景

        internal sealed class BoundaryScene
        {
            internal EtgMultiplayerPlugin Plugin;
            internal FakeBridge Fake;
            internal SteamSocketsTransport Transport;
            internal ScriptedTransport Scripted;
            internal PeerHandle Peer;
            internal Peer Record;
            internal double ClockSeconds;
        }

        internal static PeerHandle BoundaryPeer(int id)
        {
            PeerHandle peer = new PeerHandle();
            peer.id = id;
            return peer;
        }

        // 脚本化场景：不需要 native、不需要事件泵，只验证发送边界本身。
        internal static BoundaryScene BoundarySceneNew()
        {
            BoundaryScene scene = new BoundaryScene();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            scene.Plugin = plugin;
            scene.Scripted = new ScriptedTransport();
            plugin.activeTransport = scene.Scripted;
            plugin.workGovernor = new FrameWorkGovernor();
            scene.Peer = BoundaryPeer(41);
            scene.Record = new Peer();
            scene.Record.assignedSlot = 1;
            plugin.peers.Add(scene.Peer, scene.Record);
            return scene;
        }

        // 真 adapter 场景：`IsPeerCongested`/lane 这类"Sockets 专属"的判据必须走真实现
        // （native 层是 DTO 级假件），否则 D04 的第一条判据就成了自己骗自己。
        internal static BoundaryScene BoundarySceneSteam()
        {
            BoundaryScene scene = new BoundaryScene();
            scene.ClockSeconds = 0.0;
            scene.Fake = new FakeBridge();
            scene.Transport = new SteamSocketsTransport(scene.Fake.Exports, FakeBridge.Token,
                delegate { return scene.ClockSeconds; });
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            scene.Plugin = plugin;
            plugin.workGovernor = new FrameWorkGovernor();
            string error = "";
            PeerHandle peer;
            SendAssert.True(scene.Transport.BeginConnect(76561198000000001UL, 17, 1, 1, out peer, out error),
                "begin connect: " + error);
            scene.Fake.MakeConnected(scene.Fake.LastConnection());
            scene.Transport.PumpEvents();
            SteamPeerEvent ev;
            SendAssert.True(scene.Transport.TryDequeueEvent(out ev), "the dial never reported Connected");
            scene.Peer = peer;
            scene.Record = new Peer();
            scene.Record.assignedSlot = 1;
            plugin.peers.Add(peer, scene.Record);
            plugin.activeTransport = scene.Transport;
            return scene;
        }

        // 裸包：`InnerTypeOf` 读 `[4]`（长度 < 8 时返回 0），所以最小可发送包是 8 字节。
        internal static byte[] BoundaryPacket(int length, byte opcode)
        {
            byte[] packet = new byte[length];
            for (int i = 0; i < length; i++) packet[i] = (byte)(i % 251);
            if (length >= 5) packet[4] = opcode;
            return packet;
        }

        // 世界信封（36B 头 + 内层）：上行的大头都是这个形状，`InnerTypeOf` 必须剥一层再看内层 opcode。
        internal static byte[] BoundaryWorldPacket(byte innerOpcode)
        {
            byte[] packet = new byte[WireProtocol.EnvelopeSize + 8];
            for (int i = 0; i < packet.Length; i++) packet[i] = (byte)(i % 251);
            packet[4] = WireProtocol.MsgWorldEnvelope;
            packet[WireProtocol.EnvelopeSize + 4] = innerOpcode;
            return packet;
        }

        // ---------------------------------------------------------------- D01（T20 / 规格 B②）

        // 原生"保存并退出"之后，一切上行立即静默 —— 闸门放在**收口处**，不依赖每个 tick 各自记得
        // 检查（Hello/检查点/血量等 tick 全都绕过 `TickSend`）。计数可见，且一次传输调用都不再发生。
        internal static void SendCaseD01()
        {
            BoundaryScene scene = BoundarySceneNew();
            EtgMultiplayerPlugin plugin = scene.Plugin;
            plugin.localSessionLeftNatively = true;

            SendAssert.Equal(SendResult.NotConnected, plugin.SendTo(BoundaryPacket(8, 0x01), scene.Peer),
                "a native leave stops every uplink");
            SendAssert.Equal(1, plugin.nativeLeaveSendsBlocked, "the blocked send is counted");
            SendAssert.Equal(0, plugin.sendAttempts, "the leave gate sits before the attempt counter");
            SendAssert.Equal(0, scene.Scripted.SendCalls, "nothing reaches the transport after the leave");

            // 闩锁是单向的：**新的**提交（不能靠调用方记得）仍然被挡。
            SendAssert.Equal(SendResult.NotConnected, plugin.TrySendTo(BoundaryPacket(8, 0x02), scene.Peer),
                "a new submission after the leave is blocked too");
            SendAssert.Equal(2, plugin.nativeLeaveSendsBlocked, "the second blocked send is counted as well");
            SendAssert.Equal(0, plugin.sendAttempts, "still no attempt");
            SendAssert.Equal(0, scene.Scripted.SendCalls, "still nothing reaches the transport");
        }

        // ---------------------------------------------------------------- D02（R06）

        // 包为空/短于最小信封时**不继续访问 pkt[4]**：直接判不合法、计数、一次传输调用都不发生
        // （以前这种包会一路走到 adapter 才被判无效）。
        internal static void SendCaseD02()
        {
            BoundaryScene scene = BoundarySceneNew();
            EtgMultiplayerPlugin plugin = scene.Plugin;

            SendAssert.Equal(SendResult.InvalidPacket, plugin.SendTo(null, scene.Peer),
                "a null packet is invalid");
            SendAssert.Equal(SendResult.InvalidPacket, plugin.SendTo(BoundaryPacket(4, 0x01), scene.Peer),
                "a packet shorter than the minimum envelope is invalid");
            SendAssert.Equal(2, plugin.sendInvalidPackets, "both refusals are counted as malformed packets");
            SendAssert.Equal(2, plugin.sendAttempts, "they are still counted as real submissions");
            SendAssert.Equal(0, scene.Scripted.SendCalls, "a malformed packet never reaches the transport");
            SendAssert.True(scene.Plugin.lastLog != null && scene.Plugin.lastLog.StartsWith("SEND REJECTED"),
                "the refusal is visible in the rate-limited log line");
        }

        // ---------------------------------------------------------------- D03（§9.3 表驱动策略）

        // 通道与投递语义**只能**来自策略表：未入表的 opcode 在发送边界被拒（不是"落回兜底通道发出去"）；
        // 入表的行决定 channel/delivery，真 adapter 再把它翻成 SDK lane。
        internal static void SendCaseD03()
        {
            BoundaryScene scene = BoundarySceneNew();
            EtgMultiplayerPlugin plugin = scene.Plugin;

            SendAssert.Equal(SendResult.InvalidPacket, plugin.SendTo(BoundaryPacket(8, 0xFF), scene.Peer),
                "an opcode with no policy row is refused at the boundary");
            SendAssert.Equal(1, plugin.sendUnknownOpcodes, "the refusal is counted as an unknown opcode");
            SendAssert.Equal(0, plugin.sendInvalidPackets, "it is not mixed into the malformed-packet counter");
            SendAssert.Equal(1, plugin.sendAttempts, "the attempt is still counted");
            SendAssert.Equal(0, scene.Scripted.SendCalls, "an unregistered opcode never reaches the transport");

            SendAssert.Equal(SendResult.Sent, plugin.SendTo(BoundaryPacket(8, 0x01), scene.Peer),
                "a registered state opcode is sent");
            SendAssert.Equal(1, scene.Scripted.SendCalls, "it reaches the transport exactly once");
            SendAssert.Equal((long)ChannelId.State, (long)scene.Scripted.Policies[0].Channel,
                "0x01 resolves to State from the table");
            SendAssert.Equal((long)DeliveryKind.UnreliableNoDelay, (long)scene.Scripted.Policies[0].Delivery,
                "and to its table delivery class");

            SendAssert.Equal(SendResult.Sent, plugin.SendTo(BoundaryPacket(8, 0x0E), scene.Peer),
                "a registered bulk opcode is sent");
            SendAssert.Equal((long)ChannelId.Bulk, (long)scene.Scripted.Policies[1].Channel,
                "0x0E resolves to Bulk from the table");
            SendAssert.Equal((long)DeliveryKind.Reliable, (long)scene.Scripted.Policies[1].Delivery,
                "bulk stays reliable");

            SendAssert.Equal(SendResult.Sent, plugin.SendTo(BoundaryPacket(8, 0x02), scene.Peer),
                "a registered control opcode is sent");
            SendAssert.Equal((long)ChannelId.Control, (long)scene.Scripted.Policies[2].Channel,
                "0x02 resolves to Control from the table");

            SendAssert.Equal(SendResult.Sent, plugin.SendTo(BoundaryPacket(8, 0x48), scene.Peer),
                "a registered event opcode is sent");
            SendAssert.Equal((long)ChannelId.Event, (long)scene.Scripted.Policies[3].Channel,
                "0x48 resolves to Event from the table");
            SendAssert.Equal((long)DeliveryKind.ReliableNoNagle, (long)scene.Scripted.Policies[3].Delivery,
                "the event class stays reliable without nagle");

            // 世界信封：外层类型是 0x0F，内层才是 opcode。发送边界必须按内层查表。
            SendAssert.Equal(SendResult.Sent, plugin.SendTo(BoundaryWorldPacket(0x01), scene.Peer),
                "a world-wrapped packet is sent by its inner opcode");
            SendAssert.Equal((long)ChannelId.State, (long)scene.Scripted.Policies[4].Channel,
                "the inner opcode of a world envelope picks the channel");
            SendAssert.Equal((long)(WireProtocol.EnvelopeSize + 8), (long)scene.Scripted.LastCount,
                "the whole envelope is handed to the transport");

            // 真 adapter：表里的通道真的变成 SDK lane。
            BoundaryScene steam = BoundarySceneSteam();
            SendAssert.Equal(SendResult.Sent, steam.Plugin.SendTo(BoundaryPacket(8, 0x01), steam.Peer),
                "the same opcode goes out on the real adapter");
            SendAssert.Equal(1, steam.Fake.SendCalls, "exactly one native send");
            SendAssert.Equal((long)EtgMultiplayerTransportPolicy.LaneOf(ChannelId.State),
                (long)steam.Fake.SentAt(0).Lane, "the table channel picks the lane");
        }

        // ---------------------------------------------------------------- D04（§8.4 + §10.2）

        // SDK pressure pauses Bulk submission. Local pending pressure belongs at
        // producer admission, so already staged datagrams remain drainable.
        internal static void SendCaseD04()
        {
            BoundaryScene steam = BoundarySceneSteam();
            EtgMultiplayerPlugin plugin = steam.Plugin;

            // ① SDK 回压：先用一次真实 WouldBlock 让这条连接进入拥堵锁存。
            steam.Fake.Script_Send = FakeBridge.SendOutcome.LimitExceeded;
            SendAssert.Equal(SendResult.WouldBlock, plugin.SendTo(BoundaryPacket(8, 0x01), steam.Peer),
                "the SDK back pressure surfaces as WouldBlock");
            SendAssert.True(steam.Transport.IsPeerCongested(steam.Peer),
                "the adapter latches the peer as congested");
            int nativeBeforeSdkPause = steam.Fake.SendCalls;
            SendAssert.Equal(SendResult.WouldBlock, plugin.SendTo(BoundaryPacket(8, 0x0E), steam.Peer),
                "a congested peer pauses new bulk");
            SendAssert.Equal(1, plugin.sendBulkPaused, "the bulk pause is counted");
            SendAssert.Equal(nativeBeforeSdkPause, steam.Fake.SendCalls, "a paused bulk never reaches native");

            // 锁存有滞后：过了保持窗口就自动恢复，不需要"再成功一次"才解除。
            steam.ClockSeconds = 0.3;
            SendAssert.True(!steam.Transport.IsPeerCongested(steam.Peer),
                "the congestion latch releases after its hold window");

            // Local pressure cannot block draining previously admitted bytes.
            steam.Fake.Script_Send = FakeBridge.SendOutcome.Queued;
            SendAssert.True(plugin.workGovernor.TryNotePeerPendingBytes(steam.Record.assignedSlot,
                (int)FrameWorkGovernor.PeerPendingPauseBytes + 1024, steam.ClockSeconds),
                "the local ledger accepts the pending bytes");
            SendAssert.True(plugin.workGovernor.PeerPendingPaused(steam.Record.assignedSlot),
                "and pauses that peer once it is over the pause line");
            int nativeBeforeLocalPause = steam.Fake.SendCalls;
            SendAssert.Equal(SendResult.Sent, plugin.SendTo(BoundaryPacket(8, 0x0E), steam.Peer),
                "local production pressure must not block draining an admitted datagram");
            SendAssert.Equal(1, plugin.sendBulkPaused, "only the SDK pause blocks submission");
            SendAssert.Equal(nativeBeforeLocalPause + 1, steam.Fake.SendCalls,
                "the admitted datagram reaches native so pending can drain");
            SendAssert.Equal(SendResult.Sent, plugin.SendTo(BoundaryPacket(8, 0x01), steam.Peer),
                "control/state traffic keeps flowing while bulk is paused");

            // 没有本地账的 peer 不被拦：没有账 = 没有积压。
            BoundaryScene other = BoundarySceneNew();
            SendAssert.Equal(SendResult.Sent, other.Plugin.SendTo(BoundaryPacket(8, 0x0E), other.Peer),
                "and its bulk goes out");
        }

        // ---------------------------------------------------------------- D05（R06 §7.2 + §9.6）

        // 每一种 `SendResult` 都要落到**它自己**的那一笔账上，并且**原样返回**给调用方
        //（重试/背压/恢复策略都在调用方）。混进 `sendErrors` 就分不出"连不上"和"socket 出错"。
        internal static void SendCaseD05()
        {
            BoundaryScene scene = BoundarySceneNew();
            EtgMultiplayerPlugin plugin = scene.Plugin;

            // 没有传输：NotConnected（这属于"投出去但没有传输"，用 packetsOutDroppedNoTransport 表达；
            // 传输层返回的 NotConnected 才走 sendNotConnected）。
            plugin.activeTransport = null;
            SendAssert.Equal(SendResult.NotConnected, plugin.SendTo(BoundaryPacket(8, 0x01), scene.Peer),
                "a submission without a transport is NotConnected");
            SendAssert.Equal(1, plugin.packetsOutDroppedNoTransport,
                "a packet dropped for lack of a transport is counted as such");
            SendAssert.Equal(0, plugin.sendNotConnected,
                "the no-transport path is not the transport-level NotConnected counter");
            plugin.activeTransport = scene.Scripted;

            scene.Scripted.Next = SendResult.Sent;
            SendAssert.Equal(SendResult.Sent, plugin.SendTo(BoundaryPacket(8, 0x01), scene.Peer),
                "Sent is returned unchanged");
            scene.Scripted.Next = SendResult.BufferConsumed;
            SendAssert.Equal(SendResult.BufferConsumed, plugin.SendTo(BoundaryPacket(8, 0x01), scene.Peer),
                "BufferConsumed is returned unchanged");
            scene.Scripted.Next = SendResult.WouldBlock;
            SendAssert.Equal(SendResult.WouldBlock, plugin.SendTo(BoundaryPacket(8, 0x01), scene.Peer),
                "WouldBlock is returned unchanged");
            scene.Scripted.Next = SendResult.Dropped;
            SendAssert.Equal(SendResult.Dropped, plugin.SendTo(BoundaryPacket(8, 0x01), scene.Peer),
                "Dropped is returned unchanged");
            scene.Scripted.Next = SendResult.InvalidPacket;
            SendAssert.Equal(SendResult.InvalidPacket, plugin.SendTo(BoundaryPacket(8, 0x01), scene.Peer),
                "InvalidPacket is returned unchanged");
            scene.Scripted.Next = SendResult.NotConnected;
            SendAssert.Equal(SendResult.NotConnected, plugin.SendTo(BoundaryPacket(8, 0x01), scene.Peer),
                "a transport-level NotConnected is returned unchanged");
            scene.Scripted.Next = SendResult.Failed;
            SendAssert.Equal(SendResult.Failed, plugin.SendTo(BoundaryPacket(8, 0x01), scene.Peer),
                "Failed is returned unchanged");

            SendAssert.Equal(2, plugin.packetsOut, "Sent and BufferConsumed are both counted as accepted");
            SendAssert.Equal(1, plugin.sendWouldBlock, "one back-pressure sample is counted");
            SendAssert.Equal(1, plugin.sendDropped, "one by-design drop is counted");
            SendAssert.Equal(1, plugin.sendNotConnected, "one transport-level NotConnected is counted");
            SendAssert.Equal(1, plugin.sendInvalidPackets,
                "the transport's InvalidPacket joins the malformed-packet counter");
            SendAssert.Equal(2, plugin.sendErrors,
                "only the unclassified failure and the no-transport submission land in sendErrors");
            SendAssert.Equal(8, plugin.sendAttempts, "every submission is counted exactly once");
            SendAssert.Equal(7, scene.Scripted.SendCalls,
                "the no-transport submission is the only one that never reached the transport");
        }

        // ---------------------------------------------------------------- D06（§9.6 + 第 16 轮台账）

        // Sent / BufferConsumed 之后的那笔账：全局 packetsOut、每 peer 的发送时刻与数据报数、
        // 分析器长度，以及该连接收发台账里的外层类型与实际提交通道。
        internal static void SendCaseD06()
        {
            BoundaryScene scene = BoundarySceneNew();
            EtgMultiplayerPlugin plugin = scene.Plugin;
            byte[] packet = BoundaryPacket(8, 0x01);

            Time.unscaledTime = 12.5f;
            SendAssert.Equal(SendResult.Sent, plugin.SendTo(packet, scene.Peer), "the packet goes out");
            SendAssert.Equal(1, plugin.packetsOut, "exactly one packet is counted out");
            SendAssert.EqualFloat(12.5f, scene.Record.lastTxAt, "the peer's transmit stamp is refreshed");
            SendAssert.Equal(1, scene.Record.datagramsSentTo, "the per-peer datagram count advances");
            SendAssert.Equal((long)packet.Length, (long)plugin.lastProfileSendBytes,
                "the profiler sees the packet length");
            SendAssert.True(lastTracePeer == scene.Record, "the peer trace targets the peer that was sent to");
            SendAssert.Equal((long)0x01, (long)lastTraceType, "the trace records the message type");
            SendAssert.Equal((long)ChannelId.State, (long)lastTraceChannel,
                "the trace records the channel from the policy table");
            SendAssert.True(lastTraceTx, "the trace marks the direction as outbound");
            SendAssert.Equal((long)scene.Peer.id, (long)scene.Scripted.Targets[0].id,
                "the transport is asked to send to the requested peer");
            SendAssert.Equal(0, scene.Scripted.LastOffset, "the send starts at offset 0");
            SendAssert.Equal((long)packet.Length, (long)scene.Scripted.LastCount, "the whole packet is handed over");
            SendAssert.True(scene.Scripted.Sent[0][4] == 0x01, "the transport received the packet bytes as-is");

            // BufferConsumed 走同一条成功分支（SDK/传输已接管所有权）。
            Time.unscaledTime = 13.5f;
            scene.Scripted.Next = SendResult.BufferConsumed;
            SendAssert.Equal(SendResult.BufferConsumed, plugin.SendTo(packet, scene.Peer),
                "a transport that consumed the buffer is still a success");
            SendAssert.Equal(2, plugin.packetsOut, "it is counted as accepted as well");
            SendAssert.EqualFloat(13.5f, scene.Record.lastTxAt, "and it refreshes the transmit stamp");
            SendAssert.Equal(2, scene.Record.datagramsSentTo, "and advances the datagram count");

            // 计数饱和：`uint.MaxValue` 是"这条连接已经数不清了"，不能溢出回 0。
            scene.Record.datagramsSentTo = uint.MaxValue;
            scene.Scripted.Next = SendResult.Sent;
            SendAssert.Equal(SendResult.Sent, plugin.SendTo(packet, scene.Peer), "the third packet goes out");
            SendAssert.Equal((long)uint.MaxValue, (long)scene.Record.datagramsSentTo,
                "the datagram counter saturates instead of wrapping");
            SendAssert.Equal(3, plugin.packetsOut, "the saturated send is still counted out");
            SendAssert.Equal(3, plugin.sendAttempts, "three submissions, three attempts");

            // The adapter has copied the shot. A reentrant callback reuses the buffer
            // for a snapshot and replaces the peer before success is accounted for.
            byte[] wrapped = BoundaryWorldPacket(0x77);
            Peer replacement = new Peer();
            scene.Scripted.AfterCopy = delegate {
                wrapped[WireProtocol.EnvelopeSize + 4] = 0x30;
                plugin.peers[scene.Peer] = replacement;
            };
            SendAssert.Equal(SendResult.Sent, plugin.SendTo(wrapped, scene.Peer), "wrapped shot is accepted");
            SendAssert.Equal((long)ChannelId.Event, (long)scene.Scripted.Policies[3].Channel, "shot uses Event");
            SendAssert.Equal((long)scene.Scripted.Policies[3].Channel, (long)lastTraceChannel,
                "trace records the submitted channel even after buffer reuse");
            SendAssert.Equal((long)WireProtocol.MsgWorldEnvelope, (long)lastTraceType, "trace keeps the outer type");
            SendAssert.True(lastTracePeer == replacement && replacement.datagramsSentTo == 1,
                "accounting uses the peer mapped after the adapter returns");
        }
    }
}

namespace EtgMultiplayer.SteamSocketsTests
{
    internal static class SendBoundaryHarness
    {
        private static int Main(string[] args)
        {
            KeyValuePair<string, Action>[] cases = new KeyValuePair<string, Action>[]
            {
                new KeyValuePair<string, Action>("D01", EtgMultiplayerPlugin.SendCaseD01),
                new KeyValuePair<string, Action>("D02", EtgMultiplayerPlugin.SendCaseD02),
                new KeyValuePair<string, Action>("D03", EtgMultiplayerPlugin.SendCaseD03),
                new KeyValuePair<string, Action>("D04", EtgMultiplayerPlugin.SendCaseD04),
                new KeyValuePair<string, Action>("D05", EtgMultiplayerPlugin.SendCaseD05),
                new KeyValuePair<string, Action>("D06", EtgMultiplayerPlugin.SendCaseD06),
            };
            string filter = args.Length > 0 ? args[0] : "";
            int pass = 0, fail = 0;
            for (int i = 0; i < cases.Length; i++)
            {
                if (filter.Length > 0 && !cases[i].Key.StartsWith(filter, StringComparison.Ordinal)) continue;
                try
                {
                    cases[i].Value();
                    pass++;
                    Console.WriteLine("PASS " + cases[i].Key);
                }
                catch (Exception error)
                {
                    fail++;
                    Console.WriteLine("FAIL " + cases[i].Key + " " + error.Message);
                }
            }
            Console.WriteLine("SEND_BOUNDARY_RESULT pass=" + pass.ToString() + " fail=" + fail.ToString());
            return fail == 0 ? 0 : 1;
        }
    }
}
