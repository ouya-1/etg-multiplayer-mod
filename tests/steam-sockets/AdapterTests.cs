using System;
using System.Collections.Generic;

namespace EtgMultiplayer.SteamSocketsTests
{
    /// <summary>
    /// `SteamSocketsTransport`（产品 adapter）的离线用例。跑在 DTO 级假 bridge 上，所以
    /// lane/flags 怎么进 native 结构、谁释放消息、截断怎么回报、句柄复用怎么防，全部是可断言的。
    ///
    /// 诚实边界：这里没有 Steam、没有网络、没有 relay，native 侧也不是真的 32 位句柄复用
    /// （由假件脚本化）。真 bridge 的语义由 `-Mode Native` 覆盖，真实双账号路由由游戏侧验证。
    /// 因此本模式的 exit 0 **不等于**"迁移已验证"，只等于"adapter 对 DTO 契约的遵守已验证"。
    /// </summary>
    internal static class AdapterTests
    {
        // ---------------------------------------------------------------- 用例清单

        internal static List<TestCase> All()
        {
            List<TestCase> cases = new List<TestCase>();
            cases.Add(new TestCase("A01", "plan-5.2",
                "wiring guards, backend identity, delivery flags and the lane policy", CaseA01));
            cases.Add(new TestCase("A02", "plan-5.3",
                "BeginListen owns exactly one poll group and one listener", CaseA02));
            cases.Add(new TestCase("A03", "plan-5.3",
                "BeginConnect forwards identity, virtual port and lanes without faking a connection", CaseA03));
            cases.Add(new TestCase("A04", "plan-5.3",
                "pumped events advance the aggregate state and are never reported twice", CaseA04));
            cases.Add(new TestCase("A05", "plan-13.1",
                "an inbound request is reported first and accepted only on demand", CaseA05));
            cases.Add(new TestCase("A06", "plan-4.3",
                "events from other listeners, stale contexts or unknown types are ignored", CaseA06));
            cases.Add(new TestCase("A07", "plan-9",
                "terminal states report their end reason once and release the peer", CaseA07));
            cases.Add(new TestCase("A08", "plan-5.2",
                "a send carries the mapped lane, the mapped flags and a private copy of the bytes", CaseA08));
            cases.Add(new TestCase("A09", "plan-5.2",
                "invalid sends are classified as invalid packets and never reach native", CaseA09));
            cases.Add(new TestCase("A10", "plan-9",
                "one native batch is staged and handed out one packet per call", CaseA10));
            cases.Add(new TestCase("A11", "plan-9",
                "truncated and empty messages are consumed but never delivered", CaseA11));
            cases.Add(new TestCase("A12", "plan-4.3",
                "receive without a poll group, ownership mismatches and native failures are explicit", CaseA12));
            cases.Add(new TestCase("A13", "plan-5.4",
                "CloseAll and Dispose release every native object exactly once", CaseA13));
            cases.Add(new TestCase("A14", "plan-5.4",
                "a disposed or finished transport refuses work instead of touching native", CaseA14));
            cases.Add(new TestCase("A15", "plan-4.3",
                "the managed event queue is bounded and drops the oldest events", CaseA15));
            cases.Add(new TestCase("A16", "plan-5.4",
                "peer handle ids are process unique and never reused", CaseA16));
            cases.Add(new TestCase("A17", "plan-4.3",
                "stats carry the bridge counters and survive a counter read failure", CaseA17));
            cases.Add(new TestCase("A18", "plan-6.3",
                "the duplicate-connection lookup reports live peers by steam id and frees them on close", CaseA18));
            cases.Add(new TestCase("A19", "plan-7.2",
                "an early inbound callback is claimed from the live object, not from the snapshot", CaseA19));
            cases.Add(new TestCase("A20", "plan-7.2",
                "contradictory or vanished handles never create a record", CaseA20));
            cases.Add(new TestCase("A21", "plan-7.2",
                "a stale snapshot is reconciled against the live object before it is acted on", CaseA21));
            cases.Add(new TestCase("A22", "plan-8.3",
                "the native batch never exceeds the caller's receive budget", CaseA22));
            cases.Add(new TestCase("A23", "plan-8.3",
                "a prefetched batch is read once and handed out one packet per call", CaseA23));
            cases.Add(new TestCase("A24", "plan-8.5",
                "message timestamps come from the sdk usec clock, anchored once", CaseA24));
            cases.Add(new TestCase("A67", "transport-bandwidth",
                "SDK accepted sends count inner opcode, offset and envelope bytes exactly once", CaseA67));
            cases.Add(new TestCase("A68", "transport-bandwidth",
                "staging counts once before delivery and survives owner expiry without recounting", CaseA68));
            cases.Add(new TestCase("A69", "transport-bandwidth",
                "bounded cached diagnostics retain malformed and omitted totals", CaseA69));
            cases.Add(new TestCase("A70", "transport-bandwidth",
                "all byte opcodes and malformed envelopes conserve totals without gating transport", CaseA70));
            cases.Add(new TestCase("A71", "transport-bandwidth",
                "transport lifetime and snapshot values cannot leak into a new instance", CaseA71));
            cases.Add(new TestCase("A72", "transport-bandwidth",
                "reordered duplicate and namespace traffic is counted while invalid native slots are excluded", CaseA72));
            cases.Add(new TestCase("A73", "batch-2-ownership",
                "connected fallback is low-frequency while pending and event-driven transitions stay timely", CaseA73));
            cases.Add(new TestCase("A74", "batch-2-receive",
                "a 32-slot burst drains identically to 8 slots with one quarter of the bridge reads", CaseA74));
            cases.Add(new TestCase("A75", "batch-2-queued-ownership",
                "expired ownership retires staged and deferred receipts before the fallback deadline", CaseA75));
            cases.Add(new TestCase("A76", "batch-2-queued-ownership",
                "old receipts share one query while adjacent fresh traffic needs none", CaseA76));
            return cases;
        }

        private static byte[] TrafficPacket(byte opcode, int length)
        {
            byte[] bytes = new byte[length];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), bytes, 4);
            bytes[4] = opcode;
            bytes[7] = WireProtocol.Revision;
            return bytes;
        }

        // Reflection permits the same executable assertions to run against the frozen pre-feature adapter.
        private static object Traffic(SteamSocketsTransport transport, int bucket)
        {
            var method = typeof(SteamSocketsTransport).GetMethod("GetMessageTraffic",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.True(method != null, "product GetMessageTraffic is missing");
            return method.Invoke(transport, new object[] { bucket });
        }

        private static long TrafficValue(SteamSocketsTransport transport, int bucket, string field)
        {
            object value = Traffic(transport, bucket);
            return (long)value.GetType().GetField(field).GetValue(value);
        }

        private static string TrafficLine(SteamSocketsTransport transport)
        {
            var method = typeof(SteamSocketsTransport).GetMethod("MessageTrafficDiagnostics",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.True(method != null, "product MessageTrafficDiagnostics is missing");
            return (string)method.Invoke(transport, null);
        }

        private static void TrafficConserved(SteamSocketsTransport transport)
        {
            long tx = 0, rx = 0, tm = 0, rm = 0;
            for (int i = 0; i < 257; i++)
            {
                tx += TrafficValue(transport, i, "BytesSent");
                rx += TrafficValue(transport, i, "BytesReceived");
                tm += TrafficValue(transport, i, "MessagesSent");
                rm += TrafficValue(transport, i, "MessagesReceived");
            }
            Assert.Equal(transport.BytesSent, tx, "sent bytes partition");
            Assert.Equal(transport.BytesReceived, rx, "staged bytes partition");
            Assert.Equal(transport.MessagesSent, tm, "sent messages partition");
            Assert.Equal(transport.MessagesReceived, rm, "staged messages partition");
        }

        private static void CaseA67()
        {
            FakeBridge fake = new FakeBridge();
            Admitted a = Admit(fake, new ManualClock());
            using (SteamSocketsTransport transport = a.Transport)
            {
                byte[] inner = TrafficPacket(0x10, 16);
                byte[] envelope = EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, 1, 2, Guid.NewGuid(), 3);
                byte[] padded = new byte[envelope.Length + 9];
                Array.Copy(envelope, 0, padded, 5, envelope.Length);
                TransportSendPolicy policy = Policy(ChannelId.State, DeliveryKind.UnreliableNoDelay);
                Assert.Equal(SendResult.Sent, transport.TrySend(a.Peer, policy, padded, 5, envelope.Length), "offset send");
                Assert.Equal((long)envelope.Length, TrafficValue(transport, 0x10, "BytesSent"), "inner owns full datagram");
                Assert.Equal((long)WireProtocol.EnvelopeSize, TrafficValue(transport, 0x10, "EnvelopeBytesSent"), "header subset");
                Assert.Equal(0L, TrafficValue(transport, 0x0F, "BytesSent"), "no outer double count");
                foreach (FakeBridge.SendOutcome outcome in new[] { FakeBridge.SendOutcome.LimitExceeded,
                    FakeBridge.SendOutcome.Ignored, FakeBridge.SendOutcome.NoConnection, FakeBridge.SendOutcome.InvalidParam,
                    FakeBridge.SendOutcome.FailedReleased, FakeBridge.SendOutcome.ZeroResult })
                {
                    fake.Script_Send = outcome;
                    Assert.True(transport.TrySend(a.Peer, policy, inner, 0, inner.Length) != SendResult.Sent, "scripted send failure");
                }
                Assert.Equal(SendResult.InvalidPacket, transport.TrySend(a.Peer, policy, padded, int.MaxValue, 10), "bad range");
                Assert.Equal(1L, TrafficValue(transport, 0x10, "MessagesSent"), "failures do not count");
                fake.Script_Send = FakeBridge.SendOutcome.Queued;
                Assert.Equal(SendResult.Sent, transport.TrySend(a.Peer, policy, inner, 0, inner.Length), "retry");
                Array.Clear(padded, 0, padded.Length);
                Assert.Equal((long)(envelope.Length + inner.Length), TrafficValue(transport, 0x10, "BytesSent"), "buffer reuse");
                TrafficConserved(transport);
            }
        }

        private static void CaseA68()
        {
            FakeBridge fake = new FakeBridge();
            Admitted a = Admit(fake, new ManualClock());
            using (SteamSocketsTransport transport = a.Transport)
            {
                byte[] first = EnvelopeCodec.Write(TrafficPacket(0x10, 16), WireProtocol.ScopeFloor, 1, 2, Guid.NewGuid(), 3);
                byte[] second = TrafficPacket(0x35, 24);
                fake.PushMessage(a.PollGroup, a.Conn.Handle, first, 0, 0);
                fake.PushMessage(a.PollGroup, a.Conn.Handle, second, 0, 0);
                fake.PushMessage(a.PollGroup, a.Conn.Handle, new byte[WireProtocol.DatagramBudget + 1], 0, 0);
                ReceivedPacket packet;
                Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "first delivered");
                Assert.Equal((long)second.Length, TrafficValue(transport, 0x35, "BytesReceived"), "staged before delivery");
                Assert.Equal((long)WireProtocol.EnvelopeSize, TrafficValue(transport, 0x10, "EnvelopeBytesReceived"), "received header");
                Assert.Equal(1L, transport.MessagesDelivered, "not yet delivered second");
                Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "second delivered");
                Assert.Equal(1L, TrafficValue(transport, 0x35, "MessagesReceived"), "drain not recounted");
                fake.PushMessage(a.PollGroup, a.Conn.Handle, first, 0, 0);
                fake.PushMessage(a.PollGroup, a.Conn.Handle, second, 0, 0);
                Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "second batch");
                transport.Close(a.Peer, DisconnectReason.LocalClose);
                Assert.True(transport.Receive(out packet) != ReceiveResult.Packet, "stale staged packet not delivered");
                Assert.Equal(2L, TrafficValue(transport, 0x35, "MessagesReceived"), "closed owner staging remains lifetime traffic");
                Assert.Equal(4L, transport.MessagesReceived, "truncated excluded, duplicates are real traffic");
                TrafficConserved(transport);
            }
        }

        private static void CaseA69()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            Admitted a = Admit(fake, clock);
            using (SteamSocketsTransport transport = a.Transport)
            {
                TransportSendPolicy policy = Policy(ChannelId.State, DeliveryKind.UnreliableNoDelay);
                for (byte i = 1; i <= 10; i++)
                    Assert.Equal(SendResult.Sent, transport.TrySend(a.Peer, policy, TrafficPacket(i, 8), 0, 8), "small send");
                Assert.Equal(SendResult.Sent, transport.TrySend(a.Peer, policy, new byte[1], 0, 1), "malformed counted not blocked");
                string line = TrafficLine(transport);
                Assert.True(line.Contains("MsgPlayerState@01=0/8"), "friendly name");
                Assert.True(line.Contains("malformed=0/1") && line.Contains("other=0/32"), "visible remainder");
                Assert.True(line.Length <= 1024, "bounded text");
                int calls = fake.MessageCountersCalls;
                for (int i = 0; i < 1000; i++) Assert.True(object.ReferenceEquals(line, TrafficLine(transport)), "cached no reformat");
                Assert.Equal(calls, fake.MessageCountersCalls, "no SDK diagnostic polling per message");
                byte[] circle = TrafficPacket(0xEE, 100);
                byte[] unknown = TrafficPacket(0xFF, 101);
                Assert.Equal(SendResult.Sent, transport.TrySend(a.Peer, policy, circle, 0, circle.Length), "known opcode counted");
                Assert.Equal(SendResult.Sent, transport.TrySend(a.Peer, policy, unknown, 0, unknown.Length), "unknown opcode counted");
                Assert.True(object.ReferenceEquals(line, TrafficLine(transport)), "at most one summary per second");
                clock.Advance(1.01);
                line = TrafficLine(transport);
                Assert.True(line.Contains("MsgChallengeCircle@EE=0/100,"), "registered opcode keeps its policy label");
                Assert.True(line.Contains("MsgUnknown@FF=0/101,"), "unknown opcode visible");
                typeof(ManualClock).GetProperty("Seconds").GetSetMethod(true).Invoke(clock, new object[] { double.NaN });
                Assert.True(object.ReferenceEquals(line, TrafficLine(transport)), "invalid clock keeps cache");
                typeof(ManualClock).GetProperty("Seconds").GetSetMethod(true).Invoke(clock, new object[] { -10.0 });
                Assert.True(TrafficLine(transport).Contains("other="), "clock reset produces valid sample");
                TrafficConserved(transport);
            }
        }

        private static void CaseA70()
        {
            FakeBridge fake = new FakeBridge();
            Admitted a = Admit(fake, new ManualClock());
            using (SteamSocketsTransport transport = a.Transport)
            {
                TransportSendPolicy policy = Policy(ChannelId.Event, DeliveryKind.ReliableNoNagle);
                for (int i = 0; i < 256; i++)
                {
                    byte[] bytes = TrafficPacket((byte)i, 8);
                    Assert.Equal(SendResult.Sent, transport.TrySend(a.Peer, policy, bytes, 0, bytes.Length), "all opcodes do not change admission");
                    Assert.Equal(i == WireProtocol.MsgWorldEnvelope ? 0L : 8L,
                        TrafficValue(transport, i, "BytesSent"), "opcode partition " + i);
                    TransportOpcodePolicy row;
                    if (EtgMultiplayerTransportPolicy.TryGet((byte)i, out row))
                        Assert.True(!string.IsNullOrEmpty(row.Name) && row.Name.Length <= 48,
                            "empty or oversized policy label for opcode " + i);
                }
                byte[] good = EnvelopeCodec.Write(TrafficPacket(0x10, 8), WireProtocol.ScopeFloor, 1, 2, Guid.NewGuid(), 3);
                foreach (int index in new[] { 0, WireProtocol.OffsetInnerLength, WireProtocol.OffsetReserved,
                    WireProtocol.OffsetScope, WireProtocol.EnvelopeSize })
                {
                    byte[] bad = (byte[])good.Clone();
                    bad[index] = 255;
                    fake.PushMessage(a.PollGroup, a.Conn.Handle, bad, 0, 0);
                }
                byte[] nested = (byte[])good.Clone();
                nested[WireProtocol.EnvelopeSize + 4] = WireProtocol.MsgWorldEnvelope;
                fake.PushMessage(a.PollGroup, a.Conn.Handle, nested, 0, 0);
                ReceivedPacket packet;
                for (int i = 0; i < 6; i++) Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "malformed not auth-gated by accounting");
                Assert.Equal(6L, TrafficValue(transport, 256, "MessagesReceived"), "malformed shapes");
                Assert.Equal(8L, TrafficValue(transport, 256, "BytesSent"), "short outer envelope");
                // A second send makes this the only 16-byte opcode and the first displayed bucket.
                byte[] pickup = TrafficPacket(0x1E, 8);
                Assert.Equal(SendResult.Sent, transport.TrySend(a.Peer, policy, pickup, 0, pickup.Length), "pickup sent");
                Assert.True(TrafficLine(transport).StartsWith("ConsumablePickupVfxWire.Message@1E=0/16,", StringComparison.Ordinal),
                    "qualified pickup label and byte count");
                TrafficConserved(transport);
            }
        }

        private static void CaseA71()
        {
            FakeBridge fake = new FakeBridge();
            Admitted a = Admit(fake, new ManualClock());
            using (SteamSocketsTransport transport = a.Transport)
            {
                byte[] data = TrafficPacket(0x01, 8);
                transport.TrySend(a.Peer, Policy(ChannelId.State, DeliveryKind.UnreliableNoDelay), data, 0, 8);
                object snapshot = Traffic(transport, 1);
                snapshot.GetType().GetField("BytesSent").SetValue(snapshot, 999L);
                Assert.Equal(8L, TrafficValue(transport, 1, "BytesSent"), "snapshot is a copy");
                transport.CloseAll(DisconnectReason.LocalClose);
                Assert.Equal(8L, TrafficValue(transport, 1, "BytesSent"), "same lifetime after close");
            }
            using (SteamSocketsTransport next = New(new FakeBridge(), new ManualClock()))
            {
                Assert.Equal(0L, TrafficValue(next, 1, "BytesSent"), "new context lifetime starts zero");
                TrafficConserved(next);
            }
        }

        private static void CaseA72()
        {
            FakeBridge fake = new FakeBridge();
            Admitted a = Admit(fake, new ManualClock());
            using (SteamSocketsTransport transport = a.Transport)
            {
                long bytes = 0;
                uint[] ticks = { uint.MaxValue, 0, uint.MaxValue, 0 };
                for (int i = 0; i < ticks.Length; i++)
                {
                    byte[] inner = TrafficPacket(0x10, 16);
                    Array.Copy(BitConverter.GetBytes(ticks[i]), 0, inner, 8, 4);
                    byte[] envelope = EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, (ushort)(1 + i / 2),
                        (uint)(2 + i / 2), Guid.NewGuid(), 3);
                    fake.PushMessage(a.PollGroup, a.Conn.Handle, envelope, 0, 0);
                    bytes += envelope.Length;
                }
                fake.PushMessage(a.PollGroup, a.Conn.Handle, TrafficPacket(0x35, 8), 999, 0);
                fake.PushMessage(a.PollGroup, 999999, TrafficPacket(0x35, 8), 0, 0);
                ReceivedPacket packet;
                for (int i = 0; i < ticks.Length; i++) Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "real receipt");
                Assert.Equal(ReceiveResult.Empty, transport.Receive(out packet), "invalid slot exception");
                Assert.Equal(bytes, TrafficValue(transport, 0x10, "BytesReceived"), "no dedupe or namespace reset in traffic");
                Assert.Equal(0L, TrafficValue(transport, 0x35, "BytesReceived"), "invalid slots excluded");
                TrafficConserved(transport);
            }
        }

        // ---------------------------------------------------------------- 基座

        private static SteamSocketsTransport New(FakeBridge fake, ManualClock clock)
        {
            return new SteamSocketsTransport(fake.Exports, FakeBridge.Token, delegate { return clock.Seconds; });
        }

        private static TransportSendPolicy Policy(ChannelId channel, DeliveryKind delivery)
        {
            TransportSendPolicy policy = new TransportSendPolicy();
            policy.Channel = channel;
            policy.Delivery = delivery;
            return policy;
        }

        // 收下一条件连接所需的全部把手（用例要拿原生句柄与 poll group 做脚本化输入）。
        private struct Admitted
        {
            public SteamSocketsTransport Transport;
            public FakeBridge.Conn Conn;
            public PeerHandle Peer;
            public uint Listener;
            public uint PollGroup;
        }

        private static Admitted Admit(FakeBridge fake, ManualClock clock)
        {
            Admitted admitted = new Admitted();
            SteamSocketsTransport transport = New(fake, clock);
            string error = "";
            if (!transport.BeginListen(17, 1, out error))
                throw new Exception("begin listen failed: " + error);
            uint listener = fake.LastListener();
            FakeBridge.Conn conn = fake.OfferIncoming(listener, FixtureEnvironment.Host);
            transport.PumpEvents();
            SteamPeerEvent ev;
            if (!transport.TryDequeueEvent(out ev) || ev.Kind != SteamPeerEventKind.IncomingConnection)
                throw new Exception("the inbound notification was not reported as an incoming request");
            if (!transport.TryAcceptIncoming(ev.Peer, out error))
                throw new Exception("accept failed: " + error);
            fake.MakeConnected(conn);
            transport.PumpEvents();
            if (!transport.TryDequeueEvent(out ev) || ev.Kind != SteamPeerEventKind.Connected)
                throw new Exception("the accepted peer never reported Connected");
            admitted.Transport = transport;
            admitted.Conn = conn;
            admitted.Peer = ev.Peer;
            admitted.Listener = listener;
            admitted.PollGroup = fake.LastPollGroup();
            return admitted;
        }

        private static PeerHandle Dial(FakeBridge fake, ManualClock clock, SteamSocketsTransport transport,
            ulong steamId, long operation, long attempt)
        {
            PeerHandle peer;
            string error = "";
            if (!transport.BeginConnect(steamId, 17, operation, attempt, out peer, out error))
                throw new Exception("begin connect failed: " + error);
            fake.MakeConnected(fake.LastConnection());
            transport.PumpEvents();
            SteamPeerEvent ev;
            if (!transport.TryDequeueEvent(out ev) || ev.Kind != SteamPeerEventKind.Connected)
                throw new Exception("the outbound attempt never reported Connected");
            return ev.Peer;
        }

        // ---------------------------------------------------------------- 用例

        private static void CaseA01()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();

            Assert.Throws<ArgumentNullException>(
                delegate { new SteamSocketsTransport(null, FakeBridge.Token, delegate { return 0.0; }); },
                "a transport without exports must be rejected");
            Assert.Throws<ArgumentNullException>(
                delegate { new SteamSocketsTransport(fake.Exports, FakeBridge.Token, null); },
                "a transport without a clock must be rejected");
            try
            {
                new SteamSocketsTransport(fake.Exports, 0, delegate { return 0.0; });
                Assert.True(false, "a zero context token must be rejected");
            }
            catch (ArgumentException error)
            {
                Assert.True(error.GetType() == typeof(ArgumentException),
                    "the zero-token guard must not be the null-argument guard: " + error.GetType().Name);
            }

            SteamSocketsTransport transport = New(fake, clock);
            Assert.Equal(SteamBackendKind.Sockets, transport.Backend, "backend kind");
            Assert.Equal(WireProtocol.DatagramBudget, transport.MaxDatagramBytes,
                "the datagram budget must come from the shared wire protocol");
            Assert.Equal(TransportState.Closed, transport.State, "initial state");
            Assert.Equal("", transport.LastError, "initial last error");
            Assert.Equal(0L, transport.SendsAttempted, "counters must start empty");
            Assert.Equal(0, fake.UnsupportedCalls, "constructing the adapter must not call native");

            Assert.Equal(0, SteamSocketsSendFlags.For(DeliveryKind.Unreliable), "unreliable flags");
            Assert.Equal(5, SteamSocketsSendFlags.For(DeliveryKind.UnreliableNoDelay), "unreliable no-delay flags");
            Assert.Equal(8, SteamSocketsSendFlags.For(DeliveryKind.Reliable), "reliable flags");
            Assert.Equal(9, SteamSocketsSendFlags.For(DeliveryKind.ReliableNoNagle), "reliable no-nagle flags");
            Assert.Throws<ArgumentOutOfRangeException>(
                delegate { SteamSocketsSendFlags.For((DeliveryKind)77); },
                "an unknown delivery kind must not be mapped silently");

            int[] priorities = new int[4];
            ushort[] weights = new ushort[4];
            Assert.Equal(4, EtgMultiplayerTransportPolicy.FillLanes(priorities, weights),
                "the policy must describe exactly four lanes");
            Assert.Equal(0, priorities[0] + priorities[1] + priorities[2] + priorities[3],
                "lanes must start from a common priority");
            Assert.Equal((ushort)4, weights[0], "state lane weight");
            Assert.Equal((ushort)8, weights[1], "control lane weight");
            Assert.Equal((ushort)4, weights[2], "event lane weight");
            Assert.Equal((ushort)1, weights[3], "bulk lane weight");
            Assert.Throws<ArgumentNullException>(
                delegate { EtgMultiplayerTransportPolicy.FillLanes(null, weights); },
                "null lane arrays must be rejected");
            Assert.Throws<ArgumentException>(
                delegate { EtgMultiplayerTransportPolicy.FillLanes(new int[3], new ushort[3]); },
                "short lane arrays must be rejected rather than truncated");
        }

        private static void CaseA02()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);

            string error = "";
            Assert.True(transport.BeginListen(17, 5, out error), "begin listen failed: " + error);
            Assert.Equal(1, fake.CreatePollGroupCalls, "listen must create exactly one poll group");
            Assert.Equal(1, fake.ListenCalls, "listen call count");
            Assert.Equal(17, fake.LastVirtualPort, "virtual port");
            Assert.True(fake.LastListenerTag != 0UL, "the listener tag must be non-zero");
            Assert.Equal(1, fake.ListenerCount, "native listener count");
            Assert.Equal(TransportState.Listening, transport.State, "state after listen");
            Assert.Equal(1, transport.GetStats().Listening, "stats listening");
            Assert.Equal(0, transport.GetStats().Connections, "stats connections");
            Assert.True(fake.LastPollGroup() != 0, "the poll group must exist right after listen");

            error = "";
            Assert.True(!transport.BeginListen(18, 6, out error), "a second listener must be refused");
            Assert.True(error.IndexOf("already open") >= 0, "second listen error text: " + error);
            Assert.Equal(1, fake.ListenCalls, "a refused listen must not reach native");
            Assert.Equal(1, fake.CreatePollGroupCalls, "a refused listen must not build a second poll group");

            transport.CloseAll(DisconnectReason.LocalClose);
            Assert.Equal(1, fake.CloseListenCalls, "close listen call count");
            Assert.True(!fake.HasListener(fake.LastListener()), "the native listener must be closed");
            Assert.Equal(0, transport.GetStats().Listening, "stats listening after close");

            error = "";
            Assert.True(transport.BeginListen(19, 7, out error), "re-listen failed: " + error);
            Assert.Equal(2, fake.ListenCalls, "re-listen must reach native");
            Assert.Equal(2, fake.CreatePollGroupCalls, "re-listen must build a new poll group");
            Assert.Equal(TransportState.Listening, transport.State, "state after re-listen");
            Assert.Equal(0L, transport.BridgeErrors, "a clean lifecycle must not log bridge errors");
            Assert.Equal(0, fake.UnsupportedCalls, "the adapter must not call exports outside §5.3");
        }

        private static void CaseA03()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);

            PeerHandle peer;
            string error = "";
            Assert.True(transport.BeginConnect(FixtureEnvironment.ClientA, 17, 41, 3, out peer, out error),
                "begin connect failed: " + error);
            Assert.True(peer.IsValid, "a successful attempt must yield a peer handle");
            Assert.True(peer.endpoint == null, "a Steam peer must not fake an IP endpoint");
            Assert.Equal(FixtureEnvironment.ClientA, fake.LastRemoteSteamId, "remote steam id");
            Assert.Equal(17, fake.LastVirtualPort, "virtual port");
            Assert.True(fake.LastConnectionTag > 0UL && fake.LastConnectionTag != 41UL,
                "the connection tag must be the transport's own attempt tag, not the operation id");
            Assert.Equal(4, fake.LastLaneCount, "lane count");
            Assert.Equal(0, fake.LastPriorities[0] + fake.LastPriorities[1] + fake.LastPriorities[2] + fake.LastPriorities[3],
                "lane priorities");
            Assert.Equal((ushort)8, fake.LastWeights[1], "control lane weight");
            Assert.True(fake.LastPollGroupInLanes > 0 && fake.HasPollGroup((uint)fake.LastPollGroupInLanes),
                "connect must carry a live poll group");
            Assert.True(!transport.IsPeerConnected(peer), "a fresh attempt must not be connected");
            Assert.Equal(TransportState.Connecting, transport.State, "state while connecting");
            Assert.Equal(0, transport.GetStats().Connections, "stats connections while connecting");
            Assert.Equal(0, transport.GetStats().IncomingPending, "an outbound attempt is not an inbound request");

            PeerHandle none;
            error = "";
            Assert.True(!transport.BeginConnect(0, 17, 42, 4, out none, out error),
                "a connect attempt without a SteamID must fail");
            Assert.True(error.IndexOf("SteamID") >= 0, "zero steam id error text: " + error);
            Assert.True(!none.IsValid, "a failed attempt must not hand out a peer handle");
            Assert.Equal(1, fake.ConnectCalls, "a rejected attempt must not reach native");

            fake.FailExport = "EgmNet_ConnectP2P";
            error = "";
            Assert.True(!transport.BeginConnect(FixtureEnvironment.ClientA, 17, 43, 5, out none, out error),
                "a native connect failure must be reported");
            Assert.Equal(1L, transport.BridgeErrors, "bridge error count");
            Assert.True(transport.LastError.IndexOf("ConnectP2P") >= 0, "last error: " + transport.LastError);
            Assert.True(!none.IsValid, "a failed native connect must not hand out a peer handle");
            Assert.Equal(2, fake.ConnectCalls, "native connect attempt count");
            Assert.Equal(0, transport.GetStats().Connections, "a failed attempt is not a connection");
        }

        private static void CaseA04()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);

            PeerHandle peer;
            string error = "";
            Assert.True(transport.BeginConnect(FixtureEnvironment.ClientA, 17, 77, 2, out peer, out error),
                "begin connect failed: " + error);
            FakeBridge.Conn conn = fake.LastConnection();
            // R03（细则 §4.1）：连接 token 由 native 分配（`EgmNet_AllocateConnectionToken`），
            // adapter 不再用 contextToken 或自增计数器冒充连接 token。
            ulong token = fake.LastAllocatedToken;
            fake.MakeConnected(conn);
            clock.Advance(1.5);
            transport.PumpEvents();

            Assert.Equal(1L, transport.EventsPumped, "pumped events");
            Assert.Equal(1500L, transport.GetStats().LastCallbackPumpMs,
                "the pump timestamp must come from the injected clock");
            // R01：计划原来的批量调用传的是**零初始化**的槽位数组，真 bridge 在写任何一条之前就回 -10。
            // 最小修复改成"每次调用一个槽位、调用前声明 structSize"（A25/A26 钉住那道闸）；
            // 批量形式（细则 §1.2，IntPtr + 32 槽连续缓冲）落地时，这里连同假件的委托签名一起改成 32。
            Assert.Equal(1, fake.MaxEventsSeen, "the pump must offer exactly one event slot per native call");
            Assert.Equal(2, fake.DrainCalls, "one delivering call plus one empty call per pump");

            SteamPeerEvent ev;
            Assert.True(transport.TryDequeueEvent(out ev), "missing the connected event");
            Assert.Equal(SteamPeerEventKind.Connected, ev.Kind, "event kind");
            Assert.Equal(peer, ev.Peer, "event peer");
            Assert.Equal(token, ev.ConnectionToken, "connection token");
            Assert.True(token != FakeBridge.Token,
                "the connection token must be minted by native, not borrowed from the context token");
            Assert.Equal(FixtureEnvironment.ClientA, ev.RemoteSteamId, "remote steam id");
            Assert.Equal(77L, ev.OperationGeneration, "operation generation");
            Assert.Equal(2L, ev.AttemptGeneration, "attempt generation");
            Assert.True(transport.IsPeerConnected(peer), "the peer must be connected after the event");
            Assert.Equal(TransportState.Connected, transport.State,
                "the aggregate state must follow the events that were pumped");
            Assert.Equal(1, transport.GetStats().Connections, "stats connections");

            fake.MakeConnected(conn);
            transport.PumpEvents();
            Assert.True(!transport.TryDequeueEvent(out ev), "a repeated Connected notification must not be reported again");
            Assert.Equal(1, transport.GetStats().Connections, "a duplicate notification must not change the count");
            Assert.Equal(0, transport.GetStats().EventsDropped, "one event must not overflow the queue");
            Assert.Equal(2L, transport.EventsPumped, "both notifications must have been pumped");
        }

        private static void CaseA05()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);

            string error = "";
            Assert.True(transport.BeginListen(17, 1, out error), "begin listen failed: " + error);
            FakeBridge.Conn inbound = fake.OfferIncoming(fake.LastListener(), FixtureEnvironment.Host);
            transport.PumpEvents();

            SteamPeerEvent ev;
            Assert.True(transport.TryDequeueEvent(out ev), "missing the inbound event");
            Assert.Equal(SteamPeerEventKind.IncomingConnection, ev.Kind, "inbound event kind");
            Assert.Equal(FixtureEnvironment.Host, ev.RemoteSteamId,
                "the inbound event must carry the roster steam id");
            Assert.True(ev.Peer.IsValid, "an inbound request must get a peer handle");
            Assert.Equal(1, transport.GetStats().IncomingPending, "pending inbound requests");
            Assert.True(!transport.IsPeerConnected(ev.Peer), "an unaccepted request must not be connected");
            Assert.Equal(SendResult.NotConnected,
                transport.TrySend(ev.Peer, Policy(ChannelId.Control, DeliveryKind.Reliable), new byte[8], 0, 8),
                "sending before accept");
            Assert.Equal(0, fake.SendCalls, "sending before accept must not reach native");

            Assert.True(transport.TryAcceptIncoming(ev.Peer, out error), "accept failed: " + error);
            Assert.Equal(1, fake.AcceptCalls, "accept call count");
            Assert.Equal(inbound.Handle, fake.LastAcceptConnection, "accept must target the inbound connection");
            Assert.True(inbound.Accepted, "accept never reached the connection");
            Assert.Equal(4, fake.LastLaneCount, "accept must configure lanes");
            Assert.Equal((ushort)8, fake.LastWeights[1], "accept control lane weight");
            Assert.True(fake.LastPollGroupInLanes > 0, "accept must name a poll group");
            Assert.True(!transport.IsPeerConnected(ev.Peer), "accept must not synthesize a connection");
            Assert.Equal(0, transport.GetStats().IncomingPending, "pending after accept");

            error = "";
            Assert.True(!transport.TryAcceptIncoming(ev.Peer, out error), "a second accept must be refused");
            Assert.True(error.IndexOf("already accepted") >= 0, "second accept error text: " + error);

            fake.MakeConnected(inbound);
            transport.PumpEvents();
            Assert.True(transport.TryDequeueEvent(out ev), "missing the connected event for the accepted peer");
            Assert.Equal(SteamPeerEventKind.Connected, ev.Kind, "connected event kind");
            Assert.True(transport.IsPeerConnected(ev.Peer), "the accepted peer must become connected");
            Assert.Equal(0, fake.CloseConnectionCalls, "nothing must have been closed yet");
        }

        private static void CaseA06()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);

            string error = "";
            Assert.True(transport.BeginListen(17, 1, out error), "begin listen failed: " + error);
            uint listener = fake.LastListener();

            // 别的 listener 上的句柄：运行时里根本不存在 ⇒ 认领路径只记 contradicted（细则 §4.3：
            // "stale" 留给代次/context 不符，句柄本身不成立归"矛盾"）。
            fake.QueueState(4242, Net.None, Net.Connecting, 0, FixtureEnvironment.Host, listener + 100, 0, "");
            transport.PumpEvents();
            Assert.Equal(1L, transport.EventsContradicted, "a handle on another listener must be contradicted");
            Assert.Equal(0L, transport.EventsStale, "a wrong listener is not a generation problem");
            SteamPeerEvent ev;
            Assert.True(!transport.TryDequeueEvent(out ev), "an event from another listener must not be delivered");
            Assert.Equal(0, transport.GetStats().IncomingPending, "a foreign listener event must not create a record");

            // 陈旧 token（上一个 context 的回调）：必须丢掉，且不能触碰记录表。
            fake.EventToken = FakeBridge.Token + 7UL;
            fake.QueueState(4243, Net.None, Net.Connecting, 0, FixtureEnvironment.Host, listener, 0, "");
            transport.PumpEvents();
            Assert.Equal(1L, transport.EventsStale, "an event from a stale context must be counted stale");
            Assert.True(!transport.TryDequeueEvent(out ev), "an event from a stale context must not be delivered");
            Assert.Equal(0, transport.GetStats().IncomingPending, "a stale event must not create a record");
            fake.EventToken = FakeBridge.Token;

            // 自己 listener 上的入站请求：运行时里真实存在这条连接，必须被采纳（计划 §7.2：认领要
            // 看当前对象，所以夹具这里必须真造出连接，光排队一条回调不再够）。
            FakeBridge.Conn adopted = fake.OfferIncoming(listener, FixtureEnvironment.Host);
            int queriesBefore = fake.GetConnectionInfoCalls;
            transport.PumpEvents();
            Assert.Equal(1L, transport.EventsStale, "an unknown handle on our listener must be adopted, not dropped");
            Assert.Equal(1L, transport.EventsReconciled, "claiming an inbound connection must be counted as reconciled");
            // 认领查一次；本轮末尾的对账不再重复查同一条（泵序号把它挡掉）。
            Assert.Equal(queriesBefore + 1, fake.GetConnectionInfoCalls, "the live object must have been queried once");
            Assert.True(transport.TryDequeueEvent(out ev), "the adopted inbound event is missing");
            Assert.Equal(SteamPeerEventKind.IncomingConnection, ev.Kind, "adopted event kind");
            Assert.Equal(FixtureEnvironment.Host, ev.RemoteSteamId, "the steam id must come from the live object");
            Assert.True(ev.Peer.IsValid, "the adopted record must carry a process-level peer handle");
            Assert.True(fake.Find(adopted.Handle) != null, "the adopted record must map a handle the runtime knows");

            // 未知事件类型：既不上报也不计数，更不能占队列（后续事件类型不是本 adapter 的事）。
            fake.QueueRawEvent(99, 4245, Net.None, Net.Connecting);
            long stale = transport.EventsStale;
            long dropped = transport.EventsDropped;
            transport.PumpEvents();
            Assert.Equal(stale, transport.EventsStale, "an unknown event type must be ignored silently");
            Assert.Equal(dropped, transport.EventsDropped, "an unknown event type must not fill the queue");
            Assert.True(!transport.TryDequeueEvent(out ev), "an unknown event type must not produce an event");
        }

        private static void CaseA07()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);

            // 本地判定失败（超时）：必须报 Failed 并带上结束原因。
            PeerHandle peer;
            string error = "";
            Assert.True(transport.BeginConnect(FixtureEnvironment.ClientA, 17, 5, 1, out peer, out error),
                "begin connect failed: " + error);
            FakeBridge.Conn conn = fake.LastConnection();
            fake.MakeProblem(conn, 5003, "timeout");
            transport.PumpEvents();

            SteamPeerEvent ev;
            Assert.True(transport.TryDequeueEvent(out ev), "missing the failure event");
            Assert.Equal(SteamPeerEventKind.Failed, ev.Kind, "failure kind");
            Assert.Equal(5003, ev.EndReason, "failure end reason");
            Assert.Equal("timeout", ev.EndDebug, "failure end debug");
            Assert.True(!transport.IsPeerConnected(peer), "a failed peer must not be connected");
            Assert.Equal(0, transport.GetStats().Connections, "a failed peer must not count as a connection");

            // 原生句柄会被 SDK 复用：已释放的记录绝不能因为复用而复活。
            fake.QueueState(conn.Handle, Net.ProblemDetectedLocally, Net.Connected, 0, FixtureEnvironment.ClientA, 0, 0, "");
            transport.PumpEvents();
            Assert.True(!transport.TryDequeueEvent(out ev), "a released peer was resurrected by handle reuse");
            Assert.Equal(1L, transport.EventsContradicted, "handle reuse after release must be counted contradicted");

            // 对端关闭：Disconnected，同样只报一次。
            PeerHandle peer2 = Dial(fake, clock, transport, FixtureEnvironment.Host, 6, 1);
            FakeBridge.Conn conn2 = fake.LastConnection();
            fake.MakeClosedByPeer(conn2, 1000, "bye");
            transport.PumpEvents();
            Assert.True(transport.TryDequeueEvent(out ev), "missing the disconnected event");
            Assert.Equal(SteamPeerEventKind.Disconnected, ev.Kind, "disconnect kind");
            Assert.Equal(1000, ev.EndReason, "disconnect end reason");
            Assert.Equal("bye", ev.EndDebug, "disconnect end debug");
            Assert.True(!transport.IsPeerConnected(peer2), "a disconnected peer must not stay connected");
            fake.QueueState(conn2.Handle, Net.ClosedByPeer, Net.ClosedByPeer, 0, FixtureEnvironment.Host, 0, 0, "");
            transport.PumpEvents();
            Assert.True(!transport.TryDequeueEvent(out ev), "a terminal event must not be reported twice");

            // 本地关闭：必须真发 CloseConnection，且**不**给自己回一个事件。
            PeerHandle peer3 = Dial(fake, clock, transport, FixtureEnvironment.ClientA, 7, 2);
            FakeBridge.Conn conn3 = fake.LastConnection();
            transport.Close(peer3, DisconnectReason.ProtocolError);
            Assert.Equal(1, conn3.CloseCalls, "a local close must reach native");
            Assert.Equal(1001, conn3.EndReason, "a protocol error must use the app protocol-error range");
            Assert.Equal(0, conn3.LastLinger, "linger must be off: these connections have no fake IP");
            Assert.True(!transport.TryDequeueEvent(out ev), "a local close must not be reported back as an event");
            Assert.True(!transport.IsPeerConnected(peer3), "a locally closed peer must not stay connected");
            Assert.Equal(0, transport.GetStats().Connections, "every peer has ended, so no connection may remain");
        }

        private static void CaseA08()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            PeerHandle peer = Dial(fake, clock, transport, FixtureEnvironment.ClientA, 8, 1);

            ChannelId[] channels = new ChannelId[] { ChannelId.State, ChannelId.Control, ChannelId.Event, ChannelId.Bulk };
            int[] lanes = new int[] { 0, 1, 2, 3 };
            byte[] payload = FakeBridge.Payload(48, 7);
            for (int i = 0; i < channels.Length; ++i)
            {
                Assert.Equal(SendResult.Sent,
                    transport.TrySend(peer, Policy(channels[i], DeliveryKind.ReliableNoNagle), payload, 0, payload.Length),
                    "send on " + channels[i]);
                FakeBridge.Sent sent = fake.SentAt(fake.SentCount - 1);
                Assert.Equal(lanes[i], sent.Lane, "native lane for " + channels[i]);
                Assert.Equal(9, sent.Flags, "native flags for " + channels[i]);
                Assert.Equal(payload.Length, sent.Data.Length, "native byte count for " + channels[i]);
                Assert.Equal(payload[0], sent.Data[0], "native first byte for " + channels[i]);
                Assert.Equal(payload[payload.Length - 1], sent.Data[sent.Data.Length - 1],
                    "native last byte for " + channels[i]);
                Assert.True(sent.Tag != 0L, "every send needs its own tag");
            }
            Assert.Equal(4L, transport.SendsSent, "queued send count");
            Assert.Equal(4L * payload.Length, transport.BytesSent, "bytes queued");
            Assert.Equal(4L, transport.MessagesSent, "messages queued");

            // 切片：native 只该看到 [offset, offset+count)，而不是整个数组。
            byte[] big = FakeBridge.Payload(64, 9);
            Assert.Equal(SendResult.Sent,
                transport.TrySend(peer, Policy(ChannelId.Bulk, DeliveryKind.Unreliable), big, 7, 5),
                "slice send");
            FakeBridge.Sent slice = fake.SentAt(fake.SentCount - 1);
            Assert.Equal(5, slice.Data.Length, "slice length");
            Assert.Equal(big[7], slice.Data[0], "slice first byte");
            Assert.Equal(big[11], slice.Data[4], "slice last byte");
            Assert.Equal(0, slice.Flags, "unreliable flags");

            // 第二次发送必须自成一条（不复用上一次的缓冲/条目）。
            byte[] other = FakeBridge.Payload(16, 3);
            Assert.Equal(SendResult.Sent,
                transport.TrySend(peer, Policy(ChannelId.Event, DeliveryKind.Reliable), other, 0, other.Length),
                "second send");
            Assert.Equal(other[0], fake.SentAt(fake.SentCount - 1).Data[0], "second send payload");
            Assert.Equal(payload[0], fake.SentAt(0).Data[0], "the first send must keep its own bytes");

            // 请求形状：一次一条、用运行时分配器、entries 指针与容量必须给全，删除策略归 bridge。
            Assert.Equal(1, fake.LastEntryCount, "one entry per call");
            Assert.Equal(1, fake.LastEntriesCapacity, "entries capacity");
            Assert.True(!fake.LastEntriesPointerNull, "the result entries pointer must be supplied");
            Assert.Equal(0, fake.LastAllocateMode, "allocateMode 0 lets the runtime allocate and own the message");
            Assert.Equal(0, fake.LastDeleteFailedMessages,
                "deleteFailedMessages must stay 0: the bridge owns releases so the ledger stays readable");
            Assert.Equal(6L, transport.SendsAttempted, "attempted sends");
            Assert.Equal(0L, transport.SendsInvalidPackets, "invalid sends");
            Assert.Equal(0L, transport.OwnershipMismatches, "a clean queued send must not report an ownership mismatch");
            Assert.Equal(0L, transport.BridgeErrors, "native errors");
        }

        private static void CaseA09()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            PeerHandle peer = Dial(fake, clock, transport, FixtureEnvironment.ClientA, 9, 1);

            byte[] packet = new byte[16];
            Assert.Equal(SendResult.InvalidPacket,
                transport.TrySend(peer, Policy(ChannelId.Control, DeliveryKind.Reliable), null, 0, 4),
                "a null buffer");
            Assert.Equal(SendResult.InvalidPacket,
                transport.TrySend(peer, Policy(ChannelId.Control, DeliveryKind.Reliable), packet, -1, 4),
                "a negative offset");
            Assert.Equal(SendResult.InvalidPacket,
                transport.TrySend(peer, Policy(ChannelId.Control, DeliveryKind.Reliable), packet, 0, -1),
                "a negative count");
            Assert.Equal(SendResult.InvalidPacket,
                transport.TrySend(peer, Policy(ChannelId.Control, DeliveryKind.Reliable), packet, 17, 0),
                "an offset past the end");
            Assert.Equal(SendResult.InvalidPacket,
                transport.TrySend(peer, Policy(ChannelId.Control, DeliveryKind.Reliable), packet, 8, 9),
                "a count past the end");
            byte[] tooBig = new byte[transport.MaxDatagramBytes + 1];
            Assert.Equal(SendResult.InvalidPacket,
                transport.TrySend(peer, Policy(ChannelId.Bulk, DeliveryKind.Unreliable), tooBig, 0, tooBig.Length),
                "a packet over the datagram budget");
            Assert.Equal(SendResult.InvalidPacket,
                transport.TrySend(peer, Policy(ChannelId.Control, (DeliveryKind)77), packet, 0, 4),
                "an unknown delivery kind");
            Assert.Equal(7L, transport.SendsInvalidPackets, "invalid send count");
            Assert.Equal(7L, transport.SendsAttempted, "attempted send count");
            Assert.Equal(0, fake.SendCalls, "an invalid packet must not reach native");

            byte[] exact = new byte[transport.MaxDatagramBytes];
            Assert.Equal(SendResult.Sent,
                transport.TrySend(peer, Policy(ChannelId.Bulk, DeliveryKind.Unreliable), exact, 0, exact.Length),
                "a packet of exactly the budget must be sent");
            Assert.Equal(1, fake.SendCalls, "the boundary send must reach native");
            Assert.Equal(7L, transport.SendsInvalidPackets, "the boundary send must not be counted invalid");

            Assert.Equal(SendResult.NotConnected,
                transport.TrySend(default(PeerHandle), Policy(ChannelId.Control, DeliveryKind.Reliable), packet, 0, 4),
                "a default peer handle");
            PeerHandle foreign = new PeerHandle();
            foreign.id = 987654;
            Assert.Equal(SendResult.NotConnected,
                transport.TrySend(foreign, Policy(ChannelId.Control, DeliveryKind.Reliable), packet, 0, 4),
                "an unknown peer handle");
            Assert.Equal(2L, transport.SendsNotConnected, "not-connected send count");
            Assert.Equal(7L, transport.SendsInvalidPackets, "a not-connected send is not an invalid packet");
            Assert.Equal(1, fake.SendCalls, "a not-connected send must not reach native");
            Assert.Equal(0L, transport.SendsFailed, "no native send failure happened");
        }

        private static void CaseA10()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            Admitted admitted = Admit(fake, clock);
            SteamSocketsTransport transport = admitted.Transport;

            for (int i = 0; i < 3; ++i)
                fake.PushMessage(admitted.PollGroup, admitted.Conn.Handle, FakeBridge.Payload(40, (byte)(i + 1)), 2, 8);
            clock.Advance(2.25);

            ReceivedPacket packet;
            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "first receive");
            Assert.Equal(40, packet.count, "packet byte count");
            Assert.Equal(FakeBridge.Payload(40, 1)[0], packet.buffer[packet.offset], "first packet payload");
            Assert.Equal(admitted.Peer, packet.peer, "the packet peer must come from the poll group connection");
            Assert.True(packet.sender == null, "a Steam packet must not fake an IP sender");
            Assert.True(!packet.synthetic, "the synthetic flag must stay false");
            Assert.Equal(2.25, packet.receivedAt, "receivedAt must come from the injected clock");
            Assert.Equal(0, packet.offset, "packet offset");
            Assert.Equal(40, packet.Length, "packet length property");

            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "second receive");
            Assert.Equal(FakeBridge.Payload(40, 2)[0], packet.buffer[packet.offset], "second packet payload");
            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "third receive");
            Assert.Equal(FakeBridge.Payload(40, 3)[0], packet.buffer[packet.offset], "third packet payload");
            Assert.Equal(ReceiveResult.Empty, transport.Receive(out packet), "a drained transport must report Empty");
            Assert.True(packet == null, "Empty must not hand out a packet");

            Assert.Equal(3L, transport.MessagesReceived, "messages received");
            Assert.Equal(120L, transport.BytesReceived, "bytes received");
            Assert.Equal(3L, transport.ReceiveMessagesReceived, "native slots consumed");
            Assert.Equal(0L, transport.ReceiveRefused, "refusals");
            Assert.Equal(2, fake.ReceiveCalls, "one batch call for the three messages, then one empty call");
            Assert.Equal(32, fake.LastSlotCount, "the adapter must offer its full slot count");
            Assert.Equal(0L, transport.OwnershipMismatches, "the release ledger must balance");
        }

        private static void CaseA11()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            Admitted admitted = Admit(fake, clock);
            SteamSocketsTransport transport = admitted.Transport;

            // bridge 报 truncated：消息已被消费，但绝不能交付。
            fake.Script_TruncateNext = true;
            fake.PushMessage(admitted.PollGroup, admitted.Conn.Handle, FakeBridge.Payload(40, 2), 0, 0);
            ReceivedPacket packet;
            Assert.Equal(ReceiveResult.Rejected, transport.Receive(out packet),
                "a truncated message must be consumed and reported as Rejected");
            Assert.True(packet == null, "a truncated message must not be delivered");
            Assert.Equal(1L, transport.ReceiveTruncated, "truncated count");

            // 超过槽位容量的消息：bridge 会把 truncated 置 1，同样不交付。
            byte[] oversized = FakeBridge.Payload(transport.MaxDatagramBytes + 300, 3);
            fake.PushMessage(admitted.PollGroup, admitted.Conn.Handle, oversized, 0, 0);
            Assert.Equal(ReceiveResult.Rejected, transport.Receive(out packet),
                "an oversized message must be consumed and reported as Rejected");
            Assert.Equal(2L, transport.ReceiveTruncated, "truncated count after an oversized message");

            // 零长消息：消费掉了但没有包可交 —— 这是 Rejected，不是 Empty。
            fake.PushMessage(admitted.PollGroup, admitted.Conn.Handle, new byte[0], 0, 0);
            Assert.Equal(ReceiveResult.Rejected, transport.Receive(out packet),
                "a zero-length message must still count as a consumption");
            Assert.Equal(2L, transport.ReceiveTruncated, "a zero-length message is not a truncation");
            Assert.Equal(ReceiveResult.Empty, transport.Receive(out packet), "the queue must be drained afterwards");

            Assert.Equal(3L, transport.ReceiveMessagesReceived, "native slots consumed");
            Assert.Equal(0L, transport.BytesReceived, "truncated and empty messages must not count as bytes");
            Assert.Equal(0L, transport.MessagesReceived, "truncated and empty messages must not count as messages");
            // R08（细则 §9.2）：这三条都是"native 已经消费掉、但不合格所以不交付"的槽位。
            // 它们照样花掉了物理读取额度，所以必须计入拒收——不能表现得像"这一帧没包"。
            Assert.Equal(3L, transport.ReceiveRefused, "every consumed but unusable slot counts as refused");
        }

        private static void CaseA12()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();

            // 还没 listen/connect：没有 poll group，这不是"这一帧没包"，而是 adapter 不能继续。
            SteamSocketsTransport fresh = New(fake, clock);
            ReceivedPacket packet;
            Assert.Equal(ReceiveResult.Fatal, fresh.Receive(out packet), "receive before listen");
            Assert.True(packet == null, "a fatal receive must not hand out a packet");
            Assert.Equal(1L, fresh.ReceiveRefused, "refusal count");
            Assert.Equal(0, fake.ReceiveCalls, "receive before listen must not reach native");
            fresh.Dispose();
            Assert.Equal(ReceiveResult.Fatal, fresh.Receive(out packet), "receive after dispose");
            Assert.Equal(2L, fresh.ReceiveRefused, "refusal count after dispose");

            // 原生失败：Fatal + 记账 + lastError。
            FakeBridge failing = new FakeBridge();
            ManualClock failingClock = new ManualClock();
            Admitted failingAdmitted = Admit(failing, failingClock);
            SteamSocketsTransport failingTransport = failingAdmitted.Transport;
            failing.FailExport = "EgmNet_ReceiveMessages";
            Assert.Equal(ReceiveResult.Fatal, failingTransport.Receive(out packet),
                "a native receive failure must be fatal");
            Assert.Equal(1L, failingTransport.BridgeErrors, "bridge error count");
            Assert.True(failingTransport.LastError.IndexOf("ReceiveMessages") >= 0,
                "last error: " + failingTransport.LastError);
            failingTransport.Dispose();

            // 释放对账不符（R08 细则 §9.2）：这不是"这一轮少交付一条包"，而是所有权已经被破坏——
            // bridge 与 SDK 对"谁还持有消息"的认知不一致，继续在错误假设上收包只会越走越远。
            // 旧实现只加一个计数然后照常交付（缺陷见证：审查 W08）。
            FakeBridge mismatch = new FakeBridge();
            ManualClock mismatchClock = new ManualClock();
            Admitted mismatchAdmitted = Admit(mismatch, mismatchClock);
            SteamSocketsTransport mismatchTransport = mismatchAdmitted.Transport;
            mismatch.Script_ReceiveOwnershipMismatch = true;
            mismatch.PushMessage(mismatchAdmitted.PollGroup, mismatchAdmitted.Conn.Handle,
                FakeBridge.Payload(16, 4), 0, 0);
            Assert.Equal(ReceiveResult.Fatal, mismatchTransport.Receive(out packet),
                "a released/received ledger mismatch must be a transmission fault");
            Assert.True(packet == null, "a faulted receive must not hand out a packet");
            Assert.Equal(1L, mismatchTransport.OwnershipMismatches, "ownership mismatch count");
            Assert.True(mismatchTransport.HasFatalError, "the fault must be latched");
            int callsAfterFault = mismatch.ReceiveCalls;
            Assert.Equal(ReceiveResult.Fatal, mismatchTransport.Receive(out packet),
                "a faulted transport must keep refusing receives");
            Assert.Equal(callsAfterFault, mismatch.ReceiveCalls, "a faulted transport must not touch native");
            mismatchTransport.Dispose();
        }

        private static void CaseA13()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);

            string error = "";
            Assert.True(transport.BeginListen(17, 1, out error), "begin listen failed: " + error);
            uint listener = fake.LastListener();
            FakeBridge.Conn inbound = fake.OfferIncoming(listener, FixtureEnvironment.Host);
            transport.PumpEvents();
            SteamPeerEvent ev;
            Assert.True(transport.TryDequeueEvent(out ev), "missing the inbound event");
            Assert.True(transport.TryAcceptIncoming(ev.Peer, out error), "accept failed: " + error);
            fake.MakeConnected(inbound);
            transport.PumpEvents();
            Assert.True(transport.TryDequeueEvent(out ev), "missing the inbound connected event");

            PeerHandle outbound = Dial(fake, clock, transport, FixtureEnvironment.ClientA, 2, 1);
            FakeBridge.Conn outboundConn = fake.LastConnection();
            uint pollGroup = fake.LastPollGroup();
            Assert.True(outbound.IsValid, "the outbound peer must be valid");
            Assert.Equal(2, transport.GetStats().Connections, "connections before CloseAll");

            transport.CloseAll(DisconnectReason.LocalClose);
            Assert.Equal(1, fake.CloseListenCalls, "close listen call count");
            Assert.True(!fake.HasListener(listener), "the native listener is still open");
            Assert.Equal(2, fake.CloseConnectionCalls, "close connection call count");
            Assert.Equal(1, inbound.CloseCalls, "the inbound connection must be closed exactly once");
            Assert.Equal(1, outboundConn.CloseCalls, "the outbound connection must be closed exactly once");
            Assert.Equal(1, fake.DestroyPollGroupCalls, "destroy poll group call count");
            Assert.True(!fake.HasPollGroup(pollGroup), "the native poll group is still open");
            Assert.Equal(0, transport.GetStats().Listening, "stats listening after CloseAll");
            Assert.Equal(0, transport.GetStats().Connections, "stats connections after CloseAll");
            Assert.Equal(0, transport.GetStats().IncomingPending, "stats pending after CloseAll");
            // R04（细则 §5.3）：CloseAll 关掉 listener 与全部连接之后，聚合状态必须回到 Closed——
            // 旧实现因为 `started == true` 会永远停在 Connecting，掩盖"什么都没开"这件事。
            Assert.Equal(TransportState.Closed, transport.State,
                "CloseAll must leave the transport Closed instead of a stale Connecting");

            transport.CloseAll(DisconnectReason.LocalClose);
            Assert.Equal(1, fake.CloseListenCalls, "a second CloseAll must be a no-op");
            Assert.Equal(2, fake.CloseConnectionCalls, "a second CloseAll must not re-close connections");
            Assert.Equal(1, fake.DestroyPollGroupCalls, "a second CloseAll must not destroy the poll group twice");

            transport.Dispose();
            Assert.Equal(TransportState.Closed, transport.State, "state after dispose");
            Assert.Equal(1, fake.CloseListenCalls, "dispose must not repeat the listener close");
            Assert.Equal(2, fake.CloseConnectionCalls, "dispose must not repeat the connection closes");
            Assert.Equal(1, fake.DestroyPollGroupCalls, "dispose must not repeat the poll group destroy");
            transport.Dispose();
            Assert.Equal(1, fake.DestroyPollGroupCalls, "a second dispose must be a no-op");
            Assert.Equal(0, fake.UnsupportedCalls, "the adapter must not call exports outside §5.3");
            Assert.Equal(0L, transport.BridgeErrors, "a clean lifecycle must not log bridge errors");
        }

        private static void CaseA14()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            transport.Dispose();

            string error = "";
            Assert.True(!transport.BeginListen(17, 1, out error), "listen after dispose must be refused");
            Assert.True(error.IndexOf("disposed") >= 0, "listen error text: " + error);
            PeerHandle peer;
            error = "";
            Assert.True(!transport.BeginConnect(FixtureEnvironment.ClientA, 17, 2, 1, out peer, out error),
                "connect after dispose must be refused");
            Assert.True(error.IndexOf("disposed") >= 0, "connect error text: " + error);
            Assert.True(!peer.IsValid, "a refused connect must not hand out a peer handle");
            Assert.Equal(0, fake.ListenCalls + fake.ConnectCalls, "a disposed transport must not reach native");

            transport.PumpEvents();
            Assert.Equal(0L, transport.EventsPumped, "pump after dispose");
            SteamPeerEvent ev;
            Assert.True(!transport.TryDequeueEvent(out ev), "events after dispose");
            transport.CloseAll(DisconnectReason.LocalClose);
            Assert.Equal(0, fake.CloseListenCalls + fake.DestroyPollGroupCalls, "CloseAll after dispose");
            transport.Close(default(PeerHandle), DisconnectReason.LocalClose);
            Assert.Equal(0, fake.CloseConnectionCalls, "closing an unknown peer must not reach native");
            ReceivedPacket packet;
            Assert.Equal(ReceiveResult.Fatal, transport.Receive(out packet), "receive after dispose");
            Assert.Equal(0L, transport.EventsDropped, "nothing must have been dropped");

            FakeBridge second = new FakeBridge();
            SteamSocketsTransport live = New(second, clock);
            PeerHandle livePeer;
            error = "";
            Assert.True(live.BeginConnect(FixtureEnvironment.ClientA, 17, 3, 1, out livePeer, out error),
                "begin connect failed: " + error);
            FakeBridge.Conn conn = second.LastConnection();
            second.MakeConnected(conn);
            live.PumpEvents();
            Assert.True(live.TryDequeueEvent(out ev), "missing the connected event");
            live.Close(livePeer, DisconnectReason.LocalClose);
            live.Close(livePeer, DisconnectReason.LocalClose);
            Assert.Equal(1, conn.CloseCalls, "a released peer must not be closed twice");
            Assert.Equal(SendResult.NotConnected,
                live.TrySend(livePeer, Policy(ChannelId.Control, DeliveryKind.Reliable), new byte[4], 0, 4),
                "a closed peer must not accept sends");
            Assert.Equal(0, second.SendCalls, "a send to a closed peer must not reach native");
            Assert.Equal(0, live.GetStats().Connections, "stats connections after close");
        }

        private static void CaseA15()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);

            string error = "";
            Assert.True(transport.BeginListen(17, 1, out error), "begin listen failed: " + error);
            uint listener = fake.LastListener();
            const int offered = 300;
            for (int i = 0; i < offered; ++i)
                fake.OfferIncoming(listener, FixtureEnvironment.Host + (ulong)i);

            transport.PumpEvents();
            Assert.Equal(256L, transport.EventsPumped, "one pump must handle at most 256 events");
            transport.PumpEvents();
            Assert.Equal((long)offered, transport.EventsPumped, "the second pump must drain the rest");
            Assert.Equal((long)offered - 256L, transport.EventsDropped, "the bounded queue must drop the oldest events");
            Assert.Equal(256, transport.GetStats().EventsQueued, "queue depth must stay at the cap");
            Assert.Equal((int)(offered - 256), transport.GetStats().EventsDropped, "stats dropped");

            SteamPeerEvent ev;
            Assert.True(transport.TryDequeueEvent(out ev), "missing the first surviving event");
            Assert.Equal(FixtureEnvironment.Host + 44UL, ev.RemoteSteamId,
                "the oldest events must be dropped, not the newest");
            int delivered = 0;
            while (transport.TryDequeueEvent(out ev)) delivered++;
            Assert.Equal(255, delivered, "remaining events after the first dequeue");
            Assert.True(!transport.TryDequeueEvent(out ev), "the queue must be drained");
        }

        private static void CaseA16()
        {
            FakeBridge fakeA = new FakeBridge();
            FakeBridge fakeB = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport a = New(fakeA, clock);
            SteamSocketsTransport b = New(fakeB, clock);

            PeerHandle firstA;
            PeerHandle firstB;
            string error = "";
            Assert.True(a.BeginConnect(FixtureEnvironment.ClientA, 17, 1, 1, out firstA, out error),
                "a connect failed: " + error);
            Assert.True(b.BeginConnect(FixtureEnvironment.ClientA, 17, 1, 1, out firstB, out error),
                "b connect failed: " + error);
            Assert.True(firstA.IsValid && firstB.IsValid, "both attempts must yield a peer handle");
            Assert.True(firstA.id != firstB.id, "two transports must not hand out the same peer id");
            Assert.True(firstA.endpoint == null && firstB.endpoint == null, "Steam peers must not carry IP endpoints");

            int released = firstA.id;
            a.Close(firstA, DisconnectReason.LocalClose);
            PeerHandle secondA;
            error = "";
            Assert.True(a.BeginConnect(FixtureEnvironment.ClientA, 17, 2, 2, out secondA, out error),
                "a reconnect failed: " + error);
            Assert.True(secondA.id > released, "a released peer id must never be reused");
            Assert.True(secondA.id != firstB.id, "peer ids must be unique across transports");
            Assert.True(PeerHandleAllocator.Next() > 0, "the allocator must never hand out zero");
            Assert.True(PeerHandleAllocator.Peek >= secondA.id, "the allocator must not rewind");
            Assert.True(fakeA.LastConnectionTag > 1UL, "attempt tags must advance across attempts");
            Assert.True(fakeA.LastConnection().UserData == (long)fakeA.LastConnectionTag,
                "the attempt tag must reach native as the connection user data");
        }

        private static void CaseA17()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            Admitted admitted = Admit(fake, clock);
            SteamSocketsTransport transport = admitted.Transport;

            fake.PushMessage(admitted.PollGroup, admitted.Conn.Handle, FakeBridge.Payload(64, 5), 1, 8);
            ReceivedPacket packet;
            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "receive failed");
            Assert.Equal(SendResult.Sent,
                transport.TrySend(admitted.Peer, Policy(ChannelId.Control, DeliveryKind.Reliable),
                    FakeBridge.Payload(32, 6), 0, 32),
                "send failed");

            fake.DoubleFreeDetected = 3;
            fake.LiveBuffers = 2;
            SteamTransportStats stats = transport.GetStats();
            Assert.Equal(SteamBackendKind.Sockets, stats.Backend, "backend");
            // R04（细则 §5.3）：聚合状态的优先级固定在 listener 之前 —— 主机开着 listener 时整体
            // 报 Listening（哪怕挂着一条已连接的客户端），"有连接"由 Connections 单独表达。
            Assert.Equal(TransportState.Listening, stats.State, "state of a listening host");
            Assert.Equal(1, stats.Listening, "listening");
            Assert.Equal(1, stats.Connections, "connections");
            Assert.Equal(0, stats.IncomingPending, "incoming pending");
            Assert.Equal(1L, stats.MessagesSent, "messages sent");
            Assert.Equal(32L, stats.BytesSent, "bytes sent");
            Assert.Equal(1L, stats.MessagesReceived, "messages received");
            Assert.Equal(64L, stats.BytesReceived, "bytes received");
            Assert.Equal(3, stats.DoubleFreeCallbacks, "double free counter must come from the bridge");
            Assert.Equal(2, stats.LiveBuffers, "live buffer counter must come from the bridge");
            Assert.Equal(0, stats.EventsDropped, "events dropped");
            Assert.Equal(1, fake.MessageCountersCalls, "counter read count");

            long bridgeErrors = transport.BridgeErrors;
            fake.FailExport = "EgmNet_GetMessageCounters";
            SteamTransportStats degraded = transport.GetStats();
            Assert.Equal(bridgeErrors + 1L, transport.BridgeErrors, "a counter read failure must be counted");
            Assert.Equal(0, degraded.DoubleFreeCallbacks, "a failed counter read must not fabricate numbers");
            Assert.Equal(0, degraded.LiveBuffers, "a failed counter read must not fabricate numbers");
            Assert.Equal(SteamBackendKind.Sockets, degraded.Backend, "the local fields must survive a counter failure");
            Assert.Equal(1, degraded.Connections, "the local connection count must survive a counter failure");
        }

        // 计划 6.3 第 5 条：同一 SteamID 的重复连接必须能被拒。判定归 adapter 自己（它拥有记录表），
        // 而且 **Connecting 也算占用**——只认 Connected 会让第二个请求在第一个还没连上时挤进来。
        private static void CaseA18()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);

            PeerHandle existing;
            Assert.True(!transport.HasLivePeerForSteamId(0UL, out existing), "a zero steam id is never live");

            string error = "";
            Assert.True(transport.BeginListen(17, 1, out error), "begin listen failed: " + error);

            PeerHandle dialed;
            Assert.True(transport.BeginConnect(FixtureEnvironment.Host, 17, 2, 1, out dialed, out error),
                "begin connect failed: " + error);
            Assert.True(transport.HasLivePeerForSteamId(FixtureEnvironment.Host, out existing),
                "a connecting attempt must count as live");
            Assert.Equal(dialed.id, existing.id, "the lookup must return the connecting peer");
            Assert.True(!transport.HasLivePeerForSteamId(FixtureEnvironment.ClientA, out existing),
                "a different steam id must not be reported live");

            fake.MakeConnected(fake.LastConnection());
            transport.PumpEvents();
            SteamPeerEvent ev;
            Assert.True(transport.TryDequeueEvent(out ev), "the dialed peer never reported Connected");
            Assert.Equal(SteamPeerEventKind.Connected, ev.Kind, "dialed event kind");
            Assert.True(transport.HasLivePeerForSteamId(FixtureEnvironment.Host, out existing),
                "a connected peer must count as live");

            // 关闭后必须立刻释放占用：否则重连会被自己上一次的连接拒掉。
            transport.Close(ev.Peer, DisconnectReason.LocalClose);
            Assert.True(!transport.HasLivePeerForSteamId(FixtureEnvironment.Host, out existing),
                "a closed peer must not stay live");

            // 入站侧同样：未接受的请求算"连接中"，接受并连上后仍然算占用。
            FakeBridge.Conn inbound = fake.OfferIncoming(fake.LastListener(), FixtureEnvironment.ClientA);
            transport.PumpEvents();
            Assert.True(transport.TryDequeueEvent(out ev), "the inbound request was not reported");
            Assert.Equal(SteamPeerEventKind.IncomingConnection, ev.Kind, "inbound event kind");
            Assert.True(transport.HasLivePeerForSteamId(FixtureEnvironment.ClientA, out existing),
                "an unaccepted inbound request must count as live");
            Assert.True(transport.TryAcceptIncoming(ev.Peer, out error), "accept failed: " + error);
            fake.MakeConnected(inbound);
            transport.PumpEvents();
            Assert.True(transport.TryDequeueEvent(out ev), "the accepted peer never reported Connected");
            Assert.Equal(SteamPeerEventKind.Connected, ev.Kind, "accepted event kind");
            Assert.True(transport.HasLivePeerForSteamId(FixtureEnvironment.ClientA, out existing),
                "an accepted, connected peer must count as live");
            Assert.Equal(ev.Peer.id, existing.id, "the lookup must return the accepted peer");
        }

        // 计划 7.2 第 3–5 条：回调里的快照不能当结论。入站连接的第一条通知要用**当前查询**认领，
        // 并且用 listener 标记（= accept 出来的连接 user data）核对句柄确实属于本 listener。
        private static void CaseA19()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);

            string error = "";
            Assert.True(transport.BeginListen(17, 1, out error), "begin listen failed: " + error);
            uint listener = fake.LastListener();

            // 真相：这条入站连接的远端是 Host。队列里那条回调的快照却写着别人的 SteamID（过期快照）。
            FakeBridge.Conn conn = fake.OfferIncomingStale(listener, FixtureEnvironment.Host, FixtureEnvironment.ClientA);
            transport.PumpEvents();

            SteamPeerEvent ev;
            Assert.True(transport.TryDequeueEvent(out ev), "the inbound request was not reported");
            Assert.Equal(SteamPeerEventKind.IncomingConnection, ev.Kind, "inbound event kind");
            Assert.Equal(FixtureEnvironment.Host, ev.RemoteSteamId,
                "the reported steam id must come from the live object, not from the callback snapshot");
            Assert.Equal(1L, transport.EventsReconciled, "the claim must be counted as reconciled");
            Assert.Equal(0L, transport.EventsContradicted, "nothing contradicted the record in this case");
            Assert.Equal(0L, transport.EventsWithoutUserData, "the listener tag was available as evidence");
            Assert.Equal(1L, transport.EventsSnapshotDiverged, "the stale snapshot must be visible as a divergence");
            Assert.Equal(1, transport.GetStats().IncomingPending, "the request must count as pending");

            // accept 之后仍是同一条记录：句柄、身份都不能换。
            Assert.True(transport.TryAcceptIncoming(ev.Peer, out error), "accept failed: " + error);
            FakeBridge.Conn same = fake.Find(conn.Handle);
            Assert.True(same != null, "the connection must still exist natively");
            fake.MakeConnected(conn);
            transport.PumpEvents();
            Assert.True(transport.TryDequeueEvent(out ev), "the accepted peer never reported Connected");
            Assert.Equal(SteamPeerEventKind.Connected, ev.Kind, "connected event kind");
            Assert.Equal(FixtureEnvironment.Host, ev.RemoteSteamId, "the identity must not change on Connected");
        }

        // 计划 7.2 第 5 条 + §6.3 第 1 条：认领入站连接必须先核对当前对象。句柄消失了、或者
        // 句柄属于别的连接（user data 对不上），都绝不建记录 —— 否则会凭空长出一条永远关不掉的连接。
        private static void CaseA20()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);

            string error = "";
            Assert.True(transport.BeginListen(17, 1, out error), "begin listen failed: " + error);
            uint listener = fake.LastListener();
            SteamPeerEvent ev;

            // 1) 运行时里根本没有这个句柄（回调带了它，但它早就没了）。
            fake.QueueState(31337, Net.None, Net.Connecting, 0, FixtureEnvironment.ClientA, listener, 0, "");
            transport.PumpEvents();
            Assert.True(!transport.TryDequeueEvent(out ev), "a vanished handle must not be adopted");
            Assert.Equal(1L, transport.EventsContradicted, "a vanished handle must be counted contradicted");
            Assert.Equal(0, transport.GetStats().IncomingPending, "a vanished handle must not create a record");

            // 2) 句柄在运行时里，但它的 user data 说明它属于别的 listener 的连接。
            FakeBridge.Conn foreign = fake.OfferIncomingWithUserData(listener, FixtureEnvironment.ClientA, 4242L);
            transport.PumpEvents();
            Assert.True(!transport.TryDequeueEvent(out ev), "a foreign user data must not be adopted");
            Assert.Equal(2L, transport.EventsContradicted, "the user data mismatch must be counted contradicted");
            Assert.Equal(0, transport.GetStats().IncomingPending, "a foreign handle must not create a record");

            // 同一个句柄在运行时里仍然存在，所以它只是"没被认领"，不是"被伪造"：
            // 认领规则只看当前对象的 listener + user data，两条都对才能过。
            Assert.True(fake.Find(foreign.Handle) != null, "the fake connection must still exist");

            // 3) 真连接照旧能被认领（证明上面的拒绝不是"什么都拒"）。
            FakeBridge.Conn good = fake.OfferIncoming(listener, FixtureEnvironment.Host);
            transport.PumpEvents();
            Assert.True(transport.TryDequeueEvent(out ev), "a genuine inbound request must still be adopted");
            Assert.Equal(SteamPeerEventKind.IncomingConnection, ev.Kind, "genuine inbound event kind");
            Assert.Equal(FixtureEnvironment.Host, ev.RemoteSteamId, "genuine inbound steam id");
            Assert.Equal(1L, transport.EventsReconciled, "exactly one claim happened");
        }

        // 计划 7.2 第 5 条：记录已存在时，回调与记录矛盾只能靠**当前查询**裁决 ——
        // 查询支持记录就按查询继续（连结束原因/调试文本都用查询的），不支持就整条忽略。
        private static void CaseA21()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            SteamSocketsTransport transport = New(fake, clock);
            const ulong ThirdSteamId = 76561190000000003UL;

            // A) 查询支持记录：事件里的身份是错的，但对象仍属于记录里那个对端 ⇒ 按查询处理。
            // 队列里那条回调必须带**记录的 token**（SDK 保留入队时的 user data），否则会被
            // user-data 闸门当成旧回调挡掉，根本走不到"用查询裁决"这一步。
            PeerHandle peer = Dial(fake, clock, transport, FixtureEnvironment.Host, 8, 1);
            FakeBridge.Conn conn = fake.LastConnection();
            ulong tokenA = fake.LastAllocatedToken;
            fake.SetStateSilently(conn.Handle, Net.ClosedByPeer, 1000, "live");
            fake.QueueState(conn.Handle, Net.None, Net.Connecting, 0, FixtureEnvironment.ClientA, 0, (long)tokenA, "stale");
            long reconciledBefore = transport.EventsReconciled;
            long divergedBefore = transport.EventsSnapshotDiverged;
            transport.PumpEvents();

            SteamPeerEvent ev;
            Assert.True(transport.TryDequeueEvent(out ev), "the reconciled terminal event is missing");
            Assert.Equal(SteamPeerEventKind.Disconnected, ev.Kind, "the kind must come from the live object");
            Assert.Equal(1000, ev.EndReason, "the end reason must come from the live object");
            Assert.Equal("live", ev.EndDebug, "the end debug text must come from the live object");
            Assert.Equal(FixtureEnvironment.Host, ev.RemoteSteamId, "the identity must stay the record's identity");
            Assert.Equal(reconciledBefore + 1L, transport.EventsReconciled, "the reconciliation must be counted");
            Assert.Equal(divergedBefore + 1L, transport.EventsSnapshotDiverged,
                "a snapshot that disagrees with the live object must be counted as a divergence");
            Assert.True(!transport.IsPeerConnected(peer), "the record must be terminal after the query said so");

            // B) The current object, not just the callback, changed owner.
            // Retire the old peer without closing the new owner's raw handle.
            PeerHandle second = Dial(fake, clock, transport, FixtureEnvironment.Host, 9, 1);
            FakeBridge.Conn conn2 = fake.LastConnection();
            ulong tokenB = fake.LastAllocatedToken;
            conn2.SteamId = ThirdSteamId;
            fake.QueueState(conn2.Handle, Net.Connected, Net.ClosedByPeer, 1000, ThirdSteamId, 0, (long)tokenB, "stale");
            long contradictedBefore = transport.EventsContradicted;
            transport.PumpEvents();
            Assert.True(transport.TryDequeueEvent(out ev), "current ownership loss must end the old peer");
            Assert.Equal(SteamPeerEventKind.Failed, ev.Kind, "report a local failure, not the stale terminal");
            Assert.True(ev.Peer.Equals(second), "the failure belongs to the old peer");
            Assert.True(!transport.TryDequeueEvent(out ev), "ownership loss is reported once");
            Assert.Equal(contradictedBefore + 1L, transport.EventsContradicted, "the contradiction must be counted");
            Assert.True(!transport.IsPeerConnected(second), "the old record is no longer sendable");
            Assert.Equal(0, conn2.CloseCalls, "a contradicted event must not close the raw handle");
            Assert.True(fake.Find(conn2.Handle) != null, "the raw handle must still exist after a contradiction");
        }

        // 计划 8.3：一次批量读的上限由调用方（收包泵）按"本帧剩余额度 + staging 空位"给出；
        // adapter 只负责不超过它，并且额度再小也必须能推进。
        private static void CaseA22()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            Admitted admitted = Admit(fake, clock);
            SteamSocketsTransport transport = admitted.Transport;
            ReceivedPacket packet;

            Assert.Equal(32, transport.ReceiveBatchLimit, "the default batch limit is the whole batch");
            Assert.Equal(32, transport.StagingCapacity, "the staging capacity is the batch size");

            transport.SetReceiveBatchLimit(2);
            Assert.Equal(2, transport.ReceiveBatchLimit, "the caller's budget must be honoured");
            for (int i = 0; i < 3; ++i)
                fake.PushMessage(admitted.PollGroup, admitted.Conn.Handle, FakeBridge.Payload(32, (byte)(i + 1)), 0, 0);
            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "receive with a reduced budget");
            Assert.Equal(2, fake.LastSlotCount, "the native batch must not exceed the caller's budget");
            Assert.Equal(1, transport.StagedCount, "the second slot of the batch must be staged");

            // staging 里还有包时不再读 native：额度只管物理读那一步。
            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "the staged packet");
            Assert.Equal(1, fake.ReceiveCalls, "a staged packet must not trigger another native read");

            // R08（细则 §9.4）：0 是**合法**额度，意思是"这一帧不做物理读取"。旧实现把它钳到 1：
            // 调用方明明已经说"预算用光"，adapter 还是偷偷读了一条，于是帧预算可以被绕过。
            transport.SetReceiveBatchLimit(0);
            Assert.Equal(0, transport.ReceiveBatchLimit, "a zero budget must stay zero");
            for (int i = 0; i < 2; ++i)
                fake.PushMessage(admitted.PollGroup, admitted.Conn.Handle, FakeBridge.Payload(32, 9), 0, 0);
            int readsBefore = fake.ReceiveCalls;
            Assert.Equal(ReceiveResult.Empty, transport.Receive(out packet),
                "a zero budget must report Empty instead of reading native");
            Assert.Equal(readsBefore, fake.ReceiveCalls, "a zero budget must not touch native");
            transport.SetReceiveBatchLimit(99);
            Assert.Equal(32, transport.ReceiveBatchLimit, "the hard cap is the batch size");
            Assert.True(transport.ReceiveBatchLimit <= EgmtConstants.EGMT_MAX_RECEIVE_SLOTS, "the managed cap must fit ABI 5");
        }

        private static void CaseA73()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            using (SteamSocketsTransport transport = New(fake, clock))
            {
                Dial(fake, clock, transport, FixtureEnvironment.Host, 1, 1);
                FakeBridge.Conn eventPeer = fake.LastConnection();
                PeerHandle silentPeer = Dial(fake, clock, transport, FixtureEnvironment.ClientA, 2, 1);
                FakeBridge.Conn silent = fake.LastConnection();
                Dial(fake, clock, transport, 76561190000000003UL, 3, 1);
                int before = fake.GetConnectionInfoCalls;
                const int frames = 640;
                for (int frame = 0; frame < frames; frame++)
                {
                    clock.Advance(1d / 128d);
                    transport.PumpEvents();
                }
                int stableQueries = fake.GetConnectionInfoCalls - before;
                Assert.Equal(15, stableQueries, "three connected records queried five times in five seconds");

                PeerHandle pending;
                string error;
                Assert.True(transport.BeginConnect(76561190000000004UL, 17, 4, 1, out pending, out error),
                    "begin pending connection: " + error);
                FakeBridge.Conn pendingConn = fake.LastConnection();
                before = fake.GetConnectionInfoCalls;
                fake.SetStateSilently(pendingConn.Handle, Net.FindingRoute, 0, "");
                transport.PumpEvents();
                fake.SetStateSilently(pendingConn.Handle, Net.Connected, 0, "");
                transport.PumpEvents();
                SteamPeerEvent transition;
                Assert.True(transport.TryDequeueEvent(out transition) && transition.Peer.Equals(pending)
                    && transition.Kind == SteamPeerEventKind.Connected, "connecting peer advances on the next pump without a callback");
                int pendingQueries = fake.GetConnectionInfoCalls - before;
                Assert.Equal(2, pendingQueries, "connecting and finding-route both query on every pump");

                fake.SetStateSilently(eventPeer.Handle, Net.ClosedByPeer, 1000, "callback");
                fake.QueueState(eventPeer.Handle, Net.Connected, Net.ClosedByPeer, 1000,
                    eventPeer.SteamId, eventPeer.ListenSocket, eventPeer.UserData, "callback");
                fake.SetStateSilently(silent.Handle, Net.ClosedByPeer, 1001, "missed callback");
                transport.PumpEvents();
                Assert.True(transport.TryDequeueEvent(out transition) && transition.Kind == SteamPeerEventKind.Disconnected
                    && transition.EndDebug == "callback", "terminal callback bypasses the fallback deadline");
                Assert.True(!transport.TryDequeueEvent(out transition) && transport.IsPeerConnected(silentPeer),
                    "missing callback waits for the periodic fallback");
                clock.Advance(1d);
                transport.PumpEvents();
                Assert.True(transport.TryDequeueEvent(out transition) && transition.Peer.Equals(silentPeer)
                    && transition.Kind == SteamPeerEventKind.Disconnected && transition.EndDebug == "missed callback",
                    "periodic reconciliation still reports a missing terminal callback");
                Console.WriteLine("OWNERSHIP workload={0}frames/3peers steadyQueries={1} pendingQueries={2}", frames,
                    stableQueries, pendingQueries);
            }
        }

        private static void CaseA74()
        {
            const int packets = 4096;
            for (int limit = 8; limit <= 32; limit *= 4)
            {
                FakeBridge fake = new FakeBridge();
                Admitted admitted = Admit(fake, new ManualClock());
                using (SteamSocketsTransport transport = admitted.Transport)
                {
                    transport.SetReceiveBatchLimit(limit);
                    int payloadSize = 96;
                    for (int index = 0; index < packets; index++)
                    {
                        byte[] payload = FakeBridge.Payload(payloadSize, (byte)index);
                        payload[0] = (byte)index;
                        payload[1] = (byte)(index >> 8);
                        payload[2] = (byte)(index >> 16);
                        payload[3] = (byte)(index >> 24);
                        fake.PushMessage(admitted.PollGroup, admitted.Conn.Handle, payload, 0, 0);
                    }
                    var timer = System.Diagnostics.Stopwatch.StartNew();
                    bool intact = true;
                    for (int index = 0; index < packets; index++)
                    {
                        ReceivedPacket packet;
                        if (transport.Receive(out packet) != ReceiveResult.Packet) throw new Exception("burst delivered fewer than " + packets + " packets");
                        intact &= packet.count == payloadSize && packet.peer.Equals(admitted.Peer)
                            && BitConverter.ToUInt32(packet.buffer, packet.offset) == (uint)index;
                        transport.RecycleReceivedPacket(packet);
                    }
                    timer.Stop();
                    Assert.True(intact, "payload order, size and origin must survive either batch size");
                    Assert.Equal(packets / limit, fake.ReceiveCalls, "only one bridge read per full batch");
                    Assert.Equal((long)packets, transport.ReceiveMessagesReceived, "physical receive accounting");
                    Assert.Equal((long)packets, transport.MessagesDelivered, "delivery accounting");
                    Assert.Equal(0, transport.StagedCount, "burst leaves no staged datagrams");
                    Console.WriteLine("RECEIVE workload={0}x{1}B slots={2} nativeCalls={3} managedFakeBridgeMs={4:F2}",
                        packets, payloadSize, limit, fake.ReceiveCalls, timer.Elapsed.TotalMilliseconds);
                }
            }
        }

        private static void CaseA75()
        {
            foreach (bool reusedHandle in new[] { false, true })
            {
                var fake = new FakeBridge();
                var clock = new ManualClock();
                Admitted admitted = Admit(fake, clock);
                using (SteamSocketsTransport transport = admitted.Transport)
                {
                    for (int index = 0; index < 4; index++)
                        fake.PushMessage(admitted.PollGroup, admitted.Conn.Handle, TrafficPacket(0x22, 96), 0, 0);
                    ReceivedPacket deferred;
                    Assert.Equal(ReceiveResult.Packet, transport.Receive(out deferred), "lease for the main deferred queue");
                    var staging = (Queue<ReceivedPacket>)typeof(SteamSocketsTransport).GetField("pendingPackets",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(transport);
                    ReceivedPacket[] waiting = staging.ToArray();
                    Assert.Equal(3, waiting.Length, "old native batch still staged");
                    if (reusedHandle) admitted.Conn.UserData += 777;
                    else fake.VanishConnection(admitted.Conn.Handle);
                    clock.Advance(0.02);
                    int before = fake.GetConnectionInfoCalls;
                    transport.PumpEvents();
                    Assert.Equal(before, fake.GetConnectionInfoCalls, "periodic fallback is not yet due");
                    ReceivedPacket rejected;
                    Assert.Equal(ReceiveResult.Rejected, transport.Receive(out rejected), "reject first stale staged receipt");
                    Assert.True(rejected == null && transport.StagedCount == 0, "staging must not deliver or retain the old record");
                    foreach (ReceivedPacket packet in waiting)
                        Assert.True(packet.Owner == null && packet.buffer == null, "all stale staged leases returned");
                    Assert.True(!transport.IsCurrentReceivedPacket(deferred), "the same retired record cannot authorize its deferred receipt");
                    Assert.Equal(1, fake.GetConnectionInfoCalls - before, "shared native lookup for the old connection");
                    if (reusedHandle) Assert.Equal(0, admitted.Conn.CloseCalls, "never close the new owner of a reused handle");
                    deferred.Release();
                    Assert.True(deferred.Owner == null && deferred.buffer == null, "deferred caller can return its own lease");
                }
            }
        }

        private static void CaseA76()
        {
            var fake = new FakeBridge();
            var clock = new ManualClock();
            using (SteamSocketsTransport transport = New(fake, clock))
            {
                PeerHandle olderPeer = Dial(fake, clock, transport, FixtureEnvironment.ClientA, 1, 1);
                FakeBridge.Conn older = fake.LastConnection();
                PeerHandle neighbor = Dial(fake, clock, transport, FixtureEnvironment.Host, 2, 1);
                FakeBridge.Conn adjacent = fake.LastConnection();
                uint group = fake.LastPollGroup();
                int before = fake.GetConnectionInfoCalls;
                for (int index = 0; index < 16; index++)
                    fake.PushMessage(group, older.Handle, TrafficPacket(0x22, 96), 0, 0);
                ReceivedPacket deferred;
                Assert.Equal(ReceiveResult.Packet, transport.Receive(out deferred), "borrow a receipt before the pump changes");
                Assert.True(transport.IsCurrentReceivedPacket(deferred), "same-pump deferred can use the receive snapshot");
                Assert.Equal(before, fake.GetConnectionInfoCalls, "same-pump receipt does not query ownership");

                clock.Advance(1d / 128d);
                transport.PumpEvents();
                Assert.True(transport.IsCurrentReceivedPacket(deferred), "deferred uses the current native owner");
                for (int index = 1; index < 16; index++)
                {
                    ReceivedPacket packet;
                    Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "surviving old batch still delivers");
                    Assert.Equal(olderPeer, packet.peer, "old batch stays bound to its peer");
                    packet.Release();
                }
                deferred.Release();
                Assert.Equal(1, fake.GetConnectionInfoCalls - before, "deferred and staging share one query in this pump");

                const int frames = 64, packetsPerPeer = 16;
                for (int frame = 0; frame < frames; frame++)
                {
                    clock.Advance(1d / 128d);
                    transport.PumpEvents();
                    for (int index = 0; index < packetsPerPeer; index++)
                    {
                        fake.PushMessage(group, older.Handle, TrafficPacket(0x22, 96), 0, 0);
                        fake.PushMessage(group, adjacent.Handle, TrafficPacket(0x22, 96), 0, 0);
                    }
                    for (int index = 0; index < packetsPerPeer * 2; index++)
                    {
                        ReceivedPacket fresh;
                        Assert.Equal(ReceiveResult.Packet, transport.Receive(out fresh), "fresh batch must still deliver");
                        Assert.Equal(index % 2 == 0 ? olderPeer : neighbor, fresh.peer, "neighbor traffic keeps its owner and order");
                        fresh.Release();
                    }
                }
                Assert.Equal(1, fake.GetConnectionInfoCalls - before, "steady fresh packets add no ownership queries before expiry");
                Console.WriteLine("QUEUED_OWNERSHIP oldReceipts=16 freshPackets={0} ownershipQueries={1}",
                    frames * packetsPerPeer * 2, fake.GetConnectionInfoCalls - before);
            }
        }

        // 计划 8.3：批量读一次把整批 **物理读** 出来（算在读出它们的那一刻），但交付是一条一条的；
        // staging 里的包不再触发 native 读取，也不会被重复计数。
        private static void CaseA23()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            Admitted admitted = Admit(fake, clock);
            SteamSocketsTransport transport = admitted.Transport;
            ReceivedPacket packet;

            for (int i = 0; i < 5; ++i)
                fake.PushMessage(admitted.PollGroup, admitted.Conn.Handle, FakeBridge.Payload(24, (byte)(i + 1)), 0, 0);

            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "the first packet of the batch");
            Assert.Equal(5L, transport.ReceiveMessagesReceived, "physical reads belong to the reading call");
            Assert.Equal(5L, transport.MessagesReceived, "a batch copies the whole batch into staging");
            Assert.Equal(1L, transport.MessagesDelivered, "only the handed-out packet counts as delivered");
            Assert.Equal(4, transport.StagedCount, "the rest of the batch stays staged");
            Assert.Equal(1, fake.ReceiveCalls, "exactly one native batch read");

            for (int i = 0; i < 4; ++i)
            {
                Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "a staged packet");
                Assert.Equal(24, packet.count, "staged payload size");
            }
            Assert.Equal(1, fake.ReceiveCalls, "staged packets must never trigger another native read");
            Assert.Equal(5L, transport.MessagesDelivered, "every read message was handed out exactly once");
            Assert.Equal(5L, transport.MessagesReceived, "the copy count must not change while draining");
            Assert.Equal(0, transport.StagedCount, "staging must drain completely");

            Assert.Equal(ReceiveResult.Empty, transport.Receive(out packet), "an empty inbox reads nothing");
            Assert.Equal(2, fake.ReceiveCalls, "an empty inbox still polls native once");
        }

        // R09（细则 §10.2/§10.3）：`receivedAt` 不再是"第一条消息的相对偏移"，而是拿
        // `EgmNet_GetLocalTimestamp`（SDK 的**现在**）与本机时钟做一次配对采样得到的绝对映射：
        //   offset = 本地现在 - SDK 现在；此后 receivedAt = SDK 包时间 + offset。
        // 缺时间戳与明显超前都要计数，不能静默当成"零延迟"。
        private static void CaseA24()
        {
            FakeBridge fake = new FakeBridge();
            ManualClock clock = new ManualClock();
            clock.Advance(100.0);                 // 本地时钟：100s
            fake.LocalTimestampUsec = 10000000L;  // SDK 现在：10s ⇒ 偏移 90s
            Admitted admitted = Admit(fake, clock);
            SteamSocketsTransport transport = admitted.Transport;
            ReceivedPacket packet;

            // 1) 首包在 SDK 的 5s 时刻收到：对本机来说那是 95s，不是 100s。
            //    离线验收（细则 §10.3）：SDK 当前=10s、本地=100s、首包接收=5s ⇒ 95s。
            fake.PushMessage(admitted.PollGroup, admitted.Conn.Handle, FakeBridge.Payload(16, 1), 0, 0, 5000000L);
            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "the anchor message");
            Assert.True(Math.Abs(packet.receivedAt - 95.0) < 0.0001,
                "receivedAt must map the SDK packet time onto the local clock (was " + packet.receivedAt + ")");
            Assert.Equal(1L, transport.TimestampAnchors, "the clock must be anchored exactly once");
            Assert.Equal(1, fake.GetLocalTimestampCalls, "the anchor must ask native for the SDK now");

            // 2) 两条时钟各自前进 0.1s：新包落本地 100.1s，**不是** 105.1s。
            //    旧实现按"第一条消息的时刻"定锚，落点会随 SDK 延迟整体漂移。
            clock.Advance(0.1);
            fake.LocalTimestampUsec = 10100000L;
            fake.PushMessage(admitted.PollGroup, admitted.Conn.Handle, FakeBridge.Payload(16, 2), 0, 0, 10100000L);
            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "the second message");
            Assert.True(Math.Abs(packet.receivedAt - 100.1) < 0.0001,
                "the second packet must land on the local clock (was " + packet.receivedAt + ")");
            Assert.Equal(1L, transport.TimestampAnchors, "a second message must not re-anchor");
            Assert.Equal(1, fake.GetLocalTimestampCalls, "an anchored clock must not resample native");

            // 3) 没有 SDK 时间戳：退回本地时钟并计数，且不得重新定锚。
            fake.PushMessage(admitted.PollGroup, admitted.Conn.Handle, FakeBridge.Payload(16, 3), 0, 0, 0L);
            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "the timestamp-less message");
            Assert.True(Math.Abs(packet.receivedAt - clock.Seconds) < 0.0001,
                "a missing usec falls back to the local clock");
            Assert.Equal(1L, transport.TimestampMissing, "a missing timestamp must be counted");
            Assert.Equal(1L, transport.TimestampAnchors, "a missing timestamp must not re-anchor");

            // 4) 换算后明显超前本地时钟（SDK 时钟跳变或上游异常）⇒ 计数并回退到本地时钟：
            //    绝不把"未来"交给游戏层当成负延迟。
            clock.Advance(0.5);
            fake.PushMessage(admitted.PollGroup, admitted.Conn.Handle, FakeBridge.Payload(16, 4), 0, 0, 20000000L);
            Assert.Equal(ReceiveResult.Packet, transport.Receive(out packet), "the future message");
            Assert.Equal(1L, transport.TimestampFuture, "a message far ahead of the local clock must be counted");
            Assert.True(Math.Abs(packet.receivedAt - clock.Seconds) < 0.0001,
                "a future timestamp must be clamped to the local clock");
        }
    }
}
