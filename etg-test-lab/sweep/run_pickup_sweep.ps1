#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$Ids = '67,68,73,120,78',
    [ValidateSet('headless','desktop')][string]$Mode = 'headless',
    [ValidateRange(1,3600)][int]$TimeoutSec = 240,
    [ValidateRange(1,2147483647)][int]$Seed = 892748981,
    [string]$CandidateDll = '',
    [string]$OutDir = '',
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
$lab = Split-Path -Parent $PSScriptRoot
$runs = Join-Path $lab 'runs'
$parsed = [Collections.Generic.HashSet[int]]::new()
$ordered = @(foreach ($token in $Ids.Split(',')) {
    $token = $token.Trim()
    $id = 0
    if ($token -cnotmatch '^(0|[1-9][0-9]{0,9})$' -or -not [int]::TryParse($token, [ref]$id) -or -not $parsed.Add($id)) {
        throw "Invalid or duplicate PickupObjectId: $token"
    }
    $id
})
if ($ordered.Count -lt 1 -or $ordered.Count -gt 64) { throw 'Supply 1–64 distinct pickup IDs.' }
$csv = $ordered -join ','
if (-not $OutDir) { $OutDir = Join-Path $runs ((Get-Date -Format yyyyMMdd_HHmmss_fff) + '_pickup_sweep') }
$OutDir = [IO.Path]::GetFullPath($OutDir, $PWD.ProviderPath).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($OutDir) -ine $runs -or
    [IO.Path]::GetFileName($OutDir) -cnotmatch '^[A-Za-z0-9_-]{2,100}$' -or
    (Test-Path -LiteralPath $OutDir)) { throw 'Use a fresh direct child of etg-test-lab\runs.' }
if ($ValidateOnly) {
    [ordered]@{ scenario = 'pickup_sweep'; pickupIds = $ordered; mode = $Mode; seed = $Seed; timeoutSec = $TimeoutSec; outDir = $OutDir } |
        ConvertTo-Json -Compress
    return
}

$python = Get-Command python -CommandType Application -ErrorAction Stop | Select-Object -First 1
$launcher = Join-Path $lab 'run_e2e_duo.ps1'
$analyzer = Join-Path $PSScriptRoot 'analyze_pickup_sweep.py'
$parameters = @{ Scenario = 'pickup_sweep'; PickupIds = $csv; Mode = $Mode; Seed = $Seed;
    TimeoutSec = $TimeoutSec; OutDir = $OutDir; SkipCompare = $true }
if ($CandidateDll) { $parameters.CandidateDll = $CandidateDll }

$launchExit = 2
try {
    & $launcher @parameters
    $launchExit = $LASTEXITCODE
} catch {
    Write-Warning "Pickup launcher: $($_.Exception.Message)"
}
if (-not (Test-Path -LiteralPath $OutDir -PathType Container)) {
    Write-Warning "YELLOW: launcher produced no owned run directory (exit $launchExit)."
    exit 2
}
& $python.Source -I -S -B $analyzer --run-dir $OutDir --ids $csv --launcher-exit $launchExit
exit $LASTEXITCODE
