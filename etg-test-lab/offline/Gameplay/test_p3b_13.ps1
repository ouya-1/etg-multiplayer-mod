#requires -Version 7.0
# Compile the complete candidate Harmony shell/domain and the real role view.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function PathOf($p) { Join-Path $root $p }
function Extract($p,$pattern) {
    $all = [regex]::Matches([IO.File]::ReadAllText((PathOf $p)), $pattern)
    if ($all.Count -ne 1) { throw "Expected one match in $p for $pattern" }
    $all[0].Value
}
$session = 'src/Session/EtgMultiplayerSession.cs'
$role = Extract $session '(?ms)^        private sealed class SessionRoleView : IEtgSessionRoleView.*?^        \}'
$factory = Extract $session '(?m)^        private IEtgSessionRoleView CreateSessionRoleView\(\) \{[^\r\n]+'
$max = Extract 'src/Runtime/EtgMultiplayerMod.cs' 'internal const int MaxPeers = WireProtocol\.MaxPeers;'
$wireMax = Extract 'src/Networking/EtgMultiplayerProtocol.cs' 'internal const int MaxPeers = 3;'
$pos = Extract 'src/Networking/EtgMultiplayerStatsWire.cs' 'public const int EnemyProjectileSpeedPosition = \d+;'
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
class PlayerController {}
class PlayerStats {}
namespace HarmonyLib {
    class Harmony { public void Patch(MethodInfo m, HarmonyMethod postfix) {} }
    class HarmonyMethod { public HarmonyMethod(Type t,string n) {} }
    static class AccessTools {
        public static FieldInfo Field(Type t,string n) { return null; }
        public static MethodInfo Method(Type t,string n) { return null; }
    }
}
namespace EtgMultiplayer {
    static class WireProtocol { /*WIRE_MAX*/ }
    static class PlayerStatsWire { /*POSITION*/ }
    public partial class EtgMultiplayerPlugin {
        /*MAX*/
        /*ROLE*/
        /*FACTORY*/
        static EtgMultiplayerPlugin Instance;
        bool hosting,sessionStarted,IsClient;
        enum LinkState { Idle, Connected }
        LinkState link; byte mySlot; uint sessionEpoch; int myFloor,hostFloorCounter;
        sealed class Peer {}
        readonly bool[] connected=new bool[5];
        readonly Peer[] peers=new Peer[5];
        readonly Dictionary<int,Peer> statsReportOwners=new Dictionary<int,Peer>();
        sealed class Table {
            internal float?[] speed=new float?[5]; internal int reads;
            internal float ValueFor(int slot,int pos,float fallback) {
                if(pos!=20 || fallback!=1f) throw new Exception("wrong position or fallback");
                reads=reads*10+slot; return speed[slot]??fallback;
            }
        }
        readonly Table statsTable=new Table();
        int refresh, visited, owners; bool afterRefresh;
        void RefreshPlayerStatsFloor() { refresh++; afterRefresh=true; }
        bool CoopSlotConnected(int slot) {
            if(!afterRefresh) throw new Exception("slot read before floor refresh");
            visited=visited*10+slot; return connected[slot];
        }
        Peer FindPeerBySlot(int slot) { owners=owners*10+slot; return peers[slot]; }
        static int checks;
        static void Check(bool ok,string label){ if(!ok)throw new Exception(label);checks++; }
        void Expect(float want,int floors,int seen,int lookups,int reads,string label) {
            refresh=visited=owners=statsTable.reads=0; afterRefresh=false;
            float value=1.5f; EnemyProjectileSpeedPostfix(ref value);
            Check(value==want,label+" result"); Check(refresh==floors,label+" floor count");
            Check(visited==seen,label+" slot order/bounds"); Check(owners==lookups,label+" owner lookups");
            Check(statsTable.reads==reads,label+" table reads/order");
        }
        static void Exercise() {
            float value=1.5f; EnemyProjectileSpeedPostfix(ref value); Check(value==1.5f,"null instance");
            var p=Instance=new EtgMultiplayerPlugin();
            for(int s=0;s<5;s++){p.connected[s]=true;p.statsReportOwners[s]=p.peers[s]=new Peer();}
            p.statsTable.speed=new float?[]{37,2,3,5,41};
            for(int flags=0;flags<8;flags++){
                p.sessionStarted=(flags&1)!=0;p.hosting=(flags&2)!=0;p.IsClient=(flags&4)!=0;
                if(flags==3) p.Expect(45,1,123,123,123,"started host");
                else p.Expect(1.5f,0,0,0,0,"excluded role "+flags);
            }
            // Reversing the fold or multiplying the native result last gives the adjacent float.
            p.IsClient=false;
            var gate=new EtgMultiplayerPlugin(); p.enemyProjectileSpeedRole=gate.CreateSessionRoleView();
            p.Expect(1.5f,0,0,0,0,"port denies despite host backing fields");
            gate.sessionStarted=gate.hosting=true; p.hosting=false;
            p.Expect(45,1,123,123,123,"port admits despite non-host backing fields");
            value=1.5f; EnemyProjectileSpeed.Apply(p.CreateSessionRoleView(),new EnemyProjectileSpeedSeats(p),ref value);
            Check(value==1.5f,"standalone domain uses supplied live port");
            p.hosting=true; p.enemyProjectileSpeedRole=p.CreateSessionRoleView();
            p.statsTable.speed=new float?[]{37,1.1f,0.7f,1.05f,41};
            p.Expect(BitConverter.ToSingle(BitConverter.GetBytes(0x3f9b3b65),0),1,123,123,123,"left-fold rounding");
            p.statsTable.speed=new float?[]{37,2,3,5,41}; p.connected[1]=false;
            p.Expect(22.5f,1,123,23,23,"disconnected lower seat");
            p.statsReportOwners.Remove(2);
            p.Expect(7.5f,1,123,3,3,"missing report");
            p.peers[3]=new Peer();
            p.Expect(1.5f,1,123,3,0,"replaced owner");
            p.statsReportOwners[3]=p.peers[3]; p.statsTable.speed[3]=null;
            p.Expect(1.5f,1,123,3,3,"owned missing value");
            p.connected[1]=true; p.statsReportOwners[2]=p.peers[2]; p.statsTable.speed[3]=5;
            var meter=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
            if(meter==null) throw new Exception("allocation counter unavailable");
            var bytes=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),meter);
            for(int i=0;i<4096;i++){value=1.5f; EnemyProjectileSpeedPostfix(ref value);}
            bytes(); long before=bytes(); for(int i=0;i<32768;i++){value=1.5f; EnemyProjectileSpeedPostfix(ref value);}
            long delta=bytes()-before; Check(delta==0 && value==45,"warm full shell allocation and result");
            Instance=new EtgMultiplayerPlugin(); Instance.Expect(1.5f,0,0,0,0,"instance isolation");
            Console.WriteLine("D13 PASS "+checks+" checks; 8 role combinations, slots 0..4, refresh/order/ownership/default; 32768 warm calls "+delta+" B");
        }
        public static int Main() { try{Exercise(); return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;} }
    }
}
'@
$fixture = $fixture.Replace('/*MAX*/',$max).Replace('/*WIRE_MAX*/',$wireMax).Replace('/*POSITION*/',$pos).Replace('/*ROLE*/',$role).Replace('/*FACTORY*/',$factory)
# Compile the production speed path, not the unrelated projectile-birth service that now shares its file.
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.dll)
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.CSharp.dll)
$srcSpeed=[IO.File]::ReadAllText((PathOf 'src/Gameplay/Combat/EtgMultiplayerEnemyProjectileSpeed.cs'))
$unit=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($srcSpeed).GetRoot()
$owner=@($unit.DescendantNodes()|Where-Object {$_.GetType().Name -eq 'ClassDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'})[0]
$speedMembers=@(foreach($n in @('EnemyProjectileTurboModifier','InstallEnemyProjectileSpeedHooks','enemyProjectileSpeedRole','EnemyProjectileSpeedPostfix','EnemyProjectileSpeedSeats')){
    $found=@($owner.Members|Where-Object {($_.GetType().Name -eq 'FieldDeclarationSyntax' -and $_.Declaration.Variables.Identifier.ValueText -ccontains $n) -or ($_.GetType().Name -ne 'FieldDeclarationSyntax' -and $_.Identifier.ValueText -ceq $n)})
    if($found.Count -ne 1){throw "Expected one production member: $n, found $($found.Count)"}
    $found[0].ToString()
})
$domain=@($unit.DescendantNodes()|Where-Object {$_.GetType().Name -eq 'ClassDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'EnemyProjectileSpeed'})
if($domain.Count -ne 1){throw 'Missing production EnemyProjectileSpeed rules'}
$fixture = 'using HarmonyLib;' + [Environment]::NewLine + $fixture + [Environment]::NewLine + 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($speedMembers -join [Environment]::NewLine) + '} ' + $domain[0].ToString() + '}'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('p3b13-'+[Guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $tmp) { throw 'Scratch collision' }
$null = New-Item -ItemType Directory -Path $tmp
$cs = Join-Path $tmp 'Probe.cs'; $exe = Join-Path $tmp 'Probe.exe'
$oldTemp=$env:TEMP; $oldTmp=$env:TMP
try {
    $env:TEMP=$env:TMP=$tmp
    [IO.File]::WriteAllText($cs,$fixture)
    & $csc /nologo /warn:0 /langversion:5 /optimize+ /target:exe "/out:$exe" $cs (PathOf 'src/Runtime/EtgPluginContext.cs')
    if($LASTEXITCODE){throw "Framework64 C#5 compile exit $LASTEXITCODE"}
    & $exe
    if($LASTEXITCODE){throw "D13 probe exit $LASTEXITCODE"}
} finally {
    $env:TEMP=$oldTemp; $env:TMP=$oldTmp
    foreach($f in $cs,$exe){if([IO.File]::Exists($f)){[IO.File]::Delete($f)}}
    [IO.Directory]::Delete($tmp,$false)
}
