using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using EtgMultiplayer;

public static class HybridTransportAndMidRunJoinTests
{
    private sealed class FakeTransport : ITransport
    {
        public TransportState CurrentState = TransportState.Listening;
        public int MaxBytes = 1200;
        public readonly Queue<ReceivedPacket> Inbox = new Queue<ReceivedPacket>();
        public readonly List<int> SentPeerIds = new List<int>();
        public readonly List<int> ClosedPeerIds = new List<int>();
        public int ReceiveCalls;

        public TransportState State { get { return CurrentState; } }
        public int MaxDatagramBytes { get { return MaxBytes; } }

        public ReceiveResult Receive(out ReceivedPacket packet)
        {
            ReceiveCalls++;
            if (Inbox.Count == 0) { packet = null; return ReceiveResult.Empty; }
            packet = Inbox.Dequeue();
            return ReceiveResult.Packet;
        }

        public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer, int offset, int count)
        {
            if (CurrentState == TransportState.Closed || CurrentState == TransportState.Failed)
                return SendResult.NotConnected;
            SentPeerIds.Add(peer.id);
            return SendResult.Sent;
        }

        public void Close(PeerHandle peer, DisconnectReason reason)
        {
            ClosedPeerIds.Add(peer.id);
        }

        public void Dispose() { CurrentState = TransportState.Closed; }
    }

    private sealed class FakeBatchSteamTransport : ITransport, IReadySendBatch, IPeerConnectionProbe, IPeerCongestionProbe
    {
        public TransportState CurrentState = TransportState.Listening;
        public int MaxBytes = 1100;
        public readonly Queue<ReceivedPacket> Inbox = new Queue<ReceivedPacket>();
        public readonly List<int> SentPeerIds = new List<int>();
        public readonly List<int> BatchSentPeerIds = new List<int>();
        public readonly List<int> ClosedPeerIds = new List<int>();
        public readonly HashSet<int> ConnectedPeers = new HashSet<int>();
        public readonly HashSet<int> CongestedPeers = new HashSet<int>();

        public TransportState State { get { return CurrentState; } }
        public int MaxDatagramBytes { get { return MaxBytes; } }

        public ReceiveResult Receive(out ReceivedPacket packet)
        {
            if (Inbox.Count == 0) { packet = null; return ReceiveResult.Empty; }
            packet = Inbox.Dequeue();
            return ReceiveResult.Packet;
        }

        public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer, int offset, int count)
        {
            if (CurrentState == TransportState.Closed || CurrentState == TransportState.Failed)
                return SendResult.NotConnected;
            SentPeerIds.Add(peer.id);
            return SendResult.Sent;
        }

        public void TrySendBatch(SteamSocketSend[] entries, int count)
        {
            for (int i = 0; i < count; i++)
            {
                BatchSentPeerIds.Add(entries[i].Peer.id);
                entries[i].Result = CurrentState == TransportState.Closed || CurrentState == TransportState.Failed
                    ? SendResult.NotConnected
                    : CongestedPeers.Contains(entries[i].Peer.id) ? SendResult.WouldBlock : SendResult.Sent;
            }
        }

        public bool IsPeerConnected(PeerHandle peer) { return ConnectedPeers.Contains(peer.id); }
        public bool IsPeerCongested(PeerHandle peer) { return CongestedPeers.Contains(peer.id); }
        public void Close(PeerHandle peer, DisconnectReason reason) { ClosedPeerIds.Add(peer.id); }
        public void Dispose() { CurrentState = TransportState.Closed; }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception("ASSERT FAILED: " + message);
    }

#if HYBRID_LAN_DRAIN
    private static int SteamBurstOverFrames(bool passScoped)
    {
        FakeTransport udp = new FakeTransport();
        FakeTransport steam = new FakeTransport();
        CompositeHostTransport hybrid = new CompositeHostTransport(udp, steam);
        const int frames = 120;
        const int burst = 32;
        PeerHandle steamPeer = new PeerHandle { id = 303 };
        ReceivedPacket sample = new ReceivedPacket { peer = steamPeer, buffer = new byte[] { 2 }, count = 1 };
        int forwarded = 0;
        for (int frame = 0; frame < frames; frame++)
        {
            bool lanDrained = false;
            for (int index = 0; index < burst; index++) steam.Inbox.Enqueue(sample);
            for (int index = 0; index <= burst; index++)
            {
                ReceivedPacket packet;
                ReceiveResult result = passScoped
                    ? ((ILanDrainReceive)hybrid).Receive(out packet, ref lanDrained) : hybrid.Receive(out packet);
                if (index == burst) Assert(result == ReceiveResult.Empty, "the pass terminates at Empty");
                else
                {
                    Assert(result == ReceiveResult.Packet && packet == sample, "every Steam packet is forwarded");
                    forwarded++;
                }
            }
            if (passScoped) Assert(lanDrained && udp.ReceiveCalls == frame + 1, "probe empty UDP once per pass");
        }
        Console.WriteLine("HYBRID_UDP_PROBES passScoped={0} frames={1} forwarded={2} udpReceiveCalls={3}",
            passScoped, frames, forwarded, udp.ReceiveCalls);
        return udp.ReceiveCalls;
    }

    private static void LanDrainChecks()
    {
        Assert(SteamBurstOverFrames(false) == 2040, "uncached case probes empty UDP on alternate attempts and fallback");
        Assert(SteamBurstOverFrames(true) == 120, "cached case probes empty UDP once per frame");

        FakeTransport udp = new FakeTransport();
        FakeTransport steam = new FakeTransport();
        ILanDrainReceive hybrid = new CompositeHostTransport(udp, steam);
        PeerHandle lanPeer = new PeerHandle { id = 300, endpoint = new IPEndPoint(IPAddress.Loopback, 7778) };
        ReceivedPacket lan = new ReceivedPacket { peer = lanPeer, count = 1 };
        ReceivedPacket steamPacket = new ReceivedPacket { peer = new PeerHandle { id = 301 }, count = 1 };
        for (int index = 0; index < 4; index++)
        {
            udp.Inbox.Enqueue(lan);
            steam.Inbox.Enqueue(steamPacket);
        }
        bool lanDrained = false;
        for (int index = 0; index < 8; index++)
        {
            ReceivedPacket packet;
            Assert(hybrid.Receive(out packet, ref lanDrained) == ReceiveResult.Packet
                && packet == (index % 2 == 0 ? lan : steamPacket), "both busy backends alternate fairly");
        }

        IPEndPoint destination;
        using (ITransport loopback = EtgMultiplayerPlugin.BindHybridFixtureLan(out destination))
        using (UdpClient sender = new UdpClient())
        {
            FakeTransport busySteam = new FakeTransport();
            CompositeHostTransport dualStack = new CompositeHostTransport(loopback, busySteam);
            lanDrained = false;
            busySteam.Inbox.Enqueue(steamPacket);
            ReceivedPacket first;
            Assert(((ILanDrainReceive)dualStack).Receive(out first, ref lanDrained) == ReceiveResult.Packet
                && first == steamPacket && lanDrained, "first pass records real empty LAN while delivering Steam");
            sender.Send(new byte[] { 49 }, 1, destination);
            busySteam.Inbox.Enqueue(steamPacket);
            Assert(((ILanDrainReceive)dualStack).Receive(out first, ref lanDrained) == ReceiveResult.Packet
                && first == steamPacket, "empty LAN remains cached for the current pass");

            var timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < 2000)
            {
                lanDrained = false;
                busySteam.Inbox.Enqueue(steamPacket);
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    ReceivedPacket incoming;
                    ReceiveResult result = ((ILanDrainReceive)dualStack).Receive(out incoming, ref lanDrained);
                    if (result != ReceiveResult.Packet || incoming == steamPacket) continue;
                    Assert(incoming.count == 1 && incoming.buffer[incoming.offset] == 49
                        && dualStack.GetPeerOrigin(incoming.peer) == PeerTransportOrigin.Lan, "new real LAN sender is routed correctly");
                    Console.WriteLine("HYBRID_UDP_LOOPBACK newLan=true steamBusy=true");
                    return;
                }
                System.Threading.Thread.Sleep(1);
            }
            throw new TimeoutException("The next receive passes never discovered the new LAN sender.");
        }
    }
#endif

    public static int Main()
    {
#if HYBRID_LAN_DRAIN
        LanDrainChecks();
#endif
        // 1. CompositeHostTransport dual-stack receive + routing
        FakeTransport udp = new FakeTransport { MaxBytes = 1200 };
        FakeTransport steam = new FakeTransport { MaxBytes = 1100 };
        CompositeHostTransport hybrid = new CompositeHostTransport(udp, steam);

        Assert(hybrid.State == TransportState.Listening, "hybrid should be Listening");
        Assert(hybrid.MaxDatagramBytes == 1100, "hybrid MaxDatagramBytes should be min(1200, 1100)");

        PeerHandle lanPeer = new PeerHandle { id = 101, endpoint = new IPEndPoint(IPAddress.Loopback, 7778) };
        PeerHandle steamPeer = new PeerHandle { id = 102, endpoint = null };

        udp.Inbox.Enqueue(new ReceivedPacket { peer = lanPeer, buffer = new byte[] { 1 }, count = 1 });
        steam.Inbox.Enqueue(new ReceivedPacket { peer = steamPeer, buffer = new byte[] { 2 }, count = 1 });

        ReceivedPacket p1;
        ReceivedPacket p2;
        ReceivedPacket p3;
        Assert(hybrid.Receive(out p1) == ReceiveResult.Packet, "first receive should return packet");
        Assert(hybrid.Receive(out p2) == ReceiveResult.Packet, "second receive should return packet");
        Assert(hybrid.Receive(out p3) == ReceiveResult.Empty, "third receive should be Empty");

        Assert(hybrid.GetPeerOrigin(lanPeer) == PeerTransportOrigin.Lan, "lanPeer origin should be Lan");
        Assert(hybrid.GetPeerOrigin(steamPeer) == PeerTransportOrigin.Steam, "steamPeer origin should be Steam");

        TransportSendPolicy policy = new TransportSendPolicy { Channel = ChannelId.Control, Delivery = DeliveryKind.Reliable };
        Assert(hybrid.TrySend(lanPeer, policy, new byte[] { 9 }, 0, 1) == SendResult.Sent, "send to lanPeer should succeed");
        Assert(hybrid.TrySend(steamPeer, policy, new byte[] { 8 }, 0, 1) == SendResult.Sent, "send to steamPeer should succeed");
        Assert(udp.SentPeerIds.Count == 1 && udp.SentPeerIds[0] == lanPeer.id, "udp should receive only lanPeer send");
        Assert(steam.SentPeerIds.Count == 1 && steam.SentPeerIds[0] == steamPeer.id, "steam should receive only steamPeer send");

        hybrid.Close(lanPeer, DisconnectReason.LocalClose);
        Assert(udp.ClosedPeerIds.Count == 1 && udp.ClosedPeerIds[0] == lanPeer.id, "udp should close lanPeer");
        Assert(steam.ClosedPeerIds.Count == 0, "steam should not close lanPeer");

        // Graceful degradation when Steam closes
        steam.CurrentState = TransportState.Closed;
        Assert(hybrid.State == TransportState.Listening, "hybrid stays Listening while udp is alive");
        Assert(hybrid.TrySend(steamPeer, policy, new byte[] { 8 }, 0, 1) == SendResult.NotConnected, "closed steam returns NotConnected");
        Assert(hybrid.TrySend(lanPeer, policy, new byte[] { 9 }, 0, 1) == SendResult.Sent, "udp peer still works");

        // 2. SteamRejoinRules backward compatibility + mid-run join
        string hostRejoinList = "76561198000000001";
        string strangerId = "76561198000000099";
        Assert(!SteamRejoinRules.CanJoin(false, "in_run", hostRejoinList, strangerId), "legacy CanJoin denies stranger in_run");
        Assert(SteamRejoinRules.CanJoin(false, "in_run", hostRejoinList, "76561198000000001"), "legacy CanJoin allows returning member");
        Assert(SteamRejoinRules.CanJoin(false, "in_run", hostRejoinList, strangerId, true, 2, 4), "mid-run join allows stranger when enabled and free slot");
        Assert(!SteamRejoinRules.CanJoin(false, "in_run", hostRejoinList, strangerId, true, 4, 4), "mid-run join denies stranger when room full");
        Assert(!SteamRejoinRules.CanJoin(false, "in_run", hostRejoinList, strangerId, false, 2, 4), "mid-run join denies stranger when disabled");
        Assert(SteamRejoinRules.SdkJoinable(false, "in_run", 0, true, 1, 4), "SdkJoinable stays open in_run when mid-run join enabled");
        Assert(!SteamRejoinRules.SdkJoinable(false, "in_run", 0, false, 1, 4), "SdkJoinable closes in_run when mid-run join disabled and no retained clients");
        Assert(SteamRejoinRules.SdkJoinable(true, "lobby", 0, true, 3, 4), "SdkJoinable allows lobby join when combined seats < capacity");
        Assert(!SteamRejoinRules.SdkJoinable(true, "lobby", 0, true, 4, 4), "SdkJoinable closes lobby when combined seats >= capacity");
        Assert(SteamRejoinRules.SdkJoinable(true, "lobby", 0), "legacy 3-arg SdkJoinable stays compatible");

        // 2b. CompositeHostTransport probes, batch splitting, ForgetPeer
        FakeTransport batchUdp = new FakeTransport { MaxBytes = 1200 };
        FakeBatchSteamTransport batchSteam = new FakeBatchSteamTransport { MaxBytes = 1100 };
        CompositeHostTransport batchHybrid = new CompositeHostTransport(batchUdp, batchSteam);
        PeerHandle bLan = new PeerHandle { id = 201, endpoint = new IPEndPoint(IPAddress.Loopback, 7779) };
        PeerHandle bSteam1 = new PeerHandle { id = 202, endpoint = null };
        PeerHandle bSteam2 = new PeerHandle { id = 203, endpoint = null };
        batchSteam.ConnectedPeers.Add(202);
        batchSteam.CongestedPeers.Add(203);
        batchUdp.Inbox.Enqueue(new ReceivedPacket { peer = bLan, buffer = new byte[] { 1 }, count = 1 });
        batchSteam.Inbox.Enqueue(new ReceivedPacket { peer = bSteam1, buffer = new byte[] { 2 }, count = 1 });
        batchSteam.Inbox.Enqueue(new ReceivedPacket { peer = bSteam2, buffer = new byte[] { 3 }, count = 1 });
        ReceivedPacket tmp;
        while (batchHybrid.Receive(out tmp) == ReceiveResult.Packet) { }

        Assert(batchHybrid.IsPeerConnected(bLan), "UDP peer connected when Listening");
        Assert(batchHybrid.IsPeerConnected(bSteam1), "Steam peer probes steam backend");
        Assert(!batchHybrid.IsPeerConnected(bSteam2), "disconnected Steam peer returns false");
        Assert(!batchHybrid.IsPeerCongested(bLan), "UDP peer not congested");
        Assert(batchHybrid.IsPeerCongested(bSteam2), "congested Steam peer probes steam backend");

        SteamSocketSend[] batch = new SteamSocketSend[]
        {
            new SteamSocketSend { Peer = bSteam1, Policy = policy, Buffer = new byte[] { 10 }, Offset = 0, Count = 1 },
            new SteamSocketSend { Peer = bLan, Policy = policy, Buffer = new byte[] { 11 }, Offset = 0, Count = 1 },
            new SteamSocketSend { Peer = bSteam2, Policy = policy, Buffer = new byte[] { 12 }, Offset = 0, Count = 1 },
        };
        ((IReadySendBatch)batchHybrid).TrySendBatch(batch, batch.Length);
        Assert(batch[0].Result == SendResult.Sent && batch[1].Result == SendResult.Sent && batch[2].Result == SendResult.WouldBlock,
            "TrySendBatch preserves exact per-index results across LAN and Steam");
        Assert(batchUdp.SentPeerIds.Count == 1 && batchUdp.SentPeerIds[0] == 201, "batch sent LAN peer via UDP");
        Assert(batchSteam.BatchSentPeerIds.Count == 2 && batchSteam.BatchSentPeerIds[0] == 202 && batchSteam.BatchSentPeerIds[1] == 203,
            "batch delegated Steam peers via IReadySendBatch");
        batchHybrid.SetPeerOrigin(bSteam2, PeerTransportOrigin.Lan);
        Assert(batchHybrid.GetPeerOrigin(bSteam2) == PeerTransportOrigin.Lan, "SetPeerOrigin overrides default origin");
        batchHybrid.ForgetPeer(bSteam2);
        Assert(batchHybrid.GetPeerOrigin(bSteam2) == PeerTransportOrigin.Steam, "ForgetPeer removes explicit origin mapping");

        // 3. MidRunJoinRules: ghost wait, auto-revive, forbidden scenes, floor catch-up
        Assert(MidRunJoinRules.ShouldEnterGhostWait(true, false, false), "sealed room -> ghost wait");
        Assert(MidRunJoinRules.ShouldEnterGhostWait(false, true, false), "active enemies -> ghost wait");
        Assert(MidRunJoinRules.ShouldEnterGhostWait(false, false, true), "boss room -> ghost wait");
        Assert(!MidRunJoinRules.ShouldEnterGhostWait(false, false, false), "safe room -> spawn alive");
        Assert(MidRunJoinRules.ShouldAutoReviveGhostWait(false, false), "unsealed + no enemies -> auto revive");
        Assert(!MidRunJoinRules.ShouldAutoReviveGhostWait(true, false), "still sealed -> keep waiting");

        Assert(!MidRunJoinRules.IsForbiddenMidRunScene("tt_castle", false, false, false, false, false, false, false, false),
            "normal dungeon floor allows mid-run join");
        Assert(MidRunJoinRules.IsForbiddenMidRunScene("", false, false, false, false, false, false, false, false),
            "empty scene blocks mid-run join");
        Assert(MidRunJoinRules.IsForbiddenMidRunScene("fs_convict", true, false, false, false, false, false, false, false),
            "Past scene blocks mid-run join");
        Assert(MidRunJoinRules.IsForbiddenMidRunScene("tt_endtimes", false, false, false, false, false, false, false, false),
            "tt_endtimes blocks mid-run join");
        Assert(MidRunJoinRules.IsForbiddenMidRunScene("tt_forge", false, true, false, false, false, false, false, false),
            "Ark sequence blocks mid-run join");
        Assert(MidRunJoinRules.IsForbiddenMidRunScene("tt_forge", false, false, true, false, false, false, false, false),
            "ending watchdog blocks mid-run join");
        Assert(MidRunJoinRules.IsForbiddenMidRunScene("tt_forge", false, false, false, true, false, false, false, false),
            "time tube credits block mid-run join");
        Assert(MidRunJoinRules.IsForbiddenMidRunScene("tt_rat", false, false, false, false, true, false, false, false),
            "Rat Punchout blocks mid-run join");
        Assert(MidRunJoinRules.IsForbiddenMidRunScene("tt_castle", false, false, false, false, false, true, false, false),
            "active floor load blocks mid-run join");
        Assert(MidRunJoinRules.IsForbiddenMidRunScene("tt_castle", false, false, false, false, false, false, true, false),
            "pending settlement blocks mid-run join");

        MidRunCatchUpPackage f1 = MidRunJoinRules.GetFloorCatchUp(1);
        MidRunCatchUpPackage f2 = MidRunJoinRules.GetFloorCatchUp(2);
        MidRunCatchUpPackage f3 = MidRunJoinRules.GetFloorCatchUp(3);
        MidRunCatchUpPackage f5 = MidRunJoinRules.GetFloorCatchUp(5);
        Assert(!f1.HasRewards, "floor 1 needs no catch-up");
        Assert(f2.Guns == 1 && f2.Shells == 0 && f2.Keys == 1, "floor 2 catch-up mismatch");
        Assert(f3.Guns == 1 && f3.Passives == 1 && f3.Shells == 0 && f3.Keys == 1, "floor 3 catch-up mismatch");
        Assert(f5.Guns == 1 && f5.Passives == 2 && f5.Shells == 0 && f5.Keys == 2, "floor 5+ catch-up mismatch");

        Console.WriteLine("ALL_HYBRID_AND_MIDRUN_TESTS_PASSED");
        return 0;
    }
}

#if HYBRID_LAN_DRAIN
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static ITransport BindHybridFixtureLan(out IPEndPoint destination)
        {
            UdpTransport udp = new UdpTransport();
            int port;
            SocketError error;
            string log;
            if (!udp.TryBind(0, 1, out port, out error, out log))
            {
                udp.Dispose();
                throw new InvalidOperationException(log);
            }
            udp.Clock = delegate { return 0d; };
            destination = new IPEndPoint(IPAddress.Loopback, ((IPEndPoint)udp.Client.Client.LocalEndPoint).Port);
            return udp;
        }
    }
}

namespace UnityEngine
{
    public static class Time
    {
        public static float realtimeSinceStartup { get { throw new InvalidOperationException("Inject the UDP fixture clock."); } }
    }
}
#endif
