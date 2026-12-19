#requires -Version 7.0
# Offline: Roslyn checks references across src, then compiles the real lease owner and its call sites in memory.
$ErrorActionPreference = 'Stop'
$refs = @((Get-ChildItem (Join-Path $PSHOME 'ref') -File -Filter '*.dll').FullName)
$refs += [Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location
$refs += [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class ConvictW1007Audit
{
    const string Field = "convictEndingReplay", Core = "ConvictEndingReplayLeaseCore";
    static readonly CSharpParseOptions C5 = new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Check(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static MethodDeclarationSyntax Method(SyntaxNode n, string name) {
        return n.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(x => x.Identifier.ValueText == name);
    }
    // Inspect the location written, not all identifiers below the LHS: lease.NativeVictoryReached is not the lease slot.
    static void Scan(SyntaxNode root, ClassDeclarationSyntax core, ref int writes, ref int escapes, ref int storage) {
        foreach (var n in root.DescendantNodes().OfType<VariableDeclaratorSyntax>().Where(x => x.Identifier.ValueText == Field)) {
            if (n.Parent.Parent is FieldDeclarationSyntax && n.Ancestors().OfType<ClassDeclarationSyntax>().First() != core) ++storage;
        }
        foreach (var id in root.DescendantNodes().OfType<IdentifierNameSyntax>().Where(x => x.Identifier.ValueText == Field)) {
            SyntaxNode n=id;
            var access=n.Parent as MemberAccessExpressionSyntax;
            if (access != null && access.Name==n) n=access;
            while(n.Parent is ParenthesizedExpressionSyntax) n=n.Parent;
            var arg=n.Parent as ArgumentSyntax;
            if ((arg!=null && arg.RefKindKeyword.RawKind!=0) || n.Parent is RefExpressionSyntax ||
                n.Parent.IsKind(SyntaxKind.AddressOfExpression)) ++escapes;
            if (core!=null && id.Ancestors().OfType<ClassDeclarationSyntax>().FirstOrDefault()==core) continue;
            var assign=n.Parent as AssignmentExpressionSyntax;
            if ((assign!=null && assign.Left==n) || n.Parent.IsKind(SyntaxKind.PreIncrementExpression) ||
                n.Parent.IsKind(SyntaxKind.PostIncrementExpression) || n.Parent.IsKind(SyntaxKind.PreDecrementExpression) ||
                n.Parent.IsKind(SyntaxKind.PostDecrementExpression)) ++writes;
        }
    }
    public static string Project(string src, string fixture) {
        SyntaxNode replay=null, terminal=null, restart=null, lifecycle=null, sequential=null;
        ClassDeclarationSyntax core=null;
        int files=0,writes=0,escapes=0,storage=0;
        foreach (string file in Directory.EnumerateFiles(src,"*.cs",SearchOption.AllDirectories)) {
            ++files;
            var tree=CSharpSyntaxTree.ParseText(File.ReadAllText(file),C5,file);
            var root=tree.GetRoot();
            ClassDeclarationSyntax local=null;
            switch(Path.GetFileName(file)) {
              case "EtgMultiplayerConvictDeathReplay.cs":
                replay=root; core=local=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(x=>x.Identifier.ValueText==Core); break;
              case "EtgMultiplayerTerminalCoordination.cs": terminal=root; break;
              case "EtgMultiplayerResultRestart.cs": restart=root; break;
              case "EtgMultiplayerLifecycle.cs": lifecycle=root; break;
              case "EtgMultiplayerSequentialPasts.cs": sequential=root; break;
            }
            int w=writes,e=escapes,s=storage;
            Scan(root,local,ref writes,ref escapes,ref storage);
            Check(writes==w && escapes==e && storage==s, "external write, ref/out escape or duplicate storage: "+file);
            Check(!root.DescendantTrivia().Any(t=>t.IsKind(SyntaxKind.DisabledTextTrivia) &&
                SyntaxFactory.ParseTokens(t.ToString()).Any(k=>k.ValueText==Field)), "unclassified conditional reference: "+file);
        }
        var bad=CSharpSyntaxTree.ParseText("class Bad { void M(){ target.convictEndingReplay=null; F(ref target.convictEndingReplay); F(out this.convictEndingReplay); target.convictEndingReplay.NativeVictoryReached=true; } }",C5).GetRoot();
        int bw=0,be=0,bs=0; Scan(bad,null,ref bw,ref be,ref bs);
        Check(bw==1 && be==2 && bs==0,"write/ref/out negatives or interior-write false positive");
        var backing=core.Members.OfType<FieldDeclarationSyntax>().Single();
        Check(Flat(backing)=="privateConvictEndingReplayLease"+Field+";","backing field must be private, per instance, default null");
        var slot=replay.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(d=>d.Declaration.Variables.Any(v=>v.Identifier.ValueText=="convictEndingLease"));
        Check(Flat(slot)=="privatereadonly"+Core+"convictEndingLease=new"+Core+"();","per-instance core");
        var facade=replay.DescendantNodes().OfType<PropertyDeclarationSyntax>().Single(p=>p.Identifier.ValueText==Field);
        var current=core.Members.OfType<PropertyDeclarationSyntax>().Single();
        foreach(var p in new[]{facade,current}) Check(p.Type.ToString()=="ConvictEndingReplayLease" && p.AccessorList.Accessors.Count==1 &&
            p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration),"getter-only lease, no collection return");
        Check(core.Members.All(m=>m==backing || m==current || m is MethodDeclarationSyntax &&
            ((MethodDeclarationSyntax)m).ReturnType.ToString()=="void" && ((MethodDeclarationSyntax)m).ParameterList.Parameters.All(p=>
            p.Type.ToString()=="ConvictEndingReplayLease" && p.Modifiers.Count==0)),"unexpected core API or collection exposure");
        var start=Method(replay,"StartConvictEndingReplay").Body.Statements.Select(Flat).ToArray();
        int reg=Array.IndexOf(start,"convictEndingLease.Register(lease);");
        Check(reg>0 && reg+2<start.Length && start[reg-1].StartsWith("lease.Driver=newBossNativePresentationDriver(",StringComparison.Ordinal)
            && start[reg+1]=="convictDeathReplayTailState.convictEndingReplays++;"
            && start[reg+2]=="lease.Coroutine=StartCoroutine(RunConvictEndingReplay(lease));","driver, register original, increment, then start coroutine");
        var settle=Method(restart,"ReleaseSettledEndingReplays").DescendantNodes().OfType<IfStatementSyntax>().Single(n=>Flat(n.Condition)==Field+"!=null");
        Check(Flat(settle.Statement)=="{convictEndingCompleted++;convictEndingLease.ReleaseCurrent();}","settlement count before clearing");
        var tryFinish=Method(terminal,"TryCompleteClientVictory");
        var guard=tryFinish.DescendantNodes().OfType<IfStatementSyntax>().Single(n=>Flat(n.Condition)=="!host.TerminalVictoryRequested");
        var guarded=((BlockSyntax)guard.Statement).Statements.Select(Flat).ToList();
        int page=guarded.IndexOf("if(!host.TryOpenTerminalVictoryPage())return;");
        Check(page>=0 && guarded.IndexOf("host.ReleaseSettledEndingReplays();")==page+1,"only settle after successful page request (once)");
        var open=Method(restart,"TryOpenTerminalVictoryPage");
        Check(Flat(open.Body)=="{OpenClientPastVictoryPage();returnvictorySettlementRequested;}","page opens before settlement flag read");
        var term=terminal.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(n=>n.Identifier.ValueText=="TerminalVictoryCoordinator");
        var termMembers=term.Members.Where(n=>new[]{"hostVictoryReceived","clientEndingStartDeadline","ReplayAborted","AbortReplay","ClearReplayAbort","ReceiveHostVictoryOutcome","TryCompleteClientVictory"}
            .Contains(n is FieldDeclarationSyntax ? ((FieldDeclarationSyntax)n).Declaration.Variables.Single().Identifier.ValueText :
                n is PropertyDeclarationSyntax ? ((PropertyDeclarationSyntax)n).Identifier.ValueText :
                n is MethodDeclarationSyntax ? ((MethodDeclarationSyntax)n).Identifier.ValueText : "")).ToArray();
        Check(termMembers.Length==7,"terminal owner projection");
        var termOwner=restart.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(n=>n.Declaration.Variables.Any(v=>v.Identifier.ValueText=="terminalReplaySettlement"));
        Check(Flat(termOwner)=="privatereadonlyTerminalVictoryCoordinatorterminalReplaySettlement=newTerminalVictoryCoordinator();","terminal owner is per plugin");
        string[] termViews={"clientEndingReplayAborted","TerminalVictoryRequested","HasTerminalEndingReplay","ClientEndingReplayRequired","ClientEndingReplayReady"};
        string terminalProjection="private sealed class TerminalVictoryCoordinator {"+string.Join("\n",termMembers.Select(n=>n.ToString()))+"}"+
            termOwner+string.Join("\n",termViews.Select(name=>restart.DescendantNodes().OfType<PropertyDeclarationSyntax>().Single(p=>p.Identifier.ValueText==name).ToString()))+open;
        var mark=lifecycle.DescendantNodes().OfType<IfStatementSyntax>().Single(n=>Flat(n.Condition)=="plugin.convictEndingMoveNextDepth!=0&&plugin."+Field+"!=null");
        var seq=sequential.DescendantNodes().OfType<IfStatementSyntax>().Single(n=>Flat(n.Condition)==Field+"!=null");
        var lease=replay.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(n=>n.Identifier.ValueText=="ConvictEndingReplayLease");
        Console.WriteLine("Roslyn: src={0}, external direct writes={1}, ref/out={2}, external backing fields={3}, collection escapes=0; write/ref/out negatives=3/3",files,writes,escapes,storage);
        return fixture.Replace("/*PRODUCT*/", string.Join("\n",new SyntaxNode[]{core,slot,facade,lease,Method(replay,"StartConvictEndingReplay"),
            Method(replay,"FinishConvictEndingReplay"),Method(replay,"ClearConvictReplays")}.Select(n=>n.ToString())))
            .Replace("/*TERMINAL*/",terminalProjection).Replace("/*SETTLE*/",settle.ToString()).Replace("/*MARK*/",mark.ToString()).Replace("/*SEQUENTIAL*/",seq.ToString());
    }
}
'@

$fixture = @'
using System;
using System.Collections;
using System.Reflection;
using EtgMultiplayerPlugin = ConvictW1007Runtime;
public class ConvictW1007Runtime
{
    /*PRODUCT*/
    class PlayerController {}
    struct Vector3 {}
    class Transform { public Vector3 position; }
    class GameObject { public Transform transform=new Transform(); public GameObject(string name) {} }
    class Camera { public bool ManualControl; public Vector3 OverridePosition; }
    class GameManager { public static bool HasInstance; public static GameManager Instance; public bool PreventPausing; public Camera MainCameraController; }
    static class Time { public static float unscaledTime,timeScale; }
    class ConvictPastController {
        public object gameObject=new object(); public bool Fail; public Action Invoke;
        IEnumerator HandleBossKilled(Transform anchor) {
            if(Invoke!=null) Invoke(); if(Fail) throw new Exception("injected failure");
            return new int[0].GetEnumerator();
        }
    }
    static readonly MethodInfo ConvictEndingRoutine=typeof(ConvictPastController).GetMethod("HandleBossKilled",BindingFlags.Instance|BindingFlags.NonPublic);
    class BossNativePresentationDriver {
        public enum Exit { Completed, Aborted }
        public int Steps; public Exit Result; public Exception Error; public Action Aborting;
        internal static Action Constructing;
        public BossNativePresentationDriver(IEnumerator routine,Func<bool> live,Func<float> clock,Func<float> scale,
            Func<object,bool> resumed,float stall,float budget,Func<object,bool> child) { if(Constructing!=null) Constructing(); }
        public void Abort() { if(Aborting!=null) Aborting(); }
    }
    class Tail { public long convictEndingReplays,convictEndingAborted,convictEndingAuthorityWritesBlocked; }
    readonly Tail convictDeathReplayTailState=new Tail();
    bool IsClient=true,victorySettlementRequested, victoryPageAvailable=true;
    /*TERMINAL*/
    class Floor { internal string scene; }
    Floor currentFloorDescriptor;
    ConvictEndingReplayLease guideEndingReplay;
    int convictEndingMoveNextDepth;
    long convictEndingCompleted;
    class Coroutine {}
    string trace="";
    bool finishDuringStop;
    Action<ConvictEndingReplayLease> restoring;
    Action onTry;
    ConvictEndingReplayLease seenAtRun;
    static int checks;
    static void Check(bool ok,string msg) { if(!ok) throw new Exception(msg); ++checks; }
    void LogBoth(string text) {}
    void DestroyConvictAnchor(ConvictEndingReplayLease lease) { trace+="D"; lease.Anchor=null; }
    void RestoreConvictEnding(ConvictEndingReplayLease lease) { trace+="R"; if(restoring!=null) restoring(lease); }
    void TryCompleteClientVictory() { trace+="V"; if(onTry!=null) onTry(); }
    void OpenClientPastVictoryPage() { if(victoryPageAvailable) victorySettlementRequested=true; }
    internal void ClearTimedOutTerminalReplay() { throw new Exception("fixture has an active replay"); }
    internal void ApplyPendingTerminalSettlement() {}
    internal void ReleaseSettledEndingReplays() { /*SETTLE*/ }
    void Settle() { terminalReplaySettlement.ReceiveHostVictoryOutcome(); terminalReplaySettlement.TryCompleteClientVictory(this); }
    static void Mark(ConvictW1007Runtime plugin) { /*MARK*/ }
    void Sequential() { /*SEQUENTIAL*/ }
    IEnumerator RunConvictEndingReplay(ConvictEndingReplayLease lease) { trace+="I"; seenAtRun=lease;
        Check(object.ReferenceEquals(lease,convictEndingReplay) && lease.Driver!=null,"driver registered before iterator"); return new int[0].GetEnumerator(); }
    Coroutine StartCoroutine(IEnumerator routine) { trace+="S";
        Check(seenAtRun==convictEndingReplay && convictDeathReplayTailState.convictEndingReplays>0,"registered and counted before coroutine");
        return new Coroutine(); }
    void StopCoroutine(Coroutine c) { trace+="S"; if(finishDuringStop) FinishConvictEndingReplay(convictEndingReplay,BossNativePresentationDriver.Exit.Aborted); }
    ConvictEndingReplayLease Start() {
        var ctrl=new ConvictPastController(); ctrl.Invoke=delegate {trace+="N"; Check(convictEndingReplay==null,"native invoked before registration");};
        BossNativePresentationDriver.Constructing=delegate {trace+="B"; Check(convictEndingReplay==null,"driver constructed before registration");};
        try {StartConvictEndingReplay(ctrl,new Vector3());} finally {BossNativePresentationDriver.Constructing=null;}
        return convictEndingReplay;
    }
    public static string Run() {
        var a=new ConvictW1007Runtime(); var b=new ConvictW1007Runtime();
        Check(a.convictEndingReplay==null && b.convictEndingReplay==null && a.convictEndingLease!=b.convictEndingLease,"initial null and independent owners");
        a.convictEndingMoveNextDepth=3; a.ClearConvictReplays(); a.Sequential(); Mark(a);
        Check(a.convictEndingMoveNextDepth==0 && !a.clientEndingReplayAborted && a.trace=="","empty reset/transition");
        a.StartConvictEndingReplay(new ConvictPastController{Fail=true},new Vector3());
        Check(a.convictEndingReplay==null && a.convictDeathReplayTailState.convictEndingReplays==0,"native failure not registered");
        var first=a.Start(); var second=b.Start();
        Check(first==a.seenAtRun && second==b.seenAtRun && first!=second && first.Coroutine!=null && a.trace=="NBIS","original identities and startup order");
        Check(a.Start()==first && a.trace=="NBIS" && a.convictDeathReplayTailState.convictEndingReplays==1,"duplicate start ignored");
        Mark(a); Check(!first.NativeVictoryReached,"no native mark outside MoveNext");
        a.convictEndingMoveNextDepth=1; Mark(a); Check(first.NativeVictoryReached && !second.NativeVictoryReached,"Lifecycle marked original lease only");
        a.trace=""; a.onTry=delegate {Check(a.convictEndingReplay==first && first.Finished && a.convictEndingCompleted==0,"finished awaits accepted settlement");};
        a.FinishConvictEndingReplay(first,BossNativePresentationDriver.Exit.Completed);
        Check(a.trace=="DV" && a.convictEndingReplay==first && a.convictDeathReplayTailState.convictEndingAborted==0,"native victory does not prematurely release");
        a.victoryPageAvailable=false; a.Settle();
        Check(a.convictEndingReplay==first && a.convictEndingCompleted==0,"page refusal must retain lease");
        a.victoryPageAvailable=true; a.Settle(); a.Settle(); a.FinishConvictEndingReplay(first,BossNativePresentationDriver.Exit.Aborted);
        Check(a.convictEndingCompleted==1 && a.convictEndingReplay==null && b.convictEndingReplay==second && a.trace=="DV","settle exactly once, other instance unaffected");
        // The previous terminal page accepted victory and forbids another replay in that round.
        a=new ConvictW1007Runtime(); var stale=a.Start(); var newer=new ConvictEndingReplayLease(); a.convictEndingLease.Register(newer);
        a.trace=""; a.restoring=delegate(ConvictEndingReplayLease x) {Check(x==stale && a.convictEndingReplay==newer,"stale abort restores old lease without dropping new one");};
        a.FinishConvictEndingReplay(stale,BossNativePresentationDriver.Exit.Aborted);
        Check(a.trace=="DRV" && a.convictEndingReplay==newer && a.clientEndingReplayAborted && a.convictDeathReplayTailState.convictEndingAborted==1,"stale abort preserves active lease");
        b.trace=""; b.restoring=delegate(ConvictEndingReplayLease x) {Check(x==second && b.convictEndingReplay==null,"matching abort releases before restore");};
        b.FinishConvictEndingReplay(second,BossNativePresentationDriver.Exit.Completed);
        Check(b.trace=="DRV" && b.convictEndingCompleted==0 && b.clientEndingReplayAborted && b.convictDeathReplayTailState.convictEndingAborted==1,"driver completion without native mark aborts");
        var c=new ConvictW1007Runtime(); var done=c.Start(); done.Finished=true; c.convictEndingMoveNextDepth=7; c.terminalReplaySettlement.AbortReplay();
        c.restoring=delegate(ConvictEndingReplayLease x) {Check(x==done && c.convictEndingReplay==done && c.convictEndingMoveNextDepth==0,"finished cleanup restores before release");
            c.convictEndingLease.Register(new ConvictEndingReplayLease());};
        c.trace=""; c.ClearConvictReplays();
        Check(c.trace=="R" && c.convictEndingReplay==null && c.clientEndingReplayAborted && c.convictDeathReplayTailState.convictEndingAborted==0,"finished reset unconditionally releases and keeps abort flag");
        for(int i=0;i<3;i++) {
            var d=new ConvictW1007Runtime(); var live=d.Start(); d.finishDuringStop=(i==1);
            if(i==2) live.Coroutine=null;
            live.Driver.Aborting=delegate {d.trace+="A"; Check(d.convictEndingReplay==live && d.convictEndingMoveNextDepth==0,"abort driver while current");};
            d.restoring=delegate(ConvictEndingReplayLease x) {Check(x==live && d.convictEndingReplay==null,"active reset releases matching lease before restore");};
            d.onTry=delegate {Check(d.clientEndingReplayAborted && d.convictEndingReplay==null,"abort flag before victory retry"); d.convictEndingLease.Register(new ConvictEndingReplayLease());};
            d.trace=""; d.convictEndingMoveNextDepth=9; d.ClearConvictReplays();
            Check(d.trace==(i==2?"ADRV":"ASDRV") && !d.clientEndingReplayAborted && d.convictEndingReplay==null &&
                d.convictDeathReplayTailState.convictEndingAborted==1 && d.convictEndingCompleted==0,"ongoing reset release/flag order, finish exactly once");
        }
        var q=new ConvictW1007Runtime(); q.Start(); q.Sequential();
        Check(q.convictEndingReplay==null && q.clientEndingReplayAborted && q.convictDeathReplayTailState.convictEndingAborted==1,"sequential presence check still drives cleanup");
        return "PASS T3-P2-W10-07: C#5 in-memory projected lease + callers; "+checks+" runtime checks; Unity/game not run";
    }
}
'@
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$projected = [ConvictW1007Audit]::Project($src,$fixture)
Add-Type -TypeDefinition $projected -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
[ConvictW1007Runtime]::Run()
