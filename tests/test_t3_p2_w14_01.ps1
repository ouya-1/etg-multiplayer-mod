# Offline only: scan syntax trees, then compile the production projection in memory.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$src = Join-Path $root 'src'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$refs = @((Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll').FullName)
$refs += [Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location
$scan = @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W1401Audit
{
    public static int Files, Writes, Escapes, CoreCount, Facades;
    static bool Target(string s) { return s == "localCloneWaiting" || s == "teamCloneSlot"; }
    static bool TargetLvalue(ExpressionSyntax e)
    {
        var id = e as IdentifierNameSyntax;
        if (id != null) return Target(id.Identifier.ValueText);
        var m = e as MemberAccessExpressionSyntax;
        if (m != null) return Target(m.Name.Identifier.ValueText);
        var p = e as ParenthesizedExpressionSyntax;
        return p != null && TargetLvalue(p.Expression);
    }
    static bool IsWrite(SyntaxNode n)
    {
        var a = n as AssignmentExpressionSyntax;
        if (a != null) return TargetLvalue(a.Left);
        var p = n as PrefixUnaryExpressionSyntax;
        if (p != null) return (p.IsKind(SyntaxKind.PreIncrementExpression) || p.IsKind(SyntaxKind.PreDecrementExpression)) && TargetLvalue(p.Operand);
        var q = n as PostfixUnaryExpressionSyntax;
        return q != null && (q.IsKind(SyntaxKind.PostIncrementExpression) || q.IsKind(SyntaxKind.PostDecrementExpression)) && TargetLvalue(q.Operand);
    }
    static bool IsEscape(SyntaxNode n)
    {
        var a = n as ArgumentSyntax;
        return a != null && a.RefKindKeyword.RawKind != 0 && TargetLvalue(a.Expression);
    }
    static string Compact(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static string Owner(SyntaxNode n) { var c = n.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault(); return c == null ? "" : c.Identifier.ValueText; }
    static void Require(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    public static int Negative()
    {
        int rejected = 0;
        foreach (string statement in new [] {"x.localCloneWaiting = true;", "++x.teamCloneSlot;", "Take(ref x.localCloneWaiting);", "Take(out x.teamCloneSlot);"}) {
            var sample = Parse("class Bad { void F(Bad x) {" + statement + "} }");
            try { foreach (var n in sample.DescendantNodes()) AuditAccess(n, "synthetic", false); }
            catch (InvalidOperationException) { rejected++; }
        }
        Require(rejected == 4, "negative controls escaped audit"); return rejected;
    }
    static void AuditAccess(SyntaxNode n, string file, bool count)
    {
        if ((!IsWrite(n) && !IsEscape(n)) || Owner(n) == "TeamCloneWaitSlotCore") return;
        if (count) { if (IsWrite(n)) Writes++; else Escapes++; }
        throw new InvalidOperationException("external write/escape " + file + ":" + (n.GetLocation().GetLineSpan().StartLinePosition.Line + 1));
    }
    static SyntaxNode Parse(string s) { return CSharpSyntaxTree.ParseText(s, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot(); }
    static IEnumerable<string> Sources(string dir)
    {
        Require((File.GetAttributes(dir) & FileAttributes.ReparsePoint) == 0, "unexpected link: " + dir);
        foreach (string f in Directory.EnumerateFiles(dir, "*.cs")) {
            Require((File.GetAttributes(f) & FileAttributes.ReparsePoint) == 0, "unexpected link: " + f); yield return f;
        }
        foreach (string d in Directory.EnumerateDirectories(dir)) foreach (string f in Sources(d)) yield return f;
    }
    static List<SyntaxNode> parts = new List<SyntaxNode>();
    public static string Inspect(string src)
    {
        foreach (string f in Sources(src)) {
            string s = File.ReadAllText(f); SyntaxNode root = Parse(s); Files++;
            if (!s.Contains("localCloneWaiting") && !s.Contains("teamCloneSlot") && !s.Contains("teamCloneWaitSlot") && !s.Contains("\\u") && !s.Contains("\\U")) continue;
            var nodes = root.DescendantNodes().ToList(); parts.Add(root);
            foreach (var n in nodes) {
                var c = n as ClassDeclarationSyntax;
                if (c != null && c.Identifier.ValueText == "TeamCloneWaitSlotCore") {
                    CoreCount++;
                    Require(Owner(c) == "EtgMultiplayerPlugin" && c.Modifiers.Any(SyntaxKind.PrivateKeyword) && c.Modifiers.Any(SyntaxKind.SealedKeyword), "bad core");
                    var storage = c.Members.OfType<FieldDeclarationSyntax>().ToArray();
                    Require(storage.Length == 2 && storage.All(d => d.Modifiers.Any(SyntaxKind.PrivateKeyword) && !d.Modifiers.Any(SyntaxKind.StaticKeyword) && d.Declaration.Variables.Count == 1 && Target(d.Declaration.Variables[0].Identifier.ValueText)), "bad core storage");
                    foreach (var member in c.Members.Except(storage)) {
                        var m = member as MethodDeclarationSyntax; var p = member as PropertyDeclarationSyntax;
                        Require((m != null && (m.ReturnType.ToString() == "void" || m.ReturnType.ToString() == "byte") && m.ParameterList.Parameters.All(v => v.Modifiers.Count == 0 && (v.Type.ToString() == "byte" || v.Type.ToString() == "int")))
                            || (p != null && (p.Type.ToString() == "bool" || p.Type.ToString() == "byte") && p.AccessorList.Accessors.Count == 1 && p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)), "mutable escape surface");
                    }
                }
                var field = n as FieldDeclarationSyntax;
                if (field != null && field.Declaration.Variables.Any(v => Target(v.Identifier.ValueText))) Require(Owner(n) == "TeamCloneWaitSlotCore", "external field: " + f);
                var prop = n as PropertyDeclarationSyntax;
                if (prop != null && Target(prop.Identifier.ValueText)) {
                    Facades++;
                    string getter = prop.Identifier.ValueText == "teamCloneSlot" ? "SelectedSlot" : "LocalWaiting";
                    Require(Owner(prop) == "EtgMultiplayerPlugin" && Compact(prop.AccessorList) == "{get{returnteamCloneWaitSlot."+getter+";}}", "invalid compat getter: " + f);
                }
                AuditAccess(n, f, true);
            }
        }
        Require(CoreCount == 1 && Facades == 2 && Files > 0, "core/facade count");
        var all = parts.SelectMany(r => r.DescendantNodes()).ToArray();
        var core = all.OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "TeamCloneWaitSlotCore");
        var own = all.OfType<FieldDeclarationSyntax>().Single(d => d.Declaration.Variables.Any(v => v.Identifier.ValueText == "teamCloneWaitSlot"));
        Require(own.Modifiers.Any(SyntaxKind.PrivateKeyword) && own.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) && !own.Modifiers.Any(SyntaxKind.StaticKeyword), "non-instance owner");
        var facade = all.OfType<PropertyDeclarationSyntax>().Where(p => Target(p.Identifier.ValueText));
        var select = all.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "TryBeginTeamClone");
        var prefix = all.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "NetworkClonePrefix");
        var apply = all.OfType<ExpressionStatementSyntax>().Single(s => Compact(s) == "flags=teamCloneWaitSlot.ApplyLocalVitals(flags);");
        var vitals = ((BlockSyntax)apply.Parent).Statements;
        int ix = vitals.IndexOf(apply);
        string vitalsProjection = string.Join("\n",vitals.Skip(ix-1).Take(3).Select(s=>s.ToString()));
        var receipt = all.OfType<IfStatementSyntax>().Single(i => i.Statement is ExpressionStatementSyntax && i.Statement.ToString().Contains("teamCloneWaitSlot.RestoreJournalWait("));
        var failure = all.OfType<IfStatementSyntax>().Single(i => Compact(i.Condition) == "!completed||!disposed" && i.Statement.ToString().Contains("cloneFloorPreparation.ReleaseFailedSlot()"));
        var reset = all.OfType<BlockSyntax>().Single(b => b.Statements.Any(s => Compact(s) == "cloneFloorPreparation.ResetRunSelection();"));
        var resetSteps = reset.Statements.Where(s => s is ExpressionStatementSyntax && (Compact(s).StartsWith("cloneFloorPreparation.") || Compact(s).StartsWith("teamCloneWaitSlot."))).ToArray();
        Require(resetSteps.Length == 4, "reset steps");
        return core.ToString() + "\n" + own + "\n" + string.Join("\n",facade.Select(p=>p.ToString())) + "\n" + select
            + "\n" + prefix + "\nbyte Vitals(byte flags) {" + vitalsProjection + " return flags;}"
            + "\nvoid Journal(Completion completion) {" + receipt + "}"
            + "\nvoid Failure() {" + string.Join("\n",((BlockSyntax)failure.Statement).Statements.Take(3).Select(s=>s.ToString())) + "}"
            + "\nvoid ResetRun() {" + string.Join("\n",resetSteps.Select(s=>s.ToString())) + "}";
    }
}
'@
# PowerShell bundles Roslyn built for an earlier System.Runtime on some hosts.
Add-Type -TypeDefinition $scan -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702'
$neg = [W1401Audit]::Negative()
$projection = [W1401Audit]::Inspect($src)
$head = @'
using System;
using System.Collections.Generic;
public class EtgMultiplayerPlugin {
'@
$tail = @'
    public class PlayerController {}
    class GameManager {
        public static readonly GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    static EtgMultiplayerPlugin Instance;
    bool sessionStarted, localGunSoulWaiting;
    const int MaxPeers = 3;
    class PlayerVitals { public byte flags; }
    class After { public byte flags; }
    class Completion { public object journalReceipt; public After after; }
    bool[] connected = new bool[4];
    Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
    int hostFloorCounter = 9, calls;
    byte chosen;
    bool CoopSlotConnected(int s) { return connected[s]; }
    void BeginLocalClone(int floor, byte slot) { Check(floor == 10 && slot == teamCloneSlot, "published before begin"); chosen = slot; calls++; }
    class Prep {
        EtgMultiplayerPlugin p; int step;
        public Prep(EtgMultiplayerPlugin p) { this.p=p; }
        public void EndPending() { Check(step++==0 && p.localCloneWaiting && p.teamCloneSlot==3, "end pending first"); }
        public void ResetRunSelection() { Check(step++==1 && !p.localCloneWaiting && p.teamCloneSlot==3, "reset selection after wait before slot"); }
        public void ReleaseFailedSlot() { Check(step++==0 && p.teamCloneSlot==3, "release preparation slot first"); }
        public void ForgetFailedFloor() { Check(step++==1 && p.teamCloneSlot==0, "forget floor after release"); }
        public bool Done { get { return step==2; } }
    }
    Prep cloneFloorPreparation;
    static int checks;
    static void Check(bool ok,string label) { checks++; if (!ok) throw new Exception(label); }
    public static int Run() {
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin(); var c=a.teamCloneWaitSlot;
        Check(!a.localCloneWaiting && a.teamCloneSlot==0 && !b.localCloneWaiting && b.teamCloneSlot==0,"defaults");
        var player=GameManager.Instance.PrimaryPlayer;
        Check(NetworkClonePrefix(player),"no session owner");
        Instance=a; Check(NetworkClonePrefix(player) && !a.localCloneWaiting,"inactive session");
        a.sessionStarted=true; Check(NetworkClonePrefix(new PlayerController()) && !a.localCloneWaiting,"non-primary");
        Check(!NetworkClonePrefix(player) && a.localCloneWaiting,"native prefix requests local wait");
        a.playerVitals[1]=new PlayerVitals {flags=5}; a.playerVitals[2]=new PlayerVitals {flags=37}; a.playerVitals[3]=new PlayerVitals{flags=5};
        a.connected[2]=a.connected[3]=true;
        Check(a.TryBeginTeamClone() && a.chosen==3 && a.calls==1,"first connected waiting; slot+1");
        Check(!b.localCloneWaiting && b.teamCloneSlot==0,"isolation");
        a.connected[0]=true;
        Check(a.TryBeginTeamClone() && a.chosen==1 && a.calls==2,"host waiting first");
        a.localGunSoulWaiting=true;
        Check(a.Vitals(3)==39 && a.localCloneWaiting && a.localGunSoulWaiting,"down/falling clone and gun bits");
        Check(a.Vitals(2)==2 && !a.localCloneWaiting && !a.localGunSoulWaiting,"alive clears both waits");
        Check(c.ApplyLocalVitals(33)==33 && !a.localCloneWaiting,"preserve nonclone bits");
        a.playerVitals[2].flags=1; a.playerVitals.Remove(3);
        Check(!a.TryBeginTeamClone() && a.calls==2 && a.teamCloneSlot==1,"no eligible does not publish");
        a.Journal(new Completion()); Check(!a.localCloneWaiting,"absent receipt leaves false");
        a.Journal(new Completion{journalReceipt=new object(),after=new After{flags=5}}); Check(a.localCloneWaiting,"receipt restores bit");
        a.Journal(new Completion()); Check(a.localCloneWaiting,"absent receipt leaves true");
        a.Journal(new Completion{journalReceipt=new object(),after=new After{flags=33}}); Check(!a.localCloneWaiting,"receipt clears absent bit");
        c.SelectWaitingSlot(2); a.cloneFloorPreparation=new Prep(a); a.Failure();
        Check(a.cloneFloorPreparation.Done && a.teamCloneSlot==0,"failed preparation order");
        c.RequestLocalClone(); c.SelectWaitingSlot(2); a.cloneFloorPreparation=new Prep(a); a.ResetRun();
        Check(a.cloneFloorPreparation.Done && !a.localCloneWaiting && a.teamCloneSlot==0,"whole-run reset order");
        return checks;
    }
}
'@
Add-Type -TypeDefinition ($head + [Environment]::NewLine + $projection + [Environment]::NewLine + $tail) -CompilerOptions '/langversion:5'
$count = [EtgMultiplayerPlugin]::Run()
Write-Output "PASS T3-P2-W14-01 src=$([W1401Audit]::Files) core=1 getterOnly=2 externalWrites=0 refOut=0 mutableEscapes=0 negative=$neg behavior=$count C#5 in-memory"
