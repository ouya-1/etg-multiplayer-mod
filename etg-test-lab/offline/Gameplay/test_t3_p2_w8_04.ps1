#requires -Version 7.0
# #2716: read-only source audit and in-memory C#5 projection; no Unity assemblies.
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

public static class W804Audit
{
    const string V="Gameplay/ItemsAndOther/Coop/EtgMultiplayerVitals.cs", H="Gameplay/ItemsAndOther/Coop/EtgMultiplayerHostContinuation.cs", J="Session/EtgMultiplayerRecoveryCommit.cs";
    const string Core="LocalVitalsCheckpointCore", Owner="localVitalsCheckpoint";
    static readonly Dictionary<string,MethodDeclarationSyntax> methods=new Dictionary<string,MethodDeclarationSyntax>();
    public static readonly List<string> Model=new List<string>();
    public static readonly HashSet<string> Readers=new HashSet<string>();
    static int fields,facades,owners,cores;
    static readonly CSharpParseOptions Options=new CSharpParseOptions(LanguageVersion.CSharp5);
    static bool Target(string s){return s=="localVitals" || s=="vitalsRevision";}
    static string Flat(SyntaxNode n){return String.Concat(n.DescendantTokens().Select(t=>t.Text));}
    static void Check(bool b,string msg){if(!b)throw new Exception(msg);}
    public static void Scan(string file,string text)
    {
        var root=CSharpSyntaxTree.ParseText(text,Options).GetRoot();
        foreach(var x in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Check(!x.ToString().Contains("localVitals") && !x.ToString().Contains("vitalsRevision"),"conditional storage reference: "+file);
        foreach(var cls in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
        {
            string name=cls.Identifier.ValueText;
            bool own=name==Core && file==V;
            if(name==Core){
                Check(own && cls.Parent is ClassDeclarationSyntax && ((ClassDeclarationSyntax)cls.Parent).Identifier.ValueText=="EtgMultiplayerPlugin","wrong checkpoint owner");
                cores++; Model.Add(cls.ToString());
                foreach(var m in cls.Members.OfType<MethodDeclarationSyntax>())
                    Check(Flat(m.ReturnType)=="void" && !m.ParameterList.Parameters.Any(p=>p.Modifiers.Any()),"mutable return or byref command");
                foreach(var p in cls.Members.OfType<PropertyDeclarationSyntax>())
                    Check(Flat(p)=="publicPlayerVitalsSnapshot{get{returnlocalVitals;}}" || Flat(p)=="publicuintRevision{get{returnvitalsRevision;}}","mutable core accessor");
            }
            if(file==V && name=="PlayerVitals")Model.Add(cls.ToString());
            foreach(var f in cls.Members.OfType<FieldDeclarationSyntax>())
                foreach(var v in f.Declaration.Variables)
                {
                    string n=v.Identifier.ValueText;
                    if(Target(n)){Check(own && f.Modifiers.ToString()=="private" && f.Declaration.Type.ToString()==(n=="localVitals"?"PlayerVitals":"uint"),"external or non-private field "+file+":"+n);fields++;}
                    if(n==Owner){Check(file==V && name=="EtgMultiplayerPlugin" && Flat(f)=="privatereadonlyLocalVitalsCheckpointCorelocalVitalsCheckpoint=newLocalVitalsCheckpointCore();","shared core");owners++;Model.Add(f.ToString());}
                }
            foreach(var p in cls.Members.OfType<PropertyDeclarationSyntax>().Where(p=>Target(p.Identifier.ValueText))){
                Check(file==V && name=="EtgMultiplayerPlugin" && Flat(p)==(p.Identifier.ValueText=="localVitals"?"privatePlayerVitalslocalVitals{get{returnlocalVitalsCheckpoint.Snapshot;}}":"privateuintvitalsRevision{get{returnlocalVitalsCheckpoint.Revision;}}"),"writable/unbound facade");
                facades++;Model.Add(p.ToString());
            }
            if(name=="EtgMultiplayerPlugin" && (file==V || file==H || file==J))
                foreach(var m in cls.Members.OfType<MethodDeclarationSyntax>()){
                    string n=m.Identifier.ValueText;
                    if(new[]{"BeginHostContinuation","RestoreCheckpointPlayer","PublishClientJournalInstallation","AcceptPlayerVitals","ResetVitalsSession","VitalsReportForTest","VitalsStatusReportForTest"}.Contains(n))methods.Add(n,m);
                }
        }
        foreach(var id in root.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            string name=id.Identifier.ValueText;
            if(!Target(name))continue;
            var cls=id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            SyntaxNode expr=id;
            var a=id.Parent as MemberAccessExpressionSyntax;
            if(a!=null && a.Name==id)expr=a;
            while(expr.Parent is ParenthesizedExpressionSyntax)expr=expr.Parent;
            var p=expr.Parent;var arg=p as ArgumentSyntax;
            Check(!(arg!=null && arg.RefKindKeyword.RawKind!=0) && !(p is RefExpressionSyntax) && !p.IsKind(SyntaxKind.AddressOfExpression),"ref/out: "+file+":"+name);
            if(file==V && cls!=null && cls.Identifier.ValueText==Core)continue;
            var assign=p as AssignmentExpressionSyntax;
            bool write=(assign!=null && assign.Left==expr) || p.IsKind(SyntaxKind.PostIncrementExpression) || p.IsKind(SyntaxKind.PreIncrementExpression) || p.IsKind(SyntaxKind.PostDecrementExpression) || p.IsKind(SyntaxKind.PreDecrementExpression);
            Check(!write,"external write: "+file+":"+name);
            if(file!=V && file!=H && file!=J)Readers.Add(file);
        }
    }
    public static string Method(string n){return methods[n].ToString();}
    // Find consecutive real sibling statements (not comments or statements on a different branch).
    public static string Chunk(string n,params string[] stmts){
        foreach(var b in methods[n].Body.DescendantNodesAndSelf().OfType<BlockSyntax>())
            for(int i=0;i+stmts.Length<=b.Statements.Count;i++)
                if(b.Statements.Skip(i).Take(stmts.Length).Select(Flat).SequenceEqual(stmts))
                    return String.Join("\n",b.Statements.Skip(i).Take(stmts.Length).Select(s=>s.ToString()));
        throw new Exception("statement order: "+n);
    }
    public static void Finish(){
        Check(cores==1 && owners==1 && fields==2 && facades==2 && methods.Count==7,"incomplete inventory");
        Chunk("ResetVitalsSession","playerVitals.Clear();","vitalsSnapshotIncoming.Clear();","vitalsEquipment.Clear();","localVitalsCheckpoint.BeginFreshSnapshot();","vitalsLocalState.selfEquipScratch.Clear();","vitalsLocalState.selfEquipIds.Clear();","vitalsLocalState.selfEquipCachedText=\"\";","localVitalsCheckpoint.ResetSessionRevision();","vitalsLocalState.vitalsReportPage=vitalsLocalState.vitalsSnapshotPage=0;");
        Chunk("BeginHostContinuation","coopLifeReplication.BeginHostContinuation();","localVitalsCheckpoint.BeginHostContinuation();","statsRevision=1;","connectionState.SetLinkWithError(LinkState.Listening,\"\");");
        Chunk("RestoreCheckpointPlayer","WriteVitalsRecord(vitals,0,saved.slot,saved.vitals);","localVitalsCheckpoint.InstallCheckpointSnapshot(ReadVitalsRecord(vitals,0));","localVitals.equipText=saved.vitals.equipText;","player.DeathsThisRun=saved.vitals.deaths;");
        Chunk("PublishClientJournalInstallation","nextHitSequence=restore.snapshot.hitSequence;","localVitalsCheckpoint.InstallCheckpointSnapshot(restore.vitals);","restore.player.DeathsThisRun=localVitals.deaths;","RestoreActiveItemOrdinal(restore.snapshot.activeItemUseOrdinal);");
    }
}
'@
foreach ($f in $files) {
    [W804Audit]::Scan([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/'), [IO.File]::ReadAllText($f.FullName))
}
[W804Audit]::Finish()
$negative=0
foreach($case in @(
    @('this.localVitals = x;', 'external write:'),
    @('++(p.vitalsRevision);', 'external write:'),
    @('M(out (p.localVitals));', 'ref/out:'),
    @('M(ref vitalsRevision);', 'ref/out:')
)) {
    try { [W804Audit]::Scan('negative.cs',"class Bad { void F() { $($case[0]) } }") }
    catch { if(!$_.Exception.ToString().Contains($case[1])){throw};$negative++ }
}
if($negative -ne 4) { throw 'missed negative control' }

# Bodies below come from the production AST. Game, wire decode and unrelated service boundaries are fixtures.
$model = @'
using System;
using System.Collections.Generic;
public class W804Projection {
'@ + [string]::Join([char]10,[W804Audit]::Model) + [char]10
foreach($name in 'AcceptPlayerVitals','ResetVitalsSession','VitalsReportForTest','VitalsStatusReportForTest'){ $model += [W804Audit]::Method($name) + [char]10 }
$model += 'void StartHost(){' + [W804Audit]::Chunk('BeginHostContinuation', [string[]]@('localVitalsCheckpoint.BeginHostContinuation();','statsRevision=1;')) + '}' + [char]10
$model += 'void InstallHost(byte[] vitals, Saved saved, Player player){' + [W804Audit]::Chunk('RestoreCheckpointPlayer', [string[]]@('localVitalsCheckpoint.InstallCheckpointSnapshot(ReadVitalsRecord(vitals,0));','localVitals.equipText=saved.vitals.equipText;','player.DeathsThisRun=saved.vitals.deaths;')) + '}' + [char]10
$model += 'void InstallClient(Saved restore){' + [W804Audit]::Chunk('PublishClientJournalInstallation',[string[]]@('localVitalsCheckpoint.InstallCheckpointSnapshot(restore.vitals);','restore.player.DeathsThisRun=localVitals.deaths;')) + '}' + [char]10
$model += @'
    struct Vector2 { public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;} public static Vector2 zero {get{return new Vector2();}} }
    static class VitalsEquipmentWire { public class Page{} }
    static class Time { public const float unscaledTime=10f; }
    class Player {public int DeathsThisRun;}
    class Saved {public PlayerVitals vitals; public Player player=new Player();}
    PlayerVitals decoded;
    PlayerVitals ReadVitalsRecord(byte[] b,int start){if(b.Length!=1 || start!=0)throw new Exception("decode");return decoded;}
    class Bag {Action onClear;public Bag(Action a){onClear=a;}public void Clear(){onClear();}}
    class Slots : Dictionary<int,PlayerVitals>{public Action onClear;public new void Clear(){onClear();base.Clear();}}
    class Scratch {public Bag selfEquipScratch,selfEquipIds;public string selfEquipCachedText;public int vitalsReportPage,vitalsSnapshotPage;}
    Slots playerVitals=new Slots();
    Bag vitalsSnapshotIncoming,vitalsEquipment,pendingProjectileContacts,localProjectileContacts,curseBySlot;
    Scratch vitalsLocalState=new Scratch();
    PlayerVitals old; List<string> trace=new List<string>();
    void Saw(string s){trace.Add(s+":"+(Object.ReferenceEquals(old,localVitals)?"old":"new")+":"+vitalsRevision);}
    W804Projection(){
        playerVitals.onClear=delegate{Saw("slots");};
        vitalsSnapshotIncoming=new Bag(delegate{Saw("incoming");});vitalsEquipment=new Bag(delegate{Saw("equipment");});
        vitalsLocalState.selfEquipScratch=new Bag(delegate{Saw("scratch");});vitalsLocalState.selfEquipIds=new Bag(delegate{Saw("ids");});
        pendingProjectileContacts=new Bag(delegate{Saw("pending");});localProjectileContacts=new Bag(delegate{Saw("contacts");});
        curseBySlot=new Bag(delegate{Saw("curse");});
    }
    void ResetPlayerStatsSession(){Saw("stats");}void ResetMeterSession(){Saw("meters");}
    const int MaxPeers=3; int heroSacrificeSlot=-1,hostFloorCounter;uint statsRevision,curseRevision;
    bool hasReceivedVitals,hasPlayerArmorDropSequence,settlementFinalized;float vitalsBroadcastTimer,vitalsSendTimer;
    enum CoopRevivalKind {Ordinary,HeroSacrifice,Chest,ChestImmediate,Boss}
    class CoopLife{public int deaths;public CoopRevivalKind revival;public byte phase;}
    class Replication{public void RequestBroadcast(){}}
    Replication coopLifeReplication=new Replication();CoopLife life=new CoopLife();
    CoopLife GetCoopLife(int s){return life;} bool CoopPastDuelActive(){return false;}
    class PlayerRunStats{public uint revision;public double damageTaken;public int deaths;public string cardItemsText="";}
    PlayerRunStats stats=new PlayerRunStats();PlayerRunStats GetRunStats(int s){return stats;}
    void ApplyCardItemsText(PlayerRunStats st,string eq){st.cardItemsText=eq;}
    void RecordPersonalSlotEquipmentText(int i,string s){}void NotePlayerCurse(int i,byte b){}void NotePlayerMeters(int i,byte b){}
    void MarkStatsBroadcastDirty(){}void ObserveBossFlawlessVitals(int i,PlayerVitals p,PlayerVitals q){}
    void ObserveCoopVitals(int i,int d,bool b,Vector2? v,float t){}void ApplyHeroSacrificePause(){}void BroadcastCoopLife(){}
    bool TryCoopPosition(int s,out Vector2 p){p=new Vector2();return false;}static class Exploder{public static void DoRadialKnockback(Vector2 v,float x,float y){}}
    void CommitCoopRevival(int s,int d,int i,int f,CoopRevivalKind k){}bool LifeIsDown(byte b){return false;}
    const byte LifePhaseAlive=1,LifeReasonRecovered=1;void SetLifePhase(CoopLife l,byte b,byte r){}
    byte[] BuildVitalsReportPacket(int slot){return new byte[]{(byte)slot};}
    static int passed; static void Check(bool b,string name){if(!b)throw new Exception(name);passed++;}
    static PlayerVitals Report(uint seq,double damage,string equipment){return new PlayerVitals{sequence=seq,damageTaken=damage,equipmentComplete=true,equipText=equipment,lastPacket=1};}
    public static int Run(){
        W804Projection a=new W804Projection(), b=new W804Projection();
        Check(a.localVitals!=null && a.vitalsRevision==0 && a.localVitals.sequence==0,"defaults");
        Check(b.vitalsRevision==0 && !Object.ReferenceEquals(a.localVitals,b.localVitals),"per-instance storage");
        PlayerVitals initial=a.localVitals;
        initial.sequence=8;Check(a.localVitals.sequence==8 && b.localVitals.sequence==0,"member aliases stay live");
        a.AcceptPlayerVitals(1,Report(1,2,"A"));Check(a.vitalsRevision==1,"new report");
        a.AcceptPlayerVitals(1,Report(1,2,"A"));Check(a.vitalsRevision==1,"unchanged heartbeat");
        a.AcceptPlayerVitals(1,Report(1,2,"B"));Check(a.vitalsRevision==2,"heartbeat equipment change");
        a.AcceptPlayerVitals(1,Report(1,2,"B"));Check(a.vitalsRevision==2,"duplicate equipment");
        a.AcceptPlayerVitals(1,Report(0,2,"C"));a.AcceptPlayerVitals(1,Report(2,1,"C"));a.AcceptPlayerVitals(1,null);
        Check(a.vitalsRevision==2,"stale/regression/null unchanged");
        a.AcceptPlayerVitals(1,Report(2,3,"C"));Check(a.vitalsRevision==3 && b.vitalsRevision==0,"advance/isolation");
        a.settlementFinalized=true;a.AcceptPlayerVitals(1,Report(3,4,"D"));Check(a.vitalsRevision==3,"finalized rejects");
        a.old=initial; a.vitalsLocalState.selfEquipCachedText="old";a.vitalsLocalState.vitalsReportPage=3;a.vitalsLocalState.vitalsSnapshotPage=2;
        a.ResetVitalsSession();
        Check(String.Join(",",a.trace)=="slots:old:3,incoming:old:3,equipment:old:3,scratch:new:3,ids:new:3,pending:new:0,contacts:new:0,curse:new:0,stats:new:0,meters:new:0","reset observable order");
        Check(a.vitalsRevision==0 && a.localVitals.sequence==0 && !Object.ReferenceEquals(initial,a.localVitals) && a.playerVitals.Count==0,"session drops old reference");
        Check(a.vitalsLocalState.selfEquipCachedText=="" && a.vitalsLocalState.vitalsReportPage==0 && a.vitalsLocalState.vitalsSnapshotPage==0,"session equipment/page reset");
        a.localVitalsCheckpoint.RecordAcceptedChange();a.localVitalsCheckpoint.RecordAcceptedChange();
        PlayerVitals preHost=a.localVitals; a.StartHost();Check(a.vitalsRevision==1 && a.statsRevision==1 && Object.ReferenceEquals(preHost,a.localVitals),"continuation restarts at one");
        Saved s=new Saved{vitals=new PlayerVitals{deaths=6,equipText="host"}};a.decoded=new PlayerVitals{sequence=7,deaths=6};a.InstallHost(new byte[1],s,s.player);
        Check(Object.ReferenceEquals(a.localVitals,a.decoded) && !Object.ReferenceEquals(a.localVitals,s.vitals) && a.localVitals.equipText=="host" && s.player.DeathsThisRun==6 && a.vitalsRevision==1,"host uses decoded snapshot");
        Saved j=new Saved{vitals=new PlayerVitals{deaths=4,health=2}};a.InstallClient(j);Check(Object.ReferenceEquals(a.localVitals,j.vitals) && j.player.DeathsThisRun==4 && a.vitalsRevision==1,"journal adopts exact instance");
        j.vitals.health=9;Check(a.localVitals.health==9 && b.localVitals.health==0,"journal alias remains live");
        a.VitalsReportForTest(1,3,2,4,1,12);PlayerVitals probe=a.localVitals;
        Check(!Object.ReferenceEquals(j.vitals,probe) && probe.sequence==12 && probe.curse==3 && probe.statusBits==0 && a.vitalsRevision==1,"report probe fresh");
        a.VitalsStatusReportForTest(2,4,5,3,6,2,13);
        Check(!Object.ReferenceEquals(probe,a.localVitals) && a.localVitals.statusBits==5 && a.localVitals.sequence==13 && a.vitalsRevision==1,"status probe fresh");
        return passed;
    }
}
'@
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
$count=[W804Projection]::Run()
Write-Output ("PASS #2716: sources={0}; fields=2; readonlyFacades=2; externalWrites=0; refOut=0; mutableCollectionEscapes=0; externalReaderFiles={1}; negatives={2}; CSharp5 runtime={3}" -f $files.Count,[W804Audit]::Readers.Count,$negative,$count)
