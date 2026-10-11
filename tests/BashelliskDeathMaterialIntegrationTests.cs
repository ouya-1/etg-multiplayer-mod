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
        catch (Exception error) { Console.WriteLine("UNEXPECTED " + label + ": " + error); }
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
        for (int mode = 0; mode < 3; mode++)
        {
            int change = mode;
            Case("legacy capture " + mode, () => {
                var source = new tk2dSprite { Collection = new tk2dSpriteCollectionData { name = "legacy-capture" } };
                source.renderer.sharedMaterial = source.Collection.inst.materialInsts[0];
                source.renderer.sortingLayerID = 47;
                source.gameObject.components.Add(source);
                source.gameObject.components.Add(new BashelliskHeadController());
                source.gameObject.components.Add(new BashelliskDeathController());
                using (var resources = new BashelliskDeathResources(new AIActor { gameObject = source.gameObject }))
                using (var view = new BashelliskDeathVisual(42, resources))
                {
                    var live = new tk2dSprite { Collection = source.Collection };
                    live.renderer.sharedMaterial = source.renderer.sharedMaterial;
                    live.renderer.sortingLayerID = 47;
                    if (change == 1) live.renderer.sharedMaterial = new Material(live.renderer.sharedMaterial);
                    if (change == 2) live.renderer.sortingLayerID = 48;
                    if (change != 0) return Reject(() => resources.CaptureMaterial(live));
                    if (resources.CaptureMaterial(live) != null) return false;
                    return view.Apply(new BashelliskDeathWire.Frame { Enemy = 42, Sequence = 1, Parts = new[] {
                        new BashelliskDeathWire.Part { Collection = BossChildrenWire.Key(source.Collection.name), Flags = 1 } } })
                        && Drawn().renderer.sortingLayerID == 47;
                }
            });
        }
        Console.WriteLine("BASHELLISK-INTEGRATION checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
