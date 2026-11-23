using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value)
        { return !ReferenceEquals(value, null) && !value.destroyed; }
    }

    public class Component : Object
    {
        public bool replica;
        public readonly Transform transform = new Transform();
    }

    public class Transform : Object { }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public static float Distance(Vector2 left, Vector2 right) { return (left - right).magnitude; }
        public static float Dot(Vector2 left, Vector2 right) { return left.x * right.x + left.y * right.y; }
        public static Vector2 operator +(Vector2 left, Vector2 right)
        { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right)
        { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator *(float scale, Vector2 value)
        { return new Vector2(scale * value.x, scale * value.y); }
    }

    public static class Mathf
    {
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static float Atan2(float vertical, float horizontal) { return (float)Math.Atan2(vertical, horizontal); }
        public static float DeltaAngle(float current, float target)
        {
            float difference = (target - current) % 360f;
            if (difference < 0f) difference += 360f;
            if (difference > 180f) difference -= 360f;
            return difference;
        }
    }

    public static class Random
    {
        public static int Range(int minimum, int maximum) { throw new NotSupportedException("Unused random selector"); }
    }
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
}

public static class MeleeTargetsExtensions
{
    public static RoomHandler GetAbsoluteRoom(this Vector2 position)
    {
        return GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
            new IntVector2(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y)));
    }
}

public class GameActor : Component
{
    public string ActorName = "fixture-owner";
    public Vector2 CenterPosition;
}

public class PlayerController : GameActor { public RoomHandler CurrentRoom; }
public class AIActor : GameActor
{
    public PlayerController CompanionOwner;
    public RoomHandler ParentRoom;
    public bool IsNormalEnemy = true, IsGone, IgnoreForRoomClear, IsHarmlessEnemy;
    public bool IsWorthShootingAt = true;
    public SpeculativeRigidbody specRigidbody;
    public HealthHaver healthHaver = new HealthHaver();
    public KnockbackDoer knockbackDoer = new KnockbackDoer();
}

public class PixelCollider
{
    public Vector2 UnitBottomLeft, UnitDimensions;
}

public class SpeculativeRigidbody : Component
{
    public Vector2 UnitCenter;
    public PixelCollider HitboxPixelCollider;
}

public class HealthHaver : Component
{
    public readonly List<SpeculativeRigidbody> bodies = new List<SpeculativeRigidbody>();
    public readonly List<float> damage = new List<float>();
    public Vector2 direction;
    public string source;
    public Action onDamage;
    public int NumBodyRigidbodies { get { return bodies.Count; } }
    public SpeculativeRigidbody GetBodyRigidbody(int index) { return bodies[index]; }
    public void ApplyDamage(float amount, Vector2 hitDirection, string sourceName)
    {
        damage.Add(amount);
        direction = hitDirection;
        source = sourceName;
        if (onDamage != null) onDamage();
    }
}

public class KnockbackDoer : Component
{
    public readonly List<float> forces = new List<float>();
    public Vector2 direction;
    public void ApplyKnockback(Vector2 hitDirection, float force)
    { direction = hitDirection; forces.Add(force); }
}

public class ProjectileData { public float damage = 12f, force = 7f; }
public class ProjectileImpactVFXPool
{
    public readonly List<Transform> targets = new List<Transform>();
    public Vector2 contact, velocity, normal;
    public float angle;
    public bool deathVfx;
    public void HandleEnemyImpact(Vector2 point, float hitAngle, Transform target, Vector2 hitVelocity,
        Vector2 hitNormal, bool playProjectileDeathVfx)
    {
        targets.Add(target);
        contact = point; angle = hitAngle; velocity = hitVelocity; normal = hitNormal;
        deathVfx = playProjectileDeathVfx;
    }
}

public class Projectile : Component
{
    public GameActor Owner;
    public ProjectileData baseData = new ProjectileData();
    public ProjectileImpactVFXPool hitEffects = new ProjectileImpactVFXPool();
}
public class ProjectileModule
{
    public Projectile projectile = new Projectile();
    public Projectile GetCurrentProjectile() { return projectile; }
}
public class HomingModifier
{
    private Projectile m_projectile;
    private void ModifyVelocity() { }
}
public class CerebralBoreProjectile : Projectile { private void AcquireTarget() { } }
public class BehaviorBase { protected AIActor m_aiActor; }
public class TargetPlayerBehavior : BehaviorBase { public void Update() { } }
public class SpawnProjModifier { private Projectile p; private void Update() { } }
public class ChainBulletsModifier { private void DoChain(Projectile projectile, SpeculativeRigidbody hit) { } }
public class InstantlyDamageAllProjectile : Projectile { private void Move() { } }

public partial class Gun
{
    private GameActor m_owner;
    public GameActor CurrentOwner { get { return m_owner; } }
    public float CurrentAngle;
    public readonly ProjectileModule DefaultModule = new ProjectileModule();
    public Gun(GameActor owner) { m_owner = owner; }
    public void Strike(Vector2 origin, float angle = 45f, float radius = 3f, float damage = -1f,
        float force = -1f, List<SpeculativeRigidbody> alreadyHit = null)
    { DealDamageToEnemiesInArc(origin, angle, radius, damage, force, alreadyHit); }
}

public enum CollisionLayer { HighObstacle = 1, BulletBlocker = 2, BulletBreakable = 4 }
public static class CollisionMask
{
    public static int LayerToMask(params CollisionLayer[] layers)
    {
        int mask = 0;
        foreach (CollisionLayer layer in layers) mask |= (int)layer;
        return mask;
    }
}
public class RaycastResult
{
    public SpeculativeRigidbody SpeculativeRigidbody;
    public static readonly ResultPool Pool = new ResultPool();
    public class ResultPool
    {
        public int freed;
        public void Free(ref RaycastResult result) { freed++; result = null; }
    }
}
public class PhysicsEngine
{
    public static PhysicsEngine Instance = new PhysicsEngine();
    public readonly Queue<SpeculativeRigidbody> blockers = new Queue<SpeculativeRigidbody>();
    public int calls, lastMask;
    public bool tiles, bodies;
    public Vector2 origin, direction;
    public float distance;
    public bool Raycast(Vector2 start, Vector2 ray, float length, out RaycastResult result,
        bool collideWithTiles, bool collideWithRigidbodies, int rayMask)
    {
        calls++; lastMask = rayMask; tiles = collideWithTiles; bodies = collideWithRigidbodies;
        origin = start; direction = ray; distance = length;
        SpeculativeRigidbody blocker = blockers.Count == 0 ? null : blockers.Dequeue();
        result = new RaycastResult { SpeculativeRigidbody = blocker };
        return blocker != null;
    }
}
public class StickyFrictionManager
{
    public static StickyFrictionManager Instance = new StickyFrictionManager();
    public readonly List<float> damage = new List<float>();
    public void RegisterSwordDamageStickyFriction(float amount) { damage.Add(amount); }
}
public class GameManager
{
    public static GameManager Instance;
    public readonly PlayerController PrimaryPlayer = new PlayerController();
    public readonly Dungeon Dungeon = new Dungeon();
}
namespace Dungeonator
{
    public partial class RoomHandler
    {
        public List<AIActor> NativeEnemies { get { return activeEnemies; } set { activeEnemies = value; } }
        public AIActor GetRandomActiveEnemy(bool allowHarmless) { throw new NotSupportedException("Unused random query"); }
        public void ApplyActionToNearbyEnemies(Vector2 position, float radius, Action<AIActor, float> action)
        { throw new NotSupportedException("Unused area query"); }
    }
    public class Dungeon { public readonly DungeonData data = new DungeonData(); }
    public class DungeonData
    {
        public readonly RoomHandler first = new RoomHandler { NativeEnemies = new List<AIActor>() };
        public readonly RoomHandler second = new RoomHandler { NativeEnemies = new List<AIActor>() };
        public bool CheckInBoundsAndValid(IntVector2 cell)
        { return cell.x >= -50 && cell.x < 200 && cell.y >= -50 && cell.y < 50; }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell)
        { return !CheckInBoundsAndValid(cell) ? null : cell.x < 100 ? first : second; }
    }
}
