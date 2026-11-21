using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mono.Cecil;
using UnityEngine;
using Plugin = EtgMultiplayer.EtgMultiplayerPlugin;
using NativeInstruction = Mono.Cecil.Cil.Instruction;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 right { get { return new Vector2(1, 0); } }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
        public static Vector2 operator *(Vector2 value, float scale)
        { return new Vector2(value.x * scale, value.y * scale); }
        public static float Distance(Vector2 first, Vector2 second)
        { return new Vector2(first.x - second.x, first.y - second.y).magnitude; }
    }
    public class GameObject
    {
        public object component;
        public T GetComponent<T>() where T : class { return component as T; }
    }
}

public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public static readonly GameOptions Options = new GameOptions();
    public PlayerController PrimaryPlayer;
    public bool IsFoyer, IsLoadingLevel;
}
public class GameOptions { public bool IncreaseSpeedOutOfCombat; }
public class GameActor
{
    public delegate void MovementModifier(ref Vector2 voluntary, ref Vector2 involuntary);
    public MovementModifier MovementModifiers;
    public Vector2 CenterPosition;
}
public class AIActor : GameActor { public bool IsMimicEnemy, IsGone; }
public static class StaticReferenceManager { public static List<AIActor> AllEnemies; }
public class PlayerStats { public float MovementSpeed = 6f; }
public enum ColliderType { HitBox }
public class SpeculativeRigidbody
{
    public Vector2 GetUnitCenter(ColliderType kind) { return new Vector2(3, 4); }
}
public class PassiveItem { public string DisplayName; }
public class CompanionItem : PassiveItem { public GameObject ExtantCompanion; }
public class CompanionController { public string name; }
public class SackKnightController
{
    public enum SackKnightPhase { HOLY_KNIGHT }
    public SackKnightPhase CurrentForm;
}
public class PlayerController : GameActor
{
    public HealthHaver healthHaver;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public object CurrentRoom = new object();
    public readonly PlayerStats stats = new PlayerStats();
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public bool IsInCombat = true, IsFalling;
    public int DeathsThisRun, NativeDeathCalls;
    public PlayerController()
    {
        healthHaver = new HealthHaver();
        healthHaver.OnDeath += Die;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    protected virtual void Die(Vector2 direction)
    { NativeDeathCalls++; }
}
public class PlayerSpaceshipController : PlayerController
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    protected override void Die(Vector2 direction)
    { NativeDeathCalls++; }
}
public class HealthHaver
{
    public Action<Vector2> OnPreDeath, OnDeath;
    public float Health;
    public float Armor { get; set; }
    public bool IsVulnerable { get; set; }
    public bool IsDead { get { return Health <= 0 && Armor <= 0; } }
    public int FinalizeCalls, VisualCalls, ExplosionCalls;
    public bool Spaceship;
    public Vector2 lastIncurredDamageDirection = new Vector2(2, -3);
    public readonly List<string> Trace = new List<string>();
    public HealthHaver() { IsVulnerable = true; }
    public float GetCurrentHealth() { return Health; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Die(Vector2 direction)
    {
        Trace.Add("predeath");
        if (OnPreDeath != null) OnPreDeath(direction);
        if (GetCurrentHealth() > 0 || Armor > 0) return;
        IsVulnerable = false;
        Trace.Add("visual");
        VisualCalls++;
        if (Spaceship) ExplosionCalls++;
        FinalizeDeath();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void FinalizeDeath()
    {
        FinalizeCalls++;
        Trace.Add("finalize");
        if (OnDeath != null) OnDeath(lastIncurredDamageDirection);
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool sessionStarted = true, hosting = true, IsClient, ClientRecoveryBlocked;
        public int mySlot = 1;
        public float followLoadTimer = -1;
        public bool pendingStartSeen, localDowned, settlementFinalized, localHeroEligible, localHeroFinished;
        public bool Wiped, PastDuel, SettlementAllowed = true;
        public int DownApplications, Observations, SettlementRequests, SettlementOpens, WipeQueries;
        public int coopWipeReleases;
        public string coopDeathVerdict;
        public Vector2 localDownAnchor;
        public byte localLifePhase;
        public float vitalsSendTimer;
        public readonly FixtureVitals localVitals = new FixtureVitals();
        public float GhostSpeed { get { return localGhostSpeed; } }
        public bool Ready { get { return LocalVitalsReady(); } }
        private bool CoopPastDuelClaimsDeath(PlayerController player) { return PastDuel; }
        private bool CoopTeamWiped(int slot) { WipeQueries++; return Wiped; }
        private string CoopSlotSummary() { return "fixture"; }
        private bool StartNativeGameOverSettlement(PlayerController player, bool death)
        { SettlementRequests++; return SettlementAllowed; }
        private void OpenRegisteredNativeGameOver(GameManager manager) { SettlementOpens++; }
        private void RequestCoopGameOver()
        { SettlementRequests++; if (SettlementAllowed) SettlementOpens++; }
        private void RecoverCoopPitFall(PlayerController player) { }
        private void ProtectCoopPlayer(PlayerController player) { }
        private void ApplyCoopDowningNative(PlayerController player, Action validate)
        { DownApplications++; player.healthHaver.Trace.Add("down"); }
        private void ObserveCoopVitals(int slot, int deaths, bool down, Vector2 anchor, float speed)
        { Observations++; }
        private void LogBoth(string message) { }
    }
    public class FixtureVitals { public int deaths, sequence; public byte flags; }
}

public static class PlayerDeathEntryTests
{
    private sealed class AssertionFailure : Exception
    { public AssertionFailure(string message) : base(message) { } }
    private static int checks, failures, unexpected;
    private static MethodInfo healthContinue, transpiler;
    private static void Require(bool condition, string detail)
    { if (!condition) throw new AssertionFailure(detail); }
    private static void Test(string name, Action action)
    {
        checks++;
        try { action(); Console.WriteLine("PASS " + name); }
        catch (AssertionFailure error) { failures++; Console.WriteLine("FAIL " + name + " " + error.Message); }
        catch (Exception error)
        { unexpected++; Console.WriteLine("UNEXPECTED " + name + " " + error); }
    }
    private static Plugin Reset(bool client, bool ship)
    {
        GameManager.Instance = new GameManager();
        PlayerController player = ship ? new PlayerSpaceshipController() : new PlayerController();
        player.healthHaver.Spaceship = ship;
        GameManager.Instance.PrimaryPlayer = player;
        GameManager.Options.IncreaseSpeedOutOfCombat = false;
        StaticReferenceManager.AllEnemies = new List<AIActor>();
        Plugin.Instance = new Plugin { IsClient = client, hosting = !client, mySlot = client ? 1 : 0 };
        return Plugin.Instance;
    }
    private static void Hit(HealthHaver health)
    { health.Die(new Vector2(7, 8)); }
    private static void AssertOwnedDeath(Plugin plugin, PlayerController player)
    {
        HealthHaver health = player.healthHaver;
        Require(plugin.localDowned && plugin.DownApplications == 1, "downing not applied exactly once");
        Require(plugin.localVitals.deaths == 1 && player.DeathsThisRun == 1, "death counters");
        Require(health.FinalizeCalls == 1 && !health.IsVulnerable, "native finalization or vulnerability missing");
        Require(health.VisualCalls == 0 && health.ExplosionCalls == 0 && player.NativeDeathCalls == 0,
            "native death visual/explosion/player death escaped");
        Require(plugin.GhostSpeed == 9f, "ghost speed not captured before death");
    }
    private static void Behaviour()
    {
        string[] gates = { "recovery", "room", "loading", "pending", "follow", "slot", "hosting" };
        foreach (bool client in new[] { false, true })
        foreach (string gate in gates)
        {
            if (!client && (gate == "pending" || gate == "follow" || gate == "slot")) continue;
            if (client && gate == "hosting") continue;
            bool useClient = client;
            string useGate = gate;
            Test("blocked-" + (client ? "client-" : "host-") + gate, delegate {
                Plugin plugin = Reset(useClient, false);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                if (useGate == "recovery") plugin.ClientRecoveryBlocked = true;
                if (useGate == "room") player.CurrentRoom = null;
                if (useGate == "loading") GameManager.Instance.IsLoadingLevel = true;
                if (useGate == "pending") plugin.pendingStartSeen = true;
                if (useGate == "follow") plugin.followLoadTimer = 1;
                if (useGate == "slot") plugin.mySlot = 0;
                if (useGate == "hosting") plugin.hosting = false;
                Require(!plugin.Ready, "fixture did not block actual LocalVitalsReady");
                Hit(player.healthHaver);
                AssertOwnedDeath(plugin, player);
            });
        }
        foreach (bool client in new[] { false, true })
        foreach (bool ship in new[] { false, true })
        {
            bool useClient = client, useShip = ship;
            Test("local-death-visual-tail-" + client + "-ship-" + ship, delegate {
                Plugin plugin = Reset(useClient, useShip);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                Hit(player.healthHaver);
                AssertOwnedDeath(plugin, player);
            });
        }
        foreach (string boundary in new[] { "offline", "plugin", "manager", "foyer", "primary", "body", "health" })
        {
            string useBoundary = boundary;
            Test("bypass-" + boundary, delegate {
                Plugin plugin = Reset(false, false);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                HealthHaver health = player.healthHaver;
                if (useBoundary == "offline") plugin.sessionStarted = false;
                if (useBoundary == "plugin") Plugin.Instance = null;
                if (useBoundary == "manager") GameManager.Instance = null;
                if (useBoundary == "foyer") GameManager.Instance.IsFoyer = true;
                if (useBoundary == "primary") GameManager.Instance.PrimaryPlayer = null;
                if (useBoundary == "body") player.specRigidbody = null;
                if (useBoundary == "health") player.healthHaver = null;
                Hit(health);
                Require(health.VisualCalls == 1 && health.FinalizeCalls == 1 && player.NativeDeathCalls == 1,
                    "native bypass not preserved");
                Require(!plugin.localDowned && plugin.GhostSpeed == 0, "bypass changed local state");
            });
        }
        Test("bypass-other-player-and-enemy", delegate {
            Plugin plugin = Reset(true, false);
            PlayerController other = new PlayerController();
            HealthHaver enemy = new HealthHaver();
            int enemyDeaths = 0;
            enemy.OnDeath += delegate { enemyDeaths++; };
            Hit(other.healthHaver);
            Hit(enemy);
            Require(other.NativeDeathCalls == 1 && other.healthHaver.VisualCalls == 1,
                "other player death intercepted");
            Require(enemyDeaths == 1 && enemy.VisualCalls == 1 && enemy.FinalizeCalls == 1,
                "enemy finalization intercepted");
            Require(!plugin.localDowned && plugin.GhostSpeed == 0, "nonlocal changed local state");
        });
        foreach (bool armor in new[] { false, true })
        {
            bool useArmor = armor;
            Test("predeath-rescue-" + (armor ? "armor" : "health"), delegate {
                Plugin plugin = Reset(true, false);
                plugin.ClientRecoveryBlocked = true;
                HealthHaver health = GameManager.Instance.PrimaryPlayer.healthHaver;
                int preDeaths = 0, deaths = 0;
                health.OnPreDeath += delegate(Vector2 direction) {
                    Require(direction.x == 7 && direction.y == 8, "OnPreDeath argument");
                    preDeaths++;
                    if (useArmor) health.Armor = 1; else health.Health = 1;
                };
                health.OnDeath += delegate { deaths++; };
                Hit(health);
                Require(preDeaths == 1 && deaths == 0 && health.IsVulnerable, "continuation ran before native rescue");
                Require(!plugin.localDowned && health.FinalizeCalls == 0 && health.VisualCalls == 0,
                    "saved player was downed");
            });
        }
        Test("robot-zero-health-positive-armor-alive", delegate {
            Plugin plugin = Reset(false, false);
            HealthHaver health = GameManager.Instance.PrimaryPlayer.healthHaver;
            health.Armor = 2;
            Hit(health);
            Require(!plugin.localDowned && health.FinalizeCalls == 0 && health.IsVulnerable,
                "armor-only player treated as dead");
            health.Armor = 0;
            Hit(health);
            AssertOwnedDeath(plugin, GameManager.Instance.PrimaryPlayer);
        });
        Test("on-death-observer-order-direction-repeat-down", delegate {
            Plugin plugin = Reset(true, false);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            HealthHaver health = player.healthHaver;
            Action<Vector2> playerDeath = health.OnDeath;
            health.OnDeath = null;
            int before = 0, after = 0;
            health.OnDeath += delegate(Vector2 direction) {
                before++;
                Require(!health.IsVulnerable && health.VisualCalls == 0, "observer saw native visual before dispatch");
                Require(direction.x == 2 && direction.y == -3, "FinalizeDeath must use recorded damage direction");
                health.Trace.Add("observer-before");
            };
            health.OnDeath += playerDeath;
            health.OnDeath += delegate {
                after++;
                Require(plugin.localDowned && player.NativeDeathCalls == 0, "observer after player saw native death");
                health.Trace.Add("observer-after");
            };
            Hit(health);
            Require(string.Join(",", health.Trace.ToArray()) ==
                "predeath,finalize,observer-before,down,observer-after", "event order");
            plugin.ClientRecoveryBlocked = true;
            player.stats.MovementSpeed = 100;
            Hit(health);
            Require(before == 2 && after == 2 && health.FinalizeCalls == 2, "subscriptions lost on repeat");
            Require(plugin.localVitals.deaths == 1 && player.DeathsThisRun == 1 && plugin.DownApplications == 1,
                "repeat death counted twice");
            Require(health.VisualCalls == 0 && player.NativeDeathCalls == 0 && plugin.GhostSpeed == 9,
                "already down observer path escaped or overwrote speed");
        });
        Test("ghost-speed-modifiers-and-mimic", delegate {
            Plugin plugin = Reset(false, false);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.CurrentRoom = null;
            player.IsInCombat = false;
            GameManager.Options.IncreaseSpeedOutOfCombat = true;
            player.MovementModifiers = delegate(ref Vector2 voluntary, ref Vector2 involuntary) {
                voluntary = voluntary * 2;
                involuntary = new Vector2(100, 0);
            };
            Plugin.GhostDownSpeedPrefix(player.healthHaver);
            Require(plugin.GhostSpeed == 27, "out-of-combat voluntary modifier speed");
            StaticReferenceManager.AllEnemies.Add(new AIActor { IsMimicEnemy = true });
            Plugin.GhostDownSpeedPrefix(player.healthHaver);
            Require(plugin.GhostSpeed == 18, "mimic should suppress out-of-combat multiplier");
        });
        Test("already-down-observers-do-not-enter-native-death", delegate {
            Plugin plugin = Reset(true, false);
            plugin.localDowned = true;
            plugin.ClientRecoveryBlocked = true;
            plugin.localVitals.deaths = 4;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.DeathsThisRun = 4;
            HealthHaver health = player.healthHaver;
            int observations = 0;
            health.OnDeath += delegate {
                observations++;
                Require(player.NativeDeathCalls == 0 && health.VisualCalls == 0, "downed observer saw native death");
            };
            Hit(health);
            Require(observations == 1 && health.FinalizeCalls == 1, "downed observers not dispatched");
            Require(plugin.localVitals.deaths == 4 && player.DeathsThisRun == 4 && plugin.DownApplications == 0,
                "already-down death counted again");
        });
        Test("blocked-readiness-does-not-infer-team-wipe", delegate {
            Plugin plugin = Reset(true, false);
            plugin.ClientRecoveryBlocked = true;
            plugin.Wiped = true;
            Hit(GameManager.Instance.PrimaryPlayer.healthHaver);
            Require(plugin.localDowned && plugin.WipeQueries == 0 && plugin.SettlementRequests == 0
                && plugin.SettlementOpens == 0, "unready team snapshot used for settlement");
        });
        Test("ready-wipe-keeps-settlement-handoff", delegate {
            Plugin plugin = Reset(false, false);
            plugin.Wiped = true;
            Hit(GameManager.Instance.PrimaryPlayer.healthHaver);
            Require(plugin.localDowned && plugin.SettlementRequests == 1 && plugin.SettlementOpens == 1,
                "ready wipe handoff lost");
        });
        Test("past-duel-still-claims-player-death", delegate {
            Plugin plugin = Reset(false, false);
            plugin.PastDuel = true;
            Hit(GameManager.Instance.PrimaryPlayer.healthHaver);
            Require(!plugin.localDowned && GameManager.Instance.PrimaryPlayer.NativeDeathCalls == 0,
                "past duel branch lost");
        });
        Test("continuation-return-and-method-shapes", delegate {
            MethodInfo owner = typeof(Plugin).GetMethod("OwnsCoopPlayerDeath", BindingFlags.Instance | BindingFlags.NonPublic);
            Require(owner != null && owner.IsPrivate && owner.ReturnType == typeof(bool)
                && owner.GetParameters().Select(value => value.ParameterType).SequenceEqual(new[] { typeof(PlayerController) }),
                "ownership method signature");
            Require(healthContinue != null && healthContinue.IsPublic && healthContinue.IsStatic
                && healthContinue.ReturnType == typeof(bool)
                && healthContinue.GetParameters().Select(value => value.ParameterType).SequenceEqual(new[] { typeof(HealthHaver) }),
                "continuation signature");
            Require(transpiler != null && transpiler.IsPublic && transpiler.IsStatic
                && transpiler.ReturnType == typeof(IEnumerable<CodeInstruction>)
                && transpiler.GetParameters().Select(value => value.ParameterType).SequenceEqual(
                    new[] { typeof(IEnumerable<CodeInstruction>), typeof(ILGenerator) }), "transpiler signature");
            Plugin plugin = Reset(false, false);
            HealthHaver health = GameManager.Instance.PrimaryPlayer.healthHaver;
            Require((bool)healthContinue.Invoke(null, new object[] { new HealthHaver() }), "enemy must continue");
            Require(!(bool)healthContinue.Invoke(null, new object[] { health }) && health.FinalizeCalls == 1,
                "owned must finalize and return false");
            plugin.sessionStarted = false;
            Require((bool)healthContinue.Invoke(null, new object[] { health }) && health.FinalizeCalls == 1,
                "offline must return true without finalizing");
        });
    }

    private static MethodDefinition NativeMethod(TypeDefinition type, string name)
    { return type.Methods.Single(method => method.Name == name); }
    private static int CallAt(MethodDefinition method, string owner, string name)
    {
        return method.Body.Instructions.Select((instruction, index) => new { instruction, index })
            .Where(value => value.instruction.Operand is MethodReference)
            .Where(value => ((MethodReference)value.instruction.Operand).DeclaringType.FullName == owner
                && ((MethodReference)value.instruction.Operand).Name == name)
            .Select(value => value.index).Single();
    }
    private static bool Calls(NativeInstruction instruction, string name)
    { return instruction.Operand is MethodReference && ((MethodReference)instruction.Operand).Name == name; }
    private static void Native(string path)
    {
        using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(path))
        {
            TypeDefinition health = assembly.MainModule.Types.Single(type => type.FullName == "HealthHaver");
            MethodDefinition death = NativeMethod(health, "Die");
            MethodDefinition finalize = NativeMethod(health, "FinalizeDeath");
            Test("native-death-target-shapes", delegate {
                foreach (string typeName in new[] { "HealthHaver", "PlayerController", "PlayerSpaceshipController" })
                {
                    MethodDefinition method = NativeMethod(assembly.MainModule.Types.Single(type => type.FullName == typeName), "Die");
                    Require(!method.IsStatic && method.ReturnType.FullName == "System.Void"
                        && method.Parameters.Count == 1 && method.Parameters[0].ParameterType.FullName == "UnityEngine.Vector2",
                        typeName + ".Die signature");
                    if (typeName != "HealthHaver") Require(method.IsFamily && method.IsVirtual, "player death virtual dispatch");
                }
                Require(finalize.IsPrivate && !finalize.IsStatic && finalize.Parameters.Count == 0
                    && finalize.ReturnType.FullName == "System.Void", "FinalizeDeath reflection target");
            });
            Test("native-predeath-health-armor-ret-before-vulnerability", delegate {
                int current = CallAt(death, "HealthHaver", "GetCurrentHealth");
                int armor = CallAt(death, "HealthHaver", "get_Armor");
                int vulnerable = CallAt(death, "HealthHaver", "set_IsVulnerable");
                var code = death.Body.Instructions;
                int predeath = code.Select((instruction, index) => new { instruction, index }).Where(value =>
                    value.instruction.Operand is FieldReference && ((FieldReference)value.instruction.Operand).Name == "OnPreDeath")
                    .Select(value => value.index).Last();
                Require(Calls(code[predeath + 2], "Invoke") && predeath + 2 < current, "OnPreDeath Invoke order");
                Require(code[current + 1].OpCode.Code == Mono.Cecil.Cil.Code.Ldc_R4
                    && (float)code[current + 1].Operand == 0 && code[current + 2].OpCode.Code == Mono.Cecil.Cil.Code.Bgt,
                    "health positive return branch");
                Require(code[armor + 1].OpCode.Code == Mono.Cecil.Cil.Code.Ldc_R4
                    && (float)code[armor + 1].Operand == 0 && code[armor + 2].OpCode.Code == Mono.Cecil.Cil.Code.Ble_Un,
                    "armor positive return branch");
                Require(ReferenceEquals(code[current + 2].Operand, code[armor + 3])
                    && code[armor + 3].OpCode.Code == Mono.Cecil.Cil.Code.Ret
                    && ReferenceEquals(code[armor + 2].Operand, code[vulnerable - 2]), "rescue early-return targets");
                Require(current < armor && armor < vulnerable && code[vulnerable - 2].OpCode.Code == Mono.Cecil.Cil.Code.Ldarg_0
                    && code[vulnerable - 1].OpCode.Code == Mono.Cecil.Cil.Code.Ldc_I4_0, "setter must receive false");
                Require(vulnerable < CallAt(death, "SpawnManager", "SpawnVFX")
                    && vulnerable < CallAt(death, "Exploder", "DoDefaultExplosion")
                    && vulnerable < CallAt(death, "HealthHaver", "GetDeathClip")
                    && vulnerable < CallAt(death, "HealthHaver", "FinalizeDeath"), "visual/explosion/finalize tail order");
            });
            Test("native-finalize-dispatches-ondeath-before-destroy", delegate {
                var code = finalize.Body.Instructions;
                Require(((FieldReference)code[1].Operand).Name == "OnDeath"
                    && ((FieldReference)code[4].Operand).Name == "OnDeath"
                    && ((FieldReference)code[6].Operand).Name == "lastIncurredDamageDirection"
                    && Calls(code[7], "Invoke"), "FinalizeDeath OnDeath dispatch changed");
                Require(CallAt(finalize, "UnityEngine.Object", "Destroy") > 7, "destroy before OnDeath");
            });
            Test("native-full-il-transformed-at-exact-boundary", delegate {
                Require(transpiler != null, "product transpiler absent");
                DynamicMethod container = new DynamicMethod("native_death_labels", typeof(void), Type.EmptyTypes);
                ILGenerator generator = container.GetILGenerator();
                Dictionary<NativeInstruction, Label> labels = death.Body.Instructions.ToDictionary(
                    instruction => instruction, instruction => generator.DefineLabel());
                Dictionary<short, OpCode> opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
                    .Where(field => field.FieldType == typeof(OpCode)).Select(field => (OpCode)field.GetValue(null))
                    .ToDictionary(opcode => opcode.Value);
                int setter = CallAt(death, "HealthHaver", "set_IsVulnerable");
                MethodInfo vulnerability = AccessTools.PropertySetter(typeof(HealthHaver), "IsVulnerable");
                List<CodeInstruction> original = new List<CodeInstruction>();
                foreach (NativeInstruction instruction in death.Body.Instructions)
                {
                    object operand = instruction.Operand;
                    if (operand is NativeInstruction) operand = labels[(NativeInstruction)operand];
                    if (operand is NativeInstruction[]) operand = ((NativeInstruction[])operand).Select(target => labels[target]).ToArray();
                    if (Calls(instruction, "set_IsVulnerable")) operand = vulnerability;
                    CodeInstruction mapped = new CodeInstruction(opcodes[instruction.OpCode.Value], operand);
                    mapped.labels.Add(labels[instruction]);
                    original.Add(mapped);
                }
                List<CodeInstruction> changed = ((IEnumerable<CodeInstruction>)transpiler.Invoke(null,
                    new object[] { original, generator })).ToList();
                Require(changed.Count == original.Count + 5, "unexpected insertion size");
                Require(changed[setter + 1].opcode == OpCodes.Ldarg_0
                    && changed[setter + 2].Calls(healthContinue)
                    && changed[setter + 3].opcode == OpCodes.Brtrue
                    && changed[setter + 4].opcode == OpCodes.Ret
                    && changed[setter + 5].opcode == OpCodes.Nop
                    && changed[setter + 5].labels.Contains((Label)changed[setter + 3].operand), "continue/ret/resume branch");
                for (int index = 0; index < original.Count; index++)
                {
                    CodeInstruction actual = changed[index <= setter ? index : index + 5];
                    Require(actual.opcode == original[index].opcode && Equals(actual.operand, original[index].operand)
                        && actual.labels.SequenceEqual(original[index].labels), "native instruction or branch target changed at " + index);
                }
                Console.WriteLine("NATIVE_IL instructions=" + original.Count + " setterIndex=" + setter
                    + " setterOffset=" + death.Body.Instructions[setter].Offset + " mappedSetter=fixture reflection; other operands=Cecil");
            });
        }
    }
    public static int Main(string[] arguments)
    {
        try
        {
            healthContinue = AccessTools.Method(typeof(Plugin), "CoopHealthDeathContinue");
            transpiler = AccessTools.Method(typeof(Plugin), "CoopHealthDeathTranspiler");
            Harmony harmony = new Harmony("etgm.tests.player-death-entry");
            harmony.Patch(AccessTools.Method(typeof(HealthHaver), "Die"),
                prefix: new HarmonyMethod(typeof(Plugin), "GhostDownSpeedPrefix"),
                transpiler: transpiler == null ? null : new HarmonyMethod(transpiler));
            foreach (Type player in new[] { typeof(PlayerController), typeof(PlayerSpaceshipController) })
                harmony.Patch(AccessTools.DeclaredMethod(player, "Die"),
                    prefix: new HarmonyMethod(typeof(Plugin), "CoopPlayerDeathPrefix"));
            Behaviour();
            Native(arguments[0]);
        }
        catch (Exception error) { unexpected++; Console.WriteLine("UNEXPECTED setup " + error); }
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " unexpected=" + unexpected
            + " nativeUnityExecution=false pairing=NONE");
        return unexpected != 0 ? 2 : failures != 0 ? 1 : 0;
    }
}
