using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.Destroyed; }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.Destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.Destroyed;
            return leftNull || rightNull ? leftNull && rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static T Instantiate<T>(T prefab, Vector3 position, Quaternion rotation, Transform parent) where T : Object
        { FixtureGameplay.InstantiateCalls++; throw new InvalidOperationException("Unexpected native synergy instantiate."); }
        public static void Destroy(Object value)
        {
            if (!value) return;
            GameObject root = value as GameObject;
            if (root != null)
            {
                foreach (Component component in root.Components.ToArray())
                {
                    MethodInfo method = component.GetType().GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (method != null) method.Invoke(component, null);
                    component.Destroyed = true;
                }
                root.SetActive(false);
            }
            value.Destroyed = true;
        }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class MonoBehaviour : Component
    {
        public bool enabled = true;
        public Coroutine StartCoroutine(IEnumerator routine) { return new Coroutine(); }
    }
    public class Coroutine { }
    public class GameObject : Object
    {
        public readonly List<Component> Components = new List<Component>();
        public readonly Transform transform;
        public bool activeSelf = true;
        public bool activeInHierarchy { get { return activeSelf && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }
        public GameObject(string name) { transform = AddComponent<Transform>(); }
        public void SetActive(bool value) { activeSelf = value; }
        public T AddComponent<T>() where T : Component, new()
        { T component = new T { gameObject = this }; Components.Add(component); return component; }
        public T GetComponent<T>() where T : class { return Components.OfType<T>().FirstOrDefault(); }
    }
    public class Transform : Component
    {
        public Transform parent;
        public Vector3 position;
        public Quaternion rotation;
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
        public Vector2 normalized
        {
            get
            {
                float length = magnitude;
                return length > 0.000001f ? new Vector2(x / length, y / length) : zero;
            }
        }
        public static float Distance(Vector2 left, Vector2 right) { return (left - right).magnitude; }
        public static float SqrMagnitude(Vector2 value) { return value.x * value.x + value.y * value.y; }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator *(Vector2 value, float scalar) { return new Vector2(value.x * scalar, value.y * scalar); }
        public static Vector2 operator *(float scalar, Vector2 value) { return value * scalar; }
        public static Vector2 operator /(Vector2 value, float scalar) { return new Vector2(value.x / scalar, value.y / scalar); }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return new Vector3(); } }
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
    }
    public struct Vector4
    {
        public float x, y, z, w;
        public Vector4(float horizontal, float vertical, float depth, float scalar) { x = horizontal; y = vertical; z = depth; w = scalar; }
    }
    public struct Quaternion
    {
        public float x, y, z, w;
        public static Quaternion Euler(float horizontal, float vertical, float depth) { return new Quaternion(); }
    }
    public class Shader : Object { public string Name; }
    public class Material : Object
    {
        private readonly Dictionary<string, float> scalars = new Dictionary<string, float>();
        private readonly Dictionary<string, Vector4> vectors = new Dictionary<string, Vector4>();
        public readonly Shader shader;
        public int CenterWrites;
        public Material(Shader value) { shader = value; }
        public void SetFloat(string name, float value) { scalars[name] = value; }
        public float GetFloat(string name) { float value; return scalars.TryGetValue(name, out value) ? value : 0f; }
        public void SetVector(string name, Vector4 value) { vectors[name] = value; if (name == "_WaveCenter") CenterWrites++; }
        public Vector4 GetVector(string name) { Vector4 value; return vectors.TryGetValue(name, out value) ? value : new Vector4(); }
    }
    public class MeshRenderer : Component { public Material material; }
    public class WaitForSeconds { public WaitForSeconds(float seconds) { } }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Clamp01(float value) { return Math.Max(0f, Math.Min(1f, value)); }
        public static float Clamp(float value, float minimum, float maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static float Lerp(float start, float end, float amount) { return start + (end - start) * Clamp01(amount); }
        public static float Sqrt(float value) { return (float)Math.Sqrt(value); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static float Sign(float value) { return Math.Sign(value); }
    }
    public static class Debug { public static void LogError(string message) { throw new InvalidOperationException(message); } }
    public class Camera
    {
        public float X, Y, ScaleX = 0.025f, ScaleY = 0.05f;
        public int Samples;
        public Vector3 WorldToViewportPoint(Vector3 point)
        { Samples++; return new Vector3(0.5f + (point.x - X) * ScaleX, 0.5f + (point.y - Y) * ScaleY, point.z); }
    }
}

public static class FixtureVectorExtensions
{
    public static Vector3 ToVector3ZUp(this Vector2 value) { return new Vector3(value.x, value.y, value.y); }
}
public static class BraveTime { public static float DeltaTime = 0.01f; }
public enum CustomSynergyType { OUTER_LIMITS = 1 }
public static class ShaderCache { public static Shader Acquire(string name) { return new Shader { Name = name }; } }
public class MainCameraController { public readonly Camera Camera = new Camera(); }
public class BraveBehaviour : MonoBehaviour
{
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    public Projectile projectile { get { return GetComponent<Projectile>(); } }
    public AIActor aiActor { get { return GetComponent<AIActor>(); } }
    public HealthHaver healthHaver { get { return GetComponent<HealthHaver>(); } }
    public tk2dSprite sprite { get { return GetComponent<tk2dSprite>(); } }
    public tk2dSpriteAnimator spriteAnimator { get { return GetComponent<tk2dSpriteAnimator>(); } }
}
public class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
    public PlayerController BestActivePlayer { get { return PrimaryPlayer; } }
    public bool IsLoadingLevel;
    public readonly MainCameraController MainCameraController = new MainCameraController();
}
public class PlayerController : BraveBehaviour
{
    public bool VitalsReady, OuterLimits;
    public bool HasActiveBonusSynergy(CustomSynergyType synergy) { return OuterLimits && synergy == CustomSynergyType.OUTER_LIMITS; }
}
public class Pixelator : UnityEngine.Object
{
    public static Pixelator Instance;
    public readonly HashSet<Material> Passes = new HashSet<Material>();
    public int Registers, Deregisters, Renders;
    public void RegisterAdditionalRenderPass(Material value) { Registers++; Passes.Add(value); }
    public void DeregisterAdditionalRenderPass(Material value) { Deregisters++; Passes.Remove(value); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void OnRenderImage() { Renders++; }
    public void Render() { typeof(Pixelator).GetMethod("OnRenderImage", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(this, null); }
}
public static class FixtureGameplay
{
    public static int Doers, Projectiles, CoreCalls, DieCalls, DestroyCalls, InstantiateCalls;
    public static int BulletScriptRemovals, DamageCalls, NovaSpawns, Sounds;
    public static Vector2 LastNovaPosition;
    public static readonly List<int> DamageSlots = new List<int> { -1 };
    public static string Snapshot()
    { return Doers + ":" + Projectiles + ":" + CoreCalls + ":" + DieCalls + ":" + DestroyCalls + ":" + InstantiateCalls; }
}
public class Projectile : BraveBehaviour
{
    public UnityEngine.Object Owner;
    public bool collidesWithPlayer, IsBulletScript, shouldRotate;
    public Vector2 Direction;
    public float Speed;
    public Projectile() { FixtureGameplay.Projectiles++; }
    public void RemoveBulletScriptControl() { FixtureGameplay.BulletScriptRemovals++; IsBulletScript = false; }
    public void DieInAir() { FixtureGameplay.DieCalls++; UnityEngine.Object.Destroy(gameObject); }
}
public class tk2dSprite : Component { public Vector2 WorldCenter; }
public class tk2dSpriteAnimationClip { public float BaseClipLength = 0.5f; }
public class tk2dSpriteAnimator : Component
{
    public int FadeCalls;
    public tk2dSpriteAnimationClip GetClipByName(string name) { return new tk2dSpriteAnimationClip(); }
    public void PlayAndDestroyObject(string name) { FadeCalls++; }
}
public class SpawnObjectItem : BraveBehaviour
{
    public PlayerController SpawningPlayer;
    protected virtual void OnDestroy() { FixtureGameplay.DestroyCalls++; }
}
public class SpeculativeRigidbody : BraveBehaviour
{
    public Vector2 UnitCenter { get; set; }
    public Vector2 UnitBottomLeft;
    public Vector2 UnitDimensions = new Vector2(1f, 1f);
    public Vector2 Velocity;
}
public class HealthHaver : Component
{
    public bool IsBoss;
    public float DamageTaken;
    public int Calls;
    public Action DuringDamage;
    public void ApplyDamage(float amount, Vector2 direction, string source, CoreDamageTypes types = CoreDamageTypes.None,
        DamageCategory category = DamageCategory.Normal, bool ignoreFrames = false, PixelCollider collider = null, bool ignoreCaps = false)
    { DamageTaken += amount; Calls++; FixtureGameplay.DamageCalls++; FixtureGameplay.DamageSlots.Add(EtgMultiplayer.EtgMultiplayerPlugin.Instance == null
        ? -1 : EtgMultiplayer.EtgMultiplayerPlugin.Instance.ApplyingEffectAttributionSlot); if (DuringDamage != null) DuringDamage(); }
}
public class AIActor : BraveBehaviour
{
    public bool HasBeenEngaged;
    public bool IsNormalEnemy = true, IsGone;
    public Vector2 CenterPosition;
    public void PlayEffectOnActor(GameObject effect, Vector3 offset, bool attached, bool alreadyMiddleCenter) { }
}
public class DebrisObject : BraveBehaviour
{
    public bool IsPickupObject, HasBeenTriggered;
    public Vector2 AppliedVelocity;
    public void ApplyVelocity(Vector2 velocity) { AppliedVelocity += velocity; }
    public void Trigger(Vector2 velocity, float height) { HasBeenTriggered = true; AppliedVelocity += velocity; }
}
public enum DamageCategory { Normal, DamageOverTime }
public enum CoreDamageTypes { None }
public class PixelCollider : Component { }
public class BecomeOrbitProjectileModifier : Component { }
public static class BraveMathCollege
{
    public static float DistToRectangle(Vector2 point, Vector2 lowerLeft, Vector2 dimensions)
    {
        float dx = Math.Max(Math.Max(lowerLeft.x - point.x, 0f), point.x - (lowerLeft.x + dimensions.x));
        float dy = Math.Max(Math.Max(lowerLeft.y - point.y, 0f), point.y - (lowerLeft.y + dimensions.y));
        return (float)Math.Sqrt(dx * dx + dy * dy);
    }
    public static float Atan2Degrees(Vector2 value) { return (float)(Math.Atan2(value.y, value.x) * 180.0 / Math.PI); }
}
public static class PhysicsEngine { public static PhysicsEngineState Instance = new PhysicsEngineState(); }
public sealed class PhysicsEngineState { public readonly List<SpeculativeRigidbody> AllRigidbodies = new List<SpeculativeRigidbody>(); }
public static class StaticReferenceManager { public static List<DebrisObject> AllDebris = new List<DebrisObject>(); }
public static class SpawnManager
{
    public static GameObject SpawnVFX(GameObject prefab)
    { FixtureGameplay.NovaSpawns++; GameObject root = new GameObject("fixture-vfx"); root.AddComponent<tk2dBaseSprite>(); return root; }
}
public class tk2dBaseSprite : Component
{
    public enum Anchor { MiddleCenter }
    public void PlaceAtPositionByAnchor(Vector2 position, Anchor anchor)
    { FixtureGameplay.LastNovaPosition = position; transform.position = new Vector3(position.x, position.y, 0f); }
}
public static class AkSoundEngine { public static void PostEvent(string name, GameObject source) { FixtureGameplay.Sounds++; } }
public static class FixtureUnityExtensions { public static Vector2 XY(this Vector3 value) { return new Vector2(value.x, value.y); } }
namespace Dungeonator
{
    public class RoomHandler
    {
        public static RoomHandler Current;
        public readonly List<AIActor> Actors = new List<AIActor>();
        public void ApplyActionToNearbyEnemies(Vector2 point, float radius, Action<AIActor, float> action)
        { foreach (AIActor actor in Actors) { float distance = (actor.CenterPosition - point).magnitude; if (distance < radius) action(actor, distance); } }
    }
    public static class FixtureRoomExtensions
    {
        public static RoomHandler GetAbsoluteRoom(this Vector3 position) { return RoomHandler.Current; }
    }
}
public partial class BlackHoleDoer
{
    public BlackHoleDoer() { FixtureGameplay.Doers++; }
    internal Material NativeMaterial { get { return m_distortMaterial; } }
    internal int NativePhase { get { return m_currentPhase; } }
    internal bool NativePhaseInitiated { get { return m_currentPhaseInitiated; } }
    internal float NativeRadiusSquared { get { return m_radiusSquared; } }
    internal void BeginNativeFade() { m_currentPhase = 2; m_currentPhaseInitiated = false; }
    internal void NativeStart() { typeof(BlackHoleDoer).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(this, null); }
    internal void NativeLateUpdate() { typeof(BlackHoleDoer).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(this, null); }
    internal bool NativeAdjustBody(SpeculativeRigidbody body) { return (bool)typeof(BlackHoleDoer).GetMethod("AdjustRigidbodyVelocity", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(this, new object[] { body }); }
    internal bool NativeAdjustDebris(DebrisObject debris) { return (bool)typeof(BlackHoleDoer).GetMethod("AdjustDebrisVelocity", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(this, new object[] { debris }); }
}
internal sealed class BlackHoleResource
{
    internal int Id;
    internal float Strength, TimePulse, RadiusFactor, IntroDuration, CoreDuration, OutroDuration;
    internal int IntroStyle, OutroStyle;
    internal float Radius, DamageRadius, Gravity, ActorGravity, EnemyDps;
    internal bool DestroysBullets, AffectsBullets, AffectsDebris, DestroysDebris, AffectsEnemies;
    internal BlackHoleDoer Create(PlayerController owner, Vector2 center)
    {
        GameObject root = new GameObject("actual-resource-input-" + Id);
        root.AddComponent<tk2dSprite>().WorldCenter = center;
        root.AddComponent<tk2dSpriteAnimator>();
        root.AddComponent<SpeculativeRigidbody>().UnitCenter = new Vector2(center.x + 2f, center.y + 1f);
        root.transform.position = new Vector3(center.x + 2f, center.y + 1f, 0f);
        if (Id == 169) root.AddComponent<Projectile>().Owner = owner;
        BlackHoleDoer source = root.AddComponent<BlackHoleDoer>();
        source.SpawningPlayer = owner;
        source.distortStrength = Strength; source.distortTimeScale = TimePulse; source.distortRadiusFactor = RadiusFactor;
        source.introDuration = IntroDuration; source.coreDuration = CoreDuration; source.outroDuration = OutroDuration;
        source.introStyle = (BlackHoleDoer.BlackHoleIntroStyle)IntroStyle;
        source.outroStyle = (BlackHoleDoer.BlackHoleOutroStyle)OutroStyle;
        source.radius = Radius; source.damageRadius = DamageRadius; source.gravitationalForce = Gravity;
        source.gravitationalForceActors = ActorGravity; source.damageToEnemiesPerSecond = EnemyDps;
        source.destroysBullets = DestroysBullets; source.affectsBullets = AffectsBullets;
        source.affectsDebris = AffectsDebris; source.destroysDebris = DestroysDebris; source.affectsEnemies = AffectsEnemies;
        source.NativeStart();
        return source;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const byte ProtocolRevision = 255;
        private const int MaxPeers = 3;
        private const float ProjectileSnapshotInterval = 0.05f;
        private bool sessionStarted = true, ClientRecoveryBlocked, IsClient;
        private byte mySlot;
        private int manualPeer = 99, hostFloorCounter = 1, myFloor = 1;
        private uint currentEnvelopeBinding = 71;
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly List<SentPacket> sent = new List<SentPacket>();
        private readonly Pixelator pixels = new Pixelator();
        private readonly GameManager game = new GameManager();
        private int wraps, vitalsCalls;
        private const float GameplayHeartbeatInterval = 1f;
        private int applyingEffectAttributionSlot = -1;
        private readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        private readonly List<AIActor> playerProjectileTargets = new List<AIActor>();
        private readonly PhysicsEngineState physics = new PhysicsEngineState();
        private readonly List<DebrisObject> debris = new List<DebrisObject>();
        private readonly RoomHandler room = new RoomHandler();
        private readonly List<float> forwardedDamage = new List<float>();
        private readonly List<int> forwardedFlags = new List<int>();
        private ushort wrappedFloor;
        private uint wrappedBinding;
        private sealed class Peer { internal byte assignedSlot; internal uint originBinding; internal int floor = 1, handle; }
        private sealed class SentPacket { internal byte[] Bytes; internal int Recipient; internal bool Broadcast; }
        private void SendWorldPacket(byte[] packet, int handle) { sent.Add(new SentPacket { Bytes = packet, Recipient = handle }); }
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(new SentPacket { Bytes = packet, Broadcast = true }); }
        private void SendTo(byte[] packet, int handle) { sent.Add(new SentPacket { Bytes = packet, Recipient = handle }); }
        private byte[] WrapPoseForOrigin(byte[] packet, ushort floor, uint binding)
        { wraps++; wrappedFloor = floor; wrappedBinding = binding; return packet; }
        private Peer PlayerShotPeer(int slot) { return peers.Values.FirstOrDefault(peer => peer.assignedSlot == slot); }
        private static ulong PlayerShotKey(int slot, uint instance) { return ((ulong)(uint)slot << 32) | instance; }
        internal int ApplyingEffectAttributionSlot { get { return applyingEffectAttributionSlot; } }
        private uint LocalOriginBinding() { return (uint)(70 + mySlot); }
        private bool BeforeEnemyDamage(HealthHaver health, float damage, Vector2 direction, string sourceName,
            CoreDamageTypes types, DamageCategory category, bool ignoreFrames, PixelCollider collider, bool ignoreCaps,
            int hitKind, ref object observation)
        { forwardedDamage.Add(damage); forwardedFlags.Add(hitKind); return false; }
        private IEnumerable<AIActor> PlayerReplicaRoomTargets(Dungeonator.RoomHandler room, List<AIActor> projectiles)
        { return room.Actors; }
        private bool LocalVitalsReady() { vitalsCalls++; return false; }

        private static int checks, failures;
        private static void Check(bool condition, string name)
        { checks++; if (!condition) { failures++; Console.WriteLine("FAIL " + name); } }
        private static bool Near(float actual, float expected) { return Math.Abs(actual - expected) < 0.00001f; }
        private static float Scalar(Material material, string name) { return material == null ? float.NaN : material.GetFloat(name); }
        private static BlackHoleResource Resource(int id) { return BlackHoleResources.All.Single(resource => resource.Id == id); }
        private static EtgMultiplayerPlugin Node(bool client, byte slot)
        {
            EtgMultiplayerPlugin node = new EtgMultiplayerPlugin { IsClient = client, mySlot = slot };
            node.game.PrimaryPlayer = new GameObject("owner-" + slot).AddComponent<PlayerController>();
            node.game.MainCameraController.Camera.X = 10f; node.game.MainCameraController.Camera.Y = 5f;
            return node;
        }
        private static void Use(EtgMultiplayerPlugin node)
        { Instance = node; GameManager.Instance = node.game; Pixelator.Instance = node.pixels;
            PhysicsEngine.Instance = node.physics; StaticReferenceManager.AllDebris = node.debris; RoomHandler.Current = node.room; }
        private Peer Connect(byte slot, uint binding)
        { Peer peer = new Peer { assignedSlot = slot, originBinding = binding, handle = slot }; peers[slot] = peer; return peer; }
        private bool Boundary(byte[] packet)
        { return BlackHolePresentationWire.Valid(packet, ProtocolRevision) && ReceiveBlackHole(packet); }
        private Material ViewMaterial(byte slot, uint instance)
        { BlackHoleView view; return blackHoleViews.TryGetValue(PlayerShotKey(slot, instance), out view) ? view.Visual.Material : null; }
        private static BlackHolePresentationWire.Frame Frame(byte slot, uint instance, uint sequence, bool ended)
        {
            return new BlackHolePresentationWire.Frame { Slot = slot, Instance = instance, Sequence = sequence, Ended = ended,
                Center = new Vector2(12f, 6f), Strength = -0.4f, TimePulse = 0.517f, RadiusFactor = 0.6f,
                PhysicsCenter = new Vector2(14f, 7f), Radius = 21f, RadiusSquared = 441f,
                Gravity = 600f, ActorGravity = 900f, DamageRadius = 1f, EnemyDps = 35f, DestroysBullets = true };
        }
        private bool Accept(BlackHolePresentationWire.Frame frame)
        { Use(this); return Boundary(BlackHolePresentationWire.Encode(frame, ProtocolRevision)); }
        private static void Sample(EtgMultiplayerPlugin sender, BlackHoleDoer source, float seconds, float delta)
        { Use(sender); Time.unscaledTime = seconds; BraveTime.DeltaTime = delta; source.NativeLateUpdate(); }
        private static byte[] TakeOne(EtgMultiplayerPlugin sender)
        {
            Check(sender.sent.Count == 1, "sample emits exactly one actual packet");
            if (sender.sent.Count != 1) throw new InvalidOperationException("Expected one actual captured packet.");
            byte[] packet = sender.sent[0].Bytes;
            sender.sent.Clear();
            return packet;
        }
        private static void Relay(EtgMultiplayerPlugin sender, EtgMultiplayerPlugin host, EtgMultiplayerPlugin receiver)
        {
            foreach (SentPacket packet in sender.sent.ToArray())
            {
                Use(host);
                Check(BlackHolePresentationWire.Valid(packet.Bytes, ProtocolRevision), "capture bytes pass actual boundary codec");
                host.HandleBlackHoleUplink(packet.Bytes, host.peers[1]);
            }
            sender.sent.Clear();
            foreach (SentPacket packet in host.sent.ToArray())
                if (packet.Recipient == receiver.mySlot)
                { Use(receiver); Check(receiver.Boundary(packet.Bytes), "actual host relay reaches receiver"); }
            host.sent.Clear();
        }
        private static void Case(string name, Action body)
        {
            int beforeChecks = checks, beforeFailures = failures;
            body();
            Console.WriteLine("CASE " + name + " checks=" + (checks - beforeChecks) + " failures=" + (failures - beforeFailures));
        }

        private static void TestCodec()
        {
            BlackHolePresentationWire.Frame frame = Frame(1, 0x12345678, 0x87654321, false);
            byte[] state = BlackHolePresentationWire.Encode(frame, ProtocolRevision);
            Check(state.Length == 68 && state[4] == 0x2E && state[7] == 2, "state is actual 0x2E 68-byte contract");
            Check(BitConverter.ToUInt32(state, 0) == WireProtocol.Magic && state[8] == 0x78 && state[12] == 0x21, "magic and instance/sequence little-endian layout");
            BlackHolePresentationWire.Frame decoded = BlackHolePresentationWire.ReadValidated(state);
            Check(decoded.Slot == frame.Slot && decoded.Instance == frame.Instance && decoded.Sequence == frame.Sequence && !decoded.Ended,
                "state identity roundtrip");
            Check(Near(decoded.Center.x, 12f) && Near(decoded.Center.y, 6f) && Near(decoded.Strength, -0.4f)
                && Near(decoded.TimePulse, 0.517f) && Near(decoded.RadiusFactor, 0.6f), "all five finite state scalars roundtrip including negative strength");
            Check(decoded.PhysicsCenter == frame.PhysicsCenter && decoded.DestroysBullets && !decoded.CoreActive
                && Near(decoded.Radius, 21f) && Near(decoded.RadiusSquared, 441f) && Near(decoded.Gravity, 600f)
                && Near(decoded.ActorGravity, 900f) && Near(decoded.DamageRadius, 1f) && Near(decoded.EnemyDps, 35f), "actual physics fields roundtrip separately from sprite center");
            float[] layout = { 14f, 7f, 21f, 441f, 600f, 900f, 1f, 35f };
            for (int index = 0; index < layout.Length; index++) Check(Near(BitConverter.ToSingle(state, 36 + index * 4), layout[index]), "physics offset " + (36 + index * 4));
            for (byte flags = 0; flags < 8; flags++)
            {
                byte[] flagged = (byte[])state.Clone(); flagged[7] = flags;
                var read = BlackHolePresentationWire.ReadValidated(flagged);
                Check(BlackHolePresentationWire.Valid(flagged, ProtocolRevision) && read.CoreActive == ((flags & 1) != 0)
                    && read.DestroysBullets == ((flags & 2) != 0) && read.OuterLimits == ((flags & 4) != 0), "state flags " + flags);
            }
            frame.Ended = true;
            byte[] end = BlackHolePresentationWire.Encode(frame, ProtocolRevision);
            Check(end.Length == 16 && end[4] == 0x2F && BlackHolePresentationWire.Valid(end, ProtocolRevision), "End is actual 0x2F 16-byte contract");
            decoded = BlackHolePresentationWire.ReadValidated(end);
            Check(decoded.Ended && decoded.Instance == frame.Instance && decoded.Sequence == frame.Sequence, "End identity roundtrip");
            Check(!BlackHolePresentationWire.Valid(null, ProtocolRevision), "boundary rejects null");
            for (int length = 0; length < 68; length++)
                Check(!BlackHolePresentationWire.Valid(state.Take(length).ToArray(), ProtocolRevision), "boundary rejects state truncation " + length);
            Check(!BlackHolePresentationWire.Valid(state.Concat(new byte[1]).ToArray(), ProtocolRevision), "boundary rejects state suffix");
            Check(!BlackHolePresentationWire.Valid(end.Take(15).ToArray(), ProtocolRevision), "boundary rejects End truncation");
            Check(!BlackHolePresentationWire.Valid(end.Concat(new byte[1]).ToArray(), ProtocolRevision), "boundary rejects End suffix");
            foreach (byte[] valid in new[] { state, end })
            {
                foreach (int offset in new[] { 0, 4, 5, 6, 7, 8 })
                {
                    byte[] invalid = (byte[])valid.Clone();
                    if (offset == 8) ProjectileWire.WriteUInt32(invalid, 8, 0);
                    else invalid[offset] = offset == 5 ? (byte)4 : offset == 7 ? (byte)8 : (byte)(invalid[offset] ^ 0x40);
                    Check(!BlackHolePresentationWire.Valid(invalid, ProtocolRevision), "boundary rejects header field " + offset + " message " + valid[4]);
                }
            }
            for (int offset = 16; offset < 68; offset += 4)
                foreach (float invalidValue in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                {
                    byte[] invalid = (byte[])state.Clone(); ProjectileWire.WriteSingle(invalid, offset, invalidValue);
                    Check(!BlackHolePresentationWire.Valid(invalid, ProtocolRevision), "boundary rejects nonfinite scalar " + offset + " " + invalidValue);
                }
            for (int offset = 44; offset < 68; offset += 4)
            {
                byte[] negative = (byte[])state.Clone(); ProjectileWire.WriteSingle(negative, offset, -1f);
                Check(!BlackHolePresentationWire.Valid(negative, ProtocolRevision), "negative physics field rejected " + offset);
            }
            for (byte slot = 0; slot <= 3; slot++)
            {
                frame.Slot = slot;
                Check(BlackHolePresentationWire.Valid(BlackHolePresentationWire.Encode(frame, ProtocolRevision), ProtocolRevision), "boundary accepts legal slot " + slot);
            }
            EtgMultiplayerPlugin receiver = Node(true, 2); receiver.Connect(1, 71); Use(receiver);
            byte[] bad = (byte[])state.Clone(); ProjectileWire.WriteSingle(bad, 24, float.NaN);
            Check(!receiver.Boundary(bad) && receiver.blackHoleViews.Count == 0 && receiver.pixels.Registers == 0, "invalid wire stops at boundary before any view mutation");
            var report = new BlackHolePresentationWire.Frame { PlanetReport = true, Slot = 2, OwnerSlot = 1,
                Instance = 9, Sequence = 7, OwnerBinding = 71, Planets = 3 };
            byte[] reportBytes = BlackHolePresentationWire.Encode(report, ProtocolRevision);
            Check(BlackHolePresentationWire.Valid(reportBytes, ProtocolRevision) && reportBytes.Length == 28
                && reportBytes[7] == 1 && BitConverter.ToUInt32(reportBytes, 20) == 71 && BitConverter.ToUInt32(reportBytes, 24) == 3,
                "planet report is separate 28-byte End subtype with explicit owner identity");
            foreach (int offset in new[] { 7, 16, 17, 18, 19, 20, 24 })
            {
                byte[] invalid = (byte[])reportBytes.Clone();
                if (offset >= 20) ProjectileWire.WriteUInt32(invalid, offset, 0);
                else invalid[offset] = 8;
                Check(!BlackHolePresentationWire.Valid(invalid, ProtocolRevision), "report rejects malformed field " + offset);
            }
            ProjectileWire.WriteUInt32(reportBytes, 24, uint.MaxValue);
            Check(!BlackHolePresentationWire.Valid(reportBytes, ProtocolRevision), "planet count cannot exceed actual native signed counter");
            ProjectileWire.WriteUInt32(reportBytes, 24, int.MaxValue);
            Check(BlackHolePresentationWire.Valid(reportBytes, ProtocolRevision), "maximum native signed planet counter remains representable");
        }

        private static void TestMaterialPipeline(int id)
        {
            Time.unscaledTime = 0f;
            BlackHoleResource resource = Resource(id);
            EtgMultiplayerPlugin sender = Node(true, 1), host = Node(false, 0), receiver = Node(true, 2);
            host.Connect(1, 71); host.Connect(2, 72); host.Connect(3, 73); receiver.Connect(1, 71);
            Use(sender);
            sender.game.MainCameraController.Camera.X = -2f; sender.game.MainCameraController.Camera.Y = -4f;
            BlackHoleDoer source = resource.Create(sender.game.PrimaryPlayer, new Vector2(12f, 6f));
            Material native = source.NativeMaterial;
            Check(sender.pixels.Passes.Contains(native) && Near(native.GetFloat("_Strength"), resource.Strength)
                && Near(native.GetFloat("_TimePulse"), resource.TimePulse) && Near(native.GetFloat("_RadiusFactor"), resource.RadiusFactor), "actual resource enters native Start material " + id);
            Check(!sender.game.PrimaryPlayer.VitalsReady, "owner readiness is false during black hole lifetime " + id);
            Sample(sender, source, 0f, 0.01f);
            Check(sender.blackHoleSources.Count == 1 && sender.sent.Count == 1 && sender.vitalsCalls == 0, "capture outlives LocalVitalsReady without consulting it " + id);
            byte[] packet = sender.sent[0].Bytes;
            BlackHolePresentationWire.Frame captured = BlackHolePresentationWire.ReadValidated(packet);
            Check(captured.Slot == 1 && captured.Instance != 0 && captured.Sequence != 0
                && Near(captured.Center.x, 12f) && Near(captured.Center.y, 6f), "capture publishes slot instance sequence and world center " + id);
            string gameplay = FixtureGameplay.Snapshot();
            Relay(sender, host, receiver);
            Material visual = receiver.ViewMaterial(1, captured.Instance);
            Check(host.wraps == 1 && host.wrappedFloor == 1 && host.wrappedBinding == 71, "host relay preserves source origin and floor " + id);
            Check(host.ViewMaterial(1, captured.Instance) != null && visual != null, "actual host and downstream consumers create passes " + id);
            Check(Near(Scalar(visual, "_Strength"), resource.Strength) && Near(Scalar(visual, "_TimePulse"), resource.TimePulse)
                && Near(Scalar(visual, "_RadiusFactor"), resource.RadiusFactor), "resource material capture packet relay visual " + id);
            Check(visual != null && visual.shader.Name == "Brave/Internal/DistortionRadius" && !ReferenceEquals(native, visual), "receiver owns a separate distortion material " + id);
            Check(FixtureGameplay.Snapshot() == gameplay, "receive/relay never instantiate or execute source gameplay " + id);

            native.SetFloat("_Strength", resource.Strength * 0.6f);
            native.SetFloat("_TimePulse", 0.83f); native.SetFloat("_RadiusFactor", 0.42f);
            Sample(sender, source, 0.06f, 0.01f); Relay(sender, host, receiver);
            Check(Near(Scalar(visual, "_Strength"), resource.Strength * 0.6f)
                && Near(Scalar(visual, "_TimePulse"), 0.83f) && Near(Scalar(visual, "_RadiusFactor"), 0.42f), "all live material scalars override prefab fields " + id);
            source.BeginNativeFade();
            Sample(sender, source, 0.12f, 0.01f); Relay(sender, host, receiver);
            Sample(sender, source, 0.25f, 0.125f); Relay(sender, host, receiver);
            float expected = resource.Strength * 0.45f;
            Check(Near(native.GetFloat("_Strength"), expected) && source.spriteAnimator.FadeCalls == 1, "actual native fade starts from current material " + id);
            Check(Near(Scalar(visual, "_Strength"), expected), "native fade current material reaches receiver " + id);
            Check(receiver.pixels.Registers == 1 && ReferenceEquals(visual, receiver.ViewMaterial(1, captured.Instance)), "same instance updates the existing pass without replay " + id);
            Check(sender.vitalsCalls == 0, "native fade remains independent of local vitals " + id);

            Use(sender); UnityEngine.Object.Destroy(source.gameObject);
            Check(sender.blackHoleSources.Count == 0 && sender.sent.Count == 1 && sender.pixels.Passes.Count == 0, "native OnDestroy sends End and deregisters source " + id);
            Relay(sender, host, receiver);
            Check(receiver.ViewMaterial(1, captured.Instance) == null && receiver.pixels.Passes.Count == 0, "native destruction retires downstream presentation " + id);
            Use(host); host.ClearBlackHolePresentation(); Use(receiver); receiver.ClearBlackHolePresentation();
        }

        private static void TestInstancesAndOwnership()
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin sender = Node(true, 1), receiver = Node(true, 2);
            receiver.Connect(1, 71); receiver.Connect(3, 73);
            Use(sender);
            BlackHoleDoer first = Resource(169).Create(sender.game.PrimaryPlayer, new Vector2(1f, 2f));
            BlackHoleDoer second = Resource(169).Create(sender.game.PrimaryPlayer, new Vector2(3f, 4f));
            BlackHoleDoer item = Resource(155).Create(sender.game.PrimaryPlayer, new Vector2(5f, 6f));
            foreach (BlackHoleDoer source in new[] { first, second, item }) Sample(sender, source, 0f, 0.01f);
            var frames = sender.sent.Select(packet => BlackHolePresentationWire.ReadValidated(packet.Bytes)).ToArray();
            Check(frames.Length == 3 && frames.Select(frame => frame.Instance).Distinct().Count() == 3, "same-resource sources have independent instance identities");
            Check(frames.Select(frame => frame.Sequence).SequenceEqual(frames.Select(frame => frame.Sequence).OrderBy(sequence => sequence)), "source sequence increases across simultaneous instances");
            foreach (SentPacket packet in sender.sent) { Use(receiver); Check(receiver.Boundary(packet.Bytes), "independent instance accepted"); }
            sender.sent.Clear();
            Material[] materials = frames.Select(frame => receiver.ViewMaterial(1, frame.Instance)).ToArray();
            Check(materials.Distinct().Count() == 3 && receiver.pixels.Passes.Count == 3, "one independent material registration per instance");
            first.NativeMaterial.SetFloat("_Strength", -0.11f);
            Sample(sender, first, 0.06f, 0.01f); Use(receiver); Check(receiver.Boundary(TakeOne(sender)), "one-source update accepted");
            Check(Near(Scalar(materials[0], "_Strength"), -0.11f) && Near(Scalar(materials[1], "_Strength"), -1f)
                && Near(Scalar(materials[2], "_Strength"), -0.25f), "one source update cannot alter another source material");
            receiver.currentEnvelopeBinding = 73;
            Check(receiver.Accept(Frame(3, frames[0].Instance, 1, false)) && receiver.pixels.Passes.Count == 4, "same instance number from a different slot stays independent");
            receiver.currentEnvelopeBinding = 999;
            Check(!receiver.Accept(Frame(1, 501, 1, false)) && receiver.blackHoleViews.Count == 4, "foreign origin binding cannot create a view");
            receiver.currentEnvelopeBinding = 71;
            Check(!receiver.Accept(Frame(2, 501, 1, false)), "receiver rejects its own slot");
            Check(!receiver.Accept(Frame(0, 501, 1, false)), "receiver rejects slot without a bound peer");

            Use(sender);
            PlayerController foreign = new GameObject("foreign-owner").AddComponent<PlayerController>();
            BlackHoleDoer foreignGun = Resource(169).Create(foreign, new Vector2());
            foreignGun.SpawningPlayer = sender.game.PrimaryPlayer;
            BlackHoleDoer foreignItem = Resource(155).Create(foreign, new Vector2());
            Sample(sender, foreignGun, 0.12f, 0.01f); Sample(sender, foreignItem, 0.12f, 0.01f);
            Check(sender.sent.Count == 0 && sender.blackHoleSources.Count == 3, "projectile Owner and item SpawningPlayer exclude foreign sources");
            Sample(sender, first, 0.07f, 0.01f);
            Check(sender.sent.Count == 0, "state sampling respects the actual per-source interval");
            foreach (BlackHoleDoer source in new[] { first, second, item, foreignGun, foreignItem })
            { Use(sender); UnityEngine.Object.Destroy(source.gameObject); }
            Use(receiver); receiver.ClearBlackHolePresentation();

            EtgMultiplayerPlugin host = Node(false, 0), client = Node(true, 2);
            client.Connect(0, 71); Time.unscaledTime = 0f; Use(host);
            BlackHoleDoer hostSource = Resource(169).Create(host.game.PrimaryPlayer, new Vector2(12f, 6f));
            Sample(host, hostSource, 0f, 0.01f);
            Check(host.sent.Count == 1 && host.sent[0].Broadcast && host.sent[0].Bytes[5] == 0, "host-owned material broadcasts with slot zero");
            Use(client); Check(client.Boundary(TakeOne(host)) && client.pixels.Passes.Count == 1, "client receives a bound host-origin black hole");
            Use(host); UnityEngine.Object.Destroy(hostSource.gameObject); Use(client); client.ClearBlackHolePresentation();
        }

        private static void TestCamera()
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin sender = Node(true, 1), receiver = Node(true, 2); receiver.Connect(1, 71);
            Use(sender); sender.game.MainCameraController.Camera.X = -2f; sender.game.MainCameraController.Camera.Y = -4f;
            BlackHoleDoer source = Resource(169).Create(sender.game.PrimaryPlayer, new Vector2(12f, 6f));
            Sample(sender, source, 0f, 0.01f);
            byte[] packet = TakeOne(sender); uint instance = BlackHolePresentationWire.ReadValidated(packet).Instance;
            Use(receiver); Check(receiver.Boundary(packet), "camera case receives a real capture packet");
            Material material = receiver.ViewMaterial(1, instance); Vector4 center = material.GetVector("_WaveCenter");
            Check(Near(center.x, 0.55f) && Near(center.y, 0.55f), "receiver UV uses its own camera rather than source UV");
            Check(!Near(center.x, source.NativeMaterial.GetVector("_WaveCenter").x), "foreign camera UV is absent from receiver material");
            int writes = material.CenterWrites; string gameplay = FixtureGameplay.Snapshot();
            receiver.game.MainCameraController.Camera.X = 14f; receiver.game.MainCameraController.Camera.Y = 6f;
            receiver.game.MainCameraController.Camera.ScaleX = 0.04f; receiver.game.MainCameraController.Camera.ScaleY = 0.03f;
            receiver.pixels.Render(); center = material.GetVector("_WaveCenter");
            Check(Near(center.x, 0.42f) && Near(center.y, 0.5f) && material.CenterWrites == writes + 1,
                "local camera UV recomputes every render without packets");
            receiver.game.MainCameraController.Camera.X = 8f; receiver.game.MainCameraController.Camera.Y = 2f;
            receiver.game.MainCameraController.Camera.ScaleX = 0.1f; receiver.game.MainCameraController.Camera.ScaleY = 0.05f;
            receiver.pixels.Render(); center = material.GetVector("_WaveCenter");
            Check(Near(center.x, 0.9f) && Near(center.y, 0.7f) && Near(center.z, 0f) && Near(center.w, 0f), "camera pan and zoom recompute on the following frame");
            Check(receiver.sent.Count == 0 && sender.sent.Count == 0 && FixtureGameplay.Snapshot() == gameplay, "render refresh neither resends state nor replays gameplay");
            Use(sender); UnityEngine.Object.Destroy(source.gameObject); Use(receiver); receiver.ClearBlackHolePresentation();
        }

        private static void TestRelayGates()
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin host = Node(false, 0); Peer owner = host.Connect(1, 71); host.Connect(2, 72); host.Connect(3, 73);
            Use(host);
            byte[] packet = BlackHolePresentationWire.Encode(Frame(1, 1, 1, false), ProtocolRevision);
            host.currentEnvelopeBinding = 999; host.HandleBlackHoleUplink(packet, owner);
            Check(host.sent.Count == 0 && host.blackHoleViews.Count == 0, "uplink rejects mismatched connection origin");
            host.currentEnvelopeBinding = 71;
            byte[] foreignSlot = BlackHolePresentationWire.Encode(Frame(3, 1, 1, false), ProtocolRevision);
            host.HandleBlackHoleUplink(foreignSlot, owner);
            Check(host.sent.Count == 0 && host.blackHoleViews.Count == 0, "uplink rejects a forged source slot");
            host.HandleBlackHoleUplink(packet, owner);
            Check(host.sent.Select(sentPacket => sentPacket.Recipient).OrderBy(slot => slot).SequenceEqual(new[] { 2, 3 }), "host relays once to every other assigned peer excluding source");
            Check(host.sent.All(sentPacket => sentPacket.Bytes.SequenceEqual(packet)) && host.wraps == 1, "relay preserves actual frame bytes and wraps source origin once");
            host.sent.Clear(); host.HandleBlackHoleUplink(packet, owner);
            Check(host.sent.Count == 0 && host.wraps == 1, "duplicate sequence neither replays nor relays again");
            host.HandleBlackHoleUplink(BlackHolePresentationWire.Encode(Frame(1, 1, 2, true), ProtocolRevision), owner);
            Check(host.sent.Count == 2 && host.sent.All(sentPacket => sentPacket.Bytes[4] == 0x2F && sentPacket.Bytes.Length == 16), "End follows the actual relay path to all recipients");
            host.ClearBlackHolePresentation();
        }

        private static void TestEndAndOrdering()
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin receiver = Node(true, 2); receiver.Connect(1, 71);
            Check(receiver.Accept(Frame(1, 7, 10, false)), "initial ordered state accepted");
            Material material = receiver.ViewMaterial(1, 7);
            Check(!receiver.Accept(Frame(1, 7, 10, false)) && !receiver.Accept(Frame(1, 7, 9, false)), "equal and older states rejected");
            Check(!receiver.Accept(Frame(1, 7, 9, true)) && ReferenceEquals(material, receiver.ViewMaterial(1, 7)), "older End cannot retire a newer state");
            Check(receiver.Accept(Frame(1, 7, 12, true)), "newer End accepted");
            Check(receiver.ViewMaterial(1, 7) == null && receiver.pixels.Passes.Count == 0 && material.Destroyed,
                "received End immediately removes registered pass");
            Check(receiver.blackHoleViews[PlayerShotKey(1, 7)].Ended && receiver.blackHoleViews.Count == 1, "End retains a tombstone within the current scope");
            int registrations = receiver.pixels.Registers;
            Check(!receiver.Accept(Frame(1, 7, 11, false)), "End rejects reordered older state");
            Check(!receiver.Accept(Frame(1, 7, 13, false)), "End rejects even a later sequence for the same ended instance");
            Check(!receiver.Accept(Frame(1, 7, 12, true)) && receiver.pixels.Registers == registrations, "duplicate End never rebuilds a material");
            Check(receiver.Accept(Frame(1, 8, 14, false)), "a genuinely new instance remains usable after End");
            Check(receiver.Accept(Frame(1, 21, 20, true)) && receiver.ViewMaterial(1, 21) == null, "End before first state creates only a tombstone");
            Check(!receiver.Accept(Frame(1, 21, 21, false)), "End before first state prevents later resurrection");
            Check(receiver.Accept(Frame(1, 30, uint.MaxValue - 1, false)) && receiver.Accept(Frame(1, 30, 1, false)), "sequence wrap accepts the forward state");
            Check(!receiver.Accept(Frame(1, 30, uint.MaxValue, false)), "sequence wrap rejects the reordered old state");
            receiver.ClearBlackHolePresentation();
            Check(receiver.pixels.Passes.Count == 0 && receiver.blackHoleViews.Count == 0, "scope clear removes all views and End tombstones");
        }

        private static void TestFloorPoseRace()
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin receiver = Node(true, 2); Peer owner = receiver.Connect(1, 71);
            Check(receiver.Accept(Frame(1, 77, 20, false)), "pre-transition state is accepted");
            Material ended = receiver.ViewMaterial(1, 77);
            Check(receiver.Accept(Frame(1, 77, 22, true)), "End is accepted before peer pose catches up");
            owner.floor = 2;
            receiver.TickBlackHolePresentation();
            Check(ended.Destroyed && receiver.ViewMaterial(1, 77) == null && receiver.blackHoleViews.Count == 1,
                "lagging peer-floor update clears pixels but retains End tombstone");
            Check(!receiver.Accept(Frame(1, 77, 21, false)), "lagging peer-floor update preserves End tombstone");
            Check(!receiver.Accept(Frame(1, 77, 22, false)), "same-sequence state after pose mismatch is rejected");
            Check(!receiver.Accept(Frame(1, 77, 23, false)) && receiver.blackHoleViews.Count == 1,
                "later state cannot resurrect after lagging peer-floor update");
            Check(receiver.Accept(Frame(1, 78, 30, false)), "unended state accepted ahead of peer pose");
            receiver.TickBlackHolePresentation();
            Check(!receiver.Accept(Frame(1, 78, 30, false)) && receiver.ViewMaterial(1, 78) == null,
                "unended same-sequence state stays rejected after pose floor mismatch");
            owner.floor = 1;
            Check(!receiver.Accept(Frame(1, 78, 29, false)), "pose catchup cannot forget previous state sequence");
            Check(receiver.Accept(Frame(1, 78, 31, false)), "fresh state restores active instance after peer pose catches up");
            receiver.ClearBlackHolePresentation();
            owner.floor = 1;
            Check(receiver.blackHoleViews.Count == 0 && receiver.Accept(Frame(1, 77, 1, false)),
                "actual floor-scope clear retires tombstone before a new incarnation");
            receiver.ClearBlackHolePresentation();
        }

        private static void TestLostEnd()
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin sender = Node(true, 1), receiver = Node(true, 2); receiver.Connect(1, 71);
            Use(sender); BlackHoleDoer source = Resource(155).Create(sender.game.PrimaryPlayer, new Vector2(12f, 6f));
            Sample(sender, source, 0f, 0.01f); byte[] state = TakeOne(sender);
            BlackHolePresentationWire.Frame frame = BlackHolePresentationWire.ReadValidated(state);
            Use(receiver); Check(receiver.Boundary(state), "loss case accepts real source state"); Material material = receiver.ViewMaterial(1, frame.Instance);
            Use(sender); UnityEngine.Object.Destroy(source.gameObject); byte[] droppedEnd = TakeOne(sender);
            Check(droppedEnd[4] == 0x2F && droppedEnd.Length == 16, "native destruction produced the intentionally dropped End");
            Use(receiver); Time.unscaledTime = 0.75f; receiver.TickBlackHolePresentation();
            Check(ReferenceEquals(material, receiver.ViewMaterial(1, frame.Instance)), "lease keeps current pass through exactly 0.75 modeled seconds");
            Time.unscaledTime = 0.751f; receiver.TickBlackHolePresentation();
            Check(receiver.ViewMaterial(1, frame.Instance) == null && receiver.pixels.Passes.Count == 0 && material.Destroyed,
                "lost End cannot retain a pass beyond the stale lease");
            Check(!receiver.Boundary(state) && receiver.ViewMaterial(1, frame.Instance) == null, "stale duplicate state cannot recreate an expired visual");
            Check(receiver.Boundary(droppedEnd), "late End commits a tombstone after lease cleanup");
            frame.Sequence += 2;
            Check(!receiver.Accept(frame) && receiver.pixels.Passes.Count == 0, "late End still blocks later state resurrection");
            receiver.ClearBlackHolePresentation();
        }

        private static void TestPooling()
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin sender = Node(true, 1), receiver = Node(true, 2); receiver.Connect(1, 71);
            Use(sender); BlackHoleDoer source = Resource(169).Create(sender.game.PrimaryPlayer, new Vector2(12f, 6f));
            Sample(sender, source, 0f, 0.01f); byte[] first = TakeOne(sender);
            uint firstInstance = BlackHolePresentationWire.ReadValidated(first).Instance;
            Use(receiver); Check(receiver.Boundary(first), "pooled source initial state received");
            Use(sender); source.gameObject.SetActive(false); sender.TickBlackHolePresentation();
            byte[] firstEnd = TakeOne(sender);
            Check(firstEnd[4] == 0x2F && sender.blackHoleSources.Count == 0, "deactivated source polling sends End and removes tracking");
            Use(receiver); Check(receiver.Boundary(firstEnd) && receiver.ViewMaterial(1, firstInstance) == null, "deactivation End retires receiver pass");
            Use(sender); sender.TickBlackHolePresentation(); Check(sender.sent.Count == 0, "inactive source does not repeatedly send End");
            source.gameObject.SetActive(true); Sample(sender, source, 0.1f, 0.01f); byte[] second = TakeOne(sender);
            uint secondInstance = BlackHolePresentationWire.ReadValidated(second).Instance;
            Check(secondInstance != firstInstance, "reactivated pooled source receives a fresh instance identity");
            Use(receiver); Check(receiver.Boundary(second) && receiver.ViewMaterial(1, secondInstance) != null, "fresh pooled instance can render after old tombstone");
            Check(!receiver.Boundary(first), "old pooled instance cannot return after reactivation");
            Use(sender); source.enabled = false; sender.TickBlackHolePresentation(); byte[] secondEnd = TakeOne(sender);
            Use(receiver); Check(receiver.Boundary(secondEnd) && receiver.ViewMaterial(1, secondInstance) == null, "disabled source polling also retires presentation");
            Use(sender); UnityEngine.Object.Destroy(source.gameObject);
            Check(sender.sent.Count == 0 && sender.pixels.Passes.Count == 0, "destroy after polling performs native cleanup without duplicate End");
            Use(receiver); receiver.ClearBlackHolePresentation();

            Time.unscaledTime = 0f; Use(sender);
            BlackHoleDoer missed = Resource(155).Create(sender.game.PrimaryPlayer, new Vector2());
            Sample(sender, missed, 0f, 0.01f); TakeOne(sender);
            missed.Destroyed = true; sender.TickBlackHolePresentation();
            Check(sender.blackHoleSources.Count == 0 && sender.sent.Count == 1 && sender.sent[0].Bytes[4] == 0x2F, "destroyed-object polling covers a missed destruction callback");
            missed.Destroyed = false; UnityEngine.Object.Destroy(missed.gameObject); sender.sent.Clear();

            Time.unscaledTime = 0f; Use(sender);
            BlackHoleDoer capped = Resource(169).Create(sender.game.PrimaryPlayer, new Vector2());
            Sample(sender, capped, 0f, 0.01f); TakeOne(sender); int dies = FixtureGameplay.DieCalls;
            Sample(sender, capped, 9.1f, 9.1f);
            Check(capped.Destroyed && FixtureGameplay.DieCalls == dies + 1 && sender.sent.Count == 1 && sender.sent[0].Bytes[4] == 0x2F,
                "actual native nine-second projectile retirement sends only End");
            sender.sent.Clear();
        }

        private static void TestScopeCleanup()
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin receiver = Node(true, 2); receiver.Connect(0, 70); receiver.Connect(1, 71); receiver.Connect(3, 73);
            foreach (byte slot in new byte[] { 0, 1, 3 })
            { receiver.currentEnvelopeBinding = (uint)(70 + slot); Check(receiver.Accept(Frame(slot, 1, 1, false)), "scope seed accepted slot " + slot); }
            Material slotOne = receiver.ViewMaterial(1, 1);
            receiver.ClearBlackHolePresentationSlot(1);
            Check(slotOne.Destroyed && receiver.ViewMaterial(1, 1) == null && receiver.pixels.Passes.Count == 2, "peer-slot clear removes only that peer's material");
            receiver.peers.Remove(3); receiver.TickBlackHolePresentation();
            Check(receiver.ViewMaterial(3, 1) == null && receiver.pixels.Passes.Count == 1, "removed peer leaves no registered pass");
            receiver.peers[0].originBinding = 90; receiver.TickBlackHolePresentation();
            Check(receiver.blackHoleViews.Count == 0 && receiver.pixels.Passes.Count == 0, "changed binding removes previous incarnation pass");
            receiver.currentEnvelopeBinding = 90;
            Check(receiver.Accept(Frame(0, 1, 1, false)), "new binding can reuse an instance after previous incarnation removal");
            receiver.peers[0].floor = 2; receiver.TickBlackHolePresentation();
            Check(receiver.blackHoleViews.Count == 1 && receiver.ViewMaterial(0, 1) == null && receiver.pixels.Passes.Count == 0,
                "foreign-floor peer clears pixels while preserving its sequence tombstone");
            receiver.peers[0].floor = 1; receiver.ClearBlackHolePresentation();
            foreach (string scope in new[] { "session", "recovery", "loading" })
            {
                Check(receiver.Accept(Frame(0, 1, 1, false)), "scope seed accepted " + scope);
                Material old = receiver.ViewMaterial(0, 1);
                if (scope == "session") receiver.sessionStarted = false;
                if (scope == "recovery") receiver.ClientRecoveryBlocked = true;
                if (scope == "loading") receiver.game.IsLoadingLevel = true;
                receiver.TickBlackHolePresentation();
                Check(old.Destroyed && receiver.blackHoleViews.Count == 0 && receiver.pixels.Passes.Count == 0, "no surviving presentation across " + scope);
                receiver.sessionStarted = true; receiver.ClientRecoveryBlocked = false; receiver.game.IsLoadingLevel = false;
            }
            Check(receiver.Accept(Frame(0, 2, 1, false)), "pixelator ownership seed accepted");
            Pixelator original = receiver.pixels, replacement = new Pixelator(); Pixelator.Instance = replacement;
            receiver.ClearBlackHolePresentation();
            Check(original.Passes.Count == 0 && replacement.Deregisters == 0, "clear deregisters the original pixelator even after global replacement");
            Pixelator.Instance = original;
            receiver.ClearBlackHolePresentation();
            Check(receiver.blackHoleViews.Count == 0 && receiver.blackHoleSources.Count == 0, "repeated full clear stays empty");

            EtgMultiplayerPlugin sender = Node(true, 1); Use(sender);
            BlackHoleDoer source = Resource(155).Create(sender.game.PrimaryPlayer, new Vector2());
            Sample(sender, source, 0f, 0.01f); sender.sent.Clear(); sender.sessionStarted = false; sender.TickBlackHolePresentation();
            Check(sender.blackHoleSources.Count == 0 && sender.blackHoleRetiredSources.Count == 0 && sender.blackHoleRetiredViews.Count == 0, "session clear removes local source and retirement registries");
            Sample(sender, source, 0.1f, 0.01f);
            Check(sender.sent.Count == 0, "closed session cannot recapture an active source");
            sender.sessionStarted = true; sender.ClientRecoveryBlocked = true; Sample(sender, source, 0.2f, 0.01f);
            Check(sender.sent.Count == 0, "recovery blocks source capture");
            sender.ClientRecoveryBlocked = false; sender.game.IsLoadingLevel = true; Sample(sender, source, 0.3f, 0.01f);
            Check(sender.sent.Count == 0, "floor loading blocks source capture");
            sender.game.IsLoadingLevel = false; UnityEngine.Object.Destroy(source.gameObject);
        }

        private static void TestAuthorityPhaseAndScope()
        {
            Time.unscaledTime = 0f;
            EtgMultiplayerPlugin host = Node(false, 0); host.Connect(1, 71); Use(host);
            BlackHoleDoer source = Resource(155).Create(host.game.PrimaryPlayer, new Vector2(12f, 6f));
            source.coreDuration = 0.01f;
            float seconds = 0f;
            while (!(source.NativePhase == 1 && source.NativePhaseInitiated))
            { Sample(host, source, seconds, 0.1f); seconds += 0.1f; }
            host.sent.Clear(); source.radius = 9f;
            SpeculativeRigidbody target = AuthorityEnemy(host, source.specRigidbody.UnitCenter + new Vector2(0.5f, 0f), false, true);
            host.applyingEffectAttributionSlot = 3;
            Sample(host, source, seconds, 0.02f);
            var lastCore = BlackHolePresentationWire.ReadValidated(TakeOne(host));
            Check(lastCore.CoreActive && Near(target.healthHaver.DamageTaken, 0.6f), "native last core step still reports executed physics");
            Check(Near(lastCore.Radius, 9f) && Near(lastCore.RadiusSquared, 324f), "capture preserves actual cached radius independently of current radius");
            Check(FixtureGameplay.DamageSlots.Last() == 0 && host.applyingEffectAttributionSlot == 3,
                "host-owned native field credits slot zero and restores attribution");
            Sample(host, source, seconds + 0.001f, 0.001f);
            var afterCore = BlackHolePresentationWire.ReadValidated(TakeOne(host));
            Check(!afterCore.CoreActive && Near(target.healthHaver.DamageTaken, 0.6f), "core exit edge bypasses sample interval and applies no physics");
            lastCore.Slot = 1; lastCore.Instance = 100; lastCore.Sequence = 100;
            Check(host.Accept(lastCore), "nested attribution remote field accepted"); host.TickBlackHoleAuthority();
            BlackHoleDoer helper = host.blackHoleViews[PlayerShotKey(1, 100)].NativeField;
            Check(helper != null, "nested attribution helper exists");
            if (helper != null)
            {
                int before = FixtureGameplay.DamageSlots.Count;
                target.healthHaver.DuringDamage = delegate {
                    target.healthHaver.DuringDamage = null;
                    helper.NativeAdjustBody(target);
                    Check(host.applyingEffectAttributionSlot == 0, "nested remote damage restores outer host slot");
                };
                source.NativeAdjustBody(target);
                Check(FixtureGameplay.DamageSlots.Skip(before).SequenceEqual(new[] { 0, 1 }) && host.applyingEffectAttributionSlot == 3,
                    "nested native calls retain independent attribution scopes");
                UnityEngine.Object.Destroy(helper.gameObject);
                Check(host.blackHoleNativeFields.Count == 1, "scene unload models destroyed helper still present in registry");
            }
            host.ClearBlackHolePresentation();
            Check(host.blackHoleNativeFields.Count == 0, "scene-destroyed helper leaves no full-scope registry entry");
            UnityEngine.Object.Destroy(source.gameObject);
            foreach (string scope in new[] { "slot", "peer", "binding", "floor", "session", "recovery", "loading" })
            {
                host = Node(false, 0); host.Connect(1, 71); Time.unscaledTime = 0f;
                var frame = Frame(1, 1, 1, false); frame.CoreActive = true;
                host.Accept(frame); host.TickBlackHoleAuthority();
                helper = host.blackHoleViews[PlayerShotKey(1, 1)].NativeField;
                if (scope == "slot") host.ClearBlackHolePresentationSlot(1);
                if (scope == "peer") host.peers.Remove(1);
                if (scope == "binding") host.peers[1].originBinding++;
                if (scope == "floor") host.peers[1].floor++;
                if (scope == "session") host.sessionStarted = false;
                if (scope == "recovery") host.ClientRecoveryBlocked = true;
                if (scope == "loading") host.game.IsLoadingLevel = true;
                host.TickBlackHolePresentation(); host.TickBlackHoleAuthority();
                Check(helper == null && host.blackHoleNativeFields.Count == 0, "scope retires physical helper " + scope);
                host.ClearBlackHolePresentation();
            }
        }

        private static void TestPlanetReports(bool clientOwner)
        {
            byte ownerSlot = clientOwner ? (byte)1 : (byte)0;
            uint ownerBinding = (uint)(70 + ownerSlot);
            EtgMultiplayerPlugin owner = Node(clientOwner, ownerSlot), host = clientOwner ? Node(false, 0) : owner;
            EtgMultiplayerPlugin consumer = Node(true, 2), third = Node(true, 3);
            host.Connect(1, 71); host.Connect(2, 72); host.Connect(3, 73);
            owner.Connect(0, 70); owner.Connect(2, 72); owner.Connect(3, 73);
            consumer.Connect(ownerSlot, ownerBinding); third.Connect(ownerSlot, ownerBinding);
            consumer.currentEnvelopeBinding = ownerBinding; third.currentEnvelopeBinding = ownerBinding;
            Time.unscaledTime = 0f; Use(owner);
            BlackHoleDoer source = Resource(155).Create(owner.game.PrimaryPlayer, new Vector2(20f, 10f));
            source.OuterLimitsVFX = new GameObject("source-nova-resource");
            owner.game.PrimaryPlayer.OuterLimits = true;
            float seconds = 0f;
            while (!(source.NativePhase == 1 && source.NativePhaseInitiated))
            { Sample(owner, source, seconds, 0.1f); seconds += 0.1f; }
            owner.sent.Clear(); Sample(owner, source, seconds, 0.02f);
            byte[] state = TakeOne(owner); var frame = BlackHolePresentationWire.ReadValidated(state);
            Check(frame.CoreActive && frame.OuterLimits, "native core captures Outer Limits state");
            Use(consumer); Check(consumer.Boundary(state), "planet consumer receives actual source core");
            Use(third); Check(third.Boundary(state), "third peer receives actual source core");
            Vector2 center = frame.PhysicsCenter;
            SpeculativeRigidbody target = AuthorityEnemy(owner, center + new Vector2(10f, 0f), false, true);
            SpeculativeRigidbody far = AuthorityEnemy(owner, center + new Vector2(101f, 0f), false, true);
            SpeculativeRigidbody sleeping = AuthorityEnemy(owner, center + new Vector2(11f, 0f), false, false);
            SpeculativeRigidbody gone = AuthorityEnemy(owner, center + new Vector2(12f, 0f), false, true);
            SpeculativeRigidbody special = AuthorityEnemy(owner, center + new Vector2(13f, 0f), false, true);
            gone.aiActor.IsGone = true; special.aiActor.IsNormalEnemy = false;
            int spawns = FixtureGameplay.NovaSpawns, sounds = FixtureGameplay.Sounds;
            if (clientOwner)
            {
                Projectile local = AuthorityShot(owner, center + new Vector2(1f, 0f), true);
                local.gameObject.AddComponent<BecomeOrbitProjectileModifier>();
                Use(owner); source.NativeAdjustBody(local.specRigidbody);
                Check(local == null && source != null, "one locally consumed planet cannot trigger source nova");
            }
            int remoteCount = clientOwner ? 1 : 3;
            for (int index = 0; index < remoteCount; index++)
            {
                Projectile planet = AuthorityShot(consumer, center + new Vector2(1f, 0f), true);
                planet.gameObject.AddComponent<BecomeOrbitProjectileModifier>();
                Use(consumer); consumer.TickBlackHoleAuthority();
                Check(planet == null, "actual helper consumes owned planet " + index);
            }
            BlackHoleView consumerView = consumer.blackHoleViews[PlayerShotKey(ownerSlot, frame.Instance)];
            Check(consumerView.NativeField != null && consumerView.Planets == remoteCount
                && FixtureGameplay.NovaSpawns == spawns && FixtureGameplay.Sounds == sounds,
                "helper defers native planet threshold without nova or self destruction");
            if (consumer.sent.Count == 0)
            {
                foreach (EtgMultiplayerPlugin node in new[] { consumer, third, owner }) { Use(node); node.ClearBlackHolePresentation(); }
                if (host != owner) { Use(host); host.ClearBlackHolePresentation(); }
                return;
            }
            byte[] report = consumer.sent.Count == 0 ? new byte[0] : consumer.sent[consumer.sent.Count - 1].Bytes;
            consumer.sent.Clear();
            BlackHolePresentationWire.Frame reportFrame = report.Length == 28 ? BlackHolePresentationWire.ReadValidated(report)
                : new BlackHolePresentationWire.Frame();
            Check(report.Length == 28 && report[4] == 0x2F && report[7] == 1 && report[16] == ownerSlot
                && reportFrame.PlanetReport && reportFrame.OwnerBinding == ownerBinding && reportFrame.Planets == remoteCount,
                "actual helper reports cumulative planets with owner binding");
            if (report.Length != 28)
            {
                foreach (EtgMultiplayerPlugin node in new[] { consumer, third, owner }) { Use(node); node.ClearBlackHolePresentation(); }
                if (host != owner) { Use(host); host.ClearBlackHolePresentation(); }
                return;
            }
            host.currentEnvelopeBinding = 72; Use(host); host.HandleBlackHoleUplink(report, host.peers[2]);
            if (clientOwner)
            {
                Check(host.sent.Count == 1 && host.sent[0].Recipient == ownerSlot, "host routes planet report only to its owner");
                owner.currentEnvelopeBinding = 72; Use(owner); Check(owner.Boundary(TakeOne(host)), "owner accepts routed cumulative count");
                Check(!owner.Boundary(report) && source != null && FixtureGameplay.NovaSpawns == spawns,
                    "duplicate cumulative report cannot count twice or trigger nova");
                byte[] foreign = (byte[])report.Clone(); ProjectileWire.WriteUInt32(foreign, 20, 99);
                Check(!owner.Boundary(foreign), "planet report rejects wrong source binding");
                foreign = (byte[])report.Clone(); foreign[16] = 3;
                Check(!owner.Boundary(foreign), "planet report rejects wrong source slot");
                owner.currentEnvelopeBinding = 99;
                Check(!owner.Boundary(report), "planet report rejects wrong reporting binding");
                owner.currentEnvelopeBinding = 72;
                Sample(owner, source, Time.unscaledTime + 0.6f, 0.02f); byte[] renewed = TakeOne(owner);
                Use(consumer); consumer.Boundary(renewed); Time.unscaledTime += 0.401f; consumer.TickBlackHoleAuthority();
                byte[] repeated = TakeOne(consumer);
                Check(BlackHolePresentationWire.ReadValidated(repeated).Planets == 1, "active lease retries cumulative planet report after heartbeat");
                Use(owner); Check(!owner.Boundary(repeated), "heartbeat retry cannot double-count consumed planet");
                Use(third); third.Boundary(renewed);
                Projectile planet = AuthorityShot(third, center + new Vector2(1f, 0f), true);
                planet.gameObject.AddComponent<BecomeOrbitProjectileModifier>(); Use(third); third.TickBlackHoleAuthority();
                byte[] thirdReport = TakeOne(third);
                host.currentEnvelopeBinding = 73; Use(host); host.HandleBlackHoleUplink(thirdReport, host.peers[3]);
                owner.currentEnvelopeBinding = 73; Use(owner); Check(owner.Boundary(TakeOne(host)), "third peer combines with owner and second peer planets");
            }
            Check(source == null && FixtureGameplay.NovaSpawns == spawns + 1 && FixtureGameplay.Sounds == sounds + 3
                && FixtureGameplay.LastNovaPosition == center, "three planets produce exactly one nova at source position");
            Check(clientOwner ? owner.forwardedDamage.SequenceEqual(new[] { 100f, 100f }) && owner.forwardedFlags.SequenceEqual(new[] { 0x38, 0x38 })
                && target.healthHaver.DamageTaken == 0f && sleeping.healthHaver.DamageTaken == 0f : Near(target.healthHaver.DamageTaken, 100f)
                && Near(sleeping.healthHaver.DamageTaken, 100f)
                && FixtureGameplay.DamageSlots.Last() == 0, "nova uses owner damage forwarding or host attribution exactly once");
            Check(gone.healthHaver.DamageTaken == 0f && special.healthHaver.DamageTaken == 0f,
                "native nova excludes gone and nonnormal enemies without excluding unengaged enemies");
            Check(far.healthHaver.DamageTaken == 0f, "native nova excludes enemies beyond one hundred units");
            owner.currentEnvelopeBinding = 72; Use(owner);
            Check(!owner.Boundary(report) && FixtureGameplay.NovaSpawns == spawns + 1, "ended source rejects late cumulative reports");
            byte[] end = TakeOne(owner); Check(end.Length == 16 && end[4] == 0x2F && end[7] == 0, "source nova emits ordinary End");
            foreach (EtgMultiplayerPlugin node in new[] { consumer, third })
            {
                Use(node); Check(node.Boundary(end), "source nova End reaches peer"); node.TickBlackHoleAuthority();
                Check(node.blackHoleNativeFields.Count == 0 && !node.Boundary(state), "nova End removes helper and prevents resurrection");
                node.ClearBlackHolePresentation();
            }
            Use(owner); owner.ClearBlackHolePresentation(); Use(host); host.ClearBlackHolePresentation();
        }

        public static int Main()
        {
            Harmony harmony = new Harmony("etgm.r16.blackhole.offline");
            try
            {
                EtgMultiplayerPlugin bootstrap = Node(false, 0); Use(bootstrap); bootstrap.InstallBlackHolePresentationHooks(harmony);
                Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(BlackHoleDoer), "LateUpdate")).Postfixes.Any(patch => patch.owner == harmony.Id), "actual product Harmony LateUpdate postfix installed");
                Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(BlackHoleDoer), "OnDestroy")).Prefixes.Any(patch => patch.owner == harmony.Id), "actual product Harmony destruction prefix installed");
                Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(Pixelator), "OnRenderImage")).Prefixes.Any(patch => patch.owner == harmony.Id), "actual product Harmony render prefix installed");
                foreach (string name in new[] { "GetFrameAccelerationForRigidbody", "AdjustRigidbodyVelocity", "AdjustDebrisVelocity" })
                    Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(BlackHoleDoer), name)).Transpilers.Any(patch => patch.owner == harmony.Id),
                        "actual product native-center transpiler installed " + name);
                Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(BlackHoleDoer), "AdjustRigidbodyVelocity")).Prefixes.Any(patch => patch.owner == harmony.Id)
                    && Harmony.GetPatchInfo(AccessTools.Method(typeof(BlackHoleDoer), "AdjustRigidbodyVelocity")).Finalizers.Any(patch => patch.owner == harmony.Id),
                    "actual product body authority prefix and finalizer installed");
                Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(BlackHoleDoer), "OuterLimitsProcessEnemy")).Transpilers.Any(patch => patch.owner == harmony.Id),
                    "actual product Outer Limits damage transpiler installed");
                Case("wire-boundary", TestCodec);
                Case("gun169-material-chain", delegate { TestMaterialPipeline(169); });
                Case("item155-material-chain", delegate { TestMaterialPipeline(155); });
                Case("instances-slots-ownership", TestInstancesAndOwnership);
                Case("camera-per-render", TestCamera);
                Case("relay-bindings", TestRelayGates);
                Case("End-reordering", TestEndAndOrdering);
                Case("pose-floor-End-race", TestFloorPoseRace);
                Case("lost-End-lease", TestLostEnd);
                Case("source-pooling", TestPooling);
                Case("scope-cleanup", TestScopeCleanup);
                Case("authority-core", TestBlackHoleAuthorityCore);
                Case("authority-phase-scope", TestAuthorityPhaseAndScope);
                Case("planet-client-owner", delegate { TestPlanetReports(true); });
                Case("planet-host-owner", delegate { TestPlanetReports(false); });
                Console.WriteLine("BLACK_HOLE checks=" + checks + " failures=" + failures);
                return failures == 0 ? 0 : 1;
            }
            catch (Exception error)
            {
                Console.WriteLine("ERROR " + error);
                Console.WriteLine("BLACK_HOLE checks=" + checks + " failures=" + failures);
                return 2;
            }
            finally { harmony.UnpatchSelf(); }
        }
    }
}
