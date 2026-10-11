using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public object Dungeon = new object();
    public bool IsLoadingLevel;
}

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
        public readonly List<byte[]> Attempts = new List<byte[]>();
        public Func<PeerHandle, byte[], SendResult> adapter;
        public int Pending { get { return mineFlayerTrailPending.Count; } }
        public int HostErrors { get { return mineFlayerTrailHostErrors; } }
        public MineFlayerTrailSender Sender { get { return mineFlayerTrailSender; } }
        public bool HostReleased { get { return mineFlayerTrailWorld == null && !mineFlayerTrailBound; } }
        public float HostClock { get { return mineFlayerTrailHostClock; } }
        public void HostPeer(int id, int slot, float age)
        { peers[new PeerHandle { id = id }] = new Peer { assignedSlot = slot, lastRx = age }; }
        public void HostRemovePeer(int id) { peers.Remove(new PeerHandle { id = id }); }
        public void HostTick() { TickMineFlayerTrailSender(); }
        public void HostClear() { ClearMineFlayerTrailCaptures(); ClearMineFlayerTrailSender(); }
        public bool HostReserve() { double e, s; return ReserveMineFlayerTrailWork(out e, out s); }
        public void HostStamp(uint id, float at)
        { MineFlayerTrailCapture c; if (mineFlayerTrailPending.TryGetValue(id, out c)) c.sampledAt = at; }
        public void HostFloor(uint id)
        { MineFlayerTrailCapture c; if (mineFlayerTrailPending.TryGetValue(id, out c)) c.floor++; }
        public void HostPendingEnd(uint id)
        {
            PublishMineFlayerTrailCapture(new MineFlayerTrailCapture {
                id = id, floor = hostFloorCounter, sequence = 1, template = 1,
                sampledAt = Time.unscaledTime, ended = true
            });
        }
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

public static partial class MineFlayerTrailTests
{
    private static EtgMultiplayerPlugin TrailHost(int count = 64)
    {
        var f = new Fixture(); f.Start(count);
        var host = Host(f, 70000, 0); host.Queue(); EndFrame(host, 1);
        return host;
    }
    private static void HostTests()
    {
        var host = TrailHost();
        Check(host.Pending == 1 && host.Attempts.Count == 0 && host.Sender.Count == 0,
            "host EOF only registers borrowed capture");
        host.HostFrame(1.01f, false);
        Check(host.Sent.Count == 3 && host.Pending == 0 && host.Sender.AcceptedDatagrams == 3
            && host.workGovernor.WorkGranted(FrameWorkGovernor.WorkClassBulk) >= 4,
            "host real governor capture send");
        host.HostFrame(1.02f, false);
        Check(host.Sent.Count == 3, "host sample queued once");
        Time.unscaledTime = 1.03f; host.Remove(70000, true);
        Check(host.Pending == 1 && host.Captures == 0, "host removed end retained");
        host.HostFrame(1.04f, true);
        Check(host.Pending == 1 && host.Sent.Count == 3, "host end survives deferred frame");
        host.HostFrame(1.05f, false);
        Check(host.Sent.Count == 4 && (host.Sent[3][6] & 2) != 0 && host.Pending == 0,
            "host retained end sent once");
        host.HostFrame(1.06f, false);
        Check(host.Sent.Count == 4, "host removed end not repeated");

        host = TrailHost();
        for (uint id = 1; id < 256; id++) host.HostPendingEnd(id);
        Check(host.Pending == 256 && host.Errors == 0, "host pending table capacity");
        host.HostPendingEnd(256);
        Check(host.Pending == 256 && host.Errors == 1, "host pending table rejects excess");
        host.HostPendingEnd(70000);
        Check(host.Pending == 256 && host.Errors == 1, "host pending table allows existing replacement");
        host.HostClear();

        host = TrailHost();
        host.SendAllowed = false;
        host.HostFrame(1.01f, false, false);
        var blocked = host.Attempts.Count == 0 ? null : host.Attempts[0];
        host.HostTick();
        Check(host.Attempts.Count == 1 && host.Sender.AcceptedDatagrams == 0, "host one pump per open frame");
        host.workGovernor.EndFrame(1010, 16);
        host.HostFrame(1.02f, false);
        Check(blocked != null && host.Attempts.Count == 2 && ReferenceEquals(blocked, host.Attempts[1]),
            "host actual backpressure retains same packet");
        host.SendAllowed = true; host.HostFrame(1.03f, false);
        Check(host.Sent.Count == 3 && host.Sender.AcceptedDatagrams == 3, "host receipt resumes complete frame");

        host = TrailHost(); host.HostFrame(1.01f, true);
        Check(host.Pending == 1 && host.Sender.Count == 0 && host.Attempts.Count == 0
            && host.workGovernor.WorkDeferredCount(FrameWorkGovernor.WorkClassBulk) > 0, "host encoding budget defers");
        host.HostFrame(1.21f, false);
        Check(host.Pending == 0 && host.Sender.Count == 0 && host.Attempts.Count == 0,
            "host original sample deadline not refreshed");

        for (int condition = 0; condition < 11; condition++)
        {
            host = TrailHost(); host.SendAllowed = false; host.HostFrame(1.01f, false);
            EndFrame(host, 1.06f);
            switch (condition)
            {
                case 0: host.IsClient = true; break;
                case 1: host.hosting = false; break;
                case 2: host.sessionStarted = false; break;
                case 3: host.ready = false; break;
                case 4: GameManager.Instance.IsLoadingLevel = true; break;
                case 5: GameManager.Instance.Dungeon = null; break;
                case 6: GameManager.Instance.Dungeon = new object(); break;
                case 7: host.hostFloorCounter++; break;
                case 8: host.sessionEpoch++; break;
                case 9: host.wireSessionId = Guid.NewGuid(); break;
                case 10: GameManager.Instance = null; break;
            }
            host.Publish(70000);
            host.HostFrame(1.07f, false);
            Check(host.Sender.Count == 0 && host.Pending == 0 && host.Captures == 0 && host.Attempts.Count == 1
                && ((condition >= 6 && condition <= 9) || host.HostReleased),
                "host scope discards old frames " + condition);
            host.HostClear();
        }
        for (int condition = 0; condition < 2; condition++)
        {
            host = TrailHost();
            if (condition == 0) host.sessionEpoch = 0; else host.wireSessionId = Guid.Empty;
            host.HostFrame(1.01f, false);
            Check(host.HostReleased && host.Pending == 0 && host.Attempts.Count == 0,
                "host empty session admission " + condition);
        }
        host = TrailHost();
        host.HostPeer(1, 0, 0); host.HostPeer(2, 4, 0); host.HostPeer(3, 3, 8);
        host.HostFrame(1.01f, false);
        Check(host.Pending == 1 && host.Sender.Count == 0 && host.Attempts.Count == 0, "host peer eligibility");
        host.HostPeer(2, 2, 0); host.HostFrame(1.02f, false);
        Check(host.Sent.Count == 3, "host late eligible peer");
        host.HostClear();
        Check(host.HostReleased && host.Pending == 0 && host.Sender.RetainedBytes == 0, "host clear releases all storage");
        host.HostFrame(.1f, false);
        Check(host.HostClock == .1f, "host clear resets clock");

        foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f, .5f })
        {
            host = TrailHost(); host.HostFrame(invalid, false);
            Check(host.HostClock == 1 && host.Pending == 1 && host.Attempts.Count == 0,
                "host invalid clock preserves pending " + invalid);
        }
        foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 2f })
        {
            host = TrailHost(); host.HostStamp(70000, invalid); host.HostFrame(1.01f, false);
            Check(host.Pending == 0 && host.Sender.Count == 0 && host.Attempts.Count == 0,
                "host invalid sample timestamp dropped " + invalid);
        }
        host = TrailHost(); host.HostFloor(70000); host.HostFrame(1.01f, false);
        Check(host.Pending == 0 && host.Sender.Count == 0 && host.Attempts.Count == 0,
            "host sample floor dropped");
        host = TrailHost(); host.HostFrame(1.15f, false);
        host.HostFrame(1.21f, false);
        Check(host.Sender.ActiveCount == 0, "host delayed encode keeps original deadline");
        host = TrailHost();
        host.workGovernor.BeginFrame(1000);
        host.workGovernor.Enter(FrameWorkGovernor.PhaseControl, 1000);
        Time.realtimeSinceStartup = 1.01f;
        Check(!host.HostReserve(), "host reservation includes open outer phase");
        host.workGovernor.Exit(1010); host.workGovernor.EndFrame(1010, 16);

        host = TrailHost(4); host.HostPeer(2, 2, 0); host.HostPeer(3, 3, 0);
        host.adapter = delegate(PeerHandle p, byte[] b) { Time.realtimeSinceStartup += .01f; return SendResult.Sent; };
        host.HostFrame(1.01f, false);
        Check(host.Attempts.Count == 1 && host.Sender.AcceptedDatagrams == 1
            && host.workGovernor.WorkDeferredCount(FrameWorkGovernor.WorkClassBulk) > 0, "host datagram budget defers");
        host.adapter = null; host.HostFrame(1.03f, false);
        Check(host.Sender.AcceptedDatagrams == 3, "host deferred peers resume");

        host = TrailHost();
        host.SendAllowed = false; host.HostFrame(1.01f, false);
        Check(host.Sender.HasPending, "sender reports blocked work");
        EndFrame(host, 1.06f);
        host.SendAllowed = true; host.HostFrame(1.07f, false);
        Check(host.Sent.Count == 3 && host.Sender.HasPending,
            "host existing flight before replacement with one pump");
        host.HostFrame(1.08f, false);
        Check(host.Sent.Count == 6 && !host.Sender.HasPending, "sender delivered latest is not pending");
        host.HostRemovePeer(1); host.HostFrame(1.09f, false);
        Check(!host.Sender.HasPending, "sender absent peers not pending");

        host = TrailHost(4);
        var sustained = new MineFlayerTrailReplay();
        int completed = 0;
        host.adapter = delegate(PeerHandle p, byte[] b) {
            MineFlayerTrailWire.Frame frame;
            if (sustained.Receive(b, WireProtocol.Revision, Time.unscaledTime, out frame)) completed++;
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

        host = TrailHost(4);
        host.SendAllowed = false; host.HostFrame(1.01f, false);
        Time.unscaledTime = 1.02f; host.Remove(70000, true);
        host.SendAllowed = true; host.HostFrame(1.03f, false);
        Check(host.Sent.Count == 1 && (host.Sent[0][6] & 2) != 0,
            "host terminal preempts pending geometry");

        host = TrailHost(4);
        host.adapter = delegate(PeerHandle p, byte[] b) { Time.realtimeSinceStartup += .01f; throw new Exception("fixture"); };
        host.HostFrame(1.01f, false);
        Check(host.HostErrors == 1 && Math.Abs(host.workGovernor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk)
            - (.01 * .75 + FrameWorkGovernor.BulkSoftShareMs * .25)) < .000001,
            "host exception settles milliseconds");
    }
}
