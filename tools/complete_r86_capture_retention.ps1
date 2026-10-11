param([switch]$Apply)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = (Resolve-Path -LiteralPath (Join-Path $project 'build/real-play-20261007-161135-942')).Path
$manifestPath = Join-Path $run 'reconcile/r87-r86-compact-retention.json'
$auditPath = Join-Path $run 'reconcile/r87-r86-independent-audit-v2.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json -DateKind String
$audit = Get-Content -LiteralPath $auditPath -Raw | ConvertFrom-Json -DateKind String
$reportPath = Join-Path $run 'reconcile/r87-r86-retention-cleanup.json'
if (Test-Path -LiteralPath $reportPath) { throw "Cleanup report already exists: $reportPath" }
if ($manifest.runAbsPath -ne $run) { throw 'Manifest run identity mismatch' }
$keep = @($manifest.retainedEvidence)
$delete = @($manifest.deletionProposal.entries)
if ($keep.Count -ne 50 -or $delete.Count -ne 2630) { throw 'Unexpected reviewed retention scope' }
$planned = [System.Collections.Generic.Dictionary[string, object]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($entry in @($keep) + @($delete)) {
    $path = [IO.Path]::GetFullPath($entry.absPath)
    if (!$planned.TryAdd($path, $entry)) { throw "Duplicate retained/deleted path: $path" }
    $relative = [IO.Path]::GetRelativePath($run, $path)
    if ($relative -notmatch '^[AB][\\/]captures[\\/][0-9]{6}-[^\\/]+\.png$') {
        throw "Path outside exact capture allowlist: $path"
    }
    $item = Get-Item -LiteralPath $path
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse file: $path" }
    if ($item.Length -ne $entry.bytes -or (Get-FileHash -LiteralPath $path).Hash -ne $entry.sha256) {
        throw "Capture changed: $path"
    }
}
$actual = @()
$metadata = @()
foreach ($role in @('A', 'B')) {
    foreach ($directory in @($run, (Join-Path $run $role), (Join-Path $run "$role/captures"))) {
        if ((Get-Item -LiteralPath $directory).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Reparse directory: $directory"
        }
    }
    $actual += @(Get-ChildItem -LiteralPath (Join-Path $run "$role/captures") -File -Filter '*.png')
    $metadata += @(Get-ChildItem -LiteralPath (Join-Path $run "$role/captures") -File |
        Where-Object Extension -ne '.png' | ForEach-Object {
            [pscustomobject]@{ path=$_.FullName; hash=(Get-FileHash -LiteralPath $_.FullName).Hash }
        })
}
if ($actual.Count -ne $planned.Count) { throw 'Capture inventory is not fully partitioned' }
foreach ($item in $actual) {
    if (!$planned.ContainsKey($item.FullName)) { throw "Unplanned capture: $($item.FullName)" }
}
$missing = @($audit.inventoryErrors | Where-Object { $_ -like 'Missing receipt:*' })
if ($missing.Count -ne 21 -or $audit.inventoryErrors.Count -ne 21) { throw 'Unexpected prior audit failures' }
foreach ($errorLabel in $missing) {
    if ($errorLabel -notmatch '^Missing receipt: ([AB])/captures/([0-9]{6})\.json$') {
        throw "Unknown receipt label: $errorLabel"
    }
    $role = $Matches[1]
    $sequence = [int]$Matches[2]
    $entries = @($keep | Where-Object { $_.role -eq $role -and $_.sequence -eq $sequence })
    if ($entries.Count -ne 1 -or !$entries[0].receiptMissing) { throw "Missing receipt evidence not retained: $errorLabel" }
}
$summary = [ordered]@{
    run=$run; manifestSha256=(Get-FileHash -LiteralPath $manifestPath).Hash
    verifiedUtc=[DateTime]::UtcNow.ToString('o'); keepCount=$keep.Count; deleteCount=$delete.Count
    deleteBytes=($delete | Measure-Object -Property bytes -Sum).Sum
    preservedFailureLabels=$missing; imageViewingPerformed=$false; applied=$false
}
if (!$Apply) { [pscustomobject]$summary | ConvertTo-Json -Depth 4; return }
$removed = [System.Collections.Generic.List[string]]::new()
$failure = $null
try {
    foreach ($entry in $delete) {
        $path = [IO.Path]::GetFullPath($entry.absPath)
        if ((Get-FileHash -LiteralPath $path).Hash -ne $entry.sha256) { throw "Capture changed before deletion: $path" }
        Remove-Item -LiteralPath $path
        $removed.Add($path)
    }
    foreach ($entry in $keep) {
        if ((Get-FileHash -LiteralPath $entry.absPath).Hash -ne $entry.sha256) {
            throw "Retained capture changed: $($entry.absPath)"
        }
    }
    foreach ($entry in $metadata) {
        if ((Get-FileHash -LiteralPath $entry.path).Hash -ne $entry.hash) { throw "Capture metadata changed: $($entry.path)" }
    }
    $remaining = @(foreach ($role in @('A', 'B')) {
        Get-ChildItem -LiteralPath (Join-Path $run "$role/captures") -File -Filter '*.png'
    })
    if ($remaining.Count -ne $keep.Count) { throw 'Post-cleanup capture count mismatch' }
    $summary.applied = $true
}
catch { $failure = $_.Exception.Message }
finally {
    $summary.removedPaths = @($removed)
    $summary.metadataFilesVerified = $metadata.Count
    $summary.completedUtc = [DateTime]::UtcNow.ToString('o')
    $summary.failure = $failure
    [pscustomobject]$summary | ConvertTo-Json -Depth 5 |
        Set-Content -LiteralPath $reportPath -Encoding utf8
}
if ($failure) { throw $failure }
[pscustomobject]@{ report=$reportPath; removed=$removed.Count; retained=$keep.Count; metadataVerified=$metadata.Count }
