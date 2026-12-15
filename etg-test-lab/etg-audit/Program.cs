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
        string mod = null, native = null, output = null, selection = "all", baseline = null, save = null;
        bool reportAllowed = false;
        try
        {
            if (args.Length < 5 || args[0] != "scan") throw new ArgumentException("scan --mod DLL --native managedDir [--rules all|harmony,quarantine,deregister,loopaudio,animator,boxing] [--out audit.json] [--baseline FILE] [--save-baseline FILE]");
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
                    case "--baseline": baseline = Path.GetFullPath(args[i + 1]); break;
                    case "--save-baseline": save = Path.GetFullPath(args[i + 1]); break;
                    default: throw new ArgumentException("Unknown option " + args[i]);
                }
            }
            if (mod == null || native == null) throw new ArgumentException("Both --mod and --native are required");
            string nativeDll = Path.Combine(native, "Assembly-CSharp.dll");
            CheckDestination(output, mod, nativeDll, baseline, save);
            reportAllowed = output != null;
            CheckDestination(save, mod, nativeDll, baseline);
            var names = new[] { "harmony", "quarantine", "deregister", "loopaudio", "animator", "boxing" };
            var selected = new HashSet<string>(selection == "all" ? names : selection.Split(','), StringComparer.Ordinal);
            foreach (string name in selected) if (Array.IndexOf(names, name) < 0) throw new ArgumentException("Unknown rule " + name);
            result.Rules = string.Join(",", Array.FindAll(names, selected.Contains));
            if (!File.Exists(mod) || !File.Exists(nativeDll))
                throw new FileNotFoundException("Missing mod or original Assembly-CSharp.dll");
            using (var stream = File.OpenRead(mod))
            using (var resolver = new NoAssemblyProbe())
            {
                result.HashMod(stream);
                using (var original = AssemblyDefinition.ReadAssembly(nativeDll, new ReaderParameters { ReadSymbols = false, AssemblyResolver = resolver }))
                using (var product = AssemblyDefinition.ReadAssembly(stream, new ReaderParameters { ReadSymbols = false, AssemblyResolver = resolver }))
                {
                    var ctx = new AuditContext(result, original.MainModule, product.MainModule);
                    var entry = ctx.Native("AIActor", "OnPlayerEntered");
                    if (entry == null || !entry.HasBody || entry.Body.Instructions.Count <= 2)
                        throw new InvalidDataException("Missing/stripped native room-entry body; use original reference copy");
                    var harmony = new HarmonyIndex(ctx);
                    if (selected.Contains("harmony")) harmony.Report();
                    if (selected.Contains("quarantine")) QuarantineEntryRule.Run(ctx, harmony);
                    if (selected.Contains("deregister")) NonIdempotentApiRule.Run(ctx);
                    if (selected.Contains("loopaudio")) LoopAudioPairRule.Run(ctx);
                    if (selected.Contains("animator")) AnimatorHealthRule.Run(ctx);
                    if (selected.Contains("boxing")) HotPathBoxingRule.Run(ctx);
                }
            }
            if (baseline != null) result.Compare(baseline);
        }
        catch (Exception e) { result.Fatal("inputs", e.GetType().Name + ": " + e.Message); }
        string json = result.Json(mod, native, clock.ElapsedMilliseconds);
        try
        {
            // A failed save must be reflected in both the report and stdout.
            if (save != null && result.ExitCode != 3) WriteNew(save, json);
        }
        catch (Exception e)
        {
            result.Fatal("save-baseline", e.Message);
            json = result.Json(mod, native, clock.ElapsedMilliseconds);
        }
        try
        {
            if (reportAllowed) WriteNew(output, json);
        }
        catch (Exception e)
        {
            result.Fatal("output", e.Message);
            json = result.Json(mod, native, clock.ElapsedMilliseconds);
        }
        Console.WriteLine(json);
        return result.ExitCode;
    }

    private static void CheckDestination(string path, params string[] reserved)
    {
        if (path == null) return;
        foreach (string other in reserved)
            if (string.Equals(path, other, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Conflicting audit file paths");
        if (File.Exists(path) || Directory.Exists(path) || !Directory.Exists(Path.GetDirectoryName(path)))
            throw new IOException("Expected a new file in an existing directory: " + path);
    }

    private static void WriteNew(string path, string json)
    {
        string temp = Path.Combine(Path.GetDirectoryName(path), ".audit-" + Guid.NewGuid().ToString("N") + ".tmp");
        var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream)
            using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false)))
                writer.Write(json);
            File.Move(temp, path); // Same directory; never replace an existing file.
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }
}
