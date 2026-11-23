using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

public static class AccessTools
{
    public static FieldInfo Field(Type type, string name)
    { return type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
}

public struct Color
{
    public float r, g, b, a;
    public Color(float red, float green, float blue, float alpha)
    { r = red; g = green; b = blue; a = alpha; }
}

public struct Vector2
{
    public float x, y;
    public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    public static Vector2 operator +(Vector2 first, Vector2 second)
    { return new Vector2(first.x + second.x, first.y + second.y); }
    public static Vector2 operator -(Vector2 first, Vector2 second)
    { return new Vector2(first.x - second.x, first.y - second.y); }
    public static Vector2 operator *(Vector2 value, float scale)
    { return new Vector2(value.x * scale, value.y * scale); }
    public static Vector2 operator /(Vector2 value, float divisor)
    { return new Vector2(value.x / divisor, value.y / divisor); }
    public static Vector2 Min(Vector2 first, Vector2 second)
    { return new Vector2(Math.Min(first.x, second.x), Math.Min(first.y, second.y)); }
    public static Vector2 Max(Vector2 first, Vector2 second)
    { return new Vector2(Math.Max(first.x, second.x), Math.Max(first.y, second.y)); }
    public Vector3 ToVector3ZUp() { return new Vector3(x, y, y); }
    public Vector2 WithX(float value) { return new Vector2(value, y); }
    public static implicit operator Vector3(Vector2 value) { return value.ToVector3ZUp(); }
}

public struct Vector3
{
    public float x, y, z;
    public Vector3(float horizontal, float vertical, float depth)
    { x = horizontal; y = vertical; z = depth; }
    public static Vector3 zero { get { return new Vector3(); } }
    public Vector3 WithY(float value) { return new Vector3(x, value, z); }
    public Vector3 Quantize(float step)
    { return new Vector3((float)Math.Round(x / step) * step, (float)Math.Round(y / step) * step, (float)Math.Round(z / step) * step); }
    public static Vector3 operator +(Vector3 first, Vector3 second)
    { return new Vector3(first.x + second.x, first.y + second.y, first.z + second.z); }
}

public static class Mathf
{
    public static int RoundToInt(float value) { return (int)Math.Round(value); }
    public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    public static float Min(float value) { return value; }
    public static float Min(float first, float second) { return Math.Min(first, second); }
}

public class Transform
{
    public Transform parent;
    public Vector3 position;
}

public class Material
{
    public Color tint = new Color(0, 1, .05f, 1);
    public Color GetColor(string property) { return tint; }
}

public class Renderer
{
    public Material material = new Material();
    public bool enabled = true;
}

public struct Bounds
{
    public Vector3 min, max;
}

public class tk2dBaseSprite
{
    public GameObject gameObject;
    public Renderer renderer = new Renderer();
    public Vector2 WorldCenter, WorldTopCenter;
    public float HeightOffGround;
    public Bounds GetBounds() { return new Bounds(); }
    public void AttachRenderer(tk2dBaseSprite sprite) { }
}

public class GameObject
{
    public Transform transform = new Transform();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public T GetComponent<T>() where T : class { return sprite as T; }
}

namespace UnityEngine
{
    public static class Object
    {
        public static int instantiated;
        public static GameObject Instantiate(GameObject prefab)
        { instantiated++; return new GameObject(); }
        public static void Destroy(GameObject value) { }
    }
}

public sealed class tk2dSpriteAnimator { }
public sealed class BehaviorSpeculator
{
    private tk2dSpriteAnimator m_extantStunVFX;
    public void SetObservedVfx(tk2dSpriteAnimator value) { m_extantStunVFX = value; }
}
public static class ResourceCache
{
    public static object Acquire(string path)
    {
        if (path != "Global VFX/VFX_Stun") throw new InvalidOperationException(path);
        return new GameObject();
    }
}
public static class SpawnManager
{
    public static int despawns;
    public static void Despawn(GameObject value) { despawns++; }
}

public enum ColliderType { Ground }
public class PixelCollider
{
    public enum PixelColliderGeneration { Manual, Automatic }
    public PixelColliderGeneration ColliderGenerationMode = PixelColliderGeneration.Manual;
    public Vector2 UnitBottomLeft = new Vector2(-1, -1);
    public Vector2 UnitTopRight = new Vector2(1, 1);
    public Vector2 UnitDimensions = new Vector2(2, 2);
    public Vector2 UnitTopCenter { get { return new Vector2((UnitBottomLeft.x + UnitTopRight.x) / 2f, UnitTopRight.y); } }
}

public class SpeculativeRigidbody
{
    public PixelCollider HitboxPixelCollider = new PixelCollider();
    public PixelCollider ground;
    public PixelCollider GetPixelCollider(ColliderType type) { return ground; }
}

public class GameActor
{
    protected readonly List<GameActorEffect> m_activeEffects = new List<GameActorEffect>();
    protected readonly List<RuntimeGameActorEffectData> m_activeEffectData = new List<RuntimeGameActorEffectData>();
    public bool IsGone;
    public Color CurrentOverrideColor = new Color(0, 1, .05f, 1);
    public readonly List<string> m_overrideColorSources = new List<string>();
    public readonly Dictionary<string, GameActorEffect> effects = new Dictionary<string, GameActorEffect>();
    public bool HasSourcedOverrideColor(string source) { return m_overrideColorSources.Contains(source); }
    public GameActorEffect GetEffect(string identifier)
    {
        GameActorEffect effect;
        return effects.TryGetValue(identifier, out effect) ? effect : null;
    }
}

public class AIActor : GameActor
{
    public HealthHaver healthHaver = new HealthHaver();
    public Transform transform = new Transform();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator();
    public Vector2 CenterPosition { get { return sprite.WorldCenter; } }
    public GameObject PlayEffectOnActor(GameObject prefab, Vector3 offset, bool attached, bool alreadyMiddleCenter)
    {
        GameObject effect = UnityEngine.Object.Instantiate(prefab);
        if (attached) effect.transform.parent = transform;
        return effect;
    }
}

public class GameActorEffect
{
    public string effectIdentifier;
    public GameObject OverheadVFX;
    public bool PlaysVFXOnActor;
}
public sealed class HealthHaver { public bool IsBoss; }
public sealed class RuntimeGameActorEffectData { public tk2dBaseSprite instanceOverheadVFX; }
public sealed class AIActorDebuffEffect : GameActorEffect { }
public sealed class CompanionItem { public string CompanionGuid; }

public class GameActorFireEffect : GameActorEffect
{
    public int flameNumPerSquareUnit;
    public bool IsGreenFire;
}

public class GoopDefinition
{
    public GameActorEffect fireEffect, HealthModifierEffect, SpeedModifierEffect;
    public GameActorEffect CharmModifierEffect, CheeseModifierEffect;
}

public class Projectile { public GameActorFireEffect fireEffect; }
public class ProjectileModule { public List<Projectile> projectiles = new List<Projectile>(); }
public class Gun { public ProjectileModule DefaultModule = new ProjectileModule(); }
public static class PickupObjectDatabase
{
    public static Gun greenGun;
    public static object GetById(int identifier)
    {
        if (identifier != 722) throw new InvalidOperationException("Unexpected resource ID " + identifier);
        return greenGun;
    }
}

public class GameOptions
{
    public enum GenericHighMedLowOption { LOW, HIGH }
    public GenericHighMedLowOption ShaderQuality = GenericHighMedLowOption.HIGH;
}
public static class GameManager { public static GameOptions Options = new GameOptions(); }
public static class EnemyDeathProfiles
{
    public const byte StatusFrozen = 1, StatusBurning = 2, StatusPoisoned = 4;
}

public static class GlobalSparksDoer
{
    public enum SparksType { EMBERS_SWIRLING, STRAIGHT_UP_FIRE, STRAIGHT_UP_GREEN_FIRE }
    public class Burst
    {
        public int count;
        public SparksType type;
        public Vector2 min, max;
    }
    public static readonly List<Burst> bursts = new List<Burst>();
    public static void DoRandomParticleBurst(int count, Vector2 min, Vector2 max, Vector3 direction,
        float angle, float duration, object first, object second, object third, SparksType type)
    { bursts.Add(new Burst { count = count, min = min, max = max, type = type }); }
    public static int Count(SparksType type)
    {
        int count = 0;
        foreach (Burst burst in bursts) if (burst.type == type) count += burst.count;
        return count;
    }
}

public partial class EtgMultiplayerPlugin
{
    private static AIActorDebuffEffect ResolveWolfDebuff(Guid guid)
    { throw new InvalidOperationException("Wolf resource is outside the green fire fixture"); }
    private class EnemyState { public AIActor actor; }
    private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    private readonly Dictionary<int, EnemyStatusVfx> enemyStatusVfxByEntity = new Dictionary<int, EnemyStatusVfx>();
    private readonly Dictionary<string, GameActorEffect> enemyStatusEffectCache = new Dictionary<string, GameActorEffect>();
    private readonly List<GoopDefinition> goopDefinitions = new List<GoopDefinition>();
    private long enemyStatusVfxSpawned, enemyStatusVfxRemoved, enemyStatusVfxMissing, enemyStatusBurningBursts;
    private int enemyStatusLogged;
    private void LogBoth(string message) { }
    private static int checks, failures;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
    }
    private static EtgMultiplayerPlugin Setup(GameActorFireEffect red)
    {
        GlobalSparksDoer.bursts.Clear();
        GameManager.Options.ShaderQuality = GameOptions.GenericHighMedLowOption.HIGH;
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        plugin.enemyStates[1] = new EnemyState { actor = new AIActor() };
        if (red != null) plugin.goopDefinitions.Add(new GoopDefinition { fireEffect = red });
        return plugin;
    }
    private static int Flames(bool green)
    {
        return GlobalSparksDoer.Count(green ? GlobalSparksDoer.SparksType.STRAIGHT_UP_GREEN_FIRE
            : GlobalSparksDoer.SparksType.STRAIGHT_UP_FIRE);
    }
    public static int Main()
    {
        GameActorFireEffect green = new GameActorFireEffect {
            effectIdentifier = "green_fire", IsGreenFire = true, flameNumPerSquareUnit = 10 };
        GameActorFireEffect red = new GameActorFireEffect {
            effectIdentifier = "fire", flameNumPerSquareUnit = 4 };
        PickupObjectDatabase.greenGun = new Gun();
        PickupObjectDatabase.greenGun.DefaultModule.projectiles.Add(new Projectile { fireEffect = green });

        AIActor producer = new AIActor();
        producer.effects["green_fire"] = green;
        producer.m_overrideColorSources.Add("green_fire");
        byte flags; Color tint;
        ReadEnemyStatus(producer, out flags, out tint);
        Check(flags == 0x50, "pure green retains other tint and adds active green bit");
        producer.behaviorSpeculator.SetObservedVfx(new tk2dSpriteAnimator());
        ReadEnemyStatus(producer, out flags, out tint);
        Check(flags == 0x70, "green fire and stun preserve separate bits and other tint");
        producer.behaviorSpeculator.SetObservedVfx(null);
        Check(tint.g == 1 && tint.a == 1, "capture preserves steady source color");
        producer.m_overrideColorSources.Add("fire");
        ReadEnemyStatus(producer, out flags, out tint);
        Check(flags == 0x42, "red green coexistence preserves both active bits");
        producer.effects.Clear(); producer.m_overrideColorSources.Clear();
        producer.sprite.renderer.material.tint = new Color(1, 1, 1, 0);
        producer.CurrentOverrideColor = new Color(1, 1, 1, 0);
        ReadEnemyStatus(producer, out flags, out tint);
        Check(flags == 0, "natural source removal clears active green bit");
        producer.effects["green_fire"] = green;
        ReadEnemyStatus(producer, out flags, out tint);
        Check(flags == 0x40, "active green capture does not depend on visible tint");
        producer.effects.Clear();
        string[] ordinarySources = { "freeze", "fire", "poison", "charm" };
        for (int sourceIndex = 0; sourceIndex < ordinarySources.Length; sourceIndex++)
        {
            producer.m_overrideColorSources.Clear();
            producer.m_overrideColorSources.Add(ordinarySources[sourceIndex]);
            ReadEnemyStatus(producer, out flags, out tint);
            Check(flags == (1 << sourceIndex), "existing source bit preserved: " + ordinarySources[sourceIndex]);
        }
        producer.m_overrideColorSources.Clear();
        producer.m_overrideColorSources.Add("base");
        producer.sprite.renderer.material.tint = new Color(1, 1, 1, 1);
        ReadEnemyStatus(producer, out flags, out tint);
        Check(flags == 0, "material hit flash with only base source is not active fire or other tint");
        producer.m_overrideColorSources.Add("cheese");
        producer.CurrentOverrideColor = new Color(1, 1, 1, 1);
        ReadEnemyStatus(producer, out flags, out tint);
        Check(flags == 0x10, "existing other tint source is not green fire");

        EtgMultiplayerPlugin plugin = Setup(null);
        Check(Object.ReferenceEquals(plugin.StatusEffectFor("green_fire"), green),
            "green parameters resolve stock 722 without goop or overhead vfx");
        plugin.SyncEnemyStatusVfx(1, plugin.enemyStates[1].actor, 0x50);
        Check(plugin.enemyStatusVfxByEntity[1].stunVfx == null, "green-only state does not create a stun ring");
        plugin.SyncEnemyStatusVfx(1, plugin.enemyStates[1].actor, 0x70);
        GameObject ring = plugin.enemyStatusVfxByEntity[1].stunVfx;
        Check(ring != null && plugin.enemyStatusVfxByEntity[1].greenFire,
            "green and stun coexist without replacing either presentation");
        int despawns = SpawnManager.despawns;
        plugin.SyncEnemyStatusVfx(1, plugin.enemyStates[1].actor, 0x50);
        Check(plugin.enemyStatusVfxByEntity[1].stunVfx == null && SpawnManager.despawns == despawns + 1
            && plugin.enemyStatusVfxByEntity[1].greenFire, "stun end leaves green fire active");
        plugin.TickBurningSparks(.11f);
        Check(Flames(true) == 2 && Flames(false) == 0, "pure green emits native rate green flames only");
        Check(GlobalSparksDoer.Count(GlobalSparksDoer.SparksType.EMBERS_SWIRLING) == 3,
            "pure green emits high quality native embers");
        int beforeStop = GlobalSparksDoer.bursts.Count;
        plugin.SyncEnemyStatusVfx(1, plugin.enemyStates[1].actor, 0);
        plugin.TickBurningSparks(.5f);
        Check(GlobalSparksDoer.bursts.Count == beforeStop, "green stop prevents future particle bursts");
        plugin.SyncEnemyStatusVfx(1, plugin.enemyStates[1].actor, 0x60);
        ring = plugin.enemyStatusVfxByEntity[1].stunVfx;
        plugin.SyncEnemyStatusVfx(1, plugin.enemyStates[1].actor, 0x20);
        plugin.TickBurningSparks(.5f);
        Check(ring != null && Object.ReferenceEquals(plugin.enemyStatusVfxByEntity[1].stunVfx, ring)
            && !plugin.enemyStatusVfxByEntity[1].greenFire && GlobalSparksDoer.bursts.Count == beforeStop,
            "green end preserves the stun ring without further fire bursts");

        plugin = Setup(red);
        plugin.goopDefinitions.Insert(0, new GoopDefinition { fireEffect = green });
        Check(Object.ReferenceEquals(plugin.StatusEffectFor("fire"), red), "red resolver excludes green goop candidate");
        plugin.SyncEnemyStatusVfx(1, plugin.enemyStates[1].actor, 0x42);
        plugin.TickBurningSparks(.07f);
        Check(Flames(true) == 1 && Flames(false) == 0, "coexisting effects keep separate flame remainders");
        plugin.SyncEnemyStatusVfx(1, plugin.enemyStates[1].actor, 0x42);
        plugin.TickBurningSparks(.07f);
        Check(Flames(true) == 2 && Flames(false) == 1, "repeated state does not restart either flame remainder");
        Check(GlobalSparksDoer.Count(GlobalSparksDoer.SparksType.EMBERS_SWIRLING) == 8,
            "two active native effects each emit embers");
        beforeStop = Flames(false);
        plugin.SyncEnemyStatusVfx(1, plugin.enemyStates[1].actor, 0x50);
        plugin.TickBurningSparks(.2f);
        Check(Flames(false) == beforeStop && Flames(true) > 2,
            "red stop leaves only green even if old fire identifier remains");
        beforeStop = GlobalSparksDoer.bursts.Count;
        plugin.DropEnemyStatusVfx(1);
        plugin.TickBurningSparks(.2f);
        Check(GlobalSparksDoer.bursts.Count == beforeStop, "entity retirement clears both fire presentations");

        plugin = Setup(red);
        plugin.SyncEnemyStatusVfx(1, plugin.enemyStates[1].actor, 0x50);
        plugin.TickBurningSparks(.02f);
        plugin.SyncEnemyStatusVfx(1, plugin.enemyStates[1].actor, 0x42);
        plugin.TickBurningSparks(.02f);
        Check(GlobalSparksDoer.Count(GlobalSparksDoer.SparksType.EMBERS_SWIRLING) == 1,
            "staggered fire activation advances only the green ember remainder past a whole particle");
        plugin.SyncEnemyStatusVfx(1, plugin.enemyStates[1].actor, 0x50);
        plugin.TickBurningSparks(.01f);
        Check(GlobalSparksDoer.Count(GlobalSparksDoer.SparksType.EMBERS_SWIRLING) == 1,
            "red ember remainder does not leak into the surviving green effect");

        plugin = Setup(null);
        GameManager.Options.ShaderQuality = GameOptions.GenericHighMedLowOption.LOW;
        plugin.SyncEnemyStatusVfx(1, plugin.enemyStates[1].actor, 0x50);
        plugin.TickBurningSparks(.11f);
        Check(Flames(true) == 2 && GlobalSparksDoer.Count(GlobalSparksDoer.SparksType.EMBERS_SWIRLING) == 0,
            "low quality retains green flames and suppresses only native embers");

        plugin = Setup(null);
        plugin.enemyStates[1].actor.specRigidbody.ground = new PixelCollider {
            UnitBottomLeft = new Vector2(-2, -.25f), UnitTopRight = new Vector2(2, .5f) };
        plugin.SyncEnemyStatusVfx(1, plugin.enemyStates[1].actor, 0x50);
        plugin.TickBurningSparks(.11f);
        GlobalSparksDoer.Burst flame = GlobalSparksDoer.bursts.Find(delegate(GlobalSparksDoer.Burst burst) {
            return burst.type == GlobalSparksDoer.SparksType.STRAIGHT_UP_GREEN_FIRE; });
        Check(flame != null && Math.Abs(flame.min.x + 1.85f) < .0001f
            && Math.Abs(flame.max.x - 1.85f) < .0001f
            && Math.Abs(flame.min.y + .85f) < .0001f && Math.Abs(flame.max.y - .75f) < .0001f,
            "green flame rectangle includes native manual ground collider and hitbox-based edge trim");
        plugin.enemyStates[1].actor.specRigidbody.ground.ColliderGenerationMode = PixelCollider.PixelColliderGeneration.Automatic;
        GlobalSparksDoer.bursts.Clear();
        plugin.TickBurningSparks(.11f);
        flame = GlobalSparksDoer.bursts.Find(delegate(GlobalSparksDoer.Burst burst) {
            return burst.type == GlobalSparksDoer.SparksType.STRAIGHT_UP_GREEN_FIRE; });
        Check(flame != null && Math.Abs(flame.min.x + .85f) < .0001f
            && Math.Abs(flame.max.x - .85f) < .0001f
            && Math.Abs(flame.min.y + .85f) < .0001f && Math.Abs(flame.max.y - .75f) < .0001f,
            "automatic ground collider does not extend the native flame rectangle");

        plugin = Setup(red);
        GameActorEffect poison = new GameActorEffect { effectIdentifier = "poison", OverheadVFX = new GameObject() };
        plugin.goopDefinitions.Add(new GoopDefinition { HealthModifierEffect = poison });
        int previousVfx = UnityEngine.Object.instantiated;
        plugin.SyncEnemyStatusVfx(1, plugin.enemyStates[1].actor, EnemyDeathProfiles.StatusPoisoned);
        plugin.TickBurningSparks(.2f);
        Check(UnityEngine.Object.instantiated == previousVfx + 1 && GlobalSparksDoer.bursts.Count == 0,
            "existing poison overhead path remains separate from fire particles");
        Console.WriteLine("GREEN_FIRE_STATIC_CLR checks=" + checks + " failures=" + failures + " native=false");
        return failures == 0 ? 0 : 1;
    }
}
