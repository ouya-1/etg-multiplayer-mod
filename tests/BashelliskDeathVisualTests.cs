using System;
using System.Linq;
using EtgMultiplayer;
using UnityEngine;

public static class BashelliskDeathVisualTests
{
    static int checks;
    static void Check(bool ok, string name) { checks++; if (!ok) throw new Exception(name); }
    static BashelliskDeathWire.Frame Frame(uint seq, params BashelliskDeathWire.Part[] parts)
    { return new BashelliskDeathWire.Frame { Sequence = seq, Enemy = 0, Parts = parts }; }
    static BashelliskDeathWire.Part Part(ushort id)
    { return new BashelliskDeathWire.Part { Id = id, Collection = BossChildrenWire.Key("head"), Flags = 15,
        X = 12, Y = 34, Z = 5, ScaleX = -2, ScaleY = 3, SpriteScaleX = 4, SpriteScaleY = 5, A = 120 }; }
    public static void Main()
    {
        try { Run(); } catch (Exception e) { Console.WriteLine("FAIL " + e.Message); Environment.Exit(1); }
    }
    static void Run()
    {
        var source = new tk2dSprite { Collection = new tk2dSpriteCollectionData { name = "head" } };
        source.gameObject.components.Add(source);
        source.gameObject.components.Add(new BashelliskHeadController());
        source.gameObject.components.Add(new BashelliskDeathController());
        var resources = new BashelliskDeathResources(new AIActor { gameObject = source.gameObject });
        var view = new BashelliskDeathVisual(0, resources);
        var first = Frame(1, Part(1), Part(2));
        Check(view.Apply(first), "first frame");
        var original = GameObject.created[0];
        var sprite = original.GetComponent<tk2dSprite>();
        Check(sprite.renderer.enabled && sprite.transform.position.x == 12 && sprite.transform.localScale.x == -2
            && sprite.scale.y == 5 && sprite.FlipX && sprite.FlipY && sprite.IsPerpendicular && sprite.color.a == 120, "pose fields");
        Check(GameObject.created.All(g => g.components.Count == 1 && g.components[0] is tk2dSprite), "pure sprites only");
        Check(!view.Apply(first) && GameObject.created.Count == 2, "duplicate cannot allocate");
        Check(view.Apply(Frame(2, Part(1))) && GameObject.created[1].destroyed && !original.destroyed, "removed part only");
        var hidden = Part(1); hidden.Flags = 0;
        Check(view.Apply(Frame(3, hidden)) && !sprite.renderer.enabled && GameObject.created.Count == 2, "identity and visibility");
        var wrong = Frame(4, Part(3)); wrong.Enemy = 2;
        Check(!view.Apply(wrong), "foreign owner");
        var invalid = Frame(4, Part(3)); invalid.Parts[0].X = float.NaN;
        Check(!view.Apply(invalid) && !original.destroyed, "invalid frame preserves view");
        Check(view.Apply(Frame(4)) && original.destroyed, "empty active removes parts");
        Check(view.Apply(Frame(5, Part(4))), "empty active can resume");
        var end = Frame(6); end.Ended = true;
        Check(view.Apply(end) && GameObject.created.All(g => g.destroyed), "terminal cleanup");
        Check(!view.Apply(Frame(7, Part(1))), "terminal cannot reopen");
        view.Dispose();
        Check(!source.gameObject.destroyed && source.renderer.enabled, "source untouched");
        view = new BashelliskDeathVisual(0, resources);
        view.Apply(Frame(1, Part(1)));
        int count = GameObject.created.Count;
        var bad = Part(3); bad.Collection = BossChildrenWire.Key("foreign");
        try { view.Apply(Frame(2, Part(2), bad)); throw new Exception("Expected resource failure"); }
        catch (InvalidOperationException) { }
        Check(GameObject.created.Count == count && GameObject.created.All(g => g.destroyed), "prevalidate all resources and clean failure");
        view = new BashelliskDeathVisual(0, resources);
        tk2dSprite.failSet = true;
        try { view.Apply(Frame(1, Part(1))); throw new Exception("Expected set failure"); }
        catch (InvalidOperationException) { }
        finally { tk2dSprite.failSet = false; }
        Check(GameObject.created.All(g => g.destroyed), "creation failure cleans owned objects");
        Check(!view.Apply(Frame(2, Part(1))), "failed view cannot reopen");
        var steady = Frame(1, Part(7), Part(8));
        using (var live = new BashelliskDeathVisual(0, resources))
        {
            for (uint seq = 1; seq <= 200; seq++)
            {
                steady.Sequence = seq;
                live.Apply(steady, assembled: true);
            }
            int created = GameObject.created.Count;
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            long before = allocated();
            for (uint seq = 201; seq <= 10200; seq++)
            {
                steady.Sequence = seq;
                if (!live.Apply(steady, assembled: true)) throw new Exception("new assembled frame rejected");
            }
            long bytes = allocated() - before;
            Console.WriteLine("BASHELLISK_REPLAY frames=10000 bytes=" + bytes);
            Check(!live.Apply(steady, assembled: true) && bytes == 0 && GameObject.created.Count == created,
                "steady assembled replay keeps both sprites without allocating");
        }
        ParticleRun();
        CapturedParticleRun();
        CapturedClippedRun();
        Console.WriteLine("BASHELLISK-VISUAL PASS checks=" + checks + " nativeUnityExecution=False");
    }
    static GameObject Particle(string name)
    {
        var go = new GameObject();
        go.name = name;
        go.components.Add(new ParticleSystem { gameObject = go });
        go.components.Add(new ParticleSystemRenderer { gameObject = go });
        // The real shipped node also carries a ParticleKiller MonoBehaviour (allowed
        // by the resource allowlist, but disabled by the view on construction so its
        // native despawn lifetime cannot fight the authoritative host clock).
        go.components.Add(new ParticleKiller { gameObject = go });
        return go;
    }
    static void ParticleRun()
    {
        var head = new tk2dSprite { Collection = new tk2dSpriteCollectionData { name = "head" } };
        head.gameObject.components.Add(head);
        head.gameObject.components.Add(new BashelliskHeadController());
        head.gameObject.components.Add(new BashelliskDeathController());
        var particle = Particle("vfx_explosion_subsidiary_001");
        head.gameObject.components.Add(particle);
        int before = GameObject.created.Count;
        var resources = new BashelliskDeathResources(new AIActor { gameObject = head.gameObject });
        var view = new BashelliskDeathVisual(0, resources);
        var part = new BashelliskDeathWire.Part { Id = 7, Kind = BashelliskDeathWire.KindParticle,
            Collection = BossChildrenWire.Key(BashelliskDeathWire.ParticleKeyPrefix + "vfx_explosion_subsidiary_001"),
            X = 3, Y = 4, Z = 5, Angle = 45, ScaleX = 2, ScaleY = 2, Flags = 1, Age = 1.5f, Seed = 0x11223344u };
        Check(view.Apply(Frame(1, part)), "particle frame accepted");
        Check(GameObject.created.Count == before + 2, "declared particle effect instantiated exactly once");
        var staging = GameObject.created[before];
        var clone = GameObject.created[before + 1];
        Check(staging.activeSelf && staging.transform.position.x == 3 && staging.transform.localScale.x == 2,
            "particle pose driven from wire");
        // The effect was instantiated straight under the inactive staging parent, so it
        // is a child of the staging object (born inactive in the hierarchy), not a
        // separately activated clone. Purity itself is enforced at the resource layer
        // (a collider-bearing effect is refused as 'not a pure visual' there), so no
        // collider needs to be disabled here.
        Check(object.ReferenceEquals(clone.transform.parent, staging.transform), "effect born under inactive parent");
        // The particle effect is not a tk2dSprite, so no sprite was allocated for it.
        Check(staging.GetComponent<tk2dSprite>() == null && clone.GetComponent<tk2dSprite>() == null,
            "particle does not allocate a sprite");
        // Removal, not enabled=false, prevents native Awake from owning lifetime.
        var killer = clone.GetComponent<ParticleKiller>();
        Check(killer == null && particle.GetComponent<ParticleKiller>() != null,
            "native killer removed only from inactive clone");
        // The native system is stopped and cleared while inactive, then seated at the
        // authoritative host age with an explicit restart and kept PAUSED: the client
        // never runs its own particle clock, so there is no double-aging and no
        // restart on a duplicate snapshot.
        var system = clone.GetComponent<ParticleSystem>();
        Check(!system.main.playOnAwake && !system.useAutoRandomSeed && system.calls.Count == 4
            && system.calls[0] == "stop" && system.calls[1] == "clear"
            && system.calls[2] == "simulate:1.5:True:seed=" + 0x11223344u && system.calls[3] == "pause",
            "effect stopped/cleared then seated paused at host age");
        Check(system.randomSeed == 0x11223344u, "effect seeded from raw uint wire seed");
        var sameAge = new BashelliskDeathWire.Part { Id = 7, Kind = BashelliskDeathWire.KindParticle,
            Collection = BossChildrenWire.Key(BashelliskDeathWire.ParticleKeyPrefix + "vfx_explosion_subsidiary_001"),
            Flags = 1, Age = 1.5f, Seed = 0x11223344u };
        Check(view.Apply(Frame(2, sameAge)) && system.calls.Count == 4, "duplicate-same-age never restarts or reseeds");
        var older = new BashelliskDeathWire.Part { Id = 7, Kind = BashelliskDeathWire.KindParticle,
            Collection = BossChildrenWire.Key(BashelliskDeathWire.ParticleKeyPrefix + "vfx_explosion_subsidiary_001"),
            Flags = 1, Age = 0.2f, Seed = 0x11223344u };
        Check(!view.Apply(Frame(1, older)) && system.calls.Count == 4, "out-of-order older sequence never restarts");
        Check(view.Apply(Frame(3, older)) && system.calls.Count == 6
            && system.calls[4] == "simulate:0.2:True:seed=" + 0x11223344u && system.calls[5] == "pause",
            "newer frame age rollback restarts pooled effect with same seed");
        var advanced = new BashelliskDeathWire.Part { Id = 7, Kind = BashelliskDeathWire.KindParticle,
            Collection = BossChildrenWire.Key(BashelliskDeathWire.ParticleKeyPrefix + "vfx_explosion_subsidiary_001"),
            Flags = 1, Age = 2.0f, Seed = 0x11223344u };
        Check(view.Apply(Frame(4, advanced)) && system.calls.Count == 7
            && system.calls[6] == "simulate:1.8:False:seed=" + 0x11223344u && system.randomSeed == 0x11223344u,
            "advancing age seeks without restart or reseed");
        // A seed change on the same id (a fresh pooled emission) restarts deterministically.
        var reseeded = new BashelliskDeathWire.Part { Id = 7, Kind = BashelliskDeathWire.KindParticle,
            Collection = BossChildrenWire.Key(BashelliskDeathWire.ParticleKeyPrefix + "vfx_explosion_subsidiary_001"),
            Flags = 1, Age = 0.1f, Seed = 0xCAFEBABEu };
        Check(view.Apply(Frame(5, reseeded)) && system.calls.Count == 9
            && system.calls[7] == "simulate:0.1:True:seed=" + 0xCAFEBABEu && system.calls[8] == "pause"
            && system.randomSeed == 0xCAFEBABEu,
            "seed change restarts at the new authoritative age");
        var hidden = new BashelliskDeathWire.Part { Id = 7, Kind = BashelliskDeathWire.KindParticle,
            Collection = BossChildrenWire.Key(BashelliskDeathWire.ParticleKeyPrefix + "vfx_explosion_subsidiary_001"), Flags = 0 };
        Check(view.Apply(Frame(6, hidden)) && !staging.activeSelf, "hidden particle effect deactivated");
        Check(system.randomSeed == 0u, "zero seed replaces previous nonzero seed");
        Check(view.Apply(Frame(7)) && staging.destroyed, "removed particle effect destroyed");
        // Resource-kind identity: the same id re-bound to a different authored effect
        // resource is torn down and rebuilt rather than silently reused.
        var second = Particle("vfx_explosion_subsidiary_002");
        head.gameObject.components.Add(second);
        resources = new BashelliskDeathResources(new AIActor { gameObject = head.gameObject });
        view = new BashelliskDeathVisual(0, resources);
        var a = new BashelliskDeathWire.Part { Id = 9, Kind = BashelliskDeathWire.KindParticle,
            Collection = BossChildrenWire.Key(BashelliskDeathWire.ParticleKeyPrefix + "vfx_explosion_subsidiary_001"), Flags = 1 };
        Check(view.Apply(Frame(1, a)), "identity first effect");
        int firstStaging = GameObject.created.Count - 2;
        var b = new BashelliskDeathWire.Part { Id = 9, Kind = BashelliskDeathWire.KindParticle,
            Collection = BossChildrenWire.Key(BashelliskDeathWire.ParticleKeyPrefix + "vfx_explosion_subsidiary_002"), Flags = 1 };
        Check(view.Apply(Frame(2, b)), "identity rebind accepted");
        Check(GameObject.created[firstStaging].destroyed && GameObject.created.Count == firstStaging + 4,
            "rebound id replaces the effect resource");
        view.Dispose();
        var ended = Frame(4); ended.Ended = true;
        var terminal = new BashelliskDeathVisual(0, resources);
        Check(terminal.Apply(ended), "particle terminal accepted");
        var reuse = new BashelliskDeathVisual(0, resources);
        Check(reuse.Apply(Frame(1, part)), "particle reuse frame");
        Check(!reuse.Apply(Frame(1, part)), "particle duplicate frame rejected");
        reuse.Dispose();
        Check(particle.GetComponent<ParticleSystem>().calls.Count == 0, "native particle source not simulated");
        var failed = new BashelliskDeathVisual(0, resources);
        int failedIndex = GameObject.created.Count;
        ParticleSystem.failStop = true;
        try { failed.Apply(Frame(1, part)); throw new Exception("Expected particle creation failure"); }
        catch (InvalidOperationException) { }
        finally { ParticleSystem.failStop = false; }
        Check(GameObject.created[failedIndex].destroyed, "particle initialization failure destroys staging");
        Console.WriteLine("BASHELLISK-VISUAL-PARTICLE PASS checks=" + checks + " nativeUnityExecution=False");
    }
    public static void ParticleMain()
    {
        try { ParticleRun(); } catch (Exception e) { Console.WriteLine("FAIL " + e.Message); Environment.Exit(1); }
    }
    static void CapturedParticleRun()
    {
        var actor = new AIActor();
        actor.gameObject.components.Add(new BashelliskHeadController());
        var authored = Particle("vfx_explosion_subsidiary_001");
        actor.gameObject.components.Add(new BashelliskDeathController { HeadVfx = new VFXPool {
            effects = new[] { new VFXComplex { effects = new[] { new VFXObject { effect = authored } } } } } });
        var resources = new BashelliskDeathResources(actor);
        var sampler = new BashelliskDeathSampler(resources.DeclaredParticles);
        var host = Particle(authored.name + "(Clone)");
        host.transform.position = new Vector3(12, 30, 30);
        host.transform.lossyScale = new Vector3(1, 1, 2);
        host.transform.eulerAngles = new Vector3(180, 15, 25);
        host.GetComponent<ParticleSystem>().time = .7f;
        host.GetComponent<ParticleSystem>().randomSeed = 0xFFFFFFFFu;
        sampler.RegisterEffect(authored, host);
        var assembler = new BashelliskDeathWire.Assembler(0);
        var view = new BashelliskDeathVisual(0, resources);
        int before = GameObject.created.Count;
        BashelliskDeathWire.Frame received = null;
        foreach (byte[] packet in BashelliskDeathWire.Encode(sampler.Sample(0, new[] { host }, false), WireProtocol.Revision))
            received = assembler.Accept(packet, WireProtocol.Revision);
        Check(view.Apply(received), "captured particle reaches actual wire and view");
        var staging = GameObject.created[before];
        var clone = GameObject.created[before + 1];
        Check(staging.activeInHierarchy && clone.activeInHierarchy
            && staging.transform.position.x == 12 && clone.GetComponent<ParticleSystem>().time == .7f,
            "captured visible particle remains visible after roundtrip");
        Check(staging.transform.rotation.eulerX == 180 && staging.transform.rotation.eulerY == 15
            && staging.transform.rotation.eulerZ == 25 && staging.transform.localScale.z == 2
            && clone.transform.localScale.x == 1 && clone.transform.localScale.z == 1,
            "captured particle full world orientation and scale survive roundtrip");
        host.GetComponent<ParticleSystemRenderer>().enabled = false;
        foreach (byte[] packet in BashelliskDeathWire.Encode(sampler.Sample(0, new[] { host }, false), WireProtocol.Revision))
            received = assembler.Accept(packet, WireProtocol.Revision);
        Check(view.Apply(received) && staging.destroyed, "captured disabled particle removes owned view");
        host.SetActive(false);
        foreach (byte[] packet in BashelliskDeathWire.Encode(sampler.Sample(0, new[] { host }, true), WireProtocol.Revision))
            received = assembler.Accept(packet, WireProtocol.Revision);
        Check(received.Ended && view.Apply(received), "captured terminal closes particle view");
        Check(authored.GetComponent<ParticleSystem>().calls.Count == 0
            && host.GetComponent<ParticleSystem>().calls.Count == 0, "roundtrip never simulates host or authored resource");
    }
    static void CapturedClippedRun()
    {
        var actor = new AIActor();
        actor.gameObject.components.Add(new BashelliskHeadController());
        var authored = new tk2dClippedSprite { Collection = new tk2dSpriteCollectionData { name = "scorch" } };
        authored.gameObject.components.Add(authored);
        actor.gameObject.components.Add(new BashelliskDeathController { HeadVfx = new VFXPool {
            effects = new[] { new VFXComplex { effects = new[] { new VFXObject { effect = authored.gameObject } } } } } });
        var resources = new BashelliskDeathResources(actor);
        var host = new tk2dClippedSprite { Collection = authored.Collection,
            clipBottomLeft = new Vector2(.2f, .3f), clipTopRight = new Vector2(.8f, .9f),
            scale = new Vector3(1, 1, 1), HeightOffGround = -1.6f };
        host.gameObject.components.Add(host);
        host.transform.position = new Vector3(12, 30, 30);
        host.transform.lossyScale = new Vector3(1, 1, 1);
        var effect = new GameObject();
        effect.components.Add(host.gameObject);
        var sampler = new BashelliskDeathSampler(resources.DeclaredParticles);
        sampler.RegisterEffect(authored.gameObject, effect);
        var assembler = new BashelliskDeathWire.Assembler(0);
        var view = new BashelliskDeathVisual(0, resources);
        int before = GameObject.created.Count;
        BashelliskDeathWire.Frame received = null;
        foreach (byte[] packet in BashelliskDeathWire.Encode(sampler.Sample(0, new[] { effect }, false), WireProtocol.Revision))
            received = assembler.Accept(packet, WireProtocol.Revision);
        Check(view.Apply(received), "captured clipped sprite reaches actual wire and view");
        var clone = GameObject.created[before].GetComponent<tk2dClippedSprite>();
        Check(clone != null && clone.renderer.enabled && !clone.CreateBoxCollider
            && clone.clipBottomLeft.x == .2f && clone.clipBottomLeft.y == .3f
            && clone.clipTopRight.x == .8f && clone.clipTopRight.y == .9f
            && clone.HeightOffGround == -1.6f && clone.transform.position.x == 12,
            "clipped host bounds and depth survive roundtrip");
        effect.components.Remove(host.gameObject);
        int builds = clone.orientationBuilds;
        host.transform.eulerAngles = new Vector3(0, 0, 48f);
        host.clipTopRight = new Vector2(.6f, .7f);
        foreach (byte[] packet in BashelliskDeathWire.Encode(sampler.Sample(0, new[] { effect }, false), WireProtocol.Revision))
            received = assembler.Accept(packet, WireProtocol.Revision);
        Check(view.Apply(received) && GameObject.created.Count == before + 1
            && clone.clipTopRight.x == .6f && clone.clipTopRight.y == .7f,
            "detached clipped child retains stable identity and host clipping");
        Check(clone.transform.rotation.eulerZ == 48f && clone.orientationBuilds == builds, "clipped world rotation updates transform without rebuilding");
        Check(authored.clipTopRight.x == 1 && !host.gameObject.destroyed, "clipped source untouched");
        view.Dispose();
        Check(clone.gameObject.destroyed, "clipped view disposal");

        var plain = new tk2dSprite { Collection = authored.Collection };
        actor.gameObject.components.Add(plain);
        resources = new BashelliskDeathResources(actor);
        view = new BashelliskDeathVisual(0, resources);
        var part = received.Parts[0];
        Check(view.Apply(Frame(1, part)), "clipped identity initial");
        var initial = GameObject.created.Last();
        part.Kind = BashelliskDeathWire.KindSprite;
        Check(view.Apply(Frame(2, part)) && initial.destroyed
            && GameObject.created.Last().GetComponent<tk2dSprite>() != null, "clipped to plain replaces component");
        initial = GameObject.created.Last();
        part.Kind = BashelliskDeathWire.KindClippedSprite;
        Check(view.Apply(Frame(3, part)) && initial.destroyed
            && GameObject.created.Last().GetComponent<tk2dClippedSprite>() != null, "plain to clipped replaces component");
        view.Dispose();
    }
}
