#requires -Version 7.0
# #2996: only Unity's clock/camera, the heap meter and external services are simulated.
# Both real source units and the recorder's real frame-end consumer compile under C# 5.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$dir = 'src/Gameplay/ItemsAndOther/Runtime'
$paths = @("$dir/EtgMultiplayerAllocAttribution.cs", "$dir/EtgMultiplayerAllocHooks.cs")
$base = 'af12e68697c68fd1a7972e2fa01c7e9df9ecf9db'
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceFiles @(
    (Join-Path $root 'src/Runtime/EtgPluginContext.cs'),
    (Join-Path $root "$dir/EtgMultiplayerCacheCensus.cs"),
    (Join-Path $root 'src/Diagnostics/EtgMultiplayerAllocRecorder.cs'))
$end = Get-TestMember -Index $index -TypeName 'EtgMultiplayer.EtgMultiplayerPlugin' -Kind Method -Name AllocRecorderFrameEnd -ParameterTypes @(
    'System.Int64','System.Int64','System.Int64','System.Int64','System.Int64','System.Single','System.Int32','System.Single')
$sink = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.IEtgDiagnosticsSink').Source
$censusPort = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CacheCensusReporter.IHost').Source

$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float realtimeSinceStartup, unscaledTime, unscaledDeltaTime = 0.016f; }
    public class Camera
    {
        public delegate void Callback(Camera camera);
        public static event Callback onPreRender, onPostRender;
        public static void Pre(Camera c) { onPreRender(c); }
        public static void Post(Camera c) { onPostRender(c); }
        public static int Pres { get { return onPreRender == null ? 0 : onPreRender.GetInvocationList().Length; } }
        public static int Posts { get { return onPostRender == null ? 0 : onPostRender.GetInvocationList().Length; } }
        public static object Target(bool pre, int index) { return (pre ? onPreRender : onPostRender).GetInvocationList()[index].Target; }
    }
}
namespace HarmonyLib
{
    public class HarmonyMethod { public HarmonyMethod(MethodInfo method) {} }
    public class Harmony { public void Patch(MethodInfo method, HarmonyMethod prefix, HarmonyMethod finalizer) {} }
    public static class AccessTools { public static MethodInfo Method(Type t, string name, Type[] args) { return null; } }
}
namespace EtgMultiplayer
{
    class Projectile {}
    class tk2dSpriteAnimator {}
    // Resolve the product's original unqualified GC calls against a deterministic heap trace.
    static class GC
    {
        internal static long Heap;
        internal static int Collections, Reads;
        internal static long GetTotalMemory(bool force) { if (force) throw new Exception("forced collection"); Reads++; return Heap; }
        internal static int CollectionCount(int generation) { if (generation != 0) throw new Exception("generation"); return Collections; }
    }
    __SINK__
    internal static class CacheCensusReporter
    {
        __CENSUS_PORT__
        internal static IHost Last;
        internal static int Calls;
        internal static bool Fail;
        internal static void LogCacheCensus(IHost host) { Last = host; Calls++; if (Fail) throw new Exception("fixture census"); }
    }
    internal static class EtgMultiplayerGapHooks
    {
        internal static int Marks;
        internal static void GapMark(int mark, Camera camera) { if (mark != 0 || camera != null) throw new Exception("GAP mark"); Marks++; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private bool IsClient, verboseLogs, perfReportAlways;
        private static bool AllocRecHeavy;
        private Camera allocRenderCamera;
        private readonly List<string> lines = new List<string>();
        private void LogBoth(string s) { lines.Add(s); }
        void IEtgDiagnosticsSink.LogBoth(string s) { LogBoth(s); }

        class RecorderState
        {
            internal float allocRecPrevEngineMs;
            internal bool allocRecPrevLoading;
            internal int allocRecPrevGc;
            internal long allocRecPrevHeapDelta, allocRecPrevMod, allocRecPrevPre, allocRecPrevMid, allocRecPrevTail;
            internal long allocRecPrevOther, allocRecPrevRender, allocRecPrevPreR, allocRecPrevInR, allocRecPrevPostR;
        }
        readonly RecorderState allocRecorderState = new RecorderState();
        bool AllocRecorderLoadingNow() { return false; }
        int starts;
        float seenFirst, seenLast;
        void AllocRecorderFrameBegin(float t)
        {
            if (t != Time.realtimeSinceStartup || authoredAudioHookSample.Calls != 0 || authoredAudioHookSample.Ticks != 0)
                throw new Exception("the recorder must observe the current start time and a cleared audio sample");
            starts++; seenFirst = allocTPostFirst; seenLast = allocTPostLast;
        }
        __RECORDER_END__

        static int checks;
        static void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; }
        static void At(float realtime, long heap) { Time.realtimeSinceStartup = realtime; GC.Heap = heap; }
        int Count(string prefix) { return lines.FindAll(s => s.StartsWith(prefix, StringComparison.Ordinal)).Count; }
        string Last(string prefix) { return lines.FindLast(s => s.StartsWith(prefix, StringComparison.Ordinal)); }
        object LedgerView(string name)
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var type = typeof(EtgMultiplayerPlugin);
            var field = type.GetField(name, hidden);
            return field != null ? field.GetValue(this) : type.GetProperty(name, hidden).GetValue(this, null);
        }
        static void Steady(EtgMultiplayerPlugin p, Camera camera, int count)
        {
            for (int i = 0; i != count; i++)
            {
                p.AllocFrameBegin(); p.AllocMarkSession(); p.AllocMarkTail(); p.AllocFrameEnd();
                p.AllocLateProbe(); Camera.Pre(camera); Camera.Post(camera);
            }
        }
        static void Windows(List<string> output, List<string> source)
        {
            foreach (string line in source)
            {
                // Only the Stopwatch measurement varies between assemblies; compare all window text.
                if (line.StartsWith("ALLOC-ATTR probe self-test:", StringComparison.Ordinal)) continue;
                output.Add(System.Text.RegularExpressions.Regex.Replace(line, @" probeNs=\d+", " probeNs=<measured>"));
            }
        }
        public static string[] Run()
        {
            var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin { IsClient = true };
            var c1 = new Camera(); var c2 = new Camera();
            var r = a.allocRecorderState;
            Check(!a.allocCameraHooked && !b.allocCameraHooked && Camera.Pres == 0 && Camera.Posts == 0, "cold subscriptions");
            Check(a.allocMarkLate == -1 && a.allocMarkPreRender == -1 && a.allocMarkPostRender == -1
                && a.allocTPostFirst == -1 && a.allocTPostLast == -1, "cold missing marks");
            a.authoredAudioHookSample.RecordCall(77); b.authoredAudioHookSample.RecordCall(89);
            GC.Collections = 3; At(1,1024); Time.unscaledTime = 0;
            a.AllocFrameBegin();
            object preTarget = Camera.Target(true,0), postTarget = Camera.Target(false,0);
            Check(preTarget != null && postTarget != null && a.allocCameraHooked && !b.allocCameraHooked && a.starts == 1, "first instance only");
            Check(GC.Reads == 201 && a.allocMarkA == 1024 && a.seenFirst == -1 && a.seenLast == -1, "200 probe reads once, then mark A");
            Check(b.authoredAudioHookSample.Calls == 1 && b.authoredAudioHookSample.Ticks == 89 && b.allocMarkA == 0, "other sample survives frame begin");
            long ms = System.Diagnostics.Stopwatch.Frequency / 1000;
            a.authoredAudioHookSample.RecordCall(ms); a.authoredAudioHookSample.RecordCall(2*ms);
            At(1.125f,2048); a.AllocMarkSession(); At(1.25f,4096); a.AllocMarkTail(); At(1.5f,5120); a.AllocFrameEnd();
            Check(a.allocTB == 1.125f && a.allocTC == 1.25f && a.allocTD == 1.5f && a.allocMarkD == 5120, "B C D times/mark");
            Check(r.allocRecPrevMod == 4096 && r.allocRecPrevPre == 1024 && r.allocRecPrevMid == 2048 && r.allocRecPrevTail == 1024, "first mod/pre/mid/tail");
            Check(r.allocRecPrevHeapDelta == 0 && r.allocRecPrevGc == 0 && r.allocRecPrevEngineMs == 16, "first recorder metadata");
            Check(r.allocRecPrevOther == -1 && r.allocRecPrevRender == -1 && r.allocRecPrevPreR == -1
                && r.allocRecPrevInR == -1 && r.allocRecPrevPostR == -1, "absent prior and camera buckets remain -1");
            Check(a.Last("AUDIO-HOOK") == "AUDIO-HOOK role=host t=0.0 calls=2 perFrame=2.0 hookMsTotal=3.0 worstFrameMs=500.0 worstFrameHookMs=3.00 worstFrameCalls=2", "first audio window");
            Check(CacheCensusReporter.Last == a && CacheCensusReporter.Calls == 1 && EtgMultiplayerGapHooks.Marks == 0, "original census receiver/light mode");

            At(2,6144); a.AllocLateProbe(); At(3,8192); Camera.Pre(c1);
            int beforePre = GC.Reads; At(4,9216); Camera.Pre(c2);
            Check(GC.Reads == beforePre && a.allocTPre == 3 && a.allocMarkPreRender == 8192, "first pre only");
            At(5,10240); Camera.Post(c1); At(6,12288); Camera.Post(c2);
            Check(a.allocTPostFirst == 5 && a.allocTPostLast == 6 && a.allocMarkPostRender == 12288 && a.allocRenderCamera == c2, "first and last post; last camera/heap");
            Check(b.allocRenderCamera == null && b.allocMarkPreRender == -1 && b.allocMarkPostRender == -1, "no callbacks for unbound instance");
            Check((long)a.LedgerView("allocMarkD") == 5120 && (long)a.LedgerView("allocMarkLate") == 6144
                && (float)a.LedgerView("allocTD") == 1.5f && (float)a.LedgerView("allocTLate") == 2, "real-play ledger field/property contract");
            Time.unscaledTime = 5; GC.Collections = 5; At(7,14336); int reads = GC.Reads; a.AllocFrameBegin();
            Check(GC.Reads == reads+1 && Camera.Pres == 1 && Camera.Posts == 1 && Camera.Target(true,0) == preTarget && Camera.Target(false,0) == postTarget, "stable callbacks/no repeated self-test");
            Check(a.seenFirst == 5 && a.seenLast == 6, "next recorder begin sees both post times");
            At(7.125f,15360); a.AllocMarkSession(); At(7.25f,16384); a.AllocMarkTail(); At(7.5f,17408); a.AllocFrameEnd();
            Check(r.allocRecPrevOther == 9216 && r.allocRecPrevRender == 8192 && r.allocRecPrevPreR == 2048 && r.allocRecPrevInR == 4096 && r.allocRecPrevPostR == 2048, "recorder reads all marks before reset");
            Check(r.allocRecPrevMod == 3072 && r.allocRecPrevGc == 2 && a.allocMarkPreRender == -1 && a.allocMarkPostRender == -1 && a.allocTPostFirst == -1 && a.allocTPostLast == -1, "post-frame reset and GC delta");
            Check(a.Count("AUDIO-HOOK") == 1 && a.Count("ALLOC-ATTR role") == 1 && CacheCensusReporter.Calls == 1, "no early window report");

            Time.unscaledTime = 10; GC.Collections = 6; At(10,16384); a.AllocFrameBegin(); a.authoredAudioHookSample.RecordCall(4*ms);
            At(10.25f,15360); a.AllocMarkSession(); At(10.5f,16384); a.AllocMarkTail(); At(10.75f,14336);
            CacheCensusReporter.Fail = true; AllocRecHeavy = true; a.AllocFrameEnd();
            Check(r.allocRecPrevMod == 0 && r.allocRecPrevPre == 0 && r.allocRecPrevMid == 1024 && r.allocRecPrevTail == 0, "clamp negative segment and mod deltas");
            Check(r.allocRecPrevHeapDelta == -3072 && r.allocRecPrevOther == -1024, "recorder retains its signed raw deltas");
            Check(EtgMultiplayerGapHooks.Marks == 1 && a.Last("cache census") == "cache census failed: fixture census", "heavy-only GAP and census catch");
            Check(a.Last("AUDIO-HOOK") == "AUDIO-HOOK role=host t=10.0 calls=1 perFrame=0.5 hookMsTotal=4.0 worstFrameMs=750.0 worstFrameHookMs=4.00 worstFrameCalls=1", "audio accumulation and worst frame");
            Check(a.Last("ALLOC-ATTR role").Contains("frames=2 modKB/f=1.5 otherKB/f=4.5 preKB/f=0.5 midKB/f=1.0 tailKB/f=0.5 postUpdKB/f=0.5 renderKB/f=9.0 preRenderKB/f=1.0 inRenderKB/f=2.0 postRenderKB/f=1.0 gc=3 negFrames=2"), "window net heap, negative count and sums");
            Check(a.lines[a.lines.Count-3].StartsWith("AUDIO-HOOK") && a.lines[a.lines.Count-2].StartsWith("ALLOC-ATTR role"), "audio/alloc/census order");

            CacheCensusReporter.Fail = false; AllocRecHeavy = false; At(12,14336); a.AllocLateProbe();
            Time.unscaledTime = 20; At(20,14336); a.AllocFrameBegin(); a.AllocMarkSession(); a.AllocMarkTail(); a.AllocFrameEnd();
            Check(a.Last("ALLOC-ATTR role").Contains("frames=1 modKB/f=0.0 otherKB/f=0.0 preKB/f=0.0 midKB/f=0.0 tailKB/f=0.0 postUpdKB/f=0.0 renderKB/f=0.0 preRenderKB/f=0.0 inRenderKB/f=0.0 postRenderKB/f=0.0 gc=0 negFrames=0"), "allocation and GC window fully reset");
            Check(a.Last("AUDIO-HOOK") == "AUDIO-HOOK role=host t=20.0 calls=0 perFrame=0.0 hookMsTotal=0.0 worstFrameMs=0.0 worstFrameHookMs=0.00 worstFrameCalls=0", "audio window fully reset");
            Time.unscaledTime = 30; a.AllocFrameBegin(); a.AllocFrameEnd();
            Check(a.Count("AUDIO-HOOK") == 3 && a.Count("ALLOC-ATTR role") == 4, "quiet audio window is retired independently");
            a.verboseLogs = true; Time.unscaledTime = 40; a.AllocFrameBegin(); a.AllocFrameEnd();
            a.verboseLogs = false; a.perfReportAlways = true; Time.unscaledTime = 50; a.AllocFrameBegin(); a.AllocFrameEnd();
            Check(a.Count("AUDIO-HOOK") == 5 && a.Last("AUDIO-HOOK").Contains(" t=50.0 "), "verbose and perf switches both live");
            Check(b.authoredAudioHookSample.Ticks == 89 && !b.allocCameraHooked, "first plugin never drains second plugin");
            At(51,20000); b.AllocFrameBegin();
            Check(Camera.Pres == 2 && Camera.Posts == 2 && Camera.Target(true,1) != preTarget && Camera.Target(false,1) != postTarget, "one stable pair per plugin");
            At(52,21000); Camera.Pre(c1); At(53,22000); Camera.Post(c2);
            b.authoredAudioHookSample.RecordCall(ms); b.AllocMarkSession(); b.AllocMarkTail(); b.AllocFrameEnd();
            Check(a.allocMarkPreRender == 21000 && a.allocMarkPostRender == 22000 && b.allocMarkPreRender == -1 && b.allocMarkPostRender == -1, "ending B does not reset A");
            Check(b.Last("AUDIO-HOOK").Contains("role=client t=50.0 calls=1 ") && CacheCensusReporter.Last == b && a.Count("ALLOC-ATTR probe") == 1 && b.Count("ALLOC-ATTR probe") == 1, "independent windows, role and census receiver");

            // Missing late / pre / post are independent, and a zero-byte mark did fire.
            Check(b.allocRecorderState.allocRecPrevRender == -1 && b.allocRecorderState.allocRecPrevPreR == -1
                && b.allocRecorderState.allocRecPrevInR == 1000 && b.allocRecorderState.allocRecPrevPostR == -2000, "camera pair without LateUpdate");
            At(54,1000); b.AllocLateProbe(); Camera.Post(c2); At(55,1500); b.AllocFrameBegin(); b.AllocFrameEnd();
            Check(b.allocRecorderState.allocRecPrevPreR == -1 && b.allocRecorderState.allocRecPrevInR == -1
                && b.allocRecorderState.allocRecPrevPostR == 500, "post without pre");
            At(56,0); Camera.Pre(c1); At(57,2000); Camera.Pre(c2); b.AllocFrameBegin(); b.AllocFrameEnd();
            Check(b.allocRecorderState.allocRecPrevPreR == -1000 && b.allocRecorderState.allocRecPrevInR == -1
                && b.allocRecorderState.allocRecPrevPostR == -1 && b.allocTPre == 56, "zero first pre without post");

            var counter = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), typeof(global::System.GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            Steady(a,c1,8192); long before = counter(); Steady(a,c1,16384); long bytes = counter() - before;
            Check(bytes == 0 && Camera.Pres == 2 && Camera.Posts == 2, "steady-state allocations/subscriptions");
            var output = new List<string>();
            output.Add("checks=" + checks + " warm=8192 frames=16384 managedBytes=" + bytes);
            Windows(output,a.lines); Windows(output,b.lines);
            return output.ToArray();
        }
    }
}
'@
$fixture = $fixture.Replace('__RECORDER_END__',$end.Source).Replace('__SINK__',$sink).Replace('__CENSUS_PORT__',$censusPort)
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
$fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($name in 'mscorlib.dll','System.dll','System.Core.dll') {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $fw $name))
})
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('DynamicallyLinkedLibrary').WithOptimizationLevel('Release')
function Run-Probe([string]$label,[string[]]$units) {
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture,$parse,'W14-09-fixture.cs')
        for ($i=0; $i -lt $paths.Count; $i++) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($units[$i],$parse,$paths[$i]) }
    )
    $asm = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create("FrameAttributionW1409$label",$trees,$refs,$options)
    $stream = [IO.MemoryStream]::new()
    try {
        $emit = $asm.Emit($stream)
        if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        [Reflection.Assembly]::Load($stream.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)::Run()
    } finally { $stream.Dispose() }
}
$old = @(foreach ($path in $paths) {
    $s = git -C $root show "$($base):$path"
    if ($LASTEXITCODE) { throw "Baseline unavailable: $path" }
    $s -join [char]10
})
$current = @(foreach ($path in $paths) { [IO.File]::ReadAllText((Get-TestInputPlainItem (Join-Path $root $path)).FullName) })
$ns = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($current[0],$parse).GetRoot().Members[0]
if ($ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1 -or $ns.Members[0].Identifier.ValueText -cne 'FrameAllocationAttribution' -or
    $ns.Members[0].Modifiers.ToString() -cne 'internal sealed') { throw 'Expected standalone FrameAllocationAttribution' }
$adapter = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($current[1],$parse).GetRoot().Members[0].Members[0]
$owners = @($adapter.Members | Where-Object { $_.Kind() -eq 'FieldDeclaration' -and $_.Declaration.Type.ToString() -ceq 'FrameAllocationAttribution' })
if ($owners.Count -ne 1 -or $owners[0].Modifiers.ToString() -cne 'private readonly' -or $owners[0].Declaration.Variables.Count -ne 1) {
    throw 'Expected one readonly sampler per plugin'
}
$prior = [Environment]::GetEnvironmentVariable('ETGM_ALLOC_INTERVAL')
try {
    [Environment]::SetEnvironmentVariable('ETGM_ALLOC_INTERVAL','10')
    $before = @(Run-Probe Before $old)
    $after = @(Run-Probe After $current)
    if ($before.Count -lt 2 -or ($before -join [char]10) -cne ($after -join [char]10)) { throw 'Baseline/candidate window records differ' }
    "PASS #2996 C#5/Framework references, in-memory/CoreCLR: baseline $($before[0]); candidate $($after[0]); matching report lines=$($after.Count-1). Fixed net-heap trace; no Unity or game."
} finally { [Environment]::SetEnvironmentVariable('ETGM_ALLOC_INTERVAL',$prior) }
