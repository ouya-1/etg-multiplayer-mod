using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// ============================================================================
// Controlled offline stand-ins for the Unity / game surface touched by the
// audited members. These are ORDINARY CLR models, not Unity: Instantiate is a
// deep clone, Awake/Play ordering is not simulated, GetInstanceID is
// assignable. Every modelling boundary is named in the evidence document.
// F7 purpose: field-by-field parity of the native explosion display across
// capture -> wire -> receiver (prefab, position, rotation, scale, height, fps,
// clip, normal, default-effect resolution, create/renew/end).
// ============================================================================
namespace UnityEngine
{
    public class Object
    {
        public string name = "";
        public bool destroyed;
        private static int nextInstanceId = 1000;
        public int instanceId = ++nextInstanceId;

        public int GetInstanceID() { return instanceId; }
        public static T Instantiate<T>(T original, Vector3 position, Quaternion rotation, Transform parent) where T : Object
        {
            GameObject src = (GameObject)(object)original;
            GameObject go = src.CloneShallow();
            go.transform.position = position;
            go.transform.rotation = rotation;
            if (parent != null) { go.transform.parent = parent; parent.children.Add(go.transform); }
            foreach (Transform child in src.transform.children) go.transform.children.Add(child.CloneFor(go.transform));
            return (T)(object)go;
        }
        public static void Destroy(Object o)
        {
            if (object.ReferenceEquals(o, null) || o.destroyed) return;
            o.destroyed = true;
            GameObject go = o as GameObject;
            if (go != null) foreach (Transform t in go.transform.All()) t.gameObject.destroyed = true;
        }
        public static bool operator ==(Object a, Object b)
        {
            bool an = object.ReferenceEquals(a, null) || a.destroyed;
            bool bn = object.ReferenceEquals(b, null) || b.destroyed;
            if (an || bn) return an && bn;
            return object.ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object other) { return this == (other as Object); }
        public override int GetHashCode() { return instanceId; }
    }
    public class GameObject : Object
    {
        public bool active = true;
        public int behaviourScans;
        public int layer;
        public readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public GameObject(string n) { name = n; transform = new Transform(); transform.gameObject = this; }
        public void SetActive(bool value)
        {
            active = value;
            foreach (Transform t in transform.children) t.gameObject.SetActive(value);
        }
        public T Add<T>(T component) where T : Component { component.gameObject = this; components.Add(component); return component; }
        public GameObject CloneShallow()
        {
            GameObject go = new GameObject(name);
            go.active = active; go.layer = layer;
            foreach (Component c in components) go.components.Add(c.CloneFor(go));
            return go;
        }
        public void Collect<T>(List<T> found) where T : class
        {
            T self = transform as T;
            if (self != null) found.Add(self);
            foreach (Component c in components) { T hit = c as T; if (hit != null) found.Add(hit); }
            foreach (Transform t in transform.children) t.gameObject.Collect<T>(found);
        }
        public T GetComponentInChildren<T>() where T : class { return GetComponentInChildren<T>(false); }
        public T GetComponent<T>() where T : class
        {
            foreach (Component component in components)
                if (component is T) return component as T;
            return null;
        }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class
        {
            List<T> found = new List<T>();
            Collect<T>(found);
            return found.Count == 0 ? null : found[0];
        }
        public T[] GetComponentsInChildren<T>() where T : class { return GetComponentsInChildren<T>(false); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            if (typeof(T) == typeof(MonoBehaviour)) behaviourScans++;
            List<T> found = new List<T>();
            Collect<T>(found);
            return found.ToArray();
        }
    }
    public class Transform : Object
    {
        public GameObject gameObject;
        public Transform parent;
        public readonly List<Transform> children = new List<Transform>();
        public Vector3 position, localScale = new Vector3(1f, 1f, 1f), lossyScale = new Vector3(1f, 1f, 1f);
        public Quaternion rotation;
        public Vector3 eulerAngles { get { return new Vector3(rotation.x, rotation.y, rotation.z); } }
        public IEnumerable<Transform> All()
        {
            yield return this;
            foreach (Transform t in children) foreach (Transform d in t.All()) yield return d;
        }
        public Transform Find(string childName)
        {
            foreach (Transform t in children) if (t.gameObject.name == childName) return t;
            return null;
        }
        public Transform CloneFor(Transform owner)
        {
            GameObject clone = gameObject.CloneShallow();
            clone.transform.parent = owner;
            foreach (Transform child in children) clone.transform.children.Add(child.CloneFor(clone.transform));
            return clone.transform;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public virtual Component CloneFor(GameObject owner) { Component c = (Component)MemberwiseClone(); c.gameObject = owner; return c; }
        public T GetComponentInChildren<T>() where T : class { return GetComponentInChildren<T>(false); }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class
        {
            List<T> found = new List<T>();
            gameObject.Collect<T>(found);
            return found.Count == 0 ? null : found[0];
        }
        public T[] GetComponentsInChildren<T>() where T : class { return GetComponentsInChildren<T>(false); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            List<T> found = new List<T>();
            gameObject.Collect<T>(found);
            return found.ToArray();
        }
    }
    public class Behaviour : Component { }
    public class MonoBehaviour : Behaviour { }
    public class Collider : Component { public bool enabled = true; }
    public class Collider2D : Component { public bool enabled = true; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float a, float b) { x = a; y = b; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public static bool operator ==(Vector2 a, Vector2 b) { return a.x == b.x && a.y == b.y; }
        public static bool operator !=(Vector2 a, Vector2 b) { return !(a == b); }
        public override bool Equals(object o) { return o is Vector2 && this == (Vector2)o; }
        public override int GetHashCode() { return 0; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float a, float b, float c) { x = a; y = b; z = c; }
    }
    public struct Quaternion
    {
        public float x, y, z;
        public static Quaternion Euler(float a, float b, float c) { return new Quaternion { x = a, y = b, z = c }; }
    }
    public static class Mathf
    {
        public static float Max(float a, float b) { return a > b ? a : b; }
        public static float Clamp(float v, float lo, float hi) { return v < lo ? lo : v > hi ? hi : v; }
    }
    public static class Time { public static float unscaledTime; public static int frameCount; }
    public static class LayerMask { public static int NameToLayer(string layerName) { return 31; } }
    public static class LayerExtensions
    {
        public static void SetLayerRecursively(this GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform t in go.transform.children) t.gameObject.SetLayerRecursively(layer);
        }
    }
}

public static class BraveTime { public static float ScaledTimeSinceStartup; }
public class ExplosionData { public GameObject effect; }
public class ExplodeOnDeath : UnityEngine.MonoBehaviour
{
    public ExplosionData explosionData, LinearChainExplosionData;
    public GameObject ChainTargetSprite;
}
public class DebrisObject : UnityEngine.MonoBehaviour
{
    public bool collisionStopsBullets;
    public GameObject optionalBounceVFX;
}
public class ExplosionDebrisLauncher : UnityEngine.MonoBehaviour
{
    public bool LaunchOnActorDeath, LaunchOnActorPreDeath, LaunchOnAnimationEvent;
    public DebrisObject[] debrisSources;
    public int launches; public Vector2 lastNormal; public bool lastHadNormal;
    public void Launch() { launches++; lastHadNormal = false; }
    public void Launch(Vector2 normal) { launches++; lastNormal = normal; lastHadNormal = true; }
}
public class SpeculativeRigidbody : UnityEngine.MonoBehaviour { }
public class AIActor : UnityEngine.MonoBehaviour
{
    public string EnemyGuid;
    public Dungeonator.RoomHandler ParentRoom;
}
public class MetalGearRatDeathController : UnityEngine.MonoBehaviour
{
    public List<GameObject> explosionVfx = new List<GameObject>();
    public AIActor aiActor;
}
public static class EnemyDatabase
{
    public static readonly Dictionary<string, AIActor> Loaded = new Dictionary<string, AIActor>();
    public static AIActor GetOrLoadByGuid(string guid)
    {
        AIActor actor;
        return guid != null && Loaded.TryGetValue(guid, out actor) ? actor : null;
    }
}
public class PlayerController : UnityEngine.MonoBehaviour { public Dungeonator.RoomHandler CurrentRoom; }
public class GameManager
{
    public static bool HasInstance;
    public static GameManager Instance;
    public Dungeon dungeon = new Dungeon();
    public PlayerController PrimaryPlayer;
    public Dungeon Dungeon { get { return dungeon; } }
}
public class Dungeon { public SharedSettings sharedSettingsPrefab = new SharedSettings(); }
public class SharedSettings { public ExplosionData DefaultExplosionData; }
public class IntVector2
{
    public int x, y;
    public IntVector2(int a, int b) { x = a; y = b; }
}
public class RoomArea { public IntVector2 basePosition; }
namespace Dungeonator
{
    public class RoomHandler { public RoomArea area = new RoomArea(); }
}

public class tk2dSpriteAnimationClip { public object[] frames = new object[0]; public float fps = 30f; }
public class tk2dBaseSprite : UnityEngine.MonoBehaviour
{
    public float HeightOffGround;
    public bool automaticallyManagesDepth = true;
    public int depthUpdates;
    public void UpdateZDepth() { depthUpdates++; }
}
public class tk2dSpriteAnimator : UnityEngine.MonoBehaviour
{
    public tk2dSpriteAnimationClip DefaultClip;
    public float ClipFps;
    public bool played; public float playedStart, playedFps; public bool playedSkipEvents; public int playCalls;
    public void Play(tk2dSpriteAnimationClip clip, float clipStartTime, float overrideFps, bool skipEvents)
    {
        played = true; playCalls++; playedStart = clipStartTime; playedFps = overrideFps; playedSkipEvents = skipEvents; ClipFps = overrideFps;
    }
}
public class tk2dSpriteAnimation : UnityEngine.MonoBehaviour { }
public class tk2dSpriteCollectionData : UnityEngine.MonoBehaviour { }

namespace EtgMultiplayer
{
    // Controlled stand-in for the shared WireProtocol revision carrier. The real
    // file is owned by another worker (the #207 batch moved it to 133); this fixture only needs a
    // self-consistent value because Encode/TryRead take the revision as an
    // argument, so the channel is exercised without binding to that file.
    public static class WireProtocol { public const uint Magic = 0x4554474Du; public const byte Revision = 133; }

    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient, hosting, sessionStarted;
        public bool dummiesAllowed = true;
        private bool verboseLogs = false;
        public int hostFloorCounter;
        public readonly List<byte[]> broadcast = new List<byte[]>();
        public readonly List<string> logs = new List<string>();
        public byte ProtocolRevision { get { return WireProtocol.Revision; } }
        public bool CanCreateEnemyDummies() { return dummiesAllowed; }
        public void BroadcastWorldPacket(byte[] packet) { broadcast.Add(packet); }
        public void LogBoth(string line) { logs.Add(line); }
        private static AIActor ResolveEnemyResourcePrefab(string guid) { return EnemyDatabase.GetOrLoadByGuid(guid); }
        public static void Switch(EtgMultiplayerPlugin plugin) { Instance = plugin; }

        private static int checks;
        private static void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("FAILED: " + label);
            checks++;
        }
        private static bool Near(float a, float b) { return Math.Abs(a - b) < 0.0001f; }
        private static GameObject Capture(EtgMultiplayerPlugin host, NativeExplosionScope scope, GameObject sprite)
        {
            scope.spawned.Clear();
            nativeExplosionScope = scope;
            EtgMultiplayerPlugin.NativeExplosionSpawnPostfix(scope.effect != null ? scope.effect : scope.warningEffect, sprite);
            host.FlushNativeExplosionSpawns(scope);
            return sprite;
        }
        private static void SetClientRoom(int roomX, int roomY)
        {
            GameManager.HasInstance = true;
            if (GameManager.Instance == null) GameManager.Instance = new GameManager();
            if (GameManager.Instance.PrimaryPlayer == null) GameManager.Instance.PrimaryPlayer = new PlayerController();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = new Dungeonator.RoomHandler();
            GameManager.Instance.PrimaryPlayer.CurrentRoom.area.basePosition = new IntVector2(roomX, roomY);
        }
        private static tk2dSpriteAnimator AnimatorOf(GameObject go) { return go.GetComponentInChildren<tk2dSpriteAnimator>(); }
        private static tk2dBaseSprite SpriteOf(GameObject go) { return go.GetComponentInChildren<tk2dBaseSprite>(); }
        private static ExplosionDebrisLauncher LauncherOf(GameObject go) { return go.GetComponentInChildren<ExplosionDebrisLauncher>(); }

        private static IEnumerator MechExplosions(MetalGearRatDeathController mech, int count)
        {
            for (int index = 0; index < count; index++)
            {
                GameObject prefab = mech.explosionVfx[index % mech.explosionVfx.Count];
                GameObject instance = UnityEngine.Object.Instantiate(prefab,
                    new Vector3(10f + index, 15f, 14.2f), Quaternion.Euler(0f, 0f, 0f), null);
                NativeExplosionSpawnPostfix(prefab, instance);
                SpriteOf(instance).HeightOffGround = 0.8f;
                mechInstances.Add(instance);
                yield return null;
            }
        }
        private static readonly List<GameObject> mechInstances = new List<GameObject>();

        private static void Main()
        {
            Guid enemy = new Guid("11111111222233334444555566667777");
            tk2dSpriteAnimationClip blastClip = new tk2dSpriteAnimationClip { frames = new object[8], fps = 12f };
            tk2dSpriteAnimationClip warningClip = new tk2dSpriteAnimationClip { frames = new object[10], fps = 20f };
            tk2dSpriteAnimationClip defaultClip = new tk2dSpriteAnimationClip { frames = new object[4], fps = 25f };

            // ---- prefabs: blast effect (1 child), warning sprite, default effect (2 children) ----
            GameObject blastPrefab = new GameObject("BlastEffect");
            blastPrefab.Add(new tk2dBaseSprite());
            blastPrefab.Add(new tk2dSpriteAnimator { DefaultClip = blastClip });
            blastPrefab.Add(new ExplosionDebrisLauncher { debrisSources = new DebrisObject[0] });

            GameObject warningPrefab = new GameObject("ChainTargetSprite");
            warningPrefab.Add(new tk2dBaseSprite());
            warningPrefab.Add(new tk2dSpriteAnimator { DefaultClip = warningClip });

            GameObject defaultPrefab = new GameObject("DefaultExplosionEffect");
            defaultPrefab.Add(new tk2dBaseSprite());
            defaultPrefab.Add(new tk2dSpriteAnimator { DefaultClip = defaultClip });
            GameObject defaultChild = new GameObject("scorch");
            defaultChild.Add(new tk2dBaseSprite());
            defaultPrefab.transform.children.Add(defaultChild.transform);
            defaultChild.transform.parent = defaultPrefab.transform;

            ExplodeOnDeath source = new ExplodeOnDeath {
                ChainTargetSprite = warningPrefab,
                explosionData = new ExplosionData { effect = blastPrefab },
                LinearChainExplosionData = new ExplosionData { effect = blastPrefab } };
            AIActor prefabActor = new AIActor();
            GameObject actorObject = new GameObject("prefabActor");
            actorObject.Add(prefabActor);
            actorObject.Add(source);
            EnemyDatabase.Loaded[enemy.ToString("N")] = prefabActor;
            GameManager.HasInstance = true;
            GameManager.Instance = new GameManager();
            GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData = new ExplosionData { effect = defaultPrefab };

            // ================= 1. capture parity: every native-written field =================
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.hosting = true; host.sessionStarted = true; host.hostFloorCounter = 3;
            Switch(host);

            GameObject blastSprite = new GameObject("BlastEffect");
            blastSprite.Add(new tk2dBaseSprite { HeightOffGround = 0.375f });
            blastSprite.Add(new tk2dSpriteAnimator { ClipFps = 18f });
            blastSprite.Add(new ExplosionDebrisLauncher { debrisSources = new DebrisObject[0] });
            blastSprite.transform.position = new Vector3(7.25f, -8.5f, 0.125f);
            blastSprite.transform.rotation = Quaternion.Euler(0f, 0f, 33.5f);   // native: Quaternion.Euler(0,0,sourceNormal.ToAngle())
            blastSprite.transform.lossyScale = new Vector3(1.25f, 0.75f, 1f);

            NativeExplosionScope blastScope = new NativeExplosionScope {
                guid = enemy, component = 0, floor = 3, generation = host.explosionGeneration,
                roomX = 4, roomY = 5, source = source, effect = blastPrefab,
                normal = new Vector2(0.6f, 0.8f), kind = EnemyExplosionWire.Blast };
            Capture(host, blastScope, blastSprite);
            Check(host.broadcast.Count == 1, "capture broadcast exactly one frame");
            Check(host.broadcast[0] != null && host.broadcast[0].Length == EnemyExplosionWire.Size, "capture emitted one real encoded frame");
            EnemyExplosionWire.Frame blastFrame;
            Check(EnemyExplosionWire.TryRead(host.broadcast[0], host.ProtocolRevision, out blastFrame), "blast wire round-trip");
            Check(blastFrame.Enemy == enemy && blastFrame.Component == 0, "blast identity parity");
            Check(blastFrame.Kind == EnemyExplosionWire.Blast, "blast kind parity");
            Check(!blastFrame.DefaultEffect, "blast default-effect flag parity");
            Check(blastFrame.RoomX == 4 && blastFrame.RoomY == 5, "blast room parity");
            Check(Near(blastFrame.X, 7.25f) && Near(blastFrame.Y, -8.5f) && Near(blastFrame.Z, 0.125f), "blast position parity");
            Check(Near(blastFrame.Angle, 33.5f), "blast rotation parity");
            Check(Near(blastFrame.ScaleX, 1.25f) && Near(blastFrame.ScaleY, 0.75f) && Near(blastFrame.ScaleZ, 1f), "blast scale parity");
            Check(Near(blastFrame.Height, 0.375f), "blast height parity");
            Check(Near(blastFrame.Fps, 18f), "blast fps parity");
            Check(Near(blastFrame.NormalX, 0.6f) && Near(blastFrame.NormalY, 0.8f), "blast normal parity");
            Check(blastFrame.Target == 0 && blastFrame.Sequence != 0, "blast frame is not an end frame");

            // ================= 2. receiver parity: create =================
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.IsClient = true; client.sessionStarted = true;
            Switch(client);
            SetClientRoom(4, 5);
            Time.unscaledTime = 100f;
            BraveTime.ScaledTimeSinceStartup = 100f;

            byte[] blastPacket = host.broadcast[0];
            host.HandleEnemyExplosionVisual(blastPacket);
            Check(host.pendingExplosionVisuals.Count == 0 && host.explosionReceived == 0, "host does not admit remote explosion presentation");
            client.HandleEnemyExplosionVisual(blastPacket);
            Check(client.explosionViews.Count == 0 && client.pendingExplosionVisuals.Count == 1 && blastPrefab.behaviourScans == 0,
                "receive queues without touching the prefab hierarchy");
            client.DrainPendingEnemyExplosionVisuals(Time.unscaledTime);
            Check(client.explosionViews.Count == 1, "receiver created the blast view");
            Check(client.explosionRendered == 1, "receiver ran the real presentation");
            ExplosionView blastView;
            Check(client.explosionViews.TryGetValue(blastFrame.Sequence, out blastView), "blast view keyed by the announced sequence");
            GameObject blastClone = blastView.owned[0];
            Check(Near(blastClone.transform.position.x, 7.25f) && Near(blastClone.transform.position.y, -8.5f), "receiver position parity");
            Check(Near(blastClone.transform.rotation.z, 33.5f), "receiver rotation parity");
            Check(Near(blastClone.transform.localScale.x, 1.25f) && Near(blastClone.transform.localScale.y, 0.75f), "receiver scale parity");
            Check(Near(SpriteOf(blastClone).HeightOffGround, 0.375f) && SpriteOf(blastClone).depthUpdates >= 1, "receiver height parity and depth update");
            Check(AnimatorOf(blastClone).played && Near(AnimatorOf(blastClone).playedFps, 18f) && AnimatorOf(blastClone).playedSkipEvents, "receiver animation parity without native events");
            Check(LauncherOf(blastClone).launches == 1 && LauncherOf(blastClone).lastHadNormal
                && Near(LauncherOf(blastClone).lastNormal.x, 0.6f) && Near(LauncherOf(blastClone).lastNormal.y, 0.8f), "receiver debris normal parity");
            Check(blastView.expires == 100f + 6f, "non-warning view keeps the bounded lifetime");
            foreach (Collider collider in blastClone.GetComponentsInChildren<Collider>(true)) Check(!collider.enabled, "receiver disabled colliders");
            foreach (Collider2D collider in blastClone.GetComponentsInChildren<Collider2D>(true)) Check(!collider.enabled, "receiver disabled colliders2d");

            // ================= 3. default-effect resolution parity =================
            GameObject defaultSprite = new GameObject("DefaultExplosionEffect");
            defaultSprite.Add(new tk2dBaseSprite { HeightOffGround = 0.5f });
            defaultSprite.Add(new tk2dSpriteAnimator { ClipFps = 25f });
            defaultSprite.transform.position = new Vector3(1f, 2f, 0f);
            NativeExplosionScope defaultScope = new NativeExplosionScope {
                guid = enemy, component = 0, floor = 3, generation = host.explosionGeneration,
                roomX = 4, roomY = 5, source = source, effect = defaultPrefab, defaultEffect = true,
                kind = EnemyExplosionWire.Blast };
            Switch(host);
            Capture(host, defaultScope, defaultSprite);
            Check(host.broadcast.Count == 2, "default-effect capture broadcast its own frame");
            EnemyExplosionWire.Frame defaultFrame;
            Check(EnemyExplosionWire.TryRead(host.broadcast[1], host.ProtocolRevision, out defaultFrame), "default wire round-trip");
            Check(defaultFrame.DefaultEffect, "default-effect flag survives the wire");
            Switch(client);
            client.HandleEnemyExplosionVisual(host.broadcast[1]);
            client.DrainPendingEnemyExplosionVisuals(Time.unscaledTime);
            Check(client.explosionViews.Count == 2, "receiver created the default-effect view");
            ExplosionView defaultView;
            Check(client.explosionViews.TryGetValue(defaultFrame.Sequence, out defaultView), "default view keyed by sequence");
            Check(defaultView.owned.Length == 2, "receiver resolved the shared default explosion prefab (root + scorch child, unlike the 1-node blast prefab)");

            // ================= 4. warning parity: renew then end =================
            GameObject warningSprite = new GameObject("ChainTargetSprite");
            warningSprite.Add(new tk2dBaseSprite { HeightOffGround = 0.25f });
            warningSprite.Add(new tk2dSpriteAnimator { ClipFps = 40f });
            warningSprite.transform.position = new Vector3(3f, 4f, 0f);
            NativeExplosionScope warningScope = new NativeExplosionScope {
                guid = enemy, component = 0, floor = 3, generation = host.explosionGeneration,
                roomX = 4, roomY = 5, source = source, warningEffect = warningPrefab,
                kind = EnemyExplosionWire.Warning };
            Switch(host);
            Capture(host, warningScope, warningSprite);
            Check(host.broadcast.Count == 3, "warning capture broadcast its own frame");
            Check(host.nativeExplosionWarnings.Count == 1, "warning capture registered its retirement slot");
            EnemyExplosionWire.Frame warningFrame;
            Check(EnemyExplosionWire.TryRead(host.broadcast[2], host.ProtocolRevision, out warningFrame), "warning wire round-trip");
            Check(warningFrame.Kind == EnemyExplosionWire.Warning && warningFrame.Fps == 40f, "warning kind and fps parity");
            Switch(client);
            Time.unscaledTime = 200f;
            BraveTime.ScaledTimeSinceStartup = 200f;
            client.HandleEnemyExplosionVisual(host.broadcast[2]);
            client.DrainPendingEnemyExplosionVisuals(Time.unscaledTime);
            Check(client.explosionViews.Count == 3, "receiver created the warning view");
            ExplosionView warningView;
            Check(client.explosionViews.TryGetValue(warningFrame.Sequence, out warningView), "warning view keyed by sequence");
            Check(Near(warningView.expires, 200f + 10f / 40f + 0.15f), "warning view renewed to the native fuse window");
            Check(AnimatorOf(warningView.owned[0]).playedSkipEvents, "warning replica played the default clip without native events");

            Switch(host);
            NativeExplosionDespawnPrefix(warningSprite);
            Check(host.broadcast.Count == 4, "the real despawn announces exactly one end frame");
            Check(host.nativeExplosionWarnings.Count == 0, "retirement removed its own slot");
            EnemyExplosionWire.Frame endFrame;
            Check(EnemyExplosionWire.TryRead(host.broadcast[3], host.ProtocolRevision, out endFrame), "end wire round-trip");
            Check(endFrame.Kind == EnemyExplosionWire.End && endFrame.Target == warningFrame.Sequence, "end targets the retired sequence");
            Switch(client);
            client.HandleEnemyExplosionVisual(host.broadcast[3]);
            Check(client.explosionViews.Count == 2, "end destroyed exactly the retired view");
            ExplosionView survivor;
            Check(client.explosionViews.TryGetValue(blastFrame.Sequence, out survivor), "the other live view is untouched");

            Guid mechGuid = new Guid("4d164ba3f62648809a4a82c90fc22cae");
            AIActor mechActor = actorObject.Add(new AIActor { EnemyGuid = mechGuid.ToString("N"),
                ParentRoom = new Dungeonator.RoomHandler { area = new RoomArea { basePosition = new IntVector2(4, 5) } } });
            MetalGearRatDeathController mech = actorObject.Add(new MetalGearRatDeathController { aiActor = mechActor });
            mech.explosionVfx.Add(blastPrefab);
            mech.explosionVfx.Add(defaultPrefab);
            EnemyDatabase.Loaded[mechGuid.ToString("N")] = mechActor;
            Switch(host);
            IEnumerator explosions = MechExplosions(mech, 30);
            NativeExplosionScope previousScope = nativeExplosionScope;
            NativeMechDeathExplosionsPostfix(mech, ref explosions);
            int firstMechPacket = host.broadcast.Count;
            while (explosions.MoveNext())
                Check(nativeExplosionScope == previousScope, "mech coroutine restores outer scope after each native resume");
            Check(host.broadcast.Count - firstMechPacket == 30, "all thirty actual mech spawns emitted individually");
            Check(host.nativeMechDeathEffects.Count == 30 && host.nativeExplosionWarnings.Count == 0,
                "finite mech effects tracked separately from warning fuses");
            for (int index = 0; index < 30; index++)
            {
                EnemyExplosionWire.Frame observed;
                Check(EnemyExplosionWire.TryRead(host.broadcast[firstMechPacket + index], host.ProtocolRevision, out observed),
                    "mech death record roundtrip");
                Check(observed.Kind == EnemyExplosionWire.MechDeath && observed.Component == index % 2
                    && Near(observed.X, 10f + index) && Near(observed.Height, 0.8f) && Near(observed.Z, 14.2f),
                    "mech actual resource index position and post-spawn height preserved");
            }
            Switch(client);
            EnemyExplosionWire.Frame mechFrame;
            Check(EnemyExplosionWire.TryRead(host.broadcast[firstMechPacket], host.ProtocolRevision, out mechFrame),
                "mech first record decoded");
            client.HandleEnemyExplosionVisual(host.broadcast[firstMechPacket]);
            client.DrainPendingEnemyExplosionVisuals(Time.unscaledTime);
            ExplosionView mechView = client.explosionViews[mechFrame.Sequence];
            Check(blastPrefab.behaviourScans == 1, "same prefab reuses the safety scan across blast and mech events");
            tk2dBaseSprite mechSprite = SpriteOf(mechView.owned[0]);
            Check(!mechView.soundPending && LauncherOf(mechView.owned[0]).launches == 0,
                "direct mech VFX does not invent Exploder sound or debris-launch side effects");
            Check(!mechSprite.automaticallyManagesDepth && Near(mechSprite.transform.position.z, mechFrame.Z)
                && Near(mechSprite.HeightOffGround, 0.8f), "mech attachment depth survives early actor retirement");
            int views = client.explosionViews.Count;
            client.HandleEnemyExplosionVisual(host.broadcast[firstMechPacket]);
            Check(client.explosionViews.Count == views, "duplicate mech death observation does not replay");
            Switch(host);
            NativeExplosionDespawnPrefix(mechInstances[0]);
            Check(host.nativeMechDeathEffects.Count == 29, "actual mech despawn releases its own identity");
            EnemyExplosionWire.Frame mechEnd;
            Check(EnemyExplosionWire.TryRead(host.broadcast[host.broadcast.Count - 1], host.ProtocolRevision, out mechEnd)
                && mechEnd.Kind == EnemyExplosionWire.End && mechEnd.Target == mechFrame.Sequence,
                "actual mech despawn targets the observed finite effect");
            Switch(client);
            client.HandleEnemyExplosionVisual(host.broadcast[host.broadcast.Count - 1]);
            Check(!client.explosionViews.ContainsKey(mechFrame.Sequence) && client.explosionViews.Count == views - 1,
                "mech end removes only its own view before fallback expiry");
            IEnumerator clientExplosions = MechExplosions(mech, 1);
            IEnumerator clientOriginal = clientExplosions;
            NativeMechDeathExplosionsPostfix(mech, ref clientExplosions);
            Check(object.ReferenceEquals(clientExplosions, clientOriginal), "client coroutine is not observed as authority");

            GameObject unsafePrefab = new GameObject("GameplayScript");
            unsafePrefab.Add(new ExplodeOnDeath());
            string rejected = client.ExplosionVisualPrefabRejection(unsafePrefab);
            int rejectedScans = unsafePrefab.behaviourScans;
            Check(rejected != null && client.ExplosionVisualPrefabRejection(unsafePrefab) == rejected
                && unsafePrefab.behaviourScans == rejectedScans, "unsafe prefab stays rejected without rescanning");
            GameObject replacement = new GameObject("Replacement") { instanceId = unsafePrefab.instanceId };
            Check(client.ExplosionVisualPrefabRejection(replacement) == null && replacement.behaviourScans == 1,
                "reused instance ID does not reuse a different prefab's safety verdict");
            client.ClearEnemyExplosionVisuals();
            Check(client.ExplosionVisualPrefabRejection(replacement) == null && replacement.behaviourScans == 2,
                "floor clear releases safety verdicts");

            Switch(client);
            SetClientRoom(4, 5);
            for (uint index = 0; index < 300; index++)
            {
                EnemyExplosionWire.Frame queuedFrame = blastFrame;
                queuedFrame.Sequence = 1000 + index;
                queuedFrame.CreatedMs = queuedFrame.SentMs = unchecked((uint)Environment.TickCount);
                client.HandleEnemyExplosionVisual(EnemyExplosionWire.Encode(queuedFrame, client.ProtocolRevision));
            }
            Check(client.pendingExplosionVisuals.Count == 256, "explosion pending queue bounded at 256");
            client.DrainPendingEnemyExplosionVisuals(Time.unscaledTime);
            Check(client.pendingExplosionVisuals.Count == 240, "explosion drain bounded at sixteen per frame");
            client.ClearEnemyExplosionVisuals();

            Console.WriteLine("PASS checks=" + checks);
        }
    }
}
