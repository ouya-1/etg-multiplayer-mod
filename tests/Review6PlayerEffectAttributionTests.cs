using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public struct Vector2 { public float x, y; }
    public enum CoreDamageTypes { None, Electric }
    public enum DamageCategory { Normal, Unstoppable }
    public sealed class PixelCollider { }
    public class GameActor { }
    public sealed class PlayerController : GameActor
    {
        public PlayerStats stats = new PlayerStats();
    }
    public sealed class PlayerStats
    {
        public enum StatType { DamageToBosses }
        public float GetStatValue(StatType type) { return 3f; }
    }
    public sealed class GameManager
    {
        public static bool HasInstance = true;
        public static GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    public sealed class Projectile { public GameActor Owner; }
    public sealed class ChainLightningModifier { public Projectile projectile; }
    public sealed class InstantProjectileEffectModifier { public Projectile projectile; }
    public static class Time { public static float unscaledTime = 10f; }
    public sealed class HealthHaver
    {
        public bool IsBoss, IsDead, throwOnDamage;
        public string overrideDeathAnimation;
        public float health = 100f, damage;
        public int calls;
        public string source;
        public Vector2 direction;
        public CoreDamageTypes damageTypes;
        public DamageCategory category;
        public bool ignoreFrames, ignoreCaps;
        public PixelCollider collider;
        public float GetCurrentHealth() { return health; }
        public void ApplyDamage(float amount, Vector2 hitDirection, string sourceName, CoreDamageTypes types,
            DamageCategory damageCategory, bool frames, PixelCollider pixelCollider, bool caps)
        {
            calls++;
            damage = amount;
            source = sourceName;
            direction = hitDirection;
            damageTypes = types;
            category = damageCategory;
            ignoreFrames = frames;
            ignoreCaps = caps;
            collider = pixelCollider;
            if (EtgMultiplayerPlugin.Instance != null && !EtgMultiplayerPlugin.Instance.Observe(this,
                amount, hitDirection, sourceName, types, damageCategory, frames, pixelCollider, caps)) return;
            if (throwOnDamage) throw new InvalidOperationException("native damage boundary");
            health -= amount;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private const int MaxPeers = 3;
        private const byte EnemyHitNativePlayerChainLightning = 8;
        private const byte EnemyHitNativePlayerInstantEffect = 0x20;
        private const byte EnemyHitNativePlayerRoll = 0x0C;
        private const byte EnemyHitNativePlayerFrozenRoll = 0x24;
        private const byte EnemyHitNativePlayerSword = 0x80;
        private const string MineCartCrushSource = "Minecart Damage";
        private bool hosting = true, IsClient, sessionStarted = true;
        private bool CheckpointLocalBlocked, settlementPending, settlementFinalized;
        private int mySlot = 1, myFloor = 2, hostFloorCounter = 2;
        private int applyingHitSlot = -1, applyingEffectAttributionSlot = -1;
        private int applyingEffectSlot = -1, effectCauseSlot = -1, environmentSlot = -1;
        private float effectCauseUntil;
        private int? healthEffectDamageSlot;
        private HealthHaver devolvingHealth;
        private readonly Guid participant = Guid.NewGuid();
        private sealed class EnemyState { public int floor = 2; }
        private readonly EnemyState enemy = new EnemyState();
        private object observation;
        private int queuedHits;
        private byte queuedFlags;
        private bool IsGhostDamage(HealthHaver health, string source) { return false; }
        private bool TryFindEnemy(HealthHaver health, out int id, out EnemyState state)
        { id = 7; state = enemy; return true; }
        private bool LocalCartCrushDamage(HealthHaver health) { return false; }
        private int SessionPlayerCount() { return 2; }
        private int EnvironmentAttributionSlot() { return environmentSlot; }
        private Guid ParticipantForSlot(int slot) { return participant; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void QueueEnemyHit(int id, EnemyState state, float damage, Vector2 direction,
            CoreDamageTypes types, DamageCategory category, bool frames, PixelCollider collider,
            bool caps, byte flags, float force)
        { queuedHits++; queuedFlags = flags; }

        __PRODUCT_MEMBERS__

        public bool Observe(HealthHaver health, float amount, Vector2 direction, string source,
            CoreDamageTypes types, DamageCategory category, bool frames, PixelCollider collider, bool caps)
        {
            observation = null;
            return BeforeEnemyDamage(health, amount, direction, source, types, category,
                frames, collider, caps, 0, ref observation);
        }

        private static int assertions, failures;
        private static void Check(bool condition, string name)
        {
            assertions++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static EtgMultiplayerPlugin Reset()
        {
            GameManager.HasInstance = true;
            GameManager.Instance = new GameManager();
            Instance = new EtgMultiplayerPlugin();
            return Instance;
        }
        private static void Apply(bool chain, HealthHaver health, Projectile projectile, PixelCollider collider)
        {
            Vector2 direction = new Vector2 { x = 2f, y = -3f };
            if (chain)
                ApplyPlayerChainLightningDamage(health, 7f, direction, "Chain Lightning",
                    CoreDamageTypes.Electric, DamageCategory.Unstoppable, true, collider, true,
                    new ChainLightningModifier { projectile = projectile });
            else
                ApplyPlayerInstantEffectDamage(health, 7f, direction, "projectile",
                    CoreDamageTypes.Electric, DamageCategory.Unstoppable, true, collider, true,
                    new InstantProjectileEffectModifier { projectile = projectile });
        }
        private static void HostCases(bool chain)
        {
            string name = chain ? "chain" : "instant";
            for (int cause = 0; cause < 4; cause++)
            {
                EtgMultiplayerPlugin plugin = Reset();
                if (cause == 1) plugin.applyingEffectSlot = 2;
                if (cause == 2) { plugin.effectCauseSlot = 2; plugin.effectCauseUntil = 20f; }
                if (cause == 3) plugin.environmentSlot = 2;
                HealthHaver health = new HealthHaver { IsBoss = true };
                PixelCollider collider = new PixelCollider();
                Apply(chain, health, new Projectile { Owner = GameManager.Instance.PrimaryPlayer }, collider);
                DamageObservation result = plugin.observation as DamageObservation;
                Check(result != null && result.slot == 0 && result.participantId == plugin.participant,
                    name + " host owner before cause " + cause);
                Check(health.calls == 1 && health.health == 93f && health.damage == 7f,
                    name + " exactly once, native boss damage unchanged " + cause);
                Check(health.source == (chain ? "Chain Lightning" : "projectile")
                    && health.direction.x == 2f && health.direction.y == -3f
                    && health.damageTypes == CoreDamageTypes.Electric
                    && health.category == DamageCategory.Unstoppable && health.ignoreFrames
                    && health.ignoreCaps && ReferenceEquals(health.collider, collider),
                    name + " native damage arguments unchanged " + cause);
                Check(plugin.applyingEffectAttributionSlot == -1, name + " context restored " + cause);
            }
            EtgMultiplayerPlugin nested = Reset();
            nested.applyingEffectAttributionSlot = 3;
            HealthHaver throwing = new HealthHaver { throwOnDamage = true };
            bool threw = false;
            try { Apply(chain, throwing, new Projectile { Owner = GameManager.Instance.PrimaryPlayer }, null); }
            catch (InvalidOperationException) { threw = true; }
            Check(threw && nested.applyingEffectAttributionSlot == 3, name + " restores previous scope on throw");
            Check(((DamageObservation)nested.observation).slot == 0, name + " local owner inside previous scope");
            nested.Observe(new HealthHaver(), 1f, new Vector2(), "world", CoreDamageTypes.None,
                DamageCategory.Normal, false, null, false);
            Check(((DamageObservation)nested.observation).slot == 3, name + " following damage retains old scope");
        }
        private static void ControlCases(bool chain)
        {
            string name = chain ? "chain" : "instant";
            foreach (int control in new[] { 0, 1, 2, 3 })
            {
                EtgMultiplayerPlugin plugin = Reset();
                plugin.effectCauseSlot = 2;
                plugin.effectCauseUntil = 20f;
                Projectile projectile = control == 0 ? null : new Projectile {
                    Owner = control == 1 ? (GameActor)new PlayerController()
                        : control == 2 ? new GameActor() : null
                };
                HealthHaver health = new HealthHaver();
                Apply(chain, health, projectile, null);
                Check(((DamageObservation)plugin.observation).slot == 2,
                    name + " foreign/missing owner preserves cause " + control);
            }
            EtgMultiplayerPlugin client = Reset();
            client.hosting = false;
            client.IsClient = true;
            HealthHaver replica = new HealthHaver();
            Apply(chain, replica, new Projectile { Owner = GameManager.Instance.PrimaryPlayer }, null);
            Check(client.queuedHits == 1 && client.queuedFlags == (chain ? 8 : 0x20)
                && replica.calls == 0 && replica.health == 100f, name + " client queues existing hit without native damage");
            EtgMultiplayerPlugin inactive = Reset();
            inactive.sessionStarted = false;
            inactive.applyingEffectAttributionSlot = 3;
            HealthHaver offline = new HealthHaver();
            Apply(chain, offline, new Projectile { Owner = GameManager.Instance.PrimaryPlayer }, null);
            Check(offline.calls == 1 && offline.health == 93f && inactive.applyingEffectAttributionSlot == 3,
                name + " inactive session preserves native damage and context");
            Reset();
            Instance = null;
            HealthHaver noPlugin = new HealthHaver();
            Apply(chain, noPlugin, new Projectile { Owner = GameManager.Instance.PrimaryPlayer }, null);
            Check(noPlugin.calls == 1 && noPlugin.health == 93f, name + " no plugin native control");
        }
        public static void Run()
        {
            foreach (bool chain in new[] { true, false }) { HostCases(chain); ControlCases(chain); }
            Console.WriteLine("PLAYER_EFFECT_ATTRIBUTION assertions=" + assertions + " failures=" + failures);
            if (failures != 0) throw new InvalidOperationException("Player effect attribution regression failed");
        }
    }
}
