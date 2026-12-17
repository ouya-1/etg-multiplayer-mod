#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $project 'tools/test_input_index.ps1')
$paths = @(Get-EtgmSourceFile (Join-Path $project 'src') | ForEach-Object FullName)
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
        public MethodDeclarationSyntax Owner;
        public InvocationExpressionSyntax Call;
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
                File = file, Receiver = Receiver(access), Slots = slots.ToArray(), Call = call,
                Owner = method, Method = PluginMethod(method) ? method.Identifier.ValueText : null,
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

    // Only follow standalone calls forwarding the installer's Harmony instance.
    // No name-prefix sweep: an uncalled method, lambda or foreign receiver is not wiring.
    static HashSet<MethodDeclarationSyntax> Reachable(CompilationUnitSyntax root, string entry, out int finderCalls,
        params CompilationUnitSyntax[] parts)
    {
        var local = new[] { root }.Concat(parts).SelectMany(r => r.DescendantNodes().OfType<MethodDeclarationSyntax>())
            .Where(m => PluginMethod(m) && m.Body != null && m.ReturnType.ToString() == "void" &&
                m.ParameterList.Parameters.Count > 0 && m.ParameterList.Parameters[0].Type.ToString() == "Harmony")
            .ToLookup(m => m.Identifier.ValueText);
        var seen = new HashSet<MethodDeclarationSyntax>();
        var pending = new Stack<MethodDeclarationSyntax>();
        pending.Push(Entry(root, entry));
        finderCalls = 0;
        while (pending.Count != 0)
        {
            var method = pending.Pop();
            Require(seen.Add(method), "Duplicate or cyclic installer wiring: " + method.Identifier);
            var harmony = method.Identifier.ValueText == "Awake" ? "h" : method.ParameterList.Parameters[0].Identifier.ValueText;
            var direct = method.Body.DescendantNodes(n => n is BlockSyntax || n is TryStatementSyntax);
            foreach (var statement in direct.OfType<ExpressionStatementSyntax>())
            {
                var call = statement.Expression as InvocationExpressionSyntax;
                if (call == null) continue;
                var name = call.Expression as IdentifierNameSyntax;
                var access = call.Expression as MemberAccessExpressionSyntax;
                if (access != null && access.Expression is ThisExpressionSyntax) name = access.Name as IdentifierNameSyntax;
                var args = call.ArgumentList.Arguments;
                if (name == null || args.Count == 0 || args[0].Expression.ToString() != harmony) continue;
                var next = local[name.Identifier.ValueText].SingleOrDefault(m => m.ParameterList.Parameters.Count == args.Count);
                if (next == null) continue;
                if (name.Identifier.ValueText == Finder && args.Count == 4) finderCalls++;
                else pending.Push(next);
            }
        }
        return seen;
    }

    // Traverse a delegate body only when the known startup wrapper runs that argument.
    static bool StartupBody(SyntaxNode node)
    {
        if (!(node is AnonymousFunctionExpressionSyntax)) return true;
        var arg = node.Parent as ArgumentSyntax;
        var list = arg == null ? null : arg.Parent as ArgumentListSyntax;
        var call = list == null ? null : list.Parent as InvocationExpressionSyntax;
        return call != null && call.Expression.ToString() == "TryInstallStartupHook" &&
            list.Arguments.Count == 2 && list.Arguments[1] == arg;
    }

    static IEnumerable<InvocationExpressionSyntax> StartupCalls(MethodDeclarationSyntax method)
    {
        return method.Body.DescendantNodes(StartupBody).OfType<InvocationExpressionSyntax>();
    }

    static Site[] Entrypoints(CompilationUnitSyntax mod, CompilationUnitSyntax mastery, List<Site> sites)
    {
        int finderCalls;
        var awake = Reachable(mod, "Awake", out finderCalls);
        var calls = new HashSet<InvocationExpressionSyntax>(awake.SelectMany(StartupCalls));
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
        Require(wrapper.Body.DescendantNodes(n => n is BlockSyntax || n is TryStatementSyntax)
            .OfType<ExpressionStatementSyntax>().Select(s => s.Expression).OfType<InvocationExpressionSyntax>()
            .Count(c => c.Expression.ToString() == "install" && c.ArgumentList.Arguments.Count == 0) == 1,
            "TryInstallStartupHook does not call install");
        int wrapped = calls.Count(c => c.Expression.ToString() == "TryInstallStartupHook" && c.ArgumentList.Arguments.Count == 2 &&
            c.ArgumentList.Arguments[1].Expression is AnonymousFunctionExpressionSyntax);
        Require(wrapped == 74 && sites.Count(s => s.File == Mod && calls.Contains(s.Call) && s.InLambda) == 43,
            "Awake startup wrappers or patch lambdas changed");

        // The dispatcher forwards the same Harmony, Type and shared MethodInfo values in order.
        // Check the actual call edges and method owners, not the order of files in src.
        var domains = new[] {
            new { Name = "Scene",                 Slots = new[] { 36, 36, 0, 25, 15, 0,  1, 0 } },
            new { Name = "TrapAndReplay",         Slots = new[] { 95, 95, 0, 84, 19, 1,  0, 0 } },
            new { Name = "ActiveItem",            Slots = new[] { 49, 49, 0, 25, 27, 0,  2, 0 } },
            new { Name = "OrbitalAndHit",         Slots = new[] { 37, 37, 0, 18, 24, 0,  0, 0 } },
            new { Name = "StatusAndCollision",    Slots = new[] { 17, 17, 0, 14,  6, 0,  8, 0 } },
            new { Name = "TargetingAndCompanion", Slots = new[] { 25, 25, 0, 24,  1, 1, 15, 0 } },
            new { Name = "CaptureAndStun",        Slots = new[] { 18, 18, 0, 18,  0, 0, 11, 0 } }
        };
        var dispatch = Entry(mastery, Install);
        var ordered = dispatch.Body.Statements.OfType<ExpressionStatementSyntax>()
            .Select(s => s.Expression).OfType<InvocationExpressionSyntax>().ToArray();
        Require(ordered.Length == domains.Length + 1 && ordered[0].Expression.ToString() == "TryInstallStartupHook" &&
            StartupCalls(dispatch).Count(c => c.Expression.ToString() == "InstallActiveShieldBindingHooks") == 1,
            "Mastery startup wrapper or direct installer count changed");
        var parts = new CompilationUnitSyntax[domains.Length];
        var files = new HashSet<string> { Mastery };
        for (int i = 0; i < domains.Length; i++)
        {
            string suffix = "Mastery" + domains[i].Name + "Hooks";
            string name = "Install" + suffix, leaf = "EtgMultiplayer" + suffix + ".cs";
            files.Add(leaf);
            var group = sites.Where(s => s.File == leaf).ToArray();
            Check(name, group, domains[i].Slots);
            Require(group.All(s => s.Method == name), "Wrong installer owner: " + leaf);
            parts[i] = group[0].Owner.SyntaxTree.GetCompilationUnitRoot();
            var target = Entry(parts[i], name);
            var call = ordered[i + 1];
            Require(call.Expression.ToString() == name && call.ArgumentList.Arguments.Select(a => a.ToString())
                .SequenceEqual(target.ParameterList.Parameters.Select(p => p.Identifier.ValueText)),
                "Wrong Mastery call order or arguments: " + name);
        }

        // Distinguish 2 local + 277 domain installer sites from one shared helper site.
        var file = sites.Where(s => files.Contains(s.File)).ToArray();
        var reached = Reachable(mastery, Install, out finderCalls, parts);
        var installer = file.Where(s => reached.Contains(s.Owner)).ToArray();
        var finder = Entry(mastery, Finder);
        var detached = file.FirstOrDefault(s => s.Owner != finder && !reached.Contains(s.Owner));
        if (detached != null) throw new InvalidOperationException("Unwired Mastery patch body: " + detached.Method);
        Require(finderCalls == 10, "Expected 10 finder call sites, saw " + finderCalls);
        Require(reached.Count == domains.Length + 1 && !reached.Concat(new[] { finder })
            .Any(m => m.Body.DescendantNodes().OfType<TryStatementSyntax>().Any()),
            "Mastery installer graph or exception boundaries changed");
        Check("Mastery entry", installer.Where(s => s.Owner == dispatch), 2, 2, 0, 2, 1, 0, 0, 0);
        Check(Install, installer, 279, 279, 0, 210, 93, 2, 37, 0);
        Check(Finder, file.Where(s => s.Owner == finder), 1, 1, 0, 0, 1, 0, 0, 0);
        Check("Mastery partials", file, 280, 280, 0, 210, 94, 2, 37, 0);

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
        Console.WriteLine("{0}: entry=2 + ordered domains=277 + {1}=1 ({2} helper calls) -> total=280",
            Install, Finder, finderCalls);
        return installer;
    }

    public static void Run(string[] paths)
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

        // Cutting one direct edge must hide both the nested patch and its finder
        // call, even with an uninvoked delegate and a foreign call of the same name.
        const string chain = @"namespace EtgMultiplayer { partial class EtgMultiplayerPlugin {
            void InstallMasteryAndHiddenFloorHooks(Harmony h) {
                Link(h); Action later = () => Leaf(h); other.Leaf(h);
            }
            void PatchSleepingEnvFinder(Harmony h, Type t, string a, string b) { h.Patch(x, null, p); }
        }}";
        var leaf = Parse("leaf", @"namespace EtgMultiplayer { partial class EtgMultiplayerPlugin {
            void Leaf(Harmony harmony) { harmony.Patch(x, p); PatchSleepingEnvFinder(harmony, t, a, b); }
        }}");
        const string link = @"namespace EtgMultiplayer { partial class EtgMultiplayerPlugin {
            void Link(Harmony h) { this.Leaf(h); }
        }}";
        foreach (bool wired in new[] { true, false })
        {
            var bridge = Parse("link", wired ? link : link.Replace("this.Leaf(h);", ""));
            int calls;
            var reached = Reachable(Parse("chain", chain), Install, out calls, bridge, leaf);
            int expected = wired ? 1 : 0;
            Require(calls == expected && Scan("leaf", leaf).Count(s => reached.Contains(s.Owner)) == expected,
                "Installer reachability fixture failed: wired=" + wired);
        }

        const string startup = @"namespace EtgMultiplayer { class EtgMultiplayerPlugin {
            void Awake() {
                Direct(h); Action later = () => Uncalled(h);
                TryInstallStartupHook(""ok"", () => { Wrapped(h); Action inner = () => Nested(h); });
                Action deferred = () => TryInstallStartupHook(""no"", () => Deferred(h));
                other.TryInstallStartupHook(""no"", () => Foreign(h));
            }
        }}";
        var names = StartupCalls(Entry(Parse("startup", startup), "Awake")).Select(c => c.Expression.ToString());
        Require(names.SequenceEqual(new[] { "Direct", "TryInstallStartupHook", "Wrapped", "other.TryInstallStartupHook" }),
            "Startup delegate reachability fixture failed");

        var leaves = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sites = new List<Site>();
        CompilationUnitSyntax mod = null, mastery = null;
        foreach (string path in paths)
        {
            string file = Path.GetFileName(path);
            Require(leaves.Add(file), "Ambiguous source leaf: " + file + " at " + path);
            var root = Parse(path, File.ReadAllText(path));
            sites.AddRange(Scan(file, root));
            if (file == Mod) mod = root;
            if (file == Mastery) mastery = root;
        }
        Require(mod != null, "Missing source: " + Mod);
        Require(mastery != null, "Missing source: " + Mastery);
        var direct = sites.Where(s => s.Receiver == "harmony");
        // 38454ccd already has 1,543 AST sites: +6 GunGoopIntent h.Patch and net +3 harmony.Patch.
        // The existing GatherTargetEnemies transpiler is the second Mastery transpiler, not a new site.
        Check("harmony.Patch", direct, 1468, 1468, 0, 878, 571, 198, 158, 1);
        Check("all receivers", sites, 1468, 1543, 0, 904, 591, 231, 162, 1);
        var installer = Entrypoints(mod, mastery, sites);
        var files = sites.GroupBy(s => s.File).OrderBy(g => g.Key, StringComparer.Ordinal).ToArray();
        Require(files.Length == 241 + 7, "Changed file distribution: " + files.Length);
        Console.WriteLine("Static syntax only: src/**/*.cs={0} with sites={1} omitted zero={2}; no runtime expansion",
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
        Console.WriteLine("{0} | {1} reachable (excluding finder)", string.Join(" ", Counts(installer)), Install);
        const string prefix = "EtgMultiplayer";
        Console.WriteLine("File key: +NAME = unique leaf EtgMultiplayerNAME.cs; other names literal. Conditional slots included, literal null excluded.");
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
[Stage16PatchInventory]::Run($paths)
