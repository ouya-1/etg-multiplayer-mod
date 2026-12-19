#requires -Version 7.0
# Exercise the actual transpiler, Harmony shell and both native entries offline.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../..')).Path
$leaf = Join-Path $root 'src/Gameplay/ItemsAndOther/Quest/EtgMultiplayerChallengeReveal.cs'
$core = Join-Path $root 'src/Session/EtgMultiplayerSessionAuthorityCore.cs'
$access = Join-Path $root 'src/Session/EtgMultiplayerSessionAuthorityAccess.cs'
# Project the genuine authority field and session-start view. Identity/transport
# ports colocated in this file are not part of the personal reveal contract.
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($access), $parse)
$owner = @($tree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
    $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Parent.Name.ToString() -ceq 'EtgMultiplayer'
})
if ($owner.Count -ne 1) { throw 'Expected one session authority owner' }
$field = @($owner[0].Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'sessionAuthority' })
$started = @($owner[0].Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and $_.Identifier.ValueText -cin @('sessionStarted','hosting') })
if ($field.Count -ne 1 -or $started.Count -ne 2 -or @($started.Identifier.ValueText | Sort-Object -Unique).Count -ne 2) { throw 'Expected the actual authority field, session-start and hosting views' }
$accessSource = 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $field[0].ToString() + (($started | ForEach-Object ToString) -join [Environment]::NewLine) + '} }'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
using HarmonyLib;

namespace UnityEngine {
    public class GameObject {}
    public class Object {
        public bool Dead;
        public static bool operator ==(Object a,Object b) {
            bool x=ReferenceEquals(a,null)||a.Dead, y=ReferenceEquals(b,null)||b.Dead;
            return (x&&y)||ReferenceEquals(a,b);
        }
        public static bool operator !=(Object a,Object b) { return !(a==b); }
        public override bool Equals(object b) { return ReferenceEquals(this,b); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
}
public static class BraveTime {
    public static int R,C; public static float Value; public static GameObject RS,CS;
    public static void RegisterTimeScaleMultiplier(float n,GameObject s){R++; Value=n; RS=s;}
    public static void ClearMultiplier(GameObject s){C++; CS=s;}
    public static void RegisterTimeScaleMultiplier(double n,GameObject s){throw new Exception("wrong native overload");}
    public static void ClearMultiplier(object s){throw new Exception("wrong native overload");}
}
public static class ChallengeManager {
    public static IEnumerator HandleNewChallengeAnnouncements(){yield return 1;}
}
namespace HarmonyLib {
    public class CodeInstruction {
        public OpCode opcode; public object operand;
        public readonly List<int> labels=new List<int>(); public readonly List<int> blocks=new List<int>();
        public CodeInstruction(OpCode o,object x) { opcode=o; operand=x; }
        public bool Calls(MethodInfo m){return (opcode==OpCodes.Call||opcode==OpCodes.Callvirt)&&m.Equals(operand);}
    }
    public class HarmonyMethod {
        public MethodInfo Method;
        public HarmonyMethod(Type t,string n){ Method=AccessTools.Method(t,n); }
    }
    public class Harmony {
        public int Count; public MethodInfo Target, Handler;
        public void Patch(MethodInfo target,HarmonyMethod transpiler){Count++; Target=target; Handler=transpiler.Method;}
    }
    public static class AccessTools {
        const BindingFlags F=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
        public static MethodInfo Method(Type t,string n){return t.GetMethod(n,F);}
        public static MethodInfo Method(Type t,string n,Type[] args){return t.GetMethod(n,F,null,args,null);}
        public static MethodInfo EnumeratorMoveNext(MethodInfo m){
            if(m!=typeof(ChallengeManager).GetMethod("HandleNewChallengeAnnouncements")) throw new Exception("wrong iterator");
            return m.Invoke(null,null).GetType().GetMethod("MoveNext",F);
        }
    }
}
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin : UnityEngine.Object {
        static EtgMultiplayerPlugin Instance;
        bool IsConnected, IsClient;
        static int checks;
        static void Check(bool ok,string msg){checks++; if(!ok)throw new Exception(msg);}
        static void Pair(bool forward,GameObject s,string label) {
            int r=BraveTime.R,c=BraveTime.C;
            BraveTime.RS=null; BraveTime.CS=null; BraveTime.Value=17f;
            RegisterPersonalChallengeRevealTimeScale(-0.75f,s);
            Check(BraveTime.R==r+(forward?1:0)&&BraveTime.C==c,label+" register");
            if(forward)Check(BraveTime.Value==-0.75f&&ReferenceEquals(s,BraveTime.RS),label+" arguments");
            ClearPersonalChallengeRevealTimeScale(s);
            Check(BraveTime.C==c+(forward?1:0)&&BraveTime.R==r+(forward?1:0),label+" clear");
            if(forward)Check(ReferenceEquals(s,BraveTime.CS),label+" clear argument");
        }
        static void Run(){
            var host=new EtgMultiplayerPlugin(); var client=new EtgMultiplayerPlugin();
            var h=new Harmony(); host.InstallPersonalChallengeRevealHooks(h);
            MethodInfo next=ChallengeManager.HandleNewChallengeAnnouncements().GetType().GetMethod("MoveNext",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
            Check(h.Count==1&&h.Target==next&&h.Handler==typeof(EtgMultiplayerPlugin).GetMethod("PersonalChallengeRevealTranspiler"),"patch route");
            Type t=typeof(BraveTime),p=typeof(EtgMultiplayerPlugin); Type g=typeof(GameObject);
            MethodInfo r=t.GetMethod("RegisterTimeScaleMultiplier",new Type[]{typeof(float),g});
            MethodInfo c=t.GetMethod("ClearMultiplier",new Type[]{g});
            MethodInfo rr=t.GetMethod("RegisterTimeScaleMultiplier",new Type[]{typeof(double),g});
            MethodInfo cc=t.GetMethod("ClearMultiplier",new Type[]{typeof(object)});
            MethodInfo pr=p.GetMethod("RegisterPersonalChallengeRevealTimeScale",BindingFlags.Static|BindingFlags.NonPublic,null,new Type[]{typeof(float),g},null);
            MethodInfo pc=p.GetMethod("ClearPersonalChallengeRevealTimeScale",BindingFlags.Static|BindingFlags.NonPublic,null,new Type[]{g},null);
            Check(pr!=null&&pc!=null&&pr.ReturnType==typeof(void)&&pc.ReturnType==typeof(void),"shell ABI");
            OpCode[] ops={OpCodes.Call,OpCodes.Call,OpCodes.Call,OpCodes.Ldftn,OpCodes.Call,OpCodes.Nop,OpCodes.Call};
            object[] operands={rr,r,c,c,cc,null,typeof(ChallengeManager).GetMethod("HandleNewChallengeAnnouncements")};
            var seq=new CodeInstruction[ops.Length];
            for(int i=0;i<seq.Length;i++){seq[i]=new CodeInstruction(ops[i],operands[i]); seq[i].labels.Add(i); seq[i].blocks.Add(i+1);}
            var actual=new List<CodeInstruction>(PersonalChallengeRevealTranspiler(seq));
            Check(actual.Count==seq.Length,"IL length");
            for(int i=0;i<seq.Length;i++) {
                var a=actual[i]; object want=i==1?pr:i==2?pc:operands[i];
                Check(ReferenceEquals(a,seq[i])&&a.opcode==ops[i]&&ObjectEquals(a.operand,want)&&a.labels.Count==1&&a.labels[0]==i&&a.blocks.Count==1&&a.blocks[0]==i+1,"IL "+i);
            }
            var s=new GameObject();
            Pair(true,s,"null"); Instance=host; host.sessionAuthority.OpenHostLobby(); host.IsConnected=true;
            Pair(true,s,"host lobby"); host.sessionAuthority.PublishSessionStart(); host.IsConnected=false;
            Pair(false,s,"host run"); Instance=client; client.sessionAuthority.PrepareJoin();
            client.IsClient=true; client.IsConnected=true; Pair(true,s,"client lobby");
            client.sessionAuthority.AcceptClientEpoch(17); client.IsConnected=false; Pair(false,s,"client run");
            client.sessionAuthority.LeaveSessionFlags(); Pair(true,null,"client leave");
            Instance=host; Pair(false,s,"old host"); host.Dead=true; Pair(true,s,"destroyed instance");
            Check(!client.IsConnected&&client.IsClient,"role fixture");
            host.Dead=false; for(int i=0;i<8192;i++){RegisterPersonalChallengeRevealTimeScale(1f,s);ClearPersonalChallengeRevealTimeScale(s);}
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<100000;i++){RegisterPersonalChallengeRevealTimeScale(1f,s);ClearPersonalChallengeRevealTimeScale(s);}
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start; Check(bytes==0,"hot allocation");
            Console.WriteLine("Framework64 C#5: "+checks+" checks; 100000 paired calls, "+bytes+" B");
        }
        static bool ObjectEquals(object a,object b){return object.Equals(a,b);}
        public static int Main(){try{Run();return 0;}catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}}
    }
}
'@
$dir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-p3b14-'+[Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $dir -ErrorAction Stop
$probe = Join-Path $dir 'Probe.cs'
$variant = Join-Path $dir 'Variant.cs'
$exe = Join-Path $dir 'Probe.exe'
try {
    $accessProjection = Join-Path $dir 'AuthorityAccess.cs'
    [IO.File]::WriteAllText($accessProjection,$accessSource)
    [IO.File]::WriteAllText($probe,$fixture)
    $good = [IO.File]::ReadAllText($leaf)
    function Exercise([string]$name,[string]$src,[string]$expected) {
        & $csc /nologo /langversion:5 /platform:x64 /optimize+ /target:exe "/out:$exe" $core $accessProjection $src $probe
        if ($LASTEXITCODE -ne 0) { throw "$name compiler exit $LASTEXITCODE" }
        $msg=(& $exe 2>&1|Out-String).Trim(); $rc=$LASTEXITCODE
        if ($expected) {
            if ($rc -ne 1 -or $msg -cne $expected) { throw "$name expected '$expected', got ($rc) $msg" }
            "REJECT $name : $msg"
        } elseif ($rc -ne 0) { throw "$name exit $rc : $msg" } else { $msg }
    }
    Exercise actual $leaf ''
    foreach ($m in @(
        @('role-host','(bool?)null : plugin.sessionStarted','(bool?)null : plugin.hosting','host lobby register'),
        @('role-client','(bool?)null : plugin.sessionStarted','(bool?)null : plugin.IsClient','host run register'),
        @('link','(bool?)null : plugin.sessionStarted','(bool?)null : plugin.IsConnected','host lobby register'),
        @('missing','(bool?)null : plugin.sessionStarted','(bool?)true : plugin.sessionStarted','null register'),
        @('argument','BraveTime.RegisterTimeScaleMultiplier(multiplier, source);','BraveTime.RegisterTimeScaleMultiplier(1f, source);','null arguments'),
        @('wrong-overload','new Type[] { typeof(float), typeof(GameObject) }','new Type[] { typeof(double), typeof(GameObject) }','IL 0'),
        @('unrelated','else if (instruction.Calls(clear))','else','IL 0')
    )) {
        if (($good.Split([string[]]@($m[1]),[StringSplitOptions]::None)).Length -ne 2) {throw "Nonunique mutation: $($m[0])"}
        [IO.File]::WriteAllText($variant,$good.Replace($m[1],$m[2])); Exercise $m[0] $variant $m[3]
    }
    'P3B14 PASS: native register/clear, exact overload and untouched IL; 7/7 negatives; offline only.'
} finally {
    foreach ($f in @($probe,$variant,$exe,$accessProjection)) {if ([IO.File]::Exists($f)) {[IO.File]::Delete($f)}}
    [IO.Directory]::Delete($dir,$false)
}
