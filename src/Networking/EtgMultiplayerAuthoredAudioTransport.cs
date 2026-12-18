using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : PlayerImpactAudioRuntime.IPlayback
    {
        private const int AuthoredAudioPeerLimit = 3, AuthoredAudioLeaseLimit = 2048;
        // 死亡当帧租约的宽限秒数。与 #368 死亡表同量级（8 s）取 1 s：只需要覆盖
        // 「同一帧捕获、同一帧或下一帧发出」这一小段，不需要跟着死亡演出走。
        private const float AuthoredAudioDyingGraceSeconds = 1f;
        private const float AuthoredAudioLeasePruneInterval = 0.2f;
        private struct AuthoredAudioPositionTracker
        {
            private float nextPositionAt, nextActivityAt;
            private bool dormant;

            internal void Observe(float now)
            {
                nextActivityAt = now + 1f;
                dormant = false;
            }

            internal bool Poll(float now, GameObject emitter)
            {
                if (dormant || now < nextPositionAt) return false;
                nextPositionAt = now + 0.1f;
                if (now >= nextActivityAt)
                {
                    uint count = 0;
                    if (AkSoundEngine.GetPlayingIDsFromGameObject(emitter, ref count, null) == AKRESULT.AK_Success)
                        dormant = count == 0;
                    nextActivityAt = now + 0.5f;
                }
                return !dormant;
            }

            internal static bool Moved(AuthoredAudioDeliveryWire.Frame frame, Vector3 position)
            {
                float dx = position.x - frame.X, dy = position.y - frame.Y;
                return dx * dx + dy * dy >= 0.25f * 0.25f;
            }
        }
        private sealed class AuthoredAudioPeerDelivery
        {
            internal Peer connection;
            internal uint binding;
            internal AuthoredAudioDeliverySender sender;
            internal readonly Dictionary<ulong, AuthoredAudioTrackedEmitter> emitters
                = new Dictionary<ulong, AuthoredAudioTrackedEmitter>();
            internal readonly Queue<ulong> lifecycle = new Queue<ulong>();
        }
        private sealed class AuthoredAudioTrackedEmitter
        {
            internal AuthoredAudioDeliveryWire.Frame frame;
            internal AuthoredAudioPositionTracker position;
            internal AuthoredAudioEnemyOwner owner;
            internal AuthoredAudioEmitterOwner emitter;
            // #220: Site 5/6 entries track a gun tenure instead of an enemy roster entry.
            // Relayed entries belong to another machine's stream and only reserve a receiver
            // emitter slot; their Position/End frames are forwarded, never generated here.
            internal byte sourceKind;
            internal AuthoredAudioGunSource gun;
            internal bool relayed;
            internal byte sourceSlot;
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
            internal AuthoredAudioGunSource gun;
            // 死亡当帧的租约宽限到什么时候（`unscaledTime`）。0 = 不适用（活体或非敌人）。
            // 见 `PruneAuthoredAudioLeaseIdentities` 的说明：没有这个界限，一局里死掉的每一个敌人
            // 都会把租约永久留在表里，直到吃满 `AuthoredAudioLeaseLimit`（2048）而拒绝此后所有音效。
            internal float dyingUntil;
        }
        // Host relay: the source's (slot, binding, ownerLease, emitterLease) identity maps onto
        // host-namespace wire ids so relayed frames never collide with the host's own leases.
        private struct AuthoredAudioRelayKey : IEquatable<AuthoredAudioRelayKey>
        {
            internal int slot;
            internal uint binding;
            internal ulong owner, emitter;
            public bool Equals(AuthoredAudioRelayKey other)
            { return slot == other.slot && binding == other.binding && owner == other.owner && emitter == other.emitter; }
            public override bool Equals(object other)
            { return other is AuthoredAudioRelayKey && Equals((AuthoredAudioRelayKey)other); }
            public override int GetHashCode()
            { return slot * 397 ^ (int)binding ^ (int)owner ^ ((int)(owner >> 32) << 1) ^ (int)emitter ^ ((int)(emitter >> 32) << 2); }
        }
        private sealed class AuthoredAudioRelayIdentity
        {
            internal ulong ownerLease, emitterLease;
            internal AuthoredAudioDeliveryWire.Frame frame;
        }
        private sealed class AuthoredAudioUplinkEndpoint
        {
            internal PeerHandle handle;
            internal Peer connection;
            internal int slot;
            internal uint binding;
            internal readonly AuthoredAudioDeliveryInbox inbox = new AuthoredAudioDeliveryInbox();
            internal readonly Dictionary<ulong, bool> relayed = new Dictionary<ulong, bool>();
            internal readonly AuthoredAudioUplinkLane lane = new AuthoredAudioUplinkLane();
            internal ulong stalledSequence;
            internal int stalledCount;

            // A retained seat can be rebound in place, with the same Peer and handle.
            internal bool Matches(Peer peer)
            {
                return object.ReferenceEquals(connection, peer) && slot == peer.assignedSlot && binding == peer.originBinding;
            }
        }
        private sealed class AuthoredAudioUplinkTracked
        {
            internal AuthoredAudioDeliveryWire.Frame frame;
            internal AuthoredAudioGunSource gun;
            internal GameObject emitter;
            internal AuthoredAudioPositionTracker position;
        }
        private readonly Dictionary<PeerHandle, AuthoredAudioPeerDelivery> authoredAudioPeers
            = new Dictionary<PeerHandle, AuthoredAudioPeerDelivery>();
        private readonly Dictionary<object, AuthoredAudioLeaseIdentity> authoredAudioOwnerIds
            = new Dictionary<object, AuthoredAudioLeaseIdentity>();
        private readonly Dictionary<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity> authoredAudioEmitterIds
            = new Dictionary<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity>();
        private readonly Dictionary<object, AuthoredAudioLeaseIdentity> authoredAudioGunOwnerIds
            = new Dictionary<object, AuthoredAudioLeaseIdentity>();
        private readonly Dictionary<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity> authoredAudioGunEmitterIds
            = new Dictionary<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity>();
        private bool authoredAudioSackEnabled = false;
        private readonly AuthoredAudioDeliveryInbox authoredAudioInbox = new AuthoredAudioDeliveryInbox();
        private sealed class AuthoredAudioBaselineDebtCore
        {
            private bool authoredAudioDeliveryNeedsBaseline;
            internal bool NeedsBaseline { get { return authoredAudioDeliveryNeedsBaseline; } }

            internal void RequireBaseline() { authoredAudioDeliveryNeedsBaseline = true; }
            internal void ObserveSource(bool needsBaseline)
            {
                if (needsBaseline) RequireBaseline();
            }
        }

        private readonly AuthoredAudioBaselineDebtCore authoredAudioBaselineDebt = new AuthoredAudioBaselineDebtCore();
        private bool authoredAudioHostDeliveryBusy;
        private Guid authoredAudioDeliveryWire;
        private uint authoredAudioDeliveryEpoch;
        private object authoredAudioDeliveryCaptureLease;
        private object authoredAudioDeliveryLease = new object();
        // #220 host: one bounded uplink inbox per connected client, relayed atomically to the
        // other peers and then watched by the host's own local playback lane.
        private readonly Dictionary<PeerHandle, AuthoredAudioUplinkEndpoint> authoredAudioUplinks
            = new Dictionary<PeerHandle, AuthoredAudioUplinkEndpoint>();
        private readonly Dictionary<AuthoredAudioRelayKey, AuthoredAudioRelayIdentity> authoredAudioRelayLeases
            = new Dictionary<AuthoredAudioRelayKey, AuthoredAudioRelayIdentity>();
        // #220 client: one bounded uplink sender to the host.
        private AuthoredAudioDeliverySender authoredAudioUplinkSender;
        private readonly Dictionary<object, AuthoredAudioUplinkTracked> authoredAudioUplinkTracked
            = new Dictionary<object, AuthoredAudioUplinkTracked>();

        private sealed class AuthoredAudioTransportState
        {
            internal ulong authoredAudioNextStream, authoredAudioNextLease;
            internal float authoredAudioLeasePruneAt;
            internal bool authoredAudioDeliveryScopeSet, authoredAudioDeliveryClient;
            internal int authoredAudioDeliveryFloor;
            internal PeerHandle authoredAudioDeliveryHost;
            internal int authoredAudioUplinkRoundRobin;
            internal bool authoredAudioUplinkScopeSet;
            internal Guid authoredAudioUplinkWire;
            internal uint authoredAudioUplinkEpoch;
            internal int authoredAudioUplinkFloor, authoredAudioUplinkSlot;
            internal PeerHandle authoredAudioUplinkHost;
            internal readonly Queue<object> authoredAudioUplinkLifecycle = new Queue<object>();
            internal readonly List<PeerHandle> authoredAudioExpiredPeers = new List<PeerHandle>(AuthoredAudioPeerLimit);
            internal readonly List<AuthoredAudioPeerDelivery> authoredAudioDestinations = new List<AuthoredAudioPeerDelivery>(AuthoredAudioPeerLimit);
            internal readonly List<byte[]> authoredAudioPackets = new List<byte[]>(AuthoredAudioPeerLimit);
            internal readonly List<AuthoredAudioPeerDelivery> authoredAudioSendPeers = new List<AuthoredAudioPeerDelivery>(AuthoredAudioPeerLimit);
            internal readonly List<object> authoredAudioExpiredOwners = new List<object>();
            internal readonly List<AuthoredAudioEmitterKey> authoredAudioExpiredEmitters = new List<AuthoredAudioEmitterKey>();
            internal readonly List<AuthoredAudioUplinkEndpoint> authoredAudioEndpoints = new List<AuthoredAudioUplinkEndpoint>(AuthoredAudioPeerLimit);
            internal readonly List<AuthoredAudioRelayKey> authoredAudioRetiredRelays = new List<AuthoredAudioRelayKey>();
        }

        private readonly AuthoredAudioTransportState authoredAudioTransportState = new AuthoredAudioTransportState();


        private void ClearAuthoredAudioTransport()
        {
            authoredAudioPeers.Clear(); authoredAudioOwnerIds.Clear(); authoredAudioEmitterIds.Clear();
            authoredAudioGunOwnerIds.Clear(); authoredAudioGunEmitterIds.Clear();
            authoredAudioTransportState.authoredAudioLeasePruneAt = 0f;
            ClearAuthoredAudioUplinks();
            ClearAuthoredAudioUplinkSend();
            authoredAudioInbox.Clear();
            authoredAudioTransportState.authoredAudioDeliveryScopeSet = false;
            authoredAudioDeliveryLease = new object();
            authoredAudioDeliveryCaptureLease = null;
            authoredAudioBaselineDebt.RequireBaseline();
            ClearAuthoredAudioPlayback();
        }
        private bool EnsureAuthoredAudioDeliveryScope()
        {
            int floor = IsClient ? myFloor : hostFloorCounter;
            if (!object.ReferenceEquals(Instance, this) || !sessionStarted || (!IsClient && !hosting)
                || sessionEpoch == 0 || floor <= 0 || wireSessionId == Guid.Empty
                || (!IsClient && CaptureAuthoredAudioOrigin().plugin == null))
            {
                if (authoredAudioTransportState.authoredAudioDeliveryScopeSet || authoredAudioTransportState.authoredAudioUplinkScopeSet) ClearAuthoredAudioTransport();
                else
                {
                    authoredAudioBaselineDebt.RequireBaseline();
                    DrainAuthoredAudioPlaybackCleanup();
                }
                return false;
            }
            if (authoredAudioTransportState.authoredAudioDeliveryScopeSet && (authoredAudioTransportState.authoredAudioDeliveryClient != IsClient
                || authoredAudioDeliveryWire != wireSessionId || authoredAudioDeliveryEpoch != sessionEpoch
                || authoredAudioTransportState.authoredAudioDeliveryFloor != floor || (IsClient && !authoredAudioTransportState.authoredAudioDeliveryHost.Equals(manualPeer))
                || (!IsClient && !object.ReferenceEquals(authoredAudioDeliveryCaptureLease, authoredAudioCaptureLease))))
                ClearAuthoredAudioTransport();
            authoredAudioTransportState.authoredAudioDeliveryScopeSet = true;
            authoredAudioTransportState.authoredAudioDeliveryClient = IsClient;
            authoredAudioDeliveryWire = wireSessionId;
            authoredAudioDeliveryEpoch = sessionEpoch;
            authoredAudioTransportState.authoredAudioDeliveryFloor = floor;
            authoredAudioTransportState.authoredAudioDeliveryHost = manualPeer;
            authoredAudioDeliveryCaptureLease = authoredAudioCaptureLease;
            return true;
        }
        private void TickAuthoredAudioTransport()
        {
            bool ready = EnsureAuthoredAudioDeliveryScope();
            DrainAuthoredAudioPlaybackCleanup();
            if (!ready) return;
            AuthoredAudioValidateGunTenures();
            if (IsClient)
            {
                FlushAuthoredAudioAck(authoredAudioInbox, manualPeer);
                TickAuthoredAudioPlayback(); TickAuthoredAudioUplinkSend(); return;
            }
            if (authoredAudioHostDeliveryBusy) return;
            authoredAudioHostDeliveryBusy = true;
            try
            {
                TickAuthoredAudioHostDelivery();
                TickAuthoredAudioUplinkEndpoints();
            }
            finally
            {
                authoredAudioTransportState.authoredAudioExpiredPeers.Clear();
                authoredAudioTransportState.authoredAudioDestinations.Clear();
                authoredAudioTransportState.authoredAudioPackets.Clear();
                authoredAudioTransportState.authoredAudioSendPeers.Clear();
                authoredAudioTransportState.authoredAudioEndpoints.Clear();
                authoredAudioTransportState.authoredAudioRetiredRelays.Clear();
                authoredAudioHostDeliveryBusy = false;
            }
        }
        private bool OutsideAuthoredAudioRange(Peer destination, byte site, byte kind, string name, float x, float y)
        {
            // EtG 2.1.9: Gun.ShootSingleProjectile posts this one-shot on the gun itself.
            // SFX IncludedEvents gives it 60 Wwise units, not a radius for gun sounds in general.
            if (site != 5 || kind != AuthoredAudioDeliveryWire.Event || name != "Play_WPN_duelingpistol_impact_01") return false;
            Peer listener;
            if (!remotePlayers.TryGetValue(destination.assignedSlot, out listener)
                || !RemoteIdentityAdmitted(destination.assignedSlot, destination.originBinding, listener)
                || !listener.hasPos || listener.floor != hostFloorCounter || !listener.roomFootprint.Present) return false;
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

        private void TickAuthoredAudioHostDelivery()
        {
            object scope = authoredAudioDeliveryLease;
            List<PeerHandle> expired = authoredAudioTransportState.authoredAudioExpiredPeers;
            expired.Clear();
            foreach (KeyValuePair<PeerHandle, AuthoredAudioPeerDelivery> pair in authoredAudioPeers)
            {
                Peer current;
                if (!peers.TryGetValue(pair.Key, out current) || !object.ReferenceEquals(current, pair.Value.connection)
                    || current.originBinding != pair.Value.binding || current.assignedSlot <= 0
                    || current.assignedSlot > AuthoredAudioPeerLimit || current.lastRx > PeerTimeout)
                    expired.Add(pair.Key);
            }
            foreach (PeerHandle key in expired)
            { authoredAudioPeers.Remove(key); authoredAudioBaselineDebt.RequireBaseline(); }
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                if (pair.Value.assignedSlot <= 0 || pair.Value.assignedSlot > AuthoredAudioPeerLimit
                    || pair.Value.lastRx > PeerTimeout || authoredAudioPeers.ContainsKey(pair.Key)) continue;
                if (authoredAudioPeers.Count >= AuthoredAudioPeerLimit || authoredAudioTransportState.authoredAudioNextStream == ulong.MaxValue)
                { authoredAudioBaselineDebt.RequireBaseline(); continue; }
                authoredAudioPeers.Add(pair.Key, new AuthoredAudioPeerDelivery {
                    connection = pair.Value, binding = pair.Value.originBinding,
                    sender = new AuthoredAudioDeliverySender(++authoredAudioTransportState.authoredAudioNextStream, ProtocolRevision, authoredAudioSackEnabled) });
                authoredAudioBaselineDebt.RequireBaseline();
            }
            PruneAuthoredAudioLeaseIdentities();
            authoredAudioBaselineDebt.ObserveSource(authoredAudioJournal.NeedsBaseline);
            foreach (AuthoredAudioPeerDelivery peer in authoredAudioPeers.Values)
                TickAuthoredAudioEmitterLifecycle(peer);
            // Native callbacks can reenter the update loop while an earlier invocation is reserved.
            if (!authoredAudioPostScope.HasPostsInFlight)
                for (int i = 0; i < 32; i++)
                {
                    ulong sequence;
                    AuthoredAudioObservation observation;
                    if (!authoredAudioJournal.TryPeek(out sequence, out observation)) break;
                    if (!AuthoredAudioObservationCurrent(observation)
                        || authoredAudioPeers.Count == 0)
                    {
                        authoredAudioBaselineDebt.RequireBaseline();
                        authoredAudioJournal.Acknowledge(sequence);
                        continue;
                    }
                    bool room = true;
                    List<AuthoredAudioPeerDelivery> destinations = authoredAudioTransportState.authoredAudioDestinations;
                    destinations.Clear();
                    foreach (AuthoredAudioPeerDelivery peer in authoredAudioPeers.Values)
                    {
                        if (OutsideAuthoredAudioRange(peer.connection, observation.site, observation.frameKind,
                            observation.eventName, observation.x, observation.y)) continue;
                        destinations.Add(peer);
                        if (!peer.sender.CanEnqueue) room = false;
                    }
                    if (!room) break;
                    if (destinations.Count == 0) { authoredAudioJournal.Acknowledge(sequence); continue; }
                    AuthoredAudioDeliveryWire.Frame frame;
                    if (!TryMakeAuthoredAudioDelivery(observation, out frame))
                    {
                        authoredAudioBaselineDebt.RequireBaseline();
                        authoredAudioJournal.Acknowledge(sequence);
                        continue;
                    }
                    foreach (AuthoredAudioPeerDelivery peer in destinations)
                        if (!peer.emitters.ContainsKey(frame.EmitterLease)
                            && peer.emitters.Count >= AuthoredAudioPlaybackEmitterLimit) room = false;
                    if (!room) break;
                    // Prepare every destination's immutable bytes before committing any handoff.
                    List<byte[]> packets = authoredAudioTransportState.authoredAudioPackets;
                    packets.Clear();
                    foreach (AuthoredAudioPeerDelivery peer in destinations)
                    {
                        frame.Stream = peer.sender.Stream; frame.Sequence = peer.sender.NextSequence;
                        packets.Add(AuthoredAudioDeliveryWire.Encode(frame, ProtocolRevision));
                    }
                    for (int p = 0; p < destinations.Count; p++)
                    {
                        AuthoredAudioPeerDelivery peer = destinations[p];
                        if (!peer.sender.EnqueueOwned(packets[p]))
                            throw new InvalidOperationException("Authored audio atomic handoff invariant");
                        AuthoredAudioTrackedEmitter tracked;
                        if (!peer.emitters.TryGetValue(frame.EmitterLease, out tracked))
                        {
                            tracked = new AuthoredAudioTrackedEmitter();
                            peer.emitters.Add(frame.EmitterLease, tracked);
                            peer.lifecycle.Enqueue(frame.EmitterLease);
                        }
                        else if (observation.sourceKind == AuthoredAudioSourceDuck
                            && tracked.sourceKind == AuthoredAudioSourceGun) continue;
                        tracked.frame = frame; tracked.owner = observation.owner; tracked.emitter = observation.emitterOwner;
                        tracked.sourceKind = observation.sourceKind; tracked.gun = observation.gunSource;
                        tracked.position.Observe(Time.realtimeSinceStartup);
                    }
                    if (observation.sourceKind == AuthoredAudioSourceEnemy)
                    {
                        authoredAudioOwnerIds[observation.owner.lease].owner = observation.owner;
                        AuthoredAudioLeaseIdentity identity = authoredAudioEmitterIds[new AuthoredAudioEmitterKey {
                            owner = observation.owner.lease, emitter = observation.emitterOwner.lease }];
                        identity.owner = observation.owner;
                        identity.emitter = observation.emitterOwner;
                    }
                    authoredAudioJournal.Acknowledge(sequence);
                }
            float now = Time.realtimeSinceStartup;
            authoredAudioTransportState.authoredAudioDestinations.Clear();
            authoredAudioTransportState.authoredAudioPackets.Clear();
            authoredAudioTransportState.authoredAudioSendPeers.Clear();
            foreach (AuthoredAudioPeerDelivery peer in authoredAudioPeers.Values) authoredAudioTransportState.authoredAudioSendPeers.Add(peer);
            foreach (AuthoredAudioPeerDelivery peer in authoredAudioTransportState.authoredAudioSendPeers)
                for (int i = 0; i < 8; i++)
                {
                    if (!TryFlushAuthoredAudioPacket(peer.sender, peer.connection.handle, now)) break;
                    if (!EnsureAuthoredAudioDeliveryScope() || IsClient
                        || !object.ReferenceEquals(scope, authoredAudioDeliveryLease)) return;
                    Peer current;
                    if (!peers.TryGetValue(peer.connection.handle, out current)
                        || !object.ReferenceEquals(current, peer.connection) || current.originBinding != peer.binding) break;
                }
        }
        private bool TryFlushAuthoredAudioPacket(AuthoredAudioDeliverySender sender, PeerHandle target, float now)
        {
            ulong sequence; byte[] packet;
            if (!sender.TryBeginSend(now, out sequence, out packet)) return false;
            bool sent = false;
            try { sent = TrySendWorldPacketToPeer(packet, target) == SendResult.Sent; }
            finally { sender.Sent(sequence, now, sent); }
            return true;
        }
        private void TickAuthoredAudioEmitterLifecycle(AuthoredAudioPeerDelivery peer)
        {
            float now = Time.realtimeSinceStartup;
            int budget = Math.Min(32, peer.lifecycle.Count);
            for (int i = 0; i < budget; i++)
            {
                if (!peer.sender.CanEnqueue) break;
                ulong id = peer.lifecycle.Dequeue();
                AuthoredAudioTrackedEmitter tracked;
                if (!peer.emitters.TryGetValue(id, out tracked)) continue;
                AuthoredAudioDeliveryWire.Frame frame = tracked.frame;
                bool ended, changed;
                if (tracked.sourceKind == AuthoredAudioSourceEnemy)
                {
                    ended = !AuthoredAudioEnemyOwnerCurrent(tracked.owner, tracked.owner.source, tracked.owner.site)
                        || !AuthoredAudioEmitterOwnerCurrent(tracked.emitter, tracked.emitter.emitter);
                    changed = ended;
                    if (!ended)
                    {
                        // Newer sampled positions must not overtake reserved or undelivered events.
                        if (authoredAudioPostScope.HasPostsInFlight || authoredAudioJournal.Count != 0)
                        { peer.lifecycle.Enqueue(id); continue; }
                        try
                        {
                            if (!tracked.position.Poll(now, tracked.emitter.emitter))
                            { peer.lifecycle.Enqueue(id); continue; }
                            Vector3 position = tracked.emitter.emitter.transform.position;
                            if (!AuthoredAudioDeliveryWire.Finite(position.x) || !AuthoredAudioDeliveryWire.Finite(position.y)
                                || !AuthoredAudioDeliveryWire.Finite(position.z))
                            { authoredAudioBaselineDebt.RequireBaseline(); peer.lifecycle.Enqueue(id); continue; }
                            changed = AuthoredAudioPositionTracker.Moved(frame, position);
                            if (changed)
                            {
                                frame.X = position.x; frame.Y = position.y; frame.Z = position.z;
                                frame.Kind = AuthoredAudioDeliveryWire.Position;
                            }
                        }
                        catch
                        { authoredAudioBaselineDebt.RequireBaseline(); peer.lifecycle.Enqueue(id); continue; }
                    }
                }
                else
                {
                    ended = tracked.relayed || !AuthoredAudioGunSourceCurrent(tracked.gun);
                    changed = ended;
                    if (!ended && tracked.sourceKind != AuthoredAudioSourceDuck)
                    {
                        if (authoredAudioPostScope.HasPostsInFlight || authoredAudioJournal.Count != 0)
                        { peer.lifecycle.Enqueue(id); continue; }
                        GameObject gunObject = AuthoredAudioGunObject(tracked.gun.gun);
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
                                { authoredAudioBaselineDebt.RequireBaseline(); peer.lifecycle.Enqueue(id); continue; }
                                changed = AuthoredAudioPositionTracker.Moved(frame, position);
                                if (changed)
                                {
                                    frame.X = position.x; frame.Y = position.y; frame.Z = position.z;
                                    frame.Kind = AuthoredAudioDeliveryWire.Position;
                                }
                            }
                            catch
                            { authoredAudioBaselineDebt.RequireBaseline(); peer.lifecycle.Enqueue(id); continue; }
                        }
                    }
                }
                if (ended) changed = true;
                if (changed)
                {
                    // Metadata identifies the last captured event; no event is reposted by these frames.
                    frame.Kind = ended ? AuthoredAudioDeliveryWire.End : AuthoredAudioDeliveryWire.Position;
                    frame.Stream = peer.sender.Stream; frame.Sequence = peer.sender.NextSequence;
                    if (!peer.sender.EnqueueOwned(AuthoredAudioDeliveryWire.Encode(frame, ProtocolRevision)))
                        throw new InvalidOperationException("Authored audio lifecycle handoff invariant");
                    tracked.frame = frame;
                }
                if (ended)
                {
                    peer.emitters.Remove(id);
                    if (tracked.sourceKind == AuthoredAudioSourceEnemy)
                    {
                        AuthoredAudioEmitterKey key = new AuthoredAudioEmitterKey {
                            owner = tracked.owner.lease, emitter = tracked.emitter.lease };
                        AuthoredAudioLeaseIdentity identity;
                        if (authoredAudioEmitterIds.TryGetValue(key, out identity) && identity.id == id)
                            authoredAudioEmitterIds.Remove(key);
                    }
                }
                else peer.lifecycle.Enqueue(id);
            }
        }
        private bool TryMakeAuthoredAudioDelivery(AuthoredAudioObservation observation, out AuthoredAudioDeliveryWire.Frame frame)
        {
            frame = new AuthoredAudioDeliveryWire.Frame { Kind = observation.frameKind == AuthoredAudioDeliveryWire.Switch ? AuthoredAudioDeliveryWire.Switch : AuthoredAudioDeliveryWire.Event,
                CaptureSequence = observation.sequence, OwnerId = (ushort)observation.owner.id, Site = observation.site,
                CreatedMs = observation.createdMs, Guid = observation.owner.guid, Name = observation.eventName,
                X = observation.x, Y = observation.y, Z = observation.z };
            if (!observation.positionKnown) return false;
            AuthoredAudioLeaseIdentity owner, emitter;
            if (observation.sourceKind == AuthoredAudioSourceEnemy)
            {
                if (!authoredAudioOwnerIds.TryGetValue(observation.owner.lease, out owner))
                {
                    if (authoredAudioOwnerIds.Count >= AuthoredAudioLeaseLimit || authoredAudioTransportState.authoredAudioNextLease == ulong.MaxValue) return false;
                    owner = new AuthoredAudioLeaseIdentity { id = ++authoredAudioTransportState.authoredAudioNextLease, owner = observation.owner };
                    authoredAudioOwnerIds.Add(observation.owner.lease, owner);
                }
                AuthoredAudioEmitterKey emitterKey = new AuthoredAudioEmitterKey {
                    owner = observation.owner.lease, emitter = observation.emitterOwner.lease };
                if (authoredAudioEmitterIds.TryGetValue(emitterKey, out emitter)
                    && (!object.ReferenceEquals(emitter.owner.source, observation.owner.source)
                        || emitter.owner.site != observation.owner.site
                        || !object.ReferenceEquals(emitter.owner.sourceParent, observation.owner.sourceParent)
                        || emitter.owner.childSlot != observation.owner.childSlot)
                    && !AuthoredAudioEnemyOwnerCurrent(emitter.owner, emitter.owner.source, emitter.owner.site))
                {
                    authoredAudioEmitterIds.Remove(emitterKey);
                    emitter = null;
                }
                if (emitter == null)
                {
                    if (authoredAudioEmitterIds.Count >= AuthoredAudioLeaseLimit || authoredAudioTransportState.authoredAudioNextLease == ulong.MaxValue) return false;
                    emitter = new AuthoredAudioLeaseIdentity { id = ++authoredAudioTransportState.authoredAudioNextLease,
                        owner = observation.owner, emitter = observation.emitterOwner };
                    authoredAudioEmitterIds.Add(emitterKey, emitter);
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
                if (!authoredAudioGunOwnerIds.TryGetValue(observation.gunSource.ownerLease, out owner))
                {
                    if (authoredAudioGunOwnerIds.Count >= AuthoredAudioLeaseLimit || authoredAudioTransportState.authoredAudioNextLease == ulong.MaxValue) return false;
                    owner = new AuthoredAudioLeaseIdentity { id = ++authoredAudioTransportState.authoredAudioNextLease, gun = observation.gunSource };
                    authoredAudioGunOwnerIds.Add(observation.gunSource.ownerLease, owner);
                }
                AuthoredAudioEmitterKey emitterKey = new AuthoredAudioEmitterKey {
                    owner = observation.gunSource.ownerLease, emitter = observation.gunSource.emitterLease };
                if (!authoredAudioGunEmitterIds.TryGetValue(emitterKey, out emitter))
                {
                    if (authoredAudioGunEmitterIds.Count >= AuthoredAudioLeaseLimit || authoredAudioTransportState.authoredAudioNextLease == ulong.MaxValue) return false;
                    emitter = new AuthoredAudioLeaseIdentity { id = ++authoredAudioTransportState.authoredAudioNextLease, gun = observation.gunSource };
                    authoredAudioGunEmitterIds.Add(emitterKey, emitter);
                }
            }
            frame.OwnerLease = owner.id; frame.EmitterLease = emitter.id;
            return AuthoredAudioDeliveryWire.ValidEvent(frame);
        }
        private void PruneAuthoredAudioLeaseIdentities()
        {
            float now = Time.realtimeSinceStartup;
            if (now < authoredAudioTransportState.authoredAudioLeasePruneAt) return;
            authoredAudioTransportState.authoredAudioLeasePruneAt = now + AuthoredAudioLeasePruneInterval;
            float unscaledNow = Time.unscaledTime;
            List<object> expired = authoredAudioTransportState.authoredAudioExpiredOwners;
            expired.Clear();
            foreach (KeyValuePair<object, AuthoredAudioLeaseIdentity> pair in authoredAudioOwnerIds)
            {
                AuthoredAudioEnemyOwner owner = pair.Value.owner;
                EnemyState current;
                // 死亡当帧（见 `AuthoredAudioEnemyOwnerCurrent` 的同一条说明）：这具身体已经不在
                // `enemyStates` 里，但它是死了、不是退役，它的租约要留到这一帧的音效发出去。
                // 宽限必须有界：没有 `dyingUntil` 的话，一局里每一具死掉的敌人都会永久占一个槽位，
                // 直到吃满 `AuthoredAudioLeaseLimit`（2048）而拒绝此后所有敌人音效。
                if (owner.actor != null && owner.floor == hostFloorCounter && owner.state != null
                    && object.ReferenceEquals(owner.state.actor, owner.actor)
                    && owner.actor.healthHaver != null && owner.actor.healthHaver.IsDead
                    && !enemyStates.ContainsKey(owner.id))
                {
                    if (pair.Value.dyingUntil <= 0f) pair.Value.dyingUntil = unscaledNow + AuthoredAudioDyingGraceSeconds;
                    if (unscaledNow <= pair.Value.dyingUntil) continue;
                    expired.Add(pair.Key);
                    continue;
                }
                if (owner.actor == null || owner.actor.CompanionOwner != null || owner.floor != hostFloorCounter
                    || !enemyStates.TryGetValue(owner.id, out current) || !object.ReferenceEquals(current, owner.state)
                    || !object.ReferenceEquals(current.actor, owner.actor) || !object.ReferenceEquals(current.authoredAudioLease, pair.Key))
                    expired.Add(pair.Key);
            }
            foreach (object key in expired) authoredAudioOwnerIds.Remove(key);
            List<AuthoredAudioEmitterKey> expiredEmitters = authoredAudioTransportState.authoredAudioExpiredEmitters;
            expiredEmitters.Clear();
            foreach (KeyValuePair<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity> pair in authoredAudioEmitterIds)
                if (!AuthoredAudioEnemyOwnerCurrent(pair.Value.owner, pair.Value.owner.source, pair.Value.owner.site)
                    || !AuthoredAudioEmitterOwnerCurrent(pair.Value.emitter, pair.Value.emitter.emitter))
                    expiredEmitters.Add(pair.Key);
            foreach (AuthoredAudioEmitterKey key in expiredEmitters) authoredAudioEmitterIds.Remove(key);
            List<object> expiredGuns = authoredAudioTransportState.authoredAudioExpiredOwners;
            expiredGuns.Clear();
            foreach (KeyValuePair<object, AuthoredAudioLeaseIdentity> pair in authoredAudioGunOwnerIds)
                if (!AuthoredAudioGunSourceCurrent(pair.Value.gun)) expiredGuns.Add(pair.Key);
            foreach (object key in expiredGuns) authoredAudioGunOwnerIds.Remove(key);
            List<AuthoredAudioEmitterKey> expiredGunEmitters = authoredAudioTransportState.authoredAudioExpiredEmitters;
            expiredGunEmitters.Clear();
            foreach (KeyValuePair<AuthoredAudioEmitterKey, AuthoredAudioLeaseIdentity> pair in authoredAudioGunEmitterIds)
                if (!AuthoredAudioGunSourceCurrent(pair.Value.gun)) expiredGunEmitters.Add(pair.Key);
            foreach (AuthoredAudioEmitterKey key in expiredGunEmitters) authoredAudioGunEmitterIds.Remove(key);
            expiredGuns.Clear();
            expiredGunEmitters.Clear();
        }
        private void HandleAuthoredAudioDelivery(byte[] packet)
        {
            if (!IsClient || !EnsureAuthoredAudioDeliveryScope()) return;
            ulong sequence;
            ulong oldStream = authoredAudioInbox.Stream;
            object scope = authoredAudioDeliveryLease;
            // Event 0xBF is copied out of the datagram, never a borrowed envelope buffer.
            if (authoredAudioInbox.ReceiveNegotiated(packet, ProtocolRevision, authoredAudioSackEnabled, out sequence))
            {
                ulong acceptedStream = authoredAudioInbox.Stream;
                if (oldStream != authoredAudioInbox.Stream) ClearAuthoredAudioPlayback();
                if (EnsureAuthoredAudioDeliveryScope() && IsClient
                    && object.ReferenceEquals(scope, authoredAudioDeliveryLease)
                    && acceptedStream == authoredAudioInbox.Stream)
                    TrySendAuthoredAudioAck(authoredAudioInbox, sequence, manualPeer);
            }
            authoredAudioBaselineDebt.ObserveSource(authoredAudioInbox.NeedsBaseline);
        }
        private void FlushAuthoredAudioAck(AuthoredAudioDeliveryInbox inbox, PeerHandle target)
        {
            byte[] ack;
            if (!inbox.TryTakeAck(Time.frameCount, ProtocolRevision, out ack)) return;
            ulong stream = inbox.Stream;
            object scope = authoredAudioDeliveryLease;
            bool sent = false;
            try { sent = TrySendWorldPacketToPeer(ack, target) == SendResult.Sent; }
            finally
            {
                if (!sent && object.ReferenceEquals(scope, authoredAudioDeliveryLease)) inbox.RetryAck(stream);
            }
        }
        private void TrySendAuthoredAudioAck(AuthoredAudioDeliveryInbox inbox, ulong sequence, PeerHandle target)
        {
            int frame = Time.frameCount;
            byte[] ack;
            if (!inbox.TryTakeSingleAck(frame, sequence, ProtocolRevision, out ack)) return;
            ulong stream = inbox.Stream;
            object scope = authoredAudioDeliveryLease;
            bool sent = false;
            try { sent = TrySendWorldPacketToPeer(ack, target) == SendResult.Sent; }
            finally
            {
                if (!sent && object.ReferenceEquals(scope, authoredAudioDeliveryLease))
                    inbox.UnmarkAck(stream, frame, sequence);
            }
        }
        private void HandleAuthoredAudioDeliveryAck(byte[] packet, Peer connection)
        {
            if (IsClient || connection == null || !EnsureAuthoredAudioDeliveryScope()) return;
            AuthoredAudioPeerDelivery peer;
            Peer current;
            if (!peers.TryGetValue(connection.handle, out current) || !object.ReferenceEquals(current, connection)
                || !authoredAudioPeers.TryGetValue(connection.handle, out peer)
                || !object.ReferenceEquals(peer.connection, connection) || peer.binding != connection.originBinding) return;
            peer.sender.ReceiveAck(packet);
        }

        // --- #220 client uplink -----------------------------------------------------------------
        private void ClearAuthoredAudioUplinkSend()
        {
            authoredAudioTransportState.authoredAudioUplinkScopeSet = false;
            authoredAudioUplinkSender = null;
            authoredAudioUplinkTracked.Clear();
            authoredAudioTransportState.authoredAudioUplinkLifecycle.Clear();
            authoredAudioTransportState.authoredAudioUplinkWire = Guid.Empty;
            authoredAudioTransportState.authoredAudioUplinkEpoch = 0;
            authoredAudioPostScope.ClearUplinkBinding();
            authoredAudioTransportState.authoredAudioUplinkFloor = 0;
            authoredAudioTransportState.authoredAudioUplinkSlot = 0;
        }
        private bool EnsureAuthoredAudioUplinkScope()
        {
            if (!IsClient) { ClearAuthoredAudioUplinkSend(); return false; }
            int slot = AuthoredAudioPluginLocalSlot();
            if (!object.ReferenceEquals(Instance, this) || !sessionStarted || sessionEpoch == 0
                || myFloor <= 0 || slot <= 0 || localOriginBinding == 0u || wireSessionId == Guid.Empty)
            { ClearAuthoredAudioUplinkSend(); return false; }
            // ACKs can reach this path before the capture tick notices the new assignment.
            if (authoredAudioTransportState.authoredAudioUplinkScopeSet && (authoredAudioTransportState.authoredAudioUplinkWire != wireSessionId
                || !authoredAudioPostScope.MatchesUplinkBinding(localOriginBinding)
                || authoredAudioTransportState.authoredAudioUplinkEpoch != sessionEpoch || authoredAudioTransportState.authoredAudioUplinkFloor != myFloor
                || authoredAudioTransportState.authoredAudioUplinkSlot != slot || !authoredAudioTransportState.authoredAudioUplinkHost.Equals(manualPeer)))
                ClearAuthoredAudioUplinkSend();
            if (!authoredAudioTransportState.authoredAudioUplinkScopeSet)
            {
                if (authoredAudioTransportState.authoredAudioNextStream == ulong.MaxValue) { ClearAuthoredAudioUplinkSend(); return false; }
                authoredAudioUplinkSender = new AuthoredAudioDeliverySender(++authoredAudioTransportState.authoredAudioNextStream, ProtocolRevision, authoredAudioSackEnabled);
                authoredAudioTransportState.authoredAudioUplinkScopeSet = true;
            }
            authoredAudioTransportState.authoredAudioUplinkWire = wireSessionId;
            authoredAudioTransportState.authoredAudioUplinkEpoch = sessionEpoch;
            authoredAudioPostScope.BindUplink(localOriginBinding);
            authoredAudioTransportState.authoredAudioUplinkFloor = myFloor;
            authoredAudioTransportState.authoredAudioUplinkSlot = slot;
            authoredAudioTransportState.authoredAudioUplinkHost = manualPeer;
            return true;
        }
        private void TickAuthoredAudioUplinkSend()
        {
            if (!EnsureAuthoredAudioUplinkScope()) return;
            TickAuthoredAudioUplinkLifecycle();
            if (!authoredAudioPostScope.HasPostsInFlight)
                for (int i = 0; i < 32; i++)
                {
                    ulong sequence;
                    AuthoredAudioObservation observation;
                    if (!authoredAudioJournal.TryPeek(out sequence, out observation)) break;
                    if (!AuthoredAudioObservationCurrent(observation))
                    {
                        authoredAudioBaselineDebt.RequireBaseline();
                        authoredAudioJournal.Acknowledge(sequence);
                        continue;
                    }
                    if (!authoredAudioUplinkSender.CanEnqueue) break;
                    AuthoredAudioDeliveryWire.Frame frame;
                    if (!TryMakeAuthoredAudioDelivery(observation, out frame))
                    {
                        authoredAudioBaselineDebt.RequireBaseline();
                        authoredAudioJournal.Acknowledge(sequence);
                        continue;
                    }
                    frame.Stream = authoredAudioUplinkSender.Stream;
                    frame.Sequence = authoredAudioUplinkSender.NextSequence;
                    byte[] packet = AuthoredAudioDeliveryWire.Encode(frame, ProtocolRevision);
                    if (packet == null || !authoredAudioUplinkSender.EnqueueOwned(packet))
                    {
                        authoredAudioBaselineDebt.RequireBaseline();
                        break;
                    }
                    TrackAuthoredAudioUplinkObservation(observation, frame);
                    authoredAudioJournal.Acknowledge(sequence);
                }
            FlushAuthoredAudioUplinkSender(8);
        }
        private void TrackAuthoredAudioUplinkObservation(AuthoredAudioObservation observation, AuthoredAudioDeliveryWire.Frame frame)
        {
            if (observation.sourceKind == AuthoredAudioSourceEnemy) return;
            object key = observation.gunSource.emitterLease;
            if (key == null) return;
            AuthoredAudioUplinkTracked tracked;
            if (authoredAudioUplinkTracked.TryGetValue(key, out tracked))
            {
                if (observation.sourceKind == AuthoredAudioSourceDuck && tracked.frame.Site == 5) return;
                tracked.frame = frame; tracked.gun = observation.gunSource; tracked.emitter = observation.emitter;
                tracked.position.Observe(Time.realtimeSinceStartup);
                return;
            }
            if (authoredAudioUplinkTracked.Count >= AuthoredAudioPlaybackEmitterLimit)
            { authoredAudioBaselineDebt.RequireBaseline(); return; }
            tracked = new AuthoredAudioUplinkTracked { frame = frame, gun = observation.gunSource, emitter = observation.emitter };
            tracked.position.Observe(Time.realtimeSinceStartup);
            authoredAudioUplinkTracked.Add(key, tracked);
            authoredAudioTransportState.authoredAudioUplinkLifecycle.Enqueue(key);
        }
        private void TickAuthoredAudioUplinkLifecycle()
        {
            float now = Time.realtimeSinceStartup;
            int budget = Math.Min(32, authoredAudioTransportState.authoredAudioUplinkLifecycle.Count);
            for (int i = 0; i < budget; i++)
            {
                if (!authoredAudioUplinkSender.CanEnqueue) break;
                object key = authoredAudioTransportState.authoredAudioUplinkLifecycle.Dequeue();
                AuthoredAudioUplinkTracked tracked;
                if (!authoredAudioUplinkTracked.TryGetValue(key, out tracked)) continue;
                if (authoredAudioPostScope.HasPostsInFlight || authoredAudioJournal.Count != 0)
                { authoredAudioTransportState.authoredAudioUplinkLifecycle.Enqueue(key); continue; }
                AuthoredAudioDeliveryWire.Frame frame = tracked.frame;
                bool ended = !AuthoredAudioGunSourceCurrent(tracked.gun), changed = ended;
                if (!ended && frame.Site != 6)
                {
                    GameObject gunObject = AuthoredAudioGunObject(tracked.gun.gun);
                    if (gunObject == null) ended = changed = true;
                    else
                    {
                        try
                        {
                            if (!tracked.position.Poll(now, tracked.emitter))
                            { authoredAudioTransportState.authoredAudioUplinkLifecycle.Enqueue(key); continue; }
                            Vector3 position = gunObject.transform.position;
                            if (!AuthoredAudioDeliveryWire.Finite(position.x) || !AuthoredAudioDeliveryWire.Finite(position.y)
                                || !AuthoredAudioDeliveryWire.Finite(position.z))
                            { authoredAudioBaselineDebt.RequireBaseline(); authoredAudioTransportState.authoredAudioUplinkLifecycle.Enqueue(key); continue; }
                            changed = AuthoredAudioPositionTracker.Moved(frame, position);
                            if (changed)
                            {
                                frame.X = position.x; frame.Y = position.y; frame.Z = position.z;
                                frame.Kind = AuthoredAudioDeliveryWire.Position;
                            }
                        }
                        catch
                        { authoredAudioBaselineDebt.RequireBaseline(); authoredAudioTransportState.authoredAudioUplinkLifecycle.Enqueue(key); continue; }
                    }
                }
                if (changed)
                {
                    frame.Kind = ended ? AuthoredAudioDeliveryWire.End : AuthoredAudioDeliveryWire.Position;
                    frame.Stream = authoredAudioUplinkSender.Stream;
                    frame.Sequence = authoredAudioUplinkSender.NextSequence;
                    byte[] packet = AuthoredAudioDeliveryWire.Encode(frame, ProtocolRevision);
                    if (packet == null || !authoredAudioUplinkSender.EnqueueOwned(packet))
                    { authoredAudioBaselineDebt.RequireBaseline(); if (!ended) authoredAudioTransportState.authoredAudioUplinkLifecycle.Enqueue(key); continue; }
                    tracked.frame = frame;
                }
                if (ended) authoredAudioUplinkTracked.Remove(key);
                else authoredAudioTransportState.authoredAudioUplinkLifecycle.Enqueue(key);
            }
        }
        private void FlushAuthoredAudioUplinkSender(int budget)
        {
            float now = Time.realtimeSinceStartup;
            AuthoredAudioDeliverySender sender = authoredAudioUplinkSender;
            for (int i = 0; i < budget; i++)
            {
                if (!TryFlushAuthoredAudioPacket(sender, authoredAudioTransportState.authoredAudioUplinkHost, now)) break;
                if (!EnsureAuthoredAudioUplinkScope() || !object.ReferenceEquals(sender, authoredAudioUplinkSender)) return;
            }
        }
        private void HandleAuthoredAudioUplinkAck(byte[] packet)
        {
            if (!IsClient || !EnsureAuthoredAudioUplinkScope() || authoredAudioUplinkSender == null) return;
            authoredAudioUplinkSender.ReceiveAck(packet);
        }

        // --- #220 host uplink inbox + relay + local playback -----------------------------------
        private void ClearAuthoredAudioUplinks()
        {
            foreach (AuthoredAudioUplinkEndpoint endpoint in authoredAudioUplinks.Values)
                ClearAuthoredAudioUplinkLane(endpoint.lane);
            authoredAudioUplinks.Clear();
            authoredAudioRelayLeases.Clear();
            authoredAudioTransportState.authoredAudioUplinkRoundRobin = 0;
        }
        private void HandleAuthoredAudioUplink(byte[] packet, Peer connection)
        {
            if (!hosting || connection == null || !EnsureAuthoredAudioDeliveryScope()) return;
            if (connection.assignedSlot <= 0 || connection.assignedSlot > AuthoredAudioPeerLimit) return;
            AuthoredAudioUplinkEndpoint endpoint;
            if (!authoredAudioUplinks.TryGetValue(connection.handle, out endpoint) || !endpoint.Matches(connection))
            {
                if (endpoint != null) RetireAuthoredAudioUplink(connection.handle);
                if (authoredAudioUplinks.Count >= AuthoredAudioPeerLimit) return;
                endpoint = new AuthoredAudioUplinkEndpoint { handle = connection.handle,
                    connection = connection, slot = connection.assignedSlot, binding = connection.originBinding };
                authoredAudioUplinks.Add(connection.handle, endpoint);
                authoredAudioBaselineDebt.RequireBaseline();
            }
            ulong oldStream = endpoint.inbox.Stream;
            ulong sequence;
            // Host dispatch uses the same exclusive 0xBF copy as client delivery.
            if (endpoint.inbox.ReceiveNegotiated(packet, ProtocolRevision, authoredAudioSackEnabled, out sequence))
            {
                ulong acceptedStream = endpoint.inbox.Stream;
                if (oldStream != acceptedStream)
                {
                    if (oldStream != 0) RetireAuthoredAudioRelays(endpoint);
                    endpoint.relayed.Clear();
                    endpoint.stalledSequence = 0; endpoint.stalledCount = 0;
                    ClearAuthoredAudioUplinkLane(endpoint.lane);
                    AuthoredAudioUplinkEndpoint current;
                    Peer peer;
                    if (!EnsureAuthoredAudioDeliveryScope() || IsClient || acceptedStream != endpoint.inbox.Stream
                        || !authoredAudioUplinks.TryGetValue(connection.handle, out current) || !object.ReferenceEquals(current, endpoint)
                        || !peers.TryGetValue(connection.handle, out peer) || !endpoint.Matches(peer)) return;
                }
                TrySendAuthoredAudioAck(endpoint.inbox, sequence, connection.handle);
            }
            authoredAudioBaselineDebt.ObserveSource(endpoint.inbox.NeedsBaseline);
        }
        private void RetireAuthoredAudioUplink(PeerHandle handle)
        {
            AuthoredAudioUplinkEndpoint endpoint;
            if (!authoredAudioUplinks.TryGetValue(handle, out endpoint)) return;
            authoredAudioUplinks.Remove(handle);
            RetireAuthoredAudioRelays(endpoint);
            ClearAuthoredAudioUplinkLane(endpoint.lane);
            authoredAudioBaselineDebt.RequireBaseline();
        }
        private void RetireAuthoredAudioRelays(AuthoredAudioUplinkEndpoint endpoint)
        {
            List<AuthoredAudioRelayKey> owned = authoredAudioTransportState.authoredAudioRetiredRelays;
            owned.Clear();
            foreach (KeyValuePair<AuthoredAudioRelayKey, AuthoredAudioRelayIdentity> pair in authoredAudioRelayLeases)
                if (pair.Key.slot == endpoint.slot && pair.Key.binding == endpoint.binding) owned.Add(pair.Key);
            foreach (AuthoredAudioRelayKey key in owned)
            {
                SendAuthoredAudioRelayEnd(key);
                authoredAudioRelayLeases.Remove(key);
            }
        }
        private void TickAuthoredAudioUplinkEndpoints()
        {
            if (authoredAudioUplinks.Count == 0) return;
            List<PeerHandle> expired = authoredAudioTransportState.authoredAudioExpiredPeers;
            expired.Clear();
            foreach (KeyValuePair<PeerHandle, AuthoredAudioUplinkEndpoint> pair in authoredAudioUplinks)
            {
                Peer current;
                // Session maintenance owns timeout (including the longer floor-load grace).
                // Dropping only the inbox on an otherwise live binding leaves an opened sender stranded.
                if (!peers.TryGetValue(pair.Key, out current) || !pair.Value.Matches(current))
                    expired.Add(pair.Key);
            }
            foreach (PeerHandle key in expired) RetireAuthoredAudioUplink(key);
            if (authoredAudioUplinks.Count == 0) return;
            List<AuthoredAudioUplinkEndpoint> endpoints = authoredAudioTransportState.authoredAudioEndpoints;
            endpoints.Clear();
            // Framework List.AddRange copies a collection through a temporary array.
            foreach (AuthoredAudioUplinkEndpoint endpoint in authoredAudioUplinks.Values) endpoints.Add(endpoint);
            object scope = authoredAudioDeliveryLease;
            foreach (AuthoredAudioUplinkEndpoint endpoint in endpoints)
            {
                Peer current;
                if (peers.TryGetValue(endpoint.handle, out current) && endpoint.Matches(current))
                    FlushAuthoredAudioAck(endpoint.inbox, endpoint.handle);
                if (!object.ReferenceEquals(scope, authoredAudioDeliveryLease)) return;
            }
            int start = endpoints.Count == 0 ? 0 : authoredAudioTransportState.authoredAudioUplinkRoundRobin % endpoints.Count;
            int budget = AuthoredAudioPlaybackBudget;
            for (int i = 0; i < endpoints.Count && budget > 0; i++)
            {
                int used = TickAuthoredAudioUplinkEndpoint(endpoints[(start + i) % endpoints.Count], budget);
                if (used > 0) budget -= used;
            }
            authoredAudioTransportState.authoredAudioUplinkRoundRobin = endpoints.Count == 0 ? 0 : (start + 1) % endpoints.Count;
        }
        private int TickAuthoredAudioUplinkEndpoint(AuthoredAudioUplinkEndpoint endpoint, int budget)
        {
            int processed = 0;
            for (int i = 0; i < AuthoredAudioPlaybackHoldBudget && processed < budget; i++)
            {
                byte[] packet;
                if (!endpoint.inbox.TryBorrowHead(out packet)) break;
                Peer current;
                if (!peers.TryGetValue(endpoint.handle, out current) || !endpoint.Matches(current)) break;
                AuthoredAudioDeliveryWire.Frame frame;
                if (!AuthoredAudioDeliveryWire.TryRead(packet, ProtocolRevision, out frame)
                    || !AuthoredAudioDeliveryWire.IsDelivery(frame.Kind))
                {
                    ulong broken = packet.Length >= 32 ? BitConverter.ToUInt64(packet, 24) : 0UL;
                    if (broken != 0) endpoint.inbox.Retire(endpoint.inbox.Stream, broken);
                    endpoint.relayed.Clear();
                    authoredAudioBaselineDebt.RequireBaseline();
                    continue;
                }
                // The uplink carries only this client's own gun/duck channel; the slot is the
                // connection's assignment, never the frame's self-declaration.
                if (frame.Site < 5 || frame.OwnerSlot != endpoint.slot)
                {
                    endpoint.inbox.Retire(endpoint.inbox.Stream, frame.Sequence);
                    endpoint.relayed.Remove(frame.Sequence);
                    authoredAudioBaselineDebt.RequireBaseline();
                    continue;
                }
                if (!endpoint.relayed.ContainsKey(frame.Sequence))
                {
                    bool relayed;
                    if (!TryRelayAuthoredAudioFrame(endpoint, frame, out relayed)) break;
                    if (relayed) endpoint.relayed[frame.Sequence] = true;
                }
                bool consumed;
                bool held = false;
                if (!ApplyAuthoredAudioUplinkHead(endpoint, frame, packet, out consumed, out held))
                {
                    // Bounded head retry: a frame that keeps failing at the head is retired after
                    // a bounded number of ticks, together with the bounded lane cleanup, so a
                    // permanently refused frame cannot pin this endpoint forever. Emitters are
                    // recreated on demand, so clearing the lane is safe (only the sound cut is lost).
                    if (endpoint.stalledSequence != frame.Sequence)
                    { endpoint.stalledSequence = frame.Sequence; endpoint.stalledCount = 0; }
                    if (++endpoint.stalledCount <= AuthoredAudioPlaybackRetryLimit) break;
                    endpoint.stalledSequence = 0; endpoint.stalledCount = 0;
                    ClearAuthoredAudioUplinkLane(endpoint.lane);
                    endpoint.inbox.Retire(endpoint.inbox.Stream, frame.Sequence);
                    endpoint.relayed.Remove(frame.Sequence);
                    authoredAudioBaselineDebt.RequireBaseline();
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
        private bool TryRelayAuthoredAudioFrame(AuthoredAudioUplinkEndpoint endpoint,
            AuthoredAudioDeliveryWire.Frame frame, out bool relayed)
        {
            relayed = false;
            AuthoredAudioRelayKey key = new AuthoredAudioRelayKey {
                slot = endpoint.slot, binding = endpoint.binding, owner = frame.OwnerLease, emitter = frame.EmitterLease };
            AuthoredAudioRelayIdentity identity;
            authoredAudioRelayLeases.TryGetValue(key, out identity);
            bool lifecycle = frame.Kind == AuthoredAudioDeliveryWire.Position || frame.Kind == AuthoredAudioDeliveryWire.End;
            List<AuthoredAudioPeerDelivery> destinations = authoredAudioTransportState.authoredAudioDestinations;
            destinations.Clear();
            foreach (KeyValuePair<PeerHandle, AuthoredAudioPeerDelivery> pair in authoredAudioPeers)
            {
                if (pair.Key.Equals(endpoint.handle)) continue;
                Peer current;
                if (!peers.TryGetValue(pair.Key, out current) || !object.ReferenceEquals(current, pair.Value.connection)
                    || current.originBinding != pair.Value.binding || current.assignedSlot <= 0
                    || current.assignedSlot > AuthoredAudioPeerLimit || current.lastRx > PeerTimeout) continue;
                // Position/End follow actual delivery, even if the listener has since moved far away.
                if (lifecycle && (identity == null || !pair.Value.emitters.ContainsKey(identity.emitterLease))) continue;
                if (OutsideAuthoredAudioRange(current, frame.Site, frame.Kind, frame.Name, frame.X, frame.Y)) continue;
                destinations.Add(pair.Value);
            }
            if (destinations.Count == 0)
            {
                relayed = true;
                if (frame.Kind == AuthoredAudioDeliveryWire.End) authoredAudioRelayLeases.Remove(key);
                return true;
            }
            if (identity == null)
            {
                if (authoredAudioRelayLeases.Count >= AuthoredAudioLeaseLimit || authoredAudioTransportState.authoredAudioNextLease > ulong.MaxValue - 2)
                    return false;
                identity = new AuthoredAudioRelayIdentity {
                    ownerLease = ++authoredAudioTransportState.authoredAudioNextLease, emitterLease = ++authoredAudioTransportState.authoredAudioNextLease, frame = frame };
                authoredAudioRelayLeases.Add(key, identity);
            }
            AuthoredAudioDeliveryWire.Frame outFrame = frame;
            outFrame.OwnerSlot = (byte)endpoint.slot;
            outFrame.OwnerLease = identity.ownerLease;
            outFrame.EmitterLease = identity.emitterLease;
            if (!AuthoredAudioDeliveryWire.ValidEvent(outFrame))
            {
                // A frame whose identity cannot be re-written under the host namespace (stale
                // slot, hand-built peer) is not relayable; drop it instead of stalling the head.
                authoredAudioBaselineDebt.RequireBaseline();
                relayed = true;
                return true;
            }
            foreach (AuthoredAudioPeerDelivery peer in destinations)
            {
                if (!peer.sender.CanEnqueue) return false;
                if (!peer.emitters.ContainsKey(outFrame.EmitterLease)
                    && peer.emitters.Count >= AuthoredAudioPlaybackEmitterLimit) return false;
            }
            List<byte[]> packets = authoredAudioTransportState.authoredAudioPackets;
            packets.Clear();
            for (int i = 0; i < destinations.Count; i++)
            {
                AuthoredAudioPeerDelivery peer = destinations[i];
                outFrame.Stream = peer.sender.Stream;
                outFrame.Sequence = peer.sender.NextSequence;
                byte[] packet = AuthoredAudioDeliveryWire.Encode(outFrame, ProtocolRevision);
                if (packet == null) return false;
                packets.Add(packet);
            }
            for (int i = 0; i < destinations.Count; i++)
            {
                AuthoredAudioPeerDelivery peer = destinations[i];
                if (!peer.sender.EnqueueOwned(packets[i]))
                    throw new InvalidOperationException("Authored audio uplink relay invariant");
                if (!peer.emitters.ContainsKey(outFrame.EmitterLease))
                    peer.emitters.Add(outFrame.EmitterLease, new AuthoredAudioTrackedEmitter {
                        frame = outFrame, relayed = true, sourceSlot = (byte)endpoint.slot,
                        sourceKind = frame.Site == 6 ? AuthoredAudioSourceDuck : AuthoredAudioSourceGun });
                else peer.emitters[outFrame.EmitterLease].frame = outFrame;
                if (frame.Kind == AuthoredAudioDeliveryWire.End) peer.emitters.Remove(outFrame.EmitterLease);
            }
            identity.frame = outFrame;
            relayed = true;
            if (frame.Kind == AuthoredAudioDeliveryWire.End) authoredAudioRelayLeases.Remove(key);
            return true;
        }
        private void SendAuthoredAudioRelayEnd(AuthoredAudioRelayKey key)
        {
            AuthoredAudioRelayIdentity identity;
            if (!authoredAudioRelayLeases.TryGetValue(key, out identity)) return;
            AuthoredAudioDeliveryWire.Frame frame = identity.frame;
            frame.Kind = AuthoredAudioDeliveryWire.End;
            frame.OwnerSlot = (byte)key.slot;
            frame.OwnerLease = identity.ownerLease;
            frame.EmitterLease = identity.emitterLease;
            foreach (AuthoredAudioPeerDelivery peer in authoredAudioPeers.Values)
            {
                AuthoredAudioTrackedEmitter tracked;
                if (!peer.emitters.TryGetValue(identity.emitterLease, out tracked)) continue;
                if (!peer.sender.CanEnqueue)
                {
                    tracked.frame = frame;
                    peer.lifecycle.Enqueue(identity.emitterLease);
                    continue;
                }
                frame.Stream = peer.sender.Stream;
                frame.Sequence = peer.sender.NextSequence;
                byte[] packet = AuthoredAudioDeliveryWire.Encode(frame, ProtocolRevision);
                if (packet == null) continue;
                peer.sender.EnqueueOwned(packet);
                peer.emitters.Remove(identity.emitterLease);
            }
        }

        // #250: connection authority, send/relay, native emitters and diagnostics stay with the plugin.
        private const float PlayerImpactDiagnosticSeconds = 10f;
        private readonly PlayerImpactAudioRuntime.State impactRuntime = new PlayerImpactAudioRuntime.State(MaxPeers);

        private readonly GameObject[] playerImpactEmitters
            = new GameObject[PlayerImpactAudioRuntime.PlayerImpactPlaybackEmitterLimit];
        private long playerImpactSent, playerImpactPackets;
        private long playerImpactSendFailed;
        private long playerImpactSendTicks;
        private long playerImpactRecv, playerImpactPlayed;
        private long playerImpactRecvDup, playerImpactRecvOutOfOrder;
        private long playerImpactRecvOldBinding, playerImpactRecvOwnSlot, playerImpactRecvStale;

        // W-8 每帧入口：cheap return（无会话/无 hooks/无状态时不遍历任何表）。
        private void TickPlayerImpactAudio(float dt)
        {
            if (!sessionStarted || sessionEpoch == 0 || wireSessionId == Guid.Empty)
            {
                if (impactRuntime.playerImpactRuntimeActive) PlayerImpactAudioRuntime.Clear(impactRuntime);
                if (playerImpactOriginKnown || playerImpactSendQueue.Count > 0)
                    PlayerImpactClearCaptureState();
                return;
            }
            if (IsClient && mySlot <= 0)
            {
                if (impactRuntime.playerImpactRuntimeActive) PlayerImpactAudioRuntime.Clear(impactRuntime);
                return;
            }
            if (!playerImpactHooksReady && !impactRuntime.playerImpactRuntimeActive) return;
            if (!PlayerImpactRuntimeScopeCurrent())
            {
                PlayerImpactAudioRuntime.Clear(impactRuntime);
            }
            impactRuntime.playerImpactRuntimeActive = true;
            PlayerImpactTickCapture();
            PlayerImpactFlushSends();
            PlayerImpactAudioRuntime.TickPlayback(impactRuntime, this, ref playerImpactPlayed, ref playerImpactRecvStale);
            PlayerImpactTickDiagnostics();
        }

        private bool PlayerImpactRuntimeScopeCurrent()
        {
            if (IsClient && mySlot <= 0) return false;
            int slot = IsClient ? mySlot : 0;
            int floor = IsClient ? myFloor : hostFloorCounter;
            return PlayerImpactAudioRuntime.ScopeCurrent(impactRuntime, wireSessionId, sessionEpoch, floor, slot);
        }

        // client 收 host 广播（W-5 分发）。
        private void HandlePlayerImpactAudio(byte[] data)
        {
            if (!IsClient) return;
            PlayerImpactAudioPacket packet;
            if (!PlayerImpactAudioWire.TryRead(data, ProtocolRevision, out packet))
            {
                impactRuntime.playerImpactRecvRejected++;
                return;
            }
            if (packet.ownerSlot == mySlot)
            {
                playerImpactRecvOwnSlot += packet.records.Length;
                return;
            }
            PlayerImpactAcceptPacket(packet, packet.ownerSlot);
        }

        // host 收 client 上行（W-3 分支）：本地播放 + 广播给全部 client（保留源 ownerSlot）。
        private void HandlePlayerImpactAudioUplink(byte[] data, Peer connection)
        {
            if (!hosting || IsClient || connection == null) return;
            int sourceSlot = connection.assignedSlot;
            if (sourceSlot <= 0)
            {
                playerImpactRecvOldBinding++;
                return;
            }
            PlayerImpactAudioPacket packet;
            if (!PlayerImpactAudioWire.TryRead(data, ProtocolRevision, out packet))
            {
                impactRuntime.playerImpactRecvRejected++;
                return;
            }
            // 源槽取连接分配结果，不信包内自称。
            if (packet.ownerSlot != sourceSlot)
            {
                playerImpactRecvOldBinding++;
                return;
            }
            PlayerImpactAcceptPacket(packet, sourceSlot);
            if (!BroadcastWorldPacket(data)) playerImpactSendFailed++;
        }

        private void PlayerImpactAcceptPacket(PlayerImpactAudioPacket packet, int slotIndex)
        {
            // These per-plugin counters are also read by the existing playback probes.
            PlayerImpactAudioRuntime.Accept(impactRuntime, packet, slotIndex, this, ref playerImpactRecv,
                ref playerImpactRecvDup, ref playerImpactRecvOutOfOrder, ref playerImpactRecvOldBinding);
        }

        // 发送侧：每 tick 每源槽最多 1 包、≤15 记录；无 ACK、不重传，失败/过龄如实计数。
        private void PlayerImpactFlushSends()
        {
            if (playerImpactSendQueue.Count == 0) return;
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            int count = playerImpactSendQueue.Count < PlayerImpactAudioWire.MaxRecords
                ? playerImpactSendQueue.Count : PlayerImpactAudioWire.MaxRecords;
            PlayerImpactAudioRecord[] records = new PlayerImpactAudioRecord[count];
            for (int i = 0; i < count; i++)
            {
                PlayerImpactPending pending = playerImpactSendQueue.Dequeue();
                records[i].shotId = pending.shotId;
                records[i].ordinal = pending.ordinal;
                records[i].sourceMillis = pending.sourceMillis;
                records[i].x = pending.x;
                records[i].y = pending.y;
                records[i].z = pending.z;
                records[i].token = pending.token;
            }
            byte[] packet = PlayerImpactAudioWire.Encode((byte)playerImpactCaptureSlot,
                playerImpactGeneration, records, 0, count, ProtocolRevision);
            if (packet == null)
            {
                playerImpactSendFailed += count;
                return;
            }
            bool sent = false;
            if (IsClient)
            {
                if (!HasManualPeer) impactRuntime.playerImpactSendNotConnected += count;
                else
                {
                    SendResult result = TrySendWorldPacketToPeer(packet, manualPeer);
                    if (result == SendResult.Sent) sent = true;
                    else if (result == SendResult.NotConnected) impactRuntime.playerImpactSendNotConnected += count;
                    else if (result == SendResult.WouldBlock || result == SendResult.BufferConsumed)
                        impactRuntime.playerImpactSendWouldBlock += count;
                    else playerImpactSendFailed += count;
                }
            }
            else
            {
                sent = BroadcastWorldPacket(packet);
                if (!sent) impactRuntime.playerImpactSendNotConnected += count;
            }
            if (sent)
            {
                playerImpactSent += count;
                playerImpactPackets++;
                impactRuntime.playerImpactBytes += packet.Length;
            }
            playerImpactSendTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
        }

        uint PlayerImpactAudioRuntime.IPlayback.NowMillis
        {
            get { return (uint)(Time.unscaledTime * 1000f); }
        }

        bool PlayerImpactAudioRuntime.IPlayback.Play(PlayerImpactAudioRecord entry)
        {
            GameObject emitter = PlayerImpactNextEmitter();
            if (emitter == null)
            {
                impactRuntime.playerImpactEmitterPoolExhausted++;
                return false;
            }
            string eventName = PlayerImpactAudioWire.BuildEventName(entry.token);
            if (string.IsNullOrEmpty(eventName)) return false;
            emitter.transform.position = new Vector3(entry.x, entry.y, entry.z);
            try
            {
                if (AkSoundEngine.SetObjectPosition(emitter, entry.x, entry.y, entry.y,
                    0f, 0f, 1f, 0f, 1f, 0f) != AKRESULT.AK_Success) return false;
                playerImpactNativePlaybackDepth++;
                try { AkSoundEngine.PostEvent(eventName, emitter); }
                finally { playerImpactNativePlaybackDepth--; }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private GameObject PlayerImpactNextEmitter()
        {
            if (!impactRuntime.playerImpactEmittersAttempted)
            {
                impactRuntime.playerImpactEmittersAttempted = true;
                for (int i = 0; i < playerImpactEmitters.Length; i++) PlayerImpactEnsureEmitter(i);
            }
            int index = impactRuntime.playerImpactEmitterCursor;
            impactRuntime.playerImpactEmitterCursor = (impactRuntime.playerImpactEmitterCursor + 1) % playerImpactEmitters.Length;
            if (playerImpactEmitters[index] == null) PlayerImpactEnsureEmitter(index);
            return playerImpactEmitters[index];
        }

        private void PlayerImpactEnsureEmitter(int index)
        {
            if (playerImpactEmitters[index] != null) return;
            try
            {
                GameObject emitter = new GameObject("EtgmImpactAudio_" + index);
                if (AkSoundEngine.RegisterGameObj(emitter) != AKRESULT.AK_Success)
                {
                    impactRuntime.playerImpactEmitterPoolExhausted++;
                    UnityEngine.Object.Destroy(emitter);
                    return;
                }
                emitter.AddComponent<OwnedAudioEmitter>();
                playerImpactEmitters[index] = emitter;
            }
            catch (Exception)
            {
                impactRuntime.playerImpactEmitterPoolExhausted++;
            }
        }

        partial void MarkOwnedAudioEmitterRegistered(GameObject target, bool value)
        {
            OwnedAudioEmitter.MarkRegistered(target, value);
        }

        // 固定周期诊断行（T-6 analyze 按字段名读）。
        private void PlayerImpactTickDiagnostics()
        {
            if (!verboseLogs) return;
            float now = Time.unscaledTime;
            if (impactRuntime.playerImpactDiagnosticAt >= 0f && now - impactRuntime.playerImpactDiagnosticAt < PlayerImpactDiagnosticSeconds) return;
            impactRuntime.playerImpactDiagnosticAt = now;
            LogBoth("[impact-audio] captured=" + playerImpactCaptured
                + " sent=" + playerImpactSent
                + " recv=" + playerImpactRecv
                + " played=" + playerImpactPlayed
                + " bytes=" + impactRuntime.playerImpactBytes
                + " packets=" + playerImpactPackets
                + " queueFull=" + playerImpactSendQueueFull
                + " stale=" + (playerImpactSendStale + playerImpactRecvStale)
                + " capacity=" + impactRuntime.playerImpactRecvCapacity
                + " dup=" + playerImpactRecvDup
                + " outOfOrder=" + playerImpactRecvOutOfOrder
                + " oldBinding=" + playerImpactRecvOldBinding
                + " ownSlot=" + playerImpactRecvOwnSlot
                + " nameRejected=" + playerImpactNameRejected
                + " ownerRejected=" + playerImpactOwnerRejected
                + " originRejects=" + playerImpactOriginRejects
                + " streamEvicted=" + playerImpactStreamEvicted
                + " ordinalExhausted=" + playerImpactOrdinalExhausted
                + " captureFailures=" + playerImpactCaptureFailures
                + " captureTicks=" + playerImpactCaptureTicks
                + " sendTicks=" + playerImpactSendTicks
                + " playTicks=" + impactRuntime.playerImpactPlayTicks
                + " frameDrops=" + impactRuntime.playerImpactFrameDrops
                + " pumpOverflow=" + pumpOverflow
                + " notConnected=" + impactRuntime.playerImpactSendNotConnected
                + " wouldBlock=" + impactRuntime.playerImpactSendWouldBlock
                + " sendFailed=" + playerImpactSendFailed
                + " emitterPoolExhausted=" + impactRuntime.playerImpactEmitterPoolExhausted
                + " playFailures=" + impactRuntime.playerImpactPlayFailures);
        }
    }
}
