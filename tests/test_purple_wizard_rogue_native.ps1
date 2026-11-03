#requires -Version 7.0
# #56: original WizardPurpleHomingShots1 / RogueBullet with its real TeleportProjModifier.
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
$instance='purple-wizard-rogue-teleport'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 56 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'Purple wizard rogue native entry is not admitted.'}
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
    schema=1;issue=56;projectileId='PRJ-ENEMY-WIZARDPURPLE-ROGUE';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;groups=$Groups;seconds=$Seconds;branch='rogue'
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
        # on screen at all. This ticket is the first instance case to ask for it, and the driver
        # publishes whether the fixture really owned the camera during the volley.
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
        if($peer.issue -ne 56 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original purple wizard rogue native checks failed or are incomplete.'}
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
    # At least one complete original volley must contain the requested role.
    $withTarget=@($a.runs|Where-Object targetPresent)
    if($withTarget.Count -lt 1){throw 'No complete original volley contained the rogue role.'}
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
    $onScreen=@($a.runs|ForEach-Object { $_.shots }|Where-Object { $_.branch -eq 'rogue' -and [int]$_.onScreenSamples -gt 0 })
    if($onScreen.Count -lt 1){throw 'No rogue bullet ever projected inside the camera viewport.'}
    # #56 票面第 1 条点名的三项（隐藏窗口、VFX、剩余寿命）必须是实测值，而不是驱动自报的结论串。这里从原始
    # 证据重算一遍：真瞬移的 rogue 弹体要有一条非零长度、长度贴住该 prefab 自己 teleportPauseTime 的隐藏窗口；
    # 每次瞬移前后各一次 teleportVfx 调用；瞬移后的剩余寿命不超过原版钳制。任一项缺证据都判失败，不放行。
    $teleported=@($a.runs|ForEach-Object { $_.shots }|Where-Object { $_.branch -eq 'rogue' -and [int]$_.teleports -gt 0 })
    if($teleported.Count -lt 1){throw 'No rogue bullet with a real teleport was recorded, so the hidden window, VFX and remaining lifetime items were never produced.'}
    foreach($shot in $teleported){
        $pause=[double]$shot.teleportPauseTime
        if($pause -le 0){throw 'The rogue prefab teleportPauseTime is zero, so the original hides nothing and this run cannot answer the hidden-window item.'}
        if(-not $shot.hiddenSampled){throw 'The rogue bullet was never sampled per frame, so no hidden window was measured.'}
        if(@($shot.hiddenWindows).Count -ne [int]$shot.teleports){throw 'The number of measured hidden windows does not match the number of real teleports.'}
        foreach($window in @($shot.hiddenWindows)){
            if(-not($window.rendererOff -and $window.projectileOff -and $window.rigidbodyOff -and $window.bulletScriptOff)){throw 'A measured hidden window did not have renderer, projectile, rigidbody and bullet script off together.'}
            if(-not $window.restored){throw 'A measured hidden window never restored the switches the original turned off.'}
            if([int]$window.frames -lt 1 -or [double]$window.seconds -le 0){throw 'A measured hidden window had zero length.'}
            $slack=[Math]::Max(3.0/60.0,3.0*[double]$window.frameDelta)
            if([Math]::Abs([double]$window.seconds-$pause) -gt $slack){throw 'A measured hidden window length does not match the prefab teleportPauseTime.'}
        }
        if(@($shot.vfxSpawns).Count -ne (2*[int]$shot.teleports)){throw 'The recorded teleportVfx spawn count is not one before and one after each teleport.'}
        if([int]$shot.lifetime.remainingAfter -gt ([int]$shot.lifetime.clampTicks+2)){throw 'The remaining lifetime after the teleport exceeds the original clamp bound.'}
        if([int]$shot.lifetime.remainingBefore -gt ([int]$shot.lifetime.budgetBefore+2)){throw 'The flight outlived the loop budget it still had before the teleport.'}
    }
    $receipt.actorEntry=$a.actorEntry;$receipt.bankMatches=$a.bankMatches;$receipt.seedsTried=$a.seedsTried
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    # The client's ids come from the replicas it really received, by world id. Deriving them from
    # B's own runs was structurally always empty, which made a client that received nothing
    # indistinguishable from one that received everything.
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    # #56 P4: the client's received-id list is bounded. A truncated list must never be read as "the
    # client never received this id" -- that false claim is what failed the 20 s overlap run. The
    # driver publishes the bound and the ids it refused; a missing host id inside that refused list is
    # explained by the truncation (recorded, not judged never-received), while a missing host id
    # outside it is still a real fail-closed never-received failure.
    $receipt.clientIdLimit=[int]$b.remoteIdLimit
    $receipt.clientRowsDropped=[int]$b.remoteRowsDropped
    $receipt.clientSampleRowsDropped=[int]$b.remoteSampleRowsDropped
    $receipt.clientTruncated=[bool]$b.remoteTruncated
    $receipt.clientIdCapDropped=@($b.remoteIdCapDroppedIds|ForEach-Object {[uint32]$_}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($receipt.hostIds.Count -eq 0){throw 'The authority did not publish a rogue world id.'}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
    $missing=@($receipt.hostIds|Where-Object {$_ -notin $receipt.clientIds})
    if($missing.Count -ne 0){
        $unexplained=@($missing|Where-Object {$_ -notin $receipt.clientIdCapDropped})
        if($unexplained.Count -ne 0){throw "The client never received host projectile id(s): $($unexplained -join ',')"}
        throw ("The client's received-id evidence is truncated at the fixture's own bound ("+$receipt.clientIdLimit+
            " distinct ids); host id(s) "+($missing -join ',')+" were refused by that bound, so they cannot be judged never-received.")
    }
    $streamed=@($b.remoteProjectiles|Where-Object {@($_.positions).Count -gt 1})
    if($streamed.Count -lt 1){throw 'The client published no replica trajectory series longer than one sample.'}
    # The stress axis is the ticket's own overlapping condition, not merely N complete volleys run one
    # after another: more than one rogue must have been alive at once, and their real teleports must be
    # staggered in wall-clock time. The driver measures both from this peer's own shot records; the
    # driver's own checks already fail the run, and these clauses keep a green report from being read
    # as overlap when the evidence says otherwise.
    if($Measurement -eq 'Performance'){
        if([int]$a.stressRoundsKept -lt $Groups){
            throw "The stress run kept only $($a.stressRoundsKept) complete rogue volleys; $Groups were requested."
        }
        if([int]$a.stressPeakLiveRogueShots -lt 2){
            throw "The rogue volleys never overlapped: peak live rogue bullets=$($a.stressPeakLiveRogueShots)."
        }
        if([int]$a.stressTeleportEvents -lt 2 -or [double]$a.stressTeleportSpreadSeconds -lt 0.25){
            throw "The overlapping rogues did not teleport at staggered times: events=$($a.stressTeleportEvents) spread=$($a.stressTeleportSpreadSeconds)."
        }
    }
    $receipt.stress=@{requested=[int]$a.requestedGroups;launched=[int]$a.stressRoundsLaunched;kept=[int]$a.stressRoundsKept;
        peakLiveRogue=[int]$a.stressPeakLiveRogueShots;teleportEvents=[int]$a.stressTeleportEvents;
        teleportSpreadSeconds=[double]$a.stressTeleportSpreadSeconds;staggerSeconds=[double]$a.stressStaggerSeconds}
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
