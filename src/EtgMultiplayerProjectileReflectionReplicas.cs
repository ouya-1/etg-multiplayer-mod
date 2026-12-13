using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private long reflectionSnapshotsPublished, reflectionSnapshotsApplied, reflectionSnapshotsRejected;
        private long reflectionReplicaComponentsRestored, reflectionReplicaComponentsRejected;
        private long reflectionReplicaMotionRestored, reflectionReplicaMotionSkipped;
        // How often the adopted collision bits had to be put back after the world
        // layer rewrote the object from its own sample.
        private long reflectionReplicaAuthorityReasserted;

        private void PublishProjectileReflectionSnapshots(ProjectileReflectionMessageDelivery channel,
            Dictionary<uint, ulong> published)
        {
            if (!hosting || IsClient || channel == null || channel.Closed) return;
            foreach (uint id in new List<uint>(published.Keys))
                if (!hostProjectiles.ContainsKey(id)) published.Remove(id);
            int queued = 0;
            foreach (HostProjectileReflection entry in hostProjectileReflections.Values)
            {
                if (!HostReflectionCurrent(entry) || entry.pendingCaller != null
                    || entry.authority.Phase != ProjectileReflectionPhase.Stable
                    || entry.endpoint.ExecutionState != TxnState.Executed || !entry.endpoint.CanSimulate
                    || entry.applied == null || entry.applied.encoded == null) continue;
                ProjectileReflectionLease lease = entry.authority.CurrentLease;
                ulong previous;
                if (published.TryGetValue(entry.id, out previous) && previous >= lease.Version) continue;
                ProjectileReflectionReplicaState snapshot = ProjectileReflectionReplicaState.Create(
                    lease, entry.authority.Holder, entry.appliedWorldSequence, entry.applied.encoded);
                ulong sequence;
                if (snapshot == null || !channel.TryEnqueue(
                    ProjectileReflectionMessageCodec.CreateSnapshot(snapshot), out sequence)) break;
                published[entry.id] = lease.Version;
                reflectionSnapshotsPublished++;
                if (++queued == 4) break;
            }
        }

        private void ApplyPendingProjectileReflectionSnapshots(ReflectionTransportPeer peer)
        {
            if (peer == null || peer.pendingReflections.Count == 0) return;
            foreach (KeyValuePair<uint, ProjectileReflectionReplicaState> pair in
                new List<KeyValuePair<uint, ProjectileReflectionReplicaState>>(peer.pendingReflections))
                if (ApplyProjectileReflectionSnapshot(pair.Value, peer.delivery.Route, peer.delivery))
                    peer.pendingReflections.Remove(pair.Key);
        }

        private bool HandleProjectileReflectionSnapshot(ReflectionTransportPeer peer,
            ProjectileReflectionReplicaState snapshot)
        {
            if (ApplyProjectileReflectionSnapshot(snapshot, peer.delivery.Route, peer.delivery)) return true;
            uint id = snapshot.Lease.ProjectileId;
            ProjectileReflectionReplicaState previous;
            if (peer.pendingReflections.TryGetValue(id, out previous))
            {
                if (!previous.Lease.SameProjectile(snapshot.Lease) || snapshot.Lease.Version < previous.Lease.Version)
                { reflectionSnapshotsRejected++; return true; }
                if (snapshot.Lease.Version == previous.Lease.Version)
                {
                    if (!previous.Same(snapshot)) reflectionSnapshotsRejected++;
                    return true;
                }
            }
            else if (peer.pendingReflections.Count >= ProjectileReflectionDeliveryChannel.Window) return false;
            // Committed observations may wait for world metadata without blocking unrelated lease replies.
            peer.pendingReflections[id] = snapshot;
            return true;
        }

        partial void LeaseSnapshotChanged(NetworkProjectile state, ProjectileReflectionMessageDelivery channel);
        partial void LeaseReplicaMaterialized(NetworkProjectile state);

        // False requires bounded retention until its world metadata arrives, not an application ACK.
        private bool ApplyProjectileReflectionSnapshot(ProjectileReflectionReplicaState snapshot,
            ProjectileReflectionDeliveryRoute route, ProjectileReflectionMessageDelivery channel = null)
        {
            if (!IsClient || hosting || !sessionStarted || snapshot == null || route == null || !route.IsValid
                || route.WireSession != wireSessionId || route.Floor != myFloor
                || route.Local.Slot != mySlot || route.Local.ConnectionGeneration != LocalOriginBinding()
                || route.Remote.Slot != 0 || route.Remote.Incarnation != route.AuthorityIncarnation
                || !route.Contains(snapshot.Lease))
            { reflectionSnapshotsRejected++; return true; }
            uint id = snapshot.Lease.ProjectileId;
            if (removedProjectileIds.Contains(id)) return true;
            NetworkProjectile state;
            if (!remoteProjectiles.TryGetValue(id, out state) && !pendingProjectiles.TryGetValue(id, out state))
                return false;
            ProjectileReflectionReplicaState previous = state.reflection;
            if (previous != null)
            {
                if (!previous.Lease.SameProjectile(snapshot.Lease) || snapshot.Lease.Version < previous.Lease.Version)
                { reflectionSnapshotsRejected++; return true; }
                if (snapshot.Lease.Version == previous.Lease.Version)
                {
                    if (!previous.Same(snapshot)) reflectionSnapshotsRejected++;
                    return true;
                }
            }
            ProjectileReflectionObservation observation;
            ProjectileReflectionAgunimState agunim;
            if (!snapshot.TryRead(out observation, out agunim))
            { reflectionSnapshotsRejected++; return true; }
            state.reflection = snapshot;
            state.reflectionObservation = observation;
            state.reflectionAgunim = agunim;
            state.reflectionAppliedTo = null;
            state.reflectionComponentsRestored = false;
            state.reflectionMotionRestored = false;
            // #13: Refresh client reflectionLease directly from host-owned Snapshot so rounds 2..N
            // never fall back into Unavailable and incur a 1-RTT LeaseQuery blind window.
            if (snapshot.Holder.IsValid && snapshot.Holder.Slot == 0
                && snapshot.Holder.Incarnation == snapshot.Lease.AuthorityIncarnation
                && state.projectile != null && !state.reflectionLeaseRetired)
            {
                bool canRefreshLease = state.reflectionLease == null
                    || snapshot.Lease.Version > state.reflectionLease.Lease.Version
                    || (snapshot.Lease.Version == state.reflectionLease.Lease.Version && !state.reflectionPrediction.Active);
                if (canRefreshLease)
                {
                    state.reflectionLease = new ProjectileReflectionLeaseLookup(
                        snapshot.Lease.ProjectileId, 0UL, ProjectileReflectionLeaseStatus.Available,
                        snapshot.Lease, snapshot.Holder);
                    if (channel != null) state.reflectionLeaseChannel = channel;
                    state.reflectionLeaseProjectile = state.projectile;
                    state.reflectionLeaseAttemptAt = Time.unscaledTime;
                }
            }
            // Even a non-host snapshot may supersede a previously usable lease.
            LeaseSnapshotChanged(state, channel);
            // #13: Only abort optimistic prediction if host lease advanced past it and is NOT our own in-flight grant.
            if (state.reflectionPrediction.Active
                && snapshot.Lease.Version > state.reflectionPrediction.ExpectedLeaseVersion
                && (snapshot.Lease.Version > state.reflectionPrediction.ExpectedLeaseVersion + 1UL
                    || !HasPendingClientReflectionFor(state.id, state.reflectionPrediction.ExpectedLeaseVersion)))
            {
                AbortClientReflectionPrediction(state, "snapshot-superseded");
                TriggerClientReflectionRejectGrace();
            }
            if (!IsProjectileSampleNewer(state.sequence, snapshot.WorldSequence))
            {
                state.position = new Vector3(observation.X, observation.Y, observation.Z);
                state.velocity = new Vector2(observation.VelocityX, observation.VelocityY);
                state.damage = observation.Damage;
                state.damageTypes = (CoreDamageTypes)observation.DamageTypes;
                state.angle = observation.Angle;
                state.scale = new Vector2(observation.ScaleX, observation.ScaleY);
                if (observation.SpriteId >= 0)
                    state.spriteId = (ushort)Mathf.Clamp(observation.SpriteId, 0, ushort.MaxValue);
                state.flags = (byte)((state.flags & (12 | 0x30 | 0x40)) | (observation.Black ? 1 : 0)
                    | (observation.PlayerCollision ? 2 : 0));
                // The existing per-projectile 0x30 sequence gate rejects pre-reflection packets.
                state.sequence = snapshot.WorldSequence;
                state.lastPacket = Time.unscaledTime;
                state.motion = new ProjectileMotionHistory();
                state.motion.Add(state.position.x, state.position.y, state.position.z, state.lastPacket, state.sequence);
            }
            reflectionSnapshotsApplied++;
            ApplyProjectileVisual(state);
            return true;
        }

        private bool ReflectionReplicaCurrent(NetworkProjectile state, Projectile projectile)
        {
            uint id;
            NetworkProjectile current;
            return IsClient && !hosting && projectile != null && ReferenceEquals(state.projectile, projectile)
                && remoteProjectileIds.TryGetValue(projectile, out id) && id == state.id
                && remoteProjectiles.TryGetValue(id, out current) && ReferenceEquals(current, state)
                && !NativeReflectionQuarantined(projectile);
        }

        private void ApplyProjectileReflectionComponents(NetworkProjectile state)
        {
            Projectile projectile = state.projectile;
            if (state.reflection == null
                || !ReflectionReplicaCurrent(state, projectile) || projectile.specRigidbody == null) return;
            ProjectileReflectionObservation observation = state.reflectionObservation;
            ProjectileReflectionAgunimState agunim = state.reflectionAgunim;
            // The motion and the component block belong to the lease and are
            // restored exactly once, but the world layer keeps rewriting this
            // object from its own sample on every tick -- collision bits above
            // all. An adopted reflection is the authoritative state until a newer
            // world sample arrives, so the flags are re-asserted here on every
            // pass. Restoring them only once let the very next world sample put
            // the object back to its pre-reflection collision bits, and the two
            // ends stopped agreeing on the state they had already closed a
            // handoff around.
            if (ReferenceEquals(state.reflectionAppliedTo, projectile))
            {
                if (!IsProjectileSampleNewer(state.sequence, state.reflection.WorldSequence))
                {
                    projectile.collidesWithPlayer = observation.PlayerCollision;
                    projectile.collidesWithEnemies = observation.EnemyCollision;
                    projectile.collidesWithProjectiles = observation.ProjectileCollision;
                    SetProjectileBlackBullet(projectile, observation.Black);
                    reflectionReplicaAuthorityReasserted++;
                }
                return;
            }
            LeaseReplicaMaterialized(state);
            SpeculativeRigidbody body = projectile.specRigidbody;
            bool projectileEnabled = projectile.enabled, bodyEnabled = body.enabled;
            state.reflectionAppliedTo = projectile;
            state.reflectionMotionRestored = false;
            try
            {
                projectile.enabled = false;
                body.enabled = false;
                // Recheck at materialization: newer world samples may have arrived while the prefab was unavailable.
                if (!IsProjectileSampleNewer(state.sequence, state.reflection.WorldSequence))
                {
                    projectile.Direction = new Vector2(observation.DirectionX, observation.DirectionY);
                    projectile.Speed = observation.Speed;
                    projectile.LastVelocity = new Vector2(observation.LastVelocityX, observation.LastVelocityY);
                    projectile.AdditionalScaleMultiplier = observation.AdditionalScale;
                    body.Velocity = new Vector2(observation.VelocityX, observation.VelocityY);
                    projectile.collidesWithPlayer = observation.PlayerCollision;
                    projectile.collidesWithEnemies = observation.EnemyCollision;
                    projectile.collidesWithProjectiles = observation.ProjectileCollision;
                    SetProjectileBlackBullet(projectile, observation.Black);
                    state.reflectionMotionRestored = true;
                    reflectionReplicaMotionRestored++;
                }
                else reflectionReplicaMotionSkipped++;
                state.reflectionComponentsRestored = ProjectileReflectionAgunimNative.TryRestoreStopped(projectile, agunim);
                if (state.reflectionComponentsRestored) reflectionReplicaComponentsRestored++;
                else
                {
                    reflectionReplicaComponentsRejected++;
                    LogBoth("Reflection replica component state rejected for world projectile " + state.id + ".");
                }
            }
            finally
            {
                // Replica Update remains gated by remoteProjectileIds; this is not a handoff.
                if (ReflectionReplicaCurrent(state, projectile) && ReferenceEquals(projectile.specRigidbody, body))
                {
                    projectile.enabled = projectileEnabled;
                    body.enabled = bodyEnabled;
                }
            }
        }
    }
}
