using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Minimal engine stand-ins. The entire real laser runtime module is compiled
// against them; no copied implementation of capture/receive/render/lifecycle.
namespace UnityEngine
{
    public class Object
    {
        public string name;
        public bool destroyed;
        public static void Destroy(Object value)
        {
            if (value == null) return;
            value.destroyed = true;
            GameObject go = value as GameObject;
            if (go != null) go.activeInHierarchy = false;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public Renderer renderer { get { return gameObject.GetComponent<Renderer>(); } }
        public T GetComponentInParent<T>() where T : class
        {
            for (Transform current = transform; current != null; current = current.parent)
            {
                T value = current.gameObject.GetComponent<T>();
                if (value != null) return value;
            }
            return null;
        }
    }
    public class Transform : Object
    {
        public GameObject gameObject;
        public Transform parent;
        public Vector3 position, eulerAngles;
        public Vector3 lossyScale = new Vector3(1, 1, 1);
        public Vector3 localScale { get { return lossyScale; } set { lossyScale = value; } }
        public Quaternion rotation { get { return Quaternion.Euler(0, 0, eulerAngles.z); } set { eulerAngles.z = value.z; } }
    }
    public class GameObject : Object
    {
        private readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
        public static int Created;
        public readonly Transform transform;
        public bool activeInHierarchy = true;
        public int layer;
        public GameObject(string name)
        {
            this.name = name; transform = new Transform { gameObject = this }; Created++;
            AddComponent<Renderer>();
        }
        public T AddComponent<T>() where T : Component, new()
        {
            T value = new T { gameObject = this }; components[typeof(T)] = value; return value;
        }
        public T GetComponent<T>() where T : class
        {
            foreach (Component value in components.Values) if (value is T) return value as T;
            return null;
        }
    }
    public class Renderer : Component { public bool enabled = true; public Object sharedMaterial; }
    public class BoxCollider : Component { }
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return default(Vector3); } }
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
    }
    public struct Quaternion
    {
        public float x, y, z, w;
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { z = z }; }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public static class Time { public static float unscaledTime; }
}
namespace HarmonyLib
{
    public class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public class Harmony
    {
        public readonly List<string> Patched = new List<string>();
        public readonly List<string> Finalizers = new List<string>();
        public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
            HarmonyMethod finalizer = null)
        {
            Patched.Add(method.Name + (postfix == null ? ":not-postfix" : ":postfix"));
            if (finalizer != null) Finalizers.Add(method.Name);
        }
    }
}
public partial class tk2dSpriteDefinition { }
public class tk2dSpriteCollectionData : UnityEngine.Object { public tk2dSpriteDefinition[] spriteDefinitions; }
public class tk2dBaseSprite : Component
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public bool FlipX, FlipY, usesOverrideMaterial;
    private bool perpendicular;
    public int orientationBuilds, builds, rotationBuilds;
    public Quaternion builtRotation;
    public Vector3 builtScale;
    private Quaternion cachedRotation;
    public bool IsPerpendicular { get { return perpendicular; } set { perpendicular = value; orientationBuilds++; Build(); } }
    public void Build()
    {
        builds++;
        builtRotation = transform.rotation;
        builtScale = transform.lossyScale;
    }
    public void ForceRotationRebuild()
    {
        Quaternion rotation = transform.rotation;
        if (rotation.x == cachedRotation.x && rotation.y == cachedRotation.y
            && rotation.z == cachedRotation.z && rotation.w == cachedRotation.w) return;
        rotationBuilds++;
        Build();
        cachedRotation = rotation;
    }
    public float HeightOffGround;
    public Color32 color = new Color32(255, 255, 255, 255);
}
public class tk2dTiledSprite : tk2dBaseSprite
{
    public bool CreateBoxCollider = true;
    private int currentAnchor;
    public int anchor
    {
        get { return currentAnchor; }
        set
        {
            if (value == currentAnchor) return;
            currentAnchor = value;
            // Native anchor changes call UpdateVertices -> Build immediately.
            if (Collection == null || Collection.spriteDefinitions == null
                || spriteId < 0 || spriteId >= Collection.spriteDefinitions.Length
                || Collection.spriteDefinitions[spriteId] == null)
                throw new InvalidOperationException("Tiled sprite geometry needs a valid collection before anchor changes");
            Build();
        }
    }
    private Vector2 size;
    public Vector2 dimensions
    {
        get { return size; }
        set
        {
            if (size.x == value.x && size.y == value.y) return;
            size = value;
            Build();
        }
    }
    public void SetSprite(tk2dSpriteCollectionData collection, int id)
    {
        if (Collection == collection && spriteId == id) return;
        Collection = collection; spriteId = id;
        Build();
    }
    public void UpdateZDepth() { }
}
public class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; }
public class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dSpriteAnimator : Component { public tk2dSpriteAnimation Library; }
public class HealthHaver { public bool IsDead; }
public class PlayerController : Component { }
public class SpeculativeRigidbody : Component { }
public class Projectile : Component { }
public class AIShooter : Component { public Gun CurrentGun; }
public partial class AIActor : Component
{
    public object CompanionOwner;
    public bool IsGone;
    public HealthHaver healthHaver = new HealthHaver();
    public AIShooter aiShooter;
    public string EnemyGuid = "sniper-fixture";
}
public class Gun : Component
{
    public Component CurrentOwner;
    public tk2dBaseSprite LaserSight;
    public bool LaserSightIsGreen;
    public int NativeAimCalls;
    public void HandleAimRotation() { NativeAimCalls++; }
}
public class LaserSightController : Component
{
    public static int NativeCountdownCalls;
    public void UpdateCountdown() { NativeCountdownCalls++; }
    public void ResetCountdown() { NativeCountdownCalls++; }
}
public static class BraveResources
{
    public static readonly Dictionary<string, GameObject> Prefabs = new Dictionary<string, GameObject>();
    public static UnityEngine.Object Load(string path)
    {
        GameObject value; return Prefabs.TryGetValue(path, out value) ? value : null;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient, hosting, sessionStarted = true, ready = true;
        public int hostFloorCounter = 7, myFloor = 7;
        private sealed class EnemyState
        {
            public AIActor actor;
            public int floor = 7;
            public bool visible = true, gunHidden;
        }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly HashSet<int> tombstones = new HashSet<int>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<string> logs = new List<string>();
        private const byte ProtocolRevision = WireProtocol.Revision;
        private bool CanCreateEnemyDummies() { return ready; }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        private void LogBoth(string message) { logs.Add(message); }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }
        private bool TryFindEnemyActor(AIActor actor, out int id)
        {
            foreach (var pair in enemyStates)
                if (pair.Value.actor == actor && pair.Value.floor == hostFloorCounter) { id = pair.Key; return true; }
            id = -1; return false;
        }
        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++; if (!ok) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static tk2dSpriteCollectionData Collection(string name)
        {
            return new tk2dSpriteCollectionData { name = name, spriteDefinitions = new[] {
                new tk2dSpriteDefinition(), new tk2dSpriteDefinition(), new tk2dSpriteDefinition(), null } };
        }
        private static tk2dTiledSprite MakeTemplate(bool green, tk2dSpriteCollectionData collection)
        {
            GameObject go = new GameObject("native-prefab");
            tk2dTiledSprite sprite = go.AddComponent<tk2dTiledSprite>();
            sprite.Collection = collection; sprite.spriteId = 0; sprite.renderer.enabled = false;
            sprite.usesOverrideMaterial = true; sprite.renderer.sharedMaterial = new UnityEngine.Object();
            sprite.anchor = 3; sprite.gameObject.layer = 9;
            // These components must never be cloned along with the asset's sprite.
            go.AddComponent<LaserSightController>(); go.AddComponent<Projectile>();
            tk2dSpriteAnimator animator = go.AddComponent<tk2dSpriteAnimator>();
            animator.Library = new tk2dSpriteAnimation { clips = new[] { new tk2dSpriteAnimationClip {
                frames = new[] { new tk2dSpriteAnimationFrame { spriteCollection = collection } } } } };
            BraveResources.Prefabs["Global VFX/VFX_LaserSight_Enemy" + (green ? "_Green" : "")] = go;
            return sprite;
        }
        private AIActor AddEnemy(int id, float x, float y)
        {
            AIActor actor = new GameObject("enemy-" + id).AddComponent<AIActor>();
            actor.transform.position = new Vector3(x, y, 3f);
            enemyStates[id] = new EnemyState { actor = actor };
            return actor;
        }
        private static EnemyLaserWire.Frame Last(EtgMultiplayerPlugin plugin)
        {
            EnemyLaserWire.Frame frame;
            EnemyLaserWire.TryRead(plugin.sent[plugin.sent.Count - 1], ProtocolRevision, out frame);
            return frame;
        }
        private static byte[] Packet(ushort id, uint sequence, bool visible, uint collection)
        {
            return EnemyLaserWire.Encode(new EnemyLaserWire.Frame { EnemyId = id, Sequence = sequence,
                Flags = visible ? (byte)(EnemyLaserWire.Visible | EnemyLaserWire.Green | EnemyLaserWire.FlipX) : (byte)0,
                Collection = visible ? collection : 0, SpriteId = 1, X = 1.5f, Y = 0.75f, Z = -0.25f,
                Angle = 123.25f, Length = 480f, Width = 1f, Height = 0.5f,
                R = 10, G = 240, B = 50, A = 250 }, ProtocolRevision);
        }
        private bool Visible(int id)
        {
            EnemyLaserView view; return enemyLaserViews.TryGetValue(id, out view) && view.sprite.renderer.enabled;
        }
        private static void MeshRebuildChecks(uint collection)
        {
            var client = new EtgMultiplayerPlugin { IsClient = true };
            AIActor actor = client.AddEnemy(0, 0f, 0f);
            Time.unscaledTime = 20f;
            EnemyLaserWire.Frame frame;
            EnemyLaserWire.TryRead(Packet(0, 1, true, collection), ProtocolRevision, out frame);
            frame.ScaleX = 1f; frame.ScaleY = 1f;
            client.DrawEnemyLaser(frame, actor);
            EnemyLaserView view = client.enemyLaserViews[0];
            tk2dTiledSprite sprite = view.sprite;
            int builds = sprite.builds;
            for (int index = 0; index < 300; index++) client.DrawEnemyLaser(frame, actor);
            Check(sprite.builds == builds, "laser stable 300 frames do not rebuild geometry");
            frame.Angle += 15f;
            client.DrawEnemyLaser(frame, actor);
            Check(sprite.builds == builds + 1 && sprite.builtRotation.z == frame.Angle && sprite.rotationBuilds == 0,
                "laser rotation rebuilds geometry once");
            builds = sprite.builds;
            frame.ScaleX = 2f; frame.ScaleY = 3f;
            client.DrawEnemyLaser(frame, actor);
            Check(sprite.builds == builds + 1 && sprite.builtScale.x == 2f && sprite.builtScale.y == 3f,
                "laser world scale rebuilds geometry");
            builds = sprite.builds;
            frame.Flags ^= EnemyLaserWire.Perpendicular;
            client.DrawEnemyLaser(frame, actor);
            Check(sprite.builds == builds + 1 && sprite.IsPerpendicular,
                "laser orientation change rebuilds geometry");
            builds = sprite.builds;
            int orientationBuilds = sprite.orientationBuilds;
            frame.SpriteId = 2;
            client.DrawEnemyLaser(frame, actor);
            Check(sprite.builds == builds + 1 && sprite.orientationBuilds == orientationBuilds && sprite.spriteId == 2,
                "laser SetSprite keeps native frame rebuild");
            builds = sprite.builds;
            frame.Length += 16f;
            client.DrawEnemyLaser(frame, actor);
            Check(sprite.builds == builds + 1 && sprite.dimensions.x == frame.Length,
                "laser dimensions keep native geometry update");
            client.HideEnemyLaser(0);
            builds = sprite.builds;
            client.DrawEnemyLaser(frame, actor);
            Check(sprite.renderer.enabled && sprite.builds == builds,
                "laser hidden view resumes without geometry rebuild");
            frame.Angle = 0f; frame.ScaleX = 1f; frame.ScaleY = 1f;
            frame.Flags = (byte)(frame.Flags & ~EnemyLaserWire.Perpendicular);
            client.DrawEnemyLaser(frame, actor);
            var replacement = new GameObject("replacement-laser").AddComponent<tk2dTiledSprite>();
            replacement.SetSprite(sprite.Collection, sprite.spriteId); replacement.dimensions = sprite.dimensions;
            view.sprite = replacement;
            client.DrawEnemyLaser(frame, actor);
            Check(replacement.orientationBuilds == 1, "laser replacement sprite gets its own geometry");
            client.DestroyEnemyLaserView(0);
            Check(replacement.gameObject.destroyed && !client.enemyLaserViews.ContainsKey(0),
                "laser retirement removes mesh owner");
            client.DrawEnemyLaser(frame, actor);
            Check(!ReferenceEquals(client.enemyLaserViews[0].mesh, view.mesh)
                && client.enemyLaserViews[0].sprite.orientationBuilds == 1,
                "laser recreated view gets a fresh mesh cache");
            client.ClearEnemyLaserSights();
        }
        public static int Main()
        {
            tk2dSpriteCollectionData collection = Collection("laser-green"), redCollection = Collection("laser-red");
            tk2dTiledSprite template = MakeTemplate(true, collection);
            MakeTemplate(false, redCollection);
            uint key = BossChildrenWire.Key(collection.name);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            Instance = host;
            HarmonyLib.Harmony harmony = new HarmonyLib.Harmony();
            host.InstallEnemyLaserHooks(harmony);
            Check(harmony.Patched.Count == 3 && harmony.Patched.Contains("HandleAimRotation:postfix")
                && harmony.Patched.Contains("UpdateCountdown:postfix") && harmony.Patched.Contains("ResetCountdown:postfix"), "all native observation hooks installed");
            AIActor actor = host.AddEnemy(0, 10, 20);
            Gun gun = new GameObject("enemy-gun").AddComponent<Gun>();
            gun.CurrentOwner = actor; gun.LaserSightIsGreen = true;
            actor.aiShooter = actor.gameObject.AddComponent<AIShooter>(); actor.aiShooter.CurrentGun = gun;
            tk2dTiledSprite native = new GameObject("native-live-sight").AddComponent<tk2dTiledSprite>();
            native.Collection = collection; native.spriteId = 1;
            native.transform.parent = gun.transform; native.transform.position = new Vector3(11.5f, 20.75f, 2.75f);
            native.transform.eulerAngles = new Vector3(0, 0, 123.25f);
            native.dimensions = new Vector2(480f, 1f); native.FlipX = true; native.IsPerpendicular = true;
            native.HeightOffGround = 0.5f; native.color = new Color32(10, 240, 50, 250);
            LaserSightController controller = native.gameObject.AddComponent<LaserSightController>();
            gun.LaserSight = native;
            Time.unscaledTime = 0;
            Instance = null; EnemyGunLaserPostfix(gun);
            Check(host.sent.Count == 0, "null plugin does not observe");
            Instance = host; host.sessionStarted = false; EnemyGunLaserPostfix(gun);
            Check(host.sent.Count == 0, "offline does not observe");
            host.sessionStarted = true; host.hosting = false; EnemyGunLaserPostfix(gun);
            Check(host.sent.Count == 0, "nonhost does not observe");
            host.hosting = true; host.IsClient = true; EnemyGunLaserPostfix(gun);
            host.CaptureEnemyLaser(0, actor, gun);
            Check(host.sent.Count == 0, "client cannot capture host warnings");
            host.IsClient = false; host.ready = false; native.renderer.enabled = false; EnemyGunLaserPostfix(gun);
            Check(host.sent.Count == 0, "loading does not observe");
            host.ready = true; native.renderer.enabled = true; host.TickEnemyLaserSights(0.05f);
            Check(host.sent.Count == 1, "first host sight sampled for enemy zero");
            EnemyLaserWire.Frame first = Last(host);
            Check(first.EnemyId == 0 && (first.Flags & EnemyLaserWire.Green) != 0, "professional green variant preserved");
            Check(first.X == 1.5f && first.Y == 0.75f && first.Z == -0.25f, "native muzzle relative to actor");
            Check(first.Angle == 123.25f && first.Length == 480f && first.Width == 1f, "native aim and wall clipping preserved");
            Check(first.Collection == key && first.SpriteId == 1 && first.R == 10 && first.G == 240 && first.A == 250, "native flash frame and tint preserved");
            Time.unscaledTime = 0.01f; EnemyGunLaserPostfix(gun);
            Check(host.sent.Count == 1, "unchanged sampling rate bounded");
            Time.unscaledTime = 0.051f; EnemyGunLaserPostfix(gun);
            Check(host.sent.Count == 2, "continuous visible sample repairs loss");
            Time.unscaledTime = 0.06f; native.renderer.enabled = false; EnemyLaserVisualPostfix(controller);
            Check(host.sent.Count == 3 && Last(host).Flags == 0, "native flash off edge immediate");
            Time.unscaledTime = 0.061f; native.renderer.enabled = true; EnemyLaserVisualPostfix(controller);
            Check(host.sent.Count == 4 && (Last(host).Flags & EnemyLaserWire.Visible) != 0, "native flash on edge immediate");
            Time.unscaledTime = 0.062f; native.spriteId = 2; EnemyGunLaserPostfix(gun);
            Check(host.sent.Count == 5 && Last(host).SpriteId == 2, "native prefired animation frame immediate");
            native.renderer.enabled = false; Time.unscaledTime = 0.063f; EnemyLaserVisualPostfix(controller);
            Check(host.sent.Count == 6 && Last(host).Flags == 0, "native reset stop immediate");
            Time.unscaledTime = 0.2f; host.TickEnemyLaserSights(0.05f);
            Check(host.sent.Count == 7 && Last(host).Flags == 0, "short repeated stops repair loss");
            Time.unscaledTime = 1f; host.TickEnemyLaserSights(0.05f);
            Check(host.sent.Count == 7, "stopped sight does not send forever");
            native.renderer.enabled = true; EnemyGunLaserPostfix(gun);
            Check(host.sent.Count == 8 && (Last(host).Flags & EnemyLaserWire.Visible) != 0, "next attack reopens sight");
            host.enemyStates[0].floor = 6;
            Time.unscaledTime = 1.1f; EnemyGunLaserPostfix(gun);
            Check(host.sent.Count == 8, "cached gun cannot sample an old floor");
            host.enemyStates[0].floor = 7; gun.LaserSight = null;
            host.TickEnemyLaserSights(0.05f);
            Check(host.sent.Count == 9 && Last(host).Flags == 0, "destroyed native sight emits end");
            gun.LaserSight = native; Time.unscaledTime = 1.2f; EnemyGunLaserPostfix(gun);
            actor.healthHaver.IsDead = true; Time.unscaledTime = 1.21f; EnemyGunLaserPostfix(gun);
            Check(Last(host).Flags == 0, "dead actor cannot keep warning visible");
            actor.healthHaver.IsDead = false; actor.CompanionOwner = new object();
            int count = host.sent.Count; Time.unscaledTime = 1.3f; EnemyGunLaserPostfix(gun);
            Check(host.sent.Count == count, "companion gun not observed as enemy");
            actor.CompanionOwner = null;
            Check(gun.NativeAimCalls == 0 && LaserSightController.NativeCountdownCalls == 0, "observation never runs native aim or countdown");

            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true };
            Instance = client; AIActor replica = client.AddEnemy(0, 100, 40);
            Time.unscaledTime = 2f;
            byte[] live = Packet(0, 100, true, key);
            client.HandleEnemyLaser(live);
            try { client.TickEnemyLaserSights(0.016f); }
            catch (InvalidOperationException error)
            {
                Check(false, "native geometry initialized before anchor change");
                Console.WriteLine(error.Message);
                return 1;
            }
            Check(true, "native geometry initialized before anchor change");
            Check(client.Visible(0) && client.enemyLaserViews.Count == 1, "client draws host warning");
            EnemyLaserView view = client.enemyLaserViews[0]; tk2dTiledSprite sight = view.sprite;
            Check(sight.transform.position.x == 101.5f && sight.transform.position.y == 40.75f && sight.transform.position.z == 2.75f, "sight follows interpolated actor not local aim");
            Check(sight.transform.eulerAngles.z == 123.25f && sight.dimensions.x == 480f, "render uses unquantized host aim and clipping");
            Check(sight.Collection == collection && sight.spriteId == 1 && sight.FlipX && sight.color.g == 240, "render uses host frame flips and color");
            Check(sight.anchor == 3 && sight.gameObject.layer == 9 && sight.renderer.sharedMaterial == template.renderer.sharedMaterial, "native template asset mapping preserved");
            Check(sight.gameObject.GetComponent<LaserSightController>() == null, "client view has no native countdown controller");
            Check(sight.gameObject.GetComponent<tk2dSpriteAnimator>() == null, "client view has no eventful native animator");
            Check(sight.gameObject.GetComponent<Projectile>() == null && sight.gameObject.GetComponent<AIShooter>() == null
                && sight.gameObject.GetComponent<SpeculativeRigidbody>() == null, "client view has no attack or damage components");
            Check(!sight.CreateBoxCollider && sight.gameObject.GetComponent<BoxCollider>() == null, "client view cannot create collision");
            Check(sight.transform.parent == null, "view independent of frozen enemy renderer subtree");
            Check(!template.renderer.enabled && template.spriteId == 0 && template.transform.position.x == 0, "resource prefab remains untouched");
            Check(native.renderer.enabled && native.spriteId == 2, "host native source remains untouched");
            replica.transform.position = new Vector3(102, 43, 4f); Time.unscaledTime = 2.05f;
            client.TickEnemyLaserSights(0.016f);
            Check(sight.transform.position.x == 103.5f && sight.transform.position.y == 43.75f, "muzzle follows replica movement between samples");
            client.enemyStates[0].gunHidden = true; client.TickEnemyLaserSights(0.016f);
            Check(!client.Visible(0), "hidden gun cannot draw sight");
            client.enemyStates[0].gunHidden = false; client.enemyStates[0].visible = false; client.TickEnemyLaserSights(0.016f);
            Check(!client.Visible(0), "hidden replica cannot draw sight");
            client.enemyStates[0].visible = true; client.enemyStates[0].floor = 6; client.TickEnemyLaserSights(0.016f);
            Check(!client.Visible(0), "old floor replica cannot draw sight");
            client.enemyStates[0].floor = 7; replica.gameObject.activeInHierarchy = false; client.TickEnemyLaserSights(0.016f);
            Check(!client.Visible(0), "inactive replica cannot draw sight");
            replica.gameObject.activeInHierarchy = true; replica.IsGone = true; client.TickEnemyLaserSights(0.016f);
            Check(!client.Visible(0), "gone replica cannot draw sight");
            replica.IsGone = false; replica.healthHaver.IsDead = true; client.TickEnemyLaserSights(0.016f);
            Check(!client.Visible(0), "dead replica cannot draw sight");
            replica.healthHaver.IsDead = false; client.TickEnemyLaserSights(0.016f);
            Check(client.Visible(0), "live existing lease can resume visibility");
            client.tombstones.Add(0); client.TickEnemyLaserSights(0.016f);
            Check(!client.Visible(0), "tombstone suppresses an already stored frame");
            int accepted = client.enemyLaserReceived;
            client.HandleEnemyLaser(Packet(0, 101, true, key));
            Check(client.enemyLaserReceived == accepted, "tombstone rejects new frame");
            client.tombstones.Clear(); Time.unscaledTime = 2.351f; client.TickEnemyLaserSights(0.016f);
            Check(!client.Visible(0), "client lease expires without stop");
            client.HandleEnemyLaser(live); client.TickEnemyLaserSights(0.016f);
            Check(!client.Visible(0) && client.enemyLaserReceived == accepted, "duplicate cannot revive stale renderer");
            client.HandleEnemyLaser(Packet(0, 102, true, key)); client.TickEnemyLaserSights(0.016f);
            Check(client.Visible(0), "fresh sequence restores warning");
            client.HandleEnemyLaser(Packet(0, 103, false, key)); client.TickEnemyLaserSights(0.016f);
            Check(!client.Visible(0), "client stop hides in same update");
            client.HandleEnemyLaser(Packet(0, 102, true, key)); client.TickEnemyLaserSights(0.016f);
            Check(!client.Visible(0), "reordered start cannot undo stop");
            client.HandleEnemyLaser(Packet(9, 1, true, key)); client.TickEnemyLaserSights(0.016f);
            Check(!client.enemyLaserViews.ContainsKey(9), "warning before spawn does not create actor");
            client.AddEnemy(9, 50, 60); client.TickEnemyLaserSights(0.016f);
            Check(client.Visible(9), "fresh warning before spawn renders when actor arrives");
            client.HandleEnemyLaser(Packet(10, 2, false, key)); client.AddEnemy(10, 50, 60);
            client.HandleEnemyLaser(Packet(10, 1, true, key)); client.TickEnemyLaserSights(0.016f);
            Check(!client.enemyLaserViews.ContainsKey(10), "end before spawn blocks delayed start");
            int objects = GameObject.Created;
            client.HandleEnemyLaser(Packet(0, 104, true, 987654321)); client.TickEnemyLaserSights(0.016f);
            Check(!client.Visible(0) && GameObject.Created == objects, "unknown collection fails closed without native fallback");
            EnemyLaserWire.Frame invalid;
            EnemyLaserWire.TryRead(Packet(0, 105, true, key), ProtocolRevision, out invalid); invalid.SpriteId = 300;
            client.HandleEnemyLaser(EnemyLaserWire.Encode(invalid, ProtocolRevision)); client.TickEnemyLaserSights(0.016f);
            Check(!client.Visible(0), "out of range sprite fails closed");
            invalid.Sequence = 106; invalid.SpriteId = 3;
            client.HandleEnemyLaser(EnemyLaserWire.Encode(invalid, ProtocolRevision)); client.TickEnemyLaserSights(0.016f);
            Check(!client.Visible(0), "null sprite definition fails closed");
            invalid.Sequence = 107; invalid.SpriteId = 1; invalid.Flags = EnemyLaserWire.Visible;
            invalid.Collection = BossChildrenWire.Key(redCollection.name);
            GameObject greenView = sight.gameObject;
            client.HandleEnemyLaser(EnemyLaserWire.Encode(invalid, ProtocolRevision)); client.TickEnemyLaserSights(0.016f);
            Check(client.Visible(0) && !client.enemyLaserViews[0].green && client.enemyLaserViews[0].sprite.Collection == redCollection,
                "standard sniper red resource is separate from professional");
            Check(greenView.destroyed, "variant replacement destroys only owned view");
            client.ready = false; client.TickEnemyLaserSights(0.016f);
            Check(!client.Visible(0) && !client.Visible(9), "loading immediately hides all views");
            client.ready = true; client.sessionStarted = false; client.TickEnemyLaserSights(0.016f);
            Check(!client.Visible(0), "inactive session cannot draw");
            accepted = client.enemyLaserReceived; client.HandleEnemyLaser(Packet(0, 108, true, key));
            Check(client.enemyLaserReceived == accepted, "inactive session cannot receive");
            client.sessionStarted = true; client.IsClient = false; client.HandleEnemyLaser(Packet(0, 108, true, key));
            Check(client.enemyLaserReceived == accepted, "host cannot consume remote sight");
            client.IsClient = true; EnemyGunLaserPostfix(gun); EnemyLaserVisualPostfix(controller);
            Check(client.sent.Count == 0 && gun.NativeAimCalls == 0 && LaserSightController.NativeCountdownCalls == 0, "client never emits or runs native sight logic");
            client.DropEnemyLaser(0);
            Check(!client.enemyLaserViews.ContainsKey(0) && client.enemyLaserReplay.Count == 2, "enemy zero terminal clears view and watermark");
            Time.unscaledTime = 5f; client.TickEnemyLaserSights(0.016f);
            Check(client.enemyLaserViews.Count == 0, "idle renderers are bounded and reclaimed");
            client.ClearEnemyLaserSights();
            Check(client.enemyLaserReplay.Count == 0 && client.enemyLaserTemplates.Count == 0 && client.enemyLaserViews.Count == 0, "floor reset clears pending and active views");
            host.DropEnemyLaser(0);
            Check(host.hostEnemyLasers.Count == 0 && host.hostEnemyLaserGuns.Count == 0, "host terminal clears gun index");
            host.ClearEnemyLaserSights();
            Check(host.enemyLaserSequence == 0 && host.hostEnemyLasers.Count == 0, "host floor reset clears sequence");
            Check(!template.gameObject.destroyed && !native.gameObject.destroyed, "cleanup never destroys native assets or sources");
            MeshRebuildChecks(key);
            Console.WriteLine("Enemy laser runtime: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
    }
}
