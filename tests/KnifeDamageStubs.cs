using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace UnityEngine
{
    public sealed class HeaderAttribute : Attribute { public HeaderAttribute(string text) { } }
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static void Destroy(Object value) { value.destroyed = true; }
        public static GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            GameObject clone = new GameObject(); clone.transform.position = position;
            clone.AddComponent<tk2dSprite>(); clone.AddComponent<tk2dSpriteAnimator>(); clone.AddComponent<SpeculativeRigidbody>();
            return clone;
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
        public bool isActiveAndEnabled { get { return enabled && gameObject.activeInHierarchy; } }
    }
    public class Transform : Component { public Vector3 position; public Transform parent; }
    public class GameObject : Object
    {
        public bool activeInHierarchy = true;
        public readonly Transform transform;
        private readonly List<Component> components = new List<Component>();
        public GameObject(string name = "fixture") { transform = new Transform { gameObject = this }; }
        public T AddComponent<T>() where T : Component, new()
        { T component = new T { gameObject = this }; components.Add(component); return component; }
        public T GetComponent<T>() where T : class
        { foreach (Component component in components) if (component is T) return component as T; return null; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 right { get { return new Vector3(1, 0, 0); } }
        public Vector3 normalized
        {
            get { float length = (float)Math.Sqrt(x * x + y * y + z * z); return length == 0 ? zero : this * (1 / length); }
        }
        public static explicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public static Vector3 operator +(Vector3 left, Vector3 right)
        { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator -(Vector3 left, Vector3 right)
        { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
        public static Vector3 operator *(Vector3 value, float scale) { return new Vector3(value.x * scale, value.y * scale, value.z * scale); }
        public static bool operator ==(Vector3 left, Vector3 right) { return left.x == right.x && left.y == right.y && left.z == right.z; }
        public static bool operator !=(Vector3 left, Vector3 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector3 && this == (Vector3)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode(); }
    }
    public struct Quaternion
    {
        private float degrees;
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float horizontal, float vertical, float depth) { return new Quaternion { degrees = depth }; }
        public static Vector3 operator *(Quaternion rotation, Vector3 value)
        {
            double angle = rotation.degrees * Math.PI / 180;
            return new Vector3((float)(value.x * Math.Cos(angle) - value.y * Math.Sin(angle)),
                (float)(value.x * Math.Sin(angle) + value.y * Math.Cos(angle)), value.z);
        }
    }
    public static class Mathf { public static float Max(float left, float right) { return Math.Max(left, right); } }
    public static class Time { public static float unscaledTime; }
    public static class Random { public static int Range(int low, int high) { return low; } }
}
public static class FixtureVectors { public static Vector3 WithZ(this Vector3 value, float depth) { return new Vector3(value.x, value.y, depth); } }
public class BraveBehaviour : MonoBehaviour
{
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    public tk2dSprite sprite { get { return GetComponent<tk2dSprite>(); } }
}
public class GameActor : BraveBehaviour { public HealthHaver healthHaver; }
public class AIActor : GameActor
{
    public bool IsNormalEnemy = true, IsGone, HasBeenEngaged, HasOverrideDodgeRollDeath;
    public string OverrideDodgeRollDeath;
}
public enum CustomSynergyType { LIGHTKNIVES, TWO_BLADES }
public class PlayerController : GameActor
{
    public PlayerStats stats = new PlayerStats();
    public Gun CurrentGun = new Gun();
    public readonly HashSet<CustomSynergyType> synergies = new HashSet<CustomSynergyType>();
    public Vector3 LockedApproximateSpriteCenter, unadjustedAimPoint = new Vector3(10, 0, 0);
    public Vector2 CenterPosition;
    public bool HasActiveBonusSynergy(CustomSynergyType synergy) { return synergies.Contains(synergy); }
}
public class PlayerStats
{
    public enum StatType { DamageToBosses }
    public float bossMultiplier = 3;
    public float GetStatValue(StatType type) { return bossMultiplier; }
}
public class Gun { public int PickupObjectId = 19; }
public class PunchoutGunController { }
public class PlayerItem : BraveBehaviour
{
    protected virtual void DoEffect(PlayerController user) { }
    protected virtual void DoOnCooldownEffect(PlayerController user) { }
}
public class Projectile : BraveBehaviour
{
    public GameActor Owner;
    public float ModifiedDamage = 1;
    public int deaths;
    public void DieInAir() { deaths++; }
}
public class PixelCollider { }
public class CollisionData { }
public static class PhysicsEngine { public static bool SkipCollision; }
public static class PassiveReflectItem
{
    public static void ReflectBullet(Projectile projectile, bool retargetReflectedBullet, PlayerController player, float speed)
    { projectile.Owner = player; }
}
public class SpeculativeRigidbody : BraveBehaviour
{
    public bool CollideWithOthers = true, CollideWithTileMap;
    public readonly List<PixelCollider> PixelColliders = new List<PixelCollider>();
    public delegate void OnPreRigidbodyCollisionDelegate(SpeculativeRigidbody self, PixelCollider own, SpeculativeRigidbody other, PixelCollider target);
    public delegate void OnTriggerDelegate(SpeculativeRigidbody other, SpeculativeRigidbody source, CollisionData collision);
    public delegate void OnTileCollisionDelegate(CollisionData collision);
    public OnPreRigidbodyCollisionDelegate OnPreRigidbodyCollision;
    public OnTriggerDelegate OnTriggerCollision;
    public OnTileCollisionDelegate OnTileCollision;
    public void Collide(SpeculativeRigidbody other)
    {
        PhysicsEngine.SkipCollision = false;
        OnPreRigidbodyCollision(this, null, other, null);
        if (!PhysicsEngine.SkipCollision) OnTriggerCollision(other, this, new CollisionData());
    }
}
[Flags] public enum CoreDamageTypes { None = 0, Fire = 4 }
public enum DamageCategory { Normal, DoT, Collision }
public class HealthHaver : BraveBehaviour
{
    public GameActor gameActor;
    public AIActor aiActor { get { return gameActor as AIActor; } }
    public string overrideDeathAnimation;
    public bool IsBoss, IsDead, vulnerable = true;
    public float currentHealth = 100, lastDamage;
    public int calls;
    public string lastSource;
    public Vector2 lastDirection;
    public CoreDamageTypes lastTypes;
    public DamageCategory lastCategory;
    public bool lastFrames, lastCaps;
    public PixelCollider lastCollider;
    public float GetCurrentHealth() { return currentHealth; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ApplyDamage(float damage, Vector2 direction, string sourceName, CoreDamageTypes damageTypes = CoreDamageTypes.None,
        DamageCategory damageCategory = DamageCategory.Normal, bool ignoreInvulnerabilityFrames = false,
        PixelCollider hitPixelCollider = null, bool ignoreDamageCaps = false)
    {
        calls++; lastDamage = damage; lastDirection = direction; lastSource = sourceName; lastTypes = damageTypes;
        lastCategory = damageCategory; lastFrames = ignoreInvulnerabilityFrames; lastCollider = hitPixelCollider; lastCaps = ignoreDamageCaps;
        if (IsBoss && sourceName == "primaryplayer") damage *= GameManager.Instance.PrimaryPlayer.stats.GetStatValue(PlayerStats.StatType.DamageToBosses);
        if (vulnerable) currentHealth = Math.Max(0, currentHealth - damage);
    }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
}
public class tk2dSprite : Component
{
    public float HeightOffGround;
    public int effects;
    public void PlayEffectOnSprite(GameObject effect, Vector3 position, bool attached) { effects++; }
}
public class tk2dSpriteAnimator : Component
{
    public class Clip { public object[] frames = new object[1]; }
    public Clip DefaultClip = new Clip();
    public void PlayFromFrame(int frame) { }
}
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { } }
public static class StringTableManager { public static string GetEnemiesString(string key) { return key; } }
public partial class KnifeShieldEffect
{
    private void SetOverrideShader(tk2dSprite sprite) { }
    private void HandleTileCollision(CollisionData collision) { }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private PunchoutGunController punchoutDamageController;
        private bool IsClient, hosting, sessionStarted = true, settlementPending, settlementFinalized, CheckpointLocalBlocked;
        private uint sessionEpoch = 1;
        private int myFloor = 2, hostFloorCounter = 2;
        private byte mySlot = 1;
        private PeerHandle manualPeer;
        private const int MaxPeers = 3;
        private const string MineCartCrushSource = "Minecart Damage";
        private sealed class Peer { public byte assignedSlot = 1; }
        private sealed class EnemyState { public AIActor actor; public int floor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly System.Diagnostics.Stopwatch profileClock = System.Diagnostics.Stopwatch.StartNew();
        private readonly List<byte[]> sent = new List<byte[]>(), acks = new List<byte[]>();
        private bool BeforePlayerDamage(HealthHaver health, ref object observation) { return health.gameActor is PlayerController; }
        private bool IsGhostDamage(HealthHaver health, string source) { return false; }
        private int SessionPlayerCount() { return 2; }
        private bool LocalCartCrushDamage(HealthHaver health) { return false; }
        private int EnvironmentAttributionSlot() { return -1; }
        private Guid ParticipantForSlot(int slot) { return Guid.Empty; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private byte[] WrapWorldPacket(byte[] packet) { return packet; }
        private void SendTo(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { acks.Add(packet); }
        private static double ProfileSeconds(long ticks) { return (double)ticks / System.Diagnostics.Stopwatch.Frequency; }
        private void ProfileCombatHit(double apply, double index) { }
        private void PerfDeferredWork(double elapsed, string name) { }
        private void PerfBusinessApplied(float receivedAt, string name) { }
        private void BroadcastRunStats() { }
        private void TickReplicaVisualStack(float delta) { }
    }
}
