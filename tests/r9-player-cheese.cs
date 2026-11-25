using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
using HarmonyLib;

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
        public bool pooled;
        public bool activeInHierarchy = true;
        public readonly Transform transform;
        public readonly List<Component> components = new List<Component>();
        public GameObject(string name = "boundary") { this.name = name; transform = new Transform { gameObject = this }; }
        public T AddComponent<T>() where T : Component, new()
        {
            T result = new T { gameObject = this };
            components.Add(result);
            if (result is tk2dSprite) { AddComponent<MeshFilter>(); AddComponent<Renderer>(); }
            return result;
        }
        public T GetComponent<T>() where T : class
        {
            foreach (Component component in components) if (component is T) return component as T;
            return null;
        }
    }
    public sealed class Transform
    {
        public GameObject gameObject;
        public Transform parent;
        public Vector3 localPosition, localScale = new Vector3(1f, 1f, 1f);
        public Vector3 localEulerAngles;
        public Vector3 position
        {
            get
            {
                if (parent == null) return localPosition;
                Vector3 origin = parent.position;
                return new Vector3(origin.x + localPosition.x, origin.y + localPosition.y, origin.z + localPosition.z);
            }
            set
            {
                if (parent == null) localPosition = value;
                else
                {
                    Vector3 origin = parent.position;
                    localPosition = new Vector3(value.x - origin.x, value.y - origin.y, value.z - origin.z);
                }
            }
        }
        public Quaternion localRotation
        {
            get { return Quaternion.Euler(0f, 0f, localEulerAngles.z); }
            set { localEulerAngles = new Vector3(0f, 0f, value.z); }
        }
        public void SetParent(Transform target, bool keepWorld) { parent = target; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public struct Quaternion
    {
        public float z;
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { z = z }; }
    }
    public sealed class Material : Object { public string shader; }
    public sealed class MeshFilter : Component { }
    public sealed class Renderer : Component
    {
        public bool enabled = true;
        public int sortingLayerID, sortingOrder;
        public Material sharedMaterial;
    }
    public struct Color
    {
        public float r, g, b, a;
        public static implicit operator Color(Color32 color)
        { return new Color { r = color.r / 255f, g = color.g / 255f, b = color.b / 255f, a = color.a / 255f }; }
        public static implicit operator Color32(Color color)
        { return new Color32((byte)Math.Round(color.r * 255f), (byte)Math.Round(color.g * 255f), (byte)Math.Round(color.b * 255f), (byte)Math.Round(color.a * 255f)); }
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
    public int spriteId, rebuilds, orientationWrites;
    public tk2dSpriteCollectionData Collection;
    public bool FlipX, FlipY, ignoresTiltworldDepth;
    private bool perpendicular;
    public bool IsPerpendicular
    {
        get { return perpendicular; }
        set { perpendicular = value; orientationWrites++; }
    }
    public SpriteMaterialOverrideMode OverrideMaterialMode;
    public float HeightOffGround;
    public Vector3 scale = new Vector3(1f, 1f, 1f);
    public Color color = new Color32(255, 255, 255, 255);
    public Renderer renderer { get { return GetComponent<Renderer>(); } }
    public void SetSprite(tk2dSpriteCollectionData collection, int sprite)
    { Collection = collection; spriteId = sprite; renderer.sharedMaterial = collection.materialInsts[0]; }
    public void ForceRotationRebuild() { rebuilds++; }
}
public sealed class tk2dSpriteCollectionData
{
    public tk2dSpriteCollectionData inst { get { return this; } }
    public object[] spriteDefinitions = new object[300];
    public Material[] materialInsts = { new Material { shader = "tk2d/CutoutVertexColorTintableTilted" } };
}
public sealed class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; }
public sealed class tk2dSpriteAnimationClip { public string name; public tk2dSpriteAnimationFrame[] frames; }
public sealed class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public sealed class tk2dSpriteAnimator : Component
{
    public tk2dSpriteAnimation Library;
    public tk2dSpriteAnimationClip CurrentClip;
    public int CurrentFrame;
    public tk2dSprite Sprite { get { return GetComponent<tk2dSprite>(); } }
    public int GetClipIdByName(string name) { return Array.FindIndex(Library.clips, clip => clip != null && clip.name == name); }
}
public class GameActor : Component
{
    public static GameObject nextEffect;
    public GameObject PlayEffectOnActor(GameObject prefab, Vector3 offset, bool attached, bool alreadyMiddleCenter, bool useHitbox)
    { nextEffect.transform.SetParent(transform, false); return nextEffect; }
}
public sealed class PlayerController : GameActor { }
public sealed class CheeseWheelItem
{
    public GameObject TransformationVFX;
    public bool IsCurrentlyActive;
    private IEnumerator HandleDuration(PlayerController user) { yield return null; }
}
public static class PickupObjectDatabase
{
    public static CheeseWheelItem item;
    public static object GetById(int itemId) { return itemId == 662 ? item : null; }
}
public sealed class GameManager { public static GameManager Instance = new GameManager(); public PlayerController PrimaryPlayer; }
public static class SpawnManager
{
    public static int despawns;
    public static bool Despawn(GameObject source)
    {
        despawns++;
        source.activeInHierarchy = false;
        if (!source.pooled) source.destroyed = true;
        return source.pooled;
    }
}

namespace HarmonyLib
{
    public sealed class HarmonyMethod { public HarmonyMethod(Type owner, string name) { } }
    public sealed class Harmony { public void Patch(MethodInfo original, HarmonyMethod transpiler) { } }
    public static class AccessTools
    {
        public static MethodInfo Method(Type owner, string name)
        { return owner.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static); }
        public static MethodInfo Method(Type owner, string name, Type[] arguments)
        { return owner.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static, null, arguments, null); }
        public static MethodInfo EnumeratorMoveNext(MethodInfo method) { return method; }
    }
    public sealed class CodeInstruction
    {
        public OpCode opcode;
        public object operand;
        public readonly List<int> labels = new List<int>();
        public CodeInstruction(OpCode opcode, object operand) { this.opcode = opcode; this.operand = operand; }
        public bool Calls(MethodInfo method) { return (opcode == OpCodes.Call || opcode == OpCodes.Callvirt) && Equals(operand, method); }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer { internal int assignedSlot, floor = 2, handle; internal uint originBinding; }
        private const int MaxPeers = 3;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float ProjectileSnapshotInterval = 0.05f;
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient, hosting = true, ClientRecoveryBlocked, localReady = true;
        private byte mySlot;
        private int myFloor = 2, hostFloorCounter = 2, manualPeer;
        private uint currentEnvelopeBinding, sessionEpoch = 1;
        private Guid wireSessionId = Guid.Parse("12345678-1234-1234-1234-123456789012");
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Peer> remote = new Dictionary<int, Peer>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<int> targets = new List<int>();
        private bool LocalVitalsReady() { return sessionStarted && localReady; }
        private Peer PlayerShotPeer(int slot) { Peer owner; return remote.TryGetValue(slot, out owner) ? owner : null; }
        private void SendWorldPacket(byte[] packet, int target) { sent.Add(packet); targets.Add(target); }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); targets.Add(-1); return true; }
        private void SendTo(byte[] packet, int target) { sent.Add(packet); targets.Add(target); }
        private byte[] WrapPoseForOrigin(byte[] packet, ushort floor, uint binding)
        { return EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, floor, sessionEpoch, wireSessionId, binding); }
        private static int checks, failures;
        private static void Check(bool value, string label)
        { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + label); } }

        private static GameObject Effect(tk2dSpriteCollectionData collection)
        {
            var effect = new GameObject("VFX_Pacification_001") { pooled = true };
            effect.AddComponent<tk2dSprite>().SetSprite(collection, 291);
            var animator = effect.AddComponent<tk2dSpriteAnimator>();
            var clips = new tk2dSpriteAnimationClip[41];
            foreach (int index in new[] { 38, 39, 40 })
            {
                int length = index == 38 ? 8 : index == 39 ? 4 : 11;
                clips[index] = new tk2dSpriteAnimationClip { name = "clip" + index, frames = new tk2dSpriteAnimationFrame[length] };
                for (int frame = 0; frame < length; frame++) clips[index].frames[frame] = new tk2dSpriteAnimationFrame { spriteCollection = collection };
            }
            animator.Library = new tk2dSpriteAnimation { clips = clips };
            animator.CurrentClip = clips[39];
            return effect;
        }

        private static PlayerCheeseWire.Frame ReadLast(EtgMultiplayerPlugin plugin)
        {
            Check(plugin.sent.Count > 0, "actual sender emitted a snapshot");
            if (plugin.sent.Count == 0) return new PlayerCheeseWire.Frame();
            byte[] packet = plugin.sent[plugin.sent.Count - 1];
            Check(PlayerCheeseWire.Valid(packet, ProtocolRevision), "actual sender passes actual wire boundary");
            return PlayerCheeseWire.ReadValidated(packet);
        }

        private static void CaptureLifecycle()
        {
            Time.unscaledTime = 10f;
            var collection = new tk2dSpriteCollectionData();
            var source = Effect(collection);
            PickupObjectDatabase.item = new CheeseWheelItem { TransformationVFX = Effect(collection) };
            var player = new GameObject("owner").AddComponent<PlayerController>();
            GameManager.Instance.PrimaryPlayer = player;
            var plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            GameActor.nextEffect = source;
            Check(ReferenceEquals(SpawnPlayerCheeseSource(player, PickupObjectDatabase.item.TransformationVFX,
                new Vector3(), true, true, false), source), "wrapper returns exact native instance");
            var sprite = source.GetComponent<tk2dSprite>();
            var animator = source.GetComponent<tk2dSpriteAnimator>();
            Check(ReferenceEquals(sprite.renderer.sharedMaterial, collection.materialInsts[0]),
                "sender resolves the live renderer material instance from its actual collection array");
            source.transform.localPosition = new Vector3(0.125f, 0.75f, -0.2f);
            source.transform.localRotation = Quaternion.Euler(0f, 0f, 143f);
            source.transform.localScale = new Vector3(1.5f, 0.75f, 1f);
            source.layer = 17;
            sprite.scale = new Vector3(2f, 1f, 1f);
            sprite.HeightOffGround = 0.2f;
            sprite.color = new Color32(40, 90, 180, 200);
            sprite.renderer.sortingLayerID = 31;
            sprite.renderer.sortingOrder = 7;
            animator.CurrentFrame = 2; sprite.spriteId = 290;
            plugin.TickPlayerCheese();
            var intro = ReadLast(plugin);
            Check(intro.Instance != 0 && intro.Clip == 39 && intro.AnimationFrame == 2 && intro.Sprite == 290, "actual nonzero intro frame captured");
            Check(intro.Rotation == 143f && intro.X == 0.125f && intro.Y == 0.75f && intro.Z == -0.2f, "actual local rotation and evaluated depth captured");
            Check(intro.ScaleX == 1.5f && intro.SpriteScaleX == 2f && intro.Material == 0 && intro.Height == 0.2f, "source scale material and height captured");
            Check(intro.Layer == 17 && intro.SortingLayer == 31 && intro.SortingOrder == 7 && intro.Color == 0xC8B45A28u, "renderer and RGBA captured");
            Time.unscaledTime += 0.1f;
            animator.CurrentClip = animator.Library.clips[38]; animator.CurrentFrame = 6; sprite.spriteId = 279;
            plugin.TickPlayerCheese();
            var loop = ReadLast(plugin);
            Check(loop.Clip == 38 && loop.AnimationFrame == 6 && loop.Sprite == 279, "actual loop replaces intro without duration inference");
            Check(loop.Instance == intro.Instance && loop.Rotation == intro.Rotation, "stopped movement preserves actual rotation and source identity");
            Time.unscaledTime += 0.1f;
            animator.CurrentClip = animator.Library.clips[40]; animator.CurrentFrame = 9; sprite.spriteId = 294;
            sprite.renderer.enabled = false;
            PickupObjectDatabase.item.IsCurrentlyActive = false;
            plugin.TickPlayerCheese();
            var outro = ReadLast(plugin);
            Check(outro.Instance == intro.Instance && outro.Clip == 40 && outro.AnimationFrame == 9, "inactive flag does not invent end before native Despawn");
            Check((outro.Flags & PlayerCheeseWire.Visible) == 0, "hidden native renderer remains a present instance");
            Check(DespawnPlayerCheeseSource(source), "native Despawn result preserved");
            Check(!source.destroyed && !source.activeInHierarchy, "native pooled Despawn deactivates rather than destroys the source");
            plugin.TickPlayerCheese();
            var end = ReadLast(plugin);
            Check(end.Instance == 0 && end.Sequence > outro.Sequence, "actual native Despawn emits ordered absence");
            Time.unscaledTime += 0.1f; plugin.TickPlayerCheese();
            Check(ReadLast(plugin).Instance == 0, "absence repeats after dropped terminal snapshot");
            source.destroyed = false; source.activeInHierarchy = true;
            SpawnPlayerCheeseSource(player, PickupObjectDatabase.item.TransformationVFX, new Vector3(), true, true, false);
            plugin.TickPlayerCheese();
            Check(ReadLast(plugin).Instance != intro.Instance, "pooled source reused with a new invocation identity");
            Instance = null;
        }

        private static PlayerCheeseWire.Frame Present(uint sequence, uint instance = 1)
        {
            return new PlayerCheeseWire.Frame { Slot = 1, Sequence = sequence, Instance = instance,
                Clip = 40, AnimationFrame = 4, Sprite = 287, Flags = PlayerCheeseWire.Visible | PlayerCheeseWire.FlipX,
                X = 0.25f, Y = 1f, Z = -0.3f, Rotation = 271f, Height = 0.2f, ScaleX = 1f, ScaleY = 2f,
                ScaleZ = 1f, SpriteScaleX = 1.25f, SpriteScaleY = 1f, SpriteScaleZ = 1f, Layer = 12,
                SortingLayer = 22, SortingOrder = -3, Color = 0xFF804020u };
        }

        private static void ReceiveLifecycle()
        {
            Time.unscaledTime = 20f;
            var plugin = new EtgMultiplayerPlugin { currentEnvelopeBinding = 101 };
            var owner = new Peer { assignedSlot = 1, originBinding = 101, handle = 1 };
            plugin.remote[1] = owner;
            plugin.ghosts[1] = new GameObject("hidden_body_ghost");
            plugin.ghosts[1].transform.position = new Vector3(0f, 0f, 5.5f);
            Check(plugin.AcceptPlayerCheese(Present(1)), "accept lawful owner snapshot");
            plugin.TickPlayerCheese();
            var view = plugin.cheeseViews[1];
            Check(view.Sprite != null && view.Sprite.spriteId == 287, "remote actual outro frame rendered directly");
            if (view.Sprite == null) return;
            var sprite = view.Sprite;
            Check(sprite.transform.parent == plugin.ghosts[1].transform && sprite.transform.localPosition.z == -0.3f
                && sprite.ignoresTiltworldDepth, "ghost anchoring keeps evaluated source local depth");
            Check(Math.Abs(sprite.transform.position.z - 5.2f) < 0.0001f,
                "copied source localZ composes under the existing ghost-root minus-0.5 depth bias");
            Check(sprite.transform.localEulerAngles.z == 271f && sprite.scale.x == 1.25f
                && sprite.transform.localScale.y == 2f, "source rotation and both scale levels consumed");
            Check(sprite.renderer.sharedMaterial == PickupObjectDatabase.item.TransformationVFX.GetComponent<tk2dSprite>().Collection.materialInsts[0]
                && sprite.renderer.sortingLayerID == 22 && sprite.renderer.sortingOrder == -3, "native material binding and sorting consumed");
            Check(sprite.renderer.enabled && sprite.gameObject.components.Count == 3 && sprite.GetComponent<tk2dSpriteAnimator>() == null
                && sprite.GetComponent<GameActor>() == null, "pure sprite mesh renderer only; no animator or gameplay owner");
            int orientationWrites = sprite.orientationWrites;
            plugin.TickPlayerCheese(); plugin.TickPlayerCheese();
            Check(sprite.orientationWrites == orientationWrites, "unchanged orientation does not trigger native ForceBuild again");
            var upright = Present(2);
            upright.Flags |= PlayerCheeseWire.Perpendicular;
            Check(plugin.AcceptPlayerCheese(upright), "changed native orientation accepted");
            plugin.TickPlayerCheese(); plugin.TickPlayerCheese();
            Check(sprite.IsPerpendicular && sprite.orientationWrites == orientationWrites + 1,
                "changed orientation rebuilds exactly once then remains stable");
            Check(!plugin.AcceptPlayerCheese(Present(1)) && ReferenceEquals(sprite, view.Sprite), "duplicate cannot restart phase or recreate render object");
            var absent = new PlayerCheeseWire.Frame { Slot = 1, Sequence = 3 };
            Check(plugin.AcceptPlayerCheese(absent) && view.Sprite == null && !sprite.renderer.enabled, "terminal absence retires exact view");
            Check(!plugin.AcceptPlayerCheese(Present(2)) && view.Frame.Instance == 0, "older presence cannot resurrect after Despawn");
            Check(plugin.AcceptPlayerCheese(Present(4, 2)), "new invocation accepted"); plugin.TickPlayerCheese();
            sprite = view.Sprite;
            plugin.RetirePlayerCheeseGhost(1);
            Check(view.Sprite == null && view.Frame.Sequence == 4 && !sprite.renderer.enabled, "ghost retirement keeps watermark");
            Check(plugin.AcceptPlayerCheese(Present(5, 2)), "source heartbeat resumes after ghost rebuild"); plugin.TickPlayerCheese();
            owner.originBinding = 202; plugin.TickPlayerCheese();
            Check(view.Sprite == null, "binding replacement retires old view");
            Check(!plugin.AcceptPlayerCheese(Present(6, 2)), "old envelope binding cannot recreate replacement owner");
            plugin.currentEnvelopeBinding = 202;
            Check(plugin.AcceptPlayerCheese(Present(1, 3)), "new binding starts its own sequence namespace"); plugin.TickPlayerCheese();
            view = plugin.cheeseViews[1];
            plugin.hostFloorCounter = 3; plugin.TickPlayerCheese();
            Check(view.Sprite == null, "floor change retires previous floor rendering");
            plugin.hostFloorCounter = 2; plugin.currentEnvelopeBinding = 202;
            Check(plugin.AcceptPlayerCheese(Present(2, 3)), "current source can refresh again"); plugin.TickPlayerCheese();
            Time.unscaledTime += 0.8f; plugin.TickPlayerCheese();
            Check(view.Sprite == null && !plugin.AcceptPlayerCheese(Present(1, 3)), "expired view retires without accepting older traffic");
        }

        private static void RelayAndWire()
        {
            var plugin = new EtgMultiplayerPlugin { currentEnvelopeBinding = 55 };
            var owner = new Peer { assignedSlot = 1, originBinding = 55, handle = 11 };
            plugin.remote[1] = owner; plugin.peers[1] = owner;
            plugin.peers[2] = new Peer { assignedSlot = 2, originBinding = 66, handle = 22 };
            byte[] packet = PlayerCheeseWire.Encode(Present(1), ProtocolRevision);
            Check(packet.Length == PlayerCheeseWire.StateSize && PlayerCheeseWire.Valid(packet, ProtocolRevision), "state packet round trip within payload budget");
            var roundtrip = PlayerCheeseWire.ReadValidated(packet);
            Check(roundtrip.Sprite == 287 && roundtrip.Rotation == 271f && roundtrip.Color == 0xFF804020u, "wire retains actual sprite rotation RGBA");
            plugin.HandlePlayerCheeseUplink(packet, owner);
            Check(plugin.sent.Count == 1 && plugin.targets[0] == 22, "host relays to other peer without echoing native owner");
            if (plugin.sent.Count > 0)
            {
                WireEnvelope envelope; string error;
                bool decoded = EnvelopeCodec.TryRead(plugin.sent[0], plugin.sent[0].Length, out envelope, out error);
                Check(decoded && envelope.OriginBindingId == 55 && envelope.Floor == 2
                    && envelope.Scope == WireProtocol.ScopeFloor, "relay preserves true origin through real envelope codec");
            }
            packet[5] = 2; plugin.HandlePlayerCheeseUplink(packet, owner);
            Check(plugin.sent.Count == 1, "mismatched assigned slot is not relayed");
            byte[] absent = PlayerCheeseWire.Encode(new PlayerCheeseWire.Frame { Slot = 1, Sequence = 2 }, ProtocolRevision);
            Check(absent.Length == PlayerCheeseWire.HeaderSize && PlayerCheeseWire.Valid(absent, ProtocolRevision), "terminal snapshot has explicit absence shape");
            for (int length = 0; length < packet.Length; length++)
            {
                byte[] truncated = new byte[length]; Array.Copy(packet, truncated, length);
                Check(!PlayerCheeseWire.Valid(truncated, ProtocolRevision), "reject truncated packet length " + length);
            }
            byte[] invalid = (byte[])packet.Clone(); invalid[6] = 128;
            Check(!PlayerCheeseWire.Valid(invalid, ProtocolRevision), "unknown flags rejected at boundary");
            invalid = (byte[])packet.Clone(); ProjectileWire.WriteSingle(invalid, 51, float.NaN);
            Check(!PlayerCheeseWire.Valid(invalid, ProtocolRevision), "nonfinite rotation rejected at boundary");
            Check(!PlayerCheeseWire.Valid(packet, (byte)(ProtocolRevision - 1)), "wrong revision rejected");
            var spawn = new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(typeof(GameActor), "PlayEffectOnActor")); spawn.labels.Add(9);
            var despawn = new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(SpawnManager), "Despawn"));
            var preserved = new CodeInstruction(OpCodes.Ldstr, "Resourceful_Rat_pac_outro");
            var rewritten = new List<CodeInstruction>(PlayerCheeseDurationTranspiler(new[] { spawn, preserved, despawn }));
            Check(rewritten[0].Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "SpawnPlayerCheeseSource"))
                && rewritten[0].labels[0] == 9 && ReferenceEquals(rewritten[1], preserved), "actual transpiler replaces creation without changing native phase or labels");
            Check(rewritten[2].Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "DespawnPlayerCheeseSource")), "actual transpiler binds native Despawn");
        }

        public static int Run()
        {
            CaptureLifecycle(); ReceiveLifecycle(); RelayAndWire();
            Console.WriteLine("R9_PLAYER_CHEESE checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
