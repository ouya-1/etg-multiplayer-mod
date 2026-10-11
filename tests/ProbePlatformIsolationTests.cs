using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

public static class ProbePlatformIsolationTests
{
    private static int checks;
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
        checks++;
        Console.WriteLine("PASS " + message);
    }

    private static IEnumerable<TypeDefinition> AllTypes(IEnumerable<TypeDefinition> types)
    {
        foreach (TypeDefinition type in types)
        {
            yield return type;
            foreach (TypeDefinition nested in AllTypes(type.NestedTypes)) yield return nested;
        }
    }

    private static string Body(MethodDefinition method)
    {
        if (!method.HasBody) return "<no body>";
        return String.Join("\n", method.Body.Instructions.Select(i => i.ToString()).ToArray());
    }

    public static int Main(string[] args)
    {
        try
        {
            string managed = args[0], runtime = args[1], mode = args[2];
            string firstpass = Path.Combine(managed, "Assembly-CSharp-firstpass.dll");
            string target = Path.Combine(runtime, "Assembly-CSharp-firstpass.dll");
            if (mode == "unpatched")
            {
                try { ProbePlatformIsolation.Install(Assembly.LoadFrom(firstpass)); }
                catch (InvalidOperationException ex)
                {
                    Check(ex.Message == "Missing preloaded platform guard", "unpatched rejected before API invocation");
                    return 0;
                }
                throw new InvalidOperationException("Unpatched platform accepted");
            }
            using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(firstpass))
            {
                Dictionary<MethodDefinition, string> original = AllTypes(assembly.MainModule.Types)
                    .SelectMany(t => t.Methods).ToDictionary(m => m, Body);
                MethodDefinition[] wrappers = original.Keys.Where(m => m.IsPublic && m.IsStatic
                    && ProbePlatformPolicy.Blocks(m.DeclaringType.FullName, m.Name)).ToArray();
                HashSet<string> nativeWrites = new HashSet<string>(wrappers.SelectMany(m => m.Body.Instructions)
                    .Select(i => i.Operand as MethodReference).Where(m => m != null && m.DeclaringType.FullName == "Steamworks.NativeMethods")
                    .Select(m => m.FullName));
                Check(nativeWrites.Count == 39, "all blocked wrappers have known native write targets");
                Check(original.Keys.Where(m => m.HasBody && !wrappers.Contains(m)).All(m =>
                    !m.Body.Instructions.Any(i => i.Operand is MethodReference && nativeWrites.Contains(((MethodReference)i.Operand).FullName))),
                    "firstpass has no direct native write bypass");
                foreach (string path in new[] { Path.Combine(managed, "Assembly-CSharp.dll"), args[3] })
                {
                    using (AssemblyDefinition consumer = AssemblyDefinition.ReadAssembly(path))
                        Check(AllTypes(consumer.MainModule.Types).SelectMany(t => t.Methods).Where(m => m.HasBody).All(m =>
                            !m.Body.Instructions.Any(i => i.Operand is MethodReference && nativeWrites.Contains(((MethodReference)i.Operand).FullName))),
                            Path.GetFileName(path) + " has no direct native write bypass");
                }
                if (mode == "valid")
                {
                    bool rejected = false;
                    try { ProbePlatformIsolationPatcher.Patch(assembly); }
                    catch (InvalidOperationException ex) { rejected = ex.Message == "Unowned platform-isolation runtime"; }
                    Check(rejected && !File.Exists(Path.Combine(runtime, "platform-preloader.txt")), "unowned runtime rejected without receipt");
                    Check(original.All(p => Body(p.Key) == p.Value), "ownership rejection leaves assembly unchanged");
                    File.WriteAllText(Path.Combine(runtime, "generation-probe-owned.txt"), Directory.GetParent(runtime).FullName);
                    ProbePlatformIsolationPatcher.Patch(assembly);
                    Check(File.Exists(Path.Combine(runtime, "platform-preloader.txt")), "owned preloader receipt produced");
                }
                else ProbePlatformIsolationPatcher.Apply(assembly);
                MethodDefinition[] blocked = original.Keys.Where(m => m.IsPublic && m.IsStatic
                    && ProbePlatformPolicy.Blocks(m.DeclaringType.FullName, m.Name)).ToArray();
                Check(blocked.Count(m => m.DeclaringType.FullName == ProbePlatformPolicy.Types[0]) == 11, "all eleven stats mutations covered");
                Check(blocked.Count(m => m.DeclaringType.FullName == ProbePlatformPolicy.Types[1]) >= 20, "cloud mutation coverage");
                Check(original.Where(p => !blocked.Contains(p.Key)).All(p => Body(p.Key) == p.Value),
                    "all other method bodies preserved including reads authentication and transport");
                Check(blocked.All(m => m.Body.Instructions.Count(i => i.OpCode == OpCodes.Call) == 1
                    && !m.Body.ExceptionHandlers.Any()), "blocked methods have only the counter call and no handlers");
                MethodDefinition setStat = blocked.First(m => m.Name == "SetStat");
                if (mode == "success-mutant")
                    setStat.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldc_I4_0).OpCode = OpCodes.Ldc_I4_1;
                else if (mode == "native-call-mutant")
                {
                    MethodDefinition originalSetStat;
                    using (AssemblyDefinition clean = AssemblyDefinition.ReadAssembly(firstpass))
                    {
                        originalSetStat = clean.MainModule.Types.Single(t => t.FullName == ProbePlatformPolicy.Types[0])
                            .Methods.First(m => m.Name == "SetStat");
                        MethodReference native = originalSetStat.Body.Instructions
                            .Where(i => i.Operand is MethodReference).Select(i => (MethodReference)i.Operand)
                            .First(m => m.DeclaringType.Name == "NativeMethods");
                        setStat.Body.Instructions.Single(i => i.OpCode == OpCodes.Call).Operand = assembly.MainModule.ImportReference(native);
                    }
                }
                assembly.Write(target);
                if (mode == "valid")
                {
                    bool rejected = false;
                    try { ProbePlatformIsolationPatcher.Apply(assembly); }
                    catch (InvalidOperationException ex) { rejected = ex.Message == "Platform assembly already patched"; }
                    Check(rejected, "repeat patch rejected");
                }
            }
            try { ProbePlatformIsolation.Install(Assembly.LoadFrom(target)); }
            catch (InvalidOperationException ex)
            {
                if (mode == "success-mutant" || mode == "native-call-mutant")
                {
                    Check(ex.Message == (mode == "success-mutant" ? "Platform API did not fail closed" : "Invalid platform block counter"),
                        mode + " rejected before API invocation");
                    return 0;
                }
                throw;
            }
            Check(mode == "valid", "only valid runtime passes guard");
            ProbePlatformIsolation.Record(runtime);
            string[] counts = File.ReadAllLines(Path.Combine(runtime, "platform-isolation.tsv"));
            int selfChecks = Int32.Parse(counts[1].Split('\t')[1]);
            Check(selfChecks >= 31 && counts.Skip(2).Sum(s => Int64.Parse(s.Split('\t')[1])) == selfChecks,
                "every guarded API invoked exactly once without native Steam initialization");
            using (AssemblyDefinition saves = AssemblyDefinition.ReadAssembly(Path.Combine(managed, "Assembly-CSharp.dll")))
            {
                ProbeSaveIsolationPatcher.Patch(saves);
                MethodDefinition initializer = saves.MainModule.Types.Single(t => t.Name == "SaveManager")
                    .Methods.Single(m => m.Name == ".cctor");
                foreach (string field in new[] { "SavePath", "OldSavePath" })
                {
                    Instruction assignment = initializer.Body.Instructions.Single(i => i.OpCode == OpCodes.Stsfld
                        && ((FieldReference)i.Operand).Name == field);
                    string expected = Path.Combine(runtime, field == "SavePath" ? "save" : "save-legacy");
                    Check(assignment.Previous.OpCode == OpCodes.Ldstr && (string)assignment.Previous.Operand == expected
                        && assignment.Previous.Previous.OpCode == OpCodes.Pop, "early initializer redirects " + field);
                }
                Check(File.ReadAllText(Path.Combine(runtime, "save-patch.txt")) == Path.Combine(runtime, "save"), "save preloader receipt matches");
                Check(File.ReadAllText(Path.Combine(runtime, "save-preloader.txt")) == Path.Combine(runtime, "save"),
                    "early receipt distinct from runtime fallback");
            }
            Console.WriteLine("PASS " + checks + " checks");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
