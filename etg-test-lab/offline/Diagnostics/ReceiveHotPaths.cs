using System;
using System.Collections.Generic;
using System.Diagnostics;
using Steamworks;

namespace EtgMultiplayer
{
    enum LinkState { Offline, Online }
    sealed class ConfigEntry<T> { public T Value; }

    public partial class EtgMultiplayerPlugin
    {
        internal static int bucketLookups;

        static void Check(bool condition, string scenario)
        {
            if (!condition) throw new InvalidOperationException(scenario);
        }

        static void Measure(string name, Func<bool> operation, int iterations = 16384, bool requireZero = true)
        {
            for (int warm = 0; warm < 1024; warm++) Check(operation(), name);
            for (int trial = 1; trial <= 5; trial++)
            {
                int hits = 0;
                bucketLookups = 0;
                PickupObjectDatabase.reads = 0;
                long start = Stopwatch.GetTimestamp();
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int step = 0; step < iterations; step++) if (operation()) hits++;
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                double elapsed = (Stopwatch.GetTimestamp() - start) * 1e9 / Stopwatch.Frequency / iterations;
                Console.WriteLine("{0} trial={1} hits={2}/{3} bytes={4} B/op={5:F2} ns/op={6:F2}",
                    name, trial, hits, iterations, bytes, (double)bytes / iterations, elapsed);
                if (bucketLookups != 0 || PickupObjectDatabase.reads != 0)
                    Console.WriteLine("{0} round={1} bucketLookups/op={2} pickupReads/op={3}", name,
                        trial, bucketLookups / iterations, PickupObjectDatabase.reads / iterations);
                Check(hits == iterations, name);
#if !BASELINE
                Check(!requireZero || bytes == 0, name + " allocated");
#endif
            }
        }

        static void Leases()
        {
            var pool = new ReceivedPacketPool();
            var held = new List<ReceivedPacket>();
            foreach (int size in new[] { 1, 64, 65, 129, 257, 513, 1025, 1200, 1201 })
            {
                var packet = pool.Rent(size);
                packet.buffer[0] = (byte)held.Count;
                packet.connectionToken = 45;
                packet.receivePumpSerial = 19;
                packet.lane = 2;
                packet.peer = new PeerHandle { id = 3 };
                held.Add(packet);
            }
            held[7].Release();
            var next = pool.Rent(1072);
            Check(next.connectionToken == 0 && next.receivePumpSerial == 0 && next.lane == 0 && !next.peer.IsValid, "lease generation");
            next.buffer[0] = 99;
            Check(held[6].buffer[0] == 6, "A survives reuse of B");
            next.Release();
            for (int index = 0; index < held.Count; index++)
            {
                if (index == 7) continue;
                Check(held[index].buffer[0] == index, "cross-bucket overwrite");
                held[index].Release();
            }
#if !BASELINE
            var text = new System.Text.StringBuilder();
            pool.AppendPressure(text);
            Check(text.ToString().Contains("64:2/2") && text.ToString().Contains("1200:2/2")
                && text.ToString().Contains("128:1/1"), "per bucket peak/misses");
            var burst = new ReceivedPacket[33];
            for (int pass = 0; pass < 2; pass++)
            {
                for (int index = 0; index < burst.Length; index++) burst[index] = pool.Rent(1072);
                foreach (var packet in burst) packet.Release();
            }
            text.Clear(); pool.AppendPressure(text);
            Check(text.ToString().Contains("1200:33/34"), "discarded buffers are not live");
#endif
            next = pool.Rent(64);
            pool.Close();
            Check(next.Owner.IsClosed && next.buffer != null, "disconnect while deferred");
            next.Release();
            Check(next.Owner == null && next.buffer == null, "late release");
        }

        static readonly SteamNetworking.Incoming incoming = new SteamNetworking.Incoming {
            Peer = new CSteamID(76561198000000002UL), Payload = new byte[1072] };
        static void Legacy()
        {
            SteamNetworking.Reset();
            var inbox = SteamNetworking.Inbox[0];
            using (var transport = new SteamP2PTransport())
            {
                transport.Listen();
                transport.Clock = delegate { return 16.25; };
                transport.Authorize = id => id == "76561198000000002";
                ReceivedPacket first, second;
                inbox.Enqueue(new SteamNetworking.Incoming { Payload = new byte[8] });
                Check(transport.Receive(out first) == ReceiveResult.Rejected && first == null, "zero sender");
                inbox.Enqueue(new SteamNetworking.Incoming { Peer = new CSteamID(2001), Payload = new byte[8] });
                Check(transport.Receive(out first) == ReceiveResult.Rejected && first == null && SteamNetworking.Closed[0] == 2001, "unauthorized sender");
#if !BASELINE
                var pressure = new System.Text.StringBuilder();
                transport.AppendReceivePressure(pressure);
                Check(pressure.ToString().Contains("64:1/1"), "rejections release immediately");
#endif
                inbox.Enqueue(incoming);
                incoming.Payload[0] = 55;
                Check(transport.Receive(out first) == ReceiveResult.Packet && first.sender == null && first.peer.IsValid
                    && first.receivedAt == 16.25 && first.count == 1072 && first.offset == 0, "physical metadata");
                var original = first.peer;
                SteamPacket lobby;
                inbox.Enqueue(incoming);
                incoming.Payload[0] = 77;
                Check(transport.TryReceiveSteam(out lobby) && lobby.buffer.Length == 1072 && lobby.senderSteamId == "76561198000000002", "lobby owns exact length");
                inbox.Enqueue(incoming);
                incoming.Payload[0] = 99;
                Check(transport.Receive(out second) == ReceiveResult.Packet && second.buffer[0] == 99 && original.Equals(second.peer), "same sender");
                second.Release();
                transport.Close(original, DisconnectReason.RemoteClose);
                inbox.Enqueue(incoming);
                Check(transport.Receive(out second) == ReceiveResult.Packet && !original.Equals(second.peer)
                    && transport.SteamIdOf(original) == "" && transport.PhysicalReceives == 6, "reconnect and accounting");
                Check(first.buffer[0] == 55 && lobby.buffer[0] == 77, "delayed processing and lobby independence");
                first.Release();
                transport.CloseAll(DisconnectReason.LocalClose);
#if !BASELINE
                Check(second.Owner.IsClosed, "old pool invalidated");
#endif
                second.Release();
                Check(transport.Listen(), "reopen");
                inbox.Enqueue(incoming);
                Check(transport.Receive(out first) == ReceiveResult.Packet, "new generation");
#if !BASELINE
                Check(!first.Owner.IsClosed, "new pool live");
#endif
                first.Release();
            }
        }

        sealed class Peer
        {
            public int assignedSlot = 1, remoteGunId;
            public uint originBinding = 5;
            public float lastRx;
            public bool recoveryRequired, hostResumeRequired, transportRecoveryPending;
        }
        readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        readonly PeerHandle address = new PeerHandle { id = 9 };
        PeerHandle manualPeer;
        bool sessionStarted = true, IsClient;
        Guid wireSessionId = Guid.NewGuid();
        uint currentEnvelopeBinding = 5, sessionEpoch = 7;
        int hostFloorCounter = 2, myFloor = 2;
        EtgMultiplayerPlugin worldReplayOrigin { get { return this; } }
        void EnterRecoveryEnvelope(uint value) { currentEnvelopeBinding = value; }
        void RestoreRecoveryEnvelope(uint value) { currentEnvelopeBinding = value; }
        bool enqueueDuringDrain, throwDuringDrain;
        int delivered;
        readonly byte[] offering = new byte[] { 0, 0, 0, 0, CrestOfferingWire.Message };
        void ProcessReceivedCrestOffering(byte[] packet, PeerHandle from)
        {
            Check(packet == offering && address.Equals(from) && currentEnvelopeBinding == 5, "delivery identity");
            delivered++;
            if (enqueueDuringDrain) QueueRecoveryReceive(packet, from);
            if (throwDuringDrain) throw new ApplicationException();
        }
        void ProcessReceivedNpcTradeRequest(byte[] packet, PeerHandle from) { throw new NotSupportedException(); }
        void ProcessReceivedNpcTradeReply(byte[] packet) { delivered++; }
        void ProcessReceivedNpcOxSource(byte[] packet) { throw new NotSupportedException(); }

        void Recovery()
        {
            QueueRecoveryReceive(offering, address);
            Check(recoveryReceiveQueue.Count == 0, "unknown origin");
            peers[address] = new Peer();
            for (int reason = 0; reason < 9; reason++)
            {
                IsClient = reason == 7;
                QueueRecoveryReceive(reason == 0 ? new byte[] { 0, 0, 0, 0, NpcOxSourceWire.Message } : offering, address);
                switch (reason)
                {
                    case 0: hostFloorCounter++; break;
                    case 1: sessionEpoch++; break;
                    case 2: wireSessionId = Guid.NewGuid(); break;
                    case 3: peers[address].originBinding++; break;
                    case 4: peers[address] = new Peer(); break;
                    case 5: IsClient = true; manualPeer = address; break;
                    case 6: sessionStarted = false; break;
                    case 7: manualPeer = default(PeerHandle); break;
                    case 8: peers.Clear(); break;
                }
                TickRecoveryReceive();
                Check(delivered == 0 && recoveryReceiveQueue.Count == 0, "invalid recovery " + reason);
                peers[address] = new Peer(); sessionStarted = true;
            }
            enqueueDuringDrain = true;
            QueueRecoveryReceive(offering, address);
            currentEnvelopeBinding = 11;
            TickRecoveryReceive();
            Check(delivered == 1 && recoveryReceiveQueue.Count == 1 && currentEnvelopeBinding == 11, "bounded drain");
            throwDuringDrain = true; enqueueDuringDrain = false;
            try { TickRecoveryReceive(); } catch (ApplicationException) { }
            Check(delivered == 2 && currentEnvelopeBinding == 11, "binding after exception");
            throwDuringDrain = false; IsClient = true; manualPeer = address;
            QueueRecoveryReceive(new byte[] { 0, 0, 0, 0, MsgNpcTradeReply }, address);
            myFloor++;
            TickRecoveryReceive();
            Check(delivered == 3, "run scoped client reply");
            QueueRecoveryReceive(offering, address);
            recoveryReceiveQueue.Clear();
            TickRecoveryReceive();
            Check(delivered == 3, "clear");
        }

        bool verboseLogs, perfReportAlways;
        LinkState link;
        readonly ConfigEntry<float> cfgLogInterval = new ConfigEntry<float> { Value = 5 };
        int logs, snapshots, descriptions;
        void LogBoth(string message) { logs++; }
        void LogDiagnosticSnapshot() { snapshots++; }
        string DescribePeerLinks() { descriptions++; return "peers"; }

        void Diagnostics()
        {
            TickLog(0); TickLog(1);
            Check(logs == 1 && descriptions == 1 && snapshots == 0, "ordinary first and suppressed samples");
            link = LinkState.Online; TickLog(0);
            Check(logs == 2 && snapshots == 0, "changed link");
            verboseLogs = true; TickLog(30); TickLog(1);
            Check(logs == 3 && snapshots == 1, "verbose cadence");
            verboseLogs = false; perfReportAlways = true; TickLog(4);
            Check(logs == 4 && snapshots == 2, "forced details");
            perfReportAlways = false;
            var sample = new StatusLogSample();
            LogStatusSample(ref sample, "first", 0, true);
            LogStatusSample(ref sample, "first", 1, true);
            Check(logs == 5, "suppress repeated status");
            LogStatusSample(ref sample, "next", 1, true);
            LogStatusSample(ref sample, "next", 121, true);
            verboseLogs = true; LogStatusSample(ref sample, "next", 122, true);
            verboseLogs = false; LogStatusSample(ref sample, "next", 123, false);
            Check(logs == 9, "change, timeout, verbose and non-repeating statuses");
        }

        public static void Run()
        {
            Leases(); Legacy();
            new EtgMultiplayerPlugin().Recovery();
            new EtgMultiplayerPlugin().TeamBehavior();
            new EtgMultiplayerPlugin().UiBehavior();
            new EtgMultiplayerPlugin().Diagnostics();
            Console.WriteLine("behavior PASS leases/legacy/recovery/team/UI/diagnostics");
            foreach (int depth in new[] { 32, 33, 64, 96, 200 })
            {
                var pool = new ReceivedPacketPool();
                var packets = new ReceivedPacket[depth];
                Measure("pool-" + depth, delegate {
                    for (int index = 0; index < depth; index++) packets[index] = pool.Rent(1072);
                    for (int index = 0; index < depth; index++) packets[index].Release();
                    return packets[depth - 1].Owner == null;
                }, 256, depth == 32);
            }
            using (var transport = new SteamP2PTransport())
            {
                transport.Listen();
                transport.Authorize = id => id == "76561198000000002";
                var peer = transport.HandleFor(incoming.Peer);
                Measure("legacy-1072", delegate {
                    SteamNetworking.Inbox[0].Enqueue(incoming);
                    ReceivedPacket packet;
                    if (transport.Receive(out packet) != ReceiveResult.Packet) return false;
                    bool valid = packet.peer.Equals(peer) && packet.count == 1072 && packet.buffer[0] == 99;
                    packet.Release();
                    return valid;
                });
            }
            var game = new EtgMultiplayerPlugin();
            game.peers[game.address] = new Peer();
            Measure("ticket-dispatch", delegate {
                int before = game.delivered;
                game.QueueRecoveryReceive(game.offering, game.address);
                game.TickRecoveryReceive();
                return game.delivered == before + 1;
            });
            Measure("ticket-reject", delegate {
                int before = game.delivered;
                game.QueueRecoveryReceive(game.offering, game.address);
                game.sessionEpoch++;
                game.TickRecoveryReceive();
                return game.delivered == before && game.recoveryReceiveQueue.Count == 0;
            });
            var projectile = new Projectile();
            Measure("empty-quarantine", () => game.FindNativeReflectionQuarantine(projectile) == null);
            var counts = new Dictionary<byte,long>();
            Measure("bump-scope", delegate {
                Bump(counts, 0x30, 1);
                return counts[0x30] > 0 && WireProtocol.ScopeOf(0x30) == WireProtocol.ScopeFloor;
            });
            var sample = new StatusLogSample();
            game.LogStatusSample(ref sample, "same", 2, true);
            Measure("repeat-log", delegate {
                game.LogStatusSample(ref sample, "same", 3, true);
                return game.logs == 1;
            });
            game.TickLog(0);
            Measure("log-not-due", delegate {
                game.TickLog(0);
                return game.logs == 2 && game.descriptions == 1 && game.snapshots == 0;
            });
            game.TeamMeasurements();
            game.UiMeasurements();
        }
    }
}
