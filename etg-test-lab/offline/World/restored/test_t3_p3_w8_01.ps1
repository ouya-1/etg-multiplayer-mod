#requires -Version 7
# #2916: exercise the actual Harmony entry, emitted call and owner selection,
# before and after extraction. No game assemblies, files emitted or live endpoints.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../Gameplay/test_track_n3_state.ps1')
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$dir = 'src/Gameplay/Combat/'
$leaf = $dir + 'EtgMultiplayerCompanionTargets.cs'
$base = '20a51616a37a2ba39b9fbe31a8f0d0a2e3a7e96e'
$prior = (git --no-optional-locks --no-lazy-fetch -C $root cat-file blob ($base + ':' + $leaf)) -join [char]10
if ($LASTEXITCODE) { throw "Missing W8-01 baseline $base" }
$now = [IO.File]::ReadAllText((Join-Path $root $leaf))
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Unit([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$opts)
    if ($tree.GetRoot().ContainsDiagnostics) { throw ($tree.GetDiagnostics() -join '; ') }
    $ns = $tree.GetRoot().Members[0]
    if ($ns.Name.ToString() -cne 'EtgMultiplayer') { throw 'Wrong namespace' }
    $ns
}
function Pick($owner,[string]$name) {
    $items = @($owner.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $name -cin $_.Declaration.Variables.Identifier.ValueText })
    if ($items.Count -ne 1) { throw "Expected one $name on $($owner.Identifier)" }
    $items[0]
}
$ns = Unit $now
$stub = Pick $ns 'EtgMultiplayerPlugin'
$domain = Pick $ns 'CompanionTargetQuery'
$hook = Pick $stub 'CompanionTargetsTranspiler'
if ($ns.Members.Count -ne 2 -or $domain.Modifiers.ToString() -cne 'internal static' -or
    $stub.Members.Count -ne 1 -or $hook.Modifiers.ToString() -cne 'public static' -or
    $hook.Body.Statements.Count -ne 1 -or
    $hook.Body.Statements[0].ToString() -cne 'return CompanionTargetQuery.Rewrite(instructions);') {
    throw 'Expected standalone policy and just the original forwarding Harmony entry'
}
$projectile = (Unit ([IO.File]::ReadAllText((Join-Path $root ($dir+'EtgMultiplayerPlayerProjectileTargets.cs'))))).Members[0]
$lifecycle = (Unit ([IO.File]::ReadAllText((Join-Path $root ($dir+'EtgMultiplayerModEnemyLifecycle.cs'))))).Members[0]
$install = Pick $projectile 'InstallPlayerProjectileTargetHooks'
$edges = @($install.Body.Statements | Where-Object { $_.ToString().Contains('typeof(TargetPlayerBehavior)') })
if ($edges.Count -ne 1 -or $edges[0].Span.Start -ne $install.Body.Statements[-1].Span.Start) {
    throw 'Companion registration missing, duplicate or reordered'
}
$reset = Pick $lifecycle 'ClearEnemies'
$clear = @($reset.Body.Statements | Where-Object { $_.ToString() -ceq 'companionTargets.Clear();' })
if ($clear.Count -ne 1) { throw 'Lost companion scratch cleanup in ClearEnemies' }
$adapter = @(foreach ($name in 'companionTargets','CanQueryCompanionReplicas','GetCompanionReplicaTargets') {
    (Pick $projectile $name).ToString()
}) -join [char]10
$fixture = @'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;

namespace HarmonyLib {
    public static class AccessTools {
        const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public static MethodInfo Method(Type t,string n,Type[] args=null) {
            return args==null ? t.GetMethod(n,Flags) : t.GetMethod(n,Flags,null,args,null);
        }
        public static FieldInfo Field(Type t,string n) { return t.GetField(n,Flags); }
    }
    public class HarmonyMethod {
        public readonly MethodInfo Info;
        public HarmonyMethod(Type type,string name) { Info=AccessTools.Method(type,name); }
    }
    public class Harmony {
        public MethodInfo Original,Handler;
        public void Patch(MethodInfo original,HarmonyMethod transpiler) { Original=original;Handler=transpiler.Info; }
    }
    public struct ExceptionBlock { public Type ExceptionType; }
    public class CodeInstruction {
        public OpCode opcode; public object operand;
        public readonly List<Label> labels = new List<Label>();
        public readonly List<ExceptionBlock> blocks = new List<ExceptionBlock>();
        public CodeInstruction(OpCode op,object arg=null) { opcode=op;operand=arg; }
        public bool Calls(MethodInfo m) {
            if(m==null)throw new ArgumentNullException("m");
            return (opcode==OpCodes.Call || opcode==OpCodes.Callvirt) && Equals(operand,m);
        }
    }
}
public class UnityObject {
    public bool Destroyed;
    public static bool operator ==(UnityObject a,UnityObject b) {
        if(ReferenceEquals(a,null))return ReferenceEquals(b,null) || b.Destroyed;
        if(ReferenceEquals(b,null))return a.Destroyed;
        return ReferenceEquals(a,b);
    }
    public static bool operator !=(UnityObject a,UnityObject b) { return !(a==b); }
    public override bool Equals(object x) { return ReferenceEquals(this,x); }
    public override int GetHashCode() { return base.GetHashCode(); }
}
public class PlayerController : UnityObject {}
public class AIActor : UnityObject { public PlayerController CompanionOwner; }
public class BehaviorBase { protected AIActor m_aiActor; protected BehaviorBase(AIActor a){m_aiActor=a;} }
public class TargetPlayerBehavior : BehaviorBase { public TargetPlayerBehavior(AIActor a):base(a){} public void Update(){} }
public class GameManager {
    public static readonly GameManager Current = new GameManager();
    public static int Reads;
    public static GameManager Instance { get { Reads++;return Current; } }
    public PlayerController PrimaryPlayer=new PlayerController();
}
namespace Dungeonator {
    public class RoomHandler {
        public enum ActiveEnemyType { All, RoomClear }
        public List<AIActor> Native=new List<AIActor>();
        public readonly AIActor Replica=new AIActor();
        public int NativeCalls; public ActiveEnemyType LastType;
        public List<AIActor> GetActiveEnemies(ActiveEnemyType t) { NativeCalls++;LastType=t;return Native; }
        public void GetActiveEnemies(ActiveEnemyType t,ref List<AIActor> result) { throw new NotSupportedException(); }
    }
    public class OtherRoom { public List<AIActor> GetActiveEnemies(RoomHandler.ActiveEnemyType t){throw new NotSupportedException();} }
}
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin : UnityObject {
    public static EtgMultiplayerPlugin Instance;
    bool started,client;
    int startedReads,clientReads,lookupCalls;
    bool sessionStarted { get { startedReads++;return started; } }
    bool IsClient { get { clientReads++;return client; } }
    List<AIActor> PlayerReplicaRoomTargets(RoomHandler room,List<AIActor> into) {
        lookupCalls++;into.Clear();into.Add(room.Replica);return into;
    }
    __ADAPTER__
    void FixtureInstall(Harmony harmony) { __EDGE__ }
    void FixtureReset() { __CLEAR__ }
    delegate List<AIActor> Call(TargetPlayerBehavior behavior,RoomHandler room,RoomHandler.ActiveEnemyType type);
    static int checks;
    static void Check(bool ok,string label) { if(!ok)throw new Exception(label);checks++; }
    static Call CompileCall() {
        var h=new Harmony();new EtgMultiplayerPlugin().FixtureInstall(h);
        Check(h.Original==typeof(TargetPlayerBehavior).GetMethod("Update") &&
            h.Handler==typeof(EtgMultiplayerPlugin).GetMethod("CompanionTargetsTranspiler"),"original Harmony target and handler");
        var rewrite=(Func<IEnumerable<CodeInstruction>,IEnumerable<CodeInstruction>>)Delegate.CreateDelegate(
            typeof(Func<IEnumerable<CodeInstruction>,IEnumerable<CodeInstruction>>),h.Handler);
        Type kind=typeof(RoomHandler.ActiveEnemyType);
        MethodInfo exact=AccessTools.Method(typeof(RoomHandler),"GetActiveEnemies",new[]{kind});
        MethodInfo byRef=AccessTools.Method(typeof(RoomHandler),"GetActiveEnemies",new[]{kind,typeof(List<AIActor>).MakeByRefType()});
        var other=new CodeInstruction(OpCodes.Callvirt,AccessTools.Method(typeof(OtherRoom),"GetActiveEnemies"));
        var overload=new CodeInstruction(OpCodes.Callvirt,byRef);
        var token=new CodeInstruction(OpCodes.Ldftn,exact);
        var tail=new CodeInstruction(OpCodes.Nop);
        var first=new CodeInstruction(OpCodes.Callvirt,exact);var second=new CodeInstruction(OpCodes.Call,exact);
        var dm=new DynamicMethod("Query",typeof(List<AIActor>),new[]{typeof(TargetPlayerBehavior),typeof(RoomHandler),kind},
            typeof(EtgMultiplayerPlugin).Module,true);
        ILGenerator il=dm.GetILGenerator();
        Label[] labels={il.DefineLabel(),il.DefineLabel(),il.DefineLabel()};
        ExceptionBlock[] blocks={new ExceptionBlock{ExceptionType=typeof(ArgumentException)},
            new ExceptionBlock{ExceptionType=typeof(InvalidOperationException)}};
        first.labels.AddRange(labels.Take(2)); first.blocks.AddRange(blocks);
        second.labels.Add(labels[2]); second.blocks.Add(blocks[1]);
        var output=rewrite(new[]{other,first,overload,token,second,tail}).ToArray();
        Check(output.Length==10 && output[0]==other && output[4]==overload && output[5]==token && output[9]==tail,
            "same-name other owner, by-ref overload and non-call opcode pass through by identity");
        for(int run=0;run<2;run++) {
            int at=run==0 ? 1 : 6; var self=output[at];var field=output[at+1];var call=output[at+2];
            Check(self.opcode==OpCodes.Ldarg_0 && self.operand==null &&
                self.labels.SequenceEqual(run==0 ? labels.Take(2) : labels.Skip(2)) &&
                self.blocks.SequenceEqual(run==0 ? blocks : blocks.Skip(1)), "ldarg.0 inherits labels/blocks, in order");
            Check(field.opcode==OpCodes.Ldfld && Equals(field.operand,AccessTools.Field(typeof(BehaviorBase),"m_aiActor")) &&
                field.labels.Count==0 && field.blocks.Count==0 && call.labels.Count==0 && call.blocks.Count==0,"exact field; no duplicated metadata");
            MethodInfo m=call.operand as MethodInfo;
            Check(call.opcode==OpCodes.Call && m!=null && m.IsStatic && m.DeclaringType.FullName=="EtgMultiplayer.__OWNER__" &&
                m.ReturnType==typeof(List<AIActor>) && m.GetParameters().Select(p=>p.ParameterType).SequenceEqual(
                    new[]{typeof(RoomHandler),kind,typeof(AIActor)}),"static replacement stack contract");
        }
        // Execute the three replacement instructions with the original room/type stack.
        il.Emit(OpCodes.Ldarg_1);il.Emit(OpCodes.Ldarg_2);
        il.Emit(output[1].opcode);il.Emit(output[2].opcode,(FieldInfo)output[2].operand);
        il.Emit(output[3].opcode,(MethodInfo)output[3].operand);il.Emit(OpCodes.Ret);
        return (Call)dm.CreateDelegate(typeof(Call));
    }
    static void Native(Call q,EtgMultiplayerPlugin p,AIActor actor,RoomHandler room,int s,int c,int g,string label) {
        Instance=p;GameManager.Reads=0;
        if(!ReferenceEquals(p,null)){p.startedReads=0;p.clientReads=0;}
        int before=room.NativeCalls, prior=ReferenceEquals(p,null)?0:p.lookupCalls;
        var result=q(new TargetPlayerBehavior(actor),room,RoomHandler.ActiveEnemyType.RoomClear);
        Check(ReferenceEquals(result,room.Native) && room.NativeCalls==before+1 && room.LastType==RoomHandler.ActiveEnemyType.RoomClear,
            label+": native identity/enum");
        Check(GameManager.Reads==g && (ReferenceEquals(p,null) || (p.startedReads==s && p.clientReads==c && p.lookupCalls==prior)),
            label+": short-circuit, no replica lookup");
    }
    public static int Main() {
        var q=CompileCall();var a=new RoomHandler();var b=new RoomHandler();
        var owner=GameManager.Current.PrimaryPlayer;var local=new AIActor{CompanionOwner=owner};
        var behavior=new TargetPlayerBehavior(local);
        var p=new EtgMultiplayerPlugin{client=true};
        Native(q,null,local,a,0,0,0,"no plugin");
        Native(q,new EtgMultiplayerPlugin{Destroyed=true,started=true,client=true},local,a,0,0,0,"destroyed plugin");
        Native(q,p,local,a,1,0,0,"client outside session");
        p.started=true;p.client=false;Native(q,p,local,a,1,1,0,"host in session");
        p.client=true;Native(q,p,null,a,1,1,0,"missing actor");
        Native(q,p,new AIActor{CompanionOwner=owner,Destroyed=true},a,1,1,0,"destroyed actor");
        Native(q,p,new AIActor(),a,1,1,0,"missing owner");
        Native(q,p,new AIActor{CompanionOwner=new PlayerController{Destroyed=true}},a,1,1,0,"destroyed owner");
        var foreign=new AIActor{CompanionOwner=new PlayerController()};
        a.Native=null;Native(q,p,foreign,a,1,1,1,"remote owner, null native result");
        int native=a.NativeCalls;
        var scratch=q(behavior,a,RoomHandler.ActiveEnemyType.RoomClear);
        Check(scratch.Count==1 && scratch[0]==a.Replica && a.NativeCalls==native && p.lookupCalls==1,"local companion queries replicas");
        scratch.Add(local);
        Native(q,p,foreign,a,1,1,1,"native fallback after a replica query");
        Check(scratch.Count==2,"native query leaves scratch intact");
        Check(ReferenceEquals(scratch,q(behavior,b,RoomHandler.ActiveEnemyType.All)) && scratch.Count==1 && scratch[0]==b.Replica,
            "same plugin reuses and refills list in another room");
        var other=new EtgMultiplayerPlugin{started=true,client=true};Instance=other;
        var separate=q(behavior,a,RoomHandler.ActiveEnemyType.All);
        Check(!ReferenceEquals(scratch,separate) && separate[0]==a.Replica && scratch[0]==b.Replica,"distinct plugin instances never alias");
        p.FixtureReset();Check(scratch.Count==0 && separate.Count==1,"owner-scoped floor cleanup");
        Instance=p;
        for(int i=0;i<512;i++)q(behavior,a,RoomHandler.ActiveEnemyType.All);
        long before=GC.GetAllocatedBytesForCurrentThread();List<AIActor> last=null;
        for(int i=0;i<8192;i++)last=q(behavior,b,RoomHandler.ActiveEnemyType.RoomClear);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Check(bytes==0 && ReferenceEquals(last,scratch) && last.Count==1 && last[0]==b.Replica,"warm query reuses the cleared list");
        Console.WriteLine("checks={0} failures=0 warmQueries=8192 bytes={1}",checks,bytes);
        return 0;
    }
}}
'@
$fixture = $fixture.Replace('__EDGE__',$edges[0].ToString()).Replace('__CLEAR__',$clear[0].ToString())
foreach ($version in 'baseline','candidate') {
    if ($version -ceq 'baseline') { $unit=$prior; $hostMembers=''; $owner='EtgMultiplayerPlugin' }
    else { $unit=$now; $hostMembers=$adapter; $owner='CompanionTargetQuery' }
    $run = Invoke-N3Fixture @($unit,$fixture.Replace('__ADAPTER__',$hostMembers).Replace('__OWNER__',$owner)) 'EtgMultiplayer.EtgMultiplayerPlugin'
    if ($run.ExitCode -ne 0) { throw "$version probe failed: $($run.ExitCode)" }
    "$version $($run.Lines -join '; ')"
}
'T3-P3-W8-01 PASS: C# 5; mock Unity/Harmony, rewritten IL executed in memory.'
