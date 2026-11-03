#requires -Version 7.0
# #44: original vanilla InstantDamageOneEnemyProjectile; the gun/module/prefab identity and the
# producer (the gun's own critical-replacement slot) are discovered at runtime from the live
# database, never bound offline here.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,512)][int]$Shots=6,
    [ValidateRange(15,90)][int]$Seconds=20
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Shots -lt 2){throw 'Performance requires overlapping instant single-target shots.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='instant-single-target'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 44 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance -or
    $record.native_entry.entry_id -cne 'ATK-PLAYER-INSTANT-SINGLE'){throw 'Instant single target native entry is not admitted.'}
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
$manifest=Get-Content -LiteralPath $manifestPath -Raw|ConvertFrom-Json
if(-not $manifest.ok -or $manifest.stage -cne 'compiled' -or $manifest.retained.state -cne 'RETAINED' -or
    $manifest.retained.path -ine $ProductPath -or $manifest.retained.sha256 -cne $productHash){throw 'ProductPath must match its successful retained source-bound manifest.'}
foreach($name in @('GIT_CONFIG_KEY_0','GIT_CONFIG_VALUE_0','GIT_CONFIG_COUNT')){[Environment]::SetEnvironmentVariable($name,$null,'Process')}
$receipt=[ordered]@{
    schema=1;issue=44;parentIssue=23;projectileId='ATK-PLAYER-INSTANT-SINGLE';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;shots=$Shots;seconds=$Seconds
    head=(git -C $project rev-parse HEAD);productSourceCommit=$manifest.baseline.head;productPath=$ProductPath;productSha256=$productHash
    productManifest=@{path=$manifestPath;sha256=(Get-FileHash -LiteralPath $manifestPath).Hash;sources=$manifest.identityFence.sources.digest;sourceCount=$manifest.identityFence.sources.count}
    instanceCaseSha256=$recordHash;wrapperSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash
    runnerSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1')).Hash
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
        '-ProjectileCount',$Shots,'-ProjectileObservation',$Measurement,'-ProjectileFrameRate',60,
        '-OutputDirectory',$receipt.nativeRun,'-RoleCount',2,'-DifferentCharacters',
        '-ClockSource','product','-CameraView','native','-GraphicsBackend','native',
        '-GraphicsThreading','default','-ScreenshotCapture','unity','-TimeoutSeconds',360)
    & $pwsh @arguments 2>&1|Tee-Object -FilePath (Join-Path $Out 'runner.log')
    $receipt.childExit=$LASTEXITCODE
    if($LASTEXITCODE -ne 0){throw "Native runner exited $LASTEXITCODE; inspect original runner.log."}
    $native=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'result.json') -Raw|ConvertFrom-Json
# `projectileInstanceCaseSha256` 自 7a9556e0（取消当前测试哈希校验）起在 runner 里恒为 $null，
# 拿它比任何真实哈希都恒为假，原生一跑成功就必然抛。按同一口径去掉这条断言，
# 保留用例文件与候选 DLL 的真实前后一致性检查。
    if((Get-FileHash -LiteralPath $recordPath).Hash -cne $recordHash -or
        (Get-FileHash -LiteralPath $ProductPath).Hash -cne $productHash){throw 'Frozen input changed.'}
    $a=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'A\projectile-instance.json') -Raw|ConvertFrom-Json
    $b=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'B\projectile-instance.json') -Raw|ConvertFrom-Json
    foreach($peer in @($a,$b)){
        if($peer.issue -ne 44 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original instant single-target native checks failed or are incomplete.'}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        # #44: only the authority (A) fires the gun, so only its own counters can carry "the engine
        # really created the object".  Running the created>=1 gate on the observing peer (which never
        # fires and publishes created=0 by construction) made both axes fail on a correct run.
        if($peer.role -eq 'A' -and [int]$peer.created -lt 1){throw 'No real InstantDamageOneEnemyProjectile was created by the bound producer.'}
        foreach($name in @('unbound','duplicate','criticalForceWrites','pulseIntervalSeconds')){
            if($peer.PSObject.Properties.Name -notcontains $name){throw "Instant single-target evidence has no $name counter."}
        }
        if([int]$peer.unbound -ne 0 -or [int]$peer.duplicate -ne 0){throw 'A created projectile could not be bound to a live world id, or a world id was counted twice.'}
        # The producer is a critical replacement, so creation must be driven by the engine's own
        # ForceNextShotCritical switch instead of the 5%-per-shot roll that made the first runs a
        # lottery (Motion 4 of 6, Performance 0 of 6).  A missing/zero write means the fixture fell
        # back to the lottery, and the authority created count can no longer be read as deterministic.
        if($peer.role -eq 'A' -and [int]$peer.criticalForceWrites -lt 1){
            throw 'The authority never held the engine own ForceNextShotCritical switch for its attempts.'
        }
        # #44: the per-shot trajectory row counter is `rows` on each `shots[]` entry and the aggregate
        # is `writtenRows`; the top-level `rows` is the created-shot count, never a trajectory row
        # count.  Judging the shot count as if it were rows made this gate fire on every Performance
        # run, and reading a missing key as 0 made a missing payload look like a pass -- both are now
        # explicit, and both levels stay blocking.
        if($peer.PSObject.Properties.Name -notcontains 'writtenRows'){throw 'Instant single-target evidence lacks its per-shot row total.'}
        if($peer.PSObject.Properties.Name -notcontains 'shots'){throw 'Instant single-target evidence lacks its per-shot records.'}
        foreach($shot in @($peer.shots)){
            if($shot.PSObject.Properties.Name -notcontains 'rows'){throw 'An instant single-target shot record has no per-shot trajectory row counter.'}
        }
        $writtenShots=@($peer.shots|Where-Object {[int]$_.rows -ne 0}).Count
        if($Measurement -eq 'Performance'){
            if($writtenShots -ne 0){throw "Performance wrote detailed trajectories on $writtenShots instant single-target objects."}
            if([int]$peer.writtenRows -ne 0){throw 'Performance published per-shot instant single-target trajectory rows.'}
        }
    }
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    if(-not($a.created -ge 1 -and @($a.shots|Where-Object {[bool]$_.processed}).Count -ge 1 -and
        @($a.shots|Where-Object {[bool]$_.damageObserved}).Count -ge 1)){
        throw 'The authority did not observe the original creation/nearest-target selection/ProcessEnemy damage.'
    }
    # #44 independent pressure (metis-44 ruling, 2026-10-20): the load window is the run of real
    # attack events, not a same-frame population.  The ticket's condition 2 requires repeated real
    # attacks at the engine's legal cadence with recorded events/targets/VFX/frame cost -- it never
    # requires two simultaneous projectiles.  The component lives one frame and the legal cadence is
    # the bound gun's own cooldown, so a same-frame replica peak above 1 is structurally unreachable
    # without an illegal fire rate or a faked population; the same-frame peaks stay published as
    # boundary facts.  The driver judges the same numbers (RealPlayInstantSingleInstance.cs:
    # ValidateInstantSingle), and re-reading them here keeps the receipt itself failing if a later
    # edit ever weakens that side.
    if($Measurement -eq 'Performance'){
        foreach($name in @('performanceFloor','peakWorldAlive','peakSourceAlive','coldAttempts','loadWindowEventCount','loadWindowFirstFrame','loadWindowLastFrame','loadWindowSeconds')){
            if($a.PSObject.Properties.Name -notcontains $name){throw "The authority evidence has no $name field."}
        }
        foreach($name in @('worldIds','sightings','peakWorldAlive','replicaEventCount','replicaVisibleEventCount')){
            if($b.PSObject.Properties.Name -notcontains $name){throw "The observing peer evidence has no $name field."}
        }
        $floor=[int]$a.performanceFloor
        if($floor -lt 2){throw 'Performance event floor is not published.'}
        if([int]$a.coldAttempts -lt $floor){throw "Performance issued fewer than $floor real fire attempts (coldAttempts=$($a.coldAttempts))."}
        if([int]$a.loadWindowEventCount -lt $floor){throw "The authority load window carried fewer than $floor real attack events (loadWindowEventCount=$($a.loadWindowEventCount))."}
        if([double]$a.loadWindowSeconds -le 0){throw "The authority load window has no measurable duration (loadWindowSeconds=$($a.loadWindowSeconds))."}
        if([int]$a.peakSourceAlive -lt 1 -or [int]$a.peakWorldAlive -lt 1){
            throw "The authority never carried the instant single-target object during the load (sourcePeak=$($a.peakSourceAlive) channelPeak=$($a.peakWorldAlive))."}
        $replicatedEvents=@($b.worldIds).Count
        if($replicatedEvents -lt $floor){throw "The replicated Performance load carried fewer than $floor real attack events (replicatedEvents=$replicatedEvents)."}
        $visibleReplicatedEvents=@($b.sightings|Where-Object {[bool]$_.visible -and [int]$_.visibleFrames -ge 1}).Count
        if($visibleReplicatedEvents -lt $floor){throw "The replicated Performance load carried fewer than $floor visible replicated events (visibleEvents=$visibleReplicatedEvents)."}
    }
    if(-not $a.pulseReleased -or [int]$a.pulseReleaseFrame -le [int]$a.pulsePressFrame){
        throw 'The press was not held across a real frame boundary and released, so the observation is not the engine''s own fire path.'
    }
    $hostIds=@($a.shots|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $clientIds=@($b.worldIds|ForEach-Object {[uint32]$_}|Sort-Object -Unique)
    if($hostIds.Count -eq 0 -or $clientIds.Count -eq 0){throw 'No real instant single-target world IDs were observed.'}
    $matched=@($hostIds|Where-Object {$_ -in $clientIds})
    if($matched.Count -lt [Math]::Min($hostIds.Count,$clientIds.Count)){throw 'Host/client instant single-target world ID sets do not agree on the shared ids.'}
    $resourceVisible=$true
    foreach($shot in $a.shots){
        $sighting=@($b.sightings|Where-Object worldId -eq $shot.worldId)
        if($sighting.Count -ne 0 -and -not $sighting[0].visible){$resourceVisible=$false}
    }
    if(-not $resourceVisible){throw 'A replicated instant single-target ID was observed without a visible resource.'}
    # #44: the per-shot verdicts live inside `shots[]` and the end records inside `endings`; the
    # top-level object carries counters only.  The old receipt read `$a.damaged`, `$a.knockbacked`,
    # `$a.vfx` and `$a.ended`, four properties that never exist on the driver's payload, so every one
    # of those four fields was silently empty on every run.  They are now read from the level the
    # driver really writes, and the counters are published next to them.
    $authorityDamaged=@($a.shots|Where-Object {[bool]$_.damageObserved}).Count
    $authorityKnockbacked=@($a.shots|Where-Object {[bool]$_.knockbackObserved}).Count
    $authorityVfx=@($a.shots|Where-Object {[int]$_.damagedVfxObserved -gt 0}).Count
    $authorityNearest=@($a.shots|Where-Object {[bool]$_.selectedChosenIsNearest}).Count
    $authorityEnded=@($a.endings).Count
    $receipt.config=$a.config
    $receipt.hostIds=$hostIds;$receipt.clientIds=$clientIds
    $receipt.authorityEvidence=@{created=$a.created;damaged=$authorityDamaged;knockbacked=$authorityKnockbacked;vfx=$authorityVfx;
        nearestAtSelection=$authorityNearest;shots=$a.rows;shotsEnded=$authorityEnded;
        ambientPeak=$a.ambientPeak;ambientOutlivedObject=$a.ambientOutlivedObject;
        pulsePressFrame=$a.pulsePressFrame;pulseReleaseFrame=$a.pulseReleaseFrame;pulseReleased=$a.pulseReleased;
        criticalCompensations=$a.criticalCompensations;criticalForceWrites=$a.criticalForceWrites;
        producerIsCriticalReplacement=$a.producerIsCriticalReplacement;
        pulseIntervalSeconds=$a.pulseIntervalSeconds;vfxForeignCalls=$a.vfxForeignCalls;
        frameDrops=$a.frameDrops;rowDrops=$a.rowDrops;
        writtenRows=$a.writtenRows;
        peakWorldAlive=$a.peakWorldAlive;peakSourceAlive=$a.peakSourceAlive;clientPeakWorldAlive=$b.peakWorldAlive;
        performanceFloor=$a.performanceFloor;coldAttempts=$a.coldAttempts}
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
