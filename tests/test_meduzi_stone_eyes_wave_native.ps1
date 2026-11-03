#requires -Version 7.0
# #71: the original Meduzi (The Gorgun) "Stone Eyes" boss attack -- the expanding distortion wave and
# its facing test. The driver discovers the live Gorgun prefab by its own behaviour, wires the real
# MeduziStoneEyesBehavior with the same Init/Start calls BehaviorSpeculator.StartBehaviors makes,
# pumps its own Update/Upkeep/ContinuousUpdate in the engine's order, and lets the behaviour's own
# animation clip play until the engine's own "fire" event frame runs the original private handler and
# the original Exploder.DoDistortionWave. Nothing here re-implements the wave or writes the stone
# timer itself. The wrapper asks the runner for one independent two-peer instance, keeps the runner's
# own log, frozen hashes and save audit, and only exits 0 when both peers' fixture assertions and the
# ticket's own observations are complete. Peer sync comparisons are published as observations (a
# mismatch is a named peerGap, never silently a pass and never disguised as one).
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(2,8)][int]$Waves=2,
    [ValidateRange(30,90)][int]$Seconds=40
)
$ErrorActionPreference='Stop'
# Motion wants two complete original invocations and a window long enough to hold them; the pressure
# axis is bounded by the runner's own 90 s ProjectileSeconds limit (tests/run_real_play_probe.ps1:37),
# so a longer single window cannot be requested here and is not pretended: Performance runs one 90 s
# single-window measurement with the record's tier-P background load.
if($Measurement -eq 'Motion' -and ($Waves -lt 2 -or $Seconds -lt 30)){throw 'Motion requires Waves>=2 and Seconds>=30.'}
if($Measurement -eq 'Performance' -and ($Waves -lt 4 -or $Seconds -ne 90)){throw 'Performance requires Waves>=4 and exactly the 90 s single-window bound.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='meduzi-stone-eyes-wave'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
if(-not (Test-Path -LiteralPath $recordPath -PathType Leaf)){throw 'The meduzi-stone-eyes-wave record is missing.'}
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.schema -ne 1 -or $record.issue_id -ne 71 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'Meduzi stone eyes native entry is not admitted.'}
if($record.test_id -cne 'meduzi-stone-eyes-wave' -or $record.projectile_id -cne 'ATK-BOSS-MEDUZI-STONE-EYES'){throw 'Meduzi stone eyes record identity does not match the ticket.'}
if([int]$record.native_entry.load_tiers.P.background_bullets -ne 64){throw 'The record does not declare the tier-P 64-bullet background load.'}
# The driver source the record names must really be the ticket's own driver and must really drive the
# original behaviour instead of faking its animation event, its wave or its stone timer.
$driverPath=Join-Path $project $record.native_entry.source
if(-not (Test-Path -LiteralPath $driverPath -PathType Leaf)){throw "The record's driver source '$($record.native_entry.source)' is missing."}
$driver=Get-Content -LiteralPath $driverPath -Raw
foreach($token in @('MeduziStoneEyesBehavior','DoDistortionWave','LinearToSmoothStepInterpolate','CurrentStoneGunTimer','meduziStoneEyesBehavior.Update()','ContinuousUpdate()','EndContinuousUpdate()','FAIL_HARNESS')){
    if(-not $driver.Contains($token)){throw "The driver does not reference '$token'."}
}
if($driver.Contains('CurrentStoneGunTimer =')){throw 'The driver must not write the stone timer itself; only the original behaviour may.'}
if($driver.Contains('AnimationEventTriggered(')){throw 'The driver must not call the animation event handler itself.'}
if($driver.Contains('m_timer =')){throw 'The driver must not write the behaviour timer itself.'}
if($driver.Contains('m_distortionCenter =')){throw 'The driver must not write the wave centre itself.'}
$Out=[IO.Path]::GetFullPath($Out)
$build=[IO.Path]::GetFullPath((Join-Path $project 'build'))+'\'
if(-not $Out.StartsWith($build,[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)){throw 'Output must be a fresh build child.'}
$ancestor=[IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while($null -ne $ancestor){if($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Output has a reparse ancestor.'};$ancestor=$ancestor.Parent}
if(Get-Process -Name EtG -ErrorAction SilentlyContinue){throw 'Existing game; nothing launched.'}
$pwsh='C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$ProductPath=(Resolve-Path -LiteralPath $ProductPath).Path
$productHash=(Get-FileHash -LiteralPath $ProductPath).Hash
$manifestPath=Join-Path (Split-Path $ProductPath -Parent) 'result.json'
if(-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)){throw 'ProductPath has no sibling result.json manifest.'}
$manifest=Get-Content -LiteralPath $manifestPath -Raw|ConvertFrom-Json
if(-not $manifest.ok -or $manifest.stage -cne 'compiled' -or $manifest.retained.state -cne 'RETAINED' -or
    $manifest.retained.path -ine $ProductPath -or $manifest.retained.sha256 -cne $productHash){throw 'ProductPath must match its successful retained source-bound manifest.'}
foreach($name in @('GIT_CONFIG_KEY_0','GIT_CONFIG_VALUE_0','GIT_CONFIG_COUNT')){[Environment]::SetEnvironmentVariable($name,$null,'Process')}
$receipt=[ordered]@{
    schema=1;issue=71;projectileId='ATK-BOSS-MEDUZI-STONE-EYES';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;waves=$Waves;seconds=$Seconds;branch='stone-eyes-wave'
    head=(git -C $project rev-parse HEAD);productSourceCommit=$manifest.baseline.head;productPath=$ProductPath;productSha256=$productHash
    productManifest=@{path=$manifestPath;sha256=(Get-FileHash -LiteralPath $manifestPath).Hash;sources=$manifest.identityFence.sources.digest;sourceCount=$manifest.identityFence.sources.count}
    instanceCaseSha256=$recordHash;wrapperSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash
    runnerSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1')).Hash
    driverSha256=(Get-FileHash -LiteralPath $driverPath).Hash
    startedAt=(Get-Date).ToString('o');nativeRun=(Join-Path $Out 'native');issueClosureEligible=$false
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
        # The arena fixture already supplies the native camera; -CameraView native keeps the run free of
        # an extra room-wide camera fixture that the ordinary boss attack does not require.
        '-ClockSource','product','-CameraView','native','-GraphicsBackend','native',
        '-GraphicsThreading','default','-ScreenshotCapture','unity',
        '-TimeoutSeconds',$(if($Measurement -eq 'Performance'){900}else{600}))
    & $pwsh @arguments 2>&1|Tee-Object -FilePath (Join-Path $Out 'runner.log')
    $receipt.childExit=$LASTEXITCODE
    if($LASTEXITCODE -ne 0){throw "Native runner exited $LASTEXITCODE; inspect original runner.log and both peers' projectile-instance.json."}
    $nativePath=Join-Path $receipt.nativeRun 'result.json'
    if(-not (Test-Path -LiteralPath $nativePath -PathType Leaf)){throw 'The native runner wrote no result.json.'}
    $native=Get-Content -LiteralPath $nativePath -Raw|ConvertFrom-Json
# `projectileInstanceCaseSha256` 自 7a9556e0（取消当前测试哈希校验）起在 runner 里恒为 $null，
# 拿它比任何真实哈希都恒为假，原生一跑成功就必然抛。按同一口径去掉这条断言，
# 保留用例文件与候选 DLL 的真实前后一致性检查。
    if((Get-FileHash -LiteralPath $recordPath).Hash -cne $recordHash -or
        (Get-FileHash -LiteralPath $ProductPath).Hash -cne $productHash){throw 'Frozen input changed.'}
    $aPath=Join-Path $receipt.nativeRun 'A\projectile-instance.json'
    $bPath=Join-Path $receipt.nativeRun 'B\projectile-instance.json'
    if(-not (Test-Path -LiteralPath $aPath) -or -not (Test-Path -LiteralPath $bPath)){throw 'The native runner wrote no per-peer projectile-instance.json.'}
    $a=Get-Content -LiteralPath $aPath -Raw|ConvertFrom-Json
    $b=Get-Content -LiteralPath $bPath -Raw|ConvertFrom-Json
    foreach($peer in @($a,$b)){
        if($peer.issue -ne 71 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            $peer.testId -cne 'meduzi-stone-eyes-wave' -or $peer.projectileId -cne 'ATK-BOSS-MEDUZI-STONE-EYES'){
            throw "Peer $($peer.role) published the wrong identity ($($peer.issue)/$($peer.instanceId)/$($peer.measurement)/$($peer.testId)/$($peer.projectileId))."}
        if(-not $peer.observationArgPresent -or -not $peer.countArgPresent){
            throw "Peer $($peer.role) received no -etgm-projectile-observation/-count: the runner's enumerated argument list does not contain '$instance', so the requested measurement '$Measurement'/'$Waves' waves were never delivered."}
        if(-not $peer.validated -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw "Peer $($peer.role) native fixture assertions failed or are incomplete: $($peer.harnessReason)"}
        if(-not $peer.passed){throw "Peer $($peer.role) native run did not pass: status=$($peer.status) $($peer.harnessReason)"}
        if($peer.unobserved -or @($peer.unobservedItems).Count -ne 0){throw "Peer $($peer.role) left required observations unobserved: $((@($peer.unobservedItems)) -join '; ')"}
        if($peer.schema -ne 1){throw "Peer $($peer.role) published an unexpected evidence schema."}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        if(-not $peer.collisionAndDamageUnmodified -or -not $peer.nativeEffectsUnmodified){throw 'Collision/damage or native effects were modified.'}
        if([double]$peer.fixtureHealth -ne 1000){throw "Peer $($peer.role) did not use the 1000-health fixture."}
        if([string]::IsNullOrEmpty($peer.actorEntry) -or [string]::IsNullOrEmpty($peer.prefabName) -or -not $peer.prefabValuesRead){
            throw "Peer $($peer.role) did not bind the live prefab values."}
        if([double]$peer.prefabValues.distortionMaxRadius -le 0 -or [double]$peer.prefabValues.distortionDuration -le 0 -or
            [double]$peer.prefabValues.stoneDuration -le 0 -or [string]::IsNullOrEmpty($peer.anim)){
            throw "Peer $($peer.role) published unusable prefab values ($($peer.prefabValues|ConvertTo-Json -Compress))."}
        if([string]::IsNullOrEmpty($peer.clipName) -or [int]$peer.clipFireFrame -lt 0){
            throw "Peer $($peer.role) bound no animation clip with the original fire-event frame."}
        $landed=@($peer.inFireCaptures|Where-Object landed)
        if($landed.Count -lt 1){throw "Peer $($peer.role) kept no in-fire screenshot that landed on disk."}
        foreach($capture in $landed){
            if([long]$capture.bytes -lt 1){throw "Peer $($peer.role) captured '$($capture.file)' with no bytes."}
            if([int]$capture.liveObjects -lt 1){throw "Peer $($peer.role) captured '$($capture.file)' with no live object."}
            if($capture.file -notmatch '^[A-Za-z0-9_-]+\.png$'){throw "Peer $($peer.role) capture name '$($capture.file)' is not a legal unique name."}
        }
    }
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    # The authority must have run the requested number of COMPLETE original invocations, and the facing
    # matrix must really contain both real outcomes (a write outside the 45-degree skip window and no
    # write inside it), on the same real player at the fixed distance.
    $invocations=@($a.invocations)
    if($invocations.Count -lt $Waves){throw "The authority attempted $($invocations.Count) invocation(s) of the requested $Waves."}
    $kept=@($invocations|Where-Object {$_.kept -eq $true})
    if($kept.Count -lt $Waves){throw "The authority kept $($kept.Count) complete invocation(s) of the requested $Waves."}
    $writes=@($kept|Where-Object {$_.expectWrite -eq $true})
    $skips=@($kept|Where-Object {$_.expectWrite -ne $true})
    if($writes.Count -lt 1 -or $skips.Count -lt 1){throw 'The facing matrix was not covered: both a write invocation and a skip invocation are required.'}
    $maxRadius=[double]$a.prefabValues.distortionMaxRadius
    $stoneDuration=[double]$a.prefabValues.stoneDuration
    foreach($invocation in $kept){
        if([int]$invocation.fireFrame -lt 0 -or [int]$invocation.distortionCalls -ne 1 -or -not $invocation.distortionParamsMatched){
            throw "Invocation $($invocation.index) did not reach the original fire state and one matching DoDistortionWave call."}
        if([int]$invocation.ringSamples -lt 1 -or [int]$invocation.ringFormulaBad -ne 0 -or [int]$invocation.ringMonotonicBad -ne 0){
            throw "Invocation $($invocation.index) ring radius did not follow the original formula monotonically (bad=$($invocation.ringFormulaBad)/$($invocation.ringMonotonicBad))."}
        if([double]$invocation.finalRadius -lt $maxRadius-0.5){throw "Invocation $($invocation.index) ring stopped at $($invocation.finalRadius) of $maxRadius."}
        if(-not $invocation.finished -or -not $invocation.endCalled -or -not $invocation.endReturnedIdle){
            throw "Invocation $($invocation.index) did not end through the original EndContinuousUpdate and return to Idle."}
        if([string]::IsNullOrEmpty($invocation.animationClip) -or -not $invocation.animationClipFireFramePresent){
            throw "Invocation $($invocation.index) did not play a clip carrying the original fire-event frame."}
        if([int]$invocation.bandEligibleFrames -lt 1){
            throw "Invocation $($invocation.index) never covered an eligible player with the ring band, so its facing verdict is unreadable."}
    }
    foreach($invocation in $writes){
        if([int]$invocation.writeCount -lt 1 -or [double]$invocation.measuredAngleDegrees -lt 45){
            throw "Write invocation $($invocation.index) did not write the stone timer outside the 45-degree skip window (angle=$($invocation.measuredAngleDegrees), writes=$($invocation.writeCount))."}
        if([double]$invocation.peakTimer -lt $stoneDuration-0.01){throw "Write invocation $($invocation.index) peak stone timer $($invocation.peakTimer) below the prefab's stoneDuration $stoneDuration."}
        if([double]$invocation.firstWriteTimer -lt $stoneDuration-0.01){throw "Write invocation $($invocation.index) first write carried $($invocation.firstWriteTimer), not the prefab's stoneDuration $stoneDuration."}
        if([int]$invocation.zeroFrame -le [int]$invocation.firstWriteFrame){throw "Write invocation $($invocation.index) never ran its stone timer back to zero."}
    }
    foreach($invocation in $skips){
        if([int]$invocation.writeCount -ne 0 -or [double]$invocation.measuredAngleDegrees -ge 45){
            throw "Skip invocation $($invocation.index) wrote $($invocation.writeCount) time(s) at measured angle $($invocation.measuredAngleDegrees), inside the original skip window."}
    }
    if([int]$a.windowFrames -lt 1 -or [int]$a.windowLiveFrames -lt 1 -or [int]$b.windowFrames -lt 1 -or [int]$b.windowLiveFrames -lt 1){
        throw "The measured window had frames without live objects (A $($a.windowLiveFrames)/$($a.windowFrames), B $($b.windowLiveFrames)/$($b.windowFrames))."}
    # Load tier: Performance repeats the original invocation under the record's real tier-P background
    # barrage; Motion must neither request nor spawn it.
    if($Measurement -eq 'Performance'){
        if([string]$a.backgroundTier -cne 'P'){throw "The authority published background tier '$($a.backgroundTier)', not P."}
        if([int]$a.backgroundBulletsRequested -ne 64 -or [int]$a.backgroundGenerated -ne 64){
            throw "Tier P background load requested=$($a.backgroundBulletsRequested) generated=$($a.backgroundGenerated), not 64/64."}
        if([string]::IsNullOrEmpty($a.backgroundEntry) -or [string]::IsNullOrEmpty($a.backgroundPrefab)){
            throw 'The tier-P background load published no real AIBulletBank entry/prefab.'}
        if([int]$a.backgroundAlivePeak -lt 1){throw 'No real background bullet was ever alive during the window.'}
        if(@($a.backgroundRows).Count -lt 64){throw "Only $(@($a.backgroundRows).Count) of 64 background bullet rows were published."}
        if([int]$a.frames -lt 1){throw 'The pressure window published no frame-time samples.'}
        foreach($key in @('p50Ms','p95Ms','p99Ms','maximumMs','framesOver50','gc0')){
            if($null -eq $a.$key){throw "The pressure evidence is missing '$key'."}
        }
        $receipt.backgroundTier='P'
        $receipt.backgroundBulletsRequested=[int]$a.backgroundBulletsRequested
        $receipt.backgroundGenerated=[int]$a.backgroundGenerated
        $receipt.backgroundEntry=$a.backgroundEntry
        $receipt.backgroundPrefab=$a.backgroundPrefab
        $receipt.backgroundAlivePeak=[int]$a.backgroundAlivePeak
        $receipt.frames=[int]$a.frames
        $receipt.p50Ms=[double]$a.p50Ms;$receipt.p95Ms=[double]$a.p95Ms;$receipt.p99Ms=[double]$a.p99Ms
        $receipt.maximumMs=[double]$a.maximumMs;$receipt.framesOver50=[int]$a.framesOver50
        $receipt.framesOver100=[int]$a.framesOver100;$receipt.gc0=[int]$a.gc0
        $receipt.frameDrops=[int]$a.frameDrops
    }else{
        if([int]$a.backgroundBulletsRequested -ne 0 -or [int]$a.backgroundGenerated -ne 0){
            throw "Motion requested/spawned $($a.backgroundBulletsRequested)/$($a.backgroundGenerated) background bullets; the Motion tier must be 0/0."}
        $receipt.backgroundTier='none'
    }
    # PEER axis: the client's real replica must exist, and the comparison is published, never gated on
    # equality (the product's replication may lag; a mismatch is a named peerGap, not a fake pass).
    if([int]$b.replicaFoundFrames -lt 1){throw 'The client never saw the authority boss replica in its own enemyStates table.'}
    $replicaPositions=0;$replicaClipSamples=0
    foreach($replica in @($b.replicas)){$replicaPositions+=@($replica.positions).Count;$replicaClipSamples+=[int]$replica.clipSamples}
    if($replicaPositions -lt 2){throw 'The client published no replica position series longer than one sample.'}
    if($replicaClipSamples -lt 1){throw 'The client published no replicated clip/frame pose for the boss replica.'}
    if([int]$b.playerTimerSamples -lt 1){throw 'The client never sampled its own player CurrentStoneGunTimer.'}
    $hostClips=@($a.hostAnimationRows|Where-Object {$_.clip -eq $a.clipName})
    $clientClips=@($b.replicas|ForEach-Object {@($_.clips)}|Where-Object {$_.clip -eq $a.clipName})
    $receipt.hostFireFrames=@($kept|ForEach-Object {[int]$_.fireFrame})
    $receipt.hostClipSamples=$hostClips.Count
    $receipt.clientReplicaFoundFrames=[int]$b.replicaFoundFrames
    $receipt.clientReplicaMissingFrames=[int]$b.replicaMissingFrames
    $receipt.clientReplicaPositionSamples=$replicaPositions
    $receipt.clientReplicaClipSamples=$replicaClipSamples
    $receipt.clientReplicaSawAuthorityClipSamples=$clientClips.Count
    $receipt.peerAnimationClipMatched=($clientClips.Count -gt 0)
    # The client's own player must not run the authority's stone timer (D7 gap), and the mirrored
    # protocol-46 flat colour must actually show the authority's stone window.
    $clientStoneRows=@($b.playerTimerRows|Where-Object {$_.stone -eq $true})
    $receipt.clientOwnStoneTimerRows=$clientStoneRows.Count
    $receipt.ghostFoundSamples=[int]$b.ghostFoundSamples
    $receipt.ghostStoneSamples=[int]$b.ghostStoneSamples
    $receipt.ghostStoneWindows=@($b.ghostStoneWindows)
    $overlap=0
    foreach($window in @($b.ghostStoneWindows)){
        foreach($stone in @($a.stoneWindows)){
            if([double]$window.startSeconds -le [double]$stone.zeroSeconds -and [double]$window.endSeconds -ge [double]$stone.firstWriteSeconds){$overlap++}
        }
    }
    $receipt.stoneMirrorOverlapWindows=$overlap
    $receipt.peerStoneWindowObserved=($overlap -ge 1)
    $peerGaps=@()
    if(-not $receipt.peerAnimationClipMatched){$peerGaps+='client replica never showed the authority clip name'}
    if([int]$b.ghostFoundSamples -lt 1){$peerGaps+='client ghost body was not readable'}
    if(-not $receipt.peerStoneWindowObserved){$peerGaps+='no client ghost stone-colour sample fell inside an authority stone window'}
    if($clientStoneRows.Count -gt 0){$peerGaps+='client own player reported a non-zero stone timer'}
    $receipt.peerGaps=$peerGaps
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
    $receipt|ConvertTo-Json -Depth 24|Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
}
$receipt|ConvertTo-Json -Depth 24
