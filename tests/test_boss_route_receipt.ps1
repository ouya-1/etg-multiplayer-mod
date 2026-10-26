#Requires -Version 7.0
# Offline control for the route recorder's receipt serialization (tests-only, no game launch).
# ReceiptRows() is the only place routeSteps[] is written into the fixture receipt, and until
# issue 92 it had no offline coverage at all - which is why a defect that made every floor
# expectation unhittable stayed green on all 25 route-plan checks.
param([string]$Out = '')
$ErrorActionPreference = 'Stop'
# PSScriptRoot = tests/ -> the repository root is one level up
$repo = Split-Path -Parent $PSScriptRoot
if (-not $Out) { $Out = Join-Path $repo ('build/route-receipt-gate-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
New-Item -ItemType Directory -Force -Path $Out | Out-Null

$source = Join-Path $PSScriptRoot 'RealPlayBossRoutePlan.cs'
$fixtureSource = Join-Path $PSScriptRoot 'RealPlayBossPresentationFixture.cs'

# The floor mapping is the other half of the same contract: a tileset the recorder does not map
# returns 0, and 0 fails every route expectation while looking like a real reading. Assert the
# fixture maps the whole ValidTilesets enum rather than the first four floors only.
$fixtureText = [IO.File]::ReadAllText($fixtureSource)
$mapped = [regex]::Matches($fixtureText, 'ValidTilesets\.(\w+)\) return (\d+);')
$floorMap = @{}
foreach ($m in $mapped) { $floorMap[$m.Groups[1].Value] = [int]$m.Groups[2].Value }
$expectedFloors = [ordered]@{
    CASTLEGEON = 1; GUNGEON = 2; MINEGEON = 3; CATACOMBGEON = 4
    FORGEGEON = 5; HELLGEON = 6; SPACEGEON = 7; PHOBOSGEON = 8
}
$missingFloors = @()
foreach ($key in $expectedFloors.Keys) {
    if (-not $floorMap.ContainsKey($key) -or $floorMap[$key] -ne $expectedFloors[$key]) { $missingFloors += $key }
}
if ($missingFloors.Count -gt 0) {
    throw ('FLOOR-MAP-INCOMPLETE missing=' + ($missingFloors -join ','))
}
"FLOOR-MAP-CHECK mapped=$($floorMap.Count) required=$($expectedFloors.Count) missing=[]"
$text = [IO.File]::ReadAllText($source)

# The recorder reads Time.realtimeSinceStartup only; a stub keeps the real file under test verbatim.
$stub = @'
namespace UnityEngine
{
    public static class Time
    {
        public static float realtimeSinceStartup { get { return 12.5f; } }
    }
}
'@
[IO.File]::WriteAllText((Join-Path $Out 'UnityStub.cs'), $stub, [Text.UTF8Encoding]::new($false))

# Compile-visible surface: make the recorder's private list reachable for the harness without
# editing the product file - the harness drives Mark() then ReceiptRows(), which is the real path.
[IO.File]::WriteAllText((Join-Path $Out 'RouteReceiptTests.cs'), @'
using System;
using System.Collections.Generic;

public static class RouteReceiptTests
{
    private static int checks;
    private static int failures;
    private static string firstFailure = "";
    private static int negativeControls;
    private const int ExpectedNegativeControls = 3;

    private static void Check(bool ok, string label)
    {
        checks++;
        if (!ok) { failures++; if (firstFailure.Length == 0) firstFailure = label; }
    }
    private static void NegativeControl(bool ok, string label) { negativeControls++; Check(ok, label); }

    private static Dictionary<string, object> Row(List<Dictionary<string, object>> rows, int index)
    {
        for (int i = 0; i < rows.Count; i++)
            if (Convert.ToInt32(rows[i]["index"]) == index) return rows[i];
        return null;
    }

    public static int Main()
    {
        BossRoutePlan.Load("", "", 5, "465da2bb086a4a88a803f79fe3a27677");
        BossRoutePlan.Mark("A", 0, "elevator", 5, "FORGEGEON", "DraGunRoom01",
            "465da2bb086a4a88a803f79fe3a27677", "90C9BAC2", 0, false);
        BossRoutePlan.Mark("A", 1, "boss-door", 5, "FORGEGEON", "DraGunRoom01",
            "465da2bb086a4a88a803f79fe3a27677", "90C9BAC2", 0, true);
        List<Dictionary<string, object>> rows = BossRoutePlan.ReceiptRows("A");
        Check(rows.Count == 2, "two rows serialized");

        Dictionary<string, object> elevator = Row(rows, 0);
        Check(elevator != null, "elevator row present");
        // The defect: floor was only written when tileset was empty, so a real window that reached
        // floor 5 with a tileset produced a row with no `floor` key and MismatchCode compared 0 vs 5.
        Check(elevator != null && elevator.ContainsKey("floor"), "elevator row carries floor");
        Check(elevator != null && elevator.ContainsKey("tileset"), "elevator row carries tileset");
        Check(elevator != null && Convert.ToInt32(elevator["floor"]) == 5, "elevator floor value is 5");
        Check(elevator != null && (string)elevator["tileset"] == "FORGEGEON", "elevator tileset value");

        Dictionary<string, object> door = Row(rows, 1);
        Check(door != null && door.ContainsKey("floor") && Convert.ToInt32(door["floor"]) == 5, "boss-door floor value");
        Check(door != null && (bool)door["gather"], "boss-door gather flag");

        // negative control: a bare row (no tileset) must still carry floor
        BossRoutePlan.Mark("B", 0, "elevator", 3, "", "", "", "", 0, false);
        List<Dictionary<string, object>> bare = BossRoutePlan.ReceiptRows("B");
        Check(bare.Count == 1, "bare row serialized");
        Check(bare[0].ContainsKey("floor") && Convert.ToInt32(bare[0]["floor"]) == 3, "bare row floor value");
        NegativeControl(!bare[0].ContainsKey("tileset"), "bare row omits an empty tileset");
        NegativeControl(bare[0].ContainsKey("floor"), "bare row never loses floor");

        // negative control: the mismatch checker must reject a genuinely wrong floor
        BossRoutePlan.Mark("C", 0, "elevator", 2, "FORGEGEON", "", "", "", 0, false);
        string code = BossRoutePlan.MismatchCode("C");
        NegativeControl(code.IndexOf("floor-mismatch", StringComparison.Ordinal) >= 0,
            "a real floor mismatch is still reported: " + code);

        Console.WriteLine("ROUTE-RECEIPT-COUNTS negativeControls=" + negativeControls + "/" + ExpectedNegativeControls);
        Console.WriteLine("ROUTE-RECEIPT-SELFCHECK finished checks=" + checks + " failures=" + failures
            + (failures == 0 ? " failed=[]" : " failed=[" + firstFailure + "]"));
        Console.WriteLine("ROUTE-RECEIPT-MISMATCH code=" + code);
        return failures == 0 ? 0 : 1;
    }
}
'@, [Text.UTF8Encoding]::new($false))

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $Out 'RouteReceiptTests.exe'
& $csc -nologo -langversion:5 -codepage:65001 "-out:$exe" $source (Join-Path $Out 'UnityStub.cs') (Join-Path $Out 'RouteReceiptTests.cs') 2>&1 |
    Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8
if ($LASTEXITCODE -ne 0) {
    Get-Content -LiteralPath (Join-Path $Out 'compile.log') | Select-Object -Last 8
    throw 'ROUTE-RECEIPT-COMPILE-FAILED'
}
$output = & $exe
$exit = $LASTEXITCODE
$output | Tee-Object -FilePath (Join-Path $Out 'output.txt')
"ROUTE-RECEIPT-OUT=$Out"
$line = @($output | Where-Object { $_ -match '^ROUTE-RECEIPT-SELFCHECK finished' })
if ($line.Count -ne 1) { throw 'ROUTE-RECEIPT-NO-VERDICT' }
$m = [regex]::Match($line[0], 'checks=(\d+) failures=(\d+)')
$checks = [int]$m.Groups[1].Value
$failures = [int]$m.Groups[2].Value
$counts = @($output | Where-Object { $_ -match '^ROUTE-RECEIPT-COUNTS' })
$cm = [regex]::Match($counts[0], 'negativeControls=(\d+)/(\d+)')
if ($cm.Groups[1].Value -ne $cm.Groups[2].Value) { throw ("ROUTE-RECEIPT-CONTROL-DRIFT " + $counts[0]) }
if ($exit -ne 0 -or $failures -ne 0) { throw "ROUTE-RECEIPT-FAILED exit=$exit failures=$failures" }
"ROUTE-RECEIPT-GATE-CHECKS checked=$checks negativeControls=$($cm.Groups[1].Value)/$($cm.Groups[2].Value) failed=[] nativeUnityExecution=False"
exit 0
