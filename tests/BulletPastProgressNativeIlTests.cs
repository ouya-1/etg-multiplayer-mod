using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class BulletPastProgressNativeIlTests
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
            TypeDefinition bullet = native.MainModule.GetType("BulletPastRoomController");
            MethodDefinition entry = bullet.Methods.Single(method => method.Name == "TriggerBulletmanEnding");
            Instruction[] original = entry.Body.Instructions.ToArray();
            Instruction[] allBullet = bullet.Methods.Concat(bullet.NestedTypes.SelectMany(type => type.Methods))
                .Where(method => method.HasBody).SelectMany(method => method.Body.Instructions).ToArray();
            Check(entry.ReturnType.FullName == "System.Void" && entry.Parameters.Count == 0, "native-bullet-source-is-ordinary-void-entry");
            Check(allBullet.Count(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")) == 1
                && !allBullet.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag") || Calls(instruction, "GameStatsManager", "RegisterStatChange")),
                "native-bullet-whole-class-has-one-role-and-no-world-or-stat");
            Instruction role = original.Single(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag"));
            Check(((MethodReference)role.Operand).Parameters.Count == 2 && Convert.ToInt32(role.Previous.Previous.Operand) == 1000
                && role.Previous.OpCode == OpCodes.Ldc_I4_1, "native-bullet-role-is-two-parameter1000true-not-fixed-character");
            Instruction room = original.Single(instruction => instruction.Operand is FieldReference
                && ((FieldReference)instruction.Operand).Name == "RoomIdentifier");
            Check(room.Next.OpCode == OpCodes.Ldc_I4_3 && room.Next.Next.OpCode.FlowControl == FlowControl.Cond_Branch
                && room.Offset < role.Offset, "native-room-d-condition-precedes-original-role-writer");
            Check(original.Any(instruction => Calls(instruction, "BulletPastRoomController", "TriggerBulletmanEnding_CR")
                && instruction.Offset > role.Offset), "native-visual-coroutine-starts-after-role-write");
            TypeDefinition gunon = native.MainModule.GetType("GunonDeathController");
            Instruction[] allGunon = gunon.Methods.Concat(gunon.NestedTypes.SelectMany(type => type.Methods))
                .Where(method => method.HasBody).SelectMany(method => method.Body.Instructions).ToArray();
            Check(allGunon.Any(instruction => Calls(instruction, "BulletPastRoomController", "TriggerBulletmanEnding"))
                && !allGunon.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag")
                    || Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag") || Calls(instruction, "GameStatsManager", "RegisterStatChange")),
                "native-gunon-death-reaches-entry-without-another-ledger");
            TypeDefinition manager = native.MainModule.GetType("GameStatsManager");
            Instruction[] sessionWriter = manager.Methods.Single(method => method.Name == "SetCharacterSpecificFlag"
                && method.Parameters.Count == 2).Body.Instructions.ToArray();
            Check(sessionWriter.Any(instruction => instruction.Operand is FieldReference
                && ((FieldReference)instruction.Operand).Name == "m_sessionCharacter")
                && sessionWriter.Any(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")
                    && ((MethodReference)instruction.Operand).Parameters.Count == 3), "native-two-parameter-writer-uses-own-session-character");
            Instruction[] explicitWriter = manager.Methods.Single(method => method.Name == "SetCharacterSpecificFlag"
                && method.Parameters.Count == 3).Body.Instructions.ToArray();
            Check(explicitWriter.Any(instruction => Calls(instruction, "GameManager", "get_PrimaryPlayer"))
                && explicitWriter.Any(instruction => Calls(instruction, "GameManager", "get_SecondaryPlayer"))
                && explicitWriter.Any(instruction => Calls(instruction, "PlayerController", "get_IsTemporaryEeveeForUnlock")),
                "native-role-side-effects-keep-primary-and-cultist-secondary-selection");
            Instruction[] actor = native.MainModule.GetType("AIActor").Methods.Single(method => method.Name == "HandleRewards").Body.Instructions.ToArray();
            Check(actor.Any(instruction => instruction.Operand is FieldReference && ((FieldReference)instruction.Operand).Name == "FlagToSetOnDeath")
                && actor.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag"))
                && Convert.ToInt32(native.MainModule.GetType("GungeonFlags").Fields.Single(field => field.Name == "BOSSKILLED_BULLET_PAST").Constant) == 18006,
                "native-bullet-world-value-retains-resource-selected-actor-writer");

            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            Instruction[] awake = plugin.Methods.Single(method => method.Name == "Awake").Body.Instructions.ToArray();
            Instruction[] sites = awake.Where(instruction => instruction.OpCode == OpCodes.Ldstr
                && (string)instruction.Operand == "TriggerBulletmanEnding").ToArray();
            Check(sites.Length == 1 && sites[0].Previous.Previous.Operand is TypeReference
                && ((TypeReference)sites[0].Previous.Previous.Operand).FullName == "BulletPastRoomController", "candidate-bullet-has-one-exact-ordinary-source-hook");
            Check(sites.All(instruction => {
                Instruction cursor = instruction.Next;
                bool personal = false;
                while (cursor != null && !Calls(cursor, "HarmonyLib.Harmony", "Patch"))
                {
                    if (Calls(cursor, "HarmonyLib.AccessTools", "EnumeratorMoveNext")) return false;
                    if (cursor.OpCode == OpCodes.Ldstr && (string)cursor.Operand == "PersonalCharacterProgressTranspiler") personal = true;
                    cursor = cursor.Next;
                }
                return cursor != null && personal;
            }), "candidate-bullet-does-not-mispatch-visual-iterator");
            Check(awake.Count(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "PersonalCharacterProgressTranspiler") == 2,
                "candidate-personal-transpiler-serves-exact-hell-and-bullet-sources");
            Instruction[] wrapper = plugin.Methods.Single(method => method.Name == "SetPersonalCharacterProgressFlag").Body.Instructions.ToArray();
            int originalCall = Array.FindIndex(wrapper, instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag"));
            int publish = Array.FindIndex(wrapper, instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "PublishBossFlagProgress"));
            Check(originalCall >= 0 && publish > originalCall && ((MethodReference)wrapper[originalCall].Operand).Parameters.Count == 2
                && !wrapper.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag") || Calls(instruction, "GameStatsManager", "RegisterStatChange")),
                "candidate-personal-source-calls-original-once-without-invented-world-or-stat");
            Check(wrapper.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4 && Convert.ToInt32(instruction.Operand) == 1100)
                && wrapper.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4_2)
                && wrapper.Any(instruction => (instruction.OpCode == OpCodes.Ldc_I4_S || instruction.OpCode == OpCodes.Ldc_I4)
                    && Convert.ToInt32(instruction.Operand) == 10), "candidate-personal-source-distinguishes-hell2-from-bullet10");
            Instruction[] receive = plugin.Methods.Single(method => method.Name == "HandleBossFlagProgress").Body.Instructions.ToArray();
            Instruction[] roleCalls = receive.Where(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")).ToArray();
            Check(roleCalls.Length == 7 && roleCalls.Count(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 2) == 2
                && roleCalls.Count(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 3) == 5,
                "candidate-keeps-two-personal-and-five-fixed-role-consumers");
            Check(roleCalls.Any(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 2
                && Convert.ToInt32(instruction.Previous.Previous.Operand) == 1000 && instruction.Previous.OpCode == OpCodes.Ldc_I4_1),
                "candidate-bullet-consumer-keeps-own-session-two-parameter1000");
            Check(receive.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 2
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 5,
                "candidate-bullet-adds-no-stat-or-extra-world-consumer");
            Instruction[] gunonPrefix = plugin.Methods.Single(method => method.Name == "GunonClientEndingPrefix").Body.Instructions.ToArray();
            Check(gunonPrefix.Any(instruction => instruction.Operand is FieldReference && ((FieldReference)instruction.Operand).Name == "GunonEndingRoutine")
                && !gunonPrefix.Any(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")),
                "candidate-original-gunon-prefix-hands-off-visuals-without-ledger-write");
            Check(plugin.Methods.Single(method => method.Name == "InstallGunonReplayHooks").Body.Instructions.Any(instruction =>
                instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "GunonClientEndingPrefix")
                && plugin.Methods.Single(method => method.Name == "InstallPastSceneHooks").Body.Instructions.Any(instruction =>
                    instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "TriggerBulletmanEnding"),
                "candidate-retains-both-existing-client-entry-prefix-installations");
            Check(!receive.Any(instruction => Calls(instruction, "BulletPastRoomController", "TriggerBulletmanEnding")
                || Calls(instruction, "BulletPastRoomController", "TriggerBulletmanEnding_CR") || Calls(instruction, "AIActor", "HandleRewards")
                || Calls(instruction, "SaveManager", "Save")), "candidate-bullet-consumer-does-not-replay-director-or-save");
            Check(Convert.ToByte(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "CompatibilityRevision").Constant) == 281
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.281.0",
                "candidate-protocol-and-plugin-both281");
        }
        Console.WriteLine("BULLET_PAST_PROGRESS_NATIVE_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
