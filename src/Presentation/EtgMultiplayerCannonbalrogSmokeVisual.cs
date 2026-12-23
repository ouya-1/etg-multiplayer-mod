using System;
using UnityEngine;

namespace EtgMultiplayer
{
    // Owns only particle renderers. Admission, freshness and world lifetime belong
    // to the receiver; no native controller or autonomous clock is run here.
    public sealed class CannonbalrogSmokeVisual : IDisposable
    {
        private readonly ushort enemy;
        private readonly GameObject root;
        private readonly ParticleSystem[] systems = new ParticleSystem[3];
        private readonly ParticleSystemRenderer[] renderers = new ParticleSystemRenderer[3];
        private readonly ParticleSystem.Particle[] particles = new ParticleSystem.Particle[5000];
        private uint sequence;
        private bool disposed, ended;

        public CannonbalrogSmokeVisual(ushort enemy, AIActor template)
        {
            // Validate the entire authored tree before instantiating any part.
            var resources = new CannonbalrogSmokeResources(template);
            this.enemy = enemy;
            root = new GameObject("EtgmCannonbalrogSmoke_" + enemy);
            root.SetActive(false);
            try
            {
                for (int kind = 0; kind < 3; kind++)
                {
                    ParticleSystem source = resources.GetSystem(kind);
                    GameObject instance = UnityEngine.Object.Instantiate(source.gameObject, root.transform);
                    foreach (MonoBehaviour behaviour in instance.GetComponentsInChildren<MonoBehaviour>(true))
                        UnityEngine.Object.DestroyImmediate(behaviour);
                    // The main resource contains the separately represented trail.
                    // Remove that cloned subtree while it is still inactive.
                    while (instance.transform.childCount != 0)
                        UnityEngine.Object.DestroyImmediate(instance.transform.GetChild(0).gameObject);
                    ParticleSystem system = instance.GetComponent<ParticleSystem>();
                    ParticleSystemRenderer renderer = instance.GetComponent<ParticleSystemRenderer>();
                    if (system == null || renderer == null)
                        throw new InvalidOperationException("Cannonbalrog smoke clone incomplete");
                    systems[kind] = system;
                    renderers[kind] = renderer;
                    renderer.enabled = false;
                    Configure(system);
                    instance.SetActive(true);
                }
                root.SetActive(true);
            }
            catch { Dispose(); throw; }
        }

        private static void Configure(ParticleSystem system)
        {
            var main = system.main;
            main.playOnAwake = false;
            system.useAutoRandomSeed = false;
            var emission = system.emission; emission.enabled = false;
            var shape = system.shape; shape.enabled = false;
            var velocity = system.velocityOverLifetime; velocity.enabled = false;
            var limit = system.limitVelocityOverLifetime; limit.enabled = false;
            var inherit = system.inheritVelocity; inherit.enabled = false;
            var force = system.forceOverLifetime; force.enabled = false;
            var color = system.colorOverLifetime; color.enabled = false;
            var colorSpeed = system.colorBySpeed; colorSpeed.enabled = false;
            var size = system.sizeOverLifetime; size.enabled = false;
            var sizeSpeed = system.sizeBySpeed; sizeSpeed.enabled = false;
            var rotation = system.rotationOverLifetime; rotation.enabled = false;
            var rotationSpeed = system.rotationBySpeed; rotationSpeed.enabled = false;
            var external = system.externalForces; external.enabled = false;
            var noise = system.noise; noise.enabled = false;
            var collision = system.collision; collision.enabled = false;
            var triggers = system.trigger; triggers.enabled = false;
            var subEmitters = system.subEmitters; subEmitters.enabled = false;
            var lights = system.lights; lights.enabled = false;
            var trails = system.trails; trails.enabled = false;
            // Texture-sheet animation and renderer/material settings are kept
            // authored. Per-particle lifetime and seed select the native UV frame.
            system.Stop(false);
            system.Clear(false);
            system.Pause(false);
        }

        public bool Apply(CannonbalrogSmokeCodec.Frame frame)
        {
            int length;
            if (disposed || ended || frame == null || frame.EnemyId != enemy
                || frame.Sequence == 0 || (sequence != 0 && unchecked((int)(frame.Sequence - sequence)) <= 0)
                || !CannonbalrogSmokeCodec.ValidFrame(frame, out length)) return false;
            if (frame.Ended)
            {
                sequence = frame.Sequence;
                ended = true;
                Hide();
                return true;
            }
            // A malformed later system must not partially update earlier ones.
            for (int kind = 0; kind < 3; kind++)
                if (systems[kind] == null || renderers[kind] == null)
                { Dispose(); return false; }
            try
            {
                for (int kind = 0; kind < 3; kind++)
                {
                    CannonbalrogSmokeSampler.SystemSnapshot snapshot = frame.Systems[kind];
                    ParticleSystem system = systems[kind];
                    system.transform.position = snapshot.Position;
                    system.transform.rotation = Quaternion.Euler(snapshot.Euler);
                    system.transform.localScale = snapshot.Scale;
                    for (int i = 0; i < snapshot.Count; i++)
                    {
                        CannonbalrogSmokeSampler.Particle value = snapshot.Particles[i];
                        particles[i] = new ParticleSystem.Particle {
                            position = value.Position, startSize = value.Size, rotation = value.Rotation,
                            startLifetime = value.StartLifetime, remainingLifetime = value.RemainingLifetime,
                            startColor = value.Color, randomSeed = value.Seed
                        };
                    }
                    // Paused SetParticles replaces the full set without another
                    // Simulate(delta) or size/color evaluation on the client clock.
                    system.SetParticles(particles, snapshot.Count);
                    system.Pause(false);
                    renderers[kind].enabled = snapshot.Visible;
                }
                sequence = frame.Sequence;
                return true;
            }
            catch { Dispose(); throw; }
        }

        public void Hide()
        {
            if (disposed) return;
            for (int kind = 0; kind < 3; kind++)
            {
                if (renderers[kind] != null) renderers[kind].enabled = false;
                if (systems[kind] != null) systems[kind].Clear(false);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (root != null)
            {
                root.SetActive(false);
                UnityEngine.Object.Destroy(root);
            }
        }
    }
}
