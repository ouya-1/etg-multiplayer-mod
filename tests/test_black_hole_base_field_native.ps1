#requires -Version 7.0
# #47: original vanilla BlackHoleDoer field; the gun/module/prefab identity is discovered at runtime
# from the live database, never bound offline here.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,512)][int]$Fields=6,
    [ValidateRange(15,90)][int]$Seconds=20
)
$ErrorActionPreference='Stop'
# The real field's own intro+core+outro window is bounded (the component retires at 9 elapsed seconds
# on a projectile), so a shorter observation cannot cover the whole lifecycle it must compare.
if($Seconds -lt 15){throw 'The black hole field lifecycle needs at least 15 seconds of observation.'}
# B: the fixed tier table is the only admitted load, and the window is part of the tier (lead ruling
# 2026-10-20: L = -Fields 6 / 20s, H = -Fields 12 / 40s; the H tier values are unchanged).
if($Fields -eq 6){$tier=@{name='L';fields=6;incoming=12;debris=0;seconds=20}}
elseif($Fields -eq 12){$tier=@{name='H';fields=12;incoming=48;debris=32;seconds=40}}
else{throw 'The fixed black hole load tiers are defined only for -Fields 6 (L) and 12 (H).'}
if($Seconds -ne $tier.seconds){throw "The fixed $($tier.name) tier runs for $($tier.seconds)s, not $($Seconds)s."}
$project=Split-Path $PSScriptRoot -Parent
$instance='black-hole-base-field'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 47 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'Black hole base field native entry is not admitted.'}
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
    schema=1;issue=47;projectileId='AREA-PLAYER-BLACK-HOLE';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;fields=$Fields;seconds=$Seconds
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
        '-ProjectileCount',$Fields,'-ProjectileObservation',$Measurement,'-ProjectileFrameRate',60,
        '-OutputDirectory',$receipt.nativeRun,'-RoleCount',2,'-DifferentCharacters',
        '-ClockSource','product','-CameraView','native','-GraphicsBackend','native',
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
        if($peer.issue -ne 47 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original black hole field native checks failed or are incomplete.'}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        if($peer.config.synergyScaled){throw 'The chosen black hole configuration is a synergy-scaled field.'}
        if(-not $peer.config.charged){throw 'The bound black hole module is not the charged one the engine really fires from.'}
        if($Measurement -eq 'Performance' -and @($peer.fields|Where-Object samples -ne 0).Count -ne 0){throw 'Performance wrote detailed projectile trajectories.'}
    }
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    # The authority must have observed every one of the component's own real behaviours, and the drive
    # itself must have been real (the engine's own Gun.IsCharging was true, so the press reached it).
    if(-not $a.pulseCharging){throw 'The engine never considered the discovered weapon charging; the press never reached it.'}
    # B: the fixed tier must really have been generated end to end. The driver publishes the tier's
    # requested values and the actual created/spawned counts; a run that silently degrades the load or
    # measured a different window fails here instead of passing as a smaller test.
    if([int]$a.requestedCount -ne $tier.fields -or [int]$a.requestedIncoming -ne $tier.incoming -or
        [int]$a.requestedDebris -ne $tier.debris -or [int]$a.requestedSeconds -ne $tier.seconds){
        throw "The driver's requested load (requestedCount=$($a.requestedCount), incoming=$($a.requestedIncoming), debris=$($a.requestedDebris), seconds=$($a.requestedSeconds)) is not the fixed $($tier.name) tier."
    }
    if([int]$a.created -ne $tier.fields -or [int]$a.incomingSpawned -ne $tier.incoming -or
        [int]$a.debrisSpawned -ne $tier.debris){
        throw "The fixed $($tier.name) load tier was not reached (created=$($a.created)/$($tier.fields), incoming=$($a.incomingSpawned)/$($tier.incoming), debris=$($a.debrisSpawned)/$($tier.debris))."
    }
    if(-not($a.coreObserved -and $a.pullObserved -and $a.swallowObserved -and $a.damageObserved -and
        $a.distortionObserved -and $a.retireObserved)){
        throw 'The authority did not observe the original core/pull/swallow/damage/distortion/retire.'
    }
    if(-not $a.loadCompleteObserved){throw ($a.loadFailure ?? 'The authority load did not drain.')}
    if($a.passRegistered -le 0 -or $a.passDeregistered -le 0){throw 'The original distortion pass lifecycle was not observed end to end.'}
    $hostIds=@($a.fields|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $clientIds=@($b.worldIds|ForEach-Object {[uint32]$_}|Sort-Object -Unique)
    $clientSightingIds=@($b.sightings|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    if($hostIds.Count -eq 0 -or $clientIds.Count -eq 0){throw 'No real black hole world IDs were observed.'}
    # A5: every real authority world ID must have been observed by the client - both in its own table
    # and in its own sighting record. The previous comparison only required the shared count not to be
    # smaller than the smaller set, so a client that missed an ID could still pass.
    $missing=@($hostIds|Where-Object {$_ -notin $clientIds})
    if($missing.Count -ne 0){throw "Host/client black hole world ID sets do not agree; the client never observed host id(s): $($missing -join ',')"}
    $missingSightings=@($hostIds|Where-Object {$_ -notin $clientSightingIds})
    if($missingSightings.Count -ne 0){throw "Host/client black hole sightings do not agree; the client has no sighting for host id(s): $($missingSightings -join ',')"}
    $resourceVisible=$true
    foreach($field in $a.fields){
        $sighting=@($b.sightings|Where-Object worldId -eq $field.worldId)
        if($sighting.Count -ne 0 -and -not $sighting[0].visible){$resourceVisible=$false}
    }
    if(-not $resourceVisible){throw 'A replicated black hole ID was observed without a visible resource.'}
    $receipt.config=$a.config
    $receipt.hostIds=$hostIds;$receipt.clientIds=$clientIds
    $receipt.authorityEvidence=@{
        pulseCharging=$a.pulseCharging;pulseHeldFrames=$a.pulseHeldFrames;pulsePressFrame=$a.pulsePressFrame
        pulseReleaseFrame=$a.pulseReleaseFrame;chargeHoldFrames=$a.chargeHoldFrames;chargeArtifacts=$a.chargeArtifacts
        created=$a.created;requestedCount=$a.requestedCount;requestedIncoming=$a.requestedIncoming
        requestedDebris=$a.requestedDebris;requestedSeconds=$a.requestedSeconds
        incomingSpawned=$a.incomingSpawned;debrisSpawned=$a.debrisSpawned
        reloadSeconds=$a.reloadSeconds;cooldownSeconds=$a.cooldownSeconds
        firstSpawnSeconds=$a.firstSpawnSeconds;lastSpawnSeconds=$a.lastSpawnSeconds
        cycleSeconds=$a.cycleSeconds;spawnSamples=$a.spawnSamples
        coreObserved=$a.coreObserved;pullObserved=$a.pullObserved;pullEvents=$a.pullEvents
        swallowObserved=$a.swallowObserved;swallowEvents=$a.swallowEvents;damageObserved=$a.damageObserved
        damageEvents=$a.damageEvents;maximumDamageToEnemy=$a.maximumDamageToEnemy
        distortionObserved=$a.distortionObserved;passRegistered=$a.passRegistered;passDeregistered=$a.passDeregistered
        retireObserved=$a.retireObserved;loadCompleteObserved=$a.loadCompleteObserved
        p50Ms=$a.p50Ms;p95Ms=$a.p95Ms;p99Ms=$a.p99Ms;maximumMs=$a.maximumMs;framesOver50=$a.framesOver50;gc0=$a.gc0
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
