using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static readonly List<GameObject> spawnedObjects = new List<GameObject>();
        private static int nextId;
        private readonly int id = ++nextId;
        public int GetInstanceID() { return id; }
        public static void Destroy(Object value) { if (!ReferenceEquals(value, null)) value.Destroyed = true; }
        public static GameObject Instantiate(GameObject prefab)
        {
            GameObject clone = new GameObject(prefab.name); spawnedObjects.Add(clone); return clone;
        }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.Destroyed
                || left is Component && ((Component)left).gameObject == null;
            bool rightNull = ReferenceEquals(right, null) || right.Destroyed
                || right is Component && ((Component)right).gameObject == null;
            return leftNull && rightNull || !leftNull && !rightNull && ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return id; }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public bool enabled = true;
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class MonoBehaviour : Component { }
    public sealed class GameObject : Object
    {
        public readonly string name;
        public readonly Transform transform;
        private readonly Dictionary<Type, object> components = new Dictionary<Type, object>();
        public bool activeSelf = true;
        public GameObject(string name) { this.name = name; transform = new Transform(); }
        public T AddComponent<T>() where T : Component, new()
        {
            T value = new T { gameObject = this };
            components.Add(typeof(T), value);
            return value;
        }
        public T GetComponent<T>() where T : class
        {
            object value;
            if (!components.TryGetValue(typeof(T), out value))
            {
                if (typeof(T) == typeof(tk2dBaseSprite)) value = new tk2dBaseSprite(this);
                else if (typeof(T) == typeof(tk2dSpriteAnimator)) value = new tk2dSpriteAnimator(this);
                else return null;
                components[typeof(T)] = value;
            }
            return value as T;
        }
    }
    public sealed class Transform
    {
        public Vector3 position;
        public Transform parent;
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
        public static Color white { get { return new Color(1, 1, 1, 1); } }
        public static Color Lerp(Color first, Color second, float amount)
        {
            amount = Math.Max(0, Math.Min(1, amount));
            return new Color(first.r + (second.r - first.r) * amount, first.g + (second.g - first.g) * amount,
                first.b + (second.b - first.b) * amount, first.a + (second.a - first.a) * amount);
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator *(Vector2 value, float factor) { return new Vector2(value.x * factor, value.y * factor); }
        public static Vector2 operator /(Vector2 value, float divisor) { return new Vector2(value.x / divisor, value.y / divisor); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public static Vector2 Min(Vector2 left, Vector2 right) { return new Vector2(Math.Min(left.x, right.x), Math.Min(left.y, right.y)); }
        public static Vector2 Max(Vector2 left, Vector2 right) { return new Vector2(Math.Max(left.x, right.x), Math.Max(left.y, right.y)); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
    }
    public struct Bounds { public Vector3 min, max; }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static float Min(params float[] values) { float minimum = values[0]; foreach (float value in values) minimum = Math.Min(minimum, value); return minimum; }
    }
    public sealed class Material : Object
    {
        private Color tint = new Color(1, 1, 1, 0);
        private readonly HashSet<string> keywords = new HashSet<string>();
        public Material() { }
        public Material(Material source) { tint = source.tint; keywords.UnionWith(source.keywords); }
        public bool IsKeywordEnabled(string name) { return keywords.Contains(name); }
        public void EnableKeyword(string name) { keywords.Add(name); }
        public void DisableKeyword(string name) { keywords.Remove(name); }
        public bool HasProperty(string name) { return name == "_OverrideColor"; }
        public Color GetColor(string name) { return tint; }
        public void SetColor(string name, Color value) { tint = value; }
    }
    public sealed class Renderer : Component
    {
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        public Material sharedMaterial = new Material();
        public Material material { get { return sharedMaterial; } }
        public void GetPropertyBlock(MaterialPropertyBlock into) { into.CopyFrom(block); }
        public void SetPropertyBlock(MaterialPropertyBlock source) { block.CopyFrom(source); }
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); }
        public static MethodInfo Method(Type type, string name, Type[] arguments = null)
        {
            BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            return arguments == null ? type.GetMethod(name, flags) : type.GetMethod(name, flags, null, arguments, null);
        }
        public static MethodInfo PropertyGetter(Type type, string name) { return type.GetProperty(name).GetGetMethod(); }
    }
    public sealed class HarmonyMethod
    {
        public readonly MethodInfo method;
        public HarmonyMethod(Type type, string name) { method = AccessTools.Method(type, name); }
        public HarmonyMethod(MethodInfo method) { this.method = method; }
    }
    public sealed class Harmony
    {
        public readonly Dictionary<MethodBase, HarmonyMethod> prefixes = new Dictionary<MethodBase, HarmonyMethod>();
        public void Patch(MethodBase original, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
        {
            if (prefix != null) prefixes[original] = prefix;
        }
        public bool InvokeStunPrefix(BehaviorSpeculator actor)
        {
            HarmonyMethod prefix;
            MethodInfo original = AccessTools.Method(typeof(BehaviorSpeculator), "Stun", new[] { typeof(float), typeof(bool) });
            return !prefixes.TryGetValue(original, out prefix) || (bool)prefix.method.Invoke(null, new object[] { actor });
        }
    }
}

public static class BraveExtensions
{
    public static Vector2 XY(this Vector3 value) { return new Vector2(value.x, value.y); }
    public static Vector3 Quantize(this Vector3 value, float step)
    { return new Vector3((float)Math.Round(value.x / step) * step, (float)Math.Round(value.y / step) * step, (float)Math.Round(value.z / step) * step); }
    public static Vector2 Quantize(this Vector2 value, float step)
    { return new Vector2((float)Math.Round(value.x / step) * step, (float)Math.Round(value.y / step) * step); }
    public static Vector3 ToVector3ZUp(this Vector2 value, float depth = 0) { return new Vector3(value.x, value.y, depth); }
    public static Vector2 WithX(this Vector2 value, float horizontal) { return new Vector2(horizontal, value.y); }
    public static Vector3 WithY(this Vector3 value, float vertical) { return new Vector3(value.x, vertical, value.z); }
}
public class tk2dBaseSprite : Component
{
    public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_SIMPLE }
    public readonly Renderer renderer;
    public tk2dSpriteDefinition CurrentSprite;
    public SpriteMaterialOverrideMode OverrideMaterialMode;
    public bool usesOverrideMaterial;
    public float HeightOffGround;
    public int attachedRenderers;
    public Vector2 centerOffset = new Vector2(0, 0.5f), topOffset = new Vector2(0, 1);
    public tk2dBaseSprite(GameObject owner) { gameObject = owner; renderer = new Renderer { gameObject = owner }; }
    protected void UpdateMaterial() { }
    public Vector2 WorldCenter { get { return new Vector2(transform.position.x, transform.position.y) + centerOffset; } }
    public Vector2 WorldTopCenter { get { return new Vector2(transform.position.x, transform.position.y) + topOffset; } }
    public Bounds GetBounds() { return new Bounds { min = new Vector3(0, 0, 0), max = new Vector3(1, 1, 0) }; }
    public void AttachRenderer(tk2dBaseSprite sprite) { attachedRenderers++; }
    public void UpdateZDepth() { }
}
public sealed class tk2dSpriteDefinition { public Material materialInst; }
public sealed class tk2dSprite : tk2dBaseSprite { public tk2dSprite(GameObject owner) : base(owner) { } }
public static class SpriteOutlineManager
{
    public static tk2dSprite[] GetOutlineSprites(tk2dBaseSprite sprite) { return new tk2dSprite[0]; }
}
public static class BraveTime { public static float DeltaTime = 1f / 60f; }
public sealed class tk2dSpriteAnimator : Component { public tk2dSpriteAnimator(GameObject owner) { gameObject = owner; } }
public class GameActor : Component
{
    internal readonly List<GameActorEffect> m_activeEffects = new List<GameActorEffect>();
    internal List<RuntimeGameActorEffectData> m_activeEffectData = new List<RuntimeGameActorEffectData>();
    internal readonly List<string> m_overrideColorSources = new List<string>();
    private readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();
    public tk2dBaseSprite sprite;
    public HealthHaver healthHaver;
    public BehaviorSpeculator behaviorSpeculator;
    public bool IsGone, OverrideColorOverridden;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly List<GameObject> effects = new List<GameObject>();
    public GameActor()
    {
        gameObject = new GameObject("Actor"); sprite = new tk2dBaseSprite(gameObject); healthHaver = new HealthHaver(this);
    }
    public Vector2 CenterPosition { get { return sprite.WorldCenter; } }
    public Color CurrentOverrideColor { get { return sprite.renderer.material.GetColor("_OverrideColor"); } }
    public bool HasSourcedOverrideColor(string source) { return colors.ContainsKey(source); }
    public GameActorEffect GetEffect(string identifier) { return null; }
    public void RegisterOverrideColor(Color tint, string source)
    {
        colors[source] = tint;
        if (!m_overrideColorSources.Contains(source)) m_overrideColorSources.Add(source);
        sprite.renderer.material.SetColor("_OverrideColor", tint);
    }
    public void DeregisterOverrideColor(string source)
    {
        colors.Remove(source); m_overrideColorSources.Remove(source);
        Color tint = new Color(1, 1, 1, 0);
        foreach (Color value in colors.Values) tint = value;
        sprite.renderer.material.SetColor("_OverrideColor", tint);
    }
    public GameObject PlayEffectOnActor(GameObject prefab, Vector3 offset, bool attached = true, bool alreadyMiddleCenter = false, bool useHitbox = false)
    {
        GameObject effect = UnityEngine.Object.Instantiate(prefab);
        effect.transform.position = sprite.WorldCenter.ToVector3ZUp() + offset;
        if (attached) { effect.transform.parent = transform; effect.GetComponent<tk2dBaseSprite>().HeightOffGround = 0.2f; sprite.AttachRenderer(effect.GetComponent<tk2dBaseSprite>()); }
        effects.Add(effect); return effect;
    }
}
public sealed class AIActor : GameActor
{
    public string EnemyGuid;
    public bool IsMimicEnemy, CanTargetPlayers, IsFrozen;
    public AIActor() { behaviorSpeculator = new BehaviorSpeculator(this); }
    public float BaseLevelHealthModifier { get { return 1; } }
}
public sealed class BashelliskHeadController { }
public sealed class TankTreaderController { }
public sealed class HelicopterIntroDoer { }
public sealed class MetalGearRatController { }
public sealed class BeholsterController { }
public sealed class BossStatueController { }
public static class AkSoundEngine
{
    public static void PostEvent(string eventName, GameObject owner) { }
    public static void StopAll(GameObject owner) { }
}
public sealed class BehaviorSpeculator
{
    internal tk2dSpriteAnimator m_extantStunVFX;
    public readonly AIActor aiActor;
    public bool IsStunned, ImmuneToStun;
    public int nativeStunCalls, interrupts, clearPaths;
    public BehaviorSpeculator(AIActor actor) { aiActor = actor; }
    public void SetObservedVfx(tk2dSpriteAnimator effect) { m_extantStunVFX = effect; }
    public void Stun(float duration, bool createVFX = true)
    {
        nativeStunCalls++;
        if (aiActor == null || aiActor.healthHaver.IsBoss || !aiActor.healthHaver.IsVulnerable || ImmuneToStun) return;
        IsStunned = duration > 0;
        if (!IsStunned) return;
        interrupts++; clearPaths++;
        if (createVFX && m_extantStunVFX == null) m_extantStunVFX = new tk2dSpriteAnimator(new GameObject("VFX_Stun"));
    }
}
public sealed class HealthHaver
{
    public readonly GameActor gameActor;
    public SpeculativeRigidbody specRigidbody { get { return gameActor.specRigidbody; } }
    public readonly List<tk2dBaseSprite> bodySprites = new List<tk2dBaseSprite>();
    public readonly Dictionary<PixelCollider, tk2dBaseSprite> m_independentDamageFlashers = new Dictionary<PixelCollider, tk2dBaseSprite>();
    public bool IsDead, IsBoss, IsSubboss;
    public bool IsVulnerable = true;
    public int damageCalls;
    public HealthHaver(GameActor actor) { gameActor = actor; }
    public void Start() { }
    public void FlashOnHit(DamageCategory category, PixelCollider collider) { }
}
public enum DamageCategory { Normal }
public enum ColliderType { Ground }
public sealed class PixelCollider
{
    public enum PixelColliderGeneration { Manual, Automatic }
    public PixelColliderGeneration ColliderGenerationMode;
    public Vector2 UnitBottomLeft = new Vector2(0, 0), UnitTopRight = new Vector2(1, 1), UnitDimensions = new Vector2(1, 1);
    public Vector2 UnitBottomCenter { get { return new Vector2((UnitBottomLeft.x + UnitTopRight.x) / 2, UnitBottomLeft.y); } }
    public Vector2 UnitTopCenter { get { return new Vector2((UnitBottomLeft.x + UnitTopRight.x) / 2, UnitTopRight.y); } }
}
public sealed class SpeculativeRigidbody
{
    public PixelCollider HitboxPixelCollider = new PixelCollider();
    public readonly List<PixelCollider> PixelColliders = new List<PixelCollider>();
    public PixelCollider GetPixelCollider(ColliderType type) { return null; }
}
public sealed class Projectile { public GameActorFireEffect fireEffect; }
public sealed class ProjectileModule { public List<Projectile> projectiles = new List<Projectile>(); }
public sealed class Gun { public ProjectileModule DefaultModule = new ProjectileModule(); }
public static class PickupObjectDatabase
{
    public static object GetById(int id) { throw new InvalidOperationException("Green-fire resource is outside the stun fixture"); }
}
public class GameActorEffect { public string effectIdentifier; public GameObject OverheadVFX; public bool PlaysVFXOnActor; }
public sealed partial class RuntimeGameActorEffectData { public tk2dBaseSprite instanceOverheadVFX; }
public sealed class AIActorDebuffEffect : GameActorEffect { }
public sealed class CompanionItem { public string CompanionGuid; }
public sealed class GameActorFireEffect : GameActorEffect { public float flameNumPerSquareUnit = 1; public bool IsGreenFire; }
public sealed class GoopDefinition { public GameActorEffect fireEffect, HealthModifierEffect, SpeedModifierEffect, CharmModifierEffect, CheeseModifierEffect; }
public sealed class GameOptions
{
    public enum GenericHighMedLowOption { HIGH, MEDIUM, LOW }
    public GenericHighMedLowOption ShaderQuality = GenericHighMedLowOption.HIGH;
}
public sealed class GameLevelDefinition { public float bossDpsCap; }
public sealed class GameManager
{
    public static bool HasInstance { get { return Instance != null; } }
    public GameObject gameObject;
    public static readonly GameOptions Options = new GameOptions();
    public static readonly GameManager Instance = new GameManager();
    public GameLevelDefinition GetLastLoadedLevelDefinition() { return new GameLevelDefinition(); }
}
public static class GlobalSparksDoer
{
    public enum SparksType { EMBERS_SWIRLING, STRAIGHT_UP_GREEN_FIRE, STRAIGHT_UP_FIRE }
    public static void DoRandomParticleBurst(int count, Vector2 bottom, Vector2 top, Vector3 velocity, float angle, float speed, object first, object second, object third, SparksType type) { }
}
public static class ResourceCache { public static object Acquire(string resource) { return new GameObject(resource == "Global VFX/VFX_Stun" ? "VFX_Stun" : resource); } }
public static class SpawnManager { public static Transform lastDespawnedParent; public static bool Despawn(GameObject effect) { lastDespawnedParent = effect.transform.parent; effect.activeSelf = false; UnityEngine.Object.Destroy(effect); return true; } }

namespace EtgMultiplayer
{
    internal static class DrawSmoothing { internal static void Clear(AIActor actor) { } }
    public static class EnemyDeathProfiles { public const byte StatusPoisoned = 4, StatusBurning = 2, StatusFrozen = 1; }
    public struct EnemyDeathDescriptor { }
    public static class CompanionAdmission { public const byte DeathFlagsSilentRetire = 0x10, DeathFlagsDisplacerImage = 0x08; }
    public partial class EtgMultiplayerPlugin
    {
#if !WOLF_STATUS_FIXTURE
        private static AIActorDebuffEffect ResolveWolfDebuff(Guid guid)
        { throw new InvalidOperationException("Wolf resource is outside the stun fixture"); }
#endif
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, hosting, HasManualPeer;
        private sealed class EnemyState { public AIActor actor; public string guid = "gun-nut"; public Vector3 net; public float lastPacket = -99; public ushort wireId; public bool displacerImage; }
        private sealed class BossChildView { public tk2dBaseSprite source, sprite; public Material statusMaterial; }
        private sealed class BossChildren { public readonly List<BossChildView> statusViews = new List<BossChildView>(); }
        private readonly Dictionary<int, BossChildren> bossChildren = new Dictionary<int, BossChildren>();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, object> remotePlayers = new Dictionary<int, object>();
        private readonly List<GoopDefinition> goopDefinitions = new List<GoopDefinition>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly HashSet<int> pendingToadieEvents = new HashSet<int>();
        private readonly Dictionary<int, byte[]> pendingEnemySpawns = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, float> pendingEnemySpawnAt = new Dictionary<int, float>();
        private readonly Dictionary<int, object> pendingEnemyPoses = new Dictionary<int, object>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private readonly Dictionary<int, object> bossChildrenRetirements = new Dictionary<int, object>();
        private readonly Dictionary<int, EnemyDeathDescriptor> pendingDeathDescriptors = new Dictionary<int, EnemyDeathDescriptor>();
        private readonly Dictionary<int, float> replicaDiscardDeadlines = new Dictionary<int, float>();
        private readonly Dictionary<int, EnemyState> modeledGraces = new Dictionary<int, EnemyState>();
        private int missingOwnerDescriptorDrops, deathDescriptorMisses, companionReplicaRetiredClient;
        private int modeledDeathReplays;
        private bool modeledStreamedDeath;
        private float terminalToCollisionOffMs, terminalToCollisionOffMaxMs;
        private const byte DeathFlagsBoss = 1;
        private int CountAssigned() { return 0; }
        private void BroadcastWorldPacket(byte[] data) { sent.Add((byte[])data.Clone()); }
        private void LogBoth(string line) { }
        private void ProfileEntityRecords(int count) { }
        private void RememberDeadEnemyGuid(int id, string guid) { }
        private void BuryEnemyId(int id) { }
        private void DropReplicaBodyParts(int id) { }
        private void DropReplicaBodyPartsFor(AIActor actor) { }
        private void DropEnemyLaser(int id) { }
        private void DropBossActorVisual(int id) { }
        private void DropMeduziRoot(int id) { }
        private void RestoreLichCosmic(int id) { }
        private bool TryRetainPastSceneTerminal(int id, AIActor actor) { return false; }
        private void DropMimicBeam(int id) { }
        private void DropDaggerReticles(int id) { }
        private void DropTreadnaughtPresentation(int id) { }
        private void DropBeholsterCharge(int id) { }
        private void DropBossChildren(int id, bool includeRoot) { }
        private void ScheduleReplicaDiscard(EnemyState state) { }
        private void RemoveSpectreView(int id) { }
        private bool TryRetainDemonWallDeath(int id, EnemyState state) { return false; }
        private bool TryBeginBashelliskDeathView(int id, AIActor actor) { return modeledStreamedDeath; }
        private bool TryRetainStreamedBossTerminal(int id, AIActor actor, byte flags) { return false; }
        private void NoteEnemyVfxDying(int id, AIActor actor) { }
        private void ApplyEnemyTerminal(EnemyState state, long terminalStarted) { }
        private void NoteClientRoomClearTerminal(int id, bool silentRetire) { }
        private void QueuePendingClientRoomClearTerminal(int id, byte[] definition, string guid) { }
        private void QueueEnemyDeathVisuals(EnemyState state, EnemyDeathDescriptor? descriptor) { modeledDeathReplays++; }
        private void StopClientAuthoredAudioForEnemy(ushort id, string first, string second) { }
        private void HandleClientMimicDeathCleanup(EnemyState state) { }
        private void DropClientSpecialEnemyReplica(int id) { }
        private void ReplayBossDeathShow(EnemyState state) { modeledDeathReplays++; }
        private void ReplayEnemyDeathVisuals(EnemyState state, EnemyDeathDescriptor? descriptor)
        {
            modeledDeathReplays++;
            DropEnemyStatusVfx(EnemyIdOfInstance(state.actor.gameObject.GetInstanceID()));
        }
        private void BeginCorpseGrace(int id, EnemyState state) { modeledGraces[id] = state; }
        private bool HasCorpseGrace(int id) { return modeledGraces.ContainsKey(id); }
        private static int checks, failures;
        private static void Check(bool passed, string name) { checks++; if (!passed) { failures++; Console.WriteLine("FAIL " + name); } }
        private static bool Close(float left, float right) { return Math.Abs(left - right) < 0.0001f; }
        private static List<GameObject> Effects(AIActor actor) { return UnityEngine.Object.spawnedObjects.FindAll(effect => effect != null && effect.transform.parent == actor.transform); }
        private static List<GameObject> Rings(AIActor actor) { return Effects(actor).FindAll(effect => effect.name == "VFX_Stun"); }
        private static GameObject Ring(AIActor actor) { List<GameObject> rings = Rings(actor); return rings.Count == 0 ? null : rings[0]; }
        private static EtgMultiplayerPlugin Client(int id, AIActor actor)
        {
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { HasManualPeer = true };
            if (actor != null) client.enemyStates[id] = new EnemyState { actor = actor };
            return client;
        }
        private static uint recordSequence = 100;
        private static byte[] Record(int id, byte flags, byte flashSequence)
        {
            byte[] data = new byte[24]; Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, data, 0, 4);
            data[4] = 0x8B; data[6] = 1; data[7] = WireProtocol.Revision;
            Array.Copy(BitConverter.GetBytes((ushort)id), 0, data, 8, 2);
            data[10] = flags; data[11] = 80; data[12] = 150; data[13] = 220; data[14] = 255; data[15] = flashSequence;
            ProjectileWire.WriteUInt32(data, 16, ++recordSequence);
            ProjectileWire.WriteUInt32(data, 20, unchecked((uint)-1));
            return data;
        }
        private static byte[] Removal(int id, byte flags)
        {
            byte[] packet = new byte[11]; packet[6] = 1;
            Array.Copy(BitConverter.GetBytes((ushort)id), 0, packet, 8, 2); packet[10] = flags; return packet;
        }
        private static void Deliver(EtgMultiplayerPlugin client, byte[] data)
        {
            if (!AdmitStatusPacket(data)) throw new Exception("Valid modeled status packet was rejected");
            client.HandleEnemyStatus(data);
        }
        private static void InvokeModeledStun(HarmonyLib.Harmony hooks, BehaviorSpeculator actor, bool createVFX)
        {
            if (hooks.InvokeStunPrefix(actor)) actor.Stun(3, createVFX);
        }
        public static int Main()
        {
            Time.unscaledTime = 10;
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            AIActor source = new AIActor(); host.enemyStates[0] = new EnemyState { actor = source };
            byte flags; Color tint;
            ReadEnemyStatus(source, out flags, out tint);
            Check((flags & 0x20) == 0, "ordinary unstunned enemy has no ring state");
            source.behaviorSpeculator.IsStunned = true;
            ReadEnemyStatus(source, out flags, out tint);
            Check((flags & 0x20) == 0, "timer alone including createVFX=false does not invent a ring");
            source.behaviorSpeculator.ImmuneToStun = true; source.behaviorSpeculator.Stun(3);
            ReadEnemyStatus(source, out flags, out tint);
            Check((flags & 0x20) == 0, "modeled immune native boundary without an object has no ring state");
            source.behaviorSpeculator.ImmuneToStun = false;
            GameObject nativeRing = new GameObject("VFX_Stun"); source.behaviorSpeculator.SetObservedVfx(new tk2dSpriteAnimator(nativeRing));
            source.behaviorSpeculator.IsStunned = false;
            ReadEnemyStatus(source, out flags, out tint);
            Check((flags & 0x20) != 0, "actual native object is captured independently of timer");
            source.RegisterOverrideColor(new Color(0.3f, 0.6f, 0.8f, 1), "cheese");
            ReadEnemyStatus(source, out flags, out tint);
            Check((flags & 0x30) == 0x30, "stun ring does not conceal other sourced tint");
            host.TickEnemyStatus(1);
            byte[] packet = host.sent[0];
            Check(packet.Length == 24 && packet[6] == 1, "current sixteen-byte status record size");
            Check(packet[4] == 0x8B && BitConverter.ToUInt16(packet, 8) == 0 && (packet[10] & 0x20) != 0,
                "actual sender carries ring for legitimate enemy zero");
            Version release;
            Check(packet[7] == WireProtocol.Revision && Version.TryParse(PluginVersion, out release)
                && release.Major == 0 && release.Minor == WireProtocol.CompatibilityRevision,
                "new semantics use the integrated protocol and matching version");
            Check(AdmitStatusPacket(packet) && WireProtocol.ScopeOf(0x8B) == WireProtocol.ScopeFloor, "actual status admission branch and protocol scope accept current packet");
            byte[] legacy = (byte[])packet.Clone(); legacy[7] = 151;
            Check(!AdmitStatusPacket(legacy), "actual admission branch refuses mixed old protocol");
            byte[] truncated = new byte[23]; Array.Copy(packet, truncated, truncated.Length);
            Check(!AdmitStatusPacket(truncated), "truncated packet is rejected before actor effects");
            byte[] oversized = new byte[8 + 61 * 16]; Array.Copy(packet, oversized, packet.Length); oversized[6] = 61;
            Check(!AdmitStatusPacket(oversized), "existing sixty-record admission ceiling remains");
            int sentBefore = host.sent.Count; host.TickEnemyStatus(0.1f);
            Check(host.sent.Count == sentBefore, "unchanged ring and tint do not resend before refresh interval");
            AIActor replica = new AIActor(); EtgMultiplayerPlugin client = Client(0, replica);
            Deliver(client, packet); GameObject displayed = Ring(replica);
            Check(displayed != null && Rings(replica).Count == 1, "client receives and creates one authoritative ring");
            Check(displayed != null && displayed.transform.parent == replica.transform && replica.sprite.attachedRenderers == 1
                && Close(displayed.GetComponent<tk2dBaseSprite>().HeightOffGround, 0.2f),
                "modeled native effect placement attaches ring renderer to actor");
            Check(displayed != null && Close(displayed.transform.position.x, replica.sprite.WorldTopCenter.x)
                && Close(displayed.transform.position.y, replica.sprite.WorldTopCenter.y), "ring starts at native top anchor");
            Check(replica.HasSourcedOverrideColor("etgm-other-tint") && Close(replica.CurrentOverrideColor.a, 1), "other tint remains applied beside ring");
            Check(replica.behaviorSpeculator.nativeStunCalls == 0 && replica.behaviorSpeculator.interrupts == 0
                && replica.behaviorSpeculator.clearPaths == 0 && replica.healthHaver.damageCalls == 0, "status replay is pure presentation without stun gameplay or damage");
            Deliver(client, packet);
            Check(Rings(replica).Count == 1 && ReferenceEquals(displayed, Ring(replica)), "duplicate status reuses the current ring");
            replica.transform.position = new Vector3(7, 9, 0); replica.sprite.topOffset = new Vector2(0.25f, 2);
            if (displayed != null) displayed.transform.position = new Vector3(0, 0, 0.6f);
            client.TickEnemyStatus(0);
            Check(displayed != null && Close(displayed.transform.position.x, 7.25f) && Close(displayed.transform.position.y, 11)
                && Close(displayed.transform.position.z, 0.6f), "client tick follows changing top anchor while preserving VFX depth");
            UnityEngine.Object.Destroy(nativeRing); host.TickEnemyStatus(1);
            Check(host.sent.Count == sentBefore + 1 && (host.sent[host.sent.Count - 1][10] & 0x20) == 0,
                "destroyed Unity object sends a terminal ring clear despite retained managed reference");
            Deliver(client, host.sent[host.sent.Count - 1]);
            Check(Rings(replica).Count == 0 && displayed == null && SpawnManager.lastDespawnedParent == null, "cleared ring bit actually despawns the existing object");
            Check(replica.HasSourcedOverrideColor("etgm-other-tint"), "ring retirement does not remove separate tint");
            HarmonyLib.Harmony hooks = new HarmonyLib.Harmony(); client.InstallEnemyStatusHooks(hooks); Instance = client;
            InvokeModeledStun(hooks, replica.behaviorSpeculator, true);
            Check(replica.behaviorSpeculator.nativeStunCalls == 0, "registered prefix yields local replica Stun to authoritative presentation");
            source.behaviorSpeculator.SetObservedVfx(new tk2dSpriteAnimator(new GameObject("VFX_Stun")));
            host.TickEnemyStatus(1); Deliver(client, host.sent[host.sent.Count - 1]);
            displayed = Ring(replica); InvokeModeledStun(hooks, replica.behaviorSpeculator, true);
            Check(replica.behaviorSpeculator.nativeStunCalls == 0 && Rings(replica).Count == 1 && ReferenceEquals(displayed, Ring(replica)),
                "local modeled collision cannot add a second independently guessed ring");
            AIActor unregistered = new AIActor(); InvokeModeledStun(hooks, unregistered.behaviorSpeculator, false);
            Check(unregistered.behaviorSpeculator.nativeStunCalls == 1, "unregistered actor retains native Stun call");
            InvokeModeledStun(hooks, new BehaviorSpeculator(null), false);
            Check(hooks.InvokeStunPrefix(new BehaviorSpeculator(null)), "player or non-AI speculator retains native call");
            Instance = host; int nativeCalls = source.behaviorSpeculator.nativeStunCalls;
            InvokeModeledStun(hooks, source.behaviorSpeculator, false);
            Check(source.behaviorSpeculator.nativeStunCalls == nativeCalls + 1, "host retains original stun gameplay");
            Instance = client; client.sessionStarted = false; nativeCalls = replica.behaviorSpeculator.nativeStunCalls;
            InvokeModeledStun(hooks, replica.behaviorSpeculator, false);
            Check(replica.behaviorSpeculator.nativeStunCalls == nativeCalls + 1, "outside a started session original native call remains");
            Instance = null; nativeCalls = replica.behaviorSpeculator.nativeStunCalls;
            InvokeModeledStun(hooks, replica.behaviorSpeculator, false);
            Check(replica.behaviorSpeculator.nativeStunCalls == nativeCalls + 1, "without plugin original native call remains");
            client.sessionStarted = true; client.DropEnemyStatusVfx(0);
            Check(Rings(replica).Count == 0 && displayed == null && !client.enemyStatusVfxByEntity.ContainsKey(0)
                && SpawnManager.lastDespawnedParent == null, "entity retirement drops actual ring and registration");
            client.DropEnemyStatusVfx(0);
            Check(Rings(replica).Count == 0, "repeated entity retirement is harmless");
            AIActor graceActor = new AIActor(); EtgMultiplayerPlugin grace = Client(20, graceActor);
            Deliver(grace, Record(20, 0x20, 0)); displayed = Ring(graceActor);
            grace.HandleEnemyRemove(Removal(20, 0));
            Check(grace.modeledGraces.ContainsKey(20) && !grace.enemyStates.ContainsKey(20) && graceActor.gameObject != null,
                "actual remove without descriptor enters modeled grace and retains body after removing state");
            Check(displayed == null && Rings(graceActor).Count == 0 && !grace.enemyStatusVfxByEntity.ContainsKey(20),
                "actual common removal clears ring before no-descriptor grace loses actor id");
            grace.ReplayEnemyDeathVisuals(grace.modeledGraces[20], new EnemyDeathDescriptor());
            Check(grace.modeledDeathReplays == 1 && !grace.enemyStatusVfxByEntity.ContainsKey(20),
                "modeled delayed replay after actual removal cannot leave old ring registration");
            AIActor expiryActor = new AIActor(); EtgMultiplayerPlugin expiry = Client(21, expiryActor);
            Deliver(expiry, Record(21, 0x20, 0)); expiry.HandleEnemyRemove(Removal(21, 0));
            UnityEngine.Object.Destroy(expiry.modeledGraces[21].actor.gameObject);
            Check(Rings(expiryActor).Count == 0 && !expiry.enemyStatusVfxByEntity.ContainsKey(21),
                "actual removal already retires ring when modeled grace later expires without descriptor");
            AIActor describedActor = new AIActor(); EtgMultiplayerPlugin described = Client(22, describedActor);
            Deliver(described, Record(22, 0x20, 0)); described.pendingDeathDescriptors[22] = new EnemyDeathDescriptor();
            described.HandleEnemyRemove(Removal(22, 0));
            Check(described.modeledDeathReplays == 1 && !described.enemyStatusVfxByEntity.ContainsKey(22) && Rings(describedActor).Count == 0,
                "actual descriptor-present removal also clears ring before modeled death replay");
            AIActor silentActor = new AIActor(); EtgMultiplayerPlugin silent = Client(23, silentActor);
            Deliver(silent, Record(23, 0x20, 0)); silent.HandleEnemyRemove(Removal(23, CompanionAdmission.DeathFlagsSilentRetire));
            Check(silent.companionReplicaRetiredClient == 1 && !silent.enemyStates.ContainsKey(23)
                && !silent.enemyStatusVfxByEntity.ContainsKey(23) && Rings(silentActor).Count == 0,
                "actual silent retirement shares ring cleanup before its early continue");
            AIActor streamedActor = new AIActor(); EtgMultiplayerPlugin streamed = Client(24, streamedActor);
            Deliver(streamed, Record(24, 0x20, 0)); streamed.modeledStreamedDeath = true; streamed.HandleEnemyRemove(Removal(24, 0));
            Check(!streamed.enemyStates.ContainsKey(24) && !streamed.enemyStatusVfxByEntity.ContainsKey(24) && Rings(streamedActor).Count == 0,
                "actual removal clears ring before modeled streamed-death branch");
            AIActor late = new AIActor(); EtgMultiplayerPlugin deferred = Client(5, null);
            Deliver(deferred, Record(5, 0x20, 40));
            Check(deferred.enemyStatusPending[5].flags == 0x20 && Rings(late).Count == 0, "undefined entity retains authoritative ring bit without spawning");
            deferred.enemyStates[5] = new EnemyState { actor = late }; deferred.ApplyPendingEnemyStatus(5, late);
            Check(Rings(late).Count == 1 && deferred.enemyStatusDeferredApplied == 1 && deferred.enemyStatusFlashStarted == 0,
                "actual pending apply creates ring and establishes flash baseline");
            Deliver(deferred, Record(6, 0x20, 50)); Deliver(deferred, Record(6, 0, 51)); AIActor clearedLate = new AIActor();
            deferred.enemyStates[6] = new EnemyState { actor = clearedLate }; deferred.ApplyPendingEnemyStatus(6, clearedLate);
            Check(Rings(clearedLate).Count == 0, "latest pending clear prevents a stale ring from appearing");
            Deliver(deferred, Record(7, 0x20, 60)); Time.unscaledTime += 7; AIActor expired = new AIActor();
            deferred.enemyStates[7] = new EnemyState { actor = expired }; deferred.ApplyPendingEnemyStatus(7, expired);
            Check(Rings(expired).Count == 0 && !deferred.enemyStatusPending.ContainsKey(7), "expired pending ring cannot spawn at late definition");
            Deliver(deferred, Record(5, 0x20, 255)); int flashBefore = (int)deferred.enemyStatusFlashStarted;
            byte[] wrappedFlash = Record(5, 0x20, 0);
            Deliver(deferred, wrappedFlash); Deliver(deferred, wrappedFlash);
            Check(deferred.enemyStatusFlashStarted == flashBefore + 1 && Rings(late).Count == 1, "existing flash wrap and duplicate behavior survive with ring");
            AIActor poison = new AIActor(); EtgMultiplayerPlugin coexist = Client(8, poison);
            coexist.goopDefinitions.Add(new GoopDefinition { HealthModifierEffect = new GameActorEffect { effectIdentifier = "poison", OverheadVFX = new GameObject("VFX_Poison_Status") } });
            Deliver(coexist, Record(8, 0x24, 0));
            Check(Rings(poison).Count == 1 && Effects(poison).FindAll(effect => effect.name == "VFX_Poison_Status").Count == 1,
                "existing poison overhead and new ring are independently owned");
            Deliver(coexist, Record(8, 4, 0));
            Check(Rings(poison).Count == 0 && Effects(poison).FindAll(effect => effect.name == "VFX_Poison_Status").Count == 1,
                "ring clear leaves existing overhead VFX alive");
            deferred.ResetEnemyStatusState();
            Check(Rings(late).Count == 0 && deferred.enemyStatusVfxByEntity.Count == 0 && deferred.enemyStatusPending.Count == 0
                && SpawnManager.lastDespawnedParent == null,
                "actual session reset despawns rings and clears owned state");
            coexist.ResetEnemyStatusState();
            Check(Effects(poison).Count == 0, "existing overhead also retires through reset");
            Console.WriteLine("ENEMY_STUN_VFX_STATIC_CLR checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
