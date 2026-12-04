using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Connection/identity tables and the outer world-envelope send are fixtures.
        // The handshake, typed delivery, lookup consumers and native hooks are product code.
        private const int MaxPeers = 3;
        private const float PeerTimeout = 15f;
        private sealed class Peer
        {
            internal PeerHandle handle;
            internal Guid participantId, incarnationId;
            internal uint originBinding, connectionGeneration;
            internal int assignedSlot, loadedFloor;
            internal float lastRx;
            internal bool contentVerified, recoveryRequired, transportRecoveryPending;
            internal bool hasPos;
            internal Vector2 netPos;
        }
        private sealed class Readiness
        {
            internal bool ready = true;
            internal bool AllowGameplayRequest() { return ready; }
        }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Readiness recoveryReadiness = new Readiness();
        private bool TransportReady = true, localSessionLeftNatively, gameOverRequested;
        private bool settlementFinalized, ClientRecoveryBlocked, identityAdmitted = true;
        private Guid participantId = Guid.NewGuid();
        private uint currentEnvelopeBinding;
        private PeerHandle manualPeer;
        private Func<byte[], PeerHandle, SendResult> leaseSend;
        private Peer FindPeerBySlot(int slot)
        {
            foreach (Peer peer in peers.Values) if (peer.assignedSlot == slot) return peer;
            return null;
        }
        private bool RemoteIdentityAdmitted(int slot, uint origin, Peer identity)
        { return identityAdmitted && slot == 0 && origin == identity.originBinding; }
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle peer)
        {
            if (leaseSend == null) throw new InvalidOperationException("No fixture physical send boundary.");
            return leaseSend(packet, peer);
        }

        private sealed class LeaseDatagram
        {
            internal EtgMultiplayerPlugin sender;
            internal byte[] bytes;
        }
        private sealed class LeasePair
        {
            internal readonly EtgMultiplayerPlugin H, C;
            internal readonly PeerHandle Host = new PeerHandle { id = 11 }, Client = new PeerHandle { id = 22 };
            internal readonly Queue<LeaseDatagram> packets = new Queue<LeaseDatagram>();
            internal readonly List<LeaseDatagram> sent = new List<LeaseDatagram>();
            internal readonly Projectile original;
            internal readonly PlayerController player;
            internal readonly uint id;
            internal bool blockClientSend;
            // Fixture-side wire loss. A case can prove what the product does when
            // a message never arrives, without pretending the product produced a
            // state it did not.
            internal int dropToHost, dropToClient;
            // The enemy the client knows the host projection belongs to.
            internal AIActor MirrorOwner;
            internal LeasePair()
            {
                StaticReferenceManager.AllProjectiles.Clear();
                H = Plugin();
                player = GameManager.Instance.PrimaryPlayer;
                C = new EtgMultiplayerPlugin { hosting = false, IsClient = true, mySlot = 1, binding = 19,
                    myFloor = H.hostFloorCounter, hostFloorCounter = 0, wireSessionId = H.wireSessionId,
                    incarnation = Guid.NewGuid(), manualPeer = Host };
                H.peers[Client] = new Peer { handle = Client, participantId = C.participantId,
                    incarnationId = C.incarnation, originBinding = C.binding, connectionGeneration = 4,
                    assignedSlot = 1, loadedFloor = H.hostFloorCounter, contentVerified = true,
                    hasPos = true, netPos = new Vector2(12f, 8f) };
                PlayerController shadow = new PlayerController();
                shadow.specRigidbody.enabled = false;
                H.shadowPeers[1] = new ShadowPeerRig { pc = shadow };
                shadowPlayerSet.Add(shadow);
                C.peers[Host] = new Peer { handle = Host, participantId = H.participantId,
                    incarnationId = H.incarnation, connectionGeneration = 6, assignedSlot = 0 };
                C.remotePlayers[0] = new Peer { handle = Host, participantId = H.participantId,
                    originBinding = H.binding, assignedSlot = 0 };
                H.leaseSend = delegate(byte[] packet, PeerHandle target) { return Send(H, packet, target); };
                C.leaseSend = delegate(byte[] packet, PeerHandle target) { return Send(C, packet, target); };
                original = AddWorld();
                id = H.hostProjectileIds[original];
                Tick(H, 10f); Tick(C, 10f); Pump();
                Require(HP.ready && CP.ready, "Fixture handshake did not settle.");
            }
            internal ReflectionTransportPeer HP { get { return H.reflectionTransportPeers[Client]; } }
            internal ReflectionTransportPeer CP { get { return C.reflectionTransportPeers[Host]; } }
            internal NetworkProjectile World { get { return C.remoteProjectiles[id]; } }
            internal Projectile Replica { get { return World.projectile; } }
            internal Projectile AddWorld()
            {
                Projectile p = Shot();                H.enemyStates[42] = new EnemyState { actor = (AIActor)p.Owner, floor = H.hostFloorCounter };
                // A real client learns the enemies through the world sync, so the
                // stand-in knows the same enemy the projection belongs to. Without
                // it the client cannot resolve the identity the host released and
                // has to refuse the reflection instead of running it against a
                // bullet that belongs to nobody.
                MirrorOwner = new AIActor();
                C.enemyStates[42] = new EnemyState { actor = MirrorOwner, floor = C.myFloor };
                H.RegisterHostProjectile(p, 42, 0, 0, 0, 0);
                byte[] birth = H.worldSnapshots[H.worldSnapshots.Count - 1];
                ReplicaWorldFrame(C, birth);
                return p;
            }
            // A second projection that belongs to the same enemy the first one already
            // belongs to, on both ends. Two projections under one owner is what the
            // client really resolves, so the second one is registered with the existing
            // host owner and touches neither enemy table. Writing a fresh actor into the
            // client's table would hand the client an object it never learned through the
            // world sync, and taking the host's actor would hand it a host-side object.
            internal Projectile AddSharedOwnerWorld()
            {
                Projectile p = Shot();
                AIActor owner = (AIActor)H.enemyStates[42].actor;
                p.Owner = owner;
                // Shot() already pointed the shooter at the rigidbody of the enemy it
                // made up, and that enemy is registered nowhere. Reusing the owner
                // without reusing its rigidbody would leave the shooter describing a
                // body the host never knew, so the released state would carry a shooter
                // identity the client cannot resolve. Both ends have to describe the
                // same registered enemy.
                p.Shooter = owner.specRigidbody;
                H.RegisterHostProjectile(p, 42, 0, 0, 0, 0);
                byte[] birth = H.worldSnapshots[H.worldSnapshots.Count - 1];
                ReplicaWorldFrame(C, birth);
                return p;
            }
            private SendResult Send(EtgMultiplayerPlugin sender, byte[] packet, PeerHandle target)
            {
                Require(target.Equals(sender == H ? Client : Host)
                    && ProjectileReflectionTransportWire.Validate(packet), "Invalid fixture transport frame.");
                if (sender == C && blockClientSend) return SendResult.WouldBlock;
                LeaseDatagram datagram = new LeaseDatagram { sender = sender, bytes = (byte[])packet.Clone() };
                sent.Add(datagram); packets.Enqueue(datagram);
                return SendResult.Sent;
            }
            internal void Tick(EtgMultiplayerPlugin plugin, float now)
            { Time.unscaledTime = now; ReplicaIn(plugin, plugin.TickProjectileReflectionTransport); }
            internal void Receive(LeaseDatagram datagram)
            {
                EtgMultiplayerPlugin target = datagram.sender == H ? C : H;
                target.currentEnvelopeBinding = datagram.sender.binding;
                ReplicaIn(target, delegate {
                    target.HandleProjectileReflectionTransport(datagram.bytes, datagram.sender == H ? Host : Client);
                });
            }
            // Wraps a product message in the real three layers -- MessageCodec, then
            // DeliveryWire, then TransportWire -- and hands the outer frame straight to
            // the receiving end's real transport entry, exactly as the socket would.
            // The sending side's outbound validation is never consulted, which is what
            // a stale, duplicate, foreign-owner or off-route peer actually looks like.
            // The sequence is supplied by the caller so a delivery-layer sequence can
            // never mask the business-level stale/duplicate distinction under test.
            internal bool DeliverToHost(ProjectileReflectionMessage message, ulong sequence)
            {
                if (message == null) return false;
                byte[] payload = ProjectileReflectionMessageCodec.Encode(message);
                if (payload == null || payload.Length == 0) return false;
                byte[] packet = ProjectileReflectionDeliveryWire.Encode(CP.delivery.Route,
                    ProjectileReflectionDeliveryWire.Data, sequence,
                    ProjectileReflectionObservationCodec.Hash(payload), payload);
                if (packet == null || packet.Length == 0) return false;
                byte[] bytes = ProjectileReflectionTransportWire.WrapDelivery(packet);
                if (bytes == null || bytes.Length == 0) return false;
                Receive(new LeaseDatagram { sender = C, bytes = bytes });
                return true;
            }

            // The host's own delivery channel only accepts a Data frame whose sequence is
            // exactly the one it is waiting for (`Receive`: `frame.Sequence != nextReceive`
            // is a hard reject), so a sentinel number would be dropped by the delivery
            // layer before arbitration ever saw it -- and `DeliverToHost` returning true
            // would then prove nothing. This reads the real counter off the host's own
            // channel, so the injected frame lands in the exact slot the host already
            // consumed up to, and the business-level stale/duplicate distinction stays
            // the thing under test. Nothing on the product side is changed or relaxed.
            internal ulong NextHostInboundSequence()
            {
                const System.Reflection.BindingFlags Any =
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
                    | System.Reflection.BindingFlags.Public;
                object peer = HP;
                Require(peer != null, "The host has no peer record to read the inbound slot from.");
                System.Reflection.FieldInfo deliveryField = peer.GetType().GetField("delivery", Any);
                Require(deliveryField != null, "The host peer record has no delivery field.");
                object delivery = deliveryField.GetValue(peer);
                Require(delivery != null, "The host peer record has no delivery channel yet.");
                // ProjectileReflectionMessageDelivery keeps its channel in a private
                // readonly field, and nextReceive lives on that channel -- not on the
                // wrapper -- so the read has to take both hops.
                System.Reflection.FieldInfo channelField = delivery.GetType().GetField("channel", Any);
                Require(channelField != null, "The host delivery wrapper has no channel field.");
                object channel = channelField.GetValue(delivery);
                Require(channel != null, "The host delivery wrapper has no channel yet.");
                System.Reflection.FieldInfo field = channel.GetType().GetField("nextReceive", Any);
                Require(field != null, "The host delivery channel has no receive counter to read.");
                return (ulong)field.GetValue(channel);
            }

            internal void Pump()
            {
                int count = 0;
                while (packets.Count != 0)
                {
                    Require(++count <= 256, "Fixture packet pump exceeded its bound.");
                    LeaseDatagram datagram = packets.Dequeue();
                    if (datagram.sender == C && dropToHost > 0) { dropToHost--; continue; }
                    if (datagram.sender == H && dropToClient > 0) { dropToClient--; continue; }
                    Receive(datagram);
                }
            }
            internal void Query(float now)
            { Tick(C, now); Pump(); }
            internal void Reply(float now)
            { Tick(H, now); Pump(); }
            internal void Discover()
            { Query(10.1f); Reply(10.1f); Tick(C, 10.1f); Pump(); }
            internal ProjectileReflectionLeaseLookup Cached()
            {
                ProjectileReflectionLeaseLookup lookup = null;
                ReplicaIn(C, delegate { C.TryGetProjectileReflectionLease(CP, World, out lookup); });
                return lookup;
            }
            internal ProjectileReflectionMessage Read(ProjectileReflectionLeaseLookup query)
            { return ReplicaIn(H, delegate { return H.ReadHostProjectileReflectionLease(query, HP.delivery.Route); }); }
            internal ProjectileReflectionMessage PendingReply()
            { return Read(CP.leaseQueries[id].query); }
            // Read-only observation of what a side actually put on the wire. It
            // walks the captured outbound datagrams newest-first, unwraps each one
            // through the product's own envelope reader, decodes the inner message
            // with the product codec, and returns the most recent Request. Nothing
            // is enqueued, consumed, acknowledged or synthesized: a frame that does
            // not decode is simply skipped, so a missing Request reads as null
            // rather than as an invented one.
            internal ProjectileReflectionMessage Peek(bool host)
            {
                EtgMultiplayerPlugin side = host ? H : C;
                for (int index = sent.Count - 1; index >= 0; index--)
                {
                    LeaseDatagram datagram = sent[index];
                    if (datagram.sender != side || datagram.bytes == null) continue;
                    ProjectileReflectionTransportWire.Frame frame;
                    if (!ProjectileReflectionTransportWire.TryRead(datagram.bytes, out frame)) continue;
                    if (frame.Kind != ProjectileReflectionTransportWire.Delivery || frame.Packet == null) continue;
                    // The world envelope carries a delivery frame, and only that
                    // frame carries the business message. Skipping this layer means
                    // every real Request is silently passed over.
                    ProjectileReflectionDeliveryWire.Frame delivery;
                    if (!ProjectileReflectionDeliveryWire.TryRead(frame.Packet, out delivery)) continue;
                    if (delivery.Kind != ProjectileReflectionDeliveryWire.Data || delivery.Payload == null) continue;
                    ProjectileReflectionMessage message;
                    if (!ProjectileReflectionMessageCodec.TryRead(delivery.Payload, out message) || message == null) continue;
                    if (message.Kind != ProjectileReflectionMessageKind.Request) continue;
                    return message;
                }
                return null;
            }
            internal bool Apply(ProjectileReflectionLeaseLookup lookup)
            { return ReplicaIn(C, delegate { return C.ApplyProjectileReflectionLeaseReply(CP, lookup); }); }
            internal ProjectileReflectionReplicaState Snapshot(Projectile projectile)
            {
                HostProjectileReflection entry = H.hostProjectileReflections[projectile];
                return ProjectileReflectionReplicaState.Create(entry.authority.CurrentLease,
                    entry.authority.Holder, entry.appliedWorldSequence, entry.applied.encoded);
            }
            internal bool Stage(ProjectileReflectionReplicaState snapshot)
            { return ReplicaIn(C, delegate { return C.HandleProjectileReflectionSnapshot(CP, snapshot); }); }
        }

        private static void RunReflectionLeaseDiscoveryTests()
        {
            Case("lease-discovery-first-query-is-not-execution", delegate {
                LeasePair pair = new LeasePair();
                Require(pair.H.hostProjectileReflections.Count == 0, "Fixture started with a lease.");
                pair.Discover();
                ProjectileReflectionLeaseLookup known = pair.Cached();
                HostProjectileReflection entry = pair.H.hostProjectileReflections[pair.original];
                Require(known != null && known.Lease.Version == 1 && known.Lease.ProjectileId == pair.id
                    && known.Holder.Equals(entry.local) && entry.authority.Phase == ProjectileReflectionPhase.Stable
                    && entry.nextRequest == 0 && entry.endpoint.ExecutionState == TxnState.Unknown
                    && entry.endpoint.CanSimulate && pair.original.enabled && pair.original.specRigidbody.enabled
                    && pair.original.calls == 0 && pair.Replica.calls == 0
                    && pair.C.hostProjectileReflections.Count == 0 && pair.World.reflection == null,
                    "Lease discovery executed, released or granted a reflection.");
                ReplicaIn(pair.H, pair.original.Update);
                ReplicaIn(pair.C, pair.Replica.Update);
                Require(pair.original.updates == 1 && pair.Replica.updates == 0,
                    "Lookup changed native simulation ownership.");
                int expectedQueries = 1;
                foreach (float now in new float[] { 10.1f, 10.11f, 10.15f })
                {
                    Projectile added = pair.AddSharedOwnerWorld();
                    uint addedId = pair.H.hostProjectileIds[added];
                    pair.Query(now); pair.Reply(now); pair.Tick(pair.C, now); pair.Pump();
                    NetworkProjectile replica = pair.C.remoteProjectiles[addedId];
                    expectedQueries++;
                    Require(replica.reflectionLease != null
                        && replica.reflectionLease.Status == ProjectileReflectionLeaseStatus.Available
                        && replica.reflectionLease.Lease.ProjectileId == addedId
                        && pair.C.reflectionLeaseQueries == expectedQueries
                        && added.calls == 0 && replica.projectile.calls == 0,
                        "A new projection waited for another object's lease retry clock or executed during discovery.");
                    pair.Tick(pair.C, now); pair.Pump();
                    Require(pair.C.reflectionLeaseQueries == expectedQueries,
                        "Immediate first discovery bypassed the cached lease or repeated a query.");
                }
            });
            Case("lease-discovery-storage-ack-precedes-business-consumption", delegate {
                LeasePair pair = new LeasePair(); pair.Query(10.1f);
                Require(pair.CP.delivery.OutboxCount == 0 && pair.HP.delivery.InboxCount == 1
                    && pair.H.hostProjectileReflections.Count == 0, "Receive ran host lookup before Tick.");
                pair.Reply(10.1f);
                Require(pair.HP.delivery.OutboxCount == 0 && pair.CP.delivery.InboxCount == 1
                    && pair.CP.leaseQueries.Count == 1 && pair.Cached() == null,
                    "Storage ACK applied a lease or consumed business work.");
                pair.Tick(pair.C, 10.1f);
                Require(pair.Cached() != null && pair.CP.delivery.InboxCount == 0
                    && pair.CP.leaseQueries.Count == 0, "Tick failed to consume the correlated reply.");
            });
            Case("lease-discovery-cached-lookup-does-not-repeat", delegate {
                LeasePair pair = new LeasePair(); pair.Discover();
                for (int i = 0; i < 8; i++) { pair.Tick(pair.C, 10.5f + i); pair.Pump(); }
                Require(pair.C.reflectionLeaseQueries == 1 && pair.H.hostProjectileReflections.Count == 1
                    && pair.Cached() != null, "Stable lookup was queried repeatedly.");
            });
            Case("lease-discovery-reuses-entry-for-host-native-call", delegate {
                LeasePair pair = new LeasePair(); pair.Discover();
                HostProjectileReflection entry = pair.H.hostProjectileReflections[pair.original];
                ReplicaIn(pair.H, delegate { Reflect(pair.original, pair.player); });
                Require(ReferenceEquals(entry, pair.H.hostProjectileReflections[pair.original])
                    && entry.authority.CurrentLease.Version == 2 && pair.original.calls == 1
                    && entry.endpoint.ExecutionState == TxnState.Executed, "Lookup forked native authority identity.");
                pair.Reply(10.2f); pair.Tick(pair.C, 10.2f);
                Require(pair.World.reflection != null && pair.World.reflection.Lease.Version == 2
                    && pair.Cached() == null && pair.Replica.calls == 0,
                    "Completed snapshot did not invalidate the initial lease.");
            });
            Case("lease-discovery-unknown-id-is-unavailable-without-capture", delegate {
                LeasePair pair = new LeasePair(); pair.Query(10.1f);
                ReplicaIn(pair.H, delegate { pair.H.RemoveHostProjectile(pair.id); });
                ProjectileReflectionMessage reply = pair.PendingReply();
                Require(reply.Lookup.Status == ProjectileReflectionLeaseStatus.Unavailable
                    && reply.Grant() == null && pair.H.hostProjectileReflections.Count == 0
                    && pair.H.nextProjectileId == pair.id && pair.original.enabled,
                    "Query captured or stopped a removed native object.");
                Require(pair.Apply(reply.Lookup) && pair.Cached() == null, "Unavailable reply created authority.");
                pair.Tick(pair.C, 10.2f);
                Require(pair.C.reflectionLeaseQueries == 1, "Unavailable reply ignored retry backoff.");
                pair.Tick(pair.C, 10.4f);
                Require(pair.C.reflectionLeaseQueries == 2, "Unavailable reply permanently suppressed lookup.");
            });
            Case("lease-discovery-disabled-object-is-not-reenabled", delegate {
                LeasePair pair = new LeasePair(); pair.Query(10.1f);
                pair.original.enabled = false; pair.original.specRigidbody.enabled = false;
                Require(pair.PendingReply().Lookup.Status == ProjectileReflectionLeaseStatus.Unavailable
                    && !pair.original.enabled && !pair.original.specRigidbody.enabled
                    && pair.H.hostProjectileReflections.Count == 0, "Lookup activated an inactive object.");
            });
            Case("lease-discovery-in-native-call-is-busy", delegate {
                LeasePair pair = new LeasePair();
                ProjectileReflectionMessage reply = null;
                pair.original.reflected = delegate {
                    reply = pair.Read(ProjectileReflectionMessageCodec.CreateLeaseQuery(pair.id, 1).Lookup);
                };
                ReplicaIn(pair.H, delegate { Reflect(pair.original, pair.player); });
                Require(reply != null && reply.Lookup.Status == ProjectileReflectionLeaseStatus.Busy
                    && !reply.Lookup.Lease.IsValid && reply.Grant() == null && pair.original.calls == 1,
                    "Query exposed an executing lease as available.");
            });
            Case("lease-discovery-stale-native-entry-is-not-retired-by-query", delegate {
                LeasePair pair = new LeasePair(); pair.Discover();
                HostProjectileReflection entry = pair.H.hostProjectileReflections[pair.original];
                entry.epoch++;
                ProjectileReflectionMessage reply = pair.Read(
                    ProjectileReflectionMessageCodec.CreateLeaseQuery(pair.id, 2).Lookup);
                Require(reply.Lookup.Status == ProjectileReflectionLeaseStatus.Unavailable
                    && ReferenceEquals(entry, pair.H.hostProjectileReflections[pair.original])
                    && pair.original.enabled && pair.original.specRigidbody.enabled
                    && !pair.H.NativeReflectionQuarantined(pair.original),
                    "Read-only query retired, quarantined or replaced an old native entry.");
            });
            Case("lease-discovery-unsolicited-reply-is-not-cached", delegate {
                LeasePair pair = new LeasePair();
                ProjectileReflectionMessage reply = pair.Read(
                    ProjectileReflectionMessageCodec.CreateLeaseQuery(pair.id, 1).Lookup);
                Require(pair.Apply(reply.Lookup) && pair.Cached() == null
                    && pair.C.reflectionLeaseRejected == 1, "Unsolicited lease was cached.");
            });
            Case("lease-discovery-wrong-nonce-does-not-consume-current-query", delegate {
                LeasePair pair = new LeasePair(); pair.Query(10.1f);
                ProjectileReflectionMessage wrong = pair.Read(
                    ProjectileReflectionMessageCodec.CreateLeaseQuery(pair.id, 2).Lookup);
                Require(pair.Apply(wrong.Lookup) && pair.CP.leaseQueries.Count == 1
                    && pair.Cached() == null, "Wrong nonce displaced the live query.");
                Require(pair.Apply(pair.PendingReply().Lookup) && pair.Cached() != null,
                    "Correlated reply was lost after a stale nonce.");
            });
            Case("lease-discovery-removed-replica-cannot-be-resurrected", delegate {
                LeasePair pair = new LeasePair(); pair.Query(10.1f);
                ProjectileReflectionMessage reply = pair.PendingReply();
                Projectile p = pair.Replica;
                ReplicaIn(pair.C, delegate { pair.C.DestroyRemoteProjectile(pair.id, true); });
                Require(pair.Apply(reply.Lookup) && pair.C.remoteProjectiles.Count == 0
                    && pair.C.remoteProjectileIds.Count == 0 && !p.gameObject.activeInHierarchy
                    && pair.C.reflectionLeaseRejected == 1, "Late lookup resurrected a removed replica.");
            });
            Case("lease-discovery-replaced-world-object-rejects-old-reply", delegate {
                LeasePair pair = new LeasePair(); pair.Query(10.1f);
                ProjectileReflectionMessage reply = pair.PendingReply();
                NetworkProjectile old = pair.World;
                pair.C.remoteProjectiles[pair.id] = new NetworkProjectile { id = pair.id, projectile = old.projectile };
                Require(pair.Apply(reply.Lookup) && pair.World.reflectionLease == null
                    && pair.C.reflectionLeaseRejected == 1, "Reply crossed the world-record incarnation.");
            });
            Case("lease-discovery-replaced-native-object-rejects-old-reply", delegate {
                LeasePair pair = new LeasePair(); pair.Query(10.1f);
                ProjectileReflectionMessage reply = pair.PendingReply();
                pair.C.remoteProjectileIds.Remove(pair.Replica);
                pair.World.projectile = Shot(); pair.C.remoteProjectileIds[pair.Replica] = pair.id;
                Require(pair.Apply(reply.Lookup) && pair.Cached() == null
                    && pair.C.reflectionLeaseRejected == 1, "Reply crossed the native-object incarnation.");
            });
            Case("lease-discovery-native-pool-reuse-invalidates-query", delegate {
                LeasePair pair = new LeasePair(); pair.Query(10.1f);
                ProjectileReflectionMessage reply = pair.PendingReply();
                Projectile p = pair.Replica;
                ReplicaIn(pair.C, p.OnSpawned);
                Require(pair.Apply(reply.Lookup) && pair.Cached() == null && pair.World.reflectionLeaseRetired
                    && pair.CP.leaseQueries.Count == 0
                    && pair.C.reflectionLeaseRejected == 1, "Pooled replica retained its old lease query.");
                pair.Tick(pair.C, 10.5f);
                Require(pair.C.reflectionLeaseQueries == 1, "Reused native object renewed the old world lease.");
            });
            Case("lease-discovery-native-despawn-invalidates-cached-lease", delegate {
                LeasePair pair = new LeasePair(); pair.Discover();
                ReplicaIn(pair.C, pair.Replica.OnDespawned);
                Require(pair.Cached() == null && pair.World.reflectionLeaseRetired
                    && pair.World.reflectionLease == null, "Despawned replica retained a cached lease.");
            });
            foreach (float elapsed in new float[] { 2f, -0.1f })
            {
                float delta = elapsed;
                Case("lease-discovery-reply-clock-boundary-" + (delta > 0 ? "expired" : "backwards"), delegate {
                    LeasePair pair = new LeasePair(); pair.Query(10.1f);
                    ProjectileReflectionMessage reply = pair.PendingReply();
                    Time.unscaledTime = 10.1f + delta;
                    Require(pair.Apply(reply.Lookup) && pair.Cached() == null
                        && pair.C.reflectionLeaseRejected == 1, "Expired or backwards-clock reply was cached.");
                });
            }
            foreach (float invalid in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                float clock = invalid;
                Case("lease-discovery-reply-rejects-nonfinite-clock-" + clock, delegate {
                    LeasePair pair = new LeasePair(); pair.Query(10.1f);
                    ProjectileReflectionMessage reply = pair.PendingReply();
                    Time.unscaledTime = clock;
                    Require(!pair.Apply(reply.Lookup) && pair.Cached() == null
                        && pair.CP.leaseQueries.Count == 1 && pair.C.reflectionLeaseRejected == 0,
                        "Invalid transport clock consumed a query or admitted a reply.");
                    Time.unscaledTime = 10.1f;
                    Require(pair.Apply(reply.Lookup) && pair.Cached() != null,
                        "Clock recovery lost the still-correlated reply.");
                });
            }
            Case("lease-discovery-stream-replacement-invalidates-cache-and-old-packets", delegate {
                LeasePair pair = new LeasePair(); pair.Discover();
                ProjectileReflectionMessageDelivery old = pair.CP.delivery;
                LeaseDatagram oldReply = null;
                foreach (LeaseDatagram packet in pair.sent)
                    if (packet.sender == pair.H && packet.bytes[6] == ProjectileReflectionTransportWire.Delivery)
                        oldReply = packet;
                Require(oldReply != null, "Fixture did not record a host delivery.");
                ReplicaIn(pair.H, pair.H.ClearProjectileReflectionTransport);
                pair.Tick(pair.C, 11.2f); pair.Pump();
                Require(old.Closed && !ReferenceEquals(old, pair.CP.delivery)
                    && pair.Cached() == null && pair.CP.leaseQueries.Count == 0,
                    "New delivery stream inherited the old lease cache.");
                long rejected = pair.C.reflectionTransportRejected;
                pair.Receive(oldReply);
                Require(pair.C.reflectionTransportRejected == rejected + 1
                    && pair.CP.delivery.InboxCount == 0, "Old-stream reply reached the new business queue.");
            });
            Case("lease-discovery-query-window-and-per-tick-work-are-bounded", delegate {
                LeasePair pair = new LeasePair();
                for (int i = 1; i < 40; i++) pair.AddWorld();
                pair.Tick(pair.C, 10.1f);
                Require(pair.CP.leaseQueries.Count == 4, "Lookup exceeded its per-tick batch.");
                for (int i = 1; i < 8; i++) pair.Tick(pair.C, 10.1f + i * 0.1f);
                Require(pair.CP.leaseQueries.Count == ProjectileReflectionDeliveryChannel.Window
                    && pair.CP.delivery.OutboxCount == ProjectileReflectionDeliveryChannel.Window
                    && pair.C.reflectionLeaseQueries == 16 && pair.H.hostProjectileReflections.Count == 0,
                    "Lookup bypassed its bounded delivery window or executed in send.");
            });
            Case("lease-discovery-unavailable-prefix-does-not-starve-later-objects", delegate {
                LeasePair pair = new LeasePair();
                for (int i = 1; i < 40; i++) pair.AddWorld();
                foreach (NetworkProjectile world in pair.H.hostProjectiles.Values)
                    world.projectile.enabled = false;
                HashSet<uint> queried = new HashSet<uint>();
                for (int i = 0; i < 30; i++)
                {
                    float now = 10.1f + i * 0.1f;
                    pair.Query(now);
                    foreach (uint id in pair.CP.leaseQueries.Keys) queried.Add(id);
                    pair.Reply(now); pair.Tick(pair.C, now); pair.Pump();
                }
                Require(queried.Count == 40, "Unavailable objects starved later lease queries: queried="
                    + queried.Count + ", total=40.");
            });
            Case("lease-discovery-missing-world-snapshot-does-not-block-reply", delegate {
                LeasePair pair = new LeasePair();
                Projectile later = pair.AddWorld();
                uint laterId = pair.H.hostProjectileIds[later];
                byte[] birth = pair.H.worldSnapshots[pair.H.worldSnapshots.Count - 1];
                ReplicaIn(pair.C, delegate { pair.C.DestroyRemoteProjectile(laterId, false); });
                ReplicaIn(pair.H, delegate { Reflect(later, pair.player); });
                pair.Reply(10.05f);
                Require(pair.CP.delivery.InboxCount == 1, "Fixture did not queue the out-of-order snapshot.");
                pair.Query(10.1f); pair.Reply(10.1f); pair.Tick(pair.C, 10.15f); pair.Pump();
                Require(pair.Cached() != null && pair.C.reflectionSnapshotsApplied == 0,
                    "Missing world metadata blocked the following correlated lease reply.");
                ReplicaWorldFrame(pair.C, birth);
                pair.Tick(pair.C, 10.2f);
                Require(pair.C.remoteProjectiles[laterId].reflection != null
                    && pair.C.remoteProjectiles[laterId].reflection.Lease.Version == 2
                    && pair.C.remoteProjectiles[laterId].projectile.calls == 0,
                    "Deferred committed state was lost or replayed native reflection when metadata arrived.");
            });
            Case("lease-discovery-deferred-snapshot-retains-newest-unambiguous-version", delegate {
                LeasePair pair = new LeasePair();
                byte[] birth = pair.H.worldSnapshots[0];
                ReplicaIn(pair.C, delegate { pair.C.DestroyRemoteProjectile(pair.id, false); });
                ReplicaIn(pair.H, delegate { Reflect(pair.original, pair.player); });
                ProjectileReflectionReplicaState first = pair.Snapshot(pair.original);
                Require(pair.Stage(first) && pair.Stage(first), "Initial snapshot was not staged idempotently.");
                ReplicaIn(pair.H, delegate { Reflect(pair.original, pair.player); });
                ProjectileReflectionReplicaState latest = pair.Snapshot(pair.original);
                ProjectileReflectionReplicaState conflict = ProjectileReflectionReplicaState.Create(latest.Lease,
                    latest.Holder, latest.WorldSequence + 1, latest.StateBytes);
                Require(pair.Stage(latest) && pair.Stage(first) && pair.Stage(conflict)
                    && pair.CP.pendingReflections.Count == 1
                    && pair.CP.pendingReflections[pair.id].Same(latest)
                    && pair.C.reflectionSnapshotsRejected == 2 && pair.C.reflectionSnapshotsApplied == 0,
                    "Deferred state accepted a regression, conflicting version, or premature application.");
                ReplicaWorldFrame(pair.C, birth);
                pair.Tick(pair.C, 10.1f);
                Require(pair.CP.pendingReflections.Count == 0 && pair.World.reflection.Same(latest)
                    && pair.C.reflectionSnapshotsApplied == 1 && pair.Replica.calls == 0,
                    "Latest deferred observation was lost or executed as reflection.");
            });
            Case("lease-discovery-deferred-snapshot-capacity-retains-inbox-backpressure", delegate {
                LeasePair pair = new LeasePair();
                for (int i = 0; i <= ProjectileReflectionDeliveryChannel.Window; i++)
                {
                    Projectile p = i == 0 ? pair.original : pair.AddWorld();
                    uint id = pair.H.hostProjectileIds[p];
                    ReplicaIn(pair.C, delegate { pair.C.DestroyRemoteProjectile(id, false); });
                    ReplicaIn(pair.H, delegate { Reflect(p, pair.player); });
                }
                for (int i = 0; i < 6; i++)
                { pair.Reply(10.1f + i * 0.1f); pair.Tick(pair.C, 10.1f + i * 0.1f); pair.Pump(); }
                Require(pair.CP.pendingReflections.Count == ProjectileReflectionDeliveryChannel.Window
                    && pair.CP.delivery.InboxCount == 1 && pair.C.reflectionSnapshotsApplied == 0,
                    "Full deferred storage dropped a snapshot or consumed beyond its bound.");
                pair.C.removedProjectileIds.Add(pair.id);
                pair.Tick(pair.C, 10.8f);
                Require(pair.CP.pendingReflections.Count == ProjectileReflectionDeliveryChannel.Window
                    && !pair.CP.pendingReflections.ContainsKey(pair.id)
                    && pair.CP.delivery.InboxCount == 0 && pair.C.reflectionSnapshotsApplied == 0,
                    "World retirement did not release bounded staging capacity for the retained inbox entry.");
            });
            Case("lease-discovery-stream-replacement-clears-deferred-observations", delegate {
                LeasePair pair = new LeasePair();
                ReplicaIn(pair.C, delegate { pair.C.DestroyRemoteProjectile(pair.id, false); });
                ReplicaIn(pair.H, delegate { Reflect(pair.original, pair.player); });
                Require(pair.Stage(pair.Snapshot(pair.original)), "Fixture could not stage missing-world result.");
                ProjectileReflectionMessageDelivery old = pair.CP.delivery;
                ReplicaIn(pair.H, pair.H.ClearProjectileReflectionTransport);
                pair.Tick(pair.C, 11.2f); pair.Pump();
                Require(old.Closed && !ReferenceEquals(old, pair.CP.delivery)
                    && pair.CP.pendingReflections.Count == 0 && pair.C.reflectionSnapshotsApplied == 0,
                    "New stream inherited the old deferred observation.");
                Require(pair.Stage(pair.Snapshot(pair.original)), "Fixture could not stage current-stream result.");
                ReflectionTransportPeer peer = pair.CP;
                ReplicaIn(pair.C, pair.C.ClearProjectileReflectionTransport);
                Require(peer.closed && peer.pendingReflections.Count == 0,
                    "Closed transport retained deferred observations.");
            });
            Case("lease-discovery-would-block-retries-without-replacing-query", delegate {
                LeasePair pair = new LeasePair(); pair.blockClientSend = true;
                pair.Tick(pair.C, 10.1f);
                ulong nonce = pair.CP.leaseQueries[pair.id].query.Nonce;
                pair.Tick(pair.C, 10.5f);
                Require(pair.C.reflectionLeaseQueries == 1 && pair.CP.leaseQueries[pair.id].query.Nonce == nonce
                    && pair.CP.delivery.OutboxCount == 1, "WouldBlock duplicated the lookup.");
                pair.blockClientSend = false; pair.Tick(pair.C, 10.8f); pair.Pump();
                pair.Reply(10.8f); pair.Tick(pair.C, 10.8f);
                Require(pair.Cached() != null && pair.original.calls == 0, "Retry failed to complete non-executable lookup.");
            });
            Case("lease-discovery-reply-backpressure-preserves-inbox-query", delegate {
                LeasePair pair = new LeasePair(); pair.Query(10.1f);
                ProjectileReflectionMessage negative = ProjectileReflectionMessageCodec.CreateLeaseReply(
                    ProjectileReflectionMessageCodec.CreateLeaseQuery(pair.id, 100).Lookup,
                    ProjectileReflectionLeaseStatus.Busy, default(ProjectileReflectionLease),
                    default(ProjectileReflectionParticipant));
                for (int i = 0; i < ProjectileReflectionDeliveryChannel.Window; i++)
                {
                    ulong sequence;
                    Require(pair.HP.delivery.TryEnqueue(negative, out sequence), "Fixture could not fill reply outbox.");
                }
                pair.Tick(pair.H, 10.1f);
                Require(pair.HP.delivery.InboxCount == 1 && pair.original.calls == 0,
                    "Backpressure consumed an unanswered query.");
                pair.Pump(); pair.Tick(pair.H, 10.2f); pair.Pump();
                Require(pair.HP.delivery.InboxCount == 0, "Query did not progress after reply capacity returned.");
            });
            Case("lease-discovery-query-nonce-never-wraps", delegate {
                LeasePair pair = new LeasePair(); pair.CP.nextLeaseQuery = ulong.MaxValue - 1;
                pair.Tick(pair.C, 10.1f);
                Require(pair.CP.leaseQueries.Count == 0 && pair.C.reflectionLeaseQueries == 0
                    && pair.CP.nextLeaseQuery == ulong.MaxValue - 1, "Exhausted nonce wrapped or issued a query.");
            });
            Action<LeasePair>[] invalidate = {
                delegate(LeasePair p) { p.C.myFloor++; },
                delegate(LeasePair p) { p.C.sessionEpoch++; },
                delegate(LeasePair p) { p.C.binding++; },
                delegate(LeasePair p) { p.C.wireSessionId = Guid.NewGuid(); },
                delegate(LeasePair p) { p.C.peers[p.Host].connectionGeneration++; },
                delegate(LeasePair p) { p.C.peers[p.Host].incarnationId = Guid.NewGuid(); },
                delegate(LeasePair p) { p.C.recoveryReadiness.ready = false; },
                delegate(LeasePair p) { p.C.identityAdmitted = false; },
                delegate(LeasePair p) { p.C.localSessionLeftNatively = true; }
            };
            for (int i = 0; i < invalidate.Length; i++)
            {
                Action<LeasePair> mutate = invalidate[i];
                Case("lease-discovery-cached-identity-gate-" + i, delegate {
                    LeasePair pair = new LeasePair(); pair.Discover(); mutate(pair);
                    Require(pair.Cached() == null && pair.Replica.calls == 0,
                        "Cached lease survived identity, readiness or lifetime invalidation.");
                });
            }
        }
    }
}
