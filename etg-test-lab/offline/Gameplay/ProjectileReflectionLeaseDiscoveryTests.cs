using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using PeerHandle = System.Int32;

namespace UnityEngine
{
    static class Time { public static float unscaledTime; public static int frameCount; }
    static class Mathf { internal static int Clamp(int x, int a, int b) { return Math.Max(a, Math.Min(x, b)); } }
    struct Vector2 { internal float x, y; internal Vector2(float a,float b) { x=a; y=b; } internal static Vector2 zero; }
    struct Vector3 { internal float x, y, z; internal Vector3(float a,float b,float c) { x=a; y=b; z=c; } }
}

namespace EtgMultiplayer
{
    // No Protocol or ReliableStream. From Projectiles only the real reuse prefix is compiled.
    // The protocol regression gate is in ProjectileReflectionDeliveryTests, not these constants.
    static class WireProtocol { public const byte Revision = 255; public const int MaxInnerPayload = 1164; }
    static class EnvelopeCodec
    {
        public static Guid ReadGuid(byte[] bytes, int offset)
        {
            byte[] id = new byte[16];
            Buffer.BlockCopy(bytes, offset, id, 0, 16);
            return new Guid(id);
        }
    }
    static class TransactionDomains { internal const byte ProjectileReflection = 1; }
    public struct TransactionKey
    {
        public readonly ulong TxnId;
        public TransactionKey(Guid branch, Guid origin, byte domain, ulong id) { TxnId = id; }
        public bool IsValid { get { return TxnId != 0; } }
    }
    static class TxnState { internal const byte Unknown=0, Executing=1, Executed=2, Indeterminate=3, Aborted=4; }
    enum ProjectileReflectionPhase { Stable }
    enum CoreDamageTypes { None }
    class AgunimReflectProjectile { }
    class Body { internal bool enabled=true; internal Vector2 Velocity; }
    public class Projectile
    {
        internal bool enabled = true, destroyed;
        internal Action<Projectile> OnDestruction;
        internal int identity;
        internal Body specRigidbody = new Body();
        internal AgunimReflectProjectile native;
        internal T GetComponent<T>() where T:class { return native as T; }
        public static bool operator ==(Projectile a, Projectile b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (ReferenceEquals(a, null)) return b.destroyed;
            return ReferenceEquals(b, null) && a.destroyed;
        }
        public static bool operator !=(Projectile a, Projectile b) { return !(a == b); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return identity; }
    }
    static class ProjectileReflectionTransportWire { internal static byte[] WrapDelivery(byte[] bytes) { return bytes; } }
    enum CustomSynergyType { ELDER_BLANK_BULLETS, MIRROR_SHIELD, LIGHTKNIVES }
    class PassiveItem { internal bool PickedUp; internal PlayerController Owner; }
    class PassiveReflectItem : PassiveItem { }
    class BlankModificationItem : PassiveItem { internal bool BlankReflectsEnemyBullets; }
    class PlayerItem { internal PlayerController LastOwner; }
    class ReflectShieldPlayerItem : PlayerItem { }
    class ActiveShieldItem : PlayerItem { }
    class KnifeShieldItem : PlayerItem { }
    class KnifeShieldEffect { }
    class ProjectileModule
    {
        internal class ChargeProjectile { internal bool ReflectsIncomingBullets; }
        internal List<ChargeProjectile> chargeProjectiles;
    }
    class ProjectileVolleyData { internal List<ProjectileModule> projectiles; }
    class Gun
    {
        internal bool IsHeroSword, HeroSwordDoesntBlank, blankDuringReload, reflectDuringReload;
        internal ProjectileModule singleModule, DefaultModule;
        internal ProjectileVolleyData Volley, RawSourceVolley, OptionalReloadVolley;
    }
    class PlayerInventory { internal readonly List<Gun> AllGuns = new List<Gun>(); }
    class PlayerController
    {
        internal readonly HashSet<CustomSynergyType> synergies = new HashSet<CustomSynergyType>();
        internal bool HasActiveBonusSynergy(CustomSynergyType type) { return synergies.Contains(type); }
        internal readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
        internal readonly List<PlayerItem> activeItems = new List<PlayerItem>();
        internal Gun CurrentGun, CurrentSecondaryGun;
        internal PlayerInventory inventory;
        internal KnifeShieldEffect effect;
        internal T GetComponentInChildren<T>() where T : class { return effect as T; }
    }
    class GameManager
    {
        internal enum GameType { Normal, COOP_2_PLAYER }
        internal static GameManager Instance;
        internal GameType CurrentGameType;
        internal PlayerController PrimaryPlayer, partner;
        internal PlayerController GetOtherPlayer(PlayerController p) { return partner; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class FixtureProjectileMaps
        {
            internal readonly Dictionary<uint, NetworkProjectile> hostProjectiles = new Dictionary<uint, NetworkProjectile>();
            internal readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
            internal readonly Dictionary<uint, NetworkProjectile> pendingProjectiles = new Dictionary<uint, NetworkProjectile>();
            internal readonly Dictionary<Projectile,uint> remoteProjectileIds = new Dictionary<Projectile,uint>();
            internal readonly Dictionary<Projectile,uint> preparedProjectileIds = new Dictionary<Projectile,uint>();
            internal readonly HashSet<uint> removedProjectileIds = new HashSet<uint>();
            internal Action<Projectile> cachedOnNetworkProjectileDestroyed;
            internal readonly HashSet<Projectile> watchedProjectiles = new HashSet<Projectile>();
            internal readonly HashSet<Projectile> unresolvedEnemyProjectiles = new HashSet<Projectile>();
            internal readonly Dictionary<Projectile,uint> hostProjectileIds = new Dictionary<Projectile,uint>();
        }
        private readonly FixtureProjectileMaps projectilesState = new FixtureProjectileMaps();

        private sealed class ProjectileMotionHistory
        {
            internal void Add(float x, float y, float z, float t, uint seq) { }
        }
        private sealed class NetworkProjectile
        {
            internal uint id, sequence;
            internal Projectile projectile, reflectionLeaseProjectile, reflectionAppliedTo;
            internal ProjectileReflectionLeaseLookup reflectionLease;
            internal ProjectileReflectionMessageDelivery reflectionLeaseChannel;
            internal float reflectionLeaseAttemptAt, reflectionLeaseDemandUntil;
            internal bool reflectionLeaseRetired, reflectionComponentsRestored, reflectionMotionRestored;
            internal bool? reflectionLeaseNativeSource;
            internal ProjectileReflectionReplicaState reflection;
            internal ProjectileReflectionObservation reflectionObservation;
            internal ProjectileReflectionAgunimState reflectionAgunim;
            internal ClientReflectionPredictionState reflectionPrediction;
            internal Vector3 position;
            internal Vector2 velocity, scale;
            internal ushort spriteId;
            internal CoreDamageTypes damageTypes;
            internal float damage, angle, lastPacket;
            internal byte flags;
            internal ProjectileMotionHistory motion;
        }
        private sealed class ReflectionTransportPeer
        {
            internal int handle = 7, leaseQueryCursor;
            internal bool ready=true, closed;
            internal readonly Queue<ProjectileReflectionLease> grantRetries = new Queue<ProjectileReflectionLease>();
            internal ulong nextLeaseQuery;
            internal float lastLeaseQuery=float.NaN;
            internal ProjectileReflectionMessageDelivery delivery;
            internal Func<byte[], bool> cachedSendCallback;
            internal readonly Dictionary<uint, PendingReflectionLeaseQuery> leaseQueries =
                new Dictionary<uint, PendingReflectionLeaseQuery>();
            internal readonly Dictionary<uint, ulong> publishedReflections = new Dictionary<uint, ulong>();
            internal readonly Dictionary<uint, ProjectileReflectionReplicaState> pendingReflections =
                new Dictionary<uint, ProjectileReflectionReplicaState>();
        }
        // Host lookup is compiled intact but never invoked by this client fixture.
        private sealed class HostProjectileReflection
        {
            internal uint id;
            internal HostProjectileReflection authority, endpoint;
            internal object pendingCaller;
            internal ProjectileReflectionPhase Phase;
            internal byte ExecutionState;
            internal bool CanSimulate;
            internal ProjectileReflectionLease CurrentLease;
            internal ProjectileReflectionParticipant Holder;
        }
        private readonly Dictionary<Projectile, HostProjectileReflection> hostProjectileReflections =
            new Dictionary<Projectile, HostProjectileReflection>();
        private HostProjectileReflection EnsureHostProjectileReflection(Projectile p) { throw new NotSupportedException(); }
        private bool HostReflectionCurrent(HostProjectileReflection e) { return false; }
        private static readonly Guid session = Guid.NewGuid(), branch = Guid.NewGuid();
        private static readonly ProjectileReflectionParticipant host = new ProjectileReflectionParticipant(0, Guid.NewGuid(), 11);
        private static readonly ProjectileReflectionParticipant client = new ProjectileReflectionParticipant(1, Guid.NewGuid(), 12);
        private int mySlot = 1, hostFloorCounter = 1, myFloor = 1, manualPeer = 7;
        private Guid wireSessionId = session;
        private Guid CurrentBranchId() { return branch; }
        private Guid EnsureLocalIncarnation() { return host.Incarnation; }
        private uint LocalOriginBinding() { return client.ConnectionGeneration; }
        private bool IsClient = true, hosting, sessionStarted = true, closeInFlush;
        private int spawningRemoteProjectileReplica;
        private static EtgMultiplayerPlugin Instance;
        private object projectileReflectionLifetime = new object(), reflectionTransportScope;
        private long reflectionTransportRetired, reflectionSnapshotsRejected, reflectionSnapshotsApplied;
        private readonly List<NativeReflectionQuarantine> nativeReflectionQuarantines = new List<NativeReflectionQuarantine>();
        private readonly Dictionary<Projectile,uint> clientReflectionSeenProjects = new Dictionary<Projectile,uint>();
        private readonly Dictionary<int, ReflectionTransportPeer> reflectionTransportPeers =
            new Dictionary<int, ReflectionTransportPeer>();
        private readonly ReflectionTransportPeer peer = new ReflectionTransportPeer();
        private ProjectileReflectionMessageDelivery receiver;
        private bool ReflectionTransportPeerCurrent(ReflectionTransportPeer candidate)
        {
            return candidate == peer && !candidate.closed && sessionStarted;
        }
        private static bool IsFinite(float now) { return !float.IsNaN(now) && !float.IsInfinity(now); }
        private bool HasPendingClientReflectionFor(uint id, ulong version) { return false; }
        private void AbortClientReflectionPrediction(NetworkProjectile state,string reason) { throw new Exception(reason); }
        private void TriggerClientReflectionRejectGrace() { }
        private void ApplyProjectileVisual(NetworkProjectile state) { }
        private static bool IsProjectileSampleNewer(uint next, uint prev) { return unchecked((int)(next-prev)) > 0; }

        // Non-lease dependencies of NetworkProjectileReused.
        private readonly HashSet<Projectile> firedShotSources = new HashSet<Projectile>();
        private static void ForgetShadowProjectile(Projectile p) { }
        private void RetireHostProjectileReflection(Projectile p, bool remove) { }
        private void ForgetLocalPlayerShot(Projectile p, bool remove) { }
        private void ForgetReusedPlayerMeshes(Projectile p) { }
        private void RemoveHostProjectile(uint id) { throw new NotSupportedException(); }

        private int immediateSends;
        private bool SendReflectionTransportPacket(ReflectionTransportPeer target, byte[] packet)
        {
            immediateSends++;
            if (closeInFlush)
            {
                Check(peer.leaseQueries.Count != 0 && reflectionLeaseQueries != 0, "uncommitted flush");
                CloseReflectionTransportPeer(target);
            }
            return false; // No physical sender. Drain() separately injects in-memory storage ACKs.
        }
        private void Drain()
        {
            peer.delivery.Flush(10000f + ++deliveryClock, delegate(byte[] packet) {
                byte[] ack, duplicate, ignored;
                Check(receiver.Receive(packet, client, out ack) && ack != null, "query delivery");
                Check(receiver.Receive(packet, client, out duplicate) && duplicate != null, "duplicate query");
                Check(peer.delivery.Receive(ack, host, out ignored), "reentrant storage ACK");
                return true;
            }, 16);
            ulong seq;
            ProjectileReflectionMessage message;
            while (receiver.TryPeek(out seq, out message))
                Check(message.Grant() == null && message.Request == null && receiver.Consume(seq), "lookup executed");
        }

        private int deliveryClock;
        private readonly int[] metrics = new int[10];
        private readonly List<PendingReflectionLeaseQuery> admissions = new List<PendingReflectionLeaseQuery>();
        partial void CountLeaseDiscovery(LeaseMetric metric) { metrics[(int)metric]++; }
        partial void RecordLeaseAdmission(PendingReflectionLeaseQuery admission) { admissions.Add(admission); }
        private int Metric(LeaseMetric metric) { return metrics[(int)metric]; }

        private static int checks;
        private static string scenario;
        private static int step;
        private static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException("WF-5 " + scenario + " frame=" + step + ": " + label);
            checks++;
        }

        private void Stream(Guid stream)
        {
            if (peer.delivery != null)
            {
                ReleaseLeaseChannel(peer, peer.delivery);
                peer.delivery.Close();
                peer.leaseQueries.Clear();
                peer.leaseQueryCursor = 0;
            }
            reflectionTransportPeers[manualPeer] = peer;
            peer.delivery = new ProjectileReflectionMessageDelivery(
                new ProjectileReflectionDeliveryRoute(session, branch, host.Incarnation, 1, stream, client, host));
            receiver = new ProjectileReflectionMessageDelivery(peer.delivery.Route.Reverse());
        }

        private static ProjectileReflectionLease Lease(uint id, ulong version)
        {
            return new ProjectileReflectionLease(session, branch, host.Incarnation, 1, id, version);
        }
        private static ProjectileReflectionReplicaState Snapshot(uint id, ulong version, bool fromHost)
        {
            ProjectileReflectionLease lease = Lease(id, version);
            return ProjectileReflectionReplicaState.Create(lease, fromHost ? host : client, (uint)version,
                ProjectileReflectionStateCodec.Encode(lease, new ProjectileReflectionObservation {
                    ScaleX=1, ScaleY=1, ScaleZ=1, SpriteId=-1 }, null));
        }
        private NetworkProjectile Add(uint id, bool urgent)
        {
            Projectile p = new Projectile { identity = ++objects, native = urgent ? new AgunimReflectProjectile() : null };
            NetworkProjectile state = new NetworkProjectile { id=id, projectile=p };
            projectilesState.remoteProjectiles.Add(id, state);
            projectilesState.remoteProjectileIds.Add(p, id);
            RememberClientReflectionProjection(p, id);
            return state;
        }
        private int objects;
        private void Remove(uint id)
        {
            NetworkProjectile state = projectilesState.remoteProjectiles[id];
            RememberClientReflectionProjection(state.projectile, id);
            projectilesState.remoteProjectileIds.Remove(state.projectile);
            projectilesState.remoteProjectiles.Remove(id);
        }
        private void ApplySnapshot(uint id, ulong version, bool owner)
        {
            ProjectileReflectionReplicaState snap = Snapshot(id, version, owner);
            Check(snap != null && ApplyProjectileReflectionSnapshot(snap, peer.delivery.Route, peer.delivery), "snapshot");
        }

        // Frozen pre-index scan. The oracle owns separate maps, channels and
        // pending identities. Only test observations were added to its admissions.
        private bool WantsProjectileReflectionLease(NetworkProjectile state, float now)
        {
            if (reflectionLeasePrefetch || now < state.reflectionLeaseDemandUntil) return true;
            if (!state.reflectionLeaseNativeSource.HasValue)
                state.reflectionLeaseNativeSource = ProjectileReflectionAgunimNative.IsReflectable(state.projectile);
            return state.reflectionLeaseNativeSource.Value;
        }

        private void OracleImmediate(NetworkProjectile state)
        {
            if (!IsClient || state == null || !ReflectionLeaseObjectCurrent(state, state.projectile)) return;
            ReflectionTransportPeer peer;
            if (!reflectionTransportPeers.TryGetValue(manualPeer, out peer) || !ReflectionTransportPeerCurrent(peer)
                || !peer.ready || peer.delivery == null || peer.delivery.Closed) return;
            if (peer.leaseQueries.ContainsKey(state.id)
                || peer.leaseQueries.Count >= ProjectileReflectionDeliveryChannel.Window
                || peer.nextLeaseQuery >= ulong.MaxValue - 1) return;
            ProjectileReflectionLeaseLookup known;
            if (TryGetProjectileReflectionLease(peer, state, out known)) return;
            float now = Time.unscaledTime;
            ProjectileReflectionMessage message = ProjectileReflectionMessageCodec.CreateLeaseQuery(
                state.id, peer.nextLeaseQuery + 1);
            ulong sequence;
            if (!peer.delivery.TryEnqueue(message, out sequence)) { CountLeaseDiscovery(LeaseMetric.Failure); return; }
            peer.nextLeaseQuery++;
            peer.leaseQueries.Add(state.id, new PendingReflectionLeaseQuery {
                world = state, projectile = state.projectile, channel = peer.delivery,
                query = message.Lookup, queuedAt = now
            });
            state.reflectionLeaseChannel = peer.delivery;
            state.reflectionLeaseProjectile = state.projectile;
            state.reflectionLease = null;
            state.reflectionLeaseAttemptAt = now;
            reflectionLeaseQueries++;
            RecordLeaseAdmission(peer.leaseQueries[state.id]);
            FlushReflectionTransportBatch(peer.handle, 4);
        }

        private void OracleTick(ReflectionTransportPeer peer, float now)
        {
            if (!IsClient || !ReflectionTransportPeerCurrent(peer) || !peer.ready || peer.delivery == null
                || peer.delivery.Closed || !IsFinite(now)) return;
            if (peer.leaseQueries.Count > 0)
            {
                reflectionLeaseQueryScratchKeys.Clear();
                foreach (KeyValuePair<uint, PendingReflectionLeaseQuery> pair in peer.leaseQueries)
                    reflectionLeaseQueryScratchKeys.Add(pair.Key);
                for (int i = 0; i < reflectionLeaseQueryScratchKeys.Count; i++)
                {
                    PendingReflectionLeaseQuery pending;
                    if (!peer.leaseQueries.TryGetValue(reflectionLeaseQueryScratchKeys[i], out pending)) continue;
                    if (!ReferenceEquals(pending.channel, peer.delivery)
                        || !ReflectionLeaseObjectCurrent(pending.world, pending.projectile)
                        || now < pending.queuedAt || now - pending.queuedAt >= ReflectionLeaseQueryTimeout)
                    {
                        peer.leaseQueries.Remove(reflectionLeaseQueryScratchKeys[i]);
                        reflectionLeaseExpired++;
                    }
                }
            }
            bool retryDue = ReflectionTransportDue(now, peer.lastLeaseQuery, ReflectionLeaseQueryInterval);
            if (retryDue) peer.lastLeaseQuery = now;
            List<NetworkProjectile> worlds = new List<NetworkProjectile>();
            worlds.Clear();
            foreach (NetworkProjectile world in projectilesState.remoteProjectiles.Values) worlds.Add(world);
            if (worlds.Count == 0) { peer.leaseQueryCursor = 0; return; }
            int start = peer.leaseQueryCursor % worlds.Count;
            int queued = 0;
            for (int priority = 0; priority < 2; priority++)
            for (int visited = 0; visited < worlds.Count; visited++)
            {
                if (peer.leaseQueries.Count >= ProjectileReflectionDeliveryChannel.Window
                    || peer.nextLeaseQuery >= ulong.MaxValue - 1) return;
                int index = (start + visited) % worlds.Count;
                NetworkProjectile state = worlds[index];
                if (!ReflectionLeaseObjectCurrent(state, state.projectile)) continue;
                if (!state.reflectionLeaseNativeSource.HasValue)
                    state.reflectionLeaseNativeSource = ProjectileReflectionAgunimNative.IsReflectable(state.projectile);
                bool urgent = state.reflectionLeaseNativeSource.Value;
                if (urgent != (priority == 0)) continue;
                if (!urgent && queued >= 4) break;
                if (!urgent) peer.leaseQueryCursor = (index + 1) % worlds.Count;
                ProjectileReflectionLeaseLookup known;
                if (peer.leaseQueries.ContainsKey(state.id)
                    || TryGetProjectileReflectionLease(peer, state, out known)
                    || !WantsProjectileReflectionLease(state, now)
                    || (ReferenceEquals(state.reflectionLeaseChannel, peer.delivery)
                        // First discovery must not wait behind another object's retry clock.
                        && ((!urgent && !retryDue) || (now >= state.reflectionLeaseAttemptAt
                            && now - state.reflectionLeaseAttemptAt < ProjectileReflectionDeliveryChannel.RetrySeconds))))
                    continue;
                ProjectileReflectionMessage message = ProjectileReflectionMessageCodec.CreateLeaseQuery(
                    state.id, peer.nextLeaseQuery + 1);
                ulong sequence;
                if (!peer.delivery.TryEnqueue(message, out sequence)) { CountLeaseDiscovery(LeaseMetric.Failure); break; }
                peer.nextLeaseQuery++;
                peer.leaseQueries.Add(state.id, new PendingReflectionLeaseQuery { world = state,
                    projectile = state.projectile, channel = peer.delivery, query = message.Lookup, queuedAt = now });
                state.reflectionLeaseChannel = peer.delivery;
                state.reflectionLeaseProjectile = state.projectile;
                state.reflectionLease = null;
                state.reflectionLeaseAttemptAt = now;
                reflectionLeaseQueries++;
                RecordLeaseAdmission(peer.leaseQueries[state.id]);
                if (!urgent) queued++;
            }
        }

        private bool OracleReply(ReflectionTransportPeer peer,
            ProjectileReflectionLeaseLookup reply)
        {
            if (!IsClient || !ReflectionTransportPeerCurrent(peer) || !peer.ready || peer.delivery == null
                || peer.delivery.Closed || reply == null || reply.Status == ProjectileReflectionLeaseStatus.Query)
                return false;
            PendingReflectionLeaseQuery pending;
            if (!peer.leaseQueries.TryGetValue(reply.ProjectileId, out pending)
                || pending.query.Nonce != reply.Nonce || !ReferenceEquals(pending.channel, peer.delivery))
            { reflectionLeaseRejected++; return true; }
            peer.leaseQueries.Remove(reply.ProjectileId);
            if (!ReflectionLeaseObjectCurrent(pending.world, pending.projectile)
                || Time.unscaledTime < pending.queuedAt
                || Time.unscaledTime - pending.queuedAt >= ReflectionLeaseQueryTimeout)
            { reflectionLeaseRejected++; return true; }
            NetworkProjectile state = pending.world;
            state.reflectionLeaseAttemptAt = Time.unscaledTime;
            if (reply.Status == ProjectileReflectionLeaseStatus.Available)
            {
                if (!peer.delivery.Route.Contains(reply.Lease) || reply.Lease.ProjectileId != state.id
                    || (state.reflection != null && state.reflection.Lease.SameProjectile(reply.Lease)
                        && (state.reflection.Lease.Version > reply.Lease.Version
                            || (state.reflection.Lease.Version == reply.Lease.Version
                                && !state.reflection.Holder.Equals(reply.Holder)))))
                { reflectionLeaseRejected++; return true; }
                state.reflectionLease = reply;
                state.reflectionLeaseChannel = peer.delivery;
                state.reflectionLeaseProjectile = pending.projectile;
            }
            reflectionLeaseReplies++;
            return true;
        }

        private static void HeapInvariant(LeaseHeap heap)
        {
            for (int i=0;i<heap.count;i++)
            {
                LeaseNode n = heap.items[i];
                Check(n != null && n.rank >= 0, "detached timer");
                Check(heap.timer == LeaseTimer.Demand ? n.demandIndex == i :
                    heap.timer == LeaseTimer.FutureAttempt ? n.futureIndex == i :
                    n.retryIndex == i && n.retry == heap, "timer index");
                if (i == 0) continue;
                LeaseNode parent = heap.items[(i-1)/2];
                float a = heap.timer == LeaseTimer.Demand ? n.demandUntil : n.attemptAt;
                float b = heap.timer == LeaseTimer.Demand ? parent.demandUntil : parent.attemptAt;
                Check(a > b || (a == b && n.rank > parent.rank), "heap order");
            }
            for (int i=heap.count;i<heap.items.Length;i++) Check(heap.items[i]==null, "old timer tail");
        }

        private void Invariants()
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            if (d == null) return;
            Check(d.owner == peer && d.channel == peer.delivery && d.lifetime == projectileReflectionLifetime, "owner");
            Check(!d.topologyDirty && d.count == projectilesState.remoteProjectiles.Count && d.byId.Count == d.nodes.Count
                && d.byObject.Count == d.nodes.Count && peer.leaseQueries.Count <= 16, "cardinality");
            int rank = 0, last = -1, members = 0;
            foreach (NetworkProjectile world in projectilesState.remoteProjectiles.Values)
            {
                LeaseNode n = d.byRank[rank];
                bool current = ReflectionLeaseObjectCurrent(world, world.projectile);
                Check(current == (n != null), "rank hole");
                if (current)
                {
                    Check(n.rank==rank && n.world==world && ReferenceEquals(n.projectile, world.projectile)
                        && n.id==world.id && n.birth!=0 && n.epoch==d.epoch && d.byObject[n.projectile]==n
                        && d.byId[n.id]==n && d.nodes[n.slot]==n, "binding identity");
                    int mask = LaneBit(n.lane) | (n.urgent ? 0 : CurrentOrdinary);
                    Check(d.masks[d.byRank.Length + rank]==mask, "rank mask");
                    ProjectileReflectionLeaseLookup known;
                    bool hidden = peer.leaseQueries.ContainsKey(n.id) || TryGetProjectileReflectionLease(peer, world, out known);
                    Check((n.lane != LeaseLane.None ? 1 : 0) + (n.retry != null ? 1 : 0) == (hidden ? 0 : 1),
                        "pending, known or duplicate eligibility");
                    Check((n.demandIndex>=0)==n.demanded && (n.demanded == (Time.unscaledTime<world.reflectionLeaseDemandUntil)),
                        "demand override");
                    if (n.lane!=LeaseLane.None) members++;
                    if (!n.urgent) last=rank;
                }
                else Check(d.masks[d.byRank.Length+rank]==0, "stale mask");
                rank++;
            }
            for (int i=0;i<rank;i++)
            {
                Check(d.previousOrdinary[i]==last,"cursor predecessor");
                LeaseNode n = d.byRank[i];
                if(n!=null && !n.urgent) last=i;
            }
            for (int i=rank;i<d.byRank.Length;i++)
                Check(d.byRank[i]==null && d.masks[d.byRank.Length+i]==0, "old rank tail");
            for (int i=1;i<d.byRank.Length;i++)
                Check(d.masks[i]==(d.masks[2*i] | d.masks[2*i+1]), "tree aggregate");
            for (int i=1;i<d.lanes.Length;i++)
            {
                LeaseList list=d.lanes[i];
                LeaseNode prev=null;
                int count=0;
                for (LeaseNode n=list.head;n!=null;n=n.next)
                {
                    Check(n.prev==prev && (int)n.lane==i && d.byRank[n.rank]==n
                        && (prev==null || n.rank>prev.rank), "lane reciprocity/order");
                    count++; prev=n;
                }
                Check(prev==list.tail && count==list.count, "lane extent");
                members-=count;
            }
            Check(members==0,"lost lane");
            HeapInvariant(d.demand); HeapInvariant(d.active); HeapInvariant(d.dormant); HeapInvariant(d.future);
        }

        private static bool SameLookup(ProjectileReflectionLeaseLookup a, ProjectileReflectionLeaseLookup b)
        {
            return a == null ? b == null : b != null && a.Status == b.Status && a.Nonce == b.Nonce
                && a.ProjectileId == b.ProjectileId && a.Lease.Equals(b.Lease) && a.Holder.Equals(b.Holder);
        }

        private void Compare(EtgMultiplayerPlugin oracle)
        {
            ReflectionTransportPeer other=oracle.peer;
            Check(peer.leaseQueryCursor == other.leaseQueryCursor && peer.lastLeaseQuery.Equals(other.lastLeaseQuery),
                "cursor or retry clock");
            Check(peer.nextLeaseQuery == other.nextLeaseQuery && reflectionLeaseQueries==oracle.reflectionLeaseQueries
                && reflectionLeaseReplies==oracle.reflectionLeaseReplies && reflectionLeaseExpired==oracle.reflectionLeaseExpired
                && reflectionLeaseRejected==oracle.reflectionLeaseRejected && immediateSends==oracle.immediateSends
                && Metric(LeaseMetric.Failure)==oracle.Metric(LeaseMetric.Failure), "nonce, counters or flush");
            Check(peer.leaseQueries.Count==other.leaseQueries.Count && peer.delivery.OutboxCount==other.delivery.OutboxCount,
                "pending or outbox window");
            Check(admissions.Count==oracle.admissions.Count, "admission count");
            int ordinary=0;
            for(int i=0;i<admissions.Count;i++)
            {
                PendingReflectionLeaseQuery a=admissions[i], b=oracle.admissions[i];
                Check(SameLookup(a.query,b.query) && a.channel.Route.Stream==b.channel.Route.Stream
                    && a.queuedAt==b.queuedAt, "ordered admission identity");
                if (a.projectile.native == null) ordinary++;
            }
            Check(ordinary<=4,"ordinary budget");
            admissions.Clear(); oracle.admissions.Clear();
            foreach (KeyValuePair<uint,PendingReflectionLeaseQuery> pair in peer.leaseQueries)
            {
                PendingReflectionLeaseQuery a=pair.Value, b=other.leaseQueries[pair.Key];
                Check(LeasePendingCurrent(peer,a) && SameLookup(a.query,b.query) && a.queuedAt==b.queuedAt
                    && a.channel.Route.Stream==b.channel.Route.Stream && a.projectile.identity==b.projectile.identity
                    && a.world==projectilesState.remoteProjectiles[pair.Key] && b.world==oracle.projectilesState.remoteProjectiles[pair.Key], "pending identity");
            }
            foreach(NetworkProjectile a in projectilesState.remoteProjectiles.Values)
            {
                NetworkProjectile b=oracle.projectilesState.remoteProjectiles[a.id];
                Check(a.reflectionLeaseAttemptAt==b.reflectionLeaseAttemptAt
                    && a.reflectionLeaseDemandUntil==b.reflectionLeaseDemandUntil
                    && SameLookup(a.reflectionLease,b.reflectionLease)
                    && (a.reflectionLeaseChannel==peer.delivery)==(b.reflectionLeaseChannel==other.delivery)
                    && ReferenceEquals(a.reflectionLeaseProjectile,a.projectile)==ReferenceEquals(b.reflectionLeaseProjectile,b.projectile),
                    "world stamps or lease");
            }
            Invariants();
        }

        private static void TickBoth(EtgMultiplayerPlugin a, EtgMultiplayerPlugin b, float now)
        {
            Time.unscaledTime=now;
            a.QueueProjectileReflectionLeaseQueries(a.peer,now);
            b.OracleTick(b.peer,now);
            if (IsFinite(now)) a.Compare(b);
        }

        private static void ReplyBoth(EtgMultiplayerPlugin a, EtgMultiplayerPlugin b,
            uint id, ulong nonce, ProjectileReflectionLeaseStatus status, ulong version, bool hostOwns)
        {
            ProjectileReflectionLeaseLookup reply=new ProjectileReflectionLeaseLookup(id,nonce,status,
                status==ProjectileReflectionLeaseStatus.Available ? Lease(id,version) : default(ProjectileReflectionLease),
                status==ProjectileReflectionLeaseStatus.Available ? (hostOwns ? host : client) : default(ProjectileReflectionParticipant));
            Check(a.ApplyProjectileReflectionLeaseReply(a.peer,reply)==b.OracleReply(b.peer,reply), "reply return");
        }

        private static void DemandBoth(EtgMultiplayerPlugin a, EtgMultiplayerPlugin b, uint id)
        {
            a.NoteProjectileReflectionLeaseDemand(id,a.projectilesState.remoteProjectiles[id].projectile);
            b.NoteProjectileReflectionLeaseDemand(id,b.projectilesState.remoteProjectiles[id].projectile);
        }

        private static void ImmediateBoth(EtgMultiplayerPlugin a, EtgMultiplayerPlugin b, uint id)
        {
            a.TryEnqueueImmediateTier0LeaseQuery(a.projectilesState.remoteProjectiles[id]);
            b.OracleImmediate(b.projectilesState.remoteProjectiles[id]);
            a.Compare(b);
        }

        private static void Trace(int size, string mode, int seed)
        {
            scenario=mode+" n="+size+" seed="+seed;
            EtgMultiplayerPlugin a=new EtgMultiplayerPlugin(), b=new EtgMultiplayerPlugin();
            Guid stream=Guid.NewGuid();
            a.Stream(stream); b.Stream(stream);
            Random random=new Random(seed);
            Time.unscaledTime=0;
            uint[] ids=new uint[size];
            uint next=1;
            for (int i=0;i<size;i++)
            {
                uint id=ids[i]=next++;
                bool urgent=mode=="urgent" || ((mode=="churn" || mode=="mixed") && random.Next(5)==0);
                a.Add(id,urgent); b.Add(id,urgent);
                if(mode=="known") { a.ApplySnapshot(id,1,true); b.ApplySnapshot(id,1,true); }
            }
            bool enabled=mode!="off" && mode!="mixed";
            a.SetReflectionLeasePrefetch(enabled); b.SetReflectionLeasePrefetch(enabled);
            if(mode=="backpressure")
                for(int i=0;i<16;i++)
                {
                    ulong seq;
                    ProjectileReflectionMessage dummy=ProjectileReflectionMessageCodec.CreateLeaseQuery(444,(ulong)(i+1));
                    Check(a.peer.delivery.TryEnqueue(dummy,out seq) && b.peer.delivery.TryEnqueue(dummy,out seq),"fill outbox");
                }
            float now=0;
            TickBoth(a,b,now);
            for(step=0;step<600;step++)
            {
                now+=mode=="pending" ? 0.001f : 0.016f;
                if(mode=="churn" && step%131==130) now-=0.3f;
                Time.unscaledTime=now;
                if(mode=="toggle" || mode=="churn")
                {
                    if(step%17==0)
                    {
                        enabled=!enabled;
                        a.SetReflectionLeasePrefetch(enabled); b.SetReflectionLeasePrefetch(enabled);
                    }
                }
                if(mode=="churn" && step%71==70)
                {
                    stream=Guid.NewGuid(); a.Stream(stream); b.Stream(stream);
                }
                if(size!=0)
                {
                    int slot=random.Next(size);
                    uint id=ids[slot];
                    if(mode=="churn")
                    {
                        // Create multiple holes, then add back in opposite dictionary order.
                        int other=(slot+1)%size;
                        a.Remove(id); b.Remove(id);
                        a.Remove(ids[other]); b.Remove(ids[other]);
                        ids[slot]=next++; ids[other]=next++;
                        bool hot=random.Next(4)==0;
                        a.Add(ids[slot],hot); b.Add(ids[slot],hot);
                        a.Add(ids[other],!hot); b.Add(ids[other],!hot);
                        id=ids[random.Next(size)];
                        if(step%7==0)
                        {
                            a.ApplySnapshot(id,(ulong)step+1,step%2==0);
                            b.ApplySnapshot(id,(ulong)step+1,step%2==0);
                        }
                    }
                    if(mode=="mixed" || mode=="churn") DemandBoth(a,b,id);
                    if(mode=="off")
                    {
                        a.RememberClientReflectionProjection(a.projectilesState.remoteProjectiles[id].projectile,id);
                        b.RememberClientReflectionProjection(b.projectilesState.remoteProjectiles[id].projectile,id);
                    }
                }
                if(mode!="pending" && mode!="backpressure" && mode!="full")
                {
                    a.Drain(); b.Drain();
                    List<uint> pending=new List<uint>(a.peer.leaseQueries.Keys);
                    foreach(uint id in pending)
                    {
                        if(random.Next(3)==0) continue;
                        PendingReflectionLeaseQuery q=a.peer.leaseQueries[id];
                        ProjectileReflectionLeaseStatus status=(ProjectileReflectionLeaseStatus)(1+random.Next(3));
                        ReplyBoth(a,b,id,q.query.Nonce,status,(ulong)step+1,true);
                    }
                }
                TickBoth(a,b,now);
                if (mode=="churn" && size>0 && step%11==0) ImmediateBoth(a,b,ids[random.Next(size)]);
            }
            if (mode!="churn") Check(a.Metric(LeaseMetric.Rebuild)==1,"unnecessary topology sweep");
            if (mode=="churn" && size>0)
                Check(a.Metric(LeaseMetric.Rebuild)==601, "mutations did not coalesce");
            if (mode=="backpressure" && size>0)
                Check(a.peer.nextLeaseQuery==0 && a.Metric(LeaseMetric.Failure)>0, "failed enqueue spent nonce");
            if (mode=="pending") Check(a.Metric(LeaseMetric.Pending)<=600*16,"pending sweep bound");
        }

        private static Func<long> allocated;
        private static readonly StringBuilder report = new StringBuilder();
        private static void Idle(int size, string mode)
        {
            scenario="idle "+mode+" n="+size;
            Time.unscaledTime=0;
            EtgMultiplayerPlugin a=new EtgMultiplayerPlugin();
            a.Stream(Guid.NewGuid());
            a.SetReflectionLeasePrefetch(mode!="off");
            for (uint id=1;id<=size;id++)
            {
                NetworkProjectile state=a.Add(id,false);
                if(mode=="known") a.ApplySnapshot(id,1,true);
                if(mode=="cooling")
                {
                    state.reflectionLeaseChannel=a.peer.delivery;
                    state.reflectionLeaseProjectile=state.projectile;
                    state.reflectionLeaseAttemptAt=0;
                }
            }
            for(int frame=0;frame<200;frame++) a.QueueProjectileReflectionLeaseQueries(a.peer,0);
            Array.Clear(a.metrics,0,a.metrics.Length);
            float dt=mode=="cooling" ? 0.00025f : mode=="pending" ? 0.001f : 0.016f;
            int perFrame=mode=="pending" ? Math.Min(size,16) : 0;
            int[] counters=a.metrics;
            int[] firstFrame=new int[counters.Length], firstValue=new int[counters.Length];
            int firstAllocation=0;
            long firstBytes=0;
            long start=allocated();
            for (int frame=1;frame<=600;frame++)
            {
                Time.unscaledTime=frame*dt;
                a.QueueProjectileReflectionLeaseQueries(a.peer,Time.unscaledTime);
                long observed=allocated()-start;
                if (firstAllocation==0 && observed!=0) { firstAllocation=frame; firstBytes=observed; }
                for (int metric=0;metric<counters.Length;metric++)
                {
                    int expected=metric==LeaseMetric.Pending || metric==LeaseMetric.Current ? frame*perFrame : 0;
                    if (firstFrame[metric]==0 && counters[metric]!=expected)
                    {
                        firstFrame[metric]=frame;
                        firstValue[metric]=counters[metric];
                    }
                }
            }
            long bytes=allocated()-start;
            int[] order={LeaseMetric.Roster,LeaseMetric.Entry,LeaseMetric.Candidate,LeaseMetric.Probe,
                LeaseMetric.Pop,LeaseMetric.Rebuild,LeaseMetric.Failure,LeaseMetric.Success,LeaseMetric.Pending,LeaseMetric.Current};
            string[] names={"roster","entries","candidates","probes","pop","rebuilds","failure","success","pending","current"};
            var summary=new StringBuilder(scenario+" frames=600 bytes="+bytes+" expectedPendingCurrent="+(600*perFrame));
            if (firstAllocation!=0) summary.Append(" firstAllocationFrame="+firstAllocation+" firstBytes="+firstBytes);
            for (int index=0;index<order.Length;index++)
            {
                int metric=order[index];
                summary.Append(" "+names[index]+"="+counters[metric]);
                if (firstFrame[metric]!=0) summary.Append("[firstFrame="+firstFrame[metric]+" value="+firstValue[metric]+"]");
            }
            report.AppendLine(summary.ToString());
            step=firstAllocation!=0 ? firstAllocation : 600;
            Check(bytes==0,"idle allocation: "+summary);
            for (int index=0;index<order.Length;index++)
            {
                int metric=order[index];
                int expected=metric==LeaseMetric.Pending || metric==LeaseMetric.Current ? 600*perFrame : 0;
                step=firstFrame[metric]!=0 ? firstFrame[metric] : 600;
                Check(counters[metric]==expected,"idle "+names[index]+" expected="+expected+": "+summary);
            }
            step=600;
            a.Invariants();
        }

        private static void Boundaries()
        {
            scenario="clocks, nonce and replies";
            EtgMultiplayerPlugin a=new EtgMultiplayerPlugin(), b=new EtgMultiplayerPlugin();
            Guid stream=Guid.NewGuid(); a.Stream(stream); b.Stream(stream);
            a.SetReflectionLeasePrefetch(false); b.SetReflectionLeasePrefetch(false);
            a.Add(1,false); b.Add(1,false);
            TickBoth(a,b,0);
            TickBoth(a,b,float.NaN); TickBoth(a,b,float.PositiveInfinity);
            Check(a.peer.lastLeaseQuery==0 && a.peer.nextLeaseQuery==0, "nonfinite time");
            a.SetReflectionLeasePrefetch(true); b.SetReflectionLeasePrefetch(true);
            TickBoth(a,b,0.001f);
            Check(a.peer.nextLeaseQuery==1,"first between pulses");
            ReplyBoth(a,b,1,77,ProjectileReflectionLeaseStatus.Available,1,true);
            Check(a.peer.leaseQueries.Count==1, "wrong nonce consumed pending");
            ReplyBoth(a,b,1,1,ProjectileReflectionLeaseStatus.Busy,1,true);
            a.SetReflectionLeasePrefetch(false); b.SetReflectionLeasePrefetch(false);
            DemandBoth(a,b,1);
            TickBoth(a,b,0.049999f); TickBoth(a,b,0.05f); TickBoth(a,b,0.050001f);
            TickBoth(a,b,0.250999f); TickBoth(a,b,0.251f); TickBoth(a,b,0.251001f);
            Check(a.peer.nextLeaseQuery==1, "ordinary retry ignored pulse");
            TickBoth(a,b,0.31f);
            Check(a.peer.nextLeaseQuery==2, "demanded retry on pulse");
            ReplyBoth(a,b,1,2,ProjectileReflectionLeaseStatus.Unavailable,1,true);
            ImmediateBoth(a,b,1);
            Check(a.peer.nextLeaseQuery==3,"immediate bypass");
            TickBoth(a,b,0.2f); TickBoth(a,b,0.31f);
            TickBoth(a,b,2.2f); TickBoth(a,b,3.999f);
            DemandBoth(a,b,1);
            TickBoth(a,b,4.001f); TickBoth(a,b,7.99899f);
            TickBoth(a,b,7.999f); TickBoth(a,b,7.99901f);
            TickBoth(a,b,3.8f); // Rewind reactivates expired demand.
            a.peer.nextLeaseQuery=b.peer.nextLeaseQuery=ulong.MaxValue-1;
            TickBoth(a,b,10);
            Check(a.peer.nextLeaseQuery==ulong.MaxValue-1,"nonce exhausted");
            foreach(float t in new float[] {1.99999f,2f,2.00001f})
            {
                a=new EtgMultiplayerPlugin(); b=new EtgMultiplayerPlugin();
                a.Stream(stream); b.Stream(stream);
                a.Add(1,true); b.Add(1,true);
                TickBoth(a,b,0);
                Time.unscaledTime=t;
                ReplyBoth(a,b,1,1,ProjectileReflectionLeaseStatus.Available,1,true);
                TickBoth(a,b,t);
                Check((a.projectilesState.remoteProjectiles[1].reflectionLease!=null)==(t<2), "reply age");
            }
            a=new EtgMultiplayerPlugin(); b=new EtgMultiplayerPlugin();
            a.Stream(stream); b.Stream(stream);
            a.Add(1,true); b.Add(1,true);
            TickBoth(a,b,0); TickBoth(a,b,1.9999f); TickBoth(a,b,2);
            ReplyBoth(a,b,1,1,ProjectileReflectionLeaseStatus.Busy,1,true);
            Check(a.peer.leaseQueries[1].query.Nonce==2 && a.reflectionLeaseExpired==1, "timeout or late nonce");
            a.ApplySnapshot(1,3,true); b.ApplySnapshot(1,3,true);
            Check(a.peer.leaseQueries.Count==1, "snapshot manufactured capacity");
            ReplyBoth(a,b,1,2,ProjectileReflectionLeaseStatus.Busy,1,true);
            TickBoth(a,b,2.01f);
            Check(a.peer.nextLeaseQuery==2 && a.projectilesState.remoteProjectiles[1].reflectionLease!=null, "busy lost snapshot");
            a.ApplySnapshot(1,4,false); b.ApplySnapshot(1,4,false);
            TickBoth(a,b,2.24999f); TickBoth(a,b,2.25f); TickBoth(a,b,2.25001f);
            Check(a.peer.nextLeaseQuery==3,"urgent cooldown");
            ReplyBoth(a,b,1,3,ProjectileReflectionLeaseStatus.Available,4,true);
            TickBoth(a,b,2.51f);
            ReplyBoth(a,b,1,4,ProjectileReflectionLeaseStatus.Available,3,true);
            TickBoth(a,b,2.8f);
            Check(a.projectilesState.remoteProjectiles[1].reflectionLease==null, "obsolete holder/version");
            ProjectileReflectionMessageDelivery old=a.peer.delivery;
            stream=Guid.NewGuid(); a.Stream(stream); b.Stream(stream);
            TickBoth(a,b,2.81f);
            LeaseDiscoveryIndex successor=a.leaseDiscovery;
            a.ReleaseLeaseChannel(a.peer,old);
            Check(successor==a.leaseDiscovery && successor.owner==a.peer,"late channel close");
            ReplyBoth(a,b,1,5,ProjectileReflectionLeaseStatus.Available,5,true);
            TickBoth(a,b,2.82f);
        }

        private static void Clean(LeaseNode n)
        {
            Check(n.world==null && ReferenceEquals(n.projectile,null) && n.prev==null && n.next==null
                && n.slot==-1 && n.rank==-1 && n.retry==null && n.retryIndex==-1 && n.demandIndex==-1
                && n.futureIndex==-1 && n.epoch==0 && n.birth==0 && n.attemptAt==0 && n.demandUntil==0
                && n.lane==LeaseLane.None,"stale detached node");
        }

        private static void ReusedBirths()
        {
            scenario="pooled local then remote birth";
            Time.unscaledTime=1;
            EtgMultiplayerPlugin a=Instance=new EtgMultiplayerPlugin();
            a.Stream(Guid.NewGuid());
            NetworkProjectile s=a.Add(1,true);
            Projectile p=s.projectile;
            a.QueueProjectileReflectionLeaseQueries(a.peer,1);
            LeaseNode old=a.leaseDiscovery.byId[1];
            NetworkProjectileReused(p); // OnDespawned, both remote maps still present.
            Clean(old);
            Check(s.reflectionLeaseRetired && a.peer.leaseQueries.Count==0,"pool did not retire old lease");
            object spawn=null;
            NetworkProjectileReused(p); // OnSpawned, before the Priority.Last reflection prefix.
            ProjectileReflectionSpawnPrefix(p,true,ref spawn);
            Check(spawn!=null,"missing local birth witness");
            ProjectileReflectionSpawnObserveFinalizer(null,spawn,true);
            ProjectileReflectionSpawnFinalizer(p,null,spawn,true);
            a.NoteProjectileReflectionLeaseDemand(1,p);
            a.TryEnqueueImmediateTier0LeaseQuery(s);
            a.QueueProjectileReflectionLeaseQueries(a.peer,Time.unscaledTime=2);
            Check(s.reflectionLeaseRetired && a.projectilesState.remoteProjectiles[1]==s && a.projectilesState.remoteProjectileIds[p]==1
                && a.leaseDiscovery.nodes.Count==0 && a.peer.leaseQueries.Count==0 && a.peer.nextLeaseQuery==1,
                "local birth revived the old remote ID");

            // A fresh registration can use the same object, even after local reuse.
            a.Remove(1);
            s=new NetworkProjectile {id=2,projectile=p};
            a.projectilesState.remoteProjectiles.Add(2,s);
            a.projectilesState.remoteProjectileIds.Add(p,2);
            a.RememberClientReflectionProjection(p,2);
            a.QueueProjectileReflectionLeaseQueries(a.peer,2);
            Check(a.peer.leaseQueries[2].query.Nonce==2,"fresh registration suppressed");
            // Deferred replica initialization invokes OnSpawned after registration.
            a.spawningRemoteProjectileReplica++;
            try
            {
                NetworkProjectileReused(p);
                Check(s.reflectionLeaseRetired,"remote prefix did not retire");
                ProjectileReflectionSpawnPrefix(p,true,ref spawn);
                ProjectileReflectionSpawnObserveFinalizer(null,spawn,true);
                ProjectileReflectionSpawnFinalizer(p,null,spawn,true);
            }
            finally { a.spawningRemoteProjectileReplica--; }
            a.QueueProjectileReflectionLeaseQueries(a.peer,2);
            Check(!s.reflectionLeaseRetired && a.peer.leaseQueries[2].query.Nonce==3
                && !a.peer.leaseQueries.ContainsKey(1),"successful replica birth stayed retired");
            a.Invariants();
        }

        private void AdmitFlagOnlyReplica(NetworkProjectile s)
        {
            // Nondeferred CreateRemoteProjectileCore: the flag is the sole Tier-0 proof.
            Check((s.flags & 0x40)!=0 && !ProjectileReflectionAgunimNative.IsReflectable(s.projectile),
                "expected a flag-only replica");
            RememberClientReflectionProjection(s.projectile,s.id);
            s.reflectionLeaseNativeSource=true;
            NoteProjectileReflectionLeaseDemand(s.id,s.projectile);
            TryEnqueueImmediateTier0LeaseQuery(s);
        }

        private static void FailedConstructionRetry(bool sweepFirst)
        {
            scenario="flag-only post-admission failure, prefetch off, sweep="+sweepFirst;
            EtgMultiplayerPlugin a=new EtgMultiplayerPlugin();
            a.Stream(Guid.NewGuid());
            a.SetReflectionLeasePrefetch(false);
            Time.unscaledTime=1;
            NetworkProjectile s=a.Add(1,false);
            s.flags=0x40;
            a.projectilesState.pendingProjectiles.Add(1,s);
            a.AdmitFlagOnlyReplica(s);
            PendingReflectionLeaseQuery first=a.peer.leaseQueries[1];
            // Failure after admission drops both maps, without retirement or ResetForPool.
            a.projectilesState.remoteProjectileIds.Remove(s.projectile);
            a.projectilesState.remoteProjectiles.Remove(1);
            s.projectile.destroyed=true;
            if (sweepFirst) a.QueueProjectileReflectionLeaseQueries(a.peer,1);
            Time.unscaledTime=2;
            s=a.projectilesState.pendingProjectiles[1];
            Check(ReferenceEquals(s.reflectionLeaseProjectile,first.projectile),"failed attempt lost its stamp");
            s.projectile=new Projectile {identity=++a.objects};
            a.projectilesState.remoteProjectiles.Add(1,s);
            a.projectilesState.remoteProjectileIds.Add(s.projectile,1);
            a.AdmitFlagOnlyReplica(s);
            a.projectilesState.pendingProjectiles.Remove(1);
            a.QueueProjectileReflectionLeaseQueries(a.peer,2);
            PendingReflectionLeaseQuery retry;
            Check(a.peer.leaseQueries.TryGetValue(1,out retry),"replacement not admitted");
            Check(retry.query.Nonce==2 && retry.projectile==s.projectile && retry.birth!=first.birth
                && a.LeasePendingCurrent(a.peer,retry) && a.reflectionLeaseExpired==1,"stale admission survived retry");
            LeaseNode n=a.leaseDiscovery.byId[1];
            Check(n.urgent && n.demanded && n.demandUntil==2+ReflectionLeaseDemandSeconds,
                "fresh Tier-0 urgency or demand lost");
            ProjectileReflectionLeaseLookup busy=ProjectileReflectionMessageCodec.CreateLeaseReply(
                retry.query,ProjectileReflectionLeaseStatus.Busy,default(ProjectileReflectionLease),
                default(ProjectileReflectionParticipant)).Lookup;
            Check(a.ApplyProjectileReflectionLeaseReply(a.peer,busy) && n.retry==a.leaseDiscovery.active,
                "Busy put fresh Tier-0 demand to sleep");
            float due=2+ProjectileReflectionDeliveryChannel.RetrySeconds;
            a.QueueProjectileReflectionLeaseQueries(a.peer,Time.unscaledTime=due-0.01f);
            Check(a.peer.leaseQueries.Count==0,"Busy ignored cooldown");
            a.QueueProjectileReflectionLeaseQueries(a.peer,Time.unscaledTime=due);
            Check(a.peer.leaseQueries.TryGetValue(1,out retry) && retry.query.Nonce==3
                && retry.projectile==s.projectile && !a.reflectionLeasePrefetch,
                "Busy did not retry the new flag-only replica");
            a.Invariants();
        }

        private static void Lifecycle()
        {
            scenario="pooling and lifetime";
            Time.unscaledTime=1;
            EtgMultiplayerPlugin a=new EtgMultiplayerPlugin();
            Instance=a;
            a.Stream(Guid.NewGuid());
            NetworkProjectile s=a.Add(1,true);
            Projectile p=s.projectile;
            a.NoteProjectileReflectionLeaseDemand(1,p);
            a.QueueProjectileReflectionLeaseQueries(a.peer,1);
            LeaseNode old=a.leaseDiscovery.byId[1];
            ulong birth=old.birth;
            object spawn=null;
            ProjectileReflectionSpawnPrefix(p,true,ref spawn);
            Exception error=new Exception("failed");
            ProjectileReflectionSpawnObserveFinalizer(error,spawn,true);
            ProjectileReflectionSpawnFinalizer(p,null,spawn,true);
            Check(a.leaseDiscovery.byId[1]==old && a.clientReflectionSeenProjects.ContainsKey(p),"failed spawn");
            ProjectileReflectionSpawnPrefix(p,true,ref spawn);
            ProjectileReflectionSpawnObserveFinalizer(null,spawn,false);
            ProjectileReflectionSpawnFinalizer(p,null,spawn,false);
            Check(a.leaseDiscovery.byId[1]==old,"skipped spawn");
            ProjectileReflectionSpawnPrefix(p,true,ref spawn);
            ProjectileReflectionSpawnObserveFinalizer(null,spawn,true);
            ProjectileReflectionSpawnFinalizer(p,null,spawn,true);
            Clean(old);
            Check(a.peer.leaseQueries.Count==0 && s.reflectionLeaseAttemptAt==0 && s.reflectionLeaseDemandUntil==0,
                "successful birth did not clear stamps");
            a.RememberClientReflectionProjection(p,1);
            a.QueueProjectileReflectionLeaseQueries(a.peer,1);
            old=a.leaseDiscovery.byId[1];
            Check(old.birth!=birth && a.peer.leaseQueries[1].query.Nonce==2,"same triple inherited old birth");
            a.projectilesState.remoteProjectileIds.Remove(p); p.destroyed=true;
            a.RetireProjectileReflectionLease(p);
            Clean(old);
            Check(s.reflectionLeaseRetired && a.peer.leaseQueries.Count==0 && a.reflectionLeaseExpired==0,
                "destroyed-null or missing reverse map retirement");
            a.projectilesState.remoteProjectiles.Clear();
            a.QueueProjectileReflectionLeaseQueries(a.peer,1);
            Check(a.peer.leaseQueryCursor==0 && a.leaseDiscovery.nodes.Count==0,"empty cursor");
            p.destroyed=false;
            s=new NetworkProjectile {id=2,projectile=p};
            a.projectilesState.remoteProjectiles[2]=s;
            a.projectilesState.remoteProjectileIds[p]=2;
            a.RememberClientReflectionProjection(p,2);
            a.QueueProjectileReflectionLeaseQueries(a.peer,1);
            old=a.leaseDiscovery.byId[2];
            a.Remove(2); s=a.Add(2,false);
            a.projectilesState.remoteProjectileIds.Remove(s.projectile);
            s.projectile.identity=p.identity; // Model recycled integer ID, distinct managed identity.
            a.projectilesState.remoteProjectileIds.Add(s.projectile,2);
            a.QueueProjectileReflectionLeaseQueries(a.peer,1);
            Clean(old);
            Check(a.leaseDiscovery.byId[2].projectile==s.projectile && a.leaseDiscovery.byId[2].world==s,
                "same id replacement");
            a.RetireProjectileReflectionLease(p);
            Check(a.peer.leaseQueries.ContainsKey(2),"late retirement hit replacement");
            p=s.projectile;
            a.nativeReflectionQuarantines.Add(new NativeReflectionQuarantine {
                projectile=new WeakReference(p),projectileEnabled=true });
            a.InvalidateLeaseBirth(p,null);
            ProjectileReflectionSpawnPrefix(p,true,ref spawn);
            ProjectileReflectionSpawnObserveFinalizer(error,spawn,true);
            ProjectileReflectionSpawnFinalizer(p,null,spawn,true);
            a.QueueProjectileReflectionLeaseQueries(a.peer,1);
            Check(!a.leaseDiscovery.byId.ContainsKey(2) && !p.enabled && !p.specRigidbody.enabled,"quarantine lost");
            a.spawningRemoteProjectileReplica++;
            ProjectileReflectionSpawnPrefix(p,true,ref spawn);
            ProjectileReflectionSpawnFinalizer(p,null,spawn,true);
            a.spawningRemoteProjectileReplica--;
            a.QueueProjectileReflectionLeaseQueries(a.peer,1);
            Check(a.leaseDiscovery.byId.ContainsKey(2),"replica birth did not clear quarantine");
            NetworkProjectile metadata=new NetworkProjectile {id=3};
            a.projectilesState.pendingProjectiles[3]=metadata;
            a.ApplySnapshot(3,1,true);
            a.QueueProjectileReflectionLeaseQueries(a.peer,1);
            Check(!a.leaseDiscovery.byId.ContainsKey(3),"metadata-only birth");
            a.projectilesState.pendingProjectiles.Clear(); metadata.projectile=new Projectile {identity=999};
            a.projectilesState.remoteProjectiles[3]=metadata;
            a.QueueProjectileReflectionLeaseQueries(a.peer,1);
            Check(!a.leaseDiscovery.byId.ContainsKey(3),"partial mapping admitted");
            a.projectilesState.remoteProjectileIds[metadata.projectile]=3;
            a.RememberClientReflectionProjection(metadata.projectile,3);
            ProjectileReflectionSpawnPrefix(metadata.projectile,true,ref spawn);
            a.ApplySnapshot(3,2,true);
            ProjectileReflectionSpawnFinalizer(metadata.projectile,null,spawn,true);
            a.QueueProjectileReflectionLeaseQueries(a.peer,1);
            Check(a.leaseDiscovery.byId[3].lane==LeaseLane.None && !a.peer.leaseQueries.ContainsKey(3),
                "new snapshot lost during registration");
            a.RememberClientReflectionProjections();
            a.QueueProjectileReflectionLeaseQueries(a.peer,1);
            a.Invariants();
            LeaseDiscoveryIndex d=a.leaseDiscovery;
            old=d.byId[3];
            a.ReleaseLeaseLifetime(a.projectileReflectionLifetime);
            Clean(old);
            Check(a.leaseDiscovery==null && d.owner==null && d.channel==null && d.lifetime==null
                && a.peer.leaseQueries.Count==0 && a.clientReflectionSeenProjects.Count>0,"lifetime reset");
            a=new EtgMultiplayerPlugin(); a.Stream(Guid.NewGuid());
            a.closeInFlush=true;
            a.TryEnqueueImmediateTier0LeaseQuery(a.Add(1,true));
            Check(a.leaseDiscovery==null && a.peer.closed && a.peer.leaseQueries.Count==0
                && a.peer.nextLeaseQuery==1 && a.immediateSends==1, "reentrant flush");
            a=new EtgMultiplayerPlugin(); a.Stream(Guid.NewGuid());
            a.IsClient=false; a.QueueProjectileReflectionLeaseQueries(a.peer,1);
            a.IsClient=true; a.peer.ready=false; a.QueueProjectileReflectionLeaseQueries(a.peer,1);
            Check(a.leaseDiscovery==null,"host or pre-ready index");
            a.peer.ready=true;
            for(uint i=1;i<=1025;i++) a.Add(i,false);
            GameManager.Instance=new GameManager { PrimaryPlayer=new PlayerController(),
                partner=new PlayerController(), CurrentGameType=GameManager.GameType.COOP_2_PLAYER };
            GameManager.Instance.partner.synergies.Add(CustomSynergyType.ELDER_BLANK_BULLETS);
            a.UpdateProjectileReflectionLeasePrefetch();
            GameManager.Instance.partner.synergies.Remove(CustomSynergyType.ELDER_BLANK_BULLETS); a.UpdateProjectileReflectionLeasePrefetch();
            Check(a.reflectionLeasePrefetch,"partner/frame latch");
            Time.frameCount++; a.UpdateProjectileReflectionLeasePrefetch();
            Check(!a.reflectionLeasePrefetch,"prefetch off");
            a.QueueProjectileReflectionLeaseQueries(a.peer,1); a.Invariants();
            a.NoteRuntimeObservedReflector(); Time.frameCount++;
            a.UpdateProjectileReflectionLeasePrefetch(); a.QueueProjectileReflectionLeaseQueries(a.peer,1);
            Check(a.reflectionLeasePrefetch && a.peer.leaseQueries.Count==4 && a.Metric(LeaseMetric.Rebuild)==1,
                "growth, sticky capability or budget");
            a.ClearProjectileReflectionTransport();
            Check(a.leaseDiscovery==null,"scope teardown");
        }

        // The same memory-only ACK-hole case also runs in the delivery suite.
        private static ProjectileReflectionParticipant Client { get { return client; } }
        private static ProjectileReflectionParticipant Host { get { return host; } }
        private static ProjectileReflectionDeliveryRoute Route(ProjectileReflectionParticipant local,
            ProjectileReflectionParticipant remote)
        {
            return new ProjectileReflectionDeliveryRoute(session, branch, host.Incarnation, 1, Guid.NewGuid(), local, remote);
        }
        private static void Require(bool ok, string reason) { Check(ok, reason); }

        public static string RunLeaseDiscoveryTests()
        {
            MethodInfo counter=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
            if (counter==null) throw new NotSupportedException("Allocation counter unavailable");
            allocated=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),counter);
            allocated();
            scenario="delivery hole";
            LeaseQueryAckHole();
            Boundaries(); ReusedBirths(); FailedConstructionRetry(true); FailedConstructionRetry(false); Lifecycle();
            foreach (int size in new int[] {0,200,512})
            {
                foreach (string mode in new string[] {"off","known","cooling","pending"}) Idle(size,mode);
                foreach (string mode in new string[] {"off","known","pending","toggle","urgent","mixed",
                    "backpressure","full","churn"}) Trace(size,mode,2130+size);
                if (size>0) Trace(size,"churn",7919+size);
            }
            return report.ToString()+"PASS WF-5 checks="+checks+
                " frames=600 sizes=0,200,512 oracle=scan churn=seeded network=memory Unity=stub";
        }
    }
}
