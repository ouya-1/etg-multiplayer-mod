using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public sealed class BashelliskDeathVisual : IDisposable
    {
        private readonly ushort enemy;
        private readonly BashelliskDeathResources resources;
        private readonly Dictionary<ushort, tk2dBaseSprite> sprites = new Dictionary<ushort, tk2dBaseSprite>();
        private readonly Dictionary<ushort, Effect> effects = new Dictionary<ushort, Effect>();
        private readonly Dictionary<ushort, SpriteMaterial> materials = new Dictionary<ushort, SpriteMaterial>();
        private readonly BashelliskDeathMaterials.State materialState = new BashelliskDeathMaterials.State();
        private readonly List<BashelliskDeathResources.Resource> admitted = new List<BashelliskDeathResources.Resource>();
        private readonly HashSet<ushort> used = new HashSet<ushort>(), usedEffects = new HashSet<ushort>();
        private readonly List<ushort> unused = new List<ushort>();
        private uint sequence;
        private bool disposed;

        private sealed class SpriteMaterial : IDisposable
        {
            public ReplaySpriteMesh Mesh;
            public uint Collection;
            public ushort MaterialId;
            public BashelliskDeathMaterials.SpriteBinding Binding;
            public Material LegacySource, LegacyOwned;
            public Material Owned { get { return Binding == null ? LegacyOwned : Binding.Owned; } }
            public void Dispose()
            {
                if (Binding != null) Binding.Dispose();
                if (LegacyOwned != null) UnityEngine.Object.Destroy(LegacyOwned);
                LegacyOwned = null;
            }
        }

        // A live particle effect plus the exact resource identity it was admitted
        // from. The identity (resource prefab reference AND wire kind) is re-checked
        // every frame, so a reused id that switches kind or resolves to a different
        // authored effect is torn down and rebuilt instead of silently reusing the
        // previous resource. Age/seed make the effect deterministic on a late join.
        private sealed class Effect
        {
            public GameObject Staging;
            public ParticleSystem System;
            public GameObject Resource;
            public byte Kind;
            public bool Seated;
            public bool Seeded;
            public uint Seed;
            public float Age;
        }

        public BashelliskDeathVisual(ushort enemy, BashelliskDeathResources resources)
        {
            if (resources == null) throw new ArgumentNullException("resources");
            this.enemy = enemy; this.resources = resources;
        }
        public bool Apply(BashelliskDeathWire.Frame frame)
        {
            return Apply(frame, false);
        }

        internal bool Apply(BashelliskDeathWire.Frame frame, bool assembled)
        {
            if (disposed || frame == null || frame.Enemy != enemy
                || !BossChildrenWire.IsNewer(frame.Sequence, sequence)) return false;
            bool materialsPresent;
            if (!assembled && !BashelliskDeathWire.ValidFrame(frame, out materialsPresent)) return false;
            try
            {
                if (frame.Ended) { sequence = frame.Sequence; Dispose(); return true; }
                for (int i = 0; i < frame.Parts.Length; i++)
                {
                    try { admitted.Add(resources.Resolve(frame.Parts[i])); }
                    catch (InvalidOperationException error)
                    {
                        throw new InvalidOperationException("Bashellisk frame resource rejected: enemy="
                            + frame.Enemy + " sequence=" + frame.Sequence + " index=" + i
                            + " parts=" + frame.Parts.Length + "; " + error.Message, error);
                    }
                }
                for (int i = 0; i < frame.Parts.Length; i++)
                {
                    var part = frame.Parts[i];
                    var resource = admitted[i];
                    if (part.Kind == BashelliskDeathWire.KindParticle)
                    {
                        usedEffects.Add(part.Id);
                        Effect effect;
                        if (!effects.TryGetValue(part.Id, out effect)
                            || !object.ReferenceEquals(effect.Resource, resource.ParticlePrefab)
                            || effect.Kind != part.Kind)
                        {
                            if (effect != null) DestroyEffect(effect.Staging);
                            effect = InstantiateEffect(resource.ParticlePrefab, part.Id, resource.ParticleSortingOrder);
                            effects[part.Id] = effect;
                        }
                        effect.Staging.transform.position = new Vector3(part.X, part.Y, part.Z);
                        effect.Staging.transform.rotation = Quaternion.Euler(part.AngleX, part.AngleY, part.Angle);
                        effect.Staging.transform.localScale = new Vector3(part.ScaleX, part.ScaleY, part.ScaleZ);
                        // Deterministic, authoritative host lifecycle. The client never
                        // runs its own particle clock: the host's age is the single
                        // source of truth, so a late joiner or an out-of-order/gapped
                        // snapshot is seated exactly at the host age instead of
                        // replaying from t=0. A repeated or same-age snapshot is a
                        // no-op (never reseeds, never restarts); an advancing age seeks
                        // forward only; a seed change on the same id (a fresh pooled
                        // emission) restarts deterministically. Sequence ordering
                        // already rejected stale packets: age rollback in a newer
                        // frame is an authoritative pooled restart, even with the
                        // same seed.
                        if (effect.System != null)
                        {
                            if (!effect.Seated || part.Seed != effect.Seed || part.Age < effect.Age)
                            {
                                Seat(effect, part.Seed, part.Age);
                            }
                            else if (part.Age > effect.Age)
                            {
                                // Advance the paused simulation to the new authoritative
                                // age WITHOUT restarting or reseeding.
                                effect.System.Simulate(part.Age - effect.Age, true, false);
                                effect.Age = part.Age;
                            }
                        }
                        SetEffectVisible(effect.Staging, (part.Flags & 1) != 0);
                        continue;
                    }
                    used.Add(part.Id);
                    tk2dBaseSprite sprite;
                    if (sprites.TryGetValue(part.Id, out sprite)
                        && (sprite is tk2dClippedSprite) != (part.Kind == BashelliskDeathWire.KindClippedSprite))
                    {
                        Destroy(sprite);
                        DropMaterial(part.Id);
                        sprites.Remove(part.Id);
                        sprite = null;
                    }
                    if (sprite == null)
                    {
                        var go = new GameObject("EtgmBashelliskDeath_" + enemy + "_" + part.Id);
                        try
                        {
                            sprite = part.Kind == BashelliskDeathWire.KindClippedSprite
                                ? (tk2dBaseSprite)go.AddComponent<tk2dClippedSprite>() : go.AddComponent<tk2dSprite>();
                            sprites.Add(part.Id, sprite);
                        }
                        catch { UnityEngine.Object.Destroy(go); throw; }
                    }
                    sprite.renderer.enabled = false;
                    PrepareMaterial(part, resource, sprite);
                    sprite.SetSprite(resource.Collection, part.Sprite);
                    var clipped = sprite as tk2dClippedSprite;
                    if (clipped != null)
                    {
                        clipped.CreateBoxCollider = false;
                        clipped.clipBottomLeft = new Vector2(part.ClipLeft, part.ClipBottom);
                        clipped.clipTopRight = new Vector2(part.ClipRight, part.ClipTop);
                    }
                    sprite.transform.position = new Vector3(part.X, part.Y, part.Z);
                    sprite.transform.rotation = Quaternion.Euler(0, 0, part.Angle);
                    sprite.transform.localScale = new Vector3(part.ScaleX, part.ScaleY, 1);
                    sprite.scale = new Vector3(part.SpriteScaleX, part.SpriteScaleY, 1);
                    sprite.HeightOffGround = part.Height;
                    sprite.FlipX = (part.Flags & 2) != 0; sprite.FlipY = (part.Flags & 4) != 0;
                    bool perpendicular = (part.Flags & 8) != 0;
                    if (clipped == null) materials[part.Id].Mesh.Apply(sprite, perpendicular);
                    else if (sprite.IsPerpendicular != perpendicular) sprite.IsPerpendicular = perpendicular;
                    sprite.color = new Color32(part.R, part.G, part.B, part.A);
                    sprite.UpdateZDepthAttached(part.Z + part.Height, part.Y, sprite.IsPerpendicular);
                    if (part.Material != null)
                    {
                        // Native sprite setters/builds can write material properties.
                        // Restore the complete host state only after all such updates.
                        ApplyMaterial(part, materials[part.Id]);
                        sprite.renderer.sortingLayerID = part.Material.SortingLayer;
                        sprite.SortingOrder = part.Material.SortingOrder;
                    }
                    if (part.HasPresentation)
                    {
                        sprite.gameObject.layer = part.Layer;
                        sprite.renderer.sortingLayerID = part.SortingLayer;
                        sprite.SortingOrder = part.SortingOrder;
                    }
                }
                foreach (ushort id in sprites.Keys)
                    if (!used.Contains(id)) unused.Add(id);
                foreach (ushort id in unused)
                {
                    Destroy(sprites[id]);
                    DropMaterial(id);
                    sprites.Remove(id);
                }
                unused.Clear();
                foreach (ushort id in effects.Keys)
                    if (!usedEffects.Contains(id)) unused.Add(id);
                foreach (ushort id in unused)
                {
                    DestroyEffect(effects[id].Staging);
                    effects.Remove(id);
                }
                foreach (var part in frame.Parts)
                    if (part.Kind != BashelliskDeathWire.KindParticle)
                        sprites[part.Id].renderer.enabled = (part.Flags & 1) != 0;
                sequence = frame.Sequence;
                return true;
            }
            catch { Dispose(); throw; }
            finally
            {
                admitted.Clear();
                used.Clear();
                usedEffects.Clear();
                unused.Clear();
            }
        }

        private void PrepareMaterial(BashelliskDeathWire.Part part,
            BashelliskDeathResources.Resource resource, tk2dBaseSprite sprite)
        {
            SpriteMaterial material;
            materials.TryGetValue(part.Id, out material);
            Material legacy = part.Material == null && (part.Flags & 16) != 0
                ? resource.Source.renderer.sharedMaterial : null;
            bool compatible = material != null && material.Collection == part.Collection
                && (part.Material != null
                    ? material.Binding != null && material.MaterialId == part.Material.MaterialId
                    : material.Binding == null && material.LegacySource == legacy);
            if (!compatible)
            {
                sprite.renderer.sharedMaterial = null;
                DropMaterial(part.Id);
                material = new SpriteMaterial { Collection = part.Collection, LegacySource = legacy };
                if (part.Kind == BashelliskDeathWire.KindSprite) material.Mesh = new ReplaySpriteMesh();
                materials.Add(part.Id, material);
                if (part.Material != null)
                {
                    material.MaterialId = part.Material.MaterialId;
                    material.Binding = resources.CreateMaterialBinding(part);
                    material.Binding.PrepareViewMaterial();
                }
                else if (legacy != null) material.LegacyOwned = new Material(legacy);
            }
            sprite.OverrideMaterialMode = material.Owned == null
                ? tk2dBaseSprite.SpriteMaterialOverrideMode.NONE
                : tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX;
            sprite.renderer.sharedMaterial = material.Owned ?? resource.Collection.inst.spriteDefinitions[part.Sprite].materialInst;
            // #347: the host's runtime presentation wins over the authored default when it is
            // carried, including for legacy parts that have no material descriptor. Without this a
            // native effect that re-sorts itself was silently drawn with the prefab's values.
            sprite.gameObject.layer = part.HasPresentation ? part.Layer
                : part.Material == null ? resource.Source.gameObject.layer : part.Material.Layer;
            sprite.ignoresTiltworldDepth = part.HasPresentation ? part.IgnoreTilt : part.Material == null
                ? resource.Source.ignoresTiltworldDepth : part.Material.IgnoreTilt;
            sprite.SortingOrder = part.HasPresentation ? part.SortingOrder : part.Material == null
                ? resource.Source.SortingOrder : part.Material.SortingOrder;
            sprite.renderer.sortingLayerID = part.HasPresentation ? part.SortingLayer : part.Material == null
                ? resource.Source.renderer.sortingLayerID : part.Material.SortingLayer;
        }

        private void ApplyMaterial(BashelliskDeathWire.Part part, SpriteMaterial material)
        {
            if (!BashelliskDeathMaterials.FromWire(part.Material, materialState)
                || !material.Binding.Apply(part.Sprite, materialState))
                throw new InvalidOperationException("Bashellisk visual material apply rejected");
        }

        private void DropMaterial(ushort id)
        {
            SpriteMaterial material;
            if (!materials.TryGetValue(id, out material)) return;
            material.Dispose(); materials.Remove(id);
        }
        // The resource allowlist rejects gameplay components. Create beneath an
        // inactive parent and remove the native killer before activation so only
        // the host snapshots control this visual's simulation and lifetime.
        private static Effect InstantiateEffect(GameObject prefab, ushort id, int sortingOrder)
        {
            if (prefab == null) throw new InvalidOperationException("Bashellisk particle resource unavailable");
            var staging = new GameObject("EtgmBashelliskDeathFx_" + id);
            staging.SetActive(false);
            GameObject effect;
            try
            {
                effect = UnityEngine.Object.Instantiate(prefab, staging.transform);
                effect.name = "EtgmBashelliskDeathFx_" + id + "_" + prefab.name;
                effect.transform.localPosition = Vector3.zero;
                effect.transform.localRotation = Quaternion.identity;
                effect.transform.localScale = new Vector3(1, 1, 1);
                // A disabled MonoBehaviour can still receive Awake on activation.
                // Remove the admitted native killer before the clone ever becomes active.
                foreach (MonoBehaviour behaviour in effect.GetComponentsInChildren<MonoBehaviour>(true))
                    if (behaviour != null) UnityEngine.Object.DestroyImmediate(behaviour);
                var system = effect.GetComponent<ParticleSystem>();
                if (system == null) throw new InvalidOperationException("Bashellisk particle system missing");
                var main = system.main;
                main.playOnAwake = false;
                system.useAutoRandomSeed = false;
                system.Stop(true);
                system.Clear(true);
                var renderer = effect.GetComponent<ParticleSystemRenderer>();
                if (renderer == null) throw new InvalidOperationException("Bashellisk particle renderer missing");
                renderer.sortingOrder = sortingOrder;
                staging.SetActive(true);
                return new Effect { Staging = staging, System = system,
                    Resource = prefab, Kind = BashelliskDeathWire.KindParticle };
            }
            catch { UnityEngine.Object.Destroy(staging); throw; }
        }
        // Seat (or re-seat) a particle effect at an authoritative host age/seed. The
        // simulation is restarted deterministically, then kept PAUSED - no Play() - so
        // the client never advances the effect on its own clock. This is used for the
        // first seat and for a deliberate restart (seed change or age rollback on a
        // pooled same-id reuse).
        private static void Seat(Effect effect, uint seed, float age)
        {
            if (!effect.Seeded || effect.Seed != seed)
                effect.System.randomSeed = seed;
            effect.Seeded = true;
            effect.Seed = seed;
            float clamped = age < 0f ? 0f : age;
            effect.System.Simulate(clamped, true, true);
            effect.System.Pause(true);
            effect.Seated = true;
            effect.Age = clamped;
        }
        private static void SetEffectVisible(GameObject staging, bool visible)
        {
            if (staging == null) return;
            if (staging.activeSelf != visible) staging.SetActive(visible);
        }
        private static void DestroyEffect(GameObject staging)
        {
            if (staging != null) UnityEngine.Object.Destroy(staging);
        }
        private static void Destroy(tk2dBaseSprite sprite)
        {
            if (sprite == null) return;
            if (sprite.renderer != null) sprite.renderer.enabled = false;
            UnityEngine.Object.Destroy(sprite.gameObject);
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (tk2dBaseSprite sprite in sprites.Values) Destroy(sprite);
            sprites.Clear();
            foreach (SpriteMaterial material in materials.Values) material.Dispose();
            materials.Clear();
            foreach (Effect effect in effects.Values) DestroyEffect(effect.Staging);
            effects.Clear();
        }
    }
}
