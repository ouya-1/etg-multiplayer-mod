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
        private readonly byte[] invocation, stateBytes;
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
            this.stateBytes = stateBytes == null ? new byte[0] : (byte[])stateBytes.Clone();
        }

        internal ProjectileReflectionMessage(ProjectileReflectionReplicaState snapshot)
        {
            Kind = ProjectileReflectionMessageKind.Snapshot;
            Snapshot = snapshot;
            State = TxnState.Executed;
            ResultHash = snapshot.StateHash;
            invocation = new byte[0];
            stateBytes = snapshot.StateBytes;
        }

        internal ProjectileReflectionMessage(ProjectileReflectionMessageKind kind,
            ProjectileReflectionLeaseLookup lookup)
        {
            Kind = kind;
            Lookup = lookup;
            invocation = new byte[0];
            stateBytes = new byte[0];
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
            if (message.Kind == ProjectileReflectionMessageKind.LeaseQuery)
                return message.Lookup != null && toAuthority && route.Local.Slot != 0;
            if (message.Kind == ProjectileReflectionMessageKind.LeaseReply)
                return message.Lookup != null && fromAuthority && route.Remote.Slot != 0
                    && (message.Lookup.Status != ProjectileReflectionLeaseStatus.Available
                        || route.Contains(message.Lookup.Lease));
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
            byte[] invocation = message.Invocation, state = message.StateBytes;
            ProjectileReflectionRequest request = message.Request;
            using (MemoryStream stream = new MemoryStream(HeaderSize + invocation.Length + state.Length))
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
                writer.Write((ushort)invocation.Length);
                writer.Write((ushort)state.Length);
                writer.Write(invocation);
                writer.Write(state);
                return stream.ToArray();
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
            using (MemoryStream stream = new MemoryStream(available ? LeaseReplySize : LeaseQuerySize))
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
                return stream.ToArray();
            }
        }

        private static bool TryReadLeaseLookup(byte[] packet, out ProjectileReflectionMessage message)
        {
            message = null;
            if (packet.Length < LeaseQuerySize) return false;
            ProjectileReflectionLeaseStatus status = (ProjectileReflectionLeaseStatus)packet[2];
            bool available = status == ProjectileReflectionLeaseStatus.Available;
            if (packet.Length != (available ? LeaseReplySize : LeaseQuerySize)) return false;
            using (BinaryReader reader = new BinaryReader(new MemoryStream(packet, false)))
            {
                reader.BaseStream.Position = 4;
                ProjectileReflectionMessage query = CreateLeaseQuery(reader.ReadUInt32(), reader.ReadUInt64());
                if (query == null) return false;
                if (packet[1] == (byte)ProjectileReflectionMessageKind.LeaseQuery)
                {
                    if (status != ProjectileReflectionLeaseStatus.Query) return false;
                    message = query;
                    return true;
                }
                ProjectileReflectionLease lease = default(ProjectileReflectionLease);
                ProjectileReflectionParticipant holder = default(ProjectileReflectionParticipant);
                if (available)
                {
                    lease = new ProjectileReflectionLease(new Guid(reader.ReadBytes(16)),
                        new Guid(reader.ReadBytes(16)), new Guid(reader.ReadBytes(16)),
                        reader.ReadUInt16(), reader.ReadUInt32(), reader.ReadUInt64());
                    holder = ProjectileReflectionDeliveryWire.ReadParticipant(reader);
                }
                message = CreateLeaseReply(query.Lookup, status, lease, holder);
                return message != null;
            }
        }

        private static byte[] EncodeSnapshot(ProjectileReflectionReplicaState snapshot)
        {
            if (snapshot == null) return null;
            byte[] bytes = snapshot.StateBytes;
            using (MemoryStream stream = new MemoryStream(SnapshotHeaderSize + bytes.Length))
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
                return stream.ToArray();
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
            ProjectileReflectionDeliveryWire.Frame frame;
            if (channel.Closed || !authenticatedSource.Equals(Route.Remote)
                || !ProjectileReflectionDeliveryWire.TryRead(packet, out frame)
                || !frame.Route.Same(Route.Reverse())) return false;
            if (frame.Kind == ProjectileReflectionDeliveryWire.Data)
            {
                ProjectileReflectionMessage message;
                if (!ProjectileReflectionMessageCodec.TryRead(frame.Payload, out message)
                    || !ProjectileReflectionMessageCodec.ValidRoute(message, frame.Route)) return false;
            }
            return channel.Receive(packet, authenticatedSource, out ack);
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
