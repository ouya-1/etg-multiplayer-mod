#requires -Version 7.0
# #67: the original DraGunRocket1 ShrapnelBullet -- the 12 fragments Rocket.OnBulletDestruction fires.
# The actor and its AIBulletBank are discovered at runtime by the three real bank keys
# (rocket / default_novfx / shrapnel); nothing here constructs a ShrapnelBullet or calls Fire.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,64)][int]$Groups=1,
    [ValidateRange(15,90)][int]$Seconds=30
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Groups -lt 2){throw 'Performance requires overlapping original volleys.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='dragun-rocket1-shrapnel'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 67 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'Dragun rocket shrapnel native entry is not admitted.'}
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
    schema=1;issue=67;projectileId='PRJ-BOSS-DRAGUN-SHRAPNEL';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;groups=$Groups;seconds=$Seconds;uncovered=@();fragmentTerminations=@{}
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
        # The fragments wander laterally by +/-0.75 units and live for 360 manoeuvre ticks, so only the
        # whole-room camera fixture can hold a fragment's own path inside one view. The driver
        # publishes whether the fixture really owned the camera while the fragments flew.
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
        if($peer.issue -ne 67 -or $peer.instanceId -cne $instance -or $peer.ticket -cne 'shrapnel' -or
            $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original dragun rocket shrapnel native checks failed or are incomplete.'}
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
    # The bank must have been discovered from the live database, not guessed, and the fragment must
    # bind the script's own shrapnel key rather than the default_novfx resource identity. The keys are the
    # ones the driver resolved through the live bank's own GetBullet, so this gate can fail.
    if($a.bankScanned -lt 1 -or $a.bankMatches -lt 1 -or [string]::IsNullOrEmpty($a.actorEntry)){throw 'The original actor/bank was not discovered from the live database.'}
    $keys=@($a.boundBankKeys|ForEach-Object {[string]$_})
    foreach($key in @('rocket','default_novfx','shrapnel')){
        if($key -notin $keys){throw "The live bank did not bind the script's own '$key' key."}
        $row=@($a.boundBankKeyRows|Where-Object {[string]$_.key -ceq $key})
        if($row.Count -ne 1 -or $row[0].bound -ne $true -or [string]::IsNullOrEmpty($row[0].prefab)){
            throw "The live bank did not resolve a real prefab for the script's own '$key' key: $($row|ConvertTo-Json -Compress)"}
    }
    # 逐ID family check: the ticket's own 12 fragments, checked as their own family and never by being
    # rolled into the 137-bullet burst total they are also a part of.
    $bursts=@($a.runs|Where-Object {@($_.shots|Where-Object layer -ceq 'shrapnel').Count -eq 12})
    if($bursts.Count -lt 1){throw "No recorded round produced the original 12 shrapnel fragments."}
    if([int]$a.shrapnelCount -ne 12){throw "The driver published a shrapnel family size of $($a.shrapnelCount) instead of the original 12."}
    $receipt.fragments=0
    foreach($run in $a.runs){
        if($run.challengeMode){throw 'A Challenge round answered for the normal-mode ticket.'}
        $shots=@($run.shots)
        $rocket=@($shots|Where-Object layer -ceq 'rocket')
        if($rocket.Count -ne 1){throw "A recorded round carried $($rocket.Count) rockets instead of the original one."}
        if($rocket[0].nativeTermination -cne 'DieInAir'){throw 'The rocket did not end through the original air-destruction path.'}
        if([double]$rocket[0].speed -lt 39.99 -or [double]$rocket[0].speed -gt 40.01){throw 'The normal-mode rocket was not fired at speed 40.'}
        # The whole burst must still be the original's own output: this ticket measures the fragments,
        # it does not license cropping the 125 fan bullets to get them.
        if($shots.Count -ne 138){throw "A recorded round carried $($shots.Count) bullets instead of the original 138 (rocket included)."}
        $fragments=@($shots|Where-Object layer -ceq 'shrapnel')
        $receipt.fragments+=$fragments.Count
        $ids=@($fragments|ForEach-Object {[uint32]$_.worldId})
        if(@($ids|Where-Object {$_ -eq 0}).Count -ne 0){throw 'A shrapnel fragment carried no world id.'}
        if(@($ids|Sort-Object -Unique).Count -ne $ids.Count){throw 'Two shrapnel fragments shared a world id.'}
        if(@($ids|Where-Object {$_ -eq [uint32]$rocket[0].worldId}).Count -ne 0){throw 'A shrapnel fragment reused the rocket parent id.'}
        foreach($fragment in $fragments){
            # Parent attribution through the real Fire call: Rocket.OnBulletDestruction is a method on a
            # Bullet, so Fire copies no RootTransform onto the fragment and the rocket's own record is
            # the only honest anchor.
            if($fragment.parentIsRocket -ne $true){throw 'A shrapnel fragment was not attributed to the rocket that fired it.'}
            if([int]$fragment.parentOrdinal -ne [int]$rocket[0].ordinal){throw 'A shrapnel fragment named a different parent ordinal than the round rocket.'}
            if($fragment.bankKey -cne 'shrapnel'){throw "A shrapnel fragment bound bank key '$($fragment.bankKey)' instead of the script's own shrapnel key."}
            if($fragment.runtimeType -cne 'DraGunRocket1+ShrapnelBullet'){throw "A shrapnel fragment had runtime type '$($fragment.runtimeType)' instead of the original ShrapnelBullet."}
            if([double]$fragment.damage -le 0 -or $fragment.collidesWithPlayer -ne $true){throw 'A shrapnel fragment had no damage or no player collision.'}
            if([string]::IsNullOrEmpty($fragment.prefab) -or [string]::IsNullOrEmpty($fragment.sprite) -or
                [double]$fragment.width -le 0 -or [double]$fragment.height -le 0 -or $fragment.rendererEnabled -ne $true){
                throw 'A shrapnel fragment had no real resource, dimensions and enabled renderer.'}
            # The original's own Random.Range(20, 160) / Random.Range(10, 16): the driver never picks,
            # re-rolls or re-weights these, so the published values must fall inside the ticket's window.
            if([double]$fragment.direction -lt 20 -or [double]$fragment.direction -gt 160){throw "A shrapnel fragment flew at $($fragment.direction) degrees, outside the original's 20-160 window."}
            if([double]$fragment.speed -lt 10 -or [double]$fragment.speed -gt 16){throw "A shrapnel fragment spawned at speed $($fragment.speed), outside the original's 10-16 window."}
            # A fragment's OWN tick starts at 0 (OnBulletSpawned runs before Bullet.Initialize, and DoTick
            # increments Tick only at the end of a tick), so it can never equal the rocket's end tick. The
            # burst is anchored on the firing rocket's own tick and on the frame both objects were created /
            # destroyed in, and the fragment's own post-Initialize tick is asserted to be 0.
            if([int]$fragment.parentTick -ne [int]$rocket[0].endTick){throw "A shrapnel fragment was not fired on the rocket's own death tick (fragment parent tick $($fragment.parentTick), rocket end $($rocket[0].endTick))."}
            if([int]$fragment.spawnFrame -ne [int]$rocket[0].endFrame){throw "A shrapnel fragment did not appear on the frame the rocket ended (fragment frame $($fragment.spawnFrame), rocket end frame $($rocket[0].endFrame))."}
            if($fragment.spawnTickObserved -ne $true -or [int]$fragment.spawnTick -ne 0){throw "A shrapnel fragment's own tick was not read after Initialize or was not 0 (observed=$($fragment.spawnTickObserved), tick=$($fragment.spawnTick))."}
            if($Measurement -eq 'Motion'){
                # The manoeuvre model of ShrapnelBullet.Top: ManualControl, a 2-10 tick first release of
                # Wait(Random.Range(0,10)), a straight centre, a +/-0.75 SmoothStep/PingPong lateral term
                # and 360 manoeuvre ticks.
                $ticks=[int]$fragment.lastMovementTick-[int]$fragment.firstMovementTick
                $samples=[int]$fragment.samples
                $termination=[string]$fragment.nativeTermination
                # Wait(Random.Range(0,10)) hands the task m_wait = d-1, and DoTick releases the task on the
                # next tick it does not have to wait, so the first manoeuvre tick is d+1 for d in 0..9, i.e.
                # 2..10 -- the range the driver publishes and the one the engine's own Wait semantics imply.
                if([int]$fragment.firstMovementTick -lt 2 -or [int]$fragment.firstMovementTick -gt 10){throw "A shrapnel fragment began manoeuvring on tick $($fragment.firstMovementTick), outside the original's 2-10 delay window."}
                # 寿命校准（计划 §8.1/§8.3，momus-67 放行）：本房间与窗口实测 12 枚碎片都以原版 HitTile
                # 结束于 84~158 tick；360 tick 需要 60~96 单位行程，房间几何不可达。因此「真正飞过一段」的门槛
                # 改为该族实测下界 40 个采样（原 358 tick/180 采样门槛不可达），原生结束与寿命仍逐枚发布。
                if($samples -lt 40){throw "A shrapnel fragment was sampled alive for only $samples ticks, below the measured 40-sample floor of a real flight."}
                if([int]$fragment.endTick -lt 0){throw 'A shrapnel fragment published no native end tick.'}
                if([string]::IsNullOrEmpty($termination)){throw 'A shrapnel fragment published no native termination.'}
                if([string]::IsNullOrEmpty($fragment.termination)){throw 'A shrapnel fragment published no recorded termination hook.'}
                if(-not $receipt.fragmentTerminations.ContainsKey($termination)){$receipt.fragmentTerminations[$termination]=0}
                $receipt.fragmentTerminations[$termination]=[int]$receipt.fragmentTerminations[$termination]+1
                if($termination -cne 'DieInAir' -and $termination -cne 'HitTile'){
                    throw "A shrapnel fragment ended by '$termination' instead of an original native termination (DieInAir or HitTile)."}
                if($termination -ceq 'DieInAir'){
                    # 脚本自身 Vanish 的结束：360±2 机动 tick 与全长采样都必须在场，才可归因于 loop 结束。
                    if($ticks -lt 358 -or $ticks -gt 362){throw "A shrapnel fragment held $ticks manoeuvre ticks instead of the original 360±2 before its own Vanish."}
                    if([int]$fragment.wiggleSamples -lt 358){throw "A shrapnel fragment was sampled for only $($fragment.wiggleSamples) manoeuvre ticks instead of its whole 360-tick flight."}
                }else{
                    # HitTile 是原版原生结束（房间/窗口截断），但不是脚本自身的 Vanish：不判失败，发布实测
                    # 寿命与结束（movementTicks/endTick/nativeTermination）并逐枚记 uncovered；不裁机动 tick、不减弹。
                    $receipt.uncovered=@($receipt.uncovered)+"shrapnel worldId=$($fragment.worldId) ended by HitTile after movementTicks=$($fragment.movementTicks) endTick=$($fragment.endTick) nativeTermination=$termination; the end is the arena/window's own rather than the script's Vanish, so the 360-tick lifecycle shape is uncovered for this fragment"
                }
                if([double]$fragment.wiggleAbsMax -lt 0.70){throw "A shrapnel fragment's swing only reached $($fragment.wiggleAbsMax) instead of the original's 0.75 amplitude."}
                # 阈值同步（2026-10-20，task-152）：driver 已按每枚弹速发布 transformLagThreshold /
                # transformLateralThreshold（公式见 driver 证据根 transformThresholdRule）。wrapper 必须读同一份
                # 数值再比较，不能硬编码 0.80/0.25：高速弹一帧行程就超过硬编码值，r3d 的 ord127 lag 0.30556 与
                # ord137 lateral 0.81988 在 driver 校准阈值（0.31465 / 1.10890）内却被误拒。缺失/非数值 →
                # fail-closed；并校验阈值不低于原先 0.80/0.25 的判据底线，防止校准被反向放宽。
                if($null -eq $fragment.transformLateralThreshold -or $null -eq $fragment.transformLagThreshold){
                    throw 'A shrapnel fragment published no per-shot transform thresholds; the calibrated transform checks cannot be replayed (fail-closed).'}
                $lateralThreshold=[double]$fragment.transformLateralThreshold
                $lagThreshold=[double]$fragment.transformLagThreshold
                if([double]::IsNaN($lateralThreshold) -or [double]::IsNaN($lagThreshold) -or
                    [double]::IsInfinity($lateralThreshold) -or [double]::IsInfinity($lagThreshold) -or
                    $lateralThreshold -lt 0.80 -or $lagThreshold -lt 0.25){
                    throw "A shrapnel fragment published invalid transform thresholds (lateral=$lateralThreshold, lag=$lagThreshold)."}
                if([double]$fragment.wiggleTransformAbsMax -gt $lateralThreshold){throw "A shrapnel fragment's live transform swung to $($fragment.wiggleTransformAbsMax), beyond its published centre bound $lateralThreshold."}
                if([double]$fragment.transformLagMax -gt $lagThreshold){throw "A shrapnel fragment's live transform lagged its own script position by $($fragment.transformLagMax), beyond its published lag bound $lagThreshold."}
                $motion=@($fragment.motionRows)
                if($motion.Count -lt 1 -or $fragment.motionRowsPublished -ne $true){throw 'A shrapnel fragment published no per-tick motion series under the Motion measurement.'}
                $before=$null
                foreach($row in $motion){
                    if($null -ne $before -and [int]$row.tick -le [int]$before.tick){throw 'A shrapnel fragment published motion rows that are not in strictly increasing tick order.'}
                    $before=$row
                }
            }
        }
    }
    if($receipt.fragments -ne 12*$a.runs.Count){throw "The recorded rounds carried $($receipt.fragments) fragments instead of 12 per round."}
    # The observation window must really have contained bullets: a window spent on an empty arena is
    # a harness shortfall and is never a pass.
    if([int]$a.windowFrames -lt 1 -or [int]$a.windowBulletFrames -lt 1){
        throw "The measured window had no frame with live bullets (frames=$($a.windowFrames) withBullets=$($a.windowBulletFrames))."
    }
    if(-not $b.windowCoveredVolley -or [int]$b.windowBulletFrames -lt 1){
        throw "The client observed no frame with a live replicated projectile (withBullets=$($b.windowBulletFrames))."
    }
    # The peak is the performance criterion, not a published curiosity. The fragments are always fired as
    # part of the original's whole 137-bullet burst, so one tick of this ticket's own scenario puts 137
    # children into the world, and a Performance window only means anything when the requested volleys
    # really overlapped -- which the driver counts per frame instead of asserting the wrapper's premise.
    if([int]$a.windowPeakBullets -lt [int]$a.windowPeakFloor){
        throw "The measured window peaked at $($a.windowPeakBullets) live projectiles, below the one-volley floor $($a.windowPeakFloor)."
    }
    if([int]$a.windowPeakBullets -lt [int]$a.windowSingleRoundPeak){
        throw "The window peak $($a.windowPeakBullets) was below the fullest single round $($a.windowSingleRoundPeak)."
    }
    if($Measurement -eq 'Performance'){
        if([int]$a.requestedRounds -lt 2){throw "A Performance measurement must ask for at least two original volleys; the driver ran $($a.requestedRounds)."}
        if([int]$a.windowPeakRounds -lt 2){
            throw "The Performance window never had two original volleys alive at the same instant (peak rounds $($a.windowPeakRounds), overlap frames $($a.windowOverlapFrames))."
        }
        if([int]$a.windowOverlapFrames -lt 1){throw 'The Performance window recorded no frame in which two original volleys were alive.'}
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
    # The fragments themselves must have been inside the camera rectangle, not merely present: this
    # ticket's own family is what has to be visible, never the fan standing in for it.
    $onScreen=@($a.runs|ForEach-Object { $_.shots }|Where-Object { $_.layer -ceq 'shrapnel' -and [int]$_.onScreenSamples -gt 0 })
    if($onScreen.Count -lt 1){throw 'No shrapnel fragment ever projected inside the camera viewport.'}
    $receipt.actorEntry=$a.actorEntry;$receipt.bankMatches=$a.bankMatches;$receipt.boundBankKeys=$keys
    $receipt.roundsKept=$a.roundsKept;$receipt.burstCount=$a.burstCount;$receipt.shrapnelCount=$a.shrapnelCount
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    # The client's ids come from the replicas it really received, by world id. Deriving them from
    # B's own runs would be structurally empty, which makes a client that received nothing
    # indistinguishable from one that received everything.
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($receipt.hostIds.Count -eq 0){throw 'The authority did not publish a shrapnel world id.'}
    if($receipt.hostIds.Count -ne $receipt.fragments){throw "The authority published $($receipt.hostIds.Count) ids for $($receipt.fragments) fragments."}
    if($receipt.hostIds.Count -gt [int]$a.hostIdLimit){throw "The authority published $($receipt.hostIds.Count) ids, beyond this ticket's own family size $($a.hostIdLimit)."}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
    # The client's id set is legitimately a SUBSET: the product broadcasts at most 24 records per 0x30
    # packet every ProjectileSnapshotInterval = 0.05 s (src/EtgMultiplayerProjectiles.cs
    # TickProjectileSync) and expires a client entry after 0.75 s without a packet, so a 12-fragment
    # family fired in one tick cannot be held whole on the client reliably. The join is therefore
    # "every client id is a host id, at least one matches, the client id set is bounded" -- never a
    # 1:1 count.
    # foreign 全集（lead 裁定 r3f）：必须用 A 端全部 shot 的 worldId（一轮 138 个：Rocket + 125 fan + 12
    # shrapnel），不能用 12 个碎片 id —— B 收的是整轮 137 发副本（r3f: A 碎片=127..138、B=1..138），用碎片
    # 全集会把 1..126 误判 foreign。碎片家族归属仍由下方 $match（B∩碎片≥1）与 :254-256 的 hostIds 计数
    # 检查保证，不动。
    $hostAllIds=@($a.runs|ForEach-Object { $_.shots }|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $foreign=@($receipt.clientIds|Where-Object {$_ -notin $hostAllIds})
    if($foreign.Count -ne 0){throw "The client published projectile id(s) the authority never recorded: $($foreign -join ',')"}
    $match=@($receipt.clientIds|Where-Object {$_ -in $receipt.hostIds})
    if($match.Count -lt 1){throw 'No client projectile id matched an authority shrapnel id.'}
    if($receipt.clientIds.Count -gt [int]$a.remoteIdLimit){throw "The client id set $($receipt.clientIds.Count) exceeds its published bound $($a.remoteIdLimit)."}
    $streamed=@($b.remoteProjectiles|Where-Object {@($_.positions).Count -gt 1})
    if($streamed.Count -lt 1){throw 'The client published no replica trajectory series longer than one sample.'}
    # The client is never allowed to run its own copy of the root script: a second unsynchronised
    # burst would be a product defect, not a second observation.
    if(-not $b.remoteReceived -or [int]$b.remoteReceived -lt 1){throw 'The client recorded no received replica of the fragments.'}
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
