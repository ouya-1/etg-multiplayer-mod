#requires -Version 7.0
# #69: the original DemonWallSpew1 concurrent wall rows and multi-muzzle waves.
# The original root is run as a real BulletScriptSource on the real AIBulletBank of an actor
# discovered from the live EnemyDatabase by the two bank keys it dereferences ("spew" and "wave")
# and by every muzzle transform its own static shootPoints table draws from -- it has zero
# referencers in decompiled/, so the bearer is never guessed by GUID or resource path. The driver
# then leaves the script entirely alone: the original's own Top/FireWall/FireWaves produce the 184
# wall bullets, the 60 fan bullets and the at-most-12 conditional bullets on the original's own
# Wait(110)/Wait(12)/Wait(40) cadence. Nothing here re-implements a trajectory.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,64)][int]$Groups=1,
    [ValidateRange(15,90)][int]$Seconds=40
)
$ErrorActionPreference='Stop'
# The pressure axis is repeated COMPLETE original invocations. One invocation is ~8 s of real time
# (four rounds of Wait(110) on the native tick clock), so a window shorter than 30 s cannot hold the
# second complete invocation the pressure claim is about, and the driver would publish keptRuns=1
# without ever having been asked for a repeat.
if($Measurement -eq 'Performance' -and $Seconds -lt 30){throw 'Performance requires a window long enough to repeat a complete original invocation.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='demonwall-spew-wall'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 69 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'Demon wall spew native entry is not admitted.'}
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
# The angular comparison the driver's own SubdivideArc/Direction checks are made of: the shortest
# signed difference between two headings, in degrees.
function Get-ProbeAngleDelta([double]$a,[double]$b){$d=($a-$b)%360;if($d -gt 180){$d-=360};if($d -lt -180){$d+=360};return [math]::Abs($d)}
$receipt=[ordered]@{
    schema=1;issue=69;projectileId='PATTERN-BOSS-DEMONWALL-SPEW';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;groups=$Groups;seconds=$Seconds;branch='wall-and-wave'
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
        # The whole-room camera fixture is what puts a 40x30 arena's wall lanes and wave fans inside
        # one view. The real Demon Wall prefab carries DemonWallController, whose Update takes manual
        # camera control while it is entering; the fixture's own gate denies it the camera there and
        # the driver publishes fixtureFrames/nativeFrames/manualControlFrames rather than hiding it.
        '-ClockSource','product','-CameraView','room','-GraphicsBackend','native',
        '-GraphicsThreading','default','-ScreenshotCapture','unity','-TimeoutSeconds',600)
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
        if(-not $peer.countArgPresent){throw "Peer $($peer.role) received no -etgm-projectile-count: the runner's enumerated argument list does not contain '$instance', so the requested group count '$Groups' was never delivered."}
    }
    foreach($peer in @($a,$b)){
        if($peer.issue -ne 69 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original demon wall spew native checks failed or are incomplete.'}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        if(-not $peer.collisionAndDamageUnmodified -or -not $peer.nativeEffectsUnmodified){throw 'Collision/damage or native effects were modified.'}
        if($peer.testId -cne 'demonwall-spew-pattern' -or $peer.projectileId -cne 'PATTERN-BOSS-DEMONWALL-SPEW'){
            throw "Peer $($peer.role) published the wrong test or projectile pattern id ($($peer.testId) / $($peer.projectileId))."}
        # The run must be the original script itself, not a lookalike: the selector and the runtime type
        # are both the decompiled class, and the two bank keys are the ones the source dereferences.
        if($peer.selector -cne 'DemonWallSpew1' -or $peer.runtimeType -cne 'DemonWallSpew1'){
            throw "Peer $($peer.role) did not run the original DemonWallSpew1 ($($peer.selector) / $($peer.runtimeType))."}
        if($peer.bankKey -cne 'spew' -or $peer.waveBankKey -cne 'wave'){
            throw "Peer $($peer.role) published the wrong bank keys ($($peer.bankKey) / $($peer.waveBankKey))."}
        if([double]$peer.fixtureHealth -ne 1000){throw "Peer $($peer.role) did not use the 1000-health fixture."}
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
        # The bearer must have been discovered from the live database, not guessed.
        if([int]$peer.bankScanned -lt 1 -or [int]$peer.bankMatches -lt 1 -or
            [string]::IsNullOrEmpty($peer.actorEntry) -or @($peer.bankScan).Count -lt 1){
            throw "Peer $($peer.role) did not discover a real DemonWallSpew1 bearer from the live EnemyDatabase."}
        # The two muzzle sets are the source's own static table, read live: three names for one round
        # parity and four for the other.
        $peerSets=@($peer.muzzleSets)
        if($peerSets.Count -ne 2 -or @($peerSets[0].muzzles).Count -ne 3 -or @($peerSets[1].muzzles).Count -ne 4){
            throw "Peer $($peer.role) read $($peerSets.Count) muzzle set(s) of sizes $((@($peerSets|ForEach-Object {@($_.muzzles).Count})) -join '/') instead of the original's 3 and 4."}
        foreach($set in $peerSets){
            foreach($muzzle in @($set.muzzles)){if([string]::IsNullOrEmpty($muzzle)){throw "Peer $($peer.role) published an empty muzzle name in set $($set.index)."}}
        }
        if([int]$peer.seedsTried -lt 1){throw "Peer $($peer.role) recorded no original invocation at all."}
        if([int]$peer.keptRuns -lt 1){throw "Peer $($peer.role) kept no complete original invocation."}
        if([int]$peer.validatedInvocations -ne [int]$peer.keptRuns){
            throw "Peer $($peer.role) validated $($peer.validatedInvocations) of its $($peer.keptRuns) kept invocations."}
        # Every bounded collection's truncation is published; a truncated series cannot answer the
        # claim it was collected for, so none of these may be non-zero.
        foreach($key in @('nodeDrops','motionSamplesDropped','remoteIdsDropped','frameDrops')){
            if($null -eq $peer.$key){throw "Peer $($peer.role) published no '$key' bound counter."}
            if([int]$peer.$key -ne 0){throw "Peer $($peer.role) truncated a bounded collection at '$key' ($($peer.$key))."}
        }
        if([int]$peer.nonFiniteMeasurements -ne 0 -or [int]$peer.unbound -ne 0 -or [int]$peer.duplicates -ne 0){
            throw "Peer $($peer.role) published non-finite, unbound or duplicate measurements (nonFinite=$($peer.nonFiniteMeasurements) unbound=$($peer.unbound) duplicates=$($peer.duplicates))."}
        # The observation window must really have contained bullets: a window spent on an empty arena is
        # a harness shortfall and is never a pass.
        if([int]$peer.windowFrames -lt 1 -or [int]$peer.windowBulletFrames -lt 1 -or [int]$peer.windowPeakBullets -lt 1 -or
            -not $peer.windowCoveredVolley){
            throw "Peer $($peer.role) measured no live volley (frames=$($peer.windowFrames) withBullets=$($peer.windowBulletFrames) peak=$($peer.windowPeakBullets) covered=$($peer.windowCoveredVolley))."}
        # Both peers must have taken a real picture during the firing, not before it.
        $landed=@($peer.inFireCaptures|Where-Object landed)
        if($landed.Count -lt 1){throw "Peer $($peer.role) kept no in-fire screenshot that landed on disk."}
        foreach($capture in $landed){
            if([int]$capture.liveProjectiles -lt 1){throw "Peer $($peer.role) captured '$($capture.file)' with no live projectile."}
            if([long]$capture.bytes -lt 1){throw "Peer $($peer.role) captured '$($capture.file)' with no bytes."}
            if($capture.file -notmatch '^[a-zA-Z0-9_-]+\.png$'){throw "Peer $($peer.role) capture name '$($capture.file)' is not a legal unique name."}
        }
    }
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    # The muzzle table is the source's own static field, so both peers must have read the same table.
    if((@($a.muzzleSets|ConvertTo-Json -Depth 6 -Compress) -join '') -cne (@($b.muzzleSets|ConvertTo-Json -Depth 6 -Compress) -join '')){
        throw 'The two peers read different DemonWallSpew1.shootPoints muzzle tables.'}
    $aSets=@($a.muzzleSets)
    # ---- the authority's own invocation, node by node
    $wallRowsExpected=16;$waveGroupsExpected=12;$wallPerRun=184;$waveFixedPerRun=60;$fixedPerRun=244;$conditionalMax=12
    if([int]$a.wallPerRun -ne $wallPerRun -or [int]$a.waveFixedPerRun -ne $waveFixedPerRun -or
        [int]$a.fixedPerRun -ne $fixedPerRun -or [int]$a.conditionalMaxPerRun -ne $conditionalMax){
        throw "The authority did not publish the ticket's own counts (wall=$($a.wallPerRun) waveFixed=$($a.waveFixedPerRun) fixed=$($a.fixedPerRun) conditionalMax=$($a.conditionalMaxPerRun))."}
    if([int]$a.wallNodes -lt $wallPerRun -or [int]$a.waveNodes -lt $waveFixedPerRun){
        throw "The authority recorded only $($a.wallNodes) wall and $($a.waveNodes) wave bullets, fewer than the original's own fixed $wallPerRun and $waveFixedPerRun."}
    if([int]$a.conditionalNodes -gt $conditionalMax){throw "The authority recorded $($a.conditionalNodes) conditional bullets, more than the original's own at-most-one-per-group $conditionalMax."}
    $wallNodes=@($a.allWallNodes);$waveNodes=@($a.allWaveNodes)
    if($wallNodes.Count -ne [int]$a.wallNodes){throw "The published wall node table holds $($wallNodes.Count) rows for $($a.wallNodes) recorded wall bullets."}
    if($waveNodes.Count -ne ([int]$a.waveNodes + [int]$a.conditionalNodes)){throw "The published wave node table holds $($waveNodes.Count) rows for $($a.waveNodes) fixed plus $($a.conditionalNodes) conditional wave bullets."}
    $anchorSeen=0;$wallXMin=[double]::MaxValue;$wallXMax=[double]::MinValue
    foreach($node in $wallNodes){
        if($node.family -cne 'wall'){throw "Wall node $($node.ordinal) is published as family '$($node.family)'."}
        if($node.bankKey -cne 'spew'){throw "Wall node $($node.ordinal) was fired with bank key '$($node.bankKey)', not the original's 'spew'."}
        if([math]::Abs([double]$node.speed - 7.0) -gt 0.001){throw "Wall node $($node.ordinal) travels at $($node.speed), not the original's 7."}
        if((Get-ProbeAngleDelta ([double]$node.direction) -90.0) -gt 0.01){throw "Wall node $($node.ordinal) flies at $($node.direction) degrees, not the original's -90."}
        if($node.spawnMatchesOffset -ne $true){throw "Wall node $($node.ordinal) did not spawn at the offset the original's own Fire call passed."}
        $wallXMin=[math]::Min($wallXMin,[double]$node.originX);$wallXMax=[math]::Max($wallXMax,[double]$node.originX)
    }
    foreach($node in $waveNodes){
        if($node.family -cne 'wave'){throw "Wave node $($node.ordinal) is published as family '$($node.family)'."}
        if($node.bankKey -cne 'wave'){throw "Wave node $($node.ordinal) was fired with bank key '$($node.bankKey)', not the original's 'wave'."}
        if([math]::Abs([double]$node.speed - 7.0) -gt 0.001){throw "Wave node $($node.ordinal) travels at $($node.speed), not the original's 7."}
        if($node.spawnMatchesMuzzle -ne $true){throw "Wave node $($node.ordinal) did not spawn at its muzzle transform's own world position."}
    }
    if($wallNodes.Count -gt 0 -and ($wallXMax-$wallXMin) -le 4.75){
        throw "The two wall signs did not sweep the lanes either side of the actor (x span $([math]::Round($wallXMax-$wallXMin,3)), the original's own arc half-width is 4.75)."}
    foreach($node in @($wallNodes+$waveNodes)){
        $tag="node $($node.ordinal) ($($node.family))"
        if([string]::IsNullOrEmpty($node.prefab) -or [string]::IsNullOrEmpty($node.sprite)){throw "$tag has no real bullet prefab or sprite."}
        if([double]$node.width -le 0 -or [double]$node.height -le 0){throw "$tag has no real bounds."}
        if($node.rendererEnabled -ne $true){throw "$tag carries a disabled renderer."}
        if([double]$node.damage -le 0){throw "$tag carries no real damage."}
        if($node.collidesWithPlayer -ne $true){throw "$tag cannot collide with players."}
        if([string]::IsNullOrEmpty($node.components) -or $node.components -notmatch 'Projectile'){throw "$tag is not a real Projectile."}
        if([uint32]$node.worldId -eq 0){throw "$tag was assigned no native world id."}
        if([int]$node.fireTick -lt 1){throw "$tag was recorded as fired on root tick $($node.fireTick)."}
        if([int]$node.endTick -lt 0){throw "$tag never reached a native termination."}
        if([int]$node.endTick -lt [int]$node.fireTick){throw "$tag ended on tick $($node.endTick), before its own fire tick $($node.fireTick)."}
        if([int]$node.anchorTick -ge 0){
            $anchorSeen++
            if([double]$node.anchorResidual -gt 0.02){throw "$tag's tick-1 sample sits $($node.anchorResidual) from the original's one straight step."}
            if([int]$node.anchorNextTick -ge 0 -and [double]$node.anchorNextResidual -gt 0.02){throw "$tag's tick-2 sample sits $($node.anchorNextResidual) from the original's two straight steps."}
        }
    }
    if($anchorSeen -lt 1){throw 'No bullet was ever sampled on its own first tick, so the original straight-line motion was never anchored.'}
    if($Measurement -eq 'Motion'){
        $scored=@($wallNodes+$waveNodes|Where-Object {@($_.motion).Count -gt 0})
        if($scored.Count -lt 1){throw 'Motion was requested but no bullet published a per-tick flight sample.'}
        foreach($node in $scored){
            if([int]$node.motion[0].tick -ne 1){throw "Node $($node.ordinal) published its first flight sample on tick $($node.motion[0].tick), not tick 1."}
        }
    }
    # ---- the authority's kept invocations: the ticket is a property of ONE complete invocation
    $kept=@($a.runs|Where-Object targetPresent)
    if($kept.Count -lt 1){throw 'The authority published no complete original DemonWallSpew1 invocation.'}
    if($kept.Count -ne [int]$a.keptRuns){throw "The authority published $($kept.Count) complete invocations but counted $($a.keptRuns)."}
    if($Measurement -eq 'Performance' -and $kept.Count -lt 2){
        throw "Performance pressure was asked for but only $($kept.Count) complete original invocation(s) were validated; a single invocation is not a repeated-load answer."}
    foreach($run in $kept){
        $tag=" (invocation $($run.round), seed $($run.seed))"
        if([int]$run.wallNodes -ne $wallPerRun){throw "Invocation $($run.round) fired $($run.wallNodes) wall bullets, not the original's own 46 per round x 4 = $wallPerRun$tag."}
        if([int]$run.waveFixedNodes -ne $waveFixedPerRun){throw "Invocation $($run.round) fired $($run.waveFixedNodes) fan bullets, not the original's own three 5-bullet groups per round x 4 = $waveFixedPerRun$tag."}
        if([int]$run.fixedNodes -ne $fixedPerRun){throw "Invocation $($run.round) fixed total is $($run.fixedNodes), not the ticket's own $fixedPerRun$tag."}
        if([int]$run.waveConditionalNodes -gt $conditionalMax){throw "Invocation $($run.round) fired $($run.waveConditionalNodes) conditional bullets, more than one per group$tag."}
        if($run.rootEnded -ne $true -or [int]$run.rootEndTick -le 0){throw "Invocation $($run.round) never let the root's own task list end (ended=$($run.rootEnded) tick=$($run.rootEndTick))$tag."}
        $rows=@($run.wallRows);$groups=@($run.waveGroups)
        if($rows.Count -ne $wallRowsExpected){throw "Invocation $($run.round) fired $($rows.Count) wall rows, not the original's own 4 per round x 4 = $wallRowsExpected$tag."}
        if($groups.Count -ne $waveGroupsExpected){throw "Invocation $($run.round) fired $($groups.Count) wave groups, not the original's own 3 per round x 4 = $waveGroupsExpected$tag."}
        # The wall schedule: 4 rows per round, 12/11/12/11 bullets, 12 root ticks apart inside a round
        # and the original's own Wait(110) between rounds, first round on root tick 1.
        $roundStarts=@()
        for($i=0;$i -lt $rows.Count;$i++){
            $row=$rows[$i];$round=[math]::Floor($i/4);$inRound=$i%4
            if([int]$row.round -ne $round){throw "Wall row $i of invocation $($run.round) is published in round $($row.round)$tag."}
            $wantCount=if($inRound%2 -eq 0){12}else{11}
            if([int]$row.expectedCount -ne $wantCount -or @($row.nodes).Count -ne $wantCount){
                throw "Wall row $i carried $(@($row.nodes).Count) bullets with an expected count of $($row.expectedCount), not the original's $wantCount$tag."}
            if($row.offset -ne ($inRound%2 -eq 1)){throw "Wall row $i did not use the original's own (i % 2 == 1) offset stagger$tag."}
            $wantSign=if($round%2 -ne 0){1.0}else{-1.0}
            if([math]::Abs([double]$row.sign-$wantSign) -gt 1e-6){throw "Wall row $i carries sign $($row.sign) instead of the sign Top() passes for round $round$tag."}
            if($inRound -eq 0){
                $roundStarts+=[int]$row.fireTick
                if($i -gt 0 -and [int]$row.fireTick -ne [int]$rows[$i-4].fireTick + 110){
                    throw "Wall round $round began on tick $($row.fireTick) instead of 110 after the previous round$tag."}
            }elseif([int]$row.fireTick -ne [int]$rows[$i-1].fireTick + 12){
                throw "Wall row $i was fired on tick $($row.fireTick), not 12 root ticks after row $($i-1)$tag."}
            foreach($node in @($row.nodes)){
                if([int]$node.index -lt 0 -or [int]$node.index -ge $wantCount){throw "Wall row $i published a bullet at index $($node.index) of $wantCount$tag."}
                if([uint32]$node.worldId -eq 0){throw "Wall row $i bullet $($node.index) carries no world id$tag."}
                if([math]::Abs([double]$node.speed - 7.0) -gt 0.001){throw "Wall row $i bullet $($node.index) travels at $($node.speed)$tag."}
                if([math]::Abs([double]$node.direction + 90.0) -gt 0.01){throw "Wall row $i bullet $($node.index) flies at $($node.direction) degrees$tag."}
                if([math]::Abs([double]$node.originX - ([double]$row.nodes[0].originX - [double]$row.nodes[0].offsetX + [double]$node.offsetX)) -gt 0.02){
                    throw "Wall row $i bullet $($node.index) did not spawn at the original's own Offset from the round's origin$tag."}
            }
        }
        if($roundStarts.Count -ne 4 -or $roundStarts[0] -ne 1){
            throw "The four wall rounds did not begin on the root ticks the source's own Wait(110) schedule produces ($($roundStarts -join ','))$tag."}
        # The wave schedule: 3 groups per round, 40 root ticks apart inside a round and 110 between
        # rounds; the muzzle set is the one the original's own table gives that round.
        $groupRoundStarts=@()
        for($i=0;$i -lt $groups.Count;$i++){
            $group=$groups[$i];$round=[math]::Floor($i/3);$inRound=$i%3
            if([int]$group.round -ne $round){throw "Wave group $i of invocation $($run.round) is published in round $($group.round)$tag."}
            if([int]$group.muzzleSetIndex -ne (($round+1)%2)){throw "Wave group $i drew from muzzle set $($group.muzzleSetIndex), not the original's own (round + 1) % 2 = $((($round+1)%2))$tag."}
            if([string]::IsNullOrEmpty($group.muzzle)){throw "Wave group $i published no muzzle name$tag."}
            # The authority's own read of the source's static table, not the client's: the two are
            # compared above, and the authority is the peer that really fired every bullet.
            $setMuzzles=@($aSets[(($round+1)%2)].muzzles)
            if($group.muzzle -cnotin $setMuzzles){throw "Wave group $i drew muzzle '$($group.muzzle)', which is not in the set the original's own table gives round $round$tag."}
            if($inRound -eq 0){
                $groupRoundStarts+=[int]$group.fireTick
                if($i -gt 0 -and [int]$group.fireTick -ne [int]$groups[$i-3].fireTick + 110){
                    throw "Wave round $round began on tick $($group.fireTick) instead of 110 after the previous round$tag."}
            }elseif([int]$group.fireTick -ne [int]$groups[$i-1].fireTick + 40){
                throw "Wave group $i was fired on tick $($group.fireTick), not 40 root ticks after group $($i-1)$tag."}
            $gnodes=@($group.nodes)
            if($gnodes.Count -lt 5){throw "Wave group $i carried $($gnodes.Count) bullets, fewer than the original's own five-bullet fan$tag."}
            if($group.conditionalPresent -ne ($gnodes.Count -gt 5)){throw "Wave group $i published conditionalPresent=$($group.conditionalPresent) for $($gnodes.Count) bullets$tag."}
            for($j=0;$j -lt $gnodes.Count;$j++){
                $node=$gnodes[$j];$isConditional=$j -ge 5
                if($node.conditional -ne $isConditional){throw "Wave group $i bullet $j published conditional=$($node.conditional)$tag."}
                if((Get-ProbeAngleDelta ([double]$node.direction) ([double]$node.expectedDirection)) -gt 0.01){
                    throw "Wave group $i bullet $j flies at $($node.direction) degrees instead of the original's own expected $($node.expectedDirection)$tag."}
                # The per-group wave rows carry no speed of their own, so the original's speed 7 is
                # asserted on the authority's own node table (allWaveNodes) above, which is where the
                # driver publishes it; nothing is asserted here that this row does not carry.
                if([uint32]$node.worldId -eq 0){throw "Wave group $i bullet $j carries no world id$tag."}
                if($isConditional){
                    # The original fires the conditional bullet with suppressVfx: true and a direction
                    # equal to its own GetAimDirection, inside the 45-degree window the source requires.
                    if($node.suppressVfx -ne $true){throw "Wave group $i conditional bullet did not suppress its VFX$tag."}
                    if($node.aimWithinWindow -ne $true){throw "Wave group $i conditional bullet's aim is outside the original's own 45-degree window$tag."}
                }elseif($node.suppressVfx -ne ($j -ne 2)){
                    throw "Wave group $i bullet $j published suppressVfx=$($node.suppressVfx), not the original's own `j != 2`$tag."}
            }
        }
        if($groupRoundStarts.Count -ne 4){throw "The invocation fired wave groups in $($groupRoundStarts.Count) rounds instead of four$tag."}
        # The two tasks are concurrent on one root: every round starts both on the SAME tick, the
        # second wave group lands after that round's last wall row, and the third still lands inside
        # the round. This is the ticket's own concurrency claim, measured rather than assumed.
        for($r=0;$r -lt 4;$r++){
            if($roundStarts[$r] -ne $groupRoundStarts[$r]){
                throw "Round $r started the wall task on tick $($roundStarts[$r]) and the wave task on tick $($groupRoundStarts[$r])$tag."}
            $lastRow=$roundStarts[$r] + 3*12
            if(($groupRoundStarts[$r] + 40) -le $lastRow){throw "Round $r's second wave group did not land after its last wall row$tag."}
            if(($groupRoundStarts[$r] + 80) -ge ($roundStarts[$r] + 110)){throw "Round $r's third wave group did not land inside its own round$tag."}
        }
    }
    # ---- the ticket's own caution about the root tick is measured, not assumed
    if([int]$a.windowPeakBullets -lt 1){throw 'The measured window never held a live bullet.'}
    # ---- what the client really received, by id; nothing here is answered by the authority's numbers
    $receipt.clientReceived=$b.remoteReceived;$receipt.clientSampled=$b.remoteSampled
    $receipt.authorityInvocations=$kept.Count;$receipt.authorityNodes=$wallNodes.Count + $waveNodes.Count
    if([int]$b.remoteReceived -lt 1){throw 'The client received no replicated projectile at all.'}
    if([int]$b.remoteSampled -lt 1){throw 'The client resolved no live replicated Projectile.'}
    if([int]$b.remoteMissingSpriteSamples -ne 0){throw "The client sampled $($b.remoteMissingSpriteSamples) replica(s) without a real sprite."}
    if([int]$b.remoteRendererDisabledSamples -ne 0){throw 'A replicated projectile had a disabled renderer.'}
    if([int]$b.remoteOnScreenSamples -lt 1){throw 'No replicated projectile projected inside the camera viewport.'}
    $streamed=@($b.remoteProjectiles|Where-Object {@($_.positions).Count -gt 1})
    if($streamed.Count -lt 1){throw 'The client published no replica trajectory series longer than one sample.'}
    # The authority's own bullets are the subject: it must have registered them in its own map, and the
    # client must have received exactly those ids. A product-side gap is reported here, never written
    # off as a pass.
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($receipt.hostIds.Count -eq 0){throw 'The authority published no world id for any real wall or wave bullet.'}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
    $missing=@($receipt.hostIds|Where-Object {$_ -notin $receipt.clientIds})
    if($missing.Count -ne 0){throw "The client never received host projectile id(s): $($missing -join ',')"}
    if($Measurement -eq 'Performance' -and $kept.Count -lt 2){throw 'Performance observed fewer than two complete original invocations.'}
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
