#requires -Version 7.0
# #2725: production syntax, C#5 projection and fixtures only. No game, disk assembly, or network.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter '*.cs')
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W901Audit {
    const string Core="CombatReplicationProgressCore", Plugin="EtgMultiplayerPlugin";
    const string CoreFile="Gameplay/Combat/EtgMultiplayerCombatReplicationProgressCore.cs", Combat="Gameplay/Combat/EtgMultiplayerCombat.cs";
    static readonly string[] names={"nextHitSequence","statsRevision","statsTimer"};
    static readonly Dictionary<string,MethodDeclarationSyntax> methods=new Dictionary<string,MethodDeclarationSyntax>();
    static readonly HashSet<string> fields=new HashSet<string>(), facades=new HashSet<string>();
    public static readonly List<string> Parts=new List<string>();
    public static string CoreText;
    static int owners,cores;
    static string Flat(SyntaxNode n){return string.Concat(n.DescendantTokens().Select(t=>t.Text));}
    static void Need(bool ok,string message){if(!ok)throw new Exception(message);}
    public static void Scan(string f,string text) {
        var root=CSharpSyntaxTree.ParseText(text,new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
        foreach(var t in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!names.Any(n=>t.ToString().Contains(n)),"uninspected conditional: "+f);
        foreach(var c in root.DescendantNodes().OfType<TypeDeclarationSyntax>()) {
            string type=c.Identifier.ValueText; bool own=type==Core && f==CoreFile;
            if(type==Core){
                var ns=c.Parent as NamespaceDeclarationSyntax;
                Need(own && ns!=null && ns.Name.ToString()=="EtgMultiplayer" && ns.Parent is CompilationUnitSyntax && c is ClassDeclarationSyntax && c.Modifiers.ToString()=="internal sealed","wrong owner");
                cores++;CoreText=c.ToString();
                foreach(var m in c.Members.OfType<MethodDeclarationSyntax>()) {
                    Need(new[]{"void","bool","uint"}.Contains(m.ReturnType.ToString()) && !m.ParameterList.Parameters.Any(p=>p.Modifiers.Any()),"mutable/byref command");
                    if(m.Identifier.ValueText=="RecordRevival" || m.Identifier.ValueText=="ResetSessionCounters")methods.Add(m.Identifier.ValueText,m);
                }
                foreach(var p in c.Members.OfType<PropertyDeclarationSyntax>())Need(p.Type.ToString()=="uint" && p.AccessorList.Accessors.Count==1 && p.AccessorList.Accessors[0].Keyword.ValueText=="get","mutable core property");
            }
            foreach(var d in c.Members.OfType<FieldDeclarationSyntax>())foreach(var v in d.Declaration.Variables) {
                var n=v.Identifier.ValueText;
                if(names.Contains(n))Need(own && d.Modifiers.ToString()=="private" && (n=="statsTimer"?"float":"uint")==d.Declaration.Type.ToString() && fields.Add(n),"non-owned field: "+f+":"+n);
                if(n=="combatProgress"){
                    Need(type==Plugin && f==Combat && Flat(d)=="privatereadonlyCombatReplicationProgressCorecombatProgress=newCombatReplicationProgressCore();","shared progress");
                    owners++;Parts.Add(d.ToString());
                }
            }
            foreach(var p in c.Members.OfType<PropertyDeclarationSyntax>().Where(p=>names.Contains(p.Identifier.ValueText))) {
                string n=p.Identifier.ValueText;
                Need(type==Plugin && f==Combat && n!="statsTimer" && Flat(p)=="privateuint"+n+"{get{returncombatProgress."+(n=="nextHitSequence"?"HitSequence":"StatsRevision")+";}}" && facades.Add(n),"writable/unbound facade: "+f+":"+n);
                Parts.Add(p.ToString());
            }
            if(type=="RecoveryCommitPort" && c.Parent is TypeDeclarationSyntax && ((TypeDeclarationSyntax)c.Parent).Identifier.ValueText==Plugin)
                foreach(var m in c.Members.OfType<MethodDeclarationSyntax>().Where(m=>m.Identifier.ValueText=="InstallProgress"))
                    methods.Add("journal.InstallProgress",m);
            if(type=="RecoveryCommitCoordinator" && c.Parent is NamespaceDeclarationSyntax && ((NamespaceDeclarationSyntax)c.Parent).Name.ToString()=="EtgMultiplayer")
                foreach(var m in c.Members.OfType<MethodDeclarationSyntax>().Where(m=>m.Identifier.ValueText=="Restore" || m.Identifier.ValueText=="Publish"))
                    methods.Add("journal."+m.Identifier.ValueText,m);
            if(type==Plugin)foreach(var m in c.Members.OfType<MethodDeclarationSyntax>()){
                var n=m.Identifier.ValueText;
                if(new[]{"GetRunStats","TickCombat","ResetCombatSession","PublishClientRecoveryCompletion","BeginHostContinuation","QueueEnemyHit","AcceptPlayerVitals","CommitCoopRevival"}.Contains(n))methods.Add(n,m);
            }
        }
        foreach(var id in root.DescendantNodes().OfType<IdentifierNameSyntax>()){
            var n=id.Identifier.ValueText;if(!names.Contains(n))continue;
            SyntaxNode x=id;var a=id.Parent as MemberAccessExpressionSyntax;if(a!=null && a.Name==id)x=a;
            while(x.Parent is ParenthesizedExpressionSyntax)x=x.Parent;
            var p=x.Parent;var arg=p as ArgumentSyntax;
            Need(!(arg!=null && arg.RefKindKeyword.RawKind!=0) && !(p is RefExpressionSyntax) && !p.IsKind(SyntaxKind.AddressOfExpression),"ref/out: "+f+":"+n);
            var c=id.Ancestors().OfType<TypeDeclarationSyntax>().First();
            if(f==CoreFile && c.Identifier.ValueText==Core)continue;
            var ass=p as AssignmentExpressionSyntax;
            bool write=ass!=null && ass.Left==x || p.IsKind(SyntaxKind.PreIncrementExpression) || p.IsKind(SyntaxKind.PostIncrementExpression) || p.IsKind(SyntaxKind.PreDecrementExpression) || p.IsKind(SyntaxKind.PostDecrementExpression);
            Need(!write,"external write: "+f+":"+(id.GetLocation().GetLineSpan().StartLinePosition.Line+1)+":"+n);
        }
    }
    public static string Method(string n){return methods[n].ToString();}
    public static string Block(string n,params string[] body){
        foreach(var b in methods[n].Body.DescendantNodesAndSelf().OfType<BlockSyntax>())
            for(int i=0;i+body.Length<=b.Statements.Count;i++){
                var seq=b.Statements.Skip(i).Take(body.Length).ToArray();
                if(seq.Select(Flat).SequenceEqual(body))return string.Join("\n",seq.Select(s=>s.ToString()));
            }
        throw new Exception("production block/order: "+n);
    }
    static readonly string[] progressCalls={
        "plugin.pickupGrantAndIdentity.RestoreDropId(restore.snapshot.nextDrop);",
        "plugin.combatProgress.RestorePublishedHitSequence(restore.snapshot.hitSequence);",
        "plugin.localVitalsCheckpoint.InstallCheckpointSnapshot(restore.vitals);"};
    const string publishEdge="Restore must publish the installed receipt";
    const string sharedProgress="same/cross-floor progress and order: drop, hit, vitals";
    static int DirectIndex(BlockSyntax block,params string[] seq){
        if(block!=null)for(int i=0;i+seq.Length<=block.Statements.Count;i++)
            if(block.Statements.Skip(i).Take(seq.Length).Select(Flat).SequenceEqual(seq))return i;
        return -1;
    }
    // Statements nested under a floor condition are not on the shared path. An
    // early return/goto above an otherwise top-level group can bypass it too.
    static void SharedSequence(BlockSyntax body,string label,params string[] calls){
        int i=DirectIndex(body,calls);
        Need(i>=0 && !body.Statements.Take(i).SelectMany(s=>s.DescendantNodesAndSelf())
            .Any(s=>s is ReturnStatementSyntax || s is GotoStatementSyntax || s is ThrowStatementSyntax),label);
    }
    static void JournalRoute(MethodDeclarationSyntax restore,MethodDeclarationSyntax publish,MethodDeclarationSyntax progress){
        Need(restore.Body.Statements.OfType<TryStatementSyntax>().Any(t=>DirectIndex(t.Block,
            "InstallNative(host,restore,appliedInventory);","Publish(host,restore);")>=0),publishEdge);
        SharedSequence(publish.Body,"Publish must install journal progress on both floors",
            "host.InstallRecords(restore);","InstallRecoveryWallet(restore.wallet,restore.walletAfter);","host.InstallProgress(restore);");
        SharedSequence(progress.Body,sharedProgress,progressCalls);
    }
    static void Reject(Action test,string expected){
        try{test();}catch(Exception ex){if(ex.Message!=expected)throw;return;}
        throw new Exception("undetected journal mutant: "+expected);
    }
    public static int JournalNegatives(){
        var r=methods["journal.Restore"];var p=methods["journal.Publish"];var g=methods["journal.InstallProgress"];
        // Mutate the scanned production syntax in memory; each mutant runs the same positive gate.
        var call=r.Body.Statements.OfType<TryStatementSyntax>().SelectMany(t=>t.Block.Statements).Single(s=>Flat(s)=="Publish(host,restore);");
        var cut=r.RemoveNode(call,SyntaxRemoveOptions.KeepNoTrivia);
        Reject(delegate{JournalRoute(cut,p,g);},publishEdge);
        var seq=g.Body.Statements.ToList();int at=DirectIndex(g.Body,progressCalls);
        var steps=seq.GetRange(at,progressCalls.Length);
        seq.RemoveRange(at,steps.Count);
        seq.Insert(at,SyntaxFactory.IfStatement(SyntaxFactory.ParseExpression("restore.snapshot.floor != restore.floor"),SyntaxFactory.Block(steps)));
        var crossOnly=g.WithBody(g.Body.WithStatements(SyntaxFactory.List(seq)));
        Reject(delegate{JournalRoute(r,p,crossOnly);},sharedProgress);
        seq.RemoveAt(at);seq.InsertRange(at,new[]{steps[1],steps[0],steps[2]});
        var swapped=g.WithBody(g.Body.WithStatements(SyntaxFactory.List(seq)));
        Reject(delegate{JournalRoute(r,p,swapped);},sharedProgress);
        return 3;
    }
    public static void Finish(){
        Need(fields.Count==3 && facades.Count==2 && cores==1 && owners==1,"missing storage/facade");
        Block("CommitCoopRevival","reviveRecord.revives++;","reviveRecord.revision++;","combatProgress.RecordRevival();");
        Block("AcceptPlayerVitals","ApplyCardItemsText(equipmentStats,incoming.equipText);","equipmentStats.revision++;","combatProgress.RecordStatsChange();","combatProgress.MarkStatsBroadcastDirty();","localVitalsCheckpoint.RecordAcceptedChange();");
        Need(methods["AcceptPlayerVitals"].Body.Statements.Select(Flat).Reverse().Take(4).Reverse().SequenceEqual(new[]{"combatProgress.RecordStatsChange();","combatProgress.MarkStatsBroadcastDirty();","localVitalsCheckpoint.RecordAcceptedChange();","vitalsBroadcastTimer=0f;"}),"accepted vitals update");
        Block("RecordRevival","RecordStatsChange();","ScheduleImmediateSnapshot();");
        Block("ResetSessionCounters","nextHitSequence=0;","statsRevision=0;");
        Block("QueueEnemyHit","uintsequence=combatProgress.AllocateHit(pendingEnemyHits);","PendingEnemyHitpending=ReserveHit(sequence,held);");
        JournalRoute(methods["journal.Restore"],methods["journal.Publish"],methods["journal.InstallProgress"]);
        Block("PublishClientRecoveryCompletion","RequireClientRecoveryCompletion(completion);","combatProgress.RestorePublishedHitSequence(completion.nextHit);","pickupGrantAndIdentity.RestoreDropId(completion.nextDrop);");
        Block("BeginHostContinuation","localVitalsCheckpoint.BeginHostContinuation();","combatProgress.BeginHostContinuation();");
    }
}
'@
foreach($f in $files){ [W901Audit]::Scan([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/'),[IO.File]::ReadAllText($f.FullName)) }
[W901Audit]::Finish()
$journalNegative=[W901Audit]::JournalNegatives()
$negative=0
foreach($case in @(@('x.nextHitSequence=7;','external write:'),@('++(x.statsRevision);','external write:'),@('x.statsTimer-=1f;','external write:'),@('F(out x.statsTimer);','ref/out:'),@('F(ref (x.statsRevision));','ref/out:'))){
    try {[W901Audit]::Scan('negative.cs',('class Rogue {void M(){'+$case[0]+'}}'))}
    catch {if(!$_.Exception.ToString().Contains($case[1])){throw};$negative++}
}
if($negative -ne 5){throw 'negative controls not all rejected'}
$parts=[string]::Join([char]10,[W901Audit]::Parts)
$get=[W901Audit]::Method('GetRunStats')
$tick=[W901Audit]::Method('TickCombat')
$reset=[W901Audit]::Block('ResetCombatSession',[string[]]@('combatState.statsLastSentEquipRevision.Clear();','combatProgress.ResetSessionCounters();','hasReceivedStats=false;','combatProgress.ScheduleImmediateSnapshot();','combatState.statsSendScratch.Clear();'))
$model = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayerPlugin = W901Model;
using CombatReplicationProgressCore = W901Projection.CombatReplicationProgressCore;
namespace W901Projection {
__CORE__
}
public class W901Model {
__PARTS__
__GET__
__TICK__
void ResetSlice(){__RESET__}
internal sealed class PendingEnemyHit {}
class PlayerRunStats {public Guid participantId;public int slot;public bool departed;public byte character=255;}
class Peer {public bool hasIdentity; public byte charIdentity;}
class Player {public int characterIdentity;}
class GameManager {public static GameManager Instance; public Player PrimaryPlayer;}
Dictionary<int,PlayerRunStats> runStats=new Dictionary<int,PlayerRunStats>();
Dictionary<int,Guid> statsSlotOwners=new Dictionary<int,Guid>(); Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
Guid identity; bool connected=true; int statsInheritanceBlocked,retired;
Guid ParticipantForSlot(int slot){return identity;} bool CoopSlotConnected(int slot){return connected;}
void RetireParticipantStats(int slot,PlayerRunStats stats){retired++;}
bool IsClient,hosting=true,sessionStarted=true,settlementFinalized;const int HostHitsPerFrameDrain=4;const float StatsSnapshotSeconds=1f;
int sent;void DrainDeferredHostHits(int n){} void TickPendingEnemyHits(){} void TickReplicaVisualStack(float dt){}
void BroadcastRunStats(){Check(Timer()==1f,"schedule reset before send");sent++;}
class Bag {public Action onClear;public void Clear(){onClear();}}
class CombatState {public Bag statsLastSentEquipRevision=new Bag(), statsSendScratch=new Bag();}
CombatState combatState=new CombatState(); bool resetSeen;
bool hasReceivedStats {set {Check(!value && nextHitSequence==0 && statsRevision==0 && Timer()==1f,"receipt boundary");resetSeen=true;}}
float Timer(){return (float)typeof(CombatReplicationProgressCore).GetField("statsTimer",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(combatProgress);}
static int checks;static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
public static int Run(){
    var a=new W901Model();var b=new W901Model();var p=a.combatProgress;
    var pending=new Dictionary<uint,PendingEnemyHit>();
    Check(a.nextHitSequence==0 && a.statsRevision==0 && a.Timer()==0f,"defaults");
    Check(p.AllocateHit(pending)==1,"first hit");p.RestorePublishedHitSequence(uint.MaxValue-1);
    Check(p.AllocateHit(pending)==uint.MaxValue,"unchecked limit");
    pending[1]=new PendingEnemyHit();pending[2]=new PendingEnemyHit();
    Check(p.AllocateHit(pending)==3 && pending.Count==2,"wrap skips zero and occupied");
    p.RestorePublishedHitSequence(2);Check(a.nextHitSequence==2,"journal can move backwards");
    p.RestorePublishedHitSequence(41);Check(p.AllocateHit(pending)==42,"completion resumes published value");
    p.MarkStatsBroadcastDirty();Check(a.Timer()==0f && a.statsRevision==0,"zero dirty");
    a.GetRunStats(2);Check(a.statsRevision==1,"new record");
    a.GetRunStats(2);Check(a.statsRevision==1,"unchanged record");
    a.identity=Guid.NewGuid();a.GetRunStats(2);Check(a.statsRevision==2,"owner changed");
    a.connected=false;a.GetRunStats(2);Check(a.statsRevision==3,"departure changed");
    a.identity=Guid.NewGuid();a.GetRunStats(2);Check(a.retired==1 && a.statsRevision==6,"owner swap, bind, departure");
    p.BeginHostContinuation();Check(a.statsRevision==1 && a.nextHitSequence==42 && a.Timer()==0f,"continuation");
    a.IsClient=true;a.TickCombat(0f);a.IsClient=false;a.sessionStarted=false;a.TickCombat(0f);a.sessionStarted=true;a.settlementFinalized=true;a.TickCombat(0f);a.settlementFinalized=false;a.hosting=false;a.TickCombat(0f);a.hosting=true;
    Check(a.sent==0 && a.Timer()==0f,"tick guards");
    a.TickCombat(0f);Check(a.sent==1,"due at zero");
    p.MarkStatsBroadcastDirty();Check(a.Timer()==0.25f && a.statsRevision==1,"dirty cap without revision");
    p.MarkStatsBroadcastDirty();Check(a.Timer()==0.25f,"equal dirty");a.TickCombat(0.125f);p.MarkStatsBroadcastDirty();
    Check(a.Timer()==0.125f && a.sent==1,"below cap unchanged");
    a.TickCombat(0.125f);Check(a.Timer()==1f && a.sent==2,"exact interval");
    p.RecordRevival();Check(a.statsRevision==2 && a.Timer()==0f,"revival");a.TickCombat(0f);
    a.combatState.statsLastSentEquipRevision.onClear=delegate{Check(a.nextHitSequence==42 && a.statsRevision==2 && a.Timer()==1f && !a.resetSeen,"ledger first");};
    a.combatState.statsSendScratch.onClear=delegate{Check(a.resetSeen && a.Timer()==0f,"timer after receipt");};
    a.ResetSlice();Check(a.nextHitSequence==0 && a.statsRevision==0 && a.Timer()==0f,"reset");
    Check(b.nextHitSequence==0 && b.statsRevision==0 && b.Timer()==0f,"separate default");
    b.combatProgress.AllocateHit(pending);b.combatProgress.RecordStatsChange();b.TickCombat(0f);
    Check(b.nextHitSequence==3 && b.statsRevision==1 && b.Timer()==1f && a.nextHitSequence==0 && a.statsRevision==0 && a.Timer()==0f,"independent owners");
    return checks;
}
}
'@
$model=$model.Replace('__CORE__',[W901Audit]::CoreText).Replace('__PARTS__',$parts).Replace('__GET__',$get).Replace('__TICK__',$tick).Replace('__RESET__',$reset)
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/checked+','/nowarn:0649'
$checks=[W901Model]::Run()
Write-Host "PASS T3-P2-W9-01 srcFiles=$($files.Count) privateFields=3 ownerInstancesPerPlugin=1 getterFacades=2 externalWrites=0 refOut=0 mutableReturns=0 negatives=$negative/5 journalNegatives=$journalNegative/3(deletedPublish,crossFloorOnly,swappedDropHit) runtimeChecks=$checks CSharp=5 inMemory=true"
