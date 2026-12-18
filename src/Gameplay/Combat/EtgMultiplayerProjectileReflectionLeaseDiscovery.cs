using System;
using System.Collections.Generic;
using UnityEngine;
using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile;
using PendingReflectionLeaseQuery = EtgMultiplayer.EtgMultiplayerPlugin.PendingReflectionLeaseQuery;
using ReflectionTransportPeer = EtgMultiplayer.ReflectionTransportFlow.PeerState;

namespace EtgMultiplayer
{
    // Per-plugin query index. The partial methods are optional counters for offline fixtures.
    internal sealed partial class ReflectionLeaseDiscoveryFlow
    {
        internal const float ReflectionLeaseQueryInterval = 0.05f, ReflectionLeaseQueryTimeout = 2f;
        internal const float ReflectionLeaseDemandSeconds = 2 * ReflectionLeaseQueryTimeout;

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

        internal bool ReflectionLeaseObjectCurrent(EtgMultiplayerPlugin host, NetworkProjectile state, Projectile projectile)
        {
            CountLeaseDiscovery(LeaseMetric.Current);
            return host.ReadLeaseObjectIdentity(state, projectile);
        }

        internal bool TryGetProjectileReflectionLease(EtgMultiplayerPlugin host, ReflectionTransportPeer peer, NetworkProjectile state,
            out ProjectileReflectionLeaseLookup lookup)
        {
            lookup = null;
            if (!host.LeasePeerCurrent(peer) || !peer.ready || peer.delivery == null
                || peer.delivery.Closed || !ReflectionLeaseObjectCurrent(host, state, state == null ? null : state.projectile)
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

        private LeaseDiscoveryIndex GetLeaseDiscovery(EtgMultiplayerPlugin host, ReflectionTransportPeer peer)
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            if (d != null && ReferenceEquals(d.owner, peer) && ReferenceEquals(d.channel, peer.delivery)
                && ReferenceEquals(d.lifetime, host.LeaseDiscoveryLifetime)) return d;
            if (d != null) ReleaseLeaseChannel(d.owner, d.channel);
            return leaseDiscovery = new LeaseDiscoveryIndex {
                owner = peer, channel = peer.delivery, lifetime = host.LeaseDiscoveryLifetime,
                epoch = ++leaseDiscoveryEpoch
            };
        }

        internal void ReleaseLeaseChannel(ReflectionTransportPeer peer, ProjectileReflectionMessageDelivery channel)
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            if (d == null || !ReferenceEquals(d.owner, peer) || !ReferenceEquals(d.channel, channel)) return;
            leaseDiscovery = null;
            if (ReferenceEquals(peer.delivery, channel)) EtgMultiplayerPlugin.LeaseQueriesFor(peer).Clear();
            while (d.nodes.Count > 0) d.Detach(d.nodes[d.nodes.Count - 1]);
            d.notices.Clear();
            d.owner = null;
            d.channel = null;
            d.lifetime = null;
            d.count = 0;
        }

        internal void ReleaseLeaseLifetime(object lifetime)
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            if (d != null && ReferenceEquals(d.lifetime, lifetime)) ReleaseLeaseChannel(d.owner, d.channel);
        }

        // The same callback precedes a removal and follows registration. Resolve
        // these IDs only at the stable outer tick, not mid-write to the two maps.
        internal void MarkLeaseTopologyDirty(uint id, Projectile projectile)
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            if (d == null) return;
            if (id == 0) d.topologyDirty = true;
            else if (!d.topologyDirty) d.notices.Add(id);
        }

        private bool LeaseTopologyChanged(EtgMultiplayerPlugin host, LeaseDiscoveryIndex d)
        {
            bool dirty = d.topologyDirty || d.count != host.LeaseRemoteProjectiles.Count;
            if (!dirty && d.notices.Count != 0)
            {
                foreach (uint id in d.notices)
                {
                    LeaseNode node;
                    NetworkProjectile state;
                    if (!d.byId.TryGetValue(id, out node)
                        || !host.LeaseRemoteProjectiles.TryGetValue(id, out state)
                        || !SameLeaseBinding(node, state, node.projectile)
                        || !ReflectionLeaseObjectCurrent(host, state, node.projectile)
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

        private void DetachLeaseBinding(EtgMultiplayerPlugin host, LeaseDiscoveryIndex d, LeaseNode n, bool retirement)
        {
            PendingReflectionLeaseQuery pending;
            if (EtgMultiplayerPlugin.LeaseQueriesFor(d.owner).TryGetValue(n.id, out pending) && LeasePendingMatches(d, n, pending))
            {
                EtgMultiplayerPlugin.LeaseQueriesFor(d.owner).Remove(n.id);
                if (!retirement) host.reflectionLeaseExpired++;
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

        internal void RetireProjectileReflectionLease(EtgMultiplayerPlugin host, Projectile projectile)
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
                DetachLeaseBinding(host, d, node, true);
            }
            else if (!host.TryGetLeaseProjectileId(projectile, out id)
                || !host.LeaseRemoteProjectiles.TryGetValue(id, out state)) return;
            if (state != null && state.id == id && ReferenceEquals(state.projectile, projectile))
                ClearLeaseBindingFields(state, true);
        }
        internal void CaptureLeaseBirth(EtgMultiplayerPlugin host, Projectile projectile, ref object leaseNode, ref uint leaseId,
            ref NetworkProjectile leaseWorld, ref ProjectileReflectionLeaseLookup previousLease)
        {
            LeaseNode node;
            if (leaseDiscovery != null && leaseDiscovery.byObject.TryGetValue(projectile, out node))
                leaseNode = node;
            NetworkProjectile state;
            if (host.TryGetLeaseProjectileId(projectile, out leaseId)
                && host.LeaseRemoteProjectiles.TryGetValue(leaseId, out state) && state != null
                && ReferenceEquals(state.projectile, projectile))
            {
                leaseWorld = state;
                previousLease = state.reflectionLease;
            }
        }

        internal void InvalidateLeaseBirth(EtgMultiplayerPlugin host, Projectile projectile, bool hasBirth, object capturedNode = null,
            uint leaseId = 0, NetworkProjectile leaseWorld = null,
            ProjectileReflectionLeaseLookup previousLease = null, bool remoteReplica = false)
        {
            if (ReferenceEquals(projectile, null)) return;
            LeaseDiscoveryIndex d = leaseDiscovery;
            LeaseNode node;
            if (d != null && d.byObject.TryGetValue(projectile, out node))
            {
                if (hasBirth && !ReferenceEquals(node, capturedNode)) return;
                if (!hasBirth && SameLeaseBinding(node, node.world, projectile))
                    ClearLeaseBindingFields(node.world, true);
                DetachLeaseBinding(host, d, node, true);
            }
            if (!hasBirth || !host.LeaseDiscoveryClient) return;
            uint id;
            NetworkProjectile state;
            if (!host.TryGetLeaseProjectileId(projectile, out id)
                || !host.LeaseRemoteProjectiles.TryGetValue(id, out state) || state == null
                || state.id != id || !ReferenceEquals(state.projectile, projectile)) return;
            if (id == leaseId && ReferenceEquals(state, leaseWorld))
            {
                if (state.reflectionLease != null && !ReferenceEquals(state.reflectionLease, previousLease)
                    && ReferenceEquals(state.reflectionLeaseProjectile, projectile))
                {
                    state.reflectionLeaseNativeSource = null;
                    state.reflectionLeaseDemandUntil = 0f;
                }
                else ClearLeaseBindingFields(state, state.reflectionLeaseRetired && !remoteReplica);
            }
            MarkLeaseTopologyDirty(id, projectile);
        }

        internal void NoteProjectileReflectionLeaseDemand(EtgMultiplayerPlugin host, uint id, Projectile projectile)
        {
            NetworkProjectile state;
            if (!host.LeaseRemoteProjectiles.TryGetValue(id, out state) || !ReflectionLeaseObjectCurrent(host, state, projectile)) return;
            // A failed construction can leave its attempt on the pending world.
            // The replacement already set its own urgency (possibly flag 0x40
            // alone). Discard only the old stamp before recording fresh demand.
            if (LeaseAttemptForOtherObject(state)) ClearLeaseAttempt(state);
            float now = Time.unscaledTime;
            state.reflectionLeaseDemandUntil = now + ReflectionLeaseDemandSeconds;
            RefreshLeaseBinding(host, state, now);
        }

        internal void LeaseReplicaMaterialized(NetworkProjectile state)
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            LeaseNode n;
            if (d != null && (!d.byId.TryGetValue(state.id, out n) || !SameLeaseBinding(n, state, state.projectile)))
                MarkLeaseTopologyDirty(state.id, state.projectile);
        }

        internal void LeaseSnapshotChanged(EtgMultiplayerPlugin host, NetworkProjectile state, ProjectileReflectionMessageDelivery channel)
        {
            RefreshLeaseBinding(host, state, Time.unscaledTime);
        }

        private void RefreshLeaseBinding(EtgMultiplayerPlugin host, NetworkProjectile state, float now)
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            if (d == null) return;
            LeaseNode n;
            if (d.byId.TryGetValue(state.id, out n) && SameLeaseBinding(n, state, state.projectile))
                ClassifyLeaseNode(host, d, n, now);
            else if (ReflectionLeaseObjectCurrent(host, state, state.projectile)) MarkLeaseTopologyDirty(state.id, state.projectile);
        }

        private LeaseNode RegisterOrReconcileLeaseNode(EtgMultiplayerPlugin host, LeaseDiscoveryIndex d, NetworkProjectile state)
        {
            if (state == null || !ReflectionLeaseObjectCurrent(host, state, state.projectile)) return null;
            LeaseNode n;
            if (d.byId.TryGetValue(state.id, out n))
            {
                if (SameLeaseBinding(n, state, state.projectile) && state.reflectionLeaseNativeSource.HasValue)
                {
                    n.urgent = state.reflectionLeaseNativeSource.Value;
                    return n;
                }
                DetachLeaseBinding(host, d, n, false);
            }
            if (d.byObject.TryGetValue(state.projectile, out n)) DetachLeaseBinding(host, d, n, false);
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

        private void ClassifyLeaseNode(EtgMultiplayerPlugin host, LeaseDiscoveryIndex d, LeaseNode n, float now)
        {
            if (!SameLeaseBinding(n, n.world, n.projectile) || !ReflectionLeaseObjectCurrent(host, n.world, n.projectile))
            {
                DetachLeaseBinding(host, d, n, false);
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
            if (EtgMultiplayerPlugin.LeaseQueriesFor(d.owner).ContainsKey(n.id) || TryGetProjectileReflectionLease(host, d.owner, state, out known)) return;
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

        private void ReconcileLeaseTopology(EtgMultiplayerPlugin host, LeaseDiscoveryIndex d, float now)
        {
            CountLeaseDiscovery(LeaseMetric.Rebuild);
            for (int i = 0; i < d.nodes.Count; i++) d.Unrank(d.nodes[i]);
            d.count = host.LeaseRemoteProjectiles.Count;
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
            foreach (NetworkProjectile state in host.LeaseRemoteProjectiles.Values)
            {
                CountLeaseDiscovery(LeaseMetric.Entry);
                LeaseNode n = RegisterOrReconcileLeaseNode(host, d, state);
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
                    ClassifyLeaseNode(host, d, n, now);
                }
                rank++;
            }
            for (int i = 0; i < rank && d.previousOrdinary[i] < 0; i++) d.previousOrdinary[i] = previous;
            for (int i = d.nodes.Count - 1; i >= 0; i--)
                if (d.nodes[i].rank < 0) DetachLeaseBinding(host, d, d.nodes[i], false);
            d.topologyDirty = false;
        }

        private void PromoteLeaseTimers(EtgMultiplayerPlugin host, LeaseDiscoveryIndex d, LeaseHeap heap, float now)
        {
            while (heap.Due(now))
            {
                CountLeaseDiscovery(LeaseMetric.Pop);
                ClassifyLeaseNode(host, d, heap.items[0], now);
            }
        }

        private enum LeaseCommit { Skipped, Refused, Queued }

        private static bool LeaseWindowFull(ReflectionTransportPeer peer)
        {
            return EtgMultiplayerPlugin.LeaseQueriesFor(peer).Count >= ProjectileReflectionDeliveryChannel.Window
                || peer.nextLeaseQuery >= ulong.MaxValue - 1;
        }

        private LeaseCommit TryCommitLeaseQuery(EtgMultiplayerPlugin host, ReflectionTransportPeer peer, NetworkProjectile state,
            float now, LeaseNode candidate)
        {
            if (!host.LeaseDiscoveryClient || state == null || !host.IsManualLeasePeer(peer) || !host.LeasePeerCurrent(peer)
                || !peer.ready || peer.delivery == null || peer.delivery.Closed || LeaseWindowFull(peer)
                || !ReflectionLeaseObjectCurrent(host, state, state.projectile)) return LeaseCommit.Skipped;
            ProjectileReflectionLeaseLookup known;
            if (EtgMultiplayerPlugin.LeaseQueriesFor(peer).ContainsKey(state.id) || TryGetProjectileReflectionLease(host, peer, state, out known))
                return LeaseCommit.Skipped;
            LeaseDiscoveryIndex d = GetLeaseDiscovery(host, peer);
            LeaseNode node = candidate ?? RegisterOrReconcileLeaseNode(host, d, state);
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
            EtgMultiplayerPlugin.LeaseQueriesFor(peer).Add(state.id, pending);
            state.reflectionLeaseChannel = peer.delivery;
            state.reflectionLeaseProjectile = state.projectile;
            state.reflectionLease = null;
            state.reflectionLeaseAttemptAt = now;
            ClassifyLeaseNode(host, d, node, now);
            host.reflectionLeaseQueries++;
            CountLeaseDiscovery(LeaseMetric.Success);
            RecordLeaseAdmission(pending);
            return LeaseCommit.Queued;
        }

        internal bool QueueImmediate(EtgMultiplayerPlugin host, ReflectionTransportPeer peer, NetworkProjectile state, float now)
        {
            return TryCommitLeaseQuery(host, peer, state, now, null) == LeaseCommit.Queued;
        }

        private bool LeasePendingCurrent(EtgMultiplayerPlugin host, ReflectionTransportPeer peer, PendingReflectionLeaseQuery pending)
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            LeaseNode n;
            return d != null && ReferenceEquals(d.owner, peer) && ReferenceEquals(d.channel, peer.delivery)
                && ReferenceEquals(d.lifetime, host.LeaseDiscoveryLifetime)
                && d.byId.TryGetValue(pending.query.ProjectileId, out n) && LeasePendingMatches(d, n, pending)
                && SameLeaseBinding(n, pending.world, pending.projectile)
                && ReferenceEquals(pending.world.reflectionLeaseProjectile, pending.projectile)
                && pending.world.reflectionLeaseNativeSource.HasValue
                && ReflectionLeaseObjectCurrent(host, pending.world, pending.projectile);
        }

        private void LeasePendingEnded(EtgMultiplayerPlugin host, ReflectionTransportPeer peer, PendingReflectionLeaseQuery pending, float now)
        {
            LeaseDiscoveryIndex d = leaseDiscovery;
            LeaseNode n;
            if (d != null && ReferenceEquals(d.owner, peer)
                && d.byId.TryGetValue(pending.query.ProjectileId, out n))
                ClassifyLeaseNode(host, d, n, now); // Re-evaluate the live binding, never stamp a replacement.
        }

        private void SweepLeasePending(EtgMultiplayerPlugin host, ReflectionTransportPeer peer, float now)
        {
            if (EtgMultiplayerPlugin.LeaseQueriesFor(peer).Count == 0) return;
            reflectionLeaseQueryScratchKeys.Clear();
            foreach (KeyValuePair<uint, PendingReflectionLeaseQuery> pair in EtgMultiplayerPlugin.LeaseQueriesFor(peer))
                reflectionLeaseQueryScratchKeys.Add(pair.Key);
            for (int i = 0; i < reflectionLeaseQueryScratchKeys.Count; i++)
            {
                uint id = reflectionLeaseQueryScratchKeys[i];
                PendingReflectionLeaseQuery pending;
                if (!EtgMultiplayerPlugin.LeaseQueriesFor(peer).TryGetValue(id, out pending)) continue;
                CountLeaseDiscovery(LeaseMetric.Pending);
                if (!LeasePendingCurrent(host, peer, pending)
                    || now < pending.queuedAt || now - pending.queuedAt >= ReflectionLeaseQueryTimeout)
                {
                    EtgMultiplayerPlugin.LeaseQueriesFor(peer).Remove(id);
                    host.reflectionLeaseExpired++;
                    LeasePendingEnded(host, peer, pending, now);
                }
            }
        }

        // False means the old loop would have returned before completing the pass.
        private bool RunLeasePass(EtgMultiplayerPlugin host, LeaseDiscoveryIndex d, int mask, int start, float now, bool urgent)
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
                    if (!SameLeaseBinding(n, n.world, n.projectile) || !ReflectionLeaseObjectCurrent(host, n.world, n.projectile))
                    {
                        DetachLeaseBinding(host, d, n, false);
                        continue;
                    }
                    if (!urgent) peer.leaseQueryCursor = from % d.count;
                    LeaseCommit result = TryCommitLeaseQuery(host, peer, n.world, now, n);
                    if (result == LeaseCommit.Refused) return urgent; // Only break this priority.
                    if (result == LeaseCommit.Skipped) ClassifyLeaseNode(host, d, n, now);
                    else if (LeaseWindowFull(peer) || (!urgent && ++queued == 4)) return false;
                }
            }
            return true;
        }

        internal void QueueProjectileReflectionLeaseQueries(EtgMultiplayerPlugin host, ReflectionTransportPeer peer, float now)
        {
            if (!host.LeaseDiscoveryClient || !host.LeasePeerCurrent(peer) || !peer.ready || peer.delivery == null
                || peer.delivery.Closed || float.IsNaN(now) || float.IsInfinity(now)) return;
            SweepLeasePending(host, peer, now);
            bool retryDue = ReflectionTransportFlow.Due(now, peer.lastLeaseQuery, ReflectionLeaseQueryInterval);
            if (retryDue) peer.lastLeaseQuery = now;

            LeaseDiscoveryIndex d = GetLeaseDiscovery(host, peer);
            if (LeaseTopologyChanged(host, d)) ReconcileLeaseTopology(host, d, now);
            else if (now < d.lastNow)
            {
                for (int i = d.nodes.Count - 1; i >= 0; i--) ClassifyLeaseNode(host, d, d.nodes[i], now);
            }
            d.lastNow = now;
            if (d.count == 0) { peer.leaseQueryCursor = 0; return; }
            PromoteLeaseTimers(host, d, d.demand, now);
            PromoteLeaseTimers(host, d, d.future, now);
            PromoteLeaseTimers(host, d, d.active, now);
            if (host.reflectionLeasePrefetch) PromoteLeaseTimers(host, d, d.dormant, now);
            if (LeaseWindowFull(peer)) return;

            int start = peer.leaseQueryCursor % d.count;
            if (!RunLeasePass(host, d, LaneBit(LeaseLane.Urgent), start, now, true)) return;
            int mask = LaneBit(LeaseLane.DemandFirst);
            if (host.reflectionLeasePrefetch) mask |= LaneBit(LeaseLane.OrdinaryFirst);
            if (retryDue)
            {
                mask |= LaneBit(LeaseLane.DemandRetry);
                if (host.reflectionLeasePrefetch) mask |= LaneBit(LeaseLane.OrdinaryRetry);
            }
            if (!RunLeasePass(host, d, mask, start, now, false)) return;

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

        internal bool ApplyProjectileReflectionLeaseReply(EtgMultiplayerPlugin host, ReflectionTransportPeer peer,
            ProjectileReflectionLeaseLookup reply)
        {
            if (!host.LeaseDiscoveryClient || !host.LeasePeerCurrent(peer) || !peer.ready || peer.delivery == null
                || peer.delivery.Closed || reply == null || reply.Status == ProjectileReflectionLeaseStatus.Query)
                return false;
            PendingReflectionLeaseQuery pending;
            if (!EtgMultiplayerPlugin.LeaseQueriesFor(peer).TryGetValue(reply.ProjectileId, out pending)
                || pending.query.Nonce != reply.Nonce || !ReferenceEquals(pending.channel, peer.delivery))
            { host.reflectionLeaseRejected++; return true; }
            EtgMultiplayerPlugin.LeaseQueriesFor(peer).Remove(reply.ProjectileId);
            float now = Time.unscaledTime;
            if (!LeasePendingCurrent(host, peer, pending) || now < pending.queuedAt
                || now - pending.queuedAt >= ReflectionLeaseQueryTimeout)
            {
                host.reflectionLeaseRejected++;
                LeasePendingEnded(host, peer, pending, now);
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
                    host.reflectionLeaseRejected++;
                    LeasePendingEnded(host, peer, pending, now);
                    return true;
                }
                state.reflectionLease = reply;
                state.reflectionLeaseChannel = peer.delivery;
                state.reflectionLeaseProjectile = pending.projectile;
            }
            host.reflectionLeaseReplies++;
            LeasePendingEnded(host, peer, pending, now);
            return true;
        }

        internal bool HandleProjectileReflectionLeaseLookup(EtgMultiplayerPlugin host, ReflectionTransportPeer peer,
            ProjectileReflectionMessage message)
        {
            if (message.Kind == ProjectileReflectionMessageKind.LeaseReply)
                return ApplyProjectileReflectionLeaseReply(host, peer, message.Lookup);
            if (message.Kind != ProjectileReflectionMessageKind.LeaseQuery || host.LeaseDiscoveryClient
                || !host.LeasePeerCurrent(peer) || !peer.ready || peer.delivery == null) return false;
            ProjectileReflectionMessage reply = host.ReadHostProjectileReflectionLease(message.Lookup, peer.delivery.Route);
            ulong sequence;
            return reply != null && peer.delivery.TryEnqueue(reply, out sequence);
        }
    }
}
