# Offline self-check for the elevator-departure diagnostics (tests-only, no game launch).
# Extracts the exact <ELEVATOR-DIAG-BEGIN>..<ELEVATOR-DIAG-END> region from the probe file.
# Rules under test: every field is tri-state (missing input -> explicit unobserved(input-missing:x),
# never a silent 0/false), booleans are asserted on both sides, and the raw sample is echoed.
$ErrorActionPreference = "Stop"
$tests = $PSScriptRoot
$repo = Split-Path -Parent $tests
$probe = Join-Path $tests "RealPlayBossPresentationFixture.cs"
$stamp = Get-Date -Format "yyyyMMdd-HHmmss-fff"
$out = Join-Path $repo ("build/elevator-diag-" + $stamp)
$null = New-Item -ItemType Directory -Path $out -Force
$text = [IO.File]::ReadAllText($probe)
$begin = $text.IndexOf("// <ELEVATOR-DIAG-BEGIN>")
$end = $text.IndexOf("// <ELEVATOR-DIAG-END>")
if ($begin -lt 0 -or $end -lt 0 -or $end -le $begin) { throw "ELEVATOR-DIAG markers missing" }
$region = $text.Substring($begin, $end - $begin + "// <ELEVATOR-DIAG-END>".Length)
$diag = Join-Path $out "BossFixtureElevatorDiagnostics.cs"
[IO.File]::WriteAllText($diag, $region, [Text.UTF8Encoding]::new($false))
$harness = Join-Path $out "Harness.cs"
$harnessText = @'
using System;
public static class ElevatorDiagHarness
{
    private static int checks;
    private static int failures;
    private static string firstFailure = "";
    private static int triStateCases;
    private static int negativeControls;
    private const int ExpectedTriStateCases = 4;
    private const int ExpectedNegativeControls = 6;
    private static void TriState(bool ok, string label)
    {
        triStateCases++;
        Check(ok, label);
    }
    private static void NegativeControl(bool ok, string label)
    {
        negativeControls++;
        Check(ok, label);
    }
    private static bool NoSentinelLeak(string line)
    {
        if (line == null) return false;
        if (line.IndexOf("=-1", StringComparison.Ordinal) >= 0) return false;
        if (line.IndexOf("=NaN", StringComparison.Ordinal) >= 0) return false;
        return true;
    }
    private static void Check(bool ok, string label)
    {
        checks++;
        if (!ok) { failures++; if (firstFailure.Length == 0) firstFailure = label; }
    }
    private static BossFixtureElevatorDiagnostics.Sample Ready()
    {
        BossFixtureElevatorDiagnostics.Sample s = new BossFixtureElevatorDiagnostics.Sample();
        s.Role = "A"; s.Instance = "Elevator_Departure(Clone)#4711"; s.ArrivedState = "Ready"; s.Clip = "intro"; s.CompletedHooks = 1;
        s.DepartPath = "platform-trigger"; s.FloorBefore = 2; s.FloorAfter = 3;
        s.Enqueued = 1; s.Consumed = 1;
        return s;
    }
    public static int Main()
    {
        string ready = BossFixtureElevatorDiagnostics.Describe(Ready());
        Check(ready.IndexOf("arrived=true", StringComparison.Ordinal) >= 0, "D1 arrived true");
        Check(ready.IndexOf("rawState=Ready", StringComparison.Ordinal) >= 0, "D1 raw state echoed");
        Check(ready.IndexOf("instance=Elevator_Departure(Clone)#4711", StringComparison.Ordinal) >= 0, "D1 instance echoed");
        Check(ready.IndexOf("floorBefore=2", StringComparison.Ordinal) >= 0 && ready.IndexOf("floorAfter=3", StringComparison.Ordinal) >= 0, "D1 floors echoed");
        BossFixtureElevatorDiagnostics.Sample notReady = Ready();
        notReady.ArrivedState = "Complete";
        string complete = BossFixtureElevatorDiagnostics.Describe(notReady);
        Check(complete.IndexOf("arrived=false", StringComparison.Ordinal) >= 0, "D2 arrived false side");
        Check(complete.IndexOf("rawState=Complete", StringComparison.Ordinal) >= 0, "D2 raw state echoed");
        BossFixtureElevatorDiagnostics.Sample noState = Ready();
        noState.ArrivedState = "";
        string missingState = BossFixtureElevatorDiagnostics.Describe(noState);
        NegativeControl(missingState.IndexOf("arrived=unobserved(input-missing:m_isArrived)", StringComparison.Ordinal) >= 0, "D3 missing state explicit");
        Check(missingState.IndexOf("arrived=false", StringComparison.Ordinal) < 0, "D3 not silent false");
        BossFixtureElevatorDiagnostics.Sample unreadableClip = Ready();
        unreadableClip.Clip = null;
        string unreadableClipLine = BossFixtureElevatorDiagnostics.Describe(unreadableClip);
        NegativeControl(unreadableClipLine.IndexOf("clip=unobserved(input-missing:clip)", StringComparison.Ordinal) >= 0, "D4a unreadable clip explicit");
        TriState(unreadableClipLine.IndexOf("clip=none", StringComparison.Ordinal) < 0, "D4a not reported as none");
        BossFixtureElevatorDiagnostics.Sample nullClip = Ready();
        nullClip.Clip = "";
        string nullClipLine = BossFixtureElevatorDiagnostics.Describe(nullClip);
        TriState(nullClipLine.IndexOf("clip=none", StringComparison.Ordinal) >= 0, "D4b legal null reported as none");
        TriState(nullClipLine.IndexOf("input-missing:clip", StringComparison.Ordinal) < 0, "D4b none is not input-missing");
        TriState(ready.IndexOf("clip=intro", StringComparison.Ordinal) >= 0, "D4c named clip echoed");
        BossFixtureElevatorDiagnostics.Sample noInstance = Ready();
        noInstance.Instance = null;
        string noInstanceLine = BossFixtureElevatorDiagnostics.Describe(noInstance);
        NegativeControl(noInstanceLine.IndexOf("instance=unobserved(input-missing:instance)", StringComparison.Ordinal) >= 0, "D4d unreadable instance explicit");
        BossFixtureElevatorDiagnostics.Sample noHooks = Ready();
        noHooks.CompletedHooks = -1;
        NegativeControl(BossFixtureElevatorDiagnostics.Describe(noHooks).IndexOf("completedHooks=unobserved(input-missing:completedHooks)", StringComparison.Ordinal) >= 0, "D5 missing hooks explicit");
        BossFixtureElevatorDiagnostics.Sample noFloor = Ready();
        noFloor.FloorBefore = -1;
        NegativeControl(BossFixtureElevatorDiagnostics.Describe(noFloor).IndexOf("floorBefore=unobserved(input-missing:floorBefore)", StringComparison.Ordinal) >= 0, "D6 missing floor explicit");
        BossFixtureElevatorDiagnostics.Sample noCounter = Ready();
        noCounter.Enqueued = -1;
        string missingCounter = BossFixtureElevatorDiagnostics.Describe(noCounter);
        NegativeControl(missingCounter.IndexOf("enqueued=unobserved(input-missing:enqueued)", StringComparison.Ordinal) >= 0, "D7 missing counter explicit");
        Check(BossFixtureElevatorDiagnostics.AnyMissing(noCounter, missingCounter), "D8 AnyMissing true on missing");
        Check(!BossFixtureElevatorDiagnostics.AnyMissing(Ready(), ready), "D8 AnyMissing false on complete");
        string[] receipt = { ready, complete, missingState, unreadableClipLine, nullClipLine, missingCounter };
        int leaks = 0;
        for (int i = 0; i < receipt.Length; i++) if (!NoSentinelLeak(receipt[i])) leaks++;
        Check(leaks == 0, "D9 no sentinel leak");
        Check(triStateCases == ExpectedTriStateCases, "D10 tri-state count");
        Check(negativeControls == ExpectedNegativeControls, "D10 negative control count");
        Console.WriteLine("ELEVATOR-DIAG-COUNTS triStateCases=" + triStateCases + "/" + ExpectedTriStateCases
            + " negativeControls=" + negativeControls + "/" + ExpectedNegativeControls);
        Console.WriteLine("ELEVATOR-DIAG-D4 " + nullClipLine);
        Console.WriteLine("ELEVATOR-DIAG finished checks=" + checks + " failures=" + failures
            + (failures == 0 ? " failed=[]" : " failed=[" + firstFailure + "...]"));
        Console.WriteLine("ELEVATOR-DIAG-D1 " + ready);
        Console.WriteLine("ELEVATOR-DIAG-D3 " + missingState);
        Console.WriteLine("ELEVATOR-DIAG-D7 " + missingCounter);
        return failures == 0 ? 0 : 1;
    }
}
'@
[IO.File]::WriteAllText($harness, $harnessText, [Text.UTF8Encoding]::new($false))
$exe = Join-Path $out "elevator-diag-selfcheck.exe"
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc -nologo -langversion:5 -codepage:65001 "-out:$exe" $diag $harness 2>&1 | Set-Content -LiteralPath (Join-Path $out "compile.log") -Encoding utf8
if ($LASTEXITCODE -ne 0) { Get-Content -LiteralPath (Join-Path $out "compile.log") | Select-Object -Last 8; throw "ELEVATOR-DIAG-COMPILE-FAILED" }
$runOutput = & $exe
$exit = $LASTEXITCODE
$runOutput | Tee-Object -FilePath (Join-Path $out "output.txt")
"ELEVATOR-DIAG-OUT=$out"
$line = @($runOutput | Where-Object { $_ -match "^ELEVATOR-DIAG finished" })
if ($line.Count -ne 1) { throw "ELEVATOR-DIAG-NO-VERDICT" }
$m = [regex]::Match($line[0], "checks=(\d+) failures=(\d+)")
if (-not $m.Success) { throw "ELEVATOR-DIAG-NO-COUNTS" }
$checked = [int]$m.Groups[1].Value
$failed = [int]$m.Groups[2].Value
if ($exit -ne 0 -or $failed -ne 0) { throw "ELEVATOR-DIAG-FAILED exit=$exit failed=$failed" }
$countLine = @($runOutput | Where-Object { $_ -match "^ELEVATOR-DIAG-COUNTS" })
if ($countLine.Count -ne 1) { throw "ELEVATOR-DIAG-NO-COUNTS" }
$cm = [regex]::Match($countLine[0], "triStateCases=(\d+)/(\d+) negativeControls=(\d+)/(\d+)")
if (-not $cm.Success) { throw "ELEVATOR-DIAG-COUNTS-UNPARSABLE" }
$tri = $cm.Groups[1].Value + "/" + $cm.Groups[2].Value
$neg = $cm.Groups[3].Value + "/" + $cm.Groups[4].Value
if ($cm.Groups[1].Value -ne $cm.Groups[2].Value) { throw "ELEVATOR-DIAG-TRISTATE-DRIFT $tri" }
if ($cm.Groups[3].Value -ne $cm.Groups[4].Value) { throw "ELEVATOR-DIAG-NEGATIVE-CONTROL-DRIFT $neg" }
"ELEVATOR-DIAG-CHECKS checked=$checked triStateCases=$tri negativeControls=$neg failed=[] nativeUnityExecution=False"

# Reflected-name existence: the diagnostics reads these members by string, so a product or
# native rename must fail here instead of silently degrading every field to unobserved(...).
# Absence of the decompiled tree is environment-unavailable, not a pass.
# The arrays are the only name lists; the expected counts are independent constants on purpose:
# if someone shrinks a list, the drift assertion below fails instead of the denominator shrinking
# with it (a derived `expected` would make the denominator meaningless).
$productExpected = 2
$nativeExpected = 4
$productNames = @("deferredFloorEnqueued", "deferredFloorConsumed")
$nativeNames = @("m_isArrived", "elevatorAnimator", "CurrentClip", "AnimationCompleted")
if ($productNames.Count -ne $productExpected) { throw ("ELEVATOR-DIAG-IDENT-PRODUCT-COUNT-DRIFT expected=$productExpected actual=" + $productNames.Count) }
if ($nativeNames.Count -ne $nativeExpected) { throw ("ELEVATOR-DIAG-IDENT-NATIVE-COUNT-DRIFT expected=$nativeExpected actual=" + $nativeNames.Count) }
$srcFiles = @(Get-ChildItem -LiteralPath (Join-Path $repo "src") -Filter *.cs -File -ErrorAction SilentlyContinue)
if ($srcFiles.Count -eq 0) { throw "ELEVATOR-DIAG-IDENT-NO-SRC" }
$productMissing = @()
foreach ($name in $productNames) {
    $hit = $false
    foreach ($file in $srcFiles) {
        if ((Get-Content -LiteralPath $file.FullName -Raw) -match [regex]::Escape($name)) { $hit = $true; break }
    }
    if (-not $hit) { $productMissing += $name }
}
if ($productMissing.Count -gt 0) { throw ("ELEVATOR-DIAG-IDENT-PRODUCT-MISSING " + ($productMissing -join ",")) }
# NOTE: `names=` counts identifiers, `checked=` counts Check() calls; keep them distinct.
"ELEVATOR-DIAG-IDENT-PRODUCT names=$($productNames.Count) expected=$productExpected failed=[]"
$nativeDir = Join-Path $repo "decompiled"
$nativeAnchor = Join-Path $nativeDir "ElevatorDepartureController.cs"
if (Test-Path -LiteralPath $nativeAnchor) {
    $nativeFiles = @(Get-ChildItem -LiteralPath $nativeDir -Filter *.cs -File -ErrorAction SilentlyContinue)
    $nativeMissing = @()
    foreach ($name in $nativeNames) {
        $hit = $false
        foreach ($file in $nativeFiles) {
            if ((Get-Content -LiteralPath $file.FullName -Raw) -match [regex]::Escape($name)) { $hit = $true; break }
        }
        if (-not $hit) { $nativeMissing += $name }
    }
    if ($nativeMissing.Count -gt 0) { throw ("ELEVATOR-DIAG-IDENT-NATIVE-MISSING " + ($nativeMissing -join ",")) }
    "ELEVATOR-DIAG-IDENT-NATIVE names=$($nativeNames.Count) expected=$nativeExpected failed=[]"
} else {
    "ELEVATOR-DIAG-IDENT-NATIVE names=0 expected=$nativeExpected failed=[] status=environment-unavailable (decompiled/ not in this tree)"
}
