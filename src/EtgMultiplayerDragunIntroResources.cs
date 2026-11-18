using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // Authored resources are read-only. Live roots come from native VFX pool
    // references and the actor's ThirdEye controller, which also has intro/roar
    // attachment points. Static B6 body children are not sampled by this lane.
    public sealed class DragunIntroResources
    {
        public sealed class Resource
        {
            public tk2dSprite Source;
            public tk2dSpriteCollectionData Collection;
            public GameObject ParticlePrefab;
            public int ParticleSortingOrder;
            public Material LightMaterial;
            public bool IsParticle { get { return ParticlePrefab != null; } }
        }

        private readonly Dictionary<uint, List<Resource>> resources = new Dictionary<uint, List<Resource>>();
        private readonly List<GameObject> particles = new List<GameObject>();
        private readonly List<GameObject> liveParticles = new List<GameObject>();
        private readonly List<VFXPool> pools = new List<VFXPool>();
        private int count;
        private readonly DraGunController spotlightController;
        private static readonly System.Reflection.FieldInfo SpotlightLightField = typeof(DraGunController).GetField("m_spotlight",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        public DragunIntroResources(AIActor prefab)
        {
            if (prefab == null) throw new InvalidOperationException("Dragun prefab missing");
            if (prefab.GetComponent<DraGunIntroDoer>() == null && prefab.GetComponent<DraGunController>() == null)
                throw new InvalidOperationException("Dragun native controllers missing");
            DraGunController controller = prefab.GetComponent<DraGunController>();
            if (controller != null && controller.isAdvanced && controller.SpotlightSprite != null && controller.SpotlightMaterial != null)
            {
                spotlightController = controller;
                AddRoot(controller.SpotlightSprite);
                resources[BossChildrenWire.Key(controller.SpotlightMaterial.name)] = new List<Resource> {
                    new Resource { LightMaterial = controller.SpotlightMaterial } };
            }
            foreach (AIAnimator animator in prefab.GetComponentsInChildren<AIAnimator>(true))
                if (animator != null && animator.OtherVFX != null)
                    foreach (var named in animator.OtherVFX)
                        if (named != null && named.vfxPool != null && !pools.Contains(named.vfxPool))
                        { pools.Add(named.vfxPool); AddPool(named.vfxPool); }
            foreach (DraGunThirdEyeController eye in prefab.GetComponentsInChildren<DraGunThirdEyeController>(true))
                if (eye != null && eye.particleSystems != null)
                    foreach (ParticleSystem system in eye.particleSystems)
                        if (system != null)
                        {
                            AddParticles(system.gameObject);
                            if (!liveParticles.Contains(system.gameObject)) liveParticles.Add(system.gameObject);
                        }
        }

        public List<GameObject> LiveRoots()
        {
            // AIAnimator.PlayVfx uses keepReferences:true. These are native pool
            // instances, not a name search over the actor's already-mirrored body.
            var roots = new List<GameObject>();
            foreach (VFXPool pool in pools)
                pool.ForEach(delegate(GameObject instance) {
                    if (instance != null && !roots.Contains(instance)) roots.Add(instance);
                });
            foreach (GameObject particle in liveParticles)
                if (particle != null && !roots.Contains(particle)) roots.Add(particle);
            if (spotlightController != null && spotlightController.SpotlightEnabled)
            {
                AdditionalBraveLight light = SpotlightLightField.GetValue(spotlightController) as AdditionalBraveLight;
                if (light != null && light.gameObject.activeSelf) roots.Add(light.gameObject);
            }
            return roots;
        }

        private void AddPool(VFXPool pool)
        {
            if (pool == null || pool.effects == null) return;
            foreach (VFXComplex complex in pool.effects)
                if (complex != null && complex.effects != null)
                    foreach (VFXObject effect in complex.effects)
                        if (effect != null && effect.effect != null) AddRoot(effect.effect);
        }

        private void AddRoot(GameObject root)
        {
            if (root == null) return;
            foreach (tk2dBaseSprite sprite in root.GetComponentsInChildren<tk2dBaseSprite>(true))
            {
                tk2dSprite source = sprite as tk2dSprite;
                if (source == null || source.renderer == null)
                    throw new InvalidOperationException("Dragun effect sprite type is not represented");
                Add(source, source.Collection);
                tk2dSpriteAnimator spriteAnimator = source.GetComponent<tk2dSpriteAnimator>();
                if (spriteAnimator == null || spriteAnimator.Library == null || spriteAnimator.Library.clips == null)
                    continue;
                foreach (tk2dSpriteAnimationClip clip in spriteAnimator.Library.clips)
                    if (clip != null && clip.frames != null)
                        foreach (tk2dSpriteAnimationFrame frame in clip.frames)
                            if (frame != null) Add(source, frame.spriteCollection);
            }
            AddParticles(root);
        }

        // The exact authored non-sprite roots under a prefab this resolver already
        // trusts (chiefly DraGunThirdEyeController.particleSystems). The identity is
        // the authored child object itself, and the effect must be a pure visual.
        private void AddParticles(GameObject root)
        {
            foreach (ParticleSystemRenderer renderer in root.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                if (renderer == null || renderer.gameObject == null) continue;
                ParticleSystem system = renderer.gameObject.GetComponent<ParticleSystem>();
                if (system == null) continue;
                if (!ParticlePrefabSafe(renderer.gameObject))
                    throw new InvalidOperationException("Dragun particle effect is not a pure visual");
                string name = renderer.gameObject.name;
                if (string.IsNullOrEmpty(name))
                    throw new InvalidOperationException("Dragun particle effect has no authored name");
                if (particles.Contains(renderer.gameObject)) continue;
                if (++count > 1024) throw new InvalidOperationException("Dragun resource capacity");
                particles.Add(renderer.gameObject);
                uint key = BossChildrenWire.Key(DragunIntroWire.ParticleKeyPrefix + name);
                if (key == 0) throw new InvalidOperationException("Dragun particle key invalid");
                List<Resource> entries;
                if (!resources.TryGetValue(key, out entries)) resources[key] = entries = new List<Resource>();
                if (entries.Count != 0)
                    throw new InvalidOperationException("Dragun particle resource ambiguous");
                entries.Add(new Resource { ParticlePrefab = renderer.gameObject,
                    ParticleSortingOrder = renderer.sortingOrder, Collection = null });
            }
        }

        // An instantiated visual prefab may only carry authoring/visual scripts.
        // Anything else (AI, damage, rigidbody, spawner, gameplay behaviour) keeps
        // the effect undeclared, so an unreviewed resource change cannot turn into
        // gameplay. This is an all-component allowlist, not a "colliders disabled"
        // test.
        private static bool ParticlePrefabSafe(GameObject prefab)
        {
            if (prefab == null) return false;
            foreach (Component component in prefab.GetComponentsInChildren<Component>(true))
            {
                if (component == null) return false;
                if (component is Transform || component is ParticleSystem
                    || component is ParticleSystemRenderer) continue;
                MonoBehaviour behaviour = component as MonoBehaviour;
                if (behaviour == null) return false;
                if (!(behaviour is ParticleKiller)) return false;
            }
            return prefab.GetComponentInChildren<SpeculativeRigidbody>(true) == null;
        }

        private void Add(tk2dSprite source, tk2dSpriteCollectionData collection)
        {
            if (collection == null) return;
            uint key = BossChildrenWire.Key(collection.name);
            if (key == 0) throw new InvalidOperationException("Dragun collection key invalid");
            List<Resource> entries;
            if (!resources.TryGetValue(key, out entries)) resources[key] = entries = new List<Resource>();
            foreach (Resource prior in entries)
            {
                if (!object.ReferenceEquals(prior.Collection, collection))
                    throw new InvalidOperationException("Dragun collection identity ambiguous");
                if (object.ReferenceEquals(prior.Source, source)) return;
            }
            if (++count > 1024) throw new InvalidOperationException("Dragun resource capacity");
            entries.Add(new Resource { Source = source, Collection = collection });
        }

        public Resource Resolve(DragunIntroWire.Part part)
        {
            if (part == null) throw new InvalidOperationException("Dragun resource not declared");
            if (part.Kind == DragunIntroWire.KindSpotlight)
            {
                List<Resource> lights;
                if (!resources.TryGetValue(part.Collection, out lights) || lights.Count != 1 || lights[0].LightMaterial == null)
                    throw new InvalidOperationException("Dragun spotlight material not declared");
                return lights[0];
            }
            if (part.Kind == DragunIntroWire.KindParticle) return ResolveParticle(part);
            List<Resource> entries;
            if (!resources.TryGetValue(part.Collection, out entries))
                throw new InvalidOperationException("Dragun resource not declared");
            Resource found = null;
            int matched = 0;
            foreach (Resource candidate in entries)
            {
                tk2dSprite source = candidate.Source;
                if (source == null || source.renderer == null) continue;
                if (source.usesOverrideMaterial != ((part.Flags & 16) != 0)) continue;
                // #318/room-customAmbient: one collection can hold several authored effects that
                // differ only in layer (VFX_Enemy_Collection carries the intro hand poof on layer 0
                // and the Glock muzzleflash on layer 22). The frame now carries the host's layer, so
                // the client resolves exactly the object that was sampled instead of rejecting the
                // whole frame as "material or layer ambiguous".
                if (part.Layer != DragunIntroWire.NoLayer && source.gameObject.layer != part.Layer)
                    continue;
                matched++;
                // #318/room-customAmbient 取证：一条 0xBB 帧里只要有一个部件被这个方法拒掉，
                // 整帧都不会应用（TryApplyDragunIntroFrame 直接放弃这个流），同帧的
                // KindAmbient/KindFade 也一起没了。所以这条抛出的原文要带上"是谁、为什么"。
                if (found != null && (found.Source.gameObject.layer != source.gameObject.layer
                    || found.Source.SortingOrder != source.SortingOrder
                    || found.Source.ignoresTiltworldDepth != source.ignoresTiltworldDepth
                    || (source.usesOverrideMaterial && found.Source.renderer.sharedMaterial != source.renderer.sharedMaterial)))
                    throw new InvalidOperationException("Dragun material or layer ambiguous: collection="
                        + found.Collection.name + " sprite=" + part.Sprite
                        + " a=" + found.Source.gameObject.name + "@" + found.Source.gameObject.layer
                        + "/" + found.Source.SortingOrder + "/" + found.Source.ignoresTiltworldDepth
                        + " b=" + source.gameObject.name + "@" + source.gameObject.layer
                        + "/" + source.SortingOrder + "/" + source.ignoresTiltworldDepth
                        + "/override=" + (source.usesOverrideMaterial ? 1 : 0));
                found = candidate;
            }
            // Only when the frame actually named a layer: a legacy/particle record with no layer keeps
            // the old "sprite resource unavailable" outcome instead of inventing a new failure.
            if (matched == 0 && part.Layer != DragunIntroWire.NoLayer)
                throw new InvalidOperationException("Dragun resource layer not declared: layer=" + part.Layer
                    + " collection=" + (entries[0] == null || entries[0].Collection == null
                        ? "-" : entries[0].Collection.name));
            if (found == null || found.Collection == null || found.Collection.spriteDefinitions == null
                || part.Sprite >= found.Collection.spriteDefinitions.Length
                || found.Collection.spriteDefinitions[part.Sprite] == null)
                throw new InvalidOperationException("Dragun sprite resource unavailable");
            tk2dSpriteDefinition definition = found.Collection.spriteDefinitions[part.Sprite];
            if (definition.physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics2D
                && definition.colliderType == tk2dSpriteDefinition.ColliderType.Box)
                throw new InvalidOperationException("Dragun sprite creates collider");
            if (found.Source.usesOverrideMaterial && found.Source.renderer.sharedMaterial == null)
                throw new InvalidOperationException("Dragun override material missing");
            return found;
        }

        // A particle part must resolve to exactly one declared authored effect root.
        private Resource ResolveParticle(DragunIntroWire.Part part)
        {
            List<Resource> entries;
            if (!resources.TryGetValue(part.Collection, out entries))
                throw new InvalidOperationException("Dragun resource not declared");
            Resource found = null;
            foreach (Resource candidate in entries)
            {
                if (!candidate.IsParticle) continue;
                if (found != null && !object.ReferenceEquals(found.ParticlePrefab, candidate.ParticlePrefab))
                    throw new InvalidOperationException("Dragun particle resource ambiguous");
                found = candidate;
            }
            if (found == null || found.ParticlePrefab == null)
                throw new InvalidOperationException("Dragun particle resource unavailable");
            return found;
        }

        public IList<GameObject> DeclaredParticles { get { return particles; } }
    }
}
