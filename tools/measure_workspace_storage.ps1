param(
    [Parameter(Mandatory)][string[]]$Path,
    [Parameter(Mandatory)][string]$Output
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }

Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

public static class WorkspaceStorage {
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
    private static string NativePath(string path) {
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;
        if (path.StartsWith(@"\\", StringComparison.Ordinal)) return @"\\?\UNC\" + path.Substring(2);
        return @"\\?\" + path;
    }
    public sealed class Group {
        public string Path;
        public long Files, LogicalBytes, AllocatedPathBytes, UniqueAllocatedBytes, HardLinkedPaths;
    }
    public sealed class LargeFile {
        public string Path;
        public long LogicalBytes, AllocatedBytes;
        public uint Links;
    }
    public sealed class Report {
        public List<Group> Groups = new List<Group>();
        public List<LargeFile> LargeFiles = new List<LargeFile>();
        public List<string> SkippedReparsePoints = new List<string>();
        public List<string> Errors = new List<string>();
        public long UniqueAllocatedBytes;
    }
    public static Report Measure(string[] roots) {
        var report = new Report();
        var identities = new HashSet<string>(StringComparer.Ordinal);
        foreach (string root in roots) {
            var groups = new Dictionary<string, Group>(StringComparer.OrdinalIgnoreCase);
            var pending = new Stack<DirectoryInfo>();
            pending.Push(new DirectoryInfo(root));
            while (pending.Count != 0) {
                DirectoryInfo directory = pending.Pop();
                try {
                    foreach (FileSystemInfo entry in directory.EnumerateFileSystemInfos()) {
                        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) {
                            report.SkippedReparsePoints.Add(entry.FullName);
                            continue;
                        }
                        if (entry is DirectoryInfo child) {
                            pending.Push(child);
                            continue;
                        }
                        var file = (FileInfo)entry;
                        string relative = System.IO.Path.GetRelativePath(root, file.FullName);
                        int separator = relative.IndexOf(System.IO.Path.DirectorySeparatorChar);
                        string groupPath = separator < 0 ? root :
                            System.IO.Path.Combine(root, relative.Substring(0, separator));
                        if (!groups.TryGetValue(groupPath, out Group group)) {
                            group = new Group { Path = groupPath };
                            groups.Add(groupPath, group);
                        }
                        try {
                            Info info;
                            using (var stream = File.Open(file.FullName, FileMode.Open, FileAccess.Read,
                                FileShare.ReadWrite | FileShare.Delete)) {
                                if (!GetFileInformationByHandle(stream.SafeFileHandle, out info))
                                    throw new Win32Exception(Marshal.GetLastWin32Error());
                            }
                            uint high;
                            uint low = GetCompressedFileSizeW(NativePath(file.FullName), out high);
                            int error = Marshal.GetLastWin32Error();
                            if (low == UInt32.MaxValue && error != 0) throw new Win32Exception(error);
                            long allocated = checked((long)(((ulong)high << 32) | low));
                            long size = checked((long)(((ulong)info.SizeHigh << 32) | info.SizeLow));
                            group.Files++;
                            group.LogicalBytes += size;
                            group.AllocatedPathBytes += allocated;
                            if (info.Links > 1) group.HardLinkedPaths++;
                            string identity = info.Volume + ":" + info.IndexHigh + ":" + info.IndexLow;
                            if (identities.Add(identity)) {
                                group.UniqueAllocatedBytes += allocated;
                                report.UniqueAllocatedBytes += allocated;
                            }
                            if (size >= 64L * 1024 * 1024)
                                report.LargeFiles.Add(new LargeFile {
                                    Path=file.FullName, LogicalBytes=size, AllocatedBytes=allocated, Links=info.Links
                                });
                        } catch (Exception ex) {
                            report.Errors.Add(file.FullName + ": " + ex.Message);
                        }
                    }
                } catch (Exception ex) {
                    report.Errors.Add(directory.FullName + ": " + ex.Message);
                }
            }
            report.Groups.AddRange(groups.Values);
        }
        return report;
    }
}
'@

$roots = @($Path | ForEach-Object {
    $item = Get-Item -LiteralPath (Resolve-Path -LiteralPath $_).Path
    if (-not $item.PSIsContainer) { throw "Not a directory: $_" }
    $ancestor = $item
    while ($null -ne $ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Reparse root ancestor: $($ancestor.FullName)"
        }
        $ancestor = $ancestor.Parent
    }
    $item.FullName
})
$destination = [IO.Path]::GetFullPath($Output)
if (Test-Path -LiteralPath $destination) { throw "Report already exists: $destination" }
$started = Get-Date
$before = (Get-PSDrive G).Free
$measurement = [WorkspaceStorage]::Measure($roots)
$report = [ordered]@{
    started = $started.ToString('o')
    finished = (Get-Date).ToString('o')
    roots = $roots
    volumeFreeBefore = $before
    volumeFreeAfter = (Get-PSDrive G).Free
    measurement = $measurement
    note = 'Read-only; reparse points skipped. Unique allocation counted once across all roots. Hard links outside these roots may still retain storage.'
}
$json = $report | ConvertTo-Json -Depth 8
$stream = [IO.File]::Open($destination, [IO.FileMode]::CreateNew)
$writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
try { $writer.WriteLine($json) } finally { $writer.Dispose() }
$measurement.Groups | Sort-Object UniqueAllocatedBytes -Descending | Select-Object -First 30 Path, Files,
    @{n='LogicalGiB';e={[math]::Round($_.LogicalBytes / 1GB, 3)}},
    @{n='UniqueAllocatedGiB';e={[math]::Round($_.UniqueAllocatedBytes / 1GB, 3)}}
[pscustomobject]@{
    Report = $destination
    UniqueAllocatedGiB = [math]::Round($measurement.UniqueAllocatedBytes / 1GB, 3)
    Errors = $measurement.Errors.Count
    SkippedReparsePoints = $measurement.SkippedReparsePoints.Count
}
