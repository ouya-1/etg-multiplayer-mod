using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    // Read-only resource admission. Never instantiate the authored gameplay prefab.
    public sealed class BashelliskDeathResources : IDisposable
    {
        public sealed class Resource
        {
            public tk2dBaseSprite Source;
            public tk2dSpriteCollectionData Collection;
            public GameObject ParticlePrefab;
            public int ParticleSortingOrder;
            public bool IsParticle { get { return ParticlePrefab != null; } }
        }
        private readonly Dictionary<uint, List<Resource>> resources = new Dictionary<uint, List<Resource>>();
        private readonly List<GameObject> particles = new List<GameObject>();
        private readonly List<tk2dSpriteCollectionData> collections = new List<tk2dSpriteCollectionData>();
        private BashelliskDeathMaterials.Catalog materials;
        private readonly BashelliskDeathMaterials.State scratch = new BashelliskDeathMaterials.State();
        private bool disposed;
        private int count;

        public BashelliskDeathResources(AIActor prefab)
        {
            if (prefab == null) throw new InvalidOperationException("Bashellisk prefab missing");
            var head = prefab.GetComponent<BashelliskHeadController>();
            var death = prefab.GetComponent<BashelliskDeathController>();
            if (head == null || death == null) throw new InvalidOperationException("Bashellisk native controllers missing");
            AddRoot(prefab.gameObject);
            AddPool(death.HeadVfx);
            if (head.segmentPrefabs != null)
                foreach (BashelliskSegment segment in head.segmentPrefabs)
                    if (segment != null)
                    {
                        AddRoot(segment.gameObject);
                        if (segment.majorBreakable != null) AddPool(segment.majorBreakable.breakVfx);
                    }
            materials = new BashelliskDeathMaterials.Catalog(collections,
                ShaderCache.Acquire("Brave/Internal/SinglePassOutline"),
                ShaderCache.Acquire("tk2d/SpriteOutlineCutout"));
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
            foreach (tk2dBaseSprite sprite in root.GetComponentsInChildren<tk2dBaseSprite>(true))
            {
                var source = sprite;
                if (source == null || source.renderer == null
                    || (!(source is tk2dSprite) && !(source is tk2dClippedSprite)))
                    throw new InvalidOperationException("Bashellisk resource sprite type unavailable");
                var clipped = source as tk2dClippedSprite;
                if (clipped != null && clipped.CreateBoxCollider)
                    throw new InvalidOperationException("Bashellisk clipped resource creates collider");
                Add(source, source.Collection);
                var animator = source.GetComponent<tk2dSpriteAnimator>();
                if (animator == null || animator.Library == null || animator.Library.clips == null) continue;
                foreach (tk2dSpriteAnimationClip clip in animator.Library.clips)
                    if (clip != null && clip.frames != null)
                        foreach (tk2dSpriteAnimationFrame frame in clip.frames)
                            if (frame != null) Add(source, frame.spriteCollection);
            }
            AddParticles(root);
        }
        // Declare the exact authored non-sprite effect roots that sit under a
        // prefab this resolver already trusts. This is a whitelist of the concrete
        // serialized children of the declared native Bashellisk prefab/effects, not
        // a rule that accepts "any ParticleSystem + ParticleSystemRenderer": the
        // identity is the authoured child object itself, and the classifier refuses
        // to declare an effect that carries a gameplay/autonomous script.
        private void AddParticles(GameObject root)
        {
            foreach (ParticleSystemRenderer renderer in root.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                if (renderer == null || renderer.gameObject == null) continue;
                ParticleSystem system = renderer.gameObject.GetComponent<ParticleSystem>();
                if (system == null)
                    throw new InvalidOperationException("Bashellisk particle renderer without a particle system");
                if (!ParticlePrefabSafe(renderer.gameObject))
                    throw new InvalidOperationException("Bashellisk particle effect is not a pure visual");
                string name = renderer.gameObject.name;
                if (name == null || name.Length == 0)
                    throw new InvalidOperationException("Bashellisk particle effect has no authored name");
                if (particles.Contains(renderer.gameObject)) continue;
                if (++count > 1024) throw new InvalidOperationException("Bashellisk resource capacity");
                particles.Add(renderer.gameObject);
                uint key = BossChildrenWire.Key(BashelliskDeathWire.ParticleKeyPrefix + name);
                if (key == 0) throw new InvalidOperationException("Bashellisk particle key invalid");
                List<Resource> entries;
                if (!resources.TryGetValue(key, out entries)) resources.Add(key, entries = new List<Resource>());
                foreach (Resource prior in entries)
                    if (prior.IsParticle && object.ReferenceEquals(prior.ParticlePrefab, renderer.gameObject)) return;
                entries.Add(new Resource { ParticlePrefab = renderer.gameObject,
                    ParticleSortingOrder = renderer.sortingOrder, Collection = null });
            }
        }
        // Mirrors the reviewed client explosion staging rule: an instantiated visual
        // prefab may only carry authoring/visual scripts. Anything else (AI, damage,
        // rigidbody, spawner, gameplay behaviour) keeps the effect undeclared, so an
        // unreviewed resource change cannot quietly turn into gameplay. This is an
        // all-component allowlist, not a "colliders disabled" test: a Light, another
        // Renderer, a Collider, a UI/audio/event component, or any other MonoBehaviour
        // refuses the whole effect. The native node it must accept is exactly
        //   vfx_explosion_subsidiary_001 = [Transform, ParticleSystem,
        //     ParticleSystemRenderer, MonoBehaviour ParticleKiller]
        // (verified by decompiling the shipped VFX_Ring_Explosion_001 prefab from the
        // game's StreamingAssets bundles; see docs/r87-bashellisk-worker.md).
        private static bool ParticlePrefabSafe(GameObject prefab)
        {
            if (prefab == null) return false;
            foreach (Component component in prefab.GetComponentsInChildren<Component>(true))
            {
                if (component == null) return false;
                if (component is Transform || component is ParticleSystem
                    || component is ParticleSystemRenderer) continue;
                var behaviour = component as MonoBehaviour;
                if (behaviour == null) return false;
                if (!(behaviour is ParticleKiller)) return false;
            }
            return prefab.GetComponentInChildren<SpeculativeRigidbody>(true) == null;
        }
        private void Add(tk2dBaseSprite source, tk2dSpriteCollectionData collection)
        {
            if (collection == null) return;
            uint key = BossChildrenWire.Key(collection.name);
            if (key == 0) throw new InvalidOperationException("Bashellisk collection key invalid");
            List<Resource> entries;
            if (!resources.TryGetValue(key, out entries)) resources.Add(key, entries = new List<Resource>());
            foreach (Resource prior in entries)
            {
                if (!object.ReferenceEquals(prior.Collection, collection))
                    throw new InvalidOperationException("Bashellisk collection identity ambiguous");
                if (object.ReferenceEquals(prior.Source, source)) return;
            }
            if (++count > 1024) throw new InvalidOperationException("Bashellisk resource capacity");
            entries.Add(new Resource { Source = source, Collection = collection });
            if (!collections.Contains(collection)) collections.Add(collection);
        }

        public BashelliskDeathWire.MaterialState CaptureMaterial(tk2dBaseSprite sprite)
        {
            if (disposed || sprite == null || sprite.Collection == null
                || !collections.Contains(sprite.Collection))
                throw new InvalidOperationException("Bashellisk sampled collection not admitted");
            uint key = BossChildrenWire.Key(sprite.Collection.name);
            if (!materials.HasDescriptor(key, sprite.spriteId))
            {
                // Unsupported authored VFX retain the exact legacy admission rules.
                // A failed capture of a supported schema must never take this path.
                Resource legacy = Resolve(new BashelliskDeathWire.Part { Collection = key,
                    Sprite = checked((ushort)sprite.spriteId),
                    Kind = sprite is tk2dClippedSprite ? BashelliskDeathWire.KindClippedSprite : BashelliskDeathWire.KindSprite,
                    Flags = (byte)(sprite.usesOverrideMaterial ? 16 : 0) });
                if (sprite.renderer == null || sprite.gameObject.layer != legacy.Source.gameObject.layer
                    || sprite.SortingOrder != legacy.Source.SortingOrder
                    || sprite.renderer.sortingLayerID != legacy.Source.renderer.sortingLayerID
                    || sprite.ignoresTiltworldDepth != legacy.Source.ignoresTiltworldDepth
                    || sprite.renderer.sharedMaterial != (sprite.usesOverrideMaterial
                        ? legacy.Source.renderer.sharedMaterial
                        : sprite.Collection.inst.spriteDefinitions[sprite.spriteId].materialInst))
                    throw new InvalidOperationException("Bashellisk legacy sampled material changed");
                return null;
            }
            ushort materialId;
            uint capturedKey;
            if (!materials.Capture(sprite, scratch, out capturedKey, out materialId) || capturedKey != key)
                throw new InvalidOperationException("Bashellisk sampled material descriptor unavailable");
            var result = BashelliskDeathMaterials.ToWire(scratch, materialId, sprite.gameObject.layer,
                sprite.renderer.sortingLayerID, sprite.SortingOrder, sprite.ignoresTiltworldDepth);
            if (result == null) throw new InvalidOperationException("Bashellisk sampled material descriptor invalid");
            return result;
        }

        public BashelliskDeathMaterials.SpriteBinding CreateMaterialBinding(BashelliskDeathWire.Part part)
        {
            if (disposed || part == null || part.Material == null)
                throw new InvalidOperationException("Bashellisk material binding unavailable");
            return materials.CreateBinding(part.Collection, part.Sprite, part.Material.MaterialId);
        }
        public Resource Resolve(BashelliskDeathWire.Part part)
        {
            try { return ResolveCore(part); }
            catch (InvalidOperationException error)
            {
                throw new InvalidOperationException(error.Message + " [" + DescribeFailure(part) + "]", error);
            }
        }
        // Failure-only context. The wire's collection/override pair cannot identify
        // a runtime-generated outline or a changed hit material by itself.
        private string DescribeFailure(BashelliskDeathWire.Part part)
        {
            if (part == null) return "part=null";
            var text = new StringBuilder();
            text.Append("part=").Append(part.Id).Append(" kind=").Append(part.Kind)
                .Append(" collection=").Append(part.Collection.ToString("X8"))
                .Append(" sprite=").Append(part.Sprite).Append(" flags=").Append(part.Flags);
            List<Resource> entries;
            if (!resources.TryGetValue(part.Collection, out entries))
                return text.Append(" candidates=0").ToString();
            if (part.Kind == BashelliskDeathWire.KindParticle)
            {
                int particleCount = 0;
                foreach (Resource candidate in entries) if (candidate.IsParticle) particleCount++;
                return text.Append(" candidates=").Append(entries.Count)
                    .Append(" particleCandidates=").Append(particleCount).ToString();
            }
            int live = 0, kind = 0, material = 0, definition = 0;
            foreach (Resource candidate in entries)
            {
                tk2dBaseSprite source = candidate.Source;
                if (source == null || source.renderer == null) continue;
                live++;
                if ((source is tk2dClippedSprite) != (part.Kind == BashelliskDeathWire.KindClippedSprite))
                    continue;
                kind++;
                if (source.usesOverrideMaterial != ((part.Flags & 16) != 0)) continue;
                material++;
                var collection = candidate.Collection;
                if (collection != null && collection.spriteDefinitions != null
                    && part.Sprite < collection.spriteDefinitions.Length
                    && collection.spriteDefinitions[part.Sprite] != null) definition++;
            }
            text.Append(" candidates=").Append(entries.Count).Append(" live=").Append(live)
                .Append(" kindMatch=").Append(kind).Append(" overrideMatch=").Append(material)
                .Append(" definitionMatch=").Append(definition);
            for (int i = 0; i < entries.Count && i < 4; i++)
            {
                Resource candidate = entries[i];
                tk2dBaseSprite source = candidate.Source;
                text.Append(" candidate").Append(i).Append("={collection:")
                    .Append(DiagnosticName(candidate.Collection == null ? null : candidate.Collection.name));
                if (source == null) { text.Append(",source:null}"); continue; }
                text.Append(",name:").Append(DiagnosticName(source.gameObject == null ? null : source.gameObject.name))
                    .Append(",clipped:").Append(source is tk2dClippedSprite ? 1 : 0)
                    .Append(",override:").Append(source.usesOverrideMaterial ? 1 : 0)
                    .Append(",layer:").Append(source.gameObject == null ? -1 : source.gameObject.layer)
                    .Append(",sort:").Append(source.SortingOrder)
                    .Append(",renderer:").Append(source.renderer == null ? 0 : 1)
                    .Append(",definitions:").Append(candidate.Collection == null
                        || candidate.Collection.spriteDefinitions == null ? -1 : candidate.Collection.spriteDefinitions.Length)
                    .Append("}");
            }
            return text.ToString();
        }
        private static string DiagnosticName(string value)
        {
            if (value == null) return "-";
            int length = Math.Min(value.Length, 48);
            var text = new StringBuilder(length);
            for (int i = 0; i < length; i++)
            {
                char c = value[i];
                text.Append(char.IsControl(c) || c == '{' || c == '}' || c == '[' || c == ']' ? '?' : c);
            }
            return text.ToString();
        }
        private Resource ResolveCore(BashelliskDeathWire.Part part)
        {
            if (disposed || part == null) throw new InvalidOperationException("Bashellisk resource not declared");
            if (part.Material != null && (part.Kind == BashelliskDeathWire.KindParticle
                || !BashelliskDeathWire.ValidMaterial(part.Material)
                || !materials.Valid(part.Collection, part.Sprite, part.Material.MaterialId)))
                throw new InvalidOperationException("Bashellisk material descriptor not admitted");
            if (part.Kind == BashelliskDeathWire.KindParticle)
            {
                Resource particle = ResolveParticle(part);
                return particle;
            }
            if (part.Kind != BashelliskDeathWire.KindSprite
                && part.Kind != BashelliskDeathWire.KindClippedSprite)
                throw new InvalidOperationException("Bashellisk sprite kind unavailable");
            List<Resource> entries;
            if (part == null || !resources.TryGetValue(part.Collection, out entries))
                throw new InvalidOperationException("Bashellisk resource not declared");
            Resource found = null;
            foreach (Resource candidate in entries)
            {
                tk2dBaseSprite source = candidate.Source;
                if (source == null || source.renderer == null
                    || (source is tk2dClippedSprite) != (part.Kind == BashelliskDeathWire.KindClippedSprite)
                    || (part.Material == null && source.usesOverrideMaterial != ((part.Flags & 16) != 0))) continue;
                if (found != null && part.Material == null && (found.Source.gameObject.layer != source.gameObject.layer
                    || found.Source.SortingOrder != source.SortingOrder
                    || found.Source.ignoresTiltworldDepth != source.ignoresTiltworldDepth
                    || (source.usesOverrideMaterial && found.Source.renderer.sharedMaterial != source.renderer.sharedMaterial)))
                    throw new InvalidOperationException("Bashellisk material or layer ambiguous");
                found = candidate;
            }
            if (part.Material != null)
            {
                if (found == null) throw new InvalidOperationException("Bashellisk sprite resource unavailable");
                return found;
            }
            if (found == null || found.Collection == null || found.Collection.spriteDefinitions == null
                || part.Sprite >= found.Collection.spriteDefinitions.Length
                || found.Collection.spriteDefinitions[part.Sprite] == null)
                throw new InvalidOperationException("Bashellisk sprite resource unavailable");
            var definition = found.Collection.spriteDefinitions[part.Sprite];
            if (definition.physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics2D
                && definition.colliderType == tk2dSpriteDefinition.ColliderType.Box)
                throw new InvalidOperationException("Bashellisk sprite creates collider");
            if (found.Source.usesOverrideMaterial && found.Source.renderer.sharedMaterial == null)
                throw new InvalidOperationException("Bashellisk override material missing");
            return found;
        }
        // A particle part must resolve to exactly one declared authored effect root.
        // The lookup is by the exact key the effect was declared under, so an
        // unrepresented renderer cannot borrow a sprite's key and an unknown key
        // still throws 'not declared'.
        private Resource ResolveParticle(BashelliskDeathWire.Part part)
        {
            List<Resource> entries;
            if (!resources.TryGetValue(part.Collection, out entries))
                throw new InvalidOperationException("Bashellisk resource not declared");
            Resource found = null;
            foreach (Resource candidate in entries)
            {
                if (!candidate.IsParticle) continue;
                if (found != null && !object.ReferenceEquals(found.ParticlePrefab, candidate.ParticlePrefab))
                    throw new InvalidOperationException("Bashellisk particle resource ambiguous");
                found = candidate;
            }
            if (found == null || found.ParticlePrefab == null)
                throw new InvalidOperationException("Bashellisk particle resource unavailable");
            return found;
        }
        public IList<GameObject> DeclaredParticles { get { return particles; } }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (materials != null) materials.Dispose();
            resources.Clear(); particles.Clear(); collections.Clear();
        }
    }
}
