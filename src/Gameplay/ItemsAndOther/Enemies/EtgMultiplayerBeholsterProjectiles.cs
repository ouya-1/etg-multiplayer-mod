using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // One plugin instance supplies the ID map and the native-shot callback. Private
    // packet/actor records and authority decisions never cross this boundary.
    internal interface IBeholsterProjectilePort
    {
        ushort WireGun(int localId);
        ushort LocalGun(ushort wireId);
        void Capture(BeholsterTentacleController tentacle, byte index, Projectile shot);
    }

    // #82: a Beholster tentacle fires its own Gun, not aiShooter.CurrentGun. Capture
    // that exact native Gun after Gun.ShootSingleProjectile has applied its overrides.
    // The existing 0x30 descriptor identifies ordinary modules; kind=3 additionally
    // identifies a prefab OverrideProjectile. No client-side gun simulation is needed.
    internal sealed class BeholsterProjectileSources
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
        internal int Count { get { return beholsterProjectileSources.Count; } }

        // The prefab, not the runtime Gun clone, is the deterministic template source.
        // BeholsterTentacleController.Start replaces Gun.DefaultModule.projectiles with
        // OverrideProjectile; resolving kind=1 against the global Gun id would therefore
        // recreate DL45 instead of the real football/grenade. The client replica derives
        // from the same native prefab and has not run that Start replacement.
        private List<BeholsterTentacleController> BeholsterProjectileTentacles(AIActor actor, int tentacleCount,
            ushort noGun, IBeholsterProjectilePort port)
        {
            BeholsterTentacleController[] found = actor.GetComponentsInChildren<BeholsterTentacleController>(true);
            if (found == null || found.Length != tentacleCount) return null;
            // The variant byte is an index among six guns. Order by the same stable IDs
            // carried by the template, not by the order in which each installation loaded them.
            List<BeholsterTentacleController> ordered = new List<BeholsterTentacleController>(found.Length);
            for (int i = 0; i < found.Length; i++)
            {
                ushort wireId = found[i] != null ? port.WireGun(found[i].GunId) : noGun;
                if (wireId == noGun) return null;
                int at = ordered.Count;
                while (at > 0 && port.WireGun(ordered[at - 1].GunId) > wireId) at--;
                if (at > 0 && ordered[at - 1].GunId == found[i].GunId) return null;
                ordered.Insert(at, found[i]);
            }
            return ordered;
        }

        internal Projectile ResolveOverride(AIActor source, ushort template, byte variant,
            int tentacleCount, ushort noGun, IBeholsterProjectilePort port)
        {
            List<BeholsterTentacleController> ordered = BeholsterProjectileTentacles(source, tentacleCount, noGun, port);
            if (ordered == null || variant >= ordered.Count) return null;
            BeholsterTentacleController tentacle = ordered[variant];
            ushort localGunId = port.LocalGun(template);
            return localGunId != noGun && tentacle.GunId == localGunId ? tentacle.OverrideProjectile : null;
        }

        internal void Attach(AIActor actor, int owner, int tentacleCount, ushort noGun, IBeholsterProjectilePort port)
        {
            List<BeholsterTentacleController> tentacles = BeholsterProjectileTentacles(actor, tentacleCount, noGun, port);
            if (tentacles == null) return;
            for (int i = 0; i < tentacles.Count; i++)
            {
                Gun gun = tentacles[i] != null ? tentacles[i].Gun : null;
                if (gun == null || !object.ReferenceEquals(gun.CurrentOwner, actor)) return;
            }
            for (int i = 0; i < tentacles.Count; i++)
                AttachBeholsterProjectileSource(actor, owner, tentacles[i], (byte)i, port);
        }

        private void AttachBeholsterProjectileSource(AIActor actor, int owner,
            BeholsterTentacleController tentacle, byte index, IBeholsterProjectilePort port)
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
            source.observer = delegate(Projectile shot) { port.Capture(tentacle, index, shot); };
            gun.PostProcessProjectile += source.observer;
            beholsterProjectileSources[key] = source;
        }

        internal bool TryGetOwner(Gun gun, out int owner)
        {
            owner = -1;
            BeholsterProjectileSource source;
            if (gun == null || !beholsterProjectileSources.TryGetValue(gun.GetInstanceID(), out source)
                || !object.ReferenceEquals(source.gun, gun)) return false;
            // The delegate can run during teardown. Do not register an unowned replica.
            if (source.actor == null || source.actor.CompanionOwner != null
                || !object.ReferenceEquals(gun.CurrentOwner, source.actor)) return false;
            owner = source.owner;
            return true;
        }

        internal bool TryCountCapture(out int number)
        {
            number = beholsterProjectileCaptureLogs;
            if (number >= 12) return false;
            number = ++beholsterProjectileCaptureLogs;
            return true;
        }

        internal void Release(int actorInstanceId)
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

        internal void Clear()
        {
            foreach (KeyValuePair<int, BeholsterProjectileSource> entry in beholsterProjectileSources)
                if (entry.Value.gun != null && entry.Value.observer != null)
                    entry.Value.gun.PostProcessProjectile -= entry.Value.observer;
            beholsterProjectileSources.Clear();
            beholsterProjectileCaptureLogs = 0;
        }
    }
}
