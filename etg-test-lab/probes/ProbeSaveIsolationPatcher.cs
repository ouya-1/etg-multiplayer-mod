using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

public static class ProbeSaveIsolationPatcher
{
    public static IEnumerable<string> TargetDLLs { get { return new[] { "Assembly-CSharp.dll" }; } }

    public static void Patch(AssemblyDefinition assembly)
    {
        string patchers = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        string runtime = Path.GetFullPath(Path.Combine(patchers, "../.."));
        string marker = Path.Combine(runtime, "generation-probe-owned.txt");
        if (!File.Exists(marker) || !string.Equals(Path.GetFullPath(File.ReadAllText(marker).Trim()),
            Path.GetFullPath(Path.Combine(runtime, "..")), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unowned save-isolation runtime.");
        try
        {
            Apply(assembly, runtime);
            File.WriteAllText(Path.Combine(runtime, "save-patch.txt"), Path.Combine(runtime, "save"));
            File.WriteAllText(Path.Combine(runtime, "save-preloader.txt"), Path.Combine(runtime, "save"));
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(runtime, "save-preloader-failure.txt"), ex.ToString());
            Environment.Exit(86);
            throw;
        }
    }

    public static void Apply(AssemblyDefinition assembly, string runtime)
    {
        TypeDefinition type = assembly.MainModule.Types.Single(t => t.Name == "SaveManager");
        MethodDefinition initializer = type.Methods.Single(m => m.Name == ".cctor");
        ILProcessor il = initializer.Body.GetILProcessor();
        foreach (string fieldName in new[] { "SavePath", "OldSavePath" })
        {
            Instruction[] assignments = initializer.Body.Instructions.Where(i =>
                i.OpCode == OpCodes.Stsfld && ((FieldReference)i.Operand).Name == fieldName).ToArray();
            if (assignments.Length != 1) throw new InvalidOperationException("Unexpected SaveManager initializer: " + fieldName);
            // Replace the computed default before the first assignment, before
            // any native Awake or plugin dependency can read/write a save.
            il.InsertBefore(assignments[0], il.Create(OpCodes.Pop));
            il.InsertBefore(assignments[0], il.Create(OpCodes.Ldstr,
                Path.Combine(runtime, fieldName == "SavePath" ? "save" : "save-legacy")));
        }
    }
}
