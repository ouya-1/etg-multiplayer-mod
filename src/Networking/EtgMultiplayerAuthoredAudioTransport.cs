using System;
using System.Collections.Generic;
using UnityEngine;
using TransportPort = EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioTransportPort;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using AuthoredAudioObservation = EtgMultiplayer.EtgMultiplayerPlugin.TransportObservation;
using AuthoredAudioEnemyOwner = EtgMultiplayer.EtgMultiplayerPlugin.TransportObservation.OwnerView;
using AuthoredAudioPositionTracker = EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioPositionTracker;
using AuthoredAudioPeerDelivery = EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioPeerDelivery;
using AuthoredAudioTrackedEmitter = EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioTrackedEmitter;
using AuthoredAudioEmitterKey = EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioEmitterKey;
using AuthoredAudioLeaseIdentity = EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioLeaseIdentity;
using AuthoredAudioRelayKey = EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioRelayKey;
using AuthoredAudioRelayIdentity = EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioRelayIdentity;
using AuthoredAudioUplinkEndpoint = EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioUplinkEndpoint;
using AuthoredAudioUplinkTracked = EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioUplinkTracked;

namespace EtgMultiplayer
{
    internal sealed class AuthoredAudioTransport
    {
        internal void ClearAuthoredAudioTransport(TransportPort port)
        {
            port.authoredAudioPeers.Clear(); port.authoredAudioOwnerIds.Clear(); port.authoredAudioEmitterIds.Clear();
            port.authoredAudioGunOwnerIds.Clear(); port.authoredAudioGunEmitterIds.Clear();
            port.authoredAudioTransportState.authoredAudioLeasePruneAt = 0f;
            ClearAuthoredAudioUplinks(port);
            ClearAuthoredAudioUplinkSend(port);
            port.authoredAudioInbox.Clear();
            port.authoredAudioTransportState.authoredAudioDeliveryScopeSet = false;
            port.authoredAudioDeliveryLease = new object();
            port.authoredAudioDeliveryCaptureLease = null;
            port.authoredAudioBaselineDebt.RequireBaseline();
            port.ClearAuthoredAudioPlayback();
        }
        internal bool EnsureAuthoredAudioDeliveryScope(TransportPort port)
        {
            port.authoredAudioInbox.Site7=port.authoredAudioTransportState.site7;
            int floor = port.IsClient ? port.myFloor : port.hostFloorCounter;
            if (!port.IsCurrent || !port.sessionStarted || (!port.IsClient && !port.hosting)
                || port.sessionEpoch == 0 || floor <= 0 || port.wireSessionId == Guid.Empty
                || (!port.IsClient && !port.HasCaptureOrigin()))
            {
                if (port.authoredAudioTransportState.authoredAudioDeliveryScopeSet || port.authoredAudioTransportState.authoredAudioUplinkScopeSet) ClearAuthoredAudioTransport(port);
                else
                {
                    port.authoredAudioBaselineDebt.RequireBaseline();
                    port.DrainAuthoredAudioPlaybackCleanup();
                }
                return false;
            }
            if (port.authoredAudioTransportState.authoredAudioDeliveryScopeSet && (port.authoredAudioTransportState.authoredAudioDeliveryClient != port.IsClient
                || port.authoredAudioDeliveryWire != port.wireSessionId || port.authoredAudioDeliveryEpoch != port.sessionEpoch
                || port.authoredAudioTransportState.authoredAudioDeliveryFloor != floor || (port.IsClient && !port.authoredAudioTransportState.authoredAudioDeliveryHost.Equals(port.manualPeer))
                || (!port.IsClient && !object.ReferenceEquals(port.authoredAudioDeliveryCaptureLease, port.authoredAudioCaptureLease))))
                ClearAuthoredAudioTransport(port);
            port.authoredAudioTransportState.authoredAudioDeliveryScopeSet = true;
            port.authoredAudioTransportState.authoredAudioDeliveryClient = port.IsClient;
            port.authoredAudioDeliveryWire = port.wireSessionId;
            port.authoredAudioDeliveryEpoch = port.sessionEpoch;
            port.authoredAudioTransportState.authoredAudioDeliveryFloor = floor;
            port.authoredAudioTransportState.authoredAudioDeliveryHost = port.manualPeer;
            port.authoredAudioDeliveryCaptureLease = port.authoredAudioCaptureLease;
            return true;
        }
        internal void TickAuthoredAudioTransport(TransportPort port)
        {
            bool ready = EnsureAuthoredAudioDeliveryScope(port);
            port.DrainAuthoredAudioPlaybackCleanup();
            if (!ready) return;
            port.AuthoredAudioValidateGunTenures();
            if (port.IsClient)
            {
                FlushAuthoredAudioAck(port, port.authoredAudioInbox, port.manualPeer);
                port.TickAuthoredAudioPlayback(); TickAuthoredAudioUplinkSend(port); return;
            }
            if (port.authoredAudioHostDeliveryBusy) return;
            port.authoredAudioHostDeliveryBusy = true;
            try
            {
                TickAuthoredAudioHostDelivery(port);
                TickAuthoredAudioUplinkEndpoints(port);
            }
            finally
            {
                port.authoredAudioTransportState.authoredAudioExpiredPeers.Clear();
                port.authoredAudioTransportState.authoredAudioDestinations.Clear();
                port.authoredAudioTransportState.authoredAudioPackets.Clear();
                port.authoredAudioTransportState.authoredAudioSendPeers.Clear();
                port.authoredAudioTransportState.authoredAudioEndpoints.Clear();
                port.authoredAudioTransportState.authoredAudioRetiredRelays.Clear();
                port.authoredAudioHostDeliveryBusy = false;
            }
        }
        internal bool OutsideAuthoredAudioRange(TransportPort port, Peer destination, byte site, byte kind, string name, float x, float y)
        {
            // EtG 2.1.9: Gun.ShootSingleProjectile posts this one-shot on the gun itself.
            // SFX IncludedEvents gives it 60 Wwise units, not a radius for gun sounds in general.
            if (site != 5 || kind != AuthoredAudioDeliveryWire.Event || name != "Play_WPN_duelingpistol_impact_01") return false;
            Peer listener;
            if (!port.remotePlayers.TryGetValue(destination.assignedSlot, out listener)
                || !port.RemoteIdentityAdmitted(destination.assignedSlot, destination.originBinding, listener)
                || !listener.hasPos || listener.floor != port.hostFloorCounter || !listener.roomFootprint.Present) return false;
            float age = Time.unscaledTime - listener.poseUpdatedAt;
            if (!(age >= 0f && age <= 0.25f)) return false;
            // PlayerController.Start places the primary listener at UnitBottomCenter, not at the
            // pose root or camera. The pose carries inclusive primary-collider pixels (16/unit).
            // Both AkGameObj.GetPosition and our site-5 emitter submit (x,y,y), ignoring render z.
            RoomFootprint box = listener.roomFootprint;
            float dx = x - (box.MinX + box.MaxX + 1) / 32f, dy = y - box.MinY / 16f;
            // poseUpdatedAt is arrival time, not capture time. Allow the player's existing 8-unit
            // continuous-step budget (PositionSampleHistory) in any direction before network culling.
            // A world-space step of 8 can span 8*sqrt(2) in Wwise space; 60 remains the bank's
            // endpoint. An unseen teleport or cumulative movement beyond 8 is not covered.
            double networkRange = 60.0 + 8.0 * Math.Sqrt(2.0);
            return dx * dx + 2f * dy * dy > networkRange * networkRange;
        }

        internal void TickAuthoredAudioHostDelivery(TransportPort port)
        {
            object scope = port.authoredAudioDeliveryLease;
            List<PeerHandle> expired = port.authoredAudioTransportState.authoredAudioExpiredPeers;
            expired.Clear();
            foreach (KeyValuePair<PeerHandle, AuthoredAudioPeerDelivery> pair in port.authoredAudioPeers)
            {
                Peer current;
                if (!port.peers.TryGetValue(pair.Key, out current) || !object.ReferenceEquals(current, pair.Value.connection)
                    || current.originBinding != pair.Value.binding || current.assignedSlot <= 0
                    || current.assignedSlot > port.AuthoredAudioPeerLimit ||
                    (current.lastRx >= port.PeerTimeout && current.lastRx >= port.SessionPeerTimeout(current)))
                    expired.Add(pair.Key);
            }
            foreach (PeerHandle key in expired)
            { port.authoredAudioPeers.Remove(key); port.authoredAudioBaselineDebt.RequireBaseline(); }
            foreach (KeyValuePair<PeerHandle, Peer> pair in port.peers)
            {
                if (pair.Value.assignedSlot <= 0 || pair.Value.assignedSlot > port.AuthoredAudioPeerLimit
                    || pair.Value.lastRx >= port.PeerTimeout || port.authoredAudioPeers.ContainsKey(pair.Key)) continue;
                if (port.authoredAudioPeers.Count >= port.AuthoredAudioPeerLimit || port.authoredAudioTransportState.authoredAudioNextStream == ulong.MaxValue)
                { port.authoredAudioBaselineDebt.RequireBaseline(); continue; }
                port.authoredAudioPeers.Add(pair.Key, new AuthoredAudioPeerDelivery {
                    connection = pair.Value, binding = pair.Value.originBinding,
                    sender = new AuthoredAudioDeliverySender(++port.authoredAudioTransportState.authoredAudioNextStream, port.ProtocolRevision, port.authoredAudioSackEnabled, true) { Site7=port.authoredAudioTransportState.site7 } });
                port.authoredAudioBaselineDebt.RequireBaseline();
            }
            PruneAuthoredAudioLeaseIdentities(port);
            port.authoredAudioBaselineDebt.ObserveSource(port.JournalNeedsBaseline);
            foreach (AuthoredAudioPeerDelivery peer in port.authoredAudioPeers.Values)
                if (peer.connection.lastRx < port.PeerTimeout) {peer.FlushOrdinary(port.ProtocolRevision);TickAuthoredAudioEmitterLifecycle(port, peer);}
            // Native callbacks can reenter the update loop while an earlier invocation is reserved.
            if (!port.HasPostsInFlight)
                for (int i = 0; i < 32; i++)
                {
                    ulong sequence;
                    AuthoredAudioObservation observation;
                    if (!port.TryPeek(out sequence, out observation)) break;
                    if (!observation.Current(port.Plugin)
                        || port.authoredAudioPeers.Count == 0)
                    {
                        port.authoredAudioBaselineDebt.RequireBaseline();
                        port.Acknowledge(sequence);
                        continue;
                    }
                    List<AuthoredAudioPeerDelivery> destinations = port.authoredAudioTransportState.authoredAudioDestinations;
                    destinations.Clear();
                    foreach (AuthoredAudioPeerDelivery peer in port.authoredAudioPeers.Values)
                    {
                        if (OutsideAuthoredAudioRange(port, peer.connection, observation.site, observation.frameKind,
                            observation.eventName, observation.x, observation.y)) continue;
                        destinations.Add(peer);
                    }
                    if (destinations.Count == 0) { port.Acknowledge(sequence); continue; }
                    AuthoredAudioDeliveryWire.Frame frame;
                    if (!TryMakeAuthoredAudioDelivery(port, observation, out frame))
                    {
                        port.authoredAudioBaselineDebt.RequireBaseline();
                        port.Acknowledge(sequence);
                        continue;
                    }
                    for(int j=destinations.Count-1;j>=0;j--) {
                        var peer=destinations[j];
                        if ((peer.connection.lastRx >= port.PeerTimeout && !AuthoredAudioPeerDelivery.Inverse(frame)) ||
                            !peer.CanHandoff(frame) || (!peer.emitters.ContainsKey(frame.EmitterLease) &&
                            peer.emitters.Count >= port.AuthoredAudioPlaybackEmitterLimit)) {
                            destinations.RemoveAt(j); port.authoredAudioBaselineDebt.RequireBaseline();
                        }
                    }
                    // Prepare every destination's immutable bytes before committing any handoff.
                    List<byte[]> packets = port.authoredAudioTransportState.authoredAudioPackets;
                    packets.Clear();
                    foreach (AuthoredAudioPeerDelivery peer in destinations)
                    {
                        frame.Stream = peer.sender.Stream; frame.Sequence = peer.sender.NextSequence;
                        packets.Add(AuthoredAudioDeliveryWire.Encode(frame, port.ProtocolRevision));
                    }
                    for (int p = 0; p < destinations.Count; p++)
                    {
                        AuthoredAudioPeerDelivery peer = destinations[p];
                        if (!peer.HandoffOrdinary(frame,packets[p]))
                            throw new InvalidOperationException("Authored audio atomic handoff invariant");
                        AuthoredAudioTrackedEmitter tracked;
                        if (!peer.emitters.TryGetValue(frame.EmitterLease, out tracked))
                        {
                            tracked = new AuthoredAudioTrackedEmitter();
                            peer.emitters.Add(frame.EmitterLease, tracked);
                            peer.lifecycle.Enqueue(frame.EmitterLease);
                        }
                        else if (observation.sourceKind == port.AuthoredAudioSourceDuck
                            && tracked.sourceKind == port.AuthoredAudioSourceGun) continue;
                        tracked.frame = frame; tracked.owner = observation.owner; tracked.emitter = observation.emitterOwner;
                        tracked.sourceKind = observation.sourceKind; tracked.gun = observation.gunSource;
                        tracked.position.Observe(Time.realtimeSinceStartup);
                    }
                    if (observation.sourceKind == port.AuthoredAudioSourceEnemy)
                    {
                        port.authoredAudioOwnerIds[observation.owner.lease].owner = observation.owner;
                        AuthoredAudioLeaseIdentity identity = port.authoredAudioEmitterIds[new AuthoredAudioEmitterKey {
                            owner = observation.owner.lease, emitter = observation.emitterOwner.lease }];
                        identity.owner = observation.owner;
                        identity.emitter = observation.emitterOwner;
                    }
                    port.Acknowledge(sequence);
                }
            float now = Time.realtimeSinceStartup;
            port.authoredAudioTransportState.authoredAudioDestinations.Clear();
            port.authoredAudioTransportState.authoredAudioPackets.Clear();
            port.authoredAudioTransportState.authoredAudioSendPeers.Clear();
            foreach (AuthoredAudioPeerDelivery peer in port.authoredAudioPeers.Values)
                if (peer.connection.lastRx < port.PeerTimeout) port.authoredAudioTransportState.authoredAudioSendPeers.Add(peer);
            foreach (AuthoredAudioPeerDelivery peer in port.authoredAudioTransportState.authoredAudioSendPeers)
                for (int i = 0; i < 8; i++)
                {
                    AuthoredAudioDeliveryWire.Frame stale;
                    if (peer.sender.StalledProjectile(out stale)) {
                        // Only our own validated, immutable pending frame can cause a rollover.
                        uint hostBinding=stale.OwnerSlot==0 ? port.ProjectileHostBinding() : 0;
                        bool present=stale.OwnerSlot==0 && (hostBinding==0 || stale.OwnerLease==hostBinding);
                        if (stale.OwnerSlot!=0) foreach (var source in port.peers.Values)
                            if (source.assignedSlot==stale.OwnerSlot && source.originBinding==stale.OwnerLease) {present=true;break;}
                        if (!present && port.authoredAudioTransportState.authoredAudioNextStream<ulong.MaxValue) {
                            var fresh=peer.sender.ReopenAfterDeparture(port.authoredAudioTransportState.authoredAudioNextStream+1);
                            if (fresh!=null) {port.authoredAudioTransportState.authoredAudioNextStream++;peer.sender=fresh;port.authoredAudioBaselineDebt.RequireBaseline();}
                        }
                    }
                    if (!TryFlushAuthoredAudioPacket(port, peer.sender, peer.connection.handle, now)) break;
                    if (!EnsureAuthoredAudioDeliveryScope(port) || port.IsClient
                        || !object.ReferenceEquals(scope, port.authoredAudioDeliveryLease)) return;
                    Peer current;
                    if (!port.peers.TryGetValue(peer.connection.handle, out current)
                        || !object.ReferenceEquals(current, peer.connection) || current.originBinding != peer.binding) break;
                }
        }
        internal bool TryFlushAuthoredAudioPacket(TransportPort port, AuthoredAudioDeliverySender sender, PeerHandle target, float now)
        {
            ulong sequence; byte[] packet;
            if (!sender.TryBeginSend(now, out sequence, out packet)) return false;
            bool sent = false;
            try { sent = port.TrySendWorldPacketToPeer(packet, target) == SendResult.Sent; }
            finally { sender.Sent(sequence, now, sent); }
            return true;
        }
        internal void TickAuthoredAudioEmitterLifecycle(TransportPort port, AuthoredAudioPeerDelivery peer)
        {
            float now = Time.realtimeSinceStartup;
            int budget = Math.Min(32, peer.lifecycle.Count);
            for (int i = 0; i < budget; i++)
            {
                ulong id = peer.lifecycle.Dequeue();
                AuthoredAudioTrackedEmitter tracked;
                if (!peer.emitters.TryGetValue(id, out tracked)) continue;
                AuthoredAudioDeliveryWire.Frame frame = tracked.frame;
                bool ended, changed;
                if (tracked.sourceKind == port.AuthoredAudioSourceEnemy)
                {
                    ended = !tracked.owner.Current(port.Plugin)
                        || !tracked.emitter.Current();
                    changed = ended;
                    if (!ended)
                    {
                        // Newer sampled positions must not overtake reserved or undelivered events.
                        if (port.HasPostsInFlight || port.JournalCount != 0)
                        { peer.lifecycle.Enqueue(id); continue; }
                        try
                        {
                            if (!tracked.position.Poll(now, tracked.emitter.emitter))
                            { peer.lifecycle.Enqueue(id); continue; }
                            Vector3 position = tracked.emitter.emitter.transform.position;
                            if (!AuthoredAudioDeliveryWire.Finite(position.x) || !AuthoredAudioDeliveryWire.Finite(position.y)
                                || !AuthoredAudioDeliveryWire.Finite(position.z))
                            { port.authoredAudioBaselineDebt.RequireBaseline(); peer.lifecycle.Enqueue(id); continue; }
                            changed = AuthoredAudioPositionTracker.Moved(frame, position);
                            if (changed)
                            {
                                frame.X = position.x; frame.Y = position.y; frame.Z = position.z;
                                frame.Kind = AuthoredAudioDeliveryWire.Position;
                            }
                        }
                        catch
                        { port.authoredAudioBaselineDebt.RequireBaseline(); peer.lifecycle.Enqueue(id); continue; }
                    }
                }
                else
                {
                    ended = tracked.relayed || !tracked.gun.Current(port.Plugin);
                    changed = ended;
                    if (!ended && tracked.sourceKind != port.AuthoredAudioSourceDuck)
                    {
                        if (port.HasPostsInFlight || port.JournalCount != 0)
                        { peer.lifecycle.Enqueue(id); continue; }
                        GameObject gunObject = port.AuthoredAudioGunObject(tracked.gun.gun);
                        if (gunObject == null) ended = true;
                        else
                        {
                            try
                            {
                                if (!tracked.position.Poll(now, tracked.emitter.emitter))
                                { peer.lifecycle.Enqueue(id); continue; }
                                Vector3 position = gunObject.transform.position;
                                if (!AuthoredAudioDeliveryWire.Finite(position.x) || !AuthoredAudioDeliveryWire.Finite(position.y)
                                    || !AuthoredAudioDeliveryWire.Finite(position.z))
                                { port.authoredAudioBaselineDebt.RequireBaseline(); peer.lifecycle.Enqueue(id); continue; }
                                changed = AuthoredAudioPositionTracker.Moved(frame, position);
                                if (changed)
                                {
                                    frame.X = position.x; frame.Y = position.y; frame.Z = position.z;
                                    frame.Kind = AuthoredAudioDeliveryWire.Position;
                                }
                            }
                            catch
                            { port.authoredAudioBaselineDebt.RequireBaseline(); peer.lifecycle.Enqueue(id); continue; }
                        }
                    }
                }
                if (ended) changed = true;
                if (changed)
                {
                    // Metadata identifies the last captured event; no event is reposted by these frames.
                    frame.Kind = ended ? AuthoredAudioDeliveryWire.End : AuthoredAudioDeliveryWire.Position;
                    frame.Stream = peer.sender.Stream; frame.Sequence = peer.sender.NextSequence;
                    if (!peer.HandoffOrdinary(frame, AuthoredAudioDeliveryWire.Encode(frame, port.ProtocolRevision)))
                    { peer.lifecycle.Enqueue(id); continue; }
                    tracked.frame = frame;
                }
                if (ended)
                {
                    peer.emitters.Remove(id);
                    if (tracked.sourceKind == port.AuthoredAudioSourceEnemy)
                    {
                        AuthoredAudioEmitterKey key = new AuthoredAudioEmitterKey {
                            owner = tracked.owner.lease, emitter = tracked.emitter.lease };
                        AuthoredAudioLeaseIdentity identity;
                        if (port.authoredAudioEmitterIds.TryGetValue(key, out identity) && identity.id == id)
                            port.authoredAudioEmitterIds.Remove(key);
                    }
                }
                else peer.lifecycle.Enqueue(id);
            }
        }
        private bool TryMakeAuthoredAudioDelivery(TransportPort port, AuthoredAudioObservation observation, out AuthoredAudioDeliveryWire.Frame frame)
        {
            frame = new AuthoredAudioDeliveryWire.Frame { Kind = observation.frameKind == AuthoredAudioDeliveryWire.Switch ? AuthoredAudioDeliveryWire.Switch : AuthoredAudioDeliveryWire.Event,
                CaptureSequence = observation.sequence, OwnerId = (ushort)observation.owner.id, Site = observation.site,
                CreatedMs = observation.createdMs, Guid = observation.owner.guid, Name = observation.eventName,
                X = observation.x, Y = observation.y, Z = observation.z };
            if (!observation.positionKnown) return false;
            AuthoredAudioLeaseIdentity owner, emitter;
            if (observation.sourceKind == port.AuthoredAudioSourceEnemy)
            {
                if (!port.authoredAudioOwnerIds.TryGetValue(observation.owner.lease, out owner))
                {
                    if (port.authoredAudioOwnerIds.Count >= port.AuthoredAudioLeaseLimit || port.authoredAudioTransportState.authoredAudioNextLease == ulong.MaxValue) return false;
                    owner = new AuthoredAudioLeaseIdentity { id = ++port.authoredAudioTransportState.authoredAudioNextLease, owner = observation.owner };
                    port.authoredAudioOwnerIds.Add(observation.owner.lease, owner);
                }
                AuthoredAudioEmitterKey emitterKey = new AuthoredAudioEmitterKey {
                    owner = observation.owner.lease, emitter = observation.emitterOwner.lease };
                if (port.authoredAudioEmitterIds.TryGetValue(emitterKey, out emitter)
                    && (!object.ReferenceEquals(emitter.owner.source, observation.owner.source)
                        || emitter.owner.site != observation.owner.site
                        || !object.ReferenceEquals(emitter.owner.sourceParent, observation.owner.sourceParent)
                        || emitter.owner.childSlot != observation.owner.childSlot)
                    && !emitter.owner.Current(port.Plugin))
                {
                    port.authoredAudioEmitterIds.Remove(emitterKey);
                    emitter = null;
                }
                if (emitter == null)
                {
                    if (port.authoredAudioEmitterIds.Count >= port.AuthoredAudioLeaseLimit || port.authoredAudioTransportState.authoredAudioNextLease == ulong.MaxValue) return false;
                    emitter = new AuthoredAudioLeaseIdentity { id = ++port.authoredAudioTransportState.authoredAudioNextLease,
                        owner = observation.owner, emitter = observation.emitterOwner };
                    port.authoredAudioEmitterIds.Add(emitterKey, emitter);
                }
            }
            else
            {
                // The gun tenure supplies both wire leases; duck (Site 6) frames share the same
                // tenure identity so their order relative to the gun events is preserved.
                frame.Kind = observation.frameKind == 0 ? AuthoredAudioDeliveryWire.Event : observation.frameKind;
                frame.Site = observation.site;
                frame.OwnerId = observation.gunSource.gunId;
                frame.OwnerSlot = (byte)observation.gunSource.slot;
                frame.Guid = observation.gunSource.guid;
                if (observation.gunSource.ownerLease == null || observation.gunSource.emitterLease == null) return false;
                if (!port.authoredAudioGunOwnerIds.TryGetValue(observation.gunSource.ownerLease, out owner))
                {
                    if (port.authoredAudioGunOwnerIds.Count >= port.AuthoredAudioLeaseLimit || port.authoredAudioTransportState.authoredAudioNextLease == ulong.MaxValue) return false;
                    owner = new AuthoredAudioLeaseIdentity { id = ++port.authoredAudioTransportState.authoredAudioNextLease, gun = observation.gunSource };
                    port.authoredAudioGunOwnerIds.Add(observation.gunSource.ownerLease, owner);
                }
                AuthoredAudioEmitterKey emitterKey = new AuthoredAudioEmitterKey {
                    owner = observation.gunSource.ownerLease, emitter = observation.gunSource.emitterLease };
                if (!port.authoredAudioGunEmitterIds.TryGetValue(emitterKey, out emitter))
                {
                    if (port.authoredAudioGunEmitterIds.Count >= port.AuthoredAudioLeaseLimit || port.authoredAudioTransportState.authoredAudioNextLease == ulong.MaxValue) return false;
                    emitter = new AuthoredAudioLeaseIdentity { id = ++port.authoredAudioTransportState.authoredAudioNextLease, gun = observation.gunSource };
                    port.authoredAudioGunEmitterIds.Add(emitterKey, emitter);
                }
            }
            frame.OwnerLease = owner.id; frame.EmitterLease = emitter.id;
            return AuthoredAudioDeliveryWire.ValidEvent(frame);
        }
        internal void PruneAuthoredAudioLeaseIdentities(TransportPort port)
        {
            float now = Time.realtimeSinceStartup;
            if (now < port.authoredAudioTransportState.authoredAudioLeasePruneAt) return;
            port.authoredAudioTransportState.authoredAudioLeasePruneAt = now + port.AuthoredAudioLeasePruneInterval;
            float unscaledNow = Time.unscaledTime;
            List<object> expired = port.authoredAudioTransportState.authoredAudioExpiredOwners;
            expired.Clear();
            foreach (KeyValuePair<object, AuthoredAudioLeaseIdentity> pair in port.authoredAudioOwnerIds)
            {
                AuthoredAudioEnemyOwner owner = pair.Value.owner;
                // 死亡当帧（见 `AuthoredAudioEnemyOwnerCurrent` 的同一条说明）：这具身体已经不在
                // `enemyStates` 里，但它是死了、不是退役，它的租约要留到这一帧的音效发出去。
                // 宽限必须有界：没有 `dyingUntil` 的话，一局里每一具死掉的敌人都会永久占一个槽位，
                // 直到吃满 `AuthoredAudioLeaseLimit`（2048）而拒绝此后所有敌人音效。
                if (owner.actor != null && owner.floor == port.hostFloorCounter && owner.HasActorState
                    && owner.actor.healthHaver != null && owner.actor.healthHaver.IsDead
                    && !port.HasEnemy(owner.id))
                {
                    if (pair.Value.dyingUntil <= 0f) pair.Value.dyingUntil = unscaledNow + port.AuthoredAudioDyingGraceSeconds;
                    if (unscaledNow <= pair.Value.dyingUntil) continue;
                    expired.Add(pair.Key);
                    continue;
                }
                if (owner.actor == null || owner.actor.CompanionOwner != null || owner.floor != port.hostFloorCounter
                    || !owner.HasCurrentLease(port.Plugin, pair.Key))
                    expired.Add(pair.Key);
            }
            foreach (object key in expired) port.authoredAudioOwnerIds.Remove(key);
            List<AuthoredAudioEmitterKey> expiredEmitters = port.authoredAudioTransportState.authoredAudioExpiredEmitters;
            expiredEmitters.Clear();
            foreach (KeyValuePair<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity> pair in port.authoredAudioEmitterIds)
                if (!pair.Value.owner.Current(port.Plugin)
                    || !pair.Value.emitter.Current())
                    expiredEmitters.Add(pair.Key);
            foreach (AuthoredAudioEmitterKey key in expiredEmitters) port.authoredAudioEmitterIds.Remove(key);
            List<object> expiredGuns = port.authoredAudioTransportState.authoredAudioExpiredOwners;
            expiredGuns.Clear();
            foreach (KeyValuePair<object, AuthoredAudioLeaseIdentity> pair in port.authoredAudioGunOwnerIds)
                if (!pair.Value.gun.Current(port.Plugin)) expiredGuns.Add(pair.Key);
            foreach (object key in expiredGuns) port.authoredAudioGunOwnerIds.Remove(key);
            List<AuthoredAudioEmitterKey> expiredGunEmitters = port.authoredAudioTransportState.authoredAudioExpiredEmitters;
            expiredGunEmitters.Clear();
            foreach (KeyValuePair<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity> pair in port.authoredAudioGunEmitterIds)
                if (!pair.Value.gun.Current(port.Plugin)) expiredGunEmitters.Add(pair.Key);
            foreach (AuthoredAudioEmitterKey key in expiredGunEmitters) port.authoredAudioGunEmitterIds.Remove(key);
            expiredGuns.Clear();
            expiredGunEmitters.Clear();
        }
        // Site7 has its own stop/lifetime semantics. It must never use legacy gun emitters.
        private static bool ProjectileAudioFrame(byte[] packet)
        {
            return packet != null && packet.Length >= AuthoredAudioDeliveryWire.EventHeaderSize
                && packet[58] == AuthoredAudioDeliveryWire.ProjectileSite;
        }
        internal void HandleAuthoredAudioDelivery(TransportPort port, byte[] packet)
        {
            if (!port.IsClient || !EnsureAuthoredAudioDeliveryScope(port)) return;
            ulong sequence;
            if (ProjectileAudioFrame(packet)) {
                AuthoredAudioDeliveryWire.Frame f; Peer origin;
                if (!AuthoredAudioDeliveryWire.TryInspect(packet,port.ProtocolRevision,out f)) {port.authoredAudioTransportState.site7.RecordPacket(true,packet,port.ProtocolRevision,Site7AudioTrace.Stage.Invalid);return;}
                bool live=port.remotePlayers.TryGetValue(f.OwnerSlot,out origin) && origin!=null
                    && AuthoredAudioDeliveryWire.MatchesProjectileOrigin(f,f.OwnerSlot,origin.originBinding)
                    && port.RemoteIdentityAdmitted(f.OwnerSlot,origin.originBinding,origin);
                // The authenticated host delivers a previously admitted, now departed source.
                // Store and ACK normally; playback retires without posting against a new occupant.
                if(!live && !port.RetiredProjectile(f.OwnerSlot,f.OwnerLease)) {port.authoredAudioTransportState.site7.Record(true,f,Site7AudioTrace.Stage.Origin);return;}
            }
            ulong oldStream = port.authoredAudioInbox.Stream;
            object scope = port.authoredAudioDeliveryLease;
            // Event 0xBF is copied out of the datagram, never a borrowed envelope buffer.
            if (port.authoredAudioInbox.ReceiveNegotiated(packet, port.ProtocolRevision, port.authoredAudioSackEnabled, out sequence, true))
            {
                ulong acceptedStream = port.authoredAudioInbox.Stream;
                // A same-scope Open is a sequence repair, not a disconnect. Normal playback
                // refreshes departed bindings without resetting still-live emitters or held frames.
                if (oldStream != 0 && oldStream != acceptedStream) port.TickAuthoredAudioPlayback();
                if (EnsureAuthoredAudioDeliveryScope(port) && port.IsClient
                    && object.ReferenceEquals(scope, port.authoredAudioDeliveryLease)
                    && acceptedStream == port.authoredAudioInbox.Stream)
                    TrySendAuthoredAudioAck(port, port.authoredAudioInbox, sequence, port.manualPeer);
            }
            else if(ProjectileAudioFrame(packet)) port.authoredAudioTransportState.site7.RecordPacket(true,packet,port.ProtocolRevision,Site7AudioTrace.Stage.Storage);
            port.authoredAudioBaselineDebt.ObserveSource(port.authoredAudioInbox.NeedsBaseline);
        }
        internal void FlushAuthoredAudioAck(TransportPort port, AuthoredAudioDeliveryInbox inbox, PeerHandle target)
        {
            byte[] ack;
            if (!inbox.TryTakeAck(Time.frameCount, port.ProtocolRevision, out ack)) return;
            ulong stream = inbox.Stream;
            object scope = port.authoredAudioDeliveryLease;
            bool sent = false;
            try { sent = port.TrySendWorldPacketToPeer(ack, target) == SendResult.Sent; }
            finally
            {
                if (!sent && object.ReferenceEquals(scope, port.authoredAudioDeliveryLease)) inbox.RetryAck(stream);
            }
        }
        internal void TrySendAuthoredAudioAck(TransportPort port, AuthoredAudioDeliveryInbox inbox, ulong sequence, PeerHandle target)
        {
            int frame = Time.frameCount;
            byte[] ack;
            if (!inbox.TryTakeSingleAck(frame, sequence, port.ProtocolRevision, out ack)) return;
            ulong stream = inbox.Stream;
            object scope = port.authoredAudioDeliveryLease;
            bool sent = false;
            try { sent = port.TrySendWorldPacketToPeer(ack, target) == SendResult.Sent; }
            finally
            {
                if (!sent && object.ReferenceEquals(scope, port.authoredAudioDeliveryLease))
                    inbox.UnmarkAck(stream, frame, sequence);
            }
        }
        internal void HandleAuthoredAudioDeliveryAck(TransportPort port, byte[] packet, Peer connection)
        {
            if (port.IsClient || connection == null || !EnsureAuthoredAudioDeliveryScope(port)) return;
            AuthoredAudioPeerDelivery peer;
            Peer current;
            if (!port.peers.TryGetValue(connection.handle, out current) || !object.ReferenceEquals(current, connection)
                || !port.authoredAudioPeers.TryGetValue(connection.handle, out peer)
                || !object.ReferenceEquals(peer.connection, connection) || peer.binding != connection.originBinding) return;
            peer.sender.ReceiveAck(packet);
        }

        // --- #220 client uplink -----------------------------------------------------------------
        internal void ClearAuthoredAudioUplinkSend(TransportPort port)
        {
            port.authoredAudioTransportState.authoredAudioUplinkScopeSet = false;
            port.authoredAudioUplinkSender = null;
            port.authoredAudioUplinkTracked.Clear();
            port.authoredAudioTransportState.authoredAudioUplinkLifecycle.Clear();
            port.authoredAudioTransportState.authoredAudioUplinkWire = Guid.Empty;
            port.authoredAudioTransportState.authoredAudioUplinkEpoch = 0;
            port.ClearUplinkBinding();
            port.authoredAudioTransportState.authoredAudioUplinkFloor = 0;
            port.authoredAudioTransportState.authoredAudioUplinkSlot = 0;
        }
        internal bool EnsureAuthoredAudioUplinkScope(TransportPort port)
        {
            if (!port.IsClient) { ClearAuthoredAudioUplinkSend(port); return false; }
            int slot = port.AuthoredAudioPluginLocalSlot();
            if (!port.IsCurrent || !port.sessionStarted || port.sessionEpoch == 0
                || port.myFloor <= 0 || slot <= 0 || port.localOriginBinding == 0u || port.wireSessionId == Guid.Empty)
            { ClearAuthoredAudioUplinkSend(port); return false; }
            // ACKs can reach this path before the capture tick notices the new assignment.
            if (port.authoredAudioTransportState.authoredAudioUplinkScopeSet && (port.authoredAudioTransportState.authoredAudioUplinkWire != port.wireSessionId
                || !port.MatchesUplinkBinding(port.localOriginBinding)
                || port.authoredAudioTransportState.authoredAudioUplinkEpoch != port.sessionEpoch || port.authoredAudioTransportState.authoredAudioUplinkFloor != port.myFloor
                || port.authoredAudioTransportState.authoredAudioUplinkSlot != slot || !port.authoredAudioTransportState.authoredAudioUplinkHost.Equals(port.manualPeer)))
                ClearAuthoredAudioUplinkSend(port);
            if (!port.authoredAudioTransportState.authoredAudioUplinkScopeSet)
            {
                if (port.authoredAudioTransportState.authoredAudioNextStream == ulong.MaxValue) { ClearAuthoredAudioUplinkSend(port); return false; }
                port.authoredAudioUplinkSender = new AuthoredAudioDeliverySender(++port.authoredAudioTransportState.authoredAudioNextStream, port.ProtocolRevision, port.authoredAudioSackEnabled) { Site7=port.authoredAudioTransportState.site7 };
                port.authoredAudioTransportState.authoredAudioUplinkScopeSet = true;
            }
            port.authoredAudioTransportState.authoredAudioUplinkWire = port.wireSessionId;
            port.authoredAudioTransportState.authoredAudioUplinkEpoch = port.sessionEpoch;
            port.BindUplink(port.localOriginBinding);
            port.authoredAudioTransportState.authoredAudioUplinkFloor = port.myFloor;
            port.authoredAudioTransportState.authoredAudioUplinkSlot = slot;
            port.authoredAudioTransportState.authoredAudioUplinkHost = port.manualPeer;
            return true;
        }
        internal void TickAuthoredAudioUplinkSend(TransportPort port)
        {
            if (!EnsureAuthoredAudioUplinkScope(port)) return;
            TickAuthoredAudioUplinkLifecycle(port);
            if (!port.HasPostsInFlight)
                for (int i = 0; i < 32; i++)
                {
                    ulong sequence;
                    AuthoredAudioObservation observation;
                    if (!port.TryPeek(out sequence, out observation)) break;
                    if (!observation.Current(port.Plugin))
                    {
                        port.authoredAudioBaselineDebt.RequireBaseline();
                        port.Acknowledge(sequence);
                        continue;
                    }
                    if (!port.authoredAudioUplinkSender.CanEnqueue) break;
                    AuthoredAudioDeliveryWire.Frame frame;
                    if (!TryMakeAuthoredAudioDelivery(port, observation, out frame))
                    {
                        port.authoredAudioBaselineDebt.RequireBaseline();
                        port.Acknowledge(sequence);
                        continue;
                    }
                    frame.Stream = port.authoredAudioUplinkSender.Stream;
                    frame.Sequence = port.authoredAudioUplinkSender.NextSequence;
                    byte[] packet = AuthoredAudioDeliveryWire.Encode(frame, port.ProtocolRevision);
                    if (packet == null || !port.authoredAudioUplinkSender.EnqueueOwned(packet))
                    {
                        port.authoredAudioBaselineDebt.RequireBaseline();
                        break;
                    }
                    TrackAuthoredAudioUplinkObservation(port, observation, frame);
                    port.Acknowledge(sequence);
                }
            FlushAuthoredAudioUplinkSender(port, 8);
        }
        private void TrackAuthoredAudioUplinkObservation(TransportPort port, AuthoredAudioObservation observation, AuthoredAudioDeliveryWire.Frame frame)
        {
            if (observation.sourceKind == port.AuthoredAudioSourceEnemy) return;
            object key = observation.gunSource.emitterLease;
            if (key == null) return;
            AuthoredAudioUplinkTracked tracked;
            if (port.authoredAudioUplinkTracked.TryGetValue(key, out tracked))
            {
                if (observation.sourceKind == port.AuthoredAudioSourceDuck && tracked.frame.Site == 5) return;
                tracked.frame = frame; tracked.gun = observation.gunSource; tracked.emitter = observation.emitter;
                tracked.position.Observe(Time.realtimeSinceStartup);
                return;
            }
            if (port.authoredAudioUplinkTracked.Count >= port.AuthoredAudioPlaybackEmitterLimit)
            { port.authoredAudioBaselineDebt.RequireBaseline(); return; }
            tracked = new AuthoredAudioUplinkTracked { frame = frame, gun = observation.gunSource, emitter = observation.emitter };
            tracked.position.Observe(Time.realtimeSinceStartup);
            port.authoredAudioUplinkTracked.Add(key, tracked);
            port.authoredAudioTransportState.authoredAudioUplinkLifecycle.Enqueue(key);
        }
        internal void TickAuthoredAudioUplinkLifecycle(TransportPort port)
        {
            float now = Time.realtimeSinceStartup;
            int budget = Math.Min(32, port.authoredAudioTransportState.authoredAudioUplinkLifecycle.Count);
            for (int i = 0; i < budget; i++)
            {
                if (!port.authoredAudioUplinkSender.CanEnqueue) break;
                object key = port.authoredAudioTransportState.authoredAudioUplinkLifecycle.Dequeue();
                AuthoredAudioUplinkTracked tracked;
                if (!port.authoredAudioUplinkTracked.TryGetValue(key, out tracked)) continue;
                if (port.HasPostsInFlight || port.JournalCount != 0)
                { port.authoredAudioTransportState.authoredAudioUplinkLifecycle.Enqueue(key); continue; }
                AuthoredAudioDeliveryWire.Frame frame = tracked.frame;
                bool ended = !tracked.gun.Current(port.Plugin), changed = ended;
                if (!ended && frame.Site != 6)
                {
                    GameObject gunObject = port.AuthoredAudioGunObject(tracked.gun.gun);
                    if (gunObject == null) ended = changed = true;
                    else
                    {
                        try
                        {
                            if (!tracked.position.Poll(now, tracked.emitter))
                            { port.authoredAudioTransportState.authoredAudioUplinkLifecycle.Enqueue(key); continue; }
                            Vector3 position = gunObject.transform.position;
                            if (!AuthoredAudioDeliveryWire.Finite(position.x) || !AuthoredAudioDeliveryWire.Finite(position.y)
                                || !AuthoredAudioDeliveryWire.Finite(position.z))
                            { port.authoredAudioBaselineDebt.RequireBaseline(); port.authoredAudioTransportState.authoredAudioUplinkLifecycle.Enqueue(key); continue; }
                            changed = AuthoredAudioPositionTracker.Moved(frame, position);
                            if (changed)
                            {
                                frame.X = position.x; frame.Y = position.y; frame.Z = position.z;
                                frame.Kind = AuthoredAudioDeliveryWire.Position;
                            }
                        }
                        catch
                        { port.authoredAudioBaselineDebt.RequireBaseline(); port.authoredAudioTransportState.authoredAudioUplinkLifecycle.Enqueue(key); continue; }
                    }
                }
                if (changed)
                {
                    frame.Kind = ended ? AuthoredAudioDeliveryWire.End : AuthoredAudioDeliveryWire.Position;
                    frame.Stream = port.authoredAudioUplinkSender.Stream;
                    frame.Sequence = port.authoredAudioUplinkSender.NextSequence;
                    byte[] packet = AuthoredAudioDeliveryWire.Encode(frame, port.ProtocolRevision);
                    if (packet == null || !port.authoredAudioUplinkSender.EnqueueOwned(packet))
                    { port.authoredAudioBaselineDebt.RequireBaseline(); if (!ended) port.authoredAudioTransportState.authoredAudioUplinkLifecycle.Enqueue(key); continue; }
                    tracked.frame = frame;
                }
                if (ended) port.authoredAudioUplinkTracked.Remove(key);
                else port.authoredAudioTransportState.authoredAudioUplinkLifecycle.Enqueue(key);
            }
        }
        internal void FlushAuthoredAudioUplinkSender(TransportPort port, int budget)
        {
            float now = Time.realtimeSinceStartup;
            AuthoredAudioDeliverySender sender = port.authoredAudioUplinkSender;
            for (int i = 0; i < budget; i++)
            {
                if (!TryFlushAuthoredAudioPacket(port, sender, port.authoredAudioTransportState.authoredAudioUplinkHost, now)) break;
                if (!EnsureAuthoredAudioUplinkScope(port) || !object.ReferenceEquals(sender, port.authoredAudioUplinkSender)) return;
            }
        }
        internal void HandleAuthoredAudioUplinkAck(TransportPort port, byte[] packet)
        {
            if (!port.IsClient || !EnsureAuthoredAudioUplinkScope(port) || port.authoredAudioUplinkSender == null) return;
            port.authoredAudioUplinkSender.ReceiveAck(packet);
        }

        // --- #220 host uplink inbox + relay + local playback -----------------------------------
        internal void ClearAuthoredAudioUplinks(TransportPort port)
        {
            foreach (AuthoredAudioUplinkEndpoint endpoint in port.authoredAudioUplinks.Values) {
                port.RetireProjectileRelay(endpoint);port.ClearAuthoredAudioUplinkLane(endpoint.lane);
            }
            port.authoredAudioUplinks.Clear();
            port.authoredAudioRelayLeases.Clear();
            port.authoredAudioTransportState.authoredAudioUplinkRoundRobin = 0;
        }
        internal void HandleAuthoredAudioUplink(TransportPort port, byte[] packet, Peer connection)
        {
            if (!port.hosting || connection == null || !EnsureAuthoredAudioDeliveryScope(port)) return;
            if (connection.assignedSlot <= 0 || connection.assignedSlot > port.AuthoredAudioPeerLimit) return;
            if (ProjectileAudioFrame(packet)) {
                AuthoredAudioDeliveryWire.Frame f;
                Peer actual;
                if (!port.peers.TryGetValue(connection.handle,out actual) || !object.ReferenceEquals(actual,connection)
                    || !AuthoredAudioDeliveryWire.TryInspect(packet,port.ProtocolRevision,out f)
                    || !AuthoredAudioDeliveryWire.MatchesProjectileOrigin(f,connection.assignedSlot,connection.originBinding)) {port.authoredAudioTransportState.site7.RecordPacket(false,packet,port.ProtocolRevision,Site7AudioTrace.Stage.Origin);return;}
            }
            AuthoredAudioUplinkEndpoint endpoint;
            if (!port.authoredAudioUplinks.TryGetValue(connection.handle, out endpoint) || !endpoint.Matches(connection))
            {
                if (endpoint != null) RetireAuthoredAudioUplink(port, connection.handle);
                if (port.authoredAudioUplinks.Count >= port.AuthoredAudioPeerLimit) return;
                endpoint = new AuthoredAudioUplinkEndpoint { handle = connection.handle,
                    connection = connection, slot = connection.assignedSlot, binding = connection.originBinding };
                port.authoredAudioUplinks.Add(connection.handle, endpoint);
                port.authoredAudioBaselineDebt.RequireBaseline();
            }
            endpoint.inbox.Site7=port.authoredAudioTransportState.site7;
            ulong oldStream = endpoint.inbox.Stream;
            ulong sequence;
            // Host dispatch uses the same exclusive 0xBF copy as client delivery.
            if (endpoint.inbox.ReceiveNegotiated(packet, port.ProtocolRevision, port.authoredAudioSackEnabled, out sequence))
            {
                ulong acceptedStream = endpoint.inbox.Stream;
                if (oldStream != acceptedStream)
                {
                    if (oldStream != 0) RetireAuthoredAudioRelays(port, endpoint);
                    endpoint.relayed.Clear();
                    endpoint.stalledSequence = 0; endpoint.stalledCount = 0;
                    port.ClearAuthoredAudioUplinkLane(endpoint.lane);
                    AuthoredAudioUplinkEndpoint current;
                    Peer peer;
                    if (!EnsureAuthoredAudioDeliveryScope(port) || port.IsClient || acceptedStream != endpoint.inbox.Stream
                        || !port.authoredAudioUplinks.TryGetValue(connection.handle, out current) || !object.ReferenceEquals(current, endpoint)
                        || !port.peers.TryGetValue(connection.handle, out peer) || !endpoint.Matches(peer)) return;
                }
                TrySendAuthoredAudioAck(port, endpoint.inbox, sequence, connection.handle);
            }
            else if(ProjectileAudioFrame(packet)) port.authoredAudioTransportState.site7.RecordPacket(false,packet,port.ProtocolRevision,Site7AudioTrace.Stage.Storage);
            port.authoredAudioBaselineDebt.ObserveSource(endpoint.inbox.NeedsBaseline);
        }
        internal void RetireAuthoredAudioUplink(TransportPort port, PeerHandle handle)
        {
            AuthoredAudioUplinkEndpoint endpoint;
            if (!port.authoredAudioUplinks.TryGetValue(handle, out endpoint)) return;
            port.authoredAudioUplinks.Remove(handle);
            RetireAuthoredAudioRelays(port, endpoint);
            port.ClearAuthoredAudioUplinkLane(endpoint.lane);
            port.authoredAudioBaselineDebt.RequireBaseline();
        }
        internal void RetireAuthoredAudioRelays(TransportPort port, AuthoredAudioUplinkEndpoint endpoint)
        {
            port.RetireProjectileRelay(endpoint);
            List<AuthoredAudioRelayKey> owned = port.authoredAudioTransportState.authoredAudioRetiredRelays;
            owned.Clear();
            foreach (KeyValuePair<AuthoredAudioRelayKey, AuthoredAudioRelayIdentity> pair in port.authoredAudioRelayLeases)
                if (pair.Key.slot == endpoint.slot && pair.Key.binding == endpoint.binding) owned.Add(pair.Key);
            foreach (AuthoredAudioRelayKey key in owned)
            {
                SendAuthoredAudioRelayEnd(port, key);
                port.authoredAudioRelayLeases.Remove(key);
            }
        }
        internal void TickAuthoredAudioUplinkEndpoints(TransportPort port)
        {
            if (port.authoredAudioUplinks.Count == 0) return;
            List<PeerHandle> expired = port.authoredAudioTransportState.authoredAudioExpiredPeers;
            expired.Clear();
            foreach (KeyValuePair<PeerHandle, AuthoredAudioUplinkEndpoint> pair in port.authoredAudioUplinks)
            {
                Peer current;
                // Session maintenance owns timeout (including the longer floor-load grace).
                // Dropping only the inbox on an otherwise live binding leaves an opened sender stranded.
                if (!port.peers.TryGetValue(pair.Key, out current) || !pair.Value.Matches(current))
                    expired.Add(pair.Key);
            }
            foreach (PeerHandle key in expired) RetireAuthoredAudioUplink(port, key);
            if (port.authoredAudioUplinks.Count == 0) return;
            List<AuthoredAudioUplinkEndpoint> endpoints = port.authoredAudioTransportState.authoredAudioEndpoints;
            endpoints.Clear();
            // Framework List.AddRange copies a collection through a temporary array.
            foreach (AuthoredAudioUplinkEndpoint endpoint in port.authoredAudioUplinks.Values) endpoints.Add(endpoint);
            object scope = port.authoredAudioDeliveryLease;
            foreach (AuthoredAudioUplinkEndpoint endpoint in endpoints)
            {
                Peer current;
                if (port.peers.TryGetValue(endpoint.handle, out current) && endpoint.Matches(current))
                    FlushAuthoredAudioAck(port, endpoint.inbox, endpoint.handle);
                if (!object.ReferenceEquals(scope, port.authoredAudioDeliveryLease)) return;
            }
            int start = endpoints.Count == 0 ? 0 : port.authoredAudioTransportState.authoredAudioUplinkRoundRobin % endpoints.Count;
            int budget = port.AuthoredAudioPlaybackBudget;
            for (int i = 0; i < endpoints.Count && budget > 0; i++)
            {
                int used = TickAuthoredAudioUplinkEndpoint(port, endpoints[(start + i) % endpoints.Count], budget);
                if (used > 0) budget -= used;
            }
            port.authoredAudioTransportState.authoredAudioUplinkRoundRobin = endpoints.Count == 0 ? 0 : (start + 1) % endpoints.Count;
        }
        internal int TickAuthoredAudioUplinkEndpoint(TransportPort port, AuthoredAudioUplinkEndpoint endpoint, int budget)
        {
            int processed = 0;
            for (int i = 0; i < port.AuthoredAudioPlaybackHoldBudget && processed < budget; i++)
            {
                byte[] packet;
                if (!endpoint.inbox.TryBorrowHead(out packet)) break;
                Peer current;
                if (!port.peers.TryGetValue(endpoint.handle, out current) || !endpoint.Matches(current)) break;
                AuthoredAudioDeliveryWire.Frame frame;
                if (!AuthoredAudioDeliveryWire.TryRead(packet, port.ProtocolRevision, out frame)
                    || !AuthoredAudioDeliveryWire.IsDelivery(frame.Kind))
                {
                    ulong broken = packet.Length >= 32 ? BitConverter.ToUInt64(packet, 24) : 0UL;
                    if (broken != 0) endpoint.inbox.Retire(endpoint.inbox.Stream, broken);
                    endpoint.relayed.Clear();
                    port.authoredAudioBaselineDebt.RequireBaseline();
                    continue;
                }
                // The uplink carries only this client's own gun/duck channel; the slot is the
                // connection's assignment, never the frame's self-declaration.
                if (frame.Site < 5 || frame.OwnerSlot != endpoint.slot)
                {
                    endpoint.inbox.Retire(endpoint.inbox.Stream, frame.Sequence);
                    endpoint.relayed.Remove(frame.Sequence);
                    port.authoredAudioBaselineDebt.RequireBaseline();
                    continue;
                }
                if (!endpoint.relayed.ContainsKey(frame.Sequence))
                {
                    bool relayed;
                    if (!TryRelayAuthoredAudioFrame(port, endpoint, frame, out relayed)) break;
                    if (!relayed) { // Valid envelope, stale source identity: retire without relay or host playback.
                        endpoint.inbox.Retire(endpoint.inbox.Stream, frame.Sequence); processed++; continue;
                    }
                    endpoint.relayed[frame.Sequence] = true;
                }
                bool consumed;
                bool held = false;
                if (!port.ApplyAuthoredAudioUplinkHead(endpoint, frame, packet, out consumed, out held))
                {
                    // Bounded head retry: a frame that keeps failing at the head is retired after
                    // a bounded number of ticks, together with the bounded lane cleanup, so a
                    // permanently refused frame cannot pin this endpoint forever. Emitters are
                    // recreated on demand, so clearing the lane is safe (only the sound cut is lost).
                    if (endpoint.stalledSequence != frame.Sequence)
                    { endpoint.stalledSequence = frame.Sequence; endpoint.stalledCount = 0; }
                    if (++endpoint.stalledCount <= port.AuthoredAudioPlaybackRetryLimit) break;
                    endpoint.stalledSequence = 0; endpoint.stalledCount = 0;
                    port.ClearAuthoredAudioUplinkLane(endpoint.lane);
                    endpoint.inbox.Retire(endpoint.inbox.Stream, frame.Sequence);
                    endpoint.relayed.Remove(frame.Sequence);
                    port.authoredAudioBaselineDebt.RequireBaseline();
                    processed++;
                    continue;
                }
                if (consumed) { endpoint.stalledSequence = 0; endpoint.stalledCount = 0; }
                if (held) { endpoint.relayed.Remove(frame.Sequence); processed++; continue; }
                if (!consumed) break;
                endpoint.inbox.Retire(endpoint.inbox.Stream, frame.Sequence);
                endpoint.relayed.Remove(frame.Sequence);
                processed++;
            }
            return processed;
        }
        internal bool TryRelayAuthoredAudioFrame(TransportPort port, AuthoredAudioUplinkEndpoint endpoint,
            AuthoredAudioDeliveryWire.Frame frame, out bool relayed)
        {
            relayed = false;
            if(frame.Site==AuthoredAudioDeliveryWire.ProjectileSite) {
                if(!AuthoredAudioDeliveryWire.MatchesProjectileOrigin(frame,endpoint.slot,endpoint.binding)) return false;
                Peer admitted;
                if(!port.remotePlayers.TryGetValue(endpoint.slot,out admitted) || !port.RemoteIdentityAdmitted(endpoint.slot,endpoint.binding,admitted)) return false;
                relayed=port.StageProjectileRelay(endpoint,frame,Time.realtimeSinceStartup); return true;
            }
            AuthoredAudioRelayKey key = new AuthoredAudioRelayKey {
                slot = endpoint.slot, binding = endpoint.binding, owner = frame.OwnerLease, emitter = frame.EmitterLease };
            AuthoredAudioRelayIdentity identity;
            port.authoredAudioRelayLeases.TryGetValue(key, out identity);
            // Slot, binding and both source leases select the mapping, but do not identify the gun tenure.
            // Reject conflicting occupants before handoff can spend another tenure's receiver credit.
            if (identity != null && (identity.frame.OwnerId != frame.OwnerId || identity.frame.Guid != frame.Guid))
                return true; // relayed remains false: consume this head, leave Host and every listener untouched.
            bool inverse = AuthoredAudioPeerDelivery.Inverse(frame);
            if (inverse && identity == null) { relayed = true; return true; }
            bool lifecycle = frame.Kind == AuthoredAudioDeliveryWire.Position || frame.Kind == AuthoredAudioDeliveryWire.End;
            List<AuthoredAudioPeerDelivery> destinations = port.authoredAudioTransportState.authoredAudioDestinations;
            destinations.Clear();
            foreach (KeyValuePair<PeerHandle, AuthoredAudioPeerDelivery> pair in port.authoredAudioPeers)
            {
                if (pair.Key.Equals(endpoint.handle)) continue;
                Peer current;
                if (!port.peers.TryGetValue(pair.Key, out current) || !object.ReferenceEquals(current, pair.Value.connection)
                    || current.originBinding != pair.Value.binding || current.assignedSlot <= 0
                    || current.assignedSlot > port.AuthoredAudioPeerLimit ||
                    (current.lastRx >= port.PeerTimeout && (!inverse || current.lastRx >= port.SessionPeerTimeout(current)))) continue;
                // Position/End follow actual delivery, even if the listener has since moved far away.
                if (lifecycle && (identity == null || !pair.Value.emitters.ContainsKey(identity.emitterLease))) continue;
                if (OutsideAuthoredAudioRange(port, current, frame.Site, frame.Kind, frame.Name, frame.X, frame.Y)) continue;
                destinations.Add(pair.Value);
            }
            if (destinations.Count == 0)
            {
                relayed = true;
                if (frame.Kind == AuthoredAudioDeliveryWire.End) port.authoredAudioRelayLeases.Remove(key);
                return true;
            }
            if (identity == null)
            {
                if (port.authoredAudioRelayLeases.Count >= port.AuthoredAudioLeaseLimit || port.authoredAudioTransportState.authoredAudioNextLease > ulong.MaxValue - 2)
                    return false;
                identity = new AuthoredAudioRelayIdentity {
                    ownerLease = ++port.authoredAudioTransportState.authoredAudioNextLease, emitterLease = ++port.authoredAudioTransportState.authoredAudioNextLease, frame = frame };
                port.authoredAudioRelayLeases.Add(key, identity);
            }
            AuthoredAudioDeliveryWire.Frame outFrame = frame;
            outFrame.OwnerSlot = (byte)endpoint.slot;
            outFrame.OwnerLease = identity.ownerLease;
            outFrame.EmitterLease = identity.emitterLease;
            if (!AuthoredAudioDeliveryWire.ValidEvent(outFrame))
            {
                // A frame whose identity cannot be re-written under the host namespace (stale
                // slot, hand-built peer) is not relayable; drop it instead of stalling the head.
                port.authoredAudioBaselineDebt.RequireBaseline();
                relayed = true;
                return true;
            }
            for(int j=destinations.Count-1;j>=0;j--)
            {
                var peer=destinations[j];
                if(peer.CanHandoff(outFrame) && (peer.emitters.ContainsKey(outFrame.EmitterLease) ||
                    peer.emitters.Count<port.AuthoredAudioPlaybackEmitterLimit))continue;
                destinations.RemoveAt(j);port.authoredAudioBaselineDebt.RequireBaseline();
            }
            List<byte[]> packets = port.authoredAudioTransportState.authoredAudioPackets;
            packets.Clear();
            for (int i = 0; i < destinations.Count; i++)
            {
                AuthoredAudioPeerDelivery peer = destinations[i];
                outFrame.Stream = peer.sender.Stream;
                outFrame.Sequence = peer.sender.NextSequence;
                byte[] packet = AuthoredAudioDeliveryWire.Encode(outFrame, port.ProtocolRevision);
                if (packet == null) return false;
                packets.Add(packet);
            }
            for (int i = 0; i < destinations.Count; i++)
            {
                AuthoredAudioPeerDelivery peer = destinations[i];
                if (!peer.HandoffOrdinary(outFrame,packets[i]))
                    throw new InvalidOperationException("Authored audio uplink relay invariant");
                if (!peer.emitters.ContainsKey(outFrame.EmitterLease))
                    peer.emitters.Add(outFrame.EmitterLease, new AuthoredAudioTrackedEmitter {
                        frame = outFrame, relayed = true, sourceSlot = (byte)endpoint.slot,
                        sourceKind = frame.Site == 6 ? port.AuthoredAudioSourceDuck : port.AuthoredAudioSourceGun });
                else peer.emitters[outFrame.EmitterLease].frame = outFrame;
                if (frame.Kind == AuthoredAudioDeliveryWire.End) peer.emitters.Remove(outFrame.EmitterLease);
            }
            identity.frame = outFrame;
            relayed = true;
            if (frame.Kind == AuthoredAudioDeliveryWire.End) port.authoredAudioRelayLeases.Remove(key);
            return true;
        }
        internal void SendAuthoredAudioRelayEnd(TransportPort port, AuthoredAudioRelayKey key)
        {
            AuthoredAudioRelayIdentity identity;
            if (!port.authoredAudioRelayLeases.TryGetValue(key, out identity)) return;
            AuthoredAudioDeliveryWire.Frame frame = identity.frame;
            frame.Kind = AuthoredAudioDeliveryWire.End;
            frame.OwnerSlot = (byte)key.slot;
            frame.OwnerLease = identity.ownerLease;
            frame.EmitterLease = identity.emitterLease;
            foreach (AuthoredAudioPeerDelivery peer in port.authoredAudioPeers.Values)
            {
                AuthoredAudioTrackedEmitter tracked;
                if (!peer.emitters.TryGetValue(identity.emitterLease, out tracked)) continue;
                if (!peer.sender.CanEnqueue && peer.ordinary.Count == 0)
                {
                    tracked.frame = frame;
                    peer.lifecycle.Enqueue(identity.emitterLease);
                    continue;
                }
                frame.Stream = peer.sender.Stream;
                frame.Sequence = peer.sender.NextSequence;
                if (!peer.HandoffOrdinary(frame, AuthoredAudioDeliveryWire.Encode(frame, port.ProtocolRevision))) {
                    tracked.frame = frame;
                    peer.lifecycle.Enqueue(identity.emitterLease);
                    continue;
                }
                peer.emitters.Remove(identity.emitterLease);
            }
        }

        // #250: connection authority, send/relay, native emitters and diagnostics stay with the plugin.
    }
}
