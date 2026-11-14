using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class PilotPastProgressNativeIlTests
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
            TypeDefinition pilot = native.MainModule.GetType("PilotPastController");
            TypeDefinition bossIterator = pilot.NestedTypes.Single(type => type.Name == "<HandleBossKilled>c__Iterator5");
            TypeDefinition endIterator = pilot.NestedTypes.Single(type => type.Name == "<EndPastSuccess>c__Iterator2");
            Instruction[] boss = bossIterator.Methods.Single(method => method.Name == "MoveNext").Body.Instructions.ToArray();
            Instruction[] end = endIterator.Methods.Single(method => method.Name == "MoveNext").Body.Instructions.ToArray();
            Check(Convert.ToInt32(native.MainModule.GetType("PlayableCharacters").Fields.Single(field => field.Name == "Pilot").Constant) == 0
                && Convert.ToInt32(native.MainModule.GetType("CharacterSpecificGungeonFlags").Fields.Single(field => field.Name == "KILLED_PAST").Constant) == 1000
                && Convert.ToInt32(native.MainModule.GetType("TrackedStats").Fields.Single(field => field.Name == "TIMES_KILLED_PAST").Constant) == 50,
                "native-pilot-story-character-and-stat-values-are-original");
            Check(Convert.ToInt32(native.MainModule.GetType("GungeonFlags").Fields.Single(field => field.Name == "BOSSKILLED_ROGUE_PAST").Constant) == 18001,
                "native-pilot-world-flag-is-original18001");
            Check(pilot.Methods.Single(method => method.Name == "OnBossKilled").Body.Instructions.Any(instruction =>
                Calls(instruction, "PilotPastController", "HandleBossKilled")), "native-boss-entry-reaches-own-ending-factory");
            Check(boss.Count(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")) == 1
                && boss.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 1
                && boss.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 1,
                "native-boss-iterator-has-three-distinct-writer-families");
            int characterIndex = Array.FindIndex(boss, instruction => instruction.Offset == 0x0045);
            Check(Calls(boss[characterIndex], "GameStatsManager", "SetCharacterSpecificFlag")
                && ((MethodReference)boss[characterIndex].Operand).Parameters.Count == 3
                && Calls(boss[characterIndex - 4], "GameStatsManager", "get_Instance")
                && boss[characterIndex - 3].OpCode == OpCodes.Ldc_I4_0
                && Convert.ToInt32(boss[characterIndex - 2].Operand) == 1000
                && boss[characterIndex - 1].OpCode == OpCodes.Ldc_I4_1,
                "native-boss-role-stack-is-explicit-pilot1000true-not-session-role");
            int worldIndex = Array.FindIndex(boss, instruction => instruction.Offset == 0x0055);
            int statIndex = Array.FindIndex(boss, instruction => instruction.Offset == 0x0066);
            Check(Calls(boss[worldIndex], "GameStatsManager", "SetFlag")
                && Convert.ToInt32(boss[worldIndex - 2].Operand) == 18001
                && boss[worldIndex - 1].OpCode == OpCodes.Ldc_I4_1 && worldIndex > characterIndex,
                "native-world18001-follows-character-writer");
            Check(Calls(boss[statIndex], "GameStatsManager", "RegisterStatChange")
                && ((MethodReference)boss[statIndex].Operand).Parameters[1].ParameterType.FullName == "System.Single"
                && Convert.ToInt32(boss[statIndex - 2].Operand) == 50
                && boss[statIndex - 1].OpCode == OpCodes.Ldc_R4 && Convert.ToSingle(boss[statIndex - 1].Operand) == 1f
                && statIndex > worldIndex, "native-stat50-float-one-follows-world-not-meta-ten");
            Check(end.Count(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")) == 1
                && !end.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag")
                    || Calls(instruction, "GameStatsManager", "RegisterStatChange")), "native-end-success-has-only-original-character-writer");
            int endWrite = Array.FindIndex(end, instruction => instruction.Offset == 0x002d);
            Check(Calls(end[endWrite], "GameStatsManager", "SetCharacterSpecificFlag")
                && end[endWrite - 3].OpCode == OpCodes.Ldc_I4_0
                && Convert.ToInt32(end[endWrite - 2].Operand) == 1000
                && end[endWrite - 1].OpCode == OpCodes.Ldc_I4_1,
                "native-end-success-keeps-explicit-pilot1000");
            TypeDefinition manager = native.MainModule.GetType("GameStatsManager");
            Instruction[] characterWriter = manager.Methods.Single(method => method.Name == "SetCharacterSpecificFlag"
                && method.Parameters.Count == 3).Body.Instructions.ToArray();
            Check(characterWriter.Any(instruction => Calls(instruction, "GameStats", "SetFlag"))
                && characterWriter.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.Name == "m_sessionCharacter";
                }), "native-three-parameter-writer-routes-explicit-role-to-session-or-history");
            Check(characterWriter.Any(instruction => Calls(instruction, "GameManager", "get_PrimaryPlayer"))
                && characterWriter.Any(instruction => Calls(instruction, "PlayerController", "get_IsTemporaryEeveeForUnlock"))
                && characterWriter.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.Name == "IsUsingAlternateCostume";
                }), "native-character-writer-owns-local-costume-and-temporary-eevee-conditions");
            Instruction[] register = manager.Methods.Single(method => method.Name == "RegisterStatChange").Body.Instructions.ToArray();
            Instruction sessionRead = register.First(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return instruction.OpCode == OpCodes.Ldfld && field != null && field.Name == "m_sessionStats";
            });
            Instruction noSessionLog = register.Single(instruction => Calls(instruction, "UnityEngine.Debug", "LogError"));
            Check(sessionRead.Next.OpCode == OpCodes.Brtrue && sessionRead.Next.Next.OpCode == OpCodes.Ldstr
                && sessionRead.Next.Next.Next == noSessionLog && noSessionLog.Next.OpCode == OpCodes.Ret
                && sessionRead.Next.Operand == noSessionLog.Next.Next,
                "native-stat-no-session-fallthrough-logs-and-returns-without-increment");
            Instruction[] generator = native.MainModule.GetType("Dungeonator.Dungeon").Methods.Single(method =>
                method.Name == "GeneratePlayerIfNecessary").Body.Instructions.ToArray();
            Check(generator.Any(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return field != null && field.Name == "ForceRegenerationOfCharacters";
            }) && generator.Any(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return field != null && field.Name == "defaultPlayerPrefab";
            }) && generator.Any(instruction => Calls(instruction, "PlayerController", "SetTemporaryEeveeSafeNoShader")),
                "native-generation-carries-own-temporary-state-into-resource-selected-ship");
            Instruction[] actorRewards = native.MainModule.GetType("AIActor").Methods.Single(method => method.Name == "HandleRewards")
                .Body.Instructions.ToArray();
            Check(actorRewards.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag"))
                && actorRewards.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.Name == "FlagToSetOnDeath";
                }), "native-actor-resource-flag-is-an-additional-original-world-source-not-story-stat");

            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            Instruction[] flagWrapper = plugin.Methods.Single(method => method.Name == "SetStoryPastFlag").Body.Instructions.ToArray();
            int flagCall = Array.FindIndex(flagWrapper, instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag"));
            int flagPublish = Array.FindIndex(flagWrapper, instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "PublishBossFlagProgress"));
            Check(flagCall >= 0 && flagPublish > flagCall && flagWrapper.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4_4)
                && ((MethodReference)flagWrapper[flagCall].Operand).Parameters.Count == 3,
                "candidate-pilot-wrapper-keeps-explicit-role-original-call-before-kind4");
            Check(!flagWrapper.Any(instruction => Calls(instruction, "GameStatsManager", "GetFlag")
                || Calls(instruction, "GameStatsManager", "RegisterStatChange")), "candidate-role-wrapper-does-not-infer-stat-or-copy-old-world-history");
            Instruction[] statWrapper = plugin.Methods.Single(method => method.Name == "RegisterStoryPastStat").Body.Instructions.ToArray();
            int activeRead = Array.FindIndex(statWrapper, instruction => Calls(instruction, "GameStatsManager", "get_IsInSession"));
            int statCall = Array.FindIndex(statWrapper, instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange"));
            int statPublish = Array.FindIndex(statWrapper, instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "PublishBossFlagProgress"));
            Check(activeRead >= 0 && statCall > activeRead && statPublish > statCall
                && statWrapper[statPublish - 1].OpCode == OpCodes.Ldc_I4_5,
                "candidate-stat-wrapper-samples-session-and-keeps-original-before-kind5");
            Check(plugin.NestedTypes.Where(type => type.Name.Contains("StoryPastProgressTranspiler")).Any(type =>
                type.Methods.Any(method => method.HasBody
                    && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "SetStoryPastFlag")
                    && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "RegisterStoryPastStat"))),
                "candidate-pilot-transpiler-has-both-exact-writer-targets");
            Instruction[] awake = plugin.Methods.Single(method => method.Name == "Awake").Body.Instructions.ToArray();
            Check(awake.Count(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "HandleBossKilled") == 6
                && awake.Count(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "EndPastSuccess") == 2
                && awake.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "PastSceneStartPrefix")
                && awake.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "StoryPastProgressTranspiler"),
                "candidate-installs-both-pilot-iterators-and-end-factory-prefix");
            Instruction[] prefix = plugin.Methods.Single(method => method.Name == "PastSceneStartPrefix").Body.Instructions.ToArray();
            Check(prefix.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "get_IsClient"))
                && prefix.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "PastSceneNoLocalDirector")),
                "candidate-existing-end-prefix-keeps-client-empty-director");
            Instruction[] receive = plugin.Methods.Single(method => method.Name == "HandleBossFlagProgress").Body.Instructions.ToArray();
            Instruction[] roleCalls = receive.Where(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")).ToArray();
            Check(roleCalls.Length == 7 && roleCalls.Count(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 2) == 2
                && roleCalls.Count(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 3) == 5,
                "candidate-client-has-separate-hell-session-and-pilot-explicit-role-writers");
            int pilotConsume = Array.IndexOf(receive, roleCalls.Single(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 3
                && instruction.Previous.Previous.Previous.OpCode == OpCodes.Ldc_I4_0));
            Check(receive[pilotConsume - 3].OpCode == OpCodes.Ldc_I4_0 && Convert.ToInt32(receive[pilotConsume - 2].Operand) == 1000
                && receive[pilotConsume - 1].OpCode == OpCodes.Ldc_I4_1,
                "candidate-client-pilot-kind-does-not-write-current-session-role");
            Instruction[] statCalls = receive.Where(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")).ToArray();
            Check(statCalls.Length == 2 && statCalls.Any(instruction => {
                int index = Array.IndexOf(receive, instruction);
                return Convert.ToInt32(receive[index - 2].Operand) == 50 && Convert.ToSingle(receive[index - 1].Operand) == 1f;
            }) && statCalls.Any(instruction => {
                int index = Array.IndexOf(receive, instruction);
                return Convert.ToInt32(receive[index - 2].Operand) == 25 && Convert.ToSingle(receive[index - 1].Operand) == 10f;
            }), "candidate-client-keeps-past-one-and-super-meta-ten-independent");
            Check(receive.Count(instruction => Calls(instruction, "GameStatsManager", "get_IsInSession")) == 1
                && !receive.Any(instruction => Calls(instruction, "SaveManager", "Save") || Calls(instruction, "GameStatsManager", "Save")),
                "candidate-two-stat-kinds-share-one-local-session-boundary-without-save");
            Check(Convert.ToByte(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "CompatibilityRevision").Constant) == 281
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.281.0",
                "candidate-protocol-and-plugin-use278");
        }
        Console.WriteLine("PILOT_PAST_PROGRESS_NATIVE_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
