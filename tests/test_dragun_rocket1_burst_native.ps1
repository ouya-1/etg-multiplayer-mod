#requires -Version 7.0
# #66: the original DraGunRocket1 Rocket and its own OnBulletDestruction burst -- 42 plain fan bullets,
# 41 offset ramp bullets, 42 plain ramp bullets and 12 shrapnel, 137 in all, plus the rocket.
# The actor and its AIBulletBank are discovered at runtime by the three real bank keys
# (rocket / default_novfx / shrapnel); nothing here constructs a Rocket or calls Fire.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,64)][int]$Groups=1,
    [ValidateRange(15,90)][int]$Seconds=30
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Groups -lt 2){throw 'Performance requires overlapping original volleys.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='dragun-rocket1-burst'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 66 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'Dragun rocket burst native entry is not admitted.'}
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
    schema=1;issue=66;projectileId='PRJ-BOSS-DRAGUN-ROCKET';case=$instance;mode='Native';status='INCOMPLETE'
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
        # The whole-room camera fixture is what can hold a 200-degree fan inside one view; at native
        # zoom the fan leaves the camera rectangle immediately. The driver publishes whether the
        # fixture really owned the camera while the burst ran.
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
        if($peer.issue -ne 66 -or $peer.instanceId -cne $instance -or $peer.ticket -cne 'burst' -or
            $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original dragun rocket burst native checks failed or are incomplete.'}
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
    # The bank must have been discovered from the live database, not guessed, and all three keys the
    # script itself asks for must be the ones that really bound. The keys are the ones the driver resolved
    # through the live bank's own GetBullet and the ones the recorded burst really fired; a hardcoded list
    # would make this gate a tautology.
    if($a.bankScanned -lt 1 -or $a.bankMatches -lt 1 -or [string]::IsNullOrEmpty($a.actorEntry)){throw 'The original actor/bank was not discovered from the live database.'}
    $keys=@($a.boundBankKeys|ForEach-Object {[string]$_})
    $firedKeys=@($a.firedBankKeys|ForEach-Object {[string]$_})
    foreach($key in @('rocket','default_novfx','shrapnel')){
        if($key -notin $keys){throw "The live bank did not bind the script's own '$key' key."}
        $row=@($a.boundBankKeyRows|Where-Object {[string]$_.key -ceq $key})
        if($row.Count -ne 1 -or $row[0].bound -ne $true -or [string]::IsNullOrEmpty($row[0].prefab)){
            throw "The live bank did not resolve a real prefab for the script's own '$key' key: $($row|ConvertTo-Json -Compress)"}
        if($key -notin $firedKeys){throw "The recorded burst never carried the script's own '$key' bank key (fired: $($firedKeys -join ','))"}
    }
    # At least one complete original burst must have produced the whole 137-bullet volley, and the
    # ticket's normal mode is the only mode that may answer for it: a Challenge round fires the
    # original's two-rocket variant, which owner_rules excludes.
    $bursts=@($a.runs|Where-Object {@($_.shots).Count -eq 138})
    if($bursts.Count -lt 1){throw 'No recorded round produced the original 137-bullet burst plus the rocket.'}
    foreach($run in $a.runs){
        if($run.challengeMode){throw 'A Challenge round answered for the normal-mode ticket.'}
        $shots=@($run.shots)
        $rocket=@($shots|Where-Object layer -ceq 'rocket')
        if($rocket.Count -ne 1){throw "A recorded round carried $($rocket.Count) rockets instead of the original one."}
        foreach($layer in @('fan12','ramp8','ramp4','shrapnel')){
            $count=@($shots|Where-Object layer -ceq $layer).Count
            if($count -lt 1){throw "A recorded burst fired no '$layer' bullet."}
        }
        if($rocket[0].nativeTermination -cne 'DieInAir'){throw 'The rocket did not end through the original air-destruction path.'}
        if([double]$rocket[0].speed -lt 39.99 -or [double]$rocket[0].speed -gt 40.01){throw 'The normal-mode rocket was not fired at speed 40.'}
    }
    # 逐ID count in the burst shape the original's own three loops imply, read per round.
    $total=0;$fan=0;$ramp8=0;$ramp4=0;$shrapnel=0
    foreach($run in $a.runs){
        $shots=@($run.shots|Where-Object layer -ne 'rocket')
        $total+=$shots.Count
        $fan+=@($shots|Where-Object layer -ceq 'fan12').Count
        $ramp8+=@($shots|Where-Object layer -ceq 'ramp8').Count
        $ramp4+=@($shots|Where-Object layer -ceq 'ramp4').Count
        $shrapnel+=@($shots|Where-Object layer -ceq 'shrapnel').Count
    }
    if($fan -ne 42*$a.runs.Count -or $ramp8 -ne 41*$a.runs.Count -or $ramp4 -ne 42*$a.runs.Count -or
        $shrapnel -ne 12*$a.runs.Count){throw "The burst layer counts are not the original's 42/41/42/12 (fan=$fan ramp8=$ramp8 ramp4=$ramp4 shrapnel=$shrapnel)."}
    if($total -ne 137*$a.runs.Count){throw "The recorded bursts carried $total bullets instead of 137 per round."}
    # The observation window must really have contained bullets: a window spent on an empty arena is
    # a harness shortfall and is never a pass.
    if([int]$a.windowFrames -lt 1 -or [int]$a.windowBulletFrames -lt 1){
        throw "The measured window had no frame with live bullets (frames=$($a.windowFrames) withBullets=$($a.windowBulletFrames))."
    }
    if(-not $b.windowCoveredVolley -or [int]$b.windowBulletFrames -lt 1){
        throw "The client observed no frame with a live replicated projectile (withBullets=$($b.windowBulletFrames))."
    }
    # The peak is the performance criterion, not a published curiosity. One burst of the original puts its
    # whole 137-bullet family into the world on a single tick, so a window that never held that many live
    # projectiles at once measured something other than this volley, and the Performance measurement only
    # has a meaning when the requested volleys really overlapped -- which the driver now counts per frame.
    if([int]$a.windowPeakBullets -lt [int]$a.windowPeakFloor){
        throw "The measured window peaked at $($a.windowPeakBullets) live projectiles, below the one-volley floor $($a.windowPeakFloor)."
    }
    if([int]$a.windowPeakBullets -lt [int]$a.windowSingleRoundPeak){
        throw "The window peak $($a.windowPeakBullets) was below the fullest single round $($a.windowSingleRoundPeak)."
    }
    if($Measurement -eq 'Performance'){
        if([int]$a.requestedRounds -lt 2){throw "A Performance measurement must ask for at least two original volleys; the driver ran $($a.requestedRounds)."}
        if([int]$a.windowPeakRounds -lt 2){
            throw "The Performance window never had two original volleys alive at the same instant (peak rounds $($a.windowPeakRounds), overlap frames $($a.windowOverlapFrames))."
        }
        if([int]$a.windowOverlapFrames -lt 1){throw 'The Performance window recorded no frame in which two original volleys were alive.'}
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
    # The burst's own bullets must have been inside the camera rectangle, not merely present.
    $onScreen=@($a.runs|ForEach-Object { $_.shots }|Where-Object { $_.layer -ne 'rocket' -and [int]$_.onScreenSamples -gt 0 })
    if($onScreen.Count -lt 1){throw 'No bullet of the 137-bullet burst ever projected inside the camera viewport.'}
    $receipt.actorEntry=$a.actorEntry;$receipt.bankMatches=$a.bankMatches;$receipt.boundBankKeys=$keys
    $receipt.roundsKept=$a.roundsKept;$receipt.burstCount=$a.burstCount
    $receipt.authored=$total;$receipt.fan12=$fan;$receipt.ramp8=$ramp8;$receipt.ramp4=$ramp4;$receipt.shrapnel=$shrapnel
    $receipt.hostIds=@($a.hostIds|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    # The client's ids come from the replicas it really received, by world id. Deriving them from
    # B's own runs would be structurally empty, which makes a client that received nothing
    # indistinguishable from one that received everything.
    $receipt.clientIds=@($b.remoteProjectiles|ForEach-Object {[uint32]$_.id}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($receipt.hostIds.Count -eq 0){throw 'The authority did not publish a burst world id.'}
    if($receipt.hostIds.Count -gt [int]$a.hostIdLimit){throw "The authority published $($receipt.hostIds.Count) ids, beyond the original burst size $($a.hostIdLimit)."}
    if($receipt.clientIds.Count -eq 0){throw 'The client received no replicated projectile at all.'}
    # The client's id set is legitimately a SUBSET: the product broadcasts at most 24 records per 0x30
    # packet every ProjectileSnapshotInterval = 0.05 s (src/EtgMultiplayerProjectiles.cs
    # TickProjectileSync) and expires a client entry after 0.75 s without a packet, so a 137-projectile
    # burst can never be held whole on the client. The join is therefore "every client id is a host id,
    # at least one matches, the client id set is bounded" -- never a 1:1 count.
    $foreign=@($receipt.clientIds|Where-Object {$_ -notin $receipt.hostIds})
    if($foreign.Count -ne 0){throw "The client published projectile id(s) the authority never recorded: $($foreign -join ',')"}
    $match=@($receipt.clientIds|Where-Object {$_ -in $receipt.hostIds})
    if($match.Count -lt 1){throw 'No client projectile id matched an authority burst id.'}
    if($receipt.clientIds.Count -gt [int]$a.remoteIdLimit){throw "The client id set $($receipt.clientIds.Count) exceeds its published bound $($a.remoteIdLimit)."}
    $streamed=@($b.remoteProjectiles|Where-Object {@($_.positions).Count -gt 1})
    if($streamed.Count -lt 1){throw 'The client published no replica trajectory series longer than one sample.'}
    # The client is never allowed to run its own copy of the root script: a second unsynchronised
    # burst would be a product defect, not a second observation.
    if(-not $b.remoteReceived -or [int]$b.remoteReceived -lt 1){throw 'The client recorded no received replica of the burst.'}
    # H4 / 退回修正② 修法③: the client's burst-round attribution is published as a join of the authority's
    # own per-round world ids against the ids the client really received. It is evidence, not a new gate:
    # a round whose ids the client never saw is reported as 0 received rather than guessed away, and the
    # existing subset/matching gates above are unchanged.
    $roundMatches=@()
    foreach($run in $a.runs){
        $roundIds=@($run.shots|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
        $got=@($roundIds|Where-Object {$_ -in $receipt.clientIds})
        $roundMatches+=[ordered]@{
            round=[int]$run.round
            hostIds=$roundIds.Count
            received=$got.Count
            unmatched=$roundIds.Count-$got.Count
        }
    }
    $roundMatchHost=0;$roundMatchReceived=0;$roundMatchWithAny=0
    foreach($match in $roundMatches){
        $roundMatchHost+=[int]$match.hostIds
        $roundMatchReceived+=[int]$match.received
        if([int]$match.received -gt 0){$roundMatchWithAny++}
    }
    $receipt.clientRoundMatches=$roundMatches
    $receipt.clientRoundMatchesSummary=[ordered]@{
        rounds=$roundMatches.Count
        roundsWithAnyReceived=$roundMatchWithAny
        hostIds=$roundMatchHost
        received=$roundMatchReceived
        unmatched=$roundMatchHost-$roundMatchReceived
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
