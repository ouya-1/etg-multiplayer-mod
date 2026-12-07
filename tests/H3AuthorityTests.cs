using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public static Vector2 zero; }
    public static class Time { public static float unscaledTime; }
}
public struct IntVector2 { }
public class HealthHaver { public bool IsDead; }
public class GameActorEffect { public float duration = 5f; }
public class GameActorCharmEffect : GameActorEffect { }
public class GameActorSpeedEffect : GameActorEffect { public float SpeedMultiplier = 0.5f; }
public class GameActorBleedEffect : GameActorEffect { }
public class GameActorCheeseEffect : GameActorEffect { }
public class GameActor
{
    public HealthHaver healthHaver = new HealthHaver();
    public int applied;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ApplyEffect(GameActorEffect effect, float partial, Projectile projectile) { applied++; }
}
public class PlayerController : GameActor { }
public class AIActor : GameActor
{
    public PlayerController CompanionOwner;
    public bool IsNormalEnemy = true, IsHarmlessEnemy;
    public Vector2 CenterPosition;
    public string EnemyGuid = "00000000000000000000000000000001";
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
}
public class Gun { public int PickupObjectId; }
public class Projectile { public Gun PossibleSourceGun; }
public class GoopDoer { }
public class GoopPlaceable { }
public class TemporaryRadialIgniter { }
public class GameObject
{
    private readonly List<object> components = new List<object>();
    public GameObject(params object[] items) { if (items != null) components.AddRange(items); }
    public T GetComponent<T>() where T : class
    {
        for (int i = 0; i < components.Count; i++)
        {
            T match = components[i] as T;
            if (match != null) return match;
        }
        return null;
    }
}
public class SpawnObjectOnReloadPressed
{
    public GameObject SpawnObject;
    public float tossForce;
    private Gun gun;
    public int writes;
    public void SetGun(Gun value) { gun = value; }
    public T GetComponent<T>() where T : class { return gun as T; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerator DoSpawn(PlayerController user, float angleFromAim) { writes++; yield break; }
}
public enum CoreDamageTypes { None }
public enum DamageCategory { Normal }
public class DeadlyDeadlyGoopManager
{
    public static int writes;
    [MethodImpl(MethodImplOptions.NoInlining)] public void AddGoopCircle() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void AddGoopRing() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void AddGoopLine() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void AddGoopRect() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void RemoveGoopCircle() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void IgniteGoopCircle() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void FreezeGoopCircle() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void ElectrifyGoopCircle() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void IgniteGoopLine() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void FreezeGoopLine() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void ElectrifyGoopLine() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void AddGoopPoints() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public static void DelayedClearGoopsInRadius() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public static void ForceClearGoopsInCell() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void IgniteCell() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void FreezeCell() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void ProcessProjectile() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void AddGoopedPosition(IntVector2 point, float duration, bool splash, int source, int frame) { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void RemoveGoopedPosition(IntVector2 point) { writes++; }
}
public class ItemBoundary
{
    public int writes;
    [MethodImpl(MethodImplOptions.NoInlining)] public void Apply() { writes++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public IEnumerator Spawn() { writes++; yield break; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void Shop(bool value, string reason) { writes++; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, sessionStarted, applyingNetworkGoop, goopNativeInstalling;
        private int myFloor = 1, goopCellHookFailures, sent, earlyCaptured, reloadCaptured;
        private byte lastAction;
        private const byte ClientCharmStatusTrapAction = 0xC3, ClientSpeedStatusTrapAction = 0xC2,
            ClientBleedStatusTrapAction = 0xB9, ClientCheeseStatusTrapAction = 0xB8, EnemyHitWolf = 0x30;
        private static GameActorCharmEffect cachedStandardCharmEffect;
        private static GameActorSpeedEffect cachedStandardSlowEffect;
        private static GameActorBleedEffect cachedStandardBleedEffect;
        private static GameActorCheeseEffect cachedStandardCheeseEffect;
        private readonly Dictionary<HealthHaver, EnemyState> enemies = new Dictionary<HealthHaver, EnemyState>();
        private sealed class EnemyState { public int floor = 1, id; }
        private sealed class DevolverHit { public int id; public List<FreezeHitAction> effects; }
        private sealed class FreezeHitAction { public byte kind; public Guid target; }
        private sealed class DevolverScope { public bool beam; public Projectile projectile; }
        private DevolverScope devolverScope;
        private sealed class WolfHitScope
        {
            public AIActor actor;
            public readonly List<DevolverHit> hits = new List<DevolverHit>();
        }
        private WolfHitScope wolfHitScope;
        private readonly List<int> localMasteryCreditedFloors = new List<int>(), localForgeClearCreditedFloors = new List<int>(),
            fireplaceExtinguishRequestAt = new List<int>(), clientChestFuseTimedOut = new List<int>(), gungeonEggRequestAt = new List<int>();
        private readonly List<int> hiddenFloorCache = new List<int>();
        private bool hiddenFloorHadLivingRemote;
        private void ClearMasteryTemplates() { }
        private void LogBoth(string message) { throw new Exception(message); }
        private bool TryFindEnemy(HealthHaver health, out int id, out EnemyState state)
        {
            id = 0;
            state = null;
            if (health == null || !enemies.TryGetValue(health, out state)) return false;
            id = state.id;
            return true;
        }
        private void SendCustomEnvironmentTrapRequest(int id, Vector2 position, byte action) { sent++; lastAction = action; }
        private void QueueEnemyHit(int id, EnemyState enemy, float damage, Vector2 direction,
            CoreDamageTypes types, DamageCategory category, bool ignore, object collider, bool caps, byte kind)
        {
            wolfHitScope.hits.Add(new DevolverHit { id = id });
        }
        private static void ObserveItemPostfix() { Instance.sent++; }
        [HarmonyPriority(Priority.Low)]
        private static void EarlierReloadCapturePrefix() { Instance.reloadCaptured++; }
        private static bool EarlierStatusPrefix(GameActorEffect effect)
        {
            if (Instance.IsClient && effect is CapturedEffect) { Instance.earlyCaptured++; return false; }
            return true;
        }
        private sealed class CapturedEffect : GameActorEffect { }
        private static void Check(bool passed, string message)
        {
            if (!passed) throw new Exception(message);
            Console.WriteLine("PASS " + message);
        }
        private static void RunGoop(Harmony harmony)
        {
            EtgMultiplayerPlugin plugin = Instance = new EtgMultiplayerPlugin { IsClient = true, sessionStarted = true };
            plugin.InstallGoopAuthorityHooks(harmony);
            DeadlyDeadlyGoopManager manager = new DeadlyDeadlyGoopManager();
            MethodInfo[] methods = typeof(DeadlyDeadlyGoopManager).GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public);
            Check(methods.Length == 19 && plugin.goopCellHookFailures == 0, "BUG04 all nineteen write hooks installed");
            for (int mode = 0; mode < 5; mode++)
            {
                plugin.IsClient = mode != 3;
                plugin.sessionStarted = mode != 4;
                plugin.applyingNetworkGoop = mode == 1;
                plugin.goopNativeInstalling = mode == 2;
                DeadlyDeadlyGoopManager.writes = 0;
                foreach (MethodInfo method in methods)
                {
                    ParameterInfo[] parameters = method.GetParameters();
                    object[] arguments = new object[parameters.Length];
                    for (int index = 0; index < parameters.Length; index++) arguments[index] = Activator.CreateInstance(parameters[index].ParameterType);
                    method.Invoke(manager, arguments);
                }
                Check(DeadlyDeadlyGoopManager.writes == (mode == 0 ? 0 : 19), "BUG04 writes mode " + mode);
            }
            Instance = null;
            Check(GoopClientWritePrefix(), "BUG04 offline no plugin allowed");
        }
        private static void RunItems(Harmony harmony)
        {
            Instance = new EtgMultiplayerPlugin { IsClient = true, sessionStarted = true };
            harmony.Patch(AccessTools.Method(typeof(ItemBoundary), "Apply"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientItemAuthorityPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveItemPostfix"));
            harmony.Patch(AccessTools.Method(typeof(ItemBoundary), "Shop"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientChaffShopStealingPrefix"));
            ItemBoundary item = new ItemBoundary();
            item.Apply();
            Check(item.writes == 0 && Instance.sent == 1,
                "BUG04 item side effects blocked and postfix forwarding survives");
            item.Shop(true, "StunEnemiesInRoomItem");
            Check(item.writes == 0, "BUG06 chaff cannot enable client shop stealing");
            item.Shop(false, "StunEnemiesInRoomItem");
            item.Shop(true, "OtherItem");
            Check(item.writes == 2, "BUG06 other shop transitions remain native");
            Instance.IsClient = false;
            item.Apply(); item.Shop(true, "StunEnemiesInRoomItem");
            Check(item.writes == 4, "BUG04 host item effects remain native");
            Instance.IsClient = true; Instance.sessionStarted = false;
            item.Apply();
            Check(item.writes == 5, "BUG06 offline item effects remain native");

            Instance.IsClient = true; Instance.sessionStarted = true;
            Instance.sent = 0; Instance.reloadCaptured = 0;
            harmony.Patch(AccessTools.Method(typeof(SpawnObjectOnReloadPressed), "DoSpawn",
                new Type[] { typeof(PlayerController), typeof(float) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientSpawnOnReloadPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveItemPostfix"));
            harmony.Patch(AccessTools.Method(typeof(SpawnObjectOnReloadPressed), "DoSpawn",
                new Type[] { typeof(PlayerController), typeof(float) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EarlierReloadCapturePrefix"));
            Patches doSpawnPatches = Harmony.GetPatchInfo(AccessTools.Method(typeof(SpawnObjectOnReloadPressed), "DoSpawn",
                new Type[] { typeof(PlayerController), typeof(float) }));
            int clientSpawnPriority = -1;
            foreach (Patch p in doSpawnPatches.Prefixes)
                if (p.PatchMethod.Name == "ClientSpawnOnReloadPrefix") clientSpawnPriority = p.priority;
            Check(clientSpawnPriority == Priority.Last, "BUG04 reload prefix has Last priority");

            SpawnObjectOnReloadPressed fossil196Reload = new SpawnObjectOnReloadPressed
            {
                SpawnObject = new GameObject(),
                tossForce = 0f
            };
            fossil196Reload.SetGun(new Gun { PickupObjectId = 196 });
            IEnumerator fossilIter = fossil196Reload.DoSpawn(GameManager.Instance.PrimaryPlayer, 0f);
            Check(fossilIter != null && !fossilIter.MoveNext() && fossil196Reload.writes == 0
                && Instance.reloadCaptured == 1 && Instance.sent == 1,
                "BUG04 reload 196 zero-force blocked and earlier capture plus postfix survive");

            object[] goopComponents = { new GoopDoer(), new DeadlyDeadlyGoopManager(), new GoopPlaceable(), new TemporaryRadialIgniter() };
            for (int i = 0; i < goopComponents.Length; i++)
            {
                SpawnObjectOnReloadPressed goopReload = new SpawnObjectOnReloadPressed
                {
                    SpawnObject = new GameObject(goopComponents[i]),
                    tossForce = 0f
                };
                goopReload.SetGun(new Gun { PickupObjectId = 999 });
                IEnumerator goopIter = goopReload.DoSpawn(GameManager.Instance.PrimaryPlayer, 0f);
                Check(goopIter != null && !goopIter.MoveNext() && goopReload.writes == 0,
                    "BUG04 reload goop component blocked " + goopComponents[i].GetType().Name);
            }

            SpawnObjectOnReloadPressed projReload = new SpawnObjectOnReloadPressed
            {
                SpawnObject = new GameObject(new Projectile()),
                tossForce = 5f
            };
            projReload.SetGun(new Gun { PickupObjectId = 196 });
            projReload.DoSpawn(GameManager.Instance.PrimaryPlayer, 0f).MoveNext();
            Check(projReload.writes == 1, "BUG04 reload projectile passes");

            SpawnObjectOnReloadPressed nonGoopTossedReload = new SpawnObjectOnReloadPressed
            {
                SpawnObject = new GameObject(),
                tossForce = 5f
            };
            nonGoopTossedReload.SetGun(new Gun { PickupObjectId = 999 });
            nonGoopTossedReload.DoSpawn(GameManager.Instance.PrimaryPlayer, 0f).MoveNext();
            Check(nonGoopTossedReload.writes == 1, "BUG04 reload non-goop tossed passes");

            SpawnObjectOnReloadPressed gun550Reload = new SpawnObjectOnReloadPressed
            {
                SpawnObject = new GameObject(new GoopDoer()),
                tossForce = 5f
            };
            gun550Reload.SetGun(new Gun { PickupObjectId = 550 });
            gun550Reload.DoSpawn(GameManager.Instance.PrimaryPlayer, 0f).MoveNext();
            Check(gun550Reload.writes == 1, "BUG04 reload gun 550 passes");

            SpawnObjectOnReloadPressed nullObjReload = new SpawnObjectOnReloadPressed { SpawnObject = null, tossForce = 5f };
            nullObjReload.DoSpawn(GameManager.Instance.PrimaryPlayer, 0f).MoveNext();
            IEnumerator nullResult = null;
            Check(nullObjReload.writes == 1 && ClientSpawnOnReloadPrefix(null, ref nullResult),
                "BUG04 reload null passes");

            Instance.IsClient = false;
            fossil196Reload.DoSpawn(GameManager.Instance.PrimaryPlayer, 0f).MoveNext();
            Instance.IsClient = true; Instance.sessionStarted = false;
            fossil196Reload.DoSpawn(GameManager.Instance.PrimaryPlayer, 0f).MoveNext();
            Check(fossil196Reload.writes == 2, "BUG04 reload host and offline pass");
        }
        private static void RunWolf()
        {
            EtgMultiplayerPlugin plugin = Instance = new EtgMultiplayerPlugin { IsClient = true, sessionStarted = true };
            AIActor wolf = new AIActor { CompanionOwner = GameManager.Instance.PrimaryPlayer };
            AIActor enemy = new AIActor();
            plugin.enemies.Add(enemy.healthHaver, new EnemyState { id = 7 });
            GameActorEffect effect = new GameActorEffect();
            ApplyWolfDebuff(enemy, effect, 1f, null, wolf);
            Check(enemy.applied == 0, "BUG05 absent wolf scope blocks local debuff");
            plugin.wolfHitScope = new WolfHitScope { actor = wolf };
            ApplyWolfDebuff(enemy, effect, 1f, null, wolf);
            Check(plugin.wolfHitScope.hits.Count == 1 && plugin.wolfHitScope.hits[0].effects[0].kind == 8,
                "BUG05 active wolf scope queues authoritative debuff");
            plugin.wolfHitScope = null;
            plugin.IsClient = false;
            ApplyWolfDebuff(enemy, effect, 1f, null, wolf);
            plugin.IsClient = true; plugin.sessionStarted = false;
            ApplyWolfDebuff(enemy, effect, 1f, null, wolf);
            plugin.sessionStarted = true; wolf.CompanionOwner = new PlayerController();
            ApplyWolfDebuff(enemy, effect, 1f, null, wolf);
            Check(enemy.applied == 3, "BUG05 host offline and other wolf remain native");
        }
        private static void RunStatus(Harmony harmony)
        {
            EtgMultiplayerPlugin plugin = Instance = new EtgMultiplayerPlugin { IsClient = true, sessionStarted = true };
            harmony.Patch(AccessTools.Method(typeof(GameActor), "ApplyEffect"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EarlierStatusPrefix"));
            harmony.Patch(AccessTools.Method(typeof(GameActor), "ApplyEffect"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ClientEnemyStatusEffectPrefix"));
            AIActor enemy = new AIActor();
            plugin.enemies.Add(enemy.healthHaver, new EnemyState { id = 7 });
            enemy.ApplyEffect(new GameActorEffect(), 1f, null);
            Check(enemy.applied == 0 && plugin.sent == 0, "BUG06 tracked unknown effect cannot mutate client enemy");
            AIActor companion = new AIActor { CompanionOwner = GameManager.Instance.PrimaryPlayer };
            plugin.enemies.Add(companion.healthHaver, new EnemyState { id = 8 });
            AIActor untracked = new AIActor();
            AIActor oldFloor = new AIActor();
            plugin.enemies.Add(oldFloor.healthHaver, new EnemyState { id = 9, floor = 2 });
            GameActor player = GameManager.Instance.PrimaryPlayer;
            companion.ApplyEffect(new GameActorEffect(), 1f, null);
            untracked.ApplyEffect(new GameActorEffect(), 1f, null);
            oldFloor.ApplyEffect(new GameActorEffect(), 1f, null);
            player.ApplyEffect(new GameActorEffect(), 1f, null);
            Check(companion.applied == 1 && untracked.applied == 1 && oldFloor.applied == 1 && player.applied == 1,
                "BUG06 companions players untracked and other floors remain native");
            Time.unscaledTime = 10f;
            enemy.ApplyEffect(new GameActorCharmEffect(), 1f, null);
            Check(enemy.applied == 0 && plugin.sent == 1 && plugin.lastAction == ClientCharmStatusTrapAction,
                "BUG07 charm forwarded before native suppression");
            enemy.ApplyEffect(new GameActorCharmEffect(), 1f, null);
            Check(plugin.sent == 1 && enemy.applied == 0, "BUG07 duplicate charm still blocked without repeat request");
            enemy.ApplyEffect(new GameActorSpeedEffect(), 1f, null);
            Check(plugin.sent == 2 && plugin.lastAction == ClientSpeedStatusTrapAction && enemy.applied == 0,
                "BUG07 speed forwarded before native suppression");
            enemy.ApplyEffect(new GameActorBleedEffect(), 1f, null);
            Check(plugin.sent == 3 && plugin.lastAction == ClientBleedStatusTrapAction && enemy.applied == 0,
                "BUG07 bleed forwarded before native suppression");
            enemy.ApplyEffect(new GameActorCheeseEffect(), 1f, null);
            Check(plugin.sent == 4 && plugin.lastAction == ClientCheeseStatusTrapAction && enemy.applied == 0,
                "BUG07 cheese forwarded before native suppression");
            enemy.ApplyEffect(new CapturedEffect(), 1f, null);
            Check(plugin.earlyCaptured == 1 && plugin.sent == 4 && enemy.applied == 0,
                "BUG07 earlier capture prevents duplicate Last priority forwarding");
            plugin.IsClient = false;
            enemy.ApplyEffect(new GameActorEffect(), 1f, null);
            plugin.IsClient = true; plugin.sessionStarted = false;
            enemy.ApplyEffect(new GameActorEffect(), 1f, null);
            Check(enemy.applied == 2, "BUG06 host and offline effects remain native");
        }
        private static void RunReset()
        {
            EtgMultiplayerPlugin plugin = Instance = new EtgMultiplayerPlugin();
            string[] floors = { "remoteMimicPassiveTrackedFloor", "clientMimicChestBrokenFloor", "replayedMagazineRackFloor",
                "remoteYellowChamberFloor", "clientAuraFloor", "clientLocalGunDepletionChestFloor", "clientReloadAuraFloor",
                "clientHammerAuraFloor", "clientBloodthirstFloor", "clientDirectStunFloor", "clientBeamGoopFloor",
                "clientGoopDoerFloor", "clientBlackRevolverFloor", "clientStatusEffectFloor", "clientBeamTransmogFloor",
                "clientOnKillSynergyFloor" };
            string[] containers = { "clientMimicChestBrokenIds", "localMagazineRackIds", "replayedMagazineRackIds",
                "remoteYellowChamberCharmed", "remoteYellowChamberSlotsScratch", "clientAuraPendingDamage", "clientAuraLastFlushAt",
                "clientItemReplicaTargets", "hostRelodestoneTokens", "hostFortuneFavorTokens", "clientLocalGunDepletionChestIds",
                "clientReloadAuraPendingDamage", "clientReloadAuraLastFlushAt", "clientHammerPendingDamage", "clientHammerLastFlushAt",
                "clientBloodthirstPendingDamage", "clientBloodthirstLastFlushAt", "clientBloodthirstHitAt", "clientDirectStunLastSentAt",
                "clientBeamGoopLastSentAt", "clientBeamGoopScratchBones", "clientGoopDoerSentEnemies", "clientBlackRevolverRedirectedIds",
                "clientCharmStatusLastSentAt", "clientSpeedStatusLastSentAt", "clientBeamTransmogSentEnemies",
                "clientOnKillSynergyGunByEnemy", "clientOnKillSynergyAtByEnemy" };
            foreach (string field in floors) AccessTools.Field(typeof(EtgMultiplayerPlugin), field).SetValue(plugin, 1);
            foreach (string field in containers)
            {
                object collection = AccessTools.Field(typeof(EtgMultiplayerPlugin), field).GetValue(plugin);
                Type[] types = collection.GetType().GetGenericArguments();
                object[] values = new object[types.Length];
                for (int index = 0; index < types.Length; index++) values[index] = Activator.CreateInstance(types[index]);
                collection.GetType().GetMethod("Add", types).Invoke(collection, values);
            }
            plugin.remoteMimicRingHeldOnFloor = plugin.remoteMimicToothHeldOnFloor = true;
            plugin.ClearMasteryAndHiddenFloorState();
            foreach (string field in floors)
                Check((int)AccessTools.Field(typeof(EtgMultiplayerPlugin), field).GetValue(plugin) == int.MinValue, "BUG09 reset " + field);
            foreach (string field in containers)
            {
                object collection = AccessTools.Field(typeof(EtgMultiplayerPlugin), field).GetValue(plugin);
                Check((int)collection.GetType().GetProperty("Count").GetValue(collection, null) == 0, "BUG09 clear " + field);
            }
            Check(!plugin.remoteMimicRingHeldOnFloor && !plugin.remoteMimicToothHeldOnFloor, "BUG09 mimic floor flags reset");
            plugin.clientGoopDoerSentEnemies.Add(3);
            plugin.ClearMasteryAndHiddenFloorState();
            Check(plugin.clientGoopDoerSentEnemies.Add(3), "BUG09 same floor same enemy accepted after restart");
        }
        private static void CheckHotPaths()
        {
            using (ModuleDefinition module = ModuleDefinition.ReadModule(Assembly.GetExecutingAssembly().Location))
            {
                TypeDefinition type = module.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
                foreach (string name in new string[] { "GoopClientWritePrefix", "ClientItemAuthorityPrefix",
                    "ClientChaffShopStealingPrefix", "ClientEnemyStatusEffectPrefix" })
                {
                    MethodDefinition selected = null;
                    foreach (MethodDefinition method in type.Methods) if (method.Name == name) selected = method;
                    Check(selected != null, "Cecil found " + name);
                    foreach (Instruction instruction in selected.Body.Instructions)
                    {
                        if (instruction.OpCode == OpCodes.Newobj || instruction.OpCode == OpCodes.Newarr || instruction.OpCode == OpCodes.Box)
                            throw new Exception("Hot path allocation " + name);
                        MethodReference called = instruction.Operand as MethodReference;
                        if (called != null && (called.DeclaringType.Namespace.StartsWith("System.Reflection")
                            || called.DeclaringType.Namespace.StartsWith("System.Linq"))) throw new Exception("Hot path reflection/LINQ " + name);
                    }
                    Console.WriteLine("PASS Cecil no allocation reflection LINQ boxing " + name);
                }
            }
        }
        public static int Main()
        {
            try
            {
                Harmony harmony = new Harmony("etgm.h3.authority.regression");
                RunGoop(harmony); RunItems(harmony); RunWolf(); RunStatus(harmony); RunReset(); CheckHotPaths();
                Console.WriteLine("SUMMARY PASS H3 authority");
                return 0;
            }
            catch (Exception exception) { Console.WriteLine("FAIL " + exception.Message); return 1; }
        }
    }
}
