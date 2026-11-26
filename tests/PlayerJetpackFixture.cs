using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return value != null && !value.destroyed; }
        public int GetInstanceID() { return GetHashCode(); }
        public static GameObject Instantiate(GameObject source) { return source.Clone(); }
        public static void Destroy(Object value)
        {
            if (value == null) return;
            value.destroyed = true;
            GameObject go = value as GameObject;
            if (go == null) return;
            go.SetActive(false);
            foreach (Transform child in go.transform.children.ToArray()) Destroy(child.gameObject);
        }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : class { return gameObject.GetComponentsInChildren<T>().FirstOrDefault(); }
        public T[] GetComponentsInChildren<T>() where T : class { return gameObject.GetComponentsInChildren<T>(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class { return gameObject.GetComponentsInChildren<T>(); }
    }

    public class Behaviour : Component
    {
        private bool enabledValue = true;
        public virtual bool enabled { get { return enabledValue; } set { enabledValue = value; } }
    }

    public class GameObject : Object
    {
        private readonly List<Component> components = new List<Component>();
        private bool active = true;
        public readonly string name;
        public readonly Transform transform;
        public int layer;
        public bool activeInHierarchy { get { return active && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }

        public GameObject(string name) { this.name = name; transform = AddComponent<Transform>(); }
        public void SetActive(bool value) { active = value; }

        public T AddComponent<T>() where T : Component, new()
        {
            T value = new T(); value.gameObject = this; components.Add(value);
            if (value is tk2dSprite) AddComponent<Renderer>();
            if (value is BraveBehaviour) ((BraveBehaviour)(object)value).sprite = GetComponent<tk2dSprite>();
            return value;
        }

        public T GetComponent<T>() where T : class { return components.OfType<T>().FirstOrDefault(); }
        public T GetOrAddComponent<T>() where T : Component, new() { return GetComponent<T>() ?? AddComponent<T>(); }
        public T[] GetComponentsInChildren<T>() where T : class
        {
            IEnumerable<T> values = components.OfType<T>();
            foreach (Transform child in transform.children) values = values.Concat(child.gameObject.GetComponentsInChildren<T>());
            return values.ToArray();
        }
        public T GetComponentInChildren<T>() where T : class { return GetComponentsInChildren<T>().FirstOrDefault(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class { return GetComponentsInChildren<T>(); }
        public Transform Find(string childName) { return transform.children.FirstOrDefault(child => child.gameObject.name == childName); }

        internal GameObject Clone()
        {
            GameObject clone = new GameObject(name); clone.layer = layer; clone.active = active;
            clone.transform.localPosition = transform.localPosition;
            clone.transform.localScale = transform.localScale;
            clone.transform.localRotation = transform.localRotation;
            foreach (Component component in components)
            {
                if (component is Transform || component is Renderer) continue;
                if (component is tk2dSprite)
                {
                    tk2dSprite source = (tk2dSprite)component, copy = clone.AddComponent<tk2dSprite>();
                    copy.Collection = source.Collection; copy.spriteId = source.spriteId; copy.scale = source.scale;
                    copy.HeightOffGround = source.HeightOffGround; copy.IsPerpendicular = source.IsPerpendicular;
                    copy.FlipX = source.FlipX; copy.FlipY = source.FlipY; copy.color = source.color;
                    copy.ignoresTiltworldDepth = source.ignoresTiltworldDepth;
                    copy.gameObject.layer = source.gameObject.layer;
                    copy.renderer.enabled = source.renderer.enabled;
                    copy.renderer.sortingLayerID = source.renderer.sortingLayerID;
                    copy.renderer.sortingOrder = source.renderer.sortingOrder;
                }
                else if (component is tk2dSpriteAnimator)
                {
                    tk2dSpriteAnimator source = (tk2dSpriteAnimator)component, copy = clone.AddComponent<tk2dSpriteAnimator>();
                    copy.Library = source.Library; copy.CurrentClip = source.CurrentClip; copy.CurrentFrame = source.CurrentFrame;
                }
                else if (component is TileSpriteClipper)
                {
                    TileSpriteClipper source = (TileSpriteClipper)component, copy = clone.AddComponent<TileSpriteClipper>();
                    copy.updateEveryFrame = source.updateEveryFrame; copy.clipMode = source.clipMode; copy.doOptimize = source.doOptimize;
                }
                else if (component is MeshFilter) clone.AddComponent<MeshFilter>();
            }
            foreach (Transform child in transform.children)
            {
                GameObject childCopy = child.gameObject.Clone(); childCopy.transform.SetParent(clone.transform, false);
            }
            return clone;
        }
    }

    public class Transform : Component
    {
        private Transform parentValue;
        public readonly List<Transform> children = new List<Transform>();
        public Transform parent { get { return parentValue; } set { SetParent(value, true); } }
        public Vector3 localPosition, localScale = Vector3.one;
        public Quaternion localRotation = Quaternion.Euler(Vector3.zero);
        public Vector3 localEulerAngles { get { return localRotation.eulerAngles; } set { localRotation = Quaternion.Euler(value); } }
        public Vector3 position { get { return parent == null ? localPosition : parent.TransformPoint(localPosition); } set { localPosition = parent == null ? value : parent.InverseTransformPoint(value); } }
        public Quaternion rotation { get { return parent == null ? localRotation : parent.rotation * localRotation; } set { localRotation = parent == null ? value : Quaternion.Inverse(parent.rotation) * value; } }
        public Vector3 lossyScale { get { return parent == null ? localScale : Vector3.Scale(parent.lossyScale, localScale); } }
        public Vector3 TransformPoint(Vector3 value) { return position + rotation.Rotate(Vector3.Scale(lossyScale, value)); }
        public Transform Find(string childName) { return children.FirstOrDefault(child => child.gameObject.name == childName); }
        public Vector3 InverseTransformPoint(Vector3 value)
        {
            Vector3 delta = Quaternion.Inverse(rotation).Rotate(value - position), size = lossyScale;
            return new Vector3(delta.x / size.x, delta.y / size.y, delta.z / size.z);
        }
        public void SetParent(Transform target, bool worldPositionStays)
        {
            Vector3 world = position; Quaternion worldRotation = rotation;
            if (parentValue != null) parentValue.children.Remove(this);
            parentValue = target;
            if (target != null) target.children.Add(this);
            if (worldPositionStays) { position = world; rotation = worldRotation; }
        }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 one { get { return new Vector3(1f, 1f, 1f); } }
        public static Vector3 Scale(Vector3 left, Vector3 right) { return new Vector3(left.x * right.x, left.y * right.y, left.z * right.z); }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
    }

    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }

    public struct Quaternion
    {
        private float angle;
        public Vector3 eulerAngles { get { return new Vector3(0f, 0f, angle); } }
        public static Quaternion Euler(Vector3 value) { return new Quaternion { angle = value.z }; }
        public static Quaternion Inverse(Quaternion value) { return new Quaternion { angle = -value.angle }; }
        public static Quaternion operator *(Quaternion left, Quaternion right) { return new Quaternion { angle = left.angle + right.angle }; }
        internal Vector3 Rotate(Vector3 value)
        {
            double radians = angle * Math.PI / 180.0;
            return new Vector3((float)(value.x * Math.Cos(radians) - value.y * Math.Sin(radians)),
                (float)(value.x * Math.Sin(radians) + value.y * Math.Cos(radians)), value.z);
        }
    }

    public struct Color32 { public byte r, g, b, a; public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; } }
    public class Renderer : Component { public bool enabled = true; public int sortingLayerID, sortingOrder; }
    public class WaitForEndOfFrame { }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static float Sign(float value) { return value < 0f ? -1f : 1f; } }
    public static class Debug { public static void LogError(string value) { throw new InvalidOperationException(value); } }
}

public partial class tk2dBaseSprite : UnityEngine.Behaviour
{
    public bool ignoresTiltworldDepth, IsPerpendicular = true, FlipX, FlipY;
    public tk2dBaseSprite attachParent;
    public float HeightOffGround;
    public UnityEngine.Vector3 scale = UnityEngine.Vector3.one;
    public UnityEngine.Color32 color = new UnityEngine.Color32(255, 255, 255, 255);
    public int spriteId;
    public tk2dSpriteCollectionData Collection;
    private UnityEngine.Transform m_transform { get { return transform; } }
    public UnityEngine.Vector3 WorldBottomCenter { get { return transform.position; } }
    public UnityEngine.Renderer renderer { get { return gameObject.GetComponent<UnityEngine.Renderer>(); } }
    public void AttachRenderer(tk2dBaseSprite child) { if (child != null) child.attachParent = this; }
    public void ForceRotationRebuild() { }
    public void ForceBuild() { TileSpriteClipper clipper = gameObject.GetComponent<TileSpriteClipper>(); if (clipper != null) clipper.ForceBuilds++; }
    protected void UpdateZDepthInternal(float depth, float currentY) { UnityEngine.Vector3 position = transform.position; position.z = depth; transform.position = position; }
    public void UpdateZDepth()
    {
        if (ignoresTiltworldDepth || attachParent != null) return;
        UnityEngine.Vector3 position = transform.position; position.z = position.y - HeightOffGround; transform.position = position;
    }
}

public class tk2dSprite : tk2dBaseSprite
{
    public void SetSprite(tk2dSpriteCollectionData collection, int id) { Collection = collection; spriteId = id; }
}

public class tk2dSpriteAnimationClip { public int[] frames = new int[4]; }
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dSpriteAnimator : UnityEngine.Behaviour
{ public tk2dSpriteAnimation Library; public tk2dSpriteAnimationClip CurrentClip; public int CurrentFrame; }
public class tk2dSpriteCollectionData
{
    public readonly Dictionary<int, tk2dSpriteDefinition.AttachPoint[]> Points = new Dictionary<int, tk2dSpriteDefinition.AttachPoint[]>();
    public tk2dSpriteDefinition.AttachPoint[] GetAttachPoints(int id) { tk2dSpriteDefinition.AttachPoint[] points; return Points.TryGetValue(id, out points) ? points : null; }
}
public class tk2dSpriteDefinition { public class AttachPoint { public string name; public UnityEngine.Vector3 position; public float angle; } }
public class tk2dSpriteAttachPoint : UnityEngine.Component
{ public UnityEngine.Transform jetpack; public UnityEngine.Transform GetAttachPointByName(string name) { return name == "jetpack" ? jetpack : null; } }
public class MeshFilter : UnityEngine.Component { }
public class BraveBehaviour : UnityEngine.Behaviour { public tk2dSprite sprite; }

public partial class TileSpriteClipper : BraveBehaviour
{
    private bool enabledValue = true;
    public override bool enabled
    {
        get { return enabledValue; }
        set { if (enabledValue && !value) OnDisable(); enabledValue = value; }
    }
    public bool doOptimize, updateEveryFrame;
    public int BoundaryCalls, ForceBuilds;
    public ClipMode clipMode;
    public float clipY;
    public enum ClipMode { GroundDecal, WallEnterer, PitBounds, ClipBelowY }
    private void ClipToY() { BoundaryCalls++; }
    private void ClipToTileBounds() { BoundaryCalls++; }
}

public class PlayerItem : UnityEngine.Component
{
    public int PickupObjectId;
    public bool PreventCooldownBar;
    public PlayerController LastOwner;
    private bool active;
    public bool IsCurrentlyActive { get { return active; } protected set { active = value; } }
    protected virtual void DoEffect(PlayerController user) { }
    protected virtual void DoActiveEffect(PlayerController user) { }
    protected virtual void OnPreDrop(PlayerController user) { }
    protected virtual void OnDestroy() { }
    public virtual void Update() { }
    public virtual void OnItemSwitched(PlayerController user) { }
    public virtual DebrisObject Drop(PlayerController user, float overrideForce = 4f) { OnPreDrop(user); user.activeItems.Remove(this); return null; }
    public void Pickup(PlayerController user) { LastOwner = user; user.activeItems.Add(this); }
}

public class DebrisObject : UnityEngine.Component { }
public static class BraveMathCollege { public static float Atan2Degrees(UnityEngine.Vector2 value) { return (float)(Math.Atan2(value.y, value.x) * 180.0 / Math.PI); } }
public class ActorBase : UnityEngine.Component { public tk2dSprite sprite; }
public partial class PlayerController : ActorBase
{
    public readonly List<PlayerItem> activeItems = new List<PlayerItem>();
    private readonly List<tk2dBaseSprite> m_attachedSprites = new List<tk2dBaseSprite>();
    private readonly List<float> m_attachedSpriteDepths = new List<float>();
    public bool IsDodgeRolling;
    public UnityEngine.Vector2 lockedDodgeRollDirection;
    public float m_currentGunAngle;
    public Stats stats = new Stats();
    public void SetIsFlying(bool value, string reason) { }
    public void Depth() { HandleAttachedSpriteDepth(m_currentGunAngle); sprite.UpdateZDepth(); }
}

public class Stats { public void RecalculateStats(PlayerController owner) { } }
public class GameManager
{
    public enum LevelOverrideState { NONE, END_TIMES }
    public static readonly GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
    public bool IsLoadingLevel;
    public LevelOverrideState CurrentLevelOverrideState;
}
public static class AkSoundEngine { public static void PostEvent(string name, UnityEngine.GameObject owner) { } }
public static class DeadlyDeadlyGoopManager { public static void IgniteGoopsCircle(UnityEngine.Vector3 position, float radius) { } }
public static class PickupObjectDatabase { public static JetpackItem item; public static object GetById(int id) { return item; } }

namespace HarmonyLib
{
    public class Harmony { public void Patch(MethodInfo original, HarmonyMethod postfix) { } }
    public class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic); }
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        private const byte ProtocolRevision = 255;
        private const float ProjectileSnapshotInterval = 0.05f, GameplayHeartbeatInterval = 1f;
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient, ClientRecoveryBlocked;
        private byte mySlot;
        private int manualPeer, hostFloorCounter = 2, myFloor = 2;
        private uint currentEnvelopeBinding = 51;
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, UnityEngine.GameObject> ghosts = new Dictionary<int, UnityEngine.GameObject>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private sealed class Peer { internal int assignedSlot, floor = 2, handle; internal uint originBinding = 51; }
        private bool LocalVitalsReady() { return sessionStarted && !ClientRecoveryBlocked && !GameManager.Instance.IsLoadingLevel; }
        private object StartCoroutine(System.Collections.IEnumerator routine) { return routine; }
        private Peer PlayerShotPeer(int slot) { Peer value; return peers.TryGetValue(slot, out value) ? value : null; }
        private tk2dBaseSprite BodySpriteFor(int slot, UnityEngine.GameObject ghost) { return ghost.GetComponent<tk2dBaseSprite>(); }
        private void SendWorldPacket(byte[] packet, int peer) { sent.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        private byte[] WrapPoseForOrigin(byte[] packet, ushort floor, uint binding) { return packet; }
        private void SendTo(byte[] packet, int peer) { sent.Add(packet); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static int checks, failures;
        private static void Check(bool value, string label) { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + label); } }
        private static bool Near(float left, float right) { return Math.Abs(left - right) < 0.0001f; }

        private static UnityEngine.GameObject Part(string name, int spriteId, int clipId, int frame, bool floor)
        {
            UnityEngine.GameObject go = new UnityEngine.GameObject(name);
            tk2dSprite sprite = go.AddComponent<tk2dSprite>(); sprite.spriteId = spriteId;
            sprite.Collection = new tk2dSpriteCollectionData(); sprite.color = new UnityEngine.Color32(11, 22, 33, 44);
            sprite.HeightOffGround = 0.15f; sprite.renderer.sortingLayerID = 3; sprite.renderer.sortingOrder = 4;
            tk2dSpriteAnimationClip clip = new tk2dSpriteAnimationClip();
            tk2dSpriteAnimator animator = go.AddComponent<tk2dSpriteAnimator>();
            animator.Library = new tk2dSpriteAnimation { clips = new tk2dSpriteAnimationClip[41] };
            animator.Library.clips[clipId] = clip; animator.CurrentClip = clip; animator.CurrentFrame = frame;
            if (floor)
            {
                go.AddComponent<MeshFilter>(); TileSpriteClipper clipper = go.AddComponent<TileSpriteClipper>();
                clipper.updateEveryFrame = true; clipper.clipMode = TileSpriteClipper.ClipMode.GroundDecal;
            }
            return go;
        }

        private static PlayerController Owner()
        {
            UnityEngine.GameObject go = new UnityEngine.GameObject("owner");
            PlayerController owner = go.AddComponent<PlayerController>(); owner.sprite = go.AddComponent<tk2dSprite>();
            owner.sprite.transform.position = new UnityEngine.Vector3(1f, 2f, 3f);
            tk2dSpriteAttachPoint attach = go.GetOrAddComponent<tk2dSpriteAttachPoint>();
            attach.jetpack = new UnityEngine.GameObject("jetpack").transform; attach.jetpack.SetParent(owner.sprite.transform, false);
            attach.jetpack.localPosition = new UnityEngine.Vector3(.5f, 1f, .25f);
            return owner;
        }

        private static UnityEngine.GameObject Prefab()
        {
            UnityEngine.GameObject root = Part("JetpackAttachment", 438, 38, 0, false);
            UnityEngine.GameObject exhaust = Part("exhaust", 38, 7, 2, false);
            UnityEngine.GameObject floor = Part("floor", 40, 8, 3, true);
            exhaust.transform.SetParent(root.transform, false); exhaust.transform.localPosition = new UnityEngine.Vector3(-.25f, -.4375f, .4375f);
            floor.transform.SetParent(root.transform, false); floor.transform.localPosition = new UnityEngine.Vector3(-1f, -1.75f, 2.3375f);
            return root;
        }

        private static EtgMultiplayerPlugin Observer(bool client) { return Observer(client, 1); }
        private static EtgMultiplayerPlugin Observer(bool client, int sourceSlot)
        {
            EtgMultiplayerPlugin observer = new EtgMultiplayerPlugin { IsClient = client, mySlot = 2 };
            observer.peers[sourceSlot] = new EtgMultiplayerPlugin.Peer { assignedSlot = sourceSlot, originBinding = 51, floor = 2 };
            observer.peers[2] = new EtgMultiplayerPlugin.Peer { assignedSlot = 2, originBinding = 52, floor = 2, handle = 2 };
            UnityEngine.GameObject ghost = new UnityEngine.GameObject("ghost");
            tk2dSprite body = ghost.AddComponent<tk2dSprite>(); body.spriteId = 700;
            body.Collection = new tk2dSpriteCollectionData();
            body.Collection.Points[700] = new[] { new tk2dSpriteDefinition.AttachPoint {
                name = "jetpack", position = new UnityEngine.Vector3(1f, .5f, .4f), angle = 35f } };
            body.transform.position = new UnityEngine.Vector3(10f, 20f, 30f); observer.ghosts[sourceSlot] = ghost;
            return observer;
        }

        private static void Sample(EtgMultiplayerPlugin sender, PlayerController owner)
        {
            EtgMultiplayerPlugin.Instance = sender; sender.sent.Clear();
            typeof(EtgMultiplayerPlugin).GetMethod("SamplePlayerJetpack", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(sender, new object[] { owner });
        }

        public static int Main()
        {
            try
            {
                PlayerController owner = Owner();
                JetpackItem item = new UnityEngine.GameObject("JetpackItem").AddComponent<JetpackItem>();
                item.PickupObjectId = 106; item.prefabToAttachToPlayer = Prefab(); item.Pickup(owner);
                PickupObjectDatabase.item = item; GameManager.Instance.PrimaryPlayer = owner;
                GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.NONE;
                MethodInfo activate = typeof(JetpackItem).GetMethod("DoEffect", BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo stop = typeof(JetpackItem).GetMethod("DoActiveEffect", BindingFlags.Instance | BindingFlags.NonPublic);
                EtgMultiplayerPlugin neverActive = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
                Sample(neverActive, owner); Check(neverActive.sent.Count == 0, "never-active source sends no empty state");
                activate.Invoke(item, new object[] { owner }); Check(item.IsCurrentlyActive, "native DoEffect activates the real item");
                Check(owner.sprite.gameObject.GetComponent<tk2dSpriteAttachPoint>().jetpack == itemInstance(item).transform.parent,
                    "native RegisterAttachedObject binds at the real jetpack attach point");
                owner.Depth();

                EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
                EtgMultiplayerPlugin host = Observer(false), client = Observer(true);
                Sample(sender, owner); Check(sender.sent.Count == 1, "source Sample sends one active state");
                if (sender.sent.Count != 1)
                {
                    Console.WriteLine("PLAYER_JETPACK checks=" + checks + " failures=" + failures);
                    return failures == 0 ? 0 : 1;
                }
                byte[] packet = sender.sent[0]; Check(PlayerJetpackWire.Valid(packet, 255), "source packet passes production boundary");
                PlayerJetpackWire.Frame frame = PlayerJetpackWire.ReadValidated(packet);
                Check(frame.Root.Clip == 38 && frame.Exhaust.Clip == 7 && frame.Floor.Clip == 8
                    && frame.Root.Frame == 0 && frame.Exhaust.Frame == 2 && frame.Floor.Frame == 3,
                    "three real animation cursors survive the wire");
                Check(frame.Root.Position.x == 0f && Near(frame.Exhaust.Position.x, -.25f)
                    && Near(frame.Floor.Position.y, -1.75f), "source uses root.parent and child root-local transforms");
                EtgMultiplayerPlugin.Instance = host;
                host.HandlePlayerJetpackUplink(packet, host.peers[1]); Check(host.sent.Count == 1, "host uplink relays source packet");
                host.TickPlayerJetpack();
                Check(host.jetpackViews[1].Visual.Root != null, "host receive and Tick consumes its uplink");
                EtgMultiplayerPlugin.Instance = client; client.ReceivePlayerJetpack(host.sent[0]); client.TickPlayerJetpack();
                PlayerJetpackVisual visual = client.jetpackViews[1].Visual;
                Check(visual.Root != null && visual.Sprites[0].transform.parent.parent == client.ghosts[1].transform,
                    "client receive and Tick creates the final body child tree");
                Check(visual.Sprites[0].spriteId == 438 && visual.Sprites[1].spriteId == 38 && visual.Sprites[2].spriteId == 40,
                    "visual consumes all three source sprite ids");
                Check(Near(visual.Sprites[1].transform.localPosition.x, -.25f), "visual preserves child root-local pose");
                Check(visual.Sprites[1].color.r == 11 && visual.Sprites[1].color.a == 44
                    && visual.Sprites[1].renderer.sortingLayerID == 3, "actual visual color and sorting survive receive");
                Check(visual.Sprites[2].GetComponent<TileSpriteClipper>() != null
                    && visual.Sprites[2].GetComponent<TileSpriteClipper>().BoundaryCalls > 0
                    && visual.Sprites[2].GetComponent<TileSpriteClipper>().ForceBuilds > 0,
                    "original clipper DoClip and OnDisable rebuild boundary execute; tile geometry is stubbed");
                float expectedDepth = 30f + frame.Root.Depth - (visual.Sprites[0].transform.position.y - 20f);
                visual.Sprites[0].UpdateZDepth();
                Check(Near(visual.Sprites[0].transform.position.z, expectedDepth), "final body depth residual applied once");
                visual.Apply(frame, client.ghosts[1].GetComponent<tk2dSprite>(), item.prefabToAttachToPlayer);
                client.ghosts[1].GetComponent<tk2dSprite>().Collection.Points[700][0].position = new UnityEngine.Vector3(2f, -1f, .2f);
                client.TickPlayerJetpack(); Check(Near(visual.Root.transform.parent.localPosition.x, 2f), "final body frame reanchors on Tick");
                client.ghosts[1] = Observer(true).ghosts[1]; client.TickPlayerJetpack();
                Check(client.jetpackViews[1].Visual.Root != null && client.jetpackViews[1].Visual.Root.transform.parent.parent == client.ghosts[1].transform,
                    "replacement ghost receives the current visual tree");
                client.peers[1].floor = 3; client.TickPlayerJetpack(); Check(client.jetpackViews[1] == null, "floor retirement clears the remote jetpack slot");

                sender.sent.Clear(); EtgMultiplayerPlugin.Instance = sender; stop.Invoke(item, new object[] { owner });
                EtgMultiplayerPlugin.PlayerJetpackStoppedPostfix(item, owner);
                Check(sender.sent.Count == 1 && (PlayerJetpackWire.ReadValidated(sender.sent[0]).Flags & PlayerJetpackWire.Present) == 0,
                    "native DoActiveEffect stop hook sends immediate terminal");
                EtgMultiplayerPlugin.Instance = host; host.ReceivePlayerJetpack(sender.sent[0]); host.TickPlayerJetpack();
                Check(host.jetpackViews[1].Visual.Root == null, "terminal receive clears the visual tree");
                Sample(sender, owner); Check(sender.sent.Count == 0, "terminal is not flooded between heartbeats");
                UnityEngine.Time.unscaledTime += 1f; Sample(sender, owner);
                Check(sender.sent.Count == 1 && PlayerJetpackWire.Valid(sender.sent[0], 255), "absent heartbeat restates after a dropped terminal");

                EtgMultiplayerPlugin hostSource = new EtgMultiplayerPlugin { IsClient = false, mySlot = 0 };
                EtgMultiplayerPlugin hostClient = Observer(true, 0); activate.Invoke(item, new object[] { owner });
                Sample(hostSource, owner); Check(hostSource.sent.Count == 1, "host source broadcasts the active state");
                hostClient.ReceivePlayerJetpack(hostSource.sent[0]); hostClient.TickPlayerJetpack();
                Check(hostClient.jetpackViews[0].Visual.Root != null, "host source reaches client receive and Tick");
                GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.END_TIMES;
                item.Update(); EtgMultiplayerPlugin.Instance = hostSource; EtgMultiplayerPlugin.PlayerJetpackStoppedPostfix(item, owner);
                Check(!item.IsCurrentlyActive && (itemInstance(item) == null || !itemInstance(item)), "native END_TIMES Update ends the attachment");
                GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.NONE;

                activate.Invoke(item, new object[] { owner }); item.OnItemSwitched(owner);
                Check(!item.IsCurrentlyActive && (itemInstance(item) == null || !itemInstance(item)), "native OnItemSwitched retires attachment");
                activate.Invoke(item, new object[] { owner }); item.Drop(owner);
                Check(!item.IsCurrentlyActive && (itemInstance(item) == null || !itemInstance(item)), "native inherited Drop invokes extracted OnPreDrop");
                host.ClearPlayerJetpackSlot(1); Check(host.jetpackViews[1] == null, "slot retirement clears state");
                host.ClearPlayerJetpack(); client.ClearPlayerJetpack();
                Check(host.jetpackViews.All(view => view == null) && client.jetpackViews.All(view => view == null),
                    "session retirement clears every consumer");
                Check(!PlayerJetpackWire.Valid(packet, 254), "revision mismatch rejected at boundary");
            }
            catch (Exception error) { failures++; Console.WriteLine("ERROR " + error); }
            Console.WriteLine("PLAYER_JETPACK checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }

        private static UnityEngine.GameObject itemInstance(JetpackItem item)
        {
            return (UnityEngine.GameObject)typeof(JetpackItem).GetField("instanceJetpack", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(item);
        }
    }
}
