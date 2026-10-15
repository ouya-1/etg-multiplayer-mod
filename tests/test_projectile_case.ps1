#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$Case,
    [ValidateSet('Offline','Native')][string]$Mode = 'Offline',
    [string]$Out,
    [string]$ProductPath,
    [ValidateRange(1,2048)][int]$Count = 48,
    [ValidateRange(5,90)][int]$Seconds = 15,
    [ValidateSet('Motion','Performance','Allocation')][string]$Measurement = 'Motion',
    [ValidateSet('default','single')][string]$GraphicsThreading = 'default',
    [ValidateSet('legacy','script-overlap')][string]$WaveMode = 'legacy',
    # g166/g167 fixed integration interface: the packet observer's own bound, forwarded to the
    # native runner and on to the game argv. Default 8192 and the 16..65536 range are the
    # agreed contract; this wrapper only forwards the request.
    [ValidateRange(16,65536)][int]$PacketObservationCapacity = 8192,
    [switch]$List
)
$ErrorActionPreference = 'Stop'
# g166: the overlap schedule is a real two-peer native load, so it is observed on the same
# measurement paths as the rest of the native case -- including the default-thread Performance
# run.  g164 wrongly refused Performance here; the only remaining overlap admission is that it
# is Native-only, because there is no offline substitute for a native script-tick load.  The
# request/actual mode and the defaultPerformanceEligible=false boundary on the receipt are
# unchanged, so an overlap run is still not published as a performance acceptance.
if ($WaveMode -ne 'legacy' -and $Mode -eq 'Offline') {
    throw 'WaveMode script-overlap is a Native-only load; there is no offline substitute.'
}
# Single-variable graphics-threading diagnostic admission. The default path is unchanged; a
# non-default request is only a bounded Native single-threaded diagnostic and must be rejected
# before any output directory or save backup is created.
if ($GraphicsThreading -ne 'default') {
    if ($Mode -ne 'Native') { throw 'GraphicsThreading single is a Native-only diagnostic, not an offline substitute.' }
    if ($Measurement -ne 'Motion' -and $Measurement -ne 'Allocation') {
        throw 'GraphicsThreading single is admitted only for Motion or Allocation observation, never Performance.'
    }
}
$project = Split-Path $PSScriptRoot -Parent
$catalogPath = Join-Path $PSScriptRoot 'projectile-cases.json'
$catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json
if ($catalog.schema -ne 1 -or @($catalog.cases.id | Select-Object -Unique).Count -ne $catalog.cases.Count) {
    throw 'Invalid projectile case catalog.'
}
if ($List) { $catalog.cases | Format-Table id,issue,offlineCase,native -AutoSize; return }
$selected = @($catalog.cases | Where-Object id -CEQ $Case)
if ($selected.Count -ne 1) { throw 'Select exactly one known case with -Case; use -List.' }
$selected = $selected[0]
if (-not $Out) { throw 'A fresh build child is required with -Out.' }
$Out = [IO.Path]::GetFullPath($Out)
$build = [IO.Path]::GetFullPath((Join-Path $project 'build')) + '\'
if (-not $Out.StartsWith($build, [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $Out)) { throw 'Output must be a fresh build child.' }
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
    schema=1; case=$Case; issue=$selected.issue; mode=$Mode; status='INCOMPLETE'
    catalogSha256=(Get-FileHash -LiteralPath $catalogPath).Hash
    runnerSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash
    head=(git -C $project rev-parse HEAD); startedAt=(Get-Date).ToString('o')
    requestedGraphicsThreading=$GraphicsThreading
    requestedWaveMode=$WaveMode
    requestedPacketObservationCapacity=$PacketObservationCapacity
    actualWaveMode=$null
    defaultPerformanceEligible=$false
    nativeIsolationVerified=$false; issueClosureEligible=$false
}
if ($Mode -eq 'Offline') {
    if (-not $selected.offlineCase) { throw 'This case requires native geometry evidence; no position-only substitute.' }
    try {
        & $pwsh -NoProfile -File (Join-Path $PSScriptRoot 'test_projectile_motion.ps1') -Out $Out -Case $selected.offlineCase
        $receipt.childExit = $LASTEXITCODE
        $result = Get-Content -LiteralPath (Join-Path $Out 'result.json') -Raw | ConvertFrom-Json
        $receipt.status = $result.status
        $receipt.checks = $result.checks
        if ($LASTEXITCODE -ne 0 -or $result.status -cne 'PASS_OFFLINE' -or $result.checks -ne 1) {
            throw 'The selected independent motion case did not pass.'
        }
    } finally {
        if (Test-Path -LiteralPath $Out) {
            $childResultPath = Join-Path $Out 'result.json'
            $receipt.cleanup = [ordered]@{status='UNVERIFIED';reason='Child cleanup receipt is missing; no retry attempted.'}
            try {
                if (Test-Path -LiteralPath $childResultPath -PathType Leaf) {
                    $childResult = Get-Content -LiteralPath $childResultPath -Raw | ConvertFrom-Json
                    # The child owns cleanup. A blocked attempt must not be retried by this wrapper.
                    if ($null -ne $childResult.cleanup) { $receipt.cleanup = $childResult.cleanup }
                }
            } catch {
                $receipt.cleanup.reason = 'Child cleanup receipt could not be read; no retry attempted.'
                $receipt.cleanup.error = $_.Exception.Message
            }
            $receipt.completedAt = (Get-Date).ToString('o')
            $receipt | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
        }
    }
} else {
    if (-not $selected.native -or -not $ProductPath) { throw 'Native case and source-bound ProductPath required.' }
    if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Existing game; nothing launched.' }
    $ProductPath = (Resolve-Path -LiteralPath $ProductPath).Path
    $receipt.productPath = $ProductPath
    $receipt.productSha256 = (Get-FileHash -LiteralPath $ProductPath).Hash
    $manifestPath = Join-Path (Split-Path $ProductPath -Parent) 'result.json'
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    if (-not $manifest.ok -or $manifest.stage -cne 'compiled' -or
        $manifest.retained.state -cne 'RETAINED' -or $manifest.retained.path -ine $ProductPath -or
        $manifest.retained.sha256 -cne $receipt.productSha256) {
        throw 'ProductPath must match a successful source-bound private build manifest.'
    }
    $receipt.productManifest = @{path=$manifestPath;sha256=(Get-FileHash -LiteralPath $manifestPath).Hash
        sources=$manifest.identityFence.sources.digest;sourceCount=$manifest.identityFence.sources.count}
    $receipt.measurement = $Measurement
    $receipt.count = $Count
    $receipt.seconds = $Seconds
    $receipt.nativeDiagnostic = ($GraphicsThreading -ne 'default')
    $receipt.diagnosticScope = if ($GraphicsThreading -ne 'default') {
        'single-variable-graphics-threading-observation; not a default-performance acceptance label'
    } else { 'default-graphics-threading-observation' }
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
    try {
        $arguments = @('-NoProfile','-File',(Join-Path $PSScriptRoot 'run_real_play_probe.ps1'),
            '-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived','-ProductPath',$ProductPath,
            '-ProjectileCase',$Case,'-ProjectileCount',$Count,'-ProjectileSeconds',$Seconds,
            '-ProjectileFrameRate',60,'-OutputDirectory',$native,'-RoleCount',2,'-DifferentCharacters',
            '-ClockSource','product','-CameraView','native','-GraphicsBackend','native',
            '-GraphicsThreading',$GraphicsThreading,'-ProjectileWaveMode',$WaveMode,
            '-PacketObservationCapacity',$PacketObservationCapacity,
            '-ScreenshotCapture','unity','-TimeoutSeconds',300)
        if ($Measurement -eq 'Motion') { $arguments += '-ProjectileMotionTrace' }
        if ($Measurement -eq 'Allocation') { $arguments += '-ProjectileAllocationTrace' }
        & $pwsh @arguments 2>&1 | Tee-Object -FilePath (Join-Path $Out 'runner.log')
        $receipt.childExit = $LASTEXITCODE
        $receipt.status = if ($LASTEXITCODE -eq 0) { 'NATIVE_OBSERVED_REVIEW_REQUIRED' } else { 'FAIL_NATIVE' }
        # The mode that really ran is read back from the product's own evidence, not restated
        # from the request: a run that silently fell back to legacy must not be published as
        # an overlap observation.
        $evidence = @(Get-ChildItem -LiteralPath $native -Filter 'projectile-case.json' -Recurse -File)
        if ($evidence.Count -eq 2) {
            $modes = @($evidence | ForEach-Object { (Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json).waveMode } |
                Sort-Object -Unique)
            if ($modes.Count -eq 1) { $receipt.actualWaveMode = $modes[0] }
            else { $receipt.actualWaveMode = 'MIXED:' + ($modes -join '|') }
        }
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
    if ($receipt.childExit -ne 0) { throw 'Native case failed; inspect the independent receipt.' }
}
$receipt | ConvertTo-Json -Depth 8
