using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // #82: a Beholster tentacle fires its own Gun, not aiShooter.CurrentGun. Capture
    // that exact native Gun after Gun.ShootSingleProjectile has applied its overrides.
    // The existing 0x30 descriptor identifies ordinary modules; kind=3 additionally
    // identifies a prefab OverrideProjectile. No client-side gun simulation is needed.
    public partial class EtgMultiplayerPlugin
    {
        private sealed class BeholsterProjectileSource
        {
            public AIActor actor;
            public Gun gun;
            public int owner;
            public Action<Projectile> observer;
        }

        private readonly Dictionary<int, BeholsterProjectileSource> beholsterProjectileSources =
            new Dictionary<int, BeholsterProjectileSource>();
        private int beholsterProjectileCaptureLogs;
        private const byte BeholsterOverrideProjectileKind = 3;

        // The prefab, not the runtime Gun clone, is the deterministic template source.
        // BeholsterTentacleController.Start replaces Gun.DefaultModule.projectiles with
        // OverrideProjectile; resolving kind=1 against the global Gun id would therefore
        // recreate DL45 instead of the real football/grenade. The client replica derives
        // from the same native prefab and has not run that Start replacement.
        private List<BeholsterTentacleController> BeholsterProjectileTentacles(AIActor actor)
        {
            if (!IsBeholsterChildActor(actor)) return null;
            BeholsterTentacleController[] found = actor.GetComponentsInChildren<BeholsterTentacleController>(true);
            if (found == null || found.Length != BeholsterChildTentacles) return null;
            List<BeholsterTentacleController> ordered = new List<BeholsterTentacleController>(found);
            ordered.Sort(delegate(BeholsterTentacleController a, BeholsterTentacleController b) {
                if (a == null) return b == null ? 0 : -1;
                if (b == null) return 1;
                return a.GunId.CompareTo(b.GunId);
            });
            for (int i = 0; i < ordered.Count; i++)
                if (ordered[i] == null || ordered[i].GunId < 0 || ordered[i].GunId > ushort.MaxValue
                    || (i > 0 && ordered[i].GunId == ordered[i - 1].GunId)) return null;
            return ordered;
        }

        private Projectile ResolveBeholsterProjectilePrefab(NetworkProjectile state, EnemyState owner)
        {
            if (state == null || state.kind != BeholsterOverrideProjectileKind || state.module != 0) return null;
            AIActor source = owner != null && owner.actor != null ? owner.actor : ResolveEnemyTemplate(state.owner);
            List<BeholsterTentacleController> ordered = BeholsterProjectileTentacles(source);
            if (ordered == null || state.variant >= ordered.Count) return null;
            BeholsterTentacleController tentacle = ordered[state.variant];
            return tentacle.GunId == state.template ? tentacle.OverrideProjectile : null;
        }

        private void AttachBeholsterProjectileSources(AIActor actor)
        {
            if (!sessionStarted || !hosting || IsClient) return;
            int owner;
            if (!TryFindEnemyActor(actor, out owner)) return;
            List<BeholsterTentacleController> tentacles = BeholsterProjectileTentacles(actor);
            if (tentacles == null) return;
            for (int i = 0; i < tentacles.Count; i++)
            {
                Gun gun = tentacles[i] != null ? tentacles[i].Gun : null;
                if (gun == null || !object.ReferenceEquals(gun.CurrentOwner, actor)) return;
            }
            for (int i = 0; i < tentacles.Count; i++)
                AttachBeholsterProjectileSource(actor, owner, tentacles[i], (byte)i);
        }

        private void AttachBeholsterProjectileSource(AIActor actor, int owner,
            BeholsterTentacleController tentacle, byte index)
        {
            Gun gun = tentacle.Gun;
            int key = gun.GetInstanceID();
            BeholsterProjectileSource existing;
            if (beholsterProjectileSources.TryGetValue(key, out existing)
                && object.ReferenceEquals(existing.gun, gun)) return;
            if (existing != null && existing.gun != null && existing.observer != null)
                existing.gun.PostProcessProjectile -= existing.observer;
            BeholsterProjectileSource source = new BeholsterProjectileSource {
                actor = actor, gun = gun, owner = owner
            };
            source.observer = delegate(Projectile shot) { CaptureBeholsterProjectile(tentacle, index, shot); };
            gun.PostProcessProjectile += source.observer;
            beholsterProjectileSources[key] = source;
        }

        private void CaptureBeholsterProjectile(BeholsterTentacleController tentacle, byte index, Projectile shot)
        {
            if (!sessionStarted || !hosting || IsClient || shot == null) return;
            if (shot.GetComponent<BeamController>() != null || localPlayerShots.ContainsKey(shot)
                || hostProjectileIds.ContainsKey(shot) || remoteProjectileIds.ContainsKey(shot)) return;
            Gun gun = tentacle != null ? tentacle.Gun : null;
            BeholsterProjectileSource source;
            if (gun == null || !beholsterProjectileSources.TryGetValue(gun.GetInstanceID(), out source)
                || !object.ReferenceEquals(source.gun, gun)) return;
            // The delegate can run during teardown. Do not register an unowned replica.
            if (source.actor == null || source.actor.CompanionOwner != null
                || !object.ReferenceEquals(gun.CurrentOwner, source.actor)) return;
            if (tentacle.OverrideProjectile != null && ProjectileMatches(tentacle.OverrideProjectile, shot, false))
            {
                RegisterHostProjectile(shot, source.owner, BeholsterOverrideProjectileKind,
                    (ushort)gun.PickupObjectId, 0, index);
                NoteBeholsterProjectileCapture(gun, shot);
                return;
            }
            List<ProjectileModule> modules = gun.Volley != null
                ? gun.Volley.projectiles : new List<ProjectileModule> { gun.DefaultModule };
            for (int m = 0; m < modules.Count && m < 256; m++)
            {
                ProjectileModule module = modules[m];
                if (module == null) continue;
                for (int i = 0; i < module.projectiles.Count && i < 256; i++)
                    if (ProjectileMatches(module.projectiles[i], shot, false))
                    {
                        RegisterHostProjectile(shot, source.owner, 1, (ushort)gun.PickupObjectId, (byte)m, (byte)i);
                        NoteBeholsterProjectileCapture(gun, shot);
                        return;
                    }
                if (module.chargeProjectiles == null) continue;
                for (int i = 0; i < module.chargeProjectiles.Count && i < 256; i++)
                    if (ProjectileMatches(module.chargeProjectiles[i].Projectile, shot, false))
                    {
                        RegisterHostProjectile(shot, source.owner, 2, (ushort)gun.PickupObjectId, (byte)m, (byte)i);
                        NoteBeholsterProjectileCapture(gun, shot);
                        return;
                    }
            }
        }

        private void NoteBeholsterProjectileCapture(Gun gun, Projectile shot)
        {
            if (beholsterProjectileCaptureLogs >= 12) return;
            beholsterProjectileCaptureLogs++;
            uint id;
            hostProjectileIds.TryGetValue(shot, out id);
            LogBoth("BEHOLSTER-PROJECTILE captured id=" + id + " gun=" + gun.PickupObjectId
                + " name=" + shot.name + " logs=" + beholsterProjectileCaptureLogs);
        }

        private void ReleaseBeholsterProjectileSources(int actorInstanceId)
        {
            List<int> stale = null;
            foreach (KeyValuePair<int, BeholsterProjectileSource> entry in beholsterProjectileSources)
            {
                BeholsterProjectileSource source = entry.Value;
                if (source.actor == null || source.actor.GetInstanceID() != actorInstanceId) continue;
                if (source.gun != null && source.observer != null)
                    source.gun.PostProcessProjectile -= source.observer;
                if (stale == null) stale = new List<int>();
                stale.Add(entry.Key);
            }
            if (stale == null) return;
            for (int i = 0; i < stale.Count; i++) beholsterProjectileSources.Remove(stale[i]);
        }

        private void ClearBeholsterProjectileSources()
        {
            foreach (KeyValuePair<int, BeholsterProjectileSource> entry in beholsterProjectileSources)
                if (entry.Value.gun != null && entry.Value.observer != null)
                    entry.Value.gun.PostProcessProjectile -= entry.Value.observer;
            beholsterProjectileSources.Clear();
            beholsterProjectileCaptureLogs = 0;
        }
    }
}
