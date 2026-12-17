#requires -Version 7.0
# #2767: all-source Roslyn ownership audit, real in-memory C#5 receive/reset projection.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$refs = @((Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' -File).FullName)
$refs += [Microsoft.CodeAnalysis.SyntaxNode].Assembly.Location
$refs += [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class PickupW1207Audit {
    const string Flag = "hasConsumablePickupVfxSeen", Seq = "consumablePickupVfxSeen";
    const string Owner = "ConsumablePickupVfxSeenCore", Gate = "consumablePickupVfxGate";
    static readonly CSharpParseOptions C5 = new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Need(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static bool Tracked(SyntaxToken t) { return t.ValueText == Flag || t.ValueText == Seq; }
    static MethodDeclarationSyntax Method(SyntaxNode n, string name) {
        return n.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(x => x.Identifier.ValueText == name);
    }
    static FieldDeclarationSyntax Field(SyntaxNode n, string name) {
        return n.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == name));
    }
    static void Audit(SyntaxNode root, ClassDeclarationSyntax allowed, string path) {
        foreach (var t in root.DescendantTokens().Where(Tracked)) {
            var parents = t.Parent.AncestorsAndSelf();
            Need(allowed != null && parents.OfType<TypeDeclarationSyntax>().FirstOrDefault() == allowed,
                "external raw access: " + path + ":" + (1 + t.GetLocation().GetLineSpan().StartLinePosition.Line));
            Need(!parents.Any(n => n is RefExpressionSyntax || n is MakeRefExpressionSyntax || n.IsKind(SyntaxKind.AddressOfExpression) ||
                (n is ArgumentSyntax && ((ArgumentSyntax)n).RefKindKeyword.RawKind != 0)), "field alias: " + path);
        }
        foreach (var trivia in root.DescendantTrivia().Where(x => x.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!SyntaxFactory.ParseTokens(trivia.ToString()).Any(Tracked), "inactive raw access: " + path);
    }
    public static string Project(string src) {
        string members = null, clear = null, wire = null, magic = null;
        int files = 0, negatives = 0;
        foreach (var file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)) {
            files++;
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file), C5, file).GetRoot();
            string rel = Path.GetRelativePath(src, file).Replace('\\', '/');
            ClassDeclarationSyntax allowed = null;
            if (rel == "Presentation/EtgMultiplayerConsumablePickupVfx.cs") {
                allowed = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == Owner);
                var gate = Field(root, Gate);
                Need(Flat(gate) == "privatereadonly"+Owner+Gate+"=new"+Owner+"();" &&
                    allowed.Modifiers.Any(SyntaxKind.PrivateKeyword) && allowed.Modifiers.Any(SyntaxKind.SealedKeyword), "per-instance gate");
                Need(Flat(Field(allowed, Flag)) == "privatebool"+Flag+";" && Flat(Field(allowed, Seq)) == "privateuint"+Seq+";", "two private instance scalars");
                var take = Method(allowed, "TryAccept"); var reset = Method(allowed, "Reset");
                Need(allowed.Members.Count == 4 && take.ReturnType.ToString() == "bool" && Flat(take.ParameterList) == "(uintsequence)" &&
                    reset.ReturnType.ToString() == "void" && Flat(reset.ParameterList) == "()", "only value commands, no mutable escapes");
                var assignments = take.Body.Statements.OfType<ExpressionStatementSyntax>().Select(s => Flat(s));
                Need(assignments.SequenceEqual(new[]{Flag+"=true;",Seq+"=sequence;"}), "admission write order");
                members = gate + "\n" + allowed + "\n" + Method(root, "HandleConsumablePickupVfx");
            } else if (rel == "Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs") {
                var stmts = Method(root, "ClearEnemies").Body.Statements;
                var reset = stmts.Single(s => Flat(s) == Gate+".Reset();");
                int i = stmts.IndexOf(reset);
                Need(i > 0 && i+1 < stmts.Count && Flat(stmts[i-1]) == "playerDustSequenceGate.Reset();" &&
                    Flat(stmts[i+1]) == "ClearCompatAttachedVfx();", "ClearEnemies reset order");
                clear = string.Join("\n",stmts.Skip(i-1).Take(3).Select(s => s.ToString()));
            } else if (rel == "Networking/EtgMultiplayerConsumablePickupVfxWire.cs") {
                wire = string.Join("\n",root.DescendantNodes().OfType<NamespaceDeclarationSyntax>().Single().Members.Select(m => m.ToString()));
            } else if (rel == "Networking/EtgMultiplayerProtocol.cs") {
                magic = Field(root,"Magic").ToString();
            }
            Audit(root, allowed, rel);
        }
        Need(members != null && clear != null && wire != null && magic != null, "product projection incomplete");
        foreach (string line in new[]{"p."+Flag+"=true;", "p."+Flag+"^=false;", "F(ref p."+Flag+");", "F(out p."+Flag+");", "p."+Seq+"++;"}) {
            try { Audit(CSharpSyntaxTree.ParseText("class Bad { void M(){"+line+"} }",C5).GetRoot(), null, "fixture"); }
            catch (InvalidOperationException ex) { if (!ex.Message.StartsWith("external raw access:")) throw; negatives++; continue; }
            throw new InvalidOperationException("negative escaped detection: "+line);
        }
        Console.WriteLine("Roslyn: src={0}; external raw reads/writes=0/0, ref/out=0, mutable escapes=0; negative controls={1}/{1}", files, negatives);
        return "using System;\nusing System.Reflection;\nusing System.Runtime.InteropServices;\nnamespace EtgMultiplayer {\n" +
            "static class WireProtocol {"+magic+"\n}\n"+wire+"\npublic partial class PickupW1207Fixture {\n"+
            members+"\nvoid ClearWindow() {\n"+clear+"\n}\n} }\n";
    }
}
'@

$projection = [PickupW1207Audit]::Project([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src')))
$fixture = @'
namespace EtgMultiplayer {
public partial class PickupW1207Fixture {
    sealed class Dust { internal Action OnReset; internal void Reset() { OnReset(); } }
    readonly Dust playerDustSequenceGate = new Dust();
    const byte mySlot = 2;
    int replays, clearPhase;
    uint clearSerial;
    bool reenter;
    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new InvalidOperationException(label); ++checks; }
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    bool Seen() { return (bool)typeof(ConsumablePickupVfxSeenCore).GetField("hasConsumablePickupVfxSeen",Hidden).GetValue(consumablePickupVfxGate); }
    uint Serial() { return (uint)typeof(ConsumablePickupVfxSeenCore).GetField("consumablePickupVfxSeen",Hidden).GetValue(consumablePickupVfxGate); }
    void Receive(byte slot, uint serial) {
        var value = new ConsumablePickupVfxEvent { Slot=slot, Sequence=serial, Kind=ConsumablePickupVfxKind.Ammo, PickupId=78 };
        HandleConsumablePickupVfx(ConsumablePickupVfxWire.Build(value,255));
    }
    void ReplayConsumablePickupVfx(ConsumablePickupVfxEvent value) {
        ++replays;
        Check(value.Slot != mySlot && Seen() && Serial() == value.Sequence, "commit before remote replay");
        if (reenter) { reenter=false; Receive(value.Slot,value.Sequence); }
    }
    void ClearCompatAttachedVfx() {
        Check(clearPhase == 1 && !Seen() && Serial() == clearSerial, "next clear sees only the flag reset");
        clearPhase=2;
    }
    public static string Run() {
        var a = new PickupW1207Fixture(); var b = new PickupW1207Fixture();
        Check(!a.Seen() && !b.Seen() && a.Serial()==0 && b.Serial()==0 && a.consumablePickupVfxGate!=b.consumablePickupVfxGate, "fresh, isolated gates");
        a.reenter=true; a.Receive(1,0x80000000u);
        Check(a.replays==1 && a.Serial()==0x80000000u && !b.Seen(), "first half-range accepted; reentrant duplicate ignored");
        a.Receive(3,0x80000000u); a.Receive(1,0x7fffffffu);
        Check(a.replays==1 && a.Serial()==0x80000000u, "duplicate and old discarded, no cursor movement");
        a.Receive(mySlot,uint.MaxValue);
        Check(a.replays==1 && a.Serial()==uint.MaxValue, "largest positive delta advances even on own slot");
        a.Receive(3,uint.MaxValue); a.Receive(3,0x7fffffffu); a.Receive(3,0x80000000u);
        Check(a.replays==1 && a.Serial()==uint.MaxValue, "own-slot duplicate, signed half-range and half-range+1 rejected");
        a.Receive(1,1);
        Check(a.replays==2 && a.Serial()==1, "uint wrap forward accepted");
        a.Receive(1,uint.MaxValue);
        Check(a.replays==2 && a.Serial()==1, "delayed pre-wrap rejected");
        b.Receive(mySlot,1);
        Check(b.Seen() && b.Serial()==1 && b.replays==0, "other instance accepts independently");
        b.Receive(1,2); b.Receive(1,2);
        Check(b.replays==1 && b.Serial()==2 && a.Serial()==1, "peer state unaffected");
        a.clearSerial=a.Serial();
        a.playerDustSequenceGate.OnReset=delegate {
            Check(a.clearPhase==0 && a.Seen() && a.Serial()==a.clearSerial, "dust resets while old pickup gate is still live");
            a.clearPhase=1;
        };
        a.ClearWindow();
        Check(a.clearPhase==2 && !a.Seen() && a.Serial()==1 && b.Seen() && b.Serial()==2, "reset is local, retains old serial");
        a.Receive(1,1);
        Check(a.replays==3 && a.Seen() && a.Serial()==1, "equal retained serial accepted as first after clear");
        var zero = new ConsumablePickupVfxSeenCore();
        Check(zero.TryAccept(0) && !zero.TryAccept(0), "gate alone does not impose wire validation on its first serial");
        return "PASS T3-P2-W12-07: "+checks+" runtime checks; real C#5 core/receive/wire/reset window; no Unity/game/network";
    }
} }
'@
Add-Type -TypeDefinition ($projection + $fixture) -CompilerOptions '/langversion:5','/checked+'
[EtgMultiplayer.PickupW1207Fixture]::Run()
