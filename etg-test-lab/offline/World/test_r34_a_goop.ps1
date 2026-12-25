#requires -Version 7.0
param([switch]$Before)
# Offline: compile the actual methods + GoopWire and BaselineTransferTracker.
# No game binaries, Harmony, transport or disk-backed game state.
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

function Resolve-EtgmGitSrc([string]$Root, [string]$Revision, [string]$FileName) {
    $hits = @(git --no-pager --no-optional-locks --no-lazy-fetch -c core.quotePath=false -C $Root ls-tree -r --name-only --end-of-options $Revision -- src |
        Where-Object { [IO.Path]::GetFileName($_) -ceq $FileName })
    if ($LASTEXITCODE -or $hits.Count -ne 1) { throw "Expected one $FileName under src at $Revision, found $($hits.Count)" }
    "${Revision}:$($hits[0])"
}

. (Join-Path $PSScriptRoot 'test_v8_r4_goop_baseline_request.ps1')
# This historical fixture uses the same transitive selectors, but capture is now a namespace-level owner.
$originalGoopUnitMembers = (Get-Command Get-H2GoopUnitMembers -CommandType Function).ScriptBlock
function Get-H2GoopUnitMembers($Index, [string]$Unit, [switch]$NamespaceTypes) {
    & $originalGoopUnitMembers $Index $Unit -NamespaceTypes:($NamespaceTypes -or $Unit -ceq 'GoopCaptureReplayCore')
}
$byLeaf = Get-H2UnitIndex (Join-Path $PSScriptRoot '../../../src')
$root = (Join-Path $PSScriptRoot '../../..')
function Plain($path) {
    for ($p = [IO.Path]::GetFullPath($path); $p; $p = [IO.Path]::GetDirectoryName($p)) {
        if ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse: $p" }
    }
}
Plain $PSCommandPath
function Span($text, $start, $end) {
    $i = $text.IndexOf($start, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $start" }
    $j = $text.IndexOf($end, $i+$start.Length, [StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $end" }
    $text.Substring($i,$j-$i)
}
function Fixture($name) {
    $p=Join-Path $PSScriptRoot $name
    Plain $p
    [IO.File]::ReadAllText($p)
}
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Unit($name) {
    $relative="EtgMultiplayer$name.cs"
    $p=Resolve-EtgmSrc $root $relative
    Plain $p
    if ($Before -and $name -like 'Goop*') {
        $env:GIT_NO_LAZY_FETCH='1'
        $lines = git --no-optional-locks -c core.fsmonitor=false -c core.hooksPath=NUL -C $root show (Resolve-EtgmGitSrc $root 'HEAD' $relative)
        if ($LASTEXITCODE) {throw "git show: $relative"}
        $src=$lines -join [Environment]::NewLine
    } elseif ($name -eq 'Goop') { $src = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain Goop }
    else { $src=[IO.File]::ReadAllText($p) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($src,$opt)
    foreach ($e in $tree.GetDiagnostics()) {if ($e.Severity -eq 'Error') {throw "$name syntax: $e"}}
    $tree.GetRoot().Members[0].Members
}
$wire=Resolve-EtgmSrc $root 'EtgMultiplayerGoopWire.cs'
Plain $wire
$wanted=@'
GoopOp GoopTickClock goopHostTick GoopHostRequestWork GoopLiveCoverage GoopAppend
HandleGoopRequest NoteGoopHostRequest ConsumeGoopHostRequest ClearGoopHostRequestSlots
EnqueueGoopLogLine StartGoopReplayJob BuildGoopReplayDatagrams FinishGoopReplayJob
GoopResendJobSlotOwned ClearGoopResendJobs TickGoopResend BuildGoopOps RemainingTicks
PrepareGoopLiveBatch GoopLiveBudget IsGoopIgniteKind GoopCut MinGoopUnresolved
MarkGoopOpApplied NoteGoopUnresolved RequestGoopReplay RequestGoopBaseline GoopRepairSettled
PublishGoopBaselineCut PendingGoopOp SanitizeGoopFadePeriod IsFiniteGoopCell
GoopChargeRepair GoopChargeRepairFor QueueGoopChargeRepair NoteGoopChargeTransfer
GoopTransferFloor BaselineStreamPeer CanOpenBaselineTransfers BaselineTransfers OpenBaselineTransfers
GoopBaselineCutSelect StartGoopCutJob ClearGoopBaselineSender QueueGoopProactiveCutOffer
RememberSentBaselineAggregate PruneSentBaselineAggregates ReleaseSentBaselineAggregate HandleGoopBaselineApplied
TickGoopPostBurstConvergence SetFriendlyGoopCell TrackFriendlyGoopCellRemove
GoopCutSample GoopAgeCountdown GoopBaselineClaimDeadline GoopBaselineElapsed GoopDecodeCountdown
GoopBaselineChunk GoopWireCellToNative GoopDefinitionByIndexForClaim GoopManagerForClaim
GoopNativeCell GoopNativeLightCell GoopNativeLightToWire QuantizeSeconds GoopNativeCells
GoopNativeCellState GoopNativeCellExists GoopNativeRestoreBatch GoopNativeChunkKey GoopNativeWrite
GoopNativeRemoveCell GoopNativeCollectCells MarkGoopCellDirty
GoopInstallQueued EnqueueGoopInstall CompactGoopInstallQueue DropSupersededGoopInstall
GoopBaselineResetCommit GoopBaselineReleaseClaim GoopBaselineBeginCommit GoopBaselineCommitStep
GoopBaselineCompleteCommit GoopBaselineManifestSweepStep GoopBaselineManifestSweepNextManager
GoopBaselineDrainStep GoopBaselineSweepStep GoopBaselineSweepComplete GoopBaselineCoverStep
GoopBaselineReportStep GoopBaselineBudgetMath GoopBaselineInstallation ResetGoopBaselineInstallLedger
MarkGoopBaselineVerified AbandonGoopBaselineAssembly
'@ -split '\s+'
$parts = @('Goop','GoopBaseline','GoopNativeAdapter','GoopFriendly')
if (!$Before) { $parts += 'GoopCausality' }
$nodes=foreach($part in $parts) {
    foreach ($type in (Unit $part)) { if ($type.Identifier.ValueText -ceq 'EtgMultiplayerPlugin') { $type.Members } }
}
$members=foreach($n in $nodes) {
    $id=$n.Identifier.ValueText
    if ($id -cin $wanted -or $id -cmatch '^(Start|Build|Finish)GoopSettle(Job|Datagrams)$') {$n.ToString()}
    if ($id -ceq 'GoopTransformTiming') {
        'struct GoopTransformTiming {'
        ($n.Members | Where-Object { $_.Identifier.ValueText -ceq 'Burn' }).ToString()
        '}'
    }
}
if (!$Before) {
    $state = @(Get-V8GoopMembers $byLeaf State)
    $nodes += $state
    $members = @($members -creplace '\bgoopState\.','')
    $members += @($state | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] } | ForEach-Object { $_.ToString() })
    $members += @(Get-V8GoopMembers $byLeaf BaselineRequestCore | ForEach-Object { $_.ToString() })
}
# Select only the real flow and value-port members reached by this fixture.
function Project-WorldGoopFlow($flowUnit,$flowName,$portUnit,$portName,$uses) {
    $flow = @(Unit $flowUnit | Where-Object { $_.Identifier.ValueText -ceq $flowName })
    $port = @(Unit $portUnit | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' } |
        ForEach-Object Members | Where-Object { $_.Identifier.ValueText -ceq $portName })
    if ($flow.Count -ne 1 -or $port.Count -ne 1) { throw "Missing exact $flowName / $portName owner" }
    $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($hit in [regex]::Matches(($uses -join ' '),"\b$flowName\.(\w+)")) { $null=$names.Add($hit.Groups[1].Value) }
    $used = [Collections.Generic.HashSet[int]]::new()
    do {
        $before = $used.Count
        foreach ($node in $flow[0].Members) {
            if ($node.Identifier.ValueText -and $names.Contains($node.Identifier.ValueText) -and $used.Add($node.SpanStart)) {
                foreach ($token in $node.DescendantTokens()) { $null=$names.Add($token.ValueText) }
            }
        }
    } while ($used.Count -gt $before)
    if (!$used.Count) { throw "No projected production members of $flowName" }
    $body = ($flow[0].Members | Where-Object { $used.Contains($_.SpanStart) }) -join [Environment]::NewLine
    $portUse = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($hit in [regex]::Matches($body,'\b(?:Port|port)\.(\w+)')) { $null=$portUse.Add($hit.Groups[1].Value) }
    $portBody = @($port[0].Members | Where-Object {
        ($_.Identifier.ValueText -and ($_.Identifier.ValueText -ceq $portName -or $portUse.Contains($_.Identifier.ValueText))) -or
            ($_.Declaration -and (
                ($_.Declaration.Type.ToString() -ceq 'EtgMultiplayerPlugin' -and $_.Modifiers.Text -ccontains 'readonly') -or
                @($_.Declaration.Variables | Where-Object { $portUse.Contains($_.Identifier.ValueText) }).Count))
    }) -join [Environment]::NewLine
    $portBody = $portBody.Replace('EtgMultiplayerGoopState','EtgMultiplayerPlugin').Replace('UnityEngine.','')
    $body = $body.Replace('EtgMultiplayerGoopState','EtgMultiplayerPlugin').Replace('Port port',"$portName port").Replace('Port.',"$portName.")
    "private struct $portName { $portBody }"
    "private static class $flowName { $body }"
}
if (!$Before) {
    $members += @(Project-WorldGoopFlow GoopRecovery GoopRecoveryFlow GoopReplayApply GoopRecoveryPort $members)
    $members += @(Project-WorldGoopFlow GoopLiveJournal GoopLiveJournalPolicy GoopCausality GoopLiveJournalPort $members)
    $members += 'private EtgMultiplayerPlugin goopState { get { return this; } }'
}
$ids=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($tok in [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseTokens(($members -join [Environment]::NewLine))) {
    $null=$ids.Add($tok.ValueText)
}
foreach($id in 'GoopJournalCapacity','GoopHostRequestSlots','GoopCellComparer','GoopLiveLimit','GoopBaselineSentHistory') {
    $null=$ids.Add($id)
}
$fields=foreach($n in $nodes) {
    if ($n -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {continue}
    foreach ($v in $n.Declaration.Variables) {
        if ($v.Identifier.ValueText -cnotin 'goopState','goopFloodPool' -and $ids.Contains($v.Identifier.ValueText)) {
            $n.ToString() -creplace '^internal ', 'private '
            break
        }
    }
}
# Reuse only the C# type stubs and the R32C freeze cases; never execute either script.
$old=Fixture 'test_r29_a_goopnativeadapter.ps1'
$r32=Fixture 'test_r32_c_goopbaseline.ps1'
$code=@(
@'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
static class WireProtocol {
'@
    $protocol=Unit Protocol | Where-Object { $_.Identifier.ValueText -ceq 'WireProtocol' }
    foreach($f in $protocol.Members) {
        if ($f.Declaration.Variables.Identifier.ValueText -cin 'Revision','CompatibilityRevision','DatagramBudget','EnvelopeSize') {$f.ToString()}
    }
    '}'
    (Unit BaselineTransfer | Where-Object { $_.Identifier.ValueText -ceq 'BaselineTransferTracker' }).ToString()
    Span $old 'static class Time {' '    public void RemoveGoopedPosition('
@'
    public bool rejectAdd, rejectRemove, throwAfterAdd;
    public int removals;
    GoopPositionData spare;
    public void RemoveGoopedPosition(IntVector2 p) {
        if (rejectRemove) return;
        spare=m_goopedCells[p];
        m_goopedCells.Remove(p); allGoopPositionMap.Remove(p); removals++;
    }
    // Model native 1954-66: a stale permanent or newer owner vetoes the add.
    // Recycle the stub data so that native allocation is outside the measurement.
    public void AddGoopedPosition(IntVector2 p,float radius,bool quiet,int cause,int frame) {
        if (rejectAdd && p.x==0) {refused++;return;}
        if (m_goopedCells.ContainsKey(p)) return;
        DeadlyDeadlyGoopManager old;
        if(allGoopPositionMap.TryGetValue(p,out old)) {
            var prior=old.m_goopedCells[p];
            if(prior.eternal || prior.frameGooped>(frame<0?Time.frameCount:frame)){refused++;return;}
            old.RemoveGoopedPosition(p);
        }
        var data=spare ?? new GoopPositionData(); spare=null;
        m_goopedCells.Add(p,data); allGoopPositionMap.Add(p,this);
        if(throwAfterAdd) throw new InvalidOperationException("after native allocation");
    }
}
struct PeerHandle : IEquatable<PeerHandle> {
    public int id;
    public bool IsValid {get {return id>0;}}
    public bool Equals(PeerHandle h){return id==h.id;}
    public override int GetHashCode(){return id;}
}
class FrameWorkGovernor {
    public const int WorkStreamPeers=5,MaxBulkTransferBytes=4194304,BulkWindowBytes=4194304,WorkClassBaseline=1;
    public int BulkPendingBytes;
    public bool paused;
    public bool PeerPendingPaused(int slot){return paused;}
    public bool TryNotePeerPendingBytes(int slot,int bytes,double now){return true;}
    public bool TryBeginBulkTransfer(int bytes){BulkPendingBytes+=bytes;return true;}
    public void EndBulkTransfer(int bytes){BulkPendingBytes-=bytes;}
    public void ReleasePeerPendingBytes(int slot,int bytes){}
    public void ClearStreamWaiting(int cls,int slot){}
}
class EtgMultiplayerPlugin {
'@
    $fields
    $members
) -join [Environment]::NewLine
$scenario=@(
    Span $r32 '    const int Iterations=8192;' '    static void Blast('
@'
    const byte ProtocolRevision=WireProtocol.Revision;
    const int MaxPeers=3,WorldEnvelopeSize=WireProtocol.EnvelopeSize;
    const uint Hash=90123;
    internal class Peer {
        public PeerHandle handle;
        public Guid incarnationId=Guid.NewGuid();
        public int assignedSlot;
        public ulong goopBandFirst;
        public float goopFreshBaselineAt;
    }
    readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    readonly FrameWorkGovernor workGovernor=new FrameWorkGovernor();
    readonly Dictionary<IntVector2,int> goopCellCreations=new Dictionary<IntVector2,int>();
    Dictionary<IntVector2,int> Causality { get { return goopCellCreations; } } // One clear-only stand-in for the current and pinned layouts.
    struct GoopTransformWrite {public struct Owners {}}
    struct Flood {public int active;}
    Flood goopFloodPool;
    bool hosting,sessionStarted=true,verboseLogs;
    bool IsClient {get{return !hosting;}}
    int myFloor=1,hostFloorCounter=1,broadcasts,cuts;
    uint sessionEpoch=1;
    PeerHandle manualPeer;
    byte[] sent,refusal;
    static int checks,failures;
    static readonly IntVector2 X=new IntVector2(0,0),Y=new IntVector2(1,0);
    static void Check(bool ok,string name) {
        checks++;
        if (!ok) {failures++;if(failures<=12) Console.WriteLine("FAIL "+name);}
    }
    void LogBoth(string s){}
    void NoteGoopCutManagerMutation(DeadlyDeadlyGoopManager m){throw new NotSupportedException();}
    void ResetGoopFloods(){}
    void ClearGoopChunkInboundQueue(){}
    void GoopBaselineLogInstallSamples(){}
    void SendWorldPacket(byte[] p, PeerHandle target){sent=p;}
    enum SendResult {Sent,BufferConsumed,WouldBlock}
    SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle target){sent=packet;return SendResult.Sent;}
    void BroadcastWorldPacket(byte[] p){sent=p;broadcasts++;}
    void QueueOrSendGoopBaselineRefusal(uint id,ushort floor,uint hash){
        refusal=GoopWire.BuildBaselineRefused(id,floor,hash,ProtocolRevision);
    }
    void EnsurePeerHasGoopDefinitionsBeforeBaseline(Peer peer){}
    bool PeerSendable(PeerHandle h){return h.IsValid;}
    GoopDefinition GoopDefinitionByIndex(ushort index){return goopDefinitions[index];}
    ulong GoopDefinitionTableFingerprint(){return 123UL;}
    void BeginGoopCutStaging(){cuts++;}
    void AbandonGoopBaselineCut(string reason){goopCutStage=GoopCutStageIdle;}
    Peer FindPeerBySlot(int slot){
        foreach(var p in peers.Values)if(p.assignedSlot==slot)return p;
        return null;
    }
    Peer Connect(int slot){
        var peer=new Peer{assignedSlot=slot,handle=new PeerHandle{id=slot}};
        peers[peer.handle]=peer;
        return peer;
    }
    void Journal(int n){
        hosting=true;
        for(int i=0;i<n;i++) {
            var op=new GoopOp{opId=nextGoopOpId++,op=GoopWire.OpCircle,bx=1f,
                sourceCauseId=GoopWire.EncodeSourceCause(GoopWire.SourceCauseNone),lifespanSeconds=float.MaxValue};
            GoopAppend(this,null,op);
        }
        foreach(var op in goopBatch)op.Release(goopFreeCells);
        goopBatch.Clear();
    }
    static byte[] Ask(uint cut,byte flags=GoopWire.RequestWantReplay,ushort floor=1){
        return GoopWire.BuildRequest(floor,cut,flags,ProtocolRevision);
    }
    void Open(Peer peer,uint id,ulong cut,bool finish){
        var list=new List<byte[]>{GoopWire.BuildBaselineBegin(id,0,1,123UL,2,ProtocolRevision,cut)};
        RememberSentBaselineAggregate(id,Hash);
        Check(OpenBaselineTransfers(peer,id,1,list)==1,"transfer opens");
        if(finish)baselineTransfers.NoteAccepted(peer.assignedSlot,10);
    }
    void Ack(Peer peer,uint id,uint hash=Hash,ushort floor=1){
        HandleGoopBaselineApplied(GoopWire.BuildBaselineApplied(id,floor,2,hash,ProtocolRevision),peer.handle);
    }
    const int FirstPrune = 768 + 64 + 1;
    static void Gap(){
        var burst=new EtgMultiplayerPlugin();var requester=burst.Connect(1);
        Time.unscaledTime=8;
        burst.Journal(FirstPrune);burst.HandleGoopRequest(Ask(64),requester);
        Check(!burst.GoopBaselineCutSelect() && burst.goopHostRequests[1].hasBaseline,"burst discarded request");
        Time.unscaledTime=8.375f;
        Check(!burst.GoopBaselineCutSelect() && burst.cuts==0,"burst deadline early");
        Time.unscaledTime=8.5f;
        Check(burst.GoopBaselineCutSelect() && burst.goopCutRequesterPeer==requester && burst.cuts==1,"scaled pause starved cut");
        var h=new EtgMultiplayerPlugin();var p=h.Connect(1);var q=h.Connect(2);
        h.Journal(FirstPrune-1);
        Check(h.goopJournal.Count==832 && h.goopJournal[0].opId==1,"retain through 832");
        h.Journal(1);
        var c=new EtgMultiplayerPlugin();
        for(ulong i=1;i<=FirstPrune;i++)if(i!=65)c.MarkGoopOpApplied(i);else c.NoteGoopUnresolved(i,true);
        Check(h.goopJournal.Count==768 && h.goopJournal[0].opId==66 && c.GoopCut()==64 && c.goopCutApplied==FirstPrune,"real prune 65/833");
        Time.unscaledTime=10;h.goopBaselineServedAt=9.5f;
        h.HandleGoopRequest(Ask(c.GoopCut()),p);
        Check(!h.GoopBaselineCutSelect() && !h.goopHostRequests[1].hasBaseline,"2s throttle");
        h.TickGoopResend();h.TickGoopPostBurstConvergence();h.PrepareGoopLiveBatch();
        Check(h.broadcasts==0 && !h.goopProactiveCutPending && h.goopLiveCoverage[1].debtThrough==65
            && h.goopLiveCoverage[2].debtThrough==0 && h.goopLiveDebtPending && c.GoopCut()==64,"eviction is not expiry");
        BraveTime.ScaledTimeSinceStartup+=1.5f;
        Time.unscaledTime=11.5f;h.PrepareGoopLiveBatch();
        Check(h.GoopBaselineCutSelect() && h.goopCutRequesterPeer==p && h.goopCutFresh && h.cuts==1,"quiet retry");
        h.ClearGoopHostRequestSlots();h.goopCutStage=GoopCutStageIdle;
        h.Open(p,10,64,true); h.Ack(p,10);
        Check(h.goopLiveCoverage[1].debtThrough==65,"old cut cannot pay debt");
        h.Open(p,11,FirstPrune,false);
        h.Ack(p,11);
        h.baselineTransfers.NoteAccepted(1,10);
        h.Ack(q,11);h.Ack(p,11,Hash+1);h.Ack(p,11,Hash,2);h.Ack(p,10);
        Check(h.goopLiveCoverage[1].debtThrough==65 && h.baselineTransfers.IsUnconfirmed(1),"only matched finished transfer");
        h.HandleGoopBaselineApplied(GoopWire.BuildBaselineRefused(11,1,Hash,ProtocolRevision),p.handle);
        Check(h.CanOpenBaselineTransfers(p) && h.goopLiveCoverage[1].debtThrough==65,"refusal retries");
        h.Open(p,12,FirstPrune,true);h.baselineTransfers.Expire(41);
        Time.unscaledTime=14;h.PrepareGoopLiveBatch();
        Check(h.goopHostRequests[1].freshCut && h.goopLiveCoverage[1].debtThrough==65,"lost Applied retries");
        h.ClearGoopHostRequestSlots();h.Open(p,13,FirstPrune,true);h.Ack(p,13);h.PrepareGoopLiveBatch();
        Check(!h.goopLiveDebtPending && h.goopLiveCoverage[1].debtThrough==0
            && h.goopLiveCoverage[1].confirmed==FirstPrune && h.goopLiveCoverage[2].confirmed==0,"matching Applied");
        c.clientGoopBaselineId=13;c.PublishGoopBaselineCut(FirstPrune);
        Check(c.GoopCut()==FirstPrune && c.goopUnresolvedOpIds.Count==0 && c.goopBaselineTailPending,"publish only at real cut");
        h.HandleGoopRequest(Ask(64),p);
        Check(!h.goopLiveDebtPending && !h.goopHostRequests[1].hasBaseline,"delayed duplicate request");
    }
    static void Roll(){
        var h=new EtgMultiplayerPlugin();var p=h.Connect(1);var q=h.Connect(2);
        h.Journal(FirstPrune-1);h.HandleGoopRequest(Ask(64),p);h.Journal(1);
        h.TickGoopResend();
        Check(h.goopUncoverableReroutes==1 && h.broadcasts==0 && h.goopLiveCoverage[1].debtThrough==65,"prune before replay job");
        h.ClearGoopHostRequestSlots();
        h.Open(q,20,64,true);
        h.HandleGoopRequest(Ask(64,GoopWire.RequestWantBaseline),q);
        Check(h.goopLiveCoverage[2].debtThrough==65 && !h.goopHostRequests[2].hasBaseline,"in-flight baseline-only");
        h.Ack(q,20);
        h.Open(p,21,65,true);
        h.Journal(65);h.HandleGoopRequest(Ask(64),p);h.Ack(p,21);
        Check(h.goopLiveCoverage[1].debtThrough==130 && h.goopLiveCoverage[2].debtThrough==65,"extended debt survives earlier receipt");
        h.workGovernor.paused=true;
        var list=new List<byte[]>{GoopWire.BuildBaselineBegin(22,0,1,123UL,2,ProtocolRevision,FirstPrune+65)};
        Check(h.OpenBaselineTransfers(p,22,1,list)==0 && h.goopLiveCoverage[1].debtThrough==130,"backpressure");
        h.workGovernor.paused=false;
        var replacement=h.Connect(1);h.PrepareGoopLiveBatch();
        Check(h.goopLiveCoverage[1].peer==replacement && h.goopLiveCoverage[1].debtThrough==0
            && h.goopHostRequests[2].freshCut,"slot rebound, independent peer still retries");
        h.HandleGoopRequest(Ask(0),p);h.HandleGoopRequest(Ask(0,GoopWire.RequestWantReplay,2),replacement);
        Check(h.goopLiveCoverage[1].debtThrough==0,"old peer and wrong floor");
        h.ClearGoopBaselineSender();
        Check(!h.goopLiveDebtPending && h.goopLiveCoverage[2].peer==null,"teardown");
        var r=new EtgMultiplayerPlugin();p=r.Connect(1);r.Journal(2);r.goopJournal[1].lifespanSeconds=.2f;
        BraveTime.ScaledTimeSinceStartup=1;
        r.HandleGoopRequest(Ask(0),p);r.TickGoopResend();
        var ops=new List<GoopOpWire>();uint seq;GoopWireError err;
        Check(r.broadcasts==1 && GoopWire.TryReadOpsInto(r.sent,ProtocolRevision,null,ops,out seq,out err)
            && ops.Count==2 && ops[0].Eternal && ops[1].remainingTicks==GoopWire.MissingRemainingTicks
            && !r.goopLiveDebtPending,"actual journal expiry remains replayable");
        BraveTime.ScaledTimeSinceStartup=0;
    }

    static void Add(DeadlyDeadlyGoopManager m,IntVector2 pos){
        m.AddGoopedPosition(pos,1,true,0,-1);
    }
    readonly DeadlyDeadlyGoopManager a=new DeadlyDeadlyGoopManager(),b=new DeadlyDeadlyGoopManager();
    void PrepareInstall(int mode,int slots,ushort life=50,ushort charge=100,ushort freeze=0,bool active=true){
        DeadlyDeadlyGoopManager.allGoopPositionMap.Clear();
        Time.frameCount=15;Time.realtimeSinceStartup=80;
        BraveTime.ScaledTimeSinceStartup=clientGoopBaselineSampleAt=10;
        goopDefinitions.Add(a.goopDefinition);goopDefinitions.Add(b.goopDefinition);
        Add(a,X);Add(a,Y);
        a.m_goopedCells[X].eternal=mode!=6;a.m_goopedCells[X].frameGooped=990;
        SetFriendlyGoopCell(a,X,true);
        b.rejectAdd=mode==1;a.rejectRemove=mode==2;b.throwAfterAdd=mode==3;
        clientGoopBaselineId=23;clientGoopBaselineOpCut=FirstPrune;
        clientGoopBaselineSnapshotTick=100;clientGoopBaselineBeginTick=125;
        var part=new List<GoopCellRecord>();
        byte flags=(byte)((active?GoopCellFlags.Electrified:0)|(freeze>0?GoopCellFlags.Frozen:0));
        part.Add(new GoopCellRecord {definitionIndex=1,stateFlags=flags,freezeTimer=freeze,
            remainingLife=life,electrifiedTime=charge,sourceId=41,friendlySource=true});
        for(int i=1;i<slots;i++)part.Add(new GoopCellRecord {definitionIndex=(byte)(mode==1 && i==2?1:0),
            remainingLife=65535,stateFlags=GoopCellFlags.Eternal});
        var chunk=new GoopBaselineChunk {partCount=1,partCells=new[]{part}};
        GoopBaselineBeginCommit(Hash,new List<GoopBaselineChunk>{chunk},slots);
        goopBaselineInstallTickStarted=Time.realtimeSinceStartup;
        Check(GoopBaselineCommitStep(),"commit");GoopBaselineCompleteCommit();
        for(int i=0;i<8 && goopBaselineInstallStage==GoopBaselineStageManifestSweep;i++)GoopBaselineManifestSweepStep();
        Check(goopBaselineInstallStage==GoopBaselineStageDrain,"manifest");
    }
    void Install(int mode){
        int count=mode==6?33:mode==1?3:2;
        PrepareInstall(mode,count);
        for(int i=0;i<8 && goopBaselineInstallStage==GoopBaselineStageDrain;i++)GoopBaselineDrainStep();
        bool fail=mode>=1 && mode<=3;
        if(!fail){
            DeadlyDeadlyGoopManager.GoopPositionData d;
            Check(a.m_goopedCells.ContainsKey(Y) && !a.m_goopedCells.ContainsKey(X)
                && b.m_goopedCells.TryGetValue(X,out d) && d.lastSourceID==41 && d.IsElectrified
                && Near(d.remainingLifespan,1) && Near(d.remainingElectrifiedTime,1.5f)
                && DeadlyDeadlyGoopManager.allGoopPositionMap[X]==b && b.refused==0
                && !friendlyGoopCells[a].Contains(X) && friendlyGoopCells[b].Contains(X),"A.Y kept, B.X restored "+mode);
            Check(Near(goopBaselineClaim[b][X],12.5f),"charged coverage deadline");
            if((mode==4 || mode==5) && b.m_goopedCells.ContainsKey(X))b.RemoveGoopedPosition(X);
            if(mode==4)BraveTime.ScaledTimeSinceStartup=11f;
            if(mode==5)BraveTime.ScaledTimeSinceStartup=12.5f;
        }else{
            Check(clientGoopBaselineInstallSeen==count-1 && clientGoopBaselineInstallWritten==count-1
                && clientGoopBaselineInstallDropped==1 && goopBaselineClaim[b][X]<0,"short write ledger "+mode);
            if(mode==1)Check(goopBaselineClaim[b][new IntVector2(2,0)]==float.MaxValue,"same-batch neighbor succeeded");
        }
        for(int i=0;i<8 && goopBaselineInstallStage==GoopBaselineStageSweep;i++)GoopBaselineSweepStep();
        for(int i=0;i<8 && goopBaselineInstallStage==GoopBaselineStageCover;i++)GoopBaselineCoverStep();
        Check(goopBaselineInstallStage==GoopBaselineStageReport
            && goopBaselineClaimUnexplained==(fail?1:0) && goopBaselineClaimAcceptedRemoved==(mode==4?1:0)
            && goopBaselineClaimAcceptedExpired==(mode==5?1:0),"coverage distinguishes post-write loss "+mode);
        GoopBaselineReportStep();
        uint id,hash;ushort floor;int cells;GoopWireError error;
        Check(GoopWire.ValidateBaselineApplied(fail?refusal:sent,ProtocolRevision,out id,out floor,out cells,out hash,out error)
            && hash==Hash && id==23 && cells==(fail?-1:count) && (fail?sent==null:refusal==null)
            && GoopCut()==(fail?0:FirstPrune) && !goopNativeInstalling && !applyingNetworkGoop && goopCellReplayGuard==0,"actual receipt and cut "+mode);
    }
    static void Deadline(ushort life,ushort charge,ushort freeze,bool active,float seconds){
        var c=new EtgMultiplayerPlugin();
        c.PrepareInstall(0,2,life,charge,freeze,active);
        c.GoopBaselineDrainStep();
        Check(Near(c.goopBaselineClaim[c.b][X],10f+seconds),"deadline life/charge/freeze "+life+"/"+charge+"/"+freeze);
    }
    void Charge(){
        Deadline(50,100,75,true,2.5f);Deadline(50,100,150,true,3.5f);
        Deadline(250,100,0,true,4.5f);Deadline(50,100,0,false,.5f);
        Deadline(50,65535,0,true,float.MaxValue);Deadline(65535,100,0,true,float.MaxValue);
        goopDefinitions.Add(manager.goopDefinition);
        sample=new GoopCutSample{sampleTick=uint.MaxValue-40,wire=GoopNativeLightToWire(
            new GoopNativeLightCell{isElectrified=true,remainingLifespan=1,remainingElectrifiedTime=2},0)};
        foreach(int age in new[]{0,1,25,49,50,51,75,99,100,101,129,149,150,151}) {
            for(int pin=0;pin<=age;pin++){
                var w=Restore(pin,age-pin);
                Check(w.remainingLife==Math.Max(0,Math.Min(50,150-pin))
                    && w.electrifiedTime==Math.Max(0,100-pin) && ((w.stateFlags & GoopCellFlags.Electrified)!=0)==(pin<100)
                    && cell.IsElectrified==(age<100) && Near(cell.remainingElectrifiedTime,Math.Max(0,100-age)/50f)
                    && Near(cell.remainingLifespan,Math.Max(0,Math.Min(50,150-age))/50f),"pin/install split "+pin+"/"+age);
            }
        }
        sample.wire.remainingLife=250;
        Restore(30,90);Check(!cell.IsElectrified && Near(cell.remainingLifespan,2.6f),"longer ordinary life");
        sample.wire.remainingLife=50;sample.wire.stateFlags=0;
        Restore(10,15);Check(!cell.IsElectrified && Near(cell.remainingLifespan,.5f),"inactive timer");
        sample.wire.stateFlags=GoopCellFlags.Electrified|GoopCellFlags.Frozen;
        sample.wire.freezeTimer=75;Restore(45,65);
        Check(cell.IsFrozen && !cell.IsElectrified && Near(cell.remainingLifespan,.8f),"charge outlasts freeze");
        sample.wire.freezeTimer=150;Restore(60,115);
        Check(cell.IsFrozen && !cell.IsElectrified && Near(cell.remainingLifespan,.5f),"freeze outlasts charge");
        sample.wire.stateFlags=GoopCellFlags.Electrified;
        sample.wire.electrifiedTime=65535;
        Restore(1000,5);Check(cell.IsElectrified && cell.remainingElectrifiedTime==float.MaxValue && Near(cell.remainingLifespan,1),"infinite charge");
        sample.wire.remainingLife=0;
        Restore(0,1);Check(!cell.IsElectrified && cell.remainingLifespan==0,"no revival");
        sample.wire.remainingLife=50;sample.wire.electrifiedTime=100;
        manager.goopDefinition.fadePeriod=0;
        Restore(25,25);Check(!cell.IsElectrified && cell.remainingLifespan==0,"zero fade");
        manager.goopDefinition.fadePeriod=.333f;
        Restore(44,5);Check(cell.IsElectrified && Near(cell.remainingLifespan,.333f),"fractional floor");
        manager.goopDefinition.fadePeriod=1;
    }
    static void Warm(){
        var h=new EtgMultiplayerPlugin();var p=h.Connect(1);h.Journal(FirstPrune);
        byte[] request=Ask(64);
        h.goopBaselineServedAt=Time.unscaledTime;
        var c=new EtgMultiplayerPlugin();c.PrepareInstall(0,2);
        var timer=new EtgMultiplayerPlugin();
        timer.clientGoopBaselineId=1;
        timer.goopDefinitions.Add(timer.manager.goopDefinition);
        timer.sample=new GoopCutSample{wire=new GoopCellRecord{remainingLife=50,electrifiedTime=100,stateFlags=GoopCellFlags.Electrified}};
        // Preallocated maps, two resident records, no transfer creation, logs or engine allocations.
        for(int pass=0;pass<2;pass++){
            int good=0;
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<Iterations;i++){
                h.HandleGoopRequest(request,p);h.PrepareGoopLiveBatch();h.TickGoopResend();h.GoopBaselineCutSelect();
                if(h.goopLiveCoverage[1].debtThrough==65 && h.broadcasts==0 && !h.goopHostRequests[1].hasBaseline)good++;
            }
            long host=GC.GetAllocatedBytesForCurrentThread()-start;
            start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<Iterations;i++){
                timer.Restore(i%26,25-i%26);
                if(timer.cell.IsElectrified && timer.cell.remainingLifespan==1 && Near(timer.cell.remainingElectrifiedTime,1.5f))good++;
            }
            long timers=GC.GetAllocatedBytesForCurrentThread()-start;
            start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<Iterations;i++){
                c.goopBaselineInstallHead=0;c.goopBaselineClaim[c.b][X]=-1;
                c.GoopBaselineDrainStep();
                if(c.b.m_goopedCells.ContainsKey(X) && c.goopBaselineClaim[c.b][X]==12.5f
                    && !c.a.m_goopedCells.ContainsKey(X) && c.a.m_goopedCells.ContainsKey(Y))good++;
                c.b.RemoveGoopedPosition(X);Add(c.a,X);c.a.m_goopedCells[X].eternal=true;
            }
            long writes=GC.GetAllocatedBytesForCurrentThread()-start;
            Check(good==3*Iterations && c.a.removals==(pass+1)*Iterations
                && c.clientGoopBaselineInstallWritten==2*(pass+1)*Iterations && c.clientGoopBaselineInstallDropped==0,"active warm witnesses");
            if(pass==1) {
                Console.WriteLine("warm={0} gapBytes={1} timerBytes={2} drainBytes={3} allocatedBytes={4}",
                    Iterations,host,timers,writes,host+timers+writes);
                Check(host+timers+writes==0,"warm allocation");
            }
        }
    }
    void LivePressure(){
        for(int index=0;index<200;index++)goopBatch.Add(new GoopOp{tick=1});
        Check(GoopLiveBudget(128)==2,"regular live rate");
        Check(GoopLiveBudget(200)==4,"initial burst stays paced");
        Capture.RecordBatchSent(56);
        Check(GoopLiveBudget(144)==4,"single-tick backlog stays paced");
        goopBatch[120].tick=2;
        Check(GoopLiveBudget(144)==4,"ordinary multi-tick backlog stays paced");
        goopBatch[120].op=GoopWire.OpElectrifyLine;
        Check(GoopLiveBudget(144)==8,"electric live backlog drains");
        Check(GoopLiveBudget(65)==8,"electric live batch avoids a second frame");
        goopReplayJobActive=true;
        Check(GoopLiveBudget(144)==2,"replay takes priority");
        goopReplayJobActive=false;
        goopHostRequests[1].hasReplay=true;
        Check(GoopLiveBudget(144)==2,"queued replay takes priority");
    }
    static int Main(){
        try{
            goopNativeAdapterReady=true;
            Check(ProtocolRevision==255 && WireProtocol.CompatibilityRevision==414,"revision");
            new EtgMultiplayerPlugin().LivePressure();
            Gap();Roll();
            int gap=failures;
            for(int mode=0;mode<=6;mode++)new EtgMultiplayerPlugin().Install(mode);
            int install=failures;
            new EtgMultiplayerPlugin{clientGoopBaselineId=1}.Freeze();
            int freeze=failures;
            new EtgMultiplayerPlugin{clientGoopBaselineId=1}.Charge();
            Console.WriteLine("failures by group: gap={0} install={1} R32freeze={2} charge={3}",
                gap,install-gap,freeze-install,failures-freeze);
            if(failures==0)Warm();
        }catch(Exception ex){failures++;Console.WriteLine(ex);}
        Console.WriteLine("R34A checks={0} failures={1} wire={2} compat={3} nativeUnityExecution=false network=false",
            checks,failures,ProtocolRevision,WireProtocol.CompatibilityRevision);
        return failures==0?0:1;
    }
}
}
'@
) -join [Environment]::NewLine
$units = @($wire,$byLeaf.get_Item('EtgMultiplayerGoopReplayTimingRules.cs'))
if (!$Before) {
    # Only the fixture's journal setup and read-only observations change names.
    $scenario = $scenario.Replace('clientGoopBaselineInstallSeen==count-1 && ','').
        Replace('clientGoopBaselineInstallWritten','installation.Written').Replace('clientGoopBaselineInstallDropped','installation.Dropped').
        Replace('goopBaselineClaimAcceptedRemoved','installation.Removed').Replace('goopBaselineClaimAcceptedExpired','installation.Expired').
        Replace('opId=nextGoopOpId++','opId=Capture.AllocateOpId()').
        Replace('.goopCutApplied','.Capture.CutApplied').Replace('.goopProactiveCutPending','.Capture.ProactiveCutPending').
        Replace('.goopLiveDebtPending','.Capture.LiveDebtPending').Replace('.goopBaselineTailPending','.Repair.TailPending')
    $code += [Environment]::NewLine + ((Get-H2GoopCores $byLeaf ($code + $scenario)) -join [Environment]::NewLine)
    $units += $byLeaf.get_Item('EtgMultiplayerGoopBaselineReceiptCore.cs')
}
Invoke-H2Fixture R34A ($code + [Environment]::NewLine + $scenario) $units
