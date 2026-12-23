using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;

// The complete shot producer/receiver, lease, policy and envelope codec compile
// unchanged. Native objects, SDK admission, clocks and the shared DTO are fixtures.
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 one { get { return new Vector2(1, 1); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator *(Vector2 v, float n) { return new Vector2(v.x * n, v.y * n); }
        public static Vector2 operator /(Vector2 v, float n) { return new Vector2(v.x / n, v.y / n); }
        public static Vector2 ClampMagnitude(Vector2 v, float n)
        { float length = (float)Math.Sqrt(v.sqrMagnitude); return length > n ? v * (n / length) : v; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 up { get { return new Vector3(0, 1, 0); } }
        public static Vector3 right { get { return new Vector3(1, 0, 0); } }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x, v.y, 0); }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static Vector3 operator *(Vector3 v, float n) { return new Vector3(v.x * n, v.y * n, v.z * n); }
        public static Vector3 operator *(float n, Vector3 v) { return v * n; }
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t)
        { t = Math.Max(0, Math.Min(1, t)); return a + (b - a) * t; }
    }
    public struct Quaternion
    {
        public float angle;
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { angle = z }; }
        public static Quaternion identity { get { return new Quaternion(); } }
        // #218：root.rotation * local 需要 Quaternion*Vector3（绕 Z 旋转）。
        public static Vector3 operator *(Quaternion rotation, Vector3 point)
        {
            float radians = rotation.angle * (float)Math.PI / 180f;
            float cos = (float)Math.Cos(radians), sin = (float)Math.Sin(radians);
            return new Vector3(point.x * cos - point.y * sin, point.x * sin + point.y * cos, point.z);
        }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public class Transform
    {
        public Vector3 position, eulerAngles, lossyScale = new Vector3(1, 1, 1);
        public Vector3 right = Vector3.right;
        public Quaternion rotation;
        // #218 远程抛壳挂点：产品用 Find/InverseTransformPoint 读 prefab 子节点。
        public Transform Find(string name) { return null; }
        public Vector3 InverseTransformPoint(Vector3 point) { return point - position; }
    }
    public class GameObject
    {
        public bool activeInHierarchy = true, destroyed;
        public string name = "fixture";
        public int destroys;
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return null; }
    }
    public class Component
    {
        public string name = "fixture";
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
        public virtual T GetComponent<T>() where T : class { return null; }
        public virtual T GetComponentInChildren<T>(bool inactive) where T : class { return null; }
        public T[] GetComponents<T>() where T : class { return new T[0]; }
        public T[] GetComponentsInChildren<T>(bool inactive) where T : class { return new T[0]; }
        public virtual void GetComponentsInChildren<T>(bool inactive, List<T> result) where T : class { result.Clear(); }
    }
    public static class Object
    {
        public static void Destroy(GameObject value)
        { if (value != null) { value.destroys++; value.destroyed = true; value.activeInHierarchy = false; } }
    }
    public class Collider { public bool enabled = true; }
    public class Renderer : Component
    {
        public bool enabled = true;
        public Component localComponent, secondComponent;
        public override T GetComponent<T>() { return localComponent as T ?? secondComponent as T; }
    }
    public class Mesh
    {
        public int vertexCount;
        public uint[] indexCounts = new uint[0];
        public int subMeshCount { get { return indexCounts.Length; } }
        public uint GetIndexCount(int submesh) { return indexCounts[submesh]; }
    }
    public class MeshFilter : Component { public Mesh sharedMesh; }
    public class MeshRenderer : Renderer { }
    public class SkinnedMeshRenderer : Renderer { public Mesh sharedMesh; }
    public class LineRenderer : Renderer { public int positionCount; }
    public class TrailRenderer : Renderer { public int positionCount; }
    public class ParticleSystem : Component
    {
        public struct TrailModule { public bool enabled; }
        public int particleCount;
        public TrailModule trails;
    }
    public enum ParticleSystemRenderMode { Billboard, None }
    public class ParticleSystemRenderer : Renderer { public ParticleSystemRenderMode renderMode; }
    public class Collection { public string name = "fixture-collection"; public int[] spriteDefinitions = new int[8]; }
    public class tk2dBaseSprite : Component
    {
        public Collection Collection;
        public Renderer renderer = new Renderer();
        public Vector3 scale = new Vector3(1, 1, 1);
        public Color32 color = new Color32(12, 34, 56, 255);
        public int spriteId = 1, updates;
        public bool FlipX, FlipY, IsPerpendicular;
        public float HeightOffGround;
        public void SetSprite(int id) { spriteId = id; }
        public void UpdateZDepth() { updates++; }
        public void GetComponents<T>(List<T> output) where T : class { output.Clear(); }
    }
    public class tk2dSprite : tk2dBaseSprite { }
    public class tk2dTiledSprite : tk2dBaseSprite { }
    public static class Time { public static float unscaledTime = 10f, unscaledDeltaTime = 0.051f; public static int frameCount = 1; }
    public static class Random { public static float value = 0.5f; }
    public static class Mathf
    {
        public static float Abs(float x) { return Math.Abs(x); }
        public static float Min(float x, float y) { return Math.Min(x, y); }
        public static float Exp(float x) { return (float)Math.Exp(x); }
        public static int RoundToInt(float x) { return (int)Math.Round(x); }
        public static int Clamp(int x, int min, int max) { return Math.Max(min, Math.Min(max, x)); }
    }
}
public enum CoreDamageTypes { None }
public class BeamController { public Gun Gun; }
public class SpeculativeRigidbody { public Vector2 Velocity; }
public class Projectile : Component
{
    private GameActor owner;
    public GameActor Owner
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        get { return owner; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        set { owner = value; }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SetOwnerSafe(GameActor value, string ownerName) { owner = value; }
    public void SetOwnerWithoutNotification(GameActor value) { owner = value; }
    public Gun PossibleSourceGun;
    public bool SkipDistanceElapsedCheck, beam, HasDefaultTint;
    public Color32 DefaultTintColor;
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public override T GetComponent<T>() { return beam && typeof(T) == typeof(BeamController) ? new BeamController() as T : null; }
    public override T GetComponentInChildren<T>(bool inactive) { return sprite as T; }
}
public class GameActor : Component { }
public class ProjectileSpawnedTrailModifier : Component { public GameObject TrailPrefab; public Transform InFlightSpawnTransform; public Vector3 WorldSpaceSpawnOffset; public float SpawnPeriod; }
public class ProjectileTrailDamageZone : Component { public float delayTime, additionalDestroyTime, damageToDeal; public bool AppliesFire; }
public class AIActor : GameActor { }
public class PlayerController : GameActor
{
    public Gun CurrentGun;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void DoPostProcessProjectile(Projectile p) { }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void CustomPostProcessProjectile(Projectile p) { }
}
public class PickupObject : Component { public int PickupObjectId; }
public class PlayerSpaceshipController : PlayerController { }
public class Gun : PickupObject
{
    public Projectile LastProjectile;
    public GameActor CurrentOwner;
    public ProjectileVolleyData Volley;
    public ProjectileModule DefaultModule = new ProjectileModule();
    public ProjectileVolleyData RawSourceVolley { get { return Volley; } }
    public ProjectileVolleyData alternateVolley;
    public ProjectileModule singleModule { get { return DefaultModule; } }
    public GameObject shellCasing;
    // #218 远程抛壳：数量/帧延迟/射击动画 fps/枪管挂点。
    public int shellsToLaunchOnFire;
    public int shellCasingOnFireFrameDelay;
    public string shootAnimation;
    public Transform barrelOffset;
}
public class ProjectileVolleyData { public List<ProjectileModule> projectiles = new List<ProjectileModule>(); }
public class ProjectileModule
{
    public enum ShootStyle { SemiAutomatic, Charged }
    public class ChargeProjectile { public Projectile Projectile; }
    public ShootStyle shootStyle;
    public bool IsDuctTapeModule, isExternalAddedModule;
    public List<Projectile> projectiles = new List<Projectile>();
    public List<ChargeProjectile> chargeProjectiles = new List<ChargeProjectile>();
    public Projectile finalProjectile;
    public ProjectileVolleyData finalVolley;
}
public class PickupObjectDatabase
{
    public static readonly PickupObjectDatabase Instance = new PickupObjectDatabase();
    public readonly List<PickupObject> Objects = new List<PickupObject>();
    public static Action onGet;
    public static PickupObject GetById(int id)
    {
        if (onGet != null) onGet();
        foreach (PickupObject value in Instance.Objects) if (value != null && value.PickupObjectId == id) return value;
        return null;
    }
}
public class GameManager
{
    public static readonly GameManager Instance = new GameManager();
    public static bool HasInstance { get { return true; } }
    public PlayerController PrimaryPlayer = new PlayerController();
    public bool IsLoadingLevel;
}
public static class StaticReferenceManager { public static readonly List<Projectile> AllProjectiles = new List<Projectile>(); }
public static class SpawnManager { public static GameObject SpawnDebris(GameObject prefab, Vector3 p, Quaternion r) { return null; } public static GameObject SpawnVFX(GameObject prefab, Vector3 p, Quaternion r) { return null; } public static bool Despawn(GameObject o) { return false; } }
public class ShellCasing { public bool usesCustomTargetHeight; public float customTargetHeight; public void Trigger() { } }
public class DebrisObject : Component { public void Trigger(Vector3 v, float height) { } }
// #218：远程抛壳协程/枪口动画与本地 hit-stop 钟的最小边界声明。
public class WaitForSeconds { public WaitForSeconds(float seconds) { } }
public class tk2dSpriteAnimationClip { public float fps; }
public class tk2dSpriteAnimator { public tk2dSpriteAnimationClip GetClipByName(string name) { return null; } }
public static class BraveTime { public static float DeltaTime = 1f / 60f; }
public class RemoteGunVisual { public GameObject go; public int gunId; }

namespace EtgMultiplayer
{
    internal sealed class PlayerShotAfterImage
    {
        internal static PlayerShotAfterImage Create(tk2dBaseSprite template, tk2dSprite visual) { return null; }
        internal void Stop() { }
    }

    public enum ChannelId { State, Control, Event, Bulk }
    public enum DeliveryKind { Unreliable, UnreliableNoDelay, Reliable, ReliableNoNagle }
    public enum SendResult { Sent, Dropped, Failed, BufferConsumed, WouldBlock, NotConnected, InvalidPacket }
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public PeerHandle(int id) { this.id = id; }
        public bool IsValid { get { return id != 0; } }
        public bool Equals(PeerHandle other) { return id == other.id; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return id; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NetworkProjectile
        {
            public uint id, sequence;
            // #246：0x77 记录带源采样时刻（ReadPlayerShotFrame/渲染取样使用）。
            public uint sourceMillis;
            public Projectile projectile;
            public int owner;
            public byte kind, module, variant, flags;
            public ushort template, spriteId;
            public Vector3 position;
            public Vector2 velocity, scale = Vector2.one;
            public float damage, angle, lastPacket, receivedAt, createdAt;
            public CoreDamageTypes damageTypes;
        }
        private sealed partial class Peer
        {
            public PeerHandle handle;
            public int assignedSlot;
            public uint originBinding, highestPlayerShotId, connectionGeneration = 1;
            public Guid participantId = Guid.NewGuid();
            public bool recoveryRequired, transportRecoveryPending, identityAdmitted = true;
            // #218：ghost 回退路径读远程手部偏移。
            public Vector2 remoteGunOffset;
        }
        private sealed class Readiness
        {
            public bool allowed = true;
            public bool AllowGameplayRequest() { return allowed; }
        }
        private sealed class Transmission { public PeerHandle target; public byte[] data; public SendResult result; }
        // #218/#246 边界成员：远程枪视觉表、ghost 回退、协程宿主、回正开关与 0x30 形状计数。
        private readonly Dictionary<int, RemoteGunVisual> remoteGunVisuals =
            new Dictionary<int, RemoteGunVisual>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private Peer PeerForSlot(int slot) { Peer peer; return remotePlayers.TryGetValue(slot, out peer) ? peer : null; }
        private void StartCoroutine(IEnumerator routine) { while (routine != null && routine.MoveNext()) { } }
        private long projectileSnapshotShapeRejected;
        internal static readonly bool replicaJumpCap = true;
        private const int MaxPeers = 3, WorldEnvelopeSize = 36;
        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float ProjectileSnapshotInterval = 0.05f;
        private static EtgMultiplayerPlugin Instance;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Readiness recoveryReadiness = new Readiness();
        private readonly List<Transmission> attempts = new List<Transmission>();
        private readonly List<Transmission> sent = new List<Transmission>();
        private bool IsClient, hosting, sessionStarted = true, ClientRecoveryBlocked, clientTransportReady = true;
        private bool gameOverRequested, settlementFinalized, vitalsReady = true;
        private bool TransportReady { get { return clientTransportReady; } }
        private uint sessionEpoch = 7, currentEnvelopeBinding, localBinding;
        private Guid participantId = Guid.NewGuid();
        private Guid wireSessionId = new Guid("1f1b5324-8522-469e-bf1e-455b0c621103");
        private int myFloor = 4, hostFloorCounter = 4;
        private byte mySlot;
        private PeerHandle manualPeer = new PeerHandle(100);
        private SendResult sendResult = SendResult.Sent;
        private Func<PeerHandle, SendResult> sendResultForTarget;
        private Action onSend, onWatch;
        private sealed class InjectedSendFailure : Exception { }
        private Exception sendCallbackFailure;
        private void CheckSendCallbacks()
        {
            if (sendCallbackFailure == null) return;
            Exception failure = sendCallbackFailure;
            sendCallbackFailure = null;
            throw failure;
        }
        private int watches, logs;
        private bool nonRecordingSink;
        private int nonRecordingPackets;
        private uint LocalOriginBinding() { return localBinding; }
        private bool LocalVitalsReady() { return vitalsReady; }
        private bool CanCreateEnemyDummies() { return true; }
        private void ClearPlayerMeshState() { }
        private void RetirePlayerMeshes(int slot) { }
        private void ChallengeFriendlyFireVisualEnded(ulong key) { }
        private void TickChallengeFriendlyFire(float dt) { }
        private void ClearChallengeFriendlyFire() { }
        private void WatchProjectile(Projectile projectile) { watches++; if (onWatch != null) onWatch(); }
        private Peer FindPeerBySlot(int slot)
        { foreach (Peer peer in peers.Values) if (peer.assignedSlot == slot) return peer; return null; }
        private bool RemoteIdentityAdmitted(int slot, uint binding, Peer player)
        {
            Peer current;
            return player != null && player.identityAdmitted && player.originBinding == binding
                && remotePlayers.TryGetValue(slot, out current) && ReferenceEquals(current, player);
        }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private static bool ProjectileMatches(Projectile a, Projectile b, bool unused) { return a.name == b.name; }
        private static tk2dSprite CreateRocketSprite(tk2dBaseSprite source, string name)
        { return new tk2dSprite { name = name, Collection = source.Collection }; }
        private SendResult TrySendTo(byte[] data, PeerHandle target)
        {
            if (nonRecordingSink) { nonRecordingPackets++; return SendResult.Sent; }
            try
            {
                Transmission transmission = new Transmission { data = (byte[])data.Clone(), target = target,
                    result = sendResultForTarget == null ? sendResult : sendResultForTarget(target) };
                attempts.Add(transmission);
                if (onSend != null) onSend();
                if (transmission.result == SendResult.Sent) sent.Add(transmission);
                return transmission.result;
            }
            catch (InjectedSendFailure) { throw; }
            catch (Exception error)
            {
                // The producer isolates transport exceptions. Preserve the first real fixture failure.
                if (sendCallbackFailure == null) sendCallbackFailure = error;
                throw;
            }
        }
        private void SendTo(byte[] data, PeerHandle target) { TrySendTo(data, target); }
        private byte[] WrapWorldPacket(byte[] data)
        { return EnvelopeCodec.Write(data, WireProtocol.ScopeOf(data[4]), (ushort)(IsClient ? myFloor : hostFloorCounter), sessionEpoch, wireSessionId, localBinding); }
        private SendResult TrySendWorldPacketToPeer(byte[] data, PeerHandle target) { return TrySendTo(WrapWorldPacket(data), target); }
        private void SendWorldPacket(byte[] data, PeerHandle target) { TrySendWorldPacketToPeer(data, target); }
        private bool BroadcastWorldPacket(byte[] data)
        { foreach (Peer peer in new List<Peer>(peers.Values)) if (peer.assignedSlot > 0) SendWorldPacket(data, peer.handle); return true; }
        private void LogBoth(string text) { logs++; }
        private static int checks, failures;
        static partial void RunPlayerShotAdmissionTests();
        private static Collection collection;
        private static Gun gun;
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private static void Case(string name, Action body)
        {
#if PLAYER_SHOT_RECOVERY1077_DELTA
            if (name != "recovery1077-local-same-tuple-rejoin"
                && name != "recovery1077-capacity-multiple-scans") return;
#endif
            checks++;
            try { Reset(); body(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures++; Console.WriteLine((error is InvalidOperationException ? "FAIL " : "ERROR ") + name + " :: " + error.GetType().Name + ": " + error.Message); }
        }
        private static void Reset()
        {
            Time.unscaledTime = 10;
            StaticReferenceManager.AllProjectiles.Clear();
            PickupObjectDatabase.Instance.Objects.Clear();
            PickupObjectDatabase.onGet = null;
            collection = new Collection();
            gun = new Gun { PickupObjectId = 38 };
            Projectile prefab = new Projectile { name = "round", PossibleSourceGun = gun };
            prefab.sprite.Collection = collection;
            gun.DefaultModule.projectiles.Add(prefab);
            PickupObjectDatabase.Instance.Objects.Add(gun);
            GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentGun = gun };
            Instance = null;
        }
        private static Peer Member(int slot, uint binding)
        { return new Peer { assignedSlot = slot, originBinding = binding, handle = new PeerHandle(100 + slot) }; }
        private static EtgMultiplayerPlugin Client(int slot)
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { IsClient = true, mySlot = (byte)slot, localBinding = (uint)(10 + slot) };
            for (int i = 0; i < 4; i++) if (i != slot) { Peer peer = Member(i, (uint)(10 + i)); p.remotePlayers[i] = peer; p.peers[peer.handle] = peer; }
            return p;
        }
        private static EtgMultiplayerPlugin Host()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin { hosting = true, localBinding = 10 };
            for (int i = 1; i < 4; i++) { Peer peer = Member(i, (uint)(10 + i)); p.peers[peer.handle] = peer; p.remotePlayers[i] = peer; }
            return p;
        }
        private static EtgMultiplayerPlugin SeparateClient(bool unbound)
        {
            EtgMultiplayerPlugin p = Client(1);
            Peer physical = Member(0, unbound ? 0u : 10u);
            physical.participantId = unbound ? Guid.Empty : p.remotePlayers[0].participantId;
            p.peers[p.manualPeer] = physical;
            return p;
        }
        private static Projectile Shot(float x)
        {
            Projectile shot = new Projectile { name = "round", Owner = GameManager.Instance.PrimaryPlayer, PossibleSourceGun = gun };
            shot.sprite.Collection = collection;
            shot.sprite.transform.position = new Vector3(x, 3, 4);
            return shot;
        }
        private Projectile Capture(float x)
        { Projectile shot = Shot(x); CaptureLocalPlayerShot(shot); return shot; }
        private void Step(float dt = 0.051f)
        { Time.unscaledTime += dt; TickPlayerShots(dt); CheckSendCallbacks(); }
        private static byte[] Inner(byte[] wrapped)
        {
#if SHOT_LAYOUT_380
            if ((wrapped[WorldEnvelopeSize + 6] & 0x80) != 0 && wrapped[WorldEnvelopeSize + 4] == MsgPlayerShots)
            {
                Require(ShotRecordLayout.IsComplete(wrapped, MsgPlayerShots), "Invalid short shot datagram");
                return ShotRecordLayout.Expand(wrapped, MsgPlayerShots);
            }
#endif
            byte[] inner = new byte[wrapped.Length - WorldEnvelopeSize]; Array.Copy(wrapped, WorldEnvelopeSize, inner, 0, inner.Length); return inner;
        }
        private static int Frames(List<Transmission> values)
        { int total = 0; foreach (Transmission value in values) if (value.data[WorldEnvelopeSize + 4] == MsgPlayerShots) total += Inner(value.data)[6]; return total; }
        private static HashSet<uint> Ids(List<Transmission> values, byte type)
        {
            HashSet<uint> ids = new HashSet<uint>();
            foreach (Transmission value in values)
            {
                byte[] packet = Inner(value.data);
                if (packet[4] != type) continue;
                for (int i = 0; i < packet[6]; i++) ids.Add(BitConverter.ToUInt32(packet, PlayerShotHeaderSize + i * (type == MsgPlayerShots ? PlayerShotRecordSize : 4)));
            }
            return ids;
        }
        private static byte[] Packet(EtgMultiplayerPlugin sender, uint id = 1)
        {
            Projectile projectile = sender.Capture(2);
            sender.nextPlayerShotId = Math.Max(sender.nextPlayerShotId, id);
            sender.Step();
            foreach (Transmission value in sender.sent) if (value.data[WorldEnvelopeSize + 4] == MsgPlayerShots) return Inner(value.data);
            throw new InvalidOperationException("No actual producer frame.");
        }
        private static void Relay(EtgMultiplayerPlugin host, byte[] data, int slot = 1)
        {
            host.currentEnvelopeBinding = (uint)(10 + slot);
            host.RelayPlayerShotPacket(data, new PeerHandle(100 + slot), data[4] == MsgPlayerShotEnds);
        }
        private static bool CounterIncreased(EtgMultiplayerPlugin p, string name)
        { FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic); return field != null && Convert.ToInt64(field.GetValue(p)) > 0; }
        private static byte[] Terminal(byte[] frame, uint sequence)
        {
            byte[] packet = new byte[PlayerShotHeaderSize + 4];
            Array.Copy(frame, packet, PlayerShotHeaderSize);
            packet[4] = MsgPlayerShotEnds; packet[6] = 1;
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            Array.Copy(frame, PlayerShotHeaderSize, packet, PlayerShotHeaderSize, 4);
            return packet;
        }

        private static void CheckSeparatedHostRetirement(string changed)
        {
            EtgMultiplayerPlugin p = SeparateClient(true); p.Capture(2); p.Step();
            Require(Frames(p.sent) == 1, "Separated host control failed before retirement.");
            p.sent.Clear();
            Peer physical = p.peers[p.manualPeer], identity = p.remotePlayers[0];
            if (changed == "identity-binding") identity.originBinding++;
            if (changed == "identity-participant") identity.participantId = Guid.NewGuid();
            if (changed == "identity-object")
            {
                Peer replacement = Member(0, identity.originBinding);
                replacement.participantId = identity.participantId;
                p.remotePlayers[0] = replacement;
            }
            if (changed == "physical-generation") physical.connectionGeneration++;
            if (changed == "physical-participant") physical.participantId = Guid.NewGuid();
            if (changed == "physical-handle") physical.handle = new PeerHandle(999);
            if (changed == "physical-object")
            {
                Peer replacement = Member(0, physical.originBinding);
                replacement.participantId = physical.participantId;
                p.peers[p.manualPeer] = replacement;
            }
            p.Step();
            Require(p.sent.Count == 0, "Retired host metadata inherited already captured work.");
        }

        private void AssertProductionBalance(bool drained)
        {
            var pool = productionPool;
            Require(pool.freeProduction.Count + pool.productionReserved + playerShotProduction.Count + pool.detachedEntries
                == PlayerShotProductionCapacity, "physical entry conservation");
            Require(pool.freeLocalShots.Count + pool.reservedLocals + playerShotLocalReserved + pool.detachedLocals
                == PlayerShotLocalCapacity, "physical local conservation");
            if (playerShotProductionActive || playerShotCaptureActive) return;
            Require(pool.productionReserved == 0 && pool.reservedLocals == 0 && pool.detachedEntries == 0
                && pool.detachedLocals == 0 && playerShotWindowScratch.Count == 0 && playerShotBatchScratch.Count == 0
                && playerShotEndScratch.Count == 0 && playerShotLocalScratch.Count == 0, "pins or scratch survived tick");
            for (int i = 0; i < playerShotTargetScratch.Length; i++)
                Require(playerShotTargetScratch[i].destination == null && playerShotTargetScratch[i].entry.entry == null,
                    "send ticket held a reference");
            for (int i = 0; i < playerShotPreviousBatchEntries.Length; i++)
                Require(playerShotPreviousBatchEntries[i].entry == null, "fanout cache retained a ticket");
            int live = 0, locals = 0;
            PlayerShotProductionEntry prev = null;
            for (var e = playerShotProductionHead; e != null; e = e.orderNext)
            {
                Require(++live <= playerShotProduction.Count && e.orderPrev == prev && e.pins == 0 && e.Ticket.Matches(this),
                    "order/pin/dictionary mismatch");
                if (e.local != null)
                {
                    locals++;
                    Require(e.local.productionLease == e.lease && e.lease != 0, "pair lease mismatch");
                }
                prev = e;
            }
            Require(live == playerShotProduction.Count && prev == playerShotProductionTail && locals == playerShotLocalReserved,
                "unreachable entry");
            if (!drained) return;
            Require(live == 0 && playerShotProductionCursor == null && localPlayerShots.Count == 0
                && pendingPlayerShotEnds.Count == 0 && pendingPlayerShotReplays.Count == 0
                && (playerShotProductionContext == null || playerShotProductionContext.replayEntries.Count == 0)
                && queuedPlayerShotCaptures.Count == 0 && playerShotCaptureCandidates.Count == 0, "incomplete drain");
            var seen = new HashSet<PlayerShotProductionEntry>();
            var pairs = new HashSet<PlayerShot>();
            foreach (var free in pool.freeProduction)
                Require(seen.Add(free) && free.pins == 0 && free.life == PlayerShotProductionEntry.ProductionLife.Free
                    && free.lease == 0 && free.local == null && free.TargetCount == 0 && !free.hasRecord, "duplicate or dirty return");
            foreach (var pair in pool.freeLocalShots)
                Require(pairs.Add(pair) && pair.productionLease == 0 && pair.frame.projectile == null && pair.ownerLease == null,
                    "duplicate or dirty pair");
        }

        private static byte[] WavePacket(byte[] seed, uint id, int count, uint sequence, int floor, bool end, float x)
        {
            int stride = end ? 4 : PlayerShotRecordSize;
            var packet = new byte[PlayerShotHeaderSize + count * stride];
            Array.Copy(seed, packet, PlayerShotHeaderSize);
            packet[4] = end ? MsgPlayerShotEnds : MsgPlayerShots;
            packet[6] = (byte)count;
            ProjectileWire.WriteUInt32(packet, 8, sequence);
            ProjectileWire.WriteUInt32(packet, 12, (uint)floor);
            ProjectileWire.WriteUInt32(packet, 20, SourceMillisNow());
            for (int i = 0; i < count; i++)
            {
                int at = PlayerShotHeaderSize + i * stride;
                if (!end)
                {
                    Array.Copy(seed, PlayerShotHeaderSize, packet, at, stride);
                    ProjectileWire.WriteSingle(packet, at + 12, x);
                }
                ProjectileWire.WriteUInt32(packet, at, id + (uint)i);
            }
            return packet;
        }

        private static void PoolStress()
        {
            var seed = Packet(Client(1));
            var p = Host();
            int admitted = 0, cancelled = 0, failuresInjected = 0;
            uint sequence = 10;
            for (int wave = 0; wave < 100; wave++)
            {
                if (wave > 0 && wave % 10 == 0)
                {
                    p.ClearPlayerShotState();
                    p.hostFloorCounter++;
                    if (wave % 20 == 0) { p.sessionEpoch++; p.wireSessionId = Guid.NewGuid(); }
                    var next = Member(3, 13);
                    next.connectionGeneration = (uint)(wave + 1);
                    p.peers[next.handle] = p.remotePlayers[3] = next;
                }
                Time.unscaledTime += 0.051f;
                int priorWatches = p.watches;
                var projectiles = new Projectile[50];
                for (int i = 0; i < 50; i++) projectiles[i] = p.Capture(i + 1);
                Require(p.watches - priorWatches == 50 && p.playerShotCaptureRemaining == PlayerShotCaptureBudget - 50,
                    "capture interval exceeded");
                uint firstId = (uint)(wave % 10 * 50 + 1);
                for (int i = 0; i < 50; i += 20)
                    Relay(p, WavePacket(seed, firstId + (uint)i, Math.Min(20, 50 - i), sequence++, p.hostFloorCounter, false, 2));
                Require(p.playerShotProduction.Count == 100 && p.playerShotLocalReserved == 50, "partial wave admission");
                admitted += 100;
                int tick = 0;
                bool injected = false, reset = false;
                p.sendResultForTarget = delegate(PeerHandle h) {
                    bool end = p.playerShotTargetScratch[0].ending;
                    if (h.id == 103 && (end ? tick < 30 : tick < 2)) return SendResult.WouldBlock;
                    return SendResult.Sent;
                };
                p.onSend = delegate {
                    p.AssertProductionBalance(false);
                    int prior = p.attempts.Count;
                    p.TickPlayerShotProduction(0f);
                    Require(prior == p.attempts.Count && p.playerShotWindowScratch.Count <= 256, "recursive send or oversized window");
                    if (!injected && tick == 0 && wave % 5 == 0)
                    {
                        injected = true;
                        failuresInjected++;
                        throw new InjectedSendFailure();
                    }
                    if (tick == 6 && wave % 20 == 19 && !reset)
                    {
                        reset = true;
                        cancelled += p.playerShotProduction.Count;
                        p.ClearPlayerShotState();
                        p.AssertProductionBalance(false);
                    }
                };
                for (; tick < 75 && p.playerShotProduction.Count != 0; tick++)
                {
                    Time.unscaledTime += 0.051f;
                    if (tick == 1)
                    {
                        foreach (var projectile in projectiles) projectile.sprite.transform.position = new Vector3(9f, 3, 4);
                        for (int i = 0; i < 50; i += 20)
                            Relay(p, WavePacket(seed, firstId + (uint)i, Math.Min(20, 50 - i), sequence++, p.hostFloorCounter, false, 9));
                    }
                    p.remotePlayers[2].transportRecoveryPending = tick == 4;
                    if (tick == 5)
                    {
                        foreach (var projectile in projectiles) p.ForgetLocalPlayerShot(projectile);
                        Relay(p, WavePacket(seed, firstId, 50, sequence++, p.hostFloorCounter, true, 0));
                    }
                    p.attempts.Clear();
                    p.sent.Clear();
                    int injectedBefore = failuresInjected;
                    long failuresBefore = p.playerShotProductionSendFailures;
                    p.TickPlayerShotProduction(0.051f);
                    p.CheckSendCallbacks();
                    Require(p.attempts.Count <= 12 && p.playerShotProductionSendFailures - failuresBefore == failuresInjected - injectedBefore,
                        "datagram budget or unexpected transport failure");
                    foreach (var transmission in p.attempts)
                    {
                        byte[] inner = Inner(transmission.data);
                        bool end = inner[4] == MsgPlayerShotEnds;
                        int count = inner[4] == MsgPlayerShots ? inner[6] & 127 : inner[6];
                        Require(count > 0 && count <= (end ? 240 : 20) && transmission.target.id != 100 + inner[5]
                            && BitConverter.ToInt32(inner, 12) == p.hostFloorCounter, "wrong recipient, generation or packet size");
                        if (!end && tick >= 2 && transmission.target.id == 103)
                            Require(BitConverter.ToSingle(inner, PlayerShotHeaderSize + 12) == 9f, "blocked pose was not replaced");
                    }
                    foreach (var e in p.playerShotProduction.Values)
                        for (int i = 0; i < e.TargetCount; i++)
                        {
                            var d = e.GetTarget(i);
                            if (d.slot != 3) continue;
                            if (tick < 2) Require(!d.birthSent && d.sentVersion == 0, "blocked birth credited");
                            if (tick < 30) Require(!d.endSent && d.firstEndAt == 0, "blocked first end started repeat window");
                        }
                    if (!reset && tick == 29) Require(p.playerShotProduction.Count == 100, "blocked ends expired");
                    p.AssertProductionBalance(false);
                }
                p.onSend = null;
                p.sendResultForTarget = null;
                p.AssertProductionBalance(true);
            }
            Require(admitted == 10000 && failuresInjected == 20 && cancelled == 500, "stress coverage changed");
            Console.WriteLine("POOL_STRESS admitted={0} cancelled={1} drained={2} freeEntries={3} freePairs={4}",
                admitted, cancelled, admitted - cancelled, p.productionPool.freeProduction.Count, p.productionPool.freeLocalShots.Count);
        }

        public static int Main()
        {
#if PLAYER_SHOT_RECOVERY1077
            return RunPlayerShotRecoveryTests();
#else
            Case("control-complete-producer-envelope", delegate {
                EtgMultiplayerPlugin p = Client(1); byte[] frame = Packet(p);
                Require(IsCompletePlayerShotPacket(frame, false) && frame[5] == 1 && BitConverter.ToUInt32(frame, 16) == 11
                    && frame.Length == 76 && BitConverter.ToSingle(frame, 36) == 2, "Wrong complete frame.");
                WireEnvelope envelope; string error;
                Require(EnvelopeCodec.TryRead(p.sent[0].data, p.sent[0].data.Length, out envelope, out error)
                    && envelope.Floor == 4 && envelope.OriginBindingId == 11, "Wrong envelope identity.");
            });
            Case("control-reliable-policy-retained", delegate {
                TransportOpcodePolicy frames, ends;
#if SHOT_STATE_DELIVERY
                Require(EtgMultiplayerTransportPolicy.TryGet(0x77, out frames) && EtgMultiplayerTransportPolicy.TryGet(0x78, out ends)
                    && frames.Delivery == DeliveryKind.UnreliableNoDelay && frames.Channel == ChannelId.State
                    && ends.Delivery == DeliveryKind.ReliableNoNagle && ends.Channel == ChannelId.Event, "Shot delivery policy changed.");
#else
                Require(EtgMultiplayerTransportPolicy.TryGet(0x77, out frames) && EtgMultiplayerTransportPolicy.TryGet(0x78, out ends)
                    && frames.Delivery == DeliveryKind.ReliableNoNagle && ends.Delivery == DeliveryKind.ReliableNoNagle
                    && frames.Channel == ChannelId.Event && ends.Channel == ChannelId.Event, "Reliability policy changed.");
#endif
            });
            Case("capture-burst-coalesces-before-send", delegate {
                EtgMultiplayerPlugin p = Client(1); for (int i = 0; i < 300; i++) p.Capture(i);
                Require(p.attempts.Count <= 12, "Native capture emitted an unbounded packet burst.");
                p.Step(); Require(p.attempts.Count <= 12 && Frames(p.sent) > 0, "Capture and tick exceeded the shared send budget.");
            });
            Case("host-fanout-counts-datagrams", delegate {
                EtgMultiplayerPlugin p = Host(); for (int i = 0; i < 180; i++) p.Capture(i);
                p.Step(); Require(p.attempts.Count <= 12 && p.sent.Count > 0, "Fanout counted batches instead of actual target sends.");
            });
            Case("capture-native-admission-budget", delegate {
                EtgMultiplayerPlugin p = Client(1); for (int i = 0; i < 900; i++) p.Capture(i);
                Require(p.watches <= 128, "Native capture work was not bounded before the next production tick.");
            });
            Case("live-admission-capacity", delegate {
                EtgMultiplayerPlugin p = Client(1); for (int i = 0; i < 1600; i++) p.Capture(i);
                for (int i = 0; i < 20; i++) p.Step();
                Require(p.localPlayerShots.Count <= 1024, "Local shot table exceeded its reserved terminal-work capacity.");
            });
            Case("failed-send-not-counted", delegate {
                EtgMultiplayerPlugin p = Client(1); p.sendResult = SendResult.WouldBlock; p.Capture(2); p.Step();
                Require(p.attempts.Count > 0 && p.playerShotFramesSent == 0, "Rejected SDK admission counted as a sent frame.");
            });
            Case("latest-pose-replaces-blocked-pose", delegate {
                EtgMultiplayerPlugin p = Client(1); p.sendResult = SendResult.WouldBlock; Projectile shot = p.Capture(2);
                for (int i = 0; i < 8; i++) { shot.sprite.transform.position = new Vector3(10 + i, 3, 4); p.Step(); }
                p.sendResult = SendResult.Sent; shot.sprite.transform.position = new Vector3(99, 3, 4); p.Step();
                Require(p.sent.Count > 0, "No current pose after backpressure.");
                foreach (Transmission item in p.sent) if (item.data[40] == MsgPlayerShots)
                    Require(BitConverter.ToSingle(item.data, WorldEnvelopeSize + PlayerShotHeaderSize + 12) == 99, "An older queued pose escaped coalescing.");
            });
            Case("short-shot-volley-birth-before-end", delegate {
                EtgMultiplayerPlugin p = Client(1); List<Projectile> shots = new List<Projectile>();
                for (int i = 0; i < 40; i++) shots.Add(p.Capture(i));
                foreach (Projectile shot in shots) p.ForgetLocalPlayerShot(shot);
                p.Step();
                Require(Ids(p.sent, MsgPlayerShots).Count == 40 && Ids(p.sent, MsgPlayerShotEnds).Count == 0, "A short volley lost births or ended before its replay window.");
                for (int i = 0; i < 6; i++) p.Step();
                Require(Ids(p.sent, MsgPlayerShotEnds).Count == 40, "Short volley terminal work was lost.");
            });
            Case("short-shot-replay-budget", delegate {
                EtgMultiplayerPlugin p = Client(1); for (int i = 0; i < 40; i++) p.ForgetLocalPlayerShot(p.Capture(i));
                p.attempts.Clear(); p.Step();
                Require(p.attempts.Count <= 12 && Frames(p.sent) >= 40, "Replays emitted one unbounded packet per shot.");
            });
            Case("outbound-end-count-uses-all-eight-bits", delegate {
                foreach (int expected in new int[] { 127, 128, 240 })
                {
                    var p = Client(1);
                    for (int i = 0; i < expected; i++)
                    {
                        if (i == PlayerShotCaptureBudget) Time.unscaledTime += 0.051f;
                        p.ForgetLocalPlayerShot(p.Capture(i + 1));
                    }
                    p.Step(PlayerShotReplayWindow + 0.051f);
                    Require(p.sent.Count == 1 && p.playerShotEndsSent == expected, "Unexpected end batch fanout.");
                    byte[] data = Inner(p.sent[0].data);
                    Require(IsCompletePlayerShotPacket(data, true) && data[6] == expected
                        && data.Length == PlayerShotHeaderSize + 4 * expected, "Invalid end count or length.");
                    for (int i = 0; i < expected; i++)
                        Require(BitConverter.ToUInt32(data, PlayerShotHeaderSize + i * 4) == i + 1u, "Wrong outbound end ID.");
                }
            });
            Case("blocked-terminal-survives-one-second", delegate {
                EtgMultiplayerPlugin p = Client(1); Projectile shot = p.Capture(2); p.Step(); uint id = p.localPlayerShots[shot].frame.id;
                p.sendResult = SendResult.WouldBlock; p.ForgetLocalPlayerShot(shot);
                for (int i = 0; i < 35; i++) p.Step();
                p.sendResult = SendResult.Sent; p.sent.Clear(); for (int i = 0; i < 4; i++) p.Step();
                Require(Ids(p.sent, MsgPlayerShotEnds).Contains(id), "A terminal packet expired before transport accepted it.");
            });
            Case("failed-terminal-not-counted", delegate {
                EtgMultiplayerPlugin p = Client(1); Projectile shot = p.Capture(2); p.Step(); p.sendResult = SendResult.NotConnected;
                p.ForgetLocalPlayerShot(shot); for (int i = 0; i < 8; i++) p.Step();
                Require(p.playerShotEndsSent == 0, "Failed end admission counted as terminal delivery.");
            });
            Case("id-exhaustion-does-not-wrap", delegate {
                EtgMultiplayerPlugin p = Client(1); p.nextPlayerShotId = uint.MaxValue - 1; p.Capture(2); p.Capture(3); p.Step();
                HashSet<uint> ids = Ids(p.sent, MsgPlayerShots);
                Require(ids.Count == 1 && ids.Contains(uint.MaxValue) && !ids.Contains(1), "Shot IDs wrapped within one owner namespace.");
            });
            Case("id-exhaustion-survives-state-clear", delegate {
                EtgMultiplayerPlugin p = Client(1); p.nextPlayerShotId = uint.MaxValue - 1; p.Capture(2); p.Step();
                p.ClearPlayerShotState(); p.sent.Clear(); p.Capture(3); p.Step();
                Require(Ids(p.sent, MsgPlayerShots).Count == 0, "A same-namespace clear reopened exhausted IDs.");
            });
            Case("id-new-floor-new-namespace", delegate {
                EtgMultiplayerPlugin p = Client(1); p.nextPlayerShotId = uint.MaxValue; p.Capture(2); p.myFloor++;
                p.ClearPlayerShotState(); p.sent.Clear(); p.Capture(3); p.Step();
                Require(Ids(p.sent, MsgPlayerShots).Count == 1 && !Ids(p.sent, MsgPlayerShots).Contains(0), "A new floor could not admit a new namespace.");
            });
            Case("packet-sequence-wrap-control", delegate {
                EtgMultiplayerPlugin p = Client(1); p.playerShotSequence = uint.MaxValue; byte[] packet = Packet(p);
                Require(BitConverter.ToUInt32(packet, 8) != 0 && IsCompletePlayerShotPacket(packet, false), "Packet serial wrap emitted zero.");
            });
            Case("callback-native-watch-retirement", delegate {
                EtgMultiplayerPlugin p = Client(1); p.onWatch = delegate { p.ClearPlayerShotState(); }; p.Capture(2);
                Require(p.sent.Count == 0 && p.localPlayerShots.Count == 0, "A retired capture escaped its native callback.");
            });
            Case("callback-resource-floor-retirement", delegate {
                EtgMultiplayerPlugin p = Client(1); PickupObjectDatabase.onGet = delegate { p.myFloor++; PickupObjectDatabase.onGet = null; };
                p.Capture(2); p.Step();
                Require(p.sent.Count == 0 && p.localPlayerShots.Count == 0, "A descriptor callback recaptured an old projectile in a new floor.");
            });
            Case("callback-player-replacement", delegate {
                EtgMultiplayerPlugin p = Client(1); p.onWatch = delegate { GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentGun = gun }; };
                p.Capture(2); p.Step(); Require(p.sent.Count == 0, "An old player's capture survived primary-player replacement.");
            });
            Case("callback-send-retirement-stops-batch", delegate {
                EtgMultiplayerPlugin p = Host(); for (int i = 0; i < 40; i++) p.Capture(i);
                p.attempts.Clear(); p.sent.Clear(); p.onSend = delegate { p.ClearPlayerShotState(); }; p.Step();
                Require(p.attempts.Count <= 1, "A send callback retired the producer but fanout continued.");
            });
            Case("callback-send-reentry-budget", delegate {
                EtgMultiplayerPlugin p = Client(1); for (int i = 0; i < 100; i++) p.Capture(i); bool called = false;
                p.attempts.Clear(); p.onSend = delegate { if (called) return; called = true; p.TickPlayerShots(1); };
                p.Step(); Require(called && p.attempts.Count <= 12, "Recursive tick obtained a new send budget or corrupted shared scratch.");
            });
            Case("callback-assertion-surfaces-after-tick", delegate {
                var p = Client(1);
                p.Capture(2);
                p.onSend = delegate { Require(false, "intentional callback assertion"); };
                bool surfaced = false;
                try { p.Step(); }
                catch (InvalidOperationException error)
                {
                    if (error.Message != "intentional callback assertion") throw;
                    surfaced = true;
                }
                Require(surfaced && p.playerShotProductionSendFailures == 1 && !p.playerShotProductionActive,
                    "Callback assertion was swallowed or escaped before cleanup.");
            });
            Case("callback-send-exception-isolated", delegate {
                var p = Client(1);
                p.Capture(2);
                p.onSend = delegate { throw new InjectedSendFailure(); };
                p.Step();
                Require(p.playerShotProductionSendFailures == 1, "Expected exactly one injected SDK failure.");
                p.onSend = null; p.sent.Clear(); p.Step();
                Require(p.sent.Count > 0 && p.playerShotProductionSendFailures == 1, "A transport exception stranded the producer.");
            });
            Case("capture-client-host-admission", delegate {
                EtgMultiplayerPlugin p = Client(1); p.peers.Remove(p.manualPeer); p.Capture(2); p.Step();
                Require(p.sent.Count == 0 && p.localPlayerShots.Count == 0, "A client without an accepted host emitted player shots.");
            });
            Case("capture-client-transport-admission", delegate {
                EtgMultiplayerPlugin p = Client(1); p.clientTransportReady = false; p.Capture(2); p.Step();
                Require(p.sent.Count == 0, "A transport-inadmissible client emitted player shots.");
            });
            Case("client-separated-host-identity", delegate {
                EtgMultiplayerPlugin p = SeparateClient(false); p.Capture(2); p.Step();
                Require(!ReferenceEquals(p.peers[p.manualPeer], p.remotePlayers[0])
                    && p.watches == 1 && Frames(p.sent) == 1, "A distinct admitted host identity could not send.");
            });
            Case("client-unbound-physical-host", delegate {
                EtgMultiplayerPlugin p = SeparateClient(true); p.Capture(2); p.Step();
                Require(p.peers[p.manualPeer].originBinding == 0 && Frames(p.sent) == 1,
                    "Transport metadata was confused with the admitted host binding.");
            });
            Case("client-host-identity-not-admitted", delegate {
                EtgMultiplayerPlugin p = Client(1); p.remotePlayers[0].identityAdmitted = false; p.Capture(2); p.Step();
                Require(p.watches == 0 && p.sent.Count == 0, "A roster placeholder admitted local production.");
            });
            Case("client-separated-host-identity-binding", delegate { CheckSeparatedHostRetirement("identity-binding"); });
            Case("client-separated-host-identity-participant", delegate { CheckSeparatedHostRetirement("identity-participant"); });
            Case("client-separated-host-identity-object", delegate { CheckSeparatedHostRetirement("identity-object"); });
            Case("client-separated-host-physical-generation", delegate { CheckSeparatedHostRetirement("physical-generation"); });
            Case("client-separated-host-physical-participant", delegate { CheckSeparatedHostRetirement("physical-participant"); });
            Case("client-separated-host-physical-handle", delegate { CheckSeparatedHostRetirement("physical-handle"); });
            Case("client-separated-host-physical-object", delegate { CheckSeparatedHostRetirement("physical-object"); });
            Case("local-participant-retirement", delegate {
                EtgMultiplayerPlugin p = Client(1); Projectile shot = p.Capture(2); p.Step(); p.sent.Clear(); p.participantId = Guid.NewGuid(); p.Step();
                Require(p.sent.Count == 0 && !p.localPlayerShots.ContainsKey(shot), "An old participant's captured work was sent by a replacement.");
            });
            Case("target-generation-fence", delegate {
                EtgMultiplayerPlugin p = Host(); p.Capture(2); p.Step(); p.sent.Clear(); p.attempts.Clear(); p.peers[new PeerHandle(102)].connectionGeneration++;
                p.Step(); foreach (Transmission item in p.sent) Require(item.target.id != 102, "Old work reached a new transport generation.");
            });
            Case("target-binding-fence", delegate {
                EtgMultiplayerPlugin p = Host(); p.Capture(2); p.Step(); p.sent.Clear(); p.peers[new PeerHandle(102)].originBinding++;
                p.Step(); foreach (Transmission item in p.sent) Require(item.target.id != 102, "Old work reached a new origin binding.");
            });
            Case("target-exact-peer-fence", delegate {
                EtgMultiplayerPlugin p = Host(); p.Capture(2); p.Step(); p.sent.Clear(); Peer old = p.peers[new PeerHandle(102)];
                Peer replacement = Member(2, 12); replacement.participantId = old.participantId; p.peers[replacement.handle] = replacement;
                p.Step(); foreach (Transmission item in p.sent) Require(item.target.id != 102, "Old work reached a replacement peer instance.");
            });
            Case("target-recovery-pauses-not-drops", delegate {
                EtgMultiplayerPlugin p = Host(); p.Capture(2); p.Step();
                Require(p.sent.Exists(delegate(Transmission item) { return item.target.id == 102; }), "Recovery pause control did not send birth first.");
                p.sent.Clear(); p.peers[new PeerHandle(102)].recoveryRequired = true; p.Step();
                foreach (Transmission item in p.sent) Require(item.target.id != 102, "Recovery target received gameplay work.");
                p.sent.Clear(); p.peers[new PeerHandle(102)].recoveryRequired = false; p.Step();
                Require(p.sent.Exists(delegate(Transmission item) { return item.target.id == 102; }), "Same admitted target could not resume current work.");
            });
            Case("relay-burst-shares-send-budget", delegate {
                EtgMultiplayerPlugin sender = Client(1), host = Host(); byte[] packet = Packet(sender);
                for (int i = 0; i < 80; i++) { Array.Copy(BitConverter.GetBytes((uint)(10 + i)), 0, packet, 8, 4); Relay(host, packet); }
                host.Step(); Require(host.attempts.Count <= 12 && host.sent.Count > 0, "Relay emitted one reliable fanout per inbound pose.");
            });
            Case("relay-coalesces-latest-pose", delegate {
                EtgMultiplayerPlugin sender = Client(1), host = Host(); byte[] packet = Packet(sender); host.sendResult = SendResult.WouldBlock;
                for (int i = 0; i < 8; i++) { Array.Copy(BitConverter.GetBytes((uint)(10 + i)), 0, packet, 8, 4); Array.Copy(BitConverter.GetBytes((float)i), 0, packet, 36, 4); Relay(host, packet); }
                host.sendResult = SendResult.Sent; host.Step();
                Require(host.sent.Count > 0, "The latest relay was discarded after SDK backpressure.");
                foreach (Transmission item in host.sent) Require(BitConverter.ToSingle(item.data, WorldEnvelopeSize + 36) == 7, "Relay sent an obsolete pose.");
            });
            Case("relay-queued-age-exclusive", delegate {
                EtgMultiplayerPlugin sender = Client(1), host = Host(); byte[] packet = Packet(sender); host.sendResult = SendResult.WouldBlock; Relay(host, packet);
                host.Step(0.75f); host.sendResult = SendResult.Sent; host.Step();
                Require(host.sent.Count == 0 && CounterIncreased(host, "playerShotProductionExpired"), "Expired relay work was not explicitly retired.");
            });
            Case("relay-queued-clock-rewind", delegate {
                EtgMultiplayerPlugin sender = Client(1), host = Host(); byte[] packet = Packet(sender); host.sendResult = SendResult.WouldBlock; Relay(host, packet);
                Time.unscaledTime -= 1; host.sendResult = SendResult.Sent; host.TickPlayerShots(0.1f);
                Require(host.sent.Count == 0 && CounterIncreased(host, "playerShotProductionExpired"), "A queued future-dated pose survived clock rewind.");
            });
            Case("relay-owner-generation-retirement", delegate {
                EtgMultiplayerPlugin sender = Client(1), host = Host(); byte[] packet = Packet(sender); host.sendResult = SendResult.WouldBlock; Relay(host, packet);
                host.peers[new PeerHandle(101)].connectionGeneration++; host.sendResult = SendResult.Sent; host.Step();
                Require(host.sent.Count == 0, "Queued relay inherited another owner transport generation.");
            });
            Case("relay-origin-preserved", delegate {
                EtgMultiplayerPlugin sender = Client(1), host = Host(); Relay(host, Packet(sender)); host.Step();
                Require(host.sent.Count > 0, "Relay did not run.");
                foreach (Transmission item in host.sent) {
                    WireEnvelope envelope; string error;
                    Require(EnvelopeCodec.TryRead(item.data, item.data.Length, out envelope, out error) && envelope.OriginBindingId == 11
                        && item.target.id != 101 && Inner(item.data)[5] == 1, "Relay replaced the originating identity.");
                }
            });
            Case("relay-source-packet-is-copied", delegate {
                EtgMultiplayerPlugin sender = Client(1), host = Host(); byte[] packet = Packet(sender); Relay(host, packet);
                Array.Clear(packet, 0, packet.Length); host.Step();
                Require(host.sent.Count > 0 && IsCompletePlayerShotPacket(Inner(host.sent[0].data), false), "Queued relay borrowed mutable transport storage.");
            });
            Case("gameover-stops-capture-and-tick", delegate {
                EtgMultiplayerPlugin p = Client(1); p.gameOverRequested = true; p.Capture(2); p.Step();
                Require(p.sent.Count == 0 && p.localPlayerShots.Count == 0, "Game-over capture bypassed the stop gate.");
            });
            Case("offline-does-not-touch-native-projectile", delegate {
                EtgMultiplayerPlugin p = Client(1); p.sessionStarted = false; Projectile shot = Shot(2); p.CaptureLocalPlayerShot(shot); p.Step();
                Require(p.sent.Count == 0 && !shot.SkipDistanceElapsedCheck, "Offline capture altered native behavior.");
            });
            Case("beam-channel-remains-separate", delegate {
                EtgMultiplayerPlugin p = Client(1); Projectile shot = Shot(2); shot.beam = true; p.CaptureLocalPlayerShot(shot); p.Step();
                Require(p.sent.Count == 0 && p.localPlayerShots.Count == 0, "Beam leaked into sprite-shot production.");
            });
            Case("deferred-work-fairness", delegate {
                EtgMultiplayerPlugin p = Client(1); for (int i = 0; i < 500; i++) p.Capture(i);
                for (int i = 0; i < 20; i++) { int before = p.attempts.Count; p.Step(); Require(p.attempts.Count - before <= 12, "A fair pass exceeded the packet budget."); }
                Require(Ids(p.sent, MsgPlayerShots).Count == 500, "Bounded production starved later admitted shots.");
            });
            Case("same-clock-does-not-refill-send-budget", delegate {
                EtgMultiplayerPlugin p = Host(); for (int i = 0; i < 300; i++) p.Capture(i);
                p.Step(); int before = p.attempts.Count;
                for (int i = 0; i < 20; i++) p.TickPlayerShots(1);
                Require(before > 0 && p.attempts.Count == before, "Repeated ticks minted send work without elapsed clock time.");
            });
            Case("capture-cannot-reset-send-clock", delegate {
                EtgMultiplayerPlugin p = Host(); for (int i = 0; i < 120; i++) p.Capture(i);
                p.Step(); int before = p.attempts.Count; p.Capture(500); p.TickPlayerShots(0);
                Require(p.attempts.Count == before, "A capture bypassed the producer interval.");
            });
            Case("host-fanout-fairness-under-load", delegate {
                EtgMultiplayerPlugin p = Host();
                for (int i = 0; i < 1024; i++) { if (i % 128 == 0) Time.unscaledTime += 0.06f; p.Capture(i); }
                for (int i = 0; i < 60; i++) { int before = p.attempts.Count; p.Step(); Require(p.attempts.Count - before <= 12, "Fanout exceeded its datagram budget."); }
                for (int slot = 1; slot <= 3; slot++) {
                    int target = 100 + slot;
                    List<Transmission> packets = p.sent.FindAll(delegate(Transmission item) { return item.target.id == target; });
                    Require(Ids(packets, MsgPlayerShots).Count == 1024, "A continuously updated prefix starved later shots at target " + target + ".");
                }
            });
            Case("invalid-clock-does-not-admit-native-work", delegate {
                EtgMultiplayerPlugin p = Client(1); Time.unscaledTime = float.NaN; p.Capture(2); p.TickPlayerShots(1);
                Require(p.watches == 0 && p.attempts.Count == 0, "A nonfinite clock admitted native or transport work.");
            });
            Case("duplicate-relay-cannot-refresh-queue-age", delegate {
                EtgMultiplayerPlugin sender = Client(1), host = Host(); byte[] packet = Packet(sender);
                Relay(host, packet); Time.unscaledTime += 0.6f; Relay(host, packet); host.Step(0.151f);
                Require(host.sent.Count == 0 && CounterIncreased(host, "playerShotProductionExpired"), "An identical packet renewed queued pose age.");
            });
            Case("expired-relay-cannot-requeue-old-receive-time", delegate {
                EtgMultiplayerPlugin sender = Client(1), host = Host(); byte[] packet = Packet(sender);
                Relay(host, packet); host.Step(0.75f); Relay(host, packet); host.Step();
                Require(host.sent.Count == 0, "A duplicate revived a retired queue entry using a fresh enqueue timestamp.");
            });
            Case("relay-sequence-wrap-preserved", delegate {
                EtgMultiplayerPlugin sender = Client(1), host = Host(); byte[] packet = Packet(sender);
                Array.Copy(BitConverter.GetBytes(uint.MaxValue), 0, packet, 8, 4); Relay(host, packet);
                Array.Copy(BitConverter.GetBytes((uint)1), 0, packet, 8, 4);
                Array.Copy(BitConverter.GetBytes(77f), 0, packet, 36, 4); Relay(host, packet); host.Step();
                Require(host.sent.Count > 0, "Serial wrap suppressed a newer relayed pose.");
                foreach (Transmission item in host.sent) Require(BitConverter.ToUInt32(Inner(item.data), 8) == 1
                    && BitConverter.ToSingle(Inner(item.data), 36) == 77, "The relayed serial or payload changed.");
            });
            Case("relay-callback-owner-generation-fence", delegate {
                EtgMultiplayerPlugin sender = Client(1), host = Host(); byte[] packet = Packet(sender);
                PickupObjectDatabase.onGet = delegate { host.peers[new PeerHandle(101)].connectionGeneration++; PickupObjectDatabase.onGet = null; };
                Relay(host, packet); host.Step();
                Require(host.sent.Count == 0, "A native receive callback transferred a packet to a new owner generation.");
            });
            Case("relay-callback-owner-participant-fence", delegate {
                EtgMultiplayerPlugin sender = Client(1), host = Host(); byte[] packet = Packet(sender);
                PickupObjectDatabase.onGet = delegate { host.peers[new PeerHandle(101)].participantId = Guid.NewGuid(); PickupObjectDatabase.onGet = null; };
                Relay(host, packet); host.Step();
                Require(host.sent.Count == 0, "A native receive callback transferred a packet to a new participant.");
            });
            Case("local-invalid-frame-does-not-poison-batch", delegate {
                EtgMultiplayerPlugin p = Client(1); Projectile invalid = Shot(2); invalid.sprite.HeightOffGround = float.NaN;
                p.CaptureLocalPlayerShot(invalid); p.Capture(5); p.Step();
                Require(p.sent.Count > 0 && Ids(p.sent, MsgPlayerShots).Count == 1, "An invalid local frame was admitted beside valid work.");
                foreach (Transmission item in p.sent) Require(p.ValidatePlayerShotFrames(Inner(item.data), 1), "An invalid local pose poisoned a complete batch.");
            });
            Case("live-invalid-frame-emits-only-terminal", delegate {
                EtgMultiplayerPlugin p = Client(1); Projectile shot = p.Capture(2); p.Step();
                uint id = p.localPlayerShots[shot].frame.id; p.sent.Clear(); shot.sprite.scale.x = float.PositiveInfinity;
                for (int i = 0; i < 6; i++) p.Step();
                Require(Ids(p.sent, MsgPlayerShotEnds).Contains(id) && Ids(p.sent, MsgPlayerShots).Count == 0,
                    "A native-invalid live pose escaped instead of retiring its accepted visual.");
            });
            Case("watch-failure-releases-production-reservation", delegate {
                EtgMultiplayerPlugin p = Client(1); p.onWatch = delegate { throw new InvalidOperationException("fixture watch failure"); };
                p.Capture(2); p.onWatch = null; p.Capture(3); p.Step();
                Require(p.localPlayerShots.Count == 1 && Ids(p.sent, MsgPlayerShots).Count == 1, "A native hook failure stranded or sent partial capture state.");
            });
            Case("production-order-unlink-and-wrap", delegate {
                EtgMultiplayerPlugin p = Client(1);
                p.Capture(1); p.Capture(2); p.Capture(3);
                var first = p.playerShotProductionHead;
                var middle = first.orderNext;
                var last = p.playerShotProductionTail;
                Require(first.id < middle.id && middle.id < last.id && middle.orderNext == last, "Capture order changed.");
                p.playerShotProductionCursor = middle;
                p.RemovePlayerShotProduction(middle.Ticket);
                Require(first.orderNext == last && last.orderPrev == first && p.playerShotProductionCursor == last
                    && middle.orderPrev == null && middle.orderNext == null, "Middle removal lost the next scan.");
                p.RemovePlayerShotProduction(last.Ticket);
                Require(p.playerShotProductionCursor == first && first.orderNext == null && p.playerShotProductionTail == first,
                    "Tail removal did not wrap.");
                p.RemovePlayerShotProduction(first.Ticket);
                Require(p.playerShotProductionHead == null && p.playerShotProductionTail == null && p.playerShotProductionCursor == null,
                    "Singleton removal left a stale cursor.");
                p.Capture(4); p.Capture(5);
                p.RemovePlayerShotProduction(p.playerShotProductionHead.Ticket);
                Require(p.playerShotProductionHead == p.playerShotProductionTail && p.playerShotProductionHead.orderPrev == null,
                    "Head removal retained a predecessor.");
                p.ClearPlayerShotProduction();
                Require(p.playerShotProductionHead == null && p.playerShotProductionTail == null && p.playerShotProduction.Count == 0,
                    "Clear retained production order.");
            });
            Case("retired-order-storage-is-bounded", delegate {
                EtgMultiplayerPlugin p = Client(1); p.onWatch = delegate { throw new InvalidOperationException("fixture watch failure"); };
                for (int i = 0; i < 4300; i++) { Time.unscaledTime += 0.06f; p.Capture(i); }
                Require(p.playerShotProduction.Count == 0 && p.localPlayerShots.Count == 0
                    && p.playerShotProductionHead == null && p.playerShotProductionTail == null && p.playerShotProductionCursor == null,
                    "Detached native captures accumulated unbounded scheduler storage.");
            });
            Case("local-capture-recovery-barrier", delegate {
                EtgMultiplayerPlugin p = Client(1); p.ClientRecoveryBlocked = true; p.Capture(2); p.Step();
                Require(p.watches == 0 && p.sent.Count == 0, "Local recovery admitted new native capture work.");
                p = Client(1); p.Capture(3); bool called = false;
                p.attempts.Clear(); p.onSend = delegate { called = true; p.ClientRecoveryBlocked = true; };
                p.Step();
                Require(called && p.attempts.Count == 1, "Recovery in the SDK callback did not stop the active batch.");
                FieldInfo production = typeof(EtgMultiplayerPlugin).GetField("playerShotProduction",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                if (production != null)
                    foreach (DictionaryEntry pair in (IDictionary)production.GetValue(p))
                    {
                        Type type = pair.Value.GetType();
                        FieldInfo field = type.GetField("targets");
                        IList list = field == null ? null : (IList)field.GetValue(pair.Value);
                        int count = list != null ? list.Count : (int)type.GetProperty("TargetCount").GetValue(pair.Value, null);
                        for (int i = 0; i < count; i++)
                        {
                            object target = list != null ? list[i] : type.GetMethod("GetTarget").Invoke(pair.Value, new object[] { i });
                            Require(!(bool)target.GetType().GetField("birthSent").GetValue(target),
                                "Recovery-retired work accepted an SDK completion into its old target receipt.");
                        }
                    }
            });
            Case("target-handle-fence", delegate {
                EtgMultiplayerPlugin p = Host(); p.Capture(2); p.Step(); p.sent.Clear();
                Peer peer = p.peers[new PeerHandle(102)]; peer.handle = new PeerHandle(999); p.peers[peer.handle] = peer;
                p.Step(); foreach (Transmission item in p.sent) Require(item.target.id != 102 && item.target.id != 999, "A captured target handle was retargeted.");
            });
            Case("target-participant-fence", delegate {
                EtgMultiplayerPlugin p = Host(); p.Capture(2); p.Step(); p.sent.Clear(); p.peers[new PeerHandle(102)].participantId = Guid.NewGuid();
                p.Step(); foreach (Transmission item in p.sent) Require(item.target.id != 102, "Old work reached a replaced participant.");
            });
            Case("target-slot-fence", delegate {
                EtgMultiplayerPlugin p = Host(); p.Capture(2); p.Step(); p.sent.Clear(); p.peers[new PeerHandle(102)].assignedSlot = 3;
                p.Step(); foreach (Transmission item in p.sent) Require(item.target.id != 102, "Old work reached a reassigned target slot.");
            });
            Case("sdk-buffer-consumed-is-not-delivery", delegate {
                EtgMultiplayerPlugin p = Client(1); p.sendResult = SendResult.BufferConsumed; p.Capture(2); p.Step();
                Require(p.playerShotFramesSent == 0, "Consumed buffer status was interpreted as SDK acceptance.");
                p.sendResult = SendResult.Sent; p.Step(); Require(p.sent.Count > 0, "A consumed buffer discarded retryable current work.");
            });
            Case("terminal-after-expired-birth-does-not-resurrect", delegate {
                EtgMultiplayerPlugin p = Client(1); p.sendResult = SendResult.WouldBlock; Projectile shot = p.Capture(2);
                uint id = p.localPlayerShots[shot].frame.id; p.ForgetLocalPlayerShot(shot);
                for (int i = 0; i < 20; i++) p.Step(); p.sendResult = SendResult.Sent; p.sent.Clear(); p.Step();
                Require(Ids(p.sent, MsgPlayerShots).Count == 0 && Ids(p.sent, MsgPlayerShotEnds).Contains(id),
                    "Transport recovery replayed a long-expired native birth or lost the terminal fence.");
            });
            Case("duplicate-relay-end-does-not-renew-window", delegate {
                EtgMultiplayerPlugin sender = Client(1), host = Host(); byte[] packet = Packet(sender);
                Relay(host, packet); host.Step(); byte[] ending = Terminal(packet, 20); Relay(host, ending); host.Step();
                for (int i = 0; i < 30; i++) { Relay(host, ending); host.Step(); }
                host.sent.Clear(); Relay(host, ending); host.Step();
                Require(host.sent.Count == 0, "Duplicate source endings reopened a completed production window.");
            });
            Case("new-binding-allows-new-id-namespace", delegate {
                EtgMultiplayerPlugin p = Client(1); p.nextPlayerShotId = uint.MaxValue; p.Capture(2); p.localBinding++;
                p.Capture(3); p.Step(); Require(Ids(p.sent, MsgPlayerShots).Count == 1, "A new binding inherited another identity's exhausted ID space.");
            });
            Case("same-binding-player-change-does-not-reuse-id", delegate {
                EtgMultiplayerPlugin p = Client(1); p.nextPlayerShotId = uint.MaxValue - 1; p.Capture(2); p.Step();
                GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentGun = gun }; p.sent.Clear(); p.Capture(3); p.Step();
                Require(Ids(p.sent, MsgPlayerShots).Count == 0, "Replacing the native player reopened the same wire ID namespace.");
            });
            Case("relay-and-local-share-datagram-budget", delegate {
                EtgMultiplayerPlugin sender = Client(1), host = Host(); byte[] packet = Packet(sender);
                for (int i = 0; i < 180; i++) host.Capture(i);
                for (int i = 0; i < 20; i++) { Array.Copy(BitConverter.GetBytes((uint)(10 + i)), 0, packet, 8, 4); Relay(host, packet); }
                host.Step(); Require(host.attempts.Count > 0 && host.attempts.Count <= 12, "Relay and local production spent separate budgets.");
            });
            Case("clear-during-update-does-not-remove-replacement", delegate {
                EtgMultiplayerPlugin p = Host(); for (int i = 0; i < 40; i++) p.Capture(i); bool called = false;
                p.onSend = delegate {
                    if (called) return; called = true; p.ClearPlayerShotState(); p.Capture(900);
                };
                p.Step(); p.onSend = null; p.sent.Clear(); p.Step();
                Require(called && p.localPlayerShots.Count == 1 && Ids(p.sent, MsgPlayerShots).Count == 1,
                    "Retired callback cleanup erased replacement work.");
            });
            Case("pool-transaction-and-same-key-reuse", delegate {
                var p = Host();
                var bad = Shot(1);
                bad.sprite.scale.x = float.PositiveInfinity;
                p.CaptureLocalPlayerShot(bad);
                p.AssertProductionBalance(true);
                var shot = Shot(3);
                p.onWatch = delegate { throw new InvalidOperationException("rollback"); };
                p.CaptureLocalPlayerShot(shot);
                p.AssertProductionBalance(true);
                p.onWatch = delegate {
                    p.onWatch = null;
                    p.ClearPlayerShotState();
                    p.CaptureLocalPlayerShot(shot);
                    throw new InvalidOperationException("replacement must survive");
                };
                p.CaptureLocalPlayerShot(shot);
                p.Step();
                Require(p.localPlayerShots.ContainsKey(shot) && p.playerShotProduction.Count == 1, "recapture lost");
                p.AssertProductionBalance(false);
                p.ClearPlayerShotState();
                p.hostFloorCounter++;
                p.CaptureLocalPlayerShot(shot);
                var entry = p.playerShotProductionHead;
                var pair = entry.local;
                var frame = pair.frame;
                var old = entry.Ticket;
                p.RemovePlayerShotProduction(old);
                p.RemovePlayerShotProduction(old);
                p.AssertProductionBalance(true);
                p.hostFloorCounter++;
                p.CaptureLocalPlayerShot(shot);
                Require(p.playerShotProductionHead == entry && entry.local == pair && pair.frame == frame
                    && entry.key == old.key && entry.lease > old.lease && !old.Matches(p), "floor reuse did not change lease");
                p.RemovePlayerShotProduction(old);
                Require(p.localPlayerShots[shot] == pair && p.playerShotProduction.Count == 1, "stale unlink removed replacement");
                p.nextPlayerShotId = uint.MaxValue;
                p.ClearPlayerShotState();
                p.Capture(1);
                Require(p.nextPlayerShotId == uint.MaxValue, "same namespace reclaimed exhausted ID");
                p.AssertProductionBalance(true);
            });
            Case("pool-deferred-clear-replay-swap-and-pin", delegate {
                var p = Host();
                for (int i = 0; i < 132; i++) p.Capture(i + 1);
                Require(p.playerShotCaptureCandidates.Count == 4, "candidate setup");
                p.onWatch = delegate { p.onWatch = null; p.ClearPlayerShotState(); };
                p.Step();
                p.AssertProductionBalance(true);
                Projectile a = p.Capture(1), b = p.Capture(2), c = p.Capture(3);
                p.ForgetLocalPlayerShot(a);
                p.ForgetLocalPlayerShot(b);
                p.ForgetLocalPlayerShot(c);
                var middle = p.playerShotProductionHead.orderNext;
                var tail = p.playerShotProductionTail;
                p.RemovePlayerShotProduction(middle.Ticket);
                Require(tail.replayListIndex == 1 && p.pendingPlayerShotReplays[1] == tail.local
                    && tail.context.replayEntries[1] == tail, "swap removal misaligned replays");
                p.pendingPlayerShotReplays.Clear();
                p.RemovePlayerShotProduction(tail.Ticket);
                var first = p.playerShotProductionHead;
                Require(first.replayListIndex == -1 && first.context.replayEntries.Count == 0, "separate list clear left stale index");
                var held = first.Ticket;
                first.pins++;
                p.ClearPlayerShotProduction();
                Require(p.productionPool.detachedEntries == 1 && p.productionPool.detachedLocals == 1
                    && first.local != null && !held.Matches(p), "clear recycled a pinned pair");
                p.productionPool.Unpin(held);
                p.AssertProductionBalance(true);
            });
            Case("pool-floor-change-during-prefab-resolution", delegate {
                var p = Host();
                p.Capture(2);
                var old = p.playerShotProductionHead.Ticket;
                PickupObjectDatabase.onGet = delegate {
                    PickupObjectDatabase.onGet = null;
                    p.ClearPlayerShotState();
                    p.hostFloorCounter++;
                    p.Capture(3);
                };
                p.Step();
                Require(!old.Matches(p) && p.playerShotProduction.Count == 1 && p.sent.Count == 0
                    && p.playerShotProductionHead.modelPending, "lookup credited a new lease");
                p.AssertProductionBalance(false);
            });
            Case("pool-capacity-and-blocked-end-drain", delegate {
                var p = Host();
                var seed = Packet(Client(1));
                var projectiles = new Projectile[1024];
                for (int i = 0; i < 1024; i++)
                {
                    if ((i & 127) == 0) Time.unscaledTime += 0.051f;
                    projectiles[i] = p.Capture(2);
                }
                Require(p.localPlayerShots.Count == 1024 && p.productionPool.freeLocalShots.Count == 0, "local limit");
                foreach (var projectile in projectiles) p.ForgetLocalPlayerShot(projectile);
                long drops = p.playerShotProductionCapacityDrops;
                p.Capture(1);
                Require(p.playerShotProductionCapacityDrops == drops + 1, "terminal work did not reserve pair");
                for (uint id = 1; id <= 3072; id += 240)
                    Relay(p, WavePacket(seed, id, Math.Min(240, 3073 - (int)id), id, p.hostFloorCounter, true, 0));
                Require(p.playerShotProduction.Count == 4096 && p.productionPool.freeProduction.Count == 0, "mixed capacity");
                Relay(p, WavePacket(seed, 3073, 1, 3073, p.hostFloorCounter, true, 0));
                Require(p.playerShotProductionCapacityDrops == drops + 2, "full admission stole a live entry");
                p.sendResult = SendResult.WouldBlock;
                for (int i = 0; i < 25; i++) p.Step();
                Require(p.playerShotProduction.Count == 4096 && p.pendingPlayerShotEnds.Count == 1024,
                    "unsent end expired before successful dispatch");
                p.AssertProductionBalance(false);
                p.sendResult = SendResult.Sent;
                for (int i = 0; i < 80 && p.playerShotProduction.Count > 0; i++) p.Step();
                p.AssertProductionBalance(true);
            });
            Case("pool-scan-tail-ttl-policy", delegate {
                var p = Host();
                var seed = Packet(Client(1));
                for (uint id = 1; id <= 4095; id += 240)
                    Relay(p, WavePacket(seed, id, Math.Min(240, 4096 - (int)id), id, p.hostFloorCounter, true, 0));
                Relay(p, WavePacket(seed, 4096, 1, 4096, p.hostFloorCounter, false, 2));
                var tail = p.playerShotProductionTail.Ticket;
                Require(tail.entry.id == 4096 && !tail.entry.ended, "tail setup");
                p.sendResult = SendResult.WouldBlock;
                for (int tick = 0; tick < 15; tick++)
                {
                    Time.unscaledTime += .051f;
                    p.TickPlayerShotProduction(.051f);
                    Require(tail.Matches(p) && p.playerShotProductionCursor.id == (uint)((tick + 1) * 256 + 1), "scan budget");
                }
                Time.unscaledTime += .051f;
                p.TickPlayerShotProduction(.051f);
                Require(!tail.Matches(p) && p.playerShotProductionExpired == 1, "scan-tail TTL behavior changed");
                p.ClearPlayerShotProduction();
                p.AssertProductionBalance(true);
            });
            Case("pool-candidate-capture-and-retire-allocations", delegate {
                var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                    typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
                var p = Host();
                p.nonRecordingSink = true;
                var shot = Shot(2);
                for (int pass = 0; pass < 2; pass++)
                {
                    p.nonRecordingPackets = 0;
                    int prior = p.watches;
                    long before = allocated();
                    for (int i = 0; i < 256; i++)
                    {
                        Time.unscaledTime += .051f;
                        p.playerShotCaptureActive = true;
                        try { p.CaptureLocalPlayerShot(shot); }
                        finally { p.playerShotCaptureActive = false; }
                        p.ProcessPlayerShotCaptureCandidates();
                        p.ForgetLocalPlayerShot(shot);
                        p.TickPlayerShotProduction(.051f);
                        p.RemovePlayerShotProduction(p.playerShotProductionHead.Ticket);
                    }
                    long delta = allocated() - before;
                    Require(p.watches - prior == 256 && p.nonRecordingPackets == 768, "capture/replay fanout count");
                    p.AssertProductionBalance(true);
                    Console.WriteLine("POOL_CAPTURE pass={0} allocated={1}", pass, delta);
                    if (pass == 1) Require(delta == 0, "warmed candidate/local lifecycle allocated");
                }
            });
            Case("pool-10000-delayed-production", PoolStress);
            RunPlayerShotProductionAuditTests();
            RunOwnerTransitionTests();
            RunWorldChannelTests();
            RunPlayerShotMotionTests();
            RunPlayerShotAdmissionTests();
            Console.WriteLine("PLAYER-SHOT-PRODUCTION checks=" + checks + " failures=" + failures
                + " native=fixture harmony=1 unity=0 protocol=" + ProtocolRevision);
            return failures == 0 ? 0 : 1;
#endif
        }
    }
}
