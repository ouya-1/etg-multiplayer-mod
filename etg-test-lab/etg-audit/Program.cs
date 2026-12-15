using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Mono.Cecil;

internal static class Program
{
    // No Cecil probing of the game installation, GAC or process directories.
    private sealed class NoAssemblyProbe : IAssemblyResolver
    {
        public AssemblyDefinition Resolve(AssemblyNameReference name) { throw new AssemblyResolutionException(name); }
        public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters) { throw new AssemblyResolutionException(name); }
        public void Dispose() { }
    }

    internal static int Main(string[] args)
    {
        var result = new Audit();
        var clock = Stopwatch.StartNew();
        string mod = null, native = null, output = null, selection = "all";
        try
        {
            if (args.Length < 5 || args[0] != "scan") throw new ArgumentException("scan --mod DLL --native managedDir [--rules all|harmony,quarantine,deregister,loopaudio,animator,boxing] [--out audit.json]");
            var options = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 1; i < args.Length; i += 2)
            {
                if (i + 1 == args.Length || !options.Add(args[i])) throw new ArgumentException("Missing or duplicate argument");
                switch (args[i])
                {
                    case "--mod": mod = Path.GetFullPath(args[i + 1]); break;
                    case "--native": native = Path.GetFullPath(args[i + 1]); break;
                    case "--rules": selection = args[i + 1]; break;
                    case "--out": output = Path.GetFullPath(args[i + 1]); break;
                    default: throw new ArgumentException("Unknown option " + args[i]);
                }
            }
            if (mod == null || native == null) throw new ArgumentException("Both --mod and --native are required");
            var names = new[] { "harmony", "quarantine", "deregister", "loopaudio", "animator", "boxing" };
            var selected = new HashSet<string>(selection == "all" ? names : selection.Split(','), StringComparer.Ordinal);
            foreach (string name in selected) if (Array.IndexOf(names, name) < 0) throw new ArgumentException("Unknown rule " + name);
            string nativeDll = Path.Combine(native, "Assembly-CSharp.dll");
            if (!File.Exists(mod) || !File.Exists(nativeDll))
                result.Add("inputs", "UNKNOWN", null, null, "Missing mod or original Assembly-CSharp.dll");
            else
            using (var resolver = new NoAssemblyProbe())
            using (var original = AssemblyDefinition.ReadAssembly(nativeDll, new ReaderParameters { ReadSymbols = false, AssemblyResolver = resolver }))
            using (var product = AssemblyDefinition.ReadAssembly(mod, new ReaderParameters { ReadSymbols = false, AssemblyResolver = resolver }))
            {
                var ctx = new AuditContext(result, original.MainModule, product.MainModule);
                var entry = ctx.Native("AIActor", "OnPlayerEntered");
                if (entry == null || !entry.HasBody || entry.Body.Instructions.Count <= 2)
                    result.Add("inputs", "UNKNOWN", entry, null, "Missing/stripped native room-entry body; use original reference copy");
                else
                {
                    var harmony = new HarmonyIndex(ctx);
                    if (selected.Contains("harmony")) harmony.Report();
                    if (selected.Contains("quarantine")) QuarantineEntryRule.Run(ctx, harmony);
                    if (selected.Contains("deregister")) NonIdempotentApiRule.Run(ctx);
                    if (selected.Contains("loopaudio")) LoopAudioPairRule.Run(ctx);
                    if (selected.Contains("animator")) AnimatorHealthRule.Run(ctx);
                    if (selected.Contains("boxing")) HotPathBoxingRule.Run(ctx);
                }
            }
        }
        catch (Exception e) { result.Add("inputs", "UNKNOWN", null, null, e.GetType().Name + ": " + e.Message); }
        string json = result.Json(mod, native, clock.ElapsedMilliseconds);
        if (output != null)
        {
            try { File.WriteAllText(output, json, new System.Text.UTF8Encoding(false)); }
            catch (Exception e)
            {
                result.Add("output", "UNKNOWN", null, null, e.Message);
                json = result.Json(mod, native, clock.ElapsedMilliseconds);
            }
        }
        Console.WriteLine(json);
        return result.ExitCode;
    }
}
