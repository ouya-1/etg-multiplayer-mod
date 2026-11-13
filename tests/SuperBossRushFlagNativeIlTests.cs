using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class SuperBossRushFlagNativeIlTests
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
            TypeDefinition flags = native.MainModule.GetType("GungeonFlags");
            Check(Convert.ToInt32(flags.Fields.Single(field => field.Name == "SHERPA_SUPERBOSSRUSH_COMPLETE").Constant) == 30023
                && Convert.ToInt32(flags.Fields.Single(field => field.Name == "BOSSKILLED_SUPERBOSSRUSH").Constant) == 19705,
                "native-two-super-completion-enums-are-original-30023-and19705");
            TypeDefinition director = native.MainModule.GetType("InfinilichDeathController");
            TypeDefinition iterator = director.NestedTypes.Single(type => type.Name == "<OnDeathExplosionsCR>c__Iterator1");
            Instruction[] death = iterator.Methods.Single(method => method.Name == "MoveNext").Body.Instructions.ToArray();
            Instruction gate = death.Single(instruction => instruction.Offset == 0x0347);
            Check(Calls(death.Single(instruction => instruction.Offset == 0x0341), "GameManager", "get_CurrentGameMode")
                && death.Single(instruction => instruction.Offset == 0x0346).OpCode == OpCodes.Ldc_I4_3
                && gate.OpCode == OpCodes.Bne_Un && ((Instruction)gate.Operand).Offset == 0x0437,
                "native-super-only-gate-is-mode3-and-skips-entire-tail-otherwise");
            foreach (int offset in new[] { 0x0393, 0x03a3 })
            {
                Instruction write = death.Single(instruction => instruction.Offset == offset);
                int index = Array.IndexOf(death, write);
                int expected = offset == 0x0393 ? 30023 : 19705;
                Check(Calls(write, "GameStatsManager", "SetFlag") && ((MethodReference)write.Operand).Parameters.Count == 2
                    && Calls(death[index - 3], "GameStatsManager", "get_Instance")
                    && Convert.ToInt32(death[index - 2].Operand) == expected && death[index - 1].OpCode == OpCodes.Ldc_I4_1,
                    "native-super-writer-stack-original-value-" + expected);
            }
            Instruction personal = death.Single(instruction => instruction.Offset == 0x012e);
            Check(Calls(personal, "GameStatsManager", "SetCharacterSpecificFlag")
                && ((MethodReference)personal.Operand).Parameters[0].ParameterType.FullName == "CharacterSpecificGungeonFlags",
                "native-012e-personal-writer-is-not-world-setflag");
            Check(death.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 3
                && death.Count(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")) == 1
                && death.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 1,
                "native-iterator-three-world-one-personal-one-stat-call-families-are-distinct");
            Instruction meta = death.Single(instruction => instruction.Offset == 0x03b4);
            int metaIndex = Array.IndexOf(death, meta);
            Check(Calls(meta, "GameStatsManager", "RegisterStatChange")
                && Convert.ToInt32(death[metaIndex - 2].Operand) == 25 && Convert.ToSingle(death[metaIndex - 1].Operand) == 10f,
                "native-ten-meta-remains-independent-stat25-float10-call");
            Instruction eevee = death.Single(instruction => instruction.Offset == 0x0480);
            Check(Calls(eevee, "GameStatsManager", "SetFlag")
                && Convert.ToInt32(death[Array.IndexOf(death, eevee) - 2].Operand) == 130001,
                "native-eevee-world-writer-is-separate-130001-not-super-progress");
            int clockhairIndex = Array.FindIndex(death, instruction => Calls(instruction, "InfinilichDeathController", "HandleClockhair"));
            int restartIndex = Array.FindIndex(death, instruction => Calls(instruction, "GameManager", "QuickRestart"));
            int victoryIndex = Array.FindIndex(death, instruction => Calls(instruction, "AmmonomiconController", "OpenAmmonomicon"));
            Check(clockhairIndex >= 0 && restartIndex > clockhairIndex && death[restartIndex].Offset < 0x0341
                && victoryIndex > metaIndex, "native-clockhair-eevee-restart-and-victory-order-surrounds-original-super-tail");

            TypeDefinition plugin = candidate.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            Instruction[] initialize = plugin.Methods.Single(method => method.Name == ".cctor").Body.Instructions.ToArray();
            Check(new[] { 30023, 19705 }.All(value => initialize.Any(instruction => instruction.OpCode == OpCodes.Ldc_I4
                && Convert.ToInt32(instruction.Operand) == value)), "candidate-world-set-includes-both-original-super-values");
            MethodDefinition source = plugin.Methods.Single(method => method.Name == "SetSharedBossFlag");
            MethodDefinition validate = plugin.Methods.Single(method => method.Name == "BossFlagProgressPacketValid");
            Check(new[] { source, validate }.All(method => method.Body.Instructions.Any(instruction => {
                FieldReference field = instruction.Operand as FieldReference;
                return field != null && field.Name == "sharedBossFlags";
            })), "candidate-sender-and-receiver-boundary-read-one-shared-world-set");
            Check(plugin.Methods.Any(method => method.HasBody
                && method.Body.Instructions.Count(instruction => instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "OnDeathExplosionsCR") == 4
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "BossFlagProgressTranspiler")
                && method.Body.Instructions.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "PersonalCharacterProgressTranspiler")),
                "candidate-installs-world-and-personal-transpilers-on-original-iterator");
            Check(plugin.NestedTypes.Where(type => type.Name.Contains("BossFlagProgressTranspiler")).Any(type =>
                type.Methods.Any(method => method.HasBody && method.Body.Instructions.Any(instruction =>
                    instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "SetFlag"))),
                "candidate-world-transpiler-selects-world-method-identity");
            Check(plugin.NestedTypes.Where(type => type.Name.Contains("PersonalCharacterProgressTranspiler")).Any(type =>
                type.Methods.Any(method => method.HasBody && method.Body.Instructions.Any(instruction =>
                    instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "SetCharacterSpecificFlag"))),
                "candidate-personal-transpiler-selects-distinct-character-method-identity");
            Instruction[] wrapper = source.Body.Instructions.ToArray();
            Check(Array.FindIndex(wrapper, instruction => Calls(instruction, "GameStatsManager", "SetFlag"))
                < Array.FindIndex(wrapper, instruction => Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "PublishBossFlagProgress"))
                && wrapper.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 1,
                "candidate-world-wrapper-still-writes-original-once-before-publish");
            Instruction[] receive = plugin.Methods.Single(method => method.Name == "HandleBossFlagProgress").Body.Instructions.ToArray();
            Check(receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetFlag")) == 5
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")) == 7
                && receive.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 2,
                "candidate-client-world-personal-consumers-remain-separate-from-meta-credit");
            Check(plugin.Methods.Single(method => method.Name == "PastSceneDeathPrefix").Body.Instructions.Any(instruction =>
                Calls(instruction, "EtgMultiplayer.EtgMultiplayerPlugin", "get_IsClient"))
                && initialize.Any(instruction => instruction.OpCode == OpCodes.Ldstr
                    && (string)instruction.Operand == "InfinilichDeathController"),
                "candidate-retains-required-pr644-client-director-prefix-source");
            Check(Convert.ToByte(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(candidate.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields.Single(field => field.Name == "CompatibilityRevision").Constant) == 280
                && (string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.280.0",
                "candidate-protocol-and-plugin-both278");
        }
        Console.WriteLine("SUPER_BOSS_RUSH_FLAGS_NATIVE_IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
