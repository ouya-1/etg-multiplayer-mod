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
            get
            {
                return WireSession != Guid.Empty && AuthorityIncarnation != Guid.Empty
                    && Floor != 0 && Stream != Guid.Empty && Local.IsValid && Remote.IsValid
                    && Local.Slot != Remote.Slot;
            }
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
            using (MemoryStream stream = new MemoryStream(HeaderSize + length))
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
                return stream.ToArray();
            }
        }

        internal static bool TryRead(byte[] packet, out Frame frame)
        {
            frame = null;
            if (packet == null || packet.Length < HeaderSize
                || packet.Length > WireProtocol.MaxInnerPayload - WorldHeaderSize || packet[0] != PacketKind
                || packet[1] != WireProtocol.Revision || packet[2] != Format
                || (packet[3] != Data && packet[3] != Ack)) return false;
            using (BinaryReader reader = new BinaryReader(new MemoryStream(packet, false)))
            {
                reader.BaseStream.Position = 4;
                Guid session = new Guid(reader.ReadBytes(16)), branch = new Guid(reader.ReadBytes(16));
                Guid authority = new Guid(reader.ReadBytes(16));
                ushort floor = reader.ReadUInt16();
                Guid stream = new Guid(reader.ReadBytes(16));
                ProjectileReflectionDeliveryRoute route = new ProjectileReflectionDeliveryRoute(
                    session, branch, authority, floor, stream,
                    ReadParticipant(reader), ReadParticipant(reader));
                ulong sequence = reader.ReadUInt64();
                uint hash = reader.ReadUInt32();
                int length = reader.ReadUInt16();
                if (!route.IsValid || sequence == 0 || sequence == ulong.MaxValue || hash == 0
                    || length != packet.Length - HeaderSize
                    || (packet[3] == Data && length == 0) || (packet[3] == Ack && length != 0))
                    return false;
                byte[] payload = reader.ReadBytes(length);
                if (packet[3] == Data && ProjectileReflectionObservationCodec.Hash(payload) != hash)
                    return false;
                frame = new Frame { Route = route, Kind = packet[3], Sequence = sequence,
                    Hash = hash, Payload = payload };
                return true;
            }
        }

        internal static bool Equal(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++) if (left[i] != right[i]) return false;
            return true;
        }
    }

    // One authenticated duplex route. A replacement must use a new Stream identity.
    // ACK means bounded inbox storage, never reflection acceptance or execution.
    public sealed class ProjectileReflectionDeliveryChannel
    {
        public const int Window = 16;
        public const float RetrySeconds = 0.25f;

        private sealed class Outgoing
        {
            internal ulong Sequence;
            internal uint Hash;
            internal byte[] Packet;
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
        private readonly SortedDictionary<ulong, Outgoing> outgoing = new SortedDictionary<ulong, Outgoing>();
        private readonly Queue<Incoming> incoming = new Queue<Incoming>();
        private readonly SortedDictionary<ulong, Incoming> retained = new SortedDictionary<ulong, Incoming>();
        private readonly Queue<ulong> consumed = new Queue<ulong>();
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
            foreach (ulong oldest in outgoing.Keys)
            {
                if (nextSend - oldest >= (ulong)Window) return false;
                break;
            }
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
            var batch = new List<Outgoing>(outgoing.Values);
            flushing = true;
            try
            {
                foreach (Outgoing item in batch)
                {
                    Outgoing current;
                    if (closed || attempts >= maximumAttempts) break;
                    if (!outgoing.TryGetValue(item.Sequence, out current) || !object.ReferenceEquals(item, current)
                        || (item.Sent && now - item.SentAt < RetrySeconds)) continue;
                    attempts++;
                    item.Sending = true;
                    item.DeferredAck = false;
                    bool sent = false;
                    try { sent = trySend((byte[])item.Packet.Clone()); }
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
            finally { flushing = false; }
            return accepted;
        }

        public bool Receive(byte[] packet, ProjectileReflectionParticipant authenticatedSource, out byte[] ack)
        {
            ack = null;
            ProjectileReflectionDeliveryWire.Frame frame;
            if (closed || !authenticatedSource.Equals(route.Remote)
                || !ProjectileReflectionDeliveryWire.TryRead(packet, out frame)
                || !frame.Route.Same(route.Reverse())) return false;
            if (frame.Kind == ProjectileReflectionDeliveryWire.Ack)
            {
                Outgoing item;
                if (!outgoing.TryGetValue(frame.Sequence, out item) || item.Hash != frame.Hash) return false;
                if (item.Sent) outgoing.Remove(frame.Sequence);
                else if (item.Sending) item.DeferredAck = true;
                else return false;
                return true;
            }
            Incoming known;
            if (retained.TryGetValue(frame.Sequence, out known))
            {
                if (known.Hash != frame.Hash
                    || !ProjectileReflectionDeliveryWire.Equal(known.Payload, frame.Payload)) return false;
            }
            else
            {
                if (frame.Sequence != nextReceive || incoming.Count >= Window) return false;
                known = new Incoming { Sequence = frame.Sequence, Hash = frame.Hash, Payload = frame.Payload };
                retained.Add(known.Sequence, known);
                incoming.Enqueue(known);
                nextReceive++;
            }
            ack = ProjectileReflectionDeliveryWire.Encode(route, ProjectileReflectionDeliveryWire.Ack,
                frame.Sequence, frame.Hash, null);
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
