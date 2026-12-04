using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { }
    public struct Vector3 { public int x; }
    public static class Time { public static float unscaledTime; }
}

namespace Dungeonator
{
    public struct IntVector2
    {
        public int x, y;
        public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    }
    public sealed class RoomArea { public IntVector2 basePosition; }
    public sealed class RoomHandler { public RoomArea area = new RoomArea(); public bool RevealedOnMap; }
    public sealed class RoomData { public readonly List<RoomHandler> rooms = new List<RoomHandler>(); }
    public sealed class Dungeon { public static bool IsGenerating; public RoomData data = new RoomData(); }
    public static class RoomLookup
    {
        public static RoomHandler GetAbsoluteRoom(this Vector3 position)
        { return GameManager.Instance.Dungeon.data.rooms.Find(room => room.area.basePosition.x == position.x); }
    }
}

public sealed class GameManager
{
    public bool IsLoadingLevel, IsFoyer;
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public readonly Dungeon Dungeon = new Dungeon();
    public readonly PlayerController PrimaryPlayer = new PlayerController();
    public readonly PlayerController SecondaryPlayer = new PlayerController();
}
public static class StringTableManager { public static string GetEnemiesString(string name) { return name; } }
public sealed class Minimap
{
    public static Minimap Instance;
    public void RevealMinimapRoom(RoomHandler room, bool first, bool second, bool third) { }
}
public class GameActor { }
public class PlayerController : GameActor { public readonly PlayerStats stats = new PlayerStats(); }
public sealed class PlayerStats
{
    public enum StatType { DamageToBosses }
    public float boss = 2f;
    public float GetStatValue(StatType stat) { return boss; }
}
public sealed class AIActor : GameActor { public bool IgnoreForRoomClear, IsHarmlessEnemy; public HealthHaver healthHaver; }
public sealed class HealthHaver
{
    public bool IsBoss, IsDead;
    public float GetCurrentHealth() { return 200f; }
}
public sealed class SpeculativeRigidbody { public HealthHaver healthHaver; }
public sealed class PixelCollider { }
public enum CoreDamageTypes { None }
public enum DamageCategory { Normal }
public sealed class ExplosiveModifier { }
public static class StaticReferenceManager { public static readonly List<Projectile> AllProjectiles = new List<Projectile>(); }
public sealed class Projectile
{
    public bool explosive;
    public int deaths;
    public GameActor Owner;
    public event Action<Projectile> OnDestruction;
    public int Watchers { get { return OnDestruction == null ? 0 : OnDestruction.GetInvocationList().Length; } }
    public static explicit operator bool(Projectile projectile) { return projectile != null; }
    public T GetComponent<T>() where T : class { return explosive ? new ExplosiveModifier() as T : null; }
    public void DieInAir(bool suppress = false, bool actors = true, bool projectiles = true, bool early = false)
    { deaths++; StaticReferenceManager.AllProjectiles.Remove(this); if (OnDestruction != null) OnDestruction(this); }
    [MethodImpl(MethodImplOptions.NoInlining)] public void OnDestroy() { deaths++; }
}
public partial class BombCompanionAppItem { }
public sealed class Gun
{
    public GameActor CurrentOwner;
    [MethodImpl(MethodImplOptions.NoInlining)] public void DealSwordDamageToEnemy(Action body) { body(); }
}
public sealed class BilliardsStickItem
{
    public GameActor Owner;
    [MethodImpl(MethodImplOptions.NoInlining)] public void HandleHitEnemyHitEnemy(SpeculativeRigidbody body, Action effect) { effect(); }
}
public sealed class KilledEnemiesBecomeProjectileModifier
{
    public Projectile projectile;
    [MethodImpl(MethodImplOptions.NoInlining)] public void HandleHitEnemyHitEnemy(SpeculativeRigidbody body, Action effect) { effect(); }
}
public sealed class PlayerOrbital
{
    public PlayerController Owner;
    [MethodImpl(MethodImplOptions.NoInlining)] public void HandleRigidbodyCollision(Action body) { body(); }
    [MethodImpl(MethodImplOptions.NoInlining)] public void HandleTriggerCollisionExplosion(Action body) { body(); }
}
public class AppliedEffectBase
{
    public Projectile source;
    public T GetComponent<T>() where T : class { return source as T; }
}
public sealed class DelayedExplosiveBuff : AppliedEffectBase
{
    public IEnumerator iterator;
    public Action tick;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Initialize(AppliedEffectBase source) { iterator = ApplyModification(); }
    [MethodImpl(MethodImplOptions.NoInlining)] private IEnumerator ApplyModification() { yield return null; tick(); }
}
public sealed class Exploder
{
    [MethodImpl(MethodImplOptions.NoInlining)] public IEnumerator HandleExplosion(Action body) { yield return null; body(); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private const int MaxPeers = 3;
        private const byte EnemyHitNativePlayerSword = 0x80, EnemyHitNativePlayerRoll = 0x0C, EnemyHitNativePlayerFrozenRoll = 0x24;
        private const string MineCartCrushSource = "Minecart Damage";
        private bool IsClient, sessionStarted = true, hosting = true, settlementFinalized, settlementPending, CheckpointLocalBlocked;
        private int mySlot = 1, myFloor = 1, hostFloorCounter = 1, applyingHitSlot = -1, applyingEffectAttributionSlot = -1, applyingEffectSlot = -1, effectCauseSlot = -1;
        private float effectCauseUntil, queuedDamage;
        private int? healthEffectDamageSlot;
        private HealthHaver devolvingHealth;
        private readonly Guid wireSessionId = Guid.NewGuid();
        private uint sessionEpoch = 1;
        private readonly Guid[] participants = {Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()};
        private sealed class EnemyState { public AIActor actor; public int floor = 1; public bool deathObserved; public Guid deathParticipant; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private sealed class NetworkProjectile { public Projectile projectile; public uint birthGroupKey; public byte terminalEffects; }
        private sealed class BirthLedger { public void NotePrepareFailed(uint group, uint id, float now) { } }
        private readonly BirthLedger birthGroupLedger = new BirthLedger();
        private readonly Dictionary<Projectile, uint> preparedProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<uint, NetworkProjectile> preparedProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly HashSet<uint> preparedHideStates = new HashSet<uint>();
        private readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        private readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        private readonly HashSet<uint> localProjectileContacts = new HashSet<uint>(), removedProjectileIds = new HashSet<uint>();
        private int birthGroupPrepareFailures;
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static bool IsGhostDamage(HealthHaver health, string source) { return false; }
        private static bool ShadowPlayerSuppressesDamage(HealthHaver health, string source) { return false; }
        private bool ShouldSuppressTrapDamageForRescue(HealthHaver health, string source, DamageCategory category) { return false; }
        private bool BeforePlayerDamage(HealthHaver health, ref object state) { return false; }
        private bool LocalCartCrushDamage(HealthHaver health) { return false; }
        private int SessionPlayerCount() { return 2; }
        private int EnvironmentAttributionSlot() { return -1; }
        private Guid ParticipantForSlot(int slot) { return participants[slot]; }
        private void QueueEnemyHit(int id, EnemyState state, float damage, Vector2 direction, CoreDamageTypes types, DamageCategory category,
            bool ignore, PixelCollider collider, bool caps, byte flags, float force) { queuedDamage = damage; }
        private void LogBoth(string text) { }
        private void ForgetShadowProjectile(Projectile projectile) { }
        private void RetireHostProjectileReflection(Projectile projectile, bool destroyUnsettled = true) { }
        private void ForgetLocalPlayerShot(Projectile projectile) { }
        private void QueueProjectileContact(uint id, bool early) { }
        private void RetireMineFlayerTrail(uint id) { }
        private void RememberClientReflectionProjection(Projectile projectile, uint id) { }
        private void StopRemoteProjectilePresentation(Projectile projectile, bool terminal, int effects, bool died) { }
        private void RestoreReusedComponentState(Projectile projectile) { }
        private void RemoveHostProjectile(uint id) { }

        private static int checks, failures;
        private static void Check(bool result, string name)
        { checks++; if (!result) { Console.WriteLine("FAIL " + name); failures++; } }

        private static EtgMultiplayerPlugin New(bool client = false)
        { return Instance = new EtgMultiplayerPlugin { IsClient = client, hosting = !client }; }

        private static Projectile AddProjectile(bool explosive)
        {
            var projectile = new Projectile { explosive = explosive };
            StaticReferenceManager.AllProjectiles.Add(projectile);
            return projectile;
        }

        private static void BombAndWatch(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(BombCompanionAppItem), "DoEffect"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BombCompanionAppProjectileTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Projectile), "OnDestroy"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "OnWatchedProjectileDestroying"));
            var client = New(true);
            Projectile local = AddProjectile(true), remote = AddProjectile(true), prepared = AddProjectile(true), plain = AddProjectile(false);
            client.remoteProjectileIds.Add(remote, 1);
            client.preparedProjectileIds.Add(prepared, 2);
            new BombCompanionAppItem().DoEffect();
            Check(remote.deaths == 0 && prepared.deaths == 0, "iBomb keeps replicated bullets");
            Check(local.deaths == 1 && plain.deaths == 0, "native iBomb still kills local explosive only");
            New();
            Projectile authority = AddProjectile(true);
            RetireBombCompanionAppProjectiles();
            Check(authority.deaths == 1 && plain.deaths == 0, "authority iBomb snapshots and retires explosive projectiles only");

            Projectile teardown = AddProjectile(false);
            Instance.WatchProjectile(teardown); Instance.WatchProjectile(teardown);
            Instance.firedShotSources.Add(teardown, 12);
            Check(teardown.Watchers == 1, "watch registration deduplicates callback");
            teardown.OnDestroy();
            Check(!Instance.watchedProjectiles.Contains(teardown) && teardown.Watchers == 0
                && !Instance.firedShotSources.ContainsKey(teardown), "actual OnDestroy forgets source and detaches watcher");
            Instance.WatchProjectile(teardown); teardown.DieInAir();
            Check(!Instance.watchedProjectiles.Contains(teardown) && teardown.Watchers == 0, "pooled native death detaches watcher before reuse");
        }

        private static byte[] RoomPacket(uint sequence, int room, int enemies, bool sealedRoom)
        {
            byte[] packet = new byte[20]; packet[6] = 1;
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes((short)room), 0, packet, 12, 2);
            packet[16] = (byte)(sealedRoom ? 1 : 0);
            Array.Copy(BitConverter.GetBytes((ushort)enemies), 0, packet, 18, 2);
            return packet;
        }

        private bool pendingStartSeen;
        private float followLoadTimer = -1f;

        private static void Rooms()
        {
            var client = New(true);
            for (int room = 1; room <= 3; room++)
                GameManager.Instance.Dungeon.data.rooms.Add(new RoomHandler { area = new RoomArea { basePosition = new IntVector2(room, 0) } });
            int first = NetworkRoomKey(new IntVector2(1, 0)), second = NetworkRoomKey(new IntVector2(2, 0)), third = NetworkRoomKey(new IntVector2(3, 0));
            client.HandleRoomState(RoomPacket(1, 1, 2, true));
            client.HandleRoomState(RoomPacket(2, 1, 0, false));
            Check(client.ConsumeClientRoomClear(first, client.networkRooms[first]), "accepted enemy count survives two packets before a frame");
            client.HandleRoomState(RoomPacket(1, 1, 2, true));
            Check(!client.ConsumeClientRoomClear(first, client.networkRooms[first]), "old snapshot cannot rearm a clear");
            client.HandleRoomState(RoomPacket(1, 2, 0, false));
            client.NoteClientRoomClearBirth(4, new AIActor(), new Vector3 { x = 2 });
            client.NoteClientRoomClearBirth(5, new AIActor(), new Vector3 { x = 2 });
            client.NoteClientRoomClearTerminal(4, false);
            Check(!client.ConsumeClientRoomClear(second, client.networkRooms[second]), "old open and a live enemy cannot clear room");
            client.HandleRoomState(RoomPacket(2, 2, 0, false));
            Check(!client.ConsumeClientRoomClear(second, client.networkRooms[second]), "authority open alone is insufficient for live tracked birth");
            client.NoteClientRoomClearTerminal(5, false);
            Check(client.ConsumeClientRoomClear(second, client.networkRooms[second]) && !client.ConsumeClientRoomClear(second, client.networkRooms[second]),
                "birth terminal and authority open apply one fallback clear");
            client.NoteClientRoomClearBirth(7, new AIActor { IgnoreForRoomClear = true }, new Vector3 { x = 3 });
            client.NoteClientRoomClearTerminal(7, false);
            client.HandleRoomState(RoomPacket(3, 3, 0, false));
            Check(!client.ConsumeClientRoomClear(third, client.networkRooms[third]), "empty shop and ignored actor never clear");
            client.NoteClientRoomClearBirth(8, new AIActor(), new Vector3 { x = 3 });
            client.NoteClientRoomClearTerminal(8, true);
            client.HandleRoomState(RoomPacket(4, 3, 0, false));
            Check(!client.ConsumeClientRoomClear(third, client.networkRooms[third]), "silent retire is not a combat terminal");
        }

        private static void Attribution(Harmony harmony)
        {
            InstallNativeCombatOwnerHooks(harmony);
            var host = New();
            var gun = new Gun { CurrentOwner = GameManager.Instance.PrimaryPlayer };
            var billiards = new BilliardsStickItem();
            var body = new SpeculativeRigidbody { healthHaver = new HealthHaver() };
            host.nativeCombatDeathOwners.Add(body.healthHaver, host.participants[2]);
            var target = new HealthHaver();
            host.enemyStates.Add(1, new EnemyState { actor = new AIActor { healthHaver = target } });
            gun.DealSwordDamageToEnemy(delegate {
                Check(host.NativeCombatOwnerSlot() == 0, "sword scope identifies local owner without name");
                try { billiards.HandleHitEnemyHitEnemy(body, delegate {
                    object hit = null;
                    NetworkDamagePrefix(target, 1f, new Vector2(), "Pinball", CoreDamageTypes.None,
                        DamageCategory.Normal, false, null, false, ref hit);
                    Check(hit is DamageObservation && ((DamageObservation)hit).slot == 2,
                        "nested Pinball takes corpse participant over outer sword");
                    throw new InvalidOperationException(); }); }
                catch (InvalidOperationException) { }
                Check(host.NativeCombatOwnerSlot() == 0, "exception restores outer sword owner");
            });
            Check(!host.NativeCombatOwnerSlot().HasValue, "sword finalizer clears top level");
            IEnumerator nested = null;
            var orbital = new PlayerOrbital { Owner = GameManager.Instance.PrimaryPlayer };
            orbital.HandleTriggerCollisionExplosion(delegate {
                nested = new Exploder().HandleExplosion(delegate { Check(host.NativeCombatOwnerSlot() == 0, "orbital explosion retains owner across yield"); });
            });
            Check(nested.MoveNext() && !host.NativeCombatOwnerSlot().HasValue, "orbital yield restores ambient scope");
            Check(!nested.MoveNext(), "orbital iterator completes");
            host.applyingHitSlot = 1;
            var delayed = new DelayedExplosiveBuff { tick = delegate { Check(host.NativeCombatOwnerSlot() == 1, "delayed buff retains authoritative hit owner"); } };
            delayed.Initialize(new AppliedEffectBase());
            host.applyingHitSlot = -1;
            Check(delayed.iterator.MoveNext() && !host.NativeCombatOwnerSlot().HasValue && !delayed.iterator.MoveNext(), "delayed moves do not leak attribution");
            var client = New(true);
            var boss = new HealthHaver { IsBoss = true };
            client.enemyStates.Add(1, new EnemyState { actor = new AIActor { healthHaver = boss } });
            object observation = null;
            client.BeforeEnemyDamage(boss, 10f, new Vector2(), "primaryplayer", CoreDamageTypes.None, DamageCategory.Normal,
                false, null, false, EnemyHitInstantSingle, ref observation);
            Check(client.queuedDamage == 20f, "instant single uses sender boss factor");
            GameManager.Instance.PrimaryPlayer.stats.boss = 3f;
            Check(TestHandleEnemyHitBoss(client.queuedDamage) == 20f && TestDrainDeferredHostHitsBoss(client.queuedDamage) == 20f,
                "instant single replay never multiplies with host boss factor");
        }

        public static int Main()
        {
            string stage = "Harmony";
            try
            {
                var harmony = new Harmony("etgm.test.redteam.combat.20261203");
                stage = "iBomb / watch"; BombAndWatch(harmony);
                stage = "rooms"; Rooms();
                stage = "attribution"; Attribution(harmony);
                Console.WriteLine("REDTEAM_COMBAT checks={0} failures={1} realHarmony=true unity=false", checks, failures);
                return failures == 0 ? 0 : 1;
            }
            catch (Exception error)
            {
                Console.WriteLine("ERROR " + stage);
                for (Exception current = error; current != null; current = current.InnerException)
                    Console.WriteLine(current.GetType().FullName + ": " + current.Message);
                return 2;
            }
        }
    }
}
