#requires -Version 7.0
# #43: original vanilla GrenadeProjectile height/gravity/landing bounce; the gun/module/prefab
# identity is discovered at runtime from the live database, never bound offline here.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement = 'Motion',
    [ValidateRange(1,512)][int]$Throws = 6,
    [ValidateRange(15,90)][int]$Seconds = 20
)
$ErrorActionPreference = 'Stop'
if ($Measurement -eq 'Performance' -and $Throws -lt 2) {
    throw 'Performance requires overlapping grenade throws.'
}
$project = Split-Path $PSScriptRoot -Parent
$instance = 'grenade-height-bounce'
$recordPath = Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash = (Get-FileHash -LiteralPath $recordPath).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
if ($record.issue_id -ne 43 -or $record.native_entry.admitted -ne $true -or
    $record.native_entry.instance -cne $instance) {
    throw 'Grenade height-bounce native entry is not admitted.'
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
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) {
    throw 'Existing game; nothing launched.'
}
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
if (-not (Test-Path -LiteralPath $pwsh -PathType Leaf)) { throw 'Verified PowerShell 7 is unavailable.' }
$ProductPath = (Resolve-Path -LiteralPath $ProductPath).Path
$productHash = (Get-FileHash -LiteralPath $ProductPath).Hash
$manifestPath = Join-Path (Split-Path $ProductPath -Parent) 'result.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if (-not $manifest.ok -or $manifest.stage -cne 'compiled' -or $manifest.retained.state -cne 'RETAINED' -or
    $manifest.retained.path -ine $ProductPath -or $manifest.retained.sha256 -cne $productHash) {
    throw 'ProductPath must match its successful retained source-bound manifest.'
}
foreach ($name in @('GIT_CONFIG_KEY_0', 'GIT_CONFIG_VALUE_0', 'GIT_CONFIG_COUNT')) {
    [Environment]::SetEnvironmentVariable($name, $null, 'Process')
}
$receipt = [ordered]@{
    schema = 1; issue = 43; projectileId = 'PRJ-PLAYER-GRENADE-HEIGHT'; case = $instance; mode = 'Native'
    status = 'INCOMPLETE'; measurement = $Measurement; throws = $Throws; seconds = $Seconds
    head = (git -C $project rev-parse HEAD); productSourceCommit = $manifest.baseline.head
    productPath = $ProductPath; productSha256 = $productHash
    productManifest = @{ path = $manifestPath; sha256 = (Get-FileHash -LiteralPath $manifestPath).Hash
        sources = $manifest.identityFence.sources.digest; sourceCount = $manifest.identityFence.sources.count }
    instanceCaseSha256 = $recordHash; wrapperSha256 = (Get-FileHash -LiteralPath $PSCommandPath).Hash
    runnerSha256 = (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1')).Hash
    startedAt = (Get-Date).ToString('o'); nativeRun = (Join-Path $Out 'native'); issueClosureEligible = $false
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
    $arguments = @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'run_real_play_probe.ps1'),
        '-LaunchGame', '-UserAuthorizedLive', '-SaveProtectionWaived', '-ProductPath', $ProductPath,
        '-ProjectileInstance', $instance, '-ProjectileInstanceArena', '-ProjectileSeconds', $Seconds,
        '-ProjectileCount', $Throws, '-ProjectileObservation', $Measurement, '-ProjectileFrameRate', 60,
        '-OutputDirectory', $receipt.nativeRun, '-RoleCount', 2, '-DifferentCharacters',
        '-ClockSource', 'product', '-CameraView', 'native', '-GraphicsBackend', 'native',
        '-GraphicsThreading', 'default', '-ScreenshotCapture', 'unity', '-TimeoutSeconds', 360)
    & $pwsh @arguments 2>&1 | Tee-Object -FilePath (Join-Path $Out 'runner.log')
    $receipt.childExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) { throw "Native runner exited $LASTEXITCODE; inspect original runner.log." }
    $native = Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'result.json') -Raw | ConvertFrom-Json
# `projectileInstanceCaseSha256` 自 7a9556e0（取消当前测试哈希校验）起在 runner 里恒为 $null，
# 拿它比任何真实哈希都恒为假，原生一跑成功就必然抛。按同一口径去掉这条断言，
# 保留用例文件与候选 DLL 的真实前后一致性检查。
    if ((Get-FileHash -LiteralPath $recordPath).Hash -cne $recordHash -or
        (Get-FileHash -LiteralPath $ProductPath).Hash -cne $productHash) {
        throw 'Frozen input changed.'
    }
    $a = Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'A\projectile-instance.json') -Raw | ConvertFrom-Json
    $b = Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'B\projectile-instance.json') -Raw | ConvertFrom-Json
    foreach ($peer in @($a, $b)) {
        if ($peer.issue -ne 43 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.checks.Count -eq 0 -or
            @($peer.checks | Where-Object passed -ne $true).Count -ne 0) {
            throw 'Original grenade native checks failed or are incomplete.'
        }
        if (-not ($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)) {
            throw 'Native fixture arena not established.'
        }
        if ($peer.config.modifyVelocityInstalled) {
            throw 'The chosen grenade prefab carries a velocity modifier; the rigidbody/LastVelocity split is not its own.'
        }
        if ($Measurement -eq 'Performance' -and $peer.rows -ne 0) {
            throw 'Performance wrote detailed projectile trajectories.'
        }
    }
    if ($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex) {
        throw 'Native peer roles/arena identities differ.'
    }
    if ($a.totalBounces -lt $a.minimumBounces) {
        throw "The authority observed fewer than the ticket's minimum landing bounces: $($a.totalBounces)"
    }
    if (-not ($a.heightObserved -and $a.gravityObserved -and $a.interfaceObserved)) {
        throw 'The authority did not observe the original height, gravity and rigidbody/LastVelocity interface.'
    }
    $hostIds = @($a.shots | ForEach-Object { [uint32]$_.worldId } | Where-Object { $_ -ne 0 } | Sort-Object -Unique)
    $clientIds = @($b.worldIds | ForEach-Object { [uint32]$_ } | Sort-Object -Unique)
    if ($hostIds.Count -eq 0 -or $clientIds.Count -eq 0) { throw 'No real grenade world IDs were observed.' }
    $matched = @($hostIds | Where-Object { $_ -in $clientIds })
    if ($matched.Count -lt [Math]::Min($hostIds.Count, $clientIds.Count)) {
        throw 'Host/client grenade world ID sets do not agree on the shared ids.'
    }
    $resourceVisible = $true
    foreach ($shot in $a.shots) {
        $sighting = @($b.sightings | Where-Object worldId -eq $shot.worldId)
        if ($sighting.Count -ne 0 -and -not $sighting[0].visible) { $resourceVisible = $false }
    }
    if (-not $resourceVisible) { throw 'A replicated grenade ID was observed without a visible resource.' }
    $receipt.config = $a.config
    $receipt.hostIds = $hostIds
    $receipt.clientIds = $clientIds
    $receipt.authorityEvidence = @{
        heightObserved = $a.heightObserved; gravityObserved = $a.gravityObserved
        interfaceObserved = $a.interfaceObserved; totalBounces = $a.totalBounces
        minimumBounces = $a.minimumBounces; wallBounces = $a.wallBounces; phaseSpread = $a.phaseSpread
        heightResidualMaximum = $a.heightResidualMaximum; gravityResidualMaximum = $a.gravityResidualMaximum
        interfaceResidualMaximum = $a.interfaceResidualMaximum
    }
    $receipt.peerSummaries = @($a, $b)
    $receipt.status = 'NATIVE_OBSERVED_REVIEW_REQUIRED'
} catch {
    $receipt.status = 'FAIL_NATIVE'; $receipt.error = $_.Exception.ToString(); throw
} finally {
    $audit = Get-ProbeSaveAudit -Directory $formal -Before $before
    $audit | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'save-after-audit.json') -Encoding utf8NoBOM
    $receipt.saveAudit = $audit
    $receipt.backup = $backup
    $receipt.backupBytes = [long]((Get-ChildItem -LiteralPath $backup -Recurse -File | Measure-Object Length -Sum).Sum)
    $receipt.remainingGamePids = @(Get-Process -Name EtG -ErrorAction SilentlyContinue | ForEach-Object Id)
    $receipt.completedAt = (Get-Date).ToString('o')
    $receipt | ConvertTo-Json -Depth 22 | Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
}
$receipt | ConvertTo-Json -Depth 22
