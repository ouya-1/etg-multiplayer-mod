param([switch]$Execute)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$ledger = (Resolve-Path -LiteralPath $PSScriptRoot).Path
$local = Split-Path -Parent $ledger
$project = Split-Path -Parent $local
if ((Split-Path -Leaf $ledger) -ne 'sync-implementation-20261009-084000' -or
    (Split-Path -Leaf $local) -ne 'local') { throw 'Unexpected workspace' }

Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
public static class AuditDuplicateStorage {
    [StructLayout(LayoutKind.Sequential)]
    private struct Info {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }
    [DllImport("kernel32.dll", SetLastError=true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out Info info);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    private static extern uint GetCompressedFileSizeW(string path, out uint high);
    public static long[] Read(string path) {
        Info info;
        using (FileStream file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read)) {
            if (!GetFileInformationByHandle(file.SafeFileHandle, out info))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        uint high;
        uint low = GetCompressedFileSizeW(path, out high);
        int error = Marshal.GetLastWin32Error();
        if (low == UInt32.MaxValue && error != 0) throw new Win32Exception(error);
        return new long[] { info.Links, checked((long)(((ulong)high << 32) | low)) };
    }
}
'@

function Read-Json([string]$Path) { Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -AsHashtable }
function Hash([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
function Assert-Idle {
    $busy = @(Get-CimInstance Win32_Process | Where-Object {
        $_.Name -match '^(python.*|py|dotnet|EtG|Enter the Gungeon|compact)\.exe$'
    })
    if ($busy.Count) { throw "Runtime active: $($busy.ProcessId -join ',')" }
}
function Checked-File([string]$Path) {
    $item = Get-Item -LiteralPath (Resolve-Path -LiteralPath $Path).Path
    if ($item.PSIsContainer -or $item.Directory.Parent.FullName -ne $local -or
        $item.Directory.Name -notlike 'sync-audit-*' -or
        $item.Extension -notin @('.json', '.jsonl')) { throw "Outside audit text boundary: $Path" }
    $ancestor = $item
    while ($null -ne $ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Reparse point: $($ancestor.FullName)"
        }
        $ancestor = if ($ancestor -is [IO.FileInfo]) { $ancestor.Directory } else { $ancestor.Parent }
    }
    return $item
}
function Write-Fresh([string]$Path, $Value) {
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew)
    $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
    try { $writer.WriteLine(($Value | ConvertTo-Json -Depth 18)) } finally { $writer.Dispose() }
}

Assert-Idle
$progressPath = Join-Path $project 'tools\sync_implementation_progress.json'
$progress = Read-Json $progressPath
$audit = $progress.phaseZero.currentFullAudit
. (Join-Path $ledger 'audit-storage-policy.ps1')
$keep = @(Get-AuditStorageKeep -Ledger $ledger -Local $local -Audit $audit)
$pinned = @{}
foreach ($prior in Get-ChildItem -LiteralPath $ledger -Directory -Filter 'audit-duplicate-cleanup-*') {
    $priorPlanPath = Join-Path $prior.FullName 'plan.json'
    if (-not (Test-Path -LiteralPath $priorPlanPath)) { continue }
    $priorPlan = Read-Json $priorPlanPath
    foreach ($original in $priorPlan.retained) {
        $item = Checked-File $original.path
        $pinned[$item.FullName] = $true
    }
}
$rows = [Collections.Generic.List[object]]::new()
foreach ($directory in Get-ChildItem -LiteralPath $local -Directory -Filter 'sync-audit-*') {
    $manifestPath = Join-Path $directory.FullName 'pipeline-manifest.json'
    if (-not (Test-Path -LiteralPath $manifestPath)) { continue }
    $eligible = $false
    $validationPath = Join-Path $directory.FullName 'audit-validation.json'
    $executionPath = Join-Path $directory.FullName 'pipeline-execution.json'
    if ($directory.Name -notin $keep -and (Test-Path -LiteralPath $validationPath) -and
        (Test-Path -LiteralPath $executionPath)) {
        $validation = Read-Json $validationPath
        $execution = Read-Json $executionPath
        $eligible = $validation.status -eq 'PASS' -and
            @($validation.checks.Values | Where-Object { $_ -ne $true }).Count -eq 0 -and
            [bool]$execution.finished -and @($execution.commands | Where-Object { $_.exitCode -ne 0 }).Count -eq 0
    }
    $manifest = Read-Json $manifestPath
    $seen = @{}
    foreach ($stage in $manifest.stages.Values) {
        foreach ($entry in $stage.outputs.GetEnumerator()) {
            $path = Join-Path $directory.FullName $entry.Key
            if ($seen.ContainsKey($path) -or -not (Test-Path -LiteralPath $path)) { continue }
            $seen[$path] = $true
            $item = Get-Item -LiteralPath $path
            if ($item.Extension -notin @('.json', '.jsonl') -or $item.Length -lt 1MB) { continue }
            $item = Checked-File $path
            $rows.Add([pscustomobject]@{path=$item.FullName; sha256=$entry.Value; size=$item.Length
                eligible=($eligible -and -not $pinned.ContainsKey($item.FullName))
                manifest=$manifestPath; manifestSha256=(Hash $manifestPath)})
        }
    }
}
$removals = [Collections.Generic.List[object]]::new()
$retained = [Collections.Generic.List[object]]::new()
foreach ($group in $rows | Group-Object sha256 | Where-Object Count -gt 1) {
    $ordered = @($group.Group | Sort-Object eligible,path)
    $canonical = $ordered[0]
    $targets = @($ordered | Select-Object -Skip 1 | Where-Object eligible)
    if (-not $targets.Count) { continue }
    if ((Hash $canonical.path) -ne $canonical.sha256) { throw "Retained identity drift: $($canonical.path)" }
    $retained.Add(@{path=$canonical.path; sha256=$canonical.sha256; size=$canonical.size})
    foreach ($target in $targets) {
        if ($target.size -ne $canonical.size -or (Hash $target.path) -ne $canonical.sha256) {
            throw "Duplicate mismatch: $($target.path)"
        }
        $storage = [AuditDuplicateStorage]::Read($target.path)
        if ($storage[0] -ne 1) { throw "Existing hard links require separate review: $($target.path)" }
        $removals.Add([ordered]@{path=$target.path; sha256=$target.sha256; logicalBytes=$target.size
            allocatedBytes=$storage[1]; retainedPath=$canonical.path
            manifest=$target.manifest; manifestSha256=$target.manifestSha256
            reason='Superseded successful audit; byte-identical original retained at recorded path'})
        Write-Host "Verified duplicate: $($target.path)"
    }
}
if (-not $removals.Count) {
    @{status='NOTHING_TO_REMOVE'; files=0} | ConvertTo-Json
    return
}
$protectedPaths = @($progressPath
    (Get-ChildItem -LiteralPath $ledger -File -Filter 'matrix-v*.json').FullName
    (Get-ChildItem -LiteralPath (Join-Path $project 'src') -File -Filter '*.cs').FullName)
$protected = @(foreach ($path in $protectedPaths) { @{path=$path; sha256=(Hash $path)} })
$out = Join-Path $ledger ('audit-duplicate-cleanup-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out -ErrorAction Stop
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $out 'executed-script.ps1')
Copy-Item -LiteralPath (Join-Path $ledger 'audit-storage-policy.ps1') -Destination (Join-Path $out 'audit-storage-policy.ps1')
$plan = [ordered]@{execute=[bool]$Execute; retained=$retained.ToArray(); removals=$removals.ToArray()
    protected=$protected; keepAudits=$keep; scriptSha256=(Hash (Join-Path $out 'executed-script.ps1'))
    policyScriptSha256=(Hash (Join-Path $out 'audit-storage-policy.ps1'))
    pinnedFromEarlierCleanups=@($pinned.Keys)
    replayBoundary='Historical paths listed in removals will be absent. Restore each from retainedPath after matching sha256 before replay. Raw bytes remain available; no historical manifest is rewritten.'}
Write-Fresh (Join-Path $out 'plan.json') $plan
if (-not $Execute) {
    @{status='PLANNED'; out=$out; files=$removals.Count} | ConvertTo-Json
    return
}
$removed = [Collections.Generic.List[object]]::new()
$failure = $null
try {
    Assert-Idle
    foreach ($row in $retained) {
        $null = Checked-File $row.path
        if ((Hash $row.path) -ne $row.sha256) { throw "Retained identity drift: $($row.path)" }
    }
    foreach ($row in $removals) {
        $file = Checked-File $row.path
        if ($file.Directory.Name -in $keep -or (Hash $row.path) -ne $row.sha256 -or
            (Hash $row.manifest) -ne $row.manifestSha256) { throw "Deletion input drift: $($row.path)" }
        $lock = [IO.File]::Open($row.path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None)
        $lock.Dispose()
        Remove-Item -LiteralPath $row.path -ErrorAction Stop
        if (Test-Path -LiteralPath $row.path) { throw "Removal failed: $($row.path)" }
        $removed.Add($row)
        Write-Host "Deleted duplicate $($removed.Count)/$($removals.Count): $($row.path)"
    }
    foreach ($row in @($retained.ToArray()) + $protected) {
        if ((Hash $row.path) -ne $row.sha256) { throw "Retained content changed: $($row.path)" }
    }
} catch { $failure = $_.ToString() } finally {
    $logical = 0L
    $allocated = 0L
    foreach ($row in $removed) { $logical += $row.logicalBytes; $allocated += $row.allocatedBytes }
    $result = [ordered]@{status=$(if ($null -eq $failure) {'PASS'} else {'FAIL'}); error=$failure
        files=$removed.Count; logicalBytesRemoved=$logical; allocatedBytesReleased=$allocated
        removed=$removed.ToArray(); planSha256=(Hash (Join-Path $out 'plan.json'))
        productChanged=$false; nativeExecuted=$false}
    Write-Fresh (Join-Path $out 'result.json') $result
    @{status=$result.status; out=$out; files=$result.files; releasedGiB=[math]::Round($allocated/1GB,3)} | ConvertTo-Json
}
if ($null -ne $failure) { throw $failure }
