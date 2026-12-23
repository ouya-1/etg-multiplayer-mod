#requires -Version 7.0
# Offline #2775: real lease/core, admission, iterator, finish/reset, settlement and lifecycle
# are compiled in memory. Unity, visuals and the host transport are not run.
$ErrorActionPreference = 'Stop'
$references = @((Get-ChildItem (Join-Path $PSHOME 'ref') -File -Filter '*.dll').FullName)
$references += [Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location
$references += [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location
Add-Type -ReferencedAssemblies $references -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W1303GuideAudit
{
    const string Field="guideEndingReplay", Owner="guideEndingLease", Core="GuideEndingReplayLeaseCore", Lease="GuideEndingReplayLease";
    const string Replay="/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerGuideDeathReplay.cs";
    const string Terminal="/Gameplay/ItemsAndOther/Coop/EtgMultiplayerTerminalCoordination.cs";
    const string Restart="/Gameplay/ItemsAndOther/Coop/EtgMultiplayerResultRestart.cs";
    const string Sequence="/Gameplay/ItemsAndOther/Coop/EtgMultiplayerSequentialPasts.cs";
    const string Life="/Session/EtgMultiplayerLifecycle.cs";
    static readonly CSharpParseOptions C5=new CSharpParseOptions(LanguageVersion.CSharp5);
    public static int Files, CoreWrites, Negatives;
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t=>t.Text)); }
    static void Need(bool ok,string message) { if(!ok)throw new Exception(message); }
    static T One<T>(SyntaxNode root,string name) where T:MemberDeclarationSyntax {
        return root.DescendantNodes().OfType<T>().Single(n=>
            n is ClassDeclarationSyntax ? ((ClassDeclarationSyntax)(SyntaxNode)n).Identifier.ValueText==name :
            n is MethodDeclarationSyntax ? ((MethodDeclarationSyntax)(SyntaxNode)n).Identifier.ValueText==name :
            n is PropertyDeclarationSyntax ? ((PropertyDeclarationSyntax)(SyntaxNode)n).Identifier.ValueText==name :
            ((FieldDeclarationSyntax)(SyntaxNode)n).Declaration.Variables.Any(v=>v.Identifier.ValueText==name));
    }
    // Count the assigned location, not its receiver: lease.NativeVictoryReached = true
    // mutates the current object and does not replace its owning slot.
    static SyntaxNode Location(IdentifierNameSyntax id) {
        SyntaxNode n=id;
        var member=n.Parent as MemberAccessExpressionSyntax;
        if(member!=null && member.Name==n)n=member;
        while(true){
            if(n.Parent is ParenthesizedExpressionSyntax){n=n.Parent;continue;}
            var arg=n.Parent as ArgumentSyntax;
            if(arg!=null && arg.Parent is TupleExpressionSyntax){n=arg.Parent;continue;}
            return n;
        }
    }
    static void Audit(SyntaxNode root,bool replay,string path) {
        foreach(var trivia in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!SyntaxFactory.ParseTokens(trivia.ToString()).Any(t=>t.ValueText==Field),"unclassified inactive slot: "+path);
        foreach(var n in root.DescendantNodes()){
            var type=n as TypeDeclarationSyntax;
            if(type!=null && type.Identifier.ValueText==Core)
                Need(replay && type.Parent is ClassDeclarationSyntax && ((ClassDeclarationSyntax)type.Parent).Identifier.ValueText=="EtgMultiplayerPlugin","other core: "+path);
            var f=n as FieldDeclarationSyntax;
            if(f!=null && f.Declaration.Variables.Any(v=>v.Identifier.ValueText==Field))
                Need(replay && ((TypeDeclarationSyntax)f.Parent).Identifier.ValueText==Core,"external storage: "+path);
            var p=n as PropertyDeclarationSyntax;
            if(p!=null && p.Identifier.ValueText==Field)
                Need(replay && ((TypeDeclarationSyntax)p.Parent).Identifier.ValueText=="EtgMultiplayerPlugin" &&
                    Flat(p)=="private"+Lease+Field+"{get{return"+Owner+".Current;}}","slot facade: "+path);
            var id=n as IdentifierNameSyntax;
            if(id==null || id.Identifier.ValueText!=Field)continue;
            var lhs=Location(id); var parent=lhs.Parent; var a=parent as ArgumentSyntax;
            Need(!(a!=null && a.RefKindKeyword.RawKind!=0 || parent is RefExpressionSyntax || parent is MakeRefExpressionSyntax
                || parent.IsKind(SyntaxKind.AddressOfExpression)),"slot reference escape: "+path);
            var assign=parent as AssignmentExpressionSyntax;
            if(assign==null || assign.Left!=lhs){
                if(!parent.IsKind(SyntaxKind.PreIncrementExpression) && !parent.IsKind(SyntaxKind.PostIncrementExpression) &&
                    !parent.IsKind(SyntaxKind.PreDecrementExpression) && !parent.IsKind(SyntaxKind.PostDecrementExpression))continue;
            }
            Need(replay && id.Ancestors().OfType<TypeDeclarationSyntax>().First().Identifier.ValueText==Core,"external direct write: "+path);
            ++CoreWrites;
        }
    }
    static void Reject(string statement,string expected) {
        var root=CSharpSyntaxTree.ParseText("class Elsewhere { void Change(){"+statement+"} }",C5).GetRoot();
        try{Audit(root,false,"negative");}
        catch(Exception e){if(!e.Message.StartsWith(expected,StringComparison.Ordinal))throw;++Negatives;return;}
        throw new Exception("negative not rejected: "+statement);
    }
    public static string Project(string src,string fixture) {
        var roots=new Dictionary<string,SyntaxNode>(); int calls=0;
        foreach(string path in Directory.EnumerateFiles(src,"*.cs",SearchOption.AllDirectories)){
            string rel=path.Substring(src.Length).Replace('\\','/'); ++Files;
            var tree=CSharpSyntaxTree.ParseText(File.ReadAllText(path),C5,path); var root=tree.GetRoot();
            if(rel==Replay || rel==Terminal || rel==Sequence || rel==Restart || rel==Life){
                Need(!tree.GetDiagnostics().Any(d=>d.Severity==DiagnosticSeverity.Error),"parse error: "+rel); roots.Add(rel,root);
            }
            Audit(root,rel==Replay,rel);
            foreach(var m in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>().Where(x=>x.Name.Identifier.ValueText=="StartPrepared" &&
                x.Expression.GetLastToken().ValueText==Owner)){
                Need(rel==Replay && m.Ancestors().OfType<MethodDeclarationSyntax>().First().Identifier.ValueText=="StartGuideEndingReplay","unguarded admission: "+rel);++calls;
            }
        }
        Need(calls==1 && roots.Count==5,"entry inventory");
        Reject("p.guideEndingReplay=null;","external direct write");
        Reject("(p.guideEndingReplay) += x;","external direct write");
        Reject("++this.guideEndingReplay;","external direct write");
        Reject("F(ref p.guideEndingReplay);","slot reference escape");
        Reject("F(out (this.guideEndingReplay));","slot reference escape");
        Reject("var t=__makeref(p.guideEndingReplay);","slot reference escape");
        Audit(CSharpSyntaxTree.ParseText("class Elsewhere { void Mark(){ p.guideEndingReplay.NativeVictoryReached=true; } }",C5).GetRoot(),false,"interior mark");

        var replay=roots[Replay]; var terminal=roots[Restart];
        var core=One<ClassDeclarationSyntax>(replay,Core);
        Need(core.Modifiers.ToString()=="private sealed","core scope");
        Need(Flat(core.Members.OfType<FieldDeclarationSyntax>().Single())=="private"+Lease+Field+";","private default instance slot");
        Need(Flat(core.Members.OfType<PropertyDeclarationSyntax>().Single())=="internal"+Lease+"Current{get{return"+Field+";}}","getter-only current");
        Need(core.Members.All(m=>m is FieldDeclarationSyntax || m is PropertyDeclarationSyntax || m is MethodDeclarationSyntax &&
            ((MethodDeclarationSyntax)m).ReturnType.ToString()=="void" && !m.Modifiers.Any(SyntaxKind.StaticKeyword) &&
            ((MethodDeclarationSyntax)m).ParameterList.Parameters.All(p=>p.Modifiers.Count==0)),"mutable, static or by-reference core API");
        var owner=One<FieldDeclarationSyntax>(replay,Owner);
        Need(Flat(owner)=="privatereadonly"+Core+Owner+"=new"+Core+"();","per-instance owner");
        var facade=One<PropertyDeclarationSyntax>(replay,Field);
        var start=One<MethodDeclarationSyntax>(replay,"StartGuideEndingReplay");
        var admission=start.Body.Statements[0] as IfStatementSyntax;
        Need(admission!=null && admission.Statement is ReturnStatementSyntax &&
            Flat(admission.Condition)=="!IsClient||clientEndingReplayAborted||victorySettlementRequested||controller==null||guideEndingReplay!=null","admission before native setup");
        var settle=One<MethodDeclarationSyntax>(terminal,"TryCompleteClientVictory");
        var release=One<MethodDeclarationSyntax>(terminal,"ReleaseSettledEndingReplays");
        var completion=release.DescendantNodes().OfType<IfStatementSyntax>().Single(i=>Flat(i.Condition)==Field+"!=null");
        Need(Flat(completion.Statement)=="{guideEndingCompleted++;guideEndingLease.ReleaseCurrent();}","count before release");
        var seq=One<MethodDeclarationSyntax>(roots[Sequence],"ApplyClientSequentialPastTransition").Body.Statements.OfType<IfStatementSyntax>().Single(i=>Flat(i.Condition)==Field+"!=null");
        Need(Flat(seq.Statement)=="{ClearGuideReplays();terminalReplaySettlement.AbortReplay();}","sequential can observe and request cleanup only");
        var life=One<MethodDeclarationSyntax>(roots[Life],"CoopVictoryPagePrefix");
        var mark=life.DescendantNodes().OfType<IfStatementSyntax>().Single(i=>Flat(i.Condition)=="plugin.guideEndingMoveNextDepth!=0&&plugin."+Field+"!=null");
        Need(Flat(mark.Statement)=="plugin."+Field+".NativeVictoryReached=true;","lifecycle marks without swapping");
        var parts=new List<SyntaxNode>{core,owner,facade,One<ClassDeclarationSyntax>(replay,Lease),One<ClassDeclarationSyntax>(replay,"GuideDeathReplayTailState"),
            One<FieldDeclarationSyntax>(replay,"guideDeathReplayTailState"),One<FieldDeclarationSyntax>(replay,"guideEndingMoveNextDepth"),
            One<FieldDeclarationSyntax>(replay,"guideEndingCompleted"),One<FieldDeclarationSyntax>(replay,"GuideEndingRoutine"),start,
            One<ClassDeclarationSyntax>(roots[Terminal],"TerminalVictoryCoordinator"),One<FieldDeclarationSyntax>(terminal,"terminalReplaySettlement"),
            One<PropertyDeclarationSyntax>(terminal,"clientEndingReplayAborted"),One<PropertyDeclarationSyntax>(terminal,"ClientEndingReplayRequired"),
            One<PropertyDeclarationSyntax>(terminal,"ClientEndingReplayReady"),settle,life,release};
        foreach(string name in new[]{"TerminalVictoryRequested","HasTerminalEndingReplay"})parts.Add(One<PropertyDeclarationSyntax>(terminal,name));
        foreach(string name in new[]{"ClearTimedOutTerminalReplay","TryOpenTerminalVictoryPage","ApplyPendingTerminalSettlement"})parts.Add(One<MethodDeclarationSyntax>(terminal,name));
        foreach(string name in new[]{"RunGuideEndingReplay","AdvanceGuideEnding","FinishGuideEndingReplay","ClearGuideReplays"})
            parts.Add(One<MethodDeclarationSyntax>(replay,name));
        return fixture.Replace("/*REAL*/",string.Join("\n",parts.Select(n=>n.ToString()))).Replace("/*SEQ*/",seq.ToString());
    }
}
'@

$fixture = @'
using System;
using System.Collections;
using System.Reflection;
namespace W1303Guide {
public class EtgMultiplayerPlugin {
    /*REAL*/
    void SequentialGuideBranch() { /*SEQ*/ }
    static EtgMultiplayerPlugin Instance;
    bool IsClient=true,sessionStarted=true,clientVictoryPageOpening,victorySettlementRequested,settlementFinalized;
    bool hostVictoryReceived { set { if(value) terminalReplaySettlement.ReceiveHostVictoryOutcome(); else terminalReplaySettlement.Reset(); } }
    class PastSceneWire {internal const byte Outcome=1;internal class Frame{public byte Kind;public int Id;public float[] Values;}}
    byte[][] PublishTerminalVictoryFrame(PastSceneWire.Frame unused){ throw new InvalidOperationException("unexpected host publish"); }
    sealed class Floor { internal string scene; } Floor currentFloorDescriptor;
    sealed class Display { internal bool HasPacket; } readonly Display settlementDisplay=new Display();
    GuideEndingReplayLease convictEndingReplay; int convictEndingMoveNextDepth,convictEndingCompleted;
    sealed class OtherLease { internal void ReleaseCurrent(){} } readonly OtherLease convictEndingLease=new OtherLease();

    struct Vector3 {}
    sealed class PlayerController { internal void ClearInputOverride(string ignored){} }
    sealed class CameraController { internal bool ManualControl; internal Vector3 OverridePosition; internal void SetManualControl(bool a,bool b){} internal void StartTrackingPlayer(){} }
    sealed class GameManager { internal static GameManager Instance; internal static bool HasInstance{get{return Instance!=null;}}
        internal bool PreventPausing; internal CameraController MainCameraController; internal PlayerController[] AllPlayers; }
    static class Time { internal static float timeScale,unscaledTime; }
    sealed class GuidePastController {
        internal object gameObject=new object(); internal int Calls; internal bool Fail,NoIterator;
        IEnumerator HandleBossKilled(){++Calls;if(Fail)throw new InvalidOperationException();return NoIterator?null:new object[0].GetEnumerator();}
    }
    sealed class Coroutine { internal IEnumerator Iterator; }
    sealed class BossNativePresentationDriver {
        internal enum Exit{Running,Completed,Aborted}
        internal Exit Result; internal int Steps; internal Exception Error; internal object Current; internal Func<bool> OnTick; internal Action OnAbort;
        internal BossNativePresentationDriver(IEnumerator routine,Func<bool> live,Func<float> time,Func<float> scale,Func<object,bool> resumed,float stall,float limit,Func<object,bool> child){}
        internal bool Tick(){++Steps;return OnTick==null || OnTick();}
        internal void Abort(){if(OnAbort!=null)OnAbort();Result=Exit.Aborted;}
    }
    bool pageAccepted,disposeOnStop; int pages; string trace=""; Func<bool> synchronousTick;
    Action opening; Action<GuideEndingReplayLease> restoring;
    static int checks;
    static void Check(bool ok,string detail){if(!ok)throw new Exception(detail);++checks;}
    void LogBoth(string ignored){} void ClearBossDeathView(){} void ClearPastScene(){} void ApplyReceivedSettlement(){}
    bool TryAdvanceToNextQueuedPast(){return false;} void PublishHostVictoryOutcome(){} void RequestVictorySettlement(int phase,bool nativeVictoryPage){}
    void OpenClientPastVictoryPage(){++pages;if(opening!=null)opening();if(pageAccepted)victorySettlementRequested=true;}
    void ObserveGuideEnding(GuideEndingReplayLease lease){} object GuideUnscaledWait(object pending){return pending;}
    void RestoreGuideEnding(GuideEndingReplayLease lease){trace+="R";if(restoring!=null)restoring(lease);}
    Coroutine StartCoroutine(IEnumerator iterator){
        trace+="S"; Check(guideEndingReplay!=null && guideEndingReplay.Driver!=null && guideDeathReplayTailState.guideEndingReplays>0,"register and count before Unity starts iterator");
        if(synchronousTick!=null){guideEndingReplay.Driver.OnTick=synchronousTick;Check(iterator.MoveNext(),"real iterator did not reach its first yield");}
        return new Coroutine{Iterator=iterator};
    }
    void StopCoroutine(Coroutine c){trace+="T";if(disposeOnStop)((IDisposable)c.Iterator).Dispose();}
    GuideEndingReplayLease Start(){StartGuideEndingReplay(new GuidePastController());return guideEndingReplay;}

    public static int Run(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        Check(a.guideEndingReplay==null && b.guideEndingReplay==null && a.guideEndingLease!=b.guideEndingLease,"null defaults, independently owned");
        a.guideEndingMoveNextDepth=3;a.ClearGuideReplays();a.SequentialGuideBranch();
        Check(a.guideEndingMoveNextDepth==0 && !a.clientEndingReplayAborted && a.trace=="","empty reset/transition");

        var ctrl=new GuidePastController();
        a.IsClient=false;a.StartGuideEndingReplay(ctrl);a.IsClient=true;
        a.terminalReplaySettlement.AbortReplay();a.StartGuideEndingReplay(ctrl);a.terminalReplaySettlement.ClearReplayAbort();
        a.victorySettlementRequested=true;a.StartGuideEndingReplay(ctrl);a.victorySettlementRequested=false;
        a.StartGuideEndingReplay(null);
        Check(ctrl.Calls==0 && a.guideEndingReplay==null && a.trace=="","host/abort/settled/null rejected before native work");
        var fault=new GuidePastController{Fail=true};var missing=new GuidePastController{NoIterator=true};
        a.StartGuideEndingReplay(fault);a.StartGuideEndingReplay(missing);
        Check(fault.Calls==1 && missing.Calls==1 && a.guideEndingReplay==null && a.guideDeathReplayTailState.guideEndingReplays==0 && a.trace=="","failed native preparation installs nothing");
        a.synchronousTick=delegate{Check(a.guideEndingMoveNextDepth==1 && a.guideEndingReplay!=null && a.guideDeathReplayTailState.guideEndingReplays==1,"synchronous MoveNext sees installed lease and updated count");return true;};
        var first=a.Start();var second=b.Start();a.StartGuideEndingReplay(ctrl);
        Check(first!=null && first!=second && first.Coroutine!=null && a.guideEndingReplay==first && b.guideEndingReplay==second &&
            ctrl.Calls==0 && a.guideDeathReplayTailState.guideEndingReplays==1 && a.trace=="S","one live client lease; duplicate does no preparation");
        Instance=a;
        Check(!CoopVictoryPagePrefix(true,true) && !first.NativeVictoryReached,"no native mark outside MoveNext");
        first.Driver.OnTick=delegate{
            a.clientVictoryPageOpening=true;
            Check(CoopVictoryPagePrefix(true,true) && !first.NativeVictoryReached,"opening page is not a mark");a.clientVictoryPageOpening=false;
            Check(CoopVictoryPagePrefix(false,true) && !first.NativeVictoryReached,"not a death-victory page");
            Check(!CoopVictoryPagePrefix(true,true) && a.guideEndingReplay==first && first.NativeVictoryReached && !second.NativeVictoryReached,"real Lifecycle marks only current lease");return true;
        };
        a.AdvanceGuideEnding(first);Check(a.guideEndingMoveNextDepth==0,"MoveNext depth restored");
        a.hostVictoryReceived=true;a.TryCompleteClientVictory();Check(a.pages==0 && a.guideEndingReplay==first,"still-running native replay gates settlement");
        a.hostVictoryReceived=false;first.Driver.Result=BossNativePresentationDriver.Exit.Completed;a.FinishGuideEndingReplay(first,first.Driver.Result);
        Check(first.Finished && a.guideEndingReplay==first && a.guideEndingCompleted==0 && a.pages==0,"native success alone does not consume lease");
        a.hostVictoryReceived=true;a.opening=delegate{Check(a.guideEndingReplay==first && a.guideEndingCompleted==0,"page before count and release");};
        a.TryCompleteClientVictory();Check(a.pages==1 && a.guideEndingReplay==first && a.guideEndingCompleted==0,"unaccepted victory retains lease");
        a.pageAccepted=true;a.TryCompleteClientVictory();a.TryCompleteClientVictory();a.FinishGuideEndingReplay(first,BossNativePresentationDriver.Exit.Aborted);
        Check(a.pages==2 && a.guideEndingReplay==null && a.guideEndingCompleted==1 && a.guideDeathReplayTailState.guideEndingAborted==0 && b.guideEndingReplay==second,"accepted settlement consumes exactly once and not the other instance");

        b.restoring=delegate(GuideEndingReplayLease old){Check(old==second && b.guideEndingReplay==null && !b.clientEndingReplayAborted &&
            b.guideDeathReplayTailState.guideEndingAborted==1,"matching failure releases before restore, abort flag set later");};
        second.Driver.Result=BossNativePresentationDriver.Exit.Completed;b.FinishGuideEndingReplay(second,second.Driver.Result);
        Check(b.clientEndingReplayAborted && b.guideEndingCompleted==0 && b.trace=="SR","native driver alone is not victory");
        var stale=new EtgMultiplayerPlugin();var oldLease=stale.Start();stale.guideEndingLease.ReleaseCurrent();var newer=stale.Start();
        stale.restoring=delegate(GuideEndingReplayLease old){Check(old==oldLease && stale.guideEndingReplay==newer,"stale callback cannot remove replacement");};
        stale.FinishGuideEndingReplay(oldLease,BossNativePresentationDriver.Exit.Aborted);
        Check(stale.guideEndingReplay==newer && !newer.Finished && stale.guideDeathReplayTailState.guideEndingAborted==1,"only matching lease discarded");

        var done=new EtgMultiplayerPlugin();var finished=done.Start();finished.Finished=true;done.guideEndingMoveNextDepth=5;done.terminalReplaySettlement.AbortReplay();
        done.restoring=delegate(GuideEndingReplayLease old){Check(old==finished && done.guideEndingReplay==finished && done.guideEndingMoveNextDepth==0,"finished reset restores before clearing");};
        done.ClearGuideReplays();Check(done.trace=="SR" && done.guideEndingReplay==null && done.clientEndingReplayAborted,"finished reset retains previous abort flag");
        for(int i=0;i<3;i++){
            var d=new EtgMultiplayerPlugin();d.disposeOnStop=i==1;if(d.disposeOnStop)d.synchronousTick=delegate{return true;};
            var live=d.Start();if(i==2)live.Coroutine=null;d.trace="";d.guideEndingMoveNextDepth=9;
            live.Driver.OnAbort=delegate{d.trace+="A";Check(d.guideEndingReplay==live && d.guideEndingMoveNextDepth==0,"reset depth before driver abort");};
            d.restoring=delegate(GuideEndingReplayLease old){Check(old==live && d.guideEndingReplay==null && !d.clientEndingReplayAborted,"release before active reset restore");};
            d.ClearGuideReplays();
            Check(d.trace==(i==2?"AR":"ATR") && live.Finished && d.guideEndingReplay==null && !d.clientEndingReplayAborted &&
                d.guideDeathReplayTailState.guideEndingAborted==1 && d.guideEndingCompleted==0,"active reset order, including synchronous iterator finally/no coroutine");
        }
        var seq=new EtgMultiplayerPlugin();seq.Start();seq.SequentialGuideBranch();
        Check(seq.guideEndingReplay==null && seq.clientEndingReplayAborted && seq.guideDeathReplayTailState.guideEndingAborted==1,"real SequentialPasts guide branch requests cleanup then marks abort");
        return checks;
    }
}}
'@
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$model = [W1303GuideAudit]::Project($src, $fixture)
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
$count = [W1303Guide.EtgMultiplayerPlugin]::Run()
Write-Output ('PASS T3-P2-W13-03 #2775 src={0} coreWrites={1} externalWrites=0 refOut=0 mutableCollections=0 negatives={2}/6 runtime={3} C#5/in-memory' -f [W1303GuideAudit]::Files,[W1303GuideAudit]::CoreWrites,[W1303GuideAudit]::Negatives,$count)
