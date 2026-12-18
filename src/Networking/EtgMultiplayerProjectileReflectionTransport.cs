using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class ReflectionTransportFlow
    {
        internal class ScopeState
        {
            internal object lifetime;
            internal Guid session, participant, branch, authority;
            internal uint epoch, binding;
            internal int floor, slot;
            internal bool client;
        }

        internal class TickBudget
        {
            internal int consumed, sent;
        }

        // The host owns one table and scope per session. Identity lookups, world sends
        // and gameplay callbacks stay on their native side of this boundary.
        internal interface IPort<TPeer> where TPeer : PeerState
        {
            Dictionary<PeerHandle, TPeer> Peers { get; }
            ScopeState Scope { get; set; }
            ulong NextClient { get; set; }
            ulong NextHost { get; set; }

            bool Client { get; }
            PeerHandle ManualPeer { get; }
            uint EnvelopeBinding { get; }
            float Now { get; }
            int Frame { get; }
            bool ScopeCurrent(ScopeState scope);
            ScopeState CaptureScope();
            bool IdentityCurrent(TPeer peer);
            TPeer CapturePeer(PeerHandle handle);

            bool Send(TPeer peer, byte[] packet);
            void Release(TPeer peer, ProjectileReflectionMessageDelivery channel);
            void Retired();
            void Rejected();
            bool HasConsumer { get; }
            void ApplyPending(TPeer peer);
            bool Dispatch(TPeer peer, ProjectileReflectionMessage message);
            void RetryAndPublish(TPeer peer, float now, ProjectileReflectionMessageDelivery channel);
        }

        internal abstract class PeerState
        {
            internal abstract ScopeState Scope { get; }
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
            internal readonly Dictionary<uint, ProjectileReflectionReplicaState> pendingReflections =
                new Dictionary<uint, ProjectileReflectionReplicaState>();
            internal int leaseQueryCursor;
            internal ulong nextLeaseQuery;
            internal float lastLeaseQuery = float.NaN;
            internal abstract void ClearLeaseQueries();
        }

        internal class Inbound<TPeer>
        {
            internal TPeer owner;
            internal ProjectileReflectionMessageDelivery channel;
            internal ProjectileReflectionMessage message;
            internal ulong sequence;
        }

        internal class TickPeers<TPeer>
        {
            internal readonly List<TPeer> peers = new List<TPeer>();
        }

        private static void DropChannel<TPeer>(IPort<TPeer> port, TPeer peer) where TPeer : PeerState
        {
            port.Release(peer, peer.delivery);
            if (peer.delivery != null) peer.delivery.Close();
            peer.publishedReflections.Clear();
            peer.grantRetries.Clear();
            peer.ClearLeaseQueries();
            peer.pendingReflections.Clear();
        }

        internal static void ClosePeer<TPeer>(IPort<TPeer> port, TPeer peer) where TPeer : PeerState
        {
            if (peer == null || peer.closed) return;
            peer.closed = true;
            peer.ready = false;
            DropChannel(port, peer);
            TPeer current;
            if (port.Peers.TryGetValue(peer.handle, out current) && ReferenceEquals(peer, current))
                port.Peers.Remove(peer.handle);
            port.Retired();
        }

        internal static void Clear<TPeer>(IPort<TPeer> port) where TPeer : PeerState
        {
            if (port.Peers.Count != 0)
                foreach (TPeer peer in new List<TPeer>(port.Peers.Values)) ClosePeer(port, peer);
            port.Scope = null;
            // Handshake generations never rewind when a floor/recovery scope is retired.
        }

        internal static bool EnsureScope<TPeer>(IPort<TPeer> port) where TPeer : PeerState
        {
            if (port.ScopeCurrent(port.Scope)) return true;
            Clear(port);
            ScopeState scope = port.CaptureScope();
            if (!port.ScopeCurrent(scope)) return false;
            port.Scope = scope;
            return true;
        }

        internal static bool Current<TPeer>(IPort<TPeer> port, TPeer peer) where TPeer : PeerState
        {
            return peer != null && !peer.closed && ReferenceEquals(peer.Scope, port.Scope)
                && port.ScopeCurrent(peer.Scope) && port.IdentityCurrent(peer);
        }

        internal static TPeer GetPeer<TPeer>(IPort<TPeer> port, PeerHandle handle) where TPeer : PeerState
        {
            TPeer peer;
            if (port.Peers.TryGetValue(handle, out peer))
            {
                if (Current(port, peer)) return peer;
                ClosePeer(port, peer);
            }
            peer = port.CapturePeer(handle);
            if (!Current(port, peer)) return null;
            if (port.Client)
            {
                if (port.NextClient >= ulong.MaxValue - 1) return null;
                peer.clientGeneration = ++port.NextClient;
                peer.challenge = Guid.NewGuid();
            }
            port.Peers.Add(handle, peer);
            return peer;
        }

        internal static bool Due(float now, float last, float interval)
        {
            return float.IsNaN(last) || now < last || now - last >= interval;
        }

        internal static void SendOffer<TPeer>(IPort<TPeer> port, TPeer peer) where TPeer : PeerState
        {
            if (peer.delivery == null) return;
            port.Send(peer, ProjectileReflectionTransportWire.EncodeOffer(
                ProjectileReflectionTransportWire.Offer, peer.clientGeneration, peer.challenge,
                peer.hostGeneration, peer.delivery.Route));
        }

        internal static void Tick<TPeer, TTick, TBudget>(IPort<TPeer> port,
            ref bool busy, ref bool grantDispatch, Stack<TTick> ticks, List<TBudget> pool,
            ref Dictionary<PeerHandle, TBudget> budgets)
            where TPeer : PeerState where TTick : TickPeers<TPeer>, new() where TBudget : TickBudget, new()
        {
            bool nested = busy;
            if (nested && (!port.Client || !grantDispatch
                || budgets == null)) return;
            bool previousGrantDispatch = grantDispatch;
            busy = true;
            grantDispatch = false;
            if (!nested)
            {
                // Reused: this branch runs once per frame, and a fresh table here made
                // the per-frame cost of an idle reflection channel a whole dictionary.
                if (budgets == null)
                    budgets = new Dictionary<PeerHandle, TBudget>();
                else budgets.Clear();
            }
            TTick tick = ticks.Count == 0
                ? new TTick() : ticks.Pop();
            try
            {
                if (nested)
                {
                    if (!port.ScopeCurrent(port.Scope)) return;
                }
                else
                {
                    if (!EnsureScope(port)) return;
                    foreach (TPeer peer in port.Peers.Values) tick.peers.Add(peer);
                    foreach (TPeer old in tick.peers)
                        if (!Current(port, old)) ClosePeer(port, old);
                    tick.peers.Clear();
                    if (port.Client) GetPeer(port, port.ManualPeer);
                }
                float now = port.Now;
                foreach (TPeer peer in port.Peers.Values) tick.peers.Add(peer);
                foreach (TPeer peer in tick.peers)
                {
                    if (!Current(port, peer)) continue;
                    if (!nested && port.Client && Due(now, peer.lastHello,
                        peer.ready ? 1f : ProjectileReflectionDeliveryChannel.RetrySeconds))
                    {
                        peer.lastHello = now;
                        port.Send(peer, ProjectileReflectionTransportWire.EncodeHello(
                            (byte)peer.Scope.slot, peer.clientGeneration, peer.challenge,
                            peer.Scope.binding, peer.identityBinding));
                    }
                    else if (!nested && !port.Client && !peer.ready && peer.delivery != null
                        && Due(now, peer.lastOffer, ProjectileReflectionDeliveryChannel.RetrySeconds))
                    {
                        peer.lastOffer = now;
                        SendOffer(port, peer);
                    }
                    if (!Current(port, peer) || !peer.ready || peer.delivery == null) continue;
                    ProjectileReflectionMessageDelivery channel = peer.delivery;
                    TBudget budget;
                    if (!budgets.TryGetValue(peer.handle, out budget))
                    {
                        int index = budgets.Count;
                        if (index == pool.Count)
                            pool.Add(new TBudget());
                        budget = pool[index];
                        budget.consumed = budget.sent = 0;
                        budgets.Add(peer.handle, budget);
                    }
                    if (!nested) port.ApplyPending(peer);
                    Inbound<TPeer> inbound;
                    while (budget.consumed < 8 && Peek(port, peer.handle, out inbound))
                    {
                        ProjectileReflectionMessageKind kind = inbound.message.Kind;
                        bool requiresBusinessHandler = kind != ProjectileReflectionMessageKind.Snapshot
                            && kind != ProjectileReflectionMessageKind.LeaseQuery
                            && kind != ProjectileReflectionMessageKind.LeaseReply;
                        // No installed consumer is not an authenticated business refusal.
                        if (requiresBusinessHandler && !port.HasConsumer) break;
                        bool grant = kind == ProjectileReflectionMessageKind.Grant;
                        // A Grant is terminal. Remove it before its body can drive a nested Tick.
                        if (grant && !Consume(port, inbound)) break;
                        budget.consumed++;
                        bool handled;
                        grantDispatch = grant;
                        try
                        {
                            handled = port.Dispatch(peer, inbound.message);
                        }
                        finally { grantDispatch = false; }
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
                        if (!grant && !Consume(port, inbound)) break;
                    }
                    now = port.Now;
                    if (!nested) port.RetryAndPublish(peer, now, channel);
                    if (channel.OutboxCount != 0 && ReferenceEquals(peer.delivery, channel))
                        budget.sent += Flush(port, peer.handle, 8 - budget.sent);
                }
            }
            finally
            {
                tick.peers.Clear();
                ticks.Push(tick);
                grantDispatch = nested && previousGrantDispatch;
                if (!nested)
                {
                    busy = false;
                    budgets.Clear();
                }
            }
        }

        internal static void Receive<TPeer>(IPort<TPeer> port, byte[] packet, PeerHandle source) where TPeer : PeerState
        {
            ProjectileReflectionTransportWire.Frame frame;
            if (!ProjectileReflectionTransportWire.TryRead(packet, out frame)
                || !EnsureScope(port)) { port.Rejected(); return; }
            TPeer peer = GetPeer(port, source);
            uint binding = peer == null ? 0 : (port.Client ? peer.identityBinding : peer.binding);
            if (peer == null || binding == 0 || port.EnvelopeBinding != binding || frame.Slot != peer.slot)
            { port.Rejected(); return; }
            if (!port.Client && frame.Kind == ProjectileReflectionTransportWire.Hello)
            {
                if (frame.ClientBinding != peer.binding || frame.HostBinding != peer.Scope.binding
                    || frame.ClientGeneration < peer.clientGeneration
                    || (frame.ClientGeneration == peer.clientGeneration && frame.Challenge != peer.challenge))
                { port.Rejected(); return; }
                if (frame.ClientGeneration != peer.clientGeneration)
                {
                    if (port.NextHost >= ulong.MaxValue - 1)
                    { port.Rejected(); return; }
                    DropChannel(port, peer);
                    peer.leaseQueryCursor = 0;
                    peer.ready = false;
                    peer.clientGeneration = frame.ClientGeneration;
                    peer.challenge = frame.Challenge;
                    peer.hostGeneration = ++port.NextHost;
                    peer.delivery = new ProjectileReflectionMessageDelivery(new ProjectileReflectionDeliveryRoute(
                        peer.Scope.session, peer.Scope.branch, peer.Scope.authority, (ushort)peer.Scope.floor,
                        Guid.NewGuid(), new ProjectileReflectionParticipant(0, peer.Scope.authority, peer.Scope.binding),
                        new ProjectileReflectionParticipant((byte)peer.slot, peer.incarnation, peer.binding)));
                }
                peer.lastOffer = port.Now;
                SendOffer(port, peer);
                return;
            }
            if (port.Client && frame.Kind == ProjectileReflectionTransportWire.Offer)
            {
                ProjectileReflectionDeliveryRoute route = frame.Route;
                if (frame.ClientGeneration != peer.clientGeneration || frame.Challenge != peer.challenge
                    || frame.HostGeneration < peer.hostGeneration || route.WireSession != peer.Scope.session
                    || route.Floor != peer.Scope.floor || route.Remote.Slot != peer.Scope.slot
                    || route.Remote.ConnectionGeneration != peer.Scope.binding
                    || route.Local.ConnectionGeneration != peer.identityBinding
                    || (frame.HostGeneration == peer.hostGeneration
                        && (peer.delivery == null || !peer.delivery.Route.Same(route.Reverse()))))
                { port.Rejected(); return; }
                if (frame.HostGeneration != peer.hostGeneration)
                {
                    DropChannel(port, peer);
                    peer.leaseQueryCursor = 0;
                    peer.hostGeneration = frame.HostGeneration;
                    peer.delivery = new ProjectileReflectionMessageDelivery(route.Reverse());
                }
                peer.ready = true;
                port.Send(peer, ProjectileReflectionTransportWire.EncodeOffer(
                    ProjectileReflectionTransportWire.Accept, peer.clientGeneration, peer.challenge,
                    peer.hostGeneration, route));
                return;
            }
            if (!port.Client && frame.Kind == ProjectileReflectionTransportWire.Accept)
            {
                if (peer.delivery == null || frame.ClientGeneration != peer.clientGeneration
                    || frame.Challenge != peer.challenge || frame.HostGeneration != peer.hostGeneration
                    || !peer.delivery.Route.Same(frame.Route))
                { port.Rejected(); return; }
                peer.ready = true;
                return;
            }
            if (frame.Kind != ProjectileReflectionTransportWire.Delivery || !peer.ready || peer.delivery == null)
            { port.Rejected(); return; }
            ProjectileReflectionMessageDelivery delivery = peer.delivery;
            byte[] ack;
            if (!delivery.Receive(frame.Packet, delivery.Route.Remote, out ack))
            { port.Rejected(); return; }
            // Storage ACKs are not grants. No native callback runs in this receive path.
            if (ack != null && Current(port, peer) && ReferenceEquals(delivery, peer.delivery))
                port.Send(peer, ProjectileReflectionTransportWire.WrapDelivery(ack));
        }

        internal static bool Queue<TPeer>(IPort<TPeer> port, PeerHandle target, ProjectileReflectionMessage message)
            where TPeer : PeerState
        {
            TPeer peer;
            ulong sequence;
            return port.Peers.TryGetValue(target, out peer) && Current(port, peer)
                && peer.ready && peer.delivery != null && peer.delivery.TryEnqueue(message, out sequence);
        }

        internal static int Flush<TPeer>(IPort<TPeer> port, PeerHandle target, int maxAttempts) where TPeer : PeerState
        {
            TPeer peer;
            if (maxAttempts <= 0 || !port.Peers.TryGetValue(target, out peer)
                || !Current(port, peer) || !peer.ready || peer.delivery == null
                || peer.delivery.Closed || peer.delivery.OutboxCount == 0) return 0;
            if (peer.cachedSendCallback == null) peer.cachedSendCallback = CreateSender(port, peer);
            // A render frame can contain immediate sends and multiple nested or
            // root ticks. Charge attempts, including WouldBlock, before dispatch.
            var sender = (ProjectileReflectionDeliveryChannel.FrameSender)peer.cachedSendCallback.Target;
            int frame = port.Frame;
            if (sender.Frame != frame)
            {
                sender.Frame = frame;
                sender.Attempts = 0;
            }
            int before = sender.Attempts;
            peer.delivery.Flush(port.Now, peer.cachedSendCallback, Math.Min(maxAttempts, 8 - before));
            return sender.Attempts - before;
        }

        // Construct the closure only when binding the peer's cached sender, never on a warm flush.
        private static Func<byte[], bool> CreateSender<TPeer>(IPort<TPeer> port, TPeer peer) where TPeer : PeerState
        {
            return new ProjectileReflectionDeliveryChannel.FrameSender {
                Wrap = ProjectileReflectionTransportWire.WrapDelivery,
                Send = delegate(byte[] packet) {
                    ProjectileReflectionMessageDelivery channel = peer.delivery;
                    return port.Send(peer, packet) && ReferenceEquals(peer.delivery, channel);
                }
            }.Dispatch;
        }

        internal static bool Peek<TPeer, TInbound>(IPort<TPeer> port, PeerHandle source, out TInbound inbound)
            where TPeer : PeerState where TInbound : Inbound<TPeer>, new()
        {
            inbound = null;
            TPeer peer;
            ProjectileReflectionMessage message;
            ulong sequence;
            if (!port.Peers.TryGetValue(source, out peer) || !Current(port, peer)
                || !peer.ready || peer.delivery == null || !peer.delivery.TryPeek(out sequence, out message)) return false;
            inbound = new TInbound { owner = peer, channel = peer.delivery,
                message = message, sequence = sequence };
            return true;
        }

        internal static bool Consume<TPeer>(IPort<TPeer> port, Inbound<TPeer> inbound) where TPeer : PeerState
        {
            return inbound != null && Current(port, inbound.owner)
                && ReferenceEquals(inbound.channel, inbound.owner.delivery) && inbound.channel.Consume(inbound.sequence);
        }

        // The arbitration core of the host half, kept free of Unity types so it
        // can be exercised by the transport-only compilation unit. The caller
        // supplies the capture of the stopped state, which is what actually
        // takes the simulation away from the projectile before the lease moves.
        internal static bool Arbitrate(Func<float> clock, ProjectileReflectionHandoff authority,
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
            TransactionReceiveResult received = authority.Receive(request, requester, clock(), true);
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
