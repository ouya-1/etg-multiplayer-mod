# Offline self-check for the Dragun presentation observer summarizer (tests-only, no game launch).
# Extracts the exact <DRAGUN-SUMMARY-BEGIN>..<DRAGUN-SUMMARY-END> region from the probe file,
# compiles it with csc (no Unity references) and drives synthetic snapshots:
#   S1 full run            -> every N1..N5 carries real numbers, status INCOMPLETE(readings)
#   S2 intro only          -> N1 numeric; N3/N4/N5 == unobserved(phase-absent)
#   S3 near-death only     -> N3 numeric; N1/N4/N5 phase-absent
#   S4 negative control    -> death phase with CrackMax=NaN must report unobserved(input-missing:crack)
#   S5 vocabulary guard    -> no output may contain not-implemented anywhere
$ErrorActionPreference = "Stop"
$tests = $PSScriptRoot
$repo = Split-Path -Parent $tests
$probe = Join-Path $tests "RealPlayBossPresentationDragun.cs"
$stamp = Get-Date -Format "yyyyMMdd-HHmmss-fff"
$out = Join-Path $repo ("build/dragun-summary-" + $stamp)
$null = New-Item -ItemType Directory -Path $out -Force
$text = [IO.File]::ReadAllText($probe)
$begin = $text.IndexOf("// <DRAGUN-SUMMARY-BEGIN>")
$end = $text.IndexOf("// <DRAGUN-SUMMARY-END>")
if ($begin -lt 0 -or $end -lt 0 -or $end -le $begin) { throw "DRAGUN-SUMMARY markers missing" }
$region = $text.Substring($begin, $end - $begin + "// <DRAGUN-SUMMARY-END>".Length)
$summary = Join-Path $out "DragunObservationSummary.cs"
[IO.File]::WriteAllText($summary, $region, [Text.UTF8Encoding]::new($false))
$harness = Join-Path $out "Harness.cs"
$harnessText = @'
using System;
public static class DragunSummaryHarness
{
    private static int checks;
    private static int failures;
    private static string firstFailure = "";
    private static void Check(bool ok, string label)
    {
        checks++;
        if (!ok) { failures++; if (firstFailure.Length == 0) firstFailure = label; }
    }
    private static DragunObservationSummary.Host FullHost()
    {
        DragunObservationSummary.Host h = new DragunObservationSummary.Host();
        h.Role = "A"; h.HpFirst = 1200f; h.HpLast = 0f; h.HpMax = 1200f;
        h.CrackMax = 0.85f; h.CharMax = 1f; h.ZoomMin = 0.75f;
        h.FadeMin = 0.02f; h.FadeMinNearDeath = 0.01f;
        h.AmbientFirst = 0.45f; h.AmbientMax = 0.92f; h.AmbientLast = 0.45f;
        h.BodyOn = 240; h.BodyOff = 30; h.NearDeathFrames = 40; h.TransitionFrames = 12; h.Samples = 90;
        h.NearDeathSeen = true; h.TransitionSeen = true; h.Dead = true; h.DeathView = true;
        h.BridgeTerminal = true; h.Retired = true; h.Bound = true;
        h.IntroClip = "intro"; h.TransitionClip = "roar"; h.DeathClip = "death"; h.BodyClip = "idle";
        h.IntroDummyId = 301; h.TransitionDummyId = 302; h.DeathDummyId = 303;
        return h;
    }
    private static DragunObservationSummary.Client FullClient()
    {
        DragunObservationSummary.Client c = new DragunObservationSummary.Client();
        c.BodyOn = 200; c.BodyOff = 20; c.IntroFrames = 24; c.TransitionFrames = 10; c.Samples = 90;
        c.CrackMax = 0.8f; c.FadeMin = 0.02f;
        c.AmbientFirst = 0.45f; c.AmbientMax = 0.9f; c.AmbientLast = 0.45f;
        c.NearDeathSeen = true; c.Retired = true; c.Seen = true;
        c.IntroDummyId = 401; c.TransitionDummyId = 402;
        return c;
    }
    private static DragunObservationSummary.Inputs FullInputs()
    {
        DragunObservationSummary.Inputs i = new DragunObservationSummary.Inputs();
        i.IntroSeen = true; i.IntroStart = 10; i.IntroEnd = 40; i.ClientPhases = 3; i.ClientIntroSprites = 4;
        return i;
    }
    private static bool Numeric(string[] n)
    {
        for (int i = 0; i < n.Length; i++)
        {
            if (string.IsNullOrEmpty(n[i])) return false;
            if (n[i].IndexOf("unobserved(", StringComparison.Ordinal) >= 0) return false;
            if (n[i].IndexOf("not-implemented", StringComparison.Ordinal) >= 0) return false;
            bool hasDigit = false;
            for (int c = 0; c < n[i].Length; c++)
            {
                if (char.IsDigit(n[i][c])) { hasDigit = true; break; }
            }
            if (!hasDigit) return false;
        }
        return true;
    }
    private static bool AllAbsent(string[] n, int[] indexes)
    {
        for (int i = 0; i < indexes.Length; i++)
        {
            string expected = "unobserved(phase-absent)";
            if (n[indexes[i]] != expected) return false;
        }
        return true;
    }
    private static void NoNotImplemented(string[] n, string label)
    {
        for (int i = 0; i < n.Length; i++)
        {
            Check(n[i] != null && n[i].IndexOf("not-implemented", StringComparison.Ordinal) < 0, label + " n" + (i + 1) + " vocabulary");
        }
    }
    public static int Main()
    {
        // S1: every phase present -> every field carries a real value.
        DragunObservationSummary.Result full = DragunObservationSummary.Build(FullHost(), FullClient(), FullInputs());
        Check(Numeric(full.N), "S1 every n1..n5 numeric");
        Check(full.Status.IndexOf("INCOMPLETE(", StringComparison.Ordinal) == 0, "S1 status prefix");
        Check(full.Status.IndexOf("input-missing", StringComparison.Ordinal) < 0, "S1 status without input-missing");
        Check(full.N[0].IndexOf("intro seen=1", StringComparison.Ordinal) >= 0, "S1 n1 intro seen");
        Check(full.N[1].IndexOf("crackMax=0.85", StringComparison.Ordinal) >= 0, "S1 n2 crack value");
        Check(full.N[2].IndexOf("whiteFlashMin=0.01", StringComparison.Ordinal) >= 0, "S1 n3 flash value");
        Check(full.N[3].IndexOf("deathView=1", StringComparison.Ordinal) >= 0, "S1 n4 death view");
        Check(full.N[4].IndexOf("ambientRestoredDelta=0.000", StringComparison.Ordinal) >= 0, "S1 n5 restored delta");
        NoNotImplemented(full.N, "S1");
        // S2: intro only -> near-death/death/retire phases are absent, not missing inputs.
        DragunObservationSummary.Host introHost = new DragunObservationSummary.Host();
        introHost.Role = "A"; introHost.BodyOn = 60; introHost.BodyOff = 12; introHost.Samples = 30;
        introHost.BodyClip = "idle"; introHost.IntroClip = "intro"; introHost.IntroDummyId = 301;
        introHost.HpFirst = 1200f; introHost.HpLast = 1200f; introHost.CrackMax = 0f; introHost.CharMax = 1f;
        introHost.AmbientFirst = 0.45f; introHost.AmbientMax = 0.45f; introHost.AmbientLast = 0.45f;
        DragunObservationSummary.Client introClient = new DragunObservationSummary.Client();
        introClient.BodyOn = 50; introClient.IntroFrames = 20; introClient.IntroDummyId = 401;
        introClient.CrackMax = 0f; introClient.AmbientFirst = 0.45f; introClient.AmbientLast = 0.45f;
        introClient.FadeMin = 1f;
        DragunObservationSummary.Inputs introInputs = new DragunObservationSummary.Inputs();
        introInputs.IntroSeen = true; introInputs.IntroStart = 10; introInputs.IntroEnd = 40;
        introInputs.ClientPhases = 1; introInputs.ClientIntroSprites = 2;
        DragunObservationSummary.Result intro = DragunObservationSummary.Build(introHost, introClient, introInputs);
        Check(!intro.PhaseAbsent[0], "S2 intro phase present");
        Check(intro.N[0].IndexOf("intro seen=1", StringComparison.Ordinal) >= 0, "S2 n1 numeric");
        Check(AllAbsent(intro.N, new int[] { 2, 3, 4 }), "S2 n3/n4/n5 phase-absent");
        Check(intro.Status.IndexOf("input-missing", StringComparison.Ordinal) < 0, "S2 no input-missing for absent phases");
        NoNotImplemented(intro.N, "S2");
        // S3: near-death only -> n3 numeric, neighbours phase-absent.
        DragunObservationSummary.Host ndHost = new DragunObservationSummary.Host();
        ndHost.Role = "A"; ndHost.BodyOn = 40; ndHost.BodyOff = 4; ndHost.NearDeathFrames = 10; ndHost.TransitionFrames = 6;
        ndHost.NearDeathSeen = true; ndHost.TransitionSeen = true; ndHost.Samples = 20;
        ndHost.TransitionClip = "roar"; ndHost.TransitionDummyId = 302; ndHost.FadeMinNearDeath = 0.02f;
        ndHost.FadeMin = 0.02f; ndHost.AmbientFirst = 0.45f; ndHost.AmbientMax = 0.9f; ndHost.AmbientLast = 0.9f;
        ndHost.CrackMax = 0.6f; ndHost.CharMax = 1f; ndHost.BodyClip = "idle";
        DragunObservationSummary.Client ndClient = new DragunObservationSummary.Client();
        ndClient.BodyOn = 30; ndClient.FadeMin = 0.02f; ndClient.AmbientFirst = 0.45f; ndClient.AmbientLast = 0.9f;
        DragunObservationSummary.Inputs ndInputs = new DragunObservationSummary.Inputs();
        ndInputs.ClientPhases = 2;
        DragunObservationSummary.Result nd = DragunObservationSummary.Build(ndHost, ndClient, ndInputs);
        Check(nd.PhaseAbsent[2] == false, "S3 near-death phase present");
        Check(nd.N[2].IndexOf("whiteFlashMin=0.02", StringComparison.Ordinal) >= 0, "S3 n3 flash numeric");
        Check(AllAbsent(nd.N, new int[] { 3, 4 }), "S3 n4/n5 phase-absent");
        NoNotImplemented(nd.N, "S3");
        // S4: negative control - death phase present but the crack input is destroyed.
        DragunObservationSummary.Host broken = FullHost();
        broken.CrackMax = float.NaN;
        DragunObservationSummary.Result neg = DragunObservationSummary.Build(broken, FullClient(), FullInputs());
        Check(neg.Status == "INCOMPLETE(input-missing)", "S4 status explicit input-missing");
        Check(neg.N[1].IndexOf("unobserved(input-missing:crack)", StringComparison.Ordinal) >= 0, "S4 n2 flags crack");
        Check(neg.N[3].IndexOf("unobserved(input-missing:crack)", StringComparison.Ordinal) >= 0, "S4 n4 flags crack");
        Check(neg.N[3].IndexOf("crackMax=0", StringComparison.Ordinal) < 0, "S4 no silent zero");
        NoNotImplemented(neg.N, "S4");
        // S5: vocabulary guard - the forbidden marker never appears in any status.
        Check(full.Status.IndexOf("not-implemented", StringComparison.Ordinal) < 0, "S5 full status vocabulary");
        Check(neg.Status.IndexOf("not-implemented", StringComparison.Ordinal) < 0, "S5 negative status vocabulary");
        Console.WriteLine("DRAGUN-SUMMARY-SELFCHECK finished checks=" + checks + " failures=" + failures
            + (failures == 0 ? " failed=[]" : " failed=[" + firstFailure + "...]"));
        Console.WriteLine("DRAGUN-SUMMARY-S1 " + full.N[0]);
        Console.WriteLine("DRAGUN-SUMMARY-S1 " + full.N[2]);
        Console.WriteLine("DRAGUN-SUMMARY-S4 " + neg.N[3]);
        Console.WriteLine("DRAGUN-SUMMARY-STATUS full=" + full.Status + " negative=" + neg.Status);
        return failures == 0 ? 0 : 1;
    }
}
'@
[IO.File]::WriteAllText($harness, $harnessText, [Text.UTF8Encoding]::new($false))
$exe = Join-Path $out "dragun-summary-selfcheck.exe"
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc -nologo -langversion:5 -codepage:65001 "-out:$exe" $summary $harness 2>&1 | Set-Content -LiteralPath (Join-Path $out "compile.log") -Encoding utf8
if ($LASTEXITCODE -ne 0) { Get-Content -LiteralPath (Join-Path $out "compile.log") | Select-Object -Last 8; throw "DRAGUN-SUMMARY-COMPILE-FAILED" }
$runOutput = & $exe
$exit = $LASTEXITCODE
$runOutput | Tee-Object -FilePath (Join-Path $out "output.txt")
"DRAGUN-SUMMARY-OUT=$out"
$line = @($runOutput | Where-Object { $_ -match "^DRAGUN-SUMMARY-SELFCHECK finished" })
if ($line.Count -ne 1) { throw "DRAGUN-SUMMARY-SELFCHECK-NO-VERDICT" }
$m = [regex]::Match($line[0], "checks=(\d+) failures=(\d+)")
if (-not $m.Success) { throw "DRAGUN-SUMMARY-SELFCHECK-NO-COUNTS" }
$checked = [int]$m.Groups[1].Value
$failed = [int]$m.Groups[2].Value
if ($exit -ne 0 -or $failed -ne 0) { throw "DRAGUN-SUMMARY-SELFCHECK-FAILED exit=$exit failed=$failed" }
"DRAGUN-OBSERVATION-GATE-CHECKS checked=$checked failed=[] nativeUnityExecution=False"
"DRAGUN-SUMMARY-SELFCHECK PASS nativeUnityExecution=False"
