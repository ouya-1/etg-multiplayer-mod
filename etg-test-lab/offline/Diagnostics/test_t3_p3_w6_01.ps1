#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
# #2891: the original and extracted samplers share deterministic clocks and log sinks.
# No game assemblies or product build; only the isolated fixture is written to TEMP.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$base = '1158ae39fe5b563c1f12f649010a5a53ef99eeb2'
$combat = 'src/Gameplay/Combat/EtgMultiplayerCombatProfile.cs'
$profiler = 'src/Diagnostics/EtgMultiplayerProfiler.cs'
$mod = 'src/Runtime/EtgMultiplayerMod.cs'
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Unit([string]$path, [switch]$Before) {
    if ($Before) {
        $lines = @(git --no-optional-locks -C $root show ("${base}:" + $path))
        if ($LASTEXITCODE) { throw "Missing W6 baseline: $path" }
        $source = $lines -join [char]10
    } else { $source = [IO.File]::ReadAllText((Join-Path $root $path)) }
    $tree = [CSharpSyntaxTree]::ParseText($source,$options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors) { throw ($errors -join '; ') }
    $ns = $tree.GetRoot().Members
    if (($path -cne $mod -and $ns.Count -ne 1) -or $ns.Count -eq 0 -or
        $ns.Where({ $_ -isnot [NamespaceDeclarationSyntax] -or $_.Name.ToString() -cne 'EtgMultiplayer' }).Count) {
        throw "Unexpected namespace: $path"
    }
    $ns
}
function CallWindows($type) {
    foreach ($m in $type.Members.Where({ $_ -is [MethodDeclarationSyntax] })) {
        $calls = @($m.DescendantNodes().Where({ $_ -is [InvocationExpressionSyntax] }))
        for ($i = 0; $i -lt $calls.Count; $i++) {
            if ($calls[$i].Expression.ToString() -cnotmatch '^(ProfileCombatBegin|ProfileCombatMark|ClearCombatProfileFrame|CombatProfileFrameDetails|ReportCombatProfile|ResetCombatProfileWindow)$') { continue }
            $neighbors = foreach ($j in ([Math]::Max(0,$i-1)..[Math]::Min($i+1,$calls.Count-1))) {
                $calls[$j].ToString().Replace([string][char]13,'')
            }
            $m.Identifier.Text + ':' + ($neighbors -join '|')
        }
    }
}
$beforeCombat = (Unit $combat -Before).Members[0]
$beforeProf = (Unit $profiler -Before).Members[0]
$afterProf = (Unit $profiler).Members[0]
$afterCombat = Unit $combat
if ($afterCombat.Members.Count -ne 2 -or $afterCombat.Members[0] -isnot [EnumDeclarationSyntax] -or
    $afterCombat.Members[0].Identifier.Text -cne 'CombatProfilePart' -or
    $afterCombat.Members[1] -isnot [ClassDeclarationSyntax] -or $afterCombat.Members[1].Identifier.Text -cne 'CombatProfile' -or
    $afterCombat.Members[1].Modifiers.ToString() -cne 'internal sealed') { throw 'Expected a standalone sampler and segment enum, not a plugin partial' }
$oldModSites = @(foreach ($ns in (Unit $mod -Before)) { foreach ($type in $ns.Members) { CallWindows $type } })
$newModSites = @(foreach ($ns in (Unit $mod)) { foreach ($type in $ns.Members) { CallWindows $type } })
$oldProfSites = @(CallWindows $beforeProf)
$newProfSites = @(CallWindows $afterProf)
if ($oldModSites.Count -ne 10 -or ($newModSites -join '|') -cne ($oldModSites -join '|')) { throw 'Mod begin/nine marks or neighboring calls moved' }
if ($oldProfSites.Count -ne 5 -or ($newProfSites -join '|') -cne ($oldProfSites -join '|')) { throw 'Frame clear, stall/burst, report or reset moved' }
$entries = 'ProfileCombatBegin','ProfileCombatMark','ClearCombatProfileFrame','CombatProfileFrameDetails','ReportCombatProfile','ResetCombatProfileWindow'
$bridge = @($afterProf.Members.Where({
    ($_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.Text -cin 'combatProfile','CombatProfileFrameNumber') -or
    ($_ -is [MethodDeclarationSyntax] -and $_.Identifier.Text -cin $entries)
}) | ForEach-Object ToString)
if ($bridge.Count -ne 8) { throw 'Missing sampler owner or profiler boundary' }
$context = Unit 'src/Runtime/EtgPluginContext.cs'
$sink = @($context.Members.Where({ $_ -is [InterfaceDeclarationSyntax] -and $_.Identifier.Text -ceq 'IEtgDiagnosticsSink' }))
$logHost = (Unit 'src/Diagnostics/EtgMultiplayerRoomVisibilityDiagnostics.cs').Members[0]
$adapter = @($logHost.Members.Where({ $_ -is [MethodDeclarationSyntax] -and $_.Identifier.Text -ceq 'LogBoth' -and
    $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'IEtgDiagnosticsSink' }))
if ($sink.Count -ne 1 -or $adapter.Count -ne 1 -or $logHost.BaseList.Types.Type.ToString() -cnotmatch 'IEtgDiagnosticsSink') {
    throw 'Missing per-plugin diagnostics port or real LogBoth adapter'
}
$seconds = @($beforeProf.Members.Where({ $_.Identifier.Text -ceq 'ProfileSeconds' }) | ForEach-Object ToString)
if ($seconds.Count -ne 1) { throw 'Missing baseline tick conversion' }

$hostPorts = @'
        private readonly W601Clock profileClock = new W601Clock();
        private bool profileEnabled, verboseLogs, perfReportAlways;
        private readonly List<string> lines = new List<string>();
        private void LogBoth(string s) { lines.Add(s); }
        public int ClockReads { get { return profileClock.Reads; } }
        public void Start(long ticks, bool enabled) {
            profileClock.Now = ticks; profileEnabled = enabled; ProfileCombatBegin();
        }
        public void Sample(long ticks, int part, int frame, bool enabled) {
            profileClock.Now = ticks; profileEnabled = enabled; Time.Frame = frame;
            ProfileCombatMark((CombatProfilePart)part);
        }
        public string[] Dump(bool verbose, bool always) {
            verboseLogs = verbose; perfReportAlways = always; lines.Clear();
            ReportCombatProfile(); return lines.ToArray();
        }
        public string View() { return CombatProfileFrameDetails(); }
        public void EmitReport() { ReportCombatProfile(); }
        public void ClearFrame() { ClearCombatProfileFrame(); }
        public void ResetWindow() { ResetCombatProfileWindow(); }
'@
$header = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using UnityEngine;
namespace UnityEngine {
    public static class Time {
        public static int Frame, Reads;
        public static int frameCount { get { Reads++; return Frame; } }
    }
}
public sealed class W601Clock {
    public long Now; public int Reads;
    public long ElapsedTicks { get { Reads++; return Now; } }
}
public interface IW601 {
    int ClockReads { get; }
    void Start(long ticks, bool enabled);
    void Sample(long ticks, int part, int frame, bool enabled);
    string[] Dump(bool verbose, bool always);
    string View(); void ClearFrame(); void ResetWindow(); void EmitReport();
}
'@
$program = @'
public static class W601 {
    private static int checks;
    private static void Equal<T>(T value, T expected, string what) {
        checks++;
        if (!EqualityComparer<T>.Default.Equals(value, expected))
            throw new Exception(what + ": expected [" + expected + "] got [" + value + "]");
    }
    private sealed class Pair {
        public readonly IW601 Old = new BeforeW601.EtgMultiplayerPlugin();
        public readonly IW601 New = new EtgMultiplayer.EtgMultiplayerPlugin();
        public void Start(long t, bool on) {
            int n = New.ClockReads;
            Old.Start(t,on); New.Start(t,on);
            Equal(New.ClockReads, Old.ClockReads, "begin reads vs baseline");
            Equal(New.ClockReads-n, on ? 1 : 0, "begin clock gate");
        }
        public int Mark(long t, int part, int frame, bool on) {
            int clock = New.ClockReads, start = Time.Reads;
            Old.Sample(t,part,frame,on); int middle = Time.Reads;
            New.Sample(t,part,frame,on);
            Equal(Time.Reads-middle,middle-start,"frame number reads vs baseline");
            Equal(New.ClockReads,Old.ClockReads,"mark clock vs baseline");
            Equal(New.ClockReads-clock,on ? 1 : 0,"mark clock gate");
            return Time.Reads-middle;
        }
        public string View() {
            string value = New.View(); Equal(value, Old.View(), "frame text"); return value;
        }
        public string[] Dump(bool verbose, bool always) {
            string[] a = Old.Dump(verbose,always), b = New.Dump(verbose,always);
            Equal(b.Length,a.Length,"number of log calls");
            for (int i=0; i<a.Length; i++) Equal(b[i],a[i],"log text and order");
            return b;
        }
        public void ClearFrame() { Old.ClearFrame(); New.ClearFrame(); }
        public void ResetWindow() { Old.ResetWindow(); New.ResetWindow(); }
    }
    private static long HotMarkBytes(IW601 host) {
        host.Start(0,true);
        for (int i=0; i<8192; i++) host.Sample(i,i%9,i,true);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i=8192; i<8192+32768; i++) host.Sample(i,i%9,i,true);
        return GC.GetAllocatedBytesForCurrentThread()-before;
    }
    private static long EmptyReportBytes(IW601 host) {
        host.ResetWindow();
        for (int i=0; i<8192; i++) host.EmitReport();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<32768; i++) host.EmitReport();
        return GC.GetAllocatedBytesForCurrentThread()-before;
    }
    public static string Run() {
        CultureInfo saved = CultureInfo.CurrentCulture;
        try {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            Pair p = new Pair(), q = new Pair();
            long u = Stopwatch.Frequency;
            string[] names = "core consumablesHud deathSummary projectiles playerShots playerMeshes rockets bossPresentation telegraphs".Split(' ');
            StringBuilder z = new StringBuilder();
            foreach (string name in names) z.Append(' ').Append(name).Append("=0.000ms");
            string zero = z.ToString();
            Equal(p.View(),zero,"initial all-nine layout");
            Equal(p.Dump(false,false).Length,0,"empty packed silent");
            Equal(p.Dump(true,true).Length,0,"empty detailed silent");
            p.Start(99*u,false);
            Equal(p.Mark(100*u,8,999,false),0,"disabled frame-number gate");
            p.Start(2*u,true);
            Equal(p.Mark(3*u,0,10,true),1,"strictly greater peak reads Unity frame");
            Equal(p.Mark(4*u,0,11,true),0,"equal peak retains first frame");
            Equal(p.Mark(4*u,0,12,true),0,"zero time still counts");
            Equal(p.Mark(3*u,4,13,true),0,"negative sample increments count but not peak");
            p.Start(99*u,false);
            Equal(p.Mark(100*u,4,999,false),0,"disabled cursor preserved");
            const string prefix = "PROFILE   combat-parts(name,n,totalMs,maxMs,peakFrame):";
            Equal(p.Dump(false,false)[0],prefix+" core,3,2000.000,1000.000,10 playerShots,1,-1000.000,0.000,0","packed snapshot");
            string[] detailed=p.Dump(true,false);
            Equal(detailed.Length,2,"one line per used segment");
            Equal(detailed[0],"PROFILE   combat-part=core n=3 total=2000.000ms max=1000.000ms peakFrame=10","detailed core");
            Equal(detailed[1],"PROFILE   combat-part=playerShots n=1 total=-1000.000ms max=0.000ms peakFrame=0","detailed playerShots");
            Equal(p.Dump(false,true)[0],detailed[0],"always flag also selects detailed");
            Equal(q.View(),zero,"other frame isolated"); Equal(q.Dump(false,false).Length,0,"other window isolated");
            q.Mark(u,8,44,true); // Default cursor before the first Begin is zero.
            string other = prefix+" telegraphs,1,1000.000,1000.000,44";
            Equal(q.Dump(false,false)[0],other,"independent first mark");
            string beforeReset = p.View();
            p.ResetWindow(); p.ResetWindow();
            Equal(p.View(),beforeReset,"window reset retains frame samples");
            Equal(p.Dump(false,false).Length,0,"window reset clears totals");
            Equal(p.Mark(4*u,0,20,true),1,"reset retains cursor but clears maximum");
            string window = prefix+" core,1,1000.000,1000.000,20";
            Equal(p.Dump(false,false)[0],window,"first sample in next window");
            p.ClearFrame(); p.ClearFrame();
            Equal(p.View(),zero,"frame clear all nine");
            Equal(p.Dump(false,false)[0],window,"frame clear retains window");
            Equal(p.Mark(5*u,0,21,true),0,"frame clear keeps cursor and peak");
            Equal(q.Dump(false,false)[0],other,"resets do not affect other instance");

            p.ResetWindow(); p.ClearFrame(); p.Start(0,true);
            for (int i=8; i>=0; i--) p.Mark((9-i)*u,i,100+i,true);
            string[] all = p.Dump(true,true);
            Equal(all.Length,9,"all segment ordinals");
            for (int i=0; i<9; i++)
                Equal(all[i],"PROFILE   combat-part="+names[i]+" n=1 total=1000.000ms max=1000.000ms peakFrame="+(100+i),"enum/name order");
            // Interleave independent owners with fractional, tied and backwards ticks, gates and clears.
            long t=3;
            for (int i=0; i<256; i++) {
                Pair x = (i%3==0) ? q : p;
                t += (i%7-2)*173;
                if (i%19==0) x.Start(t,i%4!=0);
                x.Mark(t,(i*5)%9,1000-i,i%11!=0);
                if (i%13==0) x.ClearFrame();
                if (i%37==0) x.ResetWindow();
                if (i%7==0) { x.View(); x.Dump(i%2==0,i%5==0); }
            }
            long oldBytes=HotMarkBytes(p.Old), newBytes=HotMarkBytes(p.New);
            Equal(oldBytes,0L,"baseline warm mark allocations");
            Equal(newBytes,0L,"standalone warm mark allocations");
            long oldEmpty=EmptyReportBytes(p.Old), newEmpty=EmptyReportBytes(p.New);
            Equal(oldEmpty,0L,"baseline empty reports allocate nothing");
            Equal(newEmpty,0L,"standalone empty reports allocate nothing");
            return "T3-P3-W6-01 PASS checks="+checks+"; Mod sites=10, Profiler sites=5; 32768 warm marks baseline/current="+
                oldBytes+"/"+newBytes+" B; 32768 empty reports="+oldEmpty+"/"+newEmpty+" B (C#5, CoreCLR, in memory)";
        } finally { CultureInfo.CurrentCulture = saved; }
    }
}
'@
$source = @($header,
    'namespace BeforeW601 {', $beforeCombat.ToString(), 'public partial class EtgMultiplayerPlugin : IW601 {',
    $seconds[0],$hostPorts,'} }',
    $afterCombat.ToString(),'namespace EtgMultiplayer {',$sink[0].ToString(),
    'public partial class EtgMultiplayerPlugin : IW601, IEtgDiagnosticsSink {',$adapter[0].ToString(),
    ($bridge -join [char]10),$hostPorts,'} }',$program) -join [char]10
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

    $repoRoot = [IO.Path]::GetFullPath($root)
    $parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse)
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
    [W601]::Run()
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
$repoRoot = Get-NormalDirectory $root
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
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse)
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
    [W601]::Run()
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
