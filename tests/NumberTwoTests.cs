using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace HarmonyLib
{
    public sealed class CodeInstruction
    {
        public OpCode opcode;
        public object operand;
        public readonly List<Label> labels = new List<Label>();
        public CodeInstruction(OpCode opcode, object operand = null) { this.opcode = opcode; this.operand = operand; }
        public CodeInstruction(CodeInstruction original)
        {
            opcode = original.opcode;
            operand = original.operand;
            labels.AddRange(original.labels);
        }
        public bool Calls(MethodInfo method)
        {
            return (opcode == OpCodes.Call || opcode == OpCodes.Callvirt) && Equals(operand, method);
        }
    }
    public static class AccessTools
    {
        private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public static MethodInfo Method(Type type, string name, Type[] parameters = null)
        {
            return parameters == null ? type.GetMethod(name, Flags) : type.GetMethod(name, Flags, null, parameters, null);
        }
        public static MethodInfo PropertyGetter(Type type, string name) { return type.GetProperty(name, Flags).GetGetMethod(true); }
    }
}

public enum CustomSynergyType { THE_TRUE_HERO = 209 }
public sealed class HealthHaver { public bool IsDead { get; set; } }
public class PassiveItem { public float moveBonus; public float damageMultiplier = 1f; }
public sealed class CoopPassiveItem : PassiveItem
{
    public readonly float movement = 2f;
    public readonly float damage = 1.409999966621399f;
}
public sealed class PlayerController
{
    public HealthHaver healthHaver { get; set; }
    public bool IsGhost { get; set; }
    public PlayerStats stats = new PlayerStats();
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public bool trueHero;
    public PlayerController() { healthHaver = new HealthHaver(); }
    public bool HasActiveBonusSynergy(CustomSynergyType synergy, bool useVanilla = false)
    {
        return synergy == CustomSynergyType.THE_TRUE_HERO && trueHero;
    }
}
public sealed class PlayerStats
{
    public int recalculations;
    public float movement = 7f;
    public float damage = 10f;
    public void RecalculateStats(PlayerController player)
    {
        recalculations++;
        movement = 7f;
        damage = 10f;
        foreach (PassiveItem item in player.passiveItems)
        {
            movement += item.moveBonus;
            damage *= item.damageMultiplier;
            CoopPassiveItem numberTwo = item as CoopPassiveItem;
            if (numberTwo != null && EtgMultiplayer.EtgMultiplayerPlugin.NumberTwoActive(player))
            {
                movement += numberTwo.movement;
                damage *= numberTwo.damage;
            }
        }
    }
}
public sealed class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance { get; set; }
    public static bool HasInstance { get { return Instance != null; } }
    public GameType CurrentGameType { get; set; }
    public PlayerController PrimaryPlayer { get; set; }
}

namespace EtgMultiplayer
{
    internal enum CoopRevivalKind : byte
    {
        Ordinary,
        FriendshipCookie,
        HeroSacrifice,
        Chest,
        ChestImmediate,
        Boss
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer
        {
            internal int assignedSlot;
            internal float lastRx;
            internal bool recoveryRequired;
            internal int floor;
        }
        private sealed class CoopLife { internal int deaths; internal bool downed; internal byte reason; internal CoopRevivalKind revival; }
        private sealed class PlayerVitals { internal byte flags; }
        private const int MaxPeers = 3;
        private const float PeerTimeout = 8f;
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private bool hosting;
        private bool IsClient;
        private int mySlot;
        private bool localDowned;
        private PlayerController cookieRevivingPlayer;
        private PlayerController heroSacrificePlayer;
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private static int checks;
        private static int failures;

#if !NETWORK_NUMBER_TWO
        public static bool NumberTwoActive(PlayerController owner)
        {
            GameManager manager = GameManager.Instance;
            return manager.CurrentGameType == GameManager.GameType.SINGLE_PLAYER
                || (manager.PrimaryPlayer.healthHaver != null && manager.PrimaryPlayer.healthHaver.IsDead)
                || owner.HasActiveBonusSynergy(CustomSynergyType.THE_TRUE_HERO);
        }
        private void TickNumberTwo() { }
#endif
        private static EtgMultiplayerPlugin Configure(int localSlot, int connectedMask, int downMask, bool held = true)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { hosting = localSlot == 0,
                IsClient = localSlot != 0, mySlot = localSlot, localDowned = (downMask & (1 << localSlot)) != 0 };
            Instance = plugin;
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
            if (held) GameManager.Instance.PrimaryPlayer.passiveItems.Add(new CoopPassiveItem());
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                if (slot == localSlot || (connectedMask & (1 << slot)) == 0) continue;
                Peer peer = new Peer { assignedSlot = slot, floor = slot + 10 };
                if (plugin.IsClient) plugin.remotePlayers[slot] = peer;
                else plugin.peers[slot] = peer;
                bool down = (downMask & (1 << slot)) != 0;
                plugin.coopLives[slot] = new CoopLife { deaths = down ? 1 : 0, downed = down };
                plugin.playerVitals[slot] = new PlayerVitals { flags = (byte)(down ? 1 : 0) };
            }
            return plugin;
        }
        private static void Check(string name, bool condition)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }
        private static void Approx(string name, float actual, float expected)
        {
            Check(name, Math.Abs(actual - expected) < 0.00001f);
            if (Math.Abs(actual - expected) >= 0.00001f)
                Console.WriteLine("VALUE actual=" + actual.ToString("R") + " expected=" + expected.ToString("R"));
        }
        private static void PartyRules()
        {
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                Configure(slot, 15, 0);
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                player.stats.RecalculateStats(player);
                Approx("all-alive-movement-slot-" + slot, player.stats.movement, 7f);
                Approx("all-alive-damage-slot-" + slot, player.stats.damage, 10f);
                Configure(slot, 15, 15 ^ (1 << slot));
                player = GameManager.Instance.PrimaryPlayer;
                player.stats.RecalculateStats(player);
                Approx("all-other-down-movement-slot-" + slot, player.stats.movement, 9f);
                Approx("all-other-down-damage-slot-" + slot, player.stats.damage, 14.1f);
                Configure(slot, 15, 15 ^ (1 << ((slot + 1) % 4)));
                Check("one-other-living-even-self-down-slot-" + slot, !NumberTwoActive(GameManager.Instance.PrimaryPlayer));
            }
            Configure(1, 3, 0);
            Check("two-players-alive-no-boost", !NumberTwoActive(GameManager.Instance.PrimaryPlayer));
            Configure(1, 3, 1);
            Check("two-players-partner-down-boost", NumberTwoActive(GameManager.Instance.PrimaryPlayer));
            Configure(2, 15, 3);
            Check("host-down-other-client-alive-no-boost", !NumberTwoActive(GameManager.Instance.PrimaryPlayer));
            Configure(0, 1, 0);
            Check("no-other-connected-native-alone", NumberTwoActive(GameManager.Instance.PrimaryPlayer));
            Configure(3, 15, 15);
            Check("self-down-does-not-invent-stat-gate", NumberTwoActive(GameManager.Instance.PrimaryPlayer));
            Configure(0, 15, 0);
            PlayerController owner = GameManager.Instance.PrimaryPlayer;
            owner.trueHero = true;
            Check("original-true-hero-kept", NumberTwoActive(owner));
            Configure(0, 15, 14, false);
            owner = GameManager.Instance.PrimaryPlayer;
            owner.passiveItems.Add(new PassiveItem { moveBonus = 1f, damageMultiplier = 2f });
            owner.stats.RecalculateStats(owner);
            Approx("non-holder-other-stat-movement", owner.stats.movement, 8f);
            Approx("non-holder-other-stat-damage", owner.stats.damage, 20f);
            Instance = null;
            GameManager.Instance.CurrentGameType = GameManager.GameType.COOP_2_PLAYER;
            Check("original-local-coop-primary-alive", !NumberTwoActive(owner));
            owner.healthHaver.IsDead = true;
            Check("original-local-coop-primary-dead", NumberTwoActive(owner));
            owner.healthHaver.IsDead = false;
            owner.trueHero = true;
            Check("original-native-true-hero", NumberTwoActive(owner));
            owner.trueHero = false;
            GameManager.Instance.CurrentGameType = GameManager.GameType.SINGLE_PLAYER;
            Check("original-native-single", NumberTwoActive(owner));
            Configure(0, 15, 0);
            Check("foreign-owner-original-condition", NumberTwoActive(new PlayerController()));
        }
        private static void ConditionEdges()
        {
            EtgMultiplayerPlugin plugin = Configure(0, 3, 0);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            plugin.TickNumberTwo();
            Check("initial-passive-list-recalculated", player.stats.recalculations == 1);
            Approx("initial-with-live-partner-no-boost", player.stats.damage, 10f);
            plugin.TickNumberTwo();
            Check("stable-does-not-recalculate", player.stats.recalculations == 1);
            plugin.coopLives[1].deaths = 1;
            plugin.coopLives[1].downed = true;
            plugin.TickNumberTwo();
            Check("partner-down-recalculates-once", player.stats.recalculations == 2);
            Approx("partner-down-original-damage", player.stats.damage, 14.1f);
            plugin.TickNumberTwo();
            Check("down-stable-does-not-recalculate", player.stats.recalculations == 2);
            plugin.coopLives[1].downed = false;
            plugin.TickNumberTwo();
            Check("revive-closes-once", player.stats.recalculations == 3);
            Approx("revive-original-base-damage", player.stats.damage, 10f);
            plugin.peers[1].lastRx = 7.99f;
            plugin.TickNumberTwo();
            Check("short-loss-keeps-live-partner", player.stats.recalculations == 3);
            plugin.peers[1].lastRx = 8f;
            plugin.TickNumberTwo();
            Check("detected-timeout-recalculates", player.stats.recalculations == 4);
            Approx("detected-timeout-alone", player.stats.damage, 14.1f);
            plugin.peers[1].lastRx = 0f;
            plugin.TickNumberTwo();
            Check("reconnect-live-closes", player.stats.recalculations == 5);
            plugin.peers.Remove(1);
            plugin.TickNumberTwo();
            Check("explicit-leave-alone", player.stats.recalculations == 6);
            plugin.peers[2] = new Peer { assignedSlot = 2 };
            plugin.TickNumberTwo();
            Check("new-live-join-closes", player.stats.recalculations == 7);
            plugin.sessionStarted = false;
            plugin.TickNumberTwo();
            Check("session-off-native-restored", player.stats.recalculations == 8);
            Approx("session-off-native-single-boost", player.stats.damage, 14.1f);
            plugin.TickNumberTwo();
            Check("native-stable-no-repeat", player.stats.recalculations == 8);
            player.passiveItems.Clear();
            player.stats.RecalculateStats(player);
            int removed = player.stats.recalculations;
            plugin.TickNumberTwo();
            Check("native-remove-contract-no-double-recalc", player.stats.recalculations == removed);
            Approx("native-remove-clears-modifier", player.stats.damage, 10f);
            PlayerController replacement = new PlayerController();
            replacement.passiveItems.Add(new CoopPassiveItem());
            GameManager.Instance.PrimaryPlayer = replacement;
            plugin.TickNumberTwo();
            Check("replacement-own-stats-once", replacement.stats.recalculations == 1);
            Check("replacement-does-not-recalculate-old", player.stats.recalculations == removed);
        }
#if NETWORK_NUMBER_TWO
        private static void TranspilerShape()
        {
            MethodInfo instance = AccessTools.PropertyGetter(typeof(GameManager), "Instance");
            MethodInfo gameType = AccessTools.PropertyGetter(typeof(GameManager), "CurrentGameType");
            MethodInfo primary = AccessTools.PropertyGetter(typeof(GameManager), "PrimaryPlayer");
            MethodInfo health = AccessTools.PropertyGetter(typeof(PlayerController), "healthHaver");
            MethodInfo dead = AccessTools.PropertyGetter(typeof(HealthHaver), "IsDead");
            MethodInfo synergy = AccessTools.Method(typeof(PlayerController), "HasActiveBonusSynergy",
                new Type[] { typeof(CustomSynergyType), typeof(bool) });
            ILGenerator labels = new DynamicMethod("labels", typeof(void), Type.EmptyTypes).GetILGenerator();
            Label entry = labels.DefineLabel();
            Label apply = labels.DefineLabel();
            Label skip = labels.DefineLabel();
            Label hero = labels.DefineLabel();
            List<CodeInstruction> original = new List<CodeInstruction> {
                new CodeInstruction(OpCodes.Callvirt, synergy), new CodeInstruction(OpCodes.Pop),
                new CodeInstruction(OpCodes.Isinst, typeof(CoopPassiveItem)), new CodeInstruction(OpCodes.Brfalse, skip),
                new CodeInstruction(OpCodes.Call, instance), new CodeInstruction(OpCodes.Callvirt, gameType),
                new CodeInstruction(OpCodes.Brfalse, apply), new CodeInstruction(OpCodes.Call, instance),
                new CodeInstruction(OpCodes.Callvirt, primary), new CodeInstruction(OpCodes.Callvirt, health),
                new CodeInstruction(OpCodes.Nop), new CodeInstruction(OpCodes.Brfalse, hero),
                new CodeInstruction(OpCodes.Call, instance), new CodeInstruction(OpCodes.Callvirt, primary),
                new CodeInstruction(OpCodes.Callvirt, health), new CodeInstruction(OpCodes.Callvirt, dead),
                new CodeInstruction(OpCodes.Brtrue, apply), new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Ldc_I4, 209), new CodeInstruction(OpCodes.Ldc_I4_0),
                new CodeInstruction(OpCodes.Callvirt, synergy), new CodeInstruction(OpCodes.Brfalse, skip),
                new CodeInstruction(OpCodes.Isinst, typeof(CoopPassiveItem)), new CodeInstruction(OpCodes.Ret)
            };
            original[4].labels.Add(entry);
            original[22].labels.Add(apply);
            original[23].labels.Add(skip);
            List<CodeInstruction> patched = new List<CodeInstruction>(NumberTwoStatsTranspiler(original));
            Check("il-17-to-2-only", patched.Count == original.Count - 15);
            Check("il-load-real-owner", patched[4].opcode == OpCodes.Ldarg_1 && patched[4].operand == null);
            Check("il-call-new-predicate", patched[5].Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "NumberTwoActive")));
            Check("il-entry-label-preserved", patched[4].labels.Count == 1 && patched[4].labels[0].Equals(entry));
            Check("il-outer-type-gate-preserved", ReferenceEquals(patched[2], original[2]) && ReferenceEquals(patched[3], original[3]));
            Check("il-post-condition-branch-preserved", ReferenceEquals(patched[6], original[21]));
            Check("il-modifier-loop-tail-preserved", ReferenceEquals(patched[7], original[22]) && ReferenceEquals(patched[8], original[23]));
            Check("il-unrelated-earlier-synergy-preserved", ReferenceEquals(patched[0], original[0]));
        }
#endif
        public static int Main()
        {
            PartyRules();
            ConditionEdges();
            int commonChecks = checks;
            int commonFailures = failures;
#if NETWORK_NUMBER_TWO
            TranspilerShape();
#endif
            Console.WriteLine("NUMBER-TWO checks=" + checks + " failures=" + failures
                + " commonChecks=" + commonChecks + " commonFailures=" + commonFailures
                + " syntheticFakes=true nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
