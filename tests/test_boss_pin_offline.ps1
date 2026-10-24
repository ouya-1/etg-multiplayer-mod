#Requires -Version 7.0
param([string]$Root = '.')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Root).Path
$game = [IO.Path]::GetFullPath((Join-Path $root '../../../../'))
if (-not (Test-Path -LiteralPath (Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'))) {
    $game = [IO.Path]::GetFullPath((Join-Path $root '..'))
}
$managed = Join-Path $game 'EtG_Data/Managed'
if (-not (Test-Path -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll'))) { throw 'Assembly-CSharp.dll missing; offline pin test needs the game assemblies.' }
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$out = Join-Path $root ('build/boss-pin-offline-' + $stamp)
$null = New-Item -ItemType Directory -Path $out
$checks = [Collections.Generic.List[object]]::new()
$failed = [Collections.Generic.List[string]]::new()
function Check([string]$Name, [bool]$Pass) {
    $checks.Add([ordered]@{name=$Name; pass=$Pass})
    if (-not $Pass) { $failed.Add($Name) }
}
$refs = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll','PlayMaker.dll',
    'UnityEngine.dll','UnityEngine.CoreModule.dll','UnityEngine.PhysicsModule.dll','UnityEngine.Physics2DModule.dll',
    'UnityEngine.AnimationModule.dll','UnityEngine.ScreenCaptureModule.dll','UnityEngine.JSONSerializeModule.dll',
    'UnityEngine.ParticleSystemModule.dll','UnityEngine.IMGUIModule.dll','UnityEngine.TextRenderingModule.dll') |
    ForEach-Object { '-r:' + (Join-Path $managed $_) }
$refs += ('-r:' + (Join-Path $game 'BepInEx/core/BepInEx.dll'))
$refs += ('-r:' + (Join-Path $game 'BepInEx/core/0Harmony.dll'))
$harness = Join-Path $out 'PinOfflineHarness.cs'
[IO.File]::WriteAllText($harness, @'
using System;
using Dungeonator;

public static class PinOfflineHarness
{
    public static int Main()
    {
        // Only Arm(null) is safe outside Unity: it returns before touching GameManager/ECalls.
        int writes = 0;
        RealPlayBossRoomEntry.Arm(null, ref writes);
        RealPlayBossRoomEntry.Clear();
        Console.WriteLine("nullArmWrites=" + writes);
        return writes == 0 ? 0 : 3;
    }
}
'@, [Text.UTF8Encoding]::new($false))
$exe = Join-Path $out 'PinOfflineHarness.exe'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @($harness, (Join-Path $root 'tests/RealPlayBossRoomEntry.cs'))
$compile = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5','-target:exe',('-out:' + $exe)) + $refs + $sources
& $csc @compile 2>&1 | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding UTF8
$compileExit = $LASTEXITCODE
Check ('compile-exit=' + $compileExit) ($compileExit -eq 0)
if ($compileExit -eq 0) {
    # Arm(null) returns before any Unity ECall. SelectBossRoom/AuditFloor need GameManager.Instance
    # and therefore cannot be executed outside the game; their failure codes are checked from the
    # source below instead of pretending a native run happened.
    Copy-Item -Path (Join-Path $managed '*.dll') -Destination $out -Force
    $run = & $exe 2>&1 | Out-String
    [IO.File]::WriteAllText((Join-Path $out 'run.log'), $run, [Text.UTF8Encoding]::new($false))
    Check 'null-arm-writes-zero' ($run.Contains('nullArmWrites=0'))
}
$shared = [IO.File]::ReadAllText((Join-Path $root 'tests/RealPlayBossPresentationFixture.cs'))
Check 'pin-resolve-failure-code' ($shared.Contains('INVALID(fixture:pin-resolve-failed)'))
Check 'pin-audit-failure-code' ($shared.Contains('INVALID(fixture:pin-audit-failed)'))
Check 'pin-arm-zero-guard' ($shared.Contains('BossFixturePinArmWrites <= 0'))
Check 'pin-audit-ran-guard' ($shared.Contains('BossFixturePinAuditRan'))
Check 'pin-native-floor-chain' ($shared.Contains('GetNextTileset') -and $shared.Contains('GetTargetLevelIndexFromSavedTileset'))
$gorgunReceipt = Join-Path $root 'tests/fixtures/boss-presentation-gorgun-room/evidence/native-template-01/wrapper-result.json'
if (Test-Path -LiteralPath $gorgunReceipt -PathType Leaf) {
    $old = Get-Content -LiteralPath $gorgunReceipt -Raw | ConvertFrom-Json
    Check 'gorgun-baseline-pin-false' ($old.receipts.A.roomEntry.transport.pinUsed -eq $false -and
        $old.receipts.A.roomEntry.transport.armWrites -eq 0 -and
        $old.receipts.A.roomEntry.transport.priorFloorSelectedBossRoomTouched -eq $false)
    Check 'gorgun-baseline-boundary-text' ($old.receipts.A.roomEntry.boundary -eq 'tests-only real dedicated boss room; native elevator; no pin; no src change; no deployment')
}
Check 'pin-false-receipt-expressions' ($shared.Contains('"pinUsed", BossFixturePinUsed, "armWrites", BossFixturePinArmWrites') -and
    $shared.Contains('"priorFloorSelectedBossRoomTouched", (BossFixturePinArmWrites > 0)'))
$result = [ordered]@{schema=1; status=$(if ($failed.Count) {'FAIL'} else {'PASS'}); checks=$checks.Count
    failures=@($failed); nativeExecution=$false; rows=$checks; output=$out}
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
$result | Select-Object status,checks,failures,nativeExecution | ConvertTo-Json -Depth 4
if ($failed.Count) { exit 1 }
