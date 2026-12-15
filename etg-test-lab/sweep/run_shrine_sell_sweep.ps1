#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('headless','desktop')][string]$Mode = 'headless',
    [ValidateRange(1,3600)][int]$TimeoutSec = 300,
    [ValidateRange(1,2147483647)][int]$Seed = 892748981,
    [string]$CandidateDll = '',
    [string]$OutDir = '',
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
$lab = Split-Path -Parent $PSScriptRoot
$runs = Join-Path $lab 'runs'
$scenario = 'shrine_sell_sweep'
if (-not $OutDir) { $OutDir = Join-Path $runs ((Get-Date -Format yyyyMMdd_HHmmss_fff) + '_' + $scenario) }
$OutDir = [IO.Path]::GetFullPath($OutDir, $PWD.ProviderPath).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($OutDir) -ine $runs -or
    [IO.Path]::GetFileName($OutDir) -cnotmatch '^[A-Za-z0-9_-]{2,100}$' -or
    (Test-Path -LiteralPath $OutDir)) { throw 'Use a fresh direct child of etg-test-lab\runs.' }
$launcher = Join-Path $lab 'run_e2e_duo.ps1'
$analyzer = Join-Path $PSScriptRoot 'analyze_shrine_sell_sweep.py'
$checks = @{
    $launcher = "'pickup_sweep','shrine_sell_sweep'"
    (Join-Path $lab 'runner/DriverPlugin.cs') = '"shrine_sell_sweep"','"shrine_result"','"sale_result"'
    (Join-Path $lab 'probes/RuntimeDiffProbe.cs') = '"shrine_sell_probe_ready"','"sale_packet"','"shrine_state"'
    $analyzer = 'shrine_sell_sweep_summary.json'
}
foreach ($file in $checks.Keys) {
    $source = [IO.File]::ReadAllText($file)
    foreach ($entry in $checks[$file]) {
        if (-not $source.Contains($entry)) { throw "Scenario not installed: missing $entry in $file" }
    }
}
if ($ValidateOnly) {
    [ordered]@{scenario=$scenario; mode=$Mode; seed=$Seed; timeoutSec=$TimeoutSec; outDir=$OutDir} | ConvertTo-Json -Compress
    return
}
$python = Get-Command python -CommandType Application -ErrorAction Stop | Select-Object -First 1
$parameters = @{Scenario=$scenario; Mode=$Mode; Seed=$Seed; TimeoutSec=$TimeoutSec; OutDir=$OutDir; SkipCompare=$true}
if ($CandidateDll) { $parameters.CandidateDll = $CandidateDll }
$launchExit = 2
try {
    & $launcher @parameters
    $launchExit = $LASTEXITCODE
} catch { Write-Warning "Shrine/SellPit launcher: $($_.Exception.Message)" }
# The launcher keeps sweep-output.txt in its private runtime, not in OutDir.
$manifest = Join-Path $OutDir 'run.json'
if (-not (Test-Path -LiteralPath $manifest -PathType Leaf)) {
    Write-Warning "YELLOW: launcher did not publish a run manifest (exit $launchExit)."
    exit 2
}
& $python.Source -I -S -B $analyzer --run-dir $OutDir --launcher-exit $launchExit
exit $LASTEXITCODE
