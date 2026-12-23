using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    public sealed class ProjectileReflectionDeliveryRoute
    {
        public readonly Guid WireSession, Branch, AuthorityIncarnation, Stream;
        public readonly ushort Floor;
        public readonly ProjectileReflectionParticipant Local, Remote;

        public ProjectileReflectionDeliveryRoute(Guid wireSession, Guid branch,
            Guid authorityIncarnation, ushort floor, Guid stream,
            ProjectileReflectionParticipant local, ProjectileReflectionParticipant remote)
        {
            WireSession = wireSession;
            Branch = branch;
            AuthorityIncarnation = authorityIncarnation;
            Floor = floor;
            Stream = stream;
            Local = local;
            Remote = remote;
        }

        public bool IsValid
        {
            get { return ValidFields(WireSession, AuthorityIncarnation, Floor, Stream, Local, Remote); }
        }

        internal static bool ValidFields(Guid session, Guid authority, ushort floor, Guid stream,
            ProjectileReflectionParticipant local, ProjectileReflectionParticipant remote)
        {
            return session != Guid.Empty && authority != Guid.Empty && floor != 0 && stream != Guid.Empty
                && local.IsValid && remote.IsValid && local.Slot != remote.Slot;
        }

        public bool Contains(ProjectileReflectionLease lease)
        {
            return lease.IsValid && lease.WireSession == WireSession && lease.Branch == Branch
                && lease.AuthorityIncarnation == AuthorityIncarnation && lease.Floor == Floor;
        }

        internal ProjectileReflectionDeliveryRoute Reverse()
        {
            return new ProjectileReflectionDeliveryRoute(WireSession, Branch,
                AuthorityIncarnation, Floor, Stream, Remote, Local);
        }

        internal bool Same(ProjectileReflectionDeliveryRoute other)
        {
            return other != null && WireSession == other.WireSession && Branch == other.Branch
                && AuthorityIncarnation == other.AuthorityIncarnation && Floor == other.Floor
                && Stream == other.Stream && Local.Equals(other.Local) && Remote.Equals(other.Remote);
        }
    }

    public static class ProjectileReflectionDeliveryWire
    {
        public const byte PacketKind = 0xC1, Format = 1, Data = 1, Ack = 2;
        public const int HeaderSize = 126;
        public const int WorldHeaderSize = 8;
        public const int MaximumPayload = WireProtocol.MaxInnerPayload - WorldHeaderSize - HeaderSize;

        internal sealed class Frame
        {
            internal ProjectileReflectionDeliveryRoute Route;
            internal byte Kind;
            internal ulong Sequence;
            internal uint Hash;
            internal byte[] Payload;
        }

        internal struct RouteFields
        {
            internal Guid Session, Branch, Authority, Stream;
            internal ushort Floor;
            internal ProjectileReflectionParticipant Local, Remote;

            internal bool IsValid
            {
                get { return ProjectileReflectionDeliveryRoute.ValidFields(Session, Authority, Floor, Stream, Local, Remote); }
            }

            internal ProjectileReflectionDeliveryRoute ToRoute()
            {
                return new ProjectileReflectionDeliveryRoute(Session, Branch, Authority, Floor, Stream, Local, Remote);
            }

            internal bool IsReverseOf(ProjectileReflectionDeliveryRoute route)
            {
                return Session == route.WireSession && Branch == route.Branch && Authority == route.AuthorityIncarnation
                    && Floor == route.Floor && Stream == route.Stream && Local.Equals(route.Remote) && Remote.Equals(route.Local);
            }
        }

        internal static RouteFields ReadRouteFields(byte[] packet, int offset)
        {
            return new RouteFields { Session = EnvelopeCodec.ReadGuid(packet, offset),
                Branch = EnvelopeCodec.ReadGuid(packet, offset + 16), Authority = EnvelopeCodec.ReadGuid(packet, offset + 32),
                Floor = BitConverter.ToUInt16(packet, offset + 48), Stream = EnvelopeCodec.ReadGuid(packet, offset + 50),
                Local = ReadParticipant(packet, offset + 66), Remote = ReadParticipant(packet, offset + 87) };
        }

        internal static ProjectileReflectionParticipant ReadParticipant(byte[] packet, int offset)
        {
            return new ProjectileReflectionParticipant(packet[offset], EnvelopeCodec.ReadGuid(packet, offset + 1),
                BitConverter.ToUInt32(packet, offset + 17));
        }

        internal static void WriteParticipant(BinaryWriter writer, ProjectileReflectionParticipant value)
        {
            writer.Write(value.Slot);
            writer.Write(value.Incarnation.ToByteArray());
            writer.Write(value.ConnectionGeneration);
        }

        internal static ProjectileReflectionParticipant ReadParticipant(BinaryReader reader)
        {
            return new ProjectileReflectionParticipant(reader.ReadByte(),
                new Guid(reader.ReadBytes(16)), reader.ReadUInt32());
        }

        internal static byte[] Encode(ProjectileReflectionDeliveryRoute route, byte kind,
            ulong sequence, uint hash, byte[] payload)
        {
            int length = payload == null ? 0 : payload.Length;
            if (route == null || !route.IsValid || sequence == 0 || sequence == ulong.MaxValue
                || hash == 0 || (kind != Data && kind != Ack)
                || (kind == Data && (length == 0 || length > MaximumPayload
                    || ProjectileReflectionObservationCodec.Hash(payload) != hash))
                || (kind == Ack && length != 0)) return null;
            byte[] encoded = new byte[HeaderSize + length];
            using (MemoryStream stream = new MemoryStream(encoded))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(PacketKind);
                writer.Write(WireProtocol.Revision);
                writer.Write(Format);
                writer.Write(kind);
                writer.Write(route.WireSession.ToByteArray());
                writer.Write(route.Branch.ToByteArray());
                writer.Write(route.AuthorityIncarnation.ToByteArray());
                writer.Write(route.Floor);
                writer.Write(route.Stream.ToByteArray());
                WriteParticipant(writer, route.Local);
                WriteParticipant(writer, route.Remote);
                writer.Write(sequence);
                writer.Write(hash);
                writer.Write((ushort)length);
                if (length != 0) writer.Write(payload);
                return encoded;
            }
        }

        internal static bool TryRead(byte[] packet, out Frame frame)
        {
            frame = null;
            RouteFields route;
            ulong sequence;
            uint hash;
            if (packet == null || !TryReadHeader(packet, 0, packet.Length, out route, out sequence, out hash)) return false;
            byte[] payload = new byte[packet.Length - HeaderSize];
            Buffer.BlockCopy(packet, HeaderSize, payload, 0, payload.Length);
            frame = new Frame { Route = route.ToRoute(), Kind = packet[3], Sequence = sequence, Hash = hash, Payload = payload };
            return true;
        }

        internal static bool TryReadHeader(byte[] packet, int offset, int length, out RouteFields route,
            out ulong sequence, out uint hash)
        {
            route = default(RouteFields);
            sequence = 0;
            hash = 0;
            if (length < HeaderSize || length > WireProtocol.MaxInnerPayload - WorldHeaderSize
                || packet[offset] != PacketKind || packet[offset + 1] != WireProtocol.Revision
                || packet[offset + 2] != Format) return false;
            byte kind = packet[offset + 3];
            int payloadLength = length - HeaderSize;
            if ((kind != Data && kind != Ack) || (kind == Data ? payloadLength == 0 : payloadLength != 0)
                || BitConverter.ToUInt16(packet, offset + 124) != payloadLength) return false;
            sequence = BitConverter.ToUInt64(packet, offset + 112);
            hash = BitConverter.ToUInt32(packet, offset + 120);
            if (sequence == 0 || sequence == ulong.MaxValue || hash == 0) return false;
            route = ReadRouteFields(packet, offset + 4);
            return route.IsValid && (kind == Ack
                || ProjectileReflectionObservationCodec.Hash(packet, offset + HeaderSize, payloadLength) == hash);
        }

        internal static bool Equal(byte[] left, byte[] right, int rightOffset = 0)
        {
            if (left == null || right == null || left.Length != right.Length - rightOffset) return false;
            for (int index = 0; index < left.Length; index++) if (left[index] != right[rightOffset + index]) return false;
            return true;
        }
    }

    // One authenticated duplex route. A replacement must use a new Stream identity.
    // ACK means bounded inbox storage, never reflection acceptance or execution.
    public sealed class ProjectileReflectionDeliveryChannel
    {
        public const int Window = 16;
        public const float RetrySeconds = 0.25f;

        // Only this internal callback consumes an immutable, pre-wrapped
        // packet synchronously. Arbitrary public Flush callbacks still own a clone.
        internal sealed class FrameSender
        {
            internal Func<byte[], byte[]> Wrap;
            internal Func<byte[], bool> Send;
            internal int Frame, Attempts;

            internal bool Dispatch(byte[] packet)
            {
                Attempts++;
                return Send(packet);
            }
        }

        private sealed class Outgoing
        {
            internal ulong Sequence;
            internal uint Hash;
            internal byte[] Packet, WorldPacket;
            internal int AttemptFrame;
            internal bool Sent, Sending, DeferredAck;
            internal float SentAt;
        }

        private sealed class Incoming
        {
            internal ulong Sequence;
            internal uint Hash;
            internal byte[] Payload;
        }

        private readonly ProjectileReflectionDeliveryRoute route;
        // The window is tiny and append-ordered. Indexed iteration avoids the
        // per-enumerator tree traversal stack on every blocked flush.
        private readonly SortedList<ulong, Outgoing> outgoing = new SortedList<ulong, Outgoing>(Window);
        private readonly Queue<Incoming> incoming = new Queue<Incoming>();
        private readonly SortedDictionary<ulong, Incoming> retained = new SortedDictionary<ulong, Incoming>();
        private readonly Queue<ulong> consumed = new Queue<ulong>();
        private readonly List<Outgoing> scratchBatch = new List<Outgoing>(Window);
        private ulong nextSend = 1, nextReceive = 1;
        private float clock;
        private bool closed, flushing;

        public ProjectileReflectionDeliveryChannel(ProjectileReflectionDeliveryRoute route)
        {
            if (route == null || !route.IsValid) throw new ArgumentException("Invalid reflection delivery route.");
            this.route = route;
        }

        public ProjectileReflectionDeliveryRoute Route { get { return route; } }
        public int OutboxCount { get { return outgoing.Count; } }
        public int InboxCount { get { return incoming.Count; } }
        public int RetainedCount { get { return retained.Count; } }
        public bool Closed { get { return closed; } }
        public ulong NextSequence { get { return nextSend; } }

        public bool TryEnqueue(byte[] payload, out ulong sequence)
        {
            sequence = 0;
            if (closed || payload == null || payload.Length == 0
                || payload.Length > ProjectileReflectionDeliveryWire.MaximumPayload
                || nextSend == ulong.MaxValue || outgoing.Count >= Window) return false;
            if (outgoing.Count != 0 && nextSend - outgoing.Keys[0] >= (ulong)Window) return false;
            byte[] copy = (byte[])payload.Clone();
            uint hash = ProjectileReflectionObservationCodec.Hash(copy);
            byte[] packet = ProjectileReflectionDeliveryWire.Encode(route,
                ProjectileReflectionDeliveryWire.Data, nextSend, hash, copy);
            if (packet == null) return false;
            sequence = nextSend++;
            outgoing.Add(sequence, new Outgoing { Sequence = sequence, Hash = hash, Packet = packet });
            return true;
        }

        public int Flush(float now, Func<byte[], bool> trySend, int maximumAttempts)
        {
            if (closed || flushing || trySend == null || maximumAttempts <= 0
                || float.IsNaN(now) || float.IsInfinity(now) || now < clock) return 0;
            clock = now;
            int accepted = 0, attempts = 0;
            scratchBatch.Clear();
            for (int i = 0; i < outgoing.Count; i++) scratchBatch.Add(outgoing.Values[i]);
            FrameSender sender = trySend.Target as FrameSender;
            flushing = true;
            try
            {
                for (int batchIndex = 0; batchIndex < scratchBatch.Count; batchIndex++)
                {
                    Outgoing item = scratchBatch[batchIndex];
                    Outgoing current;
                    if (closed || attempts >= maximumAttempts) break;
                    if (!outgoing.TryGetValue(item.Sequence, out current) || !object.ReferenceEquals(item, current)
                        || (item.Sent && now - item.SentAt < RetrySeconds)
                        || (sender != null && item.WorldPacket != null && item.AttemptFrame == sender.Frame)) continue;
                    attempts++;
                    item.Sending = true;
                    item.DeferredAck = false;
                    bool sent = false;
                    try
                    {
                        if (sender == null) sent = trySend((byte[])item.Packet.Clone());
                        else
                        {
                            if (item.WorldPacket == null) item.WorldPacket = sender.Wrap(item.Packet);
                            item.AttemptFrame = sender.Frame;
                            sent = trySend(item.WorldPacket);
                        }
                    }
                    finally
                    {
                        item.Sending = false;
                        if (sent) accepted++;
                        if (!closed && outgoing.TryGetValue(item.Sequence, out current)
                            && object.ReferenceEquals(item, current))
                        {
                            if (sent)
                            {
                                item.Sent = true;
                                item.SentAt = now;
                                if (item.DeferredAck) outgoing.Remove(item.Sequence);
                            }
                            item.DeferredAck = false;
                        }
                    }
                }
            }
            finally
            {
                scratchBatch.Clear();
                flushing = false;
            }
            return accepted;
        }

        public bool Receive(byte[] packet, ProjectileReflectionParticipant authenticatedSource, out byte[] ack)
        {
            ack = null;
            ProjectileReflectionDeliveryWire.RouteFields inbound;
            ulong sequence;
            uint hash;
            return TryReadInbound(packet, authenticatedSource, out inbound, out sequence, out hash)
                && ReceiveValidated(packet, sequence, hash, out ack);
        }

        internal bool TryReadInbound(byte[] packet, ProjectileReflectionParticipant authenticatedSource,
            out ProjectileReflectionDeliveryWire.RouteFields inbound, out ulong sequence, out uint hash)
        {
            inbound = default(ProjectileReflectionDeliveryWire.RouteFields);
            sequence = 0;
            hash = 0;
            return !closed && authenticatedSource.Equals(route.Remote) && packet != null
                && ProjectileReflectionDeliveryWire.TryReadHeader(packet, 0, packet.Length, out inbound, out sequence, out hash)
                && inbound.IsReverseOf(route);
        }

        internal bool ReceiveValidated(byte[] packet, ulong sequence, uint hash, out byte[] ack)
        {
            ack = null;
            if (packet[3] == ProjectileReflectionDeliveryWire.Ack)
            {
                Outgoing item;
                if (!outgoing.TryGetValue(sequence, out item) || item.Hash != hash) return false;
                if (item.Sent) outgoing.Remove(sequence);
                else if (item.Sending) item.DeferredAck = true;
                else return false;
                return true;
            }
            Incoming known;
            if (retained.TryGetValue(sequence, out known))
            {
                if (known.Hash != hash
                    || !ProjectileReflectionDeliveryWire.Equal(known.Payload, packet, ProjectileReflectionDeliveryWire.HeaderSize)) return false;
            }
            else
            {
                if (sequence != nextReceive || incoming.Count >= Window) return false;
                byte[] payload = new byte[packet.Length - ProjectileReflectionDeliveryWire.HeaderSize];
                Buffer.BlockCopy(packet, ProjectileReflectionDeliveryWire.HeaderSize, payload, 0, payload.Length);
                known = new Incoming { Sequence = sequence, Hash = hash, Payload = payload };
                retained.Add(known.Sequence, known);
                incoming.Enqueue(known);
                nextReceive++;
            }
            ack = ProjectileReflectionDeliveryWire.Encode(route, ProjectileReflectionDeliveryWire.Ack,
                sequence, hash, null);
            return true;
        }

        public bool TryPeek(out ulong sequence, out byte[] payload)
        {
            sequence = 0;
            payload = null;
            if (closed || incoming.Count == 0) return false;
            Incoming item = incoming.Peek();
            sequence = item.Sequence;
            payload = (byte[])item.Payload.Clone();
            return true;
        }

        public bool Consume(ulong sequence)
        {
            if (closed || incoming.Count == 0 || incoming.Peek().Sequence != sequence) return false;
            incoming.Dequeue();
            consumed.Enqueue(sequence);
            while (consumed.Count > Window) retained.Remove(consumed.Dequeue());
            return true;
        }

        public void Close()
        {
            closed = true;
            outgoing.Clear();
            incoming.Clear();
            retained.Clear();
            consumed.Clear();
        }
    }
}
