using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // [BEAM-HOLD-OWNER]
        internal sealed class EnemyBeamSlot
        {
            public bool hasTip;
            public Vector2 tip;
            public float angle;
            public uint tipId;
            public GameObject go;
            public BasicBeamController beam;
            public int createdFrame = -1;
        }

        internal sealed class EnemyBeamHold
        {
            public int enemyId;
            public AIActor actor;
            public AIBeamShooter[] shooters = new AIBeamShooter[EnemyBeamHoldController.EnemyBeamHoldMaxViews];
            public EnemyBeamSlot[] slots = new EnemyBeamSlot[EnemyBeamHoldController.EnemyBeamHoldMaxViews];
            public Projectile beamPrefab;
            public float firingTime;
            public long firingTimeTicks;     // #286 r4 R2/R9: one conversion at arm, ticks everywhere
            public float tailPadSeconds;
            public long tailPadTicks;
            public int defaultTemplate;
            public List<int> acceptedTemplates = new List<int>();
            public int epoch;
            public bool armed;
            public bool authorityObserved;
            // #286 r4 W0: every F4 window endpoint lives in the UTC wall-clock domain
            // (DateTime.UtcNow.Ticks), the same clock as A's holdFirstUtcTicks and the
            // [beamhold] utc= tokens.  The r3 float fields were BraveTime scaled seconds.
            public long armUtc;
            public float scaledAtArm;
            public float realtimeAtArm;      // #286 r4 R12: monotonic step check cross-reference
            public long windowStartUtc;
            public long windowEndUtc;
            public long hardEndUtc;
            public bool hasLastTip;
            public long lastTipUtc;
            public bool lastTipSeen;
            public long lastEndUtc;          // #286 r4 R24: set on every End path (0 = never)
            public int tips;
            public int assigns;
            public int created;
            public int createdSlots;
            public int ceased;
            public int forced;
            public int live;
            public int maxLive;
            public int litFrames;
            public int aimLogs;
            public int skipLogs;
            public int rejectLogs;
            public int slotCoverage;
            public bool[] slotEverUsed = new bool[EnemyBeamHoldController.EnemyBeamHoldMaxViews];
            public int rejOwner;
            public int rejKind;
            public int rejTemplate;
            public int rejVelocity;
            public int rejDistance;
        }

        private readonly Dictionary<int, EnemyBeamHold> enemyBeamHolds = new Dictionary<int, EnemyBeamHold>();

        internal sealed class EnemyBeamHoldTailState
        {
            internal readonly List<int> enemyBeamHoldExpired = new List<int>();
            internal float enemyBeamHoldEnrollTimer;
            internal int enemyBeamHoldLogLines;
            internal bool enemyBeamHoldLogTruncated;
            internal int enemyBeamHoldInstantiateFail;
            internal int enemyBeamHoldSkipTotal;
        }

        private readonly EnemyBeamHoldTailState enemyBeamHoldTailState = new EnemyBeamHoldTailState();
        // [/BEAM-HOLD-OWNER]

        private static bool SampleEnemyBeamHoldActive(EnemyState state)
        {
            return EnemyBeamHoldController.SampleEnemyBeamHoldActive(state.guid, state.actor, ref state.hostBeamHoldShooters);
        }

        private void TickEnemyBeamHolds(float dt) { EnemyBeamHoldController.TickEnemyBeamHolds(this, dt); }
        private void NoteRemoteProjectile(NetworkProjectile state, Projectile prefab) { EnemyBeamHoldController.NoteRemoteProjectile(this, state, prefab); }
        private void ClearEnemyBeamHolds() { EnemyBeamHoldController.ClearEnemyBeamHolds(this); }

        internal bool BeamHoldClient { get { return IsClient; } }
        internal long BeamHoldUtc { get { return DateTime.UtcNow.Ticks; } }
        internal Dictionary<int, EnemyBeamHold> BeamHolds { get { return enemyBeamHolds; } }
        internal EnemyBeamHoldTailState BeamHoldTail { get { return enemyBeamHoldTailState; } }
        internal bool HasBeamHoldEnemy(int id) { return enemyStates.ContainsKey(id); }
        internal bool FreshBeamHold(int id)
        {
            EnemyState state;
            return enemyStates.TryGetValue(id, out state) && state.beamHoldActive
                && Time.unscaledTime - state.lastPacket < EnemySnapshotTimeout;
        }
        internal void BeamHoldLog(string line) { LogBoth(line); }

        // [BEAM-HOLD-ENROLL]
        internal void TryEnrollEnemyBeamHolds()
        {
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
            {
                EnemyState state = pair.Value;
                if (state == null || state.actor == null) continue;
                if (!string.Equals(state.guid, EnemyBeamHoldController.EnemyBeamHoldGuid, StringComparison.Ordinal)) continue;
                if (enemyBeamHolds.ContainsKey(pair.Key)) continue;
                EnemyBeamHoldController.TryEnrollEnemyBeamHold(this, pair.Key, state.actor);
            }
        }
        // [/BEAM-HOLD-ENROLL]

        private const float ReflectionLeaseQueryInterval = 0.05f, ReflectionLeaseQueryTimeout = 2f;
        private const float ReflectionLeaseDemandSeconds = 2 * ReflectionLeaseQueryTimeout;

        private sealed class PendingReflectionLeaseQuery
        {
            internal NetworkProjectile world;
            internal Projectile projectile;
            internal ProjectileReflectionMessageDelivery channel;
            internal ProjectileReflectionLeaseLookup query;
            internal float queuedAt;
            internal ulong epoch, birth;
        }

        private long reflectionLeaseQueries, reflectionLeaseReplies, reflectionLeaseRejected, reflectionLeaseExpired;
        private bool reflectionLeasePrefetch = true;

        // The lane bit describes readiness; CurrentOrdinary describes the old scan's
        // cursor movement, including known, pending, disabled and cooling objects.
        private enum LeaseLane { None, Urgent, DemandFirst, OrdinaryFirst, DemandRetry, OrdinaryRetry }
        private const int CurrentOrdinary = 64;
        private static int LaneBit(LeaseLane lane) { return lane == LeaseLane.None ? 0 : 1 << (int)lane; }

        private sealed class LeaseNode
        {
            internal uint id;
            internal NetworkProjectile world;
            internal Projectile projectile;
            internal ulong epoch, birth;
            internal int rank = -1, slot = -1;
            internal bool urgent, demanded;
            internal LeaseLane lane;
            internal LeaseNode prev, next;
            internal int retryIndex = -1, demandIndex = -1, futureIndex = -1;
            internal LeaseHeap retry;
            internal float attemptAt, demandUntil;
        }

        private sealed class LeaseList
        {
            internal LeaseNode head, tail;
            internal int count;
        }

        // After a clock rewind, a future attempt is initially ready, then enters
        // cooldown when time catches up. That crossing is independent of readiness.
        private enum LeaseTimer { Retry, Demand, FutureAttempt }

        private sealed class LeaseHeap
        {
            internal readonly LeaseTimer timer;
            internal LeaseNode[] items = new LeaseNode[512];
            internal int count;

            internal LeaseHeap(LeaseTimer kind) { timer = kind; }

            private bool Earlier(LeaseNode a, LeaseNode b)
            {
                float x = timer == LeaseTimer.Demand ? a.demandUntil : a.attemptAt;
                float y = timer == LeaseTimer.Demand ? b.demandUntil : b.attemptAt;
                return x < y || (x == y && a.rank < b.rank);
            }

            private void Put(int index, LeaseNode node)
            {
                if (index >= 0) items[index] = node;
                if (timer == LeaseTimer.Demand) node.demandIndex = index;
                else if (timer == LeaseTimer.FutureAttempt) node.futureIndex = index;
                else
                {
                    node.retryIndex = index;
                    node.retry = index < 0 ? null : this;
                }
            }

            private void Repair(int slot, LeaseNode node)
            {
                while (slot > 0 && Earlier(node, items[(slot - 1) / 2]))
                {
                    int parent = (slot - 1) / 2;
                    Put(slot, items[parent]);
                    slot = parent;
                }
                while (slot * 2 + 1 < count)
                {
                    int child = slot * 2 + 1;
                    if (child + 1 < count && Earlier(items[child + 1], items[child])) child++;
                    if (!Earlier(items[child], node)) break;
                    Put(slot, items[child]);
                    slot = child;
                }
                Put(slot, node);
            }

            internal void Add(LeaseNode node)
            {
                if (count == items.Length) Array.Resize(ref items, items.Length * 2);
                Repair(count++, node);
            }

            internal void Remove(int slot)
            {
                if (slot < 0) return;
                Put(-1, items[slot]);
                LeaseNode last = items[--count];
                items[count] = null;
                if (slot < count) Repair(slot, last);
            }

            internal bool Due(float now)
            {
                if (count == 0) return false;
                LeaseNode first = items[0];
                if (timer == LeaseTimer.Demand) return now >= first.demandUntil;
                if (timer == LeaseTimer.FutureAttempt) return now >= first.attemptAt;
                return now - first.attemptAt >= ProjectileReflectionDeliveryChannel.RetrySeconds;
            }
        }

        // Unity may recycle an instance ID or give an already-destroyed object
        // null semantics. Retirement uses managed identity, not Unity equality.
        private sealed class LeaseObjectComparer : IEqualityComparer<Projectile>
        {
            public bool Equals(Projectile a, Projectile b) { return ReferenceEquals(a, b); }
            public int GetHashCode(Projectile p) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(p); }
        }

        private sealed class LeaseDiscoveryIndex
        {
            internal ReflectionTransportPeer owner;
            internal ProjectileReflectionMessageDelivery channel;
            internal object lifetime;
            internal ulong epoch, nextBirth;
            internal float lastNow = float.NaN;
            internal bool topologyDirty = true;
            internal int count;
            internal readonly Dictionary<uint, LeaseNode> byId = new Dictionary<uint, LeaseNode>(512);
            internal readonly Dictionary<Projectile, LeaseNode> byObject =
                new Dictionary<Projectile, LeaseNode>(512, new LeaseObjectComparer());
            internal readonly HashSet<uint> notices = new HashSet<uint>();
            internal readonly List<LeaseNode> nodes = new List<LeaseNode>(512);
            internal LeaseNode[] byRank = new LeaseNode[512];
            internal byte[] masks = new byte[1024];
            internal int[] previousOrdinary = new int[512];
            internal readonly LeaseList[] lanes = new LeaseList[6];
            internal readonly LeaseHeap demand = new LeaseHeap(LeaseTimer.Demand);
            internal readonly LeaseHeap active = new LeaseHeap(LeaseTimer.Retry);
            internal readonly LeaseHeap dormant = new LeaseHeap(LeaseTimer.Retry);
            internal readonly LeaseHeap future = new LeaseHeap(LeaseTimer.FutureAttempt);

            internal LeaseDiscoveryIndex()
            {
                for (int i = 0; i < lanes.Length; i++) lanes[i] = new LeaseList();
            }

            internal void SetMask(int rank, int mask)
            {
                int i = byRank.Length + rank;
                while (masks[i] != mask)
                {
                    masks[i] = (byte)mask;
                    i >>= 1;
                    if (i == 0) return;
                    mask = masks[2 * i] | masks[2 * i + 1];
                }
            }

            // First (or last) matching rank in [lo,hi). Skip whole ineligible subtrees.
            internal int Find(int mask, int lo, int hi, bool last)
            {
                return Find(mask, lo, hi, last, 1, 0, byRank.Length);
            }

            private int Find(int mask, int lo, int hi, bool last, int i, int left, int right)
            {
                if ((masks[i] & mask) == 0 || hi <= left || lo >= right) return -1;
                if (right - left == 1) return left;
                int mid = (left + right) >> 1;
                int hit = last ? Find(mask, lo, hi, true, 2 * i + 1, mid, right)
                    : Find(mask, lo, hi, false, 2 * i, left, mid);
                if (hit >= 0) return hit;
                return last ? Find(mask, lo, hi, true, 2 * i, left, mid)
                    : Find(mask, lo, hi, false, 2 * i + 1, mid, right);
            }

            internal void Link(LeaseNode n, LeaseLane lane)
            {
                LeaseList list = lanes[(int)lane];
                int before = Find(LaneBit(lane), 0, n.rank, true);
                n.prev = before < 0 ? null : byRank[before];
                n.next = n.prev == null ? list.head : n.prev.next;
                if (n.prev == null) list.head = n; else n.prev.next = n;
                if (n.next == null) list.tail = n; else n.next.prev = n;
                list.count++;
                n.lane = lane;
                SetMask(n.rank, LaneBit(lane) | (n.urgent ? 0 : CurrentOrdinary));
            }

            internal void Unschedule(LeaseNode n)
            {
                if (n.lane != LeaseLane.None)
                {
                    LeaseList list = lanes[(int)n.lane];
                    if (n.prev == null) list.head = n.next; else n.prev.next = n.next;
                    if (n.next == null) list.tail = n.prev; else n.next.prev = n.prev;
                    list.count--;
                    n.prev = n.next = null;
                    n.lane = LeaseLane.None;
                    SetMask(n.rank, n.urgent ? 0 : CurrentOrdinary);
                }
                if (n.retry != null) n.retry.Remove(n.retryIndex);
                demand.Remove(n.demandIndex);
                future.Remove(n.futureIndex);
            }

            internal void Unrank(LeaseNode n)
            {
                Unschedule(n);
                if (n.rank < 0) return;
                SetMask(n.rank, 0);
                byRank[n.rank] = null;
                n.rank = -1;
            }

            internal void Detach(LeaseNode n)
            {
                Unrank(n);
                LeaseNode current;
                if (byId.TryGetValue(n.id, out current) && ReferenceEquals(current, n)) byId.Remove(n.id);
                if (byObject.TryGetValue(n.projectile, out current) && ReferenceEquals(current, n))
                    byObject.Remove(n.projectile);
                LeaseNode last = nodes[nodes.Count - 1];
                nodes[n.slot] = last;
                last.slot = n.slot;
                nodes.RemoveAt(nodes.Count - 1);
                n.slot = -1;
                n.id = 0;
                n.birth = n.epoch = 0;
                n.world = null;
                n.projectile = null;
                n.urgent = n.demanded = false;
                n.attemptAt = n.demandUntil = 0;
                topologyDirty = true;
            }
        }

        private LeaseDiscoveryIndex leaseDiscovery;
        private ulong leaseDiscoveryEpoch;
        private readonly List<uint> reflectionLeaseQueryScratchKeys =
            new List<uint>(ProjectileReflectionDeliveryChannel.Window);

        // No implementation in the plugin: C# 5 erases these calls and arguments.
        private enum LeaseMetric { Roster, Entry, Candidate, Current, Pending, Pop, Rebuild, Success, Failure, Probe }
        partial void CountLeaseDiscovery(LeaseMetric metric);
        partial void RecordLeaseAdmission(PendingReflectionLeaseQuery admission);

        private bool ReflectionLeaseObjectCurrent(NetworkProjectile state, Projectile projectile)
        {
            CountLeaseDiscovery(LeaseMetric.Current);
            NetworkProjectile current;
            uint id;
            return IsClient && state != null && !state.reflectionLeaseRetired
                && projectile != null && !NativeReflectionQuarantined(projectile)
                && ReferenceEquals(state.projectile, projectile) && !projectilesState.removedProjectileIds.Contains(state.id)
                && projectilesState.remoteProjectiles.TryGetValue(state.id, out current) && ReferenceEquals(current, state)
                && projectilesState.remoteProjectileIds.TryGetValue(projectile, out id) && id == state.id;
        }

        private bool TryGetProjectileReflectionLease(ReflectionTransportPeer peer, NetworkProjectile state,
            out ProjectileReflectionLeaseLookup lookup)
        {
            lookup = null;
            if (!ReflectionTransportPeerCurrent(peer) || !peer.ready || peer.delivery == null
                || peer.delivery.Closed || !ReflectionLeaseObjectCurrent(state, state == null ? null : state.projectile)
                || !ReferenceEquals(state.reflectionLeaseChannel, peer.delivery)
                || !ReferenceEquals(state.reflectionLeaseProjectile, state.projectile)) return false;
            ProjectileReflectionLeaseLookup cached = state.reflectionLease;
            if (cached == null || cached.Status != ProjectileReflectionLeaseStatus.Available
                || !peer.delivery.Route.Contains(cached.Lease)
                || (state.reflection != null && state.reflection.Lease.SameProjectile(cached.Lease)
                    && (state.reflection.Lease.Version > cached.Lease.Version
                        || (state.reflection.Lease.Version == cached.Lease.Version
                            && !state.reflection.Holder.Equals(cached.Holder))))) return false;
            lookup = cached;
            return true;
        }

        private static bool SameLeaseBinding(LeaseNode node, NetworkProjectile state, Projectile p)
        {
            return node != null && state != null && node.id == state.id
                && ReferenceEquals(node.world, state) && ReferenceEquals(node.projectile, p)
                && ReferenceEquals(state.projectile, p);
        }

        private LeaseDiscoveryIndex GetLeaseDiscovery(ReflectionTransportPeer peer)
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            if (d != null && ReferenceEquals(d.owner, peer) && ReferenceEquals(d.channel, peer.delivery)
                && ReferenceEquals(d.lifetime, projectileReflectionLifetime)) return d;
            if (d != null) ReleaseLeaseChannel(d.owner, d.channel);
            return leaseDiscovery = new LeaseDiscoveryIndex {
                owner = peer, channel = peer.delivery, lifetime = projectileReflectionLifetime,
                epoch = ++leaseDiscoveryEpoch
            };
        }

        partial void ReleaseLeaseChannel(ReflectionTransportPeer peer, ProjectileReflectionMessageDelivery channel)
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            if (d == null || !ReferenceEquals(d.owner, peer) || !ReferenceEquals(d.channel, channel)) return;
            leaseDiscovery = null;
            if (ReferenceEquals(peer.delivery, channel)) peer.leaseQueries.Clear();
            while (d.nodes.Count > 0) d.Detach(d.nodes[d.nodes.Count - 1]);
            d.notices.Clear();
            d.owner = null;
            d.channel = null;
            d.lifetime = null;
            d.count = 0;
        }

        partial void ReleaseLeaseLifetime(object lifetime)
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            if (d != null && ReferenceEquals(d.lifetime, lifetime)) ReleaseLeaseChannel(d.owner, d.channel);
        }

        // The same callback precedes a removal and follows registration. Resolve
        // these IDs only at the stable outer tick, not mid-write to the two maps.
        partial void MarkLeaseTopologyDirty(uint id, Projectile projectile)
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            if (d == null) return;
            if (id == 0) d.topologyDirty = true;
            else if (!d.topologyDirty) d.notices.Add(id);
        }

        private bool LeaseTopologyChanged(LeaseDiscoveryIndex d)
        {
            bool dirty = d.topologyDirty || d.count != projectilesState.remoteProjectiles.Count;
            if (!dirty && d.notices.Count != 0)
            {
                foreach (uint id in d.notices)
                {
                    LeaseNode node;
                    NetworkProjectile state;
                    if (!d.byId.TryGetValue(id, out node)
                        || !projectilesState.remoteProjectiles.TryGetValue(id, out state)
                        || !SameLeaseBinding(node, state, node.projectile)
                        || !ReflectionLeaseObjectCurrent(state, node.projectile)
                        || !state.reflectionLeaseNativeSource.HasValue
                        || node.urgent != state.reflectionLeaseNativeSource.Value)
                    { dirty = true; break; }
                }
            }
            if (d.notices.Count != 0) d.notices.Clear();
            return dirty;
        }

        private static bool LeasePendingMatches(LeaseDiscoveryIndex d, LeaseNode n, PendingReflectionLeaseQuery p)
        {
            return n.epoch == d.epoch && n.epoch == p.epoch && n.birth == p.birth
                && n.id == p.query.ProjectileId && ReferenceEquals(d.channel, p.channel)
                && ReferenceEquals(n.world, p.world) && ReferenceEquals(n.projectile, p.projectile);
        }

        private void DetachLeaseBinding(LeaseDiscoveryIndex d, LeaseNode n, bool retirement)
        {
            PendingReflectionLeaseQuery pending;
            if (d.owner.leaseQueries.TryGetValue(n.id, out pending) && LeasePendingMatches(d, n, pending))
            {
                d.owner.leaseQueries.Remove(n.id);
                if (!retirement) reflectionLeaseExpired++;
            }
            d.Detach(n);
        }

        private static bool LeaseAttemptForOtherObject(NetworkProjectile state)
        {
            return !ReferenceEquals(state.reflectionLeaseProjectile, null)
                && !ReferenceEquals(state.reflectionLeaseProjectile, state.projectile);
        }

        private static void ClearLeaseAttempt(NetworkProjectile state)
        {
            state.reflectionLease = null;
            state.reflectionLeaseChannel = null;
            state.reflectionLeaseProjectile = null;
            state.reflectionLeaseAttemptAt = 0f;
        }

        private static void ClearLeaseBindingFields(NetworkProjectile state, bool retired)
        {
            ClearLeaseAttempt(state);
            state.reflectionLeaseRetired = retired;
            state.reflectionLeaseNativeSource = null;
            state.reflectionLeaseDemandUntil = 0f;
        }

        private void RetireProjectileReflectionLease(Projectile projectile)
        {
            if (ReferenceEquals(projectile, null)) return;
            LeaseDiscoveryIndex d = leaseDiscovery;
            LeaseNode node;
            NetworkProjectile state;
            uint id;
            // The reverse map can be gone already, including for Unity destroyed-null.
            if (d != null && d.byObject.TryGetValue(projectile, out node))
            {
                state = node.world;
                id = node.id;
                DetachLeaseBinding(d, node, true);
            }
            else if (!projectilesState.remoteProjectileIds.TryGetValue(projectile, out id)
                || !projectilesState.remoteProjectiles.TryGetValue(id, out state)) return;
            if (state != null && state.id == id && ReferenceEquals(state.projectile, projectile))
                ClearLeaseBindingFields(state, true);
        }

        // Capture before OnSpawned: its body can retire or even replace a projection.
        // A delayed finalizer must never invalidate the replacement or its snapshot.
        partial void CaptureLeaseBirth(NativeReflectionSpawn spawn)
        {
            if (!IsClient || ReferenceEquals(spawn.projectile, null)) return;
            spawn.remoteReplica = spawningRemoteProjectileReplica > 0;
            LeaseNode node;
            if (leaseDiscovery != null && leaseDiscovery.byObject.TryGetValue(spawn.projectile, out node))
                spawn.leaseNode = node;
            NetworkProjectile state;
            if (projectilesState.remoteProjectileIds.TryGetValue(spawn.projectile, out spawn.leaseId)
                && projectilesState.remoteProjectiles.TryGetValue(spawn.leaseId, out state) && state != null
                && ReferenceEquals(state.projectile, spawn.projectile))
            {
                spawn.leaseWorld = state;
                spawn.previousLease = state.reflectionLease;
            }
        }

        // A completed birth invalidates the exact old binding, not proof of a new
        // registration. A null witness is a quarantine installation, not a birth.
        partial void InvalidateLeaseBirth(Projectile projectile, NativeReflectionSpawn birth)
        {
            if (ReferenceEquals(projectile, null)) return;
            LeaseDiscoveryIndex d = leaseDiscovery;
            LeaseNode node;
            if (d != null && d.byObject.TryGetValue(projectile, out node))
            {
                if (birth != null && !ReferenceEquals(node, birth.leaseNode)) return;
                if (birth == null && SameLeaseBinding(node, node.world, projectile))
                    ClearLeaseBindingFields(node.world, true);
                DetachLeaseBinding(d, node, true);
            }
            if (birth == null || !IsClient) return;
            uint id;
            NetworkProjectile state;
            if (!projectilesState.remoteProjectileIds.TryGetValue(projectile, out id)
                || !projectilesState.remoteProjectiles.TryGetValue(id, out state) || state == null
                || state.id != id || !ReferenceEquals(state.projectile, projectile)) return;
            if (id == birth.leaseId && ReferenceEquals(state, birth.leaseWorld))
            {
                if (state.reflectionLease != null && !ReferenceEquals(state.reflectionLease, birth.previousLease)
                    && ReferenceEquals(state.reflectionLeaseProjectile, projectile))
                {
                    state.reflectionLeaseNativeSource = null;
                    state.reflectionLeaseDemandUntil = 0f;
                }
                // NetworkProjectileReused retires both spawn and despawn before
                // the maps necessarily change. Only a replica birth can rearm
                // that same retired pair; a local OnSpawned is not registration.
                else ClearLeaseBindingFields(state, state.reflectionLeaseRetired && !birth.remoteReplica);
            }
            MarkLeaseTopologyDirty(id, projectile);
        }

        private void NoteProjectileReflectionLeaseDemand(uint id, Projectile projectile)
        {
            NetworkProjectile state;
            if (!projectilesState.remoteProjectiles.TryGetValue(id, out state) || !ReflectionLeaseObjectCurrent(state, projectile)) return;
            // A failed construction can leave its attempt on the pending world.
            // The replacement already set its own urgency (possibly flag 0x40
            // alone). Discard only the old stamp before recording fresh demand.
            if (LeaseAttemptForOtherObject(state)) ClearLeaseAttempt(state);
            float now = Time.unscaledTime;
            state.reflectionLeaseDemandUntil = now + ReflectionLeaseDemandSeconds;
            RefreshLeaseBinding(state, now);
        }

        partial void LeaseReplicaMaterialized(NetworkProjectile state)
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            LeaseNode n;
            if (d != null && (!d.byId.TryGetValue(state.id, out n) || !SameLeaseBinding(n, state, state.projectile)))
                MarkLeaseTopologyDirty(state.id, state.projectile);
        }

        partial void LeaseSnapshotChanged(NetworkProjectile state, ProjectileReflectionMessageDelivery channel)
        {
            RefreshLeaseBinding(state, Time.unscaledTime);
        }

        private void RefreshLeaseBinding(NetworkProjectile state, float now)
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            if (d == null) return;
            LeaseNode n;
            if (d.byId.TryGetValue(state.id, out n) && SameLeaseBinding(n, state, state.projectile))
                ClassifyLeaseNode(d, n, now);
            else if (ReflectionLeaseObjectCurrent(state, state.projectile)) MarkLeaseTopologyDirty(state.id, state.projectile);
        }

        private void SetReflectionLeasePrefetch(bool value)
        {
            // Plain lanes and their dormant retry heap stay in place on a toggle.
            reflectionLeasePrefetch = value;
        }

        private LeaseNode RegisterOrReconcileLeaseNode(LeaseDiscoveryIndex d, NetworkProjectile state)
        {
            if (state == null || !ReflectionLeaseObjectCurrent(state, state.projectile)) return null;
            LeaseNode n;
            if (d.byId.TryGetValue(state.id, out n))
            {
                if (SameLeaseBinding(n, state, state.projectile) && state.reflectionLeaseNativeSource.HasValue)
                {
                    n.urgent = state.reflectionLeaseNativeSource.Value;
                    return n;
                }
                DetachLeaseBinding(d, n, false);
            }
            if (d.byObject.TryGetValue(state.projectile, out n)) DetachLeaseBinding(d, n, false);
            // ResetForPool clears all lease fields. A rematerialization without
            // that reset must not carry an attempt/lease for a different object.
            if (LeaseAttemptForOtherObject(state)) ClearLeaseBindingFields(state, false);
            if (!state.reflectionLeaseNativeSource.HasValue)
            {
                CountLeaseDiscovery(LeaseMetric.Probe);
                state.reflectionLeaseNativeSource = ProjectileReflectionAgunimNative.IsReflectable(state.projectile);
            }
            n = new LeaseNode { id = state.id, world = state, projectile = state.projectile,
                birth = ++d.nextBirth, epoch = d.epoch, slot = d.nodes.Count,
                urgent = state.reflectionLeaseNativeSource.Value };
            d.byId.Add(n.id, n);
            d.byObject.Add(n.projectile, n);
            d.nodes.Add(n);
            d.topologyDirty = true;
            return n;
        }

        private void ClassifyLeaseNode(LeaseDiscoveryIndex d, LeaseNode n, float now)
        {
            if (!SameLeaseBinding(n, n.world, n.projectile) || !ReflectionLeaseObjectCurrent(n.world, n.projectile))
            {
                DetachLeaseBinding(d, n, false);
                return;
            }
            d.Unschedule(n);
            if (n.rank < 0) return; // An immediate admission may precede roster reconciliation.
            NetworkProjectile state = n.world;
            n.demandUntil = state.reflectionLeaseDemandUntil;
            n.attemptAt = state.reflectionLeaseAttemptAt;
            n.demanded = now < n.demandUntil;
            if (n.demanded) d.demand.Add(n);
            ProjectileReflectionLeaseLookup known;
            if (d.owner.leaseQueries.ContainsKey(n.id) || TryGetProjectileReflectionLease(d.owner, state, out known)) return;
            bool retry = ReferenceEquals(state.reflectionLeaseChannel, d.channel);
            if (retry && now >= n.attemptAt && now - n.attemptAt < ProjectileReflectionDeliveryChannel.RetrySeconds)
            {
                (n.urgent || n.demanded ? d.active : d.dormant).Add(n);
                return;
            }
            if (retry && now < n.attemptAt) d.future.Add(n);
            d.Link(n, n.urgent ? LeaseLane.Urgent
                : retry ? (n.demanded ? LeaseLane.DemandRetry : LeaseLane.OrdinaryRetry)
                : (n.demanded ? LeaseLane.DemandFirst : LeaseLane.OrdinaryFirst));
        }

        private void ReconcileLeaseTopology(LeaseDiscoveryIndex d, float now)
        {
            CountLeaseDiscovery(LeaseMetric.Rebuild);
            for (int i = 0; i < d.nodes.Count; i++) d.Unrank(d.nodes[i]);
            d.count = projectilesState.remoteProjectiles.Count;
            if (d.count > d.byRank.Length)
            {
                int capacity = d.byRank.Length;
                while (capacity < d.count) capacity *= 2;
                d.byRank = new LeaseNode[capacity];
                d.masks = new byte[capacity * 2];
                d.previousOrdinary = new int[capacity];
            }
            // Dictionary order includes invalid slots and can reuse arbitrary holes.
            // The old cursor is a numeric rank, not an ID or a registration ordinal.
            int rank = 0, previous = -1;
            CountLeaseDiscovery(LeaseMetric.Roster);
            foreach (NetworkProjectile state in projectilesState.remoteProjectiles.Values)
            {
                CountLeaseDiscovery(LeaseMetric.Entry);
                LeaseNode n = RegisterOrReconcileLeaseNode(d, state);
                d.previousOrdinary[rank] = previous;
                if (n != null)
                {
                    n.rank = rank;
                    d.byRank[rank] = n;
                    if (!n.urgent)
                    {
                        previous = rank;
                        d.SetMask(rank, CurrentOrdinary);
                    }
                    ClassifyLeaseNode(d, n, now);
                }
                rank++;
            }
            for (int i = 0; i < rank && d.previousOrdinary[i] < 0; i++) d.previousOrdinary[i] = previous;
            for (int i = d.nodes.Count - 1; i >= 0; i--)
                if (d.nodes[i].rank < 0) DetachLeaseBinding(d, d.nodes[i], false);
            d.topologyDirty = false;
        }

        private void PromoteLeaseTimers(LeaseDiscoveryIndex d, LeaseHeap heap, float now)
        {
            while (heap.Due(now))
            {
                CountLeaseDiscovery(LeaseMetric.Pop);
                ClassifyLeaseNode(d, heap.items[0], now);
            }
        }

        private enum LeaseCommit { Skipped, Refused, Queued }

        private static bool LeaseWindowFull(ReflectionTransportPeer peer)
        {
            return peer.leaseQueries.Count >= ProjectileReflectionDeliveryChannel.Window
                || peer.nextLeaseQuery >= ulong.MaxValue - 1;
        }

        private LeaseCommit TryCommitLeaseQuery(ReflectionTransportPeer peer, NetworkProjectile state,
            float now, LeaseNode candidate)
        {
            ReflectionTransportPeer current;
            if (!IsClient || state == null || !reflectionTransportPeers.TryGetValue(manualPeer, out current)
                || !ReferenceEquals(current, peer) || !ReflectionTransportPeerCurrent(peer)
                || !peer.ready || peer.delivery == null || peer.delivery.Closed || LeaseWindowFull(peer)
                || !ReflectionLeaseObjectCurrent(state, state.projectile)) return LeaseCommit.Skipped;
            ProjectileReflectionLeaseLookup known;
            if (peer.leaseQueries.ContainsKey(state.id) || TryGetProjectileReflectionLease(peer, state, out known))
                return LeaseCommit.Skipped;
            LeaseDiscoveryIndex d = GetLeaseDiscovery(peer);
            LeaseNode node = candidate ?? RegisterOrReconcileLeaseNode(d, state);
            if (node == null || node.epoch != d.epoch || !SameLeaseBinding(node, state, state.projectile))
                return LeaseCommit.Skipped;
            ProjectileReflectionMessage message = ProjectileReflectionMessageCodec.CreateLeaseQuery(
                state.id, peer.nextLeaseQuery + 1);
            ulong sequence;
            if (!peer.delivery.TryEnqueue(message, out sequence))
            {
                CountLeaseDiscovery(LeaseMetric.Failure);
                return LeaseCommit.Refused;
            }
            peer.nextLeaseQuery++;
            PendingReflectionLeaseQuery pending = new PendingReflectionLeaseQuery {
                world = state, projectile = state.projectile, channel = peer.delivery,
                birth = node.birth, epoch = node.epoch, query = message.Lookup, queuedAt = now
            };
            peer.leaseQueries.Add(state.id, pending);
            state.reflectionLeaseChannel = peer.delivery;
            state.reflectionLeaseProjectile = state.projectile;
            state.reflectionLease = null;
            state.reflectionLeaseAttemptAt = now;
            ClassifyLeaseNode(d, node, now);
            reflectionLeaseQueries++;
            CountLeaseDiscovery(LeaseMetric.Success);
            RecordLeaseAdmission(pending);
            return LeaseCommit.Queued;
        }

        private bool deferTier0LeaseFlush;
        private readonly TierZeroProjectileLeaseFlushCore tier0LeaseFlush = new TierZeroProjectileLeaseFlushCore();

        private sealed class TierZeroProjectileLeaseFlushCore
        {
            private ReflectionTransportPeer pendingTier0LeaseFlush;

            internal bool TryDeferQueuedPeer(ReflectionTransportPeer peer, bool inBirthBatch)
            {
                if (!inBirthBatch) return false;
                pendingTier0LeaseFlush = peer;
                return true;
            }

            internal ReflectionTransportPeer CaptureAfterCommit() { return pendingTier0LeaseFlush; }

            internal void LeaveBirthBatch(bool nested)
            {
                if (!nested) pendingTier0LeaseFlush = null;
            }
        }

        private void TryEnqueueImmediateTier0LeaseQuery(NetworkProjectile state)
        {
            ReflectionTransportPeer peer;
            if (!IsClient || !reflectionTransportPeers.TryGetValue(manualPeer, out peer)
                || TryCommitLeaseQuery(peer, state, Time.unscaledTime, null) != LeaseCommit.Queued) return;
            if (!tier0LeaseFlush.TryDeferQueuedPeer(peer, deferTier0LeaseFlush))
                FlushReflectionTransportBatch(peer.handle, 4); // May retire the peer or reenter.
        }

        private bool LeasePendingCurrent(ReflectionTransportPeer peer, PendingReflectionLeaseQuery pending)
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            LeaseNode n;
            return d != null && ReferenceEquals(d.owner, peer) && ReferenceEquals(d.channel, peer.delivery)
                && ReferenceEquals(d.lifetime, projectileReflectionLifetime)
                && d.byId.TryGetValue(pending.query.ProjectileId, out n) && LeasePendingMatches(d, n, pending)
                && SameLeaseBinding(n, pending.world, pending.projectile)
                && ReferenceEquals(pending.world.reflectionLeaseProjectile, pending.projectile)
                && pending.world.reflectionLeaseNativeSource.HasValue
                && ReflectionLeaseObjectCurrent(pending.world, pending.projectile);
        }

        private void LeasePendingEnded(ReflectionTransportPeer peer, PendingReflectionLeaseQuery pending, float now)
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            LeaseNode n;
            if (d != null && ReferenceEquals(d.owner, peer)
                && d.byId.TryGetValue(pending.query.ProjectileId, out n))
                ClassifyLeaseNode(d, n, now); // Re-evaluate the live binding, never stamp a replacement.
        }

        private void SweepLeasePending(ReflectionTransportPeer peer, float now)
        {
            if (peer.leaseQueries.Count == 0) return;
            reflectionLeaseQueryScratchKeys.Clear();
            foreach (KeyValuePair<uint, PendingReflectionLeaseQuery> pair in peer.leaseQueries)
                reflectionLeaseQueryScratchKeys.Add(pair.Key);
            for (int i = 0; i < reflectionLeaseQueryScratchKeys.Count; i++)
            {
                uint id = reflectionLeaseQueryScratchKeys[i];
                PendingReflectionLeaseQuery pending;
                if (!peer.leaseQueries.TryGetValue(id, out pending)) continue;
                CountLeaseDiscovery(LeaseMetric.Pending);
                if (!LeasePendingCurrent(peer, pending)
                    || now < pending.queuedAt || now - pending.queuedAt >= ReflectionLeaseQueryTimeout)
                {
                    peer.leaseQueries.Remove(id);
                    reflectionLeaseExpired++;
                    LeasePendingEnded(peer, pending, now);
                }
            }
        }

        // False means the old loop would have returned before completing the pass.
        private bool RunLeasePass(LeaseDiscoveryIndex d, int mask, int start, float now, bool urgent)
        {
            if ((d.masks[1] & mask) == 0) return true;
            ReflectionTransportPeer peer = d.owner;
            int queued = 0;
            for (int wrap = 0; wrap < 2; wrap++)
            {
                int from = wrap == 0 ? start : 0;
                int to = wrap == 0 ? d.count : start;
                while (from < to)
                {
                    int rank = d.Find(mask, from, to, false);
                    if (rank < 0) break;
                    from = rank + 1;
                    CountLeaseDiscovery(LeaseMetric.Candidate);
                    LeaseNode n = d.byRank[rank];
                    if (!SameLeaseBinding(n, n.world, n.projectile) || !ReflectionLeaseObjectCurrent(n.world, n.projectile))
                    {
                        DetachLeaseBinding(d, n, false);
                        continue;
                    }
                    if (!urgent) peer.leaseQueryCursor = from % d.count;
                    LeaseCommit result = TryCommitLeaseQuery(peer, n.world, now, n);
                    if (result == LeaseCommit.Refused) return urgent; // Only break this priority.
                    if (result == LeaseCommit.Skipped) ClassifyLeaseNode(d, n, now);
                    else if (LeaseWindowFull(peer) || (!urgent && ++queued == 4)) return false;
                }
            }
            return true;
        }

        private void QueueProjectileReflectionLeaseQueries(ReflectionTransportPeer peer, float now)
        {
            if (!IsClient || !ReflectionTransportPeerCurrent(peer) || !peer.ready || peer.delivery == null
                || peer.delivery.Closed || !IsFinite(now)) return;
            SweepLeasePending(peer, now);
            bool retryDue = ReflectionTransportDue(now, peer.lastLeaseQuery, ReflectionLeaseQueryInterval);
            if (retryDue) peer.lastLeaseQuery = now;

            LeaseDiscoveryIndex d = GetLeaseDiscovery(peer);
            if (LeaseTopologyChanged(d)) ReconcileLeaseTopology(d, now);
            else if (now < d.lastNow)
            {
                for (int i = d.nodes.Count - 1; i >= 0; i--) ClassifyLeaseNode(d, d.nodes[i], now);
            }
            d.lastNow = now;
            if (d.count == 0) { peer.leaseQueryCursor = 0; return; }
            PromoteLeaseTimers(d, d.demand, now);
            PromoteLeaseTimers(d, d.future, now);
            PromoteLeaseTimers(d, d.active, now);
            if (reflectionLeasePrefetch) PromoteLeaseTimers(d, d.dormant, now);
            if (LeaseWindowFull(peer)) return;

            int start = peer.leaseQueryCursor % d.count;
            if (!RunLeasePass(d, LaneBit(LeaseLane.Urgent), start, now, true)) return;
            int mask = LaneBit(LeaseLane.DemandFirst);
            if (reflectionLeasePrefetch) mask |= LaneBit(LeaseLane.OrdinaryFirst);
            if (retryDue)
            {
                mask |= LaneBit(LeaseLane.DemandRetry);
                if (reflectionLeasePrefetch) mask |= LaneBit(LeaseLane.OrdinaryRetry);
            }
            if (!RunLeasePass(d, mask, start, now, false)) return;

            // A full ordinary pass also advanced over disabled/pending/known entries.
            // Only a candidate invalidated during this tick can stale the O(1) table.
            int previous = d.previousOrdinary[start];
            if (d.topologyDirty)
            {
                previous = d.Find(CurrentOrdinary, 0, start, true);
                if (previous < 0) previous = d.Find(CurrentOrdinary, start, d.count, true);
            }
            if (previous >= 0) peer.leaseQueryCursor = (previous + 1) % d.count;
        }

        private ProjectileReflectionMessage ReadHostProjectileReflectionLease(ProjectileReflectionLeaseLookup query,
            ProjectileReflectionDeliveryRoute route)
        {
            if (query == null || query.Status != ProjectileReflectionLeaseStatus.Query || route == null
                || IsClient || !hosting || !sessionStarted || route.Local.Slot != 0
                || route.WireSession != wireSessionId || route.Branch != CurrentBranchId()
                || route.AuthorityIncarnation != EnsureLocalIncarnation() || route.Floor != hostFloorCounter
                || route.Local.ConnectionGeneration != LocalOriginBinding()) return null;
            ProjectileReflectionLeaseStatus status = ProjectileReflectionLeaseStatus.Unavailable;
            ProjectileReflectionLease lease = default(ProjectileReflectionLease);
            ProjectileReflectionParticipant holder = default(ProjectileReflectionParticipant);
            NetworkProjectile world;
            if (projectilesState.hostProjectiles.TryGetValue(query.ProjectileId, out world) && world.projectile != null
                && world.projectile.enabled && world.projectile.specRigidbody != null
                && world.projectile.specRigidbody.enabled && !NativeReflectionQuarantined(world.projectile))
            {
                HostProjectileReflection entry;
                // A lookup never retires a stale native object or captures a new world projectile.
                bool existing = hostProjectileReflections.TryGetValue(world.projectile, out entry);
                if (!existing) entry = EnsureHostProjectileReflection(world.projectile);
                if (HostReflectionCurrent(entry) && entry.id == query.ProjectileId)
                {
                    status = ProjectileReflectionLeaseStatus.Busy;
                    if (entry.authority.Phase == ProjectileReflectionPhase.Stable
                        && entry.endpoint.ExecutionState != TxnState.Executing && entry.endpoint.CanSimulate
                        && entry.pendingCaller == null)
                    {
                        status = ProjectileReflectionLeaseStatus.Available;
                        lease = entry.authority.CurrentLease;
                        holder = entry.authority.Holder;
                    }
                }
            }
            return ProjectileReflectionMessageCodec.CreateLeaseReply(query, status, lease, holder);
        }

        private bool ApplyProjectileReflectionLeaseReply(ReflectionTransportPeer peer,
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
            float now = Time.unscaledTime;
            if (!LeasePendingCurrent(peer, pending) || now < pending.queuedAt
                || now - pending.queuedAt >= ReflectionLeaseQueryTimeout)
            {
                reflectionLeaseRejected++;
                LeasePendingEnded(peer, pending, now);
                return true;
            }
            NetworkProjectile state = pending.world;
            state.reflectionLeaseAttemptAt = now;
            if (reply.Status == ProjectileReflectionLeaseStatus.Available)
            {
                if (!peer.delivery.Route.Contains(reply.Lease) || reply.Lease.ProjectileId != state.id
                    || (state.reflection != null && state.reflection.Lease.SameProjectile(reply.Lease)
                        && (state.reflection.Lease.Version > reply.Lease.Version
                            || (state.reflection.Lease.Version == reply.Lease.Version
                                && !state.reflection.Holder.Equals(reply.Holder)))))
                {
                    reflectionLeaseRejected++;
                    LeasePendingEnded(peer, pending, now);
                    return true;
                }
                state.reflectionLease = reply;
                state.reflectionLeaseChannel = peer.delivery;
                state.reflectionLeaseProjectile = pending.projectile;
            }
            reflectionLeaseReplies++;
            LeasePendingEnded(peer, pending, now);
            return true;
        }

        private bool HandleProjectileReflectionLeaseLookup(ReflectionTransportPeer peer,
            ProjectileReflectionMessage message)
        {
            if (message.Kind == ProjectileReflectionMessageKind.LeaseReply)
                return ApplyProjectileReflectionLeaseReply(peer, message.Lookup);
            if (message.Kind != ProjectileReflectionMessageKind.LeaseQuery || IsClient
                || !ReflectionTransportPeerCurrent(peer) || !peer.ready || peer.delivery == null) return false;
            ProjectileReflectionMessage reply = ReadHostProjectileReflectionLease(message.Lookup, peer.delivery.Route);
            ulong sequence;
            return reply != null && peer.delivery.TryEnqueue(reply, out sequence);
        }
    }
}
