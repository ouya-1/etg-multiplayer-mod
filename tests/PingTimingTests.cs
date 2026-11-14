using System;
using System.Collections.Generic;
using System.Globalization;

namespace EtgMultiplayer
{
    public static class Time
    {
        public static float unscaledTime;
        public static float realtimeSinceStartup;
    }

    public static class Mathf
    {
        public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static int RoundToInt(float value) { return (int)Math.Round(value, MidpointRounding.ToEven); }
    }

    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return new Vector3(); } }
    }

    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public bool Equals(PeerHandle other) { return id == other.id; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return id; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            public int assignedSlot;
            private float measuredRtt = -1f;
            public Action<float> observeRtt;
            public float rttMs
            {
                get { return measuredRtt; }
                set
                {
                    measuredRtt = value;
                    if (observeRtt != null) observeRtt(value);
                }
            }
            public float nextPingAt, lastRttSampleAt, nextPromptReplyAt;
            public uint lastSentStamp, lastPeerStamp, datagramsSentTo;
            public int rttEchoMisses;
            public byte[] heartbeatPacket;
        }

        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private byte mySlot;
        private int myFloor = 1, hostFloorCounter = 1;
        private bool IsClient { get { return mySlot != 0; } }
        private Simulation simulation;
        private bool replying;
        private Peer Connection { get { return peers[new PeerHandle { id = 1 - mySlot }]; } }
        private static int checks, failures;
        private static int PingOffset { get { return PacketSize + HeartbeatDatagramCountSize; } }
        private static int TableOffset { get { return PingOffset + HeartbeatPingSize; } }

        private SendResult SendTo(byte[] data, PeerHandle destination)
        {
            return simulation.Send(mySlot, destination.id, data, replying);
        }

        private void Regular()
        {
            SendHeartbeatTo(new PeerHandle { id = 1 - mySlot }, mySlot, Vector3.zero, 0, 0, 0, 0, 1);
        }

        private void Receive(byte[] data, int source)
        {
            Peer connection = peers[new PeerHandle { id = source }];
            uint previousPending = connection.lastSentStamp;
            replying = true;
            ReceivePing(data, new PeerHandle { id = source }, connection);
            replying = false;
            uint echo = BitConverter.ToUInt32(data, PingOffset + 4);
            if (echo == 0u && previousPending != connection.lastSentStamp) simulation.replyKeptPending = false;
        }

        private byte[] Broadcast()
        {
            BuildPingTable();
            pingTableBroadcastDue = true;
            Regular();
            pingTableBroadcastDue = false;
            return simulation.packets[simulation.packets.Count - 1].data;
        }

        private sealed class Sample
        {
            internal double at;
            internal float rtt;
        }

        private sealed class Packet
        {
            internal int source, destination;
            internal double at;
            internal byte[] data;
            internal bool prompt, dropped;
            internal SendResult result;
            internal uint Stamp { get { return BitConverter.ToUInt32(data, PingOffset); } }
            internal uint Echo { get { return BitConverter.ToUInt32(data, PingOffset + 4); } }
        }

        private sealed class Scheduled : IComparable<Scheduled>
        {
            internal double at;
            internal long order;
            internal Action action;
            public int CompareTo(Scheduled other)
            {
                int timeOrder = at.CompareTo(other.at);
                return timeOrder != 0 ? timeOrder : order.CompareTo(other.order);
            }
        }

        private sealed class Simulation
        {
            internal readonly EtgMultiplayerPlugin[] nodes = new EtgMultiplayerPlugin[2];
            internal readonly List<Packet> packets = new List<Packet>();
            internal readonly List<Sample>[] samples = { new List<Sample>(), new List<Sample>() };
            internal readonly SortedSet<Scheduled> queue = new SortedSet<Scheduled>();
            internal double now, oneWayMs, frameMs;
            internal bool replyKeptPending = true;
            internal Func<Packet, bool> drop;
            internal Func<Packet, SendResult> sendOutcome;
            private long sequence;

            internal Simulation(double rtt, int framesPerSecond)
            {
                oneWayMs = rtt / 2d;
                frameMs = framesPerSecond == 0 ? 0d : 1000d / framesPerSecond;
                for (int slot = 0; slot < 2; slot++)
                {
                    int endpoint = slot;
                    nodes[slot] = new EtgMultiplayerPlugin { mySlot = (byte)slot, simulation = this };
                    nodes[slot].peers.Add(new PeerHandle { id = 1 - slot }, new Peer { assignedSlot = 1 - slot });
                    nodes[slot].Connection.observeRtt = delegate(float value) { samples[endpoint].Add(new Sample { at = now, rtt = value }); };
                }
            }

            internal void Clock(int slot)
            {
                double origin = slot == 0 ? 10d : 113d;
                Time.realtimeSinceStartup = (float)(origin + now / 1000d);
                double phase = slot == 0 ? 0d : frameMs / 2d;
                double frameStart = frameMs == 0d ? now : Math.Floor((now - phase) / frameMs + 0.0000001d) * frameMs + phase;
                Time.unscaledTime = (float)(origin + frameStart / 1000d);
            }

            internal double OnFrame(double at, int slot)
            {
                if (frameMs == 0d) return at;
                double phase = slot == 0 ? 0d : frameMs / 2d;
                return Math.Ceiling((at - phase) / frameMs - 0.0000001d) * frameMs + phase;
            }

            internal void Schedule(double at, Action action)
            {
                queue.Add(new Scheduled { at = at, order = sequence++, action = action });
            }

            internal void Heartbeats(double interval, double clientOffset, double duration)
            {
                for (int slot = 0; slot < 2; slot++)
                {
                    int endpoint = slot;
                    double previous = -1d;
                    for (int tick = 0; ; tick++)
                    {
                        double at = OnFrame(tick * interval + (slot == 0 ? 0d : clientOffset), slot);
                        if (at > duration) break;
                        if (Math.Abs(at - previous) < 0.001d) continue;
                        previous = at;
                        Schedule(at, delegate { Clock(endpoint); nodes[endpoint].Regular(); });
                    }
                }
            }

            internal SendResult Send(int source, int destination, byte[] data, bool prompt)
            {
                Packet packet = new Packet { source = source, destination = destination, at = now, data = (byte[])data.Clone(), prompt = prompt };
                packets.Add(packet);
                packet.result = sendOutcome == null ? SendResult.Sent : sendOutcome(packet);
                packet.dropped = (packet.result != SendResult.Sent && packet.result != SendResult.BufferConsumed) || (drop != null && drop(packet));
                if (!packet.dropped) Deliver(packet, OnFrame(now + oneWayMs, destination));
                return packet.result;
            }

            internal void Deliver(Packet packet, double at)
            {
                Schedule(at, delegate { Clock(packet.destination); nodes[packet.destination].Receive(packet.data, packet.source); });
            }

            internal void Run(double until)
            {
                while (queue.Count > 0 && queue.Min.at <= until + 0.0000001d)
                {
                    Scheduled scheduled = queue.Min;
                    queue.Remove(scheduled);
                    now = scheduled.at;
                    scheduled.action();
                }
                now = until;
            }

            internal List<Packet> Probes(int slot)
            {
                return packets.FindAll(delegate(Packet packet) { return packet.source == slot && !packet.prompt && packet.Stamp != 0u; });
            }
        }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }

        private static bool Near(double actual, double expected, double tolerance)
        {
            return Math.Abs(actual - expected) <= tolerance;
        }

        private static void CadenceCase(double rtt, double interval, double offset, int fps)
        {
            string name = "cadence/rtt=" + rtt + "/hb=" + interval.ToString("F3") + "/offset=" + offset.ToString("F3") + "/fps=" + fps;
            Simulation simulation = new Simulation(rtt, fps);
            simulation.Heartbeats(interval, offset, 8000d);
            simulation.Run(8000d + rtt + 2d * simulation.frameMs + 10d);
            int requests = 0, replies = 0;
            bool pureReplies = true, noPiggyback = true;
            foreach (Packet packet in simulation.packets)
            {
                if (packet.prompt)
                {
                    replies++;
                    pureReplies &= packet.Stamp == 0u && packet.Echo != 0u;
                }
                else
                {
                    if (packet.Stamp != 0u) requests++;
                    noPiggyback &= packet.Echo == 0u;
                }
            }
            Check(pureReplies && noPiggyback && requests == replies, name + "/one-pure-reply-per-probe");
            Check(simulation.replyKeptPending, name + "/reply-preserves-own-inflight");
            double tolerance = 2d * simulation.frameMs + 1d;
            for (int slot = 0; slot < 2; slot++)
            {
                List<Sample> samples = simulation.samples[slot];
                bool bounded = samples.Count >= 6;
                double minimum = double.MaxValue, maximum = 0d, maximumGap = 0d;
                for (int index = 0; index < samples.Count; index++)
                {
                    minimum = Math.Min(minimum, samples[index].rtt);
                    maximum = Math.Max(maximum, samples[index].rtt);
                    bounded &= samples[index].rtt >= rtt - 1d && samples[index].rtt <= rtt + tolerance;
                    if (index > 0) maximumGap = Math.Max(maximumGap, samples[index].at - samples[index - 1].at);
                }
                Check(bounded, name + "/peer=" + slot + "/rtt-in-network-plus-frame-bound");
                Check(samples.Count >= 6 && maximumGap <= 1000d + interval + 3d * simulation.frameMs + 2d,
                    name + "/peer=" + slot + "/no-sample-starvation");
                List<Packet> probes = simulation.Probes(slot);
                bool paced = probes.Count >= 6 && probes.Count <= 9;
                for (int index = 1; index < probes.Count; index++) paced &= probes[index].at - probes[index - 1].at >= 999d;
                Check(paced, name + "/peer=" + slot + "/one-probe-per-second");
                Console.WriteLine("OBS " + name + "/peer=" + slot + " samples=" + samples.Count + " rtt=" +
                    (samples.Count == 0 ? "unknown" : minimum.ToString("F2") + ".." + maximum.ToString("F2")) +
                    " maxGapMs=" + maximumGap.ToString("F2") + " toleranceMs=" + tolerance.ToString("F2"));
            }
        }

        private static void LossCase(bool loseReply)
        {
            string name = loseReply ? "loss/reply" : "loss/request";
            Simulation simulation = new Simulation(60d, 0);
            bool dropped = false;
            simulation.drop = delegate(Packet packet)
            {
                bool target = loseReply ? packet.source == 1 && packet.prompt : packet.source == 0 && !packet.prompt && packet.Stamp != 0u;
                if (!dropped && target) { dropped = true; return true; }
                return false;
            };
            simulation.Heartbeats(1000d / 60d, 0d, 12000d);
            simulation.Run(12070d);
            List<Packet> probes = simulation.Probes(0);
            Check(dropped && probes.Count >= 2 && probes[1].at - probes[0].at >= 5000d && probes[1].at - probes[0].at <= 5020d,
                name + "/single-inflight-until-five-second-timeout");
            Check(simulation.samples[0].Count >= 6 && simulation.samples[0][0].at >= 5060d &&
                simulation.samples[0][0].at <= 5080d && Near(simulation.nodes[0].Connection.rttMs, 60d, 1d), name + "/recovers-after-timeout");
            Check(simulation.samples[1].Count >= 10 && Near(simulation.nodes[1].Connection.rttMs, 60d, 1d), name + "/other-peer-not-starved");
        }

        private static void EchoCases()
        {
            Simulation simulation = new Simulation(60d, 0);
            simulation.Clock(0);
            simulation.nodes[0].Regular();
            simulation.Run(70d);
            Peer connection = simulation.nodes[0].Connection;
            Packet firstReply = simulation.packets.Find(delegate(Packet packet) { return packet.prompt && packet.source == 1; });
            float firstSample = connection.rttMs, firstAge = connection.lastRttSampleAt;
            Check(Near(firstSample, 60d, 1d) && connection.lastSentStamp == 0u, "echo/accepted-once-clears-inflight");
            simulation.Deliver(firstReply, 260d);
            simulation.Run(270d);
            Check(connection.rttMs == firstSample && connection.lastRttSampleAt == firstAge && simulation.samples[0].Count == 1,
                "echo/duplicate-does-not-smooth-or-refresh-age");
            simulation.oneWayMs = 150d;
            simulation.Run(1000d);
            simulation.Clock(0);
            simulation.nodes[0].Regular();
            uint pending = connection.lastSentStamp;
            simulation.Deliver(firstReply, 1010d);
            simulation.Run(1020d);
            Check(connection.lastSentStamp == pending && connection.rttMs == firstSample && connection.lastRttSampleAt == firstAge,
                "echo/old-echo-cannot-consume-new-inflight");
            simulation.Run(1310d);
            Check(Near(connection.rttMs, firstSample + (300f - firstSample) * 0.3f, 1d) && connection.lastRttSampleAt > firstAge,
                "echo/fresh-sample-smooths-once");
            Packet secondReply = simulation.packets.FindLast(delegate(Packet packet) { return packet.prompt && packet.source == 1; });
            float secondSample = connection.rttMs, secondAge = connection.lastRttSampleAt;
            simulation.Deliver(secondReply, 1600d);
            simulation.Run(1610d);
            Check(connection.rttMs == secondSample && connection.lastRttSampleAt == secondAge && simulation.samples[0].Count == 2,
                "echo/repeated-new-echo-keeps-smoothing-and-age");
        }

        private static void ExpiryCases()
        {
            Simulation simulation = new Simulation(60d, 0);
            simulation.Clock(0);
            simulation.nodes[0].Regular();
            simulation.Run(70d);
            simulation.Clock(0);
            simulation.nodes[0].BuildPingTable();
            Check(Near(simulation.nodes[0].heartbeatPingTable[1], 60d, 1d), "expiry/fresh-table-known");
            simulation.Run(14960d);
            simulation.Clock(0);
            simulation.nodes[0].BuildPingTable();
            Check(simulation.nodes[0].heartbeatPingTable[1] != PingUnknown, "expiry/sample-within-fifteen-seconds-known");
            simulation.Run(15160d);
            simulation.Clock(0);
            simulation.oneWayMs = 150d;
            byte[] stale = simulation.nodes[0].Broadcast();
            Check((stale[TableOffset] & PingTableFlag) != 0 && BitConverter.ToUInt16(stale, TableOffset + 3) == PingUnknown,
                "expiry/stale-sample-broadcasts-unknown");
            simulation.Run(15470d);
            Check(Near(simulation.nodes[0].Connection.rttMs, 300d, 1d), "expiry/recovery-reseeds-instead-of-smoothing-old-rtt");
            simulation.Clock(0);
            byte[] restored = simulation.nodes[0].Broadcast();
            Check(Near(BitConverter.ToUInt16(restored, TableOffset + 3), 300d, 1d) &&
                BitConverter.ToUInt16(restored, TableOffset + 1) == PingUnknown &&
                BitConverter.ToUInt16(restored, TableOffset + 5) == PingUnknown,
                "expiry/recovered-broadcast-known-empty-slots-unknown");
        }

        private static void ReplyCases()
        {
            Simulation simulation = new Simulation(60d, 0);
            EtgMultiplayerPlugin host = simulation.nodes[0];
            host.Connection.lastPeerStamp = 777u;
            byte[] ordinary = new byte[PacketSize + HeartbeatDatagramCountSize + HeartbeatPingSize + HeartbeatPingTableSize];
            FillHeartbeatPacket(ordinary, 1, Vector3.zero, 0, 0, 0, 0, 1, 0u, 0u, 0u, 0, host.heartbeatPingTable);
            simulation.Clock(0);
            host.Receive(ordinary, 1);
            Check(host.Connection.lastPeerStamp == 0u && simulation.packets.Count == 0, "reply/zero-stamp-clears-old-request-and-never-replies");

            simulation = new Simulation(60d, 0);
            simulation.Clock(0);
            simulation.nodes[0].Regular();
            uint hostPending = simulation.nodes[0].Connection.lastSentStamp;
            simulation.Run(10d);
            simulation.Clock(1);
            simulation.nodes[1].Regular();
            uint clientPending = simulation.nodes[1].Connection.lastSentStamp;
            float hostNext = simulation.nodes[0].Connection.nextPingAt, clientNext = simulation.nodes[1].Connection.nextPingAt;
            simulation.Run(40d);
            Check(simulation.nodes[0].Connection.lastSentStamp == hostPending && simulation.nodes[1].Connection.lastSentStamp == clientPending &&
                simulation.nodes[0].Connection.nextPingAt == hostNext && simulation.nodes[1].Connection.nextPingAt == clientNext,
                "reply/crossed-probes-preserve-pending-and-next-probe-deadline");
            Check(simulation.packets.Count == 4 && simulation.packets[2].Stamp == 0u && simulation.packets[2].Echo == hostPending &&
                simulation.packets[3].Stamp == 0u && simulation.packets[3].Echo == clientPending,
                "reply/crossed-probes-produce-only-zero-stamp-echoes");
            simulation.Run(100d);
            Check(simulation.packets.Count == 4 && simulation.nodes[0].Connection.lastSentStamp == 0u &&
                simulation.nodes[1].Connection.lastSentStamp == 0u, "reply/echoes-do-not-trigger-another-reply");
        }

        private static void TimeoutBoundaryCases()
        {
            Simulation simulation = new Simulation(60d, 0);
            simulation.drop = delegate(Packet packet) { return true; };
            simulation.Clock(0);
            simulation.nodes[0].Regular();
            Peer connection = simulation.nodes[0].Connection;
            uint original = connection.lastSentStamp;
            foreach (double at in new double[] { 999d, 1000d, 4999d })
            {
                simulation.Run(at);
                simulation.Clock(0);
                simulation.nodes[0].Regular();
            }
            Check(connection.lastSentStamp == original && simulation.Probes(0).Count == 1, "timeout/no-replacement-before-five-seconds");
            simulation.Run(5000d);
            simulation.Clock(0);
            simulation.nodes[0].Regular();
            uint replacement = connection.lastSentStamp;
            Check(replacement != original && simulation.Probes(0).Count == 2, "timeout/replacement-at-five-seconds");
            simulation.nodes[0].NoteHeartbeatPing(connection, 0u, original, NowStampMs());
            Check(connection.lastSentStamp == replacement && connection.rttMs < 0f, "timeout/late-original-echo-cannot-consume-replacement");
            simulation.Run(10001d);
            simulation.Clock(0);
            simulation.nodes[0].NoteHeartbeatPing(connection, 0u, replacement, NowStampMs());
            Check(connection.lastSentStamp == 0u && connection.rttMs < 0f && connection.lastRttSampleAt == 0f,
                "timeout/over-age-matching-echo-clears-without-sampling");
        }

        private static void SendResultCases()
        {
            foreach (SendResult outcome in new SendResult[] { SendResult.WouldBlock, SendResult.NotConnected, SendResult.Dropped, SendResult.Failed, SendResult.InvalidPacket })
            {
                Simulation simulation = new Simulation(60d, 0);
                Peer connection = simulation.nodes[0].Connection;
                connection.nextPingAt = 9f;
                simulation.sendOutcome = delegate(Packet packet) { return outcome; };
                simulation.Clock(0);
                simulation.nodes[0].Regular();
                Check(simulation.packets[0].Stamp != 0u && simulation.packets[0].result == outcome && simulation.queue.Count == 0,
                    "send/" + outcome + "/probe-attempt-not-delivered");
                Check(connection.lastSentStamp == 0u && connection.nextPingAt == 9f,
                    "send/" + outcome + "/no-inflight-or-deadline-registration");
                simulation.Run(10d);
                simulation.sendOutcome = null;
                simulation.Clock(0);
                simulation.nodes[0].Regular();
                Packet retry = simulation.packets[1];
                Check(retry.Stamp != 0u && retry.Stamp != simulation.packets[0].Stamp && connection.lastSentStamp == retry.Stamp &&
                    connection.nextPingAt == Time.unscaledTime + 1f, "send/" + outcome + "/next-heartbeat-can-probe-immediately");
                simulation.Run(80d);
                Check(simulation.samples[0].Count == 1 && Near(connection.rttMs, 60d, 1d), "send/" + outcome + "/retry-produces-real-rtt");
            }
            foreach (SendResult outcome in new SendResult[] { SendResult.Sent, SendResult.BufferConsumed })
            {
                Simulation simulation = new Simulation(60d, 0);
                Peer connection = simulation.nodes[0].Connection;
                connection.nextPingAt = 9f;
                bool registeredEarly = false;
                simulation.sendOutcome = delegate(Packet packet)
                {
                    if (packet.source == 0) registeredEarly |= connection.lastSentStamp != 0u || connection.nextPingAt != 9f;
                    return outcome;
                };
                simulation.Clock(0);
                simulation.nodes[0].Regular();
                Check(!registeredEarly && connection.lastSentStamp == simulation.packets[0].Stamp && connection.lastSentStamp != 0u &&
                    connection.nextPingAt == Time.unscaledTime + 1f, "send/" + outcome + "/registers-only-after-transport-accepts");
                simulation.Run(70d);
                Check(simulation.samples[0].Count == 1 && Near(connection.rttMs, 60d, 1d) && connection.lastSentStamp == 0u,
                    "send/" + outcome + "/accepted-probe-samples-and-clears");
            }
            Simulation expired = new Simulation(60d, 0);
            Peer pending = expired.nodes[0].Connection;
            pending.lastSentStamp = 4000u;
            pending.nextPingAt = 9f;
            expired.sendOutcome = delegate(Packet packet) { return SendResult.WouldBlock; };
            expired.Clock(0);
            expired.nodes[0].Regular();
            Check(pending.lastSentStamp == 4000u && pending.nextPingAt == 9f, "send/expired-probe-rejection-preserves-prior-state");
            expired.sendOutcome = null;
            expired.Run(10d);
            expired.Clock(0);
            expired.nodes[0].Regular();
            Check(pending.lastSentStamp == expired.packets[1].Stamp && pending.lastSentStamp != 4000u,
                "send/expired-probe-next-heartbeat-retries");
        }

        private static void ReconnectResetCase()
        {
            Simulation simulation = new Simulation(60d, 0);
            EtgMultiplayerPlugin host = simulation.nodes[0];
            Peer retained = host.Connection;
            Action<float> observer = retained.observeRtt;
            retained.observeRtt = null;
            retained.lastSentStamp = 9990u;
            retained.lastPeerStamp = 8880u;
            retained.rttMs = 450f;
            retained.lastRttSampleAt = 9.9f;
            retained.nextPingAt = 100f;
            retained.rttEchoMisses = 7;
            retained.observeRtt = observer;
            simulation.Clock(0);
            host.DiscardConnectionWork(null);
            host.DiscardConnectionWork(retained);
            Check(object.ReferenceEquals(retained, host.Connection) && retained.lastSentStamp == 0u && retained.lastPeerStamp == 0u &&
                retained.rttMs == -1f && retained.lastRttSampleAt == 0f && retained.nextPingAt == 0f && retained.rttEchoMisses == 0,
                "reconnect/reset-prefix-clears-all-six-ping-fields-on-retained-peer");
            host.BuildPingTable();
            Check(host.heartbeatPingTable[1] == PingUnknown, "reconnect/reset-prefix-prevents-old-rtt-broadcast");
            simulation.samples[0].Clear();
            host.NoteHeartbeatPing(retained, 0u, 9990u, NowStampMs());
            Check(retained.rttMs < 0f && retained.lastSentStamp == 0u && retained.lastRttSampleAt == 0f && simulation.samples[0].Count == 0,
                "reconnect/old-echo-cannot-seed-new-connection");
            host.PromptHeartbeatReply(new PeerHandle { id = 1 }, retained);
            Check(simulation.packets.Count == 0, "reconnect/reset-prefix-does-not-reply-to-old-peer-stamp");
            host.Regular();
            Check(simulation.packets[simulation.packets.Count - 1].Stamp != 0u && retained.lastSentStamp == NowStampMs(),
                "reconnect/retained-peer-can-probe-without-old-deadline");
            simulation.Run(70d);
            Check(simulation.samples[0].Count == 1 && Near(retained.rttMs, 60d, 1d) && retained.lastRttSampleAt > 0f,
                "reconnect/first-new-rtt-reseeds-instead-of-smoothing-old-value");
        }

        private static void FrozenFrameCase()
        {
            Simulation simulation = new Simulation(60d, 0);
            Time.unscaledTime = 10f;
            Time.realtimeSinceStartup = 10.010f;
            uint first = NowStampMs();
            simulation.nodes[0].Regular();
            Time.realtimeSinceStartup = 10.070f;
            uint second = NowStampMs();
            simulation.nodes[0].NoteHeartbeatPing(simulation.nodes[0].Connection, 0u, first, second);
            Check(Time.unscaledTime == 10f && Near(unchecked(second - first), 60d, 1d), "clock/realtime-advances-inside-frozen-frame");
            Check(Near(simulation.nodes[0].Connection.rttMs, 60d, 1d), "clock/frozen-frame-rtt-is-not-zero");
        }

        public static int RunPingTimingCases()
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            Console.WriteLine("MODEL deterministic priority queue; per-endpoint clocks; frame receive quantization; no Unity/Steam execution; no WINDOW pairing.");
            Console.WriteLine("OBSERVATION rttMs setter records product assignments after peer construction; independent of lastRttSampleAt.");
            Console.WriteLine("SCOPE DiscardConnectionWork executes only the real prefix before loadedFloor reset; remaining connection cleanup is not tested here.");
            Console.WriteLine("BOUNDS exact delivery: RTT +/-1ms; 30/60fps: network RTT -1ms .. network RTT + two frames +1ms.");
            foreach (double interval in new double[] { 1000d, 50d, 1000d / 60d })
                foreach (double offset in new double[] { 0d, interval / 2d })
                    foreach (int fps in new int[] { 0, 30, 60 }) CadenceCase(60d, interval, offset, fps);
            CadenceCase(60d, 1000d, 700d, 0);
            CadenceCase(60d, 1000d, 300d, 0);
            foreach (double rtt in new double[] { 300d, 600d })
            {
                foreach (double interval in new double[] { 1000d, 50d, 1000d / 60d })
                    foreach (double offset in new double[] { 0d, interval / 2d }) CadenceCase(rtt, interval, offset, 0);
                foreach (int fps in new int[] { 30, 60 }) CadenceCase(rtt, 1000d / 60d, 0d, fps);
            }
            LossCase(false);
            LossCase(true);
            EchoCases();
            ExpiryCases();
            ReplyCases();
            TimeoutBoundaryCases();
            SendResultCases();
            ReconnectResetCase();
            FrozenFrameCase();
            Console.WriteLine("PING-TIMING " + (failures == 0 ? "PASS" : "FAIL") + " checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }

    public static class PingTimingProgram
    {
        public static int Main() { return EtgMultiplayerPlugin.RunPingTimingCases(); }
    }
}
