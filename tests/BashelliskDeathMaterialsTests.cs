using System;
using System.Collections.Generic;
using System.Linq;
using EtgMultiplayer;
using UnityEngine;
using State = EtgMultiplayer.BashelliskDeathMaterials.State;

// The VFX cutout schema acquires its shader through the engine cache; the offline stub resolves
// the same name on both ends, mirroring tests/BashelliskDeathResourcesTests.cs.
public static class ShaderCache
{
    private static readonly Dictionary<string, Shader> shaders = new Dictionary<string, Shader>();
    public static Shader Acquire(string name)
    {
        Shader shader;
        if (!shaders.TryGetValue(name, out shader)) shaders.Add(name, shader = new Shader { name = name });
        return shader;
    }
}

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
}

public class tk2dSpriteDefinition
{
    public enum PhysicsEngine { Physics3D, Physics2D }
    public enum ColliderType { None, Box }
    public int materialId;
    public Material material, materialInst;
    public PhysicsEngine physicsEngine;
    public ColliderType colliderType;
}
public class tk2dSpriteCollectionData : UnityEngine.Object
{
    public tk2dSpriteCollectionData inst;
    public Material[] materials, materialInsts;
    public tk2dSpriteDefinition[] spriteDefinitions;
    public tk2dSpriteCollectionData() { inst = this; }
}
public class SpriteRenderer { public Material sharedMaterial; }
public class tk2dBaseSprite : UnityEngine.Object
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public bool usesOverrideMaterial;
    public SpriteRenderer renderer = new SpriteRenderer();
}

public static partial class BashelliskDeathMaterialsTests
{
    private static int checks, failures;
    private static readonly string[] floats = { "_Perpendicular", "_Cutoff", "_EmissivePower", "_EmissiveColorPower",
        "_EmissiveGlowToggle", "_ValueMaximum", "_ValueMinimum", "_BurnAmount", "_RectangleAmount", "_CircleAmount" };
    private static void Check(bool value, string label) { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + label); } }
    private sealed class Fixture
    {
        public readonly Shader lit = new Shader { name = "Brave/LitCutoutUber" },
            single = new Shader { name = "Brave/Internal/SinglePassOutline" },
            cutout = new Shader { name = "tk2d/SpriteOutlineCutout" };
        public Material authored;
        public Fixture()
        {
            authored = new Material(lit) { mainTexture = new Texture() };
            authored.SetTexture("_PaletteTex", new Texture());
            authored.shaderKeywords = new[] { "BRIGHTNESS_CLAMP_ON", "EMISSIVE_OFF", "PALETTE_OFF", "TINTING_ON" };
        }
        public BashelliskDeathMaterials Module() { return new BashelliskDeathMaterials(authored, single, cutout); }
        public Material Source(byte kind)
        {
            var result = new Material(authored);
            result.shader = kind == 0 ? lit : kind == 1 ? single : cutout;
            if (kind != 0) result.shaderKeywords = kind == 1 ? new[] { "OUTLINE_ON" } : new string[0];
            return result;
        }
    }
    private static bool Throws(Action action) { try { action(); return false; } catch (InvalidOperationException) { return true; } }
    private static bool Reject(BashelliskDeathMaterials module, State state)
    {
        try { return !module.Apply(state) && module.Owned == null; }
        catch { return false; }
    }
    private sealed class BindingFixture
    {
        public readonly Fixture f = new Fixture();
        public readonly tk2dSpriteCollectionData source = new tk2dSpriteCollectionData { name = "admitted" };
        public readonly tk2dSpriteCollectionData platform = new tk2dSpriteCollectionData { name = "platform" };
        public BindingFixture()
        {
            source.inst = platform;
            platform.materials = new[] { f.authored, new Material(f.authored) };
            platform.materialInsts = new[] { new Material(platform.materials[0]), new Material(platform.materials[1]) };
            var loadedAtlas = new Texture();
            for (int i = 0; i < 2; i++)
            {
                platform.materials[i].name = "same material name";
                platform.materialInsts[i].mainTexture = loadedAtlas;
                platform.materialInsts[i].SetFloat("_EmissivePower", 10 + i);
            }
            platform.spriteDefinitions = new[] { Definition(0), Definition(1), Definition(0) };
        }
        public tk2dSpriteDefinition Definition(int id)
        {
            return new tk2dSpriteDefinition { materialId = id, material = platform.materials[id],
                materialInst = platform.materialInsts[id] };
        }
        public BashelliskDeathMaterials.SpriteBinding Bind(int id = 0)
        { return new BashelliskDeathMaterials.SpriteBinding(source, id, f.single, f.cutout); }
        public tk2dBaseSprite Sprite(int id = 0, byte kind = 0)
        {
            var runtime = new Material(platform.materialInsts[id]);
            runtime.shader = kind == 0 ? f.lit : kind == 1 ? f.single : f.cutout;
            if (kind != 0) runtime.shaderKeywords = kind == 1 ? new[] { "OUTLINE_ON" } : new string[0];
            return new tk2dBaseSprite { Collection = source, spriteId = id, usesOverrideMaterial = true,
                renderer = new SpriteRenderer { sharedMaterial = runtime } };
        }
    }
    private static bool RejectedBinding(BashelliskDeathMaterials.SpriteBinding binding,
        tk2dBaseSprite sprite, State destination)
    {
        try { return !binding.Capture(sprite, destination) && !binding.Apply(sprite.spriteId, new State()); }
        catch { return false; }
    }
    private static bool RejectConstructor(Action construct)
    {
        try { construct(); return false; }
        catch (InvalidOperationException) { return true; }
        catch { return false; }
    }
    private static void BindingCases()
    {
        for (int id = 0; id < 2; id++)
        {
            var f = new BindingFixture();
            using (var binding = f.Bind(id))
            {
                var sprite = f.Sprite(id); var state = new State();
                Check(binding.MaterialId == id && binding.Collection == f.platform, "binding identity " + id);
                Check(binding.Capture(sprite, state) && binding.Apply(id, state) && binding.Owned != null
                    && binding.Owned.GetFloat("_EmissivePower") == 10 + id, "binding exact table " + id);
                Check(binding.Owned != null && binding.Owned.mainTexture == f.platform.materialInsts[id].mainTexture
                    && binding.Owned.mainTexture != f.platform.materials[id].mainTexture, "binding platform atlas " + id);
                Check(!binding.Apply(1 - id, state), "binding wrong definition index " + id);
                var other = f.Sprite(1 - id);
                Check(!binding.Capture(other, state), "binding other table same atlas " + id);
                var original = sprite.renderer.sharedMaterial;
                for (byte kind = 1; kind <= 2; kind++)
                {
                    sprite = f.Sprite(id, kind);
                    Check(binding.Capture(sprite, state) && state.Kind == kind && binding.Apply(id, state)
                        && binding.Owned != null && binding.Owned.shader == sprite.renderer.sharedMaterial.shader,
                        "binding runtime outline " + id + ":" + kind);
                }
                sprite = f.Sprite(id);
                sprite.usesOverrideMaterial = false;
                Check(binding.Capture(sprite, state) && state.Kind == 0 && binding.Apply(id, state),
                    "binding outline back to lit " + id);
                var owned = binding.Owned;
                if (id == 0)
                {
                    sprite.spriteId = 2;
                    Check(binding.Capture(sprite, state) && binding.Apply(2, state) && binding.Owned == owned,
                        "binding animation same table");
                    f.source.name = "renamed source"; f.platform.materials[0].name = "renamed material";
                    Check(binding.Capture(sprite, state), "binding names not identity");
                }
                binding.Dispose(); binding.Dispose();
                Check(!ReferenceEquals(owned, null) && owned.destroyed && !original.destroyed
                    && !f.platform.materials[id].destroyed && !f.platform.materialInsts[id].destroyed
                    && !f.source.destroyed && !f.platform.destroyed, "binding dispose owned only " + id);
                Check(!binding.Capture(sprite, state) && !binding.Apply(id, state), "binding disposed " + id);
            }
        }
        Action<BindingFixture, tk2dBaseSprite>[] invalid = {
            (f,s) => f.source.inst = new tk2dSpriteCollectionData(),
            (f,s) => f.platform.materials[0] = new Material(f.platform.materials[0]),
            (f,s) => f.platform.materialInsts[0] = new Material(f.platform.materialInsts[0]),
            (f,s) => f.platform.spriteDefinitions[0].material = new Material(f.platform.materials[0]),
            (f,s) => f.platform.spriteDefinitions[0].materialInst = new Material(f.platform.materialInsts[0]),
            (f,s) => f.platform.spriteDefinitions[0].materialId = 1,
            (f,s) => f.platform.spriteDefinitions[0] = null,
            (f,s) => f.platform.spriteDefinitions = null,
            (f,s) => s.spriteId = -1,
            (f,s) => s.spriteId = f.platform.spriteDefinitions.Length,
            (f,s) => f.platform.materials = null,
            (f,s) => f.platform.materialInsts = null,
            (f,s) => f.platform.materials = new[] { f.platform.materials[0] },
            (f,s) => f.platform.materialInsts = new[] { f.platform.materialInsts[0] },
            (f,s) => UnityEngine.Object.Destroy(f.source),
            (f,s) => UnityEngine.Object.Destroy(f.platform),
            (f,s) => UnityEngine.Object.Destroy(f.platform.materials[0]),
            (f,s) => UnityEngine.Object.Destroy(f.platform.materialInsts[0]),
            (f,s) => { f.platform.spriteDefinitions[0].physicsEngine = tk2dSpriteDefinition.PhysicsEngine.Physics2D;
                f.platform.spriteDefinitions[0].colliderType = tk2dSpriteDefinition.ColliderType.Box; }
        };
        for (int i = 0; i < invalid.Length; i++)
        {
            var f = new BindingFixture();
            using (var binding = f.Bind())
            {
                var sprite = f.Sprite(); var state = new State();
                binding.Capture(sprite, state); binding.Apply(0, state); var owned = binding.Owned;
                invalid[i](f, sprite);
                Check(RejectedBinding(binding, sprite, state) && state.Floats[2] == 10
                    && binding.Owned == owned && owned != null && !owned.destroyed, "binding invalidated " + i);
            }
        }
        for (int i = 0; i < 4; i++)
        {
            var f = new BindingFixture();
            using (var binding = f.Bind())
            {
                var sprite = f.Sprite();
                if (i == 0) sprite.Collection = new tk2dSpriteCollectionData { name = f.source.name, inst = f.platform };
                if (i == 1) sprite.renderer = null;
                if (i == 2) UnityEngine.Object.Destroy(sprite);
                if (i == 3) sprite = null;
                Check(!binding.Capture(sprite, new State()), "binding source rejected " + i);
            }
        }
        Action<BindingFixture>[] constructors = {
            f => f.source.inst = null,
            f => f.platform.materials = null,
            f => f.platform.materialInsts = null,
            f => f.platform.materials = new Material[0],
            f => f.platform.materialInsts = new Material[1],
            f => f.platform.materials[0] = null,
            f => f.platform.materialInsts[0] = null,
            f => f.platform.materialInsts[0].shader = f.f.cutout
        };
        for (int i = 0; i < constructors.Length; i++)
        {
            var f = new BindingFixture(); constructors[i](f);
            Check(RejectConstructor(() => { using (f.Bind()) { } }), "binding constructor " + i);
        }
        var final = new BindingFixture();
        foreach (int id in new[] { -1, 2, 65536 })
            Check(RejectConstructor(() => { using (final.Bind(id)) { } }), "binding index bounds " + id);
        Check(RejectConstructor(() => new BashelliskDeathMaterials.SpriteBinding(null, 0, final.f.single, final.f.cutout)),
            "binding null collection");
        var shared = new BindingFixture();
        shared.platform.materialInsts = shared.platform.materials;
        shared.platform.spriteDefinitions = new[] { shared.Definition(0), shared.Definition(1) };
        using (var binding = shared.Bind())
        {
            var sprite = shared.Sprite(); var state = new State();
            Check(binding.Capture(sprite, state) && binding.Apply(0, state) && binding.Owned != null
                && binding.Owned != shared.platform.materials[0], "binding native shared material table");
            shared.platform.spriteDefinitions[0].physicsEngine = tk2dSpriteDefinition.PhysicsEngine.Physics2D;
            Check(binding.Capture(sprite, state), "binding noncolliding definition");
        }
        var bound = new BindingFixture();
        bound.platform.materials = new Material[65536]; bound.platform.materialInsts = new Material[65536];
        bound.platform.materials[0] = new Material(bound.f.authored);
        bound.platform.materialInsts[0] = bound.platform.materials[0];
        bound.platform.materials[65535] = bound.f.authored;
        bound.platform.materialInsts[65535] = bound.f.authored;
        bound.platform.spriteDefinitions = new[] { bound.Definition(65535) };
        using (var binding = bound.Bind(65535))
        {
            var sprite = new tk2dBaseSprite { Collection = bound.source,
                renderer = new SpriteRenderer { sharedMaterial = bound.f.authored } };
            var state = new State();
            Check(binding.MaterialId == 65535 && binding.Capture(sprite, state) && binding.Apply(0, state),
                "binding largest representable material index");
        }
        bound.platform.materials = Enumerable.Repeat(bound.f.authored, 65537).ToArray();
        bound.platform.materialInsts = bound.platform.materials;
        Check(RejectConstructor(() => { using (bound.Bind()) { } }), "binding oversized table");
        Check(RejectConstructor(() => { using (bound.Bind(65536)) { } }), "binding unrepresentable index");
    }
    private static void Cases()
    {
        var f = new Fixture();
        using (var module = f.Module())
        {
            var source = f.Source(0);
            for (int i = 0; i < floats.Length; i++) source.SetFloat(floats[i], i + 0.125f);
            source.SetColor("_OverrideColor", new Color(4, -1, 2, 0.375f));
            source.SetColor("_OutlineColor", new Color(7, 6, 5, 4));
            source.SetColor("_EmissiveColor", new Color(20, 19, 18, 17));
            source.SetTextureScale("_MainTex", new Vector2(-2, 3));
            source.SetTextureOffset("_MainTex", new Vector2(0.2f, -0.5f));
            source.SetTextureScale("_PaletteTex", new Vector2(4, -5));
            source.SetTextureOffset("_PaletteTex", new Vector2(6, 7));
            source.renderQueue = 2345;
            var state = new State();
            Check(module.Capture(source, state), "capture hit clone");
            Check(module.Apply(state) && module.Owned != source && module.Owned != f.authored, "owned material");
            for (int i = 0; i < floats.Length; i++)
                Check(module.Owned != null && module.Owned.GetFloat(floats[i]) == i + 0.125f, "float " + i);
            Check(module.Owned != null && module.Owned.GetColor("_OverrideColor").r == 4
                && module.Owned.GetColor("_OverrideColor").g == -1 && module.Owned.GetColor("_OverrideColor").a == 0.375f, "HDR hit color");
            Check(module.Owned != null && module.Owned.GetColor("_OutlineColor").r == 7
                && module.Owned.GetColor("_EmissiveColor").r == 20, "outline emissive colors");
            Check(module.Owned != null && module.Owned.GetTextureScale("_MainTex").x == -2
                && module.Owned.GetTextureOffset("_MainTex").y == -0.5f, "main UV");
            Check(module.Owned != null && module.Owned.GetTextureScale("_PaletteTex").y == -5
                && module.Owned.GetTextureOffset("_PaletteTex").x == 6, "palette UV");
            Check(module.Owned != null && module.Owned.renderQueue == 2345, "queue");
            Check(module.Owned != null && module.Owned.mainTexture == f.authored.mainTexture
                && module.Owned.GetTexture("_PaletteTex") == f.authored.GetTexture("_PaletteTex"), "authored textures");
            Check(f.authored.GetFloat("_Cutoff") == 0 && source.GetFloat("_Cutoff") == 1.125f, "source unchanged");
            var material = module.Owned;
            int writes = material == null ? 0 : material.keywordWrites;
            for (int i = 0; i < 50; i++) module.Apply(state);
            Check(module.Owned == material && material != null && material.keywordWrites == writes, "reuse unchanged keywords");
            source.shaderKeywords = new[] { "BRIGHTNESS_CLAMP_OFF", "EMISSIVE_ON" };
            module.Capture(source, state); module.Apply(state);
            Check(module.Owned != null && module.Owned.shaderKeywords.SequenceEqual(source.shaderKeywords), "complete keyword replacement");
            source.SetFloat("_Cutoff", float.NaN);
            Check(!module.Capture(source, state) && state.Floats[1] == 1.125f, "atomic capture failure");
            module.Dispose(); module.Dispose();
            Check(!ReferenceEquals(material, null) && material.destroyed, "dispose owned");
            Check(!source.destroyed && !f.authored.destroyed && !f.lit.destroyed, "dispose source untouched");
            Check(!module.Apply(state) && !module.Capture(source, state), "disposed closed");
        }
        for (byte kind = 1; kind <= 2; kind++)
        {
            f = new Fixture();
            using (var module = f.Module())
            {
                var source = f.Source(kind);
                source.SetFloat("_Perpendicular", 0.25f); source.SetFloat("_LuminanceCutoff", -3);
                source.SetFloat("_MaterialSourceIsSinglePassOutline", 0.4f); source.SetFloat("_InteriorToggle", 0.7f);
                source.SetVector("_AtlasData", new Vector4(-2, 3, 1, 1));
                source.SetColor("_OverrideColor", new Color(2, 3, 4, 0.5f));
                var state = new State();
                Check(module.Capture(source, state) && state.Kind == kind && module.Apply(state), "outline capture " + kind);
                Check(module.Owned != null && module.Owned.shader == source.shader
                    && module.Owned.GetFloat("_LuminanceCutoff") == -3
                    && module.Owned.GetColor("_OverrideColor").a == 0.5f, "outline parameters " + kind);
                if (kind == 1)
                    Check(module.Owned != null && module.Owned.GetVector("_AtlasData").x == -2
                        && module.Owned.GetVector("_AtlasData").w == 1
                        && module.Owned.GetFloat("_InteriorToggle") == 0.7f
                        && module.Owned.GetFloat("_MaterialSourceIsSinglePassOutline") == 0.4f, "single pass parameters");
                source = f.Source(0);
                module.Capture(source, state); module.Apply(state);
                Check(module.Owned != null && module.Owned.shader == f.lit
                    && module.Owned.shaderKeywords.SequenceEqual(source.shaderKeywords), "outline to lit " + kind);
            }
        }
        Action<Fixture, Material>[] invalid = {
            (a,s) => s.shader = new Shader { name = "Other" },
            (a,s) => s.shader = new Shader { name = a.lit.name },
            (a,s) => s.mainTexture = new Texture(),
            (a,s) => s.SetTexture("_PaletteTex", new Texture()),
            (a,s) => s.shaderKeywords = new[] { "UNLISTED" },
            (a,s) => s.shaderKeywords = new[] { "EMISSIVE_ON", "EMISSIVE_ON" },
            (a,s) => s.shaderKeywords = new[] { "EMISSIVE_ON", "EMISSIVE_OFF" },
            (a,s) => s.shaderKeywords = new[] { "OUTLINE_ON" },
            (a,s) => s.SetFloat("_Cutoff", float.PositiveInfinity),
            (a,s) => s.SetColor("_EmissiveColor", new Color(0, float.NaN, 0, 0)),
            (a,s) => s.SetTextureScale("_MainTex", new Vector2(float.NaN, 1)),
            (a,s) => s.SetTextureOffset("_PaletteTex", new Vector2(0, float.NegativeInfinity)),
            (a,s) => s.renderQueue = 5001,
            (a,s) => s.renderQueue = -2
        };
        for (int i = 0; i < invalid.Length; i++)
        {
            f = new Fixture();
            using (var module = f.Module())
            {
                var source = f.Source(0); invalid[i](f, source);
                Check(!module.Capture(source, new State()), "reject source " + i);
            }
        }
        Action<State>[] corrupt = {
            s => s.Kind = 3, s => s.Keywords = 1024, s => s.Keywords = 3,
            s => s.Atlas.w = 1, s => s.Floats[0] = float.NaN, s => s.Colors[2].b = float.NegativeInfinity,
            s => s.MainOffset.x = float.NaN, s => s.PaletteScale.y = float.PositiveInfinity,
            s => { s.Kind = 2; s.Keywords = 0; s.PaletteScale = new Vector2(); s.Floats[9] = 1; },
            s => { s.Kind = 2; s.Keywords = 0; s.PaletteScale = new Vector2(); s.Colors[1].a = 1; },
            s => { s.Kind = 1; s.Keywords = 512; s.PaletteScale = new Vector2(); s.Atlas.z = float.NaN; },
            s => { s.Kind = 2; s.Keywords = 0; },
            s => { s.Kind = 1; s.Keywords = 4; s.PaletteScale = new Vector2(); }
        };
        for (int i = 0; i < corrupt.Length; i++)
        {
            f = new Fixture();
            using (var module = f.Module())
            {
                var state = new State(); module.Capture(f.Source(0), state);
                corrupt[i](state);
                Check(Reject(module, state), "reject state " + i);
            }
        }
        for (int i = 0; i < 7; i++)
        {
            f = new Fixture();
            using (var module = f.Module())
            {
                var source = f.Source(0);
                if (i == 0) f.authored.shader = new Shader();
                if (i == 1) f.authored.mainTexture = new Texture();
                if (i == 2) f.authored.SetTexture("_PaletteTex", new Texture());
                if (i == 3) UnityEngine.Object.Destroy(f.authored);
                if (i == 4) UnityEngine.Object.Destroy(f.single);
                if (i == 5) UnityEngine.Object.Destroy(f.authored.mainTexture);
                if (i == 6) UnityEngine.Object.Destroy(f.authored.GetTexture("_PaletteTex"));
                Check(!module.Capture(source, new State()) && !module.Apply(new State()), "invalidated binding " + i);
            }
        }
        f = new Fixture();
        Check(Throws(() => new BashelliskDeathMaterials(null, f.single, f.cutout)), "constructor null");
        Check(Throws(() => new BashelliskDeathMaterials(f.authored, f.cutout, f.single)), "constructor shader names");
        Check(!BashelliskDeathMaterials.Valid(null), "null state");
        using (var module = f.Module())
        {
            var state = new State();
            Check(!module.Capture(null, state) && !module.Capture(f.authored, null), "null capture");
            module.Capture(f.Source(0), state); module.Apply(state);
            var before = module.Owned;
            state.Queue = 5001;
            Check(!module.Apply(state) && module.Owned == before
                && before != null && before.renderQueue == 2000, "invalid apply preserves displayed material");
        }
        f = new Fixture(); f.authored.SetTexture("_PaletteTex", null);
        using (var module = f.Module())
        {
            var source = f.Source(0); var state = new State();
            source.SetFloat("_Cutoff", BitConverter.ToSingle(BitConverter.GetBytes(1), 0));
            source.SetFloat("_BurnAmount", BitConverter.ToSingle(BitConverter.GetBytes(unchecked((int)0x80000000)), 0));
            Check(module.Capture(source, state) && module.Apply(state) && module.Owned != null
                && module.Owned.GetTexture("_PaletteTex") == null, "authored null palette");
            Check(module.Owned != null && BitConverter.ToInt32(BitConverter.GetBytes(module.Owned.GetFloat("_Cutoff")), 0) == 1
                && BitConverter.ToInt32(BitConverter.GetBytes(module.Owned.GetFloat("_BurnAmount")), 0) == unchecked((int)0x80000000),
                "float bits preserved");
        }
        f = new Fixture();
        using (var module = f.Module())
        {
            var state = new State(); module.Capture(f.Source(0), state);
            int count = Material.created.Count;
            Material.failSet = true;
            bool threw = Throws(() => module.Apply(state));
            Material.failSet = false;
            Check(threw && module.Owned == null && Material.created.Skip(count).All(m => m.destroyed), "upload exception cleanup");
            Check(!module.Apply(state), "upload exception closes");
        }
    }
    public static int Main()
    {
        try { Cases(); BindingCases(); WireCases(); CatalogCases(); }
        catch (Exception ex) { Console.WriteLine("UNEXPECTED " + ex); return 2; }
        Console.WriteLine("Bashellisk materials: " + checks + " checks, " + failures + " failures.");
        return failures == 0 ? 0 : 1;
    }
}
