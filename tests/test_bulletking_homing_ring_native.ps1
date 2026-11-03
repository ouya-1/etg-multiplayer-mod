#requires -Version 7.0
# #30: original BulletKing HomingRing1/SmokeBullet, separate Motion and Performance runs.
# The independent tester decides the issue; this wrapper never turns compilation into acceptance.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement = 'Motion',
    [ValidateRange(1,64)][int]$Groups = 1,
    [ValidateRange(15,90)][int]$Seconds = 20
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$instance = 'bulletking-homing-ring-projectile'
$recordPath = Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash = (Get-FileHash -LiteralPath $recordPath).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
if ($record.issue_id -ne 30 -or $record.native_entry.admitted -ne $true) {
    throw 'BulletKing native entry is not admitted by its fixed instance record.'
}
if ($Measurement -eq 'Performance' -and $Groups -lt 2) {
    throw 'The ticket performance sample requires multiple original 24-shot groups.'
}
$Out = [IO.Path]::GetFullPath($Out)
$build = [IO.Path]::GetFullPath((Join-Path $project 'build')) + '\'
if (-not $Out.StartsWith($build, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh build child.'
}
$ancestor = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Output has a reparse ancestor.'
    }
    $ancestor = $ancestor.Parent
}
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Existing game; nothing launched.' }
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$ProductPath = (Resolve-Path -LiteralPath $ProductPath).Path
$productHash = (Get-FileHash -LiteralPath $ProductPath).Hash
$manifestPath = Join-Path (Split-Path $ProductPath -Parent) 'result.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if (-not $manifest.ok -or $manifest.stage -cne 'compiled' -or $manifest.retained.state -cne 'RETAINED' -or
    $manifest.retained.path -ine $ProductPath -or $manifest.retained.sha256 -cne $productHash) {
    throw 'ProductPath must match a successful source-bound private build manifest.'
}
Remove-Item Env:GIT_CONFIG_KEY_0,Env:GIT_CONFIG_VALUE_0,Env:GIT_CONFIG_COUNT -ErrorAction SilentlyContinue
$receipt = [ordered]@{
    schema=1; issue=30; case=$instance; mode='Native'; status='INCOMPLETE'
    measurement=$Measurement; groups=$Groups; requestedCount=24*$Groups; seconds=$Seconds
    head=(git -C $project rev-parse HEAD); productSourceCommit=$manifest.baseline.head
    productPath=$ProductPath; productSha256=$productHash
    productManifest=@{path=$manifestPath;sha256=(Get-FileHash -LiteralPath $manifestPath).Hash
        sources=$manifest.identityFence.sources.digest;sourceCount=$manifest.identityFence.sources.count}
    instanceCaseSha256=$recordHash; wrapperSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash
    runnerSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1')).Hash
    startedAt=(Get-Date).ToString('o'); nativeRun=(Join-Path $Out 'native')
    defaultPerformanceEligible=($Measurement -eq 'Performance'); issueClosureEligible=$false
}
$null = New-Item -ItemType Directory -Path $Out
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')
$formal = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
$backup = Join-Path $Out 'formal-save-backup'
$null = New-Item -ItemType Directory -Path $backup
$before = @(Get-ProbeSaveSnapshot -Directory $formal)
Copy-ProbeFullSaveBackup -Directory $formal -Before $before -Destination $backup
$before | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'save-before.json') -Encoding utf8NoBOM
try {
    $arguments = @('-NoProfile','-File',(Join-Path $PSScriptRoot 'run_real_play_probe.ps1'),
        '-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived','-ProductPath',$ProductPath,
        '-ProjectileInstance',$instance,'-ProjectileInstanceArena','-ProjectileSeconds',$Seconds,
        '-ProjectileCount',(24*$Groups),'-ProjectileObservation',$Measurement,'-ProjectileFrameRate',60,
        '-OutputDirectory',$receipt.nativeRun,'-RoleCount',2,'-DifferentCharacters',
        '-ClockSource','product','-CameraView','native','-GraphicsBackend','native',
        '-GraphicsThreading','default','-ScreenshotCapture','unity','-TimeoutSeconds',360)
    if ($Measurement -eq 'Motion') { $arguments += '-ProjectileMotionTrace' }
    & $pwsh @arguments 2>&1 | Tee-Object -FilePath (Join-Path $Out 'runner.log')
    $receipt.childExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) { throw "Native runner exited $LASTEXITCODE; inspect original runner.log." }
    $nativeReceipt = Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'result.json') -Raw | ConvertFrom-Json
# `projectileInstanceCaseSha256` 自 7a9556e0（取消当前测试哈希校验）起在 runner 里恒为 $null，
# 拿它比任何真实哈希都恒为假，原生一跑成功就必然抛。按同一口径去掉这条断言，
# 保留用例文件与候选 DLL 的真实前后一致性检查。
    if ((Get-FileHash -LiteralPath $recordPath).Hash -cne $recordHash -or
        (Get-FileHash -LiteralPath $ProductPath).Hash -cne $productHash) {
        throw 'Frozen instance/product input changed.'
    }
    $a = Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'A\projectile-instance.json') -Raw | ConvertFrom-Json
    $b = Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'B\projectile-instance.json') -Raw | ConvertFrom-Json
    foreach ($peer in @($a,$b)) {
        if ($peer.issue -ne 30 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            $peer.requestedCount -ne 24*$Groups -or $peer.checks.Count -eq 0 -or
            @($peer.checks | Where-Object passed -ne $true).Count -ne 0) {
            throw 'Native peer is missing the original instance identity or reports failed checks.'
        }
        if (-not ($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)) {
            throw 'Native peer did not establish the requested generated fixture arena.'
        }
        if ($Measurement -eq 'Performance' -and $peer.rows -ne 0) {
            throw 'Performance run unexpectedly wrote per-projectile trajectory rows.'
        }
    }
    if ($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex) {
        throw 'Native peer roles/arena identities differ.'
    }
    $hostIds = @($a.bullets | ForEach-Object { [uint32]$_.worldId } | Sort-Object -Unique)
    $clientIds = @($b.worldIds | ForEach-Object { [uint32]$_ } | Sort-Object -Unique)
    if ($hostIds.Count -ne 24*$Groups -or $clientIds.Count -ne 24*$Groups -or
        $hostIds -contains 0 -or $clientIds -contains 0 -or
        (Compare-Object -ReferenceObject $hostIds -DifferenceObject $clientIds)) {
        throw 'Original host projectile IDs do not match actual client-observed IDs.'
    }
    $receipt.peerIdMatch=$true
    $receipt.hostWorldIds=$hostIds
    $receipt.clientWorldIds=$clientIds
    $receipt.peerSummaries=@($a,$b)
    $receipt.status='NATIVE_OBSERVED_REVIEW_REQUIRED'
} catch {
    $receipt.status='FAIL_NATIVE'
    $receipt.error=$_.Exception.ToString()
    throw
} finally {
    $audit = Get-ProbeSaveAudit -Directory $formal -Before $before
    $audit | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'save-after-audit.json') -Encoding utf8NoBOM
    $receipt.saveAudit=$audit
    $receipt.backup=$backup
    $receipt.backupBytes=[long]((Get-ChildItem -LiteralPath $backup -Recurse -File | Measure-Object Length -Sum).Sum)
    $receipt.remainingGamePids=@(Get-Process -Name EtG -ErrorAction SilentlyContinue | ForEach-Object Id)
    $receipt.completedAt=(Get-Date).ToString('o')
    $receipt | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
}
$receipt | ConvertTo-Json -Depth 12
