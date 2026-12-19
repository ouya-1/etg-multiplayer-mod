#requires -Version 7.0
# #2733. All generated syntax trees, assemblies, and negative controls stay in memory.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$paths = @([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) +
    @([Microsoft.CodeAnalysis.SyntaxNode].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@($paths | Sort-Object -Unique | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) })
function Compile-CSharp5([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse)
    $dll = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W909_' + [guid]::NewGuid().ToString('N'), [Microsoft.CodeAnalysis.SyntaxTree[]]@($tree), $refs, $opts)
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
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W909Audit {
    const string Raw = "goopApplyingFriendly", Guard = "friendlyGoopReplayGuard", Core = "FriendlyGoopReplayGuardCore";
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Need(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); }
    static bool Named(SyntaxToken token, string name) { return token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == name; }
    static string Flat(SyntaxNode node) { return String.Concat(node.DescendantTokens().Select(t => t.Text)); }
    static bool Alias(SyntaxNode node) {
        return node is RefExpressionSyntax || node is MakeRefExpressionSyntax || node.IsKind(SyntaxKind.AddressOfExpression) ||
            (node is ArgumentSyntax && ((ArgumentSyntax)node).RefKindKeyword.RawKind != 0);
    }
    static void Boundary(SyntaxNode root, ClassDeclarationSyntax core, FieldDeclarationSyntax owner, bool ticketFile, string path) {
        foreach (var trivia in root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!SyntaxFactory.ParseTokens(trivia.ToString()).Any(t => Named(t, Raw) || Named(t, Guard)), "conditional field/owner: " + path);
        foreach (var token in root.DescendantTokens().Where(t => Named(t, Raw) || Named(t, Guard))) {
            string at = path + ":" + (token.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
            if (Named(token, Raw)) {
                var type = token.Parent.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
                // No src caller needs a raw read: rejecting all raw external names covers
                // qualified/unqualified writes, compound updates, increments, and ref/out.
                Need(core != null && type != null && type.Span == core.Span, "external raw field: " + at);
                Need(!token.Parent.AncestorsAndSelf().Any(Alias), "by-ref field escape: " + at);
                continue;
            }
            if (owner != null && owner.Span.Contains(token.Span)) continue;
            Need(ticketFile, "external owner: " + at);
            var id = token.Parent as IdentifierNameSyntax;
            var parent = id == null ? null : id.Parent as MemberAccessExpressionSyntax;
            ExpressionSyntax receiver = parent != null && parent.Name == id ? (ExpressionSyntax)parent : id;
            var member = receiver == null ? null : receiver.Parent as MemberAccessExpressionSyntax;
            Need(member != null && member.Expression == receiver, "owner escape: " + at);
            if (member.Name.Identifier.ValueText == "ApplyingFriendly") {
                ExpressionSyntax value = member;
                while (value.Parent is ParenthesizedExpressionSyntax) value = (ExpressionSyntax)value.Parent;
                var assignment = value.Parent as AssignmentExpressionSyntax;
                Need((assignment == null || assignment.Left != value) && !Alias(value.Parent) &&
                    !value.Parent.IsKind(SyntaxKind.PreIncrementExpression) && !value.Parent.IsKind(SyntaxKind.PreDecrementExpression) &&
                    !value.Parent.IsKind(SyntaxKind.PostIncrementExpression) && !value.Parent.IsKind(SyntaxKind.PostDecrementExpression),
                    "observation write/alias: " + at);
            } else {
                var call = member.Parent as InvocationExpressionSyntax;
                Need(call != null && call.Expression == member &&
                    new[]{"EnterOp", "RestoreAfterOp", "ClearFloor"}.Contains(member.Name.Identifier.ValueText), "non-command owner use: " + at);
            }
        }
    }
    static void InOrder(IEnumerable<StatementSyntax> stmts, string name, params string[] required) {
        var list = stmts.Select(Flat).ToList(); int i = -1;
        foreach (string s in required) {
            i = list.FindIndex(i + 1, x => x == s);
            Need(i >= 0 && list.Count(x => x == s) == 1, name + ": " + s);
        }
    }
    static void FloorOrder(BlockSyntax b) {
        InOrder(b.Statements, "floor reset order", "goopFriendlyAuthorDepth=0;", Guard+".ClearFloor();", "friendlyGoopCells.Clear();", "friendlyGoopDoers.Clear();");
    }
    static int negatives;
    static void MustReject(Action test, string reason) {
        try { test(); }
        catch (InvalidOperationException e) { if (!e.Message.StartsWith(reason, StringComparison.Ordinal)) throw; negatives++; return; }
        throw new InvalidOperationException("negative control was admitted: " + reason);
    }
    static void BadBoundary(string code, string reason, bool mayUseOwner) {
        MustReject(delegate { Boundary(CSharpSyntaxTree.ParseText(code, Options).GetRoot(), null, null, mayUseOwner, "mutation"); }, reason);
    }
    static ClassDeclarationSyntax Plugin(SyntaxNode root) {
        return root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "EtgMultiplayerPlugin");
    }
    static MethodDeclarationSyntax Method(ClassDeclarationSyntax cls, string name) {
        return cls.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
    }
    public static string[] Project(string src) {
        string friendlyPath = Path.GetFullPath(Path.Combine(src, "Gameplay/ItemsAndOther/Goop/EtgMultiplayerGoopFriendly.cs"));
        string applyPath = Path.GetFullPath(Path.Combine(src, "Gameplay/ItemsAndOther/Goop/EtgMultiplayerGoopReplayApply.cs"));
        string wirePath = Path.GetFullPath(Path.Combine(src, "Networking/EtgMultiplayerGoopWire.cs"));
        string members = null, window = null, op = null;
        ClassDeclarationSyntax wire = null;
        var wireNames = new HashSet<string> { "EternalRemainingTicks" };
        int files = 0, coreWrites = 0;
        foreach (string path in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)) {
            files++;
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path), Options, path);
            var root = tree.GetRoot();
            bool friendlyFile = path.Equals(friendlyPath, StringComparison.OrdinalIgnoreCase);
            bool applyFile = path.Equals(applyPath, StringComparison.OrdinalIgnoreCase);
            ClassDeclarationSyntax core = null; FieldDeclarationSyntax owner = null;
            if (friendlyFile || applyFile || path.Equals(wirePath, StringComparison.OrdinalIgnoreCase)) {
                var err = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
                Need(err == null, "target C#5 syntax: " + err);
                if (friendlyFile) {
                    var plugin = Plugin(root);
                    core = plugin.Members.OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == Core);
                    owner = plugin.Members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == Guard));
                    Need(core.Modifiers.Any(SyntaxKind.PrivateKeyword) && core.Modifiers.Any(SyntaxKind.SealedKeyword), "private sealed core");
                    Need(Flat(owner) == "privatereadonly"+Core+Guard+"=new"+Core+"();", "per-plugin owner");
                    var field = core.Members.OfType<FieldDeclarationSyntax>().Single();
                    Need(field.Modifiers.Any(SyntaxKind.PrivateKeyword) && !field.Modifiers.Any(SyntaxKind.StaticKeyword) &&
                        field.Declaration.Type.ToString() == "bool" && field.Declaration.Variables.Single().Identifier.ValueText == Raw, "private instance bool");
                    var prop = core.Members.OfType<PropertyDeclarationSyntax>().Single();
                    Need(prop.Identifier.ValueText == "ApplyingFriendly" && prop.Type.ToString() == "bool" &&
                        prop.AccessorList.Accessors.Single().IsKind(SyntaxKind.GetAccessorDeclaration), "observation must be getter-only bool");
                    var methods = core.Members.OfType<MethodDeclarationSyntax>().ToArray();
                    Need(core.Members.Count == 2 + methods.Length && methods.Length == 3 &&
                        methods.All(m => m.ReturnType.ToString() == "void" && !m.Modifiers.Any(SyntaxKind.StaticKeyword) &&
                            m.ParameterList.Parameters.All(p => p.Modifiers.Count == 0 && p.Type.ToString() == "bool")), "value-only commands; no mutable return/alias");
                    coreWrites = core.DescendantNodes().OfType<AssignmentExpressionSyntax>().Count(a => a.Left.DescendantTokens().Any(t => Named(t, Raw)));
                    var reset = Method(plugin, "ClearFriendlyGoopFloorState"); FloorOrder(reset.Body);
                    members = owner + "\n" + core + "\n" + reset + "\n" + Method(plugin, "TrackFriendlyGoopCellAdd");
                } else if (applyFile) {
                    var body = Method(Plugin(root), "ApplyGoopOp").Body.Statements.ToList();
                    var locals = body.OfType<LocalDeclarationStatementSyntax>().ToArray();
                    var creation = locals.Single(s => s.Declaration.Variables.Any(v => v.Identifier.ValueText == "creation"));
                    int begin = body.IndexOf(locals.Single(s => s.Declaration.Variables.Any(v => v.Identifier.ValueText == "previousTiming")));
                    var guard = body.OfType<TryStatementSyntax>().Single(t => t.Finally != null && t.Finally.DescendantTokens().Any(x => Named(x, Guard)));
                    int end = body.IndexOf(guard); Need(begin < end && body.IndexOf(creation) < begin, "missing replay setup");
                    InOrder(body.Skip(begin).Take(end - begin), "replay entry order",
                        "boolpreviousFriendly="+Guard+".ApplyingFriendly;", "goopState.Capture.EnterReplay();", "goopState.Causality.OpId=op.opId;",
                        "goopState.Causality.Creating=creation;", "if(creation)goopState.Capture.BeginCreationReplay();", Guard+".EnterOp(op.friendlySource);");
                    InOrder(guard.Finally.Block.Statements, "replay restore order", "goopState.Capture.RestoreReplay(previousAdd,previousTiming,previous);",
                        "goopState.Causality.OpId=previousOp;", "goopState.Causality.Creating=previousCreation;", Guard+".RestoreAfterOp(previousFriendly);");
                    // Keep the WHOLE protected product block including its actual native calls,
                    // early returns and finally. Only the surrounding admission and native services are stubs.
                    var kept = new[]{(StatementSyntax)creation}.Concat(body.Skip(begin).Take(end - begin + 1)).ToList();
                    foreach (var a in kept.SelectMany(s => s.DescendantNodes().OfType<MemberAccessExpressionSyntax>()))
                        if (a.Expression.ToString() == "GoopWire") wireNames.Add(a.Name.Identifier.ValueText);
                    window = String.Join("\n", kept.Select(s => s.ToString()));
                } else {
                    wire = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "GoopWire");
                    op = root.DescendantNodes().OfType<StructDeclarationSyntax>().Single(s => s.Identifier.ValueText == "GoopOpWire").ToString();
                }
            }
            Boundary(root, core, owner, friendlyFile || applyFile, path);
        }
        Need(members != null && window != null && wire != null && op != null && coreWrites == 3, "incomplete source projection");
        var constants = wire.Members.OfType<FieldDeclarationSyntax>().Where(f => f.Declaration.Variables.Any(v => wireNames.Contains(v.Identifier.ValueText))).ToArray();
        BadBoundary("class Other {void M(){this.goopApplyingFriendly=true;}}", "external raw field", false);
        BadBoundary("class Other {void M(){x.goopApplyingFriendly ^= true;}}", "external raw field", false);
        BadBoundary("class Other {void M(){F(ref x.goopApplyingFriendly);}}", "external raw field", false);
        BadBoundary("class Other {void M(){F(out goopApplyingFriendly);}}", "external raw field", false);
        BadBoundary("#if UNUSED\nclass Other {void M(){goopApplyingFriendly=false;}}\n#endif", "conditional field/owner", false);
        BadBoundary("class Other {object M(){return friendlyGoopReplayGuard;}}", "owner escape", true);
        BadBoundary("class Other {void M(){F(out friendlyGoopReplayGuard.ApplyingFriendly);}}", "observation write/alias", true);
        BadBoundary("class Other {void M(){friendlyGoopReplayGuard.ApplyingFriendly=true;}}", "observation write/alias", true);
        MustReject(delegate { FloorOrder((BlockSyntax)SyntaxFactory.ParseStatement("{friendlyGoopReplayGuard.ClearFloor();goopFriendlyAuthorDepth=0;friendlyGoopCells.Clear();friendlyGoopDoers.Clear();}")); }, "floor reset order");
        Console.WriteLine("Roslyn src={0}, privateFields=1, coreWrites={1}, externalRawReads=0, externalWrites=0, refOut=0, mutableEscapes=0, negatives={2}/{2}", files, coreWrites, negatives);
        return new[]{ members, window, op + "\nstatic class GoopWire {\n" + String.Join("\n", constants.Select(f => f.ToString())) + "\n}" };
    }
}
'@
$parts = $audit.GetType('W909Audit')::Project([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../../src')))

$fixture = @'
using System;
using System.Collections.Generic;
/*WIRE*/
public class EtgMultiplayerPlugin {
    /*MEMBERS*/
    struct Vector2 { public Vector2(float x, float y) {} }
    struct IntVector2 { int x, y; public IntVector2(int x,int y) { this.x=x; this.y=y; } }
    sealed class DeadlyDeadlyGoopManager {
        public sealed class GoopPositionData {}
        public readonly Dictionary<IntVector2,GoopPositionData> cells = new Dictionary<IntVector2,GoopPositionData>();
        public Func<bool> step;
        public void AddGoopCircle(Vector2 a,float b,int c,bool d,int f) {}
        public void AddGoopRing(Vector2 a,float b,float c,int d,bool e,int f) {}
        public void AddGoopLine(Vector2 a,Vector2 b,float c) {} public void AddGoopRect(Vector2 a,Vector2 b) {}
        public void RemoveGoopCircle(Vector2 a,float b) {}
        public void IgniteGoopCircle(Vector2 a,float b) {} public void FreezeGoopCircle(Vector2 a,float b) {} public void ElectrifyGoopCircle(Vector2 a,float b) {}
        public void IgniteGoopLine(Vector2 a,Vector2 b,float c) {} public void FreezeGoopLine(Vector2 a,Vector2 b,float c) {} public void ElectrifyGoopLine(Vector2 a,Vector2 b,float c) {}
    }
    struct GoopAddObservation { public bool replayHandled, replayBlocked; public int tag; public DeadlyDeadlyGoopManager.GoopPositionData refreshed; }
    struct GoopTransformTiming {
        public int tag;
        public static void RetireBurn(EtgMultiplayerPlugin p, DeadlyDeadlyGoopManager m, IntVector2 c) {}
    }
    sealed class CaptureStub {
        public GoopAddObservation AddObservation; public GoopTransformTiming TransformTiming;
        public long BaselineProactiveOffers; public bool replay, lastFriendly; public int observations;
        public void EnterReplay() { replay = true; }
        public void BeginCreationReplay() { AddObservation = default(GoopAddObservation); }
        public void BeginTransformReplay(GoopTransformTiming timing) { TransformTiming = timing; }
        public void RestoreReplay(GoopAddObservation add, GoopTransformTiming timing, bool previous) { AddObservation=add; TransformTiming=timing; replay=previous; }
        public void TrackOwnership(EtgMultiplayerPlugin p,DeadlyDeadlyGoopManager m,IntVector2 c,bool friendly) { lastFriendly=friendly; observations++; }
    }
    sealed class CausalityStub { public ulong OpId; public bool Creating; }
    sealed class StateStub {
        public readonly CausalityStub Causality=new CausalityStub();
        public readonly CaptureStub Capture=new CaptureStub();
        public bool applyingNetworkGoop { get { return Capture.replay; } }
        public int goopCauseFormUnknowns, goopSourceCauseReplays, goopCellFaults, goopUnknownOpKindRejects;
    }
    readonly StateStub goopState=new StateStub();
    bool hosting, sessionStarted=true, goopNativeInstalling, goopHostHadActiveCells;
    int goopFriendlyAuthorDepth; float goopZeroCheckAt; long goopLastZeroCheckProactiveOffers;
    sealed class ClearProbe {
        public int count; public Action onClear;
        public void Clear() { if (onClear != null) onClear(); count=0; }
    }
    readonly ClearProbe friendlyGoopCells=new ClearProbe(), friendlyGoopDoers=new ClearProbe();
    static Dictionary<IntVector2,DeadlyDeadlyGoopManager.GoopPositionData> GoopNativeCells(DeadlyDeadlyGoopManager m) { return m.cells; }
    GoopTransformTiming GoopAgeTransformOp(object d,DeadlyDeadlyGoopManager m,GoopOpWire op,bool replay,float dwell) { return default(GoopTransformTiming); }
    bool GoopReplayCellAdd(DeadlyDeadlyGoopManager m,IntVector2 c,float fraction,bool suppress,int cause) {
        bool added=m.step(); if (added) goopState.Capture.AddObservation.replayHandled=true; return added;
    }
    bool GoopReplayCellRemove(DeadlyDeadlyGoopManager m,IntVector2 c) { return m.step(); }
    bool GoopReplayCellIgnite(DeadlyDeadlyGoopManager m,IntVector2 c) { return m.step(); }
    void NoteGoopUnresolved(ulong id,bool wasReceived) {}
    bool ReplayWindow(GoopOpWire op, DeadlyDeadlyGoopManager manager, out bool repairable) {
        bool finiteTransform=false, observeOilAdd=false, replay=true; object definition=null; float queueDwell=0f;
        repairable=false;
        /*WINDOW*/
        return true;
    }
    bool RunOp(ulong id,bool friendly,byte kind,Func<bool> native,out bool repair) {
        return ReplayWindow(new GoopOpWire{opId=id,friendlySource=friendly,kind=kind},new DeadlyDeadlyGoopManager{step=native},out repair);
    }
    bool Observe() {
        var manager=new DeadlyDeadlyGoopManager(); var cell=new IntVector2(2,3);
        manager.cells.Add(cell,new DeadlyDeadlyGoopManager.GoopPositionData());
        int before=goopState.Capture.observations; TrackFriendlyGoopCellAdd(manager,cell);
        Check(goopState.Capture.observations==before+1,"cell ownership observation reached"); return goopState.Capture.lastFriendly;
    }
    static int checks;
    static void Check(bool ok,string name) { if (!ok) throw new InvalidOperationException(name); checks++; }
    bool At(bool friendly,bool replay,ulong id,bool creation) {
        return friendlyGoopReplayGuard.ApplyingFriendly==friendly && goopState.applyingNetworkGoop==replay &&
            goopState.Causality.OpId==id && goopState.Causality.Creating==creation;
    }
    public static int Run() {
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
        Check(a.At(false,false,0,false) && b.At(false,false,0,false),"fresh independent defaults");
        a.goopFriendlyAuthorDepth=2; Check(!a.Observe(),"client ignores author depth");
        a.hosting=true; Check(a.Observe(),"host follows author depth"); a.hosting=false; a.goopFriendlyAuthorDepth=0;

        a.goopState.Causality.OpId=17; a.goopState.Capture.AddObservation.tag=31; a.goopState.Capture.TransformTiming.tag=47;
        bool repair;
        var sentinel=new Exception("native sentinel");
        bool result=a.RunOp(80,true,GoopWire.OpAddCell,delegate {
            Check(a.At(true,true,80,true) && a.Observe(),"outer friendly creation");
            Check(b.At(false,false,0,false),"other instance untouched");
            a.hosting=true; Check(!a.Observe(),"host ignores friendly replay without author depth"); a.hosting=false;
            bool innerRepair;
            bool denied=a.RunOp(81,false,GoopWire.OpIgniteCell,delegate {
                Check(a.At(false,true,81,false) && !a.Observe(),"nested non-friendly non-creation"); return false;
            },out innerRepair);
            Check(!denied && innerRepair && a.At(true,true,80,true),"inner native rejection restores outer scope");
            try {
                a.RunOp(82,false,GoopWire.OpIgniteCell,delegate {
                    Check(a.At(false,true,82,false),"nested throwing entry"); throw sentinel;
                },out innerRepair);
                throw new InvalidOperationException("lost nested exception");
            } catch (Exception e) { Check(Object.ReferenceEquals(e,sentinel),"exact nested exception propagated"); }
            Check(a.At(true,true,80,true),"nested exception restores outer scope");
            bool peer=b.RunOp(90,true,GoopWire.OpIgniteCell,delegate {
                Check(b.At(true,true,90,false) && a.At(true,true,80,true),"independent concurrent scopes"); return true;
            },out innerRepair);
            Check(peer && !innerRepair && b.At(false,false,0,false) && a.At(true,true,80,true),"peer restoration is isolated");
            return true;
        },out repair);
        Check(result && !repair && a.At(false,false,17,false),"normal restoration after creation");
        Check(a.goopState.Capture.AddObservation.tag==31 && a.goopState.Capture.TransformTiming.tag==47,"original add/timing observations restored");
        try {
            a.RunOp(83,true,GoopWire.OpAddCell,delegate { Check(a.At(true,true,83,true),"outer throwing entry"); throw sentinel; },out repair);
            throw new InvalidOperationException("lost outer exception");
        } catch (Exception e) { Check(Object.ReferenceEquals(e,sentinel),"exact outer exception propagated"); }
        Check(a.At(false,false,17,false) && !a.Observe(),"outer exception leaves no friendly leak");

        a.friendlyGoopReplayGuard.EnterOp(true); b.friendlyGoopReplayGuard.EnterOp(true);
        a.goopFriendlyAuthorDepth=4; a.friendlyGoopCells.count=2; a.friendlyGoopDoers.count=3;
        a.goopHostHadActiveCells=true; a.goopZeroCheckAt=9f; a.goopState.Capture.BaselineProactiveOffers=23;
        a.friendlyGoopCells.onClear=delegate { Check(a.goopFriendlyAuthorDepth==0 && !a.friendlyGoopReplayGuard.ApplyingFriendly &&
            a.friendlyGoopCells.count==2 && a.friendlyGoopDoers.count==3,"cells cleared after depth and friendly reset"); };
        a.friendlyGoopDoers.onClear=delegate { Check(a.friendlyGoopCells.count==0 && a.friendlyGoopDoers.count==3,"sources cleared after cells"); };
        a.ClearFriendlyGoopFloorState();
        Check(!a.friendlyGoopReplayGuard.ApplyingFriendly && a.friendlyGoopDoers.count==0 && !a.goopHostHadActiveCells &&
            a.goopZeroCheckAt==0f && a.goopLastZeroCheckProactiveOffers==23,"floor state reset");
        Check(b.friendlyGoopReplayGuard.ApplyingFriendly,"floor reset cannot affect peer");
        return checks;
    }
}
'@
$projection = $fixture.Replace('/*MEMBERS*/', $parts[0]).Replace('/*WINDOW*/', $parts[1]).Replace('/*WIRE*/', $parts[2])
$run = Compile-CSharp5 $projection
$passed = $run.GetType('EtgMultiplayerPlugin')::Run()
Write-Output "PASS T3-P2-W9-09 #2733: C#5 in-memory, $passed/$passed runtime checks; defaults, instance isolation, nesting, rejection, exceptions, floor order, host/client ownership."
