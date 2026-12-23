#requires -Version 7
# Offline: Roslyn validates ownership in all src files; compile only the projected C# 5 code in memory.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -CompilerOptions '/langversion:5','/nowarn:1701,1702' -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W1301Audit {
    const string Field="coopPastExitWaitRoutine", Core="CoopPastRewardExitWaitCore", Plugin="EtgMultiplayerPlugin";
    const string Boss="Gameplay/Combat/EtgMultiplayerBossFlagProgress.cs", Duel="Gameplay/ItemsAndOther/Coop/EtgMultiplayerCoopPastDuel.cs", Session="Session/EtgMultiplayerSession.cs";
    public static readonly List<string> Parts=new List<string>();
    public static int Fields,CoreWrites;
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t=>t.Text)); }
    static void Need(bool ok,string why) { if(!ok) throw new Exception(why); }
    static bool Owned(TypeDeclarationSyntax t,string path) {
        var parent=t==null?null:t.Parent as ClassDeclarationSyntax;
        return path==Boss && t!=null && t.Identifier.ValueText==Core && parent!=null && parent.Identifier.ValueText==Plugin;
    }
    public static void Scan(string path,string source) {
        var root=CSharpSyntaxTree.ParseText(source,new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
        foreach(var disabled in root.DescendantTrivia().Where(v=>v.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!disabled.ToString().Contains(Field),"unchecked inactive field reference: "+path);
        foreach(var id in root.DescendantNodes().OfType<IdentifierNameSyntax>().Where(i=>i.Identifier.ValueText==Field)) {
            Need(!id.Ancestors().OfType<ArgumentSyntax>().Any(a=>a.RefKindKeyword.RawKind!=0)
                && !id.Ancestors().Any(a=>a is RefExpressionSyntax || a is MakeRefExpressionSyntax || a.IsKind(SyntaxKind.AddressOfExpression)),"ref/out escape: "+path);
            // No external reads are needed here: rejecting every external reference includes compound writes, increments and qualified assignments.
            Need(Owned(id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault(),path),"external field access: "+path);
            var assign=id.Ancestors().OfType<AssignmentExpressionSyntax>().FirstOrDefault();
            if(assign!=null && assign.Left.Span.Contains(id.Span)) CoreWrites++;
        }
        foreach(var t in root.DescendantNodes().OfType<TypeDeclarationSyntax>()) {
            bool own=Owned(t,path), plugin=t.Identifier.ValueText==Plugin;
            if(t.Identifier.ValueText==Core) {
                Need(own && t.Modifiers.ToString()=="private sealed","invalid core placement");
                Need(t.Members.OfType<FieldDeclarationSyntax>().Count()==1 && t.Members.All(m=>
                    m is FieldDeclarationSyntax || (m is MethodDeclarationSyntax && new[]{"bool","void"}.Contains(((MethodDeclarationSyntax)m).ReturnType.ToString())
                    && ((MethodDeclarationSyntax)m).ParameterList.Parameters.All(p=>p.Modifiers.Count==0))),"mutable/reference escape from core API");
                Parts.Add(t.ToString());
            }
            foreach(var f in t.Members.OfType<FieldDeclarationSyntax>()) foreach(var v in f.Declaration.Variables) {
                if(v.Identifier.ValueText==Field) {
                    Need(own && f.Modifiers.ToString()=="private" && f.Declaration.Type.ToString()=="Coroutine" && v.Initializer==null,"field owner/default: "+path); Fields++;
                }
                if(plugin && path==Boss && v.Identifier.ValueText=="coopPastRewardExitWait") {
                    Need(Flat(f)=="privatereadonly"+Core+"coopPastRewardExitWait=new"+Core+"();","not private per instance"); Parts.Add(f.ToString());
                }
                if(plugin && path==Duel && v.Identifier.ValueText=="CoopPastDuelExitAckBudgetSeconds") Parts.Add(f.ToString());
            }
            if(!plugin)continue;
            foreach(var m in t.Members.OfType<MethodDeclarationSyntax>()) {
                var name=m.Identifier.ValueText;
                if((path==Session && name=="DeferExitForRewardAcks") || (path==Duel && name=="WaitCoopPastRewardsThenExitCR")) Parts.Add(m.ToString());
                if(path==Duel && name=="ClearCoopPastDuel") {
                    var ss=m.Body.Statements;
                    Need(Flat(ss[0])=="coopPastRewardExitWait.StopForDuelReset(this);" && Flat(ss[3])=="coopPastDuelActive=false;","reset order changed");
                    Need(!ss.Skip(1).Any(s=>Flat(s).Contains("coopPastRewardExitWait")),"unexpected additional reset action");
                    // Run the real prefix up to and including the active flag reset. The remaining duel state does not own the handle.
                    Parts.Add("private void ClearCoopPastDuel(){"+string.Join("\n",ss.Take(4).Select(s=>s.ToString()))+"}");
                }
            }
        }
    }
}
'@
$files = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
foreach ($f in $files) {
    [W1301Audit]::Scan([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/'),[IO.File]::ReadAllText($f.FullName))
}
if ([W1301Audit]::Fields -ne 1 -or [W1301Audit]::CoreWrites -ne 2 -or [W1301Audit]::Parts.Count -ne 6) { throw 'storage/writer/projection inventory mismatch' }
$neg=0
foreach ($case in @(@('p.coopPastExitWaitRoutine = null;','external field access'),@('F(ref p.coopPastExitWaitRoutine);','ref/out escape'),@('F(out p.coopPastExitWaitRoutine);','ref/out escape'))) {
    $blocked=$false
    try { [W1301Audit]::Scan('Outside.cs','class Outside { void Bad(){'+$case[0]+'} }') }
    catch { if (-not $_.Exception.ToString().Contains($case[1])) { throw }; $blocked=$true }
    if (-not $blocked) { throw "accepted negative control: $($case[0])" }; $neg++
}
$model=@'
using System;
using System.Collections;
using System.Reflection;
namespace W1301 {
public class EtgMultiplayerPlugin {
    __PRODUCTION__
    static int checks;
    static void Check(bool ok,string label) { if(!ok)throw new Exception(label); checks++; }
    class Coroutine { internal IEnumerator steps; }
    static class Time { internal static float unscaledTime; }
    class DuelData { internal object coopPastController; }
    readonly DuelData duelState=new DuelData();
    class GameManager { internal static bool HasInstance {get{return false;}} internal static GameManager Instance; internal object PrimaryPlayer; }
    class Notice { internal Action callback; internal void DoCustomNotification(string title,string text,object o,int i) { callback(); } }
    class GameUIRoot { internal static bool HasInstance {get{return true;}} internal static GameUIRoot Instance=new GameUIRoot(); internal Notice notificationController=new Notice(); }
    bool sessionStarted=true,pending,coopPastDuelActive=true,coopPastDuelInputLocked,coopPastDuelCameraManual,throwOnStop;
    uint sessionEpoch=8;
    int starts,stops,notices;
    string trace="";
    Coroutine last;
    object Handle() { return typeof(CoopPastRewardExitWaitCore).GetField("coopPastExitWaitRoutine",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(coopPastRewardExitWait); }
    bool HasPendingCoopPastRewardAcks(out int unconfirmed) { unconfirmed=pending?1:0; return pending; }
    Coroutine StartCoroutine(IEnumerator cr) {
        starts++;last=new Coroutine();last.steps=cr;Check(cr.MoveNext(),"pending iterator initially yields");return last;
    }
    void StopCoroutine(Coroutine c) {
        Check(c==last && Handle()==c && coopPastDuelActive,"stop observes original handle and live duel");stops++;trace+="S";
        if(throwOnStop)throw new InvalidOperationException();
    }
    void ReleaseCoopPastDuelCamera(){Check(Handle()==null && coopPastDuelActive,"clear precedes duel cleanup");trace+="D";}
    void AlignCoopLivesAfterDuelExit(){} void SetCoopPastDuelInputLock(object p,bool b){} void RestoreLocalDuelPlayerPresentation(object p){}
    static string MenuText(string a,string b){return a;}
    void RestartToFoyerInternal(bool skip){Check(skip && Handle()==null,"release before foyer");trace+="F";}
    void LeaveMultiplayerToMainMenuInternal(bool skip){Check(skip && Handle()==null,"release before menu");trace+="M";}
    void Begin(bool foyer){pending=true;Check(DeferExitForRewardAcks(foyer) && Handle()==last,"start pending");}
    public static int Run(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        Check(a.Handle()==null && b.Handle()==null && !a.DeferExitForRewardAcks(true) && a.starts==0,"defaults, no pending ACK");
        a.Begin(false);Coroutine first=a.last;
        Check(a.DeferExitForRewardAcks(true) && a.starts==1 && a.last==first,"duplicate exit keeps first route");
        a.pending=false;Check(!a.DeferExitForRewardAcks(true) && a.Handle()==first && a.starts==1,"pending check before handle check");
        b.Begin(true);Check(b.Handle()!=a.Handle(),"two isolated owners");
        Check(!a.last.steps.MoveNext() && a.Handle()==null && a.trace=="M" && b.Handle()==b.last,"ACK completion clears before menu");
        b.sessionEpoch++;Check(!b.last.steps.MoveNext() && b.Handle()==null && b.trace=="","epoch change while pending aborts");
        b.Begin(true);b.sessionStarted=false;Check(!b.last.steps.MoveNext() && b.Handle()==null && b.trace=="","session stopped while waiting");
        b.sessionStarted=true;b.Begin(false);b.pending=false;b.sessionEpoch++;
        Check(!b.last.steps.MoveNext() && b.Handle()==null && b.trace=="","session changed at exit point");
        Time.unscaledTime=10;a.Begin(true);
        GameUIRoot.Instance.notificationController.callback=delegate {Check(a.Handle()==null,"release before timeout notification");a.notices++;a.trace+="N";};
        Time.unscaledTime=12.99f;Check(a.last.steps.MoveNext() && a.Handle()==a.last && a.notices==0,"wait before deadline");
        Time.unscaledTime=13;Check(!a.last.steps.MoveNext() && a.Handle()==null && a.trace=="MNF" && a.notices==1,"timeout at boundary: notify then foyer");
        a.Begin(false);b.Begin(true);a.trace="";a.throwOnStop=true;
        bool threw=false;try{a.ClearCoopPastDuel();}catch(InvalidOperationException){threw=true;}
        Check(threw && a.Handle()==a.last && a.coopPastDuelActive && a.trace=="S","failed stop does not clear handle or duel");
        a.throwOnStop=false;a.trace="";a.ClearCoopPastDuel();
        Check(a.trace=="SD" && a.Handle()==null && !a.coopPastDuelActive && b.Handle()==b.last,"stop -> clear handle -> reset duel; other instance retained");
        int stopped=a.stops;a.ClearCoopPastDuel();Check(a.stops==stopped,"empty reset does not stop");
        return checks;
    }
}}
'@
$projected=$model.Replace('__PRODUCTION__',[string]::Join([Environment]::NewLine,[W1301Audit]::Parts))
Add-Type -TypeDefinition $projected -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
$n=[W1301.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W13-01: src=$($files.Count); private fields=1; core writes=2; external writes/ref/out/mutable escapes=0/0/0/0; negatives=$neg; C#5 runtime assertions=$n"
