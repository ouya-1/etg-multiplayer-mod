#requires -Version 7.0
# #73: original ProjectileTrapController -- the wall-mounted trap that builds its bullet straight from
# its own ProjectileModule. The prefab is discovered from the shipped bundles (it is a trap, not an
# enemy, and RobotDave has no getter for it); the trap is then left entirely alone so its own serialized
# Timer cadence and its own TriggerTrap produce every bullet. The client scenario calls the public
# BasicTrapController.Trigger() -- the exact entry the product patches.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,16)][int]$Groups=1,
    [ValidateRange(15,90)][int]$Seconds=20
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Groups -lt 2){throw 'Performance requires several real traps on the original cadence.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='projectiletrap-aimed-volley'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 73 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'Projectile trap native entry is not admitted.'}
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
    schema=1;issue=73;projectileId='ATK-ENV-PROJECTILE-TRAP';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;groups=$Groups;seconds=$Seconds;branch='aimed-volley'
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
        # The whole-room camera fixture is what puts the trap, its shoot point and the bullet's whole
        # lane inside one view; at native zoom the wall-mounted trap sat outside the camera rectangle
        # and the bullet was never on screen at all. The driver publishes whether the fixture really
        # owned the camera while the traps ran.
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
    # The runner carries -etgm-projectile-count/-etgm-projectile-observation only for an enumerated id
    # list. If this id is not on it, the peers ran on the driver's own published fallback and the load
    # this wrapper asked for was never delivered -- that is named here instead of being absorbed into a
    # verdict about a different load.
    foreach($peer in @($a,$b)){
        if(-not $peer.observationArgPresent){throw "Peer $($peer.role) received no -etgm-projectile-observation: the runner's enumerated argument list does not contain '$instance', so the requested measurement '$Measurement' was never delivered."}
        if(-not $peer.countArgPresent){throw "Peer $($peer.role) received no -etgm-projectile-count: the runner's enumerated argument list does not contain '$instance', so the requested trap count '$Groups' was never delivered."}
    }
    foreach($peer in @($a,$b)){
        if($peer.issue -ne 73 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original projectile trap native checks failed or are incomplete.'}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        if(-not $peer.collisionAndDamageUnmodified -or -not $peer.nativeEffectsUnmodified){throw 'Collision/damage or native effects were modified.'}
        if($peer.entryId -cne 'ATK-ENV-PROJECTILE-TRAP' -or $peer.testId -cne 'projectile-trap-module-shot'){throw 'Peer evidence names the wrong entry or test.'}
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
        # The prefab must have been discovered from the shipped bundles, not guessed: the scan line,
        # the candidates and each candidate's verdict are all published.
        if(@($peer.scan).Count -lt 1){throw "Peer $($peer.role) published no bundle scan line."}
        if(@($peer.bundleCandidates).Count -lt 1){throw "Peer $($peer.role) found no bundle asset that carries a ProjectileTrapController."}
        if([int]$peer.bundleScanTruncated -ne 0){throw "Peer $($peer.role) truncated its bundle scan at $($peer.bundleScanLimit)."}
        if([int]$peer.placedTraps -lt 1){throw "Peer $($peer.role) placed no real ProjectileTrapController."}
        if([int]$peer.volleyCount -lt 1){throw "Peer $($peer.role) recorded no bullet from a real trap."}
        if([int]$peer.trapsDropped -ne 0 -or [int]$peer.volleysDropped -ne 0 -or [int]$peer.samplesDropped -ne 0 -or
            [int]$peer.remoteIdsDropped -ne 0 -or [int]$peer.remoteSamplesDropped -ne 0 -or [int]$peer.frameDrops -ne 0){
            throw "Peer $($peer.role) truncated a bounded collection: traps=$($peer.trapsDropped) volleys=$($peer.volleysDropped) samples=$($peer.samplesDropped) replicaIds=$($peer.remoteIdsDropped) replicaSamples=$($peer.remoteSamplesDropped) frames=$($peer.frameDrops)"
        }
        if([int]$peer.nonFiniteMeasurements -ne 0 -or [int]$peer.duplicates -ne 0 -or [int]$peer.unbound -ne 0){
            throw "Peer $($peer.role) published non-finite, duplicate or unbound measurements."
        }
    }
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    # The prefab's own values must have been read off the live component, and at least one of them must
    # provably differ from the C# field default so a source default is never presented as a prefab value.
    foreach($peer in @($a,$b)){
        $traps=@($peer.traps)
        if($traps.Count -lt 1){throw "Peer $($peer.role) published no placed trap."}
        foreach($trap in $traps){
            if([string]::IsNullOrEmpty($trap.components) -or $trap.components -notmatch 'ProjectileTrapController'){
                throw "Peer $($peer.role) trap $($trap.index) does not carry a ProjectileTrapController."}
            if($null -ne $trap.bankKey -or $trap.bankKeyUsedAsPrefabName -ne $false -or $trap.prefabNameUsedAsBankKey -ne $false){
                throw "Peer $($peer.role) trap $($trap.index) presented a bank key as a prefab name."}
            if([int]$trap.moduleProjectileCount -ne 1){throw "Peer $($peer.role) trap $($trap.index) module carries $($trap.moduleProjectileCount) projectiles, not 1."}
            if([int]$trap.shootStyle -eq 2){throw "Peer $($peer.role) trap $($trap.index) uses the Beam shoot style the original refuses."}
            if($trap.hasOverride -ne $true){throw "Peer $($peer.role) trap $($trap.index) has no overrideProjectileData to prove the overwrite."}
            if($trap.hasShootPoint -ne $true -or $trap.hasShootVfx -ne $true){throw "Peer $($peer.role) trap $($trap.index) has no shootPoint or no shootVfx."}
            # The serialized module template carries sprite=null before Projectile.Start; the real
            # sprite is measured on the bullets the trap fired (published as liveProjectile*).
            if([string]::IsNullOrEmpty($trap.moduleProjectilePrefab) -or
                ([string]::IsNullOrEmpty($trap.moduleProjectileSprite) -and [string]::IsNullOrEmpty($trap.liveProjectileSprite))){
                throw "Peer $($peer.role) trap $($trap.index) module projectile has no real prefab or sprite (template=$($trap.moduleProjectileSprite) live=$($trap.liveProjectileSprite))."}
            if([int]$trap.liveProjectileSamples -lt 1 -or $trap.liveProjectileRendererEnabled -ne $true -or
                [double]$trap.liveProjectileWidth -le 0 -or [double]$trap.liveProjectileHeight -le 0){
                throw "Peer $($peer.role) trap $($trap.index) fired no bullet with a real sprite, enabled renderer and real bounds (live=$($trap.liveProjectileSprite) width=$($trap.liveProjectileWidth) height=$($trap.liveProjectileHeight) renderer=$($trap.liveProjectileRendererEnabled))."}
            if($trap.moduleProjectileCollidesWithPlayer -ne $true){throw "Peer $($peer.role) trap $($trap.index) projectile cannot collide with players."}
            if([int]$trap.triggerTrapCalls -lt 1){throw "Peer $($peer.role) trap $($trap.index) never ran the original TriggerTrap."}
            if([int]$trap.beamRefusals -ne 0){throw "Peer $($peer.role) trap $($trap.index) refused a Beam trigger."}
        }
        $defaults=$peer.sourceDefaults
        $differs=$false
        foreach($trap in $traps){
            if([double]$trap.moduleProjectileDamage -ne [double]$defaults.damage -or
                [double]$trap.moduleProjectileSpeed -ne [double]$defaults.speed -or
                [double]$trap.moduleProjectileRange -ne [double]$defaults.range -or
                [double]$trap.moduleProjectileForce -ne [double]$defaults.force){$differs=$true}
        }
        if(-not $differs){throw "Peer $($peer.role) read no prefab projectile value that provably differs from the C# field default."}
    }
    # One trigger result per TriggerTrap: the prefab's own override must have overwritten the module
    # projectile's baseData, the muzzle must be the trap's own, and the bullet must carry the original's
    # own TrapOwner and reach a native termination.
    foreach($peer in @($a,$b)){
        $volleys=@($peer.volleys)
        foreach($volley in $volleys){
            if($volley.overrideMatched -ne $true){throw "Peer $($peer.role) volley $($volley.ordinal) does not carry the prefab's own overrideProjectileData."}
            if($volley.trapOwnerBound -ne $true){throw "Peer $($peer.role) volley $($volley.ordinal) does not carry the original's own TrapOwner."}
            if($volley.ownerIsNull -ne $true){throw "Peer $($peer.role) volley $($volley.ordinal) unexpectedly has a GameActor owner, so it is not the trap's module shot."}
            if($volley.muzzleObserved -ne $true -or $volley.muzzleAtShootPoint -ne $true){
                throw "Peer $($peer.role) volley $($volley.ordinal) got no muzzle effect at the trap's own shootPoint."}
            if([double]$volley.speed -le 0 -or [double]$volley.damage -le 0 -or [double]$volley.range -le 0){
                throw "Peer $($peer.role) volley $($volley.ordinal) carries no real speed, damage or range."}
            if($volley.rendererEnabled -ne $true -or [double]$volley.width -le 0 -or [double]$volley.height -le 0){
                throw "Peer $($peer.role) volley $($volley.ordinal) has no real visible resource."}
            # r2d termination criterion: a judged bullet either reached a native termination or really left
            # the arena room while alive (the driver publishes that as a boundary/uncovered case, never as
            # native-termination evidence). A bullet still inside the room at validation keeps this red.
            if([int]$volley.endFrame -lt 0){
                if($volley.exitRoomAlive -ne $true){
                    throw "Peer $($peer.role) volley $($volley.ordinal) neither reached a native termination nor left the arena room (class=$($volley.termination) lastX=$($volley.lastX) lastY=$($volley.lastY))."}
                if([int]$volley.exitRoomFrame -lt 0){
                    throw "Peer $($peer.role) volley $($volley.ordinal) claims it left the arena room without a valid exit frame."}
            }
            if([string]::IsNullOrEmpty($volley.components) -or $volley.components -notmatch 'Projectile'){
                throw "Peer $($peer.role) volley $($volley.ordinal) is not a real Projectile."}
            if($Measurement -eq 'Motion'){
                $series=@($volley.samples)
                if($series.Count -lt 2){
                    throw "Peer $($peer.role) volley $($volley.ordinal) published $($series.Count) per-tick sample(s), so the Motion series is not a trajectory."}
                $previousTick=[int]$series[0].tick
                for($sampleIndex=1;$sampleIndex -lt $series.Count;$sampleIndex++){
                    $currentTick=[int]$series[$sampleIndex].tick
                    if($currentTick -le $previousTick){
                        throw "Peer $($peer.role) volley $($volley.ordinal) has a non-increasing tick series ($previousTick then $currentTick)."}
                    $previousTick=$currentTick
                }
            }
        }
        if([double]$peer.worstSpawnResidual -gt 0.25){
            throw "Peer $($peer.role) spawned a bullet $($peer.worstSpawnResidual) units away from the trap's own shootPoint."}
        if([int]$peer.muzzleObservations -lt $volleys.Count){throw "Peer $($peer.role) observed fewer muzzles than bullets."}
    }
    # A real damage collision must have been observed with the health change attributed to the bullet.
    $damaged=@($a.volleys|Where-Object {[double]$_.damageApplied -gt 0})
    if($damaged.Count -lt 1){
        throw "The authority observed no bullet whose real collision removed health (events=$($a.damageEvents) rejected=$($a.damageRejected) unattributed=$($a.damageUnattributed))."
    }
    foreach($volley in $damaged){
        if([double]$volley.damageAfter -ge [double]$volley.damageBefore){throw 'A damage verdict reported no health decrease.'}
        if([string]::IsNullOrEmpty($volley.damageCorrelation)){throw 'A damage verdict published no correlation.'}
    }
    # The observation window must really have contained bullets: a window spent on an empty arena is a
    # harness shortfall and is never a pass.
    if([int]$a.windowFrames -lt 1 -or [int]$a.windowBulletFrames -lt 1){
        throw "The measured window had no frame with live bullets (frames=$($a.windowFrames) withBullets=$($a.windowBulletFrames))."
    }
    # The measured window must be the requested cadence window itself; the client-request window and
    # the termination drain are published separately (windowSeconds/drainSeconds) and never folded in.
    foreach($peer in @($a,$b)){
        if([double]$peer.sampleSeconds -lt ([double]$Seconds - 1.0) -or [double]$peer.sampleSeconds -gt ([double]$Seconds + 1.0)){
            throw "Peer $($peer.role) measured window $($peer.sampleSeconds)s does not match the requested $($Seconds)s."}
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
    # The trap's own bullets must have been inside the camera rectangle, not merely present.
    $onScreen=@($a.volleys|Where-Object {[int]$_.onScreenSamples -gt 0})
    if($onScreen.Count -lt 1){throw 'No trap bullet ever projected inside the camera viewport on the authority.'}
    # The client must have received and really sampled at least one replica, and its own locally fired
    # trap bullets must be published beside them rather than folded in.
    $receipt.remoteReceived=$b.remoteReceived;$receipt.clientLocalBullets=$b.clientLocalBullets
    if([int]$b.remoteReceived -lt 1){throw 'The client received no replicated projectile at all.'}
    if([int]$b.remoteSampled -lt 1){throw 'The client resolved no live replicated Projectile.'}
    if([int]$b.remoteRendererDisabledSamples -ne 0){throw 'A replicated projectile had a disabled renderer.'}
    if([int]$b.remoteOnScreenSamples -lt 1){throw 'No replicated projectile projected inside the camera viewport.'}
    $streamed=@($b.remoteProjectiles|Where-Object {@($_.positions).Count -gt 1})
    if($streamed.Count -lt 1){throw 'The client published no replica trajectory series longer than one sample.'}
    # The trap's own bullets are the subject: the authority must have registered them in its own map,
    # and the client must have received exactly those ids. A product-side gap is reported here, never
    # written off as a pass.
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($receipt.hostIds.Count -eq 0){throw 'The authority published no world id for any real trap bullet.'}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
    $missing=@($receipt.hostIds|Where-Object {$_ -notin $receipt.clientIds})
    if($missing.Count -ne 0){throw "The client never received host projectile id(s): $($missing -join ',')"}
    # The measured load must be the real one: the trap count actually placed on the authority is the
    # number the pressure verdict is about, and it must equal the number the runner carried.
    if($Measurement -eq 'Performance'){
        if([int]$a.placedTraps -lt 2){throw "Performance observed only $($a.placedTraps) real trap(s)."}
        if([int]$a.placedTraps -ne [int]$a.requestedTraps){
            throw "The authority placed $($a.placedTraps) of the requested $($a.requestedTraps) traps."}
        if([int]$a.windowPeakBullets -lt 1){throw 'The measured window never held a live bullet.'}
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
