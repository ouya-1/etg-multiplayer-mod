using System;
using Old = Baseline2096.EtgMultiplayer;
using Current = Candidate2096.EtgMultiplayer;

public static class ColdWire2096Tests
{
    private const byte Revision = Current.WireProtocol.Revision;
    private const int Iterations = 20000;
    private const int Offset = 11;
    private static int comparisons;

    public static void Run(bool challengeOverride)
    {
        comparisons = 0;
        Reflection();
        Audio();
        Rooms(challengeOverride);
        Console.WriteLine("COLD_WIRE_PASS comparisons={0} calls_per_sample={1}", comparisons, Iterations);
    }

    private static void Reflection()
    {
        Guid session = new Guid("8840208d-0c4f-4a42-bf64-8df8617c9e85"),
            branch = new Guid("1179c4bb-86ed-464f-9a8d-05cff9eae07f"),
            authority = new Guid("4102a9bd-e22a-43bd-9690-82d906ce27e9"),
            peer = new Guid("4cb7796d-64c0-4f07-89ff-f74db3437eae"),
            stream = new Guid("17da5ee3-7bd8-48d0-893c-d61b0492b5f5");
        var host = new Current.ProjectileReflectionParticipant(0, authority, 1);
        var client = new Current.ProjectileReflectionParticipant(2, peer, 3);
        var route = new Current.ProjectileReflectionDeliveryRoute(session, branch, authority, 4, stream, host, client);
        var oldRoute = new Old.ProjectileReflectionDeliveryRoute(session, branch, authority, 4, stream,
            new Old.ProjectileReflectionParticipant(0, authority, 1), new Old.ProjectileReflectionParticipant(2, peer, 3));
        var query = Current.ProjectileReflectionMessageCodec.CreateLeaseQuery(17, 9);
        var lease = new Current.ProjectileReflectionLease(session, branch, authority, 4, 17, ulong.MaxValue);
        byte[] queryBytes = Current.ProjectileReflectionMessageCodec.Encode(query);
        byte[] available = Current.ProjectileReflectionMessageCodec.Encode(Current.ProjectileReflectionMessageCodec.CreateLeaseReply(
            query.Lookup, Current.ProjectileReflectionLeaseStatus.Available, lease, client));
        byte[] busy = Current.ProjectileReflectionMessageCodec.Encode(Current.ProjectileReflectionMessageCodec.CreateLeaseReply(
            query.Lookup, Current.ProjectileReflectionLeaseStatus.Busy, default(Current.ProjectileReflectionLease),
            default(Current.ProjectileReflectionParticipant)));
        byte[] unavailable = Changed(busy, 2, (byte)Current.ProjectileReflectionLeaseStatus.Unavailable);
        byte[] wrongBranch = Changed(available, 32, (byte)(available[32] ^ 1));
        Func<byte[], bool> oldTransport = Old.ProjectileReflectionTransportWire.Validate;
        Func<byte[], bool> transport = Current.ProjectileReflectionTransportWire.Validate;
        Func<byte[], int, int, bool> transportRange = Current.ProjectileReflectionTransportWire.Validate;
        byte[] data = Delivery(route, available);
        byte[] outer = Current.ProjectileReflectionTransportWire.WrapDelivery(data);
        Probe("reflection-delivery", outer, Changed(outer, outer.Length - 1, 0xff), oldTransport, transport, transportRange);
        byte[] opaque = Current.ProjectileReflectionTransportWire.WrapDelivery(Delivery(route, wrongBranch));
        Equal(true, oldTransport(opaque) && transport(opaque), "outer gate must not interpret lease branch");
        byte[] hello = Current.ProjectileReflectionTransportWire.EncodeHello(2, 5, branch, 6, 7);
        byte[] offer = Current.ProjectileReflectionTransportWire.EncodeOffer(Current.ProjectileReflectionTransportWire.Offer, 5, branch, 6, route);
        byte[] accept = Current.ProjectileReflectionTransportWire.EncodeOffer(Current.ProjectileReflectionTransportWire.Accept, 5, branch, 6, route);
        byte[] transportAck = Current.ProjectileReflectionTransportWire.WrapDelivery(Current.ProjectileReflectionDeliveryWire.Encode(
            route, Current.ProjectileReflectionDeliveryWire.Ack, 1, 2, null));
        Probe("reflection-hello", hello, Changed(hello, 36, 0), oldTransport, transport, transportRange);
        Probe("reflection-offer", offer, Changed(offer, 5, 1), oldTransport, transport, transportRange);
        Probe("reflection-accept", accept, Changed(accept, 5, 1), oldTransport, transport, transportRange);
        Probe("reflection-ack", transportAck, Changed(transportAck, 128, 0), oldTransport, transport, transportRange);
        Sweep(opaque, oldTransport, transport, transportRange);

        var oldInbound = oldRoute;
        var receiveRoute = route.Reverse();
        Func<byte[], bool> oldLease = packet => {
            Old.ProjectileReflectionMessage message;
            return Old.ProjectileReflectionMessageCodec.TryRead(packet, out message)
                && Old.ProjectileReflectionMessageCodec.ValidRoute(message, oldInbound);
        };
        Func<byte[], int, int, bool> leaseRange = (packet, offset, count) => packet.Length - offset == count
            && Current.ProjectileReflectionMessageCodec.IsLeaseLookup(packet, offset)
            && Current.ProjectileReflectionMessageCodec.ValidateInboundLeaseLookup(packet, offset, receiveRoute);
        Func<byte[], bool> leaseCheck = packet => leaseRange(packet, 0, packet.Length);
        Probe("reflection-lease-reply", available, wrongBranch, oldLease, leaseCheck);
        foreach (byte[] packet in new[] { available, busy, unavailable, wrongBranch })
            Sweep(packet, oldLease, leaseCheck, null);
        byte[] prefixed = new byte[Offset + available.Length];
        Buffer.BlockCopy(available, 0, prefixed, Offset, available.Length);
        Equal(true, leaseRange(prefixed, Offset, available.Length), "lease payload offset");
        oldInbound = oldRoute.Reverse();
        receiveRoute = route;
        Probe("reflection-lease-query", queryBytes, Changed(queryBytes, 8, 0), oldLease, leaseCheck);
        Sweep(queryBytes, oldLease, leaseCheck, null);

        var receiver = new Current.ProjectileReflectionMessageDelivery(route.Reverse());
        var oldReceiver = new Old.ProjectileReflectionMessageDelivery(oldRoute.Reverse());
        byte[] wrongDirection = Delivery(route, queryBytes), invalidReply = Delivery(route, wrongBranch), ack;
        Func<byte[], bool> oldReceive = packet => {
            byte[] response;
            return oldReceiver.Receive(packet, oldRoute.Local, out response);
        };
        Func<byte[], bool> receive = packet => {
            byte[] response;
            return receiver.Receive(packet, host, out response);
        };
        Report("reflection-inbound/wrong-direction", false, () => oldReceive(wrongDirection), () => receive(wrongDirection));
        Report("reflection-inbound/wrong-branch", false, () => oldReceive(invalidReply), () => receive(invalidReply));
        Equal(true, oldReceive(data) && receiver.Receive(data, host, out ack) && ack != null && receiver.InboxCount == 1,
            "available is stored and acked");
        Equal(true, receiver.Receive(data, host, out ack) && ack != null && receiver.InboxCount == 1, "retry is acked without duplicate storage");
        Report("reflection-inbound/retry-acks", true, () => oldReceive(data), () => receive(data), false);
        data[Current.ProjectileReflectionDeliveryWire.HeaderSize] = 0;
        ulong sequence;
        Current.ProjectileReflectionMessage decoded;
        Equal(true, receiver.TryPeek(out sequence, out decoded) && sequence == 1 && decoded.Lookup.Lease.Version == ulong.MaxValue,
            "bounded inbox owns bytes independently of input");
    }

    private static byte[] Delivery(Current.ProjectileReflectionDeliveryRoute route, byte[] payload)
    {
        return Current.ProjectileReflectionDeliveryWire.Encode(route, Current.ProjectileReflectionDeliveryWire.Data,
            1, Current.ProjectileReflectionObservationCodec.Hash(payload), payload);
    }

    private static void Audio()
    {
        var frame = new Current.AuthoredAudioDeliveryWire.Frame { Kind = Current.AuthoredAudioDeliveryWire.Event,
            Stream = 1, Sequence = 1, CaptureSequence = 2, OwnerLease = 3, EmitterLease = 4,
            Site = 4, Guid = "enemy-\U0001F47E\uFEFF", Name = "名\U0001F50A", X = 1, Y = -1 };
        byte[] enemy = Current.AuthoredAudioDeliveryWire.Encode(frame, Revision);
        int dataStart = Current.AuthoredAudioDeliveryWire.EventHeaderSize;
        byte[] badUtf16 = Changed(Changed(enemy, dataStart, 0), dataStart + 1, 0xdc);
        frame.Kind = Current.AuthoredAudioDeliveryWire.Switch;
        frame.Site = 6;
        frame.OwnerSlot = 3;
        frame.OwnerId = 37;
        frame.Guid = "s03:g00037:t9999999999999999999";
        byte[] gun = Current.AuthoredAudioDeliveryWire.Encode(frame, Revision);
        Func<byte[], bool> oldAudio = packet => Old.AuthoredAudioDeliveryWire.Validate(packet, Revision);
        Func<byte[], bool> audio = packet => Current.AuthoredAudioDeliveryWire.Validate(packet, Revision);
        Func<byte[], int, int, bool> audioRange = (packet, offset, count) => Current.AuthoredAudioDeliveryWire.Validate(packet, offset, count, Revision);
        Probe("audio-authored-enemy", enemy, badUtf16, oldAudio, audio, audioRange);
        Probe("audio-authored-gun", gun, Changed(gun, 59, 2), oldAudio, audio, audioRange);
        Equal(false, audio(Changed(enemy, 59, 1)), "legacy slot remains reserved");
        Equal(false, audio(Changed(gun, dataStart + 3, 0xff)), "gun identity is ASCII digits");
        foreach (byte kind in new byte[] { Current.AuthoredAudioDeliveryWire.Open, Current.AuthoredAudioDeliveryWire.Ack,
            Current.AuthoredAudioDeliveryWire.Position, Current.AuthoredAudioDeliveryWire.End })
        {
            var other = frame;
            other.Kind = kind;
            other.Sequence = kind == Current.AuthoredAudioDeliveryWire.Open ? 0ul : 1ul;
            byte[] packet = Current.AuthoredAudioDeliveryWire.Encode(other, Revision);
            Equal(true, oldAudio(packet) && audio(packet), "authored audio control and delivery opcodes");
            Sweep(packet, oldAudio, audio, audioRange);
        }
        Current.AuthoredAudioDeliveryWire.Frame read;
        Equal(true, Current.AuthoredAudioDeliveryWire.TryRead(gun, Revision, out read) && read.Guid == frame.Guid
            && read.Name == frame.Name && read.OwnerId == frame.OwnerId && read.OwnerSlot == frame.OwnerSlot, "authored audio decoded fields");

        var records = new Current.PlayerImpactAudioRecord[Current.PlayerImpactAudioWire.MaxRecords];
        for (int index = 0; index < records.Length; index++)
            records[index] = new Current.PlayerImpactAudioRecord { shotId = (uint)(index + 1), ordinal = (ushort)index,
                token = index == 0 ? new string('G', 48) : "Burst_1", x = 1, y = -1 };
        byte[] impact = Current.PlayerImpactAudioWire.Encode(3, 65535, records, 0, records.Length, Revision);
        Probe("audio-player-impact-max-batch", impact, Changed(impact, impact.Length - 1, 1),
            packet => Old.PlayerImpactAudioWire.Validate(packet, Revision), packet => Current.PlayerImpactAudioWire.Validate(packet, Revision),
            (packet, offset, count) => Current.PlayerImpactAudioWire.Validate(packet, offset, count, Revision));
        Current.PlayerImpactAudioPacket decoded;
        Equal(true, Current.PlayerImpactAudioWire.TryRead(impact, Revision, out decoded) && decoded.ownerSlot == 3
            && decoded.generation == 65535 && decoded.records[14].token == "Burst_1", "impact audio decoded fields");
    }

    private static void Rooms(bool challengeOverride)
    {
        var room = new Current.DrillRoomEvent { Operation = Current.DrillRoomOperation.ParticipantRestore, Sequence = 2,
            SourceX = 21, TargetX = 42, Width = 20, Height = 24, ChestId = 3, Slot = 1,
            ParticipantState = Current.DrillParticipantState.Entered,
            Participant = new Guid("c6ffaa89-82ff-4697-afcb-a9c768a6614e") };
        byte[] drill = Current.DrillRoomWire.Build(room, Revision);
        Func<byte[], bool> oldDrill = packet => Old.DrillRoomWire.Valid(packet, Revision);
        Func<byte[], bool> drillCheck = packet => Current.DrillRoomWire.Valid(packet, Revision);
        Func<byte[], int, int, bool> drillRange = (packet, offset, count) => Current.DrillRoomWire.Valid(packet, offset, count, Revision);
        Probe("room-drill", drill, Changed(drill, 53, 0), oldDrill, drillCheck, drillRange);
        Equal(room.Participant, Current.DrillRoomWire.Read(drill).Participant, "Drill GUID roundtrip");
        byte[] drillAck = Current.DrillRoomWire.BuildAcknowledgement(0, Revision);
        byte[] eye = Current.DrillRoomWire.Build(new Current.DrillRoomEvent { Operation = Current.DrillRoomOperation.CreepyEye,
            Sequence = 1, TargetX = 40, TargetY = 42, Width = 24, Height = 24 }, Revision);
        Equal(true, oldDrill(drillAck) && drillCheck(drillAck) && oldDrill(eye) && drillCheck(eye), "Drill Ack and CreepyEye shapes");
        Sweep(drillAck, oldDrill, drillCheck, drillRange);
        Sweep(eye, oldDrill, drillCheck, drillRange);
        byte[] lighting = Current.RoomLightingWire.Encode(Revision, 1, 17, 12, Current.RoomLightingWire.Active,
            new[] { 1f, 8f, 4f, 1f, 1f, 1f, 1f, 1f });
        Probe("room-lighting", lighting, Changed(lighting, 5, Current.RoomLightingWire.Dark),
            packet => Old.RoomLightingWire.Valid(packet, Revision), packet => Current.RoomLightingWire.Valid(packet, Revision));
        byte[] rat = Current.RatBossRoomWire.WriteMouseTrap(3, 2, 1, -2, 4, Current.WireProtocol.Magic, Revision);
        Probe("room-rat", rat, Changed(rat, 39, 1), packet => Old.RatBossRoomWire.Valid(packet, Old.WireProtocol.Magic, Revision),
            packet => Current.RatBossRoomWire.Valid(packet, Current.WireProtocol.Magic, Revision));
        byte[] footprint = new byte[Current.RoomFootprintWire.Offset + Current.RoomFootprintWire.Size];
        Current.RoomFootprintWire.Write(footprint, new Current.RoomFootprint { Present = true, MinX = -4, MinY = 20, MaxX = 32, MaxY = 36 });
        Probe("room-footprint", footprint, Changed(footprint, Current.RoomFootprintWire.Offset, 0),
            Old.RoomFootprintWire.ValidPacket, Current.RoomFootprintWire.ValidPacket);
        var groups = new Current.ChallengeRoomWire.GroupRecord[4];
        for (int index = 0; index < groups.Length; index++)
            groups[index] = new Current.ChallengeRoomWire.GroupRecord { Room = index, Generation = 2, Mode = 1,
                Modifiers = new ushort[] { 7 }, ZonePositions = new[] { new Current.ChallengeRoomWire.Vector2Record(4, 8) },
                ZoneOccupied = new[] { true } };
        byte[] challenge = Current.ChallengeRoomWire.WriteSnapshot(1, 1, groups);
        Probe("room-challenge", challenge, Changed(challenge, 12 + 3 * (18 + 2 + 8), 0),
            Old.ChallengeRoomWire.IsValid, Current.ChallengeRoomWire.IsValid, null, challengeOverride);
    }

    private static void Probe(string label, byte[] valid, byte[] invalid, Func<byte[], bool> old, Func<byte[], bool> current,
        Func<byte[], int, int, bool> range = null, bool zero = true)
    {
        Report(label + "/accept", true, () => old(valid), () => current(valid), zero);
        Report(label + "/reject", false, () => old(invalid), () => current(invalid), zero);
        if (range != null)
        {
            byte[] padded = new byte[Offset + valid.Length + 5];
            Buffer.BlockCopy(valid, 0, padded, Offset, valid.Length);
            Report(label + "/offset", true, () => old(valid), () => range(padded, Offset, valid.Length));
            byte[] paddedInvalid = new byte[Offset + invalid.Length + 5];
            Buffer.BlockCopy(invalid, 0, paddedInvalid, Offset, invalid.Length);
            Report(label + "/offset-reject", false, () => old(invalid), () => range(paddedInvalid, Offset, invalid.Length));
        }
        Sweep(valid, old, current, range);
    }

    private static void Sweep(byte[] encoded, Func<byte[], bool> old, Func<byte[], bool> current,
        Func<byte[], int, int, bool> range)
    {
        for (int length = 0; length <= encoded.Length; length++)
        {
            byte[] prefix = new byte[length];
            Buffer.BlockCopy(encoded, 0, prefix, 0, length);
            Compare(prefix, old, current, range);
        }
        for (int index = 0; index < encoded.Length; index++)
            Compare(Changed(encoded, index, (byte)(encoded[index] ^ 0x80)), old, current, range);
    }

    private static void Compare(byte[] packet, Func<byte[], bool> old, Func<byte[], bool> current, Func<byte[], int, int, bool> range)
    {
        bool expected = old(packet);
        Equal(expected, current(packet), "whole packet validation parity");
        if (range == null) return;
        var padded = new byte[Offset + packet.Length + 5];
        Buffer.BlockCopy(packet, 0, padded, Offset, packet.Length);
        Equal(expected, range(padded, Offset, packet.Length), "range validation parity");
    }

    private static byte[] Changed(byte[] packet, int index, byte value)
    {
        byte[] changed = (byte[])packet.Clone();
        changed[index] = value;
        return changed;
    }

    private static void Report(string label, bool expected, Func<bool> old, Func<bool> current, bool zero = true)
    {
        long oldBytes = Measure(old, expected, label), currentBytes = Measure(current, expected, label);
        Console.WriteLine("{0} old={1} B new={2} B", label, oldBytes, currentBytes);
        if (zero) Equal(0L, currentBytes, label + " allocation budget");
    }

    private static long Measure(Func<bool> test, bool expected, string label)
    {
        for (int index = 0; index < 5000; index++) test();
        int accepted = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < Iterations; index++) if (test()) accepted++;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Equal(expected ? Iterations : 0, accepted, label + " classifications");
        return allocated;
    }

    private static void Equal<T>(T expected, T actual, string label)
    {
        comparisons++;
        if (!System.Collections.Generic.EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException(label + ": expected " + expected + ", got " + actual);
    }
}
