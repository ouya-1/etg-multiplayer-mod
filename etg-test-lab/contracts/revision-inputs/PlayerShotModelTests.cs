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
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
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
    public struct Color
    {
        public float r, g, b, a;
        public static Color white { get { return new Color(1f, 1f, 1f, 1f); } }
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static implicit operator Color32(Color c)
        {
            return new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), (byte)(c.a * 255f));
        }
        public static implicit operator Color(Color32 c)
        {
            return new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);
        }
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
        public void SetActive(bool value) { activeInHierarchy = value; }
        public T GetComponent<T>() where T : class { return null; }
    }
    public class Component
    {
        public string name = "fixture";
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
        public virtual T GetComponent<T>() where T : class { return null; }
        public virtual T GetComponentInChildren<T>(bool inactive) where T : class { return null; }
        public virtual T[] GetComponents<T>() where T : class { return new T[0]; }
        public T[] GetComponentsInChildren<T>(bool inactive) where T : class { return new T[0]; }
    }
    public static class Object
    {
        public static void Destroy(GameObject value)
        { if (value != null) { value.destroys++; value.destroyed = true; value.activeInHierarchy = false; } }
    }
    public class Collider { public bool enabled = true; }
    public class Renderer { public bool enabled = true; }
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
    public static class Time
    {
        public static float unscaledTime = 10f;
        public static float unscaledDeltaTime = 1f / 60f;
        public static float timeScale = 1f;
        public static int frameCount = 1;
    }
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
    // #247 离线夹具扩展：资格判定的反射/组件面断言所需。
    public object OverrideMotionModule;
    public Component[] fixtureComponents = new Component[0];
    public override T[] GetComponents<T>()
    { return typeof(T) == typeof(Component) ? (T[])(object)fixtureComponents : new T[0]; }
    public void GetComponents<T>(List<T> output) where T : class
    {
        output.Clear();
        T[] items = GetComponents<T>();
        for (int i = 0; i < items.Length; i++) output.Add(items[i]);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SetOwnerSafe(GameActor value, string ownerName) { owner = value; }
    public void SetOwnerWithoutNotification(GameActor value) { owner = value; }
    public Gun PossibleSourceGun;
    public bool SkipDistanceElapsedCheck, beam, HasDefaultTint;
    public Color DefaultTintColor;
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public override T GetComponent<T>() { return beam && typeof(T) == typeof(BeamController) ? new BeamController() as T : null; }
    public override T GetComponentInChildren<T>(bool inactive) { return sprite as T; }
}
public class BulletScriptBehavior : Component { }
public class HomingModifier : Component { }
public class LockOnHomingModifier : Component { }
public class BounceProjModifier : Component { }
public class GameActor : Component { }
public class AIActor : GameActor { }
public class PlayerController : GameActor
{
    public Gun CurrentGun;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void DoPostProcessProjectile(Projectile p) { }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void CustomPostProcessProjectile(Projectile p) { }
}
// #619：`PlayerShipBulletOwnerSet` 按 owner 类型分流飞船弹丸（产品里是真的
// `PlayerSpaceshipController`），切片夹具只需要这个类型能参与 is 判定。
public class PlayerSpaceshipController : PlayerController { }
public class PickupObject : Component { public int PickupObjectId; }
public class ProjectileSpawnedTrailModifier : Component { public GameObject TrailPrefab; public Transform InFlightSpawnTransform; public Vector3 WorldSpaceSpawnOffset; public float SpawnPeriod; }
public class ProjectileTrailDamageZone : Component { public float delayTime, additionalDestroyTime, damageToDeal; public bool AppliesFire; }
public class Gun : PickupObject
{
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
        foreach (PickupObject value in Instance.Objects) if (value.PickupObjectId == id) return value;
        return null;
    }
}
public class GameManager
{
    public static readonly GameManager Instance = new GameManager();
    public static bool HasInstance { get { return true; } }
    public PlayerController PrimaryPlayer = new PlayerController();
    // 产品在 `EtgMultiplayerPlayerShotProduction.cs:215` 读它判断加载帧。
    public bool IsLoadingLevel;
}
public static class StaticReferenceManager { public static readonly List<Projectile> AllProjectiles = new List<Projectile>(); }
public static class SpawnManager { public static GameObject SpawnDebris(GameObject prefab, Vector3 p, Quaternion r) { return null; } public static GameObject SpawnVFX(GameObject prefab, Vector3 p, Quaternion r) { return null; } public static GameObject SpawnVFX(GameObject prefab, Vector3 p, Quaternion r, bool ignoresPools) { return null; } public static bool Despawn(GameObject o) { return false; } }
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

    internal sealed class ReplaySpriteMesh
    {
        internal void Apply(tk2dBaseSprite sprite, bool perpendicular) { }
        internal void Reset() { }
    }

    internal static class CompatShotShell
    {
        internal const byte Kind = 5;
        internal const byte ChargedArt = 0x20;
        internal static byte ArtKind(byte wireKind, ushort template, byte flags) { return 1; }
        internal static tk2dSprite CreateNeutral(string name) { return new tk2dSprite { name = name }; }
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
            public int owner, clockCalibration, silenceFrame = -1;
            public byte kind, module, variant, flags;
            public ushort template, spriteId;
            public Vector3 position;
            public Vector2 velocity, scale = Vector2.one;
            public float damage, angle, lastPacket, receivedAt, createdAt, silence;
            public CoreDamageTypes damageTypes;
            public float AdvanceSilence(float gameDelta, int frame)
            {
                if (silenceFrame != frame)
                {
                    silenceFrame = frame;
                    silence += gameDelta;
                }
                return silence;
            }
        }
        private sealed class Peer
        {
            public PeerHandle handle;
            public int assignedSlot;
            public uint originBinding, highestPlayerShotId, connectionGeneration = 1;
            public Guid participantId = Guid.NewGuid();
            public bool recoveryRequired, transportRecoveryPending, identityAdmitted = true, playerShotShell;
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
        private sealed class PickupWireMapStub
        {
            public Gun ShadowGun(int id) { return null; }
            public int FromWirePickupId(ushort wireId, bool isGun) { return wireId; }
        }
        private const ushort NoRemoteGun = 0xFFFF;
        private readonly PickupWireMapStub pickupWireMap = new PickupWireMapStub();
        private readonly Dictionary<int, RemoteGunVisual> remoteSecondaryGunVisuals =
            new Dictionary<int, RemoteGunVisual>();
        private float replicaPresentationTime = -1f;
        private static ushort ToWireGunId(int id) { return id < 0 ? NoRemoteGun : (ushort)id; }
        private static ushort FromWireGunId(ushort id) { return id; }
        private Gun ResolveWireGun(ushort id) { return id == NoRemoteGun ? null : PickupObjectDatabase.GetById(id) as Gun; }
        private static int PlayerShotSourceId(Projectile p) { return p != null && p.PossibleSourceGun != null ? p.PossibleSourceGun.PickupObjectId : -1; }
        private static bool IsShadowProjectile(Projectile p) { return false; }
        private static bool IsShadowPlayer(GameActor a) { return false; }
        private static bool ShadowDrawsPlayerShot(PlayerController player, Projectile p) { return false; }
        private void NoteTeammateAuthoritativeShot(int slot, PlayerShot shot) { }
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
        private bool verboseLogs;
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
        private Func<byte[], PeerHandle, SendResult> sendPacket;
        private Action onSend, onWatch;
        private int watches, logs;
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
        private tk2dSprite AcquireTeammateShotVisual(tk2dBaseSprite source, string name)
        { return CreateRocketSprite(source, name); }
        private void ReleaseTeammateShotVisual(PlayerShot shot)
        { if (shot != null && shot.visual != null && shot.visual.gameObject != null) UnityEngine.Object.Destroy(shot.visual.gameObject); }
        private void ClearTeammateShotVisualPool() { }
        private SendResult TrySendTo(byte[] data, PeerHandle target)
        {
            Transmission transmission = new Transmission { data = (byte[])data.Clone(), target = target,
                result = sendPacket == null ? sendResult : sendPacket(data, target) };
            attempts.Add(transmission);
            if (onSend != null) onSend();
            if (transmission.result == SendResult.Sent) sent.Add(transmission);
            return transmission.result;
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
        private static Collection collection;
        private static Gun gun;
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private static void Case(string name, Action body)
        {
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
        { Time.unscaledTime += dt; Time.frameCount++; TickPlayerShots(dt); }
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


        // ===== #247 hybrid-player-linear 离线断言（C1-C5；0 失败=PASS，产品退回+1） =====
        // 夹具来自 PlayerShotProductionTests.cs 的 Main 之前部分（stub+harness），仅做两处
        // 资格探测扩展（OverrideMotionModule 字段、可控组件集）；断言走真实产品成员/收包路径。
        private sealed class FixtureSpecialProjectile : Projectile { }

        // 直接调用产品收包入口时，必须补齐 envelope 绑定的调用上下文（产品用它核对包内 binding）。
        private static bool ReceiveShots(EtgMultiplayerPlugin p, byte[] packet)
        {
            p.currentEnvelopeBinding = BitConverter.ToUInt32(packet, 16);
            return p.HandlePlayerShots(packet);
        }
        private static bool ReceiveEnds(EtgMultiplayerPlugin p, byte[] packet)
        {
            p.currentEnvelopeBinding = BitConverter.ToUInt32(packet, 16);
            return p.HandlePlayerShotEnds(packet);
        }
        private static NetworkProjectile ModelIdentity()
        {
            return new NetworkProjectile { id = 1, template = 38, kind = 1, module = 0, variant = 0,
                flags = 0, spriteId = 1, position = new Vector3(2, 3, 4), velocity = new Vector2(10, 0),
                scale = new Vector2(1, 1), angle = 0f };
        }

        private static Projectile ModelShot(EtgMultiplayerPlugin p, float x)
        {
            Projectile projectile = p.Capture(x);
            projectile.specRigidbody.Velocity = new Vector2(10f, 0f);
            projectile.sprite.transform.position = new Vector3(x, 3, 4);
            return projectile;
        }

        private static byte[] FirstFrame(EtgMultiplayerPlugin p)
        {
            foreach (Transmission value in p.sent) if (value.data[WorldEnvelopeSize + 4] == MsgPlayerShots) return Inner(value.data);
            return null;
        }

        private static PlayerShot OnlyShot(EtgMultiplayerPlugin p)
        {
            foreach (PlayerShot shot in p.teammateShots.Values) return shot;
            return null;
        }

        public static int Main()
        {
            Case("C3-packed-fanout-isolates-recipient-records", delegate {
                EtgMultiplayerPlugin host = Host();
                PeerHandle modern = new PeerHandle(101), legacy = new PeerHandle(102);
                host.peers.Remove(new PeerHandle(103));
                host.peers[modern].playerShotShell = true;
                host.peers[legacy].playerShotShell = false;
                var ids = new uint[6];
                for (int index = 0; index < ids.Length; index++)
                {
                    host.peers[legacy].recoveryRequired = index == 4;
                    host.peers[modern].recoveryRequired = index == 5;
                    PlayerShot shot = host.localPlayerShots[ModelShot(host, index + 1)];
                    shot.shell = true;
                    ids[index] = shot.frame.id;
                }
                host.peers[modern].recoveryRequired = false;
                var leased = new List<byte[]>();
                host.sendPacket = delegate(byte[] data, PeerHandle peer) { leased.Add(data); return SendResult.Sent; };
                host.Step();
                Require(host.sent.Count == 2 && ReferenceEquals(leased[0], leased[1]), "equal-length fan-out did not reuse its envelope lease");
                uint firstSequence = 0;
                foreach (Transmission transmission in host.sent)
                {
                    bool acceptsShell = transmission.target.Equals(modern);
                    byte[] wire = transmission.data;
                    WireEnvelope envelope;
                    string error;
                    Require(EnvelopeCodec.TryRead(wire, wire.Length, out envelope, out error)
                        && envelope.InnerLength == wire.Length - WorldEnvelopeSize
                        && wire[WorldEnvelopeSize + 6] == (0x80 | 5), "fan-out envelope has stale size or lost packing");
                    byte[] inner = Inner(wire);
                    for (int index = 0; index < 5; index++)
                    {
                        int expected = index == 4 && !acceptsShell ? 5 : index;
                        int offset = PlayerShotHeaderSize + index * PlayerShotRecordSize;
                        Require(BitConverter.ToUInt32(inner, offset) == ids[expected]
                            && BitConverter.ToSingle(inner, offset + 12) == expected + 1
                            && inner[offset + 8] == (acceptsShell ? CompatShotShell.Kind : 1), "one peer received the other peer's records or art");
                    }
                    uint sequence = BitConverter.ToUInt32(inner, 8);
                    Require(sequence != 0 && sequence != firstSequence, "recipient sequence was reused");
                    firstSequence = sequence;
                }
            });
            Case("C3-end-retry-returns-envelope-on-throw-and-backpressure", delegate {
                EtgMultiplayerPlugin sender = Client(1);
                Projectile projectile = ModelShot(sender, 2f);
                sender.Step();
                uint id = sender.localPlayerShots[projectile].frame.id;
                sender.ForgetLocalPlayerShot(projectile);
                sender.sent.Clear();
                byte[] firstLease = null;
                int attempts = 0;
                sender.sendPacket = delegate(byte[] data, PeerHandle peer) {
                    if (data[WorldEnvelopeSize + 4] != MsgPlayerShotEnds) return SendResult.Sent;
                    if (++attempts == 1) { firstLease = data; throw new Exception("fixture send exception"); }
                    if (!ReferenceEquals(firstLease, data)) return SendResult.InvalidPacket;
                    return attempts == 2 ? SendResult.WouldBlock : SendResult.Sent;
                };
                sender.Step(PlayerShotReplayWindow + 0.01f);
                sender.Step();
                Require(Ids(sender.sent, MsgPlayerShotEnds).Count == 0, "failed End was accounted as sent");
                sender.Step();
                Require(attempts == 3 && Ids(sender.sent, MsgPlayerShotEnds).Contains(id)
                    && sender.playerShotProductionSendFailures == 1 && sender.playerShotProductionWouldBlock == 1,
                    "reliable End failed to retry with its exact-size lease after throw and backpressure");
            });
            // ---------- C1 创建描述/头/记录字节合同 ----------
            Case("C1-create-record-roundtrip", delegate {
                EtgMultiplayerPlugin p = Client(1);
                Projectile projectile = ModelShot(p, 2f);
                p.Step();
                byte[] packet = FirstFrame(p);
                Require(packet != null, "model creation produced no frame");
                Require(packet.Length == PlayerShotHeaderSize + PlayerShotRecordSize, "frame length=" + packet.Length);
                Require(packet[4] == MsgPlayerShots && packet[5] == 1 && packet[6] == 1, "frame header type/slot/count");
                Require(packet[7] == ProtocolRevision, "revision byte=" + packet[7]);
                Require(BitConverter.ToUInt32(packet, 8) != 0, "sequence zero");
                Require(BitConverter.ToInt32(packet, 12) == 4, "floor");
                Require(BitConverter.ToUInt32(packet, 16) == 11, "binding");
                Require(BitConverter.ToUInt32(packet, 20) != 0, "sourceMillis zero");
                Require(BitConverter.ToUInt32(packet, 20) == p.playerShotProduction[PlayerShotKey(1, p.localPlayerShots[projectile].frame.id)].sampleMillis, "sourceMillis mismatch");
                int o = PlayerShotHeaderSize;
                PlayerShot local = p.localPlayerShots[projectile];
                Require(BitConverter.ToUInt32(packet, o) == local.frame.id, "record id");
                Require(BitConverter.ToUInt16(packet, o + 4) == 38 && packet[o + 6] == 0 && packet[o + 7] == 0
                    && packet[o + 8] == 1 && packet[o + 9] == local.frame.flags && BitConverter.ToUInt16(packet, o + 10) == 1, "record identity");
                Require(Math.Abs(BitConverter.ToSingle(packet, o + 12) - 2f) < 0.001f, "record position");
                Require(Math.Abs(BitConverter.ToSingle(packet, o + 24) - 10f) < 0.001f, "record velocity");
                Require(Math.Abs(BitConverter.ToSingle(packet, o + 44) - 0f) < 0.001f, "record height");
                Require(IsCompletePlayerShotPacket(packet, false), "complete gate rejected the product frame");
                byte[] mutated = (byte[])packet.Clone(); mutated[7] = (byte)(ProtocolRevision - 1);
                Require(!IsCompletePlayerShotPacket(mutated, false), "previous revision accepted");
                mutated[7] = unchecked((byte)(ProtocolRevision + 1));
                Require(!IsCompletePlayerShotPacket(mutated, false), "next revision accepted");
                mutated[7] = ProtocolRevision;
                byte[] oversized = new byte[PlayerShotHeaderSize + 21 * PlayerShotRecordSize];
                Array.Copy(packet, oversized, packet.Length); oversized[6] = 21;
                Require(!IsCompletePlayerShotPacket(oversized, false), "count 21 accepted");
                byte[] bad = (byte[])packet.Clone(); Array.Copy(BitConverter.GetBytes(0u), 0, bad, PlayerShotHeaderSize, 4);
                Require(!p.ValidatePlayerShotFrames(bad, 1), "id=0 accepted");
                bad = (byte[])packet.Clone(); bad[PlayerShotHeaderSize + 9] = 0x20;
                Require(!p.ValidatePlayerShotFrames(bad, 1), "flags 0x20 accepted");
                byte[] duplicate = new byte[PlayerShotHeaderSize + 2 * PlayerShotRecordSize];
                Array.Copy(packet, duplicate, PlayerShotHeaderSize + PlayerShotRecordSize);
                Array.Copy(packet, PlayerShotHeaderSize, duplicate, PlayerShotHeaderSize + PlayerShotRecordSize, PlayerShotRecordSize);
                duplicate[6] = 2;
                Require(!p.ValidatePlayerShotFrames(duplicate, 1), "duplicate id accepted");
            });
            Case("C1-creation-is-first-sample", delegate {
                EtgMultiplayerPlugin p = Client(1); Projectile projectile = ModelShot(p, 2f);
                Require(p.playerShotProduction.Count == 1, "not registered");
                PlayerShotProductionEntry entry = null;
                foreach (PlayerShotProductionEntry value in p.playerShotProduction.Values) entry = value;
                Require(entry.modelPending && !entry.modelLinear, "eligibility decided at capture instead of first sample");
                p.Step();
                Require(!entry.modelPending && entry.modelLinear, "first production sample did not decide eligibility");
            });

            // ---------- C2 收端消费者：创建/重复/乱序/结束拒旧 ----------
            Case("C2-first-record-creates-and-description-selfheals", delegate {
                EtgMultiplayerPlugin sender = Client(1); ModelShot(sender, 2f); sender.Step();
                byte[] packet = FirstFrame(sender);
                Require(packet != null, "no frame");
                EtgMultiplayerPlugin receiver = Client(2);
                Require(ReceiveShots(receiver, packet), "handler rejected the product frame");
                PlayerShot shot = OnlyShot(receiver);
                Require(shot != null, "first record did not create the shot");
                Require(shot.modelEligible && shot.modelSamples == 1 && !shot.modelLinear, "receiver safety gate wrong");
            });
            Case("C2-duplicate-stale-and-description-change-drop", delegate {
                EtgMultiplayerPlugin sender = Client(1); ModelShot(sender, 2f); sender.Step();
                byte[] packet = FirstFrame(sender);
                EtgMultiplayerPlugin receiver = Client(2);
                Require(ReceiveShots(receiver, packet), "create rejected");
                Require(ReceiveShots(receiver, packet), "duplicate packet rejected as a whole");
                Require(receiver.shotStaleSequenceDrops > 0, "duplicate sequence not counted");
                byte[] changed = (byte[])packet.Clone();
                Array.Copy(BitConverter.GetBytes(BitConverter.ToUInt32(packet, 8) + 1), 0, changed, 8, 4);
                changed[PlayerShotHeaderSize + 4] = 39;
                Require(ReceiveShots(receiver, changed), "description-changed packet rejected as a whole");
                Require(receiver.shotDescriptionDrops > 0, "description change not counted");
            });
            Case("C2-ended-first-latches-and-stale-end-rejected", delegate {
                EtgMultiplayerPlugin sender = Client(1); ModelShot(sender, 2f); sender.Step();
                byte[] packet = FirstFrame(sender);
                uint id = BitConverter.ToUInt32(packet, PlayerShotHeaderSize);
                byte[] ending = Terminal(packet, 7);
                EtgMultiplayerPlugin receiver = Client(2);
                Require(ReceiveEnds(receiver, ending), "end rejected");
                Require(receiver.IsTeammateShotEnded(1, id), "end not latched");
                Require(ReceiveShots(receiver, packet), "post-end frame rejected as a whole");
                Require(receiver.teammateShots.Count == 0, "post-end frame recreated a latched shot");
                Require(receiver.shotEndedLatchDrops > 0, "ended latch drop not counted");
                byte[] stale = (byte[])ending.Clone(); stale[16] = 12;
                EtgMultiplayerPlugin other = Client(2);
                Require(!ReceiveEnds(other, stale), "stale end accepted");
            });
            Case("C2-duplicate-end-idempotent", delegate {
                EtgMultiplayerPlugin sender = Client(1); ModelShot(sender, 2f); sender.Step();
                byte[] packet = FirstFrame(sender); byte[] ending = Terminal(packet, 8);
                EtgMultiplayerPlugin receiver = Client(2);
                Require(ReceiveEnds(receiver, ending), "first end rejected");
                Require(ReceiveEnds(receiver, ending), "duplicate end rejected");
                Require(receiver.endedTeammateShotsBySlot[1].ids.Count == 1, "duplicate end grew the latch");
                Require(receiver.teammateShots.Count == 0, "duplicate end created a visual");
            });
            Case("C2-model-safety-gate-two-consistent-samples", delegate {
                EtgMultiplayerPlugin sender = Client(1); Projectile projectile = ModelShot(sender, 2f);
                sender.Step(); byte[] first = FirstFrame(sender);
                sender.sent.Clear();
                projectile.sprite.transform.position = new Vector3(2.51f, 3, 4);
                sender.Step(); byte[] second = FirstFrame(sender);
                Require(first != null && second != null, "missing warm-up frames");
                EtgMultiplayerPlugin receiver = Client(2);
                Require(ReceiveShots(receiver, first), "create rejected");
                PlayerShot shot = OnlyShot(receiver);
                Require(!shot.modelLinear, "long continuation enabled after one sample");
                Require(ReceiveShots(receiver, second), "second sample rejected");
                Require(shot.modelLinear, "long continuation disabled after two consistent samples: eligible=" + shot.modelEligible + " samples=" + shot.modelSamples + " second=" + (second == null));
            });
            Case("C2-ttl-destroys-idle-model-shot", delegate {
                EtgMultiplayerPlugin sender = Client(1); ModelShot(sender, 2f); sender.Step();
                EtgMultiplayerPlugin receiver = Client(2);
                Require(ReceiveShots(receiver, FirstFrame(sender)), "create rejected");
                float prevDt = BraveTime.DeltaTime;
                BraveTime.DeltaTime = 0.8f;
                Time.unscaledTime += 0.8f;
                receiver.Step();
                BraveTime.DeltaTime = prevDt;
                Require(receiver.teammateShots.Count == 0, "idle model shot outlived the 0.75s TTL");
            });

            // ---------- C3 发送决策 ----------
            Case("C3-warmup-keepalive-cadence", delegate {
                EtgMultiplayerPlugin p = Client(1); Projectile projectile = ModelShot(p, 2f);
                p.Step();
                Require(Frames(p.sent) == 1, "creation frames=" + Frames(p.sent));
                Require(CounterIncreased(p, "playerShotModelCreated"), "created counter");
                int warmups = 0;
                for (int i = 0; i < 2; i++)
                {
                    projectile.sprite.transform.position += new Vector3(0.51f, 0f, 0f);
                    p.sent.Clear(); p.Step(); warmups += Frames(p.sent);
                }
                Require(warmups == 2, "warm-up frames=" + warmups);
                Require(CounterIncreased(p, "playerShotModelWarmups"), "warmup counter");
                int idle = 0;
                for (int i = 0; i < 3; i++)
                { projectile.sprite.transform.position += new Vector3(0.51f, 0f, 0f); p.sent.Clear(); p.Step(); idle += Frames(p.sent); }
                Require(idle == 0, "frames before keepalive=" + idle);
                int keepalive = 0;
                for (int i = 0; i < 8; i++)
                { projectile.sprite.transform.position += new Vector3(0.51f, 0f, 0f); p.sent.Clear(); p.Step(); keepalive += Frames(p.sent); }
                Require(keepalive >= 1 && keepalive <= 2, "keepalive frames=" + keepalive);
                Require(CounterIncreased(p, "playerShotModelKeepalives"), "keepalive counter");
                Require(p.playerShotFramesSent < 20, "model cadence did not reduce sent frames");
            });
            Case("C3-appearance-angle-position-corrections", delegate {
                EtgMultiplayerPlugin p = Client(1); Projectile projectile = ModelShot(p, 2f);
                p.Step(); p.sent.Clear();
                PlayerShotProductionEntry entry = null;
                foreach (PlayerShotProductionEntry value in p.playerShotProduction.Values) entry = value;
                projectile.sprite.color = new Color32(9, 9, 9, 255);
                projectile.sprite.transform.position += new Vector3(0.51f, 0f, 0f);
                p.Step(); Require(Frames(p.sent) == 1, "appearance change did not send immediately: frames=" + Frames(p.sent) + " decision=" + entry.sendDecision + " visual=" + entry.modelCorrectionVisual + " snapshot=" + entry.modelHasSentSnapshot + " linear=" + entry.modelLinear);
                Require(CounterIncreased(p, "playerShotModelCorrectionsVisual"), "visual correction counter");
                p.sent.Clear();
                projectile.sprite.transform.eulerAngles = new Vector3(0f, 0f, 30f);
                projectile.sprite.transform.position += new Vector3(0.51f, 0f, 0f);
                p.Step(); Require(Frames(p.sent) == 1, "angle change did not send immediately: frames=" + Frames(p.sent) + " decision=" + entry.sendDecision + " angle=" + entry.modelCorrectionAngle);
                Require(CounterIncreased(p, "playerShotModelCorrectionsAngle"), "angle correction counter");
                p.sent.Clear();
                projectile.sprite.transform.position += new Vector3(5f, 0f, 0f);
                p.Step(); Require(Frames(p.sent) == 1, "position deviation did not send immediately: frames=" + Frames(p.sent) + " decision=" + entry.sendDecision + " position=" + entry.modelCorrectionPosition);
                Require(CounterIncreased(p, "playerShotModelCorrectionsPosition"), "position correction counter");
            });
            Case("C3-velocity-change-demotes-once", delegate {
                EtgMultiplayerPlugin p = Client(1); Projectile projectile = ModelShot(p, 2f);
                p.Step();
                PlayerShotProductionEntry entry = null;
                foreach (PlayerShotProductionEntry value in p.playerShotProduction.Values) entry = value;
                Require(entry.modelLinear, "model not active");
                projectile.specRigidbody.Velocity = new Vector2(30f, 0f);
                p.sent.Clear(); p.Step();
                Require(!entry.modelLinear, "velocity change did not demote");
                Require(CounterIncreased(p, "playerShotModelDemotions"), "demotion counter");
                int frames = 0;
                for (int i = 0; i < 4; i++)
                { projectile.sprite.transform.position += new Vector3(1.53f, 0f, 0f); p.sent.Clear(); p.Step(); frames += Frames(p.sent); }
                Require(frames >= 3, "demoted shot left the 50ms full path: frames=" + frames);
            });
            Case("C3-ended-replay-still-full-before-end-message", delegate {
                EtgMultiplayerPlugin p = Client(1); Projectile projectile = ModelShot(p, 2f);
                p.Step();
                p.ForgetLocalPlayerShot(projectile);
                p.sent.Clear();
                for (int i = 0; i < 3; i++) p.Step();
                Require(Frames(p.sent) > 0, "terminal replay frames stopped for the model shot");
                Require(Ids(p.sent, MsgPlayerShotEnds).Count == 0, "end message overtook the replay window");
                for (int i = 0; i < 4; i++) p.Step();
                Require(Ids(p.sent, MsgPlayerShotEnds).Count > 0, "end message never followed the replay window");
            });

            // ---------- C4 本地续算 ----------
            Case("C4-linear-model-math", delegate {
                LinearShotModel model = new LinearShotModel();
                model.Seed(10f, 2f, 3f, 4f, 10f, -5f);
                float x, y, z;
                model.EvalForward(0.5f, out x, out y, out z);
                Require(Math.Abs(x - 7f) < 0.0001f && Math.Abs(y - 0.5f) < 0.0001f && Math.Abs(z - 4f) < 0.0001f, "forward eval");
                model.Eval(11f, out x, out y, out z);
                Require(Math.Abs(x - 12f) < 0.0001f && Math.Abs(y - -2f) < 0.0001f, "display-time eval");
                Require(model.Deviation(12f, -2f, 11f) < 0.0001f, "deviation on model");
                Require(model.Deviation(12.5f, 0.5f, 11f) > 2f, "deviation ignores drift");
                Require(PlayerShotCorrectionThreshold(0f) == 0.5f, "min correction");
                Require(Math.Abs(PlayerShotCorrectionThreshold(120f) - 1.05f) < 0.0001f, "speed correction");
                Require(PlayerShotAngleDelta(359f, 1f) == 2f && PlayerShotAngleDelta(1f, 359f) == 2f, "angle wrap");
                Require(!PlayerShotVelocityChanged(10f, 0f, 10.5f, 0f), "small velocity change demoted");
                Require(PlayerShotVelocityChanged(10f, 0f, 12f, 0f), "large velocity change not detected");
                Require(PlayerShotAngleDelta(359f, 1f) < PlayerShotModelAngleThreshold || PlayerShotModelAngleThreshold == 0.5f, "angle threshold constant");
            });
            Case("C4-receiver-continuation-bounded-and-monotonic", delegate {
                EtgMultiplayerPlugin sender = Client(1); Projectile projectile = ModelShot(sender, 2f);
                sender.Step(); byte[] first = FirstFrame(sender);
                sender.sent.Clear();
                projectile.sprite.transform.position = new Vector3(2.51f, 3, 4); sender.Step(); byte[] second = FirstFrame(sender);
                sender.sent.Clear();
                projectile.sprite.transform.position = new Vector3(3.02f, 3, 4); sender.Step(); byte[] third = FirstFrame(sender);
                EtgMultiplayerPlugin receiver = Client(2);
                Require(ReceiveShots(receiver, first) && ReceiveShots(receiver, second) && ReceiveShots(receiver, third), "samples rejected");
                PlayerShot shot = OnlyShot(receiver);
                Require(shot != null && shot.modelLinear, "model not active after three samples");
                float lastX = 0f, startX = 0f;
                bool sawVisual = false;
                Time.unscaledTime += 0.4f;
                float speed = 10f;
                for (int i = 0; i < 12; i++)
                {
                    receiver.Step(0.05f);
                    if (shot.visual == null) continue;
                    float x = shot.visual.transform.position.x;
                    if (!sawVisual) { sawVisual = true; lastX = x; startX = x; continue; }
                    Require(x >= lastX - 0.03f, "continuation moved backwards");
                    Require(x - lastX <= speed * 0.05f * 2f + 0.03f, "continuation exceeded the single-frame cap");
                    lastX = x;
                }
                Require(sawVisual && lastX - startX <= speed * (PlayerShotModelExtrapolationLimit + 0.1f) + 0.5f, "continuation exceeded the 0.35s cap");
            });

            // ---------- C5 非线性资格（保守门） ----------
            Case("C5-eligibility-matrix", delegate {
                EtgMultiplayerPlugin p = Client(1);
                NetworkProjectile identity = ModelIdentity();
                Projectile prefab = p.ResolvePlayerShotPrefab(identity);
                Require(prefab != null, "identity did not resolve");
                Require(p.PlayerShotModelEligible(identity, prefab, null), "plain projectile rejected");
                Require(!p.PlayerShotModelEligible(null, prefab, null), "null identity accepted");
                Require(!p.PlayerShotModelEligible(identity, null, null), "null prefab accepted");
                gun.DefaultModule.shootStyle = ProjectileModule.ShootStyle.Charged;
                Require(!p.PlayerShotModelEligible(identity, prefab, null), "charged module accepted");
                gun.DefaultModule.shootStyle = ProjectileModule.ShootStyle.SemiAutomatic;
                FixtureSpecialProjectile special = new FixtureSpecialProjectile { name = "special" };
                special.sprite.Collection = collection;
                gun.DefaultModule.projectiles.Add(special);
                identity.variant = (byte)(gun.DefaultModule.projectiles.Count - 1);
                Projectile specialPrefab = p.ResolvePlayerShotPrefab(identity);
                Require(ReferenceEquals(specialPrefab, special) && !p.PlayerShotModelEligible(identity, specialPrefab, null), "projectile subclass accepted");
                identity.variant = 0;
                prefab.OverrideMotionModule = new object();
                Require(!p.PlayerShotModelEligible(identity, prefab, null), "override motion module accepted");
                prefab.OverrideMotionModule = null;
                prefab.fixtureComponents = new Component[] { new BulletScriptBehavior() };
                Require(!p.PlayerShotModelEligible(identity, prefab, null), "scripted component accepted");
                prefab.fixtureComponents = new Component[] { new HomingModifier() };
                Require(!p.PlayerShotModelEligible(identity, prefab, null), "homing component accepted");
                prefab.fixtureComponents = new Component[] { new LockOnHomingModifier() };
                Require(!p.PlayerShotModelEligible(identity, prefab, null), "lock-on homing accepted");
                prefab.fixtureComponents = new Component[] { new BounceProjModifier() };
                Require(p.PlayerShotModelEligible(identity, prefab, null), "pure bounce modifier rejected");
                prefab.fixtureComponents = new Component[0];
                Projectile live = new Projectile { name = "round" };
                live.sprite.Collection = collection;
                Require(p.PlayerShotModelEligible(identity, prefab, live), "matching live sample rejected");
                live.fixtureComponents = new Component[] { new BulletScriptBehavior() };
                Require(!p.PlayerShotModelEligible(identity, prefab, live), "live forbidden component accepted");
            });
            Case("C5-velocity-zero-stays-full-path", delegate {
                EtgMultiplayerPlugin p = Client(1); Projectile projectile = ModelShot(p, 2f);
                projectile.specRigidbody.Velocity = Vector2.zero;
                p.Step();
                PlayerShotProductionEntry entry = null;
                foreach (PlayerShotProductionEntry value in p.playerShotProduction.Values) entry = value;
                Require(entry != null && !entry.modelLinear && !entry.modelPending, "zero-velocity shot entered the model path");
                p.sent.Clear(); p.Step();
                Require(Frames(p.sent) == 1, "non-model shot stopped its 50ms full cadence");
            });

            // ---------- C6 反弹重锚 / 高密度降频 / 对象池与脏检查 ----------
            Case("C6-bounce-modifier-reanchors-without-demoting", delegate {
                Projectile prefab = gun.DefaultModule.projectiles[0];
                prefab.fixtureComponents = new Component[] { new BounceProjModifier() };
                EtgMultiplayerPlugin sender = Client(1);
                EtgMultiplayerPlugin receiver = Client(2);
                Projectile projectile = ModelShot(sender, 2f);
                projectile.fixtureComponents = new Component[] { new BounceProjModifier() };
                sender.Step();
                byte[] f1 = FirstFrame(sender);
                sender.sent.Clear();
                projectile.sprite.transform.position = new Vector3(2.51f, 3, 4);
                sender.Step();
                byte[] f2 = FirstFrame(sender);
                Require(f1 != null && f2 != null, "bounce warmup frames missing");
                Require(ReceiveShots(receiver, f1) && ReceiveShots(receiver, f2), "receiver rejected warmup");
                PlayerShotProductionEntry entry = null;
                foreach (PlayerShotProductionEntry v in sender.playerShotProduction.Values) entry = v;
                PlayerShot rshot = OnlyShot(receiver);
                Require(entry.modelLinear && entry.modelAllowsBounceReanchor && rshot.modelLinear, "bounce shot not linear before bounce");

                // Wait past 0.09s bounce interval then simulate discrete wall bounce
                Time.unscaledTime += 0.12f;
                projectile.sprite.transform.position += new Vector3(1.2f, 0f, 0f);
                projectile.specRigidbody.Velocity = new Vector2(-10f, 0f);
                sender.sent.Clear();
                sender.Step(0.051f);
                byte[] bouncePkt = FirstFrame(sender);
                Require(bouncePkt != null && entry.modelLinear && entry.modelBounceReanchorCount == 1,
                    "discrete bounce did not re-anchor without demoting: linear=" + entry.modelLinear + " count=" + entry.modelBounceReanchorCount);
                Require(ReceiveShots(receiver, bouncePkt) && rshot.modelEligible && rshot.modelBounceReanchors == 1 && !rshot.modelLinear,
                    "receiver did not re-anchor bounce");

                // 50ms later sender emits 1 confirmation warmup -> receiver re-enters modelLinear=true
                projectile.sprite.transform.position += new Vector3(-0.51f, 0f, 0f);
                sender.sent.Clear();
                sender.Step(0.051f);
                byte[] confirmPkt = FirstFrame(sender);
                Require(confirmPkt != null && entry.modelLinear, "bounce confirmation warmup missing");
                Require(ReceiveShots(receiver, confirmPkt) && rshot.modelLinear, "receiver did not resume modelLinear after post-bounce warmup");

                // Second discrete bounce >= 0.09s later succeeds, then rapid consecutive velocity change (< 0.09s) demotes cleanly
                Time.unscaledTime += 0.12f;
                projectile.sprite.transform.position += new Vector3(-1.2f, 0f, 0f);
                projectile.specRigidbody.Velocity = new Vector2(10f, 0f);
                sender.sent.Clear();
                sender.Step(0.051f);
                Require(entry.modelLinear && entry.modelBounceReanchorCount == 2,
                    "second discrete bounce did not re-anchor");

                projectile.specRigidbody.Velocity = new Vector2(0f, 12f);
                sender.sent.Clear();
                sender.Step(0.051f);
                Require(!entry.modelLinear && CounterIncreased(sender, "playerShotModelDemotions"),
                    "rapid continuous velocity changes must still demote");
            });

            Case("C6-runtime-bouncy-bullets-reanchors", delegate {
                // Plain gun prefab has NO BounceProjModifier, runtime projectile gets Bouncy Bullets!
                EtgMultiplayerPlugin sender = Client(1);
                EtgMultiplayerPlugin receiver = Client(2);
                Projectile projectile = ModelShot(sender, 2f);
                projectile.fixtureComponents = new Component[] { new BounceProjModifier() };
                sender.Step();
                byte[] f1 = FirstFrame(sender);
                sender.sent.Clear();
                projectile.sprite.transform.position = new Vector3(2.51f, 3, 4);
                sender.Step();
                byte[] f2 = FirstFrame(sender);
                Require(ReceiveShots(receiver, f1) && ReceiveShots(receiver, f2), "runtime bounce warmup rejected");
                PlayerShotProductionEntry entry = null;
                foreach (PlayerShotProductionEntry v in sender.playerShotProduction.Values) entry = v;
                Require(entry.modelLinear && entry.modelAllowsBounceReanchor, "runtime BounceProjModifier not enabled for reanchor");
                Time.unscaledTime += 0.12f;
                projectile.specRigidbody.Velocity = new Vector2(0f, -10f);
                sender.sent.Clear();
                sender.Step(0.051f);
                byte[] bouncePkt = FirstFrame(sender);
                Require(bouncePkt != null && entry.modelLinear && entry.modelBounceReanchorCount == 1,
                    "runtime bounce did not re-anchor");
                Require(ReceiveShots(receiver, bouncePkt) && OnlyShot(receiver).modelEligible && OnlyShot(receiver).modelBounceReanchors == 1,
                    "receiver rejected runtime bounce re-anchor");
            });

            Case("C6-high-density-nonmodel-adaptive-interval", delegate {
                Require(Math.Abs(PlayerShotNonModelInterval(0) - 0.05f) < 0.0001f, "interval 0");
                Require(Math.Abs(PlayerShotNonModelInterval(48) - 0.05f) < 0.0001f, "interval 48");
                Require(Math.Abs(PlayerShotNonModelInterval(49) - 0.075f) < 0.0001f, "interval 49");
                Require(Math.Abs(PlayerShotNonModelInterval(120) - 0.075f) < 0.0001f, "interval 120");
                Require(Math.Abs(PlayerShotNonModelInterval(121) - 0.10f) < 0.0001f, "interval 121");
                PlayerShotProductionEntry nonModel = new PlayerShotProductionEntry { ended = false, modelLinear = false };
                Require(Math.Abs(PlayerShotModelNextInterval(nonModel, 130) - 0.10f) < 0.0001f, "high density interval not applied");
                nonModel.ended = true;
                Require(Math.Abs(PlayerShotModelNextInterval(nonModel, 130) - 0.05f) < 0.0001f, "ended shot interval must stay 50ms");
            });

            Case("C6-production-pair-model-reset", delegate {
                var p = Client(1);
                var projectile = ModelShot(p, 3);
                p.Step();
                var entry = p.playerShotProductionHead;
                var pair = entry.local;
                var frame = pair.frame;
                var ticket = entry.Ticket;
                Require(entry.modelLinear && entry.modelHasSentSnapshot && entry.modelWarmupsLeft == PlayerShotModelWarmupCount,
                    "initial sample was not anchored");
                var lastSample = entry.sampleMillis;
                ulong version = entry.version;
                p.ForgetLocalPlayerShot(projectile);
                Require(entry.ended && entry.version == version + 1 && entry.sampleMillis == lastSample
                    && entry.replayUntil == Time.unscaledTime + PlayerShotReplayWindow && entry.GetTarget(0).nextFrameAt == Time.unscaledTime,
                    "terminal revision, replay clock or presentation deadline");
                entry.modelCorrectionVisual = entry.modelCorrectionAngle = entry.modelCorrectionPosition = true;
                entry.modelPending = entry.modelAllowsBounceReanchor = entry.neutralShell = true;
                entry.modelWarmupsLeft = entry.modelBounceReanchorCount = entry.modelSentColor = 8;
                entry.modelLastReanchorAt = entry.modelSentScaleX = entry.modelSentScaleY = entry.modelSentHeight = 7;
                entry.modelAnchorVx = entry.modelAnchorVy = entry.modelSentAngle = entry.modelLastSentAt = 6;
                entry.modelSentFlags = 17;
                entry.modelSentSpriteId = 21;
                pair.shell = pair.neutralVisual = pair.modelEligible = pair.modelLinear = pair.visualPrimed = true;
                pair.modelSamples = pair.modelBounceReanchors = pair.appliedColorKey = 4;
                pair.height = pair.firstSeen = pair.modelLastReanchorTime = 7f;
                pair.color = new Color32(11, 22, 33, 44);
                pair.model.Seed(1, 2, 3, 4, 5, 6);
                frame.sequence = frame.sourceMillis = 123;
                frame.clockCalibration = frame.silenceFrame = 8;
                frame.silence = frame.damage = frame.lastPacket = frame.createdAt = frame.receivedAt = 9f;
                p.RemovePlayerShotProduction(ticket);
                Require(entry.lease == 0 && entry.modelSentVersion == 0 && !entry.modelHasSentSnapshot && !entry.modelPending
                    && !entry.modelLinear && !entry.model.valid && !entry.modelCorrectionVisual && !entry.modelCorrectionAngle
                    && !entry.modelCorrectionPosition && !entry.modelAllowsBounceReanchor && !entry.neutralShell
                    && entry.modelAnchorVx == 0 && entry.modelAnchorVy == 0 && entry.modelLastSentAt == 0
                    && entry.modelSentAngle == 0 && entry.modelSentFlags == 0 && entry.modelSentSpriteId == 0
                    && entry.modelSentScaleX == 0 && entry.modelSentScaleY == 0 && entry.modelSentHeight == 0 && entry.modelSentColor == 0
                    && entry.modelWarmupsLeft == 0 && entry.modelBounceReanchorCount == 0 && entry.modelLastReanchorAt == 0
                    && entry.replayListIndex == -1 && entry.TargetCount == 0 && entry.sendDecision == default(PlayerShotSendDecision),
                    "model or delivery state survived return");
                Require(pair.frame == frame && frame.id == 0 && frame.sequence == 0 && frame.sourceMillis == 0
                    && frame.scale.x == 1 && frame.scale.y == 1 && frame.clockCalibration == 0 && frame.silenceFrame == -1
                    && frame.silence == 0 && frame.damage == 0 && frame.lastPacket == 0 && frame.receivedAt == 0 && frame.createdAt == 0
                    && frame.flags == 0 && frame.template == 0 && frame.spriteId == 0 && frame.projectile == null
                    && pair.productionLease == 0 && pair.ownerLease == null && !pair.shell && !pair.neutralVisual && !pair.visualPrimed
                    && pair.mesh == null && pair.visual == null && pair.height == 0 && pair.color.a == 0 && pair.replayUntil == 0
                    && pair.modelSamples == 0 && !pair.model.valid && pair.modelBounceReanchors == 0 && pair.appliedColorKey == 0,
                    "nonvisual pair retained state");
                p.Capture(4);
                Require(entry == p.playerShotProductionHead && entry.local == pair && pair.frame == frame
                    && entry.lease > ticket.lease && entry.modelPending && !entry.GetTarget(0).birthSent, "first sample inherited model");
                p.Step();
                Require(!entry.modelPending && !entry.modelLinear && !entry.modelHasSentSnapshot, "zero-speed pair retained model");
                p.RemovePlayerShotProduction(entry.Ticket);
                ModelShot(p, 6);
                p.Step();
                Require(entry.modelLinear && entry.modelHasSentSnapshot && entry.modelWarmupsLeft == PlayerShotModelWarmupCount
                    && entry.modelSentVersion == entry.version && p.playerShotModelCreated == 2, "nonmodel to model reused stale snapshot");
            });
            Case("C6-model-send-reentry-no-stale-credit", delegate {
                var p = Host();
                ModelShot(p, 3);
                var old = p.playerShotProductionHead.Ticket;
                int pinned = 0;
                p.onSend = delegate {
                    p.onSend = null;
                    p.ClearPlayerShotState();
                    pinned = p.productionPool.detachedEntries;
                    p.hostFloorCounter++;
                    ModelShot(p, 5);
                };
                p.Step();
                var current = p.playerShotProductionHead;
                Require(pinned == 1 && old.entry.pins == 0 && current != old.entry && current.modelPending
                    && !current.modelHasSentSnapshot && current.GetTarget(0).sentVersion == 0 && p.playerShotModelFramesSent == 0
                    && p.playerShotModelCreated == 0 && p.playerShotModelBytesSent == 0 && p.playerShotFramesSent == 1,
                    "physical send credited a stale model or replacement");
                p.Step();
                Require(current.modelHasSentSnapshot && p.playerShotModelCreated == 1 && p.playerShotModelBytesSent > 0,
                    "fresh first sample not credited");
            });
            Case("C6-terminal-between-packed-recipients", delegate {
                var p = Host();
                var one = ModelShot(p, 1);
                ModelShot(p, 2);
                var e = p.playerShotProductionHead;
                uint id = e.id;
                p.onSend = delegate { p.onSend = null; p.ForgetLocalPlayerShot(one); };
                p.Step();
                bool fresh = false;
                for (int i = 1; i < p.sent.Count; i++)
                {
                    byte[] inner = Inner(p.sent[i].data);
                    if (inner[4] != MsgPlayerShots) continue;
                    for (int j = 0; j < (inner[6] & 127); j++)
                    {
                        int at = PlayerShotHeaderSize + j * PlayerShotRecordSize;
                        if (BitConverter.ToUInt32(inner, at) != id) continue;
                        Require((inner[at + 9] & PlayerShotTerminalReplay) != 0, "pre-terminal bytes reused after callback");
                        fresh = true;
                    }
                }
                Require(fresh && !e.modelHasSentSnapshot && p.playerShotModelCreated == 1,
                    "terminal model inherited first dispatch credit");
            });

            Case("C6-teammate-shot-pool-and-dirty-gating", delegate {
                EtgMultiplayerPlugin sender = Client(1);
                EtgMultiplayerPlugin receiver = Client(2);
                ModelShot(sender, 2f);
                sender.Step();
                byte[] pkt1 = FirstFrame(sender);
                uint id1 = BitConverter.ToUInt32(pkt1, PlayerShotHeaderSize);
                Require(ReceiveShots(receiver, pkt1), "pool create 1 failed");
                PlayerShot s1 = OnlyShot(receiver);
                receiver.TickTeammateShots(0f);
                Require(s1.visual != null && s1.visualPrimed, "visual not primed");
                int updatesAfterPrime = s1.visual.updates;
                // Stationary ticks must NOT call UpdateZDepth again
                BraveTime.DeltaTime = 0f;
                receiver.TickTeammateShots(0f);
                receiver.TickTeammateShots(0f);
                Require(s1.visual.updates == updatesAfterPrime,
                    "dirty gating still called UpdateZDepth unconditionally: before=" + updatesAfterPrime + " after=" + s1.visual.updates);
                // Destroy and spawn new shot -> reuses pooled PlayerShot cleanly
                Require(ReceiveEnds(receiver, Terminal(pkt1, 2)), "end 1 failed");
                Require(receiver.teammateShotPool.Count == 1, "destroyed shot not pooled");
                sender.sent.Clear();
                ModelShot(sender, 5f);
                sender.Step();
                byte[] pkt2 = FirstFrame(sender);
                uint id2 = BitConverter.ToUInt32(pkt2, PlayerShotHeaderSize);
                Require(id2 != id1 && ReceiveShots(receiver, pkt2), "pool create 2 failed");
                PlayerShot s2 = OnlyShot(receiver);
                Require(ReferenceEquals(s1, s2) && receiver.teammateShotPoolHits == 1
                    && !s2.visualPrimed && s2.modelBounceReanchors == 0 && s2.frame.id == id2,
                    "pooled PlayerShot not cleanly reused/reset");
            });

            Console.WriteLine("PLAYER-SHOT-MODEL checks=" + checks + " failures=" + failures
                + " native=fixture harmony=0 unity=0 protocol=" + ProtocolRevision);
            return failures == 0 ? 0 : 1;
        }
    }
}
