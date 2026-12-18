// Offline fixture for #325 pose availability / counters (tests-only).
// Compiled together with methods EXTRACTED from src/EtgMultiplayerSession.cs and
// src/EtgMultiplayerExits.cs by tests/test_haspos_availability.ps1; no game launch.
// Engine stand-ins only: the product decisions are the code under test.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator /(Vector2 v, float d) { return new Vector2(v.x / d, v.y / d); }
        public static Vector2 ClampMagnitude(Vector2 v, float max)
        {
            float length = (float)Math.Sqrt(v.sqrMagnitude);
            return length > max ? v / (length / max) : v;
        }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 operator -(Vector3 a, Vector3 b)
        { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static explicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
    }
    public static class Time { public static float unscaledTime; }
}
public class SpeculativeRigidbody { }
public class PlayerController { public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody(); }
public class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer = new PlayerController();
}

namespace EtgMultiplayer
{
    // Real PeerHandle carries endpoint identity; the extracted code only uses
    // equality and assignment, so a stamped stand-in keeps the fixture honest.
    public struct PeerHandle
    {
        public int Id;
        public PeerHandle(int id) { Id = id; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgPlayerState = 0x01;
        private const byte MsgHeartbeat = 0x02;
        private const int PacketSize = 24;
        private const int MaxPeers = 3;
        private const byte FlagFlipX = 1, FlagBodyHidden = 2, FlagStealthed = 4, FlagAltCostume = 8;
        private const byte FlagMetalSkin = 0x10; // Product Mod's shader-state pose bit.

        private static EtgMultiplayerPlugin Instance;
        private bool hosting = true, IsClient;
        private int mySlot, myFloor = 2, hostFloorCounter = 2;
        private Guid wireSessionId = new Guid("11111111-2222-3333-4444-555555555555");
        private uint sessionEpoch = 7;
        private PeerHandle manualPeer;
        private float currentDatagramQueueDelay;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private static readonly List<string> logLines = new List<string>();
        private static readonly List<string> rows = new List<string>();
        private int stalePlayerStateRejects, duplicatePlayerSamples, poseSessionRejects, poseOriginRejects,
            positionPacketsIn, poseNamespaceResets, envelopeRejects, envelopeOriginRejects, footerReads;
        private long envelopedPosePacketsIn, envelopedPosePacketsOut;
#if POSE_COUNTERS
        private int sameRevAccepted, poseDropSlot, poseDropFootprint, poseDropNonFinite, poseDropEnvelope,
            poseDropClientNotHost, poseDropClientOwnSlot, poseDropClientIdentity,
            poseDropHostLink, poseDropHostBinding, poseDropHostIdentity;
        private int poseTx, relayedPoses;
        private readonly int[] poseRxBySlot = new int[MaxPeers + 1];
#endif
        private static int checks, failures;
        private static readonly List<string> failedChecks = new List<string>();

#if POSE_AVAILABILITY_FIX
        private const string Stage = "fixed";
#elif POSE_COUNTERS
        private const string Stage = "counters";
#else
        private const string Stage = "pre";
#endif

        private class Peer
        {
            public int assignedSlot;
            public uint originBinding;
            public bool contentVerified, recoveryRequired, transportRecoveryPending;
            public PeerHandle handle;
            public float lastRx, lastPacketTime = -99f, lastPoseRenderTime = -99f, poseUpdatedAt = -99f;
            public bool hasPos, hasPoseSourceTick, flipX, remoteBodyHidden, remoteStealthed, remoteAltCostume;
            public bool hasLifeOrbReleasePose;
            public bool remoteMetalSkin;
            public uint poseSourceTick;
            public byte clipIndex, clipFrame, clipFlags;
            public float sprLocalX;
            public ushort remoteGunId, remoteGunAngle;
            public Vector2 remoteGunOffset;
            public ushort floor;
            public Vector2 velocity;
            public Vector3 prevNetPos, netPos, lastPos;
            public RoomFootprint roomFootprint;
            public RemotePoseGate poseGate = new RemotePoseGate();
            public PositionSampleHistory history = new PositionSampleHistory();
            // 2026-10-27 播放缓冲：ApplyEnvelopedRemotePose 经 FeedPlayout 喂这两项（真实类型来自
            // src/EtgMultiplayerPlayout.cs，与产品同一份源码一起编译）。
            public readonly PlayoutClock playoutClock = new PlayoutClock();
            public readonly PlayoutHistory playoutHistory = new PlayoutHistory();
        }

        // ---- stubs for members the extracted methods call ----
        private void ResetRemoteRoomState(Peer player) { }
        // Superhot native time multiplier/per-peer reset is outside the availability fixture.
        private void ClearSuperhotClock() { }
        private void IngestWeaponFooter(Peer peer, byte[] data) { footerReads++; }
        private float SampleArrivalTime() { return Time.unscaledTime - currentDatagramQueueDelay; }
        private static bool IsCompletePacket(byte[] data)
        {
            return data != null && data.Length >= PacketSize;
        }
        private bool RemoteIdentityAdmitted(int slot, uint binding, Peer player) { return true; }
        private void RelayRemotePose(byte[] inner, int assignedSlot, PeerHandle origin, uint binding, ushort floor)
        {
#if POSE_COUNTERS
            envelopedPosePacketsOut++;
            relayedPoses++;
#endif
        }
        private void LogBoth(string message) { logLines.Add(message); }

        // ---- harness helpers ----
        private static void Check(bool ok, string name)
        {
            checks++;
            if (!ok) { failures++; failedChecks.Add(name); Console.WriteLine("FAIL " + name); }
        }
        private static void CheckEq(int actual, int expected, string name)
        {
            checks++;
            if (actual != expected)
            {
                failures++; failedChecks.Add(name);
                Console.WriteLine("FAIL " + name + " actual=" + actual + " expected=" + expected);
            }
        }
        private static void CheckEq(string actual, string expected, string name)
        {
            checks++;
            if (actual != expected)
            {
                failures++; failedChecks.Add(name);
                Console.WriteLine("FAIL " + name + " actual=" + actual + " expected=" + expected);
            }
        }
        private static void CheckEq(float actual, float expected, string name)
        {
            checks++;
            if (actual != expected)
            {
                failures++; failedChecks.Add(name);
                Console.WriteLine("FAIL " + name + " actual=" + actual + " expected=" + expected);
            }
        }
        private static RoomFootprint Box(int x, int y, int width, int height)
        {
            return new RoomFootprint { Present = true, MinX = x, MinY = y, MaxX = x + width, MaxY = y + height };
        }
        private static void PutFloat(byte[] data, int offset, float value)
        {
            Array.Copy(BitConverter.GetBytes(value), 0, data, offset, 4);
        }
        private static void PutU16(byte[] data, int offset, ushort value)
        {
            Array.Copy(BitConverter.GetBytes(value), 0, data, offset, 2);
        }
        private static void PutU32(byte[] data, int offset, uint value)
        {
            Array.Copy(BitConverter.GetBytes(value), 0, data, offset, 4);
        }
        private static byte[] Pose(RoomFootprint box, uint seq, uint tick, ushort floor,
            float x, float y, float z, byte flags, byte clip, byte frame, byte sprX)
        {
            byte[] data = new byte[RoomFootprintWire.Offset + RoomFootprintWire.Size];
            data[4] = MsgPlayerState;
            data[5] = 1;
            data[6] = flags;
            data[7] = clip;
            PutFloat(data, 8, x);
            PutFloat(data, 12, y);
            PutFloat(data, 16, z);
            data[20] = frame;
            data[21] = sprX;
            PutU16(data, 22, floor);
            PutU32(data, 24, seq);
            PutU32(data, 28, tick);
            RoomFootprintWire.Write(data, box);
            return data;
        }
        private static EtgMultiplayerPlugin Setup()
        {
            Time.unscaledTime = 10f;
            GameManager.Instance = new GameManager();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            return plugin;
        }
        private Peer AddPeer(int slot)
        {
            Peer peer = new Peer();
            peer.assignedSlot = slot;
            peer.originBinding = 1u;
            peer.contentVerified = true;
            remotePlayers[slot] = peer;
            return peer;
        }
#if POSE_COUNTERS
        private Peer Connect(int slot, uint binding, out PeerHandle handle)
        {
            handle = new PeerHandle(slot);
            Peer connection = new Peer();
            connection.assignedSlot = slot;
            connection.originBinding = binding;
            connection.contentVerified = true;
            peers[handle] = connection;
            Peer remote = AddPeer(slot);
            remote.handle = handle;
            remote.originBinding = binding;
            return remote;
        }
#endif
        private void Row(string name, Peer peer)
        {
            rows.Add(string.Join(",", new string[]
            {
                name,
                peer.netPos.x.ToString("R", CultureInfo.InvariantCulture),
                peer.netPos.y.ToString("R", CultureInfo.InvariantCulture),
                peer.netPos.z.ToString("R", CultureInfo.InvariantCulture),
                peer.lastPos.x.ToString("R", CultureInfo.InvariantCulture),
                peer.lastPos.y.ToString("R", CultureInfo.InvariantCulture),
                peer.lastPos.z.ToString("R", CultureInfo.InvariantCulture),
                peer.floor.ToString(CultureInfo.InvariantCulture),
                peer.poseUpdatedAt.ToString("R", CultureInfo.InvariantCulture),
                peer.lastPoseRenderTime.ToString("R", CultureInfo.InvariantCulture),
                peer.lastPacketTime.ToString("R", CultureInfo.InvariantCulture),
                peer.hasPos ? "true" : "false",
                peer.history.Count.ToString(CultureInfo.InvariantCulture)
            }));
        }
        private static int LogCount(string needle)
        {
            int count = 0;
            for (int i = 0; i < logLines.Count; i++) if (logLines[i].Contains(needle)) count++;
            return count;
        }

        // ---- cases ----
        private static void ResetCases()
        {
            EtgMultiplayerPlugin p = Setup();
            Peer remote = p.AddPeer(1);
            p.ApplyRemotePose(Pose(Box(0, 0, 16, 16), 10, 1000, 2, 1f, 1f, 2f, 0, 3, 4, 128),
                remote, new PeerHandle(1), 1u);
            Check(remote.hasPos, "pose-availability first sample accepted");
            p.ResetRemotePoseSpatialState(remote);
            Check(!remote.hasPos && remote.lastPacketTime < 0f && remote.lastPoseRenderTime < 0f
                && remote.poseUpdatedAt < 0f && remote.history.Count == 0 && !remote.hasPoseSourceTick,
                "pose-availability reset clears availability");
            Check(remote.poseGate.Watermark.PoseSeq == 10, "pose-availability reset keeps watermark sequence");
        }

        private static void RevisionAfterResetCases()
        {
            logLines.Clear();
            EtgMultiplayerPlugin p = Setup();
            Peer remote = p.AddPeer(1);
            p.ApplyRemotePose(Pose(Box(0, 0, 16, 16), 10, 1000, 2, 1f, 1f, 2f, 0, 3, 4, 128),
                remote, new PeerHandle(1), 1u);
            p.ResetRemotePoseSpatialState(remote);
#if POSE_COUNTERS
            CheckEq(LogCount("reason=reset"), 1, "pose-counters migration log reset");
#endif
            // Move the receiver clock so arrival freshness and the source render stamp differ:
            // a mutation that refreshes lastPacketTime from renderTime must go red.
            Time.unscaledTime = 10.5f;
            float arrival = p.SampleArrivalTime();
            // Same source sample (seq + tick unchanged), changed payload = revision.
            p.ApplyRemotePose(Pose(Box(1, 1, 16, 16), 10, 1000, 2, 1.3f, 1.1f, 2f, 0, 3, 5, 130),
                remote, new PeerHandle(1), 1u);
#if POSE_AVAILABILITY_FIX
            Check(remote.hasPos, "pose-availability same-rev sets hasPos");
            CheckEq(remote.lastPacketTime, arrival, "pose-availability same-rev refreshes arrival only");
            CheckEq(LogCount("reason=same-rev"), 1, "pose-counters migration log same-rev");
#else
            Check(!remote.hasPos && remote.lastPacketTime < 0f,
                "pose-availability same-rev leaves hasPos false before the fix");
#endif
            Check(remote.poseUpdatedAt < 0f && remote.lastPoseRenderTime < 0f,
                "pose-availability same-rev keeps source clocks");
            CheckEq(remote.netPos.x, 1.3f, "pose-availability same-rev writes packet position value");
            CheckEq(remote.lastPos.y, 1.1f, "pose-availability same-rev writes packet last position");
            CheckEq((int)remote.floor, 2, "pose-availability same-rev writes packet floor");
            CheckEq(remote.history.Count, 1, "pose-availability history after reset revision");
            p.Row("reset-revision", remote);

            // A second revision replaces the history entry instead of growing it.
            p.ApplyRemotePose(Pose(Box(2, 2, 16, 16), 10, 1000, 2, 1.4f, 1.2f, 2f, 0, 3, 6, 132),
                remote, new PeerHandle(1), 1u);
            CheckEq(remote.history.Count, 1, "pose-availability history stays one after repeated revisions");
            CheckEq(remote.netPos.x, 1.4f, "pose-availability repeated revision writes packet position value");
        }

        private static void NewSampleAfterResetCases()
        {
            EtgMultiplayerPlugin p = Setup();
            Peer remote = p.AddPeer(1);
            p.ApplyRemotePose(Pose(Box(0, 0, 16, 16), 10, 1000, 2, 1f, 1f, 2f, 0, 3, 4, 128),
                remote, new PeerHandle(1), 1u);
            p.ResetRemotePoseSpatialState(remote);
            p.ApplyRemotePose(Pose(Box(0, 0, 16, 16), 11, 1050, 2, 1.2f, 1f, 2f, 0, 3, 4, 128),
                remote, new PeerHandle(1), 1u);
            Check(remote.hasPos, "pose-availability new-sample after reset restores availability");
            CheckEq(remote.lastPacketTime, p.SampleArrivalTime(), "pose-availability new-sample refreshes arrival");
            CheckEq(remote.history.Count, 1, "pose-availability new-sample history");
            CheckEq(remote.velocity.sqrMagnitude, 0f, "pose-availability new-sample velocity after reset");
            Check(remote.prevNetPos.x == remote.netPos.x, "pose-availability new-sample prev equals position after reset");
            p.Row("new-sample-after-reset", remote);
        }

        private static void HistoryCases()
        {
            // No reset: three normal samples fill the ring, a revision replaces the
            // newest entry in place. Independent denominator = 3 driven samples.
            EtgMultiplayerPlugin p = Setup();
            Peer remote = p.AddPeer(1);
            for (uint seq = 10; seq <= 12; seq++)
                p.ApplyRemotePose(Pose(Box(0, 0, 16, 16), seq, 1000 + (seq - 10) * 50, 2,
                    seq - 9f, 1f, 2f, 0, 3, 4, 128), remote, new PeerHandle(1), 1u);
            int before = remote.history.Count;
            int driven = 3;
            CheckEq(before, driven, "pose-counters history independent denominator");
            p.ApplyRemotePose(Pose(Box(3, 3, 16, 16), 12, 1100, 2, 3.5f, 1f, 2f, 0, 3, 7, 140),
                remote, new PeerHandle(1), 1u);
            CheckEq(remote.history.Count, before, "pose-availability revision does not change history length");
            float hx, hy, hvx, hvy;
            bool sampled = remote.history.TrySampleFromAge(0f, out hx, out hy, out hvx, out hvy);
            Check(sampled && hx == 3.5f, "pose-availability revision replaces newest history sample");
            Console.WriteLine("history-drift driven=" + driven + " before=" + before
                + " after=" + remote.history.Count + " newestX=" + hx.ToString("R", CultureInfo.InvariantCulture));
            Console.WriteLine("history-no-reset before=" + before + " after=" + remote.history.Count + " driven=" + driven);
        }

        private static void NegativeCases()
        {
            EtgMultiplayerPlugin p = Setup();
            Peer remote = p.AddPeer(1);
            p.ApplyRemotePose(Pose(Box(0, 0, 16, 16), 10, 1000, 2, 1f, 1f, 2f, 0, 3, 4, 128),
                remote, new PeerHandle(1), 1u);
            p.ResetRemotePoseSpatialState(remote);

            int staleBefore = p.stalePlayerStateRejects;
            p.ApplyRemotePose(Pose(Box(0, 0, 16, 16), 9, 900, 2, 0.9f, 1f, 2f, 0, 3, 4, 128),
                remote, new PeerHandle(1), 1u);
            Check(!remote.hasPos && remote.lastPacketTime < 0f,
                "pose-availability stale sequence keeps availability false");
            CheckEq(p.stalePlayerStateRejects, staleBefore + 1, "pose-availability stale sequence counter");
            CheckEq(remote.poseGate.Watermark.LastRejectReason == "stale-sequence" ? 1 : 0, 1,
                "pose-availability stale sequence reason");

            int tickBefore = p.stalePlayerStateRejects;
            p.ApplyRemotePose(Pose(Box(0, 0, 16, 16), 11, 900, 2, 1.1f, 1f, 2f, 0, 3, 4, 128),
                remote, new PeerHandle(1), 1u);
            Check(!remote.hasPos && remote.lastPacketTime < 0f,
                "pose-availability stale source tick keeps availability false");
            CheckEq(p.stalePlayerStateRejects, tickBefore + 1, "pose-availability stale source tick counter");
            Check(remote.poseGate.Watermark.LastRejectReason == "stale-source-tick",
                "pose-availability stale source tick reason");

            int dupBefore = p.duplicatePlayerSamples;
            p.ApplyRemotePose(Pose(Box(0, 0, 16, 16), 10, 1000, 2, 1f, 1f, 2f, 0, 3, 4, 128),
                remote, new PeerHandle(1), 1u);
            Check(!remote.hasPos && remote.lastPacketTime < 0f,
                "pose-availability duplicate sample keeps availability false");
            CheckEq(p.duplicatePlayerSamples, dupBefore + 1, "pose-availability duplicate sample counter");

            p.ApplyRemotePose(Pose(Box(5, 5, 16, 16), 10, 1000, 3, 1.5f, 1f, 2f, 0, 3, 8, 140),
                remote, new PeerHandle(1), 1u);
            Check(!remote.hasPos && remote.lastPacketTime < 0f,
                "pose-availability revision floor mismatch keeps availability false");
            Check(remote.poseGate.Watermark.LastRejectReason == "revision-floor-mismatch",
                "pose-availability revision floor mismatch reason");
        }

        private static void GateCases()
        {
            EtgMultiplayerPlugin p = Setup();
            Peer remote = p.AddPeer(1);
            CheckEq(p.ExitGatePositionCause(1, true, true) ?? "", "no-pos", "pose-availability never-received slot still no-pos");
            p.ApplyRemotePose(Pose(Box(0, 0, 16, 16), 10, 1000, 2, 1f, 1f, 2f, 0, 3, 4, 128),
                remote, new PeerHandle(1), 1u);
            p.ResetRemotePoseSpatialState(remote);
            p.ApplyRemotePose(Pose(Box(1, 1, 16, 16), 10, 1000, 2, 1.2f, 1f, 2f, 0, 3, 5, 130),
                remote, new PeerHandle(1), 1u);
            string before = p.ExitGatePositionCause(1, true, true);
            Console.WriteLine("gate-before hasPos=" + (remote.hasPos ? "true" : "false")
                + " cause=" + (before == null ? "null" : before));
#if POSE_AVAILABILITY_FIX
            Check(before == null, "pose-availability gate after fix is not no-pos");
            Console.WriteLine("gate-after  hasPos=true  cause=null");
#else
            CheckEq(before ?? "", "no-pos", "pose-availability gate before fix is no-pos");
            Console.WriteLine("gate-after  hasPos=false cause=no-pos (pre-fix expectation)");
#endif
            // fail-closed must survive the fix: floor mismatch and staleness still veto.
#if POSE_AVAILABILITY_FIX
            p.ResetRemotePoseSpatialState(remote);
            p.ApplyRemotePose(Pose(Box(2, 2, 16, 16), 10, 1000, 2, 1.3f, 1f, 2f, 0, 3, 6, 132),
                remote, new PeerHandle(1), 1u);
            string fixedCause = p.ExitGatePositionCause(1, true, true);
            p.hostFloorCounter = 3;
            CheckEq(p.ExitGatePositionCause(1, true, true) ?? "", "floor-mismatch",
                "pose-availability gate still vetoes floor mismatch");
            p.hostFloorCounter = 2;
            Time.unscaledTime += 2f;
            CheckEq(p.ExitGatePositionCause(1, true, true) ?? "", "stale",
                "pose-availability gate still vetoes stale");
            Time.unscaledTime -= 2f;
            Console.WriteLine("gate-final fixedCause=" + (fixedCause == null ? "null" : fixedCause));
#endif

            // A slot that only ever sees non-pose traffic keeps failing closed.
            EtgMultiplayerPlugin q = Setup();
            Peer quiet = q.AddPeer(1);
            quiet.lastPacketTime = q.SampleArrivalTime();
            CheckEq(q.ExitGatePositionCause(1, true, true) ?? "", "no-pos",
                "pose-availability non-pose traffic still no-pos");
            Check(!quiet.hasPos, "pose-availability non-pose traffic keeps hasPos false");
        }

#if POSE_FULL_ENVELOPE
        // Availability is tested using synthetic poses, not with the product's pooled buffers.
        private readonly FixturePoseCopy poseReceiveBuffer = new FixturePoseCopy();
        private class FixturePoseCopy { public byte[] Rent(int size) { return new byte[size]; } public void Return(byte[] data) {} }
#endif
#if POSE_COUNTERS
        private void DeliverCounterSample(byte[] sample, PeerHandle source, WireEnvelope envelope)
        {
#if POSE_FULL_ENVELOPE
            byte[] packet = EnvelopeCodec.Write(sample, WireProtocol.ScopeOf(sample[4]), (ushort)hostFloorCounter,
                sessionEpoch, wireSessionId, envelope.OriginBindingId);
            string error;
            if (!EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out error)) throw new Exception(error);
            ApplyEnvelopedRemotePose(packet, source, envelope);
#else
            ApplyEnvelopedRemotePose(sample, source, envelope);
#endif
        }
        private static void CounterCases()
        {
            EtgMultiplayerPlugin p = Setup();
            PeerHandle handle;
            Peer remote = p.Connect(1, 1u, out handle);
            WireEnvelope envelope = new WireEnvelope();
            envelope.OriginBindingId = 1u;

            p.DeliverCounterSample(Pose(Box(0, 0, 16, 16), 1, 1000, 2, 1f, 1f, 2f, 0, 3, 4, 128), handle, envelope);
            CheckEq(p.poseRxBySlot[1], 1, "pose-counters rx counts per slot arrivals");
            p.DeliverCounterSample(Pose(Box(0, 0, 16, 16), 2, 1050, 2, 1.1f, 1f, 2f, 0, 3, 4, 128), handle, envelope);
            CheckEq(p.poseRxBySlot[1], 2, "pose-counters rx counts second arrival");

            byte[] heartbeat = Pose(Box(0, 0, 16, 16), 99, 9999, 2, 9f, 9f, 9f, 0, 3, 4, 128);
            heartbeat[4] = MsgHeartbeat;
            p.DeliverCounterSample(heartbeat, handle, envelope);
            CheckEq(p.poseRxBySlot[1], 2, "pose-counters rx excludes heartbeat");
            CheckEq(p.poseDropEnvelope, 1, "pose-counters envelope drop counted");

            byte[] badSlot = Pose(Box(0, 0, 16, 16), 3, 1100, 2, 1.2f, 1f, 2f, 0, 3, 4, 128);
            badSlot[5] = 9;
            p.DeliverCounterSample(badSlot, handle, envelope);
            CheckEq(p.poseDropSlot, 1, "pose-counters bad slot counted before any gate");
            CheckEq(p.poseRxBySlot[1], 2, "pose-counters bad slot not counted per slot");

            byte[] badFootprint = Pose(Box(0, 0, 16, 16), 3, 1100, 2, 1.2f, 1f, 2f, 0, 3, 4, 128);
            badFootprint[RoomFootprintWire.Offset] = 2;
            p.DeliverCounterSample(badFootprint, handle, envelope);
            CheckEq(p.poseDropFootprint, 1, "pose-counters footprint drop counted after arrival");
            CheckEq(p.poseRxBySlot[1], 3, "pose-counters footprint drop counted after arrival at slot");

            p.DeliverCounterSample(Pose(Box(2, 2, 16, 16), 2, 1050, 2, 1.15f, 1f, 2f, 0, 3, 5, 130), handle, envelope);
            CheckEq(p.sameRevAccepted, 1, "pose-counters same rev counted");
            CheckEq(p.poseRxBySlot[1], 4, "pose-counters revision counts as arrival");
            p.DeliverCounterSample(Pose(Box(3, 3, 16, 16), 2, 1050, 2, 1.16f, 1f, 2f, 0, 3, 6, 132), handle, envelope);
            CheckEq(p.sameRevAccepted, 2, "pose-counters same rev counted twice");
            Console.WriteLine("counters rx1=" + p.poseRxBySlot[1] + " sameRev=" + p.sameRevAccepted
                + " dropSlot=" + p.poseDropSlot + " dropFootprint=" + p.poseDropFootprint
                + " dropEnvelope=" + p.poseDropEnvelope);
        }
#endif

        public static int Main(string[] args)
        {
            string outDirectory = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
            Directory.CreateDirectory(outDirectory);
            checks = 0;
            failures = 0;
            failedChecks.Clear();

            ResetCases();
            RevisionAfterResetCases();
            NewSampleAfterResetCases();
            HistoryCases();
            NegativeCases();
            GateCases();
#if POSE_COUNTERS
            CounterCases();
#endif

            rows.Insert(0, "case,netPosX,netPosY,netPosZ,lastPosX,lastPosY,lastPosZ,floor,poseUpdatedAt,lastPoseRenderTime,lastPacketTime,hasPos,historyCount");
            File.WriteAllLines(Path.Combine(outDirectory, "pose-availability.csv"), rows.ToArray());
            File.WriteAllLines(Path.Combine(outDirectory, "pose-availability.log"), logLines.ToArray());
            foreach (string failure in failedChecks) Console.WriteLine("FAILED " + failure);
            Console.WriteLine("HASPOS stage=" + Stage + " checks=" + checks + " failures=" + failures
                + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
