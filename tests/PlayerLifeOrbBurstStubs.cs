using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Dungeonator;
using UnityEngine;

// Unity / Gungeon boundary for the Life Orb burst fixture (#1138).
//
// Only engine and game-type shapes live here.  Every product algorithm under test
// (the transpiler, the room adapter, the damage adapter, BeforeEnemyDamage,
// QueueEnemyHit, BuildHitAck, LifeOrbHitAckPrefix, ConfirmLifeOrbHit) is extracted
// verbatim from src/ by test_lifeorb_burst_temp.ps1 and compiled against this
// boundary.  Where a shape matters for correctness the comment says which
// decompiled member it mirrors.
namespace UnityEngine
{
    public class Object
    {
        public string name;
        public bool destroyed;
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return RuntimeHelpers.GetHashCode(this); }
        public static void Destroy(Object value, float delay = 0f) { if (!ReferenceEquals(value, null)) value.destroyed = true; }
    }
    public class Component : Object
    {
        private GameObject attached;
        public virtual GameObject gameObject
        {
            get { if (ReferenceEquals(attached, null)) { attached = new GameObject(); attached.Attach(this); } return attached; }
            set { attached = value; }
        }
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>() where T : class { return new T[0]; }
    }
    public class Behaviour : Component { public bool enabled = true; }
    public class MonoBehaviour : Behaviour
    {
        public Coroutine StartCoroutine(IEnumerator iterator) { return FixtureScheduler.Start(iterator); }
    }
    public sealed class Coroutine { }
    public sealed class GameObject : Object
    {
        private readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public bool activeSelf = true, activeInHierarchy = true;
        public GameObject gameObject { get { return this; } }
        public GameObject(string label = "fixture")
        {
            name = label;
            transform = new Transform { gameObject = this };
        }
        public void Attach(Component component) { component.gameObject = this; components.Add(component); }
        public T AddComponent<T>() where T : Component
        { T component = (T)Activator.CreateInstance(typeof(T), true); Attach(component); return component; }
        public T GetComponent<T>() where T : class { foreach (Component item in components) if (item is T) return item as T; return null; }
        public T GetComponentInChildren<T>() where T : class { return GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>() where T : class { return new T[0]; }
        public void SetActive(bool value) { activeSelf = activeInHierarchy = value; }
    }
    public sealed class Transform : Component
    {
        public Vector3 position;
        public Vector3 localPosition;
        public Quaternion rotation;
        public Transform parent;
        // The real product's IsNetworkEnemyReplica walks the transform chain and
        // calls GetComponent on each Transform, so a Transform must resolve to its
        // own GameObject's components (not a freshly created one).
        private GameObject owner;
        public override GameObject gameObject
        {
            get { return ReferenceEquals(owner, null) ? base.gameObject : owner; }
            set { owner = value; }
        }
        public Transform Find(string label) { return null; }
        public Vector3 TransformPoint(Vector3 value) { return position + value; }
        public void SetParent(Transform value) { parent = value; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public Vector2 normalized { get { return magnitude == 0 ? zero : this / magnitude; } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator *(Vector2 value, float scalar) { return new Vector2(value.x * scalar, value.y * scalar); }
        public static Vector2 operator /(Vector2 value, float scalar) { return new Vector2(value.x / scalar, value.y / scalar); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 up { get { return new Vector3(0, 1, 0); } }
        public static Vector3 back { get { return new Vector3(0, 0, -1); } }
        public static Vector3 one { get { return new Vector3(1, 1, 1); } }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
        public static Vector3 operator *(Vector3 value, float scalar) { return new Vector3(value.x * scalar, value.y * scalar, value.z * scalar); }
        public static Vector3 operator /(Vector3 value, float scalar) { return new Vector3(value.x / scalar, value.y / scalar, value.z / scalar); }
        public static Vector3 Lerp(Vector3 start, Vector3 end, float amount)
        { return start + (end - start) * amount; }
        public Vector3 Quantize(float step)
        {
            return new Vector3((float)Math.Round(x / step) * step,
                (float)Math.Round(y / step) * step, (float)Math.Round(z / step) * step);
        }
    }
    public struct Quaternion
    {
        public float zDegrees;
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float pitch, float yaw, float roll) { return new Quaternion { zDegrees = roll }; }
    }
    public struct Color { public float r, g, b, a; }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static float Quantize(float value, float step) { return (float)Math.Round(value / step) * step; }
    }
    public struct IntVector2
    {
        public int x, y;
        public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
        // DungeonData keys rooms by cell, so value equality is required for the
        // lookup the adapter performs (the real IntVector2 is a value type too).
        public override bool Equals(object other)
        { return other is IntVector2 && ((IntVector2)other).x == x && ((IntVector2)other).y == y; }
        public override int GetHashCode() { return (x * 73856093) ^ (y * 19349663); }
        public static bool operator ==(IntVector2 left, IntVector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(IntVector2 left, IntVector2 right) { return !(left == right); }
    }
}

namespace Dungeonator
{
    // The radius contract every Life Orb selection case depends on.  Mirrors
    // decompiled/Dungeonator/RoomHandler.cs:4065-4088 exactly: a private
    // activeEnemies list, strict `sqrMagnitude < radius*radius`, negative radius =
    // unlimited, and the callback receives the real linear distance.
    public class RoomHandler
    {
    // The real list is private in Dungeonator/RoomHandler.cs and only the room's
    // own lifecycle adds to it.  The fixture needs to observe and seed it, so it
    // is public here; the product adapter must never depend on that difference.
    public readonly List<AIActor> activeEnemies = new List<AIActor>();
        public int applyCalls;
        public string name;
        public void ApplyActionToNearbyEnemies(Vector2 position, float radius, Action<AIActor, float> lambda)
        {
            applyCalls++;
            float squared = radius * radius;
            if (activeEnemies == null) return;
            for (int i = 0; i < activeEnemies.Count; i++)
            {
                if ((bool)activeEnemies[i])
                {
                    bool hit = radius < 0f;
                    Vector2 offset = activeEnemies[i].CenterPosition - position;
                    if (!hit) hit = offset.sqrMagnitude < squared;
                    if (hit) lambda(activeEnemies[i], offset.magnitude);
                }
            }
        }
    }
    public class Dungeon { public DungeonData data = new DungeonData(); }
    public class DungeonData
    {
        public readonly Dictionary<IntVector2, RoomHandler> rooms = new Dictionary<IntVector2, RoomHandler>();
        // The fixture registers only the cells it places.  A cell has to be
        // registered explicitly, as in the real dungeon where a cell's
        // parentRoom is what names its owner.
        public bool CheckInBoundsAndValid(IntVector2 cell) { return rooms.ContainsKey(cell); }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell)
        { RoomHandler room; return rooms.TryGetValue(cell, out room) ? room : null; }
    }
}

public class Header : Attribute { public Header(string value) { } }
public class ShowInInspectorIf : Attribute { public ShowInInspectorIf(string name, bool value) { } }
public class BraveBehaviour : MonoBehaviour
{
    public Projectile attachedProjectile;
    public Projectile projectile { get { return attachedProjectile; } }
    public SpeculativeRigidbody specRigidbody;
    protected virtual void OnDestroy() { }
}
public class GameActor : BraveBehaviour { }
public class AIActor : GameActor
{
    public bool IsNormalEnemy = true, IsGone;
    public Vector2 CenterPosition;
    public HealthHaver healthHaver;
    public readonly List<GameObject> playedEffects = new List<GameObject>();
    public GameObject PlayEffectOnActor(GameObject prefab, Vector3 offset, bool attached = true)
    {
        if (prefab == null) return null;
        playedEffects.Add(prefab);
        return new GameObject("effect");
    }
    public static implicit operator bool(AIActor value) { return !ReferenceEquals(value, null) && !value.destroyed; }
}
public class PlayerController : GameActor
{
    public string ActorName = "Player ID 0";
    public Gun CurrentGun;
    public RoomHandler CurrentRoom;
    public PlayerStats stats = new PlayerStats();
    public delegate void DealtDamageCallback(PlayerController source, float damage, bool fatal, HealthHaver target);
    public event DealtDamageCallback OnDealtDamageContext;
    public readonly List<GameObject> playedEffects = new List<GameObject>();
    public GameObject PlayEffectOnActor(GameObject prefab, Vector3 offset, bool attached = true)
    {
        if (prefab == null) return null;
        playedEffects.Add(prefab);
        return new GameObject("effect");
    }
    public void RaiseDealtDamage(float damage, bool fatal, HealthHaver target)
    { if (OnDealtDamageContext != null) OnDealtDamageContext(this, damage, fatal, target); }
}
public class PunchoutGunController { }
public class Gun : BraveBehaviour
{
    public int PickupObjectId = 595;
    public PlayerController CurrentOwner;
    public string idleAnimation = "idle";
    public int idleAnimationPlays;
    public event Action<PlayerController, Gun, bool> OnReloadPressed;
    public void RaiseReloadPressed(PlayerController owner, bool reloadSomething)
    { if (OnReloadPressed != null) OnReloadPressed(owner, this, reloadSomething); }
    public void PlayIdleAnimation() { idleAnimationPlays++; }
    public Transform barrelOffset = new Transform();
}
public class HealthHaver : BraveBehaviour
{
    public AIActor aiActor;
    public float currentHealth = 100f;
    public bool IsDead, IsBoss, vulnerable = true;
    public int calls;
    public float lastDamage;
    public Vector2 lastDirection;
    public string lastSource;
    public CoreDamageTypes lastTypes;
    public DamageCategory lastCategory;
    public bool lastFrames, lastCaps;
    public PixelCollider lastCollider;
    public bool IsAlive { get { return !IsDead; } }
    public bool IsVulnerable { get { return vulnerable; } }
    public float GetCurrentHealth() { return currentHealth; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ApplyDamage(float damage, Vector2 direction, string sourceName,
        CoreDamageTypes damageTypes = CoreDamageTypes.None, DamageCategory damageCategory = DamageCategory.Normal,
        bool ignoreInvulnerabilityFrames = false, PixelCollider hitPixelCollider = null, bool ignoreDamageCaps = false)
    {
        calls++;
        lastDamage = damage; lastDirection = direction; lastSource = sourceName;
        lastTypes = damageTypes; lastCategory = damageCategory;
        lastFrames = ignoreInvulnerabilityFrames; lastCollider = hitPixelCollider; lastCaps = ignoreDamageCaps;
        if (vulnerable)
        {
            currentHealth = Math.Max(0f, currentHealth - damage);
            if (currentHealth <= 0f) IsDead = true;
        }
    }
}
public class PixelCollider { public Vector2 UnitBottomLeft, UnitDimensions, UnitCenter; }
public class SpeculativeRigidbody : MonoBehaviour
{
    public Vector2 UnitCenter;
    public readonly List<PixelCollider> PixelColliders = new List<PixelCollider>();
}
[Flags] public enum CoreDamageTypes { None = 0, Fire = 4, Ice = 8, Poison = 0x10 }
public enum DamageCategory { Normal = 0, DoT = 1, Collision = 2, Environment = 3, BlackBullet = 4, Unstoppable = 5 }
public class Projectile : BraveBehaviour
{
    public string OwnerName = "primaryplayer";
    public PlayerController Owner;
    public tk2dBaseSprite sprite;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public tk2dSpriteAnimator spriteAnimator;
}
public class tk2dBaseSprite : Behaviour { }
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dTiledSprite : tk2dBaseSprite { }
public class tk2dSpriteAnimator { public string CurrentClip; }
public class BeamController : Component { }
public class TrailController : Component { }
public class PlayerStats
{
    public enum StatType { DamageToBosses }
    public float bossMultiplier = 3f;
    public float GetStatValue(StatType type) { return bossMultiplier; }
}
public class NetworkEnemyReplica : MonoBehaviour { }
public class GameManager : UnityEngine.Object
{
    public static bool hasInstance = true;
    public static GameManager Instance;
    public static bool HasInstance { get { return hasInstance; } }
    public PlayerController PrimaryPlayer;
    public Dungeonator.Dungeon Dungeon;
}
public static class SpawnManager
{
    public static readonly List<GameObject> spawned = new List<GameObject>();
    public static readonly List<GameObject> despawned = new List<GameObject>();
    public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation)
    { GameObject instance = new GameObject("vfx"); spawned.Add(instance); return instance; }
    public static GameObject SpawnVFX(GameObject prefab)
    { GameObject instance = new GameObject("vfx"); spawned.Add(instance); return instance; }
    public static bool Despawn(GameObject instance) { despawned.Add(instance); return true; }
}
public static class FixtureScheduler
{
    private sealed class Job { public IEnumerator iterator; public float due; }
    private static readonly List<Job> jobs = new List<Job>();
    public static Coroutine Start(IEnumerator iterator)
    { jobs.Add(new Job { iterator = iterator, due = Time.unscaledTime }); return new Coroutine(); }
    public static int Pending { get { return jobs.Count; } }
    public static void Advance(float seconds)
    {
        Time.unscaledTime += seconds;
        for (int i = jobs.Count - 1; i >= 0; i--)
        {
            if (Time.unscaledTime < jobs[i].due) continue;
            if (!jobs[i].iterator.MoveNext()) { jobs.RemoveAt(i); continue; }
            object current = jobs[i].iterator.Current;
            jobs[i].due = Time.unscaledTime + (current is WaitForSeconds ? ((WaitForSeconds)current).seconds : 0f);
        }
    }
    public static void Clear() { jobs.Clear(); }
}
public sealed class WaitForSeconds { public readonly float seconds; public WaitForSeconds(float value) { seconds = value; } }
public static class FixtureVectors
{
    public static Vector2 XY(this Vector3 value) { return new Vector2(value.x, value.y); }
    public static Vector3 ToVector3ZUp(this Vector2 value) { return new Vector3(value.x, value.y, 0); }
}

namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public PeerHandle(int value) { id = value; }
        public bool IsValid { get { return id != 0; } }
        public bool Equals(PeerHandle other) { return id == other.id; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return id; }
        public static implicit operator PeerHandle(int value) { return new PeerHandle(value); }
        public static implicit operator int(PeerHandle value) { return value.id; }
    }

    // Boundary members BeforeEnemyDamage reads that are not part of the Life Orb
    // path.  They are declarations only: each reports the offline/solo default, so
    // the real product branch structure is preserved without inventing behaviour.
    public partial class EtgMultiplayerPlugin
    {
        private const string MineCartCrushSource = "Minecart Damage";
        private const int MaxPeers = 3;
        private const uint Magic = 0x31475445;
        private bool IsClient = true, sessionStarted = true, hosting;
        private bool settlementPending, settlementFinalized;
        private byte mySlot = 1;
        private int myFloor = 4, hostFloorCounter = 4, applyingEffectSlot = -1, effectCauseSlot = -1;
        private float effectCauseUntil;
        private uint sessionEpoch = 1;
        private static EtgMultiplayerPlugin Instance;
        private PunchoutGunController punchoutDamageController;
        private PeerHandle manualPeer = new PeerHandle(100);
        private long pendingEnemyHitsDroppedNoSession, enemyHitsReported;
        private long hostHitRequestsReceived, hostHitNoSuchEnemy, hostHitWrongFloor, hostHitActorGone;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<byte[]> fixtureSent = new List<byte[]>();
        private const int WorldEnvelopeSize = 36;
        private const ushort LifeOrbGunId = 595;
        private byte[] WrapWorldPacket(byte[] inner)
        {
            byte[] packet = new byte[WorldEnvelopeSize + inner.Length];
            Array.Copy(inner, 0, packet, WorldEnvelopeSize, inner.Length);
            return packet;
        }
        private void SendTo(byte[] packet, PeerHandle target) { fixtureSent.Add(packet); }
        private void LogBoth(string message) { }
        // Same shape as the product's own helper (Mod.cs:166/8622), needed by
        // the extracted BuildHitAck.  24 bytes, not 22: [20] anim, [21] sprX,
        // [22..23] floor.
        private const int PacketSize = 24;
        private static byte[] BuildPacket(byte type, byte slot, Vector3 pos,
            byte identity = 0, byte anim = 0, ushort floor = 0)
        {
            byte[] packet = new byte[PacketSize];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = type; packet[5] = slot; packet[7] = 255;
            return packet;
        }
        private bool CheckpointLocalBlocked { get { return false; } }
        private static bool IsFinite(float value)
        { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private bool IsGhostDamage(HealthHaver health, string source) { return false; }
        private int SessionPlayerCount() { return 1; }
        private bool LocalCartCrushDamage(HealthHaver health) { return false; }
        private int EnvironmentAttributionSlot() { return -1; }
        private Guid ParticipantForSlot(int slot) { return Guid.Empty; }
        private sealed class EnemyState
        {
            public AIActor actor;
            public int floor;
            public string guid;
        }
        private sealed class DamageObservation
        {
            public int slot;
            public Guid participantId;
            public EnemyState enemy;
            public float healthBefore;
            public bool wasDead;
            public bool explicitCause;
            public bool devolverErasure;
        }
        // Fixture-side helpers.  They only inspect or seed state; every decision
        // under test still runs through the extracted product members above.
        internal const uint FixtureMagic = Magic;
        internal const byte FixtureMsgEnemyHitAck = MsgEnemyHitAck;
        internal const byte FixtureRevision = 255;
        public static void ResetFixture() { Instance = null; }
        public static void UseFixtureInstance(EtgMultiplayerPlugin plugin) { Instance = plugin; }
        public void RegisterFixtureEnemy(int id, AIActor actor, int floor)
        {
            EnemyState state = new EnemyState();
            state.actor = actor; state.floor = floor;
            enemyStates[id] = state;
        }
        public uint FixtureLastHitSequence() { return nextHitSequence; }
        public int FixturePendingCount() { return pendingEnemyHits.Count; }
        public long FixtureDelivered() { return lifeOrbConfirmDelivered; }
        public long FixtureDedup() { return lifeOrbConfirmDedup; }
        // BuildHitAck is the product's own ACK layout.  The fixture keeps its
        // byte-for-byte wrapper so the ACK under test is not hand-written.
        public static byte[] FixtureBuildHitAck(uint sequence, int id, float applied, float remaining)
        {
#if LIFEORB_BURST_1138
            return BuildHitAck(sequence, id, applied, remaining);
#else
            byte[] ack = new byte[24];
            Array.Copy(BitConverter.GetBytes(Magic), 0, ack, 0, 4);
            ack[4] = MsgEnemyHitAck;
            ack[5] = 0; ack[6] = 1; ack[7] = 255;
            Array.Copy(BitConverter.GetBytes(sequence), 0, ack, 8, 4);
            Array.Copy(BitConverter.GetBytes(applied), 0, ack, 12, 4);
            Array.Copy(BitConverter.GetBytes(remaining), 0, ack, 16, 4);
            Array.Copy(BitConverter.GetBytes((ushort)id), 0, ack, 20, 2);
            return ack;
#endif
        }
        public byte FixturePendingFlags(uint sequence)
        {
            PendingEnemyHit pending;
            return pendingEnemyHits.TryGetValue(sequence, out pending)
                ? pending.packet[WireProtocol.EnvelopeSize + 6] : (byte)0;
        }
        public float FixturePendingDamage()
        {
            long highest = 0;
            uint sequence = 0;
            foreach (uint key in pendingEnemyHits.Keys) if (key > highest) { highest = key; sequence = key; }
            PendingEnemyHit pending;
            if (!pendingEnemyHits.TryGetValue(sequence, out pending)) return -1f;
            int inner = WireProtocol.EnvelopeSize;
            float damage = BitConverter.ToSingle(pending.packet, inner + 16);
            return damage;
        }
        public int FixturePendingTarget()
        {
            long highest = 0;
            uint sequence = 0;
            foreach (uint key in pendingEnemyHits.Keys) if (key > highest) { highest = key; sequence = key; }
            PendingEnemyHit pending;
            if (!pendingEnemyHits.TryGetValue(sequence, out pending)) return -1;
            return BitConverter.ToUInt16(pending.packet, WireProtocol.EnvelopeSize + 8);
        }
        // Exercise only the real product prefix.  The pending removal lives in
        // HandleWorldPacket's MsgEnemyHitAck branch; this fixture does not call
        // that dispatcher, so it must not perform the removal on its behalf.
        public void FixtureApplyAckPrefix(byte[] ack)
        {
            LifeOrbHitAckPrefix(ack, manualPeer);
        }
        // The product's ACK dispatcher branch (EtgMultiplayerMod.cs:7056-7059)
        // is one statement; the fixture invokes it only after a type gate, never
        // as a substitute for the branch itself.
        public bool FixtureDispatchAck(byte[] ack)
        {
            if (ack == null || ack.Length < 22 || ack[4] != MsgEnemyHitAck) return false;
#if LIFEORB_BURST_1138
            HandleEnemyHitAck(ack);
#else
            // The pre-fix baseline has no named ACK dispatcher member; this is a
            // baseline-only stand-in for the one-line removal, never used in Current.
            pendingEnemyHits.Remove(BitConverter.ToUInt32(ack, 8));
#endif
            return true;
        }
        public void FixtureOrdinaryHit(AIActor actor, float damage)
        {
            object observation = null;
            BeforeEnemyDamage(actor.healthHaver, damage, Vector2.zero, "primaryplayer",
                CoreDamageTypes.None, DamageCategory.Normal, false, null, false, 0, ref observation);
        }
        // A non-burst pending hit, so the ACK prefix reaches ConfirmLifeOrbHit
        // instead of returning at the 0x10 suppression branch.
        public uint FixtureOrdinaryPendingHit(AIActor actor, float damage)
        {
            FixtureOrdinaryHit(actor, damage);
            return nextHitSequence;
        }
    }
    public static class WireProtocol
    {
        public const int EnvelopeSize = 36;
        public const byte MsgWorldEnvelope = 0x0F;
        public const byte Revision = 255;
    }
}
