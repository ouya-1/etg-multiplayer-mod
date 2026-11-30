using System;
using System.Collections.Generic;
using System.Net;
using EtgMultiplayer;

internal static class HybridTransportAndMidRunJoinTests
{
    private sealed class FakeTransport : ITransport
    {
        public TransportState CurrentState = TransportState.Listening;
        public int MaxBytes = 1200;
        public readonly Queue<ReceivedPacket> Inbox = new Queue<ReceivedPacket>();
        public readonly List<int> SentPeerIds = new List<int>();
        public readonly List<int> ClosedPeerIds = new List<int>();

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

        public void Close(PeerHandle peer, DisconnectReason reason)
        {
            ClosedPeerIds.Add(peer.id);
        }

        public void Dispose() { CurrentState = TransportState.Closed; }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception("ASSERT FAILED: " + message);
    }

    public static int Main()
    {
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

        // 3. MidRunJoinRules: ghost wait, auto-revive, floor catch-up
        Assert(MidRunJoinRules.ShouldEnterGhostWait(true, false, false), "sealed room -> ghost wait");
        Assert(MidRunJoinRules.ShouldEnterGhostWait(false, true, false), "active enemies -> ghost wait");
        Assert(MidRunJoinRules.ShouldEnterGhostWait(false, false, true), "boss room -> ghost wait");
        Assert(!MidRunJoinRules.ShouldEnterGhostWait(false, false, false), "safe room -> spawn alive");
        Assert(MidRunJoinRules.ShouldAutoReviveGhostWait(false, false), "unsealed + no enemies -> auto revive");
        Assert(!MidRunJoinRules.ShouldAutoReviveGhostWait(true, false), "still sealed -> keep waiting");

        MidRunCatchUpPackage f1 = MidRunJoinRules.GetFloorCatchUp(1);
        MidRunCatchUpPackage f2 = MidRunJoinRules.GetFloorCatchUp(2);
        MidRunCatchUpPackage f3 = MidRunJoinRules.GetFloorCatchUp(3);
        MidRunCatchUpPackage f5 = MidRunJoinRules.GetFloorCatchUp(5);
        Assert(!f1.HasRewards, "floor 1 needs no catch-up");
        Assert(f2.Guns == 1 && f2.Shells == 35 && f2.Keys == 1, "floor 2 catch-up mismatch");
        Assert(f3.Guns == 1 && f3.Passives == 1 && f3.Shells == 65, "floor 3 catch-up mismatch");
        Assert(f5.Guns == 1 && f5.Passives == 2 && f5.Shells == 140 && f5.Keys == 2, "floor 5+ catch-up mismatch");

        Console.WriteLine("ALL_HYBRID_AND_MIDRUN_TESTS_PASSED");
        return 0;
    }
}
