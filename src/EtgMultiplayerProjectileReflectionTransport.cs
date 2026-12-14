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
            internal Func<byte[], bool> cachedSendCallback;
            internal readonly Dictionary<uint, ulong> publishedReflections = new Dictionary<uint, ulong>();
            internal readonly Queue<ProjectileReflectionLease> grantRetries = new Queue<ProjectileReflectionLease>();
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

        private sealed class ReflectionTransportTickBudget
        {
            internal int consumed, sent;
        }

        private sealed class ReflectionTransportTick
        {
            private readonly EtgMultiplayerPlugin plugin;
            internal readonly List<ReflectionTransportPeer> peers = new List<ReflectionTransportPeer>();
            internal readonly Func<byte[], bool> send;
            internal ReflectionTransportPeer peer;
            internal ProjectileReflectionMessageDelivery channel;
            internal ReflectionTransportTickBudget budget;

            internal ReflectionTransportTick(EtgMultiplayerPlugin plugin)
            {
                this.plugin = plugin;
                send = Send;
            }

            private bool Send(byte[] packet)
            {
                if (budget.sent >= 8) return false;
                budget.sent++;
                return ReferenceEquals(peer.delivery, channel) && plugin.ReflectionTransportPeerCurrent(peer)
                    && plugin.SendReflectionTransportPacket(peer, ProjectileReflectionTransportWire.WrapDelivery(packet))
                    && ReferenceEquals(peer.delivery, channel);
            }
        }

        private readonly Dictionary<PeerHandle, ReflectionTransportPeer> reflectionTransportPeers =
            new Dictionary<PeerHandle, ReflectionTransportPeer>();
        private readonly Stack<ReflectionTransportTick> reflectionTransportTicks = new Stack<ReflectionTransportTick>();
        private readonly List<ReflectionTransportTickBudget> reflectionTransportBudgetPool = new List<ReflectionTransportTickBudget>();
        private ReflectionTransportScope reflectionTransportScope;
        private ulong reflectionTransportNextClient, reflectionTransportNextHost;
        private bool reflectionTransportBusy, reflectionTransportGrantDispatch;
        private Dictionary<PeerHandle, ReflectionTransportTickBudget> reflectionTransportTickBudgets;
        private long reflectionTransportRejected, reflectionTransportRetired;

        partial void ReleaseLeaseChannel(ReflectionTransportPeer peer, ProjectileReflectionMessageDelivery channel);

        private void CloseReflectionTransportPeer(ReflectionTransportPeer peer)
        {
            if (peer == null || peer.closed) return;
            peer.closed = true;
            peer.ready = false;
            ReleaseLeaseChannel(peer, peer.delivery);
            if (peer.delivery != null) peer.delivery.Close();
            peer.publishedReflections.Clear();
            peer.grantRetries.Clear();
            peer.leaseQueries.Clear();
            peer.pendingReflections.Clear();
            ReflectionTransportPeer current;
            if (reflectionTransportPeers.TryGetValue(peer.handle, out current) && ReferenceEquals(peer, current))
                reflectionTransportPeers.Remove(peer.handle);
            reflectionTransportRetired++;
        }

        private void ClearProjectileReflectionTransport()
        {
            if (reflectionTransportPeers.Count != 0)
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
            bool nested = reflectionTransportBusy;
            if (nested && (!IsClient || !reflectionTransportGrantDispatch
                || reflectionTransportTickBudgets == null)) return;
            bool previousGrantDispatch = reflectionTransportGrantDispatch;
            reflectionTransportBusy = true;
            reflectionTransportGrantDispatch = false;
            if (!nested)
            {
                // Reused: this branch runs once per frame, and a fresh table here made
                // the per-frame cost of an idle reflection channel a whole dictionary.
                if (reflectionTransportTickBudgets == null)
                    reflectionTransportTickBudgets = new Dictionary<PeerHandle, ReflectionTransportTickBudget>();
                else reflectionTransportTickBudgets.Clear();
            }
            ReflectionTransportTick tick = reflectionTransportTicks.Count == 0
                ? new ReflectionTransportTick(this) : reflectionTransportTicks.Pop();
            try
            {
                if (nested)
                {
                    if (!ReflectionTransportScopeCurrent(reflectionTransportScope)) return;
                }
                else
                {
                    if (!EnsureProjectileReflectionTransport()) return;
                    foreach (ReflectionTransportPeer peer in reflectionTransportPeers.Values) tick.peers.Add(peer);
                    foreach (ReflectionTransportPeer old in tick.peers)
                        if (!ReflectionTransportPeerCurrent(old)) CloseReflectionTransportPeer(old);
                    tick.peers.Clear();
                    if (IsClient) GetReflectionTransportPeer(manualPeer);
                }
                float now = Time.unscaledTime;
                foreach (ReflectionTransportPeer peer in reflectionTransportPeers.Values) tick.peers.Add(peer);
                foreach (ReflectionTransportPeer peer in tick.peers)
                {
                    if (!ReflectionTransportPeerCurrent(peer)) continue;
                    if (!nested && IsClient && ReflectionTransportDue(now, peer.lastHello,
                        peer.ready ? 1f : ProjectileReflectionDeliveryChannel.RetrySeconds))
                    {
                        peer.lastHello = now;
                        SendReflectionTransportPacket(peer, ProjectileReflectionTransportWire.EncodeHello(
                            (byte)peer.scope.slot, peer.clientGeneration, peer.challenge,
                            peer.scope.binding, peer.identityBinding));
                    }
                    else if (!nested && !IsClient && !peer.ready && peer.delivery != null
                        && ReflectionTransportDue(now, peer.lastOffer, ProjectileReflectionDeliveryChannel.RetrySeconds))
                    {
                        peer.lastOffer = now;
                        SendReflectionTransportOffer(peer);
                    }
                    if (!ReflectionTransportPeerCurrent(peer) || !peer.ready || peer.delivery == null) continue;
                    ProjectileReflectionMessageDelivery channel = peer.delivery;
                    ReflectionTransportTickBudget budget;
                    if (!reflectionTransportTickBudgets.TryGetValue(peer.handle, out budget))
                    {
                        int index = reflectionTransportTickBudgets.Count;
                        if (index == reflectionTransportBudgetPool.Count)
                            reflectionTransportBudgetPool.Add(new ReflectionTransportTickBudget());
                        budget = reflectionTransportBudgetPool[index];
                        budget.consumed = budget.sent = 0;
                        reflectionTransportTickBudgets.Add(peer.handle, budget);
                    }
                    if (!nested) ApplyPendingProjectileReflectionSnapshots(peer);
                    ReflectionTransportInbound inbound;
                    while (budget.consumed < 8 && PeekProjectileReflectionMessage(peer.handle, out inbound))
                    {
                        ProjectileReflectionMessageKind kind = inbound.message.Kind;
                        bool requiresBusinessHandler = kind != ProjectileReflectionMessageKind.Snapshot
                            && kind != ProjectileReflectionMessageKind.LeaseQuery
                            && kind != ProjectileReflectionMessageKind.LeaseReply;
                        // No installed consumer is not an authenticated business refusal.
                        if (requiresBusinessHandler && inboundProjectileReflectionAuthority == null
                            && inboundProjectileReflectionGrant == null) break;
                        bool grant = kind == ProjectileReflectionMessageKind.Grant;
                        // A Grant is terminal. Remove it before its body can drive a nested Tick.
                        if (grant && !ConsumeProjectileReflectionMessage(inbound)) break;
                        budget.consumed++;
                        bool handled;
                        reflectionTransportGrantDispatch = grant;
                        try
                        {
                            handled = kind == ProjectileReflectionMessageKind.Snapshot
                                ? HandleProjectileReflectionSnapshot(peer, inbound.message.Snapshot)
                                : HandleInboundProjectileReflection(peer, inbound.message);
                        }
                        finally { reflectionTransportGrantDispatch = false; }
                        if (!handled)
                        {
                            // A snapshot or a lease query that was refused is left
                            // where it is: the receiver may still want it once its
                            // storage drains. Every authority frame -- request,
                            // release, released, grant, applied, result, lease
                            // reply -- is terminal instead: a refusal is final,
                            // and leaving one at the head of the queue would wedge
                            // the whole peer, because every later tick would peek
                            // the very same frame again while the grant, the result
                            // or the applied report behind it never got its turn.
                            if (kind == ProjectileReflectionMessageKind.Snapshot
                                || kind == ProjectileReflectionMessageKind.LeaseQuery) break;
                        }
                        if (!grant && !ConsumeProjectileReflectionMessage(inbound)) break;
                    }
                    now = Time.unscaledTime;
                    if (!nested)
                    {
                        if (retryProjectileReflectionGrants != null)
                            retryProjectileReflectionGrants(peer);
                        QueueProjectileReflectionLeaseQueries(peer, now);
                        // The native unit owns report retries; nested calls only drain queued work.
                        if (retryProjectileReflectionReports != null)
                            retryProjectileReflectionReports(peer, now);
                        PublishProjectileReflectionSnapshots(channel, peer.publishedReflections);
                    }
                    if (channel.OutboxCount != 0)
                    {
                        tick.peer = peer;
                        tick.channel = channel;
                        tick.budget = budget;
                        channel.Flush(now, tick.send, 8 - budget.sent);
                    }
                }
            }
            finally
            {
                tick.peers.Clear();
                tick.peer = null;
                tick.channel = null;
                tick.budget = null;
                reflectionTransportTicks.Push(tick);
                reflectionTransportGrantDispatch = nested && previousGrantDispatch;
                if (!nested)
                {
                    reflectionTransportBusy = false;
                    reflectionTransportTickBudgets.Clear();
                }
            }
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
                    ReleaseLeaseChannel(peer, peer.delivery);
                    if (peer.delivery != null) peer.delivery.Close();
                    peer.publishedReflections.Clear();
                    peer.grantRetries.Clear();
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
                    ReleaseLeaseChannel(peer, peer.delivery);
                    if (peer.delivery != null) peer.delivery.Close();
                    peer.publishedReflections.Clear();
                    peer.grantRetries.Clear();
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

        private void FlushReflectionTransportBatch(PeerHandle target, int maxAttempts = 4)
        {
            ReflectionTransportPeer peer;
            if (!reflectionTransportPeers.TryGetValue(target, out peer) || !ReflectionTransportPeerCurrent(peer)
                || !peer.ready || peer.delivery == null || peer.delivery.Closed
                || peer.delivery.OutboxCount == 0) return;
            if (peer.cachedSendCallback == null)
            {
                ReflectionTransportPeer captured = peer;
                peer.cachedSendCallback = delegate(byte[] packet) {
                    return SendReflectionTransportPacket(captured, ProjectileReflectionTransportWire.WrapDelivery(packet));
                };
            }
            int limit = maxAttempts < 1 ? 1 : (maxAttempts > 4 ? 4 : maxAttempts);
            peer.delivery.Flush(Time.unscaledTime, peer.cachedSendCallback, limit);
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

        // The authority half of the reflection protocol lives in the native
        // compilation unit, which is the only place that owns the host
        // projection table. It installs its own handlers here, so the routing in
        // this file never has to know about host entries; a transport-only
        // build can install its own arbitration core instead. A handler that
        // does not recognize the message returns false and the message falls
        // through to the lease lookup path.
        private Func<ReflectionTransportPeer, ProjectileReflectionMessage, bool>
            inboundProjectileReflectionAuthority;
        private Func<ReflectionTransportPeer, ProjectileReflectionMessage, bool>
            inboundProjectileReflectionGrant;
        private Action<ReflectionTransportPeer, float> retryProjectileReflectionReports;
        private Action<ReflectionTransportPeer> retryProjectileReflectionGrants;

        private bool HandleInboundProjectileReflection(ReflectionTransportPeer peer,
            ProjectileReflectionMessage message)
        {
            if (message == null) return false;
            if (inboundProjectileReflectionAuthority != null
                && inboundProjectileReflectionAuthority(peer, message)) return true;
            if (inboundProjectileReflectionGrant != null
                && inboundProjectileReflectionGrant(peer, message)) return true;
            return HandleProjectileReflectionLeaseLookup(peer, message);
        }

        // The arbitration core of the host half, kept free of Unity types so it
        // can be exercised by the transport-only compilation unit. The caller
        // supplies the capture of the stopped state, which is what actually
        // takes the simulation away from the projectile before the lease moves.
        internal static bool ArbitrateProjectileReflectionRequest(ProjectileReflectionHandoff authority,
            ProjectileReflectionEndpoint endpoint, ProjectileReflectionRequest request,
            ProjectileReflectionParticipant requester, Func<uint> captureStoppedState, bool callerPending,
            out ProjectileReflectionGrant grant)
        {
            grant = null;
            if (authority == null || endpoint == null || request == null || !request.IsValid
                || captureStoppedState == null || !requester.IsValid) return false;
            if (authority.Phase != ProjectileReflectionPhase.Stable
                || endpoint.ExecutionState == TxnState.Executing) return false;
            // A parent caller is still on the stack, so the projectile's state is
            // not settled and the release capture would read a half-applied
            // object. The request stays refused rather than released.
            if (callerPending) return false;
            TransactionReceiveResult received = authority.Receive(request, requester, Time.unscaledTime, true);
            if (received.Outcome != ReceiveOutcome.AcceptedInOrder
                || received.State == TxnState.Aborted) return false;
            uint stoppedHash;
            if (!endpoint.TryRelease(request, captureStoppedState, out stoppedHash)) return false;
            // The authenticated source of the release is the participant that
            // actually held the simulation -- the host -- never the requester.
            // ConfirmReleased only promotes a release authenticated by the
            // current holder.
            ProjectileReflectionParticipant holder = authority.Holder;
            return authority.ConfirmReleased(request, holder, stoppedHash, out grant) && grant != null;
        }
    }
}
