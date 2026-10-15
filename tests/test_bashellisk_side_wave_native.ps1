#requires -Version 7.0
# Dedicated native wrapper for one admitted projectile instance (tests/projectile-instances/<id>.json).
# It keeps the same safety gates as the projectile-case wrapper: private source-bound manifest,
# formal save backup plus after-audit, real child exit code, remaining process receipt. The
# graphics-threading switch is a motion diagnostic only and can never be a performance label.
[CmdletBinding()]
param(
    [ValidateSet('bashellisk-side-wave')][string]$Instance = 'bashellisk-side-wave',
    [string]$Out,
    [string]$ProductPath,
    [ValidateRange(5,90)][int]$Seconds = 15,
    [ValidateSet('Motion','Performance')][string]$Measurement = 'Motion',
    [ValidateSet('default','single')][string]$GraphicsThreading = 'default'
)
$ErrorActionPreference = 'Stop'
if ($Measurement -ne 'Motion') {
    throw 'This wrapper is a motion observation entry; a performance label is not accepted.'
}
if ($GraphicsThreading -ne 'default' -and $Measurement -ne 'Motion') {
    throw 'GraphicsThreading single is admitted only as a motion diagnostic.'
}
$project = Split-Path $PSScriptRoot -Parent
$instancePath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "projectile-instances\$Instance.json"))
if (-not $instancePath.StartsWith($PSScriptRoot + '\projectile-instances\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Instance record escaped the instance test directory.'
}
$instanceCaseSha256 = (Get-FileHash -LiteralPath $instancePath).Hash
$instanceCase = Get-Content -LiteralPath $instancePath -Raw | ConvertFrom-Json
if ((Get-FileHash -LiteralPath $instancePath).Hash -cne $instanceCaseSha256) {
    throw 'Instance record changed while reading admission.'
}
if ($instanceCase.schema -ne 1 -or $instanceCase.issue_id -lt 1 -or -not $instanceCase.native_entry -or
    $instanceCase.native_entry.admitted -ne $true) {
    throw 'Instance record does not admit a native entry.'
}
if (-not $Out) { throw 'A fresh build child is required with -Out.' }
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
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
if (-not (Test-Path -LiteralPath $pwsh -PathType Leaf)) { throw 'Verified PowerShell 7 is unavailable.' }
$receipt = [ordered]@{
    schema=1; instance=$Instance; case=$Instance; issue=$instanceCase.issue_id; mode='Native'; status='INCOMPLETE'
    instanceCase=$instancePath; instanceCaseSha256=$instanceCaseSha256
    wrapperSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash
    runnerSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1')).Hash
    head=(git -C $project rev-parse HEAD); startedAt=(Get-Date).ToString('o')
    measurement=$Measurement; seconds=$Seconds; targetFrameRate=60; projectileCount=2
    requestedGraphicsThreading=$GraphicsThreading
    nativeDiagnostic=($GraphicsThreading -ne 'default')
    diagnosticScope=if ($GraphicsThreading -ne 'default') {
        'single-variable-graphics-threading-motion-observation; not a default-performance acceptance label'
    } else { 'motion-observation; not a performance qualification and not issue closure' }
    defaultPerformanceEligible=$false
    nativeIsolationVerified=$false; issueClosureEligible=$false; peerIdMatch=$false
}
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Existing game; nothing launched.' }
if (-not $ProductPath) { throw 'A source-bound -ProductPath is required.' }
$ProductPath = (Resolve-Path -LiteralPath $ProductPath).Path
$receipt.productPath = $ProductPath
$receipt.productSha256 = (Get-FileHash -LiteralPath $ProductPath).Hash
$manifestPath = Join-Path (Split-Path $ProductPath -Parent) 'result.json'
if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
    throw 'ProductPath must match a successful source-bound private build manifest.'
}
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if (-not $manifest.ok -or $manifest.stage -cne 'compiled' -or
    $manifest.retained.state -cne 'RETAINED' -or $manifest.retained.path -ine $ProductPath -or
    $manifest.retained.sha256 -cne $receipt.productSha256) {
    throw 'ProductPath must match a successful source-bound private build manifest.'
}
$receipt.productManifest = @{path=$manifestPath;sha256=(Get-FileHash -LiteralPath $manifestPath).Hash
    sources=$manifest.identityFence.sources.digest;sourceCount=$manifest.identityFence.sources.count}
$null = New-Item -ItemType Directory -Path $Out
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')
$formal = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
$backup = Join-Path $Out 'formal-save-backup'
$null = New-Item -ItemType Directory -Path $backup
$before = @(Get-ProbeSaveSnapshot -Directory $formal)
Copy-ProbeFullSaveBackup -Directory $formal -Before $before -Destination $backup
$before | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'save-before.json') -Encoding utf8NoBOM
$native = Join-Path $Out 'native'
# A/B 归属核对：A 捕获的真实 host world IDs 必须与 B 实际观察到的 replica IDs 完全一致（集合相等），
# 且两侧 instance/issue/role 身份自证；不接受"任意两个 ID"或只比数量。
function Assert-NativePeerIdentity {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Native, [Parameter(Mandatory)][string]$Instance,
        [Parameter(Mandatory)][int]$Issue, [Parameter(Mandatory)][System.Collections.IDictionary]$Receipt)
    $Receipt.peerIdMatch = $false
    try {
        $hostEvidence = Get-Content -LiteralPath (Join-Path $Native 'A\projectile-instance.json') -Raw | ConvertFrom-Json
        $clientEvidence = Get-Content -LiteralPath (Join-Path $Native 'B\projectile-instance.json') -Raw | ConvertFrom-Json
        if ($hostEvidence.schema -ne 1 -or $clientEvidence.schema -ne 1 -or
            $hostEvidence.instanceId -cne $Instance -or $clientEvidence.instanceId -cne $Instance -or
            $hostEvidence.role -cne 'A' -or $clientEvidence.role -cne 'B' -or
            $hostEvidence.issue -ne $Issue -or $clientEvidence.issue -ne $Issue) {
            throw 'Native instance evidence identity mismatch between peers.'
        }
        if ($hostEvidence.bullets -isnot [array] -or $clientEvidence.replicas -isnot [array]) {
            throw 'Native instance evidence is missing its structured projectile arrays.'
        }
        foreach ($peer in @($hostEvidence, $clientEvidence)) {
            if ($peer.checks -isnot [array] -or $peer.checks.Count -eq 0 -or
                @($peer.checks | Where-Object { $_.passed -cne $true }).Count -ne 0) {
                throw 'Native instance evidence is missing checks or reports failed checks.'
            }
        }
        $hostIds = @($hostEvidence.bullets | ForEach-Object { [uint32]$_.worldId } | Sort-Object -Unique)
        $clientIds = @($clientEvidence.replicas | ForEach-Object { [uint32]$_.worldId } | Sort-Object -Unique)
        $Receipt.hostWorldIds = $hostIds
        $Receipt.clientWorldIds = $clientIds
        if ($hostEvidence.bullets.Count -ne 2 -or $clientEvidence.replicas.Count -ne 2 -or
            $hostIds.Count -ne 2 -or $clientIds.Count -ne 2 -or $hostIds -contains 0 -or $clientIds -contains 0 -or
            (Compare-Object -ReferenceObject $hostIds -DifferenceObject $clientIds)) {
            throw "Native instance world IDs differ between peers: A=$($hostIds -join ',') B=$($clientIds -join ',')"
        }
        $Receipt.peerIdMatch = $true
    } catch {
        $Receipt.status = 'FAIL_PEER_IDENTITY'
        $Receipt.peerIdentityError = $_.Exception.Message
        throw
    }
}

try {
    $arguments = @('-NoProfile','-File',(Join-Path $PSScriptRoot 'run_real_play_probe.ps1'),
        '-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived','-ProductPath',$ProductPath,
        '-ProjectileInstance',$Instance,'-ProjectileSeconds',$Seconds,
        '-ProjectileCount',2,'-ProjectileFrameRate',60,'-OutputDirectory',$native,'-RoleCount',2,'-DifferentCharacters',
        '-ClockSource','product','-CameraView','native','-GraphicsBackend','native',
        '-GraphicsThreading',$GraphicsThreading,'-ScreenshotCapture','unity','-TimeoutSeconds',300)
    & $pwsh @arguments 2>&1 | Tee-Object -FilePath (Join-Path $Out 'runner.log')
    $receipt.childExit = $LASTEXITCODE
    $receipt.status = if ($LASTEXITCODE -eq 0) { 'NATIVE_OBSERVED_REVIEW_REQUIRED' } else { 'FAIL_NATIVE' }
    $nativeReceipt = Get-Content -LiteralPath (Join-Path $native 'result.json') -Raw | ConvertFrom-Json
    $receipt.instanceInputMatch = $nativeReceipt.projectileInstanceCaseSha256 -ceq $instanceCaseSha256
    if (-not $receipt.instanceInputMatch) {
        $receipt.status = 'FAIL_INSTANCE_INPUT'
        throw 'Native instance input differs from wrapper admission.'
    }
    if ($receipt.childExit -eq 0) {
        Assert-NativePeerIdentity -Native $native -Instance $Instance -Issue $instanceCase.issue_id -Receipt $receipt
    }
} catch {
    if ($receipt.status -in @('INCOMPLETE','NATIVE_OBSERVED_REVIEW_REQUIRED')) { $receipt.status = 'FAIL_WRAPPER' }
    $receipt.error = $_.Exception.ToString()
    throw
} finally {
    $audit = Get-ProbeSaveAudit -Directory $formal -Before $before
    $audit | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'save-after-audit.json') -Encoding utf8NoBOM
    $receipt.backup = $backup
    $receipt.backupBytes = [long]((Get-ChildItem -LiteralPath $backup -Recurse -File | Measure-Object Length -Sum).Sum)
    $receipt.saveAudit = $audit
    $receipt.nativeRun = $native
    $receipt.saveChangesAuthorized = $true
    $receipt.remainingGamePids = @(Get-Process -Name EtG -ErrorAction SilentlyContinue | ForEach-Object Id)
    $receipt.completedAt = (Get-Date).ToString('o')
    $receipt | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
}
if ($receipt.childExit -ne 0) { throw 'Native instance failed; inspect the independent receipt.' }
$receipt | ConvertTo-Json -Depth 8
