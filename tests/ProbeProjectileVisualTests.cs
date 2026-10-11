using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; }
    public struct Vector3 { public float x, y, z; }
    public struct Vector4 { public float x, y, z, w; }
    public struct Color { public float r, g, b, a; }
    public class Texture { public string name = "nativeAtlas"; }
    public class Shader
    {
        public string name = "nativeShader";
        public static Vector4 GetGlobalVector(string name)
        { if (name != "_Time") throw new Exception("unexpected global"); return new Vector4 { x = 3, y = 60, z = 120, w = 180 }; }
    }
    public class Material
    {
        public string name = "nativeMaterial";
        public Shader shader = new Shader();
        public Texture mainTexture = new Texture();
        public bool hasMainTexture = true;
        public bool hue;
        public string[] shaderKeywords = new string[] { "PALETTE" };
        public bool HasProperty(string name) { return (name == "_MainTex" && hasMainTexture) || name == "_Color" || name == "_BlackBullet" || name == "_PaletteTex"
            || (hue && (name == "_HueShift" || name == "_TimeHueShiftFactor" || name == "_SaturationShift" || name == "_ValueShift")); }
        public Color GetColor(string name) { if (!HasProperty(name)) throw new Exception("unknown property"); return new Color { r = 0.75f, a = 1 }; }
        public float GetFloat(string name) { if (!HasProperty(name)) throw new Exception("unknown property"); return name == "_TimeHueShiftFactor" ? 2.5f : 1; }
        public Texture GetTexture(string name) { if (!HasProperty(name)) throw new Exception("unknown property"); return name == "_MainTex" ? mainTexture : new Texture { name = "nativePalette" }; }
    }
    public class Renderer
    {
        public bool enabled = true;
        public Material sharedMaterial = new Material();
        public Material material { get { throw new Exception("observer instantiated material"); } }
    }
    public class Transform { public Vector3 position = new Vector3 { x = 3, y = 4 }; }
    public class GameObject { public bool activeInHierarchy = true; }
    public static class Time { public static int frameCount = 32; public static float time = 60, unscaledTime = 70; }
    public static class JsonUtility { public static string ToJson(object value, bool pretty) { return "{}"; } }
}
public class tk2dSpriteCollectionData { public string name = "nativeCollection"; }
public class tk2dSpriteDefinition { public string name = "nativeBullet"; public Vector2[] uvs = new Vector2[4]; public Material material = new Material(); }
public class tk2dBaseSprite
{
    public string name = "teammateSprite";
    public Transform transform = new Transform();
    public GameObject gameObject = new GameObject();
    public int spriteId = 71;
    public Color color = new Color { r = 0.25f, a = 1 };
    public bool usesOverrideMaterial = true;
    public tk2dSpriteCollectionData Collection = new tk2dSpriteCollectionData();
    public Renderer renderer = new Renderer();
    public tk2dSpriteDefinition definition = new tk2dSpriteDefinition();
    public tk2dSpriteDefinition GetCurrentSpriteDef() { return definition; }
}
public class Projectile
{
    public string name = "nativeProjectile";
    public Transform transform = new Transform();
    public GameObject gameObject = new GameObject();
    public bool IsBlackBullet;
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public tk2dBaseSprite childSprite;
    public T GetComponentInChildren<T>(bool inactive) where T : class { return childSprite as T; }
}
public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel;
    public object Dungeon = new object();
    public int CurrentFloor = 2;
}
public sealed partial class RealPlayProbe
{
    private object mod = new object();
    private string role = "A", output;
    private IDictionary host = new SortedList(), remote = new SortedList();
    private IDictionary localShots = new SortedList(), teammateShots = new SortedList();
    private T Field<T>(string name)
    {
        if (name == "mySlot") return (T)(object)(byte)5;
        if (name == "localPlayerShots") return (T)localShots;
        if (name == "teammateShots") return (T)teammateShots;
        return (T)(name == "hostProjectiles" ? host : remote);
    }
    private static T Member<T>(object target, string name) { return (T)target.GetType().GetField(name).GetValue(target); }
    private sealed class State
    {
        public uint sequence = 15, id = 19;
        public int owner = 3;
        public byte kind = 0, module = 2, variant = 1;
        public ushort template = 4, spriteId = 71;
        public Projectile projectile = new Projectile();
    }
    private sealed class Shot
    {
        public State frame = new State();
        public tk2dBaseSprite visual = new tk2dBaseSprite();
    }
    private static int checks, failures;
    private static void Check(bool ok, string name)
    { checks++; if (!ok) { failures++; Console.WriteLine("FAIL " + name); } }
    private static List<FullSerializer.fsData> SerializedRows(string directory, string name, string field = "rows")
    {
        try
        {
            FullSerializer.fsData document = FullSerializer.fsJsonParser.Parse(
                File.ReadAllText(Path.Combine(directory, "projectile-visuals", name + ".png.json")));
            FullSerializer.fsData rows;
            return document.IsDictionary && document.AsDictionary.TryGetValue(field, out rows) && rows.IsList
                ? rows.AsList : null;
        }
        catch { return null; }
    }
    public static int Main(string[] args)
    {
        RealPlayProbe p = new RealPlayProbe { output = args[0] };
        State state = new State();
        p.host.Add((uint)7, state); p.remote.Add((uint)90, new State());
        ProjectileVisualCapture capture = p.ReadProjectileVisuals("combat-live-1.png");
        ProjectileVisualRow row = capture.rows[0];
        Check(capture.role == "A" && capture.floor == 2 && capture.frame == 32
            && capture.tick > 0 && capture.frequency > 0 && capture.sampledUtc != null, "capture identity and clock");
        Check(capture.unityTime == 60 && capture.unityUnscaledTime == 70 && capture.shaderGlobalTime.x == 3
            && capture.shaderGlobalTime.y == 60 && capture.shaderGlobalTime.z == 120 && capture.shaderGlobalTime.w == 180,
            "shader time observations retained without normalization");
        Check(row.id == 7 && row.owner == 3 && row.stateSequence == 15 && row.template == 4
            && row.module == 2 && row.variant == 1 && row.wireSpriteId == 71, "wire identity retained");
        Check(row.collection == "nativeCollection" && row.sprite == "nativeBullet"
            && row.spriteId == 71 && row.uvs.Length == 4, "sprite resource and UV retained");
        Check(row.material != null && row.error == null && row.material.shader == "nativeShader",
            "shared renderer material read without instantiation");
        Check(row.material != null && row.definitionMaterial != null && row.definitionMaterial.texture == "nativeAtlas"
            && row.material.keywords[0] == "PALETTE" && row.material.properties.Length == 3,
            "definition material keywords and available properties");
        Check(row.color.r == 0.25f && row.overrideMaterial && row.active && row.rendererEnabled
            && row.position.x == 3, "actual live display state");
        Check(row.material != null && row.material.properties.Length == 3
            && row.material.properties[0].color.r == 0.75f && row.material.properties[1].scalar == 1
            && row.material.properties[2].texture == "nativePalette", "material property values");
        Check(state.projectile.sprite.renderer.sharedMaterial.name == "nativeMaterial"
            && state.projectile.sprite.color.r == 0.25f, "source display state unchanged");
        state.projectile.sprite.renderer.sharedMaterial.hasMainTexture = false;
        row = p.ReadProjectileVisuals("no-main-texture.png").rows[0];
        Check(row.error == null && row.material != null && row.material.texture == null,
            "shader without main texture observed without unknown property access");
        state.projectile.sprite.renderer.sharedMaterial.hasMainTexture = true;
        state.projectile.sprite.renderer.sharedMaterial.hue = true;
        capture = p.ReadProjectileVisuals("hue.png");
        ProjectileVisualMaterial hueMaterial = capture.rows[0].material;
        Check(hueMaterial != null && hueMaterial.properties.Length == 7
            && hueMaterial.properties[2].name == "_HueShift" && hueMaterial.properties[3].name == "_TimeHueShiftFactor"
            && hueMaterial.properties[3].scalar == 2.5f && hueMaterial.properties[4].name == "_SaturationShift"
            && hueMaterial.properties[5].name == "_ValueShift", "actual hue shader properties retained");
        p.CaptureProjectileVisuals("hue.png");
        FullSerializer.fsData hueDocument = FullSerializer.fsJsonParser.Parse(
            File.ReadAllText(Path.Combine(p.output, "projectile-visuals", "hue.png.json")));
        Check(hueDocument.IsDictionary && hueDocument.AsDictionary.ContainsKey("unityTime")
            && hueDocument.AsDictionary.ContainsKey("shaderGlobalTime")
            && hueDocument.AsDictionary["unityTime"].AsDouble == 60
            && hueDocument.AsDictionary["shaderGlobalTime"].AsDictionary["w"].AsDouble == 180,
            "serialized shader clocks retained");
        state.projectile.sprite.renderer.sharedMaterial.hue = false;
        p.role = "B";
        Check(p.ReadProjectileVisuals("client.png").rows[0].id == 90, "client uses remote wire identities");
        p.role = "A";
        state.projectile = null;
        p.host.Add((uint)8, new State { projectile = new Projectile { sprite = null } });
        p.host.Add((uint)9, new object());
        p.host.Add((uint)10, new State());
        capture = p.ReadProjectileVisuals("missing.png");
        Check(capture.rows[0].error == "missing-or-destroyed projectile" && capture.rows[1].error == "missing sprite",
            "missing live resources explicit");
        Check(capture.rows[2].error != null && capture.rows[3].error == null, "row failure does not discard later rows");
        for (uint i = 11; i < 307; i++) p.host.Add(i, new State());
        capture = p.ReadProjectileVisuals("bounded.png");
        Check(capture.totalStates == 300 && capture.rows.Length == 256, "bounded snapshot rows");
        Check(capture.omittedStates == 44, "truncation count explicit");
        p.host = null;
        capture = p.ReadProjectileVisuals("invalid.png");
        Check(capture.error != null && capture.rows.Length == 0, "collection failure explicit");
        p.host = new SortedList();
        capture = p.ReadProjectileVisuals("empty.png");
        Check(capture.error == null && capture.rows.Length == 0 && capture.totalStates == 0, "empty differs from failed");
        int filesBeforeLoad = Directory.GetFiles(Path.Combine(p.output, "projectile-visuals")).Length;
        GameManager.Instance.IsLoadingLevel = true;
        p.CaptureProjectileVisuals("skipped.png");
        Check(!File.Exists(Path.Combine(p.output, "projectile-visuals", "skipped.png.json"))
            && Directory.GetFiles(Path.Combine(p.output, "projectile-visuals")).Length == filesBeforeLoad,
            "loading has no snapshot I/O");
        GameManager.Instance.IsLoadingLevel = false;
        p.CaptureProjectileVisuals("sample.png");
        Check(File.Exists(Path.Combine(p.output, "projectile-visuals", "sample.png.json"))
            && !Directory.Exists(Path.Combine(p.output, "capture-requests")), "sidecar separate from capture request queue");
        List<FullSerializer.fsData> serializedRows = SerializedRows(p.output, "sample");
        Check(serializedRows != null && serializedRows.Count == 0, "serialized empty rows present");
        p.host.Add(uint.MaxValue, new State());
        State serializedState = (State)p.host[uint.MaxValue];
        serializedState.projectile.sprite.definition.name = "quote\" slash\\ newline\n \u86c7";
        p.CaptureProjectileVisuals("populated.png");
        serializedRows = SerializedRows(p.output, "populated");
        Check(serializedRows != null && serializedRows.Count == 1
            && serializedRows[0].AsDictionary["id"].AsInt64 == uint.MaxValue
            && serializedRows[0].AsDictionary["uvs"].AsList.Count == 4
            && serializedRows[0].AsDictionary["sprite"].AsString == serializedState.projectile.sprite.definition.name
            && serializedRows[0].AsDictionary["material"].IsDictionary
            && serializedRows[0].AsDictionary["material"].AsDictionary["properties"].AsList.Count == 3,
            "serialized populated row complete");
        p.host.Add((uint)3, new State { projectile = null });
        p.CaptureProjectileVisuals("missing-row.png");
        serializedRows = SerializedRows(p.output, "missing-row");
        Check(serializedRows != null && serializedRows.Count == 2
            && serializedRows[0].AsDictionary["error"].AsString == "missing-or-destroyed projectile"
            && serializedRows[1].AsDictionary["error"].IsNull, "serialized resource errors retained");
        Shot localShot = new Shot(), teammateShot = new Shot();
        teammateShot.frame.owner = 5;
        teammateShot.visual.Collection.name = "teammateCollection";
        teammateShot.visual.renderer.sharedMaterial.name = "teammateMaterial";
        p.localShots.Add(0, localShot); p.teammateShots.Add(0, teammateShot);
        capture = p.ReadProjectileVisuals("player-host.png");
        Check(capture.localPlayerRows.Length == 1 && capture.localPlayerRows[0].id == 19
            && capture.localPlayerRows[0].owner == 0 && capture.localPlayerRows[0].error == null,
            "host player identity uses sender slot not frame owner");
        Check(capture.teammateRows.Length == 1 && capture.teammateRows[0].owner == 5
            && capture.teammateRows[0].collection == "teammateCollection"
            && capture.teammateRows[0].material != null
            && capture.teammateRows[0].material.name == "teammateMaterial", "teammate actual visual not template sampled");
        p.role = "B";
        capture = p.ReadProjectileVisuals("player-client.png");
        Check(capture.localPlayerRows[0].owner == 5 && capture.localPlayerRows[0].id == 19,
            "client player identity uses actual slot");
        p.role = "A";
        localShot.frame.projectile.childSprite = localShot.frame.projectile.sprite;
        localShot.frame.projectile.sprite = null;
        Check(p.ReadProjectileVisuals("child.png").localPlayerRows[0].error == null,
            "local child sprite fallback retained");
        p.CaptureProjectileVisuals("players.png");
        serializedRows = SerializedRows(p.output, "players", "localPlayerRows");
        List<FullSerializer.fsData> teammateRows = SerializedRows(p.output, "players", "teammateRows");
        Check(serializedRows != null && serializedRows.Count == 1
            && serializedRows[0].AsDictionary["owner"].AsInt64 == 0
            && teammateRows != null && teammateRows.Count == 1
            && teammateRows[0].AsDictionary["owner"].AsInt64 == 5, "serialized player channels retained separately");
        localShot.frame.projectile = null;
        teammateShot.visual = null;
        p.localShots.Add(1, new Shot());
        capture = p.ReadProjectileVisuals("player-missing.png");
        Check(capture.localPlayerRows[0].error == "missing-or-destroyed projectile"
            && capture.localPlayerRows[1].error == null && capture.teammateRows[0].error == "missing sprite",
            "player missing resources do not discard other shots");
        for (int i = 2; i < 300; i++) p.localShots.Add(i, new Shot());
        capture = p.ReadProjectileVisuals("player-cap.png");
        Check(capture.localPlayerTotal == 300 && capture.localPlayerRows.Length == 256
            && capture.localPlayerOmitted == 44, "player snapshot independently bounded");
        p.localShots = null;
        capture = p.ReadProjectileVisuals("player-invalid.png");
        Check(capture.localPlayerError != null && capture.localPlayerRows.Length == 0
            && capture.teammateError == null && capture.teammateRows.Length == 1,
            "player collection failure explicit and isolated");
        p.localShots = new SortedList(); p.teammateShots = new SortedList();
        serializedState.projectile.sprite.color.r = float.NaN;
        bool rejected = false;
        try { p.CaptureProjectileVisuals("nonfinite.png"); }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected, "nonfinite evidence rejected instead of invalid JSON");
        Console.WriteLine("PROJECTILE-VISUAL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
