#requires -Version 7.0
# C# 5 in memory. Actual trace, plugin adapters, descriptor, ShortId and dispatch entrance;
# only Unity time, the native samplers, and the destinations of the dispatch are doubles.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src'
$cs5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Source([string]$file) { [IO.File]::ReadAllText((Join-Path $src $file)) }
function Read-Root([string]$file) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Source $file), $cs5, $file)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $tree.GetRoot()
}
function One($nodes, [string]$name) {
    $found = @($nodes | Where-Object {
        $_.Identifier.ValueText -ceq $name -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
    })
    if ($found.Count -ne 1) { throw "Expected one production member: $name; found $($found.Count)" }
    $found[0]
}
$target = 'World/EtgMultiplayerFloorTransitionTrace.cs'
$namespace = (Read-Root $target).Members[0]
$core = One $namespace.Members 'FloorTransitionTrace'
if ($namespace.Name.ToString() -cne 'EtgMultiplayer' -or $core.Modifiers.ToString() -cne 'internal static' -or
    $namespace.Members.Identifier.ValueText -ccontains 'EtgMultiplayerPlugin') { throw 'FloorTransitionTrace must be standalone' }
$observer = One (Read-Root 'Diagnostics/EtgMultiplayerTickSections.cs').Members[0].Members 'TickSectionObserver'
$plugin = One (Read-Root 'Diagnostics/EtgMultiplayerPerfSwitches.cs').Members[0].Members 'EtgMultiplayerPlugin'
# Project only the floor trace port from the real host; its other ports serve the tick profiler.
$outputPort = @($plugin.BaseList.Types | Where-Object { $_.Type.ToString() -ceq 'FloorTransitionTrace.IOutput' })
if ($outputPort.Count -ne 1) { throw 'Expected one FloorTransitionTrace.IOutput on the adapter host' }
$tail = One $plugin.Members 'TickSectionsTailState'
$null = One $tail.Members 'floorTrace'
$holder = One $plugin.Members 'tickTail'
$adapters = @('BeginFloorTransitionTrace','TraceFloorTransitionPacket','TraceFloorTransition','WriteFloorTransition') |
    ForEach-Object { (One $plugin.Members $_).ToString() }
$floors = One (Read-Root 'World/EtgMultiplayerFloors.cs').Members[0].Members 'EtgMultiplayerPlugin'
$descriptor = One $floors.Members 'FloorDescriptor'
$world = One (Read-Root 'World/EtgMultiplayerWorld.cs').Members[0].Members 'EtgMultiplayerPlugin'
$dispatch = One $world.Members 'DispatchWorldEnvelope'
$key = One (Read-Root 'Networking/EtgMultiplayerProtocol.cs').Members[0].Members 'WireSessionKey'
$fixture = @'
namespace UnityEngine
{
    public static class Time
    {
        public static float Now;
        public static int Reads, Frames;
        public static float realtimeSinceStartup { get { Reads++; return Now; } }
        public static int frameCount { get { Frames++; return 71; } }
    }
}
namespace EtgMultiplayer
{
    internal sealed class RunDifficultyRules {}
    __WIRE__
    __OBSERVER__
    public partial class EtgMultiplayerPlugin __BASE__
    {
        __TAIL__
        __HOLDER__
        __ADAPTERS__
        __DESCRIPTOR__
        __DISPATCH__

        private bool IsClient = true, sessionStarted = true;
        private Guid wireSessionId = new Guid("4321abcd-0000-0000-0000-000000000000");
        private int clientGenAuthFloor = 4, clientGenAuthReceived = 2, lastFollowedFloor = 3;
        private uint clientGenAuthEpoch = 11;
        private bool clientGenAuthComplete = true, pendingStartSeen = false;
        private bool[] clientGenAuthChunks, nextChunks;
        private float followLoadTimer = 1.25f;
        private FloorDescriptor clientLoadingFloor, currentFloorDescriptor;
        private string order = "";
        private int sampleFloor;
        private bool failSample, failLog;
        private readonly System.Collections.Generic.List<string> lines = new System.Collections.Generic.List<string>();
        private bool ClientGenAuthorityReadyForFloor(int floor)
        {
            sampleFloor = floor; order += "R";
            if (failSample) throw new InvalidOperationException();
            if (nextChunks != null) { clientGenAuthChunks = nextChunks; nextChunks = null; followLoadTimer = 2.5f; }
            return floor == 4;
        }
        private string NativeFloorReadyBreakdown(FloorDescriptor descriptor) { order += "F"; return "native=" + descriptor.scene; }
        private string NativeGenerationTraceSummary() { order += "G"; return "generation"; }
        private void LogBoth(string text) { order += "L"; if (failLog) throw new Exception("sink"); lines.Add(text); }

        private struct PeerHandle { public int Id; }
        private sealed class Peer {}
        private struct WireEnvelope { internal int InnerOffset, InnerLength; internal uint OriginBindingId; }
        private int envelopeDispatchDepth;
        private uint currentEnvelopeBinding { get { return worldReplayOrigin.Binding; } }
        private sealed class Replay { internal uint Binding; internal void AdmitWorldEnvelope(uint origin) { Binding = origin; } }
        private readonly Replay worldReplayOrigin = new Replay();
        private readonly PeerHandle manualPeer = new PeerHandle { Id = 2 };
        private const byte MsgGoopChunk = 0x4e;
        private int envSrcMismatch, envSrcMismatchChunk, envChunkToDispatch, applications, nativeAttempts;
        private bool admit = true, pose, discardApplication = true;
        private bool AdmitWorldEnvelope(WireEnvelope e, byte op, out bool isPose) { isPose = pose; return admit; }
        private void ApplyEnvelopedRemotePose(byte[] p, PeerHandle h, WireEnvelope e) { nativeAttempts++; }
        private bool TryGetClientWorldSender(PeerHandle h, byte op, out Peer peer) { peer = null; return false; }
        private void DispatchStateCoalescedBatch(byte[] p, PeerHandle h, bool client, int count) { nativeAttempts++; }
        private void DeliverWorldInner(byte[] p, PeerHandle h, int offset, int length, byte op, byte[] owned)
        {
            nativeAttempts++; if (!discardApplication) applications++;
        }
        private static int checks;
        private static long packetBytes;
        private static void Check(bool ok, string why)
        {
            checks++; if (!ok) throw new InvalidOperationException(why);
        }
        private string Last { get { return lines[lines.Count - 1]; } }
        private FloorDescriptor Descriptor(int floor, uint epoch, string target)
        {
            return new FloorDescriptor { generation = floor, epoch = epoch, scene = target };
        }
        private static void RunCases()
        {
            var p = new EtgMultiplayerPlugin(); var q = new EtgMultiplayerPlugin();
            var a = p.tickTail.floorTrace; var b = q.tickTail.floorTrace;
            var old = p.Descriptor(4, 11, "abbey"); var next = p.Descriptor(9, 12, "forge");
            p.currentFloorDescriptor = q.currentFloorDescriptor = p.Descriptor(77, 3, "sampled");
            Check(!ReferenceEquals(a,b) && !ReferenceEquals(a.Gates,b.Gates) && !ReferenceEquals(a.Dispatch,b.Dispatch), "instance ownership");
            Time.Now = 100; Time.Reads = Time.Frames = 0;
            p.TraceFloorTransition("before"); p.TraceFloorTransitionPacket(255, FloorPacketTraceGate.Dispatch);
            p.IsClient=false; p.BeginFloorTransitionTrace(old);
            p.IsClient=true; p.sessionStarted=false; p.BeginFloorTransitionTrace(old);
            p.sessionStarted=true; p.BeginFloorTransitionTrace(null);
            Check(Time.Reads==0 && Time.Frames==0 && p.order=="" && !a.Active,"inactive and admission gates are cold");
            p.BeginFloorTransitionTrace(old);
            string emptyTraffic = "rxCumulative=[dispatch=0,poseRoute=0,rejectEpoch=0,rejectWire=0,rejectFloor=0,rejectSource=0] dispatchTypes=[] omittedTypes=0 packetGateAge=unknown dispatchAge=unknown";
            Check(p.Last == "FLOOR-TRANSITION floor=4 epoch=11 wire=4321abcd target=abbey stage=descriptor-accepted terminal=False frame=71 elapsed=0.000 stageElapsed=0.000 line=1 " + emptyTraffic +
                " snapshotFloor=4 snapshotEpoch=11 chunks=2/0 snapshotComplete=True snapshotReady=True missingChunks=unknown followDelay=1.250 nativeLoad=False lastFollowed=3 pendingStart=False native=sampled nativeStages=[generation]", "first full record");
            Check(p.order=="RFGL" && p.sampleFloor==4 && Time.Reads==5 && Time.Frames==1, "clock and native sampling order");
            Time.Now=104.999f; p.TraceFloorTransition("descriptor-accepted");
            Check(p.lines.Count==1 && p.order=="RFGL" && Time.Reads==6 && Time.Frames==1, "under five seconds");
            Time.Now=105; p.TraceFloorTransition("descriptor-accepted");
            Check(p.lines.Count==2 && p.Last.Contains("stageElapsed=5.000 line=2"), "five second equality emits");
            p.clientGenAuthChunks = new bool[] { true, true };
            p.nextChunks = new bool[] { false,true,false,false,true,false,false,false,false,false,false };
            p.clientLoadingFloor = old; p.TraceFloorTransition("native-wait");
            Check(p.lines.Count==3 && p.Last.Contains("stageElapsed=0.000 line=3"), "stage change bypasses timer");
            Check(p.Last.Contains("chunks=2/2 snapshotComplete=True snapshotReady=True missingChunks=9 missingFirst8=[0,2,3,5,6,7,8,9] followDelay=2.500 nativeLoad=True"), "sample order and eight missing indices");
            Check(FloorTransitionTrace.MissingChunks(new bool[0])==" missingChunks=0 missingFirst8=[]" &&
                FloorTransitionTrace.MissingChunks(new bool[8])==" missingChunks=8 missingFirst8=[0,1,2,3,4,5,6,7]", "zero and exactly eight");
            q.BeginFloorTransitionTrace(next); p.order = "";
            var e = new WireEnvelope { InnerOffset=0,InnerLength=5,OriginBindingId=2 };
            byte[] data = { 0,0,0,0,MsgGoopChunk };
            p.admit=false; p.DispatchWorldEnvelope(data,p.manualPeer,e,null,0);
            Check(a.Gates[0]==0 && p.nativeAttempts==0,"ingress not admitted");
            p.admit=true; p.pose=true; p.DispatchWorldEnvelope(data,p.manualPeer,e,null,0);
            p.pose=false; p.DispatchWorldEnvelope(data,new PeerHandle { Id=3 },e,null,0);
            Check(a.Gates[1]==1 && a.Gates[5]==1 && a.Gates[0]==0 && a.Dispatch[MsgGoopChunk]==0, "pose and source are not dispatch");
            Time.Now=106; p.DispatchWorldEnvelope(data,p.manualPeer,e,null,0); p.DispatchWorldEnvelope(data,p.manualPeer,e,null,1);
            Check(a.Gates[0]==2 && a.Dispatch[MsgGoopChunk]==2 && p.applications==0 && p.nativeAttempts==3 && p.order=="", "handler entry even without native application");
            Time.Now=108; p.TraceFloorTransitionPacket(15,FloorPacketTraceGate.Epoch);
            p.TraceFloorTransitionPacket(16,FloorPacketTraceGate.Wire); p.TraceFloorTransitionPacket(17,FloorPacketTraceGate.Floor);
            Time.Now=109; p.TraceFloorTransition("traffic");
            Check(p.Last.Contains("rxCumulative=[dispatch=2,poseRoute=1,rejectEpoch=1,rejectWire=1,rejectFloor=1,rejectSource=1] dispatchTypes=[4E:2] omittedTypes=0 packetGateAge=1.000 dispatchAge=3.000"), "six admission counters and independent ages");
            Check(b.Gates[0]==0 && q.lines.Count==1 && b.Floor==9,"other plugin unaffected");
            for(int i=0;i<6;i++) {
                a.Gates[i]=uint.MaxValue-1; if (i==0) a.Dispatch[255]=uint.MaxValue-1;
                p.TraceFloorTransitionPacket(255,(FloorPacketTraceGate)i); p.TraceFloorTransitionPacket(255,(FloorPacketTraceGate)i);
                Check(a.Gates[i]==uint.MaxValue && a.Dispatch[255]==uint.MaxValue, "uint saturation "+i);
            }
            p.TraceFloorTransitionPacket(72,FloorPacketTraceGate.Dispatch);
            Check(a.Dispatch[72]==1 && a.Gates[0]==uint.MaxValue,"saturated gate still counts a new opcode");
            a.Gates[0]=3; p.TraceFloorTransitionPacket(255,FloorPacketTraceGate.Dispatch);
            Check(a.Dispatch[255]==uint.MaxValue && a.Gates[0]==4,"saturated opcode still counts a dispatch");
            p.BeginFloorTransitionTrace(next);
            Check(p.lines[p.lines.Count-2].Contains("target=abbey stage=superseded terminal=True") && p.lines[p.lines.Count-2].Contains("FF:4294967295"),"superseded uses old trace");
            Check(a.Active && a.Floor==9 && a.Lines==1 && p.Last.Contains(emptyTraffic) && p.Last.Contains("target=forge stage=descriptor-accepted"),"superseded then fresh counters, age and line budget");
            var expected = new StringBuilder();
            for (int i=0;i<16;i++) { if (i>0) expected.Append(','); expected.Append(i.ToString("X2")).Append(":1"); }
            for (int i=15;i>=0;i--) p.TraceFloorTransitionPacket((byte)i,FloorPacketTraceGate.Dispatch);
            p.TraceFloorTransition("sixteen");
            Check(p.Last.Contains("dispatchTypes=["+expected+"] omittedTypes=0 "), "exactly 16 ordered types");
            for (int i=255;i>=16;i--) p.TraceFloorTransitionPacket((byte)i,FloorPacketTraceGate.Dispatch);
            p.TraceFloorTransitionPacket(255,FloorPacketTraceGate.Dispatch); p.TraceFloorTransition("capped");
            Check(p.Last.Contains("dispatch=257,") && p.Last.Contains("dispatchTypes=["+expected+"] omittedTypes=240 "), "256 types counted, only first 16 printed");
            Time.Now=107; p.TraceFloorTransition("rewind");
            Check(p.Last.Contains("packetGateAge=unknown dispatchAge=unknown"),"clock reversal");
            Time.Now=float.NaN; p.TraceFloorTransition("nan");
            Check(p.Last.Contains("packetGateAge=unknown dispatchAge=unknown"),"NaN ages");
            Time.Now=float.PositiveInfinity; p.TraceFloorTransition("inf");
            Check(p.Last.Contains("packetGateAge=unknown dispatchAge=unknown"),"nonfinite ages");

            Time.Now=200; int acceptedBefore=p.lines.Count; p.BeginFloorTransitionTrace(old);
            for(int i=2;i<=64;i++) p.TraceFloorTransition("stage-"+i);
            Check(p.lines.Count==acceptedBefore+65 && a.Lines==64 && p.Last.Contains("terminal=False") && p.Last.Contains(" line=64 "), "64 normal lines including descriptor (plus old terminal)");
            int frames=Time.Frames, before=p.lines.Count; string sampled=p.order;
            Time.Now=201; p.TraceFloorTransition("stop"); Time.Now=210; p.TraceFloorTransition("stop");
            Check(a.Lines==64 && p.lines.Count==before && p.order==sampled && Time.Frames==frames, "changed or overdue nonterminal cannot exceed cap");
            p.TraceFloorTransition("stop",true);
            Check(!a.Active && a.Lines==65 && p.Last.Contains("stage=stop terminal=True") && p.Last.Contains("stageElapsed=9.000 line=65"), "extra terminal slot retains blocked stage onset");
            int reads=Time.Reads; sampled=p.order;
            p.TraceFloorTransition("stop",true); p.TraceFloorTransitionPacket(255,FloorPacketTraceGate.Dispatch);
            Check(p.lines.Count==before+1 && p.order==sampled && Time.Reads==reads, "no duplicate terminal or late packets");
            p.BeginFloorTransitionTrace(old); p.failSample=true; p.order=""; p.TraceFloorTransition("fault");
            Check(p.order=="RL" && p.Last.EndsWith(" detailError=InvalidOperationException",StringComparison.Ordinal),"native fault captured only on emitted line");
            p.failSample=false; p.failLog=true; p.order=""; p.TraceFloorTransition("fault",true);
            Check(!a.Active && p.order=="RFGL","sink error swallowed after terminal deactivation");
            p.failLog=false; p.BeginFloorTransitionTrace(next); p.IsClient=false; p.BeginFloorTransitionTrace(null);
            Check(!a.Active && p.Last.Contains("target=forge stage=superseded terminal=True"),"previous terminal precedes new descriptor/role guard");

            for(int i=0;i<8192;i++) q.TraceFloorTransitionPacket(42,FloorPacketTraceGate.Dispatch);
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<65536;i++) q.TraceFloorTransitionPacket(42,FloorPacketTraceGate.Dispatch);
            packetBytes=GC.GetAllocatedBytesForCurrentThread()-start;
            Check(packetBytes==0 && b.Dispatch[42]==73728u && b.Gates[0]==73728u && a.Dispatch[42]==0, "warmed packet accounting has no allocation and is isolated");
        }
        public static string Run()
        {
            var old = System.Threading.Thread.CurrentThread.CurrentCulture;
            try {
                System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                RunCases();
                return "W13-06 PASS: C#5 checks="+checks+"; saturating gates=6; opcodes=16/256; missing=8/9; budget=64+1; warmed packets=65536 allocated="+packetBytes+"B";
            } finally { System.Threading.Thread.CurrentThread.CurrentCulture = old; }
        }
    }
}
'@
$fixture = $fixture.Replace('__OBSERVER__',$observer.ToString()).Replace('__BASE__',(': ' + $outputPort[0].ToString())).
    Replace('__TAIL__',$tail.ToString()).Replace('__HOLDER__',$holder.ToString()).
    Replace('__ADAPTERS__',($adapters -join [Environment]::NewLine)).Replace('__DESCRIPTOR__',$descriptor.ToString()).
    Replace('__DISPATCH__',$dispatch.ToString()).Replace('__WIRE__',$key.ToString())
Add-Type -TypeDefinition ((Read-Source $target) + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
