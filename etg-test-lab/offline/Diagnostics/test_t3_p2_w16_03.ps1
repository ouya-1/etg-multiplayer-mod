#requires -Version 7.0
# #2796: only reads product source and compiles the projected code in memory.
$ErrorActionPreference='Stop'
$src=Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$libs=@('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach($lib in $libs){Add-Type -Path $lib}
Add-Type -ReferencedAssemblies ($libs+@('System.Runtime','System.Collections','System.Collections.Immutable','System.Linq')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W162796Audit {
    const string Raw="pendingTeleporterJournalPosition", Core="DeferredTeleporterJournalPositionCore";
    public static string Eye,Receipt,Rat,Journal,PositionPolicy,PositionAdapter;
    public static int Stored,Facade,Writes,Sites;
    static void Need(bool b,string s){if(!b)throw new Exception(s);}
    static string Flat(SyntaxNode n){return string.Concat(n.DescendantTokens().Select(t=>t.Text));}
    public static void Scan(string file,string source){
        var tree=CSharpSyntaxTree.ParseText(source,new CSharpParseOptions(LanguageVersion.CSharp5),file);
        var root=tree.GetRoot();
        foreach(var t in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!t.ToString().Contains(Raw),"disabled target reference in "+file);
        foreach(var t in root.DescendantTokens().Where(t=>t.ValueText==Raw && t.IsKind(SyntaxKind.IdentifierToken))){
            var n=t.Parent; var cl=n.Ancestors().OfType<ClassDeclarationSyntax>().First();
            bool owned=file=="EtgMultiplayerTeleporterEye.cs" && cl.Identifier.ValueText==Core;
            var v=n as VariableDeclaratorSyntax;
            if(v!=null){var f=v.Parent.Parent as FieldDeclarationSyntax;Need(owned && f!=null && f.Modifiers.ToString()=="private" && f.Declaration.Type.ToString()=="ClientJournalRestore","storage");Stored++;continue;}
            var p=n as PropertyDeclarationSyntax;
            if(p!=null){Need(cl.Identifier.ValueText=="EtgMultiplayerPlugin" && Flat(p)=="privateTeleporterPositionTicket"+Raw+"{get{returndeferredTeleporterPosition.Snapshot;}}","facade");Facade++;continue;}
            var ma=n.Parent as MemberAccessExpressionSyntax;if(ma!=null && ma.Name==n)n=ma;
            while(n.Parent is ParenthesizedExpressionSyntax)n=n.Parent;
            var arg=n.Parent as ArgumentSyntax;
            Need(!(arg!=null && arg.RefKindKeyword.RawKind!=0 || n.Parent is RefExpressionSyntax || n.Parent.IsKind(SyntaxKind.AddressOfExpression)),"ref/out escape");
            var a=n.Parent as AssignmentExpressionSyntax;
            if((a!=null && a.Left==n)||n.Parent is PostfixUnaryExpressionSyntax || n.Parent.IsKind(SyntaxKind.PreIncrementExpression)||n.Parent.IsKind(SyntaxKind.PreDecrementExpression)){
                Need(owned,"external write");Writes++;
            }
        }
        if(!new[]{"EtgMultiplayerTeleporterEye.cs","EtgMultiplayerRecoveryCommit.cs","EtgMultiplayerModSessionFloorBridge.cs","EtgMultiplayerGunSoulRecovery.cs","EtgMultiplayerReconnect.cs","EtgMultiplayerDrillRooms.cs","EtgMultiplayerRatTrapdoor.cs","EtgMultiplayerRecoveryJournal.cs","EtgMultiplayerRecoveryCompletion.cs"}.Contains(file))return;
        Need(!tree.GetDiagnostics().Any(d=>d.Severity==DiagnosticSeverity.Error),"C#5 syntax "+file);
        if(file=="EtgMultiplayerRecoveryJournal.cs"){
            var policy=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="ClientJournalCodecPolicy");
            Need(policy.Parent is NamespaceDeclarationSyntax && policy.Modifiers.ToString()=="internal static","standalone journal policy");
            var wire=policy.Members.OfType<InterfaceDeclarationSyntax>().Single(i=>i.Identifier.ValueText=="IWire");
            var position=wire.Members.OfType<PropertyDeclarationSyntax>().Single(p=>p.Identifier.ValueText=="position");
            Need(Flat(position)=="Vector2position{get;set;}","journal wire position");
            var codecMethods=policy.Members.OfType<MethodDeclarationSyntax>();
            Need(Flat(codecMethods.Single(m=>m.Identifier.ValueText=="Encode")).Contains("writer.Write(journal.position.x);writer.Write(journal.position.y);") &&
                Flat(codecMethods.Single(m=>m.Identifier.ValueText=="Decode")).Contains("journal.position=newVector2(reader.ReadSingle(),reader.ReadSingle());"),"journal position encoding");
            PositionPolicy=policy.WithMembers(SyntaxFactory.SingletonList<MemberDeclarationSyntax>(
                wire.WithMembers(SyntaxFactory.SingletonList<MemberDeclarationSyntax>(position)))).ToString();
            return;
        }
        if(file=="EtgMultiplayerRecoveryCommit.cs"){
            var phases=root.DescendantNodes().OfType<MethodDeclarationSyntax>();
            Need(Flat(phases.Single(m=>m.Identifier.ValueText=="Publish")).Contains("restore.completed=true;host.NotifyInstalled(restore);"),"must publish only after complete");
            var trx=phases.Single(m=>m.Identifier.ValueText=="Restore");
            Need(Flat(trx).Contains("host.CancelPosition();restore=Capture(host,journal,player);") && trx.DescendantNodes().OfType<TryStatementSyntax>().Any(s=>s.Finally!=null && Flat(s.Finally).Contains("Guard.Clear();")),"capture/cancel/finally");Sites+=2;
            return;
        }
        var plugin=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="EtgMultiplayerPlugin");
        var methods=plugin.Members.OfType<MethodDeclarationSyntax>().ToArray();
        if(file=="EtgMultiplayerTeleporterEye.cs"){
            Eye=string.Join("\n",plugin.Members.Where(m=>!(m is MethodDeclarationSyntax) || new[]{"TickTeleporterJournalPosition","RestoreTeleporterJournalPosition"}.Contains(((MethodDeclarationSyntax)m).Identifier.ValueText)).Select(m=>m.ToFullString()));
        }
        if(file=="EtgMultiplayerModSessionFloorBridge.cs"){
            var c=plugin.Members.OfType<ClassDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="ClientJournalRestore");
            Receipt=string.Join("\n",c.Members.Where(m=>m is ConstructorDeclarationSyntax || m is FieldDeclarationSyntax && ((FieldDeclarationSyntax)m).Declaration.Variables.Any(v=>v.Identifier.ValueText=="teleporterTicket")).Select(m=>m.ToFullString()));
            var port=plugin.Members.OfType<StructDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="RecoveryCommitPort");
            var ports=port.Members.OfType<MethodDeclarationSyntax>();
            Need(Flat(ports.Single(m=>m.Identifier.ValueText=="CancelPosition").Body)=="{plugin.deferredTeleporterPosition.Cancel();}" &&
                Flat(ports.Single(m=>m.Identifier.ValueText=="NotifyInstalled").Body.Statements.First())=="plugin.deferredTeleporterPosition.DeferCompleted(restore);" &&
                Flat(methods.Single(m=>m.Identifier.ValueText=="RestoreClientJournalTransaction").Body)=="{clientJournalRestores.Restore(newRecoveryCommitPort(this),journal);}","position commit bridges");
        }
        if(file=="EtgMultiplayerGunSoulRecovery.cs" || file=="EtgMultiplayerReconnect.cs"){
            string next=file=="EtgMultiplayerReconnect.cs"?"player.transform.position=newVector3(":"player.transform.position=revival.position;";
            Need(methods.Any(m=>Flat(m).Contains("deferredTeleporterPosition.Cancel();"+next)),"cancel before position "+file);Sites++;
        }
        if(file=="EtgMultiplayerDrillRooms.cs"){
            var clear=methods.Single(m=>m.Identifier.ValueText=="ClearDrillRooms");
            Need(Flat(clear.Body.Statements.First())=="deferredTeleporterPosition.Cancel();" && methods.Any(m=>Flat(m).Contains("StartCoroutine(RestoreTeleporterJournalPosition(restore))")),"drill cleanup/replay");Sites++;
        }
        if(file=="EtgMultiplayerRatTrapdoor.cs")Rat=methods.Single(m=>m.Identifier.ValueText=="RatTrapdoorClusterPostfix").ToFullString();
        if(file=="EtgMultiplayerRecoveryCompletion.cs"){
            var journal=plugin.Members.OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="ClientRecoveryJournal");
            Need(journal.BaseList.Types.Single().Type.ToString()=="ClientJournalCodecPolicy.IWire","journal DTO policy binding");
            PositionAdapter=journal.Members.OfType<PropertyDeclarationSyntax>().Single(p=>p.Identifier.ValueText=="position" &&
                p.ExplicitInterfaceSpecifier.Name.ToString()=="ClientJournalCodecPolicy.IWire").ToString();
            Need(Flat(methods.Single(m=>m.Identifier.ValueText=="EncodeClientJournal").Body)=="{returnClientJournalCodecPolicy.Encode(journal,MaxRecoveryBytes,newClientJournalCodecPort());}" &&
                Flat(methods.Single(m=>m.Identifier.ValueText=="DecodeClientJournal").Body)=="{returnClientJournalCodecPolicy.Decode<ClientRecoveryJournal>(payload,MaxRecoveryBytes,newClientJournalCodecPort());}","journal codec forwarding");
            Journal=methods.Single(m=>m.Identifier.ValueText=="CaptureClientJournal").DescendantNodes().OfType<IfStatementSyntax>().Single(s=>Flat(s.Condition)==Raw+"!=null").ToFullString();
        }
    }
}
'@
$files=@(Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs')
foreach($f in $files){[W162796Audit]::Scan($f.Name,[IO.File]::ReadAllText($f.FullName))}
if([W162796Audit]::Stored -ne 1 -or [W162796Audit]::Facade -ne 1 -or [W162796Audit]::Writes -ne 2 -or [W162796Audit]::Sites -ne 5){throw 'storage, writers or integration count'}
$badCount=0
foreach($bad in @('p.pendingTeleporterJournalPosition=null;','F(ref p.pendingTeleporterJournalPosition);','F(out p.pendingTeleporterJournalPosition);')){
 try{[W162796Audit]::Scan('control.cs','class Broken {void X(){'+$bad+'}}')}catch{if($_.Exception.ToString() -notmatch 'external write|ref/out escape'){throw};$badCount++;continue};throw "accepted $bad"
}
$body=@'
using System;
using System.Collections;
using System.Collections.Generic;
using Vector2 = EtgMultiplayerPlugin.Vector2;
POSITION_POLICY
public class EtgMultiplayerPlugin {
    CORE
    static EtgMultiplayerPlugin Instance;
    object ratTrapdoorReplay=new object(); bool sessionStarted=true; uint sessionEpoch=1; int myFloor=1;
    IEnumerator routine; void StartCoroutine(IEnumerator r){routine=r;}
    public struct Vector2 {public int x; public Vector2(int n){x=n;} public Vector2 XY(){return this;}
        public IntVector2 ToIntVector2(VectorConversions v){return new IntVector2{x=x};}
        public static bool operator ==(Vector2 a,Vector2 b){return a.x==b.x;}public static bool operator !=(Vector2 a,Vector2 b){return a.x!=b.x;}
        public override bool Equals(object obj){return obj is Vector2 && this==(Vector2)obj;}public override int GetHashCode(){return x;}}
    public struct IntVector2{public int x;}public enum VectorConversions{Floor}public enum CellType{FLOOR}
    public class RoomHandler{}public class Cell{public CellType type;public RoomHandler parentRoom=new RoomHandler();}
    public class DungeonData{public Cell cell=new Cell();public bool CheckInBoundsAndValid(IntVector2 v){return v.x==9;}public Cell this[IntVector2 i]{get{return cell;}}}
    public class Dungeon{public DungeonData data=new DungeonData();}class GameManager{public static GameManager Instance;public Dungeon Dungeon=new Dungeon();public Player PrimaryPlayer=new Player();}
    class Transform{public Vector2 position=new Vector2(3);}class Player{public Transform transform=new Transform();public Action<Vector2> warp;public void WarpToPoint(Vector2 v,bool a,bool b){Check(!a&&b,"warp flags");warp(v);}}
    class WaitForSeconds{public float delay;public WaitForSeconds(float d){delay=d;}}
    class ClientRecoveryJournal : ClientJournalCodecPolicy.IWire { POSITION_ADAPTER
        public Vector2 position;public readonly List<int> drops=new List<int>();}
    class ClientJournalRestore{RECEIPT
        public ClientRecoveryJournal snapshot;public uint epoch;public int floor;public object data;public Player player;public Vector2 positionBeforeRoomReplay;public bool completed,positionPending;
        public readonly List<int> drops=new List<int>();}
    RAT
    Vector2 JournalPosition(){var journal=new ClientRecoveryJournal();JOURNAL
        Check(((ClientJournalCodecPolicy.IWire)journal).position==journal.position,"codec sees capture position");return journal.position;}
    string log=""; void PersistClientRecovery(){Check(log=="W"&&pendingTeleporterJournalPosition==null,"persist after warp");log+="P";}
    static int checks;static void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
    ClientJournalRestore Make(){var gm=GameManager.Instance;return new ClientJournalRestore{completed=true,positionPending=true,epoch=1,floor=1,data=gm.Dungeon.data,player=gm.PrimaryPlayer,positionBeforeRoomReplay=new Vector2(3),snapshot=new ClientRecoveryJournal{position=new Vector2(9)}};}
    IEnumerator BeginRat(){var gm=GameManager.Instance;RatTrapdoorClusterPostfix(gm.Dungeon,new List<RoomHandler>{gm.Dungeon.data.cell.parentRoom});Check(routine!=null&&routine.MoveNext()&&((WaitForSeconds)routine.Current).delay==0.25f,"actual rat callback/0.25f");return routine;}
    public static int Run(){
        for(int invalid=0;invalid<=10;invalid++){
            var gm=GameManager.Instance=new GameManager();var p=Instance=new EtgMultiplayerPlugin();var q=new EtgMultiplayerPlugin();var a=p.Make();var b=p.Make();
            Check(p.pendingTeleporterJournalPosition==null&&q.pendingTeleporterJournalPosition==null,"default");
            a.completed=false;p.deferredTeleporterPosition.DeferCompleted(a);Check(p.pendingTeleporterJournalPosition==null,"completion");
            a.completed=true;a.positionPending=false;p.deferredTeleporterPosition.DeferCompleted(a);Check(p.pendingTeleporterJournalPosition==null,"pending flag");
            a.positionPending=true;p.deferredTeleporterPosition.DeferCompleted(a);Check(q.pendingTeleporterJournalPosition==null&&p.pendingTeleporterJournalPosition.Matches(a)&&!p.pendingTeleporterJournalPosition.Matches(b),"reference not values");
            Check(p.JournalPosition().x==9,"actual recovery journal consumer");
            ClientJournalRestore copy=p.pendingTeleporterJournalPosition;Check(!ReferenceEquals(copy,a)&&!ReferenceEquals(copy.snapshot,a.snapshot)&&!ReferenceEquals(copy.drops,a.drops),"detached compatibility");
            copy.snapshot.position=new Vector2(44);copy.drops.Add(3);copy.snapshot.drops.Add(4);Check(a.drops.Count==0&&a.snapshot.drops.Count==0&&p.JournalPosition().x==9,"no alias");
            ((ClientJournalCodecPolicy.IWire)copy.snapshot).position=new Vector2(55);
            Check(copy.snapshot.position.x==55 && p.JournalPosition().x==9,"wire setter writes only detached DTO");
            var e=p.BeginRat();Check(p.log==""&&p.pendingTeleporterJournalPosition!=null,"pending until wake");gm.PrimaryPlayer.warp=delegate(Vector2 v){Check(v.x==9&&p.pendingTeleporterJournalPosition==null,"clear before warp");p.log+="W";};
            switch(invalid){case 1:p.sessionStarted=false;break;case 2:p.sessionEpoch++;break;case 3:p.myFloor++;break;case 4:GameManager.Instance=null;break;case 5:gm.Dungeon=null;break;case 6:gm.Dungeon.data=new DungeonData();break;case 7:gm.PrimaryPlayer=new Player();break;case 8:a.player=null;gm.PrimaryPlayer=null;break;case 9:gm.PrimaryPlayer.transform.position=new Vector2(4);break;case 10:p.deferredTeleporterPosition.Cancel();p.deferredTeleporterPosition.DeferCompleted(b);break;}
            Check(!e.MoveNext(),"coroutine done");Check(p.log==(invalid==0?"WP":""),"post-wake validation "+invalid);
            Check((p.pendingTeleporterJournalPosition!=null)==(invalid==10),"stale receipt preserves newer record");
            if(invalid==10){Check(p.pendingTeleporterJournalPosition.Matches(b),"same coordinates different record");p.deferredTeleporterPosition.Cancel();Check(p.pendingTeleporterJournalPosition==null,"cancel");}
        }return checks;
    }
}
'@
$body=$body.Replace('CORE',[W162796Audit]::Eye).Replace('RECEIPT',[W162796Audit]::Receipt).Replace('RAT',[W162796Audit]::Rat).Replace('JOURNAL',[W162796Audit]::Journal).Replace('POSITION_POLICY',[W162796Audit]::PositionPolicy).Replace('POSITION_ADAPTER',[W162796Audit]::PositionAdapter)
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $body
$n=[EtgMultiplayerPlugin]::Run()
Write-Output "PASS #2796 C#5 in-memory: files=$($files.Count) privateStorage=1 facade=1 coreWrites=2 externalWrites=0 refOut=0 integrationSites=5 negative=$badCount runtimeChecks=$n (RatTrapdoor/RecoveryJournal; detached snapshot; no Unity)."
