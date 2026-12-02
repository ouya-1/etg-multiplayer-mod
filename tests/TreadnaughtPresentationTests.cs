using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// 同一生产模块分别编译到引擎桩执行测试及真实 API 编译。桩不复制表现实现。
#if !TREADNAUGHT_REAL_API
namespace UnityEngine
{
    public class Object
    {
        public string name;
        public bool destroyed;
        public static bool operator ==(Object a, Object b)
        { bool x = ReferenceEquals(a, null) || a.destroyed, y = ReferenceEquals(b, null) || b.destroyed; return x || y ? x == y : ReferenceEquals(a, b); }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static void Destroy(Object value)
        {
            if (ReferenceEquals(value, null)) return;
            value.destroyed = true; GameObject go = value as GameObject;
            if (!ReferenceEquals(go, null)) { go.activeInHierarchy = false; foreach (Component component in go.components) component.destroyed = true; }
        }
        public static T[] FindObjectsOfType<T>() where T : class
        {
            var result = new List<T>();
            foreach (GameObject go in GameObject.all)
                if (!go.destroyed && go.activeInHierarchy && !go.asset)
                    foreach (Component component in go.components) if (component is T && !component.destroyed) result.Add(component as T);
            return result.ToArray();
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public Renderer renderer { get { return GetComponent<Renderer>(); } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T[] GetComponents<T>() where T : class { return gameObject.GetComponents<T>(); }
        public T[] GetComponentsInChildren<T>(bool inactive) where T : class { return gameObject.GetComponentsInChildren<T>(inactive); }
    }
    public class Transform : Object
    {
        public GameObject gameObject;
        public Transform parent;
        public Vector3 position, eulerAngles;
        public Vector3 localScale = new Vector3(1, 1, 1);
        public Vector3 lossyScale { get { return localScale; } }
        public Quaternion rotation { get { return Quaternion.Euler(0, 0, eulerAngles.z); } set { eulerAngles.z = value.z; } }
    }
    public class GameObject : Object
    {
        public static readonly List<GameObject> all = new List<GameObject>();
        public readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public bool activeInHierarchy = true, asset;
        public int layer;
        public GameObject(string name) { this.name = name; transform = new Transform { gameObject = this }; all.Add(this); AddComponent<Renderer>(); }
        public T AddComponent<T>() where T : Component, new() { T value = new T { gameObject = this }; components.Add(value); return value; }
        public T GetComponent<T>() where T : class { foreach (Component value in components) if (value is T && !value.destroyed) return value as T; return null; }
        public T[] GetComponents<T>() where T : class { var result = new List<T>(); foreach (Component value in components) if (value is T && !value.destroyed) result.Add(value as T); return result.ToArray(); }
        public T[] GetComponentsInChildren<T>(bool inactive) where T : class
        {
            var result = new List<T>();
            foreach (GameObject go in all)
            {
                if (go.destroyed || (!inactive && !go.activeInHierarchy)) continue;
                for (Transform t = go.transform; t != null; t = t.parent)
                    if (t == transform) { result.AddRange(go.GetComponents<T>()); break; }
            }
            return result.ToArray();
        }
    }
    public class Material : Object { public Shader shader; public Texture mainTexture; }
    public class Shader : Object { }
    public class Texture : Object { }
    public class Renderer : Component { public bool enabled = true; public Material sharedMaterial; }
    public class BoxCollider : Component { }
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 one { get { return new Vector3(1, 1, 1); } }
        public static Vector3 operator *(Vector3 v, float s) { return new Vector3(v.x * s, v.y * s, v.z * s); }
    }
    public struct Quaternion { public float x, y, z, w; public static Quaternion Euler(float x, float y, float z) { return new Quaternion { x = x, y = y, z = z }; } }
    public struct Color32 { public byte r, g, b, a; public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; } }
    public static class Time { public static float unscaledTime; }
    public class ParticleSystem : Component
    {
        public bool emits, isPlaying = true;
        public MainModule main = new MainModule { maxParticles = 128, duration = 1, loop = true };
        public EmissionModule emission { get { return new EmissionModule(this); } }
        public struct MainModule { public int maxParticles, simulationSpace, scalingMode; public float duration; public bool loop; }
        public struct EmissionModule
        {
            private readonly ParticleSystem system;
            public EmissionModule(ParticleSystem system) { this.system = system; }
            public bool enabled { get { return system.emits; } set { system.emits = value; } }
        }
    }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); }
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public); }
        public static MethodInfo Method(Type type, string name, Type[] args) { return type.GetMethod(name, args); }
    }
    public class HarmonyMethod { public string Name; public HarmonyMethod(Type type, string name) { Name = name; } }
    public class Harmony
    {
        public readonly List<string> hooks = new List<string>();
        public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod finalizer = null)
        { if (method == null) throw new Exception("missing method"); hooks.Add(method.Name); }
    }
}
public class tk2dSpriteDefinition
{
    public enum ColliderType { None, Box, Mesh }
    public ColliderType colliderType;
    public string name = "frame";
    public Material material;
    public Material materialInst { get { return material; } }
    public Vector3 position0 = new Vector3(1, 2, 3), position1, position2, position3;
    public Vector2[] uvs = new[] { new Vector2(.1f, .2f) };
}
public class tk2dSpriteCollectionData : UnityEngine.Object { public tk2dSpriteDefinition[] spriteDefinitions; }
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dBaseSprite : Component
{
    public tk2dSpriteDefinition CurrentSprite { get { return Collection.spriteDefinitions[spriteId]; } }
    public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_SIMPLE }
    public SpriteMaterialOverrideMode OverrideMaterialMode { get { return usesOverrideMaterial ? SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE : SpriteMaterialOverrideMode.NONE; } }
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public bool IsOutlineSprite, FlipX, FlipY, IsPerpendicular, usesOverrideMaterial, ignoresTiltworldDepth;
    public float HeightOffGround;
    public Color32 color = new Color32(255, 255, 255, 255);
    public void SetSprite(tk2dSpriteCollectionData collection, int id)
    { Collection = collection; spriteId = id; renderer.sharedMaterial = collection.spriteDefinitions[id].material; if (collection.spriteDefinitions[id].colliderType != tk2dSpriteDefinition.ColliderType.None) gameObject.AddComponent<BoxCollider>(); }
    public void UpdateZDepthAttached(float z, float y, bool perpendicular) { }
}
public class tk2dSpriteAnimator : Component
{
    public tk2dSpriteAnimation Library;
    public int DefaultClipId;
    public tk2dSpriteAnimationClip DefaultClip
    { get { return Library == null || Library.clips == null || DefaultClipId < 0 || DefaultClipId >= Library.clips.Length ? null : Library.clips[DefaultClipId]; } }
}
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
public class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; }
public class HealthHaver { public bool IsDead; }
public class AIActor : Component { public object CompanionOwner; public bool IsGone; public HealthHaver healthHaver = new HealthHaver(); }
public class TankTreaderController : Component
{
    public GameObject hatchPopObject;
    public VFXPool hatchPopVfx;
    public tk2dSpriteAnimator hatch;
    private ParticleSystem[] m_exhaustParticleSystems;
    public int UpdateCalls;
    public void SetExhaust(ParticleSystem[] values) { m_exhaustParticleSystems = values; }
    public void Update() { UpdateCalls++; }
    private IEnumerator PopHatchCR() { yield return null; }
}
public class VFXObject { public GameObject effect; }
public class VFXComplex { public VFXObject[] effects; public delegate GameObject SpawnMethod(GameObject go, Vector3 pos, Quaternion rotation, bool ignoresPools); }
public class VFXPool
{
    public VFXComplex[] effects;
    public void SpawnAtLocalPosition(Vector3 position, float rotation, Transform parent, Vector2? normal,
        Vector2? velocity, bool keepReferences, VFXComplex.SpawnMethod method, bool ignoresPools) { }
}
public static class SpawnManager
{
    public static GameObject SpawnVFX(GameObject prefab, Vector3 pos, Quaternion rotation, bool ignoresPools) { return null; }
    public static void Despawn(GameObject go) { }
    public static void Despawn(GameObject go, PathologicalGames.PrefabPool pool) { }
}
namespace PathologicalGames
{
    public class PrefabPool
    {
        public void DespawnInstance(Transform xform, bool all) { }
        public Transform SpawnInstance(Vector3 pos, Quaternion rotation) { return null; }
    }
}
#endif

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient, hosting, sessionStarted = true, ready = true;
        public int hostFloorCounter = 7, myFloor = 7;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private sealed class EnemyState { public AIActor actor; public int floor = 7; public bool visible = true; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, EnemyState> hostBossCandidates = new Dictionary<int, EnemyState>();
        private bool HasLiveBosses { get { return hostBossCandidates.Count != 0; } }
        private readonly HashSet<int> tombstones = new HashSet<int>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<string> logs = new List<string>();
        private bool CanCreateEnemyDummies() { return ready; }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }
        private void LogBoth(string value) { logs.Add(value); }
        private bool TryFindEnemyActor(AIActor actor, out int id)
        { foreach (var pair in enemyStates) if (pair.Value.actor == actor) { id = pair.Key; return true; } id = -1; return false; }
#if !TREADNAUGHT_REAL_API
        private static int checks, failures;
        private static void Check(bool value, string name) { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + name); } }
        private static Material Material(string name)
        { return new Material { name = name, shader = new Shader { name = "sprite-shader" }, mainTexture = new Texture { name = "atlas" } }; }
        private static GameObject Prefab(string name, int layer, tk2dSpriteCollectionData collection)
        {
            GameObject go = new GameObject(name) { asset = true, layer = layer };
            tk2dSprite sprite = go.AddComponent<tk2dSprite>(); sprite.SetSprite(collection, 0);
            go.AddComponent<tk2dSpriteAnimator>().Library = new tk2dSpriteAnimation { clips = new[] {
                new tk2dSpriteAnimationClip { frames = new[] { new tk2dSpriteAnimationFrame { spriteCollection = collection } } } } };
            return go;
        }
        private TankTreaderController AddTank(int id, GameObject fly, GameObject pop)
        {
            GameObject go = new GameObject("tank-" + id); AIActor actor = go.AddComponent<AIActor>();
            TankTreaderController tank = go.AddComponent<TankTreaderController>(); tank.hatchPopObject = fly;
            tank.hatchPopVfx = new VFXPool { effects = new[] { new VFXComplex { effects = new[] { new VFXObject { effect = pop } } } } };
            GameObject hatch = new GameObject("hatch"); hatch.transform.parent = go.transform; tank.hatch = hatch.AddComponent<tk2dSpriteAnimator>();
            var exhaust = new GameObject("exhaust"); exhaust.transform.parent = go.transform;
            exhaust.GetComponent<Renderer>().sharedMaterial = Material("exhaust-material");
            var system = exhaust.AddComponent<ParticleSystem>(); tank.SetExhaust(new[] { system });
            enemyStates[id] = new EnemyState { actor = actor };
            if (hosting) hostBossCandidates[id] = enemyStates[id];
            return tank;
        }
        private static tk2dSprite NativeSprite(GameObject prefab, string suffix)
        {
            GameObject go = new GameObject(prefab.name + "(Clone)" + suffix) { layer = prefab.layer };
            tk2dSprite sprite = go.AddComponent<tk2dSprite>(); sprite.SetSprite(prefab.GetComponent<tk2dSprite>().Collection, 1);
            sprite.transform.position = new Vector3(12, 23, 34);
            sprite.HeightOffGround = 7; return sprite;
        }
        private static TreadnaughtPresentationWire.Frame Last(EtgMultiplayerPlugin plugin)
        { TreadnaughtPresentationWire.Frame frame; TreadnaughtPresentationWire.TryRead(plugin.sent[plugin.sent.Count - 1], ProtocolRevision, out frame); return frame; }
        private sealed class NativeStep : IEnumerator, IDisposable
        {
            public int steps, disposals, resets;
            public Action<int> advance;
            public object value = new object();
            public object Current { get { return value; } }
            public bool MoveNext() { steps++; if (advance != null) advance(steps); return steps < 3; }
            public void Reset() { resets++; }
            public void Dispose() { disposals++; }
        }
        private static void RuntimeCases()
        {
            var material = Material("hatch-material");
            var collection = new tk2dSpriteCollectionData { name = "hatch-collection", spriteDefinitions = new[] {
                new tk2dSpriteDefinition { material = material, name = "hatch0" }, new tk2dSpriteDefinition { material = material, name = "hatch1" } } };
            var fly = Prefab("fly-hatch", 9, collection); var pop = Prefab("pop-vfx", 12, collection);
            var host = new EtgMultiplayerPlugin { hosting = true }; Instance = host;
            var tank = host.AddTank(0, fly, pop); var exhaust = tank.GetComponentsInChildren<ParticleSystem>(true)[0];
            var harmony = new HarmonyLib.Harmony(); host.InstallTreadnaughtPresentationHooks(harmony);
            Check(harmony.hooks.Count == 7 && harmony.hooks.Contains("PopHatchCR") && harmony.hooks.Contains("SpawnVFX"), "runtime exact hooks");
            Time.unscaledTime = 1; host.TickTreadnaughtPresentation(.05f);
            Check(host.sent.Count == 1 && Last(host).Particles[0].Flags == 6 && Last(host).Enemy == 0, "runtime actual emission off no predicate guess");
            exhaust.emits = true; Time.unscaledTime += .06f; host.TickTreadnaughtPresentation(.05f);
            Check(Last(host).Particles[0].Flags == 7 && tank.UpdateCalls == 0, "runtime actual emission on no native Update");
            var hostActor = tank.GetComponent<AIActor>();
            hostActor.IsGone = true; exhaust.renderer.enabled = false;
            Time.unscaledTime += .06f; host.TickTreadnaughtPresentation(.05f);
            Check(Last(host).Particles[0].Flags == 5 && Last(host).Sprites.Length == 0,
                "runtime hidden living actor preserves actual exhaust flags");
            hostActor.healthHaver.IsDead = true;
            Time.unscaledTime += .06f; host.TickTreadnaughtPresentation(.05f);
            Check(Last(host).Particles[0].Flags == 0, "runtime dead actor exhaust remains suppressed");
            hostActor.healthHaver.IsDead = false; hostActor.IsGone = false; exhaust.renderer.enabled = true;
            int authoredPopLayer = pop.layer; pop.layer = 0;
            var pooledPart = TreadnaughtPresentationWireTests.Frame(1).Sprites[0];
            pooledPart.Kind = TreadnaughtPresentationWire.Pop; pooledPart.Frame = 1; pooledPart.Layer = 22;
            pooledPart.Collection = TreadnaughtCollectionKey(collection, 1);
            pooledPart.Material = TreadnaughtMaterialKey(material);
            tk2dSprite pooledTemplate; tk2dSpriteCollectionData pooledCollection; Material pooledMaterial;
            Check(TreadnaughtResolveSprite(tank, pooledPart, out pooledTemplate, out pooledCollection, out pooledMaterial)
                && object.ReferenceEquals(pooledCollection, collection), "runtime native pop layer differs from asset");
            pooledPart.Layer = 13;
            Check(!TreadnaughtResolveSprite(tank, pooledPart, out pooledTemplate, out pooledCollection, out pooledMaterial),
                "runtime unrelated pop layer still rejected");
            // The real effect has 1350 shared-library frames but only seven declared frames.
            var popAnimator = pop.GetComponent<tk2dSpriteAnimator>();
            var popLibrary = popAnimator.Library; int popDefaultClip = popAnimator.DefaultClipId;
            var declaredFrames = new tk2dSpriteAnimationFrame[7];
            var unrelatedFrames = new tk2dSpriteAnimationFrame[1343];
            for (int i = 0; i < declaredFrames.Length; i++) declaredFrames[i] = new tk2dSpriteAnimationFrame { spriteCollection = collection };
            for (int i = 0; i < unrelatedFrames.Length; i++) unrelatedFrames[i] = new tk2dSpriteAnimationFrame { spriteCollection = collection };
            popAnimator.Library = new tk2dSpriteAnimation { clips = new[] {
                new tk2dSpriteAnimationClip { frames = declaredFrames }, new tk2dSpriteAnimationClip { frames = unrelatedFrames } } };
            pooledPart.Layer = 22;
            Check(TreadnaughtResolveSprite(tank, pooledPart, out pooledTemplate, out pooledCollection, out pooledMaterial)
                && object.ReferenceEquals(pooledCollection, collection), "runtime declared clip survives shared library capacity");
            var conflictingCollection = new tk2dSpriteCollectionData { name = collection.name, spriteDefinitions = collection.spriteDefinitions };
            declaredFrames[0].spriteCollection = conflictingCollection;
            Check(!TreadnaughtResolveSprite(tank, pooledPart, out pooledTemplate, out pooledCollection, out pooledMaterial),
                "runtime declared clip resource conflict rejected");
            declaredFrames[0].spriteCollection = collection;
            popAnimator.DefaultClipId = -1;
            Check(!TreadnaughtResolveSprite(tank, pooledPart, out pooledTemplate, out pooledCollection, out pooledMaterial),
                "runtime undeclared default clip rejected");
            popAnimator.DefaultClipId = 0;
            var tooManyFrames = new tk2dSpriteAnimationFrame[513];
            for (int i = 0; i < tooManyFrames.Length; i++) tooManyFrames[i] = new tk2dSpriteAnimationFrame { spriteCollection = collection };
            popAnimator.Library.clips[0].frames = tooManyFrames;
            Check(!TreadnaughtResolveSprite(tank, pooledPart, out pooledTemplate, out pooledCollection, out pooledMaterial),
                "runtime declared clip frame capacity rejected");
            popAnimator.Library = popLibrary; popAnimator.DefaultClipId = popDefaultClip;
            pop.layer = authoredPopLayer;
            int sentBefore = host.sent.Count;
            Time.unscaledTime += .06f;
            tk2dSprite nativeFly = null, nativePop = null;
            var native = new NativeStep { advance = delegate(int step) {
                if (step != 1) return;
                bool poolPrior; TreadnaughtPoolPrefix(tank.hatchPopVfx, tank.hatch.transform, out poolPrior);
                try
                {
                    nativePop = NativeSprite(pop, "");
                    TreadnaughtPopSpawnPostfix(pop, nativePop.gameObject);
                    nativePop.transform.position = new Vector3(41, 42, 43); // caller-finalized native pose
                    nativePop.transform.localScale = new Vector3(.4f, .6f, 1); // pooled VFX, not the flying hatch
                }
                finally { TreadnaughtPoolFinalizer(null, poolPrior); }
                nativeFly = NativeSprite(fly, "3");
                NativeHatchScale.Apply(nativeFly, .625f, 1f); // real PopHatchCR scale write, mid-flight sample
            } };
            IEnumerator wrapped = native; TreadnaughtPopIteratorPostfix(tank, ref wrapped);
            Check(wrapped.MoveNext() && native.steps == 1 && wrapped.Current == native.value && treadnaughtScope == null
                && !treadnaughtPoolScope, "runtime iterator once and scope restored");
            Check(host.sent.Count == sentBefore && host.treadnaughtOwners[0].sources.Count == 2, "runtime capture waits for native final pose");
            Time.unscaledTime += .06f; host.TickTreadnaughtPresentation(.05f);
            var frame = Last(host);
            Check(frame.Sprites.Length == 2 && frame.Sprites[0].X == 41 && frame.Sprites[1].Height == 7,
                "runtime pop/flyer native final sprite states");
            // Rejecting the first resource map must halt prefab-default emission,
            // not only systems that a prior good snapshot happened to enroll.
            for (int failureKind = 0; failureKind < 2; failureKind++)
            {
                var rejectedClient = new EtgMultiplayerPlugin { IsClient = true };
                var rejectedTank = rejectedClient.AddTank(2, fly, pop);
                var rejectedSystem = rejectedTank.GetComponentsInChildren<ParticleSystem>(true)[0];
                rejectedSystem.emits = true; rejectedSystem.renderer.enabled = true;
                if (failureKind == 0) rejectedSystem.renderer.sharedMaterial = null;
                else rejectedSystem.renderer.sharedMaterial.shader = null;
                var rejectedFrame = Last(host); rejectedFrame.Enemy = 2;
                foreach (TreadnaughtPresentationWire.Particle particle in rejectedFrame.Particles)
                    particle.Flags = (byte)(particle.Flags & ~TreadnaughtPresentationWire.Emission);
                rejectedClient.HandleTreadnaughtPresentation(TreadnaughtPresentationWire.Encode(rejectedFrame, ProtocolRevision));
                rejectedClient.TickTreadnaughtPresentation(.05f);
                Check(!rejectedSystem.emits && !rejectedSystem.renderer.enabled && rejectedClient.treadnaughtApply == 0,
                    "runtime first failed map halts local default emission");
                rejectedSystem.emits = true; Time.unscaledTime += .36f;
                rejectedClient.TickTreadnaughtPresentation(.05f);
                Check(!rejectedSystem.emits, "runtime stale halts never enrolled emission");
                rejectedSystem.emits = true; rejectedClient.ClearTreadnaughtPresentation();
                Check(!rejectedSystem.emits, "runtime clear halts never enrolled emission");
            }
            var client = new EtgMultiplayerPlugin { IsClient = true }; var clientTank = client.AddTank(0, fly, pop);
            var clientExhaust = clientTank.GetComponentsInChildren<ParticleSystem>(true)[0];
            client.HandleTreadnaughtPresentation(host.sent[host.sent.Count - 1]);
            Check(client.treadnaughtRx == 1 && client.treadnaughtApply == 0 && !clientExhaust.emits, "runtime receive is not draw");
            client.TickTreadnaughtPresentation(.05f);
            Check(client.treadnaughtApply == 1 && clientExhaust.emits && clientExhaust.renderer.enabled, "runtime particle positive");
            var view = client.treadnaughtViews[0];
            Check(view.sprites.Count == 2 && client.treadnaughtFlyer == 1 && client.treadnaughtPop == 1, "runtime flyer/pop drawn counters");
            foreach (var part in frame.Sprites)
            {
                var sprite = view.sprites[part.Id];
                Check(sprite.renderer.enabled && sprite.spriteId == part.Frame && sprite.gameObject.layer == part.Layer
                    && sprite.transform.position.x == part.X && sprite.transform.localScale.x == part.ScaleX,
                    "runtime exact pose/frame/scale/layer");
                var scale = sprite.transform.localScale;
                if (part.Kind == TreadnaughtPresentationWire.Flyer)
                {
                    var expected = nativeFly.transform.localScale;
                    Check(expected.x == .375f && expected.y == expected.x && expected.z == expected.x
                        && scale.x == expected.x && scale.y == expected.y && scale.z == expected.z,
                        "runtime flying hatch replays native uniform scale");
                }
                else
                {
                    var expected = nativePop.transform.localScale;
                    Check(scale.x == expected.x && scale.y == expected.y && scale.z == expected.z,
                        "runtime pooled pop keeps independent XY and unit Z");
                }
                Check(sprite.gameObject.name == "EtgmTreadnaught_0_" + part.Kind + "_" + part.Id
                    && sprite.transform.parent == null && sprite.GetComponent<tk2dSpriteAnimator>() == null
                    && sprite.GetComponent<AIActor>() == null && sprite.GetComponent<BoxCollider>() == null, "runtime pure detached sprite");
            }
            exhaust.emits = false; exhaust.renderer.enabled = false; Time.unscaledTime += .06f; host.TickTreadnaughtPresentation(.05f);
            client.HandleTreadnaughtPresentation(host.sent[host.sent.Count - 1]); client.TickTreadnaughtPresentation(.05f);
            Check(!clientExhaust.emits && !clientExhaust.renderer.enabled, "runtime particle negative");
            exhaust.emits = true; exhaust.renderer.enabled = true; Time.unscaledTime += .06f; host.TickTreadnaughtPresentation(.05f);
            client.HandleTreadnaughtPresentation(host.sent[host.sent.Count - 1]); client.TickTreadnaughtPresentation(.05f);
            int applies = client.treadnaughtApply; Material good = clientExhaust.renderer.sharedMaterial;
            clientExhaust.renderer.sharedMaterial = Material("unknown-material"); client.TickTreadnaughtPresentation(.05f);
            Check(!clientExhaust.emits && !view.sprites[0].renderer.enabled && client.treadnaughtApply == applies, "runtime resource rejection atomic hide");
            clientExhaust.renderer.sharedMaterial = good; client.TickTreadnaughtPresentation(.05f);
            Check(clientExhaust.emits, "runtime valid resource recovers");
            var invalidChild = new GameObject("unmapped-exhaust"); invalidChild.transform.parent = clientTank.transform;
            var invalidSystem = invalidChild.AddComponent<ParticleSystem>(); invalidSystem.emits = true;
            invalidSystem.renderer.sharedMaterial = null;
            clientTank.SetExhaust(new[] { invalidSystem }); client.TickTreadnaughtPresentation(.05f);
            Check(!invalidSystem.emits && !invalidSystem.renderer.enabled && !clientExhaust.emits,
                "runtime newly invalid map halts unenrolled replacement emitter");
            UnityEngine.Object.Destroy(invalidChild); clientTank.SetExhaust(new[] { clientExhaust });
            client.TickTreadnaughtPresentation(.05f);
            frame = Last(host); frame.Sequence++; frame.Sprites[0].Material ^= 1;
            client.HandleTreadnaughtPresentation(TreadnaughtPresentationWire.Encode(frame, ProtocolRevision)); client.TickTreadnaughtPresentation(.05f);
            Check(!clientExhaust.emits && !view.sprites[0].renderer.enabled, "runtime unknown sprite material rejected");
            frame = Last(host); frame.Sequence += 2; frame.Sprites[0].Layer = 13;
            client.HandleTreadnaughtPresentation(TreadnaughtPresentationWire.Encode(frame, ProtocolRevision)); client.TickTreadnaughtPresentation(.05f);
            Check(!clientExhaust.emits, "runtime same collection/frame wrong layer rejected");
            frame = Last(host); frame.Sequence += 3;
            client.HandleTreadnaughtPresentation(TreadnaughtPresentationWire.Encode(frame, ProtocolRevision)); client.TickTreadnaughtPresentation(.05f);
            Check(clientExhaust.emits, "runtime fresh snapshot restores after rejected resource");
            float at = Time.unscaledTime; Time.unscaledTime += .36f;
            client.HandleTreadnaughtPresentation(TreadnaughtPresentationWire.Encode(frame, ProtocolRevision)); client.TickTreadnaughtPresentation(.05f);
            Check(!clientExhaust.emits && !view.sprites[0].renderer.enabled && client.treadnaughtStale == 1, "runtime stale stops owned emission and views");
            UnityEngine.Object.Destroy(nativeFly.gameObject); TreadnaughtEffectRetired(nativePop.gameObject);
            Time.unscaledTime += .06f; host.TickTreadnaughtPresentation(.05f);
            frame = Last(host); frame.Sequence += 10; frame.Particles[0].Flags = 0;
            client.HandleTreadnaughtPresentation(TreadnaughtPresentationWire.Encode(frame, ProtocolRevision)); client.TickTreadnaughtPresentation(.05f);
            Check(view.sprites.Count == 0 && !clientExhaust.emits && frame.Sprites.Length == 0, "runtime native end removes replay");
            // A resource changed to a collider is rejected before AddComponent/SetSprite.
            collection.spriteDefinitions[1].colliderType = tk2dSpriteDefinition.ColliderType.Box;
            tk2dSprite source; tk2dSpriteCollectionData resolved; Material resolvedMaterial;
            var partToResolve = TreadnaughtPresentationWireTests.Frame(1).Sprites[0]; partToResolve.Frame = 1;
            partToResolve.Collection = TreadnaughtCollectionKey(collection, 1); partToResolve.Material = TreadnaughtMaterialKey(material); partToResolve.Layer = 9;
            Check(!TreadnaughtResolveSprite(tank, partToResolve, out source, out resolved, out resolvedMaterial), "runtime collider resource rejected");
            collection.spriteDefinitions[1].colliderType = tk2dSpriteDefinition.ColliderType.None;
            // Same name/frame but changed geometry changes the resource fingerprint.
            uint fingerprint = TreadnaughtCollectionKey(collection, 1); collection.spriteDefinitions[1].uvs[0] = new Vector2(.9f, .9f);
            Check(fingerprint != TreadnaughtCollectionKey(collection, 1), "runtime resource fingerprint not just collection name");
            var owner = host.treadnaughtOwners[0];
            TreadnaughtOwner outer = new TreadnaughtOwner(); treadnaughtScope = outer; treadnaughtPoolScope = true;
            var boom = new InvalidOperationException("native-boom");
            var throwing = new NativeStep { advance = delegate(int step) { throw boom; } };
            IEnumerator fault = new TreadnaughtIterator(host, owner, throwing);
            Exception observed = null; try { fault.MoveNext(); } catch (Exception e) { observed = e; }
            Check(object.ReferenceEquals(observed, boom) && throwing.steps == 1 && treadnaughtScope == outer && treadnaughtPoolScope,
                "runtime native exception scope and advancement preserved");
            treadnaughtScope = null; treadnaughtPoolScope = false;
            ((IDisposable)fault).Dispose(); fault.Reset(); Check(throwing.disposals == 1 && throwing.resets == 1, "runtime dispose/reset delegated");
            var twins = new NativeStep { advance = delegate(int step) { NativeSprite(fly, "10"); NativeSprite(fly, "11"); } };
            IEnumerator ambiguous = new TreadnaughtIterator(host, owner, twins); int countBefore = owner.sources.Count;
            ambiguous.MoveNext(); Check(owner.sources.Count == countBefore, "runtime ambiguous flyer fail closed");
            client.tombstones.Add(0); frame.Sequence += 1; client.HandleTreadnaughtPresentation(TreadnaughtPresentationWire.Encode(frame, ProtocolRevision));
            client.TickTreadnaughtPresentation(.05f); Check(client.treadnaughtViews.Count == 0, "runtime tombstone cannot draw");
            client.ClearTreadnaughtPresentation(); Check(client.treadnaughtViews.Count == 0 && !clientExhaust.emits, "runtime clear stops owned systems");
            client.tombstones.Clear(); client.enemyStates[0].floor = 6; client.HandleTreadnaughtPresentation(TreadnaughtPresentationWire.Encode(frame, ProtocolRevision));
            Check(client.treadnaughtViews.Count == 0, "runtime old floor rejected"); client.enemyStates[0].floor = 7;
            client.HandleTreadnaughtPresentation(TreadnaughtPresentationWire.Encode(frame, ProtocolRevision)); client.TickTreadnaughtPresentation(.05f);
            var replacement = client.AddTank(0, fly, pop); client.TickTreadnaughtPresentation(.05f);
            Check(client.treadnaughtViews.Count == 0 && !replacement.GetComponentsInChildren<ParticleSystem>(true)[0].emits,
                "runtime replacement actor cannot inherit view");
            host.ClearTreadnaughtPresentation(); countBefore = owner.sources.Count;
            var staleStep = new NativeStep { advance = delegate(int step) { NativeSprite(fly, "20"); } };
            new TreadnaughtIterator(host, owner, staleStep).MoveNext();
            Check(owner.sources.Count == countBefore && staleStep.steps == 1, "runtime cleared capture cannot enroll stale actor");
            for (int i = 1; i <= 32; i++) host.AddTank(i, fly, pop);
            host.TickTreadnaughtPresentation(.05f); Check(host.treadnaughtOwners.Count == 32, "runtime owner capacity");
            host.sessionStarted = false; host.TickTreadnaughtPresentation(.05f);
            Check(host.treadnaughtOwners.Count == 0 && host.treadnaughtViews.Count == 0, "runtime session clear");
        }
        public static int Main()
        {
            try { TreadnaughtPresentationWireTests.Run(Check, ProtocolRevision); RuntimeCases(); }
            catch (Exception e) { failures++; Console.WriteLine("UNEXPECTED " + e); }
            Console.WriteLine("Treadnaught presentation: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
#endif
    }
}
