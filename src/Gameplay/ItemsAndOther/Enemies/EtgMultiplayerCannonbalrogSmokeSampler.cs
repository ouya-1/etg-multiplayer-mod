using System;
using UnityEngine;

namespace EtgMultiplayer
{
    // Snapshot buffers are borrowed until the next successful Sample call.
    // No native simulation, emission, controller execution, or writes occur.
    public sealed class CannonbalrogSmokeSampler
    {
        public struct Particle
        {
            public Vector3 Position;
            public float Size, Rotation, StartLifetime, RemainingLifetime;
            public Color32 Color;
            public uint Seed;
        }

        public sealed class SystemSnapshot
        {
            public bool Visible;
            public Vector3 Position, Euler, Scale;
            public int Count;
            public readonly Particle[] Particles;
            internal SystemSnapshot(int capacity) { Particles = new Particle[capacity]; }
        }

        private readonly CannonbalrogSmokeResources resources;
        private readonly ParticleSystem.Particle[] native = new ParticleSystem.Particle[5000];
        private SystemSnapshot[] current = Buffers();
        private SystemSnapshot[] pending = Buffers();

        public CannonbalrogSmokeSampler(CannonbalrogSmokeResources resources)
        {
            if (resources == null) throw new ArgumentNullException("resources");
            this.resources = resources;
        }

        public SystemSnapshot GetSnapshot(int kind)
        {
            if (kind < 0 || kind >= CannonbalrogSmokeResources.SystemCount)
                throw new ArgumentOutOfRangeException("kind");
            return current[kind];
        }

        public void Sample()
        {
            for (int kind = 0; kind < CannonbalrogSmokeResources.SystemCount; kind++)
            {
                ParticleSystem system = resources.GetSystem(kind);
                if (system == null) throw new InvalidOperationException("Cannonbalrog smoke source gone");
                ParticleSystemRenderer renderer = system.GetComponent<ParticleSystemRenderer>();
                if (renderer == null) throw new InvalidOperationException("Cannonbalrog smoke renderer gone");
                SystemSnapshot frame = pending[kind];
                frame.Visible = system.gameObject.activeInHierarchy && renderer.enabled;
                frame.Position = system.transform.position;
                frame.Euler = system.transform.eulerAngles;
                frame.Scale = system.transform.lossyScale;
                if (!Finite(frame.Position) || !Finite(frame.Euler) || !Finite(frame.Scale))
                    throw new InvalidOperationException("Cannonbalrog smoke pose invalid");
                int capacity = CannonbalrogSmokeResources.Capacity(kind);
                if (system.main.maxParticles != capacity
                    || system.main.simulationSpace != ParticleSystemSimulationSpace.World
                    || system.particleCount < 0 || system.particleCount > capacity)
                    throw new InvalidOperationException("Cannonbalrog smoke source capacity or space changed");
                frame.Count = frame.Visible ? system.GetParticles(native) : 0;
                if (frame.Count < 0 || frame.Count > capacity
                    || (frame.Visible && frame.Count != system.particleCount))
                    throw new InvalidOperationException("Cannonbalrog smoke particle capture truncated");
                for (int i = 0; i < frame.Count; i++)
                {
                    ParticleSystem.Particle source = native[i];
                    Particle value = new Particle {
                        Position = source.position, Size = source.GetCurrentSize(system),
                        Rotation = source.rotation, Color = source.GetCurrentColor(system),
                        Seed = source.randomSeed, StartLifetime = source.startLifetime,
                        RemainingLifetime = source.remainingLifetime
                    };
                    if (!Finite(value.Position) || !Finite(value.Size) || value.Size < 0f
                        || !Finite(value.Rotation) || !Finite(value.StartLifetime)
                        || value.StartLifetime <= 0f || !Finite(value.RemainingLifetime)
                        || value.RemainingLifetime < 0f || value.RemainingLifetime > value.StartLifetime)
                        throw new InvalidOperationException("Cannonbalrog smoke particle invalid");
                    frame.Particles[i] = value;
                }
            }
            SystemSnapshot[] old = current;
            current = pending;
            pending = old;
        }

        private static SystemSnapshot[] Buffers()
        {
            var result = new SystemSnapshot[CannonbalrogSmokeResources.SystemCount];
            for (int i = 0; i < result.Length; i++)
                result[i] = new SystemSnapshot(CannonbalrogSmokeResources.Capacity(i));
            return result;
        }

        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static bool Finite(Vector3 value) { return Finite(value.x) && Finite(value.y) && Finite(value.z); }
    }
}
