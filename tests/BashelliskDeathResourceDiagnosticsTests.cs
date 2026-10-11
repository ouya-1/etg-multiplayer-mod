using System;
using System.Linq;
using EtgMultiplayer;
using UnityEngine;

public static class BashelliskDeathResourceDiagnosticsTests
{
    private static int checks, failures;
    private static void Check(bool value, string label)
    { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + label); } }
    private static Exception Failure(Action action)
    {
        try { action(); return new Exception("NOT_REJECTED"); }
        catch (InvalidOperationException error) { return error; }
    }
    private static tk2dSprite Sprite(string name, tk2dSpriteCollectionData collection)
    {
        var sprite = new tk2dSprite { Collection = collection, scale = new Vector3(1, 1, 1) };
        sprite.gameObject.name = name;
        sprite.transform.lossyScale = new Vector3(1, 1, 1);
        sprite.gameObject.components.Add(sprite);
        return sprite;
    }
    private static AIActor Actor(tk2dSprite sprite)
    {
        sprite.gameObject.components.Add(new BashelliskHeadController());
        sprite.gameObject.components.Add(new BashelliskDeathController());
        return new AIActor { gameObject = sprite.gameObject };
    }
    private static BashelliskDeathWire.Part Part(tk2dSpriteCollectionData collection)
    {
        return new BashelliskDeathWire.Part { Id = 23, Collection = BossChildrenWire.Key(collection.name),
            ScaleX = 1, ScaleY = 1, SpriteScaleX = 1, SpriteScaleY = 1, Flags = 1 };
    }
    private static void Cases()
    {
        var collection = new tk2dSpriteCollectionData { name = "BashelliskTest" };
        var source = Sprite("authored-head", collection);
        var actor = Actor(source);
        var resources = new BashelliskDeathResources(actor);
        var part = Part(collection);
        Check(resources.Resolve(part).Source == source, "valid resource is unchanged");
        part.Flags = 17;
        var error = Failure(() => resources.Resolve(part));
        Check(error.Message.Contains("Bashellisk sprite resource unavailable"), "original rejection remains");
        Check(error.Message.Contains("part=23 kind=0 collection=" + part.Collection.ToString("X8")
            + " sprite=0 flags=17"), "failure has exact wire identity");
        Check(error.Message.Contains("candidates=1 live=1 kindMatch=1 overrideMatch=0 definitionMatch=0"),
            "override mismatch is distinguished");
        Check(error.Message.Contains("collection:BashelliskTest,name:authored-head,clipped:0,override:0"),
            "failure describes authored candidate");
        Check(error.InnerException != null && error.InnerException.Message == "Bashellisk sprite resource unavailable",
            "resolver preserves original exception");
        part.Flags = 1; part.Kind = BashelliskDeathWire.KindClippedSprite;
        error = Failure(() => resources.Resolve(part));
        Check(error.Message.Contains("kindMatch=0 overrideMatch=0 definitionMatch=0"),
            "kind mismatch is distinguished");
        part.Kind = BashelliskDeathWire.KindSprite;
        source.renderer = null;
        error = Failure(() => resources.Resolve(part));
        Check(error.Message.Contains("live=0 kindMatch=0") && error.Message.Contains("renderer:0"),
            "missing renderer is distinguished");
        source.renderer = new Renderer();
        part.Sprite = 1;
        error = Failure(() => resources.Resolve(part));
        Check(error.Message.Contains("overrideMatch=1 definitionMatch=0") && error.Message.Contains("definitions:1"),
            "out of bounds definition is distinguished");
        part.Sprite = 0;
        collection.spriteDefinitions[0] = null;
        Check(Failure(() => resources.Resolve(part)).Message.Contains("definitionMatch=0"),
            "null definition is distinguished");
        collection.spriteDefinitions = null;
        error = Failure(() => resources.Resolve(part));
        Check(error.Message.Contains("definitionMatch=0") && error.Message.Contains("definitions:-1"),
            "missing definitions are distinguished");
        collection.spriteDefinitions = new[] { new tk2dSpriteDefinition() };
        part.Collection = BossChildrenWire.Key("foreign");
        error = Failure(() => resources.Resolve(part));
        Check(error.Message.Contains("resource not declared") && error.Message.Contains("candidates=0"),
            "unknown collection is distinguished");
        part.Collection = BossChildrenWire.Key(collection.name);
        Check(Failure(() => resources.Resolve(null)).Message.Contains("[part=null]"), "null part diagnostic");
        part.Kind = 255;
        Check(Failure(() => resources.Resolve(part)).Message.Contains("kind=255"), "unknown kind diagnostic");
        part.Kind = BashelliskDeathWire.KindParticle;
        error = Failure(() => resources.Resolve(part));
        Check(error.Message.Contains("particle resource unavailable")
            && error.Message.Contains("candidates=1 particleCandidates=0")
            && !error.Message.Contains("overrideMatch"), "particle failure uses particle candidates");
        part.Kind = BashelliskDeathWire.KindSprite;
        collection.spriteDefinitions[0].physicsEngine = tk2dSpriteDefinition.PhysicsEngine.Physics2D;
        collection.spriteDefinitions[0].colliderType = tk2dSpriteDefinition.ColliderType.Box;
        error = Failure(() => resources.Resolve(part));
        Check(error.Message.Contains("creates collider") && error.Message.Contains("definitionMatch=1"),
            "collider guard remains strict");
        collection.spriteDefinitions[0].colliderType = tk2dSpriteDefinition.ColliderType.None;
        source.usesOverrideMaterial = true; part.Flags = 17;
        error = Failure(() => resources.Resolve(part));
        Check(error.Message.Contains("override material missing") && error.Message.Contains("overrideMatch=1"),
            "missing material guard remains strict");
        source.renderer.sharedMaterial = new Material(new Shader());
        Check(resources.Resolve(part).Source == source, "diagnostics do not change successful override");
        var other = Sprite("other", collection);
        other.usesOverrideMaterial = true; other.renderer.sharedMaterial = source.renderer.sharedMaterial;
        other.gameObject.layer = 3; actor.gameObject.components.Add(other);
        resources = new BashelliskDeathResources(actor);
        Check(Failure(() => resources.Resolve(part)).Message.Contains("material or layer ambiguous"),
            "ambiguity guard remains strict");
        actor.gameObject.components.Remove(other);
        source.usesOverrideMaterial = false;
        for (int i = 0; i < 10; i++) actor.gameObject.components.Add(Sprite(new string('n', 200), collection));
        source.gameObject.name = "bad\r\n[name]{" + new string('n', 200);
        resources = new BashelliskDeathResources(actor);
        error = Failure(() => resources.Resolve(part));
        Check(error.Message.Contains("candidates=11") && error.Message.Contains("candidate3={")
            && !error.Message.Contains("candidate4={"), "candidate details are bounded");
        Check(!error.Message.Contains("\n") && !error.Message.Contains("\r")
            && error.Message.Contains("name:bad???name??") && !error.Message.Contains(new string('n', 49)),
            "candidate names are bounded and single line");
        Check(error.Message.Length < 1400, "failure output has bounded size");
        Check(!source.gameObject.destroyed && source.renderer.sharedMaterial != null,
            "diagnostics leave source resources untouched");

        // Runtime-only override state survives the real sampler and B9 codec.
        // This reproduces a contract mismatch, not the unidentified R89 part.
        var authored = Sprite("prefab-head", collection);
        resources = new BashelliskDeathResources(Actor(authored));
        var live = Sprite("runtime-head", collection); live.usesOverrideMaterial = true;
        var sampled = new BashelliskDeathSampler().Sample(73, new[] { live.gameObject }, false);
        var packets = BashelliskDeathWire.Encode(sampled, WireProtocol.Revision);
        var assembler = new BashelliskDeathWire.Assembler(73);
        BashelliskDeathWire.Frame decoded = null;
        foreach (var packet in packets) decoded = assembler.Accept(packet, WireProtocol.Revision) ?? decoded;
        Check(decoded != null && decoded.Parts[0].Flags == 17, "runtime override survives sampler and wire");
        var view = new BashelliskDeathVisual(73, resources);
        var initial = Part(collection);
        Check(view.Apply(new BashelliskDeathWire.Frame { Enemy = 73, Sequence = 1,
            Parts = new[] { initial } }), "valid initial view");
        int created = GameObject.created.Count;
        var owned = GameObject.created.Last();
        decoded.Sequence = 102;
        decoded.Parts = new[] { initial, decoded.Parts[0] };
        error = Failure(() => view.Apply(decoded));
        Check(error.Message.Contains("enemy=73 sequence=102 index=1 parts=2"),
            "frame failure identifies owner sequence and index");
        Check(error.Message.Contains("overrideMatch=0"), "frame failure includes resource diagnosis");
        Check(error.InnerException != null && error.InnerException.InnerException != null,
            "frame failure preserves exception chain");
        Check(owned.destroyed && GameObject.created.Count == created, "failed frame disposes without new views");
        Check(!view.Apply(new BashelliskDeathWire.Frame { Enemy = 73, Sequence = 103,
            Parts = new[] { initial } }), "failed view stays closed");
        Check(!authored.gameObject.destroyed && !live.gameObject.destroyed,
            "failed view does not destroy native sources");
    }
    public static int Main()
    {
        try { Cases(); }
        catch (Exception error) { failures++; Console.WriteLine("UNEXPECTED " + error); }
        Console.WriteLine("BASHELLISK-DIAGNOSTICS checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
