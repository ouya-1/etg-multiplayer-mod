#requires -Version 7.0
# #2745: C# 5 Roslyn audit and receiver projection only. No compiler outputs on disk.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOverflowChecks($true)
$paths = @([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) +
    @([Microsoft.CodeAnalysis.SyntaxNode].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@($paths | Sort-Object -Unique | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) })
function Compile-CSharp5([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse)
    $dll = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('Dust09_' + [guid]::NewGuid().ToString('N'), [Microsoft.CodeAnalysis.SyntaxTree[]]@($tree), $refs, $options)
    $stream = [IO.MemoryStream]::new()
    try {
        $result = $dll.Emit($stream)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        [Reflection.Assembly]::Load($stream.ToArray())
    } finally { $stream.Dispose() }
}

$audit = Compile-CSharp5 @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W1009Audit {
    const string Dust = "Gameplay/ItemsAndOther/Items/EtgMultiplayerPlayerDust.cs", Life = "Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs";
    const string Core = "PlayerDustSequenceGateCore", Gate = "playerDustSequenceGate", Flag = "hasPlayerDustSeen", Seq = "playerDustSeen";
    static readonly CSharpParseOptions C5 = new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Need(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); }
    static string Flat(SyntaxNode n) { return String.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static ClassDeclarationSyntax Class(SyntaxNode n, string name) { return n.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == name); }
    static MethodDeclarationSyntax Method(ClassDeclarationSyntax c, string name) { return c.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name); }
    static FieldDeclarationSyntax Field(ClassDeclarationSyntax c, string name) { return c.Members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == name)); }
    static bool Tracked(SyntaxToken t) { return t.IsKind(SyntaxKind.IdentifierToken) && (t.ValueText == Flag || t.ValueText == Seq || t.ValueText == Gate); }
    static bool Alias(SyntaxNode n) {
        var arg = n as ArgumentSyntax;
        return (arg != null && arg.RefKindKeyword.RawKind != 0) || n is RefExpressionSyntax ||
            n is MakeRefExpressionSyntax || n.IsKind(SyntaxKind.AddressOfExpression);
    }
    static int accepts, resets, negatives;
    static void Boundary(SyntaxNode root, string path, ClassDeclarationSyntax core, FieldDeclarationSyntax owner) {
        foreach (var trivia in root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!SyntaxFactory.ParseTokens(trivia.ToString()).Any(Tracked), "conditional raw/owner use: " + path);
        foreach (var t in root.DescendantTokens().Where(Tracked)) {
            string at = path + ":" + (t.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
            if (t.ValueText != Gate) {
                // Neither raw scalar has an external reader. Reject *all* external references,
                // including qualified/compound writes, increments, escaped identifiers and aliases.
                var type = t.Parent.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
                Need(core != null && type != null && type.Span == core.Span, "external raw field: " + at);
                Need(!t.Parent.AncestorsAndSelf().Any(Alias), "raw field alias: " + at);
                continue;
            }
            if (owner != null && owner.Span.Contains(t.Span)) continue;
            var id = t.Parent as IdentifierNameSyntax;
            var access = id == null ? null : id.Parent as MemberAccessExpressionSyntax;
            ExpressionSyntax receiver = access != null && access.Name == id ? (ExpressionSyntax)access : id;
            var command = receiver == null ? null : receiver.Parent as MemberAccessExpressionSyntax;
            var method = t.Parent.AncestorsAndSelf().OfType<MethodDeclarationSyntax>().FirstOrDefault();
            Need(command != null && command.Expression == receiver && command.Parent is InvocationExpressionSyntax && method != null, "owner escape: " + at);
            if (path == Dust && method.Identifier.ValueText == "HandlePlayerDust" && command.Name.Identifier.ValueText == "TryAccept") accepts++;
            else if (path == Life && method.Identifier.ValueText == "ClearEnemies" && command.Name.Identifier.ValueText == "Reset") resets++;
            else throw new InvalidOperationException("unexpected gate command: " + at);
        }
    }
    static string ClearWindow(BlockSyntax body) {
        var statements = body.Statements.Select(Flat).ToArray();
        var window = new[]{ "playerDustCaptures.Clear();", "playerDustOwner=null;", Gate + ".Reset();" };
        int start = Array.IndexOf(statements, window[0]);
        Need(start >= 0 && window.All(s => statements.Count(x => x == s) == 1) && statements.Skip(start).Take(3).SequenceEqual(window), "dust clear order");
        return String.Join("\n", body.Statements.Skip(start).Take(3).Select(s => s.ToString()));
    }
    static void Reject(string why, Action probe) {
        try { probe(); } catch (InvalidOperationException ex) {
            if (!ex.Message.StartsWith(why, StringComparison.Ordinal)) throw;
            negatives++; return;
        }
        throw new InvalidOperationException("negative control passed unexpectedly: " + why);
    }
    public static string Project(string src) {
        string members = null, reset = null, wire = null, protocol = null;
        int files = 0, flagWrites = 0, sequenceWrites = 0;
        foreach (string path in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)) {
            files++;
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path), C5, path);
            var error = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
            Need(error == null, "C#5 syntax: " + error);
            var root = tree.GetRoot();
            string rel = Path.GetRelativePath(src, path).Replace('\\', '/');
            ClassDeclarationSyntax core = null; FieldDeclarationSyntax owner = null;
            if (rel == Dust) {
                var plugin = Class(root, "EtgMultiplayerPlugin");
                core = Class(plugin, Core); owner = Field(plugin, Gate);
                Need(core.Parent == plugin && core.Modifiers.Any(SyntaxKind.PrivateKeyword) && core.Modifiers.Any(SyntaxKind.SealedKeyword), "nested private sealed core");
                Need(Flat(owner) == "privatereadonly" + Core + Gate + "=new" + Core + "();", "per-instance readonly gate");
                Need(Flat(Field(core, Flag)) == "privatebool" + Flag + ";" && Flat(Field(core, Seq)) == "privateuint" + Seq + ";", "private instance scalars");
                var take = Method(core, "TryAccept"); var clear = Method(core, "Reset");
                Need(core.Members.Count == 4 && !take.Modifiers.Any(SyntaxKind.StaticKeyword) && !clear.Modifiers.Any(SyntaxKind.StaticKeyword) &&
                    take.ReturnType.ToString() == "bool" && take.ParameterList.Parameters.Single().Type.ToString() == "uint" &&
                    take.ParameterList.Parameters.Single().Modifiers.Count == 0 && clear.ReturnType.ToString() == "void" && clear.ParameterList.Parameters.Count == 0,
                    "value-only domain commands; no mutable member exposure");
                var writes = core.DescendantNodes().OfType<AssignmentExpressionSyntax>().ToArray();
                flagWrites = writes.Count(a => Flat(a.Left) == Flag); sequenceWrites = writes.Count(a => Flat(a.Left) == Seq);
                var acceptWrites = take.Body.Statements.OfType<ExpressionStatementSyntax>().Select(s => s.Expression).OfType<AssignmentExpressionSyntax>();
                Need(flagWrites == 2 && sequenceWrites == 1 && acceptWrites.Select(a => Flat(a.Left)).SequenceEqual(new[]{Flag, Seq}), "accept must set flag before serial");
                members = owner + "\n" + core + "\n" + Method(plugin, "HandlePlayerDust");
            } else if (rel == Life) {
                reset = ClearWindow(Method(Class(root, "EtgMultiplayerPlugin"), "ClearEnemies").Body);
            } else if (rel == "Networking/EtgMultiplayerPlayerDustWire.cs") {
                var w = Class(root, "PlayerDustWire");
                wire = root.DescendantNodes().OfType<EnumDeclarationSyntax>().Single() + "\n" +
                    root.DescendantNodes().OfType<StructDeclarationSyntax>().Single() + "\nstatic class PlayerDustWire {\n" +
                    Field(w,"Message") + "\n" + Field(w,"Size") + "\n" + Method(w,"Valid") + "\n" + Method(w,"ValidRange") + "\n" + Method(w,"Read") + "\n}";
            } else if (rel == "Networking/EtgMultiplayerProtocol.cs") {
                var w = Class(root, "WireProtocol");
                protocol = "static class WireProtocol {\n" + Field(w,"Magic") + "\n" + Field(w,"Revision") + "\n}";
            }
            Boundary(root, rel, core, owner);
        }
        Need(members != null && reset != null && wire != null && protocol != null && accepts == 1 && resets == 1, "missing or duplicate product wiring");
        foreach (var bad in new[]{ "p.hasPlayerDustSeen=true;", "p.hasPlayerDustSeen^=true;", "F(ref p.hasPlayerDustSeen);", "F(out p.hasPlayerDustSeen);",
            "p.\\u0068asPlayerDustSeen=false;", "p.playerDustSeen++;" }) {
            Reject("external raw field", delegate { Boundary(CSharpSyntaxTree.ParseText("class Other {void M(){" + bad + "}}", C5).GetRoot(), "mutation", null, null); });
        }
        Reject("conditional raw/owner use", delegate { Boundary(CSharpSyntaxTree.ParseText("#if UNUSED\nclass X {bool hasPlayerDustSeen;}\n#endif", C5).GetRoot(), "mutation", null, null); });
        Reject("owner escape", delegate { Boundary(CSharpSyntaxTree.ParseText("class X {object M(){return playerDustSequenceGate;}}", C5).GetRoot(), "mutation", null, null); });
        Reject("dust clear order", delegate { ClearWindow((BlockSyntax)SyntaxFactory.ParseStatement("{playerDustCaptures.Clear();playerDustSequenceGate.Reset();playerDustOwner=null;}")); });
        Console.WriteLine("Roslyn src={0}; flag core writes={1}, serial core writes={2}; external reads/writes=0/0, ref/out=0, mutable escapes=0; command sites=1 receive/1 clear; negative controls={3}/{3}", files, flagWrites, sequenceWrites, negatives);
        return "using System;\nusing System.Reflection;\nnamespace EtgMultiplayer {\n" + protocol + "\n" + wire +
            "\npublic partial class EtgMultiplayerPlugin {\n" + members + "\nprivate void ClearDustProjection(){\n" + reset + "\n}\n}\n}\n";
    }
}
'@
$projection = $audit.GetType('W1009Audit')::Project([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src')))
$fixture = @'
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    byte mySlot;
    int replays;
    PlayerDustEvent lastReplay;
    static int checks;
    static void Check(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); checks++; }
    static readonly BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    bool Seen() { return (bool)typeof(PlayerDustSequenceGateCore).GetField("hasPlayerDustSeen", Hidden).GetValue(playerDustSequenceGate); }
    uint Serial() { return (uint)typeof(PlayerDustSequenceGateCore).GetField("playerDustSeen", Hidden).GetValue(playerDustSequenceGate); }
    // Supply only the native replay sink and the two capture/owner neighbours of the real reset.
    void ReplayPlayerDust(PlayerDustEvent value) {
        Check(Seen() && Serial() == value.Sequence, "sequence published before replay");
        lastReplay = value; replays++;
    }
    sealed class Captures { internal Action clearing; internal int count; internal void Clear() { if (clearing != null) clearing(); count = 0; } }
    static readonly Captures playerDustCaptures = new Captures();
    static object playerDustOwner;
    void Deliver(uint seq, byte slot) {
        var bytes = new byte[PlayerDustWire.Size];
        Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), bytes, 4);
        bytes[4] = PlayerDustWire.Message; bytes[5] = slot; bytes[6] = (byte)PlayerDustKind.Run; bytes[7] = WireProtocol.Revision;
        Array.Copy(BitConverter.GetBytes(seq), 0, bytes, 8, 4); Array.Copy(BitConverter.GetBytes(3.25f), 0, bytes, 28, 4);
        if (!PlayerDustWire.Valid(bytes, WireProtocol.Revision)) throw new InvalidOperationException("invalid fixture dust frame");
        HandlePlayerDust(bytes); // Real reader + actual production receiver. No game process.
    }
    public static int Run() {
        var a = new EtgMultiplayerPlugin {mySlot=1}; var b = new EtgMultiplayerPlugin {mySlot=2};
        Check(!a.Seen() && a.Serial()==0 && !b.Seen() && b.Serial()==0 && !Object.ReferenceEquals(a.playerDustSequenceGate,b.playerDustSequenceGate), "fresh isolated defaults");
        uint nearWrap = UInt32.MaxValue-1u;
        a.Deliver(nearWrap,3); Check(a.replays==1 && a.lastReplay.Slot==3 && a.lastReplay.Height==3.25f && a.Serial()==nearWrap && !b.Seen(), "first upper-half serial bypasses comparison");
        a.Deliver(nearWrap,2); a.Deliver(nearWrap-1u,3); a.Deliver(0x7ffffffeu,3);
        Check(a.replays==1 && a.Serial()==nearWrap, "duplicate across slots, stale and exact half-range rejected");
        a.Deliver(UInt32.MaxValue,1); a.Deliver(UInt32.MaxValue,3);
        Check(a.replays==1 && a.Serial()==UInt32.MaxValue, "own slot advances without replay; duplicate from remote stays silent");
        a.Deliver(1,2); a.Deliver(UInt32.MaxValue,3);
        Check(a.replays==2 && a.lastReplay.Sequence==1 && a.Serial()==1, "signed modular wrap and reversed arrival");
        a.Deliver(0x80000000u,3); a.Deliver(1,3);
        Check(a.replays==3 && a.Serial()==0x80000000u, "largest positive delta admitted, reverse rejected");
        b.Deliver(0x80000000u,2); b.Deliver(0x80000000u,0); b.Deliver(0x80000001u,0);
        Check(b.replays==1 && b.Serial()==0x80000001u && a.Serial()==0x80000000u, "independent local first event consumes on second receiver");

        object originalOwner = playerDustOwner = new object(); playerDustCaptures.count=2;
        playerDustCaptures.clearing=delegate { Check(playerDustCaptures.count==2 && Object.ReferenceEquals(playerDustOwner,originalOwner) && a.Seen(), "capture cleared before owner/flag"); };
        a.ClearDustProjection(); playerDustCaptures.clearing=null;
        Check(playerDustCaptures.count==0 && playerDustOwner==null && !a.Seen() && a.Serial()==0x80000000u, "reset clears flag only and preserves old serial");
        Check(b.Seen() && b.Serial()==0x80000001u, "reset cannot clear peer gate");
        a.ClearDustProjection(); Check(!a.Seen() && a.Serial()==0x80000000u, "repeated reset preserves retained serial");
        a.Deliver(0x7fffffffu,3); a.Deliver(0x7fffffffu,0); b.Deliver(0x80000000u,0);
        Check(a.replays==4 && a.Serial()==0x7fffffffu && b.replays==1, "post-reset first stale relative to retained serial accepted exactly once");

        // Core-level unsigned arithmetic matrix. Zero is meaningful to the gate; do not feed it through wire admission.
        foreach (uint start in new uint[]{0,1,0x7fffffffu,0x80000000u,nearWrap,UInt32.MaxValue})
        foreach (uint delta in new uint[]{0,1,2,0x7ffffffeu,0x7fffffffu,0x80000000u,0x80000001u,0xfffffffeu,UInt32.MaxValue}) {
            var gate = new PlayerDustSequenceGateCore();
            bool first = gate.TryAccept(start), next = gate.TryAccept(unchecked(start+delta));
            Check(first && next==(delta>0 && delta<0x80000000u), "serial delta matrix " + start + "/" + delta);
        }
        return checks;
    }
}
}
'@
$assembly = Compile-CSharp5 ($projection + $fixture)
$n = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin')::Run()
Write-Output "PASS T3-P2-W10-09 #2745: C#5 in-memory /checked+, $n/$n runtime checks (54 serial boundary pairs); real receiver and dust clear window, per-instance isolation and remote-only replay."
