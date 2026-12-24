using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public sealed class BashelliskDeathSampler : IDisposable
    {
        private readonly List<object> identities = new List<object>();
        private readonly List<GameObject> particles = new List<GameObject>();
        private readonly Dictionary<GameObject, GameObject> particleInstances = new Dictionary<GameObject, GameObject>();
        private readonly List<tk2dBaseSprite> effectSprites = new List<tk2dBaseSprite>();
        private readonly HashSet<GameObject> retired = new HashSet<GameObject>();
        private readonly List<GameObject> retiredParticles = new List<GameObject>();
        private Func<tk2dBaseSprite, BashelliskDeathWire.MaterialState> captureMaterial;
        private Func<tk2dBaseSprite, BashelliskDeathWire.Part, BashelliskDeathWire.MaterialState> captureMaterialWithPart;
        private sealed class DeathSamples
        {
            public readonly List<BashelliskDeathWire.Part> Items = new List<BashelliskDeathWire.Part>();
            private readonly Dictionary<int, BashelliskDeathWire.Part[]> arrays = new Dictionary<int, BashelliskDeathWire.Part[]>();
            // Advance only after validation: a failed encode must not recycle the live frame.
            private int slot;
            public void Commit() { slot ^= 1; }

            public BashelliskDeathWire.Part[] Snapshot()
            {
                int count = Items.Count;
                int key = count * 2 + slot;
                BashelliskDeathWire.Part[] buffer;
                if (!arrays.TryGetValue(key, out buffer))
                {
                    buffer = new BashelliskDeathWire.Part[count];
                    if (count <= BashelliskDeathWire.MaxParts) arrays.Add(key, buffer);
                }
                Items.CopyTo(buffer);
                return buffer;
            }
        }

        private DeathSamples deathSamples = new DeathSamples();
        private readonly List<GameObject> observedRoots = new List<GameObject>();
        private uint sequence;
        private bool ended;

        // The Bashellisk head death VFX prefab VFX_Ring_Explosion_001 carries a
        // "vfx_explosion_subsidiary_001" child with a native ParticleSystem +
        // ParticleSystemRenderer. A particle system has no tk2d sprite pose, so the
        // B9 sprite record cannot carry it; the exact authored effect roots declared
        // by the resource resolver are sampled as explicit KindParticle parts (the
        // record's previously-reserved discriminator byte). Any renderer that is
        // neither a declared sprite nor a declared authored particle is still
        // refused; nothing is silently counted-and-continued.
        // Off by default: without the presentation channel the sampler emits exactly the records it
        // always did. The capture pipeline enables it only when the peer revision carries the flag
        // (see BashelliskDeathCapture), so older peers keep the legacy, descriptor-free path.
        private bool capturePresentation;
        public BashelliskDeathSampler() { }
        public BashelliskDeathSampler(IEnumerable<GameObject> declaredParticles,
            Func<tk2dBaseSprite, BashelliskDeathWire.MaterialState> captureMaterial = null,
            bool capturePresentation = false,
            Func<tk2dBaseSprite, BashelliskDeathWire.Part, BashelliskDeathWire.MaterialState> captureMaterialWithPart = null)
        {
            this.capturePresentation = capturePresentation;
            this.captureMaterialWithPart = captureMaterialWithPart;
            this.captureMaterial = captureMaterial;
            if (declaredParticles == null) return;
            foreach (GameObject particle in declaredParticles)
                if (particle != null && !particles.Contains(particle)) particles.Add(particle);
        }

        // Called only with the prefab/instance pair observed at the native spawn.
        // Authored child indices bind clones without admitting unrelated same-name effects.
        public void RegisterEffect(GameObject prefab, GameObject instance)
        {
            if (ended || prefab == null || instance == null || object.ReferenceEquals(prefab, instance)) return;
            var sprites = new List<tk2dBaseSprite>();
            var bindings = new Dictionary<GameObject, GameObject>();
            foreach (tk2dBaseSprite sprite in instance.GetComponentsInChildren<tk2dBaseSprite>(true))
                if (sprite != null && !effectSprites.Contains(sprite))
                {
                    if (effectSprites.Count + sprites.Count >= BashelliskDeathWire.MaxParts)
                        throw new InvalidOperationException("Bashellisk effect sprite binding capacity exceeded");
                    sprites.Add(sprite);
                }
            foreach (GameObject particle in particles)
            {
                if (particle == null) continue;
                var path = new List<Transform>();
                Transform node = particle.transform;
                while (node != null && node != prefab.transform)
                {
                    path.Add(node);
                    node = node.parent;
                }
                if (node == null) continue;
                Transform actual = instance.transform;
                for (int i = path.Count - 1; i >= 0; --i)
                {
                    int child = path[i].GetSiblingIndex();
                    if (child >= actual.childCount)
                        throw new InvalidOperationException("Bashellisk particle clone path unavailable");
                    actual = actual.GetChild(child);
                    if (!string.Equals(actual.gameObject.name, path[i].gameObject.name, StringComparison.Ordinal))
                        throw new InvalidOperationException("Bashellisk particle clone path mismatch");
                }
                GameObject runtime = actual.gameObject, previous;
                if (runtime.GetComponent<ParticleSystem>() == null
                    || runtime.GetComponent<ParticleSystemRenderer>() == null)
                    throw new InvalidOperationException("Bashellisk particle clone components unavailable");
                if (particleInstances.TryGetValue(runtime, out previous) && previous != particle)
                    throw new InvalidOperationException("Bashellisk particle clone resource changed");
                if (!particleInstances.ContainsKey(runtime)
                    && particleInstances.Count + bindings.Count >= BashelliskDeathWire.MaxParts)
                    throw new InvalidOperationException("Bashellisk particle binding capacity exceeded");
                bindings[runtime] = particle;
            }
            // Validate the entire native clone before a new lease can restore admission.
            foreach (tk2dBaseSprite sprite in sprites)
            {
                effectSprites.Add(sprite);
                retired.Remove(sprite.gameObject);
            }
            foreach (var binding in bindings)
            {
                particleInstances[binding.Key] = binding.Value;
                retired.Remove(binding.Key);
            }
            retired.Remove(instance);
        }

        public static bool IsInEffect(GameObject instance, GameObject root)
        {
            if (instance == null || root == null) return false;
            for (Transform node = instance.transform; node != null; node = node.parent)
                if (object.ReferenceEquals(node, root.transform)) return true;
            return false;
        }

        // Native despawn/reborrow ends only the currently attached subtree. Detached
        // children have independent lifetimes; ordinary hide/show is not a lease event.
        public void RetireEffect(GameObject instance)
        {
            if (instance == null || ended) return;
            bool matched = false;
            for (int i = effectSprites.Count - 1; i >= 0; --i)
            {
                var sprite = effectSprites[i];
                if (sprite == null || !IsInEffect(sprite.gameObject, instance)) continue;
                retired.Add(sprite.gameObject);
                effectSprites.RemoveAt(i);
                matched = true;
            }
            retiredParticles.Clear();
            foreach (GameObject particle in particleInstances.Keys)
                if (IsInEffect(particle, instance)) retiredParticles.Add(particle);
            foreach (GameObject particle in retiredParticles)
            {
                retired.Add(particle);
                particleInstances.Remove(particle);
                matched = true;
            }
            retiredParticles.Clear();
            for (int i = 0; i < identities.Count; ++i)
            {
                var sprite = identities[i] as tk2dBaseSprite;
                GameObject owner = sprite == null ? identities[i] as GameObject : sprite.gameObject;
                if (!IsInEffect(owner, instance)) continue;
                retired.Add(owner);
                // Never recycle a wire ID: the client may still own the previous lease.
                identities[i] = null;
                matched = true;
            }
            if (matched) retired.Add(instance);
        }

        public bool CapturePresentation { get { return capturePresentation; } }
        public void Dispose()
        {
            ended = true;
            identities.Clear();
            particles.Clear();
            particleInstances.Clear();
            effectSprites.Clear();
            retired.Clear();
            retiredParticles.Clear();
            observedRoots.Clear();
            deathSamples = new DeathSamples();
            captureMaterial = null;
            captureMaterialWithPart = null;
        }

        public BashelliskDeathWire.Frame Sample(ushort enemy, IEnumerable<GameObject> roots, bool completed)
        {
            byte[][] packets;
            return Sample(enemy, roots, completed, out packets);
        }

        internal BashelliskDeathWire.Frame Sample(ushort enemy, IEnumerable<GameObject> roots, bool completed, out byte[][] packets, bool publish = false)
        {
            var parts = deathSamples.Items;
            parts.Clear();
            var sampled = new HashSet<tk2dBaseSprite>();
            var sampledParticles = new HashSet<GameObject>();
            var supported = new HashSet<Renderer>();
            bool alive = false;
            observedRoots.Clear();
            observedRoots.AddRange(roots);
            // SpriteAnimatorKiller can detach this child after its native spawn.
            foreach (GameObject instance in particleInstances.Keys)
                if (instance != null) observedRoots.Add(instance);
            foreach (tk2dBaseSprite sprite in effectSprites)
                if (sprite != null) observedRoots.Add(sprite.gameObject);
            if (!ended)
                foreach (GameObject root in observedRoots)
                {
                    if (root == null || retired.Contains(root)) continue;
                    alive |= root.activeInHierarchy;
                    foreach (tk2dBaseSprite sprite in root.GetComponentsInChildren<tk2dBaseSprite>(true))
                    {
                        if (sprite == null || sprite.renderer == null || retired.Contains(sprite.gameObject)) continue;
                        supported.Add(sprite.renderer);
                        if (!sampled.Add(sprite)) continue;
                        if (sprite.gameObject != root && sprite.gameObject.GetComponent<SpriteAnimatorKiller>() != null
                            && SpawnManager.IsSpawned(sprite.gameObject) && !observedRoots.Contains(sprite.gameObject)) continue;
                        if (sprite.Collection == null || sprite.spriteId < 0 || sprite.spriteId > ushort.MaxValue)
                            throw new InvalidOperationException("Bashellisk sprite resource unavailable");
                        int id = identities.FindIndex(delegate(object prior) {
                            return object.ReferenceEquals(prior, sprite);
                        });
                        if (id < 0)
                        {
                            if (identities.Count >= BashelliskDeathWire.MaxParts)
                                throw new InvalidOperationException("Bashellisk sprite identity capacity exceeded");
                            id = identities.Count;
                            identities.Add(sprite);
                        }
                        bool active = sprite.renderer.enabled && sprite.gameObject.activeInHierarchy;
                        Vector3 p = sprite.transform.position, s = sprite.transform.lossyScale, v = sprite.scale;
                        Color32 color = sprite.color;
                        var clipped = sprite as tk2dClippedSprite;
                        if (!(sprite is tk2dSprite) && clipped == null)
                            throw new InvalidOperationException("Bashellisk sampled sprite type unavailable");
                        var part = new BashelliskDeathWire.Part { Id = (ushort)id,
                            Kind = clipped == null ? BashelliskDeathWire.KindSprite : BashelliskDeathWire.KindClippedSprite,
                            Flags = (byte)((active ? 1 : 0) | (sprite.FlipX ? 2 : 0) | (sprite.FlipY ? 4 : 0)
                                | (sprite.IsPerpendicular ? 8 : 0) | (sprite.usesOverrideMaterial ? 16 : 0)),
                            Sprite = (ushort)sprite.spriteId, Collection = BossChildrenWire.Key(sprite.Collection.name),
                            X = p.x, Y = p.y, Z = p.z, Angle = sprite.transform.eulerAngles.z,
                            ScaleX = s.x, ScaleY = s.y, SpriteScaleX = v.x, SpriteScaleY = v.y,
                            Height = sprite.HeightOffGround, R = color.r, G = color.g, B = color.b, A = color.a,
                            ClipLeft = clipped == null ? 0f : clipped.clipBottomLeft.x,
                            ClipBottom = clipped == null ? 0f : clipped.clipBottomLeft.y,
                            ClipRight = clipped == null ? 1f : clipped.clipTopRight.x,
                            ClipTop = clipped == null ? 1f : clipped.clipTopRight.y };
                        if (capturePresentation)
                        {
                            part.Flags |= BashelliskDeathWire.FlagRuntimePresentation;
                            part.HasPresentation = true;
                            part.SortingLayer = sprite.renderer.sortingLayerID;
                            part.SortingOrder = checked((short)sprite.SortingOrder);
                            part.IgnoreTilt = sprite.ignoresTiltworldDepth;
                            if (sprite.gameObject.layer < 0 || sprite.gameObject.layer > 31)
                                throw new InvalidOperationException("Bashellisk presentation layer unavailable");
                            part.Layer = (byte)sprite.gameObject.layer;
                        }
                        try
                        {
                            part.Material = captureMaterialWithPart != null ? captureMaterialWithPart(sprite, part)
                                : captureMaterial == null ? null : captureMaterial(sprite);
                        }
                        catch (Exception error)
                        {
                            throw new InvalidOperationException("Bashellisk material capture failed for sprite="
                                + (sprite.gameObject == null ? "-" : sprite.gameObject.name) + " collection=" + (sprite.Collection == null ? "-" : sprite.Collection.name)
                                + " id=" + sprite.spriteId + ": " + error.GetType().Name + " " + error.Message, error);
                        }
                        parts.Add(part);
                    }
                    foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                    {
                        if (renderer == null || retired.Contains(renderer.gameObject)
                            || !renderer.enabled || !renderer.gameObject.activeInHierarchy
                            || supported.Contains(renderer)) continue;
                        // A declared authored particle effect is represented as an explicit
                        // KindParticle part. Anything else is refused below; the sampler
                        // never counts a native effect and continues as if it were covered.
                        GameObject effect = ParticleRoot(renderer);
                        if (effect != null)
                        {
                            if (sampledParticles.Add(effect))
                            {
                                Transform t = effect.transform;
                                Vector3 pp = t.position, ss = t.lossyScale;
                                int pid = identities.FindIndex(delegate(object prior) {
                                    return object.ReferenceEquals(prior, effect);
                                });
                                if (pid < 0)
                                {
                                    if (identities.Count >= BashelliskDeathWire.MaxParts)
                                        throw new InvalidOperationException("Bashellisk sprite identity capacity exceeded");
                                    pid = identities.Count;
                                    identities.Add(effect);
                                }
                                // The host's authoritative particle age/seed keeps the
                                // client from replaying the effect from t=0 on a late
                                // join or an out-of-order/gapped snapshot, and keeps a
                                // repeated snapshot from restarting it.
                                ParticleSystem system = effect.GetComponent<ParticleSystem>();
                                float age = system == null ? 0f : system.time;
                                uint seed = system == null ? 0u : system.randomSeed;
                                if (float.IsNaN(age) || float.IsInfinity(age) || age < 0f)
                                    throw new InvalidOperationException("Bashellisk particle age unavailable");
                                parts.Add(new BashelliskDeathWire.Part { Id = (ushort)pid,
                                    Kind = BashelliskDeathWire.KindParticle, Flags = 1, Sprite = 0,
                                    Collection = BossChildrenWire.Key(
                                        BashelliskDeathWire.ParticleKeyPrefix + particleInstances[effect].name),
                                    X = pp.x, Y = pp.y, Z = pp.z, Angle = t.eulerAngles.z,
                                    AngleX = t.eulerAngles.x, AngleY = t.eulerAngles.y,
                                    ScaleX = ss.x, ScaleY = ss.y, ScaleZ = ss.z, Age = age, Seed = seed });
                            }
                            supported.Add(renderer);
                            continue;
                        }
                        if (renderer is ParticleSystemRenderer)
                            throw new InvalidOperationException(
                                "Bashellisk native particle renderer is not represented: " + renderer.gameObject.name);
                        throw new InvalidOperationException("Bashellisk non-sprite renderer is not represented");
                    }
                }
            ended |= completed && !alive;
            if (ended) parts.Clear();
            if (++sequence == 0) ++sequence;
            var frame = new BashelliskDeathWire.Frame {
                Enemy = enemy, Sequence = sequence, Ended = ended, Parts = deathSamples.Snapshot()
            };
            packets = publish ? BashelliskDeathWire.Encode(frame, WireProtocol.Revision) : null;
            bool materials;
            if (publish ? packets == null : !BashelliskDeathWire.ValidFrame(frame, out materials))
                throw new InvalidOperationException("Bashellisk sampled pose rejected ["
                    + BashelliskDeathWire.LastRejection + " parts=" + frame.Parts.Length + "]");
            deathSamples.Commit();
            return frame;
        }
        private GameObject ParticleRoot(Renderer renderer)
        {
            return renderer is ParticleSystemRenderer && particleInstances.ContainsKey(renderer.gameObject)
                ? renderer.gameObject : null;
        }
    }
}
