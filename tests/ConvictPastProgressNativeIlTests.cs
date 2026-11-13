using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class ConvictPastProgressNativeIlTests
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
            TypeDefinition controller = native.MainModule.GetType("ConvictPastController");
            TypeDefinition iterator = controller.NestedTypes.Single(type => type.Name == "<HandleBossKilled>c__Iterator4");
            Instruction[] original = iterator.Methods.Single(method => method.Name == "MoveNext").Body.Instructions.ToArray();
            Check(Convert.ToInt32(native.MainModule.GetType("PlayableCharacters").Fields.Single(field => field.Name == "Convict").Constant) == 1
                && Convert.ToInt32(native.MainModule.GetType("GungeonFlags").Fields.Single(field => field.Name == "BOSSKILLED_CONVICT_PAST").Constant) == 18002,
                "native-convict-story-role-and-world-flag-original-values");
            Check(controller.Methods.Single(method => method.Name == "HandleBossKilled").Parameters.Count == 1
                && controller.Methods.Single(method => method.Name == "HandleBossKilled").Parameters[0].ParameterType.FullName == "UnityEngine.Transform",
                "native-ending-factory-keeps-original-boss-transform-argument");
            Check(controller.Methods.Single(method => method.Name == "OnBossKilled").Body.Instructions.Any(instruction =>
                Calls(instruction, "ConvictPastController", "HandleBossKilled"))
                && native.MainModule.GetType("BossFinalConvictDeathController").Methods.Single(method => method.Name == "OnBossDeath")
                    .Body.Instructions.Any(instruction => Calls(instruction, "ConvictPastController", "OnBossKilled")),
                "native-boss-death-reaches-original-controller-factory");
            Check(original.Count(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")) == 1
                && original.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 1
                && original.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 1,
                "native-ending-has-three-distinct-original-writers");
            Instruction role = original.Single(instruction => instruction.Offset == 0x0041);
            Check(Calls(role, "GameStatsManager", "SetCharacterSpecificFlag")
                && ((MethodReference)role.Operand).Parameters.Count == 3
                && role.Previous.Previous.Previous.OpCode == OpCodes.Ldc_I4_1
                && Convert.ToInt32(role.Previous.Previous.Operand) == 1000 && role.Previous.OpCode == OpCodes.Ldc_I4_1,
                "native-explicit-convict1000true-stack-not-current-session-role");
            Instruction world = original.Single(instruction => instruction.Offset == 0x0051);
            Instruction stat = original.Single(instruction => instruction.Offset == 0x0062);
            Check(Calls(world, "GameStatsManager", "SetFlag") && Convert.ToInt32(world.Previous.Previous.Operand) == 18002
                && world.Previous.OpCode == OpCodes.Ldc_I4_1 && role.Offset < world.Offset,
                "native-world18002-follows-role-writer");
            Check(Calls(stat, "GameStatsManager", "RegisterStatChange")
                && ((MethodReference)stat.Operand).Parameters[1].ParameterType.FullName == "System.Single"
                && Convert.ToInt32(stat.Previous.Previous.Operand) == 50
                && stat.Previous.OpCode == OpCodes.Ldc_R4 && Convert.ToSingle(stat.Previous.Operand) == 1f
                && world.Offset < stat.Offset, "native-past50-one-follows-world-before-car");
            TypeDefinition manager = native.MainModule.GetType("GameStatsManager");
            Instruction[] register = manager.Methods.Single(method => method.Name == "RegisterStatChange").Body.Instructions.ToArray();
            Instruction session = register.First(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return instruction.OpCode == OpCodes.Ldfld && field != null && field.Name == "m_sessionStats";
            });
            Instruction noSessionLog = register.Single(instruction => Calls(instruction, "UnityEngine.Debug", "LogError"));
            Check(session.Next.OpCode == OpCodes.Brtrue && session.Next.Next.OpCode == OpCodes.Ldstr
                && session.Next.Next.Next == noSessionLog && noSessionLog.Next.OpCode == OpCodes.Ret
                && session.Next.Operand == noSessionLog.Next.Next, "native-no-session-stat-returns-without-increment");
            Instruction[] nativeRole = manager.Methods.Single(method => method.Name == "SetCharacterSpecificFlag"
                && method.Parameters.Count == 3).Body.Instructions.ToArray();
            Check(nativeRole.Any(instruction => Calls(instruction, "GameManager", "get_PrimaryPlayer"))
                && nativeRole.Any(instruction => Calls(instruction, "PlayerController", "get_IsTemporaryEeveeForUnlock"))
                && nativeRole.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.Name == "IsUsingAlternateCostume";
                }), "native-fixed-role-writer-retains-local-costume-and-eevee-conditions");
            Instruction[] actor = native.MainModule.GetType("AIActor").Methods.Single(method => method.Name == "HandleRewards").Body.Instructions.ToArray();
            Check(actor.Any(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return field != null && field.Name == "FlagToSetOnDeath";
            }) && actor.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag")),
                "native-actor-has-independent-resource-selected-world-writer");

            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            Instruction[] roleWrapper = plugin.Methods.Single(method => method.Name == "SetStoryPastFlag").Body.Instructions.ToArray();
            int originalCall = Array.FindIndex(roleWrapper, instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag"));
            int publish = Array.FindIndex(roleWrapper, instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "PublishBossFlagProgress"));
            Check(originalCall >= 0 && publish > originalCall && ((MethodReference)roleWrapper[originalCall].Operand).Parameters.Count == 3
                && roleWrapper.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4_4)
                && roleWrapper.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4_6),
                "candidate-preserves-original-role-call-before-pilot-or-convict-kind");
            Check(roleWrapper.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "get_IsClient"))
                && !roleWrapper.Any(instruction => Calls(instruction, "GameStatsManager", "GetFlag")),
                "candidate-client-source-does-not-publish-or-infer-old-history");
            Instruction[] statWrapper = plugin.Methods.Single(method => method.Name == "RegisterStoryPastStat").Body.Instructions.ToArray();
            int activeRead = Array.FindIndex(statWrapper, instruction => Calls(instruction, "GameStatsManager", "get_IsInSession"));
            int statCall = Array.FindIndex(statWrapper, instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange"));
            int statPublish = Array.FindIndex(statWrapper, instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "PublishBossFlagProgress"));
            Check(activeRead >= 0 && statCall > activeRead && statPublish > statCall
                && statWrapper[statPublish - 1].OpCode == OpCodes.Ldc_I4_5,
                "candidate-shared-stat-wrapper-keeps-active-original-call-and-kind5");
            Instruction[] awake = plugin.Methods.Single(method => method.Name == "Awake").Body.Instructions.ToArray();
            Check(awake.Count(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "HandleBossKilled") == 6
                && awake.Count(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "EndPastSuccess") == 2
                && awake.Count(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "StoryPastProgressTranspiler") == 6,
                "candidate-installs-five-story-sources-and-retains-pilot-end-source");
            Check(awake.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "HandleRewards")
                && awake.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "BossFlagProgressTranspiler"),
                "candidate-retains-actor-original-world-source-hook");
            Instruction[] advance = plugin.Methods.Single(method => method.Name == "AdvanceConvictEnding").Body.Instructions.ToArray();
            Check(advance.Count(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return instruction.OpCode == OpCodes.Stfld && field != null && field.Name == "convictEndingMoveNextDepth";
            }) == 2 && plugin.Methods.Single(method => method.Name == "AdvanceConvictEnding").Body.ExceptionHandlers.Any(handler =>
                handler.HandlerType == ExceptionHandlerType.Finally), "candidate-replay-depth-still-clears-in-original-finally");
            Instruction[] active = plugin.Methods.Single(method => method.Name == "get_ConvictAuthorityWriteActive").Body.Instructions.ToArray();
            Check(active.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "get_IsClient"))
                && active.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.Name == "convictEndingMoveNextDepth";
                }) && active.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return field != null && field.Name == "convictEndingReplay";
                }), "candidate-original-replay-fence-is-synchronous-depth-and-lease");
            Check(new[] { "ConvictClientFlagWritePrefix", "ConvictClientCharacterFlagWritePrefix", "ConvictClientStatWritePrefix" }.All(name =>
                plugin.Methods.Single(method => method.Name == name).Body.Instructions.Any(instruction =>
                    Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "get_ConvictAuthorityWriteActive"))),
                "candidate-keeps-all-three-original-replay-writer-prefixes");
            Instruction[] receive = plugin.Methods.Single(method => method.Name == "HandleBossFlagProgress").Body.Instructions.ToArray();
            Instruction[] roleCalls = receive.Where(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")).ToArray();
            Check(roleCalls.Length == 7 && roleCalls.Count(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 3) == 5
                && roleCalls.Count(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 2) == 2,
                "candidate-retains-two-session-and-five-fixed-story-role-consumers");
            Check(roleCalls.Any(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 3
                && instruction.Previous.Previous.Previous.OpCode == OpCodes.Ldc_I4_1
                && Convert.ToInt32(instruction.Previous.Previous.Operand) == 1000 && instruction.Previous.OpCode == OpCodes.Ldc_I4_1),
                "candidate-convict-consumer-is-explicit-convict1000true");
            Check(roleCalls.Any(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 3
                && instruction.Previous.Previous.Previous.OpCode == OpCodes.Ldc_I4_0), "candidate-pilot-consumer-keeps-fixed-pilot");
            Check(receive.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 2
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "get_IsInSession")) == 1
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 5,
                "candidate-shares-past-one-without-duplicating-stat-world-or-session-boundary");
            Check(!receive.Any(instruction => Calls(instruction, "ConvictPastController", "OnBossKilled")
                || Calls(instruction, "ConvictPastController", "HandleBossKilled") || Calls(instruction, "AIActor", "HandleRewards")
                || Calls(instruction, "SaveManager", "Save")), "candidate-network-consumer-does-not-replay-director-rewards-or-save");
            Check(Convert.ToByte(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "CompatibilityRevision").Constant) == 280
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.280.0",
                "candidate-protocol-and-plugin-both278");
        }
        Console.WriteLine("CONVICT_PAST_PROGRESS_NATIVE_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
