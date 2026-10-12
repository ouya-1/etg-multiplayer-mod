using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ReflectionTransportScope
        {
            internal object lifetime;
            internal Guid session, participant, branch, authority;
            internal uint epoch, binding;
            internal int floor, slot;
            internal bool client;
        }

        private sealed class ReflectionTransportPeer
        {
            internal ReflectionTransportScope scope;
            internal Peer connection, identity;
            internal PeerHandle handle;
            internal Guid participant, incarnation, identityParticipant, challenge;
            internal uint binding, generation, identityBinding;
            internal int slot;
            internal ulong clientGeneration, hostGeneration;
            internal float lastHello = float.NaN, lastOffer = float.NaN;
            internal bool ready, closed;
            internal ProjectileReflectionMessageDelivery delivery;
            internal readonly Dictionary<uint, ulong> publishedReflections = new Dictionary<uint, ulong>();
            internal readonly Dictionary<uint, PendingReflectionLeaseQuery> leaseQueries =
                new Dictionary<uint, PendingReflectionLeaseQuery>();
            internal readonly Dictionary<uint, ProjectileReflectionReplicaState> pendingReflections =
                new Dictionary<uint, ProjectileReflectionReplicaState>();
            internal int leaseQueryCursor;
            internal ulong nextLeaseQuery;
            internal float lastLeaseQuery = float.NaN;
        }

        private sealed class ReflectionTransportInbound
        {
            internal ReflectionTransportPeer owner;
            internal ProjectileReflectionMessageDelivery channel;
            internal ProjectileReflectionMessage message;
            internal ulong sequence;
        }

        private readonly Dictionary<PeerHandle, ReflectionTransportPeer> reflectionTransportPeers =
            new Dictionary<PeerHandle, ReflectionTransportPeer>();
        private ReflectionTransportScope reflectionTransportScope;
        private ulong reflectionTransportNextClient, reflectionTransportNextHost;
        private bool reflectionTransportBusy;
        private long reflectionTransportRejected, reflectionTransportRetired;

        private void CloseReflectionTransportPeer(ReflectionTransportPeer peer)
        {
            if (peer == null || peer.closed) return;
            peer.closed = true;
            peer.ready = false;
            if (peer.delivery != null) peer.delivery.Close();
            peer.publishedReflections.Clear();
            peer.leaseQueries.Clear();
            peer.pendingReflections.Clear();
            ReflectionTransportPeer current;
            if (reflectionTransportPeers.TryGetValue(peer.handle, out current) && ReferenceEquals(peer, current))
                reflectionTransportPeers.Remove(peer.handle);
            reflectionTransportRetired++;
        }

        private void ClearProjectileReflectionTransport()
        {
            foreach (ReflectionTransportPeer peer in new List<ReflectionTransportPeer>(reflectionTransportPeers.Values))
                CloseReflectionTransportPeer(peer);
            reflectionTransportScope = null;
            // Handshake generations never rewind when a floor/recovery scope is retired.
        }

        private bool ReflectionTransportScopeCurrent(ReflectionTransportScope scope)
        {
            int floor = IsClient ? myFloor : hostFloorCounter;
            return scope != null && ReferenceEquals(Instance, this) && sessionStarted && TransportReady
                && !localSessionLeftNatively
                && !gameOverRequested && !settlementFinalized && (IsClient || hosting)
                && !ClientRecoveryBlocked && recoveryReadiness.AllowGameplayRequest()
                && IsFinite(Time.unscaledTime) && floor > 0 && floor <= ushort.MaxValue
                && scope.client == IsClient && scope.floor == floor && scope.epoch == sessionEpoch
                && sessionEpoch != 0 && scope.session == wireSessionId && wireSessionId != Guid.Empty
                && scope.participant == participantId && scope.binding != 0 && scope.binding == LocalOriginBinding()
                && scope.slot == (IsClient ? mySlot : 0) && scope.slot >= 0 && scope.slot <= MaxPeers
                && (!IsClient || scope.slot > 0)
                && ReferenceEquals(scope.lifetime, projectileReflectionLifetime)
                && (IsClient || (scope.branch == CurrentBranchId() && scope.authority == EnsureLocalIncarnation()));
        }

        private bool EnsureProjectileReflectionTransport()
        {
            if (ReflectionTransportScopeCurrent(reflectionTransportScope)) return true;
            ClearProjectileReflectionTransport();
            ReflectionTransportScope scope = new ReflectionTransportScope {
                lifetime = projectileReflectionLifetime, client = IsClient, session = wireSessionId,
                participant = participantId, epoch = sessionEpoch, binding = LocalOriginBinding(),
                floor = IsClient ? myFloor : hostFloorCounter, slot = IsClient ? mySlot : 0,
                branch = IsClient ? Guid.Empty : CurrentBranchId(),
                authority = IsClient ? Guid.Empty : EnsureLocalIncarnation()
            };
            if (!ReflectionTransportScopeCurrent(scope)) return false;
            reflectionTransportScope = scope;
            return true;
        }

        private bool ReflectionTransportPeerCurrent(ReflectionTransportPeer peer)
        {
            Peer current, identity;
            if (peer == null || peer.closed || !ReferenceEquals(peer.scope, reflectionTransportScope)
                || !ReflectionTransportScopeCurrent(peer.scope)
                || !peers.TryGetValue(peer.handle, out current) || !ReferenceEquals(current, peer.connection)
                || !current.handle.Equals(peer.handle) || current.assignedSlot != peer.slot
                || current.participantId != peer.participant || current.originBinding != peer.binding
                || current.connectionGeneration != peer.generation || current.incarnationId != peer.incarnation
                || current.lastRx >= PeerTimeout || current.recoveryRequired || current.transportRecoveryPending)
                return false;
            if (!IsClient)
                return peer.slot > 0 && peer.slot <= MaxPeers && peer.binding != 0
                    && peer.incarnation != Guid.Empty && current.contentVerified
                    && current.loadedFloor == peer.scope.floor && ReferenceEquals(FindPeerBySlot(peer.slot), current);
            return peer.slot == 0 && peer.handle.Equals(manualPeer)
                && remotePlayers.TryGetValue(0, out identity) && ReferenceEquals(identity, peer.identity)
                && identity.handle.Equals(peer.handle) && identity.assignedSlot == 0
                && identity.participantId == peer.identityParticipant && identity.originBinding == peer.identityBinding
                && peer.identityBinding != 0 && RemoteIdentityAdmitted(0, peer.identityBinding, identity);
        }

        private ReflectionTransportPeer GetReflectionTransportPeer(PeerHandle handle)
        {
            ReflectionTransportPeer peer;
            if (reflectionTransportPeers.TryGetValue(handle, out peer))
            {
                if (ReflectionTransportPeerCurrent(peer)) return peer;
                CloseReflectionTransportPeer(peer);
            }
            Peer connection, identity = null;
            if (reflectionTransportScope == null || !peers.TryGetValue(handle, out connection) || connection == null
                || reflectionTransportPeers.Count >= MaxPeers
                || (IsClient && (!handle.Equals(manualPeer) || !remotePlayers.TryGetValue(0, out identity)))) return null;
            peer = new ReflectionTransportPeer {
                scope = reflectionTransportScope, connection = connection, identity = identity, handle = handle,
                participant = connection.participantId, incarnation = connection.incarnationId,
                binding = connection.originBinding, generation = connection.connectionGeneration,
                slot = connection.assignedSlot, identityBinding = identity == null ? 0 : identity.originBinding,
                identityParticipant = identity == null ? Guid.Empty : identity.participantId
            };
            if (!ReflectionTransportPeerCurrent(peer)) return null;
            if (IsClient)
            {
                if (reflectionTransportNextClient >= ulong.MaxValue - 1) return null;
                peer.clientGeneration = ++reflectionTransportNextClient;
                peer.challenge = Guid.NewGuid();
            }
            reflectionTransportPeers.Add(handle, peer);
            return peer;
        }

        private bool SendReflectionTransportPacket(ReflectionTransportPeer peer, byte[] packet)
        {
            if (packet == null || !ReflectionTransportPeerCurrent(peer)) return false;
            SendResult result = TrySendWorldPacketToPeer(packet, peer.handle);
            return result == SendResult.Sent && ReflectionTransportPeerCurrent(peer);
        }

        private static bool ReflectionTransportDue(float now, float last, float interval)
        {
            return float.IsNaN(last) || now < last || now - last >= interval;
        }

        private void SendReflectionTransportOffer(ReflectionTransportPeer peer)
        {
            if (peer.delivery == null) return;
            SendReflectionTransportPacket(peer, ProjectileReflectionTransportWire.EncodeOffer(
                ProjectileReflectionTransportWire.Offer, peer.clientGeneration, peer.challenge,
                peer.hostGeneration, peer.delivery.Route));
        }

        private void TickProjectileReflectionTransport()
        {
            if (reflectionTransportBusy) return;
            reflectionTransportBusy = true;
            try
            {
                if (!EnsureProjectileReflectionTransport()) return;
                foreach (ReflectionTransportPeer old in new List<ReflectionTransportPeer>(reflectionTransportPeers.Values))
                    if (!ReflectionTransportPeerCurrent(old)) CloseReflectionTransportPeer(old);
                if (IsClient) GetReflectionTransportPeer(manualPeer);
                float now = Time.unscaledTime;
                foreach (ReflectionTransportPeer peer in new List<ReflectionTransportPeer>(reflectionTransportPeers.Values))
                {
                    if (!ReflectionTransportPeerCurrent(peer)) continue;
                    if (IsClient && ReflectionTransportDue(now, peer.lastHello,
                        peer.ready ? 1f : ProjectileReflectionDeliveryChannel.RetrySeconds))
                    {
                        peer.lastHello = now;
                        SendReflectionTransportPacket(peer, ProjectileReflectionTransportWire.EncodeHello(
                            (byte)peer.scope.slot, peer.clientGeneration, peer.challenge,
                            peer.scope.binding, peer.identityBinding));
                    }
                    else if (!IsClient && !peer.ready && peer.delivery != null
                        && ReflectionTransportDue(now, peer.lastOffer, ProjectileReflectionDeliveryChannel.RetrySeconds))
                    {
                        peer.lastOffer = now;
                        SendReflectionTransportOffer(peer);
                    }
                    if (!ReflectionTransportPeerCurrent(peer) || !peer.ready || peer.delivery == null) continue;
                    ProjectileReflectionMessageDelivery channel = peer.delivery;
                    ApplyPendingProjectileReflectionSnapshots(peer);
                    ReflectionTransportInbound inbound;
                    int consumed = 0;
                    while (consumed < 8 && PeekProjectileReflectionMessage(peer.handle, out inbound))
                    {
                        bool handled = inbound.message.Kind == ProjectileReflectionMessageKind.Snapshot
                            ? HandleProjectileReflectionSnapshot(peer, inbound.message.Snapshot)
                            : HandleProjectileReflectionLeaseLookup(peer, inbound.message);
                        if (!handled || !ConsumeProjectileReflectionMessage(inbound)) break;
                        consumed++;
                    }
                    QueueProjectileReflectionLeaseQueries(peer, now);
                    PublishProjectileReflectionSnapshots(channel, peer.publishedReflections);
                    channel.Flush(now, delegate(byte[] packet) {
                        return ReferenceEquals(peer.delivery, channel) && ReflectionTransportPeerCurrent(peer)
                            && SendReflectionTransportPacket(peer, ProjectileReflectionTransportWire.WrapDelivery(packet))
                            && ReferenceEquals(peer.delivery, channel);
                    }, 8);
                }
            }
            finally { reflectionTransportBusy = false; }
        }

        private void HandleProjectileReflectionTransport(byte[] packet, PeerHandle source)
        {
            ProjectileReflectionTransportWire.Frame frame;
            if (!ProjectileReflectionTransportWire.TryRead(packet, out frame)
                || !EnsureProjectileReflectionTransport()) { reflectionTransportRejected++; return; }
            ReflectionTransportPeer peer = GetReflectionTransportPeer(source);
            uint binding = peer == null ? 0 : (IsClient ? peer.identityBinding : peer.binding);
            if (peer == null || binding == 0 || currentEnvelopeBinding != binding || frame.Slot != peer.slot)
            { reflectionTransportRejected++; return; }
            if (!IsClient && frame.Kind == ProjectileReflectionTransportWire.Hello)
            {
                if (frame.ClientBinding != peer.binding || frame.HostBinding != peer.scope.binding
                    || frame.ClientGeneration < peer.clientGeneration
                    || (frame.ClientGeneration == peer.clientGeneration && frame.Challenge != peer.challenge))
                { reflectionTransportRejected++; return; }
                if (frame.ClientGeneration != peer.clientGeneration)
                {
                    if (reflectionTransportNextHost >= ulong.MaxValue - 1)
                    { reflectionTransportRejected++; return; }
                    if (peer.delivery != null) peer.delivery.Close();
                    peer.publishedReflections.Clear();
                    peer.leaseQueries.Clear();
                    peer.pendingReflections.Clear();
                    peer.leaseQueryCursor = 0;
                    peer.ready = false;
                    peer.clientGeneration = frame.ClientGeneration;
                    peer.challenge = frame.Challenge;
                    peer.hostGeneration = ++reflectionTransportNextHost;
                    peer.delivery = new ProjectileReflectionMessageDelivery(new ProjectileReflectionDeliveryRoute(
                        peer.scope.session, peer.scope.branch, peer.scope.authority, (ushort)peer.scope.floor,
                        Guid.NewGuid(), new ProjectileReflectionParticipant(0, peer.scope.authority, peer.scope.binding),
                        new ProjectileReflectionParticipant((byte)peer.slot, peer.incarnation, peer.binding)));
                }
                peer.lastOffer = Time.unscaledTime;
                SendReflectionTransportOffer(peer);
                return;
            }
            if (IsClient && frame.Kind == ProjectileReflectionTransportWire.Offer)
            {
                ProjectileReflectionDeliveryRoute route = frame.Route;
                if (frame.ClientGeneration != peer.clientGeneration || frame.Challenge != peer.challenge
                    || frame.HostGeneration < peer.hostGeneration || route.WireSession != peer.scope.session
                    || route.Floor != peer.scope.floor || route.Remote.Slot != peer.scope.slot
                    || route.Remote.ConnectionGeneration != peer.scope.binding
                    || route.Local.ConnectionGeneration != peer.identityBinding
                    || (frame.HostGeneration == peer.hostGeneration
                        && (peer.delivery == null || !peer.delivery.Route.Same(route.Reverse()))))
                { reflectionTransportRejected++; return; }
                if (frame.HostGeneration != peer.hostGeneration)
                {
                    if (peer.delivery != null) peer.delivery.Close();
                    peer.publishedReflections.Clear();
                    peer.leaseQueries.Clear();
                    peer.pendingReflections.Clear();
                    peer.leaseQueryCursor = 0;
                    peer.hostGeneration = frame.HostGeneration;
                    peer.delivery = new ProjectileReflectionMessageDelivery(route.Reverse());
                }
                peer.ready = true;
                SendReflectionTransportPacket(peer, ProjectileReflectionTransportWire.EncodeOffer(
                    ProjectileReflectionTransportWire.Accept, peer.clientGeneration, peer.challenge,
                    peer.hostGeneration, route));
                return;
            }
            if (!IsClient && frame.Kind == ProjectileReflectionTransportWire.Accept)
            {
                if (peer.delivery == null || frame.ClientGeneration != peer.clientGeneration
                    || frame.Challenge != peer.challenge || frame.HostGeneration != peer.hostGeneration
                    || !peer.delivery.Route.Same(frame.Route))
                { reflectionTransportRejected++; return; }
                peer.ready = true;
                return;
            }
            if (frame.Kind != ProjectileReflectionTransportWire.Delivery || !peer.ready || peer.delivery == null)
            { reflectionTransportRejected++; return; }
            ProjectileReflectionMessageDelivery delivery = peer.delivery;
            byte[] ack;
            if (!delivery.Receive(frame.Packet, delivery.Route.Remote, out ack))
            { reflectionTransportRejected++; return; }
            // Storage ACKs are not grants. No native callback runs in this receive path.
            if (ack != null && ReflectionTransportPeerCurrent(peer) && ReferenceEquals(delivery, peer.delivery))
                SendReflectionTransportPacket(peer, ProjectileReflectionTransportWire.WrapDelivery(ack));
        }

        private bool QueueProjectileReflectionMessage(PeerHandle target, ProjectileReflectionMessage message)
        {
            ReflectionTransportPeer peer;
            ulong sequence;
            return reflectionTransportPeers.TryGetValue(target, out peer) && ReflectionTransportPeerCurrent(peer)
                && peer.ready && peer.delivery != null && peer.delivery.TryEnqueue(message, out sequence);
        }

        private bool PeekProjectileReflectionMessage(PeerHandle source, out ReflectionTransportInbound inbound)
        {
            inbound = null;
            ReflectionTransportPeer peer;
            ProjectileReflectionMessage message;
            ulong sequence;
            if (!reflectionTransportPeers.TryGetValue(source, out peer) || !ReflectionTransportPeerCurrent(peer)
                || !peer.ready || peer.delivery == null || !peer.delivery.TryPeek(out sequence, out message)) return false;
            inbound = new ReflectionTransportInbound { owner = peer, channel = peer.delivery,
                message = message, sequence = sequence };
            return true;
        }

        private bool ConsumeProjectileReflectionMessage(ReflectionTransportInbound inbound)
        {
            return inbound != null && ReflectionTransportPeerCurrent(inbound.owner)
                && ReferenceEquals(inbound.channel, inbound.owner.delivery) && inbound.channel.Consume(inbound.sequence);
        }
    }
}
