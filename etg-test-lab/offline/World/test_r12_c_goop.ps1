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
    $lines = git --no-optional-locks -C $repo show "2f293803:src/EtgMultiplayer$part.cs"
    if ($LASTEXITCODE) { throw "Missing 2f293803 $part" }
    $lines -join [Environment]::NewLine
}
# Import only literal fixture data, not the PowerShell drivers or generated source.
function Literals($file) {
    $path = Join-Path $PSScriptRoot $file
    Plain $path
    $tokens = $errors = $null
    [void][Management.Automation.Language.Parser]::ParseFile($path,[ref]$tokens,[ref]$errors)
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
    int blocked, attempts, packets;
    SendResult SendFixture(byte[] packet, PeerHandle h) {
        target=h; attempts++;
        if(h.id==blocked) return SendResult.WouldBlock;
        sent.Add(packet); return SendResult.Sent;
    }
    EtgMultiplayerPlugin good, late;
    readonly List<GoopOpWire> decoded=new List<GoopOpWire>();
    ulong live;
    bool ordered=true;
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
        if(good!=null) { good.HandleGoopOps(bytes); good.DrainReceivedGoopOps(); }
        if(late!=null) { late.HandleGoopOps(bytes); late.DrainReceivedGoopOps(); }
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
            capped &= packets-n<=4 && goopBatch.Count<=1024 && goopJournal.Count<=576;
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
        Time.unscaledTime=10;
        var h=New(true); var a=h.AddPeer(1); h.AddPeer(2); var d=h.AddPeer(3);
        h.Produce(1600);
        Check(h.goopCutStage==GoopCutStageIdle && h.goopBatch.Count==1024 && h.goopDeferredLiveFrom==1025
            && h.goopJournal[0].opId==1041,"exact R9A spill");
        h.SendGoopBaseline(null);
        var block=h.goopBaselineLastDatagrams;
        Check(block.Count==2 && GoopWire.ReadUInt64(block[0],28)==1600,"cut includes burst");
        h.FinishSending();
        Check(h.sent.Count==6 && h.baselineTransfers.Completed==3,"three transfers finished");
        h.good=New(false); h.late=New(false);
        h.HandleGoopBaselineApplied(h.good.Install(block),a.handle);
        h.late.Install(block); // lose Applied from slot 2
        h.HandleGoopBaselineApplied(New(false).Install(block),d.handle);
        h.sent.Clear();
        h.Drain();
        h.Produce(28); h.TickGoop();
        Check(h.ordered && h.live==1628 && h.good.GoopCut()==1628 && h.late.GoopCut()==1628,
            "covered neighbors stalled after dropped Applied");
        Check(h.goopLiveCoverage[1].confirmed==1600 && h.goopLiveCoverage[2].confirmed==0
            && h.goopLiveCoverage[3].confirmed==1600 && h.baselineTransfers.IsUnconfirmed(2),
            "no credit inferred from handoff or live traffic");
        return h;
    }
#if !CONTROL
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
        c.HandleGoopBaselineEnd(h.sent[0]); c.HandleGoopBaselineEnd(end);
        Check(c.sent.Count==2 && Object.ReferenceEquals(c.sent[0],c.sent[1]) && c.goopBaselineApplied==1
            && c.GoopCut()==1628 && c.clientGoopBaselineId==0,"repeat exact receipt, no reinstall/rewind");
        Check(t.PrepareCurrent(2,tr.nextProbeSeconds) && gov.BulkPendingBytes==end.Length+WorldEnvelopeSize,
            "late Applied while next probe is staged");
        h.HandleGoopBaselineApplied(c.sent[1],peer.handle);
        h.HandleGoopBaselineApplied(c.sent[1],peer.handle);
        Check(gov.PeerPendingBytes(2)==0 && gov.BulkPendingBytes==0 && gov.BulkTransfersStarted==gov.BulkTransfersDone,
            "late Applied releases staged bytes exactly once");
        h.TickGoop();
        Check(h.goopLiveCoverage[2].confirmed==1600 && h.goopLiveCoverage[2].debtThrough==0 && !h.goopLiveDebtPending
            && t.AppliedReports==3 && t.ActiveCount==0 && t.SnapshotBytes==0 && h.CanOpenBaselineTransfers(peer),
            "single retirement without waiting 30s");
        Console.WriteLine("burst=1600 spill=1025 journal=1041 missingThrough=1040 live={0} retry=End/Applied retired={1}",h.live,t.AppliedReports);
    }
    static void QuietFloor() {
        var h=Burst(); var t=h.baselineTransfers; var c=h.late;
        BaselineTransferTracker.Transfer tr;
        t.TryGet(2,out tr);
        double since=tr.lastProgressSeconds;
        var end=tr.datagrams[1];
        foreach(int seconds in new int[]{1,3,7,15,23}) {
            double due=since+seconds;
            Check(t.Peek(2,out tr,due-.01)==BaselineTransferTracker.Verdict.Complete
                && t.Peek(2,out tr,due)==BaselineTransferTracker.Verdict.Probe && t.PrepareCurrent(2,due)
                && h.workGovernor.PeerPendingBytes(2)==end.Length+WorldEnvelopeSize,"probe ledger");
            t.NoteEndProbe(tr,due);
            Time.unscaledTime=10+seconds; c.HandleGoopBaselineEnd(end); c.HandleGoopBaselineEnd(end);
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
        h.Produce(1600); h.TickGoop(); h.TickGoopBaselineCutImpl(true);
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
        h.Produce(1600); h.Drain();
        h.HandleGoopBaselineApplied(GoopWire.BuildBaselineApplied(y.transferId,1,0,hash,ProtocolRevision),b.handle);
        Check(h.goopLiveCoverage[2].confirmed==1600 && h.goopLiveCoverage[2].debtThrough>1600,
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
            if(mode==2)c.HandleGoopBaselineBegin(GoopWire.BuildBaselineBegin(2,0,0,c.GoopDefinitionTableFingerprint(),0,ProtocolRevision,1628));
            if(mode==3)c.ClearGoopBaselineFloorState();
            Time.unscaledTime+=2; c.HandleGoopBaselineEnd(end);
            Check(c.goopBaselineAppliedReceipt==null && c.sent.Count==1,"stale receipt after rebind/session/replacement/floor");
            h.hostFloorCounter++; h.Frame();
            Check(h.baselineTransfers.ActiveCount==0 && h.baselineTransfers.SnapshotBytes==0 && h.sent.Count==0,
                "no probe across floors");
        }
    }
    static long Warm() {
        const int N=8192;
        var h=Burst(); var c=h.late; var t=h.baselineTransfers;
        BaselineTransferTracker.Transfer tr; t.TryGet(2,out tr);
        var end=tr.datagrams[1];
        bool ok=true; long start=0;
        for(int i=-1024;i<N;i++) {
            if(i==0)start=GC.GetAllocatedBytesForCurrentThread();
            Time.unscaledTime+=1f/60f;
            h.Produce(28); h.TickGoop();
            if(i>=0 && i%1500==0)tr.nextProbeSeconds=0; // make probes due without sleeping
            h.Frame();
            if(h.sent.Count!=0) {
                ok &= h.sent.Count==1 && Object.ReferenceEquals(h.sent[0],end);
                c.HandleGoopBaselineEnd(end); h.sent.Clear(); c.sent.Clear();
            }
            ok &= h.goopBatch.Count==0 && h.goopJournal.Count<=576 && h.goopLiveCoverage[2].debtThrough==1040
                && h.good.GoopCut()==h.live && h.late.GoopCut()==h.live && t.IsUnconfirmed(2);
        }
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(ok && tr.endProbes==5 && c.goopBaselineAppliedReports==6 && h.ordered && h.live==1628UL+(N+1024UL)*28UL,
            "active debt, live send/receive, five End probes and cached replies");
        Check(bytes==0,"warm allocations");
        return bytes;
    }
#endif
    public static int Main() {
        Check(ProtocolRevision==255 && WireProtocol.CompatibilityRevision==403,"wire unchanged");
#if CONTROL
        var h=Burst();
        Console.WriteLine("2f293803 dropped Applied: lastLive={0} cursor={1} coveredClient={2}",h.live,h.goopDeferredLiveFrom,h.good.GoopCut());
        return failures==2 && h.live==1024 && h.goopDeferredLiveFrom==1025 && h.good.GoopCut()==1600 ? 0:1;
#else
        LostApplied(); QuietFloor(); CutAndRefusal(); Barriers();
        long bytes=Warm();
        Console.WriteLine("R12C checks={0} failures={1} warm=8192 allocatedBytes={2} wire={3} compat={4} nativeUnityExecution=false network=false",
            checks,failures,bytes,ProtocolRevision,WireProtocol.CompatibilityRevision);
        return failures==0?0:1;
#endif
    }
'@

foreach ($name in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$name.dll")
}
$cs5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$selected = [Collections.Generic.List[string]]::new()
$fields = [Collections.Generic.List[object]]::new()
$found = @{}
foreach ($part in 'Goop','GoopBaseline','GoopFriendly','GoopNativeAdapter','GoopCausality','Identity','Mod') {
    $code = if ($BeforeR12C -and $part -in 'Goop','GoopBaseline','GoopNativeAdapter','GoopCausality') { Before $part }
        elseif ($part -eq 'Goop') { & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain Goop }
        else { [IO.File]::ReadAllText((Source $part)) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code,$cs5)
    foreach ($err in $tree.GetDiagnostics()) { if ($err.Severity -eq 'Error') { throw "$part $err" } }
    $plugin = $tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    foreach ($node in $plugin.Members) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            if ($part -notin 'Mod','Identity') { $fields.Add($node) }
        } elseif ($node.Identifier.ValueText -cin $members) {
            $found[$node.Identifier.ValueText]=$true
            $selected.Add($node.ToString())
        }
    }
}
if (!$BeforeR12C) {
    $defs = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Source 'GoopDefinitionsSync')),$cs5).GetRoot()
    $leaf = @($defs.Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'GoopDefinitionCatalog' })
    if ($leaf.Count -ne 1 -or $defs.ContainsDiagnostics) { throw 'Missing definition helper owner' }
    foreach ($node in $leaf[0].Members) {
        if ($node.Identifier.ValueText -cin $members -and !$found[$node.Identifier.ValueText]) {
            $found[$node.Identifier.ValueText]=$true
            $selected.Add($node.ToString())
        }
    }
    $selected.Add((Get-GoopCausalityProjection (Join-Path $repo 'src')))
}
foreach ($name in $members) { if ($name -and !$found[$name]) { throw "Missing product member: $name" } }
$refs = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($token in [regex]::Matches(($fixture + ($selected -join ' ')),'\b[A-Za-z_]\w*\b')) { [void]$refs.Add($token.Value) }
[void]$refs.Add('GoopHostRequestSlots')
if (!$BeforeR12C) { Add-V8GoopProjection $byLeaf $selected $fields $refs }
foreach ($field in $fields) {
    foreach ($name in $field.Declaration.Variables.Identifier.ValueText) {
        if ($refs.Contains($name)) { $selected.Add(($field.ToString() -creplace '^internal ', 'private ')); break }
    }
}
$units = @('Protocol','Transport','TransportPolicy','ReliableStream','WorkScheduler','GoopWire','CompatCustomGoop' |
    ForEach-Object { Source $_ })
if (!$BeforeR12C) { $units += Source GoopReplayTimingRules }
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (!$BeforeR12C) {
    $units += Source BaselineTransfer
    Invoke-H2Fixture R12C ($fixture + [Environment]::NewLine + ($selected -join [Environment]::NewLine) + ' } }') $units
    return
}
$dir = Join-Path ([IO.Path]::GetTempPath()) ('.r12c-' + [Guid]::NewGuid().ToString('N'))
$inputFile = Join-Path $dir 'Fixture.cs'
$exe = Join-Path $dir 'Fixture.exe'
$old = Join-Path $dir 'BeforeTracker.cs'
$prevTemp,$prevTmp = $env:TEMP,$env:TMP
$null = New-Item -ItemType Directory -Path $dir -ErrorAction Stop
try {
    Plain $dir
    $env:TEMP=$env:TMP=$dir
    if ($BeforeR12C) {
        [IO.File]::WriteAllText($old,(Before BaselineTransfer))
        $units += $old,'/define:CONTROL'
    } else { $units += Source BaselineTransfer }
    [IO.File]::WriteAllText($inputFile,($fixture + [Environment]::NewLine + ($selected -join [Environment]::NewLine) + ' } }'))
    & "$fw\csc.exe" /nologo /noconfig /codepage:65001 /utf8output /langversion:5 /target:exe /optimize+ /nowarn:649,169,414 "/out:$exe" "/r:$fw\System.dll" "/r:$fw\System.Core.dll" $inputFile @units
    if ($LASTEXITCODE) { throw "R12C compilation exit $LASTEXITCODE" }
    Plain $exe
    & $exe
    if ($LASTEXITCODE) { throw "R12C regression exit $LASTEXITCODE" }
} finally {
    $env:TEMP,$env:TMP=$prevTemp,$prevTmp
    Plain $dir
    foreach ($p in $inputFile,$exe,$old) {
        if ([IO.File]::Exists($p)) { Plain $p; [IO.File]::Delete($p) }
    }
    [IO.Directory]::Delete($dir,$false)
}
