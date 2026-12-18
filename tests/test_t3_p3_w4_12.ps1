#requires -Version 7.0
# #2878: exercise the production camera sampler against isolated event fields in memory.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$core = [IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerGapHooks.cs'))
$context = [IO.File]::ReadAllText((Join-Path $root 'src/Runtime/EtgPluginContext.cs'))
if ($core -match '\bpartial\s+class\s+EtgMultiplayerPlugin\b') { throw 'Gap sampler still declares the plugin partial.' }

$fixture = @'
namespace UnityEngine
{
    public static class Application { public static Action onBeforeRender; }
    public class Camera
    {
        public delegate void CameraCallback(Camera camera);
        public static CameraCallback onPreCull, onPreRender, onPostRender;
        public string name;
        public int GetInstanceID() { return 17; }
    }
}
namespace EtgMultiplayer
{
    public static class GapHooksW4Tests
    {
        private static int checks;
        private static string sequence;
        private static Camera expected;
        private static readonly Exception failure = new InvalidOperationException("handler");
        private static readonly Type core = typeof(EtgMultiplayerGapHooks);
        private const BindingFlags hidden = BindingFlags.Static | BindingFlags.NonPublic;
        private static object Field(string name) { return core.GetField(name, hidden).GetValue(null); }
        private static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception(label);
            checks++;
        }
        private sealed class Sink : IEtgDiagnosticsSink
        {
            internal readonly List<string> Lines = new List<string>();
            internal bool failFirst;
            public void LogBoth(string line)
            {
                if (failFirst) { failFirst = false; throw new InvalidOperationException("logger"); }
                Lines.Add(line);
            }
        }
        private sealed class Listener
        {
            private readonly string id;
            internal Listener(string id) { this.id = id; }
            internal void Hit(Camera camera)
            {
                Check(Object.ReferenceEquals(camera, expected), "bound target received different camera");
                sequence += id;
                System.Threading.Thread.Sleep(4);
            }
        }
        private static void Before() { sequence += "B"; }
        private static void Fail(Camera camera) { sequence += "X"; throw failure; }
        private static void After(Camera camera) { sequence += "!"; }
        private static void Post(Camera camera) { sequence += "P"; }
        public static int Run()
        {
            Check(core.IsAbstract && core.IsSealed && core.IsNotPublic, "owner must be internal static");
            Sink sink = new Sink();
            int count = 0;
            Check(EtgMultiplayerGapHooks.InstallHookTimers(sink, ref count), "empty install");
            Check(count == 0 && sink.Lines[0] == "HOOKS-LIST count=0/0/0/0 types=-,-,-,-", "empty logs/count");
            Action before = Before;
            Application.onBeforeRender = before;
            Listener a = new Listener("a"), b = new Listener("b");
            Camera.CameraCallback first = a.Hit;
            Camera.onPreCull = first;
            Camera.onPreCull += b.Hit;
            Camera.onPreCull += first;
            Camera.onPreRender = Fail;
            Camera.onPreRender += After;
            Camera.onPostRender = Post;
            Camera.CameraCallback original = Camera.onPreCull;
            sink.failFirst = true;
            Check(!EtgMultiplayerGapHooks.InstallHookTimers(sink, ref count), "fail install");
            Check(sink.Lines[1] == "HOOKS-FAIL ex=InvalidOperationException msg=logger" && count == 0 &&
                Object.ReferenceEquals(original, Camera.onPreCull), "failure receipt or premature install");
            count = 10;
            Check(EtgMultiplayerGapHooks.InstallHookTimers(sink, ref count) && count == 16, "additive owner count");
            Check(sink.Lines[2] == "HOOKS-LIST count=1/3/2/1 types=GapHooksW4Tests.Before,Listener.Hit+Listener.Hit+Listener.Hit,GapHooksW4Tests.Fail+GapHooksW4Tests.After,GapHooksW4Tests.Post", "subscriber log");
            Check(Object.ReferenceEquals(before, Application.onBeforeRender), "before-render delegate must not be wrapped");
            Check(Camera.onPreCull.GetInvocationList().Length == 3, "multicast entries collapsed");
            expected = new Camera { name = "main" };
            EtgMultiplayerGapHooks.GapReset();
            EtgMultiplayerGapHooks.HookReset();
            Application.onBeforeRender();
            Camera.onPreCull(expected);
            Check(sequence == "Baba" && (int)Field("gapLastId") == 13, "callback order/duplicate target/exit marker");
            Exception thrown = null;
            try { Camera.onPreRender(expected); }
            catch (Exception ex) { thrown = ex; }
            Check(Object.ReferenceEquals(failure, thrown), "handler exception was lost or replaced");
            Check(sequence == "BabaX" && (int)Field("gapLastId") == 4, "throw must skip later handler and exit marker");
            Camera.onPostRender(expected);
            Check(sequence == "BabaXP" && (int)Field("gapLastId") == 15, "post-render marker/order");
            System.Collections.IList timings = (System.Collections.IList)Field("hookTimings");
            Check(timings.Count == 2, "failed handler recorded or same method partitioned by target");
            Type row = timings[0].GetType();
            Check((MethodInfo)row.GetField("method").GetValue(timings[0]) == first.Method &&
                (long)row.GetField("calls").GetValue(timings[0]) == 3, "original method identity/multiplicity");
            double ms;
            string summary = EtgMultiplayerGapHooks.HookSummary(out ms);
            Check(ms >= 1 && summary.StartsWith(" hook Listener.Hit ms=") && summary.Contains(" cam=main"),
                "hook log shape or original identity");
            EtgMultiplayerGapHooks.HookReset();
            Check(EtgMultiplayerGapHooks.HookSummary(out ms) == "" && ms == 0 && timings.Count == 2 &&
                (long)row.GetField("calls").GetValue(timings[0]) == 0, "reset measures, not subscriber identities");
            EtgMultiplayerGapHooks.GapReset();
            long[] times = (long[])Field("gapMs");
            int[] from = (int[])Field("gapFrom"), to = (int[])Field("gapTo");
            int[] cams = (int[])Field("gapCam"), gc = (int[])Field("gapGc");
            Check(times.Length == 8 && EtgMultiplayerGapHooks.GapSummary() == "", "empty eight-slot ring");
            for (int i = 0; i < 8; i++) times[i] = i + 1;
            core.GetField("gapLastTick", hidden).SetValue(null, System.Diagnostics.Stopwatch.GetTimestamp() - System.Diagnostics.Stopwatch.Frequency);
            core.GetField("gapLastId", hidden).SetValue(null, 0);
            EtgMultiplayerGapHooks.GapMark(1, expected);
            Check(times[0] >= 990 && times[1] == 2 && times[7] == 8 && from[0] == 0 && to[0] == 1 && cams[0] == 0,
                "full ring replaces minimum slot and keeps mark IDs and camera");
            EtgMultiplayerGapHooks.GapReset();
            times[0] = 10; times[1] = 50; times[2] = 40; times[3] = 30;
            from[1] = 0; to[1] = 1; cams[1] = 0; gc[1] = 2;
            from[2] = 3; to[2] = 13; from[3] = 5; to[3] = 15; from[0] = 4; to[0] = 14;
            Check(EtgMultiplayerGapHooks.GapSummary() ==
                " GAP ms=50 from=update-end to=beforeRender-in cam=main gc=2 GAP ms=40 from=preCull to=preCull-out cam=- gc=? GAP ms=30 from=postRender to=postRender-out cam=- gc=?",
                "top-three ordering, formatting, camera and GC fallback");
            Check(EtgMultiplayerGapHooks.GapSummary() == " GAP ms=10 from=preRender to=preRender-out cam=- gc=?" &&
                EtgMultiplayerGapHooks.GapSummary() == "", "summary must drain exactly its emitted entries");
            return checks;
        }
    }
}
'@

Add-Type -TypeDefinition ($core + [Environment]::NewLine + $context + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5'
$count = [EtgMultiplayer.GapHooksW4Tests]::Run()
if ($count -ne 24) { throw "Expected 24 camera-hook checks; executed $count." }

# The callers require Unity and the rest of the plugin to link. Check their actual C# 5
# syntax here without creating build outputs or claiming a full-plugin compilation.
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
foreach ($file in @('src/Diagnostics/EtgMultiplayerAllocRecorder.cs',
        'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerAllocAttribution.cs')) {
    $source = [IO.File]::ReadAllText((Join-Path $root $file))
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Length) { throw "$file C# 5 parse: $($errors -join '; ')" }
}
"PASS #2878: $count/24 camera-hook checks; sampler compiled in memory under C# 5; 2/2 callers parsed under C# 5. No Unity or live game."
