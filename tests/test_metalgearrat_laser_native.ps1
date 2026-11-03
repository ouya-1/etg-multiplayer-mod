#requires -Version 7.0
# #68: original MetalGearRatLaserBullets1 / LaserBullet, the laser-tip bullet the multi-beam attack
# fires at the real end of a real AIBeamShooter beam every 25 root ticks.
# The actor, its AIBulletBank and its MetalGearRatBeamsBehavior are discovered at runtime; the
# ticket's observations are read from the laser nodes of a COMPLETE original invocation only.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,64)][int]$Groups=1,
    [ValidateRange(15,90)][int]$Seconds=20
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Groups -lt 2){throw 'Performance requires overlapping original attacks.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='metalgearrat-laser-hold'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 68 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'Metal gear rat laser native entry is not admitted.'}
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
    schema=1;issue=68;projectileId='PRJ-BOSS-METALGEARRAT-LASER-BULLET';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;groups=$Groups;seconds=$Seconds;branch='laser-hold'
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
        # The whole-room camera fixture is what puts the actor, its beams and their tips inside one
        # view; at native zoom the beams run past the camera rectangle and the endpoint bullets are
        # never on screen at all. The driver publishes whether the fixture really owned the camera.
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
        if($peer.issue -ne 68 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original metal gear rat laser native checks failed or are incomplete.'}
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
        if($peer.schema -ne 1){throw "Peer $($peer.role) published an unexpected evidence schema."}
    }
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    # The bank and the actor must have been discovered from the live database, not guessed.
    if($a.bankScanned -lt 1 -or $a.bankMatches -lt 1 -or [string]::IsNullOrEmpty($a.actorEntry)){throw 'The original actor/bank was not discovered from the live database.'}
    if([int]$a.beamShooters -lt 2){throw "The discovered bank carries fewer than the root's own minimum of 2 AIBeamShooter components ($($a.beamShooters))."}
    # At least one COMPLETE original invocation must satisfy the ticket, and every kept invocation is
    # validated on its own nodes, so this is not a pooled count read as one attack.
    if([int]$a.keptInvocations -lt 1){throw 'No complete original MetalGearRatBeamsBehavior invocation satisfied the laser ticket.'}
    if([int]$a.validatedInvocations -ne [int]$a.keptInvocations){throw 'Not every kept invocation was validated on its own.'}
    if([int]$a.laserNodes -lt 1){throw 'No laser node was recorded on the authority.'}
    if(@($b.allLaserNodes).Count -ne 0 -or @($b.invocations).Count -ne 0){
        throw 'The client recorded local metal gear rat laser bullets, so its evidence is not replica-only.'}
    # The spawn-interval and dwell constants the driver scored against must be the original's own.
    if([int]$a.spawnIntervalTicks -ne 25){throw "The driver scored a spawn interval other than the original's 25 ticks ($($a.spawnIntervalTicks))."}
    if([int]$a.dwellTicks -ne 60){throw "The driver scored a dwell other than the original's 60 ticks ($($a.dwellTicks))."}
    if([math]::Abs([double]$a.tunedSpeed - 11) -gt 0.0001 -or [int]$a.rampTicks -ne 30){
        throw "The driver scored a ramp other than the original's 11 u/s over 30 ticks ($($a.tunedSpeed)/$($a.rampTicks))."}
    if([math]::Abs([double]$a.tileIgnoreSeconds - 1.25) -gt 0.0001){
        throw "The driver scored a tile-ignore window other than the original's 1.25s ($($a.tileIgnoreSeconds))."}
    if([int]$a.turnTick -ne 61 -or [int]$a.rampEndTick -ne 90){
        throw "The driver's turn/ramp boundaries are not the ones the original's Wait(60) and ChangeSpeed(30) imply ($($a.turnTick)/$($a.rampEndTick))."}
    # The observation window must really have contained bullets: a window spent on an empty arena is
    # a harness shortfall and is never a pass.
    if([int]$a.windowFrames -lt 1 -or [int]$a.windowBulletFrames -lt 1){
        throw "The measured window had no frame with live bullets (frames=$($a.windowFrames) withBullets=$($a.windowBulletFrames))."
    }
    if(-not $b.windowCoveredVolley -or [int]$b.windowBulletFrames -lt 1){
        throw "The client observed no frame with a live replicated projectile (withBullets=$($b.windowBulletFrames))."
    }
    if([bool]$a.roomCameraCertificateRead -and [int]$a.cameraFixtureFrames -lt 1){
        throw 'The whole-room camera fixture never owned the camera, so the picture cannot contain the whole firing geometry.'}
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
    # The laser bullets themselves must have been inside the camera rectangle, not merely present.
    $onScreen=@($a.allLaserNodes|Where-Object {[int]$_.onScreenSamples -gt 0})
    if($onScreen.Count -lt 1){throw 'No laser bullet ever projected inside the camera viewport.'}
    $receipt.actorEntry=$a.actorEntry;$receipt.bankMatches=$a.bankMatches;$receipt.seedsTried=$a.seedsTried
    $receipt.keptInvocations=$a.keptInvocations;$receipt.validatedInvocations=$a.validatedInvocations
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    # The client's ids come from the replicas it really received, by world id.
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($receipt.hostIds.Count -eq 0){throw 'The authority did not publish a laser bullet world id.'}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
    $missing=@($receipt.hostIds|Where-Object {$_ -notin $receipt.clientIds})
    if($missing.Count -ne 0){throw "The client never received host projectile id(s): $($missing -join ',')"}
    $streamed=@($b.remoteProjectiles|Where-Object {@($_.positions).Count -gt 1})
    if($streamed.Count -lt 1){throw 'The client published no replica trajectory series longer than one sample.'}
    # #68's own observations, read from the authority's published laser nodes. These are the ticket's
    # claims, asserted on the peer's own recorded values rather than on the driver's summary counts.
    $laser=@($a.allLaserNodes)
    foreach($node in $laser){
        if([string]::IsNullOrEmpty($node.prefab) -or [string]::IsNullOrEmpty($node.sprite)){throw 'A laser bullet carried no real prefab/sprite resource.'}
        if(-not $node.rendererEnabled -or [double]$node.width -le 0 -or [double]$node.height -le 0){
            throw 'A laser bullet had no real visible resource.'}
        if([double]$node.damage -le 0 -or -not $node.collidesWithPlayer){
            throw 'A laser bullet carried no damage or no player collision.'}
        if([uint32]$node.worldId -eq 0){throw 'A laser bullet carried no world id.'}
        if([int]$node.endTick -lt 0){throw 'A laser bullet never reached a native termination.'}
        # The spawn point must sit on a real beam's own end, and on exactly one of them.
        if([int]$node.candidateCount -lt 2){throw 'A laser bullet was scored against fewer than the two beams the original requires.'}
        if([int]$node.endpointMatches -ne 1){throw "A laser bullet's spawn point did not pin down exactly one live beam end (matches=$($node.endpointMatches))."}
        if([int]$node.endpointFiringMatches -lt 1){throw 'The beam that matched a laser bullet spawn point was not firing.'}
        if([math]::Abs([double]$node.endpointBestResidual) -gt [double]$node.endpointTolerance){
            throw "A laser bullet's spawn point disagrees with the beam's own Origin + normalized(Direction) * MaxBeamLength ($($node.endpointBestResidual))."}
        if([math]::Abs([double]$node.spawnDirection) -gt 0.01 -or [math]::Abs([double]$node.spawnSpeed) -gt 0.01){
            throw 'A laser bullet was not born stationary on the beam tip.'}
        if([int]$node.ignoreCalls -ne 1 -or [int]$node.ignoreWrongArgument -ne 0 -or
            [math]::Abs([double]$node.ignoreSeconds - 1.25) -gt 0.0001 -or [int]$node.ignoreTick -lt 0){
            throw 'A laser bullet did not run the original IgnoreTileCollisionsFor(1.25) exactly once with 1.25.'}
        # #287: the fixture samples tileCollisionIgnored (tests/MetalGearRatLaserInstance.cs:591) from the
        # bank's spawn callback, i.e. before the child script's first DoTick; LaserBullet.Top() only then
        # (decompiled/MetalGearRatLaserBullets1.cs:13) calls Projectile.IgnoreTileCollisionsFor(1.25), which sets CollideWithTileMap=false
        # (decompiled/Projectile.cs:1384-1387). Projectile.Update puts it back when the 1.25s timer
        # expires (decompiled/Projectile.cs:1050-1061). The spawn-instant flag is therefore false by
        # construction and can never witness the suppression; the call above and this window's far end can.
        # The driver classifies a node the original's own prefab terminated before tick 90 as endedEarly;
        # those may die before the far end, which tests/projectile-instances/metalgearrat-laser-hold.json:128
        # leaves to the driver's uncovered accounting, while a node that did not end early must show the
        # restoration that Projectile.Update's 1.25s timer performs.
        if([bool]$node.tileCollisionRestored){
            if([int]$node.ignoreEndTick -le [int]$node.ignoreTick){
                throw "A laser bullet restored its tile collisions not after the ignore call (ignoreEndTick=$($node.ignoreEndTick) <= ignoreTick=$($node.ignoreTick))."}
        }elseif(-not [bool]$node.endedEarly){
            throw 'A laser bullet that outlived its dwell never showed its tile collisions restored.'}
        if([int]$node.turnTick -ne 61){throw "A laser bullet did not turn on the tick the original's Wait(60) implies ($($node.turnTick))."}
        if([int]$node.rampEndTick -ne 90){
            # 90 tick 前结束只能是原版自己的原生终止：要求结束时已过转向 tick、转向那 tick 已在移动、
            # 且记录了真实 nativeTermination；驻留期内结束或终止不可证都不算通过。活到 90 tick 的
            # 节点仍必须在 90 完成加速（rampCompleted/endedEarly 由驱动按自身逐 tick 序列分类发布）。
            if(-not $node.endedEarly){throw "A laser bullet neither finished its ramp on tick 90 nor was ended early by a native termination ($($node.rampEndTick))."}
            if([int]$node.endTick -lt [int]$node.turnTick){throw "A laser bullet ended during its dwell ($($node.endTick) < $($node.turnTick))."}
            if([int]$node.firstMoveTick -ne [int]$node.turnTick){throw "A laser bullet ended early before its turn ($($node.firstMoveTick) vs $($node.turnTick))."}
            if([string]::IsNullOrEmpty([string]$node.nativeTermination)){throw 'A laser bullet ended early without a recorded native termination.'}
        }
        if([int]$node.moveBad -ne 0 -or [int]$node.directionEarlyBad -ne 0){
            throw 'A laser bullet moved or turned during its dwell.'}
        if([int]$node.speedBad -ne 0 -or [int]$node.positionBad -ne 0){
            throw "A laser bullet's sampled position or speed disagrees with the original's own 11/30 ramp."}
        if([math]::Abs([double]$node.aimResidual) -gt 0.02){
            throw "A laser bullet's Direction at the turn disagrees with AimDirection ($($node.aimResidual))."}
        if([int]$node.nonFinite -ne 0){throw 'A laser bullet produced a non-finite measurement.'}
    }
    # The 25-tick cadence, per invocation: the first fire lands on the root's own 25th tick and every
    # later one is exactly 25 ticks after the previous one.
    foreach($invocation in @($a.invocations|Where-Object usable)){
        if([int]$invocation.spawnTicksDropped -ne 0){throw 'An invocation published a truncated spawn-tick list.'}
        $ticks=@($invocation.spawnTicks|ForEach-Object {[int]$_})
        if($ticks.Count -lt 3){throw "An invocation carried fewer than the three spawns the 25-tick cadence needs ($($ticks.Count))."}
        if($ticks[0] -ne 25){throw "An invocation's first spawn was not on the root's 25th tick ($($ticks[0]))."}
        for($i=1;$i -lt $ticks.Count;$i++){
            if($ticks[$i]-$ticks[$i-1] -ne 25){throw "An invocation's spawns are not exactly 25 root ticks apart ($($ticks -join ','))."}
        }
        if([int]$invocation.nodes -ne $ticks.Count){throw 'An invocation published a different number of nodes than spawn ticks.'}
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
