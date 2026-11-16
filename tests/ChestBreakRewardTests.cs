using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mono.Cecil;
using UnityEngine;
using NativeInstruction = Mono.Cecil.Cil.Instruction;

namespace UnityEngine
{
    public sealed class Coroutine { }
    public class MonoBehaviour
    {
        public Coroutine StartCoroutine(IEnumerator routine)
        {
            while (routine.MoveNext()) { }
            return new Coroutine();
        }
    }
}

public sealed class PlayerController
{
    public bool IsGhost;
    public Action<PlayerController, Chest> OnChestBroken;
    public int callbackRewards;
}

public sealed class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance;
    public GameType CurrentGameType { get; set; }
    public int NumberOfLivingPlayers { get; set; }
    public PlayerController[] AllPlayers { get; set; }
    public PlayerController GetOtherPlayer(PlayerController player) { return AllPlayers[1]; }
}

public class PassiveItem
{
    public static bool improvement;
    public static int flagReads;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool IsFlagSetAtAll(Type type)
    {
        if (type != typeof(ChestBrokenImprovementItem)) throw new ArgumentException("unexpected flag type");
        flagReads++;
        return improvement;
    }
}

public sealed class ChestBrokenImprovementItem : PassiveItem { }

public sealed class Chest : MonoBehaviour
{
    public enum Reward { GoldJunk, Downgrade, Heart, Junk, Junkan, Explosion }
    private static bool m_IsCoopMode;
    public bool pickedUp, IsBroken, IsTruthChest, personal;
    public bool colliderEnabled = true, occupied = true, lockPresent = true, shadowPresent = true;
    public int animations, bowlerRemoved, magnificence, deregistrations, minimapRemoved, woodenStats;
    public int randomReads, selections, presentations, explosions, revivals, callbacks;
    public int lastItem = -1;
    public Reward selected;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void OnBroken()
    {
        bowlerRemoved++;
        animations++;
        colliderEnabled = false;
        occupied = false;
        lockPresent = false;
        shadowPresent = false;
        IsBroken = true;
        if (pickedUp) return;
        pickedUp = true;
        magnificence++;
        deregistrations++;
        minimapRemoved++;
        woodenStats++;
        if (GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER
            && GameManager.Instance.NumberOfLivingPlayers == 1)
        {
            StartCoroutine(GiveCoopPartnerBack(false));
        }
        else
        {
            bool improved = PassiveItem.IsFlagSetAtAll(typeof(ChestBrokenImprovementItem));
            randomReads++;
            Reward reward = IsTruthChest ? Reward.Junk : improved ? Reward.Downgrade : selected;
            selections++;
            if (reward == Reward.Explosion) explosions++;
            else
            {
                lastItem = reward == Reward.GoldJunk ? 641 : reward == Reward.Downgrade ? 100
                    : reward == Reward.Heart ? 73 : reward == Reward.Junkan ? 580 : 127;
                StartCoroutine(PresentItem());
            }
        }
        for (int index = 0; index < GameManager.Instance.AllPlayers.Length; index++)
        {
            if (GameManager.Instance.AllPlayers[index].OnChestBroken != null)
                GameManager.Instance.AllPlayers[index].OnChestBroken(GameManager.Instance.AllPlayers[index], this);
        }
    }

    private IEnumerator GiveCoopPartnerBack(bool doDelay)
    {
        revivals++;
        yield break;
    }

    private IEnumerator PresentItem()
    {
        presentations++;
        yield break;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted, IsClient, replayingEnvironment, replayingCoopChestBreak, coopChestMode;
        private static bool IsNpcPersonalReward(Chest chest) { return chest != null && chest.personal; }

        public static void Configure(bool present, bool session, bool client, bool environment, bool revival)
        {
            Instance = present ? new EtgMultiplayerPlugin { sessionStarted = session, IsClient = client,
                replayingEnvironment = environment, replayingCoopChestBreak = revival, coopChestMode = revival } : null;
        }
    }

    public static class ChestBreakRewardTests
    {
        private sealed class AssertionFailure : Exception
        {
            public AssertionFailure(string message) : base(message) { }
        }

        private static int cases, failures, errors, assertions;
        private static readonly Dictionary<short, OpCode> Opcodes = BuildOpcodes();
        private static readonly MethodInfo Transpiler = AccessTools.Method(typeof(EtgMultiplayerPlugin), "CoopChestTranspiler");

        private static void Require(bool condition, string message)
        {
            assertions++;
            if (!condition) throw new AssertionFailure(message);
        }

        private static void Case(string name, Action action)
        {
            cases++;
            try { action(); Console.WriteLine("PASS " + name); }
            catch (AssertionFailure error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
        }

        private static Dictionary<short, OpCode> BuildOpcodes()
        {
            Dictionary<short, OpCode> result = new Dictionary<short, OpCode>();
            foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                OpCode opcode = (OpCode)field.GetValue(null);
                result[opcode.Value] = opcode;
            }
            return result;
        }

        private static MethodInfo MapMethod(MethodReference method)
        {
            string owner = method.DeclaringType.FullName;
            if (owner == "Chest" && method.Name == "GiveCoopPartnerBack")
                return AccessTools.Method(typeof(Chest), method.Name, new[] { typeof(bool) });
            if (owner == "UnityEngine.MonoBehaviour" && method.Name == "StartCoroutine")
                return AccessTools.Method(typeof(MonoBehaviour), method.Name, new[] { typeof(IEnumerator) });
            if (owner == "System.Type" && method.Name == "GetTypeFromHandle")
                return AccessTools.Method(typeof(Type), method.Name);
            if (owner == "PassiveItem" && method.Name == "IsFlagSetAtAll")
                return AccessTools.Method(typeof(PassiveItem), method.Name, new[] { typeof(Type) });
            if (owner == "GameManager" && (method.Name == "get_CurrentGameType"
                || method.Name == "get_NumberOfLivingPlayers" || method.Name == "get_AllPlayers"))
                return AccessTools.PropertyGetter(typeof(GameManager), method.Name.Substring(4));
            return null;
        }

        private static List<CodeInstruction> NativeInstructions(MethodDefinition method)
        {
            ILGenerator generator = new DynamicMethod("ChestBreakLabels", typeof(void), Type.EmptyTypes).GetILGenerator();
            Dictionary<NativeInstruction, Label> labels = new Dictionary<NativeInstruction, Label>();
            foreach (NativeInstruction instruction in method.Body.Instructions) labels.Add(instruction, generator.DefineLabel());
            List<CodeInstruction> result = new List<CodeInstruction>();
            foreach (NativeInstruction instruction in method.Body.Instructions)
            {
                object operand = instruction.Operand;
                MethodReference methodOperand = operand as MethodReference;
                if (methodOperand != null) operand = (object)MapMethod(methodOperand) ?? methodOperand;
                FieldReference field = operand as FieldReference;
                if (field != null && field.DeclaringType.FullName == "PlayerController" && field.Name == "OnChestBroken")
                    operand = AccessTools.Field(typeof(PlayerController), field.Name);
                TypeReference type = operand as TypeReference;
                if (type != null && type.FullName == "ChestBrokenImprovementItem") operand = typeof(ChestBrokenImprovementItem);
                NativeInstruction target = operand as NativeInstruction;
                if (target != null) operand = labels[target];
                NativeInstruction[] targets = operand as NativeInstruction[];
                if (targets != null)
                {
                    Label[] mapped = new Label[targets.Length];
                    for (int index = 0; index < targets.Length; index++) mapped[index] = labels[targets[index]];
                    operand = mapped;
                }
                CodeInstruction converted = new CodeInstruction(Opcodes[instruction.OpCode.Value], operand);
                converted.labels.Add(labels[instruction]);
                result.Add(converted);
            }
            return result;
        }

        private static int StackCount(StackBehaviour behavior)
        {
            string name = behavior.ToString();
            if (name == "Pop0" || name == "Push0") return 0;
            if (name == "Varpop" || name == "Varpush") throw new InvalidOperationException("unmapped variable stack behavior");
            return name.Split('_').Length;
        }

        private static int[] StackDepths(List<CodeInstruction> instructions)
        {
            Dictionary<Label, int> targets = new Dictionary<Label, int>();
            for (int index = 0; index < instructions.Count; index++)
                foreach (Label label in instructions[index].labels) targets.Add(label, index);
            int[] depths = new int[instructions.Count];
            for (int index = 0; index < depths.Length; index++) depths[index] = -1;
            Queue<int> pending = new Queue<int>();
            depths[0] = 0;
            pending.Enqueue(0);
            while (pending.Count != 0)
            {
                int index = pending.Dequeue();
                CodeInstruction instruction = instructions[index];
                int consumed, produced;
                if (instruction.opcode == OpCodes.Ret) { consumed = 0; produced = 0; }
                else if (instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt
                    || instruction.opcode == OpCodes.Newobj)
                {
                    MethodReference native = instruction.operand as MethodReference;
                    MethodInfo runtime = instruction.operand as MethodInfo;
                    if (native != null)
                    {
                        consumed = native.Parameters.Count + (native.HasThis && instruction.opcode != OpCodes.Newobj ? 1 : 0);
                        produced = instruction.opcode == OpCodes.Newobj || native.ReturnType.FullName != "System.Void" ? 1 : 0;
                    }
                    else if (runtime != null)
                    {
                        consumed = runtime.GetParameters().Length + (!runtime.IsStatic ? 1 : 0);
                        produced = runtime.ReturnType != typeof(void) ? 1 : 0;
                    }
                    else throw new InvalidOperationException("unknown call operand " + instruction);
                }
                else
                {
                    consumed = StackCount(instruction.opcode.StackBehaviourPop);
                    produced = StackCount(instruction.opcode.StackBehaviourPush);
                }
                Require(depths[index] >= consumed, "STACK_UNDERFLOW index=" + index);
                int outgoing = depths[index] - consumed + produced;
                List<int> successors = new List<int>();
                FlowControl flow = instruction.opcode.FlowControl;
                if (flow == FlowControl.Return || flow == FlowControl.Throw)
                    Require(outgoing == 0, "NONEMPTY_TERMINAL_STACK index=" + index);
                else
                {
                    if (instruction.operand is Label && (flow == FlowControl.Branch || flow == FlowControl.Cond_Branch))
                        successors.Add(targets[(Label)instruction.operand]);
                    Label[] branches = instruction.operand as Label[];
                    if (branches != null) foreach (Label branch in branches) successors.Add(targets[branch]);
                    if (flow != FlowControl.Branch && index + 1 < instructions.Count) successors.Add(index + 1);
                }
                foreach (int successor in successors)
                {
                    if (depths[successor] < 0) { depths[successor] = outgoing; pending.Enqueue(successor); }
                    else Require(depths[successor] == outgoing, "STACK_JOIN_MISMATCH index=" + successor);
                }
            }
            return depths;
        }

        private static void NativeMetadata(string gameAssembly)
        {
            using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(gameAssembly))
            {
                MethodDefinition method = null;
                foreach (TypeDefinition type in assembly.MainModule.Types)
                    if (type.FullName == "Chest") foreach (MethodDefinition candidate in type.Methods)
                        if (candidate.Name == "OnBroken") method = candidate;
                Require(method != null && method.HasBody, "NATIVE_ONBROKEN_MISSING");
                Require(method.Body.Instructions.Count == 513, "NATIVE_ONBROKEN_EXPECTED_513_NODES");
                Require(method.Body.ExceptionHandlers.Count == 0, "NATIVE_EH_OUTSIDE_SCOPE");
                List<CodeInstruction> input = NativeInstructions(method);
                int[] inputDepths = StackDepths(input);
                MethodInfo give = AccessTools.Method(typeof(Chest), "GiveCoopPartnerBack", new[] { typeof(bool) });
                int giveIndex = input.FindIndex(delegate(CodeInstruction instruction) { return instruction.Calls(give); });
                Require(giveIndex >= 0, "NATIVE_GIVE_ANCHOR_MISSING");
                int reward = giveIndex + 4;
                Require(input[giveIndex + 1].Calls(AccessTools.Method(typeof(MonoBehaviour), "StartCoroutine", new[] { typeof(IEnumerator) }))
                    && input[giveIndex + 2].opcode == OpCodes.Pop
                    && (input[giveIndex + 3].opcode == OpCodes.Br || input[giveIndex + 3].opcode == OpCodes.Br_S)
                    && input[reward].opcode == OpCodes.Ldtoken
                    && Equals(input[reward].operand, typeof(ChestBrokenImprovementItem)), "NATIVE_REWARD_ANCHOR_SHAPE");
                Label callbackLabel = (Label)input[giveIndex + 3].operand;
                int callback = input.FindIndex(delegate(CodeInstruction instruction) { return instruction.labels.Contains(callbackLabel); });
                Require(callback > reward && input[callback].opcode == OpCodes.Ldc_I4_0, "NATIVE_CALLBACK_INIT_MISSING");
                Require(inputDepths[reward] == 0 && inputDepths[callback] == 0, "NATIVE_BOUNDARIES_NOT_EMPTY");
                List<CodeInstruction> output = new List<CodeInstruction>(EtgMultiplayerPlugin.CoopChestTranspiler(input,
                    typeof(Chest).GetMethod("OnBroken")));
                int gate = output.FindIndex(delegate(CodeInstruction instruction) {
                    MethodInfo call = instruction.operand as MethodInfo;
                    return call != null && call.DeclaringType == typeof(EtgMultiplayerPlugin)
                        && call.Name == "ShouldSkipReplayedChestRewards";
                });
                Require(gate >= 1, "NATIVE_REWARD_GATE_MISSING");
                Require(output[gate - 1].opcode == OpCodes.Ldarg_0 && output[gate + 1].opcode == OpCodes.Brtrue
                    && Equals(output[gate + 1].operand, callbackLabel)
                    && output[gate + 2].opcode == OpCodes.Ldtoken, "NATIVE_REWARD_GATE_TARGET");
                int cursor = 0;
                int extra = 0;
                for (int index = 0; index < input.Count; index++)
                {
                    int entry = cursor;
                    int inserted = index == reward ? 3 : input[index].Calls(
                        AccessTools.PropertyGetter(typeof(GameManager), "CurrentGameType")) ? 1 : 0;
                    Require(output[entry].labels.Count == input[index].labels.Count, "LABEL_COUNT_CHANGED index=" + index);
                    for (int label = 0; label < input[index].labels.Count; label++)
                        Require(input[index].labels[label].Equals(output[entry].labels[label]), "LABEL_MOVED_TO_WRONG_ENTRY index=" + index);
                    for (int offset = 1; offset <= inserted; offset++)
                        Require(output[entry + offset].labels.Count == 0, "LABEL_BYPASSES_INSERTION index=" + index);
                    CodeInstruction retained = output[entry + inserted];
                    if (input[index].Calls(AccessTools.PropertyGetter(typeof(GameManager), "CurrentGameType")))
                        Require(retained.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "CoopChestGameType")), "GAME_TYPE_ADAPTER_CHANGED");
                    else if (input[index].Calls(AccessTools.PropertyGetter(typeof(GameManager), "NumberOfLivingPlayers")))
                        Require(retained.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "CoopChestLivingPlayers")), "LIVING_ADAPTER_CHANGED");
                    else Require(retained.opcode == input[index].opcode && Equals(retained.operand, input[index].operand),
                        "ORIGINAL_INSTRUCTION_CHANGED index=" + index);
                    cursor += inserted + 1;
                    extra += inserted;
                }
                Require(cursor == output.Count && extra == 4, "UNEXPECTED_INSERTION_COUNT");
                int[] outputDepths = StackDepths(output);
                int callbackOutput = output.FindIndex(delegate(CodeInstruction instruction) { return instruction.labels.Contains(callbackLabel); });
                Require(outputDepths[gate - 1] == 0 && outputDepths[gate] == 1
                    && outputDepths[gate + 1] == 1 && outputDepths[gate + 2] == 0
                    && outputDepths[callbackOutput] == 0, "INSERTED_BRANCH_STACK_CONTRACT");
                Console.WriteLine("NATIVE nodes=" + input.Count + " output=" + output.Count
                    + " rewardOffset=" + method.Body.Instructions[reward].Offset
                    + " callbackOffset=" + method.Body.Instructions[callback].Offset + " entryStack=0 exitStack=0");
            }
        }

        private static void Behavior(bool present, bool session, bool client, bool replay, bool revival,
            bool personal, bool truth, bool consumed)
        {
            foreach (Chest.Reward selected in Enum.GetValues(typeof(Chest.Reward)))
            {
                EtgMultiplayerPlugin.Configure(present, session, client, replay, revival);
                PassiveItem.flagReads = 0;
                PassiveItem.improvement = selected == Chest.Reward.Downgrade;
                PlayerController first = new PlayerController();
                PlayerController second = new PlayerController();
                Action<PlayerController, Chest> callback = delegate(PlayerController player, Chest broken) {
                    player.callbackRewards++;
                    broken.callbacks++;
                };
                first.OnChestBroken = callback;
                second.OnChestBroken = callback;
                GameManager.Instance = new GameManager { CurrentGameType = GameManager.GameType.SINGLE_PLAYER,
                    NumberOfLivingPlayers = 2, AllPlayers = new[] { first, second } };
                Chest chest = new Chest { selected = selected, personal = personal, IsTruthChest = truth, pickedUp = consumed };
                chest.OnBroken();
                Require(chest.IsBroken && !chest.colliderEnabled && !chest.occupied
                    && !chest.lockPresent && !chest.shadowPresent && chest.animations == 1 && chest.bowlerRemoved == 1,
                    "CLEANUP_LOST " + selected);
                bool exchange = present && session && revival && !personal;
                bool skip = present && session && client && replay && !revival && !personal;
                int rewards = consumed || exchange || skip ? 0 : 1;
                Require(chest.randomReads == rewards && chest.selections == rewards && PassiveItem.flagReads == rewards,
                    "AUTONOMOUS_REWARD_EXECUTED " + selected + " reads=" + chest.randomReads);
                bool explosion = !truth && selected == Chest.Reward.Explosion;
                Require(chest.presentations == (explosion ? 0 : rewards) && chest.explosions == (explosion ? rewards : 0),
                    "REWARD_EFFECT_MISMATCH " + selected);
                Require(chest.revivals == (!consumed && exchange ? 1 : 0), "REVIVAL_CHANGED " + selected);
                Require(chest.magnificence == (consumed ? 0 : 1) && chest.deregistrations == (consumed ? 0 : 1)
                    && chest.minimapRemoved == (consumed ? 0 : 1) && chest.woodenStats == (consumed ? 0 : 1),
                    "PRE_REWARD_EFFECTS_CHANGED " + selected);
                Require(chest.callbacks == (consumed ? 0 : 2) && first.callbackRewards == (consumed ? 0 : 1)
                    && second.callbackRewards == (consumed ? 0 : 1), "PERSONAL_CALLBACK_LOST " + selected);
                if (truth && rewards != 0) Require(chest.lastItem == 127, "TRUTH_JUNK_CHANGED");
                chest.OnBroken();
                Require(chest.animations == 2 && chest.randomReads == rewards
                    && chest.callbacks == (consumed ? 0 : 2) && chest.woodenStats == (consumed ? 0 : 1),
                    "CONSUMED_REPLAY_CHANGED " + selected);
            }
        }

        public static int Main(string[] arguments)
        {
            if (arguments.Length != 1) { Console.WriteLine("ERROR arguments | game assembly required"); return 2; }
            Case("native-il", delegate { NativeMetadata(arguments[0]); });
            try
            {
                Harmony harmony = new Harmony("etgm.chest.break.rewards.fixture");
                harmony.Patch(typeof(Chest).GetMethod("OnBroken"), transpiler: new HarmonyMethod(Transpiler));
                Console.WriteLine("HARMONY model=Chest.OnBroken product=CoopChestTranspiler nativeUnity=false");
                Case("host-shared", delegate { Behavior(true, true, false, false, false, false, false, false); });
                Case("host-truth", delegate { Behavior(true, true, false, false, false, false, true, false); });
                Case("host-replay", delegate { Behavior(true, true, false, true, false, false, false, false); });
                Case("offline", delegate { Behavior(true, false, true, true, false, false, false, false); });
                Case("no-plugin", delegate { Behavior(false, true, true, true, false, false, false, false); });
                Case("client-unreplayed", delegate { Behavior(true, true, true, false, false, false, false, false); });
                Case("client-shared-ordinary", delegate { Behavior(true, true, true, true, false, false, false, false); });
                Case("client-shared-truth", delegate { Behavior(true, true, true, true, false, false, true, false); });
                Case("client-consumed", delegate { Behavior(true, true, true, true, false, false, false, true); });
                Case("host-consumed", delegate { Behavior(true, true, false, false, false, false, false, true); });
                Case("client-revival", delegate { Behavior(true, true, true, true, true, false, false, false); });
                Case("host-revival", delegate { Behavior(true, true, false, false, true, false, false, false); });
                Case("client-personal", delegate { Behavior(true, true, true, true, false, true, false, false); });
                Case("client-personal-truth", delegate { Behavior(true, true, true, true, false, true, true, false); });
                Case("client-personal-revival-context", delegate { Behavior(true, true, true, true, true, true, false, false); });
            }
            catch (Exception error) { errors++; Console.WriteLine("ERROR harmony | " + error); }
            Console.WriteLine("SUMMARY cases=" + cases + " failures=" + failures + " errors=" + errors
                + " assertions=" + assertions + " nativeUnity=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}
