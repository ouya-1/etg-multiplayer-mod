using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        internal bool destroyed;
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public sealed class GameObject : Object
    {
        public string name;
        public int layer;
        public bool activeInHierarchy = true;
        public readonly Transform transform;
        public readonly List<Component> components = new List<Component>();
        public GameObject(string name = "boundary") { this.name = name; transform = new Transform(); }
        public T AddComponent<T>() where T : Component, new()
        {
            T value = new T { gameObject = this };
            components.Add(value);
            if (value is tk2dSprite) { AddComponent<MeshFilter>(); AddComponent<Renderer>(); }
            return value;
        }
        public T GetComponent<T>() where T : class
        {
            foreach (Component component in components) if (component is T) return component as T;
            return null;
        }
    }
    public sealed class Transform
    {
        public Transform parent;
        public Vector3 localPosition, localScale = new Vector3(1f, 1f, 1f), localEulerAngles;
        public Vector3 position
        {
            get { return parent == null ? localPosition : parent.position + localPosition; }
            set { localPosition = parent == null ? value : value - parent.position; }
        }
        public Vector3 eulerAngles { get { return localEulerAngles; } }
        public Quaternion localRotation
        {
            get { return Quaternion.Euler(0f, 0f, localEulerAngles.z); }
            set { localEulerAngles = new Vector3(0f, 0f, value.z); }
        }
        public void SetParent(Transform target, bool keepWorld)
        {
            Vector3 world = position;
            parent = target;
            if (keepWorld) position = world;
        }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
    }
    public struct Quaternion
    {
        public float z;
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { z = z }; }
    }
    public sealed class MeshFilter : Component { }
    public sealed class Renderer : Component
    {
        public bool enabled = true;
        public int sortingLayerID, sortingOrder;
        public Material sharedMaterial;
    }
    public sealed class Material { public string shader; }
    public struct Color
    {
        public float r, g, b, a;
        public static implicit operator Color(Color32 color) { return new Color { r = color.r / 255f, g = color.g / 255f, b = color.b / 255f, a = color.a / 255f }; }
        public static implicit operator Color32(Color color) { return new Color32((byte)Math.Round(color.r * 255f), (byte)Math.Round(color.g * 255f), (byte)Math.Round(color.b * 255f), (byte)Math.Round(color.a * 255f)); }
        public static bool operator ==(Color left, Color right) { return left.r == right.r && left.g == right.g && left.b == right.b && left.a == right.a; }
        public static bool operator !=(Color left, Color right) { return !(left == right); }
        public override bool Equals(object other) { return other is Color && this == (Color)other; }
        public override int GetHashCode() { return r.GetHashCode(); }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public static class Mathf { public static int Min(int left, int right) { return Math.Min(left, right); } }
    public static class Time { public static float unscaledTime; }
}

public class tk2dBaseSprite : Component
{
    public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_SIMPLE, OVERRIDE_MATERIAL_COMPLEX }
}
public sealed class tk2dSprite : tk2dBaseSprite
{
    public int spriteId;
    public tk2dSpriteCollectionData Collection;
    public bool FlipX, FlipY, ignoresTiltworldDepth, IsPerpendicular;
    public float HeightOffGround;
    public SpriteMaterialOverrideMode OverrideMaterialMode;
    public Vector3 scale = new Vector3(1f, 1f, 1f);
    public Color color = new Color32(255, 255, 255, 255);
    public Renderer renderer { get { return GetComponent<Renderer>(); } }
    public void SetSprite(tk2dSpriteCollectionData collection, int sprite)
    { Collection = collection; spriteId = sprite; renderer.sharedMaterial = collection.materialInsts[0]; }
    public void ForceRotationRebuild() { }
}
public sealed class tk2dSpriteCollectionData
{
    public tk2dSpriteCollectionData inst { get { return this; } }
    public object[] spriteDefinitions = new object[26];
    public Material[] materialInsts = { new Material { shader = "tk2d/CutoutVertexColorTintableTilted" } };
}
public sealed class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; public int spriteId; }
public sealed class tk2dSpriteAnimationClip { public string name; public tk2dSpriteAnimationFrame[] frames; }
public sealed class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public sealed class tk2dSpriteAnimator : Component
{
    public tk2dSpriteAnimation Library;
    public tk2dSpriteAnimationClip CurrentClip;
    public int CurrentFrame;
    public tk2dSprite Sprite { get { return GetComponent<tk2dSprite>(); } }
    public int GetClipIdByName(string name) { return Array.FindIndex(Library.clips, clip => clip.name == name); }
}
public sealed class PlayerController : Component
{
    public static GameObject nextAttached;
    public tk2dSprite sprite;
    public int registrations;
    public GameObject RegisterAttachedObject(GameObject prefab, string attachPoint, float depth)
    {
        registrations++;
        nextAttached.transform.SetParent(sprite.transform, false);
        return nextAttached;
    }
}
public sealed class CardboardBoxItem
{
    public GameObject prefabToAttachToPlayer;
    public bool IsCurrentlyActive;
    private void DoEffect(PlayerController owner) { }
}
public static class PickupObjectDatabase
{
    public static CardboardBoxItem item;
    public static object GetById(int id) { return id == 216 ? item : null; }
}
public sealed class GameManager { public static readonly GameManager Instance = new GameManager(); public PlayerController PrimaryPlayer; }
public static class SpawnManager
{
    public static bool Despawn(GameObject source) { source.destroyed = true; source.activeInHierarchy = false; return false; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer { internal int assignedSlot, floor = 2; internal uint originBinding; internal PeerHandle handle; }
        private const int MaxPeers = 3;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float ProjectileSnapshotInterval = 0.05f;
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient, ClientRecoveryBlocked, localReady = true;
        private byte mySlot;
        private int myFloor = 2, hostFloorCounter = 2;
        private PeerHandle manualPeer;
        private uint currentEnvelopeBinding, sessionEpoch = 1, localBinding = 55;
        private Guid wireSessionId = Guid.Parse("12345678-1234-1234-1234-123456789012");
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Peer> remote = new Dictionary<int, Peer>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, tk2dBaseSprite> bodySprites = new Dictionary<int, tk2dBaseSprite>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<PeerHandle> targets = new List<PeerHandle>();
        private bool LocalVitalsReady() { return sessionStarted && !ClientRecoveryBlocked && localReady; }
        private Peer PlayerShotPeer(int slot) { Peer peer; return remote.TryGetValue(slot, out peer) ? peer : null; }
        private tk2dBaseSprite BodySpriteFor(int slot, GameObject ghost) { return bodySprites[slot]; }
        private void SendWorldPacket(byte[] packet, PeerHandle target)
        { sent.Add(EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, (ushort)myFloor, sessionEpoch, wireSessionId, localBinding)); targets.Add(target); }
        private bool BroadcastWorldPacket(byte[] packet)
        { SendWorldPacket(packet, new PeerHandle()); return true; }
        private byte[] WrapPoseForOrigin(byte[] packet, ushort floor, uint binding)
        { return EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, floor, sessionEpoch, wireSessionId, binding); }
        private void SendTo(byte[] packet, PeerHandle target) { sent.Add(packet); targets.Add(target); }
        private static int checks, failures;
        private static void Check(bool value, string label)
        { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + label); } }

        private static GameObject Box(tk2dSpriteCollectionData collection)
        {
            var source = new GameObject("CardboardBox");
            source.AddComponent<tk2dSprite>().SetSprite(collection, 13);
            var animator = source.AddComponent<tk2dSpriteAnimator>();
            string[] names = { "idle", "idle_back", "move_right_forward", "move_right_backwards", "cardboard_on", "cardboard_off" };
            int[][] frames = { new[] { 1, 25, 9, 15 }, new[] { 6, 19, 17, 22 }, new[] { 8, 23, 5, 21 },
                new[] { 3, 7, 18, 4 }, new[] { 13, 10, 24, 2, 1 }, new[] { 20, 12, 16, 0, 11, 0, 11 } };
            var clips = new tk2dSpriteAnimationClip[names.Length];
            for (int index = 0; index < names.Length; index++)
            {
                clips[index] = new tk2dSpriteAnimationClip { name = names[index], frames = new tk2dSpriteAnimationFrame[frames[index].Length] };
                for (int frame = 0; frame < frames[index].Length; frame++)
                    clips[index].frames[frame] = new tk2dSpriteAnimationFrame { spriteCollection = collection, spriteId = frames[index][frame] };
            }
            animator.Library = new tk2dSpriteAnimation { clips = clips };
            animator.CurrentClip = clips[4];
            return source;
        }

        private static PlayerController Player()
        {
            var player = new GameObject("owner").AddComponent<PlayerController>();
            var body = new GameObject("PlayerSprite");
            body.transform.SetParent(player.transform, false);
            body.transform.localPosition = new Vector3(0f, 0f, 0.5f);
            player.sprite = body.AddComponent<tk2dSprite>();
            player.sprite.HeightOffGround = -0.5f;
            return player;
        }

        private static void Phase(GameObject source, int clip, int frame)
        {
            var animator = source.GetComponent<tk2dSpriteAnimator>();
            animator.CurrentClip = animator.Library.clips[clip]; animator.CurrentFrame = frame;
            source.GetComponent<tk2dSprite>().spriteId = animator.CurrentClip.frames[frame].spriteId;
        }

        private static PlayerCardboardWire.Frame LastFrame(EtgMultiplayerPlugin plugin)
        {
            Check(plugin.sent.Count > 0, "real source sender emitted");
            if (plugin.sent.Count == 0) return new PlayerCardboardWire.Frame { Boxes = new PlayerCardboardWire.State[0] };
            WireEnvelope envelope; string reason;
            byte[] data = plugin.sent[plugin.sent.Count - 1];
            Check(EnvelopeCodec.TryRead(data, data.Length, out envelope, out reason), "real envelope decodes source snapshot");
            byte[] inner = new byte[envelope.InnerLength];
            Array.Copy(data, envelope.InnerOffset, inner, 0, inner.Length);
            Check(PlayerCardboardWire.Valid(inner, ProtocolRevision), "actual sender satisfies actual cardboard boundary");
            return PlayerCardboardWire.ReadValidated(inner);
        }

        private static void SourceLifecycle()
        {
            Time.unscaledTime = 10f;
            var collection = new tk2dSpriteCollectionData();
            PickupObjectDatabase.item = new CardboardBoxItem { prefabToAttachToPlayer = Box(collection), IsCurrentlyActive = true };
            var owner = Player(); GameManager.Instance.PrimaryPlayer = owner;
            var source = Box(collection); PlayerController.nextAttached = source;
            var plugin = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1, manualPeer = new PeerHandle { id = 11 } };
            Instance = plugin;
            Check(ReferenceEquals(SpawnPlayerCardboardSource(owner, PickupObjectDatabase.item.prefabToAttachToPlayer, "", 0f), source)
                && owner.registrations == 1, "source wrapper returns the one native attachment result");
            var sprite = source.GetComponent<tk2dSprite>();
            source.transform.localPosition = new Vector3(-0.5f, 0.75f, -0.2f);
            source.transform.localEulerAngles = new Vector3(0f, 0f, 17f);
            source.transform.localScale = new Vector3(1f, 2f, 1f);
            sprite.scale = new Vector3(0.75f, 1f, 1f); sprite.HeightOffGround = 0.3f;
            sprite.color = new Color32(40, 90, 180, 200); sprite.FlipX = true;
            sprite.renderer.sortingLayerID = 22; sprite.renderer.sortingOrder = -3; source.layer = 17;
            Phase(source, 4, 2); plugin.TickPlayerCardboard();
            var on = LastFrame(plugin);
            Check(on.Boxes.Length == 1, "captured actual attachment count");
            if (on.Boxes.Length == 0) return;
            var state = on.Boxes[0];
            Check(state.Clip == 4 && state.AnimationFrame == 2 && state.Sprite == 24, "actual on nonzero animation phase captured");
            Check((state.Flags & PlayerCardboardWire.Attached) != 0 && (state.Flags & PlayerCardboardWire.FlipX) != 0,
                "actual body parent and box flip captured");
            Check(state.X == -0.5f && state.Y == 0.75f && state.Z == source.transform.position.z && state.Rotation == 17f,
                "final attached local XY and evaluated world depth captured");
            Check(state.ScaleY == 2f && state.SpriteScaleX == 0.75f && state.Height == 0.3f && state.Material == 0,
                "both scale levels, height and live material captured");
            Check(state.Color == 0xC8B45A28u && state.Layer == 17 && state.SortingLayer == 22 && state.SortingOrder == -3,
                "actual RGBA and renderer ordering captured");
            owner.sprite.renderer.enabled = false;
            foreach (int clip in new[] { 0, 1, 2, 3 })
            {
                Time.unscaledTime += 0.1f; Phase(source, clip, 2); plugin.TickPlayerCardboard();
                state = LastFrame(plugin).Boxes[0];
                Check(state.Clip == clip && state.AnimationFrame == 2 && (state.Flags & PlayerCardboardWire.Visible) != 0,
                    "native idle/moving/front/back clips survive hidden owner body " + clip);
            }
            PickupObjectDatabase.item.IsCurrentlyActive = false;
            source.transform.SetParent(null, true); Phase(source, 5, 3);
            Vector3 detached = source.transform.position;
            Time.unscaledTime += 0.1f; plugin.TickPlayerCardboard(); var off = LastFrame(plugin);
            state = off.Boxes.Length == 0 ? new PlayerCardboardWire.State() : off.Boxes[0];
            Check(state.Instance == on.Boxes[0].Instance && state.Clip == 5 && state.AnimationFrame == 3 && state.Sprite == 0,
                "inactive item keeps same real box and off blank frame");
            Check((state.Flags & PlayerCardboardWire.Attached) == 0 && state.X == detached.x && state.Y == detached.y,
                "real unparent switches to fixed world position");
            owner.transform.position = new Vector3(50f, 60f, 0f);
            var second = Box(collection); PlayerController.nextAttached = second;
            SpawnPlayerCardboardSource(owner, PickupObjectDatabase.item.prefabToAttachToPlayer, "", 0f);
            plugin.TickPlayerCardboard(); var overlap = LastFrame(plugin);
            Check(overlap.Boxes.Length == 2 && overlap.Boxes[0].Instance != overlap.Boxes[1].Instance,
                "fresh on and previous off are independent simultaneous instances");
            Check(overlap.Boxes.Length == 2 && overlap.Boxes[0].X == detached.x && overlap.Boxes[0].Y == detached.y,
                "old off does not follow moving owner or new attachment");
            SpawnManager.Despawn(source); plugin.TickPlayerCardboard();
            var one = LastFrame(plugin);
            Check(one.Boxes.Length == 1 && overlap.Boxes.Length == 2 && one.Boxes[0].Instance == overlap.Boxes[1].Instance,
                "actual old source termination removes just old instance");
            SpawnManager.Despawn(second); plugin.TickPlayerCardboard();
            Check(LastFrame(plugin).Boxes.Length == 0, "actual last source termination emits full absence");
            Time.unscaledTime += 0.1f; plugin.TickPlayerCardboard();
            Check(LastFrame(plugin).Boxes.Length == 0, "absence heartbeat repairs dropped terminal sample");
            Check(owner.registrations == 2, "capture never replays the native item effect");
            Instance = null;
        }

        private static PlayerCardboardWire.State State(uint instance, bool attached)
        {
            return new PlayerCardboardWire.State { Instance = instance, Clip = attached ? (ushort)3 : (ushort)5,
                AnimationFrame = attached ? (ushort)2 : (ushort)3, Sprite = attached ? (ushort)18 : (ushort)0,
                Flags = (byte)(PlayerCardboardWire.Visible | PlayerCardboardWire.FlipX | (attached ? PlayerCardboardWire.Attached : 0)),
                X = 0.25f, Y = 1f, Z = -0.2f, Rotation = 90f, ScaleX = 1f, ScaleY = 2f, ScaleZ = 1f,
                SpriteScaleX = 0.75f, SpriteScaleY = 1f, SpriteScaleZ = 1f, Height = 0.3f,
                Layer = 17, SortingLayer = 22, SortingOrder = -3, Color = 0xC8B45A28u };
        }

        private static PlayerCardboardWire.Frame Frame(uint sequence, params PlayerCardboardWire.State[] states)
        { return new PlayerCardboardWire.Frame { Slot = 1, Sequence = sequence, SourceTick = 123456, Boxes = states }; }

        private static EtgMultiplayerPlugin Receiver()
        {
            var plugin = new EtgMultiplayerPlugin { currentEnvelopeBinding = 55 };
            var peer = new Peer { assignedSlot = 1, originBinding = 55, handle = new PeerHandle { id = 11 } };
            plugin.remote[1] = peer; plugin.peers[1] = peer;
            var ghost = new GameObject("ghost");
            var body = new GameObject("PlayerSprite");
            body.transform.SetParent(ghost.transform, false);
            body.transform.localPosition = new Vector3(0f, 0f, 0.5f);
            var bodySprite = body.AddComponent<tk2dSprite>(); bodySprite.renderer.enabled = false;
            bodySprite.HeightOffGround = -0.5f;
            plugin.bodySprites[1] = bodySprite;
            ghost.transform.position = new Vector3(10f, 20f, -0.5f);
            plugin.ghosts[1] = ghost;
            return plugin;
        }

        private static void ReceiveLifecycle()
        {
            Time.unscaledTime = 20f;
            var plugin = Receiver();
            Check(plugin.AcceptPlayerCardboard(Frame(1, State(1, true))), "lawful source snapshot accepted");
            plugin.TickPlayerCardboard();
            var view = plugin.cardboardViews[1];
            Check(view.Sprites.Count == 1, "consumer creates one source-bound cardboard");
            if (view.Sprites.Count == 0) return;
            var sprite = view.Sprites[1];
            tk2dSprite body = (tk2dSprite)plugin.BodySpriteFor(1, plugin.ghosts[1]);
            Check(sprite.transform.parent == body.transform && body.transform.parent == plugin.ghosts[1].transform
                && sprite.transform.position.x == 10.25f,
                "actual body transform anchors attached box");
            Check(sprite.renderer.enabled && !body.renderer.enabled,
                "box renderer remains independent of hidden body");
            Check(sprite.spriteId == 18 && sprite.FlipX && Math.Abs(sprite.transform.position.z - (-0.7f)) < 0.0001f
                && sprite.transform.localScale.y == 2f && sprite.scale.x == 0.75f && sprite.HeightOffGround == 0.3f,
                "actual sprite, flip, depth, scale and height consumed");
            Check(sprite.renderer.sharedMaterial == PickupObjectDatabase.item.prefabToAttachToPlayer.GetComponent<tk2dSprite>().Collection.materialInsts[0]
                && sprite.renderer.sortingLayerID == 22 && sprite.renderer.sortingOrder == -3
                && ((Color32)sprite.color).r == 40 && ((Color32)sprite.color).a == 200,
                "native template material and source ordering retained");
            Check(sprite.gameObject.components.Count == 3 && sprite.GetComponent<tk2dSpriteAnimator>() == null
                && sprite.GetComponent<PlayerController>() == null, "pure visual creates no animator, item, collider or gameplay controller");
            Check(plugin.AcceptPlayerCardboard(Frame(2, State(1, false), State(2, true))), "actual detached off and new on accepted together");
            plugin.TickPlayerCardboard();
            Check(view.Sprites.Count == 2 && ReferenceEquals(sprite, view.Sprites[1]), "unparent preserves visual identity while new instance appears");
            Check(sprite.transform.parent == null && sprite.spriteId == 0 && sprite.renderer.enabled,
                "off keeps true blank sprite without inventing hidden state");
            Vector3 fixedPosition = sprite.transform.position;
            plugin.ghosts[1].transform.position = new Vector3(80f, 90f, 3f); plugin.TickPlayerCardboard();
            Check(sprite.transform.position.x == fixedPosition.x && sprite.transform.position.y == fixedPosition.y
                && view.Sprites[2].transform.position.x == 80.25f, "unbound off stays in world as newly attached box follows body");
            Check(!plugin.AcceptPlayerCardboard(Frame(1, State(1, true))) && view.Sprites.Count == 2,
                "older attached state cannot rebind ended phase");
            Check(plugin.AcceptPlayerCardboard(Frame(3, State(2, true))), "ordered full table retires old off only");
            Check(!sprite.renderer.enabled && view.Sprites.Count == 1, "real absence destroys detached visual");
            sprite = view.Sprites[2];
            plugin.RetirePlayerCardboardGhost(1);
            Check(view.Sprites.Count == 0 && !sprite.renderer.enabled && view.Frame.Sequence == 3,
                "ghost retirement clears attached and unbound visuals and preserves sequence");
            Check(!plugin.AcceptPlayerCardboard(Frame(2, State(2, true))), "retired watermark rejects stale replay");
            Check(plugin.AcceptPlayerCardboard(Frame(4, State(2, true))), "new heartbeat resumes after ghost rebuild"); plugin.TickPlayerCardboard();
            plugin.remote[1].originBinding = 66; plugin.TickPlayerCardboard();
            Check(view.Sprites.Count == 0 && !plugin.AcceptPlayerCardboard(Frame(5, State(2, true))), "binding replacement retires and rejects old namespace");
            plugin.currentEnvelopeBinding = 66;
            Check(plugin.AcceptPlayerCardboard(Frame(1, State(3, true))), "new owner namespace accepts its first sequence"); plugin.TickPlayerCardboard();
            view = plugin.cardboardViews[1]; plugin.hostFloorCounter = 3; plugin.TickPlayerCardboard();
            Check(view.Sprites.Count == 0, "floor change retires every box phase");
            plugin.hostFloorCounter = 2;
            Check(plugin.AcceptPlayerCardboard(Frame(2, State(3, false))), "fresh world off snapshot accepted"); plugin.TickPlayerCardboard();
            Time.unscaledTime += 0.8f; plugin.TickPlayerCardboard();
            Check(view.Sprites.Count == 0, "missing owner snapshots expire detached off as well");
            Check(plugin.AcceptPlayerCardboard(Frame(3, State(4, true))), "fresh state can resume after lease"); plugin.TickPlayerCardboard();
            plugin.ClientRecoveryBlocked = true; plugin.TickPlayerCardboard();
            Check(view.Sprites.Count == 0, "recovery blocks and clears visual consumers");
        }

        private static void RelayAndWire()
        {
            var plugin = Receiver();
            plugin.peers[2] = new Peer { assignedSlot = 2, originBinding = 66, handle = new PeerHandle { id = 22 } };
            byte[] packet = PlayerCardboardWire.Encode(Frame(1, State(1, false), State(2, true)), ProtocolRevision);
            Check(PlayerCardboardWire.Valid(packet, ProtocolRevision), "actual complete-table wire shape valid");
            plugin.HandlePlayerCardboardUplink(packet, plugin.remote[1]);
            Check(plugin.sent.Count == 1 && plugin.targets[0].id == 22, "host consumes and relays original source without self echo");
            if (plugin.sent.Count != 0)
            {
                WireEnvelope envelope; string reason;
                Check(EnvelopeCodec.TryRead(plugin.sent[0], plugin.sent[0].Length, out envelope, out reason)
                    && envelope.OriginBindingId == 55 && envelope.Scope == WireProtocol.ScopeFloor && envelope.Floor == 2,
                    "actual envelope codec preserves source binding, floor and session");
            }
            TransportOpcodePolicy policy;
            Check(EtgMultiplayerTransportPolicy.TryGet(PlayerCardboardWire.Message, out policy)
                && policy.Channel == ChannelId.State && policy.Delivery == DeliveryKind.UnreliableNoDelay,
                "actual production table admits periodic cardboard snapshots");
            var states = new PlayerCardboardWire.State[PlayerCardboardWire.MaxRecords];
            for (int index = 0; index < states.Length; index++) states[index] = State((uint)index + 1, true);
            byte[] maximum = PlayerCardboardWire.Encode(Frame(2, states), ProtocolRevision);
            Check(maximum.Length == 1136 && maximum.Length <= 1164 && PlayerCardboardWire.Valid(maximum, ProtocolRevision),
                "maximum table fits real inner payload budget");
            for (int length = 0; length < packet.Length; length++)
            {
                byte[] truncated = new byte[length]; Array.Copy(packet, truncated, length);
                Check(!PlayerCardboardWire.Valid(truncated, ProtocolRevision), "truncated source table rejected " + length);
            }
            byte[] invalid = (byte[])packet.Clone(); invalid[PlayerCardboardWire.HeaderSize + 4] = 128;
            Check(!PlayerCardboardWire.Valid(invalid, ProtocolRevision), "unknown wire flags rejected once at boundary");
            invalid = (byte[])packet.Clone(); ProjectileWire.WriteSingle(invalid, PlayerCardboardWire.HeaderSize + 24, float.NaN);
            Check(!PlayerCardboardWire.Valid(invalid, ProtocolRevision), "nonfinite transform rejected once at boundary");
            invalid = (byte[])packet.Clone(); ProjectileWire.WriteUInt32(invalid, PlayerCardboardWire.HeaderSize + PlayerCardboardWire.RecordSize, 1);
            Check(!PlayerCardboardWire.Valid(invalid, ProtocolRevision), "duplicate instance in source table rejected");
            Check(!PlayerCardboardWire.Valid(packet, (byte)(ProtocolRevision - 1)), "foreign revision not silently decoded");
            var registration = new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(PlayerController), "RegisterAttachedObject"));
            var untouched = new CodeInstruction(OpCodes.Ldstr, "cardboard_on");
            var output = new List<CodeInstruction>(PlayerCardboardSpawnTranspiler(new[] { registration, untouched }));
            Check(output[0].Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "SpawnPlayerCardboardSource"))
                && ReferenceEquals(output[1], untouched), "real transpiler changes only native source registration call");
        }

        private static bool Deliver(EtgMultiplayerPlugin source, EtgMultiplayerPlugin host, EtgMultiplayerPlugin observer)
        {
            Check(source.sent.Count != 0, "end-to-end real capture sent an envelope");
            if (source.sent.Count == 0) return false;
            byte[] envelopeBytes = source.sent[source.sent.Count - 1];
            WireEnvelope envelope; string reason;
            bool decoded = EnvelopeCodec.TryRead(envelopeBytes, envelopeBytes.Length, out envelope, out reason);
            Check(decoded, "end-to-end actual capture envelope decoded");
            if (!decoded) return false;
            byte[] packet = new byte[envelope.InnerLength];
            Array.Copy(envelopeBytes, envelope.InnerOffset, packet, 0, packet.Length);
            Check(PlayerCardboardWire.Valid(packet, ProtocolRevision), "end-to-end actual capture passes real packet boundary");
            host.currentEnvelopeBinding = envelope.OriginBindingId;
            int previous = host.sent.Count;
            host.HandlePlayerCardboardUplink(packet, host.remote[1]); host.TickPlayerCardboard();
            Check(host.sent.Count == previous + 1, "end-to-end host accepts and relays real captured packet");
            if (host.sent.Count != previous + 1) return false;
            envelopeBytes = host.sent[host.sent.Count - 1];
            decoded = EnvelopeCodec.TryRead(envelopeBytes, envelopeBytes.Length, out envelope, out reason);
            Check(decoded, "end-to-end host relay envelope decoded");
            if (!decoded) return false;
            packet = new byte[envelope.InnerLength];
            Array.Copy(envelopeBytes, envelope.InnerOffset, packet, 0, packet.Length);
            observer.currentEnvelopeBinding = envelope.OriginBindingId;
            bool accepted = observer.AcceptPlayerCardboard(PlayerCardboardWire.ReadValidated(packet));
            Check(accepted, "end-to-end observer accepts original source binding");
            if (accepted) observer.TickPlayerCardboard();
            return accepted;
        }

        private static void EndToEnd()
        {
            Time.unscaledTime = 30f;
            var owner = Player(); GameManager.Instance.PrimaryPlayer = owner;
            var source = Box(PickupObjectDatabase.item.prefabToAttachToPlayer.GetComponent<tk2dSprite>().Collection);
            PlayerController.nextAttached = source;
            var sender = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            var host = Receiver();
            host.peers[2] = new Peer { assignedSlot = 2, originBinding = 66, handle = new PeerHandle { id = 22 } };
            var observer = Receiver(); observer.IsClient = true; observer.mySlot = 2;
            Instance = sender;
            SpawnPlayerCardboardSource(owner, PickupObjectDatabase.item.prefabToAttachToPlayer, "", 0f);
            Phase(source, 4, 2); sender.TickPlayerCardboard();
            if (!Deliver(sender, host, observer)) { Instance = null; return; }
            uint identity = sender.cardboardSources[0].Instance;
            var view = observer.cardboardViews[1];
            Check(view.Sprites[identity].spriteId == source.GetComponent<tk2dSprite>().spriteId,
                "actual capture to host and observer renders exact on frame");
            source.transform.SetParent(null, true); source.transform.position = new Vector3(25f, 35f, 1f);
            Phase(source, 5, 5); Time.unscaledTime += 0.1f; sender.TickPlayerCardboard();
            if (!Deliver(sender, host, observer)) { Instance = null; return; }
            tk2dSprite visual;
            bool present = view.Sprites.TryGetValue(identity, out visual);
            Check(present && visual.transform.parent == null && visual.transform.position.x == 25f && visual.spriteId == 0,
                "actual off source crosses both real codecs and relays with blank world frame");
            SpawnManager.Despawn(source); sender.TickPlayerCardboard();
            if (Deliver(sender, host, observer))
                Check(view.Sprites.Count == 0 && host.cardboardViews[1].Sprites.Count == 0,
                    "actual source endpoint retires host and observer through full-table absence");
            Instance = null;
        }

        private static void ChildBodyDepth()
        {
            Time.unscaledTime = 40f;
            var collection = new tk2dSpriteCollectionData();
            PickupObjectDatabase.item = new CardboardBoxItem { prefabToAttachToPlayer = Box(collection) };
            var owner = Player(); GameManager.Instance.PrimaryPlayer = owner;
            owner.transform.position = new Vector3(10f, 0f, 0f);
            var source = Box(collection); PlayerController.nextAttached = source;
            var sender = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            var host = Receiver();
            host.peers[2] = new Peer { assignedSlot = 2, originBinding = 66, handle = new PeerHandle { id = 22 } };
            var observer = Receiver(); observer.IsClient = true; observer.mySlot = 2;
            Instance = sender;
            SpawnPlayerCardboardSource(owner, PickupObjectDatabase.item.prefabToAttachToPlayer, "", 0f);
            source.transform.localPosition = new Vector3(-0.5f, 0f, -0.25f);
            Phase(source, 2, 2);
            Check(source.transform.parent == owner.sprite.transform && owner.sprite.transform.parent == owner.transform,
                "depth case uses true source box under a separate body child");
            tk2dBaseSprite remoteBody = observer.BodySpriteFor(1, observer.ghosts[1]);
            Check(remoteBody.transform != observer.ghosts[1].transform && remoteBody.transform.parent == observer.ghosts[1].transform,
                "depth case uses a separate remote body child without native physics");
            foreach (float rootY in new[] { 0f, 1f, -1f })
            {
                owner.transform.position = new Vector3(10f, rootY, 0f);
                Vector3 bodyPosition = owner.sprite.transform.position;
                bodyPosition.z = bodyPosition.y - owner.sprite.HeightOffGround;
                owner.sprite.transform.position = bodyPosition;
                host.ghosts[1].transform.position = new Vector3(10f, rootY, -0.5f);
                observer.ghosts[1].transform.position = new Vector3(10f, rootY, -0.5f);
                Time.unscaledTime += 0.1f; sender.TickPlayerCardboard();
                PlayerCardboardWire.Frame captured = LastFrame(sender);
                Check(captured.Boxes.Length == 1 && captured.Boxes[0].Z == source.transform.position.z,
                    "actual source worldZ captures native child-parent depth");
                if (!Deliver(sender, host, observer)) { Instance = null; return; }
                tk2dSprite visual = observer.cardboardViews[1].Sprites[captured.Boxes[0].Instance];
                float expectedZ = source.transform.position.z - 0.5f;
                Console.WriteLine("CARDBOARD_DEPTH rootY=" + rootY + " sourceBodyWorldZ=" + bodyPosition.z
                    + " sourceBoxLocalZ=" + source.transform.localPosition.z + " sourceBoxWorldZ=" + source.transform.position.z
                    + " remoteBodyWorldZ=" + remoteBody.transform.position.z + " replayWorldZ=" + visual.transform.position.z
                    + " expectedWorldZ=" + expectedZ + " error=" + (visual.transform.position.z - expectedZ));
                Check(Math.Abs(visual.transform.position.z - expectedZ) < 0.0001f,
                    "evaluated box worldZ follows source physical depth with existing ghost offset");
                Check(Math.Abs(visual.transform.position.x - source.transform.position.x) < 0.0001f
                    && Math.Abs(visual.transform.position.y - source.transform.position.y) < 0.0001f
                    && source.transform.localPosition.z == -0.25f && remoteBody.transform.position.z == 0f,
                    "XY follows actual body child while constant source localZ and static remote parent expose depth difference");
            }
            source.transform.SetParent(null, true); Phase(source, 5, 3);
            Time.unscaledTime += 0.1f; sender.TickPlayerCardboard();
            if (Deliver(sender, host, observer))
            {
                Check(observer.cardboardViews[1].Sprites.Count == 1, "actual detached off remains a present source");
                if (observer.cardboardViews[1].Sprites.Count != 1) { Instance = null; return; }
                var visual = observer.cardboardViews[1].Sprites[sender.cardboardSources[0].Instance];
                Vector3 detached = visual.transform.position;
                Check(visual.transform.parent == null && Math.Abs(detached.z - (source.transform.position.z - 0.5f)) < 0.0001f,
                    "detached off keeps evaluated world depth and the same remote offset");
                observer.ghosts[1].transform.position = new Vector3(80f, 90f, 4f); observer.TickPlayerCardboard();
                Check(visual.transform.position.x == detached.x && visual.transform.position.y == detached.y && visual.transform.position.z == detached.z,
                    "detached off XYZ stays fixed when former body changes position and depth");
            }
            Instance = null;
        }

        public static int Main(string[] arguments)
        {
            if (arguments.Length == 0 || arguments[0] != "Depth")
            { SourceLifecycle(); ReceiveLifecycle(); RelayAndWire(); EndToEnd(); }
            ChildBodyDepth();
            Console.WriteLine("R10_PLAYER_CARDBOARD checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
