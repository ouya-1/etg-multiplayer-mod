using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class RobotPastProgressNativeIlTests
{
    private static int checks, failures;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }

    private static bool Calls(Instruction instruction, string owner, string name)
    {
        MethodReference method = instruction.Operand as MethodReference;
        return method != null && method.DeclaringType.FullName == owner && method.Name == name;
    }

    public static int Main(string[] arguments)
    {
        using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(arguments[0]))
        using (AssemblyDefinition candidate = AssemblyDefinition.ReadAssembly(arguments[1]))
        {
            TypeDefinition robot = native.MainModule.GetType("RobotPastController");
            MethodDefinition factory = robot.Methods.Single(method => method.Name == "OnBossKilled_CR");
            TypeDefinition iterator = robot.NestedTypes.Single(type => type.Name == "<OnBossKilled_CR>c__Iterator4");
            Instruction[] original = iterator.Methods.Single(method => method.Name == "MoveNext").Body.Instructions.ToArray();
            Instruction[] allRobot = robot.Methods.Concat(robot.NestedTypes.SelectMany(type => type.Methods))
                .Where(method => method.HasBody).SelectMany(method => method.Body.Instructions).ToArray();
            Check(factory.ReturnType.FullName == "System.Collections.IEnumerator" && factory.Parameters.Count == 1
                && factory.Parameters[0].ParameterType.FullName == "UnityEngine.Transform", "native-robot-source-is-transform-ending-iterator");
            Check(robot.Methods.Single(method => method.Name == "OnBossKilled").Body.Instructions.Any(instruction =>
                Calls(instruction, "RobotPastController", "OnBossKilled_CR")), "native-robot-entry-reaches-real-role-source");
            Check(allRobot.Count(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")) == 1
                && !allRobot.Any(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")
                    || Calls(instruction, "GameStatsManager", "SetFlag")), "native-robot-whole-class-has-only-role-not-world-or-past-stat");
            Instruction role = original.Single(instruction => instruction.Offset == 0x0093);
            Check(Calls(role, "GameStatsManager", "SetCharacterSpecificFlag") && ((MethodReference)role.Operand).Parameters.Count == 3
                && role.Previous.Previous.Previous.OpCode == OpCodes.Ldc_I4_2
                && Convert.ToInt32(role.Previous.Previous.Operand) == 1000 && role.Previous.OpCode == OpCodes.Ldc_I4_1,
                "native-robot-explicit-robot1000true-stack");
            Check(original.Any(instruction => Calls(instruction, "UnityEngine.WaitForSeconds", ".ctor")
                && instruction.Offset < role.Offset && instruction.Previous.OpCode == OpCodes.Ldc_R4
                && Convert.ToSingle(instruction.Previous.Operand) == 2f)
                && original.Any(instruction => Calls(instruction, "BossKillCam", "ForceCancelSequence") && instruction.Offset < role.Offset),
                "native-robot-role-follows-original-two-second-wait-and-killcam");
            TypeDefinition death = native.MainModule.GetType("BossFinalRobotDeathController");
            Check(death.Methods.Concat(death.NestedTypes.SelectMany(type => type.Methods)).Any(method => method.HasBody
                && method.Body.Instructions.Any(instruction => Calls(instruction, "RobotPastController", "OnBossKilled"))),
                "native-last-human-death-reaches-robot-entry");
            Check(Convert.ToInt32(native.MainModule.GetType("PlayableCharacters").Fields.Single(field => field.Name == "Robot").Constant) == 2
                && Convert.ToInt32(native.MainModule.GetType("GungeonFlags").Fields.Single(field => field.Name == "BOSSKILLED_ROBOT_PAST").Constant) == 18005,
                "native-robot-and-world-values-original");
            Instruction[] actor = native.MainModule.GetType("AIActor").Methods.Single(method => method.Name == "HandleRewards").Body.Instructions.ToArray();
            Check(actor.Any(instruction => instruction.Operand is FieldReference && ((FieldReference)instruction.Operand).Name == "FlagToSetOnDeath")
                && actor.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag")), "native-world-remains-resource-selected-actor-source");
            Instruction[] roleWriter = native.MainModule.GetType("GameStatsManager").Methods.Single(method => method.Name == "SetCharacterSpecificFlag"
                && method.Parameters.Count == 3).Body.Instructions.ToArray();
            Check(roleWriter.Any(instruction => Calls(instruction, "GameManager", "get_PrimaryPlayer"))
                && roleWriter.Any(instruction => Calls(instruction, "PlayerController", "get_IsTemporaryEeveeForUnlock"))
                && roleWriter.Any(instruction => instruction.Operand is FieldReference && ((FieldReference)instruction.Operand).Name == "IsUsingAlternateCostume"),
                "native-robot-role-keeps-own-personal-side-effects");

            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            Instruction[] awake = plugin.Methods.Single(method => method.Name == "Awake").Body.Instructions.ToArray();
            Instruction[] sites = awake.Where(instruction => instruction.OpCode == OpCodes.Ldstr
                && (string)instruction.Operand == "OnBossKilled_CR").ToArray();
            Check(sites.Length == 1 && sites[0].Previous.Previous.Operand is TypeReference
                && ((TypeReference)sites[0].Previous.Previous.Operand).FullName == "RobotPastController",
                "candidate-robot-has-one-exact-source-hook");
            Check(sites.All(instruction => {
                Instruction cursor = instruction.Next;
                bool moveNext = false, story = false, worldHook = false;
                while (cursor != null && !Calls(cursor, "HarmonyLib.Harmony", "Patch"))
                {
                    if (Calls(cursor, "HarmonyLib.AccessTools", "EnumeratorMoveNext")) moveNext = true;
                    if (cursor.OpCode == OpCodes.Ldstr && (string)cursor.Operand == "StoryPastProgressTranspiler") story = true;
                    if (cursor.OpCode == OpCodes.Ldstr && (string)cursor.Operand == "BossFlagProgressTranspiler") worldHook = true;
                    cursor = cursor.Next;
                }
                return cursor != null && moveNext && story && !worldHook;
            }), "candidate-robot-movenext-uses-existing-role-matcher-without-world-hook");
            Instruction[] wrapper = plugin.Methods.Single(method => method.Name == "SetStoryPastFlag").Body.Instructions.ToArray();
            int originalCall = Array.FindIndex(wrapper, instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag"));
            int publish = Array.FindIndex(wrapper, instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "PublishBossFlagProgress"));
            Check(originalCall >= 0 && publish > originalCall && wrapper.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4_S && Convert.ToInt32(instruction.Operand) == 9)
                && !wrapper.Any(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange") || Calls(instruction, "GameStatsManager", "SetFlag")),
                "candidate-robot-original-role-publishes-kind9-without-invented-stat-or-world");
            Instruction[] receive = plugin.Methods.Single(method => method.Name == "HandleBossFlagProgress").Body.Instructions.ToArray();
            Instruction[] roleCalls = receive.Where(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")).ToArray();
            Check(roleCalls.Length == 7 && roleCalls.Count(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 3) == 5
                && roleCalls.Count(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 2) == 2,
                "candidate-keeps-two-session-and-five-fixed-story-consumers");
            Check(roleCalls.Any(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 3
                && instruction.Previous.Previous.Previous.OpCode == OpCodes.Ldc_I4_2
                && Convert.ToInt32(instruction.Previous.Previous.Operand) == 1000 && instruction.Previous.OpCode == OpCodes.Ldc_I4_1),
                "candidate-robot-consumer-explicit-robot1000true");
            Check(receive.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 2
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 5,
                "candidate-robot-does-not-add-world-or-stat-consumer-call");
            Instruction[] install = plugin.Methods.Single(method => method.Name == "InstallPastSceneHooks").Body.Instructions.ToArray();
            Check(install.Any(instruction => instruction.OpCode == OpCodes.Ldtoken && instruction.Operand is TypeReference
                && ((TypeReference)instruction.Operand).FullName == "RobotPastController")
                && install.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "PastSceneClientDirectorPrefix"),
                "candidate-keeps-necessary-robot-client-director-hook");
            Check(!plugin.Methods.Single(method => method.Name == "ApplyPastSceneFrame").Body.Instructions.Any(instruction =>
                Calls(instruction, "RobotPastController", "OnBossKilled") || Calls(instruction, "RobotPastController", "OnBossKilled_CR")),
                "candidate-scene-consumer-does-not-reenter-robot-ledger-source");
            Check(!receive.Any(instruction => Calls(instruction, "RobotPastController", "OnBossKilled")
                || Calls(instruction, "RobotPastController", "OnBossKilled_CR") || Calls(instruction, "AIActor", "HandleRewards")
                || Calls(instruction, "SaveManager", "Save")), "candidate-ledger-consumer-does-not-replay-source-or-save");
            Check(Convert.ToByte(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "CompatibilityRevision").Constant) == 280
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.280.0",
                "candidate-protocol-and-plugin-both278");
        }
        Console.WriteLine("ROBOT_PAST_PROGRESS_NATIVE_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
