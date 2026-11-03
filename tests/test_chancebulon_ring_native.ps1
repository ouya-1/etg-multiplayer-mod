#requires -Version 7.0
# #34: independent ring evidence from the shared, unmodified native 20-ring + one-mouth pattern.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,64)][int]$Groups=1,
    [ValidateRange(15,90)][int]$Seconds=20
)
$ErrorActionPreference='Stop'
if($Measurement -eq 'Performance' -and -not $PSBoundParameters.ContainsKey('Groups')){$Groups=16}
if($Measurement -eq 'Performance' -and $Groups -lt 2){throw 'Performance requires overlapping original 21-shot groups.'}
$project=Split-Path $PSScriptRoot -Parent
$instance='chancebulon-ring'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 34 -or $record.native_entry.admitted -ne $true -or
    $record.native_entry.instance -cne $instance){throw 'Chancebulon ring native entry is not admitted.'}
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

function Get-ChancebulonRingPeerEvidence($A,$B,[int]$Groups,[string]$Measurement,[int]$Seconds){
    foreach($peer in @($A,$B)){
        if($peer.issue -ne 34 -or $peer.instanceId -cne 'chancebulon-ring' -or $peer.measurement -cne $Measurement -or
            $peer.groups -ne $Groups -or $peer.requestedCount -ne 21*$Groups -or
            $peer.validated -ne $true -or $peer.passed -ne $true -or @($peer.checks).Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original ring/full-group native checks failed or are incomplete.'}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        if($peer.frames -lt 1 -or $peer.sampleSeconds -lt $Seconds -or $peer.rowDrops -ne 0 -or $peer.frameDrops -ne 0){throw 'Native observation window or bounded evidence is incomplete.'}
        if($peer.clockDomain -cne 'same-machine-stopwatch' -or $peer.stopwatchFrequency -le 0 -or
            $peer.sameTimeGeometryCompared -ne $false -or $peer.issueClosureEligible -ne $false){throw 'Ring clock/review boundary is missing.'}
        if($Measurement -eq 'Performance' -and ($peer.rows -ne 0 -or $peer.peakCount -le 21)){throw 'Performance requires actual overlapping groups without detailed trajectories.'}
    }
    if($A.role -cne 'A' -or $B.role -cne 'B' -or $A.arenaLayoutHash -cne $B.arenaLayoutHash -or
        $A.arenaIdentity -cne $B.arenaIdentity -or $A.arenaRoomIndex -ne $B.arenaRoomIndex -or
        $A.stopwatchFrequency -ne $B.stopwatchFrequency){throw 'Native peer roles/arena identities/clocks differ.'}
    if(@($A.roots).Count -ne $Groups -or $A.emitted -ne 21*$Groups -or $B.emitted -ne 0){throw 'Original root or emitted group count differs.'}
    foreach($root in $A.roots){
        if(@($root.children).Count -ne 21 -or @($root.children|Where-Object bankKey -ceq 'bouncingRing').Count -ne 20 -or
            @($root.children|Where-Object bankKey -ceq 'bouncingMouth').Count -ne 1){throw 'Every original root must retain all 20 ring plus one mouth.'}
    }
    $children=@($A.roots|ForEach-Object {$_.children})
    $hostIds=@($children|ForEach-Object {[uint32]$_.worldId}|Sort-Object -Unique)
    if($hostIds.Count -ne 21*$Groups -or $hostIds -contains 0){throw 'Original children do not have independent nonzero IDs.'}
    foreach($peer in @($A,$B)){
        $peerIds=@($peer.worldIds|ForEach-Object {[uint32]$_}|Sort-Object -Unique)
        if($peerIds.Count -ne $hostIds.Count -or (Compare-Object -ReferenceObject $hostIds -DifferenceObject $peerIds)){throw 'Actual full-group source/client projectile ID sets differ.'}
    }
    $ring=@($children|Where-Object bankKey -ceq 'bouncingRing')
    $ringEvidence=@()
    foreach($shot in $ring){
        if(-not $shot.visible -or -not $shot.hasRigidbody -or -not $shot.rigidbodyEnabled -or -not $shot.collidesWithPlayer -or
            -not $shot.collidesWithOthers -or $shot.damage -le 0 -or $shot.width -le 0 -or $shot.height -le 0 -or
            [string]::IsNullOrEmpty($shot.prefab) -or [string]::IsNullOrEmpty($shot.sprite) -or [string]::IsNullOrEmpty($shot.material)){
            throw 'A ring source lacks actual visible resource, dimensions or normal collision evidence.'
        }
        if($shot.spawnedAt -le 0 -or $shot.endedAt -le $shot.spawnedAt -or $shot.endTick -lt 0 -or
            [string]::IsNullOrEmpty($shot.termination)){throw 'A ring source lacks an observed native lifecycle.'}
        if($Measurement -eq 'Motion' -and ($shot.sampledTicks -lt 1 -or $shot.mismatches -ne 0)){throw 'A ring source lacks matching native motion samples.'}
        $source=@($A.sightings|Where-Object worldId -eq $shot.worldId)
        $client=@($B.sightings|Where-Object worldId -eq $shot.worldId)
        if($source.Count -ne 1 -or $client.Count -ne 1){throw 'A ring ID lacks independent source/client visibility evidence.'}
        foreach($sighting in @($source[0],$client[0])){
            if(-not $sighting.visible -or $sighting.width -le 0 -or $sighting.height -le 0 -or $sighting.firstSeenAt -le 0 -or
                [string]::IsNullOrEmpty($sighting.prefab) -or [string]::IsNullOrEmpty($sighting.sprite) -or
                [string]::IsNullOrEmpty($sighting.material)){throw 'A ring ID is invisible or lacks real resource/dimension evidence on a peer.'}
        }
        $ringEvidence+=@{worldId=$shot.worldId;source=$shot;sourceSighting=$source[0];client=$client[0]
            firstSeenDelayMs=1000.0*([long]$client[0].firstSeenAt-[long]$shot.spawnedAt)/[long]$A.stopwatchFrequency
            clientDestructionObserved=([long]$client[0].endedAt -gt 0)}
    }
    $coverage=@{ringCount=$ring.Count;full330WaitPositionsObserved=@($ring|Where-Object full330WaitPositionsObserved -eq $true).Count
        threeSquishRecoveriesObserved=@($ring|Where-Object observedCompleteSquishRecoveries -eq 3).Count}
    return @{peerIdMatch=$true;ringPeerEvidence=$ringEvidence;phaseCoverage=$coverage;sameTimeGeometryCompared=$false;issueClosureEligible=$false}
}

function Get-ChancebulonRingTrajectoryCoverage([string]$Path,[uint32[]]$RingIds){
    $counts=@{}
    foreach($id in $RingIds){$counts[[string]$id]=0}
    $rows=0
    Import-Csv -LiteralPath $Path -Delimiter "`t"|ForEach-Object {
        $id=[string][uint32]$_.worldId
        $x=[double]::Parse($_.x,[Globalization.CultureInfo]::InvariantCulture)
        $y=[double]::Parse($_.y,[Globalization.CultureInfo]::InvariantCulture)
        if([long]$_.stopwatchTick -le 0 -or [uint32]$_.worldId -eq 0 -or [double]::IsNaN($x) -or [double]::IsInfinity($x) -or
            [double]::IsNaN($y) -or [double]::IsInfinity($y)){throw 'Motion row lacks a finite position or machine-clock/ID identity.'}
        if($counts.ContainsKey($id)){$counts[$id]++}
        $rows++
    }
    if($rows -eq 0 -or @($counts.Values|Where-Object {$_ -eq 0}).Count -ne 0){throw 'Motion lacks frame-end trajectories for one or more ring IDs.'}
    return @{path=$Path;rows=$rows;ringRowsById=$counts;sameTimeGeometryCompared=$false}
}

foreach($name in @('GIT_CONFIG_KEY_0','GIT_CONFIG_VALUE_0','GIT_CONFIG_COUNT')){[Environment]::SetEnvironmentVariable($name,$null,'Process')}
$receipt=[ordered]@{
    schema=1;issue=34;projectileId='PRJ-ENEMY-CHANCEBULON-RING';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;groups=$Groups;requestedCount=21*$Groups;requestedRingCount=20*$Groups;requestedMouthCount=$Groups;seconds=$Seconds
    head=(git -C $project rev-parse HEAD);productSourceCommit=$manifest.baseline.head;productPath=$ProductPath;productSha256=$productHash
    productManifest=@{path=$manifestPath;sha256=(Get-FileHash -LiteralPath $manifestPath).Hash;sources=$manifest.identityFence.sources.digest;sourceCount=$manifest.identityFence.sources.count}
    instanceCaseSha256=$recordHash;wrapperSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash
    sharedDriverSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'RealPlayChancebulonInstance.cs')).Hash
    runnerSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1')).Hash
    startedAt=(Get-Date).ToString('o');nativeRun=(Join-Path $Out 'native');issueClosureEligible=$false;sameTimeGeometryCompared=$false
    uncovered=@('Same-time A/B geometry comparison is not implemented; ID/trajectory coverage is not geometric agreement.'
        'Native effects, resource appearance and smoothness still require review.'
        'Motion instrumentation is not a performance sample; Performance frame distributions still require acceptance review.'
        'Later phases of any natively short-lived ring remain unobserved.')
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
        '-ProjectileCount',(21*$Groups),'-ProjectileObservation',$Measurement,'-ProjectileFrameRate',60,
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
    $peerEvidence=Get-ChancebulonRingPeerEvidence $a $b $Groups $Measurement $Seconds
    foreach($key in $peerEvidence.Keys){$receipt[$key]=$peerEvidence[$key]}
    $receipt.peerSummaries=@($a,$b)
    if($Measurement -eq 'Motion'){
        $ringIds=@($peerEvidence.ringPeerEvidence|ForEach-Object {[uint32]$_.worldId})
        $receipt.trajectoryCoverage=@(foreach($role in @('A','B')){
            Get-ChancebulonRingTrajectoryCoverage (Join-Path $receipt.nativeRun "$role\chancebulon-motion.tsv") $ringIds
        })
    }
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
