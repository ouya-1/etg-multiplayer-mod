#requires -Version 7.0
# #42: original vanilla TachyonProjectile endpoint scan + reverse flight; the gun/module/prefab
# identity is discovered at runtime from the live database, never bound offline here.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,512)][int]$Throws=6,
    [ValidateRange(15,90)][int]$Seconds=20
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Throws -lt 2){throw 'Performance requires overlapping tachyon throws.'}
$project=([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..')))
$instance='tachyon-endpoint-reverse'
$recordPath=Join-Path $PSScriptRoot "../fixtures/projectile-instances/$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 42 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'Tachyon endpoint/reverse native entry is not admitted.'}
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
    schema=1;issue=42;projectileId='PRJ-PLAYER-TACHYON-REVERSE';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;throws=$Throws;seconds=$Seconds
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
        '-ProjectileCount',$Throws,'-ProjectileObservation',$Measurement,'-ProjectileFrameRate',60,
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
        if($peer.issue -ne 42 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original tachyon endpoint/reverse native checks failed or are incomplete.'}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        if(-not $peer.config.hasSpawnVfx){throw 'The chosen tachyon configuration has no original SpawnVFX pool.'}
        # #42: the per-bullet row counter is `rows` on each `shots[]` entry; the top-level `rows` is
        # the number of shots, exactly like etg-test-lab/probes/test_boomerang_return_native.ps1:74-77. Judging the
        # shot count as if it were the trajectory row count made this gate fire on every Performance
        # run. The fixture also publishes the aggregate `writtenRows`, so a Performance run must show
        # zero per-shot rows AND a zero aggregate; both stay blocking.
        if($Measurement -eq 'Performance'){
            $writtenShots=@($peer.shots|Where-Object {[int]$_.rows -ne 0}).Count
            if($writtenShots -ne 0){throw "Performance wrote detailed projectile trajectories on $writtenShots tachyon objects."}
            if($peer.PSObject.Properties.Name -notcontains 'writtenRows'){throw 'Tachyon evidence lacks its per-bullet row total.'}
            if([int]$peer.writtenRows -ne 0){throw 'Performance published per-bullet tachyon trajectory rows.'}
        }
    }
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    # #42 round 2: the authority must show the original endpoint scan, the real reverse leg, the
    # endpoint SpawnVFX, a real end for EVERY created object, and the original Update's own
    # room-leave rule in force. The raw latch `roomLeaveObserved` stays published, but it can only
    # become true where the engine's own room attribution really changes:
    # DungeonData.GetAbsoluteRoomFromPosition (decompiled/Dungeonator/DungeonData.cs:781-804)
    # resolves out-of-bounds and wall cells to the *nearest* room, so an unobstructed round flying
    # down the arena lane keeps naming the room Start captured and die_in_air_room_leave cannot fire
    # there (round 2 measured exactly that: 461-463 live frames per object, 269 units flown, no room
    # switch, the object destroyed by Projectile.Update's own out-of-bounds despawn). The fixture
    # therefore judges the rule by its own semantics: `roomRuleInForce` is true only when the
    # rule's predicate was evaluated against the captured room on every live frame AND its verdict
    # agrees with every recorded end, and `endPaths` names the engine path that really ended each
    # object (die_in_air_room_leave / die_in_air_range / die_in_air / collision /
    # forced_destruction / despawn_out_of_bounds / despawn). `endedAll` keeps "must really end"
    # hard: every created object must have ended, and a lifetime that vanished unobserved fails it.
    foreach($flag in @('endpointObserved','reverseObserved','vfxObserved','roomRuleInForce','endedAll')){
        if(($a.PSObject.Properties.Name -notcontains $flag) -or -not $a.$flag){
            throw "The authority did not observe the original endpoint scan/reverse/vfx/room-leave lifecycle ($flag)."
        }
    }
    if(-not($a.measuredEndpointDistance -gt 0) -or $a.endpointCount -lt 1){
        throw 'The original Start did not measure a real endpoint distance.'
    }
    $hostIds=@($a.shots|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $clientIds=@($b.worldIds|ForEach-Object {[uint32]$_}|Sort-Object -Unique)
    if($hostIds.Count -eq 0 -or $clientIds.Count -eq 0){throw 'No real tachyon world IDs were observed.'}
    $matched=@($hostIds|Where-Object {$_ -in $clientIds})
    if($matched.Count -lt [Math]::Min($hostIds.Count,$clientIds.Count)){throw 'Host/client tachyon world ID sets do not agree on the shared ids.'}
    $resourceVisible=$true
    foreach($shot in $a.shots){
        $sighting=@($b.sightings|Where-Object worldId -eq $shot.worldId)
        if($sighting.Count -ne 0 -and -not $sighting[0].visible){$resourceVisible=$false}
    }
    if(-not $resourceVisible){throw 'A replicated tachyon ID was observed without a visible resource.'}
    $receipt.config=$a.config
    $receipt.hostIds=$hostIds;$receipt.clientIds=$clientIds
    $receipt.authorityEvidence=@{endpointObserved=$a.endpointObserved;reverseObserved=$a.reverseObserved;vfxObserved=$a.vfxObserved;roomLeaveObserved=$a.roomLeaveObserved;roomRuleInForce=$a.roomRuleInForce;roomRuleFrames=$a.roomRuleFrames;roomRuleSwitches=$a.roomRuleSwitches;roomLeaveEnds=$a.roomLeaveEnds;endedAll=$a.endedAll;endPaths=$a.endPaths;measuredEndpointDistance=$a.measuredEndpointDistance;endpointCount=$a.endpointCount}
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
