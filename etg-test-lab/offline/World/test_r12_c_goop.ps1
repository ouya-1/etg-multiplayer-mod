#requires -Version 7.0
# Compile the actual C# 5 live queue, empty-world cut, baseline receiver, tracker
# and codecs. Only engine, clock, datagram delivery and cell side effects are stubs.
param([switch]$BeforeR12C) # Optional negative control on 2f293803.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test_v8_r4_goop_baseline_request.ps1')
. (Join-Path $PSScriptRoot 'test_goop_cell_capture.ps1')
$byLeaf = Get-H2UnitIndex (Join-Path $PSScriptRoot '../../../src')
$repo = (Join-Path $PSScriptRoot '../../..')
function Plain([string]$path) {
    for ($p = [IO.Path]::GetFullPath($path); $p; $p = [IO.Path]::GetDirectoryName($p)) {
        if ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $p" }
    }
}
function Source($part) {
    $path = $byLeaf.get_Item("EtgMultiplayer$part.cs")
    Plain $path
    $path
}
function Before($part) {
    $lines = git --no-lazy-fetch --no-optional-locks -C $repo show "2f293803:src/EtgMultiplayer$part.cs"
    if ($LASTEXITCODE) { throw "Missing 2f293803 $part" }
    $lines -join [Environment]::NewLine
}
# Import only literal fixture data, not the PowerShell drivers or generated source.
function Literals($file) {
    $path = Join-Path $PSScriptRoot $file
    Plain $path
    $tokens = $errors = $null
    if ($BeforeR12C) {
        $leaf = [IO.Path]::GetFileName($path)
        $lines = git --no-lazy-fetch --no-optional-locks -C $repo show "2f293803:tests/$leaf"
        if ($LASTEXITCODE) { throw "Missing 2f293803 fixture: $leaf" }
        [void][Management.Automation.Language.Parser]::ParseInput(($lines -join [Environment]::NewLine),[ref]$tokens,[ref]$errors)
    } else {
        [void][Management.Automation.Language.Parser]::ParseFile($path,[ref]$tokens,[ref]$errors)
    }
    $data = @($tokens | Where-Object Kind -eq HereStringLiteral)
    if ($errors.Count -or $data.Count -ne 2) { throw "Changed fixture $file" }
    $data.Value
}
Plain $PSCommandPath
$r8 = Literals 'test_r8_a_goopbaseline.ps1'
$r9 = Literals '../Networking/test_r9_a_mod.ps1'
$members = ($r8[0] + ' ' + $r9[0] + ' GoopBaselineCutCollectStep FinishGoopCutManagerRead SendGoopBaseline DriveGoopBaselineCutToCompletion') -split '\s+'
if (!$BeforeR12C) { $members = @($members | Where-Object { $_ -cnotin 'GoopCellCreation','GoopHasNewerCellCreation' }) }
$fixture = $r8[1].Substring(0,$r8[1].IndexOf('    static void Sweeps()')).
    Replace('void ClearGoopBaselineSender() {}','').
    Replace('class GameManager {','class GameManager { public const bool HasInstance=true;').
    Replace('sent.Add(packet); return SendResult.Sent;', 'return SendFixture(packet,h);')
$fixture += $r9[1].Substring(0,$r9[1].IndexOf('    int blocked, attempts;')).
    Replace('bool GoopBaselineCutCollectStep() { throw new NotSupportedException("manual staging"); }','')
$fixture += @'
    struct GoopNativeLightCell { public bool friendlySource; }
    static bool GoopNativeTryReadLight(Dictionary<IntVector2,DeadlyDeadlyGoopManager.GoopPositionData> map,
        IntVector2 pos,out GoopNativeLightCell cell) { throw new NotSupportedException(); }
    int GoopBaselineRoomId(IntVector2 pos) { throw new NotSupportedException(); }
    GoopCellRecord GoopNativeLightToWire(GoopNativeLightCell light,ushort index) { throw new NotSupportedException(); }
    static double Now() { return System.Diagnostics.Stopwatch.GetTimestamp()/(double)System.Diagnostics.Stopwatch.Frequency; }
    PeerHandle target;
#if CONTROL
    const int JournalLimit=512;
#else
    const int JournalLimit=768;
#endif
    const int BurstSize=JournalLimit+1088;
    const ulong Tail=BurstSize+28;
    int blocked, attempts, packets;
    SendResult SendFixture(byte[] packet, PeerHandle h) {
        target=h; attempts++;
        if(blocked!=0 && h.id==blocked) return SendResult.WouldBlock;
        sent.Add(packet); return SendResult.Sent;
    }
    EtgMultiplayerPlugin good, late;
    readonly List<GoopOpWire> decoded=new List<GoopOpWire>();
    ulong live;
    bool ordered=true;
#if !CONTROL
    struct Delivery {
        public int before, queued, remaining;
        public uint cut;
        public long yields, handleBytes, drainBytes;
        public void Receive(EtgMultiplayerPlugin client,byte[] bytes,bool measured) {
            before=client.pendingGoopOps.Count;
            long start=GC.GetAllocatedBytesForCurrentThread();
            client.HandleGoopOps(bytes);
            long handled=GC.GetAllocatedBytesForCurrentThread();
            queued=client.pendingGoopOps.Count;
            long priorYields=client.goopDrainYields;
            client.DrainReceivedGoopOps();
            drainBytes=GC.GetAllocatedBytesForCurrentThread()-handled;
            handleBytes=handled-start;
            remaining=client.pendingGoopOps.Count;
            yields=client.goopDrainYields-priorYields;
            cut=client.GoopCut();
            if(measured) { client.handleBytes+=handleBytes; client.drainBytes+=drainBytes; }
        }
        public override string ToString() {
            return "cut="+cut+" queue="+before+"->"+queued+"->"+remaining+" yields="+yields+
                " handleBytes="+handleBytes+" drainBytes="+drainBytes;
        }
    }
    struct LivePacket {
        public int iteration, number;
        public uint sequence;
        public ulong live;
        public bool ordered;
        public Delivery good, late;
        public void Print(string label) {
            if(number!=0)Console.WriteLine("R12C {0} i={1} packet={2} seq={3} live={4} ordered={5} good[{6}] late[{7}]",
                label,iteration,number,sequence,live,ordered,good,late);
        }
    }
    bool traceLive;
    int iteration;
    long handleBytes, drainBytes;
    LivePacket currentPacket, firstLag, firstReceiveAllocation;
#endif
    bool BroadcastWorldPacket(byte[] bytes) {
        if(bytes[4]==GoopWire.MsgGoopRequest) return true;
        GoopWireError error; uint seq;
        if(bytes[GoopWire.OpsFlagsOffset]!=0 || !GoopWire.TryReadOpsInto(bytes,ProtocolRevision,null,decoded,out seq,out error))
            throw new Exception("wrong live lane");
        packets++;
        foreach(var op in decoded) {
            ordered &= op.opId==live+1 || (live==1024 && op.opId==1041);
            live=op.opId;
        }
#if !CONTROL
        if(traceLive) {
            currentPacket.iteration=iteration; currentPacket.number=packets; currentPacket.sequence=seq;
            currentPacket.live=live; currentPacket.ordered=ordered;
            currentPacket.good.Receive(good,bytes,iteration>=0);
            currentPacket.late.Receive(late,bytes,iteration>=0);
            if(firstLag.number==0 && (currentPacket.good.cut!=live || currentPacket.late.cut!=live ||
                currentPacket.good.remaining!=0 || currentPacket.late.remaining!=0)) firstLag=currentPacket;
            if(iteration>=0 && firstReceiveAllocation.number==0 &&
                (good.handleBytes!=0 || good.drainBytes!=0 || late.handleBytes!=0 || late.drainBytes!=0))
                firstReceiveAllocation=currentPacket;
        } else
#endif
        {
            if(good!=null) { good.HandleGoopOps(bytes); good.DrainReceivedGoopOps(); }
            if(late!=null) { late.HandleGoopOps(bytes); late.DrainReceivedGoopOps(); }
        }
        return true;
    }
    void Produce(int n) { for(int i=0;i<n;i++) GoopRecordCell(this,null,GoopWire.OpForceClearCell,i%512,2,0f); }
    void Frame() { workGovernor.BeginFrame(Now()*1000); TickGoopBaselineOutbox(); }
    void FinishSending() {
        // The real governor may split a cold first pass across frames.
        for(int i=0;i<12 && baselineTransfers.TotalRemainingBytes!=0;i++)Frame();
        Check(baselineTransfers.TotalRemainingBytes==0,"outbox drained");
    }
    void Drain() {
        bool capped=true;
        for(int i=0;i<70 && (goopBatch.Count!=0 || goopDeferredLiveFrom!=0);i++) {
            int n=packets; TickGoop();
            capped &= packets-n<=4 && goopBatch.Count<=1024 && goopJournal.Count<=JournalLimit+64;
        }
        Check(capped && goopBatch.Count==0 && goopDeferredLiveFrom==0,"live did not drain under caps");
    }
    byte[] Install(List<byte[]> block) {
        Instance=this;
        HandleGoopBaselineBegin(block[0]); HandleGoopBaselineEnd(block[1]);
        HandleGoopBaselineEnd(block[1]); // duplicate while committing
        Check(sent.Count==0,"no early Applied");
        TickGoopBaselineInstall();
        Check(sent.Count==1 && sent[0].Length==20 && goopBaselineApplied==1,"real install receipt");
        return sent[0];
    }
    static EtgMultiplayerPlugin Burst() {
        Time.unscaledTime=9.75f;
        var h=New(true); var a=h.AddPeer(1); h.AddPeer(2); var d=h.AddPeer(3);
        h.Produce(BurstSize);
        Check(h.goopCutStage==GoopCutStageIdle && h.goopBatch.Count==1024 && h.goopDeferredLiveFrom==1025
            && h.goopJournal[0].opId==1041,"exact R9A spill");
        h.SendGoopBaseline(null);
#if !CONTROL
        Check(h.goopBaselineLastDatagrams.Count==0 && h.GoopBaselineCutHasPendingWork(),"burst cut not deferred");
        Time.unscaledTime+=.125f;
        h.DriveGoopBaselineCutToCompletion();
        Check(h.goopBaselineLastDatagrams.Count==0 && h.GoopBaselineCutHasPendingWork(),"burst deadline moved early");
        Time.unscaledTime+=.125f;
        h.DriveGoopBaselineCutToCompletion();
#endif
        var block=h.goopBaselineLastDatagrams;
        Check(block.Count==2 && GoopWire.ReadUInt64(block[0],28)==BurstSize,"cut includes burst");
        h.FinishSending();
        Check(h.sent.Count==6 && h.baselineTransfers.Completed==3,"three transfers finished");
        h.good=New(false); h.late=New(false);
        h.HandleGoopBaselineApplied(h.good.Install(block),a.handle);
        h.late.Install(block); // lose Applied from slot 2
        h.HandleGoopBaselineApplied(New(false).Install(block),d.handle);
        h.sent.Clear();
        h.Drain();
        h.Produce(28); h.TickGoop();
        Check(h.ordered && h.live==Tail && h.good.GoopCut()==Tail && h.late.GoopCut()==Tail,
            "covered neighbors stalled after dropped Applied");
        Check(h.goopLiveCoverage[1].confirmed==BurstSize && h.goopLiveCoverage[2].confirmed==0
            && h.goopLiveCoverage[3].confirmed==BurstSize && h.baselineTransfers.IsUnconfirmed(2),
            "no credit inferred from handoff or live traffic");
        return h;
    }
#if !CONTROL
    static void AssemblyProgress() {
        Time.unscaledTime=1;
        var client=New(false);
        client.GoopDefinitionIndexFor(new DeadlyDeadlyGoopManager().goopDefinition);
        var record=new GoopCellRecord {remainingLife=80};
        byte[] payload=GoopWire.EncodeCellRun(record,1);
        client.Begin(1,1);
        client.HandleGoopChunk(GoopWire.BuildChunk(1,0,1,7,0,0,0,2,GoopWire.EncodeCellRun(record,2),ProtocolRevision));
        client.TickGoopBaselineDrain();
        Check(client.goopBaselineShapeRejects==1 && client.clientGoopBaselineParts.Count==0
            && client.clientGoopBaselineReceivedCells==0,"rejected chunk consumes no space");
        var valid=GoopWire.BuildChunk(1,0,1,0,0,0,0,1,payload,ProtocolRevision);
        client.HandleGoopChunk(valid); client.TickGoopBaselineDrain();
        Check(client.clientGoopBaselinePhase==GoopBaselinePhaseAwaitingEnd && client.clientGoopBaselineReceivedCells==1,
            "valid key fits after oversized part");
        client.HandleGoopBaselineEnd(GoopWire.BuildBaselineEnd(1,123u,ProtocolRevision));
        Check(client.goopBaselineAggregateRejects==1 && client.clientGoopBaselineReceivedCells==0
            && client.clientGoopBaselinePhase==GoopBaselinePhaseAwaitingParts,"bad aggregate permits clean retry");
        client.HandleGoopBaselineBegin(GoopWire.BuildBaselineBegin(2,3,1,client.GoopDefinitionTableFingerprint(),2,ProtocolRevision));
        long rejected=client.goopBaselineShapeRejects;
        client.HandleGoopChunk(GoopWire.BuildChunk(2,1,2,0,0,0,0,1,payload,ProtocolRevision));
        client.TickGoopBaselineDrain();
        Check(client.DescribeGoopBaselineAssembly().Contains(":bmount1:bwhole0:bmiss1:bsample"+GoopBaselineChunkKey(0,0,0)+"#0/2"),
            "diagnostic identifies the missing first part");
        client.HandleGoopChunk(GoopWire.BuildChunk(2,0,1,7,0,0,0,1,payload,ProtocolRevision));
        client.HandleGoopChunk(GoopWire.BuildChunk(2,0,2,0,0,1,0,1,payload,ProtocolRevision));
        client.HandleGoopChunk(GoopWire.BuildChunk(2,0,1,0,0,0,0,1,payload,ProtocolRevision));
        client.HandleGoopChunk(GoopWire.BuildChunk(2,0,2,0,0,0,0,1,payload,ProtocolRevision));
        for(int frame=0;frame<5 && client.goopChunkInboundQueue.Count>0;frame++)client.TickGoopBaselineDrain();
        Check(client.goopBaselineShapeRejects==rejected+2 && client.goopChunkPartCountMismatch==1
            && client.clientGoopBaselineParts.Count==1 && client.clientGoopBaselineReceivedCells==2
            && client.clientGoopBaselinePhase==GoopBaselinePhaseAwaitingEnd
            && client.DescribeGoopBaselineAssembly().Contains(":bmount1:bwhole1:bmiss0:bsamplenone"),
            "full key budget accepts only matching missing part");

        client=New(false);
        client.GoopDefinitionIndexFor(new DeadlyDeadlyGoopManager().goopDefinition);
        client.Begin(2,2);
        var first=GoopWire.BuildChunk(2,0,1,0,0,0,0,1,payload,ProtocolRevision);
        var second=GoopWire.BuildChunk(2,0,1,-1,2,0,1,1,payload,ProtocolRevision);
        uint hash=GoopWire.HashCells(new List<GoopCellRecord>{record});
        uint aggregate=GoopWire.AggregateChunkHash(new List<GoopChunkHash>{
            new GoopChunkHash{chunkX=-1,chunkY=2,partCount=1,payloadHash=hash},
            new GoopChunkHash{partCount=1,payloadHash=hash}});
        var end=GoopWire.BuildBaselineEnd(2,aggregate,ProtocolRevision);
        client.HandleGoopChunk(valid); client.HandleGoopChunk(first); client.TickGoopBaselineDrain();
        Check(client.goopBaselineStaleDrops==1 && client.clientGoopBaselineReceivedCells==1,"old block cannot contribute");
        for(int round=1;round<=3;round++) {
            Time.unscaledTime+=1;
            client.HandleGoopChunk(first); client.HandleGoopBaselineEnd(end);
            client.TickGoopRepair(); client.TickGoopBaselineDrain();
            Check(client.clientGoopBaselinePhase==GoopBaselinePhaseAwaitingParts && client.goopBaselineClaimId==0
                && client.goopChunkDuplicateParts==round && client.goopBaselineMissingChunks==round,"early End never commits missing chunk");
            Check(client.goopBaselineRequested==(round==3) && client.goopBaselineAssemblyTimeouts==(round==3?1:0),
                "duplicate part and End do not postpone watchdog");
        }
        Check(client.sent.Count==1 && client.sent[0][12]==GoopWire.RequestWantBaseline,"watchdog requests a replacement once");
        client.HandleGoopChunk(second); client.TickGoopBaselineDrain();
        Check(client.clientGoopBaselinePhase==GoopBaselinePhaseAwaitingEnd,"late part needs the matching End");
        client.HandleGoopBaselineEnd(GoopWire.BuildBaselineEnd(1,aggregate,ProtocolRevision));
        Check(client.goopBaselineClaimId==0,"stale End cannot commit");
        client.HandleGoopBaselineEnd(end); client.HandleGoopBaselineEnd(end);
        Check(client.clientGoopBaselinePhase==GoopBaselinePhaseCommitting && client.goopBaselineClaimId==2
            && client.goopBaselineCommitDecodedCells==2 && client.goopBaselineCommitChunks[0].roomId==1,
            "reordered blocks commit in sender order after matching End");
        Time.unscaledTime+=4; client.TickGoopRepair();
        Check(client.sent.Count==1 && client.appliedGoopOpPrefix==0 && !client.baselineReceipts.LastApplied.HasValue,
            "no re-request or cut while committing");
    }

    static void AssemblyFloor() {
        var record=new GoopCellRecord {remainingLife=80};
        var packet=GoopWire.BuildChunk(1,0,1,0,0,0,0,1,GoopWire.EncodeCellRun(record,1),ProtocolRevision);
        var end=GoopWire.BuildBaselineEnd(1,123u,ProtocolRevision);
        foreach(bool queued in new[]{false,true}) {
            var client=New(false);
            client.GoopDefinitionIndexFor(new DeadlyDeadlyGoopManager().goopDefinition);
            client.Begin(1,1);
            client.HandleGoopChunk(packet);
            if(queued) {
                client.HandleGoopBaselineEnd(end);
                Check(IsClientGoopBaselineInstalling(client),"pending queue blocks native cleanup");
            } else {
                client.TickGoopBaselineDrain();
                Check(!IsClientGoopBaselineInstalling(client) && client.clientGoopBaselinePhase==GoopBaselinePhaseAwaitingEnd,
                    "native cleanup is not gated by waiting for End alone");
            }
            client.myFloor++;
            client.HandleGoopBaselineEnd(GoopWire.BuildBaselineEnd(2,123u,ProtocolRevision));
            Check(client.clientGoopBaselineId==1 && client.goopBaselineFloorBarrier==0,"foreign End cannot abandon current id");
            if(queued)client.TickGoopBaselineDrain(); else client.HandleGoopBaselineEnd(end);
            client.HandleGoopBaselineEnd(end); client.TickGoopBaselineDrain(); client.TickGoopBaselineInstall();
            Check(client.goopBaselineFloorBarrier==1 && client.clientGoopBaselinePhase==GoopBaselinePhaseIdle
                && client.clientGoopBaselineId==0 && client.clientGoopBaselineReceivedCells==0 && client.clientGoopBaselineParts.Count==0
                && !IsClientGoopBaselineInstalling(client) && client.goopBaselineClaimId==0 && client.goopRepairPending
                && !client.baselineReceipts.LastApplied.HasValue && client.sent.Count==0,"floor barrier retires queue, End and parts once");
        }
    }

    static void EncodedCut() {
        Time.unscaledTime=1;
        var host=New(true);
        var manager=new DeadlyDeadlyGoopManager();
        StaticReferenceManager.AllGoops=new List<DeadlyDeadlyGoopManager>{manager};
        host.GoopDefinitionIndexFor(manager.goopDefinition);
        host.goopCutId=3; host.goopCutFloor=1; host.goopCutDefFingerprint=host.GoopDefinitionTableFingerprint();
        host.BeginGoopCutStaging(); host.goopCutManagerReadDone[0]=true; host.goopCutStage=GoopCutStagePrepare;
        const int count=20000;
        for(int index=count-1;index>=0;index--) {
            int column=index%200-100, row=index/200-50;
            host.goopCutManagerCells[0].Add(new GoopCutSample {sampleTick=host.goopHostTick,
                wire=new GoopCellRecord {remainingLife=(ushort)(100+index)}});
            host.goopCutManagerPositions[0].Add(new IntVector2(column,row));
            host.goopCutManagerChunkKeys[0].Add(GoopBaselineChunkKey((column>>4)&3,column>>4,row>>4));
        }
        host.goopCutTotalCells=count;
        int slices=0, prepared=0;
        while(host.goopCutStage==GoopCutStagePrepare && slices++<200) {
            host.GoopBaselineCutPrepareStep();
            int next=host.goopCutManagerIndex==0?host.goopCutManagerKeyIndex:count;
            if(next-prepared>128)throw new Exception("prepare slice exceeded 128 cells");
            prepared=next;
        }
        Check(prepared==count && slices==157 && host.goopCutStage==GoopCutStageEncode,"20k cells prepared in 128-cell slices");
        int room=int.MaxValue, previousX=0, previousY=0, chunks=0, occupied=0;
        bool ordered=true, contents=true, multiPart=false;
        while(host.goopCutStage==GoopCutStageEncode && chunks<200) {
            int first=host.goopCutDatagrams.Count;
            host.GoopBaselineCutEncodeStep();
            if(host.goopCutStage!=GoopCutStageEncode)break;
            chunks++;
            int parts=host.goopCutDatagrams.Count-first, slot=0;
            multiPart |= parts>1;
            for(int part=0;part<parts;part++) {
                GoopChunkWire chunk; List<GoopCellRecord> cells; GoopWireError error;
                if(!GoopWire.ValidateChunk(host.goopCutDatagrams[first+part],ProtocolRevision,3,1,out chunk,out cells,out error))
                    throw new Exception("encoded chunk: "+error);
                if(part==0) {
                    ordered &= room>chunk.roomId || (room==chunk.roomId && (chunk.chunkX>previousX ||
                        (chunk.chunkX==previousX && chunk.chunkY>previousY)));
                    room=chunk.roomId; previousX=chunk.chunkX; previousY=chunk.chunkY;
                }
                ordered &= room==(chunk.chunkX&3) && room==chunk.roomId && chunk.chunkX==previousX && chunk.chunkY==previousY
                    && chunk.partIndex==part && chunk.partCount==parts && chunk.revision==(GoopBaselinePinTag|host.goopCutSnapshotTick);
                foreach(var record in cells) {
                    int column=chunk.chunkX*16+slot%16, row=chunk.chunkY*16+slot/16;
                    slot++;
                    if((record.stateFlags&GoopCellFlags.EmptySlot)!=0)continue;
                    occupied++;
                    contents &= record.remainingLife==100+(row+50)*200+column+100;
                }
            }
            contents &= slot==256;
        }
        Check(ordered && chunks==112 && multiPart && host.goopCutStage==GoopCutStageFinalize,"ordered room and signed coordinates, bounded parts");
        Check(contents && occupied==count,"wire slots retain the original cells");
        var client=New(false);
        client.GoopDefinitionIndexFor(manager.goopDefinition);
        client.HandleGoopBaselineBegin(host.BuildGoopCutBegin());
        for(int index=host.goopCutDatagrams.Count-1;index>=0;index--)client.HandleGoopChunk(host.goopCutDatagrams[index]);
        client.HandleGoopBaselineEnd(GoopWire.BuildBaselineEnd(3,GoopWire.AggregateChunkHash(host.goopCutHashes),ProtocolRevision));
        int frames=0;
        while(client.goopChunkInboundQueue.Count>0 && frames++<host.goopCutDatagrams.Count) {
            int before=client.goopChunkInboundQueue.Count;
            client.TickGoopBaselineDrain();
            if(before-client.goopChunkInboundQueue.Count>6)throw new Exception("playing drain budget exceeded");
        }
        Check(frames>1 && client.clientGoopBaselinePhase==GoopBaselinePhaseCommitting && client.goopBaselineCommitChunks.Count==chunks
            && client.goopBaselineCommitDecodedCells==chunks*256 && client.sent.Count==0,"reversed wire cut drains before deferred End, no early receipt");
        StaticReferenceManager.AllGoops=null;
    }

    static void LostApplied() {
        var h=Burst(); var c=h.late; var t=h.baselineTransfers; var peer=h.FindPeerBySlot(2);
        var end=h.goopBaselineLastDatagrams[1]; uint hash=GoopWire.ReadBaselineEndAggregate(end);
        Check(h.goopLiveCoverage[2].debtThrough==1040 && h.goopLiveCoverage[1].debtThrough==0
            && h.goopLiveCoverage[3].debtThrough==0,"only slow slot owes missing prefix");
        h.HandleGoopBaselineApplied(GoopWire.BuildBaselineApplied(1,1,0,hash+1,ProtocolRevision),peer.handle);
        h.HandleGoopBaselineApplied(GoopWire.BuildBaselineApplied(1,2,0,hash,ProtocolRevision),peer.handle);
        h.HandleGoopBaselineApplied(c.sent[0],h.FindPeerBySlot(1).handle);
        BaselineTransferTracker.Transfer tr;
        Check(t.TryGet(2,out tr) && tr.Finished && !h.CanOpenBaselineTransfers(peer),"wrong sender/hash/floor");
        double progress=tr.lastProgressSeconds;
        Check(t.Peek(2,out tr,progress+.99)==BaselineTransferTracker.Verdict.Complete
            && t.Peek(2,out tr,progress+1)==BaselineTransferTracker.Verdict.Probe,"first deadline");
        var gov=h.workGovernor;
        Check(gov.TryBeginBulkTransfer(FrameWorkGovernor.BulkWindowBytes) && !t.PrepareCurrent(2,progress+1)
            && gov.PeerPendingBytes(2)==0 && tr.endProbes==0,"bulk cap rolls back staged peer bytes");
        gov.EndBulkTransfer(FrameWorkGovernor.BulkWindowBytes);
        int paused=(int)FrameWorkGovernor.PeerPendingPauseBytes+1;
        Check(gov.TryNotePeerPendingBytes(2,paused,progress+1) && !t.PrepareCurrent(2,progress+1)
            && gov.PeerPendingBytes(2)==paused && tr.endProbes==0,"peer cap defers probe");
        gov.ReleasePeerPendingBytes(2,paused);
        h.blocked=2; h.attempts=0; tr.nextProbeSeconds=0; h.Frame(); h.Frame();
        Check(h.attempts==1 && h.sent.Count==0 && tr.endProbes==1 && t.IsUnconfirmed(2)
            && h.workGovernor.BulkPendingBytes==0 && h.workGovernor.PeerPendingBytes(2)==0,"paced WouldBlock");
        h.blocked=0; tr.nextProbeSeconds=0; h.Frame();
        Check(h.sent.Count==1 && h.target.Equals(peer.handle) && Object.ReferenceEquals(h.sent[0],end)
            && tr.lastProgressSeconds==progress && tr.cursor==2 && t.Completed==3 && t.AcceptedDatagrams==6,
            "only original End to missing slot, no re-open or progress credit");
        Time.unscaledTime+=3;
        c.HandleGoopBaselineEnd(GoopWire.BuildBaselineEnd(2,hash,ProtocolRevision));
        c.HandleGoopBaselineEnd(GoopWire.BuildBaselineEnd(1,hash+1,ProtocolRevision));
        c.myFloor++; c.HandleGoopBaselineEnd(end); c.myFloor--;
        c.sessionEpoch++; c.HandleGoopBaselineEnd(end); c.sessionEpoch--;
        var old=c.manualPeer; c.manualPeer=new PeerHandle{id=42}; c.HandleGoopBaselineEnd(end); c.manualPeer=old;
        Check(c.sent.Count==1,"stale End identity");
        byte[] expectedReceipt=(byte[])c.sent[0].Clone();
        c.sent[0][6]^=1;
        c.HandleGoopBaselineEnd(h.sent[0]); c.HandleGoopBaselineEnd(end);
        Check(c.sent.Count==2 && !Object.ReferenceEquals(c.sent[0],c.sent[1])
            && System.Linq.Enumerable.SequenceEqual(expectedReceipt,c.sent[1]) && c.goopBaselineApplied==1
            && c.GoopCut()==Tail && c.clientGoopBaselineId==0,"repeat exact receipt, no reinstall/rewind");
        Check(t.PrepareCurrent(2,tr.nextProbeSeconds) && gov.BulkPendingBytes==end.Length+WorldEnvelopeSize,
            "late Applied while next probe is staged");
        h.HandleGoopBaselineApplied(c.sent[1],peer.handle);
        h.HandleGoopBaselineApplied(c.sent[1],peer.handle);
        Check(gov.PeerPendingBytes(2)==0 && gov.BulkPendingBytes==0 && gov.BulkTransfersStarted==gov.BulkTransfersDone,
            "late Applied releases staged bytes exactly once");
        h.TickGoop();
        Check(h.goopLiveCoverage[2].confirmed==BurstSize && h.goopLiveCoverage[2].debtThrough==0 && !h.goopLiveDebtPending
            && t.AppliedReports==3 && t.ActiveCount==0 && t.SnapshotBytes==0 && h.CanOpenBaselineTransfers(peer),
            "single retirement without waiting 30s");
        Console.WriteLine("burst={2} spill=1025 journal=1041 missingThrough=1040 live={0} retry=End/Applied retired={1}",h.live,t.AppliedReports,BurstSize);
    }
    static void QuietFloor() {
        var h=Burst(); var t=h.baselineTransfers; var c=h.late;
        BaselineTransferTracker.Transfer tr;
        t.TryGet(2,out tr);
        double since=tr.lastProgressSeconds;
        var end=tr.datagrams[1];
        byte[] snapshot=(byte[])c.sent[0].Clone();
        var handedOff=new HashSet<byte[]> { c.sent[0] };
        foreach(int seconds in new int[]{1,3,7,15,23}) {
            double due=since+seconds;
            Check(t.Peek(2,out tr,due-.01)==BaselineTransferTracker.Verdict.Complete
                && t.Peek(2,out tr,due)==BaselineTransferTracker.Verdict.Probe && t.PrepareCurrent(2,due)
                && h.workGovernor.PeerPendingBytes(2)==end.Length+WorldEnvelopeSize,"probe ledger");
            t.NoteEndProbe(tr,due);
            byte[] previous=c.sent[c.sent.Count-1];
            Array.Clear(previous,0,previous.Length);
            Time.unscaledTime=10+seconds; c.HandleGoopBaselineEnd(end); c.HandleGoopBaselineEnd(end);
            byte[] reply=c.sent[c.sent.Count-1];
            Check(handedOff.Add(reply) && previous[4]==0 && System.Linq.Enumerable.SequenceEqual(snapshot,reply),
                "each probe receives independent bytes from the applied snapshot");
        }
        Time.unscaledTime+=2; c.HandleGoopBaselineEnd(end);
        Check(c.sent.Count==6 && c.goopBaselineApplied==1 && tr.endProbes==5
            && !t.PrepareCurrent(2,since+30) && t.IsUnconfirmed(2) && tr.lastProgressSeconds==since,
            "bounded attempts, no credit for repeated loss");
        t.Expire(since+30); Check(t.IsUnconfirmed(2),"original timeout inclusive");
        t.Expire(since+30.01); h.TickGoop();
        Check(t.ExpiredRetires==1 && t.SnapshotBytes==0 && h.goopLiveCoverage[2].confirmed==0
            && h.goopHostRequests[2].freshCut && !h.goopHostRequests[1].hasBaseline && !h.goopHostRequests[3].hasBaseline,
            "idle debt survives expiry, targets missing slot only");
        h.ClearGoopState(); c.ClearGoopBaselineFloorState(); Time.unscaledTime+=2; c.HandleGoopBaselineEnd(end);
        Check(!h.goopLiveDebtPending && h.goopLiveCoverage[2].debtThrough==0 && !h.goopHostRequests[2].hasBaseline
            && c.goopBaselineAppliedReceipt==null && c.sent.Count==6,"floor clears both sides");
    }
    static void CutAndRefusal() {
        Time.unscaledTime=50;
        var h=New(true); var a=h.AddPeer(1); var b=h.AddPeer(2);
        h.Produce(BurstSize); h.TickGoop(); h.TickGoopBaselineCutImpl(true);
        Check(h.baselineTransfers.ActiveCount==0 && h.GoopBaselineCutHasPendingWork(),"cut before burst settled");
        Time.unscaledTime+=.25f;
        h.TickGoopBaselineCutImpl(true);
        var t=h.baselineTransfers;
        BaselineTransferTracker.Transfer x,y;
        t.TryGet(1,out x); t.TryGet(2,out y);
        Check(t.ActiveCount==2 && Object.ReferenceEquals(x.datagrams,y.datagrams)
            && !h.goopHostRequests[1].hasBaseline && !h.goopHostRequests[2].hasBaseline,"share one covering snapshot");
        h.FinishSending();
        uint hash=GoopWire.ReadBaselineEndAggregate(x.datagrams[1]);
        h.HandleGoopBaselineApplied(GoopWire.BuildBaselineRefused(x.transferId,1,hash,ProtocolRevision),a.handle);
        h.Drain(); h.TickGoop();
        Check(h.goopLiveCoverage[1].confirmed==0 && h.goopLiveCoverage[1].debtThrough==1040
            && !h.goopHostRequests[1].hasBaseline && t.RefusedReports==1,"refusal retains debt under throttle");
        Time.unscaledTime+=2; h.TickGoop();
        Check(h.goopHostRequests[1].freshCut && !h.goopHostRequests[2].hasBaseline,"retry after throttle");
        h.Produce(BurstSize); h.Drain();
        h.HandleGoopBaselineApplied(GoopWire.BuildBaselineApplied(y.transferId,1,0,hash,ProtocolRevision),b.handle);
        Check(h.goopLiveCoverage[2].confirmed==BurstSize && h.goopLiveCoverage[2].debtThrough>BurstSize,
            "late receipt cannot pay a newer spill");
        b.incarnationId=Guid.NewGuid(); h.TickGoop();
        Check(h.goopLiveCoverage[2].confirmed==0 && h.goopLiveCoverage[2].incarnation==b.incarnationId,
            "no credit from prior occupant");
    }
    static void Barriers() {
        for(int mode=0;mode<4;mode++) {
            var h=Burst(); var c=h.late; var end=h.goopBaselineLastDatagrams[1];
            if(mode==0)c.ClearPendingGoopBaselineRefusal(); // slot rebind hook
            if(mode==1)c.ResetGoopWireSession();
            if(mode==2)c.HandleGoopBaselineBegin(GoopWire.BuildBaselineBegin(2,0,0,c.GoopDefinitionTableFingerprint(),0,ProtocolRevision,Tail));
            if(mode==3)c.ClearGoopBaselineFloorState();
            Time.unscaledTime+=2; c.HandleGoopBaselineEnd(end);
            Check(c.goopBaselineAppliedReceipt==null && c.sent.Count==1,"stale receipt after rebind/session/replacement/floor");
            h.hostFloorCounter++; h.Frame();
            Check(h.baselineTransfers.ActiveCount==0 && h.baselineTransfers.SnapshotBytes==0 && h.sent.Count==0,
                "no probe across floors");
        }
    }
    struct WarmFrame {
        public int iteration, sent, batch, journal, probes, packets;
        public uint sequence, goodCut, lateCut;
        public int goodDepth, lateDepth;
        public long goodYields, lateYields, applied, produceBytes, tickBytes, frameBytes, replyBytes;
        public ulong debtThrough, live;
        public bool cachedEnd, unconfirmed, ordered;
        public void Print(string label) {
            Console.WriteLine("R12C {0} i={1} packets={2} seq={3} sent={4} cachedEnd={5} batch={6} journal={7} debtThrough={8} unconfirmed={9} End={10} Applied={11} ordered={12} live={13} good[cut={14} depth={15} yields={16}] late[cut={17} depth={18} yields={19}] produceBytes={20} tickBytes={21} frameBytes={22} replyBytes={23}",
                label,iteration,packets,sequence,sent,cachedEnd,batch,journal,debtThrough,unconfirmed,probes,applied,ordered,live,
                goodCut,goodDepth,goodYields,lateCut,lateDepth,lateYields,produceBytes,tickBytes,frameBytes,replyBytes);
        }
    }
    static long Warm() {
        const int N=8192;
        var h=Burst(); var c=h.late; var t=h.baselineTransfers;
        BaselineTransferTracker.Transfer tr; t.TryGet(2,out tr);
        var end=tr.datagrams[1];
        h.traceLive=h.good.goopDrainCollect=c.goopDrainCollect=true;
        WarmFrame frame=new WarmFrame(), firstBad=new WarmFrame(), firstAllocation=new WarmFrame();
        bool ok=true, allocated=false;
        long start=0, produceBytes=0, tickBytes=0, frameBytes=0, replyBytes=0;
        for(int i=-1024;i<N;i++) {
            long before=GC.GetAllocatedBytesForCurrentThread();
            if(i==0)start=before;
            frame.iteration=h.iteration=i;
            Time.unscaledTime+=1f/60f;
            h.Produce(28);
            long produced=GC.GetAllocatedBytesForCurrentThread();
            h.TickGoop();
            long ticked=GC.GetAllocatedBytesForCurrentThread();
            if(i>=0 && i%1500==0)tr.nextProbeSeconds=0; // make probes due without sleeping
            h.Frame();
            frame.produceBytes=produced-before; frame.tickBytes=ticked-produced;
            frame.frameBytes=GC.GetAllocatedBytesForCurrentThread()-ticked;
            frame.sent=h.sent.Count; frame.cachedEnd=true; frame.replyBytes=0;
            if(frame.sent!=0) {
                frame.cachedEnd=frame.sent==1 && Object.ReferenceEquals(h.sent[0],end);
                long beforeReply=GC.GetAllocatedBytesForCurrentThread();
                c.HandleGoopBaselineEnd(end);
                frame.replyBytes=GC.GetAllocatedBytesForCurrentThread()-beforeReply;
                h.sent.Clear(); c.sent.Clear();
            }
            frame.packets=h.packets; frame.sequence=h.currentPacket.sequence;
            frame.batch=h.goopBatch.Count; frame.journal=h.goopJournal.Count;
            frame.debtThrough=h.goopLiveCoverage[2].debtThrough;
            frame.goodCut=h.good.GoopCut(); frame.lateCut=c.GoopCut();
            frame.goodDepth=h.good.pendingGoopOps.Count; frame.lateDepth=c.pendingGoopOps.Count;
            frame.goodYields=h.good.goopDrainYields; frame.lateYields=c.goopDrainYields;
            frame.unconfirmed=t.IsUnconfirmed(2); frame.probes=tr.endProbes; frame.applied=c.goopBaselineAppliedReports;
            frame.ordered=h.ordered; frame.live=h.live;
            bool valid=frame.cachedEnd && frame.batch==0 && frame.journal<=JournalLimit+64 && frame.debtThrough==1040
                && frame.goodCut==frame.live && frame.lateCut==frame.live && frame.unconfirmed;
            if(ok && !valid)firstBad=frame;
            ok &= valid;
            if(i>=0) {
                produceBytes+=frame.produceBytes; tickBytes+=frame.tickBytes;
                frameBytes+=frame.frameBytes; replyBytes+=frame.replyBytes;
                if(!allocated && GC.GetAllocatedBytesForCurrentThread()!=start) { firstAllocation=frame; allocated=true; }
            }
        }
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        h.firstLag.Print("first lag"); h.firstReceiveAllocation.Print("first receive allocation");
        if(!ok)firstBad.Print("first invalid");
        if(allocated)firstAllocation.Print("first allocation");
        frame.Print("final");
        Console.WriteLine("End retries={0} clientReplyBytes={1} otherBytes={2}",tr.endProbes,replyBytes,bytes-replyBytes);
        Console.WriteLine("R12C measured produceBytes={0} tickBytes={1} (includes good[handle={2} drain={3}] late[handle={4} drain={5}]) frameBytes={6} remainingBytes={7}",
            produceBytes,tickBytes,h.good.handleBytes,h.good.drainBytes,c.handleBytes,c.drainBytes,frameBytes,bytes-produceBytes-tickBytes-frameBytes-replyBytes);
        Check(ok,"active debt, live send/receive and cached End identity");
        Check(tr.endProbes==5,"five End probes");
        Check(c.goopBaselineAppliedReports==6,"six Applied reports");
        Check(h.ordered,"ordered live operations");
        Check(h.live==Tail+(N+1024UL)*28UL,"complete live tail");
        Check(bytes==0,"warm allocations");
        return bytes;
    }
#endif
    public static int Main() {
#if CONTROL
        Check(ProtocolRevision==255 && WireProtocol.CompatibilityRevision==402,"pinned 2f293803 wire");
        var h=Burst();
        Console.WriteLine("2f293803 dropped Applied: lastLive={0} cursor={1} coveredClient={2}",h.live,h.goopDeferredLiveFrom,h.good.GoopCut());
        return failures==2 && h.live==1024 && h.goopDeferredLiveFrom==1025 && h.good.GoopCut()==1600 ? 0:1;
#else
        Check(ProtocolRevision==255,"current wire");
        foreach (int size in new int[] { 548, 561, 593, JournalLimit }) {
            Time.unscaledTime=10f;
            var burst=New(true); burst.AddPeer(1); burst.good=New(false);
            burst.Produce(size); burst.Drain();
            Check(burst.ordered && burst.live==(ulong)size && burst.good.GoopCut()==(ulong)size
                && !burst.GoopBaselineCutHasPendingWork() && burst.goopBaselineLastDatagrams.Count==0,"incremental burst "+size);
        }
        AssemblyProgress(); AssemblyFloor(); EncodedCut(); LostApplied(); QuietFloor(); CutAndRefusal(); Barriers();
        long bytes=Warm();
        Console.WriteLine("R12C checks={0} failures={1} warm=8192 allocatedBytes={2} wire={3} compat={4} nativeUnityExecution=false network=false",
            checks,failures,bytes,ProtocolRevision,WireProtocol.CompatibilityRevision);
        return failures==0?0:1;
#endif
    }
'@

$src=Join-Path $repo 'src'
if (!$BeforeR12C) {
    # Update only fixture setup and observations; the historical negative still gets its original fields.
    $fixture = $fixture.Replace('c.goopBaselineAppliedReceipt==null','!c.baselineReceipts.LastApplied.HasValue').Replace('using System;', 'using System; using EtgMultiplayerGoopState = EtgMultiplayer.EtgMultiplayerPlugin; using GoopDefinitionCatalog = EtgMultiplayer.EtgMultiplayerPlugin.GoopDefinitionCatalog;').
        Replace('struct GoopTransformTiming {','internal struct GoopTransformTiming {').
        Replace('struct GoopTransformWrite {','internal struct GoopTransformWrite {').
        Replace('hostFloorCounter=1,sessionEpoch=1;', 'hostFloorCounter=1; uint sessionEpoch=1;').
        Replace('q.applyingNetworkGoop=true;', 'q.Capture.EnterReplay();').
        Replace('c.goopApplyingCreation=c.applyingNetworkGoop=true;', 'c.Causality.Creating=true; c.Capture.EnterReplay();').
        Replace('p.goopRestoredBurnId=1;', 'p.Capture.RestoreBurns(1);').
        Replace('c.goopApplyingFriendly=ops[i].friendlySource;', 'c.friendlyGoopReplayGuard.EnterOp(ops[i].friendlySource);').
        Replace('c.goopApplyingFriendly=false;', 'c.friendlyGoopReplayGuard.EnterOp(false);').
        Replace('c.goopRepairNextAt=0;', 'c.Repair.ScheduleReplay(-GoopReplayRequestSeconds);').
        Replace('.appliedGoopOpPrefix', '.Capture.AppliedGoopOpPrefix').
        Replace('.goopDefinitionTableNeed', '.Capture.DefinitionTableNeed').
        Replace('.goopPrimitiveChanged', '.Capture.PrimitiveChanged').
        Replace('.goopRepairPending', '.Repair.Pending')
}
# Compile only the real members reached by this replay fixture. The state projection
# aliases goopState to this instance, so commands and observed properties share storage.
function Add-R8Owner($part,$owner,$field,[string]$uses = '',[switch]$Nested,$HostPart) {
    $candidates = if ($PSBoundParameters.ContainsKey('HostPart')) {
        # This file holds multiple namespace types. Use the same plugin partial as the forwarders.
        if (!$Nested -or @($HostPart).Count -ne 1 -or $HostPart.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or
            $HostPart.Parent.Name.ToString() -cne 'EtgMultiplayer') { throw "Missing or ambiguous plugin partial: $part" }
        $HostPart.Members
    } else { Get-H2GoopUnitMembers $byLeaf "Goop$part" -NamespaceTypes:(!$Nested) }
    $nodes = @($candidates | Where-Object { $_.Identifier.ValueText -ceq $owner })
    if ($nodes.Count -ne 1) { throw "Missing or ambiguous owner $owner" }
    $seed = $fixture + [Environment]::NewLine + ($selected -join [Environment]::NewLine) + [Environment]::NewLine + $uses
    $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    if ($Nested) { [void]$names.Add($owner) } # Keep the port constructor and its owner field.
    foreach ($m in [regex]::Matches($seed,('(?i:\b'+$field+')\.(\w+)'))) { [void]$names.Add($m.Groups[1].Value) }
    $kept = [Collections.Generic.HashSet[int]]::new()
    do {
        $changed = $false
        foreach ($node in $nodes[0].Members) {
            $ids = if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $node.Declaration.Variables.Identifier.ValueText
            } else { $node.Identifier.ValueText }
            if (@($ids | Where-Object { $names.Contains($_) }).Count -and $kept.Add($node.SpanStart)) {
                foreach ($token in $node.DescendantTokens()) { [void]$names.Add($token.ValueText) }
                $changed = $true
            }
        }
    } while ($changed)
    if (!$kept.Count) { throw "Empty $owner projection" }
    $projection = $nodes[0].WithMembers([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::List[Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax](
        [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax[]]@($nodes[0].Members | Where-Object { $kept.Contains($_.SpanStart) })))
    if ($Nested) { return $projection.ToString() }
    $imports = ($nodes[0].Parent.Parent.Usings | ForEach-Object ToString) -join [Environment]::NewLine
    "namespace EtgMultiplayer {`n$imports`n$($projection.ToString())`n}"
}

foreach ($name in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$name.dll")
}
$cs5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$selected = [Collections.Generic.List[string]]::new()
$fields = [Collections.Generic.List[object]]::new()
$found = @{}
$parts = @('Goop','GoopBaseline','GoopFriendly','GoopNativeAdapter','GoopCausality')
if ($BeforeR12C) { $parts += 'Identity','Mod' }
if (!$BeforeR12C) {
    # Begin/AcceptWireSession belong to the wider R9 fixture, not an R12C entry point.
    # ResetGoopWireSession remains under test in Barriers().
    $members = @($members | Where-Object { $_ -cnotin 'BeginWireSession','AcceptWireSession' }) + 'FriendlyGoopReplayGuardCore'
    # Only plugin fragments here; the catalog and recovery flow have their own namespace types.
    $parts += 'GoopCaptureHooks','GoopReplayApply','GunGoopIntent'
    $members += 'GunGoopWindow','CreateWatermarkPacket','PublishWatermark','DescribeGoopBaselineAssembly'
    $pump = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Source 'ModReceivePump')),$cs5).GetRoot()
    $peak = @($pump.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ReceivePumpBacklogPeakCore' })
    $peakOwner = @($pump.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains 'receivePumpBacklogPeakCore' })
    if ($peak.Count -ne 1 -or $peakOwner.Count -ne 1) { throw 'Missing receive peak state/owner' }
    $selected.Add($peak[0].ToString())
    $selected.Add($peakOwner[0].ToString())
    $fixture = $fixture.Replace('public partial class EtgMultiplayerPlugin {','public partial class EtgMultiplayerPlugin : GoopRepairWatermarkCore.IPublisher {').
        Replace('goopDeferredLiveFrom','Capture.DeferredLiveFrom').Replace('goopLiveDebtPending','Capture.LiveDebtPending')
    $catalogNames = 'Fingerprint','IndexFor','ByIndex','BuildTable','AcceptTable','MixBits','ActiveCustomGoops','MixGoopString','MixGoopDefinition','MixGoopEffect','GoopFingerprintMixer','GoopFloatBits'
    $catalogType = @(Get-H2GoopUnitMembers $byLeaf GoopDefinitionsSync -NamespaceTypes | Where-Object { $_.Identifier.ValueText -ceq 'GoopDefinitionCatalog' })
    if ($catalogType.Count -ne 1) { throw 'Expected the current standalone GoopDefinitionCatalog' }
    $catalogBody = foreach ($name in $catalogNames) {
        $node = @($catalogType[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
        if ($node.Count -ne 1) { throw "Missing or ambiguous GoopDefinitionCatalog.$name" }
        $node[0].ToString() -creplace '^private static CompatCustomGoopRegistry ActiveCustomGoops','internal static CompatCustomGoopRegistry ActiveCustomGoops'
    }
    # Nest the unmodified algorithm in the flattened state fixture; only lift
    # the private registry selector so the existing test setup uses it too.
    $selected.Add('internal static class GoopDefinitionCatalog {' + ($catalogBody -join [char]10) + '}')
    $selected.Add('CompatCustomGoopRegistry ActiveCustomGoops() { return GoopDefinitionCatalog.ActiveCustomGoops(goopState); }')
    $fixture = $fixture.Replace('GoopDefinition ResolveGoopDefinition(', 'static GoopDefinition ResolveGoopDefinition(').Replace('GoopDefinitionKey VerifyGoopDefinitionForFrame(', 'static GoopDefinitionKey VerifyGoopDefinitionForFrame(')
    $members = @($members | Where-Object { $_ -cnotin 'ActiveCustomGoops','MixGoopString','MixGoopDefinition','MixGoopEffect','GoopFingerprintMixer','GoopFloatBits' }) +
        'NoteCatalogDefinitionNeed','LogGoopCatalog','CanCaptureGoopCell','ShouldObserveGoopPosition','TryReadGoopCaptureRefresh','SetGoopCaptureCellOwner'
}
foreach ($part in $parts) {
    $path = $byLeaf.get_Item("EtgMultiplayer$part.cs")
    Plain $path
    $text = if ($BeforeR12C) { Before $part }
        # Current Goop source segments are read independently.
        else { [IO.File]::ReadAllText($path) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$cs5)
    foreach ($err in $tree.GetDiagnostics()) { if ($err.Severity -eq 'Error') { throw "$part $err" } }
    $plugin = $tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    if (!$BeforeR12C -and $part -ceq 'GoopCausality') { $journalHost = @($plugin) }
    foreach ($node in $plugin.Members) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            if ($part -notin 'Identity','Mod') { $fields.Add($node) }
        } elseif ($node.Identifier.ValueText -cin $members) {
            $found[$node.Identifier.ValueText]=$true
            $selected.Add($node.ToString())
        }
    }
}
$recovery = ''
if (!$BeforeR12C) {
    $selected.Add((Get-GoopCausalityProjection $src))
    # W17: execute the journal methods reached by the real forwarders with their actual per-instance port.
    $journal = Add-R8Owner LiveJournal GoopLiveJournalPolicy GoopLiveJournalPolicy
    $selected.Add((Add-R8Owner Causality GoopLiveJournalPort Port $journal -Nested -HostPart $journalHost))
    # W16: real host forwarders call the namespace-level flow through the nested per-instance port.
    $recovery = Add-R8Owner Recovery GoopRecoveryFlow GoopRecoveryFlow
    $selected.Add((Add-R8Owner ReplayApply GoopRecoveryPort Port $recovery -Nested))
    $stateReads = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    [void]$stateReads.Add('goopPrimitiveBurnEvidence') # also accessed by the standalone capture core
    foreach ($m in [regex]::Matches($recovery,'\bport\.State\.(\w+)')) { [void]$stateReads.Add($m.Groups[1].Value) }
    foreach ($m in [regex]::Matches($journal,'\bgoopState\.(\w+)')) { [void]$stateReads.Add($m.Groups[1].Value) }
}
foreach ($name in $members) { if (!$found[$name]) { throw "Missing product member: $name" } }
$refs = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($token in [regex]::Matches(($fixture + ($selected -join ' ')),'\b[A-Za-z_]\w*\b')) { [void]$refs.Add($token.Value) }
[void]$refs.Add('GoopHostRequestSlots')
if (!$BeforeR12C) {
    Add-V8GoopProjection $byLeaf $selected $fields $refs
    foreach ($node in Get-V8GoopMembers $byLeaf State) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) { $selected.Add($node.ToString()) }
    }
    $signature = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($byLeaf.get_Item('EtgMultiplayerRepairSignatureCore.cs')),$cs5)
    foreach ($node in $signature.GetRoot().Members[0].Members[0].Members) { $selected.Add($node.ToString()) }
    $capture = Add-R8Owner CaptureReplayCore GoopCaptureReplayCore Capture ($recovery + [Environment]::NewLine + $journal)
    foreach ($token in [regex]::Matches((($selected -join ' ') + ' ' + $capture + ' ' + $recovery + ' ' + $journal),'\b[A-Za-z_]\w*\b')) { [void]$refs.Add($token.Value) }
    [void]$refs.Remove('goopState')
}
foreach ($field in $fields) {
    foreach ($name in $field.Declaration.Variables.Identifier.ValueText) {
        if ($refs.Contains($name)) {
            # Keep production accessibility for state members consumed by a standalone owner.
            $decl = $field.ToString()
            if ($BeforeR12C -or !$stateReads.Overlaps([string[]]$field.Declaration.Variables.Identifier.ValueText)) { $decl = $decl -creplace '^internal ', 'private ' }
            $selected.Add($decl)
            break
        }
    }
}
if (!$BeforeR12C) {
    $units = @('Protocol','Transport','TransportPolicy','ReliableStream','WorkScheduler','GoopWire','CompatCustomGoop','BaselineTransfer','GoopReplayTimingRules','GoopBaselineReceiptCore','GoopRepairWatermarkCore' | ForEach-Object { Source $_ })
    Invoke-H2Fixture R12C ($fixture + [Environment]::NewLine + ($selected -join [Environment]::NewLine) + " } }`n" + $capture + [Environment]::NewLine + $recovery + [Environment]::NewLine + $journal) $units
    return
}
# Use a single pinned product for the negative; do not mix modern transfer, wire or scheduler units into it.
$dir = Join-Path ([IO.Path]::GetTempPath()) ('.r12c-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $dir -ErrorAction Stop
$oldUnits = [Collections.Generic.List[string]]::new()
try {
    Plain $dir
    foreach ($part in 'Protocol','Transport','TransportPolicy','ReliableStream','WorkScheduler','GoopWire','CompatCustomGoop','BaselineTransfer') {
        $unit = Join-Path $dir "EtgMultiplayer$part.cs"
        $oldUnits.Add($unit)
        [IO.File]::WriteAllText($unit,(Before $part))
    }
    Invoke-H2Fixture R12CControl ("#define CONTROL" + [Environment]::NewLine + $fixture + [Environment]::NewLine + ($selected -join [Environment]::NewLine) + ' } }') $oldUnits.ToArray()
} finally {
    Plain $dir
    foreach ($unit in $oldUnits) { if ([IO.File]::Exists($unit)) { Plain $unit; [IO.File]::Delete($unit) } }
    [IO.Directory]::Delete($dir,$false)
}
