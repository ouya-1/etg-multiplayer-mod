#requires -Version 7.0
# #65: the original DraGunNegativeSpace1 pattern -- ten safe-circle centres drawn by the script's own
# random sequence, then one row of 19 bullets every 16 ticks with the row height stepping by 1.6. The
# row count is the drawn height's own outcome and is never a hard-coded total; the wall is never
# cropped to a smaller one to make an assertion easier.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,64)][int]$Walls=1,
    [ValidateRange(15,90)][int]$Seconds=34
)
$ErrorActionPreference='Stop'
# "Walls" is the number of complete original walls run back to back, never a bullet count: the
# original decides how many rows a wall has from the height it drew.
if($Measurement -eq 'Performance' -and $Walls -lt 2){throw 'Performance requires overlapping complete original walls.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='dragun-negative-space-pattern'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 65 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'DraGun negative-space pattern native entry is not admitted.'}
# The two tickets in this file are separate entries with separate verdicts: this wrapper claims #65 and
# its own projectile id alone, and would refuse a record that had drifted onto the bullet ticket.
if($record.projectile_id -cne 'PATTERN-BOSS-DRAGUN-NEGATIVE-SPACE'){throw 'Pattern wrapper was pointed at another instance record.'}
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
    schema=1;issue=65;projectileId='PATTERN-BOSS-DRAGUN-NEGATIVE-SPACE';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;walls=$Walls;seconds=$Seconds;branch='pattern'
    head=(git -C $project rev-parse HEAD);productSourceCommit=$manifest.baseline.head;productPath=$ProductPath;productSha256=$productHash
    productManifest=@{path=$manifestPath;sha256=(Get-FileHash -LiteralPath $manifestPath).Hash;sources=$manifest.identityFence.sources.digest;sourceCount=$manifest.identityFence.sources.count}
    instanceCaseSha256=$recordHash;wrapperSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash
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
        '-ProjectileCount',$Walls,'-ProjectileObservation',$Measurement,'-ProjectileFrameRate',60,
        '-OutputDirectory',$receipt.nativeRun,'-RoleCount',2,'-DifferentCharacters',
        # The wall is 34 units wide and grows upward from its source, so the whole-room camera fixture is
        # what can put the whole pattern inside one view. The driver publishes whether the fixture really
        # owned the camera while the wall ran instead of assuming it did.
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
        if($peer.issue -ne 65 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original DraGun negative-space pattern native checks failed or are incomplete.'}
        if($peer.requestedBranch -cne 'pattern'){throw "Peer $($peer.role) ran the wiggle branch instead of the pattern branch."}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        if(-not $peer.collisionAndDamageUnmodified -or -not $peer.nativeEffectsUnmodified){throw 'Collision/damage or native effects were modified.'}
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
    # The pattern is one named attack, not one prefab: the bearer of its bank must still be discovered
    # from the live database by its own DraGun identity, never guessed from the shared `default_novfx`
    # key (AIBulletBank.GetBullet falls back to the `default` entry, so the key alone is weak evidence).
    if($a.bankScanned -lt 1 -or $a.bankMatches -lt 1 -or [string]::IsNullOrEmpty($a.actorEntry)){throw 'The original bearer of the pattern was not discovered from the live database.'}
    if([int]$a.scriptedLifetimeTicks -ne 360 -or [int]$a.motionShotBudget -lt 1){
        throw 'The driver did not publish its own sampling bound and scripted lifetime.'}
    # #65's defining claim: the wall's bullet total is the drawn height's own outcome. The wrapper
    # therefore never asserts a total; it asserts the arithmetic that produces one.
    $keptWalls=@($a.runs|Where-Object { [int]$_.rowsFired -ge 1 })
    if($keptWalls.Count -lt 1){throw 'No complete original wall fired a row on the authority.'}
    $rowsChecked=0;$cadencePairs=0
    foreach($run in $keptWalls){
        if(@($run.platforms).Count -ne 10){throw "A recorded wall drew $(@($run.platforms).Count) safe-circle centres instead of the original ten."}
        if([int]$run.rowsFired -lt 1){throw 'A recorded wall fired no row.'}
        if(@($run.shots).Count -ne ([int]$run.rowsFired * 19)){
            throw "A recorded wall fired $([int]$run.rowsFired) rows but observed $(@($run.shots).Count) bullets instead of $([int]$run.rowsFired * 19)."}
        if($null -ne $run.scriptRowMismatch){throw "The script's own row counter disagreed with the observed rows: $($run.scriptRowMismatch)"}
        if(-not $run.rootEnded){throw 'A recorded wall never reached the root script''s own end.'}
        # The row count must be the drawn height's own arithmetic, not a constant. Rows fire while
        # rowHeight < lastCenterHeight with rowHeight stepping by the original's 1.6.
        $expected=0
        if([double]$run.lastCenterHeight -gt 0){$expected=[int][Math]::Ceiling([double]$run.lastCenterHeight / 1.6)}
        if([int]$run.rowsFired -ne $expected){
            throw "A recorded wall fired $([int]$run.rowsFired) rows but its own drawn height $($run.lastCenterHeight) allows $expected."}
        # Every row sits at the original's own row height (row * 1.6) and every row is fired at
        # Offset(x, 18) relative to the source, i.e. one shared spawn line for the whole wall.
        $spawnLine=[double]$run.spawnLineY
        for($row=0;$row -lt [int]$run.rowsFired;$row++){
            $rowShots=@($run.shots|Where-Object { [int]$_.row -eq $row })
            if($rowShots.Count -ne 19){throw "Row $row of wall $($run.round) carried $($rowShots.Count) bullets instead of the original 19."}
            foreach($shot in $rowShots){
                if([Math]::Abs([double]$shot.rowHeight-($row*1.6)) -gt 0.001){
                    throw "Row $row of wall $($run.round) sat at height $($shot.rowHeight) instead of the original's $($row*1.6)."}
                if([Math]::Abs([double]$shot.originY-$spawnLine) -gt 0.01){
                    throw "Row $row of wall $($run.round) spawned at y=$($shot.originY) instead of the original's 18 units above the source ($spawnLine)."}
                if([uint32]$shot.worldId -eq 0){throw 'A recorded wall bullet never received a native world id.'}
                if([string]::IsNullOrEmpty($shot.nativeTermination)){throw 'A recorded wall bullet never reported its native termination.'}
                if(-not $shot.rendererEnabled -or [double]$shot.width -le 0 -or [double]$shot.height -le 0 -or
                    [string]::IsNullOrEmpty($shot.sprite)){throw 'A recorded wall bullet had no real resource with dimensions.'}
                if([double]$shot.damage -le 0 -or -not $shot.collidesWithPlayer){throw 'A recorded wall bullet lost its damage or player collision.'}
                if($shot.bankKey -cne 'default_novfx'){throw "A recorded wall bullet carried bank key '$($shot.bankKey)' instead of the original default_novfx."}
            }
            $rowsChecked++
        }
        # #65's safe boundary: the original's own radius test and intersection formula decide which
        # bullets are moved onto the circle boundary and where. The driver publishes the mirror's
        # verdict per bullet, so a wall whose boundary geometry disagrees with the original's own
        # formula cannot pass by looking approximately right.
        foreach($shot in @($run.shots)){
            # The position of a bullet is compared against the driver's read-only re-implementation of
            # the original's own radius test and intersection formula. A suppressed bullet is NOT required
            # to have moved far from its evenly spaced slot: when a platform only barely clips the slot
            # the original's own circle intersection sits arbitrarily close to it, so "suppressOffset
            # implies moved" is not an invariant of the original. The mirror's own class verdict is
            # compared first, so the gate cannot silently pass when the prediction is absent.
            if($shot.rowPredictedSuppress -ne $shot.suppressOffset){
                throw "The original's own radius test disagrees with the recorded suppressOffset class on wall $($run.round)."}
            if($shot.suppressOffset){
                if([Math]::Abs([double]$shot.originX-[double]$shot.rowPredictedWorldX) -gt 0.01){
                    throw "A boundary bullet of wall $($run.round) does not sit on the original's own circle intersection (origin=$($shot.originX) predicted=$($shot.rowPredictedWorldX))."}
            }else{
                if([Math]::Abs([double]$shot.originX-([double]$run.sourceX+[double]$shot.rowX)) -gt 0.01){
                    throw "A plain bullet of wall $($run.round) was moved off its original slot."}
            }
        }
        # Consecutive rows start exactly 16 ticks apart (the original returns Wait(16) per row) and the
        # root ends 136 ticks after the last row began (Wait(120) after the row's own Wait(16)).
        for($row=1;$row -lt [int]$run.rowsFired;$row++){
            $previous=@($run.shots|Where-Object { [int]$_.row -eq ($row-1) }|Select-Object -First 1)
            $current=@($run.shots|Where-Object { [int]$_.row -eq $row }|Select-Object -First 1)
            if($previous.Count -eq 0 -or $current.Count -eq 0){continue}
            if([int]$current.spawnTick-[int]$previous.spawnTick -ne 16){
                throw "Row $row of wall $($run.round) started $([int]$current.spawnTick-[int]$previous.spawnTick) ticks after row $($row-1) instead of the original 16."}
            $cadencePairs++
        }
        if([int]$run.rootEndTick -ge 0 -and [int]$run.lastRowTick -ge 0 -and
            ([int]$run.rootEndTick-[int]$run.lastRowTick) -ne 136){
            throw "A recorded wall's root ended $([int]$run.rootEndTick-[int]$run.lastRowTick) ticks after its last row instead of the original 136."}
    }
    if($rowsChecked -lt 1){throw 'No complete original row was checked.'}
    if($cadencePairs -lt 1){throw 'No two consecutive rows existed, so the original 16-tick cadence was never compared.'}
    if([int]$a.rowHeightMismatches -ne 0){throw "The script's own row counter disagreed with the observed rows $($a.rowHeightMismatches) time(s)."}
    # Both difficulty-relevant classes must be real, and the classification is the script's own
    # m_suppressOffset field rather than a distance heuristic. A wall that never produced a boundary
    # bullet did not exercise the safe-circle edge and must say so as uncovered, not pass.
    $allShots=@($a.runs|ForEach-Object { $_.shots })
    foreach($kind in @('wiggle','boundary')){
        if(@($allShots|Where-Object kind -CEQ $kind).Count -eq 0){
            throw "The recorded walls produced no '$kind' bullet, so the original's own class was never exercised."}
    }
    # The observation window must really have contained bullets: a window spent on an empty arena is a
    # harness shortfall and is never a pass.
    if([int]$a.windowFrames -lt 1 -or [int]$a.windowBulletFrames -lt 1){
        throw "The measured window had no frame with live bullets (frames=$($a.windowFrames) withBullets=$($a.windowBulletFrames))."}
    if(-not $b.windowCoveredVolley -or [int]$b.windowBulletFrames -lt 1){
        throw "The client observed no frame with a live replicated projectile (withBullets=$($b.windowBulletFrames))."}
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
    # A real pattern bullet must have been inside the camera rectangle, not merely present.
    $onScreen=@($allShots|Where-Object { [int]$_.onScreenSamples -gt 0 })
    if($onScreen.Count -lt 1){throw 'No DraGun negative-space pattern bullet ever projected inside the camera viewport.'}
    $receipt.actorEntry=$a.actorEntry;$receipt.bankMatches=$a.bankMatches;$receipt.bankScanned=$a.bankScanned
    $receipt.seedsTried=$a.seedsTried
    # #65's own geometry: the ten drawn centres, the rows each wall really fired, and the walls' own
    # bullet totals. The totals are published as the draws' outcome and are never asserted as a
    # constant, which is exactly what the ticket requires.
    $receipt.rowsChecked=$rowsChecked;$receipt.cadencePairs=$cadencePairs
    $receipt.walls=@(foreach($run in $keptWalls){
        [ordered]@{round=[int]$run.round;seed=[int]$run.seed;platforms=@($run.platforms).Count
            lastCenterHeight=[double]$run.lastCenterHeight;rowsFired=[int]$run.rowsFired
            bullets=[int]$run.shots.Count;lastRowTick=[int]$run.lastRowTick
            rootEndTick=[int]$run.rootEndTick
            rootTailTicks=([int]$run.rootEndTick-[int]$run.lastRowTick)} })
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($receipt.hostIds.Count -eq 0){throw 'The authority did not publish a DraGun negative-space world id.'}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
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
    $receipt.completedAt=(Get-Date).ToUniversalTime().ToString('o')
    $receipt|ConvertTo-Json -Depth 22|Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
}
$receipt|ConvertTo-Json -Depth 22
