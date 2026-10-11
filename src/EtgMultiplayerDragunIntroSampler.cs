using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // Host-side sampler for the Dragun intro/effect lane. It walks only declared,
    // concrete objects (the authored subtree and the authored particle roots already
    // admitted by DragunIntroResources) and never reasons about gameplay state.
    //
    // The intro hand poof is a VFX clone parented under IntroDummy/IntroPoofLeft or
    // IntroPoofRight at runtime. Its authored identity is the (collection, spriteId)
    // pair, which is declared by the pool admitted from AIAnimator.OtherVFX, so a
    // sampled clone resolves with no per-object identity. Containers without a
    // tk2d sprite are skipped; a single-frame poof simply stops emitting once the
    // clone despawns (the visual view keeps the last visible state only while a
    // record is present, so absence is the despawn signal).
    public sealed class DragunIntroSampler
    {
        private readonly List<object> identities = new List<object>();

        private readonly List<GameObject> declaredParticles;
        private uint sequence;

        public DragunIntroSampler(IEnumerable<GameObject> declaredParticles)
        {
            this.declaredParticles = declaredParticles == null
                ? new List<GameObject>() : new List<GameObject>(declaredParticles);
        }

        // The capture driver supplies live pool instances and explicit eye roots,
        // never the entire actor subtree already owned by B6.
        public DragunIntroWire.Frame Sample(ushort enemy, IEnumerable<GameObject> roots, bool completed)
        {
            List<DragunIntroWire.Part> parts = new List<DragunIntroWire.Part>();
            var represented = new HashSet<Renderer>();
            var sampled = new HashSet<tk2dBaseSprite>();
            var sampledParticles = new HashSet<Renderer>();
            bool alive = false;
            if (roots != null)
            {
                foreach (GameObject root in roots)
                {
                    if (root == null) continue;
                    foreach (tk2dBaseSprite sprite in root.GetComponentsInChildren<tk2dBaseSprite>(true))
                    {
                        tk2dSprite plain = sprite as tk2dSprite;
                        if (!sampled.Add(sprite)) continue;
                        if (plain == null || plain.Collection == null || plain.renderer == null)
                            throw new InvalidOperationException("Dragun effect sprite type is not represented");
                        Renderer renderer = plain.renderer;
                        represented.Add(renderer);
                        bool active = plain.enabled && renderer.enabled && plain.gameObject.activeInHierarchy;
                        if (active && !alive) alive = true;
                        uint id = StableId(plain);
                        if (id == 0) throw new InvalidOperationException("Dragun sprite exceeds part capacity");
                        DragunIntroWire.Part part = new DragunIntroWire.Part();
                        part.Kind = DragunIntroWire.KindSprite;
                        part.Id = (ushort)id;
                        part.Flags = (byte)((active ? 1 : 0) | (plain.FlipX ? 2 : 0) | (plain.FlipY ? 4 : 0)
                            | (plain.IsPerpendicular ? 8 : 0) | (plain.usesOverrideMaterial ? 16 : 0));
                        part.Sprite = (ushort)plain.spriteId;
                        part.Collection = BossChildrenWire.Key(plain.Collection.name);
                        Vector3 position = plain.transform.position;
                        Vector3 scale = plain.transform.lossyScale;
                        part.X = position.x;
                        part.Y = position.y;
                        part.Z = position.z;
                        part.Angle = plain.transform.eulerAngles.z;
                        part.ScaleX = scale.x;
                        part.ScaleY = scale.y;
                        part.SpriteScaleX = plain.scale.x;
                        part.SpriteScaleY = plain.scale.y;
                        part.Height = plain.HeightOffGround;
                        Color32 color = plain.color;
                        part.R = color.r;
                        part.G = color.g;
                        part.B = color.b;
                        part.A = color.a;
                        parts.Add(part);
                    }
                    Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
                    foreach (Renderer renderer in renderers)
                    {
                        if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                        if (represented.Contains(renderer)) continue;
                        if (renderer is ParticleSystemRenderer)
                        {
                            if (sampledParticles.Add(renderer)) { SampleParticle(parts, renderer); alive = true; }
                            continue;
                        }
                        throw new InvalidOperationException("Dragun non-sprite renderer is not represented: " + renderer.name);
                    }
                }
            }

            DragunIntroWire.Frame frame = new DragunIntroWire.Frame();
            frame.Enemy = enemy;
            if (++sequence == 0) ++sequence;
            frame.Sequence = sequence;
            frame.Parts = parts.ToArray();
            frame.Ended = completed && !alive;
            if (frame.Ended) frame.Parts = new DragunIntroWire.Part[0];
            // Re-encode once so an unencodable capture (missing identity/bounds) is
            // rejected at the source instead of on the wire.
            if (DragunIntroWire.Encode(frame, WireProtocol.Revision) == null)
                throw new InvalidOperationException("Dragun frame not representable");
            return frame;
        }

        // The only particle roots carried are the exact authored objects admitted by
        // DragunIntroResources. An undeclared native particle renderer fails loudly so
        // an unrepresented effect cannot silently diverge; the poof itself is a sprite
        // and is handled by the sprite walk above.
        private void SampleParticle(List<DragunIntroWire.Part> parts, Renderer renderer)
        {
            GameObject effect = null;
            foreach (GameObject candidate in declaredParticles)
                if (object.ReferenceEquals(candidate, renderer.gameObject)) { effect = candidate; break; }
            if (effect == null)
                throw new InvalidOperationException("Dragun native particle renderer is not represented: " + renderer.name);
            ParticleSystem system = effect.GetComponent<ParticleSystem>();
            if (system == null)
                throw new InvalidOperationException("Dragun particle effect missing system: " + effect.name);
            uint id = StableId(effect);
            if (id == 0) throw new InvalidOperationException("Dragun particle exceeds part capacity");
            float age = system.time;
            if (float.IsNaN(age) || float.IsInfinity(age) || age < 0f)
                throw new InvalidOperationException("Dragun particle age unavailable");
            DragunIntroWire.Part part = new DragunIntroWire.Part();
            part.Kind = DragunIntroWire.KindParticle;
            part.Id = (ushort)id;
            part.Flags = (byte)((renderer.enabled && effect.activeInHierarchy) ? 1 : 0);
            part.Collection = BossChildrenWire.Key(DragunIntroWire.ParticleKeyPrefix + effect.name);
            Vector3 position = effect.transform.position;
            Vector3 scale = effect.transform.lossyScale;
            part.X = position.x;
            part.Y = position.y;
            part.Z = position.z;
            part.Angle = effect.transform.eulerAngles.z;
            part.AngleX = effect.transform.eulerAngles.x;
            part.AngleY = effect.transform.eulerAngles.y;
            part.ScaleX = scale.x;
            part.ScaleY = scale.y;
            part.ScaleZ = scale.z;
            part.SpriteScaleX = 0f;
            part.SpriteScaleY = 0f;
            part.Height = 0f;
            part.Age = age;
            part.Seed = system.randomSeed;
            parts.Add(part);
        }

        // Stable per-frame ids: sprite part id is its index into the identity list
        // (appended on first sight) offset by one; particle ids share the same list so
        // the two kinds never collide.
        private uint StableId(object owner)
        {
            for (int i = 0; i < identities.Count; i++)
                if (object.ReferenceEquals(identities[i], owner)) return (uint)(i + 1);
            if (identities.Count >= DragunIntroWire.MaxParts) return 0;
            identities.Add(owner);
            return (uint)identities.Count;
        }
    }
}
