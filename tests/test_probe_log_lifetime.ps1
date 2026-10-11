$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path $PSScriptRoot -Parent
$run = Join-Path $root ('build/probe-log-lifetime-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
foreach ($name in @('RealPlayProbe.cs','RealPlayCombat.cs','RealPlayClock.cs','RealPlayFullRun.cs','ProbeLogLifetimeTests.cs','test_probe_log_lifetime.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $inputs
}
Get-ChildItem -LiteralPath $inputs -File | Get-FileHash | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'inputs.json') -Encoding utf8
$probe = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayProbe.cs'))
$combat = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayCombat.cs'))
$clock = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayClock.cs'))
$fullRun = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayFullRun.cs'))
$parts = foreach ($name in @('Log', 'CloseProbeLogs', 'CombatProtectionContext',
    'RefreshProbeClockOwner', 'ReleaseProbeClockOwner', 'StopProbeClock', 'ClearFullRunBarrelObservation')) {
    $source = if ($name -eq 'CombatProtectionContext') { $combat }
        elseif ($name -eq 'ClearFullRunBarrelObservation') { $fullRun }
        elseif ($name -like '*ProbeClock*') { $clock } else { $probe }
    $match = [regex]::Match($source, '(?ms)^    private (?:void|string) ' + $name + '\([^)]*\).*?^    \}')
    if (-not $match.Success) { throw "Method missing: $name" }
    $match.Value
}
$finish = [regex]::Match($probe, '(?ms)^    private void Finish\([^)]*\).*?^    \}').Value
if (-not ($finish -match '(?s)Log\(result\);.*CloseProbeLogs\(\);.*done.txt.*Application.Quit\(\)')) {
    throw 'Finish result/close/quit ordering changed'
}
if (-not $combat.Contains('throw new InvalidOperationException("Combat requires native damage enabled; " + CombatProtectionContext(player));')) {
    throw 'Strict damage failure no longer retains diagnostic context'
}
$source = "using System; using System.IO; using System.Globalization; using System.Reflection; public partial class RealPlayProbe {`n$($parts -join "`n")`n}"
function Run-Case([string]$Name, [string]$Text, [string]$Expected = '') {
    $cs = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($cs, $Text)
    $compile = @(& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /utf8output /langversion:5 "/out:$exe" $cs (Join-Path $inputs 'ProbeLogLifetimeTests.cs') 2>&1)
    $compile | Set-Content -LiteralPath (Join-Path $run "$Name-compile.log") -Encoding utf8
    if ($LASTEXITCODE) { throw "Compilation failed: $Name" }
    $log = @(& $exe 2>&1)
    $exit = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8
    if (-not ($log -match '^LOG-LIFETIME checks=')) { throw "Incomplete test: $Name" }
    if ($Expected) {
        if ($exit -eq 0 -or -not ($log -like "*$Expected*")) { throw "Mutation survived: $Name" }
    } elseif ($exit) { throw "Baseline failed: $log" }
}
Run-Case baseline $source
$mutants = @(
    @('late-null-reference','if (trace != null) trace.WriteLine', 'if (trace == null) throw new ObjectDisposedException("closed"); else trace.WriteLine', 'FAIL post-finish callback does not write'),
    @('references-retained','trace = null; frameTiming = null;', '', 'FAIL references detached before disposal callback'),
    @('frames-leaked','if (frames != null) frames.Dispose();', '', 'FAIL close is idempotent'),
    @('clock-not-released','StopProbeClock();', '{}', 'FAIL ordinary clock restored before disposal callback'),
    @('barrel-observation-not-released','ClearFullRunBarrelObservation();', '{}', 'FAIL barrel observation cleared before disposal callback'),
    @('barrel-world-retained','fullRunBarrelObservationData = null;', '{}', 'FAIL barrel observation cleared before disposal callback'),
    @('barrel-references-retained','fullRunObservedBarrels.Clear();', '{}', 'FAIL barrel observation cleared before disposal callback'),
    @('result-dropped','if (trace != null) trace.WriteLine', 'if (false) trace.WriteLine', 'FAIL active log retains result'),
    @('wrong-owner','Field<PlayerController>("recoveryProtectedPlayer") == player', 'Field<PlayerController>("recoveryProtectedPlayer") != null', 'FAIL other player is not protection owner'),
    @('missing-context-zero','"protectionContextUnavailable=" + error.GetType().Name + ":" + error.Message', '"downed=False"', 'FAIL missing diagnostic is unknown not unprotected')
)
foreach ($m in $mutants) {
    if (-not $source.Contains($m[1])) { throw "Mutation anchor missing: $($m[0])" }
    Run-Case $m[0] $source.Replace($m[1], $m[2]) $m[3]
    Write-Output "MUTATION-REJECTED $($m[0])"
}
@{passed=$true; mutations=$mutants.Count; nativeUnityExecution=$false
    experience='Offline logger/diagnostic regression; no gameplay FPS, network or stability samples.'} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Get-Content -LiteralPath (Join-Path $run 'baseline.log')
Write-Output "LOG-LIFETIME-EVIDENCE $run"
$global:LASTEXITCODE = 0
