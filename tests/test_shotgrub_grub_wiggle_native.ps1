#requires -Version 7.0
# #51: original ShotgrubManAttack1 / GrubBullet -- the six split bullets and their lateral wiggle.
# The actor and its AIBulletBank are discovered at runtime by the real "gross" bank key the parent uses;
# the two tickets are separated by the bullet class the original itself instantiates, and the parent
# ticket's pass never substitutes for this one's.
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
$instance='shotgrub-grub-wiggle'
$branch='grub'
$issue=51
$projectileId='PRJ-ENEMY-SHOTGRUB-GRUB'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne $issue -or $record.native_entry.admitted -ne $true -or
    $record.native_entry.instance -cne $instance -or $record.native_entry.branch -cne $branch){throw 'Shotgrub grub native entry is not admitted.'}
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
    measurement=$Measurement;groups=$Groups;seconds=$Seconds;branch=$branch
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
        # The whole-room camera fixture is what puts the shooter and its whole flight path inside one
        # view; the children spawn at the parent's collision point and are only observable on screen
        # under that view. The driver publishes whether the fixture really owned the camera.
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
            $peer.projectileId -cne $projectileId -or $peer.branch -cne $branch -or
            -not $peer.validated -or -not $peer.passed -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original shotgrub grub native checks failed or are incomplete.'}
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
    # At least one complete original volley of the original's own five parents, because that volley is
    # the only thing that can produce this ticket's children.
    $withVolley=@($a.rounds|Where-Object { [int]$_.parentCount -ge 5 })
    if($withVolley.Count -lt 1){throw "No recorded round fired the original's five parents, so no split was ever produced."}
    # The observation window must really have contained bullets: a window spent on an empty arena is
    # a harness shortfall and is never a pass.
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
    # The split itself: the parent must have been destroyed by a real collision, because only then does
    # the original's own OnBulletDestruction run with preventSpawningProjectiles false. A script Vanish
    # end is a suppressed split and is never read as this ticket's pass.
    $grossShots=@($a.rounds|ForEach-Object { $_.bullets }|Where-Object { $_.branch -ceq 'gross' })
    $collided=@($grossShots|Where-Object { $_.nativeTermination -ceq 'HitTile' -or $_.nativeTermination -ceq 'HitRigidbody' })
    if($collided.Count -lt 1){throw 'No gross parent reached a real collision end, so this ticket''s split was never produced.'}
    $grubChildren=@()
    foreach($shot in $collided){
        $children=@($shot.children)
        if($children.Count -ne 6){throw "A destroyed gross parent fired $($children.Count) children instead of the original's six."}
        $grubChildren+=@($children)
    }
    if($grubChildren.Count -lt 6){throw "Only $($grubChildren.Count) grub bullets were recorded."}
    foreach($child in $grubChildren){
        if([Math]::Abs([double]$child.speed - 8) -gt 0.01){throw "A grub bullet was fired at speed $($child.speed) instead of the original's 8."}
        if([double]$child.damage -le 0 -or -not $child.collidesWithPlayer){throw 'A grub bullet has no normal damage or no player collision.'}
        if([uint32]$child.worldId -eq 0){throw 'A grub bullet carries no replicated world id.'}
        if($child.sprite -eq $null -or $null -eq $child.prefab -or [double]$child.rendererEnabled -ne 1){throw 'A grub bullet has no real resource or its renderer is disabled.'}
    }
    # #51's per-tick wiggle fields (ManualControl/SuppressVfx, wiggleSamples, the waveform fit, the
    # lifetime, motionRows) are published on the PER-BULLET row, at the same level as the gross parents
    # -- the split's identity row nested under a parent carries 16 fields and none of them. Reading the
    # identity row therefore compared $null against 1 (always true) and could never observe a wiggle, so
    # this ticket's rows are selected from the per-bullet list by the branch the driver records.
    $grubShots=@($a.rounds|ForEach-Object { $_.bullets }|Where-Object { $_.branch -ceq $branch })
    foreach($child in $grubChildren){
        $row=@($grubShots|Where-Object { [uint32]$_.worldId -eq [uint32]$child.worldId })
        if($row.Count -ne 1){throw "Split child worldId $($child.worldId) is published as $($row.Count) per-bullet rows instead of exactly one."}
    }
    if($grubShots.Count -lt 6){throw "Only $($grubShots.Count) grub per-bullet rows were published."}
    $receipt.actorEntry=$a.actorEntry;$receipt.bankMatches=$a.bankMatches;$receipt.roundsRun=$a.roundsRun
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    # The client's ids come from the replicas it really received, by world id. Deriving them from
    # B's own rounds was structurally always empty, which made a client that received nothing
    # indistinguishable from one that received everything.
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    # The gross parents' ids are published beside this ticket's own so the wrapper can tell the two
    # tickets' entities apart on the same peer; this ticket's hits are bound to the CHILD ids only.
    $receipt.grossIds=@($a.hostParentIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $receipt.grubIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($receipt.grubIds.Count -eq 0){throw 'The authority did not publish a grub child world id.'}
    if($receipt.grossIds.Count -eq 0){throw 'The authority did not publish the gross parent world ids this ticket''s split came from.'}
    if(@($receipt.grubIds|Where-Object {$_ -in $receipt.grossIds}).Count -ne 0){throw 'A grub child world id is also a gross parent world id.'}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
    $missing=@($receipt.grubIds|Where-Object {$_ -notin $receipt.clientIds})
    if($missing.Count -ne 0){throw "The client never received host grub id(s): $($missing -join ',')"}
    $streamed=@($b.remoteProjectiles|Where-Object {@($_.positions).Count -gt 1})
    if($streamed.Count -lt 1){throw 'The client published no replica trajectory series longer than one sample.'}
    # #51's 横向摆动: a property of the per-tick samples, so it is enforced where those samples exist
    # and the driver's own presence check is asserted in both measurements. Both keys are read from this
    # ticket's own per-bullet row; the identity row never carried them.
    foreach($shot in $grubShots){
        if([int]$shot.manualControlSeen -ne 1){throw 'The original''s own GrubBullet.Top never set ManualControl on a live child.'}
        if([int]$shot.suppressVfxSeen -ne 1){throw 'The original''s own GrubBullet constructor never suppressed VFX on a live child.'}
    }
    if($Measurement -ceq 'Motion'){
        $wiggled=@($grubShots|Where-Object { [int]$_.wiggleSamples -gt 0 })
        if($wiggled.Count -lt 1){throw 'No grub bullet produced a per-tick wiggle sample while ManualControl was set.'}
        # Every uncovered item is a required condition of this ticket that the arena did not produce; it
        # must never be read as a pass. The per-peer loop above already refuses on any uncovered item, so
        # nothing further is needed here.
        # The waveform fit: the driver reconstructs the original's own PingPong/SmoothStep curve from the
        # bullet's first observed lateral value and reports the worst departure from it. The wrapper
        # asserts the published number rather than re-deriving it.
        $fitted=@($wiggled|Where-Object { $_.waveformCovered -eq $true })
        if($fitted.Count -lt 1){throw 'No grub bullet produced a reconstructible lateral waveform.'}
        foreach($shot in $fitted){
            if([double]$shot.waveformResidual -gt 0.02){
                throw "A grub bullet departs from the original's own waveform by $($shot.waveformResidual), outside the 0.02 bound."}
            if([double]$shot.waveformPhase -lt 0 -or [double]$shot.waveformPhase -ge 1){
                throw "A grub bullet's recovered phase $($shot.waveformPhase) is outside the original's startVal range [0,1)."}
        }
        # The excursion only reaching the extremes is judged where the flight was long enough to guarantee a
        # turning point; the driver says which bullets those were.
        $excursion=@($wiggled|Where-Object { $_.excursionCovered -eq $true })
        if($excursion.Count -lt 1){throw 'No grub bullet flew long enough to guarantee a turn of the lateral offset.'}
        foreach($shot in $excursion){
            if([double]$shot.excursionWorst -lt 0.5){
                throw "A grub bullet's lateral offset only reached $($shot.excursionWorst), short of the original's excursion."}
        }
        # The lateral residual is measured against the original's own straight centre, so the original's
        # own SmoothStep bound is the assertion; a value above it is a real defect, not a tolerance.
        foreach($shot in $wiggled){
            $worst=0.0
            foreach($row in @($shot.motionRows)){$worst=[Math]::Max($worst,[Math]::Abs([double]$row.lateral))}
            if($worst -gt 0.752){throw "A grub bullet's lateral offset reached $worst, outside the original's +/-0.75."}
        }
        # 360 tick 之后 Vanish. A collision end is a legitimate early end and is not counted here.
        $vanished=@($wiggled|Where-Object { $_.nativeTermination -ceq 'DieInAir' })
        if($vanished.Count -lt 1){throw 'No grub bullet collapsed in the air, so the original''s own 360-tick Vanish was never observed.'}
        foreach($shot in $vanished){
            $lifetime=[int]$shot.endTick-[int]$shot.spawnTick
            if($lifetime -lt 358 -or $lifetime -gt 362){throw "A grub bullet lived $lifetime ticks instead of the original's 360."}
        }
    }
    # This ticket's own bullets must have been inside the camera rectangle, not merely present.
    $onScreen=@($grubShots|Where-Object { [int]$_.onScreenSamples -gt 0 })
    if($onScreen.Count -lt 1){throw 'No grub bullet ever projected inside the camera viewport.'}
    # The cross-peer damage/collision comparison this ticket really asks for, kept unconditional. A hit is
    # NOT one of #51's acceptance points: the six children are fired radially from wherever the parent died
    # and Vanish after 360 ticks, so a volley that applies no damage is an ordinary outcome of the real
    # flight and is never read as a gap in this ticket's evidence. Whatever hits DID happen are still
    # validated, bound to THIS ticket's own child ids, and both peers' bookkeeping is compared by id below.
    $hits=@($a.hits|Where-Object { $_.branch -ceq $branch -and $_.peer -ceq 'A' -and ([uint32]$_.worldId) -in $receipt.grubIds })
    foreach($hit in $hits){
        if([double]$hit.damage -le 0){throw 'A grub hit was recorded with no applied damage.'}
        if([double]$hit.requestedDamage -lt [double]$hit.damage - 0.0001){throw "More applied damage ($($hit.damage)) than the original requested ($($hit.requestedDamage))."}
    }
    # The genuine cross-peer asymmetry is recorded, not absorbed and not turned into a verdict: an id the
    # authority applied damage through while a peer latched the same HandleDamage and never applied it is
    # published so the reader can judge it. Neither ticket calls a state difference a sync defect, so no
    # assertion is drawn here.
    $receipt.appliedIds=@($hits|ForEach-Object {[uint32]$_.worldId}|Sort-Object -Unique)
    $receipt.unappliedHits=@($a.unappliedHits)+@($b.unappliedHits)
    $receipt.damageAsymmetry=@(
        foreach($peer in @($a,$b)){
            $unapplied=@($peer.unappliedHits|Where-Object { [uint32]$_.worldId -ne 0 -and ([uint32]$_.worldId) -in $receipt.appliedIds })
            foreach($row in $unapplied){
                [ordered]@{peer=$peer.role;worldId=[uint32]$row.worldId;branch=$row.branch;tick=[int]$row.tick
                    requestedDamage=[double]$row.requestedDamage;appliedBy='A'}
            }
        })
    foreach($peer in @($a,$b)){
        if([int]$peer.hitUnbound -ne 0){
            throw "Peer $($peer.role) recorded $($peer.hitUnbound) player hit(s) belonging to no replicated id."}
        # Every latched-but-unapplied entry must name the bullet it latched on, or say it could not, so the
        # asymmetry can never be published as an anonymous count.
        foreach($row in @($peer.unappliedHits)){
            if($row.peer -cne $peer.role){throw "Peer $($peer.role) published an unapplied hit labelled for peer $($row.peer)."}
            if([uint32]$row.worldId -eq 0){throw "Peer $($peer.role) published an unapplied hit bound to no replicated id."}
        }
        # An attack the original rejected (an invulnerability frame, armour, a corpse) is recorded but is
        # NOT a failure: the original legitimately drops bullets while the player is briefly invulnerable.
        if([int]$peer.hitNotApplied -lt 0){throw "Peer $($peer.role) reported a negative rejected-hit count."}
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
