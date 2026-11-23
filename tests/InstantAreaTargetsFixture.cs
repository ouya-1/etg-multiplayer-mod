using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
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
    }
    public class Component : Object
    {
        private GameObject attached;
        public GameObject gameObject
        {
            get { if (ReferenceEquals(attached, null)) { attached = new GameObject(); attached.Attach(this); } return attached; }
            set { attached = value; }
        }
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class MonoBehaviour : Component
    {
        public int scheduledCoroutines;
        public object StartCoroutine(IEnumerator iterator) { scheduledCoroutines++; return iterator; }
    }
    public class GameObject : Object
    {
        private readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public GameObject() { transform = new Transform { gameObject = this }; }
        public void Attach(Component component) { component.gameObject = this; components.Add(component); }
        public T GetComponent<T>() where T : class { return components.OfType<T>().FirstOrDefault(); }
    }
    public sealed class Transform : Component { public Vector3 position; public Quaternion rotation; public Transform parent; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Quaternion
    {
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float horizontal, float vertical, float depth) { return new Quaternion(); }
    }
    public struct Color { public static Color white { get { return new Color(); } } }
    public static class Mathf
    {
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static float Lerp(float a, float b, float t) { return a + (b - a) * Math.Max(0, Math.Min(1, t)); }
    }
    public static class Time { public static float unscaledTime = 10; }
    public static class Random
    {
        public static float value { get { return .25f; } }
        public static Vector2 insideUnitCircle { get { return Vector2.zero; } }
        public static int Range(int minimum, int maximum) { return minimum; }
    }
    public class HeaderAttribute : Attribute { public HeaderAttribute(string label) { } }
    public class HideInInspector : Attribute { }
}

public class ShowInInspectorIf : Attribute { public ShowInInspectorIf(string name, bool value) { } }
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
}
public enum VectorConversions { Floor }
public static partial class InstantAreaVectors
{
    public static Vector2 XY(this Vector3 value) { return new Vector2(value.x, value.y); }
    public static IntVector2 IntXY(this Vector3 value, VectorConversions conversion)
    { return new IntVector2(Mathf.FloorToInt(value.x), Mathf.FloorToInt(value.y)); }
    public static IntVector2 ToIntVector2(this Vector2 value, VectorConversions conversion)
    { return new IntVector2(Mathf.FloorToInt(value.x), Mathf.FloorToInt(value.y)); }
    public static float ToAngle(this Vector2 value) { return (float)(Math.Atan2(value.y, value.x) * 180 / Math.PI); }
}
namespace Dungeonator
{
    public partial class RoomHandler
    {
        public enum ActiveEnemyType { All, RoomClear }
        public List<AIActor> activeEnemies = new List<AIActor>();
        public List<AIActor> GetActiveEnemies(ActiveEnemyType type) { return activeEnemies; }
        public AIActor GetRandomActiveEnemy(bool includeHarmless) { return activeEnemies.FirstOrDefault(); }
    }
    public class Dungeon : MonoBehaviour { public DungeonData data = new DungeonData(); }
    public class DungeonData
    {
        public readonly RoomHandler first = new RoomHandler(), second = new RoomHandler();
        public bool CheckInBoundsAndValid(IntVector2 cell) { return cell.x >= 0 && cell.x < 500 && cell.y >= 0 && cell.y < 200; }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell)
        { return !CheckInBoundsAndValid(cell) ? null : cell.x < 250 ? first : second; }
    }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer = new PlayerController { IsPrimaryPlayer = true };
    public Dungeon Dungeon = new Dungeon();
}
public class BraveBehaviour : MonoBehaviour { public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody(); }
public class GameActor : BraveBehaviour { public HealthHaver healthHaver; }
public class AIActor : GameActor
{
    public PlayerController CompanionOwner;
    public Vector2 CenterPosition;
    public RoomHandler ParentRoom;
    public bool IsNormalEnemy = true, IsGone, IsHarmlessEnemy, IgnoreForRoomClear, IsWorthShootingAt = true;
    public float LocalTimeScale = 1;
    public BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator();
    public string GetActorName() { return "fixture-enemy"; }
    public void PlayEffectOnActor(GameObject effect, Vector3 offset, bool attached, bool alreadyMiddleCenter) { }
}
public class BehaviorSpeculator : Component { public void Stun(float duration) { } }
public class PlayerController : GameActor
{
    public bool IsPrimaryPlayer;
    public RoomHandler CurrentRoom;
    public Gun CurrentGun;
    public PlayerStats stats = new PlayerStats();
}
public class PlayerStats
{
    public enum StatType { DamageToBosses }
    public float bossMultiplier = 3;
    public float GetStatValue(StatType type) { return bossMultiplier; }
}
public class PunchoutGunController { }
public class Gun : UnityEngine.Object
{
    public int PickupObjectId;
    public object CurrentOwner;
    private void DealDamageToEnemiesInArc() { }
}
public class ProjectileData { public float damage = 7.25f; }
public partial class Projectile : BraveBehaviour
{
    public ProjectileData baseData = new ProjectileData();
    public Gun PossibleSourceGun;
    public bool collidesWithProjectiles, collidesOnlyWithPlayerProjectiles, shouldRotate, AppliesStun;
    public float Speed, StunApplyChance, AppliedStunDuration;
    public CoreDamageTypes damageTypes;
    public Vector2 Direction;
    public BulletScriptBehavior braveBulletScript;
    public int dieCalls;
    protected virtual void Move() { }
    private void CheckBlackPhantomness() { }
    public void DieInAir() { dieCalls++; destroyed = true; }
}
public class BulletScriptBehavior : Component { public Bullet bullet; }
public class Bullet { public float Direction, Speed; }
public class BounceProjModifier : Component
{
    public int numberOfBounces;
    public float percentVelocityToLoseOnBounce;
    public void Bounce(Projectile projectile, Vector2 position) { }
}
public class HomingModifier : Component
{
    private Projectile m_projectile;
    [MethodImpl(MethodImplOptions.NoInlining)] private void ModifyVelocity() { }
}
public class CerebralBoreProjectile : Projectile { [MethodImpl(MethodImplOptions.NoInlining)] private void AcquireTarget() { } }
public class BehaviorBase { protected AIActor m_aiActor; }
public class TargetPlayerBehavior : BehaviorBase
{
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() { }
}
public class SpawnProjModifier : Component
{
    private Projectile p;
    [MethodImpl(MethodImplOptions.NoInlining)] private void Update() { }
}
public class ChainBulletsModifier : Component
{
    [MethodImpl(MethodImplOptions.NoInlining)] private void DoChain(Projectile projectile, SpeculativeRigidbody hit) { }
}
public class PixelCollider { }
public class SpeculativeRigidbody : Component
{
    public Vector2 UnitCenter;
    public readonly List<PixelCollider> PixelColliders = new List<PixelCollider>();
}
[Flags] public enum CoreDamageTypes { None = 0, Fire = 4, Ice = 8 }
public enum DamageCategory { Normal = 0 }
public class HealthHaver : Component
{
    public bool IsBoss, IsDead, vulnerable = true;
    public bool IsAlive { get { return !IsDead; } }
    public float health = 100;
    public int appliedCalls;
    public float GetCurrentHealth() { return health; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ApplyDamage(float damage, Vector2 direction, string sourceName,
        CoreDamageTypes damageTypes = CoreDamageTypes.None, DamageCategory damageCategory = DamageCategory.Normal,
        bool ignoreInvulnerabilityFrames = false, PixelCollider hitPixelCollider = null, bool ignoreDamageCaps = false)
    { appliedCalls++; if (vulnerable) health -= damage; }
}
public static class StaticReferenceManager
{ public static ReadOnlyCollection<Projectile> AllProjectiles = new List<Projectile>().AsReadOnly(); }
public static class BraveTime { public static float DeltaTime = .1f; }
public class Pixelator
{
    public static readonly Pixelator Instance = new Pixelator();
    public void FadeToColor(float duration, Color color, bool reverse, float delay) { }
    public void TimedFreezeFrame(float duration, float delay) { }
}
public class StickyFrictionManager
{
    public static readonly StickyFrictionManager Instance = new StickyFrictionManager();
    public void RegisterCustomStickyFriction(float duration, float amount, bool falloff) { }
}
public static class SpawnManager
{ public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation) { return prefab; } }

namespace EtgMultiplayer
{
    public class ReplicaRootPlayback { public void Restore() { } }
    public struct PeerHandle { }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private PunchoutGunController punchoutDamageController;
        private bool IsClient = true, hosting, sessionStarted = true, settlementPending, settlementFinalized, CheckpointLocalBlocked;
        private byte mySlot = 1;
        private int myFloor = 7, hostFloorCounter = 7;
        private uint sessionEpoch = 2;
        private PeerHandle manualPeer;
        private const int MaxPeers = 3;
        private const string MineCartCrushSource = "Minecart Damage";
        private sealed class EnemyState { public AIActor actor; public int floor; public bool visible, hittable; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private bool BeforePlayerDamage(HealthHaver health, ref object state) { return false; }
        private bool IsGhostDamage(HealthHaver health, string source) { return false; }
        private int SessionPlayerCount() { return 2; }
        private bool LocalCartCrushDamage(HealthHaver health) { return false; }
        private int EnvironmentAttributionSlot() { return -1; }
        private Guid ParticipantForSlot(int slot) { return Guid.Empty; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private byte[] WrapWorldPacket(byte[] packet) { return packet; }
        private void SendTo(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private const string PatchOwner = "etgm.1115.instant-area.fixture";
        private static readonly MethodInfo MoveMethod = AccessTools.Method(typeof(InstantlyDamageAllProjectile), "Move");
        private static readonly List<Visit> visits = new List<Visit>();
        private static readonly List<Damage> damages = new List<Damage>();
        private sealed class Visit { public AIActor actor; public float distance; }
        private sealed class Damage { public HealthHaver health; public float amount; public string source; }
        private static int checks, failures, errors;
        private sealed class FixtureAssertion : Exception { public FixtureAssertion(string message) : base(message) { } }
        private static void Require(bool value, string message) { if (!value) throw new FixtureAssertion(message); }
        private static bool Near(float actual, float expected) { return Math.Abs(actual - expected) < .0001f; }
        public static void ObserveEnemy(AIActor a, float b) { visits.Add(new Visit { actor = a, distance = b }); }
        public static void ObserveDamage(HealthHaver __instance, float damage, string sourceName)
        { damages.Add(new Damage { health = __instance, amount = damage, source = sourceName }); }
        private static void Check(string name, Action body)
        {
            checks++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (FixtureAssertion error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
        }
        private static EtgMultiplayerPlugin Fresh()
        {
            visits.Clear(); damages.Clear();
            GameManager.Instance = new GameManager();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = GameManager.Instance.Dungeon.data.second;
            Instance = new EtgMultiplayerPlugin();
            return Instance;
        }
        private AIActor Enemy(int id, float horizontal = 13, float vertical = 14, int floor = 7, bool replica = true)
        {
            AIActor actor = new AIActor { CenterPosition = new Vector2(horizontal, vertical), healthHaver = new HealthHaver(),
                ParentRoom = GameManager.Instance.Dungeon.data.second };
            actor.transform.position = new Vector3(horizontal, vertical, 0);
            if (replica) actor.gameObject.Attach(new NetworkEnemyReplica());
            enemyStates.Add(id, new EnemyState { actor = actor, floor = floor });
            return actor;
        }
        private static InstantlyDamageAllProjectile Shot(int gunId = 481)
        {
            GameManager.Instance.PrimaryPlayer.CurrentGun = new Gun { PickupObjectId = gunId };
            InstantlyDamageAllProjectile shot = new InstantlyDamageAllProjectile {
                Owner = GameManager.Instance.PrimaryPlayer, damageTypes = CoreDamageTypes.Fire | CoreDamageTypes.Ice,
                DoesCameraFlash = true, DoesRadialSlow = gunId == 618,
                RadialSlowTimeModifier = 0, RadialSlowHoldTime = 1, RadialSlowOutTime = .5f };
            shot.transform.position = new Vector3(10, 10, 0);
            return shot;
        }
        private static void Move(InstantlyDamageAllProjectile shot)
        {
            MoveMethod.Invoke(shot, null);
            Require(shot.dieCalls == 1, "complete Move did not reach terminal DieInAir");
        }
        private bool SentIds(params int[] expected)
        { return sent.Select(packet => (int)BitConverter.ToUInt16(packet, 8)).OrderBy(value => value).SequenceEqual(expected.OrderBy(value => value)); }
        private void RequirePacket(int id, float amount, int gunId)
        {
            byte[] packet = sent.Single(value => BitConverter.ToUInt16(value, 8) == id);
            uint sequence = BitConverter.ToUInt32(packet, 12);
            PendingEnemyHit pending;
            Require(packet.Length == 32 && BitConverter.ToUInt32(packet, 0) == 0x4D475445 && packet[4] == 0x20
                && packet[5] == 1 && packet[6] == 0 && packet[7] == 0 && BitConverter.ToUInt16(packet, 10) == ushort.MaxValue
                && sequence != 0 && Near(BitConverter.ToSingle(packet, 16), amount)
                && Near(BitConverter.ToSingle(packet, 20), 0) && Near(BitConverter.ToSingle(packet, 24), 0)
                && BitConverter.ToInt32(packet, 28) == 12, "actual queued payload fields differ");
            Require(pendingEnemyHits.TryGetValue(sequence, out pending)
                && pending.floor == 7 && pending.epoch == 2 && Near(pending.nextSend, 10.15f) && Near(pending.expires, 14),
                "actual pending hit metadata differs");
        }
        private static void NativeFallback(string mode)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            AIActor native = plugin.Enemy(70, replica: false);
            AIActor replica = plugin.Enemy(71);
            GameManager.Instance.Dungeon.data.first.activeEnemies.Add(native);
            InstantlyDamageAllProjectile shot = Shot();
            if (mode == "host") { plugin.IsClient = false; plugin.hosting = true; }
            if (mode == "offline") { plugin.IsClient = false; plugin.sessionStarted = false; }
            if (mode == "inactive") plugin.sessionStarted = false;
            if (mode == "foreign") shot.Owner = new PlayerController();
            if (mode == "nonplayer") shot.Owner = new AIActor();
            if (mode == "missing") Instance = null;
            Move(shot);
            Require(visits.Count == 1 && visits[0].actor == native && Near(visits[0].distance, 5), "fallback lost native activeEnemies or action distance");
            Require(plugin.sent.Count == 0 && damages.Count == 1 && replica.healthHaver.appliedCalls == 0,
                "fallback selected replicas or queued foreign damage");
            int applied = mode == "foreign" || mode == "nonplayer" || mode == "inactive" ? 0 : 1;
            Require(native.healthHaver.appliedCalls == applied, "fallback damage authority behavior changed");
        }
        public static int Main()
        {
            try
            {
                Harmony harmony = new Harmony(PatchOwner);
                new EtgMultiplayerPlugin().InstallPlayerProjectileTargetHooks(harmony);
                harmony.Patch(AccessTools.Method(typeof(InstantlyDamageAllProjectile), "ProcessEnemy"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveEnemy"));
                harmony.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveDamage") { priority = Priority.First });
                harmony.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NetworkDamagePrefix"));
            }
            catch (Exception error) { Console.WriteLine("ERROR installation | " + error); return 2; }

            Check("installer-move", delegate {
                Patches patches = Harmony.GetPatchInfo(MoveMethod);
                Require(patches != null && patches.Transpilers.Any(patch => patch.owner == PatchOwner), "instant Move installer hook missing");
            });
            foreach (int gunId in new[] { 481, 618 })
            {
                int selectedGun = gunId;
                Check(gunId == 481 ? "camera481-normal" : "megaflash618-normal", delegate {
                    EtgMultiplayerPlugin plugin = Fresh();
                    AIActor first = plugin.Enemy(11), second = plugin.Enemy(12, 16, 18);
                    InstantlyDamageAllProjectile shot = Shot(selectedGun);
                    Move(shot);
                    Require(plugin.SentIds(11, 12), "normal replicas did not reach actual hit packets");
                    Require(visits.Count == 2 && damages.Count == 2 && plugin.enemyHitsReported == 2,
                        "Move/ProcessEnemy/QueueEnemyHit chain did not execute twice");
                    plugin.RequirePacket(11, 7.25f, selectedGun); plugin.RequirePacket(12, 7.25f, selectedGun);
                    Require(first.healthHaver.appliedCalls == 0 && second.healthHaver.appliedCalls == 0,
                        "client locally applied modeled health damage");
                    Require(first.scheduledCoroutines == (selectedGun == 618 ? 1 : 0), "native ProcessEnemy slow scheduling branch changed");
                });
            }
            Check("floor-room-replica", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor selected = plugin.Enemy(21);
                plugin.Enemy(22, floor: 6); plugin.Enemy(23, horizontal: 260); plugin.Enemy(24, replica: false);
                plugin.Enemy(25, horizontal: -1); plugin.Enemy(26).destroyed = true;
                plugin.enemyStates.Add(27, new EnemyState { floor = 7 });
                AIActor native = plugin.Enemy(28, replica: false);
                GameManager.Instance.Dungeon.data.first.activeEnemies.Add(native);
                Move(Shot());
                Require(plugin.SentIds(21), "current floor room replica membership was not selected");
                Require(visits.Count == 1 && visits[0].actor == selected && native.healthHaver.appliedCalls == 0,
                    "native activeEnemies or stale ParentRoom leaked into local selection");
                plugin = Fresh();
                AIActor sameRoom = plugin.Enemy(29, horizontal: 248, vertical: 14);
                AIActor otherRoom = plugin.Enemy(30, horizontal: 251, vertical: 14);
                InstantlyDamageAllProjectile roomBoundaryShot = Shot();
                roomBoundaryShot.transform.position = new Vector3(249, 10, 0);
                Move(roomBoundaryShot);
                Require(plugin.SentIds(29), "same-room replica was not selected near room boundary");
                Require(visits.Count == 1 && visits[0].actor == sameRoom
                    && otherRoom.healthHaver.appliedCalls == 0,
                    "same-radius replica from another room bypassed room filtering");
            });
            Check("native-normal-gone-health", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                plugin.Enemy(31); plugin.Enemy(32).IsNormalEnemy = false; plugin.Enemy(33).IsGone = true;
                plugin.Enemy(34).healthHaver = null; plugin.Enemy(35).healthHaver.destroyed = true;
                Move(Shot());
                Require(plugin.SentIds(31), "native normal gone health filter lost its eligible target");
                Require(visits.Count == 5 && damages.Count == 1, "filters moved out of native ProcessEnemy or changed");
            });
            Check("native-no-extra-filters", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor actor = plugin.Enemy(41);
                actor.IsHarmlessEnemy = true; actor.IgnoreForRoomClear = true; actor.IsWorthShootingAt = false;
                actor.healthHaver.IsDead = true; actor.healthHaver.vulnerable = false;
                Move(Shot());
                Require(plugin.SentIds(41), "non-native target filters suppressed the native damage request");
                Require(!plugin.enemyStates[41].visible && !plugin.enemyStates[41].hittable && damages.Count == 1,
                    "fixture did not exercise invisible unhittable native eligibility");
            });
            Check("strict-radius-distance", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor near = plugin.Enemy(51), inside = plugin.Enemy(52, 109.5f, 10);
                plugin.Enemy(53, 110, 10); plugin.Enemy(54, 110.5f, 10);
                Move(Shot());
                Require(plugin.SentIds(51, 52), "strict 100 radius did not select exactly inside targets");
                Require(visits.Count == 2 && Near(visits.Single(value => value.actor == near).distance, 5)
                    && Near(visits.Single(value => value.actor == inside).distance, 99.5f), "action received squared or fabricated distance");
            });
            Check("damage-source-multiplier", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor normal = plugin.Enemy(61), boss = plugin.Enemy(62);
                boss.healthHaver.IsBoss = true;
                Move(Shot());
                Require(plugin.SentIds(61, 62), "normal and boss damage did not reach actual hit packets");
                Require(damages.Count == 2 && damages.All(value => value.source == "primaryplayer" && Near(value.amount, 7.25f)),
                    "native ModifiedDamage or OwnerName was replaced before authority");
                plugin.RequirePacket(61, 7.25f, 481); plugin.RequirePacket(62, 21.75f, 481);
                Require(normal.healthHaver.health == 100 && boss.healthHaver.health == 100, "client mutated health");
            });
            Check("selection-refresh", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor moved = plugin.Enemy(81); plugin.Enemy(82, horizontal: 263);
                Move(Shot());
                Require(plugin.SentIds(81), "first Move did not select its current room");
                moved.CenterPosition = new Vector2(13, 14); plugin.enemyStates[81].floor = 6;
                InstantlyDamageAllProjectile shot = Shot(); shot.transform.position = new Vector3(260, 10, 0);
                visits.Clear(); Move(shot);
                Require(plugin.SentIds(81, 82) && visits.Count == 1 && visits[0].actor == plugin.enemyStates[82].actor,
                    "second Move reused old room or floor candidates");
            });
            Check("adapter-radius-contract", delegate {
                MethodInfo adapter = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerProjectileNearbyEnemyAction");
                Require(adapter != null, "nearby action adapter missing");
                foreach (bool client in new[] { true, false })
                {
                    EtgMultiplayerPlugin plugin = Fresh(); plugin.IsClient = client;
                    AIActor center = plugin.Enemy(91, 10, 10), far = plugin.Enemy(92, 210, 10);
                    RoomHandler room = GameManager.Instance.Dungeon.data.first;
                    room.activeEnemies.AddRange(new[] { center, far, null, new AIActor { destroyed = true } });
                    InstantlyDamageAllProjectile shot = Shot();
                    Action<AIActor, float> action = ObserveEnemy;
                    adapter.Invoke(null, new object[] { room, new Vector2(10, 10), 0f, action, shot });
                    Require(visits.Count == 0, "zero radius included its center");
                    adapter.Invoke(null, new object[] { room, new Vector2(10, 10), -1f, action, shot });
                    Require(visits.Count == 2 && Near(visits.Single(value => value.actor == center).distance, 0)
                        && Near(visits.Single(value => value.actor == far).distance, 200), "negative radius or actual distance changed");
                }
            });
            Check("host-fallback", delegate { NativeFallback("host"); });
            Check("offline-fallback", delegate { NativeFallback("offline"); NativeFallback("inactive"); });
            Check("foreign-fallback", delegate { NativeFallback("foreign"); });
            Check("nonplayer-fallback", delegate { NativeFallback("nonplayer"); });
            Check("missing-plugin-fallback", delegate { NativeFallback("missing"); });
            Check("native-null-active-list", delegate {
                EtgMultiplayerPlugin plugin = Fresh(); plugin.IsClient = false;
                GameManager.Instance.Dungeon.data.first.activeEnemies = null;
                Move(Shot());
                Require(visits.Count == 0 && damages.Count == 0 && plugin.sent.Count == 0, "native null activeEnemies behavior changed");
            });
            Check("native-query-unpatched", delegate {
                EtgMultiplayerPlugin plugin = Fresh(); plugin.Enemy(101);
                AIActor native = new AIActor { CenterPosition = new Vector2(13, 14) };
                RoomHandler room = GameManager.Instance.Dungeon.data.first; room.activeEnemies.Add(native);
                room.ApplyActionToNearbyEnemies(new Vector2(10, 10), 100, ObserveEnemy);
                Require(visits.Count == 1 && visits[0].actor == native && Near(visits[0].distance, 5),
                    "unrelated native room query was globally redirected");
            });
            Check("owner-source-controls", delegate {
                foreach (string source in new[] { "primaryplayer", "secondaryplayer", "fixture-enemy", "projectile" })
                {
                    EtgMultiplayerPlugin plugin = Fresh(); plugin.IsClient = false; plugin.sessionStarted = false;
                    AIActor actor = plugin.Enemy(111, replica: false);
                    GameManager.Instance.Dungeon.data.first.activeEnemies.Add(actor);
                    InstantlyDamageAllProjectile shot = Shot();
                    if (source == "secondaryplayer") shot.Owner = new PlayerController();
                    if (source == "fixture-enemy") shot.Owner = new AIActor();
                    if (source == "projectile") shot.Owner = null;
                    Move(shot);
                    Require(damages.Count == 1 && damages[0].source == source && Near(damages[0].amount, 7.25f)
                        && actor.healthHaver.appliedCalls == 1 && plugin.sent.Count == 0, "native owner source fallback changed");
                }
            });
            Console.WriteLine("INSTANT_AREA cases=" + checks + " failures=" + failures + " errors=" + errors + " nativeUnity=false");
            return errors > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }
}
