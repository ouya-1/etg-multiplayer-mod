using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

public static class ProbePlatformIsolationPatcher
{
    public static IEnumerable<string> TargetDLLs { get { return new[] { "Assembly-CSharp-firstpass.dll" }; } }

    public static void Patch(AssemblyDefinition assembly)
    {
        string runtime = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "../.."));
        string marker = Path.Combine(runtime, "generation-probe-owned.txt");
        if (!File.Exists(marker) || !String.Equals(Path.GetFullPath(File.ReadAllText(marker).Trim()),
            Directory.GetParent(runtime).FullName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unowned platform-isolation runtime");
        try
        {
            string[] changed = Apply(assembly);
            File.WriteAllLines(Path.Combine(runtime, "platform-preloader.txt"), changed);
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(runtime, "platform-preloader-failure.txt"), ex.ToString());
            Environment.Exit(86);
            throw;
        }
    }

    public static string[] Apply(AssemblyDefinition assembly)
    {
        ModuleDefinition module = assembly.MainModule;
        List<string> changed = new List<string>();
        foreach (string name in ProbePlatformPolicy.Types)
        {
            TypeDefinition type = module.Types.Single(t => t.FullName == name);
            if (type.Fields.Any(f => f.Name == ProbePlatformPolicy.Counter))
                throw new InvalidOperationException("Platform assembly already patched");
            FieldDefinition counter = new FieldDefinition(ProbePlatformPolicy.Counter,
                Mono.Cecil.FieldAttributes.Public | Mono.Cecil.FieldAttributes.Static, module.TypeSystem.Int64);
            type.Fields.Add(counter);
            foreach (MethodDefinition method in type.Methods.Where(m => m.IsPublic && m.IsStatic && ProbePlatformPolicy.Blocks(name, m.Name)))
            {
                FieldDefinition invalid = null;
                if (method.ReturnType.FullName != "System.Boolean" && method.ReturnType.FullName != "System.Void")
                {
                    TypeDefinition result = module.Types.Single(t => t.FullName == method.ReturnType.FullName);
                    invalid = result.Fields.Single(f => f.Name == "Invalid" && f.IsStatic && f.FieldType.FullName == result.FullName);
                }
                method.Body = new Mono.Cecil.Cil.MethodBody(method);
                ILProcessor il = method.Body.GetILProcessor();
                TypeReference interlocked = new TypeReference("System.Threading", "Interlocked", module, module.TypeSystem.CoreLibrary);
                MethodReference increment = new MethodReference("Increment", module.TypeSystem.Int64, interlocked);
                increment.Parameters.Add(new ParameterDefinition(new ByReferenceType(module.TypeSystem.Int64)));
                il.Emit(OpCodes.Ldsflda, counter);
                il.Emit(OpCodes.Call, increment);
                il.Emit(OpCodes.Pop);
                if (method.ReturnType.FullName == "System.Boolean") il.Emit(OpCodes.Ldc_I4_0);
                else if (invalid != null) il.Emit(OpCodes.Ldsfld, invalid);
                il.Emit(OpCodes.Ret);
                changed.Add(method.FullName);
            }
        }
        if (changed.Count != 39) throw new InvalidOperationException("Unexpected platform write API coverage");
        return changed.ToArray();
    }
}
