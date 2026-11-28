using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null); }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class Transform
    {
        public Vector3 position, localScale = new Vector3(1, 1, 1);
        public Quaternion rotation = Quaternion.identity;
        public Transform parent;
        public Vector3 localPosition { get { return position; } set { position = value; } }
    }
    public class GameObject : Object
    {
        public string name;
        public Transform transform = new Transform();
        public readonly Dictionary<Type, Component> Components = new Dictionary<Type, Component>();
        public GameObject(string value) { name = value; }
        public T Add<T>() where T : Component, new()
        {
            T value = new T { gameObject = this };
            Components.Add(typeof(T), value);
            GameActor actor = value as GameActor;
            if (actor != null) actor.sprite.gameObject = this;
            return value;
        }
        public T GetComponent<T>() where T : class
        {
            foreach (Component value in Components.Values) if (value is T) return value as T;
            return null;
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public Vector2 normalized { get { float length = (float)Math.Sqrt(x * x + y * y); return length == 0 ? zero : new Vector2(x / length, y / length); } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public static float Distance(Vector2 left, Vector2 right) { Vector2 delta = left - right; return (float)Math.Sqrt(delta.x * delta.x + delta.y * delta.y); }
        public Vector3 ToVector3ZUp(float height) { return new Vector3(x, y, height); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
    }
    public struct Quaternion
    {
        public float x, y, z, w;
        public Quaternion(float pitch, float yaw, float roll, float scalar) { x = pitch; y = yaw; z = roll; w = scalar; }
        public static Quaternion identity { get { return new Quaternion(0, 0, 0, 1); } }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
        public static Color white { get { return new Color(1, 1, 1, 1); } }
    }
    public static class Random { public static Vector2 insideUnitCircle { get { return Vector2.zero; } } }
}

public static class NativeExtensions
{
    public static Vector3 ToVector3ZUp(this Vector2 value) { return new Vector3(value.x, value.y, value.y); }
    public static Vector2 XY(this Vector3 value) { return value; }
    public static Color WithAlpha(this Color value, float alpha) { value.a = alpha; return value; }
    public static Dungeonator.RoomHandler GetAbsoluteRoom(this Vector3 value) { return Dungeonator.RoomHandler.Current; }
    public static Vector3 QuantizeFloor(this Vector3 value, float interval) { return value; }
}
public static class BraveTime { public static float DeltaTime = 0.02f; }
public class tk2dBaseSprite : Component
{
    public enum Anchor { MiddleCenter }
    public Vector3 scale = new Vector3(1, 1, 1);
    public float HeightOffGround;
    public bool FlipX, FlipY, IsPerpendicular;
    public Vector2 WorldCenter { get { return transform.position; } }
    public void PlaceAtPositionByAnchor(Vector3 position, Anchor anchor) { transform.position = position; }
    public void AttachRenderer(tk2dBaseSprite component) { }
}
public class HealthHaver : UnityEngine.Object
{
    public int Hits;
    public void ApplyDamage(float amount, Vector2 direction, string source, int types) { Hits++; }
}
public class PixelCollider { public Vector2 UnitCenter; }
public class SpeculativeRigidbody : UnityEngine.Object { public PixelCollider HitboxPixelCollider; }
public class SmartOverheadVFXController : Component { public void Initialize(PlayerController player, Vector3 offset) { } }
public class BraveBehaviour : Component
{
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}
public partial class GameActor : BraveBehaviour
{
    private Vector2 centerPosition;
    public Vector2 CenterPosition
    {
        get { return centerPosition; }
        set { centerPosition = value; if (sprite != null && sprite.gameObject != null) sprite.transform.position = new Vector3(value.x, value.y, value.y); }
    }
    public HealthHaver healthHaver = new HealthHaver();
    public void AttachRenderer(tk2dBaseSprite component) { }
}
public class PlayerController : GameActor { public Vector3 unadjustedAimPoint; public Gun CurrentGun; }
public class AIActor : GameActor { public bool IsNormalEnemy = true, isActiveAndEnabled = true; }
public class PickupObject : Component { public int PickupObjectId; }
public class PlayerItem : PickupObject { }
public class PassiveItem : PickupObject { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public class Gun : PickupObject
{
    public bool CanCriticalFire;
    private Projectile critical;
    public int CriticalReads;
    public Projectile CriticalReplacementProjectile
    {
        get { CriticalReads++; return critical; }
        set { critical = value; }
    }
    public Projectile DefaultProjectile;
}
public class PickupObjectDatabase
{
    public static PickupObjectDatabase Instance = new PickupObjectDatabase();
    public readonly List<PickupObject> Objects = new List<PickupObject>();
    public static UnityEngine.Object GetById(int id)
    { return id >= 0 && id < Instance.Objects.Count ? Instance.Objects[id] : null; }
    internal void Put(Gun gun)
    {
        while (Objects.Count <= gun.PickupObjectId) Objects.Add(null);
        Objects[gun.PickupObjectId] = gun;
    }
    internal EtgMultiplayer.CompatPickupWireMap BuildMap(params Gun[] declared)
    {
        var catalog = new EtgMultiplayer.CompatPickupCatalog();
        Gun[] stock = new Gun[EtgMultiplayer.CompatPickupWireMap.FirstExternal];
        foreach (Gun gun in Objects)
        {
            if (gun == null) continue;
            if (gun.PickupObjectId < stock.Length) stock[gun.PickupObjectId] = gun;
            else catalog.Register("fixture:" + gun.gameObject.name, gun.PickupObjectId);
        }
        var ids = new HashSet<int>();
        foreach (Gun gun in declared) ids.Add(gun.PickupObjectId);
        var map = EtgMultiplayer.CompatPickupWireMap.Build(Objects, catalog);
        map.BindShadowGuns(Objects, stock, catalog, ids);
        return map;
    }
}
public class Projectile : Component
{
    private GameActor owner;
    public GameActor Owner
    {
        get { return owner; }
        set
        {
            owner = value;
            PlayerController player = value as PlayerController;
            if (player != null && PossibleSourceGun == null) PossibleSourceGun = player.CurrentGun;
        }
    }
    public Gun PossibleSourceGun;
    public float ModifiedDamage = 100;
    public string OwnerName = "owner";
    public int damageTypes;
    public Vector2 LastVelocity;
    public bool ThrowAfterDeath;
    protected virtual void Move() { }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void RunMove() { Move(); }
    public void HandleKnockback(object body, PlayerController player, bool killedTarget) { }
    public void DieInAir(bool suppressInAirEffects = false, bool allowActorSpawns = true,
        bool allowProjectileSpawns = true, bool killedEarly = false)
    {
        GameObject effect = ((InstantDamageOneEnemyProjectile)this).DamagedEnemyVFX;
        if (effect != null)
        {
            GameObject first = SpawnManager.SpawnVFX(effect, new Vector3(1, 2, 3), Quaternion.identity);
            first.transform.position = new Vector3(21, 22, 23);
            first.GetComponent<tk2dBaseSprite>().HeightOffGround = 0.9f;
            first.GetComponent<tk2dBaseSprite>().FlipY = true;
            GameObject second = SpawnManager.SpawnVFX(effect, new Vector3(4, 5, 6), Quaternion.identity, true);
            second.transform.position = new Vector3(31, 32, 33);
            second.transform.rotation = new Quaternion(0, 0, 0.6f, 0.8f);
            second.transform.localScale = new Vector3(1.3f, 1.4f, 1.5f);
            second.GetComponent<tk2dBaseSprite>().scale = new Vector3(2, 3, 4);
            second.GetComponent<tk2dBaseSprite>().HeightOffGround = 1.25f;
            second.GetComponent<tk2dBaseSprite>().FlipX = true;
            second.GetComponent<tk2dBaseSprite>().IsPerpendicular = true;
            SpawnManager.SpawnVFX(SpawnManager.Unrelated, new Vector3(99, 99, 99), Quaternion.identity);
        }
        if (ThrowAfterDeath) throw new InvalidOperationException("fixture native death failure");
    }
}
namespace Dungeonator
{
    public class RoomHandler
    {
        public enum ActiveEnemyType { All }
        public static RoomHandler Current;
        public List<AIActor> Enemies = new List<AIActor>();
        public int Queries;
        public List<AIActor> GetActiveEnemies(ActiveEnemyType type) { Queries++; return Enemies; }
    }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
    public Dungeon Dungeon = new Dungeon();
}
public class Dungeon { public void StartCoroutine(IEnumerator routine) { throw new Exception("ambient excluded from installed resource scope"); } }
public class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    internal readonly List<EtgMultiplayer.InstantSingleVisualWire.Call> Calls = new List<EtgMultiplayer.InstantSingleVisualWire.Call>();
    public void FadeToColor(float duration, Color color, bool reverse = false, float hold = 0)
    {
        Calls.Add(new EtgMultiplayer.InstantSingleVisualWire.Call { Kind = 1, Duration = duration, Hold = hold,
            Color = color, Options = (byte)(reverse ? 1 : 0) });
    }
    public void TimedFreezeFrame(float duration, float hold)
    {
        Calls.Add(new EtgMultiplayer.InstantSingleVisualWire.Call { Kind = 4, Duration = duration, Hold = hold });
    }
}
public class StickyFrictionManager
{
    public static StickyFrictionManager Instance = new StickyFrictionManager();
    internal readonly List<EtgMultiplayer.InstantSingleVisualWire.Call> Calls = new List<EtgMultiplayer.InstantSingleVisualWire.Call>();
    public void RegisterCustomStickyFriction(float length, float magnitude, bool falloff, bool ignoreFrictReduction = false)
    {
        Calls.Add(new EtgMultiplayer.InstantSingleVisualWire.Call { Kind = 2, Duration = length, Hold = magnitude,
            Options = (byte)((falloff ? 1 : 0) | (ignoreFrictReduction ? 2 : 0)) });
    }
}
public partial class SpawnManager : UnityEngine.Object
{
    private static SpawnManager m_instance = new SpawnManager();
    public Transform VFX = new Transform();
    public static GameObject Unrelated = new GameObject("unrelated");
    public static readonly List<GameObject> Spawned = new List<GameObject>();
    public static readonly List<bool> PoolOptions = new List<bool>();
    public static readonly List<GameObject> Prefabs = new List<GameObject>();
    private static GameObject Create(GameObject prefab, Vector3 position, Quaternion rotation, bool ignoresPools)
    {
        GameObject result = new GameObject(prefab.name + " clone");
        result.Add<tk2dBaseSprite>(); result.transform.position = position; result.transform.rotation = rotation;
        Spawned.Add(result); PoolOptions.Add(ignoresPools); Prefabs.Add(prefab);
        return result;
    }
    private static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent, bool ignoresPools = false)
    { return Create(prefab, position, rotation, ignoresPools); }
    private static GameObject Spawn(GameObject prefab, Transform parent, bool ignoresPools = false)
    { return Create(prefab, Vector3.zero, Quaternion.identity, ignoresPools); }
    public static void Reset() { Spawned.Clear(); PoolOptions.Clear(); Prefabs.Clear(); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        private const ushort NoRemoteGun = ushort.MaxValue;
        private CompatPickupWireMap pickupWireMap;
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting = true, ready = true;
        private byte mySlot;
        private int manualPeer = 10, hostFloorCounter = 7;
        private uint currentEnvelopeBinding = 111;
        private sealed class Peer { internal int assignedSlot, handle; internal uint originBinding; }
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly List<byte[]> Sent = new List<byte[]>();
        private readonly List<int> Destinations = new List<int>();
        private uint WrappedBinding;
        private bool LocalVitalsReady() { return ready; }
        private Peer PlayerShotPeer(int slot) { Peer value; return peers.TryGetValue(slot, out value) ? value : null; }
        private void SendWorldPacket(byte[] packet, int target) { Sent.Add(packet); Destinations.Add(target); }
        private void BroadcastWorldPacket(byte[] packet) { Sent.Add(packet); Destinations.Add(-1); }
        private byte[] WrapPoseForOrigin(byte[] packet, ushort floor, uint binding) { WrappedBinding = binding; return packet; }
        private void SendTo(byte[] packet, int target) { Sent.Add(packet); Destinations.Add(target); }

        private static int checks, failures;
        private static void Check(bool accepted, string description)
        {
            checks++;
            if (!accepted) { failures++; Console.WriteLine("FAIL " + description); }
        }
        private static bool Equal(Vector3 left, Vector3 right) { return left.x == right.x && left.y == right.y && left.z == right.z; }
        private static bool Equal(Quaternion left, Quaternion right) { return left.x == right.x && left.y == right.y && left.z == right.z && left.w == right.w; }
        private static void ResetEndpoints()
        {
            SpawnManager.Reset(); Pixelator.Instance.Calls.Clear(); StickyFrictionManager.Instance.Calls.Clear();
        }
        private static InstantDamageOneEnemyProjectile Source(Gun gun, Gun reportedSource = null)
        {
            InstantDamageOneEnemyProjectile value = new GameObject("critical root without Sprite").Add<InstantDamageOneEnemyProjectile>();
            value.Owner = GameManager.Instance.PrimaryPlayer;
            if (reportedSource != null) value.PossibleSourceGun = reportedSource;
            value.DoesWhiteFlash = InstantSingleResource.White; value.DoesStickyFriction = InstantSingleResource.Sticky;
            value.DoesCameraFlash = InstantSingleResource.Camera; value.DoesAmbientVFX = InstantSingleResource.Ambient;
            value.StickyFrictionDuration = InstantSingleResource.Duration;
            value.DamagedEnemyVFX = ((InstantDamageOneEnemyProjectile)gun.CriticalReplacementProjectile).DamagedEnemyVFX;
            return value;
        }
        private static EtgMultiplayerPlugin Receiver(byte slot, uint binding, params Gun[] declared)
        {
            EtgMultiplayerPlugin receiver = new EtgMultiplayerPlugin { currentEnvelopeBinding = binding,
                pickupWireMap = PickupObjectDatabase.Instance.BuildMap(declared) };
            receiver.peers[slot] = new Peer { assignedSlot = slot, originBinding = binding, handle = slot + 10 };
            return receiver;
        }
        private static bool Deliver(EtgMultiplayerPlugin receiver, byte[] packet)
        {
            Check(InstantSingleVisualWire.Valid(packet, ProtocolRevision), "dispatcher accepts source body");
            Instance = receiver;
            return receiver.ReceiveInstantSingleVisual(packet);
        }
        private static bool RejectAddress(EtgMultiplayerPlugin receiver, byte[] packet)
        {
            try { return !Deliver(receiver, packet); }
            catch (NullReferenceException) { return false; }
        }
        private static void CheckCodec(byte[] valid)
        {
            Check(valid.Length == 256, "actual white sticky three poses body is 256 bytes");
            Check(InstantSingleVisualWire.Valid(valid, ProtocolRevision), "codec accepts actual source frame");
            Check(!InstantSingleVisualWire.Valid(null, ProtocolRevision), "codec rejects null");
            byte[] truncated = new byte[valid.Length - 1]; Array.Copy(valid, truncated, truncated.Length);
            Check(!InstantSingleVisualWire.Valid(truncated, ProtocolRevision), "codec rejects truncation");
            foreach (int offset in new[] { 0, 4, 5, 6, 16, 17, 18, 19, 20, 21, 22, 76 })
            {
                byte[] changed = (byte[])valid.Clone(); changed[offset] = 255;
                Check(!InstantSingleVisualWire.Valid(changed, ProtocolRevision), "codec rejects malformed byte " + offset);
            }
            byte[] wrongRevision = (byte[])valid.Clone(); wrongRevision[7] ^= 1;
            Check(!InstantSingleVisualWire.Valid(wrongRevision, ProtocolRevision), "codec rejects mismatched revision");
            foreach (int offset in new[] { 24, 80 })
            {
                byte[] changed = (byte[])valid.Clone(); Array.Copy(BitConverter.GetBytes(float.NaN), 0, changed, offset, 4);
                Check(!InstantSingleVisualWire.Valid(changed, ProtocolRevision), "codec rejects NaN " + offset);
            }
            InstantSingleVisualWire.Frame maximum = InstantSingleVisualWire.ReadValidated(valid);
            maximum.Calls = new InstantSingleVisualWire.Call[4]; maximum.Poses = new InstantSingleVisualWire.Pose[16];
            for (int index = 0; index < 4; index++) maximum.Calls[index] = new InstantSingleVisualWire.Call { Kind = InstantSingleVisualWire.Friction };
            byte[] limit = InstantSingleVisualWire.Build(maximum, ProtocolRevision);
            Check(limit.Length == 1092 && limit.Length < 1200 && InstantSingleVisualWire.Valid(limit, ProtocolRevision), "maximum bounded frame fits Event body");
        }

        private static Gun ExternalCritical(int localId, string effectName)
        {
            Gun gun = new GameObject("critical").Add<Gun>();
            gun.PickupObjectId = localId; gun.CanCriticalFire = true;
            var critical = new GameObject("replacement").Add<InstantDamageOneEnemyProjectile>();
            critical.DamagedEnemyVFX = new GameObject(effectName); gun.CriticalReplacementProjectile = critical;
            var ordinary = new GameObject("ordinary").Add<InstantDamageOneEnemyProjectile>();
            ordinary.DamagedEnemyVFX = new GameObject("wrong ordinary effect"); gun.DefaultProjectile = ordinary;
            return gun;
        }

        private static void CheckExternalCritical()
        {
            PickupObjectDatabase.Instance = new PickupObjectDatabase();
            Gun source = ExternalCritical(1100, "source VFX"); PickupObjectDatabase.Instance.Put(source);
            var sender = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1, pickupWireMap = PickupObjectDatabase.Instance.BuildMap(source) };
            Instance = sender; ResetEndpoints(); Source(source, source).RunMove();
            byte[] packet = sender.Sent[0];
            var frame = InstantSingleVisualWire.ReadValidated(packet);
            Check(frame.GunId == CompatPickupWireMap.FirstExternal && frame.Poses.Length > 0,
                "local external critical capture sends wire ID, not local ID");

            PickupObjectDatabase.Instance = new PickupObjectDatabase();
            Gun local = ExternalCritical(1900, "receiver VFX"); PickupObjectDatabase.Instance.Put(local);
            var expected = ((InstantDamageOneEnemyProjectile)local.CriticalReplacementProjectile).DamagedEnemyVFX;
            var receiver = Receiver(1, 111); receiver.peers[2] = new Peer { assignedSlot = 2, handle = 12 };
            int reads = local.CriticalReads;
            Instance = receiver; ResetEndpoints();
            receiver.HandleInstantSingleVisualUplink(packet, receiver.peers[1]);
            Check(receiver.FromWireGunId(frame.GunId) == local.PickupObjectId && local.CriticalReads == reads
                && receiver.Sent.Count == 0 && !receiver.instantSingleVisualSeen.ContainsKey(1)
                && SpawnManager.Spawned.Count == 0 && Pixelator.Instance.Calls.Count == 0 && StickyFrictionManager.Instance.Calls.Count == 0,
                "mapped but undeclared gun cannot read or replay native critical VFX");

            receiver = Receiver(1, 111, local); ResetEndpoints();
            frame.GunId = local.PickupObjectId;
            Check(!Deliver(receiver, InstantSingleVisualWire.Build(frame, ProtocolRevision)) && local.CriticalReads == reads
                && SpawnManager.Spawned.Count == 0 && !receiver.instantSingleVisualSeen.ContainsKey(1),
                "approved local ID is not a wire address");
            PickupObjectDatabase.Instance.Put(ExternalCritical(local.PickupObjectId, "later replacement VFX"));
            Check(Deliver(receiver, packet) && local.CriticalReads > reads && SpawnManager.Prefabs.Count == frame.Poses.Length
                && SpawnManager.Prefabs.TrueForAll(prefab => prefab == expected),
                "approved external wire ID replays pre-approved receiver local critical VFX");
        }

        private static void RunCases()
        {
            GameManager.Instance.PrimaryPlayer = new GameObject("local player").Add<PlayerController>();
            GameManager.Instance.PrimaryPlayer.unadjustedAimPoint = new Vector3(9, 12, 0);
            AIActor nearest = new GameObject("chosen").Add<AIActor>(); nearest.CenterPosition = new Vector2(9, 12);
            AIActor other = new GameObject("other").Add<AIActor>(); other.CenterPosition = new Vector2(80, 90);
            Dungeonator.RoomHandler.Current = new Dungeonator.RoomHandler();
            Dungeonator.RoomHandler.Current.Enemies.Add(other); Dungeonator.RoomHandler.Current.Enemies.Add(nearest);
            Gun gun = new GameObject("gun537").Add<Gun>(); gun.PickupObjectId = 537; gun.CanCriticalFire = true;
            InstantDamageOneEnemyProjectile template = new GameObject("replacement").Add<InstantDamageOneEnemyProjectile>();
            template.DamagedEnemyVFX = new GameObject("Firework");
            gun.CriticalReplacementProjectile = template;
            PickupObjectDatabase.Instance.Put(gun);
            InstantDamageOneEnemyProjectile ordinary = new GameObject("ordinary module trap").Add<InstantDamageOneEnemyProjectile>();
            ordinary.DamagedEnemyVFX = new GameObject("WRONG ordinary module effect"); gun.DefaultProjectile = ordinary;
            Gun mainGun = new GameObject("ordinary main gun").Add<Gun>(); mainGun.PickupObjectId = 41;
            mainGun.CanCriticalFire = true;
            InstantDamageOneEnemyProjectile mainCritical = new GameObject("main critical").Add<InstantDamageOneEnemyProjectile>();
            mainCritical.DamagedEnemyVFX = ordinary.DamagedEnemyVFX;
            mainGun.CriticalReplacementProjectile = mainCritical;
            GameManager.Instance.PrimaryPlayer.CurrentGun = mainGun;
            PickupObjectDatabase.Instance.Put(mainGun);
            Gun alternate = new GameObject("source761 actual occurrence fixture").Add<Gun>(); alternate.PickupObjectId = 761;
            alternate.CanCriticalFire = false;
            alternate.CriticalReplacementProjectile = template; alternate.DefaultProjectile = ordinary;
            PickupObjectDatabase.Instance.Put(alternate);
            EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1, hosting = false,
                pickupWireMap = PickupObjectDatabase.Instance.BuildMap() };
            Instance = sender;
            sender.InstallInstantSingleVisualHooks(new Harmony("etgm.instant.single.visual.fixture"));
            ResetEndpoints();
            InstantDamageOneEnemyProjectile source = Source(gun, mainGun);
            Check(source.GetComponent<tk2dBaseSprite>() == null, "installed projectile root has no sprite");
            source.RunMove();
            Check(nearest.healthHaver.Hits == 1 && other.healthHaver.Hits == 0, "actual native target selection and damage endpoint unchanged");
            Check(Pixelator.Instance.Calls.Count == 1 && StickyFrictionManager.Instance.Calls.Count == 1, "local original callbacks execute exactly once");
            Check(sender.Sent.Count == 1 && sender.Destinations[0] == sender.manualPeer, "one reliable flow body per Move");
            byte[] packet = sender.Sent[0];
            CheckCodec(packet);
            InstantSingleVisualWire.Frame frame = InstantSingleVisualWire.ReadValidated(packet);
            Check(frame.GunId == 537 && frame.Slot == 1 && frame.Sequence == 1, "critical VFX resolves gun database address instead of primary PossibleSourceGun");
            bool bothCallbacks = frame.Calls.Length == 2 && frame.Calls[0].Kind == 1 && frame.Calls[1].Kind == 2;
            Check(bothCallbacks, "only performed callbacks captured in native order");
            Check(bothCallbacks && frame.Calls[0].Color.a == 0.25f && frame.Calls[0].Duration == 0.1f
                && frame.Calls[0].Hold == 0.1f && frame.Calls[0].Options == 1
                && frame.Calls[1].Duration == InstantSingleResource.Duration && frame.Calls[1].Hold == 0
                && frame.Calls[1].Options == 1, "actual white and sticky parameters captured");
            Check(frame.Poses.Length == 3, "all three SpawnVFX overload instances captured");
            GameObject[] local = SpawnManager.Spawned.ToArray();
            if (frame.Poses.Length == 3)
            {
                Check(Equal(frame.Poses[0].Position, new Vector3(9, 12, 12)), "actor final placement captured after SpawnVFX");
                Check(Equal(frame.Poses[1].Position, new Vector3(21, 22, 23)) && Equal(frame.Poses[2].Position, new Vector3(31, 32, 33)), "death final placements captured after SpawnVFX");
            }
            int queries = Dungeonator.RoomHandler.Current.Queries;
            ResetEndpoints();
            EtgMultiplayerPlugin receiver = Receiver(1, 111);
            Check(Deliver(receiver, packet), "receiver accepts origin");
            Check(SpawnManager.Spawned.Count == 3, "receiver replays each actual instance");
            Check(Pixelator.Instance.Calls.Count == 1 && StickyFrictionManager.Instance.Calls.Count == 1, "receiver replays actual callbacks exactly once");
            Check(Dungeonator.RoomHandler.Current.Queries == queries && nearest.healthHaver.Hits == 1, "receiver performs no target selection or gameplay");
            for (int index = 0; index < Math.Min(3, SpawnManager.Spawned.Count); index++)
            {
                GameObject replay = SpawnManager.Spawned[index];
                Check(SpawnManager.Prefabs[index] == template.DamagedEnemyVFX, "receiver resolves critical replacement prefab " + index);
                Check(Equal(replay.transform.position, local[index].transform.position)
                    && Equal(replay.transform.rotation, local[index].transform.rotation)
                    && Equal(replay.transform.localScale, local[index].transform.localScale), "receiver preserves final transform " + index);
                tk2dBaseSprite actual = local[index].GetComponent<tk2dBaseSprite>(), replayed = replay.GetComponent<tk2dBaseSprite>();
                Check(Equal(actual.scale, replayed.scale) && actual.HeightOffGround == replayed.HeightOffGround
                    && actual.FlipX == replayed.FlipX && actual.FlipY == replayed.FlipY
                    && actual.IsPerpendicular == replayed.IsPerpendicular, "receiver preserves sprite placement " + index);
            }
            Check(SpawnManager.PoolOptions.Count == 3 && SpawnManager.PoolOptions[2], "four argument pool option preserved");
            int spawnedCount = SpawnManager.Spawned.Count;
            Check(!Deliver(receiver, packet) && SpawnManager.Spawned.Count == spawnedCount, "duplicate origin sequence rejected");
            receiver.ClearInstantSingleVisualSlot(1);
            Check(Deliver(receiver, packet), "slot clear removes dedup entry");
            receiver.ClearInstantSingleVisual();
            Check(Deliver(receiver, packet), "full clear removes dedup entry");
            receiver.ClearInstantSingleVisual();
            frame.GunId = 761;
            Check(!Deliver(receiver, InstantSingleVisualWire.Build(frame, ProtocolRevision)), "disabled duplicate critical pointer address is rejected");
            frame.GunId = 537;
            frame.GunId = 987654;
            int beforeAddress = SpawnManager.Spawned.Count;
            Check(RejectAddress(receiver, InstantSingleVisualWire.Build(frame, ProtocolRevision)), "receiver rejects missing critical address");
            Check(SpawnManager.Spawned.Count == beforeAddress && !receiver.instantSingleVisualSeen.ContainsKey(1), "rejected address leaves no effects or dedup entry");
            Projectile criticalSaved = gun.CriticalReplacementProjectile;
            gun.CriticalReplacementProjectile = new GameObject("wrong component").Add<Projectile>();
            frame.GunId = 537;
            Check(RejectAddress(receiver, InstantSingleVisualWire.Build(frame, ProtocolRevision)), "receiver rejects wrong critical component");
            gun.CriticalReplacementProjectile = null;
            Check(RejectAddress(receiver, packet), "receiver rejects missing critical projectile");
            gun.CriticalReplacementProjectile = criticalSaved;
            GameObject effectSaved = template.DamagedEnemyVFX;
            template.DamagedEnemyVFX = null;
            Check(RejectAddress(receiver, packet), "receiver rejects missing critical VFX");
            template.DamagedEnemyVFX = effectSaved;
            Check(Deliver(receiver, packet), "valid event remains available after address rejection");
            receiver.peers[1].originBinding = 222;
            Check(!Deliver(receiver, packet), "stale envelope binding rejected");
            receiver.currentEnvelopeBinding = 222;
            Check(Deliver(receiver, packet), "new binding accepts reused sequence");
            receiver.IsClient = true; receiver.mySlot = 1;
            receiver.ClearInstantSingleVisual();
            Check(!Deliver(receiver, packet), "own origin echo skipped");
            receiver = Receiver(1, 111); receiver.peers[2] = new Peer { assignedSlot = 2, originBinding = 222, handle = 12 };
            Instance = receiver;
            receiver.HandleInstantSingleVisualUplink(packet, receiver.peers[1]);
            Check(receiver.Sent.Count == 1 && receiver.Destinations[0] == 12 && receiver.WrappedBinding == 111
                && receiver.Sent[0][5] == 1, "uplink relay preserves source binding and excludes origin");
            receiver.HandleInstantSingleVisualUplink(packet, receiver.peers[1]);
            Check(receiver.Sent.Count == 1, "duplicate uplink not relayed");
            receiver.ClearInstantSingleVisual(); receiver.currentEnvelopeBinding = 222;
            receiver.HandleInstantSingleVisualUplink(packet, receiver.peers[1]);
            receiver.currentEnvelopeBinding = 111; receiver.HandleInstantSingleVisualUplink(packet, receiver.peers[2]);
            Check(receiver.Sent.Count == 1, "uplink rejects wrong binding and wrong slot");
            Instance = sender; sender.Sent.Clear(); ResetEndpoints();
            source = Source(alternate, mainGun); source.StickyFrictionDuration = 0.83f;
            source.DoesWhiteFlash = false; source.DoesCameraFlash = true;
            source.RunMove(); frame = InstantSingleVisualWire.ReadValidated(sender.Sent[0]);
            Check(frame.GunId == 537, "disabled duplicated pointer and primary PossibleSourceGun resolve actual enabled 537 source");
            Check(frame.Calls.Length == 3 && frame.Calls[0].Kind == 2 && frame.Calls[1].Kind == 4 && frame.Calls[2].Kind == 2
                && frame.Calls[0].Duration == 0.125f && frame.Calls[0].Options == 0
                && frame.Calls[1].Duration == 0.25f && frame.Calls[1].Hold == 0.125f
                && frame.Calls[2].Duration == 0.83f, "branch fixture preserves performed camera and mutated sticky parameters");
            sender.Sent.Clear(); ResetEndpoints();
            Dungeonator.RoomHandler.Current.Enemies.Clear();
            source = Source(gun); source.RunMove();
            frame = InstantSingleVisualWire.ReadValidated(sender.Sent[0]);
            Check(frame.Calls.Length == 2 && frame.Calls[0].Kind == 1 && frame.Calls[1].Kind == 2
                && frame.Poses.Length == 2, "no target retains actual white sticky and both death instances");
            receiver = Receiver(1, 111); ResetEndpoints();
            Check(Deliver(receiver, sender.Sent[0]) && Pixelator.Instance.Calls.Count == 1
                && StickyFrictionManager.Instance.Calls.Count == 1 && SpawnManager.Spawned.Count == 2,
                "no target receiver needs no enemy to replay white sticky and death visuals");
            Dungeonator.RoomHandler.Current.Enemies.Add(nearest);
            Instance = sender;
            sender.Sent.Clear(); source = Source(gun); source.ThrowAfterDeath = true;
            bool threw = false;
            try { source.RunMove(); } catch (InvalidOperationException) { threw = true; }
            Check(threw && sender.Sent.Count == 1 && instantSingleVisualScope == null, "finalizer flushes performed visuals and preserves original exception");
            int count = sender.Sent.Count;
            SpawnManager.SpawnVFX(template.DamagedEnemyVFX);
            Check(sender.Sent.Count == count && instantSingleVisualScope == null, "spawn outside Move has no capture");
            sender.Sent.Clear(); source = Source(gun); source.DoesWhiteFlash = false; source.DoesStickyFriction = false;
            source.DamagedEnemyVFX = null; source.RunMove();
            Check(sender.Sent.Count == 0, "unperformed visual fields produce no event");
            sender.Sent.Clear(); source = Source(gun); source.Owner = other; source.RunMove();
            Check(sender.Sent.Count == 0, "foreign owner is not captured");
            sender.Sent.Clear(); source = Source(gun); source.PossibleSourceGun = null; source.RunMove();
            Check(sender.Sent.Count == 1 && InstantSingleVisualWire.ReadValidated(sender.Sent[0]).GunId == 537,
                "missing PossibleSourceGun does not prevent VFX address resolution");
            sender.ready = false; sender.Sent.Clear(); source = Source(gun); source.RunMove();
            Check(sender.Sent.Count == 0, "inactive session source is not captured");
            sender.ready = true; sender.IsClient = false; sender.Sent.Clear(); source.RunMove();
            Check(sender.Sent.Count == 1 && sender.Sent[0][5] == 0 && sender.Destinations[sender.Destinations.Count - 1] == -1, "host source broadcasts slot zero");
        }

        public static int Main()
        {
            try { RunCases(); CheckExternalCritical(); }
            catch (Exception error) { failures++; Console.WriteLine("ERROR " + error); }
            Console.WriteLine("INSTANT_SINGLE_VISUAL checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
