using System;
using System.Collections.Generic;
using EtgMultiplayer;
using EtgMultiplayer.SteamSocketsTests;

internal static class Receive20261201
{
    private static int checks, failures;
    internal static void Check(bool result, string name)
    {
        checks++;
        if (!result) { failures++; Console.WriteLine("FAIL " + name); }
    }

    internal static byte[] Packet(byte opcode, int length)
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
            transport.FlushFrame();
            transport.MaxUnreliableStatePacketsPerFrame = 32;
            for (int index = 0; index < 64; index++)
            {
                critical[WireProtocol.EnvelopeSize + 4] = index % 2 == 0 ? (byte)0x30 : (byte)0x77;
                Check(transport.TrySend(peer, policy, critical, 0, critical.Length) == SendResult.Sent, "dense realtime send " + index);
            }
            bridge.SendOutcomes.Enqueue(FakeBridge.SendOutcome.Ignored);
            Check(transport.TrySend(peer, policy, critical, 0, critical.Length) == SendResult.Dropped, "dense SDK drop visible");
            foreach (byte opcode in new byte[] { 0x01, 0xB0, 0xB1, 0xB2, 0x70 })
            {
                byte[] next = EnvelopeCodec.Write(Packet(opcode, 48), WireProtocol.ScopeFloor, 1, 1, Guid.NewGuid(), 1);
                Check(transport.TrySend(peer, policy, next, 0, next.Length) == SendResult.Sent, "dense realtime does not starve " + opcode.ToString("X2"));
            }
        }
    }

    public static int Main(string[] args)
    {
        Coalescer(); Transport();
        EtgMultiplayerPlugin.RunReceiveContracts();
        Console.WriteLine("RECEIVE_20261201 checks=" + checks + " failures=" + failures + " nativeSteam=false");
        return failures == 0 ? 0 : 1;
    }
}

namespace UnityEngine { internal static class ReceiveFixtureMarker { } }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ResetFrame { internal int phase; }
        private sealed class ResetState
        {
            internal bool worldStarted;
            internal ResetFrame frame = new ResetFrame();
            internal List<byte[]> worldPackets = new List<byte[]>();
        }
        private sealed class Peer { internal byte assignedSlot = 1; internal float lastRx; }
        private const float PeerTimeout = 10f;
        private bool IsClient, localSessionLeftNatively;
        private bool TransportReady = true, HasManualPeer = true, sessionStarted = true;
        private ResetState gunSoulReset;
        private uint sessionEpoch = 1;
        private Guid wireSessionId = Guid.NewGuid();
        private int myFloor = 1, hostFloorCounter = 1;
        private long worldPacketsDroppedNoSession, broadcastPeerSends, broadcastPeerSkips, envelopeRejects;
        private PeerHandle manualPeer = new PeerHandle { id = PeerHandleAllocator.Next() };
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private StateFrameCoalescer.SliceSendCallback cachedCoalesceSingleSend;
        private readonly List<byte> sentOpcodes = new List<byte>();
        private readonly List<byte[]> dispatched = new List<byte[]>();
        private readonly List<byte> dispatchedValues = new List<byte>();
        private int hostDispatches, clientDispatches, invalidPackets;

        private bool PeerSendable(PeerHandle peer) { return peer.IsValid; }
        private uint LocalOriginBinding() { return 1; }
        private void EnsureCoalesceDelegates()
        {
            if (cachedCoalesceSingleSend == null)
                cachedCoalesceSingleSend = delegate(PeerHandle peer, TransportSendPolicy policy, byte[] data, int offset, int count)
                { sentOpcodes.Add(data[offset + WireProtocol.EnvelopeSize + 4]); return SendResult.Sent; };
        }
        private void BeginWireSession() { throw new InvalidOperationException("Fixture requires a prebound wire session."); }
        private void BroadcastPacket(byte[] packet) { sentOpcodes.Add(packet[WireProtocol.EnvelopeSize + 4]); }
        private void SendTo(byte[] packet, PeerHandle peer) { BroadcastPacket(packet); }
        private void ProfileInvalidPacket(byte opcode) { invalidPackets++; }
        private static bool IsCompletePacket(byte[] packet)
        { return packet[4] == EnemyHealthWire.Message && EnemyHealthWire.Validate(packet, WireProtocol.Revision); }
        private static bool TryValidatePacketShape(byte[] packet, int offset, int length, byte opcode, out bool valid)
        { valid = length == 68; return opcode == 0x30; }
        private static bool CanBorrowEnvelopeInner(byte opcode) { return opcode == 0x30; }
        private void HandleWorldPacket(byte[] packet, PeerHandle peer)
        { clientDispatches++; dispatched.Add(packet); dispatchedValues.Add(packet[8]); }
        private void HandleClientWorldPacket(byte[] packet, PeerHandle peer)
        { hostDispatches++; dispatched.Add(packet); dispatchedValues.Add(packet[8]); }

        private static byte[] Batch(params byte[][] packets)
        {
            int length = 8;
            foreach (byte[] packet in packets) length += 2 + packet.Length;
            byte[] result = new byte[length];
            StateFrameCoalesceWire.WriteHeader(result, 0, packets.Length);
            int position = 8;
            foreach (byte[] packet in packets)
            {
                result[position++] = (byte)packet.Length;
                result[position++] = (byte)(packet.Length >> 8);
                Buffer.BlockCopy(packet, 0, result, position, packet.Length);
                position += packet.Length;
            }
            return result;
        }

        internal static void RunReceiveContracts()
        {
            Action<bool, string> check = Receive20261201.Check;
            byte[] projectile = Receive20261201.Packet(0x30, 68);
            byte[] seal = Receive20261201.Packet(0x30, 16); seal[6] = 0;
            byte[] shot = Receive20261201.Packet(0x77, 76);
            byte[] ordinary = Receive20261201.Packet(0xC2, 32);
            byte[] batch = Batch(projectile, seal);
            foreach (byte[] packet in new[] { projectile, seal, shot, batch, Receive20261201.Packet(0x01, 48), Receive20261201.Packet(0xC0, 28) })
            {
                check(IsBudgetExemptDatagram(packet, 0, packet.Length), "production raw realtime/ack exemption " + packet[4]);
                byte[] enveloped = EnvelopeCodec.Write(packet, 2, 1, 1, Guid.NewGuid(), 1);
                check(IsBudgetExemptDatagram(enveloped, 0, enveloped.Length), "production wrapped exemption " + packet[4]);
            }
            check(!IsBudgetExemptDatagram(ordinary, 0, ordinary.Length), "ordinary receives keep soft budget");
            byte[] audio = Receive20261201.Packet(0xBF, 180);
            check(IsBudgetExemptDatagram(audio, 0, audio.Length), "audio delivery reaches inbox and ACK without soft-budget delay");
            for (int opcode = 0; opcode <= byte.MaxValue; opcode++)
            {
                byte[] candidate = Receive20261201.Packet((byte)opcode, 32);
                byte[] mixed = Batch(projectile, candidate);
                bool expected = StateFrameCoalesceWire.IsAllowedSubOpcode((byte)opcode);
                check(EtgMultiplayerTransportPolicy.ContainsRealtimeState(mixed, 0, mixed.Length) == expected,
                    "mixed batch promotion agrees with decoder opcode " + opcode);
                check(IsBudgetExemptDatagram(mixed, 0, mixed.Length) == expected, "mixed batch receive priority opcode " + opcode);
            }
            foreach (byte opcode in new byte[] { 0x30, 0x77 })
            {
                byte[] packed = Receive20261201.Packet(opcode, 68); packed[6] = 0x81;
                foreach (byte[] invalid in new[] { Batch(projectile, packed), Batch(packed, projectile) })
                {
                    check(!EtgMultiplayerTransportPolicy.ContainsRealtimeState(invalid, 0, invalid.Length), "packed subpacket never promotes batch");
                    check(!IsBudgetExemptDatagram(invalid, 0, invalid.Length), "packed subpacket never bypasses receive soft budget");
                }
            }
            foreach (int field in new[] { 0, 5, 6, 7, 10 })
            {
                byte[] malformed = (byte[])batch.Clone(); malformed[field] = field == 6 ? (byte)1 : (byte)0xFF;
                check(!EtgMultiplayerTransportPolicy.ContainsRealtimeState(malformed, 0, malformed.Length), "bad batch field rejected " + field);
                check(!IsBudgetExemptDatagram(malformed, 0, malformed.Length), "bad batch not receive exempt " + field);
            }
            byte[] tooMany = (byte[])batch.Clone(); tooMany[6] = 65;
            check(!EtgMultiplayerTransportPolicy.ContainsRealtimeState(tooMany, 0, tooMany.Length), "batch count upper bound");
            byte[] wrapped = EnvelopeCodec.Write(batch, 2, 1, 1, Guid.NewGuid(), 1);
            foreach (int field in new[] { 0, 32, 33, 34, 36 })
            {
                byte[] malformed = (byte[])wrapped.Clone(); malformed[field] ^= 0xFF;
                check(!EtgMultiplayerTransportPolicy.ContainsRealtimeState(malformed, 0, malformed.Length), "bad envelope field rejected " + field);
            }
            byte[] shifted = new byte[wrapped.Length + 7]; Buffer.BlockCopy(wrapped, 0, shifted, 3, wrapped.Length);
            check(EtgMultiplayerTransportPolicy.ContainsRealtimeState(shifted, 3, wrapped.Length)
                && IsBudgetExemptDatagram(shifted, 3, wrapped.Length), "offset slice validates bounded envelope");
            check(!EtgMultiplayerTransportPolicy.ContainsRealtimeState(wrapped, 0, wrapped.Length - 1), "truncated envelope rejected");
            check(!EtgMultiplayerTransportPolicy.ContainsRealtimeState(wrapped, int.MaxValue, 8), "invalid offset rejected");
            foreach (bool client in new[] { false, true })
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = client };
                plugin.peers.Add(plugin.manualPeer, new Peer());
                check(plugin.BroadcastWorldPacket(ordinary), "ordinary broadcast queued");
                check(plugin.sentOpcodes.Count == 0, "ordinary broadcast waits for frame flush");
                foreach (byte[] packet in new[] { projectile, seal, shot, Receive20261201.Packet(0x78, 28), Receive20261201.Packet(0x31, 28) })
                    check(plugin.BroadcastWorldPacket(packet), "production realtime/end broadcast accepted");
                check(plugin.sentOpcodes.Count == 5 && plugin.sentOpcodes[0] == 0x30 && plugin.sentOpcodes[1] == 0x30
                    && plugin.sentOpcodes[2] == 0x77 && plugin.sentOpcodes[3] == 0x78 && plugin.sentOpcodes[4] == 0x31,
                    "production broadcast births seal precede terminals client=" + client);
                plugin.stateCoalescer.FlushFrame(plugin.cachedCoalesceSingleSend, null, null);
                check(plugin.sentOpcodes[5] == 0xC2, "normal state eventually flushed");
                plugin.sessionStarted = false;
                check(!plugin.BroadcastWorldPacket(projectile) && plugin.sentOpcodes.Count == 6, "session gate still rejects broadcast");
            }
            EtgMultiplayerPlugin receiver = new EtgMultiplayerPlugin();
            byte[] first = Receive20261201.Packet(0x30, 68); first[8] = 11;
            byte[] second = Receive20261201.Packet(0x30, 68); second[8] = 22;
            receiver.HandleStateCoalescedBatch(Batch(first, second), receiver.manualPeer, true);
            check(receiver.clientDispatches == 2 && receiver.dispatchedValues[0] == 11 && receiver.dispatchedValues[1] == 22,
                "production unpack synchronous dispatch sees both payloads");
            check(Object.ReferenceEquals(receiver.dispatched[0], receiver.dispatched[1]), "production realtime buffer borrowed by size");
            byte[] retainedFirst = Receive20261201.Packet(EnemyHealthWire.Message, 8 + EnemyHealthWire.RecordSize);
            retainedFirst[5] = EnemyHealthWire.ModeDelta;
            retainedFirst[7] = WireProtocol.Revision; retainedFirst[8] = 33;
            byte[] retainedSecond = (byte[])retainedFirst.Clone(); retainedSecond[8] = 44;
            byte[] invalidLegacy = (byte[])retainedSecond.Clone(); invalidLegacy[6] = 2;
            byte[] legacyBatch = Batch(retainedFirst, invalidLegacy, retainedSecond);
            receiver.HandleStateCoalescedBatch(legacyBatch, receiver.manualPeer, false);
            Array.Clear(legacyBatch, 0, legacyBatch.Length);
            check(receiver.hostDispatches == 2 && !Object.ReferenceEquals(receiver.dispatched[2], receiver.dispatched[3])
                && receiver.dispatched[2][8] == 33 && receiver.dispatched[3][8] == 44, "ordinary retained payloads keep independent ownership");
            batch[7] = 1;
            receiver.HandleStateCoalescedBatch(batch, receiver.manualPeer, true);
            check(receiver.invalidPackets == 1 && receiver.envelopeRejects == 1 && receiver.clientDispatches == 2,
                "invalid batch rejected before dispatch");
        }
    }
}
