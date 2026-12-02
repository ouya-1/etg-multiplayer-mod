using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public enum SendResult { Sent, BufferConsumed, WouldBlock }
    // Only time, vectors, peer storage and the transport boundary are substitutes.
    // The receiver, relay, accounting, RTT, reply writer and ping table are product slices.
    public static class Time
    {
        public static float unscaledTime;
        public static float realtimeSinceStartup { get { return unscaledTime; } }
    }
    public struct Vector2
    {
        public float x, y;
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator /(Vector2 v, float n) { return new Vector2 { x = v.x / n, y = v.y / n }; }
        public static implicit operator Vector2(Vector3 v) { return new Vector2 { x = v.x, y = v.y }; }
        public static Vector2 ClampMagnitude(Vector2 v, float n) { throw new NotSupportedException("Pose path"); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
    }
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public bool Equals(PeerHandle other) { return id == other.id; }
        public override bool Equals(object obj) { return obj is PeerHandle && Equals((PeerHandle)obj); }
        public override int GetHashCode() { return id; }
    }
    public sealed class PositionSampleHistory
    {
        public static bool IsSeqNewer(uint a, uint b) { throw new NotSupportedException("Pose path"); }
        public void Add(float x, float y, float time, uint seq) { throw new NotSupportedException("Pose path"); }
    }

    public partial class HeartbeatRelayProbe
    {
        private sealed class Peer
        {
            public int assignedSlot, rttEchoMisses;
            public byte claimedSlot, clipIndex, clipFrame;
            public ushort floor;
            public PeerHandle handle;
            public bool hasPos, hasPoseSeq, flipX, remoteBodyHidden, remoteStealthed, remoteAltCostume, remoteMetalSkin, remotePetting;
            public float lastRx, lastPacketTime, poseUpdatedAt, rttMs, sprLocalX, nextPingAt, lastRttSampleAt;
            public Vector2 velocity;
            public Vector3 prevNetPos, netPos, lastPos;
            public uint poseSeq, originBinding, peerDatagramsSent, peerDatagramsDecoded;
            public uint datagramSentBase, datagramDecodedBase, datagramBaselineEpoch, datagramBaselineBinding;
            public bool hasDatagramBaseline;
            public uint lastPeerStamp, lastSentStamp, datagramsSentTo;
            public byte[] heartbeatPacket;
            public PositionSampleHistory history = new PositionSampleHistory();
        }
        private bool IsClient;
        private byte mySlot;
        private int myFloor, hostFloorCounter;
        private uint sessionEpoch = 7;
        private long barePoseRejects, stalePlayerStateRejects, positionPacketsIn;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly List<KeyValuePair<PeerHandle, byte[]>> sent = new List<KeyValuePair<PeerHandle, byte[]>>();
        private static readonly PeerHandle A = new PeerHandle { id = 1 }, B = new PeerHandle { id = 2 }, C = new PeerHandle { id = 3 };
        private static int checks, failures;
        private static void HandleIdentityAnnouncement(byte[] data, PeerHandle origin) { throw new NotSupportedException("Identity path"); }
        private static void LogPoseAvailability(Peer p, bool available, string reason, uint seq) { throw new NotSupportedException("Pose path"); }
        private static float SampleArrivalTime() { return Time.unscaledTime; }
        private bool verboseLogs = false;
        private static void LogBoth(string message) { }
        private SendResult SendTo(byte[] packet, PeerHandle to)
        {
            sent.Add(new KeyValuePair<PeerHandle, byte[]>(to, (byte[])packet.Clone()));
            peers[to].datagramsSentTo++; // successful send boundary; no networking in this suite
            return SendResult.Sent;
        }
        private static void Check(bool ok, string name)
        {
            checks++;
            if (!ok) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static Peer Link(int slot, bool baseline)
        {
            return new Peer { assignedSlot = slot, originBinding = 11, peerDatagramsSent = 100,
                peerDatagramsDecoded = 90, datagramSentBase = 80, datagramDecodedBase = 70,
                hasDatagramBaseline = baseline, datagramBaselineEpoch = 7, datagramBaselineBinding = 11,
                lastPeerStamp = 800, lastSentStamp = 900, rttMs = 80, rttEchoMisses = 2, datagramsSentTo = 50 };
        }
        private static Peer Pose(int slot)
        {
            return new Peer { assignedSlot = slot, lastRx = 4, hasPos = true, hasPoseSeq = true,
                poseSeq = 12, lastPacketTime = 0.2f, poseUpdatedAt = 0.2f, rttMs = 55,
                netPos = new Vector3(37, 58, 9), prevNetPos = new Vector3(36, 57, 8), lastPos = new Vector3(37, 58, 9) };
        }
        private static HeartbeatRelayProbe New(bool client, bool baseline)
        {
            HeartbeatRelayProbe p = new HeartbeatRelayProbe { IsClient = client, mySlot = client ? (byte)2 : (byte)0 };
            if (client)
            {
                p.peers[A] = Link(0, baseline); // Star topology: C has no B connection.
                p.remotePlayers[0] = Pose(0);
                p.remotePlayers[1] = Pose(1);
            }
            else
            {
                p.peers[B] = Link(1, baseline); p.peers[C] = Link(2, baseline);
                p.remotePlayers[1] = Pose(1); p.remotePlayers[2] = Pose(2);
            }
            return p;
        }
        private static byte[] Packet(int size, byte slot)
        {
            byte[] packet = new byte[PacketSize + HeartbeatDatagramCountSize + HeartbeatPingSize + HeartbeatPingTableSize];
            // Echo deliberately matches C's prior A stamp: a relay must not manufacture an RTT sample.
            FillHeartbeatPacket(packet, slot, Vector3.zero, 0, 0, 0, 0, 0, 900, 333, 900,
                PingTableFlag, new ushort[] { PingUnknown, 31, 47, PingUnknown });
            Array.Resize(ref packet, size);
            return packet;
        }
        private static void CheckPose(Peer p, string label)
        {
            Check(p.hasPos && p.hasPoseSeq && p.poseSeq == 12 && p.lastPacketTime == 0.2f && p.poseUpdatedAt == 0.2f
                && p.netPos.x == 37 && p.netPos.y == 58 && p.netPos.z == 9
                && p.prevNetPos.x == 36 && p.prevNetPos.y == 57 && p.prevNetPos.z == 8
                && p.lastPos.x == 37 && p.lastPos.y == 58 && p.lastPos.z == 9, label);
        }
        private static void CheckRelay(int size, bool baseline)
        {
            Time.unscaledTime = 1;
            HeartbeatRelayProbe host = New(false, true), client = New(true, baseline);
            byte[] packet = Packet(size, 1);
            host.RelayPlayerPacket(packet, 1, B);
            string label = size + "-baseline=" + baseline;
            Check(host.sent.Count == 1 && host.sent[0].Key.Equals(C), "relay-target-" + label);
            byte[] forwarded = host.sent[0].Value;
            Check(!ReferenceEquals(packet, forwarded) && forwarded.Length == size && forwarded[5] == 1 && packet[5] == 1,
                "relay-packet-" + label);
            client.ApplyRemotePlayerPacket(forwarded, forwarded[5], A);
            Peer link = client.peers[A], player = client.remotePlayers[1];
            Check(client.peers.Count == 1 && client.remotePlayers.Count == 2
                && !ReferenceEquals(link, player) && !ReferenceEquals(link, client.remotePlayers[0]), "star-topology-" + label);
            Check(link.peerDatagramsSent == 100 && link.peerDatagramsDecoded == 90, "relay-link-count-" + label);
            Check(link.hasDatagramBaseline == baseline && link.datagramSentBase == 80 && link.datagramDecodedBase == 70
                && link.datagramBaselineEpoch == 7 && link.datagramBaselineBinding == 11 && link.originBinding == 11,
                "relay-link-baseline-" + label);
            Check(link.lastPeerStamp == 800 && link.lastSentStamp == 900 && link.rttMs == 80 && link.rttEchoMisses == 2,
                "relay-link-ping-" + label);
            Check(link.nextPingAt == 0 && link.datagramsSentTo == 50 && link.heartbeatPacket == null && client.sent.Count == 0,
                "relay-no-prompt-" + label);
            Check(player.lastRx == 0 && player.handle.Equals(A) && player.rttMs == 55 && client.remotePlayers[0].lastRx == 4,
                "relay-slot-keepalive-" + label);
            CheckPose(player, "relay-pose-" + label);
            CheckPose(client.remotePlayers[0], "relay-host-pose-" + label);
            Check(client.DisplayedPingMs(1) == -1 && client.DisplayedPingMs(2) == -1, "relay-no-table-" + label);
        }
        private static void CheckDirect(bool clientRole, int size, bool baseline)
        {
            Time.unscaledTime = 1;
            HeartbeatRelayProbe p = New(clientRole, baseline);
            PeerHandle origin = clientRole ? A : B;
            int slot = clientRole ? 0 : 1;
            Peer link = p.peers[origin], player = p.remotePlayers[slot];
            p.ApplyRemotePlayerPacket(Packet(size, (byte)slot), slot, origin);
            string label = "direct-" + (clientRole ? "C-from-A-" : "A-from-B-") + size + "-baseline=" + baseline;
            bool count = size >= 28, ping = size >= 36;
            Check(link.peerDatagramsSent == (count ? 900u : 100u) && link.peerDatagramsDecoded == 90
                && link.hasDatagramBaseline == (count || baseline)
                && link.datagramSentBase == (count && !baseline ? 900u : 80u)
                && link.datagramDecodedBase == (count && !baseline ? 90u : 70u)
                && link.datagramBaselineEpoch == 7 && link.datagramBaselineBinding == 11
                && p.heartbeatCountAbsent == (count ? 0 : 1), label + "-count-baseline");
            Check(link.lastPeerStamp == (ping ? 0u : 800u) && link.lastSentStamp == (ping ? 0u : 900u)
                && Math.Abs(link.rttMs - (ping ? 86f : 80f)) < 0.001f && link.rttEchoMisses == 2
                && link.lastRttSampleAt == (ping ? 1f : 0f)
                && player.rttMs == (ping ? link.rttMs : 55f), label + "-rtt");
            Check(p.sent.Count == (ping ? 1 : 0) && link.datagramsSentTo == (ping ? 51u : 50u)
                && link.nextPingAt == 0f, label + "-prompt");
            if (ping)
            {
                byte[] reply = p.sent[0].Value;
                Check(p.sent[0].Key.Equals(origin) && reply[4] == MsgHeartbeat && reply[5] == p.mySlot
                    && BitConverter.ToUInt32(reply, 24) == 50 && BitConverter.ToUInt32(reply, 28) == 0
                    && BitConverter.ToUInt32(reply, 32) == 333 && reply[36] == 0, label + "-echo-wire");
            }
            bool table = clientRole && size == 45;
            Check(p.DisplayedPingMs(0) == -1 && p.DisplayedPingMs(1) == (table ? 31 : -1)
                && p.DisplayedPingMs(2) == (table ? 47 : -1) && p.DisplayedPingMs(3) == -1,
                label + "-authoritative-table");
            Check(player.lastRx == 0, label + "-keepalive");
            CheckPose(player, label + "-pose");
        }
        public static int Main()
        {
            foreach (int size in new int[] { 24, 28, 36, 45 })
                foreach (bool baseline in new bool[] { false, true })
                {
                    CheckRelay(size, baseline);
                    CheckDirect(false, size, baseline);
                    CheckDirect(true, size, baseline);
                }
            Console.WriteLine("HEARTBEAT_RELAY checks=" + checks + " failures=" + failures + " runtime=method-slice-no-network");
            return failures == 0 ? 0 : 1;
        }
    }
}
