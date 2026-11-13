using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class SettlementDeathStatNativeIlTests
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
    private static bool Calls(Instruction instruction, string type, string name)
    {
        MethodReference target = instruction.Operand as MethodReference;
        return target != null && target.DeclaringType.FullName == type && target.Name == name;
    }
    private static bool Writes(Instruction instruction, string name)
    {
        FieldReference field = instruction.Operand as FieldReference;
        return instruction.OpCode == OpCodes.Stfld && field != null && field.Name == name;
    }
    private static int Integer(Instruction instruction)
    {
        if (instruction.OpCode == OpCodes.Ldc_I4_0) return 0;
        if (instruction.OpCode == OpCodes.Ldc_I4_1) return 1;
        if (instruction.OpCode == OpCodes.Ldc_I4_2) return 2;
        if (instruction.OpCode == OpCodes.Ldc_I4_3) return 3;
        if (instruction.OpCode == OpCodes.Ldc_I4_4) return 4;
        if (instruction.OpCode == OpCodes.Ldc_I4_5) return 5;
        if (instruction.OpCode == OpCodes.Ldc_I4_6) return 6;
        if (instruction.OpCode == OpCodes.Ldc_I4_7) return 7;
        if (instruction.OpCode == OpCodes.Ldc_I4_8) return 8;
        return Convert.ToInt32(instruction.Operand);
    }
    public static int Main(string[] args)
    {
        using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(args[0]))
        using (AssemblyDefinition product = AssemblyDefinition.ReadAssembly(args[1]))
        {
            TypeDefinition manager = native.MainModule.GetType("GameStatsManager");
            MethodDefinition register = Method(manager, "RegisterStatChange");
            Check(!register.IsStatic && register.ReturnType.FullName == "System.Void"
                && register.Parameters.Select(parameter => parameter.ParameterType.FullName)
                    .SequenceEqual(new[] { "TrackedStats", "System.Single" }), "native-stat-writer-signature");
            int deathStat = Convert.ToInt32(native.MainModule.GetType("TrackedStats").Fields
                .Single(field => field.Name == "NUMBER_DEATHS").Constant);
            TypeDefinition plugin = product.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            MethodDefinition record = Method(plugin, "RecordLocalSettlementDeath");
            Instruction[] body = record.Body.Instructions.ToArray();
            int writer = Array.FindIndex(body, instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange"));
            Check(writer >= 2 && Integer(body[writer - 2]) == deathStat
                && body[writer - 1].OpCode == OpCodes.Ldc_R4 && (float)body[writer - 1].Operand == 1f,
                "compiled-write-is-native-number-deaths-plus-one");
            Check(body.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 1
                && Array.FindIndex(body, instruction => Writes(instruction, "settlementDeathRecorded")) > writer,
                "compiled-once-state-follows-single-stat-write");
            foreach (string entry in new[] { "FreezeSettlement", "HandleSettlement" })
            {
                Instruction[] entryBody = Method(plugin, entry).Body.Instructions.ToArray();
                int finalized = Array.FindIndex(entryBody, instruction => Writes(instruction, "settlementFinalized"));
                int recording = Array.FindIndex(entryBody, instruction => Calls(instruction, plugin.FullName, record.Name));
                Check(finalized >= 0 && recording > finalized, "compiled-record-after-finalize-" + entry);
            }
            Instruction[] reset = Method(plugin, "ResetSettlement").Body.Instructions.ToArray();
            int clear = Array.FindIndex(reset, instruction => Writes(instruction, "settlementDeathRecorded"));
            Check(clear > 0 && reset[clear - 1].OpCode == OpCodes.Ldc_I4_0, "compiled-normal-reset-clears-once-state");
            Check(!Method(plugin, "RepublishSettlement").Body.Instructions.Any(instruction =>
                Calls(instruction, plugin.FullName, record.Name) || Writes(instruction, "settlementDeathRecorded")),
                "compiled-republish-does-not-reset-or-recount");
            Check(!body.Any(instruction => Calls(instruction, "SaveManager", "Save")
                || Calls(instruction, "GameStatsManager", "Save") || Calls(instruction, "GameStatsManager", "SetFlag")
                || Calls(instruction, "GameStatsManager", "SetCharacterSpecificFlag")), "compiled-record-adds-no-save-or-flag-write");
            TypeDefinition wire = product.MainModule.GetType("EtgMultiplayer.WireProtocol");
            Check(Convert.ToInt32(wire.Fields.Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(wire.Fields.Single(field => field.Name == "CompatibilityRevision").Constant) == 266,
                "compiled-wire-revision-unchanged");
            Check((string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.266.0",
                "compiled-plugin-version-unchanged");
        }
        Console.WriteLine("SETTLEMENT-DEATH-IL checks=" + checks + " failures=" + failures + " nativeExecution=false");
        return failures == 0 ? 0 : 1;
    }
}
