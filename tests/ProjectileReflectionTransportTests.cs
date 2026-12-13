using System;
using System.Collections.Generic;
using EtgMultiplayer;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
}

namespace EtgMultiplayer
{
    // Unity time, connection state and the physical send boundary are fixtures.
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            internal PeerHandle handle;
            internal Guid participantId, incarnationId;
            internal uint originBinding, connectionGeneration;
            internal uint datagramsSentTo;
            internal int assignedSlot, loadedFloor;
            internal float lastRx, lastTxAt;
            internal bool contentVerified, recoveryRequired, transportRecoveryPending;
        }

        private sealed class Readiness
        {
            internal bool ready = true;
            internal bool AllowGameplayRequest() { return ready; }
        }

        private static EtgMultiplayerPlugin Instance;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Readiness recoveryReadiness = new Readiness();
        private bool IsClient, hosting, sessionStarted = true, TransportReady = true;
        private bool gameOverRequested, settlementFinalized, ClientRecoveryBlocked;
        private bool localSessionLeftNatively;
        private bool identityAdmitted = true;
        private int myFloor = 7, hostFloorCounter = 7, mySlot;
        private uint sessionEpoch = 3, localBinding, currentEnvelopeBinding;
        private Guid wireSessionId, participantId, localIncarnation, branch;
        private object projectileReflectionLifetime = new object();
        private PeerHandle manualPeer;
        private Func<byte[], PeerHandle, SendResult> send;
        private ITransport activeTransport;
        private long nativeLeaveSendsBlocked, sendAttempts, sendNotConnected, sendInvalidPackets;
        private long sendErrors, packetsOutDroppedNoTransport, sendUnknownOpcodes, sendBulkPaused;
        private long packetsOut, sendWouldBlock, sendDropped, sendNotAttempted;
        private float lastStateBackpressureAt;
        private static bool CanBorrowEnvelopeInner(byte type) { return false; }
        private byte[] BorrowEnvelopeInnerBuffer(int length) { throw new NotSupportedException(); }
        private int dispatches, invalidPackets;
        private int snapshotApplyAttempts, snapshotsApplied;
        private bool snapshotMetadataReady = true;
        private Action<ProjectileReflectionMessageDelivery, Dictionary<uint, ulong>> snapshotPublisher;
        private sealed class PendingReflectionLeaseQuery { }
        private Func<ProjectileReflectionMessage, bool> leaseLookup;
        private int leaseQueryTicks, leaseQueryBinds, leaseQueryDrops;
        private ReflectionTransportPeer discoveryOwner;
        private ProjectileReflectionMessageDelivery discoveryChannel;
        // Keep discovery isolated here, but observe its exact lifetime boundary.
        partial void ReleaseLeaseChannel(ReflectionTransportPeer peer, ProjectileReflectionMessageDelivery channel)
        {
            if (discoveryOwner == null || !ReferenceEquals(discoveryOwner, peer)
                || !ReferenceEquals(discoveryChannel, channel)) return;
            discoveryOwner = null;
            discoveryChannel = null;
            leaseQueryDrops++;
        }
        private void QueueProjectileReflectionLeaseQueries(ReflectionTransportPeer peer, float now)
        {
            if (!IsClient || !ReflectionTransportPeerCurrent(peer) || !peer.ready || peer.delivery == null
                || peer.delivery.Closed) return;
            if (discoveryOwner == null)
            {
                discoveryOwner = peer;
                discoveryChannel = peer.delivery;
                leaseQueryBinds++;
            }
            Require(ReferenceEquals(discoveryOwner, peer) && ReferenceEquals(discoveryChannel, peer.delivery),
                "Stale discovery owner survived stream replacement.");
            leaseQueryTicks++;
        }
        private bool HandleProjectileReflectionLeaseLookup(ReflectionTransportPeer peer,
            ProjectileReflectionMessage message)
        {
            if (message.Kind != ProjectileReflectionMessageKind.LeaseQuery
                && message.Kind != ProjectileReflectionMessageKind.LeaseReply) return false;
            return leaseLookup != null && leaseLookup(message);
        }
        private void PublishProjectileReflectionSnapshots(ProjectileReflectionMessageDelivery channel,
            Dictionary<uint, ulong> versions)
        { if (snapshotPublisher != null) snapshotPublisher(channel, versions); }
        private void ApplyPendingProjectileReflectionSnapshots(ReflectionTransportPeer peer) { }
        private bool HandleProjectileReflectionSnapshot(ReflectionTransportPeer peer,
            ProjectileReflectionReplicaState snapshot)
        { return ApplyProjectileReflectionSnapshot(snapshot, peer.delivery.Route); }
        private bool ApplyProjectileReflectionSnapshot(ProjectileReflectionReplicaState snapshot,
            ProjectileReflectionDeliveryRoute route)
        {
            Require(IsClient && route.Local.Slot == mySlot
                && route.Local.ConnectionGeneration == localBinding, "Snapshot application lost canonical route.");
            snapshotApplyAttempts++;
            if (!snapshotMetadataReady) return false;
            snapshotsApplied++;
            return true;
        }
        private long worldPacketsDroppedNoSession, envelopeRejects, envelopeSessionRejects, wireSessionRejects;
        private long envelopeFloorRejects, envSrcMismatch, envSrcMismatchChunk, envChunkToDispatch;
        private long envChunkEpochRejectsEver, envBeginEpochRejectsEver, envEndEpochRejectsEver;
        private long envDeathEpochRejectsEver, envRemoveEpochRejectsEver, envSessionGoopOpRejects;
        private long envChunkWireRejectsEver, envBeginWireRejectsEver, envEndWireRejectsEver;
        private long envFloorRejectsChunk, envChunkFloorRejectsEver, envBeginFloorRejectsEver;
        private long envEndFloorRejectsEver, envFloorGoopOpRejects;
        private const byte MsgWorldEnvelope = WireProtocol.MsgWorldEnvelope;
        private const int WorldEnvelopeSize = WireProtocol.EnvelopeSize;
        private const byte MsgEnemyDeath = 0x1A, MsgPlayerViewport = 0x7B;
        private const byte MsgGoopOps = 0x48, MsgGoopBaselineBegin = 0x4D, MsgGoopChunk = 0x4E, MsgGoopBaselineEnd = 0x4F;
        private enum FloorPacketTraceGate { Epoch, Wire, Floor, PoseRoute, Source, Dispatch }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private uint LocalOriginBinding() { return localBinding; }
        private void EnsureWireSession()
        {
            if (wireSessionId == Guid.Empty)
                throw new InvalidOperationException("Wire session creation is outside this fixture.");
        }
        private Guid EnsureLocalIncarnation() { return localIncarnation; }
        private Guid CurrentBranchId() { return branch; }
        private Peer FindPeerBySlot(int slot)
        {
            foreach (Peer peer in peers.Values) if (peer.assignedSlot == slot) return peer;
            return null;
        }
        private bool RemoteIdentityAdmitted(int slot, uint binding, Peer identity)
        { return identityAdmitted && slot == 0 && binding == identity.originBinding; }
        private void LogBoth(string message) { }
        private void NotePeerTrace(Peer peer, byte type, byte channel, bool outgoing) { }
        private void ProfileSend(int length) { }

        private class FixtureTransport : ITransport
        {
            private readonly Func<byte[], PeerHandle, SendResult> sender;
            internal FixtureTransport(Func<byte[], PeerHandle, SendResult> sender) { this.sender = sender; }
            public TransportState State { get { return default(TransportState); } }
            public int MaxDatagramBytes { get { return WireProtocol.DatagramBudget; } }
            public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer, int offset, int count)
            {
                Require(policy.Channel == ChannelId.Control && policy.Delivery == DeliveryKind.ReliableNoNagle,
                    "Reflection bypassed its authoritative control delivery policy.");
                Require(offset == 0 && count == buffer.Length, "Unexpected physical buffer range.");
                return sender(buffer, peer);
            }
            public ReceiveResult Receive(out ReceivedPacket packet)
            { packet = default(ReceivedPacket); throw new InvalidOperationException("Physical receive is outside this fixture."); }
            public void Close(PeerHandle peer, DisconnectReason reason) { }
            public void Dispose() { }
        }

        // The real send member only inspects this type for Bulk congestion; reflection is Control.
        private sealed class SteamSocketsTransport : FixtureTransport
        {
            internal SteamSocketsTransport() : base(null) { }
            internal bool IsPeerCongested(PeerHandle peer)
            { throw new InvalidOperationException("SDK congestion is outside this fixture."); }
        }
        private void ProfileInvalidPacket(byte type) { invalidPackets++; }
        private void TraceFloorTransitionPacket(byte type, FloorPacketTraceGate gate) { }
        private void ViewportGateRejected(string gate, string detail) { }
        private void ApplyEnvelopedRemotePose(byte[] packet, PeerHandle source, WireEnvelope envelope)
        { throw new InvalidOperationException("Pose dispatch is outside this fixture."); }

        // Parent world dispatchers are not compiled; their actual call sites are separately AST-checked.
        private void HandleWorldPacket(byte[] packet, PeerHandle source) { DispatchReflection(packet, source); }
        private void HandleClientWorldPacket(byte[] packet, PeerHandle source) { DispatchReflection(packet, source); }
        private void DispatchReflection(byte[] packet, PeerHandle source)
        {
            if (packet[4] != ProjectileReflectionTransportWire.Message)
                throw new InvalidOperationException("Non-reflection dispatch is outside this fixture.");
            dispatches++;
            HandleProjectileReflectionTransport(packet, source);
        }

        private T In<T>(Func<T> action)
        {
            EtgMultiplayerPlugin previous = Instance;
            Instance = this;
            try { return action(); }
            finally { Instance = previous; }
        }
        private void In(Action action) { In(delegate { action(); return true; }); }
        private void Tick(float now) { UnityEngine.Time.unscaledTime = now; In(TickProjectileReflectionTransport); }

        private sealed class Datagram
        {
            internal EtgMultiplayerPlugin sender;
            internal PeerHandle target;
            internal byte[] bytes, inner;
            internal byte kind;
        }

        private sealed class Pair
        {
            internal readonly EtgMultiplayerPlugin H = new EtgMultiplayerPlugin();
            internal readonly EtgMultiplayerPlugin C = new EtgMultiplayerPlugin();
            internal readonly PeerHandle Host = new PeerHandle { id = 1 }, Client = new PeerHandle { id = 2 };
            internal readonly Queue<Datagram> pending = new Queue<Datagram>();
            internal readonly List<Datagram> sent = new List<Datagram>();
            internal Func<Datagram, bool> drop;
            internal Func<Datagram, SendResult> outcome;
            internal Action<Datagram> onSend;

            internal Pair()
            {
                UnityEngine.Time.unscaledTime = 0;
                H.hosting = true; C.IsClient = true; C.mySlot = 1; C.manualPeer = Host;
                H.wireSessionId = C.wireSessionId = Guid.NewGuid();
                H.participantId = Guid.NewGuid(); C.participantId = Guid.NewGuid();
                H.localIncarnation = Guid.NewGuid(); C.localIncarnation = Guid.NewGuid();
                H.branch = Guid.NewGuid(); C.branch = Guid.NewGuid();
                H.localBinding = 11; C.localBinding = 22;
                H.peers[Client] = new Peer { handle = Client, assignedSlot = 1, participantId = C.participantId,
                    incarnationId = Guid.NewGuid(), originBinding = 22, connectionGeneration = 5,
                    contentVerified = true, loadedFloor = 7 };
                C.peers[Host] = new Peer { handle = Host, assignedSlot = 0, participantId = H.participantId,
                    connectionGeneration = 9, loadedFloor = 7 };
                C.remotePlayers[0] = new Peer { handle = Host, assignedSlot = 0, participantId = H.participantId,
                    originBinding = 11, loadedFloor = 7 };
                H.send = delegate(byte[] packet, PeerHandle target) { return Send(H, packet, target); };
                C.send = delegate(byte[] packet, PeerHandle target) { return Send(C, packet, target); };
                H.activeTransport = new FixtureTransport(H.send);
                C.activeTransport = new FixtureTransport(C.send);
            }

            private SendResult Send(EtgMultiplayerPlugin sender, byte[] packet, PeerHandle target)
            {
                WireEnvelope envelope; string error;
                Require(packet != null && packet.Length <= WireProtocol.DatagramBudget
                    && EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out error), "Invalid game envelope.");
                envelope = ReadEnvelope(packet);
                Require(envelope.Scope == WireProtocol.ScopeFloor && envelope.Floor == 7, "Reflection lost floor scope.");
                byte[] inner = new byte[envelope.InnerLength];
                Array.Copy(packet, WireProtocol.EnvelopeSize, inner, 0, inner.Length);
                Require(ProjectileReflectionTransportWire.Validate(inner), "Invalid reflection transport frame.");
                Datagram item = new Datagram { sender = sender, target = target, bytes = (byte[])packet.Clone(),
                    inner = inner, kind = inner[6] };
                sent.Add(item);
                if (onSend != null) onSend(item);
                SendResult result = outcome == null ? SendResult.Sent : outcome(item);
                if (result == SendResult.Sent && (drop == null || !drop(item))) pending.Enqueue(item);
                return result;
            }

            internal void Pump()
            {
                int count = 0;
                while (pending.Count > 0)
                {
                    Require(++count < 256, "Unbounded fixture pump.");
                    Datagram item = pending.Dequeue();
                    EtgMultiplayerPlugin receiver = item.sender == H ? C : H;
                    PeerHandle source = item.sender == H ? Host : Client;
                    receiver.In(delegate { receiver.HandleWorldEnvelope(item.bytes, source); });
                }
            }

            internal void Start()
            {
                H.Tick(0); C.Tick(0); Pump();
                Require(H.reflectionTransportPeers.ContainsKey(Client) && C.reflectionTransportPeers.ContainsKey(Host)
                    && H.reflectionTransportPeers[Client].ready && C.reflectionTransportPeers[Host].ready,
                    "Handshake did not complete.");
            }

            internal bool Queue(bool host, ProjectileReflectionMessage message)
            {
                EtgMultiplayerPlugin p = host ? H : C;
                return p.In(delegate { return p.QueueProjectileReflectionMessage(host ? Client : Host, message); });
            }
            internal ReflectionTransportInbound Peek(bool host)
            {
                EtgMultiplayerPlugin p = host ? H : C;
                return p.In(delegate {
                    ReflectionTransportInbound inbound;
                    return p.PeekProjectileReflectionMessage(host ? Client : Host, out inbound) ? inbound : null;
                });
            }
            internal void Receive(EtgMultiplayerPlugin receiver, byte[] inner, uint binding, PeerHandle source)
            {
                byte[] wrapped = EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, 7, 3, H.wireSessionId, binding);
                receiver.In(delegate { receiver.HandleWorldEnvelope(wrapped, source); });
            }
            internal ProjectileReflectionDeliveryRoute Route { get { return H.reflectionTransportPeers[Client].delivery.Route; } }
            internal ProjectileReflectionMessage Message(ProjectileReflectionMessageKind kind, int bytes)
            {
                ProjectileReflectionDeliveryRoute route = Route;
                ProjectileReflectionLease lease = new ProjectileReflectionLease(route.WireSession, route.Branch,
                    route.AuthorityIncarnation, route.Floor, 91, 1);
                if (kind == ProjectileReflectionMessageKind.LeaseQuery)
                    return ProjectileReflectionMessageCodec.CreateLeaseQuery(91, 19);
                if (kind == ProjectileReflectionMessageKind.LeaseReply)
                    return ProjectileReflectionMessageCodec.CreateLeaseReply(
                        ProjectileReflectionMessageCodec.CreateLeaseQuery(91, 19).Lookup,
                        ProjectileReflectionLeaseStatus.Available, lease, route.Local);
                if (kind == ProjectileReflectionMessageKind.Snapshot)
                    return ProjectileReflectionMessageCodec.CreateSnapshot(ProjectileReflectionReplicaState.Create(
                        lease, route.Local, 9, ProjectileReflectionStateCodec.Encode(lease,
                            new ProjectileReflectionObservation { SpriteId = -1, ScaleX = 1, ScaleY = 1, ScaleZ = 1 }, null)));
                byte[] invocation = ProjectileReflectionObservationCodec.EncodeInvocation(lease,
                    new ProjectileReflectionInvocation { NewOwner = new ProjectileReflectionActor(
                        ProjectileReflectionActorKind.Player, 0, route.Remote), MinimumSpeed = 15, Scale = 1, Damage = 1 });
                ProjectileReflectionRequest request = new ProjectileReflectionRequest(lease, route.Remote, 1, 1,
                    ProjectileReflectionObservationCodec.Hash(invocation));
                bool state = kind == ProjectileReflectionMessageKind.Released || kind == ProjectileReflectionMessageKind.Grant;
                bool result = kind == ProjectileReflectionMessageKind.Applied || kind == ProjectileReflectionMessageKind.Result;
                byte[] payload = state || result ? new byte[Math.Max(1, bytes)] : null;
                return ProjectileReflectionMessageCodec.Create(kind, request,
                    kind == ProjectileReflectionMessageKind.Request ? new ProjectileReflectionParticipant() : route.Remote,
                    state ? ProjectileReflectionObservationCodec.Hash(payload) : result ? 37u : 0u,
                    result ? ProjectileReflectionObservationCodec.Hash(payload) : 0u,
                    result ? TxnState.Executed : TxnState.Unknown, invocation, payload);
            }
        }

        private static int checks, failures;
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private static void Check(string name, Action action)
        {
            checks++;
            try { action(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + ": " + error.Message); }
        }
        private static WireEnvelope ReadEnvelope(byte[] bytes)
        {
            WireEnvelope envelope; string error;
            Require(EnvelopeCodec.TryRead(bytes, bytes.Length, out envelope, out error), "Envelope did not decode.");
            return envelope;
        }

        private static void HandshakeCases()
        {
            Check("transport-authoritative-send-policy", delegate {
                Pair p = new Pair();
                byte[] hello = ProjectileReflectionTransportWire.EncodeHello(1, 1, Guid.NewGuid(), 22, 11);
                SendResult result = p.C.In(delegate { return p.C.TrySendWorldPacketToPeer(hello, p.Host); });
                Require(result == SendResult.Sent && p.C.sendUnknownOpcodes == 0 && p.sent.Count == 1,
                    "The real game sender rejected the reflection opcode.");
            });
            Check("transport-correlated-canonical-handshake", delegate {
                Pair p = new Pair(); p.Start();
                Require(p.Route.Branch == p.H.branch && p.Route.Branch != p.C.branch
                    && p.Route.Remote.Incarnation == p.H.peers[p.Client].incarnationId
                    && p.Route.Remote.Incarnation != p.C.localIncarnation
                    && p.C.reflectionTransportPeers[p.Host].delivery.Route.Same(p.Route.Reverse()),
                    "Local-only identity was mistaken for the host's canonical identity.");
                Require(p.sent.Count == 3 && p.H.dispatches == 2 && p.C.dispatches == 1, "Handshake did not traverse envelopes.");
            });
            foreach (byte lostKind in new byte[] { 1, 2, 3 })
            {
                byte lost = lostKind;
                Check("transport-handshake-retries-" + lost, delegate {
                    Pair p = new Pair(); bool dropped = false;
                    p.drop = delegate(Datagram item) { if (!dropped && item.kind == lost) { dropped = true; return true; } return false; };
                    p.H.Tick(0); p.C.Tick(0); p.Pump();
                    p.H.Tick(0.25f); p.C.Tick(0.25f); p.Pump();
                    Require(dropped && p.H.reflectionTransportPeers[p.Client].ready
                        && p.C.reflectionTransportPeers[p.Host].ready, "Lost handshake stage did not recover.");
                });
            }
            Check("transport-no-application-before-accept", delegate {
                Pair p = new Pair(); p.drop = delegate(Datagram item) { return item.kind == 3; };
                p.H.Tick(0); p.C.Tick(0); p.Pump();
                Require(!p.H.reflectionTransportPeers[p.Client].ready
                    && !p.Queue(true, p.Message(ProjectileReflectionMessageKind.Grant, 1)), "Offer alone authorized host delivery.");
                Require(p.Queue(false, p.Message(ProjectileReflectionMessageKind.Request, 0)), "Client readiness was not retained.");
                p.C.Tick(0.1f); p.Pump();
                Require(p.Peek(true) == null, "Host accepted business data without matching Accept.");
            });
            Check("transport-hello-rate-and-would-block", delegate {
                Pair p = new Pair(); p.outcome = delegate { return SendResult.WouldBlock; };
                p.C.Tick(0); p.C.Tick(0.24f);
                Require(p.sent.Count == 1 && p.pending.Count == 0, "Hello retried before its deadline.");
                p.C.Tick(0.25f);
                Require(p.sent.Count == 2, "WouldBlock lost handshake retry.");
                p.outcome = null; p.C.Tick(0.5f); p.Pump();
                Require(p.H.reflectionTransportPeers[p.Client].ready, "Handshake did not resume.");
            });
            Check("transport-client-clear-rejects-old-offer", delegate {
                Pair p = new Pair(); p.Start();
                Datagram offer = p.sent[1];
                p.C.In(p.C.ClearProjectileReflectionTransport); p.C.Tick(0.1f);
                p.C.In(delegate { p.C.HandleWorldEnvelope(offer.bytes, p.Host); });
                Require(!p.C.reflectionTransportPeers[p.Host].ready, "Old challenge authorized a new client scope.");
                p.Pump();
                Require(p.C.reflectionTransportPeers[p.Host].ready
                    && p.C.reflectionTransportPeers[p.Host].clientGeneration == 2, "Fresh client handshake did not recover.");
            });
            Check("transport-host-clear-renews-stream", delegate {
                Pair p = new Pair(); p.Start();
                Guid stream = p.Route.Stream;
                p.H.In(p.H.ClearProjectileReflectionTransport);
                p.C.Tick(1); p.Pump();
                Require(p.Route.Stream != stream && p.H.reflectionTransportPeers[p.Client].hostGeneration == 2
                    && p.C.reflectionTransportPeers[p.Host].delivery.Route.Stream == p.Route.Stream,
                    "One-sided host retirement reused a stream or stayed disconnected.");
            });
            Check("transport-equal-generation-conflicting-route-rejected", delegate {
                Pair p = new Pair(); p.Start(); ReflectionTransportPeer link = p.H.reflectionTransportPeers[p.Client];
                ProjectileReflectionDeliveryRoute forged = new ProjectileReflectionDeliveryRoute(p.Route.WireSession,
                    p.Route.Branch, p.Route.AuthorityIncarnation, p.Route.Floor, Guid.NewGuid(), p.Route.Local, p.Route.Remote);
                byte[] offer = ProjectileReflectionTransportWire.EncodeOffer(2, link.clientGeneration,
                    link.challenge, link.hostGeneration, forged);
                p.Receive(p.C, offer, 11, p.Host);
                Require(p.C.reflectionTransportPeers[p.Host].delivery.Route.Stream == p.Route.Stream
                    && p.C.reflectionTransportRejected == 1, "Equal generation changed its established stream.");
            });
        }

        private static void DeliveryCases()
        {
            foreach (ProjectileReflectionMessageKind value in Enum.GetValues(typeof(ProjectileReflectionMessageKind)))
            {
                ProjectileReflectionMessageKind kind = value;
                Check("transport-game-envelope-" + kind, delegate {
                    Pair p = new Pair(); p.Start();
                    bool host = kind == ProjectileReflectionMessageKind.Release || kind == ProjectileReflectionMessageKind.Grant
                        || kind == ProjectileReflectionMessageKind.Result || kind == ProjectileReflectionMessageKind.Snapshot
                        || kind == ProjectileReflectionMessageKind.LeaseReply;
                    Require(p.Queue(host, p.Message(kind, 3)), "Business message enqueue failed.");
                    (host ? p.H : p.C).Tick(0.1f); p.Pump();
                    ReflectionTransportInbound inbound = p.Peek(!host);
                    Require(inbound != null && inbound.message.Kind == kind, "Business message was not available to the authority consumer.");
                    ReflectionTransportPeer sender = host ? p.H.reflectionTransportPeers[p.Client] : p.C.reflectionTransportPeers[p.Host];
                    Require(sender.delivery.OutboxCount == 0 && inbound.channel.InboxCount == 1, "Storage ACK executed or discarded inbox work.");
                    EtgMultiplayerPlugin receiver = host ? p.C : p.H;
                    Require(receiver.In(delegate { return receiver.ConsumeProjectileReflectionMessage(inbound); })
                        && !receiver.In(delegate { return receiver.ConsumeProjectileReflectionMessage(inbound); }), "Inbox was consumed more than once.");
                });
            }
            Check("transport-maximum-game-datagram", delegate {
                Pair p = new Pair(); p.Start();
                Require(p.Queue(true, p.Message(ProjectileReflectionMessageKind.Grant,
                    ProjectileReflectionMessageCodec.MaximumStateBytes)), "Maximum state was rejected.");
                p.H.Tick(0.1f); p.Pump();
                Require(p.sent.Count > 3 && p.sent[3].bytes.Length == WireProtocol.DatagramBudget && p.Peek(false) != null,
                    "World header was not included in the datagram budget.");
            });
            Check("transport-data-and-ack-loss-do-not-execute", delegate {
                Pair p = new Pair(); p.Start(); bool dataLost = false, ackLost = false;
                p.drop = delegate(Datagram item) {
                    if (item.kind != ProjectileReflectionTransportWire.Delivery) return false;
                    if (item.sender == p.C && !dataLost) { dataLost = true; return true; }
                    if (item.sender == p.H && !ackLost) { ackLost = true; return true; }
                    return false;
                };
                Require(p.Queue(false, p.Message(ProjectileReflectionMessageKind.Request, 0)), "No request.");
                p.C.Tick(0.1f); p.Pump(); p.C.Tick(0.36f); p.Pump();
                ReflectionTransportInbound before = p.Peek(true);
                Require(dataLost && ackLost && before != null && before.channel.InboxCount == 1
                    && p.C.reflectionTransportPeers[p.Host].delivery.OutboxCount == 1, "Lost ACK discarded retained work.");
                p.C.Tick(0.62f); p.Pump();
                Require(p.Peek(true).sequence == before.sequence && before.channel.InboxCount == 1
                    && p.C.reflectionTransportPeers[p.Host].delivery.OutboxCount == 0, "Duplicate retry created extra work.");
            });
            Check("transport-window-and-per-tick-send-budget", delegate {
                Pair p = new Pair(); p.Start();
                for (int i = 0; i < 16; i++) Require(p.Queue(false, p.Message(ProjectileReflectionMessageKind.Request, 0)), "Window filled early.");
                Require(!p.Queue(false, p.Message(ProjectileReflectionMessageKind.Request, 0)), "Window overflow.");
                int sent = p.sent.Count; p.C.Tick(0.1f);
                Require(p.sent.Count - sent == 8, "One peer exceeded its tick budget.");
                p.Pump(); p.C.Tick(0.2f); p.Pump();
                Require(p.C.reflectionTransportPeers[p.Host].delivery.OutboxCount == 0
                    && p.H.reflectionTransportPeers[p.Client].delivery.InboxCount == 16, "Bounded window lost messages.");
            });
            Check("transport-stale-inbound-cannot-consume-new-stream", delegate {
                Pair p = new Pair(); p.Start();
                Require(p.Queue(false, p.Message(ProjectileReflectionMessageKind.Request, 0)), "No request.");
                p.C.Tick(0.1f); p.Pump(); ReflectionTransportInbound old = p.Peek(true);
                p.H.In(p.H.ClearProjectileReflectionTransport); p.C.Tick(1); p.Pump();
                Require(p.Queue(false, p.Message(ProjectileReflectionMessageKind.Request, 0)), "No new request.");
                p.C.Tick(1.1f); p.Pump();
                Require(!p.H.In(delegate { return p.H.ConsumeProjectileReflectionMessage(old); })
                    && p.Peek(true) != null && p.Peek(true).sequence == 1, "Old token consumed a reused sequence.");
            });
            Check("transport-send-reentry-closes-old-window", delegate {
                Pair p = new Pair(); p.Start();
                for (int i = 0; i < 3; i++) Require(p.Queue(false, p.Message(ProjectileReflectionMessageKind.Request, 0)), "No queued request.");
                ReflectionTransportPeer old = p.C.reflectionTransportPeers[p.Host];
                p.onSend = delegate(Datagram item) { if (item.sender == p.C && item.kind == 4) p.C.ClearProjectileReflectionTransport(); };
                int count = p.sent.Count; p.C.Tick(0.1f);
                Require(old.closed && p.sent.Count - count == 1 && p.C.reflectionTransportPeers.Count == 0,
                    "Reentrant retirement kept flushing the old window.");
            });
            Check("transport-grant-reentry-shares-inbox-and-send-budgets", delegate {
                Pair p = new Pair(); p.Start();
                for (int i = 0; i < 16; i++)
                    Require(p.Queue(true, p.Message(ProjectileReflectionMessageKind.Grant, 3)), "No queued grant.");
                p.H.Tick(0.1f); p.Pump(); p.H.Tick(0.2f); p.Pump();
                for (int i = 0; i < 16; i++)
                    Require(p.Queue(false, p.Message(ProjectileReflectionMessageKind.Request, 0)), "No queued request.");
                ReflectionTransportPeer link = p.C.reflectionTransportPeers[p.Host];
                int handled = 0;
                bool completedInside = false;
                p.C.inboundProjectileReflectionGrant = delegate(ReflectionTransportPeer peer,
                    ProjectileReflectionMessage message) {
                    handled++;
                    Require(peer.delivery.InboxCount == 16 - handled,
                        "A granted callback could see its own unconsumed inbound message.");
                    if (handled <= 2)
                    {
                        bool outermost = handled == 1;
                        p.C.Tick(0.3f); p.C.Tick(0.3f); p.C.Tick(0.3f);
                        if (outermost) completedInside = handled == 8;
                    }
                    return true;
                };
                int sent = p.sent.Count;
                int queryTicks = p.C.leaseQueryTicks;
                p.C.Tick(0.3f);
                Require(completedInside && handled == 8 && link.delivery.InboxCount == 8
                    && p.sent.Count - sent == 8 && p.C.leaseQueryTicks - queryTicks == 1
                    && p.C.leaseQueryBinds == 1 && p.C.leaseQueryDrops == 0,
                    "Nested grants reset a shared budget, repeated maintenance, or could not progress.");
                p.Pump(); sent = p.sent.Count;
                p.C.Tick(0.4f);
                Require(handled == 16 && link.delivery.InboxCount == 0 && p.sent.Count - sent == 8,
                    "The next root tick lost its fresh budget or repeated a consumed grant.");
            });
            Check("transport-nongrant-callback-cannot-reenter-tick", delegate {
                Pair p = new Pair(); p.Start();
                Require(p.Queue(true, p.Message(ProjectileReflectionMessageKind.LeaseReply, 0)), "No lease reply.");
                p.H.Tick(0.1f); p.Pump();
                int handled = 0;
                p.C.leaseLookup = delegate(ProjectileReflectionMessage message) {
                    handled++;
                    p.C.Tick(0.2f);
                    Require(handled == 1 && p.C.reflectionTransportPeers[p.Host].delivery.InboxCount == 1,
                        "A non-grant callback reentered its own pending message.");
                    return true;
                };
                p.C.Tick(0.2f);
                Require(handled == 1 && p.Peek(false) == null && !p.C.reflectionTransportBusy,
                    "The non-grant message did not finish once.");
            });
            Check("transport-ready-idle-allocation", delegate {
                Pair pair = new Pair(); pair.Start();
                for (int tick = 0; tick < 200; tick++) pair.C.Tick(0.05f);
                Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                    typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
                int sentCount = pair.sent.Count;
                UnityEngine.Time.unscaledTime = 0.05f;
                Instance = pair.C;
                long before = allocated();
                for (int tick = 0; tick < 10000; tick++) pair.C.TickProjectileReflectionTransport();
                long bytes = allocated() - before;
                Console.WriteLine("REFLECTION_IDLE ticks=10000 bytes=" + bytes);
                Require(pair.sent.Count == sentCount, "Idle ticks unexpectedly sent packets.");
                Require(bytes == 0, "Ready idle reflection tick allocates.");
            });
            Check("transport-grant-exception-restores-root-tick", delegate {
                Pair p = new Pair(); p.Start();
                Require(p.Queue(true, p.Message(ProjectileReflectionMessageKind.Grant, 3)), "No grant.");
                p.H.Tick(0.1f); p.Pump();
                p.C.inboundProjectileReflectionGrant = delegate {
                    throw new InvalidOperationException("Synthetic grant handler failure.");
                };
                bool caught = false;
                try { p.C.Tick(0.2f); }
                catch (InvalidOperationException) { caught = true; }
                Dictionary<PeerHandle, ReflectionTransportTickBudget> retained = p.C.reflectionTransportTickBudgets;
                bool clearedAfterFailure = retained != null && retained.Count == 0;
                Require(caught && !p.C.reflectionTransportBusy && !p.C.reflectionTransportGrantDispatch
                    && p.Peek(false) == null,
                    "A failed grant left a live tick scope or an executable copy of itself.");
                int handled = 0;
                p.C.inboundProjectileReflectionGrant = delegate { handled++; return true; };
                Require(p.Queue(true, p.Message(ProjectileReflectionMessageKind.Grant, 3)), "No follow-up grant.");
                p.H.Tick(0.3f); p.Pump(); p.C.Tick(0.3f);
                Require(handled == 1, "A failed grant suppressed a later root tick.");
                Require(clearedAfterFailure
                    && ReferenceEquals(retained, p.C.reflectionTransportTickBudgets)
                    && p.C.reflectionTransportTickBudgets.Count == 0,
                    "A completed root tick did not retain an empty budget container.");
            });
            foreach (bool throwFirst in new[] { false, true })
            {
                bool exceptional = throwFirst;
                Check(exceptional ? "transport-tick-budget-container-reused-after-exception"
                    : "transport-tick-budget-container-reused", delegate {
                    Pair pair = new Pair(); pair.Start();
                    List<Dictionary<PeerHandle, ReflectionTransportTickBudget>> containers =
                        new List<Dictionary<PeerHandle, ReflectionTransportTickBudget>>();
                    int handled = 0;
                    bool cleared = true;
                    pair.C.inboundProjectileReflectionGrant = delegate {
                        handled++;
                        Dictionary<PeerHandle, ReflectionTransportTickBudget> container = pair.C.reflectionTransportTickBudgets;
                        containers.Add(container);
                        ReflectionTransportTickBudget budget = container[pair.Host];
                        Require(container.Count == 1 && budget.consumed == 1 && budget.sent == 0,
                            "A root tick inherited the preceding tick's budget data.");
                        if (exceptional && handled == 1)
                            throw new InvalidOperationException("Synthetic budget callback failure.");
                        return true;
                    };
                    for (int tick = 0; tick < 2; tick++)
                    {
                        Require(pair.Queue(true, pair.Message(ProjectileReflectionMessageKind.Grant, 3)), "No budget grant.");
                        pair.H.Tick(0.1f + tick * 0.2f); pair.Pump();
                        bool caught = false;
                        try { pair.C.Tick(0.2f + tick * 0.2f); }
                        catch (InvalidOperationException error)
                        {
                            if (error.Message != "Synthetic budget callback failure.") throw;
                            caught = true;
                        }
                        Require(caught == (exceptional && tick == 0) && handled == tick + 1
                            && !pair.C.reflectionTransportBusy && !pair.C.reflectionTransportGrantDispatch
                            && pair.Peek(false) == null, "A root tick did not complete its grant scope.");
                        cleared &= ReferenceEquals(containers[tick], pair.C.reflectionTransportTickBudgets)
                            && containers[tick].Count == 0;
                    }
                    Require(cleared && ReferenceEquals(containers[0], containers[1]),
                        "Root ticks did not reuse and clear the same budget container.");
                });
            }
        }

        private static void GateCases()
        {
            Check("transport-source-binding-and-claimed-slot", delegate {
                Pair p = new Pair(); p.Start(); byte[] hello = p.sent[0].inner;
                int sent = p.sent.Count;
                p.Receive(p.H, hello, 23, p.Client);
                p.Receive(p.H, hello, 22, new PeerHandle { id = 99 });
                byte[] wrongSlot = (byte[])hello.Clone(); wrongSlot[5] = 2;
                p.Receive(p.H, wrongSlot, 22, p.Client);
                p.Receive(p.C, p.sent[1].inner, 11, new PeerHandle { id = 99 });
                Require(p.sent.Count == sent && p.H.reflectionTransportRejected == 3
                    && p.C.envSrcMismatch == 1, "Unauthenticated source advanced the handshake.");
            });
            Check("transport-real-envelope-gates", delegate {
                Pair p = new Pair(); p.Start(); byte[] hello = p.sent[0].inner;
                byte[][] packets = {
                    EnvelopeCodec.Write(hello, WireProtocol.ScopeFloor, 7, 4, p.H.wireSessionId, 22),
                    EnvelopeCodec.Write(hello, WireProtocol.ScopeFloor, 7, 3, Guid.NewGuid(), 22),
                    EnvelopeCodec.Write(hello, WireProtocol.ScopeFloor, 8, 3, p.H.wireSessionId, 22)
                };
                int before = p.H.dispatches;
                foreach (byte[] bytes in packets) p.H.In(delegate { p.H.HandleWorldEnvelope(bytes, p.Client); });
                Require(p.H.dispatches == before && p.H.envelopeSessionRejects == 1 && p.H.wireSessionRejects == 1
                    && p.H.envelopeFloorRejects == 1, "Epoch, wire or floor gate was bypassed.");
            });
            string[] gates = { "connection-object", "generation", "binding", "participant", "incarnation",
                "content", "loaded-floor", "timeout", "peer-recovery", "transport-recovery" };
            foreach (string value in gates)
            {
                string gate = value;
                Check("transport-host-peer-gate-" + gate, delegate {
                    Pair p = new Pair(); p.Start(); ReflectionTransportPeer old = p.H.reflectionTransportPeers[p.Client];
                    Peer peer = p.H.peers[p.Client];
                    if (gate == "connection-object") p.H.peers[p.Client] = new Peer();
                    else if (gate == "generation") peer.connectionGeneration++;
                    else if (gate == "binding") peer.originBinding++;
                    else if (gate == "participant") peer.participantId = Guid.NewGuid();
                    else if (gate == "incarnation") peer.incarnationId = Guid.NewGuid();
                    else if (gate == "content") peer.contentVerified = false;
                    else if (gate == "loaded-floor") peer.loadedFloor++;
                    else if (gate == "timeout") peer.lastRx = PeerTimeout;
                    else if (gate == "peer-recovery") peer.recoveryRequired = true;
                    else peer.transportRecoveryPending = true;
                    Require(!p.Queue(true, p.Message(ProjectileReflectionMessageKind.Grant, 1)), "Stale host peer could enqueue.");
                    p.H.Tick(0.1f);
                    Require(old.closed && p.H.reflectionTransportPeers.Count == 0, "Stale host peer was not retired.");
                });
            }
            foreach (string value in new string[] { "identity-object", "identity-binding", "identity-participant", "admission", "host-handle" })
            {
                string gate = value;
                Check("transport-client-identity-gate-" + gate, delegate {
                    Pair p = new Pair(); p.Start(); ReflectionTransportPeer old = p.C.reflectionTransportPeers[p.Host];
                    if (gate == "identity-object") p.C.remotePlayers[0] = new Peer();
                    else if (gate == "identity-binding") p.C.remotePlayers[0].originBinding++;
                    else if (gate == "identity-participant") p.C.remotePlayers[0].participantId = Guid.NewGuid();
                    else if (gate == "admission") p.C.identityAdmitted = false;
                    else p.C.manualPeer = new PeerHandle { id = 99 };
                    Require(!p.Queue(false, p.Message(ProjectileReflectionMessageKind.Request, 0)), "Stale client identity could enqueue.");
                    p.C.Tick(0.1f); Require(old.closed, "Stale client identity was not retired.");
                });
            }
            foreach (string value in new string[] { "floor", "epoch", "wire", "branch", "lifetime", "readiness",
                "recovery", "transport", "session", "ended", "native-leave", "clock" })
            {
                string gate = value;
                Check("transport-scope-gate-" + gate, delegate {
                    Pair p = new Pair(); p.Start(); ReflectionTransportPeer old = p.H.reflectionTransportPeers[p.Client];
                    if (gate == "floor") p.H.hostFloorCounter++;
                    else if (gate == "epoch") p.H.sessionEpoch++;
                    else if (gate == "wire") p.H.wireSessionId = Guid.NewGuid();
                    else if (gate == "branch") p.H.branch = Guid.NewGuid();
                    else if (gate == "lifetime") p.H.projectileReflectionLifetime = new object();
                    else if (gate == "readiness") p.H.recoveryReadiness.ready = false;
                    else if (gate == "recovery") p.H.ClientRecoveryBlocked = true;
                    else if (gate == "transport") p.H.TransportReady = false;
                    else if (gate == "session") p.H.sessionStarted = false;
                    else if (gate == "ended") p.H.settlementFinalized = true;
                    else if (gate == "native-leave") p.H.localSessionLeftNatively = true;
                    p.H.Tick(gate == "clock" ? float.NaN : 0.1f);
                    Require(old.closed && p.H.reflectionTransportPeers.Count == 0, "Scope retirement retained an old channel.");
                });
            }
            Check("transport-handshake-generations-never-wrap", delegate {
                Pair p = new Pair(); p.C.reflectionTransportNextClient = ulong.MaxValue - 1;
                p.C.Tick(0); Require(p.sent.Count == 0 && p.C.reflectionTransportPeers.Count == 0, "Client generation wrapped.");
                p = new Pair(); p.H.reflectionTransportNextHost = ulong.MaxValue - 1;
                p.C.Tick(0); p.Pump();
                Require(p.sent.Count == 1 && !p.H.reflectionTransportPeers[p.Client].ready, "Host generation wrapped.");
            });
            Check("transport-wire-malformed-header-and-length", delegate {
                Pair p = new Pair(); p.Start(); byte[] good = p.sent[0].inner;
                foreach (int offset in new int[] { 0, 4, 5, 6, 7 })
                {
                    byte[] bytes = (byte[])good.Clone(); bytes[offset] = offset == 7 ? (byte)(good[offset] ^ 1) : (byte)255;
                    Require(!ProjectileReflectionTransportWire.Validate(bytes), "Malformed header was accepted.");
                }
                for (int size = 0; size < good.Length; size++)
                {
                    byte[] shortPacket = new byte[size]; Array.Copy(good, shortPacket, size);
                    Require(!ProjectileReflectionTransportWire.Validate(shortPacket), "Truncated frame was accepted.");
                }
                Require(!ProjectileReflectionTransportWire.Validate(null), "Null frame was accepted.");
            });
        }

        private static void SnapshotCases()
        {
            Check("transport-snapshot-storage-ack-is-not-application", delegate {
                Pair pair = new Pair(); pair.Start();
                Require(pair.Queue(true, pair.Message(ProjectileReflectionMessageKind.Snapshot, 0)), "Could not queue snapshot.");
                pair.H.Tick(0.1f); pair.Pump();
                Require(pair.C.snapshotsApplied == 0 && pair.Peek(false) != null
                    && pair.H.reflectionTransportPeers[pair.Client].delivery.OutboxCount == 0,
                    "Physical receive or storage ACK applied a snapshot.");
                pair.C.Tick(0.2f);
                Require(pair.C.snapshotsApplied == 1 && pair.Peek(false) == null,
                    "Business tick did not apply and consume the snapshot.");
            });
            Check("transport-snapshot-unknown-metadata-retains-head", delegate {
                Pair pair = new Pair(); pair.Start(); pair.C.snapshotMetadataReady = false;
                pair.Queue(true, pair.Message(ProjectileReflectionMessageKind.Snapshot, 0));
                pair.H.Tick(0.1f); pair.Pump(); pair.C.Tick(0.2f);
                Require(pair.C.snapshotApplyAttempts == 1 && pair.C.snapshotsApplied == 0
                    && pair.Peek(false) != null, "Unknown metadata lost its bounded inbox entry.");
                pair.C.snapshotMetadataReady = true; pair.C.Tick(0.3f);
                Require(pair.C.snapshotApplyAttempts == 2 && pair.C.snapshotsApplied == 1 && pair.Peek(false) == null,
                    "Ready metadata did not consume exactly one stored snapshot.");
            });
            Check("transport-snapshot-does-not-consume-executable-head", delegate {
                Pair pair = new Pair(); pair.Start();
                pair.Queue(true, pair.Message(ProjectileReflectionMessageKind.Grant, 14));
                pair.Queue(true, pair.Message(ProjectileReflectionMessageKind.Snapshot, 0));
                pair.H.Tick(0.1f); pair.Pump(); pair.C.Tick(0.2f);
                ReflectionTransportInbound head = pair.Peek(false);
                Require(head != null && head.message.Kind == ProjectileReflectionMessageKind.Grant
                    && pair.C.snapshotApplyAttempts == 0
                    && pair.C.reflectionTransportPeers[pair.Host].delivery.InboxCount == 2,
                    "Snapshot consumer discarded an executable transaction.");
                pair.C.In(delegate { Require(pair.C.ConsumeProjectileReflectionMessage(head), "Fixture could not consume grant."); });
                pair.C.Tick(0.3f);
                Require(pair.C.snapshotsApplied == 1 && pair.Peek(false) == null, "Snapshot behind consumed grant was lost.");
            });
            Check("transport-business-waits-for-handler-registration", delegate {
                foreach (ProjectileReflectionMessageKind kind in new[] {
                    ProjectileReflectionMessageKind.Request, ProjectileReflectionMessageKind.Release,
                    ProjectileReflectionMessageKind.Released, ProjectileReflectionMessageKind.Grant,
                    ProjectileReflectionMessageKind.Applied, ProjectileReflectionMessageKind.Result })
                {
                    Pair p = new Pair(); p.Start();
                    bool host = kind == ProjectileReflectionMessageKind.Request
                        || kind == ProjectileReflectionMessageKind.Released
                        || kind == ProjectileReflectionMessageKind.Applied;
                    EtgMultiplayerPlugin sender = host ? p.C : p.H;
                    EtgMultiplayerPlugin receiver = host ? p.H : p.C;
                    Require(p.Queue(!host, p.Message(kind, 3)), "No queued business message: " + kind);
                    sender.Tick(0.1f); p.Pump(); receiver.Tick(0.2f);
                    ReflectionTransportInbound head = p.Peek(host);
                    Require(head != null && head.message.Kind == kind,
                        "A missing consumer discarded the business head: " + kind);
                    receiver.Tick(0.2f);
                    Require(p.Peek(host) != null && p.Peek(host).sequence == head.sequence,
                        "A later tick discarded the unowned head: " + kind);
                    int handled = 0;
                    Func<ReflectionTransportPeer, ProjectileReflectionMessage, bool> consumer =
                        delegate(ReflectionTransportPeer peer, ProjectileReflectionMessage message) {
                            Require(message.Kind == kind, "The late consumer received a different message.");
                            handled++;
                            return true;
                        };
                    if (host) receiver.inboundProjectileReflectionAuthority = consumer;
                    else receiver.inboundProjectileReflectionGrant = consumer;
                    receiver.Tick(0.3f);
                    Require(handled == 1 && p.Peek(host) == null,
                        "The late consumer did not receive the retained head exactly once: " + kind);
                }
            });
            Check("transport-business-refusal-is-terminal", delegate {
                foreach (ProjectileReflectionMessageKind kind in new[] {
                    ProjectileReflectionMessageKind.Request, ProjectileReflectionMessageKind.Release,
                    ProjectileReflectionMessageKind.Released, ProjectileReflectionMessageKind.Grant,
                    ProjectileReflectionMessageKind.Applied, ProjectileReflectionMessageKind.Result })
                {
                    Pair p = new Pair(); p.Start();
                    bool host = kind == ProjectileReflectionMessageKind.Request
                        || kind == ProjectileReflectionMessageKind.Released
                        || kind == ProjectileReflectionMessageKind.Applied;
                    EtgMultiplayerPlugin sender = host ? p.C : p.H;
                    EtgMultiplayerPlugin receiver = host ? p.H : p.C;
                    int refused = 0;
                    Func<ReflectionTransportPeer, ProjectileReflectionMessage, bool> consumer =
                        delegate(ReflectionTransportPeer peer, ProjectileReflectionMessage message) {
                            Require(message.Kind == kind, "The refusing consumer received a different message.");
                            refused++;
                            return false;
                        };
                    if (host) receiver.inboundProjectileReflectionAuthority = consumer;
                    else receiver.inboundProjectileReflectionGrant = consumer;
                    Require(p.Queue(!host, p.Message(kind, 3)) && p.Queue(!host, p.Message(kind, 3)),
                        "No queued refusal controls: " + kind);
                    sender.Tick(0.1f); p.Pump(); receiver.Tick(0.2f); receiver.Tick(0.3f);
                    Require(refused == 2 && p.Peek(host) == null,
                        "A refused business message wedged the queue or was repeated: " + kind);
                }
            });
            Check("transport-handler-removal-retains-next-grant", delegate {
                Pair p = new Pair(); p.Start();
                Require(p.Queue(true, p.Message(ProjectileReflectionMessageKind.Grant, 3))
                    && p.Queue(true, p.Message(ProjectileReflectionMessageKind.Grant, 3))
                    && p.Queue(true, p.Message(ProjectileReflectionMessageKind.Snapshot, 0)),
                    "No queued handler-removal controls.");
                p.H.Tick(0.1f); p.Pump();
                int handled = 0;
                p.C.inboundProjectileReflectionGrant = delegate {
                    handled++;
                    p.C.inboundProjectileReflectionGrant = null;
                    return true;
                };
                p.C.Tick(0.2f);
                ReflectionTransportInbound head = p.Peek(false);
                Require(handled == 1 && head != null && head.message.Kind == ProjectileReflectionMessageKind.Grant
                    && p.C.snapshotsApplied == 0 && p.C.reflectionTransportPeers[p.Host].delivery.InboxCount == 2,
                    "The tick discarded a grant after its consumer was removed.");
                p.C.inboundProjectileReflectionGrant = delegate { handled++; return false; };
                p.C.Tick(0.3f);
                Require(handled == 2 && p.C.snapshotsApplied == 1 && p.Peek(false) == null,
                    "A refused retained grant prevented the following snapshot from completing.");
            });
            Check("transport-snapshot-stream-replacement-clears-publication-cache", delegate {
                Pair pair = new Pair(); pair.Start();
                ReflectionTransportPeer peer = pair.H.reflectionTransportPeers[pair.Client];
                ProjectileReflectionMessageDelivery old = peer.delivery;
                peer.publishedReflections[91] = 2;
                peer.leaseQueries[91] = new PendingReflectionLeaseQuery();
                pair.C.In(pair.C.ClearProjectileReflectionTransport);
                pair.C.Tick(0.1f); pair.Pump();
                Require(old.Closed && !ReferenceEquals(peer.delivery, old)
                    && peer.publishedReflections.Count == 0 && peer.leaseQueries.Count == 0,
                    "New stream inherited old peer publication or lookup state.");
            });
            Check("transport-snapshot-publisher-runs-only-on-ready-channel", delegate {
                Pair pair = new Pair(); int calls = 0;
                pair.H.snapshotPublisher = delegate(ProjectileReflectionMessageDelivery channel, Dictionary<uint, ulong> versions) {
                    calls++; Require(channel.Route.Local.Slot == 0 && !channel.Closed, "Publisher received a non-authority stream.");
                };
                pair.H.Tick(0); Require(calls == 0, "Publisher ran before the handshake.");
                pair.C.Tick(0); pair.Pump(); pair.H.Tick(0.1f);
                Require(calls == 1, "Ready stream did not invoke the publisher.");
                pair.H.peers[pair.Client].contentVerified = false; pair.H.Tick(0.2f);
                Require(calls == 1, "Invalidated peer still received publication.");
            });
        }

        private static void LeaseLookupCases()
        {
            foreach (ProjectileReflectionMessageKind kind in new[] {
                ProjectileReflectionMessageKind.LeaseQuery, ProjectileReflectionMessageKind.LeaseReply })
            {
                ProjectileReflectionMessageKind phase = kind;
                Check("transport-lease-lookup-business-tick-" + phase, delegate {
                    Pair pair = new Pair(); pair.Start();
                    bool fromHost = phase == ProjectileReflectionMessageKind.LeaseReply;
                    EtgMultiplayerPlugin sender = fromHost ? pair.H : pair.C, receiver = fromHost ? pair.C : pair.H;
                    int calls = 0;
                    receiver.leaseLookup = delegate(ProjectileReflectionMessage message) {
                        calls++;
                        Require(message.Kind == phase && message.Lookup.ProjectileId == 91 && message.Lookup.Nonce == 19
                            && message.Request == null && message.Grant() == null, "Business tick changed lookup identity.");
                        return true;
                    };
                    Require(pair.Queue(fromHost, pair.Message(phase, 0)), "Lookup did not enqueue.");
                    sender.Tick(0.1f); pair.Pump();
                    Require(calls == 0 && pair.Peek(!fromHost) != null, "Receive executed the business consumer.");
                    receiver.Tick(0.2f);
                    Require(calls == 1 && pair.Peek(!fromHost) == null, "Tick failed to consume lookup once.");
                });
            }
            Check("transport-discovery-equal-and-newer-offer", delegate {
                Pair p = new Pair(); p.Start(); p.C.Tick(0.1f); p.H.Tick(0.1f);
                ReflectionTransportPeer peer = p.C.reflectionTransportPeers[p.Host];
                ProjectileReflectionMessageDelivery old = peer.delivery;
                peer.nextLeaseQuery = 91; peer.lastLeaseQuery = 0.1f; peer.leaseQueryCursor = 7;
                peer.leaseQueries[91] = new PendingReflectionLeaseQuery();
                p.Receive(p.C, p.sent[1].inner, 11, p.Host);
                p.C.Tick(0.11f);
                Require(p.H.leaseQueryBinds == 0 && p.C.leaseQueryBinds == 1 && p.C.leaseQueryDrops == 0
                    && peer.leaseQueryCursor == 7 && peer.leaseQueries.Count == 1, "Equal offer reseeded discovery.");
                ProjectileReflectionDeliveryRoute r = p.Route;
                ProjectileReflectionDeliveryRoute next = new ProjectileReflectionDeliveryRoute(
                    r.WireSession, r.Branch, r.AuthorityIncarnation, r.Floor, Guid.NewGuid(), r.Local, r.Remote);
                p.Receive(p.C, ProjectileReflectionTransportWire.EncodeOffer(ProjectileReflectionTransportWire.Offer,
                    peer.clientGeneration, peer.challenge, peer.hostGeneration + 1, next), 11, p.Host);
                Require(old.Closed && p.C.leaseQueryDrops == 1 && p.C.discoveryOwner == null
                    && peer.leaseQueries.Count == 0 && peer.leaseQueryCursor == 0
                    && peer.nextLeaseQuery == 91 && peer.lastLeaseQuery == 0.1f, "Replacement lost the nonce or pulse.");
                p.C.Tick(0.12f);
                p.C.ReleaseLeaseChannel(peer, old);
                Require(p.C.leaseQueryBinds == 2 && p.C.discoveryChannel == peer.delivery,
                    "Late old-channel invalidation cleared the successor.");
            });
            foreach (string gate in new[] { "identity", "floor", "session", "lifetime", "recovery" })
            {
                Check("transport-discovery-invalidate-" + gate, delegate {
                    Pair p = new Pair(); p.Start(); p.C.Tick(0.1f);
                    ReflectionTransportPeer old = p.C.discoveryOwner;
                    if (gate == "identity") p.C.remotePlayers[0] = new Peer();
                    else if (gate == "floor") p.C.myFloor++;
                    else if (gate == "session") p.C.sessionStarted = false;
                    else if (gate == "lifetime") p.C.projectileReflectionLifetime = new object();
                    else p.C.ClientRecoveryBlocked = true;
                    // Do not route new floor packets through this floor-7 fixture.
                    if (gate == "floor") p.C.In(delegate { p.C.EnsureProjectileReflectionTransport(); });
                    else p.C.Tick(0.2f);
                    Require(old.closed && p.C.leaseQueryDrops == 1 && p.C.discoveryOwner == null,
                        "Expired scope retained discovery state.");
                });
            }
            Check("transport-discovery-reentrant-immediate-flush-and-reconnect", delegate {
                Pair p = new Pair(); p.Start(); p.C.Tick(0.1f);
                ReflectionTransportPeer old = p.C.discoveryOwner;
                Require(p.Queue(false, p.Message(ProjectileReflectionMessageKind.LeaseQuery, 0)), "No lookup.");
                p.onSend = delegate { p.C.ClearProjectileReflectionTransport(); };
                p.C.In(delegate { p.C.FlushReflectionTransportBatch(p.Host, 4); });
                Require(old.closed && p.C.discoveryOwner == null && p.C.leaseQueryDrops == 1,
                    "Immediate flush retained a retired discovery index.");
                p.onSend = null; p.pending.Clear();
                p.C.Tick(0.2f); p.Pump(); p.C.Tick(0.3f);
                Require(p.C.leaseQueryBinds == 2 && p.C.discoveryOwner != old
                    && p.C.discoveryOwner.nextLeaseQuery == 0, "Reconnect inherited discovery state.");
            });
            Check("transport-lease-query-generator-needs-ready-stream", delegate {
                Pair pair = new Pair();
                pair.C.Tick(0);
                Require(pair.C.leaseQueryTicks == 0, "Lookup generator ran before handshake.");
                pair.Pump(); pair.C.Tick(0.1f);
                Require(pair.C.leaseQueryTicks == 1, "Ready stream did not run the lookup generator.");
                pair.C.ClientRecoveryBlocked = true; pair.C.Tick(0.2f);
                Require(pair.C.leaseQueryTicks == 1, "Blocked recovery still generated lookups.");
            });
        }

        public static int Main()
        {
            HandshakeCases(); DeliveryCases(); GateCases(); SnapshotCases(); LeaseLookupCases();
            Console.WriteLine("REFLECTION_TRANSPORT_CHECKS=" + checks + " FAIL=" + failures
                + " WORLD_ENVELOPE=1 PARENT_DISPATCH=0 UNITY=0 NETWORK=0 NATIVE_REFLECTION=0");
            return failures == 0 ? 0 : 1;
        }
    }
}
