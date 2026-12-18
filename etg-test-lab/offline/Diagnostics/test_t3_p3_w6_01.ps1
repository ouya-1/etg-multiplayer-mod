#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
# #2891: the original and extracted samplers share deterministic clocks and log sinks.
# No game assemblies, generated files or product build.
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
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5'
[W601]::Run()
