using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public static implicit operator bool(Object value) { return value != null; }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static void Destroy(Object value)
        {
            if (ReferenceEquals(value, null)) return;
            value.destroyed = true;
            var root = value as GameObject;
            if (ReferenceEquals(root, null)) return;
            foreach (Transform child in root.transform.children) Destroy(child.owner);
        }
    }
    public class MonoBehaviour : Object { }
    public class GameObject : Object
    {
        public string name;
        public Transform transform;
        public tk2dBaseSprite sprite;
        public PlayerOrbital orbital;
        public BehaviorSpeculator speculator;
        public AIActor actor;
        public GameObject() { transform = new Transform { owner = this }; }
        public T GetComponent<T>() where T : class
        { return sprite as T ?? orbital as T ?? speculator as T ?? actor as T; }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            var result = new List<T>();
            if (sprite != null && sprite.renderer is T) result.Add(sprite.renderer as T);
            foreach (Transform child in transform.children)
                result.AddRange(child.owner.GetComponentsInChildren<T>(includeInactive));
            return result.ToArray();
        }
    }
    public class Transform
    {
        public GameObject owner;
        public readonly List<Transform> children = new List<Transform>();
        private Transform parentValue;
        private Vector3 local;
        public Vector3 position
        {
            get { return parentValue == null ? local : parentValue.position + local; }
            set { local = parentValue == null ? value : value - parentValue.position; }
        }
        public Transform parent
        {
            get { return parentValue; }
            set
            {
                Vector3 world = position;
                if (parentValue != null) parentValue.children.Remove(this);
                parentValue = value;
                if (parentValue != null) parentValue.children.Add(this);
                position = world;
            }
        }
        public Quaternion rotation, localRotation;
        public Vector3 eulerAngles
        {
            get { return new Vector3(0f, 0f, rotation.z); }
            set { rotation = Quaternion.Euler(value.x, value.y, value.z); }
        }
    }
    public class Renderer { public bool enabled = true; }
    public struct Quaternion
    {
        public float z;
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { z = z }; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public Vector2 normalized { get { return this / magnitude; } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public static Vector2 operator /(Vector2 value, float scale) { return new Vector2(value.x / scale, value.y / scale); }
        public static float Distance(Vector2 left, Vector2 right) { return (left - right).magnitude; }
        public static Vector2 Lerp(Vector2 left, Vector2 right, float amount) { return left + (right - left) * Mathf.Clamp(amount, 0f, 1f); }
    }
    public static class Mathf
    {
        public const float PI = (float)Math.PI, Deg2Rad = PI / 180f, Rad2Deg = 180f / PI;
        public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static float Clamp(float value, float minimum, float maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static float Abs(float value) { return Math.Abs(value); }
        public static int Abs(int value) { return Math.Abs(value); }
        public static float Min(float left, float right) { return Math.Min(left, right); }
        public static int Min(int left, int right) { return Math.Min(left, right); }
        public static int Max(int left, int right) { return Math.Max(left, right); }
        public static float Sin(float value) { return (float)Math.Sin(value); }
        public static float Cos(float value) { return (float)Math.Cos(value); }
        public static float Atan2(float vertical, float horizontal) { return (float)Math.Atan2(vertical, horizontal); }
        public static float Round(float value) { return (float)Math.Round(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Lerp(float left, float right, float amount) { return left + (right - left) * Clamp(amount, 0f, 1f); }
    }
    public static class Time { public static float unscaledTime = 10f, time; }
}

public class tk2dBaseSprite
{
    public bool FlipX, FlipY;
    public int spriteId, depthCalls;
    public float HeightOffGround;
    public float depthShift;
    public Transform transform;
    public Vector2 centerOffset;
    public Vector2 WorldCenter { get { return (Vector2)transform.position + centerOffset; } }
    public Renderer renderer = new Renderer();
    public tk2dSpriteCollectionData Collection;
    public readonly List<tk2dBaseSprite> attachments = new List<tk2dBaseSprite>();
    public void SetSprite(tk2dSpriteCollectionData collection, int sprite) { Collection = collection; spriteId = sprite; }
    public void UpdateZDepth()
    {
        depthCalls++;
        if (depthShift != 0f) transform.position += new Vector3(0f, 0f, depthShift);
    }
    public void AttachRenderer(tk2dBaseSprite sprite) { attachments.Add(sprite); }
}
public class tk2dSpriteCollectionData { public object[] spriteDefinitions = new object[16]; }
public class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; public int spriteId; }
public class tk2dSpriteAnimationClip
{
    public enum WrapMode { Loop, Once, Single, RandomFrame, PingPong, LoopSection }
    public string name;
    public int loopStart;
    public float fps = 10f;
    public WrapMode wrapMode;
    public tk2dSpriteAnimationFrame[] frames;
}
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dSpriteAnimator
{
    public tk2dSpriteAnimation Library;
    public tk2dSpriteAnimationClip CurrentClip;
    public int CurrentFrame;
}
public class PixelCollider
{
    public Vector2 Position;
    public int Width, Height, ManualOffsetX, ManualOffsetY, ManualWidth, ManualHeight;
    public int regenerateCalls;
    public void Regenerate(Transform transform, bool allowRotation, bool allowScale)
    {
        if (allowRotation || allowScale) throw new NotSupportedException("Rotating/scaling collider geometry is outside this fixture");
        Position = new Vector2(Mathf.Round(transform.position.x * 16f) + ManualOffsetX,
            Mathf.Round(transform.position.y * 16f) + ManualOffsetY);
        Width = ManualWidth;
        Height = ManualHeight;
        regenerateCalls++;
    }
}
public enum ColliderType { HitBox }
public class SpeculativeRigidbody
{
    public PixelCollider HitboxPixelCollider;
    public Vector2 GetUnitCenter(ColliderType type) { throw new NotSupportedException("Petting geometry is outside this fixture"); }
    public Vector2 Velocity;
    public PixelCollider PrimaryPixelCollider;
    public Transform transform = new Transform();
    public bool UpdateCollidersOnRotation, UpdateCollidersOnScale;
    public Vector2 UnitCenter
    {
        get
        {
            PixelCollider collider = PrimaryPixelCollider;
            return new Vector2((collider.Position.x + collider.Width / 2f) / 16f,
                (collider.Position.y + collider.Height / 2f) / 16f);
        }
    }
    public void ForceRegenerate() { throw new InvalidOperationException("Body regeneration would register and update physics"); }
}
public class CompanionFollowPlayerBehavior
{
    public float IdealRadius, CatchUpRadius, CatchUpSpeed, CatchUpMaxSpeed, CatchUpAccelTime;
}
public class BehaviorSpeculator { public List<object> MovementBehaviors; }
public class CompanionController : UnityEngine.Object
{
    public bool CanBePet;
    public SpeculativeRigidbody specRigidbody;
    private GameObject m_luteOverheadVfx;
    public void Bind(GameObject effect) { m_luteOverheadVfx = effect; }
}
public class AIActor : UnityEngine.Object
{
    public Transform transform = new Transform();
    public tk2dBaseSprite sprite;
    public tk2dSpriteAnimator spriteAnimator;
    public SpeculativeRigidbody specRigidbody;
    public CompanionController companion;
    public float MovementSpeed;
    public T GetComponent<T>() where T : class { return companion as T; }
}
public class PlayerOrbital : UnityEngine.Object
{
    public enum SpecialOrbitalIdentifier { NONE, BABY_DRAGUN }
    private GameObject m_luteOverheadVfx;
    public void Bind(GameObject effect) { m_luteOverheadVfx = effect; }
    public tk2dBaseSprite sprite;
    public tk2dSpriteAnimator spriteAnimator;
    public Transform transform = new Transform();
    public SpeculativeRigidbody specRigidbody;
    public UnityEngine.Object shootProjectile;
    public float orbitRadius, orbitDegreesPerSecond, perfectOrbitalFactor, SinWavelength, SinAmplitude;
    public bool shouldRotate;
    public SpecialOrbitalIdentifier SpecialID;
}
public static class CompanionVectorExtensions
{
    public static Vector3 ToVector3ZisY(this Vector2 value) { return new Vector3(value.x, value.y, value.y); }
    public static Vector3 Quantize(this Vector3 value, float step)
    {
        return new Vector3((float)Math.Round(value.x / step) * step,
            (float)Math.Round(value.y / step) * step, (float)Math.Round(value.z / step) * step);
    }
}
public class PlayerController { public Vector2 CenterPosition; public Transform transform = new Transform(); }
public class HoveringGunController : UnityEngine.Object { public tk2dBaseSprite sprite; }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
}
public static class BraveTime { public static float ScaledTimeSinceStartup = 10f; public static float DeltaTime; }
public static class ResourceCache
{
    public static string acquired;
    public static readonly GameObject resource = new GameObject { name = "VFX_Buff_Status" };
    public static UnityEngine.Object Acquire(string name) { acquired = name; return resource; }
}
public static class SpawnManager
{
    public static readonly List<GameObject> created = new List<GameObject>();
    public static GameObject requested;
    public static GameObject SpawnVFX(GameObject prefab, bool ignoresPools = false)
    {
        requested = prefab;
        var effect = new GameObject { name = prefab.name };
        effect.sprite = new tk2dBaseSprite { transform = effect.transform };
        created.Add(effect);
        return effect;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4D475445;
        private sealed class BabyDragunIdentity { public int ownerSlot; public uint companionKey; }
        private BabyDragunIdentity babyDragunHost, babyDragunView;
        private readonly Dictionary<int, Dictionary<uint, CompanionProxy>> companionProxies =
            new Dictionary<int, Dictionary<uint, CompanionProxy>>();
        private readonly List<LocalCompanion> companionLocalLive = new List<LocalCompanion>();
        private readonly List<uint> companionRemovedKeys = new List<uint>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private bool IsClient = true;
        private byte mySlot = 1;
        private int myFloor = 1, hostFloorCounter = 1, manualPeer;
        private float companionStateTimer, companionNextDefinitionAt;
        private uint companionSequence;
        private long companionStateRejected, companionDefinitionPending, companionEntriesSent,
            companionStatesSent, companionEntryOverflow, companionDestroyed, companionEndsSent;
        private string companionLastEvent;
        private static int checks, failures;
        private static readonly tk2dSpriteCollectionData collection = new tk2dSpriteCollectionData();
        private static readonly tk2dSpriteAnimationClip[] resourceClips = {
            new tk2dSpriteAnimationClip { name = "dog_idle", frames = new[] {
                new tk2dSpriteAnimationFrame { spriteCollection = collection, spriteId = 1 } } }
        };

        private void ReadLocalCompanionHoverState(LocalCompanion entry) { }
        private bool TryCompanionAnchor(int slot, out Vector2 anchor) { anchor = Vector2.zero; return true; }
        private bool TryResolveCompanionPrefab(byte kind, string guid, int itemId, string variant, out GameObject prefab)
        {
            prefab = new GameObject(); return true;
        }
        private void BuildCompanionProxy(CompanionProxy proxy, GameObject prefab)
        {
            proxy.go = prefab;
            prefab.sprite = new tk2dBaseSprite { Collection = collection, transform = prefab.transform };
            proxy.sprite = prefab.sprite;
            proxy.sprite.renderer.enabled = proxy.visible;
            proxy.clips = resourceClips;
        }
        private void ApplyCompanionHoverRecord(CompanionProxy proxy, byte flags, int gunId, int spriteId, float aim, float relX, float relY, byte index, byte kind) { }
        // Older product projections call the wire-record overload.
        private void ApplyCompanionHoverRecord(CompanionProxy proxy, byte flags, byte[] data, int defOffset, int defLength) { }
        private uint LocalOriginBinding() { return 77; }
        private void SendWorldPacket(byte[] packet, int peer) { sent.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        private void SendCompanionEnds() { companionEndsSent++; }
        private void LogCompanionProxy(CompanionProxy proxy) { }
        private static bool Near(float left, float right) { return Math.Abs(left - right) < 0.0001f; }
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }

        private LocalCompanion Source()
        {
            var actor = new AIActor {
                sprite = new tk2dBaseSprite { Collection = collection },
                spriteAnimator = new tk2dSpriteAnimator { Library = new tk2dSpriteAnimation { clips = resourceClips },
                    CurrentClip = resourceClips[0] },
                companion = new CompanionController()
            };
            byte[] definition = Encoding.ASCII.GetBytes("c07ef60ae32b404f99e294a6f9acba75");
            var local = new LocalCompanion { key = 1, kind = CompanionKindActor, target = actor,
                definition = definition, definitionLength = definition.Length, spawnedAt = Time.unscaledTime };
            companionLocalLive.Add(local);
            return local;
        }

        private CompanionProxy Deliver(LocalCompanion local, bool expectedBuff)
        {
            var record = new byte[CompanionsWire.StateHeader + CompanionsWire.RecordHeaderSize + local.definitionLength];
            BitConverter.GetBytes(++companionSequence).CopyTo(record, 8);
            BitConverter.GetBytes(companionSequence * 120u).CopyTo(record, 22);
            int end = CompanionsWire.WriteRecord(record, CompanionsWire.StateHeader, local.key,
                (byte)(local.flags | CompanionsWire.FlagDefinition), local.kind, local.clip, local.frame, local.angle,
                local.definition, local.definitionLength, local.position.x, local.position.y);
            int key, clip, frame, angle, offset, length, next;
            byte flags, kind;
            bool parsed = CompanionsWire.TryReadRecord(record, CompanionsWire.StateHeader, out key, out flags, out kind, out clip, out frame,
                out angle, out offset, out length, out next);
            Check(parsed && next == end && next == record.Length, "record roundtrip buff=" + expectedBuff);
            Check(((flags & 32) != 0) == expectedBuff, "wire carries actual buff=" + expectedBuff);
            ApplyCompanionRecord(0, unchecked((uint)key), flags, kind, clip, frame, angle, record, offset, length);
            return companionProxies[0][local.key];
        }

        public static int Main()
        {
            var plugin = new EtgMultiplayerPlugin();
            LocalCompanion local = plugin.Source();
            AIActor actor = (AIActor)local.target;
            plugin.companionStateTimer = 0.1f;
            plugin.ReadLocalCompanionState(local, CompanionKindActor);
            Check((local.flags & 32) == 0 && Near(plugin.companionStateTimer, 0.1f), "absent actual object does not invent buff or send");
            var actual = new GameObject(); actor.companion.Bind(actual);
            plugin.ReadLocalCompanionState(local, CompanionKindActor);
            Check((local.flags & 32) != 0, "actual native effect presence is sampled");
            Check(Near(plugin.companionStateTimer, 0f), "buff appearance advances existing state send");
            plugin.SendCompanionChannel(0.001f, true);
            Check(plugin.sent.Count == 1 && (plugin.sent[0][CompanionsWire.StateHeader + 4] & 32) != 0,
                "actual SendCompanionChannel sends appearance before interval");
            Check(plugin.sent.Count > 0 && CompanionsWire.IsStateShape(plugin.sent[0], ProtocolRevision),
                "appearance packet accepted by current production shape");
            plugin.ReadLocalCompanionState(local, CompanionKindActor);
            plugin.SendCompanionChannel(0.001f, true);
            Check(plugin.sent.Count == 1, "unchanged buff does not send every frame");

            CompanionProxy proxy = plugin.Deliver(local, true);
            plugin.DriveCompanionProxy(proxy, Vector2.zero, 0f);
            GameObject drawn = SpawnManager.created.Count > 0 ? SpawnManager.created[0] : null;
            Check(drawn != null && SpawnManager.created.Count == 1, "receive builds one buff object");
            Check(ResourceCache.acquired == "Global VFX/VFX_Buff_Status" && SpawnManager.requested == ResourceCache.resource,
                "consumer requests exact native buff resource");
            Check(drawn != null && drawn.transform.parent == proxy.go.transform,
                "buff attached to same companion root");
            Check(drawn != null && Near(drawn.sprite.HeightOffGround, 0.2f) && proxy.sprite.attachments.Contains(drawn.sprite),
                "buff uses native height and renderer attachment");
            Check(drawn != null && Near(drawn.transform.position.y, proxy.sprite.WorldCenter.y + 1.25f),
                "buff starts at current sprite center plus native offset");
            plugin.Deliver(local, true);
            plugin.DriveCompanionProxy(proxy, Vector2.zero, 0f);
            Check(SpawnManager.created.Count == 1, "repeated true state does not rebuild");
            proxy.sprite.centerOffset = new Vector2(0f, 2f);
            plugin.DriveCompanionProxy(proxy, Vector2.zero, 0f);
            Check(drawn != null && Near(drawn.transform.position.y, 1.25f), "existing buff not reanchored when clip center changes");
            actor.transform.position = new Vector3(1f, 0f, 0f);
            plugin.ReadLocalCompanionState(local, CompanionKindActor);
            plugin.Deliver(local, true);
            Time.unscaledTime += 0.2f;
            plugin.DriveCompanionProxy(proxy, new Vector2(-50f, 20f), 0.01f);
            Check(Near(proxy.go.transform.position.x, 1f), "actual sampled motion reaches the root");
            Check(drawn != null && Near(drawn.transform.position.x, proxy.go.transform.position.x), "buff follows parent motion");
            plugin.SetCompanionProxyVisible(proxy, false);
            Check(drawn != null && !drawn.sprite.renderer.enabled, "existing buff hidden with root");
            plugin.SetCompanionProxyVisible(proxy, true);
            Check(drawn != null && drawn.sprite.renderer.enabled, "existing buff shown with root");

            UnityEngine.Object.Destroy(actual);
            plugin.ReadLocalCompanionState(local, CompanionKindActor);
            Check((local.flags & 32) == 0 && Near(plugin.companionStateTimer, 0f), "destroyed native effect clears bit and advances send");
            plugin.SendCompanionChannel(0.001f, true);
            Check(plugin.sent.Count == 2 && (plugin.sent[1][CompanionsWire.StateHeader + 4] & 32) == 0,
                "actual channel sends disappearance promptly");
            plugin.Deliver(local, false);
            plugin.DriveCompanionProxy(proxy, Vector2.zero, 0f);
            Check(!ReferenceEquals(drawn, null) && drawn.destroyed, "false state destroys displayed buff");

            actor.companion.Bind(new GameObject());
            plugin.ReadLocalCompanionState(local, CompanionKindActor);
            local.flags = (byte)(local.flags & ~CompanionsWire.FlagVisible);
            proxy = plugin.Deliver(local, true);
            plugin.DriveCompanionProxy(proxy, Vector2.zero, 0f);
            GameObject hidden = SpawnManager.created.Count > 1 ? SpawnManager.created[1] : null;
            Check(hidden != null && !hidden.sprite.renderer.enabled, "new buff on invisible root starts hidden");
            GameObject oldRoot = proxy.go;
            plugin.DestroyCompanionProxy(null, 1, proxy, "presentation suspended");
            Check(oldRoot.destroyed && !ReferenceEquals(hidden, null) && hidden.destroyed, "root retirement removes attached buff");
            proxy = plugin.Deliver(local, true);
            plugin.DriveCompanionProxy(proxy, Vector2.zero, 0f);
            Check(SpawnManager.created.Count == 3, "new root rebuilds current buff after suspension");
            GameObject latest = SpawnManager.created.Count > 2 ? SpawnManager.created[2] : null;
            plugin.DestroyCompanionProxy(plugin.companionProxies[0], 1, proxy, "ends");
            Check(!plugin.companionProxies[0].ContainsKey(1) && !ReferenceEquals(latest, null) && latest.destroyed,
                "ends retirement drops identity and attached buff");

            actor.companion = null;
            plugin.ReadLocalCompanionState(local, CompanionKindActor);
            Check((local.flags & 32) == 0, "actor without CompanionController has no buff");
            foreach (byte kind in new[] { CompanionKindOrbital, CompanionKindOrbitalUpgrade })
            {
                local.target = new PlayerOrbital { sprite = new tk2dBaseSprite(), spriteAnimator = actor.spriteAnimator };
                plugin.ReadLocalCompanionState(local, kind);
                Check((local.flags & 32) == 0, "orbital without actual native effect has no buff kind=" + kind);
                ((PlayerOrbital)local.target).Bind(new GameObject());
                plugin.ReadLocalCompanionState(local, kind);
                Check((local.flags & 32) != 0, "orbital actual native effect sets buff kind=" + kind);
            }

            foreach (byte kind in new[] { CompanionKindActor, CompanionKindOrbital, CompanionKindOrbitalUpgrade, CompanionKindHover })
            {
                byte[] definition = kind == CompanionKindActor ? Encoding.ASCII.GetBytes("dog")
                    : kind == CompanionKindHover ? new byte[CompanionsWire.HoverPoseLength] : BitConverter.GetBytes(100);
                if (kind == CompanionKindHover)
                    CompanionsWire.WriteHoverPose(definition, 100, 1, 0f, 0f, 0f, 0, CompanionsWire.HoverCreatorKindWeapon);
                var record = new byte[CompanionsWire.RecordHeaderSize + definition.Length];
                CompanionsWire.WriteRecord(record, 0, 10, (byte)(CompanionsWire.FlagDefinition | 32), kind,
                    0, 0, 0, definition, definition.Length);
                int key, clip, frame, angle, offset, length, next;
                byte flags, parsedKind;
                bool valid = CompanionsWire.TryReadRecord(record, 0, out key, out flags, out parsedKind, out clip,
                    out frame, out angle, out offset, out length, out next);
                Check(valid == (kind != CompanionKindHover), "actor and orbital admit buff while hover rejects kind=" + kind);
                record[4] = CompanionsWire.FlagDefinition;
                Check(CompanionsWire.TryReadRecord(record, 0, out key, out flags, out parsedKind, out clip,
                    out frame, out angle, out offset, out length, out next), "all legacy-kind records remain legal kind=" + kind);
            }
            Check(plugin.companionStateRejected == 0 && plugin.companionDefinitionPending == 0,
                "fixture source records never reject or guess identities");
            Console.WriteLine("COMPANION_LUTE_BUFF_STATIC_CLR checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
