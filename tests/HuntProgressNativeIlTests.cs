using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class HuntProgressNativeIlTests
{
    private static int checks;
    private static int failures;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }
    private static MethodDefinition Method(TypeDefinition type, string name)
    {
        return type.Methods.Single(method => method.Name == name);
    }
    private static bool Calls(Instruction instruction, string owner, string name)
    {
        MethodReference target = instruction.Operand as MethodReference;
        return target != null && target.DeclaringType.FullName == owner && target.Name == name;
    }
    private static bool Stores(Instruction instruction, string owner, string name)
    {
        FieldReference field = instruction.Operand as FieldReference;
        return instruction.OpCode == OpCodes.Stfld && field != null
            && field.DeclaringType.FullName == owner && field.Name == name;
    }
    public static int Main(string[] arguments)
    {
        using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(arguments[0]))
        using (AssemblyDefinition candidate = AssemblyDefinition.ReadAssembly(arguments[1]))
        {
            TypeDefinition actor = native.MainModule.GetType("AIActor");
            TypeDefinition hunt = native.MainModule.GetType("MonsterHuntProgress");
            MethodDefinition process = Method(hunt, "ProcessKill");
            Check(process.ReturnType.FullName == "System.Void" && process.Parameters.Count == 1
                && process.Parameters[0].ParameterType.FullName == "AIActor", "native-process-kill-signature");
            Instruction[] rewards = Method(actor, "HandleRewards").Body.Instructions.ToArray();
            int processCall = Array.FindIndex(rewards, instruction => Calls(instruction, "MonsterHuntProgress", "ProcessKill"));
            Check(processCall >= 0 && rewards.Take(processCall).Any(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return field != null && field.Name == "m_hasGivenRewards";
            }) && rewards.Take(processCall).Any(instruction => Calls(instruction, "AIActor", "get_IsTransmogrified")),
                "native-reward-qualification-precedes-hunt-call");
            Check(processCall >= 0 && !rewards.Take(processCall).Any(instruction => Calls(instruction,
                "MonsterHuntQuest", "ContainsEnemy")), "native-world-qualification-not-filtered-by-host-task");
            Instruction[] processInstructions = process.Body.Instructions.ToArray();
            Check(processInstructions.Any(instruction => Calls(instruction, "MonsterHuntQuest", "ContainsEnemy"))
                && processInstructions.Any(instruction => Stores(instruction, "MonsterHuntProgress", "CurrentActiveMonsterHuntProgress")),
                "native-personal-process-checks-guid-and-updates-own-progress");
            Instruction[] force = Method(hunt, "ForceIncrementKillCount").Body.Instructions.ToArray();
            Check(force.Any(instruction => Stores(instruction, "MonsterHuntProgress", "CurrentActiveMonsterHuntProgress"))
                && force.Any(instruction => Calls(instruction, "MonsterHuntProgress", "Complete"))
                && !force.Any(instruction => Calls(instruction, "MonsterHuntQuest", "ContainsEnemy")),
                "native-force-preserves-cap-and-completion-without-guid-filter");
            Check(Method(hunt, "Complete").Body.Instructions.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag")),
                "native-completion-writes-personal-quest-flag");
            Check(Method(actor, "ForceDeath").Body.Instructions.Any(instruction => Calls(instruction, "AIActor", "HandleRewards"))
                && Method(actor, "EraseFromExistenceWithRewards").Body.Instructions.Any(instruction => Calls(instruction,
                    "AIActor", "HandleRewards")), "native-force-and-erase-reward-sources-remain-qualified");
            Check(Method(actor, "Transmogrify").Body.Instructions.Any(instruction => Calls(instruction,
                "AIActor", "HandleRewards")), "native-original-transformation-reward-source-retained");
            Check(Method(actor, "InitializeCallbacks").Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldftn
                && Calls(instruction, "AIActor", "Die")), "native-on-death-callback-reaches-actor-die");
            TypeDefinition statue = native.MainModule.GetType("BossStatueDeathController");
            bool statueFinishes = statue.Methods.Any(method => method.HasBody && method.Body.Instructions.Any(instruction =>
                Calls(instruction, "HealthHaver", "DeathAnimationComplete"))) || statue.NestedTypes.Any(type =>
                    type.Methods.Any(method => method.HasBody && method.Body.Instructions.Any(instruction =>
                        Calls(instruction, "HealthHaver", "DeathAnimationComplete"))));
            Check(statueFinishes, "native-statue-death-finishes-through-health-callback");

            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            MethodDefinition postfix = Method(plugin, "HuntProgressPostfix");
            Check(postfix.IsStatic && postfix.Parameters.Count == 1 && postfix.Parameters[0].ParameterType.FullName == "AIActor",
                "candidate-postfix-signature-binds-native-actor");
            Instruction[] capture = postfix.Body.Instructions.ToArray();
            int publish = Array.FindIndex(capture, instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "PublishHuntProgress"));
            Check(publish >= 0 && capture.Take(publish).Any(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return field != null && field.DeclaringType.FullName == "System.String" && field.Name == "Empty";
            }), "candidate-excludes-real-empty-statue-guid-before-publish");
            Check(!capture.Any(instruction => Calls(instruction, "MonsterHuntQuest", "ContainsEnemy"))
                && !capture.Any(instruction => Calls(instruction, "MonsterHuntProgress", "ForceIncrementKillCount")),
                "candidate-source-does-not-filter-or-rewrite-host-personal-task");
            Instruction[] receive = Method(plugin, "HandleHuntProgress").Body.Instructions.ToArray();
            int contains = Array.FindIndex(receive, instruction => Calls(instruction, "MonsterHuntQuest", "ContainsEnemy"));
            int increment = Array.FindIndex(receive, instruction => Calls(instruction, "MonsterHuntProgress", "ForceIncrementKillCount"));
            Check(contains >= 0 && increment > contains, "candidate-own-guid-check-precedes-native-force-increment");
            Check(!receive.Any(instruction => Calls(instruction, "AIActor", "HandleRewards")
                || Calls(instruction, "GameStatsManager", "RegisterStatChange")
                || Calls(instruction, "GameStatsManager", "SetFlag")), "candidate-does-not-replay-other-rewards-or-writers");
            Check(plugin.Methods.Any(method => method.HasBody && method.Body.Instructions.Any(instruction =>
                instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "ProcessKill")
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "HuntProgressPostfix")), "candidate-harmony-registers-source-postfix");
            Check(Method(plugin, "HandleWorldPacket").Body.Instructions.Any(instruction => Calls(instruction,
                "EtgMultiplayer.EtgMultiplayerPlugin", "HandleHuntProgress"))
                && Method(plugin, "HandleClientWorldPacket").Body.Instructions.Any(instruction => Calls(instruction,
                    "EtgMultiplayer.EtgMultiplayerPlugin", "HandleHuntProgressAck")), "candidate-event-and-ack-dispatch-connected");
            Check(Method(plugin, "Update").Body.Instructions.Any(instruction => Calls(instruction,
                "EtgMultiplayer.EtgMultiplayerPlugin", "TickHuntProgress"))
                && Method(plugin, "ResetLocalSessionState").Body.Instructions.Any(instruction => Calls(instruction,
                    "EtgMultiplayer.EtgMultiplayerPlugin", "RefreshHuntProgressRun")), "candidate-tick-and-session-reset-connected");
            TypeDefinition protocol = candidate.MainModule.GetType("EtgMultiplayer.WireProtocol");
            Check(Convert.ToByte(protocol.Fields.Single(field => field.Name == "Revision").Constant) == 255
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.270.0",
                "candidate-revision-and-version-match");

            MethodDefinition processStatues = Method(hunt, "ProcessStatuesKill");
            Check(processStatues.ReturnType.FullName == "System.Void" && processStatues.Parameters.Count == 0,
                "native-statue-process-signature");
            Instruction[] nativeGroup = processStatues.Body.Instructions.ToArray();
            Check(nativeGroup.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4
                && Convert.ToInt32(instruction.Operand) == 35114)
                && nativeGroup.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.DeclaringType.FullName == "MonsterHuntQuest" && field.Name == "QuestFlag";
                }), "native-statue-process-preserves-personal-35114-condition");
            Check(nativeGroup.Any(instruction => Stores(instruction, "MonsterHuntProgress", "CurrentActiveMonsterHuntProgress"))
                && nativeGroup.Any(instruction => Calls(instruction, "MonsterHuntProgress", "Complete"))
                && nativeGroup.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.DeclaringType.FullName == "MonsterHuntQuest" && field.Name == "NumberKillsRequired";
                }) && !nativeGroup.Any(instruction => Calls(instruction, "MonsterHuntQuest", "ContainsEnemy")),
                "native-statue-process-keeps-own-limit-and-completion-without-guid");
            Instruction[] groupDeath = statue.NestedTypes.SelectMany(type => type.Methods).Where(method => method.HasBody)
                .Select(method => method.Body.Instructions.ToArray()).Single(instructions => instructions.Any(instruction =>
                    Calls(instruction, "MonsterHuntProgress", "ProcessStatuesKill")));
            int nativeGroupCall = Array.FindIndex(groupDeath, instruction => Calls(instruction,
                "MonsterHuntProgress", "ProcessStatuesKill"));
            int kaliCall = Array.FindIndex(groupDeath, instruction => Calls(instruction, "BossStatueController", "get_IsKali"));
            Check(kaliCall >= 0 && kaliCall < nativeGroupCall
                && groupDeath.Count(instruction => Calls(instruction, "MonsterHuntProgress", "ProcessStatuesKill")) == 1
                && groupDeath.Skip(nativeGroupCall + 1).Any(instruction => Calls(instruction, "UnityEngine.Object", "Destroy")),
                "native-complete-kali-death-is-single-group-qualification-source");
            Check(Method(native.MainModule.GetType("BossStatueController"), "get_IsKali").Body.Instructions.Any(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return field != null && field.Name == "m_level";
            }), "native-kali-qualification-uses-actual-controller-level");

            MethodDefinition statuePostfix = Method(plugin, "StatueHuntProgressPostfix");
            Check(statuePostfix.IsStatic && statuePostfix.Parameters.Count == 0,
                "candidate-statue-postfix-signature-binds-native-no-arg-method");
            Instruction[] groupCapture = statuePostfix.Body.Instructions.ToArray();
            Check(groupCapture.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "PublishHuntProgress"))
                && !groupCapture.Any(instruction => {
                    MethodReference method = instruction.Operand as MethodReference;
                    return method != null && (method.DeclaringType.FullName == "GameStatsManager"
                        || method.DeclaringType.FullName == "MonsterHuntProgress" || method.DeclaringType.FullName == "MonsterHuntQuest");
                }), "candidate-group-source-publishes-without-host-task-filter-or-writer");
            Check(capture.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "PublishHuntProgress")),
                "candidate-ordinary-and-group-sources-share-existing-delivery-function");
            Check(receive.Count(instruction => Calls(instruction, "MonsterHuntProgress", "ProcessStatuesKill")) == 1
                && !receive.Any(instruction => Calls(instruction, "MonsterHuntProgress", "ProcessKill")),
                "candidate-group-consumer-calls-own-native-statue-method-not-actor-reward");
            Check(plugin.Methods.Any(method => method.HasBody && method.Body.Instructions.Any(instruction =>
                instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "ProcessStatuesKill")
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "StatueHuntProgressPostfix")), "candidate-harmony-registers-statue-postfix");
        }
        Console.WriteLine("HUNT_PROGRESS_NATIVE_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
