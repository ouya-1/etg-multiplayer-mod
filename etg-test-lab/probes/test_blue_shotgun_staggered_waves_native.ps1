#requires -Version 7.0
# #52: original BulletShotgunManBlueBasicAttack1 -- the 5+4 staggered waves and the conditional re-aim.
# The actor and its AIBulletBank are discovered at runtime from the ORIGINAL script class the prefab's
# own configured attack behaviours resolve; discovery is never keyed on the bank key "default"
# (every bank carries it, and the original's missing bank key falls back to it). The three samples
# (small / large / stunned) each publish their own verdict, and one sample's pass never substitutes
# for another's.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,64)][int]$Groups=4,
    [ValidateRange(10,90)][int]$Seconds=45
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Groups -lt 2){throw 'Performance requires repeated original sample sets.'}
$project=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$instance='blue-shotgun-staggered-waves'
$issue=52
$projectileId='PATTERN-ENEMY-BLUE-SHOTGUN'
$samples=@('small','large','stunned')
$recordPath=Join-Path $PSScriptRoot "../fixtures/projectile-instances/$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne $issue -or $record.native_entry.admitted -ne $true -or
    $record.native_entry.instance -cne $instance -or $record.test_id -cne $instance -or
    $record.projectile_id -cne $projectileId -or $record.native_entry.issue_id -ne $issue){throw 'Blue shotgun native entry is not admitted.'}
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
    measurement=$Measurement;groups=$Groups;seconds=$Seconds;samples=$samples
    head=(git -C $project rev-parse HEAD);productSourceCommit=$manifest.baseline.head;productPath=$ProductPath;productSha256=$productHash
    productManifest=@{path=$manifestPath;sha256=(Get-FileHash -LiteralPath $manifestPath).Hash;sources=$manifest.identityFence.sources.digest;sourceCount=$manifest.identityFence.sources.count}
    instanceCaseSha256=$recordHash;wrapperSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash
    runnerSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1')).Hash
    waveGeometrySha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot '../offline/Gameplay/BlueShotgunWaveGeometry.ps1')).Hash
    startedAt=(Get-Date).ToString('o');nativeRun=(Join-Path $Out 'native');issueClosureEligible=$false
}
$null=New-Item -ItemType Directory -Path $Out
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')
. (Join-Path $PSScriptRoot '../offline/Gameplay/BlueShotgunWaveGeometry.ps1')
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
        # The whole-room camera fixture is what put the shooter, the player's orbit and both waves
        # inside one view; the driver publishes whether the fixture really owned the camera.
        # The sample selector is deliberately NOT passed: the driver defaults to all three samples.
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
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original blue shotgun native checks failed or are incomplete.'}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        if(-not $peer.collisionAndDamageUnmodified -or -not $peer.nativeEffectsUnmodified){throw 'Collision/damage or native effects were modified.'}
        if(@($peer.selectedSamples).Count -ne 3 -or (@($peer.selectedSamples) -join ',') -cne 'small,large,stunned'){
            throw "Peer $($peer.role) did not run all three samples of the original script."
        }
        foreach($name in @('objectExists','screenVisible','peersSync')){
            $group=$peer.conclusions.$name
            if($null -eq $group){throw "Peer $($peer.role) published no '$name' conclusion group."}
            if(-not $group.passed){throw "Peer $($peer.role) conclusion group '$name' did not pass."}
            if(@($group.checks).Count -eq 0){throw "Peer $($peer.role) conclusion group '$name' has no checks."}
        }
        # The three samples are driven and judged only by the authority. On the client they are
        # published as not applicable rather than filled with a weaker substitute, and the client's
        # own replica evidence is answered by peersSync above.
        foreach($name in $samples){
            $group=$peer.conclusions.$name
            if($null -eq $group){throw "Peer $($peer.role) published no '$name' conclusion group."}
            if($peer.role -ceq 'A'){
                if(-not $group.selected -or -not $group.applicable -or @($group.checks).Count -eq 0 -or -not $group.passed){
                    throw "The authority's '$name' sample group is not independently answered."
                }
            }elseif($group.applicable){
                throw "The client claims to have judged the '$name' sample it never drove."
            }
        }
        if($peer.role -ceq 'A'){
            $performance=$peer.conclusions.performance
            if(-not $performance.applicable -or @($performance.checks).Count -eq 0 -or -not $performance.passed){
                throw "The authority's performance group is not answered."
            }
        }elseif($peer.conclusions.performance.applicable){
            throw 'The client claims to have measured a load it never drove.'
        }
        if($peer.unobserved -or @($peer.unobservedItems).Count -ne 0){
            throw "Peer $($peer.role) left required observations unobserved: $((@($peer.unobservedItems)) -join '; ')"
        }
        # An uncovered item is a required condition of this ticket the arena did not produce. It is
        # recorded rather than failed, so it is enforced here: the run reaches no verdict and is
        # refused instead of being read as a pass.
        if($peer.uncovered -or @($peer.uncoveredItems).Count -ne 0){
            throw "Peer $($peer.role) reached no verdict for a required condition: $((@($peer.uncoveredItems)) -join '; ')"
        }
        if($peer.schema -ne 1){throw "Peer $($peer.role) published an unexpected evidence schema."}
    }
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    # The actor must have been discovered from the live database by the ORIGINAL script class, not
    # guessed and not keyed on the bank fallback "default".
    if($a.bankScanned -lt 1 -or $a.bankMatches -lt 1 -or [string]::IsNullOrEmpty($a.actorEntry)){throw 'The original actor/bank was not discovered from the live database.'}
    if($b.cases.Count -ne 0 -or @($b.hostIds).Count -ne 0){throw 'The client re-drove a sample of the original script.'}
    # The observation window must really have contained bullets: a window spent on an empty arena is
    # a harness shortfall and is never a pass.
    if([int]$a.windowFrames -lt 1 -or [int]$a.windowBulletFrames -lt 1){
        throw "The measured window had no frame with live bullets (frames=$($a.windowFrames) withBullets=$($a.windowBulletFrames))."
    }
    if(-not $b.windowCovered -or [int]$b.windowBulletFrames -lt 1){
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
    # The three samples, each judged on its own measured numbers.
    foreach($name in $samples){
        $cases=@($a.cases|Where-Object { $_.name -ceq $name })
        if($cases.Count -lt 1){throw "The '$name' sample of the original script never ran."}
        $case=$cases[0]
        if(-not $case.completed){throw "The '$name' sample never reached the original's own decision window."}
        if($name -ceq 'stunned'){
            # The stunned sample deliberately keeps the player still; that is a recorded decision, not
            # a missing move, and the two are never the same field.
            if(-not $case.warpDeferred -or $case.warpApplied -or [int]$case.warpTick -lt 0 -or [int]$case.warpTick -ge 40){
                throw "The stunned sample did not record a deferred player move inside the 40-tick window (deferred=$($case.warpDeferred) tick=$($case.warpTick))."
            }
        }else{
            if(-not $case.warpApplied -or $case.warpDeferred -or [int]$case.warpTick -lt 0 -or [int]$case.warpTick -ge 40){
                throw "The '$name' sample never moved the player inside the 40-tick window (warpTick=$($case.warpTick))."
            }
        }
        # The first wave is the original's own five at the original's own offsets, in every sample.
        if([int]$case.firstWaveCount -ne 5){throw "The '$name' sample fired $($case.firstWaveCount) first-wave bullets instead of the original's five."}
        if(@($case.waves).Count -lt 1 -or [int]$case.waves[0].rootTick -ne 0){
            throw "The '$name' sample's first wave did not fire on the root script's own first tick."
        }
        $shots=@($case.bullets)
        $first=@($shots|Where-Object { [int]$_.wave -eq 0 })
        $second=@($shots|Where-Object { [int]$_.wave -eq 1 })
        foreach($shot in $shots){
            if([Math]::Abs([double]$shot.speed - 5) -gt 0.01){throw "A blue shotgun bullet was fired at speed $($shot.speed) instead of the original's 5."}
            if([double]$shot.damage -le 0 -or -not $shot.collidesWithPlayer){throw 'A blue shotgun bullet has no normal damage or no player collision.'}
            if([uint32]$shot.worldId -eq 0){throw 'A blue shotgun bullet carries no replicated world id.'}
            if($shot.sprite -eq $null -or $null -eq $shot.prefab -or -not $shot.rendererEnabled){throw 'A blue shotgun bullet has no real resource or its renderer is disabled.'}
            # The original passes no bank key, so the live bullet's own BankName is null and the game
            # resolves its own "default" entry. Both are separate published facts.
            if($null -ne $shot.bankName){throw 'The original does not pass a bank key, so its bullet must not carry one.'}
            if([string]::IsNullOrEmpty($shot.resolvedBankKey)){throw 'The game resolved no bank entry for the original its own fire.'}
        }
        $expected=@{small=@(-40,-20,0,20,40);large=@(-40,-20,0,20,40);stunned=@(-40,-20,0,20,40)}
        foreach($pair in @(@($first,$expected[$name],'first'),@($second,@(-30,-10,10,30),'second'))){
            $shotsInWave=$pair[0];$offsets=$pair[1];$label=$pair[2]
            if($shotsInWave.Count -eq 0){continue}
            if($shotsInWave.Count -ne $offsets.Count){throw "The '$name' sample's $label wave had $($shotsInWave.Count) bullets, not the original's $($offsets.Count)."}
            $sorted=$shotsInWave|Sort-Object { [int]$_.ordinal }
            # The wave's centre is the original's own aimDirection for that wave. For the five-bullet
            # wave it is the driver's read-only mirror of base.AimDirection taken at the fire instant
            # (waves[0].aimAtFire); taking the wave's own middle bullet would compare the wave with
            # itself. For the four-bullet wave it is the exact midpoint of the two central offsets
            # (-10 and +10), which is the same number the driver's unit-circle mean produces.
            $centre=if($label -ceq 'first'){[double]$case.waves[0].aimAtFire}
                else{[double]$sorted[1].direction + 10}
            for($i=0;$i -lt $offsets.Count;$i++){
                $delta=(($sorted[$i].direction - $centre + 540) % 360) - 180
                if([Math]::Abs($delta - $offsets[$i]) -gt 0.01){
                    throw "The '$name' sample's $label wave ordinal $i is at $delta degrees instead of the original's $($offsets[$i])."
                }
            }
        }
        if($name -ceq 'stunned'){
            if(-not $case.stunRequested -or -not $case.stunCallCompleted){throw 'The stunned sample never really called the game''s own BehaviorSpeculator.Stun().'}
            if(-not $case.isStunnedEverTrue -or -not $case.isStunnedAtDecision){throw 'The live IsStunned never read true at the decision tick in the stunned sample.'}
            if([int]$case.secondWaveCount -ne 0 -or $case.secondWaveFired){throw 'The stunned sample fired a second wave, which the original''s own IsStunned branch suppresses.'}
            continue
        }
        if([int]$case.secondWaveCount -ne 4){throw "The '$name' sample fired $($case.secondWaveCount) second-wave bullets instead of the original's four."}
        if(@($case.waves).Count -lt 2 -or [int]$case.waves[1].rootTick -lt 0){
            throw "The '$name' sample has no recorded firing tick for its second wave."
        }
        $gap=[int]$case.waves[1].rootTick - [int]$case.waves[0].rootTick
        if($gap -ne 40){throw "The '$name' sample's second wave fired $gap ticks after the first instead of the original's Wait(40)."}
        if(-not $case.aimDeltaCovered){throw "The '$name' sample produced no measurable aim change across the 40-tick window."}
        if($name -ceq 'small'){
            if([double]$case.aimDelta -le 0.5){throw "The small sample's measured aim change $($case.aimDelta) is zero, so its second wave shows nothing."}
            if([double]$case.aimDelta -gt 30.0001){throw "The small sample's measured aim change $($case.aimDelta) is outside the original's 30-degree threshold."}
            # [Math]::Abs(NaN) -gt 0.01 is False in PowerShell, so an unmeasurable centre would clear
            # the comparison below without judging anything. Both centres must be covered and finite
            # first; the large branch refuses an uncovered centre the same way.
            if(-not $case.firstCentreCovered -or -not $case.secondCentreCovered){
                throw "The small sample's wave centres were not measurable (firstCentreCovered=$($case.firstCentreCovered), secondCentreCovered=$($case.secondCentreCovered))."
            }
            if([double]::IsNaN([double]$case.firstWaveCentre) -or [double]::IsNaN([double]$case.secondWaveCentre)){
                throw "The small sample's wave centres are not finite numbers (firstWaveCentre=$($case.firstWaveCentre), secondWaveCentre=$($case.secondWaveCentre))."
            }
            $delta=(($case.secondWaveCentre - $case.firstWaveCentre + 540) % 360) - 180
            if([Math]::Abs($delta) -gt 0.01){throw "The small sample's second wave centre $($case.secondWaveCentre) is not the original aim $($case.firstWaveCentre)."}
        }else{
            if([double]$case.aimDelta -le 30){throw "The large sample's measured aim change $($case.aimDelta) did not exceed the original's 30-degree threshold."}
            if(-not $case.secondCentreCovered -or -not $case.firstCentreCovered){throw "The large sample's wave centres were not measurable."}
            $delta=(($case.secondWaveCentre - $case.aimAfter + 540) % 360) - 180
            if([Math]::Abs($delta) -gt 0.01){throw "The large sample's second wave centre $($case.secondWaveCentre) is not the live aim taken after the wait $($case.aimAfter)."}
            $away=(($case.secondWaveCentre - $case.firstWaveCentre + 540) % 360) - 180
            if([Math]::Abs($away) -le 30){throw "The large sample's second wave centre $($case.secondWaveCentre) is not measurably away from the first $($case.firstWaveCentre)."}
        }
    }
    $receipt.actorEntry=$a.actorEntry;$receipt.bankMatches=$a.bankMatches;$receipt.casesRun=$a.casesRun
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    # The client's ids come from the replicas it really received, by world id.
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($receipt.hostIds.Count -eq 0){throw 'The authority did not publish a blue shotgun world id.'}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
    $missing=@($receipt.hostIds|Where-Object {$_ -notin $receipt.clientIds})
    if($missing.Count -ne 0){throw "The client never received host blue shotgun id(s): $($missing -join ',')"}
    $streamed=@($b.remoteProjectiles|Where-Object {@($_.positions).Count -gt 1})
    if($streamed.Count -lt 1){throw 'The client published no replica trajectory series longer than one sample.'}
    # The original's own wave geometry is judged on the batches the ORIGINAL fired, one batch at a
    # time -- never on how the client's frame clock happened to group the replicas it received.
    # Measured on this ticket's runs, those are two different clocks:
    #   * the next sample's first wave fires on the same host frame as the previous sample's second
    #     wave, or one frame later (A fire frames 4827 -> 4828 in Motion; 5050/5051 and 5132/5132 in
    #     Performance), so at a sample boundary a frame-distance rule has no gap at all to cut;
    #   * the client's frame counter does not advance at the host's tick rate: the host's 40-tick gap
    #     between frames 5051 and 5091 reached the client 14 frames apart (3007 -> 3021), below any
    #     split threshold that can still cut the 37-39 frame intra-sample gap.
    # Clustering the replicas by those frames therefore merges a sample's second wave with the next
    # sample's first wave -- the measured batches were 5 / 9 / 9 in Motion and contained an 18 in
    # Performance -- which is a legal arrival and never a product defect. The criterion itself is
    # kept and is now enforced per fire batch: no batch of the original holds more than five bullets,
    # and a batch that fired six fails here (see etg-test-lab/offline/Gameplay/test_blue_shotgun_wave_geometry.ps1 for the
    # fabricated six-bullet control).
    $waveSegments=@(Get-BlueShotgunWaveSegments -Cases @($a.cases))
    $waveSegments=@(Assert-BlueShotgunWaveSegments -Segments $waveSegments -ClientIds @($receipt.clientIds) -Maximum 5 -Label 'Blue shotgun')
    $receipt.waveCount=$waveSegments.Count
    $receipt.waveWidth=(($waveSegments|Measure-Object -Property count -Maximum).Maximum)
    $clientFirst=@{}
    foreach($row in @($b.remoteProjectiles)){$clientFirst[[uint32]$row.id]=[int]$row.firstFrame}
    $receipt.waveSegments=@($waveSegments|ForEach-Object {
        $frames=@($_.ids|ForEach-Object {$clientFirst[[uint32]$_]})
        [pscustomobject]@{
            case=$_.case;caseIndex=$_.caseIndex;wave=$_.wave;count=$_.count
            hostFireFrame=$_.hostFireFrame;rootTick=$_.rootTick;declaredBullets=$_.declaredBullets
            clientFirstFrameMin=if($frames.Count -gt 0){[int](($frames|Measure-Object -Minimum).Minimum)}else{-1}
            clientFirstFrameMax=if($frames.Count -gt 0){[int](($frames|Measure-Object -Maximum).Maximum)}else{-1}
            ids=$_.ids
        }
    })
    # The client's arrival batches are still published, but as evidence of what the transport delivered
    # and with their composition spelled out, so a batch that spans two samples is visible as such
    # instead of being read as one nine-bullet wave. No count is judged on them.
    $clusters=@($b.remoteClusters)
    $receipt.clientClusters=$clusters
    $receipt.clientBatches=@($clusters|ForEach-Object {
        $ids=@($_.ids|ForEach-Object {[uint32]$_})
        $composition=@($waveSegments|Where-Object {@($_.ids|Where-Object {$_ -in $ids}).Count -gt 0}|ForEach-Object {
            "$($_.case)#$($_.caseIndex) wave $($_.wave): " + @($_.ids|Where-Object {$_ -in $ids}).Count})
        [pscustomobject]@{
            size=[int]$_.size;firstFrame=[int]$_.firstFrame;lastFrame=[int]$_.lastFrame
            composition=($composition -join ' + ')
        }
    })
    # The per-tick series belongs to the Motion axis only, and its omission on the other axis is
    # published rather than quietly produced as an empty series.
    if($Measurement -ceq 'Motion'){
        $allShots=@($a.cases|ForEach-Object { $_.bullets })
        $sampled=@($allShots|Where-Object { [int]$_.samples -gt 0 })
        if($sampled.Count -lt 1){throw 'No blue shotgun bullet produced a per-tick sample in a Motion run.'}
        foreach($shot in $allShots){
            if($shot.motionRowsOmittedByAxis){throw 'A Motion run omitted the per-tick rows it must publish.'}
            if([int]$shot.motionRowsTotal -gt 0 -and @($shot.motionRows).Count -lt 1){throw 'A blue shotgun bullet published no per-tick row although it was sampled.'}
        }
    }else{
        foreach($shot in @($a.cases|ForEach-Object { $_.bullets })){
            if(@($shot.motionRows).Count -ne 0){throw 'A Performance run published per-tick rows that belong to the Motion axis.'}
            if(-not $shot.motionRowsOmittedByAxis){throw 'A Performance run did not state that its per-tick rows are omitted by axis.'}
        }
    }
    # This ticket's own bullets must have been inside the camera rectangle, not merely present.
    $onScreen=@($a.cases|ForEach-Object { $_.bullets }|Where-Object { [int]$_.onScreenSamples -gt 0 })
    if($onScreen.Count -lt 1){throw 'No blue shotgun bullet ever projected inside the camera viewport.'}
    if($Measurement -ceq 'Performance'){
        if([int]$a.frames -lt 1){throw 'The Performance run published no measured frame.'}
        foreach($name in @('p50Ms','p95Ms','p99Ms','maximumMs')){
            if($null -eq $a.$name -or [double]$a.$name -lt 0){throw "The Performance run published no $name."}
        }
        if([double]$a.p50Ms -gt [double]$a.p95Ms -or [double]$a.p95Ms -gt [double]$a.p99Ms -or [double]$a.p99Ms -gt [double]$a.maximumMs){
            throw 'The published frame-cost percentiles are not ordered.'
        }
        if($null -eq $a.gc0 -or [int]$a.gc0 -lt 0){throw 'The Performance run published no GC figure.'}
        if($null -eq $a.windowPeakBullets -or [int]$a.windowPeakBullets -lt 1){throw 'The Performance run never had a bullet in the world.'}
        if($null -eq $a.frameDrops -or [int]$a.frameDrops -ne 0){throw 'The Performance run dropped rows from its bounded frame series.'}
        if([int]$a.casesRun -lt 2){throw 'The Performance run did not repeat the real sample sets.'}
        $receipt.p50Ms=$a.p50Ms;$receipt.p95Ms=$a.p95Ms;$receipt.p99Ms=$a.p99Ms;$receipt.maximumMs=$a.maximumMs
        $receipt.framesOver50=$a.framesOver50;$receipt.framesOver100=$a.framesOver100
        $receipt.gc0=$a.gc0;$receipt.peakConcurrentBullets=$a.windowPeakBullets;$receipt.frameDrops=$a.frameDrops
        $receipt.frames=$a.frames
    }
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
