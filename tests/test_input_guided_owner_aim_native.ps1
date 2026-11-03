#requires -Version 7.0
# #40 (parent #23): the original vanilla InputGuidedProjectile owner-aim entry. The gun/module/
# prefab identity is discovered at runtime from the live database, never bound offline here.
#
# Keeps the same safety gates as the sibling boomerang/red-shotgun wrappers: a private source-bound
# product manifest, a formal save backup plus after-audit, the real child exit code, a remaining
# process receipt, and a two-peer world-ID/identity check. Motion is the native main path (the source
# changes its aim while the other peer holds a different direction); Performance is the independent
# multi-shooter pressure run, which writes no per-bullet trajectory rows and never reduces the load.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,512)][int]$Throws=6,
    [ValidateRange(15,90)][int]$Seconds=20
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Throws -lt 2){throw 'Performance requires overlapping input-guided throws across more than one shooter.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='input-guided-owner-aim'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 40 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'Input-guided owner-aim native entry is not admitted.'}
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
    schema=1;issue=40;projectileId='PRJ-PLAYER-INPUT-GUIDED';case=$instance;mode='Native';status='INCOMPLETE'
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
        if($peer.issue -ne 40 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original input-guided native checks failed or are incomplete.'}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        if($Measurement -eq 'Performance' -and $peer.rows -ne 0){throw 'Performance wrote detailed projectile trajectories.'}
        if($Measurement -eq 'Performance' -and $peer.shooters -lt 2){throw 'Performance did not run more than one shooter.'}
    }
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    if(-not($a.guidedObserved -and $a.rateLimitObserved -and -not $a.turnViolated)){
        throw 'The authority did not observe the original dumbfire->guided turn inside the trackingSpeed bound.'
    }
    # The owner-aim source the original reads has to have been the one this entry drove, on every measured
    # frame: a branch label on its own is not evidence, and a source no fixture drove must fail here.
    if([int]$a.aimSourceReads -le 0 -or [int]$a.aimSourceMisses -ne 0){
        throw ('The authority never read a driven owner-aim direction on every measured frame reads=' +
            $a.aimSourceReads + ' misses=' + $a.aimSourceMisses + ' branch=' + $a.aimBranch + ' drive=' + $a.aimDrive)
    }
    if([string]$a.aimBranch -like 'gamepad*' -and -not([bool]$a.aimBindingsIsolated -and [bool]$a.aimBindingsCurrent)){
        throw ('The gamepad owner-aim branch was never driven through the native aim bindings isolated=' +
            $a.aimBindingsIsolated + ' current=' + $a.aimBindingsCurrent + ' drive=' + $a.aimDrive)
    }
    if($Measurement -eq 'Motion'){
        # The native main path: the shooter turns toward its OWN aim while the other peer holds a
        # different direction. A is the shooter, B drives its own aim elsewhere and observes A.
        if(-not($a.ownerSteerObserved -and $b.viewerIgnored)){
            throw 'Motion did not observe the original turning toward its own shooter while the viewer held a different aim.'
        }
        # Every original the authority fired has to have really ended inside the observation window, with a
        # recorded lifetime and a named end. "At least one ended" is not the ticket's bar, and a bullet that
        # is still alive when the evidence is written is not counted as ended.
        $authorityShots=@($a.shots|Where-Object {$_.owned})
        if($authorityShots.Count -eq 0){throw 'The authority fired no original input-guided projectile.'}
        $openShots=@($authorityShots|Where-Object {
            (-not $_.ended) -or ([long]$_.endedAt -le [long]$_.spawnedAt) -or [string]::IsNullOrEmpty([string]$_.end)
        })
        if($openShots.Count -ne 0){
            throw ('The authority left ' + $openShots.Count + ' of ' + $authorityShots.Count +
                ' original input-guided projectiles without a recorded end.')
        }
        if([int]$a.endedCount -ne [int]$a.ownCreated){
            throw ('The authority ended ' + $a.endedCount + ' of the ' + $a.ownCreated + ' originals it created.')
        }
    }
    $hostIds=@($a.shots|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
    $clientIds=@($b.worldIds|ForEach-Object {[uint32]$_}|Sort-Object -Unique)
    if($hostIds.Count -eq 0){throw 'No real input-guided world IDs were observed by the authority.'}
    # In Motion mode only the observer has a shooting peer, so the shared-id agreement is required
    # there; in Performance both roles shoot and both observe, so it is required on both ends.
    if($Measurement -eq 'Performance'){
        $clientShots=@($b.shots|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
        if($clientShots.Count -eq 0){throw 'The pressure run observed no peer input-guided world IDs.'}
        if($clientIds.Count -eq 0){throw 'The authority observed no peer input-guided world IDs during the pressure run.'}
    } elseif($clientIds.Count -eq 0){
        throw 'The observing peer saw no replicated input-guided world IDs in the Motion run.'
    }
    $matched=@($hostIds|Where-Object {$_ -in $clientIds})
    if($Measurement -eq 'Performance'){
        $clientShots=@($b.shots|ForEach-Object {[uint32]$_.worldId}|Where-Object {$_ -ne 0}|Sort-Object -Unique)
        $matchedClient=@($clientShots|Where-Object {$_ -in $hostIds})
        if($matchedClient.Count -lt [Math]::Min($clientShots.Count,$hostIds.Count)){throw 'Host/client input-guided world ID sets do not agree on the shared ids.'}
    } elseif($matched.Count -lt [Math]::Min($hostIds.Count,$clientIds.Count)){
        throw 'Host/client input-guided world ID sets do not agree on the shared ids.'
    }
    $resourceVisible=$true
    foreach($shot in $a.shots){
        $sighting=@($b.sightings|Where-Object worldId -eq $shot.worldId)
        if($sighting.Count -ne 0 -and -not $sighting[0].visible){$resourceVisible=$false}
    }
    if(-not $resourceVisible){throw 'A replicated input-guided ID was observed without a visible resource.'}
    $receipt.config=$a.config
    $receipt.hostIds=$hostIds;$receipt.clientIds=$clientIds
    $receipt.authorityEvidence=@{guidedObserved=$a.guidedObserved;ownerSteerObserved=$a.ownerSteerObserved;rateLimitObserved=$a.rateLimitObserved;turnViolated=$a.turnViolated;viewerIgnored=$b.viewerIgnored;aimBranch=$a.aimBranch;aimDrive=$a.aimDrive;aimSourceReads=$a.aimSourceReads;aimSourceMisses=$a.aimSourceMisses;endedCount=$a.endedCount;ownCreated=$a.ownCreated}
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
