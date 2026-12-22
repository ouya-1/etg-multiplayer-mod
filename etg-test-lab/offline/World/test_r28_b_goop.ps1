#requires -Version 7.0
param([switch]$BeforeR28B) # Run only the pinned historical control (expected exit 1).
# Compile production request, replay, settlement and receive paths. The transport
# consumes packets synchronously; the native force clear is a counted side effect.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
function Plain([string]$path) {
    for ($p = [IO.Path]::GetFullPath($path); $p; $p = [IO.Path]::GetDirectoryName($p)) {
        if ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse: $p" }
    }
}
Plain $PSCommandPath
$src = Join-Path $root 'src'
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
. (Join-Path $PSScriptRoot 'test_goop_cell_capture.ps1')
$byLeaf = Get-H2UnitIndex $src
$goop = $byLeaf.get_Item('EtgMultiplayerGoop.cs')
Plain $goop
$units = foreach ($part in 'Protocol','GoopWire','ReliableStream','Transport','TransportPolicy','WorkScheduler') {
    $p = $byLeaf.get_Item("EtgMultiplayer$part.cs")
    Plain $p
    $p
}

$members = @'
GoopOp GoopTickClock goopHostTick GoopHostRequestWork HandleGoopRequest NoteGoopHostRequest
GoopAddObservation GoopAddObservationHook
ConsumeGoopHostRequest ClearGoopHostRequestSlots StartGoopReplayJob BuildGoopReplayDatagrams
FinishGoopReplayJob GoopLiveCoverage
GoopResendJobSlotOwned ClearGoopResendJobs TickGoopResend BuildGoopOps RemainingTicks
HandleGoopOps LogGoopOpsAreaOutOfRange PendingGoopOp DrainReceivedGoopOps ApplyGoopOp
IsGoopOpApplied MarkGoopOpApplied IsGoopIgniteKind IsGoopTransformKind SettleGoopOp
NoteGoopUnresolved MinGoopUnresolved GoopCut GoopRepairSettled RequestGoopReplay RequestGoopBaseline
GoopDefinitionWant NoteGoopDefinitionNeed GoopBaselineWantAllowed TickGoopRepair PublishGoopBaselineCut
'@ -split '\s+'
if ($BeforeR28B) { $members += 'StartGoopSettleJob','BuildGoopSettleDatagrams','FinishGoopSettleJob' }
$fixture = @'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
static class Time { public static float unscaledTime = 1; }
static class BraveTime { public static float ScaledTimeSinceStartup { get { return Time.unscaledTime; } } }
class GameManager { public static GameManager Instance; public bool IsLoadingLevel; }
static class StaticReferenceManager { public static List<DeadlyDeadlyGoopManager> AllGoops; }
class GoopDefinition { public bool usesLifespan, ignitionChangesLifetime; }
struct IntVector2 { public IntVector2(int x,int y) {} }
struct Vector2 { public Vector2(float x,float y) {} }
class DeadlyDeadlyGoopManager {
    public class GoopPositionData { public bool IsOnFire; public float remainingLifespan; }
    public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(GoopDefinition d) { throw new NotSupportedException(); }
    public void AddGoopCircle(Vector2 p,float a,int b,bool c,int d) { throw new NotSupportedException(); }
    public void AddGoopRing(Vector2 p,float a,float b,int c,bool d,int e) { throw new NotSupportedException(); }
    public void AddGoopLine(Vector2 p,Vector2 q,float a) { throw new NotSupportedException(); }
    public void AddGoopRect(Vector2 p,Vector2 q) { throw new NotSupportedException(); }
    public void RemoveGoopCircle(Vector2 p,float a) { throw new NotSupportedException(); }
    public void IgniteGoopCircle(Vector2 p,float a) { throw new NotSupportedException(); }
    public void FreezeGoopCircle(Vector2 p,float a) { throw new NotSupportedException(); }
    public void ElectrifyGoopCircle(Vector2 p,float a) { throw new NotSupportedException(); }
    public void IgniteGoopLine(Vector2 p,Vector2 q,float a) { throw new NotSupportedException(); }
    public void FreezeGoopLine(Vector2 p,Vector2 q,float a) { throw new NotSupportedException(); }
    public void ElectrifyGoopLine(Vector2 p,Vector2 q,float a) { throw new NotSupportedException(); }
}
class EtgMultiplayerPlugin {
    const byte ProtocolRevision = WireProtocol.Revision;
    const int MaxPeers = 3, GoopBaselinePhaseIdle = 0, GoopBaselinePhaseInstalling = 3, GoopBaselinePhaseCommitting = 4;
    static EtgMultiplayerPlugin Instance;
    internal class Peer { public int assignedSlot; public Guid incarnationId = Guid.NewGuid();
        public ulong goopBandFirst; public float goopFreshBaselineAt; }
    readonly Peer[] connected = new Peer[MaxPeers+1];
    Peer FindPeerBySlot(int slot) { return connected[slot]; }
    bool hosting, verboseLogs, sessionStarted = true, goopNativeAdapterReady = true, goopPostSettleBaselineNeeded;
    int GoopTransferFloor = 1, sessionEpoch = 1, myFloor = 1, clientGoopBaselinePhase, manualPeer;
    uint clientGoopBaselineId;
    long goopBaselineShapeRejects;
    bool IsClient { get { return !hosting; } }
    int opens, logs, clears;
    bool CanOpenBaselineTransfers(Peer p) { opens++; return true; }
    void LogBoth(string s) { logs++; }
    void EnqueueGoopLogLine(string s) { logs++; }
    object[] goopChargeRepairs = new object[MaxPeers+1];
    void QueueGoopChargeRepair(GoopOp op,Peer p,bool provisional=false) { throw new NotSupportedException(); }
    void TickGoopBaselineWatchdog() {}
    void ResetGoopFloods() {}
    struct GoopTransformTiming { public struct Burn { public ulong burnOpId; }
        public static bool IsUnlitOutcome(GoopOpWire op) { return false; }
        public static void RetireBurn(EtgMultiplayerPlugin p,DeadlyDeadlyGoopManager m,IntVector2 c) { throw new NotSupportedException(); } }
    struct GoopTransformWrite { public struct Owners {} }
    internal struct GoopNativeAddRefresh {} // Opaque native snapshot; this fixture replays clears and expiry markers.
    static IEqualityComparer<IntVector2> GoopCellComparer = EqualityComparer<IntVector2>.Default;
    readonly List<int> goopCellCreations = new List<int>();
    ulong goopApplyingOpId;
    bool goopApplyingCreation, goopApplyingFriendly;
    GoopDefinition GoopDefinitionByIndex(ushort i) { throw new NotSupportedException(); }
    bool GoopReplayCellForceClear(int x,int y) { if(!applyingNetworkGoop || goopApplyingOpId==0) throw new Exception(); clears++; return true; }
    bool GoopReplayCellAdd(DeadlyDeadlyGoopManager m,IntVector2 c,float f,bool b,int i) { throw new NotSupportedException(); }
    bool GoopReplayCellRemove(DeadlyDeadlyGoopManager m,IntVector2 c) { throw new NotSupportedException(); }
    bool GoopReplayCellIgnite(DeadlyDeadlyGoopManager m,IntVector2 c) { throw new NotSupportedException(); }
    bool GoopNativeCellState(DeadlyDeadlyGoopManager m,IntVector2 c,out bool a,out bool b) { throw new NotSupportedException(); }
    Dictionary<IntVector2,DeadlyDeadlyGoopManager.GoopPositionData> GoopNativeCells(DeadlyDeadlyGoopManager m) { throw new NotSupportedException(); }
    float SanitizeGoopFadePeriod(GoopDefinition d) { throw new NotSupportedException(); }
    GoopTransformTiming GoopAgeTransformOp(GoopDefinition d,DeadlyDeadlyGoopManager m,GoopOpWire op,bool r,float q) { throw new NotSupportedException(); }
    void GoopAgeReplayedOp(GoopDefinition d,DeadlyDeadlyGoopManager m,GoopOpWire op,bool r,float q) { throw new NotSupportedException(); }
    enum SendResult { Sent, BufferConsumed }
    byte[] repair;
    void SendWorldPacket(byte[] packet,int peer) { repair=packet; }
    SendResult TrySendWorldPacketToPeer(byte[] packet,int peer) { repair=packet; return SendResult.Sent; }
    readonly List<GoopOpWire> decoded = new List<GoopOpWire>();
    readonly List<byte[]> copies = new List<byte[]>();
    int packets, expiredSent;
    bool capture=true;
    ulong first,last;
    byte[] prev;
    bool good=true;
    bool BroadcastWorldPacket(byte[] packet) {
        GoopWireError e; uint seq;
        if (!GoopWire.TryReadOpsInto(packet,ProtocolRevision,null,decoded,out seq,out e)
            || packet[GoopWire.OpsFlagsOffset]!=GoopWire.OpsFlagReplay) throw new Exception("bad replay");
        if(packets==0) first=decoded[0].opId;
        else good &= !object.ReferenceEquals(prev,packet) && last+1==decoded[0].opId;
        foreach(var op in decoded) if(op.remainingTicks==GoopWire.MissingRemainingTicks) expiredSent++;
        prev=packet; packets++;
        last=decoded[decoded.Count-1].opId;
        if(capture) copies.Add((byte[])packet.Clone());
        return true;
    }
    static int checks, failures;
    static void Check(bool ok,string name) { checks++; if(!ok) {failures++; Console.WriteLine("FAIL "+name);} }
    static EtgMultiplayerPlugin Host(int firstId,int n) {
        var h=new EtgMultiplayerPlugin {hosting=true};
        for(int i=1;i<=MaxPeers;i++) h.connected[i]=new Peer {assignedSlot=i};
        for(int i=0;i<n;i++) h.goopJournal.Add(new GoopOp {op=GoopWire.OpForceClearCell,
            opId=(ulong)(firstId+i), references=1, lifespanSeconds=float.MaxValue});
        return h;
    }
    // R34A: only a journaled op with an elapsed lifetime can produce a
    // settlement. Missing journal entries require a covering baseline instead.
    static EtgMultiplayerPlugin Expired(int n,int live=0) {
        var h=Host(1,live+n);
        for(int i=live;i<h.goopJournal.Count;i++) {
            var op=h.goopJournal[i];
            op.op=GoopWire.OpCircle; op.bx=1f;
            op.sourceCauseId=GoopWire.EncodeSourceCause(GoopWire.SourceCauseNone);
            op.lifespanSeconds=.5f; // recorded at t=0; replay at t=1
        }
        return h;
    }
    byte[] ExpiredWire(ulong firstId,int n,uint sequence) {
        var packet=GoopWire.BuildSettleMarkers(firstId,n,sequence,0,ProtocolRevision);
        GoopWire.WriteUInt32(packet,12,goopHostTick); // current send tick, original op ticks
        return packet;
    }
    static byte[] Request(uint cut, byte want=GoopWire.RequestWantReplay,ushort floor=1) {
        return GoopWire.BuildRequest(floor,cut,want,ProtocolRevision);
    }
    static bool Equal(byte[] a,byte[] b) {
        if(a.Length!=b.Length) return false;
        for(int i=0;i<a.Length;i++) if(a[i]!=b[i]) return false;
        return true;
    }
    static void Admission() {
        var h=Host(1,40); var p=h.connected[1];
        h.goopDefinitions.Add(new GoopDefinition());
        h.HandleGoopRequest(Request(12),p);
        h.HandleGoopRequest(Request(0,7,2),p);
        var w=h.goopHostRequests[1];
        Check(w.cut==12 && w.floor==1 && w.arrivals==1 && w.hasReplay && !w.hasBaseline &&
            !h.goopDefinitionResendPending && h.opens==1 && p.goopBandFirst==13,"wrong floor polluted work");
        int opens=h.opens;
        h.HandleGoopRequest(new byte[1],p);
        Check(h.goopInvalidDrops==1 && h.opens==opens,"malformed request");
        p.incarnationId=Guid.NewGuid();
        h.HandleGoopRequest(Request(30),p);
        w=h.goopHostRequests[1];
        Check(w.incarnation==p.incarnationId && w.cut==30 && w.arrivals==1 && !w.hasBaseline,"rebind merged stale work");
        h.TickGoopResend();
        Check(h.packets==1 && h.first==31 && h.last==40,"new origin not served");
        var c=new EtgMultiplayerPlugin();
        c.HandleGoopRequest(Request(0),p);
        h.HandleGoopOps(GoopWire.BuildSettleMarkers(1,1,1,0,ProtocolRevision));
        Check(c.opens==0 && h.pendingGoopOps.Count==0,"wrong-direction traffic");
    }
    static void InFlight() {
        var h=Host(1,40); var p=h.connected[1];
        h.HandleGoopRequest(Request(11),p); h.TickGoopResend();
        Check(h.packets==2 && h.first==12 && h.last==39 && h.good && h.goopReplayJobActive,"paced replay first tick");
        h.HandleGoopRequest(Request(4),p);
        h.HandleGoopRequest(Request(8),p);
        h.HandleGoopRequest(Request(35,GoopWire.RequestWantBaseline),p);
        h.TickGoopResend();
        var w=h.goopHostRequests[1];
        Check(h.last==40 && w.hasReplay && w.cut==4 && w.hasBaseline,"active replay consumed lower cut");
        h.packets=0; h.TickGoopResend(); h.TickGoopResend();
        Check(h.first==5 && h.last==40 && h.good && h.goopHostRequests[1].hasBaseline,"follow-up replay or baseline lost");
        Check(h.goopJournal.TrueForAll(o=>o.references==1),"pinned replay refs not released");
        h=Host(1,41); p=h.connected[1];
        h.HandleGoopRequest(Request(0),p); h.TickGoopResend();
        p.incarnationId=Guid.NewGuid(); h.HandleGoopRequest(Request(39),p);
        h.packets=0; h.TickGoopResend(); h.TickGoopResend();
        Check(h.packets==1 && h.first==40 && h.last==41 && h.goopJournal.TrueForAll(o=>o.references==1),
            "old incarnation continued or ate replacement");
        h=Host(1,41); p=h.connected[1];
        h.HandleGoopRequest(Request(0),p); h.TickGoopResend();
        h.ClearGoopResendJobs(); h.ClearGoopHostRequestSlots(); h.GoopTransferFloor=2; h.TickGoopResend();
        Check(h.packets==2 && h.goopJournal.TrueForAll(o=>o.references==1) && !h.goopReplayJobActive,"floor clear");
    }
    static void Scheduling() {
        var h=Host(1,41); var p=h.connected[1];
        h.HandleGoopRequest(Request(0),p); h.TickGoopResend();
        h.HandleGoopRequest(Request(0),p);
        h.HandleGoopRequest(Request(40),h.connected[2]);
        h.TickGoopResend(); h.packets=0; h.TickGoopResend();
        Check(h.packets==1 && h.first==41 && h.goopHostRequests[1].hasReplay,"follow-up starved neighbor");
        h.packets=0; h.TickGoopResend();
        Check(h.packets==2 && h.first==1 && h.last==28,"requester not revisited");

        h=Host(15,14);
        h.HandleGoopRequest(Request(14),h.connected[1]);
        h.HandleGoopRequest(Request(0),h.connected[2]);
        h.TickGoopResend();
        Check(h.packets==1 && Equal(h.copies[0],h.BuildGoopOps(h.goopJournal,0,14,1,true))
            && h.goopLiveDebtPending && h.goopLiveCoverage[2].debtThrough==14 && h.goopLiveCoverage[1].debtThrough==0
            && h.goopHostRequests[2].freshCut && h.goopHostRequests[2].hasBaseline && !h.goopHostRequests[2].hasReplay,
            "missing prefix is per-peer debt, not a broadcast expiry");
        h=Expired(14,14);
        h.HandleGoopRequest(Request(0),h.connected[1]); h.TickGoopResend();
        Check(h.packets==2 && h.good && Equal(h.copies[0],h.BuildGoopOps(h.goopJournal,0,14,1,true))
            && Equal(h.copies[1],h.ExpiredWire(15,14,2)),"same-size replay and settle must not alias");

        h=Host(1,30); p=h.connected[1];
        h.HandleGoopRequest(Request(0),p);
        h.HandleGoopRequest(Request(28,GoopWire.RequestWantBaseline),p);
        h.goopJournal.RemoveRange(0,12);
        h.TickGoopResend();
        var w=h.goopHostRequests[1];
        Check(h.packets==0 && h.goopUncoverableReroutes==1 && w.hasBaseline && w.freshCut && !w.hasReplay
            && h.goopLiveDebtPending && h.goopLiveCoverage[1].debtThrough==12 && h.goopLiveCoverage[1].confirmed==0,
            "journal rolled before replay: require a covering cut, never settle the missing band");
    }
    static void Settlement() {
        var h=Expired(40); var p=h.connected[1];
        h.HandleGoopRequest(Request(10),p);
        h.HandleGoopRequest(Request(23),p);
        h.HandleGoopRequest(Request(40,GoopWire.RequestWantBaseline),p);
        h.TickGoopResend();
        Check(h.first==11 && h.last==38 && h.packets==2 && h.good,"settle lower band overwritten");
        h.HandleGoopRequest(Request(2),p);
        h.TickGoopResend();
        Check(h.last==40 && h.goopHostRequests[1].hasReplay && h.goopHostRequests[1].cut==2
            && h.goopHostRequests[1].hasBaseline,"lost new settle");
        h.packets=0; h.TickGoopResend();
        Check(h.first==3 && h.last==30,"requeued settle starts at right cut");
        p.incarnationId=Guid.NewGuid(); h.packets=0; h.TickGoopResend();
        Check(h.packets==0 && !h.goopReplayJobActive && h.goopReplayBuilt==5 && h.expiredSent==58
            && h.goopHostRequests[1].hasBaseline
            && h.goopJournal.TrueForAll(o=>o.references==1) && Equal(h.copies[4],h.ExpiredWire(17,14,5)),
            "old sender continued or partial convergence lost");
        h=Expired(40); p=h.connected[1]; h.HandleGoopRequest(Request(0),p);
        h.GoopTransferFloor=2; h.TickGoopResend();
        Check(h.packets==0,"queued settlement crossed floors");
        h=Expired(40); p=h.connected[1]; h.HandleGoopRequest(Request(0),p);
        h.TickGoopResend(); h.GoopTransferFloor=2; h.TickGoopResend();
        Check(h.packets==2 && !h.goopReplayJobActive && h.goopJournal.TrueForAll(o=>o.references==1),
            "active settlement crossed floors");
        for(int n=1;n<=GoopWire.MaxOpsPerMessage;n++) {
            h=Expired(n); h.HandleGoopRequest(Request(0),h.connected[1]); h.TickGoopResend();
            Check(h.packets==1 && h.goopExpiredReplayMarkers==n && Equal(h.copies[0],h.ExpiredWire(1,n,1)),
                "marker wire parity "+n);
            h=Host(n+1,1); h.HandleGoopRequest(Request(0),h.connected[1]); h.TickGoopResend();
            Check(h.packets==0 && h.goopLiveCoverage[1].debtThrough==(ulong)n && h.goopLiveCoverage[1].confirmed==0
                && h.goopHostRequests[1].freshCut && h.goopHostRequests[1].hasBaseline,"evicted is not expired "+n);
        }
    }
    void Receive(byte[] packet) { HandleGoopOps(packet); DrainReceivedGoopOps(); }
    static void Saturation() {
        var h=Host(513,1); var c=new EtgMultiplayerPlugin();
        byte[] op=h.BuildGoopOps(h.goopJournal,0,1,1,false);
        c.Receive(op);
        Check(c.goopUnresolvedOpIds.Count==512 && c.goopSnapshotRequired && c.goopBaselineRequested
            && c.clears==0 && c.goopOpApplyFaults==0,"513th refused op silently lost");
        c.Receive(GoopWire.BuildSettleMarkers(514,1,2,0,ProtocolRevision));
        for(int i=1;i<=512;i+=14) c.Receive(GoopWire.BuildSettleMarkers((ulong)i,Math.Min(14,513-i),(uint)i+2,0,ProtocolRevision));
        c.TickGoopRepair();
        Check(c.goopUnresolvedOpIds.Count==512 && c.pendingGoopOps.Count==512 && c.GoopCut()==0 &&
            c.goopSnapshotRequired && c.repair!=null && c.repair[12]==GoopWire.RequestWantBaseline,
            "queued settlements crossed the snapshot barrier or hid the dropped ID");
        c.PublishGoopBaselineCut(514); c.Receive(h.BuildGoopOps(h.goopJournal,0,1,120,true));
        Check(c.GoopCut()==514 && !c.goopSnapshotRequired && c.clears==0 && c.goopReplayDuplicates==1 &&
            c.goopUnresolvedOpIds.Count==0 && c.goopUnresolvedAsks.Count==0 && c.pendingGoopOps.Count==0,"baseline cut not authoritative");
        c=new EtgMultiplayerPlugin();
        for(ulong id=1;id<=512;id++) c.NoteGoopUnresolved(id,true);
        c.NoteGoopUnresolved(200,true);
        Check(c.goopUnresolvedDropped==0 && !c.goopSnapshotRequired && c.goopUnresolvedAsks.Count==512,
            "full-window duplicate is not overflow");
        c=new EtgMultiplayerPlugin(); h=Host(1,2);
        c.Receive(h.BuildGoopOps(h.goopJournal,0,1,11,false));
        c.Receive(h.BuildGoopOps(h.goopJournal,1,1,10,false));
        byte[] replay=h.BuildGoopOps(h.goopJournal,1,1,10,true);
        c.Receive(replay); c.Receive(replay);
        Check(c.clears==2 && c.goopStaleDatagramDrops==1 && c.goopReplayDuplicates==1 && c.GoopCut()==2,
            "stale live and older replay idempotence");
    }
    static long Warm() {
        var r=Host(1,28); var s=Expired(28); var gap=Host(29,1);
        var c=new EtgMultiplayerPlugin();
        var request=Request(0);
        byte[] clear=r.BuildGoopOps(r.goopJournal,1,1,2,true);
        byte[] expired=GoopWire.BuildSettleMarkers(1,1,1,0,ProtocolRevision);
        r.capture=s.capture=gap.capture=false;
        bool ok=true; long start=0;
        for(int i=-512;i<8192;i++) {
            if(i==0) start=GC.GetAllocatedBytesForCurrentThread();
            r.packets=s.packets=0;
            r.HandleGoopRequest(request,r.connected[1]); r.TickGoopResend(); r.TickGoopResend();
            s.HandleGoopRequest(request,s.connected[1]); s.TickGoopResend(); s.TickGoopResend();
            gap.HandleGoopRequest(request,gap.connected[1]); gap.TickGoopResend();
            ok &= gap.packets==0 && gap.goopLiveCoverage[1].debtThrough==28 && gap.goopHostRequests[1].freshCut;
            ok &= r.good && s.good && r.packets==2 && s.packets==2 && r.first==1 && r.last==28 && s.first==1 && s.last==28;
            // Each clear waits on a gap, then executes once despite a duplicate replay.
            ulong id=(ulong)(i+513)*2;
            GoopWire.WriteUInt64(clear,GoopWire.OpsHeaderSize,id);
            GoopWire.WriteUInt64(expired,GoopWire.OpsHeaderSize,id-1);
            c.Receive(clear); c.Receive(expired); c.Receive(clear); c.Receive(clear);
            ok &= c.GoopCut()==id && c.clears==i+513 && c.goopReplayDuplicates==i+513 && c.goopOpApplyFaults==0;
        }
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(ok && r.logs==0 && s.logs==0 && gap.logs==0 && c.goopUnresolvedAsks.Count==0
            && r.expiredSent==0 && s.expiredSent==28*(8192+512),"active warmed queue invariants");
        Check(bytes==0,"warm allocation");
        return bytes;
    }
    public static int Main() {
        Check(ProtocolRevision==255 && WireProtocol.CompatibilityRevision==411,"protocol");
        Admission(); InFlight(); Scheduling(); Settlement(); Saturation();
        long bytes=Warm();
        Console.WriteLine("R28B checks={0} failures={1} warm=8192 allocatedBytes={2} wire={3} compat={4} nativeUnityExecution=false network=false",
            checks,failures,bytes,ProtocolRevision,WireProtocol.CompatibilityRevision);
        return failures==0 ? 0 : 1;
    }
'@

foreach ($name in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$name.dll")
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$code = if ($BeforeR28B) {
    $env:GIT_NO_LAZY_FETCH='1'
    $env:GIT_ALLOW_PROTOCOL='none'
    $lines = git --no-optional-locks -c core.fsmonitor=false -c core.hooksPath=NUL -C $root show '169d3f88486ceba3cd55c489b0b9ea13083e6bf9:src/EtgMultiplayerGoop.cs'
    if ($LASTEXITCODE) { throw 'Missing R28B baseline 169d3f88' }
    $lines -join [Environment]::NewLine
} else {
    $units += $byLeaf.get_Item('EtgMultiplayerGoopReplayTimingRules.cs')
    & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source $src -Domain Goop
}
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code,$options)
foreach ($err in $tree.GetDiagnostics()) { if ($err.Severity -eq 'Error') { throw "$err" } }
$plugin = $tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
$selected = [Collections.Generic.List[string]]::new()
$fields = [Collections.Generic.List[object]]::new()
$found = @{}
foreach ($node in $plugin.Members) {
    if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { $fields.Add($node) }
    elseif ($node.Identifier.ValueText -cin $members) {
        $found[$node.Identifier.ValueText]=$true
        $selected.Add($node.ToString())
    }
}
if (!$BeforeR28B) {
    $goopCausality = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText($byLeaf.get_Item('EtgMultiplayerGoopCausality.cs')),$options).GetRoot()
    if ($goopCausality.ContainsDiagnostics) { throw 'Invalid C# 5 GoopCausality fixture input' }
    foreach ($name in $members | Where-Object { $_ -and !$found[$_] } | Select-Object -Unique) {
        $nodes = @($goopCausality.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' } |
            ForEach-Object Members | Where-Object { $_.Identifier.ValueText -ceq $name })
        if ($nodes.Count) {
            $found[$name] = $true
            foreach ($node in $nodes) { $selected.Add($node.ToString()) }
        }
    }
}
foreach ($name in $members) { if ($name -and !$found[$name]) { throw "Missing product member: $name" } }
if (!$BeforeR28B) {
    # Keep the historical control untouched. The current force-clear uses the real causality owner.
    $selected.Add((Get-GoopCausalityProjection $src))
    $fixture = $fixture.Replace('readonly List<int> goopCellCreations = new List<int>();','').
        Replace('ulong goopApplyingOpId;','').Replace('bool goopApplyingCreation, goopApplyingFriendly;', 'bool goopApplyingFriendly;').
        Replace('|| goopApplyingOpId==0', '|| Causality.OpId==0').
        Replace('    Dictionary<IntVector2,DeadlyDeadlyGoopManager.GoopPositionData> GoopNativeCells(', '    static Dictionary<IntVector2,DeadlyDeadlyGoopManager.GoopPositionData> GoopNativeCells(')
    # Translate only test-side observations. The pinned control keeps its own fields.
    $fixture = $fixture.Replace('.goopDefinitionResendPending','.Capture.DefinitionResendPending').
        Replace('.goopInvalidDrops','.Capture.InvalidDrops').Replace('.goopLiveDebtPending','.Capture.LiveDebtPending').
        Replace('.goopSnapshotRequired','.Capture.SnapshotRequired').Replace('.goopUnresolvedDropped','.Repair.Dropped')
    foreach ($node in Get-H2GoopUnitMembers $byLeaf GoopState) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { $fields.Add($node) }
        elseif ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) { $selected.Add($node.ToString()) }
    }
    foreach ($part in 'GoopBaselineRequestCore','RepairSignatureCore') {
        foreach ($member in Get-H2GoopUnitMembers $byLeaf $part) { $selected.Add($member.ToString()) }
    }
    foreach ($node in Get-H2GoopUnitMembers $byLeaf GoopFriendly) {
        if ($node.Identifier.ValueText -ceq 'FriendlyGoopReplayGuardCore' -or
            $node.Declaration.Variables.Identifier.ValueText -ccontains 'friendlyGoopReplayGuard') { $selected.Add($node.ToString()) }
    }
    # The shared historical extractor defaults to nested types; only the capture
    # core has since left the plugin. Keep the same member-selection traversal.
    $legacyGoopUnits = ${function:Get-H2GoopUnitMembers}
    function Get-H2GoopUnitMembers($Index, [string]$Unit, [switch]$NamespaceTypes) {
        & $legacyGoopUnits $Index $Unit -NamespaceTypes:($NamespaceTypes -or $Unit -ceq 'GoopCaptureReplayCore')
    }
    # Follow the used production methods into the owning flow and its actual value port.
    function Project-GoopFlow($flowUnit,$flowName,$portUnit,$portName) {
        $flow = @(Get-H2GoopUnitMembers $byLeaf $flowUnit -NamespaceTypes | Where-Object Identifier -ne $null |
            Where-Object { $_.Identifier.ValueText -ceq $flowName })
        $portTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText($byLeaf.get_Item("EtgMultiplayer$portUnit.cs")),$options).GetRoot()
        $port = @($portTree.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' } |
            ForEach-Object Members | Where-Object { $_.Identifier.ValueText -ceq $portName })
        if ($flow.Count -ne 1 -or $port.Count -ne 1) { throw "Missing exact $flowName / $portName owner" }
        $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($hit in [regex]::Matches(($selected -join ' '),"\b$flowName\.(\w+)")) { $null=$names.Add($hit.Groups[1].Value) }
        $chosen = [Collections.Generic.HashSet[int]]::new()
        do {
            $count = $chosen.Count
            foreach ($node in $flow[0].Members) {
                if ($node.Identifier.ValueText -and $names.Contains($node.Identifier.ValueText) -and $chosen.Add($node.SpanStart)) {
                    foreach ($token in $node.DescendantTokens()) { $null=$names.Add($token.ValueText) }
                }
            }
        } while ($chosen.Count -gt $count)
        if (!$chosen.Count) { throw "No used production methods in $flowName" }
        $body = ($flow[0].Members | Where-Object { $chosen.Contains($_.SpanStart) }) -join [Environment]::NewLine
        $portUses = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($hit in [regex]::Matches($body,'\b(?:Port|port)\.(\w+)')) { $null=$portUses.Add($hit.Groups[1].Value) }
        $p = $port[0].Members | Where-Object {
            $id = $_.Identifier.ValueText
            ($id -and ($id -ceq $portName -or $portUses.Contains($id))) -or
                ($_.Declaration -and (
                    ($_.Declaration.Type.ToString() -ceq 'EtgMultiplayerPlugin' -and $_.Modifiers.Text -ccontains 'readonly') -or
                    @($_.Declaration.Variables | Where-Object { $portUses.Contains($_.Identifier.ValueText) }).Count))
        }
        $adapter = ($p -join [Environment]::NewLine).Replace('EtgMultiplayerGoopState','EtgMultiplayerPlugin')
        $body = $body.Replace('EtgMultiplayerGoopState','EtgMultiplayerPlugin').Replace('Port port',"$portName port").Replace('Port.',"$portName.")
        $selected.Add("private struct $portName { $adapter }")
        $selected.Add("private static class $flowName { $body }")
    }
    Project-GoopFlow GoopRecovery GoopRecoveryFlow GoopReplayApply GoopRecoveryPort
    Project-GoopFlow GoopLiveJournal GoopLiveJournalPolicy GoopCausality GoopLiveJournalPort
    foreach ($piece in Get-H2GoopCores $byLeaf ($fixture + ($selected -join [Environment]::NewLine))) { $selected.Add($piece) }
    $fixture = $fixture.Replace('const int MaxPeers = 3, GoopBaselinePhaseIdle = 0, GoopBaselinePhaseInstalling = 3, GoopBaselinePhaseCommitting = 4;',
        'const int MaxPeers = 3; const byte GoopBaselinePhaseIdle = 0, GoopBaselinePhaseInstalling = 3, GoopBaselinePhaseCommitting = 4;').
        Replace('int GoopTransferFloor = 1, sessionEpoch = 1, myFloor = 1, clientGoopBaselinePhase, manualPeer;',
        'int GoopTransferFloor = 1, myFloor = 1, manualPeer; uint sessionEpoch = 1; byte clientGoopBaselinePhase;')
    $selected.Add('private EtgMultiplayerPlugin goopState { get { return this; } }')
}
$refs = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($token in [regex]::Matches(($fixture + ($selected -join ' ')),'\b[A-Za-z_]\w*\b')) { [void]$refs.Add($token.Value) }
[void]$refs.Add('GoopHostRequestSlots')
if (!$BeforeR28B) { [void]$refs.Remove('goopState') }
foreach ($field in $fields) {
    foreach ($name in $field.Declaration.Variables.Identifier.ValueText) {
        if ($refs.Contains($name)) { $selected.Add(($field.ToString() -creplace '^internal ', 'private ')); break }
    }
}
$harness = $fixture + [Environment]::NewLine + ($selected -join [Environment]::NewLine) + ' } }'
Invoke-H2Fixture R28B $harness $units
if ($BeforeR28B) { return }

# A compile error also exits 1. Only the historical fixture's stdout can prove
# that Main completed and actually observed both replay failures.
$start = [Diagnostics.ProcessStartInfo]::new((Join-Path $PSHOME 'pwsh.exe'))
$start.UseShellExecute = $false
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
foreach ($arg in '-NoProfile','-NonInteractive','-File',$PSCommandPath,'-BeforeR28B') { $start.ArgumentList.Add($arg) }
$child = [Diagnostics.Process]::Start($start)
try {
    $out = $child.StandardOutput.ReadToEndAsync()
    $err = $child.StandardError.ReadToEnd()
    $child.WaitForExit()
    $status = $child.ExitCode
    $lines = $out.GetAwaiter().GetResult() -split '\r?\n'
} finally { $child.Dispose() }
$summary = @($lines -cmatch '^R28B checks=[1-9]\d* failures=[1-9]\d* warm=8192 allocatedBytes=\d+ wire=255 compat=411 nativeUnityExecution=false network=false$')
if ($status -ne 1 -or $summary.Count -ne 1 -or $lines -ccontains 'FAIL protocol' -or
    $lines -cnotcontains 'FAIL wrong floor polluted work' -or $lines -cnotcontains 'FAIL active replay consumed lower cut') {
    $lines
    throw "Unexpected 169d3f88 control exit=$status or missing behavioral evidence. $err"
}
"EXPECTED 169d3f88 exit=$status $($summary[0])"
'EXPECTED replay failures: wrong floor polluted work; active replay consumed lower cut'
