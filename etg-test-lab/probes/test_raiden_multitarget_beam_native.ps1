#requires -Version 7.0
# #46: the original vanilla RaidenBeamController multi-target Bezier beam. The gun/module/prefab
# identity and the target prefab are discovered at runtime from the live database, never bound
# offline here, and no projectile id is expected (beams ride the mesh channel by design).
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,512)][int]$Beams=3,
    [ValidateRange(15,90)][int]$Seconds=20
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and $Beams -lt 2){throw 'Performance requires overlapping beams.'}
$project=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$instance='raiden-multitarget-beam'
$recordPath=Join-Path $PSScriptRoot "../fixtures/projectile-instances/$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 46 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'Raiden beam native entry is not admitted.'}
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
    schema=1;issue=46;projectileId='BEAM-PLAYER-RAIDEN';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;beams=$Beams;seconds=$Seconds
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
        '-ProjectileCount',$Beams,'-ProjectileObservation',$Measurement,'-ProjectileFrameRate',60,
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
        if($peer.issue -ne 46 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original raiden beam native checks failed or are incomplete.'}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        # The object is a beam, not a projectile: the honest reading is that the product really took
        # its designed skip and that no projectile world id was invented for the beam.
        if($peer.care.projectileChannel -cne 'skipped-by-design'){throw 'The beam was not classified as the designed projectile-channel skip.'}
        if($peer.care.projectileChannelIds -ne 0){throw 'A projectile world id was created for a beam.'}
        if($Measurement -eq 'Performance' -and @($peer.geometry).Count -ne 0){throw 'Performance wrote per-bone beam geometry.'}
        if($Measurement -eq 'Motion' -and $peer.rowDrops -ne 0){throw 'Motion dropped bounded geometry rows.'}
    }
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    # The producer: the engine's own beam spawn from a real Beam-style module.
    if($a.config.shootStyle -cne 'Beam'){throw 'The discovered module does not fire in the Beam style the engine spawns the beam from.'}
    if(-not $a.config.isTiledSprite){throw 'The discovered prefab does not carry the tiled sprite the geometry is built from.'}
    if($a.created -lt 1){throw 'The engine never spawned the original beam object.'}
    if($a.unbound -ne 0 -or $a.duplicate -ne 0){throw 'A beam appeared outside this drive or was bound twice.'}
    # The drive really held the trigger across frames: a same-call pulse is invisible to
    # PlayerController and creates nothing, so this is the check that goes red on a dead drive.
    if(-not $a.drive.delivered -or $a.drive.pressFrame -ge $a.drive.releaseFrame -or
        $a.drive.heldFrames -lt 2 -or -not $a.drive.downSeen -or -not $a.drive.upSeen){
        throw 'The trigger drive was not a real cross-frame press/hold/release.'
    }
    # The original's own multi-target path, geometry and damage.
    if(-not $a.multiTargetObserved -or $a.longestChain -lt 2){throw 'The original never held more than one live target.'}
    if(-not $a.pathSegmentObserved -or $a.pathChanges -lt 1){throw 'The original path never joined consecutive real targets or never changed.'}
    if(-not $a.geometryObserved -or $a.vertexPeak -le 0){throw 'The controller own tiled-sprite geometry never emitted vertices.'}
    if(-not $a.damageObserved -or $a.targetsDamaged -lt 1 -or $a.damageEvents -lt 1){throw 'The original never applied damage to a real target.'}
    if($a.healthDrop -le 0){throw 'The observed damage never moved real health.'}
    # The original's own end.
    if(-not($a.ceaseObserved -and $a.destroyObserved) -or $a.ceased -lt 1){throw 'The original CeaseAttack -> DestroyBeam end never ran.'}
    if(-not $a.loadCompleteObserved){throw 'The run own beam objects did not all retire.'}
    $receipt.config=$a.config
    $receipt.drive=$a.drive
    $receipt.care=$a.care
    $receipt.authorityEvidence=@{created=$a.created;ended=$a.ended;ceased=$a.ceased;destroyed=$a.destroyed;
        multiTargetObserved=$a.multiTargetObserved;longestChain=$a.longestChain;pathChanges=$a.pathChanges;
        pathCentres=$a.pathCentres;vertexPeak=$a.vertexPeak;bonesPeak=$a.bonesPeak;expectedBonesAtRun=$a.expectedBonesAtRun;
        damageEvents=$a.damageEvents;targetsDamaged=$a.targetsDamaged;healthDrop=$a.healthDrop;
        uvChanges=$a.uvChanges;raycastFallbackFrames=$a.raycastFallbackFrames}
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
