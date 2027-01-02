#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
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
public static partial class Stage16PatchInventory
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
        return "other:" + access.Expression.WithoutTrivia(); // classified by the source binding in Wiring.Emit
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

    static bool corpusCounts;
    static void Check(string label, IEnumerable<Site> sites, params int[] expected)
    {
        var actual = Counts(sites);
        string diagnostic=label+" expected "+string.Join(" ",expected)+"; got "+string.Join(" ",actual);
        if(corpusCounts) { if(!actual.SequenceEqual(expected)) Console.WriteLine("SYNTAX DELTA "+diagnostic); }
        else Require(actual.SequenceEqual(expected),diagnostic);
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

    static void VerifyStartupWrapper(IEnumerable<CompilationUnitSyntax> roots)
    {
        var wrappers = roots.SelectMany(r => r.DescendantNodes().OfType<MethodDeclarationSyntax>())
            .Where(m => PluginMethod(m) && m.Identifier.ValueText == "TryInstallStartupHook" && m.Body != null).ToArray();
        Require(wrappers.Length == 1, "Missing or ambiguous startup wrapper");
        var wrapper = wrappers[0];
        string action = wrapper.ParameterList.Parameters.Last().Identifier.ValueText;
        Require(wrapper.Body.DescendantNodes(n => n is BlockSyntax || n is TryStatementSyntax)
            .OfType<ExpressionStatementSyntax>().Select(s => s.Expression).OfType<InvocationExpressionSyntax>()
            .Count(c => c.Expression.ToString() == action && c.ArgumentList.Arguments.Count == 0) == 1,
            "TryInstallStartupHook does not call its install callback once");
    }

    public static void Run(string[] paths, string sourceDir, Dictionary<string,string> pinned)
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

        var roots = new Dictionary<string,CompilationUnitSyntax>(StringComparer.Ordinal);
        var leaves = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sites = new List<Site>();
        CompilationUnitSyntax mod = null, mastery = null;
        foreach (string path in paths)
        {
            string file = Path.GetFileName(path);
            Require(leaves.Add(file), "Ambiguous source leaf: " + file + " at " + path);
            var root = Parse(path, File.ReadAllText(path));
            roots.Add(Path.GetRelativePath(sourceDir,path).Replace('\\','/'),root);
            sites.AddRange(Scan(file, root));
            if (root.DescendantNodes().OfType<MethodDeclarationSyntax>().Any(m => PluginMethod(m) && m.Body != null && m.Identifier.ValueText == "Awake")) { Require(mod == null,"Ambiguous Awake owner"); mod = root; }
            if (root.DescendantNodes().OfType<MethodDeclarationSyntax>().Any(m => PluginMethod(m) && m.Body != null && m.Identifier.ValueText == Install)) { Require(mastery == null,"Ambiguous Mastery installer"); mastery = root; }
        }
        Require(mod != null, "Missing Awake source owner");
        Require(mastery != null, "Missing Mastery installer source owner");
        corpusCounts = true;
        var direct = sites.Where(s => s.Receiver == "harmony");

        string startupError = null;
        try { VerifyStartupWrapper(roots.Values); }
        catch (InvalidOperationException ex)
        {
            startupError = ex.Message;
            Console.WriteLine("STARTUP GRAPH ERROR: " + startupError);
        }
        var files = sites.GroupBy(s => s.File).OrderBy(g => g.Key, StringComparer.Ordinal).ToArray();
        Console.WriteLine("Syntax diagnostics: src/**/*.cs={0} with sites={1} omitted zero={2}; counts below precede source expansion",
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
        const string prefix = "EtgMultiplayer";
        Console.WriteLine("File key: +NAME = unique leaf EtgMultiplayerNAME.cs; other names literal. Conditional slots included, literal null excluded.");
        foreach (var file in files)
        {
            string name = file.Key.StartsWith(prefix, StringComparison.Ordinal)
                ? "+" + Path.GetFileNameWithoutExtension(file.Key).Substring(prefix.Length) : file.Key;
            Console.WriteLine("{0} | {1}", string.Join(" ", Counts(file)), name);
        }
        Console.WriteLine("Stage1.6 syntax diagnostics complete; AST fixture PASS");
        ContractGate(roots,pinned,startupError);
    }
}

// Source-selector inventory. A closed selector names what the code requests;
// it never proves an external DLL contains exactly that overload. Enumerations
// of loaded assemblies/methods are open sets, not a single synthetic method.
public static partial class Stage16PatchInventory
{
    sealed class Wiring
    {
        static string S(SyntaxNode n) { return n == null ? "" : string.Concat(n.DescendantTokens().Select(t => t.Text)); }
        static string Name(InvocationExpressionSyntax n)
        {
            var a = n.Expression as MemberAccessExpressionSyntax;
            return a == null ? S(n.Expression) : a.Name.Identifier.ValueText;
        }
        static string Leaf(string s) { return s.Substring(s.LastIndexOf('.') + 1); }
        static string Owner(SyntaxNode n)
        {
            return string.Join(".", n.AncestorsAndSelf().Reverse().Where(x => x is NamespaceDeclarationSyntax ||
                x is TypeDeclarationSyntax).Select(x => x is NamespaceDeclarationSyntax ? S(((NamespaceDeclarationSyntax)x).Name) :
                ((TypeDeclarationSyntax)x).Identifier.ValueText));
        }
        static string Id(MethodDeclarationSyntax m) { return Owner(m) + "." + m.Identifier.ValueText; }
        readonly Dictionary<string, List<MethodDeclarationSyntax>> methods = new Dictionary<string, List<MethodDeclarationSyntax>>();
        readonly Dictionary<string, VariableDeclaratorSyntax> fields = new Dictionary<string, VariableDeclaratorSyntax>();
        readonly HashSet<string> types = new HashSet<string>();
        readonly HashSet<MethodDeclarationSyntax> installers = new HashSet<MethodDeclarationSyntax>();
        readonly Dictionary<MethodDeclarationSyntax, InvocationExpressionSyntax[]> points = new Dictionary<MethodDeclarationSyntax, InvocationExpressionSyntax[]>();
        readonly Dictionary<MethodDeclarationSyntax, VariableDeclaratorSyntax[]> locals = new Dictionary<MethodDeclarationSyntax, VariableDeclaratorSyntax[]>();
        readonly Dictionary<MethodDeclarationSyntax, AssignmentExpressionSyntax[]> stores = new Dictionary<MethodDeclarationSyntax, AssignmentExpressionSyntax[]>();
        readonly Dictionary<SyntaxTree, string> files = new Dictionary<SyntaxTree, string>();
        readonly Dictionary<SyntaxTree, Dictionary<string, string>> aliases = new Dictionary<SyntaxTree, Dictionary<string, string>>();
        readonly HashSet<InvocationExpressionSyntax> physical = new HashSet<InvocationExpressionSyntax>();
        readonly HashSet<InvocationExpressionSyntax> visited = new HashSet<InvocationExpressionSyntax>();
        readonly HashSet<string> ext = new HashSet<string>(StringComparer.Ordinal);
        public readonly List<string> Rows = new List<string>();
        public readonly SortedSet<string> Errors = new SortedSet<string>(StringComparer.Ordinal);
        public readonly int[] RoleCounts = new int[6];
        public int OpenSites, Reach, Instances, SourceClosedRows;
        public readonly List<string> ReflectionRecords=new List<string>(), UncalledRecords=new List<string>();
        readonly Dictionary<InvocationExpressionSyntax,SortedSet<string>> reflectionReasons=
            new Dictionary<InvocationExpressionSyntax,SortedSet<string>>();
        readonly HashSet<string> reviewableDiagnostics=new HashSet<string>(StringComparer.Ordinal);
        public IEnumerable<string> HardErrors { get { return Errors.Except(reviewableDiagnostics,StringComparer.Ordinal); } }
        static string Tokens(SyntaxNode node) { return string.Join(" ",node.DescendantTokens().Select(t=>t.Text)); }
        // Preserve effective type identities in their original lexical scope before
        // discarding trivia. In particular, file/namespace aliases live outside m.
        SyntaxNode MuncherBound(SyntaxNode n) {
            return n.ReplaceNodes(n.DescendantNodesAndSelf().OfType<TypeOfExpressionSyntax>(),
                (t,unused)=>t.WithType(SyntaxFactory.ParseTypeName(TypeText(t.Type,t))));
        }
        string MuncherGuards(SyntaxNode at) {
            var path=new List<string>();
            foreach(var a in at.Ancestors().Reverse()) {
                var loop=a as ForEachStatementSyntax;
                if(loop!=null)path.Add("each "+S(loop.Type)+" "+loop.Identifier.ValueText+" in "+S(MuncherBound(loop.Expression)));
                var cycle=a as ForStatementSyntax;
                if(cycle!=null) {
                    Func<SyntaxNode,string> bound=n=>n==null?"":S(MuncherBound(n));
                    path.Add("for "+bound(cycle.Declaration)+string.Join(",",cycle.Initializers.Select(x=>bound(x)))+
                        ";"+bound(cycle.Condition)+";"+string.Join(",",cycle.Incrementors.Select(x=>bound(x))));
                }
                var pre=a as WhileStatementSyntax;
                if(pre!=null)path.Add("while "+S(MuncherBound(pre.Condition)));
                var post=a as DoStatementSyntax;
                if(post!=null)path.Add("do while "+S(MuncherBound(post.Condition)));
                var test=a as IfStatementSyntax;
                if(test!=null)path.Add((test.Else!=null && test.Else.Span.Contains(at.Span)?"else ":"if ")+S(MuncherBound(test.Condition)));
            }
            return string.Join(" > ",path);
        }
        static bool MuncherLocal(string n) {
            return n=="iterator"||n=="npcMuncherRoutineOwner"||n=="body"||n=="dispose";
        }
        static bool MuncherSlot(ExpressionSyntax e) {
            while(e is ParenthesizedExpressionSyntax)e=((ParenthesizedExpressionSyntax)e).Expression;
            var id=e as IdentifierNameSyntax;
            if(id!=null)return MuncherLocal(id.Identifier.ValueText);
            var member=e as MemberAccessExpressionSyntax;
            return member!=null && member.Name.Identifier.ValueText=="npcMuncherRoutineOwner" &&
                (member.Expression is ThisExpressionSyntax || S(member.Expression)=="EtgMultiplayerPlugin" ||
                    S(member.Expression)=="EtgMultiplayer.EtgMultiplayerPlugin");
        }
        string MuncherProof(MethodDeclarationSyntax m) {
            var rows=new List<string>();
            // Walk each syntax node once: writes may hide inside arguments, initializers or guards.
            int lastPatch=m.Body.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(physical.Contains)
                .Select(c=>c.Span.End).DefaultIfEmpty(-1).Max();
            foreach(var st in m.Body.DescendantNodes()) {
                var decl=st as LocalDeclarationStatementSyntax;
                if(decl!=null)foreach(var v in decl.Declaration.Variables.Where(x=>MuncherLocal(x.Identifier.ValueText)))
                    rows.Add(MuncherGuards(st)+": declare "+S(decl.Declaration.Type)+" "+v.Identifier.ValueText+
                        (v.Initializer==null?"":S(MuncherBound(v.Initializer))));
                // Stop/continue behavior belongs to the guarded selection; exception
                // type, diagnostic wording, unrelated flags and logging do not.
                if(st is ThrowStatementSyntax || st is ReturnStatementSyntax || st is BreakStatementSyntax || st is ContinueStatementSyntax)
                    rows.Add(MuncherGuards(st)+": "+st.GetFirstToken().ValueText);
                var set=st as AssignmentExpressionSyntax;
                if(set!=null && set.SpanStart<lastPatch && MuncherSlot(set.Left))
                    rows.Add(MuncherGuards(st)+": set "+S(MuncherBound(set)));
                var arg=st as ArgumentSyntax;
                if(arg!=null && arg.SpanStart<lastPatch && (arg.RefKindKeyword.IsKind(SyntaxKind.RefKeyword) ||
                    arg.RefKindKeyword.IsKind(SyntaxKind.OutKeyword)) && MuncherSlot(arg.Expression))
                    rows.Add(MuncherGuards(st)+": possible rebind "+S(MuncherBound(arg)));
                var invoke=st as InvocationExpressionSyntax;
                if(invoke!=null && physical.Contains(invoke))rows.Add(MuncherGuards(st)+": patch");
            }
            return string.Join("\n",rows);
        }
        string AuditedRecord(InvocationExpressionSyntax call, bool uncalled)
        {
            var m=call.Ancestors().OfType<MethodDeclarationSyntax>().First();
            string decl=Owner(m)+"::"+string.Join(" ",m.DescendantTokens().TakeWhile(t=>t.SpanStart<m.Body.SpanStart).Select(t=>t.Text));
            int ordinal=1+m.Body.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(physical.Contains).TakeWhile(c=>c!=call).Count();
            SortedSet<string> evidence;
            bool muncher=uncalled && Id(m)=="EtgMultiplayer.EtgMultiplayerPlugin.InstallNpcMuncherCycleHooks";
            string proof=muncher?MuncherProof(m):uncalled?Tokens(m):reflectionReasons.TryGetValue(call,out evidence)?string.Join("\n",evidence):"";
            if(!uncalled && Id(m)==PluginScope+"TryInstallWeaponWheelGuard")
                proof+="\n"+WheelPolicyKey(call.SyntaxTree.GetCompilationUnitRoot());
            return AuditRow(files[call.SyntaxTree],decl,ordinal,Tokens(muncher?MuncherBound(call):call),proof);
        }
        void RecordReflection(InvocationExpressionSyntax c,string reason,string report)
        {
            SortedSet<string> list;
            if(!reflectionReasons.TryGetValue(c,out list))reflectionReasons.Add(c,list=new SortedSet<string>(StringComparer.Ordinal));
            list.Add(reason);
            reviewableDiagnostics.Add(report);
        }
        public int SiteCount {get{return physical.Count;}}
        public readonly string[] Domains={"Diagnostics","Gameplay","Networking","Presentation","Runtime","Session","World"};
        public string DomainSummary(string domain)
        {
            Func<InvocationExpressionSyntax,bool> inDomain=c=>files[c.SyntaxTree].StartsWith(domain+"/",StringComparison.Ordinal);
            return domain+": sources="+files.Values.Count(file=>file.StartsWith(domain+"/",StringComparison.Ordinal))+
                " sites="+physical.Count(inDomain)+" reached="+visited.Count(inDomain)+
                " open="+physical.Count(c=>inDomain(c) && (broken.Contains(c)||!visited.Contains(c)))+
                " rows="+Rows.Count(r=>r.Contains("\t"+domain+"/"));
        }
        public int ExternalNameOnly { get { return ext.Count; } }
        static void Add<K,T>(Dictionary<K,List<T>> d, K k, T x)
        {
            List<T> v; if (!d.TryGetValue(k, out v)) d.Add(k, v = new List<T>()); v.Add(x);
        }
        readonly Dictionary<MethodDeclarationSyntax,string> signatures = new Dictionary<MethodDeclarationSyntax,string>();
        public readonly SortedSet<string> ExternalTypeScopes=new SortedSet<string>(StringComparer.Ordinal);
        void RecordExternalScope(TypeSyntax t,string name)
        {
            if(types.Contains(name) || KnownTypes.Contains(name))return;
            var scopes=t.Ancestors().OfType<NamespaceDeclarationSyntax>().ToArray();
            // Lexical tiers, not a flattened using set: a closer import can shadow
            // an outer one. Ignore physical paths in identity, not in diagnostics.
            Func<IEnumerable<UsingDirectiveSyntax>,string> tier=usings=>
                string.Join(";",usings.Select(x=>S(x)).Distinct().OrderBy(x=>x,StringComparer.Ordinal));
            string imports=string.Join(" | ",scopes.Select(s=>tier(s.Usings))
                .Concat(new[]{tier(t.SyntaxTree.GetCompilationUnitRoot().Usings)}).Where(s=>s.Length!=0));
            var m=t.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
            var field=t.Ancestors().OfType<FieldDeclarationSyntax>().FirstOrDefault();
            string declaration=m!=null
                ? Id(m)+S(m.TypeParameterList)+"("+string.Join(",",m.ParameterList.Parameters.Select(p=>
                    string.Concat(p.Modifiers.Select(x=>x.Text))+":"+S(p.Type)))+")"
                : field!=null
                    ? Owner(t)+"::"+string.Join(",",field.Declaration.Variables.Select(v=>v.Identifier.ValueText))
                    : Owner(t);
            ExternalTypeScopes.Add(Key(files[t.SyntaxTree],declaration,name,imports));

        }
        static readonly Dictionary<string,string> Builtins=new Dictionary<string,string>{
            {"bool","System.Boolean"},{"byte","System.Byte"},{"sbyte","System.SByte"},{"short","System.Int16"},
            {"ushort","System.UInt16"},{"int","System.Int32"},{"uint","System.UInt32"},{"long","System.Int64"},
            {"ulong","System.UInt64"},{"float","System.Single"},{"double","System.Double"},{"decimal","System.Decimal"},
            {"char","System.Char"},{"object","System.Object"},{"string","System.String"},{"void","System.Void"}};
        static readonly HashSet<string> KnownTypes=new HashSet<string>(new[]{
            "System.Type","System.Exception","System.Collections.Generic.IEnumerable","System.Collections.Generic.List",
            "System.Collections.Generic.Dictionary","System.Reflection.MethodBase","System.Reflection.MethodInfo",
            "System.Reflection.Emit.ILGenerator","HarmonyLib.Harmony","HarmonyLib.HarmonyMethod","HarmonyLib.AccessTools",
            "HarmonyLib.HarmonyPatch","HarmonyLib.HarmonyPatchAttribute","HarmonyLib.CodeInstruction","MonoMod.Cil.ILContext"
        }.Concat(Builtins.Values));
        readonly HashSet<string> sealedTypes=new HashSet<string>();
        string TypeName(string name, SyntaxNode at)
        {
            if(name.StartsWith("global::",StringComparison.Ordinal))return name.Substring(8);
            string value; if(Builtins.TryGetValue(name,out value))return value;
            string first=name.Split('.', '[','<','?')[0], alias;
            var scopes=at.AncestorsAndSelf().OfType<NamespaceDeclarationSyntax>().ToArray();
            foreach(var ns in scopes)
            {
                var u=ns.Usings.FirstOrDefault(x=>x.Alias!=null && x.Alias.Name.Identifier.ValueText==first);
                if(u!=null)return S(u.Name)+name.Substring(first.Length);
            }
            if(aliases[at.SyntaxTree].TryGetValue(first,out alias))return alias+name.Substring(first.Length);
            if(types.Contains(name) || KnownTypes.Contains(name))return name;
            foreach(var p in at.AncestorsAndSelf().Where(n=>n is TypeDeclarationSyntax || n is NamespaceDeclarationSyntax))
            {
                string q=Owner(p)+"."+name;
                if(types.Contains(q))return q;
            }
            var imports=scopes.SelectMany(s=>s.Usings).Concat(at.SyntaxTree.GetCompilationUnitRoot().Usings);
            var found=imports.Where(u=>u.Alias==null).Select(u=>S(u.Name)+"."+name).Where(s=>types.Contains(s)||KnownTypes.Contains(s))
                .Distinct(StringComparer.Ordinal).ToArray();
            return found.Length==0?name:found.Length==1?found[0]:"ambiguous-type{"+string.Join(",",found.OrderBy(s=>s,StringComparer.Ordinal))+"}";
        }
        string TypeText(TypeSyntax t,SyntaxNode at)
        {
            var array=t as ArrayTypeSyntax; var nullable=t as NullableTypeSyntax;
            if(array!=null)return TypeText(array.ElementType,at)+string.Concat(array.RankSpecifiers.Select(S));
            if(nullable!=null)return "System.Nullable<"+TypeText(nullable.ElementType,at)+">";
            var q=t as QualifiedNameSyntax; var g=q==null?t as GenericNameSyntax:q.Right as GenericNameSyntax;
            if(g!=null)return TypeName((q==null?"":S(q.Left)+".")+g.Identifier.ValueText,at)+"<"+
                string.Join(",",g.TypeArgumentList.Arguments.Select(x=>TypeText(x,at)))+">";
            string name=TypeName(S(t),at); RecordExternalScope(t,name); return name;
        }
        string Sig(MethodDeclarationSyntax m)
        {
            string s; if (signatures.TryGetValue(m, out s)) return s;
            s = (m.Modifiers.Any(SyntaxKind.StaticKeyword) ? "static " : "instance ") + TypeText(m.ReturnType,m) +
                " " + Id(m) + "(" + string.Join(",",m.ParameterList.Parameters.Select(p =>
                    string.Concat(p.Modifiers.Select(t => t.Text + " ")) + TypeText(p.Type,p) + " " + p.Identifier.ValueText)) + ")";
            return signatures[m] = s;
        }
        public Wiring(IDictionary<string, CompilationUnitSyntax> roots, string[] entries)
        {
            foreach (var pair in roots)
            {
                var root = pair.Value; files.Add(root.SyntaxTree, pair.Key);
                aliases.Add(root.SyntaxTree, root.Usings.Where(u => u.Alias != null).ToDictionary(
                    u => u.Alias.Name.Identifier.ValueText, u => S(u.Name),StringComparer.Ordinal));
                foreach (var t in root.DescendantNodes(n => !(n is BlockSyntax)).OfType<TypeDeclarationSyntax>())
                {
                    types.Add(Owner(t)); if(t.Modifiers.Any(SyntaxKind.SealedKeyword))sealedTypes.Add(Owner(t));
                    foreach (var f in t.Members.OfType<FieldDeclarationSyntax>().SelectMany(x => x.Declaration.Variables))
                        fields.Add(Owner(t) + "." + f.Identifier.ValueText, f);
                    foreach (var m in t.Members.OfType<MethodDeclarationSyntax>().Where(x => x.Body != null))
                        Add(methods, m.Identifier.ValueText, m);
                }
            }
            foreach(var root in roots.Values)
            {
                foreach(var a in root.DescendantNodes(n=>!(n is BlockSyntax)).OfType<AttributeSyntax>())
                {
                    string name=Leaf(TypeName(S(a.Name),a));
                    if(name=="HarmonyPatch" || name=="HarmonyPatchAttribute")Errors.Add(Location(a)+" unexpanded declarative patch "+S(a));
                }
            }
            var entriesSet = new HashSet<string>(entries);
            foreach (var m in methods.Values.SelectMany(l => l))
            {
                var patch = m.Body.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(c =>
                    c.Expression is MemberAccessExpressionSyntax && Name(c) == "Patch").ToArray();
                foreach(var p in patch) physical.Add(p);
                if (patch.Length != 0 || m.Body.DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
                    .Any(x => Leaf(TypeName(S(x.Type),x))=="Harmony") || Bridges.Contains(Id(m)) ||
                    m.ParameterList.Parameters.Any(p => Leaf(TypeName(S(p.Type),p)) == "Harmony") ||
                    entriesSet.Contains(Id(m))) installers.Add(m);
            }
            var names = new HashSet<string>(installers.Select(m => m.Identifier.ValueText));
            foreach (var m in installers)
                points[m] = m.Body.DescendantNodes().OfType<InvocationExpressionSyntax>()
                    .Where(c => physical.Contains(c) || names.Contains(Name(c))).ToArray();
            foreach (var entry in entries)
            {
                var initial = installers.Where(m => Id(m) == entry).ToArray();
                if (initial.Length != 1) { Errors.Add("entry " + entry + " declarations=" + initial.Length); continue; }
                Walk(initial[0], new Frame { M = initial[0], Path = entry });
            }
            foreach(var p in physical.Except(visited))
            {
                string report="not reached: "+Location(p);
                Errors.Add(report); reviewableDiagnostics.Add(report);
                UncalledRecords.Add(AuditedRecord(p,true));
            }
            foreach(var p in broken.Where(visited.Contains))ReflectionRecords.Add(AuditedRecord(p,false));
            OpenSites = physical.Count(p => broken.Contains(p) || !visited.Contains(p));
            Reach = visited.Count;
            Rows.Sort(StringComparer.Ordinal);
        }

        sealed class V
        {
            public string Kind, Text, Type, Member, Api, Flags, Priority, Open;
            public V[] Items; public string[] Args; public ExpressionSyntax Body; public Frame Closure;
            public V(string k, string s) { Kind = k; Text = s; }
            public V Copy() { return (V)MemberwiseClone(); }
            public override string ToString() { return Text; }
        }
        static V Atom(string k, string s) { return new V(k,s); }
        static V U(string why) { return Atom("?", why); }
        static V Arr(IEnumerable<V> items)
        {
            var xs = items.ToArray(); return new V("array","[" + string.Join(",",xs.Select(x => x.Text)) + "]") { Items=xs };
        }
        static V Method(string api, V t, V name, V args, string flags)
        {
            if(t.Kind!="type" || name.Kind!="str" || (args!=null && (args.Kind!="array" || args.Items.Any(x=>x.Kind!="type"))))
                return U(api + "(" + t + "," + name + "," + args + ")");
            var ts=args==null ? null : args.Items.Select(x=>x.Text).ToArray();
            return new V("method",api+":"+t+"::"+name+"("+(ts==null?"*":string.Join(",",ts))+")"+
                (flags==""?"":"["+flags+"]")) { Api=api, Type=t.Text, Member=name.Text, Args=ts, Flags=flags,
                Open=t.Open??(args==null?null:args.Items.Select(v=>v.Open).FirstOrDefault(s=>s!=null)) };
        }
        sealed class Frame
        {
            public MethodDeclarationSyntax M;
            public string Path, Conditions="";
            public Dictionary<string,V> Env=new Dictionary<string,V>();
            public Dictionary<string,bool> Choices=new Dictionary<string,bool>();
            public Frame Copy()
            {
                var f=(Frame)MemberwiseClone(); f.Env=new Dictionary<string,V>(Env);
                f.Choices=new Dictionary<string,bool>(Choices); return f;
            }
            public Frame Call(MethodDeclarationSyntax m,string path)
            {
                var f=Copy(); f.M=m; f.Path=path; f.Env.Clear(); return f;
            }
        }
        sealed class Fork : Exception { public string Key; public Fork(string k){Key=k;} }
        string Location(SyntaxNode n)
        {
            return files[n.SyntaxTree]+":"+(n.GetLocation().GetLineSpan().StartLinePosition.Line+1);
        }
        void IndexBody(MethodDeclarationSyntax m)
        {
            if(locals.ContainsKey(m)) return;
            locals[m]=m.Body.DescendantNodes().OfType<VariableDeclaratorSyntax>().ToArray();
            stores[m]=m.Body.DescendantNodes().OfType<AssignmentExpressionSyntax>().ToArray();
        }
        static bool Encloses(SyntaxNode n,SyntaxNode p)
        {
            return n!=null && n.SyntaxTree==p.SyntaxTree && n.Span.Contains(p.Span);
        }
        static SyntaxNode Scope(VariableDeclaratorSyntax d)
        {
            return d.Ancestors().FirstOrDefault(n=>n is ForStatementSyntax || n is UsingStatementSyntax || n is BlockSyntax);
        }
        static string GuardKey(ExpressionSyntax e,Frame f)
        {
            return f.Path + ":" + S(e);
        }
        static bool LiteralBool(V v,out bool b)
        {
            b=v.Text=="true"; return v.Kind=="bool";
        }
        bool Decide(ExpressionSyntax e,Frame f,int depth)
        {
            bool yes; if(f.Choices.TryGetValue(GuardKey(e,f),out yes))return yes;
            V v=Read(e,f,depth+1); if(LiteralBool(v,out yes))return yes;
            throw new Fork(GuardKey(e,f));
        }
        bool? Nul(V v)
        {
            if(v.Kind=="null")return true;
            // A reflected method may be absent at runtime. That is not the same as a null literal.
            if(v.Kind=="method" && v.Open==null && types.Contains(v.Type) && Declarations(v).Length==1)return false;
            if(v.Kind=="?" || v.Kind=="method" || v.Kind=="field")return null;
            return false;
        }
        static string OpenWrite(AssignmentExpressionSyntax a,SyntaxNode use,Frame f)
        {
            foreach(var n in a.Ancestors().TakeWhile(t=>t!=f.M).Where(t=>!Encloses(t,use)))
            {
                var loop=n as ForEachStatementSyntax;
                if(loop!=null)return "open reaching definition "+S(a)+" in "+S(loop.Expression);
                if(n is ForStatementSyntax || n is WhileStatementSyntax || n is AnonymousFunctionExpressionSyntax)
                    return "open reaching definition "+S(a)+" in "+n.Kind();
            }
            return null;
        }
        bool InStore(AssignmentExpressionSyntax a,SyntaxNode use,Frame f,int depth)
        {
            foreach(var n in a.Ancestors().TakeWhile(t=>t!=f.M))
            {
                if(Encloses(n,use)) continue;
                var test=n as IfStatementSyntax;
                if(test!=null && Decide(test.Condition,f,depth+1)!=Encloses(test.Statement,a))return false;

            }
            return true;
        }
        V Var(string name,ExpressionSyntax use,Frame f,int depth)
        {
            V val;
            if(f.Env.TryGetValue(name,out val))
            {
                if(f.M!=null)
                {
                    IndexBody(f.M);
                    if(stores[f.M].Any(a=>a.Span.End<=use.SpanStart && (S(a.Left)==name ||
                        (a.Left is ElementAccessExpressionSyntax && S(((ElementAccessExpressionSyntax)a.Left).Expression)==name))))
                        return U("mutated argument or iterator "+name);
                }
                return val;
            }
            if(f.M!=null)
            {
                IndexBody(f.M);
                var d=locals[f.M].LastOrDefault(x=>x.Identifier.ValueText==name && x.SpanStart<use.SpanStart && Encloses(Scope(x),use));
                if(d!=null)
                {
                    var writes=stores[f.M].Where(a=>a.Span.End<=use.SpanStart && a.SpanStart>d.Span.End &&
                        S(a.Left)==name && Encloses(Scope(d),a)).Reverse();
                    foreach(var a in writes)
                    {
                        string open=OpenWrite(a,use,f); if(open!=null)return U(open);
                        if(!InStore(a,use,f,depth))continue;
                        return a.IsKind(SyntaxKind.SimpleAssignmentExpression)?Read(a.Right,f,depth+1):U("compound write "+S(a));
                    }
                    if(d.Initializer==null)return U("uninitialized "+name);
                    V x=Read(d.Initializer.Value,f,depth+1);
                    if(x.Kind=="array")
                    {
                        var items=(V[])x.Items.Clone();
                        foreach(var a in stores[f.M].Where(a=>a.SpanStart>d.Span.End && a.Span.End<=use.SpanStart &&
                            a.Left is ElementAccessExpressionSyntax && S(((ElementAccessExpressionSyntax)a.Left).Expression)==name && Encloses(Scope(d),a)))
                        {
                            string open=OpenWrite(a,use,f); if(open!=null)return U(open);
                            if(!InStore(a,use,f,depth))continue;
                            var ix=((ElementAccessExpressionSyntax)a.Left).ArgumentList.Arguments;
                            if(ix.Count!=1 || !a.IsKind(SyntaxKind.SimpleAssignmentExpression))return U("open array write "+S(a));
                            V index=Read(ix[0].Expression,f,depth+1); int k;
                            if(index.Kind!="num" || !int.TryParse(index.Text,out k) || k<0 || k>=items.Length)return U("open array index "+S(a));
                            items[k]=Read(a.Right,f,depth+1);
                        }
                        x=Arr(items);
                    }
                    if(x.Kind=="handler")
                    {
                        var annotations=stores[f.M].Where(a=>a.SpanStart>d.Span.End && a.Span.End<=use.SpanStart &&
                            S(a.Left).StartsWith(name+".",StringComparison.Ordinal) && Encloses(Scope(d),a));
                        foreach(var a in annotations)
                        {
                            string open=OpenWrite(a,use,f); if(open!=null)return U(open);
                            if(!InStore(a,use,f,depth))continue;
                            if(S(a.Left)!=name+".priority")return U("HarmonyMethod write "+S(a));
                            x=x.Copy(); x.Priority=S(a.Right);
                        }
                    }
                    return x;
                }
            }
            VariableDeclaratorSyntax field;
            foreach(var owner in use.Ancestors().OfType<TypeDeclarationSyntax>())
            {
                if(!fields.TryGetValue(Owner(owner)+"."+name,out field))continue;
                var declaration=(FieldDeclarationSyntax)field.Parent.Parent;
                if(field.Initializer==null || !(declaration.Modifiers.Any(SyntaxKind.ReadOnlyKeyword)||
                    declaration.Modifiers.Any(SyntaxKind.ConstKeyword))) return U("runtime field "+Owner(owner)+"."+name);
                return Read(field.Initializer.Value,f.Call(null,f.Path),depth+1);
            }
            return U(name);
        }
        MethodDeclarationSyntax[] Candidates(InvocationExpressionSyntax c,Frame f,bool onlyInstall)
        {
            List<MethodDeclarationSyntax> all;
            if(!methods.TryGetValue(Name(c),out all))return new MethodDeclarationSyntax[0];
            var access=c.Expression as MemberAccessExpressionSyntax;
            string target=access==null || access.Expression is ThisExpressionSyntax ? Owner(c) : TypeName(S(access.Expression),c);
            var xs=all.Where(m=>(!onlyInstall || installers.Contains(m)) && Owner(m)==target &&
                m.ParameterList.Parameters.Count(p=>p.Default==null && !p.Modifiers.Any(SyntaxKind.ParamsKeyword))<=c.ArgumentList.Arguments.Count &&
                (m.ParameterList.Parameters.Count>=c.ArgumentList.Arguments.Count || m.ParameterList.Parameters.Any(p=>p.Modifiers.Any(SyntaxKind.ParamsKeyword)))).ToArray();
            if(xs.Length<=1)return xs;
            // Never bind overloaded helpers by arity alone. Prefer an exact argument type.
            return xs.Where(m=>c.ArgumentList.Arguments.Select((a,i)=>{
                int j=ArgPosition(a,i,m.ParameterList.Parameters.Select(p=>p.Identifier.ValueText).ToArray());
                if(j<0 || j>=m.ParameterList.Parameters.Count)return false;
                string expected=Leaf(S(m.ParameterList.Parameters[j].Type));
                V v=Read(a.Expression,f,0); return v.Kind=="?" || v.Kind=="null" ||
                    (v.Kind=="method"?(expected=="MethodInfo"||expected=="MethodBase"):
                    v.Kind=="type"?expected=="Type":v.Kind=="str"?expected=="string":
                    v.Kind=="bool"?expected=="bool":v.Kind=="h"?expected=="Harmony":true);
            }).All(x=>x)).ToArray();
        }
        static int ArgPosition(ArgumentSyntax a,int i,string[] names)
        { return a.NameColon==null?i:Array.IndexOf(names,a.NameColon.Name.Identifier.ValueText); }
        Frame Bind(MethodDeclarationSyntax m,InvocationExpressionSyntax c,Frame parent,string path,int depth)
        {
            Frame f=parent.Call(m,path); var ps=m.ParameterList.Parameters; var names=ps.Select(p=>p.Identifier.ValueText).ToArray();
            bool hasParams=ps.Count>0 && ps.Last().Modifiers.Any(SyntaxKind.ParamsKeyword);
            var variadic=new List<V>(); var args=c.ArgumentList.Arguments;
            for(int i=0;i<args.Count;i++)
            {
                int j=ArgPosition(args[i],i,names);
                V val=Read(args[i].Expression,parent,depth+1);
                if(hasParams && j>=ps.Count-1){variadic.Add(val);continue;}
                if(j<0 || j>=ps.Count || f.Env.ContainsKey(names[j])) throw new InvalidDataException("invalid argument "+S(args[i]));
                f.Env.Add(names[j],val);
            }
            if(hasParams) f.Env[names.Last()]=variadic.Count==1 && variadic[0].Kind=="array"?variadic[0]:Arr(variadic);
            foreach(var p in ps.Where(p=>!f.Env.ContainsKey(p.Identifier.ValueText)))
                f.Env.Add(p.Identifier.ValueText,p.Default==null?U("missing "+p.Identifier):Read(p.Default.Value,parent,depth+1));
            return f;
        }
        V Read(ExpressionSyntax e,Frame f,int depth)
        {
            if(e==null || depth>48)return U("expression depth: "+S(e));
            var literal=e as LiteralExpressionSyntax;
            if(literal!=null)
            {
                if(e.IsKind(SyntaxKind.NullLiteralExpression))return Atom("null","null");
                if(e.IsKind(SyntaxKind.TrueLiteralExpression) || e.IsKind(SyntaxKind.FalseLiteralExpression))return Atom("bool",S(e));
                if(e.IsKind(SyntaxKind.StringLiteralExpression))return Atom("str",literal.Token.ValueText);
                if(e.IsKind(SyntaxKind.NumericLiteralExpression))return Atom("num",literal.Token.ValueText);
            }
            var t=e as TypeOfExpressionSyntax; if(t!=null)return Atom("type",TypeText(t.Type,t));
            var id=e as IdentifierNameSyntax; if(id!=null)return Var(id.Identifier.ValueText,id,f,depth);
            var par=e as ParenthesizedExpressionSyntax; if(par!=null)return Read(par.Expression,f,depth+1);
            var cast=e as CastExpressionSyntax; if(cast!=null)return Read(cast.Expression,f,depth+1);
            var cond=e as ConditionalExpressionSyntax;
            if(cond!=null)return Read(Decide(cond.Condition,f,depth)?cond.WhenTrue:cond.WhenFalse,f,depth+1);
            var unary=e as PrefixUnaryExpressionSyntax;
            if(unary!=null && unary.IsKind(SyntaxKind.LogicalNotExpression))
            {
                bool b; if(LiteralBool(Read(unary.Operand,f,depth+1),out b))return Atom("bool",b?"false":"true");
                return U(S(e));
            }
            var bin=e as BinaryExpressionSyntax;
            if(bin!=null)
            {
                V l=Read(bin.Left,f,depth+1);
                if(bin.IsKind(SyntaxKind.AsExpression))return l;
                if(bin.IsKind(SyntaxKind.CoalesceExpression))
                {
                    bool? n=Nul(l);
                    if(!n.HasValue)
                    {
                        bool isNull; string key=GuardKey(bin.Left,f)+"==null";
                        if(!f.Choices.TryGetValue(key,out isNull))throw new Fork(key);
                        n=isNull;
                    }
                    return n.Value?Read(bin.Right,f,depth+1):l;
                }
                if(bin.IsKind(SyntaxKind.LogicalAndExpression) && l.Kind=="bool" && l.Text=="false" ||
                    bin.IsKind(SyntaxKind.LogicalOrExpression) && l.Kind=="bool" && l.Text=="true")return l;
                V r=Read(bin.Right,f,depth+1);
                if(bin.IsKind(SyntaxKind.EqualsExpression)||bin.IsKind(SyntaxKind.NotEqualsExpression))
                {
                    bool? eq=l.Kind=="null"?Nul(r):r.Kind=="null"?Nul(l):l.Kind==r.Kind &&
                        new[]{"str","num","bool","type"}.Contains(l.Kind)?(bool?)(l.Text==r.Text):null;
                    return eq.HasValue?Atom("bool",(eq.Value==bin.IsKind(SyntaxKind.EqualsExpression))?"true":"false"):U(S(e));
                }
                if(bin.IsKind(SyntaxKind.LogicalAndExpression)||bin.IsKind(SyntaxKind.LogicalOrExpression))
                {
                    bool and=bin.IsKind(SyntaxKind.LogicalAndExpression);
                    if(l.Kind=="bool" && (l.Text=="true")!=and || r.Kind=="bool" && (r.Text=="true")!=and)
                        return Atom("bool",and?"false":"true");
                    if(l.Kind=="bool"&&r.Kind=="bool")return Atom("bool",and?"true":"false");
                }
                if(bin.IsKind(SyntaxKind.AddExpression) && l.Kind=="str" && r.Kind=="str")return Atom("str",l.Text+r.Text);
                if(bin.IsKind(SyntaxKind.BitwiseOrExpression) && l.Kind=="flags" && r.Kind=="flags")return Atom("flags",l.Text+"|"+r.Text);
                return U(S(e));
            }
            var a=e as ArrayCreationExpressionSyntax; var ia=e as ImplicitArrayCreationExpressionSyntax;
            var init=e as InitializerExpressionSyntax;
            if(a!=null)
            {
                if(a.Initializer==null)return a.Type.RankSpecifiers.Count==1 && S(a.Type.RankSpecifiers[0])=="[0]"?Arr(new V[0]):U(S(e));
                init=a.Initializer;
            }
            if(ia!=null)init=ia.Initializer;
            if(init!=null)return Arr(init.Expressions.Select(x=>Read(x,f,depth+1)));
            var element=e as ElementAccessExpressionSyntax;
            if(element!=null && element.ArgumentList.Arguments.Count==1)
            {
                V xs=Read(element.Expression,f,depth+1), i=Read(element.ArgumentList.Arguments[0].Expression,f,depth+1);
                int n; if(xs.Kind=="array" && i.Kind=="num" && int.TryParse(i.Text,out n) && n>=0 && n<xs.Items.Length)return xs.Items[n];
                return U("index "+xs+"["+i+"]");
            }
            var member=e as MemberAccessExpressionSyntax;
            if(member!=null)
            {
                string name=member.Name.Identifier.ValueText, owner=S(member.Expression);
                if((owner=="Type" || owner=="System.Type") && name=="EmptyTypes")return Arr(new V[0]);
                if(owner=="BindingFlags" || owner=="System.Reflection.BindingFlags")return Atom("flags","BindingFlags."+name);
                V baseValue=Read(member.Expression,f,depth+1);
                if(name=="Length" && baseValue.Kind=="array")return Atom("num",baseValue.Items.Length.ToString());
                if(name=="Name" && baseValue.Kind=="method")return Atom("str",baseValue.Member);
                if(name=="FieldType" && baseValue.Kind=="field")return U("external field type "+baseValue.Text);
                VariableDeclaratorSyntax fd;
                if(fields.TryGetValue(TypeName(owner,e)+"."+name,out fd) && fd.Initializer!=null &&
                    ((FieldDeclarationSyntax)fd.Parent.Parent).Modifiers.Any(k=>k.IsKind(SyntaxKind.ReadOnlyKeyword)||k.IsKind(SyntaxKind.ConstKeyword)))
                    return Read(fd.Initializer.Value,f.Call(null,f.Path),depth+1);
                return U(S(e));
            }
            if(e is AnonymousFunctionExpressionSyntax)return new V("lambda","delegate"){Body=e,Closure=f};
            var obj=e as ObjectCreationExpressionSyntax;
            if(obj!=null)
            {
                string type=TypeName(S(obj.Type),obj);
                if(type=="HarmonyLib.Harmony")return Atom("h","Harmony");
                if(type!="HarmonyLib.HarmonyMethod")return U(S(e));
                var args=obj.ArgumentList.Arguments.Select(x=>Read(x.Expression,f,depth+1)).ToArray();
                V q=args.Length==1?args[0]:args.Length==2 || args.Length==3?Method("HarmonyMethod",args[0],args[1],args.Length==3?args[2]:null,""):U(S(e));
                if(q.Kind!="method")return U("handler "+q);
                V h=q.Copy(); h.Kind="handler"; h.Priority="default";
                if(obj.Initializer!=null)
                {
                    foreach(var x in obj.Initializer.Expressions)
                    {
                        var set=x as AssignmentExpressionSyntax;
                        if(set==null || S(set.Left)!="priority")return U("unsupported handler initializer "+S(x));
                        h.Priority=S(set.Right);
                    }
                }
                return h;
            }
            var call=e as InvocationExpressionSyntax;
            if(call!=null)
            {
                var ma=call.Expression as MemberAccessExpressionSyntax;
                string name=Name(call), receiver=ma==null?"":S(ma.Expression);
                var args=call.ArgumentList.Arguments;
                if(name=="GetType" && (ma==null || ma.Expression is ThisExpressionSyntax) && args.Count==0)
                    return new V("type",Owner(e)){Open=sealedTypes.Contains(Owner(e))?null:"runtime GetType() of "+Owner(e)};
                if((receiver=="string" || receiver=="System.String") && name=="IsNullOrEmpty" && args.Count==1)
                {
                    V v=Read(args[0].Expression,f,depth+1);
                    if(v.Kind=="null" || v.Kind=="str")return Atom("bool",v.Kind=="null" || v.Text.Length==0?"true":"false");
                }
                if(ma!=null && name=="GetType" && args.Count==1 && ma.Expression is MemberAccessExpressionSyntax)
                {
                    var assembly=(MemberAccessExpressionSyntax)ma.Expression;
                    if(assembly.Name.Identifier.ValueText=="Assembly")
                    {
                        V x=Read(assembly.Expression,f,depth+1), y=Read(args[0].Expression,f,depth+1);
                        if(x.Kind=="type" && y.Kind=="str")return Atom("type","assembly("+x+"):"+y);
                    }
                }
                bool at=TypeName(receiver,e)=="HarmonyLib.AccessTools";
                if(at && args.Count>0)
                {
                    if(args.Any(x=>x.NameColon!=null))return U("named reflection overload "+S(call));
                    V owner=Read(args[0].Expression,f,depth+1);
                    if(name=="EnumeratorMoveNext" && args.Count==1)
                    {
                        if(owner.Kind!="method")return U(name+"("+owner+")");
                        V x=owner.Copy(); x.Text=name+"("+owner+")"; x.Api="EnumeratorMoveNext/"+x.Api; return x;
                    }
                    if(name=="Inner" && args.Count==2)
                    {
                        V inner=Read(args[1].Expression,f,depth+1);
                        if(owner.Kind=="type"&&inner.Kind=="str")return Atom("type",owner+"+"+inner);
                    }
                    if(name=="TypeByName"&&owner.Kind=="str")return new V("type",owner.Text){Open="loaded assemblies: TypeByName("+owner.Text+")"};
                    if(name=="Field" && args.Count==2 && owner.Kind=="type")
                    {
                        V k=Read(args[1].Expression,f,depth+1);
                        if(k.Kind=="str")return Atom("field",owner+"::"+k);
                    }
                    if(args.Count>=2 && args.Count<=3 && new[]{"Method","DeclaredMethod","PropertyGetter","PropertySetter",
                        "DeclaredPropertyGetter","DeclaredPropertySetter"}.Contains(name))
                    {
                        V memberName=Read(args[1].Expression,f,depth+1);
                        string prefix=name.EndsWith("Getter",StringComparison.Ordinal)?"get_":
                            name.EndsWith("Setter",StringComparison.Ordinal)?"set_":"";
                        if(prefix!="" && memberName.Kind=="str")memberName=Atom("str",prefix+memberName.Text);
                        V ts=args.Count==3?Read(args[2].Expression,f,depth+1):null;
                        return Method(name,owner,memberName,ts!=null && ts.Kind=="null"?null:ts,"");
                    }
                }
                if(ma!=null && name=="MakeByRefType" && args.Count==0)
                {
                    V v=Read(ma.Expression,f,depth+1); return v.Kind=="type"?Atom("type",v.Text+"&"):U(S(e));
                }
                if(ma!=null && name=="GetMethod" && args.Count>=1)
                {
                    if(args.Any(x=>x.NameColon!=null) || !new[]{1,2,3,5}.Contains(args.Count))return U("unsupported GetMethod overload "+S(call));
                    V owner=Read(ma.Expression,f,depth+1), method=Read(args[0].Expression,f,depth+1), ts=null;
                    var flags=new List<string>();
                    foreach(var x in args.Skip(1))
                    {
                        V v=Read(x.Expression,f,depth+1);
                        int pos=args.IndexOf(x);
                        if(v.Kind=="array" && (args.Count==2 || args.Count==3 && pos==1 || args.Count==5 && pos==3))ts=v;
                        else if(v.Kind=="flags" && pos==1 && (args.Count==2 || args.Count==5))flags.Add(v.Text);
                        else if(v.Kind!="null" || !(args.Count==5 && (pos==2 || pos==4) || args.Count==3 && pos==2))
                            return U("GetMethod option "+v);
                    }
                    return Method("GetMethod",owner,method,ts,string.Join(",",flags));
                }
                if(ma==null && f!=null && f.Env.ContainsKey(name) && f.Env[name].Kind=="lambda")
                {
                    V fn=f.Env[name]; var body=fn.Body as AnonymousFunctionExpressionSyntax;
                    var expression=body.Body as ExpressionSyntax;
                    if(expression!=null)return Read(expression,fn.Closure,depth+1);
                    var block=body.Body as BlockSyntax;
                    if(block!=null && block.Statements.Count==1 && block.Statements[0] is ReturnStatementSyntax)
                        return Read(((ReturnStatementSyntax)block.Statements[0]).Expression,fn.Closure,depth+1);
                    return U("delegate "+S(e));
                }
                var ms=Candidates(call,f,false);
                if(ms.Length>1)return U("ambiguous helper "+S(e));
                if(ms.Length==1 && new[]{"MethodInfo","MethodBase","Type","string","HarmonyMethod","Type[]","MethodInfo[]"}.Contains(Leaf(S(ms[0].ReturnType))))
                {
                    var ret=ms[0].Body.DescendantNodes(n=>!(n is AnonymousFunctionExpressionSyntax)).OfType<ReturnStatementSyntax>()
                        .Where(r=>r.Expression!=null && !r.Expression.IsKind(SyntaxKind.NullLiteralExpression)).ToArray();
                    if(ret.Length==0)return U("helper has no value: "+Id(ms[0]));
                    Frame inner=Bind(ms[0],call,f,f.Path,depth+1);
                    var available=new List<V>();
                    foreach(var r in ret)
                    {
                        if(r.Ancestors().TakeWhile(n=>n!=ms[0]).Any(n=>n is ForStatementSyntax || n is ForEachStatementSyntax || n is WhileStatementSyntax))
                            return U("open reflection return in "+Id(ms[0])+": "+S(r.Expression));
                        bool keep=true;
                        foreach(var t0 in r.Ancestors().TakeWhile(n=>n!=ms[0]).OfType<IfStatementSyntax>())
                        {
                            bool known;
                            if(LiteralBool(Read(t0.Condition,inner,depth+1),out known) && known!=Encloses(t0.Statement,r)){keep=false;break;}
                        }
                        if(keep)available.Add(Read(r.Expression,inner,depth+1));
                    }
                    var vs=available.ToArray();
                    if(vs.Length==0)return Atom("null","null");
                    if(vs.Any(v=>v.Kind=="?")||vs.Any(v=>v.Kind!=vs[0].Kind||v.Text!=vs[0].Text))
                        return U("return "+Id(ms[0])+": "+string.Join(" / ",vs.Select(v=>v.Text).Distinct()));
                    return vs[0];
                }
            }
            return U(S(e));
        }
        readonly HashSet<InvocationExpressionSyntax> broken=new HashSet<InvocationExpressionSyntax>();
        readonly HashSet<MethodDeclarationSyntax> active=new HashSet<MethodDeclarationSyntax>();
        readonly HashSet<string> localRegistrations=new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<string> invocations=new HashSet<string>(StringComparer.Ordinal);
        public readonly SortedSet<string> Edges=new SortedSet<string>(StringComparer.Ordinal);
        public readonly List<string> Simple=new List<string>();
        static bool Stops(StatementSyntax s)
        {
            var b=s as BlockSyntax; if(b!=null)return b.Statements.Count!=0 && Stops(b.Statements.Last());
            return s is ReturnStatementSyntax || s is ThrowStatementSyntax || s is ContinueStatementSyntax || s is BreakStatementSyntax;
        }
        sealed class Control { public SyntaxNode N; public bool Yes; }
        static Control[] Controls(InvocationExpressionSyntax c,MethodDeclarationSyntax m)
        {
            var result=new List<Control>();
            foreach(var n in c.Ancestors().TakeWhile(x=>x!=m).Reverse())
            {
                var block=n as BlockSyntax;
                if(block!=null)
                {
                    foreach(var s in block.Statements.TakeWhile(s=>s.Span.End<=c.SpanStart).OfType<IfStatementSyntax>())
                    {
                        if(Stops(s.Statement))result.Add(new Control{N=s.Condition,Yes=false});
                        if(s.Else!=null && Stops(s.Else.Statement))result.Add(new Control{N=s.Condition,Yes=true});
                    }
                }
                var test=n as IfStatementSyntax;
                if(test!=null && !Encloses(test.Condition,c))result.Add(new Control{N=test.Condition, Yes=Encloses(test.Statement,c)});
                var lazy=n as BinaryExpressionSyntax;
                if(lazy!=null && Encloses(lazy.Right,c) && (lazy.IsKind(SyntaxKind.LogicalAndExpression)||lazy.IsKind(SyntaxKind.LogicalOrExpression)))
                    result.Add(new Control{N=lazy.Left,Yes=lazy.IsKind(SyntaxKind.LogicalAndExpression)});
                var tern=n as ConditionalExpressionSyntax;
                if(tern!=null && !Encloses(tern.Condition,c))result.Add(new Control{N=tern.Condition,Yes=Encloses(tern.WhenTrue,c)});
                if(n is ForEachStatementSyntax || n is ForStatementSyntax || n is WhileStatementSyntax ||
                    n is DoStatementSyntax || n is SwitchSectionSyntax || n is CatchClauseSyntax)result.Add(new Control{N=n});
            }
            return result.ToArray();
        }
        void Walk(MethodDeclarationSyntax m,Frame f)
        {
            if(!active.Add(m)){Errors.Add("cyclic installer: "+f.Path);return;}
            var ps=points[m];
            for(int i=0;i<ps.Length;i++)
            {
                var c=ps[i];
                if(c.Ancestors().TakeWhile(x=>x!=m).OfType<AnonymousFunctionExpressionSyntax>().Any(x=>!StartupBody(x)))continue;
                var cs=Controls(c,m);
                Branch(c,f,cs,0,i+1,"");
            }
            active.Remove(m);
        }
        void Branch(InvocationExpressionSyntax c,Frame f,Control[] cs,int n,int order,string open)
        {
            try { Step(c,f,cs,n,order,open); }
            catch(Fork fork)
            {
                if(f.Choices.ContainsKey(fork.Key)){Errors.Add(Location(c)+" inconsistent branch "+fork.Key);return;}
                foreach(bool yes in new[]{true,false})
                {
                    var g=f.Copy(); g.Choices[fork.Key]=yes;
                    g.Conditions+=";"+(yes?"":"!")+fork.Key;
                    Branch(c,g,cs,n,order,open);
                }
            }
            catch(InvalidDataException ex)
            {
                if(physical.Contains(c))broken.Add(c);
                Errors.Add(Location(c)+" "+f.Path+" "+ex.Message);
            }
        }
        void Step(InvocationExpressionSyntax c,Frame f,Control[] cs,int n,int order,string open)
        {
            if(n<cs.Length)
            {
                var ctl=cs[n]; var expr=ctl.N as ExpressionSyntax;
                Frame g=f.Copy();
                if(expr!=null)
                {
                    bool b; string key=GuardKey(expr,f);
                    if((g.Choices.TryGetValue(key,out b)||LiteralBool(Read(expr,f,0),out b)) && b!=ctl.Yes)return;
                    g.Choices[key]=ctl.Yes; g.Conditions+=";"+(ctl.Yes?"":"!")+S(expr);
                    Branch(c,g,cs,n+1,order,open); return;
                }
                var each=ctl.N as ForEachStatementSyntax; var loop=ctl.N as ForStatementSyntax;
                V xs=null; string iterator="";
                if(each!=null){iterator=each.Identifier.ValueText; xs=Read(each.Expression,f,0);}
                if(loop!=null)
                {
                    var cmp=loop.Condition as BinaryExpressionSyntax;
                    if(loop.Declaration!=null && loop.Declaration.Variables.Count==1 && cmp!=null &&
                        (cmp.IsKind(SyntaxKind.LessThanExpression)||cmp.IsKind(SyntaxKind.LessThanOrEqualExpression)))
                    {
                        var d=loop.Declaration.Variables[0]; iterator=d.Identifier.ValueText;
                        if(d.Initializer!=null && S(cmp.Left)==iterator &&
                            loop.Incrementors.Count==1 && (S(loop.Incrementors[0])==iterator+"++" || S(loop.Incrementors[0])=="++"+iterator))
                        {
                            V bound=Read(cmp.Right,f,0),start=Read(d.Initializer.Value,f,0); int last,first;
                            if(bound.Kind=="num" && start.Kind=="num" && int.TryParse(bound.Text,out last) &&
                                int.TryParse(start.Text,out first) && first>=0 && last>=first && last<=4096)
                                xs=Arr(Enumerable.Range(first,last-first+(cmp.IsKind(SyntaxKind.LessThanOrEqualExpression)?1:0)).Select(x=>Atom("num",x.ToString())));
                        }
                    }
                }
                if(loop!=null || each!=null)
                {
                    string label=each!=null?S(each.Expression):S(loop.Condition);
                    if(xs!=null && xs.Kind=="array")
                    {
                        var body=each!=null?each.Statement:loop.Statement;
                        if(body.DescendantNodesAndSelf(node=>!(node is AnonymousFunctionExpressionSyntax)).Any(x=>x is BreakStatementSyntax ||
                            x is GotoStatementSyntax || x is ReturnStatementSyntax))open+=";early loop exit "+label;
                        for(int j=0;j<xs.Items.Length;j++)
                        {
                            Frame h=g.Copy(); h.Env[iterator]=xs.Items[j]; h.Conditions+=";"+iterator+"["+j+"]="+xs.Items[j];
                            Branch(c,h,cs,n+1,order,open);
                        }
                    }
                    else
                    {
                        g.Env[iterator]=U("open iteration "+label);
                        Branch(c,g,cs,n+1,order,open+";open iteration "+label);
                    }
                    return;
                }
                if(ctl.N is CatchClauseSyntax)g.Conditions+=";catch("+S(((CatchClauseSyntax)ctl.N).Declaration)+")";
                else if(ctl.N is SwitchSectionSyntax)
                {
                    var section=(SwitchSectionSyntax)ctl.N; var sw=(SwitchStatementSyntax)section.Parent;
                    g.Conditions+=";switch("+S(sw.Expression)+"):"+string.Join(",",section.Labels.Select(S));
                    V value=Read(sw.Expression,f,0);
                    if(new[]{"num","str","bool","null"}.Contains(value.Kind))
                    {
                        var labels=sw.Sections.SelectMany(s=>s.Labels.OfType<CaseSwitchLabelSyntax>()).ToArray();
                        var vs=labels.Select(l=>Read(l.Value,f,0)).ToArray();
                        if(vs.All(v=>v.Kind!="?"))
                        {
                            int hit=Array.FindIndex(vs,v=>v.Kind==value.Kind && v.Text==value.Text);
                            if(hit>=0 && !section.Labels.Contains(labels[hit]) ||
                                hit<0 && !section.Labels.Any(l=>l.IsKind(SyntaxKind.DefaultSwitchLabel)))return;
                        }
                    }
                }
                else open+=";open "+ctl.N.Kind();
                Branch(c,g,cs,n+1,order,open); return;
            }
            if(physical.Contains(c)){Emit(c,f,order,open);return;}
            var ms=Candidates(c,f,true);
            if(ms.Length>1)throw new InvalidDataException("ambiguous installer "+S(c.Expression));
            if(ms.Length==0)return; // Unreached physical sites are accounted for, not promoted to roots.
            string child=f.Path+"/"+order+":"+Id(ms[0]);
            var inner=Bind(ms[0],c,f,child,0);
            foreach(var p in ms[0].ParameterList.Parameters.Where(p=>TypeName(S(p.Type),p)=="HarmonyLib.Harmony"))
            {
                V v=inner.Env[p.Identifier.ValueText];
                if(v.Kind!="h"){Errors.Add(Location(c)+" unbound Harmony receiver "+p.Identifier+"="+v);return;}
            }
            if(open!="")inner.Conditions+=";OPEN("+open+")";
            string bindings=string.Join(",",ms[0].ParameterList.Parameters.Select(p=>{
                V value=inner.Env[p.Identifier.ValueText];
                return p.Identifier.ValueText+"="+value.Kind+":"+(value.Kind=="lambda"?S(value.Body):value.Text);
            }));
            Edges.Add(Key(child,inner.Conditions,bindings));
            if(inner.Env.Values.All(v=>v.Kind!="?" && v.Open==null) &&
                !invocations.Add(Key(f.Path,files[ms[0].SyntaxTree],Sig(ms[0]),inner.Conditions,bindings)))
                Errors.Add(Location(c)+" duplicate installer edge "+Id(ms[0])+" ("+bindings+")");
            Walk(ms[0],inner);
        }
        bool Abi(MethodDeclarationSyntax m,int role)
        {
            if(!m.Modifiers.Any(SyntaxKind.StaticKeyword) || m.TypeParameterList!=null)return false;
            string ret=TypeText(m.ReturnType,m); var ps=m.ParameterList.Parameters;
            if(role==3 || role==5)
            {
                if(ps.Any(p=>p.Modifiers.Count!=0))return false;
                var args=ps.Select(p=>TypeText(p.Type,p)).ToArray();
                if(role==5)return ret=="System.Void" && (args.SequenceEqual(new[]{"MonoMod.Cil.ILContext"}) ||
                    args.SequenceEqual(new[]{"MonoMod.Cil.ILContext","System.Reflection.MethodBase"}));
                const string seq="System.Collections.Generic.IEnumerable<HarmonyLib.CodeInstruction>";
                return ret==seq && args.Count(x=>x==seq)==1 && args.Distinct().Count()==args.Length &&
                    args.All(x=>x==seq || x=="System.Reflection.Emit.ILGenerator" || x=="System.Reflection.MethodBase" || x=="System.Reflection.MethodInfo");
            }
            if(role==1)return ret=="System.Void" || ret=="System.Boolean";
            if(role==4)return ret=="System.Void" || ret=="System.Exception";
            return true; // Postfixes can pass through the original return; the full source signature is still pinned.
        }
        MethodDeclarationSyntax[] Declarations(V q)
        {
            List<MethodDeclarationSyntax> all;
            if(!methods.TryGetValue(q.Member,out all))return new MethodDeclarationSyntax[0];
            var matches=all.Where(m=>Owner(m)==q.Type && m.TypeParameterList==null);
            if(q.Args!=null)matches=matches.Where(m=>m.ParameterList.Parameters.Select(p=>TypeText(p.Type,p)+
                (p.Modifiers.Any(SyntaxKind.RefKeyword)||p.Modifiers.Any(SyntaxKind.OutKeyword)?"&":"")).SequenceEqual(q.Args));
            if(q.Api=="GetMethod")
            {
                string flags=q.Flags??""; bool pub=flags=="" || flags.Contains("BindingFlags.Public"), priv=flags.Contains("BindingFlags.NonPublic");
                bool st=flags=="" || flags.Contains("BindingFlags.Static"), inst=flags=="" || flags.Contains("BindingFlags.Instance");
                matches=matches.Where(m=>(m.Modifiers.Any(SyntaxKind.PublicKeyword)?pub:priv) && (m.Modifiers.Any(SyntaxKind.StaticKeyword)?st:inst));
            }
            return matches.ToArray();
        }
        static string Key(params string[] cells)
        {
            return string.Join("\t",cells.Select(s=>s.Replace("\\","\\\\").Replace("\t","\\t").Replace("\r","\\r").Replace("\n","\\n")));
        }
        void Emit(InvocationExpressionSyntax c,Frame f,int order,string open)
        {
            var args=c.ArgumentList.Arguments; V[] slots=new V[6]; string expression="";
            for(int i=0;i<args.Count;i++)
            {
                int j=ArgPosition(args[i],i,Parameters);
                if(j<0 || j>=slots.Length || slots[j]!=null)throw new InvalidDataException("invalid Harmony slot "+S(args[i]));
                slots[j]=Read(args[i].Expression,f,0);
                if(j==0)expression=S(args[i].Expression);
            }
            visited.Add(c); Instances++;
            var failures=new List<string>();
            var reflection=new List<string>(); // Only these three observations are eligible; handler/ABI/etc. remain fatal.
            if(open!="" || f.Conditions.Contains(";OPEN("))reflection.Add("non-finite loop "+(open!=""?open:f.Conditions.Substring(f.Conditions.LastIndexOf(";OPEN(",StringComparison.Ordinal))));
            V target=slots[0]??U("missing original");
            string targetKey=target.Kind=="method"?target.Text:"UNRESOLVED{"+target.Text+"}";
            string targetSignature="UNRESOLVED";
            var receiver=((MemberAccessExpressionSyntax)c.Expression).Expression;
            V instance=Read(receiver,f,0);
            if(instance.Kind!="h")
            {
                // Two delayed installers store the Harmony in a typed field. A
                // matching variable name alone is never evidence of its type.
                VariableDeclaratorSyntax fd;
                bool shared=receiver is IdentifierNameSyntax && !f.Env.ContainsKey(S(receiver)) &&
                    fields.TryGetValue(Owner(c)+"."+S(receiver),out fd) &&
                    TypeText(((VariableDeclarationSyntax)fd.Parent).Type,fd)=="HarmonyLib.Harmony";
                if(!shared)failures.Add("unclassified receiver "+S(receiver)+"="+instance);
            }
            if(target.Open!=null)reflection.Add("open original type "+target.Open);
            if(target.Kind!="method")reflection.Add("unresolved original "+target);
            else if(types.Contains(target.Type))
            {
                var ms=Declarations(target);
                if(ms.Length!=1)failures.Add("original "+target+" matches="+ms.Length);
                else targetSignature=target.Api.StartsWith("EnumeratorMoveNext/",StringComparison.Ordinal)?
                    "iterator MoveNext of factory "+Sig(ms[0]):Sig(ms[0]);
            }
            else
            {
                targetSignature=target.Args==null?"external:name-only":"external:parameter-selector";
                if(target.Args==null)ext.Add(target.Text);
            }
            // Validate the handler even if the original cannot be closed (e.g. the Ark iterator).
            string guards=f.Conditions==""?"always":f.Conditions.Substring(1);
            failures.AddRange(reflection);
            bool closedOriginal=failures.Count==0;
            bool any=false;
            for(int i=1;i<slots.Length;i++)
            {
                V h=slots[i]; if(h==null || h.Kind=="null")continue;
                any=true; RoleCounts[i]++; int before=failures.Count;
                string handler="?",priority="?", shortName="?";
                if(h.Open!=null)failures.Add("open "+Parameters[i]+" declaring type "+h.Open);
                if(h.Kind!="handler")failures.Add("unresolved "+Parameters[i]+" "+h);
                else
                {
                    var ms=Declarations(h);
                    if(ms.Length!=1)failures.Add(Parameters[i]+" "+h+" matches="+ms.Length);
                    else
                    {
                        var m=ms[0];handler=Sig(m);shortName=Id(m);
                        if(!Abi(m,i))failures.Add("invalid "+Parameters[i]+" ABI: "+handler);
                        priority=h.Priority;
                        var attrs=m.AttributeLists.SelectMany(l=>l.Attributes).Where(a=>new[]{"HarmonyPriority","HarmonyPriorityAttribute",
                            "HarmonyBefore","HarmonyAfter","HarmonyBeforeAttribute","HarmonyAfterAttribute"}.Contains(Leaf(S(a.Name)))).Select(S).ToArray();
                        if(attrs.Length!=0)priority+=";"+string.Join(",",attrs);
                    }
                }
                string suffix=Key(files[c.SyntaxTree],Sig(f.M),guards,expression,targetKey,targetSignature,
                    Parameters[i],h.Text,handler,priority);
                Rows.Add(f.Path+"#"+order+"\t"+suffix);
                if(target.Kind=="method" && handler!="?" &&
                    !localRegistrations.Add(Key(f.Path,guards,targetKey,Parameters[i],handler)))
                    failures.Add("duplicate "+target+" "+Parameters[i]+" "+shortName);
                if(closedOriginal && failures.Count==before)SourceClosedRows++;
                Simple.Add(target.Text+"|"+Parameters[i]+"|"+shortName);
            }
            if(!any)failures.Add("no non-null handler");
            if(failures.Count!=0)
            {
                broken.Add(c);
                foreach(string s in failures)
                {
                    string reason=f.Path+"#"+order+" "+s, report=Location(c)+" "+reason;
                    Errors.Add(report);
                    if(reflection.Contains(s))RecordReflection(c,reason,report);
                }
            }
        }
    }
    // The oracle for these fixtures is handwritten, not produced by any scan.
    // Pairing is by the same induction variable; a Cartesian product would fail
    // the positive fixture, even if it happened to reject every mutation.
    static int ContractControls()
    {
        const string fixture=@"using System; using System.Collections.Generic; using HarmonyLib; using Q=F.Native; namespace F {
          class Native { public void Hit(int amount){} public void Hit(string amount){} public void End(int amount){} }
          class H {
            static void Start(){ var h=new Harmony(""fixture""); Install(h,typeof(H)); }
            static void Install(Harmony h,Type self){
              string[] names={""Hit"",""End""}; string[] handlers={""A"",""B""};
              for(int i=0;i<names.Length;i++) Register(h,self,names[i],handlers[i],true);
              h.Patch(AccessTools.Method(typeof(Q),""End"",new[]{typeof(int)}),prefix:new HarmonyMethod(self,""A""));
              h.Patch(AccessTools.Method(typeof(Q),""Hit"",new[]{typeof(int)}),
                postfix:new HarmonyMethod(self,""B""),transpiler:new HarmonyMethod(self,""T""),
                finalizer:new HarmonyMethod(self,""Finally""),ilmanipulator:new HarmonyMethod(self,""IL""));
            }
            static void Register(Harmony h,Type self,string target,string handler,bool on){
              var m=AccessTools.Method(typeof(Q),target,new[]{typeof(int)});
              h.Patch(m,prefix:on?new HarmonyMethod(self,handler):null);
            }
            static void A(){} static void B(){}
            static IEnumerable<CodeInstruction> T(IEnumerable<CodeInstruction> body){return body;}
            static Exception Finally(Exception __exception){return __exception;}
            static void IL(MonoMod.Cil.ILContext il){}
          }}";
        string hit="Method:F.Native::Hit(System.Int32)|",end="Method:F.Native::End(System.Int32)|";
        var expected=new[]{hit+"prefix|F.H.A",end+"prefix|F.H.B",end+"prefix|F.H.A",hit+"postfix|F.H.B",
            hit+"transpiler|F.H.T",hit+"finalizer|F.H.Finally",hit+"ilmanipulator|F.H.IL"}.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        var mutations=new[]{
            new[]{"equal-count target swap","\"Hit\",\"End\"","\"End\",\"Hit\""},
            new[]{"equal-count role swap","postfix:new HarmonyMethod(self,\"B\")","prefix:new HarmonyMethod(self,\"B\")"},
            new[]{"missing edge","Register(h,self,names[i],handlers[i],true);","{}"},
            new[]{"duplicate edge","Register(h,self,names[i],handlers[i],true);","{ Register(h,self,names[i],handlers[i],true); Register(h,self,names[i],handlers[i],true); }"},
            new[]{"wrong existing overload","typeof(Q),\"Hit\",new[]{typeof(int)}","typeof(Q),\"Hit\",new[]{typeof(string)}"},
            new[]{"dropped fifth role","ilmanipulator:new HarmonyMethod(self,\"IL\")","ilmanipulator:null"},
            new[]{"invalid transpiler ABI","IEnumerable<CodeInstruction> T(IEnumerable<CodeInstruction> body){return body;}","object T(IEnumerable<CodeInstruction> body){return body;}"},
            new[]{"ambiguous original selector","typeof(Q),\"Hit\",new[]{typeof(int)}","typeof(Q),\"Hit\""},
            new[]{"ambiguous handler","static void B(){}","static void B(){} static void B(int n){}"},
            new[]{"invalid transpiler ABI input","T(IEnumerable<CodeInstruction> body){return body;}","T(IEnumerable<string> body){return null;}"},
            new[]{"wrong ILManipulator ABI","IL(MonoMod.Cil.ILContext il)","IL(string il)"},
            new[]{"nonstatic handler","static void B(){}","void B(){}"},
            new[]{"mutated paired array", "for(int i=0;i<names.Length;i++)", "handlers[0]=\"B\"; for(int i=0;i<names.Length;i++)"},
            new[]{"foreign receiver","h.Patch(m,prefix:on?", "other.Patch(m,prefix:on?"},
            new[]{"inactive branch","handlers[i],true);","handlers[i],false);"},
        };
        string[] golden=null; int[] goodRoles=null;
        for(int i=-1;i<mutations.Length;i++)
        {
            string input=i<0?fixture:fixture.Replace(mutations[i][1],mutations[i][2]);
            if(i==1)input=input.Replace("prefix:new HarmonyMethod(self,\"A\")","postfix:new HarmonyMethod(self,\"A\")");
            Require(i<0 || input!=fixture,"no mutation applied");
            var roots=new Dictionary<string,CompilationUnitSyntax>{{"Gameplay/Fixture.cs",Parse("Gameplay/Fixture.cs",input)}};
            var model=new Wiring(roots,new[]{"F.H.Start"});
            bool keys=model.Simple.OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(expected);
            bool pass=keys && model.Errors.Count==0;
            if(i<0)
            {
                Require(pass,"positive contract fixture: "+string.Join("; ",model.Errors)+" keys="+string.Join("; ",model.Simple));
                golden=model.Rows.ToArray(); goodRoles=(int[])model.RoleCounts.Clone();
                Console.WriteLine("POSITIVE fixture: 7 handwritten contracts, 5 roles, paired loop + alias + helper");
            }
            else
            {
                bool delta=!model.Rows.SequenceEqual(golden,StringComparer.Ordinal);
                Require(!pass && (delta || model.Errors.Count>0),"mutation escaped: "+mutations[i][0]);
                if(i==3)Require(model.Errors.Any(x=>x.Contains("duplicate installer edge")),"wrong duplicate-edge rejection reason");
                if(i==0 || i==1)Require(model.RoleCounts.SequenceEqual(goodRoles) && delta,
                    "swap must preserve the complete role histogram");
                if(mutations[i][0].Contains("transpiler ABI"))Require(model.Errors.Any(x=>x.Contains("invalid transpiler ABI")),"wrong transpiler rejection reason");
                Console.WriteLine("NEGATIVE REJECT {0}: rows={1}, keyDelta={2}, anomalies={3}",
                    mutations[i][0],model.Rows.Count,delta,model.Errors.Count);
            }
        }
        return mutations.Length;
    }
    // Separately transcribed from the reviewed call sites; this cross-check is
    // deliberately not derived by running Wiring against the candidate.
    static int SelectedProductionOracle(Wiring w)
    {
        const string plugin="EtgMultiplayer.EtgMultiplayerPlugin";
        var keys=w.Rows.Select(row=>row.Split('\t')).ToArray();
        string[] finders={"Hanging","Trap","CrushDoor","AlarmMushroom","InvisibleBridge",
            "GungeonEgg","FlamePipe","Brazier","MineCartSwitch","Column"};
        int checkedRows=0;
        foreach(string k in finders)
        {
            string target="Method:"+plugin+"::Find"+k+"(*)", h=plugin+".FindSleeping"+k+"Postfix(";
            if(keys.Count(x=>x[5]==target && x[7]=="postfix" && x[9].Contains(" "+h))!=1)w.Errors.Add("oracle: sleeping finder pair "+k);
            checkedRows++;
        }
        foreach(string arg in new[]{"CollisionData","Vector2"})
            foreach(string role in new[]{"prefix","finalizer"})
            {
                string target="Method:GoopModifier::SpawnCollisionGoop("+arg+")";
                string h=plugin+".GunGoopScope."+(role=="prefix"?"Modifier(":"End(");
                if(keys.Count(x=>x[5]==target && x[7]==role && x[9].Contains(" "+h))!=1)w.Errors.Add("oracle: correlated Goop overload "+arg+" "+role);
                checkedRows++;
            }
        if(keys.Count(x=>
            x[4]=="arkClockhairMoveNext" && x[7]=="ilmanipulator" &&
            x[9]=="static System.Void "+plugin+".CultistArkHandleClockhairILManipulator(MonoMod.Cil.ILContext il)")!=1)
            w.Errors.Add("oracle: Ark ILManipulator binding/ABI");
        if(keys.Count(x=>
            x[5]=="Method:PlayerItem::Use(PlayerController,System.Single&)" && x[7]=="prefix" &&
            x[9].Contains(" "+plugin+".SupplyDropAdmission.Prefix(") && x[10]=="Priority.Last")!=1)
            w.Errors.Add("oracle: by-ref PlayerItem.Use / SupplyDropAdmission priority");
        return checkedRows+2;
    }
    static void SwapProductionFinders(Dictionary<string,CompilationUnitSyntax> baseline,Wiring expected)
    {
        const string file="World/EtgMultiplayerMasterySceneHooks.cs";
        var root=baseline[file];
        var names=new Dictionary<string,string>{
            {"FindSleepingHangingPostfix","FindSleepingTrapPostfix"},
            {"FindSleepingTrapPostfix","FindSleepingHangingPostfix"}};
        var literals=root.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(c=>c.Expression.ToString()==Finder && c.ArgumentList.Arguments.Count==4)
            .Select(c=>c.ArgumentList.Arguments[3].Expression).OfType<LiteralExpressionSyntax>()
            .Where(l=>names.ContainsKey(l.Token.ValueText)).ToArray();
        Require(literals.Length==2 && literals.Select(l=>l.Token.ValueText).Distinct().Count()==2,"production swap operands");
        var changed=root.ReplaceNodes(literals,(oldNode,newNode)=>SyntaxFactory.LiteralExpression(
            SyntaxKind.StringLiteralExpression,SyntaxFactory.Literal(names[oldNode.Token.ValueText])).WithTriviaFrom(oldNode));
        var mutant=new Dictionary<string,CompilationUnitSyntax>(baseline,StringComparer.Ordinal);
        mutant[file]=Parse(file,changed.ToFullString());
        var model=new Wiring(mutant,Gates);
        var missing=Difference(expected.Rows,model.Rows); var extra=Difference(model.Rows,expected.Rows);
        int before=model.Errors.Count;
        SelectedProductionOracle(model);
        Require(model.SiteCount==expected.SiteCount && model.RoleCounts.SequenceEqual(expected.RoleCounts) &&
            missing.Length==2 && extra.Length==2 &&
            missing.Concat(extra).All(r=>r.Contains(".PatchSleepingEnvFinder#")) &&
            model.Errors.Count-before==2,"full-source swap was not rejected for precisely its two changed bindings");
        Console.WriteLine("NEGATIVE PRODUCTION REJECT Mastery paired postfix swap: physical sites and all five role counts identical; missing=2 extra=2 independentAnchorFailures=2 (not rejected merely because the baseline is open)");
    }
    static string[] Difference(IEnumerable<string> first,IEnumerable<string> second)
    {
        var remaining=second.GroupBy(x=>x,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.Ordinal);
        var result=new List<string>();
        foreach(string x in first){int n; if(remaining.TryGetValue(x,out n) && n>0)remaining[x]=n-1;else result.Add(x);}
        return result.ToArray();
    }
    // #2815 R2: reviewed source exceptions at b57e3718231dd762876c1db361d9f23c96f45a0c.
    // Identity is case-sensitive: src-relative path, qualified declaration, 1-based .Patch
    // ordinal within that declaration, and all non-trivia invocation tokens. Lines are for
    // humans only. The readable oracle binds sorted distinct path/ordinal/reason strings;
    // uncalled sites instead bind all non-trivia enclosing-method tokens, since there
    // are no expanded rows or diagnostics of selector bindings to compare for them.
    static string AuditRow(string file,string method,int ordinal,string call,string proof)
    {
        return string.Join("\t",new[]{file,method,".Patch#"+ordinal,call,proof});
    }
    // Independent, reviewable exception contract. Compact paths expand to qualified
    // installer edges; final # indexes the expanded call, not the physical Patch ordinal.
    const string PluginScope = "EtgMultiplayer.EtgMultiplayerPlugin.";
    static string Route(string shortPath) { return PluginScope + shortPath.Replace(":", ":"+PluginScope); }
    // One physical Wheel site, reached immediately from the menu and once via
    // the next-frame retry. Audited source intent, not an assertion about a loaded plugin.
    const string WheelFile="Gameplay/ItemsAndOther/Weapons/EtgMultiplayerPersonalGunSelect.cs";
    const string WheelStartup=@"TryInstallStartupHook(""WeaponWheelSelect"", delegate {
                if (!TryInstallWeaponWheelGuard(harmony))
                    StartCoroutine(RetryWeaponWheelAfterStartup(harmony));
            });";
    const string WheelOptionalMethods=@"
        private System.Collections.IEnumerator RetryWeaponWheelAfterStartup(Harmony harmony)
        {
            yield return null;
            TryInstallStartupHook(""WeaponWheelSelect (late)"", delegate { TryInstallWeaponWheelGuard(harmony); });
        }
        private const string WeaponWheelGuid = ""morphious86.etg.radialgunselect"";
        private static bool TryInstallWeaponWheelGuard(Harmony harmony)
        {
            BepInEx.PluginInfo info;
            if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(WeaponWheelGuid, out info)
                || info == null || info.Instance == null) return false;
            if (info.Metadata == null || info.Metadata.GUID != WeaponWheelGuid
                || info.Metadata.Version != new Version(1, 1, 0)) return true;
            Assembly assembly = info.Instance.GetType().Assembly;
            AssemblyName name = assembly.GetName();
            if (name.Name != ""RadialGunSelect"" || name.Version != new Version(1, 0, 0, 0)) return true;
            Type owner = assembly.GetType(""RadialGunSelect.HooksManager"", false, false);
            if (owner == null || owner.Assembly != assembly) return true;
            MethodInfo target = UniqueWeaponWheelFactory(owner.GetMethods(
                BindingFlags.DeclaredOnly | BindingFlags.NonPublic | BindingFlags.Static));
            if (target != null)
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""WeaponWheelFactoryPrefix""));
            return true;
        }
        private static bool ExactWheelParameter(ParameterInfo p, Type expected)
        {
            return p.ParameterType == expected && !p.IsIn && !p.IsOut && !p.IsOptional
                && p.GetRequiredCustomModifiers().Length == 0 && p.GetOptionalCustomModifiers().Length == 0;
        }
        private static MethodInfo UniqueWeaponWheelFactory(MethodInfo[] methods)
        {
            MethodInfo target = null;
            Type[] args = { typeof(Func<GameUIRoot, PlayerController, int, System.Collections.IEnumerator>),
                typeof(GameUIRoot), typeof(PlayerController), typeof(int) };
            foreach (MethodInfo method in methods)
            {
                if (method.Name != ""HandleMetalGearGunSelect"" || !method.IsStatic || !method.IsPrivate
                    || method.IsGenericMethod || method.ContainsGenericParameters
                    || method.CallingConvention != CallingConventions.Standard
                    || !ExactWheelParameter(method.ReturnParameter, typeof(System.Collections.IEnumerator))) continue;
                ParameterInfo[] p = method.GetParameters();
                if (p.Length != args.Length || !ExactWheelParameter(p[0], args[0]) || !ExactWheelParameter(p[1], args[1])
                    || !ExactWheelParameter(p[2], args[2]) || !ExactWheelParameter(p[3], args[3])) continue;
                if (target != null) return null;
                target = method;
            }
            return target;
        }
        private static bool WeaponWheelFactoryPrefix(Func<GameUIRoot, PlayerController, int, System.Collections.IEnumerator> __0,
            GameUIRoot __1, PlayerController __2, int __3, ref System.Collections.IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            __result = __0(__1, __2, __3);
            return false;
        }
";
    static string WheelTokens(SyntaxNode node) { return string.Join(" ",node.DescendantTokens().Select(t=>t.Text)); }
    static string WheelPolicyKey(CompilationUnitSyntax root)
    {
        var methods=root.DescendantNodes().OfType<MethodDeclarationSyntax>().ToArray();
        var fields=root.DescendantNodes().OfType<FieldDeclarationSyntax>()
            .Where(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText=="WeaponWheelGuid")).ToArray();
        var startup=methods.Where(m=>m.Identifier.ValueText=="InstallPersonalGunSelectHooks" && m.Body!=null).ToArray();
        if(fields.Length!=1 || startup.Length!=1 || startup[0].Body.Statements.Count<1)return "wheel policy missing/ambiguous";
        var lines=root.Usings.Select(WheelTokens).OrderBy(x=>x,StringComparer.Ordinal)
            .Concat(startup[0].Ancestors().OfType<NamespaceDeclarationSyntax>()
                .SelectMany(n=>n.Usings.Select(WheelTokens))).ToList();
        lines.Add(WheelTokens(startup[0].Body.Statements.Last()));
        lines.Add(WheelTokens(fields[0]));
        foreach(string id in new[]{"RetryWeaponWheelAfterStartup","TryInstallWeaponWheelGuard","ExactWheelParameter",
            "UniqueWeaponWheelFactory","WeaponWheelFactoryPrefix"})
        {
            var matches=methods.Where(m=>m.Identifier.ValueText==id).ToArray();
            if(matches.Length!=1)return "wheel policy missing/ambiguous: "+id;
            lines.Add(WheelTokens(matches[0]));
        }
        return string.Join("\n",lines);
    }
    static string ReviewedWheelPolicy()
    {
        return WheelPolicyKey(Parse("ReviewedWheel.cs",
            "using System; using System.Collections.Generic; using System.Reflection; using HarmonyLib; using UnityEngine; "+
            "namespace EtgMultiplayer { partial class EtgMultiplayerPlugin { private void InstallPersonalGunSelectHooks(Harmony harmony) {"+
            WheelStartup+"}"+WheelOptionalMethods+"}}"));
    }
    static string Evidence(string site)
    {
        var rows=new List<string>();
        Action<string,string[]> add=(p,why)=>rows.AddRange(why.Select(x=>Route(p)+" "+x));
        const string awake="Awake/", combat=awake+"6:InstallStartupCombatHooks/", room=awake+"7:InstallStartupRoomInteractionHooks/",
            pres=awake+"8:InstallStartupPresentationHooks/", pickup=awake+"9:InstallStartupRulesAndPickupHooks/19:InstallPickupHooks",
            life=awake+"10:InstallStartupProgressAndLifecycleHooks/", timer="AllocFrameBegin/1:AllocRecorderFrameBegin/1:InstallAllocRecorderProbes/1:InstallAllocMethodTimers/",
            npc=room+"5:InstallNpcInteractionHooks/8:InstallNpcPersonalRewardHooks",nf="non-finite loop ;open iteration ",
            u="unresolved original ", typ="open original type loaded assemblies: TypeByName(",
            methods="BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic", declared=methods+"|BindingFlags.DeclaredOnly";
        switch(site) {
        case "TryPatchTimer:1":
            foreach(var x in new[]{"5|Update","6|LateUpdate"}) {var a=x.Split('|');add(timer+a[0]+":TryPatchTimer#1",new[]{"non-finite loop ;OPEN(;open iteration types);!method==null;!method.ReturnType!=typeof(void);!method.ContainsGenericParameters",u+"DeclaredMethod(open iteration types,"+a[1]+",[])"});}break;
        case "PatchOptionalBossMusicHook:1":
            foreach(var x in new[]{"6|LichDeathController","7|MegalichIntroDoer","8|MegalichDeathController","9|InfinilichIntroDoer"}){var a=x.Split('|');add(room+"1:InstallNetworkRoomHooks/9:InstallBossMusicHooks/"+a[0]+":PatchOptionalBossMusicHook#1",new[]{typ+a[1]+")"});}break;
        case "PatchCalls:1":
            foreach(var item in new[]{4,5})foreach(var scope in new[]{1,2})
                add(combat+"2:InstallProjectileHooks/4:InstallNativeCombatOwnerHooks/"+item+":DirectItemDamage.Install/"+scope+":DirectItemDamage.PatchCalls#1",new[]{nf+"AccessTools.GetDeclaredMethods(type);open iteration PatchProcessor.GetOriginalInstructions(method)",u+"open iteration AccessTools.GetDeclaredMethods(type)"});break;
        case "InstallCultistSelectionHooks:9":add(life+"39:InstallCultistSelectionHooks#9",new[]{u+"open reflection return in EtgMultiplayer.EtgMultiplayerPlugin.FindArkHandleClockhairMoveNext: moveNext"});break;
        case "InstallPastSceneHooks:1":add(life+"33:InstallPastSceneHooks#2",new[]{"AgunimDeathController","BossFinalMarineDeathController","BossFinalRobotDeathController","BossFinalRogueDeathController","InfinilichDeathController","LichDeathController","MegalichDeathController"}.Select(n=>typ+n+")").ToArray());break;
        case "InstallPlayerInstantEffectDamageHooks:1":add(combat+"30:InstallPlayerInstantEffectDamageHooks#1",new[]{nf+"PatchProcessor.GetOriginalInstructions(moveNext)",u+"instruction.operand"});break;
        case "InstallPickupHooks:12":add(pickup+"#14",new[]{nf+"typeof(PickupObject).Assembly.GetTypes()",u+"GetMethod(open iteration typeof(PickupObject).Assembly.GetTypes(),Pickup,[PlayerController])"});break;
        case "InstallDrillRoomHooks:5":add(room+"26:InstallActiveItemHooks/6:InstallDrillRoomHooks#6",new[]{u+"Method(open reaching definition iterator=nested in typeof(PaydayDrillItem).GetNestedTypes(BindingFlags.NonPublic),MoveNext,)"});break;
        case "InstallBlankHooks:11":{var e="typeof(TableFlipItem).GetMethods("+declared+")";add(room+"25:InstallBlankHooks#11",new[]{nf+e,u+"open iteration "+e});break;}
        case "InstallDragunThunderAudio:1":add(pres+"20:InstallDragunThunderAudio#1",new[]{u+"open reaching definition entry=candidate in typeof(DraGunDeathController).GetMethods("+methods+")"});break;
        case "InstallMeduziAnimationHooks:1":add(pres+"15:InstallMeduziPresentationHooks/4:InstallMeduziAnimationHooks#1",new[]{typ+"UnityEngine.AnimationClip)"});break;
        case "InstallPlayerMeshHooks:4": case "InstallPlayerMeshHooks:5": case "InstallPlayerMeshHooks:6":{int n=Int32.Parse(site.Split(':')[1]);add(combat+"6:InstallPlayerMeshHooks#"+n,new[]{nf+"i<beamTypes.Count",u+"DeclaredMethod(index CollectConcreteBeamControllerTypes()[open iteration i<beamTypes.Count],"+new[]{"Start","DestroyBeam","OnDestroy"}[n-4]+",)"});break;}
        case "InstallShadowPlayerHooks:11":add(life+"41:InstallShadowPlayerHooks#11",new[]{nf+"c<beamControllers.Count"}.Concat(new[]{"FrameUpdate","HandleBeamFrame","LateUpdatePosition","Update"}.Select(n=>u+"DeclaredMethod(index CollectConcreteBeamControllerTypes()[open iteration c<beamControllers.Count],"+n+",)")).ToArray());break;
        case "InstallShadowPlayerHooks:16":case "InstallShadowPlayerHooks:17":add(life+"41:InstallShadowPlayerHooks#"+site.Split(':')[1],new[]{nf+"i<kbMethods.Length",u+"index typeof(KnockbackDoer).GetMethods("+declared+")[open iteration i<kbMethods.Length]"});break;
        case "InstallShadowPlayerHooks:34":add(life+"41:InstallShadowPlayerHooks#34",new[]{nf+"i<pcMethods.Length",u+"index typeof(PlayerController).GetMethods(BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly)[open iteration i<pcMethods.Length]"});break;
        case "InstallNetworkChallengeRoomHooks:9":case "InstallNetworkChallengeRoomHooks:10":case "InstallNetworkChallengeRoomHooks:11":case "InstallNetworkChallengeRoomHooks:12":{
            int n=Int32.Parse(site.Split(':')[1]);var expr=(n<11?"type":"controller")+".GetMethods("+declared+")";var it="open iteration "+expr;add(room+"1:InstallNetworkRoomHooks/2:InstallNetworkChallengeRoomHooks#"+n,new[]{nf+expr,u+(n%2==0?"EnumeratorMoveNext("+it+")":it)});break;}
        case "InstallEnvironmentHooks:13":add(room+"15:InstallEnvironmentHooks#22",new[]{u+"Method(PitTrapController,BeginState,[external field type BasicTrapController::m_state])"});break;
        case "InstallNpcPersonalRewardHooks:2":{var it="typeof(ArtfulDodgerRoomController).GetNestedTypes(BindingFlags.NonPublic|BindingFlags.Public)";add(npc+"#2",new[]{nf+it,u+"Method(open iteration "+it+",MoveNext,)"});break;}
        case "InstallNpcMuncherPersonalRewardHook:1":add(npc+"/22:InstallNpcMuncherPersonalRewardHook#1",new[]{u+"Method(open reaching definition iterator=nested in typeof(GunberMuncherController).GetNestedTypes(BindingFlags.Public|BindingFlags.NonPublic),MoveNext,[])"});break;
        case "InstallNpcRewardOriginHooks:2":add(room+"6:InstallNpcRewardOriginHooks#2",new[]{u+"return EtgMultiplayer.EtgMultiplayerPlugin.FindNpcRewardIterator: Method(open reaching definition found=nested in owner.GetNestedTypes(BindingFlags.Public|BindingFlags.NonPublic),MoveNext,[])"});break;
        case "InstallPatch:1":add(pickup+"/19:InstallWorldLootHooks/4:InstallPatch#1",new[]{"non-finite loop ;OPEN(;open iteration AccessTools.GetDeclaredMethods(typeof(DebrisObject)));!target==null",u+"open iteration AccessTools.GetDeclaredMethods(typeof(DebrisObject))"});break;
        case "TryInstallWeaponWheelGuard:1":{
            const string menu=life+"36:InstallNetworkMenuHooks/9:InstallPersonalGunSelectHooks/";
            var reason=u+"return "+PluginScope+"UniqueWeaponWheelFactory: open reaching definition target=method in methods";
            add(menu+"3:TryInstallWeaponWheelGuard#1",new[]{reason});
            add(menu+"4:RetryWeaponWheelAfterStartup/1:TryInstallWeaponWheelGuard#1",new[]{reason});
            break;
        }
        case "InstallWorldLootHooks:1":{var it="typeof(LootEngine).GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance)";add(pickup+"/19:InstallWorldLootHooks#2",new[]{nf+it,u+"open iteration "+it});break;}
        default:throw new InvalidOperationException("Unreviewed exception: "+site);
        }
        return string.Join("\n",rows.OrderBy(x=>x,StringComparer.Ordinal));
    }
    // Handwritten binding oracle: selected definitions and control-flow guards,
    // not a second copy of the method or an oracle generated from its body.
    static string MuncherBinding() {
        const string nested="each Type nested in typeof(GunberMuncherController).GetNestedTypes(BindingFlags.Public|BindingFlags.NonPublic) > if nested.Name.StartsWith(\"<DoReward>\",StringComparison.Ordinal)";
        const string field="each FieldInfo field in iterator.GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic) > if field.FieldType==typeof(GunberMuncherController)";
        const string method="each MethodInfo method in iterator.GetMethods(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic) > if (method.Name==\"Dispose\"||method.Name==\"System.IDisposable.Dispose\")&&method.GetParameters().Length==0";
        return string.Join("\n",new[]{": declare Type iterator=null",
            nested+" > if iterator!=null: throw",nested+": set iterator=nested",
            "if iterator==null||NpcMuncherFirst==null||NpcMuncherSecond==null: throw",
            ": set npcMuncherRoutineOwner=null",field+" > if npcMuncherRoutineOwner!=null: throw",
            field+": set npcMuncherRoutineOwner=field",": declare MethodInfo body=AccessTools.Method(iterator,\"MoveNext\",Type.EmptyTypes)",
            ": declare MethodInfo dispose=null",method+": set dispose=method",
            "if npcMuncherRoutineOwner==null||body==null||body.ReturnType!=typeof(System.Boolean)||dispose==null: throw",
            ": patch",": patch",": patch"});
    }
    static readonly string[] ReviewedReflection={
        // EtgMultiplayerMethodTimers.cs:110
        AuditRow("Diagnostics/EtgMultiplayerMethodTimers.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void TryPatchTimer ( Harmony harmony , Type type , string name )", 1,
            "harmony . Patch ( method , prefix : new HarmonyMethod ( typeof ( EtgMultiplayerPlugin ) . GetMethod ( \"AllocMethodPrefix\" , BindingFlags . Static | BindingFlags . NonPublic ) ) , finalizer : new HarmonyMethod ( typeof ( EtgMultiplayerPlugin ) . GetMethod ( \"AllocMethodFinalizer\" , BindingFlags . Static | BindingFlags . NonPublic ) ) )",
            Evidence("TryPatchTimer:1")),
        // EtgMultiplayerBossMusic.cs:134
        AuditRow("Gameplay/Combat/EtgMultiplayerBossMusic.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private static void PatchOptionalBossMusicHook ( Harmony harmony , string typeName , string methodName , string postfixName )", 1,
            "harmony . Patch ( target , postfix : new HarmonyMethod ( postfix ) )",
            Evidence("PatchOptionalBossMusicHook:1")),
        // EtgMultiplayerCombat.cs:278
        AuditRow("Gameplay/Combat/EtgMultiplayerCombat.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin.DirectItemDamage::private static void PatchCalls ( Harmony harmony , Type type )", 1,
            "harmony . Patch ( method , transpiler : new HarmonyMethod ( typeof ( DirectItemDamage ) , \"Transpiler\" ) )",
            Evidence("PatchCalls:1")),
        // EtgMultiplayerCultistSelection.cs:493
        AuditRow("Gameplay/ItemsAndOther/Coop/EtgMultiplayerCultistSelection.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallCultistSelectionHooks ( Harmony harmony )", 9,
            "harmony . Patch ( arkClockhairMoveNext , ilmanipulator : new HarmonyMethod ( hooks , \"CultistArkHandleClockhairILManipulator\" ) )",
            Evidence("InstallCultistSelectionHooks:9")),
        // EtgMultiplayerPastScene.cs:386
        AuditRow("Gameplay/ItemsAndOther/Coop/EtgMultiplayerPastScene.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallPastSceneHooks ( Harmony harmony )", 1,
            "harmony . Patch ( AccessTools . Method ( AccessTools . TypeByName ( name ) , \"OnBossDeath\" ) , prefix : new HarmonyMethod ( typeof ( EtgMultiplayerPlugin ) , \"PastSceneDeathPrefix\" ) , postfix : name == \"AgunimDeathController\" ? new HarmonyMethod ( typeof ( EtgMultiplayerPlugin ) , \"PastSceneAgunimDeathPostfix\" ) : null )",
            Evidence("InstallPastSceneHooks:1")),
        // EtgMultiplayerPlayerInstantEffectDamage.cs:27
        AuditRow("Gameplay/ItemsAndOther/Items/EtgMultiplayerPlayerInstantEffectDamage.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallPlayerInstantEffectDamageHooks ( Harmony harmony )", 1,
            "harmony . Patch ( callback , transpiler : transpiler )",
            Evidence("InstallPlayerInstantEffectDamageHooks:1")),
        // EtgMultiplayerPickups.cs:339
        AuditRow("Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickups.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallPickupHooks ( Harmony harmony )", 12,
            "harmony . Patch ( pickup , prefix : new HarmonyMethod ( hooks . GetMethod ( \"EquipmentPickupPrefix\" ) ) )",
            Evidence("InstallPickupHooks:12")),
        // EtgMultiplayerDrillRooms.cs:147
        AuditRow("Gameplay/ItemsAndOther/Traversal/EtgMultiplayerDrillRooms.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallDrillRoomHooks ( Harmony harmony )", 5,
            "harmony . Patch ( AccessTools . Method ( iterator , \"MoveNext\" ) , transpiler : new HarmonyMethod ( typeof ( EtgMultiplayerPlugin ) , \"DrillParticipantTranspiler\" ) )",
            Evidence("InstallDrillRoomHooks:5")),
        // EtgMultiplayerBlanks.cs:528
        AuditRow("Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBlanks.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallBlankHooks ( Harmony harmony )", 11,
            "harmony . Patch ( method , postfix : new HarmonyMethod ( typeof ( EtgMultiplayerPlugin ) , \"TableBlankRoutinePostfix\" ) )",
            Evidence("InstallBlankHooks:11")),
        // EtgMultiplayerDragunThunderAudio.cs:44
        AuditRow("Presentation/EtgMultiplayerDragunThunderAudio.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallDragunThunderAudio ( Harmony harmony )", 1,
            "harmony . Patch ( entry , prefix : new HarmonyMethod ( typeof ( EtgMultiplayerPlugin ) , \"DragunThunderPrefix\" ) )",
            Evidence("InstallDragunThunderAudio:1")),
        // EtgMultiplayerMeduziAnimation.cs:43
        AuditRow("Presentation/EtgMultiplayerMeduziAnimation.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallMeduziAnimationHooks ( Harmony harmony )", 1,
            "harmony . Patch ( AccessTools . Method ( clipType , \"SampleAnimation\" , new Type [  ] { typeof ( GameObject ) , typeof ( float ) } ) , postfix : new HarmonyMethod ( GetType ( ) , \"MeduziUnityAnimationSamplePostfix\" ) )",
            Evidence("InstallMeduziAnimationHooks:1")),
        // EtgMultiplayerPlayerMeshes.cs:716
        AuditRow("Presentation/EtgMultiplayerPlayerMeshes.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallPlayerMeshHooks ( Harmony harmony )", 4,
            "harmony . Patch ( startM , postfix : new HarmonyMethod ( beamStartPost ) )",
            Evidence("InstallPlayerMeshHooks:4")),
        // EtgMultiplayerPlayerMeshes.cs:721
        AuditRow("Presentation/EtgMultiplayerPlayerMeshes.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallPlayerMeshHooks ( Harmony harmony )", 5,
            "harmony . Patch ( destroyBeamM , prefix : new HarmonyMethod ( beamDestroyPre ) )",
            Evidence("InstallPlayerMeshHooks:5")),
        // EtgMultiplayerPlayerMeshes.cs:726
        AuditRow("Presentation/EtgMultiplayerPlayerMeshes.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallPlayerMeshHooks ( Harmony harmony )", 6,
            "harmony . Patch ( onDestroyM , prefix : new HarmonyMethod ( beamDestroyPre ) )",
            Evidence("InstallPlayerMeshHooks:6")),
        // EtgMultiplayerShadowPlayer.cs:485
        AuditRow("Presentation/EtgMultiplayerShadowPlayer.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallShadowPlayerHooks ( Harmony harmony )", 11,
            "harmony . Patch ( beamMethod , prefix : new HarmonyMethod ( beamEnter ) , finalizer : new HarmonyMethod ( beamExit ) )",
            Evidence("InstallShadowPlayerHooks:11")),
        // EtgMultiplayerShadowPlayer.cs:527
        AuditRow("Presentation/EtgMultiplayerShadowPlayer.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallShadowPlayerHooks ( Harmony harmony )", 16,
            "harmony . Patch ( kbMethods [ i ] , prefix : new HarmonyMethod ( typeof ( EtgMultiplayerPlugin ) . GetMethod ( \"ShadowSourcedKnockbackPrefix\" ) ) )",
            Evidence("InstallShadowPlayerHooks:16")),
        // EtgMultiplayerShadowPlayer.cs:533
        AuditRow("Presentation/EtgMultiplayerShadowPlayer.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallShadowPlayerHooks ( Harmony harmony )", 17,
            "harmony . Patch ( kbMethods [ i ] , prefix : new HarmonyMethod ( voidPrefix ) )",
            Evidence("InstallShadowPlayerHooks:17")),
        // EtgMultiplayerShadowPlayer.cs:634
        AuditRow("Presentation/EtgMultiplayerShadowPlayer.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallShadowPlayerHooks ( Harmony harmony )", 34,
            "harmony . Patch ( pcMethods [ i ] , prefix : new HarmonyMethod ( vibPrefix ) )",
            Evidence("InstallShadowPlayerHooks:34")),
        // EtgMultiplayerChallengeRooms.cs:151
        AuditRow("World/EtgMultiplayerChallengeRooms.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallNetworkChallengeRoomHooks ( Harmony harmony )", 9,
            "harmony . Patch ( method , prefix : new HarmonyMethod ( hooks , \"RoomChallengeModifierCallPrefix\" ) , transpiler : new HarmonyMethod ( hooks , \"RoomChallengeBindingsTranspiler\" ) )",
            Evidence("InstallNetworkChallengeRoomHooks:9")),
        // EtgMultiplayerChallengeRooms.cs:154
        AuditRow("World/EtgMultiplayerChallengeRooms.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallNetworkChallengeRoomHooks ( Harmony harmony )", 10,
            "harmony . Patch ( AccessTools . EnumeratorMoveNext ( method ) , transpiler : new HarmonyMethod ( hooks , \"RoomChallengeBindingsTranspiler\" ) )",
            Evidence("InstallNetworkChallengeRoomHooks:10")),
        // EtgMultiplayerChallengeRooms.cs:164
        AuditRow("World/EtgMultiplayerChallengeRooms.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallNetworkChallengeRoomHooks ( Harmony harmony )", 11,
            "harmony . Patch ( method , prefix : new HarmonyMethod ( hooks , \"RoomChallengeBossScopePrefix\" ) , transpiler : new HarmonyMethod ( hooks , \"RoomChallengeBindingsTranspiler\" ) )",
            Evidence("InstallNetworkChallengeRoomHooks:11")),
        // EtgMultiplayerChallengeRooms.cs:167
        AuditRow("World/EtgMultiplayerChallengeRooms.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallNetworkChallengeRoomHooks ( Harmony harmony )", 12,
            "harmony . Patch ( AccessTools . EnumeratorMoveNext ( method ) , transpiler : new HarmonyMethod ( hooks , \"RoomChallengeBindingsTranspiler\" ) )",
            Evidence("InstallNetworkChallengeRoomHooks:12")),
        // EtgMultiplayerEnvironment.cs:513
        AuditRow("World/EtgMultiplayerEnvironment.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallEnvironmentHooks ( Harmony harmony )", 13,
            "harmony . Patch ( pitTrapBeginState , prefix : new HarmonyMethod ( hooks . GetMethod ( \"PitTrapBeginStateRescuePrefix\" ) ) )",
            Evidence("InstallEnvironmentHooks:13")),
        // EtgMultiplayerNpcPersonalRewards.cs:104
        AuditRow("World/EtgMultiplayerNpcPersonalRewards.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::partial void InstallNpcPersonalRewardHooks ( Harmony harmony )", 2,
            "harmony . Patch ( AccessTools . Method ( nested , \"MoveNext\" ) , transpiler : new HarmonyMethod ( hooks , \"NpcPersonalRewardSiteTranspiler\" ) )",
            Evidence("InstallNpcPersonalRewardHooks:2")),
        // EtgMultiplayerNpcPersonalRewards.cs:179
        AuditRow("World/EtgMultiplayerNpcPersonalRewards.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private static void InstallNpcMuncherPersonalRewardHook ( Harmony harmony , Type hooks )", 1,
            "harmony . Patch ( moveNext , prefix : new HarmonyMethod ( hooks , \"NpcMuncherPersonalRewardPrefix\" ) , finalizer : new HarmonyMethod ( hooks , \"NpcMuncherPersonalRewardFinalizer\" ) )",
            Evidence("InstallNpcMuncherPersonalRewardHook:1")),
        // EtgMultiplayerNpcRewardOrigin.cs:75
        AuditRow("World/EtgMultiplayerNpcRewardOrigin.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallNpcRewardOriginHooks ( Harmony harmony )", 2,
            "harmony . Patch ( witch , transpiler : new HarmonyMethod ( typeof ( EtgMultiplayerPlugin ) , \"NpcRewardSiteTranspiler\" ) )",
            Evidence("InstallNpcRewardOriginHooks:2")),
        // EtgMultiplayerWorldLoot.cs:268
        AuditRow("World/EtgMultiplayerWorldLoot.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private static void InstallPatch ( Harmony harmony , string what , MethodInfo target , string prefixName , string postfixName )", 1,
            "harmony . Patch ( target , prefix : prefix , postfix : postfix )",
            Evidence("InstallPatch:1")),
        // EtgMultiplayerWorldLoot.cs:319
        AuditRow("World/EtgMultiplayerWorldLoot.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::private void InstallWorldLootHooks ( Harmony harmony )", 1,
            "harmony . Patch ( method , prefix : new HarmonyMethod ( hooks . GetMethod ( personal ? \"PersonalCurrencySpawnPrefix\" : \"CurrencySpawnPrefix\" ) ) , transpiler : transpiler , finalizer : new HarmonyMethod ( hooks . GetMethod ( personal ? \"PersonalCurrencySpawnFinalizer\" : \"CurrencySpawnFinalizer\" ) ) )",
            Evidence("InstallWorldLootHooks:1")),
        AuditRow(WheelFile,PluginScope.TrimEnd('.')+"::private static bool TryInstallWeaponWheelGuard ( Harmony harmony )",1,
            "harmony . Patch ( target , prefix : new HarmonyMethod ( typeof ( EtgMultiplayerPlugin ) , \"WeaponWheelFactoryPrefix\" ) )",
            Evidence("TryInstallWeaponWheelGuard:1")+"\n"+ReviewedWheelPolicy())
    };
    static readonly string[] ReviewedUncalled={
        // EtgMultiplayerNpcMuncherCycles.cs:60
        AuditRow("World/EtgMultiplayerNpcMuncherCycles.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::partial void InstallNpcMuncherCycleHooks ( Harmony harmony )", 1,
            "harmony . Patch ( AccessTools . Method ( typeof ( GunberMuncherController ) , \"DoReward\" , new Type [  ] { typeof ( PlayerController ) } ) , postfix : new HarmonyMethod ( typeof ( EtgMultiplayer . EtgMultiplayerPlugin ) , \"NpcMuncherCycleFactory\" ) )",
            MuncherBinding()),
        // EtgMultiplayerNpcMuncherCycles.cs:62
        AuditRow("World/EtgMultiplayerNpcMuncherCycles.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::partial void InstallNpcMuncherCycleHooks ( Harmony harmony )", 2,
            "harmony . Patch ( body , prefix : new HarmonyMethod ( typeof ( EtgMultiplayer . EtgMultiplayerPlugin ) , \"NpcMuncherCycleMovePrefix\" ) , finalizer : new HarmonyMethod ( typeof ( EtgMultiplayer . EtgMultiplayerPlugin ) , \"NpcMuncherCycleMoveFinalizer\" ) )",
            MuncherBinding()),
        // EtgMultiplayerNpcMuncherCycles.cs:64
        AuditRow("World/EtgMultiplayerNpcMuncherCycles.cs",
            "EtgMultiplayer.EtgMultiplayerPlugin::partial void InstallNpcMuncherCycleHooks ( Harmony harmony )", 3,
            "harmony . Patch ( dispose , prefix : new HarmonyMethod ( typeof ( EtgMultiplayer . EtgMultiplayerPlugin ) , \"NpcMuncherCycleDispose\" ) )",
            MuncherBinding())
    };
    static readonly string[] Gates={
        "EtgMultiplayer.EtgMultiplayerPlugin.Awake",
        "EtgMultiplayer.EtgMultiplayerPlugin.TickCompanions",
        "EtgMultiplayer.EtgMultiplayerPlugin.SetPerfP2Patched",
        "EtgMultiplayer.EtgMultiplayerPlugin.AllocFrameBegin",
        "EtgMultiplayer.EtgMultiplayerPlugin.StartSession",
        "EtgMultiplayer.EtgMultiplayerPlugin.BeginHostContinuation"
    };
    // Parameterless bridge, not an independent installation root.
    static readonly HashSet<string> Bridges=new HashSet<string>{
        "EtgMultiplayer.EtgMultiplayerPlugin.AllocRecorderFrameBegin"
    };
    // Paths stay in the diagnostics, not in the patch identity.
    static string WithoutFile(string row) { return row.Substring(row.IndexOf('\t')+1); }
    static string BindingKey(string row) {
        int first=row.IndexOf('\t'), second=row.IndexOf('\t',first+1);
        return row.Substring(0,first)+row.Substring(second);
    }
    static bool AuditMatches(string label,IEnumerable<string> reviewed,IEnumerable<string> observed,bool report)
    {
        var golden=reviewed.Select(WithoutFile).ToArray(); var found=observed.Select(WithoutFile).ToArray();
        var missing=Difference(golden,found); var extra=Difference(found,golden);
        if(report)
        {
            Console.WriteLine("AUDITED {0}: registered={1} observed={2} matched={3} missing={4} extra={5}",
                label,golden.Length,found.Length,golden.Length-missing.Length,missing.Length,extra.Length);
            foreach(string s in missing.OrderBy(x=>x,StringComparer.Ordinal))Console.WriteLine("AUDIT MISSING "+label+" "+s);
            foreach(string s in extra.OrderBy(x=>x,StringComparer.Ordinal))Console.WriteLine("AUDIT EXTRA "+label+" "+s);
        }
        return missing.Length==0 && extra.Length==0;
    }
    // Validate each trust domain against the oracle before comparing the domains.
    static bool AuditPair(IEnumerable<string> goldR,IEnumerable<string> goldU,
        IEnumerable<string> pinR,IEnumerable<string> pinU,IEnumerable<string> liveR,IEnumerable<string> liveU,bool report)
    {
        return AuditMatches("pinned runtime-reflection",goldR,pinR,report)
             & AuditMatches("pinned uncalled",goldU,pinU,report)
             & AuditMatches("candidate runtime-reflection",goldR,liveR,report)
             & AuditMatches("candidate uncalled",goldU,liveU,report)
             & AuditMatches("reflection cross-check",pinR,liveR,report)
             & AuditMatches("uncalled cross-check",pinU,liveU,report);
    }
    static bool FourRoles(IEnumerable<string> rows)
    {
        string[] selected=rows.Where(r=>r.Contains("DawnCombatOwnerPatch::Transpiler")||r.Contains("::BeforeShadowBeamDraw")||r.Contains("::SuperhotTimeTranspiler")).ToArray();
        if(selected.Length!=5)return false;
        string progress=Route("Awake/10:InstallStartupProgressAndLifecycleHooks/");
        string combat=Route("Awake/6:InstallStartupCombatHooks/2:InstallProjectileHooks/4:InstallNativeCombatOwnerHooks");
        string seq="System.Collections.Generic.IEnumerable<HarmonyLib.CodeInstruction>";
        string[] paths={progress+"42:"+PluginScope+"InstallBeamImpactHooks#1",progress+"42:"+PluginScope+"InstallBeamImpactHooks#2",progress+"43:"+PluginScope+"InstallSuperhotHooks#1",combat+"#1",combat+"#2"};
        string[] targets={"RaidenBeamController::LateUpdate","ReverseBeamController::LateUpdate","SuperhotItem::Update","HammerOfDawnController::Start","HammerOfDawnController::Update"};
        for(int i=0;i<5;i++){
            var f=selected[i].Split('\t');if(f.Length!=11 || f[0]!=paths[i] || f[5]!="Method:"+targets[i]+"(*)" || f[7]!=(i<2?"prefix":"transpiler"))return false;
            string sig=i<2?"static System.Boolean "+PluginScope+"BeforeShadowBeamDraw(BeamController __instance)":
                "static "+seq+" "+PluginScope+(i==2?"SuperhotTimeTranspiler":"DawnCombatOwnerPatch.Transpiler")+"("+seq+" instructions)";
            if(f[9]!=sig)return false;
        }
        return true;
    }
    static void ReviewedRoleNegatives(Wiring w) {
        var src=w.Rows.Where(r=>r.Contains("DawnCombatOwnerPatch::Transpiler")||r.Contains("::BeforeShadowBeamDraw")||r.Contains("::SuperhotTimeTranspiler")).ToArray();
        Require(FourRoles(src),"reviewed four-role positive control");
        var wrong=(string[])src.Clone();wrong[0]=wrong[0].Replace("::LateUpdate(*)","::LateUpdate(System.Int32)");
        Require(!FourRoles(src.Skip(1))&&!FourRoles(src.Concat(new[]{src[0]}))&&!FourRoles(wrong) &&
            !FourRoles(new[]{src[1],src[0],src[2],src[3],src[4]}) &&
            !FourRoles(new[]{src[2],src[0],src[1],src[3],src[4]}),"role mutation escaped");
        Console.WriteLine("REVIEWED ROLE NEGATIVES 5/5: deletion, duplicate, target signature, beam order, after Superhot");
    }
    static void MuncherRegistryControls(IDictionary<string,CompilationUnitSyntax> roots) {
        var m=roots.Values.SelectMany(r=>r.DescendantNodes().OfType<MethodDeclarationSyntax>())
            .Single(x=>x.Body!=null && x.Identifier.ValueText=="InstallNpcMuncherCycleHooks");
        string body=m.ToFullString();
        string fixture=string.Join("\n",m.SyntaxTree.GetCompilationUnitRoot().Usings.Select(u=>u.ToFullString()))+
            "\nnamespace EtgMultiplayer { partial class EtgMultiplayerPlugin { "+body+" } }";
        const string file="World/Muncher.cs", moved="Changed/PhysicalFile.cs";
        Func<string,string,bool> matches=(path,src)=>AuditMatches("muncher fixture",ReviewedUncalled,
            new Wiring(new Dictionary<string,CompilationUnitSyntax>{{path,Parse(path,src)}},new string[0]).UncalledRecords,false);
        var diagnostic=m.Body.DescendantNodes().OfType<ThrowStatementSyntax>().SelectMany(t=>t.DescendantNodes())
            .OfType<LiteralExpressionSyntax>().First(t=>t.IsKind(SyntaxKind.StringLiteralExpression)).Token.Text;
        string wording=fixture.Replace(diagnostic,"\"different diagnostic wording\"");
        string alias="using GunberMuncherController = System.Object;\n"+fixture;
        Require(matches(file,fixture) && matches(moved,fixture) && wording!=fixture && matches(file,wording),
            "Muncher binding baseline, physical relocation or diagnostic-only edit rejected");
        Require(!matches(file,alias) && !matches(file,fixture.Replace("\"<DoReward>\"","\"<Other>\"")) &&
            !matches(file,fixture.Replace("\"MoveNext\"","\"DifferentTarget\"")) &&
            !matches(file,fixture.Replace("\"NpcMuncherCycleDispose\"","\"DifferentHandler\"")),
            "Muncher alias, reflection guard, reaching target or handler drift escaped");
        // Keep all three call identities and the original local initializers intact.
        var last=m.Body.DescendantNodes().OfType<InvocationExpressionSyntax>().Single(c=>{
            var a=c.Expression as MemberAccessExpressionSyntax;
            return a!=null && a.Name.Identifier.ValueText=="Patch" && c.ArgumentList.Arguments[0].Expression.ToString()=="dispose";
        });
        string patch=((ExpressionStatementSyntax)last.Parent).ToString();
        var edits=new[]{
            new[]{"nested assignment","System.GC.KeepAlive(dispose = body); "+patch},
            new[]{"ref argument","System.Threading.Interlocked.Exchange(ref dispose, body); "+patch},
            new[]{"out argument","new System.Collections.Generic.Dictionary<int,MethodInfo>().TryGetValue(0,out dispose); "+patch},
            new[]{"for registration","for(int repeat=0;repeat<2;repeat++){ "+patch+" }"},
            new[]{"while registration","int repeat=0; while(repeat++<2){ "+patch+" }"},
            new[]{"do registration","int repeat=0; do { "+patch+" } while(++repeat<2);"}
        };
        Func<string,string> identity=r=>string.Join("\t",r.Split('\t').Skip(1).Take(3));
        foreach(var edit in edits) {
            string mutant=ReplaceOnce(fixture,patch,edit[1],edit[0]);
            var observed=new Wiring(new Dictionary<string,CompilationUnitSyntax>{{file,Parse(file,mutant)}},new string[0]).UncalledRecords;
            Require(ReviewedUncalled.Select(identity).SequenceEqual(observed.Select(identity),StringComparer.Ordinal) &&
                !AuditMatches(edit[0],ReviewedUncalled,observed,false),"Muncher binding mutant escaped or call identity changed: "+edit[0]);
            Console.WriteLine("MUNCHER BINDING REJECT "+edit[0]);
        }
        Console.WriteLine("MUNCHER registry 3 PASS (baseline, physical path only, diagnostic text only); 10 REJECT (alias, guard, target, handler, nested write, ref, out, for, while, do).");
    }
    static int RegistryControls()
    {
        // Handwritten fixture oracle. An unresolved original must never exempt its handler.
        const string file="Gameplay/RegistryFixture.cs";
        const string rcall="h . Patch ( AccessTools . Method ( AccessTools . TypeByName ( n ) , \"Run\" ) , prefix : new HarmonyMethod ( typeof ( H ) , \"Hook\" ) )";
        const string ucall="h . Patch ( AccessTools . Method ( t , \"Hook\" ) , prefix : new HarmonyMethod ( typeof ( H ) , \"Hook\" ) )";
        const string dead="static void Never ( Harmony h ) { var t = typeof ( H ) ; "+ucall+" ; }";
        const string src="using HarmonyLib; namespace F { class H { static void Start() { var h=new Harmony(\"fixture\"); string n=\"Live\"; "+
            rcall+" ; } "+dead+" static void Hook(){} static void Run(){} } }";
        string[] r={AuditRow(file,"F.H::static void Start ( )",1,rcall,
            "F.H.Start#1 open original type loaded assemblies: TypeByName(Live)")};
        string[] u={AuditRow(file,"F.H::static void Never ( Harmony h )",1,ucall,dead)};
        Func<string,Wiring> scan=code=>new Wiring(new Dictionary<string,CompilationUnitSyntax>{{file,Parse(file,code)}},new[]{"F.H.Start"});
        var good=scan(src);
        const string movedFile="Relocated/RegistryFixture.cs";
        var moved=new Wiring(new Dictionary<string,CompilationUnitSyntax>{{movedFile,Parse(movedFile,src)}},new[]{"F.H.Start"});
        Require(AuditMatches("r-move",r,moved.ReflectionRecords,false) && AuditMatches("u-move",u,moved.UncalledRecords,false) &&
            good.Rows.Select(BindingKey).SequenceEqual(moved.Rows.Select(BindingKey),StringComparer.Ordinal),
            "moving a declaration changed its patch identity");
        Require(AuditMatches("r+",r,good.ReflectionRecords,false) && AuditMatches("u+",u,good.UncalledRecords,false) && !good.HardErrors.Any(),
            "handwritten registry fixture mismatch: "+string.Join("; ",good.ReflectionRecords.Concat(good.UncalledRecords).Concat(good.Errors)));
        var mutants=new[]{
            new[]{"new reflection site",rcall+" ;",rcall+" ; "+rcall+" ;"},
            new[]{"audited reflection resolved","AccessTools . TypeByName ( n )","typeof ( H )"},
            new[]{"same-count reflection call drift"," , \"Run\" )"," , \"Other\" )"},
            new[]{"same-site diagnostic drift","n=\"Live\"","n=\"Changed\""},
            new[]{"new uncalled site",ucall+" ;",ucall+" ; "+ucall+" ;"},
            new[]{"removed uncalled site",ucall+" ;",""},
            new[]{"unchanged dead call, changed binding","var t = typeof ( H )","var t = typeof ( string )"},
            new[]{"formerly uncalled method reached",rcall+" ;",rcall+" ; Never(h);"},
            new[]{"bad handler on registered open site","static void Hook()","void Hook()"}
        };
        for(int i=0;i<mutants.Length;i++)
        {
            var c=mutants[i]; string changed=src.Replace(c[1],c[2]); Require(src!=changed,"registry mutation did not apply: "+c[0]);
            var w=scan(changed);
            bool sameR=AuditMatches("r-",r,w.ReflectionRecords,false), sameU=AuditMatches("u-",u,w.UncalledRecords,false);
            bool rejected=i<4?!sameR:i<8?!sameU:sameR && sameU && w.HardErrors.Any(x=>x.Contains("invalid prefix ABI"));
            if(i==2 || i==3)rejected &= w.ReflectionRecords.Count==1;
            if(i==6)rejected &= w.UncalledRecords.Count==1;
            Require(rejected,"registry mutation escaped or wrong reason: "+c[0]);
            Console.WriteLine("REGISTRY NEGATIVE REJECT "+c[0]);
        }
        var lost=r.Select(x=>x.Replace(" open original type loaded assemblies: TypeByName(Live)","")).ToArray();
        var wrong=u.Select(x=>x.Replace("typeof ( H ) ;","typeof ( string ) ;")).ToArray();
        Require(!AuditPair(r,u,lost,u,lost,u,false) && !AuditPair(r,u,r,wrong,r,wrong,false),
            "symmetric missing reason or wrong uncalled binding escaped");
        Console.WriteLine("AUDIT PAIR NEGATIVES 2/2: same missing reason and same wrong dead binding");
        return mutants.Length;
    }
    static bool TypeContextsMatch(Wiring expected,Wiring actual,bool report)
    {
        var wanted=expected.ExternalTypeScopes.Select(WithoutFile).ToArray();
        var found=actual.ExternalTypeScopes.Select(WithoutFile).ToArray();
        var missing=Difference(wanted,found); var extra=Difference(found,wanted);
        if(report)
        {
            foreach(string row in missing)Console.WriteLine("MISSING TYPE CONTEXT "+row);
            foreach(string row in extra)Console.WriteLine("EXTRA TYPE CONTEXT "+row);
            Console.WriteLine("LEXICAL TYPE CONTEXTS baseline={0} candidate={1} missing={2} extra={3}",
                wanted.Length,found.Length,missing.Length,extra.Length);
        }
        return missing.Length==0 && extra.Length==0;
    }
    // External metadata is intentionally absent. The unresolved simple type is
    // identical in both declarations; only its real lexical association changes.
    static Wiring ActorScopes(bool swap,bool move)
    {
        const string first="using LeftGame; using HarmonyLib; namespace Fixture { partial class H { "+
            "static void Start(){ var h=new Harmony(\"actor\"); PatchA(h); PatchB(h); } "+
            "static void PatchA(Harmony h){ h.Patch(AccessTools.Method(typeof(Actor),\"Run\"), "+
            "prefix:new HarmonyMethod(typeof(H),\"PrefixA\")); } static void PrefixA(Actor __instance){} } }";
        const string second="using RightGame; using HarmonyLib; namespace Fixture { partial class H { "+
            "static void PatchB(Harmony h){ h.Patch(AccessTools.Method(typeof(Actor),\"Run\"), "+
            "prefix:new HarmonyMethod(typeof(H),\"PrefixB\")); } static void PrefixB(Actor __instance){} } }";
        string a=move?"Moved/Other/A.cs":"Fixture/A.cs", b=move?"Moved/B.cs":"Fixture/B.cs";
        return new Wiring(new Dictionary<string,CompilationUnitSyntax>{
            {a,Parse(a,swap?first.Replace("using LeftGame;","using RightGame;"):first)},
            {b,Parse(b,swap?second.Replace("using RightGame;","using LeftGame;"):second)}
        },new[]{"Fixture.H.Start"});
    }
    static void RequireActorContexts(bool swap,bool report)
    {
        var expected=ActorScopes(false,false);
        var actual=ActorScopes(swap,true);
        Require(expected.Rows.Count==2 && actual.Rows.Count==2 &&
            !expected.HardErrors.Any() && !actual.HardErrors.Any() &&
            expected.Rows.Select(BindingKey).SequenceEqual(actual.Rows.Select(BindingKey),StringComparer.Ordinal),
            "Actor fixture must preserve both patch rows and handler ABIs");
        Require(TypeContextsMatch(expected,actual,report),
            "HARMONY_TYPE_CONTEXT_DRIFT: same-named Actor import reassigned between patch/handler declarations");
    }
    static void TypeContextControls()
    {
        RequireActorContexts(false,false);
        Console.WriteLine("POSITIVE Actor declaration relocation: same bindings and lexical context");
        try { RequireActorContexts(true,false); }
        catch(InvalidOperationException e)
        {
            if(!e.Message.StartsWith("HARMONY_TYPE_CONTEXT_DRIFT:",StringComparison.Ordinal))throw;
            Console.WriteLine("NEGATIVE REJECT "+e.Message); return;
        }
        throw new InvalidOperationException("same-named Actor import swap escaped");
    }

    static string ReplaceOnce(string text,string target,string replacement,string label)
    {
        int index=text.IndexOf(target,StringComparison.Ordinal);
        Require(index>=0 && text.IndexOf(target,index+target.Length,StringComparison.Ordinal)<0,
            "Reviewed hook anchor mismatch: "+label);
        return text.Substring(0,index)+replacement+text.Substring(index+target.Length);
    }

    static void IncludeReviewedRoomHooks(Dictionary<string,CompilationUnitSyntax> reference)
    {
        const string views="Presentation/EtgMultiplayerEnemyViews.cs", environment="World/EtgMultiplayerEnvironment.cs",
            envNative="World/EtgMultiplayerEnvironmentNativeHooks.cs", envRequests="World/EtgMultiplayerEnvironmentRequests.cs",
            currency="Gameplay/ItemsAndOther/Economy/EtgMultiplayerCurrency.cs", pickups="Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickups.cs",
            challenge="Gameplay/ItemsAndOther/Quest/EtgMultiplayerChallengeConsumers.cs",
            bossDeath="Gameplay/Combat/EtgMultiplayerBossDeathRoomHooks.cs",
            worldLoot="World/EtgMultiplayerWorldLoot.cs", hitCallbacks="Gameplay/Combat/EtgMultiplayerHitCallbacksRoomItems.cs",
            masteryTrap="World/EtgMultiplayerMasteryTrapAndReplayHooks.cs",
            masteryStatus="Gameplay/Combat/EtgMultiplayerMasteryStatusAndCollisionHooks.cs",
            killSynergy="Gameplay/Combat/EtgMultiplayerStatusMorphKillSynergies.cs",
            roomMusic="World/EtgMultiplayerRoomMusic.cs",
            playerExplosion="Gameplay/ItemsAndOther/Items/EtgMultiplayerPlayerExplosionDamage.cs",
            modFile="Runtime/EtgMultiplayerMod.cs",
            bossTarget="Gameplay/ItemsAndOther/Enemies/EtgMultiplayerBossRoomTargeting.cs";

        const string viewAnchor="LogBoth(\"Remote gameplay viewport and scoped native enemy teleport hooks installed.\");";
        string movement=ReplaceOnce(reference[views].ToFullString(),viewAnchor,
            @"harmony.Patch(AccessTools.Method(typeof(MoveErraticallyBehavior), ""Upkeep""),
                postfix: new HarmonyMethod(hooks.GetMethod(""ErraticMovementViewportPostfix"")));
            HarmonyMethod enterCenter = new HarmonyMethod(hooks.GetMethod(""RoomEnterCenterTranspiler""));
            harmony.Patch(AccessTools.Method(typeof(AIActor), ""OnPlayerEntered"", new Type[] { typeof(PlayerController) }),
                transpiler: enterCenter);
            harmony.Patch(AccessTools.Method(typeof(AIActor), ""TeleportSomewhere"", new Type[] { typeof(IntVector2?), typeof(bool) }),
                transpiler: enterCenter);"+viewAnchor,views+".hooks");
        movement=ReplaceOnce(movement,"public static void EnemyViewportPrefix(",
            @"public static void ErraticMovementViewportPostfix(MoveErraticallyBehavior __instance, bool __runOriginal,
                AIActor ___m_aiActor, ref IntVector2 ___m_cachedCameraBottomLeft, ref IntVector2 ___m_cachedCameraBottomRight) {}
            public static IEnumerable<CodeInstruction> RoomEnterCenterTranspiler(IEnumerable<CodeInstruction> original) { return original; }
            public static void EnemyViewportPrefix(",views+".handlers");
        reference[views]=Parse(views,movement);

        string minor=ReplaceOnce(reference[environment].ToFullString(),"MethodInfo majorBreak =",
            @"harmony.Patch(AccessTools.Method(typeof(MinorBreakable), ""HandleSynergies""),
                transpiler: new HarmonyMethod(hooks.GetMethod(""MinorBlankTranspiler"")));MethodInfo majorBreak =",environment+".minor");
        minor=ReplaceOnce(minor,"postfix: new HarmonyMethod(hooks.GetMethod(\"BabyDragunJailUpdatePostfix\")));",
            @"postfix: new HarmonyMethod(hooks.GetMethod(""BabyDragunJailUpdatePostfix"")));
            foreach (string name in new[] { ""EatCorpse"", ""HandleSoldItem"" })
            {
                MethodInfo feed = AccessTools.Method(typeof(BabyDragunJailController), name);
                harmony.Patch(AccessTools.EnumeratorMoveNext(feed),
                    transpiler: new HarmonyMethod(hooks, ""BabyDragunRewardTranspiler""));
                harmony.Patch(feed, prefix: new HarmonyMethod(hooks, ""BabyDragunFeedPrefix""));
            }",environment+".dragun");
        minor=ReplaceOnce(minor,"LogBoth(\"Environment hooks applied: breakables, tables and chests are host-authoritative.\");",
            @"foreach (MethodInfo origin in new[] { AccessTools.Method(typeof(PlayerController), ""ForceBlank""),
                AccessTools.Method(typeof(TableFlipItem), ""InternalForceBlank""), AccessTools.Method(typeof(SilencerItem), ""DoEffect""),
                AccessTools.Method(typeof(EtgMultiplayerPlugin), ""ExecuteBlankEffect"") })
                harmony.Patch(origin, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""ModuleBlankOriginIL""));
            harmony.Patch(AccessTools.Method(typeof(SilencerInstance), ""OnDestroy""),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""ForgetModuleBlank""));
            harmony.Patch(AccessTools.Method(typeof(SilencerInstance), ""DestroyBulletsInRange""),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""ModuleBlankRangeIL""));
            LogBoth(""Environment hooks applied: breakables, tables and chests are host-authoritative."");",environment+".blank");
        minor=ReplaceOnce(minor,"private void InstallEnvironmentHooks(",
            @"public static IEnumerable<CodeInstruction> MinorBlankTranspiler(IEnumerable<CodeInstruction> instructions) { return instructions; }
            private void InstallEnvironmentHooks(",environment+".handler");
        reference[environment]=Parse(environment,minor);

        string envNativeText=ReplaceOnce(reference[envNative].ToFullString(),"public partial class EtgMultiplayerPlugin\n    {",
            @"public partial class EtgMultiplayerPlugin
    {
        public static void BabyDragunFeedPrefix(BabyDragunJailController __instance, Component __0) {}
        public static IEnumerable<CodeInstruction> BabyDragunRewardTranspiler(IEnumerable<CodeInstruction> instructions,
            MethodBase __originalMethod) { return instructions; }",envNative+".handlers");
        envNativeText=ReplaceOnce(envNativeText,"ProjectileTrapRescueGuardPrefix(ProjectileTrapController __instance)",
            "ProjectileTrapRescueGuardPrefix(ProjectileTrapController __instance, SpeculativeRigidbody __0)",envNative+".trap");
        reference[envNative]=Parse(envNative,envNativeText);

        const string trapBridge="Gameplay/Combat/EtgMultiplayerProjectileTrapBridge.cs", blanks="Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBlanks.cs";
        reference[trapBridge]=Parse(trapBridge,ReplaceOnce(reference[trapBridge].ToFullString(),
            "ProjectileTrapFirePostfix(bool __state)",
            "ProjectileTrapFirePostfix(ProjectileTrapController __instance, bool __state, bool __runOriginal)",trapBridge+".postfix"));

        string blanksText=ReplaceOnce(reference[blanks].ToFullString(),
            "bool authoritative, BlankEffectSpec capability = null,",
            "bool authoritative, BlankEffectProfiles.BlankEffectSpec capability = null,",blanks+".spec");
        blanksText=ReplaceOnce(blanksText,
            "BlankNativeDamageTranspiler(IEnumerable<CodeInstruction> instructions)",
            "BlankNativeDamageTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)",blanks+".transpiler");
        reference[blanks]=Parse(blanks,blanksText);
        const string effectProfiles="Gameplay/ItemsAndOther/Items/EtgMultiplayerEffectProfiles.cs";
        reference[effectProfiles]=Parse(effectProfiles,"namespace EtgMultiplayer { internal static class BlankEffectProfiles { internal sealed class BlankEffectSpec {} } }");

        reference[envRequests]=Parse(envRequests,ReplaceOnce(reference[envRequests].ToFullString(),"public partial class EtgMultiplayerPlugin\n    {",
            @"public partial class EtgMultiplayerPlugin
    {
        private static void ForgetModuleBlank(SilencerInstance __instance) {}
        private static IEnumerable<CodeInstruction> ModuleBlankOriginIL(IEnumerable<CodeInstruction> instructions) { return instructions; }
        private static IEnumerable<CodeInstruction> ModuleBlankRangeIL(IEnumerable<CodeInstruction> instructions) { return instructions; }",envRequests+".handlers"));

        string curText=ReplaceOnce(reference[currency].ToFullString(),"using System.Text;",
            "using System.Reflection;\nusing System.Reflection.Emit;\nusing System.Text;\nusing Dungeonator;\nusing HarmonyLib;",currency+".usings");
        curText=ReplaceOnce(curText,"public partial class EtgMultiplayerPlugin\n    {",
            @"public partial class EtgMultiplayerPlugin
    {
        private static IEnumerable<CodeInstruction> CoinRoomOccupancyTranspiler(IEnumerable<CodeInstruction> instructions) { return instructions; }",currency+".handler");
        reference[currency]=Parse(currency,curText);

        // #3912: distinguish the native starting passive clone at its Pickup call.
        string pickupHooks=ReplaceOnce(reference[pickups].ToFullString(),
            "LogBoth(\"Reliable shared-equipment hooks applied: \" + count + \" concrete pickup methods.\");",
            @"harmony.Patch(AccessTools.DeclaredMethod(typeof(CurrencyPickup), ""Update""),
                transpiler: new HarmonyMethod(hooks, ""CoinRoomOccupancyTranspiler""));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), ""AcquirePassiveItemPrefabDirectly""),
                transpiler: new HarmonyMethod(hooks, ""StartingPassiveTranspiler""));
            LogBoth(""Reliable shared-equipment hooks applied: "" + count + "" concrete pickup methods."");",pickups+".coin");
        const string pickupPrefix="public static bool EquipmentPickupPrefix(";
        reference[pickups]=Parse(pickups,ReplaceOnce(pickupHooks,pickupPrefix,
            @"private static IEnumerable<CodeInstruction> StartingPassiveTranspiler(IEnumerable<CodeInstruction> instructions) { return instructions; }
        "+pickupPrefix,pickups+".starter"));

        string chalText=ReplaceOnce(reference[challenge].ToFullString(),"using System.Reflection;",
            "using System.Reflection;\nusing System.Reflection.Emit;",challenge+".using");
        chalText=ReplaceOnce(chalText,"harmony.Patch(AccessTools.Method(typeof(PoisonTrailChallengeModifier), \"Update\"),",
            @"InstallBossDeathRoomHooks(harmony);
            foreach (MethodInfo method in new[] {
                AccessTools.Method(typeof(PoisonTrailChallengeModifier), ""DoGoop""),
                AccessTools.Method(typeof(SkyRocketChallengeModifier), ""Update""),
                AccessTools.Method(typeof(SkyRocketChallengeModifier), ""FireRocket"") })
                harmony.Patch(method, transpiler: new HarmonyMethod(hooks, ""ChallengeDeathCamTranspiler""));
            harmony.Patch(AccessTools.Method(typeof(PoisonTrailChallengeModifier), ""Update""),",challenge+".hooks");
        chalText=ReplaceOnce(chalText,"private void InstallRoomChallengeConsumerHooks(",
            @"private static IEnumerable<CodeInstruction> ChallengeDeathCamTranspiler(IEnumerable<CodeInstruction> instructions) { return instructions; }
        private void InstallRoomChallengeConsumerHooks(",challenge+".handler");
        reference[challenge]=Parse(challenge,chalText);

        reference[bossDeath]=Parse(bossDeath,@"using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void InstallBossDeathRoomHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(GameUIRoot), ""TriggerBossKillCam""),
                transpiler: new HarmonyMethod(hooks, ""BossDeathRoomClearTranspiler""));
            harmony.Patch(AccessTools.Method(typeof(BossKillCam), ""TriggerSequence""),
                prefix: new HarmonyMethod(hooks, ""CaptureBossDeathRoom""),
                transpiler: new HarmonyMethod(hooks, ""DeathCamAudienceTranspiler""));
            foreach (string name in new[] { ""InvariantUpdate"", ""EndSequence"", ""ForceCancelSequence"" })
                harmony.Patch(AccessTools.Method(typeof(BossKillCam), name),
                    prefix: new HarmonyMethod(hooks, ""RefreshBossDeathAudience""),
                    transpiler: new HarmonyMethod(hooks, ""DeathCamAudienceTranspiler""));
            harmony.Patch(AccessTools.Method(typeof(BossKillCam), ""OnDestroy""),
                prefix: new HarmonyMethod(hooks, ""ReleaseBossDeathRoom""));
            harmony.Patch(AccessTools.Method(typeof(BossKillCam), ""InvariantUpdate""),
                transpiler: new HarmonyMethod(hooks, ""BossDeathRoomClearTranspiler""));
            harmony.Patch(AccessTools.Method(typeof(BossKillCam), ""KillAllEnemies""),
                prefix: new HarmonyMethod(hooks, ""BossDeathRoomEnemiesPrefix""));
        }
        private static void CaptureBossDeathRoom(BossKillCam __instance, SpeculativeRigidbody bossSRB) {}
        private static void ReleaseBossDeathRoom(BossKillCam __instance) {}
        private static void RefreshBossDeathAudience(BossKillCam __instance) {}
        private static IEnumerable<CodeInstruction> DeathCamAudienceTranspiler(IEnumerable<CodeInstruction> instructions,
            ILGenerator generator) { return instructions; }
        private static IEnumerable<CodeInstruction> BossDeathRoomClearTranspiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod) { return instructions; }
        private static bool BossDeathRoomEnemiesPrefix(BossKillCam __instance) { return true; }
    }
}");

        string lootText=ReplaceOnce(reference[worldLoot].ToFullString(),"MethodInfo challengeFinalCleared =",
            @"harmony.Patch(AccessTools.Method(typeof(LootEngine), ""DoAmmoClipCheck"", new Type[] { typeof(float) }),
                transpiler: new HarmonyMethod(hooks, ""RoomAmmoEligibilityTranspiler""));
            MethodInfo challengeFinalCleared =",worldLoot+".ammo");
        lootText=ReplaceOnce(lootText,"public partial class EtgMultiplayerPlugin\n    {",
            @"public partial class EtgMultiplayerPlugin
    {
        public static IEnumerable<CodeInstruction> RoomAmmoEligibilityTranspiler(IEnumerable<CodeInstruction> original) { return original; }",worldLoot+".handler");
        lootText=ReplaceOnce(lootText,
            @"harmony.Patch(AccessTools.Method(typeof(RewardPedestal), ""DetermineContents""),
                postfix: new HarmonyMethod(hooks.GetMethod(""BossPedestalContentsPostfix"")));","",worldLoot+".before-mimic");
        lootText=ReplaceOnce(lootText,
            @"prefix: new HarmonyMethod(hooks.GetMethod(""ConvertedPedestalMimicGuard"")));",
            @"prefix: new HarmonyMethod(hooks.GetMethod(""ConvertedPedestalMimicGuard"")),
                postfix: new HarmonyMethod(hooks.GetMethod(""BossPedestalContentsPostfix"")));",worldLoot+".after-mimic");
        reference[worldLoot]=Parse(worldLoot,lootText);
        const string mimic="World/EtgMultiplayerChestMimicPassives.cs";
        reference[mimic]=Parse(mimic,ReplaceOnce(reference[mimic].ToFullString(),"void HostPedestalMimicFlagPostfix()",
            "void HostPedestalMimicFlagPostfix(RewardPedestal __instance)",mimic+".trap-owner"));

        string rack=ReplaceOnce(reference[hitCallbacks].ToFullString(),"using System.Reflection.Emit;",
            "using OpCodes = Mono.Cecil.Cil.OpCodes;",hitCallbacks+".cecil");
        reference[hitCallbacks]=Parse(hitCallbacks,ReplaceOnce(rack,"public partial class EtgMultiplayerPlugin\n    {",
            @"public partial class EtgMultiplayerPlugin
    {
        private static void MagazineRackDestroyedPostfix(MagazineRack __instance) {}
        private static void MagazineRackKeyILManipulator(MonoMod.Cil.ILContext il, MethodBase original) {}
        private static void InstallMagazineRackOverrideHooks(Harmony harmony)
        {
            var key = new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""MagazineRackKeyILManipulator"");
            foreach (string name in new[] { ""Update"", ""LateUpdate"", ""OnDestroy"" })
                harmony.Patch(AccessTools.Method(typeof(MagazineRack), name, Type.EmptyTypes), ilmanipulator: key,
                    postfix: name == ""OnDestroy""
                        ? new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""MagazineRackDestroyedPostfix"") : null);
        }",hitCallbacks+".rack"));

        reference[masteryTrap]=Parse(masteryTrap,ReplaceOnce(reference[masteryTrap].ToFullString(),
            "MethodInfo magRackEffect =",
            "InstallMagazineRackOverrideHooks(harmony);\n            MethodInfo magRackEffect =",masteryTrap+".rack"));

        string msText=ReplaceOnce(reference[masteryStatus].ToFullString(),
            @"MethodInfo onKillSynergyHit = AccessTools.Method(
                typeof(OnKilledEnemySynergyProcessor),
                ""HandleHitEnemy"",
                new Type[] { typeof(Projectile), typeof(SpeculativeRigidbody), typeof(bool) });
            if (onKillSynergyHit != null)
            {
                harmony.Patch(onKillSynergyHit, postfix: new HarmonyMethod(hooks, ""ClientOnKilledSynergyHitPostfix""));
            }",
            @"InstallScopedTeamSynergyHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(Projectile), ""OnRigidbodyCollision""),
                prefix: new HarmonyMethod(typeof(KillSynergyCollision), ""Prefix""),
                finalizer: new HarmonyMethod(typeof(KillSynergyCollision), ""Finalizer""));
            harmony.Patch(AccessTools.Method(typeof(BasicBeamController), ""FrameUpdate""),
                prefix: new HarmonyMethod(typeof(KillSynergyCollision), ""BeamPrefix""),
                finalizer: new HarmonyMethod(typeof(KillSynergyCollision), ""Finalizer""));
            harmony.Patch(AccessTools.Method(typeof(OnKilledEnemySynergyProcessor), ""HandleHitEnemy""),
                postfix: new HarmonyMethod(hooks, ""ClientOnKilledSynergyHitPostfix""));",masteryStatus+".kill");
        msText=ReplaceOnce(msText,"private void InstallMasteryStatusAndCollisionHooks(",
            @"private static void InstallScopedTeamSynergyHooks(Harmony harmony)
        {
            HarmonyMethod replace = new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""ScopedTeamSynergyCalls"");
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(TableFlipItem), ""HandleHeatEffectsCR"")), transpiler: replace);
            harmony.Patch(AccessTools.Method(typeof(TableFlipItem), ""HandleRadialIndicator""), transpiler: replace);
            harmony.Patch(AccessTools.Method(typeof(GoopDefinitionModificationSynergyProcessor), ""Awake""), transpiler: replace);
            harmony.Patch(AccessTools.Method(typeof(BurningHandModifier), ""HandleProjectileMod""), transpiler: replace);
            harmony.Patch(AccessTools.Method(typeof(AmmoThresholdTransformation), ""GetAmmoPercentage""), transpiler: replace);
        }
        private static System.Collections.Generic.IEnumerable<CodeInstruction> ScopedTeamSynergyCalls(
            System.Collections.Generic.IEnumerable<CodeInstruction> instructions) { return instructions; }
        private void InstallMasteryStatusAndCollisionHooks(",masteryStatus+".scoped");
        reference[masteryStatus]=Parse(masteryStatus,msText);

        reference[killSynergy]=Parse(killSynergy,ReplaceOnce(reference[killSynergy].ToFullString(),"public partial class EtgMultiplayerPlugin\n    {",
            @"public partial class EtgMultiplayerPlugin
    {
        private sealed class KillSynergyCollision
        {
            public static void BeamPrefix(BasicBeamController __instance, out KillSynergyCollision __state) { __state = null; }
            public static void Prefix(Projectile __instance, CollisionData __0, out KillSynergyCollision __state) { __state = null; }
            public static void Finalizer(KillSynergyCollision __state) {}
        }",killSynergy+".collision"));

        string musicText=ReplaceOnce(reference[roomMusic].ToFullString(),"clientRoomMusicHooksReady = true;",
            @"harmony.Patch(AccessTools.Method(typeof(RoomHandler), ""DeregisterEnemy"", new[] { typeof(AIActor), typeof(bool) }),
                    transpiler: new HarmonyMethod(hooks, ""RoomClearedConsumersTranspiler""));
                clientRoomMusicHooksReady = true;",roomMusic+".clear");
        musicText=ReplaceOnce(musicText,"public partial class EtgMultiplayerPlugin\n    {",
            @"public partial class EtgMultiplayerPlugin
    {
        private static IEnumerable<CodeInstruction> RoomClearedConsumersTranspiler(IEnumerable<CodeInstruction> instructions) { return instructions; }",roomMusic+".handler");
        reference[roomMusic]=Parse(roomMusic,musicText);

        string expText=ReplaceOnce(reference[playerExplosion].ToFullString(),"using HarmonyLib;",
            "using Dungeonator;\nusing HarmonyLib;",playerExplosion+".using");
        expText=ReplaceOnce(expText,"catch (Exception error) { LogBoth(\"Player explosion iterator hook failed: \" + error.Message); }",
            @"catch (Exception error) { LogBoth(""Player explosion iterator hook failed: "" + error.Message); }
            harmony.Patch(AccessTools.Method(typeof(MinorBreakable), ""Break"", new Type[] { typeof(Vector2) }),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""DirectionalBreakRoomTranspiler""));",playerExplosion+".hook");
        expText=ReplaceOnce(expText,"PlayerExplosionDamageTranspiler(IEnumerable<CodeInstruction> original)",
            "PlayerExplosionDamageTranspiler(IEnumerable<CodeInstruction> original, MethodBase __originalMethod)",playerExplosion+".sig");
        expText=ReplaceOnce(expText,"public partial class EtgMultiplayerPlugin\n    {",
            @"public partial class EtgMultiplayerPlugin
    {
        private static IEnumerable<CodeInstruction> DirectionalBreakRoomTranspiler(IEnumerable<CodeInstruction> instructions) { return instructions; }",playerExplosion+".handler");
        reference[playerExplosion]=Parse(playerExplosion,expText);

        reference[modFile]=Parse(modFile,ReplaceOnce(reference[modFile].ToFullString(),"try { InstallTargetHooks(h); }",
            "TryInstallStartupHook(\"InstallBossRoomTargetingHooks\", () => InstallBossRoomTargetingHooks(h));\n            try { InstallTargetHooks(h); }",modFile+".bossTarget"));

        reference[bossTarget]=Parse(bossTarget,@"using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallBossRoomTargetingHooks(Harmony h)
        {
            var priest = new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""PriestWallRoomTranspiler"");
            h.Patch(AccessTools.Method(typeof(HighPriestMergoBehavior), ""ShootWallBulletScript""), transpiler: priest);
            h.Patch(AccessTools.Method(typeof(HighPriestSimpleMergoBehavior), ""ShootWallBulletScript""), transpiler: priest);
            var statue = new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""StatueRoomTargetTranspiler"");
            h.Patch(AccessTools.Method(typeof(BossStatueController), ""Update""), transpiler: statue);
            h.Patch(AccessTools.Method(typeof(BossStatuesStompBehavior), ""InitPositions""), transpiler: statue);
            h.Patch(AccessTools.Method(typeof(BossStatuesStompBehavior), ""UpdatePositions""), transpiler: statue);
        }
        private static IEnumerable<CodeInstruction> PriestWallRoomTranspiler(IEnumerable<CodeInstruction> original,
            ILGenerator generator, MethodBase __originalMethod) { return original; }
        private static IEnumerable<CodeInstruction> StatueRoomTargetTranspiler(IEnumerable<CodeInstruction> original,
            MethodBase __originalMethod) { return original; }
    }
}");
    }

    static void IncludeReviewedProjectileHooks(Dictionary<string,CompilationUnitSyntax> reference)
    {
        // #3340 (b76a2f633; rev2_p4_impact APPROVE): insert at installer ordinal 1;
        // the ten existing impact roles and their relative order remain pinned.
        const string impact="Presentation/EtgMultiplayerCompatProjectileImpactVfx.cs";
        string text=ReplaceOnce(reference[impact].ToFullString(),"using System.Reflection;",
            "using System.Reflection;\nusing System.Reflection.Emit;",impact+".using");
        text=ReplaceOnce(text,"MethodInfo tileImpact =",
            @"harmony.Patch(AccessTools.Method(typeof(Gun), ""ShootSingleProjectile""),
                transpiler: new HarmonyMethod(hooks, ""ObserveImpactSourceSpawn""));
            MethodInfo tileImpact =",impact+".hook");
        text=ReplaceOnce(text,"private void InstallCompatProjectileImpactVfxHooks(",
            @"public static IEnumerable<CodeInstruction> ObserveImpactSourceSpawn(IEnumerable<CodeInstruction> input) { return input; }
        private void InstallCompatProjectileImpactVfxHooks(",impact+".handler");
        reference[impact]=Parse(impact,text);

        // #3342 (fb2bb6f7a; rev6_p3_site7 APPROVE): two roles on the same
        // PostEvent(String, GameObject) selection, immediately after its original prefix.
        const string audio="Presentation/EtgMultiplayerAuthoredAudioPlayerImpactCapture.cs";
        text=ReplaceOnce(reference[audio].ToFullString(),"playerImpactHooksReady = true;",
            @"harmony.Patch(post, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""ProjectileAudioBefore""),
                    postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""ProjectileAudioAfter""));
                playerImpactHooksReady = true;",audio+".hooks");
        text=ReplaceOnce(text,"private void PlayerImpactAudioInstall(",
            @"private struct ProjectileAudioPost {}
        private static void ProjectileAudioBefore(string __0, GameObject __1, bool __runOriginal, out ProjectileAudioPost __state) { __state=default(ProjectileAudioPost); }
        private static void ProjectileAudioAfter(uint __result, bool __runOriginal, ProjectileAudioPost __state) {}
        private void PlayerImpactAudioInstall(",audio+".handlers");
        reference[audio]=Parse(audio,text);
        // #3361: add the paired pre-detach snapshot at the original Start ordinal.
        const string meshes="Presentation/EtgMultiplayerPlayerMeshes.cs";
        text=ReplaceOnce(reference[meshes].ToFullString(),@"postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(""PlayerTrailStarted""))",
            @"prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(""PlayerTrailStarting"")),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(""PlayerTrailStarted""))",meshes+".trailHook");
        text=ReplaceOnce(text,"public static void PlayerTrailStarted(TrailController __instance)",
            @"public static void PlayerTrailStarting(TrailController __instance, bool __runOriginal, out object __state) { __state=null; }
        public static void PlayerTrailStarted(TrailController __instance, bool __runOriginal, object __state)",meshes+".trailState");
        reference[meshes]=Parse(meshes,text);
        // #3400: one exact native void split target, after the existing player shot patch roles.
        const string shots="Gameplay/Combat/EtgMultiplayerPlayerShots.cs";
        text=ReplaceOnce(reference[shots].ToFullString(),"using System.Net;",
            "using System.Net;\nusing System.Reflection;\nusing System.Reflection.Emit;",shots+".using");
        text=ReplaceOnce(text,"if (verboseLogs)\n                LogBoth(\"ship projectile capture hooked=",
            @"MethodInfo derivedSpawn = AccessTools.Method(typeof(SpawnProjModifier), ""SpawnProjectile"",
                new[] { typeof(Projectile), typeof(Vector3), typeof(float), typeof(SpeculativeRigidbody) });
            if (derivedSpawn != null)
                harmony.Patch(derivedSpawn, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""ObserveInitializedDerivedShot""));
            else LogBoth(""SpawnProjModifier.SpawnProjectile missing: timely child capture disabled."");
            if (verboseLogs)
                LogBoth(""ship projectile capture hooked=",shots+".derivedHook");
        text=ReplaceOnce(text,"private void InstallPlayerShotHooks(",
            @"public static IEnumerable<CodeInstruction> ObserveInitializedDerivedShot(IEnumerable<CodeInstruction> instructions,
            ILGenerator generator) { return instructions; }
        private void InstallPlayerShotHooks(",shots+".handler");
        reference[shots]=Parse(shots,text);

        const string combat="Gameplay/Combat/EtgMultiplayerCombat.cs";
        text=ReplaceOnce(reference[combat].ToFullString(),"private static void InstallNativeCombatOwnerHooks(Harmony harmony)\n        {",
            @"private static class DawnCombatOwnerPatch
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) { return instructions; }
        }
        private static void InstallNativeCombatOwnerHooks(Harmony harmony)
        {
            HarmonyMethod dawnDamage = new HarmonyMethod(typeof(DawnCombatOwnerPatch), ""Transpiler"");
            harmony.Patch(AccessTools.Method(typeof(HammerOfDawnController), ""Start""), transpiler: dawnDamage);
            harmony.Patch(AccessTools.Method(typeof(HammerOfDawnController), ""Update""), transpiler: dawnDamage);",combat+".dawn");
        reference[combat]=Parse(combat,text);
        const string startup="Runtime/EtgMultiplayerMod.cs",beam="Presentation/EtgMultiplayerBeamImpact.cs";
        const string superhot="TryInstallStartupHook(\"InstallSuperhotHooks\", () => InstallSuperhotHooks(h));";
        reference[startup]=Parse(startup,ReplaceOnce(reference[startup].ToFullString(),superhot,
            "TryInstallStartupHook(\"InstallBeamImpactHooks\", () => InstallBeamImpactHooks(h));\n            "+superhot,startup+".beam"));
        reference.Add(beam,Parse(beam,@"using System; using System.Collections.Generic; using HarmonyLib; using UnityEngine;
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        private static void InstallBeamImpactHooks(Harmony harmony) {
            HarmonyMethod beforeDraw = new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""BeforeShadowBeamDraw"");
            harmony.Patch(AccessTools.Method(typeof(RaidenBeamController), ""LateUpdate""), prefix: beforeDraw);
            harmony.Patch(AccessTools.Method(typeof(ReverseBeamController), ""LateUpdate""), prefix: beforeDraw);
        }
        private static bool BeforeShadowBeamDraw(BeamController __instance) { return true; }
    }
}"));
    }

    // Compatibility wave: hand-authored deltas against the immutable reference, never
    // generated from the candidate. Preserve all other targets, slots, and startup order.
    static void IncludeReviewedCombatAndRewardHooks(Dictionary<string,CompilationUnitSyntax> reference)
    {
        const string npc="World/EtgMultiplayerNpcCoopFixes.cs", king="World/EtgMultiplayerNpcGunslingChallenge.cs",
            loot="World/EtgMultiplayerWorldLoot.cs", rooms="World/EtgMultiplayerRooms.cs",
            status="Gameplay/Combat/EtgMultiplayerStatusMorphKillSynergies.cs";
        const string target="prefix: new HarmonyMethod(hooks, \"NpcGunslingCheckRoomPrefix\"));";
        reference[npc]=Parse(npc,ReplaceOnce(reference[npc].ToFullString(),target,target+@"
            harmony.Patch(AccessTools.DeclaredMethod(typeof(CheckGunslingChallengeComplete), ""OnLateUpdate""),
                prefix: new HarmonyMethod(hooks, ""NpcGunslingLateUpdatePrefix""));",npc+".completion"));
        const string enter="public static void NpcGunslingChallengeEntered(";
        reference[king]=Parse(king,ReplaceOnce(reference[king].ToFullString(),enter,
            "public static bool NpcGunslingLateUpdatePrefix(CheckGunslingChallengeComplete __instance, bool ___m_success) { return true; }\n        "+enter,king+".completion"));
        const string plugin="public partial class EtgMultiplayerPlugin\n    {";
        const string heart="prefix: new HarmonyMethod(hooks.GetMethod(\"WorldHeartStoragePrefix\")));";
        var drops=ReplaceOnce(reference[loot].ToFullString(),heart,heart+@"
            MethodInfo dogDrop = AccessTools.Method(typeof(DogItemFindBehavior), ""DelayedSpawnItem"");
            harmony.Patch(dogDrop, postfix: new HarmonyMethod(hooks, ""CaptureDogRoomClear""));
            harmony.Patch(AccessTools.EnumeratorMoveNext(dogDrop),
                transpiler: new HarmonyMethod(hooks, ""OwnerRoomClearDropTranspiler""));
            harmony.Patch(AccessTools.Method(typeof(SpawnItemOnRoomClearItem), ""RoomCleared""),
                transpiler: new HarmonyMethod(hooks, ""OwnerRoomClearDropTranspiler""));",loot+".drops");
        drops=ReplaceOnce(drops,"public static bool ClientWorldRewardGuard()",
            "public static bool ClientWorldRewardGuard(RoomHandler __instance)",loot+".room");
        reference[loot]=Parse(loot,ReplaceOnce(drops,plugin,plugin+@"
        private static IEnumerable<CodeInstruction> OwnerRoomClearDropTranspiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod) { return instructions; }",loot+".drop-handler"));
        const string roomLog="LogBoth(\"Per-room authority and remote room activation hooks applied.\");";
        var wave=ReplaceOnce(reference[rooms].ToFullString(),roomLog,
            @"harmony.Patch(AccessTools.Method(typeof(RoomHandler), ""TriggerReinforcementLayer""),
                postfix: new HarmonyMethod(hooks, ""YellowChamberReinforcementPostfix""));"+roomLog,rooms+".wave");
        reference[rooms]=Parse(rooms,ReplaceOnce(wave,plugin,plugin+@"
        private static void YellowChamberReinforcementPostfix(RoomHandler __instance, bool __result) {}",rooms+".wave-handler"));
        reference[status]=Parse(status,ReplaceOnce(reference[status].ToFullString(),
            "ClientEnemyStatusEffectPrefix(GameActor __instance, GameActorEffect __0,",
            "ClientEnemyStatusEffectPrefix(GameActor __instance, ref GameActorEffect __0,",status+".actor-effect"));
    }

    static void IncludeReviewedMechanismHooks(Dictionary<string,CompilationUnitSyntax> reference)
    {
        const string status="Gameplay/Combat/EtgMultiplayerStatusMorphKillSynergies.cs",
            keys="Gameplay/ItemsAndOther/Loot/EtgMultiplayerSharedKeys.cs", loot="World/EtgMultiplayerWorldLoot.cs";
        reference[status]=Parse(status,ReplaceOnce(reference[status].ToFullString(),
            "ClientBeamTransmogrifyPrefix(AIActor __instance)",
            "ClientBeamTransmogrifyPrefix(AIActor __instance, AIActor __0)",status+".beam"));
        const string shop="Type shopHooks = typeof(SharedKeyShopHooks);";
        var bottle=ReplaceOnce(reference[keys].ToFullString(),"using SharedKeyPolicy =",
            "using BottleContents = EmptyBottleItem.EmptyBottleContents;\nusing SharedKeyPolicy =",keys+".contents");
        bottle=ReplaceOnce(bottle,shop,shop+@"
            harmony.Patch(AccessTools.Method(typeof(GrappleModule), ""ImpactedRigidbody"", new Type[] { typeof(CollisionData) }),
                postfix: new HarmonyMethod(shopHooks, ""GrappleImpactPostfix""));",keys+".hook");
        const string shopClass="private static class SharedKeyShopHooks\n        {";
        bottle=ReplaceOnce(bottle,shopClass,shopClass+@"
            public static void GrappleImpactPostfix(GrappleModule __instance, CollisionData __0,
                ShopItemController ___m_impactedShopItem, PlayerController ___m_lastUser) {}",keys+".hit");
        bottle=ReplaceOnce(bottle,@"prefix: new HarmonyMethod(hooks, ""SharedKeyBottleFillPrefix""),
                postfix: new HarmonyMethod(hooks, ""SharedKeyBottleFillPostfix""));",@"prefix: new HarmonyMethod(hooks, ""SharedKeyBottleFillPrefix"") { priority = Priority.Last },
                postfix: new HarmonyMethod(hooks, ""DispenserBottlePostfix""));",keys+".fill");
        const string drink="prefix: new HarmonyMethod(hooks, \"SharedKeyBottleDrinkPrefix\"));";
        bottle=ReplaceOnce(bottle,drink,drink+@"
            harmony.Patch(AccessTools.Method(typeof(EmptyBottleItem), ""CopyStateFrom"", new Type[] { typeof(PlayerItem) }),
                postfix: new HarmonyMethod(hooks, ""SharedKeyBottleCopyPostfix""));",keys+".copy");
        reference[keys]=Parse(keys,ReplaceOnce(bottle,"public static void SharedKeyBottleFillPrefix(EmptyBottleItem __instance, PlayerController __0, out object __state)",@"
        public static void SharedKeyBottleCopyPostfix(EmptyBottleItem __instance, PlayerItem __0) {}
        private static void DispenserBottlePostfix(EmptyBottleItem __instance, bool __runOriginal) {}
        public static bool SharedKeyBottleFillPrefix(EmptyBottleItem __instance, PlayerController __0)",keys+".handlers"));
        const string cleared=@"harmony.Patch(AccessTools.Method(typeof(SpawnItemOnRoomClearItem), ""RoomCleared""),
                transpiler: new HarmonyMethod(hooks, ""OwnerRoomClearDropTranspiler""));";
        var drops=ReplaceOnce(reference[loot].ToFullString(),cleared,cleared+@"
            harmony.Patch(AccessTools.Method(typeof(ShovelGunModifier), ""HandleDig""),
                postfix: new HarmonyMethod(hooks, ""OwnerDigPostfix""));
            harmony.Patch(AccessTools.Method(typeof(EmptyBottleItem), ""ThrowContainedItem""),
                prefix: new HarmonyMethod(hooks, ""BottleThrowPrefix""), finalizer: new HarmonyMethod(hooks, ""BottleThrowFinalizer""));",loot+".generated");
        reference[loot]=Parse(loot,ReplaceOnce("using System.Collections;\n"+drops,"private static IEnumerable<CodeInstruction> OwnerRoomClearDropTranspiler(",@"
        private static void OwnerDigPostfix(Gun __0, ref IEnumerator __result) {}
        private static void BottleThrowPrefix(EmptyBottleItem __instance, PlayerController __0) {}
        private static void BottleThrowFinalizer(EmptyBottleItem __instance) {}
        private static void CaptureDogRoomClear(ref IEnumerator __result) {}
        private static IEnumerable<CodeInstruction> OwnerRoomClearDropTranspiler(",loot+".generated-handlers"));
        const string combat="Gameplay/Combat/EtgMultiplayerCombat.cs", rooms="World/EtgMultiplayerRooms.cs",
            environment="World/EtgMultiplayerEnvironment.cs", scene="World/EtgMultiplayerEnvironmentSceneObjects.cs",
            recovery="Session/EtgMultiplayerRecoveryState.cs", plugin="public partial class EtgMultiplayerPlugin\n    {";
        const string damage="LogBoth(\"HealthHaver damage authority hooks applied.\");";
        string hits=ReplaceOnce(reference[combat].ToFullString(),damage,@"harmony.Patch(AccessTools.Method(typeof(HealthHaver), ""ApplyDamageDirectional""),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""RemoteHitDamagePostfix""));
            "+damage,combat+".damage");
        reference[combat]=Parse(combat,ReplaceOnce(hits,plugin,plugin+@"
        private static void RemoteHitDamagePostfix(HealthHaver __instance, float __0) {}",combat+".remote"));
        const string seal="PatchRoomHook(harmony, \"WillSealOnEntry\", \"ClientWillSealOnEntry\");";
        string clear=ReplaceOnce(reference[rooms].ToFullString(),seal,seal+@"
            PatchRoomHook(harmony, ""RegisterEnemy"", ""BeginRoomClearCombat"");
            PatchRoomHook(harmony, ""NotifyPlayerRoomCleared"", ""SettleRoomClearSeats"");",rooms+".seats");
        reference[rooms]=Parse(rooms,ReplaceOnce(clear,plugin,plugin+@"
        private static void BeginRoomClearCombat(RoomHandler __instance, AIActor __0) {}
        private static bool SettleRoomClearSeats(RoomHandler __instance) { return true; }",rooms+".seat-handlers"));
        const string broken="harmony.Patch(AccessTools.Method(typeof(Chest), \"OnBroken\"),";
        reference[environment]=Parse(environment,ReplaceOnce(reference[environment].ToFullString(),broken,@"MethodInfo synergyChest = AccessTools.Method(typeof(Chest), ""HandleSynergyGambleChest"");
            harmony.Patch(synergyChest, postfix: new HarmonyMethod(hooks, ""ChestSynergyStarted""));
            harmony.Patch(AccessTools.EnumeratorMoveNext(synergyChest), transpiler: new HarmonyMethod(hooks, ""CoopChestModeTranspiler""));
            "+broken,environment+".synergy"));
        reference[scene]=Parse(scene,ReplaceOnce(reference[scene].ToFullString(),plugin,plugin+@"
        private static void ChestSynergyStarted(Chest __instance) {}",scene+".opener"));
        const string loaded="UnityEngine.SceneManagement.SceneManager.sceneLoaded += RecoveryChallengeSceneLoaded;";
        string temporary=loaded;
        foreach(string pair in new[]{"MachoBraceItem.HandleDamageBoost","MachoBraceSynergyProcessor.HandleDamageBoost",
            "ThrownGunPassiveItem.HandleDamageBoost","EyeOfTheTigerItem.HandleTimedKillStatBoost","RagePassiveItem.HandleRage",
            "NanomachinesItem.HandleRageCooldown","TableFlipItem.HandleRageCooldown","MotionTriggeredStatSynergyProcessor.Update"})
        {
            string[] parts=pair.Split('.');
            string target="AccessTools.Method(typeof("+parts[0]+"), \""+parts[1]+"\")";
            if(parts[1]!="Update") target="AccessTools.EnumeratorMoveNext("+target+")";
            temporary+="\n            harmony.Patch("+target+", transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), \"RecoveryTemporaryModifierTranspiler\"));";
        }
        string restore=ReplaceOnce(reference[recovery].ToFullString(),loaded,temporary,recovery+".temporary");
        reference[recovery]=Parse(recovery,ReplaceOnce("using System.Reflection.Emit;\nusing HarmonyLib;\n"+restore,plugin,plugin+@"
        private static IEnumerable<CodeInstruction> RecoveryTemporaryModifierTranspiler(IEnumerable<CodeInstruction> instructions) { return instructions; }",recovery+".temporary-handler"));
    }

    static void IncludeReviewedPickupAndScopeHooks(Dictionary<string,CompilationUnitSyntax> reference)
    {
        const string currency="Gameplay/ItemsAndOther/Economy/EtgMultiplayerCurrency.cs",
            installer="Gameplay/ItemsAndOther/Quest/EtgMultiplayerMasteryActiveItemHooks.cs",
            thrown="World/EtgMultiplayerEnvActionSendSynergies.cs",
            shadow="Presentation/EtgMultiplayerShadowPlayer.cs";
        reference[currency]=Parse(currency,ReplaceOnce(reference[currency].ToFullString(),
            "CurrencyPickupPostfix(CurrencyPickup __instance, PlayerController player)",
            "CurrencyPickupPostfix(CurrencyPickup __instance, PlayerController player, bool __runOriginal)",currency+".receipt"));

        string hooks=reference[installer].ToFullString();
        foreach(string role in new[]{"Prefix","Postfix"})
            hooks=ReplaceOnce(hooks,"new HarmonyMethod(hooks, \"ClientThrownGoopBounced"+role+"\")",
                "new HarmonyMethod(typeof(ClientBeeJarBounce), \"ClientThrownGoopBounced"+role+"\")",installer+"."+role);
        reference[installer]=Parse(installer,hooks);
        const string start="private static bool ClientThrownGoopBouncedPrefix(", end="private static bool ApplyThrownGoopTrapPrefix(";
        string bounce=ReplaceOnce(reference[thrown].ToFullString(),start,"private static class ClientBeeJarBounce { "+start,thrown+".prefix");
        reference[thrown]=Parse(thrown,ReplaceOnce(bounce,end,"} "+end,thrown+".postfix"));

        string beam=reference[shadow].ToFullString();
        foreach(string role in new[]{"Enter","Exit"})
            beam=ReplaceOnce(beam,"typeof(EtgMultiplayerPlugin).GetMethod(\"ShadowBeamEffect"+role+"\")",
                "typeof(ShadowBeamHooks).GetMethod(\"ShadowBeamEffect"+role+"\")",shadow+"."+role);
        const string enter="public static bool ShadowBeamEffectEnter(", after="private static void ForceDestroyShadowBeamRecursive(";
        beam=ReplaceOnce(beam,enter,"private static class ShadowBeamHooks { "+enter,shadow+".prefix");
        reference[shadow]=Parse(shadow,ReplaceOnce(beam,after,"} "+after,shadow+".finalizer"));
    }

    static void IncludeReviewedCompatibilityHooks(Dictionary<string,CompilationUnitSyntax> reference)
    {
        const string dock="Gameplay/ItemsAndOther/UI/EtgMultiplayerMinimapDockDrop.cs",
            cart="World/EtgMultiplayerMineCart.cs",
            npc="World/EtgMultiplayerNpcPersonalRewards.cs",
            punch="Gameplay/ItemsAndOther/Quest/EtgMultiplayerPunchoutStars.cs",
            blank="Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBlanks.cs",
            ghost="Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostForm.cs",
            hunt="Gameplay/ItemsAndOther/Quest/EtgMultiplayerHuntProgress.cs",
            death="Gameplay/Combat/EtgMultiplayerDeathSummary.cs",
            startup="Runtime/EtgMultiplayerMod.cs";
        const string installCart="private void InstallMineCartHooks(Harmony harmony)\n        {";
        reference[cart]=Parse(cart,ReplaceOnce(reference[cart].ToFullString(),installCart,
            @"public static bool MineCartRiderInputPrefix(MineCartController __instance, GameActor targetRider,
            float targetElapsed, PathMover ___m_pathMover) { return true; }
        "+installCart+@"
            harmony.Patch(AccessTools.Method(typeof(MineCartController), ""HandlePlayerRiderInput""),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod(""MineCartRiderInputPrefix"")));",cart+".rider-input"));
        reference[dock]=Parse(dock,ReplaceOnce(reference[dock].ToFullString(),
            "MinimapSelectDockItemPostfix(MinimapUIController __instance)",
            "MinimapSelectDockItemPostfix(MinimapUIController __instance, bool __runOriginal)",dock+".abi"));
        string chest=ReplaceOnce(reference[npc].ToFullString(),
            @"harmony.Patch(AccessTools.Method(typeof(Chest), ""SpewContentsOntoGround""),
                transpiler: new HarmonyMethod(hooks, ""NpcPersonalRewardSiteTranspiler""));",
            @"harmony.Patch(AccessTools.Method(typeof(Chest), ""SpewContentsOntoGround"", new Type[] { typeof(List<Transform>) }),
                ilmanipulator: new HarmonyMethod(hooks, ""NpcPersonalChestSpewILManipulator""));",npc+".chest-selector");
        chest=ReplaceOnce(chest,"public static IEnumerable<CodeInstruction> NpcPersonalRewardSiteTranspiler(",
            "public static void NpcPersonalChestSpewILManipulator(MonoMod.Cil.ILContext il) {}\n        public static IEnumerable<CodeInstruction> NpcPersonalRewardSiteTranspiler(",npc+".chest-handler");
        reference[npc]=Parse(npc,chest);
        reference[punch]=Parse(punch,ReplaceOnce(reference[punch].ToFullString(),
            "PunchoutDamageTranspiler(IEnumerable<CodeInstruction> instructions)",
            "PunchoutDamageTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)",punch+".abi"));
        reference[blank]=Parse(blank,ReplaceOnce(reference[blank].ToFullString(),
            "BlankRangeTranspiler(IEnumerable<CodeInstruction> instructions)",
            "BlankRangeTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)",blank+".abi"));
        reference[ghost]=Parse(ghost,ReplaceOnce(reference[ghost].ToFullString(),
            "GhostAnimationTranspiler(IEnumerable<CodeInstruction> original)",
            "GhostAnimationTranspiler(IEnumerable<CodeInstruction> original, MethodBase __originalMethod)",ghost+".abi"));
        reference[startup]=Parse(startup,ReplaceOnce(reference[startup].ToFullString(),
            @"TryInstallStartupHook(""HuntProgressPostfix"", () => h.Patch(AccessTools.Method(typeof(MonsterHuntProgress), ""ProcessKill""),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""HuntProgressPostfix"")));",
            @"TryInstallStartupHook(""HuntKillTranspiler"", () => h.Patch(AccessTools.Method(typeof(MonsterHuntProgress), ""ProcessKill""),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""HuntKillTranspiler"")));",startup+".hunt-role"));
        string huntSource=ReplaceOnce(reference[hunt].ToFullString(),"using System.Text;",
            "using System.Text;\nusing System.Reflection;\nusing System.Reflection.Emit;\nusing HarmonyLib;",hunt+".imports");
        huntSource=ReplaceOnce(huntSource,"public partial class EtgMultiplayerPlugin\n    {",
            @"public partial class EtgMultiplayerPlugin
    {
        public static IEnumerable<CodeInstruction> HuntKillTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator) { return instructions; }",hunt+".handler");
        reference[hunt]=Parse(hunt,huntSource);
        const string wheelAnchor="transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), \"PersonalPauseInputTranspiler\"));\n        }";
        reference[WheelFile]=Parse(WheelFile,ReplaceOnce(reference[WheelFile].ToFullString(),wheelAnchor,
            "transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), \"PersonalPauseInputTranspiler\"));\n            "+
            WheelStartup+"\n        }\n"+WheelOptionalMethods,WheelFile+".optional-guard"));
        reference[death]=Parse(death,ReplaceOnce(reference[death].ToFullString(),
            "DeathSummaryPagePostfix(AmmonomiconPageRenderer __instance)",
            "DeathSummaryPagePostfix(AmmonomiconPageRenderer __instance, bool __runOriginal)",death+".abi"));
    }

    static void ReviewedRoleFiveControls()
    {
        const string file="RoleFiveFixture.cs";
        const string source=@"using System; using System.Reflection; using HarmonyLib; using MonoMod.Cil;
namespace Fixture { class H {
    static void Start() { var h=new Harmony(""role-five"");
        h.Patch(AccessTools.Method(typeof(H),""Original"",Type.EmptyTypes),ilmanipulator:new HarmonyMethod(typeof(H),""Hook"")); }
    static void Original() {}
    static void Hook(ARGS) {}
}}";
        Func<string,Wiring> scan=args=>new Wiring(new Dictionary<string,CompilationUnitSyntax>{
            {file,Parse(file,source.Replace("ARGS",args))}},new[]{"Fixture.H.Start"});
        foreach(string positive in new[]{"ILContext il","ILContext il, MethodBase original"})
        {
            var w=scan(positive);
            Require(w.Rows.Count==1 && w.RoleCounts[5]==1 && !w.Errors.Any(),"valid ILManipulator rejected: "+positive);
        }
        foreach(string negative in new[]{"","MethodBase original","ILContext il, ILContext other",
            "ILContext il, MethodBase original, MethodBase duplicate","ILContext il, string wrong",
            "MethodBase original, ILContext il","ILContext il, ref MethodBase original"})
        {
            var w=scan(negative);
            Require(w.Errors.Any(e=>e.Contains("invalid ilmanipulator ABI")),"invalid ILManipulator escaped: "+negative);
        }
        Console.WriteLine("REVIEWED ILMANIPULATOR ABI 2 positive / 7 negative controls.");
    }

    static void IncludeReviewed20261225Hooks(Dictionary<string,CompilationUnitSyntax> reference)
    {
        const string rooms="World/EtgMultiplayerRooms.cs",
            tilemapPhysics="World/EtgMultiplayerRoomTilemapPhysics.cs",
            loot="World/EtgMultiplayerWorldLoot.cs";
        reference[rooms]=Parse(rooms,ReplaceOnce(reference[rooms].ToFullString(),
            "LogBoth(\"Per-room authority and remote room activation hooks applied.\");",
            "InstallRoomTilemapPhysicsHooks(harmony);\n            LogBoth(\"Per-room authority and remote room activation hooks applied.\");",
            rooms+".tilemap-physics"));
        string lootSrc=ReplaceOnce(reference[loot].ToFullString(),
            "InstallPatch(harmony, \"DebrisObject.MaybeRespawnIfImportant\", maybeRespawn,\r\n                    \"ClientDebrisRespawnPrefix\", null);".Replace("\r\n","\n"),
            "harmony.Patch(maybeRespawn,\n                    prefix: new HarmonyMethod(hooks.GetMethod(\"ClientDebrisRespawnPrefix\")),\n                    finalizer: new HarmonyMethod(hooks.GetMethod(\"ClientDebrisRespawnFinalizer\")));",
            loot+".pitfall-hook");
        lootSrc=ReplaceOnce(lootSrc,
            "public static bool ClientDebrisRespawnPrefix(DebrisObject __instance)",
            "public static Exception ClientDebrisRespawnFinalizer(Exception __exception, PersonalCoinRespawnGuard __state) { return __exception; }\n        public static bool ClientDebrisRespawnPrefix(DebrisObject __instance, out PersonalCoinRespawnGuard __state)",
            loot+".pitfall-handlers");
        reference[loot]=Parse(loot,lootSrc);
        reference["Gameplay/ItemsAndOther/Economy/EtgMultiplayerPersonalCoinRules.cs"]=Parse(
            "Gameplay/ItemsAndOther/Economy/EtgMultiplayerPersonalCoinRules.cs",
            reference["Gameplay/ItemsAndOther/Economy/EtgMultiplayerPersonalCoinRules.cs"].ToFullString()
            + "\nnamespace EtgMultiplayer { public struct PersonalCoinRespawnGuard {} }");
        const string activeHooks="Gameplay/ItemsAndOther/Quest/EtgMultiplayerMasteryActiveItemHooks.cs",
            sustained="Gameplay/ItemsAndOther/Items/EtgMultiplayerItemSustainedTxns.cs",
            masteryTrap="World/EtgMultiplayerMasteryTrapAndReplayHooks.cs",
            decoySync="Gameplay/ItemsAndOther/Items/EtgMultiplayerDecoySync.cs",
            compAdmission="Gameplay/Combat/EtgMultiplayerCompanionAdmission.cs",
            compWorldReady="Gameplay/Combat/EtgMultiplayerCompanionWorldReady.cs";
        reference[compAdmission]=Parse(compAdmission,ReplaceOnce(reference[compAdmission].ToFullString(),
            "h.Patch(target, transpiler: new HarmonyMethod(AccessTools.Method(\n                    typeof(EtgMultiplayerPlugin), \"CompanionCreationTranspiler\")));\n            }",
            "h.Patch(target, transpiler: new HarmonyMethod(AccessTools.Method(\n                    typeof(EtgMultiplayerPlugin), \"CompanionCreationTranspiler\")));\n            }\n            InstallCompanionWorldReadyHooks(h);",
            compAdmission+".companion-world-ready"));
        reference[compWorldReady]=Parse(compWorldReady,@"using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallCompanionWorldReadyHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(CompanionSynergyProcessor), ""Update""),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""CompanionSynergyProcessorUpdatePrefix""));
            harmony.Patch(AccessTools.Method(typeof(CompanionItem), ""Update""),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""CompanionItemUpdatePrefix""));
            harmony.Patch(AccessTools.Method(typeof(OrbitalSynergyProcessor), ""Update""),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""OrbitalSynergyProcessorUpdatePrefix""));
            harmony.Patch(AccessTools.Method(typeof(CompanionItem), ""CreateCompanion""),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""CompanionItemCreateCompanionPrefix""));
            harmony.Patch(AccessTools.Method(typeof(CompanionItem), ""HandleNewFloor""),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""CompanionItemHandleNewFloorPrefix""));
            harmony.Patch(AccessTools.Method(typeof(CompanionSynergyProcessor), ""HandleNewFloor""),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""CompanionSynergyHandleNewFloorPrefix""));
        }

        public static bool CompanionItemCreateCompanionPrefix(CompanionItem __instance) { return true; }
        public static bool CompanionItemHandleNewFloorPrefix(CompanionItem __instance, PlayerController __0) { return true; }
        public static bool CompanionSynergyHandleNewFloorPrefix(CompanionSynergyProcessor __instance, PlayerController __0) { return true; }
        public static bool CompanionSynergyProcessorUpdatePrefix(CompanionSynergyProcessor __instance) { return true; }
        public static bool CompanionItemUpdatePrefix(CompanionItem __instance) { return true; }
        public static bool OrbitalSynergyProcessorUpdatePrefix() { return true; }
    }
}");
        reference[activeHooks]=Parse(activeHooks,ReplaceOnce(reference[activeHooks].ToFullString(),
            "MethodInfo decoyOnBreak =",
            "harmony.Patch(AccessTools.Method(typeof(Decoy), \"HandlePreRigidbodyCollision\"), transpiler: new HarmonyMethod(hooks, \"DecoySynergyTranspiler\"));\n            MethodInfo decoyOnBreak =",
            activeHooks+".decoy-collision"));
        reference[activeHooks]=Parse(activeHooks,ReplaceOnce(reference[activeHooks].ToFullString(),
            "harmony.Patch(decoyOnBreak, prefix: new HarmonyMethod(hooks, \"ClientMineOrDecoyAuthorityPrefix\"));",
            "harmony.Patch(decoyOnBreak,\n                    prefix: new HarmonyMethod(hooks, \"ClientMineOrDecoyAuthorityPrefix\"),\n                    postfix: new HarmonyMethod(hooks, \"HostDecoyOnBreakPostfix\"), transpiler: new HarmonyMethod(hooks, \"DecoySynergyTranspiler\"));\n            }\n            MethodInfo decoyOnDestroy = AccessTools.Method(typeof(Decoy), \"OnDestroy\", Type.EmptyTypes);\n            if (decoyOnDestroy != null)\n            {\n                harmony.Patch(decoyOnDestroy, prefix: new HarmonyMethod(hooks, \"HostDecoyOnDestroyPrefix\"));",
            activeHooks+".decoy-lifecycle"));
        reference[masteryTrap]=Parse(masteryTrap,ReplaceOnce(reference[masteryTrap].ToFullString(),
            "harmony.Patch(tryReplayEnv, prefix: new HarmonyMethod(hooks, \"TryReplayShopStealableTrapPrefix\"));",
            "harmony.Patch(tryReplayEnv, prefix: new HarmonyMethod(hooks, \"TryReplayShopStealableTrapPrefix\"));\n                harmony.Patch(tryReplayEnv, prefix: new HarmonyMethod(hooks, \"TryReplayDecoyEntityTrapPrefix\"));",
            masteryTrap+".decoy-replay"));
        reference[sustained]=Parse(sustained,ReplaceOnce(reference[sustained].ToFullString(),
            "private static bool ApplyDecoySpawnTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,\n            uint txn, PeerHandle source, Vector2 position, byte direction)",
            "private static bool ApplyDecoySpawnTrapPrefix(EtgMultiplayerPlugin __instance, int id, int slot,\n            uint txn, PeerHandle source, Vector2 position, byte direction, byte[] packet)",
            sustained+".decoy-spawn-packet"));
        reference[decoySync]=Parse(decoySync,@"using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static IEnumerable<CodeInstruction> DecoySynergyTranspiler(IEnumerable<CodeInstruction> instructions) { return instructions; }
        private static void HostDecoyOnBreakPostfix(Decoy __instance) {}
        private static void HostDecoyOnDestroyPrefix(Decoy __instance) {}
        private static bool TryReplayDecoyEntityTrapPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __result) { return true; }
    }
}");
        reference[tilemapPhysics]=Parse(tilemapPhysics,@"using System;
using Dungeonator;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public struct RoomTilemapQueryState {}
        private void InstallRoomTilemapPhysicsHooks(Harmony harmony)
        {
            harmony.Patch(
                AccessTools.Method(typeof(PhysicsEngine), ""GetTile"", new Type[] {
                    typeof(int), typeof(int), typeof(tk2dTileMap), typeof(int), typeof(string), typeof(DungeonData) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""RoomTilemapPhysicsGetTilePrefix""),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""RoomTilemapPhysicsGetTileFinalizer""));
        }

        public static void RoomTilemapPhysicsGetTilePrefix(
            PhysicsEngine __instance,
            int __0, int __1,
            ref tk2dTileMap __2, ref int __3,
            string __4, DungeonData __5,
            out RoomTilemapQueryState __state)
        {
            __state = default(RoomTilemapQueryState);
        }

        public static Exception RoomTilemapPhysicsGetTileFinalizer(
            PhysicsEngine __instance, Exception __exception, RoomTilemapQueryState __state)
        {
            return __exception;
        }
    }
}");
    }

    static void ContractGate(IDictionary<string,CompilationUnitSyntax> roots,Dictionary<string,string> pinned,string startupError)
    {
        int negatives=ContractControls();
        TypeContextControls();
        negatives++;
        int registryNegatives=RegistryControls();
        var audited=ReviewedReflection.Concat(ReviewedUncalled).Select(WithoutFile).ToArray();
        Require(audited.Select(s=>string.Join("\t",s.Split('\t').Take(3))).Distinct(StringComparer.Ordinal).Count()==audited.Length,
            "invalid audited registry: duplicate semantic patch identity");
        // Inputs are different trust domains: an immutable, named Git tree and
        // the working tree. Compare complete ordered records, never two totals.
        const string commit="b57e3718231dd762876c1db361d9f23c96f45a0c";
        var referenceRoots=pinned.ToDictionary(p=>p.Key,p=>Parse(p.Key,p.Value),StringComparer.Ordinal);
        MuncherRegistryControls(referenceRoots);
        IncludeReviewedRoomHooks(referenceRoots);
        IncludeReviewedProjectileHooks(referenceRoots);
        IncludeReviewedCompatibilityHooks(referenceRoots);
        IncludeReviewedCombatAndRewardHooks(referenceRoots);
        IncludeReviewedMechanismHooks(referenceRoots);
        // Minimap click-teammate-to-teleport: reviewed hover postfix on MinimapUIController.SelectNearbyTeleportIcon.
        const string minimapFile="Gameplay/ItemsAndOther/UI/EtgMultiplayerMinimap.cs";
        const string teammateTpFile="Gameplay/ItemsAndOther/UI/EtgMultiplayerMinimapTeammateTeleport.cs";
        referenceRoots[minimapFile]=Parse(minimapFile,ReplaceOnce(referenceRoots[minimapFile].ToFullString(),
            "LogBoth(\"Minimap coop hooks installed (\" + patched + \"/3 methods).\");",
            "InstallMinimapTeammateTeleportHook(harmony);\n                LogBoth(\"Minimap coop hooks installed (\" + patched + \"/3 methods).\");",
            minimapFile+".teammateTp"));
        referenceRoots[teammateTpFile]=Parse(teammateTpFile,@"
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        private void InstallMinimapTeammateTeleportHook(Harmony harmony) {
            if (harmony == null) return;
            MethodInfo selectIcon = AccessTools.Method(typeof(MinimapUIController), ""SelectNearbyTeleportIcon"", new Type[] { typeof(Vector2) });
            if (selectIcon == null) return;
            harmony.Patch(selectIcon, postfix: new HarmonyMethod(
                typeof(EtgMultiplayerPlugin).GetMethod(""MinimapSelectTeammateTeleportPostfix"",
                    BindingFlags.NonPublic | BindingFlags.Static)));
        }
        private static void MinimapSelectTeammateTeleportPostfix(MinimapUIController __instance, Vector2 __0) {}
    }
}");
        // #3661: bind the normal board entry with its current layout and screen types.
        const string modes="Session/EtgMultiplayerDifficultyModes.cs";
        referenceRoots[modes]=Parse(modes,ReplaceOnce(referenceRoots[modes].ToFullString(),
            @"AccessTools.Method(typeof(EtgMultiplayerPlugin), ""LayoutRuleCard"")",
            @"AccessTools.Method(typeof(EtgMultiplayerPlugin), ""LayoutSteamBoard"")",modes+".challenge"));
        // The old board implementation is no longer the plugin entry. Project the
        // wrapper in the menu's import scope, with the namespace-level layout type.
        const string panel="Session/EtgMultiplayerLobbyPanel.cs";
        referenceRoots[panel]=Parse(panel,ReplaceOnce(referenceRoots[panel].ToFullString(),
            "LayoutSteamBoard(LobbyLayout page, float w, Vector2 screen, float s)",
            "LayoutSteamBoardPresentation(LobbyLayout page, float w, Vector2 screen, float s)",panel+".board-implementation"));
        const string menu="Gameplay/ItemsAndOther/UI/EtgMultiplayerMenu.cs";
        referenceRoots[menu]=Parse(menu,referenceRoots[menu].ToFullString()+@"
namespace EtgMultiplayer
{
    internal struct LobbyLayout {}
    public partial class EtgMultiplayerPlugin
    {
        private void LayoutSteamBoard(EtgMultiplayer.LobbyLayout page, float w, UnityEngine.Vector2 screen, float s) {}
    }
}");
        // #3546: both native dynamic speed writers use the same store-site scaling hook.
        const string scaling="Session/EtgMultiplayerDifficultyScaling.cs";
        const string speedHook=@"postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""DifficultyDynamicSpeedPostfix""));";
        const string scaleSpeed=@"transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""DifficultyDynamicSpeedTranspiler""));";
        string speedHooks=ReplaceOnce(referenceRoots[scaling].ToFullString(),speedHook,scaleSpeed+@"
            h.Patch(AccessTools.Method(typeof(KeybulletFleeBehavior), ""Flee"", Type.EmptyTypes),
                "+scaleSpeed,scaling+".speed");
        const string levelHook="private static IEnumerable<CodeInstruction> DifficultyLevelTranspiler";
        referenceRoots[scaling]=Parse(scaling,ReplaceOnce(speedHooks,levelHook,
            @"private static IEnumerable<CodeInstruction> DifficultyDynamicSpeedTranspiler(IEnumerable<CodeInstruction> instructions) { return instructions; }
        "+levelHook,scaling+".speed-signature"));
        // #3526: only the player's poison decay decision changes on friendly goop.
        const string goop="Gameplay/ItemsAndOther/Goop/EtgMultiplayerGoopCaptureHooks.cs";
        const string stepHook=@"transpiler: new HarmonyMethod(GetType().GetMethod(""GoopPlayerStepTranspiler"")));";
        string goopHooks=ReplaceOnce(referenceRoots[goop].ToFullString(),stepHook,stepHook+@"
            harmony.Patch(AccessTools.Method(typeof(PlayerController), ""LateUpdate"", Type.EmptyTypes),
                transpiler: new HarmonyMethod(GetType(), ""GoopPoisonMeterTranspiler""));",goop+".poison");
        const string installGoop="private void InstallGoopHooks(Harmony harmony)";
        referenceRoots[goop]=Parse(goop,ReplaceOnce(goopHooks,installGoop,
            @"public static IEnumerable<CodeInstruction> GoopPoisonMeterTranspiler(IEnumerable<CodeInstruction> instructions) { return instructions; }
        "+installGoop,goop+".poison-signature"));
        IncludeReviewedPickupAndScopeHooks(referenceRoots);
        IncludeReviewed20261225Hooks(referenceRoots);
        const string generation="Gameplay/ItemsAndOther/Traversal/EtgMultiplayerGenerationAuthority.cs";
        const string lastRoomHook=@"PatchGenAuth(harmony, AccessTools.Method(stats, ""QueryRoomEncountered"", new Type[] { typeof(PrototypeDungeonRoom) }), self, ""GenAuthOverrideRoomProto"");";
        string chestHooks=ReplaceOnce("using System.Reflection.Emit;"+referenceRoots[generation].ToFullString(), lastRoomHook, lastRoomHook+@"
            harmony.Patch(AccessTools.Method(typeof(RewardManager), ""GenerationSpawnRewardChestAt""),
                transpiler: new HarmonyMethod(self, ""GenerationChestTranspiler""));
            harmony.Patch(AccessTools.Method(typeof(Dungeonator.DungeonPlaceable), ""InstantiateObject"", new Type[] {
                typeof(Dungeonator.RoomHandler), typeof(IntVector2), typeof(int).MakeByRefType(), typeof(int), typeof(bool), typeof(bool) }),
                transpiler: new HarmonyMethod(self, ""GenerationChestVariantTranspiler""));
            harmony.Patch(AccessTools.Method(typeof(FloorChestPlacer), ""ConfigureOnPlacement""),
                transpiler: new HarmonyMethod(self, ""GenerationChestLockTranspiler""));", generation+".chest");
        referenceRoots[generation]=Parse(generation,ReplaceOnce(chestHooks,"private void InstallGenerationAuthorityHooks(Harmony harmony)",
            @"private static IEnumerable<CodeInstruction> GenerationChestTranspiler(IEnumerable<CodeInstruction> instructions) { return instructions; }
        private static IEnumerable<CodeInstruction> GenerationChestVariantTranspiler(IEnumerable<CodeInstruction> instructions) { return instructions; }
        private static IEnumerable<CodeInstruction> GenerationChestLockTranspiler(IEnumerable<CodeInstruction> instructions) { return instructions; }
        private void InstallGenerationAuthorityHooks(Harmony harmony)", generation+".chest-signature"));
        // v0.419.3: reviewed hooks for JK-47 shadow reload fear and floor shrine differentiator sync.
        const string shadowFile="Presentation/EtgMultiplayerShadowPlayer.cs";
        referenceRoots[shadowFile]=Parse(shadowFile,ReplaceOnce(
            ReplaceOnce(referenceRoots[shadowFile].ToFullString(),
                "internal static bool IsShadowPlayer(GameActor actor)",
                "public static bool ShadowScareEnemiesUpdatePrefix(ScareEnemiesModifier __instance) { return false; }\n        internal static bool IsShadowPlayer(GameActor actor)",
                shadowFile+".scareHandler"),
            @"MethodInfo contKb = AccessTools.Method(typeof(KnockbackDoer), ""ApplyContinuousKnockback"",",
            @"MethodInfo scareUpdate = AccessTools.Method(typeof(ScareEnemiesModifier), ""Update"");
            MethodInfo scarePrefix = typeof(EtgMultiplayerPlugin).GetMethod(""ShadowScareEnemiesUpdatePrefix"");
            if (scareUpdate != null && scarePrefix != null)
            {
                harmony.Patch(scareUpdate, prefix: new HarmonyMethod(scarePrefix));
                count++;
            }
            MethodInfo contKb = AccessTools.Method(typeof(KnockbackDoer), ""ApplyContinuousKnockback"",",
            shadowFile+".scareInstall"));
        const string genAuthFile="Gameplay/ItemsAndOther/Traversal/EtgMultiplayerGenerationAuthority.cs";
        referenceRoots[genAuthFile]=Parse(genAuthFile,ReplaceOnce(
            ReplaceOnce(
                ReplaceOnce(referenceRoots[genAuthFile].ToFullString(),
                    "private static bool TryParseGenAuthNum(string text, out float value)",
                    "public static bool GenAuthOverrideEncounterDiff(string encounterGuid, bool ignoreDifferentiator, ref int __result) { return false; }\n        public static bool GenAuthOverrideRoomDiff(PrototypeDungeonRoom prototype, ref int __result) { return false; }\n        public static bool GenAuthOverrideFlowDiff(string flowName, ref int __result) { return false; }\n        private static bool TryParseGenAuthNum(string text, out float value)",
                    genAuthFile+".diffHandlers"),
                @"PatchGenAuth(harmony, AccessTools.Method(stats, ""QueryEncounterable"", new Type[] { typeof(EncounterTrackable) }), self, ""GenAuthOverrideEncounterTrackable"");",
                @"PatchGenAuth(harmony, AccessTools.Method(stats, ""QueryEncounterable"", new Type[] { typeof(EncounterTrackable) }), self, ""GenAuthOverrideEncounterTrackable"");
            PatchGenAuth(harmony, AccessTools.Method(stats, ""QueryEncounterableDifferentiator"", new Type[] { typeof(string), typeof(bool) }), self, ""GenAuthOverrideEncounterDiff"");",
                genAuthFile+".encDiff"),
            @"PatchGenAuth(harmony, AccessTools.Method(stats, ""QueryRoomEncountered"", new Type[] { typeof(PrototypeDungeonRoom) }), self, ""GenAuthOverrideRoomProto"");",
            @"PatchGenAuth(harmony, AccessTools.Method(stats, ""QueryRoomEncountered"", new Type[] { typeof(PrototypeDungeonRoom) }), self, ""GenAuthOverrideRoomProto"");
            PatchGenAuth(harmony, AccessTools.Method(stats, ""QueryRoomDifferentiator"", new Type[] { typeof(PrototypeDungeonRoom) }), self, ""GenAuthOverrideRoomDiff"");
            PatchGenAuth(harmony, AccessTools.Method(stats, ""QueryFlowDifferentiator"", new Type[] { typeof(string) }), self, ""GenAuthOverrideFlowDiff"");",
            genAuthFile+".roomFlowDiff"));
        const string layoutBarrierFile="Gameplay/ItemsAndOther/Traversal/EtgMultiplayerLayoutBarrier.cs";
        referenceRoots[layoutBarrierFile]=Parse(layoutBarrierFile,ReplaceOnce(
            ReplaceOnce(
                ReplaceOnce(
                    ReplaceOnce(referenceRoots[layoutBarrierFile].ToFullString(),
                        @"PatchDiag(harmony, AccessTools.Method(stats, ""QueryEncounterable"", new Type[] { typeof(EncounterTrackable) }), self, ""GenDiagEncounterTrackable"");",
                        @"PatchDiag(harmony, AccessTools.Method(stats, ""QueryEncounterable"", new Type[] { typeof(EncounterTrackable) }), self, ""GenDiagEncounterTrackable"");
            PatchDiag(harmony, AccessTools.Method(stats, ""QueryEncounterableDifferentiator"", new Type[] { typeof(string), typeof(bool) }), self, ""GenDiagEncounterDiff"");",
                        layoutBarrierFile+".encDiff"),
                    @"PatchDiag(harmony, AccessTools.Method(stats, ""QueryRoomEncountered"", new Type[] { typeof(PrototypeDungeonRoom) }), self, ""GenDiagRoomProto"");",
                    @"PatchDiag(harmony, AccessTools.Method(stats, ""QueryRoomEncountered"", new Type[] { typeof(PrototypeDungeonRoom) }), self, ""GenDiagRoomProto"");
            PatchDiag(harmony, AccessTools.Method(stats, ""QueryRoomDifferentiator"", new Type[] { typeof(PrototypeDungeonRoom) }), self, ""GenDiagRoomDiff"");
            PatchDiag(harmony, AccessTools.Method(stats, ""QueryFlowDifferentiator"", new Type[] { typeof(string) }), self, ""GenDiagFlowDiff"");",
                    layoutBarrierFile+".roomFlowDiff"),
                @"public static void GenDiagEncounterTrackable(EncounterTrackable et, int __result) { if (genDiagOpen && unlockCheckReadDepth == 0) GenDiagRecord(""E:"" + (et == null ? ""null"" : et.EncounterGuid), __result.ToString()); }",
                @"public static void GenDiagEncounterTrackable(EncounterTrackable et, int __result) { if (genDiagOpen && unlockCheckReadDepth == 0) GenDiagRecord(""E:"" + (et == null ? ""null"" : et.EncounterGuid), __result.ToString()); }
        public static void GenDiagEncounterDiff(string encounterGuid, bool ignoreDifferentiator, int __result) {}",
                layoutBarrierFile+".encDiffHandler"),
            @"public static void GenDiagRoomProto(PrototypeDungeonRoom prototype, int __result) { if (genDiagOpen && unlockCheckReadDepth == 0) GenDiagRecord(""R:"" + (prototype == null ? ""null"" : prototype.GUID), __result.ToString()); }",
            @"public static void GenDiagRoomProto(PrototypeDungeonRoom prototype, int __result) { if (genDiagOpen && unlockCheckReadDepth == 0) GenDiagRecord(""R:"" + (prototype == null ? ""null"" : prototype.GUID), __result.ToString()); }
        public static void GenDiagRoomDiff(PrototypeDungeonRoom prototype, int __result) {}
        public static void GenDiagFlowDiff(string flowName, int __result) {}",
            layoutBarrierFile+".roomFlowDiffHandler"));
        // v0.419.4: reviewed postfix on Decoy.AttractEnemies to redirect remote-targeted enemies.
        const string decoySyncFile="Gameplay/ItemsAndOther/Items/EtgMultiplayerDecoySync.cs";
        referenceRoots[decoySyncFile]=Parse(decoySyncFile,
            "using Dungeonator;\n" + referenceRoots[decoySyncFile].ToFullString() + @"
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        private static void HostDecoyAttractEnemiesPostfix(Decoy __instance, RoomHandler __0) {}
    }
}");
        const string masteryActiveFile="Gameplay/ItemsAndOther/Quest/EtgMultiplayerMasteryActiveItemHooks.cs";
        referenceRoots[masteryActiveFile]=Parse(masteryActiveFile,ReplaceOnce(
            referenceRoots[masteryActiveFile].ToFullString(),
            @"MethodInfo decoyOnDestroy = AccessTools.Method(typeof(Decoy), ""OnDestroy"", Type.EmptyTypes);",
            @"MethodInfo decoyAttract = AccessTools.Method(typeof(Decoy), ""AttractEnemies"", new Type[] { typeof(RoomHandler) });
            if (decoyAttract != null)
            {
                harmony.Patch(decoyAttract, postfix: new HarmonyMethod(hooks, ""HostDecoyAttractEnemiesPostfix""));
            }
            MethodInfo decoyOnDestroy = AccessTools.Method(typeof(Decoy), ""OnDestroy"", Type.EmptyTypes);",
            masteryActiveFile+".decoyAttract"));
        // v0.419.6: reviewed KnifeShieldEffect client blade collision & OnPreCollision hooks, plus GunGoopIntent priorities.
        const string knifeFile="Gameplay/ItemsAndOther/Weapons/EtgMultiplayerKnifeDamage.cs";
        referenceRoots[knifeFile]=Parse(knifeFile,ReplaceOnce(
            ReplaceOnce(
                referenceRoots[knifeFile].ToFullString(),
                @"harmony.Patch(AccessTools.Method(typeof(KnifeShieldEffect), ""Initialize""),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""KnifeShieldInitialized""));",
                @"MethodInfo preCollision = AccessTools.Method(typeof(KnifeShieldEffect), ""OnPreCollision"");
            if (preCollision != null)
            {
                harmony.Patch(preCollision, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""KnifeShieldOnPreCollisionPrefix""));
            }
            harmony.Patch(AccessTools.Method(typeof(KnifeShieldEffect), ""Initialize""),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""KnifeShieldInitialized""));
            harmony.Patch(AccessTools.Method(typeof(KnifeShieldEffect), ""Initialize""),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), ""KnifeShieldClientBladeCollisionPostfix""));",
                knifeFile+".clientBladeInstall") + @"
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        private static void KnifeShieldClientBladeCollisionPostfix(PlayerController __0, SpeculativeRigidbody[] ___m_knives) {}
        private static bool KnifeShieldOnPreCollisionPrefix(SpeculativeRigidbody __2) { return true; }
    }
}",
            "using UnityEngine;", "using UnityEngine;", knifeFile+".noop"));
        const string gunGoopFile="Gameplay/ItemsAndOther/Goop/EtgMultiplayerGunGoopIntent.cs";
        referenceRoots[gunGoopFile]=Parse(gunGoopFile,ReplaceOnce(
            ReplaceOnce(
                ReplaceOnce(referenceRoots[gunGoopFile].ToFullString(),
                    "public static void Line(Vector2 __0, Vector2 __1)",
                    "[HarmonyPriority(Priority.First + 100)]\n            public static void Line(Vector2 __0, Vector2 __1)",
                    gunGoopFile+".linePrio"),
                "public static void Circle(Vector2 __0)",
                "[HarmonyPriority(Priority.First + 100)]\n            public static void Circle(Vector2 __0)",
                gunGoopFile+".circlePrio"),
            "public static void Points(List<Vector2> __0)",
            "[HarmonyPriority(Priority.First + 100)]\n            public static void Points(List<Vector2> __0)",
            gunGoopFile+".pointsPrio"));
        // Casey/shadow-owner reflected bullet NRE fix: NetworkDamagePrefix sanitizes ref string sourceName when SecondaryPlayer is null.
        const string combatDamageFile="Gameplay/Combat/EtgMultiplayerCombat.cs";
        referenceRoots[combatDamageFile]=Parse(combatDamageFile,ReplaceOnce(
            referenceRoots[combatDamageFile].ToFullString(),
            "public static bool NetworkDamagePrefix(HealthHaver __instance, float damage, Vector2 direction,\n            string sourceName,",
            "public static bool NetworkDamagePrefix(HealthHaver __instance, float damage, Vector2 direction,\n            ref string sourceName,",
            combatDamageFile+".networkDamagePrefixRefSourceName"));
        // v0.421.0: reviewed shop steal isolation hook and Trident radial slow visual replay hook.
        const string masteryActiveFile421="Gameplay/ItemsAndOther/Quest/EtgMultiplayerMasteryActiveItemHooks.cs";
        string masteryActiveSrc421=ReplaceOnce(referenceRoots[masteryActiveFile421].ToFullString(),
            "harmony.Patch(shopStealableUpdate, postfix: new HarmonyMethod(hooks, \"HostShopStealableSyncPostfix\"));\n            }",
            "harmony.Patch(shopStealableUpdate, postfix: new HarmonyMethod(hooks, \"HostShopStealableSyncPostfix\"));\n            }\n            MethodInfo shopSetStealable = AccessTools.Method(typeof(BaseShopController), \"SetCapableOfBeingStolenFrom\", new Type[] { typeof(bool), typeof(string), typeof(float?) });\n            if (shopSetStealable != null) { harmony.Patch(shopSetStealable, prefix: new HarmonyMethod(hooks, \"ShopSetCapableOfBeingStolenFromPrefix\")); }",
            masteryActiveFile421+".shopSetStealablePatch");
        referenceRoots[masteryActiveFile421]=Parse(masteryActiveFile421,masteryActiveSrc421 + "\nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private static bool ShopSetCapableOfBeingStolenFromPrefix(BaseShopController __instance, bool __0, string __1) { return true; } } }");
        const string masteryTrapFile421="World/EtgMultiplayerMasteryTrapAndReplayHooks.cs";
        referenceRoots[masteryTrapFile421]=Parse(masteryTrapFile421,ReplaceOnce(
            referenceRoots[masteryTrapFile421].ToFullString(),
            "harmony.Patch(tryReplayEnv, prefix: new HarmonyMethod(hooks, \"TryReplayDecoyEntityTrapPrefix\"));",
            "harmony.Patch(tryReplayEnv, prefix: new HarmonyMethod(hooks, \"TryReplayDecoyEntityTrapPrefix\"));\n                harmony.Patch(tryReplayEnv, prefix: new HarmonyMethod(hooks, \"TryReplayRadialSlowVisualTrapPrefix\"));",
            masteryTrapFile421+".radialSlowVisualPatch"));
        const string summonsFile421="World/EtgMultiplayerRoomDamageControlSummons.cs";
        referenceRoots[summonsFile421]=Parse(summonsFile421,referenceRoots[summonsFile421].ToFullString() + "\nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private static bool TryReplayRadialSlowVisualTrapPrefix(EtgMultiplayerPlugin __instance, byte[] packet, ref bool __result) { return true; } } }");
        // #3513: predict the viewing player's first reward before the native draw.
        const string worldLoot="World/EtgMultiplayerWorldLoot.cs";
        const string rainbowPrefix=@"prefix: new HarmonyMethod(hooks, ""RainbowLootProcessingPrefix""));";
        string previewHooks=ReplaceOnce(referenceRoots[worldLoot].ToFullString(),rainbowPrefix,rainbowPrefix+@"
            harmony.Patch(AccessTools.Method(typeof(Chest), ""PredictContents"", new Type[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(hooks, ""ChestPreviewPrefix""));",worldLoot+".preview");
        referenceRoots[worldLoot]=Parse(worldLoot,previewHooks);
        const string previewSource="World/EtgMultiplayerChestPreview.cs";
        referenceRoots[previewSource]=Parse(previewSource,@"using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool ChestPreviewPrefix(Chest __instance, PlayerController __0, ref List<PickupObject> __result) { return true; }
    }
}");
        // Reviewed: extend ClientRoomMutationGuard signature to guard host synthetic remote-entry SealRoom calls.
        const string roomsSealGuardFile="World/EtgMultiplayerRooms.cs";
        referenceRoots[roomsSealGuardFile]=Parse(roomsSealGuardFile,ReplaceOnce(
            referenceRoots[roomsSealGuardFile].ToFullString(),
            "public static bool ClientRoomMutationGuard()",
            "public static bool ClientRoomMutationGuard(RoomHandler __instance, MethodBase __originalMethod)",
            roomsSealGuardFile+".clientRoomMutationGuardSignature"));
        // #3892: Open returns the native pickup before DoEffect applies its bonus curse.
        const string bottleEnd=@"finalizer: new HarmonyMethod(hooks, ""BottleThrowFinalizer""));";
        string boxHooks=ReplaceOnce(referenceRoots[worldLoot].ToFullString(),bottleEnd,bottleEnd+@"
            InstallPatch(harmony, ""PuzzleBoxItem.Open"", typeof(PuzzleBoxItem), ""Open"",
                null, ""PuzzleBoxRewardPostfix"");",worldLoot+".box-reward");
        const string spawnHook="public static void WorldLootSpawnPostfix(";
        referenceRoots[worldLoot]=Parse(worldLoot,ReplaceOnce(boxHooks,spawnHook,
            @"private static void PuzzleBoxRewardPostfix(PlayerController __0, PickupObject __result) {}
        "+spawnHook,worldLoot+".box-reward-signature"));
        // #3894: only the placement-time CurrentRoom comparison needs a downed host reference.
        const string bossPlacement="Gameplay/Combat/EtgMultiplayerBossSilentIntro.cs";
        const string triggerStart="MethodInfo triggerSeq = AccessTools.Method(typeof(GenericIntroDoer),";
        string placementHooks=ReplaceOnce(referenceRoots[bossPlacement].ToFullString(),triggerStart,
            @"harmony.Patch(AccessTools.Method(typeof(AIActor), ""ConfigureOnPlacement"", new Type[] { typeof(RoomHandler) }),
                transpiler: new HarmonyMethod(hooks, ""BossPlacementTranspiler""));
            "+triggerStart,bossPlacement+".placement");
        const string hostInRoom="private bool IsHostPhysicallyInRoom(";
        referenceRoots[bossPlacement]=Parse(bossPlacement,ReplaceOnce(placementHooks,hostInRoom,
            @"private static IEnumerable<CodeInstruction> BossPlacementTranspiler(IEnumerable<CodeInstruction> instructions) { return instructions; }
        "+hostInRoom,bossPlacement+".placement-signature"));
        const string installGen="private void InstallGenerationAuthorityHooks(Harmony harmony)";
        const string chestGen=@"harmony.Patch(AccessTools.Method(typeof(RewardManager), ""GenerationSpawnRewardChestAt""),";
        string masteryHooks=ReplaceOnce(referenceRoots[genAuthFile].ToFullString(),installGen,
            @"private static IEnumerable<CodeInstruction> GenerationMasteryTranspiler(IEnumerable<CodeInstruction> instructions) { return instructions; }
        "+installGen,genAuthFile+".mastery-signature");
        referenceRoots[genAuthFile]=Parse(genAuthFile,ReplaceOnce(masteryHooks,chestGen,
            @"harmony.Patch(AccessTools.PropertyGetter(typeof(Dungeonator.ProceduralFlowModifierData), ""PrerequisitesMet""),
                transpiler: new HarmonyMethod(self, ""GenerationMasteryTranspiler""));
            harmony.Patch(AccessTools.Method(typeof(Dungeonator.DungeonPlaceable), ""SelectVariantByWeighting""),
                transpiler: new HarmonyMethod(self, ""GenerationMasteryTranspiler""));
            "+chestGen,genAuthFile+".hollow-mastery"));
        ReviewedRoleFiveControls();
        var expected=new Wiring(referenceRoots,Gates);
        SwapProductionFinders(referenceRoots,expected);
        negatives++;
        var actual=new Wiring(roots,Gates);
        int beforeAnchors=actual.Errors.Count; SelectedProductionOracle(expected); int anchors=SelectedProductionOracle(actual);
        Console.WriteLine("HANDWRITTEN production anchors={0}, mismatches={1}; the full reference is the pinned Git source, not an independently certified DLL manifest.",anchors,actual.Errors.Count-beforeAnchors);
        var expectedBindings=expected.Rows.Select(BindingKey).ToArray(); var actualBindings=actual.Rows.Select(BindingKey).ToArray();
        var missing=Difference(expectedBindings,actualBindings);
        var extra=Difference(actualBindings,expectedBindings);
        var missingEdges=expected.Edges.Except(actual.Edges,StringComparer.Ordinal).ToArray();
        var extraEdges=actual.Edges.Except(expected.Edges,StringComparer.Ordinal).ToArray();
        foreach(string row in missingEdges)Console.WriteLine("MISSING INSTALL EDGE "+row);
        foreach(string row in extraEdges)Console.WriteLine("EXTRA INSTALL EDGE "+row);
        bool sameContext=TypeContextsMatch(expected,actual,true);
        bool same=expectedBindings.SequenceEqual(actualBindings,StringComparer.Ordinal);
        Console.WriteLine("CONTRACT_TSV_V1: edgePath#ordinal, installerFile, installerSignature, guards, originalExpression, originalSelector, originalSignatureOrMetadataStatus, role, handlerSelector, handlerSignature, priority; escapes: backslash/tab/CR/LF");
        foreach(string row in actual.Rows)Console.WriteLine("CONTRACT\t"+row);
        foreach(string d in actual.Domains)Console.WriteLine("DOMAIN "+actual.DomainSummary(d));
        foreach(string row in missing)Console.WriteLine("MISSING "+row);
        foreach(string row in extra)Console.WriteLine("EXTRA "+row);
        ReviewedRoleNegatives(expected);
        bool audit=AuditPair(ReviewedReflection,ReviewedUncalled,expected.ReflectionRecords,expected.UncalledRecords,actual.ReflectionRecords,actual.UncalledRecords,true) && FourRoles(actual.Rows);
        foreach(string row in actual.Errors)Console.WriteLine("WIRING-DIAGNOSTIC "+row);
        foreach(string row in actual.HardErrors)Console.WriteLine("WIRING-ERROR "+row);
        Console.WriteLine("PINNED {0} + reviewed #3281/#3285/#3296-#3309/#3340/#3342/#3459/#3470/#3472/#3479/#3483/#3484/#3487/#3502/#3513/#3526/#3546/#3661/#3892 rows={1} anomalies={2}; candidate rows={3}; missing={4} extra={5} orderedMultisetEqual={6}",
            commit,expected.Rows.Count,expected.Errors.Count,actual.Rows.Count,missing.Length,extra.Length,same);
        Console.WriteLine("SOURCE INVENTORY reached={0}, expandedPatchCalls={1}, roleRows={2} [prefix/postfix/transpiler/finalizer/ilmanipulator={3}]; unresolvedPhysicalSites={4}, distinctDiagnostics={5}, externalNameOnlySelectors={6}, negativesRejected={7}",
            actual.Reach,actual.Instances,actual.Rows.Count,string.Join("/",actual.RoleCounts.Skip(1)),actual.OpenSites,actual.Errors.Count,actual.ExternalNameOnly,negatives);
        Console.WriteLine("PHYSICAL total={0} selectorClosed={1} reachedButOpen={2} unreachable={3}; roleRows selectorClosed={4} open={5}",
            actual.SiteCount,actual.SiteCount-actual.OpenSites,actual.OpenSites-(actual.SiteCount-actual.Reach),actual.SiteCount-actual.Reach,
            actual.SourceClosedRows,actual.Rows.Count-actual.SourceClosedRows);
        Console.WriteLine("External selectors describe source intent, not verified binary overloads; no game assemblies loaded.");
        Console.WriteLine("INSTALL EDGES baseline={0} candidate={1} missing={2} extra={3}",
            expected.Edges.Count,actual.Edges.Count,missingEdges.Length,extraEdges.Length);
        Console.WriteLine("AUDIT GATE baselineHardErrors={0} candidateHardErrors={1}; inventoryNegativeControls={2}/17 registryNegativeControls={3}/9",
            expected.HardErrors.Count(),actual.HardErrors.Count(),negatives,registryNegatives);
        Require(startupError==null && audit && !expected.HardErrors.Any() && !actual.HardErrors.Any() &&
            same && missingEdges.Length==0 && extraEdges.Length==0,
            "W0-B BLOCKED: unreviewed/drifted site, hard anomaly, startup, or source-contract difference.");
        Require(sameContext, "HARMONY_TYPE_CONTEXT_DRIFT: candidate lexical type contexts differ from the pinned source.");
        Console.WriteLine("W0-B AUDITED SOURCE PASS (runtime reflection and uncalled sites remain explicitly open).");
        Console.WriteLine("BINARY METADATA GATE delegated to tools/check_harmony_contracts.ps1 (Cecil DLL); name-only selectors pinned={0} candidate={1}.",
            expected.ExternalNameOnly,actual.ExternalNameOnly);
        Console.WriteLine("STAGE1.6 PASS: strict source contracts and independent fixture controls");
    }
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies $references -CompilerOptions '/langversion:5','/nowarn:1701'
# Read ONLY the pinned src/ Git tree as an in-memory archive. HEAD, the index,
# working tree and unpacked game assemblies are not the expected manifest.
$start = [Diagnostics.ProcessStartInfo]::new()
$start.FileName = 'git'
foreach ($a in '-C',$project,'archive','--format=zip','b57e3718231dd762876c1db361d9f23c96f45a0c','src') {
    $start.ArgumentList.Add($a)
}
$start.RedirectStandardOutput = $true
$start.UseShellExecute = $false
$pinned = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
$stream = [IO.MemoryStream]::new()
try {
    $proc = [Diagnostics.Process]::Start($start)
    try {
        $proc.StandardOutput.BaseStream.CopyTo($stream)
        $proc.WaitForExit()
        if ($proc.ExitCode -ne 0) { throw "Pinned source archive unavailable (git exit $($proc.ExitCode))" }
    } finally { $proc.Dispose() }
    $stream.Position = 0
    $zip = [IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Read,$true)
    try {
        foreach ($item in $zip.Entries) {
            if (!$item.FullName.StartsWith('src/',[StringComparison]::Ordinal) -or !$item.FullName.EndsWith('.cs',[StringComparison]::Ordinal)) { continue }
            $reader = [IO.StreamReader]::new($item.Open(),[Text.UTF8Encoding]::new($false,$true))
            try { $pinned.Add($item.FullName.Substring(4),$reader.ReadToEnd()) } finally { $reader.Dispose() }
        }
    } finally { $zip.Dispose() }
} finally { $stream.Dispose() }
[Stage16PatchInventory]::Run($paths,(Join-Path $project 'src'),$pinned)
