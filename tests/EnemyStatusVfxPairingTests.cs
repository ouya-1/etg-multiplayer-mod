using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        { return type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
    }
}

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static readonly List<GameObject> spawned = new List<GameObject>();
        public static void Destroy(Object value) { if (!ReferenceEquals(value, null)) value.destroyed = true; }
        public int GetInstanceID() { return GetHashCode(); }
        public static GameObject Instantiate(GameObject prefab)
        {
            GameObject clone = new GameObject(prefab.name);
            if (prefab.hand != null) clone.hand = new PlayerHandController(clone);
            spawned.Add(clone);
            return clone;
        }
        public static Gun Instantiate(Gun prefab) { return new Gun(); }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public sealed class GameObject : Object
    {
        private readonly Dictionary<Type, object> components = new Dictionary<Type, object>();
        public T AddComponent<T>() where T : class, new() { T value = new T(); components.Add(typeof(T), value); return value; }
        public string name;
        public readonly Transform transform = new Transform();
        public readonly tk2dBaseSprite sprite;
        public PlayerHandController hand;
        public GameObject(string value) { name = value; sprite = new tk2dSprite(this); }
        public T GetComponent<T>() where T : class { object value; return components.TryGetValue(typeof(T), out value) ? value as T : (sprite as T) ?? (hand as T); }
        public void SetActive(bool value) { }
    }
    public sealed class Transform
    {
        public Transform parent;
        public Vector3 position;
        public Vector3 localPosition;
        public int childCount;
        public Transform Find(string name) { return null; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 operator +(Vector2 first, Vector2 second)
        { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator -(Vector2 first, Vector2 second)
        { return new Vector2(first.x - second.x, first.y - second.y); }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public static Vector2 operator /(Vector2 value, float divisor) { return new Vector2(value.x / divisor, value.y / divisor); }
        public static Vector2 Min(Vector2 first, Vector2 second)
        { return new Vector2(Math.Min(first.x, second.x), Math.Min(first.y, second.y)); }
        public static Vector2 Max(Vector2 first, Vector2 second)
        { return new Vector2(Math.Max(first.x, second.x), Math.Max(first.y, second.y)); }
        public Vector2 WithX(float value) { return new Vector2(value, y); }
        public Vector2 Quantize(float step)
        { return new Vector2((float)Math.Round(x / step) * step, (float)Math.Round(y / step) * step); }
        public Vector3 ToVector3ZUp(float depth = 0f) { return new Vector3(x, y, depth); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 operator +(Vector3 first, Vector3 second)
        { return new Vector3(first.x + second.x, first.y + second.y, first.z + second.z); }
        public Vector3 Quantize(float step)
        { return new Vector3((float)Math.Round(x / step) * step, (float)Math.Round(y / step) * step, (float)Math.Round(z / step) * step); }
        public static Vector3 zero { get { return new Vector3(); } }
        public Vector3 WithY(float value) { return new Vector3(x, value, z); }
        public Vector2 XY() { return new Vector2(x, y); }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
        public static Color white { get { return new Color(1, 1, 1, 1); } }
        public static Color black { get { return new Color(0, 0, 0, 1); } }
        public static Color Lerp(Color first, Color second, float amount)
        {
            return new Color(first.r + (second.r - first.r) * amount, first.g + (second.g - first.g) * amount,
                first.b + (second.b - first.b) * amount, first.a + (second.a - first.a) * amount);
        }
    }
    public struct Bounds { public Vector3 min, max; }
    public class MonoBehaviour : Object { }
    public sealed class Material : Object
    {
        public Material() { }
        public Material(Material source) { tint = source.tint; keywords.AddRange(source.keywords); }
        public static int tintWrites;
        public Color tint = new Color(1, 1, 1, 0);
        public readonly List<string> keywords = new List<string>();
        public bool IsKeywordEnabled(string name) { return keywords.Contains(name); }
        public void EnableKeyword(string name) { keywords.Add(name); }
        public void DisableKeyword(string name) { keywords.Remove(name); }
        public bool HasProperty(string property) { return property == "_OverrideColor"; }
        public Color GetColor(string property) { return tint; }
        public void SetColor(string property, Color value) { tint = value; tintWrites++; }
    }
    public sealed class Renderer
    {
        public Material material = new Material();
        public Material sharedMaterial { get { return material; } set { material = value; } }
        public bool enabled = true;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private readonly Dictionary<Type, object> components = new Dictionary<Type, object>();
        public Renderer gameObject { get { return this; } }
        public T GetComponent<T>() where T : class { object value; return components.TryGetValue(typeof(T), out value) ? value as T : null; }
        public T AddComponent<T>() where T : class, new() { T value = new T(); components.Add(typeof(T), value); return value; }
        public Color VisibleColor { get { Color color; return block.TryRead("_OverrideColor", out color) ? color : sharedMaterial.tint; } }
        public void GetPropertyBlock(MaterialPropertyBlock destination) { destination.CopyFrom(block); }
        public void SetPropertyBlock(MaterialPropertyBlock source) { block.CopyFrom(source); }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static float Min(params float[] values)
        {
            float minimum = values.Length == 0 ? 0f : values[0];
            for (int index = 1; index < values.Length; index++) minimum = Math.Min(minimum, values[index]);
            return minimum;
        }
        public static float Min(float first, float second) { return Math.Min(first, second); }
    }
}

public class tk2dSpriteDefinition { public Material materialInst; }
public class tk2dBaseSprite
{
    public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_SIMPLE, OVERRIDE_MATERIAL_COMPLEX }
    public SpriteMaterialOverrideMode OverrideMaterialMode;
    public tk2dSpriteDefinition CurrentSprite;
    protected void UpdateMaterial() { }
    public readonly GameObject gameObject;
    public readonly Renderer renderer = new Renderer();
    public Vector2 WorldCenter = new Vector2(4, 5);
    public Vector2 WorldTopCenter = new Vector2(4, 6);
    public float HeightOffGround;
    public bool usesOverrideMaterial
    {
        get { return OverrideMaterialMode != SpriteMaterialOverrideMode.NONE; }
        set { OverrideMaterialMode = value ? SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE : SpriteMaterialOverrideMode.NONE; }
    }
    public Color color = Color.white;
    public bool IsPerpendicular;
    public tk2dSprite[] outlines = new tk2dSprite[0];
    public Transform transform { get { return gameObject.transform; } }
    public int depthUpdates;
    private tk2dBaseSprite attachParent;
    private readonly List<tk2dBaseSprite> attachedRenderers = new List<tk2dBaseSprite>();
    public tk2dBaseSprite(GameObject owner) { gameObject = owner; }
    public Bounds GetBounds() { return new Bounds { min = new Vector3(-.5f, 0, 0), max = new Vector3(.5f, 1, 0) }; }
    public void AttachRenderer(tk2dBaseSprite sprite)
    {
        if (attachedRenderers.Contains(sprite)) return;
        sprite.attachParent = this;
        attachedRenderers.Add(sprite);
    }
    public void UpdateZDepth()
    {
        if (attachParent != null) { attachParent.UpdateZDepth(); return; }
        depthUpdates++;
        Vector3 position = gameObject.transform.position;
        position.z = position.y - HeightOffGround;
        gameObject.transform.position = position;
        foreach (tk2dBaseSprite attached in attachedRenderers)
        {
            if (attached.gameObject.destroyed) continue;
            Vector3 child = attached.gameObject.transform.position;
            float offset = child.y - position.y;
            child.z = position.z - attached.HeightOffGround + (IsPerpendicular ? -offset : offset);
            attached.gameObject.transform.position = child;
        }
    }
}
public sealed class tk2dSprite : tk2dBaseSprite { public tk2dSprite(GameObject owner) : base(owner) { } }
public static class SpriteOutlineManager
{
    public static tk2dSprite[] GetOutlineSprites(tk2dBaseSprite sprite) { return sprite.outlines; }
    public static void AddOutlineToSprite(tk2dBaseSprite sprite, Color color, float depth)
    {
        sprite.outlines = new[] { (tk2dSprite)new GameObject("outline").sprite };
        sprite.outlines[0].renderer.material.tint = color;
    }
}
public static class DepthLookupManager { public static void ProcessRenderer(Renderer renderer) { } }
public static class BraveUtility { public static Vector3 QuantizeVector(Vector3 value, float units) { return value; } }
public sealed class PlayerHandController
{
    public readonly GameObject gameObject;
    public bool enabled;
    public PlayerHandController(GameObject owner) { gameObject = owner; }
}
public sealed class GunHandController
{
    public readonly Transform transform = new Transform();
    public int GunId = 1;
    public PlayerHandController handObject;
}
public class GameActor : UnityEngine.Object
{
    public readonly List<string> m_overrideColorSources = new List<string>();
    public readonly List<GameActorEffect> m_activeEffects = new List<GameActorEffect>();
    public readonly List<RuntimeGameActorEffectData> m_activeEffectData = new List<RuntimeGameActorEffectData>();
    public readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();
    public Color CurrentOverrideColor = new Color(1, 1, 1, 0);
    public bool IsGone;
    public bool OverrideColorOverridden;
    public bool CanTargetPlayers, IsFrozen;
    public GameObject gameObject;
    public GameActorEffect GetEffect(string identifier) { return null; }
    public bool HasSourcedOverrideColor(string identifier) { return colors.ContainsKey(identifier); }
    public void RegisterOverrideColor(Color tint, string identifier)
    {
        if (!colors.ContainsKey(identifier)) m_overrideColorSources.Add(identifier);
        colors[identifier] = tint;
        CurrentOverrideColor = tint;
    }
    public void DeregisterOverrideColor(string identifier)
    {
        colors.Remove(identifier);
        m_overrideColorSources.Remove(identifier);
        CurrentOverrideColor = new Color(1, 1, 1, 0);
        foreach (string source in m_overrideColorSources) CurrentOverrideColor = colors[source];
    }
}
public sealed class AIActor : GameActor
{
    public AIAnimator aiAnimator;
    public AIActor() { gameObject = new GameObject("GunNut"); healthHaver.gameActor = this; healthHaver.specRigidbody = specRigidbody; }
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator();
    public tk2dBaseSprite sprite { get { return gameObject.sprite; } }
    public Transform transform { get { return gameObject.transform; } }
    public Vector2 CenterPosition { get { return sprite.WorldCenter; } }
    public GameObject PlayEffectOnActor(GameObject prefab, Vector2 offset, bool attached, bool alreadyMiddleCenter)
    { return UnityEngine.Object.Instantiate(prefab); }
}
public sealed class AIAnimator
{
    public AIAnimator ChildAnimator;
    public HealthHaver healthHaver;
    public tk2dBaseSprite sprite;
    public bool IsBodySprite;
}
public sealed class BehaviorSpeculator { public tk2dSpriteAnimator m_extantStunVFX; }
public sealed class tk2dSpriteAnimator { }
public static class BraveTime { public static float DeltaTime; }
public static class ResourceCache { public static object Acquire(string path) { return new GameObject(path); } }
public static class SpawnManager { public static void Despawn(GameObject instance) { UnityEngine.Object.Destroy(instance); } }
public sealed class Gun
{
    public ProjectileModule DefaultModule = new ProjectileModule();
    public readonly GameObject gameObject = new GameObject("gun");
    public Transform transform { get { return gameObject.transform; } }
    public Transform PrimaryHandAttachPoint = new Transform();
    public bool NoOwnerOverride, enabled;
    public void Initialize(AIActor actor) { }
    public tk2dBaseSprite GetSprite() { return gameObject.sprite; }
}
public sealed class ProjectileModule { public Projectile[] projectiles = { new Projectile() }; }
public sealed class Projectile { public GameActorFireEffect fireEffect = new GameActorFireEffect { IsGreenFire = true }; }
public static class PickupObjectDatabase { public static object GetById(int identifier) { return new Gun(); } }
public sealed partial class HealthHaver
{
    public bool IsDead, IsBoss;
    public GameActor gameActor;
    public SpeculativeRigidbody specRigidbody;
    public Dictionary<PixelCollider, tk2dBaseSprite> m_independentDamageFlashers;
    public readonly List<tk2dBaseSprite> bodySprites = new List<tk2dBaseSprite>();
    public void RegisterBodySprite(tk2dBaseSprite sprite)
    { if (!bodySprites.Contains(sprite)) bodySprites.Add(sprite); }
}
public enum ColliderType { Ground }
public sealed class PixelCollider
{
    public enum PixelColliderGeneration { Manual, Automatic }
    public PixelColliderGeneration ColliderGenerationMode;
    public Vector2 UnitBottomLeft = new Vector2(3, 4), UnitTopRight = new Vector2(5, 6), UnitDimensions = new Vector2(2, 2);
    public Vector2 UnitBottomCenter = new Vector2(4, 4), UnitTopCenter = new Vector2(4, 6);
}
public sealed class SpeculativeRigidbody
{
    public readonly List<PixelCollider> PixelColliders = new List<PixelCollider>();
    public PixelCollider HitboxPixelCollider = new PixelCollider();
    public PixelCollider GetPixelCollider(ColliderType kind) { return null; }
}
public class GameActorEffect
{
    public string effectIdentifier;
    public GameObject OverheadVFX;
    public bool PlaysVFXOnActor;
}
public sealed class AIActorDebuffEffect : GameActorEffect { }
public sealed class RuntimeGameActorEffectData { public tk2dBaseSprite instanceOverheadVFX; }
public sealed class GameActorFireEffect : GameActorEffect
{
    public int flameNumPerSquareUnit = 10;
    public bool IsGreenFire;
}
public sealed class GoopDefinition
{
    public GameActorEffect fireEffect, HealthModifierEffect, SpeedModifierEffect, CharmModifierEffect, CheeseModifierEffect;
}
public static class GameOptions
{
    public enum GenericHighMedLowOption { HIGH, MEDIUM, LOW }
}
public static class GameManager
{
    public sealed class OptionValues { public GameOptions.GenericHighMedLowOption ShaderQuality = GameOptions.GenericHighMedLowOption.HIGH; }
    public static OptionValues Options = new OptionValues();
}
public static class GlobalSparksDoer
{
    public enum SparksType { EMBERS_SWIRLING, STRAIGHT_UP_FIRE, STRAIGHT_UP_GREEN_FIRE }
    public static int calls;
    public static readonly int[] totals = new int[3];
    public static void DoRandomParticleBurst(int count, Vector2 minimum, Vector2 maximum, Vector3 velocity,
        float angle, float magnitude, object lifetime, object size, object color, SparksType kind) { calls++; totals[(int)kind] += count; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static AIActorDebuffEffect WolfDebuffVisualEffect()
        { throw new NotSupportedException("Wolf status is outside the adjacent VFX fixture."); }

        private static EtgMultiplayerPlugin Instance;
        private sealed class EnemyState { public AIActor actor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<GoopDefinition> goopDefinitions = new List<GoopDefinition>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private bool retainStatusPackets;
        private bool sessionStarted = true, hosting;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(retainStatusPackets ? packet : (byte[])packet.Clone()); }
        private void LogBoth(string message) { }
        private static int checks, failures;
        private sealed class BossChildView { public tk2dBaseSprite source, sprite; public tk2dSprite[] outlines; public string path; public Material statusMaterial, phantomMaterial, material; }
        private sealed class BossChildren { public readonly List<BossChildView> statusViews = new List<BossChildView>(); }
        private readonly Dictionary<int, BossChildren> bossChildren = new Dictionary<int, BossChildren>();
        private static void Check(string name, bool condition)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static EtgMultiplayerPlugin New(bool host)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { hosting = host };
            plugin.enemyStates[10] = new EnemyState { actor = new AIActor() };
            plugin.goopDefinitions.Add(new GoopDefinition {
                fireEffect = new GameActorFireEffect { effectIdentifier = "fire" },
                HealthModifierEffect = new GameActorEffect { effectIdentifier = "poison", OverheadVFX = new GameObject("VFX_Poison_Status") },
                CharmModifierEffect = new GameActorEffect { effectIdentifier = "charm", OverheadVFX = new GameObject("VFX_Charm_Status") }
            });
            return plugin;
        }
        private static byte[] Transfer(EtgMultiplayerPlugin host, EtgMultiplayerPlugin client, byte flags)
        {
            AIActor actor = host.enemyStates[10].actor;
            byte[] bits = { EnemyDeathProfiles.StatusPoisoned, EnemyDeathProfiles.StatusBurning, EnemyDeathProfiles.StatusFrozen, StatusCharmBit };
            for (int index = 0; index < bits.Length; index++)
            {
                if ((flags & bits[index]) != 0) actor.RegisterOverrideColor(new Color(0, 1, 0, 1), StatusIdentifiers[index]);
                else actor.DeregisterOverrideColor(StatusIdentifiers[index]);
            }
            actor.sprite.renderer.material.tint = actor.CurrentOverrideColor;
            host.sent.Clear(); host.TickEnemyStatus(1);
            if (host.sent.Count == 0) return null;
            byte[] packet = host.sent[0];
            client.HandleEnemyStatus(packet);
            return packet;
        }
        private static GameObject Latest(string name)
        {
            for (int index = UnityEngine.Object.spawned.Count - 1; index >= 0; index--)
                if (UnityEngine.Object.spawned[index].name == name) return UnityEngine.Object.spawned[index];
            return null;
        }
        private static bool At(GameObject instance, float horizontal, float vertical, float depth)
        {
            Vector3 actual = instance.transform.position;
            return Math.Abs(actual.x - horizontal) < .00001f && Math.Abs(actual.y - vertical) < .00001f
                && Math.Abs(actual.z - depth) < .00001f;
        }
        private static void PositionCases()
        {
            EtgMultiplayerPlugin host = New(true), client = New(false);
            byte fire = EnemyDeathProfiles.StatusBurning;
            byte combined = (byte)(fire | EnemyDeathProfiles.StatusPoisoned | StatusCharmBit | StatusStunVfxBit);
            client.goopDefinitions[0].CharmModifierEffect.PlaysVFXOnActor = true;
            Transfer(host, client, fire);
            host.enemyStates[10].actor.behaviorSpeculator.m_extantStunVFX = new tk2dSpriteAnimator();
            Transfer(host, client, combined);
            AIActor actor = client.enemyStates[10].actor;
            EnemyStatusVfx entry = client.enemyStatusVfxByEntity[10];
            GameObject overhead = Latest("VFX_Poison_Status"), onActor = Latest("VFX_Charm_Status");
            Check("position-case-fire-slot-between-real-icons", entry.identifiers.Count == 3 && entry.objects.Count == 3
                && entry.objects[0] == null && ReferenceEquals(entry.objects[1], overhead) && ReferenceEquals(entry.objects[2], onActor));
            actor.transform.position = new Vector3(29.02f, -17.03f, 9f);
            actor.specRigidbody.HitboxPixelCollider.UnitTopCenter = new Vector2(3.045f, 4.095f);
            actor.specRigidbody.HitboxPixelCollider.UnitBottomCenter = new Vector2(1.020f, -2.020f);
            entry.stunVfx.transform.position = new Vector3(0f, 0f, 7f);
            client.TickEnemyStatus(0f);
            Check("overhead-uses-current-hitbox-top-and-attached-depth", At(overhead, 3.0625f, 4.125f, 3.625f));
            Check("on-actor-uses-current-hitbox-bottom-and-attached-depth", At(onActor, 1f, -2f, -2.5f));
            Check("multiple-icons-refresh-parent-depth-once-after-positioning", actor.sprite.depthUpdates == 1);
            Check("stun-keeps-native-sprite-top-and-existing-depth", At(entry.stunVfx, 4f, 6f, 7f));
            int spawnedBefore = UnityEngine.Object.spawned.Count;
            actor.specRigidbody.HitboxPixelCollider = new PixelCollider {
                UnitTopCenter = new Vector2(-4.095f, -5.020f),
                UnitBottomCenter = new Vector2(-6.045f, -7.095f)
            };
            actor.sprite.WorldCenter = new Vector2(100f, 200f);
            client.TickEnemyStatus(0f);
            Check("unchanged-status-repositions-after-hitbox-replacement", At(overhead, -4.125f, -5f, -5.5f)
                && At(onActor, -6.0625f, -7.125f, -7.625f));
            Check("per-frame-update-does-not-respawn-or-shift-empty-fire", UnityEngine.Object.spawned.Count == spawnedBefore
                && entry.objects[0] == null && entry.identifiers[0] == "fire");
            actor.IsGone = true;
            client.TickEnemyStatus(0f);
            Check("local-isgone-hides-both-icon-modes", !overhead.sprite.renderer.enabled && !onActor.sprite.renderer.enabled);
            Check("isgone-does-not-change-stun-visibility", entry.stunVfx.sprite.renderer.enabled);
            actor.specRigidbody.HitboxPixelCollider.UnitTopCenter = new Vector2(8.02f, 9.045f);
            client.TickEnemyStatus(0f);
            Check("hidden-icon-still-tracks-current-hitbox", At(overhead, 8f, 9.0625f, 8.5625f));
            EtgMultiplayerPlugin otherClient = New(false);
            Transfer(host, otherClient, combined);
            otherClient.TickEnemyStatus(0f);
            Check("each-client-uses-its-own-isgone", !overhead.sprite.renderer.enabled
                && otherClient.enemyStatusVfxByEntity[10].objects[0].sprite.renderer.enabled);
            actor.IsGone = false;
            client.TickEnemyStatus(0f);
            Check("local-isgone-clear-restores-both-icons-without-packet", overhead.sprite.renderer.enabled && onActor.sprite.renderer.enabled);
            actor.specRigidbody.HitboxPixelCollider = null;
            client.TickEnemyStatus(0f);
            Check("missing-hitbox-uses-unquantized-actor-xy-with-attached-depth", At(overhead, 29.02f, -17.03f, -17.53f)
                && At(onActor, 29.02f, -17.03f, -17.53f));
            actor.specRigidbody = null;
            actor.transform.position = new Vector3(-3.011f, 4.017f, -12f);
            client.TickEnemyStatus(0f);
            Check("missing-body-uses-current-actor-xy", At(overhead, -3.011f, 4.017f, 3.517f)
                && At(onActor, -3.011f, 4.017f, 3.517f));
            actor.sprite.IsPerpendicular = true;
            actor.sprite.HeightOffGround = 2f;
            actor.specRigidbody = new SpeculativeRigidbody();
            actor.specRigidbody.HitboxPixelCollider.UnitTopCenter = new Vector2(2f, 6f);
            actor.specRigidbody.HitboxPixelCollider.UnitBottomCenter = new Vector2(2f, 3f);
            client.TickEnemyStatus(0f);
            Check("perpendicular-parent-height-affects-both-attached-icons", At(overhead, 2f, 6f, -.466f)
                && At(onActor, 2f, 3f, 2.534f));
            actor.specRigidbody = new SpeculativeRigidbody();
            GlobalSparksDoer.calls = 0;
            actor.IsGone = true;
            BraveTime.DeltaTime = .2f;
            client.TickEnemyStatus(.2f);
            Check("isgone-keeps-existing-burning-particle-semantics", GlobalSparksDoer.calls > 0);
            Transfer(host, client, fire);
            Check("clear-after-position-update-destroys-only-real-icons", overhead.destroyed && onActor.destroyed
                && entry.identifiers.Count == 1 && entry.objects.Count == 1 && entry.objects[0] == null);
            spawnedBefore = UnityEngine.Object.spawned.Count;
            int depthUpdatesBefore = actor.sprite.depthUpdates;
            client.TickEnemyStatus(0f);
            Check("empty-fire-tick-does-not-spawn-overhead", UnityEngine.Object.spawned.Count == spawnedBefore);
            Check("empty-fire-slot-does-not-refresh-overhead-depth", actor.sprite.depthUpdates == depthUpdatesBefore);
        }
        public static int Main()
        {
            Time.unscaledTime = 10;
            EtgMultiplayerPlugin host = New(true), client = New(false);
            byte fire = EnemyDeathProfiles.StatusBurning, poison = EnemyDeathProfiles.StatusPoisoned;
            byte both = (byte)(fire | poison);
            byte[] first = Transfer(host, client, fire);
            Check("real-wire-keeps-fire-byte", first != null && first.Length == 8 + EnemyStatusRecordSize && first[10] == fire);
            EnemyStatusVfx entry = client.enemyStatusVfxByEntity[10];
            Check("fire-has-one-empty-object-slot", entry.identifiers.Count == 1 && entry.objects.Count == 1 && entry.objects[0] == null);
            client.HandleEnemyStatus(first);
            Check("duplicate-fire-does-not-register-again", entry.identifiers.Count == 1 && entry.objects.Count == 1);
            byte[] combined = Transfer(host, client, both);
            GameObject icon = Latest("VFX_Poison_Status");
            Check("real-wire-keeps-both-status-bits", combined != null && combined[10] == both);
            Check("fire-first-poison-owns-its-object-slot", entry.identifiers.Count == 2 && entry.objects.Count == 2
                && entry.identifiers[0] == "fire" && entry.identifiers[1] == "poison" && ReferenceEquals(entry.objects[1], icon));
            int spawnedBefore = UnityEngine.Object.spawned.Count;
            client.HandleEnemyStatus(combined);
            Check("duplicate-overlap-does-not-spawn-again", UnityEngine.Object.spawned.Count == spawnedBefore && entry.identifiers.Count == 2);
            Transfer(host, client, fire);
            Check("poison-clear-destroys-the-real-registered-icon", icon.destroyed);
            Check("poison-clear-keeps-only-empty-fire-slot", entry.identifiers.Count == 1 && entry.objects.Count == 1
                && entry.identifiers[0] == "fire" && entry.objects[0] == null);
            GlobalSparksDoer.calls = 0; client.TickBurningSparks(.2f);
            Check("remaining-fire-still-produces-particles", GlobalSparksDoer.calls > 0);
            Transfer(host, client, 0);
            Check("fire-clear-retires-identifier-and-empty-slot", entry.identifiers.Count == 0 && entry.objects.Count == 0);
            GlobalSparksDoer.calls = 0; client.TickBurningSparks(.2f);
            Check("cleared-fire-no-longer-produces-particles", GlobalSparksDoer.calls == 0);

            host = New(true); client = New(false);
            Transfer(host, client, poison); icon = Latest("VFX_Poison_Status");
            Transfer(host, client, both); entry = client.enemyStatusVfxByEntity[10];
            Check("poison-first-retains-poison-and-empty-fire", entry.identifiers.Count == 2 && entry.objects.Count == 2
                && ReferenceEquals(entry.objects[0], icon) && entry.objects[1] == null);
            Transfer(host, client, poison);
            Check("fire-clear-does-not-destroy-live-poison", !icon.destroyed && entry.identifiers.Count == 1
                && entry.objects.Count == 1 && ReferenceEquals(entry.objects[0], icon));
            Transfer(host, client, 0);
            Check("poison-clear-after-fire-destroys-only-poison", icon.destroyed && entry.identifiers.Count == 0 && entry.objects.Count == 0);
            Transfer(host, client, fire); Transfer(host, client, both);
            GameObject secondIcon = Latest("VFX_Poison_Status");
            client.DropEnemyStatusVfx(10);
            Check("drop-skips-empty-slot-and-destroys-live-icon", secondIcon.destroyed && !client.enemyStatusVfxByEntity.ContainsKey(10));
            Transfer(host, client, 0); Transfer(host, client, fire); Transfer(host, client, both);
            secondIcon = Latest("VFX_Poison_Status"); client.ResetEnemyStatusState();
            Check("reset-cleans-overlap-and-state-tables", secondIcon.destroyed && client.enemyStatusVfxByEntity.Count == 0
                && client.enemyStatusPending.Count == 0 && client.enemyFlashSeqSeen.Count == 0);

            host = New(true); client = New(false); client.enemyStates.Remove(10);
            Transfer(host, client, fire);
            Check("undefined-actor-defers-real-status", client.enemyStatusPending.Count == 1 && client.enemyStatusVfxByEntity.Count == 0);
            AIActor lateActor = new AIActor(); client.enemyStates[10] = new EnemyState { actor = lateActor };
            client.ApplyPendingEnemyStatus(10, lateActor); entry = client.enemyStatusVfxByEntity[10];
            Check("pending-fire-creates-empty-slot", entry.identifiers.Count == 1 && entry.objects.Count == 1 && client.enemyStatusPending.Count == 0);
            Transfer(host, client, both); icon = Latest("VFX_Poison_Status"); Transfer(host, client, fire);
            Check("deferred-fire-followed-by-poison-clears-icon", icon.destroyed && entry.identifiers.Count == 1 && entry.objects.Count == 1);
            PositionCases();
            Console.WriteLine("checks=" + checks + " failures=" + failures + " nativeExecuted=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
