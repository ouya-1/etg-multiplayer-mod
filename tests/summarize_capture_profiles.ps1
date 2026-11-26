param(
    [Parameter(Mandatory = $true)][string]$PerformanceRun,
    [Parameter(Mandatory = $true)][string]$MotionRun,
    [Parameter(Mandatory = $true)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$PerformanceRun = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PerformanceRun)
$MotionRun = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($MotionRun)
$OutputDirectory = (New-Item -ItemType Directory -Force -Path $OutputDirectory).FullName

# #270 A/B summarizer (scheme A, repository script). It never turns missing data into 0/PASS:
# Performance heavy collectors that report any runtime activity are VIOLATION; a missing receipt is
# INVALID; a header-only frame table is INVALID; Motion evidence that is absent/empty is INVALID and
# never displayed as a performance number. Performance motion metrics are always SKIPPED_BY_PROFILE.

function Read-Json([string]$path) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $null }
    try { return (Get-Content -LiteralPath $path -Raw | ConvertFrom-Json) } catch { return $null }
}
function Read-ClosedProfile([string]$dir, [string]$role, [string]$profile) {
    $r = Read-Json (Join-Path $dir 'capture-profile.json')
    if ($r.role -ceq $role -and $r.profile -ceq $profile -and $r.phase -ceq 'close' -and
        $r.closeReason -ceq 'probe-close' -and @($r.collectors | Where-Object kind -eq 'heavy').Count -gt 0) { return $r }
}
function Get-Percentiles([double[]]$values) {
    if ($null -eq $values -or $values.Count -eq 0) { return [ordered]@{ count = 0; p50 = $null; p95 = $null; p99 = $null; max = $null } }
    $sorted = @($values | Sort-Object)
    function Pick([int]$q) {
        $index = [math]::Ceiling($sorted.Count * $q / 100.0) - 1
        if ($index -lt 0) { $index = 0 }
        if ($index -ge $sorted.Count) { $index = $sorted.Count - 1 }
        return [math]::Round($sorted[$index], 3)
    }
    return [ordered]@{ count = $sorted.Count; p50 = (Pick 50); p95 = (Pick 95); p99 = (Pick 99); max = [math]::Round($sorted[$sorted.Count - 1], 3) }
}
function Get-RoleMetrics([string]$runDir, [string]$role) {
    $roleDir = Join-Path $runDir $role
    $status = Read-Json (Join-Path $roleDir 'frame-times-status.json')
    $framePath = Join-Path $roleDir 'frame-times.tsv'
    $rows = @()
    if (Test-Path -LiteralPath $framePath) {
        $lines = @(Get-Content -LiteralPath $framePath)
        foreach ($line in ($lines | Select-Object -Skip 1)) {
            if ($line.Trim().Length -eq 0) { continue }
            $parts = $line -split [char]9
            if ($parts.Count -lt 11) { continue }
            try {
                $rows += [pscustomobject]@{
                    seconds = [double]::Parse($parts[0], [Globalization.CultureInfo]::InvariantCulture)
                    deltaMs = [double]::Parse($parts[1], [Globalization.CultureInfo]::InvariantCulture)
                    frame = [int]$parts[2]
                    loading = ($parts[3] -eq 'True')
                    gc0 = [int]$parts[6]; gc1 = [int]$parts[7]; gc2 = [int]$parts[8]
                }
            } catch { continue }
        }
    }
    $deltas = @($rows | ForEach-Object { $_.deltaMs })
    $all = Get-Percentiles $deltas
    $gcFrames = [System.Collections.Generic.List[double]]::new()
    $nonGcFrames = [System.Collections.Generic.List[double]]::new()
    $previous = $null
    foreach ($row in $rows) {
        if ($null -eq $previous) { $previous = $row; continue }
        # #270 R2: gc0 delta only, the same criterion analyze_probe_experience.ps1 and the ticket use.
        $gcDelta = $row.gc0 - $previous.gc0
        if ($gcDelta -gt 0) { $gcFrames.Add($row.deltaMs) } else { $nonGcFrames.Add($row.deltaMs) }
        $previous = $row
    }
    $gc = Get-Percentiles $gcFrames.ToArray()
    $nonGc = Get-Percentiles $nonGcFrames.ToArray()
    $over50 = @($deltas | Where-Object { $_ -gt 50 }).Count
    $over100 = @($deltas | Where-Object { $_ -gt 100 }).Count
    $loading = @($rows | Where-Object { $_.loading }).Count
    $verdict = if ($rows.Count -gt 0 -and $status.closeReason -ceq 'probe-close' -and $status.rows -eq $rows.Count) { 'OK' } else { 'INVALID' }
    return [ordered]@{
        role = $role
        frameRows = $rows.Count
        frameStatus = if ($null -ne $status) { [string]$status.closeReason } else { 'MISSING' }
        frameVerdict = $verdict
        gcCriterion = 'gc0-delta'
        gcScope = 'whole-run-all-frames'
        observedSeconds = if ($rows.Count -gt 0) { [math]::Round(($rows[$rows.Count - 1].seconds - $rows[0].seconds), 3) } else { 0 }
        percentilesMs = $all
        over50 = $over50
        over100 = $over100
        loadingFrames = $loading
        gc = [ordered]@{ count = $gc.count; percentilesMs = $gc }
        nonGc = [ordered]@{ count = $nonGc.count; percentilesMs = $nonGc }
    }
}
function Get-PerformanceIsolation([string]$runDir, [string[]]$roles) {
    $collectors = [ordered]@{}
    $invalid = @()
    foreach ($role in $roles) {
        $receipt = Read-ClosedProfile (Join-Path $runDir $role) $role 'Performance'
        if ($null -eq $receipt) { $invalid += $role; continue }
        foreach ($collector in @($receipt.collectors)) {
            if ($collector.kind -ne 'heavy') { continue }
            $name = [string]$collector.name
            if (-not $collectors.Contains($name)) {
                $collectors[$name] = [ordered]@{ collector = $name; verdict = 'ISOLATED'; installed = $false; executedTotal = 0; patches = 0; patchAudit = '' }
            }
            $entry = $collectors[$name]
            $executedTotal = 0
            if ($null -ne $collector.executed) { foreach ($prop in $collector.executed.PSObject.Properties) { $executedTotal += [long]$prop.Value } }
            if ($entry.executedTotal -lt $executedTotal) { $entry.executedTotal = $executedTotal }
            if ($collector.installed -eq $true) { $entry.installed = $true; $entry.verdict = 'VIOLATION' }
            if ($executedTotal -ne 0) { $entry.verdict = 'VIOLATION' }
            if ($null -ne $collector.patches -and [long]$collector.patches -ne 0) { $entry.patches = [long]$collector.patches; $entry.verdict = 'VIOLATION' }
            if ($null -eq $collector.patches -or $collector.patchAudit -eq 'unavailable') { $entry.patchAudit = 'unavailable'; $entry.verdict = 'VIOLATION' }
            elseif ([string]::IsNullOrEmpty($entry.patchAudit)) { $entry.patchAudit = [string]$collector.patchAudit }
        }
    }
    $list = @($collectors.Values)
    $verdict = if ($invalid.Count) { 'INVALID' } else { 'ISOLATED' }
    foreach ($entry in $list) {
        if ($entry.verdict -eq 'VIOLATION') { $verdict = 'VIOLATION' }
        elseif ($invalid.Count) { $entry.verdict = 'UNCOVERED' }
    }
    return [ordered]@{ verdict = $verdict; collectors = $list; invalidRoles = $invalid }
}
function Get-MotionEvidence([string]$runDir, [string[]]$roles) {
    $ends = foreach ($role in $roles) {
        $dir = Join-Path $runDir $role
        $receipt = Read-ClosedProfile $dir $role 'Motion'
        $trace = @($receipt.collectors | Where-Object name -ceq 'projectile-motion-trace')
        $status = Read-Json (Join-Path $dir 'projectile-motion-status.json')
        $tracePath = Join-Path $dir 'projectile-motion.tsv'
        $fileRows = $null
        $wrongRole = $false
        if ([IO.File]::Exists($tracePath)) {
            $header = $true
            foreach ($line in [IO.File]::ReadLines($tracePath)) {
                if ($header) {
                    if (!$line.StartsWith("phase`tchannel`trole`tframe`t", [StringComparison]::Ordinal)) { break }
                    $fileRows = 0; $header = $false
                } elseif ($line.Length) {
                    $fileRows++
                    if (($line -split "`t", 4)[2] -cne $role) { $wrongRole = $true }
                }
            }
        }
        $complete = $status.exportComplete -is [bool] -and $status.exportComplete -and $null -ne $status.rows -and
            $null -ne $fileRows -and $fileRows -eq $status.rows -and $fileRows -eq $status.exportRows
        $reason = if (!$receipt -or $receipt.diagnosticOnly -ne $true) { 'CAPTURE_PROFILE_RECEIPT_INVALID' }
            elseif ($trace.Count -ne 1 -or $trace[0].installed -ne $true) { 'CAPTURE_PROFILE_TRACE_NOT_INSTALLED' }
            elseif (!$status) { 'CAPTURE_PROFILE_MOTION_MISSING' }
            elseif ($null -ne $status.rows -and $status.rows -eq 0) { 'CAPTURE_PROFILE_MOTION_EMPTY' }
            elseif ($wrongRole) { 'CAPTURE_PROFILE_MOTION_WRONG_ROLE' }
            elseif ($status.failed -ne $false -or !$complete -or $status.rows -lt 0) { 'CAPTURE_PROFILE_MOTION_EXPORT_INVALID' }
        [pscustomobject]@{role=$role; rows=$status.rows; exportRows=$status.exportRows; fileRows=$fileRows; exportComplete=$complete;
            diagnosticOnly=$receipt.diagnosticOnly; reason=$reason}
    }
    $observed = @($ends | Where-Object { $null -ne $_.rows })
    $verdict = if (!$observed.Count) { 'UNCOVERED' } elseif (@($ends | Where-Object reason).Count) { 'INVALID' } else { 'OK' }
    return [ordered]@{ roles=$ends; rows=if ($observed.Count) { ($observed | Measure-Object rows -Sum).Sum } else { $null };
        exportComplete=!@($ends | Where-Object { !$_.exportComplete }).Count; verdict=$verdict;
        diagnosticOnly=!@($ends | Where-Object { $_.diagnosticOnly -ne $true }).Count }
}

$roles = @('A', 'B')
$errors = [System.Collections.Generic.List[string]]::new()

$performanceRoles = @()
foreach ($role in $roles) { $performanceRoles += Get-RoleMetrics $PerformanceRun $role }
$motionRoles = @()
foreach ($role in $roles) { $motionRoles += Get-RoleMetrics $MotionRun $role }

$isolation = Get-PerformanceIsolation $PerformanceRun $roles
foreach ($entry in @($isolation.collectors)) { if ($entry.verdict -eq 'VIOLATION') { $errors.Add('CAPTURE_PROFILE_MOTION_INSTALLED collector=' + $entry.collector) } }
foreach ($role in $isolation.invalidRoles) { $errors.Add("CAPTURE_PROFILE_RECEIPT_INVALID role=$role") }
$performanceFrameInvalid = $false
foreach ($roleMetrics in $performanceRoles) {
    if ($roleMetrics.frameVerdict -ne 'OK') { $performanceFrameInvalid = $true; $errors.Add('CAPTURE_PROFILE_FRAME_TABLE_INVALID role=' + $roleMetrics.role) }
}
$perfReasons = $errors.ToArray()
$motionEvidence = Get-MotionEvidence $MotionRun $roles
$motionReasons = @(foreach ($end in $motionEvidence.roles) { if ($end.reason) { "$($end.reason) role=$($end.role)" } })
foreach ($reason in $motionReasons) { $errors.Add($reason) }
$performanceVerdict = if ($performanceFrameInvalid -or $isolation.verdict -ne 'ISOLATED') { 'INVALID' } else { 'PASS' }
$motionVerdict = if ($motionEvidence.verdict -eq 'OK') { 'PASS' } else { $motionEvidence.verdict }
$isolationEffective = if ($isolation.verdict -ne 'ISOLATED') { $isolation.verdict } elseif ($motionVerdict -ne 'PASS') { $motionVerdict } else { 'ISOLATED' }

# Per-role frame distributions do not establish matched workload/windows or attribution.
$observerOverhead = 'UNMEASURED_OFFLINE'
$productStutter = if ($performanceFrameInvalid) { 'INVALID' } else { 'PERFORMANCE_FRAME_TABLE_ONLY_NOT_PRODUCT_JUDGEMENT' }

$result = [ordered]@{
    schema = 1
    gcCriterion = 'gc0-delta'
    gcScope = 'whole-run-all-frames'
    performance = [ordered]@{
        run = $PerformanceRun
        verdict = $performanceVerdict
        reasons = $perfReasons
        roles = @($performanceRoles)
        frameTable = [ordered]@{ kind = 'light'; allowed = $true; verdict = $(if ($performanceFrameInvalid) { 'INVALID' } else { 'OK' }) }
        isolation = @($isolation.collectors)
        motionEvidence = [ordered]@{ motionTrace = 'SKIPPED_BY_PROFILE'; effects = 'SKIPPED_BY_PROFILE' }
        diagnosticOnly = $false
    }
    motion = [ordered]@{
        run = $MotionRun
        verdict = $motionVerdict
        reasons = $motionReasons
        diagnosticOnly = $true
        roles = @($motionRoles)
        evidence = $motionEvidence
    }
    conclusions = [ordered]@{
        collectionIsolation = $isolationEffective
        observerOverhead = $observerOverhead
        productStutter = $productStutter
    }
}
$result | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'capture-profile-comparison.json') -Encoding utf8NoBOM

$md = [System.Collections.Generic.List[string]]::new()
$md.Add('# #270 capture profile A/B (offline summarizer)')
$md.Add('')
$md.Add('- performance run: ' + $PerformanceRun)
$md.Add('- motion run: ' + $MotionRun)
$md.Add('- performance verdict: ' + $performanceVerdict)
$md.Add('- motion verdict: ' + $motionVerdict + ' (diagnosticOnly=true)')
$md.Add('- collection isolation: ' + $isolationEffective)
$md.Add('- GC criterion: gc0-delta only (same as analyze_probe_experience.ps1); scope: whole run, all frames (the analyzer further scopes to after-first-floor-ready-not-loading).')
$md.Add('')
$md.Add('| role | frameRows | p50 ms | p95 ms | p99 ms | max ms | >50 | >100 | GC frames | non-GC frames |')
$md.Add('|---|---|---|---|---|---|---|---|---|---|')
foreach ($roleMetrics in $performanceRoles) {
    $md.Add('| perf-' + $roleMetrics.role + ' | ' + $roleMetrics.frameRows + ' | ' + $roleMetrics.percentilesMs.p50 + ' | ' + $roleMetrics.percentilesMs.p95 + ' | ' + $roleMetrics.percentilesMs.p99 + ' | ' + $roleMetrics.percentilesMs.max + ' | ' + $roleMetrics.over50 + ' | ' + $roleMetrics.over100 + ' | ' + $roleMetrics.gc.count + ' | ' + $roleMetrics.nonGc.count + ' |')
}
$md.Add('')
$md.Add('| collector (performance) | verdict | installed | executedTotal | patches | patchAudit |')
$md.Add('|---|---|---|---|---|---|')
foreach ($entry in @($isolation.collectors)) {
    $md.Add('| ' + $entry.collector + ' | ' + $entry.verdict + ' | ' + $entry.installed + ' | ' + $entry.executedTotal + ' | ' + $entry.patches + ' | ' + $entry.patchAudit + ' |')
}
$md.Add('')
$md.Add('| motion evidence | value |')
$md.Add('|---|---|')
$md.Add('| performance motionTrace | SKIPPED_BY_PROFILE |')
$md.Add('| performance effects | SKIPPED_BY_PROFILE |')
$md.Add('| recorded motion rows (available roles) | ' + $(if ($null -eq $motionEvidence.rows) { 'N/A' } else { $motionEvidence.rows }) + ' |')
foreach ($end in $motionEvidence.roles) {
    $md.Add('| motion-' + $end.role + ' recorded / exported rows | ' + $(if ($null -eq $end.rows) { 'N/A' } else { $end.rows }) + ' / ' + $(if ($null -eq $end.exportRows) { 'N/A' } else { $end.exportRows }) + ' |')
}
$md.Add('| motion exportComplete | ' + $motionEvidence.exportComplete + ' |')
$md.Add('| motion evidence verdict | ' + $motionEvidence.verdict + ' |')
$md.Add('')
if ($errors.Count -gt 0) { $md.Add('- named failures: ' + (($errors | Select-Object -Unique) -join ', ')) } else { $md.Add('- named failures: none') }
$md.Add('- observer overhead: ' + $observerOverhead)
$md.Add('- product stutter: ' + $productStutter + ' (not a product performance verdict)')
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'capture-profile-comparison.md'), ($md -join [Environment]::NewLine) + [Environment]::NewLine)

if ($performanceVerdict -ne 'PASS' -or $motionVerdict -ne 'PASS') {
    Write-Output ('capture-profile comparison REJECTED ' + (($errors | Select-Object -Unique) -join ','))
    exit 1
}
Write-Output ('capture-profile comparison PASS isolation=' + $isolationEffective)
exit 0
