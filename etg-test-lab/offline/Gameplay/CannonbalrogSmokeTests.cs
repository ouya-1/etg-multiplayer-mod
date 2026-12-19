using System;
using System.Collections.Generic;
using System.Linq;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static int cloneCalls, failCloneAt, unsafeActivation;
        public static GameObject Instantiate(GameObject source, Transform parent)
        {
            cloneCalls++;
            if (failCloneAt == cloneCalls) throw new InvalidOperationException("fixture clone failure");
            var clone = Clone(source, parent);
            if (clone.activeInHierarchy) unsafeActivation++;
            return clone;
        }
        private static GameObject Clone(GameObject source, Transform parent)
        {
            var clone = new GameObject(source.name) { layer = source.layer, active = source.active };
            clone.transform.parent = parent;
            if (parent != null) parent.children.Add(clone.transform);
            foreach (Component component in source.components)
            {
                if (component is Transform) continue;
                var copy = (Component)Activator.CreateInstance(component.GetType());
                foreach (var field in component.GetType().GetFields())
                {
                    if (field.IsStatic || field.Name == "gameObject") continue;
                    object value = field.GetValue(component);
                    var module = value as ParticleSystem.Module;
                    if (module != null) value = module.Copy();
                    var main = value as ParticleSystem.MainModule;
                    if (main != null) value = main.Copy();
                    var array = value as Array;
                    if (array != null) value = array.Clone();
                    field.SetValue(copy, value);
                }
                copy.gameObject = clone;
                clone.components.Add(copy);
            }
            foreach (Transform child in source.transform.children) Clone(child.gameObject, clone.transform);
            return clone;
        }
        public static void Destroy(Object value) { DestroyImmediate(value); }
        public static void DestroyImmediate(Object value)
        {
            if (ReferenceEquals(value, null)) return;
            value.destroyed = true;
            var node = value as GameObject;
            if (!ReferenceEquals(node, null))
            {
                foreach (Transform child in node.transform.children.ToArray()) DestroyImmediate(child.gameObject);
                foreach (Component component in node.components) component.destroyed = true;
                if (node.transform.parent != null) node.transform.parent.children.Remove(node.transform);
            }
            var part = value as Component;
            if (!ReferenceEquals(part, null)) part.gameObject.components.Remove(part);
        }
        public static bool operator ==(Object a, Object b)
        {
            bool an = ReferenceEquals(a, null) || a.destroyed;
            bool bn = ReferenceEquals(b, null) || b.destroyed;
            return an || bn ? an == bn : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public string name { get { return gameObject.name; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T[] GetComponents<T>() { return gameObject.components.OfType<T>().ToArray(); }
        public T[] GetComponentsInChildren<T>(bool inactive)
        { return gameObject.GetComponentsInChildren<T>(inactive); }
    }
    public class GameObject : Object
    {
        public static readonly List<GameObject> all = new List<GameObject>();
        public string name;
        public int layer;
        public bool active = true;
        public Transform transform;
        public List<Component> components = new List<Component>();
        public GameObject(string name) { this.name = name; transform = AddComponent<Transform>(); all.Add(this); }
        public void SetActive(bool value)
        {
            active = value;
            if (activeInHierarchy && GetComponentsInChildren<MonoBehaviour>(true).Length != 0)
                Object.unsafeActivation++;
        }
        public bool activeInHierarchy { get { return active && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }
        public T AddComponent<T>() where T : Component, new()
        { T value = new T { gameObject = this }; components.Add(value); return value; }
        public T GetComponent<T>() where T : class { return components.OfType<T>().FirstOrDefault(); }
        public T[] GetComponentsInChildren<T>(bool inactive)
        {
            var values = components.OfType<T>().ToList();
            foreach (Transform child in transform.children)
                values.AddRange(child.gameObject.GetComponentsInChildren<T>(inactive));
            return values.ToArray();
        }
        public GameObject AddChild(string name)
        {
            var child = new GameObject(name);
            child.transform.parent = transform;
            transform.children.Add(child.transform);
            return child;
        }
    }
    public class Transform : Component
    {
        public Transform parent;
        public List<Transform> children = new List<Transform>();
        public int childCount { get { return children.Count; } }
        public Transform GetChild(int i) { return children[i]; }
        public Vector3 position, eulerAngles, lossyScale = new Vector3(1, 1, 1);
        public Vector3 localScale = new Vector3(1, 1, 1);
        public Quaternion rotation;
    }
    public struct Quaternion
    {
        public Vector3 euler;
        public static Quaternion Euler(Vector3 value) { return new Quaternion { euler = value }; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public class Material : Object { }
    public class Collider : Component { }
    public class Coroutine : Object
    {
        public System.Collections.IEnumerator routine;
        public bool stopped;
        public bool Advance() { return !stopped && routine.MoveNext(); }
    }
    public class WaitForEndOfFrame { }
    public static class Time
    {
        public static float unscaledTime, readStep;
        private static float realtime;
        public static float realtimeSinceStartup
        {
            get { float value = realtime; realtime += readStep; return value; }
            set { realtime = value; }
        }
    }
    public class MonoBehaviour : Component
    {
        public int starts, stopCalls;
        public Coroutine StartCoroutine(System.Collections.IEnumerator routine)
        {
            starts++;
            var result = new Coroutine { routine = routine };
            routine.MoveNext();
            return result;
        }
        public void StopCoroutine(Coroutine routine)
        {
            stopCalls++;
            routine.stopped = true;
            var disposable = routine.routine as IDisposable;
            if (disposable != null) disposable.Dispose();
        }
    }
    public class UnreviewedBehaviour : Component { }
    public enum ParticleSystemSimulationSpace { Local, World, Custom }
    public enum ParticleSystemRenderMode { Billboard, Mesh }
    public enum ParticleSystemRenderSpace { View, World }
    public class ParticleSystemRenderer : Component
    {
        public Material sharedMaterial = new Material();
        public bool enabled = true;
        public ParticleSystemRenderMode renderMode;
        public ParticleSystemRenderSpace alignment;
        public int sortingOrder, sortingLayerID;
    }
    public class ParticleSystem : Component
    {
        public class MainModule
        {
            public int maxParticles = 5000;
            public ParticleSystemSimulationSpace simulationSpace = ParticleSystemSimulationSpace.World;
            public bool startSize3D, startRotation3D;
            public bool playOnAwake = true;
            public MainModule Copy() { return (MainModule)MemberwiseClone(); }
        }
        public class Module
        {
            public bool enabled;
            public int numTilesX = 8, numTilesY = 1;
            public object authoredCurve = new object();
            public Module Copy() { return (Module)MemberwiseClone(); }
        }
        public MainModule main = new MainModule();
        public Module subEmitters = new Module(), collision = new Module(), trails = new Module(), lights = new Module();
        public Module emission = new Module(), shape = new Module(), velocityOverLifetime = new Module(),
            limitVelocityOverLifetime = new Module(), inheritVelocity = new Module(), forceOverLifetime = new Module(),
            colorOverLifetime = new Module(), colorBySpeed = new Module(), sizeOverLifetime = new Module(),
            sizeBySpeed = new Module(), rotationOverLifetime = new Module(), rotationBySpeed = new Module(),
            externalForces = new Module(), noise = new Module(), trigger = new Module(),
            textureSheetAnimation = new Module();
        public bool useAutoRandomSeed = true, paused;
        public int sets, stops, clears, pauses, plays, simulations;
        public Particle[] lastUpload;
        public bool failSet;
        public void Stop(bool children) { stops++; paused = false; }
        public void Clear(bool children) { clears++; live = new Particle[0]; }
        public void Pause(bool children) { pauses++; paused = true; }
        public void Play(bool children) { plays++; paused = false; }
        public void Simulate(float delta, bool children, bool restart) { simulations++; }
        public void SetParticles(Particle[] buffer, int count)
        {
            if (failSet) throw new InvalidOperationException("fixture setparticles failure");
            lastUpload = buffer; sets++;
            live = buffer.Take(count).ToArray();
        }
        public Particle[] live = new Particle[0];
        public int declaredCount = -1, returnedCount = -1, reads, sizeReads, colorReads;
        public int particleCount { get { return declaredCount < 0 ? live.Length : declaredCount; } }
        public int GetParticles(Particle[] buffer)
        {
            reads++;
            Array.Copy(live, buffer, Math.Min(live.Length, buffer.Length));
            return returnedCount == -1 ? Math.Min(live.Length, buffer.Length) : returnedCount;
        }
        public struct Particle
        {
            public Vector3 position;
            public float rotation, startLifetime, remainingLifetime, startSize, currentSize;
            public uint randomSeed;
            public Color32 startColor, currentColor;
            public float GetCurrentSize(ParticleSystem system) { system.sizeReads++; return currentSize; }
            public Color32 GetCurrentColor(ParticleSystem system) { system.colorReads++; return currentColor; }
        }
    }
}

public class AIActor : Component
{
    public string EnemyGuid = CannonbalrogSmokeResources.Guid;
    public AIAnimator aiAnimator;
    public Component CompanionOwner;
    public bool IsGone;
    public HealthHaver healthHaver;
}
public class HealthHaver { public bool IsDead; }
public class AIAnimator : Component { }
public class PowderSkullParticleController : MonoBehaviour
{
    public AIAnimator ParentAnimator;
    public Transform RotationChild;
    public float VelocityFraction;
}

public static partial class CannonbalrogSmokeTests
{
    static int checks, failures;
    static void Check(bool value, string name)
    { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + name); } }
    static void Reject(Action action, string name)
    {
        bool rejected = false;
        try { action(); }
        catch (InvalidOperationException) { rejected = true; }
        catch (ArgumentException) { rejected = true; }
        Check(rejected, name);
    }
    sealed class Fixture
    {
        public AIActor actor;
        public GameObject main, rotation, trail, room;
        public ParticleSystem[] systems;
        public Fixture()
        {
            var root = new GameObject("GiantPowderskull(Clone)");
            actor = root.AddComponent<AIActor>();
            actor.aiAnimator = root.AddComponent<AIAnimator>();
            main = root.AddChild("Smoke Particles");
            rotation = main.AddChild("Trail Particles");
            trail = rotation.AddChild("Trail ParticleSystem");
            room = root.AddChild("Room Smoke Particles");
            systems = new ParticleSystem[3];
            GameObject[] nodes = { main, trail, room };
            for (int i = 0; i < nodes.Length; i++)
            {
                systems[i] = nodes[i].AddComponent<ParticleSystem>();
                systems[i].main.maxParticles = i == 1 ? 1000 : 5000;
                nodes[i].AddComponent<ParticleSystemRenderer>();
                if (i != 2)
                {
                    var controller = nodes[i].AddComponent<PowderSkullParticleController>();
                    controller.ParentAnimator = actor.aiAnimator;
                    controller.RotationChild = i == 0 ? rotation.transform : null;
                    controller.VelocityFraction = i == 0 ? .6f : .2f;
                }
            }
        }
    }
    static void ResourceReject(Action<Fixture> change, string name)
    {
        var f = new Fixture(); change(f);
        Reject(delegate { new CannonbalrogSmokeResources(f.actor); }, name);
    }
    static ParticleSystem.Particle Native(float x)
    {
        return new ParticleSystem.Particle {
            position = new Vector3(x, 22, -4), rotation = 137, startLifetime = 3,
            remainingLifetime = .7f, randomSeed = 0xFFC00000U, startSize = 99, currentSize = 1.75f,
            startColor = new Color32(1, 2, 3, 4), currentColor = new Color32(91, 72, 53, 34)
        };
    }
    static void ResourceCases()
    {
        var f = new Fixture();
        var resources = new CannonbalrogSmokeResources(f.actor);
        Check(ReferenceEquals(resources.GetSystem(0), f.systems[0])
            && ReferenceEquals(resources.GetSystem(1), f.systems[1])
            && ReferenceEquals(resources.GetSystem(2), f.systems[2]), "exact authored system order");
        Check(CannonbalrogSmokeResources.Capacity(0) == 5000
            && CannonbalrogSmokeResources.Capacity(1) == 1000
            && CannonbalrogSmokeResources.Capacity(2) == 5000, "full authored capacities");
        Reject(delegate { new CannonbalrogSmokeResources(null); }, "null actor");
        Reject(delegate { resources.GetSystem(-1); }, "negative system kind");
        Reject(delegate { resources.GetSystem(3); }, "unknown system kind");
        Reject(delegate { CannonbalrogSmokeResources.Capacity(-1); }, "negative capacity kind");
        Reject(delegate { CannonbalrogSmokeResources.Capacity(3); }, "unknown capacity kind");
        ResourceReject(x => x.actor.EnemyGuid += "x", "exact guid");
        ResourceReject(x => x.main.name += "x", "exact main path");
        ResourceReject(x => x.rotation.name += "x", "exact rotation path");
        ResourceReject(x => x.trail.name += "x", "exact trail path");
        ResourceReject(x => x.room.name += "x", "exact room path");
        ResourceReject(x => x.actor.gameObject.AddChild("Smoke Particles"), "ambiguous main");
        ResourceReject(x => x.main.AddChild("Trail Particles"), "ambiguous rotation");
        ResourceReject(x => x.rotation.AddChild("Trail ParticleSystem"), "ambiguous trail");
        ResourceReject(x => x.actor.gameObject.AddChild("Room Smoke Particles"), "ambiguous room");
        ResourceReject(x => x.main.AddChild("unexpected"), "unexpected main subtree");
        ResourceReject(x => x.trail.AddChild("unexpected"), "unexpected trail subtree");
        ResourceReject(x => x.room.AddChild("unexpected"), "unexpected room subtree");
        ResourceReject(x => x.rotation.AddComponent<Collider>(), "rotation component safety");
        ResourceReject(x => x.main.AddComponent<Collider>(), "main component safety");
        ResourceReject(x => x.trail.AddComponent<UnreviewedBehaviour>(), "trail component safety");
        ResourceReject(x => x.main.AddComponent<ParticleSystem>(), "duplicate particle component");
        ResourceReject(x => x.room.AddComponent<ParticleSystemRenderer>(), "duplicate renderer component");
        ResourceReject(x => x.main.components.Remove(x.systems[0]), "missing system");
        ResourceReject(x => x.room.components.Remove(x.room.GetComponent<ParticleSystemRenderer>()), "missing renderer");
        ResourceReject(x => x.room.GetComponent<ParticleSystemRenderer>().sharedMaterial = null, "missing material");
        ResourceReject(x => x.main.GetComponent<PowderSkullParticleController>().ParentAnimator = null, "controller owner");
        ResourceReject(x => x.actor.aiAnimator = null, "missing owner animator");
        ResourceReject(x => x.main.GetComponent<PowderSkullParticleController>().RotationChild = x.trail.transform, "controller rotation");
        ResourceReject(x => x.main.components.Remove(x.main.GetComponent<PowderSkullParticleController>()), "missing controller");
        ResourceReject(x => {
            var c = x.room.AddComponent<PowderSkullParticleController>();
            c.ParentAnimator = x.actor.aiAnimator;
        }, "unexpected room controller");
        ResourceReject(x => x.actor.gameObject.AddChild("other").AddComponent<ParticleSystem>(), "unrepresented native system");
        ResourceReject(x => x.systems[0].main.maxParticles++, "resource capacity change");
        ResourceReject(x => x.systems[1].main.simulationSpace = ParticleSystemSimulationSpace.Local, "resource world space");
        ResourceReject(x => x.systems[0].main.startSize3D = true, "unsupported size3d");
        ResourceReject(x => x.systems[0].main.startRotation3D = true, "unsupported rotation3d");
        ResourceReject(x => x.room.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.Mesh, "unsupported mesh");
        ResourceReject(x => x.room.GetComponent<ParticleSystemRenderer>().alignment = ParticleSystemRenderSpace.World, "unsupported alignment");
        ResourceReject(x => x.systems[0].subEmitters.enabled = true, "subemitter safety");
        ResourceReject(x => x.systems[0].collision.enabled = true, "collision safety");
        ResourceReject(x => x.systems[0].trails.enabled = true, "unrepresented trails");
        ResourceReject(x => x.systems[0].lights.enabled = true, "unrepresented lights");
    }
    static void SamplerCases()
    {
        var f = new Fixture();
        var resources = new CannonbalrogSmokeResources(f.actor);
        var sampler = new CannonbalrogSmokeSampler(resources);
        Reject(delegate { new CannonbalrogSmokeSampler(null); }, "sampler null resources");
        Reject(delegate { sampler.GetSnapshot(-1); }, "snapshot negative kind");
        Reject(delegate { sampler.GetSnapshot(3); }, "snapshot unknown kind");
        for (int i = 0; i < 3; i++) f.systems[i].live = new[] { Native(10 + i) };
        f.main.transform.position = new Vector3(80, 90, -10);
        f.main.transform.eulerAngles = new Vector3(30, 60, 90);
        f.main.transform.lossyScale = new Vector3(-1, 2, 3);
        sampler.Sample();
        var first = sampler.GetSnapshot(0);
        Check(first.Visible && first.Count == 1 && sampler.GetSnapshot(1).Count == 1
            && sampler.GetSnapshot(2).Count == 1, "all native systems captured");
        Check(first.Particles[0].Position.x == 10 && first.Particles[0].Position.z == -4,
            "native particle world position");
        Check(first.Particles[0].Size == 1.75f && first.Particles[0].Color.r == 91
            && first.Particles[0].Color.a == 34, "evaluated particle size and color");
        Check(first.Particles[0].Rotation == 137 && first.Particles[0].StartLifetime == 3
            && first.Particles[0].RemainingLifetime == .7f && first.Particles[0].Seed == 0xFFC00000U,
            "particle rotation lifetime and raw seed");
        Check(first.Position.x == 80 && first.Position.z == -10 && first.Euler.x == 30
            && first.Euler.y == 60 && first.Scale.x == -1 && first.Scale.z == 3, "full native system pose");
        Check(f.systems[0].live[0].position.x == 10 && f.systems[0].live[0].startSize == 99
            && f.main.GetComponent<PowderSkullParticleController>().VelocityFraction == .6f,
            "native sources unchanged");
        f.systems[0].live[0].position.x = 24.25f;
        f.systems[1].live[0].position.x = -18.5f;
        sampler.Sample();
        Check(sampler.GetSnapshot(0).Particles[0].Position.x == 24.25f
            && sampler.GetSnapshot(1).Particles[0].Position.x == -18.5f,
            "captures independent controller displacements");
        var published = sampler.GetSnapshot(0);
        f.systems[0].live[0].position.x = 99;
        f.systems[2].live[0].remainingLifetime = float.NaN;
        Reject(sampler.Sample, "invalid later system rejected");
        Check(ReferenceEquals(published, sampler.GetSnapshot(0))
            && sampler.GetSnapshot(0).Particles[0].Position.x == 24.25f, "atomic whole-sample publication");
        f.systems[2].live[0] = Native(12);
        sampler.Sample();
        Check(ReferenceEquals(first, sampler.GetSnapshot(0)), "two reusable snapshot buffers");
        f.main.GetComponent<ParticleSystemRenderer>().enabled = false;
        int reads = f.systems[0].reads;
        sampler.Sample();
        Check(!sampler.GetSnapshot(0).Visible && sampler.GetSnapshot(0).Count == 0
            && f.systems[0].reads == reads, "hidden systems empty without read");
        f.main.GetComponent<ParticleSystemRenderer>().enabled = true;
        f.main.active = false;
        sampler.Sample();
        Check(!sampler.GetSnapshot(0).Visible && !sampler.GetSnapshot(1).Visible,
            "inactive parent hides nested particles");
        f.main.active = true;
        f.systems[0].live = new ParticleSystem.Particle[5000];
        for (int i = 0; i < 5000; i++) f.systems[0].live[i] = Native(i);
        sampler.Sample();
        Check(sampler.GetSnapshot(0).Count == 5000 && sampler.GetSnapshot(0).Particles[4999].Position.x == 4999,
            "full native capacity no truncation");
        for (int kind = 1; kind < 3; kind++)
        {
            int count = kind == 1 ? 1000 : 5000;
            f.systems[kind].live = new ParticleSystem.Particle[count];
            for (int i = 0; i < count; i++) f.systems[kind].live[i] = Native(i + kind * 10000);
        }
        sampler.Sample();
        Check(sampler.GetSnapshot(0).Count + sampler.GetSnapshot(1).Count
            + sampler.GetSnapshot(2).Count == 11000 && sampler.GetSnapshot(1).Particles[999].Position.x == 10999
            && sampler.GetSnapshot(2).Particles[4999].Position.x == 24999, "all systems full capacity together");
        f.systems[1].live = new ParticleSystem.Particle[0];
        f.systems[2].live = new[] { Native(12) };
        sampler.Sample();
        Check(sampler.GetSnapshot(1).Visible && sampler.GetSnapshot(1).Count == 0
            && sampler.GetSnapshot(2).Count == 1, "shrinking and cleared native counts");
        f.systems[0].declaredCount = 5001;
        Reject(sampler.Sample, "live overflow rejected");
        f.systems[0].declaredCount = -1;
        f.systems[0].returnedCount = 4999;
        Reject(sampler.Sample, "partial getparticles rejected");
        f.systems[0].returnedCount = -2;
        Reject(sampler.Sample, "negative getparticles rejected");
        f.systems[0].returnedCount = -1;
        f.systems[0].main.maxParticles++;
        Reject(sampler.Sample, "live capacity change rejected");
        f.systems[0].main.maxParticles--;
        f.systems[0].main.simulationSpace = ParticleSystemSimulationSpace.Custom;
        Reject(sampler.Sample, "live space change rejected");
        f.systems[0].main.simulationSpace = ParticleSystemSimulationSpace.World;
        f.systems[0].live = new[] { Native(10) };
        Action<Fixture>[] invalid = {
            x => x.systems[0].live[0].position.x = float.NaN,
            x => x.systems[0].live[0].position.y = float.PositiveInfinity,
            x => x.systems[0].live[0].position.z = float.NegativeInfinity,
            x => x.systems[0].live[0].currentSize = -1,
            x => x.systems[0].live[0].currentSize = float.NaN,
            x => x.systems[0].live[0].rotation = float.NaN,
            x => x.systems[0].live[0].startLifetime = 0,
            x => x.systems[0].live[0].startLifetime = float.PositiveInfinity,
            x => x.systems[0].live[0].remainingLifetime = -1,
            x => x.systems[0].live[0].remainingLifetime = 4
        };
        for (int i = 0; i < invalid.Length; i++)
        { f.systems[0].live[0] = Native(10); invalid[i](f); Reject(sampler.Sample, "invalid particle field " + i); }
        f.systems[0].live[0] = Native(10);
        f.main.transform.eulerAngles.y = float.NaN;
        Reject(sampler.Sample, "invalid pose");
        f.main.transform.eulerAngles.y = 60;
        f.systems[0].live[0].randomSeed = 0;
        f.systems[0].live[0].currentSize = 0;
        f.systems[0].live[0].remainingLifetime = 0;
        sampler.Sample();
        Check(sampler.GetSnapshot(0).Particles[0].Seed == 0, "zero seed retained");
        Check(sampler.GetSnapshot(0).Particles[0].Size == 0
            && sampler.GetSnapshot(0).Particles[0].RemainingLifetime == 0, "zero native size and remaining lifetime");
        f.room.GetComponent<ParticleSystemRenderer>().destroyed = true;
        Reject(sampler.Sample, "destroyed renderer rejected");
        f.room.GetComponent<ParticleSystemRenderer>().destroyed = false;
        f.systems[2].destroyed = true;
        Reject(sampler.Sample, "destroyed source rejected");
    }
    public static int Main()
    {
        try { ResourceCases(); SamplerCases(); CodecCases(); VisualCases(); CaptureCases(); SmokeWireCases(); SmokeSenderCases(); SmokeTransportCases(); SmokeHostCases(); }
        catch (Exception error) { Console.WriteLine("UNEXPECTED " + error); return 2; }
        Console.WriteLine("Cannonbalrog smoke: " + checks + " checks, " + failures + " failures.");
        return failures == 0 ? 0 : 1;
    }
}
