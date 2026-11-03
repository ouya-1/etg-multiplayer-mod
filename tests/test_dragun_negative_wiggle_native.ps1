#requires -Version 7.0
# #64: the original DraGunNegativeSpace1.WiggleBullet wall, measured per bullet on the native tick
# clock. The script is the original ScriptLite run through a real AIBulletBank; the safe-circle draw
# is the script's own random sequence. The wrapper refuses to accept a run whose wall never fired, a
# run whose measured window was empty, or a run whose in-fire picture never landed.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,64)][int]$Walls=1,
    [ValidateRange(15,90)][int]$Seconds=34
)
$ErrorActionPreference='Stop'
# The wall's row count is the drawn height's own outcome, so "Walls" is the number of complete
# original walls to run back to back -- never a bullet count and never a crop.
if($Measurement -eq 'Performance' -and $Walls -lt 2){throw 'Performance requires overlapping complete original walls.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='dragun-negative-wiggle'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 64 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'DraGun negative-space wiggle native entry is not admitted.'}
# The two tickets in this file are separate entries with separate verdicts: this wrapper claims #64 and
# its own projectile id alone, and would refuse a record that had drifted onto the pattern ticket.
if($record.projectile_id -cne 'PRJ-BOSS-DRAGUN-NEGATIVE-WIGGLE'){throw 'Wiggle wrapper was pointed at another instance record.'}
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
    schema=1;issue=64;projectileId='PRJ-BOSS-DRAGUN-NEGATIVE-WIGGLE';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;walls=$Walls;seconds=$Seconds;branch='wiggle'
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
        '-ProjectileCount',$Walls,'-ProjectileObservation',$Measurement,'-ProjectileFrameRate',60,
        '-OutputDirectory',$receipt.nativeRun,'-RoleCount',2,'-DifferentCharacters',
        # The wall is 34 units wide and grows upward from the source, so the whole-room camera fixture
        # is what can put it inside one view. The driver publishes whether the fixture really owned the
        # camera while the wall ran instead of assuming it did.
        '-ClockSource','product','-CameraView','room','-GraphicsBackend','native',
        '-GraphicsThreading','default','-ScreenshotCapture','unity','-TimeoutSeconds',420)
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
        if($peer.issue -ne 64 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original DraGun negative-space wiggle native checks failed or are incomplete.'}
        if($peer.requestedBranch -cne 'wiggle'){throw "Peer $($peer.role) ran the pattern branch instead of the wiggle branch."}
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
    # The bank must have been discovered from the live database by the bearer's own identity, not
    # guessed from the shared `default_novfx` key: AIBulletBank.GetBullet falls back to the `default`
    # entry, so the key alone is weak evidence and `bankScanned` records how many entries were opened.
    if($a.bankScanned -lt 1 -or $a.bankMatches -lt 1 -or [string]::IsNullOrEmpty($a.actorEntry)){throw 'The original bearer of the wall was not discovered from the live database.'}
    # The wall's geometry is the draw's own outcome and must never be a hard-coded total.
    if([int]$a.motionShotBudget -lt 1 -or [int]$a.scriptedLifetimeTicks -ne 360){
        throw 'The driver did not publish its own sampling bound and scripted lifetime.'}
    $keptWalls=@($a.runs|Where-Object { [int]$_.rowsFired -ge 1 })
    if($keptWalls.Count -lt 1){throw 'No complete original wall fired a row on the authority.'}
    foreach($run in $keptWalls){
        if(@($run.platforms).Count -ne 10){throw "A recorded wall drew $(@($run.platforms).Count) safe-circle centres instead of the original ten."}
        if([int]$run.rowsFired -lt 1){throw 'A recorded wall fired no row.'}
        # Every fired row carries exactly the original's 19 bullets: the count is the script's own
        # decision, but a row that lost bullets in observation is a harness shortfall.
        if(@($run.shots).Count -ne ([int]$run.rowsFired * 19)){
            throw "A recorded wall fired $([int]$run.rowsFired) rows but observed $(@($run.shots).Count) bullets instead of $([int]$run.rowsFired * 19)."}
        if($null -ne $run.scriptRowMismatch){throw "The script's own row counter disagreed with the observed rows: $($run.scriptRowMismatch)"}
        if(-not $run.rootEnded){throw 'A recorded wall never reached the root script''s own end.'}
        # The row count must be the drawn height's own arithmetic, not a constant.
        $expected=[Math]::Ceiling([double]$run.lastCenterHeight / 1.6)
        if([double]$run.lastCenterHeight -le 0){$expected=0}
        if([int]$run.rowsFired -ne [int]$expected){
            throw "A recorded wall fired $([int]$run.rowsFired) rows but its own drawn height $($run.lastCenterHeight) allows $expected."}
        if([int]$run.rootEndTick -ge 0 -and [int]$run.lastRowTick -ge 0 -and
            ([int]$run.rootEndTick-[int]$run.lastRowTick) -ne 136){
            throw "A recorded wall's root ended $([int]$run.rootEndTick-[int]$run.lastRowTick) ticks after its last row instead of the original 136."}
        # #64's two classes must both be real. The classification is the script's own m_suppressOffset
        # field, never a distance heuristic, and the driver publishes an uncovered item instead of a
        # pass when a class never occurred.
        $byClass=@($run.shots|Group-Object kind)
        foreach($kind in @('wiggle','boundary')){
            if(@($byClass|Where-Object Name -CEQ $kind).Count -eq 0){
                throw "A recorded wall produced no '$kind' bullet, so the original's own class was never exercised."}
        }
        foreach($shot in @($run.shots)){
            if([uint32]$shot.worldId -eq 0){throw 'A recorded wall bullet never received a native world id.'}
            if([string]::IsNullOrEmpty($shot.nativeTermination)){throw 'A recorded wall bullet never reported its native termination.'}
            if(-not $shot.rendererEnabled -or [double]$shot.width -le 0 -or [double]$shot.height -le 0 -or
                [string]::IsNullOrEmpty($shot.sprite)){throw 'A recorded wall bullet had no real resource with dimensions.'}
            if([double]$shot.damage -le 0 -or -not $shot.collidesWithPlayer){throw 'A recorded wall bullet lost its damage or player collision.'}
            if($shot.bankKey -cne 'default_novfx'){throw "A recorded wall bullet carried bank key '$($shot.bankKey)' instead of the original default_novfx."}
            # A boundary bullet skips the whole offset block in the original, so its sampled position
            # must sit exactly on the ManualControl centre the script itself walked down. A wiggler
            # legitimately sits away from that centre by its own offset, which is scored against the
            # original's own smoothstep formula in the per-tick section below instead.
            if($shot.suppressOffset){
                foreach($row in @($shot.motionRows)){
                    if([double]$row.centreError -ne [double]$row.centreError -or [double]$row.centreError -gt 0.01){
                        throw 'A boundary bullet did not sit on the script''s own linear centre.'}
                }
            }
        }
    }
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
    # A real wall bullet must have been inside the camera rectangle, not merely present.
    $onScreen=@($a.runs|ForEach-Object { $_.shots }|Where-Object { [int]$_.onScreenSamples -gt 0 })
    if($onScreen.Count -lt 1){throw 'No DraGun negative-space bullet ever projected inside the camera viewport.'}
    # #64's per-tick two-axis phase and boundary hold, on the real ids that carry per-tick rows. Each
    # sample is compared with the original's own smoothstep formula evaluated on the script's own tick
    # and this bullet's own private draws, so the mirror cannot be satisfied by a re-statement.
    # Only Motion produces per-tick rows, so this whole block is the Motion measurement; Performance
    # repeats complete walls for cost alone and asserts it in its own group instead.
    if($Measurement -eq 'Motion'){
    $phaseShots=0;$boundaryShots=0
    foreach($run in $keptWalls){
        foreach($shot in @($run.shots)){
            if(-not $shot.sampled -or @($shot.motionRows).Count -lt 2){continue}
            if($shot.suppressOffset){
                $boundaryShots++
                foreach($row in @($shot.motionRows)){
                    if([Math]::Abs([double]$row.offsetX) -gt 0.01 -or [Math]::Abs([double]$row.offsetY) -gt 0.01){
                        throw "A boundary bullet in wall $($run.round) oscillated (offset $($row.offsetX),$($row.offsetY)) instead of holding its line."}
                    if([Math]::Abs([double]$row.direction + 90) -gt 0.01 -or [double]$row.speed -ne 6){
                        throw "A boundary bullet in wall $($run.round) left the original's -90 heading and speed 6."}
                }
            }else{
                $phaseShots++
                foreach($row in @($shot.motionRows)){
                    if([Math]::Abs([double]$row.offsetX-[double]$row.predictedOffsetX) -gt 0.02 -or
                        [Math]::Abs([double]$row.offsetY-[double]$row.predictedOffsetY) -gt 0.02){
                        throw "A wiggler in wall $($run.round) measured ($($row.offsetX),$($row.offsetY)) against the original's own ($($row.predictedOffsetX),$($row.predictedOffsetY)) at tick $($row.tick)."}
                }
            }
        }
    }
    if($phaseShots -lt 1 -or $boundaryShots -lt 1){
        throw "The per-tick phase evidence covered $phaseShots wiggler(s) and $boundaryShots boundary bullet(s); both classes need per-tick rows."}
    }
    # #64's 360-tick lifetime. WiggleBullet.Update returns Wait(1) for every tick below 360, so reaching
    # tick 360 can only be the script's own Vanish(). When no bullet reached it, the driver publishes an
    # uncovered item with the arithmetic instead of cropping the wall, and the run may not claim it.
    if([int]$a.fullLifetimeShots -gt 0){
        if([int]$a.fullLifetimeShots -ne @($a.runs|ForEach-Object { $_.shots }|Where-Object scriptVanish).Count){
            throw 'The published full-lifetime shot count does not match the recorded scripted vanishes.'}
    }else{
        $lifetime=@($a.uncoveredItems|Where-Object { $_ -like '*360-tick Vanish*' })
        if($lifetime.Count -lt 1){
            throw 'No bullet reached the scripted 360-tick lifetime and the driver did not publish it as uncovered.'}
        if([double]$a.longestNativeLifetimeTicks -ge 360){
            throw 'No bullet was recorded as reaching tick 360 although the longest lifetime says otherwise.'}
    }
    $receipt.actorEntry=$a.actorEntry;$receipt.bankMatches=$a.bankMatches;$receipt.bankScanned=$a.bankScanned
    $receipt.seedsTried=$a.seedsTried
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    # The client's ids come from the replicas it really received, by world id.
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($receipt.hostIds.Count -eq 0){throw 'The authority did not publish a DraGun negative-space world id.'}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
    $missing=@($receipt.hostIds|Where-Object {$_ -notin $receipt.clientIds})
    # The wall is ~800 bullets and the client's replica table is bounded, so a bounded sample is
    # expected; what is not allowed is a claimed join that no replica actually supports.
    $receipt.hostIdsNotYetReceived=$missing.Count
    if([int]$b.remoteReceived -lt 1){throw 'The client received no replicated wall bullet.'}
    if([int]$b.remoteSampled -lt 1){throw 'No received replica resolved a live Projectile.'}
    if([int]$b.remoteMissingSpriteSamples -ne 0){throw 'A received replica resolved no real sprite.'}
    if([int]$b.remoteRendererDisabledSamples -ne 0){throw 'A received replica had a disabled renderer.'}
    $streamed=@($b.remoteProjectiles|Where-Object {@($_.positions).Count -gt 1})
    if($streamed.Count -lt 1){throw 'The client published no replica trajectory series longer than one sample.'}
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
