using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

public static class R8GoopNativeIl
{
    private static string[] directories;
    private static int checks, failures;

    private static void Check(bool condition, string label)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
    }

    private static int Run(string productPath, string gameRoot)
    {
        Assembly product = Assembly.LoadFrom(productPath);
        Assembly native = Assembly.LoadFrom(Path.Combine(gameRoot, "EtG_Data/Managed/Assembly-CSharp.dll"));
        Type manager = native.GetType("DeadlyDeadlyGoopManager", true);
        Type plugin = product.GetType("EtgMultiplayer.EtgMultiplayerPlugin", true);
        MethodInfo add = manager.GetMethod("AddGoopedPosition", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo dirty = manager.GetMethod("SetDirty", BindingFlags.Instance | BindingFlags.NonPublic);
        FieldInfo source = manager.GetNestedType("GoopPositionData", BindingFlags.NonPublic).GetField("lastSourceID");
        ILGenerator generator;
        List<CodeInstruction> original = PatchProcessor.GetOriginalInstructions(add, out generator);
        MethodInfo transpiler = plugin.GetMethod("GoopCausalAddTranspiler");
        List<CodeInstruction> output = ((IEnumerable<CodeInstruction>)transpiler.Invoke(null,
            new object[] { original })).ToList();
        int sourceStores = original.Count(instruction => instruction.opcode == OpCodes.Stfld && Equals(instruction.operand, source));
        int dirtyCalls = original.Count(instruction => instruction.Calls(dirty));
        Check(sourceStores == 2 && dirtyCalls == 2, "shipping native add has two source stores and two dirty calls");
        Check(output.Count == original.Count + (sourceStores + dirtyCalls) * 3,
            "full product transpiler inserts only successful-write observations");
        int cursor = 0;
        foreach (CodeInstruction instruction in original)
        {
            Check(ReferenceEquals(instruction, output[cursor++]), "shipping instruction and labels retained");
            if ((instruction.opcode == OpCodes.Stfld && Equals(instruction.operand, source)) || instruction.Calls(dirty))
            {
                MethodInfo observer = output[cursor + 2].operand as MethodInfo;
                Check(output[cursor].opcode == OpCodes.Ldarg_0 && output[cursor + 1].opcode == OpCodes.Ldarg_1
                    && output[cursor + 2].opcode == OpCodes.Call && observer != null
                    && observer.DeclaringType == plugin && observer.Name == "GoopCausalAddWritten",
                    "native write observer receives manager and actual cell without disturbing stack");
                cursor += 3;
            }
        }
        List<CodeInstruction> hooks = PatchProcessor.GetOriginalInstructions(plugin.GetMethod("InstallGoopCellHooks",
            BindingFlags.NonPublic | BindingFlags.Instance), out generator);
        foreach (string name in new[] { "GoopCausalAddPrefix", "GoopCausalAddTranspiler", "GoopCausalRemovePrefix",
            "GoopCausalRemovePostfix", "GoopCausalClearPostfix" })
            Check(hooks.Any(instruction => instruction.opcode == OpCodes.Ldstr && Equals(instruction.operand, name)),
                "actual product hook installation references " + name);
        foreach (string name in new[] { "ClearGoopState", "PublishGoopBaselineCut" })
        {
            List<CodeInstruction> body = PatchProcessor.GetOriginalInstructions(plugin.GetMethod(name,
                BindingFlags.NonPublic | BindingFlags.Instance), out generator);
            Check(body.Any(instruction => instruction.opcode == OpCodes.Ldfld
                && instruction.operand is FieldInfo && ((FieldInfo)instruction.operand).Name == "goopCellCreations"),
                "full product clears causal state at " + name);
        }
        Console.WriteLine("R8_GOOP_NATIVE_IL checks=" + checks + " failures=" + failures
            + " actualNativeIl=true nativeUnityExecution=false");
        return failures == 0 ? 0 : 1;
    }

    public static int Main(string[] arguments)
    {
        directories = new[] { Path.GetDirectoryName(arguments[0]), Path.Combine(arguments[1], "EtG_Data/Managed"),
            Path.Combine(arguments[1], "BepInEx/core") };
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            foreach (string directory in directories)
            {
                string path = Path.Combine(directory, new AssemblyName(request.Name).Name + ".dll");
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        return Run(arguments[0], arguments[1]);
    }
}
