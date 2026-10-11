using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

internal static class GoopStepNativeIlTests
{
    private static string[] directories;
    private static int checks, failures;
    private static Assembly Resolve(object sender, ResolveEventArgs args)
    {
        string name = new AssemblyName(args.Name).Name;
        if (name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)) return null;
        foreach (string directory in directories)
        {
            string path = Path.Combine(directory, name + ".dll");
            if (File.Exists(path)) return Assembly.LoadFrom(path);
        }
        return null;
    }
    private static void Check(string name, bool pass)
    {
        checks++; if (!pass) failures++;
        Console.WriteLine((pass ? "PASS " : "FAIL ") + name);
    }
    public static int Main(string[] args)
    {
        directories = new[] { Path.GetDirectoryName(args[0]), args[1], args[2] };
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        Assembly product = Assembly.LoadFrom(args[0]);
        Assembly native = Assembly.LoadFrom(Path.Combine(args[1], "Assembly-CSharp.dll"));
        Type manager = native.GetType("DeadlyDeadlyGoopManager", true);
        MethodInfo process = manager.GetMethod("ProcessGameActor");
        ILGenerator generator;
        List<CodeInstruction> original = PatchProcessor.GetOriginalInstructions(process, out generator);
        var opcodes = original.Select(i => i.opcode).ToArray();
        var operands = original.Select(i => i.operand).ToArray();
        var labels = original.Select(i => i.labels.ToArray()).ToArray();
        FieldInfo field = manager.GetNestedType("GoopPositionData", BindingFlags.NonPublic).GetField("remainingLifespan");
        int index = original.FindIndex(i => i.opcode == OpCodes.Stfld && Equals(i.operand, field));
        MethodInfo transpiler = product.GetType("EtgMultiplayer.EtgMultiplayerPlugin", true).GetMethod("GoopPlayerStepTranspiler");
        var output = ((IEnumerable<CodeInstruction>)transpiler.Invoke(null,
            new object[] { original, process, generator })).ToList();
        Check("native-full-dll-transpiler-executed", output.Count == original.Count + 6);
        Check("native-original-collection-unchanged", original.Select(i => i.opcode).SequenceEqual(opcodes)
            && original.Select(i => i.operand).SequenceEqual(operands)
            && original.Select((i, j) => i.labels.SequenceEqual(labels[j])).All(x => x));
        Check("native-one-exact-field-store-retained", output.Count(i => i.opcode == OpCodes.Stfld && Equals(i.operand, field)) == 1);
        MethodInfo gate = output[index].operand as MethodInfo;
        Check("native-write-gate-owned-by-full-dll", output[index].opcode == OpCodes.Call
            && gate != null && gate.DeclaringType.Assembly == product && gate.Name == "GoopPlayerStepAllowed");
        Check("native-blocked-stack-balanced", output[index + 1].opcode == OpCodes.Brtrue
            && output[index + 2].opcode == OpCodes.Pop && output[index + 3].opcode == OpCodes.Pop
            && output[index + 4].opcode == OpCodes.Br && output[index + 5].opcode == OpCodes.Stfld
            && output[index + 6].opcode == OpCodes.Nop);
        Check("native-branches-target-store-and-join", output[index + 5].labels.Contains((Label)output[index + 1].operand)
            && output[index + 6].labels.Contains((Label)output[index + 4].operand));
        Check("native-all-other-instructions-preserved", original.Where((i, j) => j != index)
            .Select(i => i.ToString()).SequenceEqual(output.Where((i, j) => j < index || j > index + 6).Select(i => i.ToString())));
        string[] effects = { "IncreasePoison", "HandleAmmoDrain", "InitialGoopEffect", "DoTimelessGoopEffect", "DoGoopEffect" };
        foreach (string effect in effects)
            Check("native-player-call-preserved-" + effect, original.Count(i => i.operand is MethodInfo
                && ((MethodInfo)i.operand).Name == effect) == output.Count(i => i.operand is MethodInfo
                && ((MethodInfo)i.operand).Name == effect) && output.Any(i => i.operand is MethodInfo && ((MethodInfo)i.operand).Name == effect));
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
            + " actualNativeIl=true nativeUnityExecution=false");
        return failures == 0 ? 0 : 1;
    }
}
