using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // The remote projectile stream already owns identity, motion and terminal facts. This file
    // replays only the prefab's local visual components. It never calls Projectile.Update,
    // DieInAir, ForceDestruction or Exploder.Explode on a replica: those are combat entry points,
    // not visual helpers, and would duplicate damage/spawns/map changes on the client.
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RemoteProjectilePresentation
        {
            internal Projectile projectile;
            internal readonly List<ProjectileSpawnedTrailModifier> spawned = new List<ProjectileSpawnedTrailModifier>();
            internal readonly List<ProjectileTrailRendererController> trailControllers = new List<ProjectileTrailRendererController>();
            // TrailController is the native moving-tail renderer used by prefabs such as
            // Beholster_Homing_Missile (a `Trail` child with tk2dTiledSprite + TrailController).
            // It reads the replica's own rigidbody position and never applies damage.
            internal readonly List<TrailController> tiledTrails = new List<TrailController>();
            // TrailController.Start reparents its Trail child out of this projectile and later
            // destroys it, so a pooled object would go back to the engine mangled. Decided once,
            // at presentation start, and reused by every tick.
            internal bool trailControllerSafe;

            internal void Reset()
            {
                projectile = null;
                spawned.Clear();
                trailControllers.Clear();
                tiledTrails.Clear();
                trailControllerSafe = false;
            }
        }
        private const int RemoteProjectilePresentationPoolCap = 256;
        private readonly Stack<RemoteProjectilePresentation> remoteProjectilePresentationPool =
            new Stack<RemoteProjectilePresentation>();
        private readonly List<Projectile> scratchRemotePresentationClear = new List<Projectile>();
        private readonly Dictionary<Projectile, RemoteProjectilePresentation> remoteProjectilePresentation =
            new Dictionary<Projectile, RemoteProjectilePresentation>();
        private readonly Dictionary<Projectile, uint> remoteProjectilePresentationIds =
            new Dictionary<Projectile, uint>();

        private void StartRemoteProjectilePresentation(Projectile projectile)
        {
            if (!IsClient || projectile == null || remoteProjectilePresentation.ContainsKey(projectile)) return;
            RemoteProjectilePresentation view = remoteProjectilePresentationPool.Count > 0
                ? remoteProjectilePresentationPool.Pop()
                : new RemoteProjectilePresentation();
            view.Reset();
            view.projectile = projectile;
            projectile.GetComponentsInChildren<ProjectileSpawnedTrailModifier>(true, view.spawned);
            projectile.GetComponentsInChildren<ProjectileTrailRendererController>(true, view.trailControllers);
            projectile.GetComponentsInChildren<TrailController>(true, view.tiledTrails);
            remoteProjectilePresentation.Add(projectile, view);
            uint id;
            if (projectilesState.remoteProjectileIds.TryGetValue(projectile, out id)) remoteProjectilePresentationIds[projectile] = id;
            // ProjectileSpawnedTrailModifier.Update is the native visual-only spawn clock:
            // it reads the current transform/rigidbody and calls SpawnVFX. No combat component
            // is re-enabled. The native audio call is fenced separately below for #334.
            for (int i = 0; i < view.spawned.Count; i++)
                if (view.spawned[i] != null) view.spawned[i].enabled = true;
            for (int i = 0; i < view.trailControllers.Count; i++)
                if (view.trailControllers[i] != null) view.trailControllers[i].enabled = true;
            // TrailController.Start reparents its own Trail child out of this projectile into
            // SpawnManager.VFX and later destroys it. A pooled replica would hand that mangled
            // prefab back to the engine, so only unpooled (raw Instantiate) replicas may run it.
            // Every TrailController user here is a subclass prefab, which the create path already
            // instantiates unpooled; the guard keeps that a checked precondition, not an accident.
            view.trailControllerSafe = view.tiledTrails.Count > 0 && projectile.gameObject != null
                && !SpawnManager.IsPooled(projectile.gameObject);
            for (int i = 0; i < view.tiledTrails.Count; i++)
                if (view.tiledTrails[i] != null && view.trailControllerSafe)
                    view.tiledTrails[i].enabled = true;
            if (projectile.ParticleTrail != null) BraveUtility.EnableEmission(projectile.ParticleTrail, true);
            if (projectile.TrailRenderer != null) projectile.TrailRenderer.enabled = true;
            if (projectile.CustomTrailRenderer != null) projectile.CustomTrailRenderer.enabled = true;
        }

        private void TickRemoteProjectilePresentation(Projectile projectile, float delta)
        {
            RemoteProjectilePresentation view;
            if (projectile == null || !remoteProjectilePresentation.TryGetValue(projectile, out view)) return;
            if (!IsClient || !sessionStarted || !object.ReferenceEquals(view.projectile, projectile))
            {
                StopRemoteProjectilePresentation(projectile, false, 0);
                return;
            }
            // Unity invokes the native spawned-trail Update; never simulate a second clock here.
            // `delta` belongs to the authoritative motion tick and is intentionally not reused as
            // another particle clock. Audio, if the prefab names an event, remains #334 scope.
            for (int i = 0; i < view.spawned.Count; i++)
                if (view.spawned[i] != null && !view.spawned[i].enabled) view.spawned[i].enabled = true;
            for (int i = 0; i < view.trailControllers.Count; i++)
                if (view.trailControllers[i] != null && !view.trailControllers[i].enabled)
                    view.trailControllers[i].enabled = true;
            for (int i = 0; i < view.tiledTrails.Count; i++)
                if (view.tiledTrails[i] != null && !view.tiledTrails[i].enabled && view.trailControllerSafe)
                    view.tiledTrails[i].enabled = true;
        }

        private void StopRemoteProjectilePresentation(Projectile projectile, bool terminal, byte effects,
            bool nativeDestruction = false)
        {
            RemoteProjectilePresentation view;
            if (projectile == null || !remoteProjectilePresentation.TryGetValue(projectile, out view)) return;
            // Replay needs the id and terminal geometry before their lifecycle entries retire.
            if (terminal && IsClient) ReplayRemoteProjectileTerminal(projectile, effects);
            remoteProjectilePresentation.Remove(projectile);
            remoteProjectilePresentationIds.Remove(projectile);
            for (int i = 0; i < view.spawned.Count; i++)
                if (view.spawned[i] != null) view.spawned[i].enabled = false;
            for (int i = 0; i < view.trailControllers.Count; i++)
                if (view.trailControllers[i] != null) view.trailControllers[i].enabled = false;
            // Restoring the pool state is the disabled-component tracker's job; switching the
            // tail off here only stops it extending after this replica retires.
            for (int i = 0; i < view.tiledTrails.Count; i++)
                if (view.tiledTrails[i] != null) view.tiledTrails[i].enabled = false;
            if (projectile.ParticleTrail != null) BraveUtility.EnableEmission(projectile.ParticleTrail, false);
            if (projectile.TrailRenderer != null) projectile.TrailRenderer.Clear();
            if (projectile.CustomTrailRenderer != null) projectile.CustomTrailRenderer.Clear();
            if (!nativeDestruction && projectile is ArcProjectile) projectile.OnDespawned();
            view.Reset();
            if (remoteProjectilePresentationPool.Count < RemoteProjectilePresentationPoolCap)
                remoteProjectilePresentationPool.Push(view);
        }

        private void ReplayRemoteProjectileTerminal(Projectile projectile, byte effects)
        {
            if (projectile == null || projectile.specRigidbody == null) return;
            NetworkProjectile state = null;
            uint terminalId;
            if (remoteProjectilePresentationIds.TryGetValue(projectile, out terminalId))
            {
                if (!projectilesState.remoteProjectiles.TryGetValue(terminalId, out state)
                    && !projectilesState.preparedProjectiles.TryGetValue(terminalId, out state)) state = null;
            }
            Vector3 center = projectile.specRigidbody.UnitCenter.ToVector3ZUp();
            if (state != null && state.terminalCollision != null)
            {
                Vector2 normal = new Vector2(state.terminalCollision.normalX, state.terminalCollision.normalY);
                Vector3 impact = state.terminalCollision.Contact.ToVector3ZUp(-1f);
                float rotation = Mathf.Atan2(normal.y, normal.x) * 57.29578f;
                bool death = (effects & 64) != 0;
                if (projectile.hitEffects != null && !projectile.SuppressHitEffects)
                {
                    // AIActor boss shots set suppressHitEffectsIfOffscreen on the host.
                    // The authoritative impact is already known; a different client camera
                    // must not silently discard its one-shot replay. Keep all pool selection,
                    // room-material routing and native spawning intact, then restore the flag.
                    bool suppressOffscreen = projectile.hitEffects.suppressHitEffectsIfOffscreen;
                    projectile.hitEffects.suppressHitEffectsIfOffscreen = false;
                    try
                    {
                    if ((effects & 8) != 0)
                    {
                        if (projectile.hitEffects.alwaysUseMidair) ReplayRemoteProjectileMidair(projectile);
                        else if (normal.y < -0.1f) projectile.hitEffects.HandleTileMapImpactVertical(impact,
                            0.5f, rotation, normal, projectile.specRigidbody.Velocity, death);
                        else if (normal.y > 0.1f) projectile.hitEffects.HandleTileMapImpactVertical(impact,
                            -0.25f, rotation, normal, projectile.specRigidbody.Velocity, death);
                        else projectile.hitEffects.HandleTileMapImpactHorizontal(impact, rotation,
                            normal, projectile.specRigidbody.Velocity, death);
                    }
                    else if ((effects & 16) != 0)
                    {
                        if (projectile.hitEffects.alwaysUseMidair) ReplayRemoteProjectileMidair(projectile);
                        else projectile.hitEffects.HandleEnemyImpact(impact, 0f, null, normal,
                            projectile.specRigidbody.Velocity, death);
                    }
                    else if ((effects & 32) != 0)
                    {
                        if (projectile.hitEffects.alwaysUseMidair) ReplayRemoteProjectileMidair(projectile);
                        else if (Mathf.Abs(normal.x) > Mathf.Abs(normal.y))
                            projectile.hitEffects.HandleTileMapImpactHorizontal(impact, rotation,
                                normal, projectile.specRigidbody.Velocity, death);
                        else projectile.hitEffects.HandleTileMapImpactVertical(impact, 0f, rotation,
                            normal, projectile.specRigidbody.Velocity, death);
                    }
                    }
                    finally { projectile.hitEffects.suppressHitEffectsIfOffscreen = suppressOffscreen; }
                }
            }
            if ((effects & 2) != 0) ReplayRemoteProjectileMidair(projectile, (effects & 128) != 0);
            if ((effects & 4) != 0 && projectile.hitEffects != null && projectile.hitEffects.HasProjectileDeathVFX)
                projectile.hitEffects.HandleProjectileDeathVFX(center, 0f, null, Vector2.zero,
                    projectile.specRigidbody.Velocity);
            if ((effects & 1) == 0 || state == null || state.terminalExplosion == null) return;
            Vector3 explosionPosition = state.terminalExplosion.position.ToVector3ZUp();
            Vector2 sourceNormal = state.terminalExplosion.sourceNormal;
            ExplosiveModifier explosive = projectile.GetComponent<ExplosiveModifier>();
            if (explosive == null || !explosive.doExplosion || explosive.explosionData == null) return;
            ExplosionData source = explosive.explosionData.useDefaultExplosion
                ? GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData : explosive.explosionData;
            // This is deliberately SpawnVFX, not Exploder.Explode. The latter repeats damage,
            // breakables, goop ignition, projectile deletion and screen/mixer side effects.
            if (source.effect != null)
            {
                GameObject visual = SpawnManager.SpawnVFX(source.effect, explosionPosition, source.rotateEffectToNormal
                    ? Quaternion.Euler(0f, 0f, sourceNormal.ToAngle()) : Quaternion.identity);
                if (visual != null)
                {
                    if (source.playDefaultSFX)
                    {
                        GameObject soundSource = new GameObject("EtgmProjectileExplosionSound");
                        Vector3 position = visual.transform.position;
                        soundSource.transform.position = new Vector3(position.x, position.y, position.y);
                        AkSoundEngine.PostEvent("Play_WPN_grenade_blast_01", soundSource);
                        UnityEngine.Object.Destroy(soundSource, 5f);
                    }
                    foreach (ExplosionDebrisLauncher launcher in visual.GetComponentsInChildren<ExplosionDebrisLauncher>())
                        if (sourceNormal == Vector2.zero) launcher.Launch();
                        else launcher.Launch(sourceNormal);
                    Transform scorch = visual.transform.Find("scorch");
                    if (scorch != null) scorch.gameObject.SetLayerRecursively(LayerMask.NameToLayer("BG_Critical"));
                }
            }
        }

        private void ReplayRemoteProjectileMidair(Projectile projectile, bool killedEarly = false)
        {
            if (projectile.hitEffects == null) return;
            if (killedEarly && projectile.hitEffects.overrideEarlyDeathVfx != null)
            {
                SpawnManager.SpawnVFX(projectile.hitEffects.overrideEarlyDeathVfx,
                    projectile.transform.position, Quaternion.identity);
                return;
            }
            if (projectile.hitEffects.suppressMidairDeathVfx) return;
            if (projectile.hitEffects.overrideMidairDeathVFX != null || projectile.hitEffects.alwaysUseMidair)
            {
                GameObject visual = SpawnManager.SpawnVFX(projectile.hitEffects.overrideMidairDeathVFX,
                    projectile.transform.position, projectile.hitEffects.midairInheritsRotation
                        ? projectile.transform.rotation : Quaternion.identity);
                BraveBehaviour behaviour = visual != null ? visual.GetComponent<BraveBehaviour>() : null;
                if (behaviour != null && behaviour.sprite != null)
                {
                    if (projectile.hitEffects.midairInheritsFlip && projectile.sprite != null)
                    {
                        behaviour.sprite.FlipX = projectile.sprite.FlipX;
                        behaviour.sprite.FlipY = projectile.sprite.FlipY;
                    }
                    if (projectile.hitEffects.overrideMidairZHeight != -1)
                        behaviour.sprite.HeightOffGround = projectile.hitEffects.overrideMidairZHeight;
                }
                if (behaviour != null && behaviour.debris != null && !projectile.hitEffects.midairInheritsVelocity)
                    behaviour.debris.Trigger(new Vector3(UnityEngine.Random.value * 2f - 1f,
                        UnityEngine.Random.value * 2f - 1f, 5f), 0.1f);
            }
            else projectile.hitEffects.HandleTileMapImpactVertical(projectile.transform.position,
                0f, 0f, Vector2.zero, projectile.specRigidbody.Velocity, false);
        }

        private void ReplayPreparedRemoteProjectileTerminal(uint id, NetworkProjectile state, byte effects)
        {
            if (state == null || state.projectile == null || effects == 0 || !IsClient) return;
            // A prepared replica never started its native trail lifecycle. Only the terminal
            // resource is owed; the prepared state itself still takes the normal abandon path.
            remoteProjectilePresentationIds[state.projectile] = id;
            ReplayRemoteProjectileTerminal(state.projectile, effects);
            remoteProjectilePresentationIds.Remove(state.projectile);
        }

        private void ClearRemoteProjectilePresentation()
        {
            scratchRemotePresentationClear.Clear();
            foreach (Projectile projectile in remoteProjectilePresentation.Keys)
                scratchRemotePresentationClear.Add(projectile);
            for (int i = 0; i < scratchRemotePresentationClear.Count; i++)
                StopRemoteProjectilePresentation(scratchRemotePresentationClear[i], false, 0);
            scratchRemotePresentationClear.Clear();
            remoteProjectilePresentation.Clear();
            remoteProjectilePresentationIds.Clear();
        }
    }
}
