using System;
using System.Collections.Generic;

namespace EtgMultiplayer.SteamSocketsTests
{
    public static class FixtureTests
    {
        public static byte[] Bytes(int size)
        {
            byte[] bytes = new byte[size];
            for (int i = 0; i < size; i++) bytes[i] = (byte)(i % 197 + 1);
            return bytes;
        }

        private static long Ready(FakeNativeBridge native, out long group)
        {
            group = native.CreatePollGroup();
            long token = native.Connect(FixtureEnvironment.Host, 1, 1);
            Assert.True(native.ConfigureLanes(token, new int[4], new ushort[] { 4, 8, 4, 1 }), "configure");
            Assert.True(native.AssignPollGroup(token, group), "assign");
            native.QueueState(token, NetState.Connected, true);
            return token;
        }

        public static List<TestCase> All()
        {
            List<TestCase> tests = new List<TestCase>();
            tests.Add(new TestCase("F01", "fixture-only", "manual clock is deterministic", delegate {
                ManualClock c = new ManualClock();
                c.Advance(0.25); c.Advance(0.75);
                Assert.Equal(1d, c.Seconds, "time");
                Assert.Throws<ArgumentOutOfRangeException>(delegate { c.Advance(-1); }, "negative time accepted");
            }));
            tests.Add(new TestCase("F02", "fixture-only", "accept does not synthesize Connected", delegate {
                FakeNativeBridge n = new FixtureEnvironment().Native;
                n.CreateListener(7);
                long g = n.CreatePollGroup(), t = n.OfferIncoming(FixtureEnvironment.ClientA);
                Assert.True(!n.Accept(t), "unconfigured accept");
                n.ConfigureLanes(t, new int[4], new ushort[] { 4, 8, 4, 1 });
                n.AssignPollGroup(t, g);
                Assert.True(n.Accept(t), "accept failed");
                Assert.Equal(NetState.Connecting, n.GetInfo(t).State, "accept became connected");
                n.CloseContext();
            }));
            tests.Add(new TestCase("F03", "fixture-only", "events retain historical attempt and order", delegate {
                FakeNativeBridge n = new FixtureEnvironment().Native;
                long t = n.Connect(FixtureEnvironment.Host, 9, 4);
                n.QueueState(t, NetState.Connected, true);
                n.QueueState(t, NetState.Connecting, false);
                NativeEvent e;
                n.TryReadEvent(out e);
                Assert.Equal(NetState.Connected, e.State, "first event");
                n.TryReadEvent(out e);
                Assert.Equal(4L, e.Attempt, "attempt");
                Assert.Equal(NetState.Connecting, e.State, "historical state");
                Assert.Equal(NetState.Connected, n.GetInfo(t).State, "history changed live info");
                n.CloseContext();
            }));
            tests.Add(new TestCase("F04", "fixture-only", "reused raw handle has a new token", delegate {
                FakeNativeBridge n = new FixtureEnvironment().Native;
                long old = n.Connect(FixtureEnvironment.Host, 1, 1);
                int raw = n.GetInfo(old).RawHandle;
                n.CloseConnection(old); n.NextRawHandle = raw;
                long current = n.Connect(FixtureEnvironment.Host, 1, 2);
                Assert.True(current != old, "token reused");
                n.CloseConnection(old);
                Assert.True(n.GetInfo(current) != null, "old close killed new connection");
                n.CloseContext();
            }));
            tests.Add(new TestCase("F05", "fixture-only", "copy survives release poisoning", delegate {
                FakeNativeBridge n = new FixtureEnvironment().Native;
                long g, t = Ready(n, out g);
                long id = n.QueueMessage(t, Bytes(80), 0, 80);
                Assert.Equal(id, n.ReceiveBatch(g, 16)[0], "lease");
                byte[] output = new byte[80];
                Assert.True(n.CopyMessage(id, output), "copy");
                n.ReleaseMessage(id);
                Assert.Equal((byte)1, output[0], "poison aliased managed copy");
                Assert.Equal(0, n.OutstandingMessages, "lease leaked");
                Assert.Throws<InvalidOperationException>(delegate { n.ReadHeader(id); }, "use after free accepted");
                n.CloseContext();
            }));
            tests.Add(new TestCase("F06", "fixture-only", "double release is detected", delegate {
                FakeNativeBridge n = new FixtureEnvironment().Native;
                long g, t = Ready(n, out g);
                long id = n.QueueMessage(t, Bytes(8), 0, 8);
                n.ReceiveBatch(g, 1); n.ReleaseMessage(id);
                Assert.Throws<InvalidOperationException>(delegate { n.ReleaseMessage(id); }, "double free accepted");
                Assert.Equal(1, n.DoubleReleaseAttempts, "double free counter");
                n.CloseContext();
            }));
            tests.Add(new TestCase("F07", "fixture-only", "fault injection leaves remaining batch leases visible", delegate {
                FakeNativeBridge n = new FixtureEnvironment().Native;
                long g, t = Ready(n, out g);
                n.QueueMessage(t, Bytes(8), 0, 8);
                long fault = n.QueueMessage(t, Bytes(8), 0, 8);
                n.QueueMessage(t, Bytes(8), 0, 8);
                n.ThrowOnCopy.Add(fault);
                long[] batch = n.ReceiveBatch(g, 16);
                try
                {
                    Assert.Throws<InvalidOperationException>(delegate { n.CopyMessage(fault, new byte[8]); }, "no injected fault");
                    Assert.Equal(3, n.OutstandingMessages, "SDK auto-freed caller-owned leases");
                }
                finally { foreach (long id in batch) n.ReleaseMessage(id); }
                Assert.Equal(3, n.ReleaseCalls, "batch cleanup");
                Assert.Equal(1, n.CopyFaultsTriggered, "fault counter");
                n.CloseContext();
            }));
            tests.Add(new TestCase("F08", "fixture-only", "send snapshots offset/count synchronously", delegate {
                FakeNativeBridge n = new FixtureEnvironment().Native;
                long g, t = Ready(n, out g);
                byte[] b = Bytes(20);
                n.SendCopy(t, 1, Delivery.ReliableNoNagle, b, 5, 8);
                b[5] = 0;
                Assert.Equal(8, n.Sends[0].Bytes.Length, "count");
                Assert.Equal((byte)6, n.Sends[0].Bytes[0], "send held mutable input");
                n.CloseContext();
            }));
            tests.Add(new TestCase("F09", "fixture-only", "scripted results do not allocate successful message numbers", delegate {
                FakeNativeBridge n = new FixtureEnvironment().Native;
                long g, t = Ready(n, out g);
                n.ScriptSend(t, SendStatus.WouldBlock, SendStatus.Dropped, SendStatus.Sent);
                byte[] b = Bytes(8);
                Assert.Equal(0L, n.SendCopy(t, 0, Delivery.UnreliableNoDelay, b, 0, 8).MessageNumber, "blocked numbered");
                Assert.Equal(SendStatus.Dropped, n.SendCopy(t, 0, Delivery.UnreliableNoDelay, b, 0, 8).Status, "script order");
                Assert.Equal(1L, n.SendCopy(t, 0, Delivery.UnreliableNoDelay, b, 0, 8).MessageNumber, "first number");
                Assert.Equal(1L, n.SendCopy(t, 1, Delivery.Reliable, b, 0, 8).MessageNumber, "lane-local numbering");
                n.CloseContext();
            }));
            tests.Add(new TestCase("F10", "fixture-only", "invalid send shapes and lane are rejected", delegate {
                FakeNativeBridge n = new FixtureEnvironment().Native;
                long g, t = Ready(n, out g);
                byte[] b = Bytes(8);
                Assert.Equal(SendStatus.InvalidPacket, n.SendCopy(t, 4, Delivery.Reliable, b, 0, 8).Status, "lane");
                Assert.Equal(SendStatus.InvalidPacket, n.SendCopy(t, 0, Delivery.Reliable, b, int.MaxValue, 8).Status, "overflow offset");
                Assert.Equal(SendStatus.InvalidPacket, n.SendCopy(t, 0, (Delivery)99, b, 0, 8).Status, "delivery");
                n.CloseContext();
            }));
            tests.Add(new TestCase("F11", "fixture-only", "poll groups and batch maximum are honored", delegate {
                FakeNativeBridge n = new FixtureEnvironment().Native;
                long g, t = Ready(n, out g), other = n.CreatePollGroup();
                n.QueueMessage(t, Bytes(8), 0, 8); n.QueueMessage(t, Bytes(8), 0, 8);
                Assert.Equal(0, n.ReceiveBatch(other, 16).Length, "wrong poll group");
                long[] a = n.ReceiveBatch(g, 1), b = n.ReceiveBatch(g, 1);
                Assert.Equal(1, a.Length, "batch cap"); Assert.Equal(1, b.Length, "remaining batch");
                n.ReleaseMessage(a[0]); n.ReleaseMessage(b[0]); n.CloseContext();
            }));
            tests.Add(new TestCase("F12", "fixture-only", "context cleanup detects caller-owned leak and is idempotent", delegate {
                FakeNativeBridge n = new FixtureEnvironment().Native;
                long g, t = Ready(n, out g);
                long id = n.QueueMessage(t, Bytes(8), 0, 8); n.ReceiveBatch(g, 1);
                Assert.Throws<InvalidOperationException>(delegate { n.CloseContext(); }, "leak hidden");
                n.ReleaseMessage(id); n.CloseContext(); n.CloseContext();
                Assert.Equal(1, n.ContextCloseCalls, "double context close");
                Assert.Equal(0, n.LiveConnections, "live connections");
                Assert.Equal(0, n.PollGroupCount, "live group");
            }));
            tests.Add(new TestCase("F13", "fixture-only", "event overflow is observable and bounded", delegate {
                FakeNativeBridge n = new FixtureEnvironment().Native;
                n.EventCapacity = 2;
                long t = n.Connect(FixtureEnvironment.Host, 1, 1);
                for (int i = 0; i < 10; i++) n.QueueState(t, NetState.Connecting, false);
                Assert.True(n.EventOverflow, "overflow hidden");
                Assert.Equal(2, n.QueuedEvents, "unbounded queue");
                n.CloseContext();
            }));
            tests.Add(new TestCase("F14", "fixture-only", "partial creation faults are injectable", delegate {
                FakeNativeBridge n = new FixtureEnvironment().Native;
                n.FailListener = true; n.FailPollGroup = true;
                Assert.Equal(0L, n.CreateListener(1), "listener injection");
                Assert.Equal(0L, n.CreatePollGroup(), "poll group injection");
                Assert.True(!n.HasListener, "failed listener is live");
                n.CloseContext();
            }));
            return tests;
        }
    }
}
