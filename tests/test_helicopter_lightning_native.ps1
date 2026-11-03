#requires -Version 7.0
# #70: original HelicopterLightning1 / its recursive short-lived LightningBullet nodes.
# The root fires six nodes; every node fires at most one same-class child from its own Top(), so
# this ticket is about the CHAIN, not about a single bullet. The actor and its AIBulletBank are
# discovered at runtime from the live EnemyDatabase by the prefab's own Helicopter components, and
# the bullet key the ORIGINAL itself uses is the bank's own default resolution (the original passes
# a null bank name) -- no key is invented from the "Lightning" name and no GUID is guessed. The
# ticket's own observations (chain propagation, the two-tick cadence, the recursion counter, the
# turn/sign hand-off, the true-position geometry, the truncation paths and the 32-tick lifetime) are
# read from a complete original invocation, never from a cropped or re-driven one.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,64)][int]$Groups=1,
    [ValidateRange(15,90)][int]$Seconds=25
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Groups -lt 2){throw 'Performance requires overlapping original invocations.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='helicopter-lightning-chain'
$recordPath=Join-Path $PSScriptRoot 'projectile-instances\helicopter-lightning-chain.json'
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 70 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'Helicopter lightning native entry is not admitted.'}
if($record.test_id -cne 'helicopter-lightning-nodes' -or $record.projectile_id -cne 'PRJ-BOSS-HELICOPTER-LIGHTNING'){throw 'Helicopter lightning record identity does not match the ticket.'}
# The driver source this wrapper drives must really be the ticket's own driver and must really drive
# the original recursive node class, not an invented stand-in.
$driverPath=Join-Path $project $record.native_entry.source
if(-not (Test-Path -LiteralPath $driverPath)){throw "The record's driver source '$($record.native_entry.source)' is missing."}
$driver=Get-Content -LiteralPath $driverPath -Raw
foreach($token in @('HelicopterLightning1','LightningBullet','m_maxRemainingBullets','m_timeSinceLastTurn','m_truePosition','IsPointInTile','QuantizeFloat','FAIL_HARNESS')){
    if(-not $driver.Contains($token)){throw "The driver does not reference '$token'."}
}
if(-not $driver.Contains('OnBulletSpawned')){throw 'The driver does not hook the native bullet-spawn entry.'}
# The original's node class is PRIVATE and nested: the driver must resolve it at runtime rather than
# compile against it, and it must never construct a node or fire one itself.
if(-not $driver.Contains('AccessTools.Inner(typeof(HelicopterLightning1), "LightningBullet")')){throw 'The driver does not resolve the original private node type at runtime.'}
if($driver -match 'new\s+HelicopterLightning1'){throw 'The driver must not construct the original script type itself.'}
if($driver -match 'new\s+LightningBullet'){throw 'The driver must not construct the original node type itself.'}
$Out=[IO.Path]::GetFullPath($Out)
$build=[IO.Path]::GetFullPath((Join-Path $project 'build'))+'\'
if(-not $Out.StartsWith($build,[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)){throw 'Output must be a fresh build child.'}
$ancestor=[IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while($null -ne $ancestor){if($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Output has a reparse ancestor.'};$ancestor=$ancestor.Parent}
if(Get-Process -Name EtG -ErrorAction SilentlyContinue){throw 'Existing game; nothing launched.'}
# -Seconds is the PER-ROUND duration, not one global run budget: one complete original invocation may
# own at most Seconds of round time (the driver's own round coroutine cap), the whole round sequence gets
# Groups x Seconds, and setupMargin covers game start, barriers, the measured window and the save/teardown
# audit. The driver receives the same arithmetic for its round budget (published as roundSeconds /
# roundBudgetSeconds) and this receipt records it, so a Performance run of eight groups really runs all
# eight rounds instead of being cut off after the first one by a single 25s deadline.
$globalBudgetSeconds=[int]$Groups*[int]$Seconds
$setupMarginSeconds=180
$timeoutSeconds=[Math]::Max(360,$globalBudgetSeconds+$setupMarginSeconds)
$pwsh='C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$ProductPath=(Resolve-Path -LiteralPath $ProductPath).Path
$productHash=(Get-FileHash -LiteralPath $ProductPath).Hash
$manifestPath=Join-Path (Split-Path $ProductPath -Parent) 'result.json'
if(-not (Test-Path -LiteralPath $manifestPath)){throw 'ProductPath has no sibling result.json manifest.'}
$manifest=Get-Content -LiteralPath $manifestPath -Raw|ConvertFrom-Json
if(-not $manifest.ok -or $manifest.stage -cne 'compiled' -or $manifest.retained.state -cne 'RETAINED' -or
    $manifest.retained.path -ine $ProductPath -or $manifest.retained.sha256 -cne $productHash){throw 'ProductPath must match its successful retained source-bound manifest.'}
foreach($name in @('GIT_CONFIG_KEY_0','GIT_CONFIG_VALUE_0','GIT_CONFIG_COUNT')){[Environment]::SetEnvironmentVariable($name,$null,'Process')}
$receipt=[ordered]@{
    schema=1;issue=70;projectileId='PRJ-BOSS-HELICOPTER-LIGHTNING';testId='helicopter-lightning-nodes';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;groups=$Groups;seconds=$Seconds;roundSeconds=$Seconds;roundBudgetSeconds=$globalBudgetSeconds;setupMarginSeconds=$setupMarginSeconds;branch=$record.native_entry.branch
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
        # The chain is short-lived and drifts across the room, so the whole-room camera fixture is what
        # puts a whole chain inside one view; at native zoom the nodes leave the camera rectangle. The
        # driver publishes whether the fixture really owned the camera while the chains ran, and a
        # fixture that never posed the camera leaves the run unobserved rather than a pass.
        '-ClockSource','product','-CameraView','room','-GraphicsBackend','native',
        '-GraphicsThreading','default','-ScreenshotCapture','unity','-TimeoutSeconds',$timeoutSeconds)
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
        if($peer.issue -ne 70 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw "Peer $($peer.role) original helicopter lightning native checks failed or are incomplete."}
        if(-not $peer.passed){throw "Peer $($peer.role) native run did not pass: status=$($peer.status) $($peer.harnessReason)"}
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
        if($peer.uncovered -or @($peer.uncoveredItems).Count -ne 0){
            throw "Peer $($peer.role) left the ticket's own boundaries uncovered: $((@($peer.uncoveredItems)) -join '; ')"
        }
        if($peer.schema -ne 1){throw "Peer $($peer.role) published an unexpected evidence schema."}
        # A bounded collection that refused rows is a truncation, and a truncated list must never be
        # read as a complete one. The driver routes each of these to its unobserved list as well, so
        # these assertions make the truncation visible on its own in the receipt.
        if([int]$peer.nodeCapDropped -ne 0){throw "Peer $($peer.role) refused $($peer.nodeCapDropped) node(s) at its own cap; the chain evidence is truncated."}
        if([int]$peer.motionRowsDropped -ne 0){throw "Peer $($peer.role) refused $($peer.motionRowsDropped) per-tick row(s); a node's motion series is truncated."}
        if([int]$peer.remoteRowsDropped -ne 0 -or [int]$peer.remoteIdCapDropped -ne 0){throw "Peer $($peer.role) refused replica rows; the received-id evidence is truncated."}
        if([int]$peer.remoteSampleDropped -ne 0){throw "Peer $($peer.role) refused $($peer.remoteSampleDropped) replica position sample(s); a replica series is truncated."}
    }
    # #70 momus-70 B 判定：plumbing 端的墓碑/晚到 create 计数必须两端都发布，否则本轮不能算通过。
    if([string]::IsNullOrEmpty($a.projectileTombstoneCounters) -or [string]::IsNullOrEmpty($b.projectileTombstoneCounters)){throw 'Peer evidence is missing the projectile tombstone/late-create counters.'}
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    # The bearer actor and the key the ORIGINAL itself uses must have been discovered from the live
    # database and from the bank's own default resolution, not guessed from the "Lightning" name.
    if($a.bankScanned -lt 1 -or $a.bankMatches -lt 1 -or [string]::IsNullOrEmpty($a.actorEntry)){throw 'The original actor/bank was not discovered from the live database.'}
    if($a.resolvedBankKey -cne 'default' -or -not $a.originalPassesNoBankKey){throw "The original passes no bank key, so the resolved key must be the literal default (got '$($a.resolvedBankKey)')."}
    if([string]::IsNullOrEmpty($a.resolvedBankEntry) -or [string]::IsNullOrEmpty($a.resolvedBullet)){throw 'The bank resolved no real default entry or prefab.'}
    if([string]::IsNullOrEmpty($a.targetType)){throw 'The original private node type was never resolved at runtime.'}
    # At least one complete original invocation must carry the ticket's own chaining. An invocation
    # that produced no six-root chain, or a run that produced no invocation, is a harness shortfall and
    # is never a pass.
    $kept=@($a.rounds|Where-Object {[int]$_.chainCount -ge [int]$a.rootNodes})
    if($kept.Count -lt 1){throw 'No complete original invocation fired its own six root nodes on the authority.'}
    # The Motion observation keeps exactly one complete invocation, and the driver may search the
    # published seed list to find one that really exercised BOTH of the original's own truncation paths
    # (spawn-point-in-tile and immediate OverlapCast). The search is bounded and published here; it never
    # adds rounds to the evidence and never relaxes the uncovered gate enforced further below.
    if($a.measurement -eq 'Motion'){
        $trialSeeds=@($a.motionTrialSeeds)
        if($trialSeeds.Count -lt 1){throw 'Motion published no bounded seed-search ledger.'}
        if([int]$a.motionKeptSeed -lt 1){throw 'Motion recorded no kept seed.'}
        if($trialSeeds -notcontains [int]$a.motionKeptSeed){throw 'The Motion kept seed is not in the published trial list.'}
        if($kept.Count -ne 1){throw "Motion must keep exactly one complete invocation (kept=$($kept.Count))."}
        if(@($a.rounds).Count -ne 1){throw "Motion published $(@($a.rounds).Count) rounds; discard attempts must not be evidence."}
        if([int]$a.motionTrialsDiscarded -ne ($trialSeeds.Count - 1)){throw 'The Motion trial ledger and the kept round disagree.'}
    }
    # -Seconds is per-round on both sides: the driver must have received exactly Seconds per round and a
    # round budget of Groups x Seconds, and a Performance run must have really kept all Groups complete
    # rounds (the driver's own loop fails as a harness shortfall otherwise, but the receipt says it too).
    if([int]$a.roundSeconds -ne [int]$Seconds -or [int]$a.roundBudgetSeconds -ne $globalBudgetSeconds){
        throw "The driver's round budget ($($a.roundSeconds)s x $($a.groups) = $($a.roundBudgetSeconds)s) does not match the wrapper's per-round interpretation ($Seconds s x $Groups = $globalBudgetSeconds s)."
    }
    if($Measurement -eq 'Performance' -and $kept.Count -ne [int]$Groups){
        throw "Performance must keep all $Groups complete rounds (kept=$($kept.Count))."
    }
    if([int]$a.nodesCreated -lt 1 -or [int]$a.nodesEnded -lt 1){throw 'The authority recorded no original node at all.'}
    if([int]$a.nodesCreated -gt [int]$a.nodeCap){throw "The recorded node population exceeded the driver's own cap ($($a.nodesCreated) > $($a.nodeCap))."}
    if([int]$a.unbound -ne 0 -or [int]$a.duplicates -ne 0){throw "The driver could not attribute $($a.unbound) spawn(s) or recorded $($a.duplicates) duplicate(s) at the authority."}
    # The ticket's theme is the CHAIN: a run in which no chain ever propagated past its root cannot
    # speak for the recursive behaviour at all, and says so instead of passing on a lone node.
    if([int]$a.longestChain -lt 2){throw "No chain ever propagated to a second node (longest=$($a.longestChain)); the recursive behaviour was never observed."}
    if([int]$a.shortestChain -lt 1){throw 'A recorded chain carried no node.'}
    # The client must not execute its own copy of the original root.
    if([int]$b.nodesCreated -ne 0 -or [int]$b.roundsRun -ne 0){throw 'The client recorded local original nodes, so its evidence is not replica-only.'}
    # The observation window must really have contained nodes: a window spent on an empty arena is a
    # harness shortfall and is never a pass.
    if([int]$a.windowFrames -lt 1 -or [int]$a.windowBulletFrames -lt 1){
        throw "The measured window had no frame with live nodes (frames=$($a.windowFrames) withNodes=$($a.windowBulletFrames))."
    }
    if(-not $b.windowCoveredNodes -or [int]$b.windowBulletFrames -lt 1){
        throw "The client observed no frame with a live replicated node (withNodes=$($b.windowBulletFrames))."
    }
    # Both peers must have taken a real picture during the chains, not before them.
    foreach($peer in @($a,$b)){
        $landed=@($peer.inFireCaptures|Where-Object landed)
        if($landed.Count -lt 1){throw "Peer $($peer.role) kept no in-fire screenshot that landed on disk."}
        foreach($capture in $landed){
            if([int]$capture.liveProjectiles -lt 1){throw "Peer $($peer.role) captured '$($capture.file)' with no live projectile."}
            if([long]$capture.bytes -lt 1){throw "Peer $($peer.role) captured '$($capture.file)' with no bytes."}
            if($capture.file -notmatch '^[A-Za-z0-9_-]+\.png$'){throw "Peer $($peer.role) capture name '$($capture.file)' is not a legal unique name."}
        }
    }
    $nodes=@($a.rounds|ForEach-Object{$_.chains}|ForEach-Object{$_.nodes})
    if($nodes.Count -lt 1){throw 'The authority published no node at all.'}
    # The nodes must have been inside the camera rectangle, not merely present.
    $onScreen=@($nodes|Where-Object {[int]$_.onScreenSamples -gt 0})
    if($onScreen.Count -lt 1){throw 'No lightning node ever projected inside the camera viewport.'}
    $receipt.actorEntry=$a.actorEntry;$receipt.bankMatches=$a.bankMatches;$receipt.bankScanned=$a.bankScanned
    $receipt.resolvedBankEntry=$a.resolvedBankEntry;$receipt.resolvedBullet=$a.resolvedBullet
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    # The client's ids come from the replicas it really received, by world id.
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($receipt.hostIds.Count -eq 0){throw 'The authority did not publish a node world id.'}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
    # A node created and destroyed inside the same tick (spawnTick==endTick) never reaches the replica
    # stream: the original's own DieInAir-at-birth path ends it before any copy can be sampled. Its
    # absence on the client is physics, not a sync defect, so it is listed separately and the
    # cross-peer coverage gate applies only to nodes with lifetime >= 1 tick. The zero-lifetime nodes
    # still need host-side creation/destruction evidence, which the per-node loop below reads.
    $zeroNodes=@($nodes|Where-Object {[int]$_.endTick -ge 0 -and [int]$_.spawnTick -eq [int]$_.endTick})
    $receipt.zeroLifetimeIds=@($zeroNodes|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $receipt.zeroLifetimeCount=$receipt.zeroLifetimeIds.Count
    $declaredZero=@($a.zeroLifetimeIds|ForEach-Object {[uint32]$_}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if((@($declaredZero) -join ',') -cne (@($receipt.zeroLifetimeIds) -join ',')){
        throw "The driver's zero-lifetime id list ($(@($declaredZero) -join ',')) disagrees with the per-node evidence ($(@($receipt.zeroLifetimeIds) -join ','))"}
    foreach($zero in $zeroNodes){
        if([uint32]$zero.worldId -eq 0 -or [int]$zero.spawnTick -lt 0 -or [int]$zero.endTick -lt 0 -or
            [string]::IsNullOrEmpty($zero.nativeTermination) -or [string]::IsNullOrEmpty($zero.truncation)){
            throw "A zero-lifetime node has no host-side create/destroy evidence (worldId=$($zero.worldId) spawnTick=$($zero.spawnTick) endTick=$($zero.endTick) termination='$($zero.nativeTermination)' truncation='$($zero.truncation)')"}
    }
    $receipt.zeroLifetimeEvidence=@($zeroNodes|ForEach-Object {
        $zeroId=[uint32]$_.worldId
        [ordered]@{worldId=$zeroId;depth=[int]$_.depth;spawnTick=[int]$_.spawnTick;endTick=[int]$_.endTick
            lifetimeTicks=[int]$_.endTick-[int]$_.spawnTick;nativeTermination=[string]$_.nativeTermination
            truncation=[string]$_.truncation;hostCreated=([int]$_.spawnTick -ge 0);hostEnded=([int]$_.endTick -ge 0)
            clientNotVisible='expected(0-lifetime)';clientVisibleActual=($zeroId -in $receipt.clientIds)}})
    $receipt.zeroLifetimeClientNotVisible='expected(0-lifetime)'
    $receipt.zeroLifetimeClientVisibleActual=@($receipt.zeroLifetimeIds|Where-Object {$_ -in $receipt.clientIds})
    # The cross-peer coverage requirement now applies only to nodes a client could physically see.
    $liveHostIds=@($receipt.hostIds|Where-Object {$_ -notin $receipt.zeroLifetimeIds})
    $receipt.liveHostIdCount=$liveHostIds.Count
    $receipt.clientCoveredLiveIdCount=@($liveHostIds|Where-Object {$_ -in $receipt.clientIds}).Count
    $missing=@($liveHostIds|Where-Object {$_ -notin $receipt.clientIds})
    if($missing.Count -ne 0){throw "The client never received host projectile id(s) with lifetime >= 1 tick: $($missing -join ',')"}
    $streamed=@($b.remoteProjectiles|Where-Object {@($_.positions).Count -gt 1})
    if($streamed.Count -lt 1){throw 'The client published no replica trajectory series longer than one sample.'}
    # The recursion's own arithmetic. Every node is a node of a real chain, so each one is asserted on
    # its own recorded state: provenance (no invented bank key), the counter carried down the chain,
    # the two-tick cadence, the geometry and the terminations.
    $depthLimit=[int]$a.chainNodeCeiling-1
    foreach($node in $nodes){
        if([int]$node.worldId -eq 0){throw "Node depth $($node.depth) carried no world id."}
        if(-not $node.rendererEnabled -or [double]$node.width -le 0 -or [double]$node.height -le 0){
            throw "Node depth $($node.depth) had no real visible resource."}
        if([double]$node.damage -le 0 -or -not $node.collidesWithPlayer){throw "Node depth $($node.depth) carried no damage or no player collision."}
        if([int]$node.endTick -lt 0 -or [string]::IsNullOrEmpty($node.nativeTermination)){throw "Node depth $($node.depth) never reached a native termination."}
        if($node.truncation -ceq 'unclassified'){throw "Node depth $($node.depth) ended through no known original path."}
        # The original names no bank key; the entry it really used is the bank's own default resolution.
        if($null -ne $node.bankKey){throw "Node depth $($node.depth) carried a bank key the original never passes ('$($node.bankKey)')."}
        if([string]::IsNullOrEmpty($node.resolvedBankEntry) -or [string]::IsNullOrEmpty($node.resolvedBullet)){throw "Node depth $($node.depth) resolved no real bank entry or prefab."}
        if(-not $node.scriptReadable){throw "Node depth $($node.depth)'s private chain state was never readable."}
        if([int]$node.spawnTick -ne 0){throw "Node depth $($node.depth) was not born at its own tick 0."}
        if([double]$node.scriptMaxRemaining -ne [double]($depthLimit-[int]$node.depth)){
            throw "Node depth $($node.depth) carried maxRemainingBullets $($node.scriptMaxRemaining), not the original's own decrement from $depthLimit."}
        # The node never advances: Fire(Offset, Bullet) leaves Direction and Speed at their defaults.
        if([double]$node.positionDriftWorst -gt 0.0001){throw "Node depth $($node.depth) drifted from its spawn point by $($node.positionDriftWorst)."}
        if([int]$node.depth -eq 0){
            if([int]$node.parentTick -ne 0){throw 'A root node was not fired inside the root script''s own first DoTick.'}
        }else{
            if([int]$node.parentTick -ne [int]$a.chainWaitTicks){
                throw "Node depth $($node.depth) was fired at parent tick $($node.parentTick), not the original's own $($a.chainWaitTicks)."}
            if([double]$node.trueResidual -gt 0.001){throw "Node depth $($node.depth)'s true position disagrees with the original's own 0.8 advance (residual $($node.trueResidual))."}
            if([double][math]::Abs([double]$node.lateral) -gt 0.301){throw "Node depth $($node.depth)'s lateral draw $($node.lateral) left the original's own +-0.3."}
        }
    }
    # The truncation ledger must add up: every ended node is in exactly one category.
    $ledger=[int]$a.scriptVanishCount+[int]$a.overlapCastCount+[int]$a.tileCollisionCount+[int]$a.rigidbodyCollisionCount+[int]$a.unclassifiedCount
    if($ledger -ne [int]$a.nodesEnded){throw "The truncation ledger ($ledger) does not account for every ended node ($($a.nodesEnded))."}
    if([int]$a.unclassifiedCount -ne 0){throw "$($a.unclassifiedCount) node(s) ended through no known original path."}
    if([int]$a.unterminatedCount -ne 0){throw "$($a.unterminatedCount) node(s) never reached a native termination."}
    # The original's own scripted lifetime: a node that lives its own script ends at tick 32 in both
    # Wait(2) and Wait(30), because the counter carries down the chain, every node carries the
    # original's own MaxBulletDepth minus its depth. A run in which no node ever lived its full life
    # cannot confirm the script's own Vanish path and says so instead of passing on an early truncation.
    if([int]$a.nodeLifetimeTick -ne 32){throw "The driver's node lifetime ($($a.nodeLifetimeTick)) is not the original's own 2+30."}
    if([int]$a.scriptVanishCount -lt 1){throw 'No node ever lived the original''s own full Wait(2)..Wait(30)..Vanish lifetime.'}
    if([double]$a.trueResidualWorst -gt 0.001){throw "The worst true-position residual ($($a.trueResidualWorst)) disagrees with the original's own geometry."}
    if([double]$a.lateralWorst -gt 0.301){throw "The worst lateral draw ($($a.lateralWorst)) left the original's own +-0.3."}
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
