#requires -Version 7.0
# Offline C#5 tests of the shipped partial-class members. Import the existing
# R8 fixture strings as data (not script); execute its regressions as well.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../World/test_v8_r4_goop_baseline_request.ps1')
. (Join-Path $PSScriptRoot '../World/test_goop_cell_capture.ps1')
$byLeaf = Get-H2UnitIndex (Join-Path $PSScriptRoot '../../../src')
$repo = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$src = Join-Path $repo 'src'
function CheckPath([string]$path) {
    for ($p = [IO.Path]::GetFullPath($path); $p; $p = [IO.Path]::GetDirectoryName($p)) {
        if ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $p" }
    }
}
CheckPath $PSScriptRoot
CheckPath $src
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$units = 'Protocol','Transport','TransportPolicy','ReliableStream','WorkScheduler','GoopWire','BaselineTransfer','CompatCustomGoop' |
    ForEach-Object { $p = $byLeaf.get_Item("EtgMultiplayer$_.cs"); CheckPath $p; $p }
$prior = Join-Path $PSScriptRoot '../World/test_r8_a_goopbaseline.ps1'
CheckPath $prior
$parseErrors = $tokens = $null
[void][Management.Automation.Language.Parser]::ParseFile($prior,[ref]$tokens,[ref]$parseErrors)
$strings = @($tokens | Where-Object Kind -eq HereStringLiteral)
if ($parseErrors.Count -or $strings.Count -ne 2) { throw 'R8 fixture changed' }
$members = $strings[0].Value -split '\s+' | Where-Object { $_ -cnotin 'GoopCellCreation','GoopHasNewerCellCreation' }
$members += @'
BeginWireSession AcceptWireSession ResetGoopWireSession ClearGoopState ClearGoopCaptureScopes
HandleGoopChunk TickGoopBaselineDrain ProcessGoopChunkNow GoopBaselineAllChunksReady
ClearGoopResendJobs ClearGoopHostRequestSlots ClearFriendlyGoopFloorState ClearGoopBaselineSender
MarkGoopOpApplied IsGoopOpApplied NoteGoopUnresolved HandleGoopOps DrainReceivedGoopOps LogGoopOpsAreaOutOfRange
TickGoopWatermark HandleGoopWatermark TickGoop PrepareGoopLiveBatch GoopLiveBudget
GoopCausalAddWritten GoopCausalRemovePrefix GoopCausalRemovePostfix
GoopChargeRepair GoopChargeRepairFor NoteGoopChargeTransfer RememberSentBaselineAggregate
ReleaseSentBaselineAggregate PruneSentBaselineAggregates HandleGoopBaselineApplied ConsumeGoopHostRequest
StartGoopReplayJob BuildGoopReplayDatagrams FinishGoopReplayJob GoopResendJobSlotOwned
TickGoopBaselineOutbox GoopBeginForSend QueueGoopProactiveCutOffer GoopBaselineCutHasPendingWork
TickGoopBaselineCut TickGoopBaselineCutImpl GoopBaselineCutSelect StartGoopCutJob BeginGoopCutStaging
GoopBaselineCutManagerList GoopManagersMatchRegistry GoopBaselineCutPrepareStep GroupGoopCutSlice
GoopCutSample GoopBaselineCutManagersConsistent ResetGoopCutManagerStaging GoopBaselineChunkKey
GoopBaselineChunkKeyParts GoopBaselineCutEncodeStep SortCells BuildChunkRaster EncodeCellParts SameCell
GoopBaselineCutFinalizeStep GoopBaselineCutJournalCovers BuildGoopCutBegin AbandonGoopBaselineCut
ClearGoopCutJobState OpenBaselineTransfers
'@ -split '\s+'
$fixture = $strings[1].Value.Replace('public static int Main()', 'static int R8()').
    Replace('c.goopApplyingCreation=c.applyingNetworkGoop=true;', 'c.Causality.Creating=true; c.Capture.EnterReplay();').
    Replace('void ClearGoopBaselineSender() {}','').
    Replace('class GameManager {','class GameManager { public const bool HasInstance=true;').
    Replace('get { return unscaledTime; }','get { return unscaledTime += EtgMultiplayerPlugin.timerStep; }').
    Replace('sent.Add(packet); return SendResult.Sent;', 'return SendFixture(packet,h);')
$fixture += @'
    class GoopDoer {}
    static class StaticReferenceManager { public static List<DeadlyDeadlyGoopManager> AllGoops; }
    internal static float timerStep;
    readonly System.Diagnostics.Stopwatch profileClock=System.Diagnostics.Stopwatch.StartNew();
    static double ProfileSeconds(long ticks) { return ticks/(double)System.Diagnostics.Stopwatch.Frequency; }
    const int WorldEnvelopeSize=36;
    Guid participantId, wireSessionId, localIncarnationId;
    int boundPort, wireSessionHolders, connectionNonce;
    readonly List<int> originBindings = new List<int>();
    static Guid DeriveGuid(string ignored) { return Guid.NewGuid(); }
    static class WireSessionKey { public static string ShortId(Guid id) { return "test"; } }
    int pumpLeftoverEpochPeak, pumpFramesWithLeftover;
    void LogGoopConvergenceCheckpoint(string stage,int floor) {}
    uint GoopResidualWireToken() {return 1;}
    void FlushGoopPendingLogLines() {}
    void MaybeRunGoopCellCaptureSelfTest() {}
    void TickGoopDefinitions() {}
    void TickGoopPostBurstConvergence() {}
    void CheckGoopRepairResidual() {}
    bool GoopBaselineCutCollectStep() { throw new NotSupportedException("manual staging"); }
    void EnsurePeerHasGoopDefinitionsBeforeBaseline(Peer peer) {}
    Peer AddPeer(int slot) {
        var peer=new Peer {assignedSlot=slot, handle=new PeerHandle{id=slot}, incarnationId=Guid.NewGuid()};
        peers.Add(peer.handle,peer);
        return peer;
    }
    bool hasCell;
    bool ApplyGoopOp(GoopOpWire op,bool replay,out bool repairable,float elapsed) {
        repairable=false;
        if(IsGoopOpApplied(op.opId)) return false;
        hasCell=op.kind==GoopWire.OpAddCell;
        MarkGoopOpApplied(op.opId);
        return true;
    }
    int blocked, attempts;
    SendResult SendFixture(byte[] packet, PeerHandle h) {
        if(blocked!=0 && h.id==blocked){ attempts++; return SendResult.WouldBlock; }
        sent.Add(packet); return SendResult.Sent;
    }
    byte[] pulse;
    ulong live, firstLive;
    int packets;
    bool ordered = true;
    readonly List<GoopOpWire> readBack=new List<GoopOpWire>();
    bool BroadcastWorldPacket(byte[] bytes) {
        if(bytes[4]==GoopWire.MsgGoopRequest) { pulse=bytes; return true; }
        uint sequence; GoopWireError error;
        if(!GoopWire.TryReadOpsInto(bytes,ProtocolRevision,null,readBack,out sequence,out error))
            throw new Exception(error.ToString());
        packets++;
        foreach(var op in readBack) {
            if(firstLive==0)firstLive=op.opId;
            if(live!=0 && op.opId!=live+1) ordered=false;
            live=op.opId;
        }
        return true;
    }

    static void Sessions() {
        var c=New(false); Guid a=Guid.NewGuid(), b=Guid.NewGuid();
        Check(c.AcceptWireSession(a),"adopt A");
        for(ulong i=1;i<=500;i++)c.MarkGoopOpApplied(i);
        c.MarkGoopOpApplied(502);
        c.goopNextExpectedOpId=503;
        c.nextGoopOpId=900; c.goopSequence=56;
        c.ClearGoopState();
        Check(c.appliedGoopOpPrefix==500 && c.IsGoopOpApplied(502) && c.nextGoopOpId==900 &&
            c.goopNextExpectedOpId==503 && c.goopSequence==56, "floor preserves namespace");
        c.Begin(1,0);
        Check(c.clientGoopBaselineId==0,"reject old A cut");
        c.hasAppliedGoopSequence=true; c.appliedGoopSequence=200;
        c.pendingGoopOps.Enqueue(new PendingGoopOp());
        Check(!c.AcceptWireSession(a) && !c.AcceptWireSession(Guid.Empty) && c.GoopCut()==502,"same wire or empty");
        Check(c.AcceptWireSession(b) && c.appliedGoopOpPrefix==0 && !c.IsGoopOpApplied(1)
            && !c.IsGoopOpApplied(502) && c.appliedGoopOpOrder.Count==0 && c.pendingGoopOps.Count==0
            && c.nextGoopOpId==1 && c.goopNextExpectedOpId==1 && c.GoopCut()==0
            && c.goopSequence==0 && !c.hasAppliedGoopSequence && c.appliedGoopSequence==0,"switch B");
        c.Begin(1,0);
        Check(c.clientGoopBaselineId==1,"small B cut accepted");
        c.MarkGoopOpApplied(1);
        Check(c.appliedGoopOpPrefix==1 && c.GoopCut()==1,"B #1 applied");
        c.ClearGoopState(); c.ResetGoopWireSession();
        Check(c.GoopCut()==0 && !c.IsGoopOpApplied(1),"session exit");
        c.nextGoopOpId=123; c.BeginWireSession();
        Check(c.nextGoopOpId==1 && c.wireSessionId!=b,"host namespace");
    }
    static void StaleRemoval() {
        var c=New(false); var m=new DeadlyDeadlyGoopManager();
        var resident=new DeadlyDeadlyGoopManager.GoopPositionData();
        m.m_goopedCells[cell]=resident;
        c.Causality.Creating=true; c.Causality.OpId=12;
        GoopCausalAddWritten(m,cell);
        c.SetFriendlyGoopCell(m,cell,true);
        c.Causality.OpId=11; bool state;
        Check(!GoopCausalRemovePrefix(cell,out state),"skip old removal");
        GoopCausalRemovePostfix(m,cell,state); c.TrackFriendlyGoopCellRemove(m,cell);
        Check(c.ShouldSuppressFriendlyGoopDamage(m,new PlayerController()) && c.Causality.HasNewerCreation(cell,11),
            "postfix preserves resident friendly cell");
        c.Causality.OpId=13;
        Check(GoopCausalRemovePrefix(cell,out state),"allow newer delete");
        m.m_goopedCells.Remove(cell); GoopCausalRemovePostfix(m,cell,state); c.TrackFriendlyGoopCellRemove(m,cell);
        bool friendly=c.ShouldSuppressFriendlyGoopDamage(m,new PlayerController());
        // Reinsert the SAME data, so the check cannot pass by lazily evicting a missing/mismatched cell.
        m.m_goopedCells[cell]=resident;
        Check(!friendly && !c.Causality.HasNewerCreation(cell,11),"real removal retires owner");
        m.m_goopedCells.Remove(cell);
    }

    static void LateOrMissing() {
        Time.unscaledTime=0;
        var c=New(false); var m=new DeadlyDeadlyGoopManager();
        c.GoopDefinitionIndexFor(m.goopDefinition);
        c.Begin(2,1);
        Time.unscaledTime=2;
        c.Begin(2,1);
        Time.unscaledTime=3.1f;
        c.TickGoopRepair();
        Check(c.sent.Count==1 && c.goopBaselineRequested,"same Begin is not assembly progress");
        c.Begin(3,1);
        var chunk=GoopWire.BuildChunk(3,0,1,0,0,0,0,1,
            GoopWire.EncodeCellRun(new GoopCellRecord {remainingLife=80},1),ProtocolRevision);
        c.HandleGoopChunk(chunk); c.TickGoopBaselineDrain();
        Check(c.clientGoopBaselinePhase==GoopBaselinePhaseAwaitingEnd &&
            c.clientGoopBaselineReceivedCells==1 && c.goopUnresolvedOpIds.Count==0,"all parts, no End");
        int before=c.sent.Count;
        for(int i=1;i<=70;i++) {
            Time.unscaledTime+=.5f;
            if(i<7) { c.HandleGoopChunk(chunk); c.TickGoopBaselineDrain(); }
            c.TickGoopRepair();
            if(i==6) Check(c.sent.Count>before,"duplicate parts do not postpone watchdog");
        }
        Check(c.goopRepairPending && c.goopBaselineRequested && c.sent.Count>before+10 &&
            c.sent[c.sent.Count-1][12]==GoopWire.RequestWantBaseline,"assembly reasks past retire");
        c.ClearGoopState(); before=c.sent.Count;
        Time.unscaledTime+=4; c.TickGoopRepair();
        Check(c.sent.Count==before,"floor cancels watchdog");

        var h=New(true); h.AddPeer(1);
        Produce(h,1); h.TickGoop(); c.HandleGoopWatermark(h.pulse);
        c.MarkGoopOpApplied(1);
        Time.unscaledTime+=.4f; c.TickGoopRepair();
        Check(c.sent.Count==before && !c.goopBaselineTailPending,"live catches up before grace");
        h.ClearGoopState(); h.hostFloorCounter=2;
        h.TickGoop();
        Check(GoopWire.ReadUInt32(h.pulse,8)==0,"no inherited head on empty floor");
    }

    static void Loss(bool add,bool baseline) {
        Time.unscaledTime=1;
        var h=New(true); var peer=h.AddPeer(1);
        var c=New(false); c.hasCell=!add;
        if(baseline)c.PublishGoopBaselineCut(0);
        var m=new DeadlyDeadlyGoopManager();
        GoopRecordCell(h,add?m:null,add?GoopWire.OpAddCell:GoopWire.OpForceClearCell,1,2,add?.5f:0);
        h.TickGoop(); // drop the complete live transmission AND the first watermark
        Check(h.live==1 && h.goopBatch.Count==0 && c.GoopCut()==0,"lose final live packet");
        if(baseline) {
            c.TickGoopRepair(); c.sent.Clear();
            Check(c.goopBaselineTailPending && !c.goopRepairPending,"sent tail pull != coverage");
        }
        Time.unscaledTime=3; h.TickGoop();
        Check(h.pulse!=null && h.pulse.Length==14 && GoopWire.ReadUInt32(h.pulse,8)==1,"repeat head");
        c.HandleGoopWatermark(GoopWire.BuildRequest(2,4,GoopWire.RequestWantReplay,ProtocolRevision));
        Check(c.goopWatermarkThrough==0,"wrong floor");
        c.HandleGoopWatermark(h.pulse);
        c.HandleGoopWatermark(GoopWire.BuildRequest(1,0,GoopWire.RequestWantReplay,ProtocolRevision));
        Check(c.goopWatermarkThrough==1 && c.goopBaselineTailPending,"ignore older head");
        Time.unscaledTime=3.5f; c.TickGoopRepair();
        Check(c.sent.Count==1 && c.sent[0][12]==GoopWire.RequestWantReplay && c.goopBaselineTailPending,
            "receiver pulls missing last packet with no later op");
        Time.unscaledTime=3.75f; c.TickGoopRepair();
        Check(c.sent.Count==1,"rate limited");
        Time.unscaledTime=4.1f; c.TickGoopRepair(); // lose first replay request too
        Check(c.sent.Count==2,"request retries on UDP loss");
        h.HandleGoopRequest(c.sent[c.sent.Count-1],peer);
        Check(h.StartGoopReplayJob(),"host opens replay");
        h.BuildGoopReplayDatagrams(2);
        c.HandleGoopOps(h.goopResendQueue.Dequeue()); c.DrainReceivedGoopOps();
        Check(c.hasCell==add && c.GoopCut()==1,"replayed add/clear");
        c.HandleGoopWatermark(h.pulse);
        Time.unscaledTime+=3; c.TickGoopRepair();
        Check(!c.goopBaselineTailPending && c.sent.Count==2,"confirmed quiet");
        c.ClearGoopState();
        Check(!c.goopBaselineTailPending && c.goopWatermarkThrough==0,"floor retires evidence");
    }

    static List<byte[]> Blocks(uint id,ulong cut) {
        return new List<byte[]> {
            GoopWire.BuildBaselineBegin(id,0,0,123,0,ProtocolRevision,cut),
            GoopWire.BuildBaselineEnd(id,77,ProtocolRevision)
        };
    }
    static void Offer(EtgMultiplayerPlugin h,Peer p,uint id,ulong cut) {
        h.RememberSentBaselineAggregate(id,77);
        Check(h.OpenBaselineTransfers(p,id,1,Blocks(id,cut))==1,"open verified transfer");
        h.BaselineTransfers().NoteAccepted(p.assignedSlot,Now());
        h.BaselineTransfers().NoteAccepted(p.assignedSlot,Now());
    }
    static void Ack(EtgMultiplayerPlugin h,Peer p,uint id) {
        h.HandleGoopBaselineApplied(GoopWire.BuildBaselineApplied(id,1,0,77,ProtocolRevision),p.handle);
    }
    static double Now() { return System.Diagnostics.Stopwatch.GetTimestamp()/(double)System.Diagnostics.Stopwatch.Frequency; }
    static void Produce(EtgMultiplayerPlugin h,int count) {
        for(int i=0;i<count;i++)GoopRecordCell(h,null,GoopWire.OpForceClearCell,i%512,2,0f);
    }
    static void Credit() {
        Time.unscaledTime=10;
        var h=New(true); var a=h.AddPeer(1); var b=h.AddPeer(2);
        Produce(h,100);
        Offer(h,a,1,80); Offer(h,b,2,60);
        Ack(h,a,1);
        h.HandleGoopBaselineApplied(GoopWire.BuildBaselineApplied(2,1,0,78,ProtocolRevision),b.handle);
        h.PrepareGoopLiveBatch();
        Check(h.goopBatchSent==0,"one recipient or invalid aggregate cannot trim");
        Ack(h,b,2);
        h.PrepareGoopLiveBatch();
        Check(h.goopBatchSent==60 && h.goopBatch[60].opId==61,"min confirmed cut");
        b.incarnationId=Guid.NewGuid();
        h.PrepareGoopLiveBatch();
        Check(h.goopBatchSent==60,"reused seat");
        Offer(h,b,3,90); b.incarnationId=Guid.NewGuid(); Ack(h,b,3);
        h.PrepareGoopLiveBatch();
        Check(h.goopBatchSent==60,"stale incarnation ack");
        Offer(h,b,4,90); Ack(h,b,4); h.TickGoop();
        Check(h.firstLive==81 && h.live==100 && h.ordered,"preserve unconfirmed suffix");

        var p=New(true); a=p.AddPeer(1); b=p.AddPeer(2);
        Produce(p,5000);
        Check(p.goopBatch.Count==GoopLiveLimit && p.goopBatch[0].opId==1
            && p.goopDeferredLiveFrom==(ulong)GoopLiveLimit+1 && p.goopJournal.Count<=576,"bounded spill");
        p.PrepareGoopLiveBatch();
        Check(p.goopHostRequests[1].hasBaseline && p.goopHostRequests[2].hasBaseline,"snapshot debt each slot");
        Offer(p,a,10,5000); Offer(p,b,11,4980);
        Ack(p,a,10);
        p.BaselineTransfers().Expire(Now()+31);
        p.PrepareGoopLiveBatch();
        Check(p.goopBatchSent==0 && p.goopDeferredLiveFrom!=0,"expiration is not coverage");
        Offer(p,b,12,4980); Ack(p,b,12);
        p.TickGoop(); p.TickGoop();
        Check(p.firstLive==4981 && p.live==5000 && p.ordered && p.goopDeferredLiveFrom==0,"recover exact spill tail");

        var z=New(true); a=z.AddPeer(1); Produce(z,5);
        z.HandleGoopRequest(GoopWire.BuildRequest(1,0,GoopWire.RequestWantReplay,ProtocolRevision),a);
        Check(z.StartGoopReplayJob(),"pin replay job");
        for(int k=0;k<80;k++) { Produce(z,28); z.TickGoop(); }
        z.BuildGoopReplayDatagrams(2);
        Check(GoopWire.ReadUInt64(z.goopResendQueue.Dequeue(),GoopWire.OpsHeaderSize)==1,
            "pooled cells never overwrite retained replay");
        Console.WriteLine("credit burst=5000 limit={0} twoPeerTail={1}..{2}",GoopLiveLimit,p.firstLive,p.live);
    }

    static void Prepare() {
        Time.unscaledTime=1;
        var h=New(true); var m=new DeadlyDeadlyGoopManager();
        StaticReferenceManager.AllGoops=new List<DeadlyDeadlyGoopManager>{m};
        h.goopCutFloor=1; h.goopCutId=1;
        h.goopCutDefFingerprint=h.GoopDefinitionTableFingerprint(); h.BeginGoopCutStaging();
        h.goopCutManagerReadDone[0]=true; h.goopCutStage=GoopCutStagePrepare;
        h.nextGoopOpId=501;
        const int N=20000;
        for(int i=N-1;i>=0;i--) {
            int x=i%200-100, y=i/200-50;
            h.goopCutManagerCells[0].Add(new GoopCutSample {
                sampleTick=40,wire=new GoopCellRecord { remainingLife=300 }
            });
            h.goopCutManagerPositions[0].Add(new IntVector2(x,y));
            h.goopCutManagerChunkKeys[0].Add(GoopBaselineChunkKey((x>>4)&3,x>>4,y>>4));
        }
        h.goopCutTotalCells=N;
        h.workGovernor.BeginFrame(Now()*1000);
        timerStep=.0025f;
        h.TickGoopBaselineCut();
        timerStep=0;
        int steps=1, max=h.goopCutManagerKeyIndex;
        Check(h.goopCutStage==GoopCutStagePrepare && max==128 && !h.goopCutCollecting,
            "tick yields on prepare unit");
        uint pin=h.goopCutSnapshotTick;
        h.nextGoopOpId+=17; Time.unscaledTime=8;
        while(h.goopCutStage==GoopCutStagePrepare && steps++<400) {
            int prior=h.goopCutManagerKeyIndex;
            h.GoopBaselineCutPrepareStep();
            max=Math.Max(max,h.goopCutManagerKeyIndex-prior);
        }
        Check(h.goopCutStage==GoopCutStageEncode && max<=128 && steps==157 &&
            h.goopCutSnapshotTick==pin && h.goopCutOpCut==500,"pin stable over 20k");
        int n=0;
        foreach(var pair in h.goopCutChunkCells)foreach(var rec in pair.Value){
            if(rec.remainingLife==300-(pin-40)) n++;
        }
        Check(n==N,"all cells aged to one pin");
        int room=int.MaxValue,xprev=0,yprev=0;
        bool sorted=true;
        while(h.goopCutStage==GoopCutStageEncode) {
            int first=h.goopCutDatagrams.Count;
            h.GoopBaselineCutEncodeStep();
            if(h.goopCutStage!=GoopCutStageEncode)break;
            GoopChunkWire chunk; List<GoopCellRecord> cells; GoopWireError error;
            if(h.goopCutDatagrams.Count==first || !GoopWire.ValidateChunk(h.goopCutDatagrams[first],ProtocolRevision,
                h.goopCutId,0,out chunk,out cells,out error))throw new Exception("missing or invalid encoded chunk");
            sorted &= room>chunk.roomId || (room==chunk.roomId &&
                (chunk.chunkX>xprev || (chunk.chunkX==xprev && chunk.chunkY>yprev)));
            room=chunk.roomId; xprev=chunk.chunkX; yprev=chunk.chunkY;
        }
        Check(sorted && h.goopCutOrderIndex>80 && h.goopCutStage==GoopCutStageFinalize,
            "room descending then signed XY ascending, actual chunks encoded");
        Console.WriteLine("prepare cells={0} slices={1} maxCells={2} chunks={3}",N,steps,max,h.goopCutOrderIndex);
        h.BeginGoopCutStaging();
        h.goopCutManagerReadDone[0]=true; h.goopCutStage=GoopCutStagePrepare;
        for(int i=0;i<129;i++) {
            h.goopCutManagerCells[0].Add(new GoopCutSample());
            h.goopCutManagerPositions[0].Add(cell); h.goopCutManagerChunkKeys[0].Add(0);
        }
        h.GoopBaselineCutPrepareStep(); h.NoteGoopUnjournaledMutation(m);
        Check(h.goopCutChangedAfterPin,"invalidation while grouping");
        h.GoopBaselineCutPrepareStep(); h.GoopBaselineCutFinalizeStep();
        Check(h.goopCutStage==GoopCutStageCollect && h.goopCutOrder==null,"torn cut restarts");
        StaticReferenceManager.AllGoops=null;
    }

    static void Scheduling() {
        var h=New(true); var a=h.AddPeer(1); var b=h.AddPeer(3);
        var t=h.BaselineTransfers();
        Check(t.TryOpen(a.handle,1,5,1,Blocks(5,0),Now()) &&
              t.TryOpen(b.handle,3,6,1,Blocks(6,0),Now()),"open outbox");
        h.blocked=1;
        for(int i=0;i<10 && !t.IsUnconfirmed(3);i++) {
            h.workGovernor.BeginFrame(Now()*1000);
            h.TickGoopBaselineOutbox();
            Check(h.attempts<=i+1,"block once per frame");
        }
        Check(h.attempts>0 && !t.IsUnconfirmed(1) && t.IsUnconfirmed(3),"stalled slot does not block neighbor");
        t.NoteNotConnected(1);
        t.Expire(Now()+31);
        Check(t.ActiveCount==0 && t.ExpiredRetires==2 && t.SnapshotBytes==0,"expire suspended and waiting");
    }

    static long WarmR9() {
        const int N=8192;
        var h=New(true); var a=h.AddPeer(1); var b=h.AddPeer(2);
        var c=New(false);
        Time.unscaledTime=1;
        Offer(h,a,1,0); Offer(h,b,2,0);
        var t=h.BaselineTransfers();
        int peak=0; bool ok=true;
        long start=0;
        for(int i=-1024;i<N;i++) {
            if(i==0)start=GC.GetAllocatedBytesForCurrentThread();
            Time.unscaledTime+=1.0f/60f;
            Produce(h,56);
            int packets=h.packets;
            h.TickGoop();
            h.TickGoopBaselineOutbox();
            c.HandleGoopWatermark(h.pulse);
            peak=Math.Max(peak,h.goopBatch.Count-h.goopBatchSent);
            ok &= h.packets-packets<=4 && h.goopBatch.Count<=GoopLiveLimit &&
                t.IsUnconfirmed(1) && t.IsUnconfirmed(2) && h.sent.Count==0;
        }
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        for(int i=0;i<10;i++)h.TickGoop();
        Check(ok && h.ordered && h.live==(N+1024UL)*56UL && peak<=128 && h.goopBatch.Count==0,
            "bounded 56/frame and pending Applied active");
        Check(bytes==0,"warm production + live encode + decode + control + waiting for Applied");
        Console.WriteLine("warm iterations={0} published={1} peakPending={2} awaitingApplied={3} bytes={4}",
            N,h.live,peak,t.ActiveCount,bytes);
        return bytes;
    }
    public static int Main() {
        R8();
        Sessions(); StaleRemoval(); LateOrMissing();
        Loss(true,false); Loss(false,false); Loss(true,true); Loss(false,true);
        Credit(); Prepare(); Scheduling();
        long bytes=WarmR9();
        Console.WriteLine("R9A checks={0} failures={1} warm=8192 allocatedBytes={2} wire={3} compat={4} nativeUnityExecution=false",
            checks,failures,bytes,ProtocolRevision,WireProtocol.CompatibilityRevision);
        return failures==0?0:1;
    }
'@

# Select product nodes verbatim and check the two integration hooks not
# linked into this offline partial class. No git access or game assemblies.
foreach ($name in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$name.dll")
}
$cs5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$selected = [Collections.Generic.List[string]]::new()
$fields = [Collections.Generic.List[object]]::new()
$found = @{}
foreach ($part in 'Goop','GoopBaseline','GoopFriendly','GoopNativeAdapter','GoopCausality','Identity','Mod') {
    $path = $byLeaf.get_Item("EtgMultiplayer$part.cs")
    CheckPath $path
    $code = if ($part -eq 'Goop') { & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source $src -Domain Goop } else { [IO.File]::ReadAllText($path) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code,$cs5)
    foreach ($err in $tree.GetDiagnostics()) { if ($err.Severity -eq 'Error') { throw "$part $err" } }
    $plugin = $tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    foreach ($node in $plugin.Members) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            if ($part -notin 'Mod','Identity') { $fields.Add($node) }
        } elseif ($node.Identifier.ValueText -cin $members) {
            $found[$node.Identifier.ValueText]=$true
            $selected.Add($node.ToString())
        } elseif ($node.Identifier.ValueText -ceq 'ResetLocalSessionState') {
            $found.exitHook = $node.ToString() -match 'wireSessionId = Guid.Empty;\s*ResetGoopWireSession\(\);'
        } elseif ($node.Identifier.ValueText -ceq 'HandleWorldPacket') {
            $found.dispatch = $node.ToString().Contains('if (type == MsgGoopRequest) { if (IsClient) HandleGoopWatermark(data); }')
        }
    }
}
if (!$found.exitHook -or !$found.dispatch) { throw 'missing Mod exit or reverse dispatch hook' }
$selected.Add((Get-GoopCausalityProjection $src))
foreach ($name in $members) { if ($name -and !$found[$name]) { throw "Missing product member: $name" } }
$refs = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($token in [regex]::Matches(($fixture + ($selected -join ' ')),'\b[A-Za-z_]\w*\b')) { [void]$refs.Add($token.Value) }
[void]$refs.Add('GoopHostRequestSlots')
Add-V8GoopProjection $byLeaf $selected $fields $refs
foreach ($field in $fields) {
    foreach ($name in $field.Declaration.Variables.Identifier.ValueText) {
        if ($refs.Contains($name)) { $selected.Add(($field.ToString() -creplace '^internal ', 'private ')); break }
    }
}

$units += $byLeaf.get_Item('EtgMultiplayerGoopReplayTimingRules.cs')
Invoke-H2Fixture R9A ($fixture + [Environment]::NewLine + ($selected -join [Environment]::NewLine) + ' } }') $units
