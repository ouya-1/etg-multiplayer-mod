using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class HellClearProgressNativeIlTests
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
        using (AssemblyDefinition harmony = AssemblyDefinition.ReadAssembly(arguments[2]))
        {
            TypeDefinition manager = native.MainModule.GetType("GameStatsManager");
            MethodDefinition sessionWriter = manager.Methods.Single(method => method.Name == "SetCharacterSpecificFlag"
                && method.Parameters.Count == 2);
            Check(sessionWriter.ReturnType.FullName == "System.Void"
                && sessionWriter.Parameters[0].ParameterType.FullName == "CharacterSpecificGungeonFlags"
                && sessionWriter.Parameters[1].ParameterType.FullName == "System.Boolean",
                "native-session-writer-has-original-two-argument-void-signature");
            Check(sessionWriter.Body.Instructions.Any(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return field != null && field.Name == "m_sessionCharacter";
            }) && sessionWriter.Body.Instructions.Any(instruction => {
                MethodReference method = instruction.Operand as MethodReference;
                return method != null && method.Name == "SetCharacterSpecificFlag" && method.Parameters.Count == 3;
            }), "native-session-overload-forwards-own-session-character");
            TypeDefinition characterFlags = native.MainModule.GetType("CharacterSpecificGungeonFlags");
            Check(Convert.ToInt32(characterFlags.Fields.Single(field => field.Name == "CLEARED_BULLET_HELL").Constant) == 1100,
                "native-hell-clear-character-flag-is-original-1100");
            TypeDefinition director = native.MainModule.GetType("InfinilichDeathController");
            TypeDefinition iterator = director.NestedTypes.Single(type => type.Name == "<OnDeathExplosionsCR>c__Iterator1");
            MethodDefinition deathEntry = director.Methods.Single(method => method.Name == "OnDeathExplosionsCR");
            Check(deathEntry.Body.Instructions.Any(instruction => {
                MethodReference method = instruction.Operand as MethodReference;
                return instruction.OpCode == OpCodes.Newobj && method != null && method.DeclaringType.FullName == iterator.FullName;
            }), "native-death-entry-constructs-the-observed-generated-iterator");
            Instruction[] death = iterator.Methods.Single(method => method.Name == "MoveNext").Body.Instructions.ToArray();
            Instruction[] writes = death.Where(instruction => {
                MethodReference method = instruction.Operand as MethodReference;
                return method != null && method.DeclaringType.FullName == "GameStatsManager"
                    && method.Name == "SetCharacterSpecificFlag" && method.Parameters.Count == 2;
            }).ToArray();
            Check(writes.Length == 1 && writes[0].Offset == 0x012e && writes[0].OpCode == OpCodes.Callvirt,
                "native-iterator-has-one-session-writer-at-observed-012e");
            int writeIndex = writes.Length == 1 ? Array.IndexOf(death, writes[0]) : -1;
            Check(writeIndex >= 3 && Calls(death[writeIndex - 3], "GameStatsManager", "get_Instance")
                && death[writeIndex - 2].OpCode == OpCodes.Ldc_I4 && Convert.ToInt32(death[writeIndex - 2].Operand) == 1100
                && death[writeIndex - 1].OpCode == OpCodes.Ldc_I4_1,
                "native-writer-stack-is-manager-original-1100-true");
            int clockhairIndex = Array.FindIndex(death, instruction => Calls(instruction, "InfinilichDeathController", "HandleClockhair"));
            Check(clockhairIndex >= 0 && writeIndex > clockhairIndex
                && death.Take(writeIndex).Any(instruction => Calls(instruction, "GameManager", "get_PrimaryPlayer")),
                "native-writer-follows-clockhair-and-original-primary-presence-source");
            Check(death.Any(instruction => instruction.Offset == 0x0393 && Calls(instruction, "GameStatsManager", "SetFlag"))
                && death.Any(instruction => instruction.Offset == 0x03a3 && Calls(instruction, "GameStatsManager", "SetFlag"))
                && death.Any(instruction => instruction.Offset == 0x03b4 && Calls(instruction, "GameStatsManager", "RegisterStatChange"))
                && death.Any(instruction => instruction.Offset == 0x0480 && Calls(instruction, "GameStatsManager", "SetFlag")),
                "native-super-two-flags-stat-and-eevee-tail-remain-separate-call-sites");
            TypeDefinition access = harmony.MainModule.GetType("HarmonyLib.AccessTools");
            Check(access.Methods.Any(method => method.Name == "EnumeratorMoveNext" && method.Parameters.Count == 1
                && method.Parameters[0].ParameterType.FullName == "System.Reflection.MethodBase"),
                "actual-harmony-provides-enumeratormovenext-methodbase-api");

            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            MethodDefinition install = plugin.Methods.Single(method => method.Name == "InstallPastSceneHooks");
            Instruction[] deathPrefix = plugin.Methods.Single(method => method.Name == "PastSceneDeathPrefix").Body.Instructions.ToArray();
            Check(install.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "OnBossDeath")
                && install.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "PastSceneDeathPrefix")
                && plugin.Methods.Single(method => method.Name == ".cctor").Body.Instructions.Any(instruction =>
                    instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "InfinilichDeathController"),
                "candidate-includes-required-pr644-infinilich-director-prefix-installation");
            Check(deathPrefix.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "get_IsClient"))
                && deathPrefix.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4_0),
                "candidate-pr644-prefix-retains-client-false-source");
            Check(plugin.Methods.Any(method => method.HasBody
                && method.Body.Instructions.Any(instruction => Calls(instruction, "HarmonyLib.AccessTools", "EnumeratorMoveNext"))
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "OnDeathExplosionsCR")
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "PersonalCharacterProgressTranspiler")),
                "candidate-installs-hell-transpiler-on-original-generated-movenext");
            Check(plugin.NestedTypes.Any(type => type.Methods.Any(method => method.HasBody
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "SetCharacterSpecificFlag")
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "SetPersonalCharacterProgressFlag"))),
                "candidate-iterator-transpiler-selects-session-writer-and-personal-wrapper");
            Instruction[] personal = plugin.Methods.Single(method => method.Name == "SetPersonalCharacterProgressFlag").Body.Instructions.ToArray();
            int personalWrite = Array.FindIndex(personal, instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag"));
            int personalPublish = Array.FindIndex(personal, instruction => Calls(instruction,
                "EtgMultiplayer.EtgMultiplayerPlugin", "PublishBossFlagProgress"));
            Check(personalWrite >= 0 && personalPublish > personalWrite
                && personal.Count(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")) == 1,
                "candidate-personal-wrapper-keeps-one-original-write-before-common-publish");
            Check(personalPublish > 0 && personal.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4_2)
                && personal.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4 && Convert.ToInt32(instruction.Operand) == 1100)
                && !personal.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag")
                    || Calls(instruction, "GameStatsManager", "GetFlag") || Calls(instruction, "GameStatsManager", "RegisterStatChange")),
                "candidate-personal-source-publishes-kind-two-without-world-stat-or-old-flag-inference");
            Instruction[] world = plugin.Methods.Single(method => method.Name == "SetSharedBossFlag").Body.Instructions.ToArray();
            int worldWrite = Array.FindIndex(world, instruction => Calls(instruction, "GameStatsManager", "SetFlag"));
            int worldPublish = Array.FindIndex(world, instruction => Calls(instruction,
                "EtgMultiplayer.EtgMultiplayerPlugin", "PublishBossFlagProgress"));
            Check(worldWrite >= 0 && worldPublish > worldWrite && world[worldPublish - 1].OpCode == OpCodes.Ldc_I4_0,
                "candidate-world-source-keeps-original-write-and-kind-zero-common-publish");
            Instruction[] publish = plugin.Methods.Single(method => method.Name == "PublishBossFlagProgress").Body.Instructions.ToArray();
            Check(publish.Any(instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "SendWorldPacket"))
                && !publish.Any(instruction => Calls(instruction, "GameStatsManager", "SetFlag")
                    || Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")),
                "candidate-shared-sender-only-delivers-facts-not-another-writer");
            Instruction[] receive = plugin.Methods.Single(method => method.Name == "HandleBossFlagProgress").Body.Instructions.ToArray();
            Check(receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 5
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")) == 7
                && receive.Where(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag"))
                    .Count(instruction => ((MethodReference)instruction.Operand).Parameters.Count == 2) == 2,
                "candidate-client-union-keeps-two-session-writers-and-five-story-writers");
            Check(receive.Count(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return field != null && field.Name == "characterIdentity";
            }) == 1 && !receive.Any(instruction => Calls(instruction, "GameStatsManager", "GetFlag"))
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 2,
                "candidate-client-does-not-copy-host-character-or-old-flags-and-keeps-separate-meta-kind");
            Check(plugin.Methods.Single(method => method.Name == "BossFlagProgressPacketValid").Body.Instructions.Any(instruction =>
                instruction.OpCode == OpCodes.Ldc_I4 && Convert.ToInt32(instruction.Operand) == 1100),
                "candidate-network-boundary-contains-closed-personal-1100-value");
            Check(plugin.Methods.Single(method => method.Name == "HandleWorldPacket").Body.Instructions.Any(instruction => Calls(instruction,
                "EtgMultiplayer.EtgMultiplayerPlugin", "HandleBossFlagProgress"))
                && plugin.Methods.Single(method => method.Name == "HandleClientWorldPacket").Body.Instructions.Any(instruction => Calls(instruction,
                    "EtgMultiplayer.EtgMultiplayerPlugin", "HandleBossFlagProgressAck")), "candidate-existing-downstream-and-ack-dispatch-remain-connected");
            Check(plugin.Methods.Single(method => method.Name == "Update").Body.Instructions.Any(instruction => Calls(instruction,
                "EtgMultiplayer.EtgMultiplayerPlugin", "TickBossFlagProgress"))
                && plugin.Methods.Single(method => method.Name == "ResetLocalSessionState").Body.Instructions.Any(instruction => Calls(instruction,
                    "EtgMultiplayer.EtgMultiplayerPlugin", "RefreshBossFlagProgressRun")), "candidate-existing-retry-and-explicit-session-reset-remain-connected");
            Check(Convert.ToByte(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "CompatibilityRevision").Constant) == 278
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.278.0",
                "candidate-protocol-and-plugin-use-unoccupied-278");
            Check(!plugin.Methods.Where(method => method.Name == "SetPersonalCharacterProgressFlag" || method.Name == "HandleBossFlagProgress")
                .Any(method => method.Body.Instructions.Any(instruction => Calls(instruction, "SaveManager", "Save"))),
                "candidate-hell-path-does-not-add-explicit-save-or-migration");
        }
        Console.WriteLine("HELL_CLEAR_PROGRESS_NATIVE_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
