#requires -Version 7.0
# Offline only: scan the product tree, then compile actual members with small in-memory game doubles.
$ErrorActionPreference = 'Stop'
$src = (Get-Item -LiteralPath (Join-Path $PSScriptRoot '../src')).FullName
$files = [string[]]@(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter '*.cs' | ForEach-Object FullName)
if (!$files.Count) { throw 'No C# input files' }
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location) +
    @(Get-ChildItem -LiteralPath (Join-Path $PSHOME ref) -Filter '*.dll' | ForEach-Object FullName)
$opts = '/langversion:5','/nowarn:0649,1701,1702'
Add-Type -CompilerOptions $opts -ReferencedAssemblies $refs -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class TeleporterW1112Audit
{
    const string Core="TeleporterPrototypeResultLatchCore", Field="pendingTeleporterResult", Owner="teleporterResultLatch";
    const string Tele="EtgMultiplayerTeleporterPrototype.cs", Active="EtgMultiplayerActiveEffects.cs";
    const string Auth="EtgMultiplayerActiveEffectAuthority.cs", World="EtgMultiplayerActiveEffectWorld.cs";
    const string Host="EtgMultiplayerItemSustainedTxns.cs", Port="AuthorityPendingTeleporterResult";
    static readonly string[] Commands={"ClearDestination","SelectNextFloor","SelectEye","SelectSecretFloor","MarkHalfCooldown","SelectRoom"};
    public static int Reads, AuthorityReads, BridgeReads, WorldReads, CommandCalls, Controls;
    static void Require(bool ok,string message){if(!ok)throw new Exception(message);}
    static string Flat(SyntaxNode n){return String.Concat(n.DescendantTokens().Select(t=>t.Text));}
    static SyntaxNode Parse(string s,string f){
        var root=CSharpSyntaxTree.ParseText(s,new CSharpParseOptions(LanguageVersion.CSharp5),f).GetRoot();
        var error=root.GetDiagnostics().FirstOrDefault(d=>d.Severity==DiagnosticSeverity.Error);
        Require(error==null,"syntax: "+error);
        return root;
    }
    static bool InCore(SyntaxNode node){
        var type=node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        return type!=null && type.Identifier.ValueText==Core;
    }
    // Treat the final member of "this.x" and optional parentheses as the whole lvalue, not its receiver.
    static SyntaxNode Whole(SyntaxNode node){
        while(true){
            var member=node.Parent as MemberAccessExpressionSyntax;
            if(member!=null && member.Name==node){node=member;continue;}
            if(node.Parent is ParenthesizedExpressionSyntax){node=node.Parent;continue;}
            return node;
        }
    }
    static string Mutation(SyntaxNode node){
        var p=node.Parent;
        var assign=p as AssignmentExpressionSyntax;
        if(assign!=null && assign.Left==node)return "write";
        if(p.IsKind(SyntaxKind.PreIncrementExpression)||p.IsKind(SyntaxKind.PreDecrementExpression)||
           p.IsKind(SyntaxKind.PostIncrementExpression)||p.IsKind(SyntaxKind.PostDecrementExpression))return "write";
        var arg=p as ArgumentSyntax;
        if(arg!=null && arg.RefKindKeyword.RawKind!=0)return arg.RefKindKeyword.ValueText;
        if(p is RefExpressionSyntax || p.IsKind(SyntaxKind.AddressOfExpression) || p.IsKind(SyntaxKind.MakeRefExpression))return "ref";
        return null;
    }
    static string Violation(IdentifierNameSyntax id,string file,bool count){
        string name=id.Identifier.ValueText;
        if(name!=Field && name!=Owner && name!=Port)return null;
        var expr=Whole(id);
        if(name==Port){
            string op=Mutation(expr);
            if(op!=null)return "authority view "+op;
            var m=id.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
            if(file==World && Flat(expr)=="host."+Port && m!=null && ((ClassDeclarationSyntax)m.Parent).Identifier.ValueText=="ActiveItemWorldFlow" &&
                m.ParameterList.Parameters.Any(p=>Flat(p)=="EtgMultiplayerPluginhost") &&
                Flat(id.Ancestors().OfType<LocalDeclarationStatementSyntax>().Single())=="bytedestination=(byte)(host."+Port+"&EtgMultiplayerPlugin.AuthorityValues.TeleporterDestinationMask);"){
                if(count){Reads++;WorldReads++;}
                return null;
            }
            if(file!=Auth || Flat(expr)!="host."+Port || m==null || ((ClassDeclarationSyntax)m.Parent).Identifier.ValueText!="ActiveItemAuthorityFlow" ||
                !m.Modifiers.Any(SyntaxKind.StaticKeyword) || !m.ParameterList.Parameters.Any(p=>Flat(p)=="EtgMultiplayerPluginhost"))return "authority receiver";
            if(count){Reads++;AuthorityReads++;}
            return null;
        }
        if(name==Field){
            string op=Mutation(expr);
            if(op!=null && (!InCore(id)||op!="write"))return "field "+op;
            if(count && !InCore(id)){
                if(file==Host)BridgeReads++;
                else {Reads++;if(file==World)WorldReads++;}
            }
            return null;
        }
        var access=expr.Parent as MemberAccessExpressionSyntax;
        if(access==null || access.Expression!=expr)return "holder escape";
        string member=access.Name.Identifier.ValueText;
        if(member=="Result"){
            var op=Mutation(Whole(access));
            return op==null?null:"view "+op;
        }
        var call=access.Parent as InvocationExpressionSyntax;
        var method=id.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
        if(call==null || call.Expression!=access || !Commands.Contains(member) || method==null ||
            !((file==Tele && method.Identifier.ValueText=="PickTeleporterDestination") ||
              (file==Active && method.Identifier.ValueText=="ClearActiveItemState" && member=="ClearDestination")))return "command site";
        if(count)CommandCalls++;
        return null;
    }
    static void Negative(string s,string expected){
        var ids=Parse("class Fault { void Inject(){"+s+"} }","synthetic").DescendantNodes().OfType<IdentifierNameSyntax>();
        Require(ids.Select(id=>Violation(id,"synthetic",false)).Contains(expected),"undetected "+expected+": "+s);
        Controls++;
    }
    public static string Project(string[] files){
        int raw=0;var parts=new Dictionary<string,string>();var constants=new List<string>();
        foreach(string f in files){
            string file=Path.GetFileName(f);
            var root=Parse(File.ReadAllText(f),f);
            foreach(var disabled in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia))){
                var s=disabled.ToString();Require(!s.Contains(Field)&&!s.Contains(Owner)&&!s.Contains(Port),"conditional target requires audit: "+f);
            }
            foreach(var id in root.DescendantNodes().OfType<IdentifierNameSyntax>()){
                string bad=Violation(id,file,true);
                if(bad!=null)throw new Exception(bad+" at "+id.GetLocation().GetLineSpan());
            }
            foreach(var field in root.DescendantNodes().OfType<FieldDeclarationSyntax>()){
                foreach(var v in field.Declaration.Variables){
                    string n=v.Identifier.ValueText;
                    if(n==Field){raw++;Require(InCore(field)&&Flat(field)=="privatebyte"+Field+";","not private implicit-zero storage: "+f);}
                    Require(n!=Port,"authority bridge must be a getter, not storage: "+f);
                    if(file==Host && (n=="TeleporterDestinationMask" || n=="TeleporterRoom")){
                        var c=(ClassDeclarationSyntax)field.Parent;
                        Require(c.Identifier.ValueText=="AuthorityValues" && ((ClassDeclarationSyntax)c.Parent).Identifier.ValueText=="EtgMultiplayerPlugin" &&
                            Flat(field)=="internalconstbyte"+n+"=EtgMultiplayerPlugin."+n+";","authority constant forwarding: "+n);
                        parts.Add(n,field.ToString());
                    }
                    if(n==Owner){
                        Require(file==Tele && Flat(field)=="privatereadonly"+Core+Owner+"=new"+Core+"();","holder lifetime");
                        parts.Add("owner",field.ToString());
                    }
                    if(file==Tele && n.StartsWith("Teleporter",StringComparison.Ordinal) && field.Modifiers.Any(SyntaxKind.ConstKeyword))constants.Add(field.ToString());
                    if(file==Active && n=="ActiveItemUseDatagramSize")parts.Add("size",field.ToString());
                }
            }
            foreach(var c in root.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(t=>t.Identifier.ValueText==Core)){
                Require(file==Tele && c.Modifiers.Any(SyntaxKind.PrivateKeyword) && c.Modifiers.Any(SyntaxKind.SealedKeyword),"core ownership");
                Require(c.Members.OfType<FieldDeclarationSyntax>().Count()==1,"expected one storage field");
                var view=c.Members.OfType<PropertyDeclarationSyntax>().Single();
                Require(Flat(view)=="publicbyteResult{get{return"+Field+";}}","not a byte-only read view");
                var methods=c.Members.OfType<MethodDeclarationSyntax>().ToArray();
                Require(methods.Select(m=>m.Identifier.ValueText).OrderBy(n=>n).SequenceEqual(Commands.OrderBy(n=>n)) &&
                    methods.All(m=>m.ReturnType.ToString()=="void" && m.ParameterList.Parameters.All(p=>p.Modifiers.Count==0 && p.Type.ToString()=="bool")) &&
                    c.Members.Count==methods.Length+2,"mutable escape or non-domain API");
                parts.Add("core",c.ToString());
            }
            foreach(var p in root.DescendantNodes().OfType<PropertyDeclarationSyntax>().Where(n=>n.Identifier.ValueText==Field)){
                Require(file==Tele && ((ClassDeclarationSyntax)p.Parent).Identifier.ValueText=="EtgMultiplayerPlugin" &&
                    Flat(p)=="privatebyte"+Field+"{get{return"+Owner+".Result;}}","missing read-only plugin facade");
                parts.Add("facade",p.ToString());
            }
            foreach(var p in root.DescendantNodes().OfType<PropertyDeclarationSyntax>().Where(n=>n.Identifier.ValueText==Port)){
                Require(file==Host && ((ClassDeclarationSyntax)p.Parent).Identifier.ValueText=="EtgMultiplayerPlugin" &&
                    Flat(p)=="internalbyte"+Port+"{get{return"+Field+";}}","authority bridge must read this plugin's facade");
                parts.Add("bridge",p.ToString());
            }
            if(file==Tele || file==Active){
                foreach(var m in root.DescendantNodes().OfType<MethodDeclarationSyntax>()){
                    if(file==Tele && m.Identifier.ValueText=="PickTeleporterDestination"){
                        Require(Flat(m.Body.Statements.First())==Owner+".ClearDestination();","pick must reset before its first guard");
                        parts.Add("pick",m.ToString());
                    }
                    if(file==Active && m.Identifier.ValueText=="ClearActiveItemState"){
                        var ss=m.Body.Statements;var reset=ss.Single(s=>Flat(s)==Owner+".ClearDestination();");int i=ss.IndexOf(reset);
                        Require(i>0 && i+2<ss.Count && Flat(ss[i-1])=="activeEffectsState.activeUseLedger.ClearEscape();" &&
                            Flat(ss[i+1])=="teleporterUses.Clear();" && Flat(ss[i+2])=="teleporterFlashApplied.Clear();","clear order");
                        parts.Add("clear","void ClearSlice(){\n"+String.Join("\n",ss.Skip(i-1).Take(4).Select(s=>s.ToString()))+"\n}");
                    }
                }
            }
            if(file==Auth){
                Require(root.DescendantNodes().OfType<UsingDirectiveSyntax>().Count(u=>Flat(u)=="usingV=EtgMultiplayer.EtgMultiplayerPlugin.AuthorityValues;")==1,"authority values alias");
                var ss=root.DescendantNodes().OfType<ExpressionStatementSyntax>().Where(s=>
                    s.DescendantNodes().OfType<IdentifierNameSyntax>().Any(id=>id.Identifier.ValueText==Port)).ToArray();
                Require(ss.Length==2 && Flat(ss[0])=="answer.packet[27]=host."+Port+";" &&
                    Flat(ss[1])=="answer.escapeWorldPending=(host."+Port+"&V.TeleporterDestinationMask)==V.TeleporterRoom;","authority result consumers");
                var dest=root.DescendantNodes().OfType<LocalDeclarationStatementSyntax>().Single(s=>
                    s.DescendantNodes().OfType<IdentifierNameSyntax>().Any(id=>id.Identifier.ValueText==Port));
                Require(Flat(dest)=="bytedestination=(byte)(host."+Port+"&V.TeleporterDestinationMask);","authority destination read");
                parts.Add("encode","static void Encode(EtgMultiplayerPlugin host, Answer answer){\n"+String.Join("\n",ss.Select(s=>s.ToString()))+"\n}");
            }
        }
        Require(raw==1 && Reads==4 && AuthorityReads==3 && BridgeReads==1 && WorldReads==1 && CommandCalls==9,"ownership/call sites");
        Negative("this.pendingTeleporterResult=3;","field write");
        Negative("other.pendingTeleporterResult|=8;","field write");
        Negative("++pendingTeleporterResult;","field write");
        Negative("other.pendingTeleporterResult--;","field write");
        Negative("Use(ref other.pendingTeleporterResult);","field ref");
        Negative("Use(out pendingTeleporterResult);","field out");
        Negative("teleporterResultLatch.Result=3;","view write");
        Negative("Use(ref this.teleporterResultLatch.Result);","view ref");
        Negative("var alias=teleporterResultLatch;","holder escape");
        Negative("this.teleporterResultLatch.SelectRoom();","command site");
        Negative("host.AuthorityPendingTeleporterResult=3;","authority view write");
        Negative("Use(ref host.AuthorityPendingTeleporterResult);","authority view ref");
        Negative("Use(other.AuthorityPendingTeleporterResult);","authority receiver");
        parts.Add("values","internal static class AuthorityValues {\n"+parts["TeleporterDestinationMask"]+"\n"+parts["TeleporterRoom"]+"\n}");
        return String.Join("\n",constants.Concat(new[]{"size","core","owner","facade","bridge","values","pick","clear","encode"}.Select(k=>parts[k])));
    }
}
'@
$members = [TeleporterW1112Audit]::Project($files)
$harness = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using V = TeleporterW1112.EtgMultiplayerPlugin.AuthorityValues;
namespace UnityEngine { public static class Random { public static float value; } }
namespace TeleporterW1112 {
public static class ShuffleDouble { public static List<T> Shuffle<T>(this List<T> rooms){return rooms;} }
public class GlobalDungeonData { public enum ValidTilesets { CASTLEGEON,GUNGEON,FORGEGEON,HELLGEON } }
public class Dungeon {
    public class Tiles { public GlobalDungeonData.ValidTilesets tilesetId; }
    public class Data { public List<RoomHandler> rooms=new List<RoomHandler>(); }
    public Tiles tileIndices=new Tiles();public Data data=new Data();
}
public class GameManager { public static GameManager Instance=new GameManager(); public Dungeon Dungeon=new Dungeon(); }
public class PrototypeDungeonRoom {
    public enum RoomCategory { NORMAL,REWARD }
    public enum RoomNormalSubCategory { COMBAT,TRAP }
    public RoomCategory PrototypeRoomCategory;public RoomNormalSubCategory PrototypeRoomNormalSubcategory;
}
public class RoomHandler {
    public Action OnGuardRead;public bool Blocked,IsSecretRoom,IsShop,IsStandardRoom,EverHadEnemies;
    public bool CompletelyPreventLeaving {get{if(OnGuardRead!=null)OnGuardRead();return Blocked;}}
    public PrototypeDungeonRoom area=new PrototypeDungeonRoom();
    public class Secret {public object[] doorObjects={new object()};public void HandleDoorBrokenOpen(object door){}}
    public Secret secretRoomManager=new Secret();
}
public class ChestTeleporterItem {public static RoomHandler Foyer;public static RoomHandler FindBossFoyer(){return Foyer;}}
public class TeleporterPrototypeItem {
    public float ChanceToGoToNextFloor=.125f,ChanceToGoToEyeballRoom=.125f,ChanceToGoToSpecialRoom=.125f,ChanceToGoToBossFoyer=.125f,ChanceToGoToSecretFloor=.375f;
}
public class EtgMultiplayerPlugin {
'@ + [Environment]::NewLine + $members + [Environment]::NewLine + @'
    class Answer {public byte[] packet=new byte[ActiveItemUseDatagramSize];public bool escapeWorldPending;}
    class Tracker {public Action Callback;public void Clear(){Callback();}public void ClearEscape(){Callback();}}
    class State {public Tracker activeUseLedger=new Tracker();}
    readonly State activeEffectsState=new State();readonly Tracker teleporterUses=new Tracker(),teleporterFlashApplied=new Tracker();
    readonly TeleporterPrototypeItem item=new TeleporterPrototypeItem();readonly RoomHandler from=new RoomHandler();
    static int checks,cases;public static int Cases {get{return cases;}}
    static void Check(bool yes,string why){if(!yes)throw new Exception(why);checks++;}
    void Pick(string why, float chance,byte flags,GlobalDungeonData.ValidTilesets tiles,RoomHandler expected,byte value){
        GameManager.Instance.Dungeon.tileIndices.tilesetId=tiles;UnityEngine.Random.value=chance;
        Check(Object.ReferenceEquals(PickTeleporterDestination(item,from,flags),expected),why+": room");
        Check(pendingTeleporterResult==value,why+": expected "+value+" got "+pendingTeleporterResult);
        var answer=new Answer();Encode(this,answer);
        Check(answer.packet.Length==28 && answer.packet[27]==value && answer.escapeWorldPending==((value&7)==0),why+": announced byte");cases++;
    }
    public static int Run(){
        var p=new EtgMultiplayerPlugin();var q=new EtgMultiplayerPlugin();
        Check(p.pendingTeleporterResult==0 && q.pendingTeleporterResult==0 && !Object.ReferenceEquals(p.teleporterResultLatch,q.teleporterResultLatch),"implicit Room / isolated instances");
        Check(TeleporterRoom==0 && TeleporterNone==1 && TeleporterEye==2 && TeleporterNextFloor==3 && TeleporterSewer==4 &&
            TeleporterCathedral==5 && TeleporterFlash==6 && TeleporterDestinationMask==7 && TeleporterHalfCooldown==8,"destination/flag assignments");
        var castle=GlobalDungeonData.ValidTilesets.CASTLEGEON;var gun=GlobalDungeonData.ValidTilesets.GUNGEON;
        var forge=GlobalDungeonData.ValidTilesets.FORGEGEON;var hell=GlobalDungeonData.ValidTilesets.HELLGEON;
        p.Pick("next floor even with synergy",0,1,castle,null,3);
        p.Pick("forge cannot advance",0,1,forge,null,1);p.Pick("hell cannot advance",0,0,hell,null,1);
        p.Pick("eye",.125f,0,castle,null,2);p.Pick("eye plus half",.125f,1,castle,null,10);
        Check(q.pendingTeleporterResult==0,"other instance still default");
        p.from.Blocked=true;int guardRead=-1;p.from.OnGuardRead=delegate{guardRead=p.pendingTeleporterResult;};
        p.Pick("blocked exit clears stale bits",.125f,1,castle,null,1);
        Check(guardRead==1,"clear before leaving guard");p.from.Blocked=false;p.from.OnGuardRead=null;
        p.Pick("in-combat eye falls through to empty special",.125f,3,castle,null,9);
        p.Pick("empty special",.25f,0,castle,null,1);p.Pick("empty special plus half",.25f,1,castle,null,9);
        var rooms=GameManager.Instance.Dungeon.data.rooms;var room=new RoomHandler{IsShop=true};var secret=new RoomHandler{IsSecretRoom=true};
        rooms.Add(room);p.Pick("special shop",.25f,0,castle,room,0);rooms.Add(secret);
        p.Pick("special secret keeps half",.25f,1,castle,secret,8);rooms.Clear();
        p.Pick("empty boss foyer",.375f,0,castle,null,1);p.Pick("empty boss foyer plus half",.375f,1,castle,null,9);
        ChestTeleporterItem.Foyer=room;p.Pick("boss foyer",.375f,0,castle,room,0);p.Pick("boss foyer plus half",.375f,1,castle,room,8);
        p.Pick("sewer",.5f,1,castle,null,4);p.Pick("cathedral",.5f,1,gun,null,5);
        p.Pick("ordinary miss",.75f,1,gun,null,1);rooms.Add(room);
        p.Pick("ordinary room has no half",.75f,1,castle,room,0);p.Pick("unsupported secret floor falls back",.5f,1,forge,room,0);rooms.Clear();
        // Exercise the two bit operations on all 256 inputs without adding a seed/setter API to product code.
        var storage=typeof(TeleporterPrototypeResultLatchCore).GetField("pendingTeleporterResult",BindingFlags.Instance|BindingFlags.NonPublic);
        for(int i=0;i<256;i++){
            storage.SetValue(p.teleporterResultLatch,(byte)i);p.teleporterResultLatch.MarkHalfCooldown();
            Check(p.pendingTeleporterResult==(byte)(i|8),"half OR "+i);
            storage.SetValue(p.teleporterResultLatch,(byte)i);p.teleporterResultLatch.SelectRoom();
            Check(p.pendingTeleporterResult==(byte)(i&8),"room keeps just half "+i);
        }
        p.Pick("before clear",.125f,1,castle,null,10);q.Pick("unrelated instance",.5f,0,gun,null,5);
        var trace=new List<string>();
        p.activeEffectsState.activeUseLedger.Callback=delegate{trace.Add("escape:"+p.pendingTeleporterResult);};
        p.teleporterUses.Callback=delegate{trace.Add("uses:"+p.pendingTeleporterResult);};
        p.teleporterFlashApplied.Callback=delegate{trace.Add("flash:"+p.pendingTeleporterResult);};
        p.ClearSlice();Check(String.Join(",",trace)=="escape:10,uses:1,flash:1" && p.pendingTeleporterResult==1,"actual clear slice ordering");
        trace.Clear();p.ClearSlice();Check(String.Join(",",trace)=="escape:1,uses:1,flash:1","clear idempotence");
        Check(q.pendingTeleporterResult==5,"peer unchanged by other instance reset");
        return checks;
    }
}
}
'@
Add-Type -CompilerOptions $opts -TypeDefinition $harness
$checks = [TeleporterW1112.EtgMultiplayerPlugin]::Run()
Write-Output ('PASS T3-P2-W11-12: src={0}, external writes/ref/out=0/0/0, mutable escapes=0, read sites={1} (Authority={2}, World={3}, forwarding getter={8}), command sites={4}, negatives={5}, C#5 in-memory checks={6}, destination cases={7}, bit inputs=256 x 2' -f $files.Count,[TeleporterW1112Audit]::Reads,[TeleporterW1112Audit]::AuthorityReads,[TeleporterW1112Audit]::WorldReads,[TeleporterW1112Audit]::CommandCalls,[TeleporterW1112Audit]::Controls,$checks,[TeleporterW1112.EtgMultiplayerPlugin]::Cases,[TeleporterW1112Audit]::BridgeReads)
