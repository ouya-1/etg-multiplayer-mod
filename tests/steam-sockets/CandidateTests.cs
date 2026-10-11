using System;
using System.Collections.Generic;

namespace EtgMultiplayer.SteamSocketsTests
{
    public static class CandidateTests
    {
        private static void Run(ICandidateFactory factory, Action<FixtureEnvironment, IMigrationDriver> body)
        {
            FixtureEnvironment e = new FixtureEnvironment();
            IMigrationDriver d = factory.Create(e);
            Assert.True(d != null, "Factory returned no product driver.");
            try { body(e, d); }
            finally { d.Dispose(); }
            Assert.Equal(0, e.Native.OutstandingMessages, "Native leases remain after Dispose.");
            Assert.Equal(0, e.Native.LiveConnections, "Connections remain after Dispose.");
            Assert.Equal(0, e.Native.PollGroupCount, "Poll groups remain after Dispose.");
            Assert.True(!e.Native.HasListener, "Listener remains after Dispose.");
        }

        private static int Start(FixtureEnvironment e, IMigrationDriver d, long attempt)
        {
            int before = e.Native.ConnectCalls;
            int peer = d.Connect(FixtureEnvironment.Host, 7, attempt);
            Assert.True(peer != 0, "Connect did not create a pending peer.");
            Assert.Equal(before + 1, e.Native.ConnectCalls, "Driver did not call the injected native boundary.");
            Assert.True(e.Native.GetInfo(d.TokenForPeer(peer)) != null, "Missing native connection token.");
            return peer;
        }

        private static int Connected(FixtureEnvironment e, IMigrationDriver d)
        {
            int peer = Start(e, d, 1);
            e.Native.QueueState(d.TokenForPeer(peer), NetState.Connected, true);
            d.PumpEvents();
            Assert.True(d.IsConnected(peer), "Current Connected event was not applied.");
            return peer;
        }

        private static int Incoming(FixtureEnvironment e, IMigrationDriver d, ulong remote)
        {
            long token = e.Native.OfferIncoming(remote);
            d.PumpEvents();
            ConnectionInfo c = e.Native.GetInfo(token);
            Assert.True(c != null && c.Accepted, "Authorized incoming connection not accepted.");
            e.Native.QueueState(token, NetState.Connected, true);
            d.PumpEvents();
            int peer = d.PeerForToken(token);
            Assert.True(peer != 0 && d.IsConnected(peer), "Incoming peer not connected.");
            return peer;
        }

        private static int Accepted(FakeNativeBridge n, long token)
        {
            int count = 0;
            foreach (SendAttempt send in n.Sends)
                if (send.Token == token && send.Result == SendStatus.Sent) count++;
            return count;
        }

        private static void BatchFault(FixtureEnvironment e, IMigrationDriver d, bool header)
        {
            int peer = Connected(e, d);
            long token = d.TokenForPeer(peer);
            e.Native.QueueMessage(token, FixtureTests.Bytes(80), 0, 80);
            long fault = e.Native.QueueMessage(token, FixtureTests.Bytes(80), 0, 80);
            e.Native.QueueMessage(token, FixtureTests.Bytes(80), 0, 80);
            if (header) e.Native.ThrowOnHeader.Add(fault); else e.Native.ThrowOnCopy.Add(fault);
            for (int i = 0; i < 16; i++)
            {
                Packet packet;
                try { d.Receive(out packet); }
                catch (InvalidOperationException)
                {
                    if (e.Native.HeaderFaultsTriggered + e.Native.CopyFaultsTriggered == 0) throw;
                }
                if (e.Native.HeaderFaultsTriggered + e.Native.CopyFaultsTriggered != 0) break;
            }
            Assert.Equal(1, e.Native.HeaderFaultsTriggered + e.Native.CopyFaultsTriggered, "Injected fault was never reached.");
            Assert.Equal(0, e.Native.OutstandingMessages, "Fault leaked one or more fetched messages.");
            Assert.Equal(e.Native.DequeuedMessages, e.Native.ReleaseCalls, "Not all fetched messages released.");
            Assert.Equal(0, e.Native.DoubleReleaseAttempts, "Fault cleanup double-released.");
        }

        public static List<TestCase> All(ICandidateFactory factory)
        {
            List<TestCase> tests = new List<TestCase>();
            tests.Add(new TestCase("C01", "T01:transport-only", "Connect waits for Connected", delegate {
                Run(factory, delegate(FixtureEnvironment e, IMigrationDriver d) {
                    int peer = Start(e, d, 1);
                    Assert.True(!d.IsConnected(peer), "Connect return was treated as Connected.");
                    Assert.Equal(0, d.ConnectedNotifications, "Premature connection notification.");
                    Assert.Equal(SendStatus.NotConnected,
                        d.Send(peer, 1, Delivery.Reliable, FixtureTests.Bytes(8), 0, 8), "Premature send.");
                    Assert.Equal(0, Accepted(e.Native, d.TokenForPeer(peer)), "SDK accepted pre-Connected payload.");
                });
            }));
            tests.Add(new TestCase("C02", "T02:transport-only", "duplicate Connected is idempotent", delegate {
                Run(factory, delegate(FixtureEnvironment e, IMigrationDriver d) {
                    int peer = Connected(e, d);
                    e.Native.QueueState(d.TokenForPeer(peer), NetState.Connected, false);
                    d.PumpEvents();
                    Assert.Equal(1, d.ConnectedNotifications, "Duplicate completion notification.");
                    Assert.Equal(peer, d.CurrentPeer, "Current peer changed.");
                });
            }));
            tests.Add(new TestCase("C03", "T03", "stale attempt does not replace current peer", delegate {
                Run(factory, delegate(FixtureEnvironment e, IMigrationDriver d) {
                    int old = Start(e, d, 1);
                    long token = d.TokenForPeer(old);
                    d.ClosePeer(old);
                    int current = Start(e, d, 2);
                    e.Native.QueueState(token, NetState.Connected, false);
                    d.PumpEvents();
                    Assert.True(!d.IsConnected(current), "Old event completed new attempt.");
                    e.Native.QueueState(d.TokenForPeer(current), NetState.Connected, true);
                    d.PumpEvents();
                    Assert.Equal(current, d.CurrentPeer, "Old attempt captured manual peer.");
                    Assert.Equal(1, d.ConnectedNotifications, "Old attempt notified completion.");
                });
            }));
            tests.Add(new TestCase("C04", "T04:managed-token-only", "old terminal event cannot close reused raw handle", delegate {
                Run(factory, delegate(FixtureEnvironment e, IMigrationDriver d) {
                    int old = Connected(e, d);
                    long oldToken = d.TokenForPeer(old);
                    int raw = e.Native.GetInfo(oldToken).RawHandle;
                    d.ClosePeer(old); e.Native.NextRawHandle = raw;
                    int current = Start(e, d, 2);
                    long currentToken = d.TokenForPeer(current);
                    e.Native.QueueState(currentToken, NetState.Connected, true);
                    d.PumpEvents();
                    e.Native.QueueState(oldToken, NetState.ClosedByPeer, false);
                    d.PumpEvents();
                    Assert.True(d.IsConnected(current), "Old terminal event disconnected current peer.");
                    Assert.True(e.Native.GetInfo(currentToken) != null, "Old token closed current native handle.");
                });
            }));
            tests.Add(new TestCase("C05", "T07", "one incoming peer closes without taking down host", delegate {
                Run(factory, delegate(FixtureEnvironment e, IMigrationDriver d) {
                    d.Listen(7);
                    int a = Incoming(e, d, FixtureEnvironment.ClientA), b = Incoming(e, d, FixtureEnvironment.ClientB);
                    e.Native.QueueState(d.TokenForPeer(a), NetState.ClosedByPeer, true);
                    d.PumpEvents();
                    Assert.True(!d.IsConnected(a), "Closed peer remains connected.");
                    Assert.True(d.IsConnected(b) && d.Listening && e.Native.HasListener, "Host or sibling peer was reset.");
                });
            }));
            tests.Add(new TestCase("C06", "T06:admission-hook-only", "unknown incoming identity is explicitly closed", delegate {
                Run(factory, delegate(FixtureEnvironment e, IMigrationDriver d) {
                    d.Listen(7);
                    long token = e.Native.OfferIncoming(76561198009999999UL);
                    d.PumpEvents();
                    Assert.True(e.Native.GetInfo(token) == null, "Unauthorized request was not closed.");
                    Assert.Equal(0, d.ConnectedNotifications, "Unauthorized completion.");
                });
            }));
            tests.Add(new TestCase("C07", "T09", "header exception releases all fetched messages", delegate {
                Run(factory, delegate(FixtureEnvironment e, IMigrationDriver d) { BatchFault(e, d, true); });
            }));
            tests.Add(new TestCase("C08", "T09", "copy exception releases all fetched messages", delegate {
                Run(factory, delegate(FixtureEnvironment e, IMigrationDriver d) { BatchFault(e, d, false); });
            }));
            tests.Add(new TestCase("C09", "T10:size-and-lane-only", "malformed size and lane never reach caller", delegate {
                Run(factory, delegate(FixtureEnvironment e, IMigrationDriver d) {
                    int peer = Connected(e, d); long token = d.TokenForPeer(peer);
                    e.Native.QueueMessage(token, new byte[0], 0, 0);
                    e.Native.QueueMessage(token, new byte[4], 0, 4);
                    e.Native.QueueMessage(token, new byte[1201], 0, 1201);
                    e.Native.QueueMessage(token, FixtureTests.Bytes(8), 4, 8);
                    for (int i = 0; i < 16; i++)
                    {
                        Packet p;
                        ReadStatus status = d.Receive(out p);
                        Assert.True(status != ReadStatus.Packet && p == null, "Malformed message delivered.");
                        if (status == ReadStatus.Empty || status == ReadStatus.Fatal) break;
                    }
                    Assert.Equal(4, e.Native.DequeuedMessages, "Malformed fixtures not consumed.");
                    Assert.Equal(4, e.Native.ReleaseCalls, "Malformed leases leaked.");
                });
            }));
            tests.Add(new TestCase("C10", "T11/T14", "exact-length copies drain after SDK queue is empty", delegate {
                Run(factory, delegate(FixtureEnvironment e, IMigrationDriver d) {
                    int peer = Connected(e, d); long token = d.TokenForPeer(peer);
                    e.Native.QueueMessage(token, FixtureTests.Bytes(80), 0, 80);
                    e.Native.QueueMessage(token, FixtureTests.Bytes(1200), 0, 1200);
                    List<Packet> received = new List<Packet>();
                    for (int i = 0; i < 16 && received.Count < 2; i++)
                    {
                        Packet p;
                        if (d.Receive(out p) == ReadStatus.Packet) received.Add(p);
                    }
                    Assert.Equal(2, received.Count, "Staging did not drain.");
                    Assert.Equal(80, received[0].Buffer.Length, "First exact length.");
                    Assert.Equal(1200, received[1].Buffer.Length, "Second exact length.");
                    foreach (Packet p in received)
                    {
                        Assert.Equal(0, p.Offset, "First migration uses offset zero.");
                        Assert.Equal(p.Buffer.Length, p.Count, "Count mismatch.");
                        for (int i = 0; i < p.Count; i++)
                            Assert.Equal((byte)(i % 197 + 1), p.Buffer[i], "Copy changed after native release.");
                    }
                    Assert.Equal(2, e.Native.ReleaseCalls, "Native messages not immediately released.");
                });
            }));
            tests.Add(new TestCase("C11", "T15/T16:bridge-result-only", "native results are not collapsed to success", delegate {
                Run(factory, delegate(FixtureEnvironment e, IMigrationDriver d) {
                    int peer = Connected(e, d); long token = d.TokenForPeer(peer);
                    SendStatus[] results = { SendStatus.WouldBlock, SendStatus.Dropped, SendStatus.Sent };
                    e.Native.ScriptSend(token, results);
                    foreach (SendStatus expected in results)
                        Assert.Equal(expected, d.Send(peer, 0, Delivery.UnreliableNoDelay,
                            FixtureTests.Bytes(8), 0, 8), "Result mapping.");
                    Assert.Equal(3, e.Native.Sends.Count, "Send attempts missing or duplicated.");
                    Assert.Equal(1, Accepted(e.Native, token), "Rejected sends counted as accepted.");
                });
            }));
            tests.Add(new TestCase("C12", "T17:scheduler-required", "WouldBlock retains pending reliable item", delegate {
                Run(factory, delegate(FixtureEnvironment e, IMigrationDriver d) {
                    int peer = Connected(e, d); long token = d.TokenForPeer(peer);
                    e.Native.ScriptSend(token, SendStatus.WouldBlock, SendStatus.Sent);
                    d.QueueReliable(peer, 3, FixtureTests.Bytes(80));
                    d.FlushPending(1);
                    Assert.Equal(1, d.PendingCount(peer), "WouldBlock advanced outbox.");
                    Assert.Equal(0, Accepted(e.Native, token), "WouldBlock marked accepted.");
                    e.Clock.Advance(0.05); d.FlushPending(1);
                    Assert.Equal(0, d.PendingCount(peer), "Successful submission did not advance.");
                    Assert.Equal(1, Accepted(e.Native, token), "Retry accepted more than once.");
                });
            }));
            tests.Add(new TestCase("C13", "T20:scheduler-required", "Leave prevents queued and new submissions", delegate {
                Run(factory, delegate(FixtureEnvironment e, IMigrationDriver d) {
                    int peer = Connected(e, d);
                    d.QueueReliable(peer, 3, FixtureTests.Bytes(80));
                    int before = e.Native.Sends.Count;
                    d.Leave(); d.FlushPending(16);
                    SendStatus result = d.Send(peer, 1, Delivery.Reliable, FixtureTests.Bytes(8), 0, 8);
                    Assert.True(result != SendStatus.Sent, "New send accepted after Leave.");
                    Assert.Equal(before, e.Native.Sends.Count, "Queued or new payload reached SDK after Leave.");
                });
            }));
            tests.Add(new TestCase("C14", "T26", "Dispose is idempotent and closes all owned resources", delegate {
                Run(factory, delegate(FixtureEnvironment e, IMigrationDriver d) {
                    Connected(e, d); d.Dispose(); d.Dispose();
                    Assert.Equal(1, e.Native.ContextCloseCalls, "Context not closed exactly once.");
                    Assert.Equal(0, e.Native.LiveConnections, "Live connections.");
                    Assert.Equal(0, e.Native.PollGroupCount, "Live poll groups.");
                });
            }));
            tests.Add(new TestCase("C15", "T18:scheduler-required", "slow peer does not block another peer", delegate {
                Run(factory, delegate(FixtureEnvironment e, IMigrationDriver d) {
                    d.Listen(7);
                    int a = Incoming(e, d, FixtureEnvironment.ClientA), b = Incoming(e, d, FixtureEnvironment.ClientB);
                    long ta = d.TokenForPeer(a), tb = d.TokenForPeer(b);
                    e.Native.ScriptSend(ta, SendStatus.WouldBlock, SendStatus.WouldBlock,
                        SendStatus.WouldBlock, SendStatus.WouldBlock);
                    d.QueueReliable(a, 3, FixtureTests.Bytes(80));
                    d.QueueReliable(b, 1, FixtureTests.Bytes(8));
                    d.FlushPending(4);
                    Assert.Equal(1, d.PendingCount(a), "Slow peer item lost.");
                    Assert.Equal(1, Accepted(e.Native, tb), "Other peer made no progress.");
                    Assert.True(e.Native.Sends.Count <= 4, "Flush exceeded attempt budget.");
                });
            }));
            tests.Add(new TestCase("C16", "T08:resource-only", "listener failure leaves no live listening state", delegate {
                Run(factory, delegate(FixtureEnvironment e, IMigrationDriver d) {
                    e.Native.FailListener = true;
                    try { d.Listen(7); } catch (InvalidOperationException) { }
                    Assert.True(!d.Listening && !e.Native.HasListener, "Failed listener is published ready.");
                    Assert.Equal(0, e.Native.PollGroupCount, "Partial listener initialization leaked poll group.");
                });
            }));
            return tests;
        }
    }
}
