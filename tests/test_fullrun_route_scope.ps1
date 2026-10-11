param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build/fullrun-route-scope-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$manifest = foreach ($name in @('RealPlayCombat.cs','RealPlayFullRun.cs','run_real_play_probe.ps1','test_fullrun_route_scope.ps1')) {
    $source = Join-Path $PSScriptRoot $name
    Copy-Item -LiteralPath $source -Destination $inputs
    [pscustomobject]@{ source=$source; sha256=(Get-FileHash -LiteralPath (Join-Path $inputs $name)).Hash }
}
$combat = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayCombat.cs'))
$fullrun = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayFullRun.cs'))
$launcher = [IO.File]::ReadAllText((Join-Path $inputs 'run_real_play_probe.ps1'))
$call = [regex]::Matches($combat, 'if \(([^\r\n]+)\)\s+yield return RunFullRunFireplace\(floor\);')
$finish = [regex]::Matches($combat, 'bool fireplacePassed = ([^\r\n;]+);')
$entry = [regex]::Match($fullrun, '(?s)private IEnumerator RunFullRunFireplaceObserved\(int floor\)\s*\{.*?if \(([^\r\n]+)\) yield break;')
if ($call.Count -ne 1 -or $finish.Count -ne 1 -or -not $entry.Success) { throw 'Route extraction mismatch' }
if ([regex]::Matches($combat, 'RunFullRunFireplace\(').Count -ne 1) { throw 'Unaccounted fireplace entry' }
foreach ($file in (Get-ChildItem -LiteralPath $PSScriptRoot -Filter 'RealPlay*.cs' -File)) {
    $body = [IO.File]::ReadAllText($file.FullName)
    $calls = [regex]::Matches($body, '\bRunFullRunWaterFixture\s*\(').Count
    $allowed = if ($file.Name -eq 'RealPlayWaterFixture.cs') { 1 } else { 0 }
    if ($calls -ne $allowed) { throw "Retired water fixture still reachable: $($file.Name)" }
}
if ($launcher.Contains("'-etgm-real-water-fixture'")) { throw 'Launcher still passes retired switch' }
$errors = $null
$null = [Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $inputs 'run_real_play_probe.ps1'), [ref]$null, [ref]$errors)
if ($errors.Count -gt 0) { throw 'Launcher parse failed' }
try {
    & (Join-Path $inputs 'run_real_play_probe.ps1') -WaterFixture
    throw 'Retired switch was accepted'
} catch {
    if ($_.Exception.Message -cne 'WaterFixture is retired after user acceptance; omit this switch.') { throw }
}
# Compile the actual call-site predicates; no barrel or Unity operation is exercised.
$source = @"
using System;
static class RouteScope {
    static int calls;
    static bool FinishFullRunFireplace(out bool complete) { calls++; complete = false; return false; }
    static void Require(bool value, string label) { if (!value) throw new Exception(label); }
    static int Main() {
        int checks = 0;
        foreach (bool FullRunMode in new [] { false, true })
        foreach (string FullRunRouteName in new [] { "Mainline", "Abbey" })
        foreach (int floor in new [] { 1, 2, 5, 7 }) {
            bool expected = FullRunMode && FullRunRouteName == "Abbey" && floor == 1;
            Require(($($call[0].Groups[1].Value)) == expected, "call route"); checks++;
            Require(!($($entry.Groups[1].Value)) == expected, "entry route"); checks++;
            bool fireplaceComplete = false;
            calls = 0;
            bool passed = $($finish[0].Groups[1].Value);
            bool required = FullRunMode && FullRunRouteName == "Abbey";
            Require(calls == (required ? 1 : 0), "finalizer scope"); checks++;
            Require(passed == !required, "Abbey failure must remain failure"); checks++;
        }
        Console.WriteLine("PASS " + checks + " route predicate checks; no water operations");
        return 0;
    }
}
"@
$file = Join-Path $run 'RouteScope.cs'
$exe = Join-Path $run 'RouteScope.exe'
[IO.File]::WriteAllText($file, $source)
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$exe" $file
if ($LASTEXITCODE -ne 0) { throw "Route scope compilation failed: $run" }
$result = @(& $exe)
if ($LASTEXITCODE -ne 0) { throw "Route scope regression failed: $run" }
$result | Set-Content -LiteralPath (Join-Path $run 'checks.log')
@($manifest) | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'input-manifest.json')
[ordered]@{ passed=$true; nativeUnityExecution=$false; waterOperations=0; predicateChecks=64;
    launcherRejectsRetiredSwitch=$true; controlledFixtureHasNoCallers=$true } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'summary.json')
$result
Write-Output "ARTIFACTS $run"
