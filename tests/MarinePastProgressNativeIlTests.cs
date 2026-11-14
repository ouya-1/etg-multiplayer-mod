using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class MarinePastProgressNativeIlTests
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
            TypeDefinition marine = native.MainModule.GetType("PastLabMarineController");
            MethodDefinition entry = marine.Methods.Single(method => method.Name == "OnBossKilled");
            Instruction[] original = entry.Body.Instructions.ToArray();
            Check(entry.ReturnType.FullName == "System.Void" && entry.Parameters.Count == 0,
                "native-marine-source-is-ordinary-void-method");
            Check(Convert.ToInt32(native.MainModule.GetType("PlayableCharacters").Fields.Single(field => field.Name == "Soldier").Constant) == 5
                && Convert.ToInt32(native.MainModule.GetType("GungeonFlags").Fields.Single(field => field.Name == "BOSSKILLED_SOLDIER_PAST").Constant) == 18003,
                "native-marine-role-and-world-values-original");
            Check(original.Count(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")) == 1
                && original.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 1
                && original.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 1,
                "native-ordinary-entry-has-three-original-writers");
            Instruction role = original.Single(instruction => instruction.Offset == 0x0013);
            Instruction stat = original.Single(instruction => instruction.Offset == 0x0024);
            Instruction world = original.Single(instruction => instruction.Offset == 0x0034);
            Check(Calls(role, "GameStatsManager", "SetCharacterSpecificFlag") && ((MethodReference)role.Operand).Parameters.Count == 3
                && role.Previous.Previous.Previous.OpCode == OpCodes.Ldc_I4_5
                && Convert.ToInt32(role.Previous.Previous.Operand) == 1000 && role.Previous.OpCode == OpCodes.Ldc_I4_1,
                "native-marine-explicit-soldier1000true-stack");
            Check(Calls(stat, "GameStatsManager", "RegisterStatChange")
                && ((MethodReference)stat.Operand).Parameters[1].ParameterType.FullName == "System.Single"
                && Convert.ToInt32(stat.Previous.Previous.Operand) == 50
                && stat.Previous.OpCode == OpCodes.Ldc_R4 && Convert.ToSingle(stat.Previous.Operand) == 1f,
                "native-past-stat-keeps-original-float-one");
            Check(Calls(world, "GameStatsManager", "SetFlag") && Convert.ToInt32(world.Previous.Previous.Operand) == 18003
                && world.Previous.OpCode == OpCodes.Ldc_I4_1 && role.Offset < stat.Offset && stat.Offset < world.Offset,
                "native-marine-order-role-then-stat-then-world");
            Check(original.Any(instruction => Calls(instruction, "PastLabMarineController", "HandleBossKilled")
                && instruction.Offset > world.Offset), "native-ending-coroutine-starts-after-all-three-writers");
            TypeDefinition ending = marine.NestedTypes.Single(type => type.Name == "<HandleBossKilled>c__Iterator7");
            Check(!ending.Methods.Single(method => method.Name == "MoveNext").Body.Instructions.Any(instruction =>
                Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag") || Calls(instruction, "GameStatsManager", "RegisterStatChange")
                || Calls(instruction, "GameStatsManager", "SetFlag")), "native-ending-iterator-is-not-a-ledger-source");
            Check(native.MainModule.GetType("BossFinalMarineDeathController").NestedTypes.Any(type =>
                type.Methods.Any(method => method.HasBody && method.Body.Instructions.Any(instruction =>
                    Calls(instruction, "PastLabMarineController", "OnBossKilled")))), "native-boss-death-reaches-ordinary-entry");
            Instruction[] actor = native.MainModule.GetType("AIActor").Methods.Single(method => method.Name == "HandleRewards").Body.Instructions.ToArray();
            Check(actor.Any(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return field != null && field.Name == "FlagToSetOnDeath";
            }) && actor.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag")),
                "native-actor-retains-resource-selected-additional-world-writer");
            TypeDefinition manager = native.MainModule.GetType("GameStatsManager");
            Instruction[] roleWriter = manager.Methods.Single(method => method.Name == "SetCharacterSpecificFlag"
                && method.Parameters.Count == 3).Body.Instructions.ToArray();
            Check(roleWriter.Any(instruction => Calls(instruction, "GameManager", "get_PrimaryPlayer"))
                && roleWriter.Any(instruction => Calls(instruction, "PlayerController", "get_IsTemporaryEeveeForUnlock"))
                && roleWriter.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.Name == "IsUsingAlternateCostume";
                }), "native-role-writer-keeps-local-personal-side-effects");

            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            Instruction[] awake = plugin.Methods.Single(method => method.Name == "Awake").Body.Instructions.ToArray();
            Instruction[] ordinarySites = awake.Where(instruction => instruction.OpCode == OpCodes.Ldstr
                && (string)instruction.Operand == "OnBossKilled").ToArray();
            Check(ordinarySites.Length == 2 && ordinarySites.All(instruction => {
                TypeReference type = instruction.Previous.Previous.Operand as TypeReference;
                return type != null && type.FullName == "PastLabMarineController";
            }), "candidate-two-new-source-hooks-target-marine-ordinary-entry");
            Check(ordinarySites.All(instruction => {
                Instruction cursor = instruction.Next;
                while (cursor != null && !Calls(cursor, "HarmonyLib.Harmony", "Patch"))
                {
                    if (Calls(cursor, "HarmonyLib.AccessTools", "EnumeratorMoveNext")) return false;
                    cursor = cursor.Next;
                }
                return cursor != null;
            }), "candidate-does-not-wrap-marine-source-in-enumerator-lookup");
            Check(awake.Count(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "HandleBossKilled") == 6
                && awake.Count(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "StoryPastProgressTranspiler") == 6,
                "candidate-retains-five-story-hooks-and-pilot-end-source");
            Instruction[] prefix = plugin.Methods.Single(method => method.Name == "PastSceneClientDirectorPrefix").Body.Instructions.ToArray();
            Check(prefix.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "get_IsClient"))
                && prefix.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.Name == "sessionStarted";
                }) && prefix.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.Name == "pastSceneApplyingControl";
                }), "candidate-keeps-existing-client-director-prefix-semantics");
            Check(plugin.Methods.Single(method => method.Name == "InstallPastSceneHooks").Body.Instructions.Any(instruction =>
                instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "PastSceneClientDirectorPrefix")
                && !plugin.Methods.Single(method => method.Name == "ApplyPastSceneFrame").Body.Instructions.Any(instruction =>
                    Calls(instruction, "PastLabMarineController", "OnBossKilled")),
                "candidate-existing-scene-control-does-not-reenter-marine-ledger-method");
            Instruction[] wrapper = plugin.Methods.Single(method => method.Name == "SetStoryPastFlag").Body.Instructions.ToArray();
            int originalCall = Array.FindIndex(wrapper, instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag"));
            int publish = Array.FindIndex(wrapper, instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "PublishBossFlagProgress"));
            Check(originalCall >= 0 && publish > originalCall && wrapper.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4_8),
                "candidate-original-role-call-precedes-marine-kind7");
            Instruction[] receive = plugin.Methods.Single(method => method.Name == "HandleBossFlagProgress").Body.Instructions.ToArray();
            Instruction[] roleCalls = receive.Where(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")).ToArray();
            Check(roleCalls.Length == 7 && roleCalls.Count(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 3) == 5
                && roleCalls.Count(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 2) == 2,
                "candidate-keeps-two-session-plus-five-fixed-story-consumers");
            Check(roleCalls.Any(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 3
                && instruction.Previous.Previous.Previous.OpCode == OpCodes.Ldc_I4_5
                && Convert.ToInt32(instruction.Previous.Previous.Operand) == 1000 && instruction.Previous.OpCode == OpCodes.Ldc_I4_1),
                "candidate-client-marine-writes-explicit-soldier1000true");
            Check(receive.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 2
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 5
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "get_IsInSession")) == 1,
                "candidate-marine-reuses-past-stat-world-and-session-consumers");
            Check(!receive.Any(instruction => Calls(instruction, "PastLabMarineController", "OnBossKilled")
                || Calls(instruction, "AIActor", "HandleRewards") || Calls(instruction, "SaveManager", "Save")),
                "candidate-consumer-does-not-replay-native-director-or-save");
            Check(Convert.ToByte(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "CompatibilityRevision").Constant) == 281
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.281.0",
                "candidate-protocol-and-plugin-both278");
        }
        Console.WriteLine("MARINE_PAST_PROGRESS_NATIVE_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
