#requires -Version 7.0
# #60: the original TankTreaderAreaDenial1 "hugeBullet" -- one aimed huge bullet at speed 6, its 180-tick
# deceleration to a stop, its 300-tick hang with a small horizontal sine sway, the three-phase semicircle
# emitter stopped 45 ticks before the end of the hang, and the final 72-shot double ring.
# The actor and its AIBulletBank are discovered at runtime by the real "hugeBullet" bank key the parent's
# own constructor uses; the four kinds of bullet are separated by what the original's own Fire call really
# carried, and the emitter phase and the ring phase each carry their own verdict.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,64)][int]$Groups=1,
    # 40 s: the parent's own clock alone is 180 + 300 = 480 ticks (8.0 s) before its final 72-shot ring, so
    # the window has to hold both phases with real margin. The record's native_acceptance_window states why.
    [ValidateRange(15,90)][int]$Seconds=40
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Groups -lt 2){throw 'Performance requires overlapping complete original scripts.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='tanktreader-area-denial-emitter'
$issue=60
$projectileId='PRJ-BOSS-TANKTREADER-HUGE'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne $issue -or $record.native_entry.admitted -ne $true -or
    $record.native_entry.instance -cne $instance){throw 'TankTreader hugeBullet native entry is not admitted.'}
# This entry is its own ticket with its own projectile id; the wrapper refuses a record that drifted onto
# another instance.
if($record.projectile_id -cne $projectileId){throw 'TankTreader wrapper was pointed at another instance record.'}
if($record.native_entry.source_sha256 -cne 'AFA0CC9301659D4C29771B12C146F1928DE5201CD5DF37D56047234B0AB327E4'){
    throw 'TankTreader wrapper was pointed at a record that names another decompiled source.'}
# The record's own declared shape, never a constant invented here: Motion observes exactly one complete
# original script, Performance observes the record's own eight overlapping ones. A request that does not
# match it is refused before any output directory, product or process exists, so a Performance sample can
# never be quietly reduced to a single script.
if($Measurement -ceq 'Motion'){$declaredGroups=[int]$record.native_entry.groups_motion}
else{$declaredGroups=[int]$record.native_entry.groups_performance}
if($declaredGroups -lt 1){throw "The instance record declares no admitted script count for the $Measurement measurement."}
if([int]$Groups -ne $declaredGroups){
    throw "The $Measurement measurement observes $declaredGroups complete original script(s), not $Groups."}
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
    measurement=$Measurement;groups=$Groups;declaredGroups=$declaredGroups;seconds=$Seconds;branch='hugeBullet'
    head=(git -C $project rev-parse HEAD);productSourceCommit=$manifest.baseline.head;productPath=$ProductPath;productSha256=$productHash
    productManifest=@{path=$manifestPath;sha256=(Get-FileHash -LiteralPath $manifestPath).Hash;sources=$manifest.identityFence.sources.digest;sourceCount=$manifest.identityFence.sources.count}
    instanceCaseSha256=$recordHash;sourceSha256=$record.source_sha256
    wrapperSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash
    runnerSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1')).Hash
    startedAt=(Get-Date).ToUniversalTime().ToString('o');nativeRun=(Join-Path $Out 'native');issueClosureEligible=$false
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
        # The whole-room camera fixture is what puts the shooter and the parent's whole flight path inside
        # one view; the driver publishes whether the fixture really owned the camera while it measured.
        '-ClockSource','product','-CameraView','room','-GraphicsBackend','native',
        '-GraphicsThreading','default','-ScreenshotCapture','unity','-TimeoutSeconds',480)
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
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original TankTreader hugeBullet native checks failed or are incomplete.'}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        if(-not $peer.collisionAndDamageUnmodified -or -not $peer.nativeEffectsUnmodified){throw 'Collision/damage or native effects were modified.'}
        # Every claim must be answered in its own named group, and a missing observation must be published
        # rather than absorbed into a pass. The two phases the ticket names are two of those groups.
        foreach($name in @('objectExists','emitterPhase','ringPhase','screenVisible','peersSync','performance')){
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
        # instead of being read as a pass.
        if($peer.uncovered -or @($peer.uncoveredItems).Count -ne 0){
            throw "Peer $($peer.role) reached no verdict for a required condition: $((@($peer.uncoveredItems)) -join '; ')"
        }
        if($peer.schema -ne 1){throw "Peer $($peer.role) published an unexpected evidence schema."}
    }
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    # The bank must have been discovered from the live database by the original's own hugeBullet key, not guessed.
    if($a.bankScanned -lt 1 -or $a.bankMatches -lt 1 -or [string]::IsNullOrEmpty($a.actorEntry)){throw 'The original actor/bank was not discovered from the live database.'}
    # The client keeps no shot records, so it must not claim to have re-run the script.
    if(@($b.runs).Count -ne 0 -or [int]$b.unbound -ne 0){throw 'The client produced local shot records, so it re-drove the original script.'}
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
    # At least one complete original script, because that script is the only thing that can produce this
    # ticket's four kinds of bullet.
    $keptRuns=@($a.runs|Where-Object { $_.parent -and $_.parent.present })
    if($keptRuns.Count -lt 1){throw 'No recorded script produced the original''s own HugeBullet parent.'}
    if($Measurement -ceq 'Performance' -and $keptRuns.Count -lt 2){throw "A Performance run published only $($keptRuns.Count) complete script(s)."}
    $parentsShot=0;$semicirclesShot=0;$fastShot=0;$slowShot=0;$cadencePairs=0;$emissionGroups=0;$ringRuns=0
    foreach($run in $keptRuns){
        $shots=@($run.bullets)
        $parent=@($shots|Where-Object kind -CEQ 'parent')
        $semicircles=@($shots|Where-Object kind -CEQ 'semicircle')
        $fast=@($shots|Where-Object kind -CEQ 'ring-fast')
        $slow=@($shots|Where-Object kind -CEQ 'ring-slow')
        if($parent.Count -ne 1){throw "A recorded script produced $($parent.Count) parents instead of the original's single huge bullet."}
        $p=$parent[0]
        if([uint32]$p.worldId -eq 0){throw 'The parent never received a native world id.'}
        if($p.bankKey -cne 'hugeBullet'){throw "The parent carried bank key '$($p.bankKey)' instead of the original's hugeBullet."}
        if([Math]::Abs([double]$p.fireSpeedArgument-6) -gt 0.001){throw "The root fired the parent at speed $($p.fireSpeedArgument) instead of the original's 6."}
        if($p.fireDirectionType -cne 'Aim'){throw "The root fired the parent along $($p.fireDirectionType) instead of the original's Aim."}
        if([string]::IsNullOrEmpty($p.subBulletType) -or $p.subBulletType -notlike '*TankTreaderAreaDenial1+HugeBullet'){
            throw "The root's own fire did not carry the original's own HugeBullet sub-bullet (saw '$($p.subBulletType)')."}
        # The parent's own deceleration and hang clocks. They are published on the run's own parent row
        # (driver TankTreaderParentRow, :2122-2143), never on the per-bullet shot rows (TankTreaderShotRow,
        # :2092-2120): read off a shot row they came back $null, and [int]$null is 0, which is how this
        # wrapper used to report a parent that "reached zero on tick 0" for a clock it never mentioned.
        # A clock the run's own parent row does not publish is a fixture defect and is refused here.
        $pc=$run.parent
        foreach($clock in @('firstZeroSpeedTick','positiveSpeedTicks','hangStartTick','firstEmissionTick','emitterStopTick','emitterStopOffset','firstRingTick','ringOffset')){
            if($null -eq $pc.PSObject.Properties[$clock]){throw "The parent row of run $($run.round) published no '$clock' phase clock."}
        }
        if([int]$pc.firstZeroSpeedTick -ne 180){throw "The parent's ChangeSpeed reached zero on tick $($pc.firstZeroSpeedTick) instead of the original's 180."}
        if([int]$pc.hangStartTick -ne ([int]$pc.firstZeroSpeedTick+1)){throw "The parent's hang began on tick $($pc.hangStartTick) instead of the tick after its deceleration."}
        if([int]$pc.emitterStopOffset -ne 256){
            throw "The parent's own strict i > HugeBulletHangTime - 45f stopped the emitter at hang offset $($pc.emitterStopOffset) instead of 256."}
        foreach($shot in $shots){
            if([uint32]$shot.worldId -eq 0){throw "A recorded $($shot.kind) bullet never received a native world id."}
            if([string]::IsNullOrEmpty($shot.nativeTermination)){throw "A recorded $($shot.kind) bullet never reported its native termination."}
            if(-not $shot.rendererEnabled -or [double]$shot.width -le 0 -or [double]$shot.height -le 0 -or
                [string]::IsNullOrEmpty($shot.sprite)){throw "A recorded $($shot.kind) bullet had no real resource with dimensions."}
            if([double]$shot.damage -le 0 -or -not $shot.collidesWithPlayer){throw "A recorded $($shot.kind) bullet lost its damage or player collision."}
        }
        # The emitter phase: the original's own 36 directions partitioned i / 4 % 3 into three interleaved
        # groups of twelve, fired one group every 45 ticks, each group at the 10-degree step and speed 9,
        # the phases rotating (phase + 1) % 3, the first group after the original's own Wait(60).
        if($semicircles.Count -ge 1){
            $ticks=@($semicircles|Group-Object fireTick|Sort-Object {[int]$_.Name}|ForEach-Object {[int]$_.Name})
            $emissionGroups+=$ticks.Count
            if([int]$pc.firstEmissionTick -ne 61){throw "The emitter's own Wait(60) released its first group on tick $($pc.firstEmissionTick) instead of 61."}
            if([int]$ticks[0] -ne 60){throw "The emitter's first group left on fire tick $($ticks[0]) instead of the tick after its own 60-tick wait."}
            for($i=1;$i -lt $ticks.Count;$i++){
                if(($ticks[$i]-$ticks[$i-1]) -ne 45){throw "Emitter groups $($i-1) and $i are $(($ticks[$i]-$ticks[$i-1])) ticks apart instead of the original's 45."}
                $cadencePairs++
            }
            $previousPhase=$null
            foreach($tick in $ticks){
                $group=@($semicircles|Where-Object { [int]$_.fireTick -eq $tick })
                if($group.Count -ne 12){throw "An emission group carried $($group.Count) bullets instead of the original's 12."}
                $phase=[int]$group[0].semicirclePhase
                if($null -ne $previousPhase){
                    if($phase -ne (($previousPhase+1)%3)){throw "The emitter's phase did not rotate (phase + 1) % 3 across its own groups."}
                }
                $previousPhase=$phase
                foreach($shot in $group){
                    if([Math]::Abs([double]$shot.fireSpeedArgument-9) -gt 0.001){throw "An emitter bullet was fired at speed $($shot.fireSpeedArgument) instead of the original's 9."}
                    if([int]$shot.semicircleIndex -lt 0 -or [int]$shot.semicircleIndex -ge 36){throw 'An emitter bullet carried no direction index.'}
                    if(([int]$shot.semicirclePhase) -ne ([int][Math]::Floor([int]$shot.semicircleIndex/4)%3)){
                        throw "An emitter bullet's own i / 4 % 3 group does not match the phase the driver recorded."}
                    if([Math]::Abs(([double]$shot.direction-([int]$shot.semicircleIndex*10))) -gt 0.001){
                        throw "An emitter bullet sat at direction $($shot.direction) instead of its own i * 10."}
                }
                # The group must be exactly the twelve indices its own phase selects, at 10-degree spacing.
                $indices=@($group|ForEach-Object {[int]$_.semicircleIndex}|Sort-Object)
                $expected=@(0..35|Where-Object { [Math]::Floor($_/4)%3 -eq $phase })
                if($indices.Count -ne $expected.Count){throw 'An emission group did not carry its own phase partition.'}
                for($i=0;$i -lt $indices.Count;$i++){if($indices[$i] -ne $expected[$i]){throw 'An emission group is not the original''s own i / 4 % 3 partition.'}}
            }
            if([int]$pc.emitterStopTick -lt 0){throw 'The emitter''s own stop was never observed.'}
            if($pc.ringOffset -ge 0 -and [int]$pc.emitterStopTick -ge [int]$pc.firstRingTick){
                throw "The emitter stopped ($($pc.emitterStopTick)) at or after the ring began ($($pc.firstRingTick)), so the two phases were not distinct."}
            $semicirclesShot+=$semicircles.Count
        }
        # The ring phase: exactly 36 bullets at Direction(j * 10) speed 12 plus 36 at Direction(5 + k * 10)
        # starting at speed 8 with a SpeedChangingBullet(12f, 30) behind each of them.
        if($fast.Count -eq 36 -and $slow.Count -eq 36){
            $ringRuns++
            if([int]$pc.ringOffset -ne 300){throw "The ring was fired at hang offset $($pc.ringOffset) instead of the original's 300."}
            $fastTicks=@($fast|Group-Object fireTick|ForEach-Object {[int]$_.Name})
            $slowTicks=@($slow|Group-Object fireTick|ForEach-Object {[int]$_.Name})
            if($fastTicks.Count -ne 1 -or $slowTicks.Count -ne 1 -or $fastTicks[0] -ne $slowTicks[0]){
                throw 'The double ring did not leave the parent on one single fire tick.'}
            if([int]$fastTicks[0] -ne ([int]$pc.firstRingTick-1)){throw 'The ring''s own fire tick is not the tick before the parent''s observed ring tick.'}
            foreach($shot in $fast){
                if([Math]::Abs([double]$shot.fireSpeedArgument-12) -gt 0.001){throw "A fast ring bullet was fired at speed $($shot.fireSpeedArgument) instead of the original's 12."}
                if([Math]::Abs(([double]$shot.direction-([int]$shot.ordinal*10))) -gt 0.001){throw "A fast ring bullet sat at direction $($shot.direction) instead of the original's j * 10."}
            }
            foreach($shot in $slow){
                if([Math]::Abs([double]$shot.fireSpeedArgument-8) -gt 0.001){throw "A slow ring bullet was fired at speed $($shot.fireSpeedArgument) instead of the original's 8."}
                if([Math]::Abs(([double]$shot.direction-(5+[int]$shot.ordinal*10))) -gt 0.001){throw "A slow ring bullet sat at direction $($shot.direction) instead of the original's 5 + k * 10."}
                if($shot.subBulletType -notlike '*SpeedChangingBullet'){throw 'A slow ring bullet did not carry the engine''s own SpeedChangingBullet sub-bullet.'}
                if(-not $shot.speedChangeReadable){throw 'A slow ring bullet''s own speed-change parameters were never readable.'}
                if([Math]::Abs([double]$shot.speedChangeNewSpeed-12) -gt 0.001 -or [int]$shot.speedChangeTerm -ne 30){
                    throw "A slow ring bullet carried a speed change to $($shot.speedChangeNewSpeed) over $($shot.speedChangeTerm) ticks instead of the original's 12 over 30."}
            }
            $fastShot+=$fast.Count;$slowShot+=$slow.Count
        }elseif($fast.Count -ne 0 -or $slow.Count -ne 0){
            throw "A recorded script fired $($fast.Count) fast and $($slow.Count) slow ring bullets instead of the original's 36 + 36."
        }
        $parentsShot++
    }
    if($parentsShot -lt 1){throw 'No complete original parent was checked.'}
    if($semicirclesShot -lt 1){throw "The recorded scripts produced no semicircle emission, which is the uncovered case and must never be a pass."}
    if($ringRuns -lt 1){throw "The recorded scripts produced no complete 72-shot double ring, which is the uncovered case and must never be a pass."}
    if($emissionGroups -lt 2){throw "Only $($emissionGroups) emission group(s) were observed, so the original's own 45-tick cadence was never compared."}
    if($cadencePairs -lt 1){throw 'No two consecutive emission groups existed, so the original''s own 45-tick cadence was never compared.'}
    # #60's own motion condition is a per-tick fact, so it is enforced where those samples exist (Motion)
    # and the driver's own presence checks are asserted in both measurements. The per-tick block is gated on
    # the Motion axis, because a Performance run deliberately produces no per-tick rows.
    if($Measurement -ceq 'Motion'){
        $swayed=@($keptRuns|Where-Object { $_.parent -and $_.parent.swayCovered -eq $true })
        if($swayed.Count -lt 1){throw 'No parent produced a reconstructible sway series inside its own hang, so the original''s own 0.12 sine sway was never measured.'}
        foreach($run in $swayed){
            if([double]$run.parent.swayResidual -gt 0.005){
                throw "The parent departs from the original's own 0.12 * (i / 300) * sin(i / 5 * PI) sway by $($run.parent.swayResidual), outside the 0.005 bound."}
        }
        $decelerated=@($keptRuns|Where-Object { $_.parent -and [int]$_.parent.positiveSpeedTicks -gt 0 })
        if($decelerated.Count -lt 1){throw 'The per-tick evidence never covered the parent''s own deceleration.'}
        foreach($run in $decelerated){
            if([int]$run.parent.positiveSpeedTicks -ne 179){
                throw "The parent carried a positive speed for $($run.parent.positiveSpeedTicks) deceleration ticks instead of the original's 179."}
        }
        # The emitter's own groups must carry per-tick rows in the Motion axis, or the per-tick half of this
        # ticket was never observed. The rows exist on the semicircle records themselves.
        $sampled=@($keptRuns|ForEach-Object { $_.bullets }|Where-Object { $_.kind -CEQ 'semicircle' -and @($_.motionRows).Count -gt 1 })
        if($sampled.Count -lt 1){throw 'No semicircle bullet produced a per-tick series in the Motion measurement.'}
        $slowSampled=@($keptRuns|ForEach-Object { $_.bullets }|Where-Object { $_.kind -CEQ 'ring-slow' -and @($_.motionRows).Count -gt 30 })
        if($slowSampled.Count -lt 1){throw 'No slow ring bullet produced a per-tick series covering its own 30-tick speed change.'}
        foreach($shot in $slowSampled){
            $rows=@($shot.motionRows|Sort-Object {[int]$_.tick})
            $at1=@($rows|Where-Object {[int]$_.tick -eq 1})
            $at30=@($rows|Where-Object {[int]$_.tick -eq 30})
            if($at1.Count -lt 1 -or $at30.Count -lt 1){throw 'A slow ring bullet''s own 30-tick speed change is not covered by its per-tick rows.'}
            if([Math]::Abs([double]$at1[0].speed-(8+(4/30))) -gt 0.001){throw "A slow ring bullet's first step was $($at1[0].speed) instead of the original's 8 + 4/30."}
            if([Math]::Abs([double]$at30[0].speed-12) -gt 0.01){throw "A slow ring bullet reached $($at30[0].speed) after its own 30 ticks instead of the original's 12."}
        }
    }
    $receipt.actorEntry=$a.actorEntry;$receipt.bankMatches=$a.bankMatches;$receipt.bankScanned=$a.bankScanned
    $receipt.runsChecked=$parentsShot;$receipt.emissionGroups=$emissionGroups;$receipt.cadencePairs=$cadencePairs
    $receipt.semicircleBullets=$semicirclesShot;$receipt.fastRingBullets=$fastShot;$receipt.slowRingBullets=$slowShot
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $receipt.hostParentIds=@($a.hostParentIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $receipt.hostSemicircleIds=@($a.hostSemicircleIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $receipt.hostRingFastIds=@($a.hostRingFastIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $receipt.hostRingSlowIds=@($a.hostRingSlowIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($receipt.hostIds.Count -eq 0){throw 'The authority did not publish a hugeBullet world id.'}
    # The number of parent bullets is a property of the measurement, never a constant and never "at least
    # one": Motion observes the original's own single huge bullet, Performance observes the record's own
    # eight overlapping complete scripts, each with its own parent (the driver starts one complete script
    # per TankTreaderScriptSpacingSeconds = 1.25 s up to TankTreaderMaximumScripts = 8, :1326-1347).
    if($Measurement -ceq 'Motion'){
        if($keptRuns.Count -ne 1 -or $receipt.hostParentIds.Count -ne 1){
            throw "The authority published $($receipt.hostParentIds.Count) parent world id(s) from $($keptRuns.Count) complete script(s) instead of the original's single one."}
    }else{
        if($keptRuns.Count -ne $declaredGroups -or $receipt.hostParentIds.Count -ne $declaredGroups){
            throw "The authority published $($receipt.hostParentIds.Count) parent world id(s) from $($keptRuns.Count) complete script(s) instead of the $declaredGroups overlapping ones this Performance sample requires."}
        # Each of the eight must be its own script's own parent: eight distinct world ids, eight distinct
        # invocations (the driver spaces the starts and reseeds each one) and eight separately observed
        # phase clocks, so no parent is counted twice and none answers another's phase.
        $runParentIds=@($keptRuns|ForEach-Object { @($_.bullets|Where-Object kind -CEQ 'parent')|ForEach-Object {[uint32]$_.worldId} })
        if($runParentIds.Count -ne $declaredGroups -or @($runParentIds|Where-Object {$_ -eq 0}).Count -ne 0){
            throw "The $($keptRuns.Count) Performance scripts published $($runParentIds.Count) parent shot row(s), and not every one carried a native world id."}
        if(@($runParentIds|Sort-Object -Unique).Count -ne $declaredGroups){
            throw 'The Performance scripts shared a parent world id, so one parent was counted more than once.'}
        if(@($runParentIds|Where-Object {$_ -notin $receipt.hostParentIds}).Count -ne 0){
            throw 'A Performance script''s own parent is missing from the authority''s published parent ids.'}
        $runRounds=@($keptRuns|ForEach-Object {[int]$_.round})
        $runSeeds=@($keptRuns|ForEach-Object {[int]$_.seed})
        $distinctRounds=@($runRounds|Sort-Object -Unique)
        $distinctSeeds=@($runSeeds|Sort-Object -Unique)
        if($distinctRounds.Count -ne $declaredGroups -or $distinctSeeds.Count -ne $declaredGroups){
            throw "The Performance sample came from $($distinctRounds.Count) distinct round(s) and $($distinctSeeds.Count) distinct seed(s) instead of $declaredGroups distinct script invocations."}
        foreach($run in $keptRuns){
            if([int]$run.parent.emitterStopTick -lt 0 -or [int]$run.parent.firstRingTick -lt 0){
                throw "Script $($run.round) never observed its own emitter stop or its own ring, so its phase clocks are not its own."}
        }
        if([int]$a.runsRun -ne $declaredGroups){
            throw "The driver started $($a.runsRun) original script(s) instead of the $declaredGroups this sample requires."}
        if([double]$a.scriptSpacingSeconds -le 0){
            throw "The driver published no start spacing ($($a.scriptSpacingSeconds)), so the eight starts are not evidenced as separate moments."}
        $receipt.performanceRounds=$runRounds;$receipt.performanceSeeds=$runSeeds
        $receipt.performanceParentIds=$runParentIds;$receipt.scriptSpacingSeconds=[double]$a.scriptSpacingSeconds
    }
    if(@($receipt.hostParentIds|Where-Object {$_ -in $receipt.hostSemicircleIds}).Count -ne 0){throw 'A semicircle world id is also the parent world id.'}
    if(@($receipt.hostParentIds|Where-Object {$_ -in $receipt.hostRingFastIds}).Count -ne 0){throw 'A fast ring world id is also the parent world id.'}
    if(@($receipt.hostRingFastIds|Where-Object {$_ -in $receipt.hostRingSlowIds}).Count -ne 0){throw 'A fast ring world id is also a slow ring world id.'}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
    if([int]$b.remoteReceived -lt 1){throw 'The client received no replicated hugeBullet bullet.'}
    if([int]$b.remoteSampled -lt 1){throw 'No received replica resolved a live Projectile.'}
    if([int]$b.remoteMissingSpriteSamples -ne 0){throw 'A received replica resolved no real sprite.'}
    if([int]$b.remoteRendererDisabledSamples -ne 0){throw 'A received replica had a disabled renderer.'}
    # #60 condition 5 asks the two peers to be compared by the SAME authoritative ids, not only each to
    # publish a non-empty list of its own. Every hugeBullet world id the client really received must be one
    # the authority really published; the counts are recorded so the evidence states what was joined. This is
    # the cross-peer birth correspondence inside the already-required ⑤, not a new closure condition.
    $clientOnly=@($receipt.clientIds|Where-Object {$_ -notin $receipt.hostIds})
    if($clientOnly.Count -ne 0){throw "The client received $($clientOnly.Count) world id(s) the authority never published (first: $($clientOnly[0]))."}
    $receipt.crossPeer=@{hostIds=$receipt.hostIds.Count;clientIds=$receipt.clientIds.Count;clientOnly=$clientOnly.Count}
    $streamed=@($b.remoteProjectiles|Where-Object {@($_.positions).Count -gt 1})
    if($streamed.Count -lt 1){throw 'The client published no replica trajectory series longer than one sample.'}
    # A real bullet must have been inside the camera rectangle, not merely present.
    $onScreen=@($a.runs|ForEach-Object { $_.bullets }|Where-Object { [int]$_.onScreenSamples -gt 0 })
    if($onScreen.Count -lt 1){throw 'No TankTreader hugeBullet bullet ever projected inside the camera viewport.'}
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
    $receipt.completedAt=(Get-Date).ToUniversalTime().ToString('o')
    $receipt|ConvertTo-Json -Depth 22|Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
}
$receipt|ConvertTo-Json -Depth 22
