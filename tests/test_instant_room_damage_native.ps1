#requires -Version 7.0
# #45: original vanilla InstantlyDamageAllProjectile; the gun/module-or-spawn-modifier identity and
# the producer (an ordinary gun configuration, NOT #44's critical-replacement slot) are discovered at
# runtime from the live database, never bound offline here.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,512)][int]$Shots=6,
    [ValidateRange(15,90)][int]$Seconds=20
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Shots -lt 2){throw 'Performance requires overlapping instant room-damage shots.'}
# Reading a missing evidence field yields $null, and [int]$null is 0 -- which silently turns a
# counter gate into a pass (or an id list into an empty set). Every field this wrapper judges is
# therefore read through this guard, and a missing field is a broken evidence file, not a pass.
function Assert-EvidenceField($Peer,[string]$Name){
    if($null -eq $Peer -or $Peer.PSObject.Properties.Name -notcontains $Name){
        throw "Instant room-damage evidence is missing '$Name'."
    }
    return $Peer.$Name
}
$project=Split-Path $PSScriptRoot -Parent
$instance='instant-room-damage'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 45 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance -or
    $record.native_entry.entry_id -cne 'ATK-PLAYER-INSTANT-ROOM'){throw 'Instant room damage native entry is not admitted.'}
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
    schema=1;issue=45;parentIssue=23;projectileId='ATK-PLAYER-INSTANT-ROOM';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;shots=$Shots;seconds=$Seconds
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
        '-ProjectileCount',$Shots,'-ProjectileObservation',$Measurement,'-ProjectileFrameRate',60,
        '-OutputDirectory',$receipt.nativeRun,'-RoleCount',2,'-DifferentCharacters',
        '-ClockSource','product','-CameraView','native','-GraphicsBackend','native',
        '-GraphicsThreading','default','-ScreenshotCapture','unity','-TimeoutSeconds',420)
    & $pwsh @arguments 2>&1|Tee-Object -FilePath (Join-Path $Out 'runner.log')
    $receipt.childExit=$LASTEXITCODE
    if($LASTEXITCODE -ne 0){throw "Native runner exited $LASTEXITCODE; inspect original runner.log."}
    $native=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'result.json') -Raw|ConvertFrom-Json
    if($native.projectileInstanceCaseSha256 -cne $recordHash -or (Get-FileHash -LiteralPath $recordPath).Hash -cne $recordHash -or
        (Get-FileHash -LiteralPath $ProductPath).Hash -cne $productHash){throw 'Frozen input changed.'}
    $a=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'A\projectile-instance.json') -Raw|ConvertFrom-Json
    $b=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'B\projectile-instance.json') -Raw|ConvertFrom-Json
    foreach($peer in @($a,$b)){
        if($peer.issue -ne 45 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original instant room-damage native checks failed or are incomplete.'}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        # The creation gate is role-specific: the authority must really create the original object, and
        # the peer must really not (that is the client's own 'never re-runs the attack' claim). Applying
        # 'created >= 1' to both peers demanded that the client create the object it must never create.
        $peerCreated=[int](Assert-EvidenceField $peer 'created')
        if($peer.role -ceq 'A' -and $peerCreated -lt 1){
            throw 'No real InstantlyDamageAllProjectile was created by the bound producer.'
        }
        if($peer.role -ceq 'B' -and $peerCreated -ne 0){
            throw 'The client created the original InstantlyDamageAllProjectile object itself.'
        }
        # `unbound` is now a real measurement: an object the engine created whose own player-shot
        # record (localPlayerShots / the product's replay window) never carried an id. It is not the
        # old enemy-table counter, which could only ever be 0 for a player shot.
        if([int](Assert-EvidenceField $peer 'unbound') -ne 0 -or
            [int](Assert-EvidenceField $peer 'duplicate') -ne 0){
            throw 'A created projectile could not be bound to the product''s own player-shot id, or an id was counted twice.'
        }
        # #45: the per-object sample/trajectory counter is `rows` on each `shots[]` entry; the
        # top-level `rows` is the number of SHOTS, exactly like
        # tests/test_tachyon_endpoint_reverse_native.ps1:74-83. Judging the shot count as if it were
        # a trajectory row count made this gate fire on every Performance run while `created -ge 1`
        # demanded at least one shot, i.e. the two criteria contradicted each other. The fixture also
        # publishes the aggregate `writtenRows`, so a Performance run must show zero per-shot rows AND
        # a zero aggregate; both stay blocking.
        $null=Assert-EvidenceField $peer 'shots'
        foreach($shot in @($peer.shots)){
            $rowCount=Assert-EvidenceField $shot 'rows'
            $null=Assert-EvidenceField $shot 'worldId'
            if($Measurement -eq 'Performance' -and [int]$rowCount -ne 0){
                throw 'Performance wrote detailed projectile sample rows.'
            }
        }
        $writtenRows=Assert-EvidenceField $peer 'writtenRows'
        if($Measurement -eq 'Performance' -and [int]$writtenRows -ne 0){
            throw 'Performance published per-object projectile sample rows.'
        }
        if($Measurement -eq 'Motion' -and $peer.role -ceq 'A' -and [int]$writtenRows -lt 1){
            throw 'Motion published no per-object position sample at all.'
        }
        # #45: the peaks must carry the load claim instead of only being published. A one-frame
        # object can never overlap itself, so the run has to put several of this entry's shots into
        # the product's own player-shot work set at the same time -- and the peaks have to show it.
        $peakWorld=Assert-EvidenceField $peer 'peakWorldAlive'
        $overlap=Assert-EvidenceField $peer 'overlapFrames'
        if($Measurement -eq 'Performance'){
            if([int]$overlap -lt 1){throw 'Performance never observed this entry''s shots overlapping.'}
            if($peer.role -ceq 'B' -and [int]$peakWorld -lt 2){
                throw 'The peer never held two of this entry''s replicated player shots at once, so the load was not overlapping.'
            }
        }
    }
    if($Measurement -eq 'Performance'){
        $null=Assert-EvidenceField $a 'peakSourceAlive'
        $peakReplays=Assert-EvidenceField $a 'peakPendingReplays'
        $burst=Assert-EvidenceField $a 'burstCadence'
        if([int]$peakReplays -lt 2){
            throw 'The authority did not hold several of this entry''s shots in its own player-shot work set at once.'
        }
        if(-not [bool]$burst){throw 'The Performance lane was not driven at the overlapping cadence.'}
    }
    $null=Assert-EvidenceField $a 'arenaLayoutHash'
    $null=Assert-EvidenceField $b 'arenaLayoutHash'
    $null=Assert-EvidenceField $a 'arenaIdentity'
    $null=Assert-EvidenceField $b 'arenaIdentity'
    $null=Assert-EvidenceField $a 'arenaRoomIndex'
    $null=Assert-EvidenceField $b 'arenaRoomIndex'
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    # The distinguishing claim of this ticket: ONE object really reached MULTIPLE in-radius enemies,
    # and the reached set really equals the room's own valid-in-radius set.
    if(-not([int](Assert-EvidenceField $a 'created') -ge 1 -and [int](Assert-EvidenceField $a 'multiTargetShots') -ge 1 -and
        [int](Assert-EvidenceField $a 'setMatchedShots') -ge 1)){
        throw 'The authority did not observe one object reaching multiple in-radius enemies with a set match.'
    }
    if(-not [bool](Assert-EvidenceField $a 'multiTargetObserved') -or -not [bool](Assert-EvidenceField $a 'setMatched')){
        throw 'The target-set comparison did not hold on the authority role.'
    }
    foreach($shot in @($a.shots)){
        $receivedCount=Assert-EvidenceField $shot 'receivedCount'
        if([int]$receivedCount -lt 2){continue}
        if([int](Assert-EvidenceField $shot 'missedCount') -ne 0 -or
            [int](Assert-EvidenceField $shot 'unexpectedCount') -ne 0){
            throw 'A received target set did not equal the room own valid-in-radius set.'
        }
    }
    $rows=@()
    foreach($shot in @($a.shots)){
        foreach($row in @($shot.received)){
            if($null -eq $row){continue}
            $rows+=Assert-EvidenceField $row 'distance'
        }
    }
    if($rows.Count -eq 0){throw 'The original own query reported no per-actor distance at all.'}
    $queryRadius=[double](Assert-EvidenceField $a 'queryRadius')
    if(@($rows|Where-Object {[double]$_ -lt 0 -or [double]$_ -gt $queryRadius}).Count -ne 0){
        throw 'A distance the original own query measured fell outside its own radius.'
    }
    $pulseReleased=[bool](Assert-EvidenceField $a 'pulseReleased')
    $releaseFrame=[int](Assert-EvidenceField $a 'pulseReleaseFrame')
    $pressFrame=[int](Assert-EvidenceField $a 'pulsePressFrame')
    if(-not $pulseReleased -or $releaseFrame -le $pressFrame){
        throw 'The press was not held across a real frame boundary and released, so the observation is not the engine''s own fire path.'
    }
    # The requested sample count must really have been fired. A press the gun's own cooldown refuses
    # creates no object, so the fixture retries it and publishes both the real fires and the presses;
    # a short window can still leave fewer real fires than requested, and that is reported instead of
    # being silently accepted as a smaller sample.
    $attempts=[int](Assert-EvidenceField $a 'attemptsScheduled')
    $null=Assert-EvidenceField $a 'presses'
    # (The driver itself caps one window at 400 attempts, InstantRoomMaximumAttempts.)
    if($attempts -lt $Shots){
        throw "The authority really fired $attempts of the requested $Shots attempts; the sample count was reduced."
    }
    $hostIds=@($a.shots|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $clientIds=@((Assert-EvidenceField $b 'worldIds')|ForEach-Object {[uint32]$_}|Sort-Object -Unique)
    if($hostIds.Count -eq 0 -or $clientIds.Count -eq 0){throw 'No real instant room-damage player-shot IDs were observed.'}
    $matched=@($hostIds|Where-Object {$_ -in $clientIds})
    if($matched.Count -lt [Math]::Min($hostIds.Count,$clientIds.Count)){throw 'Host/client instant room-damage player-shot ID sets do not agree on the shared ids.'}
    $sightings=@(Assert-EvidenceField $b 'sightings')
    $resourceVisible=$true
    foreach($sighting in $sightings){$null=Assert-EvidenceField $sighting 'visible'}
    foreach($shot in @($a.shots)){
        $sighting=@($sightings|Where-Object worldId -eq ([uint32]$shot.worldId))
        if($sighting.Count -ne 0 -and -not [bool]$sighting[0].visible){$resourceVisible=$false}
    }
    if(-not $resourceVisible){throw 'A replicated instant room-damage ID was observed without a visible resource.'}
    # The receipt below reads these fields verbatim: a missing one would silently become $null/$false,
    # so their presence is proven before the receipt is written.
    foreach($name in @('processedShots','processEnemyCalls','receivedNoTarget','identitySummary',
        'averageDispatchGapFrames','sampledObjects','samples','slowApplicable','slowSummary',
        'ambientPeak','ambientOutlivedObject','frameDrops','pulsePressFrame','pulseReleaseFrame',
        'peakWorldAlive','peakSourceAlive','peakPendingReplays','overlapFrames','burstCadence','writtenRows',
        'pressesWithoutFire','pulseProduced','pulseHoldLimited','holdRequiredSeconds',
        'vfxHarnessAvailable','damagedVfxConfigured')){
        $null=Assert-EvidenceField $a $name
    }
    foreach($name in @('peakWorldAlive','overlapFrames','worldIds','replicaRejections','resolverUnavailable')){
        $null=Assert-EvidenceField $b $name
    }
    $receipt.config=$a.config
    $receipt.hostIds=$hostIds;$receipt.clientIds=$clientIds
    $receipt.authorityEvidence=@{created=$a.created;multiTargetShots=$a.multiTargetShots;setMatchedShots=$a.setMatchedShots;
        processedShots=$a.processedShots;processEnemyCalls=$a.processEnemyCalls;
        receivedNoTarget=$a.receivedNoTarget;queryRadius=$a.queryRadius;
        identitySummary=$a.identitySummary;identityChannels=@($a.shots|ForEach-Object {$_.identityChannel});
        peakWorldAlive=$a.peakWorldAlive;peakSourceAlive=$a.peakSourceAlive;peakPendingReplays=$a.peakPendingReplays;
        overlapFrames=$a.overlapFrames;burstCadence=$a.burstCadence;
        averageDispatchGapFrames=$a.averageDispatchGapFrames;writtenRows=$a.writtenRows;
        presses=$a.presses;pressesWithoutFire=$a.pressesWithoutFire;
        pulseProduced=$a.pulseProduced;pulseHoldLimited=$a.pulseHoldLimited;
        holdRequiredSeconds=$a.holdRequiredSeconds;
        vfxHarnessAvailable=$a.vfxHarnessAvailable;damagedVfxConfigured=$a.damagedVfxConfigured;
        sampledObjects=$a.sampledObjects;samples=$a.samples;
        slowApplicable=$a.slowApplicable;slowSummary=$a.slowSummary;
        ambientPeak=$a.ambientPeak;ambientOutlivedObject=$a.ambientOutlivedObject;
        pulsePressFrame=$a.pulsePressFrame;pulseReleaseFrame=$a.pulseReleaseFrame;frameDrops=$a.frameDrops}
    $receipt.peerPressure=@{clientPeakWorldAlive=$b.peakWorldAlive;clientOverlapFrames=$b.overlapFrames;
        clientSeenIds=$b.worldIds;clientRejectedForeignIds=$b.replicaRejections;clientResolverUnavailable=$b.resolverUnavailable}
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
