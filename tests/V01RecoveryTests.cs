using System;
using System.Collections.Generic;
using System.Diagnostics;
using EtgMultiplayer.SteamSocketsTests;

namespace EtgMultiplayer
{
    // 清单 §5 V01「真实接收积压到恢复」的组合夹具：接收链（真 `PumpReceive` + 真 adapter +
    // staging/deferred）与恢复动作（真 `NoteUntoleratedDrop` + 真 `ProcessTransportRecovery`）
    // 串成一条链，而不是直接向丢失计数 helper 注入 32 次（那是 `tests/S2IntegrationTests.cs:209`
    // 的手法）。本文件只补被抽取方法/常量引用的成员；场景骨架沿用 `tests/SendBoundaryTests.cs`
    // （runner 复制成 `SendBoundaryFixture.cs` 并打 `partial` 补丁，做法同
    // `tests/test_s2_integration.ps1`）。
    //
    // 抽取的产品方法（runner 逐名校验"恰好一条"）：PumpReceive / InnerTypeOf /
    // IsBudgetExemptDatagram / SteamInboundStillAuthorized / PacketReceivedTicks /
    // DropDeferredPacketsFrom / NoteUntoleratedDrop / ProcessTransportRecovery /
    // BroadcastPacket / SendTo / TrySendTo / ChannelIdOf / PeerSendable + 常量
    // MaxDatagramsPerFrame / ReceiveSoftSeconds / ReceiveHardSeconds / DeferredQueueCapacity /
    // DeferredQueueByteCapacity / UntoleratedDropLimit / PeerTimeout 与各 opcode。
    //
    // 诚实边界（必须原样写进台账，不许当成真机证明）：
    //   1. 没有 Steam、没有网络、没有 Unity 主线程。2ms/3ms 是**检查阈值**；夹具用真
    //      Stopwatch 驱动它、并用可控自旋跨过它，这不等于真机主线程不会超时。
    //   2. `HandlePacket` 是**派发汇点桩**（按标记自旋以消耗预算）；Goop 光栅/安装语义在
    //      S3-01 套件，本套件只证明"包到手"这条链。
    //   3. `SteamIdOfPeer`/`SteamPacketAuthorized` 是桩（真身读 adapter 活记录表与名册）；
    //      被门本身是真的 `SteamInboundStillAuthorized`。
    //   4. `DiscardConnectionWork`/`TryHoldLobbySeat`/`DropConnection`/`SteamLobbySession` 是桩
    //      （真身在 `src/EtgMultiplayerSession.cs`/`EtgMultiplayerFoyerLobby.cs`，S2 套件覆盖真身）。
    //   5. C09 用真 tracker 结算身份，但 Goop **安装**半程由 S3-01 覆盖。
    //   6. C10 证明接收积压溢出分支**结构上不可达**（`attempts` 是排空段与原生读段共享的每帧预算，
    //      队列一深排空段就用满它、原生读段整段被跳过）。为给到"队列超过上限"这一状态，夹具**显式
    //      入队** 1300 条（字节账同步）；驱动它的排空、预算判定、跳过与恢复全是真产品代码。

    internal static partial class Time
    {
        // 真身是 UnityEngine.Time；`PumpReceive` 的即时路径用它做处理耗时读数。
        internal static float realtimeSinceStartup;
    }

    public partial class EtgMultiplayerPlugin
    {
        // ---- 线格式与预算常量由 runner 从产品抽取后注入（本文件不留复制件） ----

        // ---- 收包泵状态：产品里散在 Mod.cs / Profiler.cs，这里按同形声明 ----
        internal enum TransportKind { None = 0, Udp = 1, Steam = 2 }
        internal enum LinkState { Connecting = 0, Connected = 1, Failed = 2 }

        internal bool TransportReady = true;
        internal SteamSocketsTransport steamSocketsTransport;
        internal UdpTransport udpTransport;
        internal TransportKind activeTransportKind = TransportKind.None;
        internal readonly Stopwatch profileClock = Stopwatch.StartNew();
        internal readonly Queue<byte[]> deferredDatagrams = new Queue<byte[]>();
        internal readonly Queue<PeerHandle> deferredSources = new Queue<PeerHandle>();
        internal readonly Queue<long> deferredReceivedTicks = new Queue<long>();
        internal long deferredQueueBytes;
        internal long deferredDrainedPackets, deferredDrainedBytes;
        internal long pumpDeferred, pumpOverflow, pumpOverflowBytes, pumpHardStop;
        internal long receiveRejected, receiveFatal, pumpUnattributed, steamUnexpectedPeers;
        internal long packetsIn, goopChunkReadFromSocket, snapReadFromSocket, goopChunkHandedToPacket;
        internal long goopChunkBacklogDrops, goopBaselineBacklogDrops, goopOpBacklogDrops;
        internal long goopChunkPumpDeferred, goopChunkPumpLeftover;
        internal long receivePhys, receiveStaged, receiveStagedFrames, perfSlowReceiveFrames;
        internal long pumpFramesWithLeftover, pumpLeftoverPeak, pumpLeftoverEpochPeak;
        internal long untoleratedDrops, untoleratedDropEscalations;
        internal long broadcastPeerSends, broadcastPeerSkips;
        internal double pendingDatagramQueueDelay;
        internal double perfWorstHandlerMs;
        internal byte perfWorstHandlerType;
        internal readonly List<string> slowHandlerSamples = new List<string>();
        internal float slowPacketLogAt;
        internal bool broadcastSkipLogged;
        internal PeerHandle manualPeer;
        internal bool HasManualPeer;
        private Guid admissionAttemptId;
        internal readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery =
            new Dictionary<PeerHandle, Peer>();

        // ---- 恢复动作引用的会话状态（真 `ProcessTransportRecovery` 写它们） ----
        internal bool IsClient;
        internal float sinceLastRx;
        internal LinkState link;
        internal string linkError = "";
        internal SteamLobbySession steamLobby;
        internal BaselineTransferTracker baselineTransfers;

        // ---- 桩类型：真身在 `src/EtgMultiplayerSteamLobby.cs`（该文件不进本套件） ----
        // UDP remains a diagnostic stub; these legacy suites exercise Steam recovery.
        // The real UDP handle/recovery contract belongs to UdpRecoveryHandleTests.cs.
        internal sealed class UdpTransport
        {
            internal int PendingBytes;
            internal long DeferredDrains;
            internal PeerHandle HandleFor(System.Net.IPEndPoint endpoint)
            {
                throw new NotSupportedException("UDP handle allocation is not covered by this legacy fixture");
            }
        }

        internal sealed class SteamLobbySession
        {
            internal int SessionFailureReports;
            internal string LastSessionFailure = "";
            internal void NoteSessionFailure(string reason)
            {
                SessionFailureReports++;
                LastSessionFailure = reason;
            }
        }

        internal sealed partial class Peer
        {
            internal PeerHandle handle;
            internal uint untoleratedDrops;
            internal int participantId;
            // 真身在 `src/EtgMultiplayerMod.cs` 的 `Peer`：`BroadcastPacket` 靠它判"对端还在不在"。
            // -1f = 刚收到过 ⇒ 走"活着却发不出"那一路（正是要验的升级路径）。
            internal float lastRx = -1f;
        }

        // ---- 基线传输账本（真身 `src/EtgMultiplayerBaselineTransfer.cs`，进本套件） ----
        private BaselineTransferTracker BaselineTransfers()
        {
            if (baselineTransfers == null)
            {
                if (workGovernor == null) workGovernor = new FrameWorkGovernor();
                baselineTransfers = new BaselineTransferTracker(workGovernor);
            }
            return baselineTransfers;
        }

        // ---- 分析器/日志桩（真身写 Profiler 与 BepInEx） ----
        internal int stubProfileDeferredCalls, stubProfileDatagramCalls, stubPerfFrameItems;
        private double ProfileSeconds(long ticks) { return (double)ticks / Stopwatch.Frequency; }
        private void ProfileDeferred() { stubProfileDeferredCalls++; }
        private void ProfileDatagram(byte[] data, long startTicks, long receivedTicks) { stubProfileDatagramCalls++; }
        private void ProfileKernelPendingBytes(long bytes) { }
        private void PerfReceiveBytes(int bytes) { }
        private void PerfFrameItem(double ms) { stubPerfFrameItems++; }
        private void PerfReceive(double ms) { }

        // ---- 派发汇点：按 `data[7]` 标记自旋，用来可控地消耗 soft/hard 预算 ----
        // 标记 0x01 = 贵（按 `stubSpinMs` 自旋），其它 = 便宜。业务语义不在本套件。
        internal readonly List<byte[]> handled = new List<byte[]>();
        internal readonly List<PeerHandle> handledFrom = new List<PeerHandle>();
        internal double stubSpinMs;
        private void HandlePacket(byte[] data, PeerHandle from)
        {
            handled.Add(data);
            handledFrom.Add(from);
            if (stubSpinMs <= 0.0 || data == null || data.Length < 8 || data[7] != 0x01) return;
            long until = Stopwatch.GetTimestamp() + (long)(stubSpinMs / 1000.0 * Stopwatch.Frequency);
            while (Stopwatch.GetTimestamp() < until) { }
        }

        // ---- 入站授权桩：真身读 adapter 活记录表 + lobby 名册 ----
        internal string stubSteamId = "76561198000000001";
        internal bool stubPacketAuthorized = true;
        internal readonly HashSet<PeerHandle> authorizedPeers = new HashSet<PeerHandle>();
        private string SteamIdOfPeer(PeerHandle handle)
        {
            if (activeTransportKind != TransportKind.Steam || !handle.IsValid) return "";
            return authorizedPeers.Contains(handle) ? stubSteamId : "";
        }
        private bool SteamPacketAuthorized(string id, byte[] packet) { return stubPacketAuthorized; }

        // ---- 恢复出口桩（真身在 Session.cs / FoyerLobby.cs；S2 套件覆盖真身） ----
        internal int discardCalls, tryHoldSeatCalls, dropConnectionCalls;
        internal bool stubHoldSeat = true;
        internal string lastDropReason = "";
        private void DiscardConnectionWork(Peer peer) { discardCalls++; }
        private bool TryHoldLobbySeat(PeerHandle handle, Peer peer) { tryHoldSeatCalls++; return stubHoldSeat; }
        private void DropConnection(PeerHandle handle, Peer peer, string reason)
        {
            dropConnectionCalls++;
            lastDropReason = reason;
            peers.Remove(handle);
        }
        // ------------------------------------------------------------------ 用例
        // `BoundaryScene`/`BoundarySceneSteam`/`BoundaryPacket` 等场景工厂是插件类**自身的成员**
        // （`tests/SendBoundaryTests.cs:150+`），所以本套件也写成插件类的嵌套类，才能按名调用它们。
        internal static class V01RecoveryMain
        {
        private static int failures;
        private static int checks;

        private static void Check(bool condition, string message)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + message);
        }

        private static void Same(long expected, long actual, string message)
        {
            Check(expected == actual, message + " (expected " + expected + ", actual " + actual + ")");
        }

        // 交付的是 adapter 自己拷出来的缓冲区（`Receive` 里逐条 `new byte[copied]`），所以只有内容
        // 能证明"还是那一包"；引用相等在真 adapter 上永远为假。
        private static bool SameBytes(byte[] expected, byte[] actual)
        {
            if (expected == null || actual == null) return expected == actual;
            if (expected.Length != actual.Length) return false;
            for (int i = 0; i < expected.Length; i++) if (expected[i] != actual[i]) return false;
            return true;
        }

        // ---- 场景：真 adapter + 真 pump；Steam 后端显式选中 ----
        private static BoundaryScene Scene()
        {
            BoundaryScene scene = BoundarySceneSteam();
            EtgMultiplayerPlugin p = scene.Plugin;
            p.steamSocketsTransport = scene.Transport;
            p.activeTransportKind = EtgMultiplayerPlugin.TransportKind.Steam;
            p.steamLobby = new EtgMultiplayerPlugin.SteamLobbySession();
            p.authorizedPeers.Add(scene.Peer);
            scene.Record.assignedSlot = 1;
            scene.Record.handle = scene.Peer;
            scene.Record.participantId = 1;
            return scene;
        }

        private static byte[] Packet(int length, byte opcode, byte marker)
        {
            byte[] packet = new byte[length];
            for (int i = 0; i < length; i++) packet[i] = (byte)(i % 251);
            packet[4] = opcode;
            packet[7] = marker;
            return packet;
        }

        // 便宜包（不消耗预算）与贵包（交付时按 `stubSpinMs` 自旋）。
        private static byte[] Cheap(byte opcode) { return Packet(64, opcode, 0x00); }
        private static byte[] Expensive(byte opcode) { return Packet(64, opcode, 0x01); }

        private static void Push(BoundaryScene scene, byte[] data)
        {
            scene.Fake.PushMessage(scene.Fake.LastPollGroup(), scene.Fake.LastConnection().Handle, data, 0, 1);
        }

        private static void PushFrom(BoundaryScene scene, uint connection, byte[] data)
        {
            scene.Fake.PushMessage(scene.Fake.LastPollGroup(), connection, data, 0, 1);
        }

        private static List<byte[]> Chunks(int count)
        {
            List<byte[]> chunks = new List<byte[]>();
            for (int i = 0; i < count; i++) chunks.Add(Packet(16, 0x0E, 0x00));
            return chunks;
        }

        // 不可丢探针类型：`0x0D MsgRecoveryHandshake` 是 Control/ReliableNoNagle —— 既不在
        // `IsBudgetExemptDatagram` 的豁免清单里，也不是可丢语义。用例开头显式核对这两个判定，
        // 防止策略表漂移后测试静默失效。
        private const byte Untolerated = 0x0D;

        private static void CheckOpcodeChoice()
        {
            Check(!EtgMultiplayerTransportPolicy.IsLossTolerant(Untolerated),
                "0x0D must stay loss-intolerant or this suite means nothing");
            Check(!EtgMultiplayerTransportPolicy.IsLossTolerant(0x48),
                "0x48 (goop ops) must stay loss-intolerant");
            Check(!EtgMultiplayerTransportPolicy.IsLossTolerant(MsgGoopChunk),
                "0x4E (goop chunk) must stay loss-intolerant");
        }

        // 不可发但"还活着"的对端：连接已登记、状态还没到 Connected（`IsPeerConnected` 为假），
        // 而且没有超时 ⇒ 正是广播闸 §8.4 要计数的那种跳过。
        private static PeerHandle ConnectingPeer(BoundaryScene scene, ulong steamId, int slot, int build)
        {
            EtgMultiplayerPlugin p = scene.Plugin;
            string error = "";
            PeerHandle handle;
            Check(scene.Transport.BeginConnect(steamId, 17, 1, build, out handle, out error),
                "the adapter accepts a second (connecting) peer: " + error);
            Check(!p.PeerSendable(handle), "the connecting peer is not sendable yet");
            EtgMultiplayerPlugin.Peer record = new EtgMultiplayerPlugin.Peer();
            record.assignedSlot = slot;
            record.lastRx = 0f;                 // 有座位、没超时 ⇒ 会话里还算"活着"
            record.handle = handle;
            record.participantId = slot;
            p.peers[handle] = record;
            p.authorizedPeers.Add(handle);
            return handle;
        }

        // ------------------------------------------------------------------ C01
        // 全合法流：预算内的多次 pump 把全部数据报**恰好交付一次**，记账与物理读数一致、不误升级。
        private static void C01()
        {
            CheckOpcodeChoice();

            // 冷 JIT：整条调用链的第一次执行要为每个方法付一次编译成本，3ms 硬预算在冷启动下必然
            // 超支（实测 `handled=1 … hardStop=1 staged=5`）。先在一次性场景里热一遍，再用全新场景
            // 测量 —— 否则测的是 JIT，不是产品。
            BoundaryScene warm = Scene();
            Push(warm, Cheap(Untolerated));
            warm.Plugin.PumpReceive();
            Console.WriteLine("V01_C01 warmup handled={0} hardStop={1} delivered={2} staged={3}",
                warm.Plugin.handled.Count, warm.Plugin.pumpHardStop, warm.Transport.MessagesDelivered,
                warm.Transport.StagedCount);
            Check(warm.Plugin.handled.Count == 1 && warm.Transport.StagedCount == 0,
                "the warm-up datagram is delivered whole on the cold pump");

            BoundaryScene s = Scene();
            EtgMultiplayerPlugin p = s.Plugin;
            for (int i = 0; i < 6; i++) Push(s, Cheap(Untolerated));
            int pumps = 0;
            while (p.handled.Count < 6 && pumps < 4)
            {
                pumps++;
                p.PumpReceive();
            }
            Console.WriteLine("V01_C01 handled={0} packetsIn={1} delivered={2} read={3} adapterRefused={4} rejected={5} staged={6} deferred={7} hardStop={8} fatal={9} bridgeErrors={10} batchLimit={11} pumps={12}",
                p.handled.Count, p.packetsIn, s.Transport.MessagesDelivered, s.Transport.ReceiveMessagesReceived,
                s.Transport.ReceiveRefused, p.receiveRejected, s.Transport.StagedCount, p.pumpDeferred,
                p.pumpHardStop, p.receiveFatal, s.Transport.BridgeErrors, s.Transport.ReceiveBatchLimit, pumps);
            Same(6, p.handled.Count, "all six legal datagrams reach the dispatcher");
            Check(pumps <= 3, "six datagrams drain within a few budgeted pumps (took " + pumps + ")");
            Same(0, p.pumpDeferred, "a fast frame never parks anything");
            Same(0, p.deferredDatagrams.Count, "the backlog stays empty");
            Same(6, p.packetsIn, "every accepted datagram is counted exactly once");
            Same(6, s.Transport.ReceiveMessagesReceived, "the adapter reports six physical messages");
            Same(6, s.Transport.MessagesDelivered, "the adapter delivers each staged message exactly once");
            Same(0, s.Transport.StagedCount, "the staging buffer drains completely");
            Same(0, p.receiveFatal, "no fatal read");
            Same(0, p.pumpUnattributed, "no unattributable read");
            Same(0, p.untoleratedDrops, "no loss accounting on the healthy path");
            Same(0, p.untoleratedDropEscalations, "no escalation on the healthy path");
            Same(0, s.Transport.BridgeErrors, "no native error on the healthy path");
            for (int i = 0; i < p.handledFrom.Count; i++)
                Check(p.handledFrom[i].Equals(s.Peer), "every dispatch carries the real peer handle");
        }

        // ------------------------------------------------------------------ C02
        // 全非法 / 混合流：授权门挡住未授权来源，但不破坏枚举与后续交付。
        private static void C02()
        {
            BoundaryScene s = Scene();
            EtgMultiplayerPlugin p = s.Plugin;

            // 1) 未授权：包被物理消费（adapter MessagesReceived 涨），但不派发、不算已接受的包、
            // 也不算"应用层丢弃"（`packetsIn++` 在授权门之后）。
            p.authorizedPeers.Clear();
            Push(s, Cheap(Untolerated));
            Push(s, Cheap(Untolerated));
            p.PumpReceive();
            Same(0, p.handled.Count, "an unauthorized source is never dispatched");
            Same(2, s.Transport.MessagesReceived, "the datagrams are still physically consumed");
            Same(0, p.packetsIn, "an unauthorized datagram is not an accepted packet");
            Same(2, p.pumpUnattributed, "both are counted as unattributable");
            Same(2, p.steamUnexpectedPeers, "both are counted as unexpected Steam peers");
            Same(0, p.untoleratedDrops, "the gate does not turn into a loss escalation");

            // 2) 正对照：同一条连接的包在授权恢复后必须照常交付。
            p.authorizedPeers.Add(s.Peer);
            Push(s, Cheap(Untolerated));
            p.PumpReceive();
            Same(1, p.handled.Count, "the same source is dispatched once it is authorized again");

            // 3) 混合流：授权是在**派发那一刻**判定的，所以"中间一条非法"必须在两次 pump 之间制造。
            byte[] first = Packet(64, Untolerated, 0x02);
            byte[] second = Packet(64, Untolerated, 0x03);
            Push(s, first);
            p.PumpReceive();
            Same(2, p.handled.Count, "the authorized datagram before the gate change is delivered");
            p.authorizedPeers.Clear();
            long unattributedBefore = p.pumpUnattributed;
            Push(s, Cheap(Untolerated));
            p.PumpReceive();
            Same(2, p.handled.Count, "the unauthorized datagram between the two is refused");
            Same(unattributedBefore + 1, p.pumpUnattributed, "only the refused read is counted unattributable");
            p.authorizedPeers.Add(s.Peer);
            Push(s, second);
            p.PumpReceive();
            Same(3, p.handled.Count, "the authorized datagram after the gate change is delivered");
            Same(3, p.packetsIn, "every accepted datagram was counted exactly once");
            Check(SameBytes(first, p.handled[1]) && SameBytes(second, p.handled[2]),
                "delivery order and payload follow the wire order");

            // 4) 原生读数里出现本 adapter 不认识的连接：不得被当成本会话的包交付。
            BoundaryScene t = Scene();
            EtgMultiplayerPlugin q = t.Plugin;
            PushFrom(t, t.Fake.LastConnection().Handle + 1, Cheap(Untolerated));
            Push(t, Cheap(Untolerated));
            q.PumpReceive();
            Same(1, q.handled.Count, "a message from an unknown native connection is not delivered");
            Check(q.handledFrom[0].Equals(t.Peer), "the delivered datagram belongs to the known peer");
        }

        // ------------------------------------------------------------------ C03
        // staging / 批量额度 / SDK 空：跨 batch 排空、物理消费一次、空读有界。
        private static void C03()
        {
            BoundaryScene s = Scene();
            EtgMultiplayerPlugin p = s.Plugin;
            int capacity = s.Transport.StagingCapacity;
            Check(capacity > 0, "the adapter reports a staging capacity");
            for (int i = 0; i < capacity + 5; i++) Push(s, Cheap(Untolerated));
            p.PumpReceive();
            Same(capacity + 5, p.handled.Count, "more than one native batch is drained in one pump");
            Same(capacity + 5, s.Transport.ReceiveMessagesReceived, "physical reads cover every message once");
            Same(0, s.Transport.StagedCount, "staging is empty when the pump returns");
            Same(capacity + 5, p.packetsIn, "the pump counts exactly the delivered datagrams");
            int callsAfterDrain = s.Fake.ReceiveCalls;
            p.PumpReceive();
            Same(capacity + 5, p.handled.Count, "an empty SDK does not re-deliver anything");
            Check(s.Fake.ReceiveCalls > callsAfterDrain, "an empty SDK is still probed, not spun forever");
            Check(s.Fake.ReceiveCalls <= callsAfterDrain + 2, "the empty probe is bounded");
            Same(0, p.receiveFatal, "an empty SDK is Empty, not Fatal");

            // "SDK 空但 staging 非空"：手动读一次把包留在 staging，pump 只交付它们，且不再增加物理读数。
            BoundaryScene t = Scene();
            EtgMultiplayerPlugin q = t.Plugin;
            for (int i = 0; i < 3; i++) Push(t, Cheap(Untolerated));
            t.Transport.SetReceiveBatchLimit(8);
            ReceivedPacket staged;
            ReceiveResult manualRead = t.Transport.Receive(out staged);
            Check(manualRead == ReceiveResult.Packet, "the manual read stages a message");
            Same(2, t.Transport.StagedCount, "two messages stay staged while the SDK inbox is empty");
            long physicalBefore = t.Transport.ReceiveMessagesReceived;
            q.PumpReceive();
            Same(2, q.handled.Count, "the pump drains the staged messages");
            Same(physicalBefore, t.Transport.ReceiveMessagesReceived, "no new physical consumption");
            Same(0, t.Transport.StagedCount, "staging is empty afterwards");
        }

        // ------------------------------------------------------------------ C04
        // deferred 出队前的再授权：失效来源当帧不派发，字节账滚动回退；正对照必须交付。
        private static void C04()
        {
            BoundaryScene s = Scene();
            EtgMultiplayerPlugin p = s.Plugin;
            for (int i = 0; i < 2; i++)
            {
                p.deferredDatagrams.Enqueue(Cheap(Untolerated));
                p.deferredSources.Enqueue(s.Peer);
                p.deferredReceivedTicks.Enqueue(p.profileClock.ElapsedTicks);
                p.deferredQueueBytes += 64;
            }
            p.authorizedPeers.Remove(s.Peer);
            p.PumpReceive();
            Same(0, p.handled.Count, "a deferred datagram from a peer that left is not dispatched");
            Same(2, p.pumpUnattributed, "the re-authorization gate counts both as unattributable");
            Same(2, p.deferredDrainedPackets, "both were dequeued, not left behind");
            Same(0, p.deferredDatagrams.Count, "the backlog is empty after the drain");
            Same(0, p.deferredQueueBytes, "the byte accounting is rolled back on drain");

            BoundaryScene t = Scene();
            EtgMultiplayerPlugin q = t.Plugin;
            for (int i = 0; i < 2; i++)
            {
                q.deferredDatagrams.Enqueue(Cheap(Untolerated));
                q.deferredSources.Enqueue(t.Peer);
                q.deferredReceivedTicks.Enqueue(q.profileClock.ElapsedTicks);
                q.deferredQueueBytes += 64;
            }
            q.PumpReceive();
            Same(2, q.handled.Count, "the same backlog is dispatched while the peer is still authorized");
            Same(0, q.pumpUnattributed, "no authorization rejection in the control case");
            Same(0, q.deferredQueueBytes, "the byte ledger drains with the queue");
        }

        // ------------------------------------------------------------------ C05
        // 退出闸（`DropDeferredPacketsFrom`）：只摘该 peer、别人原序保留、账目一致；
        // 而且摘掉之后同连接的新包也进不来。
        private static void C05()
        {
            BoundaryScene s = Scene();
            EtgMultiplayerPlugin p = s.Plugin;
            PeerHandle other = ConnectingPeer(s, 76561198000000077UL, 2, 7);

            for (int i = 0; i < 3; i++)
            {
                p.deferredDatagrams.Enqueue(Cheap(Untolerated));
                p.deferredSources.Enqueue(s.Peer);
                p.deferredReceivedTicks.Enqueue(p.profileClock.ElapsedTicks);
                p.deferredQueueBytes += 64;
            }
            byte[] survivorFirst = Cheap(Untolerated);
            byte[] survivorSecond = Cheap(Untolerated);
            p.deferredDatagrams.Enqueue(survivorFirst);
            p.deferredSources.Enqueue(other);
            p.deferredReceivedTicks.Enqueue(p.profileClock.ElapsedTicks);
            p.deferredDatagrams.Enqueue(survivorSecond);
            p.deferredSources.Enqueue(other);
            p.deferredReceivedTicks.Enqueue(p.profileClock.ElapsedTicks);
            p.deferredQueueBytes += 128;

            p.DropDeferredPacketsFrom(s.Peer);
            Same(2, p.deferredDatagrams.Count, "only the departed peer's backlog is purged");
            Same(128, p.deferredQueueBytes, "the byte accounting follows the purge");

            p.authorizedPeers.Remove(s.Peer);
            p.PumpReceive();
            Same(2, p.handled.Count, "the surviving peer's datagrams are still delivered");
            Check(ReferenceEquals(p.handled[0], survivorFirst) && ReferenceEquals(p.handled[1], survivorSecond),
                "the surviving peer's order is preserved");
            Check(p.handledFrom[0].Equals(other), "the delivered datagrams belong to the other peer");
            Same(0, p.deferredDatagrams.Count, "the backlog is empty afterwards");
        }

        // ------------------------------------------------------------------ C06
        // 积压上限的可达性**实测**：`deferredDatagrams` 只在"pastSoft 且非豁免"的延时分支增长
        // （`src/EtgMultiplayerMod.cs:4829`，另一个 Enqueue 点是 `DropDeferredPacketsFrom` 的保留
        // 重入队 `:4462`），而同一个 `attempts/processed` 预算先把上一帧的积压排干（排出循环在前），
        // 所以单次调用里队列深度上界 ≈ `MaxDatagramsPerFrame`。这里用 60 次真实 pump 调用量出实际
        // 峰值，并说明 1024 条 / 2MiB 两个上限在该结构下不可达 ⇒ `pumpOverflow`（:4788-4825）及其
        // "不可丢丢失"升级在接收路径上不可达。这是**证据**，不是推断。
        private static void C06()
        {
            BoundaryScene s = Scene();
            EtgMultiplayerPlugin p = s.Plugin;
            p.stubSpinMs = 1.2;                    // 两个贵包 ≈ 2.4ms > soft(2ms)，仍在 hard(3ms) 内
            long maxDepth = 0;
            long maxBytes = 0;
            long deferredTotal = 0;
            for (int call = 0; call < 60; call++)
            {
                Push(s, Expensive(Untolerated));   // 先烧掉 soft 预算
                Push(s, Expensive(Untolerated));
                for (int i = 0; i < 60; i++) Push(s, Cheap(Untolerated));
                p.PumpReceive();
                if (p.deferredDatagrams.Count > maxDepth) maxDepth = p.deferredDatagrams.Count;
                if (p.deferredQueueBytes > maxBytes) maxBytes = p.deferredQueueBytes;
                deferredTotal += p.pumpDeferred;
            }
            Check(deferredTotal > 0, "the measured window really did park bulk work (not vacuous)");
            Console.WriteLine("V01_C06 maxDepth={0} maxBytes={1} deferredTotal={2} overflow={3} bytesCap={4}",
                maxDepth, maxBytes, deferredTotal, p.pumpOverflow, DeferredQueueByteCapacity);
            Check(maxDepth <= MaxDatagramsPerFrame,
                "the backlog never exceeds the shared per-call budget (measured max " + maxDepth + ")");
            Check(maxDepth < DeferredQueueCapacity,
                "the 1024-datagram cap is unreachable from the receive path (measured max " + maxDepth + ")");
            Check(maxBytes < DeferredQueueByteCapacity,
                "the byte cap is unreachable from the receive path (measured max bytes " + maxBytes + ")");
            Same(0, p.pumpOverflow, "the overflow branch never fires through the receive path");
            Same(0, p.untoleratedDrops,
                "so the receive-backlog escalation cannot be what escalates");
        }

        // ------------------------------------------------------------------ C07
        // 可达的升级触发点：广播闸（`BroadcastPacket` 的 foreach 里对"活着却发不出"的对端调
        // `NoteUntoleratedDrop(..., "broadcast-gate")`）。31/32 阈值、去重、单 peer close、
        // 枚举不被破坏、别的 peer 照样收包，以及客户端/主机两条清退分支都在这里过。
        private static void C07()
        {
            BoundaryScene s = Scene();
            EtgMultiplayerPlugin p = s.Plugin;
            PeerHandle gated = ConnectingPeer(s, 76561198000000003UL, 3, 9);
            EtgMultiplayerPlugin.Peer record = p.peers[gated];
            long sendsBefore = s.Fake.SendCalls;

            for (int i = 0; i < 31; i++) p.BroadcastPacket(Cheap(Untolerated));
            Same(31, p.untoleratedDrops, "31 broadcast-gate drops are counted");
            Check(!record.transportRecoveryPending, "31 drops do not escalate");
            Same(0, p.untoleratedDropEscalations, "no escalation below the threshold");
            Same(31, (long)record.untoleratedDrops, "the drops are attributed to the gated peer");
            Check(p.broadcastPeerSkips >= 31, "the skipped peer is counted as a broadcast skip");
            Check(s.Fake.SendCalls > sendsBefore, "the sendable peer still receives the broadcasts");
            Check(p.peers.ContainsKey(s.Peer), "the sendable peer survives the broadcasts");

            p.BroadcastPacket(Cheap(Untolerated));
            Same(32, p.untoleratedDrops, "the 32nd drop is counted");
            Check(record.transportRecoveryPending, "the 32nd drop escalates the peer");
            Same(1, p.untoleratedDropEscalations, "exactly one escalation");
            Same(0, (long)record.untoleratedDrops, "the per-peer counter is reset on escalation");
            Same(1, p.pendingTransportRecovery.Count, "one peer is queued for recovery");
            Check(p.pendingTransportRecovery.ContainsKey(gated), "the queued handle is the gated peer");

            // 客户端分支：摘表 + 丢弃该 peer 的连接工作 + 把会话标成需要恢复。
            long closesBefore = s.Fake.CloseConnectionCalls;
            p.IsClient = true;
            p.sinceLastRx = 0f;
            p.ProcessTransportRecovery();
            Same(0, p.pendingTransportRecovery.Count, "the recovery queue is consumed");
            Same(1, p.discardCalls, "the client discards the departed peer's work once");
            Same(1, (long)p.steamLobby.SessionFailureReports, "the lobby is told about the session failure");
            Check(p.steamLobby.LastSessionFailure == "reliable-overflow",
                "the failure reason is the transport one: " + p.steamLobby.LastSessionFailure);
            Check(!p.peers.ContainsKey(gated), "the departed peer leaves the peer table");
            Check(p.peers.ContainsKey(s.Peer), "the sendable peer is untouched by the recovery");
            Same(closesBefore + 1, s.Fake.CloseConnectionCalls, "exactly one transport close for one peer");
            Check(p.link == EtgMultiplayerPlugin.LinkState.Connecting, "the client link goes back to Connecting");
            Check(p.linkError.Length == 0, "the recovery clears the link error");

            // 主机分支：座位保不住时必须走 DropConnection，而不是静默摘表。
            BoundaryScene h = Scene();
            EtgMultiplayerPlugin q = h.Plugin;
            PeerHandle hostGated = ConnectingPeer(h, 76561198000000004UL, 4, 11);
            q.stubHoldSeat = false;
            for (int i = 0; i < 32; i++) q.BroadcastPacket(Cheap(Untolerated));
            Check(q.peers[hostGated].transportRecoveryPending, "the host peer escalates too");
            q.ProcessTransportRecovery();
            Same(1, q.tryHoldSeatCalls, "the host tries to hold the lobby seat");
            Same(1, q.dropConnectionCalls, "a refused seat drops the connection");
            Check(q.lastDropReason == "reliable-overflow", "the drop reason is the transport one");
            Same(0, q.discardCalls, "the host branch does not discard client work");
        }

        // ------------------------------------------------------------------ C08
        // checked close 失败必须进入明确故障：既不假报"恢复成功"，也不能继续交包。
        private static void C08()
        {
            BoundaryScene s = Scene();
            EtgMultiplayerPlugin p = s.Plugin;
            PeerHandle gated = ConnectingPeer(s, 76561198000000005UL, 5, 13);
            for (int i = 0; i < 32; i++) p.BroadcastPacket(Cheap(Untolerated));
            Check(p.peers[gated].transportRecoveryPending, "the peer escalates before the close");
            s.Fake.FailExport = "EgmNet_CloseConnectionChecked";
            s.Fake.FailExportCode = 2;               // 通用失败（不是归属失配那种可解释的"
            p.IsClient = true;
            p.ProcessTransportRecovery();
            Check(s.Transport.HasFatalError, "a failed checked close puts the adapter into a fatal state");
            Check(s.Transport.BridgeErrors >= 1, "the native failure is counted, not swallowed");
            Check(s.Transport.LastError != null && s.Transport.LastError.Length > 0,
                "the adapter keeps a description of the failure");
            Check(s.Transport.State == TransportState.Failed, "the adapter stays Failed");
            Same(0, p.pendingTransportRecovery.Count, "the recovery queue is still consumed");
            Check(!p.peers.ContainsKey(gated), "the peer mapping is gone (no silent success path)");
            long delivered = p.handled.Count;
            Push(s, Cheap(Untolerated));
            p.PumpReceive();
            Same(delivered, p.handled.Count, "a failed transport delivers nothing afterwards");
        }

        // ------------------------------------------------------------------ C09
        // 恢复之后：新 handle 必须能开一份新基线并按 Applied 退休；旧 handle / 错 floor 的
        // 回执不能结算新 transfer（身份与 floor 全程对账）。Goop **安装**半程由 S3-01 覆盖。
        private static void C09()
        {
            BoundaryScene s = Scene();
            EtgMultiplayerPlugin p = s.Plugin;
            PeerHandle gated = ConnectingPeer(s, 76561198000000006UL, 6, 15);
            for (int i = 0; i < 32; i++) p.BroadcastPacket(Cheap(Untolerated));
            p.IsClient = true;
            p.ProcessTransportRecovery();
            Check(!p.peers.ContainsKey(gated), "the old peer is gone before the new one arrives");

            string error = "";
            PeerHandle fresh;
            Check(s.Transport.BeginConnect(76561198000000002UL, 17, 1, 2, out fresh, out error),
                "the adapter accepts a new connection attempt: " + error);
            s.Fake.MakeConnected(s.Fake.LastConnection());
            s.Transport.PumpEvents();
            SteamPeerEvent ev;
            while (s.Transport.TryDequeueEvent(out ev)) { }
            Check(!fresh.Equals(gated), "the fresh connection is a different handle");
            Check(fresh.IsValid, "the fresh connection has a valid handle");
            Check(p.PeerSendable(fresh), "the fresh connection is sendable once Connected is pumped");
            EtgMultiplayerPlugin.Peer freshRecord = new EtgMultiplayerPlugin.Peer();
            freshRecord.assignedSlot = 7;
            freshRecord.handle = fresh;
            freshRecord.participantId = 7;
            p.peers[fresh] = freshRecord;
            p.authorizedPeers.Add(fresh);

            BaselineTransferTracker tracker = p.BaselineTransfers();
            Check(tracker != null, "the tracker is available");
            Check(tracker.TryOpen(fresh, 1, 5u, 1, Chunks(2), 0.0), "a fresh baseline opens on the new handle");
            Same(1, tracker.ActiveCount, "one active transfer");
            // 两个快照数据报都要被 SDK 收下，记录才进入 `Finished`（已发完、未确认）；只有这个状态
            // 才允许被 Applied 结算 —— 否则 `NoteApplied` 会因为"还没发完"直接拒绝，身份与 floor
            // 的对账根本测不到。
            tracker.NoteAccepted(1, 0.0);
            tracker.NoteAccepted(1, 0.0);
            Check(tracker.IsUnconfirmed(1), "the whole snapshot is accepted and awaiting the receipt");
            Check(!tracker.NoteApplied(gated, 1, 5u, 1), "the retired handle cannot retire the new transfer");
            Check(!tracker.NoteApplied(fresh, 1, 5u, 9), "a wrong floor cannot retire it");
            Check(tracker.NoteApplied(fresh, 1, 5u, 1), "the new handle's Applied retires it");
            Same(0, tracker.ActiveCount, "no transfer is left behind");

            // 新 handle 上的包必须能进泵；撤销授权后必须再被挡住。
            Push(s, Cheap(Untolerated));
            long before = p.handled.Count;
            p.PumpReceive();
            Same(before + 1, p.handled.Count, "the recovered session delivers traffic again");
            Check(p.handledFrom[p.handledFrom.Count - 1].Equals(fresh),
                "the delivered datagram is attributed to the new handle");
            p.authorizedPeers.Remove(fresh);
            Push(s, Cheap(Untolerated));
            long after = p.handled.Count;
            p.PumpReceive();
            Same(after, p.handled.Count, "traffic from the retired handle is refused at the gate");
            Same(0, p.receiveFatal, "no fatal read in the identity reconciliation");
            Same(0, s.Transport.BridgeErrors, "the identity reconciliation needs no native error");
        }

        // ------------------------------------------------------------------ C10

        // 往延迟队列塞一条（同步字节账），模拟"前几帧留下的积压"。只有 C10 用。
        private static void SeedBacklog(EtgMultiplayerPlugin p, BoundaryScene s, byte[] data)
        {
            p.deferredDatagrams.Enqueue(data);
            p.deferredSources.Enqueue(s.Peer);
            p.deferredReceivedTicks.Enqueue(p.profileClock.ElapsedTicks);
            p.deferredQueueBytes += data.Length;
        }

        // 接收积压溢出分支（`pumpOverflow` + `receive-backlog-overflow` 记账）的**可达性证明**。
        // C06 已实测活动路径上队列深度到不了上限；这里给更强的结论——即使**人为**把队列顶到上限
        // 以上，该分支也到不了：`attempts` 是排空段与原生读段**共享**的每帧预算
        // （`MaxDatagramsPerFrame=200`），队列一深，排空段自己就用满它 ⇒ 原生读段整段被跳过
        // （`packetsIn`/`ReceiveMessagesReceived` 都不增长），判溢出的代码位置根本不会执行。
        // 值得记进台账的副作用：积压深时本帧**完全不读网卡**，只能靠后续帧以每帧 200 条排空；
        // Steam 侧可靠流靠流控反压，不可靠流则由 SDK 自己丢——那部分丢失不会被本产品的
        // `untoleratedDrops` 看见（V04 的观察项，不在 V01 修）。
        private static void C10()
        {
            BoundaryScene s = Scene();
            EtgMultiplayerPlugin p = s.Plugin;
            p.stubSpinMs = 0.0;
            for (int i = 0; i < 1300; i++) SeedBacklog(p, s, Packet(1200, Untolerated, 0x00));
            Push(s, Cheap(Untolerated));            // 线上真交来的包：本帧不会被读到
            long readsBefore = s.Transport.ReceiveMessagesReceived;
            p.PumpReceive();
            Console.WriteLine("V01_C10 drained={0} queue={1} bytes={2} packetsIn={3} wireRead={4} staged={5} overflow={6} hardStop={7} fatal={8} drops={9}",
                p.deferredDrainedPackets, p.deferredDatagrams.Count, p.deferredQueueBytes, p.packetsIn,
                s.Transport.ReceiveMessagesReceived - readsBefore, s.Transport.StagedCount,
                p.pumpOverflow, p.pumpHardStop, p.receiveFatal, p.untoleratedDrops);
            Same(1300L - MaxDatagramsPerFrame, (long)p.deferredDatagrams.Count,
                "one pump drains at most the shared per-frame budget");
            Same(0L, s.Transport.ReceiveMessagesReceived - readsBefore, "the whole native read phase is skipped");
            Same(0L, p.packetsIn, "so no wire datagram is even read");
            Same(0L, p.pumpOverflow, "the overflow guard cannot fire even with a backlog over the cap");
            Same(0L, p.untoleratedDrops, "and the receive path never books an untolerated drop");
            // 积压不是永久停滞：继续以每帧 200 条排空，队列见底后线上包会被读到并交付。
            int pumps = 0;
            while (p.deferredDatagrams.Count > 0 && pumps < 12) { pumps++; p.PumpReceive(); }
            Same(0, p.deferredDatagrams.Count, "the backlog drains within a bounded number of frames");
            Check(pumps <= 7, "the drain is bounded by the per-call budget (took " + pumps + " pumps)");
            Check(p.handled.Count > 0, "the wire datagram is delivered once the backlog clears");
            Same(0L, p.pumpOverflow, "even after recovery the overflow guard never fires");
        }

        // ------------------------------------------------------------------ 入口

        internal static int Run(string[] args)
        {
            bool full = true;
            for (int i = 0; i < args.Length; i++) if (args[i] == "--smoke") full = false;
            Console.WriteLine("V01 mode={0}", full ? "full" : "smoke");
            C01();
            C02();
            C03();
            C04();
            C05();
            if (full) C06();
            C07();
            C08();
            C09();
            C10();
            Console.WriteLine("V01 checks={0} failures={1}", checks, failures);
            return failures == 0 ? 0 : 1;
        }
        }
    }

    // `-main:` 需要命名空间级类型；真正的入口在插件类的嵌套套件里（那里才能按名用场景工厂）。
    internal static class V01RecoveryEntry
    {
        private static int Main(string[] args)
        {
            return EtgMultiplayerPlugin.V01RecoveryMain.Run(args);
        }
    }
}
