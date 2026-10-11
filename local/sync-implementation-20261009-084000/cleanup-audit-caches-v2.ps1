param([switch]$Execute)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }

$ledger = (Resolve-Path -LiteralPath $PSScriptRoot).Path
$local = Split-Path -Parent $ledger
$project = Split-Path -Parent $local
if ((Split-Path -Leaf $ledger) -ne 'sync-implementation-20261009-084000' -or
    (Split-Path -Leaf $local) -ne 'local') { throw 'Unexpected ledger location' }

function Read-Json([string]$Path) {
    Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -AsHashtable
}
function Assert-Regular([string]$Path) {
    $resolved = (Resolve-Path -LiteralPath $Path).Path
    if (-not $resolved.StartsWith($project + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Outside project: $resolved"
    }
    $item = Get-Item -LiteralPath $resolved
    if ($item.PSIsContainer) { throw "Expected file: $resolved" }
    $ancestor = $item
    while ($null -ne $ancestor) {
        if (($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Reparse point: $($ancestor.FullName)"
        }
        $ancestor = if ($ancestor -is [IO.FileInfo]) { $ancestor.Directory } else { $ancestor.Parent }
    }
    return $item
}
function Identity([string]$Path, [string]$Expected = '') {
    $item = Assert-Regular $Path
    $hash = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash
    if ($Expected -and $hash -ne $Expected) { throw "Hash mismatch: $Path" }
    return [ordered]@{ path = $item.FullName; sha256 = $hash; size = $item.Length }
}
function Assert-Idle {
    $busy = @(Get-CimInstance Win32_Process | Where-Object {
        $_.Name -match '^(python.*|py|dotnet|EtG|Enter the Gungeon)\.exe$'
    })
    if ($busy.Count) { throw "Relevant runtime is active; no cleanup: $($busy.ProcessId -join ',')" }
}
function Write-FreshJson([string]$Path, $Value) {
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew)
    $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
    try { $writer.WriteLine(($Value | ConvertTo-Json -Depth 24)) } finally { $writer.Dispose() }
}

Assert-Idle
$progressPath = Join-Path $project 'tools\sync_implementation_progress.json'
$progress = Read-Json $progressPath
$current = $progress.phaseZero.currentFullAudit
. (Join-Path $ledger 'audit-storage-policy.ps1')
$keep = @(Get-AuditStorageKeep -Ledger $ledger -Local $local -Audit $current)
$currentAudit = (Resolve-Path -LiteralPath (Join-Path $project $current.path)).Path
$previousAudit = (Resolve-Path -LiteralPath (Join-Path $project $current.priorAudit)).Path
if ((Split-Path -Parent $currentAudit) -ne $local -or
    (Split-Path -Parent $previousAudit) -ne $local) { throw 'Unexpected active audit paths' }

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$out = Join-Path $ledger "cache-cleanup-$stamp"
$null = New-Item -ItemType Directory -Path $out
$candidates = [Collections.Generic.List[object]]::new()
$skipped = [Collections.Generic.List[object]]::new()
$deps = @('code-inventory.jsonl', 'resource-inventory.jsonl', 'derived-inventory.jsonl',
    'code-relations.jsonl', 'resource-relations.jsonl', 'derived-relations.jsonl',
    'code-unresolved.jsonl', 'resource-unresolved.jsonl', 'derived-unresolved.jsonl',
    'resource-details.jsonl')

foreach ($dir in Get-ChildItem -LiteralPath $local -Directory -Filter 'sync-audit-*' | Sort-Object Name) {
    $db = Join-Path $dir.FullName 'audit.sqlite'
    if (-not (Test-Path -LiteralPath $db)) { continue }
    $validationPath = Join-Path $dir.FullName 'audit-validation.json'
    $manifestPath = Join-Path $dir.FullName 'pipeline-manifest.json'
    $executionPath = Join-Path $dir.FullName 'pipeline-execution.json'
    if ($dir.Name -in $keep -or -not (Test-Path -LiteralPath $validationPath) -or
        -not (Test-Path -LiteralPath $manifestPath) -or -not (Test-Path -LiteralPath $executionPath)) {
        $skipped.Add(@{ path = $db; reason = 'baseline/current/previous or incomplete audit' })
        continue
    }
    $validation = Read-Json $validationPath
    $execution = Read-Json $executionPath
    if ($validation.status -ne 'PASS' -or @($validation.checks.Values | Where-Object { $_ -ne $true }).Count -or
        -not $execution.finished -or @($execution.commands | Where-Object { $_.exitCode -ne 0 }).Count) {
        $skipped.Add(@{ path = $db; reason = 'failed or unfinished audit retained' })
        continue
    }
    $manifest = Read-Json $manifestPath
    if (-not $manifest.stages.graph.cacheOnly.ContainsKey('audit.sqlite')) {
        throw "Not explicitly a derived cache: $db"
    }
    $index = Read-Json (Join-Path $dir.FullName 'index.json')
    if (@($index.artifacts | Where-Object { $_.path -eq $db }).Count) {
        throw "Database is a primary deliverable: $db"
    }
    $sources = @{}
    foreach ($stage in @('code', 'resources', 'derive')) {
        foreach ($entry in $manifest.stages[$stage].outputs.GetEnumerator()) {
            $sources[$entry.Key] = $entry.Value
        }
    }
    $retained = @(
        foreach ($name in $deps) {
            if (-not $sources.ContainsKey($name)) { throw "Missing reconstruction identity: $name" }
            Identity (Join-Path $dir.FullName $name) $sources[$name]
        }
        foreach ($entry in $manifest.stages.graph.outputs.GetEnumerator()) {
            Identity (Join-Path $dir.FullName $entry.Key) $entry.Value
        }
        foreach ($name in @('graph.py', 'audit.py')) {
            Identity (Join-Path $project "tools\sync_audit\$name") $manifest.tools[$name]
        }
        Identity $validationPath
        Identity $executionPath
        Identity $manifestPath
        Identity (Join-Path $dir.FullName 'index.json')
    )
    $record = Identity $db $manifest.stages.graph.cacheOnly.'audit.sqlite'
    if ((Split-Path -Parent $record.path) -ne $dir.FullName -or
        (Split-Path -Parent $dir.FullName) -ne $local -or
        (Split-Path -Leaf $record.path) -ne 'audit.sqlite') { throw 'Deletion boundary mismatch' }
    $record.reason = 'Completed superseded audit; explicitly cacheOnly; all reconstruction inputs and tools match'
    $record.retained = $retained
    $candidates.Add($record)
    Write-Host "Verified disposable cache: $($dir.Name)"
}
$latestMatrix = Get-ChildItem -LiteralPath $ledger -File -Filter 'matrix-v*.json' |
    Where-Object { $_.Name -match '^matrix-v[0-9]+\.json$' } |
    Sort-Object { [int]($_.BaseName -replace '^matrix-v', '') } -Descending |
    Select-Object -First 1
if ($null -eq $latestMatrix) { throw 'No published checkpoint found' }
$protected = @(
    Identity $progressPath
    Identity $latestMatrix.FullName
    foreach ($audit in @($currentAudit, $previousAudit, (Join-Path $local $keep[0]))) {
        Identity (Join-Path $audit 'audit.sqlite')
    }
)
$totalBytes = 0L
foreach ($record in $candidates) { $totalBytes += [long]$record['size'] }
$plan = [ordered]@{
    created = (Get-Date).ToString('o'); project = $project; execute = [bool]$Execute
    policy = 'Only exact audit.sqlite files below superseded successful direct local/sync-audit-* directories'
    replayBoundary = 'Historical full cache verification is unavailable after eviction. Reconstruct graph in fresh scratch with retained inputs/tools; never refinalize or overwrite a frozen audit.'
    candidates = @($candidates.ToArray()); skipped = @($skipped.ToArray()); protected = $protected
    script = (Identity $PSCommandPath); policyScript = (Identity (Join-Path $ledger 'audit-storage-policy.ps1'))
    files = $candidates.Count
    bytes = $totalBytes
}
Write-FreshJson (Join-Path $out 'plan.json') $plan
if (-not $Execute) {
    @{ status = 'PLANNED'; out = $out; files = $plan.files; bytes = $plan.bytes } | ConvertTo-Json
    return
}

$removed = [Collections.Generic.List[object]]::new()
$failure = $null
try {
    Assert-Idle
    foreach ($record in $candidates) {
        $null = Identity $record.path $record.sha256
        $lock = [IO.File]::Open($record.path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None)
        $lock.Dispose()
        Remove-Item -LiteralPath $record.path -ErrorAction Stop
        if (Test-Path -LiteralPath $record.path) { throw "Removal failed: $($record.path)" }
        $removed.Add(@{ path = $record.path; sha256 = $record.sha256; bytes = $record.size })
        Write-Host "Removed cache: $($record.path)"
    }
    foreach ($record in $protected) { $null = Identity $record.path $record.sha256 }
} catch { $failure = $_.ToString() } finally {
    $removedBytes = 0L
    foreach ($record in $removed) { $removedBytes += [long]$record['bytes'] }
    $result = [ordered]@{
        status = $(if ($null -eq $failure) { 'PASS' } else { 'FAIL' })
        error = $failure; removed = @($removed.ToArray()); files = $removed.Count
        removedLogicalBytes = $removedBytes
        plan = (Identity (Join-Path $out 'plan.json'))
        keptCurrentPreviousBaselineHashes = ($null -eq $failure)
        productChanged = $false; nativeExecuted = $false
    }
    Write-FreshJson (Join-Path $out 'result.json') $result
    @{ status = $result.status; out = $out; files = $result.files; bytes = $result.removedLogicalBytes } | ConvertTo-Json
}
if ($null -ne $failure) { throw $failure }
