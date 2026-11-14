using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class HunterPastProgressNativeIlTests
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
            TypeDefinition guide = native.MainModule.GetType("GuidePastController");
            TypeDefinition ending = guide.NestedTypes.Single(type => type.Name == "<HandleBossKilled>c__Iterator4");
            Instruction[] original = ending.Methods.Single(method => method.Name == "MoveNext").Body.Instructions.ToArray();
            Check(guide.Methods.Single(method => method.Name == "HandleBossKilled").ReturnType.FullName == "System.Collections.IEnumerator"
                && guide.Methods.Single(method => method.Name == "OnBossKilled").Body.Instructions.Any(instruction =>
                    Calls(instruction, "GuidePastController", "HandleBossKilled")), "native-guide-source-is-real-ending-iterator");
            Check(Convert.ToInt32(native.MainModule.GetType("PlayableCharacters").Fields.Single(field => field.Name == "Guide").Constant) == 6
                && Convert.ToInt32(native.MainModule.GetType("GungeonFlags").Fields.Single(field => field.Name == "BOSSKILLED_GUIDE_PAST").Constant) == 18004,
                "native-guide-role-and-world-values-original");
            Check(original.Count(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")) == 1
                && original.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 1
                && original.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 1,
                "native-guide-iterator-has-three-original-writers");
            Instruction role = original.Single(instruction => instruction.Offset == 0x004d);
            Instruction stat = original.Single(instruction => instruction.Offset == 0x005e);
            Instruction world = original.Single(instruction => instruction.Offset == 0x006e);
            Check(Calls(role, "GameStatsManager", "SetCharacterSpecificFlag") && ((MethodReference)role.Operand).Parameters.Count == 3
                && role.Previous.Previous.Previous.OpCode == OpCodes.Ldc_I4_6
                && Convert.ToInt32(role.Previous.Previous.Operand) == 1000 && role.Previous.OpCode == OpCodes.Ldc_I4_1,
                "native-guide-explicit-guide1000true-stack");
            Check(Calls(stat, "GameStatsManager", "RegisterStatChange")
                && ((MethodReference)stat.Operand).Parameters[1].ParameterType.FullName == "System.Single"
                && Convert.ToInt32(stat.Previous.Previous.Operand) == 50
                && stat.Previous.OpCode == OpCodes.Ldc_R4 && Convert.ToSingle(stat.Previous.Operand) == 1f,
                "native-guide-past-stat-keeps-original-float-one");
            Check(Calls(world, "GameStatsManager", "SetFlag") && Convert.ToInt32(world.Previous.Previous.Operand) == 18004
                && world.Previous.OpCode == OpCodes.Ldc_I4_1 && role.Offset < stat.Offset && stat.Offset < world.Offset,
                "native-guide-order-role-then-stat-then-world");
            TypeDefinition death = native.MainModule.GetType("BossFinalGuideDeathController");
            Check(death.Methods.Concat(death.NestedTypes.SelectMany(type => type.Methods)).Any(method => method.HasBody
                && method.Body.Instructions.Any(instruction => Calls(instruction, "GuidePastController", "OnBossKilled"))),
                "native-guide-death-reaches-original-entry");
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
            Instruction[] guideSites = awake.Where(instruction => instruction.OpCode == OpCodes.Ldstr
                && (string)instruction.Operand == "HandleBossKilled" && instruction.Previous.Previous.Operand is TypeReference
                && ((TypeReference)instruction.Previous.Previous.Operand).FullName == "GuidePastController").ToArray();
            Check(guideSites.Length == 2 && guideSites.All(instruction => {
                Instruction cursor = instruction.Next;
                bool enumerator = false;
                while (cursor != null && !Calls(cursor, "HarmonyLib.Harmony", "Patch"))
                {
                    if (Calls(cursor, "HarmonyLib.AccessTools", "EnumeratorMoveNext")) enumerator = true;
                    cursor = cursor.Next;
                }
                return enumerator && cursor != null;
            }), "candidate-guide-hooks-target-real-movenext-not-factory");
            Check(guideSites.Select(instruction => {
                Instruction cursor = instruction.Next;
                while (cursor != null && cursor.OpCode != OpCodes.Ldstr) cursor = cursor.Next;
                return cursor == null ? "" : (string)cursor.Operand;
            }).OrderBy(name => name).SequenceEqual(new[] { "BossFlagProgressTranspiler", "StoryPastProgressTranspiler" }),
                "candidate-guide-has-one-world-and-one-story-source-hook");
            Check(awake.Count(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "HandleBossKilled") == 6
                && awake.Count(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "StoryPastProgressTranspiler") == 6,
                "candidate-keeps-prior-story-hooks-and-pilot-end-source");
            Instruction[] wrapper = plugin.Methods.Single(method => method.Name == "SetStoryPastFlag").Body.Instructions.ToArray();
            int originalCall = Array.FindIndex(wrapper, instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag"));
            int publish = Array.FindIndex(wrapper, instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "PublishBossFlagProgress"));
            Check(originalCall >= 0 && publish > originalCall && wrapper.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4_8),
                "candidate-original-role-call-precedes-guide-kind8");
            Check(wrapper.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "get_IsClient"))
                && !wrapper.Any(instruction => Calls(instruction, "GameStatsManager", "GetFlag")
                    || Calls(instruction, "GameStatsManager", "RegisterStatChange")),
                "candidate-client-source-does-not-publish-or-infer-other-ledgers");
            Instruction[] advance = plugin.Methods.Single(method => method.Name == "AdvanceGuideEnding").Body.Instructions.ToArray();
            Check(advance.Count(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return instruction.OpCode == OpCodes.Stfld && field != null && field.Name == "guideEndingMoveNextDepth";
            }) == 2 && plugin.Methods.Single(method => method.Name == "AdvanceGuideEnding").Body.ExceptionHandlers.Any(handler =>
                handler.HandlerType == ExceptionHandlerType.Finally), "candidate-guide-depth-still-clears-in-original-finally");
            Instruction[] active = plugin.Methods.Single(method => method.Name == "get_GuideAuthorityWriteActive").Body.Instructions.ToArray();
            Check(active.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "get_IsClient"))
                && active.Any(instruction => instruction.Operand is FieldReference && ((FieldReference)instruction.Operand).Name == "guideEndingMoveNextDepth")
                && active.Any(instruction => instruction.Operand is FieldReference && ((FieldReference)instruction.Operand).Name == "guideEndingReplay"),
                "candidate-guide-fence-remains-synchronous-depth-and-lease");
            Check(new[] { "GuideClientFlagWritePrefix", "GuideClientCharacterFlagWritePrefix", "GuideClientStatWritePrefix" }.All(name =>
                plugin.Methods.Single(method => method.Name == name).Body.Instructions.Any(instruction =>
                    Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "get_GuideAuthorityWriteActive"))),
                "candidate-keeps-all-three-original-guide-writer-prefixes");
            Instruction[] receive = plugin.Methods.Single(method => method.Name == "HandleBossFlagProgress").Body.Instructions.ToArray();
            Instruction[] roleCalls = receive.Where(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")).ToArray();
            Check(roleCalls.Length == 7 && roleCalls.Count(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 3) == 5
                && roleCalls.Count(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 2) == 2,
                "candidate-keeps-two-session-plus-five-fixed-story-consumers");
            Check(roleCalls.Any(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 3
                && instruction.Previous.Previous.Previous.OpCode == OpCodes.Ldc_I4_6
                && Convert.ToInt32(instruction.Previous.Previous.Operand) == 1000 && instruction.Previous.OpCode == OpCodes.Ldc_I4_1),
                "candidate-client-guide-writes-explicit-guide1000true");
            Check(receive.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 2
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 5
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "get_IsInSession")) == 1,
                "candidate-guide-reuses-past-stat-world-and-session-consumers");
            Check(!receive.Any(instruction => Calls(instruction, "GuidePastController", "OnBossKilled")
                || Calls(instruction, "GuidePastController", "HandleBossKilled") || Calls(instruction, "AIActor", "HandleRewards")
                || Calls(instruction, "SaveManager", "Save")), "candidate-consumer-does-not-replay-director-rewards-or-save");
            Check(Convert.ToByte(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "CompatibilityRevision").Constant) == 281
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.281.0",
                "candidate-protocol-and-plugin-both278");
        }
        Console.WriteLine("HUNTER_PAST_PROGRESS_NATIVE_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
