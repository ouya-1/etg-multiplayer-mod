#requires -Version 7.0
# #57: the original GatlingGullBigShot1 / BigBullet -- one aimed parent whose own destruction callback
# fires the 32-bullet, 11.25-degree, speed-10 ring, and skips it when preventSpawningProjectiles is true.
# The actor and its AIBulletBank are discovered at runtime by the real "bigBullet" bank key the original's
# own BigBullet constructor passes to base(...); nothing here constructs a bullet or calls Fire.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,64)][int]$Groups=1,
    [ValidateRange(15,90)][int]$Seconds=20
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Groups -lt 2){throw 'Performance requires overlapping original roots.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='gatlinggull-bigshot-death-ring'
$issue=57
$projectileId='PRJ-BOSS-GATLINGGULL-BIGSHOT'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne $issue -or $record.native_entry.admitted -ne $true -or
    $record.native_entry.instance -cne $instance -or $record.test_id -cne $instance){throw 'GatlingGull big shot native entry is not admitted.'}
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
        # The ring is a full 360 degrees around wherever the parent died, so only the whole-room camera
        # fixture can hold that circle inside one view. The driver publishes whether the fixture really
        # owned the camera while the ring flew.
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
            $peer.projectileId -cne $projectileId -or $peer.testId -cne $instance -or
            -not $peer.validated -or -not $peer.passed -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original GatlingGull big shot native checks failed or are incomplete.'}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        if(-not $peer.collisionAndDamageUnmodified -or -not $peer.nativeEffectsUnmodified){throw 'Collision/damage or native effects were modified.'}
        # Every claim must be answered in its own named group, and a missing observation must be
        # published rather than absorbed into a pass.
        foreach($name in @('objectExists','screenVisible','peersSync','performance','suppressionControl')){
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
    # The bank must have been discovered from the live database, not guessed, and both keys this ticket's
    # classes bind must be the ones the live bank really carries.
    if($a.bankScanned -lt 1 -or $a.bankMatches -lt 1 -or [string]::IsNullOrEmpty($a.actorEntry)){throw 'The original actor/bank was not discovered from the live database.'}
    if($a.bigBulletKey -cne 'bigBullet'){throw "The live bank did not bind the original's own 'bigBullet' key (got '$($a.bigBulletKey)')."}
    if([string]::IsNullOrEmpty($a.childBankKey)){throw 'The live bank resolved no key for the ring children.'}
    $receipt.actorEntry=$a.actorEntry;$receipt.bankMatches=$a.bankMatches
    $receipt.bigBulletKey=$a.bigBulletKey;$receipt.childBankKey=$a.childBankKey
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
    # The root's own single parent and the ring its OWN destruction callback fired. Every number below is
    # the original's own constant: 1 parent, 32 children, 11.25 degrees, speed 10 on both sides.
    $rounds=@($a.rounds|Where-Object { [int]$_.parentCount -ge 1 })
    if($rounds.Count -lt 1){throw "No recorded round fired the original's own parent, so no ring could ever be produced."}
    $receipt.roundsKept=$rounds.Count
    $childrenTotal=0
    foreach($run in $rounds){
        if([int]$run.parentCount -ne 1){throw "A recorded round fired $($run.parentCount) parents instead of the original's one."}
        $parent=@($run.parents)[0]
        if($parent.bankKey -cne 'bigBullet'){throw "The parent bound bank key '$($parent.bankKey)' instead of the original's own bigBullet key."}
        if([double]$parent.speed -lt 9.99 -or [double]$parent.speed -gt 10.01){throw "The parent was fired at speed $($parent.speed) instead of the original's 10."}
        if([Math]::Abs([double]$parent.aimError) -gt 0.05){throw "The parent was not fired along the original's own aim direction (aim error $($parent.aimError))."}
        if([double]$parent.damage -le 0 -or $parent.collidesWithPlayer -ne $true){throw 'The parent has no normal damage or no player collision.'}
        if([string]::IsNullOrEmpty($parent.prefab) -or [string]::IsNullOrEmpty($parent.sprite) -or
            [double]$parent.width -le 0 -or [double]$parent.height -le 0 -or $parent.rendererEnabled -ne $true){
            throw 'The parent has no real resource, dimensions and enabled renderer.'}
        if([uint32]$parent.worldId -eq 0){throw 'The parent carries no replicated world id.'}
        # The parent must have ended, and its own override must have run with the flag false: the ring is
        # only this ticket's behaviour when the original's own gate really let it through.
        if([int]$parent.endTick -lt 0){throw "The parent never ended, so its own destruction callback never ran."}
        if([int]$parent.fireCalls -ne [int]$run.childCount){throw "The parent's real Fire count $($parent.fireCalls) does not match its $($run.childCount) ring children."}
        $children=@($parent.children)
        if($children.Count -ne 32){throw "A destroyed parent fired $($children.Count) children instead of the original's 32."}
        if([int]$parent.preventSpawnsSeen -ne 0){throw "The engine's own destruction of a parent ran the original's override with preventSpawningProjectiles true (flag=$($parent.preventSpawnsSeen))."}
        $childrenTotal+=$children.Count
        $headings=@()
        for($i=0;$i -lt $children.Count;$i++){
            $child=$children[$i]
            if([double]$child.speed -lt 9.99 -or [double]$child.speed -gt 10.01){throw "Ring child $i was fired at speed $($child.speed) instead of the original's 10."}
            if([double]$child.damage -le 0 -or $child.collidesWithPlayer -ne $true){throw "Ring child $i has no normal damage or no player collision."}
            if([uint32]$child.worldId -eq 0){throw "Ring child $i carries no replicated world id."}
            if([string]::IsNullOrEmpty($child.prefab) -or [string]::IsNullOrEmpty($child.sprite) -or
                [double]$child.width -le 0 -or [double]$child.height -le 0 -or $child.rendererEnabled -ne $true){
                throw "Ring child $i has no real resource, dimensions and enabled renderer."}
            if($child.bankKey -cne [string]$a.childBankKey){throw "Ring child $i bound bank key '$($child.bankKey)' instead of the key the engine really resolved ($($a.childBankKey))."}
            if([int]$child.endTick -lt 0){throw "Ring child $i never ended inside the measured window."}
            # The destruction-callback continuity the ticket names: same clock, parent's own end tick and
            # frame, and the parent's destruction event already recorded when the child appeared.
            if([int]$child.parentTick -ne [int]$parent.endTick){throw "Ring child $i was not fired on the parent's own destruction tick ($($child.parentTick) vs end $($parent.endTick))."}
            if([int]$child.parentFrame -ne [int]$parent.endFrame){throw "Ring child $i was not fired on the parent's own destruction frame ($($child.parentFrame) vs end $($parent.endFrame))."}
            if($child.parentEndedFirst -ne $true){throw "Ring child $i appeared before the parent's destruction event was recorded, i.e. not from the destruction callback."}
            $headings+=([Math]::Round([double]$child.direction,4))
        }
        if(@($headings|Sort-Object -Unique).Count -ne 32){throw 'Two ring children share a heading, so the ring is not 32 distinct directions.'}
        # The original's own step, pairwise against the Fire order the ring really produced, and the whole
        # ring must close 360 degrees back onto its own first child.
        $total=0.0
        for($i=1;$i -lt $children.Count;$i++){
            $gap=((([double]$children[$i].direction-([double]$children[$i-1].direction))+540)%360)-180
            $total+=$gap
            if([Math]::Abs([Math]::Abs($gap)-11.25) -gt 0.01){throw "Ring child $i is $gap degrees from child $($i-1) instead of the original's 11.25."}
        }
        $wrap=(((([double]$children[0].direction-([double]$children[$children.Count-1].direction))+540)%360)-180)
        $total+=$wrap
        if([Math]::Abs([Math]::Abs($total)-360) -gt 0.5){throw "The 32 steps close $total degrees instead of the original's full 360."}
        # The formula mirror: the original's own phase + 11.25 * i, evaluated from the phase MEASURED off
        # this round's own ring, must reproduce every child's raw direction.
        if($run.ringPhaseReadable -ne $true){throw 'The ring phase was not readable for a round that produced a ring.'}
        $phase=[double]$run.ringPhase
        if($phase -lt 0 -or $phase -ge 360){throw "The measured ring phase $phase is outside the original's RandomAngle range [0,360)."}
        for($i=0;$i -lt $children.Count;$i++){
            $predicted=$phase+11.25*$i
            if([Math]::Abs([double]$children[$i].direction-$predicted) -gt 0.01){
                throw "Ring child $i does not follow the original's own phase + 11.25 * i expression (observed $($children[$i].direction), predicted $predicted)."}
        }
        # The whole ring is fired from one point (the original passes no Offset). The child's own script
        # position and the parent's own live projectile position are recorded separately and must agree.
        $origins=@($children|ForEach-Object {"$([double]$_.originX),$([double]$_.originY)"}|Sort-Object -Unique)
        if($origins.Count -ne 1){throw "The ring's children spawned at $($origins.Count) distinct script positions instead of the original's single firing point."}
        if([int]$a.rounds.Count -lt 1){throw 'The authority published no recorded rounds.'}
    }
    if($childrenTotal -lt 32){throw "Only $childrenTotal ring children were recorded."}
    $receipt.ringChildren=$childrenTotal
    # The random phase is measured and published, never fabricated: its own distinct count must equal the
    # number of readable rounds, so a driver that reused one round's phase cannot report more.
    $phases=@($a.ringPhases)
    if($phases.Count -ne [int]$a.ringPhaseRounds){throw "The authority published $($phases.Count) ring phases for $($a.ringPhaseRounds) readable rounds."}
    if([int]$a.ringPhasesInOriginalRange -ne $phases.Count){throw "Only $($a.ringPhasesInOriginalRange) of $($phases.Count) measured phases lie inside the original's RandomAngle range."}
    if([int]$a.ringPhaseDistinct -ne $phases.Count){throw "The published phase set has $($a.ringPhaseDistinct) distinct values for $($phases.Count) rounds."}
    $receipt.ringPhaseRounds=$a.ringPhaseRounds;$receipt.ringPhases=@($phases|ForEach-Object {[double]$_.phase})
    # The ticket's negative case, in its own group with its own verdict, on one real bullet: the engine's
    # own destruction with the flag false (32 real Fires) paired against the SAME original override on the
    # SAME real bullet with the flag true (0 Fires, 0 children).
    if($a.controlPerformed -ne $true){throw "The paired suppression control did not run ($($a.controlReason))."}
    if($a.controlRefused -eq $true){throw "The paired suppression control was refused: $($a.controlReason)"}
    if($a.sawEngineRing -ne $true){throw 'No parent reached the engine own destruction with the flag false, so the control had no real bullet to pair against.'}
    if([int]$a.controlEngineFireCalls -ne 32){throw "The engine's own destruction of the control parent ran $($a.controlEngineFireCalls) Fires instead of the original's 32."}
    if([int]$a.controlEngineChildren -ne 32){throw "The engine's own destruction of the control parent produced $($a.controlEngineChildren) ring children instead of the original's 32."}
    if([int]$a.controlFlagTrueFireCalls -ne 0){throw "The same original override invoked with preventSpawningProjectiles true still made $($a.controlFlagTrueFireCalls) Fire call(s)."}
    if([int]$a.controlFlagTrueChildren -ne 0){throw "The same original override invoked with preventSpawningProjectiles true still produced $($a.controlFlagTrueChildren) ring child(ren)."}
    $receipt.controlEngineFireCalls=$a.controlEngineFireCalls
    $receipt.controlEngineChildren=$a.controlEngineChildren
    $receipt.controlFlagTrueFireCalls=$a.controlFlagTrueFireCalls
    $receipt.controlFlagTrueChildren=$a.controlFlagTrueChildren
    $receipt.controlRound=$a.controlRound
    # The per-tick block belongs to the Motion axis alone (#64's fix): it is asserted only where the driver
    # really took the rows, and a Performance run states plainly that it published none.
    if($Measurement -ceq 'Motion'){
        $sampled=@()
        foreach($run in $rounds){foreach($parent in @($run.parents)){foreach($child in @($parent.children)){
            if(@($child.motionRows).Count -gt 0){$sampled+=,$child}
        }}}
        if($sampled.Count -lt 32){throw "Only $($sampled.Count) ring children published a per-tick motion series under the Motion measurement."}
        foreach($child in $sampled){
            if($child.motionRowsPublished -ne $true){throw 'A ring child published motion rows without marking them published.'}
            $beforeTick=-1
            foreach($row in @($child.motionRows)){
                if([int]$row.tick -le $beforeTick){throw 'A ring child published motion rows that are not in strictly increasing tick order.'}
                $beforeTick=[int]$row.tick
                if($row.mirrorMatched -ne $true){throw "A ring child's sampled tick $($row.tick) departed from the original's own fired heading."}
            }
        }
    }else{
        foreach($run in $rounds){foreach($parent in @($run.parents)){foreach($child in @($parent.children)){
            if($child.motionRowsPublished -ne $false -or @($child.motionRows).Count -ne 0){
                throw 'The Performance measurement published per-tick rows it does not own.'}
        }}}
    }
    # This ticket's own bullets must have been inside the camera rectangle, not merely present: both the
    # parent and at least one ring child.
    $parentsOnScreen=@($rounds|ForEach-Object {@($_.parents)[0]}|Where-Object {[int]$_.onScreenSamples -gt 0})
    if($parentsOnScreen.Count -lt 1){throw 'No parent ever projected inside the camera viewport.'}
    $childOnScreen=@()
    foreach($run in $rounds){foreach($parent in @($run.parents)){foreach($child in @($parent.children)){
        if([int]$child.onScreenSamples -gt 0){$childOnScreen+=,$child}
    }}}
    if($childOnScreen.Count -lt 1){throw 'No ring child ever projected inside the camera viewport.'}
    $receipt.onScreenParents=$parentsOnScreen.Count;$receipt.onScreenChildren=$childOnScreen.Count
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    # The client's ids come from the replicas it really received, by world id. Deriving them from B's own
    # rounds was structurally always empty, which made a client that received nothing indistinguishable
    # from one that received everything.
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $receipt.parentIds=@($a.hostParentIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $receipt.childIds=@($a.hostChildIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($receipt.parentIds.Count -lt 1){throw 'The authority did not publish a parent world id.'}
    if($receipt.childIds.Count -lt 32){throw "The authority published only $($receipt.childIds.Count) ring child world ids."}
    if(@($receipt.childIds|Where-Object {$_ -in $receipt.parentIds}).Count -ne 0){throw 'A ring child world id is also the parent world id.'}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
    # The authority's COMPLETE enemy-id set for this window, published by the driver as the union of the
    # product's own hostProjectileIds table over the frames it swept (src/EtgMultiplayerProjectiles.cs:614-631
    # RegisterHostProjectile assigns on the authority only). The client's list is a list of ids the authority
    # assigned, so the only authority set that can answer "the client published an id the authority never
    # recorded" is this one. hostIds is this ticket's own 1+32 per round and stays a separate record.
    $receipt.hostCreatedIds=@($a.hostCreatedIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $receipt.hostCreatedSweeps=[int]$a.hostCreatedSweeps
    if($receipt.hostCreatedIds.Count -lt 1){
        throw "The authority published no complete enemy-id set for the window (sweeps=$($receipt.hostCreatedSweeps)), so the client's id list has nothing to be judged against."}
    # The client's id set is legitimately a SUBSET of the ticket's own ids: the product broadcasts at most 24
    # records per 0x30 packet every ProjectileSnapshotInterval = 0.05 s (src/EtgMultiplayerProjectiles.cs
    # TickProjectileSync) and expires a client entry after 0.75 s without a packet, so a 33-bullet volley
    # fired in one tick cannot be held whole on the client. The join is therefore "every client id was
    # recorded by the authority, at least one of this ticket's ids matches, the client id set is bounded" --
    # never a 1:1 count. Which of this ticket's ids the client never received is published as evidence
    # below, not turned into a verdict: the broadcast bound makes a whole-ring client list impossible.
    $foreign=@($receipt.clientIds|Where-Object {$_ -notin $receipt.hostCreatedIds})
    $receipt.foreignClientIds=$foreign
    if($foreign.Count -ne 0){throw "The client published projectile id(s) the authority never recorded: $($foreign -join ',')"}
    $match=@($receipt.clientIds|Where-Object {$_ -in $receipt.hostIds})
    $receipt.matchedHostIds=$match
    if($match.Count -lt 1){throw 'No client projectile id matched an authority id.'}
    # Evidence, not a closing condition: the ids of this ticket's own volley the client never held, so the
    # next run can read them instead of inferring them from a count.
    $receipt.missingHostIds=@($receipt.hostIds|Where-Object {$_ -notin $receipt.clientIds})
    $receipt.missingHostIdCount=$receipt.missingHostIds.Count
    if($receipt.clientIds.Count -gt [int]$a.remoteIdLimit){throw "The client id set $($receipt.clientIds.Count) exceeds its published bound $($a.remoteIdLimit)."}
    $streamed=@($b.remoteProjectiles|Where-Object {@($_.positions).Count -gt 1})
    if($streamed.Count -lt 1){throw 'The client published no replica trajectory series longer than one sample.'}
    if(-not $b.remoteReceived -or [int]$b.remoteReceived -lt 1){throw 'The client recorded no received replica of the ring.'}
    # The cross-peer damage/collision comparison this ticket really asks for, kept unconditional. A hit is
    # NOT one of #57's acceptance points: the parent is aimed at the player and the ring is fired radially
    # from wherever it died, so a volley that applies no damage is an ordinary outcome of the real flight
    # and is never read as a gap in this ticket's evidence. Whatever hits DID happen are still validated
    # and both peers' bookkeeping is compared by id below.
    $hits=@($a.hits|Where-Object { $_.peer -ceq 'A' -and ([uint32]$_.worldId) -in $receipt.hostIds })
    foreach($hit in $hits){
        if([double]$hit.damage -le 0){throw 'A hit was recorded with no applied damage.'}
        if([double]$hit.requestedDamage -lt [double]$hit.damage - 0.0001){throw "More applied damage ($($hit.damage)) than the original requested ($($hit.requestedDamage))."}
    }
    # The genuine cross-peer asymmetry is recorded, not absorbed and not turned into a verdict: an id the
    # authority applied damage through while a peer latched the same HandleDamage and never applied it is
    # published so the reader can judge it. #57 does not call a state difference a sync defect.
    $receipt.appliedIds=@($hits|ForEach-Object {[uint32]$_.worldId}|Sort-Object -Unique)
    $receipt.unappliedHits=@($a.unappliedHits)+@($b.unappliedHits)
    $receipt.damageAsymmetry=@(
        foreach($peer in @($a,$b)){
            $unapplied=@($peer.unappliedHits|Where-Object { [uint32]$_.worldId -ne 0 -and ([uint32]$_.worldId) -in $receipt.appliedIds })
            foreach($row in $unapplied){
                [ordered]@{peer=$peer.role;worldId=[uint32]$row.worldId;kind=$row.kind;tick=[int]$row.tick
                    requestedDamage=[double]$row.requestedDamage;appliedBy='A'}
            }
        })
    foreach($peer in @($a,$b)){
        if([int]$peer.hitUnbound -ne 0){
            throw "Peer $($peer.role) recorded $($peer.hitUnbound) player hit(s) belonging to no replicated id."}
        foreach($row in @($peer.unappliedHits)){
            if($row.peer -cne $peer.role){throw "Peer $($peer.role) published an unapplied hit labelled for peer $($row.peer)."}
            if([uint32]$row.worldId -eq 0){throw "Peer $($peer.role) published an unapplied hit bound to no replicated id."}
        }
        # An attack the original rejected (an invulnerability frame, armour, a corpse) is recorded but is NOT
        # a failure: the original legitimately drops bullets while the player is briefly invulnerable.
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
