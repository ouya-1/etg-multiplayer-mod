using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object target)
        {
            target.destroyed = true;
            GameObject body = target as GameObject;
            if (!ReferenceEquals(body, null))
                foreach (object component in body.components)
                    if (component is Object) ((Object)component).destroyed = true;
        }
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
    public class Component : Object
    {
        public GameObject gameObject;
        public string name { get { return gameObject.name; } }
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class MonoBehaviour : Component { }
    public class GameObject : Object
    {
        private static int nextId;
        private readonly int instanceId = ++nextId;
        public string name;
        public readonly Transform transform = new Transform();
        public readonly List<object> components = new List<object>();
        public GameObject(string name = "corpse") { this.name = name; }
        public int GetInstanceID() { return instanceId; }
        public T AddComponent<T>() where T : Component, new()
        { var value = new T { gameObject = this }; components.Add(value); return value; }
        public T GetComponent<T>() where T : class
        { foreach (object value in components) if (value is T) return value as T; return null; }
    }
    public class Transform { public Vector3 position; public Transform parent; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
        public Vector2 normalized { get { return magnitude == 0 ? zero : new Vector2(x / magnitude, y / magnitude); } }
        public float ToAngle() { return (float)(Math.Atan2(y, x) * 180 / Math.PI); }
        public Vector3 ToVector3ZisY() { return new Vector3(x, y, y); }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return 0; }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 up { get { return new Vector3(0, 1, 0); } }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
        public static Vector3 operator *(Vector3 value, float scale) { return new Vector3(value.x * scale, value.y * scale, value.z * scale); }
        public static Vector3 operator /(Vector3 value, float scale) { return value * (1 / scale); }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public class Texture2D : Object { }
    public class Shader { public string name; }
    public class Material
    {
        public Shader shader = new Shader { name = "Brave/LitCutoutUber" };
        public readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();
        public readonly Dictionary<string, float> floats = new Dictionary<string, float>();
        public readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        public readonly HashSet<string> keywords = new HashSet<string>();
        public Material() { colors["_OverrideColor"] = new Color(); }
        public Material(Material source)
        {
            shader = source.shader;
            foreach (var pair in source.colors) colors[pair.Key] = pair.Value;
            foreach (var pair in source.floats) floats[pair.Key] = pair.Value;
            foreach (var pair in source.textures) textures[pair.Key] = pair.Value;
            foreach (string keyword in source.keywords) keywords.Add(keyword);
        }
        public bool HasProperty(string key) { return key == "_OverrideColor" || key == "_ValueMaximum" || key == "_ValueMinimum"; }
        public Color GetColor(string key) { Color value; colors.TryGetValue(key, out value); return value; }
        public void SetColor(string key, Color value) { colors[key] = value; }
        public void SetFloat(string key, float value) { floats[key] = value; }
        public Texture2D GetTexture(string key) { Texture2D value; textures.TryGetValue(key, out value); return value; }
        public void SetTexture(string key, Texture2D value) { textures[key] = value; }
        public void EnableKeyword(string key) { keywords.Add(key); }
        public void DisableKeyword(string key) { keywords.Remove(key); }
    }
    public class Renderer
    {
        private Material shared = new Material();
        private bool unique;
        public Material sharedMaterial { get { return shared; } set { shared = value; unique = false; } }
        public Material material
        {
            get { if (!unique) { shared = new Material(shared); unique = true; } return shared; }
            set { shared = value; unique = false; }
        }
    }
    public static class Mathf
    {
        public const float Deg2Rad = (float)(Math.PI / 180);
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
        public static float Cos(float value) { return (float)Math.Cos(value); }
        public static float Sin(float value) { return (float)Math.Sin(value); }
        public static int Clamp(int value, int lower, int upper) { return Math.Max(lower, Math.Min(upper, value)); }
    }
    public static class Random
    {
        public static float Range(float lower, float upper) { return lower; }
        public static int Range(int lower, int upper) { return lower; }
    }
    public static class Debug { public static void LogWarning(string message) { } }
    public static class Time { public static float unscaledTime; }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
}

namespace HarmonyLib
{
    public class Harmony
    {
        public static Harmony active;
        public MethodInfo target;
        public string prefixName, postfixName;
        private HarmonyMethod before, after;
        public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
        { active = this; target = method; before = prefix; after = postfix; prefixName = prefix.name; postfixName = postfix == null ? null : postfix.name; }
        public void Invoke(bool isPrefix, AIActor actor, Vector2 direction, bool allowCorpse)
        {
            HarmonyMethod hook = isPrefix ? before : after;
            if (hook == null) return;
            ParameterInfo[] parameters = hook.method.GetParameters();
            object[] arguments = new object[parameters.Length];
            for (int index = 0; index < parameters.Length; index++)
                arguments[index] = parameters[index].ParameterType == typeof(AIActor) ? (object)actor
                    : parameters[index].ParameterType == typeof(Vector2) ? (object)direction : allowCorpse;
            hook.method.Invoke(null, arguments);
        }
    }
    public class HarmonyMethod
    {
        public string name;
        public MethodInfo method;
        public HarmonyMethod(Type type, string method)
        { name = method; this.method = type.GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] args) { return type.GetMethod(name, args); }
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); }
    }
}
public static class BraveMathCollege { public static float ClampAngle360(float angle) { return (angle % 360 + 360) % 360; } }
public static class BraveTime { public static float ScaledTimeSinceStartup; }
public class tk2dBaseSprite : MonoBehaviour
{
    public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_COMPLEX }
    public SpriteMaterialOverrideMode OverrideMaterialMode;
    public readonly Renderer renderer = new Renderer();
    public object Collection = new object();
    public int spriteId, depthUpdates;
    public bool FlipX, IsPerpendicular = true;
    public float HeightOffGround = 2;
    public Vector2 WorldBottomLeft = new Vector2(10, 20), WorldTopRight = new Vector2(12, 24);
    public void SetSprite(object collection, int id) { Collection = collection; spriteId = id; }
    public void UpdateZDepth() { depthUpdates++; }
}
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dSpriteAnimationClip
{
    public enum WrapMode { Once, Single, RandomFrame, RandomLoop }
    public string name;
    public float fps = 10f;
    public WrapMode wrapMode;
    public int[] frames = new int[12];
}
public partial class tk2dSpriteAnimator
{
    private enum State { Playing = 1 }
    private State state;
    private tk2dSpriteAnimationClip currentClip;
    public tk2dSpriteAnimationClip CurrentClip { get { return currentClip; } set { currentClip = value; } }
    public bool Playing { get { return (state & State.Playing) != 0; } set { state = value ? State.Playing : 0; } }
    public int plays;
    public readonly Dictionary<string, tk2dSpriteAnimationClip> clips = new Dictionary<string, tk2dSpriteAnimationClip>();
    public tk2dSpriteAnimationClip GetClipByName(string name)
    { tk2dSpriteAnimationClip clip; return clips.TryGetValue(name, out clip) ? clip : null; }
    public void Play(tk2dSpriteAnimationClip clip)
    {
        plays++;
#if BULLET_SCRIPT_NATIVE_PLAY
        Play(clip, 0f, 0f);
#else
        CurrentClip = clip; Playing = true;
#endif
    }
}
public class AIAnimator
{
    public bool LockFacingDirection;
    public float FacingDirection;
    public bool HasDirectionalAnimation(string name) { return false; }
    public bool PlayUntilCancelled(string name) { return false; }
}
public class GameActorEffect { public bool AppliesDeathTint; public Color DeathTintColor; }
public class GameActor : MonoBehaviour
{
    protected List<GameActorEffect> m_activeEffects = new List<GameActorEffect>();
    public void AddEffect(GameActorEffect effect) { m_activeEffects.Add(effect); }
    public bool IsFalling, StealthDeath;
    public Color CurrentOverrideColor;
}
public class HealthHaver
{
    public bool IsBoss, IsDead, persistsOnDeath, spawnBulletScript;
    public AIActor aiActor;
    public string overrideDeathAnimation, overrideDeathAnimBulletScript;
    public float chanceToSpawnBulletScript;
    public Vector2 lastIncurredDamageDirection;
    public tk2dSpriteAnimationClip GetDeathClip(float angle) { return null; }
}
public class AIActor : GameActor
{
    public string EnemyGuid = "fixture-enemy";
    public bool HasOverrideDodgeRollDeath;
    public string OverrideDodgeRollDeath;
    public int nativeDeaths;
    public byte nativeDeathVariant;
    public Action DuringForceDeath;
    public GameObject CorpseObject, ShadowObject;
    public bool IsBlackPhantom, CorpseShadow = true, TransferShadowToCorpse;
    public Texture2D optionalPalette;
    public tk2dSprite sprite;
    public readonly AIAnimator aiAnimator = new AIAnimator();
    public readonly tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public readonly HealthHaver healthHaver = new HealthHaver();
    public AIActor()
    {
        gameObject = new GameObject("enemy");
        gameObject.components.Add(this);
        healthHaver.aiActor = this;
        sprite = gameObject.AddComponent<tk2dSprite>();
    }
    public void ForceDeath(Vector2 finalDamageDirection, bool allowCorpse)
    {
        HarmonyLib.Harmony.active.Invoke(true, this, finalDamageDirection, allowCorpse);
        nativeDeaths++;
        if (DuringForceDeath != null) DuringForceDeath();
        HarmonyLib.Harmony.active.Invoke(false, this, finalDamageDirection, allowCorpse);
    }
    public GameObject PlayEffectOnActor(GameObject effect, Vector3 offset, bool attached = true)
    { GlobalSparksDoer.effects++; return effect; }
}
public sealed class DisplacedImageController : MonoBehaviour { }
public class EphemeralObject { public enum EphemeralPriority { Critical, Important, Middling } }
public class DebrisObject : MonoBehaviour
{
    public bool IsCorpse, triggered;
    public EphemeralObject.EphemeralPriority Priority = EphemeralObject.EphemeralPriority.Middling;
    public Vector3 force;
    public float startHeight, finalDepth, fadeDuration;
    public Color fadeColor;
    public void Trigger(Vector3 force, float height) { triggered = true; this.force = force; startHeight = height; }
    public void AssignFinalWorldDepth(float depth) { finalDepth = depth; }
    public void FadeToOverrideColor(Color tint, float duration) { fadeColor = tint; fadeDuration = duration; }
}
public class CorpseSpawnController : MonoBehaviour
{
    public int calls;
    public void Init(AIActor actor)
    {
        calls++;
        var sprite = GetComponent<tk2dSprite>();
        sprite.spriteId = 987;
        sprite.renderer.sharedMaterial = new Material { shader = new Shader { name = "ControllerShader" } };
        sprite.HeightOffGround = 4;
    }
}
public class CorpseExplodeActiveItem { }
public static class PassiveItem { public static bool critical; public static bool IsFlagSetAtAll(Type type) { return critical; } }
public static class ShaderCache { public static Shader Acquire(string name) { return new Shader { name = name }; } }
public static class ResourceCache { public static UnityEngine.Object Acquire(string name) { return new GameObject(name); } }
public static class StaticReferenceManager { public static readonly List<GameObject> AllCorpses = new List<GameObject>(); }
public static class SpawnManager
{
    public static GameObject last;
    public static GameObject SpawnDebris(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        last = new GameObject();
        last.transform.position = position;
        last.AddComponent<tk2dSprite>();
        last.AddComponent<DebrisObject>();
        if (prefab.GetComponent<CorpseSpawnController>() != null) last.AddComponent<CorpseSpawnController>();
        return last;
    }
}
public class GameOptions
{
    public enum GenericHighMedLowOption { LOW, MEDIUM, HIGH, VERY_LOW }
    public GenericHighMedLowOption ShaderQuality;
}
public static class GameManager { public static GameOptions Options = new GameOptions(); }
public static class GlobalSparksDoer
{
    public enum SparksType { BLACK_PHANTOM_SMOKE }
    public static int particles, effects;
    public static void DoRandomParticleBurst(int count, Vector3 min, Vector3 max, Vector3 direction,
        float angle, float magnitude, float? size, float? life, Color? color, SparksType type) { particles += count; }
}

namespace EtgMultiplayer
{
    public static class WireProtocol
    { public const uint Magic = 0x4554474D; public const byte Revision = 255; public const int MaxInnerPayload = 1184; }
    public static class ProjectileWire
    {
        public static void WriteUInt32(byte[] packet, int offset, uint value) { Array.Copy(BitConverter.GetBytes(value), 0, packet, offset, 4); }
        public static void WriteUInt16(byte[] packet, int offset, ushort value) { Array.Copy(BitConverter.GetBytes(value), 0, packet, offset, 2); }
    }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool hosting = true, IsClient;
        private sealed class EnemyState
        {
            public AIActor actor;
            public string guid;
            public ushort wireId;
            public float lastPacket = -100;
            public Vector3 net;
            public bool displacerImage;
        }
        private readonly Dictionary<int, byte> hostDeathAngles = new Dictionary<int, byte>();
        private readonly Dictionary<int, int> hostDeathCauses = new Dictionary<int, int>();
        private readonly List<GameObject> corpseObjects = new List<GameObject>();
        private long deathFxCorpseNoPrefab, deathFxCorpsesBuilt, deathFxNativeCorpses, deathCorpseTintApplied, deathCorpseTintMissing;
        private long deathPolicyCorpseByRegistry, deathPolicyCorpseByPrefab, bossesKilled;
        private long deathAnglesRecorded, deathAnglesMissing, deathPolicyCorpseAuthoritative;
        private long deathTintCarried, deathStatusFrozen, deathStatusBurning, deathStatusPoisoned;
        private long deathVariantFreeze, deathVariantShatter, deathVariantQuickShatter, deathVariantDissolve, deathVariantNormal;
        private long deathPublishesErased, deathPublishesCorpse;
        private int followers, claims;
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = 255, MsgEnemyDeath = 0x1A;
        private const int MaxPendingDeathDescriptors = 256;
        private readonly Dictionary<int, EnemyDeathDescriptor> pendingDeathDescriptors = new Dictionary<int, EnemyDeathDescriptor>();
        private long deathDescriptorsTombstoned, deathDescriptorsReceived, deathCausePoisonedReceived, deathCauseTintReceived;
        private long deathDescriptorsCorpseNone, deathDescriptorsCorpseVisual;
        private bool IsEnemyTombstoned(int id) { return false; }
        private bool HasCorpseGrace(int id) { return false; }
        private void DropOldestDeathDescriptor() { }
        private EnemyState TakeCorpseGrace(int id) { return null; }
        private void ReplayEnemyDeathVisuals(EnemyState state, EnemyDeathDescriptor? descriptor)
        { presentedDeaths.Add(descriptor); }
        private static int checks, failures;
        private bool CorpseRegisteredNear(AIActor actor) { return false; }
        private void RetainBossChildrenForDeath(int id, AIActor actor, bool replica) { }
        private void RecordEnemyRoomDeath(EnemyState state, HealthHaver health, bool boss) { roomDeaths++; }
        private bool HasManualDeathShow(AIActor actor) { return false; }
        private void NoteDeathShardOwner(int instance, ushort id) { }
        private void NoteDeathDropDeathId(int instance, int id) { }
        private void NoteEnemyVfxDying(int id, AIActor actor) { }
        private void NoteCorpseClaim(ushort id, Vector2 position) { claims++; }
        private static byte NativeStatusFlags(AIActor actor) { return 0; }
        private static byte NativeDeathVariant(AIActor actor) { return actor.nativeDeathVariant; }
        private void RegisterCorpseFollower(ushort id, GameObject corpse) { followers++; }
        private void LogBoth(string text) { }
        private static void Check(bool value, string name)
        { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + name); } }
        private static AIActor Actor(bool controller = false)
        {
            var actor = new AIActor { CorpseObject = new GameObject("BulletManCorpse"), ShadowObject = new GameObject("shadow") };
            actor.sprite.spriteId = 42;
            actor.sprite.FlipX = true;
            if (controller) actor.CorpseObject.AddComponent<CorpseSpawnController>();
            return actor;
        }
        private EnemyDeathDescriptor Describe(AIActor actor, bool erased = false)
        {
            if (actor != null) hostDeathAngles[actor.gameObject.GetInstanceID()] = 64;
            if (erased) erasedEntities[7] = new ErasedEnemy { at = Time.unscaledTime };
            bool manual;
            return AssembleHostDeath(7, new EnemyState(), actor, out manual);
        }
        private void Policy(string mode)
        {
            var actor = Actor();
            if (mode == "no-prefab") actor.CorpseObject = null;
            if (mode == "falling") actor.IsFalling = true;
            if (mode == "stealth") actor.StealthDeath = true;
            if (mode == "phantom") actor.IsBlackPhantom = true;
            if (mode == "no-allow") CaptureAllowance(actor, Vector2.zero, false);
            if (mode == "allow") CaptureAllowance(actor, new Vector2(0, 3), true);
            if (mode == "unknown") actor = null;
            var descriptor = Describe(actor, mode == "erase");
            byte expected = mode == "normal" || mode == "allow" ? EnemyDeathProfiles.CorpseAuthoritative
                : mode == "unknown" ? EnemyDeathProfiles.CorpseVisualOnly : EnemyDeathProfiles.CorpseNone;
            Check(descriptor.corpsePolicy == expected, "native policy " + mode);
            Check(claims == (expected == EnemyDeathProfiles.CorpseAuthoritative ? 1 : 0), "native claim " + mode);
            Check(((descriptor.flags & EnemyDeathProfiles.FlagCorpse) != 0) == (expected == EnemyDeathProfiles.CorpseAuthoritative),
                "corpse flag follows actual policy " + mode);
            Check(descriptor.variant == (mode == "erase" ? EnemyDeathProfiles.VariantDissolve : EnemyDeathProfiles.VariantNormal),
                "no corpse does not become dissolve " + mode);
        }
        private void Body(string mode)
        {
            var actor = Actor(mode == "controller");
            actor.TransferShadowToCorpse = true;
            actor.healthHaver.lastIncurredDamageDirection = new Vector2(0, 3);
            bool palette = mode.StartsWith("palette", StringComparison.Ordinal);
            bool effect = mode == "fire" || mode == "palette-fire";
            bool tint = effect || mode == "tint";
            actor.CorpseShadow = mode != "no-shadow" && mode != "palette-no-shadow";
            if (palette) actor.optionalPalette = new Texture2D();
            Material original = actor.sprite.renderer.sharedMaterial;
            original.SetTexture("_MainTex", new Texture2D());
            original.SetTexture("_PaletteTex", actor.optionalPalette);
            if (tint)
            {
                original.SetColor("_OverrideColor", new Color(1, 0, 0, 1));
                actor.CurrentOverrideColor = new Color(.8f, .2f, .1f, .7f);
            }
            if (effect)
            {
                actor.AddEffect(new GameActorEffect { AppliesDeathTint = true, DeathTintColor = new Color(.388f, .388f, .388f, 1) });
                original.shader = new Shader { name = "Brave/PixelShadow" };
            }
            PassiveItem.critical = mode == "critical";
            var descriptor = Describe(actor);
            Check(BuildNativeCorpse(actor, actor.sprite, "fixture", 7, descriptor), "build succeeds " + mode);
            GameObject corpse = SpawnManager.last;
            var sprite = corpse.GetComponent<tk2dSprite>();
            var debris = corpse.GetComponent<DebrisObject>();
            Check(debris.IsCorpse && StaticReferenceManager.AllCorpses.Contains(corpse) && followers == 1, "registered native corpse " + mode);
            Check(debris.triggered && Math.Abs(debris.force.x) < .001f && Math.Abs(debris.force.y - 1) < .001f
                && debris.startHeight == .1f, "normalized force and starting height " + mode);
            Check(debris.finalDepth == -1.25f, "native final depth " + mode);
            Check(debris.Priority == (PassiveItem.critical ? EphemeralObject.EphemeralPriority.Critical : EphemeralObject.EphemeralPriority.Middling),
                "corpse item priority " + mode);
            Material material = sprite.renderer.sharedMaterial;
            if (mode == "controller")
            {
                Check(sprite.spriteId == 987 && material.shader.name == "ControllerShader" && sprite.HeightOffGround == 4,
                    "controller keeps dedicated sprite material and height");
                Check(corpse.GetComponent<CorpseSpawnController>().calls == 1 && actor.ShadowObject.transform.parent == null,
                    "controller init once without ordinary shadow transfer");
            }
            else
            {
                Check(sprite.spriteId == 42 && sprite.Collection == actor.sprite.Collection && sprite.FlipX,
                    "ordinary final sprite " + mode);
                Check(!sprite.IsPerpendicular && sprite.HeightOffGround == -1 && sprite.depthUpdates == 1,
                    "ordinary planar height " + mode);
                Check(actor.ShadowObject.transform.parent == corpse.transform, "existing shadow transferred " + mode);
                if (actor.CorpseShadow && !tint)
                    Check(material.shader.name == "Brave/LitTk2dCustomFalloffTiltedCutoutFastPixelShadow" + (palette ? "Palette" : ""),
                        "native shadow shader " + mode);
                if (palette) Check(material.GetTexture("_MainTex") == original.GetTexture("_MainTex")
                    && material.GetTexture("_PaletteTex") == actor.optionalPalette, "palette textures retained " + mode);
                if (tint)
                {
                    Color expected = effect ? new Color(.388f, .388f, .388f, 1) : actor.CurrentOverrideColor;
                    Check(material.GetColor("_OverrideColor").Equals(expected), "native death color " + mode);
                    Check(material.keywords.Contains("BRIGHTNESS_CLAMP_ON") && material.keywords.Contains("EMISSIVE_OFF"),
                        "native tint keywords " + mode);
                    Check(material.floats.ContainsKey("_ValueMaximum") == effect, "only effect death tint clamps range " + mode);
                    if (effect)
                    {
                        float maximum, minimum;
                        Check(material.floats.TryGetValue("_ValueMaximum", out maximum) && maximum == .6f
                            && material.floats.TryGetValue("_ValueMinimum", out minimum) && minimum == .2f,
                            "effect clamp range " + mode);
                    }
                    if (effect) Check(material.shader.name == (palette ? "Brave/PixelShadow" : "Brave/LitCutoutUber"),
                        "native pixel shadow replacement " + mode);
                    Check(original.GetColor("_OverrideColor").Equals(new Color(1, 0, 0, 1)) && original.floats.Count == 0,
                        "source material not mutated " + mode);
                }
            }
            Check(debris.fadeDuration == (tint ? 0 : .25f), "native fade policy " + mode);
            if (!tint) Check(debris.fadeColor.Equals(new Color(0, 0, 0, .6f)), "native fade color " + mode);
            PassiveItem.critical = false;
        }
        private void Phantom()
        {
            foreach (GameOptions.GenericHighMedLowOption quality in Enum.GetValues(typeof(GameOptions.GenericHighMedLowOption)))
            {
                var actor = Actor(); actor.IsBlackPhantom = true;
                var descriptor = Describe(actor);
                GameManager.Options.ShaderQuality = quality;
                GlobalSparksDoer.particles = GlobalSparksDoer.effects = 0;
                PresentBlackPhantomDeath(actor, descriptor);
                Check(GlobalSparksDoer.effects == 1, "black death effect retained " + quality);
                bool smoke = quality == GameOptions.GenericHighMedLowOption.HIGH || quality == GameOptions.GenericHighMedLowOption.MEDIUM;
                Check(GlobalSparksDoer.particles == (smoke ? 157 : 0), "black smoke native area and quality " + quality);
                actor.IsFalling = true;
                descriptor = Describe(actor);
                GlobalSparksDoer.effects = 0;
                PresentBlackPhantomDeath(actor, descriptor);
                Check(GlobalSparksDoer.effects == 0, "black falling death emits no corpse branch effect " + quality);
            }
            var noCorpse = Actor(); noCorpse.IsBlackPhantom = true;
            CaptureAllowance(noCorpse, Vector2.zero, false);
            GlobalSparksDoer.effects = 0;
            PresentBlackPhantomDeath(noCorpse, Describe(noCorpse));
            Check(GlobalSparksDoer.effects == 0, "actual allowCorpse false suppresses black corpse branch");
        }
        private void DirectionAndCapture()
        {
            var actor = Actor();
            var descriptor = Describe(actor);
            BuildNativeCorpse(actor, actor.sprite, "zero", 7, descriptor);
            Check(SpawnManager.last.GetComponent<DebrisObject>().force.Equals(Vector3.zero), "actual zero damage stays zero corpse force");
            descriptor.angle = EnemyDeathProfiles.AngleUnknown;
            BuildNativeCorpse(actor, actor.sprite, "unknown", 7, descriptor);
            Check(SpawnManager.last.GetComponent<DebrisObject>().force.Equals(Vector3.zero), "unknown direction stays zero corpse force");
            CaptureAllowance(actor, Vector2.zero, false);
            Check(Describe(actor).corpsePolicy == EnemyDeathProfiles.CorpseNone, "actual false argument wins prefab");
            CaptureAllowance(actor, new Vector2(0, 9), true);
            descriptor = Describe(actor);
            BuildNativeCorpse(actor, actor.sprite, "allow", 7, descriptor);
            Check(descriptor.corpsePolicy == EnemyDeathProfiles.CorpseAuthoritative
                && Math.Abs(SpawnManager.last.GetComponent<DebrisObject>().force.y - 1) < .001f,
                "subsequent actual true argument supplies nonzero corpse direction");
            var replica = Actor();
            IsClient = true;
            CaptureAllowance(replica, Vector2.zero, false);
            IsClient = false;
            Check(Describe(replica).corpsePolicy == EnemyDeathProfiles.CorpseAuthoritative, "client call is not host corpse evidence");
            var harmony = new HarmonyLib.Harmony();
            InstallCorpsePresentationHooks(harmony);
            Check(harmony.target != null && harmony.target.Name == "ForceDeath"
                && harmony.target.GetParameters()[1].ParameterType == typeof(bool)
                && harmony.prefixName == "NativeCorpsePolicyPrefix", "hook binds actual ForceDeath vector and allow argument");
        }
        private void Wire()
        {
            var phantom = Actor(); phantom.IsBlackPhantom = true;
            var burnt = Actor();
            burnt.sprite.renderer.sharedMaterial.SetColor("_OverrideColor", new Color(1, 0, 0, 1));
            burnt.AddEffect(new GameActorEffect { AppliesDeathTint = true, DeathTintColor = new Color(.388f, .388f, .388f, 1) });
            foreach (AIActor actor in new[] { phantom, burnt })
            {
                var descriptor = Describe(actor);
                byte[] packet = BuildEnemyDeathPacket(new List<EnemyDeathDescriptor> { descriptor }, 0, 1, 3);
                Check(DeathStreamWire.IsDeathPacket(packet) && DeathStreamWire.ReadStreamSeq(packet) == 3,
                    "unchanged death packet length and stream sequence");
                ParseDeathRecords(packet);
                EnemyDeathDescriptor received = pendingDeathDescriptors[7];
                Check(received.flags == descriptor.flags && received.corpsePolicy == descriptor.corpsePolicy
                    && received.variant == descriptor.variant && received.tintFlags == descriptor.tintFlags,
                    "actual death encode and parse preserve presentation flags");
                Check(Math.Abs(received.deathTint.r - descriptor.deathTint.r) <= 1f / 255f, "wire retains existing tint quantization");
            }
        }

        private void EraseImageRole()
        {
            AIActor image = Actor();
            image.EnemyGuid = "45192ff6d6cb43ed8f1a874ab6bef316";
            image.gameObject.AddComponent<DisplacedImageController>();
            enemyStates[7] = new EnemyState { actor = image, guid = image.EnemyGuid, wireId = 7 };
            Instance = this;
            EnemyErasePrefix(image);
            ErasedEnemy erased;
            Check(erasedEntities.TryGetValue(7, out erased) && erased.displacerImage,
                "erase prefix retains the native Displacer image role");
            UnityEngine.Object.Destroy(image.gameObject);
            BroadcastEnemySnap();
            byte[] descriptor = null, removal = null;
            foreach (byte[] packet in sentPackets)
            {
                if (packet[4] == MsgEnemyDeath) descriptor = packet;
                else if (packet[4] == 0x11) removal = packet;
            }
            Check(descriptor != null && (descriptor[13] & EnemyDeathProfiles.FlagDisplacerImage) != 0
                && descriptor[14] == EnemyDeathProfiles.CorpseNone,
                "erased image descriptor keeps image identity and no-corpse policy after native destruction");
            Check(removal != null && (removal[10] & CompanionAdmission.DeathFlagsDisplacerImage) != 0,
                "erased image removal keeps mirror role for descriptorless receivers");
        }
        public static int Main()
        {
            foreach (string mode in new[] { "normal", "allow", "no-prefab", "falling", "stealth", "phantom", "no-allow", "erase", "unknown" })
            { Instance = new EtgMultiplayerPlugin(); Instance.Policy(mode); }
            foreach (string mode in new[] { "normal", "critical", "tint", "fire", "palette", "palette-fire", "no-shadow", "palette-no-shadow", "controller" })
            { Instance = new EtgMultiplayerPlugin(); Instance.Body(mode); }
            Instance = new EtgMultiplayerPlugin(); Instance.Phantom();
            Instance = new EtgMultiplayerPlugin(); Instance.DirectionAndCapture();
            Instance = new EtgMultiplayerPlugin(); Instance.Wire();
            Instance = new EtgMultiplayerPlugin(); Instance.EraseImageRole();
            Console.WriteLine("CORPSE1297 checks={0} failures={1}", checks, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
