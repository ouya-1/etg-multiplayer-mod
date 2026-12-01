using System;
using System.IO;
using System.Collections.Generic;
using EtgMultiplayer;
using EtgMultiplayer.SteamSocketsTests;

internal static class Receive20261201
{
    private static int checks, failures;
    private static void Check(bool result, string name)
    {
        checks++;
        if (!result) { failures++; Console.WriteLine("FAIL " + name); }
    }

    private static byte[] Packet(byte opcode, int length)
    {
        byte[] packet = new byte[length];
        Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4);
        packet[4] = opcode;
        packet[5] = WireProtocol.Revision;
        packet[6] = 1;
        return packet;
    }

    private static void Coalescer()
    {
        StateFrameCoalescer coalescer = new StateFrameCoalescer(1);
        PeerHandle peer = new PeerHandle { id = PeerHandleAllocator.Next() };
        Guid session = Guid.NewGuid();
        int sends = 0;
        SendResult nextResult = SendResult.Sent;
        List<byte> delivered = new List<byte>();
        bool sawCriticalBatch = false;
        StateFrameCoalescer.SliceSendCallback send = delegate(PeerHandle target, TransportSendPolicy policy,
            byte[] data, int offset, int length)
        {
            sends++;
            sawCriticalBatch |= data[WireProtocol.EnvelopeSize + 4] == 0x2C
                && EtgMultiplayerTransportPolicy.ContainsRealtimeState(data, offset, length);
            if (nextResult != SendResult.Sent) { SendResult result = nextResult; nextResult = SendResult.Sent; return result; }
            delivered.Add(data[WireProtocol.EnvelopeSize + 4]);
            return SendResult.Sent;
        };
        byte[] ordinary = Packet(0xC2, 32);
        byte[] enemy = Packet(0x10, 32);
        byte[] projectile = Packet(0x30, 68);
        byte[] seal = Packet(0x30, 16);
        seal[6] = 0;
        byte[] shot = Packet(0x77, 76);
        Action<byte[]> enqueue = delegate(byte[] packet)
        {
            Check(coalescer.TryEnqueue(peer, packet, 0, packet.Length, 1, 1, session, 1, send), "enqueue");
        };
        enqueue(ordinary); coalescer.FlushPeer(peer, send);
        enqueue(ordinary); coalescer.FlushPeer(peer, send);
        Check(sends == 1 && coalescer.RateCapDrops == 1, "ordinary cap preserved");
        enqueue(enemy); enqueue(ordinary); coalescer.FlushPeer(peer, send);
        Check(sends == 2 && sawCriticalBatch, "enemy state bypasses cap as batch");
        nextResult = SendResult.WouldBlock;
        enqueue(enemy); coalescer.FlushPeer(peer, send);
        Check(coalescer.SdkDrops == 1, "actual WouldBlock counted");
        enqueue(enemy); coalescer.FlushPeer(peer, send);
        Check(sends == 4, "next enemy state not latched off");
        enqueue(ordinary); coalescer.FlushPeer(peer, send);
        Check(sends == 4, "ordinary traffic still held after WouldBlock");
        foreach (byte[] packet in new[] { projectile, seal, shot })
            Check(!coalescer.TryEnqueue(peer, packet, 0, packet.Length, 1, 1, session, 1, send), "projectile or seal bypasses frame buffer");
        Action<byte[]> publish = delegate(byte[] packet)
        {
            if (coalescer.TryEnqueue(peer, packet, 0, packet.Length, 1, 1, session, 1, send)) return;
            byte[] envelope = EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, 1, 1, session, 1);
            send(peer, new TransportSendPolicy(), envelope, 0, envelope.Length);
        };
        publish(projectile); publish(seal); publish(shot); publish(Packet(0x78, 28));
        Check(delivered[delivered.Count - 4] == 0x30 && delivered[delivered.Count - 3] == 0x30
            && delivered[delivered.Count - 2] == 0x77 && delivered[delivered.Count - 1] == 0x78,
            "birth seal shot and terminal submitted immediately in call order");
        int beforeMany = sends;
        for (int index = 0; index < 32; index++)
        { enqueue(enemy); coalescer.FlushPeer(peer, send); }
        Check(sends == beforeMany + 32, "more than sixteen critical sends are not silently capped");
        Check(coalescer.PendingSubPacketsFor(peer) == 0, "no pending projectile frames at frame end");
        Check(EtgMultiplayerTransportPolicy.ContainsRealtimeState(seal, 0, seal.Length), "zero-count seal is realtime");
        Check(!EtgMultiplayerTransportPolicy.ContainsRealtimeState(ordinary, 0, ordinary.Length), "ordinary state stays ordinary");
        byte[] legacy = new byte[8 + 2 + projectile.Length + 2 + seal.Length];
        StateFrameCoalesceWire.WriteHeader(legacy, 0, 2);
        legacy[8] = (byte)projectile.Length;
        Buffer.BlockCopy(projectile, 0, legacy, 10, projectile.Length);
        legacy[10 + projectile.Length] = (byte)seal.Length;
        Buffer.BlockCopy(seal, 0, legacy, 12 + projectile.Length, seal.Length);
        int unpacked;
        Check(StateFrameCoalesceWire.TryUnpackSlices(legacy, 0, legacy.Length,
            new StateFrameCoalesceWire.CoalescedSubPacket[2], out unpacked) && unpacked == 2,
            "existing projectile batch wire remains accepted");
        Check(EtgMultiplayerTransportPolicy.ContainsRealtimeState(legacy, 0, legacy.Length), "existing projectile batch is realtime");
        byte[] bad = Packet(0x2C, 12);
        bad[8] = 255;
        Check(!EtgMultiplayerTransportPolicy.ContainsRealtimeState(bad, 0, bad.Length), "truncated batch is not promoted");
    }

    private static void Transport()
    {
        FakeBridge bridge = new FakeBridge();
        bridge.Exports.EgmNet_FlushMessagesOnConnection = delegate(ulong token, uint connection, ulong connToken, ref int sdkResult)
        { sdkResult = 1; return (int)EgmNetResult.EGMT_OK; };
        using (SteamSocketsTransport transport = new SteamSocketsTransport(bridge.Exports, FakeBridge.Token, delegate { return 100.0; }))
        {
            string error;
            Check(transport.BeginListen(17, 1, out error), "listen");
            FakeBridge.Conn connection = bridge.OfferIncoming(bridge.LastListener(), 76561198000000001UL);
            transport.PumpEvents();
            SteamPeerEvent notification;
            Check(transport.TryDequeueEvent(out notification), "incoming");
            PeerHandle peer = notification.Peer;
            Check(transport.TryAcceptIncoming(peer, out error), "accept");
            bridge.MakeConnected(connection); transport.PumpEvents(); transport.TryDequeueEvent(out notification);
            transport.MaxUnreliableStatePacketsPerFrame = 1;
            TransportSendPolicy policy = new TransportSendPolicy { Channel = ChannelId.State, Delivery = DeliveryKind.UnreliableNoDelay };
            byte[] ordinary = EnvelopeCodec.Write(Packet(0xC2, 32), WireProtocol.ScopeFloor, 1, 1, Guid.NewGuid(), 1);
            byte[] critical = EnvelopeCodec.Write(Packet(0x30, 68), WireProtocol.ScopeFloor, 1, 1, Guid.NewGuid(), 1);
            Check(transport.TrySend(peer, policy, ordinary, 0, ordinary.Length) == SendResult.Sent, "ordinary under cap");
            Check(transport.TrySend(peer, policy, ordinary, 0, ordinary.Length) == SendResult.Dropped, "ordinary over cap");
            Check(transport.TrySend(peer, policy, critical, 0, critical.Length) == SendResult.Sent, "critical bypasses SDK adapter cap");
            bridge.SendOutcomes.Enqueue(FakeBridge.SendOutcome.Ignored);
            Check(transport.TrySend(peer, policy, critical, 0, critical.Length) == SendResult.Dropped, "SDK refusal remains visible");
            Check(transport.TrySend(peer, policy, critical, 0, critical.Length) == SendResult.Sent, "next critical not latched off");
            Check(transport.TrySend(peer, policy, ordinary, 0, ordinary.Length) == SendResult.Dropped, "ordinary latch preserved");
        }
    }

    public static int Main(string[] args)
    {
        Coalescer(); Transport();
        string source = File.ReadAllText(Path.Combine(args[0], "src/EtgMultiplayerMod.cs"));
        int exemption = source.IndexOf("private static bool IsBudgetExemptDatagram");
        int audio = source.IndexOf("if (type == AuthoredAudioDeliveryWire.Message || type == AuthoredAudioDeliveryWire.AckMessage) return false;", exemption);
        int control = source.IndexOf("receivePolicy.Channel == ChannelId.Control", exemption);
        Check(audio > exemption && audio < control, "audio exemption removed before Control fast path");
        Check(source.IndexOf("ContainsRealtimeState(data, 0, data.Length)", exemption) < control, "critical batch receive priority wired");
        string world = File.ReadAllText(Path.Combine(args[0], "src/EtgMultiplayerWorld.cs"));
        Check(world.Contains("if (TryCoalesceWorldBroadcast(packet)) return true;")
            && world.Contains("BroadcastPacket(wrapped);"), "ineligible projectile broadcasts reach immediate send");
        Check(source.Contains("coalescedRealtimeBuffers[slice.Length] = sub;"), "exact-size realtime receive buffers reused");
        Console.WriteLine("RECEIVE_20261201 checks=" + checks + " failures=" + failures + " nativeSteam=false");
        return failures == 0 ? 0 : 1;
    }
}
