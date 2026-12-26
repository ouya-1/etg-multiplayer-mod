# W17-07: the production policy, both host partials, catalog index, capture core,
# real journal entries, clocks and wire run offline. Only native/session boundaries are substituted.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$dir = 'src/Gameplay/ItemsAndOther/Goop'
$base = '214feb739b29827f3142f7563c1ae54fa8b07e12'
function Source([string]$name) {
    [IO.File]::ReadAllText((Join-Path $root "$dir/EtgMultiplayerGoop$name.cs")).Replace([string][char]13, '')
}
function Before([string]$name) {
    $lines = & git -C $root show ("${base}:$dir/EtgMultiplayerGoop$name.cs")
    if ($LASTEXITCODE -ne 0) { throw "Missing baseline: $name" }
    [string]::Join([char]10, $lines)
}
function Member([string]$s, [string]$start) {
    $at = $s.IndexOf($start, [StringComparison]::Ordinal)
    if ($at -lt 0) { throw "Missing production member: $start" }
    $end = $s.IndexOf(([string][char]10 + '        }'), $at, [StringComparison]::Ordinal)
    if ($end -lt 0) { throw "Missing end: $start" }
    $s.Substring($at, $end + 10 - $at)
}
function Decl([string]$s, [string]$start) {
    $at = $s.IndexOf($start, [StringComparison]::Ordinal)
    if ($at -lt 0) { throw "Missing declaration: $start" }
    $s.Substring($at, $s.IndexOf(';', $at) - $at + 1)
}
$j=Source LiveJournal; $h=Source Causality; $oldJ=Before LiveJournal; $oldH=Before Causality
if ($j -match 'partial\s+class\s+EtgMultiplayerPlugin' -or $j -notmatch 'internal static class GoopLiveJournalPolicy') { throw 'Journal policy was not extracted' }
foreach ($sig in 'public static bool GoopCausalAddPrefix(', 'public static void GoopCausalAddWritten(',
    'public static IEnumerable<CodeInstruction> GoopCausalAddTranspiler(', 'public static bool GoopCausalRemovePrefix(',
    'public static void GoopCausalRemovePostfix(', 'public static void GoopCausalClearPostfix(') {
    if ((Member $oldH $sig) -cne (Member $h $sig)) { throw "Changed physical Harmony/native entry: $sig" }
}
foreach ($head in ($oldJ.Split([char]10) | Where-Object { $_ -like 'using *' })) {
    if (-not $j.Contains($head)) { throw "Missing journal using: $head" }
}
if ($oldH.Substring(0,$oldH.IndexOf('namespace ')) -cne $h.Substring(0,$h.IndexOf('namespace '))) { throw 'Changed host usings' }

$g = Source ''; $cut = Source Baseline; $replay = Source ReplayApply; $hooks = Source CaptureHooks
$state = Source State; $cat = Source DefinitionsSync
$wire=[IO.File]::ReadAllText((Join-Path $root 'src/Networking/EtgMultiplayerGoopWire.cs'))
$common = @($wire; (Source ReplayTimingRules); (Source CaptureReplayCore))
$catalog = @'
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using GoopDefinitionKey = EtgMultiplayer.EtgMultiplayerPlugin.GoopDefinitionKey;
namespace EtgMultiplayer
{
    internal static class GoopDefinitionCatalog
    {
        internal static ulong Fingerprint(GoopDefinition d, bool assets, ref List<GoopDefinition> scratch) { return d == null ? 0UL : 11UL; }
        internal static GoopDefinition Resolve(string key, ulong hash, Dictionary<GoopDefinitionKey, GoopDefinition> byKey,
            Dictionary<string,List<GoopDefinition>> byName, ref bool refresh) { GoopDefinition d; byKey.TryGetValue(new GoopDefinitionKey(key,hash),out d); return d; }
        internal static void TickCatalog(EtgMultiplayerGoopState s, Dictionary<GoopDefinitionKey, GoopDefinition> byKey,
            Dictionary<string,List<GoopDefinition>> byName, ref bool loaded, ref int scene, ref bool pending, ref float retry) {}
'@
foreach ($sig in 'internal static ushort IndexFor(', 'internal static GoopDefinition ByIndex(', 'internal static byte[] BuildTable(',
    'internal static bool AcceptTable(', 'internal static void SendPending(', 'internal static GoopDefinitionKey VerifyForFrame(',
    'private static CompatCustomGoopRegistry ActiveCustomGoops(', 'internal static uint MixBits(') {
    $catalog += [char]10 + (Member $cat $sig)
}
$common += ($catalog + ' } }')
$p = @'
using System;
using System.Collections.Generic;
using System.Collections;
using HarmonyLib;
using UnityEngine;
namespace EtgMultiplayer
{
    internal enum CompatCustomGoopResolveResult { InvalidKey, HashMismatch, Unregistered }
    internal class CompatCustomGoopRegistry
    {
        public static bool IsWireKey(string s) { return false; }
        public bool TryGetWireIdentity(GoopDefinition d, out string n, out ulong h) { n=null; h=0; return false; }
        public bool TryGetKey(GoopDefinition d, out string n) { n=null; return false; }
        public bool MatchesWireIdentity(GoopDefinition d,string n,ulong h) { return false; }
        public CompatCustomGoopResolveResult TryResolveWireEntry(string n,ulong h,out GoopDefinition d) { d=null; return CompatCustomGoopResolveResult.Unregistered; }
    }
    internal static class CompatApi { internal static readonly CompatCustomGoopRegistry CustomGoops = new CompatCustomGoopRegistry(); }
    public struct PeerHandle { public int id; }
    public partial class EtgMultiplayerPlugin
    {
        internal sealed class Peer { public int assignedSlot; public Guid incarnationId; }
        private static EtgMultiplayerPlugin Instance;
        internal static readonly IEqualityComparer<IntVector2> GoopCellComparer = EqualityComparer<IntVector2>.Default;
        internal static DeadlyDeadlyGoopManager.GoopPositionData GoopNativeCellData(DeadlyDeadlyGoopManager m, IntVector2 c) { return null; }
        private static IEnumerable<CodeInstruction> AddGoopCausalWriteWitnesses(IEnumerable<CodeInstruction> source) { return source; }
        private bool goopNativeInstalling, hosting=true, sessionStarted=true;
        private static bool goopNativeAdapterReady = true;
        private int hostFloorCounter=1, myFloor;
        private const int MaxPeers=3;
        private const byte ProtocolRevision = 255;
        private int goopFriendlyAuthorDepth;
        private byte goopCutStage;
        private uint clientGoopBaselineId;
        private readonly List<byte[]> clientGoopBaselineParts = new List<byte[]>();
        private readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
        private readonly Dictionary<DeadlyDeadlyGoopManager,ulong> goopCutManagerRevision = new Dictionary<DeadlyDeadlyGoopManager,ulong>();
        private int debtCalls, repairCalls, sends;
        private byte[] observed;
        private bool BroadcastWorldPacket(byte[] bytes) { sends++; observed=(byte[])bytes.Clone(); return false; }
        private bool CanOpenBaselineTransfers(Peer peer) { return true; }
        private void NoteGoopHostRequest(Peer p, ushort floor, uint cut, byte want, bool baseline,bool fresh,bool gap,bool replay) { debtCalls++; }
        private void QueueGoopChargeRepair(GoopOp op, Peer p, bool provisional=false) { repairCalls++; }
        private void NoteGoopDefinitionNeed() {}
        private void RequestGoopReplay(string reason) {}
        private void LogBoth(string msg) {}
        private void QueueGoopProactiveCutOffer() {}
        private void FlushGoopPendingLogLines() {}
        private void CheckGoopRepairResidual() {}
        private void MaybeRunGoopCellCaptureSelfTest() {}
        private void DrainReceivedGoopOps() {}
        private void TickGoopPostBurstConvergence() {}
        private void TickGoopWatermark() {}
        internal struct GoopNativeAddRefresh {}
        internal struct GoopTransformTiming { public ulong opId; public bool counted; }
        internal IEnumerator ObserveGoopCaptureFlood(DeadlyDeadlyGoopManager m, IEnumerator n, GoopOp op) { return n; }
        internal static bool CanCaptureGoopCell(EtgMultiplayerPlugin p) { return true; }
        internal bool ShouldObserveGoopPosition() { return false; }
        internal bool SetGoopCaptureCellOwner(DeadlyDeadlyGoopManager m, IntVector2 c, bool f) { return false; }
        internal static bool TryReadGoopCaptureRefresh(DeadlyDeadlyGoopManager.GoopPositionData d, out GoopNativeAddRefresh r) { r=new GoopNativeAddRefresh();return false; }
        internal byte[] BuildGoopCaptureDefinitions() { return BuildGoopDefinitionTable(); }
        internal void NoteGoopCaptureDefinitionsBuilt() {}
        internal void BroadcastGoopCaptureDefinitions(byte[] bytes) {}
        internal void SendGoopCaptureDefinitions(byte[] bytes, Peer peer) {}
'@
foreach ($sig in 'internal sealed class GoopOp','internal struct GoopLiveCoverage','internal struct GoopTickClock','internal struct PendingGoopOp') {
    $p += [char]10 + (Member $g $sig)
}
foreach ($sig in 'private static bool IsGoopTransformKind(', 'private static bool IsGoopIgniteKind(',
    'private static float GoopTransformLifespanSeconds(', 'internal struct GoopHostRequestWork') { $p += [char]10 + (Member $replay $sig) }
foreach ($sig in 'internal struct GoopPrimitiveBurnOutcome','public struct GoopAddObservation') { $p += [char]10 + (Member $hooks $sig) }
foreach ($sig in 'private int GoopTransferFloor', 'private void NoteGoopCutManagerMutation(') { $p += [char]10 + (Member $cut $sig) }
foreach ($sig in 'private const int GoopJournalCapacity', 'private const int GoopLiveLimit', 'private const int GoopJournalPruneSlack',
    'private const int GoopLiveDatagramsPerFrame', 'private const uint GoopMinimumLiveTicks', 'private const float GoopBaselineProactiveSeconds',
    'internal const int GoopHostRequestSlots', 'private readonly EtgMultiplayerGoopState goopState',
    'private static readonly Dictionary<GoopDefinitionKey, GoopDefinition> GoopDefinitionCache',
    'private static readonly Dictionary<string, List<GoopDefinition>> GoopNamedDefinitionCache',
    'private static readonly Dictionary<GoopDefinition, GoopDefinitionKey> GoopVerifiedDefinitions',
    'private static bool goopDefinitionCatalogLoaded','private static int goopDefinitionCatalogScene',
    'private static float goopDefinitionCatalogRetryAt','private static int goopDefinitionVerifiedFrame','private static List<GoopDefinition> goopDefinitionPath') {
    $p += [char]10 + (Decl $g $sig)
}
foreach ($sig in 'private const byte GoopCutStageIdle','private const float GoopBaselineServedWindowSeconds','private float goopBaselineServedAt') { $p += [char]10 + (Decl $cut $sig) }
$p += [char]10 + 'private uint goopHostTick { get { return goopState.goopClock.Now; } } }'
$p += @'
    internal sealed class ReferenceComparer<T> : IEqualityComparer<T> where T:class {
        public bool Equals(T a,T b) { return ReferenceEquals(a,b); }
        public int GetHashCode(T v) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(v); }
    }
    internal sealed partial class EtgMultiplayerGoopState {
        internal void ArmKeepingThrottle() {}
        internal ulong nextGoopOpId { get { return Capture.NextGoopOpId; } }
'@
foreach ($sig in 'internal readonly GoopCaptureReplayCore Capture', 'internal readonly Stack<EtgMultiplayerPlugin.GoopOp>',
    'internal readonly byte[][] goopLiveBuffers','internal readonly EtgMultiplayerPlugin.GoopLiveCoverage[]',
    'internal readonly List<EtgMultiplayerPlugin.GoopOp> goopBatch','internal readonly List<EtgMultiplayerPlugin.GoopOp> goopJournal',
    'internal readonly Queue<byte[]> goopResendQueue','internal readonly Queue<EtgMultiplayerPlugin.PendingGoopOp>',
    'internal long goopLiveFlushPaced','internal EtgMultiplayerPlugin.GoopTickClock goopClock','internal long goopStamps',
    'internal long goopDefinitionMismatches','internal long goopDefinitionResolveMisses','internal long goopBaselineRequestsUnserved',
    'internal long goopSourceCauseZeroCaptured','internal long goopCellPublishedAdd','internal long goopCellNestedPrim',
    'internal readonly List<GoopDefinition> goopDefinitions','internal readonly List<EtgMultiplayerPlugin.GoopDefinitionKey> goopRegisteredDefinitionKeys',
    'internal readonly List<EtgMultiplayerPlugin.GoopDefinitionKey> goopReceivedDefinitionKeys',
    'internal readonly Dictionary<EtgMultiplayerPlugin.GoopDefinitionKey, ushort>','internal readonly Dictionary<string, GoopDefinition> goopDefinitionByName',
    'internal CompatCustomGoopRegistry goopCustomRegistry','internal long goopDefinitionTablesSent',
    'internal readonly List<EtgMultiplayerPlugin.GoopPrimitiveBurnOutcome>','internal readonly List<GoopOpWire> goopOpWireScratch',
    'internal readonly EtgMultiplayerPlugin.GoopHostRequestWork[]','internal ulong goopGlobalClearWatermark','internal bool goopReplayJobActive') {
    $p += [char]10 + (Decl $state $sig)
}
$common += ($p + ' } }')
$native = @'
public struct IntVector2 { public int x,y; }
public class GoopDefinition {
    public string name; public bool usesLifespan, CanBeFrozen, CanBeElectrified, CanBeIgnited, ignitionChangesLifetime;
    public float lifespan, fadePeriod, freezeLifespan, electrifiedTime, ignitedLifetime;
}
public class DeadlyDeadlyGoopManager {
    public GoopDefinition goopDefinition;
    public class GoopPositionData { public bool IsOnFire; public float remainingLifespan; }
}
public static class BraveTime { public static float ScaledTimeSinceStartup; }
namespace UnityEngine { public static class Time { public static float unscaledTime; public static int frameCount; } }
namespace HarmonyLib { public class CodeInstruction {} }
'@
$checks = @'
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks;
        private static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
        private static DeadlyDeadlyGoopManager M(string name)
        {
            return new DeadlyDeadlyGoopManager { goopDefinition = new GoopDefinition {
                name=name, usesLifespan=true, lifespan=2f, fadePeriod=0.5f, CanBeIgnited=true, ignitionChangesLifetime=true, ignitedLifetime=3f } };
        }
        private void Shape(DeadlyDeadlyGoopManager m)
        {
            GoopRecord(this,m,GoopWire.OpCircle,1f,-2f,3f,0f,0f,-17,true);
        }
        private void Cell(DeadlyDeadlyGoopManager m, int x)
        {
            GoopRecordCell(this,m,m==null ? GoopWire.OpForceClearCell : GoopWire.OpAddCell,x,2,m==null ? 0f : 0.5f);
        }
        private void Admission()
        {
            var s=goopState; var m=M("oil");
            GoopRecord(this,null,GoopWire.OpCircle,0,0,float.NaN,0,0,7,false);
            GoopRecord(this,m,GoopWire.OpCircle,0,0,65,0,0,7,false);
            Cell(m,int.MaxValue); Shape(new DeadlyDeadlyGoopManager()); Cell(new DeadlyDeadlyGoopManager(),1);
            Check(s.nextGoopOpId==1 && s.goopJournal.Count==0 && s.goopBatch.Count==0,"invalid geometry or missing definition appended");
            Check(s.goopDefinitions.Count==0 && s.goopCellNoDefinition==1 && s.Capture.FlushAt<0,"early gates registered a definition or armed flush");
            var unnamed=M(""); Shape(unnamed); Cell(unnamed,1);
            Check(s.Capture.DefinitionOverflow==2 && s.goopJournal.Count==0 && s.nextGoopOpId==1,"invalid index admitted");
            for(int i=0;i<64;i++) { m=M("oil"+i); Shape(m); }
            Shape(M("overflow")); Cell(M("overflow"),1);
            Check(s.Capture.DefinitionOverflow==4 && s.goopDefinitions.Count==64 && s.nextGoopOpId==65,"definition cap");
            Check(s.goopJournal.Count==64 && s.goopBatch.Count==64 && s.goopStamps==64,"overflow mutated journal");
            Check(GoopDefinitionByIndex(63)==m.goopDefinition && GoopDefinitionByIndex(64)==null,"qualified catalog index");
            Cell(m,1);
            Check(s.goopJournal[64].definitionIndex==63 && s.goopJournal[64].opId==65,"known index remains admissible at cap");
        }
        private void Prune(bool cutting)
        {
            var s=goopState; int cap=cutting ? 1536 : 768;
            if(cutting) { goopCutStage=1; s.Capture.BeginCut(); }
            for(int i=0;i<cap+64;i++) Cell(null,0);
            GoopOp head=s.goopJournal[0];
            Check(s.goopJournal.Count==cap+64 && head.opId==1 && head.references==2 && s.Capture.ExpiredReplayRejects==0,"strict prune boundary");
            Cell(null,0);
            Check(s.goopJournal.Count==cap && s.goopJournal[0].opId==66 && s.Capture.ExpiredReplayRejects==65,"prune exact run");
            Check(s.goopBatch[0]==head && head.references==1 && s.goopFreeCells.Count==0,"prune destroyed unsent head");
            Check(s.goopBatch.Count==Math.Min(1024,cap+65) && s.Capture.DeferredLiveFrom==(cutting ? 1025UL : 0UL),"live cap/defer cursor");
            Check(s.goopGlobalClearWatermark==(ulong)(cap+65),"static force-clear watermark");
            if(!cutting) return;
            for(int i=cap+65;i<2575;i++) Cell(null,0);
            Check(s.goopJournal[0].opId==976 && s.Capture.DeferredLiveFrom==1025 && s.goopBatch.Count==1024,"deferred op still replayable at 2575");
            Cell(null,0);
            Check(s.goopJournal[0].opId==1041 && s.goopJournal.Count==cap && s.goopBatch.Count==1024,"deferred op evicted at 2576");
            var peer=new Peer { assignedSlot=1, incarnationId=Guid.NewGuid() };
            peers.Add(new PeerHandle {id=1}, peer);
            PrepareGoopLiveBatch();
            var coverage=s.goopLiveCoverage[1];
            Check(coverage.peer==peer && coverage.debtThrough==1040 && s.Capture.LiveDebtPending,
                "lost prefix not retained per peer");
            Check(debtCalls==0 && s.Capture.DeferredLiveFrom==s.goopJournal[0].opId,"active cut opened fresh debt or lost cursor");
            goopCutStage=0; s.Capture.EndCut(); PrepareGoopLiveBatch();
            Check(debtCalls==1 && coverage.confirmed==0,"idle host did not request uncovered prefix");
        }
        private void Dirt()
        {
            var s=goopState; var m=M("oil");
            Cell(m,0); Check(goopCutManagerRevision.Count==0,"idle mutation");
            goopCutStage=1; s.Capture.BeginCut(); Cell(m,1); Shape(m);
            Check(goopCutManagerRevision[m]==2 && s.goopGlobalClearWatermark==0,"dirty manager during cut");
            Cell(null,0); Check(goopCutManagerRevision[m]==2 && s.goopGlobalClearWatermark==1,"global clear must not dirty arbitrary manager");
            s.Capture.EndCut(); Cell(m,2);
            Check(goopCutManagerRevision[m]==2,"dirty manager after collection");
        }
        private string Bytes()
        {
            var s=goopState; var m=M("oil"); goopFriendlyAuthorDepth=1;
            BraveTime.ScaledTimeSinceStartup=10f; Time.unscaledTime=700f;
            Shape(m); Cell(null,5);
            Check(s.Capture.FlushAt==700f && s.goopJournal[0].recordedAt==10f && s.goopJournal[0].tick==500,"clock domains at capture");
            Check(s.goopJournal[0].references==2 && s.goopJournal[1].references==2,"two independent owners");
            Time.unscaledTime=900f;
            Check(RemainingTicks(10f,2.5f)==126u && RemainingTicks(10f,float.MaxValue)==uint.MaxValue,"unscaled elapsed changed lifespan");
            BraveTime.ScaledTimeSinceStartup=10.5f; TickGoop();
            Check(sends==1 && observed!=null && observed.Length==16+2*44 && observed[4]==0x48 && observed[5]==255,"live wire header/length");
            Check(s.goopBatch.Count==0 && s.Capture.BatchSent==0 && s.goopJournal.Count==2 && s.goopFreeCells.Count==0,"false broadcast must retain replay work, not retry the live lane");
            Check(s.goopJournal[0].references==1 && s.goopJournal[1].references==1,"failed broadcast lost journal ownership");
            Check(GoopWire.ReadUInt32(observed,6)==1 && GoopWire.ReadUInt32(observed,12)==525 && GoopWire.ReadUInt32(observed,24)==500,"sequence and host/creation ticks");
            Check(GoopWire.ReadUInt32(observed,28)==101 && GoopWire.ReadUInt32(observed,72)==uint.MaxValue,"finite vs eternal");
            Check(GoopWire.DecodeSuppressSplashes(observed,16) && GoopWire.DecodeFriendlySource(observed,16) && unchecked((int)GoopWire.DecodeSourceCauseWord(observed,16))==-17,"cause and splash/friendly flags");
            var data=new List<GoopOpWire>(); uint seq; GoopWireError err;
            Check(GoopWire.TryReadOpsInto(observed,255,1,data,out seq,out err) && data.Count==2 && data[0].ax==1f && data[0].ay==-2f && data[0].bx==3f && data[1].ax==5f,"wire decode");
            bool cut;
            byte[] rep=BuildGoopOps(s.goopJournal,0,2,17,true,out cut);
            Check(!cut && rep!=observed && GoopWire.TryReadOpsInto(rep,255,1,data,out seq,out err) && seq==17 && data.Count==2 && data[0].opId==1 && data[1].opId==2,"journal replay after refused live broadcast");
            BraveTime.ScaledTimeSinceStartup=15;
            byte[] expired=BuildGoopOps(s.goopJournal,0,1,18,true), spent=BuildGoopOps(s.goopJournal,0,1,19,false);
            Check(GoopWire.ReadUInt32(expired,28)==0 && GoopWire.ReadUInt32(spent,28)==1,"expired replay vs minimum live remainder");
            s.goopJournal[0].suspendedFloods=1;
            var withheld=BuildGoopOps(s.goopJournal,0,1,20,false,out cut);
            Check(cut && withheld==null && repairCalls==1 && s.goopJournal.Count==2,"charge tail must retain repair ownership");
            return Convert.ToBase64String(observed)+":"+Convert.ToBase64String(rep)+":"+Convert.ToBase64String(expired)+":"+Convert.ToBase64String(spent);
        }
        public static string Run()
        {
            checks=0; BraveTime.ScaledTimeSinceStartup=0; Time.unscaledTime=0;
            new EtgMultiplayerPlugin().Admission();
            new EtgMultiplayerPlugin().Prune(false); new EtgMultiplayerPlugin().Prune(true); new EtgMultiplayerPlugin().Dirt();
            string bytes=new EtgMultiplayerPlugin().Bytes();
            Check(!typeof(GoopDefinitionKey).IsPublic && typeof(GoopDefinitionKey).DeclaringType==typeof(EtgMultiplayerPlugin),"qualified key moved");
            return checks.ToString()+":"+bytes;
        }
    }
}
'@
# Compile real files as separate C#5 syntax trees: global aliases retain their production lookup scope.
[void][Reflection.Assembly]::Load('Microsoft.CodeAnalysis.CSharp')
$options=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
    [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator) |
        Where-Object { [IO.Path]::GetFileName($_) -in @('System.Private.CoreLib.dll','System.Runtime.dll','System.Collections.dll','System.Runtime.InteropServices.dll','System.Reflection.Emit.ILGeneration.dll','System.Reflection.Emit.Lightweight.dll','System.Reflection.Primitives.dll','netstandard.dll') } |
        ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) }
)
function Exercise([string]$tag,[string]$journal,[string]$hostPart) {
    $trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach($unit in (@($journal,$hostPart,$native,$checks)+$common)) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([string]$unit,$options)
    })
    $assembly=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create("GoopJournal_$tag",$trees,$refs,
        [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary))
    $memory=[IO.MemoryStream]::new()
    try {
        $emitted=$assembly.Emit($memory)
        if (-not $emitted.Success) { throw "$tag C#5: $([string]::Join([char]10, @($emitted.Diagnostics | Where-Object Severity -eq Error)))" }
        $type=[Reflection.Assembly]::Load($memory.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
        $flags=[Reflection.BindingFlags]'Instance,Public,NonPublic,DeclaredOnly'
        [PSCustomObject]@{ Signature=$type.GetMethod('Run').Invoke($null,$null); Fields=($type.GetFields($flags).Name | Sort-Object) -join ',' }
    } finally { $memory.Dispose() }
}
$prior=Exercise Baseline $oldJ $oldH
$current=Exercise Current $j $h
if ($prior.Fields -cne $current.Fields) { throw 'Direct plugin fields changed' }
if ($prior.Signature -cne $current.Signature) { throw 'Captured/replayed bytes or test count differ' }
Write-Output ("PASS W17-07 C#5: {0} runtime checks per revision; 4 live/replay packets byte-identical vs 214feb739; 6 unchanged Harmony/native entries; field shape equal." -f $current.Signature.Split(':')[0])
