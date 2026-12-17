#requires -Version 7.0
# T3-P2-W13-12 / #2784. Roslyn and the offline projection both run in memory.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../tools/test_input_index.ps1')
$files = [string[]]@(Get-EtgmSourceFile (Join-Path $PSScriptRoot '../src') | ForEach-Object FullName)
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($dll in $libs) { Add-Type -Path $dll }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W1312Audit
{
    const string Raw="localNpcGunslingTarget", Holder="npcGunslingTargetRoom", Core="NpcGunslingTargetRoomCore";
    const string Npc="EtgMultiplayerNpcGunslingChallenge.cs", Challenge="EtgMultiplayerChallengeRooms.cs", Rooms="EtgMultiplayerRooms.cs";
    public static int Writes, Reads, Negatives;
    static void Need(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    static string Flat(SyntaxNode n){return string.Concat(n.DescendantTokens().Select(t=>t.Text));}
    static SyntaxNode Parse(string text,string path){
        var root=CSharpSyntaxTree.ParseText(text,new CSharpParseOptions(LanguageVersion.CSharp5),path).GetRoot();
        var error=root.GetDiagnostics().FirstOrDefault(d=>d.Severity==DiagnosticSeverity.Error);
        Need(error==null,"C#5 parse "+path+": "+error);return root;
    }
    static bool Tracked(SyntaxToken t){return t.ValueText==Raw || t.ValueText==Holder || t.ValueText==Core;}
    static SyntaxNode FullName(IdentifierNameSyntax id){
        SyntaxNode n=id;var m=n.Parent as MemberAccessExpressionSyntax;
        if(m!=null && m.Name==id)n=m;
        while(n.Parent is ParenthesizedExpressionSyntax)n=n.Parent;
        return n;
    }
    static void Audit(SyntaxNode root,string file,List<string> sites){
        foreach(var d in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!SyntaxFactory.ParseTokens(d.ToString()).Any(Tracked),"owner use in disabled code");
        foreach(var tok in root.DescendantTokens().Where(Tracked)){
            var n=tok.Parent; var t=n.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            bool inside=file==Npc && t!=null && t.Identifier.ValueText==Core && t.Parent is ClassDeclarationSyntax &&
                ((ClassDeclarationSyntax)t.Parent).Identifier.ValueText=="EtgMultiplayerPlugin";
            var f=n.AncestorsAndSelf().OfType<FieldDeclarationSyntax>().FirstOrDefault();
            bool ownerField=file==Npc && t!=null && t.Identifier.ValueText=="EtgMultiplayerPlugin" && f!=null &&
                f.Declaration.Variables.Any(v=>v.Identifier.ValueText==Holder);
            if(tok.ValueText==Core){Need((inside && n==t) || ownerField,"unexpected core declaration or escape");continue;}
            if(tok.ValueText==Raw && n is VariableDeclaratorSyntax){Need(inside,"outside storage");continue;}
            if(tok.ValueText==Raw && n is PropertyDeclarationSyntax){
                Need(file==Npc && t!=null && t.Identifier.ValueText=="EtgMultiplayerPlugin" &&
                    Flat(n)=="privateRoomHandler"+Raw+"{get{return"+Holder+".Current;}}","writable/nondelegating facade");continue;
            }
            if(tok.ValueText==Holder && n is VariableDeclaratorSyntax){Need(ownerField,"outside holder");continue;}
            var id=n as IdentifierNameSyntax;Need(id!=null,"unexpected target declaration");
            var expression=FullName(id);var parent=expression.Parent;
            var method=n.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
            if(tok.ValueText==Raw){
                var arg=parent as ArgumentSyntax;
                if(arg!=null && arg.RefKindKeyword.RawKind!=0)throw new InvalidOperationException(arg.RefKindKeyword.ValueText+" escape");
                Need(!(parent is MakeRefExpressionSyntax || parent is RefExpressionSyntax || parent.IsKind(SyntaxKind.AddressOfExpression)),"reference escape");
                var a=parent as AssignmentExpressionSyntax;
                bool write=(a!=null && a.Left==expression) || parent.IsKind(SyntaxKind.PreIncrementExpression) || parent.IsKind(SyntaxKind.PostIncrementExpression) ||
                    parent.IsKind(SyntaxKind.PreDecrementExpression) || parent.IsKind(SyntaxKind.PostDecrementExpression);
                if(write){
                    Need(inside,"external write");Need(method!=null && (method.Identifier.ValueText=="ObserveNetworkEntry" || method.Identifier.ValueText=="Clear"),"unexpected core writer");
                    if(sites!=null)Writes++;
                }else if(!inside && sites!=null)Reads++;
                continue;
            }
            var access=parent as MemberAccessExpressionSyntax;Need(access!=null && access.Expression==expression,"holder escape");
            var op=access.Name.Identifier.ValueText;var invoke=access.Parent as InvocationExpressionSyntax;
            if(op=="Current")Need(n.Ancestors().OfType<PropertyDeclarationSyntax>().Any(p=>p.Identifier.ValueText==Raw),"unexpected current read");
            else{
                Need(invoke!=null && invoke.Expression==access && method!=null && t!=null && t.Identifier.ValueText=="EtgMultiplayerPlugin","unexpected holder use");
                if(sites!=null)sites.Add(file+":"+method.Identifier.ValueText+"/"+op);
            }
        }
    }
    static MethodDeclarationSyntax Method(ClassDeclarationSyntax c,string name){return c.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText==name);}
    static FieldDeclarationSyntax Field(ClassDeclarationSyntax c,string name){return c.Members.OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText==name));}
    public static Dictionary<string,string> Project(string[] files){
        var classes=new Dictionary<string,ClassDeclarationSyntax>();var sites=new List<string>();
        foreach(string path in files){
            string file=Path.GetFileName(path);var root=Parse(File.ReadAllText(path),path);
            try{Audit(root,file,sites);}catch(InvalidOperationException e){throw new Exception(path+": "+e.Message,e);}
            if(file==Npc || file==Challenge || file==Rooms)classes.Add(file,root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="EtgMultiplayerPlugin"));
            if(file=="EtgMultiplayerChallengeRoomWire.cs" || file=="EtgMultiplayerProtocol.cs"){
                string name=file=="EtgMultiplayerProtocol.cs"?"WireProtocol":"ChallengeRoomWire";
                classes.Add(name,root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText==name));
            }
        }
        var expected=new[]{Npc+":NpcGunslingChallengeEntered/ObserveNetworkEntry",Npc+":ClearGunslingNpcCache/Clear",
            Challenge+":TickActiveNetworkChallengeRooms/RetireIfRoomCleared",Rooms+":ClearNetworkRooms/Clear"};
        Need(sites.OrderBy(s=>s).SequenceEqual(expected.OrderBy(s=>s)) && Writes==2,"command routes or private writers changed: "+string.Join(", ",sites));
        var plugin=classes[Npc];var core=plugin.Members.OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText==Core);
        var holder=plugin.Members.OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText==Holder));
        var facade=plugin.Members.OfType<PropertyDeclarationSyntax>().Single(p=>p.Identifier.ValueText==Raw);
        var field=core.Members.OfType<FieldDeclarationSyntax>().Single();var current=core.Members.OfType<PropertyDeclarationSyntax>().Single();
        var cmds=core.Members.OfType<MethodDeclarationSyntax>().ToArray();
        Need(core.Modifiers.ToString()=="private sealed" && Flat(field)=="privateRoomHandler"+Raw+";" &&
            Flat(holder)=="privatereadonly"+Core+Holder+"=new"+Core+"();","private storage, null default or per-instance lifetime");
        Need(Flat(current)=="internalRoomHandlerCurrent{get{return"+Raw+";}}" && core.Members.Count==5 &&
            cmds.Select(m=>m.Identifier.ValueText).OrderBy(s=>s).SequenceEqual(new[]{"Clear","ObserveNetworkEntry","RetireIfRoomCleared"}) &&
            cmds.All(m=>m.ReturnType.ToString()=="void" && !m.Modifiers.Any(SyntaxKind.StaticKeyword) && m.ParameterList.Parameters.All(a=>a.Modifiers.Count==0)),
            "mutable collection, reference or setter in core API");
        var parts=new Dictionary<string,string>();
        parts["Members"]=string.Join("\n",new SyntaxNode[]{core,holder,facade,Method(plugin,"NpcGunslingChallengeEntered"),Method(plugin,"ClearGunslingNpcCache")}.Select(n=>n.ToString()));
        var stmts=Method(classes[Challenge],"TickActiveNetworkChallengeRooms").Body.Statements;
        var host=stmts.OfType<IfStatementSyntax>().Single(i=>Flat(i.Condition)=="!IsClient");
        Need(((BlockSyntax)host.Statement).Statements.Last() is ReturnStatementSyntax,"host no longer returns before client profile");
        parts["Client"]=string.Join("\n",stmts.Skip(stmts.IndexOf(host)+1).Select(s=>s.ToString()));
        var floor=Method(classes[Rooms],"ClearNetworkRooms").Body.Statements;
        var end=floor.Single(s=>Flat(s)=="ClearNetworkChallengeRooms();");
        parts["Floor"]=string.Join("\n",floor.Take(floor.IndexOf(end)+1).Select(s=>s.ToString()));
        var wire=classes["ChallengeRoomWire"];
        parts["Writer"]=string.Join("\n",new SyntaxNode[]{Field(wire,"Message"),Field(wire,"OwnerProfile"),
            wire.Members.OfType<StructDeclarationSyntax>().Single(s=>s.Identifier.ValueText=="NativeBytes"),
            Method(wire,"Write16"),Method(wire,"Write32"),Method(wire,"WriteEvent")}.Select(s=>s.ToString()));
        parts["Magic"]=Field(classes["WireProtocol"],"Magic").ToString();
        return parts;
    }
    public static void Reject(string statement,string expected){
        try{Audit(Parse("partial class EtgMultiplayerPlugin { void F(){"+statement+"}}","fault"),"Other.cs",null);}
        catch(InvalidOperationException e){if(e.Message!=expected)throw;Negatives++;return;}
        throw new Exception("negative control accepted: "+statement);
    }
}
'@

$parts = [W1312Audit]::Project($files)
[W1312Audit]::Reject('(p.localNpcGunslingTarget)=null;', 'external write')
[W1312Audit]::Reject('Use(ref this.localNpcGunslingTarget);', 'ref escape')
[W1312Audit]::Reject('Use(out (localNpcGunslingTarget));', 'out escape')
[W1312Audit]::Reject('var alias=npcGunslingTargetRoom;', 'holder escape')

# Only game dependencies are stubs. The entry hook and NPC reset are complete production methods;
# the client profile tail and floor reset prefix are unmodified, contiguous production statements.
$model = @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace W1312 {
public class RoomHandler {
    public enum ActiveEnemyType { All, RoomClear }
    public sealed class Area { public int basePosition; }
    public readonly Area area=new Area();
    public bool RoomClearEnemies, OtherEnemies; public int Polls; public ActiveEnemyType LastPoll;
    public RoomHandler(int key){area.basePosition=key;}
    public bool HasActiveEnemies(ActiveEnemyType type){Polls++;LastPoll=type;return RoomClearEnemies || (type!=ActiveEnemyType.RoomClear && OtherEnemies);}
}
public enum GunslingChallengeType { Other, DAISUKE_CHALLENGES }
public class CheckGunslingChallengeComplete {
    public GunslingChallengeType Kind; public RoomHandler Room; public int TypeReads,RoomReads;
    public GunslingChallengeType ChallengeType {get{TypeReads++;return Kind;}}
    public RoomHandler ChallengeRoom {get{RoomReads++;return Room;}}
}
public class EtgMultiplayerPlugin {
    __MEMBERS__
    static EtgMultiplayerPlugin Instance; bool sessionStarted;
    static int checks; static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
    class Inventory {public readonly List<int> AllGuns=new List<int>{5,7};}
    class PlayerController {public RoomHandler CurrentRoom;public readonly Inventory inventory=new Inventory();public float RealtimeEnteredCurrentRoom=2f;}
    class GameManager {public readonly PlayerController PrimaryPlayer=new PlayerController();}
    static class Time {public static float realtimeSinceStartup=8f;}
    enum ChallengeModeType {None,Active}
    class ProfileState {public float challengeProfileTimer;}
    readonly ProfileState challengeRoomCache=new ProfileState(); readonly List<int> challengeRoomGroups=new List<int>();
    readonly GameManager manager=new GameManager(); readonly object manualPeer=new object();
    static int NetworkRoomKey(int position){return position;}
    static class WireProtocol { __MAGIC__ }
    static class ChallengeRoomWire { __WRITER__ }
    readonly List<int> delivered=new List<int>();
    void SendWorldPacket(byte[] packet,object peer){
        Check(ReferenceEquals(manualPeer,peer),"profile destination");
        Check(packet.Length==32 && BitConverter.ToUInt32(packet,0)==WireProtocol.Magic && packet[4]==0xEC && packet[5]==1 &&
            BitConverter.ToUInt16(packet,6)==2 && BitConverter.ToInt32(packet,8)==51 && BitConverter.ToUInt32(packet,12)==0 &&
            BitConverter.ToUInt32(packet,16)==(uint)(delivered.Count+1) && BitConverter.ToSingle(packet,20)==6f &&
            BitConverter.ToSingle(packet,24)==0f,"actual 32-byte owner profile payload");
        delivered.Add(BitConverter.ToInt32(packet,28));
    }
    sealed class Clock {public Action Clearing; uint seq; public uint NextOwnerEvent(){return ++seq;}public void ClearNetworkSnapshots(){Clearing();}}
    readonly Clock challengeClock=new Clock();
    void ClientProfile(float dt,int mode){__CLIENT__}
    readonly List<string> order=new List<string>();
    void CacheStep(string name,bool reset){Check(reset && localNpcGunslingTarget==null,"target before cache "+name);order.Add(name);}
    object gunslingNpcCacheDungeon {set{CacheStep("dungeon",value==null);}}
    object gunslingNpcCache {set{CacheStep("cache",value==null);}}
    float gunslingNpcNextEmptyScanAt {set{CacheStep("timer",value==0f);}}
    class NpcGunslingTask {public object king=new object();}
    class Tasks:List<NpcGunslingTask>{public Action Clearing;public new void Clear(){Clearing();base.Clear();}}
    readonly Tasks npcGunslingTasks=new Tasks();
    void ClearSilentBossIntros(){} void ClearNpcOxSources(){}
    void AbandonNpcGunslingGround(NpcGunslingTask t,string why){Check(why=="floor-cleared" && localNpcGunslingTarget!=null,"abandon before target clear");order.Add("abandon");}
    void NpcGunslingFsmDestroyed(object king){Check(king!=null && localNpcGunslingTarget!=null,"FSM before target clear");order.Add("fsm");}
    void ClearNetworkChallengeRooms(){order.Add("rooms");}
    void Floor(){__FLOOR__}
    public static int Run(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        var x=new RoomHandler(17){RoomClearEnemies=true};var y=new RoomHandler(23){OtherEnemies=true};
        var challenge=new CheckGunslingChallengeComplete{Kind=GunslingChallengeType.DAISUKE_CHALLENGES,Room=x};
        Check(a.localNpcGunslingTarget==null && b.localNpcGunslingTarget==null,"per-instance null defaults");
        Instance=null;NpcGunslingChallengeEntered(challenge);Instance=a;NpcGunslingChallengeEntered(challenge);
        Check(challenge.TypeReads==0 && challenge.RoomReads==0 && a.localNpcGunslingTarget==null,"absent or offline plugin must not inspect entry");
        a.sessionStarted=true;NpcGunslingChallengeEntered(challenge);
        Check(a.localNpcGunslingTarget==x && b.localNpcGunslingTarget==null && challenge.RoomReads==1 && x.Polls==0,"online Daisuke binds exactly its room without polling");
        challenge.Kind=GunslingChallengeType.Other;challenge.Room=y;NpcGunslingChallengeEntered(challenge);
        Check(a.localNpcGunslingTarget==x && challenge.RoomReads==1,"unrelated entry does not inspect or replace the room");
        challenge.Kind=GunslingChallengeType.DAISUKE_CHALLENGES;Instance=b;b.sessionStarted=true;NpcGunslingChallengeEntered(challenge);
        Check(b.localNpcGunslingTarget==y && a.localNpcGunslingTarget==x && y.Polls==0,"entry isolation; empty room retained until profile");
        Instance=a;a.sessionStarted=false;NpcGunslingChallengeEntered(challenge);a.sessionStarted=true;
        Check(a.localNpcGunslingTarget==x && challenge.RoomReads==2,"offline entry does not overwrite existing target");

        a.manager.PrimaryPlayer.CurrentRoom=new RoomHandler(51);a.challengeRoomCache.challengeProfileTimer=0.2f;
        a.ClientProfile(0.05f,0);
        Check(x.Polls==0 && a.delivered.Count==0 && a.localNpcGunslingTarget==x,"pending profile timer does not poll or clear");
        a.ClientProfile(0.25f,0);
        Check(x.Polls==1 && x.LastPoll==RoomHandler.ActiveEnemyType.RoomClear && a.localNpcGunslingTarget==x &&
            a.delivered.Count==1 && a.delivered[0]==17 && a.challengeRoomCache.challengeProfileTimer==0.1f,"live RoomClear target retained and sent");
        x.RoomClearEnemies=false;x.OtherEnemies=true;a.ClientProfile(0.01f,0);
        Check(x.Polls==1 && a.localNpcGunslingTarget==x,"retirement waits for next profile");
        a.ClientProfile(0.2f,0);
        Check(x.Polls==2 && x.LastPoll==RoomHandler.ActiveEnemyType.RoomClear && a.localNpcGunslingTarget==null &&
            a.delivered.Count==2 && a.delivered[1]==0 && b.localNpcGunslingTarget==y,"ignore non-RoomClear enemies; retire before writing profile");
        a.ClientProfile(1f,0);Check(a.delivered.Count==2 && a.challengeRoomCache.challengeProfileTimer==0f,"empty, idle challenge emits no profile");
        b.ClientProfile(1f,0);Check(y.Polls==1 && b.localNpcGunslingTarget==null && b.delivered.Count==0,"retire even without a current player room");

        Instance=a;challenge.Room=x;NpcGunslingChallengeEntered(challenge);challenge.Room=null;NpcGunslingChallengeEntered(challenge);
        Check(a.localNpcGunslingTarget==null,"eligible null replaces previous room");
        challenge.Room=x;NpcGunslingChallengeEntered(challenge);Instance=b;challenge.Room=y;NpcGunslingChallengeEntered(challenge);
        a.ClearGunslingNpcCache();
        Check(string.Join(",",a.order)=="dungeon,cache,timer" && a.localNpcGunslingTarget==null && b.localNpcGunslingTarget==y,"NPC cache reset order and isolation");
        Instance=a;challenge.Room=x;NpcGunslingChallengeEntered(challenge);a.order.Clear();
        a.npcGunslingTasks.Add(new NpcGunslingTask());
        a.npcGunslingTasks.Clearing=delegate{Check(a.localNpcGunslingTarget==x && a.npcGunslingTasks.Count==1,"tasks clear before target");a.order.Add("tasks");};
        a.challengeClock.Clearing=delegate{Check(a.localNpcGunslingTarget==null && a.npcGunslingTasks.Count==0,"target clear before snapshots");a.order.Add("snapshots");};
        a.Floor();Check(string.Join(",",a.order)=="abandon,fsm,tasks,snapshots,rooms" && b.localNpcGunslingTarget==y,"floor reset sequence and isolation");
        return checks;
    }
}
}
'@
$model = $model.Replace('__MEMBERS__',$parts['Members']).Replace('__CLIENT__',$parts['Client']).Replace('__FLOOR__',$parts['Floor'])
$model = $model.Replace('__MAGIC__',$parts['Magic']).Replace('__WRITER__',$parts['Writer'])
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169,0219'
$count = [W1312.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W13-12 #2784: Roslyn src=$($files.Count); C#5 in-memory=$count/$count; private core writes=$([W1312Audit]::Writes); facade reads=$([W1312Audit]::Reads); external direct writes/ref/out/mutable collection escapes=0/0/0/0; command sites=4; actual OwnerProfile=0xEC/1/32 B; negative controls=$([W1312Audit]::Negatives)/4."
