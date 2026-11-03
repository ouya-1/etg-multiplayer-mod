#requires -Version 7.0
# #312 前置：客机侧敌方弹丸副本受击回归。
# 一个 A/B 双端原生窗口；主机真实 AIActor + AIBulletBank 发 6 发近距（判据桶）+ 3 发远距
# （coverage 行，不作判据），客机只观察 Projectile.HandleDamage 与本地 HealthHaver。
# 该脚本只跑一次，不重试。
#
# -Candidate enabled-false 只把 ETGM_REPLICA_NO_PROJECTILE=1 注入客机进程（由 runner 在 B 角色
# 启动时注入，主机启动不带），并用 tests/test_replica_hit_receipt.ps1 的只读回执判定；
# 基线臂不设该变量。两臂使用同一份夹具、同一距离集合、同一窗口结构。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(5,30)][int]$Seconds=12,
    [ValidateSet('baseline','enabled-false')][string]$Candidate='baseline'
)
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot -Parent
$instance='replica-hit-regression'
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 312 -or $record.native_entry.admitted -ne $true -or
    $record.native_entry.instance -cne $instance -or $record.native_entry.entry_id -cne 'PRJ-ENEMY-REPLICA-HIT'){
    throw 'Replica-hit native entry is not admitted.'
}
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
$head=(git -C $project rev-parse HEAD)
# The heavy recorder must be selected before either child starts; gapRing is installed only when
# the hook timers are available. Fixture health is the shared 100 ceiling with no current-health refill.
$env:ETGM_RECORDER_MODE='heavy'
$env:ETGM_ALLOC_HOOKS='1'
$env:ETGM_FIXTURE_HEALTH='100'
$env:ETGM_FIXTURE_HEALTH_NO_REFILL='1'
Remove-Item Env:ETGM_FIXTURE_HEALTH_ONESHOT -ErrorAction SilentlyContinue
$env:ETGM_HIT_TRACE='1'
# The candidate switch is process-scoped and injected by the runner into role B only. Clearing a
# caller-side value here makes the baseline arm provably free of it.
Remove-Item Env:ETGM_REPLICA_NO_PROJECTILE -ErrorAction SilentlyContinue
$receipt=[ordered]@{
    schema=1;issue=312;parentIssue=23;projectileId='PRJ-ENEMY-REPLICA-HIT';case=$instance;
    candidate=$Candidate;mode='Native';status='INCOMPLETE';seconds=$Seconds
    head=$head;productPath=$ProductPath;productSha256=$productHash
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
        '-ProjectileCount',9,'-ProjectileObservation','Motion','-ProjectileFrameRate',60,
        '-OutputDirectory',$receipt.nativeRun,'-RoleCount',2,'-DifferentCharacters',
        '-ClockSource','product','-CameraView','native','-GraphicsBackend','native',
        '-GraphicsThreading','default','-ScreenshotCapture','unity','-TimeoutSeconds',360)
    if($Candidate -eq 'enabled-false'){ $arguments += '-ReplicaNoProjectileClient' }
    & $pwsh @arguments 2>&1|Tee-Object -FilePath (Join-Path $Out 'runner.log')
    $receipt.childExit=$LASTEXITCODE
    if($LASTEXITCODE -ne 0){throw "Native runner exited $LASTEXITCODE; inspect original runner.log."}
    $native=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'result.json') -Raw|ConvertFrom-Json
# `projectileInstanceCaseSha256` 自 7a9556e0（取消当前测试哈希校验）起在 runner 里恒为 $null，
# 拿它比任何真实哈希都恒为假，原生一跑成功就必然抛。按同一口径去掉这条断言，
# 保留用例文件与候选 DLL 的真实前后一致性检查。
    if((Get-FileHash -LiteralPath $recordPath).Hash -cne $recordHash -or
        (Get-FileHash -LiteralPath $ProductPath).Hash -cne $productHash){throw 'Frozen input changed.'}
    if([bool]$native.replicaNoProjectileClient -ne ($Candidate -eq 'enabled-false')){
        throw 'Runner did not carry the requested candidate switch.'
    }
    $a=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'A\projectile-instance.json') -Raw|ConvertFrom-Json
    $b=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'B\projectile-instance.json') -Raw|ConvertFrom-Json
    foreach($peer in @($a,$b)){
        if($peer.issue -ne 312 -or $peer.instanceId -cne $instance -or -not $peer.validated -or
            @($peer.checks).Count -eq 0){
            throw 'Replica-hit native window is structurally incomplete.'
        }
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){
            throw 'Native fixture arena not established.'
        }
        if(-not $peer.diagnosticsInstalled){throw 'Replica-hit HandleDamage instrumentation was not installed.'}
        if(-not $peer.fixtureHealthRestored -or [int]$peer.fixtureHealthPlayers -lt 1 -or
            [double]$peer.fixtureHealthMaximum -ne 1000 -or -not $peer.fixtureHealthOneshot){
            throw 'Fixture health was not one-shot raised and restored.'
        }
        if(-not $peer.collisionAndDamageUnmodified -or -not $peer.nativeEffectsUnmodified){
            throw 'The fixture reports a collision/damage mutation.'
        }
    }
    if($a.role -cne 'A' -or $b.role -cne 'B'){throw 'Peer roles are not A/B.'}
    if([int]$a.created -lt 1 -or @($a.hostWorldIds).Count -lt 1){
        throw 'The authority did not create/register a real enemy projectile.'
    }
    if([int]$a.nearCreated -lt 6 -or [int]$a.farCreated -ne 3){
        throw 'The host did not fire the six near-bucket and three far coverage projectiles.'
    }
    if(@($b.remoteWorldIds).Count -lt 1){throw 'The client received no product remote projectile id.'}
    [ordered]@{schema=1;issue=312;case=$instance;candidate=$Candidate;
        switchName='ETGM_REPLICA_NO_PROJECTILE';
        injectedRole=$(if($Candidate -eq 'enabled-false'){'B'}else{''});
        switchValue=$(if($Candidate -eq 'enabled-false'){'1'}else{''});
        writtenAt=(Get-Date).ToString('o')} |
        ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $receipt.nativeRun 'arm.json') -Encoding utf8NoBOM
    # The window receipt owns the hit/damage/switch verdict, so the wrapper and the offline verifier
    # cannot drift into two different definitions of a pass.
    $verdictPath=Join-Path $Out 'window-verdict.json'
    & $pwsh -NoProfile -File (Join-Path $PSScriptRoot 'test_replica_hit_receipt.ps1') -Window $receipt.nativeRun -Arm $Candidate -Out $verdictPath 2>&1|Tee-Object -FilePath (Join-Path $Out 'receipt.log')
    if($LASTEXITCODE -ne 0){throw "Receipt verification exited $LASTEXITCODE; inspect receipt.log."}
    $verdict=Get-Content -LiteralPath $verdictPath -Raw|ConvertFrom-Json
    $receipt.projectileRows=@($verdict.rows)
    $receipt.projectileRowCount=[int]$verdict.projectileRowCount
    $receipt.projectileMaxMs=$(if(@($verdict.rows).Count){(@($verdict.rows)|Measure-Object projectileMs -Maximum).Maximum}else{$null})
    $receipt.projectileCallsTotal=[int]$verdict.projectileCallsTotal
    $receipt.gapLines=[int]$verdict.gapCount
    $receipt.hostProjectileMsMax=$verdict.hostProjectileMsMax
    $receipt.clientProjectileMsMax=$verdict.clientProjectileMsMax
    $receipt.recorderReceipt=$verdict.recorder
    $receipt.windowVerdict=$verdict
    $receipt.verdictStatus=$verdict.status
    $receipt.hostNearCreated=[int]$a.nearCreated
    $receipt.hostFarCreated=[int]$a.farCreated
    $receipt.hostEvidence=$a
    $receipt.clientEvidence=$b
    $receipt.status='NATIVE_OBSERVED_REVIEW_REQUIRED'
}catch{
    $receipt.status='FAIL_NATIVE';$receipt.error=$_.Exception.ToString();throw
}finally{
    $audit=Get-ProbeSaveAudit -Directory $formal -Before $before
    $audit|ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $Out 'save-after-audit.json') -Encoding utf8NoBOM
    $receipt.saveAudit=$audit;$receipt.backup=$backup
    $receipt.backupBytes=[long]((Get-ChildItem -LiteralPath $backup -Recurse -File -ErrorAction SilentlyContinue|Measure-Object Length -Sum).Sum)
    $receipt.remainingGamePids=@(Get-Process -Name EtG -ErrorAction SilentlyContinue|ForEach-Object Id)
    $receipt.completedAt=(Get-Date).ToString('o')
    $receipt|ConvertTo-Json -Depth 24|Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
}
$receipt|ConvertTo-Json -Depth 24
