using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public uint sessionEpoch = 1;
        public Guid wireSessionId = Guid.NewGuid();
        private const float PeerTimeout = 8;
        private sealed class Peer { public int assignedSlot; public float lastRx; }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        public readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        public readonly List<byte[]> sentSmoke = new List<byte[]>();
        public readonly List<PeerHandle> sentSmokePeers = new List<PeerHandle>();
        public Func<PeerHandle, byte[], SendResult> adapter;
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle peer)
        {
            sentSmoke.Add(packet); sentSmokePeers.Add(peer);
            return adapter == null ? SendResult.Sent : adapter(peer, packet);
        }
        public void HostPeer(int id, int slot, float age)
        { peers[new PeerHandle { id = id }] = new Peer { assignedSlot = slot, lastRx = age }; }
        public void HostRemovePeer(int id) { peers.Remove(new PeerHandle { id = id }); }
        public void HostTick() { TickCannonbalrogSmokeSender(); }
        public void HostClear() { ClearCannonbalrogSmokeSender(); }
        public CannonbalrogSmokeSender HostSender { get { return cannonbalrogSmokeHostState.cannonbalrogSmokeSender; } }
        public bool HostReleased { get { return cannonbalrogSmokeHostState.cannonbalrogSmokeWorld == null && !cannonbalrogSmokeHostState.cannonbalrogSmokeHostBound; } }
        public float HostClock { get { return cannonbalrogSmokeHostState.cannonbalrogSmokeHostClock; } }
        public int HostErrors { get { return cannonbalrogSmokeHostState.cannonbalrogSmokeHostErrors; } }
        public long SmokeCompleted { get { return SmokeField<long>(SmokeState, "cannonbalrogSmokeCompleted"); } }
        public long SmokeApplied { get { return SmokeField<long>(SmokeState, "cannonbalrogSmokeApplied"); } }
        public void HostLog(float now) { LogCannonbalrogSmokeHost(now); }
        public void CaptureFloor(int id, int floor) { FixtureCaptures[id].floor = floor; }
        public void CaptureSequence(int id, uint sequence) { FixtureCaptures[id].frame.Sequence = sequence; }
        public void HostSample(CannonbalrogSmokeCodec.Frame frame, float now)
        {
            var capture = FixtureCaptures[frame.EnemyId];
            capture.frame = frame;
            capture.sequence = frame.Sequence;
            capture.sampledAt = now;
        }
        public bool HostReserve() { double estimate, start; return ReserveCannonbalrogSmokeWork(out estimate, out start); }
        public void HostFrame(float now, bool spent, bool finish = true)
        {
            Time.unscaledTime = Time.realtimeSinceStartup = now;
            workGovernor.BeginFrame(now * 1000.0);
            if (spent)
            {
                workGovernor.Enter(FrameWorkGovernor.PhaseControl, now * 1000.0 - 10);
                workGovernor.Exit(now * 1000.0);
            }
            HostTick();
            if (finish) workGovernor.EndFrame(Time.realtimeSinceStartup * 1000.0, 16);
        }
    }
}

public static partial class CannonbalrogSmokeTests
{
    static EtgMultiplayerPlugin SmokeHost(Fixture f)
    {
        GameManager.Instance = new GameManager();
        GameManager.Instance.PrimaryPlayer.CurrentRoom = GameManager.Instance.Dungeon.data.room;
        var host = CaptureHost(f, 12);
        host.HostPeer(1, 1, 0);
        host.Queue(); EndFrame(host, 1);
        return host;
    }
    static void SmokeHostCases()
    {
        var f = new Fixture(); var host = SmokeHost(f);
        var replay = new CannonbalrogSmokeReplay();
        CannonbalrogSmokeCodec.Frame complete = null;
        host.adapter = delegate(PeerHandle p, byte[] b) {
            CannonbalrogSmokeCodec.Frame frame;
            if (replay.Receive(b, SmokeRevision, Time.unscaledTime, out frame)) complete = frame;
            return SendResult.Sent;
        };
        host.HostFrame(1.01f, false);
        Check(complete != null && complete.Sequence == 1 && complete.Systems[2].Count == 1
            && complete.Systems[2].Particles[0].Position.x == 3, "host captured wire roundtrip");
        Check(host.HostSender.AcceptedDatagrams > 0
            && host.workGovernor.WorkGranted(FrameWorkGovernor.WorkClassBulk) >= 2, "host actual governor reserves");
        int first = host.sentSmoke.Count;
        host.HostFrame(1.02f, false);
        Check(host.sentSmoke.Count == first, "host does not requeue same sample");
        host.Remove(12); EndFrame(host, 1.06f); host.HostFrame(1.07f, false);
        Check(complete != null && complete.Ended, "host capture end reaches receiver");

        f = new Fixture(); host = SmokeHost(f);
        host.adapter = delegate(PeerHandle p, byte[] b) { return SendResult.WouldBlock; };
        host.HostFrame(1.01f, false, false);
        byte[] pending = host.sentSmoke.Count == 0 ? null : host.sentSmoke[0];
        Check(host.sentSmoke.Count == 1 && host.HostSender.AcceptedDatagrams == 0, "host uses adapter receipt");
        host.HostTick();
        Check(host.sentSmoke.Count == 1, "host one pump per governor frame");
        host.workGovernor.EndFrame(Time.realtimeSinceStartup * 1000.0, 16);
        host.HostFrame(1.02f, false);
        Check(pending != null && host.sentSmoke.Count == 2 && ReferenceEquals(pending, host.sentSmoke[1]),
            "host retains backpressured datagram");
        host.HostFrame(1.205f, false);
        Check(host.HostSender.AbortedFlights == 1 && host.sentSmoke.Count == 2, "host sample deadline not queue time");

        f = new Fixture(); host = SmokeHost(f);
        host.HostFrame(1.01f, true);
        Check(host.HostSender.Count == 0 && host.sentSmoke.Count == 0
            && host.workGovernor.WorkDeferredCount(FrameWorkGovernor.WorkClassBulk) > 0, "host budget defers encoding");
        host.HostFrame(1.02f, false);
        Check(host.HostSender.AcceptedDatagrams > 0, "host deferred sample resumes");
        var governorHost = new EtgMultiplayerPlugin();
        governorHost.workGovernor.BeginFrame(1000);
        governorHost.workGovernor.Enter(FrameWorkGovernor.PhaseControl, 1000);
        Time.realtimeSinceStartup = 1.01f;
        Check(!governorHost.HostReserve(), "host reservation includes open outer phase");
        governorHost.workGovernor.EndFrame(1010, 16);
        f = new Fixture(); host = SmokeHost(f); host.HostFrame(1.21f, false);
        Check(host.HostSender.Count == 0 && host.sentSmoke.Count == 0, "host never queues stale borrowed sample");
        f = new Fixture(); host = SmokeHost(f); host.CaptureFloor(12, 8); host.HostFrame(1.01f, false);
        Check(host.HostSender.Count == 0, "host excludes old floor capture");
        f = new Fixture(); host = SmokeHost(f); host.CaptureSequence(12, 0); host.HostFrame(1.01f, false);
        host.CaptureSequence(12, 1); host.HostFrame(1.02f, false);
        Check(host.HostSender.AcceptedDatagrams > 0, "host failed queue does not consume sequence");

        for (int reason = 0; reason < 9; reason++)
        {
            f = new Fixture(); host = SmokeHost(f);
            host.adapter = delegate(PeerHandle p, byte[] b) { return SendResult.WouldBlock; };
            host.HostFrame(1.01f, false);
            if (reason == 0) host.IsClient = true;
            if (reason == 1) host.hosting = false;
            if (reason == 2) host.sessionStarted = false;
            if (reason == 3) host.ready = false;
            if (reason == 4) GameManager.Instance = null;
            if (reason == 5) GameManager.Instance.IsLoadingLevel = true;
            if (reason == 6) host.sessionEpoch = 0;
            if (reason == 7) host.wireSessionId = Guid.Empty;
            if (reason == 8) GameManager.Instance.Dungeon = null;
            host.HostFrame(1.02f, false);
            Check(host.HostReleased && host.HostSender.Count == 0 && host.Captures == 0
                && host.Routine == null && host.sentSmoke.Count == 1, "host invalidation " + reason);
        }
        for (int reason = 0; reason < 4; reason++)
        {
            f = new Fixture(); host = SmokeHost(f);
            host.adapter = delegate(PeerHandle p, byte[] b) { return SendResult.WouldBlock; };
            host.HostFrame(1.01f, false);
            if (reason == 0) GameManager.Instance.Dungeon = new Dungeonator.Dungeon();
            if (reason == 1) host.hostFloorCounter++;
            if (reason == 2) host.sessionEpoch++;
            if (reason == 3) host.wireSessionId = Guid.NewGuid();
            host.HostFrame(1.02f, false);
            Check(host.HostSender.Count == 0 && host.Captures == 0 && host.sentSmoke.Count == 1,
                "host changed scope " + reason);
        }
        for (int reason = 0; reason < 3; reason++)
        {
            f = new Fixture(); host = SmokeHost(f);
            host.HostPeer(1, reason == 0 ? 0 : reason == 1 ? 4 : 1, reason == 2 ? 8 : 0);
            host.HostFrame(1.01f, false);
            Check(host.HostSender.Count == 0 && host.sentSmoke.Count == 0, "host peer admission " + reason);
        }
        f = new Fixture(); host = SmokeHost(f);
        host.HostPeer(2, 2, 0); host.HostPeer(3, 3, 0);
        host.HostFrame(1.01f, false);
        Check(host.sentSmokePeers.Exists(p => p.id == 1) && host.sentSmokePeers.Exists(p => p.id == 2)
            && host.sentSmokePeers.Exists(p => p.id == 3), "host sends each admitted peer");
        f = new Fixture(); host = SmokeHost(f);
        host.HostPeer(2, 2, 0); host.HostPeer(3, 3, 0);
        host.adapter = delegate(PeerHandle p, byte[] b) {
            Time.realtimeSinceStartup += 0.01f; return SendResult.Sent;
        };
        host.HostFrame(1.01f, false);
        Check(host.sentSmoke.Count == 1
            && host.workGovernor.WorkDeferredCount(FrameWorkGovernor.WorkClassBulk) > 0,
            "host each datagram obeys measured budget");
        host.adapter = null; host.HostFrame(1.02f, false);
        Check(host.sentSmoke.Count == 3, "host budget preserves other peers");
        f = new Fixture(); host = SmokeHost(f);
        host.adapter = delegate(PeerHandle p, byte[] b) { return SendResult.WouldBlock; };
        host.HostFrame(1.01f, false); host.HostRemovePeer(1); host.HostPeer(2, 1, 0);
        host.HostFrame(1.02f, false);
        Check(host.sentSmoke.Count == 2 && host.sentSmokePeers[1].id == 2
            && SmokeChunk(host.sentSmoke[1]) == 0, "host peer replacement drops previous cursor");

        for (int i = 0; i < 5; i++)
        {
            f = new Fixture(); host = SmokeHost(f); host.HostFrame(1.01f, false);
            var bad = new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f, 1f };
            host.HostFrame(bad[i], false);
            Check(host.HostClock == 1.01f, "host invalid clock " + i);
        }
        f = new Fixture(); host = SmokeHost(f);
        host.adapter = delegate(PeerHandle p, byte[] b) {
            Time.realtimeSinceStartup += 0.01f;
            throw new InvalidOperationException("test adapter");
        };
        host.HostFrame(1.01f, false);
        Check(host.HostErrors == 1 && host.HostSender.AbortedFlights == 1
            && host.workGovernor.LastUnionMs >= 9
            && Math.Abs(host.workGovernor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk)
                - (0.01 * 0.75 + FrameWorkGovernor.BulkSoftShareMs * 0.25)) < 0.000001,
            "host exception settles measured work");
        host.HostClear();
        Check(host.HostReleased && host.HostSender.Count == 0, "host clear releases sender scope");

        f = new Fixture(); host = SmokeHost(f);
        var client = new EtgMultiplayerPlugin { IsClient = true, template = f.actor };
        client.Enroll(12, f.actor, 7);
        host.adapter = delegate(PeerHandle p, byte[] b) { client.SmokePacket(b); return SendResult.Sent; };
        host.HostFrame(1.01f, false); client.SmokeTick();
        Check(client.SmokeView(12) != null && SmokeUploads(client, 12) == 3,
            "host capture sender receiver pure view integration");
        var otherClient = new EtgMultiplayerPlugin { IsClient = true, template = f.actor };
        otherClient.Enroll(12, f.actor, 7);
        Check(otherClient.SmokeStreams == 0, "second client starts without first client's replay");
        foreach (var packet in host.sentSmoke) otherClient.SmokePacket(packet);
        otherClient.SmokeTick();
        client.SmokeClear();
        Check(otherClient.SmokeView(12) != null && otherClient.SmokeApplied == 1,
            "clearing one client preserves the other client's smoke view");
        otherClient.SmokeClear();

        f = new Fixture(); host = SmokeHost(f);
        host.adapter = delegate(PeerHandle p, byte[] b) { return SendResult.WouldBlock; };
        host.HostFrame(1.01f, false);
        Check(host.HostSender.HasPending, "sender reports blocked work");
        EndFrame(host, 1.06f); host.adapter = null;
        host.HostFrame(1.07f, false);
        Check(host.sentSmoke.Count == 2 && host.HostSender.HasPending,
            "host existing flight before replacement with one pump");
        host.HostFrame(1.08f, false);
        Check(host.sentSmoke.Count == 3 && !host.HostSender.HasPending,
            "sender delivered latest is not pending");
        host.HostRemovePeer(1); host.HostFrame(1.09f, false);
        Check(!host.HostSender.HasPending, "sender absent peers not pending");

        f = new Fixture(); host = SmokeHost(f);
        var sustained = new CannonbalrogSmokeReplay();
        int completed = 0;
        host.adapter = delegate(PeerHandle p, byte[] b) {
            CannonbalrogSmokeCodec.Frame frame;
            if (sustained.Receive(b, SmokeRevision, Time.unscaledTime, out frame)) completed++;
            return SendResult.Sent;
        };
        try
        {
            Time.readStep = .00006f;
            for (int tick = 0; tick < 12; tick++)
            {
                float now = 1.01f + tick * .06f;
                if (tick != 0) EndFrame(host, now - .01f);
                host.HostFrame(now, false);
            }
        }
        finally { Time.readStep = 0; }
        Check(completed >= 5 && host.HostErrors == 0,
            "host sustained captures cannot starve queued sends");

        f = new Fixture(); host = SmokeHost(f);
        host.adapter = delegate(PeerHandle p, byte[] b) { return SendResult.WouldBlock; };
        host.HostFrame(1.01f, false); host.Remove(12); EndFrame(host, 1.06f);
        CannonbalrogSmokeCodec.Frame ended = null;
        var terminal = new CannonbalrogSmokeReplay();
        host.adapter = delegate(PeerHandle p, byte[] b) {
            CannonbalrogSmokeCodec.Frame frame;
            if (terminal.Receive(b, SmokeRevision, Time.unscaledTime, out frame)) ended = frame;
            return SendResult.Sent;
        };
        host.HostFrame(1.07f, false);
        Check(host.sentSmoke.Count == 2 && ended != null && ended.Ended,
            "host terminal preempts pending particles");

        var sender = SmokeSender(1);
        var source = SmokeFrame(12, 1, 2);
        Check(sender.Queue(source, 1.1f, 1), "sender accepts delayed fresh sample");
        int sent = SendSmoke(sender, 1.205f, 32, delegate(PeerHandle p, byte[] b) { return SendResult.Sent; });
        Check(sent == 0 && sender.ExpiredBlobs == 1, "sender retains sample origin deadline");
        foreach (float at in new[] { float.NaN, float.PositiveInfinity, -1f, 2f, 0.8f })
            Check(!SmokeSender(1).Queue(source, 1.1f, at), "sender rejects invalid capture time " + at);
        SmokeBatchBudget();
        SmokeTwoPeers();
        SmokeDiagnosticCases();
    }
    static void SmokeBatchBudget()
    {
        var host = SmokeHost(new Fixture());
        host.HostPeer(2, 2, 0); host.HostPeer(3, 3, 0);
        host.adapter = delegate { Time.realtimeSinceStartup += .00018f; return SendResult.Sent; };
        host.HostFrame(1.01f, false);
        Check(host.sentSmoke.Count == 2 && host.HostSender.HasPending, "batch time limits sends even in an empty frame");
        var other = SmokeHost(new Fixture());
        other.HostFrame(1.01f, false);
        other.HostClear();
        Check(other.sentSmoke.Count == 1 && host.HostSender.HasPending && host.HostSender.AcceptedDatagrams == 2,
            "other host cannot send or clear pending peer work");

        host = SmokeHost(new Fixture());
        host.HostPeer(2, 2, 0); host.HostPeer(3, 3, 0);
        host.adapter = delegate { Time.realtimeSinceStartup += .00009f; return SendResult.Sent; };
        Time.unscaledTime = Time.realtimeSinceStartup = 1.01f;
        host.workGovernor.BeginFrame(1010);
        host.workGovernor.Enter(FrameWorkGovernor.PhaseControl, 1006.4);
        Check(host.workGovernor.TryReserveWork(FrameWorkGovernor.WorkClassControl, .20, 1006.4), "control work admitted");
        host.HostTick();
        host.workGovernor.Exit(Time.realtimeSinceStartup * 1000.0);
        host.workGovernor.EndFrame(Time.realtimeSinceStartup * 1000.0, 16);
        Check(host.sentSmoke.Count == 2 && host.HostSender.HasPending,
            "reserve only unused control time; defer before batch time runs out");
        host.HostFrame(1.035f, false);
        Check(host.sentSmoke.Count == 3 && !host.HostSender.HasPending, "deferred peer resumes next frame");
    }
    static void SmokeTwoPeers()
    {
        var host = SmokeHost(new Fixture());
        host.HostPeer(2, 2, 0);
        var clients = new[] { new CannonbalrogSmokeReplay(), new CannonbalrogSmokeReplay() };
        var received = new int[2];
        var ended = new bool[2];
        host.adapter = delegate(PeerHandle peer, byte[] packet) {
            Time.realtimeSinceStartup += .00004f;
            CannonbalrogSmokeCodec.Frame decoded;
            int slot = (int)peer.id - 1;
            if (clients[slot].Receive(packet, SmokeRevision, Time.unscaledTime, out decoded))
            {
                if (decoded.Ended) ended[slot] = true;
                else received[slot]++;
            }
            return SendResult.Sent;
        };
        int particles = 500;
        while (particles < 5000 && SmokePrepare(SmokeFrame(12, 1, particles)).Chunks < 16) particles += 50;
        Check(SmokePrepare(SmokeFrame(12, 1, particles)).Chunks == 16, "representative 16-chunk smoke sample");
        for (int tick = 0; tick < 41; tick++)
        {
            float now = 1f + tick * .025f;
            if (tick % 2 == 0) host.HostSample(SmokeFrame(12, (uint)(1 + tick / 2), particles), now);
            int before = host.sentSmoke.Count;
            host.HostFrame(now, false);
            Check(host.sentSmoke.Count - before <= 8, "bounded smoke service");
        }
        Check(received[0] > 0 && received[1] > 0 && !ended[0] && !ended[1], "both peers decode live smoke before death");
        int sent = host.sentSmoke.Count;
        for (int peer = 1; peer <= 2; peer++)
        {
            int last = host.sentSmokePeers.FindLastIndex(handle => handle.id == peer);
            Check(last >= 0 && SmokeChunk(host.sentSmoke[last]) < 15, "partial smoke at death for peer " + peer);
        }
        host.Remove(12); EndFrame(host, 2.01f);
        host.HostFrame(2.02f, false); host.HostFrame(2.045f, false);
        Check(ended[0] && ended[1] && !host.HostSender.HasPending && host.sentSmoke.Count == sent + 2, "terminal cancels both flights");
    }
    static void SmokeDiagnosticCases()
    {
        var f = new Fixture(); var host = SmokeHost(f);
        f.systems[0].live = new[] { Native(1), Native(2) };
        f.systems[1].live = new[] { Native(1), Native(2), Native(3) };
        f.systems[2].live = new[] { Native(1), Native(2), Native(3), Native(4) };
        EndFrame(host, 1.06f);
        f.systems[0].live = new[] { Native(1) };
        f.systems[1].live = new[] { Native(1) };
        f.systems[2].live = new[] { Native(1) };
        EndFrame(host, 1.12f);
        host.HostLog(9.9f);
        Check(host.smokeLogs.Count == 0, "smoke host diagnostic throttled");
        host.HostLog(10);
        Check(host.smokeLogs.Count == 2 && host.smokeLogs[1].Contains("samples=3 peakMain=2 peakTrail=3 peakRoom=4"),
            "smoke diagnostics retain actual sampled peaks");
        int reads = f.systems[0].reads;
        host.HostLog(10); host.HostLog(19.9f);
        Check(host.smokeLogs.Count == 2 && f.systems[0].reads == reads,
            "smoke diagnostics do not sample or repeat");
        host.HostLog(20);
        Check(host.smokeLogs.Count == 4, "smoke diagnostic next interval");
        host.failLog = true; bool threw = false;
        try { host.HostLog(30); } catch { threw = true; }
        Check(!threw && host.HostErrors == 0, "smoke diagnostic failure is isolated");
        host.failLog = false; host.HostClear(); host.HostLog(10);
        Check(host.smokeLogs.Count == 6, "smoke diagnostic clock reset");
        host.Clear(); int prior = host.smokeLogs.Count; host.HostLog(50);
        Check(host.smokeLogs.Count == prior, "smoke empty host has no diagnostic");

        f = new Fixture(); host = SmokeHost(f);
        for (int id = 20; id < 31; id++) host.Enroll(id, f.actor, 7);
        EndFrame(host, 1.06f); host.HostLog(10);
        Check(host.smokeLogs.Count == 9, "smoke diagnostic owner cap");

        f = new Fixture(); host = SmokeHost(f);
        var client = new EtgMultiplayerPlugin { IsClient = true, template = f.actor };
        client.Enroll(12, f.actor, 7);
        host.adapter = delegate(PeerHandle p, byte[] b) { client.SmokePacket(b); return SendResult.Sent; };
        host.HostFrame(1.01f, false); client.SmokeTick(); client.SmokeTick();
        foreach (var packet in host.sentSmoke) client.SmokePacket(packet);
        client.SmokeTick();
        Check(client.SmokeCompleted == 1 && client.SmokeApplied == 1,
            "smoke client counts complete and applied once");
        Time.unscaledTime = 10; client.SmokeTick();
        Check(client.smokeLogs.Count == 1
            && client.smokeLogs[0].Contains("complete=1 applied=1 views=0 errors=0"),
            "smoke client diagnostic distinguishes stale view");
        client.SmokeTick();
        Check(client.smokeLogs.Count == 1, "smoke client diagnostic throttled");
        client.failLog = true; Time.unscaledTime = 20; threw = false;
        try { client.SmokeTick(); } catch { threw = true; }
        Check(!threw, "smoke client diagnostic failure isolated");
        client.failLog = false; client.SmokeClear();
        Check(client.SmokeCompleted == 0 && client.SmokeApplied == 0, "smoke client diagnostics cleared");
        var next = SmokePrepare(SmokeFrame(12, 1, 1));
        for (int chunk = 0; chunk < next.Chunks; chunk++) client.SmokePacket(next.Packet(chunk, SmokeRevision));
        client.SmokeTick();
        Check(client.smokeLogs.Count == 2 && client.smokeLogs[1].Contains("complete=1 applied=1 views=1"),
            "smoke client diagnostic clock reset");
        client.SmokeClear();
    }
}
