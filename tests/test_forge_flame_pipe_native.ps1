#requires -Version 7.0
# #74: the original ForgeFlamePipeController -- a *hit-activated contact zone*, not a flying
# projectile. The shipped pipe prefab is discovered from the LIVE dungeon room prototypes (it is an
# environment contact zone with no RobotDave getter and no BraveResources name), placed through the
# engine's own DungeonPlaceableBehaviour.InstantiateObject, and then left entirely alone: its own
# Start() combines its own two specRigidbody delegates, its own HandleBurst coroutine runs the spew,
# and its own PixelColliders[1].TriggerCollisions walk applies the damage. The activation this entry
# drives is the original's own reachable one -- the player's native input path firing a real bullet
# into the pipe's own non-trigger body collider -- never a private call and never a fabricated burst.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,16)][int]$Groups=1,
    [ValidateRange(15,90)][int]$Seconds=20
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Groups -lt 2){throw 'Performance requires several real flame pipes on the original spew.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='forge-flame-pipe-contact'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 74 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'Forge flame pipe native entry is not admitted.'}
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
    schema=1;issue=74;projectileId='AREA-ENV-FORGE-FLAME';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;groups=$Groups;seconds=$Seconds;recordType='hit-activated-contact-zone'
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
    # This entry deliberately does NOT carry -ProjectileInstanceArena: the contact zone is measured in
    # the naturally generated start room, and the driver refuses the deterministic projectile arena
    # outright (InstanceFatal(!instanceArenaRequested, 'FAIL_ARENA', ...)), so requesting it would make
    # every run fail by construction. The room name and layout hash it really measured in are asserted
    # below instead, so the two peers still cannot silently measure in different geometry.
    $arguments=@('-NoProfile','-File',(Join-Path $PSScriptRoot 'run_real_play_probe.ps1'),
        '-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived','-ProductPath',$ProductPath,
        '-ProjectileInstance',$instance,'-ProjectileSeconds',$Seconds,
        '-ProjectileCount',$Groups,'-ProjectileObservation',$Measurement,'-ProjectileFrameRate',60,
        '-OutputDirectory',$receipt.nativeRun,'-RoleCount',2,'-DifferentCharacters',
        # The whole-room camera fixture is what puts the placed pipe, its own ShootPoint and both real
        # bodies in the contact band inside one view; at native zoom the pipe sat outside the camera
        # rectangle. The driver publishes whether at least one real pipe really projected inside the
        # camera viewport while it spewed.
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
    # The launch really carried this entry's own contract: the runner's enumerated argument list is
    # where the instance id is admitted, and the driver echoes back the measurement and the requested
    # count it was really handed.
    if($native.projectileInstance -cne $instance -or [int]$native.projectileInstanceIssue -ne 74){throw 'The runner did not carry this entry as its admitted instance.'}
    if($native.cameraView -cne 'room' -or $native.clockSource -cne 'product' -or
        $native.graphicsBackend -cne 'native' -or $native.screenshotCapture -cne 'unity'){throw 'The runner carried a camera, clock, backend or screenshot contract this entry was not frozen for.'}
    $a=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'A\projectile-instance.json') -Raw|ConvertFrom-Json
    $b=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'B\projectile-instance.json') -Raw|ConvertFrom-Json
    foreach($peer in @($a,$b)){
        if($peer.issue -ne 74 -or $peer.instanceId -cne $instance -or
            $peer.projectileId -cne 'AREA-ENV-FORGE-FLAME' -or
            $peer.runtimeType -cne 'ForgeFlamePipeController' -or
            $peer.recordType -cne 'hit-activated-contact-zone' -or
            $peer.measurement -cne $Measurement -or [int]$peer.requested -ne $Groups -or
            -not $peer.validated -or -not $peer.passed -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original ForgeFlamePipeController native checks failed or are incomplete.'}
        if(-not $peer.collisionAndDamageUnmodified -or -not $peer.nativeEffectsUnmodified){throw 'Collision/damage or native effects were modified.'}
        # #74 判据纠正（momus-74 W1）：playerInsideBand 只对权威端（真实驱动方）要求；A 端还必须
        # 有真实 trigger-hold 接触带证据（frames>=1/overlaps>=1/rowsDropped==0），但它是接触带证据，
        # 不是激活通路。
        if($peer.role -ceq 'A'){
            if(-not $peer.playerInsideBand){throw 'The authority never stood its own real player body inside the discovered contact band.'}
            $td=$peer.triggerDrive
            if($null -eq $td -or $td.primary -cne 'trigger-hold' -or [int]$td.frames -lt 1 -or
                [int]$td.overlaps -lt 1 -or [int]$td.rowsDropped -ne 0){
                throw "The authority published no real trigger-hold contact-band evidence (frames=$($td.frames) overlaps=$($td.overlaps) rowsDropped=$($td.rowsDropped))."}
        }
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
        # Every bounded collection's truncation must be published, never silent.
        if([int]$peer.rowDrops -ne 0 -or [int]$peer.frameDrops -ne 0 -or [int]$peer.sparksDropped -ne 0 -or
            [int]$peer.remoteRowsDropped -ne 0){throw "Peer $($peer.role) truncated a bounded series: rows=$($peer.rowDrops) frames=$($peer.frameDrops) sparks=$($peer.sparksDropped) replicas=$($peer.remoteRowsDropped)"}
        if([int]$peer.placed -ne [int]$peer.requested){throw "Peer $($peer.role) placed $($peer.placed) of the requested $($peer.requested) real flame pipes."}
        if([int]$peer.placed -lt 1){throw "Peer $($peer.role) placed no real ForgeFlamePipeController."}
        if([int]$peer.placementScans -lt 1){throw "Peer $($peer.role) scanned no real room cell for placement."}
        if([string]::IsNullOrEmpty($peer.roomName) -or [string]::IsNullOrEmpty($peer.layoutHash)){throw "Peer $($peer.role) published no room name or layout hash."}
        # The prefab is discovered from the live dungeon, not guessed: the scan counts, the discovery
        # source and every candidate key are published.
        $config=$peer.config
        if($null -eq $config){throw "Peer $($peer.role) published no discovered prefab configuration."}
        if([int]$config.prototypesScanned -lt 1 -or [int]$config.placedScanned -lt 1 -or [int]$config.pipesFound -lt 1){
            throw "Peer $($peer.role) discovered the prefab from no live prototype (prototypes=$($config.prototypesScanned) placed=$($config.placedScanned) hits=$($config.pipesFound))."}
        if([string]::IsNullOrEmpty($config.sortedKeys) -or [string]::IsNullOrEmpty($config.discoverySource)){throw "Peer $($peer.role) published no discovery keys or source."}
        if([string]::IsNullOrEmpty($config.components) -or $config.components -notmatch 'ForgeFlamePipeController'){
            throw "Peer $($peer.role) discovered a prefab that does not carry a ForgeFlamePipeController."}
        # The prefab's own serialized values must really be there, and must be the ones the placed
        # copies run on: a decompiled default is never accepted in their place.
        if([double]$config.damageToEnemies -le 0 -or [double]$config.timeToSpew -le 0 -or
            [double]$config.timeBetweenBullets -le 0 -or [int]$config.vfxCount -lt 1 -or
            [int]$config.triggerColliderCount -lt 1 -or [int]$config.colliderCount -lt 2 -or
            [string]::IsNullOrEmpty($config.endSpriteName) -or [string]::IsNullOrEmpty($config.outAnimationName) -or
            [string]::IsNullOrEmpty($config.shootPointPath)){
            throw "Peer $($peer.role) discovered a prefab without its own positive damage/duration/period, vfx, broken sprite and two pixel colliders including a trigger (damage=$($config.damageToEnemies) spew=$($config.timeToSpew) period=$($config.timeBetweenBullets) vfx=$($config.vfxCount) trigger=$($config.triggerColliderCount) colliders=$($config.colliderCount) end=$($config.endSpriteName) out=$($config.outAnimationName) shootPoint=$($config.shootPointPath))."}
        $pipes=@($peer.pipes)
        if($pipes.Count -ne [int]$peer.placed){throw "Peer $($peer.role) published $($pipes.Count) pipe rows for $($peer.placed) placed pipes."}
        $profiles=0
        foreach($pipe in $pipes){
            if([string]::IsNullOrEmpty($pipe.components) -or $pipe.components -notmatch 'ForgeFlamePipeController'){
                throw "Peer $($peer.role) pipe $($pipe.ordinal) does not carry a ForgeFlamePipeController."}
            if($pipe.positionMatchesCell -ne $true){throw "Peer $($peer.role) pipe $($pipe.ordinal) did not land on the deterministic cell it was placed at."}
            if([int]$pipe.triggerColliderIndex -lt 0){throw "Peer $($peer.role) pipe $($pipe.ordinal) kept no real trigger collider for the original's damage loop."}
            if($pipe.shootPointResolved -ne $true -or [string]::IsNullOrEmpty($pipe.shootPointPath)){throw "Peer $($peer.role) pipe $($pipe.ordinal) has no resolved ShootPoint."}
            if([int]$pipe.damageRowsDropped -ne 0){throw "Peer $($peer.role) pipe $($pipe.ordinal) dropped $($pipe.damageRowsDropped) damage row(s)."}
            if([int]$pipe.timelineRowsDropped -ne 0){throw "Peer $($peer.role) pipe $($pipe.ordinal) dropped $($pipe.timelineRowsDropped) timeline row(s)."}
            # The placed copy must really run on the discovered prefab profile, value for value.
            if([double]$pipe.damageToEnemies -eq [double]$config.damageToEnemies -and
                [double]$pipe.timeToSpew -eq [double]$config.timeToSpew -and
                [double]$pipe.timeBetweenBullets -eq [double]$config.timeBetweenBullets -and
                [int]$pipe.direction -eq [int]$config.direction -and
                $pipe.endSpriteName -ceq $config.endSpriteName -and
                $pipe.loopAnimationName -ceq $config.loopAnimationName -and
                $pipe.outAnimationName -ceq $config.outAnimationName){$profiles++}
        }
        if($profiles -ne $pipes.Count){throw "Peer $($peer.role) ran $profiles of $($pipes.Count) placed pipes on the discovered prefab profile."}
        # The observation window must really have contained live projectiles and a really spewing pipe:
        # a window spent on a silent pipe is a harness shortfall and is never a pass.
        if([int]$peer.windowFrames -lt 1 -or [int]$peer.frames -lt 1){
            throw "Peer $($peer.role) measured no frame inside the measured window (frames=$($peer.windowFrames) sampled=$($peer.frames))."}
        # #74 判据纠正（W2）：该管不是弹丸实体；只有权威端的激活弹丸真实存在时才要求有弹丸帧。
        if($peer.role -ceq 'A' -and [int]$peer.projectilesCreated -gt 0 -and [int]$peer.windowBulletFrames -lt 1){
            throw "The authority measured no frame holding its activation projectile (withBullets=$($peer.windowBulletFrames))."}
    }
    if($a.role -cne 'A' -or $b.role -cne 'B'){throw 'Native peer roles differ.'}
    if($a.roomName -cne $b.roomName -or $a.layoutHash -cne $b.layoutHash -or
        [int]$a.roomIndex -ne [int]$b.roomIndex){throw 'The two peers did not measure in the same room, layout hash and room index.'}
    $cellA=@($a.pipes|ForEach-Object {"$($_.spawnCellX),$($_.spawnCellY)"})
    $cellB=@($b.pipes|ForEach-Object {"$($_.spawnCellX),$($_.spawnCellY)"})
    if(($cellA -join '|') -cne ($cellB -join '|')){throw 'The two peers did not place their pipe copies at the same deterministic cells.'}
    # #74 判据纠正（momus-74 W8）：双端世界一致 = 房间/放置格（上方）+ discovered prefab 配置档逐值
    # + 逐管 trigger 碰撞体一致。
    foreach($field in @('prefab','endSpriteName','loopAnimationName','outAnimationName','shootPointPath','colliderSummary')){
        if("$($a.config.$field)" -cne "$($b.config.$field)"){throw "The two peers published different discovered config.$field."}
    }
    foreach($field in @('damageToEnemies','timeToSpew','coneAngle','timeBetweenBullets','direction')){
        if([double]$a.config.$field -ne [double]$b.config.$field){throw "The two peers published different discovered config.$field."}
    }
    $pipesA=@($a.pipes); $pipesB=@($b.pipes)
    for($i=0;$i -lt $pipesA.Count;$i++){
        if([int]$pipesA[$i].triggerColliderIndex -ne [int]$pipesB[$i].triggerColliderIndex){
            throw "The two peers disagree on the trigger collider index of pipe $i."}
        if("$($pipesA[$i].colliderSummary)" -cne "$($pipesB[$i].colliderSummary)"){
            throw "The two peers disagree on the collider summary of pipe $i."}
    }
    # The authority's own latch is the subject: the original's private m_hasBurst must really have been
    # latched by a real activator, exactly once, and the whole original burst must have run to its own
    # exit with its own sprite, its own vfx, its own sparks and its own damage. The activation fields
    # are published on the authority's rows only, so the key is tested for presence rather than read
    # from a missing property -- otherwise an absent key would read as 0 and count as latched.
    $latched=@($a.pipes|Where-Object {
        $_.PSObject.Properties.Name -contains 'burstStartFrame' -and [int]$_.burstStartFrame -ge 0})
    # #74 D3: every placed pipe must be latched by its own real bullet -- Motion requests 1 pipe
    # (1/1) and Performance requests several (2/2) -- not just the first one.
    if($latched.Count -ne [int]$a.placed){
        throw "The authority latched $($latched.Count) of its $($a.placed) placed flame pipes (activationSource=$($a.activationSource) attempts=$($a.driveAttempts) projectiles=$($a.projectilesCreated))."}
    # #74 判据纠正（W4/W5）：票面从未要求该管自己生成弹丸，也不要求激活弹丸来自玩家 forceFire；
    # 玩家弹丸只作 control 记录，只有它真实存在时才要求 world id 可读。
    if([int]$a.projectilesCreated -gt 0){
        if(@($a.seenIds).Count -lt 1){throw 'The authority created a projectile but observed none of its own real projectile world ids.'}
        $receipt.activationCrossPeer='replicated-activator'
    } else {
        $receipt.activationCrossPeer='uncovered: no product-replicated activator projectile'
    }
    foreach($pipe in $latched){
        if($pipe.activationSource -ceq 'control-fire' -and [int]$pipe.driveAttempts -lt 1){
            throw "Authority pipe $($pipe.ordinal) reports control-fire without a real press aimed at it."}
        if($pipe.activatorWasProjectile -ne $true -and $pipe.activatorWasBeam -ne $true){
            throw "Authority pipe $($pipe.ordinal) latched without recording the real activator rigidbody it was latched by."}
        if([int]$pipe.burstStarts -ne 1){throw "Authority pipe $($pipe.ordinal) started $($pipe.burstStarts) bursts, so the original's own latch did not latch."}
        if($pipe.fireSpriteSet -ne $true){throw "Authority pipe $($pipe.ordinal) never set its own broken sprite ($($pipe.endSpriteName)) on burst."}
        if([int]$pipe.framesRendererOn -lt 1){throw "Authority pipe $($pipe.ordinal) never enabled its own vfx renderers."}
        if([int]$pipe.loopClipPlayed -lt 1){throw "Authority pipe $($pipe.ordinal) never played its own loop animation $($pipe.loopAnimationName)."}
        if([int]$pipe.sparksAttributed -lt 1){throw "Authority pipe $($pipe.ordinal) never emitted the original's own linear spark burst from its own ShootPoint."}
        if([int]$pipe.exitFrame -lt 0 -or [int]$pipe.framesRendererOff -lt 1){
            throw "Authority pipe $($pipe.ordinal) never reached its own exit and disabled its vfx renderers (exitFrame=$($pipe.exitFrame) framesOff=$($pipe.framesRendererOff))."}
        if([int]$pipe.outClipPlayed -lt 1){throw "Authority pipe $($pipe.ordinal) never played its own out animation $($pipe.outAnimationName) on exit."}
        if([double]$pipe.spewSeconds -le 0){throw "Authority pipe $($pipe.ordinal) published no real spew duration."}
        if([int]$pipe.damageEvents -lt 1){throw "Authority pipe $($pipe.ordinal) applied none of its own environment/fire damage to a body in its own trigger list."}
        if([int]$pipe.triggerFrames -lt 1){throw "Authority pipe $($pipe.ordinal) never had a real body in its own trigger list."}
        if(@($pipe.contactBodies).Count -lt 1){throw "Authority pipe $($pipe.ordinal) published no real body that entered its own trigger list."}
        # The damage really applied must be the original's own pair of values: the pipe's own
        # DamageToEnemies for an AIActor, and 0.5 for any other GameActor, both Fire/Environment.
        $enemyDamage=[double]$pipe.damageToEnemies
        $exact=@($pipe.damageRows|Where-Object {
            ([double]$_.amount -eq $enemyDamage -and $_.enemy -eq $true) -or
            ([double]$_.amount -eq 0.5 -and $_.enemy -ne $true)})
        if($exact.Count -lt 1){
            throw "Authority pipe $($pipe.ordinal) published no damage row carrying its own exact $enemyDamage (enemy) or 0.5 (player) amount."}
    }
    # #74 判据纠正（momus-74 W9）：真实接触带必须同时有原版 0.5（player）与 DamageToEnemies（AIActor）
    # 两档真实伤害行；缺一即失败。
    $sawPlayerAmount=$false; $sawEnemyAmount=$false
    foreach($pipe in @($a.pipes)){
        foreach($row in @($pipe.damageRows)){
            if($row.enemy -ne $true -and [double]$row.amount -eq 0.5){$sawPlayerAmount=$true}
            if($row.enemy -eq $true -and [double]$row.amount -eq [double]$pipe.damageToEnemies){$sawEnemyAmount=$true}
        }
    }
    if(-not ($sawPlayerAmount -and $sawEnemyAmount)){
        throw "The real contact band published no real 0.5 (player) and/or DamageToEnemies (AIActor) damage row (player=$sawPlayerAmount enemy=$sawEnemyAmount)."}
    # The client must never run the original activation itself: the burst is the authority's, and the
    # driver asserts that on the client as a required observation. The client's own pipe rows carry no
    # activation fields at all (WriteForgeFlamePipeEvidence in tests/ForgeFlamePipeInstance.cs adds
    # them under role "A"), so
    # the client is judged from its own replica table below, and its rows are asserted not to carry the
    # authority-only activation keys rather than read from values that would default to zero.
    $authorityOnly=@('burstStartFrame','burstStarts','activatorWasProjectile','activatorWasBeam','fireSpriteSet')
    foreach($pipe in @($b.pipes)){
        $carried=@($authorityOnly|Where-Object {$pipe.PSObject.Properties.Name -contains $_})
        if($carried.Count -ne 0){throw "The client published the authority-only activation key(s) $($carried -join ',') on pipe $($pipe.ordinal)."}
    }
    if([int]$b.driveAttempts -ne 0){throw "The client drove the activation input itself ($($b.driveAttempts) press(es))."}
    # The client's own replica table is what it is judged from, and its id set is legitimately a
    # SUBSET: the product broadcasts at most 24 records per packet every ProjectileSnapshotInterval =
    # 0.05 s (src/EtgMultiplayerProjectiles.cs TickProjectileSync) and expires a client entry after
    # 0.75 s without a packet, so the authority's fire is never held whole on the client. The join is
    # therefore "at least one replica arrived, at least one id matches a host id, no foreign id" --
    # never a 1:1 count.
    # #74 判据纠正（momus-74 W7）：跨端逐 id join 只适用于真实被产品复制的 activator（玩家弹）。
    # 该管自身喷发/伤害不是弹丸实体、产品侧不复制该接触区 ⇒ 无 activator 弹丸时记 uncovered，不 fail。
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if([int]$a.projectilesCreated -gt 0){
        if($receipt.hostIds.Count -eq 0){throw 'The authority published no world id for its own real projectile.'}
        if([int]$b.remoteReceived -lt 1){throw 'The client received no replicated projectile at all.'}
        if([int]$b.remoteSampled -lt 1){throw 'The client resolved no live replicated Projectile.'}
        if([int]$b.remoteMissingSpriteSamples -ne 0){throw 'A sampled replica resolved no real sprite.'}
        if([int]$b.remoteRendererDisabledSamples -ne 0){throw 'A sampled replica had a disabled renderer.'}
        if([int]$b.remoteOnScreenSamples -lt 1){throw 'No sampled replica projected inside the camera viewport.'}
        if($receipt.clientIds.Count -lt 1){throw 'The client published no world id for any replicated projectile.'}
        $foreign=@($receipt.clientIds|Where-Object {$_ -notin $receipt.hostIds})
        if($foreign.Count -ne 0){throw "The client published projectile id(s) the authority never recorded: $($foreign -join ',')"}
        $match=@($receipt.clientIds|Where-Object {$_ -in $receipt.hostIds})
        if($match.Count -lt 1){throw 'No client projectile id matched an authority world id.'}
    } else {
        $receipt.crossPeerIds='uncovered: the pipe has no own projectile and the product does not replicate its contact zone'
    }
    # The pipe's own spew is an environment contact zone, not a projectile, so this entry does not
    # claim the spew is replicated; it claims only that the authority's real fire reached the client.
    # #74 判据纠正（W10）：FireBullet 只有票面“只记录未覆盖”的地位；计数存在即发布，>0 也不 fail。
    if($a.PSObject.Properties.Name -contains 'fireBulletCalls'){
        $receipt.fireBulletCalls=[int]$a.fireBulletCalls
        $receipt.bulletsFromBank=[int]$a.bulletsFromBank
        $receipt.observedExternalFireBullet=([int]$a.fireBulletCalls -gt 0)
    } else {throw 'The authority evidence published no FireBullet call count.'}
    $receipt.activationSource=$a.activationSource
    $receipt.activationCrossPeerMode=$receipt.activationCrossPeer
    $receipt.targetSpawned=$a.targetSpawned
    $receipt.targetFramesNonZeroVelocity=$a.targetFramesNonZeroVelocity
    $receipt.configPrefab=$a.config.prefab
    $receipt.configDamageToEnemies=$a.config.damageToEnemies
    $receipt.configTimeToSpew=$a.config.timeToSpew
    $receipt.configTimeBetweenBullets=$a.config.timeBetweenBullets
    $receipt.configColliderSummary=$a.config.colliderSummary
    $receipt.pipesPlaced=$a.placed;$receipt.pipesLatched=$latched.Count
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
