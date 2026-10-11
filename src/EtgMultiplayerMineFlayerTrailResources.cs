using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public sealed class MineFlayerTrailResources
    {
        public const string Guid = "8b0dd96e2fe74ec7bebc1bc689c0008a";
        public readonly Projectile Template;
        public readonly Material Material;

        public MineFlayerTrailResources(AIActor actor)
        {
            if (actor == null || actor.EnemyGuid != Guid || actor.bulletBank == null
                || actor.bulletBank.Bullets == null)
                throw new InvalidOperationException("Mine Flayer trail actor mismatch");
            GameObject prefab = null;
            foreach (AIBulletBank.Entry entry in actor.bulletBank.Bullets)
            {
                if (entry == null || entry.Name != "bounce") continue;
                if (prefab != null || entry.BulletObject == null)
                    throw new InvalidOperationException("Mine Flayer bounce template ambiguous or missing");
                prefab = entry.BulletObject;
            }
            if (prefab == null) throw new InvalidOperationException("Mine Flayer bounce template missing");
            Template = prefab.GetComponent<Projectile>();
            Material = Resolve(Template).material;
        }

        public CustomTrailRenderer Bind(Projectile projectile)
        {
            if (projectile == null || object.ReferenceEquals(projectile, Template))
                throw new InvalidOperationException("Mine Flayer trail requires live projectile");
            CustomTrailRenderer trail = Resolve(projectile);
            if (trail.material != Material)
                throw new InvalidOperationException("Mine Flayer trail material identity changed");
            return trail;
        }

        private static CustomTrailRenderer Resolve(Projectile projectile)
        {
            if (projectile == null || projectile.TrailRenderer != null || projectile.ParticleTrail != null)
                throw new InvalidOperationException("Mine Flayer trail projectile representation changed");
            Transform sprite = Child(projectile.transform, "Sprite");
            Transform node = Child(sprite, "trail");
            CustomTrailRenderer trail = node.GetComponent<CustomTrailRenderer>();
            ProjectileTrailRendererController controller = projectile.GetComponent<ProjectileTrailRendererController>();
            if (node.childCount != 0 || trail == null || trail.material == null
                || trail.material.shader == null || projectile.CustomTrailRenderer != trail
                || controller == null || controller.customTrailRenderer != trail
                || controller.trailRenderer != null || projectile.specRigidbody == null
                || trail.specRigidbody != projectile.specRigidbody)
                throw new InvalidOperationException("Mine Flayer trail references changed");
            CustomTrailRenderer[] all = projectile.GetComponentsInChildren<CustomTrailRenderer>(true);
            if (all.Length != 1 || all[0] != trail)
                throw new InvalidOperationException("Mine Flayer trail set changed");
            ValidateNode(node);
            return trail;
        }

        internal static void ValidateNode(Transform node)
        {
            int trails = 0, filters = 0, renderers = 0;
            foreach (Component component in node.GetComponents<Component>())
            {
                if (component is Transform) continue;
                if (component is CustomTrailRenderer) { trails++; continue; }
                if (component is MeshFilter) { filters++; continue; }
                if (component is MeshRenderer) { renderers++; continue; }
                throw new InvalidOperationException("Mine Flayer trail component not represented");
            }
            // Native Start adds the renderer/filter; a not-yet-started source is valid.
            if (trails != 1 || filters > 1 || renderers != filters)
                throw new InvalidOperationException("Mine Flayer trail components ambiguous");
        }

        private static Transform Child(Transform parent, string name)
        {
            Transform found = null;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform candidate = parent.GetChild(i);
                if (candidate.name != name) continue;
                if (found != null) throw new InvalidOperationException("Mine Flayer trail child ambiguous");
                found = candidate;
            }
            if (found == null) throw new InvalidOperationException("Mine Flayer trail child missing: " + name);
            return found;
        }
    }
}
