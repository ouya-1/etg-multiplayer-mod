#requires -Version 7.0
param([switch]$CompareBaseline)

$ErrorActionPreference = 'Stop'
$project = (Join-Path $PSScriptRoot '../../..')
$source = Join-Path $project 'src'
. (Join-Path $project 'tools/test_input_index.ps1')
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($item in Get-EtgmSourceFile $source) { $byLeaf.Add($item.Name, $item.FullName) }
. (Join-Path $PSScriptRoot 'test_v8_c1_environment_attribution.ps1')
function Invoke-TrapIndexFixture([string[]]$texts, [string[]]$defines, [string]$mode, [ref]$bindingFixture) {
    # C1 library configuration: do not change its default optimization level or TPA set.
    $options = $c1Options.WithPreprocessorSymbols($defines)
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($text in $texts) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $options)
    })
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($p in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($p)
    })
    $settings = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(('C1_' + [guid]::NewGuid().ToString('N')), $trees, $refs, $settings)

    # Check the actual directory chain, not drive-letter spelling, short names or a trailing slash.
    # ID/volume queries use ordinary metadata handles; no elevated volume utilities are needed.
    Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
public static class EtgmFixtureStorage {
    [StructLayout(LayoutKind.Sequential)] struct FileId { public ulong Volume, Low, High; }
    [StructLayout(LayoutKind.Sequential)] struct FileTag { public uint Attributes, Tag; }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr sa, uint mode, uint flags, IntPtr template);
    [DllImport("kernel32.dll", EntryPoint="GetFileInformationByHandleEx", SetLastError=true)]
    static extern bool ReadId(SafeFileHandle file, int kind, out FileId id, uint size);
    [DllImport("kernel32.dll", EntryPoint="GetFileInformationByHandleEx", SetLastError=true)]
    static extern bool ReadTag(SafeFileHandle file, int kind, out FileTag tag, uint size);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder result, uint capacity, uint flags);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern bool CreateDirectoryW(string path, IntPtr security);
    [DllImport("libc", SetLastError=true)] static extern int mkdir(string path, uint mode);
    public static void MakeDirectory(string path, bool windows) {
        if (!(windows ? CreateDirectoryW(path, IntPtr.Zero) : mkdir(path, 448) == 0)) // 0700
            throw new IOException("Cannot exclusively create " + path, new Win32Exception(Marshal.GetLastWin32Error()));
    }
    public static string At(string path, bool directory, bool root) {
        // OPEN_EXISTING, metadata only, backup semantics, open the reparse point itself.
        using (var h=CreateFileW(path, 0, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero)) {
            if (h.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot open " + path);
            return Identity(h, directory, root);
        }
    }
    public static string Identity(SafeFileHandle h, bool directory, bool root) {
        FileTag tag; FileId id;
        if (!ReadTag(h, 9, out tag, 8) || !ReadId(h, 18, out id, 24))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        if ((tag.Attributes & 0x400) != 0 || ((tag.Attributes & 0x10) != 0) != directory || (id.High | id.Low) == 0)
            throw new IOException("Reparse point, unexpected type or missing file ID");
        var buf=new StringBuilder(32768);
        uint n=GetFinalPathNameByHandleW(h, buf, (uint)buf.Capacity, 1); // VOLUME_NAME_GUID
        if (n == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (n >= buf.Capacity) throw new IOException("Truncated volume path");
        string path=buf.ToString(); int slash=path.IndexOf('\\', 4); Guid volume;
        if (!path.StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase) || slash < 11 ||
            !Guid.TryParseExact(path.Substring(10, slash-10), "B", out volume) || (root && slash+1 != path.Length))
            throw new IOException("Cannot prove the local volume or its true root: " + path);
        return volume.ToString("D") + ":" + id.Volume.ToString("X16") + ":" + id.High.ToString("X16") + id.Low.ToString("X16");
    }
}
'@
    function Get-FixturePath([string]$path) {
        if (![IO.Path]::IsPathFullyQualified($path) -or $path -match '^[\\/]{2}') { throw "Expected a local absolute path: $path" }
        $full = [IO.Path]::GetFullPath($path)
        $root = [IO.Path]::GetPathRoot($full)
        if ($IsWindows -and [IO.DriveInfo]::new($root).DriveType -notin 'Fixed','Removable','Ram') { throw "Unproven local volume: $root" }
        $trimmed = $full.TrimEnd([char[]]@([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar))
        if ($trimmed.Length -lt $root.Length) { return $root }
        return $trimmed
    }
    function Get-LinuxFileId([string]$path) {
        $id = & /usr/bin/stat -Lc '%d:%i' -- $path
        if ($LASTEXITCODE -ne 0 -or @($id).Count -ne 1 -or $id -notmatch '^\d+:[1-9]\d*$') { throw "Cannot identify $path" }
        return $id
    }
    function Get-FixtureId([string]$path, [bool]$directory) {
        if ($IsWindows) { return [EtgmFixtureStorage]::At($path, $directory, ($path -eq [IO.Path]::GetPathRoot($path))) }
        if (!$IsLinux) { throw 'Cannot prove local fixture storage on this platform' }
        $attrs = [IO.File]::GetAttributes($path)
        if (($attrs -band [IO.FileAttributes]::ReparsePoint) -or [bool]($attrs -band [IO.FileAttributes]::Directory) -ne $directory) {
            throw "Linked or unexpected fixture path: $path"
        }
        if ($directory) {
            $mount = & /usr/bin/findmnt -nr -o FSTYPE,FSROOT -T $path
            if ($LASTEXITCODE -ne 0 -or @($mount).Count -ne 1 -or $mount -notmatch '^(ext[234]|xfs|btrfs|tmpfs|ramfs)\s+/$') { throw "Unproven local mount: $path" }
        }
        Get-LinuxFileId $path
    }
    $checkout = Get-FixturePath (Join-Path $PSScriptRoot '../../..')
    $tempRoot = Get-FixturePath $(if ($env:TEMP) { $env:TEMP } else { [IO.Path]::GetTempPath() })
    $checkoutId = $null
    for ($p = [IO.DirectoryInfo]::new($checkout); $p; $p = $p.Parent) {
        $id = Get-FixtureId $p.FullName $true
        if ($p.FullName -eq $checkout) { $checkoutId = $id }
    }
    if (!$checkoutId) { throw "Cannot identify worktree: $checkout" }
    for ($p = [IO.DirectoryInfo]::new($tempRoot); $p; $p = $p.Parent) {
        if ((Get-FixtureId $p.FullName $true) -ceq $checkoutId) { throw 'TEMP must be outside the worktree' }
    }
    $scratch = Join-Path $tempRoot ([guid]::NewGuid().ToString('N'))
    $dll = Join-Path $scratch 'fixture.dll'
    $ownDir = $false; $ownDll = $false; $dirId = $null; $dllId = $null
    $stream = $null; $child = $null; $childExit = 0; $cleanupFailed = $false
    try {
        [EtgmFixtureStorage]::MakeDirectory($scratch, $IsWindows)
        $ownDir = $true
        $dirId = Get-FixtureId $scratch $true
        $stream = [IO.File]::Open($dll, [IO.FileMode]::CreateNew)
        $ownDll = $true
        $dllId = if ($IsWindows) { [EtgmFixtureStorage]::Identity($stream.SafeFileHandle, $false, $false) }
                 else { Get-LinuxFileId "/proc/$PID/fd/$($stream.SafeFileHandle.DangerousGetHandle())" }
        $emit = $comp.Emit($stream)
        if (!$emit.Success) {
            $errors = @($emit.Diagnostics | Where-Object Severity -eq Error)
            throw ($errors -join [Environment]::NewLine)
        }

        $stream.Dispose(); $stream = $null
        $pwsh = Join-Path $PSHOME $(if ($IsWindows) { 'pwsh.exe' } else { 'pwsh' })
        $start = [Diagnostics.ProcessStartInfo]::new($pwsh)
        $start.UseShellExecute = $false
        $start.Environment['ETGM_FIXTURE_DLL'] = $dll
        $start.Environment['ETGM_FIXTURE_MODE'] = $mode
        foreach ($arg in '-NoProfile','-NonInteractive','-Command') { $start.ArgumentList.Add($arg) }
        $start.ArgumentList.Add(@'
$ErrorActionPreference = 'Stop'
try {
    $mode = $env:ETGM_FIXTURE_MODE
    $fixture = [Reflection.Assembly]::LoadFrom($env:ETGM_FIXTURE_DLL).GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true)
    if ($mode -eq 'candidate') {
        $rc = [int]$fixture.GetMethod('RunTrapIndexTests').Invoke($null, $null)
        if ($rc -ne 0) { [Console]::Error.WriteLine("Environment index test failed ($rc)"); exit $rc }
    }
    $rc = [int]$fixture.GetMethod('RunTrapIndexBenchmark').Invoke($null, @(($mode -eq 'baseline')))
    if ($rc -ne 0) { [Console]::Error.WriteLine("Trap index benchmark failed ($mode, check $rc)") }
    exit $rc
} catch { [Console]::Error.WriteLine($_.Exception.ToString()); exit 1 }
'@)
        $child = [Diagnostics.Process]::Start($start)
        $child.WaitForExit() # stdout and stderr inherit the caller's handles
        $childExit = $child.ExitCode
        if ($childExit -eq 0 -and $mode -eq 'candidate') {
            # Inspect the identical image without locking the temporary DLL on Windows.
            $bindingFixture.Value = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll)).GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true)
        }
    } finally {
        # Cleanup never replaces a primary exception or child status. Never recurse or take over a path.
        foreach ($resource in @($stream, $child)) {
            if ($null -ne $resource) {
                try { $resource.Dispose() }
                catch { $cleanupFailed = $true; [Console]::Error.WriteLine("Closing $($resource.GetType().Name) for $dll failed: $($_.Exception.Message)") }
            }
        }
        if ($ownDll) {
            try {
                if (!$dirId -or $dirId -cne (Get-FixtureId $scratch $true) -or !$dllId -or $dllId -cne (Get-FixtureId $dll $false)) {
                    throw 'Cannot confirm the original directory and DLL identities'
                }
                [IO.File]::Delete($dll)
            } catch { $cleanupFailed = $true; [Console]::Error.WriteLine("Deleting $dll failed: $($_.Exception.Message)") }
        }
        if ($ownDir) {
            try {
                if (!$dirId -or $dirId -cne (Get-FixtureId $scratch $true)) { throw 'Cannot confirm the original directory identity' }
                [IO.Directory]::Delete($scratch, $false)
            } catch { $cleanupFailed = $true; [Console]::Error.WriteLine("Deleting empty $scratch failed: $($_.Exception.Message)") }
        }
    }
    if ($childExit -ne 0) { exit $childExit }
    if ($cleanupFailed) { exit 1 }
}

$names = @('ClearTrapLookupCaches', 'FindTrap', 'FindHanging', 'FindCrushDoor', 'FindMineCartSwitch',
    'FindFlamePipe', 'FindBrazier', 'FindAlarmMushroom', 'cachedHangingTraps', 'cachedBasicTraps',
    'cachedCrushDoors', 'cachedFlamePipes', 'cachedBraziers')
$candidateNames = @('FloorTrapTargets', 'TrapIndexRefreshSeconds', 'trapIndexDungeon', 'trapIndexScenes', 'trapIndexRefreshAt',
    'trapIndexRoots', 'trapIndexScratch', 'cachedMineCartSwitches', 'cachedAlarmMushrooms',
    'RebuildTrapLookupCaches', 'FindFloorTrap', 'TryApplyQueuedEnvironmentTrapRequest', 'ApplyEnvironmentTrapRequest', 'FindSimpleSecretSwitch', 'HasExactComplexTriggerOrBridge', 'FloorTrapStartedPostfix',
    'IndexFloorTrap', 'IsFloorTrapIdIndexed', 'SendEnvironmentAck')
$modes = if ($CompareBaseline) { 'baseline', 'candidate' } else { 'candidate' }
$environment = & (Join-Path $project 'tools/extract_product_members.ps1') -Source $source -Domain Environment
$past = [IO.File]::ReadAllText($byLeaf.get_Item('EtgMultiplayerPastScene.cs'))
foreach ($mode in $modes) {
    $modeNames = $names
    $defines = @()
    $inputSource = $environment
    if ($mode -eq 'baseline') {
        $inputSource = (git -C $project show 'db9d91da:src/EtgMultiplayerEnvironment.cs') -join [Environment]::NewLine
        if ($LASTEXITCODE) { throw 'Missing baseline Environment source' }
        $defines = @('ENV_TRAP_BASELINE')
    } else { $modeNames += $candidateNames }
    $body = @(Get-C1Members $inputSource $modeNames)
    $body += Get-C1Members $environment 'IsRoomOrAdjacent'
    $body += Get-C1Members $past 'PastSceneSource'
    $slice = 'using System; using System.Collections.Generic; using UnityEngine; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
        ($body -join [Environment]::NewLine) + '} }'
    $sources = @($byLeaf.get_Item('EtgMultiplayerTrapLookupCache.cs'),
        $byLeaf.get_Item('EtgMultiplayerPastSceneWire.cs'), $byLeaf.get_Item('EtgMultiplayerProtocol.cs'),
        $byLeaf.get_Item('EtgMultiplayerReliableStream.cs'), $byLeaf.get_Item('EtgMultiplayerTransactionLedger.cs'),
        (Join-Path $PSScriptRoot 'Floor5PastPerfCacheTests.cs'),
        (Join-Path $PSScriptRoot 'EnvironmentTrapIndexTests.cs'))
    if ($mode -eq 'candidate') {
        $sources += $byLeaf.get_Item('EtgMultiplayerFloorScenes.cs')
        $sources += $byLeaf.get_Item('EtgMultiplayerProjectileWire.cs')
        # The fixture owns the ledger and ACK counter. Project the moved request slot
        # onto that same instance without changing the extracted trap methods.
        $state = [IO.File]::ReadAllText($byLeaf.get_Item('EtgMultiplayerEnvironmentState.cs'))
        $slot = [regex]::Matches($state, '(?m)^\s*internal EtgMultiplayerPlugin\.(PendingEnvironmentRequest resolvingEnvironmentTrap;)')
        if ($slot.Count -ne 1) { throw 'Expected one EnvironmentState trap request slot' }
        $sources += $byLeaf.get_Item('EtgMultiplayerEnvironmentAttributionCore.cs')
        $slice += @"
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
    private EtgMultiplayerPlugin environmentState { get { return this; } }
    private $($slot[0].Groups[1].Value)
} }
"@
    }
    $texts = @($slice) + @(foreach ($path in $sources) { [IO.File]::ReadAllText($path) })
    if ($mode -ceq 'candidate') { $texts = @(Add-C1FloorTrapInputs $texts $source) }
    $fixture = $null
    Write-Output "TRAP-INDEX $mode"
    Invoke-TrapIndexFixture $texts $defines $mode ([ref]$fixture)
    if ($mode -eq 'candidate') {
        $method = $fixture.GetMethod('ApplyEnvironmentTrapRequest', [Reflection.BindingFlags]'Instance, NonPublic')
        $targetParameters = @{}
        foreach ($parameter in $method.GetParameters()) { $targetParameters[$parameter.Name] = $parameter.ParameterType.Name }
        # Resolve installers and prefix declarations across all plugin partials.
        $index = New-TestInputIndex -SourceDirectory $source
        $owner = $index.Compilation.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin')
        # Only syntax is needed: Unity types such as Vector2 are not referenced by this offline index.
        $installers = 'InstallMasteryTrapAndReplayHooks','InstallMasteryStatusAndCollisionHooks','InstallMasteryCaptureAndStunHooks'
        $methods = @{}
        foreach ($part in $owner.DeclaringSyntaxReferences) {
            foreach ($node in $part.GetSyntax([Threading.CancellationToken]::None).Members) {
                if ($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) { continue }
                $name = $node.Identifier.ValueText
                if ($name -cin $installers -or $name.EndsWith('Prefix')) { $methods[$name] += @($node) }
            }
        }
        $prefixNames = @(foreach ($installer in $installers) {
            if ($methods[$installer].Count -ne 1) { throw "Missing or ambiguous trap installer: $installer" }
            foreach ($call in $methods[$installer][0].DescendantNodes()) {
                if ($call -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
                    $call.ToString() -cmatch '^harmony\.Patch\(applyTrap,\s*prefix:\s*new HarmonyMethod\(hooks,\s*"(\w+)"\)\)$') {
                    $Matches[1]
                }
            }
        })
        if ($prefixNames.Count -ne 65 -or @($prefixNames | Sort-Object -CaseSensitive -Unique).Count -ne 65) {
            throw 'Expected 65 distinct trap Harmony registrations'
        }
        $prefixes = @(foreach ($name in $prefixNames) {
            if ($methods[$name].Count -ne 1) { throw "Missing or ambiguous trap prefix: $name" }
            $methods[$name][0]
        })
        $aliases = @{ int = 'Int32'; uint = 'UInt32'; byte = 'Byte'; 'byte[]' = 'Byte[]' }
        foreach ($prefix in $prefixes) {
            foreach ($parameter in $prefix.ParameterList.Parameters) {
                $name = $parameter.Identifier.ValueText
                if ($name -ceq '__instance') { continue }
                $type = $parameter.Type.ToString()
                if ($aliases.ContainsKey($type)) { $type = $aliases[$type] }
                if ($targetParameters[$name] -cne $type) { throw "Trap prefix $($prefix.Identifier) cannot bind $name ($type)" }
            }
        }
        Write-Output "TRAP_HARMONY_BINDINGS prefixes=$($prefixes.Count)"
    }
}
Write-Output 'TRAP-INDEX C#5 CoreCLR isolated pwsh'
