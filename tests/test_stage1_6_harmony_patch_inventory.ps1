#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path -Parent $PSScriptRoot) 'src'
# PS 7 Add-Type compiles the checker in memory. Only the bundled Roslyn and
# framework reference assemblies are needed (CS1701: Roslyn targets an older
# System.Runtime on PS 7.6). No output assembly or generated source file.
$references = @(
    [Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location
    Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' -File | ForEach-Object FullName
)
$code = @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// One row per syntax site. Do not expand loops, helper arguments or possible
// reflection targets. No game assembly loading, mod compilation or Harmony execution.
public static class Stage16PatchInventory
{
    const string Mod = "EtgMultiplayerMod.cs";
    const string Mastery = "EtgMultiplayerMasteryHiddenFloor.cs";
    const string Install = "InstallMasteryAndHiddenFloorHooks";
    const string Finder = "PatchSleepingEnvFinder";
    static readonly string[] Parameters = { "original", "prefix", "postfix", "transpiler", "finalizer", "ilmanipulator" };

    sealed class Site
    {
        public string File, Receiver, Method;
        public int[] Slots;
        public bool InLoop, InLambda, Conditional;
    }

    static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    static CompilationUnitSyntax Parse(string file, string text)
    {
        var options = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.CSharp5);
        var tree = CSharpSyntaxTree.ParseText(text, options, file);
        var error = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        if (error != null) throw new InvalidDataException(error.ToString());
        return tree.GetCompilationUnitRoot();
    }

    // Keep other known receiver spellings separate from the literal harmony
    // baseline. A new .Patch receiver needs classification, not silent inclusion.
    static string Receiver(MemberAccessExpressionSyntax access)
    {
        var id = access.Expression as IdentifierNameSyntax;
        if (id != null)
        {
            string name = id.Identifier.ValueText;
            if (name == "harmony" || name == "h" || name == "oldKingHarmony" || name == "perfP2Harmony") return name;
        }
        var creation = access.Expression as ObjectCreationExpressionSyntax;
        if (creation != null && creation.Type.GetLastToken().ValueText == "Harmony") return "new Harmony";
        throw new InvalidDataException("Unclassified .Patch receiver at " + access.GetLocation().GetLineSpan());
    }

    static bool PluginMethod(MethodDeclarationSyntax method)
    {
        var owner = method == null ? null : method.Parent as ClassDeclarationSyntax;
        var ns = owner == null ? null : owner.Parent as NamespaceDeclarationSyntax;
        return ns != null && ns.Name.ToString() == "EtgMultiplayer" && owner.Identifier.ValueText == "EtgMultiplayerPlugin";
    }

    static IEnumerable<Site> Scan(string file, CompilationUnitSyntax root)
    {
        foreach (var node in root.DescendantNodes())
        {
            var attr = node as AttributeSyntax;
            if (attr != null)
            {
                string name = attr.Name.GetLastToken().ValueText;
                if (name == "HarmonyPatch" || name == "HarmonyPatchAttribute")
                    yield return new Site { File = file, Receiver = "[HarmonyPatch]" };
            }
            var call = node as InvocationExpressionSyntax;
            var access = call == null ? null : call.Expression as MemberAccessExpressionSyntax;
            if (access == null || access.Name.Identifier.ValueText != "Patch") continue;
            var method = call.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
            var args = call.ArgumentList.Arguments;
            var slots = new List<int>();
            for (int i = 0; i < args.Count; i++)
            {
                var a = args[i];
                int index = a.NameColon == null ? i : Array.IndexOf(Parameters, a.NameColon.Name.Identifier.ValueText);
                Require(index >= 0 && index < Parameters.Length, "Unknown patch argument: " + file + " " + a);
                // Conditional expressions are potential slots. A literal null is not a handler.
                if (index != 0 && !a.Expression.IsKind(SyntaxKind.NullLiteralExpression)) slots.Add(index);
            }
            yield return new Site {
                File = file, Receiver = Receiver(access), Slots = slots.ToArray(),
                Method = PluginMethod(method) ? method.Identifier.ValueText : null,
                InLoop = call.Ancestors().Any(n => n is ForStatementSyntax || n is ForEachStatementSyntax ||
                    n is WhileStatementSyntax || n is DoStatementSyntax),
                InLambda = call.Ancestors().Any(n => n is AnonymousFunctionExpressionSyntax),
                Conditional = args.Skip(1).Any(a => a.Expression is ConditionalExpressionSyntax)
            };
        }
    }

    // Column order: explicit harmony.Patch, all .Patch, [HarmonyPatch], then
    // non-null argument slots in Harmony's positional order (also named args).
    static int[] Counts(IEnumerable<Site> sites)
    {
        var columns = new int[8];
        foreach (var s in sites)
        {
            if (s.Receiver == "[HarmonyPatch]") { columns[2]++; continue; }
            if (s.Receiver == "harmony") columns[0]++;
            columns[1]++;
            foreach (int slot in s.Slots) columns[2 + slot]++;
        }
        return columns;
    }

    static void Check(string label, IEnumerable<Site> sites, params int[] expected)
    {
        var actual = Counts(sites);
        Require(actual.SequenceEqual(expected), label + " expected " + string.Join(" ", expected) + "; got " + string.Join(" ", actual));
    }

    static MethodDeclarationSyntax Entry(CompilationUnitSyntax root, string name)
    {
        var matches = root.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(m => PluginMethod(m) && m.Identifier.ValueText == name && m.Body != null).ToArray();
        Require(matches.Length == 1, "Expected one plugin entry: " + name);
        return matches[0];
    }

    static void Entrypoints(CompilationUnitSyntax mod, CompilationUnitSyntax mastery, List<Site> sites)
    {
        var awake = Entry(mod, "Awake");
        var calls = awake.Body.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(c => c.Expression is IdentifierNameSyntax).ToArray();
        var hooks = new[] { "InstallCombatHooks", "InstallProjectileHooks", "InstallPlayerShotHooks",
            "InstallPlayerMeshHooks", "InstallGoopHooks", "InstallLifecycleHooks", "RegisterDifficultyScalingPatches",
            "RegisterDifficultyRewardsPatches", "RegisterDifficultyElitePatches", "RegisterDifficultyBossPatches",
            "RegisterDifficultyModesPatches", "InstallSharedKeysHooks", "InstallBlankBossCapHooks", Install,
            "InstallShadowPlayerHooks", "InstallSuperhotHooks" };
        foreach (string hook in hooks)
        {
            Require(calls.Count(c => c.Expression.ToString() == hook && c.ArgumentList.Arguments.Count == 1 &&
                c.ArgumentList.Arguments[0].Expression.ToString() == "h") == 1, "Missing or duplicate Awake wiring: " + hook);
            Require(sites.Any(s => s.Method == hook), "Missing plugin patch body: " + hook);
        }
        var wrapper = Entry(mod, "TryInstallStartupHook");
        Require(wrapper.Body.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(c => c.Expression.ToString() == "install"),
            "TryInstallStartupHook does not call install");
        int wrapped = calls.Count(c => c.Expression.ToString() == "TryInstallStartupHook" && c.ArgumentList.Arguments.Count == 2 &&
            c.ArgumentList.Arguments[1].Expression is AnonymousFunctionExpressionSyntax);
        Require(wrapped == 74 && sites.Count(s => s.File == Mod && s.Method == "Awake" && s.InLambda) == 43,
            "Awake startup wrappers or patch lambdas changed");

        // Distinguish 279 direct installer sites from one shared helper site.
        var file = sites.Where(s => s.File == Mastery);
        var installer = Entry(mastery, Install);
        var finderCalls = installer.Body.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Count(c => c.Expression.ToString() == Finder && c.ArgumentList.Arguments.Count == 4 &&
                c.ArgumentList.Arguments[0].Expression.ToString() == "harmony");
        Require(finderCalls == 10, "Expected 10 finder call sites, saw " + finderCalls);
        Check(Install, file.Where(s => s.Method == Install), 279, 279, 0, 210, 93, 1, 37, 0);
        Check(Finder, file.Where(s => s.Method == Finder), 1, 1, 0, 0, 1, 0, 0, 0);
        Check(Mastery, file, 280, 280, 0, 210, 94, 1, 37, 0);

        var dynamicEntries = new Dictionary<string,int> {
            { "EnsureCloneHooks", 3 }, { "ApplyPerfP2Patches", 2 }, { "InstallOldKingPatch", 1 },
            { "PatchEnemyScriptAudio", 1 }, { "PatchProjectileReflectionReflectTailCallSite", 1 }
        };
        foreach (var entry in dynamicEntries)
            Require(sites.Count(s => s.Method == entry.Key) == entry.Value, "Dynamic patch entry changed: " + entry.Key);
        Console.WriteLine("Awake: startup wrappers={0} patch lambdas=43 checked installers={1}; dynamic entries={2}",
            wrapped, hooks.Length, dynamicEntries.Count);
        Console.WriteLine("Dynamic sites: " + string.Join(", ", dynamicEntries.OrderBy(e => e.Key, StringComparer.Ordinal)
            .Select(e => e.Key + "=" + e.Value)));
        Console.WriteLine("{0}: {1} harmony.Patch=279 + {2}=1 ({3} helper calls) -> file=280",
            Mastery, Install, Finder, finderCalls);
    }

    public static void Run(string src)
    {
        // There are currently no [HarmonyPatch] declarations. Exercise that path
        // and ensure comments, literal decoys and null positional args do not count.
        const string fixture = @"[HarmonyPatch, HarmonyPriority(1)] class C {
            [HarmonyLib.HarmonyPatchAttribute] void M() {
                string fake = ""harmony.Patch(x) [HarmonyPatch]""; // harmony.Patch(x)
                harmony.Patch(x, null, null, t);
                h.Patch(x, finalizer: f, prefix: active ? p : null);
            }}";
        Check("AST fixture", Scan("fixture", Parse("fixture", fixture)), 1, 2, 2, 1, 0, 1, 1, 0);

        var paths = Directory.GetFiles(src, "*.cs", SearchOption.TopDirectoryOnly);
        Array.Sort(paths, StringComparer.Ordinal);
        var sites = new List<Site>();
        CompilationUnitSyntax mod = null, mastery = null;
        foreach (string path in paths)
        {
            string file = Path.GetFileName(path);
            var root = Parse(file, File.ReadAllText(path));
            sites.AddRange(Scan(file, root));
            if (file == Mod) mod = root;
            if (file == Mastery) mastery = root;
        }
        Require(mod != null && mastery != null, "Missing Mod or MasteryHiddenFloor source");
        var direct = sites.Where(s => s.Receiver == "harmony");
        Check("harmony.Patch", direct, 1465, 1465, 0, 877, 570, 195, 157, 1);
        Check("all receivers", sites, 1465, 1534, 0, 897, 590, 228, 158, 1);
        Entrypoints(mod, mastery, sites);
        var files = sites.GroupBy(s => s.File).OrderBy(g => g.Key, StringComparer.Ordinal).ToArray();
        Require(files.Length == 240, "Changed file distribution: " + files.Length);
        Console.WriteLine("Static syntax only: src/*.cs={0} with sites={1} omitted zero={2}; no runtime expansion",
            paths.Length, files.Length, paths.Length - files.Length);
        Console.WriteLine("harmony.Patch files={0}; [HarmonyPatch]={1}", direct.Select(s => s.File).Distinct().Count(),
            sites.Count(s => s.Receiver == "[HarmonyPatch]"));
        Console.WriteLine("Receivers: " + string.Join(", ", sites.GroupBy(s => s.Receiver).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key + "=" + g.Count())));
        Console.WriteLine("Overlapping site contexts: loops={0} lambdas={1} conditional handlers={2}",
            sites.Count(s => s.InLoop), sites.Count(s => s.InLambda), sites.Count(s => s.Conditional));
        Console.WriteLine("harmony.Patch all.Patch [HarmonyPatch] prefix postfix transpiler finalizer ilmanipulator | file");
        Console.WriteLine("{0} | harmony receiver", string.Join(" ", Counts(direct)));
        Console.WriteLine("{0} | TOTAL", string.Join(" ", Counts(sites)));
        Console.WriteLine("{0} | {1} only", string.Join(" ", Counts(sites.Where(s => s.File == Mastery && s.Method == Install))), Install);
        const string prefix = "EtgMultiplayer";
        Console.WriteLine("File key: +NAME = src/EtgMultiplayerNAME.cs; other names literal. Conditional slots included, literal null excluded.");
        foreach (var file in files)
        {
            string name = file.Key.StartsWith(prefix, StringComparison.Ordinal)
                ? "+" + Path.GetFileNameWithoutExtension(file.Key).Substring(prefix.Length) : file.Key;
            Console.WriteLine("{0} | {1}", string.Join(" ", Counts(file)), name);
        }
        Console.WriteLine("STAGE1.6 PASS Roslyn C#5 static inventory; AST fixture PASS");
    }
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies $references -CompilerOptions '/langversion:5','/nowarn:1701'
[Stage16PatchInventory]::Run($src)
