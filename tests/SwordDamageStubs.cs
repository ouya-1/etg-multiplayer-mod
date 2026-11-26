using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null); }
    }
    public class Transform : Object { }
    public partial struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return new Vector3(); } }
    }
    public static partial class Mathf { public static float Max(float left, float right) { return Math.Max(left, right); } }
    public static class Time { public static float unscaledTime; }
}
public class GameActor : UnityEngine.Object
{
    public string ActorName;
    public HealthHaver healthHaver;
    public KnockbackDoer knockbackDoer;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Transform transform = new Transform();
    public readonly List<string> events = new List<string>();
}
public partial class AIActor : GameActor
{
    public bool IsNormalEnemy = true, IsGone, HasBeenEngaged = true;
    public bool isActiveAndEnabled = true;
    public bool HasOverrideDodgeRollDeath;
    public string OverrideDodgeRollDeath;
}
public partial class PlayerController : GameActor
{
    public PlayerStats stats = new PlayerStats();
    public Gun CurrentGun;
    public PlayerController() { InitializeNativeActorName(); }
}
public partial class PlayerStats
{
    public enum StatType { DamageToBosses, DodgeRollDamage }
    public float bossMultiplier = 3;
    public float rollDamage=5,rollMultiplier=1;
    public float GetStatValue(StatType type) { return type==StatType.DodgeRollDamage ? rollMultiplier : bossMultiplier; }
}
public partial class Gun
{
    public int PickupObjectId = 19;
    public ProjectileModule DefaultModule = new ProjectileModule();
    public Gun(GameActor owner) { m_owner = owner; }
}
public class ProjectileModule
{
    public int calls;
    public Action selected;
    public readonly Queue<Projectile> projectiles = new Queue<Projectile>();
    public Projectile GetCurrentProjectile()
    {
        calls++;
        if (selected != null) selected();
        return projectiles.Dequeue();
    }
}
public class Projectile
{
    public ProjectileData baseData = new ProjectileData();
    public ProjectileImpactVFXPool hitEffects = new ProjectileImpactVFXPool();
}
public class ProjectileData { public float damage = 5, force = 13; }
public class ProjectileImpactVFXPool
{
    public int calls;
    public void HandleEnemyImpact(Vector2 contact, float angle, Transform target, Vector2 velocity,
        Vector2 normal, bool playProjectileDeathVfx) { calls++; }
}
public class KnockbackDoer : UnityEngine.Object
{
    public GameActor actor;
    public int calls;
    public float force;
    public Vector2 direction;
    public void ApplyKnockback(Vector2 nextDirection, float nextForce, bool immutable = false)
    {
        calls++; force = nextForce; direction = nextDirection; actor.events.Add("knockback");
    }
}
public class PunchoutGunController { }
public partial class PixelCollider { }
public partial class SpeculativeRigidbody : UnityEngine.Object
{
    public bool enabled = true, CollideWithOthers = true;
    public readonly List<PixelCollider> PixelColliders = new List<PixelCollider>();
}
[Flags] public enum CoreDamageTypes { None = 0, Fire = 4 }
public enum DamageCategory { Normal, DoT, Collision }
public partial class HealthHaver : UnityEngine.Object
{
    public AIActor aiActor { get { return gameActor as AIActor; } }
    public string overrideDeathAnimation="",lastDeathOverride;
    public GameActor gameActor;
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
        gameActor.events.Add("damage");
        damage = NativeBossMultiplier(damage, sourceName);
        if (vulnerable) currentHealth = Math.Max(0, currentHealth - damage);
        IsDead = currentHealth == 0;
        if(IsDead) lastDeathOverride=overrideDeathAnimation;
    }
}
public partial class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer, SecondaryPlayer;
}
public static class StringTableManager { public static string GetEnemiesString(string key) { return key; } }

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
