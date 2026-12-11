using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const float ReflectionLeaseQueryInterval = 0.05f, ReflectionLeaseQueryTimeout = 2f;
        private const float ReflectionLeaseDemandSeconds = 2 * ReflectionLeaseQueryTimeout;

        private sealed class PendingReflectionLeaseQuery
        {
            internal NetworkProjectile world;
            internal Projectile projectile;
            internal ProjectileReflectionMessageDelivery channel;
            internal ProjectileReflectionLeaseLookup query;
            internal float queuedAt;
        }

        private long reflectionLeaseQueries, reflectionLeaseReplies, reflectionLeaseRejected, reflectionLeaseExpired;
        private bool reflectionLeasePrefetch = true;

        private bool WantsProjectileReflectionLease(NetworkProjectile state, float now)
        {
            if (reflectionLeasePrefetch || now < state.reflectionLeaseDemandUntil) return true;
            if (!state.reflectionLeaseNativeSource.HasValue)
                state.reflectionLeaseNativeSource = ProjectileReflectionAgunimNative.IsReflectable(state.projectile);
            return state.reflectionLeaseNativeSource.Value;
        }

        private void NoteProjectileReflectionLeaseDemand(uint id, Projectile projectile)
        {
            NetworkProjectile state;
            if (remoteProjectiles.TryGetValue(id, out state) && ReflectionLeaseObjectCurrent(state, projectile))
                state.reflectionLeaseDemandUntil = Time.unscaledTime + ReflectionLeaseDemandSeconds;
        }

        private void TryEnqueueImmediateTier0LeaseQuery(NetworkProjectile state)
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
            if (!peer.delivery.TryEnqueue(message, out sequence)) return;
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
            FlushReflectionTransportBatch(peer.handle, 4);
        }

        private bool ReflectionLeaseObjectCurrent(NetworkProjectile state, Projectile projectile)
        {
            NetworkProjectile current;
            uint id;
            return IsClient && state != null && !state.reflectionLeaseRetired
                && projectile != null && !NativeReflectionQuarantined(projectile)
                && ReferenceEquals(state.projectile, projectile) && !removedProjectileIds.Contains(state.id)
                && remoteProjectiles.TryGetValue(state.id, out current) && ReferenceEquals(current, state)
                && remoteProjectileIds.TryGetValue(projectile, out id) && id == state.id;
        }

        private void RetireProjectileReflectionLease(Projectile projectile)
        {
            uint id;
            NetworkProjectile state;
            if (projectile == null || !remoteProjectileIds.TryGetValue(projectile, out id)
                || !remoteProjectiles.TryGetValue(id, out state)
                || !ReferenceEquals(state.projectile, projectile)) return;
            state.reflectionLeaseRetired = true;
            state.reflectionLease = null;
            state.reflectionLeaseChannel = null;
            state.reflectionLeaseProjectile = null;
            foreach (ReflectionTransportPeer peer in reflectionTransportPeers.Values)
            {
                PendingReflectionLeaseQuery pending;
                if (peer.leaseQueries.TryGetValue(id, out pending)
                    && ReferenceEquals(pending.projectile, projectile)) peer.leaseQueries.Remove(id);
            }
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

        // Reused across ticks: this runs once per frame on the client, and a fresh list here made
        // an idle reflection channel cost one dictionary-sized allocation plus one queue-sized one
        // every frame (the transport tick was already converted for the same reason).
        private readonly List<uint> reflectionLeaseQueryScratchKeys = new List<uint>();
        private readonly List<NetworkProjectile> reflectionLeaseQueryScratchWorlds = new List<NetworkProjectile>();

        private void QueueProjectileReflectionLeaseQueries(ReflectionTransportPeer peer, float now)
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
            List<NetworkProjectile> worlds = reflectionLeaseQueryScratchWorlds;
            worlds.Clear();
            foreach (NetworkProjectile world in remoteProjectiles.Values) worlds.Add(world);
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
                if (!peer.delivery.TryEnqueue(message, out sequence)) break;
                peer.nextLeaseQuery++;
                peer.leaseQueries.Add(state.id, new PendingReflectionLeaseQuery { world = state,
                    projectile = state.projectile, channel = peer.delivery, query = message.Lookup, queuedAt = now });
                state.reflectionLeaseChannel = peer.delivery;
                state.reflectionLeaseProjectile = state.projectile;
                state.reflectionLease = null;
                state.reflectionLeaseAttemptAt = now;
                reflectionLeaseQueries++;
                if (!urgent) queued++;
            }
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
            if (hostProjectiles.TryGetValue(query.ProjectileId, out world) && world.projectile != null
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
