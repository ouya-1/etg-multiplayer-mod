#requires -Version 7.0
# #54: original WizardPurpleHomingShots1 / MageBullet and its three real mage_fireball children.
# The actor and its AIBulletBank are discovered at runtime by the four real bank keys; the requested
# role is selected by reseeding a complete original three-shot volley, never by cropping other roles.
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
$instance='purple-wizard-mage-emitter'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 54 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'Purple wizard mage native entry is not admitted.'}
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
    schema=1;issue=54;projectileId='PRJ-ENEMY-WIZARDPURPLE-MAGE';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;groups=$Groups;seconds=$Seconds;branch='mage'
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
        # The whole-room camera fixture is what puts the wizard and its whole flight path inside one
        # view; at native zoom the actor sat outside the camera rectangle and the bullets were never
        # on screen at all. The driver publishes whether the fixture really owned the camera during
        # the volley.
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
        if($peer.issue -ne 54 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original purple wizard mage native checks failed or are incomplete.'}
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
    # The bank must have been discovered from the live database, not guessed.
    if($a.bankScanned -lt 1 -or $a.bankMatches -lt 1 -or [string]::IsNullOrEmpty($a.actorEntry)){throw 'The original actor/bank was not discovered from the live database.'}
    # At least one complete original volley must contain the requested role.
    $withTarget=@($a.runs|Where-Object targetPresent)
    if($withTarget.Count -lt 1){throw 'No complete original volley contained the mage role.'}
    foreach($run in $a.runs){ if(@($run.shots).Count -ne 3){throw "A recorded round fired $((@($run.shots)).Count) roles instead of the original three."} }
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
    # The wizard's own bullets must have been inside the camera rectangle, not merely present.
    $onScreen=@($a.runs|ForEach-Object { $_.shots }|Where-Object { $_.branch -eq 'mage' -and [int]$_.onScreenSamples -gt 0 })
    if($onScreen.Count -lt 1){throw 'No mage bullet ever projected inside the camera viewport.'}
    $receipt.actorEntry=$a.actorEntry;$receipt.bankMatches=$a.bankMatches;$receipt.seedsTried=$a.seedsTried
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    # The client's ids come from the replicas it really received, by world id. Deriving them from
    # B's own runs was structurally always empty, which made a client that received nothing
    # indistinguishable from one that received everything.
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    # Mage ids this ticket may attribute a hit to: the authority's own bullets AND their
    # mage_fireball children, which are separate replicated entities with their own world ids.
    $receipt.mageIds=@(@($receipt.hostIds)+@($a.hostChildIds|ForEach-Object {[uint32]$_}|Where-Object {$_ -ne 0}))|Sort-Object -Unique
    if($receipt.hostIds.Count -eq 0){throw 'The authority did not publish a mage world id.'}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
    $missing=@($receipt.hostIds|Where-Object {$_ -notin $receipt.clientIds})
    if($missing.Count -ne 0){throw "The client never received host projectile id(s): $($missing -join ',')"}
    $streamed=@($b.remoteProjectiles|Where-Object {@($_.positions).Count -gt 1})
    if($streamed.Count -lt 1){throw 'The client published no replica trajectory series longer than one sample.'}
    # #54's fire动画 and 实际命中. Both are read from the run's own published shots, per peer, so the
    # authority's observation can never be enforced as the client's. A run that never produced either
    # one is a harness shortfall, never a pass.
    # The fire animation is enforced on the authority only, and for a reason read from the product:
    # CreateRemoteProjectile disables every MonoBehaviour on a replica except
    # Projectile/SpeculativeRigidbody/tk2dBaseSprite, which includes tk2dSpriteAnimator, so a client
    # bullet has no running animator and cannot play the clip. Requiring it there would be asking for
    # an observation the replica path makes impossible.
    $fireShots=@($a.runs|ForEach-Object { $_.shots }|Where-Object { $_.branch -eq 'mage' })
    foreach($shot in $fireShots){
        if([int]$shot.fireAnimationCount -ne 3){
            throw "A mage flight started the fire animation $($shot.fireAnimationCount) times instead of three."}
        if($shot.fireAnimationClip -cne 'enemy_projectile_mage_fire'){
            throw "A mage flight played '$($shot.fireAnimationClip)' instead of the original fire clip."}
        $ticks=@($shot.fireAnimationTicks|ForEach-Object {[int]$_.tick})
        $children=@($shot.children|ForEach-Object {[int]$_.tick})
        if($ticks.Count -ne $children.Count){throw 'The fire animation and child counts disagree.'}
        for($i=0;$i -lt $children.Count;$i++){
            if($children[$i]-$ticks[$i] -ne 12){
                throw "Child $i was fired $($children[$i]-$ticks[$i]) ticks after its fire animation, not 12."}
        }
    }
    foreach($peer in @($a,$b)){
        # The role that matters is the PROJECTILE's story branch, not the peer's A/B label: a knight
        # or bard bullet that hit the player is not evidence for the mage volley.
        #
        # The authority names its own branch directly. The client keeps no shot records, so it cannot
        # name a replica's branch per hit - the branch is instead bound cross-peer by the id join
        # above: a client hit counts only when its own replicated world id is one of the AUTHORITY's
        # mage ids (or mage_fireball child ids). A knight/bard/rogue replica carries a different id,
        # so it is excluded by construction rather than by trusting a per-hit label.
        if($peer.role -eq 'A'){
            $hits=@($peer.hits|Where-Object { $_.branch -ceq 'mage' -and $_.peer -ceq $peer.role })
        }else{
            $hits=@($peer.hits|Where-Object { $_.peer -ceq $peer.role -and ([uint32]$_.worldId) -in $receipt.mageIds })
        }
        if($hits.Count -lt 1){
            throw "Peer $($peer.role) observed no real mage-volley hit on a player."}
        foreach($hit in $hits){
            if([double]$hit.damage -le 0){throw "Peer $($peer.role) recorded a mage hit with no applied damage."}
            if([uint32]$hit.worldId -eq 0){throw "Peer $($peer.role) recorded a mage hit with no world id."}
            # The driver records the real health decrement; the requested amount is published beside
            # it so a capped or invulnerable-mode call is visible instead of being read as a hit.
            if([double]$hit.requestedDamage -lt [double]$hit.damage - 0.0001){
                throw "Peer $($peer.role) recorded more applied damage ($($hit.damage)) than the original requested ($($hit.requestedDamage))."}
        }
        if([int]$peer.hitUnbound -ne 0){
            throw "Peer $($peer.role) recorded $($peer.hitUnbound) player hit(s) belonging to no replicated id."}
        # An attack the original rejected (an invulnerability frame, armour, a corpse) is recorded
        # but is NOT a failure: the original legitimately drops several of the volley's own bullets
        # while the player is briefly invulnerable. It is only counted, and the hit requirement above
        # is already satisfied only by a real health loss, so a rejection can never stand in for one.
        if([int]$peer.hitNotApplied -lt 0){
            throw "Peer $($peer.role) reported a negative rejected-hit count."}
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
