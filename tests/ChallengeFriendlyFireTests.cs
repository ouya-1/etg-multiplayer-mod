using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public Vector2 normalized
        {
            get
            {
                float length = magnitude;
                return length > 0f ? this / length : zero;
            }
        }
        public static Vector2 operator -(Vector2 left, Vector2 right)
        {
            return new Vector2(left.x - right.x, left.y - right.y);
        }
        public static Vector2 operator -(Vector2 value)
        {
            return new Vector2(-value.x, -value.y);
        }
        public static Vector2 operator +(Vector2 left, Vector2 right)
        {
            return new Vector2(left.x + right.x, left.y + right.y);
        }
        public static Vector2 operator *(Vector2 value, float scalar)
        {
            return new Vector2(value.x * scalar, value.y * scalar);
        }
        public static Vector2 operator /(Vector2 value, float scalar)
        {
            return new Vector2(value.x / scalar, value.y / scalar);
        }
        public static Vector2 Min(Vector2 left, Vector2 right)
        {
            return new Vector2(Math.Min(left.x, right.x), Math.Min(left.y, right.y));
        }
        public static Vector2 Max(Vector2 left, Vector2 right)
        {
            return new Vector2(Math.Max(left.x, right.x), Math.Max(left.y, right.y));
        }
        public Vector3 ToVector3ZUp(float depth = 0f)
        {
            return new Vector3(x, y, depth);
        }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth)
        {
            x = horizontal; y = vertical; z = depth;
        }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 operator -(Vector3 value)
        {
            return new Vector3(-value.x, -value.y, -value.z);
        }
        public static Vector3 operator /(Vector3 value, float scalar)
        {
            return new Vector3(value.x / scalar, value.y / scalar, value.z / scalar);
        }
        public static implicit operator Vector3(Vector2 value)
        {
            return new Vector3(value.x, value.y, 0f);
        }
    }

    public struct Quaternion
    {
        public float x, y, z, w;
        public static Quaternion identity { get { return new Quaternion(0f, 0f, 0f, 1f); } }
        public Quaternion(float xValue, float yValue, float zValue, float wValue)
        {
            x = xValue; y = yValue; z = zValue; w = wValue;
        }
        public static Quaternion Euler(float xAngle, float yAngle, float zAngle)
        {
            return new Quaternion(xAngle, yAngle, zAngle, 1f);
        }
    }

    public static class Random
    {
        private static float randomValue = 0.5f;
        internal static int Reads;

        public static float value
        {
            get { Reads++; return randomValue; }
            set { randomValue = value; }
        }
    }

    public struct Bounds
    {
        public Vector2 center, extents;
        public Bounds(Vector2 center, Vector2 extents) { this.center = center; this.extents = extents; }
    }

    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
    }

    public static class Time
    {
        public static float unscaledTime;
    }

    public class GameObject
    {
        public Transform transform = new Transform();
        private readonly List<Component> components = new List<Component>();

        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T();
            component.gameObject = this;
            component.transform = transform;
            components.Add(component);
            return component;
        }

        public T GetComponent<T>() where T : class
        {
            for (int index = 0; index < components.Count; index++)
            {
                T value = components[index] as T;
                if (value != null) return value;
            }
            return null;
        }

        public T GetOrAddComponent<T>() where T : Component, new()
        {
            T existing = GetComponent<T>();
            return existing != null ? existing : AddComponent<T>();
        }
    }

    public class Component
    {
        private readonly Dictionary<Type, object> attached = new Dictionary<Type, object>();
        public GameObject gameObject;
        public Transform transform = new Transform();
        public void Attach<T>(T value) where T : class { attached[typeof(T)] = value; }
        public T GetComponent<T>() where T : class
        {
            object value;
            return attached.TryGetValue(typeof(T), out value) ? value as T : null;
        }
    }

    public class Transform
    {
        public Vector3 position;
        public Vector3 localScale = new Vector3(1f, 1f, 1f);
        public Vector3 eulerAngles;
        public Quaternion localRotation;
    }

    public static class Resources
    {
        internal static readonly List<GoopDefinition> Goops = new List<GoopDefinition>();

        public static T[] FindObjectsOfTypeAll<T>() where T : class
        {
            List<T> found = new List<T>();
            for (int index = 0; index < Goops.Count; index++)
            {
                T value = Goops[index] as T;
                if (value != null) found.Add(value);
            }
            return found.ToArray();
        }
    }
}

namespace Dungeonator
{
    public struct IntVector2
    {
        public int x, y;
        public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    }

    public class RoomArea
    {
        public IntVector2 basePosition;
    }

    public class RoomHandler
    {
        public RoomArea area = new RoomArea();
    }
}

public enum CoreDamageTypes
{
    None = 0,
    Void = 1,
    Magic = 2,
    Fire = 4,
    Ice = 8,
    Poison = 0x10,
    Water = 0x20,
    Electric = 0x40,
    SpecialBossDamage = 0x80
}

public enum DamageCategory
{
    Normal,
    DamageOverTime,
    Collision,
    Environment,
    BlackBullet,
    Unstoppable
}

public static class BraveMathCollege
{
    public static Vector2 DegreesToVector(float degrees)
    {
        float radians = degrees * (float)Math.PI / 180f;
        return new Vector2((float)Math.Cos(radians), (float)Math.Sin(radians));
    }
}

public enum CollisionLayer
{
    PlayerHitBox,
    PlayerCollider,
    EnemyHitBox,
    EnemyCollider,
    Projectile,
    LowObstacle,
    HighObstacle,
    Pickup,
    BulletBlocker,
    EnemyBlocker,
    PlayerBlocker,
    MovingPlatform,
    BulletBreakable,
    BeamBlocker,
    TileBlocker,
    EnemyBulletBlocker,
    Trap
}

public class PixelCollider
{
    public enum PixelColliderGeneration
    {
        Manual,
        Tk2dPolygon,
        BagelCollider,
        Circle,
        Line
    }

    public bool Enabled = true;
    public CollisionLayer CollisionLayer;
    public int CollisionLayerCollidableOverride { get; set; }
    public int CollisionLayerIgnoreOverride { get; set; }
    public bool IsTrigger;
    public PixelColliderGeneration ColliderGenerationMode;
    public bool BagleUseFirstFrameOnly;
    public string SpecifyBagelFrame;
    public int BagelColliderNumber;
    public int ManualOffsetX;
    public int ManualOffsetY;
    public int ManualWidth;
    public int ManualHeight;
    public int ManualDiameter;
    public int ManualLeftX;
    public int ManualLeftY;
    public int ManualRightX;
    public int ManualRightY;
    public tk2dBaseSprite Sprite;
    public Vector2 UnitBottomLeft;
    public Vector2 UnitTopRight;
    public Vector2 UnitCenter
    {
        get { return (UnitBottomLeft + UnitTopRight) * 0.5f; }
    }

    public void Regenerate(Transform transform, bool allowRotation, bool allowScale)
    {
        float width = (float)ManualWidth / 16f;
        float height = (float)ManualHeight / 16f;
        if (ColliderGenerationMode == PixelColliderGeneration.Circle)
            width = height = (float)ManualDiameter / 16f;
        UnitBottomLeft = new Vector2(transform.position.x + (float)ManualOffsetX / 16f,
            transform.position.y + (float)ManualOffsetY / 16f);
        UnitTopRight = new Vector2(UnitBottomLeft.x + width, UnitBottomLeft.y + height);
    }

    public bool Overlaps(PixelCollider other)
    {
        return UnitBottomLeft.x < other.UnitTopRight.x && UnitTopRight.x > other.UnitBottomLeft.x
            && UnitBottomLeft.y < other.UnitTopRight.y && UnitTopRight.y > other.UnitBottomLeft.y;
    }

    public bool CanCollideWith(PixelCollider other)
    {
        if (!Enabled || !other.Enabled) return false;
        int self = 1 << (int)CollisionLayer;
        int target = 1 << (int)other.CollisionLayer;
        if ((self & other.CollisionLayerCollidableOverride) != self
            && (target & CollisionLayerCollidableOverride) != target)
        {
            int otherMask = LayerMask(other.CollisionLayer) & ~other.CollisionLayerIgnoreOverride;
            if ((otherMask & self) != self) return false;
            int selfMask = LayerMask(CollisionLayer) & ~CollisionLayerIgnoreOverride;
            if ((selfMask & target) != target) return false;
        }
        return true;
    }

    private static int LayerMask(CollisionLayer layer)
    {
        if (layer == CollisionLayer.PlayerHitBox) return 1 << 0 | 1 << 2 | 1 << 4 | 1 << 7 | 1 << 16;
        if (layer == CollisionLayer.Projectile) return 1 << 0 | 1 << 2 | 1 << 6 | 1 << 8 | 1 << 12 | 1 << 15;
        if (layer == CollisionLayer.BulletBlocker) return 1 << 4;
        return 0;
    }
}

public class MinorBreakable
{
}

public class SpeculativeRigidbody
{
    public MinorBreakable minorBreakable;
    public PixelCollider HitboxPixelCollider;
    public List<PixelCollider> PixelColliders = new List<PixelCollider>();
    public Vector2 Velocity;
    public Transform transform = new Transform();
    public KnockbackDoer knockbackDoer;
    public PixelCollider PrimaryPixelCollider
    {
        get
        {
            if (HitboxPixelCollider != null) return HitboxPixelCollider;
            return PixelColliders.Count > 0 ? PixelColliders[0] : null;
        }
    }
    public Vector2 UnitCenter
    {
        get
        {
            PixelCollider collider = PrimaryPixelCollider;
            return collider == null ? Vector2.zero :
                (collider.UnitBottomLeft + collider.UnitTopRight) * 0.5f;
        }
    }
}

public class CollisionData
{
    public Vector2 Contact;
    public Vector2 Normal;
    public Vector2 NewPixelsToMove;
    public SpeculativeRigidbody MyRigidbody;
    public SpeculativeRigidbody OtherRigidbody;
    public PixelCollider MyPixelCollider;
    public PixelCollider OtherPixelCollider;
    public static readonly CollisionDataPool Pool = new CollisionDataPool();
}

public class CollisionDataPool
{
    internal int AllocateCalls;
    internal int FreeCalls;
    internal CollisionData LastFreed;

    public CollisionData Allocate()
    {
        AllocateCalls++;
        return new CollisionData();
    }

    public void Free(ref CollisionData collision)
    {
        FreeCalls++;
        LastFreed = collision;
        collision = null;
    }

    internal void Reset()
    {
        AllocateCalls = 0;
        FreeCalls = 0;
        LastFreed = null;
    }
}

public static class PhysicsEngine
{
    public static Vector2 UnitToPixel(Vector2 value)
    {
        return value * 16f;
    }
}

public class GameActorEffect
{
    public bool AffectsPlayers = true;
}

public class GameActorSpeedEffect : GameActorEffect
{
}

public class GameActorFireEffect : GameActorEffect
{
}

public class GoopDefinition
{
    public string name;
    public GameActorFireEffect fireEffect;
}

public class ProjectileData
{
    public float force;
}

public class ProjectileImpactVFXPool
{
    public bool alwaysUseMidair;
    public bool suppressMidairDeathVfx;
    public GameObject overrideMidairDeathVFX;
    public bool midairInheritsRotation;
    public bool midairInheritsVelocity;
    public bool midairInheritsFlip;
    public int overrideMidairZHeight = -1;
    public bool HasProjectileDeathVFX;
    public bool CenterDeathVFXOnProjectile;
    internal int EnemyImpactCalls;
    internal Vector3 LastImpactPosition;
    internal Transform LastImpactTarget;
    internal bool LastImpactDeath;
    internal int ProjectileDeathCalls;
    internal Vector2 LastProjectileDeathPosition;

    public void HandleEnemyImpact(Vector3 position, float rotation, Transform enemyTransform,
        Vector2 sourceNormal, Vector2 sourceVelocity, bool playProjectileDeathVfx)
    {
        EnemyImpactCalls++;
        LastImpactPosition = position;
        LastImpactTarget = enemyTransform;
        LastImpactDeath = playProjectileDeathVfx;
    }

    public void HandleProjectileDeathVFX(Vector2 position, float rotation, Transform enemyTransform,
        Vector2 sourceNormal, Vector2 sourceVelocity)
    {
        ProjectileDeathCalls++;
        LastProjectileDeathPosition = position;
    }
}

public class BraveBehaviour : Component
{
    public tk2dSprite sprite;
    public tk2dSpriteAnimator spriteAnimator;
    public DebrisObject debris;
    public ParticleSystem particleSystem;
}

public class DebrisObject
{
    internal int TriggerCalls;
    internal Vector3 LastVelocity;
    internal float LastDuration;

    public void Trigger(Vector3 velocity, float duration)
    {
        TriggerCalls++;
        LastVelocity = velocity;
        LastDuration = duration;
    }
}

public class ParticleSystem
{
}

public class SimpleMover : Component
{
    public Vector3 velocity;
    public Vector3 acceleration;
}

public class ModifyProjectileSynergyProcessor : Component
{
    public GameActorFireEffect FireEffect;
}

public class tk2dSpriteAnimationFrame
{
}

public class tk2dSpriteAnimationClip
{
    public tk2dSpriteAnimationFrame[] frames = new tk2dSpriteAnimationFrame[0];
    public float fps = 30f;
}

public class KnockbackDoer
{
    public float deathMultiplier = 5f;
    internal int ApplyCalls;
    internal Vector2 LastDirection;
    internal float LastForce;
    internal GameObject LastSource;

    public void ApplySourcedKnockback(Vector2 direction, float force, GameObject source)
    {
        ApplyCalls++;
        LastDirection = direction;
        LastForce = force;
        LastSource = source;
    }
}

public class Projectile : Component
{
    public object Owner;
    public float ModifiedDamage;
    internal int m_healthHaverHitCount;
    public int NumberHealthHaversHit { get { return m_healthHaverHitCount; } }
    public bool IsBlackBullet;
    public bool ignoreDamageCaps;
    public CoreDamageTypes damageTypes;
    public int DieInAirCalls;
    internal int DieInAirSuppressCalls;
    internal bool LastDieInAirSuppress;
    internal int NormalDeathCalls;
    internal CollisionData LastNormalDeathCollision;
    internal bool LastNormalDeathParameter;
    internal bool m_hasPierced;
    internal bool m_hasImpactedEnemy;
    public bool ImmuneToBlanks;
    public bool ForcePlayerBlankable;
    public tk2dSprite sprite;
    public BulletScriptSettings BulletScriptSettings = new BulletScriptSettings();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public ProjectileData baseData = new ProjectileData();
    public GameActorSpeedEffect speedEffect = new GameActorSpeedEffect();
    public GameActorFireEffect fireEffect = new GameActorFireEffect();
    public List<GameActorEffect> statusEffectsToApply = new List<GameActorEffect>();
    public bool AppliesSpeedModifier;
    public float SpeedApplyChance = 1f;
    public bool AppliesFire;
    public float FireApplyChance = 1f;
    public bool HasFixedKnockbackDirection;
    public float FixedKnockbackDirection;
    public Vector2 LastVelocity;
    public Vector2 Direction = new Vector2(1f, 0f);
    public float Speed;
    public bool SuppressHitEffects;
    public ProjectileImpactVFXPool hitEffects;

    public Projectile()
    {
        sprite = new tk2dSprite();
    }

    public void DieInAir(bool suppressInAirEffects = false)
    {
        DieInAirCalls++;
        LastDieInAirSuppress = suppressInAirEffects;
        if (suppressInAirEffects) DieInAirSuppressCalls++;
    }

    private void HandleNormalProjectileDeath(CollisionData collision, bool allowActorSpawns)
    {
        NormalDeathCalls++;
        LastNormalDeathCollision = collision;
        LastNormalDeathParameter = allowActorSpawns;
    }
}

public class PierceProjModifier : Component
{
    public enum BeastModeStatus
    {
        NOT_BEAST_MODE,
        BEAST_MODE_LEVEL_ONE
    }

    public int penetration = 1;
    public bool penetratesBreakables;
    public bool preventPenetrationOfActors;
    public BeastModeStatus BeastModeLevel;
}

public class BulletScriptSettings
{
    public bool surviveRigidbodyCollisions;
}

public class BounceProjModifier : Component
{
}

public class ChallengeModifier
{
}

public class FriendlyFireChallengeModifier : ChallengeModifier
{
    private void OnFirstBounce(BounceProjModifier mod, SpeculativeRigidbody otherRigidbody)
    {
    }
}

public class tk2dBaseSprite : Component
{
    public bool FlipX;
    public bool FlipY;
    public float HeightOffGround;
}

public class tk2dSprite : tk2dBaseSprite
{
    public Vector2 WorldCenter;
    public Bounds spriteBounds;
    public Bounds GetBounds() { return spriteBounds; }
}

public class tk2dSpriteAnimator
{
    public bool InvulnerabilityFrame;
    public tk2dSpriteAnimationClip DefaultClip = new tk2dSpriteAnimationClip();
    public bool QueryInvulnerabilityFrame() { return InvulnerabilityFrame; }
}

public class HealthHaver
{
    public bool IsPlayer;
    public bool IsVulnerable = true;
    public bool IsDead;
    public float Health = 10f;
    public float AppliedDamage;
    public CoreDamageTypes AppliedTypes;
    public DamageCategory AppliedCategory;
    public bool AppliedIgnoreDamageCaps;
    public PixelCollider AppliedHitPixelCollider;

    public void ApplyDamage(float damage, Vector2 direction, string sourceName,
        CoreDamageTypes damageTypes = CoreDamageTypes.None, DamageCategory damageCategory = DamageCategory.Normal,
        bool ignoreInvulnerabilityFrames = false, PixelCollider hitPixelCollider = null,
        bool ignoreDamageCaps = false)
    {
        if (!IsVulnerable || damage <= 0f) return;
        if (IsPlayer && !ignoreInvulnerabilityFrames) damage = Math.Min(damage, 0.5f);
        if (IsPlayer && damageCategory == DamageCategory.BlackBullet) damage = 1f;
        AppliedDamage = damage;
        AppliedTypes = damageTypes;
        AppliedCategory = damageCategory;
        AppliedIgnoreDamageCaps = ignoreDamageCaps;
        AppliedHitPixelCollider = hitPixelCollider;
        Health -= damage;
        if (Health <= 0f) IsDead = true;
    }
}

public class PlayerController
{
    public GoopDefinition CurrentGoop;
    public RoomHandler CurrentRoom;
    public HealthHaver healthHaver = new HealthHaver { IsPlayer = true };
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public bool IsGhost;
    public bool IsEthereal;
    public readonly List<GameActorEffect> AppliedEffects = new List<GameActorEffect>();

    public void ApplyEffect(GameActorEffect effect)
    {
        if (effect != null) AppliedEffects.Add(effect);
    }
}

public class PickupObject
{
}

public class PassiveItem : PickupObject
{
}

public class BulletStatusEffectItem : PassiveItem
{
    public GameActorFireEffect FireModifierEffect;
}

public static class PickupObjectDatabase
{
    internal static BulletStatusEffectItem Status295;

    public static PickupObject GetById(int id)
    {
        return id == 295 ? Status295 : null;
    }
}

public static class SpawnManager
{
    internal static int SpawnCalls;
    internal static GameObject NextVisual;

    public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        SpawnCalls++;
        GameObject visual = NextVisual ?? new GameObject();
        visual.transform.position = position;
        visual.transform.localRotation = rotation;
        return visual;
    }

    internal static void Reset()
    {
        SpawnCalls = 0;
        NextVisual = null;
    }
}

public class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
    public float[] PierceDamageScaling = new float[] { 1f, 0.5f, 0.25f };
}

public class SilencerInstance
{
    public static void DestroyBulletsInRange(Vector2 centerPoint, float radius, bool destroysEnemyBullets,
        bool destroysPlayerBullets, PlayerController user = null, bool reflectsBullets = false,
        float? previousRadius = null, bool useCallback = false, Action<Projectile> callback = null)
    {
    }
}

namespace HarmonyLib
{
    public class HarmonyMethod
    {
        public MethodInfo Method;
        public HarmonyMethod(MethodInfo method) { Method = method; }
    }

    public struct HarmonyPatchRecord
    {
        public MethodInfo Original;
        public HarmonyMethod Prefix;
        public HarmonyMethod Postfix;
    }

    public class Harmony
    {
        public readonly List<HarmonyPatchRecord> Records = new List<HarmonyPatchRecord>();

        public void Patch(MethodInfo original, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
            HarmonyMethod transpiler = null, HarmonyMethod finalizer = null)
        {
            Records.Add(new HarmonyPatchRecord { Original = original, Prefix = prefix, Postfix = postfix });
        }
    }

    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name)
        {
            return type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance | BindingFlags.Static);
        }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            public int assignedSlot;
            public PeerHandle handle;
            public uint originBinding;
        }

        private struct PeerHandle
        {
            public int id;
        }

        private sealed class NetworkProjectile
        {
            public uint id;
            public Vector2 velocity;
            public ushort template;
            public byte module;
            public byte variant;
            public byte kind = 1;
        }

        private sealed class PlayerShotOwnerLease
        {
            public int slot;
        }

        private sealed class PlayerShot
        {
            public NetworkProjectile frame;
            public PlayerShotOwnerLease ownerLease;
            public tk2dSprite visual;
        }

        private sealed class ChallengeParticipant
        {
            public int Slot;
        }

        private sealed class ChallengeBinding
        {
            public ChallengeRoomGroup Group;
            public ChallengeModifier Modifier;
            public PlayerController[] Subscribers = new PlayerController[0];
        }

        private sealed class ChallengeRoomGroup
        {
            public RoomHandler Room;
            public uint Generation;
            public bool LocalActive;
            public bool ForceStopped;
            public readonly List<ChallengeParticipant> Participants = new List<ChallengeParticipant>();
        }

        private const uint Magic = 0x4D475445;
        private const byte ProtocolRevision = 255;

        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted;
        private bool IsClient;
        private bool hosting;
        private byte mySlot;
        private PeerHandle manualPeer;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly List<PeerHandle> sentTargets = new List<PeerHandle>();
        private readonly List<byte[]> receiptPackets = new List<byte[]>();
        private bool rejectNextSend;
        private readonly Dictionary<Projectile, PlayerShot> localPlayerShots =
            new Dictionary<Projectile, PlayerShot>();
        private readonly Dictionary<ulong, PlayerShot> teammateShots =
            new Dictionary<ulong, PlayerShot>();
        private readonly HashSet<ulong> endedTeammateShots = new HashSet<ulong>();
        private readonly Dictionary<int, ChallengeRoomGroup> challengeRoomGroups =
            new Dictionary<int, ChallengeRoomGroup>();
        private readonly Dictionary<ChallengeModifier, ChallengeBinding> challengeModifierBindings =
            new Dictionary<ChallengeModifier, ChallengeBinding>();
        private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies =
            new Dictionary<int, SpeculativeRigidbody>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly List<byte[]> sentPackets = new List<byte[]>();
        private readonly List<byte[]> broadcastPackets = new List<byte[]>();
        private PlayerController testLocal;
        private ChallengeRoomGroup testGroup;
        private ChallengeBinding testBinding;
        private FriendlyFireChallengeModifier testModifier;
        private static Projectile testShotPrefab;
        private static int checks;
        private static int scenarios;

        private static ChallengeRoomGroup ChallengeGroupFor(ChallengeModifier modifier)
        {
            ChallengeBinding binding;
            return Instance != null && Instance.challengeModifierBindings.TryGetValue(modifier, out binding)
                ? binding.Group : null;
        }

        private static int NetworkRoomKey(IntVector2 origin) { return origin.x; }

        private static ulong PlayerShotKey(int slot, uint id)
        {
            return ((ulong)(uint)slot << 32) | id;
        }

        private static Projectile ResolvePlayerShotPrefab(NetworkProjectile description)
        {
            return testShotPrefab;
        }

        private bool IsLivingLocalRoomOccupant(PlayerController player)
        {
            return player != null && !player.IsGhost
                && player.healthHaver != null && !player.healthHaver.IsDead;
        }

        private void SendWorldPacket(byte[] packet, PeerHandle target)
        {
            if (rejectNextSend) { rejectNextSend = false; return; }
            if (packet[6] == 6 || packet[6] == 7) { receiptPackets.Add(packet); return; }
            sentPackets.Add(packet);
            sentTargets.Add(target);
        }

        private bool BroadcastWorldPacket(byte[] packet)
        {
            broadcastPackets.Add(packet);
            return true;
        }

        private void DestroyTeammateShot(ulong key, PlayerShot expected = null)
        {
            PlayerShot shot;
            if (!teammateShots.TryGetValue(key, out shot)) return;
            if (expected != null && !ReferenceEquals(expected, shot)) return;
            teammateShots.Remove(key);
            ChallengeFriendlyFireVisualEnded(key);
        }

        private void ResetFriendlyFireFixture(bool client, byte slot, int roomKey)
        {
            Instance = this;
            sessionStarted = true;
            IsClient = client;
            hosting = !client;
            mySlot = slot;
            manualPeer = new PeerHandle { id = 99 };
            localPlayerShots.Clear();
            teammateShots.Clear();
            endedTeammateShots.Clear();
            challengeRoomGroups.Clear();
            challengeModifierBindings.Clear();
            sentPackets.Clear();
            sentTargets.Clear();
            receiptPackets.Clear();
            peers.Clear();
            rejectNextSend = false;
            broadcastPackets.Clear();
            ClearChallengeFriendlyFire();
            remoteTargetBodies.Clear();
            ghosts.Clear();
            UnityEngine.Random.value = 0.5f;
            UnityEngine.Random.Reads = 0;
            CollisionData.Pool.Reset();
            SpawnManager.Reset();
            Resources.Goops.Clear();
            PickupObjectDatabase.Status295 = null;
            Time.unscaledTime = 0f;
            testLocal = new PlayerController();
            RoomHandler room = new RoomHandler();
            room.area.basePosition = new IntVector2(roomKey, 0);
            testLocal.CurrentRoom = room;
            testLocal.specRigidbody.HitboxPixelCollider = new PixelCollider
            {
                CollisionLayer = CollisionLayer.PlayerHitBox,
                UnitBottomLeft = new Vector2(-0.1f, -0.1f),
                UnitTopRight = new Vector2(0.1f, 0.1f)
            };
            testShotPrefab = new Projectile();
            testShotPrefab.specRigidbody.PixelColliders.Add(new PixelCollider
            {
                ColliderGenerationMode = PixelCollider.PixelColliderGeneration.Manual,
                CollisionLayer = CollisionLayer.Projectile,
                ManualWidth = 3,
                ManualHeight = 3
            });
            testShotPrefab.specRigidbody.PixelColliders.Add(new PixelCollider
            {
                ColliderGenerationMode = PixelCollider.PixelColliderGeneration.Manual,
                CollisionLayer = CollisionLayer.BulletBlocker,
                ManualOffsetX = 160,
                ManualWidth = 3,
                ManualHeight = 3
            });
            GameManager.Instance = new GameManager { PrimaryPlayer = testLocal };
            testGroup = new ChallengeRoomGroup
            {
                Room = room, Generation = 7, LocalActive = true, ForceStopped = false
            };
            testGroup.Participants.Add(new ChallengeParticipant { Slot = slot });
            challengeRoomGroups.Add(roomKey, testGroup);
            testModifier = new FriendlyFireChallengeModifier();
            testBinding = new ChallengeBinding
            {
                Group = testGroup, Modifier = testModifier,
                Subscribers = new PlayerController[] { testLocal }
            };
            challengeModifierBindings.Add(testModifier, testBinding);
        }

        private static GoopDefinition ResolveGoopDefinition(string name)
        {
            for (int index = 0; index < Resources.Goops.Count; index++)
                if (Resources.Goops[index].name == name) return Resources.Goops[index];
            return null;
        }

        private static void Check(bool condition, string message)
        {
            checks++;
            if (!condition) throw new Exception(message);
        }

        private static int CountEffect(List<GameActorEffect> effects, GameActorEffect expected)
        {
            int count = 0;
            for (int index = 0; index < effects.Count; index++)
                if (ReferenceEquals(effects[index], expected)) count++;
            return count;
        }

        private void AddGhost(int owner, uint id, Vector2 center, float radius)
        {
            PlayerShot shot = new PlayerShot
            {
                frame = new NetworkProjectile { id = id, velocity = new Vector2(1f, 0f) },
                ownerLease = new PlayerShotOwnerLease { slot = owner },
                visual = new tk2dSprite
                {
                    WorldCenter = center,
                    spriteBounds = new Bounds(Vector2.zero, new Vector2(radius, radius))
                }
            };
            shot.visual.transform.position = new Vector3(center.x, center.y, 0f);
            teammateShots[PlayerShotKey(owner, id)] = shot;
        }

        private static TestResult RunTest(string name, Action action)
        {
            scenarios++;
            try
            {
                action();
                return new TestResult { name = name, passed = true };
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("FAIL " + name + ": " + error.Message);
                return new TestResult { name = name, passed = false, error = error.Message };
            }
        }

        private struct TestResult
        {
            public string name;
            public bool passed;
            public string error;
        }

        private static List<TestResult> TestCases()
        {
            return new List<TestResult>
            {
                RunTest("wire", TestWire),
                RunTest("player-damage", TestPlayerDamage),
                RunTest("first-bounce-arm", TestFirstBounceArm),
                RunTest("first-bounce-source-fields", TestFirstBounceSourceFields),
                RunTest("client-arm-claim", TestClientArmClaim),
                RunTest("host-arbitration", TestHostArbitration),
                RunTest("survive-two-victims-queued", TestSurviveTwoVictimsQueued),
                RunTest("late-claim-current-index", TestLateClaimUsesCurrentArmIndex),
                RunTest("owner-stop", TestOwnerStop),
                RunTest("terminal-normal-death", TestTerminalNormalDeath),
                RunTest("victim-damage", TestVictimDamage),
                RunTest("victim-effects", TestVictimEffects),
                RunTest("hit-vfx", TestHitVfx),
                RunTest("late-claim-after-0x78", TestLateClaimAfterVisualEnd),
                RunTest("host-owner-visual-ended-late-claim", TestHostOwnerVisualEndedLateClaim),
                RunTest("owner-blank-capture", TestOwnerBlankCapture),
                RunTest("pierce-survival", TestPierceSurvival),
                RunTest("owner-visual-ended-pierce-advance", TestOwnerVisualEndedPierceAdvance),
                RunTest("blank-stop", TestBlank),
                RunTest("lost-claim-and-transport-rejection", TestLostClaimRetry),
                RunTest("lost-blank", TestLostBlankRetry),
                RunTest("lost-hit-and-ack", TestLostHitAndAck),
                RunTest("lost-stop", TestLostStopDelivery),
                RunTest("four-seat-result-receipts", TestFourSeatResultReceipts),
                RunTest("result-order-after-loss", TestResultDeliveryOrder),
                RunTest("install", TestInstall)
            };
        }

        private static void TestWire()
        {
            ChallengeFriendlyFireWire.Event value = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Arm, Room = 123,
                Generation = 44, ShotId = 9, Damage = 7.5f,
                Flags = ChallengeFriendlyFireWire.BlackBullet | ChallengeFriendlyFireWire.IgnoreDamageCaps,
                DamageTypes = (byte)CoreDamageTypes.Fire, HitIndex = 3,
                Source = new ChallengeFriendlyFireWire.ShotData
                {
                    Template = 321, Module = 4, Variant = 5, Kind = 1, Effects = 7,
                    FireSource = 2, Flip = 3, Force = 6.5f, VelocityX = 1.5f, VelocityY = -2.5f,
                    KnockbackX = 0.25f, KnockbackY = 0.75f, Angle = 33f,
                    SpeedChance = 0.4f, FireChance = 0.6f, MotionX = 8.5f, MotionY = -9.5f,
                    FireGoop = "goop-alpha"
                },
                ContactX = 1f, ContactY = 2f, ShotX = 3f, ShotY = 4f, ShotZ = 5f,
                CenterX = 6f, CenterY = 7f
            };
            byte[] packet = ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, value);
            ChallengeFriendlyFireWire.Event parsed;
            Check(packet.Length == ChallengeFriendlyFireWire.Size
                + Encoding.UTF8.GetByteCount(value.Source.FireGoop)
                && packet[4] == 0xEF && packet[7] == ProtocolRevision, "EF packet length changed");
            Check(ChallengeFriendlyFireWire.IsComplete(packet, 0x4D475445, ProtocolRevision),
                "EF shape was rejected");
            Check(ChallengeFriendlyFireWire.TryRead(packet, out parsed),
                "valid EF packet rejected");
            Check(parsed.OwnerSlot == 2 && parsed.Kind == ChallengeFriendlyFireWire.Arm
                && parsed.Room == 123 && parsed.Generation == 44 && parsed.ShotId == 9
                && Math.Abs(parsed.Damage - 7.5f) < 0.0001f
                && parsed.VictimSlot == 0
                && parsed.Flags == (ChallengeFriendlyFireWire.BlackBullet
                    | ChallengeFriendlyFireWire.IgnoreDamageCaps)
                && parsed.DamageTypes == (byte)CoreDamageTypes.Fire
                && parsed.HitIndex == 3 && parsed.Source.Template == 321
                && parsed.Source.Module == 4 && parsed.Source.Variant == 5 && parsed.Source.Kind == 1
                && parsed.Source.Effects == 7 && parsed.Source.FireSource == 2 && parsed.Source.Flip == 3
                && Math.Abs(parsed.Source.Force - 6.5f) < 0.0001f
                && Math.Abs(parsed.Source.VelocityX - 1.5f) < 0.0001f
                && Math.Abs(parsed.Source.VelocityY + 2.5f) < 0.0001f
                && Math.Abs(parsed.Source.KnockbackX - 0.25f) < 0.0001f
                && Math.Abs(parsed.Source.KnockbackY - 0.75f) < 0.0001f
                && Math.Abs(parsed.Source.Angle - 33f) < 0.0001f
                && Math.Abs(parsed.Source.SpeedChance - 0.4f) < 0.0001f
                && Math.Abs(parsed.Source.FireChance - 0.6f) < 0.0001f
                && Math.Abs(parsed.Source.MotionX - 8.5f) < 0.0001f
                && Math.Abs(parsed.Source.MotionY + 9.5f) < 0.0001f
                && parsed.Source.FireGoop == "goop-alpha"
                && Math.Abs(parsed.ContactX - 1f) < 0.0001f
                && Math.Abs(parsed.ShotZ - 5f) < 0.0001f
                && Math.Abs(parsed.CenterX - 6f) < 0.0001f
                && Math.Abs(parsed.CenterY - 7f) < 0.0001f, "wire fields changed");
            byte[] bad = (byte[])packet.Clone(); bad[31] = 0x80;
            Check(!ChallengeFriendlyFireWire.TryRead(bad, out parsed),
                "invalid effect flags accepted");
            bad = (byte[])packet.Clone(); bad[7] = (byte)(ProtocolRevision - 1);
            Check(!ChallengeFriendlyFireWire.IsComplete(bad, 0x4D475445, ProtocolRevision),
                "revision mismatch accepted");
            bad = (byte[])packet.Clone(); bad[6] = 0;
            Check(ChallengeFriendlyFireWire.IsComplete(bad, 0x4D475445, ProtocolRevision)
                && !ChallengeFriendlyFireWire.TryRead(bad, out parsed),
                "kind validation moved outside the handler");
            bad = (byte[])packet.Clone(); bad[36] = 0;
            Check(ChallengeFriendlyFireWire.IsComplete(bad, 0x4D475445, ProtocolRevision)
                && !ChallengeFriendlyFireWire.TryRead(bad, out parsed),
                "damaged event without source kind accepted");
            bad = (byte[])packet.Clone();
            Array.Copy(BitConverter.GetBytes(float.NaN), 0, bad, 40, 4);
            Check(ChallengeFriendlyFireWire.IsComplete(bad, 0x4D475445, ProtocolRevision)
                && !ChallengeFriendlyFireWire.TryRead(bad, out parsed),
                "non-finite source force accepted");
            bad = (byte[])packet.Clone();
            Array.Copy(BitConverter.GetBytes(float.PositiveInfinity), 0, bad, 44, 4);
            Check(ChallengeFriendlyFireWire.IsComplete(bad, 0x4D475445, ProtocolRevision)
                && !ChallengeFriendlyFireWire.TryRead(bad, out parsed),
                "non-finite source velocity accepted");
            bad = (byte[])packet.Clone(); Array.Copy(BitConverter.GetBytes(1f), 0, bad, 20, 4); bad[6] = ChallengeFriendlyFireWire.Claim;
            Check(ChallengeFriendlyFireWire.IsComplete(bad, 0x4D475445, ProtocolRevision),
                "shape validation consumed payload semantics");
            Check(!ChallengeFriendlyFireWire.TryRead(bad, out parsed),
                "claim with damage accepted");
            bad = (byte[])packet.Clone(); bad[6] = ChallengeFriendlyFireWire.Stop;
            Array.Clear(bad, 20, 4);
            Check(ChallengeFriendlyFireWire.TryRead(bad, out parsed)
                && parsed.Kind == ChallengeFriendlyFireWire.Stop && parsed.Damage == 0f,
                "zero-damage stop was rejected");
            value.Source.FireGoop = "goop-beta-name";
            byte[] longer = ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, value);
            Check(longer.Length == ChallengeFriendlyFireWire.Size
                + Encoding.UTF8.GetByteCount(value.Source.FireGoop), "dynamic goop length was fixed");
            Check(ChallengeFriendlyFireWire.TryRead(longer, out parsed)
                && parsed.Source.FireGoop == "goop-beta-name", "dynamic goop name was not preserved");
            longer[39]++;
            Check(!ChallengeFriendlyFireWire.IsComplete(longer, 0x4D475445, ProtocolRevision),
                "declared dynamic goop length was not enforced");
        }

        private static void TestPlayerDamage()
        {
            Check(Math.Abs(ChallengeFriendlyFireRules.PlayerHitDamage(4f, false, 2,
                new float[] { 1f, 0.5f }) - 4f) < 0.0001f,
                "unpierced shot was scaled");
            Check(Math.Abs(ChallengeFriendlyFireRules.PlayerHitDamage(4f, true, 2,
                new float[] { 1f, 0.5f }) - 2f) < 0.0001f,
                "native pierce scaling missing");
            HealthHaver health = new HealthHaver { IsPlayer = true, Health = 10f };
            health.ApplyDamage(9f, Vector2.zero, "test", CoreDamageTypes.Fire, DamageCategory.Normal);
            Check(Math.Abs(health.AppliedDamage - 0.5f) < 0.0001f
                && Math.Abs(health.Health - 9.5f) < 0.0001f, "player PVP cap was bypassed");
            health = new HealthHaver { IsPlayer = true, Health = 10f };
            health.ApplyDamage(9f, Vector2.zero, "test", CoreDamageTypes.Fire, DamageCategory.BlackBullet);
            Check(Math.Abs(health.AppliedDamage - 1f) < 0.0001f
                && Math.Abs(health.Health - 9f) < 0.0001f, "black bullet player rule changed");
        }

        private static void TestFirstBounceArm()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 1, 10);
            Projectile projectile = new Projectile
            {
                Owner = plugin.testLocal, ModifiedDamage = 6.5f,
                damageTypes = CoreDamageTypes.Fire,
                ignoreDamageCaps = true
            };
            projectile.m_healthHaverHitCount = 2;
            projectile.m_hasPierced = true;
            PlayerShot shot = new PlayerShot
            {
                frame = new NetworkProjectile { id = 55 },
                ownerLease = new PlayerShotOwnerLease { slot = 1 }
            };
            plugin.localPlayerShots[projectile] = shot;
            BounceProjModifier bounce = new BounceProjModifier();
            bounce.Attach(projectile);
            EtgMultiplayerPlugin.ChallengeFriendlyFireFirstBouncePostfix(
                plugin.testModifier, bounce, null);
            Check(plugin.sentPackets.Count == 1, "first bounce did not emit one arm packet");
            Check(plugin.challengeFriendlyFireArmed.Count == 1, "first bounce did not bind the exact shot");
            ChallengeFriendlyFireWire.Event parsed;
            Check(ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[0], out parsed),
                "arm packet is not a valid EF message");
            Check(parsed.Kind == ChallengeFriendlyFireWire.Arm && parsed.OwnerSlot == 1
                && parsed.Room == 10 && parsed.Generation == 7 && parsed.ShotId == 55
                && Math.Abs(parsed.Damage - 3.25f) < 0.0001f
                && (parsed.Flags & ChallengeFriendlyFireWire.IgnoreDamageCaps) != 0,
                "arm did not use the player branch damage");
            Time.unscaledTime = 0.3f;
            plugin.TickChallengeFriendlyFire(0.016f);
            Check(plugin.sentPackets.Count == 2, "live armed shot was not replayed");
            Check(ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[1], out parsed)
                && parsed.Kind == ChallengeFriendlyFireWire.Arm
                && parsed.ShotId == 55, "arm replay lost the shot identity");
        }

        private static void TestFirstBounceSourceFields()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 1, 80);
            Projectile projectile = new Projectile
            {
                Owner = plugin.testLocal, ModifiedDamage = 8f,
                damageTypes = CoreDamageTypes.Fire, AppliesSpeedModifier = true,
                SpeedApplyChance = 0.35f, AppliesFire = true, FireApplyChance = 0.45f,
                HasFixedKnockbackDirection = true, FixedKnockbackDirection = 90f
            };
            projectile.baseData.force = 3.5f;
            projectile.specRigidbody.Velocity = new Vector2(2f, -3f);
            projectile.Direction = new Vector2(0.8f, 0.6f);
            projectile.Speed = 10f;
            projectile.transform.eulerAngles = new Vector3(0f, 0f, 37f);
            projectile.sprite.FlipX = true;
            projectile.sprite.FlipY = false;
            PlayerShot shot = new PlayerShot
            {
                frame = new NetworkProjectile
                {
                    id = 101, template = 12, module = 2, variant = 3, kind = 1
                },
                ownerLease = new PlayerShotOwnerLease { slot = 1 }
            };
            plugin.localPlayerShots[projectile] = shot;
            BounceProjModifier bounce = new BounceProjModifier();
            bounce.Attach(projectile);
            EtgMultiplayerPlugin.ChallengeFriendlyFireFirstBouncePostfix(
                plugin.testModifier, bounce, null);
            ChallengeFriendlyFireWire.Event arm;
            Check(ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[0], out arm)
                && arm.Source.Template == 12 && arm.Source.Module == 2
                && arm.Source.Variant == 3 && arm.Source.Kind == 1
                && Math.Abs(arm.Source.Force - 3.5f) < 0.0001f
                && Math.Abs(arm.Source.VelocityX - 2f) < 0.0001f
                && Math.Abs(arm.Source.VelocityY + 3f) < 0.0001f
                && Math.Abs(arm.Source.MotionX - 8f) < 0.0001f
                && Math.Abs(arm.Source.MotionY - 6f) < 0.0001f
                && Math.Abs(arm.Source.KnockbackX) < 0.0001f
                && Math.Abs(arm.Source.KnockbackY - 1f) < 0.0001f
                && Math.Abs(arm.Source.Angle - 37f) < 0.0001f
                && arm.Source.Flip == 1
                && arm.Source.Effects == (ChallengeFriendlyFireWire.SpeedEffect
                    | ChallengeFriendlyFireWire.DirectFire)
                && Math.Abs(arm.Source.SpeedChance - 0.35f) < 0.0001f
                && Math.Abs(arm.Source.FireChance - 0.45f) < 0.0001f
                && arm.Source.FireSource == 0, "first bounce did not capture real source fields");

            Time.unscaledTime = 0.3f;
            projectile.baseData.force = 4.5f;
            projectile.specRigidbody.Velocity = new Vector2(5f, 6f);
            projectile.Direction = new Vector2(-0.6f, 0.8f);
            projectile.Speed = 15f;
            projectile.FixedKnockbackDirection = 180f;
            projectile.transform.eulerAngles = new Vector3(0f, 0f, 91f);
            projectile.sprite.FlipX = false;
            projectile.sprite.FlipY = true;
            projectile.SpeedApplyChance = 0.7f;
            projectile.FireApplyChance = 0.8f;
            plugin.TickChallengeFriendlyFire(0.016f);
            Check(plugin.sentPackets.Count == 2
                && ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[1], out arm)
                && arm.ShotId == 101 && Math.Abs(arm.Source.Force - 4.5f) < 0.0001f
                && Math.Abs(arm.Source.VelocityX - 5f) < 0.0001f
                && Math.Abs(arm.Source.VelocityY - 6f) < 0.0001f
                && Math.Abs(arm.Source.MotionX + 9f) < 0.0001f
                && Math.Abs(arm.Source.MotionY - 12f) < 0.0001f
                && Math.Abs(arm.Source.KnockbackX + 1f) < 0.0001f
                && Math.Abs(arm.Source.Angle - 91f) < 0.0001f
                && arm.Source.Flip == 2
                && Math.Abs(arm.Source.SpeedChance - 0.7f) < 0.0001f
                && Math.Abs(arm.Source.FireChance - 0.8f) < 0.0001f,
                "arm replay did not capture changed source fields");

            ModifyProjectileSynergyProcessor synergy = new ModifyProjectileSynergyProcessor
            {
                FireEffect = new GameActorFireEffect { AffectsPlayers = true }
            };
            projectile.Attach(synergy);
            projectile.fireEffect = synergy.FireEffect;
            Time.unscaledTime = 0.6f;
            plugin.TickChallengeFriendlyFire(0.016f);
            Check(plugin.sentPackets.Count == 3
                && ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[2], out arm)
                && arm.Source.FireSource == 1, "synergy fire source was not captured");

            GoopDefinition goop = new GoopDefinition
            {
                name = "goop-hit-source",
                fireEffect = new GameActorFireEffect { AffectsPlayers = true }
            };
            Resources.Goops.Add(goop);
            synergy.FireEffect = new GameActorFireEffect { AffectsPlayers = true };
            projectile.fireEffect = goop.fireEffect;
            Time.unscaledTime = 0.9f;
            plugin.TickChallengeFriendlyFire(0.016f);
            Check(plugin.sentPackets.Count == 4
                && ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[3], out arm)
                && arm.Source.FireSource == 2 && arm.Source.FireGoop == "goop-hit-source",
                "goop fire source was not captured");

            projectile.statusEffectsToApply.Add(new GameActorFireEffect { AffectsPlayers = true });
            Time.unscaledTime = 1.2f;
            plugin.TickChallengeFriendlyFire(0.016f);
            Check(plugin.sentPackets.Count == 5
                && ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[4], out arm)
                && (arm.Source.Effects & ChallengeFriendlyFireWire.FireBullets) != 0,
                "fire-bullet status effect was not captured");
        }

        private static void TestVictimEffects()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 2, 81);
            plugin.AddGhost(1, 201, Vector2.zero, 0.1f);
            GameActorSpeedEffect speed = new GameActorSpeedEffect { AffectsPlayers = true };
            GameActorFireEffect directFire = new GameActorFireEffect { AffectsPlayers = true };
            GameActorFireEffect statusFire = new GameActorFireEffect { AffectsPlayers = true };
            testShotPrefab = new Projectile { speedEffect = speed, fireEffect = directFire };
            PickupObjectDatabase.Status295 = new BulletStatusEffectItem
            {
                FireModifierEffect = statusFire
            };
            UnityEngine.Random.value = 0.99f;
            ChallengeFriendlyFireWire.Event hit = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 1, Kind = ChallengeFriendlyFireWire.Hit, Room = 81,
                Generation = 7, ShotId = 201, Damage = 0.1f, VictimSlot = 2,
                DamageTypes = (byte)CoreDamageTypes.Fire,
                Source = new ChallengeFriendlyFireWire.ShotData
                {
                    Kind = 1, Effects = ChallengeFriendlyFireWire.SpeedEffect
                        | ChallengeFriendlyFireWire.DirectFire | ChallengeFriendlyFireWire.FireBullets,
                    SpeedChance = 0f, FireChance = 0f
                }
            };
            byte[] hitPacket = ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit);
            plugin.HandleChallengeFriendlyFirePacket(hitPacket);
            Check(CountEffect(plugin.testLocal.AppliedEffects, speed) == 1,
                "speed effect was not applied once");
            Check(CountEffect(plugin.testLocal.AppliedEffects, directFire) == 1,
                "direct fire did not bypass a second chance roll");
            Check(CountEffect(plugin.testLocal.AppliedEffects, statusFire) == 1,
                "Fire295 effect was rerolled or missed");
            plugin.HandleChallengeFriendlyFirePacket(hitPacket);
            Check(plugin.testLocal.AppliedEffects.Count == 3,
                "duplicate hit applied effects twice");

            plugin.ResetFriendlyFireFixture(true, 2, 82);
            plugin.AddGhost(1, 202, Vector2.zero, 0.1f);
            testShotPrefab = new Projectile
            {
                speedEffect = new GameActorSpeedEffect { AffectsPlayers = true },
                fireEffect = new GameActorFireEffect { AffectsPlayers = true }
            };
            plugin.testLocal.healthHaver.Health = 0.1f;
            KnockbackDoer knockback = new KnockbackDoer { deathMultiplier = 5f };
            plugin.testLocal.specRigidbody.knockbackDoer = knockback;
            ChallengeFriendlyFireWire.Event lethal = hit;
            lethal.Room = 82;
            lethal.ShotId = 202;
            lethal.Damage = 1f;
            lethal.Flags = ChallengeFriendlyFireWire.IgnoreDamageCaps;
            lethal.Source.Force = 2.5f;
            lethal.Source.KnockbackX = 1f;
            lethal.Source.KnockbackY = 0f;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, lethal));
            Check(plugin.testLocal.healthHaver.IsDead, "lethal hit did not kill the local player");
            Check(plugin.testLocal.AppliedEffects.Count == 0, "dead victim still received status effects");
            Check(knockback.ApplyCalls == 1 && Math.Abs(knockback.LastForce - 12.5f) < 0.0001f,
                "death knockback multiplier was not applied");

            plugin.ResetFriendlyFireFixture(true, 2, 83);
            plugin.AddGhost(1, 203, Vector2.zero, 0.1f);
            GameActorFireEffect baseFire = new GameActorFireEffect { AffectsPlayers = true };
            GameActorFireEffect synergyFire = new GameActorFireEffect { AffectsPlayers = true };
            Projectile prefab = new Projectile { fireEffect = baseFire };
            prefab.Attach(new ModifyProjectileSynergyProcessor { FireEffect = synergyFire });
            testShotPrefab = prefab;
            ChallengeFriendlyFireWire.Event synergyHit = hit;
            synergyHit.Room = 83;
            synergyHit.ShotId = 203;
            synergyHit.Source.FireSource = 1;
            synergyHit.Source.Effects = ChallengeFriendlyFireWire.DirectFire;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, synergyHit));
            Check(CountEffect(plugin.testLocal.AppliedEffects, synergyFire) == 1
                && CountEffect(plugin.testLocal.AppliedEffects, baseFire) == 0,
                "victim did not resolve the synergy fire effect");

            plugin.ResetFriendlyFireFixture(true, 2, 83);
            plugin.AddGhost(1, 204, Vector2.zero, 0.1f);
            GameActorFireEffect goopFire = new GameActorFireEffect { AffectsPlayers = true };
            Resources.Goops.Add(new GoopDefinition { name = "goop-hit-victim", fireEffect = goopFire });
            testShotPrefab = new Projectile { fireEffect = new GameActorFireEffect() };
            ChallengeFriendlyFireWire.Event goopHit = hit;
            goopHit.Room = 83;
            goopHit.ShotId = 204;
            goopHit.Source.FireSource = 2;
            goopHit.Source.FireGoop = "goop-hit-victim";
            goopHit.Source.Effects = ChallengeFriendlyFireWire.DirectFire;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, goopHit));
            Check(CountEffect(plugin.testLocal.AppliedEffects, goopFire) == 1,
                "victim did not resolve the named goop fire effect");
        }

        private static void TestHitVfx()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 2, 84);
            ProjectileImpactVFXPool pool = new ProjectileImpactVFXPool
            {
                alwaysUseMidair = true, midairInheritsRotation = true,
                midairInheritsVelocity = true, midairInheritsFlip = true,
                overrideMidairZHeight = 2, overrideMidairDeathVFX = new GameObject(),
                HasProjectileDeathVFX = true
            };
            testShotPrefab = new Projectile { hitEffects = pool };
            GameObject visual = new GameObject();
            BraveBehaviour behaviour = visual.AddComponent<BraveBehaviour>();
            behaviour.sprite = visual.AddComponent<tk2dSprite>();
            behaviour.spriteAnimator = new tk2dSpriteAnimator
            {
                DefaultClip = new tk2dSpriteAnimationClip
                {
                    frames = new tk2dSpriteAnimationFrame[2], fps = 10f
                }
            };
            SpawnManager.NextVisual = visual;
            ChallengeFriendlyFireWire.Event hit = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 1, Kind = ChallengeFriendlyFireWire.Hit, Room = 84,
                Generation = 7, ShotId = 301, Damage = 0.1f, VictimSlot = 3,
                Flags = ChallengeFriendlyFireWire.Survive,
                Source = new ChallengeFriendlyFireWire.ShotData
                {
                    Kind = 1, VelocityX = 4f, VelocityY = 3f, MotionX = 8f, MotionY = 6f,
                    Angle = 33f, Flip = 3
                },
                ContactX = 1f, ContactY = 2f, ShotX = 5f, ShotY = 6f, ShotZ = 7f
            };
            byte[] hitPacket = ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit);
            plugin.HandleChallengeFriendlyFirePacket(hitPacket);
            SimpleMover mover = visual.GetComponent<SimpleMover>();
            Check(SpawnManager.SpawnCalls == 1 && visual.transform.position.x == 5f
                && visual.transform.position.y == 6f && visual.transform.position.z == 7f,
                "midair hit VFX did not spawn at the captured shot position");
            Check(visual.transform.localRotation.z == 33f,
                "midair hit VFX did not inherit the captured angle");
            Check(behaviour.sprite.FlipX && behaviour.sprite.FlipY
                && Math.Abs(behaviour.sprite.HeightOffGround - 2f) < 0.0001f,
                "midair hit VFX did not inherit flip or height");
            Check(mover != null && Math.Abs(mover.velocity.x - 3.2f) < 0.0001f
                && Math.Abs(mover.velocity.y - 2.4f) < 0.0001f
                && Math.Abs(mover.acceleration.x + 16f) < 0.0001f
                && Math.Abs(mover.acceleration.y + 12f) < 0.0001f,
                "midair hit VFX did not use captured motion instead of rigidbody velocity");
            plugin.HandleChallengeFriendlyFirePacket(hitPacket);
            Check(SpawnManager.SpawnCalls == 1 && pool.ProjectileDeathCalls == 0,
                "survivable duplicate hit spawned hit or death VFX twice");

            plugin.ResetFriendlyFireFixture(true, 2, 85);
            pool = new ProjectileImpactVFXPool
            {
                alwaysUseMidair = true, suppressMidairDeathVfx = true,
                overrideMidairDeathVFX = new GameObject()
            };
            testShotPrefab = new Projectile { hitEffects = pool };
            hit.Room = 85;
            hit.ShotId = 302;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(SpawnManager.SpawnCalls == 0, "suppressed midair hit VFX still spawned");
            testShotPrefab.SuppressHitEffects = true;
            pool.suppressMidairDeathVfx = false;
            hit.ShotId = 303;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(SpawnManager.SpawnCalls == 0, "prefab suppress-hit-effects still spawned VFX");

            plugin.ResetFriendlyFireFixture(true, 2, 86);
            pool = new ProjectileImpactVFXPool
            {
                HasProjectileDeathVFX = true, CenterDeathVFXOnProjectile = true
            };
            testShotPrefab = new Projectile { hitEffects = pool };
            SpeculativeRigidbody observer = new SpeculativeRigidbody();
            plugin.remoteTargetBodies[3] = observer;
            hit.Room = 86;
            hit.ShotId = 304;
            hit.Flags = 0;
            hit.CenterX = 30f;
            hit.CenterY = 40f;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(pool.EnemyImpactCalls == 1 && ReferenceEquals(pool.LastImpactTarget, observer.transform)
                && pool.LastImpactDeath && pool.ProjectileDeathCalls == 1
                && Math.Abs(pool.LastProjectileDeathPosition.x - 30f) < 0.0001f
                && Math.Abs(pool.LastProjectileDeathPosition.y - 40f) < 0.0001f,
                "death-any did not use center and target observer exactly once");
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(pool.EnemyImpactCalls == 1 && pool.ProjectileDeathCalls == 1,
                "duplicate hit repeated direct or death-any VFX");

            plugin.ResetFriendlyFireFixture(true, 2, 87);
            pool = new ProjectileImpactVFXPool
            {
                HasProjectileDeathVFX = true, CenterDeathVFXOnProjectile = false
            };
            testShotPrefab = new Projectile { hitEffects = pool };
            hit.Room = 87;
            hit.ShotId = 305;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(pool.ProjectileDeathCalls == 1
                && Math.Abs(pool.LastProjectileDeathPosition.x - 1f) < 0.0001f
                && Math.Abs(pool.LastProjectileDeathPosition.y - 2f) < 0.0001f,
                "death-any did not select contact when CenterDeathVFXOnProjectile was false");

            plugin.ResetFriendlyFireFixture(true, 1, 88);
            pool = new ProjectileImpactVFXPool
            {
                HasProjectileDeathVFX = true, CenterDeathVFXOnProjectile = false
            };
            testShotPrefab = new Projectile { hitEffects = pool };
            hit.Room = 88;
            hit.ShotId = 306;
            hit.OwnerSlot = 1;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(pool.ProjectileDeathCalls == 1,
                "owner visual-ended hit without source projectile did not replay death-any");

            plugin.ResetFriendlyFireFixture(true, 2, 89);
            pool = new ProjectileImpactVFXPool();
            testShotPrefab = new Projectile { hitEffects = pool };
            GameObject ghost = new GameObject();
            plugin.ghosts[3] = ghost;
            hit.Room = 89;
            hit.ShotId = 307;
            hit.OwnerSlot = 1;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(pool.EnemyImpactCalls == 1
                && ReferenceEquals(pool.LastImpactTarget, ghost.transform),
                "client direct VFX did not reuse the ghost transform without a target body");

            plugin.ResetFriendlyFireFixture(true, 2, 90);
            pool = new ProjectileImpactVFXPool
            {
                HasProjectileDeathVFX = true, CenterDeathVFXOnProjectile = true
            };
            testShotPrefab = new Projectile { hitEffects = pool, SuppressHitEffects = true };
            hit.Room = 90;
            hit.ShotId = 308;
            hit.Flags = 0;
            hit.CenterX = 31f;
            hit.CenterY = 41f;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(pool.EnemyImpactCalls == 0 && pool.ProjectileDeathCalls == 1
                && Math.Abs(pool.LastProjectileDeathPosition.x - 31f) < 0.0001f
                && Math.Abs(pool.LastProjectileDeathPosition.y - 41f) < 0.0001f,
                "suppressed normal impact also suppressed independent death-any VFX");
        }

        private static void TestClientArmClaim()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 1, 20);
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Arm, Room = 20,
                Generation = 7, ShotId = 77, Damage = 3f,
                Source = new ChallengeFriendlyFireWire.ShotData { Kind = 1 }
            };
            plugin.testGroup.LocalActive = false;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm));
            Check(plugin.challengeFriendlyFireArmed.Count == 0,
                "inactive group arm was accepted");
            plugin.testGroup.LocalActive = true;
            plugin.testLocal.healthHaver.IsVulnerable = false;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm));
            Check(plugin.challengeFriendlyFireArmed.Count == 1,
                "non-victim participant did not remember the armed shot");
            plugin.testLocal.healthHaver.IsVulnerable = true;
            PixelCollider mainCollider = EtgMultiplayerPlugin.testShotPrefab.specRigidbody.PixelColliders[0];
            PixelCollider auxiliaryCollider = EtgMultiplayerPlugin.testShotPrefab.specRigidbody.PixelColliders[1];
            mainCollider.ManualOffsetX = 160;
            auxiliaryCollider.ManualOffsetX = 0;
            plugin.AddGhost(2, 77, Vector2.zero, 10f);
            plugin.TickChallengeFriendlyFire(0.016f);
            Check(plugin.sentPackets.Count == 0,
                "non-projectile auxiliary hitbox caused damage");
            foreach (ChallengeFriendlyFireArmedShot armed in plugin.challengeFriendlyFireArmed.Values)
                armed.ContactColliders = null;
            mainCollider.ManualOffsetX = 0;
            auxiliaryCollider.ManualOffsetX = 160;
            plugin.AddGhost(2, 77, new Vector2(2f, 0f), 10f);
            plugin.TickChallengeFriendlyFire(0.016f);
            Check(plugin.sentPackets.Count == 0,
                "visual bounds were used instead of the prefab collider");
            plugin.AddGhost(2, 77, Vector2.zero, 10f);
            plugin.TickChallengeFriendlyFire(0.016f);
            Check(plugin.sentPackets.Count == 1, "prefab collider contact did not claim");
            ChallengeFriendlyFireWire.Event claim;
            Check(ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[0], out claim)
                && claim.Kind == ChallengeFriendlyFireWire.Claim
                && claim.OwnerSlot == 2 && claim.ShotId == 77, "claim did not preserve shot identity");
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm));
            Time.unscaledTime += 5f;
            plugin.TickChallengeFriendlyFire(0.016f);
            Check(plugin.sentPackets.Count == 2
                && plugin.challengeFriendlyFireArmed[PlayerShotKey(2, 77)].ClaimSent,
                "duplicate arm cleared the claim latch or did not retry the same pending claim");

            plugin.ResetFriendlyFireFixture(true, 1, 20);
            arm.Room = 21;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm));
            Check(plugin.challengeFriendlyFireArmed.Count == 0, "other-room arm was accepted");
        }

        private static void TestHostArbitration()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(false, 0, 30);
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 1 });
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 2 });
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Arm, Room = 30,
                Generation = 7, ShotId = 5, Damage = 9f,
                Source = new ChallengeFriendlyFireWire.ShotData { Kind = 1 }
            };
            Peer ownerPeer = new Peer { assignedSlot = 2 };
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm), ownerPeer);
            Check(plugin.broadcastPackets.Count == 1, "host did not relay the armed shot");
            ChallengeFriendlyFireWire.Event claim = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Claim, Room = 30,
                Generation = 7, ShotId = 5
            };
            Peer claimant = new Peer { assignedSlot = 1 };
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, claim), claimant);
            Check(plugin.broadcastPackets.Count == 2, "host did not arbitrate the first claim");
            ChallengeFriendlyFireWire.Event hit;
            Check(ChallengeFriendlyFireWire.TryRead(plugin.broadcastPackets[1], out hit)
                && hit.Kind == ChallengeFriendlyFireWire.Hit && hit.VictimSlot == 1
                && hit.OwnerSlot == 2 && hit.ShotId == 5, "host hit did not carry victim identity");
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm), ownerPeer);
            Check(plugin.broadcastPackets.Count == 2,
                "arm after the terminal result re-armed the shot");
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, claim), claimant);
            Check(plugin.broadcastPackets.Count == 2, "duplicate claim produced a second hit");
        }

        private static void TestSurviveTwoVictimsQueued()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(false, 0, 33);
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 1 });
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 2 });
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 3 });
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Arm, Room = 33,
                Generation = 7, ShotId = 6, Damage = 9f, Flags = ChallengeFriendlyFireWire.Survive,
                Source = new ChallengeFriendlyFireWire.ShotData
                {
                    Kind = 1, Effects = ChallengeFriendlyFireWire.SpeedEffect
                        | ChallengeFriendlyFireWire.DirectFire,
                    SpeedChance = 0.5f, FireChance = 0.5f
                }
            };
            Peer ownerPeer = new Peer { assignedSlot = 2 };
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm), ownerPeer);
            UnityEngine.Random.value = 0.1f;
            Peer firstVictim = new Peer { assignedSlot = 1 };
            ChallengeFriendlyFireWire.Event claim = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Claim, Room = 33,
                Generation = 7, ShotId = 6,
                ContactX = 1.25f, ContactY = 2.5f, ShotX = 3f, ShotY = 4f, ShotZ = 5f,
                CenterX = 4.5f, CenterY = 5.5f
            };
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, claim), firstVictim);
            ChallengeFriendlyFireWire.Event firstHit;
            Check(plugin.broadcastPackets.Count == 2
                && ChallengeFriendlyFireWire.TryRead(plugin.broadcastPackets[1], out firstHit)
                && firstHit.Kind == ChallengeFriendlyFireWire.Hit && firstHit.VictimSlot == 1
                && Math.Abs(firstHit.ContactX - 1.25f) < 0.0001f
                && Math.Abs(firstHit.ContactY - 2.5f) < 0.0001f
                && Math.Abs(firstHit.ShotX - 3f) < 0.0001f
                && Math.Abs(firstHit.ShotY - 4f) < 0.0001f
                && Math.Abs(firstHit.ShotZ - 5f) < 0.0001f
                && Math.Abs(firstHit.CenterX - 4.5f) < 0.0001f
                && Math.Abs(firstHit.CenterY - 5.5f) < 0.0001f
                && firstHit.Source.Effects == (ChallengeFriendlyFireWire.SpeedEffect
                    | ChallengeFriendlyFireWire.DirectFire)
                && UnityEngine.Random.Reads == 2,
                "first victim claim was not arbitrated");
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, claim), firstVictim);
            Check(plugin.broadcastPackets.Count == 2 && UnityEngine.Random.Reads == 2,
                "duplicate first victim claim re-rolled probabilities");

            Peer secondVictim = new Peer { assignedSlot = 3 };
            claim.ContactX = 6.5f;
            claim.ContactY = 7.5f;
            claim.ShotX = 8f;
            claim.ShotY = 9f;
            claim.ShotZ = 10f;
            claim.CenterX = 11f;
            claim.CenterY = 12f;
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, claim), secondVictim);
            Check(UnityEngine.Random.Reads == 2,
                "queued second victim rolled probabilities before its Hit");
            arm.HitIndex = 1;
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm), ownerPeer);
            ChallengeFriendlyFireWire.Event secondHit = new ChallengeFriendlyFireWire.Event();
            bool foundSecondHit = false;
            for (int index = 2; index < plugin.broadcastPackets.Count; index++)
            {
                ChallengeFriendlyFireWire.Event value;
                if (ChallengeFriendlyFireWire.TryRead(plugin.broadcastPackets[index], out value)
                    && value.Kind == ChallengeFriendlyFireWire.Hit && value.VictimSlot == 3)
                {
                    secondHit = value;
                    foundSecondHit = true;
                    break;
                }
            }
            Check(foundSecondHit && Math.Abs(secondHit.ContactX - 6.5f) < 0.0001f
                && Math.Abs(secondHit.ContactY - 7.5f) < 0.0001f
                && Math.Abs(secondHit.ShotX - 8f) < 0.0001f
                && Math.Abs(secondHit.ShotY - 9f) < 0.0001f
                && Math.Abs(secondHit.ShotZ - 10f) < 0.0001f
                && Math.Abs(secondHit.CenterX - 11f) < 0.0001f
                && Math.Abs(secondHit.CenterY - 12f) < 0.0001f
                && secondHit.Source.Effects == (ChallengeFriendlyFireWire.SpeedEffect
                    | ChallengeFriendlyFireWire.DirectFire)
                && UnityEngine.Random.Reads == 4,
                "second victim was not hit with its own contact and one probability roll");
        }

        private static void TestLateClaimUsesCurrentArmIndex()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(false, 0, 34);
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 1 });
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 2 });
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 3 });
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Arm, Room = 34,
                Generation = 7, ShotId = 7, Damage = 8f, Flags = ChallengeFriendlyFireWire.Survive,
                Source = new ChallengeFriendlyFireWire.ShotData
                {
                    Kind = 1, Effects = ChallengeFriendlyFireWire.SpeedEffect
                        | ChallengeFriendlyFireWire.DirectFire,
                    SpeedChance = 0.5f, FireChance = 0.5f
                }
            };
            Peer ownerPeer = new Peer { assignedSlot = 2 };
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm), ownerPeer);
            UnityEngine.Random.value = 0.1f;
            ChallengeFriendlyFireWire.Event claim = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Claim, Room = 34,
                Generation = 7, ShotId = 7, HitIndex = 0,
                ContactX = 1f, ContactY = 2f, ShotX = 3f, ShotY = 4f, ShotZ = 5f
            };
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, claim),
                new Peer { assignedSlot = 1 });
            ChallengeFriendlyFireWire.Event firstHit;
            Check(plugin.broadcastPackets.Count == 2
                && ChallengeFriendlyFireWire.TryRead(plugin.broadcastPackets[1], out firstHit)
                && firstHit.VictimSlot == 1 && firstHit.HitIndex == 0
                && Math.Abs(firstHit.Damage - 8f) < 0.0001f
                && UnityEngine.Random.Reads == 2,
                "first victim did not establish survivable HitIndex N");

            arm.HitIndex = 1;
            arm.Damage = 4f;
            arm.Source.SpeedChance = 0.25f;
            arm.Source.FireChance = 0.75f;
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, arm), ownerPeer);
            Check(plugin.broadcastPackets.Count == 3 && UnityEngine.Random.Reads == 2,
                "owner Arm N+1 changed probability state before a new victim Hit");

            claim.HitIndex = 0;
            claim.ContactX = 20.5f;
            claim.ContactY = 21.5f;
            claim.ShotX = 22f;
            claim.ShotY = 23f;
            claim.ShotZ = 24f;
            byte[] lateClaimPacket = ChallengeFriendlyFireWire.Build(
                0x4D475445, ProtocolRevision, claim);
            plugin.HandleClientChallengeFriendlyFirePacket(
                lateClaimPacket, new Peer { assignedSlot = 3 });
            ChallengeFriendlyFireWire.Event lateHit = new ChallengeFriendlyFireWire.Event();
            bool foundLateHit = false;
            for (int index = 3; index < plugin.broadcastPackets.Count; index++)
            {
                ChallengeFriendlyFireWire.Event value;
                if (ChallengeFriendlyFireWire.TryRead(plugin.broadcastPackets[index], out value)
                    && value.Kind == ChallengeFriendlyFireWire.Hit && value.VictimSlot == 3)
                {
                    lateHit = value;
                    foundLateHit = true;
                    break;
                }
            }
            Check(foundLateHit && lateHit.HitIndex == 1
                && Math.Abs(lateHit.Damage - 4f) < 0.0001f
                && Math.Abs(lateHit.Source.SpeedChance - 0.25f) < 0.0001f
                && Math.Abs(lateHit.Source.FireChance - 0.75f) < 0.0001f
                && Math.Abs(lateHit.ContactX - 20.5f) < 0.0001f
                && Math.Abs(lateHit.ContactY - 21.5f) < 0.0001f
                && Math.Abs(lateHit.ShotX - 22f) < 0.0001f
                && Math.Abs(lateHit.ShotY - 23f) < 0.0001f
                && Math.Abs(lateHit.ShotZ - 24f) < 0.0001f
                && UnityEngine.Random.Reads == 4,
                "late Claim N did not use current Arm N+1 and its own contact");
            int packetsAfterLateHit = plugin.broadcastPackets.Count;
            plugin.HandleClientChallengeFriendlyFirePacket(
                lateClaimPacket, new Peer { assignedSlot = 3 });
            Check(plugin.broadcastPackets.Count == packetsAfterLateHit
                && UnityEngine.Random.Reads == 4,
                "duplicate late Claim N rerolled probabilities or emitted another Hit");
        }

        private static void TestOwnerStop()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 1, 40);
            Projectile projectile = new Projectile { Owner = plugin.testLocal };
            PlayerShot shot = new PlayerShot
            {
                frame = new NetworkProjectile { id = 9 },
                ownerLease = new PlayerShotOwnerLease { slot = 1 }
            };
            plugin.localPlayerShots[projectile] = shot;
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 1, Kind = ChallengeFriendlyFireWire.Arm, Room = 40,
                Generation = 7, ShotId = 9, Damage = 9f,
                Source = new ChallengeFriendlyFireWire.ShotData { Kind = 1 }
            };
            plugin.ChallengeFriendlyFireRemember(arm);
            plugin.AddGhost(1, 9, Vector2.zero, 0.1f);
            ChallengeFriendlyFireWire.Event hit = arm;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(projectile.NormalDeathCalls == 1 && projectile.DieInAirCalls == 0,
                "owner source projectile was not ended through normal projectile death");
            Check(!plugin.teammateShots.ContainsKey(PlayerShotKey(1, 9))
                && plugin.endedTeammateShots.Contains(PlayerShotKey(1, 9)),
                "owner did not close the same-shot ghost");
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(projectile.NormalDeathCalls == 1 && projectile.DieInAirCalls == 0,
                "duplicate hit repeated normal projectile death");
        }

        private static void TestTerminalNormalDeath()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 1, 41);
            PixelCollider myCollider = new PixelCollider
            {
                CollisionLayer = CollisionLayer.Projectile,
                UnitBottomLeft = new Vector2(0.5f, 1.5f),
                UnitTopRight = new Vector2(1.5f, 2.5f)
            };
            PixelCollider victimCollider = new PixelCollider
            {
                CollisionLayer = CollisionLayer.EnemyHitBox
            };
            SpeculativeRigidbody victim = new SpeculativeRigidbody
            {
                HitboxPixelCollider = victimCollider
            };
            plugin.remoteTargetBodies[3] = victim;
            ProjectileImpactVFXPool pool = new ProjectileImpactVFXPool
            {
                HasProjectileDeathVFX = true,
                CenterDeathVFXOnProjectile = true
            };
            testShotPrefab = new Projectile { hitEffects = pool };
            Projectile projectile = new Projectile { Owner = plugin.testLocal, ModifiedDamage = 9f };
            projectile.specRigidbody.HitboxPixelCollider = myCollider;
            plugin.localPlayerShots[projectile] = new PlayerShot
            {
                frame = new NetworkProjectile { id = 91 },
                ownerLease = new PlayerShotOwnerLease { slot = 1 }
            };
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 1, Kind = ChallengeFriendlyFireWire.Arm, Room = 41,
                Generation = 7, ShotId = 91, Damage = 9f,
                Source = new ChallengeFriendlyFireWire.ShotData
                {
                    Kind = 1, VelocityX = 3f, VelocityY = 4f
                }
            };
            plugin.ChallengeFriendlyFireRemember(arm);
            ChallengeFriendlyFireWire.Event hit = arm;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 3;
            hit.ContactX = 1.5f;
            hit.ContactY = 2.5f;
            hit.ShotX = 6.5f;
            hit.ShotY = 7.5f;
            hit.ShotZ = 8f;
            hit.CenterX = 3f;
            hit.CenterY = 4f;
            byte[] packet = ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit);
            plugin.HandleChallengeFriendlyFirePacket(packet);
            CollisionData collision = projectile.LastNormalDeathCollision;
            Check(projectile.NormalDeathCalls == 1 && projectile.DieInAirCalls == 0
                && projectile.LastNormalDeathParameter,
                "terminal owner hit did not enter normal projectile death exactly once");
            Check(collision != null
                && Math.Abs(collision.Contact.x - 1.5f) < 0.0001f
                && Math.Abs(collision.Contact.y - 2.5f) < 0.0001f
                && ReferenceEquals(collision.MyRigidbody, projectile.specRigidbody)
                && ReferenceEquals(collision.OtherRigidbody, victim)
                && ReferenceEquals(collision.MyPixelCollider, myCollider)
                && ReferenceEquals(collision.OtherPixelCollider, victimCollider),
                "normal projectile death did not receive the observed contact and victim proxy");
            Check(Math.Abs(collision.NewPixelsToMove.x - 32f) < 0.0001f
                && Math.Abs(collision.NewPixelsToMove.y - 32f) < 0.0001f
                && CollisionData.Pool.AllocateCalls == 1 && CollisionData.Pool.FreeCalls == 1
                && ReferenceEquals(CollisionData.Pool.LastFreed, collision),
                "normal projectile death did not use shot position and UnitCenter pixel conversion");
            Check(plugin.testLocal.healthHaver.AppliedDamage == 0f,
                "owner normal projectile death applied a second local damage");
            Check(pool.ProjectileDeathCalls == 0,
                "owner normal projectile death replayed the death-any VFX");
            plugin.HandleChallengeFriendlyFirePacket(packet);
            Check(projectile.NormalDeathCalls == 1 && projectile.DieInAirCalls == 0
                && CollisionData.Pool.AllocateCalls == 1,
                "duplicate hit repeated terminal collision or damage");
        }

        private static void TestVictimDamage()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 2, 50);
            plugin.AddGhost(1, 11, Vector2.zero, 0.1f);
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 1, Kind = ChallengeFriendlyFireWire.Arm, Room = 50,
                Generation = 7, ShotId = 11, Damage = 9f,
                Flags = ChallengeFriendlyFireWire.IgnoreDamageCaps,
                DamageTypes = (byte)CoreDamageTypes.Fire,
                Source = new ChallengeFriendlyFireWire.ShotData { Kind = 1 }
            };
            plugin.ChallengeFriendlyFireRemember(arm);
            ChallengeFriendlyFireWire.Event hit = arm;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(Math.Abs(plugin.testLocal.healthHaver.AppliedDamage - 0.5f) < 0.0001f
                && Math.Abs(plugin.testLocal.healthHaver.Health - 9.5f) < 0.0001f,
                "victim did not apply native player PVP damage");
            Check(plugin.testLocal.healthHaver.AppliedTypes == CoreDamageTypes.Fire,
                "victim lost native damage types");
            Check(plugin.testLocal.healthHaver.AppliedIgnoreDamageCaps
                && ReferenceEquals(plugin.testLocal.healthHaver.AppliedHitPixelCollider,
                    plugin.testLocal.specRigidbody.HitboxPixelCollider),
                "victim lost native damage-call arguments");
            Check(!plugin.teammateShots.ContainsKey(PlayerShotKey(1, 11))
                && plugin.endedTeammateShots.Contains(PlayerShotKey(1, 11)),
                "victim did not close the same-shot ghost");

            plugin.ResetFriendlyFireFixture(true, 2, 50);
            arm.Kind = ChallengeFriendlyFireWire.Arm;
            arm.Damage = 9f;
            arm.Flags = ChallengeFriendlyFireWire.IgnoreDamageCaps;
            plugin.ChallengeFriendlyFireRemember(arm);
            plugin.AddGhost(1, 11, Vector2.zero, 0.1f);
            plugin.endedTeammateShots.Add(PlayerShotKey(1, 11));
            plugin.DestroyTeammateShot(PlayerShotKey(1, 11));
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(Math.Abs(plugin.testLocal.healthHaver.AppliedDamage - 0.5f) < 0.0001f
                && Math.Abs(plugin.testLocal.healthHaver.Health - 9.5f) < 0.0001f,
                "late hit was lost after the local 0x78 end");
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(Math.Abs(plugin.testLocal.healthHaver.Health - 9.5f) < 0.0001f,
                "duplicate hit applied victim damage twice");
        }

        private static void TestBlank()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 1, 60);
            plugin.AddGhost(2, 12, Vector2.zero, 0.1f);
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Arm, Room = 60,
                Generation = 7, ShotId = 12, Damage = 2f,
                Source = new ChallengeFriendlyFireWire.ShotData { Kind = 1 }
            };
            plugin.ChallengeFriendlyFireRemember(arm);
            EtgMultiplayerPlugin.ChallengeFriendlyFireBlankPrefix(Vector2.zero, 1f, true);
            EtgMultiplayerPlugin.ChallengeFriendlyFireBlankPostfix(Vector2.zero, 1f, true);
            ChallengeFriendlyFireWire.Event blank;
            Check(plugin.sentPackets.Count == 1
                && ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[0], out blank)
                && blank.Kind == ChallengeFriendlyFireWire.Blank
                && plugin.teammateShots.Count == 1 && plugin.challengeFriendlyFireArmed.Count == 1,
                "client blank did not request host arbitration");

            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.ResetFriendlyFireFixture(false, 0, 60);
            host.testGroup.Participants.Add(new ChallengeParticipant { Slot = 1 });
            host.testGroup.Participants.Add(new ChallengeParticipant { Slot = 2 });
            host.ChallengeFriendlyFireRemember(arm);
            host.AddGhost(2, 12, Vector2.zero, 0.1f);
            host.HandleClientChallengeFriendlyFirePacket(plugin.sentPackets[0],
                new Peer { assignedSlot = 1 });
            ChallengeFriendlyFireWire.Event stop;
            Check(host.broadcastPackets.Count == 1
                && ChallengeFriendlyFireWire.TryRead(host.broadcastPackets[0], out stop)
                && stop.Kind == ChallengeFriendlyFireWire.Stop
                && host.teammateShots.Count == 0,
                "host did not arbitrate blank into a stop");

            EtgMultiplayerPlugin owner = new EtgMultiplayerPlugin();
            owner.ResetFriendlyFireFixture(true, 2, 60);
            Projectile projectile = new Projectile { Owner = owner.testLocal };
            owner.localPlayerShots[projectile] = new PlayerShot
            {
                frame = new NetworkProjectile { id = 12 },
                ownerLease = new PlayerShotOwnerLease { slot = 2 }
            };
            owner.ChallengeFriendlyFireRemember(arm);
            owner.HandleChallengeFriendlyFirePacket(host.broadcastPackets[0]);
            Check(projectile.DieInAirCalls == 1 && !projectile.LastDieInAirSuppress,
                "stop did not end the owner projectile with normal blank effects");
            Check(owner.testLocal.healthHaver.AppliedDamage == 0f,
                "stop applied victim damage");
            owner.HandleChallengeFriendlyFirePacket(host.broadcastPackets[0]);
            Check(projectile.DieInAirCalls == 1, "duplicate stop ended the owner projectile twice");

            plugin.ResetFriendlyFireFixture(true, 1, 60);
            plugin.AddGhost(2, 12, Vector2.zero, 0.1f);
            plugin.ChallengeFriendlyFireRemember(arm);
            EtgMultiplayerPlugin.ChallengeFriendlyFireBlankPostfix(Vector2.zero, 1f, false);
            Check(plugin.sentPackets.Count == 0 && plugin.challengeFriendlyFireArmed.Count == 1
                && plugin.teammateShots.Count == 1, "non-enemy blank requested a stop");
            EtgMultiplayerPlugin.ChallengeFriendlyFireBlankPrefix(Vector2.zero, 1f, true, false, true);
            EtgMultiplayerPlugin.ChallengeFriendlyFireBlankPostfix(Vector2.zero, 1f, true);
            Check(plugin.sentPackets.Count == 0 && plugin.challengeFriendlyFireArmed.Count == 1
                && plugin.teammateShots.Count == 1, "reflected player bullet blank requested a stop or cleared ghost");
        }

        private static void TestLateClaimAfterVisualEnd()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(false, 0, 31);
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 1 });
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 2 });
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Arm, Room = 31,
                Generation = 7, ShotId = 5, Damage = 4f,
                Source = new ChallengeFriendlyFireWire.ShotData { Kind = 1 }
            };
            plugin.ChallengeFriendlyFireRemember(arm);
            plugin.AddGhost(2, 5, Vector2.zero, 0.1f);
            plugin.DestroyTeammateShot(PlayerShotKey(2, 5));
            Check(plugin.challengeFriendlyFireArmed.ContainsKey(PlayerShotKey(2, 5)),
                "0x78 removed arbitration metadata");
            ChallengeFriendlyFireWire.Event claim = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 2, Kind = ChallengeFriendlyFireWire.Claim, Room = 31,
                Generation = 7, ShotId = 5
            };
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, claim),
                new Peer { assignedSlot = 1 });
            ChallengeFriendlyFireWire.Event hit;
            Check(plugin.broadcastPackets.Count == 1
                && ChallengeFriendlyFireWire.TryRead(plugin.broadcastPackets[0], out hit)
                && hit.Kind == ChallengeFriendlyFireWire.Hit && hit.VictimSlot == 1,
                "late claim after 0x78 was dropped");
        }

        private static void TestHostOwnerVisualEndedLateClaim()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(false, 0, 32);
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 1 });
            plugin.testGroup.Participants.Add(new ChallengeParticipant { Slot = 2 });
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 0, Kind = ChallengeFriendlyFireWire.Arm, Room = 32,
                Generation = 7, ShotId = 5, Damage = 4f,
                Source = new ChallengeFriendlyFireWire.ShotData { Kind = 1 }
            };
            plugin.ChallengeFriendlyFireRemember(arm);
            ulong key = PlayerShotKey(0, 5);
            plugin.ChallengeFriendlyFireVisualEnded(key);
            plugin.TickChallengeFriendlyFire(0.02f);
            Check(plugin.challengeFriendlyFireArmed.ContainsKey(key),
                "host-owner visual end removed arbitration before late claim");
            ChallengeFriendlyFireWire.Event claim = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 0, Kind = ChallengeFriendlyFireWire.Claim, Room = 32,
                Generation = 7, ShotId = 5
            };
            plugin.HandleClientChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, claim),
                new Peer { assignedSlot = 1 });
            ChallengeFriendlyFireWire.Event hit;
            Check(plugin.broadcastPackets.Count == 1
                && ChallengeFriendlyFireWire.TryRead(plugin.broadcastPackets[0], out hit)
                && hit.Kind == ChallengeFriendlyFireWire.Hit && hit.VictimSlot == 1
                && hit.OwnerSlot == 0 && hit.ShotId == 5,
                "host-owner late claim was not arbitrated after visual end");
        }

        private static void TestOwnerBlankCapture()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 1, 61);
            Projectile projectile = new Projectile
            {
                Owner = plugin.testLocal, ForcePlayerBlankable = true,
                sprite = new tk2dSprite()
            };
            projectile.sprite.WorldCenter = Vector2.zero;
            PlayerShot shot = new PlayerShot
            {
                frame = new NetworkProjectile { id = 13 },
                ownerLease = new PlayerShotOwnerLease { slot = 1 }
            };
            plugin.localPlayerShots[projectile] = shot;
            ChallengeFriendlyFireWire.Event arm = new ChallengeFriendlyFireWire.Event
            {
                OwnerSlot = 1, Kind = ChallengeFriendlyFireWire.Arm, Room = 61,
                Generation = 7, ShotId = 13, Damage = 2f,
                Source = new ChallengeFriendlyFireWire.ShotData { Kind = 1 }
            };
            plugin.ChallengeFriendlyFireRemember(arm);
            foreach (ChallengeFriendlyFireArmedShot armed in plugin.challengeFriendlyFireArmed.Values)
                armed.SourceProjectile = projectile;
            EtgMultiplayerPlugin.ChallengeFriendlyFireBlankPrefix(Vector2.zero, 1f, true);
            plugin.localPlayerShots.Remove(projectile);
            EtgMultiplayerPlugin.ChallengeFriendlyFireBlankPostfix(Vector2.zero, 1f, true);
            ChallengeFriendlyFireWire.Event blank;
            Check(plugin.sentPackets.Count == 1
                && ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[0], out blank)
                && blank.Kind == ChallengeFriendlyFireWire.Blank
                && blank.ShotId == 13, "owner blank was not captured before DieInAir");
        }

        private static void TestPierceSurvival()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 1, 70);
            Projectile projectile = new Projectile
            {
                Owner = plugin.testLocal, ModifiedDamage = 8f,
                damageTypes = CoreDamageTypes.Fire
            };
            PierceProjModifier pierce = new PierceProjModifier { penetration = 1 };
            projectile.Attach(pierce);
            PlayerShot shot = new PlayerShot
            {
                frame = new NetworkProjectile { id = 21 },
                ownerLease = new PlayerShotOwnerLease { slot = 1 }
            };
            plugin.localPlayerShots[projectile] = shot;
            BounceProjModifier bounce = new BounceProjModifier();
            bounce.Attach(projectile);
            EtgMultiplayerPlugin.ChallengeFriendlyFireFirstBouncePostfix(
                plugin.testModifier, bounce, null);
            ChallengeFriendlyFireWire.Event arm;
            Check(ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[0], out arm)
                && (arm.Flags & ChallengeFriendlyFireWire.Survive) != 0,
                "pierce shot was not armed as survivable");
            ChallengeFriendlyFireWire.Event hit = arm;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(projectile.m_hasImpactedEnemy, "impacted-enemy flag was not set");
            Check(projectile.DieInAirCalls == 0 && pierce.penetration == 0
                && projectile.m_hasPierced && projectile.m_healthHaverHitCount == 1,
                "native pierce state was not advanced");
            ChallengeFriendlyFireWire.Event next;
            Check(ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[1], out next)
                && next.HitIndex == 1 && (next.Flags & ChallengeFriendlyFireWire.Survive) == 0,
                "next hit did not carry the consumed pierce state");
            hit = next;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(projectile.NormalDeathCalls == 1 && projectile.DieInAirCalls == 0
                && projectile.m_healthHaverHitCount == 2,
                "spent pierce shot did not enter normal projectile death on the next hit");
            Check(projectile.LastNormalDeathParameter && projectile.LastNormalDeathCollision != null,
                "terminal owner hit did not preserve collision death behavior");

            plugin.ResetFriendlyFireFixture(true, 1, 71);
            projectile = new Projectile
            {
                Owner = plugin.testLocal, ModifiedDamage = 8f,
                damageTypes = CoreDamageTypes.Fire
            };
            projectile.BulletScriptSettings.surviveRigidbodyCollisions = true;
            shot = new PlayerShot
            {
                frame = new NetworkProjectile { id = 22 },
                ownerLease = new PlayerShotOwnerLease { slot = 1 }
            };
            plugin.localPlayerShots[projectile] = shot;
            bounce = new BounceProjModifier();
            bounce.Attach(projectile);
            EtgMultiplayerPlugin.ChallengeFriendlyFireFirstBouncePostfix(
                plugin.testModifier, bounce, null);
            ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[0], out arm);
            hit = arm;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[1], out next);
            Check(projectile.DieInAirCalls == 0 && projectile.m_healthHaverHitCount == 1
                && next.HitIndex == 1 && (next.Flags & ChallengeFriendlyFireWire.Survive) != 0,
                "surviveRigidbodyCollisions was not preserved");
        }

        private static void TestOwnerVisualEndedPierceAdvance()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.ResetFriendlyFireFixture(true, 1, 72);
            Projectile projectile = new Projectile
            {
                Owner = plugin.testLocal, ModifiedDamage = 8f,
                damageTypes = CoreDamageTypes.Fire
            };
            projectile.baseData.force = 2.75f;
            PierceProjModifier pierce = new PierceProjModifier { penetration = 2 };
            projectile.Attach(pierce);
            PlayerShot shot = new PlayerShot
            {
                frame = new NetworkProjectile { id = 23 },
                ownerLease = new PlayerShotOwnerLease { slot = 1 }
            };
            plugin.localPlayerShots[projectile] = shot;
            BounceProjModifier bounce = new BounceProjModifier();
            bounce.Attach(projectile);
            EtgMultiplayerPlugin.ChallengeFriendlyFireFirstBouncePostfix(
                plugin.testModifier, bounce, null);
            ChallengeFriendlyFireWire.Event arm;
            Check(ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[0], out arm)
                && (arm.Flags & ChallengeFriendlyFireWire.Survive) != 0,
                "initial survivable arm missing");
            ulong key = PlayerShotKey(1, 23);
            plugin.ChallengeFriendlyFireVisualEnded(key);
            plugin.localPlayerShots.Remove(projectile);

            ChallengeFriendlyFireWire.Event hit = arm;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            ChallengeFriendlyFireWire.Event next = new ChallengeFriendlyFireWire.Event();
            Check(plugin.sentPackets.Count == 3
                && ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[2], out next)
                && next.Kind == ChallengeFriendlyFireWire.Arm && next.HitIndex == 1
                && Math.Abs(next.Damage - 8f) < 0.0001f
                && Math.Abs(next.Source.Force - 2.75f) < 0.0001f
                && (next.Flags & ChallengeFriendlyFireWire.Survive) != 0,
                "visual-ended owner did not preserve force and emit scaled next arm");

            hit = next;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(plugin.sentPackets.Count == 4
                && ChallengeFriendlyFireWire.TryRead(plugin.sentPackets[3], out next)
                && next.Kind == ChallengeFriendlyFireWire.Arm && next.HitIndex == 2
                && Math.Abs(next.Damage - 4f) < 0.0001f
                && (next.Flags & ChallengeFriendlyFireWire.Survive) == 0,
                "second hit did not emit terminal next arm");

            hit = next;
            hit.Kind = ChallengeFriendlyFireWire.Hit;
            hit.VictimSlot = 2;
            plugin.HandleChallengeFriendlyFirePacket(
                ChallengeFriendlyFireWire.Build(0x4D475445, ProtocolRevision, hit));
            Check(plugin.sentPackets.Count == 4 && !plugin.challengeFriendlyFireArmed.ContainsKey(key),
                "terminal hit kept owner arbitration alive");
        }

        private Peer AddDeliveryPeer(int slot)
        {
            Peer peer = new Peer { assignedSlot = slot,
                handle = new PeerHandle { id = slot }, originBinding = (uint)(100 + slot) };
            peers.Add(peer.handle, peer);
            testGroup.Participants.Add(new ChallengeParticipant { Slot = slot });
            return peer;
        }

        private static ChallengeFriendlyFireWire.Event RetryArm(int room, uint id, int owner)
        {
            return new ChallengeFriendlyFireWire.Event {
                OwnerSlot = (byte)owner, Kind = ChallengeFriendlyFireWire.Arm, Room = room,
                Generation = 7, ShotId = id, Damage = 3f,
                Source = new ChallengeFriendlyFireWire.ShotData { Kind = 1 }
            };
        }

        private static void TestLostClaimRetry()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.ResetFriendlyFireFixture(true, 1, 100);
            ChallengeFriendlyFireWire.Event arm = RetryArm(100, 501, 2);
            client.HandleChallengeFriendlyFirePacket(ChallengeFriendlyFireWire.Build(Magic, ProtocolRevision, arm));
            client.AddGhost(2, 501, Vector2.zero, 1f);
            client.rejectNextSend = true;
            client.TickChallengeFriendlyFire(0.016f);
            Check(client.sentPackets.Count == 0, "transport rejection did not drop the first claim");
            Time.unscaledTime = 0.36f;
            client.TickChallengeFriendlyFire(0.016f);
            Check(client.sentPackets.Count == 1, "rejected claim was not retried");
            byte[] droppedClaim = client.sentPackets[0];
            Time.unscaledTime = 0.72f;
            client.TickChallengeFriendlyFire(0.016f);
            Check(client.sentPackets.Count == 2 && BitConverter.ToUInt32(droppedClaim, 27)
                == BitConverter.ToUInt32(client.sentPackets[1], 27), "lost claim changed the hit identity or stopped retrying");
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.ResetFriendlyFireFixture(false, 0, 100);
            Peer victim = host.AddDeliveryPeer(1);
            Peer owner = host.AddDeliveryPeer(2);
            host.HandleClientChallengeFriendlyFirePacket(ChallengeFriendlyFireWire.Build(Magic, ProtocolRevision, arm), owner);
            host.broadcastPackets.Clear();
            host.HandleClientChallengeFriendlyFirePacket(client.sentPackets[1], victim);
            Check(host.broadcastPackets.Count == 1 && host.broadcastPackets[0][6] == 4,
                "retried real claim did not produce a host hit");
            GameManager.Instance.PrimaryPlayer = client.testLocal;
            client.HandleChallengeFriendlyFirePacket(host.broadcastPackets[0]);
            int sent = client.sentPackets.Count;
            Time.unscaledTime = 1.1f;
            client.TickChallengeFriendlyFire(0.016f);
            Check(client.sentPackets.Count == sent && client.testLocal.healthHaver.AppliedDamage > 0f,
                "completed claim still retried or victim did not apply the hit");
        }

        private static void TestLostBlankRetry()
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.ResetFriendlyFireFixture(true, 1, 101);
            ChallengeFriendlyFireWire.Event arm = RetryArm(101, 502, 2);
            client.HandleChallengeFriendlyFirePacket(ChallengeFriendlyFireWire.Build(Magic, ProtocolRevision, arm));
            client.AddGhost(2, 502, Vector2.zero, 1f);
            ChallengeFriendlyFireBlankPrefix(Vector2.zero, 2f, true);
            ChallengeFriendlyFireBlankPostfix(Vector2.zero, 2f, true);
            Check(client.sentPackets.Count == 1 && client.sentPackets[0][6] == 3, "blank request not produced");
            Time.unscaledTime = 0.36f;
            client.TickChallengeFriendlyFire(0.016f);
            Check(client.sentPackets.Exists(packet => packet[6] == 3 && BitConverter.ToUInt32(packet, 16) == 502)
                && client.sentPackets.FindAll(packet => packet[6] == 3).Count == 2,
                "lost blank request did not retry");
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.ResetFriendlyFireFixture(false, 0, 101);
            Peer victim = host.AddDeliveryPeer(1);
            Peer owner = host.AddDeliveryPeer(2);
            host.HandleClientChallengeFriendlyFirePacket(ChallengeFriendlyFireWire.Build(Magic, ProtocolRevision, arm), owner);
            host.broadcastPackets.Clear();
            host.HandleClientChallengeFriendlyFirePacket(client.sentPackets.FindLast(packet => packet[6] == 3), victim);
            Check(host.broadcastPackets.Count == 1 && host.broadcastPackets[0][6] == 5, "retried blank did not stop host shot");
            GameManager.Instance.PrimaryPlayer = client.testLocal;
            client.HandleChallengeFriendlyFirePacket(host.broadcastPackets[0]);
            int sent = client.sentPackets.Count;
            Time.unscaledTime = 0.72f;
            client.TickChallengeFriendlyFire(0.016f);
            Check(client.sentPackets.Count == sent, "stopped blank request remained pending");
        }

        private static void TestLostHitAndAck()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.ResetFriendlyFireFixture(false, 0, 102);
            Peer victim = host.AddDeliveryPeer(1);
            ChallengeFriendlyFireWire.Event arm = RetryArm(102, 503, 0);
            arm.Source.Effects = ChallengeFriendlyFireWire.DirectFire;
            arm.Source.FireChance = 0.7f;
            ChallengeFriendlyFireArmedShot armed = host.ChallengeFriendlyFireRemember(arm);
            host.ChallengeFriendlyFireAcceptResult(armed, ChallengeFriendlyFireWire.Hit, 1);
            int randomReads = UnityEngine.Random.Reads;
            Check(host.broadcastPackets.Count == 1, "first result was not attempted");
            Time.unscaledTime = 0.36f;
            host.TickChallengeFriendlyFire(0.016f);
            Check(host.sentPackets.Count == 1 && UnityEngine.Random.Reads == randomReads,
                "lost terminal hit was not resent unchanged or random effect was rolled twice");
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.ResetFriendlyFireFixture(true, 1, 102);
            client.HandleChallengeFriendlyFirePacket(host.sentPackets[0]);
            float damage = client.testLocal.healthHaver.AppliedDamage;
            Check(damage > 0f && client.receiptPackets.Count == 1 && client.receiptPackets[0][6] == 6,
                "delivered terminal hit did not apply and send a receipt");
            GameManager.Instance.PrimaryPlayer = host.testLocal;
            Time.unscaledTime = 0.72f;
            host.TickChallengeFriendlyFire(0.016f);
            Check(host.sentPackets.Count == 2, "lost hit receipt suppressed result replay");
            GameManager.Instance.PrimaryPlayer = client.testLocal;
            client.HandleChallengeFriendlyFirePacket(host.sentPackets[1]);
            Check(client.testLocal.healthHaver.AppliedDamage == damage && client.receiptPackets.Count == 2,
                "duplicate terminal hit damaged twice or failed to repeat its receipt");
            host.HandleClientChallengeFriendlyFirePacket(client.receiptPackets[1], victim);
            GameManager.Instance.PrimaryPlayer = host.testLocal;
            Time.unscaledTime = 1.1f;
            host.TickChallengeFriendlyFire(0.016f);
            Check(host.sentPackets.Count == 2, "acknowledged hit still resent");
        }

        private static void TestLostStopDelivery()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.ResetFriendlyFireFixture(false, 0, 103);
            Peer owner = host.AddDeliveryPeer(1);
            ChallengeFriendlyFireWire.Event arm = RetryArm(103, 504, 1);
            host.ChallengeFriendlyFireAcceptResult(host.ChallengeFriendlyFireRemember(arm), ChallengeFriendlyFireWire.Stop, 0);
            Time.unscaledTime = 0.36f;
            host.TickChallengeFriendlyFire(0.016f);
            Check(host.sentPackets.Count == 1 && host.sentPackets[0][6] == 5, "lost stop was not replayed");
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.ResetFriendlyFireFixture(true, 1, 103);
            Projectile projectile = new Projectile { Owner = client.testLocal };
            client.localPlayerShots.Add(projectile, new PlayerShot {
                frame = new NetworkProjectile { id = 504 }, ownerLease = new PlayerShotOwnerLease { slot = 1 }
            });
            client.ChallengeFriendlyFireRemember(arm);
            client.HandleChallengeFriendlyFirePacket(host.sentPackets[0]);
            client.HandleChallengeFriendlyFirePacket(host.sentPackets[0]);
            Check(projectile.DieInAirCalls == 1 && client.receiptPackets.Count == 2
                && client.receiptPackets[1][6] == 7, "replayed stop did not stop owner once and acknowledge duplicates");
            host.HandleClientChallengeFriendlyFirePacket(client.receiptPackets[1], owner);
            GameManager.Instance.PrimaryPlayer = host.testLocal;
            Time.unscaledTime = 0.72f;
            host.TickChallengeFriendlyFire(0.016f);
            Check(host.sentPackets.Count == 1, "stop continued after receipt");
        }

        private static void TestFourSeatResultReceipts()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.ResetFriendlyFireFixture(false, 0, 104);
            Peer first = host.AddDeliveryPeer(1);
            Peer second = host.AddDeliveryPeer(2);
            Peer third = host.AddDeliveryPeer(3);
            ChallengeFriendlyFireWire.Event arm = RetryArm(104, 505, 0);
            host.ChallengeFriendlyFireAcceptResult(host.ChallengeFriendlyFireRemember(arm), ChallengeFriendlyFireWire.Hit, 1);
            byte[] hit = host.broadcastPackets[0];
            ChallengeFriendlyFireWire.Event ack;
            ChallengeFriendlyFireWire.TryRead(hit, out ack);
            ack.Kind = 6;
            ack.Damage = 0f;
            byte[] receipt = ChallengeFriendlyFireWire.Build(Magic, ProtocolRevision, ack);
            host.HandleClientChallengeFriendlyFirePacket(receipt, first);
            host.HandleClientChallengeFriendlyFirePacket(receipt, second);
            Time.unscaledTime = 0.36f;
            host.TickChallengeFriendlyFire(0.016f);
            Check(host.sentPackets.Count == 1 && host.sentTargets[0].id == 3,
                "one or two receipts incorrectly retired delivery to the third client");
            host.HandleClientChallengeFriendlyFirePacket(receipt, third);
            Time.unscaledTime = 0.72f;
            host.TickChallengeFriendlyFire(0.016f);
            Check(host.sentPackets.Count == 1, "all three receipts did not retire result delivery");
            host.ClearChallengeFriendlyFire();
            Time.unscaledTime = 1.1f;
            host.TickChallengeFriendlyFire(0.016f);
            Check(host.sentPackets.Count == 1, "clear resurrected a result delivery");
        }

        private static void TestResultDeliveryOrder()
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.ResetFriendlyFireFixture(false, 0, 105);
            Peer victim = host.AddDeliveryPeer(1);
            ChallengeFriendlyFireWire.Event arm = RetryArm(105, 506, 0);
            arm.Flags = ChallengeFriendlyFireWire.Survive;
            ChallengeFriendlyFireArmedShot armed = host.ChallengeFriendlyFireRemember(arm);
            host.ChallengeFriendlyFireAcceptResult(armed, ChallengeFriendlyFireWire.Hit, 1);
            byte[] first = host.broadcastPackets.Find(packet => packet[6] == 4);
            armed.HitIndex = 1;
            host.ChallengeFriendlyFireAcceptResult(armed, ChallengeFriendlyFireWire.Stop, 0);
            Check(host.broadcastPackets.FindAll(packet => packet[6] == 5).Count == 0,
                "terminal result overtook an unacknowledged earlier hit");
            Time.unscaledTime = 0.36f;
            host.TickChallengeFriendlyFire(0.016f);
            Check(host.sentPackets.Count == 1 && host.sentPackets[0][6] == 4,
                "later stop was retried ahead of missing earlier hit");
            ChallengeFriendlyFireWire.Event ack;
            ChallengeFriendlyFireWire.TryRead(first, out ack);
            ack.Kind = 6;
            ack.Damage = 0f;
            host.HandleClientChallengeFriendlyFirePacket(ChallengeFriendlyFireWire.Build(Magic, ProtocolRevision, ack), victim);
            Time.unscaledTime = 0.72f;
            host.TickChallengeFriendlyFire(0.016f);
            Check(host.sentPackets.Count == 2 && host.sentPackets[1][6] == 5,
                "receipt for the earlier hit did not release queued stop");
        }

        private static void TestInstall()
        {
            Harmony harmony = new Harmony();
            EtgMultiplayerPlugin.InstallRoomChallengeFriendlyFireHooks(harmony);
            Check(harmony.Records.Count == 2, "friendly-fire hook count changed");
            Check(harmony.Records[0].Original.Name == "OnFirstBounce"
                && harmony.Records[0].Postfix.Method.Name == "ChallengeFriendlyFireFirstBouncePostfix",
                "first-bounce hook target changed");
            Check(harmony.Records[1].Original.Name == "DestroyBulletsInRange"
                && harmony.Records[1].Prefix.Method.Name == "ChallengeFriendlyFireBlankPrefix"
                && harmony.Records[1].Postfix.Method.Name == "ChallengeFriendlyFireBlankPostfix",
                "blank hook target changed");
        }

        public static int Main()
        {
            List<TestResult> results = TestCases();
            bool pass = true;
            for (int index = 0; index < results.Count; index++)
                if (!results[index].passed) pass = false;
            Console.WriteLine("CHALLENGE_FRIENDLY_FIRE scenarios=" + scenarios
                + " checks=" + checks + " status=" + (pass ? "PASS" : "FAIL"));
            return pass ? 0 : 1;
        }
    }
}
