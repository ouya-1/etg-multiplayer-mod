using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public class Object
    {
        public string name;
        public bool destroyRequested;
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null); }
        public int GetInstanceID() { return RuntimeHelpers.GetHashCode(this); }
        public static void Destroy(Object value) { value.destroyRequested = true; }
    }
    public class GameObject : Object
    {
        public readonly List<Component> components = new List<Component>();
        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T(); component.gameObject = this; components.Add(component); return component;
        }
        public T GetComponent<T>() where T : class
        {
            foreach (Component component in components) if (component is T) return component as T;
            return null;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class MonoBehaviour : Component { }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public IntVector2 ToIntVector2(VectorConversions conversion) { return new IntVector2(); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return new Vector3(); } }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public static class Mathf
    {
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
    }
    public static class Time { public static float unscaledTime; }
    public sealed class WaitForSeconds { public float seconds; public WaitForSeconds(float value) { seconds = value; } }
    public static class Random
    {
        public static float sample;
        public static int choice;
        public static int draws;
        public static float value { get { draws++; return sample; } }
        public static int Range(int minimum, int maximum) { return minimum + choice % (maximum - minimum); }
    }
}
namespace Dungeonator { public sealed class RoomHandler { public string GetRoomName() { return "fixture-room"; } } }
public struct IntVector2 { }
public enum VectorConversions { Floor }
public sealed class EnemyIdentifierAttribute : Attribute { }
public sealed class AnimatorBoundary
{
    public bool invulnerable;
    public bool QueryInvulnerabilityFrame() { return invulnerable; }
    public bool QueryPreviousInvulnerabilityFrame(int frame) { return false; }
}
public class BraveBehaviour : MonoBehaviour
{
    public HealthHaver healthHaver;
    public SpeculativeRigidbody specRigidbody;
    public AnimatorBoundary spriteAnimator = new AnimatorBoundary();
    public BehaviorSpeculator behaviorSpeculator;
    public bool StealthDeath;
    public Vector2 CenterPosition { get { return new Vector2(2, 3); } }
}
public sealed class BehaviorSpeculator : UnityEngine.Object
{
    public void InterruptAndDisable() { }
    public void Stun(float duration, bool createVFX = true) { }
}
public class GameActor : BraveBehaviour
{
    public string ActorName = "enemy";
    public KnockbackDoer knockbackDoer;
    public void ApplyEffect(object effect, float duration = -1f, Projectile source = null) { }
}
public sealed class GameActorFreezeEffect { }
public class PassiveItem { }
public sealed class BulletStatusEffectItem : PassiveItem { public bool AppliesFreeze, AppliesDamageOverTime, AppliesFire; }
public sealed class ChaosBulletsItem : PassiveItem { public float FreezeModifierWeight, PoisonModifierWeight, BurnModifierWeight; }
public partial class AIActor : GameActor
{
    public bool IsNormalEnemy = true, IsHarmlessEnemy, IsMimicEnemy, IsGone, HasBeenEngaged = true;
    public bool IsTransmogrified, IsBlackPhantom, HitByEnemyBullets, HasDamagedPlayer, HasOverrideDodgeRollDeath;
    public string OverrideDodgeRollDeath, EnemyGuid;
    public RoomHandler parentRoom;
    public RoomHandler ParentRoom { get { return parentRoom; } }
    public int rewards;
    public readonly List<string> transformAttempts = new List<string>();
    public static readonly List<AIActor> spawned = new List<AIActor>();
    public static Action beforeSpawn;
    public static AIActor Spawn(AIActor prefab, IntVector2 position, RoomHandler room, bool correctForWalls)
    {
        if (beforeSpawn != null) beforeSpawn();
        AIActor actor = Create(prefab.EnemyGuid, 30, room != null); actor.ActorName = prefab.ActorName;
        spawned.Add(actor); return actor;
    }
    public static AIActor Create(string guid, float health, bool authority)
    {
        GameObject root = new GameObject();
        AIActor actor = root.AddComponent<AIActor>(); actor.EnemyGuid = guid; actor.ActorName = guid;
        actor.healthHaver = root.AddComponent<HealthHaver>(); actor.healthHaver.gameActor = actor;
        actor.healthHaver.currentHealth = health;
        actor.specRigidbody = root.AddComponent<SpeculativeRigidbody>(); actor.specRigidbody.aiActor = actor;
        actor.specRigidbody.PixelColliders.Add(new PixelCollider());
        actor.parentRoom = authority ? new RoomHandler() : null;
        return actor;
    }
    private void HandleRewards() { rewards++; }
}
public sealed class PlayerController : GameActor
{
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public PlayerStats stats = new PlayerStats();
    public RollStats rollStats = new RollStats();
    public Action<Projectile, PlayerController> OnHitByProjectile;
}
public sealed class RollStats { public int additionalInvulnerabilityFrames; }
public sealed class PlayerStats
{
    public enum StatType { DamageToBosses }
    public float GetStatValue(StatType type) { return 1f; }
}
public sealed class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
    public float[] PierceDamageScaling = new float[] { 1f };
}
public sealed class PixelCollider { }
public sealed class ExplodeOnDeath : Component { }
public sealed class SpeculativeRigidbody : Component
{
    public AIActor aiActor;
    public HealthHaver healthHaver { get { return aiActor.healthHaver; } }
    public GameActor gameActor { get { return aiActor; } }
    public AnimatorBoundary spriteAnimator { get { return healthHaver.spriteAnimator; } }
    public bool enabled = true, CollideWithOthers = true, ReflectProjectiles;
    public Vector2 Velocity = new Vector2(3, 4);
    public readonly List<PixelCollider> PixelColliders = new List<PixelCollider>();
    public readonly List<IEnumerator> delayed = new List<IEnumerator>();
    public void StartCoroutine(IEnumerator routine) { routine.MoveNext(); delayed.Add(routine); }
    public void ResumeDelayed() { foreach (IEnumerator routine in delayed) while (routine.MoveNext()) { } delayed.Clear(); }
}
[Flags] public enum CoreDamageTypes { None = 0, Fire = 4 }
public enum DamageCategory { Normal, DoT, Collision, BlackBullet, Unstoppable }
public sealed class DamageCall
{
    public float damage;
    public string source;
    public DamageCategory category;
}
public partial class HealthHaver : BraveBehaviour
{
    public GameActor gameActor;
    public AIActor aiActor { get { return gameActor as AIActor; } }
    public float currentHealth = 30;
    public bool IsBoss, vulnerable = true, isPlayerCharacter, SuppressDeathSounds;
    public PlayerController m_player;
    public string overrideDeathAnimation;
    public readonly List<DamageCall> calls = new List<DamageCall>();
    public bool IsDead { get { return currentHealth <= 0; } }
    public float GetCurrentHealth() { return currentHealth; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ApplyDamage(float damage, Vector2 direction, string sourceName, CoreDamageTypes damageTypes = CoreDamageTypes.None,
        DamageCategory damageCategory = DamageCategory.Normal, bool ignoreInvulnerabilityFrames = false,
        PixelCollider hitPixelCollider = null, bool ignoreDamageCaps = false)
    {
        calls.Add(new DamageCall { damage = damage, source = sourceName, category = damageCategory });
        if (!IsVulnerable) return;
        currentHealth = Math.Max(0f, currentHealth - damage);
        if (IsDead) IsVulnerable = false;
    }
}
public sealed class KnockbackDoer : UnityEngine.Object { public void ApplyKnockback(Vector2 direction, float force) { } }
public sealed class PunchoutGunController { }
public sealed class ProjectileData { public float damage = 6; public const float FixedFallbackDamageToEnemies = 6; }
public partial class Projectile : BraveBehaviour
{
    public GameActor Owner;
    public string OwnerName { get { return Owner.ActorName; } }
    public ProjectileData baseData = new ProjectileData();
    public float ModifiedDamage { get { return baseData.damage; } }
    public Action<Projectile, SpeculativeRigidbody, bool> OnHitEnemy;
    public Action<Projectile, SpeculativeRigidbody> OnWillKillEnemy;
    public Action collisionTail;
    public static bool s_delayPlayerDamage;
    public bool m_hasPierced, DelayedDamageToExploders, IsBlackBullet, ignoreDamageCaps;
    public int m_healthHaverHitCount;
    public float BossDamageMultiplier = 1, BlackPhantomDamageMultiplier = 1;
    public CoreDamageTypes damageTypes = CoreDamageTypes.Fire;
    public bool AppliesPoison, AppliesSpeedModifier, AppliesCharm, AppliesFreeze, AppliesCheese, AppliesBleed, AppliesFire, AppliesStun;
    public float PoisonApplyChance, SpeedApplyChance, CharmApplyChance, FreezeApplyChance, CheeseApplyChance, BleedApplyChance, FireApplyChance, StunApplyChance, AppliedStunDuration;
    public object healthEffect, speedEffect, charmEffect, freezeEffect, cheeseEffect, bleedEffect, fireEffect;
    public List<object> statusEffectsToApply = new List<object>();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void OnRigidbodyCollision(SpeculativeRigidbody body)
    {
        Dispatch(body);
        if (collisionTail != null) collisionTail();
    }
    public void Dispatch(SpeculativeRigidbody body)
    {
        bool killed;
        HandleDamage(body, body.PixelColliders[0], out killed, body.gameActor as PlayerController);
        if (OnHitEnemy != null) OnHitEnemy(this, body, killed);
    }
}
public sealed class BasicBeamController
{
    public Projectile projectile;
    public readonly List<SpeculativeRigidbody> targets = new List<SpeculativeRigidbody>();
    public Action tail;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void FrameUpdate()
    {
        foreach (SpeculativeRigidbody body in targets) projectile.Dispatch(body);
        if (tail != null) tail();
    }
}
public static class EnemyDatabase
{
    public static readonly Dictionary<string, AIActor> prefabs = new Dictionary<string, AIActor>();
    public static AIActor GetOrLoadByGuid(string guid) { return prefabs[guid]; }
}
public static class ResourceCache { public static object Acquire(string path) { return new GameObject(); } }
public static class SpawnManager { public static void SpawnVFX(GameObject effect, Vector2 position, Quaternion rotation) { } }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject owner) { } }
public static class StringTableManager { public static string GetEnemiesString(string key) { return key; } }

namespace EtgMultiplayer
{
    public struct PeerHandle { }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private PunchoutGunController punchoutDamageController;
        private bool IsClient, hosting, sessionStarted = true, settlementPending, settlementFinalized, CheckpointLocalBlocked;
        private bool statsRetiredDirty;
        private uint sessionEpoch = 1;
        private int myFloor = 2, hostFloorCounter = 2;
        private byte mySlot = 1;
        private PeerHandle manualPeer;
        private const int MaxPeers = 3;
        private const string MineCartCrushSource = "Minecart Damage";
        private sealed class Peer { public byte assignedSlot = 1; }
        private sealed class EnemyState
        {
            public AIActor actor;
            public int floor = 2;
            public bool deathObserved, roomDeathRecorded;
            public Guid deathParticipant;
        }
        private sealed class PlayerDamageObservation { }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly System.Diagnostics.Stopwatch profileClock = System.Diagnostics.Stopwatch.StartNew();
        private readonly List<byte[]> sent = new List<byte[]>(), acks = new List<byte[]>();
        private Action onSend;
        private bool BeforePlayerDamage(HealthHaver health, ref object observation) { return health.gameActor is PlayerController; }
        private void AfterPlayerDamage(HealthHaver health, PlayerDamageObservation observation) { }
        private bool IsGhostDamage(HealthHaver health, string source) { return false; }
        private int SessionPlayerCount() { return 2; }
        private bool LocalCartCrushDamage(HealthHaver health) { return false; }
        private int EnvironmentAttributionSlot() { return -1; }
        private Guid ParticipantForSlot(int slot) { return new Guid(slot + 1, 0, 0, new byte[8]); }
        private PlayerRunStats GetRunStats(int slot)
        {
            PlayerRunStats stats;
            if (!runStats.TryGetValue(slot, out stats))
            {
                stats = new PlayerRunStats { participantId = ParticipantForSlot(slot), slot = slot };
                runStats.Add(slot, stats);
            }
            return stats;
        }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private byte[] WrapWorldPacket(byte[] packet) { return packet; }
        private void SendTo(byte[] packet, PeerHandle peer) { if (onSend != null) onSend(); sent.Add((byte[])packet.Clone()); }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { acks.Add((byte[])packet.Clone()); }
        private static double ProfileSeconds(long ticks) { return (double)ticks / System.Diagnostics.Stopwatch.Frequency; }
        private void ProfileCombatHit(double apply, double index) { }
        private void PerfDeferredWork(double elapsed, string name) { }
        private void PerfBusinessApplied(float receivedAt, string name) { }
        private void BroadcastRunStats() { }
        private void TickReplicaVisualStack(float delta) { }
        private void LogBoth(string text) { }
        private void InstallPunchoutStarHooks(Harmony harmony) { }
        private void InstallRollDamageHooks(Harmony harmony) { }

        private const string Low = "11111111111111111111111111111111";
        private const string Middle = "22222222222222222222222222222222";
        private const string High = "33333333333333333333333333333333";
        private const string Other = "44444444444444444444444444444444";
        private static int checks, failures;
        private sealed class Pair
        {
            public EtgMultiplayerPlugin client, host;
            public AIActor replica, authority;
            public Projectile projectile;
            public DevolverModifier modifier;
            public Peer peer = new Peer();
        }
        private static void Check(bool condition, string label)
        {
            checks++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
            if (!condition) failures++;
        }
        private static void Case(string label, Action action)
        {
            Console.WriteLine("CASE " + label);
            try { action(); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL case " + label + ": " + error); }
        }
        private static Pair Fresh(bool modifier)
        {
            Time.unscaledTime = 0;
            UnityEngine.Random.sample = 0; UnityEngine.Random.choice = 0; UnityEngine.Random.draws = 0;
            AIActor.spawned.Clear(); AIActor.beforeSpawn = null;
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController { ActorName = "primaryplayer" } };
            EnemyDatabase.prefabs.Clear();
            foreach (string guid in new[] { Low, Middle, High, Other }) EnemyDatabase.prefabs.Add(guid, AIActor.Create(guid, 30, true));
            Pair pair = new Pair { client = new EtgMultiplayerPlugin { IsClient = true }, host = new EtgMultiplayerPlugin { hosting = true } };
            pair.replica = AIActor.Create(High, 30, false); pair.authority = AIActor.Create(High, 30, true);
            pair.client.enemyStates.Add(0, new EnemyState { actor = pair.replica });
            pair.host.enemyStates.Add(0, new EnemyState { actor = pair.authority });
            GameObject root = new GameObject();
            pair.projectile = root.AddComponent<Projectile>(); pair.projectile.Owner = GameManager.Instance.PrimaryPlayer;
            pair.projectile.specRigidbody = root.AddComponent<SpeculativeRigidbody>();
            if (modifier) pair.modifier = AddModifier(pair.projectile, Low, Middle, High);
            Instance = pair.client;
            return pair;
        }
        private static DevolverModifier AddModifier(Projectile projectile, params string[] tiers)
        {
            DevolverModifier modifier = projectile.gameObject.AddComponent<DevolverModifier>();
            modifier.chanceToDevolve = 0.5f;
            foreach (string guid in tiers) modifier.DevolverHierarchy.Add(new DevolverTier { tierGuids = new List<string> { guid } });
            AccessTools.Method(typeof(DevolverModifier), "Start").Invoke(modifier, null);
            return modifier;
        }
        public static void ObserveTransform(AIActor __instance, AIActor EnemyPrefab)
        {
            __instance.transformAttempts.Add(EnemyPrefab.EnemyGuid);
        }
        private static byte[] Shoot(Pair pair)
        {
            Instance = pair.client;
            pair.projectile.OnRigidbodyCollision(pair.replica.specRigidbody);
            return pair.client.sent.Count == 0 ? new byte[32] : pair.client.sent[0];
        }
        private static void Receive(Pair pair, byte[] packet, bool deferred)
        {
            Instance = pair.host;
            if (!IsCompletePacket(packet)) throw new InvalidOperationException("Mod packet admission rejected generated request");
            pair.host.hostHitBudget = deferred ? 0 : 8;
            pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
            if (deferred)
            {
                pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
                Check(pair.host.deferredHostHitCount == 1 && pair.host.acks.Count == 0 && pair.authority.healthHaver.calls.Count == 0,
                    "deferred duplicate stays queued without premature ACK or damage");
                pair.host.DrainDeferredHostHits(1);
            }
        }
        private static int DirectCalls(HealthHaver health)
        {
            int count = 0; foreach (DamageCall call in health.calls) if (call.source != "Erasure") count++; return count;
        }
        private static void Ack(Pair pair, float damage, float remaining)
        {
            byte[] ack = pair.host.acks[pair.host.acks.Count - 1];
            Check(ack[4] == 0x21 && BitConverter.ToSingle(ack, 12) == damage && BitConverter.ToSingle(ack, 16) == remaining,
                "ACK retains direct damage and pre-erasure remaining");
            Check(BitConverter.ToUInt16(ack, 20) == 0 && BitConverter.ToUInt32(ack, 8) == 1, "ACK retains ID zero and request sequence");
            Instance = pair.client; pair.client.HandleEnemyHitAck(ack);
            Check(pair.client.pendingEnemyHits.Count == 0, "actual ACK handler retires pending request");
        }
        private static void Stats(EtgMultiplayerPlugin plugin, int slot, double damage, int kills)
        {
            PlayerRunStats stats = plugin.GetRunStats(slot);
            RoomLedgerEntry room = plugin.RoomLedgerFor("fixture-room");
            RoomLedgerShare share = RoomShareFor(stats, "fixture-room");
            Check(stats.damageDealt == damage && room.damage == damage && share.damage == damage,
                "player and room damage exclude native erasure");
            Check(stats.kills == kills && room.kills == kills && share.kills == kills, "actual death and room credit occur once for requester");
            Check(plugin.worldUnknownDamage == 0, "Devolver creates no unattributed erasure damage");
        }
        private static void Nonlethal(bool deferred)
        {
            Pair pair = Fresh(true);
            bool callbackComplete = false, bodyComplete = false, allSendsAfter = true;
            pair.projectile.OnHitEnemy += delegate { callbackComplete = true; };
            pair.projectile.collisionTail = delegate { bodyComplete = true; };
            pair.client.onSend = delegate { allSendsAfter &= callbackComplete && bodyComplete; };
            byte[] packet = Shoot(pair);
            Check(allSendsAfter, "first send follows complete native callback list");
            Check(pair.client.sent.Count == 1 && packet.Length == 48 && (packet[6] & 0xFC) == 0x28 && ReadDevolverTargets(packet)[0] == Middle,
                "first request carries selected native target");
            Check(BitConverter.ToUInt16(packet, 8) == 0 && BitConverter.ToSingle(packet, 16) == 6 && BitConverter.ToUInt16(packet, 10) == 0,
                "legacy header preserves ID zero damage and collider");
            Check(pair.replica.healthHaver.currentHealth == 30 && pair.replica.rewards == 0 && AIActor.spawned.Count == 0,
                "client callback neither damages nor spawns enemy");
            Instance = pair.client; Time.unscaledTime = 0.2f; pair.client.TickCombat(0.2f);
            Check(pair.client.sent.Count == 2 && BitConverter.ToUInt32(pair.client.sent[1], 12) == 1 &&
                ReadDevolverTargets(pair.client.sent[1])[0] == Middle, "real retry retains combined outcome and sequence");
            Receive(pair, packet, deferred);
            Check(AIActor.spawned.Count == 1 && AIActor.spawned[0].EnemyGuid == Middle,
                deferred ? "deferred request transforms once" : "inline request transforms once");
            Check(pair.authority.rewards == 1 && pair.authority.gameObject.destroyRequested && AIActor.spawned[0].IsTransmogrified,
                "native Transmogrify calls reward spawn and erasure once");
            Check(DirectCalls(pair.authority.healthHaver) == 1 && pair.authority.healthHaver.calls.Count == 2 &&
                pair.authority.healthHaver.calls[1].damage == 10000000f && pair.authority.healthHaver.calls[1].category == DamageCategory.Unstoppable,
                "native erasure executes separate real ApplyDamage callback");
            Stats(pair.host, 1, 6, 1);
            Instance = pair.host; pair.host.HandleEnemyHit(pair.client.sent[1], new PeerHandle(), pair.peer);
            Check(pair.authority.rewards == 1 && AIActor.spawned.Count == 1 && pair.authority.healthHaver.calls.Count == 2,
                "retry after completion repeats only cached ACK");
            Check(pair.host.devolvingHealth == null && pair.host.applyingEffectAttributionSlot == -1 && pair.host.applyingHitSlot == -1,
                "remote attribution and health scope restored");
            Ack(pair, 6, 24);
        }
        private static void Lethal(bool deferred)
        {
            Pair pair = Fresh(true); pair.projectile.baseData.damage = 40;
            byte[] packet = Shoot(pair); Receive(pair, packet, deferred);
            Check(pair.authority.healthHaver.IsDead && AIActor.spawned.Count == 0 && pair.authority.transformAttempts.Count == 0,
                "lethal direct hit never transforms");
            Check(DirectCalls(pair.authority.healthHaver) == 1 && pair.authority.rewards == 0, "lethal request has no Devolver reward or erasure");
            Stats(pair.host, 1, 30, 1); Ack(pair, 30, 0);
        }
        private static void Zero(bool deferred)
        {
            Pair pair = Fresh(true); pair.projectile.baseData.damage = 0;
            byte[] packet = Shoot(pair);
            Check(packet.Length == 48 && BitConverter.ToSingle(packet, 16) == 0, "zero damage callback sends explicit effect target");
            Receive(pair, packet, deferred);
            Check(DirectCalls(pair.authority.healthHaver) == 0, "zero damage effect makes no direct ApplyDamage call");
            Check(pair.authority.rewards == 1 && AIActor.spawned.Count == 1, "zero damage effect executes native replacement once");
            Stats(pair.host, 1, 0, 1); Ack(pair, 0, 30);
        }
        private static void CallbackChoices()
        {
            foreach (string mode in new[] { "probability", "lowest", "ignore", "boss", "harmless", "not-normal", "ordinary" })
            {
                Pair pair = Fresh(mode != "ordinary");
                if (mode == "probability") UnityEngine.Random.sample = 0.75f;
                if (mode == "lowest") pair.replica.EnemyGuid = Low;
                if (mode == "ignore") pair.modifier.EnemyGuidsToIgnore.Add(High);
                if (mode == "boss") pair.replica.healthHaver.IsBoss = pair.authority.healthHaver.IsBoss = true;
                if (mode == "harmless") pair.replica.IsHarmlessEnemy = true;
                if (mode == "not-normal") pair.replica.IsNormalEnemy = false;
                byte[] packet = Shoot(pair);
                Check(packet.Length == 32 && packet[6] == 0 && pair.client.sent.Count == 1, mode + " keeps ordinary damage without target");
                Receive(pair, packet, false);
                Check(pair.authority.healthHaver.currentHealth == 24 && AIActor.spawned.Count == 0, mode + " host preserves ordinary damage");
            }
            Pair unknown = Fresh(true); unknown.replica.EnemyGuid = Other;
            Check(ReadDevolverTargets(Shoot(unknown))[0] == High, "unknown enemy selects highest tier");
            Pair choice = Fresh(true); choice.modifier.DevolverHierarchy[1].tierGuids.Add(Other); UnityEngine.Random.choice = 1;
            Check(ReadDevolverTargets(Shoot(choice))[0] == Other, "native random selects actual GUID within tier");
            foreach (string mode in new[] { "mimic", "animation", "vulnerable" })
            {
                Pair pair = Fresh(true);
                if (mode == "mimic") pair.replica.IsMimicEnemy = pair.authority.IsMimicEnemy = true;
                if (mode == "animation") pair.replica.healthHaver.spriteAnimator.invulnerable = pair.authority.healthHaver.spriteAnimator.invulnerable = true;
                if (mode == "vulnerable") pair.replica.healthHaver.IsVulnerable = pair.authority.healthHaver.IsVulnerable = false;
                byte[] packet = Shoot(pair);
                Check(packet.Length == 48 && ReadDevolverTargets(packet)[0] == Middle, mode + " callback may select target");
                Receive(pair, packet, false);
                Check(AIActor.spawned.Count == 0 && pair.authority.rewards == 0 && pair.authority.transformAttempts.Count == 1,
                    mode + " native Transmogrify rejects selected target");
                if (mode == "animation") Check(!pair.authority.healthHaver.IsVulnerable && DirectCalls(pair.authority.healthHaver) == 0,
                    "real IsVulnerable getter rejects animation immunity and effect-only request stays zero damage");
            }
        }
        private static void Delayed()
        {
            Pair pair = Fresh(true); pair.projectile.DelayedDamageToExploders = true; pair.projectile.baseData.damage = 40;
            pair.replica.gameObject.AddComponent<ExplodeOnDeath>();
            byte[] effect = Shoot(pair);
            Check(pair.replica.specRigidbody.delayed.Count == 1 && effect.Length == 48 && BitConverter.ToSingle(effect, 16) == 0,
                "delayed exploder sends effect before native damage coroutine resumes");
            Receive(pair, effect, false);
            Check(AIActor.spawned.Count == 1 && DirectCalls(pair.authority.healthHaver) == 0, "delayed effect transforms before delayed lethal damage");
            Instance = pair.client; pair.replica.specRigidbody.ResumeDelayed();
            byte[] damage = pair.client.sent[pair.client.sent.Count - 1];
            Check(damage.Length == 32 && BitConverter.ToSingle(damage, 16) == 40 && BitConverter.ToUInt32(damage, 12) == 2,
                "real delayed iterator emits separate later ordinary damage request");
            Instance = pair.host; pair.host.HandleEnemyHit(damage, new PeerHandle(), pair.peer);
            Check(AIActor.spawned.Count == 1 && pair.authority.rewards == 1 && pair.authority.healthHaver.calls.Count == 1,
                "late damage cannot replace or reward erased enemy twice");
            Stats(pair.host, 1, 0, 1);
        }
        private static void MultipleTargets(bool beam)
        {
            Pair pair = Fresh(true);
            AIActor replicaSecond = AIActor.Create(High, 30, false), hostSecond = AIActor.Create(High, 30, true);
            pair.replica.healthHaver.currentHealth = pair.authority.healthHaver.currentHealth = 5;
            pair.client.enemyStates.Add(7, new EnemyState { actor = replicaSecond });
            pair.host.enemyStates.Add(7, new EnemyState { actor = hostSecond });
            bool finished = false, lateSend = true;
            pair.client.onSend = delegate { if (beam) lateSend &= finished; };
            if (beam)
            {
                BasicBeamController controller = new BasicBeamController { projectile = pair.projectile, tail = delegate { finished = true; } };
                controller.targets.Add(pair.replica.specRigidbody); controller.targets.Add(replicaSecond.specRigidbody); controller.FrameUpdate();
            }
            else
            {
                pair.projectile.OnRigidbodyCollision(pair.replica.specRigidbody);
                pair.projectile.OnRigidbodyCollision(replicaSecond.specRigidbody);
            }
            Check(pair.client.sent.Count == 2 && lateSend, beam ? "beam batches all targets through finalizer" : "same projectile queues independent enemy contacts");
            Check(BitConverter.ToUInt16(pair.client.sent[0], 8) == 0 && BitConverter.ToUInt16(pair.client.sent[1], 8) == 7,
                "multi-enemy requests retain native traversal order");
            Instance = pair.host; pair.host.hostHitBudget = 0;
            foreach (byte[] packet in pair.client.sent) pair.host.HandleEnemyHit(packet, new PeerHandle(), pair.peer);
            pair.host.DrainDeferredHostHits(2);
            Check(pair.authority.healthHaver.IsDead && pair.authority.transformAttempts.Count == 0 && hostSecond.rewards == 1 && AIActor.spawned.Count == 1,
                beam ? "beam lethal A and nonlethal B remain separate" : "same projectile lethal A does not suppress nonlethal B");
            Stats(pair.host, 1, 11, 2);
        }
        private static void MultipleModifiers()
        {
            foreach (bool sameName in new[] { false, true })
            {
                Pair pair = Fresh(true); AddModifier(pair.projectile, Other, High);
                if (sameName)
                {
                    pair.authority.IsTransmogrified = true;
                    pair.authority.ActorName = EnemyDatabase.prefabs[Middle].ActorName;
                }
                byte[] packet = Shoot(pair);
                string[] targets = ReadDevolverTargets(packet);
                Check(packet.Length == 64 && targets.Length == 2 && targets[0] == Middle && targets[1] == Other,
                    "multiple native modifiers retain ordered GUID list");
                Receive(pair, packet, true);
                Check(pair.authority.transformAttempts.Count == 2 && pair.authority.transformAttempts[0] == Middle && pair.authority.transformAttempts[1] == Other,
                    "host attempts every target in native order");
                Check(AIActor.spawned.Count == 1 && AIActor.spawned[0].EnemyGuid == (sameName ? Other : Middle) && pair.authority.rewards == 1,
                    sameName ? "same-name rejection still tries next native target" : "erasure vulnerability prevents second replacement");
            }
        }
        private static void Exceptions()
        {
            Pair pair = Fresh(true);
            pair.projectile.OnHitEnemy += delegate { throw new InvalidOperationException("fixture callback failure"); };
            bool threw = false;
            try { pair.projectile.OnRigidbodyCollision(pair.replica.specRigidbody); }
            catch (InvalidOperationException) { threw = true; }
            Check(threw && pair.client.devolverScope == null, "exception finalizer restores previous scope");
            Check(pair.client.sent.Count == 1 && pair.client.sent[0].Length == 48, "exception finalizer sends already captured complete outcome once");
            Pair nested = Fresh(true);
            GameObject root = new GameObject(); Projectile inner = root.AddComponent<Projectile>();
            inner.Owner = GameManager.Instance.PrimaryPlayer; inner.specRigidbody = root.AddComponent<SpeculativeRigidbody>();
            AddModifier(inner, Low, Middle, High);
            inner.OnHitEnemy += delegate { throw new InvalidOperationException("nested"); };
            bool restored = false;
            nested.projectile.collisionTail = delegate {
                DevolverScope outer = nested.client.devolverScope;
                try { inner.OnRigidbodyCollision(nested.replica.specRigidbody); } catch (InvalidOperationException) { }
                restored = ReferenceEquals(outer, nested.client.devolverScope);
            };
            Shoot(nested);
            Check(restored && nested.client.devolverScope == null, "nested collision exception restores outer then empty scope");
            Pair host = Fresh(true); byte[] packet = Shoot(host);
            AIActor.beforeSpawn = delegate { throw new InvalidOperationException("spawn boundary"); };
            bool spawnThrew = false;
            try { Receive(host, packet, false); } catch (InvalidOperationException) { spawnThrew = true; }
            Check(spawnThrew && host.host.devolvingHealth == null && host.host.applyingEffectAttributionSlot == -1,
                "native transform exception restores attribution context");
            AIActor.beforeSpawn = null;
        }
        private static void HostLocal()
        {
            Pair pair = Fresh(true); Instance = pair.host;
            pair.projectile.OnRigidbodyCollision(pair.authority.specRigidbody);
            Check(pair.host.sent.Count == 0 && pair.host.devolverScope == null && AIActor.spawned.Count == 1 && pair.authority.rewards == 1,
                "host local transform clears scope after callback and sends no packet");
            Stats(pair.host, 0, 6, 1);
            Check(pair.authority.healthHaver.calls.Count == 2 && pair.host.devolvingHealth == null && pair.host.applyingEffectAttributionSlot == -1,
                "host local erasure restores precise attribution context");
            Pair lethal = Fresh(true); Instance = lethal.host; lethal.projectile.baseData.damage = 40;
            lethal.projectile.OnRigidbodyCollision(lethal.authority.specRigidbody);
            Check(AIActor.spawned.Count == 0 && UnityEngine.Random.draws == 0, "native killing blow returns before random or transform");
            Pair ordinary = Fresh(false); Instance = ordinary.host;
            ordinary.authority.EraseFromExistence();
            Check(ordinary.host.worldUnknownDamage == 30 && ordinary.host.RoomLedgerFor("fixture-room").damage == 30,
                "unrelated erasure keeps existing ordinary damage accounting");
        }
        private static byte[] Shape(int length, byte flags)
        {
            byte[] packet = new byte[length];
            if (length >= 8) { Array.Copy(BitConverter.GetBytes(Magic), packet, 4); packet[4] = 0x20; packet[6] = flags; }
            return packet;
        }
        private static void PacketShapes()
        {
            Check(new Version(PluginVersion).Minor == WireProtocol.CompatibilityRevision && WireProtocol.Revision == 255,
                "plugin version matches compatibility and wire255 retained");
            Check(!IsCompletePacket(null) && !IsCompletePacket(new byte[7]), "actual Mod initial packet boundary rejects truncation");
            byte[] badMagic = Shape(48, 0x28); badMagic[0] = 0;
            Check(!IsCompletePacket(badMagic), "actual Mod initial packet boundary rejects wrong magic");
            foreach (int length in new[] { 32, 33, 47, 49, 63, 1168 })
                Check(!IsCompletePacket(Shape(length, 0x28)), "actual Mod Devolver section rejects length " + length);
            foreach (int length in new[] { 48, 64, 1152 }) foreach (byte flags in new byte[] { 0x28, 0x29, 0x2A, 0x2B })
                Check(IsCompletePacket(Shape(length, flags)), "actual Mod Devolver section accepts length " + length + " flags " + flags);
            Check(IsCompletePacket(Shape(32, 0)) && !IsCompletePacket(Shape(31, 0)), "actual Mod keeps ordinary 32 byte header");
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int Run()
        {
            Harmony harmony = new Harmony("etgm.devolver.offline");
            new EtgMultiplayerPlugin().InstallCombatHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(AIActor), "Transmogrify"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveTransform"));
            Case("packet shape", PacketShapes);
            foreach (bool deferred in new[] { false, true })
            {
                bool current = deferred;
                Case("nonlethal " + current, delegate { Nonlethal(current); });
                Case("lethal " + current, delegate { Lethal(current); });
                Case("zero " + current, delegate { Zero(current); });
            }
            Case("native selection and eligibility", CallbackChoices);
            Case("delayed damage", Delayed);
            Case("beam multi enemy", delegate { MultipleTargets(true); });
            Case("same projectile multi enemy", delegate { MultipleTargets(false); });
            Case("ordered native callbacks", MultipleModifiers);
            Case("scope exceptions", Exceptions);
            Case("host native path", HostLocal);
            Console.WriteLine("DEVOLVER checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
        public static int Main(string[] arguments)
        {
            string core = arguments[0];
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
                string dependency = Path.Combine(core, new AssemblyName(request.Name).Name + ".dll");
                return File.Exists(dependency) ? Assembly.LoadFrom(dependency) : null;
            };
            try { return Run(); }
            catch (Exception error) { Console.WriteLine("FIXTURE-ERROR " + error); return 2; }
        }
    }
}
