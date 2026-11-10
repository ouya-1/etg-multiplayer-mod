using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NetworkProjectile
        {
            public Projectile projectile;
            public RemoteProjectileCollision terminalCollision;
        }

        private sealed class RemoteProjectileCollision
        {
            public float x, y, normalX, normalY;
            public Vector2 Contact { get { return new Vector2(x, y); } }
        }

        private readonly Dictionary<Projectile, uint> remoteProjectilePresentationIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<uint, NetworkProjectile> preparedProjectiles = new Dictionary<uint, NetworkProjectile>();
        private bool IsClient = true;
        private static int checks;

        public static void FixtureNativeDeath(Projectile projectile, bool suppressInAirEffects)
        {
            throw new NotSupportedException("Native projectile death is outside this visual model.");
        }

        private static void Check(bool condition, string description)
        {
            checks++;
            if (!condition) throw new InvalidOperationException(description);
        }

        private static void RunScorchCase(bool prepared, bool defaultExplosion, bool hasScorch)
        {
            var plugin = new EtgMultiplayerPlugin();
            var projectile = new Projectile();
            var prefab = new GameObject { layer = 10 };
            var untouchedPrefabScorch = new GameObject { layer = 22 };
            prefab.transform.children.Add("scorch", untouchedPrefabScorch.transform);
            var visual = new GameObject { layer = 10 };
            var scorch = new GameObject { layer = 22 };
            var scorchChild = new GameObject { layer = 22 };
            var sibling = new GameObject { layer = 22 };
            scorch.transform.children.Add("child", scorchChild.transform);
            if (hasScorch) visual.transform.children.Add("scorch", scorch.transform);
            visual.transform.children.Add("light", sibling.transform);
            projectile.explosive = new ExplosiveModifier {
                explosionData = new ExplosionData { effect = prefab, useDefaultExplosion = defaultExplosion }
            };
            GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData.effect = prefab;
            SpawnManager.vfx.Clear();
            SpawnManager.vfxFactory = delegate(GameObject source) { return visual; };
            Exploder.calls = 0;
            var state = new NetworkProjectile { projectile = projectile };
            if (prepared)
            {
                plugin.preparedProjectiles.Add(1, state);
                plugin.ReplayPreparedRemoteProjectileTerminal(1, state, 1);
            }
            else
            {
                plugin.remoteProjectiles.Add(1, state);
                plugin.remoteProjectilePresentationIds.Add(projectile, 1);
                plugin.ReplayRemoteProjectileTerminal(projectile, 1);
            }
            Check(SpawnManager.vfx.Count == 1 && ReferenceEquals(SpawnManager.vfx[0], visual), "One returned visual is consumed.");
            Check(scorch.layer == (hasScorch ? 20 : 22), "Only the existing scorch changes to BG_Critical.");
            Check(scorchChild.layer == (hasScorch ? 20 : 22), "Scorch descendants share its layer.");
            Check(visual.layer == 10 && sibling.layer == 22, "Root and unrelated child retain their layers.");
            Check(untouchedPrefabScorch.layer == 22, "The authored prefab is not changed.");
            Check(Exploder.calls == 0, "The replay does not call gameplay explosion.");
            if (prepared) Check(plugin.remoteProjectilePresentationIds.Count == 0, "Prepared replay removes its temporary lookup.");
        }

        private static void RunUnchangedCases()
        {
            var plugin = new EtgMultiplayerPlugin();
            var projectile = new Projectile {
                explosive = new ExplosiveModifier { explosionData = new ExplosionData { effect = new GameObject() } }
            };
            SpawnManager.vfx.Clear();
            SpawnManager.vfxFactory = delegate(GameObject source) { return null; };
            plugin.ReplayRemoteProjectileTerminal(projectile, 1);
            Check(SpawnManager.vfx.Count == 0, "A native null spawn remains empty.");
            SpawnManager.vfxFactory = null;
            plugin.ReplayRemoteProjectileTerminal(projectile, 0);
            Check(SpawnManager.vfx.Count == 0, "No explosion bit creates no visual.");
            projectile.explosive.doExplosion = false;
            plugin.ReplayRemoteProjectileTerminal(projectile, 1);
            Check(SpawnManager.vfx.Count == 0, "The original doExplosion gate is kept.");
            projectile.explosive.doExplosion = true;
            projectile.explosive.explosionData.effect = null;
            plugin.ReplayRemoteProjectileTerminal(projectile, 1);
            Check(SpawnManager.vfx.Count == 0, "An absent native effect stays absent.");
        }

        public static int Main()
        {
            for (int route = 0; route < 2; route++)
                for (int resource = 0; resource < 2; resource++)
                    for (int child = 0; child < 2; child++)
                        RunScorchCase(route == 1, resource == 1, child == 1);
            RunUnchangedCases();
            Console.WriteLine("PROJECTILE_SCORCH_MODEL checks=" + checks);
            return 0;
        }
    }
}
