#requires -Version 7.0
# Offline projection: production branches, with no Unity, network, game or disk compilation.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach($lib in $libs){ Add-Type -Path $lib }
Add-Type -CompilerOptions '/langversion:5','/nowarn:1701,1702' -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class Audit2761 {
    const string Core="TerminalReplaySettlementCore", Plugin="EtgMultiplayerPlugin";
    const string Coord="Gameplay/ItemsAndOther/Coop/EtgMultiplayerTerminalCoordination.cs";
    const string Seq="Gameplay/ItemsAndOther/Coop/EtgMultiplayerSequentialPasts.cs";
    const string Enemy="Gameplay/ItemsAndOther/Enemies/EtgMultiplayer";
    const string Life="Session/EtgMultiplayerLifecycle.cs";
    const string Score="Gameplay/ItemsAndOther/UI/EtgMultiplayerScoreboard.cs";
    static readonly string[] Names={"clientEndingReplayAborted","terminalSettlementPhase"};
    public static readonly List<string> Parts=new List<string>();
    public static int Files,Fields,Facades,CoreWrites,ScoreReads,OwnerCount;
    static bool Target(string s){return Array.IndexOf(Names,s)>=0;}
    static void Need(bool b,string s){if(!b)throw new Exception(s);}
    static string Flat(SyntaxNode n){return string.Concat(n.DescendantTokens().Select(t=>t.Text));}
    static bool Own(TypeDeclarationSyntax t,string path){
        return path==Coord && t!=null && t.Identifier.ValueText==Core && t.Parent is ClassDeclarationSyntax
            && ((ClassDeclarationSyntax)t.Parent).Identifier.ValueText==Plugin;
    }
    static SyntaxNode LValue(IdentifierNameSyntax id){
        SyntaxNode n=id;
        var m=n.Parent as MemberAccessExpressionSyntax;
        if(m!=null && m.Name==id)n=m;
        while(true){
            if(n.Parent is ParenthesizedExpressionSyntax){n=n.Parent;continue;}
            var a=n.Parent as ArgumentSyntax;
            if(a!=null && a.Parent is TupleExpressionSyntax){n=a.Parent;continue;}
            return n;
        }
    }
    public static void Scan(string path,string source){
        var root=CSharpSyntaxTree.ParseText(source,new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
        foreach(var trivia in root.DescendantTrivia().Where(x=>x.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!Names.Any(n=>trivia.ToString().Contains(n)),"target in inactive source: "+path);
        foreach(var id in root.DescendantNodes().OfType<IdentifierNameSyntax>().Where(i=>Target(i.Identifier.ValueText))){
            var n=LValue(id);var p=n.Parent;var a=p as ArgumentSyntax;
            Need(!(a!=null && a.RefKindKeyword.RawKind!=0 || p is RefExpressionSyntax || p is MakeRefExpressionSyntax
                || p.IsKind(SyntaxKind.AddressOfExpression)),"ref/out escape: "+path);
            var assign=p as AssignmentExpressionSyntax;
            bool write=assign!=null && assign.Left==n || p.IsKind(SyntaxKind.PreIncrementExpression)
                || p.IsKind(SyntaxKind.PostIncrementExpression) || p.IsKind(SyntaxKind.PreDecrementExpression) || p.IsKind(SyntaxKind.PostDecrementExpression);
            if(write){Need(Own(id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault(),path),"external write: "+path);CoreWrites++;}
            else if(path==Score && id.Identifier.ValueText==Names[1])ScoreReads++;
        }
        foreach(var t in root.DescendantNodes().OfType<TypeDeclarationSyntax>()){
            bool own=Own(t,path),plugin=t.Identifier.ValueText==Plugin;
            if(t.Identifier.ValueText==Core){
                Need(own && t.Modifiers.ToString()=="private sealed","core placement");
                foreach(var member in t.Members){
                    var f=member as FieldDeclarationSyntax;var p=member as PropertyDeclarationSyntax;var m=member as MethodDeclarationSyntax;
                    Need(f!=null && f.Declaration.Variables.All(v=>Target(v.Identifier.ValueText))
                        || p!=null && (p.Type.ToString()=="bool" || p.Type.ToString()=="byte") && p.AccessorList.Accessors.All(x=>x.IsKind(SyntaxKind.GetAccessorDeclaration))
                        || m!=null && m.ReturnType.ToString()=="void" && !m.Modifiers.Any(SyntaxKind.StaticKeyword)
                            && m.ParameterList.Parameters.All(x=>x.Modifiers.Count==0 && x.Type.ToString()=="byte"),"mutable/ref API");
                }
                Parts.Add(t.ToString());
            }
            foreach(var f in t.Members.OfType<FieldDeclarationSyntax>())foreach(var v in f.Declaration.Variables){
                var name=v.Identifier.ValueText;
                if(Target(name)){
                    Need(own && f.Modifiers.ToString()=="private" && v.Initializer==null && f.Declaration.Type.ToString()==(name==Names[0]?"bool":"byte"),"field visibility/owner/default: "+path);
                    Fields++;
                }
                if(name=="terminalReplaySettlement"){
                    Need(path==Coord && plugin && Flat(f)=="privatereadonly"+Core+"terminalReplaySettlement=new"+Core+"();","instance ownership");
                    OwnerCount++;Parts.Add(f.ToString());
                }
                if(path==Life && plugin && new[]{"CoopLifeRecordSize","LifePhaseAlive","LifePhaseRecovering","LifeReasonMidRunWait","LifeProfileRecovering","LifePhaseDowned","LifePhaseReviving","LifePhaseCancelled"}.Contains(name))Parts.Add(f.ToString());
            }
            foreach(var p in t.Members.OfType<PropertyDeclarationSyntax>()){
                var name=p.Identifier.ValueText;
                if(Target(name)){
                    string expected=name==Names[0]?"privateboolclientEndingReplayAborted{get{returnterminalReplaySettlement.ReplayAborted;}}":"privatebyteterminalSettlementPhase{get{returnterminalReplaySettlement.Phase;}}";
                    Need(path==Coord && plugin && Flat(p)==expected,"not a read-only facade: "+path);
                    Facades++;Parts.Add(p.ToString());
                }
                if(path==Coord && plugin && (name=="ClientEndingReplayRequired"||name=="ClientEndingReplayReady"))Parts.Add(p.ToString());
            }
            if(!plugin)continue;
            foreach(var m in t.Members.OfType<MethodDeclarationSyntax>()){
                string name=m.Identifier.ValueText;
                if(path==Coord && new[]{"ReceiveHostVictoryOutcome","TryCompleteClientVictory","ResetTerminalCoordination"}.Contains(name)
                    || path==Life && (name=="HandleCoopLife" || name=="LifeIsDown")
                    || path==Enemy+"GuideDeathReplay.cs" && (name=="FinishGuideEndingReplay" || name=="ClearGuideReplays")
                    || path==Enemy+"ConvictDeathReplay.cs" && (name=="FinishConvictEndingReplay" || name=="ClearConvictReplays"))Parts.Add(m.ToString());
                if(path==Seq && name=="ApplyClientSequentialPastTransition"){
                    var stop=m.Body.Statements.OfType<IfStatementSyntax>().Single(i=>Flat(i.Condition)=="guideEndingReplay!=null");
                    var prefix=m.Body.Statements.Take(m.Body.Statements.IndexOf(stop)+1);
                    Need(!m.Body.Statements.Skip(m.Body.Statements.IndexOf(stop)+1).Any(s=>Flat(s).Contains("terminalReplaySettlement")),"new sequential branch after projection");
                    Parts.Add("private void ApplyClientSequentialPastTransition(PastSceneWire.Frame frame){"+string.Join("\n",prefix.Select(s=>s.ToString()))+"}");
                }
                if((path==Enemy+"GuideDeathReplay.cs" && name=="StartGuideEndingReplay") || (path==Enemy+"ConvictDeathReplay.cs" && name=="StartConvictEndingReplay")){
                    var first=(IfStatementSyntax)m.Body.Statements[0];
                    Need(first.Statement is ReturnStatementSyntax,"ending start guard");
                    Parts.Add("bool Can"+name+"(object controller){return !("+first.Condition+");}");
                }
            }
        }
    }
    public static void Finish(){
        Need(Fields==2 && Facades==2 && CoreWrites==4 && ScoreReads==1 && OwnerCount==1,"storage/writer/read-only scoreboard inventory mismatch");
    }
}
'@
$files = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
foreach($f in $files){[Audit2761]::Scan([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/'),[IO.File]::ReadAllText($f.FullName))}
[Audit2761]::Finish()
$neg=0
foreach($case in @(
    @('p.clientEndingReplayAborted = true;','external write'),
    @('++(p.terminalSettlementPhase);','external write'),
    @('F(ref p.terminalSettlementPhase);','ref/out escape'),
    @('F(out (p.clientEndingReplayAborted));','ref/out escape'))) {
    $rejected=$false
    try{[Audit2761]::Scan('Negative.cs','class Other{void Run(){'+$case[0]+'}}')}
    catch{if(!$_.Exception.ToString().Contains($case[1])){throw};$rejected=$true}
    if(!$rejected){throw "negative control accepted: $($case[0])"};$neg++
}
$model=@'
using System;
using System.Collections.Generic;
namespace T3W1201 {
public class EtgMultiplayerPlugin {
    __PRODUCTION__
    bool IsClient=true,hostVictoryReceived,clientVictoryPageOpening,victorySettlementRequested,settlementFinalized,settlementPending,dead,personalPauseActive,panelOpen=true;
    float clientEndingStartDeadline;
    sealed class Floor{internal string scene;}
    Floor currentFloorDescriptor;
    sealed class Display{
        internal bool HasPacket; internal int shown,resets;internal Action onReset;
        internal void ResetClientTerminal(){resets++;if(onReset!=null)onReset();}
        internal void BeginDisplay(){shown++;}
    }
    readonly Display settlementDisplay=new Display();
    bool observeReset;int resetStep;
    byte[][] backingPackets;
    byte[][] hostVictoryOutcomePackets {
        get{return backingPackets;}
        set{if(observeReset){Check(resetStep==0 && !clientEndingReplayAborted && terminalSettlementPhase==2 && value==null,"replay -> packet -> phase");resetStep=1;}backingPackets=value;}
    }
    static class Time{internal static float unscaledTime;}
    class GameManager{internal static GameManager Instance;internal static bool HasInstance{get{return Instance!=null;}}internal PlayerController[] AllPlayers;internal CameraController MainCameraController;}
    class PlayerController{internal void ClearInputOverride(string s){}}
    class CameraController{internal bool ManualControl;internal void SetManualControl(bool a,bool b){}internal void StartTrackingPlayer(){}}
    class BossNativePresentationDriver{
        internal enum Exit{Aborted,Completed}
        internal Exit Result; internal int Steps;internal Exception Error; internal void Abort(){Result=Exit.Aborted;}
    }
    class Lease{internal bool Finished,NativeVictoryReached;internal BossNativePresentationDriver Driver=new BossNativePresentationDriver();internal object Coroutine;}
    class GuideEndingReplayLease:Lease{} class ConvictEndingReplayLease:Lease{}
    class Entry{
        internal ConvictEndingReplayLease current;
        internal void ReleaseCurrent(){current=null;}
        internal void AbortIfCurrent(ConvictEndingReplayLease l){if(l==current)ReleaseCurrent();}
    }
    GuideEndingReplayLease guideEndingReplay;
    readonly Entry convictEndingLease=new Entry();
    ConvictEndingReplayLease convictEndingReplay{get{return convictEndingLease.current;}}
    int guideEndingMoveNextDepth,convictEndingMoveNextDepth,guideEndingCompleted,convictEndingCompleted;
    class Tail{internal int guideEndingAborted,guideEndingAuthorityWritesBlocked,convictEndingAborted,convictEndingAuthorityWritesBlocked;}
    readonly Tail guideDeathReplayTailState=new Tail(),convictDeathReplayTailState=new Tail();
    void StopCoroutine(object c){} void RestoreGuideEnding(GuideEndingReplayLease l){} void RestoreConvictEnding(ConvictEndingReplayLease l){}
    void DestroyConvictAnchor(ConvictEndingReplayLease l){} void ClearBossDeathView(){} void ClearPastScene(){} void LogBoth(string s){}
    void OpenClientPastVictoryPage(){victorySettlementRequested=true;} void ApplyReceivedSettlement(){}
    class PastSceneWire{internal class Frame{internal int SortingOrder,SortingLayer;internal bool Visible;internal float[] Values;internal string Source;}}
    enum SeqPastOverlayPhase{Clear,Opaque} SeqPastOverlayPhase seqPastOverlayPhase;
    class Suppression{internal void Restore(){}}
    class SeqState{
        internal bool hasClientSeqActiveEpoch,hasClientSeqLastCompletedEpoch;
        internal int clientSeqActiveEpoch,clientSeqLastCompletedEpoch,clientSeqActiveTransitionId,clientSeqLastCompletedTransitionId,seqPastTransitionNextSlot,clientSeqExpectedTargetFloor,clientSeqSourceFloor;
        internal string seqPastTransitionNextScene;
        internal Suppression seqPastSuppression=new Suppression();
    }
    readonly SeqState seqPastState=new SeqState();int sessionEpoch=1,myFloor=1;
    static class Mathf{internal static int RoundToInt(float v){return (int)Math.Round(v);}}
    void ResetPixelatorForSequentialPastExit(bool a,bool b){} void BeginFadeOutSequentialPastTransitionOverlay(bool a){}
    const int MaxPeers=3;const float RescueDuration=4f;
    struct Vector2{
        internal float x,y;internal Vector2(float a,float b){x=a;y=b;}
        internal static Vector2 zero{get{return new Vector2();}} internal float sqrMagnitude{get{return x*x+y*y;}}
        public static bool operator==(Vector2 a,Vector2 b){return a.x==b.x && a.y==b.y;}
        public static bool operator!=(Vector2 a,Vector2 b){return !(a==b);}
        public override bool Equals(object o){return o is Vector2 && this==(Vector2)o;} public override int GetHashCode(){return x.GetHashCode()^y.GetHashCode();}
    }
    enum CoopRevivalKind:byte{Ordinary}
    class CoopLife{
        internal byte phase,reason,profile;internal bool downed;internal int rescuer,deaths,revivedDeaths,reviveFloor,anchorFloor;
        internal uint lifeRevision;internal float episodeStart,episodeTicks,progress,ghostSpeed;
        internal Guid identity;internal Vector2 anchor;internal CoopRevivalKind revival;
    }
    bool hasCoopLifeRevision,localDowned;uint receivedCoopLifeRevision;int mySlot,coopLifeStaleSlots;
    Dictionary<int,CoopLife> coopLives=new Dictionary<int,CoopLife>();
    static Guid ReadParticipantId(byte[] b,int offset){byte[] v=new byte[16];Array.Copy(b,offset,v,0,16);return new Guid(v);}
    static bool IsFinite(float f){return !float.IsNaN(f) && !float.IsInfinity(f);}
    class Replication{internal void AnchorDownedPlayerAt(Vector2 a){}}
    readonly Replication coopLifeReplication=new Replication();
    int pauseActions;void EndPersonalBook(){pauseActions++;}void HandoffPersonalPause(){pauseActions++;}
    bool RosterAllDead(){return dead;} void SetCoopChestMode(bool mode){} void ApplyHeroSacrificePause(){} void ApplyHostDirectedGhostWait(){} void ApplyLocalCoopRevival(){}
    static int checks;
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
    static byte[] Packet(byte phase,uint revision){
        byte[] b=new byte[16+4*CoopLifeRecordSize]; b[6]=4;b[7]=phase;
        Array.Copy(BitConverter.GetBytes(revision),0,b,8,4);Array.Copy(BitConverter.GetBytes(1),0,b,12,4);
        for(int i=0;i<4;i++){b[16+i*CoopLifeRecordSize]=(byte)i;b[18+i*CoopLifeRecordSize]=255;}return b;
    }
    void Install(int mask){
        if((mask&1)!=0)guideEndingReplay=new GuideEndingReplayLease();
        if((mask&2)!=0)convictEndingLease.current=new ConvictEndingReplayLease();
    }
    void Finish(bool guide,BossNativePresentationDriver.Exit e){
        if(guide)FinishGuideEndingReplay(guideEndingReplay,e);else FinishConvictEndingReplay(convictEndingReplay,e);
    }
    void Clear(bool guide){if(guide)ClearGuideReplays();else ClearConvictReplays();}
    static PastSceneWire.Frame Frame(){return new PastSceneWire.Frame{SortingOrder=8,Visible=true,Values=new float[4]};}
    static void ReplayCases(){
        foreach(string scene in new[]{null,"fs_guide","fs_convict","other"})for(int m=0;m<4;m++)for(int client=0;client<2;client++){
            var p=new EtgMultiplayerPlugin();p.IsClient=client==1;p.Install(m);
            if(scene!=null)p.currentFloorDescriptor=new Floor{scene=scene};
            Check(p.ClientEndingReplayRequired==(p.IsClient && (m!=0 || scene=="fs_guide" || scene=="fs_convict")),"required gate");
            p.terminalReplaySettlement.AbortReplay();
            Check(!p.ClientEndingReplayRequired && !p.CanStartGuideEndingReplay(new object()) && !p.CanStartConvictEndingReplay(new object()),"aborted does not require/start native replay");
        }
        for(int k=0;k<2;k++){
            bool guide=k==0;int mask=guide?1:2;
            foreach(bool native in new[]{false,true})foreach(var exit in new[]{BossNativePresentationDriver.Exit.Completed,BossNativePresentationDriver.Exit.Aborted}){
                var p=new EtgMultiplayerPlugin();p.Install(mask);Lease lease=guide?(Lease)p.guideEndingReplay:p.convictEndingReplay;
                lease.NativeVictoryReached=native;p.Finish(guide,exit);
                Check(p.clientEndingReplayAborted==!(native && exit==BossNativePresentationDriver.Exit.Completed),"finish exit+native victory");
            }
            foreach(bool flagged in new[]{false,true})for(int state=0;state<3;state++){
                var p=new EtgMultiplayerPlugin();if(flagged)p.terminalReplaySettlement.AbortReplay();
                if(state!=0){p.Install(mask);(guide?(Lease)p.guideEndingReplay:p.convictEndingReplay).Finished=state==2;}
                p.Clear(guide);Check(p.clientEndingReplayAborted==(flagged && state!=1),"null/active/finished clear");
            }
        }
        for(int m=0;m<4;m++){
            var p=new EtgMultiplayerPlugin();p.Install(m);p.ApplyClientSequentialPastTransition(Frame());
            Check(p.clientEndingReplayAborted==(m!=0) && p.guideEndingReplay==null && p.convictEndingReplay==null,"sequential replaces replays");
        }
        for(int i=0;i<3;i++){
            var p=new EtgMultiplayerPlugin();var f=Frame();
            if(i==0)f.Visible=false;else if(i==1)f.Values=null;else f.Values=new float[3];
            p.terminalReplaySettlement.AbortReplay();p.ApplyClientSequentialPastTransition(f);Check(!p.clientEndingReplayAborted,"sequential clear/short/invisible");
        }
        var dup=new EtgMultiplayerPlugin();dup.Install(3);dup.seqPastOverlayPhase=SeqPastOverlayPhase.Opaque;
        dup.seqPastState.hasClientSeqActiveEpoch=true;dup.seqPastState.clientSeqActiveEpoch=1;dup.seqPastState.clientSeqActiveTransitionId=8;
        dup.ApplyClientSequentialPastTransition(Frame());Check(!dup.clientEndingReplayAborted && dup.guideEndingReplay!=null && dup.convictEndingReplay!=null,"duplicate must not abort");
        var waiting=new EtgMultiplayerPlugin();waiting.currentFloorDescriptor=new Floor{scene="fs_guide"};Time.unscaledTime=10;GameManager.Instance=new GameManager();
        waiting.ReceiveHostVictoryOutcome();Time.unscaledTime=14.99f;waiting.TryCompleteClientVictory();Check(!waiting.clientEndingReplayAborted && !waiting.victorySettlementRequested,"deadline");
        Time.unscaledTime=15;GameManager.Instance=null;waiting.TryCompleteClientVictory();Check(!waiting.clientEndingReplayAborted && !waiting.victorySettlementRequested,"needs manager");
        GameManager.Instance=new GameManager();waiting.Install(1);waiting.TryCompleteClientVictory();Check(!waiting.clientEndingReplayAborted && !waiting.victorySettlementRequested,"active lease");
        waiting.guideEndingReplay=null;waiting.TryCompleteClientVictory();Check(waiting.clientEndingReplayAborted && waiting.victorySettlementRequested,"exact deadline abort");
    }
    static void PhaseCases(){
        for(byte phase=0;phase<3;phase++)for(int flags=0;flags<128;flags++){
            var p=new EtgMultiplayerPlugin();p.settlementFinalized=(flags&1)!=0;p.settlementPending=(flags&2)!=0;p.settlementDisplay.HasPacket=(flags&4)!=0;
            if((flags&8)!=0)p.currentFloorDescriptor=new Floor{scene="fs_convict"};
            p.victorySettlementRequested=(flags&16)!=0;p.dead=(flags&32)!=0;p.personalPauseActive=(flags&64)!=0;
            p.HandleCoopLife(Packet(phase,1));
            bool expected=phase==1 && (flags&7)==0 && ((flags&8)==0 || (flags&48)!=0);
            Check(p.terminalSettlementPhase==phase && p.receivedCoopLifeRevision==1,"accept phase from byte 7");
            Check(p.settlementDisplay.shown==(expected?1:0) && p.panelOpen==!expected && p.pauseActions==(expected && p.personalPauseActive?2:0),"phase one conditions and pause handoff");
        }
        for(int i=0;i<6;i++){
            var p=new EtgMultiplayerPlugin();p.HandleCoopLife(Packet(2,5));var b=Packet(1,i==0?5u:6u);
            if(i==1)b[7]=3;if(i==2)b[5]=2;if(i==3)b[12]=0;if(i==4)b[16+3*CoopLifeRecordSize]=0;if(i==5)b[16+3*CoopLifeRecordSize+49]=2;
            p.HandleCoopLife(b);Check(p.receivedCoopLifeRevision==5 && p.terminalSettlementPhase==2 && p.settlementDisplay.shown==0,"reject before phase "+i);
        }
    }
    public static int Run(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        Check(!a.clientEndingReplayAborted && a.terminalSettlementPhase==0,"defaults");
        a.terminalReplaySettlement.AbortReplay();a.HandleCoopLife(Packet(2,1));
        Check(!b.clientEndingReplayAborted && b.terminalSettlementPhase==0,"isolated mutation");
        b.terminalReplaySettlement.AbortReplay();b.HandleCoopLife(Packet(1,1));
        a.hostVictoryOutcomePackets=new byte[1][];a.observeReset=true;a.settlementDisplay.onReset=delegate{
            Check(a.resetStep==1 && !a.clientEndingReplayAborted && a.hostVictoryOutcomePackets==null && a.terminalSettlementPhase==0,"client display last");a.resetStep=2;
        };
        a.ResetTerminalCoordination();Check(a.resetStep==2 && a.settlementDisplay.resets==1 && b.clientEndingReplayAborted && b.terminalSettlementPhase==1,"isolated reset");
        b.IsClient=false;b.ResetTerminalCoordination();Check(b.settlementDisplay.resets==0 && !b.clientEndingReplayAborted && b.terminalSettlementPhase==0,"host reset without client display");
        ReplayCases();PhaseCases();return checks;
    }
}}
'@
$model=$model.Replace('__PRODUCTION__',([Audit2761]::Parts -join [Environment]::NewLine))
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
$count=[T3W1201.EtgMultiplayerPlugin]::Run()
Write-Output ("PASS #2761 src={0} privateFields=2 getterOnly=2 coreWrites={1} externalWrites=0 refOut=0 mutableEscapes=0 scoreboardReads=1 negative={2}/4 runtime={3} C#5/in-memory" -f $files.Count,[Audit2761]::CoreWrites,$neg,$count)
