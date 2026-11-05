using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class RecoveryCharacterCostNativeIlTests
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
    private static bool Field(Instruction instruction, string type, string name, OpCode operation)
    {
        FieldReference target = instruction.Operand as FieldReference;
        return instruction.OpCode == operation && target != null && target.DeclaringType.FullName == type && target.Name == name;
    }
    public static int Main(string[] args)
    {
        using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(args[0]))
        using (AssemblyDefinition product = AssemblyDefinition.ReadAssembly(args[1]))
        {
            TypeDefinition foyer = native.MainModule.GetType("Foyer");
            MethodDefinition select = Method(foyer, "OnSelectedCharacter");
            Check(select.ReturnType.FullName == "System.Collections.IEnumerator"
                && select.Parameters.Select(parameter => parameter.ParameterType.FullName)
                    .SequenceEqual(new[] { "System.Single", "FoyerCharacterSelectFlag" }), "native-selection-coroutine-signature");
            TypeDefinition iterator = foyer.NestedTypes.Single(type => type.Name.StartsWith("<OnSelectedCharacter>"));
            Instruction[] move = Method(iterator, "MoveNext").Body.Instructions.ToArray();
            int begin = Array.FindIndex(move, instruction => Calls(instruction, "GameStatsManager", "BeginNewSession"));
            int changed = Array.FindIndex(move, instruction => Calls(instruction, "Foyer", "PlayerCharacterChanged"));
            int delayedYield = Array.FindIndex(move, instruction => {
                FieldReference target = instruction.Operand as FieldReference;
                return instruction.OpCode == OpCodes.Stfld && target != null && target.Name.Contains("current");
            });
            int completeYield = Array.FindIndex(move, changed + 1, instruction => {
                FieldReference target = instruction.Operand as FieldReference;
                return instruction.OpCode == OpCodes.Stfld && target != null && target.Name.Contains("current");
            });
            Check(delayedYield >= 0 && begin > delayedYield && changed > begin && completeYield > changed,
                "native-fee-callback-after-delay-loop-before-body-yield");
            Check(!move.Any(instruction => {
                FieldReference target = instruction.Operand as FieldReference;
                return target != null && target.DeclaringType.FullName == "FoyerCharacterSelectFlag"
                    && (target.Name == "IsEevee" || target.Name == "IsGunslinger");
            }), "native-selection-body-does-not-read-fee-markers");
            TypeDefinition flag = native.MainModule.GetType("FoyerCharacterSelectFlag");
            Instruction[] callback = Method(flag, "OnSelectedCharacterCallback").Body.Instructions.ToArray();
            Check(callback.Any(instruction => Field(instruction, flag.FullName, "IsEevee", OpCodes.Ldfld))
                && callback.Any(instruction => Field(instruction, flag.FullName, "IsGunslinger", OpCodes.Ldfld))
                && callback.Count(instruction => Calls(instruction, "GameStatsManager", "RegisterStatChange")) == 2,
                "native-fee-callback-reads-two-fee-markers");
            Check(callback.Where(instruction => instruction.OpCode == OpCodes.Ldc_R4)
                .Select(instruction => (float)instruction.Operand).SequenceEqual(new[] { -5f, -7f }),
                "native-normal-fees-are-five-and-seven");
            TypeDefinition plugin = product.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
            MethodDefinition scope = Method(plugin, "StartRecoveryCharacterSelection");
            Instruction[] body = scope.Body.Instructions.ToArray();
            int start = Array.FindIndex(body, instruction => {
                MethodReference target = instruction.Operand as MethodReference;
                return target != null && target.Name == "StartCoroutine";
            });
            foreach (string marker in new[] { "IsEevee", "IsGunslinger" })
            {
                int[] stores = body.Select((instruction, index) => new { instruction, index })
                    .Where(item => Field(item.instruction, flag.FullName, marker, OpCodes.Stfld))
                    .Select(item => item.index).ToArray();
                Check(stores.Length == 2 && stores[0] < start && stores[1] > start,
                    "compiled-fee-marker-cleared-and-restored-" + marker);
            }
            Check(body.Any(instruction => Calls(instruction, "Foyer", "OnSelectedCharacter"))
                && body.Any(instruction => instruction.OpCode == OpCodes.Ldc_R4 && (float)instruction.Operand == 0f),
                "compiled-scope-keeps-native-zero-delay-selection");
            foreach (string caller in new[] { "SelectRecoveredCharacter", "SelectCheckpointCharacter" })
                Check(Method(plugin, caller).Body.Instructions.Count(instruction =>
                    Calls(instruction, plugin.FullName, scope.Name)) == 1, "compiled-recovery-selector-uses-scope-" + caller);
            foreach (string admission in new[] { "RecoveredCharacterFlag", "SelectCheckpointCharacter" })
                Check(Method(plugin, admission).Body.Instructions.Any(instruction =>
                    Calls(instruction, flag.FullName, "PrerequisitesFulfilled"))
                    && !Method(plugin, admission).Body.Instructions.Any(instruction =>
                        Calls(instruction, flag.FullName, "CanBeSelected")), "compiled-restore-keeps-unlock-not-new-fee-gate-" + admission);
            Check(Convert.ToInt32(product.MainModule.GetType("EtgMultiplayer.WireProtocol").Fields
                .Single(field => field.Name == "Revision").Constant) == 151, "compiled-wire-revision-unchanged");
            Check((string)plugin.Fields.Single(field => field.Name == "PluginVersion").Constant == "0.151.0",
                "compiled-plugin-version-unchanged");
        }
        Console.WriteLine("RECOVERY-COST-IL checks=" + checks + " failures=" + failures + " nativeExecution=false");
        return failures == 0 ? 0 : 1;
    }
}
