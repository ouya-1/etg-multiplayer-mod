#requires -Version 7.0
# #207: the SnakeGuy vfx child animation (the second, independent tk2dSpriteAnimator on the "vfx"
# child) is replicated by the product's additive 0xC4 child-phase channel. This wrapper runs the
# frozen two-peer native entry and judges the two peers' own evidence only:
#   * the authority discovers the original prefab from the live EnemyDatabase by the ticket GUID and
#     drives the original's own AIAnimator.PlayUntilCancelled("attack") entry; it never calls Fire or
#     an attack helper, and never fabricates a child row;
#   * the client never enables a replica animator or behaviour: it only reads what the product applied;
#   * rows join on the per-entity seq: same child clip name, |frame| <= 2, host->apply <= 500 ms and
#     <= 30 sampled frames, one entry (frame 0) row per wave on both peers, and the child phase is
#     never the root 0x10 clip (root != child on every row).
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,12)][int]$Waves=2,
    [ValidateRange(10,90)][int]$Seconds=40
)
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot -Parent
$instance='snake-guy-parts-pose'
$issue=207
$expectedOpcode=0xC4
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.schema -ne 1 -or $record.issue_id -ne $issue -or
    $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){
    throw 'The #207 SnakeGuy child-phase native entry is not admitted.'}
if($record.native_status -cne 'wired_not_run' -or $record.close_eligible -ne $false -or
    $record.performance_status -cne 'not_run'){
    throw 'The record claims a native/performance pass; this wrapper only runs an unverified wired entry.'}
if($record.native_entry.measurements.$Measurement.waves -ne $Waves -or
    $record.native_entry.measurements.$Measurement.seconds -ne $Seconds){
    throw 'The record and the wrapper disagree on the measured waves/seconds.'}
# ---- ① 行数下界由 record 的 0xC4 心跳节律派生，不写死 Waves*10。
# 0xC4 = 变化触发 + 每 heartbeat_frames 帧心跳：每 wave 至少 entry + 各心跳行 = ceil(wave_frames/heartbeat)+1。
$rate=$record.row_rate_contract
if($null -eq $rate -or [int]$rate.wave_frames -lt 1 -or [int]$rate.heartbeat_frames -lt 1){
    throw 'The record publishes no 0xC4 row-rate contract (wave_frames/heartbeat_frames); the row bound must not be hard-coded.'}
$perWaveRowMin=[int][math]::Ceiling([double]$rate.wave_frames/[double]$rate.heartbeat_frames)+1
$rowMin=0
for($waveIndex=0;$waveIndex -lt $Waves;$waveIndex++){$rowMin+=$perWaveRowMin}
$Out=[IO.Path]::GetFullPath($Out)
$build=[IO.Path]::GetFullPath((Join-Path $project 'build'))+'\'
if(-not $Out.StartsWith($build,[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)){throw 'Output must be a fresh build child.'}
$ancestor=[IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while($null -ne $ancestor){if($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Output has a reparse ancestor.'};$ancestor=$ancestor.Parent}
if(Get-Process -Name EtG -ErrorAction SilentlyContinue){throw 'Existing game; nothing launched.'}
$pwsh=(Get-Process -Id $PID).Path
$ProductPath=(Resolve-Path -LiteralPath $ProductPath).Path
$productHash=(Get-FileHash -LiteralPath $ProductPath).Hash
$manifestPath=Join-Path (Split-Path $ProductPath -Parent) 'result.json'
$manifest=Get-Content -LiteralPath $manifestPath -Raw|ConvertFrom-Json
if(-not $manifest.ok -or $manifest.stage -cne 'compiled' -or $manifest.retained.state -cne 'RETAINED' -or
    $manifest.retained.path -ine $ProductPath -or $manifest.retained.sha256 -cne $productHash){
    throw 'ProductPath must match its successful retained source-bound manifest.'}
foreach($name in @('GIT_CONFIG_KEY_0','GIT_CONFIG_VALUE_0','GIT_CONFIG_COUNT')){[Environment]::SetEnvironmentVariable($name,$null,'Process')}
$timeoutSeconds=if($Measurement -ceq 'Performance'){900}else{600}
$receipt=[ordered]@{
    schema=1;issue=$issue;projectileId=$record.projectile_id;testId=$record.test_id;case=$instance;mode='Native'
    status='INCOMPLETE';measurement=$Measurement;waves=$Waves;seconds=$Seconds
    childPath=$record.child_path;actorGuid=$record.actor_guid;opcode=$expectedOpcode
    head=(git -C $project rev-parse HEAD)
    productSourceCommit=$manifest.baseline.head;productPath=$ProductPath;productSha256=$productHash
    productManifest=@{path=$manifestPath;sha256=(Get-FileHash -LiteralPath $manifestPath).Hash;sources=$manifest.identityFence.sources.digest;sourceCount=$manifest.identityFence.sources.count}
    instanceCaseSha256=$recordHash;wrapperSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash
    runnerSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1')).Hash
    driverSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'RealPlaySnakeGuyPartsPoseInstance.cs')).Hash
    startedAt=(Get-Date).ToString('o');nativeRun=(Join-Path $Out 'native');issueClosureEligible=$false
    verification='未跑：本 wrapper 只允许对冻结候选与全新 Out 执行一次本轴'
}
$null=New-Item -ItemType Directory -Path $Out
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')
$formal=Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
$backup=Join-Path $Out 'formal-save-backup'
$null=New-Item -ItemType Directory -Path $backup
$before=@(Get-ProbeSaveSnapshot -Directory $formal)
Copy-ProbeFullSaveBackup -Directory $formal -Before $before -Destination $backup
$before|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $Out 'save-before.json') -Encoding utf8NoBOM
try{
    $arguments=@('-NoProfile','-File',(Join-Path $PSScriptRoot 'run_real_play_probe.ps1'),
        '-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived','-ProductPath',$ProductPath,
        '-ProjectileInstance',$instance,'-ProjectileInstanceArena','-ProjectileSeconds',$Seconds,
        '-ProjectileCount',$Waves,'-ProjectileObservation',$Measurement,'-ProjectileFrameRate',60,
        '-OutputDirectory',$receipt.nativeRun,'-RoleCount',2,'-DifferentCharacters',
        '-ClockSource','product','-CameraView','room','-GraphicsBackend','native',
        '-GraphicsThreading','default','-ScreenshotCapture','unity','-TimeoutSeconds',$timeoutSeconds)
    $receipt.runnerArguments=@($arguments|ForEach-Object {[string]$_})
    & $pwsh @arguments 2>&1|Tee-Object -FilePath (Join-Path $Out 'runner.log')
    $receipt.childExit=$LASTEXITCODE
    if($LASTEXITCODE -ne 0){throw "Native runner exited $LASTEXITCODE; inspect original runner.log."}
    $native=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'result.json') -Raw|ConvertFrom-Json
    if($native.projectileInstanceCaseSha256 -cne $recordHash -or
        (Get-FileHash -LiteralPath $recordPath).Hash -cne $recordHash -or
        (Get-FileHash -LiteralPath $ProductPath).Hash -cne $productHash){throw 'Frozen input changed during the run.'}
    $a=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'A\projectile-instance.json') -Raw|ConvertFrom-Json
    $b=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'B\projectile-instance.json') -Raw|ConvertFrom-Json
    foreach($peer in @($a,$b)){
        if($peer.schema -ne 1 -or $peer.issue -ne $issue -or $peer.instanceId -cne $instance -or
            $peer.measurement -cne $Measurement -or -not $peer.validated -or -not $peer.passed -or
            $peer.harnessFailed -or @($peer.checks).Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){
            throw "Peer $($peer.role) evidence is missing, harness-failed, or failed a check."}
        if(-not($peer.arena.requested -and $peer.arena.identityOk -and $peer.arena.entrance)){
            throw "Peer $($peer.role) did not measure in the admitted deterministic arena."}
        # childPhase 覆盖项是非阻塞的（lead 裁定：拿不到非零子帧就如实记 uncovered，
        # 不阻塞 Motion/Performance）；其余 unobserved 仍是硬失败。
        $blockingUnobserved=@($peer.unobservedItems|Where-Object {([string]$_) -notmatch '^childPhase:'})
        if($blockingUnobserved.Count -ne 0){
            throw "Peer $($peer.role) left required observations unobserved: $($blockingUnobserved -join '; ')"}
        if($null -eq $peer.childFrameMax -or $null -eq $peer.childFrameSamples){
            throw "Peer $($peer.role) published no child frame coverage (childFrameMax/childFrameSamples)."}
        if([int]$peer.childFrameSamples -eq 0 -and @($peer.unobservedItems|Where-Object {([string]$_) -match '^childPhase:'}).Count -eq 0){
            throw "Peer $($peer.role) reported no non-zero child frame sample without recording the childPhase uncovered item."}
        foreach($name in @('objectExists','screenVisible','peersSync','performance')){
            $group=$peer.conclusions.$name
            if($null -eq $group){throw "Peer $($peer.role) published no '$name' conclusion group."}
            if(-not $group.passed){throw "Peer $($peer.role) conclusion group '$name' did not pass."}
        }
        if([int]$peer.measuredRevision -ne [int]$record.measured_revision_expected){
            throw "Peer $($peer.role) measured protocol revision $($peer.measuredRevision), expected $($record.measured_revision_expected)."}
    }
    if($a.role -cne 'A' -or $b.role -cne 'B'){throw 'The two peers did not publish roles A/B.'}
    if($a.arena.layoutHash -cne $b.arena.layoutHash -or $a.arena.identity -cne $b.arena.identity -or
        $a.arena.roomIndex -ne $b.arena.roomIndex){throw 'The two peers measured different arenas.'}
    # ---- authority: discovery, spawn registration and the binding truth read from the live prefab.
    $binding=$a.childBinding
    if($null -eq $binding){throw 'The authority published no childBinding row.'}
    if([int]$binding.entriesScanned -lt 1 -or [int]$binding.entriesMatched -lt 1 -or
        [string]::IsNullOrEmpty($binding.entryName) -or @($binding.entryScan).Count -lt 1){
        throw 'The original SnakeGuy prefab was not discovered from the live EnemyDatabase by its GUID.'}
    if($binding.childPath -cne 'vfx' -or -not $binding.childPathFound -or
        -not $binding.childAnimatorPresent -or -not $binding.childAiAnimatorPresent -or
        -not $binding.rootChildAnimatorLink){throw 'The vfx child / its own animator components / the root ChildAnimator link are not all verified on the live prefab.'}
    if($binding.shadowAnimatorPresent){throw 'The shadow object unexpectedly carries an animator; the child phase identity would be ambiguous.'}
    if([int]$binding.childAttackFrames -ne 19 -or [int]$binding.rootAttackFrames -ne 15 -or
        [int]$binding.blankFrames -ne 1){throw 'The live animation libraries do not match the frozen 19f/15f/1f truth.'}
    if($binding.gunPivotPresent -or $binding.bodyPartControllerPresent){
        throw 'The actor unexpectedly carries a named mount; the ticket says there is none.'}
    if(@($a.waveEntries).Count -ne $Waves){throw "The authority published $((@($a.waveEntries)).Count) wave entries instead of $Waves."}
    $hostRows=@($a.hostRows)
    if($hostRows.Count -lt $rowMin){
        throw "The authority recorded only $($hostRows.Count) sent child-phase rows for $Waves wave(s); the 0xC4 row-rate bound is $rowMin (per wave=$perWaveRowMin, wave_frames=$($rate.wave_frames), heartbeat_frames=$($rate.heartbeat_frames))."}
    $hostBySeq=@{}
    foreach($row in $hostRows){
        $seq=[string]$row.seq
        if($hostBySeq.ContainsKey($seq)){throw "The authority published seq $seq twice."}
        $hostBySeq[$seq]=$row
        if($row.childClip -cne 'attack_vfx'){throw "Authority row seq=$seq names child clip '$($row.childClip)' instead of attack_vfx."}
        if([string]::IsNullOrEmpty([string]$row.rootClip)){throw "Authority row seq=$seq has no root clip; the root animator must really be playing."}
        if($row.childClip -ceq $row.rootClip){throw "Authority row seq=$seq uses the root clip as the child phase (0x10 substitution)."}
    }
    $hostRowsByWave=@{}
    foreach($row in $hostRows){$w=[int]$row.wave;if($w -ge 0){$hostRowsByWave[$w]=[int]$hostRowsByWave[$w]+1}}
    for($waveIndex=0;$waveIndex -lt $Waves;$waveIndex++){
        $waveRows=[int]$hostRowsByWave[$waveIndex]
        if($waveRows -lt $perWaveRowMin){
            throw "Authority wave $waveIndex recorded only $waveRows child-phase row(s); the 0xC4 row-rate bound is $perWaveRowMin."}}
    foreach($entry in @($a.waveEntries)){
        if([int]$entry.frameIndex -ne 0){throw "Authority wave $($entry.wave) entry starts at child frame $($entry.frameIndex), not 0."}
        if($entry.clip -cne 'attack_vfx'){throw "Authority wave $($entry.wave) entry names '$($entry.clip)', not attack_vfx."}
        if($entry.rootClip -cne 'attack'){throw "Authority wave $($entry.wave) entry has root clip '$($entry.rootClip)', not attack."}
    }
    foreach($peer in @($a,$b)){
        if([int]$peer.rootEqualsChildSamples -ne 0 -or [int]$peer.wrongChildClipSamples -ne 0 -or
            [int]$peer.wrongRootClipSamples -ne 0){throw "Peer $($peer.role) sampled a substituted/wrong child or root clip."}
        if([int]$peer.childVisibleSamples -lt 1){throw "Peer $($peer.role) never sampled the vfx child as visible."}
        if([int]$peer.childOnScreenSamples -lt 1){throw "Peer $($peer.role) never projected the vfx child inside the camera viewport."}
        if([int]$peer.rowDrops -ne 0){throw "Peer $($peer.role) truncated its child-phase rows (rowDrops=$($peer.rowDrops))."}
        if([int]$peer.frameRowDrops -ne 0){throw "Peer $($peer.role) truncated its window frame rows (frameRowDrops=$($peer.frameRowDrops))."}
        $captures=@($peer.captures|Where-Object {[long]$_.bytes -gt 0})
        if($captures.Count -lt 1){throw "Peer $($peer.role) kept no screenshot that landed on disk."}
        foreach($capture in $captures){
            if($capture.file -notmatch '^[a-zA-Z0-9_-]+\.png$'){throw "Peer $($peer.role) capture name '$($capture.file)' is not a legal unique name."}
            if([string]$capture.sha256 -notmatch '^[0-9A-F]{64}$'){throw "Peer $($peer.role) capture '$($capture.file)' carries no sha256."}
        }
        if([int]$peer.windowFrames -lt 1 -or [int]$peer.frames -lt 1){throw "Peer $($peer.role) sampled no window frame."}
        foreach($key in @('p50Ms','p95Ms','p99Ms','maximumMs','gc0','framesOver50')){
            if($null -eq $peer.$key){throw "Peer $($peer.role) published no performance reading '$key'."}
        }
        $counters=$peer.counters
        foreach($key in @('received','applied','staleSeq','unknownPath','unknownClip','missingActor')){
            if($null -eq $counters.$key){throw "Peer $($peer.role) published no '$key' counter."}
        }
    }
    # ---- client: only what the product applied; every authority wave entry must be present.
    $appliedRows=@($b.appliedRows)
    if($appliedRows.Count -lt $rowMin){
        throw "The client recorded only $($appliedRows.Count) applied child-phase rows for $Waves wave(s); the 0xC4 row-rate bound is $rowMin (per wave=$perWaveRowMin)."}
    $clientBySeq=@{}
    foreach($row in $appliedRows){
        $seq=[string]$row.seq
        if($clientBySeq.ContainsKey($seq)){throw "The client published seq $seq twice."}
        $clientBySeq[$seq]=$row
        if($row.childClip -cne 'attack_vfx'){throw "Client row seq=$seq names child clip '$($row.childClip)' instead of attack_vfx."}
        if([string]::IsNullOrEmpty([string]$row.rootClip)){throw "Client row seq=$seq has no root clip; the replica root animator must really be playing."}
        if($row.childClip -ceq $row.rootClip){throw "Client row seq=$seq uses the root clip as the child phase (0x10 substitution)."}
    }
    $appliedRowsByWave=@{}
    foreach($row in $appliedRows){$w=[int]$row.wave;if($w -ge 0){$appliedRowsByWave[$w]=[int]$appliedRowsByWave[$w]+1}}
    for($waveIndex=0;$waveIndex -lt $Waves;$waveIndex++){
        $waveRows=[int]$appliedRowsByWave[$waveIndex]
        if($waveRows -lt $perWaveRowMin){
            throw "Client wave $waveIndex recorded only $waveRows applied child-phase row(s); the 0xC4 row-rate bound is $perWaveRowMin."}}
    $common=0;$latencyOver=0;$frameOver=0;$entryMissing=0;$frameOverBudget=0
    foreach($seq in @($hostBySeq.Keys)){
        if(-not $clientBySeq.ContainsKey($seq)){continue}
        $common++
        $host=$hostBySeq[$seq];$applied=$clientBySeq[$seq]
        if($host.childClip -cne $applied.childClip){throw "seq=$seq child clip differs across peers ('$($host.childClip)' vs '$($applied.childClip)')."}
        if([math]::Abs([int]$host.frame - [int]$applied.frame) -gt 2){
            throw "seq=$seq child frame differs by more than 2 ($($host.frame) vs $($applied.frame))."}
        $latency=[int]$applied.latencyMs
        if($latency -gt 500){$latencyOver++}
        if($latency -lt -50){throw "seq=$seq applied before the host send time (latencyMs=$latency)."}
        $frameDelta=[int]$applied.waveFrame - [int]$host.waveFrame
        if($frameDelta -gt 30){$frameOver++}
        if($frameDelta -lt -5){$frameOverBudget++}
    }
    if($common -lt $rowMin){throw "Only $common seq row(s) joined across the peers for $Waves wave(s); the 0xC4 row-rate bound is $rowMin."}
    if($latencyOver -ne 0){throw "$latencyOver joined row(s) exceeded the 500 ms host->apply budget."}
    if($frameOver -ne 0){throw "$frameOver joined row(s) exceeded the 30-frame host->apply budget."}
    if($frameOverBudget -ne 0){throw "$frameOverBudget joined row(s) arrived more than 5 frames before the host wave frame (negative latency)."}
    foreach($entry in @($a.waveEntries)){
        $seq=[string]$entry.seq
        if(-not $clientBySeq.ContainsKey($seq)){$entryMissing++}
    }
    if($entryMissing -ne 0){throw "$entryMissing authority wave entry seq row(s) never appear in the client applied rows."}
    if([int]$b.clientWaves -lt $Waves){throw "The client observed $($b.clientWaves) applied wave entries instead of $Waves."}
    foreach($entry in @($b.waveEntries)){
        if($entry.clip -cne 'attack_vfx'){throw "Applied wave $($entry.wave) entry names '$($entry.clip)', not attack_vfx."}
        if($entry.rootClip -cne 'attack'){throw "Applied wave $($entry.wave) entry has root clip '$($entry.rootClip)', not attack."}
    }
    foreach($peer in @($a,$b)){
        if([int]$peer.rootAttackSamples -lt 1){throw "Peer $($peer.role) never sampled the root 'attack' clip."}
        if([int]$peer.childClipSamples -lt 1){throw "Peer $($peer.role) never sampled the independent 'attack_vfx' child clip."}
    }
    # ---- performance readings are published only; no millisecond threshold is a closing condition.
    $receipt.measuredRevision=[int]$a.measuredRevision
    $receipt.opcodeObserved=$expectedOpcode
    $receipt.entry=$binding.entryName;$receipt.enemyGuid=$binding.prefabGuid
    $receipt.childClip=$binding.childClipNames;$receipt.rootClipNames=$binding.rootClipNames
    $receipt.wavesObserved=@($a.waveEntries|ForEach-Object {[int]$_.wave}|Sort-Object)
    $receipt.joinRows=$common;$receipt.hostRows=$hostRows.Count;$receipt.appliedRows=$appliedRows.Count
    $receipt.latencyWorstMs=0
    foreach($seq in @($hostBySeq.Keys)){if($clientBySeq.ContainsKey($seq)){$v=[int]$clientBySeq[$seq].latencyMs;if($v -gt $receipt.latencyWorstMs){$receipt.latencyWorstMs=$v}}}
    $receipt.windowFrames=@{A=[int]$a.windowFrames;B=[int]$b.windowFrames}
    $receipt.p50Ms=@{A=[double]$a.p50Ms;B=[double]$b.p50Ms}
    $receipt.p95Ms=@{A=[double]$a.p95Ms;B=[double]$b.p95Ms}
    $receipt.p99Ms=@{A=[double]$a.p99Ms;B=[double]$b.p99Ms}
    $receipt.maximumMs=@{A=[double]$a.maximumMs;B=[double]$b.maximumMs}
    $receipt.framesOver50=@{A=[int]$a.framesOver50;B=[int]$b.framesOver50}
    $receipt.gc0=@{A=[int]$a.gc0;B=[int]$b.gc0}
    $receipt.childPhaseRows=@{A=$hostRows.Count;B=$appliedRows.Count}
    $receipt.childRowRate=@{perWaveMin=$perWaveRowMin;totalMin=$rowMin;waveFrames=[int]$rate.wave_frames;heartbeatFrames=[int]$rate.heartbeat_frames}
    $receipt.childFrameMax=@{A=[int]$a.childFrameMax;B=[int]$b.childFrameMax}
    $receipt.childFrameSamples=@{A=[int]$a.childFrameSamples;B=[int]$b.childFrameSamples}
    $receipt.childStimulus=$a.childStimulus
    $receipt.peerSummaries=@($a,$b)
    $receipt.status='NATIVE_OBSERVED_REVIEW_REQUIRED'
}catch{
    $receipt.status='FAIL_NATIVE';$receipt.error=$_.Exception.ToString();throw
}finally{
    $audit=Get-ProbeSaveAudit -Directory $formal -Before $before
    $audit|ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $Out 'save-after-audit.json') -Encoding utf8NoBOM
    $receipt.saveAudit=$audit;$receipt.backup=$backup
    $receipt.backupBytes=[long]((Get-ChildItem -LiteralPath $backup -Recurse -File|Measure-Object Length -Sum).Sum)
    $receipt.remainingGamePids=@(Get-Process -Name EtG -ErrorAction SilentlyContinue|ForEach-Object Id)
    $receipt.completedAt=(Get-Date).ToString('o')
    $receipt|ConvertTo-Json -Depth 22|Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
}
$receipt|ConvertTo-Json -Depth 22
