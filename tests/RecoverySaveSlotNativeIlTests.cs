using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class RecoverySaveSlotNativeIlTests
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
    private static bool Calls(MethodDefinition method, string type, string name)
    {
        return method.Body.Instructions.Any(instruction => {
            MethodReference target = instruction.Operand as MethodReference;
            return target != null && target.DeclaringType.FullName == type && target.Name == name;
        });
    }
    private static bool FieldAccess(MethodDefinition method, string type, string name, OpCode operation)
    {
        return method.Body.Instructions.Any(instruction => {
            FieldReference field = instruction.Operand as FieldReference;
            return instruction.OpCode == operation && field != null && field.DeclaringType.FullName == type && field.Name == name;
        });
    }
    public static int Main(string[] args)
    {
        using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(args[0]))
        using (AssemblyDefinition product = AssemblyDefinition.ReadAssembly(args[1]))
        {
            TypeDefinition manager = native.MainModule.GetType("GameStatsManager");
            TypeDefinition saves = native.MainModule.GetType("SaveManager");
            MethodDefinition load = Method(manager, "Load");
            Check(load.IsStatic && load.ReturnType.FullName == "System.Void" && load.Parameters.Count == 0,
                "native-load-is-static-noarg-hook-target");
            Check(Calls(load, "SaveManager", "Init") && Calls(load, "SaveManager", "Load"),
                "native-load-initializes-slot-before-reading-stats");
            Check(saves.NestedTypes.Single(type => type.Name == "SaveSlot").Fields.Where(field => field.HasConstant)
                .Select(field => field.Name + "=" + field.Constant).SequenceEqual(new[] { "A=0", "B=1", "C=2", "D=3" }),
                "native-save-slot-enum-is-four-personal-slots");
            TypeDefinition plugin = product.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            TypeDefinition checkpoint = plugin.NestedTypes.Single(type => type.Name == "CheckpointPlayer");
            TypeDefinition journal = plugin.NestedTypes.Single(type => type.Name == "ClientRecoveryJournal");
            foreach (TypeDefinition record in new[] { checkpoint, journal })
                Check(record.Fields.Single(field => field.Name == "nativeSaveSlot").FieldType.FullName == "SaveManager/SaveSlot",
                    "compiled-native-slot-field-" + record.Name);
            foreach (string capture in new[] { "CaptureCheckpointPlayer", "CaptureClientJournal" })
                Check(FieldAccess(Method(plugin, capture), "SaveManager", "CurrentSaveSlot", OpCodes.Ldsfld),
                    "compiled-capture-reads-own-slot-" + capture);
            foreach (string methodName in new[] { "EncodeCheckpointPlayer", "EncodeClientJournal" })
                Check(Method(plugin, methodName).Body.Instructions.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return instruction.OpCode == OpCodes.Ldfld && field != null && field.Name == "nativeSaveSlot";
                }), "compiled-encoder-writes-native-slot-" + methodName);
            foreach (string methodName in new[] { "DecodeCheckpointPlayer", "DecodeClientJournal" })
                Check(Method(plugin, methodName).Body.Instructions.Any(instruction => {
                    FieldReference field = instruction.Operand as FieldReference;
                    return instruction.OpCode == OpCodes.Stfld && field != null && field.Name == "nativeSaveSlot";
                }), "compiled-decoder-retains-native-slot-" + methodName);
            Check(Calls(Method(plugin, "RecoverySaveSlotLoadedPostfix"), plugin.FullName, "RefreshRecoverySaveSlot")
                && Method(plugin, "InstallHostCheckpointHooks").Body.Instructions.Any(instruction =>
                    instruction.OpCode == OpCodes.Ldstr && (string)instruction.Operand == "RecoverySaveSlotLoadedPostfix"),
                "compiled-installation-reaches-loaded-slot-refresh");
            foreach (string admission in new[] { "BeginHostContinuation", "HandleHostRestoreChunk" })
                Check(FieldAccess(Method(plugin, admission), "SaveManager", "CurrentSaveSlot", OpCodes.Ldsfld),
                    "compiled-admission-compares-local-native-slot-" + admission);
            Check(Calls(Method(plugin, "EndHostCheckpoint"), plugin.FullName, "RecoverySlotPath"),
                "compiled-end-checkpoint-resolves-record-slot-path");
            foreach (string fieldName in new[] { "HostCheckpointFormat", "ClientJournalFormat", "RecoveryFormat", "NpcHostJournalFormat" })
            {
                int expected = fieldName == "HostCheckpointFormat" ? 14 : fieldName == "ClientJournalFormat" ? 14
                    : fieldName == "RecoveryFormat" ? 10 : 2;
                Check(Convert.ToInt32(plugin.Fields.Single(field => field.Name == fieldName).Constant) == expected,
                    "compiled-kind-format-" + fieldName);
            }
            TypeDefinition protocol = product.MainModule.GetType("EtgMultiplayer.WireProtocol");
            Check(Convert.ToInt32(protocol.Fields.Single(field => field.Name == "Revision").Constant) == 255
                && Convert.ToInt32(protocol.Fields.Single(field => field.Name == "CompatibilityRevision").Constant) == int.Parse(args[2]),
                "compiled-revision-matches-selected-candidate");
            Check((string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0." + args[2] + ".0",
                "compiled-plugin-version-matches-selected-candidate");
        }
        Console.WriteLine("SAVE-SLOT-IL checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
