#requires -Version 7.0
# #2694: scan every source and compile only the real owner/projected cache logic in memory.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) src
$files = @(Get-ChildItem -LiteralPath $src -Filter '*.cs' -File -Recurse)
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable','System.Text.RegularExpressions')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W605Scan {
    const string Owner="EnemyReplicaAdmissionRuntimeCore", File="EtgMultiplayerEnemyReplicaAdmissionRuntimeCore.cs";
    static readonly HashSet<string> Fields=new HashSet<string>{"companionAdmissionSuppressed","lastStateBackpressureAt","spawningDummy","enemyDummiesFrame"};
    public static int Inside,Owners,Begins,Restores,Clears,Suppressions,Clocks,Frames,Invalidations;
    public static string OwnerField,CanCreate,ClearCache,WarpTail,WarpBridge;
    public static int ClockBridges;
    static readonly List<SyntaxTree> PortSources=new List<SyntaxTree>();
    static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
    static string Tokens(SyntaxNode n){return String.Concat(n.DescendantTokens().Select(t=>t.Text));}
    public static void Scan(string source,string file) {
        var root=CSharpSyntaxTree.ParseText(source,new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
        bool hasPortMember=false;
        foreach(var trivia in root.DescendantTrivia())
            if(trivia.IsKind(SyntaxKind.DisabledTextTrivia) && Regex.IsMatch(trivia.ToString(),@"\b(companionAdmissionSuppressed|lastStateBackpressureAt|spawningDummy|enemyDummiesFrame|RecordStateBackpressure|InvalidateDummyRoomFrame)\b"))
                throw new Exception("unreviewed conditional target: "+file);
        foreach(var t in root.DescendantTokens()){
            if(!t.IsKind(SyntaxKind.IdentifierToken))continue;
            var name=t.ValueText;
            if(Fields.Contains(name)){
                var cls=t.Parent.AncestorsAndSelf().OfType<ClassDeclarationSyntax>().FirstOrDefault();
                Need(file==File && cls!=null && cls.Identifier.ValueText==Owner,"outside target: "+file+":"+t.GetLocation().GetLineSpan().StartLinePosition+" "+name);
                var variable=t.Parent as VariableDeclaratorSyntax;
                if(variable!=null){
                    var field=variable.Parent.Parent as FieldDeclarationSyntax;
                    Need(field!=null && field.Modifiers.Any(SyntaxKind.PrivateKeyword) && !field.Modifiers.Any(SyntaxKind.StaticKeyword),"not private instance storage: "+name);
                    Inside++;
                }
            } else if(name=="enemyReplicaAdmission" && t.Parent is VariableDeclaratorSyntax){
                OwnerField=t.Parent.Parent.Parent.ToString();
                Need(Tokens(t.Parent.Parent.Parent)=="privatereadonlyEnemyReplicaAdmissionRuntimeCoreenemyReplicaAdmission=newEnemyReplicaAdmissionRuntimeCore();","owner lifetime");
                Owners++;
            } else if(name=="enemyReplicaAdmission"){
                SyntaxNode receiver=t.Parent;
                var qualified=receiver.Parent as MemberAccessExpressionSyntax;
                if(qualified!=null && qualified.Name==receiver)receiver=qualified;
                var use=receiver.Parent as MemberAccessExpressionSyntax;
                Need(use!=null && use.Expression==receiver,"owner escaped: "+file);
                var invocation=use.Parent as InvocationExpressionSyntax;
                var method=use.Ancestors().OfType<MethodDeclarationSyntax>().First();
                string op=use.Name.Identifier.ValueText, where=method.Identifier.ValueText;
                if(op=="IsSpawningDummy" || op=="StateBackpressureAt")continue;
                Need(invocation!=null && invocation.Expression==use,"command escaped: "+op);
                string args=Tokens(invocation.ArgumentList);
                switch(op){
                case "BeginDummySpawn": Begins++; break;
                case "EndDummySpawn":
                    Need(invocation.Ancestors().OfType<FinallyClauseSyntax>().Any(),"spawn exit moved out of finally");
                    if(where=="MaterializeEnemySpawn" || where=="InstantiateTransmogrifyReplicaObject"){
                        Need(args=="()","must clear after enemy spawn"); Clears++;
                    } else {Need(args=="(previousSpawningDummy)","must restore saved spawn flag"); Restores++;}
                    break;
                case "RecordSuppressedCompanion": Suppressions++; break;
                case "RecordStateBackpressure":
                    if(where=="SelectCurrentEnemySnapInterval"){
                        var guard=invocation.Ancestors().OfType<IfStatementSyntax>().First();
                        Need(args=="(now)" && Tokens(method).Contains("floatnow=Time.unscaledTime;") && Tokens(guard.Condition)=="totalLoss>enemyLifecycleState.lastObservedDatagramLoss","loss time source");
                        Clocks++;
                    } else {
                        Need(where=="RecordStateBackpressure" && method.ExplicitInterfaceSpecifier!=null && Tokens(method.ExplicitInterfaceSpecifier.Name)=="SendCoalesceFlow.IPort"
                            && Tokens(method.Body)=="{enemyReplicaAdmission.RecordStateBackpressure(Time.unscaledTime);}","send clock port");
                        ClockBridges++;
                    }
                    break;
                case "NeedsDummyRoomCheck": case "CacheDummyRoomFrame":
                    Need(where=="CanCreateEnemyDummies" && args=="(Time.frameCount)","frame source"); Frames++;break;
                case "InvalidateDummyRoomFrame":
                    if(where=="InvalidateDummyRoomFrame"){
                        var port=method.Parent as StructDeclarationSyntax;
                        Need(port!=null && port.Identifier.ValueText=="MidRunJoinPort" && Tokens(method.Body)=="{owner.enemyReplicaAdmission.InvalidateDummyRoomFrame();}","warp invalidation port");
                        WarpBridge=method.ToString();
                    } else Need(where=="ClearEnemyDummiesRoomCache","unexpected invalidation");
                    Invalidations++;break;
                default: throw new Exception("unexpected owner use "+op);
                }
            } else if(name=="RecordStateBackpressure" || name=="InvalidateDummyRoomFrame"){
                hasPortMember=true;
            }
        }
        if(hasPortMember)PortSources.Add(root.SyntaxTree);
        if(file=="EtgMultiplayerModEnemyLifecycle.cs"){
            var ms=root.DescendantNodes().OfType<MethodDeclarationSyntax>();
            CanCreate=ms.Single(m=>m.Identifier.ValueText=="CanCreateEnemyDummies").ToString();
            ClearCache=ms.Single(m=>m.Identifier.ValueText=="ClearEnemyDummiesRoomCache").ToString();
        }
    }
    // Bind the tracked members rather than their receiver names. The source slice
    // includes their declarations; no game assemblies are needed for binding.
    static string CheckPorts(IEnumerable<SyntaxTree> sources,out int clocks){
        var compilation=CSharpCompilation.Create("W605PortScan",sources,new[]{MetadataReference.CreateFromFile(typeof(object).Assembly.Location)});
        var results=new HashSet<string>();string warpTail=null;
        foreach(var tree in compilation.SyntaxTrees){
            var model=compilation.GetSemanticModel(tree);
            foreach(var n in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>()){
                string name=n.Identifier.ValueText;
                if(name!="RecordStateBackpressure" && name!="InvalidateDummyRoomFrame")continue;
                var access=n.Parent as MemberAccessExpressionSyntax;
                var call=access==null?null:access.Parent as InvocationExpressionSyntax;
                Need(call!=null && call.Expression==access && access.Name==n,"unclassified member use: "+name);
                var receiver=access.Expression as MemberAccessExpressionSyntax;
                var leaf=(receiver==null?access.Expression:receiver.Name) as IdentifierNameSyntax;
                if(leaf!=null && leaf.Identifier.ValueText=="enemyReplicaAdmission")continue; // already audited by Scan
                var symbol=model.GetSymbolInfo(call).Symbol as IMethodSymbol;
                string type=symbol==null?null:symbol.ContainingType.ToDisplayString();
                Need(call.ArgumentList.Arguments.Count==0 && type==(name=="RecordStateBackpressure"
                    ?"EtgMultiplayer.SendCoalesceFlow.IPort":"EtgMultiplayer.EtgMultiplayerPlugin.MidRunJoinPort"),"unclassified port call: "+name);
                var method=call.Ancestors().OfType<MethodDeclarationSyntax>().First();
                if(name=="RecordStateBackpressure"){
                    var guards=call.Ancestors().OfType<IfStatementSyntax>().Take(2).ToArray();
                    Need(method.Identifier.ValueText=="CompleteSendTo" && method.Parent is ClassDeclarationSyntax
                        && ((ClassDeclarationSyntax)method.Parent).Identifier.ValueText=="SendCoalesceFlow"
                        && guards.Length==2 && guards.All(g=>g.Statement.Span.Contains(call.Span))
                        && Tokens(guards[0].Condition)=="policy.Channel==ChannelId.State","send channel guard");
                    string result=Tokens(guards[1].Condition);
                    Need(result=="result==SendResult.WouldBlock" || result=="result==SendResult.Dropped","unexpected send result: "+result);
                    Need(results.Add(result),"duplicate send clock: "+result);
                }else{
                    var s=method.Body.Statements;
                    var end=call.Parent as ExpressionStatementSyntax;int i=s.IndexOf(end);
                    Need(method.Identifier.ValueText=="TickClientHotJoinAutoWarp" && i>0 && i+1<s.Count
                        && Tokens(s[i-1])=="midRunJoinWarpIntent.RetirePending();" && Tokens(s[i+1]).StartsWith("port.LogBoth("),"warp invalidation order");
                    Need(warpTail==null,"duplicate warp invalidation");
                    warpTail=s[i-1].ToString()+end.ToString();
                }
            }
        }
        clocks=results.Count;return warpTail;
    }
    public static void VerifyPorts(){
        int sendSites; WarpTail=CheckPorts(PortSources,out sendSites);
        Need(sendSites==2,"missing send clock");Clocks+=sendSites;
        // Apply the reported counterexample to the real completion method in memory.
        var method=PortSources.SelectMany(t=>t.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()).Single(m=>
            m.Identifier.ValueText=="CompleteSendTo" && m.Parent is ClassDeclarationSyntax && ((ClassDeclarationSyntax)m.Parent).Identifier.ValueText=="SendCoalesceFlow");
        var tree=method.SyntaxTree;
        string param=method.ParameterList.Parameters.Single(p=>Tokens(p.Type)=="IPort").Identifier.Text;
        string extra=" var completionPort="+param+"; if(result==SendResult.Sent){if(policy.Channel==ChannelId.State)completionPort.RecordStateBackpressure();} ";
        string mutant=tree.GetRoot().ToFullString().Insert(method.Body.OpenBraceToken.Span.End,extra);
        var changed=CSharpSyntaxTree.ParseText(mutant,(CSharpParseOptions)tree.Options);
        Need(!changed.GetDiagnostics().Any(d=>d.Severity==DiagnosticSeverity.Error),"malformed send alias counterexample");
        try{CheckPorts(PortSources.Select(t=>t==tree?changed:t),out sendSites);}
        catch(Exception ex){if(ex.Message!="unexpected send result: result==SendResult.Sent")throw;return;}
        throw new Exception("accepted extra Sent backpressure through IPort alias");
    }
}
'@
foreach($f in $files){[W605Scan]::Scan([IO.File]::ReadAllText($f.FullName),$f.Name)}
[W605Scan]::VerifyPorts()
if ([W605Scan]::Inside -ne 4 -or [W605Scan]::Owners -ne 1 -or [W605Scan]::Begins -ne 7 -or [W605Scan]::Restores -ne 5 -or [W605Scan]::Clears -ne 2 -or [W605Scan]::Suppressions -ne 2 -or [W605Scan]::Clocks -ne 3 -or [W605Scan]::Frames -ne 2 -or [W605Scan]::Invalidations -ne 2 -or ![W605Scan]::WarpTail -or ![W605Scan]::WarpBridge -or [W605Scan]::ClockBridges -ne 1){throw 'incomplete product call-site inventory'}
$negatives=0
foreach($body in 'p.spawningDummy=true;','p.companionAdmissionSuppressed++;','M(ref p.lastStateBackpressureAt);','M(out p.enemyDummiesFrame);'){
    try{[W605Scan]::Scan("class Bad{void F(){ $body }}",'negative.cs')}
    catch{if($_.Exception.ToString() -notlike '*outside target:*'){throw};$negatives++}
}
if($negatives -ne 4){throw 'external access negative accepted'}
$core=[IO.File]::ReadAllText((Join-Path $src 'Gameplay/Combat/EtgMultiplayerEnemyReplicaAdmissionRuntimeCore.cs'))
$warpCore=[IO.File]::ReadAllText((Join-Path $src 'Session/EtgMultiplayerMidRunJoinWarpIntentCore.cs'))
$model=@'
using System;
using System.Collections.Generic;
using System.Reflection;
'@ + [Environment]::NewLine + $core + [Environment]::NewLine + $warpCore + @'
internal class EtgMultiplayerPlugin {internal class FloorDescriptor {internal bool restart,resume; internal int generation; internal byte lobbyMembers;}}
namespace Dungeonator {internal class Dungeon {internal static bool IsGenerating; internal EtgMultiplayer.Data data=new EtgMultiplayer.Data();}}
namespace EtgMultiplayer {
internal class RoomHandler {}
internal class Data {internal List<RoomHandler> rooms=new List<RoomHandler>();}
internal class PlayerController {internal RoomHandler CurrentRoom;internal bool IsFalling;}
internal class GameManager {internal static GameManager Instance=new GameManager(); internal bool IsLoadingLevel,IsFoyer;internal Dungeonator.Dungeon Dungeon=new Dungeonator.Dungeon();internal PlayerController PrimaryPlayer=new PlayerController();}
internal static class Time {internal static int frameCount;}
public sealed class W605Probe {
    sealed class Cache {
        RoomHandler room; List<RoomHandler> rooms;
        internal Action<char> observe;
        internal RoomHandler enemyDummiesRoom {get{return room;}set{if(observe!=null)observe('R');room=value;}}
        internal List<RoomHandler> enemyDummiesRooms {get{return rooms;}set{if(observe!=null)observe('L');rooms=value;}}
        internal bool canCreateEnemyDummiesThisFrame;
    }
    readonly Cache enemyLifecycleState=new Cache();
    readonly MidRunJoinWarpIntentCore midRunJoinWarpIntent=new MidRunJoinWarpIntentCore();
    sealed class WarpPort {
        readonly W605Probe owner;
        internal WarpPort(W605Probe owner){this.owner=owner;}
'@ + [W605Scan]::WarpBridge + @'
    }
    bool sessionStarted=true,pendingStartSeen,localMidRunGhostWaiting;float followLoadTimer=-1;
    static int checks;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    static long Count(EnemyReplicaAdmissionRuntimeCore c){return (long)c.GetType().GetField("companionAdmissionSuppressed",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(c);}
'@ + [W605Scan]::OwnerField + [W605Scan]::CanCreate + [W605Scan]::ClearCache + 'void WarpTail(){var port=new WarpPort(this);'+[W605Scan]::WarpTail+'}'+ @'
    public static int Run(){
        var p=new W605Probe();var q=new W605Probe();var a=p.enemyReplicaAdmission;var b=q.enemyReplicaAdmission;
        var type=a.GetType();var flags=BindingFlags.DeclaredOnly|BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        Check(type.GetFields(flags).Length==4,"field count");
        foreach(var f in type.GetFields(flags))Check(f.IsPrivate && !f.IsStatic && f.FieldType.IsPrimitive,"private primitive");
        foreach(var m in type.GetMethods(flags)){
            Check(!m.IsStatic && (m.ReturnType==typeof(void)||m.ReturnType.IsPrimitive),"no mutable return");
            foreach(var v in m.GetParameters())Check(!v.ParameterType.IsByRef,"no ref/out command");
        }
        Check(Count(a)==0 && !a.IsSpawningDummy && a.StateBackpressureAt==-100f && !a.NeedsDummyRoomCheck(-1),"defaults");
        a.RecordSuppressedCompanion();a.RecordSuppressedCompanion();Check(Count(a)==2,"two suppression paths accumulate");
        a.RecordStateBackpressure(0f);Check(a.StateBackpressureAt==0f,"zero clock");a.RecordStateBackpressure(31.75f);
        a.BeginDummySpawn();bool previous=a.IsSpawningDummy;a.BeginDummySpawn();
        try{throw new InvalidOperationException();}catch(InvalidOperationException){}finally{a.EndDummySpawn(previous);}
        Check(a.IsSpawningDummy,"restore outer scope");a.BeginDummySpawn();a.EndDummySpawn();Check(!a.IsSpawningDummy,"fresh spawn forces false");
        previous=a.IsSpawningDummy;a.BeginDummySpawn();a.EndDummySpawn(previous);Check(!a.IsSpawningDummy,"restore false");
        var gm=GameManager.Instance;var room=gm.PrimaryPlayer.CurrentRoom=new RoomHandler();var rooms=gm.Dungeon.data.rooms;rooms.Add(room);
        Time.frameCount=19;Check(p.CanCreateEnemyDummies() && !a.NeedsDummyRoomCheck(19),"fill");rooms.Clear();
        Check(p.CanCreateEnemyDummies(),"reuse within frame");Time.frameCount++;Check(!p.CanCreateEnemyDummies(),"next frame recomputes");
        gm.Dungeon.data.rooms=new List<RoomHandler>{room};Check(p.CanCreateEnemyDummies(),"list changed in same frame");
        gm.PrimaryPlayer.CurrentRoom=new RoomHandler();Check(!p.CanCreateEnemyDummies(),"room changed in same frame");
        gm.PrimaryPlayer.CurrentRoom=room;Check(p.CanCreateEnemyDummies(),"restore room");gm.Dungeon.data.rooms.Clear();
        p.midRunJoinWarpIntent.ObserveDescriptor(true,new EtgMultiplayerPlugin.FloorDescriptor{generation=2},false,false,1);
        Check(p.midRunJoinWarpIntent.Pending,"warp starts pending");p.WarpTail();Check(!p.midRunJoinWarpIntent.Pending && !a.NeedsDummyRoomCheck(-1) && p.enemyLifecycleState.enemyDummiesRoom==room && p.enemyLifecycleState.enemyDummiesRooms==gm.Dungeon.data.rooms,"hot join invalidates frame only");
        Check(!p.CanCreateEnemyDummies(),"same-frame recheck after warp");
        string writes="";p.enemyLifecycleState.observe=delegate(char k){
            Check(!a.NeedsDummyRoomCheck(-1),"invalidate before clearing references");
            if(k=='L')Check(p.enemyLifecycleState.enemyDummiesRoom==null,"room cleared before list");writes+=k;
        };
        gm.IsFoyer=true;Check(!p.CanCreateEnemyDummies() && writes=="RL" && p.enemyLifecycleState.enemyDummiesRooms==null,"foyer clears cache");
        Check(a.StateBackpressureAt==31.75f && Count(a)==2 && !a.IsSpawningDummy,"clear preserves unrelated state");
        Check(Count(b)==0 && !b.IsSpawningDummy && b.StateBackpressureAt==-100f && !b.NeedsDummyRoomCheck(-1),"second instance isolated");
        return checks;
    }
}}
'@
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/nowarn:0649,0414'
$checks=[EtgMultiplayer.W605Probe]::Run()
"PASS #2694 sources=$($files.Count) privateFields=4 pluginOwners=1 outsideWrites=0 refOut=0 mutableEscapes=0 spawnFinally=5restore+2clear clockSites=3 invalidations=2 negatives=$negatives aliasSentNegative=1 CSharp5RuntimeChecks=$checks"
