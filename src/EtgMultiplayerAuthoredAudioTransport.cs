using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int AuthoredAudioPeerLimit = 3, AuthoredAudioLeaseLimit = 2048;
        private sealed class AuthoredAudioPeerDelivery
        {
            internal Peer connection;
            internal AuthoredAudioDeliverySender sender;
            internal readonly Dictionary<ulong, AuthoredAudioTrackedEmitter> emitters
                = new Dictionary<ulong, AuthoredAudioTrackedEmitter>();
            internal readonly Queue<ulong> lifecycle = new Queue<ulong>();
        }
        private sealed class AuthoredAudioTrackedEmitter
        {
            internal AuthoredAudioDeliveryWire.Frame frame;
            internal AuthoredAudioEnemyOwner owner;
            internal AuthoredAudioEmitterOwner emitter;
        }
        private struct AuthoredAudioEmitterKey : IEquatable<AuthoredAudioEmitterKey>
        {
            internal object owner, emitter;
            public bool Equals(AuthoredAudioEmitterKey other)
            { return object.ReferenceEquals(owner, other.owner) && object.ReferenceEquals(emitter, other.emitter); }
            public override bool Equals(object other)
            { return other is AuthoredAudioEmitterKey && Equals((AuthoredAudioEmitterKey)other); }
            public override int GetHashCode()
            { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(owner)
                ^ System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(emitter); }
        }
        private sealed class AuthoredAudioLeaseIdentity
        {
            internal ulong id;
            internal AuthoredAudioEnemyOwner owner;
            internal AuthoredAudioEmitterOwner emitter;
        }
        private readonly Dictionary<PeerHandle, AuthoredAudioPeerDelivery> authoredAudioPeers
            = new Dictionary<PeerHandle, AuthoredAudioPeerDelivery>();
        private readonly Dictionary<object, AuthoredAudioLeaseIdentity> authoredAudioOwnerIds
            = new Dictionary<object, AuthoredAudioLeaseIdentity>();
        private readonly Dictionary<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity> authoredAudioEmitterIds
            = new Dictionary<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity>();
        private readonly AuthoredAudioDeliveryInbox authoredAudioInbox = new AuthoredAudioDeliveryInbox();
        private ulong authoredAudioNextStream, authoredAudioNextLease;
        private bool authoredAudioDeliveryScopeSet, authoredAudioDeliveryClient, authoredAudioDeliveryNeedsBaseline;
        private bool authoredAudioHostDeliveryBusy;
        private Guid authoredAudioDeliveryWire;
        private uint authoredAudioDeliveryEpoch;
        private int authoredAudioDeliveryFloor;
        private PeerHandle authoredAudioDeliveryHost;
        private object authoredAudioDeliveryCaptureLease;
        private object authoredAudioDeliveryLease = new object();

        private void ClearAuthoredAudioTransport()
        {
            authoredAudioPeers.Clear(); authoredAudioOwnerIds.Clear(); authoredAudioEmitterIds.Clear();
            authoredAudioInbox.Clear();
            authoredAudioDeliveryScopeSet = false;
            authoredAudioDeliveryLease = new object();
            authoredAudioDeliveryCaptureLease = null;
            authoredAudioDeliveryNeedsBaseline = true;
            ClearAuthoredAudioPlayback();
        }
        private bool EnsureAuthoredAudioDeliveryScope()
        {
            int floor = IsClient ? myFloor : hostFloorCounter;
            if (!object.ReferenceEquals(Instance, this) || !sessionStarted || (!IsClient && !hosting)
                || sessionEpoch == 0 || floor <= 0 || wireSessionId == Guid.Empty)
            { ClearAuthoredAudioTransport(); return false; }
            if (!IsClient && CaptureAuthoredAudioOrigin().plugin == null)
            { ClearAuthoredAudioTransport(); return false; }
            if (authoredAudioDeliveryScopeSet && (authoredAudioDeliveryClient != IsClient
                || authoredAudioDeliveryWire != wireSessionId || authoredAudioDeliveryEpoch != sessionEpoch
                || authoredAudioDeliveryFloor != floor || (IsClient && !authoredAudioDeliveryHost.Equals(manualPeer))
                || (!IsClient && !object.ReferenceEquals(authoredAudioDeliveryCaptureLease, authoredAudioCaptureLease))))
                ClearAuthoredAudioTransport();
            authoredAudioDeliveryScopeSet = true;
            authoredAudioDeliveryClient = IsClient;
            authoredAudioDeliveryWire = wireSessionId;
            authoredAudioDeliveryEpoch = sessionEpoch;
            authoredAudioDeliveryFloor = floor;
            authoredAudioDeliveryHost = manualPeer;
            authoredAudioDeliveryCaptureLease = authoredAudioCaptureLease;
            return true;
        }
        private void TickAuthoredAudioTransport()
        {
            bool ready = EnsureAuthoredAudioDeliveryScope();
            DrainAuthoredAudioPlaybackCleanup();
            if (!ready) return;
            if (IsClient) { TickAuthoredAudioPlayback(); return; }
            if (authoredAudioHostDeliveryBusy) return;
            authoredAudioHostDeliveryBusy = true;
            try { TickAuthoredAudioHostDelivery(); }
            finally { authoredAudioHostDeliveryBusy = false; }
        }
        private void TickAuthoredAudioHostDelivery()
        {
            object scope = authoredAudioDeliveryLease;
            List<PeerHandle> expired = new List<PeerHandle>();
            foreach (KeyValuePair<PeerHandle, AuthoredAudioPeerDelivery> pair in authoredAudioPeers)
            {
                Peer current;
                if (!peers.TryGetValue(pair.Key, out current) || !object.ReferenceEquals(current, pair.Value.connection)
                    || current.assignedSlot <= 0 || current.assignedSlot > AuthoredAudioPeerLimit || current.lastRx > PeerTimeout)
                    expired.Add(pair.Key);
            }
            foreach (PeerHandle key in expired)
            { authoredAudioPeers.Remove(key); authoredAudioDeliveryNeedsBaseline = true; }
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                if (pair.Value.assignedSlot <= 0 || pair.Value.assignedSlot > AuthoredAudioPeerLimit
                    || pair.Value.lastRx > PeerTimeout || authoredAudioPeers.ContainsKey(pair.Key)) continue;
                if (authoredAudioPeers.Count >= AuthoredAudioPeerLimit || authoredAudioNextStream == ulong.MaxValue)
                { authoredAudioDeliveryNeedsBaseline = true; continue; }
                authoredAudioPeers.Add(pair.Key, new AuthoredAudioPeerDelivery { connection = pair.Value,
                    sender = new AuthoredAudioDeliverySender(++authoredAudioNextStream, ProtocolRevision) });
                authoredAudioDeliveryNeedsBaseline = true;
            }
            PruneAuthoredAudioLeaseIdentities();
            authoredAudioDeliveryNeedsBaseline |= authoredAudioJournal.NeedsBaseline;
            foreach (AuthoredAudioPeerDelivery peer in authoredAudioPeers.Values)
                TickAuthoredAudioEmitterLifecycle(peer);
            // Native callbacks can reenter the update loop while an earlier invocation is reserved.
            if (authoredAudioPostsInFlight == 0)
                for (int i = 0; i < 32; i++)
                {
                    ulong sequence;
                    AuthoredAudioObservation observation;
                    if (!authoredAudioJournal.TryPeek(out sequence, out observation)) break;
                    if (!AuthoredAudioEnemyOwnerCurrent(observation.owner, observation.source, observation.site)
                        || !AuthoredAudioEmitterOwnerCurrent(observation.emitterOwner, observation.emitter)
                        || authoredAudioPeers.Count == 0)
                    {
                        authoredAudioDeliveryNeedsBaseline = true;
                        authoredAudioJournal.Acknowledge(sequence);
                        continue;
                    }
                    bool room = true;
                    foreach (AuthoredAudioPeerDelivery peer in authoredAudioPeers.Values)
                        if (!peer.sender.CanEnqueue) room = false;
                    if (!room) break;
                    AuthoredAudioDeliveryWire.Frame frame;
                    if (!TryMakeAuthoredAudioDelivery(observation, out frame))
                    {
                        authoredAudioDeliveryNeedsBaseline = true;
                        authoredAudioJournal.Acknowledge(sequence);
                        continue;
                    }
                    foreach (AuthoredAudioPeerDelivery peer in authoredAudioPeers.Values)
                        if (!peer.emitters.ContainsKey(frame.EmitterLease)
                            && peer.emitters.Count >= AuthoredAudioPlaybackEmitterLimit) room = false;
                    if (!room) break;
                    // Prepare every peer's immutable bytes before committing any handoff.
                    List<byte[]> packets = new List<byte[]>();
                    List<AuthoredAudioPeerDelivery> destinations = new List<AuthoredAudioPeerDelivery>();
                    foreach (AuthoredAudioPeerDelivery peer in authoredAudioPeers.Values)
                    {
                        frame.Stream = peer.sender.Stream; frame.Sequence = peer.sender.NextSequence;
                        packets.Add(AuthoredAudioDeliveryWire.Encode(frame, ProtocolRevision));
                        destinations.Add(peer);
                    }
                    for (int p = 0; p < destinations.Count; p++)
                    {
                        AuthoredAudioPeerDelivery peer = destinations[p];
                        if (!peer.sender.Enqueue(packets[p]))
                            throw new InvalidOperationException("Authored audio atomic handoff invariant");
                        if (!peer.emitters.ContainsKey(frame.EmitterLease)) peer.lifecycle.Enqueue(frame.EmitterLease);
                        peer.emitters[frame.EmitterLease] = new AuthoredAudioTrackedEmitter {
                            frame = frame, owner = observation.owner, emitter = observation.emitterOwner };
                    }
                    authoredAudioJournal.Acknowledge(sequence);
                }
            float now = Time.realtimeSinceStartup;
            foreach (AuthoredAudioPeerDelivery peer in new List<AuthoredAudioPeerDelivery>(authoredAudioPeers.Values))
                for (int i = 0; i < 8; i++)
                {
                    ulong sequence; byte[] packet;
                    if (!peer.sender.TrySend(now, out sequence, out packet)) break;
                    SendResult result = TrySendWorldPacketToPeer(packet, peer.connection.handle);
                    if (!EnsureAuthoredAudioDeliveryScope() || IsClient
                        || !object.ReferenceEquals(scope, authoredAudioDeliveryLease)) return;
                    Peer current;
                    if (!peers.TryGetValue(peer.connection.handle, out current)
                        || !object.ReferenceEquals(current, peer.connection)) break;
                    peer.sender.Sent(sequence, now, result == SendResult.Sent);
                }
        }
        private void TickAuthoredAudioEmitterLifecycle(AuthoredAudioPeerDelivery peer)
        {
            int budget = Math.Min(32, peer.lifecycle.Count);
            for (int i = 0; i < budget; i++)
            {
                if (!peer.sender.CanEnqueue) break;
                ulong id = peer.lifecycle.Dequeue();
                AuthoredAudioTrackedEmitter tracked = peer.emitters[id];
                AuthoredAudioDeliveryWire.Frame frame = tracked.frame;
                bool ended = !AuthoredAudioEnemyOwnerCurrent(tracked.owner, tracked.owner.actor, 3)
                    || !AuthoredAudioEmitterOwnerCurrent(tracked.emitter, tracked.emitter.emitter);
                bool changed = ended;
                if (!ended)
                {
                    // Newer sampled positions must not overtake reserved or undelivered events.
                    if (authoredAudioPostsInFlight != 0 || authoredAudioJournal.Count != 0)
                    { peer.lifecycle.Enqueue(id); continue; }
                    try
                    {
                        Vector3 position = tracked.emitter.emitter.transform.position;
                        if (!AuthoredAudioDeliveryWire.Finite(position.x) || !AuthoredAudioDeliveryWire.Finite(position.y)
                            || !AuthoredAudioDeliveryWire.Finite(position.z))
                        { authoredAudioDeliveryNeedsBaseline = true; peer.lifecycle.Enqueue(id); continue; }
                        changed = frame.X != position.x || frame.Y != position.y || frame.Z != position.z;
                        frame.X = position.x; frame.Y = position.y; frame.Z = position.z;
                    }
                    catch
                    { authoredAudioDeliveryNeedsBaseline = true; peer.lifecycle.Enqueue(id); continue; }
                }
                if (changed)
                {
                    // Metadata identifies the last captured event; no event is reposted by these frames.
                    frame.Kind = ended ? AuthoredAudioDeliveryWire.End : AuthoredAudioDeliveryWire.Position;
                    frame.Stream = peer.sender.Stream; frame.Sequence = peer.sender.NextSequence;
                    if (!peer.sender.Enqueue(AuthoredAudioDeliveryWire.Encode(frame, ProtocolRevision)))
                        throw new InvalidOperationException("Authored audio lifecycle handoff invariant");
                    tracked.frame = frame;
                }
                if (ended) peer.emitters.Remove(id);
                else peer.lifecycle.Enqueue(id);
            }
        }
        private bool TryMakeAuthoredAudioDelivery(AuthoredAudioObservation observation, out AuthoredAudioDeliveryWire.Frame frame)
        {
            frame = new AuthoredAudioDeliveryWire.Frame { Kind = AuthoredAudioDeliveryWire.Event,
                CaptureSequence = observation.sequence, OwnerId = (ushort)observation.owner.id, Site = observation.site,
                CreatedMs = observation.createdMs, Guid = observation.owner.guid, Name = observation.eventName,
                X = observation.x, Y = observation.y, Z = observation.z };
            if (!observation.positionKnown) return false;
            AuthoredAudioLeaseIdentity owner, emitter;
            if (!authoredAudioOwnerIds.TryGetValue(observation.owner.lease, out owner))
            {
                if (authoredAudioOwnerIds.Count >= AuthoredAudioLeaseLimit || authoredAudioNextLease == ulong.MaxValue) return false;
                owner = new AuthoredAudioLeaseIdentity { id = ++authoredAudioNextLease, owner = observation.owner };
                authoredAudioOwnerIds.Add(observation.owner.lease, owner);
            }
            AuthoredAudioEmitterKey emitterKey = new AuthoredAudioEmitterKey {
                owner = observation.owner.lease, emitter = observation.emitterOwner.lease };
            if (!authoredAudioEmitterIds.TryGetValue(emitterKey, out emitter))
            {
                if (authoredAudioEmitterIds.Count >= AuthoredAudioLeaseLimit || authoredAudioNextLease == ulong.MaxValue) return false;
                emitter = new AuthoredAudioLeaseIdentity { id = ++authoredAudioNextLease,
                    owner = observation.owner, emitter = observation.emitterOwner };
                authoredAudioEmitterIds.Add(emitterKey, emitter);
            }
            frame.OwnerLease = owner.id; frame.EmitterLease = emitter.id;
            return AuthoredAudioDeliveryWire.ValidEvent(frame);
        }
        private void PruneAuthoredAudioLeaseIdentities()
        {
            List<object> expired = new List<object>();
            foreach (KeyValuePair<object, AuthoredAudioLeaseIdentity> pair in authoredAudioOwnerIds)
            {
                AuthoredAudioEnemyOwner owner = pair.Value.owner;
                EnemyState current;
                if (owner.actor == null || owner.actor.CompanionOwner != null || owner.floor != hostFloorCounter
                    || !enemyStates.TryGetValue(owner.id, out current) || !object.ReferenceEquals(current, owner.state)
                    || !object.ReferenceEquals(current.actor, owner.actor) || !object.ReferenceEquals(current.authoredAudioLease, pair.Key))
                    expired.Add(pair.Key);
            }
            foreach (object key in expired) authoredAudioOwnerIds.Remove(key);
            List<AuthoredAudioEmitterKey> expiredEmitters = new List<AuthoredAudioEmitterKey>();
            foreach (KeyValuePair<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity> pair in authoredAudioEmitterIds)
                if (!AuthoredAudioEnemyOwnerCurrent(pair.Value.owner, pair.Value.owner.actor, 3)
                    || !AuthoredAudioEmitterOwnerCurrent(pair.Value.emitter, pair.Value.emitter.emitter))
                    expiredEmitters.Add(pair.Key);
            foreach (AuthoredAudioEmitterKey key in expiredEmitters) authoredAudioEmitterIds.Remove(key);
        }
        private void HandleAuthoredAudioDelivery(byte[] packet)
        {
            if (!IsClient || !EnsureAuthoredAudioDeliveryScope()) return;
            byte[] ack;
            ulong oldStream = authoredAudioInbox.Stream;
            object scope = authoredAudioDeliveryLease;
            if (authoredAudioInbox.Receive(packet, ProtocolRevision, out ack))
            {
                ulong acceptedStream = authoredAudioInbox.Stream;
                if (oldStream != authoredAudioInbox.Stream) ClearAuthoredAudioPlayback();
                if (EnsureAuthoredAudioDeliveryScope() && IsClient
                    && object.ReferenceEquals(scope, authoredAudioDeliveryLease)
                    && acceptedStream == authoredAudioInbox.Stream)
                    TrySendWorldPacketToPeer(ack, manualPeer);
            }
            authoredAudioDeliveryNeedsBaseline |= authoredAudioInbox.NeedsBaseline;
        }
        private void HandleAuthoredAudioDeliveryAck(byte[] packet, Peer connection)
        {
            if (IsClient || connection == null || !EnsureAuthoredAudioDeliveryScope()) return;
            AuthoredAudioDeliveryWire.Frame frame;
            AuthoredAudioPeerDelivery peer;
            Peer current;
            if (!peers.TryGetValue(connection.handle, out current) || !object.ReferenceEquals(current, connection)
                || !authoredAudioPeers.TryGetValue(connection.handle, out peer)
                || !object.ReferenceEquals(peer.connection, connection)
                || !AuthoredAudioDeliveryWire.TryRead(packet, ProtocolRevision, out frame)
                || frame.Kind != AuthoredAudioDeliveryWire.Ack) return;
            peer.sender.Acknowledge(frame.Stream, frame.Sequence);
        }
    }
}
