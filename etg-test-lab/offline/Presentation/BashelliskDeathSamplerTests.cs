using System;
using System.Collections.Generic;
using System.Linq;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public class GameObject
    {
        public bool activeInHierarchy = true;
        public string name = "";
        public int layer;
        public readonly List<object> components = new List<object>();
        public Transform transform;
        public GameObject() { transform = new Transform { gameObject = this }; }
        public void AddChild(GameObject child)
        {
            child.transform.parent = transform; transform.children.Add(child.transform); components.Add(child);
        }
        public void Detach()
        {
            if (transform.parent == null) return;
            transform.parent.children.Remove(transform);
            transform.parent.gameObject.components.Remove(this);
            transform.parent = null;
        }
        public T[] GetComponentsInChildren<T>(bool inactive)
        {
            var found = new List<T>();
            Collect(found);
            return found.ToArray();
        }
        private void Collect<T>(List<T> found)
        {
            foreach (object component in components)
            {
                if (component is T) found.Add((T)component);
                else if (component is GameObject) ((GameObject)component).Collect(found);
            }
        }
        public T GetComponent<T>() { return components.OfType<T>().FirstOrDefault(); }
    }
    public class Renderer { public bool enabled = true; public GameObject gameObject; public int sortingLayerID; }
    public class ParticleSystemRenderer : Renderer { }
    public class ParticleSystem { public float time; public uint randomSeed; }
    public struct Vector3 { public float x, y, z; }
    public struct Vector2 { public float x, y; }
    public struct Color32 { public byte r, g, b, a; }
    public class Transform
    {
        public GameObject gameObject;
        public Transform parent;
        public List<Transform> children = new List<Transform>();
        public int childCount { get { return children.Count; } }
        public int GetSiblingIndex() { return parent == null ? 0 : parent.children.IndexOf(this); }
        public Transform GetChild(int index) { return children[index]; }
        public Vector3 position, lossyScale, eulerAngles;
    }
}
public class Collection { public string name = "native"; }
public class tk2dBaseSprite
{
    public Renderer renderer;
    public GameObject gameObject;
    public Collection Collection = new Collection();
    public int spriteId;
    public Transform transform = new Transform();
    public Vector3 scale;
    public Color32 color;
    public bool FlipX, FlipY, IsPerpendicular, usesOverrideMaterial, ignoresTiltworldDepth;
    public int SortingOrder;
    public float HeightOffGround;
}
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dClippedSprite : tk2dBaseSprite
{
    public Vector2 clipBottomLeft, clipTopRight;
}
public class SpriteAnimatorKiller { }
public static class SpawnManager
{
    public static readonly HashSet<GameObject> spawned = new HashSet<GameObject>();
    public static bool IsSpawned(GameObject instance) { return spawned.Contains(instance); }
}
public static class BashelliskDeathSamplerTests
{
    static int checks;
    static void Check(bool ok, string name) { checks++; if (!ok) throw new Exception(name); }
    static void Reject(Action action, string text)
    {
        try { action(); }
        catch (InvalidOperationException error) { Check(error.Message.Contains(text), text); return; }
        throw new Exception("Expected rejection: " + text);
    }
    static GameObject Root()
    {
        var root = new GameObject();
        var renderer = new Renderer { gameObject = root };
        var sprite = new tk2dSprite { gameObject = root, renderer = renderer, spriteId = 17,
            scale = new Vector3 { x = 2, y = 3 }, color = new Color32 { r = 1, g = 2, b = 3, a = 4 },
            FlipX = true, FlipY = true, IsPerpendicular = true, usesOverrideMaterial = true,
            HeightOffGround = 9 };
        sprite.transform.position = new Vector3 { x = 4, y = 5, z = 6 };
        sprite.transform.lossyScale = new Vector3 { x = -1, y = 2 };
        sprite.transform.eulerAngles = new Vector3 { z = 90 };
        root.components.Add(sprite); root.components.Add(renderer);
        return root;
    }
    static GameObject Particle(string name)
    {
        var go = new GameObject();
        go.name = name;
        go.components.Add(new ParticleSystem());
        go.components.Add(new ParticleSystemRenderer { gameObject = go });
        return go;
    }
    public static void Main()
    {
        try { Run(); }
        catch (Exception error) { Console.WriteLine("FAIL " + error.Message); Environment.Exit(1); }
    }
    static void Run()
    {
        var source = new BashelliskDeathSampler();
        var head = Root(); var tail = Root(); var effect = Root();
        var frame = source.Sample(0, new[] { head, tail, head }, false);
        Check(frame.Parts.Length == 2 && frame.Enemy == 0, "duplicate roots and owner zero");
        var p = frame.Parts[0];
        Check(p.Flags == 31 && p.Sprite == 17 && p.Collection == BossChildrenWire.Key("native")
            && p.X == 4 && p.Y == 5 && p.Z == 6 && p.Angle == 90 && p.ScaleX == -1
            && p.ScaleY == 2 && p.SpriteScaleX == 2 && p.SpriteScaleY == 3
            && p.Height == 9 && p.R == 1 && p.G == 2 && p.B == 3 && p.A == 4, "native sprite fields");
        ushort headId = frame.Parts[0].Id, tailId = frame.Parts[1].Id;
        frame = source.Sample(0, new[] { tail, head, effect }, false);
        Check(frame.Parts[0].Id == tailId && frame.Parts[1].Id == headId
            && frame.Parts[2].Id != headId && frame.Parts[2].Id != tailId, "identity survives reordered traversal");
        frame = source.Sample(0, new[] { head, effect }, true);
        Check(!frame.Ended && frame.Parts.Length == 2 && frame.Parts[0].Id == headId, "completed native iterator waits for visible effects");
        head.activeInHierarchy = false; effect.activeInHierarchy = false;
        frame = source.Sample(0, new[] { head, effect }, true);
        Check(frame.Ended && frame.Parts.Length == 0, "terminal requires completed and inactive roots");
        frame = source.Sample(0, new[] { Root() }, false);
        Check(frame.Ended && frame.Parts.Length == 0 && frame.Sequence == 5, "terminal remains terminal");
        source = new BashelliskDeathSampler();
        var hidden = Root();
        hidden.GetComponentsInChildren<Renderer>(true)[0].enabled = false;
        frame = source.Sample(0, new[] { hidden }, true);
        Check(!frame.Ended && (frame.Parts[0].Flags & 1) == 0, "hidden live root must not end the stream");
        source = new BashelliskDeathSampler();
        Check(!source.Sample(65535, new GameObject[0], false).Ended, "empty active frame not terminal");
        Check(source.Sample(65535, new GameObject[0], true).Ended, "empty completed frame terminal");
        var unsupported = Root();
        unsupported.components.Add(new Renderer { gameObject = unsupported });
        Reject(() => new BashelliskDeathSampler().Sample(0, new[] { unsupported }, false), "non-sprite renderer");
        ((Renderer)unsupported.components.Last()).enabled = false;
        Check(new BashelliskDeathSampler().Sample(0, new[] { unsupported }, false).Parts.Length == 1, "inactive unsupported renderer");
        // R86 native counterexample: the Bashellisk head death VFX prefab VFX_Ring_Explosion_001
        // carries a "vfx_explosion_subsidiary_001" child with ParticleSystem + ParticleSystemRenderer.
        // It has server-side presentation but no tk2d sprite pose, so the wire now carries it as an
        // explicit KindParticle part sourced from the exact authored effect root the resolver declared.
        GameObject particleGo = Particle("vfx_explosion_subsidiary_001");
        particleGo.GetComponent<ParticleSystem>().time = 1.75f;
        particleGo.GetComponent<ParticleSystem>().randomSeed = 0x11223344;
        var prefab = Root();
        var authoredParticle = Particle("vfx_explosion_subsidiary_001");
        prefab.AddChild(authoredParticle);
        var declared = new BashelliskDeathSampler(new[] { authoredParticle });
        var headEffect = Root();
        headEffect.AddChild(particleGo);
        declared.RegisterEffect(prefab, headEffect);
        frame = declared.Sample(0, new[] { headEffect }, false);
        Check(frame.Parts.Length == 2 && frame.Parts[1].Kind == BashelliskDeathWire.KindParticle
            && frame.Parts[1].Collection == BossChildrenWire.Key(BashelliskDeathWire.ParticleKeyPrefix + "vfx_explosion_subsidiary_001")
            && frame.Parts[1].Sprite == 0 && frame.Parts[1].SpriteScaleX == 0 && frame.Parts[1].SpriteScaleY == 0,
            "declared native particle represented as particle part");
        // The host's authoritative age and seed travel with the part so a late joiner
        // or a gapped snapshot seats the client effect instead of replaying from t=0.
        Check(frame.Parts[1].Flags == 1, "visible native particle carries visible flag");
        Check(frame.Parts[1].Age == 1.75f && frame.Parts[1].Seed == 0x11223344u,
            "particle carries authoritative host age and raw uint seed");
        ushort particleId = frame.Parts[1].Id;
        for (int i = 0; i < 400; ++i)
        {
            frame = declared.Sample(0, new[] { headEffect }, false);
            Check(frame.Parts.Length == 2 && frame.Parts[1].Id == particleId,
                "particle identity stable across repeated native samples");
        }
        particleGo.name = "runtime-renamed";
        frame = declared.Sample(0, new[] { headEffect }, false);
        Check(frame.Parts[1].Collection == BossChildrenWire.Key(BashelliskDeathWire.ParticleKeyPrefix + authoredParticle.name),
            "particle resource uses authored identity not runtime name");
        particleGo.name = authoredParticle.name;
        declared.RegisterEffect(prefab, headEffect);
        Check(declared.Sample(0, new[] { headEffect }, false).Parts[1].Id == particleId,
            "pooled native spawn binding idempotent");
        particleGo.GetComponent<ParticleSystem>().time = 0.02f;
        frame = declared.Sample(0, new[] { headEffect }, false);
        Check(frame.Parts[1].Id == particleId && frame.Parts[1].Age == 0.02f,
            "pooled restart preserves identity and reports authoritative rollback");
        particleGo.Detach(); headEffect.activeInHierarchy = false;
        frame = declared.Sample(0, new[] { headEffect }, true);
        Check(!frame.Ended && frame.Parts.Any(x => x.Id == particleId && x.Kind == BashelliskDeathWire.KindParticle),
            "detached native particle continues after root deactivation");
        particleGo.activeInHierarchy = false;
        Check(declared.Sample(0, new[] { headEffect }, true).Ended,
            "detached inactive particle permits terminal");
        particleGo.activeInHierarchy = true; headEffect.activeInHierarchy = true; headEffect.AddChild(particleGo);
        var secondClone = Root(); secondClone.AddChild(Particle(authoredParticle.name));
        var clones = new BashelliskDeathSampler(new[] { authoredParticle });
        clones.RegisterEffect(prefab, headEffect); clones.RegisterEffect(prefab, secondClone);
        frame = clones.Sample(0, new[] { headEffect, secondClone }, false);
        Check(frame.Parts.Where(x => x.Kind == BashelliskDeathWire.KindParticle).Select(x => x.Id).Distinct().Count() == 2,
            "simultaneous same resource clones have distinct identities");
        particleGo.GetComponent<ParticleSystem>().time = float.NaN;
        Reject(() => clones.Sample(0, new[] { headEffect }, false), "particle age unavailable");
        particleGo.GetComponent<ParticleSystem>().time = 0f;
        var unbound = new BashelliskDeathSampler(new[] { authoredParticle });
        Reject(() => unbound.Sample(0, new[] { secondClone }, false), "native particle renderer is not represented");
        unbound.RegisterEffect(prefab, prefab);
        Reject(() => unbound.Sample(0, new[] { prefab }, false), "native particle renderer is not represented");
        Reject(() => unbound.RegisterEffect(prefab, Root()), "clone path unavailable");
        var wrongPath = Root(); wrongPath.AddChild(Particle("wrong-child"));
        Reject(() => unbound.RegisterEffect(prefab, wrongPath), "clone path mismatch");
        var missingComponent = Root(); missingComponent.AddChild(new GameObject { name = authoredParticle.name });
        Reject(() => unbound.RegisterEffect(prefab, missingComponent), "clone components unavailable");
        // The same particle is NOT represented when it is not the declared authored root: the
        // sampler still fails closed and names the exact native particle renderer. This negative
        // check fails if undeclared particle admission is dropped from the rejection contract.
        Reject(() => new BashelliskDeathSampler().Sample(0, new[] { headEffect }, false),
            "Bashellisk native particle renderer is not represented");
        // A bare ParticleSystemRenderer that was never declared is still refused by name.
        var bare = Root();
        var bareGo = new GameObject();
        bareGo.components.Add(new ParticleSystemRenderer { gameObject = bareGo });
        bare.components.Add(bareGo);
        Reject(() => new BashelliskDeathSampler(new[] { particleGo }).Sample(0, new[] { bare }, false),
            "Bashellisk native particle renderer is not represented");
        // A plain non-sprite MeshRenderer (no particle) keeps the generic rejection path.
        var plain = Root();
        plain.components.Add(new Renderer { gameObject = plain });
        Reject(() => new BashelliskDeathSampler().Sample(0, new[] { plain }, false), "non-sprite renderer");
        // A disabled native particle renderer is not scanned, matching the enabled/active contract.
        var hiddenParticle = Root();
        var hiddenGo = Particle("hidden_particle");
        ((Renderer)hiddenGo.components[1]).enabled = false;
        hiddenParticle.components.Add(hiddenGo);
        Check(new BashelliskDeathSampler(new[] { hiddenGo }).Sample(0, new[] { hiddenParticle }, false).Parts.Length == 1,
            "disabled particle not scanned");
        var invalid = Root();
        invalid.GetComponentsInChildren<tk2dBaseSprite>(true)[0].Collection = null;
        Reject(() => new BashelliskDeathSampler().Sample(0, new[] { invalid }, false), "resource unavailable");
        var segment = Root();
        var explosion = Root();
        invalid.components.Add(new SpriteAnimatorKiller());
        explosion.components.Add(new SpriteAnimatorKiller());
        segment.AddChild(invalid);
        segment.AddChild(explosion);
        SpawnManager.spawned.Add(invalid);
        SpawnManager.spawned.Add(explosion);
        source = new BashelliskDeathSampler();
        source.RegisterEffect(Root(), explosion);
        for (int step = 1; step <= 12; step++)
        {
            frame = source.Sample(34, new[] { segment }, false);
            Check(frame.Sequence == step && !frame.Ended && frame.Parts.Length == 2
                && frame.Parts[1].Id == 1, "foreign pooled impact must not interrupt declared effects");
        }
        Reject(() => new BashelliskDeathSampler().Sample(34, new[] { invalid }, false), "resource unavailable");
        source.RegisterEffect(Root(), invalid);
        Reject(() => source.Sample(34, new[] { segment }, false), "resource unavailable");
        var foreign = new Collection { name = "impact" };
        invalid.GetComponent<tk2dBaseSprite>().Collection = foreign;
        source = new BashelliskDeathSampler(null, sprite => {
            if (sprite.Collection == foreign) throw new InvalidOperationException("collection not admitted");
            return null;
        });
        source.RegisterEffect(Root(), explosion);
        Check(source.Sample(34, new[] { segment }, false).Parts.Length == 2, "foreign collection never enters material capture");
        source.RegisterEffect(Root(), invalid);
        Reject(() => source.Sample(34, new[] { segment }, false), "collection not admitted");
        SpawnManager.spawned.Clear();
        Reject(() => source.Sample(34, new[] { segment }, false), "collection not admitted");
        invalid.GetComponent<tk2dBaseSprite>().Collection = null;
        Reject(() => new BashelliskDeathSampler().Sample(34, new[] { segment }, false), "resource unavailable");
        invalid = Root();
        invalid.GetComponentsInChildren<tk2dBaseSprite>(true)[0].transform.position = new Vector3 { x = float.NaN };
        Reject(() => new BashelliskDeathSampler().Sample(0, new[] { invalid }, false), "pose rejected");
        source = new BashelliskDeathSampler();
        for (int i = 0; i < 255; i++) source.Sample(0, new[] { Root() }, false);
        Reject(() => source.Sample(0, new[] { Root() }, false), "identity capacity");
        // #347 native85k/l: the presentation extension lives at +52..+63 while a CLIPPED sprite's
        // four floats occupy +64..+76. A reserved-zero check over +75/+76 therefore rejects a legal
        // clipped part (and drops the whole death stream). Encode+Valid must accept it.
        var clippedRoot = Root();
        var clipped = new tk2dClippedSprite {
            gameObject = clippedRoot, renderer = (Renderer)clippedRoot.components[1], spriteId = 17,
            Collection = clippedRoot.GetComponentsInChildren<tk2dBaseSprite>(true)[0].Collection,
            scale = new Vector3 { x = 1, y = 1 }, SortingOrder = -3,
            clipBottomLeft = new Vector2 { x = .25f, y = .125f },
            clipTopRight = new Vector2 { x = .75f, y = .875f } };
        clipped.transform.lossyScale = new Vector3 { x = 1, y = 1 };
        clipped.gameObject.layer = 22;
        clippedRoot.components[0] = clipped;
        var presented = new BashelliskDeathSampler(null, null, true);
        var presentedFrame = presented.Sample(42, new[] { clippedRoot }, false);
        Check(presentedFrame.Parts.Length == 1
            && presentedFrame.Parts[0].Kind == BashelliskDeathWire.KindClippedSprite
            && presentedFrame.Parts[0].HasPresentation && presentedFrame.Parts[0].Layer == 22,
            "clipped presentation sampled");
        var presentedPackets = BashelliskDeathWire.Encode(presentedFrame, WireProtocol.Revision);
        Check(presentedPackets != null, "clipped presentation encodes: " + BashelliskDeathWire.LastRejection);
        if (presentedPackets != null)
        {
            var assembler = new BashelliskDeathWire.Assembler(42);
            BashelliskDeathWire.Frame decoded = null;
            foreach (var packet in presentedPackets) decoded = assembler.Accept(packet, WireProtocol.Revision) ?? decoded;
            Check(decoded != null && decoded.Parts[0].HasPresentation
                && decoded.Parts[0].SortingOrder == -3 && decoded.Parts[0].Layer == 22
                && decoded.Parts[0].ClipTop == .875f, "clipped presentation roundtrip");
        }
        Console.WriteLine("BASHELLISK-SAMPLER PASS checks=" + checks + " nativeUnityExecution=False");
    }
}
