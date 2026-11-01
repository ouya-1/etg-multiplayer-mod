using System;
using System.Linq;
using EtgMultiplayer;
using UnityEngine;

public static class BashelliskDeathMaterialIntegrationTests
{
    private static int checks, failures;
    private sealed class Peer : IDisposable
    {
        public readonly tk2dSpriteCollectionData collection = new tk2dSpriteCollectionData { name = "native-bashellisk" };
        public readonly tk2dSpriteCollectionData platform = new tk2dSpriteCollectionData { name = "platform" };
        public readonly Shader lit = new Shader { name = "Brave/LitCutoutUber" };
        public readonly Texture atlas = new Texture(), palette = new Texture();
        public readonly tk2dSprite source = new tk2dSprite();
        public readonly AIActor actor;
        public readonly BashelliskDeathResources resources;
        public readonly BashelliskDeathSampler sampler;
        public Peer(bool sparse = false)
        {
            collection.inst = platform;
            platform.materials = new[] { new Material(lit), new Material(lit) };
            platform.materialInsts = platform.materials.Select(m => new Material(m) { mainTexture = atlas }).ToArray();
            foreach (var m in platform.materialInsts) m.SetTexture("_PaletteTex", palette);
            platform.spriteDefinitions = Enumerable.Range(0, 2).Select(i => new tk2dSpriteDefinition {
                materialId = i, material = platform.materials[i], materialInst = platform.materialInsts[i] }).ToArray();
            if (sparse)
            {
                Array.Resize(ref platform.materials, 3);
                Array.Resize(ref platform.materialInsts, 3);
            }
            source.Collection = collection; source.renderer.sharedMaterial = platform.materialInsts[0];
            source.gameObject.components.Add(source);
            source.gameObject.components.Add(new tk2dClippedSprite { Collection = collection });
            source.gameObject.components.Add(new BashelliskHeadController());
            source.gameObject.components.Add(new BashelliskDeathController());
            actor = new AIActor { gameObject = source.gameObject };
            resources = new BashelliskDeathResources(actor);
            sampler = new BashelliskDeathSampler(resources.DeclaredParticles, resources.CaptureMaterial);
        }
        public tk2dBaseSprite Live(byte kind = 0, bool clipped = false, int id = 0)
        {
            var sprite = clipped ? (tk2dBaseSprite)new tk2dClippedSprite() : new tk2dSprite();
            sprite.Collection = collection; sprite.spriteId = id;
            sprite.renderer.sharedMaterial = new Material(platform.materialInsts[id]);
            var material = sprite.renderer.sharedMaterial;
            material.shader = kind == 0 ? lit : ShaderCache.Acquire(kind == 1
                ? "Brave/Internal/SinglePassOutline" : "tk2d/SpriteOutlineCutout");
            material.SetFloat("_Perpendicular", -2.75f);
            material.SetFloat("_EmissivePower", 12.5f);
            material.SetFloat("_LuminanceCutoff", 0.375f);
            material.SetColor("_OverrideColor", new Color(7.25f, -3.5f, 0.25f, 2));
            material.SetVector("_AtlasData", new Vector4(8, 16, 32, 64));
            material.SetTextureScale("_MainTex", new Vector2(-2, 3));
            material.SetTextureOffset("_MainTex", new Vector2(0.125f, -0.25f));
            material.shaderKeywords = kind == 0 ? new[] { "TINTING_ON", "EMISSIVE_ON" }
                : kind == 1 ? new[] { "OUTLINE_ON" } : new string[0];
            material.renderQueue = 2997;
            sprite.usesOverrideMaterial = true;
            sprite.IsPerpendicular = true; sprite.ignoresTiltworldDepth = true;
            sprite.SortingOrder = -17; sprite.renderer.sortingLayerID = 1234; sprite.gameObject.layer = 23;
            sprite.renderer.gameObject = sprite.gameObject;
            sprite.scale = new Vector3(1, 1, 1); sprite.transform.lossyScale = new Vector3(1, 1, 1);
            sprite.gameObject.components.Add(sprite); sprite.gameObject.components.Add(sprite.renderer);
            return sprite;
        }
        public BashelliskDeathWire.Frame Sample(params tk2dBaseSprite[] sprites)
        { return sampler.Sample(42, sprites.Select(s => s.gameObject), false); }
        public void Dispose() { resources.Dispose(); }
    }
    // A collection whose authored material really is the native VFX cutout shader, so the new
    // descriptor path is exercised against a valid binding instead of a mismatched Lit atlas.
    private sealed class VfxPeer : IDisposable
    {
        public readonly tk2dSpriteCollectionData collection = new tk2dSpriteCollectionData { name = "vfx-native" };
        public readonly tk2dSpriteCollectionData platform = new tk2dSpriteCollectionData { name = "vfx-platform" };
        public readonly BashelliskDeathResources resources;
        public VfxPeer(int secondShadow = 0)
        {
            collection.inst = platform;
            var shader = ShaderCache.Acquire(BashelliskDeathMaterials.VfxCutoutShaderName);
            var material = new Material(shader) { mainTexture = new Texture() };
            platform.materials = new[] { material };
            platform.materialInsts = new[] { new Material(material) };
            // Both table entries must carry the VFX shader BEFORE the catalog binds them; the
            // binding captures the authored shader identity at construction time.
            platform.materialInsts[0].shader = shader;
            platform.spriteDefinitions = new[] { new tk2dSpriteDefinition {
                materialId = 0, material = material, materialInst = platform.materialInsts[0] } };
            var source = new tk2dSprite { Collection = collection };
            source.renderer.sharedMaterial = platform.materialInsts[0];
            source.gameObject.layer = 22;
            source.renderer.sortingLayerID = 4321;
            source.SortingOrder = -17;
            // The authored source deliberately disagrees with the live sprite's tilt so the
            // runtime-presentation assertion cannot pass by inheriting the prefab value.
            source.ignoresTiltworldDepth = false;
            source.gameObject.components.Add(source);
            if (secondShadow != 0)
            {
                // #347 native85h: `shadow` / Shadow_Collection has more than one authored source.
                // A second, differently presented sprite under the same collection is enough to
                // reproduce the old "legacy capture candidate ambiguous" refusal.
                var shadow = new tk2dSprite { Collection = collection };
                shadow.renderer.sharedMaterial = platform.materialInsts[0];
                shadow.gameObject.layer = secondShadow == 2 ? 22 : 7;
                shadow.SortingOrder = secondShadow == 2 ? -17 : 2;
                shadow.ignoresTiltworldDepth = secondShadow == 2 && source.ignoresTiltworldDepth;
                shadow.renderer.sortingLayerID = 99;
                source.gameObject.components.Add(shadow);
            }
            source.gameObject.components.Add(new BashelliskHeadController());
            source.gameObject.components.Add(new BashelliskDeathController());
            resources = new BashelliskDeathResources(new AIActor { gameObject = source.gameObject });
        }
        public tk2dBaseSprite Live()
        {
            var sprite = new tk2dSprite { Collection = collection, spriteId = 0 };
            sprite.renderer.sharedMaterial = platform.materialInsts[0];
            sprite.gameObject.layer = 22;
            sprite.renderer.sortingLayerID = 4321;
            sprite.SortingOrder = -17;
            sprite.ignoresTiltworldDepth = true;
            sprite.scale = new Vector3(1, 1, 1);
            sprite.transform.lossyScale = new Vector3(1, 1, 1);
            sprite.renderer.gameObject = sprite.gameObject;
            sprite.gameObject.components.Add(sprite);
            sprite.gameObject.components.Add(sprite.renderer);
            return sprite;
        }
        public void Dispose() { resources.Dispose(); }
    }
    // #318/#332: a live black-phantom Bashellisk body sprite runs Brave/LitCutoutUberPhantom after
    // the native AIActor shader swap. The authored prefab entry stays plain Brave/LitCutoutUber and
    // the phantom material is authored at runtime (override), exactly as in the native window: the
    // real root carried gradient=0.75, contrast=1.3, _ApplyFade=1 and every non-main body sprite
    // _ApplyFade=0. Host and client keep separate atlases so a shared atlas cannot pass the test.
    private sealed class PhantomPeer : IDisposable
    {
        public readonly tk2dSpriteCollectionData collection = new tk2dSpriteCollectionData { name = "phantom-native" };
        public readonly tk2dSpriteCollectionData platform = new tk2dSpriteCollectionData { name = "phantom-platform" };
        public readonly Shader lit = new Shader { name = "Brave/LitCutoutUber" };
        public readonly Texture atlas = new Texture(), palette = new Texture();
        public readonly BashelliskDeathResources resources;
        public readonly BashelliskDeathSampler sampler;
        public PhantomPeer()
        {
            collection.inst = platform;
            var authored = new Material(lit) { mainTexture = atlas };
            platform.materials = new[] { authored };
            platform.materialInsts = new[] { new Material(authored) };
            platform.spriteDefinitions = new[] { new tk2dSpriteDefinition {
                materialId = 0, material = platform.materials[0], materialInst = platform.materialInsts[0] } };
            // The catalog's capture-compare requires the platform instance to carry the authored
            // palette texture; the phantom shader itself still ignores it.
            platform.materialInsts[0].SetTexture("_PaletteTex", palette);
            var source = new tk2dSprite { Collection = collection };
            source.renderer.sharedMaterial = platform.materialInsts[0];
            source.gameObject.layer = 22;
            source.renderer.sortingLayerID = 555;
            source.SortingOrder = 3;
            source.usesOverrideMaterial = false;
            source.gameObject.components.Add(source);
            source.gameObject.components.Add(new BashelliskHeadController());
            source.gameObject.components.Add(new BashelliskDeathController());
            resources = new BashelliskDeathResources(new AIActor { gameObject = source.gameObject });
            sampler = new BashelliskDeathSampler(resources.DeclaredParticles, resources.CaptureMaterial, true,
                resources.CaptureMaterial);
        }
        // override=false keeps the authored (prefab) material; override=true is the runtime phantom
        // material the native shader swap installs on the live renderer.
        public tk2dBaseSprite Live(float fade, bool phantom = true)
        {
            var sprite = new tk2dSprite { Collection = collection, spriteId = 0 };
            sprite.renderer.sharedMaterial = new Material(platform.materialInsts[0]);
            var material = sprite.renderer.sharedMaterial;
            material.mainTexture = atlas;
            material.SetTexture("_PaletteTex", palette);
            if (phantom) material.shader = ShaderCache.Acquire(BashelliskDeathMaterials.PhantomShaderName);
            material.SetFloat("_Perpendicular", -2.75f);
            material.SetFloat("_PhantomGradientScale", 0.75f);
            material.SetFloat("_PhantomContrastPower", 1.3f);
            material.SetFloat("_ApplyFade", fade);
            material.SetColor("_OverrideColor", new Color(3.5f, -1.25f, 0.5f, 1.5f));
            material.SetTextureScale("_MainTex", new Vector2(2, -1));
            material.SetTextureOffset("_MainTex", new Vector2(-0.25f, 0.75f));
            material.shaderKeywords = new[] { "TINTING_ON", "EMISSIVE_ON" };
            material.renderQueue = 2997;
            sprite.usesOverrideMaterial = true;
            sprite.IsPerpendicular = true;
            sprite.gameObject.layer = 22;
            sprite.renderer.sortingLayerID = 555;
            sprite.SortingOrder = 3;
            sprite.scale = new Vector3(1, 1, 1);
            sprite.transform.lossyScale = new Vector3(1, 1, 1);
            sprite.renderer.gameObject = sprite.gameObject;
            sprite.gameObject.components.Add(sprite);
            sprite.gameObject.components.Add(sprite.renderer);
            return sprite;
        }
        public BashelliskDeathWire.Frame Sample(params tk2dBaseSprite[] sprites)
        { return sampler.Sample(42, sprites.Select(s => s.gameObject).ToList(), false); }
        public void Dispose() { resources.Dispose(); }
    }
    private static BashelliskDeathWire.Frame RoundTrip(BashelliskDeathWire.Frame frame)
    {
        var assembly = new BashelliskDeathWire.Assembler(42);
        BashelliskDeathWire.Frame result = null;
        foreach (var packet in BashelliskDeathWire.Encode(frame, WireProtocol.Revision).Reverse())
            result = assembly.Accept(packet, WireProtocol.Revision) ?? result;
        return result;
    }
    private static tk2dBaseSprite Drawn(ushort id = 0)
    {
        return GameObject.created.Where(g => !g.destroyed && g.name == "EtgmBashelliskDeath_42_" + id)
            .Select(g => g.GetComponent<tk2dBaseSprite>()).LastOrDefault();
    }
    private static bool Reject(Action action)
    {
        try { action(); return false; }
        catch (InvalidOperationException) { return true; }
    }
    private static void Case(string label, Func<bool> test)
    {
        checks++;
        try { if (test()) return; }
        catch (InvalidOperationException error) { Console.WriteLine("DETAIL " + label + ": " + error.Message); }
        catch (Exception error) { Console.WriteLine("UNEXPECTED " + label + ": " + error.GetType().Name + " " + error.Message + " | " + error.StackTrace); }
        failures++; Console.WriteLine("FAIL " + label);
    }
    private static bool PeerCase(int mode, byte kind, bool sparse = false)
    {
        using (var host = new Peer(sparse))
        using (var client = new Peer(sparse))
        using (var view = new BashelliskDeathVisual(42, client.resources))
        {
            var live = host.Live(kind);
            var frame = RoundTrip(host.Sample(live));
            var descriptor = frame.Parts[0].Material;
            view.Apply(frame);
            var sprite = Drawn();
            var owned = sprite.renderer.sharedMaterial;
            switch (mode)
            {
                case 0: return descriptor != null && descriptor.Kind == kind && frame.Parts[0].Flags == 25;
                case 1: return owned != host.platform.materialInsts[0] && owned != client.platform.materialInsts[0]
                    && owned.mainTexture == client.atlas && owned.mainTexture != host.atlas;
                case 2: return owned.GetColor("_OverrideColor").r == 7.25f && owned.GetColor("_OverrideColor").g == -3.5f;
                case 3: return owned.GetFloat("_Perpendicular") == -2.75f;
                case 4: return owned.renderQueue == 2997 && sprite.gameObject.layer == 23
                    && sprite.renderer.sortingLayerID == 1234 && sprite.SortingOrder == -17 && sprite.ignoresTiltworldDepth;
                case 5: return sprite.OverrideMaterialMode == tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX;
                case 6: return owned.GetTextureScale("_MainTex").x == -2 && owned.GetTextureOffset("_MainTex").y == -0.25f;
                case 7: return kind == 0 ? owned.shader == client.lit && owned.GetTexture("_PaletteTex") == client.palette
                    : owned.shader == ShaderCache.Acquire(kind == 1
                        ? "Brave/Internal/SinglePassOutline" : "tk2d/SpriteOutlineCutout");
                case 8: return kind != 1 || owned.GetVector("_AtlasData").w == 64;
                case 9: return owned.shaderKeywords.SequenceEqual(live.renderer.sharedMaterial.shaderKeywords.OrderBy(k =>
                    k == "EMISSIVE_ON" ? 0 : 1));
                case 10:
                    live.renderer.sharedMaterial.SetColor("_OverrideColor", new Color(9, 1, 2, 1));
                    view.Apply(RoundTrip(host.Sample(live)));
                    return Drawn() == sprite && sprite.renderer.sharedMaterial == owned
                        && owned.GetColor("_OverrideColor").r == 9;
                case 11:
                    view.Apply(new BashelliskDeathWire.Frame { Enemy = 42, Sequence = 2, Parts = new BashelliskDeathWire.Part[0] });
                    return owned.destroyed && sprite.gameObject.destroyed;
                case 12:
                    view.Apply(new BashelliskDeathWire.Frame { Enemy = 42, Sequence = 2, Ended = true,
                        Parts = new BashelliskDeathWire.Part[0] });
                    return owned.destroyed && sprite.gameObject.destroyed && !view.Apply(frame)
                        && !client.platform.materialInsts[0].destroyed;
                case 13:
                    var next = RoundTrip(host.Sample(live));
                    next.Parts[0].Sprite = 1; next.Parts[0].Material.MaterialId = 1;
                    view.Apply(next);
                    return owned.destroyed && Drawn().renderer.sharedMaterial != owned
                        && !Drawn().renderer.sharedMaterial.destroyed;
                case 14:
                    var clipped = RoundTrip(host.Sample(live)); clipped.Parts[0].Kind = BashelliskDeathWire.KindClippedSprite;
                    view.Apply(clipped);
                    return sprite.gameObject.destroyed && owned.destroyed && Drawn() is tk2dClippedSprite;
                case 15:
                    var second = host.Live(kind); second.renderer.sharedMaterial.SetColor("_OverrideColor", new Color(22, 0, 0, 1));
                    view.Apply(RoundTrip(host.Sample(live, second)));
                    return Drawn(0).renderer.sharedMaterial == owned && Drawn(1).renderer.sharedMaterial != owned
                        && owned.GetColor("_OverrideColor").r == 7.25f
                        && Drawn(1).renderer.sharedMaterial.GetColor("_OverrideColor").r == 22;
                case 16:
                    var stale = RoundTrip(host.Sample(live)); stale.Sequence = 1;
                    stale.Parts[0].Material.Values[22] = 99;
                    return !view.Apply(stale) && owned.GetColor("_OverrideColor").r == 7.25f;
                case 17:
                    var bad = RoundTrip(host.Sample(live)); bad.Parts[0].Material.Values[22] = float.NaN;
                    return !view.Apply(bad) && !owned.destroyed && owned.GetColor("_OverrideColor").r == 7.25f;
                case 18:
                    var foreign = RoundTrip(host.Sample(live)); foreign.Enemy = 41;
                    return !view.Apply(foreign) && !owned.destroyed;
                case 19:
                    var invalid = RoundTrip(host.Sample(live)); invalid.Parts[0].Material.MaterialId = 1;
                    return Reject(() => view.Apply(invalid)) && owned.destroyed && sprite.gameObject.destroyed;
                case 20:
                    client.platform.materialInsts[0] = new Material(client.platform.materialInsts[0]);
                    return Reject(() => view.Apply(RoundTrip(host.Sample(live)))) && owned.destroyed;
                case 21:
                    Material.failSet = true;
                    try { return Reject(() => view.Apply(RoundTrip(host.Sample(live)))) && owned.destroyed
                        && sprite.gameObject.destroyed && !client.platform.materialInsts[0].destroyed; }
                    finally { Material.failSet = false; }
                case 22: return client.platform.materialInsts[0].GetFloat("_Perpendicular") == 0
                    && client.platform.materialInsts[0].GetColor("_OverrideColor").r == 0
                    && client.platform.materialInsts[0].mainTexture == client.atlas
                    && live.renderer.sharedMaterial.GetFloat("_Perpendicular") == -2.75f;
                case 23:
                    var changed = RoundTrip(host.Sample(host.Live((byte)((kind + 1) % 3))));
                    changed.Parts[0].Id = 0;
                    view.Apply(changed);
                    return Drawn().renderer.sharedMaterial == owned && owned.shader != live.renderer.sharedMaterial.shader
                        && owned.shaderKeywords.Length == (kind == 0 ? 1 : kind == 1 ? 0 : 2);
                default: return false;
            }
        }
    }
    // #318/#332 phantom descriptor: real sampler -> wire assembler -> visual, host and client each
    // with their own atlas. The authored platform entry is ordinary Lit (override=false); the live
    // sprite carries the runtime phantom material (override=true), so only the descriptor can carry
    // the shader and the four phantom scalars.
    private static bool PhantomCase(int mode)
    {
        using (var host = new PhantomPeer())
        using (var client = new PhantomPeer())
        using (var view = new BashelliskDeathVisual(42, client.resources))
        {
            // The real root and every non-main body sprite differ in _ApplyFade; keep them different
            // so a shared or defaulted value cannot satisfy both assertions.
            var root = host.Live(fade: 1f);
            var body = host.Live(fade: 0f);
            var frame = RoundTrip(host.Sample(root, body));
            if (frame == null || frame.Parts.Length != 2) return false;
            var descriptor = frame.Parts[0].Material;
            if (descriptor == null || frame.Parts[1].Material == null) return false;
            var bodyDescriptor = frame.Parts[1].Material;
            switch (mode)
            {
                case 0:
                    // Kind 4 is a phantom descriptor, never silently re-encoded as Lit (0) or VFX (3).
                    return descriptor.Kind == BashelliskDeathMaterials.Phantom
                        && bodyDescriptor.Kind == BashelliskDeathMaterials.Phantom
                        && descriptor.Kind != BashelliskDeathMaterials.Lit
                        && descriptor.Kind != BashelliskDeathMaterials.VfxCutout;
                case 1:
                    // Four scalars in wire-slot order: _Perpendicular, gradient, contrast, _ApplyFade.
                    return descriptor.Values[12] == -2.75f && descriptor.Values[13] == 0.75f
                        && descriptor.Values[14] == 1.3f && descriptor.Values[15] == 1f;
                case 2:
                    return bodyDescriptor.Values[15] == 0f && descriptor.Values[15] == 1f;
                case 3:
                    // Ordinary Lit placement: main UV in the common slots, palette/atlas unused.
                    return descriptor.Values[0] == 2f && descriptor.Values[1] == -1f
                        && descriptor.Values[2] == -0.25f && descriptor.Values[3] == 0.75f
                        && descriptor.Values[4] == 0f && descriptor.Values[5] == 0f
                        && descriptor.Values[6] == 0f && descriptor.Values[7] == 0f
                        && descriptor.Values[8] == 0f && descriptor.Values[9] == 0f
                        && descriptor.Values[10] == 0f && descriptor.Values[11] == 0f
                        && descriptor.Queue == 2997;
                case 4:
                    // Ordinary Lit keywords ride the same mask; palette/atlas slots stay at zero.
                    return descriptor.Keywords == (ushort)((1 << 7) | (1 << 3))
                        && descriptor.Values[16] == 0f && descriptor.Values[17] == 0f
                        && descriptor.Values[18] == 0f && descriptor.Values[19] == 0f
                        && descriptor.Values[20] == 0f && descriptor.Values[21] == 0f
                        && descriptor.Values[26] == 0f;
                case 5:
                    // _OverrideColor is carried for kind 4 (palette/atlas stay unused).
                    return descriptor.Values[22] == 3.5f && descriptor.Values[23] == -1.25f
                        && descriptor.Values[24] == 0.5f && descriptor.Values[25] == 1.5f
                        && bodyDescriptor.Values[22] == 3.5f;
                case 6:
                    if (!view.Apply(frame)) return false;
                    var drawn = Drawn(0);
                    if (drawn == null) return false;
                    var owned = drawn.renderer.sharedMaterial;
                    return owned != null && owned.shader != null
                        && owned.shader.name == BashelliskDeathMaterials.PhantomShaderName
                        && owned.shader == ShaderCache.Acquire(BashelliskDeathMaterials.PhantomShaderName);
                case 7:
                    if (!view.Apply(frame)) return false;
                    var material = Drawn(0).renderer.sharedMaterial;
                    return material.GetFloat("_Perpendicular") == -2.75f
                        && material.GetFloat("_PhantomGradientScale") == 0.75f
                        && material.GetFloat("_PhantomContrastPower") == 1.3f
                        && material.GetFloat("_ApplyFade") == 1f
                        && Drawn(1).renderer.sharedMaterial.GetFloat("_ApplyFade") == 0f;
                case 8:
                    if (!view.Apply(frame)) return false;
                    var texture = Drawn(0).renderer.sharedMaterial.mainTexture;
                    return texture == client.atlas && texture != host.atlas
                        && Drawn(1).renderer.sharedMaterial.mainTexture == client.atlas;
                case 9:
                    if (!view.Apply(frame)) return false;
                    var color = Drawn(0).renderer.sharedMaterial.GetColor("_OverrideColor");
                    var scale = Drawn(0).renderer.sharedMaterial.GetTextureScale("_MainTex");
                    var offset = Drawn(0).renderer.sharedMaterial.GetTextureOffset("_MainTex");
                    return color.r == 3.5f && color.g == -1.25f && color.b == 0.5f && color.a == 1.5f
                        && scale.x == 2f && scale.y == -1f && offset.x == -0.25f && offset.y == 0.75f
                        && Drawn(0).renderer.sharedMaterial.renderQueue == 2997;
                case 10:
                    if (!view.Apply(frame)) return false;
                    var keywords = Drawn(0).renderer.sharedMaterial.shaderKeywords;
                    return keywords.Length == 2 && keywords.Contains("TINTING_ON")
                        && keywords.Contains("EMISSIVE_ON");
                case 11:
                    // Same part id, advancing frame: the phantom scalars update in place and the
                    // visual reuses its owned material. The sprite objects stay the same so the
                    // sampler keeps assigning ids 0/1.
                    if (!view.Apply(frame)) return false;
                    var ownedBefore = Drawn(0).renderer.sharedMaterial;
                    root.renderer.sharedMaterial.SetFloat("_ApplyFade", 0f);
                    root.renderer.sharedMaterial.SetFloat("_PhantomGradientScale", 0.4f);
                    root.renderer.sharedMaterial.SetFloat("_PhantomContrastPower", 2f);
                    if (!view.Apply(RoundTrip(host.Sample(root, body)))) return false;
                    var after = Drawn(0).renderer.sharedMaterial;
                    return after == ownedBefore && after.GetFloat("_ApplyFade") == 0f
                        && after.GetFloat("_PhantomGradientScale") == 0.4f
                        && after.GetFloat("_PhantomContrastPower") == 2f
                        && after.shader.name == BashelliskDeathMaterials.PhantomShaderName
                        && Drawn(1).renderer.sharedMaterial.GetFloat("_ApplyFade") == 0f;
                case 12:
                    // Phantom -> Lit on the same part must restore the real Lit shader and palette,
                    // not keep the phantom shader the previous frame installed.
                    if (!view.Apply(frame)) return false;
                    var ownedPhantom = Drawn(0).renderer.sharedMaterial;
                    root.renderer.sharedMaterial.shader = host.lit;
                    if (!view.Apply(RoundTrip(host.Sample(root, body)))) return false;
                    var litOwned = Drawn(0).renderer.sharedMaterial;
                    return litOwned == ownedPhantom
                        && litOwned.shader == client.lit
                        && litOwned.GetTexture("_PaletteTex") == client.palette
                        && litOwned.GetTextureScale("_MainTex").x == 2f;
                case 13:
                    // Lit -> phantom is the reverse direction on an already-Lit material.
                    root.renderer.sharedMaterial.shader = host.lit;
                    if (!view.Apply(RoundTrip(host.Sample(root, body)))) return false;
                    var litStart = Drawn(0).renderer.sharedMaterial;
                    if (litStart.shader != client.lit) return false;
                    root.renderer.sharedMaterial.shader = ShaderCache.Acquire(BashelliskDeathMaterials.PhantomShaderName);
                    if (!view.Apply(RoundTrip(host.Sample(root, body)))) return false;
                    var phantomAgain = Drawn(0).renderer.sharedMaterial;
                    return phantomAgain == litStart
                        && phantomAgain.shader.name == BashelliskDeathMaterials.PhantomShaderName
                        && phantomAgain.GetFloat("_PhantomGradientScale") == 0.75f
                        && phantomAgain.GetFloat("_ApplyFade") == 1f;
                case 14:
                    // Terminal retirement releases the owned phantom material, not the platform one.
                    if (!view.Apply(frame)) return false;
                    var retired = Drawn(0).renderer.sharedMaterial;
                    var retiredSprite = Drawn(0);
                    view.Apply(new BashelliskDeathWire.Frame { Enemy = 42, Sequence = frame.Sequence + 1,
                        Ended = true, Parts = new BashelliskDeathWire.Part[0] });
                    return retired.destroyed && retiredSprite.gameObject.destroyed
                        && !client.platform.materialInsts[0].destroyed;
                case 15:
                    // The authored prefab stays outside the descriptor (override=false, plain Lit)
                    // while the live phantom sample is override=true and becomes kind 4. Sampling the
                    // same sprites keeps the ids stable, so the flags below describe parts 0/1.
                    if (descriptor.Kind != BashelliskDeathMaterials.Phantom) return false;
                    root.renderer.sharedMaterial.shader = host.lit;
                    var authoredState = host.resources.CaptureMaterial(root);
                    return authoredState != null && authoredState.Kind == BashelliskDeathMaterials.Lit
                        && frame.Parts[0].Flags == (byte)(1 | 8 | 16 | BashelliskDeathWire.FlagRuntimePresentation)
                        && frame.Parts[1].Flags == (byte)(1 | 8 | 16 | BashelliskDeathWire.FlagRuntimePresentation);
                default:
                    return false;
            }
        }
    }
    public static int Main()
    {
        for (byte kind = 0; kind < 3; kind++)
            for (int mode = 0; mode < 24; mode++)
            {
                byte k = kind; int m = mode;
                Case("peer " + kind + "/" + mode, () => PeerCase(m, k));
            }
        for (byte kind = 0; kind < 3; kind++)
            foreach (int mode in new[] { 1, 11, 12 })
            {
                byte k = kind; int m = mode;
                Case("sparse peer " + kind + "/" + mode, () => PeerCase(m, k, true));
            }
        for (int mode = 0; mode < 16; mode++)
        {
            int m = mode;
            Case("phantom " + mode, () => PhantomCase(m));
        }
        Case("sparse capture never falls back for selected hole", () => {
            using (var host = new Peer(true))
            {
                var live = host.Live();
                host.platform.spriteDefinitions[0] = new tk2dSpriteDefinition { materialId = 2 };
                return Reject(() => host.Sample(live));
            }
        });
        Case("sparse descriptor preflight rejects hole without allocation", () => {
            using (var host = new Peer(true))
            using (var client = new Peer(true))
            using (var view = new BashelliskDeathVisual(42, client.resources))
            {
                var frame = RoundTrip(host.Sample(host.Live()));
                if (frame.Parts[0].Material == null) return false;
                frame.Parts[0].Material.MaterialId = 2;
                int count = Material.created.Count, objects = GameObject.created.Count;
                return Reject(() => view.Apply(frame)) && Material.created.Count == count
                    && GameObject.created.Count == objects;
            }
        });
        for (int mutation = 0; mutation < 10; mutation++)
        {
            int change = mutation;
            Case("capture rejects " + change, () => {
                using (var host = new Peer())
                {
                    var live = host.Live();
                    switch (change)
                    {
                        case 0: live.Collection = new tk2dSpriteCollectionData { name = host.collection.name,
                            inst = host.platform }; break;
                        case 1: live.renderer.sharedMaterial.shader = new Shader { name = host.lit.name }; break;
                        case 2: live.renderer.sharedMaterial.mainTexture = new Texture(); break;
                        case 3: live.renderer.sharedMaterial.SetColor("_OverrideColor", new Color(float.NaN, 0, 0, 0)); break;
                        case 4: host.platform.spriteDefinitions[0].materialId = 1; break;
                        case 5: host.platform.materialInsts[0] = new Material(host.platform.materialInsts[0]); break;
                        case 6: host.platform.spriteDefinitions[0].physicsEngine = tk2dSpriteDefinition.PhysicsEngine.Physics2D;
                            host.platform.spriteDefinitions[0].colliderType = tk2dSpriteDefinition.ColliderType.Box; break;
                        case 7: live.gameObject.layer = 32; break;
                        case 8: host.resources.Dispose(); break;
                        case 9: host.collection.inst = new tk2dSpriteCollectionData(); break;
                    }
                    return Reject(() => host.Sample(live));
                }
            });
        }
        Case("late descriptor preflight allocates nothing", () => {
            using (var host = new Peer())
            using (var client = new Peer())
            using (var view = new BashelliskDeathVisual(42, client.resources))
            {
                var frame = RoundTrip(host.Sample(host.Live(), host.Live(), host.Live(), host.Live(), host.Live()));
                if (frame.Parts[4].Material == null) return false;
                frame.Parts[4].Material.MaterialId = 1;
                int count = Material.created.Count, objects = GameObject.created.Count;
                return Reject(() => view.Apply(frame)) && Material.created.Count == count && GameObject.created.Count == objects;
            }
        });
        Case("capture descriptor owns prior frame", () => {
            using (var host = new Peer())
            {
                var live = host.Live();
                var a = host.Sample(live);
                live.renderer.sharedMaterial.SetColor("_OverrideColor", new Color(99, 0, 0, 1));
                var b = host.Sample(live);
                return a.Parts[0].Material != null && b.Parts[0].Material != null
                    && a.Parts[0].Material.Values[22] == 7.25f && b.Parts[0].Material.Values[22] == 99;
            }
        });
        Case("capture never creates owned materials", () => {
            using (var host = new Peer())
            {
                var live = host.Live();
                int count = Material.created.Count;
                host.Sample(live); host.Sample(live); host.resources.Dispose();
                return Material.created.Count == count && !live.renderer.sharedMaterial.destroyed
                    && !host.platform.materialInsts[0].destroyed;
            }
        });
        Case("legacy override clone protects borrowed material", () => {
            var source = new tk2dSprite { Collection = new tk2dSpriteCollectionData { name = "legacy" },
                usesOverrideMaterial = true };
            var borrowed = source.renderer.sharedMaterial = new Material(new Shader()) { mainTexture = new Texture() };
            var atlas = borrowed.mainTexture;
            source.gameObject.components.Add(source); source.gameObject.components.Add(new BashelliskHeadController());
            source.gameObject.components.Add(new BashelliskDeathController());
            using (var resources = new BashelliskDeathResources(new AIActor { gameObject = source.gameObject }))
            using (var view = new BashelliskDeathVisual(42, resources))
            {
                view.Apply(new BashelliskDeathWire.Frame { Enemy = 42, Sequence = 1, Parts = new[] {
                    new BashelliskDeathWire.Part { Collection = BossChildrenWire.Key("legacy"), Flags = 25 } } });
                var owned = Drawn().renderer.sharedMaterial;
                view.Dispose();
                return owned != borrowed && owned.destroyed && !borrowed.destroyed && borrowed.mainTexture == atlas
                    && borrowed.GetFloat("_Perpendicular") == 0;
            }
        });
        // #347 (native evidence, #85 window): the failing part was
        // VFX_Shelleton_Death(Clone)003 / VFX_Enemy_Collection id=75 using
        // Brave/LitTk2dCustomFalloffTiltedCutout. No descriptor covered that shader, so the host
        // threw and the capture tick dropped the WHOLE death stream. The VFX schema now describes
        // exactly that shader; these cases build a small collection that really uses it.
        for (int mode = 0; mode < 3; mode++)
        {
            int change = mode;
            Case("legacy capture " + mode, () => {
                using (var host = new VfxPeer())
                using (var view = new BashelliskDeathVisual(42, host.resources))
                {
                    var live = host.Live();
                    live.usesOverrideMaterial = false;
                    if (change == 1) live.renderer.sharedMaterial = new Material(live.renderer.sharedMaterial);
                    if (change == 2) live.renderer.sortingLayerID = 48;
                    var state = host.resources.CaptureMaterial(live);
                    if (state == null || state.Kind != BashelliskDeathMaterials.VfxCutout) return false;
                    if (change == 2 && state.SortingLayer != 48) return false;
                    // The descriptor carries the runtime material and sorting; the peer must draw
                    // the CURRENT values rather than the authored defaults.
                    var part = new BashelliskDeathWire.Part { Id = 0,
                        Collection = BossChildrenWire.Key("vfx-native"), Sprite = 0, Flags = 1,
                        Material = state, HasPresentation = true,
                        SortingLayer = state.SortingLayer, SortingOrder = checked((short)state.SortingOrder),
                        IgnoreTilt = state.IgnoreTilt };
                    part.Flags |= BashelliskDeathWire.FlagRuntimePresentation;
                    var decoded = RoundTrip(new BashelliskDeathWire.Frame { Enemy = 42, Sequence = 1,
                        Parts = new[] { part } });
                    // The VFX schema must actually be used: falling back to a descriptor-free
                    // legacy part would silently lose the runtime material again.
                    if (decoded == null || decoded.Parts[0].Material == null
                        || decoded.Parts[0].Material.Kind != BashelliskDeathMaterials.VfxCutout) return false;
                    if (!view.Apply(decoded)) return false;
                    var drawn = Drawn();
                    if (drawn == null) return false;
                    if (drawn.renderer.sortingLayerID != (change == 2 ? 48 : 4321)) return false;
                    if (drawn.OverrideMaterialMode == tk2dBaseSprite.SpriteMaterialOverrideMode.NONE) return false;
                    // Runtime tilt is part of the same channel and must not fall back to the
                    // authored value (VfxPeer's live sprite sets ignoresTiltworldDepth below).
                    if (!live.ignoresTiltworldDepth) return false;   // fixture precondition
                    if (!drawn.ignoresTiltworldDepth) return false;    // runtime value, not prefab false
                    if (change != 2) return true;
                    // A descriptor-free part is the case where the peer can ONLY get the runtime
                    // sorting from the presentation channel; without it the authored value wins.
                    var bare = new BashelliskDeathWire.Part { Id = 0,
                        Collection = BossChildrenWire.Key("vfx-native"), Sprite = 0, Flags = 1,
                        HasPresentation = true, SortingLayer = 48, SortingOrder = -17, IgnoreTilt = true };
                    bare.Flags |= BashelliskDeathWire.FlagRuntimePresentation;
                    if (!view.Apply(new BashelliskDeathWire.Frame { Enemy = 42, Sequence = 2,
                        Parts = new[] { bare } })) return false;
                    // Descriptor-free: only the presentation channel can supply these values.
                    return Drawn().renderer.sortingLayerID == 48 && Drawn().ignoresTiltworldDepth;
                }
            });
        }
        // A runtime state that matches a different declared candidate must not be compared against
        // the first one: the descriptor path is what carries it, and the peer draws it.
        Case("legacy capture selects the matching authored candidate", () => {
            using (var host = new VfxPeer())
            {
                var live = host.Live();
                live.usesOverrideMaterial = false;
                live.gameObject.layer = 22; live.renderer.sortingLayerID = -1981987969;
                var state = host.resources.CaptureMaterial(live);
                return state != null && state.Layer == 22 && state.SortingLayer == -1981987969;
            }
        });
        // #347 native window native85h: a dying segment's `shadow` (Shadow_Collection id=17,
        // Brave/LitTk2dCustomFalloffTintableTilted, override=0) has no catalog descriptor AND
        // several authored sources. Capture threw "legacy capture candidate ambiguous" and the
        // whole death stream was dropped even though the part already carried runtime presentation.
        Case("shadow candidates resolve with runtime presentation", () => {
            using (var host = new VfxPeer(1))
            using (var view = new BashelliskDeathVisual(42, host.resources))
            {
                var live = host.Live();
                live.usesOverrideMaterial = false;
                // Out-of-catalog shader => the legacy path is mandatory, as for the real shadow.
                live.renderer.sharedMaterial = new Material(new Shader {
                    name = "Brave/LitTk2dCustomFalloffTintableTilted" }) { mainTexture = new Texture() };
                live.SortingOrder = 2; live.renderer.sortingLayerID = -1981987969;
                live.gameObject.layer = 22; live.ignoresTiltworldDepth = true;
                var sampler = new BashelliskDeathSampler(host.resources.DeclaredParticles,
                    host.resources.CaptureMaterial, true, host.resources.CaptureMaterial);
                var decoded = RoundTrip(sampler.Sample(42, new[] { live.gameObject }, false));
                if (decoded == null || decoded.Parts.Length != 1) return false;
                var part = decoded.Parts[0];
                if (part.Material != null || !part.HasPresentation || part.Layer != 22) return false;
                if (!view.Apply(decoded)) return false;
                var drawn = Drawn();
                if (drawn == null) return false;
                // The peer must draw the LIVE presentation, not either authored shadow's values.
                return drawn.renderer.sortingLayerID == -1981987969
                    && drawn.SortingOrder == 2 && drawn.gameObject.layer == 22
                    && drawn.ignoresTiltworldDepth;
            }
        });
        // Independent review: the peer's no-presentation ambiguity check must include the
        // renderer sorting layer, not only layer/order/tilt. These two authored sources differ
        // ONLY there, so the old ResolveCore silently picked the last prefab.
        Case("legacy peer refuses sorting-layer-only ambiguity", () => {
            using (var host = new VfxPeer(2))
            {
                var part = new BashelliskDeathWire.Part { Id = 0,
                    Collection = BossChildrenWire.Key("vfx-native"), Sprite = 0, Flags = 1 };
                // No descriptor, no bit5: the peer must not guess between the two authored sources.
                return Reject(() => host.resources.Resolve(part));
            }
        });
        Case("shadow candidates still ambiguous without presentation", () => {
            using (var host = new VfxPeer(1))
            {
                var live = host.Live();
                live.usesOverrideMaterial = false;
                live.renderer.sharedMaterial = new Material(new Shader {
                    name = "Brave/LitTk2dCustomFalloffTintableTilted" }) { mainTexture = new Texture() };
                // The legacy one-argument call shape must keep failing closed: nothing on the wire
                // could otherwise distinguish the two authored sources.
                return Reject(() => host.resources.CaptureMaterial(live));
            }
        });
        Case("legacy runtime sorting reaches the peer", () => {
            using (var host = new VfxPeer())
            using (var view = new BashelliskDeathVisual(42, host.resources))
            {
                var live = host.Live();
                live.usesOverrideMaterial = false;
                live.renderer.sortingLayerID = 4321;
                var sampler = new BashelliskDeathSampler(host.resources.DeclaredParticles,
                    host.resources.CaptureMaterial, true, host.resources.CaptureMaterial);
                var decoded = RoundTrip(sampler.Sample(42, new[] { live.gameObject }, false));
                if (decoded == null || decoded.Parts.Length != 1) return false;
                if (!decoded.Parts[0].HasPresentation || decoded.Parts[0].SortingLayer != 4321) return false;
                if (decoded.Parts[0].Material == null) return false;
                return view.Apply(decoded) && Drawn().renderer.sortingLayerID == 4321;
            }
        });
        // A runtime material difference that the descriptor catalog CAN express is shipped as a
        // descriptor: the peer draws the current material/sorting instead of losing the stream.
        for (int mode = 0; mode < 3; mode++)
        {
            int change = mode;
            Case("legacy runtime difference captured " + mode, () => {
                using (var host = new Peer())
                using (var view = new BashelliskDeathVisual(42, host.resources))
                {
                    var live = host.Live();
                    live.usesOverrideMaterial = false;
                    if (change == 1) live.renderer.sortingLayerID = 4321;
                    if (change == 2) live.SortingOrder = 900;
                    var state = host.resources.CaptureMaterial(live);
                    if (state == null) return false;
                    var frame = new BashelliskDeathWire.Frame { Enemy = 42, Sequence = 1, Parts = new[] {
                        new BashelliskDeathWire.Part { Id = 0, Collection = BossChildrenWire.Key("native-bashellisk"),
                            Sprite = 0, Flags = 1, Material = state } } };
                    if (!view.Apply(RoundTrip(frame))) return false;
                    var drawn = Drawn();
                    if (drawn == null || drawn.OverrideMaterialMode
                        == tk2dBaseSprite.SpriteMaterialOverrideMode.NONE) return false;
                    if (drawn.renderer.sortingLayerID != (change == 1 ? 4321 : 1234)) return false;
                    if (drawn.SortingOrder != (change == 2 ? 900 : -17)) return false;
                    return state.Values[22] == 7.25f;
                }
            });
        }
        // Closed admission is about DECLARED resources, not about which shader a live renderer
        // happens to use: an out-of-catalog material renders through the declared legacy resource.
        // An undeclared collection, or a sprite whose kind/override has no declared candidate, must
        // still be refused with the runtime state named.
        Case("legacy unknown shader still refused", () => {
            using (var host = new Peer())
            {
                var live = host.Live();
                live.usesOverrideMaterial = false;
                live.Collection = new tk2dSpriteCollectionData { name = "not-declared-anywhere" };
                live.renderer.sharedMaterial.shader = new Shader { name = "Brave/Internal/Glitch" };
                string message = null;
                try { host.resources.CaptureMaterial(live); }
                catch (InvalidOperationException error) { message = error.Message; }
                if (message == null || !message.Contains("material=")) return false;
                return message.StartsWith("Bashellisk sampled collection not admitted")
                    || message.StartsWith("Bashellisk sampled material descriptor")
                    || message.StartsWith("Bashellisk legacy capture candidate");
            }
        });
        Case("legacy kind without declared candidate refused", () => {
            using (var host = new VfxPeer())
            {
                var live = host.Live();
                live.usesOverrideMaterial = true;   // the authored source never uses the override
                live.renderer.sharedMaterial.shader = new Shader { name = "Brave/Internal/Glitch" };
                string message = null;
                try { host.resources.CaptureMaterial(live); }
                catch (InvalidOperationException error) { message = error.Message; }
                return message != null && message.Contains("override=1");
            }
        });
        Console.WriteLine("BASHELLISK-INTEGRATION checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
