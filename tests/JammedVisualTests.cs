using System;
using System.Collections.Generic;
using System.Globalization;

public sealed class Shader { public string name; public Shader(string value) { name = value; } }
public static class ShaderCache
{
    public static Shader Phantom = new Shader("Brave/LitCutoutUberPhantom");
    public static bool Fail;
    public static Shader Acquire(string name) { return Fail ? null : Phantom; }
}
public sealed class Material
{
    public Shader shader;
    public bool Fail;
    private readonly Dictionary<string, float> values = new Dictionary<string, float>();
    public bool HasProperty(string name) { return true; }
    public void SetFloat(string name, float value) { if (Fail) throw new Exception("material not ready"); values[name] = value; }
    public float GetFloat(string name) { float value; return values.TryGetValue(name, out value) ? value : 0f; }
}
public sealed class Renderer
{
    public Material material;
    public Material sharedMaterial { get { return material; } }
}
public sealed class tk2dBaseSprite { public Renderer renderer; public bool usesOverrideMaterial; }
public sealed class GameObject
{
    private static int next;
    private readonly int id = ++next;
    public int GetInstanceID() { return id; }
}
public sealed class BlackPhantomProperties { public float GradientScale = 2f, ContrastPower = 3f; }
public sealed class AIActor
{
    public GameObject gameObject = new GameObject();
    public tk2dBaseSprite sprite;
    public bool IsBlackPhantom, FailBefore, FailAfter, NativeChangesShader;
    public Shader OverrideBlackPhantomShader;
    public BlackPhantomProperties BlackPhantomProperties = new BlackPhantomProperties();
    public int Becomes, Unbecomes;
    public void BecomeBlackPhantom()
    {
        Becomes++;
        if (FailBefore) throw new Exception("native not ready");
        IsBlackPhantom = true;
        if (NativeChangesShader && sprite != null) sprite.renderer.material.shader = ShaderCache.Phantom;
        if (FailAfter) throw new Exception("native partial");
    }
    public void UnbecomeBlackPhantom() { Unbecomes++; IsBlackPhantom = false; }
}
public static class Time { public static float unscaledTime; }
public sealed class EnemyState { public AIActor actor; }

public sealed class Tests
{
    private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    private readonly Dictionary<int, JammedMirror> jammedMirrors = new Dictionary<int, JammedMirror>();
    private readonly List<int> jammedClientScratchIds = new List<int>();
    private readonly List<int> jammedSnapshotIds = new List<int>();
    private readonly HashSet<int> jammedSnapshotSet = new HashSet<int>();
    private const float JammedMirrorTtl = 10f;
    private int jammedMirrorFloor = 1, myFloor = 1, jammedSnapshotSeen, jammedSnapshotChunks;
    private uint jammedSnapshotRevision;
    private byte jammedAdoptedEpoch, jammedStaleEpoch;
    private bool jammedStaleEpochValid;
    private int jammedReplayFailures, jammedLogged, jammedReplays, mySlot = 1;
    private readonly List<string> logs = new List<string>();
    private void LogBoth(string text) { logs.Add(text); }
    // #116 pre-existing harness gap: the extracted ApplyJammedMirror calls this product method
    // (src/EtgMultiplayerEnemyStatus.cs). Declare its signature only; no behavior is added here.
    private void ReapplyEnemyHealthMirror(int id, AIActor actor) { }
    /* METHODS */

    private static int checks;
    private static void Check(bool value, string message)
    {
        checks++;
        if (!value) throw new Exception("FAIL: " + message);
    }
    private static AIActor Actor(string name)
    {
        return new AIActor { sprite = new tk2dBaseSprite { renderer = new Renderer {
            material = new Material { shader = new Shader(name) } } } };
    }
    private JammedMirror Add(int id, AIActor actor)
    {
        var mirror = new JammedMirror { jammed = true, storedAt = Time.unscaledTime };
        enemyStates[id] = new EnemyState { actor = actor };
        jammedMirrors[id] = mirror;
        return mirror;
    }
    private static void Cases()
    {
        Time.unscaledTime = 0f;
        var t = new Tests();
        var a = Actor("normal");
        var sprite = a.sprite;
        a.sprite = null;
        var m = t.Add(1, a);
        t.ApplyJammedMirror(1, m);
        Check(!m.applied, "missing sprite remains pending");
        Check(t.jammedReplays == 0, "missing sprite is not logged as success");
        a.sprite = sprite;
        Time.unscaledTime = 1f; t.TickJammedClient(1f);
        Check(m.applied && a.IsBlackPhantom && sprite.renderer.material.shader == ShaderCache.Phantom, "late sprite recovers");
        Check(sprite.usesOverrideMaterial, "override material survives frame change");
        var before = a.Becomes;
        t.ApplyJammedMirror(1, m); t.TickJammedClient(0f);
        Check(a.Becomes == before && t.jammedReplays == 1, "unchanged valid state is idempotent");
        sprite.renderer.material.shader = new Shader("reset");
        t.ApplyJammedMirror(1, m);
        Check(sprite.renderer.material.shader == ShaderCache.Phantom, "same state repairs material drift");
        sprite.usesOverrideMaterial = false;
        Time.unscaledTime = 2f; t.TickJammedClient(1f);
        Check(sprite.usesOverrideMaterial, "tick repairs applied state without new packet");
        sprite.renderer.material.SetFloat("_PhantomContrastPower", 0f);
        Time.unscaledTime = 3f; t.TickJammedClient(1f);
        Check(sprite.renderer.material.GetFloat("_PhantomContrastPower") == 3f, "tick repairs phantom parameters");
        Check(a.Becomes == before, "material repair does not reapply native stats");
        m.jammed = false; t.ApplyJammedMirror(1, m);
        Check(!a.IsBlackPhantom && sprite.renderer.material.shader.name == "normal", "dejam restores original shader");
        Check(a.Unbecomes == 1, "dejam native transition happens once");

        t = new Tests(); a = Actor("before-native"); a.NativeChangesShader = true;
        m = t.Add(1, a); t.ApplyJammedMirror(1, m); m.jammed = false; t.ApplyJammedMirror(1, m);
        Check(a.sprite.renderer.material.shader.name == "before-native", "capture baseline precedes native shader mutation");
        m.jammed = true; a = Actor("replacement");
        t.enemyStates[1].actor = a; Time.unscaledTime = 4f; t.TickJammedClient(1f);
        Check(m.applied && a.IsBlackPhantom, "same id replacement actor replays");
        m.jammed = false; t.ApplyJammedMirror(1, m);
        Check(a.sprite.renderer.material.shader.name == "replacement", "replacement does not inherit old shader");
        a.sprite = Actor("replacement-sprite").sprite; m.jammed = true; t.ApplyJammedMirror(1, m);
        m.jammed = false; t.ApplyJammedMirror(1, m);
        Check(a.sprite.renderer.material.shader.name == "replacement-sprite", "new sprite owns restoration baseline");

        t = new Tests(); a = Actor("normal"); m = t.Add(1, a);
        a.sprite.renderer.material = null; t.ApplyJammedMirror(1, m);
        Check(!m.applied, "missing material remains pending");
        a.sprite.renderer.material = new Material { shader = new Shader("normal"), Fail = true };
        t.ApplyJammedMirror(1, m);
        Check(!m.applied, "shader exception remains pending");
        var failures = t.jammedReplayFailures;
        t.TickJammedClient(0f);
        Check(t.jammedReplayFailures == failures, "failed visual retry is throttled");
        a.sprite.renderer.material.Fail = false; Time.unscaledTime += 1f; t.TickJammedClient(1f);
        Check(m.applied, "shader exception recovers");
        t = new Tests(); a = Actor("normal"); m = t.Add(1, a);
        ShaderCache.Fail = true; t.ApplyJammedMirror(1, m);
        Check(!m.applied && a.sprite.renderer.material.shader != null, "missing phantom shader preserves material and retries");
        ShaderCache.Fail = false; Time.unscaledTime += 1f; t.TickJammedClient(1f);
        Check(m.applied, "shader asset late load recovers");

        t = new Tests(); a = Actor("normal"); m = t.Add(1, a); a.FailBefore = true;
        t.ApplyJammedMirror(1, m); Check(!m.applied, "native exception is not success");
        a.FailBefore = false; a.FailAfter = true; t.ApplyJammedMirror(1, m);
        Check(!m.applied && a.IsBlackPhantom, "partial native transition remains pending");
        before = a.Becomes; a.FailAfter = false; Time.unscaledTime += 1f; t.TickJammedClient(1f);
        Check(m.applied && a.Becomes == before, "partial native recovery avoids repeated stats transition");
        a.OverrideBlackPhantomShader = new Shader("special"); Time.unscaledTime += 1f; t.TickJammedClient(1f);
        Check(a.sprite.renderer.material.shader == a.OverrideBlackPhantomShader, "native custom phantom shader is respected");

        t = new Tests(); m = t.Add(2, null); t.ApplyJammedMirror(2, m);
        Check(!m.applied, "missing actor remains pending");
        t.enemyStates.Remove(2); Time.unscaledTime += 11f; t.TickJammedClient(11f);
        Check(!t.jammedMirrors.ContainsKey(2), "missing actor expires even while pending");
        m = t.Add(3, Actor("floor1")); t.myFloor = 2; t.TickJammedClient(0f);
        Check(t.jammedMirrors.Count == 0, "floor change clears visual state");
        t.Add(4, Actor("reset")); t.ClearJammedMirrors("session");
        Check(t.jammedMirrors.Count == 0, "session reset clears visual state");
        Console.WriteLine("PASS " + checks + " actual-source checks; nativeUnityExecution=false");
    }
    public static int Main()
    {
        try { Cases(); return 0; }
        catch (Exception e) { Console.WriteLine(e.Message); return 1; }
    }
}
