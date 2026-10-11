[CmdletBinding(DefaultParameterSetName = 'Accepted')]
param(
    [Parameter(Mandatory = $true, ParameterSetName = 'Accepted')][string]$CheckpointResult,
    [Parameter(Mandatory = $true, ParameterSetName = 'Failed')][string]$FailedAuditEvidence
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$ledger = [IO.Path]::GetFullPath($PSScriptRoot)
$project = [IO.Directory]::GetParent([IO.Directory]::GetParent($ledger).FullName).FullName
$accepted = $PSCmdlet.ParameterSetName -eq 'Accepted'
if ($accepted) {
    $checkpointPath = (Resolve-Path -LiteralPath $CheckpointResult).Path
    if (-not $checkpointPath.StartsWith($ledger + '\checkpoint-validation-v46-', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Checkpoint result is outside the V46 ledger scope.'
    }
    $checkpoint = Get-Content -LiteralPath $checkpointPath -Raw | ConvertFrom-Json
    if ($checkpoint.status -ne 'PASS' -or @($checkpoint.checks | Where-Object { -not $_.passed }).Count) {
        throw 'Checkpoint validation did not pass.'
    }
    if ((Get-FileHash -LiteralPath $checkpoint.matrix.path -Algorithm SHA256).Hash -cne $checkpoint.matrix.sha256) {
        throw 'Checkpoint matrix identity changed.'
    }
    $specificEvidence = @("$ledger\matrix-v46.json", $checkpoint.integration.path, $checkpointPath)
} else {
    $failurePath = (Resolve-Path -LiteralPath $FailedAuditEvidence).Path
    if (-not $failurePath.StartsWith($ledger + '\v46-protection-drift-', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Failed audit evidence is outside the V46 ledger scope.'
    }
    $failure = Get-Content -LiteralPath $failurePath -Raw | ConvertFrom-Json
    if ($failure.status -ne 'EVIDENCE_CAPTURED_NOT_ACCEPTED' -or $failure.auditStatus -ne 'FAIL' -or
        $failure.candidatePublished -or $failure.newExceptionsAdded -or
        $failure.changedFiles -ne 12 -or $failure.newFiles -ne 2) {
        throw 'Unexpected failed audit evidence.'
    }
    foreach ($entry in @($failure.snapshots) + @($failure.evidence)) {
        if ((Get-FileHash -LiteralPath $entry.frozen -Algorithm SHA256).Hash -cne $entry.sha256) {
            throw "Failure evidence changed: $($entry.frozen)"
        }
    }
    $specificEvidence = @($failurePath,
        "$project\local\sync-audit-20261010-203940-539\audit-validation.json",
        "$project\local\sync-audit-20261010-203940-539\protection-check.json")
}
$live = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -match '^(python|python3|py|csc|dotnet|EtG)\.exe$' })
if ($live.Count) { throw 'A relevant compiler, test, audit or game process is still live.' }
$evidence = @(
    "$ledger\before.json", "$ledger\matrix-v45.json",
    "$project\local\sync-audit-20261010-194527-218\inputs.json",
    "$project\local\sync-audit-20261010-203940-539\inputs.json",
    "$project\local\sync-audit-20261010-203940-539\index.json",
    "$ledger\recovery-journal-income-review-20261010-2037\result.json"
) + $specificEvidence
$evidenceHashes = @()
foreach ($path in $evidence) {
    if (Select-String -LiteralPath $path -SimpleMatch '__pycache__' -Quiet) {
        throw "Cache evidence dependency requires review: $path"
    }
    $evidenceHashes += @{ path = $path; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
}
$roots = @('tools\sync_audit\__pycache__', 'tests\sync_audit\__pycache__', 'tests\__pycache__')
$files = @()
$resolvedRoots = @()
foreach ($relative in $roots) {
    $root = [IO.Path]::GetFullPath((Join-Path $project $relative))
    if (-not $root.StartsWith($project + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Path escaped project.' }
    if (-not (Test-Path -LiteralPath $root)) { continue }
    for ($parent = Get-Item -LiteralPath $root; $null -ne $parent; $parent = $parent.Parent) {
        if ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse ancestry: $($parent.FullName)" }
    }
    $resolvedRoots += $root
    foreach ($file in Get-ChildItem -LiteralPath $root -Force) {
        if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $file.Name -notmatch '^(?<module>.+)\.cpython-\d+(?:\.opt-\d+)?\.pyc$') { throw 'Unexpected cache entry.' }
        $source = Join-Path ([IO.Directory]::GetParent($root).FullName) ($Matches.module + '.py')
        $sourceItem = Get-Item -LiteralPath $source
        if ($sourceItem.PSIsContainer -or ($sourceItem.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Invalid regeneration source: $source"
        }
        $files += [ordered]@{ path = $file.FullName; bytes = $file.Length;
            sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash;
            source = $source; sourceSha256 = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash }
    }
}
$out = Join-Path $ledger ('cache-cleanup-v46-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
[void](New-Item -ItemType Directory -Path $out)
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $out 'cleanup-v46-python-cache.ps1')
[ordered]@{ roots = $resolvedRoots; files = $files; evidence = $evidenceHashes;
    reason = 'Regenerable CPython bytecode only; sources, results, raw logs and native resources retained.';
    liveProcesses = 0; checkpointAccepted = $accepted } | ConvertTo-Json -Depth 8 |
    Set-Content -LiteralPath (Join-Path $out 'plan.json') -Encoding utf8NoBOM
$removed = @()
[long]$removedBytes = 0
$status = 'FAIL'
try {
    foreach ($file in $files) {
        if ((Get-FileHash -LiteralPath $file.path -Algorithm SHA256).Hash -cne $file.sha256 -or
            (Get-FileHash -LiteralPath $file.source -Algorithm SHA256).Hash -cne $file.sourceSha256) {
            throw "Input changed during cache cleanup: $($file.path)"
        }
        $stream = [IO.File]::Open($file.path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None)
        $stream.Dispose()
        Remove-Item -LiteralPath $file.path -Force
        if (Test-Path -LiteralPath $file.path) { throw "Cache still present: $($file.path)" }
        $removed += $file.path
        $removedBytes += [long]$file.bytes
    }
    foreach ($root in $resolvedRoots) {
        if (@(Get-ChildItem -LiteralPath $root -Force).Count) { throw "Cache directory changed: $root" }
        Remove-Item -LiteralPath $root -Force
    }
    foreach ($file in $files) {
        if ((Get-FileHash -LiteralPath $file.source -Algorithm SHA256).Hash -cne $file.sourceSha256) {
            throw "Regeneration source changed: $($file.source)"
        }
    }
    foreach ($entry in $evidenceHashes) {
        if ((Get-FileHash -LiteralPath $entry.path -Algorithm SHA256).Hash -cne $entry.sha256) {
            throw "Evidence changed: $($entry.path)"
        }
    }
    $status = 'PASS'
} finally {
    [ordered]@{ status = $status; removed = $removed; removedBytes = $removedBytes; checkpointAccepted = $accepted;
        planSha256 = (Get-FileHash -LiteralPath (Join-Path $out 'plan.json') -Algorithm SHA256).Hash;
        scriptSha256 = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
    [ordered]@{ status = $status; count = $removed.Count; bytes = $removedBytes; out = $out } |
        ConvertTo-Json -Compress | Write-Output
}
