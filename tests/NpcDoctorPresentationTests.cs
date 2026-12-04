using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return value != null; }
        public static bool operator ==(Object first, Object second)
        {
            bool leftNull = ReferenceEquals(first, null) || first.destroyed;
            bool rightNull = ReferenceEquals(second, null) || second.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(first, second);
        }
        public static bool operator !=(Object first, Object second) { return !(first == second); }
        public override bool Equals(object other) { return this == other as Object; }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static T Instantiate<T>(T original, Vector3 position, Quaternion rotation) where T : Object
        {
            GameObject source = original as GameObject;
            GameObject clone = new GameObject(source.name + "(Clone)");
            tk2dBaseSprite template = source.GetComponent<tk2dBaseSprite>();
            if (template != null) tk2dBaseSprite.AddComponent<tk2dSprite>(clone, template.Collection, template.spriteId);
            clone.transform.position = position;
            return clone as T;
        }
        public static void Destroy(Object target)
        {
            GameObject owner = target as GameObject;
            if (owner != null) { owner.SetActive(false); foreach (Component part in owner.parts) part.destroyed = true; }
            target.destroyed = true;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>(bool inactive = false) where T : class { return gameObject.GetComponentsInChildren<T>(inactive); }
        public Renderer renderer { get { return gameObject.GetComponent<Renderer>(); } }
    }
    public class MonoBehaviour : Component
    {
        public bool enabled = true;
        public tk2dBaseSprite sprite { get { return GetComponent<tk2dBaseSprite>(); } }
        public Coroutine StartCoroutine(IEnumerator body)
        {
            Coroutine routine = new Coroutine { body = body };
            routine.Advance(); Fixture.routines.Add(routine); return routine;
        }
    }
    public sealed class Coroutine
    {
        internal IEnumerator body;
        internal bool done;
        internal void Advance()
        {
            if (done) return;
            Coroutine child = body.Current as Coroutine;
            if (child != null && !child.done) return;
            done = !body.MoveNext();
        }
    }
    public partial class GameObject : Object
    {
        public string name;
        public int layer = 22, scene = 1;
        public bool activeInHierarchy = true;
        internal List<Component> parts = new List<Component>();
        public Transform transform;
        public GameObject(string value = "fixture") { name = value; transform = new Transform { gameObject = this }; Fixture.objects.Add(this); }
        public void SetActive(bool value) { activeInHierarchy = value; }
        public T AddComponent<T>() where T : Component, new()
        { T part = new T { gameObject = this }; parts.Add(part); return part; }
        public T GetComponent<T>() where T : class { return parts.Where(part => !part.destroyed).OfType<T>().FirstOrDefault(); }
        public T[] GetComponentsInChildren<T>(bool inactive = false) where T : class
        {
            return Fixture.objects.Where(value => !value.destroyed && (value == this || value.transform.parent == transform))
                .SelectMany(value => value.parts).Where(part => !part.destroyed).OfType<T>().ToArray();
        }
    }
    public class Transform
    {
        public GameObject gameObject;
        public Transform parent;
        private Vector3 positionValue;
        public Vector3 position { get { return parent == null ? positionValue : parent.position + positionValue; }
            set { positionValue = parent == null ? value : value - parent.position; } }
        public Vector3 localPosition { get { return positionValue; } set { positionValue = value; } }
    }
    public class Renderer : Component { public bool enabled = true; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 right { get { return new Vector2(1, 0); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public static float Distance(Vector2 first, Vector2 second) { return (float)Math.Sqrt((first - second).sqrMagnitude); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 operator +(Vector3 first, Vector3 second) { return new Vector3(first.x + second.x, first.y + second.y, first.z + second.z); }
        public static Vector3 operator -(Vector3 first, Vector3 second) { return new Vector3(first.x - second.x, first.y - second.y, first.z - second.z); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Quaternion { public static Quaternion identity; }
    public struct Color { public float r, g, b, a; }
    public struct Bounds { public Vector3 extents; }
    public class WaitForSeconds { public WaitForSeconds(float value) { } }
    public static class Time { public static float unscaledTime; }
    public static class Resources
    {
        public static T[] FindObjectsOfTypeAll<T>() where T : Component
        { return Fixture.objects.Where(value => !value.destroyed).SelectMany(value => value.parts).OfType<T>().ToArray(); }
    }
    public static class Mathf
    {
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Lerp(float first, float second, float amount) { return first + (second - first) * amount; }
        public static float Sin(float angle) { return (float)Math.Sin(angle); }
    }
    public static class Random { public static float Range(float first, float second) { return first; } }
    public static class Debug { public static void Log(object message) { } }
}
public static class Extensions
{
    public static Vector2 PositionVector2(this Transform transform) { return transform.position; }
    public static Vector2 XY(this Vector3 value) { return value; }
    public static bool Approximately(this Vector2 first, Vector2 second) { return Vector2.Distance(first, second) < 0.01f; }
    public static Vector3 ToVector3ZUp(this Vector2 value) { return new Vector3(value.x, value.y, 0); }
    public static RoomHandler GetAbsoluteRoom(this Vector2 value) { return Fixture.room; }
}
public class tk2dSpriteCollectionData { public object[] spriteDefinitions = new object[64]; }
public class tk2dBaseSprite : MonoBehaviour
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public bool FlipX, FlipY, IsPerpendicular, automaticallyManagesDepth = true;
    public float HeightOffGround;
    public Color color;
    public Vector3 scale = new Vector3(1, 1, 1);
    public Vector2 WorldTopCenter { get { return transform.position.XY() + new Vector2(0.5f, 1); } }
    public Bounds GetBounds() { return new Bounds { extents = new Vector3(0.5f, 1, 0) }; }
    protected virtual void UpdateCollider() { Fixture.colliderCalls++; }
    protected virtual void CreateCollider() { Fixture.colliderCalls++; }
    public static T AddComponent<T>(GameObject owner, tk2dSpriteCollectionData collection, int sprite) where T : tk2dBaseSprite, new()
    {
        if (owner.GetComponent<Renderer>() == null) owner.AddComponent<Renderer>();
        T component = owner.AddComponent<T>(); component.SetSprite(collection, sprite); component.CreateCollider(); return component;
    }
    public void SetSprite(tk2dSpriteCollectionData collection, int sprite) { Collection = collection; spriteId = sprite; UpdateCollider(); }
    public void UpdateZDepth() { }
    public void AttachRenderer(tk2dBaseSprite sprite) { }
}
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dSpriteAnimator : MonoBehaviour
{
    public tk2dSpriteAnimation Library;
    public tk2dSpriteAnimationClip DefaultClip, current;
    public int GetClipIdByName(string name) { return Array.FindIndex(Library.clips, clip => clip.name == name); }
    public tk2dSpriteAnimationClip GetClipById(int index) { return index < 0 || index >= Library.clips.Length ? null : Library.clips[index]; }
    public bool IsPlaying(tk2dSpriteAnimationClip clip) { return current == clip; }
    public void Play(tk2dSpriteAnimationClip clip) { current = clip; Fixture.idlePlays++; }
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip, int> AnimationEventTriggered;
    public void Fire(string name)
    { if (AnimationEventTriggered != null) AnimationEventTriggered(this, new tk2dSpriteAnimationClip { frame = new tk2dSpriteAnimationFrame { eventInfo = name } }, 0); }
}
public class tk2dSpriteAnimationFrame { public string eventInfo, eventAudio; }
public class tk2dSpriteAnimationClip
{
    public string name;
    public tk2dSpriteAnimationFrame frame;
    public tk2dSpriteAnimationFrame[] frames;
    public tk2dSpriteAnimationFrame GetFrame(int index) { return frame; }
}
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class DirectionalAnimation
{
    public string name;
    public sealed class Info { public string name; }
    public Info GetInfo(float angle) { return new Info { name = name }; }
}
public class AIAnimator
{
    public DirectionalAnimation IdleAnimation = new DirectionalAnimation();
    public float FacingDirection;
    public string current;
    public void PlayUntilCancelled(string name) { current = name; }
    public void PlayUntilFinished(string name) { current = name; }
    public void PlayForDuration(string name, float duration) { current = name; }
    public bool IsPlaying(string name) { return current == name; }
}
public class SpeculativeRigidbody { public void Reinitialize() { } }
public class PhysicsEngine
{
    public static PhysicsEngine Instance = new PhysicsEngine();
    public void RegisterOverlappingGhostCollisionExceptions(SpeculativeRigidbody body) { }
}
public class HealthHaver
{
    public float health = 1, maximum = 3;
    public float GetMaxHealth() { return maximum; }
    public float GetCurrentHealth() { return health; }
    public void ApplyHealing(float amount) { health += amount; Fixture.heals++; }
}
public partial class GameActor : MonoBehaviour { }
public class PlayerController : GameActor
{
    public bool usingForcedInput;
    public HealthHaver healthHaver = new HealthHaver();
    public RoomHandler CurrentRoom;
    public HashSet<string> locks = new HashSet<string>();
    public Vector2 CenterPosition { get { return transform.position; } }
    public void ForceMoveToPoint(Vector2 position, float duration) { transform.position = position; }
    public void WarpToPoint(Vector2 position) { transform.position = position; }
    public void ForceStaticFaceDirection(Vector2 direction) { }
    public void SetInputOverride(string name) { locks.Add(name); }
    public void ClearInputOverride(string name) { locks.Remove(name); }
}
public class TalkDoerLite : GameActor
{
    public PlayerController TalkingPlayer;
    public bool IsTalking, IsInteractable = true;
    public AIAnimator aiAnimator = new AIAnimator();
    public tk2dSpriteAnimator spriteAnimator { get { return GetComponent<tk2dSpriteAnimator>(); } }
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public PlayMakerFSM fsm = new PlayMakerFSM();
    public PlayMakerFSM GetDungeonFSM() { return fsm; }
    public void Interact(PlayerController player)
    {
        if (!IsInteractable || IsTalking) return;
        TalkingPlayer = player;
        if (Fixture.beginConversationImmediately) IsTalking = true;
    }
    private void UpdateOutlines() { }
}
public class PlayMakerFSM { public PlayMakerFSM Fsm { get { return this; } } public bool SuppressGlobalTransitions; }
public interface IPlaceConfigurable { }
namespace Dungeonator
{
    public class RoomHandler { public List<RoomHandler> connectedRooms = new List<RoomHandler>(); public bool ShouldAttemptProceduralLock; public float AttemptProceduralLockChance; }
    public class Dungeon : MonoBehaviour { }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public Dungeon Dungeon;
    public bool IsLoadingLevel;
}
public static class ResourceCache { public static GameObject fairy; public static UnityEngine.Object Acquire(string path) { return fairy; } }
public static class SpawnManager
{
    public static GameObject SpawnVFX(GameObject prefab, bool ignoresPools)
    { return UnityEngine.Object.Instantiate(prefab, Vector3.zero, Quaternion.identity); }
    public static void Despawn(GameObject owner) { owner.SetActive(false); }
}
public static class BraveTime { public static float DeltaTime = 0.1f; }
public static class AkSoundEngine
{
    public static uint PostEvent(string name, GameObject emitter)
    { Fixture.audio.Add(name); return 1; }
}
public class GameUIRoot { public static GameUIRoot Instance = new GameUIRoot(); public void ShowCoreUI(string name) { } }
public static class SpriteOutlineManager
{
    public static List<tk2dSprite> outlines = new List<tk2dSprite>();
    public static tk2dSprite[] GetOutlineSprites(tk2dBaseSprite sprite) { return outlines.ToArray(); }
}
namespace EtgMultiplayer
{
    internal static class WireProtocol { internal const uint Magic = 0x4D475445; }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const int MaxPeers = 3;
        private const byte ProtocolRevision = 255;
        public bool sessionStarted = true, IsClient;
        public byte mySlot;
        private int manualPeer;
        private uint currentEnvelopeBinding = 7;
        private sealed partial class Peer { public int assignedSlot, handle; public uint originBinding = 7; }
        private FloorDescriptor currentFloorDescriptor = new FloorDescriptor { generation = 2, epoch = 42 };
        public bool floorReady = true;
        private bool FloorAlreadyStandsHere(object floor) { return floorReady && !GameManager.Instance.IsLoadingLevel; }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        public readonly List<byte[]> packets = new List<byte[]>();
        public bool transportConnected = true;
        public readonly List<byte[]> offlinePackets = new List<byte[]>();
        private void BroadcastWorldPacket(byte[] packet) { packets.Add(packet); }
        private void SendWorldPacket(byte[] packet, int peer)
        { if (transportConnected) packets.Add(packet); else offlinePackets.Add(packet); }
        partial void InstallNpcDoctorPresentationHooks(Harmony harmony);
        public void Install() { InstallNpcDoctorPresentationHooks(new Harmony("etgm.doctor.fixture")); }
        public void Tick() { TickDoctorPresentation(); }
        public void Receive(byte[] packet, int slot = -1)
        {
            if (!NpcDoctorWire.Valid(packet, ProtocolRevision)) { Fixture.rejected++; return; }
            if (slot < 0) HandleDoctorFrame(packet);
            else HandleDoctorUplink(packet, new Peer { assignedSlot = slot });
        }
        public void Remote(int slot, GameObject ghost) { remotePlayers[slot] = new Peer { assignedSlot = slot }; ghosts[slot] = ghost; }
        public void Remove(int slot) { remotePlayers.Remove(slot); ghosts.Remove(slot); RemoveDoctorParticipant(slot); }
        public void Clear() { ClearDoctorPresentation(); }
        public void Replay(int slot) { ReplayDoctorPresentation(new Peer { assignedSlot = slot, handle = slot }); }
        public void Recovered() { RepublishLocalDoctorPresentation(); }
        public tk2dSprite Visual(int slot, int index)
        { DoctorRemoteShow show = doctorRemoteShows.Find(value => value.Frame.Slot == slot); return show != null && show.Sprites != null ? show.Sprites[index] : null; }
        public string Phase(int slot) { return doctorRemoteShows.Find(value => value.Frame.Slot == slot).Frame.Phase.ToString(); }
        public void InterruptSource()
        {
            foreach (Coroutine routine in Fixture.routines)
                if (!routine.done) { ((IDisposable)routine.body).Dispose(); routine.done = true; }
        }
        public int RemoteCount { get { return doctorRemoteShows.Count; } }
    }
}
public static partial class Fixture
{
    public static List<GameObject> objects = new List<GameObject>();
    public static List<Coroutine> routines = new List<Coroutine>();
    public static RoomHandler room;
    public static int checks, failures, errors, heals, colliderCalls, rejected, idlePlays;
    public static bool beginConversationImmediately = true;
    public static List<string> audio = new List<string>();
    private static byte[] completedPacket;
    private static void Check(bool condition, string name) { checks++; if (!condition) { failures++; Console.WriteLine("FAIL " + name); } }
    private static tk2dSprite Sprite(string name, int id)
    { return tk2dBaseSprite.AddComponent<tk2dSprite>(new GameObject(name), new tk2dSpriteCollectionData(), id); }
    private static EtgMultiplayer.EtgMultiplayerPlugin Reset(bool client, byte slot, out SmashTentController tent)
    {
        objects.Clear(); routines.Clear(); SpriteOutlineManager.outlines.Clear(); Time.unscaledTime = 0;
        room = new RoomHandler(); heals = colliderCalls = rejected = idlePlays = 0; audio.Clear(); beginConversationImmediately = true;
        GameManager.Instance = new GameManager { Dungeon = new GameObject("dungeon").AddComponent<Dungeon>() };
        PlayerController player = Sprite("player", 1).gameObject.AddComponent<PlayerController>(); player.CurrentRoom = room;
        GameManager.Instance.PrimaryPlayer = player;
        ResourceCache.fairy = Sprite("fairy", 7).gameObject;
        tent = new GameObject("tent").AddComponent<SmashTentController>();
        tent.DrGreet = Sprite("NPC_Doctor_Greet", 2).gameObject.AddComponent<TalkDoerLite>();
        tent.DrSmash = Sprite("NPC_Doctor_Smash", 3).gameObject.AddComponent<TalkDoerLite>();
        tent.DrGreet.gameObject.AddComponent<tk2dSpriteAnimator>(); tent.DrSmash.gameObject.AddComponent<tk2dSpriteAnimator>();
        tk2dSpriteAnimation library = new tk2dSpriteAnimation { clips = new[] {
            new tk2dSpriteAnimationClip { name = "drgreet_idle_right" }, new tk2dSpriteAnimationClip { name = "drsmash_idle_left" } } };
        tent.DrGreet.spriteAnimator.Library = tent.DrSmash.spriteAnimator.Library = library;
        tent.DrGreet.aiAnimator.IdleAnimation.name = "drgreet_idle_right";
        tent.DrSmash.aiAnimator.IdleAnimation.name = "drsmash_idle_left";
        tent.TableBottleSprite = Sprite("bottle", 4); tent.BottleSmashVFX = Sprite("smash", 6).gameObject;
        tent.BottleSmashVFX.AddComponent<tk2dSpriteAnimator>().DefaultClip = new tk2dSpriteAnimationClip {
            frames = new[] { new tk2dSpriteAnimationFrame { eventAudio = "Play_NPC_faerie_heal_01" } } };
        tent.PlayerStandPoint = new GameObject("stand").transform; tent.PlayerStandPoint.position = new Vector3(4, 5, 0);
        EtgMultiplayer.EtgMultiplayerPlugin plugin = new EtgMultiplayer.EtgMultiplayerPlugin { IsClient = client, mySlot = slot };
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = plugin; return plugin;
    }
    private static void Step()
    { foreach (Coroutine routine in routines.ToArray()) routine.Advance(); Time.unscaledTime += 0.1f; }
    private static byte[] NativeShow()
    {
        SmashTentController tent;
        EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(true, 1, out tent);
        tent.DrGreet.TalkingPlayer = GameManager.Instance.PrimaryPlayer;
        tent.DoSmash(); Step(); Step();
        Check(tent.IsProcessing && GameManager.Instance.PrimaryPlayer.locks.Contains("smash test"), "native smash still owns only patient's input");
        Check(tent.DrGreet.aiAnimator.current == "drgreet_diagnose" && tent.DrSmash.aiAnimator.current == "drsmash_smash", "native coroutine reaches both doctor animations");
        tent.DrSmash.spriteAnimator.Fire("grabbottle");
        Check(!tent.TableBottleSprite.gameObject.activeInHierarchy, "native grabbottle hides own bottle");
        tent.DrSmash.spriteAnimator.Fire("smash");
        Check(heals == 1, "native smash event applies its first personal heal once");
        Check(plugin.packets.Count > 0, "native show emits doctor frame");
        if (plugin.packets.Count == 0) return null;
        EtgMultiplayer.NpcDoctorFrame spawn = EtgMultiplayer.NpcDoctorWire.Read(plugin.packets.Last());
        Check((spawn.Visuals[3].Flags & 1) != 0 && (spawn.Visuals[4].Flags & 1) == 0,
            "bottle spawn publishes actual first sprite before native fairy call");
        tent.DrGreet.sprite.spriteId = 11; tent.DrSmash.sprite.spriteId = 12;
        Time.unscaledTime += 0.06f;
        plugin.Tick();
        byte[] packet = plugin.packets.Last();
        EtgMultiplayer.NpcDoctorFrame frame = EtgMultiplayer.NpcDoctorWire.Read(packet);
        Check(frame.Slot == 1 && frame.Visuals[0].Sprite == 11 && frame.Visuals[1].Sprite == 12,
            "frame captures native doctor sprites");
        Check((frame.Visuals[2].Flags & 1) == 0 && (frame.Visuals[3].Flags & 1) != 0 && (frame.Visuals[4].Flags & 1) != 0,
            "frame captures bottle hide smash and native fairy");
        tent.DrSmash.aiAnimator.current = "done"; Step();
        tent.DrSmash.aiAnimator.current = "done"; Step();
        Check(!tent.IsProcessing && !GameManager.Instance.PrimaryPlayer.locks.Contains("smash test")
            && !tent.DrGreet.fsm.SuppressGlobalTransitions && !tent.DrSmash.fsm.SuppressGlobalTransitions,
            "native completion releases own input and FSM without remote action");
        for (int index = 0; index < 50; index++) Step();
        plugin.Tick();
        completedPacket = plugin.packets.Last();
        EtgMultiplayer.NpcDoctorFrame complete = EtgMultiplayer.NpcDoctorWire.Read(completedPacket);
        Check(complete.Phase == EtgMultiplayer.NpcDoctorPhase.Complete, "native fairy retirement completes presentation");
        Check(Math.Abs(complete.Visuals[1].X - 1.375f) < 0.001f && (complete.Visuals[2].Flags & 1) == 0
            && (complete.Visuals[3].Flags & 1) != 0 && (complete.Visuals[4].Flags & 1) == 0
            && complete.GreetIdle == 1 && complete.SmashIdle == 2,
            "native terminal carries displacement bottle absence fragments and idle clips");
        int sent = plugin.packets.Count; Time.unscaledTime += 5; plugin.Tick();
        Check(plugin.packets.Count == sent, "complete source stops streaming without discarding final state");
        plugin.Replay(2);
        Check(EtgMultiplayer.NpcDoctorWire.Read(plugin.packets.Last()).Replay
            && EtgMultiplayer.NpcDoctorWire.Read(plugin.packets.Last()).Phase == EtgMultiplayer.NpcDoctorPhase.Complete,
            "host replay includes own completed source");
        plugin.Recovered();
        EtgMultiplayer.NpcDoctorFrame resumed = EtgMultiplayer.NpcDoctorWire.Read(plugin.packets.Last());
        Check(resumed.Replay && resumed.Sequence > complete.Sequence && resumed.Slot == 1 && resumed.Phase == EtgMultiplayer.NpcDoctorPhase.Complete,
            "same-process recovery republishes own terminal without an audio replay");
        return packet;
    }
    private static void Receiver(byte[] packet, bool host)
    {
        SmashTentController tent;
        EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(!host, host ? (byte)0 : (byte)2, out tent);
        GameObject patient = new GameObject("remote-patient"); patient.transform.position = new Vector3(20, 30, 0);
        plugin.Remote(1, patient);
        plugin.Receive(packet, host ? 1 : -1); colliderCalls = 0; plugin.Tick();
        tk2dSprite greet = plugin.Visual(1, 0), fairy = plugin.Visual(1, 4);
        Check(greet != null && greet.renderer.enabled && greet.spriteId == 11 && !tent.DrGreet.renderer.enabled,
            "observer displays isolated doctor sprites and masks native image");
        bool nativeUntouched = heals == 0 && !tent.IsProcessing && tent.TableBottleSprite.gameObject.activeInHierarchy
            && !tent.DrGreet.fsm.SuppressGlobalTransitions && GameManager.Instance.PrimaryPlayer.locks.Count == 0;
        Check(nativeUntouched,
            "observer causes no native healing bottle consumption FSM or input changes");
        if (!nativeUntouched || greet == null || fairy == null) return;
        Check(!plugin.Visual(1, 2).renderer.enabled && plugin.Visual(1, 3).renderer.enabled && fairy.renderer.enabled,
            "observer displays bottle hide smash and patient fairy");
        Check(audio.Count == 1 && audio[0] == "Play_NPC_faerie_heal_01", "live bottle observation posts native named audio once");
        Check(colliderCalls == 0 && !objects.Any(value => value.name == "etgm-doctor-visual"
            && (value.GetComponent<TalkDoerLite>() != null || value.GetComponent<SmashTentController>() != null)),
            "presentation objects have no gameplay actors or colliders");
        Vector3 before = fairy.transform.position; patient.transform.position += new Vector3(2, 0, 3); plugin.Tick();
        Check(Math.Abs(fairy.transform.position.x - before.x - 2) < 0.001f
            && Math.Abs(fairy.transform.position.z - before.z - 3) < 0.001f && !fairy.automaticallyManagesDepth,
            "fairy follows patient translation including captured attachment depth");
        tk2dSprite outline = Sprite("new-outline", 1); SpriteOutlineManager.outlines.Add(outline);
        EtgMultiplayer.EtgMultiplayerPlugin.NpcDoctorOutlinesPostfix(tent.DrGreet);
        Check(!outline.renderer.enabled, "new native outline joins temporary mask");
        tent.DrGreet.Interact(GameManager.Instance.PrimaryPlayer);
        Check(tent.DrGreet.renderer.enabled && outline.renderer.enabled && !greet.renderer.enabled,
            "local interact restores native renderers before its service");
        plugin.Tick();
        Check(!greet.renderer.enabled && fairy.renderer.enabled && tent.DrGreet.IsTalking,
            "local service takes doctor display priority while remote fairy continues");
        tent.DrGreet.IsTalking = false;
        plugin.Tick();
        Check(!greet.renderer.enabled, "native talking association retains priority before FSM state advances");
        tent.DrGreet.TalkingPlayer = null; plugin.Tick();
        Check(greet.renderer.enabled && !tent.DrGreet.renderer.enabled, "observer resumes existing presentation after local conversation");
        byte[] duplicate = (byte[])packet.Clone(); plugin.Receive(duplicate, host ? 1 : -1);
        Check(plugin.RemoteCount == 1 && (!host || plugin.packets.Count == 1), "duplicate frame neither respawns nor rerelays");
        Check(audio.Count == 1, "duplicate snapshot and local return never replay bottle audio");
        EtgMultiplayer.NpcDoctorFrame next = EtgMultiplayer.NpcDoctorWire.Read(packet); next.Slot = 3; next.Sequence = 1;
        plugin.Remote(3, new GameObject("other-patient")); plugin.Receive(EtgMultiplayer.NpcDoctorWire.Write(next, 255), host ? 3 : -1); plugin.Tick();
        Check(greet.renderer.enabled && !plugin.Visual(3, 0).renderer.enabled && plugin.Visual(3, 4).renderer.enabled,
            "overlapping remote services retain selected doctors and both patient effects");
        plugin.Receive(completedPacket, host ? 1 : -1); plugin.Tick();
        Check(!plugin.Visual(1, 0).renderer.enabled && plugin.Visual(3, 0).renderer.enabled,
            "finished remote presentation releases display to remaining service");
        plugin.Remove(3);
        plugin.Tick();
        Check(plugin.Phase(3) == "Interrupted" && !plugin.Visual(3, 4).renderer.enabled,
            "departure retires patient fairy without claiming native completion");
        Check(plugin.Visual(1, 0).renderer.enabled && !plugin.Visual(1, 2).renderer.enabled
            && plugin.Visual(1, 3).renderer.enabled && Math.Abs(plugin.Visual(1, 1).transform.position.x - 1.375f) < 0.001f
            && tent.TableBottleSprite.gameObject.activeInHierarchy && Math.Abs(tent.DrSmash.transform.position.x) < 0.001f && idlePlays >= 2,
            "completed remote display retains fragments and moved idle without consuming native service");
        GameManager.Instance.PrimaryPlayer.CurrentRoom = new RoomHandler(); plugin.Tick();
        Check(tent.DrGreet.renderer.enabled && !greet.renderer.enabled, "room exit releases mask and hides display");
        GameManager.Instance.PrimaryPlayer.CurrentRoom = room; plugin.Tick();
        Check(greet.renderer.enabled && audio.Count == 1, "room return restores terminal without replaying audio");
        int audioBefore = audio.Count;
        plugin.Replay(2);
        Check(plugin.packets.Skip(plugin.packets.Count - 2).All(value => EtgMultiplayer.NpcDoctorWire.Read(value).Replay),
            "peer ready replay carries latest terminal frames with replay flag");
        tent.DrGreet.Interact(GameManager.Instance.PrimaryPlayer);
        tent.DoSmash(); Step(); Step(); tent.DrSmash.spriteAnimator.Fire("grabbottle"); tent.DrSmash.spriteAnimator.Fire("smash");
        Check(heals == 1 && !tent.TableBottleSprite.gameObject.activeInHierarchy,
            "observer can subsequently execute its own native personal service");
        tent.DrSmash.aiAnimator.current = "done"; Step(); tent.DrSmash.aiAnimator.current = "done"; Step();
        for (int index = 0; index < 50; index++) Step();
        tent.DrGreet.IsTalking = false; tent.DrGreet.TalkingPlayer = null;
        plugin.Tick();
        Check(tent.DrGreet.renderer.enabled && !greet.renderer.enabled && Math.Abs(tent.DrSmash.transform.position.x - 1.375f) < 0.001f,
            "own native terminal keeps display priority after both service and conversation end");
        Check(audio.Count == audioBefore, "own native use does not replay remote bottle audio");
        plugin.Clear(); Check(plugin.RemoteCount == 0 && tent.DrGreet.renderer.enabled, "floor cleanup restores native renderers");
        byte[] invalid = (byte[])packet.Clone(); invalid[6] = 3; plugin.Receive(invalid, host ? 1 : -1);
        Check(rejected == 1 && plugin.RemoteCount == 0, "wire boundary rejects invalid flags");
    }

    private static void LateAndInterrupted(byte[] packet)
    {
        SmashTentController tent;
        EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(true, 2, out tent);
        GameObject patient = new GameObject("late-patient"); plugin.Remote(1, patient);
        plugin.floorReady = false; objects.Remove(tent.gameObject);
        plugin.Receive(packet); plugin.Tick();
        Check(plugin.RemoteCount == 1 && plugin.Visual(1, 0) == null, "late loading stores packet without caching absent tent");
        objects.Add(tent.gameObject); plugin.floorReady = true; plugin.Tick();
        Check(plugin.Visual(1, 0) != null && plugin.Visual(1, 0).renderer.enabled && audio.Count == 0,
            "native floor readiness binds subsequently instantiated tent without old sound");
        if (plugin.Visual(1, 0) == null) return;
        Time.unscaledTime += 30; plugin.Tick();
        Check(plugin.Phase(1) == "Active", "silence never implies normal completion");
        plugin.Remove(1); plugin.Tick();
        Check(plugin.Phase(1) == "Interrupted" && plugin.Visual(1, 3).renderer.enabled && !plugin.Visual(1, 4).renderer.enabled,
            "interruption preserves already observed bottle effect without replaying treatment");
        plugin.Clear();
        EtgMultiplayer.NpcDoctorFrame complete = EtgMultiplayer.NpcDoctorWire.Read(completedPacket);
        plugin.Receive(EtgMultiplayer.NpcDoctorWire.Write(complete, 255, true)); plugin.Tick();
        Check(plugin.Visual(1, 3) != null && plugin.Visual(1, 3).renderer.enabled && audio.Count == 0,
            "late terminal alone installs fragments without replaying smash audio");
        plugin.Clear();
        EtgMultiplayer.NpcDoctorFrame live = EtgMultiplayer.NpcDoctorWire.Read(packet);
        plugin.Receive(EtgMultiplayer.NpcDoctorWire.Write(live, 255, true)); plugin.Tick();
        Check(audio.Count == 0 && plugin.Phase(1) == "Active", "active baseline suppresses historical bottle sound");
        beginConversationImmediately = false;
        tent.DrGreet.Interact(GameManager.Instance.PrimaryPlayer); plugin.Tick();
        Check(tent.DrGreet.renderer.enabled && !plugin.Visual(1, 0).renderer.enabled,
            "accepted interact association prevents next-frame remask before conversation flag");
        tent.DrGreet.TalkingPlayer = null; tent.DrGreet.IsInteractable = false;
        tent.DrGreet.Interact(GameManager.Instance.PrimaryPlayer); plugin.Tick();
        Check(plugin.Visual(1, 0).renderer.enabled, "refused interact does not acquire persistent local display");
        plugin.Clear();
        live.GreetIdle = 2; plugin.Receive(EtgMultiplayer.NpcDoctorWire.Write(live, 255)); plugin.Tick();
        Check(plugin.RemoteCount == 0 && tent.DrGreet.renderer.enabled, "asset boundary rejects non-greet idle clip");
        live.GreetIdle = 1; live.Visuals[0].Sprite = 80;
        plugin.Receive(EtgMultiplayer.NpcDoctorWire.Write(live, 255)); plugin.Tick();
        Check(plugin.RemoteCount == 0, "asset boundary rejects sprite outside actual collection");
        byte[] invalid = (byte[])packet.Clone(); Array.Copy(BitConverter.GetBytes(float.NaN), 0, invalid, 12, 4);
        plugin.Receive(invalid); Check(rejected == 1, "wire boundary rejects nonfinite tent position");
    }

    private static void SourceInterruption()
    {
        SmashTentController tent;
        EtgMultiplayer.EtgMultiplayerPlugin plugin = Reset(false, 0, out tent);
        tent.DrGreet.TalkingPlayer = GameManager.Instance.PrimaryPlayer;
        tent.DoSmash(); Step(); Step(); tent.DrSmash.spriteAnimator.Fire("grabbottle"); tent.DrSmash.spriteAnimator.Fire("smash");
        int healsBefore = heals;
        plugin.InterruptSource(); Time.unscaledTime += 0.1f; plugin.Tick();
        EtgMultiplayer.NpcDoctorFrame last = EtgMultiplayer.NpcDoctorWire.Read(plugin.packets.Last());
        Check(last.Phase == EtgMultiplayer.NpcDoctorPhase.Interrupted && (last.Visuals[2].Flags & 1) == 0
            && (last.Visuals[3].Flags & 1) != 0 && (last.Visuals[4].Flags & 1) == 0,
            "disposed native routine publishes observed side effects as interruption");
        Check(heals == healsBefore && tent.IsProcessing && GameManager.Instance.PrimaryPlayer.locks.Contains("smash test"),
            "presentation interruption neither replays healing nor invents native input cleanup");
    }
    public static int Main(string[] arguments)
    {
        try
        {
            SmashTentController unused;
            Reset(false, 0, out unused).Install();
            if (arguments.Length == 1 && arguments[0] == "reconnect") ReconnectPresentation();
            else if (arguments.Length == 1 && arguments[0] == "economy") DoctorEconomyCases();
            else
            {
                byte[] packet = NativeShow();
                if (packet != null)
                {
                    Receiver(packet, true); Receiver(packet, false);
                    if (failures == 0) { LateAndInterrupted(packet); SourceInterruption(); }
                }
            }
        }
        catch (Exception error) { errors++; Console.WriteLine("ERROR " + error); }
        Console.WriteLine("NPC-DOCTOR checks=" + checks + " failures=" + failures + " errors=" + errors);
        return failures == 0 && errors == 0 ? 0 : 1;
    }
}
