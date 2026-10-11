param([switch]$Execute, [string]$SampleAudit = '', [string]$SampleFile = '')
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
using System.ComponentModel;
using System.Runtime.InteropServices;
public static class AuditAllocatedBytes {
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    private static extern uint GetCompressedFileSizeW(string path, out uint high);
    public static long Read(string path) {
        uint high;
        uint low = GetCompressedFileSizeW(path, out high);
        int error = Marshal.GetLastWin32Error();
        if (low == UInt32.MaxValue && error != 0) throw new Win32Exception(error);
        return checked((long)(((ulong)high << 32) | low));
    }
}
'@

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
    try { $writer.WriteLine(($Value | ConvertTo-Json -Depth 15)) } finally { $writer.Dispose() }
}
function Hash([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }

Assert-Idle
$files = @(
    foreach ($directory in Get-ChildItem -LiteralPath $local -Directory -Filter 'sync-audit-*') {
        if ($SampleAudit -and $directory.Name -ne $SampleAudit) { continue }
        foreach ($file in Get-ChildItem -LiteralPath $directory.FullName -File) {
            if ($file.Extension -notin @('.json', '.jsonl') -or $file.Length -lt 1MB) { continue }
            if ($SampleFile -and $file.Name -ne $SampleFile) { continue }
            if ($file.Attributes -band [IO.FileAttributes]::Compressed) { continue }
            Checked-File $file.FullName
        }
    }
)
if (-not $files.Count) {
    @{status='NOTHING_TO_COMPACT'; files=0} | ConvertTo-Json
    return
}
$out = Join-Path $ledger ('audit-text-compaction-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out -ErrorAction Stop
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $out 'executed-script.ps1')
$records = @(
    foreach ($file in $files) {
        [ordered]@{path=$file.FullName; sha256=(Hash $file.FullName); logicalBytes=$file.Length
            allocatedBefore=[AuditAllocatedBytes]::Read($file.FullName)}
    }
)
$protectedPaths = @(
    (Join-Path $project 'tools\sync_implementation_progress.json')
    (Get-ChildItem -LiteralPath $ledger -File -Filter 'matrix-v*.json').FullName
    (Get-ChildItem -LiteralPath (Join-Path $project 'src') -File -Filter '*.cs').FullName
)
$protected = @(foreach ($path in $protectedPaths) { @{path=$path; sha256=(Hash $path)} })
$plan = [ordered]@{
    policy='NTFS lossless compression only; no deletion, deduplication aliases, archive relocation, or content edits'
    execute=[bool]$Execute; files=$records; protected=$protected
    scriptSha256=(Hash (Join-Path $out 'executed-script.ps1'))
    rollback='compact.exe /U <exact path> restores uncompressed storage without changing file content'
}
Write-Fresh (Join-Path $out 'plan.json') $plan
if (-not $Execute) {
    @{status='PLANNED'; out=$out; files=$records.Count} | ConvertTo-Json
    return
}
$completed = [Collections.Generic.List[object]]::new()
$failure = $null
try {
    Assert-Idle
    foreach ($record in $records) {
        $file = Checked-File $record.path
        if ((Hash $file.FullName) -ne $record.sha256) { throw "Input drift: $($file.FullName)" }
        $lock = [IO.File]::Open($file.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None)
        $lock.Dispose()
        $output = & "$env:SystemRoot\System32\compact.exe" /C /Q $file.FullName 2>&1
        $exit = $LASTEXITCODE
        $log = Join-Path $out ('compact-' + $completed.Count + '.log')
        [IO.File]::WriteAllLines($log, [string[]]$output, [Text.UTF8Encoding]::new($false))
        if ($exit -ne 0) { throw "compact.exe exit $exit for $($file.FullName)" }
        $afterHash = Hash $file.FullName
        if ($afterHash -ne $record.sha256) { throw "Content mismatch: $($file.FullName)" }
        $allocated = [AuditAllocatedBytes]::Read($file.FullName)
        $completed.Add([ordered]@{path=$file.FullName; sha256=$afterHash; logicalBytes=$record.logicalBytes
            allocatedBefore=$record.allocatedBefore; allocatedAfter=$allocated
            bytesReleased=($record.allocatedBefore-$allocated); log=$log; exitCode=$exit})
        Write-Host "Verified $($completed.Count)/$($records.Count): $($file.Directory.Name)/$($file.Name)"
    }
    foreach ($row in $protected) {
        if ((Hash $row.path) -ne $row.sha256) { throw "Protected content changed: $($row.path)" }
    }
} catch { $failure = $_.ToString() } finally {
    $released = 0L
    foreach ($row in $completed) { $released += $row.bytesReleased }
    $result = [ordered]@{
        status=$(if ($null -eq $failure) {'PASS'} else {'FAIL'}); error=$failure
        files=$completed.Count; bytesReleased=$released; completed=$completed.ToArray()
        planSha256=(Hash (Join-Path $out 'plan.json')); productChanged=$false; nativeExecuted=$false
    }
    Write-Fresh (Join-Path $out 'result.json') $result
    @{status=$result.status; out=$out; files=$result.files; releasedGiB=[math]::Round($released/1GB,3)} | ConvertTo-Json
}
if ($null -ne $failure) { throw $failure }
