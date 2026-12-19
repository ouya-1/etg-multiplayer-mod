# Offline negative control for the boss-fixture elevator descent gate (tests-only, no game launch).
# Extracts the exact <ELEVATOR-GATE-BEGIN>..<ELEVATOR-GATE-END> region from the probe file and
# asserts, on synthetic inputs, that an unusable elevator fails closed with a readable code:
#   C1 no-player                  -> INVALID(fixture:elevator-unavailable) detail=no-player
#   C2 no-elevator scanned=3      -> ... detail=no-elevator scanned=3
#   C3 counter before=2 after=2   -> ... detail=counter-not-advanced before=2 after=2 departPath=native-DoDeparture-fallback
#   C4 advanced before=2 after=3  -> no verdict (must not fail)
#   C5 readability                -> every verdict starts with INVALID( and carries detail=
$ErrorActionPreference = "Stop"
$tests = $PSScriptRoot
$repo = Join-Path $PSScriptRoot '../../..'
$probe = Join-Path $PSScriptRoot "../../probes/RealPlayBossPresentationFixture.cs"
$stamp = Get-Date -Format "yyyyMMdd-HHmmss-fff"
$out = if ($env:ETGM_TEST_TEMP_OUTPUT -eq '1') { Join-Path $env:TEMP ("elevator-gate-" + $stamp) } else { Join-Path $repo ("build/elevator-gate-" + $stamp) }
$null = New-Item -ItemType Directory -Path $out -Force
$text = [IO.File]::ReadAllText($probe)
$begin = $text.IndexOf("// <ELEVATOR-GATE-BEGIN>")
$end = $text.IndexOf("// <ELEVATOR-GATE-END>")
if ($begin -lt 0 -or $end -lt 0 -or $end -le $begin) { throw "ELEVATOR-GATE markers missing" }
$region = $text.Substring($begin, $end - $begin + "// <ELEVATOR-GATE-END>".Length)
$gate = Join-Path $out "BossFixtureElevatorGate.cs"
[IO.File]::WriteAllText($gate, $region, [Text.UTF8Encoding]::new($false))
$harness = Join-Path $out "Harness.cs"
$harnessText = @'
using System;
public static class ElevatorGateHarness
{
    private static int checks;
    private static int failures;
    private static string firstFailure = "";
    private static void Check(bool ok, string label)
    {
        checks++;
        if (!ok) { failures++; if (firstFailure.Length == 0) firstFailure = label; }
    }
    public static int Main()
    {
        string noPlayer = BossFixtureElevatorGate.Evaluate(false, true, 0, 2, 2, "platform-trigger");
        Check(noPlayer == "INVALID(fixture:elevator-unavailable) detail=no-player", "C1 no-player code");
        Check(BossFixtureElevatorGate.IsFailClosed(noPlayer), "C1 fail-closed");
        string noElevator = BossFixtureElevatorGate.Evaluate(true, false, 3, 2, 2, "platform-trigger");
        Check(noElevator == "INVALID(fixture:elevator-unavailable) detail=no-elevator scanned=3", "C2 no-elevator code");
        Check(BossFixtureElevatorGate.IsFailClosed(noElevator), "C2 fail-closed");
        string stuck = BossFixtureElevatorGate.Evaluate(true, true, 1, 2, 2, "native-DoDeparture-fallback");
        Check(stuck == "INVALID(fixture:elevator-unavailable) detail=counter-not-advanced before=2 after=2 departPath=native-DoDeparture-fallback", "C3 counter code");
        Check(BossFixtureElevatorGate.IsFailClosed(stuck), "C3 fail-closed");
        string advanced = BossFixtureElevatorGate.Evaluate(true, true, 1, 2, 3, "platform-trigger");
        Check(advanced == null, "C4 advanced no verdict");
        Check(!BossFixtureElevatorGate.IsFailClosed(advanced), "C4 not fail-closed");
        Check(stuck.IndexOf("INVALID(", StringComparison.Ordinal) == 0 && stuck.IndexOf("detail=", StringComparison.Ordinal) > 0, "C5 readable code");
        Console.WriteLine("ELEVATOR-FAILCLOSED finished checks=" + checks + " failures=" + failures
            + (failures == 0 ? " failed=[]" : " failed=[" + firstFailure + "...]"));
        Console.WriteLine("ELEVATOR-FAILCLOSED-C3 " + stuck);
        Console.WriteLine("ELEVATOR-FAILCLOSED-C4 verdict=" + (advanced == null ? "<none>" : advanced));
        return failures == 0 ? 0 : 1;
    }
}
'@
[IO.File]::WriteAllText($harness, $harnessText, [Text.UTF8Encoding]::new($false))
$exe = Join-Path $out "elevator-gate-selfcheck.exe"
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc -nologo -langversion:5 -codepage:65001 "-out:$exe" $gate $harness 2>&1 | Set-Content -LiteralPath (Join-Path $out "compile.log") -Encoding utf8
if ($LASTEXITCODE -ne 0) { Get-Content -LiteralPath (Join-Path $out "compile.log") | Select-Object -Last 8; throw "ELEVATOR-GATE-COMPILE-FAILED" }
$runOutput = & $exe
$exit = $LASTEXITCODE
$runOutput | Tee-Object -FilePath (Join-Path $out "output.txt")
"ELEVATOR-GATE-OUT=$out"
$line = @($runOutput | Where-Object { $_ -match "^ELEVATOR-FAILCLOSED finished" })
if ($line.Count -ne 1) { throw "ELEVATOR-GATE-NO-VERDICT" }
$m = [regex]::Match($line[0], "checks=(\d+) failures=(\d+)")
if (-not $m.Success) { throw "ELEVATOR-GATE-NO-COUNTS" }
$checked = [int]$m.Groups[1].Value
$failed = [int]$m.Groups[2].Value
if ($exit -ne 0 -or $failed -ne 0) { throw "ELEVATOR-GATE-FAILED exit=$exit failed=$failed" }
"ELEVATOR-FAILCLOSED-CHECKS checked=$checked failed=[] nativeUnityExecution=False"
