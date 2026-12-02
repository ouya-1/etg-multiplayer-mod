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

namespace UnityEngine { internal static class Time { internal static float unscaledTime = 1f; } }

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
        private sealed class EnemyState { internal AIActor actor = new AIActor(); }
        private sealed class AIActor { internal readonly object healthHaver = new object(); }
        private const byte ProtocolRevision = WireProtocol.Revision;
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
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly BossChildrenWire.Assembler bossChildrenAssembler = new BossChildrenWire.Assembler();
        private StateFrameCoalescer.SliceSendCallback cachedCoalesceSingleSend;
        private readonly List<byte> sentOpcodes = new List<byte>();
        private int hostDispatches, clientDispatches, invalidPackets;
        private int borrowedDispatches, projectileValues, appliedHealth;
        private int enemyHealthReceived, enemyHealthMissing, enemyHealthDeferredExpired, enemyHealthDeferred;
        private double healthChecksum;
        private byte[] assembledChildren;
        private sealed class FixtureClock { internal long ElapsedTicks; }
        private readonly FixtureClock profileClock = new FixtureClock();
        private bool profileEnabled;
        private string profileReport;

        private double ProfileSeconds(long ticks) { return ticks / 1000.0; }
        private void LogBoth(string line) { profileReport = line; }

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
        { return packet[4] == BossChildrenWire.MsgBossChildren && BossChildrenWire.Valid(packet, ProtocolRevision); }
        private void HandleWorldPacket(byte[] packet, PeerHandle peer)
        {
            clientDispatches++;
            profileClock.ElapsedTicks += packet[4] == 0x30 ? packet[8] : 2;
            if (Object.ReferenceEquals(packet, coalescedRealtimeBuffers[packet.Length])) borrowedDispatches++;
            if (packet[4] == EnemyHealthWire.Message) HandleEnemyHealth(packet);
            else if (packet[4] == BossChildrenWire.MsgBossChildren)
                assembledChildren = bossChildrenAssembler.Accept(packet, ProtocolRevision);
            else if (packet[4] == 0x30) projectileValues = projectileValues * 100 + packet[8];
        }
        private void HandleClientWorldPacket(byte[] packet, PeerHandle peer)
        { hostDispatches++; profileClock.ElapsedTicks += 3; }
        private void ApplyEnemyHealth(int id, AIActor actor, byte mode, float current, float max, uint seq)
        {
            appliedHealth++;
            healthChecksum += id + mode + current + max + seq;
        }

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

        private static byte[] Health(ushort id, float current, float maximum, uint sequence)
        {
            return EnemyHealthWire.Build(EnemyHealthWire.ModeDelta, ProtocolRevision, new[] { id }, new[] { current },
                new[] { maximum }, new[] { sequence }, 0, 1);
        }

        private static void VerifyHealthBorrowing(Action<bool, string> check)
        {
            var receiver = new EtgMultiplayerPlugin { IsClient = true };
            byte[] first = Health(33, 5f, 11f, 7), second = Health(44, 8f, 13f, 10);
            byte[] invalid = (byte[])second.Clone(); invalid[6] = 2;
            byte[] batch = Batch(first, invalid, second);
            receiver.HandleStateCoalescedBatch(batch, receiver.manualPeer, true);
            Array.Clear(batch, 0, batch.Length);
            PendingEnemyHealth deferredFirst, deferredSecond;
            check(receiver.clientDispatches == 2 && receiver.enemyHealthPending.TryGetValue(33, out deferredFirst)
                && receiver.enemyHealthPending.TryGetValue(44, out deferredSecond)
                && deferredFirst.current == 5f && deferredFirst.max == 11f && deferredFirst.seq == 7
                && deferredSecond.current == 8f && deferredSecond.max == 13f && deferredSecond.seq == 10,
                "range rejects truncated health and product consumer preserves both typed deferred samples");
            check(receiver.borrowedDispatches == 2, "both valid health slices reuse the exact-size dispatch scratch");
            receiver.IsClient = false;
            receiver.HandleStateCoalescedBatch(Batch(first, second), receiver.manualPeer, false);
            check(receiver.hostDispatches == 2 && receiver.enemyHealthReceived == 2, "host does not consume health uplink samples");

            var hot = new EtgMultiplayerPlugin { IsClient = true };
            hot.enemyStates[33] = new EnemyState();
            hot.enemyStates[44] = new EnemyState();
            byte[] mixed = Batch(first, second);
            for (int index = 0; index < 1000; index++) hot.HandleStateCoalescedBatch(mixed, hot.manualPeer, true);
            var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            const int iterations = 100000;
            int appliedBefore = hot.appliedHealth;
            double checksumBefore = hot.healthChecksum;
            long before = allocated();
            for (int index = 0; index < iterations; index++) hot.HandleStateCoalescedBatch(mixed, hot.manualPeer, true);
            long bytes = allocated() - before;
            check(hot.appliedHealth - appliedBefore == iterations * 2 && hot.healthChecksum - checksumBefore == iterations * 131d,
                "hot validated health records reach the consumer with exact values");
            check(bytes == 0, "hot health dispatch has no allocation after warmup");
            Console.WriteLine("HEALTH_0x2C batches={0} records={1} allocated={2}B", iterations, iterations * 2, bytes);
        }

        private static void VerifyCoalescedChildProfiling(Action<bool, string> check)
        {
            var receiver = new EtgMultiplayerPlugin { IsClient = true };
            byte[] first = Receive20261201.Packet(0x30, 68); first[8] = 11;
            byte[] second = Receive20261201.Packet(0x30, 68); second[8] = 22;
            byte[] health = Health(33, 5f, 11f, 7);
            byte[] invalid = (byte[])health.Clone(); invalid[6] = 2;
            byte[] batch = Batch(first, invalid, health, second);
            receiver.HandleStateCoalescedBatch(batch, receiver.manualPeer, true);
            check(receiver.profileCoalescedChildren[0x30].count == 0, "disabled profiler skips child timings");
            receiver.profileEnabled = true;
            receiver.HandleStateCoalescedBatch(batch, receiver.manualPeer, true);
            CoalescedChildProfile shots = receiver.profileCoalescedChildren[0x30];
            CoalescedChildProfile healthProfile = receiver.profileCoalescedChildren[EnemyHealthWire.Message];
            check(shots.count == 2 && shots.totalTicks == 33 && shots.maxTicks == 22,
                "profile records both children by opcode and keeps individual maximum");
            check(healthProfile.count == 1 && healthProfile.totalTicks == 2,
                "invalid child never contributes timing");
            check(receiver.profileCoalescedChildren[StateFrameCoalesceWire.Message].count == 0,
                "outer batch has no child timing sample");
            receiver.ReportCoalescedChildren();
            check(receiver.profileReport.Contains("slowest=0x30"), "report names the slowest inner opcode");
            receiver.HandleStateCoalescedBatch(Batch(health, first), receiver.manualPeer, false);
            check(receiver.hostDispatches == 2 && receiver.profileCoalescedChildren[EnemyHealthWire.Message].totalTicks == 5,
                "client-origin batch children are profiled too");
        }

        private static void VerifyRetainedBossChildren(Action<bool, string> check)
        {
            var receiver = new EtgMultiplayerPlugin { IsClient = true };
            int total = BossChildrenWire.PartsPerPacket * 2;
            byte[] frame = Receive20261201.Packet(BossChildrenWire.MsgBossChildren,
                BossChildrenWire.HeaderSize + total * BossChildrenWire.RecordSize);
            frame[5] = frame[6] = (byte)total;
            frame[7] = ProtocolRevision;
            frame[8] = 1;
            for (int index = 0; index < total; index++)
                frame[BossChildrenWire.HeaderSize + index * BossChildrenWire.RecordSize] = (byte)(index + 1);
            byte[][] fragments = BossChildrenWire.Split(frame);
            byte[] neighbor = Health(33, 5f, 11f, 7);
            byte[] backing = Batch(neighbor, fragments[0]);
            receiver.HandleStateCoalescedBatch(backing, receiver.manualPeer, true);
            check(receiver.assembledChildren == null, "real assembler waits for the second fragment");
            byte[] next = Batch(neighbor, fragments[1]);
            Buffer.BlockCopy(next, 0, backing, 0, next.Length);
            receiver.HandleStateCoalescedBatch(backing, receiver.manualPeer, true);
            Array.Clear(backing, 0, backing.Length);
            byte[] assembled = receiver.assembledChildren;
            bool intact = assembled != null && assembled[6] == total && BossChildrenWire.ValidPayload(assembled, ProtocolRevision);
            for (int index = 0; intact && index < total; index++)
                intact = assembled[BossChildrenWire.HeaderSize + index * BossChildrenWire.RecordSize] == index + 1;
            check(intact && !CanBorrowEnvelopeInner(BossChildrenWire.MsgBossChildren),
                "real assembler retains distinct exact fragments across reused receive storage");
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
            check(receiver.clientDispatches == 2 && receiver.projectileValues == 1122,
                "production unpack synchronous dispatch sees both payloads");
            check(receiver.borrowedDispatches == 2, "production realtime buffer borrowed by size");
            foreach (byte opcode in new[] { MsgRunStats, MsgCorpseState, MsgCorpseRemove, MsgCorpseKick, MsgCorpseBlastFx })
                check(CanBorrowEnvelopeInner(opcode), "audited synchronous world consumer borrows opcode " + opcode.ToString("X2"));
            check(StateFrameCoalesceWire.IsAllowedSubOpcode(MsgCorpseState) && !StateFrameCoalesceWire.IsAllowedSubOpcode(MsgRunStats),
                "corpse state is batch eligible while run-scoped stats stay in world envelopes");
            VerifyHealthBorrowing(check);
            VerifyCoalescedChildProfiling(check);
            VerifyRetainedBossChildren(check);
            batch[7] = 1;
            receiver.HandleStateCoalescedBatch(batch, receiver.manualPeer, true);
            check(receiver.invalidPackets == 1 && receiver.envelopeRejects == 1 && receiver.clientDispatches == 2,
                "invalid batch rejected before dispatch");
        }
    }
}
