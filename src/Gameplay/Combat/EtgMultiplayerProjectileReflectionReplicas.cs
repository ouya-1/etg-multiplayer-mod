using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile;

    // Peer cursors and world objects remain instance-owned. The flow neither caches
    // a peer nor hands out an execution permit when it receives a committed snapshot.
    internal static class ProjectileReflectionReplicaFlow
    {
        internal struct Publication
        {
            internal Guid stream;
            internal bool complete;
            internal ulong revision;
            internal Dictionary<uint, ulong> versions;
        }

        internal struct Source
        {
            internal uint id, worldSequence;
            internal ProjectileReflectionLease lease;
            internal ProjectileReflectionParticipant holder;
            internal byte[] encoded;
        }

        internal interface ISource<T>
        {
            bool TryRead(T entry, out Source source);
        }

        internal interface IWorld
        {
            ProjectileReflectionMessageDelivery Delivery { get; }
            bool Accepts(ProjectileReflectionReplicaState snapshot, ProjectileReflectionDeliveryRoute route);
            bool Removed(uint id);
            bool TryFind(uint id, out NetworkProjectile state);
            void Adopt(NetworkProjectile state, ProjectileReflectionReplicaState snapshot, ProjectileReflectionMessageDelivery channel,
                ProjectileReflectionObservation observation, ProjectileReflectionAgunimState agunim);
            bool HasPending(uint id, ulong version);
            bool BoundBody(NetworkProjectile state, Projectile projectile);
            bool NewerSample(uint sequence, uint watermark);
            void Reassert(NetworkProjectile state, Projectile projectile, ProjectileReflectionObservation observation);
            void Materialize(NetworkProjectile state, Projectile projectile, ProjectileReflectionObservation observation,
                ProjectileReflectionAgunimState agunim);
        }

        internal static void Note<T>(Dictionary<uint, T> sources, ref ulong revision, uint id, T entry)
        {
            sources[id] = entry;
            revision++;
        }

        internal static void Retire<T>(Dictionary<uint, T> sources, Publication[] publications, uint id)
        {
            if (!sources.Remove(id)) return;
            for (int i = 0; i < publications.Length; i++)
                if (publications[i].versions != null) publications[i].versions.Remove(id);
        }

        internal static void Publish<T, TReader>(TReader reader, Dictionary<uint, T> sources, Publication[] publications,
            ulong revision, ProjectileReflectionMessageDelivery channel, Dictionary<uint, ulong> published, ref long count)
            where TReader : struct, ISource<T>
        {
            if (channel == null || channel.Closed) return;
            int slot = channel.Route.Remote.Slot;
            Publication cursor = publications[slot];
            if (cursor.complete && cursor.stream == channel.Route.Stream && ReferenceEquals(cursor.versions, published)
                && cursor.revision == revision) return;
            cursor.stream = channel.Route.Stream;
            cursor.versions = published;
            cursor.revision = revision;
            cursor.complete = false;
            publications[slot] = cursor;
            if (channel.OutboxCount >= ProjectileReflectionDeliveryChannel.Window) return;
            int queued = 0;
            foreach (T entry in sources.Values)
            {
                Source source;
                if (!reader.TryRead(entry, out source)) continue;
                ulong previous;
                if (published.TryGetValue(source.id, out previous) && previous >= source.lease.Version) continue;
                if (channel.OutboxCount >= ProjectileReflectionDeliveryChannel.Window) return;
                ProjectileReflectionReplicaState snapshot = ProjectileReflectionReplicaState.Create(
                    source.lease, source.holder, source.worldSequence, source.encoded);
                ulong sequence;
                if (snapshot == null || !channel.TryEnqueue(
                    ProjectileReflectionMessageCodec.CreateSnapshot(snapshot), out sequence)) return;
                published[source.id] = source.lease.Version;
                count++;
                if (++queued == 4) return;
            }
            // Backpressure or the four-item budget must leave the stream dirty.
            publications[slot].complete = true;
        }

        internal static void Drain<T>(T world, Dictionary<uint, ProjectileReflectionReplicaState> pending,
            List<KeyValuePair<uint, ProjectileReflectionReplicaState>> scratch, ref long rejected)
            where T : struct, IWorld
        {
            if (pending.Count == 0) return;
            // Only the outer transport tick drains the per-instance scratch.
            scratch.Clear();
            foreach (KeyValuePair<uint, ProjectileReflectionReplicaState> pair in pending) scratch.Add(pair);
            foreach (KeyValuePair<uint, ProjectileReflectionReplicaState> pair in scratch)
            {
                ProjectileReflectionMessageDelivery channel = world.Delivery;
                if (Apply(world, pair.Value, channel.Route, channel, ref rejected)) pending.Remove(pair.Key);
            }
            scratch.Clear();
        }

        private static bool Advances(ProjectileReflectionReplicaState previous, ProjectileReflectionReplicaState snapshot,
            ref long rejected)
        {
            if (!previous.Lease.SameProjectile(snapshot.Lease) || snapshot.Lease.Version < previous.Lease.Version)
            { rejected++; return false; }
            if (snapshot.Lease.Version == previous.Lease.Version)
            {
                if (!previous.Same(snapshot)) rejected++;
                return false;
            }
            return true;
        }

        internal static bool Retain(Dictionary<uint, ProjectileReflectionReplicaState> pending,
            ProjectileReflectionReplicaState snapshot, ref long rejected)
        {
            uint id = snapshot.Lease.ProjectileId;
            ProjectileReflectionReplicaState previous;
            if (pending.TryGetValue(id, out previous))
            {
                if (!Advances(previous, snapshot, ref rejected)) return true;
            }
            else if (pending.Count >= ProjectileReflectionDeliveryChannel.Window) return false;
            // A committed observation waiting on metadata does not block unrelated lease replies.
            pending[id] = snapshot;
            return true;
        }

        // False requires bounded retention until world metadata arrives, not an application ACK.
        internal static bool Apply<T>(T world, ProjectileReflectionReplicaState snapshot, ProjectileReflectionDeliveryRoute route,
            ProjectileReflectionMessageDelivery channel, ref long rejected) where T : struct, IWorld
        {
            if (!world.Accepts(snapshot, route)) { rejected++; return true; }
            uint id = snapshot.Lease.ProjectileId;
            if (world.Removed(id)) return true;
            NetworkProjectile state;
            if (!world.TryFind(id, out state)) return false;
            if (state.reflection != null && !Advances(state.reflection, snapshot, ref rejected)) return true;
            ProjectileReflectionObservation observation;
            ProjectileReflectionAgunimState agunim;
            if (!snapshot.TryRead(out observation, out agunim)) { rejected++; return true; }
            world.Adopt(state, snapshot, channel, observation, agunim);
            return true;
        }

        internal static bool RefreshHostLease(NetworkProjectile state, ProjectileReflectionReplicaState snapshot)
        {
            return snapshot.Holder.IsValid && snapshot.Holder.Slot == 0
                && snapshot.Holder.Incarnation == snapshot.Lease.AuthorityIncarnation
                && state.projectile != null && !state.reflectionLeaseRetired
                && (state.reflectionLease == null || snapshot.Lease.Version > state.reflectionLease.Lease.Version
                    || (snapshot.Lease.Version == state.reflectionLease.Lease.Version && !state.reflectionPrediction.Active));
        }

        internal static bool SupersedesPrediction<T>(T world, NetworkProjectile state, ProjectileReflectionReplicaState snapshot)
            where T : struct, IWorld
        {
            // A matching pending grant still owns its next delivery ordinal.
            return state.reflectionPrediction.Predicting
                && snapshot.Lease.Version > state.reflectionPrediction.ExpectedLeaseVersion
                && (snapshot.Lease.Version > state.reflectionPrediction.ExpectedLeaseVersion + 1UL
                    || !world.HasPending(state.id, state.reflectionPrediction.ExpectedLeaseVersion));
        }

        internal static void Replay<T>(T world, NetworkProjectile state) where T : struct, IWorld
        {
            Projectile projectile = state.projectile;
            if (state.reflection == null || !world.BoundBody(state, projectile)) return;
            ProjectileReflectionObservation observation = state.reflectionObservation;
            ProjectileReflectionAgunimState agunim = state.reflectionAgunim;
            if (ReferenceEquals(state.reflectionAppliedTo, projectile))
            {
                // The native motion and component block are one-shot. Only the collision
                // flags are reasserted, and only while the adopted sample is authoritative.
                if (!world.NewerSample(state.sequence, state.reflection.WorldSequence))
                    world.Reassert(state, projectile, observation);
                return;
            }
            world.Materialize(state, projectile, observation, agunim);
        }
    }
}
