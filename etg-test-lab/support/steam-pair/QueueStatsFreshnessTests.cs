using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using EtgMultiplayer.SteamSocketsTests;

namespace EtgMultiplayer.SteamPair
{
    internal static class QueueStatsFreshnessTests
    {
        internal static void RunHostDrain()
        {
            FakeBridge fake = new FakeBridge();
            double now = -1;
            using (SteamSocketsTransport transport = new SteamSocketsTransport(fake.Exports, FakeBridge.Token,
                delegate { return now; }))
            using (PairSteamRuntime runtime = new PairSteamRuntime())
            {
                PeerHandle target;
                string error;
                PairSession.Require(transport.BeginConnect(76561198000000001UL, 17, 1, 1, out target, out error), error);
                FakeBridge.Conn targetConnection = fake.LastConnection();
                fake.MakeConnected(targetConnection);
                transport.PumpEvents();
                PairSession session = new PairSession(transport, new PairIdentity(), delegate { });
                session.Peer = target;
                int rounds = 0;
                Action callback = delegate {
                    rounds++;
                    PairSession.Require(rounds <= 3, "drain never accepted the target's successful zero");
                    if (rounds == 1)
                    {
                        now = 0.1;
                        targetConnection.StatsRealtimeOk = false;
                    }
                    else if (rounds == 2)
                    {
                        now = 0.2;
                        PeerHandle other;
                        string connectError;
                        PairSession.Require(transport.BeginConnect(76561198000000002UL, 17, 2, 1,
                            out other, out connectError), connectError);
                        fake.MakeConnected(fake.LastConnection());
                    }
                    else
                    {
                        now = 1.2;
                        targetConnection.StatsRealtimeOk = true;
                    }
                };
                FieldInfo callbacks = typeof(PairSteamRuntime).GetField("callbacks", BindingFlags.Instance | BindingFlags.NonPublic);
                callbacks.SetValue(runtime, Delegate.CreateDelegate(callbacks.FieldType, callback.Target, callback.Method));
                Stopwatch clock = Stopwatch.StartNew();
                MethodInfo drain = typeof(PairHost).GetMethod("DrainQueue", BindingFlags.Static | BindingFlags.NonPublic);
                Dictionary<string, object> evidence = (Dictionary<string, object>)drain.Invoke(null,
                    new object[] { 1, "offline-drain", transport, session, runtime, new PairOptions(), clock,
                        0.0, -2.0, new Action<string, object>(delegate { }) });
                PairSession.Require(rounds == 3 && (bool)evidence["ownEvidence"] && (int)evidence["freshSamples"] == 1,
                    "PairHost stopped on a failed poll or another peer's sample");
                PairSession.Require((double)evidence["evidenceAt"] >= (double)evidence["startedAt"],
                    "PairHost evidence precedes the drain window");
            }
        }

        internal static void Run(int failureMode)
        {
            FakeBridge fake = new FakeBridge();
            double now = 5.0;
            using (SteamSocketsTransport transport = new SteamSocketsTransport(fake.Exports, FakeBridge.Token,
                delegate { return now; }))
            {
                PeerHandle target;
                string error;
                PairSession.Require(transport.BeginConnect(76561198000000001UL, 17, 1, 1, out target, out error), error);
                FakeBridge.Conn targetConnection = fake.LastConnection();
                fake.MakeConnected(targetConnection);
                transport.PumpEvents();
                double drainStartedAt = 5.5;
                int queue;
                long pending, unacked;
                PairSession.Require(transport.TryGetPeerQueueStats(target, out queue, out pending, out unacked)
                    && pending == 0 && unacked == 0, "initial zero sample missing");
                PairSession.Require(!transport.TryGetPeerQueueStats(target, out queue, out pending, out unacked,
                    drainStartedAt), "pre-drain zero passed freshness check");
                if (failureMode == 0) targetConnection.StatsRealtimeOk = false;
                else if (failureMode == 1) targetConnection.StatsExists = false;
                else fake.FailExport = "EgmNet_GetConnectionStats";
                long pollsAtStart = transport.PeerStatsPolls;
                now = 6.1;
                transport.PumpEvents();
                PairSession.Require(transport.PeerStatsPolls == pollsAtStart + 1 && transport.PeerStatsFailures == 1,
                    "target failure must advance attempt counters");
                PairSession.Require(transport.IsPeerConnected(target) && !transport.HasFatalError,
                    "stats failure changed the connection");
                bool cached = transport.TryGetPeerQueueStats(target, out queue, out pending, out unacked);
                PairSession.Require(cached && pending == 0 && unacked == 0,
                    "default API must preserve the previous successful reading");
                PairSession.Require(transport.PeerStatsPolls > pollsAtStart && cached,
                    "old poll-count freshness counterexample was not reproduced");
                bool fresh = transport.TryGetPeerQueueStats(target, out queue, out pending, out unacked, drainStartedAt);
                PairSession.Require(!fresh && !PairDrain.IsOwnEvidence(true, fresh, pending, unacked),
                    "a failed target poll certified the cached zero");

                now = 6.2;
                PeerHandle other;
                PairSession.Require(transport.BeginConnect(76561198000000002UL, 17, 2, 1, out other, out error), error);
                fake.MakeConnected(fake.LastConnection());
                transport.PumpEvents();
                PairSession.Require(transport.PeerStatsPolls == pollsAtStart + 2 && transport.PeerStatsFailures == 1,
                    "only the other peer should have a new sample");
                PairSession.Require(transport.TryGetPeerQueueStats(other, out queue, out pending, out unacked,
                    drainStartedAt), "other peer did not sample successfully");
                fresh = transport.TryGetPeerQueueStats(target, out queue, out pending, out unacked, drainStartedAt);
                PairSession.Require(!fresh && !PairDrain.IsOwnEvidence(true, fresh, pending, unacked),
                    "another peer's successful sample certified the target");

                targetConnection.StatsRealtimeOk = true;
                targetConnection.StatsExists = true;
                targetConnection.PendingReliableBytes = 128;
                now = 7.2;
                transport.PumpEvents();
                fresh = transport.TryGetPeerQueueStats(target, out queue, out pending, out unacked, drainStartedAt);
                PairSession.Require(fresh && pending == 128 && !PairDrain.IsOwnEvidence(true, fresh, pending, unacked),
                    "fresh pending bytes counted as drained");
                targetConnection.PendingReliableBytes = 0;
                targetConnection.SentUnackedReliableBytes = 64;
                now = 8.3;
                transport.PumpEvents();
                fresh = transport.TryGetPeerQueueStats(target, out queue, out pending, out unacked, drainStartedAt);
                PairSession.Require(fresh && unacked == 64 && !PairDrain.IsOwnEvidence(true, fresh, pending, unacked),
                    "fresh unacked bytes counted as drained");
                targetConnection.SentUnackedReliableBytes = 0;
                now = 9.4;
                transport.PumpEvents();
                fresh = transport.TryGetPeerQueueStats(target, out queue, out pending, out unacked, now);
                PairSession.Require(fresh && PairDrain.IsOwnEvidence(true, fresh, pending, unacked),
                    "new successful target zero was refused at the inclusive time boundary");
                PairSession.Require(!transport.TryGetPeerQueueStats(target, out queue, out pending, out unacked,
                    now + 0.01), "a sample met a later cutoff");
                int calls = fake.GetConnectionStatsCalls;
                for (int iteration = 0; iteration < 1000; ++iteration)
                    transport.TryGetPeerQueueStats(target, out queue, out pending, out unacked, drainStartedAt);
                PairSession.Require(fake.GetConnectionStatsCalls == calls, "cache queries caused SDK polls");
                transport.CloseAll(DisconnectReason.LocalClose);
                PairSession.Require(!transport.TryGetPeerQueueStats(target, out queue, out pending, out unacked),
                    "retired peer kept a readable sample");
                PeerHandle replacement;
                PairSession.Require(transport.BeginConnect(76561198000000001UL, 17, 3, 1, out replacement, out error), error);
                PairSession.Require(!replacement.Equals(target)
                    && !transport.TryGetPeerQueueStats(replacement, out queue, out pending, out unacked, drainStartedAt),
                    "reconnect inherited the retired sample");
            }
        }
    }
}
