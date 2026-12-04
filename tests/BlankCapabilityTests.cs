using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public partial class MonoBehaviour
    {
        public Coroutine StartCoroutine(IEnumerator routine)
        {
            if (this is SilencerInstance) SilencerInstance.wave = routine;
            return new Coroutine();
        }
    }
    public partial class Object
    {
        public static void Destroy(Object value, float delay) { Destroy(value); }
        public static T Instantiate<T>(T original, Vector3 position, Quaternion rotation) where T : Object { return original; }
    }
    public partial class Component { public bool isActiveAndEnabled { get { return enabled; } } }
    public partial struct Vector3
    {
        public IntVector2 IntXY(VectorConversions conversion) { return new IntVector2(); }
        public static implicit operator Vector2(Vector3 value) { return value.XY(); }
    }
    public static partial class Random
    {
        public static readonly Queue<float> samples = new Queue<float>();
        public static Vector2 insideUnitCircle { get { return new Vector2(1, 0); } }
    }
    public static partial class Mathf
    {
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int Min(int left, int right) { return Math.Min(left, right); }
        public static float Clamp(float value, float minimum, float maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static float Sqrt(float value) { return (float)Math.Sqrt(value); }
    }
    public struct Vector4 { public Vector4(float first, float second, float third, float fourth) { } }
    public sealed class Camera : Component { public Vector3 WorldToViewportPoint(Vector3 point) { return point; } }
    public sealed class Material : Object
    {
        public Material(object shader) { }
        public void SetVector(string name, Vector4 value) { }
        public void SetFloat(string name, float value) { }
    }
    public static class Debug { public static void Log(string message) { } public static void LogError(string message) { throw new Exception(message); } }
}
public sealed class KnockbackDoer : UnityEngine.Object
{
    public readonly List<float> forces = new List<float>();
    public void ApplyKnockback(Vector2 direction, float force) { forces.Add(force); }
}
public class Pixelator : MonoBehaviour
{
    public static readonly Pixelator Instance = new Pixelator();
    public void RegisterAdditionalRenderPass(Material material) { }
    public void DeregisterAdditionalRenderPass(Material material) { }
}
public static class ShaderCache { public static object Acquire(string name) { return null; } }
public static class BraveResources { public static object Load(string name) { return new GameObject(name); } }
public partial class SilencerInstance : MonoBehaviour
{
    public static IEnumerator wave;
    private IEnumerator BackupDistortionCleanup() { yield break; }
}
public static class BlankVectors
{
    public static Vector2 Rotate(this Vector2 value, float degrees) { throw new NotSupportedException(); }
}
public sealed class ChainLightningModifier : Component { }
public sealed class BasicTrapController : Component
{
    public bool triggerOnBlank;
    public Vector2 CenterPoint() { return Vector2.zero; }
    public void Trigger() { }
}
public partial class SpawnManager { public static BlankPool PoolManager { get { throw new NotSupportedException(); } } }
public sealed class BlankPool { public void Remove(Transform value) { throw new NotSupportedException(); } }
public enum CustomSynergyType { ELDER_BLANK_BULLETS }
public static class Vibration
{
    public enum Time { Quick }
    public enum Strength { Medium }
}
public sealed class Inventory { public readonly List<Gun> AllGuns = new List<Gun>(); }
public partial class PlayerController
{
    public GameObject BlankVFXPrefab;
    public readonly Inventory inventory = new Inventory();
    public bool IsEthereal;
    public bool elderBlank;
    public bool HasActiveBonusSynergy(CustomSynergyType synergy) { return elderBlank; }
    public void DoVibration(Vibration.Time time, Vibration.Strength strength) { }
}
public sealed partial class Gun
{
    public bool CanGainAmmo = true;
    public int AdjustedMaxAmmo = 100, ammoGained;
    public void GainAmmo(int amount) { ammoGained += amount; }
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PassiveItem> items = new Dictionary<int, PassiveItem>();
    public static PassiveItem GetById(int id) { PassiveItem item; return items.TryGetValue(id, out item) ? item : null; }
}
public sealed class TableFlipItem : PassiveItem { public PlayerController Owner; }
public sealed class BulletScriptSource
{
    public bool IsEnded;
    public Bullet RootBullet;
    public void ForceStop() { IsEnded = true; }
}
public sealed class Bullet { public bool EndOnBlank; public Vector2 Velocity; }
public sealed class BraveBulletScript : UnityEngine.Object { public Bullet bullet; }
public partial class Projectile
{
    public SpeculativeRigidbody Shooter { get; private set; }
    public bool ImmuneToBlanks { get; set; }
    public bool ImmuneToSustainedBlanks, ForcePlayerBlankable, isFakeBullet, IsBulletScript, allowSelfShooting;
    public bool collidesWithPlayer = true, collidesWithEnemies;
    public Vector2 LastVelocity = new Vector2(1, 0), Direction;
    public float Speed;
    public int reflections, deaths;
    public BraveBulletScript braveBulletScript;
    public void SetNewShooter(SpeculativeRigidbody value) { Shooter = value; }
    public void RemoveBulletScriptControl() { IsBulletScript = false; braveBulletScript = null; }
    public void RuntimeUpdateScale(float value) { throw new NotSupportedException(); }
    public void UpdateCollisionMask() { }
    public void ResetDistance() { }
    public void Reflected() { reflections++; }
    public void DieInAir(bool suppressInAirEffects, bool allowActorSpawns, bool allowProjectileSpawns, bool killedEarly)
    { deaths++; StaticReferenceManager.RemoveProjectile(this); UnityEngine.Object.Destroy(gameObject); }
}
public sealed class MajorBreakable : Component
{
    public bool IsSecretDoor;
    public void ApplyDamage(float damage, Vector2 direction, bool isSourceEnemy, bool isExplosion, bool ForceDamageOverride) { }
}
public sealed class RatTrapdoor { }
public sealed class HelmetItem { public const float EXPLOSION_RADIUS_MULTIPLIER = 0.5f; }
public enum ColliderType { HitBox }
public class VFXPool { public void SpawnAtPosition(Vector2 point) { } }
public partial class SpeculativeRigidbody
{
    public PixelCollider GetPixelCollider(ColliderType type) { return HitboxPixelCollider; }
    public Vector2 GetUnitCenter(ColliderType type) { return UnitCenter; }
    public void DeregisterSpecificCollisionException(SpeculativeRigidbody value) { }
}
public partial class HealthHaver
{
    public void ConfigureGoldCaps(float damageCap, float bossDpsCap, float recentDps)
    { m_damageCap = damageCap; m_bossDpsCap = bossDpsCap; m_recentBossDps = recentDps; }
    public float GoldRecentDps { get { return m_recentBossDps; } }
}
public sealed partial class DamageCall { public bool ignoreFrames, ignoreCaps; }
public partial class Exploder
{
    private static bool IsPlayerBlockedByWall(PlayerController player, Vector3 position) { return false; }
    public static void DoRadialPush(Vector3 position, float force, float radius) { }
    public static void DoRadialMinorBreakableBreak(Vector3 position, float radius) { }
}
public static partial class StaticReferenceManager
{
    public static readonly List<BulletScriptSource> AllBulletScriptSources = new List<BulletScriptSource>();
    public static readonly List<BasicTrapController> AllTriggeredTraps = new List<BasicTrapController>();
    public static readonly List<Projectile> projectiles = new List<Projectile>();
    public static readonly System.Collections.ObjectModel.ReadOnlyCollection<Projectile> AllProjectiles = projectiles.AsReadOnly();
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public static void RemoveProjectile(Projectile projectile) { projectiles.Remove(projectile); }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public static void ForceClearAllStaticMemory() { projectiles.Clear(); }
}
public sealed class DungeonData
{
    public RoomHandler room = new RoomHandler();
    public RoomHandler first { get { return room; } }
    public IntVector2 lastLookup;
    public readonly Dictionary<IntVector2, RoomHandler> rooms = new Dictionary<IntVector2, RoomHandler>();
    public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position)
    {
        lastLookup = position;
        RoomHandler mapped;
        return rooms.TryGetValue(position, out mapped) ? mapped : room;
    }
}
public partial class GameManager
{
    public static bool PVP_ENABLED;
    public Component MainCameraController = new GameObject().AddComponent<Camera>();
}
namespace Dungeonator
{
    public partial class RoomHandler
    {
        public enum ActiveEnemyType { All }
        public bool returnNull;
        public readonly List<AIActor> activeEnemies = new List<AIActor>();
        public List<AIActor> GetActiveEnemies(ActiveEnemyType type) { return returnNull ? null : activeEnemies; }
    }
}
namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int value;
        public PeerHandle(int value) { this.value = value; }
        public bool IsValid { get { return value != 0; } }
        public bool Equals(PeerHandle other) { return value == other.value; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return value; }
    }
    public sealed class FrameWorkGovernor
    {
        public const int WorkClassControl = 2;
        public double WorkEstimateMs(int category) { return 0; }
        public bool TryReserveWork(int category, double estimate, double clock) { return true; }
        public void NoteWorkDeferred(int category) { }
        public void SettleWork(int category, double estimate, double elapsed) { }
    }
    public partial class EtgMultiplayerPlugin
    {
        private sealed partial class Peer
        {
            public uint originBinding = 47, connectionGeneration = 3;
            public PeerHandle handle = new PeerHandle(1);
            public float lastRx;
        }
        private bool HasManualPeer = true;
        private const float PeerTimeout = 8;
        private readonly Guid blankBranchId = new Guid("11111111-2222-3333-4444-555555555555");
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private readonly List<string> blankLogs = new List<string>();
        private Guid CurrentBranchId() { return blankBranchId; }
        private uint BindPeerOrigin(Peer peer) { return peer.originBinding; }
        private sealed class BlankEffectCall
        {
            public GameActor actor;
            public GameActorEffect effect;
            public float partial;
            public Projectile source;
        }
        private static readonly List<BlankEffectCall> blankEffectCalls = new List<BlankEffectCall>();
        private static readonly List<PlayerController> blankNativeUsers = new List<PlayerController>();
        private static readonly List<PlayerController> blankAdditionalUsers = new List<PlayerController>();
        private static SilencerInstance lastBlankSilencer;
        private sealed class GoldRadialCall
        {
            public float damage, radius;
            public bool damagePlayers, damageEnemies, ignoreDamageCaps;
            public VFXPool hitVfx;
        }
        private static readonly List<GoldRadialCall> goldRadialCalls = new List<GoldRadialCall>();
        private static readonly List<string> goldWorldEvents = new List<string>();
        private static Action goldDuringKnockback;
        private static bool goldForceNoDamage;
        public static void ObserveGoldRadial(float damage, float radius, bool damagePlayers, bool damageEnemies, bool ignoreDamageCaps, VFXPool hitVFX)
        {
            goldWorldEvents.Add("damage");
            goldRadialCalls.Add(new GoldRadialCall { damage = damage, radius = radius, damagePlayers = damagePlayers,
                damageEnemies = damageEnemies, ignoreDamageCaps = ignoreDamageCaps, hitVfx = hitVFX });
        }
        public static void ObserveGoldKnockback()
        {
            goldWorldEvents.Add("knockback");
            Action callback = goldDuringKnockback;
            goldDuringKnockback = null;
            if (callback != null) callback();
        }
        public static void ObserveBlankEffect(GameActor __instance, GameActorEffect effect, float sourcePartialAmount, Projectile sourceProjectile)
        {
            blankEffectCalls.Add(new BlankEffectCall { actor = __instance, effect = effect, partial = sourcePartialAmount, source = sourceProjectile });
            __instance.nativeEvents.Add("apply:" + effect.effectIdentifier);
        }
        public static void ObserveBlankDamage(HealthHaver __instance, string sourceName)
        { __instance.gameActor.nativeEvents.Add("damage:" + sourceName); }
        public static void ObserveBlankTrigger(SilencerInstance __instance, PlayerController user)
        {
            lastBlankSilencer = __instance;
            blankNativeUsers.Add(user);
            if (goldForceNoDamage) __instance.ForceNoDamage = true;
        }
        public static void ObserveBlankAdditional(PlayerController user) { blankAdditionalUsers.Add(user); goldWorldEvents.Add("status"); }
        private static BlankModificationItem BlankItem(int itemId)
        {
            BlankModificationItem item = new BlankModificationItem {
                PickupObjectId = itemId, name = "blank-" + itemId, BlankDamageRadius = itemId == 342 ? 30 : 25,
                BlankForceMultiplier = itemId == 322 ? 5 : 1, BlankStunTime = itemId == 322 ? 3 : 1,
                BlankFreezeChance = itemId == 344 || itemId == 325 ? 0.5f : 0, BlankFreezeEffect = Configured(105),
                BlankFireChance = itemId == 343 || itemId == 325 ? 0.5f : 0,
                BlankPoisonChance = itemId == 325 ? 0.5f : 0,
                BlankFireEffect = new GameActorFireEffect { effectIdentifier = "fire" },
                BlankPoisonEffect = new GameActorHealthEffect { effectIdentifier = "poison" },
                MakeBlankDealDamage = itemId == 321, BlankDamage = itemId == 321 ? 50 : 0
            };
            item.BlankFreezeEffect.duration = 10;
            PickupObjectDatabase.items[itemId] = item;
            return item;
        }
        private static Pair BlankPair(params int[] itemIds)
        {
            Pair pair = Fresh(false);
            BraveTime.DeltaTime = 0.1f;
            blankEffectCalls.Clear(); blankNativeUsers.Clear(); blankAdditionalUsers.Clear();
            goldRadialCalls.Clear(); goldWorldEvents.Clear(); goldDuringKnockback = null;
            goldForceNoDamage = false;
            pair.replica.gameObject.AddComponent<BehaviorSpeculator>().Bind(pair.replica);
            pair.authority.gameObject.AddComponent<BehaviorSpeculator>().Bind(pair.authority);
            pair.replica.knockbackDoer = new KnockbackDoer(); pair.authority.knockbackDoer = new KnockbackDoer();
            pair.client.manualPeer = pair.peer.handle;
            pair.host.peers.Add(pair.peer.handle, pair.peer);
            StaticReferenceManager.AllEnemies.Clear(); StaticReferenceManager.AllHealthHavers.Clear();
            StaticReferenceManager.AllMajorBreakables = new List<MajorBreakable>();
            PickupObjectDatabase.items.Clear(); UnityEngine.Random.samples.Clear();
            PlayerController clientPlayer = GameManager.Instance.PrimaryPlayer;
            clientPlayer.gameObject = new GameObject();
            foreach (int itemId in itemIds) clientPlayer.passiveItems.Add(BlankItem(itemId));
            return pair;
        }
        private static byte[] RequestBlank(Pair pair, Vector2? center = null, float radius = 25, bool silent = false)
        {
            Instance = pair.client;
            GameManager.Instance.PrimaryPlayer.ForceBlank(overrideRadius: radius, silent: silent, breaksWalls: false, overrideCenter: center);
            return pair.client.acks[pair.client.acks.Count - 1];
        }
        private static void HostBlankWorld(Pair pair)
        {
            goldRadialCalls.Clear(); goldWorldEvents.Clear();
            GameManager.Instance.PrimaryPlayer = new PlayerController { gameObject = new GameObject() };
            GameManager.Instance.Dungeon.data.room = pair.authority.parentRoom;
            pair.authority.parentRoom.activeEnemies.Add(pair.authority);
            StaticReferenceManager.AllEnemies.Add(pair.authority); StaticReferenceManager.AllHealthHavers.Add(pair.authority.healthHaver);
            Instance = pair.host;
        }
        private static void ExecuteRequestedBlank(Pair pair, byte[] packet)
        {
            Instance = pair.host;
            pair.host.HandleBlankUsed(packet, pair.peer.handle);
            pair.host.TickDeferredBlanks();
        }
        private static void BlankTransaction(int itemId)
        {
            Pair pair = BlankPair(itemId);
            BlankModificationItem item = (BlankModificationItem)PickupObjectDatabase.GetById(itemId);
            byte[] packet = RequestBlank(pair);
            Check(pair.client.acks.Count == 1 && pair.client.acks[0][4] == MsgBlankUsed, "native ForceBlank emits one real request " + itemId);
            Check(pair.replica.applied == 0 && pair.replica.behaviorSpeculator.nativeStunCalls == 0,
                "client native room excludes network replica " + itemId);
            Check(IsCompletePacket(packet) && packet[32] == 1 && BitConverter.ToInt32(packet, 36) == itemId,
                "actual Mod admission and capability id " + itemId);
            HostBlankWorld(pair);
            pair.host.HandleBlankUsed(packet, pair.peer.handle);
            Check(pair.host.pendingBlankReplays.Count == 1 && pair.authority.healthHaver.calls.Count == 0 &&
                pair.authority.behaviorSpeculator.nativeStunCalls == 0, "receive queues native effects until deferred tick " + itemId);
            pair.host.HandleBlankUsed(packet, pair.peer.handle);
            Check(pair.host.pendingBlankReplays.Count == 1, "duplicate request retains one queued native effect " + itemId);
            pair.host.TickDeferredBlanks();
            Check(pair.host.blankExecutions == 1 && pair.host.pendingBlankReplays.Count == 0, "real deferred transaction executes once " + itemId);
            Check(pair.authority.behaviorSpeculator.Timer == item.BlankStunTime && pair.authority.behaviorSpeculator.nativeStunCalls == 1,
                "native additional delegate executes configured stun " + itemId);
            Check(pair.authority.knockbackDoer.forces.Count == 1 && pair.authority.knockbackDoer.forces[0] == 140 * item.BlankForceMultiplier,
                "native radial knockback applies capability force " + itemId);
            Check(pair.authority.healthHaver.currentHealth == 20 && pair.authority.healthHaver.calls.Count == 1,
                "native radial base damage executes once " + itemId);
            if (itemId == 344)
            {
                Check(pair.authority.applied == 1 && pair.authority.FreezeAmount == 105 && pair.authority.ActiveEffects == 1 &&
                    pair.authority.ActiveData != null && !pair.authority.IsFrozen, "native freeze application installs amount before tick");
                pair.authority.TickNativeEffects();
                Check(pair.authority.IsFrozen && pair.authority.FreezeAmount == 100, "native freeze EffectTick enters frozen state");
            }
            Stats(pair.host, 1, 10, 0);
            pair.host.HandleBlankUsed(packet, pair.peer.handle); pair.host.TickDeferredBlanks();
            Check(pair.host.blankExecutions == 1 && pair.authority.healthHaver.calls.Count == 1 &&
                pair.authority.behaviorSpeculator.nativeStunCalls == 1, "completed retry does not repeat native effects " + itemId);
            foreach (byte[] response in pair.host.acks) if (response[4] == MsgBlankAck) { Instance = pair.client; pair.client.HandleBlankAck(response); }
            Check(pair.client.blankPendingRequests.Count == 0 && pair.client.blankExecutedAcks > 0, "real executed ACK completes client request " + itemId);
            Check(pair.host.applyingEffectAttributionSlot == -1 && pair.host.applyingFreezeHitSlot == -1,
                "blank effect attribution restores after transaction " + itemId);
        }
        private static void PositionBlankTarget(AIActor actor, Vector2 point)
        {
            actor.CenterPosition = point;
            actor.specRigidbody.UnitCenter = point;
            actor.specRigidbody.HitboxPixelCollider.UnitCenter = point;
            actor.specRigidbody.HitboxPixelCollider.UnitBottomLeft = point - actor.specRigidbody.HitboxPixelCollider.UnitDimensions / 2;
            actor.transform.position = point;
        }
        private static AIActor BlankTarget(Pair pair, int id, Vector2 point, RoomHandler room)
        {
            AIActor actor = AIActor.Create(High, 100, true);
            actor.parentRoom = room;
            actor.gameObject.AddComponent<BehaviorSpeculator>().Bind(actor);
            actor.knockbackDoer = new KnockbackDoer();
            PositionBlankTarget(actor, point);
            room.activeEnemies.Add(actor);
            StaticReferenceManager.AllEnemies.Add(actor); StaticReferenceManager.AllHealthHavers.Add(actor.healthHaver);
            pair.host.enemyStates.Add(id, new EnemyState { actor = actor });
            return actor;
        }
        private static void BlankDuplicates()
        {
            Pair pair = BlankPair(322, 322);
            byte[] packet = RequestBlank(pair);
            HostBlankWorld(pair); PositionBlankTarget(pair.authority, new Vector2(3, 0));
            pair.host.HandleBlankUsed(packet, pair.peer.handle);
            BlankEffectSpec capability = pair.host.pendingBlankReplays[0].capability;
            Check(capability.items.Count == 2 && capability.forceMultiplier == 25 && capability.itemCount == 2,
                "duplicate 322 declarations retain two native items and product25");
            pair.host.TickDeferredBlanks();
            Check(pair.authority.behaviorSpeculator.nativeStunCalls == 2 && pair.authority.behaviorSpeculator.Timer == 3,
                "two 322 native stun calls keep max timer three");
            Check(pair.authority.knockbackDoer.forces.Count == 1 && Math.Abs(pair.authority.knockbackDoer.forces[0] - 2800) < 0.001,
                "duplicate 322 force25 follows native distance attenuation once");
            Check(pair.authority.healthHaver.calls.Count == 1 && pair.authority.healthHaver.currentHealth == 20,
                "duplicate passives preserve one base damage");
            ExecuteRequestedBlank(pair, packet);
            Check(pair.authority.behaviorSpeculator.nativeStunCalls == 2 && pair.authority.knockbackDoer.forces.Count == 1 && UnityEngine.Random.draws == 0,
                "duplicate transaction never repeats native item enumeration");
        }
        private static void BlankProbability()
        {
            foreach (float sample in new[] { 0.49f, 0.5f, 0.75f })
            {
                Pair pair = BlankPair(344);
                byte[] packet = RequestBlank(pair);
                Check(UnityEngine.Random.draws == 0 && pair.replica.parentRoom == null &&
                    !GameManager.Instance.Dungeon.data.room.activeEnemies.Contains(pair.replica) && pair.client.enemyStates[0].actor == pair.replica,
                    "unregistered replica cannot consume blank probability " + sample);
                HostBlankWorld(pair); UnityEngine.Random.sample = sample;
                ExecuteRequestedBlank(pair, packet);
                bool success = sample < 0.5f;
                Check(UnityEngine.Random.draws == 1 && pair.authority.ActiveEffects == (success ? 1 : 0) &&
                    pair.authority.FreezeAmount == (success ? 105 : 0), "native half chance preserves strict comparison " + sample);
                Check(pair.authority.behaviorSpeculator.Timer == 1 && pair.authority.healthHaver.currentHealth == 20,
                    "freeze miss retains native stun and base damage " + sample);
                UnityEngine.Random.sample = success ? 0.75f : 0;
                ExecuteRequestedBlank(pair, packet);
                Check(UnityEngine.Random.draws == 1 && pair.authority.ActiveEffects == (success ? 1 : 0) &&
                    pair.authority.FreezeAmount == (success ? 105 : 0), "completed retry never rerolls freeze " + sample);
            }
        }
        private static void BlankRoomsAndRadius()
        {
            Pair pair = BlankPair(322, 342);
            Vector2 center = new Vector2(100.2f, -20.2f);
            byte[] packet = RequestBlank(pair, center);
            HostBlankWorld(pair);
            RoomHandler intended = pair.authority.parentRoom, adjacent = new RoomHandler();
            GameManager.Instance.Dungeon.data.room = adjacent;
            GameManager.Instance.Dungeon.data.rooms.Add(new IntVector2(100, -20), intended);
            PositionBlankTarget(pair.authority, center + new Vector2(3, 0));
            AIActor at25 = BlankTarget(pair, 1, center + new Vector2(25, 0), intended);
            AIActor over25 = BlankTarget(pair, 2, center + new Vector2(25.01f, 0), intended);
            AIActor at30 = BlankTarget(pair, 3, center + new Vector2(30, 0), intended);
            AIActor over30 = BlankTarget(pair, 4, center + new Vector2(30.01f, 0), intended);
            AIActor otherRoom = BlankTarget(pair, 5, center + new Vector2(1, 0), adjacent);
            ExecuteRequestedBlank(pair, packet);
            IntVector2 lookup = GameManager.Instance.Dungeon.data.lastLookup;
            Check(lookup.x == 100 && lookup.y == -20 && pair.authority.behaviorSpeculator.nativeStunCalls == 2,
                "native center conversion selects intended room");
            Check(at25.behaviorSpeculator.nativeStunCalls == 2 && at25.behaviorSpeculator.Timer == 3,
                "native item radius includes exact25 boundary");
            Check(over25.behaviorSpeculator.nativeStunCalls == 1 && at30.behaviorSpeculator.nativeStunCalls == 1 &&
                over25.behaviorSpeculator.Timer == 1 && at30.behaviorSpeculator.Timer == 1,
                "native radius30 item reaches beyond radius25");
            Check(over30.behaviorSpeculator.nativeStunCalls == 0 && otherRoom.behaviorSpeculator.nativeStunCalls == 0,
                "native status excludes outside item radius and adjacent room");
            Check(pair.authority.knockbackDoer.forces.Count == 1 && Math.Abs(pair.authority.knockbackDoer.forces[0] - 560) < 0.001,
                "native nonzero distance knockback retains product force");
            Check(at25.healthHaver.calls.Count == 0 && over25.healthHaver.calls.Count == 0 && at30.healthHaver.calls.Count == 0,
                "native status radius does not enlarge base damage radius");
        }
        private static void BlankElementOrder()
        {
            Pair pair = BlankPair(325, 343, 344);
            byte[] packet = RequestBlank(pair);
            HostBlankWorld(pair);
            foreach (float sample in new[] { 0.1f, 0.9f, 0.2f, 0.3f, 0.8f }) UnityEngine.Random.samples.Enqueue(sample);
            ExecuteRequestedBlank(pair, packet);
            Check(UnityEngine.Random.draws == 5 && UnityEngine.Random.samples.Count == 0,
                "native item order draws fire poison freeze independently");
            Check(blankEffectCalls.Count == 3 &&
                ReferenceEquals(blankEffectCalls[0].effect, ((BlankModificationItem)PickupObjectDatabase.GetById(325)).BlankFireEffect) &&
                ReferenceEquals(blankEffectCalls[1].effect, ((BlankModificationItem)PickupObjectDatabase.GetById(325)).BlankFreezeEffect) &&
                ReferenceEquals(blankEffectCalls[2].effect, ((BlankModificationItem)PickupObjectDatabase.GetById(343)).BlankFireEffect),
                "native per-item effect order passes original configured references");
            Check(blankEffectCalls.TrueForAll(delegate(BlankEffectCall call) { return call.partial == 1 && call.source == null && call.actor == pair.authority; }),
                "native blank ApplyEffect retains default partial and null projectile");
            string events = string.Join(",", pair.authority.nativeEvents.ToArray());
            Check(events == "stun,apply:fire,apply:freeze,freeze,stun,apply:fire,stun,damage:#EXPLOSION",
                "native item status sequence precedes single base damage");
        }
        private static void BlankThaw(bool hostLocal)
        {
            Pair pair = BlankPair(344);
            pair.authority.healthHaver.currentHealth = 100;
            PlayerController user = GameManager.Instance.PrimaryPlayer;
            byte[] packet = hostLocal ? null : RequestBlank(pair);
            HostBlankWorld(pair);
            if (hostLocal)
            {
                GameManager.Instance.PrimaryPlayer = user;
                user.ForceBlank(breaksWalls: false);
            }
            else ExecuteRequestedBlank(pair, packet);
            int owner = hostLocal ? 0 : 1;
            Check(pair.authority.FreezeAmount == 105 && pair.host.freezeHitOwners.Count == 1 &&
                pair.host.freezeHitOwners[pair.authority.ActiveData].slot == owner,
                "blank native freeze captures runtime owner " + hostLocal);
            pair.authority.TickNativeEffects();
            Check(pair.authority.IsFrozen && pair.authority.FreezeAmount == 100, "blank native effect tick freezes " + hostLocal);
            pair.host.applyingEffectAttributionSlot = 3;
            Time.unscaledTime = 6; BraveTime.DeltaTime = 6;
            pair.authority.TickNativeEffects();
            Check(pair.authority.ActiveEffects == 0 && !pair.authority.IsFrozen && pair.authority.MovementModifiers == null &&
                pair.authority.healthHaver.calls.Count == 2 && pair.authority.healthHaver.calls[1].source == "Freezer Burn",
                "blank native natural removal applies thaw damage " + hostLocal);
            PlayerRunStats stats = pair.host.GetRunStats(owner);
            Check(Math.Abs(stats.damageDealt - 43.3) < 0.001 &&
                Math.Abs(pair.host.RoomLedgerFor("fixture-room").damage - 43.3) < 0.001 &&
                Math.Abs(RoomShareFor(stats, "fixture-room").damage - 43.3) < 0.001 &&
                pair.host.GetRunStats(3).damageDealt == 0 && pair.host.worldUnknownDamage == 0,
                "blank direct and natural thaw retain owner and room " + hostLocal);
            Check(pair.host.freezeHitOwners.Count == 0 && pair.host.applyingEffectAttributionSlot == 3 && pair.host.applyingFreezeHitSlot == -1,
                "blank natural removal releases owner and restores prior scope " + hostLocal);
            Check(pair.replica.applied == 0 && pair.replica.healthHaver.calls.Count == 0 && pair.replica.forcedDeaths == 0,
                "blank replica never applies native freeze death or thaw " + hostLocal);
            if (hostLocal) Check(pair.host.blankRequestsSent == 0 && pair.host.sent.Count == 0 && pair.host.blankExecutions == 0,
                "host local blank stays native without remote transaction");
        }
        private static void BlankStunInterruption(bool hostLocal)
        {
            Pair pair = BlankPair(322);
            pair.authority.healthHaver.currentHealth = 15;
            ExplodeInRadius behavior = new ExplodeInRadius(pair.authority);
            pair.authority.behaviorSpeculator.Running(behavior);
            PlayerController user = GameManager.Instance.PrimaryPlayer;
            byte[] packet = hostLocal ? null : RequestBlank(pair);
            HostBlankWorld(pair);
            if (hostLocal) { GameManager.Instance.PrimaryPlayer = user; user.ForceBlank(breaksWalls: false); }
            else ExecuteRequestedBlank(pair, packet);
            Check(behavior.ends == 1 && pair.authority.healthHaver.IsDead && pair.authority.healthHaver.calls[0].source == "self-immolation" &&
                pair.authority.healthHaver.calls[0].damage == float.MaxValue,
                "blank real Stun Interrupt ends explosive behavior " + hostLocal);
            PlayerRunStats stats = pair.host.GetRunStats(hostLocal ? 0 : 1);
            Check(stats.damageDealt == 15 && stats.kills == 1 && pair.host.RoomLedgerFor("fixture-room").damage == 15 &&
                pair.host.RoomLedgerFor("fixture-room").kills == 1 && pair.host.worldUnknownDamage == 0,
                "blank interruption self-immolation credits player and room " + hostLocal);
            Check(pair.host.applyingEffectAttributionSlot == -1 && pair.host.applyingFreezeHitSlot == -1,
                "blank interruption restores attribution " + hostLocal);
        }
        private static void BlankNullUserAndExtraDamage()
        {
            Pair pair = BlankPair(344, 321);
            pair.authority.healthHaver.currentHealth = 100;
            byte[] packet = RequestBlank(pair);
            HostBlankWorld(pair);
            PlayerController hostPlayer = GameManager.Instance.PrimaryPlayer;
            hostPlayer.passiveItems.Add(BlankItem(322));
            Gun hostGun = new Gun(); hostPlayer.inventory.AllGuns.Add(hostGun);
            ExecuteRequestedBlank(pair, packet);
            Check(blankNativeUsers.Count == 2 && blankNativeUsers[1] == null && blankAdditionalUsers.Count == 4 &&
                blankAdditionalUsers[2] == null && blankAdditionalUsers[3] == null,
                "remote native delegate and Trigger receive null user");
            Check(pair.authority.behaviorSpeculator.Timer == 1 && pair.authority.knockbackDoer.forces[0] == 140 && hostGun.ammoGained == 0,
                "remote null user never borrows host passives or refills ammo");
            Check(pair.authority.healthHaver.calls.Count == 1 && pair.authority.healthHaver.calls[0].damage == 60 &&
                pair.authority.healthHaver.calls[0].source == "#EXPLOSION",
                "Gold capability merges into one native radial damage call");
            Check(string.Join(",", pair.authority.nativeEvents.ToArray()) ==
                "stun,apply:freeze,freeze,stun,damage:#EXPLOSION",
                "mixed native statuses precede one merged radial damage");
            Check(pair.host.GetRunStats(1).damageDealt == 60 && pair.host.RoomLedgerFor("fixture-room").damage == 60 &&
                pair.host.GetRunStats(0).damageDealt == 0 && pair.host.worldUnknownDamage == 0,
                "merged Gold damage retains remote player and room attribution");
            ExecuteRequestedBlank(pair, packet);
            Check(pair.authority.healthHaver.calls.Count == 1 && blankEffectCalls.Count == 1 && UnityEngine.Random.draws == 1,
                "duplicate mixed transaction repeats neither status nor merged damage");
        }
        private static void GoldNativeDamage(bool hostLocal)
        {
            Pair pair = BlankPair(321);
            pair.authority.healthHaver.currentHealth = pair.authority.healthHaver.maximumHealth = 200;
            PlayerController user = GameManager.Instance.PrimaryPlayer;
            byte[] packet = hostLocal ? null : RequestBlank(pair);
            HostBlankWorld(pair);
            AIActor outer = BlankTarget(pair, 1, new Vector2(10, 0), pair.authority.parentRoom);
            outer.healthHaver.currentHealth = outer.healthHaver.maximumHealth = 200;
            if (hostLocal)
            {
                GameManager.Instance.PrimaryPlayer = user;
                user.ForceBlank(breaksWalls: false);
            }
            else
            {
                pair.host.HandleBlankUsed(packet, pair.peer.handle);
                pair.host.HandleBlankUsed(packet, pair.peer.handle);
                Check(pair.host.pendingBlankReplays.Count == 1 && pair.authority.healthHaver.calls.Count == 0 && outer.healthHaver.calls.Count == 0,
                    "Gold queued retry preserves single deferred transaction without damage");
                pair.host.TickDeferredBlanks();
            }
            Check(pair.authority.healthHaver.calls.Count == 1 && pair.authority.healthHaver.calls[0].damage == 60 &&
                pair.authority.healthHaver.calls[0].source == "#EXPLOSION" && pair.authority.healthHaver.currentHealth == 140,
                "Gold center receives one native60 " + hostLocal);
            Check(outer.healthHaver.calls.Count == 1 && outer.healthHaver.calls[0].damage == 60 &&
                outer.healthHaver.calls[0].source == "#EXPLOSION" && outer.healthHaver.currentHealth == 140,
                "Gold outside7 inside25 receives one native60 " + hostLocal);
            int slot = hostLocal ? 0 : 1;
            Check(pair.host.GetRunStats(slot).damageDealt == 120 && pair.host.RoomLedgerFor("fixture-room").damage == 120 &&
                pair.host.worldUnknownDamage == 0, "Gold native player and room totals match two60 hits " + hostLocal);
            Check(goldRadialCalls.Count == 1 && goldRadialCalls[0].damage == 60 && goldRadialCalls[0].radius == 25 &&
                !goldRadialCalls[0].damagePlayers && goldRadialCalls[0].damageEnemies && !goldRadialCalls[0].ignoreDamageCaps && goldRadialCalls[0].hitVfx == null,
                "Gold actual native radial edge preserves flags and merged parameters " + hostLocal);
            Check(string.Join(",", goldWorldEvents.ToArray()) == "status,knockback,damage",
                "Gold native status precedes knockback and one radial damage " + hostLocal);
            Check(pair.authority.healthHaver.calls.Count == 1 && outer.healthHaver.calls.Count == 1 &&
                !pair.authority.healthHaver.calls[0].ignoreFrames && !pair.authority.healthHaver.calls[0].ignoreCaps &&
                !outer.healthHaver.calls[0].ignoreFrames && !outer.healthHaver.calls[0].ignoreCaps,
                "Gold final HealthHaver call preserves both ignore flags false " + hostLocal);
            if (!hostLocal)
            {
                ExecuteRequestedBlank(pair, packet);
                Check(pair.authority.healthHaver.calls.Count == 1 && outer.healthHaver.calls.Count == 1 && pair.host.blankExecutions == 1,
                    "Gold completed retry preserves one native damage per target");
            }
        }
        private static void GoldCountsAndSmallRadius(bool hostLocal)
        {
            foreach (int copies in new[] { 0, 1, 2 }) foreach (bool small in new[] { false, true }) foreach (bool silent in new[] { false, true })
            {
                int[] ids = copies == 0 ? new int[0] : copies == 1 ? new[] { 321 } : new[] { 321, 321 };
                Pair pair = BlankPair(ids);
                pair.authority.healthHaver.currentHealth = pair.authority.healthHaver.maximumHealth = 200;
                PlayerController user = GameManager.Instance.PrimaryPlayer;
                float maximumRadius = small ? 3 : 25;
                byte[] packet = hostLocal ? null : RequestBlank(pair, null, maximumRadius, silent);
                HostBlankWorld(pair);
                AIActor outer = BlankTarget(pair, 1, new Vector2(4, 0), pair.authority.parentRoom);
                outer.healthHaver.currentHealth = outer.healthHaver.maximumHealth = 200;
                if (hostLocal) { GameManager.Instance.PrimaryPlayer = user; user.ForceBlank(maximumRadius, silent: silent, breaksWalls: false); }
                else ExecuteRequestedBlank(pair, packet);
                float expectedDamage = 10 + copies * 50, expectedRadius = copies > 0 ? 25 : small ? 3 : 7;
                string label = hostLocal + "/" + copies + "/" + small + "/" + silent;
                Check(goldRadialCalls.Count == 1 && goldRadialCalls[0].damage == expectedDamage && goldRadialCalls[0].radius == expectedRadius,
                    "Gold counts small and silent preserve one native radial call " + label);
                Check(pair.authority.healthHaver.calls.Count == 1 && pair.authority.healthHaver.calls[0].damage == expectedDamage &&
                    pair.authority.healthHaver.currentHealth == 200 - expectedDamage,
                    "Gold zero one or duplicate item gives10 60 or110 once " + label);
                Check(outer.healthHaver.calls.Count == (expectedRadius > 4 ? 1 : 0),
                    "Gold item extends small blank radius through native geometry " + label);
            }
        }
        private static void GoldGeometry(bool hostLocal)
        {
            Pair pair = BlankPair(321);
            pair.authority.healthHaver.currentHealth = 200;
            PlayerController user = GameManager.Instance.PrimaryPlayer;
            byte[] packet = hostLocal ? null : RequestBlank(pair);
            HostBlankWorld(pair);
            AIActor exact = BlankTarget(pair, 1, new Vector2(25.5f, 0), pair.authority.parentRoom);
            AIActor inside = BlankTarget(pair, 2, new Vector2(24.99f, 0), pair.authority.parentRoom);
            AIActor edge = BlankTarget(pair, 3, new Vector2(26, 0), pair.authority.parentRoom);
            edge.specRigidbody.HitboxPixelCollider.UnitBottomLeft = new Vector2(24, -1);
            edge.specRigidbody.HitboxPixelCollider.UnitDimensions = new Vector2(4, 2);
            AIActor outside = BlankTarget(pair, 4, new Vector2(26, 0), pair.authority.parentRoom);
            outside.specRigidbody.HitboxPixelCollider.UnitBottomLeft = new Vector2(25, -1);
            outside.specRigidbody.HitboxPixelCollider.UnitDimensions = new Vector2(2, 2);
            if (hostLocal) { GameManager.Instance.PrimaryPlayer = user; user.ForceBlank(breaksWalls: false); }
            else ExecuteRequestedBlank(pair, packet);
            Check(exact.healthHaver.calls.Count == 0 && outside.healthHaver.calls.Count == 0,
                "Gold radial distance strict25 excludes touching hitbox " + hostLocal);
            Check(inside.healthHaver.calls.Count == 1 && inside.healthHaver.calls[0].damage == 60 &&
                edge.healthHaver.calls.Count == 1 && edge.healthHaver.calls[0].damage == 60,
                "Gold native rectangle edge inside25 wins over center outside25 " + hostLocal);
            Check(edge.specRigidbody.UnitCenter.x == 26 && edge.specRigidbody.HitboxPixelCollider.UnitBottomLeft.x == 24 &&
                edge.specRigidbody.HitboxPixelCollider.UnitDimensions.x == 4 && exact.specRigidbody.HitboxPixelCollider.UnitBottomLeft.x == 25,
                "Gold geometry uses consistent distinct center bottomLeft and dimensions " + hostLocal);
        }
        private static void GoldTargetEligibility(bool hostLocal)
        {
            Pair pair = BlankPair(321);
            PlayerController user = GameManager.Instance.PrimaryPlayer;
            byte[] packet = hostLocal ? null : RequestBlank(pair);
            HostBlankWorld(pair);
            AIActor nonnormal = BlankTarget(pair, 1, Vector2.zero, pair.authority.parentRoom); nonnormal.IsNormalEnemy = false;
            AIActor disabled = BlankTarget(pair, 2, Vector2.zero, pair.authority.parentRoom); disabled.enabled = false;
            AIActor inactive = BlankTarget(pair, 3, Vector2.zero, pair.authority.parentRoom); inactive.gameObject.activeSelf = false;
            AIActor gone = BlankTarget(pair, 4, Vector2.zero, pair.authority.parentRoom); gone.IsGone = true;
            AIActor invulnerable = BlankTarget(pair, 5, Vector2.zero, pair.authority.parentRoom); invulnerable.healthHaver.IsVulnerable = false;
            AIActor iframe = BlankTarget(pair, 6, Vector2.zero, pair.authority.parentRoom); iframe.healthHaver.spriteAnimator.invulnerable = true;
            if (hostLocal) { GameManager.Instance.PrimaryPlayer = user; user.ForceBlank(breaksWalls: false); }
            else ExecuteRequestedBlank(pair, packet);
            Check(nonnormal.healthHaver.calls.Count == 0 && disabled.healthHaver.calls.Count == 0 && inactive.healthHaver.calls.Count == 0 && gone.healthHaver.calls.Count == 0,
                "Gold native radial filters nonnormal disabled inactive Gone " + hostLocal);
            Check(invulnerable.healthHaver.calls.Count == 1 && iframe.healthHaver.calls.Count == 1 &&
                invulnerable.healthHaver.currentHealth == 100 && iframe.healthHaver.currentHealth == 100 &&
                !iframe.healthHaver.IsVulnerable, "Gold native IsVulnerable still rejects iframe and invulnerability " + hostLocal);
        }
        private static void GoldDamageCaps(bool hostLocal)
        {
            Pair pair = BlankPair(321, 321);
            pair.authority.healthHaver.currentHealth = 200;
            pair.authority.healthHaver.ConfigureGoldCaps(40, -1, 0);
            PlayerController user = GameManager.Instance.PrimaryPlayer;
            byte[] packet = hostLocal ? null : RequestBlank(pair);
            HostBlankWorld(pair);
            AIActor boss = BlankTarget(pair, 1, Vector2.zero, pair.authority.parentRoom);
            boss.healthHaver.IsBoss = true; boss.healthHaver.ConfigureGoldCaps(80, 20, 50);
            if (hostLocal) { GameManager.Instance.PrimaryPlayer = user; user.ForceBlank(breaksWalls: false); }
            else ExecuteRequestedBlank(pair, packet);
            Check(pair.authority.healthHaver.calls.Count == 1 && pair.authority.healthHaver.calls[0].damage == 110 &&
                pair.authority.healthHaver.currentHealth == 160,
                "Gold combined110 passes through real per-hit cap once " + hostLocal);
            Check(!pair.authority.healthHaver.calls[0].ignoreFrames && !pair.authority.healthHaver.calls[0].ignoreCaps &&
                !boss.healthHaver.calls[0].ignoreFrames && !boss.healthHaver.calls[0].ignoreCaps,
                "Gold caps receive actual final invocation flags " + hostLocal);
            Check(boss.healthHaver.calls.Count == 1 && boss.healthHaver.calls[0].damage == 110 &&
                boss.healthHaver.currentHealth == 90 && boss.healthHaver.GoldRecentDps == 60,
                "Gold real boss DPS cap and recent damage accounting retained " + hostLocal);
            Check(pair.host.GetRunStats(hostLocal ? 0 : 1).damageDealt == 50 && pair.host.RoomLedgerFor("fixture-room").damage == 50,
                "Gold stats report actual capped health loss " + hostLocal);
        }
        private static void GoldHealthFlagBranches()
        {
            Pair pair = BlankPair(); HostBlankWorld(pair);
            AIActor ignoreFrames = BlankTarget(pair, 1, Vector2.zero, pair.authority.parentRoom);
            ignoreFrames.healthHaver.ConfigureGoldCaps(5, -1, 0);
            ignoreFrames.healthHaver.spriteAnimator.invulnerable = true;
            ignoreFrames.healthHaver.ApplyDamage(60, Vector2.zero, "native-health-boundary", ignoreInvulnerabilityFrames: true);
            Check(ignoreFrames.healthHaver.currentHealth == 40 && ignoreFrames.healthHaver.calls[0].ignoreFrames && !ignoreFrames.healthHaver.calls[0].ignoreCaps,
                "extracted native ignoreFrames bypasses animation iframe and cap");
            AIActor ignoreCaps = BlankTarget(pair, 2, Vector2.zero, pair.authority.parentRoom);
            ignoreCaps.healthHaver.ConfigureGoldCaps(5, -1, 0);
            ignoreCaps.healthHaver.ApplyDamage(60, Vector2.zero, "native-health-boundary", ignoreDamageCaps: true);
            Check(ignoreCaps.healthHaver.currentHealth == 40 && !ignoreCaps.healthHaver.calls[0].ignoreFrames && ignoreCaps.healthHaver.calls[0].ignoreCaps,
                "extracted native ignoreCaps bypasses cap independently");
            AIActor vulnerableFalse = BlankTarget(pair, 3, Vector2.zero, pair.authority.parentRoom);
            vulnerableFalse.healthHaver.IsVulnerable = false;
            vulnerableFalse.healthHaver.ApplyDamage(60, Vector2.zero, "native-health-boundary", ignoreInvulnerabilityFrames: true);
            Check(vulnerableFalse.healthHaver.currentHealth == 100,
                "extracted native ignoreFrames still respects vulnerable false");
        }
        private static void GoldNoDamage(bool hostLocal)
        {
            Pair pair = BlankPair(321);
            PlayerController user = GameManager.Instance.PrimaryPlayer;
            byte[] packet = hostLocal ? null : RequestBlank(pair);
            HostBlankWorld(pair); goldForceNoDamage = true;
            if (hostLocal) { GameManager.Instance.PrimaryPlayer = user; user.ForceBlank(breaksWalls: false); }
            else ExecuteRequestedBlank(pair, packet);
            Check(goldRadialCalls.Count == 0 && pair.authority.healthHaver.calls.Count == 0 && pair.authority.healthHaver.currentHealth == 30,
                "Gold ForceNoDamage native gate prevents all damage " + hostLocal);
            Check(pair.authority.behaviorSpeculator.Timer == 1 && pair.authority.knockbackDoer.forces.Count == 1,
                "Gold ForceNoDamage preserves native status and knockback " + hostLocal);
            goldForceNoDamage = false;
        }
        private static void GoldNestedScope(bool nativePrimary)
        {
            Pair pair = BlankPair(321);
            pair.authority.healthHaver.currentHealth = 300;
            byte[] packet = RequestBlank(pair);
            HostBlankWorld(pair);
            PlayerController primary = GameManager.Instance.PrimaryPlayer;
            primary.passiveItems.Add(BlankItem(321));
            bool sameOuterAfter = false;
            goldDuringKnockback = delegate {
                SilencerInstance outerSilencer = blankDamageSilencer;
                BlankEffectSpec outerCapability = blankDamageCapability;
                if (nativePrimary) primary.ForceBlank(breaksWalls: false);
                else ExecuteBlankEffect(Vector2.zero, 25, 0.5f, false, false, true, true);
                sameOuterAfter = ReferenceEquals(outerSilencer, blankDamageSilencer) && ReferenceEquals(outerCapability, blankDamageCapability);
            };
            ExecuteRequestedBlank(pair, packet);
            float nestedDamage = nativePrimary ? 60 : 10;
            Check(goldRadialCalls.Count == 2 && goldRadialCalls[0].damage == nestedDamage && goldRadialCalls[1].damage == 60,
                "Gold nested silencer avoids outer bonus then resumes correct damage " + nativePrimary);
            Check(sameOuterAfter && blankDamageSilencer == null && blankDamageCapability == null,
                "Gold nested context restores outer then clears root " + nativePrimary);
            Check(pair.authority.healthHaver.calls.Count == 2 && pair.authority.healthHaver.currentHealth == 300 - 60 - nestedDamage,
                "Gold nested each native invocation damages exactly once " + nativePrimary);
            Check(pair.host.GetRunStats(1).damageDealt == (nativePrimary ? 60 : 70) &&
                pair.host.GetRunStats(0).damageDealt == (nativePrimary ? 60 : 0) && pair.host.worldUnknownDamage == 0,
                "Gold nested nativePrimary and remote attribution remain separated " + nativePrimary);
        }
        private static void GoldExceptionScope()
        {
            Pair pair = BlankPair(321);
            byte[] packet = RequestBlank(pair); HostBlankWorld(pair);
            goldDuringKnockback = delegate { throw new InvalidOperationException("gold native knockback failure"); };
            ExecuteRequestedBlank(pair, packet);
            Check(pair.host.blankLogs.Exists(delegate(string message) { return message.Contains("gold native knockback failure"); }) &&
                goldRadialCalls.Count == 0 && pair.authority.healthHaver.calls.Count == 0,
                "Gold native Trigger exception reaches existing catch before damage");
            Check(blankDamageSilencer == null && blankDamageCapability == null && pair.host.applyingEffectAttributionSlot == -1 &&
                pair.host.applyingFreezeHitSlot == -1 && !pair.host.replayingBlank,
                "Gold Trigger exception restores new and existing scopes");
            Check(lastBlankSilencer.gameObject.destroyRequested, "H3 failed native trigger destroys silencer object");
        }
        private static void BlankClientLocalRoom()
        {
            Pair pair = BlankPair(344);
            AIActor local = AIActor.Create(Other, 100, true);
            local.gameObject.AddComponent<BehaviorSpeculator>().Bind(local);
            GameManager.Instance.Dungeon.data.room.activeEnemies.Add(local);
            StaticReferenceManager.AllEnemies.Add(local); StaticReferenceManager.AllHealthHavers.Add(local.healthHaver);
            RequestBlank(pair);
            Check(local.applied == 1 && local.FreezeAmount == 105 && local.behaviorSpeculator.Timer == 1 && local.healthHaver.currentHealth == 90,
                "native client blank still affects legitimate local room actor");
            Check(pair.client.enemyStates[0].actor == pair.replica && pair.replica.parentRoom == null && pair.replica.applied == 0 &&
                pair.replica.healthHaver.calls.Count == 0 && pair.replica.behaviorSpeculator.nativeStunCalls == 0 && pair.replica.forcedDeaths == 0,
                "network replica dictionary does not imply native room registration");
            Check(UnityEngine.Random.draws == 1 && pair.client.acks.Count == 1,
                "native local actor consumes one draw before one request");
        }
        private static void BlankEmptyRoom()
        {
            Pair pair = BlankPair(344);
            byte[] packet = RequestBlank(pair);
            HostBlankWorld(pair);
            GameManager.Instance.Dungeon.data.room.returnNull = true;
            ExecuteRequestedBlank(pair, packet);
            Check(pair.authority.behaviorSpeculator.nativeStunCalls == 0 && pair.authority.applied == 0 && UnityEngine.Random.draws == 0,
                "native null active-enemy list skips item status work");
            Check(pair.authority.healthHaver.currentHealth == 20 && pair.host.blankExecutions == 1,
                "null status room retains native global base damage and transaction");
        }
        private static void BlankAttributionBoundaries()
        {
            foreach (bool nullUser in new[] { true, false })
            {
                Pair pair = BlankPair(322); HostBlankWorld(pair);
                pair.host.applyingEffectAttributionSlot = 2; pair.host.applyingFreezeHitSlot = 3;
                PlayerController user = nullUser ? null : new PlayerController { gameObject = new GameObject() };
                new GameObject().AddComponent<SilencerInstance>().TriggerSilencer(Vector2.zero, 50, 25, null, 0, 0, 0, 0, 140, 15, 0.5f, user, false);
                Check(pair.host.GetRunStats(2).damageDealt == 10 && pair.host.GetRunStats(0).damageDealt == 0 &&
                    pair.host.applyingEffectAttributionSlot == 2 && pair.host.applyingFreezeHitSlot == 3,
                    "native nonprimary or null user preserves caller attribution " + nullUser);
            }
            foreach (bool hostLocal in new[] { false, true })
            {
                Pair pair = BlankPair(322);
                PlayerController user = GameManager.Instance.PrimaryPlayer;
                byte[] packet = hostLocal ? null : RequestBlank(pair);
                HostBlankWorld(pair);
                pair.authority.behaviorSpeculator.Running(new ThrowingBehavior());
                pair.host.applyingEffectAttributionSlot = 2; pair.host.applyingFreezeHitSlot = 3;
                bool threw = false;
                try
                {
                    if (hostLocal) { GameManager.Instance.PrimaryPlayer = user; user.ForceBlank(breaksWalls: false); }
                    else ExecuteRequestedBlank(pair, packet);
                }
                catch (InvalidOperationException error) { threw = error.Message == "native interruption boundary failure"; }
                bool recorded = pair.host.blankLogs.Exists(delegate(string message) { return message.Contains("Blank modifier failed: native interruption boundary failure"); });
                Check(hostLocal ? threw : recorded, "native interruption reaches existing exception boundary " + hostLocal);
                Check(pair.host.applyingEffectAttributionSlot == 2 && pair.host.applyingFreezeHitSlot == 3 && !pair.host.replayingBlank,
                    "native exception restores both blank attribution scopes " + hostLocal);
                Check(pair.authority.healthHaver.calls.Count == (hostLocal ? 0 : 1), "native interruption preserves remote base damage " + hostLocal);
            }
        }
        public static int RunBlankTests()
        {
            Harmony harmony = new Harmony("etgm.blank.native.offline");
            EtgMultiplayerPlugin installer = new EtgMultiplayerPlugin();
            installer.InstallCombatHooks(harmony); installer.InstallBlankHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(BehaviorSpeculator), "Stun"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyStunPrefix"));
            harmony.Patch(AccessTools.Method(typeof(BehaviorSpeculator), "Stun"), postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveStun"));
            harmony.Patch(AccessTools.Method(typeof(GameActorFreezeEffect), "OnEffectApplied"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveFreezeApplied"));
            harmony.Patch(AccessTools.Method(typeof(GameActor), "ApplyEffect"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveBlankEffect"));
            harmony.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveBlankDamage"));
            harmony.Patch(AccessTools.Method(typeof(SilencerInstance), "TriggerSilencer"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveBlankTrigger"));
            harmony.Patch(AccessTools.Method(typeof(SilencerInstance), "ProcessBlankModificationItemAdditionalEffects"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveBlankAdditional"));
            harmony.Patch(AccessTools.Method(typeof(Exploder), "DoRadialDamage"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveGoldRadial"));
            harmony.Patch(AccessTools.Method(typeof(Exploder), "DoRadialKnockback"), prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveGoldKnockback"));
            Case("H3 remote reflection and ammo", delegate {
                Pair pair = BlankPair(322);
                BlankModificationItem item = (BlankModificationItem)PickupObjectDatabase.GetById(322);
                item.RegainAmmoFraction = 0.5f;
                item.BlankReflectsEnemyBullets = true;
                byte[] packet = RequestBlank(pair);
                HostBlankWorld(pair);
                Projectile bullet = new GameObject().AddComponent<Projectile>();
                bullet.Owner = pair.authority;
                bullet.specRigidbody = bullet.gameObject.AddComponent<SpeculativeRigidbody>();
                StaticReferenceManager.projectiles.Add(bullet);
                ExecuteRequestedBlank(pair, packet);
                Check(pair.authority.behaviorSpeculator.nativeStunCalls == 1 && goldRadialCalls.Count == 1,
                    "H3 ammo modifier with null user retains world effects");
                IEnumerator wave = SilencerInstance.wave;
                Check(wave.MoveNext() && bullet.reflections == 1 && bullet.deaths == 0, "H3 remote item reflects enemy bullets");
                Check(bullet.Owner == null && bullet.Shooter == null && !bullet.collidesWithPlayer && bullet.collidesWithEnemies,
                    "H3 null reflection owner retains neutral ownership and friendly collision mask");
                int expansion = 1;
                while (expansion < 5 && wave.MoveNext()) expansion++;
                Check(expansion == 5 && bullet.reflections == 1, "H3 expansion reflects exactly once");
                int tail = 0;
                while (wave.MoveNext()) tail++;
                Check(tail == 5 && bullet.reflections == 1 && bullet.deaths == 0 && !bullet.gameObject.destroyRequested,
                    "H3 tail does not kill reflected bullet");
                Projectile unrelated = new GameObject().AddComponent<Projectile>();
                unrelated.collidesWithPlayer = false; unrelated.collidesWithEnemies = true;
                StaticReferenceManager.projectiles.Add(unrelated);
                GameManager.Instance.PrimaryPlayer.ForceBlank(silent: true, breaksWalls: false);
                while (SilencerInstance.wave.MoveNext()) { }
                Check(bullet.reflections == 1 && bullet.deaths == 0 && !bullet.gameObject.destroyRequested,
                    "H3 second blank leaves reflected bullet alive");
                Check(unrelated.deaths == 1, "H3 unmarked ownerless shot remains blankable");
                StaticReferenceManager.RemoveProjectile(bullet);
                StaticReferenceManager.projectiles.Add(bullet);
                SilencerInstance.DestroyBulletsInRange(Vector2.zero, 25f, true, false);
                Check(bullet.deaths == 1 && !bullet.ImmuneToBlanks, "H3 pooled shot is blankable after deregistration");
                StaticReferenceManager.projectiles.Clear();
            });
            Case("H3 synergy without capability items", delegate {
                Pair pair = BlankPair();
                GameManager.Instance.PrimaryPlayer.elderBlank = true;
                byte[] packet = RequestBlank(pair);
                Check((packet[6] & 0x20) != 0 && packet[32] == 0, "H3 synergy uses flags without synthetic item");
                HostBlankWorld(pair);
                Projectile bullet = new GameObject().AddComponent<Projectile>();
                StaticReferenceManager.projectiles.Add(bullet);
                ExecuteRequestedBlank(pair, packet);
                while (SilencerInstance.wave.MoveNext()) { }
                Check(bullet.reflections == 1 && bullet.deaths == 0, "H3 remote synergy reflects enemy bullets");
                StaticReferenceManager.ForceClearAllStaticMemory();
                StaticReferenceManager.projectiles.Add(bullet);
                SilencerInstance.DestroyBulletsInRange(Vector2.zero, 25f, true, false);
                Check(bullet.deaths == 1, "H3 registry reset releases reflected shot");
            });
            Case("H3 modifier failure isolation", delegate {
                Pair pair = BlankPair(322, 344);
                byte[] packet = RequestBlank(pair);
                HostBlankWorld(pair);
                Action<SilencerInstance, BlankModificationItem, Vector2, PlayerController> original = blankAdditionalEffects;
                int visited = 0;
                blankAdditionalEffects = delegate(SilencerInstance silencer, BlankModificationItem item, Vector2 center, PlayerController user) {
                    visited++;
                    if (visited == 1) throw new InvalidOperationException("one bad modifier");
                    original(silencer, item, center, user);
                };
                try { ExecuteRequestedBlank(pair, packet); }
                finally { blankAdditionalEffects = original; }
                Check(visited == 2 && goldRadialCalls.Count == 1, "H3 bad modifier preserves later item and native clear");
            });
            Case("H3 corridor null room", delegate {
                Pair pair = BlankPair(322);
                byte[] packet = RequestBlank(pair);
                HostBlankWorld(pair);
                GameManager.Instance.Dungeon.data.room = null;
                Projectile ordinary = new GameObject().AddComponent<Projectile>();
                StaticReferenceManager.projectiles.Add(ordinary);
                ExecuteRequestedBlank(pair, packet);
                Check(SilencerInstance.wave.MoveNext() && ordinary.deaths == 1 && ordinary.reflections == 0,
                    "H3 null room still starts ordinary native clear");
                Check(blankAdditionalUsers.Count == 1, "H3 null room skips remote additional effects");
            });
            Case("Gold host native minimum", delegate { GoldNativeDamage(true); });
            Case("Gold remote native minimum", delegate { GoldNativeDamage(false); });
            foreach (bool hostLocal in new[] { false, true })
            {
                bool current = hostLocal;
                Case("Gold counts small silent " + current, delegate { GoldCountsAndSmallRadius(current); });
                Case("Gold native geometry " + current, delegate { GoldGeometry(current); });
                Case("Gold native target eligibility " + current, delegate { GoldTargetEligibility(current); });
                Case("Gold native caps " + current, delegate { GoldDamageCaps(current); });
                Case("Gold native ForceNoDamage " + current, delegate { GoldNoDamage(current); });
                Case("Gold nested context " + current, delegate { GoldNestedScope(current); });
            }
            Case("Gold native exception scope", GoldExceptionScope);
            Case("Gold native health flag branches", GoldHealthFlagBranches);
            Case("322 native transaction", delegate { BlankTransaction(322); });
            Case("344 native transaction", delegate { BlankTransaction(344); });
            Case("duplicate 322", BlankDuplicates);
            Case("native freeze probability", BlankProbability);
            Case("native room and per-item radii", BlankRoomsAndRadius);
            Case("native independent element order", BlankElementOrder);
            Case("native mixed null-user capability", BlankNullUserAndExtraDamage);
            Case("native client local room", BlankClientLocalRoom);
            Case("native null room list", BlankEmptyRoom);
            Case("native attribution boundaries", BlankAttributionBoundaries);
            foreach (bool hostLocal in new[] { false, true })
            {
                bool current = hostLocal;
                Case("native thaw " + current, delegate { BlankThaw(current); });
                Case("native stun interruption " + current, delegate { BlankStunInterruption(current); });
            }
            Console.WriteLine("BLANK checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
public static class BlankEntry
{
    public static int Main(string[] arguments)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string dependency = Path.Combine(arguments[0], new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(dependency) ? Assembly.LoadFrom(dependency) : null;
        };
        try { return EtgMultiplayer.EtgMultiplayerPlugin.RunBlankTests(); }
        catch (Exception error) { Console.WriteLine("FIXTURE-ERROR " + error); return 2; }
    }
}
