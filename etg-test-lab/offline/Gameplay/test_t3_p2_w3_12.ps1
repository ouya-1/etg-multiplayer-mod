#requires -Version 7.0
# T3-P2-W3-12 / #2665. Roslyn and the projected production members run entirely in memory.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs += @(Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class WindowAudit2665
{
    const string Core = "GenerationAssemblyWindowCore";
    static readonly string[] Names = { "generationAssemblyOpen", "generationAssemblyDungeon", "hostAssemblyReads", "hostAssemblyReadsFloor" };
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);

    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static MethodDeclarationSyntax Method(ClassDeclarationSyntax c, string name)
    {
        return c.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
    }

    // Only the two scalar/dungeon facades may be read outside the core.
    static bool Forbidden(SyntaxToken token, ClassDeclarationSyntax owner)
    {
        var node = token.Parent;
        var chain = node.AncestorsAndSelf();
        if (chain.OfType<ArgumentSyntax>().Any(a => a.RefKindKeyword.RawKind != 0)) return true;
        if (owner != null && chain.OfType<TypeDeclarationSyntax>().FirstOrDefault() == owner)
        {
            if (token.ValueText != "hostAssemblyReads" || node is VariableDeclaratorSyntax) return false;
            // The dictionary itself cannot be passed, returned or assigned to an alias.
            var op = node.Parent as AssignmentExpressionSyntax;
            var access = node.Parent as MemberAccessExpressionSyntax;
            var loop = node.Parent as ForEachStatementSyntax;
            var comparison = node.Parent as BinaryExpressionSyntax;
            return !((op != null && op.Left == node) || (access != null && Flat(access) == "hostAssemblyReads.Count")
                || (loop != null && loop.Expression == node) || (comparison != null && Flat(comparison) == "hostAssemblyReads!=null"));
        }
        if (token.ValueText == Names[2] || token.ValueText == Names[3]) return true;
        var property = node as PropertyDeclarationSyntax;
        if (property != null) return Flat(property) != "privateboolgenerationAssemblyOpen{get{returngenerationAssemblyWindow.IsOpen;}}"
            && Flat(property) != "privateDungeonator.DungeongenerationAssemblyDungeon{get{returngenerationAssemblyWindow.Dungeon;}}";
        if (!(node is IdentifierNameSyntax)) return true;
        return chain.OfType<AssignmentExpressionSyntax>().Any(a => a.Left.Span.Contains(token.Span))
            || chain.Any(n => n.IsKind(SyntaxKind.PreIncrementExpression) || n.IsKind(SyntaxKind.PostIncrementExpression)
                || n.IsKind(SyntaxKind.PreDecrementExpression) || n.IsKind(SyntaxKind.PostDecrementExpression));
    }

    static void Scan(SyntaxNode root, ClassDeclarationSyntax owner)
    {
        foreach (var t in root.DescendantTokens())
            if (t.IsKind(SyntaxKind.IdentifierToken) && Names.Contains(t.ValueText) && Forbidden(t, owner))
                throw new InvalidOperationException(t.ValueText + " at " + t.GetLocation().GetLineSpan());
    }

    public static string Project(string src, out string summary)
    {
        var files = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories);
        ClassDeclarationSyntax plugin = null, core = null, layout = null;
        int holders = 0;
        foreach (var file in files)
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file), Options, file).GetRoot();
            var snapshot = root.DescendantNodes().OfType<ClassDeclarationSyntax>().SingleOrDefault(c => c.Identifier.ValueText == "HostDungeonLayoutSnapshotCore");
            if (snapshot != null) { if (layout != null) throw new Exception("Duplicate snapshot core"); layout = snapshot; }
            var owner = root.DescendantNodes().OfType<ClassDeclarationSyntax>().SingleOrDefault(c => c.Identifier.ValueText == Core);
            if (owner != null)
            {
                if (core != null || root.ContainsDiagnostics || !owner.Modifiers.Any(SyntaxKind.PrivateKeyword)
                    || !owner.Modifiers.Any(SyntaxKind.SealedKeyword)) throw new Exception("Unexpected core: " + file);
                core = owner;
                plugin = (ClassDeclarationSyntax)owner.Parent;
                var fields = core.Members.OfType<FieldDeclarationSyntax>().ToArray();
                if (fields.Length != 4 || fields.Any(f => !f.Modifiers.Any(SyntaxKind.PrivateKeyword) || f.Modifiers.Any(SyntaxKind.StaticKeyword))
                    || !new HashSet<string>(Names).SetEquals(fields.SelectMany(f => f.Declaration.Variables.Select(v => v.Identifier.ValueText))))
                    throw new Exception("Expected four private instance fields");
            }
            holders += root.DescendantNodes().OfType<FieldDeclarationSyntax>().Count(f => Flat(f.Declaration.Type) == Core);
            Scan(root, owner);
            foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                var name = method.Identifier.ValueText;
                if (name == "OpenGenerationDiag" && !Flat(method).Contains("generationAssemblyWindow.Open();genDiagSeen.Clear();"))
                    throw new Exception("Open order");
                if (name == "ClearGenAuthority" && !Flat(method.Body).StartsWith("{generationAssemblyWindow.Reset();hostLayoutSnapshot.Clear();hostLayoutStamp.Reset();"))
                    throw new Exception("Clear order");
                if (name == "IsolateRegenerateRandom" && !Flat(method).Contains("plugin.generationAssemblyWindow.ObserveDungeon(__instance);isolatedGenerationRuns++;"))
                    throw new Exception("Dungeon binding");
            }
        }
        if (layout == null || Flat(Method(layout, "Clear").Body) != "{hostDungeonLayout=null;}") throw new Exception("Snapshot must discard bytes when cleared"); if (core == null || holders != 1) throw new Exception("Core count");
        var holder = plugin.Members.OfType<FieldDeclarationSyntax>().Single(f => Flat(f.Declaration.Type) == Core);
        if (Flat(holder) != "privatereadonlyGenerationAssemblyWindowCoregenerationAssemblyWindow=newGenerationAssemblyWindowCore();")
            throw new Exception("Owner must be per instance");
        if (Flat(Method(core, "Open").Body) != "{generationAssemblyOpen=true;generationAssemblyDungeon=null;ClearHostReads();}"
            || Flat(Method(core, "Close").Body) != "{generationAssemblyOpen=false;generationAssemblyDungeon=null;}"
            || Flat(Method(core, "Reset").Body) != "{Close();ClearHostReads();}"
            || Flat(Method(core, "ClearHostReads").Body) != "{hostAssemblyReads=null;hostAssemblyReadsFloor=-1;}"
            || Flat(Method(core, "FreezeHostReads").Body) != "{hostAssemblyReads=newDictionary<string,string>(seen);hostAssemblyReadsFloor=floor;}")
            throw new Exception("Assembly write order");

        string[] bad = { "p.generationAssemblyOpen = true;", "p.generationAssemblyDungeon = null;", "p.hostAssemblyReads.Clear();",
            "p.hostAssemblyReadsFloor++;", "F(ref p.generationAssemblyOpen);", "F(out generationAssemblyDungeon);",
            "p.hostAssemblyReads[\"foo\"] = \"bar\";", "var alias = p.hostAssemblyReads;" };
        foreach (string statement in bad)
        {
            var probe = CSharpSyntaxTree.ParseText("class Bad { void M() {" + statement + "} }", Options).GetRoot();
            if (probe.ContainsDiagnostics) throw new Exception("Invalid control");
            try { Scan(probe, null); } catch (InvalidOperationException) { continue; }
            throw new Exception("Undetected: " + statement);
        }
        summary = "src=" + files.Length + " private=4 externalWrites=0 ref/out=0 escapes=0 negatives=" + bad.Length;
        var props = plugin.Members.OfType<PropertyDeclarationSyntax>().Where(p => Names.Contains(p.Identifier.ValueText));
        var snapshotMembers = new SyntaxNode[] { layout.Members.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == "HasSnapshot"), Method(layout, "Clear"), Method(layout, "EncodeForPublication") };
        return "private sealed class SnapshotFixture { private byte[] hostDungeonLayout = { 1 }; " + string.Join("\n", snapshotMembers.Select(m => m.ToString())) + " }\n" + string.Join("\n", new SyntaxNode[] { core, holder, Method(plugin, "FreezeGenerationAssemblyReads"),
            Method(plugin, "CaptureHostGenAuthoritySnapshot"), Method(plugin, "EncodeGenAuthoritySnapshot") }
            .Concat(props).Select(m => m.ToString()));
    }
}
'@
$summary = ''
$members = [WindowAudit2665]::Project($src, [ref]$summary)
$projection = @"
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
namespace Dungeonator { public class Dungeon {} }
public class EtgMultiplayerPlugin
{
    $members

    static EtgMultiplayerPlugin Instance;
    static bool genDiagOpen;
    static int genDiagFloor = 4;
    static readonly Dictionary<string, string> genDiagSeen = new Dictionary<string, string>();
    bool client;
    int freezes;
    bool IsClient { get { Check(!generationAssemblyOpen && generationAssemblyDungeon == null, "close before role"); return client; } }
    void FreezeGeneratedEnvironmentIdentities() { Check(generationAssemblyOpen && generationAssemblyDungeon != null, "identities before close"); freezes++; }
    void LogBoth(string text) {}
    class Stamp { internal int Floor = 4, Epoch = 9, Seed = 7, seed = 7; }
    Stamp hostLayoutStamp = new Stamp(), currentFloorDescriptor = new Stamp();
    class Tail { internal string hostGenAuthorityEncoded; internal int hostGenAuthorityKeys, hostGenAuthorityCursor; internal float hostGenAuthorityNextSend; }
    Tail generationAuthorityTailState = new Tail();
    SnapshotFixture hostLayoutSnapshot = new SnapshotFixture(); class SpiceFixture { public int Stage = 2; } SpiceFixture generationSpice = new SpiceFixture(); byte[] hostGenAuthorityBytes, hostGenAuthorityDigest;
    int sessionEpoch = 9, hostGenAuthorityFloor, hostGenAuthorityEpoch;
    const string DungeonLayoutKey = "layout", GenerationSpiceKey = "spice";
    byte[] ComputeGenAuthSha256(byte[] bytes) { return bytes; }

    static int checks;
    static void Check(bool result, string label) { if (!result) throw new Exception(label); checks++; }
    static void Empty(GenerationAssemblyWindowCore w, bool open)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        Check(w.IsOpen == open && w.Dungeon == null && !w.HasHostReadsFor(-1) && !w.HasHostReadsFor(4), "empty state");
        Check(w.GetType().GetField("hostAssemblyReads", flags).GetValue(w) == null
            && (int)w.GetType().GetField("hostAssemblyReadsFloor", flags).GetValue(w) == -1, "null and -1");
    }
    public static int Run()
    {
        var a = new EtgMultiplayerPlugin();
        var b = new EtgMultiplayerPlugin();
        var w = a.generationAssemblyWindow;
        var other = b.generationAssemblyWindow;
        var dungeon = new Dungeonator.Dungeon();
        w.ObserveDungeon(dungeon);
        Empty(w, false);
        w.Open();
        Empty(w, true);
        w.ObserveDungeon(dungeon);
        Empty(other, false);
        Check(a.generationAssemblyOpen && a.generationAssemblyDungeon == dungeon, "facades");
        Instance = a;
        FreezeGenerationAssemblyReads();
        Check(w.IsOpen && a.freezes == 0, "diag guard");
        genDiagSeen["saved"] = "original";
        genDiagOpen = true;
        FreezeGenerationAssemblyReads();
        genDiagSeen["saved"] = "later";
        FreezeGenerationAssemblyReads();
        Check(!w.IsOpen && w.Dungeon == null && a.freezes == 1, "freeze once");
        Check(w.HasHostReadsFor(4) && !w.HasHostReadsFor(5) && w.HostReadCount == 1, "floor");
        a.hostLayoutStamp.Floor = 5;
        a.CaptureHostGenAuthoritySnapshot(5, genDiagSeen, "");
        Check(a.hostGenAuthorityBytes == null, "wrong floor");
        a.hostLayoutStamp.Floor = 4;
        a.CaptureHostGenAuthoritySnapshot(4, genDiagSeen, "");
        Check(Encoding.UTF8.GetString(a.hostGenAuthorityBytes) == "saved\toriginal\nlayout\tAQ==\nspice\t2\n"
            && a.hostGenAuthorityFloor == 4 && a.hostGenAuthorityEpoch == 9 && a.generationAuthorityTailState.hostGenAuthorityKeys == 1,
            "frozen content, count and wire order");
        var copy = new Dictionary<string, string>();
        w.CopyHostReadsTo(copy);
        Check(copy.Count == 1 && copy["saved"] == "original", "publication did not mutate frozen snapshot");
        copy.Clear();
        Check(w.HostReadCount == 1, "no alias");
        Instance = b;
        b.client = true;
        other.Open();
        other.ObserveDungeon(dungeon);
        FreezeGenerationAssemblyReads();
        Empty(other, false);
        Check(b.freezes == 1 && w.HasHostReadsFor(4), "client isolation");
        w.Open();
        Empty(w, true);
        w.ObserveDungeon(dungeon);
        w.Open();
        Empty(w, true);
        w.ObserveDungeon(dungeon);
        w.Reset();
        Empty(w, false);
        Instance = a;
        w.Open();
        w.ObserveDungeon(dungeon);
        genDiagSeen.Clear();
        FreezeGenerationAssemblyReads();
        Check(w.HasHostReadsFor(4) && w.HostReadCount == 0, "empty snapshot differs from absent");
        w.Reset();
        Empty(w, false);
        return checks;
    }
}
"@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $projection
$count = [EtgMultiplayerPlugin]::Run()
"PASS #2665 $summary C#5 checks=$count"
