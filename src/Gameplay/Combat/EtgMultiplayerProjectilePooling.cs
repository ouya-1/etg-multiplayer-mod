using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // Issue #25 / g178 + g179: the client replica path used to hand a *new* native object
    // to every network id and to `Destroy` the object when the id retired.  The fourth
    // argument of `SpawnManager.SpawnProjectile` is `ignoresPools`
    // (decompiled/SpawnManager.cs:233), so passing `true` asked the engine for a raw
    // `Instantiate` on every bullet - which is exactly the per-bullet allocation the
    // dense-barrage frame budget cannot absorb.
    //
    // This file routes the ordinary replica through the pool the game already owns
    // (SpawnManager's own `PathologicalGames.PoolManager` pool, the same boundary
    // `Projectile.DestroyMode.Destroy` uses at decompiled/Projectile.cs:1492) instead of
    // writing a second object pool:
    //
    //   * Normal borrow: `SpawnManager.SpawnProjectile(prefab, pos, rot, false)`.
    //   * Normal retire: `SpawnManager.Despawn` (which broadcasts `OnDespawned`, so the
    //     native `Projectile.OnDespawned` -> `Cleanup` runs and the object is deactivated
    //     and parked), falling back to `Destroy` only when the engine refuses.
    //   * New network id on a re-issued object: the previous id's mapping and reflection
    //     projection are retired before the native consumer sees the object, and the
    //     component state this mod switched off is put back, so the new shot keeps its
    //     damage, collision and native initialization.
    //
    // g179 correction: this file no longer carries a speculative "was this a reuse?"
    // counter or log.  `parent == pool.group` does not prove a reuse, and dropping the id
    // record on return made it unable to name the previous id either, so both were
    // removed.  Real reuse is proved from the coordinator's existing
    // projectile-motion.tsv (objectId + network id); no observer is built here and no
    // allocation sampling is added.

    public partial class EtgMultiplayerPlugin
    {
        // The exact components this mod disabled on each live replica.  Tracking exists
        // only while a replica is live: the retire path restores the list and drops the
        // entry, so nothing is retained across a pool return and a re-borrowed object
        // re-collects its own list.  Kept here because the engine's Projectile cannot
        // gain a field.
        private readonly Dictionary<Projectile, List<MonoBehaviour>> pooledDisabledComponents =
            new Dictionary<Projectile, List<MonoBehaviour>>();

        private struct PooledCollisionIgnoreEntry
        {
            public PixelCollider singleCollider;
            public int singleDelta;
            public List<KeyValuePair<PixelCollider, int>> extraDeltas;
        }

        private readonly Dictionary<Projectile, PooledCollisionIgnoreEntry> pooledCollisionIgnoreDeltas =
            new Dictionary<Projectile, PooledCollisionIgnoreEntry>();

        private struct PooledVisualBaseline
        {
            public CoreDamageTypes damageTypes;
            public float additionalScaleMultiplier;
            public bool hasSprite;
            public Vector3 spriteScale;
            public bool flipX;
            public bool flipY;
        }

        private readonly Dictionary<Projectile, PooledVisualBaseline> pooledVisualBaselines =
            new Dictionary<Projectile, PooledVisualBaseline>();

        internal void CapturePooledVisualBaseline(Projectile projectile)
        {
            if (projectile == null || pooledVisualBaselines.ContainsKey(projectile)) return;
            PooledVisualBaseline baseline = new PooledVisualBaseline();
            baseline.damageTypes = projectile.damageTypes;
            baseline.additionalScaleMultiplier = projectile.AdditionalScaleMultiplier;
            if (projectile.sprite != null)
            {
                baseline.hasSprite = true;
                baseline.spriteScale = projectile.sprite.scale;
                baseline.flipX = projectile.sprite.FlipX;
                baseline.flipY = projectile.sprite.FlipY;
            }
            pooledVisualBaselines[projectile] = baseline;
        }

        internal void RestorePooledVisualBaseline(Projectile projectile)
        {
            if (projectile == null) return;
            projectile.IsReflectedBySword = false;
            projectile.LastReflectedSlashId = 0;
            PooledVisualBaseline baseline;
            if (!pooledVisualBaselines.TryGetValue(projectile, out baseline)) return;
            projectile.damageTypes = baseline.damageTypes;
            projectile.AdditionalScaleMultiplier = baseline.additionalScaleMultiplier;
            if (baseline.hasSprite && projectile.sprite != null)
            {
                projectile.sprite.scale = baseline.spriteScale;
                projectile.sprite.FlipX = baseline.flipX;
                projectile.sprite.FlipY = baseline.flipY;
            }
            pooledVisualBaselines.Remove(projectile);
        }

        // Record only the ignore bits this replica actually adds on each PixelCollider so
        // pool return can clear our delta without wiping bits the prefab shipped with.
        internal void AddTrackedCollisionLayerIgnoreOverride(Projectile projectile, int mask)
        {
            if (projectile == null || mask == 0) return;
            SpeculativeRigidbody body = projectile.specRigidbody;
            if (body == null) return;
            List<PixelCollider> colliders = body.PixelColliders;
            if (colliders == null || colliders.Count == 0) return;
            PooledCollisionIgnoreEntry entry;
            pooledCollisionIgnoreDeltas.TryGetValue(projectile, out entry);
            bool modified = false;
            for (int i = 0; i < colliders.Count; i++)
            {
                PixelCollider collider = colliders[i];
                if (collider == null) continue;
                int before = collider.CollisionLayerIgnoreOverride;
                int added = mask & ~before;
                if (added == 0) continue;
                collider.CollisionLayerIgnoreOverride = before | added;
                modified = true;
                if (entry.singleCollider == null || ReferenceEquals(entry.singleCollider, collider))
                {
                    entry.singleCollider = collider;
                    entry.singleDelta |= added;
                }
                else
                {
                    if (entry.extraDeltas == null)
                        entry.extraDeltas = new List<KeyValuePair<PixelCollider, int>>();
                    bool found = false;
                    for (int j = 0; j < entry.extraDeltas.Count; j++)
                    {
                        if (ReferenceEquals(entry.extraDeltas[j].Key, collider))
                        {
                            entry.extraDeltas[j] = new KeyValuePair<PixelCollider, int>(
                                collider, entry.extraDeltas[j].Value | added);
                            found = true;
                            break;
                        }
                    }
                    if (!found)
                        entry.extraDeltas.Add(new KeyValuePair<PixelCollider, int>(collider, added));
                }
            }
            if (modified) pooledCollisionIgnoreDeltas[projectile] = entry;
        }

        internal void RestorePooledCollisionIgnoreDeltas(Projectile projectile)
        {
            if (projectile == null) return;
            PooledCollisionIgnoreEntry entry;
            if (!pooledCollisionIgnoreDeltas.TryGetValue(projectile, out entry)) return;
            if (entry.singleCollider != null && entry.singleDelta != 0)
                entry.singleCollider.CollisionLayerIgnoreOverride &= ~entry.singleDelta;
            if (entry.extraDeltas != null)
            {
                for (int i = 0; i < entry.extraDeltas.Count; i++)
                {
                    PixelCollider collider = entry.extraDeltas[i].Key;
                    int delta = entry.extraDeltas[i].Value;
                    if (collider != null && delta != 0)
                        collider.CollisionLayerIgnoreOverride &= ~delta;
                }
                entry.extraDeltas.Clear();
            }
            pooledCollisionIgnoreDeltas.Remove(projectile);
        }

        // Collect the components this replica disables.  The caller fills the returned list
        // while switching components off, so the restore side can put back exactly those
        // and leave a component the prefab ships disabled alone.
        internal List<MonoBehaviour> BeginDisabledComponentTracking(Projectile projectile)
        {
            if (projectile == null) return null;
            List<MonoBehaviour> disabled;
            if (!pooledDisabledComponents.TryGetValue(projectile, out disabled))
            {
                disabled = new List<MonoBehaviour>();
                pooledDisabledComponents[projectile] = disabled;
            }
            disabled.Clear();
            return disabled;
        }

        // Retire the identity the previous network id put on this object before the new
        // shot owns it: the mapping, and the reflection projection.  The mapping removal
        // is what makes the reuse correct: without it the new id would resolve to the old
        // state.  (This reads the authoritative live map, so it needs no side record of
        // "which id was this object's last one".)
        internal void ForgetReusedProjectileIdentity(Projectile projectile, uint newId)
        {
            if (projectile == null) return;
            StopRemoteProjectilePresentation(projectile, false, 0);
            uint previous;
            if (projectilesState.remoteProjectileIds.TryGetValue(projectile, out previous) && previous != newId)
            {
                RetireClientReflectionExecution(projectile);
                projectilesState.remoteProjectileIds.Remove(projectile);
                NetworkProjectile stale;
                if (projectilesState.remoteProjectiles.TryGetValue(previous, out stale)
                    && ReferenceEquals(stale.projectile, projectile))
                {
                    // The object is being re-issued, not deleted: drop the live entry
                    // without tombstoning the id, and retire its trail/reflection
                    // identity the same way an explicit removal would.
                    RetireMineFlayerTrail(previous);
                    ForgetMeduziProjectileVisual(previous);
                    RememberClientReflectionProjection(projectile, previous);
                    projectilesState.remoteProjectiles.Remove(previous);
                }
            }
        }

        // Put back only the components this mod disabled on this replica.  A component the
        // prefab ships disabled was never listed, so it stays disabled: the object is
        // parked with every prefab-shipped state untouched and only the mod's own change
        // undone.
        internal void RestoreReusedComponentState(Projectile projectile)
        {
            RetireClientReflectionExecution(projectile);
            if (projectile == null) return;
            // Visual-only replicas switched the native movement and the physics body off; the
            // object goes back to the engine pool, so every part of that has to be undone before
            // the game can borrow it for one of its own bullets.
            if (visualOnlyReplicas)
            {
                projectile.enabled = true;
                if (projectile.specRigidbody != null) projectile.specRigidbody.enabled = true;
                projectilesState.scratchProjectileRigidbodies.Clear();
                projectile.GetComponentsInChildren<Rigidbody2D>(true, projectilesState.scratchProjectileRigidbodies);
                for (int i = 0; i < projectilesState.scratchProjectileRigidbodies.Count; i++)
                    if (projectilesState.scratchProjectileRigidbodies[i] != null) projectilesState.scratchProjectileRigidbodies[i].simulated = true;
                projectilesState.scratchProjectileRigidbodies.Clear();
            }
            List<MonoBehaviour> disabled;
            if (pooledDisabledComponents.TryGetValue(projectile, out disabled))
            {
                for (int i = 0; i < disabled.Count; i++)
                    if (disabled[i] != null) disabled[i].enabled = true;
                disabled.Clear();
                pooledDisabledComponents.Remove(projectile);
            }
            RestorePooledCollisionIgnoreDeltas(projectile);
            RestorePooledVisualBaseline(projectile);
        }

        // Hand the retired object back to the engine pool instead of destroying it.
        // Returns true when a pool took it (the object survives, deactivated and parked)
        // and false when the engine refused, in which case the caller destroys it exactly
        // as before - an unpooled resource keeps its real teardown.
        internal bool TryReturnProjectileToPool(Projectile projectile)
        {
            if (projectile == null) return false;
            try
            {
                if (SpawnManager.Despawn(projectile.gameObject)) return true;
            }
            catch (Exception) { }
            return false;
        }

        // Drop the component tracking for an object that is leaving this mod's ownership
        // entirely (destroyed, half-created, or swept at a clear face).
        internal void ForgetPooledProjectileState(Projectile projectile)
        {
            RetireClientReflectionExecution(projectile);
            if (projectile == null) return;
            pooledDisabledComponents.Remove(projectile);
            pooledCollisionIgnoreDeltas.Remove(projectile);
            pooledVisualBaselines.Remove(projectile);
        }

        internal void ClearPooledProjectileState()
        {
            foreach (ClientReflectionPending pending in clientReflectionPending)
                if (pending.endpoint != null) pending.endpoint.Close();
            clientReflectionPending.Clear();
            pooledDisabledComponents.Clear();
            pooledCollisionIgnoreDeltas.Clear();
            pooledVisualBaselines.Clear();
        }
    }
}
