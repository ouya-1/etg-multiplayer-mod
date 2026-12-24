#requires -Version 7.0
# #2721: no game, fixtures on disk, or product instrumentation.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$paths = @([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) +
    @([Microsoft.CodeAnalysis.SyntaxNode].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@($paths | Sort-Object -Unique | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) })
function Compile-InMemory([string[]]$Sources) {
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@($Sources | ForEach-Object { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($_, $parse) })
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W809_' + [guid]::NewGuid().ToString('N'), $trees, $refs, $options)
    $stream = [IO.MemoryStream]::new()
    try {
        $result = $comp.Emit($stream)
        if (!$result.Success) { throw ($result.Diagnostics -join [Environment]::NewLine) }
        [Reflection.Assembly]::Load($stream.ToArray())
    } finally { $stream.Dispose() }
}
$auditor = Compile-InMemory @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W809Audit {
    const string Core="TableEffectSourceScopeCore", Owner="tableEffectSources";
    static readonly CSharpParseOptions Options=new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Need(bool ok,string msg){if(!ok)throw new InvalidOperationException(msg);}
    static bool Raw(SyntaxToken t){return t.IsKind(SyntaxKind.IdentifierToken)&&(t.ValueText=="tableChainOrigin"||t.ValueText=="tableRageSource");}
    static string Tokens(SyntaxNode n){return String.Concat(n.DescendantTokens().Select(t=>t.Text));}
    static bool WriteOrAlias(ExpressionSyntax value){
        while(value.Parent is ParenthesizedExpressionSyntax)value=(ExpressionSyntax)value.Parent;
        var p=value.Parent;var a=p as AssignmentExpressionSyntax;var arg=p as ArgumentSyntax;
        return (a!=null&&a.Left==value)||(arg!=null&&arg.RefKindKeyword.RawKind!=0)||p is MakeRefExpressionSyntax||p is RefExpressionSyntax||
            p.IsKind(SyntaxKind.AddressOfExpression)||p.IsKind(SyntaxKind.PreIncrementExpression)||p.IsKind(SyntaxKind.PreDecrementExpression)||
            p.IsKind(SyntaxKind.PostIncrementExpression)||p.IsKind(SyntaxKind.PostDecrementExpression);
    }
    static void Boundary(SyntaxNode root,ClassDeclarationSyntax core,FieldDeclarationSyntax owner,string path){
        // There are no external readers to keep: reject *every* raw identifier outside the core,
        // including qualified fields, subfield writes, by-ref arguments, and inactive branches.
        foreach(var d in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!SyntaxFactory.ParseTokens(d.ToString()).Any(t=>Raw(t)||t.ValueText==Owner),"conditional raw-field/owner: "+path);
        foreach(var t in root.DescendantTokens().Where(t=>Raw(t)||t.ValueText==Owner)){
            string where=path+":"+(t.GetLocation().GetLineSpan().StartLinePosition.Line+1)+" "+t.ValueText;
            if(Raw(t)){
                var type=t.Parent.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
                Need(core!=null&&type!=null&&type.Span==core.Span,"external raw-field: "+where);
                Need(!t.Parent.AncestorsAndSelf().Any(n=>n is MakeRefExpressionSyntax||n is RefExpressionSyntax||
                    n.IsKind(SyntaxKind.AddressOfExpression)||(n is ArgumentSyntax&&((ArgumentSyntax)n).RefKindKeyword.RawKind!=0)),"field reference escape: "+where);
            }else{
                if(owner!=null&&owner.Span.Contains(t.Span))continue;
                var id=t.Parent as IdentifierNameSyntax;
                Need(id!=null,"owner escape: "+where);
                var member=id.Parent as MemberAccessExpressionSyntax;
                ExpressionSyntax receiver=member!=null&&member.Name==id?(ExpressionSyntax)member:id;
                var access=receiver.Parent as MemberAccessExpressionSyntax;
                Need(access!=null&&access.Expression==receiver,"owner escape: "+where);
                var call=access.Parent as InvocationExpressionSyntax;
                string name=access.Name.Identifier.ValueText;
                if(name=="ChainOrigin"||name=="ItemSource")Need(!WriteOrAlias(access),"observation write/ref: "+where);
                else Need(call!=null&&call.Expression==access&&new[]{"EnterChain","LeaveChain","EnterItemEffect","LeaveItemEffect","ClearEnvironment"}.Contains(name),"owner member escape: "+where);
            }
        }
    }
    static void Reject(string text,string reason){
        try { Boundary(CSharpSyntaxTree.ParseText(text,Options).GetRoot(),null,null,"negative"); }
        catch(InvalidOperationException e){if(e.Message.IndexOf(reason,StringComparison.Ordinal)<0)throw;return;}
        throw new InvalidOperationException("missed negative: "+reason);
    }
    public static string[] Project(string src){
        var names=new[]{"Gameplay/ItemsAndOther/Items/EtgMultiplayerTableRage.cs","World/EtgMultiplayerEnvMechanisms.cs","World/EtgMultiplayerEnvironment.cs"};
        var full=names.Select(n=>Path.GetFullPath(Path.Combine(src,n))).ToArray();
        string table=null,trap=null,clear=null,flips="";int writes=0,fileCount=0;bool environmentResetSeen=false;
        foreach(var path in Directory.EnumerateFiles(src,"*.cs",SearchOption.AllDirectories)){
            fileCount++;var code=File.ReadAllText(path);var tree=CSharpSyntaxTree.ParseText(code,Options,path);var root=tree.GetRoot();
            ClassDeclarationSyntax core=null;FieldDeclarationSyntax owner=null;
            if(code.Contains("FlippableCover"))
                foreach(var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>()){
                    switch(method.Identifier.ValueText){
                        case "ApplyEnvironmentFlipRequest":case "IsRemoteBlankTable":case "TryApplyTableFlip":
                            flips+=method.ToString()+"\n";break;
                    }
                }
            int index=Array.IndexOf(full,path);
            if(index>=0){
                var error=tree.GetDiagnostics().FirstOrDefault(d=>d.Severity==DiagnosticSeverity.Error);Need(error==null,"target syntax: "+error);
                var plugin=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="EtgMultiplayerPlugin");
                if(index==0){
                    table=code; core=plugin.Members.OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText==Core);
                    Need(core.Modifiers.Any(SyntaxKind.PrivateKeyword)&&core.Modifiers.Any(SyntaxKind.SealedKeyword),"core access");
                    owner=plugin.Members.OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText==Owner));
                    Need(Tokens(owner)=="privatereadonly"+Core+Owner+"=new"+Core+"();","per-instance owner");
                    var fields=core.Members.OfType<FieldDeclarationSyntax>().Select(Tokens).ToArray();
                    Need(fields.Length==2&&fields.Contains("privateTableFlipOrigin?tableChainOrigin;")&&fields.Contains("privateFlippableCovertableRageSource;"),"private instance fields");
                    var props=core.Members.OfType<PropertyDeclarationSyntax>().ToArray();
                    Need(props.Length==2&&props.All(p=>p.AccessorList!=null&&p.AccessorList.Accessors.Count==1&&p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration))
                        &&props.All(p=>p.Type.ToString()=="FlippableCover"||p.Type.ToString()=="TableFlipOrigin?"),"only read-only, non-collection observations");
                    var methods=core.Members.OfType<MethodDeclarationSyntax>().ToArray();
                    Need(core.Members.Count==fields.Length+props.Length+methods.Length&&methods.All(m=>
                        new[]{"void","TableRageScopeState","TableFlipOrigin?"}.Contains(m.ReturnType.ToString())&&m.ParameterList.Parameters.All(p=>p.Modifiers.Count==0)),"unexpected escape surface");
                    writes=core.DescendantNodes().OfType<AssignmentExpressionSyntax>().Count(a=>a.Left.DescendantTokens().Any(Raw));
                    clear=methods.Single(m=>m.Identifier.ValueText=="ClearEnvironment").ToString();
                }else if(index==1){
                    trap=plugin.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText=="ApplyClientTableTechTrapPrefix").ToString();
                }else{
                    var m=plugin.Members.OfType<MethodDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="ClearEnvironmentState");
                    var stmts=m.Body.Statements.Select(Tokens).ToArray();string reset=Owner+".ClearEnvironment();";
                    int at=Array.IndexOf(stmts,reset);
                    Need(stmts.Count(x=>x==reset)==1&&at>0&&at+1<stmts.Length&&stmts[at-1]=="tableFlipOrigins.Clear();"&&
                        stmts[at+1]=="environmentState.tablePendingPushRevisions.Clear();","ClearEnvironmentState reset position");
                    environmentResetSeen=true;
                }
            }
            Boundary(root,core,owner,path);
        }
        Need(table!=null&&trap!=null&&clear!=null&&environmentResetSeen&&writes==6,"incomplete scope projection");
        Reject("class Bad {void M(){p.tableRageSource = null;}}","external raw-field");
        Reject("class Bad {void M(){++this.tableChainOrigin;}}","external raw-field");
        Reject("class Bad {void M(){F(ref p.tableRageSource);}}","external raw-field");
        Reject("class Bad {void M(){F(out tableChainOrigin);}}","external raw-field");
        Reject("#if NEVER_DEFINED\nclass Bad {void M(){p.tableChainOrigin=null;}}\n#endif","conditional raw-field");
        Reject("class Bad {object M(){return p.tableEffectSources;}}","owner escape");
        Reject("class Bad {void M(){p.tableEffectSources.ItemSource=null;}}","observation write/ref");
        Reject("class Bad {void M(){F(out p.tableEffectSources.ChainOrigin);}}","observation write/ref");
        Console.WriteLine("Roslyn src={0}, ownerRefs=1, privateFields=2, coreWrites={1}, externalWrites=0, refOut=0, mutableCollectionEscapes=0, negatives=8/8",fileCount,writes);
        return new[]{table,trap,clear,flips};
    }
}
'@
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$parts = $auditor.GetType('W809Audit')::Project($src)
# TableRage is compiled in full. Only its native dependencies are inert; the trap method and
# the reset-order observer's method below also come from the product syntax tree.
$harness = @'
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;
using UnityEngine;
using Dungeonator;
namespace HarmonyLib {
    public sealed class Harmony { public void Patch(MethodInfo original,HarmonyMethod prefix=null,HarmonyMethod finalizer=null){} }
    public sealed class HarmonyMethod {public HarmonyMethod(Type t,string name){}}
    public static class AccessTools {
        public static FieldInfo Field(Type t,string n){return t.GetField(n);}
        public static MethodInfo Method(Type t,string n){return t.GetMethod(n);}
    }
}
namespace Dungeonator {
    public interface IPlayerInteractable {}
    public sealed class RoomHandler {
        public readonly List<IPlayerInteractable> tables=new List<IPlayerInteractable>();
        public ReadOnlyCollection<IPlayerInteractable> GetRoomInteractables(){return tables.AsReadOnly();}
        public bool IsRegistered(IPlayerInteractable x){return tables.Contains(x);}
    }
    public class DungeonData {public enum Direction {NORTH=0,EAST=2,SOUTH=4,WEST=6}}
}
namespace UnityEngine {
    public struct Vector2 {
        public RoomHandler room;public float x,y;
        public Vector2(float horizontal,float vertical){x=horizontal;y=vertical;room=null;}
        public static Vector2 operator -(Vector2 left,Vector2 right){return new Vector2(left.x-right.x,left.y-right.y);}
        public float sqrMagnitude {get{return x*x+y*y;}}
        public RoomHandler GetAbsoluteRoom(){return room;}public static Vector2 zero {get{return new Vector2();}}
    }
    public static class Random {public static float value {get{return 0.5f;}}}
}
public class TestTransform {public Vector2 position;}
public class Projectile {}
public class TestBody {public Vector2 UnitBottomLeft,UnitDimensions;public T GetComponent<T>() where T:class{return null;}}
public class PlayerController {public int started,completed;}
public class GameManager {public static GameManager Instance=new GameManager();public static bool HasInstance {get{return Instance!=null;}}public PlayerController PrimaryPlayer=new PlayerController();}
public class FlippableCover : IPlayerInteractable {
    public enum FlipStyle {ANY,NO_FLIPS,ONLY_FLIPS_LEFT_RIGHT,ONLY_FLIPS_UP_DOWN}
    public int id;public bool IsFlipped,IsBroken,IsGilded; public FlipStyle flipStyle;public DungeonData.Direction DirectionFlipped;
    public PlayerController m_flipperPlayer;public TestTransform transform=new TestTransform();public TestBody specRigidbody;
    public int blanks,flips;public Action onFlip;
    public void ForceSetFlipper(PlayerController player){m_flipperPlayer=player;}
    public void ForceBlank(float radius){if(radius!=2f)throw new Exception("micro blank radius");blanks++;}
    public void Flip(DungeonData.Direction dir){
        if(onFlip!=null)onFlip();
        IsFlipped=true;DirectionFlipped=dir;flips++;
        if(m_flipperPlayer!=null)m_flipperPlayer.started++;
    }
    public void Complete(){if(m_flipperPlayer!=null)m_flipperPlayer.completed++;}
}
public class TableFlipItem {public bool TableFlocking;public PlayerController m_owner;public PlayerController Owner {get{return m_owner;}}public void HandleProjectileEffect(FlippableCover table){}}
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance;bool sessionStarted,IsClient,hosting;int mySlot,hostFloorCounter;
    uint binding;uint LocalOriginBinding(){return binding;}
    static int TableId(FlippableCover c){return c==null?0:c.id;}
    const byte ClientTableFlockingTrapAction=0xB7,ClientTableRocketTrapAction=0xB6;
    const byte EnvironmentAckUnknown=0,EnvironmentAckApplied=1,EnvironmentTableSpawn=2,EnvironmentSourceHostRequest=3;
    struct PeerHandle {} sealed class Peer {public int floor;public bool hasPos;public Vector2 netPos;public uint originBinding;}
    readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    FlippableCover requestTarget;int requests,acks;byte lastAck;
    void SendCustomEnvironmentTrapRequest(int id,Vector2 pos,byte action){requests++;}
    void SendEnvironmentAck(PeerHandle source,byte state,uint txn,int id,float f){acks++;lastAck=state;}
    bool IsCoopDown(int slot){return false;}
    object FindEnvironmentObject(int id,byte kind,Vector2 pos,byte source){return requestTarget!=null&&requestTarget.id==id?requestTarget:null;}
    static TableFlipItem ResolveTableRocketItem(){return null;}
    const int EnvironmentFlipDirectionOffset=26;
    class Replay {
        public int environmentFlipsApplied,environmentFlipRejects;public bool replayingTableFlip;
        public Replay replayQueue {get{return this;}}public FlippableCover ReplayTable;
        public void BeginTableReplay(){replayingTableFlip=true;}public void EndTableReplay(bool previous){replayingTableFlip=previous;}
        public void EnterTableReplay(FlippableCover table){ReplayTable=table;}public void RestoreTableReplay(FlippableCover previous){ReplayTable=previous;}
    }
    readonly Replay environmentState=new Replay(),worldReplayOrigin=new Replay();
    FlippableCover FindTable(int id,Vector2 position,byte source){return (FlippableCover)FindEnvironmentObject(id,EnvironmentTableSpawn,position,source);}
    byte ReplyEnvironmentTerminalState(int id,uint txn,PeerHandle source){throw new Exception("missing table");}
    void LogBoth(string text){}void EnvironmentLogThrottled(string key,string text){throw new Exception(text);}
    void MoveTableToWorldPosition(FlippableCover table,Vector2 position){table.transform.position=position;}
    void ReindexTableAfterMove(FlippableCover table){}
    /*TRAP*/
    class ResetObserver {
        string order="";
        TableFlipOrigin? tableChainOrigin {set{if(value.HasValue)throw new Exception("chain reset non-null");order+="chain";}}
        FlippableCover tableRageSource {set{if(value!=null)throw new Exception("item reset non-null");order+=">item";}}
        /*CLEAR*/
        public string Run(){ClearEnvironment();return order;}
    }
    sealed class ProbeStop : Exception {}
    static int checks;static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    static bool Origin(TableFlipOrigin? value,int slot,uint b){return value.HasValue&&value.Value.slot==slot&&value.Value.binding==b;}
    public static void VerifyFlipper(){
        var primary=GameManager.Instance.PrimaryPlayer;
        var host=new EtgMultiplayerPlugin{sessionStarted=true,hosting=true};
        host.remotePlayers[1]=new Peer{hasPos=true,originBinding=111};
        host.remotePlayers[2]=new Peer{hasPos=true,originBinding=222};
        const byte direction=(byte)DungeonData.Direction.SOUTH;
        for(byte flags=0;flags<4;flags++){
            int id=51+flags;
            var table=host.requestTarget=new FlippableCover{id=id,m_flipperPlayer=primary,specRigidbody=new TestBody()};
            var packet=new byte[40];packet[26]=direction;packet[27]=(byte)(flags&1);packet[28]=(byte)(flags>>1);
            int before=host.acks;
            Check(host.ApplyEnvironmentFlipRequest(packet,id,1,17,new PeerHandle())==EnvironmentAckApplied,"accepted remote request");
            Check(host.ApplyEnvironmentFlipRequest(packet,id,2,18,new PeerHandle())==EnvironmentAckApplied,"second player reached flipped table");
            table.Complete();
            Check(host.acks==before+2&&host.lastAck==EnvironmentAckApplied&&table.flips==1&&table.blanks==(flags&1),"idempotent flip, blank and replies");
            Check(Origin(host.tableFlipOrigins[id],flags<2?255:1,flags<2?0u:111u)&&table.DirectionFlipped==DungeonData.Direction.SOUTH,"remote source and direction");
        }
        Check(primary.started==0&&primary.completed==0,"remote flip credited the host");
        var client=new EtgMultiplayerPlugin{sessionStarted=true,IsClient=true,mySlot=1,binding=111};
        foreach(var origin in new[]{host.tableFlipOrigins[54],new TableFlipOrigin{slot=2,binding=111},
            new TableFlipOrigin{slot=1,binding=222},host.tableFlipOrigins[51]}){
            bool own=origin.slot==1&&origin.binding==111;
            int expected=primary.started+(own?1:0);
            var replica=new FlippableCover{id=51,m_flipperPlayer=own?null:primary,specRigidbody=new TestBody()};
            client.tableFlipOrigins[51]=origin;
            Check(client.TryApplyTableFlip(replica,Vector2.zero,direction)&&client.TryApplyTableFlip(replica,Vector2.zero,direction),"replay and position refresh");
            replica.Complete();
            Check(replica.flips==1&&replica.blanks==0&&primary.started==expected&&primary.completed==expected,
                "wrong replay recipient: slot="+origin.slot+" binding="+origin.binding);
        }
    }
    public static int VerifyScope(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();var x=a.tableEffectSources;var y=b.tableEffectSources;
        Check(!ReferenceEquals(x,y)&&x.ChainOrigin==null&&x.ItemSource==null&&y.ChainOrigin==null&&y.ItemSource==null,"distinct owners with null defaults");
        var primary=GameManager.Instance.PrimaryPlayer;var item=new TableFlipItem{TableFlocking=true,m_owner=primary};
        var outer=new FlippableCover{id=10,m_flipperPlayer=primary};var inner=new FlippableCover{id=20};var trapTable=new FlippableCover{id=30};
        y.EnterChain(new TableFlipOrigin{slot=3,binding=98});y.EnterItemEffect(inner);
        Check(x.ChainOrigin==null&&x.ItemSource==null,"second instance cannot seed first");
        a.binding=0x78563412u;a.sessionStarted=true;a.hosting=true;Instance=a;
        a.CaptureTableFlipOrigin(outer);a.CaptureTableFlipOrigin(inner);
        Check(Origin(a.tableFlipOrigins[outer.id],0,a.binding)&&Origin(a.tableFlipOrigins[inner.id],255,0),"native and unknown origins");
        byte[] packet=new byte[33];packet[26]=0xa5;packet[32]=0xa5;a.WriteTableFlipOrigin(packet,outer.id);
        Check(packet[26]==0xa5&&packet[27]==0&&packet[28]==0x12&&packet[29]==0x34&&packet[30]==0x56&&packet[31]==0x78&&packet[32]==0xa5,"origin bytes at 27..31");
        TableFlipOrigin? first,next,skip;
        Check(TableFlockingPrefix(item,outer,out first)&&first==null&&Origin(x.ChainOrigin,0,a.binding),"outer host flock");
        var inherited=new FlippableCover{id=40};a.CaptureTableFlipOrigin(inherited);
        Check(Origin(a.tableFlipOrigins[inherited.id],0,a.binding),"chain wins over native lookup");
        a.tableFlipOrigins[inner.id]=new TableFlipOrigin{slot=2,binding=222};
        Check(TableFlockingPrefix(item,inner,out next)&&Origin(next,0,a.binding)&&Origin(x.ChainOrigin,2,222),"nested host flock");
        TableFlockingFinalizer(next);Check(Origin(x.ChainOrigin,0,a.binding),"nested host restores enclosing origin");
        Check(TableFlockingPrefix(item,new FlippableCover{id=99},out next)&&Origin(x.ChainOrigin,255,0),"missing host origin uses sentinel");
        TableFlockingFinalizer(next);
        Check(TableFlockingPrefix(null,inner,out skip)&&Origin(skip,0,a.binding),"early guard saves enclosing origin");
        TableFlockingFinalizer(skip);a.IsClient=true;
        Check(!TableFlockingPrefix(item,inner,out skip)&&a.requests==1&&Origin(skip,0,a.binding)&&Origin(x.ChainOrigin,0,a.binding),"client forwards, does not enter chain");
        TableFlockingFinalizer(skip);a.IsClient=false;

        var room=new RoomHandler();trapTable.transform.position=new Vector2{room=room};
        var other=new FlippableCover{id=31};room.tables.Add(trapTable);room.tables.Add(other);a.requestTarget=trapTable;
        a.remotePlayers[1]=new Peer{floor=a.hostFloorCounter};a.tableFlipOrigins[trapTable.id]=new TableFlipOrigin{slot=1,binding=111};
        for(int i=0;i<2;i++){
            other.IsFlipped=false;
            bool fail=i==1,visited=false,caught=false,returned=true;int before=a.acks;
            other.onFlip=delegate{
                visited=true;Check(Origin(x.ChainOrigin,1,111),"remote origin installed during native flip");
                TableFlipOrigin? previous;
                Check(TableFlockingPrefix(item,inner,out previous)&&Origin(previous,1,111)&&Origin(x.ChainOrigin,2,222),"flock nested in remote trap");
                TableFlockingFinalizer(previous);Check(Origin(x.ChainOrigin,1,111),"inner exit restored trap origin");
                if(fail)throw new ProbeStop();
            };
            try{returned=ApplyClientTableTechTrapPrefix(a,trapTable.id,1,17,new PeerHandle(),trapTable.transform.position,ClientTableFlockingTrapAction);}
            catch(ProbeStop){caught=true;}
            Check(visited&&caught==fail&&Origin(x.ChainOrigin,0,a.binding),"real trap finally restores outer origin on success and throw");
            Check(fail?a.acks==before:(!returned&&a.acks==before+1&&a.lastAck==EnvironmentAckApplied),"trap acknowledgement/exception order");
        }
        TableFlockingFinalizer(first);Check(x.ChainOrigin==null,"outer flock restores null");

        TableRageScopeState s1,s2,skipped;
        Check(TableDoEffectPrefix(item,outer,out s1)&&s1.active&&s1.previous==null&&ReferenceEquals(x.ItemSource,outer),"outer item source");
        Check(TableRageEffectPrefix(item),"rage reads current item's origin");
        Check(!TableDoEffectPrefix(item,inner,out skipped)&&!skipped.active,"nonowner denied, no scope");
        TableRageSourceFinalizer(skipped);Check(ReferenceEquals(x.ItemSource,outer),"inactive finalizer cannot clear outer");
        x.LeaveItemEffect(new TableRageScopeState{active=false,previous=inner});Check(ReferenceEquals(x.ItemSource,outer),"inactive token cannot replace outer");
        a.tableFlipOrigins[inner.id]=a.tableFlipOrigins[outer.id];
        Check(TableDoEffectPrefix(item,inner,out s2)&&s2.active&&ReferenceEquals(s2.previous,outer)&&ReferenceEquals(x.ItemSource,inner),"nested item saves identity");
        a.tableFlipOrigins[inner.id]=new TableFlipOrigin{slot=1,binding=222};Check(!TableRageEffectPrefix(item),"inner item, not outer, selects rage owner");
        TableRageSourceFinalizer(s2);Check(ReferenceEquals(x.ItemSource,outer)&&TableRageEffectPrefix(item),"item finalizer restored outer identity");
        a.sessionStarted=false;Check(TableDoEffectPrefix(item,null,out s2)&&s2.active&&ReferenceEquals(s2.previous,outer)&&x.ItemSource==null,"entered null table remains active");
        TableRageSourceFinalizer(s2);Check(ReferenceEquals(x.ItemSource,outer),"exit from entered null table restores outer");
        TableRageSourceFinalizer(s1);Check(x.ItemSource==null,"outer item finalizer restores null");

        x.EnterChain(new TableFlipOrigin{slot=4,binding=44});x.EnterItemEffect(outer);x.ClearEnvironment();
        Check(x.ChainOrigin==null&&x.ItemSource==null&&new ResetObserver().Run()=="chain>item","real reset clears both in order");
        Check(Origin(y.ChainOrigin,3,98)&&ReferenceEquals(y.ItemSource,inner),"second instance survives first reset");
        Instance=null;Check(TableFlockingPrefix(item,outer,out skip)&&skip==null&&TableDoEffectPrefix(item,outer,out skipped)&&!skipped.active,"no plugin, no scope");
        TableFlockingFinalizer(null);TableRageSourceFinalizer(default(TableRageScopeState));
        return checks;
    }
}}
'@
$harness = $harness.Replace('/*TRAP*/',$parts[1]+$parts[3]).Replace('/*CLEAR*/',$parts[2])
$product = Compile-InMemory -Sources @($parts[0],$harness)
$checks = $product.GetType('EtgMultiplayer.EtgMultiplayerPlugin')::VerifyScope()
$product.GetType('EtgMultiplayer.EtgMultiplayerPlugin')::VerifyFlipper()
"PASS native flip ownership: remote request, retry, bystander, rebound slot, no player, own echo"
"PASS T3-P2-W8-09 #2721 | C#5 in-memory behavioral checks=$checks | flocking, client trap success/throw, item active/inactive, two instances, reset chain>item"
