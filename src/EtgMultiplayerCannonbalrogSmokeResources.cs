using System;
using UnityEngine;

namespace EtgMultiplayer
{
    // Resolve the three authored systems, never a same-name effect elsewhere.
    public sealed class CannonbalrogSmokeResources
    {
        public const string Guid = "5e0af7f7d9de4755a68d2fd3bbc15df4";
        public const int SystemCount = 3;
        private readonly ParticleSystem[] systems;

        public CannonbalrogSmokeResources(AIActor actor)
        {
            if (actor == null || actor.EnemyGuid != Guid)
                throw new InvalidOperationException("Cannonbalrog smoke actor mismatch");
            Transform main = Child(actor.transform, "Smoke Particles");
            Transform rotation = Child(main, "Trail Particles");
            Transform trail = Child(rotation, "Trail ParticleSystem");
            Transform room = Child(actor.transform, "Room Smoke Particles");
            if (main.childCount != 1 || rotation.childCount != 1
                || trail.childCount != 0 || room.childCount != 0)
                throw new InvalidOperationException("Cannonbalrog smoke hierarchy changed");
            ValidateComponents(rotation, null, null, false);
            systems = new[] {
                System(main, actor, rotation, 0),
                System(trail, actor, null, 1),
                System(room, actor, null, 2)
            };
            ParticleSystem[] all = actor.GetComponentsInChildren<ParticleSystem>(true);
            if (all.Length != SystemCount)
                throw new InvalidOperationException("Cannonbalrog smoke system set changed");
            foreach (ParticleSystem candidate in all)
                if (candidate != systems[0] && candidate != systems[1] && candidate != systems[2])
                    throw new InvalidOperationException("Cannonbalrog smoke system not represented");
        }

        public ParticleSystem GetSystem(int kind)
        {
            if (kind < 0 || kind >= SystemCount) throw new ArgumentOutOfRangeException("kind");
            return systems[kind];
        }

        public static int Capacity(int kind)
        {
            if (kind < 0 || kind >= SystemCount) throw new ArgumentOutOfRangeException("kind");
            return kind == 1 ? 1000 : 5000;
        }

        private static Transform Child(Transform parent, string name)
        {
            Transform found = null;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform candidate = parent.GetChild(i);
                if (candidate.name != name) continue;
                if (found != null) throw new InvalidOperationException("Cannonbalrog smoke child ambiguous");
                found = candidate;
            }
            if (found == null) throw new InvalidOperationException("Cannonbalrog smoke child missing: " + name);
            return found;
        }

        private static ParticleSystem System(Transform node, AIActor actor, Transform rotation, int kind)
        {
            ValidateComponents(node, actor, rotation, true);
            ParticleSystem system = node.GetComponent<ParticleSystem>();
            ParticleSystemRenderer renderer = node.GetComponent<ParticleSystemRenderer>();
            PowderSkullParticleController controller = node.GetComponent<PowderSkullParticleController>();
            if ((kind == 2 && controller != null) || (kind != 2 && controller == null))
                throw new InvalidOperationException("Cannonbalrog smoke controller set changed");
            if (system == null || renderer == null || renderer.sharedMaterial == null)
                throw new InvalidOperationException("Cannonbalrog smoke renderer missing");
            if (system.main.maxParticles != Capacity(kind)
                || system.main.simulationSpace != ParticleSystemSimulationSpace.World
                || system.main.startSize3D || system.main.startRotation3D
                || renderer.renderMode != ParticleSystemRenderMode.Billboard
                || renderer.alignment != ParticleSystemRenderSpace.View
                || system.subEmitters.enabled || system.collision.enabled
                || system.trails.enabled || system.lights.enabled)
                throw new InvalidOperationException("Cannonbalrog smoke representation changed");
            return system;
        }

        private static void ValidateComponents(Transform node, AIActor actor, Transform rotation, bool particle)
        {
            int systems = 0, renderers = 0, controllers = 0;
            foreach (Component component in node.GetComponents<Component>())
            {
                if (component is Transform) continue;
                if (particle && component is ParticleSystem) { systems++; continue; }
                if (particle && component is ParticleSystemRenderer) { renderers++; continue; }
                PowderSkullParticleController controller = component as PowderSkullParticleController;
                if (particle && controller != null && actor != null
                    && actor.aiAnimator != null && controller.ParentAnimator == actor.aiAnimator
                    && controller.RotationChild == rotation)
                { controllers++; continue; }
                throw new InvalidOperationException("Cannonbalrog smoke component not represented");
            }
            if (systems != (particle ? 1 : 0) || renderers != (particle ? 1 : 0) || controllers > 1)
                throw new InvalidOperationException("Cannonbalrog smoke components ambiguous");
        }
    }
}
