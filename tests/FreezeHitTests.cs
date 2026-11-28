using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public partial class Object
    {
        public static T Instantiate<T>(T original) where T : Object { return original; }
    }
    public partial class Transform : Object
    {
        public Transform parent;
        public Vector3 position;
        public Quaternion rotation;
    }
    public partial class GameObject
    {
        public Transform transform = new Transform();
        public void SetLayerRecursively(int layer) { }
    }
    public partial class Component { public bool enabled = true; public Transform transform { get { return gameObject.transform; } } }
    public partial struct Vector2
    {
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public static Vector2 operator /(Vector2 value, float scale) { return new Vector2(value.x / scale, value.y / scale); }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public Vector2 normalized { get { return magnitude == 0 ? zero : this / magnitude; } }
        public float ToAngle() { return 0; }
        public Vector3 ToVector3ZUp() { return new Vector3(x, y, 0); }
        public Vector2 Quantize(float quantum) { return this; }
        public static implicit operator Vector3(Vector2 value) { return value.ToVector3ZUp(); }
    }
    public partial struct Vector3
    {
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public Vector2 XY() { return new Vector2(x, y); }
        public Vector3 Quantize(float quantum) { return this; }
        public Vector3 WithY(float value) { return new Vector3(x, value, z); }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
    }
    public partial struct Quaternion { public static Quaternion Euler(float pitch, float yaw, float roll) { return identity; } }
    public static partial class Mathf
    {
        public static float Clamp01(float value) { return Math.Max(0, Math.Min(1, value)); }
        public static float Min(float left, float right) { return Math.Min(left, right); }
        public static int Max(int left, int right) { return Math.Max(left, right); }
        public static float Sign(float value) { return Math.Sign(value); }
        public static float Pow(float value, float power) { return (float)Math.Pow(value, power); }
    }
    public static partial class Random { public static float Range(float minimum, float maximum) { return minimum; } }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
        public static Color black { get { return new Color(0, 0, 0, 1); } }
        public static Color white { get { return new Color(1, 1, 1, 1); } }
    }
    public struct Bounds { public Vector3 min, max; }
    public sealed class Renderer { public bool enabled; }
    public sealed class ColorUsageAttribute : Attribute { public ColorUsageAttribute(bool alpha, bool hdr, float minimum, float maximum, float exposureMinimum, float exposureMaximum) { } }
    public static class LayerMask { public static int NameToLayer(string name) { return 0; } }
}
public sealed class ShowInInspectorIfAttribute : Attribute
{
    public ShowInInspectorIfAttribute(string field, bool value) { }
    public ShowInInspectorIfAttribute(string field, int number, bool value) { }
}
public sealed class Tuple<TFirst, TSecond> { public TFirst First; public TSecond Second; }
public static class Tuple
{
    public static Tuple<TFirst, TSecond> Create<TFirst, TSecond>(TFirst first, TSecond second)
    { return new Tuple<TFirst, TSecond> { First = first, Second = second }; }
}
public partial class tk2dSpriteAnimationClip { public string name; }
public partial class tk2dSpriteAnimator : Component
{
    public bool invulnerable;
    public tk2dSpriteAnimationClip CurrentClip;
    public bool QueryInvulnerabilityFrame() { return invulnerable; }
    public bool QueryPreviousInvulnerabilityFrame(int frame) { return false; }
    public bool IsPlaying(tk2dSpriteAnimationClip clip) { return true; }
}
public partial class tk2dBaseSprite : Component
{
    public float HeightOffGround;
    public bool IsPerpendicular;
    public Renderer renderer = new Renderer();
    public Vector2 WorldCenter;
    public void AttachRenderer(tk2dBaseSprite sprite) { }
    public Bounds GetBounds() { return new Bounds(); }
    public void UpdateZDepth() { }
}
public class tk2dSprite : tk2dBaseSprite { }
public class AIAnimator : UnityEngine.Object
{
    public float FpsScale = 1;
    public void PlayUntilFinished(string name, bool suppressHitStates, object callback, float duration, bool skipChildAnimators) { }
}
public class AIShooter : UnityEngine.Object { public float AimTimeScale = 1; }
public class AIBulletBank : UnityEngine.Object { public float TimeScale = 1; }
public partial class BraveBehaviour
{
    public AIActor aiActor;
    public Projectile projectile { get; set; }
    public tk2dSprite sprite = new tk2dSprite();
    public AIAnimator aiAnimator;
    public AIShooter aiShooter;
    public AIBulletBank bulletBank;
    public int destroyCallbacks;
    protected virtual void OnDestroy() { destroyCallbacks++; }
}
public partial class BehaviorSpeculator : BraveBehaviour
{
    public float CooldownScale = 1;
#if !STUN_TESTS
    public bool IsInterruptable = true;
    public void InterruptAndDisable() { }
    public void Stun(float duration, bool createVFX = true) { }
#endif
}
public partial class PixelCollider
{
    public Vector2 UnitDimensions = new Vector2(1, 1), UnitCenter, UnitTopCenter, UnitBottomCenter;
    public float UnitBottom;
}
public partial class SpeculativeRigidbody { public PixelCollider HitboxPixelCollider { get { return PixelColliders[0]; } } }
public partial class MinorBreakable : UnityEngine.Object { public bool enabled; }
public class DebrisObject : Component
{
    public tk2dSprite sprite;
    public bool DontSetLayer, canRotate;
    public float angularVelocity, angularVelocityVariance, decayOnBounce;
    public int bounceCount;
    public MinorBreakable minorBreakable;
    public void Trigger(Vector3 force, float height) { }
}
public partial class SpawnManager
{
    public static SpawnManager Instance = new SpawnManager();
    public Transform VFX = new Transform();
    public static GameObject SpawnVFX(GameObject prefab, Vector2 position, Quaternion rotation, bool ignoresPools = false) { return new GameObject(); }
}
public static class FreezeBoundaryExtensions
{
    public static T GetOrAddComponent<T>(this GameObject root) where T : Component, new() { return root.GetComponent<T>() ?? root.AddComponent<T>(); }
    public static bool Contains(this string text, string part, bool caseInsensitive) { return text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0; }
}
public static class BraveUtility
{
    public static T RandomElement<T>(List<T> values) { return values[0]; }
    public static Vector2 RandomVector2(Vector2 minimum, Vector2 maximum) { return minimum; }
}
public partial class BraveMathCollege
{
    public static float QuantizeFloat(float value, float interval) { return value; }
    public static Vector2 DegreesToVector(float angle) { return new Vector2(1, 0); }
}
public static class BraveTime { public static float DeltaTime = 0.1f; }
#if DIRECT_GUN_TESTS
public sealed class GoopDefinition { }
public sealed class DeadlyDeadlyGoopManager
{
    public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(GoopDefinition goop) { return new DeadlyDeadlyGoopManager(); }
    public void TimedAddGoopCircle(Vector2 center, float radius, float duration) { }
}
#else
public class GameActorCharmEffect : GameActorEffect { }
public class GameActorCheeseEffect : GameActorEffect { }
#endif
#if !HEALTH_FIRE_TESTS
public class GameActorHealthEffect : GameActorEffect
{
    public override void EffectTick(GameActor actor, RuntimeGameActorEffectData effectData) { base.EffectTick(actor, effectData); }
}
public class GameActorFireEffect : GameActorHealthEffect { }
#endif
public partial class GameActor
{
    public delegate void MovementModifier(ref Vector2 voluntary, ref Vector2 involuntary);
    public MovementModifier MovementModifiers;
    public float FreezeAmount, FreezeDispelFactor = 20;
    public float CheeseAmount;
    public bool IsCheezen;
    public float BeamStatusAmount;
    public bool IsFrozen, IsFalling, IsGone, ImmuneToAllEffects, SuppressEffectUpdates;
    public ActorEffectResistance[] EffectResistances = new ActorEffectResistance[0];
    public readonly List<string> nativeEvents = new List<string>();
    public int applied, accumulated;
    public void RegisterOverrideColor(Color color, string source) { }
    public void DeregisterOverrideColor(string source) { }
    public int ActiveEffects { get { return m_activeEffects.Count; } }
    public RuntimeGameActorEffectData ActiveData { get { return m_activeEffectData[0]; } }
    public GameActorEffect ActiveEffect { get { return m_activeEffects[0]; } }
}
public partial class AIActor
{
    public bool CanTargetPlayers = true, CanTargetEnemies;
    public bool IsSignatureEnemy, BehaviorOverridesVelocity;
    public int forcedDeaths;
    public Gun CurrentGun;
    public int callbackDeregistrations;
    public void OnPlayerEntered(PlayerController player) { }
    private void DeregisterCallbacks() { callbackDeregistrations++; }
    public void ForceDeath(Vector2 direction, bool allowCorpse) { forcedDeaths++; }
    public int pathClears;
    public void ClearPath() { pathClears++; }
    public void SetOverrideOutlineColor(Color color) { }
    public void ClearOverrideOutlineColor() { }
}
public class PickupObject : UnityEngine.Object { public int PickupObjectId; }
public class PlayerItem : PickupObject { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public sealed partial class Gun : PickupObject
{
    public int vfxDespawns;
    public void DespawnVFX() { vfxDespawns++; }
}
public static partial class StaticReferenceManager
{
    public static readonly List<AIActor> AllEnemies = new List<AIActor>();
}
public partial class GameManager
{
    public GameObject gameObject = new GameObject();
    public static bool IsShuttingDown, IsReturningToBreach;
    public static bool HasInstance { get { return Instance != null; } }
    public bool IsLoadingLevel;
}
namespace Dungeonator
{
    public partial class RoomHandler
    {
        public event Action<PlayerController> Entered;
        public readonly List<AIActor> deregistered = new List<AIActor>();
        public int EntryCallbacks { get { return Entered == null ? 0 : Entered.GetInvocationList().Length; } }
        public void DeregisterEnemy(AIActor actor) { deregistered.Add(actor); }
    }
}
public partial class HealthHaver
{
    public Action<Vector2> OnPreDeath;
    public bool IsAlive { get { return !IsDead; } }
    public float maximumHealth = 100;
    public float GetMaxHealth() { return maximumHealth; }
}
public partial class PassiveItem : PickupObject { public static bool IsFlagSetAtAll(Type type) { return false; } }
public class BattleStandardItem { public const float BattleStandardCharmDurationMultiplier = 2; }
public partial class PlayerController
{
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public Action<BeamController, SpeculativeRigidbody, float> PostProcessBeamTick;
}
public partial class Projectile
{
    public float ChanceToTransmogrify;
    public string[] TransmogrifyTargetGuids;
}
public partial class BulletStatusEffectItem : PassiveItem
{
    public bool AppliesFreeze, AppliesSpeedModifier, AppliesDamageOverTime, AppliesCharm, AppliesFire, AppliesTransmog;
    public float chanceFromBeamPerSecond = 1;
    public GameActorEffect SpeedModifierEffect, HealthModifierEffect, CharmModifierEffect, FireModifierEffect;
    public GameActorFreezeEffect FreezeModifierEffect;
    public string TransmogTargetGuid;
    public void Attach(PlayerController player) { player.passiveItems.Add(this); player.PostProcessBeamTick += PostProcessBeamTick; }
}
public partial class ChaosBulletsItem : PassiveItem
{
    public float FreezeModifierWeight, SpeedModifierWeight, PoisonModifierWeight, CharmModifierWeight, BurnModifierWeight, TransmogrifyModifierWeight;
    public float ChanceOfStatusEffectFromBeamPerSecond = 1;
    public GameActorEffect SpeedModifierEffect, HealthModifierEffect, CharmModifierEffect, FireModifierEffect;
    public GameActorFreezeEffect FreezeModifierEffect;
    public string TransmogTargetGuid;
    public void Attach(PlayerController player) { player.passiveItems.Add(this); player.PostProcessBeamTick += PostProcessBeamTick; }
}
public class BeamController : BraveBehaviour
{
    public GameActor Owner { get { return projectile.Owner; } }
    public Vector2 Direction = new Vector2(1, 0);
}
public partial class BasicBeamController : BeamController
{
    public float statusEffectAccumulateMultiplier = 1;
    public float TimeToStatus, statusEffectChance = 0.6f;
    public float chargeDelay = 0.6f;
    private float m_chargeTimer;
    public enum BeamState { Charging, Telegraphing, Firing, Dissipating, Disconnected }
    public BeamState State = BeamState.Firing;
    public readonly List<SpeculativeRigidbody> targets = new List<SpeculativeRigidbody>();
    public Action tail;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
#if !EXPLOSION_TESTS
        private bool HoldPlayerExplosionHit(int id, byte[] packet, PendingEnemyHit pending) { return false; }
#endif
        private CompatPickupWireMap pickupWireMap = FreezeMap(false);
        private static CompatPickupWireMap FreezeMap(bool swapped)
        {
            var slots = new List<PickupObject>(new PickupObject[1004]);
            foreach (int id in new[] { 0, 130, 184, 200, 207, 223, 336, 626, 659, 722 }) slots[id] = new Gun { PickupObjectId = id };
            foreach (int id in new[] { 204, 278, 295, 321, 322, 325, 342, 343, 344, 569 }) slots[id] = new PassiveItem { PickupObjectId = id };
            var names = new CompatPickupCatalog();
            string[] keys = { "fixture:gun-a", "fixture:gun-b", "fixture:passive-a", "fixture:passive-b" };
            for (int i = 0; i < keys.Length; ++i)
            {
                int id = 1000 + (swapped ? (i ^ 1) : i);
                slots[id] = i < 2 ? (PickupObject)new Gun() : new BulletStatusEffectItem();
                slots[id].PickupObjectId = id;
                names.Register(keys[i], id);
            }
            return CompatPickupWireMap.Build(slots, names);
        }
        private static readonly Dictionary<GameActorFreezeEffect, FreezeEffectSource> configuredSources = new Dictionary<GameActorFreezeEffect, FreezeEffectSource>();
#if !HEALTH_FIRE_TESTS
        private static bool TryDescribeHealthEffect(GameActorHealthEffect effect, out FreezeEffectSource source)
        { source = new FreezeEffectSource(); return false; }
        private static GameActorHealthEffect ResolveHealthEffect(FreezeEffectSource source, bool fire) { return null; }
#endif
        private static readonly Dictionary<string, GameActorFreezeEffect> configuredTemplates = new Dictionary<string, GameActorFreezeEffect>();
        // Like the freeze/health fixtures, inject the DB boundary only. The resource suite runs the real resolver.
        private static GameActorEffect directLive, directTemplate;
        private static FreezeEffectSource directSource;
        private static bool TryDescribeDirectGunStatus(Projectile shot, GameActorEffect effect, out FreezeEffectSource source)
        { source = directSource; return ReferenceEquals(effect, directLive); }
        private static GameActorEffect ResolveDirectGunStatus(FreezeEffectSource source)
        { return SourceKey(source) == SourceKey(directSource) ? directTemplate : null; }
        private static FreezeEffectSource resolvedSource;
        private static float resolvedAmount;
        private static string SourceKey(FreezeEffectSource source)
        {
            return source.pickup + "/" + source.kind + "/" + source.projectileKind + "/" + source.module + "/" + source.variant + "/" + source.component;
        }
        private static bool TryDescribeFreezeEffect(GameActorFreezeEffect effect, out FreezeEffectSource source)
        { return configuredSources.TryGetValue(effect, out source); }
        private static GameActorFreezeEffect ResolveFreezeEffect(FreezeEffectSource source, float amount)
        {
            resolvedSource = source; resolvedAmount = amount;
            GameActorFreezeEffect template;
            if (!configuredTemplates.TryGetValue(SourceKey(source), out template)) return null;
            GameActorFreezeEffect copy = (GameActorFreezeEffect)typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(template, null);
            copy.FreezeAmount = amount;
            return copy;
        }
        private static GameActorFreezeEffect Configured(float amount)
        {
            GameActorFreezeEffect effect = new GameActorFreezeEffect {
                FreezeAmount = amount, effectIdentifier = "freeze", resistanceType = EffectResistanceType.Freeze,
                stackMode = GameActorEffect.EffectStackingMode.DarkSoulsAccumulate, FreezeCrystals = new List<GameObject>()
            };
            FreezeEffectSource source = new FreezeEffectSource { pickup = 223, kind = 0, projectileKind = 1, module = 2, variant = 3, component = 4 };
            configuredSources[effect] = source;
            configuredTemplates[SourceKey(source)] = effect;
            return effect;
        }
        private static Pair FreezePair(float damage = 6, float amount = 30)
        {
            Pair pair = Fresh(false);
            configuredSources.Clear(); configuredTemplates.Clear();
            pair.replica.healthHaver.currentHealth = pair.authority.healthHaver.currentHealth = 100;
            pair.projectile.baseData.damage = damage;
            pair.projectile.AppliesFreeze = true; pair.projectile.FreezeApplyChance = 1;
            pair.projectile.freezeEffect = Configured(amount);
            BraveTime.DeltaTime = 0.1f;
            return pair;
        }
        public static void ObserveFreezeApplied(GameActor actor)
        { actor.applied++; actor.nativeEvents.Add("freeze"); }
        public static void ObserveFreezeAccumulate(GameActor actor)
        { actor.accumulated++; actor.nativeEvents.Add("accumulate"); }
        public static void ObserveFreezeTransform(AIActor __instance) { __instance.nativeEvents.Add("devolve"); }
        private static byte[] FreezeShoot(Pair pair)
        {
            Instance = pair.client; int sentBefore = pair.client.sent.Count;
            pair.projectile.OnRigidbodyCollision(pair.replica.specRigidbody);
            Check(pair.client.sent.Count == sentBefore + 1, "complete collision sends one combined request");
            Check(pair.replica.applied == 0 && pair.replica.accumulated == 0 && pair.replica.ActiveEffects == 0 && pair.replica.FreezeAmount == 0,
                "replica never executes native freeze application");
            return pair.client.sent[pair.client.sent.Count - 1];
        }
        private static void DeliverFreeze(Pair pair, byte[] packet, bool deferred)
        {
            Instance = pair.host;
            Check(IsCompletePacket(packet), "actual Mod 0x20 admits generated action packet");
            pair.host.hostHitBudget = deferred ? 0 : 8;
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
            if (deferred)
            {
                int applied = pair.authority.applied + pair.authority.accumulated;
                pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
                Check(pair.host.deferredHostHitCount == 1 && pair.authority.applied + pair.authority.accumulated == applied,
                    "queued retry does not apply freeze twice");
                pair.host.DrainDeferredHostHits(1);
            }
        }
        private static void CheckFreezeAck(Pair pair, float damage, float remaining)
        {
            byte[] ack = pair.host.acks[pair.host.acks.Count - 1];
            Check(BitConverter.ToSingle(ack, 12) == damage && BitConverter.ToSingle(ack, 16) == remaining,
                "freeze ACK reports direct damage and health");
            Instance = pair.client; pair.client.HandleEnemyHitAck(ack);
        }
        private static void FreezeSingle(bool deferred)
        {
            Pair pair = FreezePair(); bool callbackComplete = false, lateSend = true;
            pair.projectile.OnHitEnemy += delegate { callbackComplete = true; };
            pair.client.onSend = delegate { lateSend &= callbackComplete; };
            byte[] packet = FreezeShoot(pair);
            Check(lateSend && packet.Length == 52 && (packet[6] & 0xFC) == 0x2C && packet[32] == 1,
                "ordinary freeze uses action1 and waits for native callback end");
            Check(BitConverter.ToUInt16(packet, 8) == 0 && BitConverter.ToSingle(packet, 16) == 6,
                "freeze legacy header retains ID zero and six damage");
            Instance = pair.client; Time.unscaledTime = 0.2f; pair.client.TickCombat(0.2f);
            Check(pair.client.sent.Count == 2 && pair.client.sent[1].Length == 52 && BitConverter.ToUInt32(pair.client.sent[1], 12) == 1,
                "real pending retry retains actions and sequence");
            DeliverFreeze(pair, packet, deferred);
            Check(pair.authority.FreezeAmount == 30 && pair.authority.ActiveEffects == 1 && pair.authority.applied == 1,
                deferred ? "deferred freeze survives queued request" : "configured 30 amount reaches real native accumulation");
            Check(pair.authority.healthHaver.currentHealth == 94 && pair.replica.healthHaver.currentHealth == 100,
                "six damage lands only on authority");
            Check(SourceKey(resolvedSource) == "223/0/1/2/3/4" && resolvedAmount == 30,
                "receiver decodes complete seven-byte source and actual amount");
            Instance = pair.host; pair.host.HandleEnemyHit(pair.client.sent[1], new PeerHandle(), pair.peer);
            Check(pair.authority.FreezeAmount == 30 && pair.authority.applied == 1 && pair.authority.accumulated == 0 && DirectCalls(pair.authority.healthHaver) == 1,
                "completed retry returns ACK without duplicate native effect");
            CheckFreezeAck(pair, 6, 94);
        }
        private static void FreezePeerSources()
        {
            foreach (ushort local in new ushort[] { 0, 1000, 1002 })
            {
                Pair pair = FreezePair();
                pair.host.pickupWireMap = FreezeMap(true);
                var live = (GameActorFreezeEffect)pair.projectile.freezeEffect;
                var source = configuredSources[live];
                source.pickup = local;
                if (local == 1002) { source.kind = 3; source.projectileKind = source.module = source.variant = source.component = 0; }
                configuredSources[live] = source;
                byte[] packet;
                if (local == 1002)
                {
                    pair.projectile.AppliesFreeze = false;
                    new BulletStatusEffectItem { PickupObjectId = local, AppliesFreeze = true, FreezeModifierEffect = live }.Attach(GameManager.Instance.PrimaryPlayer);
                    var beam = new BasicBeamController { projectile = pair.projectile };
                    beam.targets.Add(pair.replica.specRigidbody); beam.FrameUpdate();
                    packet = pair.client.sent[0];
                }
                else packet = FreezeShoot(pair);
                int wire = local == 0 ? 0 : 824 + local - 1000;
                Check(BitConverter.ToUInt16(packet, 33) == wire, "freeze sends stable pickup " + local);
                var peerTemplate = Configured(90);
                configuredTemplates[SourceKey(source)] = live; // A different host resource at the sender's slot.
                source.pickup = (ushort)(local == 0 ? 0 : local + 1);
                configuredTemplates[SourceKey(source)] = peerTemplate;
                DeliverFreeze(pair, packet, true);
                Check(pair.authority.ActiveEffects == 1 && ReferenceEquals(((GameActorFreezeEffect)pair.authority.ActiveEffect).FreezeCrystals, peerTemplate.FreezeCrystals)
                    && pair.authority.FreezeAmount == 30, "freeze applies receiver template " + local);
            }
            foreach (string unresolved in new[] { "unknown", "no-host-map", "no-client-map" })
            {
                Pair pair = FreezePair();
                var live = (GameActorFreezeEffect)pair.projectile.freezeEffect;
                var source = configuredSources[live];
                if (unresolved == "no-client-map") pair.client.pickupWireMap = null;
                byte[] packet = FreezeShoot(pair);
                if (unresolved == "no-host-map") pair.host.pickupWireMap = null;
                if (unresolved == "unknown")
                {
                    source.pickup = 1000; // Installed here, but not a wire ID in this directory.
                    configuredTemplates[SourceKey(source)] = live;
                    ProjectileWire.WriteUInt16(packet, 33, 1000);
                }
                DeliverFreeze(pair, packet, false);
                Check(pair.authority.ActiveEffects == 0 && pair.authority.healthHaver.currentHealth == 94,
                    "unresolved freeze wire skips only status, no raw slot fallback " + unresolved);
            }
        }
        private static void FreezeStackAndLifecycle()
        {
            Pair pair = FreezePair();
            for (int hit = 0; hit < 4; hit++) { byte[] packet = FreezeShoot(pair); DeliverFreeze(pair, packet, false); }
            Check(pair.authority.FreezeAmount == 120 && pair.authority.applied == 1 && pair.authority.accumulated == 3,
                "native DarkSouls stacking accumulates four hits without duplicate effect");
            Instance = pair.host; pair.authority.TickNativeEffects();
            Check(pair.authority.IsFrozen && pair.authority.FreezeAmount == 100, "native EffectTick crosses threshold into frozen state");
            Vector2 movement = new Vector2(4, 0), knockback = Vector2.zero;
            pair.authority.MovementModifiers(ref movement, ref knockback);
            Check(movement.x == 0 && pair.replica.MovementModifiers == null, "native movement modifier freezes host only");
            BraveTime.DeltaTime = 6;
            pair.authority.TickNativeEffects();
            Check(!pair.authority.IsFrozen && pair.authority.FreezeAmount == 0 && pair.authority.ActiveEffects == 0 && pair.authority.MovementModifiers == null,
                "native IsFinished and RemoveEffect release freeze subscriptions");
            DamageCall last = pair.authority.healthHaver.calls[pair.authority.healthHaver.calls.Count - 1];
            Check(last.source == "Freezer Burn" && Math.Abs(last.damage - 33.3f) < 0.001f,
                "native removal applies authored freezer burn formula");
            Check(pair.replica.forcedDeaths == 0 && pair.replica.healthHaver.calls.Count == 0,
                "replica never performs freeze death or damage");
            Check(Math.Abs(pair.host.GetRunStats(1).damageDealt - 57.3) < 0.001 &&
                Math.Abs(pair.host.RoomLedgerFor("fixture-room").damage - 57.3) < 0.001 && pair.host.worldUnknownDamage == 0,
                "natural thaw adds freezer burn to requester and room totals");
            Check(pair.host.freezeHitOwners.Count == 0 && pair.host.applyingEffectAttributionSlot == -1,
                "natural removal clears owner and restores attribution scope");
            Pair dynamicPair = FreezePair();
            DeliverFreeze(dynamicPair, FreezeShoot(dynamicPair), false);
            ((GameActorFreezeEffect)dynamicPair.projectile.freezeEffect).FreezeAmount = 7;
            DeliverFreeze(dynamicPair, FreezeShoot(dynamicPair), false);
            Check(dynamicPair.authority.FreezeAmount == 37 && dynamicPair.authority.ActiveEffects == 1 && resolvedAmount == 7,
                "same-ID accumulation uses incoming dynamic amount");
        }
        private static void FreezeResistance()
        {
            foreach (float resistance in new[] { 0.5f, 1f })
            {
                Pair pair = FreezePair();
                pair.authority.EffectResistances = new[] { new ActorEffectResistance { resistType = EffectResistanceType.Freeze, resistAmount = resistance } };
                DeliverFreeze(pair, FreezeShoot(pair), false);
                Check(pair.authority.FreezeAmount == 30 * (1 - resistance), "native resistance scales partial before accumulation " + resistance);
            }
            Pair immune = FreezePair(); immune.authority.ImmuneToAllEffects = true;
            DeliverFreeze(immune, FreezeShoot(immune), true);
            Check(immune.authority.FreezeAmount == 0 && immune.authority.ActiveEffects == 0, "native all-effects immunity rejects frozen status");
            Pair boss = FreezePair(0); boss.authority.healthHaver.IsBoss = true;
            boss.authority.EffectResistances = new[] { new ActorEffectResistance { resistType = EffectResistanceType.Freeze, resistAmount = 0.6f } };
            for (int hit = 0; hit < 9; hit++) DeliverFreeze(boss, FreezeShoot(boss), false);
            Check(boss.authority.FreezeAmount == 75 && !boss.authority.IsFrozen,
                "native boss accumulate caps at seventy-five");
            Instance = boss.host; boss.authority.TickNativeEffects();
            Check(!boss.authority.IsFrozen && boss.authority.FreezeAmount < 75, "native boss tick remains slow rather than frozen");
        }
        private static void FreezeProbabilityAndStatuses()
        {
            Pair pair = FreezePair(); pair.projectile.FreezeApplyChance = 0.5f; UnityEngine.Random.sample = 0.75f;
            byte[] packet = FreezeShoot(pair);
            Check(packet.Length == 32 && (packet[6] & 0xFC) == 0, "native random miss sends ordinary damage only");
            DeliverFreeze(pair, packet, false);
            Check(pair.authority.FreezeAmount == 0 && pair.authority.healthHaver.currentHealth == 94,
                "miss keeps direct damage without authoritative freeze");
            Pair status = FreezePair(); status.projectile.AppliesFreeze = false;
            status.projectile.statusEffectsToApply.Add(status.projectile.freezeEffect);
            status.projectile.statusEffectsToApply.Add(Configured(12));
            byte[] statuses = FreezeShoot(status); DeliverFreeze(status, statuses, false);
            Check(statuses.Length == 72 && status.authority.FreezeAmount == 42 && status.authority.ActiveEffects == 1,
                "real Projectile status list preserves both effects in order");
            Pair ordinary = FreezePair(); ordinary.projectile.AppliesFreeze = false;
            BasicBeamController beam = new BasicBeamController { projectile = ordinary.projectile };
            bool scopeAbsent = false;
            beam.tail = delegate { scopeAbsent = ordinary.client.devolverScope == null; };
            beam.targets.Add(ordinary.replica.specRigidbody); beam.FrameUpdate();
            Check(scopeAbsent && ordinary.client.sent.Count == 1 && ordinary.client.sent[0].Length == 32,
                "ordinary effect-free beam allocates no capture scope");
        }
        private static void FreezeZeroDelayedAndDirect()
        {
            Pair zero = FreezePair(0); byte[] packet = FreezeShoot(zero); DeliverFreeze(zero, packet, false);
            Check(BitConverter.ToSingle(packet, 16) == 0 && DirectCalls(zero.authority.healthHaver) == 0 && zero.authority.FreezeAmount == 30,
                "zero damage freeze has no fabricated ApplyDamage");
            Pair delayed = FreezePair(150); delayed.projectile.DelayedDamageToExploders = true;
            delayed.replica.gameObject.AddComponent<ExplodeOnDeath>();
            byte[] effect = FreezeShoot(delayed); DeliverFreeze(delayed, effect, false);
            Check(delayed.authority.FreezeAmount == 30 && DirectCalls(delayed.authority.healthHaver) == 0,
                "delayed damage native effect reaches host before damage");
            Instance = delayed.client; delayed.replica.specRigidbody.ResumeDelayed();
            byte[] later = delayed.client.sent[delayed.client.sent.Count - 1]; DeliverFreeze(delayed, later, false);
            Check(later.Length == 32 && delayed.authority.healthHaver.IsDead && delayed.authority.applied == 1,
                "native delayed coroutine does not duplicate freeze");
            Pair direct = FreezePair(); Instance = direct.client;
            direct.projectile.Dispatch(direct.replica.specRigidbody);
            Check(direct.client.sent.Count == 1 && direct.client.sent[0].Length == 52 && direct.replica.ActiveEffects == 0,
                "real HandleDamage hook captures calls outside collision scope");
        }
        private static void FreezeBeam(bool lethal, bool deferred)
        {
            Pair pair = FreezePair(lethal ? 2000 : 60);
            BasicBeamController beam = new BasicBeamController { projectile = pair.projectile, statusEffectAccumulateMultiplier = 2.5f };
            beam.targets.Add(pair.replica.specRigidbody);
            Instance = pair.client; beam.FrameUpdate(); byte[] packet = pair.client.sent[0];
            Check(packet[32] == 2 && BitConverter.ToSingle(packet, 44) == 0.25f,
                "native beam branch writes action2 and actual partial");
            DeliverFreeze(pair, packet, deferred);
            Check(pair.authority.FreezeAmount == 7.5f, "beam native partial scales accumulation");
            if (lethal) Check(pair.authority.healthHaver.IsDead && pair.authority.applied == 1, "beam lethal hit still calls native freeze");
            else Check(pair.authority.healthHaver.currentHealth == 94, "native beam damage scales with delta time");
            Check(pair.replica.FreezeAmount == 0 && pair.replica.forcedDeaths == 0, "beam replica has no local freeze or death");
            Pair ordinary = FreezePair(200); DeliverFreeze(ordinary, FreezeShoot(ordinary), deferred);
            Check(ordinary.authority.applied == 0 && ordinary.authority.FreezeAmount == 0,
                "ordinary lethal hit skips action1 native freeze");
        }
        private static void FreezePassiveBeam()
        {
            foreach (bool chaos in new[] { false, true })
            {
                Pair pair = FreezePair(60); pair.projectile.AppliesFreeze = false;
                GameActorFreezeEffect effect = (GameActorFreezeEffect)pair.projectile.freezeEffect;
                if (chaos) new ChaosBulletsItem { FreezeModifierWeight = 1, FreezeModifierEffect = effect }.Attach(GameManager.Instance.PrimaryPlayer);
                else new BulletStatusEffectItem { AppliesFreeze = true, FreezeModifierEffect = effect }.Attach(GameManager.Instance.PrimaryPlayer);
                BasicBeamController beam = new BasicBeamController { projectile = pair.projectile };
                beam.targets.Add(pair.replica.specRigidbody); Instance = pair.client; beam.FrameUpdate();
                byte[] packet = pair.client.sent[0]; DeliverFreeze(pair, packet, false);
                Check(packet.Length == 52 && packet[32] == 2 && pair.authority.FreezeAmount == 30 && pair.replica.FreezeAmount == 0,
                    "configured passive native beam callback captured " + chaos);
            }
        }
        private static void FreezeDevolverOrder(bool beam)
        {
            Pair pair = FreezePair(beam ? 60 : 6); AddModifier(pair.projectile, Low, Middle, High);
            byte[] packet;
            if (beam)
            {
                BasicBeamController controller = new BasicBeamController { projectile = pair.projectile };
                controller.targets.Add(pair.replica.specRigidbody); controller.FrameUpdate(); packet = pair.client.sent[0];
            }
            else packet = FreezeShoot(pair);
            FreezeHitAction[] actions = ReadFreezeHitActions(packet);
            Check(actions.Length == 2 && actions[0].kind == (beam ? 0 : 1) && actions[1].kind == (beam ? 2 : 0),
                "mixed packet retains native action order " + beam);
            DeliverFreeze(pair, packet, true);
            string events = string.Join(",", pair.authority.nativeEvents.ToArray());
            Check(events == (beam ? "devolve,freeze" : "freeze,devolve"),
                beam ? "beam host preserves devolve before freeze" : "ordinary host preserves freeze before devolve");
            Check(pair.replica.applied == 0 && pair.replica.forcedDeaths == 0 && pair.authority.rewards == 1 && AIActor.spawned.Count == 1,
                "mixed callbacks transform authority once without replica effects");
        }
#if DIRECT_GUN_TESTS
        private static Pair DirectGunPair(bool charm)
        {
            Pair pair = Fresh(false);
            Projectile shot = pair.projectile;
            shot.PossibleSourceGun = new Gun { PickupObjectId = charm ? 200 : 626 };
            shot.baseData.damage = charm ? 14f : 5.5f;
            if (charm)
            {
                shot.AppliesCharm = true; shot.CharmApplyChance = 0.75f;
                GameObject overhead = new GameObject(); overhead.AddComponent<tk2dBaseSprite>();
                directTemplate = new GameActorCharmEffect { AffectsPlayers = false, effectIdentifier = "charm", duration = 6f, OverheadVFX = overhead };
                directLive = new GameActorCharmEffect { AffectsPlayers = false, effectIdentifier = "charm", duration = 6f, OverheadVFX = overhead };
                shot.charmEffect = directLive;
            }
            else
            {
                shot.AppliesCheese = true; shot.CheeseApplyChance = 1f;
                directTemplate = new GameActorCheeseEffect { AffectsPlayers = false, CheeseAmount = 50f, CheeseGoopRadius = 6f,
                    stackMode = GameActorEffect.EffectStackingMode.DarkSoulsAccumulate, CheeseCrystals = new List<GameObject>() };
                directLive = new GameActorCheeseEffect { AffectsPlayers = false, CheeseAmount = 50f, CheeseGoopRadius = 6f,
                    stackMode = GameActorEffect.EffectStackingMode.DarkSoulsAccumulate, CheeseCrystals = new List<GameObject>() };
                shot.cheeseEffect = directLive;
            }
            directSource = new FreezeEffectSource { pickup = (ushort)shot.PossibleSourceGun.PickupObjectId,
                projectileKind = (byte)(charm ? 2 : 1), variant = (byte)(charm ? 1 : 0) };
            return pair;
        }

        private static void DirectGunHit(bool charm, bool deferred)
        {
            Pair pair = DirectGunPair(charm);
            byte[] packet = Shoot(pair);
            Check(pair.client.sent.Count == 1 && packet.Length == 52 && (packet[6] & 0xFC) == 0x2C && packet[32] == 9
                && BitConverter.ToUInt16(packet, 33) == directSource.pickup && BitConverter.ToSingle(packet, 44) == 1f,
                "ordinary direct gun sends damage and selected resource together " + charm);
            Check(UnityEngine.Random.draws == 1 && pair.replica.ActiveEffects == 0 && pair.replica.CheeseAmount == 0
                && !pair.replica.CanTargetEnemies && pair.replica.CanTargetPlayers, "native roll once, no direct status on replica " + charm);
            Time.unscaledTime = 0.2f; pair.client.TickCombat(0.2f);
            UnityEngine.Random.sample = 1f; // Host must not re-roll either chance.
            Receive(pair, pair.client.sent[1], deferred);
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
            Check(pair.authority.ActiveEffects == 1 && ReferenceEquals(pair.authority.ActiveEffect, directTemplate)
                && UnityEngine.Random.draws == 1 && DirectCalls(pair.authority.healthHaver) == 1
                && pair.authority.healthHaver.currentHealth == 30f - pair.projectile.baseData.damage,
                "authority applies original resource after one damage even on retries " + charm);
            if (charm)
            {
                Check(pair.authority.CanTargetEnemies && !pair.authority.CanTargetPlayers, "native charm reverses authority targeting");
                BraveTime.DeltaTime = 6.1f; pair.authority.TickNativeEffects(); BraveTime.DeltaTime = 0.1f;
                Check(pair.authority.ActiveEffects == 0 && !pair.authority.CanTargetEnemies && pair.authority.CanTargetPlayers,
                    "native charm expiration restores authority targeting");
            }
            else Check(pair.authority.CheeseAmount == 50f, "native cheese accumulates only on authority once");
        }

        private static void DirectGunEdges()
        {
            Pair miss = DirectGunPair(true); UnityEngine.Random.sample = 0.75f;
            byte[] packet = Shoot(miss); Receive(miss, packet, false);
            Check(packet.Length == 32 && UnityEngine.Random.draws == 1 && miss.authority.ActiveEffects == 0
                && miss.authority.healthHaver.currentHealth == 16f, "gun 200 native chance miss keeps only damage");
            foreach (bool charm in new[] { false, true })
            {
                Pair lethal = DirectGunPair(charm); lethal.authority.healthHaver.currentHealth = 1f;
                Receive(lethal, Shoot(lethal), true);
                Check(lethal.authority.healthHaver.IsDead && lethal.authority.ActiveEffects == 0, "ordinary lethal direct gun skips effect " + charm);
                Pair unresolved = DirectGunPair(charm); directLive = null;
                packet = Shoot(unresolved); Receive(unresolved, packet, false);
                Check(packet.Length == 32 && unresolved.replica.ActiveEffects == 1 && DirectCalls(unresolved.authority.healthHaver) == 1,
                    "unmapped direct gun status retains native call and direct damage " + charm);
            }
            foreach (bool list in new[] { false, true })
            {
                Pair cheese = DirectGunPair(false);
                if (list) cheese.projectile.statusEffectsToApply.Add(directLive);
                else cheese.projectile.OnHitEnemy += delegate { cheese.replica.ApplyEffect(directLive, 0.25f); };
                packet = Shoot(cheese); Receive(cheese, packet, false);
                Check(packet.Length == 52 && cheese.authority.CheeseAmount == 50f
                    && cheese.replica.CheeseAmount == (list ? 50f : 12.5f),
                    "same cheese reference stays native outside the direct field call " + (list ? "status list" : "OnHitEnemy"));
            }
            // Exercise a non-unit argument at the direct-call adapter; the stock HandleDamage supplies 1.
            Pair partial = DirectGunPair(false); Instance = partial.client;
            object scope = partial.client.BeginDevolverScope(partial.projectile);
            ApplyDirectGunStatus(partial.replica, directLive, 0.25f, null, partial.projectile);
            DevolverScopeFinalizer(scope);
            packet = partial.client.sent[0]; Receive(partial, packet, false);
            Check(packet.Length == 52 && BitConverter.ToSingle(packet, 44) == 0.25f && partial.authority.CheeseAmount == 12.5f,
                "injected direct adapter partial is transmitted unchanged");
            Pair boss = DirectGunPair(true); boss.authority.healthHaver.IsBoss = true;
            Receive(boss, Shoot(boss), false);
            Check(boss.authority.ActiveEffects == 0 && !boss.authority.CanTargetEnemies, "native boss charm immunity still applies on authority");
        }
#endif
        private static Pair TransmogPair()
        {
            Pair pair = Fresh(false); // No DevolverModifier and no status effect to open the scope for us.
            pair.projectile.CanTransmogrify = true;
            pair.projectile.ChanceToTransmogrify = 0.5f;
            pair.projectile.TransmogrifyTargetGuids = new[] { Low, Other };
            UnityEngine.Random.choice = 1;
            return pair;
        }
        private static void ProjectileTransmogHit(bool deferred)
        {
            Pair pair = TransmogPair();
            byte[] packet = Shoot(pair);
            string[] targets = ReadDevolverTargets(packet);
            Check(pair.client.sent.Count == 1 && targets != null && targets.Length == 1 && targets[0] == Other
                && BitConverter.ToSingle(packet, 16) == 6, "plain projectile sends damage and selected GUID together");
            Check(UnityEngine.Random.draws == 1 && pair.replica.nativeEvents.Count == 0 && !pair.replica.StealthDeath
                && !pair.replica.healthHaver.IsDead && AIActor.spawned.Count == 0, "plain projectile does not transform or kill replica");
            Time.unscaledTime = 0.2f; pair.client.TickCombat(0.2f);
            UnityEngine.Random.sample = 1; UnityEngine.Random.choice = 0;
            Receive(pair, pair.client.sent[1], deferred); // Lose the first send, then deliver it late.
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
            Check(UnityEngine.Random.draws == 1 && AIActor.spawned.Count == 1 && AIActor.spawned[0].EnemyGuid == Other
                && pair.authority.rewards == 1 && DirectCalls(pair.authority.healthHaver) == 1,
                "host applies selected projectile form once without reroll on delivery or retry");
            Stats(pair.host, 1, 6, 1); Ack(pair, 6, 24);
        }
        private static void ProjectileTransmogEdges()
        {
            Pair miss = TransmogPair(); UnityEngine.Random.sample = 0.5f;
            byte[] packet = Shoot(miss); Receive(miss, packet, false);
            Check(packet.Length == 32 && miss.authority.healthHaver.currentHealth == 24 && AIActor.spawned.Count == 0,
                "native projectile probability miss preserves ordinary hit");
            Pair lethal = TransmogPair(); lethal.authority.healthHaver.currentHealth = 5;
            Receive(lethal, Shoot(lethal), true);
            Check(lethal.authority.healthHaver.IsDead && lethal.authority.nativeEvents.Count == 0 && AIActor.spawned.Count == 0,
                "deferred lethal damage suppresses projectile transform on authority");
            Pair blocked = TransmogPair(); blocked.client.CheckpointLocalBlocked = true;
            Shoot(blocked);
            Check(blocked.client.sent.Count == 0 && blocked.replica.rewards == 0, "checkpoint blocks the entire projectile request");
            Pair zero = TransmogPair(); zero.projectile.baseData.damage = 0;
            packet = Shoot(zero);
            if (zero.client.sent.Count == 1) Receive(zero, packet, false);
            Check(zero.client.sent.Count == 1 && DirectCalls(zero.authority.healthHaver) == 0 && AIActor.spawned.Count == 1 && zero.authority.rewards == 1,
                "effect-only projectile never fabricates zero damage");
            foreach (bool host in new[] { false, true })
            {
                Pair local = TransmogPair(); Instance = host ? local.host : new EtgMultiplayerPlugin();
                local.projectile.OnRigidbodyCollision(local.authority.specRigidbody);
                Check(Instance.sent.Count == 0 && local.authority.rewards == 1 && AIActor.spawned.Count == 1
                    && AIActor.spawned[0].EnemyGuid == Other, "native local projectile replacement host=" + host);
                if (host) Stats(local.host, 0, 6, 1);
            }
            Pair foreign = TransmogPair(); foreign.projectile.Owner = new PlayerController { ActorName = "other" };
            Shoot(foreign);
            Check(foreign.client.sent.Count == 0 && foreign.replica.rewards == 0, "foreign projectile is not a local hit request");
        }
        private static void ProjectileTransmogMixed(bool firstRejected)
        {
            Pair pair = FreezePair(); AddModifier(pair.projectile, Low, Middle, High);
            pair.projectile.CanTransmogrify = true; pair.projectile.ChanceToTransmogrify = 1;
            pair.projectile.TransmogrifyTargetGuids = new[] { Other };
            if (firstRejected) { pair.authority.IsTransmogrified = true; pair.authority.ActorName = Middle; }
            byte[] packet = FreezeShoot(pair);
            FreezeHitAction[] actions = ReadFreezeHitActions(packet);
            Check(actions.Length == 3 && actions[0].kind == 1 && actions[1].kind == 0 && actions[1].target.ToString("N") == Middle
                && actions[2].kind == 0 && actions[2].target.ToString("N") == Other, "mixed packet orders freeze, modifier, then projectile");
            DeliverFreeze(pair, packet, true);
            Check(string.Join(",", pair.authority.nativeEvents.ToArray()) == (firstRejected ? "freeze,devolve,devolve" : "freeze,devolve")
                && AIActor.spawned.Count == 1 && AIActor.spawned[0].EnemyGuid == (firstRejected ? Other : Middle) && pair.authority.rewards == 1,
                firstRejected ? "native rejected modifier leaves final projectile form eligible" : "successful modifier prevents second replacement or reward");
        }
        private static void FreezeHostLocal()
        {
            Pair pair = FreezePair(); Instance = pair.host;
            pair.projectile.OnRigidbodyCollision(pair.authority.specRigidbody);
            Check(pair.authority.FreezeAmount == 30 && pair.authority.healthHaver.currentHealth == 94 && pair.host.sent.Count == 0 && pair.host.devolverScope == null,
                "host local native damage and freeze bypass capture");
            Check(pair.host.freezeHitOwners.Count == 1 && pair.host.freezeHitOwners[pair.authority.ActiveData].slot == 0,
                "host native scope records slot zero runtime owner");
            Pair death = FreezePair(0); Instance = death.host;
            for (int hit = 0; hit < 4; hit++) death.projectile.OnRigidbodyCollision(death.authority.specRigidbody);
            death.authority.TickNativeEffects();
            death.authority.healthHaver.ApplyDamage(1000, Vector2.zero, "fixture native death");
            Check(death.authority.forcedDeaths == 1 && death.authority.gameObject.destroyRequested && death.replica.forcedDeaths == 0,
                "real freeze predeath callback invokes ForceDeath only on authority");
            Pair thaw = FreezePair(0); Instance = thaw.host;
            for (int hit = 0; hit < 4; hit++) thaw.projectile.OnRigidbodyCollision(thaw.authority.specRigidbody);
            thaw.authority.TickNativeEffects(); BraveTime.DeltaTime = 6; thaw.authority.TickNativeEffects();
            Check(Math.Abs(thaw.host.GetRunStats(0).damageDealt - 33.3) < 0.001 &&
                Math.Abs(thaw.host.RoomLedgerFor("fixture-room").damage - 33.3) < 0.001 && thaw.host.worldUnknownDamage == 0,
                "host local natural thaw credits slot zero");
            Check(thaw.host.sent.Count == 0 && thaw.host.freezeHitOwners.Count == 0 && thaw.host.devolverScope == null,
                "host local thaw clears ownership without emitting requests");
        }
        private static void FreezeRuntimeOwnership()
        {
            Pair pair = FreezePair(); DeliverFreeze(pair, FreezeShoot(pair), false);
            RuntimeGameActorEffectData firstRuntime = pair.authority.ActiveData;
            Check(pair.host.freezeHitOwners.Count == 1 && pair.host.freezeHitOwners[firstRuntime].slot == 1 && pair.host.applyingFreezeHitSlot == -1,
                "first installed runtime captures requester and restores receive slot");
            pair.client.mySlot = 2; pair.peer = new Peer { assignedSlot = 2 }; pair.projectile.baseData.damage = 0;
            for (int hit = 0; hit < 3; hit++) DeliverFreeze(pair, FreezeShoot(pair), true);
            Check(ReferenceEquals(firstRuntime, pair.authority.ActiveData) && pair.host.freezeHitOwners.Count == 1 &&
                pair.host.freezeHitOwners[firstRuntime].slot == 1 && pair.authority.accumulated == 3,
                "second requester same-ID accumulation retains first runtime owner");
            Instance = pair.host; pair.authority.TickNativeEffects();
            pair.host.applyingEffectAttributionSlot = 3;
            BraveTime.DeltaTime = 6; pair.authority.TickNativeEffects();
            Check(Math.Abs(pair.host.GetRunStats(1).damageDealt - 39.3) < 0.001 &&
                Math.Abs(pair.host.RoomLedgerFor("fixture-room").damage - 39.3) < 0.001 &&
                Math.Abs(RoomShareFor(pair.host.GetRunStats(1), "fixture-room").damage - 39.3) < 0.001 &&
                pair.host.GetRunStats(2).damageDealt == 0 && pair.host.GetRunStats(3).damageDealt == 0 && pair.host.worldUnknownDamage == 0,
                "natural thaw credits first requester player and room damage");
            Check(pair.host.freezeHitOwners.Count == 0 && pair.host.applyingEffectAttributionSlot == 3,
                "natural thaw removes runtime owner and restores nondefault attribution slot");
            Pair destroyed = FreezePair(0); DeliverFreeze(destroyed, FreezeShoot(destroyed), false);
            AIActor another = AIActor.Create(High, 100, true);
            destroyed.host.enemyStates.Add(8, new EnemyState { actor = another });
            Instance = destroyed.host;
            destroyed.projectile.OnRigidbodyCollision(another.specRigidbody);
            RuntimeGameActorEffectData survivor = another.ActiveData;
            StaticReferenceManager.AllEnemies.Clear();
            foreach (AIActor actor in new[] { destroyed.authority, another })
            {
                actor.CurrentGun = new Gun();
                StaticReferenceManager.AllEnemies.Add(actor);
                actor.parentRoom.Entered += actor.OnPlayerEntered;
            }
            MethodInfo destroy = typeof(AIActor).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            int damageCalls = destroyed.authority.healthHaver.calls.Count + another.healthHaver.calls.Count;
            destroy.Invoke(destroyed.authority, null);
            Check(destroyed.host.freezeHitOwners.Count == 1 && destroyed.host.freezeHitOwners.ContainsKey(survivor),
                "native OnDestroy removes only destroyed actor ownership");
            Check(destroyed.authority.destroyCallbacks == 0 && destroyed.authority.callbackDeregistrations == 1 &&
                destroyed.authority.CurrentGun.vfxDespawns == 1 && destroyed.authority.parentRoom.EntryCallbacks == 0 &&
                destroyed.authority.parentRoom.deregistered.Contains(destroyed.authority) &&
                !StaticReferenceManager.AllEnemies.Contains(destroyed.authority) && StaticReferenceManager.AllEnemies.Contains(another),
                "native derived destruction bypasses base and reaches authored lifecycle calls");
            destroy.Invoke(another, null);
            Check(destroyed.host.freezeHitOwners.Count == 0 && damageCalls == destroyed.authority.healthHaver.calls.Count + another.healthHaver.calls.Count,
                "native OnDestroy releases final runtime without thaw damage");
            Check(another.destroyCallbacks == 0 && another.callbackDeregistrations == 1 && another.CurrentGun.vfxDespawns == 1 &&
                another.parentRoom.EntryCallbacks == 0 && another.parentRoom.deregistered.Contains(another) && StaticReferenceManager.AllEnemies.Count == 0,
                "second native derived destruction completes independent lifecycle calls");
        }
        private static void FreezeWire()
        {
            Check(new Version(PluginVersion).Minor == WireProtocol.CompatibilityRevision && WireProtocol.Revision == 255,
                "freeze plugin version matches compatibility and wire255 retained");
            foreach (int length in new[] { 32, 51, 53, 71, 1172 })
                Check(!IsCompletePacket(Shape(length, 0x2C)), "freeze shape rejects invalid length " + length);
            foreach (int length in new[] { 52, 72, 1152 })
            {
                byte[] packet = Shape(length, 0x2F);
                Check(IsCompletePacket(packet), "freeze shape accepts bounded action list " + length);
            }
            byte[] valid = Shape(52, 0x2C); valid[32] = 1;
            foreach (int offset in new[] { 40, 44 }) foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                byte[] packet = (byte[])valid.Clone(); Array.Copy(BitConverter.GetBytes(value), 0, packet, offset, 4);
                Check(!IsCompletePacket(packet), "freeze shape rejects nonfinite field " + offset + " " + value);
            }
            foreach (int offset in new[] { 32, 35, 48 })
            {
                byte[] packet = (byte[])valid.Clone(); packet[offset] = 10;
                Check(!IsCompletePacket(packet), "freeze shape rejects invalid kind source or reserved " + offset);
            }
            byte[] target = Shape(52, 0x2C); target[33] = 1;
            Check(!IsCompletePacket(target), "Devolver action rejects reserved source bytes");
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int RunFreezeTests()
        {
            Harmony harmony = new Harmony("etgm.freeze.offline");
            new EtgMultiplayerPlugin().InstallCombatHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(GameActorFreezeEffect), "OnEffectApplied"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveFreezeApplied"));
            harmony.Patch(AccessTools.Method(typeof(GameActorFreezeEffect), "OnDarkSoulsAccumulate"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveFreezeAccumulate"));
            harmony.Patch(AccessTools.Method(typeof(AIActor), "Transmogrify"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveFreezeTransform"));
            Case("freeze wire", FreezeWire);
            Case("peer freeze resource identities", FreezePeerSources);
            Case("inline freeze", delegate { FreezeSingle(false); });
            Case("deferred freeze", delegate { FreezeSingle(true); });
            Case("native freeze lifecycle", FreezeStackAndLifecycle);
            Case("native resistance", FreezeResistance);
            Case("probability and status list", FreezeProbabilityAndStatuses);
            Case("zero delayed and direct", FreezeZeroDelayedAndDirect);
            foreach (bool lethal in new[] { false, true }) foreach (bool deferred in new[] { false, true })
            {
                bool currentLethal = lethal, currentDeferred = deferred;
                Case("beam " + lethal + "/" + deferred, delegate { FreezeBeam(currentLethal, currentDeferred); });
            }
            Case("passive beam sources", FreezePassiveBeam);
#if DIRECT_GUN_TESTS
            foreach (bool charm in new[] { false, true }) foreach (bool deferred in new[] { false, true })
                Case("ordinary direct gun " + charm + "/" + deferred, delegate { DirectGunHit(charm, deferred); });
            Case("ordinary direct gun edges", DirectGunEdges);
#endif
            Case("projectile transmog inline", delegate { ProjectileTransmogHit(false); });
            Case("projectile transmog deferred", delegate { ProjectileTransmogHit(true); });
            Case("projectile transmog edges", ProjectileTransmogEdges);
            Case("projectile transmog after accepted modifier", delegate { ProjectileTransmogMixed(false); });
            Case("projectile transmog after rejected modifier", delegate { ProjectileTransmogMixed(true); });
            Case("ordinary mixed order", delegate { FreezeDevolverOrder(false); });
            Case("beam mixed order", delegate { FreezeDevolverOrder(true); });
            Case("host native", FreezeHostLocal);
            Case("freeze runtime ownership", FreezeRuntimeOwnership);
            Console.WriteLine("FREEZE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
public static class FreezeEntry
{
    public static int Main(string[] arguments)
    {
        string core = arguments[0];
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string dependency = Path.Combine(core, new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(dependency) ? Assembly.LoadFrom(dependency) : null;
        };
        try { return EtgMultiplayer.EtgMultiplayerPlugin.RunFreezeTests(); }
        catch (Exception error) { Console.WriteLine("FIXTURE-ERROR " + error); return 2; }
    }
}
