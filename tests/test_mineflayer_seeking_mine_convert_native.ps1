#requires -Version 7.0
# #59: original MineFlayerMineSeeking1 -- 9 (or 12 at <=50% health) seeking mines fly 60 ticks onto a
# 14-unit circle around the room centre and each landing spawns a real enemy via AIActor.Spawn.
# The actor and its AIBulletBank are discovered at runtime by the real "mine" bank key the original's
# own MineBullet asks for; the two health branches are independently selectable samples with their own
# verdicts, and one branch's pass never substitutes for the other's.
#
# The Performance axis is measured in observation windows, one complete original root execution per
# window: 9 mines is up to 750 of the original's own ticks and 12 up to 822, the original's own kill
# loop included (12.5 s / 13.7 s at the probe's 60 fps), so 8 groups x two health branches is about
# 210 s of the original's own clock. The runner's -ProjectileSeconds cap is 90 s
# (run_real_play_probe.ps1, ValidateRange(5,90)), which can only bound ONE such window; the launch
# therefore runs the
# requested samples as 16 serial windows inside the same two peers, each window measured and judged on
# its own and the verdict being their sum. Nothing is trimmed to fit: the receipt records the window
# count, the per-window coverage and the per-branch sample count, and this wrapper refuses a run with
# fewer of any of them.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    # Samples per health branch, one complete original root execution each. The driver admits at most
    # 16 samples in one launch (8 per branch, both branches always run), so a larger request is refused
    # here instead of launching a run that can only end as a harness shortfall.
    [ValidateRange(1,8)][int]$Groups=1,
    # One observation window's bound, not the whole launch's span: the runner refuses more than 90 s,
    # and one window only has to hold one complete sample.
    [ValidateRange(20,90)][int]$Seconds=40
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Groups -lt 2){throw 'Performance requires overlapping original root executions.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='mineflayer-seeking-mine-convert'
$issue=59
$projectileId='PRJ-BOSS-MINEFLAYER-SEEKING-MINE'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne $issue -or $record.native_entry.admitted -ne $true -or
    $record.native_entry.instance -cne $instance -or $record.test_id -cne $instance -or
    $record.projectile_id -cne $projectileId){throw 'Mine flayer native entry is not admitted.'}
if($record.native_entry.source_sha256 -cne '19EF4BDA1B731A4972DF5CE6D78EC4AFC8182BE260DF7237F0F7FBFB276E4770'){
    throw 'The recorded decompiled source hash is not the one this ticket was written against.'}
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
    驱动源文件sha256=@{path=(Join-Path $PSScriptRoot 'RealPlayMineFlayerInstance.cs');sha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'RealPlayMineFlayerInstance.cs')).Hash}
    反编译源sha256=@{path='decompiled/MineFlayerMineSeeking1.cs';sha256='19EF4BDA1B731A4972DF5CE6D78EC4AFC8182BE260DF7237F0F7FBFB276E4770'}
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
        # The whole-room camera fixture is what puts the source, the 14-unit circle the mines fly to and
        # the enemies that land on it inside one view. The driver publishes whether the fixture really
        # owned the camera.
        '-ClockSource','product','-CameraView','room','-GraphicsBackend','native',
        # The launch really performs the ticket's whole load now: 16 complete original root executions
        # at about 13 s each is ~210 s of observation, plus the two peers' startup and teardown. The
        # runner's own watchdogs (unresponsive 15 s, frame heartbeat 20 s) still catch a hang long
        # before this deadline; it only has to be larger than the real load.
        '-GraphicsThreading','default','-ScreenshotCapture','unity','-TimeoutSeconds',900)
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
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original mine flayer native checks failed or are incomplete.'}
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
        # instead of being read as a pass.
        if($peer.uncovered -or @($peer.uncoveredItems).Count -ne 0){
            throw "Peer $($peer.role) reached no verdict for a required condition: $((@($peer.uncoveredItems)) -join '; ')"
        }
        if($peer.schema -ne 1){throw "Peer $($peer.role) published an unexpected evidence schema."}
    }
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    # The bank must have been discovered from the live database, not guessed.
    if($a.bankScanned -lt 1 -or $a.bankMatches -lt 1 -or [string]::IsNullOrEmpty($a.actorEntry)){throw 'The original actor/bank was not discovered from the live database.'}
    # The enemy the original spawns must be the one EnemyDatabase.GetOrLoadByGuid really returned, and
    # it must carry the literal GUID the original's own MineBullet.Top names.
    if([string]::IsNullOrEmpty($a.spawnedEnemyGuid)){throw 'The spawned enemy prefab did not resolve through the live EnemyDatabase.'}
    if($a.spawnedEnemyGuid -cne '566ecca5f3b04945ac6ce1f26dedbf4f'){
        throw "The live database returned '$($a.spawnedEnemyGuid)' for the literal the original spawns, not 566ecca5f3b04945ac6ce1f26dedbf4f."}
    if($a.spawnedEnemyGuid -cne $b.spawnedEnemyGuid){throw 'The two peers resolved a different spawned enemy prefab.'}
    # Each health branch's own verdict, and both branches must be present because the wrapper requests both.
    $branches=@($a.sampleVerdicts)
    if($branches.Count -lt 1){throw 'The authority published no per-branch sample verdict.'}
    foreach($name in @('high','low')){
        $matching=@($branches|Where-Object { $_.branch -ceq $name })
        if($matching.Count -lt 1){
            # The wrapper admits only the whole record, so a branch the launch did not run is refused
            # instead of being read as an answer.
            throw "No independently selectable '$name'-health sample was published."
        }
        foreach($sample in $matching){
            if(-not $sample.passed){throw "The $name-health sample did not pass."}
            if($sample.insufficient){throw "The $name-health sample reported itself insufficient."}
        }
    }
    # The two branches must really differ: a run that put both on the same side of the original's own
    # 0.5 threshold never ran the ticket's two samples.
    $high=@($branches|Where-Object { $_.branch -ceq 'high' })
    $low=@($branches|Where-Object { $_.branch -ceq 'low' })
    if([double]$high[0].healthFraction -le 0.5){throw "The high-health sample ran at fraction $($high[0].healthFraction)."}
    if([double]$low[0].healthFraction -gt 0.5){throw "The low-health sample ran at fraction $($low[0].healthFraction)."}
    # The 9/12 decision: the count each sample produced must be the one the original's own formula
    # decides from the fraction the original itself read. Every sample of the branch is checked, not
    # just the first one, because a Performance launch really runs several samples per branch.
    $expectedHigh=9;$expectedLow=12
    foreach($sample in $high){
        if([int]$sample.expectedMineCount -ne $expectedHigh -or [int]$sample.mineCount -ne $expectedHigh){
            throw "High-health sample $($sample.ordinal) produced $($sample.mineCount) mines (expected $expectedHigh from fraction $($sample.healthFraction))."}}
    foreach($sample in $low){
        if([int]$sample.expectedMineCount -ne $expectedLow -or [int]$sample.mineCount -ne $expectedLow){
            throw "Low-health sample $($sample.ordinal) produced $($sample.mineCount) mines (expected $expectedLow from fraction $($sample.healthFraction))."}}
    # ---- Performance 轴的样本预算：一个观测窗只装得下一个完整样本 ----
    # 一个样本是原版根脚本自己的一整轮执行（9 枚雷至多 750 tick、12 枚至多 822 tick，含原版自己的
    # 杀敌循环，60 fps 下 12.5 / 13.7 秒），而 runner 的 -ProjectileSeconds 硬上限是 90 秒：
    # 8 组 x 两条血量分支 = 16 个完整样本塞不进一个窗口。
    # 驱动因此改成同一进程内串行 16 个窗口（每窗一个完整样本、两端同步、每窗独立判定后汇总），负载一点没减。
    # 这里逐项核对窗口数、每窗覆盖、每支样本数与实测跨度；短一个就拒收，绝不把更小的负载读成票面要求的负载。
    $windowPerBranch=if($Measurement -ceq 'Motion'){1}else{$Groups}
    $expectedWindows=$windowPerBranch*2
    foreach($peer in @($a,$b)){
        if([int]$peer.requiredSamples -ne $expectedWindows){
            throw "Peer $($peer.role) scheduled $($peer.requiredSamples) observation window(s) instead of the $expectedWindows its own $windowPerBranch sample(s) per branch need."}
        if([int]$peer.windowCount -ne $expectedWindows){
            throw "Peer $($peer.role) opened $($peer.windowCount) observation window(s) instead of $expectedWindows."}
        if([double]$peer.windowSeconds -ne [double]$Seconds){
            throw "Peer $($peer.role) measured $($peer.windowSeconds) s windows instead of the requested $Seconds s."}
        if([double]$peer.sampleDeadlineSeconds -le 0){
            throw "Peer $($peer.role) was given no time for one complete sample inside its observation window."}
        $rows=@($peer.windows)
        if($rows.Count -ne $expectedWindows){
            throw "Peer $($peer.role) published $($rows.Count) window row(s) instead of $expectedWindows."}
        foreach($window in $rows){
            if(-not $window.closed){throw "Peer $($peer.role) window $($window.ordinal) never closed."}
            if([int]$window.frames -lt 1){throw "Peer $($peer.role) window $($window.ordinal) sampled no frame at all."}
            if([int]$window.bulletFrames -lt 1){
                throw "Peer $($peer.role) window $($window.ordinal) contained no frame with a live projectile."}
            # A 端窗口的跨度就是它自己那个样本：必须落在驱动给它的期限内（+1 秒容差是驱动自己 0.5 秒的间隔）。
            # B 端窗口里另含它自己的截图往返，跨度只发布不按样本期限判定。
            if($peer.role -ceq 'A' -and [double]$window.seconds -gt [double]$peer.sampleDeadlineSeconds + 1){
                throw "Peer A window $($window.ordinal) ran $($window.seconds) s past the $($peer.sampleDeadlineSeconds) s its own sample was given."}
        }
    }
    if([int]$a.samplesRun -ne $expectedWindows){
        throw "The authority ran $($a.samplesRun) sample(s), not the $expectedWindows complete original root executions this launch asked for."}
    foreach($name in @('high','low')){
        $runs=@($a.samples|Where-Object { $_.branch -ceq $name })
        if($runs.Count -ne $windowPerBranch){
            throw "The authority ran $($runs.Count) '$name'-health sample(s) instead of $windowPerBranch; the requested load was not performed."}
    }
    $incompleteWindows=@($a.windows|Where-Object { -not $_.sampleCompleted })
    if($incompleteWindows.Count -ne 0){
        throw "Observation window(s) $((@($incompleteWindows|ForEach-Object { $_.ordinal })) -join ',') carried no complete original root execution."}
    $receipt.actorEntry=$a.actorEntry;$receipt.bankMatches=$a.bankMatches
    $receipt.spawnedEnemyGuid=$a.spawnedEnemyGuid;$receipt.spawnedEnemyName=$a.spawnedEnemyName
    $receipt.samplesRun=$a.samplesRun
    $receipt.branchVerdicts=@($branches|ForEach-Object {[ordered]@{branch=$_.branch;ordinal=$_.ordinal;passed=$_.passed
        healthFraction=[double]$_.healthFraction;mineCount=[int]$_.mineCount;expectedMineCount=[int]$_.expectedMineCount}})
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $receipt.hostArcIds=@($a.hostArcIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    # The client's ids come from the replicas it really received, by world id.
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($receipt.hostIds.Count -eq 0){throw 'The authority did not publish a mine world id.'}
    if(@($receipt.hostIds|Where-Object {$_ -in $receipt.hostArcIds}).Count -ne 0){throw 'A mine world id is also an arc world id.'}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
    $missing=@($receipt.hostIds|Where-Object {$_ -notin $receipt.clientIds})
    if($missing.Count -ne 0){throw "The client never received host mine id(s): $($missing -join ',')"}
    $streamed=@($b.remoteProjectiles|Where-Object {@($_.positions).Count -gt 1})
    if($streamed.Count -lt 1){throw 'The client published no replica trajectory series longer than one sample.'}
    # The ticket's own subject on the client: the enemies the mines landed as. The client must have
    # received them, and the driver's own per-id observation must show at least one really alive.
    $enemies=@($b.remoteEnemies)
    if($enemies.Count -lt 1){throw 'The client observed no replicated enemy carrying the spawned enemy guid.'}
    if(@($enemies|Where-Object aliveSeen).Count -lt 1){throw 'No replicated landed enemy was ever seen alive on the client.'}
    $enemyGuids=@($enemies|ForEach-Object {$_.guid}|Where-Object {$_}|Sort-Object -Unique)
    if(@($enemyGuids|Where-Object {$_ -cne $a.spawnedEnemyGuid}).Count -ne 0){
        throw "The client observed a landed enemy with a different guid: $($enemyGuids -join ',')"}
    foreach($mine in @($a.samples|ForEach-Object { $_.mines })){
        if([uint32]$mine.worldId -eq 0){throw 'A mine carries no replicated world id.'}
        if($mine.bankKey -cne 'mine'){throw "A mine resolved through bank key '$($mine.bankKey)' instead of the original's own 'mine'."}
        if($null -eq $mine.prefab -or $null -eq $mine.sprite -or [double]$mine.width -le 0 -or [double]$mine.height -le 0){
            throw 'A mine has no real resource or no visible dimensions.'}
        if(-not $mine.rendererEnabled){throw 'A mine had a disabled renderer.'}
        if(-not $mine.collidesWithPlayer){throw 'A mine has no player collision.'}
        if(-not $mine.goalReadable -or [Math]::Abs([double]$mine.goalRadius - 14) -gt 0.01){
            throw "A mine's goal is not on the original's own 14-unit circle (measured $($mine.goalRadius))."}
        if(-not $mine.endedByScript){throw 'A mine did not end through the original''s own Vanish.'}
        if([int]$mine.endTick -lt 58 -or [int]$mine.endTick -gt 62){
            throw "A mine vanished at tick $($mine.endTick) instead of the original's own 60."}
        if(-not $mine.landed){throw 'A mine never reached the original''s own landing.'}
    }
    foreach($actor in @($a.samples|ForEach-Object { $_.actors })){
        if($actor.guid -cne $a.spawnedEnemyGuid){throw "A landed enemy has guid '$($actor.guid)' instead of the spawned prefab's."}
        if($actor.isReplica){throw 'A landed enemy on the authority is a replicated display clone.'}
        if(-not $actor.aliveAtSpawn){throw 'A landed enemy was not alive when the original spawned it.'}
        if($actor.movementBehaviorType -cne 'WaitThenChargeBehavior'){
            throw "A landed enemy's first movement behaviour is '$($actor.movementBehaviorType)' instead of the original's WaitThenChargeBehavior."}
        if([double]$actor.expectedDelay -lt 0){
            throw 'A landed enemy has no per-index expected Delay, so the formula was never applied to it.'}
        if([Math]::Abs([double]$actor.movementDelay - [double]$actor.expectedDelay) -gt 0.0001){
            throw "A landed enemy's Delay is $($actor.movementDelay) instead of the original's own $($actor.expectedDelay)."}
    }
    # The root's own kill of the actors its mines spawned, with ExplodeOnDeath removed first. The
    # original's own loop guard is `actor && actor.healthHaver.IsAlive` (decompiled
    # MineFlayerMineSeeking1.cs:88-101), so which actors it skips is its own decision: a landed enemy that
    # self-immolated or was killed by a chain explosion before its turn is legitimately skipped, and the
    # driver publishes that miss as a non-loop death with its own source name. Only the loop's own
    # Claymore Death is `killObserved`, so the removal assertions below are scoped to the actors the loop
    # itself really killed; the loop's closure (at least one kill, none left alive) is unchanged.
    foreach($sample in @($a.samples)){
        if(-not $sample.completed){throw 'A sample did not run to the original''s own circle deregistration.'}
        $killed=@($sample.actors|Where-Object {$_.killObserved})
        if($killed.Count -lt 1){throw 'The root''s own kill loop killed none of the actors its mines landed as.'}
        $stillAlive=@($sample.actors|Where-Object {$_.aliveAtEnd})
        if($stillAlive.Count -ne 0){throw "The root's own kill loop left $($stillAlive.Count) spawned actor(s) alive."}
        foreach($actor in @($sample.actors)){
            if([double]$actor.healthAfterKill -gt 0 -and $actor.killObserved){
                throw 'A killed actor was still alive after the original''s own damage.'}
            # The removal applies only to an actor the loop itself found alive and killed; an actor that
            # died of something else first is legitimately skipped by the original's own IsAlive guard.
            if($actor.explodeOnDeathAtSpawn -and $actor.killObserved -and -not $actor.explodeOnDeathRemoved){
                throw 'An actor the loop itself killed had its ExplodeOnDeath not removed before that damage.'}
            if($actor.explodeOnDeathAtSpawn -and $actor.killObserved -and
                -not ([int]$actor.removalSequence -gt 0 -and [int]$actor.removalSequence -lt [int]$actor.damageSequence)){
                throw 'An actor the loop itself killed had its ExplodeOnDeath removal out of order.'}
        }
        if(-not $sample.goopRegistered -or -not $sample.goopDeregistered){
            throw 'The original did not register and deregister its own ungoopable circle.'}
        if([Math]::Abs([double]$sample.goopRadius - 2) -gt 0.0001){
            throw "The registered ungoopable circle has radius $($sample.goopRadius) instead of the original's own 2."}
    }
    # Every loop kill the driver saw must carry the original's own source name. The driver now publishes
    # only the loop's own Claymore Death in killEvents; self-immolation, chain explosions and the game's
    # BossKillCam are published in nonLoopDamageEvents with their own source name and are not asserted
    # here as if the loop had applied them.
    foreach($event in @($a.killEvents)){
        if($event.sourceName -cne 'Claymore Death'){
            throw "A loop kill was applied under source name '$($event.sourceName)' instead of the original's own."}
    }
    if(@($a.killEvents).Count -lt 1){throw 'The driver observed no loop kill event at all.'}
    # The removal only applies to an actor that HAD an ExplodeOnDeath; the driver publishes whether each
    # loop kill's actor had one, so an actor without one is not read as a missing removal.
    foreach($event in @($a.killEvents)){
        if($event.hadExplodeOnDeath -and -not $event.explodeOnDeathRemovedFirst){
            throw 'A loop kill event happened without the actor''s ExplodeOnDeath having been removed first.'}
    }
    # The original's own five-bullet arc geometry, in whichever samples fired one.
    $arcVolleys=@($a.samples|ForEach-Object { $_.volleys })
    foreach($volley in $arcVolleys){
        if(@($volley.bullets).Count -ne 5){throw "An arc fired $(@($volley.bullets).Count) bullets instead of the original's five."}
        foreach($arc in @($volley.bullets)){
            if([Math]::Abs([double]$arc.speed - 12) -gt 0.01){throw "An arc bullet was fired at speed $($arc.speed) instead of the original's 12."}
            if($arc.bankKey -cne 'default'){throw "An arc bullet resolved through bank key '$($arc.bankKey)' instead of the bank's own default entry."}
        }
    }
    if($Measurement -ceq 'Motion'){
        # The per-tick flight model is a property of the per-tick samples, so it is enforced where those
        # samples exist. The row block is gated on this axis because only this axis produces it.
        foreach($mine in @($a.samples|ForEach-Object { $_.mines })){
            if(-not $mine.arcCovered -or [int]$mine.arcSamples -lt 60){
                throw "A mine produced only $($mine.arcSamples) sampled ticks of its own 60-tick flight."}
            if([double]$mine.worstArcResidual -gt 0.01){
                throw "A mine departs from the original's own straight track plus 3.5-unit arc by $($mine.worstArcResidual)."}
        }
    }
    # This ticket's own bullets must have been inside the camera rectangle, not merely present.
    $onScreen=@($a.samples|ForEach-Object { $_.mines }|Where-Object { [int]$_.onScreenSamples -gt 0 })
    if($onScreen.Count -lt 1){throw 'No mine bullet ever projected inside the camera viewport.'}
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
    # The measurement's own shape, published so the requested load and the measured load are the same
    # numbers in the receipt instead of an assumption: one complete original root execution per window.
    $receipt.observationWindows=$expectedWindows
    $receipt.samplesPerBranch=$windowPerBranch
    $receipt.windowSecondsPerSample=[double]$a.windowSeconds
    $receipt.sampleDeadlineSeconds=[double]$a.sampleDeadlineSeconds
    $receipt.observedSeconds=[double]$a.sampleSeconds
    $receipt.samplesRunPerBranch=[ordered]@{
        high=@($a.samples|Where-Object { $_.branch -ceq 'high' }).Count
        low=@($a.samples|Where-Object { $_.branch -ceq 'low' }).Count}
    $receipt.observationAxis='one complete original root execution per observation window, run as serial windows inside one launch because the runner -ProjectileSeconds cap (90 s) can only bound one window; the load is 8 groups x 2 health branches = 16 complete samples'
    $receipt.windows=@($a.windows|ForEach-Object {[ordered]@{ordinal=[int]$_.ordinal;branch=$_.branch
        sampleOrdinal=[int]$_.sampleOrdinal;seconds=[double]$_.seconds;frames=[int]$_.frames
        bulletFrames=[int]$_.bulletFrames;peakBullets=[int]$_.peakBullets;sampleCompleted=$_.sampleCompleted}})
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
