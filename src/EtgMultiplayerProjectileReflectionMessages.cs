using System;
using System.IO;

namespace EtgMultiplayer
{
    public enum ProjectileReflectionMessageKind : byte
    {
        Request = 1,
        Release,
        Released,
        Grant,
        Applied,
        Result,
        Snapshot,
        LeaseQuery,
        LeaseReply
    }

    public enum ProjectileReflectionLeaseStatus : byte
    {
        Query,
        Available,
        Busy,
        Unavailable
    }

    public sealed class ProjectileReflectionLeaseLookup
    {
        public readonly uint ProjectileId;
        public readonly ulong Nonce;
        public readonly ProjectileReflectionLeaseStatus Status;
        public readonly ProjectileReflectionLease Lease;
        public readonly ProjectileReflectionParticipant Holder;

        internal ProjectileReflectionLeaseLookup(uint projectileId, ulong nonce,
            ProjectileReflectionLeaseStatus status, ProjectileReflectionLease lease,
            ProjectileReflectionParticipant holder)
        {
            ProjectileId = projectileId;
            Nonce = nonce;
            Status = status;
            Lease = lease;
            Holder = holder;
        }
    }

    public sealed class ProjectileReflectionMessage
    {
        public readonly ProjectileReflectionMessageKind Kind;
        public readonly ProjectileReflectionRequest Request;
        public readonly ProjectileReflectionReplicaState Snapshot;
        public readonly ProjectileReflectionLeaseLookup Lookup;
        public readonly ProjectileReflectionParticipant PreviousHolder;
        public readonly uint ReleasedStateHash, ResultHash;
        public readonly byte State;
        private static readonly byte[] Empty = new byte[0];
        private readonly byte[] invocation, stateBytes;
        internal int PayloadSize { get { return invocation.Length + stateBytes.Length; } }

        // Keep the private arrays inside this class and copy straight into the owned packet.
        internal void WritePayload(byte[] packet, int offset)
        {
            packet[offset++] = (byte)invocation.Length;
            packet[offset++] = (byte)(invocation.Length >> 8);
            packet[offset++] = (byte)stateBytes.Length;
            packet[offset++] = (byte)(stateBytes.Length >> 8);
            Buffer.BlockCopy(invocation, 0, packet, offset, invocation.Length);
            Buffer.BlockCopy(stateBytes, 0, packet, offset + invocation.Length, stateBytes.Length);
        }
        public byte[] Invocation { get { return (byte[])invocation.Clone(); } }
        public byte[] StateBytes { get { return (byte[])stateBytes.Clone(); } }

        internal ProjectileReflectionMessage(ProjectileReflectionMessageKind kind,
            ProjectileReflectionRequest request, ProjectileReflectionParticipant previousHolder,
            uint releasedStateHash, uint resultHash, byte state, byte[] invocation, byte[] stateBytes)
        {
            Kind = kind;
            Request = request;
            PreviousHolder = previousHolder;
            ReleasedStateHash = releasedStateHash;
            ResultHash = resultHash;
            State = state;
            this.invocation = (byte[])invocation.Clone();
            this.stateBytes = stateBytes == null || stateBytes.Length == 0 ? Empty : (byte[])stateBytes.Clone();
        }

        internal ProjectileReflectionMessage(ProjectileReflectionReplicaState snapshot)
        {
            Kind = ProjectileReflectionMessageKind.Snapshot;
            Snapshot = snapshot;
            State = TxnState.Executed;
            ResultHash = snapshot.StateHash;
            invocation = Empty;
            stateBytes = snapshot.StateBytes;
        }

        internal ProjectileReflectionMessage(ProjectileReflectionMessageKind kind,
            ProjectileReflectionLeaseLookup lookup)
        {
            Kind = kind;
            Lookup = lookup;
            invocation = Empty;
            stateBytes = Empty;
        }

        public ProjectileReflectionGrant Grant()
        {
            if ((Kind != ProjectileReflectionMessageKind.Grant
                    && Kind != ProjectileReflectionMessageKind.Applied
                    && Kind != ProjectileReflectionMessageKind.Result)
                || ReleasedStateHash == 0 || !PreviousHolder.IsValid
                || Request.ExpectedLease.Version == ulong.MaxValue) return null;
            return new ProjectileReflectionGrant(Request, PreviousHolder, ReleasedStateHash);
        }
    }

    // StateBytes is an opaque, bounded transfer payload. Encoding observations here
    // does not make them a restorable native component graph.
    public static class ProjectileReflectionMessageCodec
    {
        public const byte Format = 1;
        public const int HeaderSize = 140;
        public const int SnapshotHeaderSize = 97;
        public const int LeaseQuerySize = 16, LeaseReplySize = 99;
        public const int MaximumStateBytes = ProjectileReflectionDeliveryWire.MaximumPayload
            - HeaderSize - ProjectileReflectionObservationCodec.InvocationSize;

        private static bool EmptyParticipant(ProjectileReflectionParticipant value)
        {
            return value.Slot == 0 && value.Incarnation == Guid.Empty && value.ConnectionGeneration == 0;
        }

        public static bool ValidRoute(ProjectileReflectionMessage message, ProjectileReflectionDeliveryRoute route)
        {
            if (message == null || route == null || !route.IsValid) return false;
            bool fromAuthority = route.Local.Slot == 0 && route.Local.Incarnation == route.AuthorityIncarnation;
            bool toAuthority = route.Remote.Slot == 0 && route.Remote.Incarnation == route.AuthorityIncarnation;
            if (message.Kind == ProjectileReflectionMessageKind.Snapshot)
                return message.Snapshot != null && route.Contains(message.Snapshot.Lease)
                    && fromAuthority && route.Remote.Slot != 0;
            if (message.Kind == ProjectileReflectionMessageKind.LeaseQuery || message.Kind == ProjectileReflectionMessageKind.LeaseReply)
                return message.Lookup != null && ValidLeaseRoute(message.Kind, message.Lookup.Status,
                    message.Lookup.Lease, route);
            if (message.Request == null || !route.Contains(message.Request.ExpectedLease)) return false;
            if (message.Kind == ProjectileReflectionMessageKind.Request || message.Kind == ProjectileReflectionMessageKind.Applied)
                return toAuthority && route.Local.Equals(message.Request.Requester);
            if (message.Kind == ProjectileReflectionMessageKind.Release)
                return fromAuthority && route.Remote.Equals(message.PreviousHolder);
            if (message.Kind == ProjectileReflectionMessageKind.Released)
                return toAuthority && route.Local.Equals(message.PreviousHolder);
            if (message.Kind == ProjectileReflectionMessageKind.Grant || message.Kind == ProjectileReflectionMessageKind.Result)
                return fromAuthority && route.Remote.Equals(message.Request.Requester);
            return false;
        }

        public static ProjectileReflectionMessage CreateSnapshot(ProjectileReflectionReplicaState snapshot)
        {
            return snapshot == null ? null : new ProjectileReflectionMessage(snapshot);
        }

        public static ProjectileReflectionMessage CreateLeaseQuery(uint projectileId, ulong nonce)
        {
            if (projectileId == 0 || nonce == 0 || nonce == ulong.MaxValue) return null;
            return new ProjectileReflectionMessage(ProjectileReflectionMessageKind.LeaseQuery,
                new ProjectileReflectionLeaseLookup(projectileId, nonce, ProjectileReflectionLeaseStatus.Query,
                    default(ProjectileReflectionLease), default(ProjectileReflectionParticipant)));
        }

        public static ProjectileReflectionMessage CreateLeaseReply(ProjectileReflectionLeaseLookup query,
            ProjectileReflectionLeaseStatus status, ProjectileReflectionLease lease,
            ProjectileReflectionParticipant holder)
        {
            if (query == null || query.Status != ProjectileReflectionLeaseStatus.Query
                || query.ProjectileId == 0 || query.Nonce == 0 || query.Nonce == ulong.MaxValue) return null;
            if (status == ProjectileReflectionLeaseStatus.Available)
            {
                if (!lease.IsValid || lease.ProjectileId != query.ProjectileId || !holder.IsValid) return null;
            }
            else if ((status != ProjectileReflectionLeaseStatus.Busy && status != ProjectileReflectionLeaseStatus.Unavailable)
                || !lease.Equals(default(ProjectileReflectionLease)) || !EmptyParticipant(holder)) return null;
            return new ProjectileReflectionMessage(ProjectileReflectionMessageKind.LeaseReply,
                new ProjectileReflectionLeaseLookup(query.ProjectileId, query.Nonce, status, lease, holder));
        }

        public static ProjectileReflectionMessage Create(ProjectileReflectionMessageKind kind,
            ProjectileReflectionRequest request, ProjectileReflectionParticipant previousHolder,
            uint releasedStateHash, uint resultHash, byte state, byte[] invocation, byte[] stateBytes)
        {
            ProjectileReflectionInvocation decoded;
            int length = stateBytes == null ? 0 : stateBytes.Length;
            if (request == null || !request.IsValid || length > MaximumStateBytes
                || !ProjectileReflectionObservationCodec.TryReadInvocation(invocation,
                    request.ExpectedLease, out decoded)
                || ProjectileReflectionObservationCodec.Hash(invocation) != request.PayloadHash) return null;
            bool valid = false;
            bool holder = previousHolder.IsValid;
            bool noHolder = EmptyParticipant(previousHolder);
            bool grant = holder && releasedStateHash != 0 && request.ExpectedLease.Version != ulong.MaxValue;
            if (kind == ProjectileReflectionMessageKind.Request)
                valid = noHolder && releasedStateHash == 0 && resultHash == 0 && state == TxnState.Unknown && length == 0;
            else if (kind == ProjectileReflectionMessageKind.Release)
                valid = holder && releasedStateHash == 0 && resultHash == 0 && state == TxnState.Unknown
                    && length == 0 && request.ExpectedLease.Version != ulong.MaxValue;
            else if (kind == ProjectileReflectionMessageKind.Released || kind == ProjectileReflectionMessageKind.Grant)
                valid = grant && resultHash == 0 && state == TxnState.Unknown && length != 0
                    && ProjectileReflectionObservationCodec.Hash(stateBytes) == releasedStateHash;
            else if (kind == ProjectileReflectionMessageKind.Applied || kind == ProjectileReflectionMessageKind.Result)
            {
                if (state == TxnState.Executed)
                    valid = grant && resultHash != 0 && length != 0
                        && ProjectileReflectionObservationCodec.Hash(stateBytes) == resultHash;
                else if (state == TxnState.Indeterminate)
                    valid = grant && resultHash == 0 && length == 0;
                else if (kind == ProjectileReflectionMessageKind.Result && state == TxnState.Aborted)
                    valid = noHolder && releasedStateHash == 0 && resultHash != 0 && length == 0;
            }
            return valid ? new ProjectileReflectionMessage(kind, request, previousHolder,
                releasedStateHash, resultHash, state, invocation, stateBytes) : null;
        }

        public static byte[] Encode(ProjectileReflectionMessage message)
        {
            if (message == null) return null;
            if (message.Kind == ProjectileReflectionMessageKind.Snapshot) return EncodeSnapshot(message.Snapshot);
            if (message.Lookup != null) return EncodeLeaseLookup(message);

            ProjectileReflectionRequest request = message.Request;
            byte[] encoded = new byte[HeaderSize + message.PayloadSize];
            using (MemoryStream stream = new MemoryStream(encoded))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(Format);
                writer.Write((byte)message.Kind);
                writer.Write(message.State);
                writer.Write((byte)0);
                ProjectileReflectionLease lease = request.ExpectedLease;
                writer.Write(lease.WireSession.ToByteArray());
                writer.Write(lease.Branch.ToByteArray());
                writer.Write(lease.AuthorityIncarnation.ToByteArray());
                writer.Write(lease.Floor);
                writer.Write(lease.ProjectileId);
                writer.Write(lease.Version);
                ProjectileReflectionDeliveryWire.WriteParticipant(writer, request.Requester);
                writer.Write(request.DeliverySequence);
                writer.Write(request.Key.TxnId);
                writer.Write(request.PayloadHash);
                ProjectileReflectionDeliveryWire.WriteParticipant(writer, message.PreviousHolder);
                writer.Write(message.ReleasedStateHash);
                writer.Write(message.ResultHash);
                message.WritePayload(encoded, (int)stream.Position);
                return encoded;
            }
        }

        public static bool TryRead(byte[] packet, out ProjectileReflectionMessage message)
        {
            message = null;
            if (packet == null || packet.Length < 4 || packet.Length > ProjectileReflectionDeliveryWire.MaximumPayload
                || packet[0] != Format || packet[3] != 0) return false;
            if (packet[1] == (byte)ProjectileReflectionMessageKind.Snapshot) return TryReadSnapshot(packet, out message);
            if (packet[1] == (byte)ProjectileReflectionMessageKind.LeaseQuery
                || packet[1] == (byte)ProjectileReflectionMessageKind.LeaseReply)
                return TryReadLeaseLookup(packet, out message);
            if (packet.Length < HeaderSize + ProjectileReflectionObservationCodec.InvocationSize) return false;
            using (BinaryReader reader = new BinaryReader(new MemoryStream(packet, false)))
            {
                reader.BaseStream.Position = 4;
                ProjectileReflectionLease lease = new ProjectileReflectionLease(
                    new Guid(reader.ReadBytes(16)), new Guid(reader.ReadBytes(16)),
                    new Guid(reader.ReadBytes(16)), reader.ReadUInt16(), reader.ReadUInt32(), reader.ReadUInt64());
                ProjectileReflectionParticipant requester = ProjectileReflectionDeliveryWire.ReadParticipant(reader);
                ProjectileReflectionRequest request = new ProjectileReflectionRequest(lease, requester,
                    reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt32());
                ProjectileReflectionParticipant previous = ProjectileReflectionDeliveryWire.ReadParticipant(reader);
                uint releasedHash = reader.ReadUInt32(), resultHash = reader.ReadUInt32();
                int invocationLength = reader.ReadUInt16(), stateLength = reader.ReadUInt16();
                if (invocationLength != ProjectileReflectionObservationCodec.InvocationSize
                    || stateLength > MaximumStateBytes
                    || packet.Length != HeaderSize + invocationLength + stateLength) return false;
                message = Create((ProjectileReflectionMessageKind)packet[1], request, previous,
                    releasedHash, resultHash, packet[2], reader.ReadBytes(invocationLength), reader.ReadBytes(stateLength));
                return message != null;
            }
        }

        private static byte[] EncodeLeaseLookup(ProjectileReflectionMessage message)
        {
            ProjectileReflectionLeaseLookup lookup = message.Lookup;
            bool available = lookup.Status == ProjectileReflectionLeaseStatus.Available;
            byte[] encoded = new byte[available ? LeaseReplySize : LeaseQuerySize];
            using (MemoryStream stream = new MemoryStream(encoded))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(Format);
                writer.Write((byte)message.Kind);
                writer.Write((byte)lookup.Status);
                writer.Write((byte)0);
                writer.Write(lookup.ProjectileId);
                writer.Write(lookup.Nonce);
                if (available)
                {
                    ProjectileReflectionLease lease = lookup.Lease;
                    writer.Write(lease.WireSession.ToByteArray());
                    writer.Write(lease.Branch.ToByteArray());
                    writer.Write(lease.AuthorityIncarnation.ToByteArray());
                    writer.Write(lease.Floor);
                    writer.Write(lease.ProjectileId);
                    writer.Write(lease.Version);
                    ProjectileReflectionDeliveryWire.WriteParticipant(writer, lookup.Holder);
                }
                return encoded;
            }
        }

        private static bool ValidLeaseRoute(ProjectileReflectionMessageKind kind, ProjectileReflectionLeaseStatus status,
            ProjectileReflectionLease lease, ProjectileReflectionDeliveryRoute route, bool incoming = false)
        {
            bool query = kind == ProjectileReflectionMessageKind.LeaseQuery;
            bool localAuthority = query == incoming;
            ProjectileReflectionParticipant authority = localAuthority ? route.Local : route.Remote;
            ProjectileReflectionParticipant client = localAuthority ? route.Remote : route.Local;
            return authority.Slot == 0 && authority.Incarnation == route.AuthorityIncarnation && client.Slot != 0
                && (query || status != ProjectileReflectionLeaseStatus.Available || route.Contains(lease));
        }

        internal static bool IsLeaseLookup(byte[] packet, int offset)
        {
            return packet.Length - offset >= 2 && (packet[offset + 1] == (byte)ProjectileReflectionMessageKind.LeaseQuery
                || packet[offset + 1] == (byte)ProjectileReflectionMessageKind.LeaseReply);
        }

        private struct LeaseLookupFields
        {
            internal uint ProjectileId;
            internal ulong Nonce;
            internal ProjectileReflectionLeaseStatus Status;
            internal ProjectileReflectionLease Lease;
            internal ProjectileReflectionParticipant Holder;
        }

        internal static bool ValidateInboundLeaseLookup(byte[] packet, int offset, ProjectileReflectionDeliveryRoute route)
        {
            LeaseLookupFields fields;
            return TryReadLeaseLookupFields(packet, offset, out fields)
                && ValidLeaseRoute((ProjectileReflectionMessageKind)packet[offset + 1], fields.Status, fields.Lease, route, true);
        }

        private static bool TryReadLeaseLookup(byte[] packet, out ProjectileReflectionMessage message)
        {
            message = null;
            LeaseLookupFields fields;
            if (!TryReadLeaseLookupFields(packet, 0, out fields)) return false;
            message = new ProjectileReflectionMessage((ProjectileReflectionMessageKind)packet[1],
                new ProjectileReflectionLeaseLookup(fields.ProjectileId, fields.Nonce, fields.Status, fields.Lease, fields.Holder));
            return true;
        }

        private static bool TryReadLeaseLookupFields(byte[] packet, int offset, out LeaseLookupFields fields)
        {
            fields = default(LeaseLookupFields);
            int length = packet.Length - offset;
            if (length < LeaseQuerySize || packet[offset] != Format || packet[offset + 3] != 0) return false;
            fields.Status = (ProjectileReflectionLeaseStatus)packet[offset + 2];
            bool available = fields.Status == ProjectileReflectionLeaseStatus.Available;
            if (length != (available ? LeaseReplySize : LeaseQuerySize)) return false;
            fields.ProjectileId = BitConverter.ToUInt32(packet, offset + 4);
            fields.Nonce = BitConverter.ToUInt64(packet, offset + 8);
            if (fields.ProjectileId == 0 || fields.Nonce == 0 || fields.Nonce == ulong.MaxValue) return false;
            if (packet[offset + 1] == (byte)ProjectileReflectionMessageKind.LeaseQuery)
                return fields.Status == ProjectileReflectionLeaseStatus.Query;
            if (!available)
                return fields.Status == ProjectileReflectionLeaseStatus.Busy || fields.Status == ProjectileReflectionLeaseStatus.Unavailable;
            fields.Lease = new ProjectileReflectionLease(EnvelopeCodec.ReadGuid(packet, offset + 16),
                EnvelopeCodec.ReadGuid(packet, offset + 32), EnvelopeCodec.ReadGuid(packet, offset + 48),
                BitConverter.ToUInt16(packet, offset + 64), BitConverter.ToUInt32(packet, offset + 66), BitConverter.ToUInt64(packet, offset + 70));
            fields.Holder = ProjectileReflectionDeliveryWire.ReadParticipant(packet, offset + 78);
            return fields.Lease.IsValid && fields.Lease.ProjectileId == fields.ProjectileId && fields.Holder.IsValid;
        }

        private static byte[] EncodeSnapshot(ProjectileReflectionReplicaState snapshot)
        {
            if (snapshot == null) return null;
            byte[] bytes = snapshot.StateBytes;
            byte[] encoded = new byte[SnapshotHeaderSize + bytes.Length];
            using (MemoryStream stream = new MemoryStream(encoded))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(Format);
                writer.Write((byte)ProjectileReflectionMessageKind.Snapshot);
                writer.Write(TxnState.Executed);
                writer.Write((byte)0);
                ProjectileReflectionLease lease = snapshot.Lease;
                writer.Write(lease.WireSession.ToByteArray());
                writer.Write(lease.Branch.ToByteArray());
                writer.Write(lease.AuthorityIncarnation.ToByteArray());
                writer.Write(lease.Floor);
                writer.Write(lease.ProjectileId);
                writer.Write(lease.Version);
                ProjectileReflectionDeliveryWire.WriteParticipant(writer, snapshot.Holder);
                writer.Write(snapshot.WorldSequence);
                writer.Write(snapshot.StateHash);
                writer.Write((ushort)bytes.Length);
                writer.Write(bytes);
                return encoded;
            }
        }

        private static bool TryReadSnapshot(byte[] packet, out ProjectileReflectionMessage message)
        {
            message = null;
            if (packet.Length < SnapshotHeaderSize + ProjectileReflectionObservationCodec.ObservationSize
                || packet[2] != TxnState.Executed) return false;
            using (BinaryReader reader = new BinaryReader(new MemoryStream(packet, false)))
            {
                reader.BaseStream.Position = 4;
                ProjectileReflectionLease lease = new ProjectileReflectionLease(
                    new Guid(reader.ReadBytes(16)), new Guid(reader.ReadBytes(16)),
                    new Guid(reader.ReadBytes(16)), reader.ReadUInt16(), reader.ReadUInt32(), reader.ReadUInt64());
                ProjectileReflectionParticipant holder = ProjectileReflectionDeliveryWire.ReadParticipant(reader);
                uint worldSequence = reader.ReadUInt32(), hash = reader.ReadUInt32();
                int length = reader.ReadUInt16();
                if (packet.Length != SnapshotHeaderSize + length) return false;
                ProjectileReflectionReplicaState snapshot = ProjectileReflectionReplicaState.Create(
                    lease, holder, worldSequence, reader.ReadBytes(length));
                if (snapshot == null || snapshot.StateHash != hash) return false;
                message = CreateSnapshot(snapshot);
                return true;
            }
        }
    }

    // Only authenticated, phase-appropriate messages may earn a storage ACK.
    // Gameplay eligibility and native execution still belong to the authority/endpoint.
    public sealed class ProjectileReflectionMessageDelivery
    {
        private readonly ProjectileReflectionDeliveryChannel channel;
        public ProjectileReflectionMessageDelivery(ProjectileReflectionDeliveryRoute route)
        {
            channel = new ProjectileReflectionDeliveryChannel(route);
        }

        public ProjectileReflectionDeliveryRoute Route { get { return channel.Route; } }
        public int OutboxCount { get { return channel.OutboxCount; } }
        public int InboxCount { get { return channel.InboxCount; } }
        public bool Closed { get { return channel.Closed; } }

        public bool TryEnqueue(ProjectileReflectionMessage message, out ulong sequence)
        {
            sequence = 0;
            return ProjectileReflectionMessageCodec.ValidRoute(message, Route)
                && channel.TryEnqueue(ProjectileReflectionMessageCodec.Encode(message), out sequence);
        }

        public int Flush(float now, Func<byte[], bool> trySend, int maximumAttempts)
        {
            return channel.Flush(now, trySend, maximumAttempts);
        }

        public bool Receive(byte[] packet, ProjectileReflectionParticipant authenticatedSource, out byte[] ack)
        {
            ack = null;
            ProjectileReflectionDeliveryWire.RouteFields inbound;
            ulong sequence;
            uint hash;
            if (!channel.TryReadInbound(packet, authenticatedSource, out inbound, out sequence, out hash)) return false;
            if (packet[3] == ProjectileReflectionDeliveryWire.Data)
            {
                int offset = ProjectileReflectionDeliveryWire.HeaderSize;
                if (ProjectileReflectionMessageCodec.IsLeaseLookup(packet, offset))
                {
                    if (!ProjectileReflectionMessageCodec.ValidateInboundLeaseLookup(packet, offset, Route)) return false;
                }
                else
                {
                    byte[] payload = new byte[packet.Length - offset];
                    Buffer.BlockCopy(packet, offset, payload, 0, payload.Length);
                    ProjectileReflectionMessage message;
                    if (!ProjectileReflectionMessageCodec.TryRead(payload, out message)
                        || !ProjectileReflectionMessageCodec.ValidRoute(message, inbound.ToRoute())) return false;
                }
            }
            return channel.ReceiveValidated(packet, sequence, hash, out ack);
        }

        public bool TryPeek(out ulong sequence, out ProjectileReflectionMessage message)
        {
            byte[] payload;
            message = null;
            return channel.TryPeek(out sequence, out payload)
                && ProjectileReflectionMessageCodec.TryRead(payload, out message);
        }

        public bool Consume(ulong sequence) { return channel.Consume(sequence); }
        public void Close() { channel.Close(); }
    }
}
