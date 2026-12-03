using System;
using System.Collections.Generic;
using UnityEngine;

public static class StaticReferenceManager
{
#if SWORD_ENTRY
    public static readonly List<Projectile> ProjectileObjects = new List<Projectile>();
    public static System.Collections.ObjectModel.ReadOnlyCollection<Projectile> AllProjectiles
    { get { return ProjectileObjects.AsReadOnly(); } }
    public static readonly List<MinorBreakable> AllMinorBreakables = new List<MinorBreakable>();
    public static readonly List<MajorBreakable> AllMajorBreakables = new List<MajorBreakable>();
#else
    public static readonly List<Projectile> AllProjectiles = new List<Projectile>();
#endif
}

namespace UnityEngine
{
    public partial struct Vector2
    {
        public static Vector2 Lerp(Vector2 first, Vector2 second, float amount) { return first + (second - first) * amount; }
    }
    public static partial class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
#if !SWORD_ENTRY
        public static float DeltaAngle(float current, float target)
        {
            float delta = Repeat(target - current, 360f);
            return delta > 180f ? delta - 360f : delta;
        }
#endif
    }
}

namespace EtgMultiplayer
{
    public static class DrawSmoothing
    {
        public static void Clear(Projectile projectile) { }
        public static void Corrected(Projectile projectile, Vector2 expected, Vector2 target) { }
    }
    internal static class PerfArms
    {
        internal static bool Candidate(string arm) { return false; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class GunSoulResetBoundary { public bool worldStarted; public GunSoulFrameBoundary frame; }
        private sealed class GunSoulFrameBoundary { public byte phase; }
        private GunSoulResetBoundary gunSoulReset;
        private NetworkProjectile RentHostNetworkProjectile() { return new NetworkProjectile(); }
        private NetworkProjectile RentClientNetworkProjectile() { return new NetworkProjectile(); }
        private void ReturnHostNetworkProjectile(NetworkProjectile state) { }
        private void ReturnClientNetworkProjectile(NetworkProjectile state) { }
        private void RecycleHostProjectileStates() { }
        private static void ForgetShadowProjectile(Projectile projectile) { }
        private static EtgMultiplayerPlugin Instance;
        private bool hosting = true, IsClient, sessionStarted = true, TransportReady = true;
        private bool localSessionLeftNatively, gameOverRequested, settlementFinalized, ClientRecoveryBlocked;
        private uint sessionEpoch = 1, binding = 7;
        private int hostFloorCounter = 1, myFloor = 1;
        private byte mySlot;
        private const int MaxPeers = 3;
        private const float PeerTimeout = 10f;
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private Guid wireSessionId = Guid.NewGuid(), incarnation = Guid.NewGuid();
        private Guid branch = Guid.NewGuid(), participantId = Guid.NewGuid();
        private PeerHandle manualPeer;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Readiness recoveryReadiness = new Readiness();
        private sealed class EnemyState { public AIActor actor; public int floor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
#if !SWORD_ENTRY
        private sealed class NativeReflectionCallerScope { }
        private sealed class ClientReflectionPending { }
        private NativeReflectionCallerScope nativeReflectionCaller;
        private readonly Dictionary<uint, object> preparedHideStates = new Dictionary<uint, object>();
#endif
        private readonly HashSet<uint> localProjectileContacts = new HashSet<uint>();
        private long sourceClockNetGaps, sourceClockSourceStalls, sourceClockAnomalies, sourceClockRelocations;
        private readonly List<byte[]> worldPackets = new List<byte[]>();

        private uint LocalOriginBinding() { return binding; }
        private Guid EnsureLocalIncarnation() { return incarnation; }
        private Guid CurrentBranchId() { return branch; }
        private bool RemoteIdentityAdmitted(int slot, uint generation, Peer identity)
        { return identity != null && slot == 0 && generation == identity.originBinding; }
        private bool TryFindEnemyActor(AIActor actor, out int id)
        {
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                if (ReferenceEquals(pair.Value.actor, actor)) { id = pair.Key; return true; }
            id = 0;
            return false;
        }
        private bool BroadcastWorldPacket(byte[] packet)
        { worldPackets.Add((byte[])packet.Clone()); return true; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void LogBoth(string text) { }
        private void CaptureEnemyProjectile(Projectile projectile) { }
        private void SourceClockDiagLog() { }
        private void LogTrapAuthority() { }
        private void BirthGroupDiagLog() { }
        private bool FlushBirthGroupBatch(bool fallback) { return true; }
        private void CaptureBirthGroupMember(NetworkProjectile state, uint millis)
        { throw new InvalidOperationException("Unexpected grouped birth in scalar fixture."); }
        private void TickBirthGroups() { }
        private void HandleBirthGroupSeal(byte[] packet)
        { throw new InvalidOperationException("Unexpected group seal in scalar fixture."); }
        private void BirthGroupTraceRecord(byte stage, uint id, uint key, int ordinal, int total, int chunk) { }
        private void TickMeduziProjectileVisuals() { }
        private bool CanCreateEnemyDummies() { return true; }
        private Projectile ResolveProjectilePrefab(NetworkProjectile state, EnemyState owner)
        { throw new InvalidOperationException("Unexpected resource lookup after fixture materialization."); }
        private bool CreateRemoteProjectile(NetworkProjectile state)
        { throw new InvalidOperationException("Unexpected resource spawn after fixture materialization."); }
        private void TickRemoteProjectilePresentation(Projectile projectile, float delta) { }
        private void ReplicaStarveObserve(int count, float age) { }
        private void SourceClockCountMode(byte mode) { }
        private void SourceClockTraceRecord(byte channel, int slot, uint id, uint millis,
            float arrival, float display, byte mode, byte flags) { }
        private void ProfileEntityRecords(int count) { }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private void ForgetMeduziProjectileVisual(uint id) { }
        private void RemoveMineFlayerTrailCapture(uint id) { }
        private void RetireMineFlayerTrail(uint id) { }
        private void ForgetLocalPlayerShot(Projectile projectile, bool captureFinalPosition = true) { }
        private void QueueProjectileContact(uint id, bool killedEarly = false) { }
        private void RememberClientReflectionProjection(Projectile projectile, uint id) { }
        private void StopRemoteProjectilePresentation(Projectile projectile, bool terminal,
            byte effects, bool nativeDestruction = false) { }
        private void RestoreReusedComponentState(Projectile projectile) { }
        private bool TryReturnProjectileToPool(Projectile projectile) { return false; }
        private void ReplayPreparedRemoteProjectileTerminal(uint id, NetworkProjectile state, byte effects) { }
        private void AbandonPreparedProjectile(NetworkProjectile state, bool terminal) { }
        private void PerfDangerTerminal(double milliseconds) { }
        private void ApplyMeduziProjectileVisual(uint id, Projectile projectile) { }
        private void CaptureMeduziProjectileVisual(uint id, Projectile projectile) { }

        private sealed class AssertionFailure : Exception
        { internal AssertionFailure(string message) : base(message) { } }
        private static void Require(bool condition, string message)
        { if (!condition) throw new AssertionFailure(message); }
        private static void Setup(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private static void Near(float actual, float expected, string message)
        { Require(Math.Abs(actual - expected) <= 0.00001f, message); }
        private static int cases, failures, errors;
        private static void Case(string name, Action action)
        {
            cases++;
            try { action(); Console.WriteLine("PASS " + name); }
            catch (AssertionFailure error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
        }

        private sealed class Pair
        {
            internal readonly EtgMultiplayerPlugin host, client;
            internal readonly Projectile projectile;
            internal readonly HostProjectileReflection reflection;
            internal readonly ReflectionTransportPeer peer;
            internal readonly ProjectileReflectionMessageDelivery clientChannel;
            internal readonly ProjectileReflectionEndpoint clientEndpoint;
            internal readonly uint id;
            internal ProjectileReflectionMessage grantMessage;
            internal byte[] lastFreeze;
            private int worldCursor;

            internal Pair(uint initialSequence = 0, bool swordEligible = false)
            {
                Time.unscaledTime = 10f;
                BraveTime.DeltaTime = 0.05f;
#if SWORD_ENTRY
                StaticReferenceManager.ProjectileObjects.Clear();
#else
                StaticReferenceManager.AllProjectiles.Clear();
#endif
                GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
                host = new EtgMultiplayerPlugin { projectileSequence = initialSequence };
                Instance = host;
                Setup(host.EnsureProjectileReflectionTransport(), "host transport scope");
                peer = AddPeer(1);
                clientChannel = new ProjectileReflectionMessageDelivery(peer.delivery.Route.Reverse());
                client = new EtgMultiplayerPlugin { hosting = false, IsClient = true, mySlot = 1,
                    binding = peer.binding, incarnation = peer.incarnation, wireSessionId = host.wireSessionId };
                AIActor enemy = new AIActor();
                projectile = new Projectile { Owner = enemy, Shooter = enemy.specRigidbody,
                    IsReflectedBySword = swordEligible };
                host.enemyStates.Add(42, new EnemyState { actor = enemy, floor = host.hostFloorCounter });
                projectile.transform.position = new Vector3(2f, 3f, -1f);
                host.birthGroupScanCapture = true;
                host.RegisterHostProjectile(projectile, 42, 0, 0, 0, 0);
                host.birthGroupScanCapture = false;
                id = host.hostProjectileIds[projectile];
                reflection = host.EnsureHostProjectileReflection(projectile);
                Setup(reflection != null && host.HostReflectionCurrent(reflection), "host reflection registration");
                clientEndpoint = new ProjectileReflectionEndpoint(reflection.authority.CurrentLease,
                    reflection.local, peer.delivery.Route.Remote);
                client.HandleProjectileSnapshot(host.worldPackets[0]);
                NetworkProjectile state;
                Setup(client.pendingProjectiles.TryGetValue(id, out state), "encoded birth decode");
                state.projectile = new Projectile();
                state.projectile.transform.position = state.position;
                state.projectile.specRigidbody.Velocity = state.velocity;
                state.createdAt = Time.unscaledTime;
                client.pendingProjectiles.Remove(id);
                client.remoteProjectiles.Add(id, state);
                client.remoteProjectileIds.Add(state.projectile, id);
                worldCursor = host.worldPackets.Count;
            }

            internal ReflectionTransportPeer AddPeer(byte slot)
            {
                Peer connection = new Peer { handle = new PeerHandle { id = 100 + slot },
                    participantId = Guid.NewGuid(), incarnationId = Guid.NewGuid(), originBinding = (uint)(20 + slot),
                    connectionGeneration = 1, assignedSlot = slot, loadedFloor = 1, contentVerified = true };
                host.peers.Add(connection.handle, connection);
                ReflectionTransportPeer added = host.GetReflectionTransportPeer(connection.handle);
                Setup(added != null, "current modeled connection");
                added.delivery = new ProjectileReflectionMessageDelivery(new ProjectileReflectionDeliveryRoute(
                    host.wireSessionId, host.branch, host.incarnation, 1, Guid.NewGuid(),
                    new ProjectileReflectionParticipant(0, host.incarnation, host.binding),
                    new ProjectileReflectionParticipant(slot, connection.incarnationId, connection.originBinding)));
                added.ready = true;
                return added;
            }

            internal void Pause()
            {
                Instance = host;
                ProjectileReflectionLease lease = reflection.authority.CurrentLease;
                byte[] invocation = ProjectileReflectionObservationCodec.EncodeInvocation(lease,
                    new ProjectileReflectionInvocation { NewOwner = new ProjectileReflectionActor(
                        ProjectileReflectionActorKind.Player, 0, peer.delivery.Route.Remote),
                        Retarget = true, MinimumSpeed = 10f, Scale = 1f, Damage = 1f });
                ProjectileReflectionRequest request = new ProjectileReflectionRequest(lease,
                    peer.delivery.Route.Remote, 1, 1, ProjectileReflectionObservationCodec.Hash(invocation));
                Setup(clientEndpoint.Expect(request), "client request expectation");
                ulong sequence;
                Setup(clientChannel.TryEnqueue(ProjectileReflectionMessageCodec.Create(
                    ProjectileReflectionMessageKind.Request, request, default(ProjectileReflectionParticipant),
                    0, 0, TxnState.Unknown, invocation, null), out sequence), "request enqueue");
                Transfer(clientChannel, peer.delivery);
                ReflectionTransportInbound inbound;
                Setup(host.PeekProjectileReflectionMessage(peer.handle, out inbound), "request receive");
                Setup(host.HandleProjectileReflectionRequest(peer, inbound.message), "actual request handler");
                Setup(host.ConsumeProjectileReflectionMessage(inbound), "request consume");
                Transfer(peer.delivery, clientChannel);
                Setup(clientChannel.TryPeek(out sequence, out grantMessage)
                    && grantMessage.Kind == ProjectileReflectionMessageKind.Grant, "encoded grant receive");
                Setup(clientChannel.Consume(sequence), "grant consume");
                Setup(reflection.authority.Phase == ProjectileReflectionPhase.AwaitingApplication
                    && !reflection.endpoint.CanSimulate && !projectile.enabled && !projectile.specRigidbody.enabled,
                    "actual request did not suspend and release");
            }

            internal void Tick(float now, bool deliver)
            {
                Instance = host;
                Time.unscaledTime = now;
                host.TickProjectileSync(0.05f);
                while (worldCursor < host.worldPackets.Count)
                {
                    byte[] packet = host.worldPackets[worldCursor++];
                    if (packet[4] == MsgProjectileSnapshot) lastFreeze = packet;
                    if (!deliver) continue;
                    if (packet[4] == MsgProjectileSnapshot) client.HandleProjectileSnapshot(packet);
                    else if (packet[4] == MsgProjectileRemove) client.HandleProjectileRemove(packet);
                }
                if (deliver) client.TickProjectileSync(0.05f);
            }

            internal void Applied(bool retired = false)
            {
                Instance = host;
                ProjectileReflectionGrant grant = grantMessage.Grant();
                byte[] postState = null;
                byte executed = clientEndpoint.Execute(grant, delegate {
                    ProjectileReflectionObservation observed;
                    ProjectileReflectionAgunimState agunim;
                    Setup(ProjectileReflectionStateCodec.TryRead(grantMessage.StateBytes,
                        grant.Request.ExpectedLease, out observed, out agunim), "released state decode");
                    observed.Owner = observed.Shooter = new ProjectileReflectionActor(
                        ProjectileReflectionActorKind.Player, 0, peer.delivery.Route.Remote);
                    observed.VelocityX = observed.LastVelocityX = -25f;
                    observed.VelocityY = observed.LastVelocityY = 0f;
                    observed.DirectionX = -1f;
                    observed.DirectionY = 0f;
                    observed.Speed = 25f;
                    observed.Damage = 90f;
                    observed.PlayerCollision = false;
                    observed.EnemyCollision = true;
                    postState = ProjectileReflectionStateCodec.Encode(grant.Lease, observed, agunim);
                    return ProjectileReflectionObservationCodec.Hash(postState);
                });
                Setup(executed == TxnState.Executed && clientEndpoint.HandBackAuthority(grant), "modeled client execution");
                ulong sequence;
                Setup(clientChannel.TryEnqueue(ProjectileReflectionMessageCodec.Create(
                    ProjectileReflectionMessageKind.Applied, grant.Request, grant.PreviousHolder,
                    grant.ReleasedStateHash, clientEndpoint.ExecutionResultHash, executed,
                    grantMessage.Invocation, postState), out sequence), "applied enqueue");
                Transfer(clientChannel, peer.delivery);
                ReflectionTransportInbound inbound;
                Setup(host.PeekProjectileReflectionMessage(peer.handle, out inbound), "applied receive");
                bool accepted;
                try { accepted = host.HandleProjectileReflectionApplied(peer, inbound.message); }
                catch (ArgumentNullException error)
                {
                    if (!retired || error.ParamName != "key") throw;
                    throw new AssertionFailure("retired Applied used null projectile dictionary key");
                }
                Setup(host.ConsumeProjectileReflectionMessage(inbound), "applied consume");
                if (retired)
                {
                    Require(!accepted, "retired world accepted late Applied");
                    Require(!host.hostProjectiles.ContainsKey(id) && !host.hostProjectileIds.ContainsKey(projectile)
                        && !host.hostProjectileReflections.ContainsKey(projectile)
                        && !reflection.endpoint.CanSimulate
                        && reflection.authority.Phase == ProjectileReflectionPhase.Retired,
                        "late Applied resurrected retired authority");
                    Require(!projectile.enabled && !projectile.specRigidbody.enabled
                        && !projectile.gameObject.activeInHierarchy, "late Applied resumed dead projectile");
                    Require(peer.delivery.OutboxCount == 0 && !client.remoteProjectiles.ContainsKey(id),
                        "late Applied published or recreated retired world");
                    return;
                }
                Require(accepted, "actual Applied rejected valid result");
                Require(projectile.enabled && projectile.specRigidbody.enabled && reflection.endpoint.CanSimulate
                    && reflection.authority.Phase == ProjectileReflectionPhase.Stable, "Applied did not resume native gates");
                host.PublishProjectileReflectionSnapshots(peer.delivery, peer.publishedReflections);
                Transfer(peer.delivery, clientChannel);
                ProjectileReflectionMessage message;
                int results = 0, snapshots = 0;
                while (clientChannel.TryPeek(out sequence, out message))
                {
                    if (message.Kind == ProjectileReflectionMessageKind.Result) results++;
                    else if (message.Kind == ProjectileReflectionMessageKind.Snapshot)
                    {
                        Require(client.ApplyProjectileReflectionSnapshot(message.Snapshot, clientChannel.Route),
                            "committed reflection snapshot not applied");
                        snapshots++;
                    }
                    else throw new InvalidOperationException("Unexpected post-application message.");
                    Setup(clientChannel.Consume(sequence), "result consume");
                }
                Require(results == 1 && snapshots == 1, "missing encoded result or committed snapshot");
            }

            internal NetworkProjectile Remote { get { return client.remoteProjectiles[id]; } }
            internal void AssertRetired()
            {
                Require(!host.hostProjectiles.ContainsKey(id), "invalid or ordinary disabled world survived");
                Require(host.worldPackets[host.worldPackets.Count - 1][4] == MsgProjectileRemove,
                    "retirement did not emit actual remove");
                Require(!client.remoteProjectiles.ContainsKey(id) && client.removedProjectileIds.Contains(id),
                    "actual remove did not retire replica");
            }
        }

        private static void Transfer(ProjectileReflectionMessageDelivery sender,
            ProjectileReflectionMessageDelivery receiver)
        {
            int sent = sender.Flush(Time.unscaledTime, delegate(byte[] packet) {
                byte[] ack, ignored;
                Setup(receiver.Receive(packet, sender.Route.Local, out ack), "delivery receive");
                if (ack != null) Setup(sender.Receive(ack, receiver.Route.Local, out ignored), "delivery ack");
                return true;
            }, 8);
            Setup(sent > 0, "empty delivery transfer");
        }

        public static int RunReflectionPauseRetirementTests()
        {
            Case("request-tick-applied-resume", delegate {
                Pair pair = new Pair();
                pair.Pause();
                pair.projectile.transform.position = new Vector3(99f, 99f, -1f);
                pair.projectile.baseData.damage = 999f;
                pair.projectile.specRigidbody.Velocity = new Vector2(99f, 99f);
                pair.Tick(10.05f, true);
                Require(pair.host.hostProjectiles.ContainsKey(pair.id), "awaiting reflection retired at world tick");
                Near(pair.Remote.position.x, 2f, "paused tick reread unsettled position");
                Near(pair.Remote.damage, 1f, "paused tick reread unsettled damage");
                Near(pair.Remote.velocity.x, 0f, "freeze packet velocity was not zero");
                Near(pair.reflection.stopped.velocity.x, 10f, "freeze mutated stopped value");
                Near(pair.reflection.stopped.position.x, 2f, "freeze mutated stopped position");
                Near(pair.reflection.stopped.position.y, 3f, "freeze mutated stopped position");
                pair.host.PublishProjectileReflectionSnapshots(pair.peer.delivery, pair.peer.publishedReflections);
                Require(pair.peer.delivery.OutboxCount == 0 && pair.host.reflectionSnapshotsPublished == 0,
                    "unapplied reflection was published");
                pair.Applied();
                uint watermark = pair.host.projectileSequence;
                Require(pair.reflection.appliedWorldSequence == watermark && pair.Remote.sequence == watermark,
                    "Applied did not stamp world sequence watermark");
                pair.client.HandleProjectileSnapshot(pair.lastFreeze);
                Near(pair.Remote.velocity.x, -25f, "late freeze overwrote Applied result");
                pair.Tick(10.10f, true);
                Near(pair.Remote.velocity.x, -25f, "resumed world motion missing");
                Near(pair.Remote.damage, 90f, "resumed world state missing");
            });
            Case("freeze-keeps-replica-past-ttl", delegate {
                Pair pair = new Pair();
                pair.Pause();
                for (int frame = 1; frame <= 20; frame++)
                {
                    pair.Tick(10f + frame * 0.05f, true);
                    Require(pair.host.hostProjectiles.ContainsKey(pair.id), "awaiting reflection retired before freeze renewal");
                    Require(pair.client.remoteProjectiles.ContainsKey(pair.id), "renewed replica expired within wait");
                    Require(pair.Remote.sequence == BitConverter.ToUInt32(pair.lastFreeze, 8), "freeze sample was not accepted");
                    Near(pair.Remote.lastPacket, Time.unscaledTime, "encoded freeze did not refresh TTL");
                    Near(pair.Remote.velocity.x, 0f, "renewed freeze has nonzero velocity");
                }
                Require(Time.unscaledTime - pair.Remote.createdAt > 0.75f, "wait did not cross TTL");
                pair.Applied();
            });
            Case("applied-watermark-wrap", delegate {
                Pair pair = new Pair(uint.MaxValue - 2);
                pair.Pause();
                pair.Tick(10.05f, true);
                Require(pair.host.hostProjectiles.ContainsKey(pair.id), "awaiting reflection retired before wrapped watermark");
                byte[] beforeWrap = pair.lastFreeze;
                pair.Tick(10.10f, false);
                byte[] afterWrap = pair.lastFreeze;
                Require(BitConverter.ToUInt32(beforeWrap, 8) == uint.MaxValue
                    && BitConverter.ToUInt32(afterWrap, 8) == 0u, "fixture did not cross uint wrap");
                pair.Applied();
                Require(pair.Remote.sequence == 0u, "wrapped Applied watermark not installed");
                pair.client.HandleProjectileSnapshot(beforeWrap);
                pair.client.HandleProjectileSnapshot(afterWrap);
                Near(pair.Remote.velocity.x, -25f, "late wrapped freeze overwrote Applied");
                pair.Tick(10.15f, true);
                Require(pair.Remote.sequence == 1u, "new world sample rejected after uint wrap");
            });
            Case("ordinary-disabled-retires", delegate {
                for (int variant = 0; variant < 2; variant++)
                {
                    Pair pair = new Pair();
                    if (variant == 0) pair.host.RetireHostProjectileReflection(pair.projectile);
                    pair.projectile.specRigidbody.enabled = false;
                    pair.Tick(10.05f, true);
                    pair.AssertRetired();
                }
            });
            Case("terminal-and-namespace-retire", delegate {
                for (int variant = 0; variant < 9; variant++)
                {
                    Pair pair = new Pair();
                    pair.Pause();
                    switch (variant)
                    {
                        case 0: pair.projectile.Die(); break;
                        case 1: pair.projectile.gameObject.activeInHierarchy = false; break;
                        case 2: pair.projectile.specRigidbody = null; break;
                        case 3: pair.host.hostProjectiles[pair.id].projectile = null; break;
                        case 4: pair.host.sessionEpoch++; break;
                        case 5: pair.host.wireSessionId = Guid.NewGuid(); break;
                        case 6: pair.host.branch = Guid.NewGuid(); break;
                        case 7: pair.host.hostFloorCounter++; break;
                        case 8: pair.host.ClearHostProjectileReflections(); break;
                    }
                    pair.Tick(10.05f, true);
                    pair.AssertRetired();
                }
            });
            Case("holder-route-offline-retire", delegate {
                for (int variant = 0; variant < 5; variant++)
                {
                    Pair pair = new Pair();
                    pair.Pause();
                    switch (variant)
                    {
                        case 0: pair.peer.connection.lastRx = PeerTimeout; break;
                        case 1: pair.peer.delivery.Close(); break;
                        case 2: pair.peer.ready = false; break;
                        case 3: pair.host.peers.Remove(pair.peer.handle); break;
                        case 4:
                            pair.host.CloseReflectionTransportPeer(pair.peer);
                            ReflectionTransportPeer unrelated = pair.AddPeer(2);
                            Setup(pair.host.ReflectionTransportPeerCurrent(unrelated)
                                && unrelated.delivery.Route.Contains(pair.reflection.authority.CurrentLease)
                                && !unrelated.delivery.Route.Remote.Equals(pair.reflection.authority.Holder),
                                "same namespace with different holder setup");
                            break;
                    }
                    pair.Tick(10.05f, true);
                    pair.AssertRetired();
                }
            });
            Case("no-packets-still-expires", delegate {
                Pair pair = new Pair();
                pair.Pause();
                for (int frame = 0; frame < 661; frame++)
                {
                    Time.unscaledTime += 1f / 60f;
                    Time.frameCount++;
                    BraveTime.DeltaTime = 1f / 60f;
                    pair.client.TickProjectileSync(1f / 60f);
                }
                Require(!pair.client.remoteProjectiles.ContainsKey(pair.id), "packet loss incorrectly bypassed TTL");
                Require(pair.host.hostProjectiles.ContainsKey(pair.id), "fixture unexpectedly ticked host");
            });
            Case("retired-late-applied", delegate {
                Pair pair = new Pair();
                pair.Pause();
                pair.projectile.Die();
                pair.Tick(10.05f, true);
                pair.AssertRetired();
                pair.Applied(true);
            });
            Console.WriteLine("REFLECTION_PAUSE cases=" + cases + " failures=" + failures + " errors=" + errors + " native=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}

public static class ReflectionPauseRetirementTests
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunReflectionPauseRetirementTests(); }
}
