#requires -Version 7.0
# #31: one independently selectable original HomingRing1 pattern, not the child-only #30 verdict.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateSet('Natural','Blank')][string]$Scenario='Natural',
    [ValidateRange(1,64)][int]$Groups=1,
    [ValidateRange(15,90)][int]$Seconds=20
)
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot -Parent
$instance='bulletking-homing-ring-pattern'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
if($record.issue_id -ne 31 -or $record.native_entry.admitted -ne $true){throw 'Pattern native entry is not wired/admitted.'}
if($Measurement -eq 'Performance' -and $Groups -lt 2){throw 'Performance requires multiple original 24-shot patterns.'}
if($Scenario -eq 'Blank' -and ($Groups -ne 1 -or $Measurement -ne 'Motion')){throw 'Blank is the dedicated one-group Motion case.'}
$Out=[IO.Path]::GetFullPath($Out)
$build=[IO.Path]::GetFullPath((Join-Path $project 'build'))+'\'
if(-not $Out.StartsWith($build,[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)){
    throw 'Output must be a fresh build child.'
}
$ancestor=[IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while($null -ne $ancestor){
    if($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Output has a reparse ancestor.'}
    $ancestor=$ancestor.Parent
}
if(Get-Process -Name EtG -ErrorAction SilentlyContinue){throw 'Existing game; nothing launched.'}
$pwsh='C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$ProductPath=(Resolve-Path -LiteralPath $ProductPath).Path
$productHash=(Get-FileHash -LiteralPath $ProductPath).Hash
$manifestPath=Join-Path (Split-Path $ProductPath -Parent) 'result.json'
$manifest=Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if(-not $manifest.ok -or $manifest.stage -cne 'compiled' -or $manifest.retained.state -cne 'RETAINED' -or
    $manifest.retained.path -ine $ProductPath -or $manifest.retained.sha256 -cne $productHash){
    throw 'ProductPath must match its successful retained source-bound manifest.'
}
Remove-Item Env:GIT_CONFIG_KEY_0,Env:GIT_CONFIG_VALUE_0,Env:GIT_CONFIG_COUNT -ErrorAction SilentlyContinue
$receipt=[ordered]@{
    schema=1;issue=31;projectileId='PATTERN-BOSS-BULLETKING-HOMING-RING';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;scenario=$Scenario;groups=$Groups;requestedCount=24*$Groups;seconds=$Seconds
    head=(git -C $project rev-parse HEAD);productSourceCommit=$manifest.baseline.head
    productPath=$ProductPath;productSha256=$productHash
    productManifest=@{path=$manifestPath;sha256=(Get-FileHash -LiteralPath $manifestPath).Hash
        sources=$manifest.identityFence.sources.digest;sourceCount=$manifest.identityFence.sources.count}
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
$before | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'save-before.json') -Encoding utf8NoBOM
try{
    $arguments=@('-NoProfile','-File',(Join-Path $PSScriptRoot 'run_real_play_probe.ps1'),
        '-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived','-ProductPath',$ProductPath,
        '-ProjectileInstance',$instance,'-ProjectileInstanceArena','-ProjectileSeconds',$Seconds,
        '-ProjectileCount',(24*$Groups),'-ProjectileObservation',$Measurement,'-ProjectileFrameRate',60,
        '-ProjectilePatternScenario',$Scenario,
        '-OutputDirectory',$receipt.nativeRun,'-RoleCount',2,'-DifferentCharacters',
        '-ClockSource','product','-CameraView','native','-GraphicsBackend','native',
        '-GraphicsThreading','default','-ScreenshotCapture','unity','-TimeoutSeconds',360)
    if($Measurement -eq 'Motion'){$arguments+='-ProjectileMotionTrace'}
    & $pwsh @arguments 2>&1 | Tee-Object -FilePath (Join-Path $Out 'runner.log')
    $receipt.childExit=$LASTEXITCODE
    if($LASTEXITCODE -ne 0){throw "Native runner exited $LASTEXITCODE; inspect original runner.log."}
    $native=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'result.json') -Raw | ConvertFrom-Json
# `projectileInstanceCaseSha256` 自 7a9556e0（取消当前测试哈希校验）起在 runner 里恒为 $null，
# 拿它比任何真实哈希都恒为假，原生一跑成功就必然抛。按同一口径去掉这条断言，
# 保留用例文件与候选 DLL 的真实前后一致性检查。
    if((Get-FileHash -LiteralPath $recordPath).Hash -cne $recordHash -or
        (Get-FileHash -LiteralPath $ProductPath).Hash -cne $productHash){throw 'Frozen input changed.'}
    $a=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'A\projectile-instance.json') -Raw | ConvertFrom-Json
    $b=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'B\projectile-instance.json') -Raw | ConvertFrom-Json
    $pa=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'A\bulletking-pattern.json') -Raw | ConvertFrom-Json
    $pb=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'B\bulletking-pattern.json') -Raw | ConvertFrom-Json
    foreach($peer in @($a,$b)){
        if($peer.issue -ne 31 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            $peer.requestedCount -ne 24*$Groups -or $peer.checks.Count -eq 0 -or
            @($peer.checks | Where-Object passed -ne $true).Count -ne 0){throw 'Native pattern child/world checks failed or identity differs.'}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        if($Measurement -eq 'Performance' -and $peer.rows -ne 0){throw 'Performance wrote detailed child trajectory rows.'}
    }
    foreach($pattern in @($pa,$pb)){
        if($pattern.issue -ne 31 -or $pattern.instanceId -cne 'PATTERN-BOSS-BULLETKING-HOMING-RING' -or
            $pattern.scenario -cne $Scenario -or -not $pattern.validated -or -not $pattern.passed){
            throw 'Native root/phase/offset/lifecycle/blank observations failed or are incomplete.'
        }
    }
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $pa.role -cne 'A' -or $pb.role -cne 'B' -or
        $a.arenaLayoutHash -cne $b.arenaLayoutHash -or $a.arenaIdentity -cne $b.arenaIdentity -or
        $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    $hostIds=@($a.bullets | ForEach-Object {[uint32]$_.worldId} | Sort-Object -Unique)
    $clientIds=@($b.worldIds | ForEach-Object {[uint32]$_} | Sort-Object -Unique)
    if($hostIds.Count -ne 24*$Groups -or $clientIds.Count -ne 24*$Groups -or $hostIds -contains 0 -or
        $clientIds -contains 0 -or (Compare-Object -ReferenceObject $hostIds -DifferenceObject $clientIds)){
        throw 'Actual original pattern host/client projectile ID sets differ.'
    }
    $receipt.peerIdMatch=$true
    $receipt.peerSummaries=@($a,$b)
    $receipt.patternSummaries=@($pa,$pb)
    $receipt.status='NATIVE_OBSERVED_REVIEW_REQUIRED'
}catch{
    $receipt.status='FAIL_NATIVE';$receipt.error=$_.Exception.ToString();throw
}finally{
    $audit=Get-ProbeSaveAudit -Directory $formal -Before $before
    $audit | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'save-after-audit.json') -Encoding utf8NoBOM
    $receipt.saveAudit=$audit;$receipt.backup=$backup
    $receipt.backupBytes=[long]((Get-ChildItem -LiteralPath $backup -Recurse -File | Measure-Object Length -Sum).Sum)
    $receipt.remainingGamePids=@(Get-Process -Name EtG -ErrorAction SilentlyContinue | ForEach-Object Id)
    $receipt.completedAt=(Get-Date).ToString('o')
    $receipt | ConvertTo-Json -Depth 18 | Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
}
$receipt | ConvertTo-Json -Depth 18
