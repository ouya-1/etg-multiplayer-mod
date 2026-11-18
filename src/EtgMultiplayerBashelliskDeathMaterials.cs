using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // Material state only. The caller must bind the authored material to an
    // admitted collection/definition; this does not admit an enemy or a renderer.
    public sealed class BashelliskDeathMaterials : IDisposable
    {
        public const byte Lit = 0, SingleOutline = 1, CutoutOutline = 2;
        // #347/#85: native death VFX sprites (VFX_Shelleton_Death, VFX_Enemy_Collection) use
        // Brave/LitTk2dCustomFalloffTiltedCutout. Without a descriptor for it the whole Bashellisk
        // death stream was dropped on the host. Only that exact shader name is admitted, acquired
        // from the engine's own cache on both ends; no other VFX schema becomes admissible.
        public const byte VfxCutout = 3;
        public const string VfxCutoutShaderName = "Brave/LitTk2dCustomFalloffTiltedCutout";
        // #318: 原生黑化死亡使用幻影 shader，四个标量依次保存朝向、渐变、对比度和淡出。
        public const byte Phantom = 4;
        public const string PhantomShaderName = "Brave/LitCutoutUberPhantom";
        public const int FloatCount = 10, ColorCount = 3;
        public sealed class State
        {
            public byte Kind;
            public ushort Keywords;
            public int Queue;
            public Vector2 MainScale, MainOffset, PaletteScale, PaletteOffset;
            public Vector4 Atlas;
            public readonly float[] Floats = new float[FloatCount];
            public readonly Color[] Colors = new Color[ColorCount];
        }

        // Inputs come only from the enemy's authored resource admission, never
        // from received keys or a live renderer's material. Bindings below anchor
        // the initialized platform table before runtime overrides are sampled.
        public sealed class Catalog : IDisposable
        {
            public const int MaxCollections = 1024, MaxBindings = 4096;
            private sealed class Entry
            {
                public uint Key;
                public tk2dSpriteCollectionData Source, Platform;
                public Material[] Authored, Instances;
                public SpriteBinding[] Bindings;
                public bool[] Vacant;
            }
            private readonly Dictionary<uint, Entry> entries = new Dictionary<uint, Entry>();
            private readonly Dictionary<tk2dSpriteCollectionData, Entry> sources =
                new Dictionary<tk2dSpriteCollectionData, Entry>();
            private readonly Shader singleOutline, cutoutOutline;
            private readonly State scratch = new State();
            private bool disposed;

            public Catalog(IEnumerable<tk2dSpriteCollectionData> admitted,
                Shader singleOutline, Shader cutoutOutline)
            {
                if (admitted == null) throw new ArgumentNullException("admitted");
                this.singleOutline = singleOutline; this.cutoutOutline = cutoutOutline;
                int count = 0;
                try
                {
                    foreach (var source in admitted)
                    {
                        if (source == null || string.IsNullOrEmpty(source.name))
                            throw new InvalidOperationException("Bashellisk catalog collection missing");
                        uint key = BossChildrenWire.Key(source.name);
                        Entry prior;
                        if (key == 0) throw new InvalidOperationException("Bashellisk catalog key invalid");
                        if (entries.TryGetValue(key, out prior))
                        {
                            if (!object.ReferenceEquals(prior.Source, source))
                                throw new InvalidOperationException("Bashellisk catalog collection identity ambiguous");
                            continue;
                        }
                        if (entries.Count >= MaxCollections)
                            throw new InvalidOperationException("Bashellisk catalog collection capacity");
                        var platform = source.inst;
                        if (platform == null || platform.materials == null || platform.materialInsts == null
                            || platform.materials.Length == 0
                            || platform.materials.Length != platform.materialInsts.Length
                            || platform.materials.Length > MaxBindings - count)
                            throw new InvalidOperationException("Bashellisk catalog material table unavailable");
                        var entry = new Entry { Key = key, Source = source, Platform = platform,
                            Authored = (Material[])platform.materials.Clone(),
                            Instances = (Material[])platform.materialInsts.Clone(),
                            Bindings = new SpriteBinding[platform.materials.Length],
                            Vacant = new bool[platform.materials.Length] };
                        entries.Add(key, entry);
                        sources.Add(source, entry);
                        count += entry.Bindings.Length;
                        for (int i = 0; i < entry.Bindings.Length; i++)
                        {
                            Material instance = entry.Instances[i];
                            // Native collections retain unused serialized null slots.
                            // Destroyed Unity objects are not authored vacancies.
                            if (object.ReferenceEquals(entry.Authored[i], null)
                                && object.ReferenceEquals(instance, null)
                                && SlotUnused(platform, i))
                            {
                                entry.Vacant[i] = true;
                                continue;
                            }
                            if (entry.Authored[i] == null || instance == null || instance.shader == null)
                                throw new InvalidOperationException("Bashellisk catalog material entry unavailable: "
                                    + source.name + " slot " + i);
                            // Other authored VFX schemas remain outside this descriptor.
                            // A missing binding is rejection, never an implicit fallback.
                            if (instance.shader.name == "Brave/LitCutoutUber"
                                || instance.shader.name == VfxCutoutShaderName)
                                entry.Bindings[i] = new SpriteBinding(source, i, singleOutline, cutoutOutline);
                        }
                    }
                }
                catch { Dispose(); throw; }
            }

            private static bool SlotUnused(tk2dSpriteCollectionData platform, int materialId)
            {
                if (platform.spriteDefinitions == null) return false;
                foreach (var definition in platform.spriteDefinitions)
                    if (definition != null && definition.materialId == materialId) return false;
                return true;
            }

            private bool TableValid(Entry entry)
            {
                if (entry.Source == null || entry.Platform == null || entry.Source.inst != entry.Platform
                    || entry.Platform.materials == null || entry.Platform.materialInsts == null
                    || entry.Platform.materials.Length != entry.Authored.Length
                    || entry.Platform.materialInsts.Length != entry.Instances.Length)
                    return false;
                for (int i = 0; i < entry.Authored.Length; i++)
                {
                    if (entry.Vacant[i])
                    {
                        if (!object.ReferenceEquals(entry.Platform.materials[i], null)
                            || !object.ReferenceEquals(entry.Platform.materialInsts[i], null)) return false;
                        continue;
                    }
                    if (entry.Authored[i] == null || entry.Instances[i] == null
                        || entry.Platform.materials[i] != entry.Authored[i]
                        || entry.Platform.materialInsts[i] != entry.Instances[i]) return false;
                }
                return true;
            }

            public bool Valid(uint key, int spriteId, ushort materialId)
            {
                Entry entry;
                return !disposed && entries.TryGetValue(key, out entry) && TableValid(entry)
                    && materialId < entry.Bindings.Length && entry.Bindings[materialId] != null
                    && entry.Bindings[materialId].IsValid(spriteId);
            }

            public bool HasDescriptor(uint key, int spriteId)
            {
                Entry entry;
                if (disposed || !entries.TryGetValue(key, out entry) || !TableValid(entry)
                    || entry.Platform.spriteDefinitions == null || spriteId < 0
                    || spriteId >= entry.Platform.spriteDefinitions.Length)
                    throw new InvalidOperationException("Bashellisk catalog definition unavailable");
                var definition = entry.Platform.spriteDefinitions[spriteId];
                if (definition == null || definition.materialId < 0
                    || definition.materialId >= entry.Authored.Length
                    || entry.Vacant[definition.materialId]
                    || definition.material != entry.Authored[definition.materialId]
                    || definition.materialInst != entry.Instances[definition.materialId])
                    throw new InvalidOperationException("Bashellisk catalog definition binding changed");
                return entry.Bindings[definition.materialId] != null;
            }

            public bool Capture(tk2dBaseSprite sprite, State destination, out uint key, out ushort materialId)
            {
                key = 0; materialId = 0;
                if (disposed || sprite == null || sprite.Collection == null || destination == null) return false;
                Entry entry;
                if (!sources.TryGetValue(sprite.Collection, out entry)
                    || !object.ReferenceEquals(entry.Source, sprite.Collection)
                    || !TableValid(entry) || entry.Platform.spriteDefinitions == null
                    || sprite.spriteId < 0 || sprite.spriteId >= entry.Platform.spriteDefinitions.Length)
                    return false;
                var definition = entry.Platform.spriteDefinitions[sprite.spriteId];
                if (definition == null || definition.materialId < 0 || definition.materialId >= entry.Bindings.Length)
                    return false;
                var binding = entry.Bindings[definition.materialId];
                if (binding == null || !binding.Capture(sprite, scratch)) return false;
                Copy(scratch, destination);
                key = entry.Key; materialId = (ushort)definition.materialId;
                return true;
            }

            public SpriteBinding CreateBinding(uint key, int spriteId, ushort materialId)
            {
                if (!Valid(key, spriteId, materialId))
                    throw new InvalidOperationException("Bashellisk catalog binding unavailable");
                // Each view owns its manager and eventual clone, not the catalog's
                // capture-only binding or another part's mutable material state.
                return new SpriteBinding(entries[key].Source, materialId, singleOutline, cutoutOutline);
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                foreach (Entry entry in entries.Values)
                    foreach (SpriteBinding binding in entry.Bindings)
                        if (binding != null) binding.Dispose();
                entries.Clear();
                sources.Clear();
            }
        }

        // The collection must already be admitted by the enemy resource resolver.
        // A definition's table index is stable across peers; a renderer's instance
        // ID, material name, override flag or shared atlas is not.
        public sealed class SpriteBinding : IDisposable
        {
            private readonly tk2dSpriteCollectionData source, collection;
            private readonly Material authored, instance;
            private readonly int materialId, tableLength;
            private readonly BashelliskDeathMaterials material;
            private bool disposed;

            public int MaterialId { get { return materialId; } }
            public tk2dSpriteCollectionData Collection { get { return collection; } }
            public Material Owned { get { return material.Owned; } }
            internal void PrepareViewMaterial() { material.EnsureOwned(); }
            public bool IsValid(int spriteId)
            {
                return !disposed && DefinitionValid(spriteId) && material.BindingsValid();
            }

            public SpriteBinding(tk2dSpriteCollectionData admitted, int materialId,
                Shader singleOutline, Shader cutoutOutline)
            {
                if (admitted == null || materialId < 0 || materialId > ushort.MaxValue)
                    throw new InvalidOperationException("Bashellisk collection material unavailable");
                source = admitted; collection = admitted.inst; this.materialId = materialId;
                if (collection == null || collection.materials == null || collection.materialInsts == null
                    || collection.materials.Length == 0 || collection.materials.Length > ushort.MaxValue + 1
                    || collection.materials.Length != collection.materialInsts.Length
                    || materialId >= collection.materials.Length)
                    throw new InvalidOperationException("Bashellisk collection material table unavailable");
                tableLength = collection.materials.Length;
                authored = collection.materials[materialId]; instance = collection.materialInsts[materialId];
                if (authored == null || instance == null)
                    throw new InvalidOperationException("Bashellisk collection material entry unavailable");
                // tk2d may load platform textures into materialInsts. Bind the
                // initialized instance, not the serialized material's old atlas.
                material = new BashelliskDeathMaterials(instance, singleOutline, cutoutOutline);
            }

            public bool Capture(tk2dBaseSprite sprite, State destination)
            {
                return !disposed && sprite != null && sprite.renderer != null
                    && sprite.Collection == source && DefinitionValid(sprite.spriteId)
                    && material.Capture(sprite.renderer.sharedMaterial, destination);
            }

            public bool Apply(int spriteId, State state)
            {
                return !disposed && DefinitionValid(spriteId) && material.Apply(state);
            }

            private bool DefinitionValid(int spriteId)
            {
                if (source == null || collection == null || source.inst != collection
                    || authored == null || instance == null
                    || collection.materials == null || collection.materialInsts == null
                    || collection.materials.Length != tableLength || collection.materialInsts.Length != tableLength
                    || collection.materials[materialId] != authored || collection.materialInsts[materialId] != instance
                    || collection.spriteDefinitions == null || spriteId < 0
                    || spriteId >= collection.spriteDefinitions.Length)
                    return false;
                var definition = collection.spriteDefinitions[spriteId];
                return definition != null && definition.materialId == materialId
                    && definition.material == authored && definition.materialInst == instance
                    && !(definition.physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics2D
                        && definition.colliderType == tk2dSpriteDefinition.ColliderType.Box);
            }

            public void Dispose()
            {
                material.Dispose(); disposed = true;
            }
        }

        private static readonly string[][] FloatNames = {
            new[] { "_Perpendicular", "_Cutoff", "_EmissivePower", "_EmissiveColorPower",
                "_EmissiveGlowToggle", "_ValueMaximum", "_ValueMinimum", "_BurnAmount",
                "_RectangleAmount", "_CircleAmount" },
            new[] { "_Perpendicular", "_LuminanceCutoff", "_MaterialSourceIsSinglePassOutline", "_InteriorToggle" },
            new[] { "_Perpendicular", "_LuminanceCutoff" },
            new string[0],
            new[] { "_Perpendicular", "_PhantomGradientScale", "_PhantomContrastPower", "_ApplyFade" }
        };
        private static readonly string[] ColorNames = { "_OverrideColor", "_OutlineColor", "_EmissiveColor" };
        private static readonly string[] KeywordNames = {
            "BRIGHTNESS_CLAMP_OFF", "BRIGHTNESS_CLAMP_ON", "EMISSIVE_OFF", "EMISSIVE_ON",
            "PALETTE_OFF", "PALETTE_ON", "TINTING_OFF", "TINTING_ON", "OUTLINE_OFF", "OUTLINE_ON"
        };
        private readonly Material authored;
        private readonly Shader[] shaders;
        private readonly Texture main, palette;
        private readonly bool paletteRequired;
        private readonly State scratch = new State();
        private Material owned;
        private bool disposed;
        private bool vfxSchema;
        private readonly Shader singleOutlineShader, cutoutOutlineShader;
        private int appliedKeywords = -1, appliedKind = -1;
        public Material Owned { get { return owned; } }

        public BashelliskDeathMaterials(Material authored, Shader singleOutline, Shader cutoutOutline)
        {
            if (authored == null || authored.shader == null
                || (authored.shader.name != "Brave/LitCutoutUber" && authored.shader.name != VfxCutoutShaderName)
                || authored.mainTexture == null
                || singleOutline == null || singleOutline.name != "Brave/Internal/SinglePassOutline"
                || cutoutOutline == null || cutoutOutline.name != "tk2d/SpriteOutlineCutout")
                throw new InvalidOperationException("Bashellisk material schema unavailable");
            this.authored = authored;
            vfxSchema = authored.shader.name == VfxCutoutShaderName;
            // Index 0 stays Lit for the classic schema; the VFX schema uses index 3 only, so an old
            // record can never be reinterpreted as the other schema.
            singleOutlineShader = singleOutline;
            cutoutOutlineShader = cutoutOutline;
            shaders = vfxSchema
                ? new[] { null, singleOutline, cutoutOutline, authored.shader, null }
                : new[] { authored.shader, singleOutline, cutoutOutline, null, null };
            if (vfxSchema)
            {
                Shader vfx = ShaderCache.Acquire(VfxCutoutShaderName);
                if (vfx == null || vfx.name != VfxCutoutShaderName)
                    throw new InvalidOperationException("Bashellisk VFX material schema unavailable");
                shaders[VfxCutout] = vfx;
            }
            shaders[Phantom] = ShaderCache.Acquire(PhantomShaderName);
            main = authored.mainTexture;
            palette = authored.GetTexture("_PaletteTex");
            paletteRequired = palette != null;
        }

        public bool Capture(Material source, State destination)
        {
            if (disposed || !BindingsValid() || source == null || destination == null) return false;
            // VFX keeps its explicit kind; ordinary Lit bindings can also sample the
            // native runtime phantom shader at index 4.
            int kind = vfxSchema
                ? (source.shader == shaders[VfxCutout] ? VfxCutout
                    : source.shader == singleOutlineShader ? SingleOutline
                    : source.shader == cutoutOutlineShader ? CutoutOutline : -1)
                : Array.IndexOf(shaders, source.shader);
            if (kind < 0 || source.mainTexture != main
                || (kind == Lit && source.GetTexture("_PaletteTex") != palette)) return false;
            ushort keywords = 0;
            foreach (string name in source.shaderKeywords)
            {
                int index = Array.IndexOf(KeywordNames, name);
                if (index < 0 || (keywords & (1 << index)) != 0) return false;
                keywords |= (ushort)(1 << index);
            }
            scratch.Kind = (byte)kind; scratch.Keywords = keywords; scratch.Queue = source.renderQueue;
            scratch.MainScale = source.GetTextureScale("_MainTex");
            scratch.MainOffset = source.GetTextureOffset("_MainTex");
            scratch.PaletteScale = kind == Lit ? source.GetTextureScale("_PaletteTex") : new Vector2();
            scratch.PaletteOffset = kind == Lit ? source.GetTextureOffset("_PaletteTex") : new Vector2();
            scratch.Atlas = kind == SingleOutline ? source.GetVector("_AtlasData") : new Vector4();
            for (int i = 0; i < FloatCount; i++)
                scratch.Floats[i] = i < FloatNames[kind].Length ? source.GetFloat(FloatNames[kind][i]) : 0;
            for (int i = 0; i < ColorCount; i++)
                scratch.Colors[i] = kind == Lit || i == 0 ? source.GetColor(ColorNames[i]) : new Color();
            if (!Valid(scratch)) return false;
            Copy(scratch, destination);
            return true;
        }

        private void EnsureOwned()
        {
            if (owned == null) owned = new Material(authored);
        }

        public bool Apply(State state)
        {
            if (disposed || !BindingsValid() || !Valid(state)) return false;
            try
            {
                EnsureOwned();
                if (owned.shader != shaders[state.Kind]) owned.shader = shaders[state.Kind];
                owned.mainTexture = main;
                owned.SetTextureScale("_MainTex", state.MainScale);
                owned.SetTextureOffset("_MainTex", state.MainOffset);
                if (state.Kind == Lit)
                {
                    owned.SetTexture("_PaletteTex", palette);
                    owned.SetTextureScale("_PaletteTex", state.PaletteScale);
                    owned.SetTextureOffset("_PaletteTex", state.PaletteOffset);
                }
                if (state.Kind == SingleOutline) owned.SetVector("_AtlasData", state.Atlas);
                for (int i = 0; i < FloatNames[state.Kind].Length; i++)
                    owned.SetFloat(FloatNames[state.Kind][i], state.Floats[i]);
                for (int i = 0; i < (state.Kind == Lit ? ColorCount : 1); i++)
                    owned.SetColor(ColorNames[i], state.Colors[i]);
                // Assign the complete set so an earlier hit/outline cannot leave
                // keywords enabled on a reused material.
                if (appliedKeywords != state.Keywords || appliedKind != state.Kind)
                {
                    int count = 0;
                    for (int i = 0; i < KeywordNames.Length; i++) if ((state.Keywords & (1 << i)) != 0) count++;
                    var keywords = new string[count];
                    for (int i = 0, n = 0; i < KeywordNames.Length; i++)
                        if ((state.Keywords & (1 << i)) != 0) keywords[n++] = KeywordNames[i];
                    owned.shaderKeywords = keywords;
                    appliedKeywords = state.Keywords; appliedKind = state.Kind;
                }
                owned.renderQueue = state.Queue;
                return true;
            }
            catch { Dispose(); throw; }
        }

        private bool BindingsValid()
        {
            return authored != null && main != null && shaders[1] != null && shaders[2] != null
                && (vfxSchema ? shaders[VfxCutout] != null : shaders[0] != null)
                && (!paletteRequired || palette != null)
                && authored.shader == (vfxSchema ? shaders[VfxCutout] : shaders[0]) && authored.mainTexture == main
                && authored.GetTexture("_PaletteTex") == palette;
        }

        public static bool Valid(State state)
        {
            if (state == null || state.Kind > Phantom || state.Queue < -1 || state.Queue > 5000
                || (state.Keywords & ~1023) != 0) return false;
            int allowed = state.Kind == Lit || state.Kind == Phantom ? 255
                : state.Kind == SingleOutline ? 768 : 0;
            if ((state.Keywords & ~allowed) != 0) return false;
            for (int i = 0; i < 10; i += 2)
                if ((state.Keywords & (3 << i)) == (3 << i)) return false;
            if (!Finite(state.MainScale) || !Finite(state.MainOffset)
                || !Finite(state.PaletteScale) || !Finite(state.PaletteOffset) || !Finite(state.Atlas)) return false;
            if (state.Kind != Lit && (state.PaletteScale.x != 0 || state.PaletteScale.y != 0
                || state.PaletteOffset.x != 0 || state.PaletteOffset.y != 0)) return false;
            if (state.Kind != SingleOutline && (state.Atlas.x != 0 || state.Atlas.y != 0
                || state.Atlas.z != 0 || state.Atlas.w != 0)) return false;
            for (int i = 0; i < FloatCount; i++)
                if (!Finite(state.Floats[i]) || (i >= FloatNames[state.Kind].Length && state.Floats[i] != 0)) return false;
            for (int i = 0; i < ColorCount; i++)
            {
                Color color = state.Colors[i];
                if (!Finite(color.r) || !Finite(color.g) || !Finite(color.b) || !Finite(color.a)) return false;
                if (state.Kind != Lit && i > 0 && (color.r != 0 || color.g != 0 || color.b != 0 || color.a != 0))
                    return false;
            }
            return true;
        }

        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        public static BashelliskDeathWire.MaterialState ToWire(State state, ushort materialId,
            int layer, int sortingLayer, int sortingOrder, bool ignoreTilt)
        {
            if (!Valid(state) || layer < 0 || layer > 31) return null;
            var result = new BashelliskDeathWire.MaterialState { MaterialId = materialId,
                Kind = state.Kind, Keywords = state.Keywords, Queue = state.Queue, Layer = (byte)layer,
                SortingLayer = sortingLayer, SortingOrder = sortingOrder, IgnoreTilt = ignoreTilt };
            float[] v = result.Values;
            v[0] = state.MainScale.x; v[1] = state.MainScale.y;
            v[2] = state.MainOffset.x; v[3] = state.MainOffset.y;
            v[4] = state.PaletteScale.x; v[5] = state.PaletteScale.y;
            v[6] = state.PaletteOffset.x; v[7] = state.PaletteOffset.y;
            v[8] = state.Atlas.x; v[9] = state.Atlas.y; v[10] = state.Atlas.z; v[11] = state.Atlas.w;
            Array.Copy(state.Floats, 0, v, 12, FloatCount);
            for (int i = 0; i < ColorCount; i++)
            {
                Color c = state.Colors[i];
                v[22 + i * 4] = c.r; v[23 + i * 4] = c.g; v[24 + i * 4] = c.b; v[25 + i * 4] = c.a;
            }
            return BashelliskDeathWire.ValidMaterial(result) ? result : null;
        }

        public static bool FromWire(BashelliskDeathWire.MaterialState source, State destination)
        {
            if (destination == null || !BashelliskDeathWire.ValidMaterial(source)) return false;
            float[] v = source.Values;
            destination.Kind = source.Kind; destination.Keywords = source.Keywords; destination.Queue = source.Queue;
            destination.MainScale = new Vector2(v[0], v[1]); destination.MainOffset = new Vector2(v[2], v[3]);
            destination.PaletteScale = new Vector2(v[4], v[5]); destination.PaletteOffset = new Vector2(v[6], v[7]);
            destination.Atlas = new Vector4(v[8], v[9], v[10], v[11]);
            Array.Copy(v, 12, destination.Floats, 0, FloatCount);
            for (int i = 0; i < ColorCount; i++)
                destination.Colors[i] = new Color(v[22 + i * 4], v[23 + i * 4], v[24 + i * 4], v[25 + i * 4]);
            return true;
        }

        private static bool Finite(Vector2 value) { return Finite(value.x) && Finite(value.y); }
        private static bool Finite(Vector4 value) { return Finite(value.x) && Finite(value.y) && Finite(value.z) && Finite(value.w); }
        private static void Copy(State source, State target)
        {
            target.Kind = source.Kind; target.Keywords = source.Keywords; target.Queue = source.Queue;
            target.MainScale = source.MainScale; target.MainOffset = source.MainOffset;
            target.PaletteScale = source.PaletteScale; target.PaletteOffset = source.PaletteOffset; target.Atlas = source.Atlas;
            Array.Copy(source.Floats, target.Floats, FloatCount);
            Array.Copy(source.Colors, target.Colors, ColorCount);
        }

        public void Dispose()
        {
            if (owned != null) UnityEngine.Object.Destroy(owned);
            owned = null; disposed = true;
        }
    }
}
