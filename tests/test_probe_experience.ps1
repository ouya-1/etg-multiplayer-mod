param([switch]$CombatPartsOnly)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$evidence = Join-Path $project ('build\probe-experience-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $evidence
$source = Join-Path $PSScriptRoot 'analyze_probe_experience.ps1'
$frozen = Join-Path $evidence 'analyze_probe_experience.ps1'
Copy-Item -LiteralPath $source -Destination $frozen
$runner = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$checks = 0
function Check([bool]$Condition, [string]$Label) {
    if (-not $Condition) { throw "FAIL $Label" }
    $script:checks++
}
function New-Run([string]$Name, [bool]$Isolation = $false, [int]$Launched = 2,
    [Nullable[bool]]$PerfCounters = $null, [string]$GraphicsBackend = '') {
    $dir = Join-Path $evidence $Name
    $null = New-Item -ItemType Directory -Path $dir
    [ordered]@{status='FAIL'; failure='preserved fixture failure'; productHash='frozen-fixture'
        roles=@('A','B'); launched=$Launched; isolationOnly=$Isolation; relayRoot=''
        fullRun=$true; combatResponse=$true; remotePoseClock='source'
        graphicsThreading='default'; screenshotCapture='window'; cameraView='room'
        graphicsBackend=$GraphicsBackend
        perfCounters=$PerfCounters; faultCheckCompleted=$true} |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $dir 'result.json') -Encoding utf8
    return $dir
}
function Analyze([string]$Script, [string]$Run, [string]$Name) {
    $out = Join-Path $Run $Name
    & $Script -Run $Run -OutputDirectory $out | Out-Null
    return Get-Content -LiteralPath (Join-Path $out 'summary.json') -Raw | ConvertFrom-Json
}
$run = New-Run 'fixture'
$a = Join-Path $run 'A'
$null = New-Item -ItemType Directory -Path (Join-Path $a 'BepInEx')
@'
1.0 WAIT native floor 1
1.5 READY native floor 1
1.6 COMBAT-ROOM fixture
2.1 COMBAT-RESPONSE fixture
'@ | Set-Content -LiteralPath (Join-Path $a 'realplay.log') -Encoding utf8
@(
    "seconds`tframe`tdeltaMs`tloading"
    "1.0`t1`t1000`tFalse"
    "1.1`t2`t500`tTrue"
    "1.6`t3`t60`tFalse"
    "1.7`t4`t200`tTrue"
    "1.8`t5`t70`tFalse"
    "1.9`t6`t20`tFalse"
    "2.0`t7`t16`tFalse"
    "2.1`t8`t10`tFalse"
    "2.2`t9`tNaN`tFalse"
    "1.0`t9`t10`tFalse"
    "2.3`t10`t80`tFalse"
    "2.4`t10`t90`tFalse"
    "2.4`t11`t0`tFalse"
) | Set-Content -LiteralPath (Join-Path $a 'frame-times.tsv') -Encoding utf8
'13' | Set-Content -LiteralPath (Join-Path $a 'frame-heartbeat.txt') -Encoding utf8
@'
LINK tag=A link=Connecting peers=0 rtt=-1 rxMs=-1
LINK tag=A link=Connected peers=1 rtt=20 rxMs=10 sent=3 dec=2
PROFILE window=10 frames=500 kernelPendingBytesMax=120 pumpOverflow=0 pumpHardStop=2
PROFILE   phases: combat=20ms session=3ms
PROFILE   combat-part=core n=100 total=12.500ms max=4.750ms peakFrame=51
PROFILE   type=0x77 n=3 bytes=100 total=10ms max=8ms
BURST-PLUGIN frame=80ms plugin=30ms cpu=0ms phases:combat=29ms
BURST-PLUGIN frame=20ms plugin=9ms cpu=unknown phases:world=8ms
STALL-OURS frame=100ms plugin=28ms cpu=12.5ms phases:world=27ms
STALL-OURS frame=100ms plugin=29ms cpu=unknown phases:world=28ms
[diag] send=try8:err1:notConn0:wouldBlk2:badPkt0:drop3, lost=1:0, hbNoCount=0
LINK tag=A link=Disconnected peers=0 rtt=999 rxMs=999
LINK tag=A link=Connected peers=1 rtt=40 rxMs=30 sent=9 dec=7
PROFILE window=10 frames=500 kernelPendingBytesMax=20 pumpOverflow=0 pumpHardStop=5
PROFILE   phases: combat=30ms session=2ms
[Info   : fixture] PROFILE   combat-parts(name,n,totalMs,maxMs,peakFrame): core,120,18.500,3.250,71 telegraphs,4294967297,1.223,0.123,69
PROFILE   type=0x77 n=1 bytes=50 total=2ms max=2ms
PERF frames=400 | processCpuMs p50=10.0 p95=40.0 max=90.0 descheduled=2 gc0=4 gcStalls=1 otherStalls=3
PERF frames=800 | processCpuMs p50=11.0 p95=41.0 max=91.0 descheduled=3 gc0=5 gcStalls=2 otherStalls=4
PERF frames=900 | processCpuMs p50=NaN p95=41.0 max=91.0 descheduled=3 gc0=5 gcStalls=2 otherStalls=4
PERF frames=1000 | processCpuMs p50=45.0 p95=41.0 max=91.0 descheduled=3 gc0=5 gcStalls=2 otherStalls=4
PERF frames=1100 | processCpuMs p50=0.0
[diag] send=try10:err1:notConn0:wouldBlk2:badPkt0:drop3, lost=1:0, hbNoCount=1
[Error: fixture] System.NullReferenceException: fixture error
'@ | Set-Content -LiteralPath (Join-Path $a 'BepInEx/LogOutput.log') -Encoding utf8
@'
Crash!!!
Native fatal error
'@ | Set-Content -LiteralPath (Join-Path $a 'player.log') -Encoding utf8
@(
    "floor`tkind`trequestTick`tsampleTick`teffectTick`tfrequency"
    "1`tmove`t100`t110`t130`t1000"
    "1`troll`t200`t220`t220`t1000"
    "1`tfire`t300`t290`t320`t1000"
    "1`taim`t0`t0`t0`t1000"
    "1`taim`tx`t0`t0`t1000"
) | Set-Content -LiteralPath (Join-Path $a 'combat-response-events.tsv') -Encoding utf8
@(
    "frame`twallClock`tfloor`troomX`troomY`twidth`theight`tcenterX`tcenterY`tzoom`tviewWidth`tviewHeight`tcornersInside"
    "1`t2026-10-02T01:56:00.0000000+08:00`t1`t10`t20`t28`t21`t24`t30.5`t0.675`t44.44`t25`tTrue"
    "2`t2026-10-02T01:56:01.0000000+08:00`t1`t10`t20`t28`t21`t24`t30.5`t0.675`t44.44`t25`tFalse"
    "3`t2026-10-02T01:56:02.0000000+08:00`t1`t10`t20`tNaN`t21`t24`t30.5`t0.675`t44.44`t25`tTrue"
    "4`t2026-10-02T01:56:03.0000000+08:00`t1`t10`t20`t28`t21`t24`t30.5`t0.675`t44.44`t25`tunknown"
) | Set-Content -LiteralPath (Join-Path $a 'room-camera.tsv') -Encoding utf8
$before = (Get-FileHash -LiteralPath (Join-Path $run 'result.json')).Hash
$s = Analyze $frozen $run 'baseline'
$r = $s.roles[0]
Check ($s.mode.cameraView -eq 'room') 'camera mode retained'
Check ($s.mode.graphicsBackend -eq 'native') 'legacy default backend request retained'
$gl = Analyze $frozen (New-Run 'glcore' -GraphicsBackend 'glcore') 'baseline'
Check ($gl.mode.graphicsBackend -eq 'glcore') 'diagnostic backend not mixed with native'
Check ($null -eq $s.mode.perfCountersRequested) 'old counter mode remains unknown'
$enabled = Analyze $frozen (New-Run 'counters-enabled' $false 2 $true) 'baseline'
$disabled = Analyze $frozen (New-Run 'counters-disabled' $false 2 $false) 'baseline'
Check ($enabled.mode.perfCountersRequested -eq $true) 'counter request retained'
Check ($disabled.mode.perfCountersRequested -eq $false) 'counter disabled distinct from unknown'
Check ($null -eq $enabled.roles[0].frames.all) 'counter request does not fabricate measurements'
Check ($null -eq $enabled.roles[0].profiler.processCpu.latest) 'counter request does not fabricate CPU reports'
Check ($r.profiler.processCpu.reports -eq 2 -and $r.profiler.processCpu.invalidReports -eq 3) 'malformed CPU reports excluded'
Check ($r.profiler.processCpu.latest.reportedFrames -eq 800 -and $null -eq $r.profiler.processCpu.cpuSampleCount) 'CPU samples not inferred from frame count'
Check ($r.profiler.processCpu.latest.p95Ms -eq 41 -and $r.profiler.processCpu.latest.gc0 -eq 5) 'CPU cumulative reports not summed'
Check ($r.profiler.processCpu.latest.classifiedDescheduled -eq 3) 'CPU heuristic classification retained as reported'
Check ($s.roles[1].profiler.processCpu.reports -eq 0 -and $null -eq $s.roles[1].profiler.processCpu.latest) 'missing CPU report not zero cost'
Check (@($r.gaps | Where-Object { $_ -eq 'Invalid PERF CPU reports: 3' }).Count -eq 1) 'invalid CPU evidence visible'
$cpuRows = @(Import-Csv -LiteralPath (Join-Path $run 'baseline/A-cpu-reports.csv'))
Check ($cpuRows.Count -eq 2 -and [int]$cpuRows[1].line -gt [int]$cpuRows[0].line) 'CPU report source lines retained'
$launchText = [IO.File]::ReadAllText($runner)
Check ($launchText.Contains("if (`$PerfCounters) { `$argsList += '-etgm-perf' }") -and
    $launchText.Contains('perfCounters=[bool]$PerfCounters;')) 'explicit counter flag and receipt wired'
Check ($r.roomCamera.records -eq 2 -and $r.roomCamera.invalidRows -eq 2) 'camera malformed evidence rejected'
Check ($r.roomCamera.cornersOutside -eq 1) 'camera outside corners not hidden'
Check ($r.roomCamera.rooms.Count -eq 1 -and $r.roomCamera.rooms[0].samples -eq 2) 'camera geometry grouped without claiming frame parity'
Check ($null -eq $s.roles[1].roomCamera.cornersOutside -and $s.roles[1].roomCamera.records -eq 0) 'missing camera not zero outside'
Check (@($s.roles[1].gaps | Where-Object { $_ -like 'Room camera*' }).Count -eq 1) 'missing room evidence explicit'
Check ($r.profiler.combatParts.Count -eq 2 -and $r.profiler.combatParts[0].totalReportedMs -eq 31) 'legacy and packed nested totals combined separately from parent'
Check ($r.profiler.combatParts[0].count -eq 220 -and $r.profiler.combatParts[0].peakMs -eq 4.75) 'nested count and peak'
Check ($r.profiler.combatParts[0].peakFrame -eq 51) 'nested peak retains source frame'
Check ($r.profiler.combatParts[1].part -ceq 'telegraphs' -and $r.profiler.combatParts[1].count -eq 4294967297 -and
    $r.profiler.combatParts[1].totalReportedMs -eq 1.223 -and $r.profiler.combatParts[1].peakMs -eq 0.123 -and
    $r.profiler.combatParts[1].peakFrame -eq 69) 'packed tuple preserves every field and long count'
$combatRows = @(Import-Csv -LiteralPath (Join-Path $run 'baseline/A-combat-parts.csv'))
Check ($combatRows.Count -eq 3 -and ($combatRows.part -join ',') -ceq 'core,core,telegraphs' -and
    [int]$combatRows[0].line -lt [int]$combatRows[1].line -and $combatRows[1].line -eq $combatRows[2].line -and
    $combatRows[2].line -eq $r.profiler.combatParts[1].peakLogLine) 'CSV retains tuple order and packed source line'
Check (($r.profiler.phases | Measure-Object totalReportedMs -Sum).Sum -eq 55) 'nested not counted in parent phases'
Check ($s.roles[1].profiler.combatParts.Count -eq 0 -and @($s.roles[1].gaps | Where-Object { $_ -like 'Combat subphase*' }).Count -eq 1) 'missing nested data unknown'
if ($CombatPartsOnly) {
    Write-Output "PROBE-EXPERIENCE COMBAT-PARTS PASS checks=$checks $evidence"
    return
}
Check ($s.runStatus -eq 'FAIL' -and $s.productHash -eq 'frozen-fixture') 'failed product receipt preserved'
Check ((Get-FileHash -LiteralPath (Join-Path $run 'result.json')).Hash -eq $before) 'analyzer does not alter outcome'
Check ($s.transportScope -eq 'local UDP; not Steam/public-network acceptance') 'local transport boundary'
Check ($r.frames.all.count -eq 9 -and $r.frames.all.p95 -eq 1000) 'raw percentile includes startup'
Check ($r.frames.loading.count -eq 2) 'loading split'
Check ($r.frames.afterFirstFloorReadyNotLoading.count -eq 6) 'floor ready excludes startup and loading'
Check ($r.frames.afterFirstFloorReadyNotLoading.p95 -eq 80) 'raw nearest-rank floor percentile'
Check ([Math]::Abs($r.frames.afterFirstFloorReadyNotLoading.fpsFromMeanInterval - (6000.0/256)) -lt 0.00001) 'FPS from mean intervals not mean reciprocals'
Check ($r.frames.afterFirstFloorReadyNotLoading.over50Ms -eq 3) 'strict stutter threshold'
Check ($r.frames.afterFirstFloorReadyNotLoading.longestOver50ConsecutiveSamples -eq 1) 'filtered loading frames break streak'
Check ($r.invalidFrameRows -eq 4 -and $r.unobservedFrameNumbers -eq 1) 'invalid and missing frames retained as gaps'
Check ($r.timingCoverage.lastRecordedFrame -eq 10 -and $r.timingCoverage.heartbeatFrame -eq 13 -and
    $r.timingCoverage.heartbeatAheadOfRecordedFrames -eq 3) 'heartbeat compares against last valid timing row'
Check ($null -eq $s.roles[1].timingCoverage.heartbeatFrame -and
    $null -eq $s.roles[1].timingCoverage.heartbeatAheadOfRecordedFrames) 'missing heartbeat is not zero tail gap'
$tailRun = New-Run 'timing-tail'
$tailDir = New-Item -ItemType Directory -Path (Join-Path $tailRun 'A')
$tailResult = Get-Content -LiteralPath (Join-Path $tailRun 'result.json') -Raw | ConvertFrom-Json
$tailResult.failure = 'FRAME_HEARTBEAT_STALLED A'
$tailResult | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $tailRun 'result.json') -Encoding utf8
@("seconds`tframe`tdeltaMs`tloading`tgc0", "1.0`t1`t100`tFalse`t1", "1.1`t2`t100`tFalse`t1") |
    Set-Content -LiteralPath (Join-Path $tailDir 'frame-times.tsv') -Encoding utf8
'2' | Set-Content -LiteralPath (Join-Path $tailDir 'frame-heartbeat.txt') -Encoding utf8
$ts = Analyze $frozen $tailRun 'equal'
Check ($ts.roles[0].timingCoverage.watchdogStallReported -and
    $ts.roles[0].timingCoverage.heartbeatAheadOfRecordedFrames -eq 0) 'equal frame identities cannot hide watchdog stall'
Check (-not $ts.roles[1].timingCoverage.watchdogStallReported) 'watchdog failure not attributed to peer'
Check ($null -eq $ts.roles[0].timingCoverage.watchdogStallDurationMs -and
    $ts.roles[0].frames.all.count -eq 2 -and $ts.roles[0].frames.all.max -eq 100 -and
    $ts.roles[0].frameGc.all.observedCollections -eq 0) 'watchdog creates no frame duration or GC sample'
Check (@($ts.roles[0].gaps | Where-Object { $_ -like 'Watchdog frame stall*' }).Count -eq 1) 'unfinished interval warning survives equal heartbeat'
$tailMd = [IO.File]::ReadAllText((Join-Path $tailRun 'equal/report.md'))
Check ($tailMd.Contains('未完成区间补算 GC')) 'terminal stall boundary visible in report'
'1' | Set-Content -LiteralPath (Join-Path $tailDir 'frame-heartbeat.txt') -Encoding utf8
$olderHeartbeat = Analyze $frozen $tailRun 'older'
Check ($olderHeartbeat.roles[0].timingCoverage.heartbeatAheadOfRecordedFrames -eq 0) 'older heartbeat does not invent missing timing rows'
'bad' | Set-Content -LiteralPath (Join-Path $tailDir 'frame-heartbeat.txt') -Encoding utf8
$badHeartbeat = Analyze $frozen $tailRun 'invalid'
Check ($null -eq $badHeartbeat.roles[0].timingCoverage.heartbeatFrame -and
    @($badHeartbeat.roles[0].gaps | Where-Object { $_ -like 'Invalid frame heartbeat*' }).Count -eq 1) 'malformed heartbeat remains unknown'
'-1' | Set-Content -LiteralPath (Join-Path $tailDir 'frame-heartbeat.txt') -Encoding utf8
Check ($null -eq (Analyze $frozen $tailRun 'negative').roles[0].timingCoverage.heartbeatFrame) 'negative heartbeat rejected'
'2' | Set-Content -LiteralPath (Join-Path $tailDir 'frame-heartbeat.txt') -Encoding utf8
Check ($r.frameGc.all.knownIntervals -eq 0 -and $r.frameGc.all.unknownIntervals -eq 9 -and
    $null -eq $r.frameGc.all.observedCollections) 'legacy frames have unknown GC not zero'
Check ($null -eq $r.topSpikes[0].gc0Delta) 'legacy spike GC stays unknown'
$gcRun = New-Run 'frame-gc'
$gcDir = New-Item -ItemType Directory -Path (Join-Path $gcRun 'A')
"1.5 READY native floor 1" | Set-Content -LiteralPath (Join-Path $gcDir 'realplay.log') -Encoding utf8
@(
    "seconds`tframe`tdeltaMs`tloading`tgc0"
    "1.0`t1`t100`tFalse`t10"
    "1.1`t2`t60`tTrue`t11"
    "1.6`t3`t70`tFalse`t13"
    "1.7`t4`t20`tFalse`t13"
    "1.8`t6`t90`tFalse`t16"
    "1.9`t7`t30`tFalse`t17"
    "2.0`t8`t80`tFalse`t2"
    "2.1`t9`t40`tFalse`t3"
    "2.2`t10`t50`tFalse`t-1"
    "2.3`t11`t60`tFalse`t4"
    "2.4`t12`t70`tFalse`tbad"
    "2.5`t13`t80`tFalse`t5"
    "2.6`t14`t90`tFalse`t"
    "2.7`t15`t100`tFalse`t6"
    "2.8`t16`t110`tFalse`t6"
) | Set-Content -LiteralPath (Join-Path $gcDir 'frame-times.tsv') -Encoding utf8
$gs = Analyze $frozen $gcRun 'baseline'
$gr = $gs.roles[0]
Check ($gr.frames.all.count -eq 15 -and $gr.invalidFrameRows -eq 0) 'bad counters do not discard valid frame timings'
Check ($gr.frameGc.invalidCounters -eq 3) 'negative malformed and regressing counters are visible'
Check ($gr.frameGc.all.knownIntervals -eq 6 -and $gr.frameGc.all.unknownIntervals -eq 9) 'GC comparison requires consecutive valid counters'
Check ($gr.frameGc.all.observedCollections -eq 5) 'multiple collections counted by delta not cumulative total'
Check ($gr.frameGc.afterFirstFloorReadyNotLoading.knownIntervals -eq 5 -and
    $gr.frameGc.afterFirstFloorReadyNotLoading.observedCollections -eq 4) 'GC delta computed before loading scope filter'
Check ($gr.frameGc.afterFirstFloorReadyNotLoading.withCollection.count -eq 3 -and
    $gr.frameGc.afterFirstFloorReadyNotLoading.withCollection.over50Ms -eq 1) 'GC correlated intervals keep both short and long samples'
Check ($gr.frameGc.afterFirstFloorReadyNotLoading.withoutCollection.count -eq 2 -and
    $gr.frameGc.afterFirstFloorReadyNotLoading.withoutCollection.over50Ms -eq 1) 'long frames without GC remain visible'
$gcCsv = @(Import-Csv -LiteralPath (Join-Path $gcRun 'baseline/A-frame-gc.csv'))
Check ($gcCsv[4].gc0Delta -eq '' -and $gcCsv[6].gc0Delta -eq '') 'frame gap and reset never get a fabricated delta'
Check ($gcCsv[9].gc0Delta -eq '' -and $gcCsv[11].gc0Delta -eq '' -and $gcCsv[13].gc0Delta -eq '') 'invalid or missing previous counters break comparison'
Check ($gcCsv[7].gc0Delta -eq '1') 'counter reset establishes a new baseline'
Check ($gr.topSpikes[0].frame -eq 16 -and $gr.topSpikes[0].gc0Delta -eq 0) 'spike retains exact aligned counter delta'
Check ($gs.roles[1].frameGc.all.knownIntervals -eq 0 -and
    $null -eq $gs.roles[1].frameGc.all.observedCollections) 'missing frame evidence never invents GC'
$probePath = Join-Path $PSScriptRoot 'RealPlayProbe.cs'
$probeText = [IO.File]::ReadAllText($probePath)
Check ($probeText.Contains('int gc0 = GC.CollectionCount(0);') -and
    $probeText.Contains('int gc1 = GC.CollectionCount(1);') -and
    $probeText.Contains('int gc2 = GC.CollectionCount(2);') -and
    $probeText.Contains('long heapBytes = GC.GetTotalMemory(false);') -and
    $probeText.Contains('seconds	deltaMs	frame	loading	wallClock	clockText	gc0	gc1	gc2	heapBytes	heapSizeBytes') -and
    $probeText.Contains('+ "\t" + gc2 + "\t" + heapBytes') -and
    $probeText.Contains('+ "\t" + ProbeHeapSize());')) 'every counter sampled and emitted in actual frame writer'
Check ($probeText.Contains('ObserveFrameSpike(frameMs, gc0, gc1, gc2, heapBytes);')) 'per-frame counters feed the frame-spike observation'
Check ($r.topSpikes[0].frame -eq 1 -and $r.floorTopSpikes[0].frame -eq 10) 'floor spikes not masked by startup'
Check ($r.floorTopSpikes[0].precedingTrace[-1].text -eq 'COMBAT-RESPONSE fixture') 'spike context comes from earlier events'
Check ($r.network.linkSamples -eq 4 -and $r.network.connectedSamples -eq 2) 'canonical link log not doubled'
Check ($r.network.nonConnectedSamplesAfterFirstConnection -eq 1) 'post-connect disconnect observed'
Check ($r.network.rttMs.p50 -eq 20 -and $r.network.rttMs.p95 -eq 40) 'RTT excludes disconnected sample'
Check ($r.network.rxAgeMs.max -eq 30) 'receive age reported separately'
Check ($r.network.peakPumpHardStop -eq 5) 'cumulative budget counters are not summed'
Check ($r.network.peakKernelPendingBytes -eq 120 -and $r.network.peakPumpOverflow -eq 0) 'kernel queue and application overflow separated'
Check ($r.network.peakSendErrors -eq 1 -and $r.network.peakSendDrops -eq 3) 'send diagnostics kept'
Check ($r.network.peakHbNoCount -eq 1 -and $r.network.latestLossText -eq '1:0') 'loss paired with count-tail availability'
Check ($r.profiler.phases[0].totalReportedMs -eq 50 -and $r.profiler.phases[0].phase -eq 'combat') 'reported phase totals'
Check ($r.profiler.topTypes[0].totalReportedMs -eq 12 -and $r.profiler.topTypes[0].peakHandlerMs -eq 8) 'message totals and maxima distinct'
Check ($r.profiler.bursts[0].cpuMs -eq 0 -and $r.profiler.peakPluginBurstMs -eq 30) 'zero CPU remains insufficient attribution'
Check ($r.profiler.bursts.Count -eq 4) 'known and unknown CPU burst/stall lines all retained'
Check ($null -eq $r.profiler.bursts[1].cpuMs -and -not $r.profiler.bursts[1].cpuValueReported) 'unknown burst CPU is null not zero'
Check ($r.profiler.bursts[2].cpuMs -eq 12.5 -and $r.profiler.bursts[2].cpuValueReported) 'numeric CPU report preserved without inferring sample provenance'
Check ($null -eq $r.profiler.bursts[3].cpuMs -and $r.profiler.bursts[3].kind -eq 'STALL-OURS') 'unknown stall retains plugin cost evidence'
Check ($r.stability.runtimeErrorLines.Count -eq 3) 'both logs scanned for runtime error evidence'
Check ($r.response.recordedActions -eq 2 -and -not $r.response.hardwareLatencyMeasured) 'invalid actions not padded'
Check ($r.response.actions[0].requestToSampleMs -eq 10 -and $r.response.actions[0].sampleToEffectMs -eq 20) 'software latency stages separated'
Check ($r.response.actions[1].sampleToEffectMs -eq 0) 'same-frame action timing legal'
$missing = $s.roles[1]
Check ($null -eq $missing.frames.all -and $missing.gaps.Count -ge 3) 'missing frames not zero-cost success'
Check ($null -eq $missing.network.rttMs -and $null -eq $missing.network.peakSendDrops) 'missing network metrics unknown'
Check ($null -eq $missing.network.nonConnectedSamplesAfterFirstConnection) 'no samples is not zero disconnects'
Check ($null -eq $missing.profiler.peakPluginBurstMs) 'no profiler is not zero cost'
$inventory = Import-Csv -LiteralPath (Join-Path $run 'baseline/inputs.csv')
Check (@($inventory | Where-Object sha256 -eq (Get-FileHash -LiteralPath $frozen).Hash).Count -eq 1) 'analyzer identity frozen'
Check (@($inventory | Where-Object { $_.path.Replace('\','/') -eq 'A/frame-times.tsv' }).Count -eq 1) 'raw frame identity tracked'
Check (@($inventory | Where-Object { $_.path.Replace('\','/') -eq 'A/frame-heartbeat.txt' }).Count -eq 1) 'heartbeat identity tracked'
Check (@($inventory | Where-Object { $_.path.Replace('\','/') -eq 'A/room-camera.tsv' }).Count -eq 1) 'camera evidence identity tracked'
$rejected = $false
try { $null = Analyze $frozen $run 'baseline' } catch { $rejected = $_.Exception.Message -eq 'Existing experience evidence is preserved.' }
Check $rejected 'existing evidence never overwritten'
$isolation = Analyze $frozen (New-Run 'isolation' $true) 'report'
Check ($isolation.transportScope -eq 'startup isolation only; no multiplayer exercise') 'startup not network acceptance'
$compile = Analyze $frozen (New-Run 'compile' $false 0) 'report'
Check ($compile.transportScope -eq 'not exercised; no game launched') 'offline compile has no FPS/network exercise'
$compileIsolation = Analyze $frozen (New-Run 'compile-isolation' $true 0) 'report'
Check ($compileIsolation.transportScope -eq 'not exercised; no game launched') 'isolation flag alone does not imply game launch'
# Exercise the actual runner's finally block without launching or touching the game.
$tokens = $null; $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($runner, [ref]$tokens, [ref]$errors)
Check ($errors.Count -eq 0) 'runner syntax valid'
$blocks = @($ast.FindAll({param($n)
    $n -is [Management.Automation.Language.TryStatementAst] -and
    $n.Body.Extent.Text.Contains("throw 'Frozen experience analyzer missing'")
}, $true) | Sort-Object { $_.Extent.Text.Length })
$block = $blocks[0]
$ancestor = $block.Parent
$hasTryAncestor = $false; $insideFinally = $false
while ($null -ne $ancestor) {
    if ($ancestor.Parent -is [Management.Automation.Language.TryStatementAst]) {
        $hasTryAncestor = $true
        if ($ancestor -eq $ancestor.Parent.Finally) { $insideFinally = $true; break }
    }
    $ancestor = $ancestor.Parent
}
Check $hasTryAncestor 'analysis is within runner try statement'
Check $insideFinally 'analysis in finally runs on success or failure'
$runnerText = [IO.File]::ReadAllText($runner)
Check ($runnerText.Contains("'analyze_probe_experience.ps1'")) 'analyzer included in frozen test inputs'
function Test-RunnerReport([string]$Name, [string]$Body, [bool]$ExpectedFailure, [bool]$InitiallyPassed = $false) {
    $run = New-Run $Name
    $failure = $(if ($InitiallyPassed) {''} else {'preserved fixture failure'})
    if ($InitiallyPassed) {
        $initial = Get-Content -LiteralPath (Join-Path $run 'result.json') -Raw | ConvertFrom-Json
        $initial.status = 'PASS'; $initial.failure = ''
        $initial | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
    }
    $inputs = Join-Path $run 'inputs'
    $null = New-Item -ItemType Directory -Path $inputs
    if ($null -ne $Body -and $Body.Length -gt 0) {
        $Body | Set-Content -LiteralPath (Join-Path $inputs 'analyze_probe_experience.ps1') -Encoding utf8
    }
    . ([scriptblock]::Create($block.Extent.Text))
    $receipt = Get-Content -LiteralPath (Join-Path $run 'result.json') -Raw | ConvertFrom-Json
    if (-not $InitiallyPassed) {
        Check ($receipt.status -eq 'FAIL' -and $receipt.failure.StartsWith('preserved fixture failure')) "$Name preserves original failure"
    } else {
        Check ($receipt.status -eq $(if ($ExpectedFailure) {'FAIL'} else {'PASS'})) "$Name status after analysis"
    }
    Check ($failure.Contains('EXPERIENCE_ANALYSIS_FAILED') -eq $ExpectedFailure) "$Name reporting failure status"
    Check ((Test-Path -LiteralPath (Join-Path $run 'experience-analysis-error.txt')) -eq $ExpectedFailure) "$Name error evidence"
}
Test-RunnerReport 'runner-success' 'param($Run) Write-Output "fixture report"' $false
Test-RunnerReport 'runner-failure' 'param($Run) throw "fixture analyzer failed"' $true
Test-RunnerReport 'runner-missing' '' $true
Test-RunnerReport 'runner-passed' 'param($Run) Write-Output "fixture report"' $false $true
Test-RunnerReport 'runner-passed-analysis-failed' 'param($Run) throw "fixture analyzer failed"' $true $true
$combatRun = New-Run 'combat-brackets'
$combatDir = (New-Item -ItemType Directory -Path (Join-Path $combatRun 'A')).FullName
@(
    "seconds`tfloor`tphase`troom`thp`tenemies"
    "1.0`t1`tfight`t1`t10`t1"
    "1.5`t1`tfight`t1`t10`t1"
    "2.0`t1`twalk`t1`t10`t1"
    "2.5`t1`tfight`t1`t10`t1"
    "3.0`t1`tfight`t2`t10`t1"
    "4.0`t1`tfight`t2`t10`t1"
    "4.2`t1`tfight`t2`t10`t1"
    "broken`t1`tfight`t2`t10`t1"
    "4.5`t1`tfight`t2`t10`t1"
    "5.0`t2`tfight`t2`t10`t1"
    "5.5`t2`tfight`t2`t0`t1"
    "6.0`t2`tfight`t2`t10`t0"
) | Set-Content -LiteralPath (Join-Path $combatDir 'combat.tsv') -Encoding utf8
@(
    "seconds`tdeltaMs`tframe`tloading`tgc0"
    "1.05`t100`t1`tFalse`t0"
    "1.20`t80`t2`tFalse`t1"
    "1.30`t50`t3`tFalse`t1"
    "1.40`t100`t4`tTrue`t2"
    "1.60`t100`t5`tFalse`t2"
    "2.70`t100`t6`tFalse`t2"
    "3.50`t100`t7`tFalse`t2"
    "4.10`t50`t8`tFalse`t2"
    "4.40`t100`t9`tFalse`t2"
    "4.80`t100`t10`tFalse`t2"
    "5.20`t100`t11`tFalse`t2"
    "5.80`t100`t12`tFalse`t2"
) | Set-Content -LiteralPath (Join-Path $combatDir 'frame-times.tsv') -Encoding utf8
$combatSummary = (Analyze $frozen $combatRun 'baseline').roles[0]
Check ($combatSummary.combatTiming.windows -eq 2 -and $combatSummary.combatTiming.invalidSamples -eq 1) 'combat windows reject gaps room floor dead empty malformed and nonfight endpoints'
Check ($combatSummary.frames.bracketedCombatNotLoading.count -eq 3 -and
    $combatSummary.frames.bracketedCombatNotLoading.over50Ms -eq 1) 'combat excludes loading and crossing frame intervals'
Check ($combatSummary.frameGc.bracketedCombatNotLoading.withCollection.count -eq 1 -and
    $combatSummary.frameGc.bracketedCombatNotLoading.withCollection.over50Ms -eq 1) 'combat retains original interval GC delta'
Check ($null -eq (Analyze $frozen (New-Run 'combat-missing') 'baseline').roles[0].frames.bracketedCombatNotLoading) 'missing combat is unknown not zero stutters'
$text = [IO.File]::ReadAllText($frozen)
$combatMutations = @(
    @('combat-bridge-gap', '$time - $previousCombat.seconds -le 0.75', '$true'),
    @('combat-cross-room', '$previousCombat.room -eq $room', '$true'),
    @('combat-cross-floor', '$previousCombat.floor -eq $floor', '$true'),
    @('combat-cross-walk', '$previousCombat.fight -and $current.fight', '$true'),
    @('combat-cross-invalid', '$invalidCombatRows++; $previousCombat = $null', '$invalidCombatRows++'),
    @('combat-cross-frame', '$frame.seconds - $frame.deltaMs / 1000.0 -ge $window.start', '$frame.seconds -ge $window.start'),
    @('combat-loading', '-not $frame.loading -and ', '')
)
foreach ($m in $combatMutations) {
    Check ($text.Contains($m[1])) "mutation target $($m[0])"
    $mutant = Join-Path $evidence ($m[0] + '.ps1')
    [IO.File]::WriteAllText($mutant, $text.Replace($m[1], $m[2]))
    $mr = (Analyze $mutant $combatRun $m[0]).roles[0]
    Check ($mr.combatTiming.windows -ne 2 -or $mr.frames.bracketedCombatNotLoading.count -ne 3) "mutation rejected $($m[0])"
}
$mutations = @(
    @('percentile-uses-median','[Math]::Ceiling($v.Count*0.95)','[Math]::Ceiling($v.Count*0.50)','percentile'),
    @('budget-uses-sum','Measure-Object -Maximum','Measure-Object -Sum','budget'),
    @('loading-enters-floor','-and -not $_.loading','', 'floor'),
    @('streak-ignores-gaps','if ($row.frame -ne $previous + 1) { $streak = 0 }','', 'streak'),
    @('accept-backward-time','-or $seconds -lt $lastSeconds','','invalid'),
    @('cpu-uses-first','Select-Object -Last 1); cpuSampleCount','Select-Object -First 1); cpuSampleCount','cpuLatest'),
    @('cpu-accept-nan','-not [double]::IsFinite($r[$key]) -or ','','cpuInvalid'),
    @('burst-drop-unknown','([\d.]+ms|unknown)','([\d.]+ms)','cpuUnknown'),
    @('burst-invent-zero',"if (`$Matches[4] -eq 'unknown') { `$null }","if (`$Matches[4] -eq 'unknown') { 0 }",'cpuNull')
)
foreach ($m in $mutations) {
    Check ($text.Contains($m[1])) "mutation target $($m[0])"
    $mutant = Join-Path $evidence ($m[0] + '.ps1')
    [IO.File]::WriteAllText($mutant, $text.Replace($m[1],$m[2]))
    $mr = (Analyze $mutant $run $m[0]).roles[0]
    $detected = switch ($m[3]) {
        percentile { $mr.frames.afterFirstFloorReadyNotLoading.p95 -ne 80 }
        budget { $mr.network.peakPumpHardStop -ne 5 }
        floor { $mr.frames.afterFirstFloorReadyNotLoading.count -ne 6 }
        streak { $mr.frames.afterFirstFloorReadyNotLoading.longestOver50ConsecutiveSamples -ne 1 }
        invalid { $mr.invalidFrameRows -ne 4 }
        cpuLatest { $mr.profiler.processCpu.latest.reportedFrames -ne 800 }
        cpuInvalid { $mr.profiler.processCpu.invalidReports -ne 3 }
        cpuUnknown { $mr.profiler.bursts.Count -ne 4 }
        cpuNull { $null -ne $mr.profiler.bursts[1].cpuMs -or $null -ne $mr.profiler.bursts[3].cpuMs }
    }
    Check $detected "mutation rejected $($m[0])"
}
$gcMutations = @(
    @('gc-ignore-frame-gap', '-and $frame -eq $lastFrame + 1', ''),
    @('gc-ignore-reset', 'if ($gc0 -ge $lastGc0)', 'if ($true)'),
    @('gc-use-absolute', '$gc0Delta = $gc0 - $lastGc0', '$gc0Delta = $gc0'),
    @('gc-missing-is-zero', '$gc0 = $null; $gc0Delta = $null;', '$gc0 = 0L; $gc0Delta = 0L;')
)
foreach ($m in $gcMutations) {
    Check ($text.Contains($m[1])) "mutation target $($m[0])"
    $mutant = Join-Path $evidence ($m[0] + '.ps1')
    [IO.File]::WriteAllText($mutant, $text.Replace($m[1],$m[2]))
    $mr = (Analyze $mutant $gcRun $m[0]).roles[0]
    Check ($mr.frameGc.all.knownIntervals -ne 6 -or $mr.frameGc.all.observedCollections -ne 5 -or
        $mr.frameGc.invalidCounters -ne 3) "mutation rejected $($m[0])"
}
$tailMutations = @(
    @('tail-stall-hidden', 'watchdogStallReported=$stallReported', 'watchdogStallReported=$false'),
    @('tail-duration-invented', 'watchdogStallDurationMs=$null', 'watchdogStallDurationMs=20000'),
    @('tail-match-means-complete', 'if ($stallReported) {', 'if ($stallReported -and $heartbeatAhead -gt 0) {')
)
foreach ($m in $tailMutations) {
    Check ($text.Contains($m[1])) "mutation target $($m[0])"
    $mutant = Join-Path $evidence ($m[0] + '.ps1')
    [IO.File]::WriteAllText($mutant, $text.Replace($m[1],$m[2]))
    $mr = (Analyze $mutant $tailRun $m[0]).roles[0]
    Check (-not $mr.timingCoverage.watchdogStallReported -or
        $null -ne $mr.timingCoverage.watchdogStallDurationMs -or
        @($mr.gaps | Where-Object { $_ -like 'Watchdog frame stall*' }).Count -ne 1) "mutation rejected $($m[0])"
}
# --- #259 R2 (B4): the frame table's state is explicit; header-only must never silently pass. ---------
$runnerText = Get-Content -LiteralPath $runner -Raw
$probeText = Get-Content -LiteralPath $probePath -Raw
Check ($runnerText -match 'FAIL_FRAME_TABLE_EMPTY') 'runner names FAIL_FRAME_TABLE_EMPTY'
Check ($runnerText -match 'frame-times\.tsv') 'runner counts frame-times.tsv rows itself'
Check ($probeText -match '-etgm-frame-times') 'probe consumes the opt-in -etgm-frame-times argv'
Check ($probeText -match 'frame-times-status\.json') 'probe writes frame-times-status.json'
Check ($probeText -match '\(frameTimingEnabled \|\| !ProjectileCaseMode\)') 'probe frame gate keeps the old default and admits the opt-in'
Check ($runnerText.Contains("if (`$FrameTiming) { `$argsList += @('-etgm-frame-times','true') }")) 'runner appends the opt-in argv only inside the projectile-case block'
$frameFailureAt = $runnerText.IndexOf('FAIL_FRAME_TABLE_EMPTY')
$resultAssemblyAt = $runnerText.IndexOf('status=$(if ($failure)')
Check ($frameFailureAt -ge 0 -and $resultAssemblyAt -gt $frameFailureAt) 'FAIL_FRAME_TABLE_EMPTY is decided before result.json is assembled (F6)'

function New-FrameRun([string]$Name, [Nullable[bool]]$FrameTiming) {
    $dir = Join-Path $evidence $Name
    $null = New-Item -ItemType Directory -Path $dir
    [ordered]@{status='PASS'; failure=''; productHash='frozen-fixture'
        roles=@('A','B'); launched=2; isolationOnly=$false; relayRoot=''
        fullRun=$false; combatResponse=$false; remotePoseClock='source'
        graphicsThreading='default'; screenshotCapture='window'; cameraView='room'
        graphicsBackend='native'; perfCounters=$null; faultCheckCompleted=$true
        frameTiming=$FrameTiming} |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $dir 'result.json') -Encoding utf8
    foreach ($role in @('A','B')) {
        $roleDir = Join-Path $dir $role
        $null = New-Item -ItemType Directory -Path $roleDir
        "1.0 READY native floor 1" | Set-Content -LiteralPath (Join-Path $roleDir 'realplay.log') -Encoding utf8
        @("seconds`tdeltaMs`tframe`tloading") |
            Set-Content -LiteralPath (Join-Path $roleDir 'frame-times.tsv') -Encoding utf8
    }
    return $dir
}
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$OutputEncoding = [Text.UTF8Encoding]::new($false)
$oldAnalyzerLines = @(& git -C $project show 'a5c37ac:tests/analyze_probe_experience.ps1' 2>$null)
Check ($oldAnalyzerLines.Count -gt 0) 'frozen a5c37ac experience analyzer extractable'
$oldAnalyzer = Join-Path $evidence 'analyze_probe_experience-a5c37ac.ps1'
[IO.File]::WriteAllText($oldAnalyzer, (($oldAnalyzerLines -join [Environment]::NewLine) + [Environment]::NewLine), [Text.UTF8Encoding]::new($false))
$frameHeaderRun = New-FrameRun 'frame-header-only' $true
$oldThrew = $false
try { $null = Analyze $oldAnalyzer $frameHeaderRun 'old-frame-out' } catch { $oldThrew = $true }
Check (-not $oldThrew) 'red evidence: a5c37ac analyzer accepts header-only frame table with frameTiming=true'
[ordered]@{case='header-only-frameTiming-true-old'; analyzerSha256=(Get-FileHash $oldAnalyzer -Algorithm SHA256).Hash
    threw=$oldThrew; note='old analyzer silently analyzed header-only frame table'} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $evidence 'red-evidence-frame-table.json') -Encoding utf8
$newThrew = $false; $newMessage = ''
try { $null = Analyze $source $frameHeaderRun 'new-frame-out' } catch { $newThrew = $true; $newMessage = $_.Exception.Message }
Check $newThrew 'header-only frame table with frameTiming=true is now rejected'
Check ($newMessage -match 'header-only') 'frame-table rejection names header-only'
$frameDisabledRun = New-FrameRun 'frame-disabled' $false
$disabled = Analyze $source $frameDisabledRun 'disabled-out'
Check ($disabled.frameTiming.status -eq 'disabled') 'header-only with frameTiming=false keeps summary status disabled'
Check (@($disabled.frameTiming.roles[0].status) -contains 'disabled') 'per-role frame status recorded when not requested'
Check (@($disabled.roles[0].gaps | Where-Object { $_ -like '*header-only*' }).Count -ge 1) 'header-only is recorded as a gap when not requested'
$frameOkRun = New-FrameRun 'frame-ok' $true
foreach ($role in @('A','B')) {
    $roleDir = Join-Path $frameOkRun $role
    @("seconds`tdeltaMs`tframe`tloading","0.100`t10.0`t1`tFalse","0.116`t16.0`t2`tFalse","0.132`t16.0`t3`tFalse") |
        Set-Content -LiteralPath (Join-Path $roleDir 'frame-times.tsv') -Encoding utf8
}
$ok = Analyze $source $frameOkRun 'ok-out'
Check ($ok.frameTiming.status -eq 'ok' -and [int]$ok.frameTiming.frameRows -eq 6) 'complete frame table reports ok with aggregated row count'
Check ($null -ne $ok.roles[0].frames.all.p50 -and $null -ne $ok.roles[0].frames.all.p95) 'frame distribution numbers still produced'
Check (@($ok.roles[0].gaps | Where-Object { $_ -like '*frame-times-status.json missing while frame rows present*' }).Count -ge 1) 'frame rows without a status receipt are named as a gap (F10/N7)'
@($source,$runner,$probePath,$PSCommandPath) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $evidence 'source-manifest.json') -Encoding utf8
[ordered]@{passed=$true; checks=$checks; mutations=$mutations.Count+$gcMutations.Count+$tailMutations.Count+$combatMutations.Count
    staleAssertionFix=[ordered]@{
        assertion='every counter sampled and emitted in actual frame writer'
        location='tests/test_probe_experience.ps1 (was line 227-232)'
        classification='HEAD pre-existing red; stale literal after the heapSizeBytes column was added; NOT introduced by #259'
        before='FAIL at a5c37ac: the assertion required a stale literal the writer no longer emits'
        after='PASS with the actual 11-column header and both heap write expressions asserted'
        strength='not lowered: gc0/gc1/gc2/heapBytes sampling lines kept, 11-column header asserted, both heap write expressions added'
    }
    nativeUnityExecution=$false
    experience='Synthetic analysis regression only; gameplay FPS, network and stability not exercised.'} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $evidence 'result.json') -Encoding utf8
Write-Output "PROBE-EXPERIENCE PASS checks=$checks mutations=$($mutations.Count+$gcMutations.Count+$tailMutations.Count+$combatMutations.Count) $evidence"
