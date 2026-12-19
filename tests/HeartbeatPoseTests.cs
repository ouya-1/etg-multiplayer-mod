using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 down { get { return new Vector2(0, -1); } }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator *(Vector2 a, float b) { return new Vector2(a.x * b, a.y * b); }
        public static Vector2 operator /(Vector2 a, float b) { return new Vector2(a.x / b, a.y / b); }
        public static Vector2 ClampMagnitude(Vector2 a, float b) { throw new NotSupportedException("Legacy pose path"); }
        public static implicit operator Vector2(Vector3 a) { return new Vector2(a.x, a.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
    }
    public static class Time { public static float unscaledTime; }
}

namespace EtgMultiplayer
{
    public sealed class Transform { public Vector3 position; }
    public sealed class Body { public Vector2 UnitCenter; }
    public sealed class Health { public bool IsDead; }
    public sealed class Player
    {
        public bool IsGhost;
        public Health healthHaver = new Health();
        public Transform transform = new Transform();
    }
    public sealed class GameManager
    {
        public static GameManager Instance;
        public Player PrimaryPlayer = new Player();
    }
    public sealed class FoyerGungeonDoor
    {
        public bool LoadsCustomLevel, LoadsCharacterSelect, ReturnToFoyerFromTutorial, southernDoor;
        public Body specRigidbody = new Body();
        public Transform transform = new Transform();
    }
    public sealed class PositionSampleHistory
    {
        public static bool IsSeqNewer(uint a, uint b) { throw new NotSupportedException("Legacy pose path"); }
        public void Add(float x, float y, float time, uint seq) { throw new NotSupportedException("Legacy pose path"); }
    }

    public partial class HeartbeatPoseProbe
    {
        private sealed class Peer
        {
            public int assignedSlot;
            public byte claimedSlot, charIdentity, clipIndex, clipFrame;
            public ushort floor;
            public PeerHandle handle;
            public bool hasPos, hasIdentity, hasPoseSeq, flipX, remoteBodyHidden, remoteStealthed, remoteAltCostume, remoteMetalSkin, remotePetting;
            public float lastRx, lastPacketTime, poseUpdatedAt, rttMs, sprLocalX;
            public Vector2 velocity;
            public Vector3 prevNetPos, netPos, lastPos;
            public uint poseSeq, originBinding;
            public Guid participantId;
            public PositionSampleHistory history = new PositionSampleHistory();
        }
        private bool IsClient, hosting, sessionStarted;
        private byte mySlot, lobbyMembers, lobbyFoyerMask, lobbyHoldMask;
        private uint sessionEpoch;
        private long heartbeatCountAbsent, characterIdentityRejects, poseOriginRejects;
        private long barePoseRejects, stalePlayerStateRejects, positionPacketsIn;
        private int pingCalls, replyCalls, countCalls, tableCalls;
        private uint reportedCount, reportedStamp, reportedEcho;
        private Peer countOwner;
        private FoyerGungeonDoor foyerPartyDoor;
        // The dedicated foyer Boss Rush suite executes the alternate entrance.
        private bool UseFoyerRushAssembly() { return false; }
        private byte FoyerRushAssemblyMask() { throw new NotSupportedException("Boss Rush assembly in front-door suite"); }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private static int checks, failures;

        // The heartbeat receiver and assembly/freshness decisions are verbatim
        // product code; unrelated identity dispatch must not run in this suite.
        private void HandleIdentityAnnouncement(byte[] packet, PeerHandle origin)
        { throw new NotSupportedException("Identity announcements are outside the heartbeat suite"); }
        private void NotePeerDatagramsSent(Peer peer, uint count, uint epoch)
        { countCalls++; reportedCount = count; countOwner = peer; }
        private void NoteHeartbeatPing(Peer peer, uint stamp, uint echo, uint now)
        { pingCalls++; reportedStamp = stamp; reportedEcho = echo; peer.rttMs = 185; }
        private void PromptHeartbeatReply(PeerHandle origin, Peer peer) { replyCalls++; }
        private void NotePingReport(byte[] packet, int offset) { tableCalls++; }
        private static uint NowStampMs() { return (uint)(Time.unscaledTime * 1000); }
        private static float SampleArrivalTime() { return Time.unscaledTime; }
        private static void LogBoth(string message) { }
        private void ResetLobbyReadiness() { throw new NotSupportedException("Unexpected identity change"); }
        private static Guid ReadParticipantId(byte[] packet, int offset)
        { byte[] bytes = new byte[16]; Array.Copy(packet, offset, bytes, 0, 16); return new Guid(bytes); }

        private static void Check(bool ok, string name)
        {
            checks++;
            if (!ok) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static void Put(byte[] packet, int offset, uint value)
        { Array.Copy(BitConverter.GetBytes(value), 0, packet, offset, 4); }
        private static byte[] Heartbeat(int size)
        {
            byte[] packet = new byte[size];
            packet[4] = MsgHeartbeat;
            if (size >= 28) Put(packet, 24, 123);
            if (size >= 36) { Put(packet, 28, 456); Put(packet, 32, 789); }
            return packet;
        }
        private static HeartbeatPoseProbe New(bool client, int members)
        {
            Time.unscaledTime = 10;
            GameManager.Instance = new GameManager();
            GameManager.Instance.PrimaryPlayer.transform.position = new Vector3(37, 58, 0);
            HeartbeatPoseProbe p = new HeartbeatPoseProbe();
            p.IsClient = client; p.hosting = !client; p.mySlot = client ? (byte)1 : (byte)0;
            p.sessionStarted = false; p.sessionEpoch = 0; p.lobbyHoldMask = 0;
            p.lobbyMembers = p.lobbyFoyerMask = (byte)((1 << members) - 1);
            p.foyerPartyDoor = new FoyerGungeonDoor();
            p.foyerPartyDoor.specRigidbody.UnitCenter = new Vector2(37, 59.5f);
            for (int slot = 0; slot < members; slot++)
            {
                if (slot == p.mySlot) continue;
                Peer peer = new Peer();
                peer.assignedSlot = slot; peer.hasIdentity = true; peer.charIdentity = 8;
                peer.handle = new PeerHandle { id = slot + 1 };
                peer.originBinding = 7; peer.participantId = Guid.NewGuid();
                p.remotePlayers[slot] = peer;
                p.peers[peer.handle] = new Peer();
                SeedAcceptedPose(peer);
            }
            return p;
        }
        // Fixture represents a pose already admitted through the wire gate.
        private static void SeedAcceptedPose(Peer peer)
        {
            peer.hasPos = peer.hasPoseSeq = true;
            peer.netPos = new Vector3(37.5f, 58, 9);
            peer.prevNetPos = new Vector3(37.4f, 58, 9);
            peer.lastPos = peer.netPos;
            peer.lastPacketTime = peer.poseUpdatedAt = Time.unscaledTime;
            peer.velocity = new Vector2(1, 0);
            peer.poseSeq++;
            peer.clipIndex = 12; peer.clipFrame = 3; peer.sprLocalX = 0.25f;
            peer.flipX = peer.remoteBodyHidden = peer.remoteStealthed = peer.remoteAltCostume = true;
        }
        private bool AllAssembled(int count)
        {
            int present, required;
            return EvaluateFoyerGate(foyerPartyDoor, out present, out required)
                && present == count && required == count && FoyerAssemblyMask() == lobbyMembers;
        }
        private static void CheckFormats(bool client, int members)
        {
            foreach (int size in new int[] { 24, 28, 36, 45 })
            {
                HeartbeatPoseProbe p = New(client, members);
                int slot = client ? 0 : 1;
                Peer peer = p.remotePlayers[slot];
                uint seq = peer.poseSeq;
                Guid identity = peer.participantId;
                PositionSampleHistory history = peer.history;
                string label = "client=" + client + " members=" + members + " heartbeat=" + size;
                Check(p.AllAssembled(members), "initial assembly " + label);
                Time.unscaledTime = 10.2f;
                p.ApplyRemotePlayerPacket(Heartbeat(size), slot, peer.handle);
                Check(peer.hasPos && peer.hasIdentity && peer.hasPoseSeq && peer.poseSeq == seq
                    && peer.lastPacketTime == 10 && peer.poseUpdatedAt == 10
                    && peer.netPos.x == 37.5f && peer.netPos.y == 58 && peer.netPos.z == 9
                    && peer.prevNetPos.x == 37.4f && peer.lastPos.x == 37.5f && peer.velocity.x == 1
                    && peer.floor == 0 && peer.originBinding == 7 && peer.participantId == identity
                    && peer.charIdentity == 8 && peer.clipIndex == 12 && peer.clipFrame == 3
                    && peer.sprLocalX == 0.25f && peer.flipX && peer.remoteBodyHidden
                    && peer.remoteStealthed && peer.remoteAltCostume && ReferenceEquals(history, peer.history),
                    "heartbeat preserves admitted pose and identity " + label);
                Check(p.AllAssembled(members) && p.GhostFresh(peer), "assembly and body survive heartbeat " + label);
                Check(p.countCalls == (size >= 28 ? 1 : 0) && p.heartbeatCountAbsent == (size < 28 ? 1 : 0)
                    && (size < 28 || (p.reportedCount == 123 && ReferenceEquals(p.countOwner, p.peers[peer.handle]))),
                    "datagram accounting still reaches connection " + label);
                Check(p.pingCalls == (size >= 36 ? 1 : 0) && p.replyCalls == p.pingCalls
                    && (size < 36 || (p.reportedStamp == 456 && p.reportedEcho == 789 && peer.rttMs == 185))
                    && p.tableCalls == (size >= 45 ? 1 : 0), "ping echo and table still processed " + label);
            }
        }
        private static void CheckInterleaving(int members)
        {
            HeartbeatPoseProbe p = New(false, members);
            Check(FoyerLobbyRules.CanStart(true, false, true, 0, p.lobbyMembers, p.FoyerAssemblyMask()),
                "assembled party can prepare members=" + members);
            bool stable = true;
            for (int tick = 1; tick <= 80; tick++)
            {
                Time.unscaledTime = 10 + tick * 0.05f;
                foreach (Peer peer in p.remotePlayers.Values)
                {
                    SeedAcceptedPose(peer);
                    // End the frame on a heartbeat, as in the reported failure.
                    p.ApplyRemotePlayerPacket(Heartbeat(45), peer.assignedSlot, peer.handle);
                    stable &= p.GhostFresh(peer);
                }
                stable &= p.AllAssembled(members);
            }
            Check(stable && FoyerLobbyRules.CanCommit(p.lobbyMembers, p.lobbyMembers,
                p.FoyerAssemblyMask(), p.lobbyMembers, true),
                "four seconds of interleaved heartbeats preserve commit readiness members=" + members);
        }
        private static void CheckExpiryAndUnknowns()
        {
            HeartbeatPoseProbe p = New(false, 2);
            Peer peer = p.remotePlayers[1];
            Time.unscaledTime = 11.5f;
            p.ApplyRemotePlayerPacket(Heartbeat(45), 1, peer.handle);
            Check(p.AllAssembled(2), "pose remains usable at the existing 1.5s boundary");
            Time.unscaledTime = 11.51f;
            p.ApplyRemotePlayerPacket(Heartbeat(45), 1, peer.handle);
            Check(!p.AllAssembled(2) && p.FoyerAssemblyMask() == 1,
                "heartbeat cannot renew expired assembly coordinates");
            Time.unscaledTime = 13.01f;
            p.ApplyRemotePlayerPacket(Heartbeat(45), 1, peer.handle);
            Check(!p.GhostFresh(peer), "heartbeat cannot keep expired body alive");
            SeedAcceptedPose(peer);
            Check(p.AllAssembled(2) && p.GhostFresh(peer), "a new admitted pose restores presence");
            peer.floor = 1;
            p.ApplyRemotePlayerPacket(Heartbeat(45), 1, peer.handle);
            Check(peer.floor == 1 && !p.AllAssembled(2), "heartbeat cannot move a different floor into the foyer");
            peer.floor = 0; peer.hasPos = false;
            p.ApplyRemotePlayerPacket(Heartbeat(45), 1, peer.handle);
            Check(!peer.hasPos && !p.AllAssembled(2) && !p.GhostFresh(peer),
                "heartbeat cannot resurrect an explicitly invalidated pose");
            p.remotePlayers.Remove(1);
            p.ApplyRemotePlayerPacket(Heartbeat(45), 1, peer.handle);
            Peer unknown = p.remotePlayers[1];
            Check(!unknown.hasPos && !unknown.hasIdentity && !p.AllAssembled(2),
                "a heartbeat-only peer has no invented position or identity");
            p.remotePlayers.Remove(1);
            Check(p.FoyerAssemblyMask() == 1 && !FoyerLobbyRules.CanCommit(3, 3, 1, 3, true),
                "a removed participant cannot satisfy the frozen departure roster");
        }
        public static int Main()
        {
            CheckFormats(false, 2); CheckFormats(true, 2);
            CheckFormats(false, 4); CheckFormats(true, 4);
            CheckInterleaving(2); CheckInterleaving(4);
            CheckExpiryAndUnknowns();
            Console.WriteLine("HEARTBEAT_POSE checks=" + checks + " failures=" + failures + " runtime=stubbed-not-real-play");
            return failures == 0 ? 0 : 1;
        }
    }
}
