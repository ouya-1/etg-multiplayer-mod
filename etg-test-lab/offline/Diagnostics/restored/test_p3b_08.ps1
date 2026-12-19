# #2860: compile the entire room-visibility diagnostic against the real narrow port.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../..')).Path
$diag = Join-Path $root 'src/Diagnostics/EtgMultiplayerRoomVisibilityDiagnostics.cs'
$port = Join-Path $root 'src/Runtime/EtgPluginContext.cs'
$counter = Join-Path $root 'src/Diagnostics/EtgMultiplayerRoomVisibilityCountersCore.cs'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dir = Join-Path ([IO.Path]::GetTempPath()) ('etg-p3b08-' + [guid]::NewGuid().ToString('N'))
$files = [Collections.Generic.List[string]]::new()
function Owned([string]$leaf) {
    $f = Join-Path $dir $leaf
    $files.Add($f)
    $f
}
$null = New-Item -ItemType Directory -Path $dir
try {
    $fixture = Owned 'Fixture.cs'
    [IO.File]::WriteAllText($fixture, @'
using System;
using System.Reflection;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;
namespace Dungeonator {
    public class RoomHandler {
        public enum VisibilityStatus { CURRENT }
        public VisibilityStatus visibility; public bool IsVisible;
        public string GetRoomName() { return "A"; }
    }
    public class DungeonData { }
    public class Dungeon { public DungeonData data; }
    public class CellData {
        public RoomHandler parentRoom,connectedRoom1,connectedRoom2;
        public bool isExitCell,isDoorFrameCell,isRoomInternal;
        public CellOcclusionData occlusionData;
    }
    public struct CellOcclusionData {
        public float cellVisitedTargetOcclusion,cellVisibleTargetOcclusion,remainingDelay,cellOcclusion;
        public bool overrideOcclusion,cellOcclusionDirty,sharedRoomAndExitCell;
        public int cellRoomVisiblityCount;
    }
}
public class PlayerController { public RoomHandler CurrentRoom; }
public class GameManager {
    public static int Reads; public static GameManager Instance { get { Reads++; return null; } }
    public Dungeon Dungeon; public PlayerController PrimaryPlayer; public bool IsLoadingLevel;
}
public static class BraveUtility {
    public static int Reads; public static bool isLoadingLevel { get { Reads++; return false; } }
}
namespace HarmonyLib {
    public static class AccessTools {
        public static int Reads; public static FieldInfo Field(Type type,string name) { Reads++; return null; }
    }
}
namespace UnityEngine {
    public static class Time {
        public static int Reads; public static float Clock;
        public static float unscaledTime { get { Reads++; return Clock; } }
    }
}
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        static EtgMultiplayerPlugin Instance;
        sealed class Option { public bool Value; public Option Bind(string a,string b,bool c,string d) { return this; } }
        readonly Option Config = new Option();
        struct RoomFootprint { public bool Present; public int MinX,MinY,MaxX,MaxY; }
        RoomFootprint SampleRoomFootprint(PlayerController local) { return new RoomFootprint(); }
        RoomHandler ResolveFootprintRoom(RoomFootprint f, RoomHandler r) { return r; }
        CellData FootprintCell(DungeonData d,int x,int y) { return null; }
        bool IsLivingLocalRoomOccupant(PlayerController local) { return false; }
        bool IsClient, sessionStarted, hosting, failSink;
        int attempts, observedCount; string logged;
        void LogBoth(string line) {
            attempts++; observedCount=roomVisTail.roomVisDiagRing.Count;
            if (failSink) throw new InvalidOperationException("sink offline");
            logged=line;
        }
        sealed class AlternateSink : EtgMultiplayerPlugin, IEtgDiagnosticsSink {
            internal int Writes; internal string Last;
            void IEtgDiagnosticsSink.LogBoth(string line) { Writes++; Last=line; }
        }
        // Used only by the bypass mutation; never on the positive path.
        void DirectForNegative(string window,string ring) { LogBoth(window+" last=["+ring+"]"); }
        static void Check(bool ok,string key) { if(!ok) throw new Exception(key); }
        void Enable(bool b) { Config.Value=b; InitRoomVisibilityDiagnostics(); }
        void Disabled(int count) {
            for(int i=0;i<count;i++) {
                RoomProcessingScope scope;
                RoomProcessingEnterPrefix(null,out scope);
                Check(scope==null,"disabled-entry");
                RoomProcessingExitPostfix(scope,null,false); RoomProcessingFinalizer(scope);
                PlayerEnterTransitionPrefix(null,true); PlayerExitTransitionPrefix(null,false);
                TryRecordRoomVisibility(this,"disabled","record"); TickRoomVisibilityDiagnostic();
            }
        }
        static void CheckHook(string name, string[] names, Type[] types) {
            MethodInfo m=typeof(EtgMultiplayerPlugin).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Static);
            Check(m!=null && m.IsAssembly && m.ReturnType==typeof(void),name);
            ParameterInfo[] p=m.GetParameters(); Check(p.Length==names.Length,name+" arity");
            for(int i=0;i<p.Length;i++) Check(p[i].Name==names[i] && p[i].ParameterType==types[i]
                && p[i].IsOut==(types[i].IsByRef),name+" ABI");
        }
        static int Native(Exception original) {
            RoomProcessingScope state;
            RoomProcessingEnterPrefix(null,out state);
            Check(state!=null && scopeDepth==1,"active-scope");
            try {
                if(original!=null) throw original;
                PlayerEnterTransitionPrefix(null,false);
                PlayerExitTransitionPrefix(null,true);
                RoomProcessingExitPostfix(state,null,true);
                return 73;
            }
            finally { RoomProcessingFinalizer(state); }
        }
        static Exception originalError=new ApplicationException("original");
        public static int Main() {
            try { Run(false); return 0; } catch(Exception e) { Console.WriteLine("REJECT:"+e.Message); return 1; }
        }
        public static void Run(bool requireMeter) {
            Type st=typeof(RoomProcessingScope), pc=typeof(PlayerController), room=typeof(RoomHandler), b=typeof(bool);
            CheckHook("RoomProcessingEnterPrefix",new[]{"__instance","__state"},new[]{pc,st.MakeByRefType()});
            CheckHook("RoomProcessingExitPostfix",new[]{"__state","__instance","__runOriginal"},new[]{st,pc,b});
            CheckHook("RoomProcessingFinalizer",new[]{"__state"},new[]{st});
            foreach(string n in new[]{"PlayerEnterTransitionPrefix","PlayerExitTransitionPrefix"})
                CheckHook(n,new[]{"__instance","__runOriginal"},new[]{room,b});
            var p=new EtgMultiplayerPlugin(); Instance=p;
            p.Enable(false); p.Disabled(4096);
            var m=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
            if(m!=null) {
                var bytes=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),m);
                bytes(); long before=bytes(); p.Disabled(32768); long delta=bytes()-before;
                Check(delta==0,"disabled-bytes:"+delta); Console.WriteLine("disabled actual entries x32768: "+delta+" B");
            } else Check(!requireMeter,"allocation meter unavailable");
            Check(p.attempts==0 && p.roomVisTail.roomVisDiagRing.Count==0 && scopeDepth==0 &&
                Time.Reads==0 && BraveUtility.Reads==0 && GameManager.Reads==0 && HarmonyLib.AccessTools.Reads==0,"disabled-side-effect");
            p.Enable(true); int faults=0;
            RoomVisibilityRecordFault=delegate { faults++; throw new Exception("record offline"); };
            Check(Native(null)==73 && scopeDepth==0,"scope-close-once");
            Exception seen=null; try { Native(originalError); } catch(Exception e) { seen=e; }
            Check(Object.ReferenceEquals(seen,originalError) && scopeDepth==0 && faults==5 &&
                p.roomVisTail.roomVisProcessingEntries==2 && p.roomVisTail.roomVisProcessingExits==1,"native-exception-or-record-boundary");
            RoomVisibilityRecordFault=null;
            RoomProcessingScope outer,inner;
            RoomProcessingEnterPrefix(null,out outer); RoomProcessingEnterPrefix(null,out inner);
            RoomProcessingExitPostfix(inner,null,false); RoomProcessingFinalizer(inner);
            Check(scopeDepth==1 && !inner.Close(),"inner-idempotence");
            RoomProcessingFinalizer(outer); RoomProcessingExitPostfix(outer,null,false);
            Check(scopeDepth==0 && !outer.Close(),"outer-idempotence");
            var t=p.roomVisTail; t.roomVisDiagRing.Clear(); t.roomVisDiagDropped=0;
            for(int i=0;i<33;i++) TryRecordRoomVisibility(p,"n",i.ToString());
            Check(t.roomVisDiagRing.Count==32 && t.roomVisDiagDropped==1 && t.roomVisDiagRing[0]=="n 1","ring-cap");
            p.roomVisCounters.NoteForcedOccupancy();
            Time.Clock=4f; p.failSink=true; p.TickRoomVisibilityDiagnostic();
            Check(p.attempts==1 && p.observedCount==32 && t.roomVisDiagRing.Count==32 && t.roomVisDiagDropped==1 &&
                p.roomVisCounters.OccupancyForced==1 && t.roomVisDiagNextAt==6f,"sink-before-clear");
            p.failSink=false; Time.Clock=5.99f; p.TickRoomVisibilityDiagnostic(); Check(p.attempts==1,"early-retry");
            Time.Clock=6f; p.TickRoomVisibilityDiagnostic();
            Check(p.attempts==2 && p.observedCount==32 && p.logged.Contains("occupancyForced=1") &&
                p.logged.Contains("ring=32 dropped=1 last=[n 1 | n 2") && p.logged.EndsWith(" | n 32]") &&
                t.roomVisDiagRing.Count==0 && t.roomVisDiagDropped==0 && p.roomVisCounters.OccupancyForced==0,"report-success");
            var other=new EtgMultiplayerPlugin(); other.Enable(true); other.IsClient=true; other.TickRoomVisibilityDiagnostic();
            Check(other.attempts==1 && other.logged.Contains("role=client") && other.logged.EndsWith("last=[-]") && p.attempts==2,"per-instance-sink");
            var alternate=new AlternateSink(); EtgMultiplayerPlugin bound=alternate;
            bound.Enable(true); bound.TickRoomVisibilityDiagnostic();
            Check(alternate.Writes==1 && alternate.Last.EndsWith("last=[-]") && bound.attempts==0,"port-dispatch");
            Console.WriteLine("PASS: real entry ABI, disabled/no sink, recorder failure, native exception identity, idempotent scopes, 2s/32 ring and sink dispatch/failure");
        }
    }
}
'@)
    function Compile([string]$src, [string]$exe) {
        & $csc /nologo /langversion:5 /platform:x64 /optimize+ /debug- /warn:0 /target:exe "/out:$exe" $port $counter $src $fixture
        if ($LASTEXITCODE -ne 0) { throw "Framework64 C#5 compilation failed ($LASTEXITCODE)" }
    }
    $exe = Owned 'RoomProbe.exe'
    Compile $diag $exe
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "RoomProbe failed ($LASTEXITCODE)" }
    # CLRs without the counter do not get an allocation PASS. Reuse the same bytes
    # under the PS7 CLR with the counter mandatory, without loading the game.
    $asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
    $asm.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('Run').Invoke($null,@($true))
    $source = [IO.File]::ReadAllText($diag)
    $cases = @(
        @{from='if (!RoomVisibilityDiagEnabledStatic) { __state = null; return; }'; to='/* disabled guard removed */'; fails='disabled-entry'},
        @{from='if (Interlocked.Exchange(ref closed, 1) != 0) return false;'; to='Interlocked.Exchange(ref closed, 1);'; fails='scope-close-once'},
        @{from='string ring = RoomVisibilityDiagnosticReport.FormatRing('; to='roomVisTail.roomVisDiagRing.Clear(); string ring = RoomVisibilityDiagnosticReport.FormatRing('; fails='sink-before-clear'},
        @{from='RoomVisibilityDiagnosticReport.Write(this, '; to='DirectForNegative('; fails='port-dispatch'}
    )
    $i=0
    foreach ($case in $cases) {
        $i++
        if ([regex]::Matches($source,[regex]::Escape($case.from)).Count -ne 1) { throw "Mutation $i not anchored" }
        $src = Owned "Mutant$i.cs"; $out = Owned "Mutant$i.exe"
        [IO.File]::WriteAllText($src,$source.Replace($case.from,$case.to))
        Compile $src $out
        $log = @(& $out)
        if ($LASTEXITCODE -ne 1 -or $log -cnotcontains ('REJECT:'+$case.fails)) { throw "Mutation $i did not fail its intended check: $log" }
    }
    Write-Output 'Four production-source mutations rejected at their intended assertions.'
} finally {
    foreach ($f in $files) { [IO.File]::Delete($f) }
    [IO.Directory]::Delete($dir,$false)
}
