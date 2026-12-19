#requires -Version 7.0
# D11 / #2863: full product leaf and real role, post scope and journal; no game assemblies or file outputs.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../..')).Path
function Read-Local($path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
function One($source, $pattern) {
    $m = [regex]::Matches($source, $pattern)
    if ($m.Count -ne 1) { throw "Expected one product declaration: $pattern" }
    $m[0].Value
}
$leaf = Read-Local 'src/Presentation/EtgMultiplayerMeduziAudio.cs'
$session = Read-Local 'src/Session/EtgMultiplayerSession.cs'
$capture = Read-Local 'src/Presentation/EtgMultiplayerAuthoredAudioCapture.cs'
$role = One $session '(?ms)^        private sealed class SessionRoleView : IEtgSessionRoleView.*?^        \}'
$factory = One $session '(?m)^        private IEtgSessionRoleView CreateSessionRoleView\(\) [^\r\n]+'
$scope = One $capture '(?ms)^        private sealed class AuthoredAudioPostScopeCore\b.*?^        \}'
$group = One $capture '(?m)^        private const string AuthoredAudioSwitchGroup = [^;]+;'
$kind = One (Read-Local 'src/Presentation/EtgMultiplayerAuthoredAudioDelivery.cs') '(?m)^        internal const byte Open = [^;\n]+\bSwitch = [^;]+;'
$logger = One (Read-Local 'src/Diagnostics/EtgMultiplayerRoomVisibilityDiagnostics.cs') '(?m)^        void IEtgDiagnosticsSink\.LogBoth\([^\r\n]+'
$context = Read-Local 'src/Runtime/EtgPluginContext.cs'
$journal = Read-Local 'src/Presentation/EtgMultiplayerAuthoredAudioJournal.cs'
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
namespace UnityEngine {
    public class Object {
        public bool Dead;
        public static bool operator ==(Object a,Object b) {
            if (ReferenceEquals(a,null)) return ReferenceEquals(b,null)||b.Dead;
            if (ReferenceEquals(b,null)) return a.Dead;
            return ReferenceEquals(a,b);
        }
        public static bool operator !=(Object a,Object b) { return !(a==b); }
        public override bool Equals(object o) { return ReferenceEquals(this,o); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public struct Vector2 {}
    public struct Vector3 { public float x,y,z; }
    public class Transform { public Vector3 position; }
    public class Component : Object {
        public AIActor ParentActor; public int Lookups;
        public T GetComponentInParent<T>() where T:class { Lookups++; return ParentActor as T; }
    }
    public class GameObject : Object {
        public AIBulletBank Bank; public int Lookups; public Transform transform=new Transform();
        public T GetComponentInParent<T>() where T:class { Lookups++;return Bank as T; }
    }
}
public class AIActor : Component { public string EnemyGuid; }
public class AIBulletBank : Component {
    public AIActor aiActor;
    public void CreateProjectileFromBank(Vector2 p,float a,string b,string c,bool d,bool e,bool f) {}
    public void CreateProjectileFromBank(Vector2 p,float a,string b,string c,bool d,bool e) {}
    public void PostWwiseEvent() {}
}
public class GenericIntroDoer : Component { public void InvariantUpdate() {} }
public static class AkSoundEngine {
    public static int N; public static string Name; public static GameObject Emitter;
    public static uint PostEvent(string name,GameObject emitter) { N++;Name=name;Emitter=emitter;return 0xf000000bu; }
    public static uint PostEvent(uint id,GameObject emitter) { throw new Exception("wrong native overload"); }
    public static int SetSwitch(string group,string state,GameObject emitter) { return 0; }
    public static int SetSwitch(uint group,string state,GameObject emitter) { return 0; }
}
namespace HarmonyLib {
    public static class AccessTools {
        const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.FlattenHierarchy;
        public static MethodInfo Method(Type t,string n) { return t.GetMethod(n,F); }
        public static MethodInfo Method(Type t,string n,Type[] a) { return t.GetMethod(n,F,null,a,null); }
    }
    public class HarmonyMethod {
        public Type Owner; public MethodInfo Method;
        public HarmonyMethod(Type t,string n) { Owner=t;Method=AccessTools.Method(t,n); }
    }
    public class Harmony {
        internal class Row { internal MethodInfo Target; internal HarmonyMethod Post,Transpile; }
        internal List<Row> Rows=new List<Row>();
        public void Patch(MethodInfo target,HarmonyMethod postfix=null,HarmonyMethod transpiler=null) {
            Rows.Add(new Row { Target=target,Post=postfix,Transpile=transpiler });
        }
    }
    public class CodeInstruction {
        public OpCode opcode; public object operand;
        public List<int> labels=new List<int>(),blocks=new List<int>();
        public CodeInstruction(OpCode code,object value=null) { opcode=code;operand=value; }
    }
}
namespace EtgMultiplayer {
    static class AuthoredAudioDeliveryWire { /*WIRE*/ }
    public partial class EtgMultiplayerPlugin : UnityEngine.Object, IEtgDiagnosticsSink {
        /*ROLE*/ /*FACTORY*/ /*LOG*/ /*SCOPE*/ /*GROUP*/
        enum LinkState { Idle, Connected }
        LinkState link; bool hosting,client,sessionStarted; byte mySlot; uint sessionEpoch; int myFloor,hostFloorCounter;
        bool IsClient { get { return client; } }
        static EtgMultiplayerPlugin Instance;
        class Derived : EtgMultiplayerPlugin {}
        class Rejected : Exception { public Rejected(string name):base(name){} }
        class ObserverFailure : Exception {}
        static int checks;
        static void Check(bool ok,string name) { ++checks; if(!ok) throw new Rejected(name); }
        readonly List<string> logs=new List<string>();
        void LogBoth(string message){logs.Add(message);}

        static int authored; static string eventArg; static GameObject emitterArg; static UnityEngine.Object sourceArg; static int siteArg;
        static uint PostAuthoredAudio(string n,GameObject e,UnityEngine.Object s,int site){
            authored++;eventArg=n;emitterArg=e;sourceArg=s;siteArg=site;return 0xc0000002u;
        }
        struct AuthoredAudioOrigin { public EtgMultiplayerPlugin plugin; public uint createdMs; public float x,y,z; public bool positionKnown; }
        struct AuthoredAudioEnemyOwner { public object state; }
        struct AuthoredAudioEmitterOwner { public object lease; }
        readonly AuthoredAudioPostScopeCore authoredAudioPostScope=new AuthoredAudioPostScopeCore();
        readonly AuthoredAudioJournal<string> authoredAudioJournal=new AuthoredAudioJournal<string>();
        static int authoredAudioNativePlaybackDepth; static bool hasLease=true;
        bool validOrigin=true,validOwner=true,throwObservation,dropObservation,nest;
        int origins,owners,observed; uint started;
        AuthoredAudioOrigin CaptureAuthoredAudioOrigin(){
            origins++;started=unchecked((uint)Environment.TickCount);
            return new AuthoredAudioOrigin{plugin=validOrigin?this:null};
        }
        AuthoredAudioEnemyOwner CaptureAuthoredAudioEnemyOwner(AIBulletBank b,int site){
            owners++;Check(site==4,"switch owner site");return new AuthoredAudioEnemyOwner{state=validOwner?b:null};
        }
        static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(GameObject e){
            return new AuthoredAudioEmitterOwner{lease=hasLease?e:null};
        }
        void ObserveAuthoredAudio(AuthoredAudioOrigin o,string state,GameObject e,AIBulletBank b,int site,uint id,
            AuthoredAudioEnemyOwner owner,AuthoredAudioEmitterOwner eo,ulong seq,byte kind) {
            observed++;
            Check(authoredAudioPostScope.HasPostsInFlight,"switch BeginPost");
            Check(o.plugin==this && o.positionKnown && o.x==-3f && o.y==1.5f && o.z==8f &&
                  unchecked(o.createdMs-started)<=unchecked((uint)Environment.TickCount-started),"switch origin");
            Check(ReferenceEquals(b,e.Bank)&&ReferenceEquals(owner.state,b) && ReferenceEquals(eo.lease,hasLease?e:null)
                  && site==4 && id==0u && kind==5 && seq!=0,"switch arguments");
            Check(hasLease?authoredAudioJournal.Count>0:authoredAudioJournal.Count==0,"switch reserved");
            if(nest) {
                nest=false;
                MeduziBankAudioSwitchPostfix("WPN_Guns","inside",e);
                ulong first; string item;
                Check(authoredAudioPostScope.HasPostsInFlight && !authoredAudioJournal.TryPeek(out first,out item),"nested pending head");
            }
            if(throwObservation) throw new ObserverFailure();
            if(hasLease && !dropObservation) Check(authoredAudioJournal.Complete(seq,state),"complete reserved sequence");
        }

        static void Hooks() {
            var h=new Harmony(); new Derived().InstallMeduziBankAudio(h);
            Type p=typeof(EtgMultiplayerPlugin), b=typeof(AIBulletBank), g=typeof(GameObject), s=typeof(string);
            var post=typeof(AkSoundEngine).GetMethod("PostEvent",new Type[]{s,g});
            var entry=p.GetMethod("MeduziBankPostEvent",new Type[]{s,g,typeof(Component)});
            var il=p.GetMethod("MeduziBankAudioTranspiler"); var sw=p.GetMethod("MeduziBankAudioSwitchPostfix",new Type[]{s,s,g});
            Check(entry!=null&&entry.IsStatic&&entry.ReturnType==typeof(uint)&&il!=null&&sw!=null&&sw.IsStatic,"shell ABI");
            var targets=new MethodInfo[]{b.GetMethod("CreateProjectileFromBank",new Type[]{typeof(Vector2),typeof(float),s,s,typeof(bool),typeof(bool),typeof(bool)}),
                b.GetMethod("PostWwiseEvent"),typeof(AkSoundEngine).GetMethod("SetSwitch",new Type[]{s,s,g}),typeof(GenericIntroDoer).GetMethod("InvariantUpdate")};
            Check(h.Rows.Count==4,"install count");
            for(int i=0;i<4;i++) {
                var row=h.Rows[i]; var method=i==2?row.Post:row.Transpile;
                MethodInfo expected=i==2?sw:il;
                // GetType() reflects the inherited static handler through Derived; compare the actual definition.
                Check(row.Target==targets[i] && method!=null && method.Owner==typeof(Derived) && method.Method!=null
                    && method.Method.Module==expected.Module && method.Method.MetadataToken==expected.MetadataToken
                    && (i==2?row.Transpile:row.Post)==null,"install["+i+"]");
            }
            var other=typeof(AkSoundEngine).GetMethod("PostEvent",new Type[]{typeof(uint),g});
            OpCode[] ops={OpCodes.Nop,OpCodes.Call,OpCodes.Callvirt,OpCodes.Call,OpCodes.Ldftn,OpCodes.Call};
            object[] args={null,post,post,other,post,post};
            var src=new CodeInstruction[ops.Length];
            for(int i=0;i<src.Length;i++) { src[i]=new CodeInstruction(ops[i],args[i]);
                src[i].labels.Add(i);src[i].labels.Add(i+10);src[i].blocks.Add(i+20);src[i].blocks.Add(i+30); }
            var output=new List<CodeInstruction>(MeduziBankAudioTranspiler(src));
            Check(output.Count==src.Length+2,"IL length");
            int j=0;
            for(int i=0;i<src.Length;i++) {
                var a=output[j++];
                if(i!=1&&i!=5) {Check(ReferenceEquals(a,src[i]) && a.opcode==ops[i] && Equals(a.operand,args[i]),"untouched IL");continue;}
                Check(a.opcode==OpCodes.Ldarg_0 && a.operand==null && a.labels.Count==0 && a.blocks.Count==0,"ldarg.0");
                a=output[j++];
                Check(a.opcode==OpCodes.Call && Equals(a.operand,entry) && !ReferenceEquals(a,src[i]),"replacement ABI");
                Check(a.labels.Count==2 && a.labels[0]==i && a.labels[1]==i+10 &&
                      a.blocks.Count==2 && a.blocks[0]==i+20 && a.blocks[1]==i+30,"IL metadata");
            }
        }
        // 0 native passthrough, 1 relay-only, 2 authored capture. Native/audio adapters deliberately return distinct high uints.
        static void Event(string n,Component src,GameObject e,int path,bool log){
            int beforeNative=AkSoundEngine.N,beforeAuthored=authored; var p=Instance;
            int beforeLogs=ReferenceEquals(p,null)?0:p.logs.Count;
            uint result=MeduziBankPostEvent(n,e,src);
            Check(result==(path==0?0xf000000bu:path==1?0u:0xc0000002u) && AkSoundEngine.N==beforeNative+(path==0?1:0) &&
                authored==beforeAuthored+(path==2?1:0),n);
            if(path==0)Check(AkSoundEngine.Name==n && ReferenceEquals(AkSoundEngine.Emitter,e),"native arguments");
            if(path==2)Check(eventArg==n && ReferenceEquals(emitterArg,e) && ReferenceEquals(sourceArg,src) && siteArg==4,"event arguments");
            if(!ReferenceEquals(p,null))Check(p.logs.Count==beforeLogs+(log?1:0) && (!log||p.logs[beforeLogs]=="meduzi bank audio host kind=event event="+n),"event trace");
        }
        static void Events(AIActor med,AIActor ordinary,GameObject e){
            var bank=new AIBulletBank{aiActor=med,ParentActor=ordinary};
            var intro=new GenericIntroDoer{ParentActor=med};
            var p=new EtgMultiplayerPlugin(); Instance=null;
            Event("missing plugin",bank,e,2,false);
            Instance=p; Event("idle event",intro,e,2,true);
            p.hosting=true;Event("host bank",bank,e,2,true);
            p.hosting=false;p.client=true;Event("client bank",bank,e,1,false);Event("client intro",intro,e,1,false);
            bank.aiActor=ordinary; bank.ParentActor=med; Event("ordinary bank",bank,e,0,false);
            bank.aiActor=null;Event("bank has no actor",bank,e,0,false);
            intro.ParentActor=ordinary;Event("ordinary intro",intro,e,0,false);Event("no source",null,null,0,false);
            bank.aiActor=med;p.Dead=true;Event("destroyed plugin",bank,e,2,false);
            p.Dead=false;bank.aiActor=ordinary;bank.Dead=true;Event("destroyed source",bank,e,0,false);
        }
        void Drain(ulong want,string name){
            ulong id; string state;
            Check(authoredAudioJournal.TryPeek(out id,out state)&&id==want&&state==name&&authoredAudioJournal.Acknowledge(id),"journal delivery order");
        }
        static void Switches(AIActor med,AIActor ordinary,GameObject e){
            const string group="WPN_Guns";
            var p=new EtgMultiplayerPlugin(); var q=new EtgMultiplayerPlugin(); var b=e.Bank;
            Instance=null;MeduziBankAudioSwitchPostfix(group,"absent",e);
            Instance=p; MeduziBankAudioSwitchPostfix(group,"idle",e); Check(e.Lookups==0&&p.origins==0,"idle switch gate");
            p.client=true;MeduziBankAudioSwitchPostfix(group,"client",e);Check(e.Lookups==0&&p.origins==0,"client switch gate");
            p.client=false;p.hosting=true;
            MeduziBankAudioSwitchPostfix("wpn_guns","other",e); MeduziBankAudioSwitchPostfix(group,"null",null);
            e.Dead=true;MeduziBankAudioSwitchPostfix(group,"dead",e);e.Dead=false;Check(e.Lookups==0&&p.origins==0,"group/emitter gate");
            e.Bank=null;MeduziBankAudioSwitchPostfix(group,"no-bank",e);
            e.Bank=b;b.aiActor=null;MeduziBankAudioSwitchPostfix(group,"no-actor",e);
            b.aiActor=med;b.Dead=true;MeduziBankAudioSwitchPostfix(group,"dead-bank",e);b.Dead=false;
            Check(e.Lookups==3&&p.origins==0,"bank/actor gate");
            p.validOrigin=false; MeduziBankAudioSwitchPostfix(group,"origin",e); p.validOrigin=true;
            authoredAudioNativePlaybackDepth=1; MeduziBankAudioSwitchPostfix(group,"replay",e);authoredAudioNativePlaybackDepth=0;
            Check(p.origins==2&&p.owners==0&&p.observed==0,"origin/playback gate");
            p.validOwner=false;MeduziBankAudioSwitchPostfix(group,"owner",e);p.validOwner=true;
            Check(p.owners==1&&p.observed==0,"owner gate");
            b.aiActor=ordinary;MeduziBankAudioSwitchPostfix(group,"other actor",e);
            Check(p.observed==1&&p.logs.Count==0,"ordinary switch capture");p.Drain(1,"other actor");
            Check(!p.authoredAudioPostScope.HasPostsInFlight,"switch EndPost");
            b.aiActor=med; p.throwObservation=true;
            try{MeduziBankAudioSwitchPostfix(group,"throws",e);Check(false,"observer exception swallowed");}catch(ObserverFailure){}
            p.throwObservation=false;
            Check(!p.authoredAudioPostScope.HasPostsInFlight&&p.authoredAudioJournal.Count==0&&p.logs.Count==0,"throwing observer cleanup");
            p.dropObservation=true;MeduziBankAudioSwitchPostfix(group,"drop",e);p.dropObservation=false;
            Check(p.authoredAudioJournal.Count==0&&!p.authoredAudioPostScope.HasPostsInFlight,"dropped observation cleanup");
            hasLease=false;MeduziBankAudioSwitchPostfix(group,"no-lease",e);hasLease=true;
            Check(p.observed==4&&p.authoredAudioJournal.Count==0&&p.logs.Count==2,"unleased observation");
            p.nest=true;MeduziBankAudioSwitchPostfix(group,"outside",e);
            p.Drain(5,"outside");p.Drain(6,"inside");
            Check(p.logs.Count==4&&p.logs[2]=="meduzi bank audio host kind=switch state=inside"
                &&p.logs[3]=="meduzi bank audio host kind=switch state=outside"&&!p.authoredAudioPostScope.HasPostsInFlight,"switch trace");
            Instance=q;q.client=true;MeduziBankAudioSwitchPostfix(group,"q-client",e);
            Instance=p;p.hosting=false;MeduziBankAudioSwitchPostfix(group,"p-idle",e);
            Check(q.origins==0&&p.observed==6,"live roles");
            Instance=q;q.client=false;q.hosting=true;MeduziBankAudioSwitchPostfix(group,"q-host",e);
            q.Drain(1,"q-host");Check(p.authoredAudioJournal.Count==0&&q.observed==1,"per-instance journal");
        }
        static void QuietPaths(AIBulletBank ordinary,AIBulletBank med,GameObject e,int count){
            for(int i=0;i<count;i++){
                MeduziBankPostEvent("ordinary",e,ordinary);
                MeduziBankPostEvent("relayed",e,med);
                MeduziBankAudioSwitchPostfix("WPN_Guns","ignored",e);
            }
        }
        public static string Probe(){
            try {
                Hooks();var med=new AIActor{EnemyGuid="c367f00240a64d5d9f3c26484dc35833"};var ordinary=new AIActor{EnemyGuid="other"};
                var e=new GameObject{Bank=new AIBulletBank{aiActor=med}};e.transform.position=new Vector3{x=-3,y=1.5f,z=8};
                Events(med,ordinary,e);Switches(med,ordinary,e);
                Instance=new EtgMultiplayerPlugin{client=true};
                var plainBank=new AIBulletBank{aiActor=ordinary};var medBank=new AIBulletBank{aiActor=med};
                QuietPaths(plainBank,medBank,e,8192);
                long before=GC.GetAllocatedBytesForCurrentThread();
                QuietPaths(plainBank,medBank,e,32768);
                long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
                Check(bytes==0,"quiet path allocations");
                return "PASS D11: "+checks+" C#5 checks; 4 Harmony registrations, exact IL, 3 event paths and switch journal/exception/nesting; 32768 warmed quiet-path triples="+bytes+" B (CoreCLR fixture).";
            } catch(Rejected r) { return "REJECT: "+r.Message; }
        }
    }
}
'@
$fixture=$fixture.Replace('/*ROLE*/',$role).Replace('/*FACTORY*/',$factory).Replace('/*LOG*/',$logger).Replace('/*SCOPE*/',$scope).Replace('/*GROUP*/',$group).Replace('/*WIRE*/',$kind)
# Emit to memory only. Every mutation gets a new assembly, so fixture state never spills between runs.
$parse=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -File -Filter '*.dll' | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName) })
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
function Exercise($label,$candidate,$expect) {
    $trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach($s in $candidate,$context,$journal,$fixture){[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$parse)})
    $comp=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(('D11_'+[Guid]::NewGuid().ToString('N')),$trees,$refs,$options)
    $stream=[IO.MemoryStream]::new()
    try {
        $result=$comp.Emit($stream)
        if(!$result.Success){throw "C#5 compile ($label): $($result.Diagnostics -join [Environment]::NewLine)"}
        $asm=[Reflection.Assembly]::Load($stream.ToArray())
        $observed=$asm.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true).GetMethod('Probe').Invoke($null,$null)
        if($null -eq $expect) { if(!$observed.StartsWith('PASS D11:')){throw "$label : $observed"} }
        elseif($observed -cne "REJECT: $expect") { throw "$label expected '$expect', got '$observed'" }
        "$label : $observed"
    } finally {$stream.Dispose()}
}
Exercise 'product' $leaf $null
$mutations=@(
    @('SetSwitch overload','{ typeof(string), typeof(string), typeof(GameObject) }','{ typeof(uint), typeof(string), typeof(GameObject) }','install[2]'),
    @('lexical installer','Patch(setSwitch, postfix: new HarmonyMethod(GetType()','Patch(setSwitch, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin)','install[2]'),
    @('source argument','OpCodes.Ldarg_0','OpCodes.Ldarg_1','ldarg.0'),
    @('labels','replacement.labels.AddRange(instruction.labels);','','IL metadata'),
    @('exception blocks','replacement.blocks.AddRange(instruction.blocks);','','IL metadata'),
    @('wrong opcode','instruction.opcode == OpCodes.Call','instruction.opcode != OpCodes.Nop','IL length'),
    @('idle is not client','if (plugin.IsClient) return 0;','if (!plugin.hosting) return 0;','idle event'),
    @('site 4','PostAuthoredAudio(eventName, emitter, source, 4)','PostAuthoredAudio(eventName, emitter, source, 3)','event arguments'),
    @('no direct bank actor','bank != null ? bank.aiActor :','bank != null ? bank.GetComponentInParent<AIActor>() :','missing plugin'),
    @('hosting is not nonclient','!role.Hosting','role.IsClient','idle switch gate'),
    @('switch group','!authoredGroup','false','group/emitter gate'),
    @('role allocated per switch','if (plugin.meduziBankSwitchRole == null)','if (plugin != null)','quiet path allocations'),
    @('reserve','if (hasLease) authoredAudioJournal.Reserve(sequence);','','switch reserved'),
    @('begin','authoredAudioPostScope.BeginPost();','','switch BeginPost'),
    @('end','authoredAudioPostScope.EndPost();','','switch EndPost'),
    @('cancel','if (hasLease) authoredAudioJournal.Cancel(sequence);','','throwing observer cleanup'),
    @('trace audience','if (meduzi) sink.LogBoth','if (!meduzi) sink.LogBoth','ordinary switch capture')
)
foreach($m in $mutations) {
    # Exact, unique source anchors. A compile error or a different assertion is not a rejected mutation.
    if($leaf.IndexOf($m[1],[StringComparison]::Ordinal) -lt 0 -or $leaf.IndexOf($m[1],[StringComparison]::Ordinal) -ne $leaf.LastIndexOf($m[1],[StringComparison]::Ordinal)) {throw "Mutation anchor: $($m[0])"}
    Exercise $m[0] $leaf.Replace($m[1],$m[2]) $m[3]
}
"PASS D11: $($mutations.Count)/$($mutations.Count) in-memory negative controls rejected at their intended assertions; offline only."
