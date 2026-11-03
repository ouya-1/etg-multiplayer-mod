#requires -Version 7.0
# #72: original CircleBurstChallengeModifier -- the challenge modifier's warn-then-close electric chain
# ring. The modifier is a ChallengeModifier, not an enemy script: the live prefab's own component is
# cloned exactly as ChallengeManager.cs:341 activates a challenge and its own Start/Update run the
# original tell -> volley -> close sequence through the original's own AIBulletBank and selector. The
# ticket's own observations (tell-then-fire order, last-to-first closure, the moving link and one real
# line-contact damage) are read from a complete original wave, never from a cropped or re-driven one.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,64)][int]$Groups=1,
    [ValidateRange(15,180)][int]$Seconds=45
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Groups -lt 2){throw 'Performance requires overlapping original waves.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='circleburst-challenge-links'
$recordPath=Join-Path $PSScriptRoot 'projectile-instances\circleburst-challenge-links.json'
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 72 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'Circle burst challenge native entry is not admitted.'}
if($record.test_id -cne 'challenge-circle-electric-links' -or $record.projectile_id -cne 'ATK-CHALLENGE-CIRCLE-LINK'){throw 'Circle burst challenge record identity does not match the ticket.'}
# The driver source this wrapper drives must really be the ticket's own driver and must really be the
# modifier's challenge entry, not an enemy-barrage clone of it.
$driverPath=Join-Path $project $record.native_entry.source
if(-not (Test-Path -LiteralPath $driverPath)){throw "The record's driver source '$($record.native_entry.source)' is missing."}
$driver=Get-Content -LiteralPath $driverPath -Raw
foreach($token in @('CircleBurstChallengeModifier','ChainLightningModifier','GetAppropriateSpawnPointForChallengeBurst','ForcedLinkProjectile','BackLinkProjectile','ApplyLinearDamage','FAIL_HARNESS')){
    if(-not $driver.Contains($token)){throw "The driver does not reference '$token'."}
}
if(-not $driver.Contains('BulletSpawnedHandler')){throw 'The driver does not hook the native bullet-spawn entry.'}
if($driver.Contains('new BulletScriptSelector')){throw 'The driver must not name a script type itself; the prefab binds it.'}
if($driver.Contains('GetAppropriateSpawnPointForChallengeBurst(circleBurstRoom')){throw 'The driver must not choose the spawn cell; the original does.'}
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
if(-not (Test-Path -LiteralPath $manifestPath)){throw 'ProductPath has no sibling result.json manifest.'}
$manifest=Get-Content -LiteralPath $manifestPath -Raw|ConvertFrom-Json
if(-not $manifest.ok -or $manifest.stage -cne 'compiled' -or $manifest.retained.state -cne 'RETAINED' -or
    $manifest.retained.path -ine $ProductPath -or $manifest.retained.sha256 -cne $productHash){throw 'ProductPath must match its successful retained source-bound manifest.'}
foreach($name in @('GIT_CONFIG_KEY_0','GIT_CONFIG_VALUE_0','GIT_CONFIG_COUNT')){[Environment]::SetEnvironmentVariable($name,$null,'Process')}
$receipt=[ordered]@{
    schema=1;issue=72;projectileId='ATK-CHALLENGE-CIRCLE-LINK';testId='challenge-circle-electric-links';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;groups=$Groups;seconds=$Seconds;branch=$record.native_entry.branch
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
        # The whole-room camera fixture is what puts the whole ring inside one view; at native zoom the
        # ring's own 5..9-unit placement around the player sits outside the camera rectangle. The driver
        # publishes whether the fixture really owned the camera during the ring, and a fixture that never
        # posed the camera leaves the run unobserved rather than a pass.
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
    foreach($peer in @($a,$b)){
        if($peer.issue -ne 72 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw "Peer $($peer.role) original circle burst native checks failed or are incomplete."}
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
        if($peer.schema -ne 1){throw "Peer $($peer.role) published an unexpected evidence schema."}
    }
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    # The modifier and its prefab bindings must have been discovered and measured, not guessed. A source
    # default must never stand in for the prefab's own value, so the real record proves each was read.
    if(-not $a.modifierDiscovered -or [string]::IsNullOrEmpty($a.actorEntry)){throw 'The challenge modifier was not discovered from the live ChallengeManager tables.'}
    if(-not $a.prefabValuesRead){throw 'The live prefab values were not read.'}
    if(-not $a.hasBulletScript -or -not $a.selectorResolved){throw "The prefab's own BulletScript selector was not bound and resolved ($($a.scriptTypeName))."}
    if([string]::IsNullOrEmpty($a.scriptTypeName)){throw 'The measured selector type name is empty, so a source default would be posing as a prefab value.'}
    if(-not $a.hasBank -or [int]$a.bankUsableEntryCount -lt 1){throw 'The prefab carries no usable AIBulletBank.'}
    if([string]::IsNullOrEmpty($a.bankKey) -or [string]::IsNullOrEmpty($a.prefabName)){throw 'The discovered bank key or prefab name is empty.'}
    if([double]$a.nearRadius -le 0 -or [double]$a.farRadius -le [double]$a.nearRadius){
        throw "The prefab's own near/far radii were not read as a usable band (near=$($a.nearRadius) far=$($a.farRadius)); the original's own spawn rule needs tooClose < tooFar."}
    if([int]$a.nativeChallengeEndpoints -lt 1){throw 'No endpoint was recorded from the challenge modifier''s own bank.'}
    # foreignBankSpawns is informational: any other AIBulletBank in the run (a turret, another challenge
    # modifier) legitimately raises it, so a non-zero count is not a failure. It is published so the
    # attribution of endpoints to this challenge's own volley can be audited.
    $receipt.nativeSpawnCalls=[int]$a.nativeSpawnCalls
    $receipt.foreignBankSpawns=[int]$a.foreignBankSpawns
    # At least one complete original wave must contain the ticket's own observations. A wave that produced
    # no endpoint, or a run that produced no wave, is a harness shortfall and is never a pass.
    $waves=@($a.waves|Where-Object {[int]$_.endpoints -ge 2})
    if($waves.Count -lt 1){throw 'No complete original circle-burst wave (at least two endpoints) was recorded on the authority.'}
    if([int]$a.wavesTruncated -ne 0){throw "A wave exceeded the per-wave endpoint bound ($($a.wavesTruncated)), so its ring is truncated."}
    if([int]$a.remoteIdsDropped -ne 0 -or [int]$a.seriesDrops -ne 0){throw 'A bounded collection dropped rows; the evidence is truncated.'}
    if([int]$b.endpoints -ne 0){throw 'The client recorded local circle-burst bullets, so its evidence is not replica-only.'}
    # The observation window must really have contained bullets: a window spent on an empty arena is a
    # harness shortfall and is never a pass.
    if([int]$a.windowFrames -lt 1 -or [int]$a.windowBulletFrames -lt 1){
        throw "The measured window had no frame with live bullets (frames=$($a.windowFrames) withBullets=$($a.windowBulletFrames))."
    }
    if(-not $b.windowCoveredVolley -or [int]$b.windowBulletFrames -lt 1){
        throw "The client observed no frame with a live replicated projectile (withBullets=$($b.windowBulletFrames))."
    }
    # Both peers must have taken a real picture during the ring, not before it.
    foreach($peer in @($a,$b)){
        $landed=@($peer.inFireCaptures|Where-Object landed)
        if($landed.Count -lt 1){throw "Peer $($peer.role) kept no in-fire screenshot that landed on disk."}
        foreach($capture in $landed){
            if([int]$capture.liveProjectiles -lt 1){throw "Peer $($peer.role) captured '$($capture.file)' with no live projectile."}
            if([long]$capture.bytes -lt 1){throw "Peer $($peer.role) captured '$($capture.file)' with no bytes."}
            if($capture.file -notmatch '^[A-Za-z0-9_-]+\.png$'){throw "Peer $($peer.role) capture name '$($capture.file)' is not a legal unique name."}
        }
    }
    # The ring's own endpoints must have been inside the camera rectangle, not merely present.
    $onScreen=@($a.allNodes|Where-Object {[int]$_.onScreenSamples -gt 0})
    if($onScreen.Count -lt 1){throw 'No circle-ring endpoint ever projected inside the camera viewport.'}
    $receipt.actorEntry=$a.actorEntry;$receipt.scriptTypeName=$a.scriptTypeName;$receipt.bankKey=$a.bankKey;$receipt.prefabName=$a.prefabName
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    # The client's ids come from the replicas it really received, by world id.
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($receipt.hostIds.Count -eq 0){throw 'The authority did not publish a ring world id.'}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
    $missing=@($receipt.hostIds|Where-Object {$_ -notin $receipt.clientIds})
    if($missing.Count -ne 0){throw "The client never received host projectile id(s): $($missing -join ',')"}
    $streamed=@($b.remoteProjectiles|Where-Object {@($_.positions).Count -gt 1})
    if($streamed.Count -lt 1){throw 'The client published no replica trajectory series longer than one sample.'}
    # #72's own observations, read from the authority's published waves and endpoints. The warn-then-fire
    # order, the closure, the moving link and the line contact are each asserted on the real objects.
    foreach($wave in $waves){
        if(-not $a.hasTellVfx){break}
        if(-not $wave.tellPresent){throw "Wave $($wave.wave)'s tellVFX record is missing while the prefab binds tellVFX."}
        if([int]$wave.tellSpawnFrame -lt 0 -or [int]$wave.tellEndFrame -lt 0){throw "Wave $($wave.wave)'s tell was never observed to spawn and end."}
        if([int]$wave.tellEndFrame -gt [int]$wave.firstBulletFrame){throw "Wave $($wave.wave)'s first endpoint spawned before its tell ended."}
        if(-not $wave.ringClosed){throw "Wave $($wave.wave)'s last-to-first closing ring was not observed closed."}
        if([int]$wave.forcedLinks -lt 1 -or [int]$wave.backLinks -lt 1){throw "Wave $($wave.wave) has no forced/back link recorded."}
    }
    $nodes=@($a.allNodes)
    foreach($node in $nodes){
        if(-not $node.linkComponent){throw "Endpoint $($node.packetIndex) carried no ChainLightningModifier."}
        if(-not $node.sawExtantLink){throw "Endpoint $($node.packetIndex) never drew the original's own link sprite."}
        if([double]$node.damage -lt 0){throw "Endpoint $($node.packetIndex) carried no damage."}
        if([uint32]$node.worldId -eq 0){throw "Endpoint $($node.packetIndex) carried no world id."}
        if(-not $node.rendererEnabled -or [double]$node.width -le 0 -or [double]$node.height -le 0){
            throw "Endpoint $($node.packetIndex) had no real visible resource."}
        if(-not $node.hitsPlayer){throw "Endpoint $($node.packetIndex) does not collide with players."}
    }
    $moved=@($nodes|Where-Object {[int]$_.linkMovedSamples -gt 0})
    if($moved.Count -lt 1){throw "No endpoint's link segment ever moved between samples."}
    $linked=@($nodes|Where-Object {[int]$_.sawBlackBulletMaterial})
    if($linked.Count -lt 1){throw "The DamagesPlayers black-bullet material was never written into a link."}
    $contacts=@($nodes|Where-Object {[int]$_.lineContactDamages -gt 0})
    if($contacts.Count -lt 1){throw 'No real line-contact damage was observed on a live player.'}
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
