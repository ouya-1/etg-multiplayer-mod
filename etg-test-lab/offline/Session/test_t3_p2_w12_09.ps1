#requires -Version 7
# Offline #2769. No game assemblies, networking, compiler output or temporary files.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$c5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$dll = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$libs = [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator) +
    @([Microsoft.CodeAnalysis.SyntaxNode].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@($libs | Sort-Object -Unique | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) })
function Compile-C5([string[]]$sources) {
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($s in $sources) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s, $c5) })
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('Recovery09_' + [guid]::NewGuid().ToString('N'), $trees, $refs, $dll)
    $mem = [IO.MemoryStream]::new()
    try {
        $emit = $comp.Emit($mem)
        if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        [Reflection.Assembly]::Load($mem.ToArray())
    } finally { $mem.Dispose() }
}

$auditCode = @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class RecoveryAudit09 {
    const string Raw = "applyingRecovery", Anchor = "recoveryApplyScope", Core = "RecoveryApplyScopeCore";
    const string Inventory = "Session/EtgMultiplayerRecoveryState.cs", Soul = "Gameplay/Combat/EtgMultiplayerGunSoulRecovery.cs";
    const string CrestHost = "Gameplay/ItemsAndOther/Traversal/EtgMultiplayerCrestConversation.cs", CrestPolicy = "Gameplay/ItemsAndOther/Traversal/EtgMultiplayerCrestOffering.cs";
    static readonly CSharpParseOptions C5 = new CSharpParseOptions(LanguageVersion.CSharp5);
    public static int Files, RawFields, Facades, Anchors, CoreTypes, CoreWrites, CommandSites, OutsideReads;
    public static readonly HashSet<string> ReaderFiles = new HashSet<string>(StringComparer.Ordinal);
    static void Need(bool ok, string s) { if (!ok) throw new InvalidOperationException(s); }
    static bool Tracked(SyntaxToken t) { return t.IsKind(SyntaxKind.IdentifierToken) && (t.ValueText == Raw || t.ValueText == Anchor || t.ValueText == Core); }
    static ExpressionSyntax Operand(IdentifierNameSyntax id) {
        ExpressionSyntax e = id;
        var q = e.Parent as MemberAccessExpressionSyntax;
        if (q != null && q.Name == id) e = q;
        while (e.Parent is ParenthesizedExpressionSyntax) e = (ExpressionSyntax)e.Parent;
        return e;
    }
    static void Audit(SyntaxNode root, string path) {
        foreach (var d in root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!SyntaxFactory.ParseTokens(d.ToString()).Any(Tracked), "uninspected conditional access: " + path);
        foreach (var t in root.DescendantTokens().Where(Tracked)) {
            var n = t.Parent;
            string at = path + ":" + (t.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
            var owner = n.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().First();
            bool inCore = owner.Identifier.ValueText == Core && path == Inventory;
            if (t.ValueText == Core) {
                if (n is ClassDeclarationSyntax) {
                    Need(inCore && owner.Parent is ClassDeclarationSyntax && ((ClassDeclarationSyntax)owner.Parent).Identifier.ValueText == "EtgMultiplayerPlugin" &&
                        owner.Modifiers.Any(SyntaxKind.PrivateKeyword) && owner.Modifiers.Any(SyntaxKind.SealedKeyword), "core declaration: " + at);
                    CoreTypes++;
                }
                continue;
            }
            if (n is VariableDeclaratorSyntax) {
                var f = n.Parent.Parent as FieldDeclarationSyntax;
                Need(f != null && f.Modifiers.Any(SyntaxKind.PrivateKeyword) && !f.Modifiers.Any(SyntaxKind.StaticKeyword), "not private instance storage: " + at);
                if (t.ValueText == Raw) {
                    Need(inCore && f.Declaration.Type.ToString() == "bool", "external storage: " + at); RawFields++;
                } else {
                    Need(path == Inventory && owner.Identifier.ValueText == "EtgMultiplayerPlugin" && f.Declaration.Type.ToString() == Core &&
                        f.Modifiers.Any(SyntaxKind.ReadOnlyKeyword), "not an instance-owned core: " + at); Anchors++;
                }
                continue;
            }
            if (t.ValueText == Raw && n is PropertyDeclarationSyntax) {
                var p = (PropertyDeclarationSyntax)n;
                Need(path == Inventory && owner.Identifier.ValueText == "EtgMultiplayerPlugin" && p.Type.ToString() == "bool" &&
                    p.AccessorList != null && p.AccessorList.Accessors.Count == 1 && p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration), "writable facade: " + at);
                Facades++; continue;
            }
            var id = n as IdentifierNameSyntax;
            Need(id != null, "unexpected declaration: " + at);
            var e = Operand(id);
            if (t.ValueText == Anchor) {
                var member = e.Parent as MemberAccessExpressionSyntax;
                Need(member != null && member.Expression == e, "owner escape: " + at);
                if (member.Name.Identifier.ValueText == "IsApplying") {
                    var p = n.Ancestors().OfType<PropertyDeclarationSyntax>().FirstOrDefault();
                    Need(path == Inventory && p != null && p.Identifier.ValueText == Raw, "not facade getter: " + at);
                } else {
                    var method = n.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                    var invocation = member.Parent as InvocationExpressionSyntax;
                    Need(invocation != null && invocation.Expression == member && method != null &&
                        ((path == Inventory && method.Identifier.ValueText == "ApplyRecoveryInventory") ||
                         (path == Soul && method.Identifier.ValueText == "TickGunSoulRecoveryWorld")) &&
                        (member.Name.Identifier.ValueText == "BeginApply" || member.Name.Identifier.ValueText == "RestoreApply"), "unexpected command: " + at);
                    CommandSites++;
                }
                continue;
            }
            var arg = e.Parent as ArgumentSyntax;
            Need(!(arg != null && arg.RefKindKeyword.RawKind != 0) && !(e.Parent is RefExpressionSyntax) &&
                !(e.Parent is MakeRefExpressionSyntax) && !e.Parent.IsKind(SyntaxKind.AddressOfExpression), "reference escape: " + at);
            var assignment = e.Parent as AssignmentExpressionSyntax;
            bool write = (assignment != null && assignment.Left == e) || e.Parent.IsKind(SyntaxKind.PreIncrementExpression) ||
                e.Parent.IsKind(SyntaxKind.PostIncrementExpression) || e.Parent.IsKind(SyntaxKind.PreDecrementExpression) || e.Parent.IsKind(SyntaxKind.PostDecrementExpression);
            if (write) { Need(inCore, "external write: " + at); CoreWrites++; }
            else if (path != Inventory && path != Soul) { OutsideReads++; ReaderFiles.Add(Path.GetFileNameWithoutExtension(path)); }
        }
    }
    public static int NegativeControls() {
        string[,] samples = {
            {"p.applyingRecovery = false;", "external write:"}, {"p.@applyingRecovery |= true;", "external write:"},
            {"F(ref p.applyingRecovery);", "reference escape:"}, {@"F(out p.\u0061pplyingRecovery);", "reference escape:"},
            {"var a = __makeref(p.applyingRecovery);", "reference escape:"}, {"F(p.recoveryApplyScope);", "owner escape:"},
            {"\n#if LATER\np.applyingRecovery = true;\n#endif\n", "uninspected conditional access:"}
        };
        for (int i = 0; i < samples.GetLength(0); i++) {
            var tree = CSharpSyntaxTree.ParseText("class Fake { void M() {" + samples[i,0] + "} }", C5);
            Need(!tree.GetDiagnostics().Any(x => x.Severity == DiagnosticSeverity.Error), "invalid negative control");
            try { Audit(tree.GetRoot(), "control.cs"); }
            catch (InvalidOperationException ex) { if (!ex.Message.StartsWith(samples[i,1], StringComparison.Ordinal)) throw; continue; }
            throw new InvalidOperationException("missed control: " + samples[i,0]);
        }
        return samples.GetLength(0);
    }

    static MethodDeclarationSyntax Method(ClassDeclarationSyntax c, string name) { return c.Members.OfType<MethodDeclarationSyntax>().Single(x => x.Identifier.ValueText == name); }
    static FieldDeclarationSyntax Field(ClassDeclarationSyntax c, string name) { return c.Members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == name)); }
    // Sample in source order, directly after a guard command/assignment or guarded decrement.
    static readonly string[] guards = {Anchor,"pickupsLocalState","pickupStateReplay","pickupGrantAndIdentity","MidGameSaveData","EncounterTrackable",
        "suppressEncounterRecordDepth","suppressEncounterNotifyDepth","suppressRecoveryCustomNotifyDepth"};
    static BlockSyntax Mark(BlockSyntax block) {
        var statements = new List<StatementSyntax>();
        foreach (var s in block.Statements) {
            statements.Add(s);
            if ((s is ExpressionStatementSyntax || s is IfStatementSyntax) && s.DescendantTokens().Any(t => guards.Contains(t.ValueText)))
                statements.Add(SyntaxFactory.ParseStatement("Sample();"));
        }
        return block.WithStatements(SyntaxFactory.List(statements));
    }
    static string InventoryScope(MethodDeclarationSyntax m) {
        var outer = (TryStatementSyntax)m.Body.Statements.Last();
        var inner = (TryStatementSyntax)outer.Finally.Block.Statements.Single();
        var cleanup = (IfStatementSyntax)inner.Block.Statements.Single();
        Need(outer.Catches.Count == 0 && inner.Catches.Count == 0 && cleanup.Else == null, "recovery cleanup/finally structure");
        // Replace only native item work and native clone cleanup; keep admission, quarantine,
        // snapshots, completion, cleanup predicate, all guards and both finally blocks verbatim.
        var body = SyntaxFactory.Block(new[]{SyntaxFactory.ParseStatement("work();")}.Concat(outer.Block.Statements.Skip(outer.Block.Statements.Count - 2)));
        var clean = inner.Block.ReplaceNode(cleanup.Statement, SyntaxFactory.ParseStatement("cleanup();"));
        var guarded = inner.WithBlock(clean).WithFinally(inner.Finally.WithBlock(Mark(inner.Finally.Block)));
        var projected = outer.WithBlock(body).WithFinally(outer.Finally.WithBlock(outer.Finally.Block.ReplaceNode(inner, guarded)));
        return "void Inventory(PlayerController player, RecoveryInventory inventory, Action work, Action cleanup) " +
            Mark(m.Body.ReplaceNode(outer, projected)).NormalizeWhitespace();
    }
    static string SoulScope(MethodDeclarationSyntax m) {
        var outer = (TryStatementSyntax)m.Body.Statements.Last();
        var handler = outer.Catches.Single();
        Need(outer.Finally != null, "Gun Soul finally missing");
        var guarded = outer.WithBlock(SyntaxFactory.Block(SyntaxFactory.ParseStatement("work();"))).WithCatches(
            SyntaxFactory.SingletonList(handler.WithBlock(SyntaxFactory.Block(SyntaxFactory.ParseStatement("fault(error);")))));
        // Omit Unity world discovery before the first guard read; preserve the complete scoped suffix.
        var tail = m.Body.ReplaceNode(outer, guarded).Statements.SkipWhile(s => !s.DescendantTokens().Any(Tracked));
        return "void Soul(Action work, Action<Exception> fault) " + SyntaxFactory.Block(tail).NormalizeWhitespace();
    }
    // Only the recovery gate from each real Crest reader is projected. The rest performs native work.
    static string CrestGuard(ClassDeclarationSyntax host, string name) {
        var method = Method(host, name);
        var guard = method.Body.Statements.OfType<IfStatementSyntax>().Single(s => s.Condition.DescendantTokens().Any(t => t.ValueText == Raw));
        Need(guard.Else == null && guard.Statement is ReturnStatementSyntax, "Crest admission: " + name);
        var body = new List<StatementSyntax> { guard, SyntaxFactory.ParseStatement("crestPassed = true;") };
        if (name == "ApplyCrestOffering") body.Add(SyntaxFactory.ParseStatement("return true;"));
        return method.WithBody(SyntaxFactory.Block(body)).NormalizeWhitespace().ToString();
    }
    public static string Project(string src) {
        ClassDeclarationSyntax inv = null, soul = null, crest = null, policy = null;
        foreach (string path in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)) {
            string rel = Path.GetRelativePath(src, path).Replace('\\','/');
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path), C5, rel);
            var err = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
            Need(err == null, "C#5 syntax: " + err);
            var root = tree.GetRoot(); Files++; Audit(root, rel);
            if (rel == CrestPolicy) policy = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "CrestOfferingCoordinator");
            if (rel == CrestHost) crest = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "EtgMultiplayerPlugin");
            if (rel == Inventory || rel == Soul) {
                var plugin = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "EtgMultiplayerPlugin");
                if (rel == Inventory) inv = plugin; else soul = plugin;
            }
        }
        Need(RawFields == 1 && Facades == 1 && Anchors == 1 && CoreTypes == 1 && CoreWrites == 2 && CommandSites == 4, "storage or writer count");
        foreach (var name in new[]{"Magnificence","Spice","EncounterGuard","CrestConversation","Reconnect"})
            Need(ReaderFiles.Contains("EtgMultiplayer" + name), "missing read-only caller: " + name);
        var members = new SyntaxNode[]{inv.Members.OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == Core), Field(inv, Anchor),
            inv.Members.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == Raw), Method(inv,"RequireRecovery"),
            Field(inv,"recoveryInventoryQuarantine"), Field(inv,"recoveryActiveItems"), Method(inv,"CheckRecoveryInventoryQuarantine")};
        var transaction = policy.Members.OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "Transaction");
        var adapter = crest.Members.OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "CrestOfferingTransaction");
        Need(policy.Parent is NamespaceDeclarationSyntax && policy.Modifiers.ToString() == "internal static" &&
            adapter.BaseList.Types.Single().Type.ToString() == "CrestOfferingCoordinator.Transaction", "Crest transaction ownership");
        return "using System; using System.IO; using System.Collections.Generic; namespace Ticket2769 {\n" +
            policy.WithMembers(SyntaxFactory.SingletonList<MemberDeclarationSyntax>(transaction)).ToString() + "\npublic partial class EtgMultiplayerPlugin {\n" +
            adapter + "\n" + CrestGuard(crest,"PrepareLocalCrestOffering") + "\n" + CrestGuard(crest,"ApplyCrestOffering") + "\n" +
            String.Join("\n", members.Select(x => x.ToString())) + "\n" + InventoryScope(Method(inv,"ApplyRecoveryInventory")) + "\n" +
            SoulScope(Method(soul,"TickGunSoulRecoveryWorld")) + "\n} }";
    }
}
'@
$audit = (Compile-C5 @($auditCode)).GetType('RecoveryAudit09', $true)
$projection = $audit::Project((Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../src')).Path)
$negative = $audit::NegativeControls()

$harness = @'
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
namespace Ticket2769 { public class CrestOfferingFrame {} public partial class EtgMultiplayerPlugin {
    class CrestDoorBinding {}
    class GameManager {
        internal static bool HasInstance { get { return true; } }
        internal static readonly GameManager Instance = new GameManager();
        internal readonly PlayerController PrimaryPlayer = new PlayerController();
    }
    bool clientJournalRestoreActive, crestPassed;
    readonly object currentFloorDescriptor = new object();
    bool FloorAlreadyStandsHere(object floor) { return floor == currentFloorDescriptor; }
    void CheckCrestReaders(bool allow) {
        var tx = new CrestOfferingTransaction();
        crestPassed = false; PrepareLocalCrestOffering(tx); Check(crestPassed == allow, "Crest prepare recovery gate");
        crestPassed = false; Check(ApplyCrestOffering(tx) == allow && crestPassed == allow, "Crest apply recovery gate");
    }
    enum PlayableCharacters { First }
    class PlayerController { public PlayableCharacters characterIdentity; }
    class PickupObject {}
    class RecoveryInventory { public byte character; public readonly List<object> passives=new List<object>(), actives=new List<object>(); }
    sealed class Flag {
        public bool Active; public bool IsReplaying { get { return Active; } }
        public void Enter() { Active=true; } public void Restore(bool p) { Active=p; }
        public void BeginReplay() { Active=true; } public void RestoreReplay(bool p) { Active=p; }
        public void BeginGrant() { Active=true; } public void RestoreGrant(bool p) { Active=p; }
    }
    sealed class Local { public readonly Flag spawn=new Flag(); }
    readonly Local pickupsLocalState=new Local();
    readonly Flag pickupStateReplay=new Flag(), pickupGrantAndIdentity=new Flag();
    bool spawningSharedPickup { get { return pickupsLocalState.spawn.Active; } }
    bool applyingPickupGrant { get { return pickupGrantAndIdentity.Active; } }
    static class MidGameSaveData { internal static bool IsInitializingPlayerData; }
    static class EncounterTrackable { internal static bool SuppressNextNotification; }
    static int suppressEncounterRecordDepth, suppressEncounterNotifyDepth, suppressRecoveryCustomNotifyDepth;
    Guid wireSessionId,runId,participantId; uint sessionEpoch; byte mySlot; int myFloor,hostFloorCounter; bool IsClient;
    int validated; Action duringValidation;
    void ValidateRecoveryAssets(RecoveryInventory inventory) { validated++; if (duringValidation != null) duringValidation(); }
    int Phase() {
        return (spawningSharedPickup?1:0)|(pickupStateReplay.IsReplaying?2:0)|(applyingPickupGrant?4:0)|(applyingRecovery?8:0)|
            (MidGameSaveData.IsInitializingPlayerData?16:0)|(EncounterTrackable.SuppressNextNotification?32:0)|
            (suppressEncounterRecordDepth>0?64:0)|(suppressEncounterNotifyDepth>0?128:0)|(suppressRecoveryCustomNotifyDepth>0?256:0);
    }
    readonly List<int> trace=new List<int>();
    void Sample() { trace.Add(Phase()); }
    static int checks;
    static void Check(bool b,string label) { if (!b) throw new InvalidOperationException(label); checks++; }
    sealed class BodyFailure:Exception {} sealed class CleanupFailure:Exception {}
    static void FailBody(){ throw new BodyFailure(); }
    static void FailCleanup(){ throw new CleanupFailure(); }
    static readonly Action Noop=delegate{};
    static void Unexpected(Exception ex){ throw new InvalidOperationException("unexpected handler",ex); }
    void Recover(Action body,Action cleanup) { Inventory(new PlayerController(),new RecoveryInventory(),body,cleanup); }

    public static int Run() {
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
        const BindingFlags flags=BindingFlags.DeclaredOnly|BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        var owner=typeof(EtgMultiplayerPlugin); var c=typeof(RecoveryApplyScopeCore);
        var p=owner.GetProperty("applyingRecovery",flags);
        Check(p!=null && p.CanRead && !p.CanWrite && owner.GetField("applyingRecovery",flags)==null,"read-only facade, no plugin target field");
        var f=c.GetFields(flags).Single();
        Check(f.Name=="applyingRecovery" && f.IsPrivate && !f.IsStatic && f.FieldType==typeof(bool),"private per-instance bit");
        Check(owner.GetField("recoveryApplyScope",flags).IsInitOnly && !ReferenceEquals(a.recoveryApplyScope,b.recoveryApplyScope),"separate instances");
        Check(c.GetProperties(flags).All(x=>!x.CanWrite) && c.GetMethods(flags).All(x=>!x.IsStatic &&
            (x.ReturnType==typeof(void)||x.ReturnType==typeof(bool)) && x.GetParameters().All(v=>v.ParameterType==typeof(bool))),"no setter, byref or mutable surface");
        Check(a.Phase()==0 && b.Phase()==0,"initially clear");
        a.CheckCrestReaders(true);
        for(int mode=0;mode<3;mode++) {
            bool cleaned=false; int cleanupPhase=-1;
            Action body=delegate {
                Check(a.Phase()==511 && !b.applyingRecovery,"inventory guards active on owner");
                a.CheckCrestReaders(false); b.CheckCrestReaders(true);
                int validations=a.validated, samples=a.trace.Count;
                try { a.Recover(FailBody,FailCleanup); throw new Exception("inventory re-entry admitted"); }
                catch(InvalidDataException e){ Check(e.Message=="Recovery inventory restore is already active.","re-entry reason"); }
                Check(validations==a.validated && samples==a.trace.Count,"re-entry rejected before validation or guards");
                a.Soul(delegate{Check(a.applyingRecovery && !b.applyingRecovery,"nested Gun Soul work"); FailBody();},
                    delegate(Exception e){Check(e is BodyFailure && a.applyingRecovery,"handler still inside Gun Soul");});
                Check(a.applyingRecovery,"Gun Soul restored active enclosing scope");
                if(mode!=0) FailBody();
            };
            try {
                a.Recover(body,delegate{cleaned=true; cleanupPhase=a.Phase(); if(mode==2) FailCleanup();});
                Check(mode==0,"body error lost");
            } catch(BodyFailure) { Check(mode==1,"wrong body failure"); }
              catch(CleanupFailure) { Check(mode==2,"wrong cleanup failure"); }
            Check(cleaned==(mode!=0),"cleanup predicate");
            if (cleaned) Check(cleanupPhase==511,"failed inventory cleanup protected");
            var order=new[]{1,3,7,15,63,127,255,511,255,127,63,55,51,49,48,32,0};
            Check(a.trace.SequenceEqual(order),"inventory entry/unwind order: "+String.Join(",",a.trace));
            Check(a.Phase()==0 && !b.applyingRecovery,"inventory restored idle state"); a.trace.Clear();
        }
        bool nested=false;
        a.Soul(delegate {
            Check(a.applyingRecovery && !b.applyingRecovery,"standalone Gun Soul work");
            b.Soul(delegate{Check(a.applyingRecovery && b.applyingRecovery,"two live owners");},Unexpected);
            Check(a.applyingRecovery && !b.applyingRecovery,"other owner unwound independently");
            try { a.Soul(FailBody,delegate { Check(a.applyingRecovery,"throwing handler still protected"); FailCleanup(); }); }
            catch(CleanupFailure) { nested=true; }
            Check(nested && a.applyingRecovery,"throwing nested handler restored true");
        },Unexpected);
        Check(!a.applyingRecovery && !b.applyingRecovery,"standalone Gun Soul restored false");
        // Admission reads false. Change the ambient bit during validation, before the real snapshot,
        // to distinguish restoring the captured true from an unconditional clear in inventory's finally.
        a.duringValidation=delegate { a.recoveryApplyScope.BeginApply(); };
        a.pickupsLocalState.spawn.Enter(); a.pickupGrantAndIdentity.BeginGrant();
        MidGameSaveData.IsInitializingPlayerData=true; suppressEncounterRecordDepth=2; suppressRecoveryCustomNotifyDepth=3;
        a.Recover(delegate{Check(a.Phase()==511 && suppressEncounterRecordDepth==3 && suppressRecoveryCustomNotifyDepth==4,"pre-existing depths incremented");},FailCleanup);
        Check(a.applyingRecovery,"inventory restored its saved true");
        Check(a.spawningSharedPickup && a.applyingPickupGrant && !a.pickupStateReplay.IsReplaying && !b.applyingRecovery,"saved pickup guards restored");
        Check(MidGameSaveData.IsInitializingPlayerData && !EncounterTrackable.SuppressNextNotification &&
            suppressEncounterRecordDepth==2 && suppressEncounterNotifyDepth==0 && suppressRecoveryCustomNotifyDepth==3,"saved native guards and depths restored");
        return checks;
    }
} }
'@
function Run-Projection([string]$code) {
    $plugin = (Compile-C5 @($code,$harness)).GetType('Ticket2769.EtgMultiplayerPlugin', $true)
    $plugin::Run()
}
$runtime = Run-Projection $projection
# These compile, but each must fail the corresponding saved-true behavioral assertion.
foreach ($pair in @(
    @{saved='previousRecovery'; reason='Gun Soul restored active enclosing scope'},
    @{saved='oldRecovery'; reason='inventory restored its saved true'}
)) {
    $from = "recoveryApplyScope.RestoreApply($($pair.saved));"
    $mutant = $projection.Replace($from, 'recoveryApplyScope.RestoreApply(false);')
    if ($mutant -ceq $projection) { throw "Control did not change $from" }
    try { $null = Run-Projection $mutant }
    catch {
        if ($_.Exception.GetBaseException().Message -cne $pair.reason) { throw }
        $negative++; continue
    }
    throw "Forced-clear mutant survived: $from"
}
"PASS T3-P2-W12-09 #2769 src=$($audit::Files) pluginTargetFields=0 coreFields=$($audit::RawFields) coreWrites=$($audit::CoreWrites) commandSites=$($audit::CommandSites) externalWrites=0 refOut=0 mutableEscapes=0 readOnly=$($audit::OutsideReads)/$($audit::ReaderFiles.Count)files negative=$negative runtime=$runtime C#5 in-memory"
