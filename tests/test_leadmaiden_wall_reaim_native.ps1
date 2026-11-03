#requires -Version 7.0
# #49: original LeadMaidenSustain1 / SpikeBullet -- the wall stop, the turn to the collision normal,
# the wait to the bullet's own fire tick, the 30-tick re-aim and the re-launch.
# The actor and its AIBulletBank are discovered at runtime from the live EnemyDatabase by the stem of
# the script's own class name plus the bank key the original's own bullet resolves to; the probe never
# constructs a SpikeBullet and never calls Fire itself.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,64)][int]$Groups=1,
    [ValidateRange(15,90)][int]$Seconds=20
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Groups -lt 2){throw 'Performance requires overlapping original volleys.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='leadmaiden-wall-reaim'
$issue=49
$projectileId='PRJ-ENEMY-LEADMAIDEN-SPIKE'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne $issue -or $record.native_entry.admitted -ne $true -or
    $record.native_entry.instance -cne $instance -or $record.test_id -cne $instance){throw 'LeadMaiden wall-reaim native entry is not admitted.'}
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
    schema=1;issue=$issue;projectileId=$projectileId;case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;groups=$Groups;seconds=$Seconds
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
        '-ProjectileCount',$Groups,'-ProjectileObservation',$Measurement,'-ProjectileFrameRate',60,
        '-OutputDirectory',$receipt.nativeRun,'-RoleCount',2,'-DifferentCharacters',
        # The whole-room camera fixture is what puts the source, the walls its twelve directions reach and
        # the re-aimed flight inside one view; the driver publishes whether the fixture really owned the
        # camera.
        '-ClockSource','product','-CameraView','room','-GraphicsBackend','native',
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
        if($peer.issue -ne $issue -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            $peer.projectileId -cne $projectileId -or
            -not $peer.validated -or -not $peer.passed -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original LeadMaiden SpikeBullet native checks failed or are incomplete.'}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        if(-not $peer.collisionAndDamageUnmodified -or -not $peer.nativeEffectsUnmodified){throw 'Collision/damage or native effects were modified.'}
        # Every claim must be answered in its own named group, and a missing observation must be
        # published rather than absorbed into a pass.
        foreach($name in @('objectExists','screenVisible','peersSync','performance')){
            $group=$peer.conclusions.$name
            if($null -eq $group){throw "Peer $($peer.role) published no '$name' conclusion group."}
            if(-not $group.passed){throw "Peer $($peer.role) conclusion group '$name' did not pass."}
            if(@($group.checks).Count -eq 0){throw "Peer $($peer.role) conclusion group '$name' has no checks."}
        }
        if($peer.unobserved -or @($peer.unobservedItems).Count -ne 0){
            throw "Peer $($peer.role) left required observations unobserved: $((@($peer.unobservedItems)) -join '; ')"
        }
        # An uncovered item is a required condition of this ticket that the arena did not produce. It is
        # recorded rather than failed, so it is enforced here: the run reaches no verdict and is refused
        # instead of being read as a pass. The driver no longer routes a LEGITIMATE per-bullet early end
        # here (acceptance item 7 requires those to be recorded separately and never scored as the
        # lifetime); it publishes them in earlyExits instead, which is checked below on its own terms.
        if($peer.uncovered -or @($peer.uncoveredItems).Count -ne 0){
            throw "Peer $($peer.role) reached no verdict for a required condition: $((@($peer.uncoveredItems)) -join '; ')"
        }
        if($peer.schema -ne 1){throw "Peer $($peer.role) published an unexpected evidence schema."}
        # #64's two-axis rule: a Performance run publishes no per-tick trajectory at all, and a Motion run
        # publishes it only for the bounded, named subset the driver states.
        if($Measurement -ceq 'Performance'){
            foreach($round in @($peer.rounds)){
                if(@($round.bullets|Where-Object { @($_.motionRows).Count -ne 0 }).Count -ne 0){
                    throw "Peer $($peer.role) wrote per-tick trajectory rows in a Performance run."}
            }
        }
    }
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    # The bank must have been discovered from the live database, not guessed, and the key it was matched
    # on must be the key the original's own bullet resolves to.
    if($a.bankScanned -lt 1 -or $a.bankMatches -lt 1 -or [string]::IsNullOrEmpty($a.actorEntry) -or
        [string]::IsNullOrEmpty($a.entryStem)){throw 'The original actor/bank was not discovered from the live database.'}
    if($a.bankKey -cne 'default'){throw "The discovered bank key '$($a.bankKey)' is not the key the original's own bullet resolves to."}
    # The observation window must really have contained bullets: a window spent on an empty arena is a
    # harness shortfall and is never a pass.
    if([int]$a.windowFrames -lt 1 -or [int]$a.windowBulletFrames -lt 1){
        throw "The measured window had no frame with live bullets (frames=$($a.windowFrames) withBullets=$($a.windowBulletFrames))."
    }
    if(-not $b.windowCoveredVolley -or [int]$b.windowBulletFrames -lt 1){
        throw "The client observed no frame with a live replicated projectile (withBullets=$($b.windowBulletFrames))."
    }
    # Both peers must have taken a real picture during the firing, not before it.
    foreach($peer in @($a,$b)){
        $landed=@($peer.inFireCaptures|Where-Object landed)
        if($landed.Count -lt 1){throw "Peer $($peer.role) kept no in-fire screenshot that landed on disk."}
        foreach($capture in $landed){
            if([int]$capture.liveProjectiles -lt 1){throw "Peer $($peer.role) captured '$($capture.file)' with no live projectile."}
            if([long]$capture.bytes -lt 1){throw "Peer $($peer.role) captured '$($capture.file)' with no bytes."}
            if($capture.file -notmatch '^[A-Za-z0-9_-]+\.png$'){throw "Peer $($peer.role) capture name '$($capture.file)' is not a legal unique name."}
        }
    }
    # At least one complete original volley of three waves of twelve, because that volley is the only
    # thing that can produce this ticket's bullets.
    $withVolley=@($a.rounds|Where-Object { [int]$_.bulletCount -ge 36 })
    if($withVolley.Count -lt 1){throw "No recorded round fired the original's three waves of twelve bullets."}
    $shots=@($withVolley|ForEach-Object { $_.bullets })
    if($shots.Count -lt 36){throw "Only $($shots.Count) SpikeBullets were recorded."}
    # The original's own 3x12 spawn pattern, per round: twelve bullets per wave at the original's own
    # 30-degree spacing, and each wave's start phase exactly the previous wave's plus the original's own
    # 10 degrees. The start phase itself is RandomAngle() and is never asserted.
    foreach($round in $withVolley){
        $bullets=@($round.bullets)
        foreach($wave in @(0,1,2)){
            $inWave=@($bullets|Where-Object { [int]$_.wave -eq $wave })
            if($inWave.Count -ne 12){throw "Wave $wave of round $($round.round) recorded $($inWave.Count) bullets instead of the original's twelve."}
            for($j=0;$j -lt 12;$j++){
                $current=[double]($inWave|Where-Object { [int]$_.ordinal -eq $j })[0].direction
                $previousOrdinal=if($j -eq 0){11}else{$j-1}
                $previous=[double]($inWave|Where-Object { [int]$_.ordinal -eq $previousOrdinal })[0].direction
                $gap=[Math]::Abs(([double]$current - [double]$previous + 540) % 360 - 180)
                if([Math]::Abs($gap - 30) -gt 0.05){
                    throw "Wave $wave of round $($round.round): bullet $j is $gap degrees from its predecessor instead of the original's 30."}
                $shot=$inWave|Where-Object { [int]$_.ordinal -eq $j }|Select-Object -First 1
                $expectedFireTick=90+(3-$wave)*30
                if(-not $shot.fireTickReadable){throw "Wave ${wave}: the live bullet's own m_fireTick was not readable."}
                if([int]$shot.fireTick -ne $expectedFireTick){
                    throw "Wave $wave bullet $j carries fireTick $($shot.fireTick) instead of the original's SpikeBullet($expectedFireTick)."}
                if([Math]::Abs([double]$shot.speed - 10) -gt 0.01){
                    throw "Wave $wave bullet $j was fired at speed $($shot.speed) instead of the original's Speed(10f)."}
            }
        }
        for($wave=1;$wave -lt 3;$wave++){
            $previousWave=@($bullets|Where-Object { [int]$_.wave -eq ($wave-1) })
            $currentWave=@($bullets|Where-Object { [int]$_.wave -eq $wave })
            for($j=0;$j -lt 12;$j++){
                $previous=[double]($previousWave|Where-Object { [int]$_.ordinal -eq $j })[0].direction
                $current=[double]($currentWave|Where-Object { [int]$_.ordinal -eq $j })[0].direction
                $step=[Math]::Abs(([double]$current - [double]$previous + 540) % 360 - 180)
                if([Math]::Abs($step - 10) -gt 0.05){
                    throw "Wave $wave bullet $j is $step degrees past the same ordinal of wave $($wave-1) instead of the original's own 10."}
            }
            $previousRootTick=[int]($previousWave|Select-Object -First 1).waveRootTick
            $currentRootTick=[int]($currentWave|Select-Object -First 1).waveRootTick
            $spacing=$currentRootTick-$previousRootTick
            if([Math]::Abs($spacing - 30) -gt 1){
                throw "Wave $wave was fired $spacing root ticks after wave $($wave-1) instead of the original's own 30."}
        }
    }
    # The wall stop this ticket names. The driver already refuses a run in which no bullet both reached a
    # real tile collision and completed the stop/turn/re-aim/re-launch path (it raises a harness failure
    # for exactly that), and every uncovered item is refused by the per-peer loop above; the wrapper
    # re-checks the count itself so the two can never disagree.
    if([int]$a.pathComplete -lt 1){throw 'No bullet completed the original stop/turn/re-aim/re-launch path.'}
    $stopped=@($shots|Where-Object { $_.wallStopped -eq $true })
    if($stopped.Count -lt 1){throw 'No SpikeBullet really stopped on a tile-map wall.'}
    foreach($shot in $stopped){
        if([double]$shot.speedAtCollision -ne 0){throw "A stopped bullet's own OnCollision did not zero Speed ($($shot.speedAtCollision))."}
        if([int]$shot.collisionIsTile -ne 1 -or [int]$shot.collisionOnRigidbody -ne 0){
            throw 'A wall stop was not a real tile-map collision without another rigidbody.'}
        if($shot.hitNormalReadable -ne $true){
            throw "The script's own m_hitNormal was not readable on a stopped bullet."}
        if([int]$shot.relaunchTick -lt 1){throw 'A stopped bullet never re-launched.'}
    }
    # Acceptance item 7: a collision that ended a SpikeBullet before the script's own 180-tick wait is
    # recorded separately and is never scored as the lifetime. It is recorded, not merely tolerated. The
    # list has two sources -- a bullet that never stopped on a wall at all, and a bullet that completed
    # the stop/re-launch path but was then ended by the engine instead of the script's own Vanish -- so
    # the invariant is containment, not equality: every bullet the script's own Vanish did NOT end must
    # appear here, keyed by wave and ordinal. A bullet that ended with no native termination at all stays
    # in uncoveredItems and was already refused above, so this cannot absorb a lost observation.
    $early=@($a.earlyExits)
    $earlyKeys=@{}
    foreach($entry in $early){
        if($entry -notmatch '^wave ([0-2]) ordinal (\d+) tick (\d+) \('){throw "An early exit was published without its wave, ordinal and tick: $entry"}
        $earlyKeys["$($Matches[1]):$($Matches[2])"]=$true
    }
    $unvanished=0
    foreach($shot in $shots){
        if($shot.scriptVanishSeen -eq $true){continue}
        $unvanished++
        if([string]::IsNullOrEmpty($shot.nativeTermination)){
            throw "A bullet the script's own Vanish did not end carries no native termination to attribute it to (wave $($shot.wave) ordinal $($shot.ordinal))."}
        if(-not $earlyKeys.ContainsKey("$([int]$shot.wave):$([int]$shot.ordinal)")){
            throw "The driver did not record wave $($shot.wave) ordinal $($shot.ordinal) as an early exit even though the script's own Vanish did not end it."}
    }
    if($unvanished -lt 1 -and $early.Count -lt 1){
        throw "No bullet left the original's path early and none was recorded, so the ticket's own early-end branch was never exercised."}
    $receipt.earlyExitCount=$early.Count
    $receipt.unvanishedBullets=$unvanished
    if($Measurement -ceq 'Motion'){
        # The 30-tick turn, the wait to the bullet's own fire tick, the 30-tick re-aim lerp and the
        # 180-tick terminal wait are all properties of the per-tick series, so they are enforced where
        # those samples exist. The driver refuses an uncovered or unobserved item above, so a bullet that
        # could not be scored never reaches here.
        $sampled=@($shots|Where-Object { [int]$_.samples -gt 0 })
        if($sampled.Count -lt 1){throw 'No bullet produced a per-tick sample series.'}
        $turned=@($sampled|Where-Object { [int]$_.turnTicks -gt 0 })
        if($turned.Count -lt 1){throw "No bullet's 30-tick turn to the wall normal was observable."}
        foreach($shot in $turned){
            if([int]$shot.turnTicks -ne 30){throw "A bullet's turn to the wall normal ran $($shot.turnTicks) ticks instead of the original's 30."}
        }
        $reaimed=@($sampled|Where-Object { [int]$_.reaimTicks -gt 0 })
        if($reaimed.Count -lt 1){throw "No bullet's 30-tick re-aim was observable."}
        foreach($shot in $reaimed){
            if([int]$shot.reaimTicks -ne 30){throw "A bullet's re-aim ran $($shot.reaimTicks) ticks instead of the original's 30."}
            if([double]$shot.reaimWorstResidual -gt 0.05){
                throw "A bullet's re-aim departs from the original's own LerpAngle mirror by $($shot.reaimWorstResidual)."}
            if([double]$shot.reaimFinalAimError -gt 0.05){
                throw "A bullet's last re-aim tick misses the live AimDirection by $($shot.reaimFinalAimError)."}
        }
        # The re-launch speed's bound is the original's own Random.Range(6f, 9f); the direction's bound is
        # the one its own insideUnitCircle * 3f target guarantees at the measured distance.
        $relaunched=@($sampled|Where-Object { [int]$_.relaunchTick -gt 0 })
        if($relaunched.Count -lt 1){throw 'No bullet re-launched with a per-tick series.'}
        foreach($shot in $relaunched){
            $speed=[double]$shot.relaunchSpeed
            if($speed -lt 6 -or $speed -gt 9){throw "A bullet re-launched at $speed, outside the original's own Random.Range(6f, 9f)."}
            if([double]$shot.relaunchAimError -gt [double]$shot.relaunchAimBound + 0.05){
                throw "A bullet's re-launch direction misses the player by $($shot.relaunchAimError), outside the original's own 3-unit jitter bound ($($shot.relaunchAimBound))."}
            if($shot.surviveTilesAfterRelaunch -eq $true){throw 'A bullet re-launched with surviveTileCollisions still set.'}
        }
        # 180 tick 之后 Vanish. A collision end is a legitimate early end and is not counted here.
        # The discriminator is the driver's scriptVanishSeen (the AIBulletBank.DestroyBullet hook), NOT
        # DestroyType.DieInAir: Projectile.HandleRange reaches HandleBulletDestruction as DieInAir too
        # (decompiled/Projectile.cs:1416-1423), and its m_distanceElapsed accumulates from SPAWN, so a
        # bullet that flew far before re-launching can exhaust the default range mid-wait and end well
        # short of 180 without the script ever asking to vanish. build/native49f hit exactly that at 145.
        # It must ALSO have re-launched: the original's early rigidbody Vanish calls the same Vanish()
        # without ever returning the bullet to flight, so those bullets carry scriptVanishSeen with
        # relaunchTick still -1 and belong to the early-end branch, not to this 180-tick wait.
        $vanished=@($relaunched|Where-Object { $_.scriptVanishSeen -eq $true })
        if($vanished.Count -lt 1){throw "No bullet ended by the script's own Vanish, so the original's 180-tick wait was never observed."}
        foreach($shot in $vanished){
            $tail=[int]$shot.endTick-[int]$shot.relaunchTick
            if($tail -lt 178 -or $tail -gt 182){throw "A bullet ended $tail ticks after its re-launch instead of the original's 180."}
        }
    }
    # Every bullet the authority published, joined against the ids the client actually received.
    $receipt.entryStem=$a.entryStem;$receipt.actorEntry=$a.actorEntry;$receipt.bankKey=$a.bankKey
    $receipt.bankMatches=$a.bankMatches;$receipt.roundsRun=$a.roundsRun
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($receipt.hostIds.Count -eq 0){throw 'The authority did not publish a SpikeBullet world id.'}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
    $missing=@($receipt.hostIds|Where-Object {$_ -notin $receipt.clientIds})
    if($missing.Count -ne 0){throw "The client never received host SpikeBullet id(s): $($missing -join ',')"}
    $streamed=@($b.remoteProjectiles|Where-Object {@($_.positions).Count -gt 1})
    if($streamed.Count -lt 1){throw 'The client published no replica trajectory series longer than one sample.'}
    # This ticket's own bullets must have been inside the camera rectangle, not merely present.
    $onScreen=@($shots|Where-Object { [int]$_.onScreenSamples -gt 0 })
    if($onScreen.Count -lt 1){throw 'No SpikeBullet ever projected inside the camera viewport.'}
    # The cross-peer damage comparison is kept unconditional. A hit is NOT one of #49's acceptance points:
    # the volley flies radially from a central source and each bullet re-launches at a jittered target, so
    # a volley that applies no damage is an ordinary outcome and is never read as a gap.
    $hits=@($a.hits|Where-Object { $_.peer -ceq 'A' -and ([uint32]$_.worldId) -in $receipt.hostIds })
    foreach($hit in $hits){
        if([double]$hit.damage -le 0){throw 'A SpikeBullet hit was recorded with no applied damage.'}
        if([double]$hit.requestedDamage -lt [double]$hit.damage - 0.0001){throw "More applied damage ($($hit.damage)) than the original requested ($($hit.requestedDamage))."}
    }
    # The genuine cross-peer asymmetry is recorded, not absorbed and not turned into a verdict.
    $receipt.appliedIds=@($hits|ForEach-Object {[uint32]$_.worldId}|Sort-Object -Unique)
    $receipt.unappliedHits=@($a.unappliedHits)+@($b.unappliedHits)
    $receipt.damageAsymmetry=@(
        foreach($peer in @($a,$b)){
            $unapplied=@($peer.unappliedHits|Where-Object { [uint32]$_.worldId -ne 0 -and ([uint32]$_.worldId) -in $receipt.appliedIds })
            foreach($row in $unapplied){
                [ordered]@{peer=$peer.role;worldId=[uint32]$row.worldId;tick=[int]$row.tick
                    requestedDamage=[double]$row.requestedDamage;appliedBy='A'}
            }
        })
    foreach($peer in @($a,$b)){
        if([int]$peer.hitUnbound -ne 0){
            throw "Peer $($peer.role) recorded $($peer.hitUnbound) player hit(s) belonging to no replicated id."}
        foreach($row in @($peer.unappliedHits)){
            if($row.peer -cne $peer.role){throw "Peer $($peer.role) published an unapplied hit labelled for peer $($row.peer)."}
            if([uint32]$row.worldId -eq 0){throw "Peer $($peer.role) published an unapplied hit bound to no replicated id."}
        }
        if([int]$peer.hitNotApplied -lt 0){throw "Peer $($peer.role) reported a negative rejected-hit count."}
    }
    $receipt.wallStopped=$stopped.Count
    $receipt.pathComplete=$a.pathComplete
    $receipt.performance=@{p50Ms=$a.p50Ms;p95Ms=$a.p95Ms;p99Ms=$a.p99Ms;maximumMs=$a.maximumMs
        framesOver50=$a.framesOver50;gc0=$a.gc0;windowPeakBullets=$a.windowPeakBullets;frameDrops=$a.frameDrops}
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
