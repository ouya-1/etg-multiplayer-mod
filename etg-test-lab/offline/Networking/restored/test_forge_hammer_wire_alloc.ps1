function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '../../../..')
try {
    $path = 'EtgMultiplayerForgeHammerWire.cs'
    $before = (git show "1639cf57:src/$path") -join "`n"
    if ($LASTEXITCODE) { throw 'Missing baseline' }
    $after = Get-Content -Raw (Resolve-EtgmSrc (Join-Path $PSScriptRoot '../../../../src') $path)
    if ($after.Contains('BitConverter.GetBytes(')) { throw 'Temporary byte arrays remain' }
} finally { Pop-Location }

# Same non-symmetric sentinel in both isolated namespaces.
function Fixture($source, $name) {
    $body = $source.Substring($source.IndexOf('namespace EtgMultiplayer'))
    $body.Replace('namespace EtgMultiplayer', "namespace $name") +
        " namespace $name { internal static class WireProtocol { internal const uint Magic = 0x89abcdefU; } }"
}

$runner = @'
public static class ForgeWireCheck
{
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
    }

    static void Equal(byte[] a, byte[] b)
    {
        Check(a.Length == b.Length, "length");
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) throw new Exception("byte " + i);
    }

    static void Read(byte[] p, bool expected)
    {
        Old.ForgeHammerFrame a;
        New.ForgeHammerFrame b;
        Check(Old.ForgeHammerWire.TryRead(p, 255, out a) == expected, "baseline read");
        Check(New.ForgeHammerWire.TryRead(p, 255, out b) == expected, "current read");
        if (expected)
        {
            Equal(p, Old.ForgeHammerWire.Encode(a, 255));
            Equal(p, New.ForgeHammerWire.Encode(b, 255));
        }
    }

    static long Measure(Func<byte[]> encode)
    {
        const int count = 10000;
        for (int i = 0; i < 500; i++) encode();
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < count; i++) encode();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(bytes % count == 0, "unstable allocation");
        return bytes / count;
    }

    public static string Run(int n)
    {
        var a = new Old.ForgeHammerFrame();
        var b = new New.ForgeHammerFrame();
        a.Projectiles = new uint[n];
        b.Projectiles = new uint[n];
        for (int i = 0; i < n; i++)
            a.Projectiles[i] = b.Projectiles[i] = uint.MaxValue - (uint)i;
        a.HammerId = b.HammerId = ushort.MaxValue;
        a.RoomX = b.RoomX = int.MinValue;
        a.RoomY = b.RoomY = int.MaxValue;
        a.PlacedX = b.PlacedX = -123456;
        a.PlacedY = b.PlacedY = 0x12345678;
        a.Sequence = b.Sequence = uint.MaxValue;
        a.SourceMillis = b.SourceMillis = 0x81234567;
        a.Impact = b.Impact = 123;
        a.Flags = b.Flags = 7;
        a.TargetSlot = b.TargetSlot = 255;
        a.Phase = Old.ForgeHammerPhase.Gone;
        b.Phase = New.ForgeHammerPhase.Gone;
        a.PositionY = b.PositionY = float.MinValue;
        a.PositionZ = b.PositionZ = float.MaxValue;
        a.TargetX = b.TargetX = -0.0f;
        a.TargetY = b.TargetY = float.Epsilon;
        for (int i = 0; i < 4; i++)
        {
            a.Animations[i].Clip = b.Animations[i].Clip = ushort.MaxValue;
            a.Animations[i].Frame = b.Animations[i].Frame = (ushort)(i + 2);
            a.Animations[i].Sprite = b.Animations[i].Sprite = 0x8123;
            a.Animations[i].Flags = b.Animations[i].Flags = 7;
        }
        Func<byte[]> oldEncode = delegate { return Old.ForgeHammerWire.Encode(a, 255); };
        Func<byte[]> newEncode = delegate { return New.ForgeHammerWire.Encode(b, 255); };
        foreach (float f in new float[] { 0f, -0.0f, float.NaN, BitConverter.Int32BitsToSingle(0x7fc12345),
            float.PositiveInfinity, float.NegativeInfinity, -12.25f })
        {
            bool valid = n <= 64 && !float.IsNaN(f) && !float.IsInfinity(f);
            a.PositionX = b.PositionX = f;
            byte[] p = newEncode();
            Equal(oldEncode(), p);
            Read(p, valid);
            a.PositionX = b.PositionX = 1f;
            a.Animations[3].Height = b.Animations[3].Height = f;
            p = newEncode();
            Equal(oldEncode(), p);
            Read(p, valid);
            a.Animations[3].Height = b.Animations[3].Height = 0f;
        }
        byte[] first = newEncode(), second = newEncode();
        first[0] ^= 255;
        Equal(oldEncode(), second);
        if (n > 0)
        {
            b.Projectiles[0] = 0;
            Equal(oldEncode(), second);
            Read(newEncode(), false);
            b.Projectiles[0] = uint.MaxValue;
        }
        Read(null, false);
        foreach (int length in new int[] { 0, 107, second.Length - 1, second.Length + 1 })
        {
            byte[] copy = (byte[])second.Clone();
            Array.Resize(ref copy, length);
            Read(copy, false);
        }
        long before = Measure(oldEncode), after = Measure(newEncode);
        Check(after == Measure(delegate { return new byte[second.Length]; }) && after < before, "allocation");
        return "n=" + n + ": " + before + " -> " + after + " B/packet";
    }
}
'@
$code = "using System; using System.Runtime.InteropServices;`n" +
    (Fixture $before Old) + "`n" + (Fixture $after New) + "`n" + $runner
# Use the same compile/measure split under run_offline and on direct invocation.
if ($IsWindows) {
$EtgmFsSource = @'
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

public static class EtgmFixtureFs
{
    const uint Attr = 0x80, Delete = 0x10000, ShareRead = 1;
    const uint OpenExisting = 3, BackupSemantics = 0x02000000, NoFollow = 0x00200000;
    const uint Directory = 0x10, Reparse = 0x400;
    [StructLayout(LayoutKind.Sequential)]
    struct Info {
        public uint Attributes;
        public FILETIME Created, Accessed, Written;
        public uint Serial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern bool CreateDirectoryW(string path, IntPtr security);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle, out Info info);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, uint capacity, uint flags);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern bool GetVolumeInformationByHandleW(SafeFileHandle h, IntPtr name, uint nameSize,
        out uint serial, out uint maxComponent, out uint fsFlags, StringBuilder fs, uint fsSize);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle h, int kind, ref byte value, uint size);

    static Win32Exception Last() { return new Win32Exception(Marshal.GetLastWin32Error()); }
    public static string Normalize(string p)
    {
        if (p == null || !Regex.IsMatch(p, @"^[A-Za-z]:[\\/]") || p.IndexOf(':',2) >= 0)
            throw new IOException("Only an absolute local drive path is admitted.");
        p = p.Replace('/','\\').TrimEnd('\\');
        if (p.Length == 2) p += "\\";
        foreach (string part in p.Substring(3).Split('\\')) {
            if (part.Length == 0 && p.Length == 3) continue;
            if (part.Length == 0 || part.EndsWith(".", StringComparison.Ordinal) ||
                part.EndsWith(" ", StringComparison.Ordinal) ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new IOException("Ambiguous local path component.");
        }
        return Path.GetFullPath(p);
    }
    public static SafeFileHandle Open(string path, bool forDelete)
    {
        var h = CreateFileW(@"\\?\" + path, Attr | (forDelete ? Delete : 0u), ShareRead,
            IntPtr.Zero, OpenExisting, BackupSemantics | NoFollow, IntPtr.Zero);
        if (!h.IsInvalid) return h;
        var e = Last(); h.Dispose(); throw e;
    }
    public static void MakeExclusiveDirectory(string path)
    {
        if (!CreateDirectoryW(@"\\?\" + path, IntPtr.Zero)) throw Last(); // Never adopt an existing name.
    }
    static string NativeName(SafeFileHandle h)
    {
        var b = new StringBuilder(32768);
        uint n = GetFinalPathNameByHandleW(h,b,(uint)b.Capacity,1); // VOLUME_NAME_GUID, normalized name.
        if (n == 0) throw Last();
        if (n >= (uint)b.Capacity) throw new IOException("Unverified final path length.");
        return b.ToString();
    }
    public static string LocalRoot(SafeFileHandle h, string drive)
    {
        if (new DriveInfo(drive).DriveType != DriveType.Fixed)
            throw new IOException("Fixed local drive required.");
        string s = NativeName(h);
        if (!Regex.IsMatch(s, @"^\\\\\?\\Volume\{[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}\}\\$",
                            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new IOException("Drive lookup is not a proven physical volume root.");
        uint serial, max, flags; var fs = new StringBuilder(32);
        if (!GetVolumeInformationByHandleW(h,IntPtr.Zero,0,out serial,out max,out flags,fs,(uint)fs.Capacity))
            throw Last();
        if (!String.Equals(fs.ToString(),"NTFS",StringComparison.OrdinalIgnoreCase))
            throw new IOException("This identity contract admits only NTFS.");
        return s;
    }
    public static string Verify(SafeFileHandle h, bool directory, string expectedNative)
    {
        Info i;
        if (!GetFileInformationByHandle(h,out i)) throw Last();
        if ((i.Attributes & Reparse) != 0 || ((i.Attributes & Directory) != 0) != directory ||
            i.Serial == 0 || (i.IndexHigh | i.IndexLow) == 0 ||
            !String.Equals(NativeName(h),expectedNative,StringComparison.OrdinalIgnoreCase))
            throw new IOException("Unverified no-follow path, kind, or identity.");
        return i.Serial.ToString("X8") + ":" + i.IndexHigh.ToString("X8") + i.IndexLow.ToString("X8");
    }
    public static void MarkDelete(SafeFileHandle h)
    {
        byte yes = 1;
        if (!SetFileInformationByHandle(h,4,ref yes,1)) throw Last(); // FileDispositionInfo; no recursive cleanup.
    }
}
'@
Add-Type -TypeDefinition $EtgmFsSource -CompilerOptions '/langversion:5'

function Close-Captured($h, $errors, [string]$label) {
    if ($null -ne $h) {
        try { $h.Dispose() } catch { $errors.Add("$($label): $($_.Exception.Message)") }
    }
}
function Pin-FixtureChain([string]$path) {
    $path = [EtgmFixtureFs]::Normalize($path)
    $pins = [Collections.Generic.List[object]]::new()
    $ids = [Collections.Generic.List[string]]::new()
    try {
        $prefix = $path.Substring(0,3)
        $h = [EtgmFixtureFs]::Open($prefix,$false); $pins.Add($h)
        $volume = [EtgmFixtureFs]::LocalRoot($h,$prefix)
        $ids.Add([EtgmFixtureFs]::Verify($h,$true,$volume))
        if ($path.Length -gt 3) {
            foreach ($part in $path.Substring(3).Split([char]92)) {
                $prefix = [IO.Path]::Combine($prefix,$part)
                $h = [EtgmFixtureFs]::Open($prefix,$false); $pins.Add($h)
                $id = [EtgmFixtureFs]::Verify($h,$true,($volume + $prefix.Substring(3)))
                if ($id.Substring(0,9) -cne $ids[0].Substring(0,9)) { throw "Unexpected volume: $prefix" }
                $ids.Add($id)
            }
        }
        [pscustomobject]@{ Path=$path; Volume=$volume; Pins=$pins; Ids=$ids }
    } catch {
        $suppressed = [Collections.Generic.List[string]]::new()
        for ($i=$pins.Count-1;$i -ge 0;$i--) { Close-Captured $pins[$i] $suppressed $path }
        foreach ($detail in $suppressed) { try { [Console]::Error.WriteLine($detail) } catch {} }
        throw
    }
}

function Invoke-WindowsFileFixture(
    [string]$RepoRoot, [string]$TempRoot, [scriptblock]$EmitDll,
    [byte[]]$EntryBytes, [ref]$ExitCode
) {
    $errors = [Collections.Generic.List[string]]::new()
    $owned = [Collections.Generic.List[object]]::new()
    $repo=$temp=$casePin=$case=$caseId=$caseNt=$stream=$null
    $made=$false; $childExit=0
    try {
        $repo = Pin-FixtureChain ([IO.Path]::GetFullPath($RepoRoot))
        $temp = Pin-FixtureChain $TempRoot
        $sameVolumeName = $repo.Volume -ieq $temp.Volume
        $sameSerial = $repo.Ids[0].Substring(0,9) -ceq $temp.Ids[0].Substring(0,9)
        if ($sameVolumeName -ne $sameSerial) { throw 'Ambiguous volume aliases or volume serials.' }
        if ($temp.Ids -ccontains $repo.Ids[$repo.Ids.Count-1]) { throw 'TEMP must be outside the worktree.' }

        $case = [IO.Path]::Combine($temp.Path,('etgm-' + [Guid]::NewGuid().ToString('N')))
        $caseNt = $temp.Volume + $case.Substring(3)
        [EtgmFixtureFs]::MakeExclusiveDirectory($case); $made=$true
        $casePin = [EtgmFixtureFs]::Open($case,$true)
        $caseId = [EtgmFixtureFs]::Verify($casePin,$true,$caseNt)
        foreach ($name in 'fixture.dll','run.ps1') {
            $path = [IO.Path]::Combine($case,$name)
            $stream = [IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::ReadWrite,[IO.FileShare]::Read)
            $o = [pscustomobject]@{ Path=$path; Native=($caseNt + '\' + $name); Id=$null }
            $owned.Add($o) # Only after CreateNew succeeded. Null ID means leave and report.
            $o.Id = [EtgmFixtureFs]::Verify($stream.SafeFileHandle,$false,$o.Native)
            if ($name -ceq 'fixture.dll') { $null = & $EmitDll $stream }
            else { $stream.Write($EntryBytes,0,$EntryBytes.Length) }
            $stream.Dispose(); $stream=$null
        }
        $PSNativeCommandUseErrorActionPreference = $false
        & (Join-Path $PSHOME 'pwsh.exe') -NoProfile -NonInteractive -File ([IO.Path]::Combine($case,'run.ps1'))
        $childExit = $LASTEXITCODE
    } finally {
        Close-Captured $stream $errors "close fixture stream in $case"
        for ($i=$owned.Count-1;$i -ge 0;$i--) {
            $o = $owned[$i]; $h=$null
            try {
                if (-not $caseId -or -not $o.Id -or
                    [EtgmFixtureFs]::Verify($casePin,$true,$caseNt) -cne $caseId) {
                    throw 'Cannot prove current fixture ownership.'
                }
                $h=[EtgmFixtureFs]::Open($o.Path,$true)
                if ([EtgmFixtureFs]::Verify($h,$false,$o.Native) -cne $o.Id) {
                    throw 'Current file is not the created fixture.'
                }
                [EtgmFixtureFs]::MarkDelete($h) # Delete on the very handle just verified, not by pathname.
            } catch { $errors.Add("delete $($o.Path): $($_.Exception.Message)") }
            finally { Close-Captured $h $errors "close $($o.Path)" }
        }
        if ($made) {
            try {
                if (-not $caseId -or [EtgmFixtureFs]::Verify($casePin,$true,$caseNt) -cne $caseId) {
                    throw 'Cannot prove current case directory ownership.'
                }
                [EtgmFixtureFs]::MarkDelete($casePin) # OS requires an empty directory; never recurse.
            } catch { $errors.Add("remove empty directory $($case): $($_.Exception.Message)") }
        }
        Close-Captured $casePin $errors "close case $case"
        foreach ($chain in @($temp,$repo)) {
            if ($null -ne $chain) {
                for ($i=$chain.Pins.Count-1;$i -ge 0;$i--) { Close-Captured $chain.Pins[$i] $errors $chain.Path }
            }
        }
        foreach ($detail in $errors) { try { [Console]::Error.WriteLine("Fixture cleanup: $detail") } catch {} }
    }
    $ExitCode.Value = if ($childExit -ne 0) { $childExit } elseif ($errors.Count) { 1 } else { 0 }
}

    $repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
    $parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code, $parse)
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($ref in @([IO.Directory]::GetFiles([IO.Path]::Combine($PSHOME, 'ref'), '*.dll')) + [psobject].Assembly.Location) {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($ref)
    })
    $opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
    $opts = $opts.WithGeneralDiagnosticOption([Microsoft.CodeAnalysis.ReportDiagnostic]::Error)
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(('EtgmFixture_' + [Guid]::NewGuid().ToString('N')), [Microsoft.CodeAnalysis.SyntaxTree[]]@($tree), $refs, $opts)
    $entryBytes = [Text.UTF8Encoding]::new($false).GetBytes(@'
$ErrorActionPreference = 'Stop'
try {
    [void][Reflection.Assembly]::LoadFrom([IO.Path]::Combine($PSScriptRoot, 'fixture.dll'))
    foreach ($count in 0,1,64,65,255,256) { [ForgeWireCheck]::Run($count) }
} catch {
    [Console]::Error.WriteLine($_.Exception.ToString())
    exit 1
}
'@)
$rc=0
$selectedTemp = if ($env:TEMP) { $env:TEMP } else { [IO.Path]::GetTempPath() }
Invoke-WindowsFileFixture $repoRoot $selectedTemp ({
    param($s)
    $r=$comp.Emit($s)
    if (-not $r.Success) { throw ($r.Diagnostics -join [Environment]::NewLine) }
}) $entryBytes ([ref]$rc)
if ($rc -ne 0) { exit $rc }
    return
}

function Get-NormalDirectory([string]$path) {
    if (-not [IO.Path]::IsPathFullyQualified($path) -or $path -match '^[\\/]{2}') {
        throw "A local, absolute directory is required: $path"
    }
    $full = [IO.Path]::GetFullPath($path)
    $root = [IO.Path]::GetPathRoot($full)
    $trimmed = $full.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    if ($trimmed.Length -lt $root.Length) { return $root }
    return $trimmed
}
function Assert-PlainDirectory([string]$path) {
    for ($d = [IO.DirectoryInfo]::new($path); $null -ne $d; $d = $d.Parent) {
        if (-not $d.Exists -or ($d.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Missing directory or reparse point in fixture path: $($d.FullName)"
        }
    }
}
function Get-FixtureIdentity([string]$path) {
    if ($IsLinux) {
        # Refuse subtree bind mounts and unknown/non-local filesystems; stat alone cannot see their hidden ancestors.
        $mount = @(& /usr/bin/findmnt -rn -o FSROOT,FSTYPE --target $path)
        if ($LASTEXITCODE -ne 0 -or $mount.Count -ne 1 -or
            $mount[0] -notmatch '^/\s+(?:ext[234]|xfs|btrfs|tmpfs|overlay|f2fs|zfs)$') {
            throw "Cannot verify a local full-filesystem mount: $path"
        }
        $id = @(& /usr/bin/stat -L -c '%d:%i' -- $path)
        if ($LASTEXITCODE -ne 0 -or $id.Count -ne 1 -or $id[0] -notmatch '^\d+:[1-9]\d*$') {
            throw "Cannot establish device and inode: $path"
        }
        return $id[0]
    }
    throw "Cannot verify fixture directory identity on this platform."
}
function Assert-FixtureIdentity([string]$path, [string]$expected) {
    if (-not $expected -or ([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint) -or
        (Get-FixtureIdentity $path) -cne $expected) { throw "Missing or changed fixture identity: $path" }
}
$tempRoot = Get-NormalDirectory $(if ($env:TEMP) { $env:TEMP } else { [IO.Path]::GetTempPath() })
$repoRoot = Get-NormalDirectory (Join-Path $PSScriptRoot '../../../..')
Assert-PlainDirectory $repoRoot
Assert-PlainDirectory $tempRoot
$repoId = Get-FixtureIdentity $repoRoot
for ($d = [IO.DirectoryInfo]::new($tempRoot); $null -ne $d; $d = $d.Parent) {
    $id = Get-FixtureIdentity $d.FullName
    if ($id -ceq $repoId) {
        throw "TEMP must be outside the worktree: $tempRoot"
    }
}
$leaf = [Guid]::NewGuid().ToString('N')
$caseDir = [IO.Path]::Combine($tempRoot, $leaf)
$dll = [IO.Path]::Combine($caseDir, 'fixture.dll')
$entry = [IO.Path]::Combine($caseDir, 'run.ps1')
# mkdir must succeed exclusively; an existing directory is never adopted.
    & /bin/mkdir -m 700 -- $caseDir
    if ($LASTEXITCODE -ne 0) { throw "Cannot exclusively create $caseDir" }
$owned = [Collections.Generic.List[object]]::new()
$cleanupErrors = [Collections.Generic.List[string]]::new()
$caseId = $stream = $null
$childExit = 0
try {
    Assert-PlainDirectory $caseDir
    $caseId = Get-FixtureIdentity $caseDir
    # Compile in the parent with the same C# 5/DLL, warning-as-error and unoptimized defaults as Add-Type.
    # Write to our own CreateNew stream, so a failed emit and a failed file acquisition cannot be confused.
    $parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code, $parse)
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($ref in @([IO.Directory]::GetFiles([IO.Path]::Combine($PSHOME, 'ref'), '*.dll')) + [psobject].Assembly.Location) {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($ref)
    })
    $opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
    $opts = $opts.WithGeneralDiagnosticOption([Microsoft.CodeAnalysis.ReportDiagnostic]::Error)
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($leaf, [Microsoft.CodeAnalysis.SyntaxTree[]]@($tree), $refs, $opts)
    $stream = [IO.File]::Open($dll, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
    $file = @{ path = $dll; id = $null }; $owned.Add($file)
    $file.id = Get-FixtureIdentity $dll
    $emitted = $comp.Emit($stream)
    if (-not $emitted.Success) { throw ($emitted.Diagnostics -join [Environment]::NewLine) }
    $stream.Dispose(); $stream = $null

    $bytes = [Text.UTF8Encoding]::new($false).GetBytes(@'
$ErrorActionPreference = 'Stop'
try {
    [void][Reflection.Assembly]::LoadFrom([IO.Path]::Combine($PSScriptRoot, 'fixture.dll'))
    foreach ($count in 0,1,64,65,255,256) { [ForgeWireCheck]::Run($count) }
} catch {
    [Console]::Error.WriteLine($_.Exception.ToString())
    exit 1
}
'@)
    $stream = [IO.File]::Open($entry, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
    $file = @{ path = $entry; id = $null }; $owned.Add($file)
    $file.id = Get-FixtureIdentity $entry
    $stream.Write($bytes, 0, $bytes.Length)
    $stream.Dispose(); $stream = $null
    $bin = Join-Path $PSHOME 'pwsh'
    $PSNativeCommandUseErrorActionPreference = $false # Forward the actual child exit code.
    & $bin -NoProfile -NonInteractive -File $entry
    $childExit = $LASTEXITCODE
} finally {
    # Never throw from cleanup: an exception from compilation/writing/launch must retain its original record.
    if ($null -ne $stream) {
        try { $stream.Dispose() } catch { $cleanupErrors.Add("close $($stream.Name): $($_.Exception.Message)") }
    }
    for ($i = $owned.Count - 1; $i -ge 0; $i--) {
        $file = $owned[$i]
        try {
            Assert-PlainDirectory $caseDir
            Assert-FixtureIdentity $caseDir $caseId
            Assert-FixtureIdentity $file.path $file.id
            [IO.File]::Delete($file.path)
        } catch { $cleanupErrors.Add("delete $($file.path): $($_.Exception.Message)") }
    }
    try {
        Assert-PlainDirectory $caseDir
        Assert-FixtureIdentity $caseDir $caseId
        [IO.Directory]::Delete($caseDir, $false) # Never recurse into unexpected content.
    } catch { $cleanupErrors.Add("remove empty directory $($caseDir): $($_.Exception.Message)") }
    foreach ($failure in $cleanupErrors) { [Console]::Error.WriteLine("Fixture cleanup: $failure") }
}
if ($childExit -ne 0) { exit $childExit }
if ($cleanupErrors.Count) { exit 1 }
