#requires -Version 7
# Offline Roslyn ownership scan and C# 5 projection; no game assemblies, sockets or disk builds.
$ErrorActionPreference = 'Stop'
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -CompilerOptions '/langversion:5','/nowarn:1701,1702' -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class FoyerCadenceAudit2764 {
    const string Target="foyerGateDiagnosticAt", Core="FoyerGateDiagnosticCadenceCore";
    const string Folder="Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyer";
    static readonly CSharpParseOptions Options=new CSharpParseOptions(LanguageVersion.CSharp5);
    public static string CoreCode, InstanceField, RestartState, RestartFlags, RestartBridge, Tick, ResetWindow;
    public static int Fields, Writes;
    static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
    static string Flat(SyntaxNode n){return string.Concat(n.DescendantTokens().Select(t=>t.Text));}

    public static void Scan(string path,string source){
        var root=CSharpSyntaxTree.ParseText(source, Options).GetRoot();
        bool gate=path==Folder+"Gate.cs", lobby=path==Folder+"Lobby.cs";
        foreach(var trivia in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!trivia.ToString().Contains(Target),path+": unchecked disabled reference");
        foreach(var token in root.DescendantTokens().Where(t=>t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText==Target)){
            var n=token.Parent;
            var type=n.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            Need(gate && type!=null && type.Identifier.ValueText==Core && type.Parent is NamespaceDeclarationSyntax
                && ((NamespaceDeclarationSyntax)type.Parent).Name.ToString()=="EtgMultiplayer",path+": external field access");
            Need(!n.AncestorsAndSelf().Any(a=>a is RefExpressionSyntax || a is MakeRefExpressionSyntax
                || a.IsKind(SyntaxKind.AddressOfExpression) || a is ArgumentSyntax && ((ArgumentSyntax)a).RefKindKeyword.RawKind!=0),path+": ref/out escape");
            var v=n as VariableDeclaratorSyntax;
            if(v!=null){
                var f=(FieldDeclarationSyntax)v.Parent.Parent;
                Need(Flat(f)=="privatefloat"+Target+";","field must be private, per-instance, default zero");Fields++;
            }else{
                var a=n.Parent as AssignmentExpressionSyntax;
                if(a!=null && a.Left==n)Writes++;
            }
        }
        if(path=="Gameplay/ItemsAndOther/Coop/EtgMultiplayerRestart.cs"){
            var owner=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="FoyerRestartCoordinator");
            RestartState=owner.Members.OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="State").ToString();
        }
        if(path=="Gameplay/ItemsAndOther/Coop/EtgMultiplayerCoordinatedRestartFlagsCore.cs")
            RestartFlags=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="CoordinatedRestartFlagsCore").ToString();
        if(!gate && !lobby)return;
        if(gate){
            var core=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText==Core);
            // Four members now: the original field/two operations and exactly one readonly restart-state slot.
            Need(core.Members.Count==4 && core.Members.OfType<FieldDeclarationSyntax>().Count(f=>
                Flat(f)=="internalreadonlyFoyerRestartCoordinator.StateRestart=newFoyerRestartCoordinator.State();")==1
                && core.Members.OfType<MethodDeclarationSyntax>().Count()==2 && core.Members.OfType<MethodDeclarationSyntax>().All(m=>
                !m.Modifiers.Any(SyntaxKind.StaticKeyword) && m.ParameterList.Parameters.All(p=>p.Modifiers.Count==0)
                && (m.ReturnType.ToString()=="bool" || m.ReturnType.ToString()=="void")), "unexpected mutable core API");
            CoreCode=core.ToString();
        }
        var plugin=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="EtgMultiplayerPlugin");
        if(gate){
            var f=plugin.Members.OfType<FieldDeclarationSyntax>().Single(x=>x.Declaration.Type.ToString()==Core);
            Need(Flat(f)=="privatereadonly"+Core+"foyerGateDiagnostics=new"+Core+"();","instance ownership");
            InstanceField=f.ToString();
            var bridge=plugin.Members.OfType<PropertyDeclarationSyntax>().Single(p=>p.Identifier.ValueText=="foyerRestartState");
            Need(Flat(bridge)=="privateFoyerRestartCoordinator.StatefoyerRestartState{get{returnfoyerGateDiagnostics.Restart;}}","restart state must forward to the same owner");
            RestartBridge=bridge.ToString();
            Tick=plugin.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="TickFoyerGate").ToString();
        }else{
            var s=plugin.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="ResetFoyerLobby").Body.Statements;
            var start=s.Single(x=>Flat(x)=="lobbyBroadcastAt=0f;");
            var end=s.Single(x=>Flat(x)=="lobbyNames.Clear();");
            int a=s.IndexOf(start), b=s.IndexOf(end);
            Need(a<b,"broadcast must precede names");
            ResetWindow=string.Join("\n",s.Skip(a).Take(b-a+1).Select(x=>x.ToString()));
        }
    }
}
'@
$files = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
foreach ($f in $files) {
    [FoyerCadenceAudit2764]::Scan([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/'),[IO.File]::ReadAllText($f.FullName))
}
if ([FoyerCadenceAudit2764]::Fields -ne 1 -or [FoyerCadenceAudit2764]::Writes -ne 2) { throw 'unexpected storage/writer count' }
$negative = 0
foreach ($stmt in @('p.foyerGateDiagnosticAt=1f;', '++p.@foyerGateDiagnosticAt;', 'F(ref p.foyerGateDiagnosticAt);','F(out p.foyerGateDiagnosticAt);')) {
    $caught = $false
    try { [FoyerCadenceAudit2764]::Scan('External.cs',"class Other { void M() { $stmt } }") }
    catch { if (!$_.Exception.ToString().Contains('external field access')) { throw }; $caught=$true }
    if (!$caught) { throw "accepted external reference: $stmt" }
    $negative++
}

$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
namespace UnityEngine {
    class Object { public static T[] FindObjectsOfType<T>() { throw new Exception("unexpected door scan"); } }
}
namespace EtgMultiplayer {
__FLAGS__
internal static class FoyerRestartCoordinator {
#pragma warning disable 0649 // Other restart operations, the writers of these unrelated fields, are not projected.
__STATE__
#pragma warning restore 0649
}
__CORE__
public class EtgMultiplayerPlugin {
    __FIELD__
    __RESTART_BRIDGE__
    __TICK__
    void ResetWindow(){ __RESET__ }

    class GameManager { internal static GameManager Instance=new GameManager(); internal bool IsFoyer=true,IsLoadingLevel=false,IsPaused=false; internal object PrimaryPlayer=new object(); }
    class FoyerGungeonDoor {}
    static class Time { internal static float unscaledTime; }
    bool hosting=true,IsClient=false,sessionStarted=false,personalPauseActive=false;
    FoyerGungeonDoor foyerPartyDoor=new FoyerGungeonDoor(); float foyerGateScanTimer=0;
    int lobbyStage=0,lobbyFoyerMask=3,lobbyMembers=3,lobbyEpoch=7,lobbyReady=3,requiredCount=2;
    bool rush,rushReady,gate=true,admit=true,known=true,clear=true,reenter;
    int logs,starts,evaluations; string last;
    static int checks;
    bool IsMainFoyerDoor(FoyerGungeonDoor d){return d!=null;}
    bool UseFoyerRushAssembly(){return rush;}
    int CountLobbyMembers(int mask){return 2;}
    int FoyerRushAssemblyMask(){return rushReady?3:0;}
    bool EvaluateFoyerGate(FoyerGungeonDoor d,out int p,out int r){evaluations++;p=2;r=requiredCount;return gate;}
    bool LobbyAdmissionsClear(){return admit;}
    bool LobbyCharactersKnown(){return known;}
    bool LobbyExclusiveWorkClear(){return clear;}
    void RequestLobbyStart(){starts++;}
    void LogBoth(string s){logs++;last=s;if(reenter){reenter=false;TickFoyerGate(0f);}}
    void At(float now){Time.unscaledTime=now;TickFoyerGate(0f);}
    static void Check(bool b,string why){if(!b)throw new Exception(why);checks++;}
    float Deadline(){
        return (float)typeof(FoyerGateDiagnosticCadenceCore).GetField("foyerGateDiagnosticAt",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(foyerGateDiagnostics);
    }

    readonly List<string> resetOrder=new List<string>();
    void ClockReset(string clock,float value){Check(value==0f && Deadline()==9.5f,"late/wrong "+clock+" reset");resetOrder.Add(clock);}
    float lobbyBroadcastAt {set{ClockReset("broadcast",value);}}
    float lobbyStartDiagnosticAt {set{ClockReset("start",value);}}
    float lobbyReadyEpochDiagnosticAt {set{ClockReset("ready",value);}}
    float foyerReadyEpochDiagnosticAt {set{ClockReset("foyer",value);}}
    float lobbyStateEpochDiagnosticAt {set{ClockReset("state",value);}}
    class Names {internal Action OnClear; internal void Clear(){OnClear();}}
    readonly Names lobbyNames=new Names();

    public static int Run(){
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
        Check(a.foyerRestartState!=null && Object.ReferenceEquals(a.foyerRestartState,a.foyerGateDiagnostics.Restart)
            && !Object.ReferenceEquals(a.foyerRestartState,b.foyerRestartState),"restart bridge uses per-instance state");
        a.gate=b.gate=false;
        Check(a.Deadline()==0f && b.Deadline()==0f,"defaults");
        a.At(-1f);a.At(float.NaN);Check(a.logs==0 && a.Deadline()==0f,"non-due must not reserve");
        a.reenter=true;a.At(0f);
        Check(a.logs==1 && a.Deadline()==1f && b.Deadline()==0f,"reserve before log, isolated");
        Check(a.last=="Foyer gate refused: present=2 required=2 admissions=True chars=True foyer=3 members=3 epoch=7 stage=0 ready=3 work=True","diagnostic");
        a.At(0.99999994f);Check(a.logs==1 && a.Deadline()==1f,"just before deadline");
        a.At(1f);Check(a.logs==2 && a.Deadline()==2f,"equality admits");
        a.At(8.5f);Check(a.logs==3 && a.Deadline()==9.5f,"late refusal uses now");
        b.At(3f);Check(b.logs==1 && b.Deadline()==4f && a.Deadline()==9.5f,"independent clocks");

        a.lobbyNames.OnClear=delegate{
            Check(string.Join(",",a.resetOrder)=="broadcast,state,foyer,ready,start" && a.Deadline()==0f,"exact peer clock order, gate then names");
            a.resetOrder.Add("names");
        };
        a.ResetWindow();Check(a.resetOrder.Count==6 && b.Deadline()==4f,"local reset");a.At(0f);
        Check(a.logs==4 && a.Deadline()==1f,"first refusal after reset");

        for(int reason=0;reason<6;reason++){
            var p=new EtgMultiplayerPlugin();p.At(11f);
            Check(p.starts==1 && p.logs==0 && p.Deadline()==0f,"ordinary admission untouched");
            switch(reason){case 0:p.gate=false;break;case 1:p.requiredCount=1;break;case 2:p.admit=false;break;
                case 3:p.known=false;break;case 4:p.lobbyFoyerMask=1;break;case 5:p.clear=false;break;}
            p.At(11f);Check(p.starts==1 && p.logs==1 && p.Deadline()==12f,"ordinary refusal "+reason);
        }
        var r=new EtgMultiplayerPlugin();r.gate=false;r.rush=true;r.At(6f);
        Check(r.starts==0 && r.logs==0 && r.evaluations==0 && r.Deadline()==0f,"rush wait bypass");
        r.rushReady=true;r.At(6f);
        Check(r.starts==1 && r.logs==0 && r.evaluations==0 && r.Deadline()==0f,"rush start bypass");
        r.rush=false;r.personalPauseActive=true;r.At(6f);
        Check(r.logs==0 && r.evaluations==0 && r.Deadline()==0f,"paused bypass");
        return checks;
    }
}
}
'@
$fixture=$fixture.Replace('__FLAGS__',[FoyerCadenceAudit2764]::RestartFlags).Replace('__STATE__',[FoyerCadenceAudit2764]::RestartState).Replace('__RESTART_BRIDGE__',[FoyerCadenceAudit2764]::RestartBridge)
$fixture=$fixture.Replace('__CORE__',[FoyerCadenceAudit2764]::CoreCode).Replace('__FIELD__',[FoyerCadenceAudit2764]::InstanceField).Replace('__TICK__',[FoyerCadenceAudit2764]::Tick).Replace('__RESET__',[FoyerCadenceAudit2764]::ResetWindow)
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $fixture
$count=[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output "PASS #2764 files=$($files.Count) fields=1 coreWrites=2 externalReads=0 externalWrites=0 refOut=0 mutableEscapes=0 negative=$negative runtime=$count C#5/in-memory"
