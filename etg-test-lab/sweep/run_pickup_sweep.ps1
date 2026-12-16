#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$Ids = '67,68,73,120,78,147,74',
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
# This is the launched Driver/analyzer contract, not the other_pickups catalog.
$supported = @(67,68,70,73,74,78,85,120,147,297,600,727)
$fixtureGaps = @{
    76 = 'Puzzle_EyePlaceholder: native giver, consumer and reachability unverified'
    173 = 'PileOfSouls: native Gun Soul death and owner-only recovery fixture required'
    392 = 'CellKey: enemy drop, rightful owner and NPC_JAIL fixture required'
    415 = 'RobotArm: native Forge giver and Ox task fixture required'
    416 = 'RobotBalloons: native carrier drop and Ox task fixture required'
    654 = 'FragileGunPiece: native source and task delivery fixture required'
}
$blocked = @(foreach ($id in $ordered) {
    if ($id -notin $supported) {
        [ordered]@{ pickupObjectId = $id; reason = if ($fixtureGaps.ContainsKey($id)) {
            $fixtureGaps[$id]
        } else { 'No supported native pickup fixture and analyzer contract' } }
    }
})
$csv = $ordered -join ','
if (-not $OutDir) { $OutDir = Join-Path $runs ((Get-Date -Format yyyyMMdd_HHmmss_fff) + '_pickup_sweep') }
$OutDir = [IO.Path]::GetFullPath($OutDir, $PWD.ProviderPath).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($OutDir) -ine $runs -or
    [IO.Path]::GetFileName($OutDir) -cnotmatch '^[A-Za-z0-9_-]{2,100}$' -or
    (Test-Path -LiteralPath $OutDir)) { throw 'Use a fresh direct child of etg-test-lab\runs.' }
if ($ValidateOnly) {
    [ordered]@{ scenario = 'pickup_sweep'; pickupIds = $ordered; mode = $Mode; seed = $Seed; timeoutSec = $TimeoutSec; outDir = $OutDir
        integrated = ($blocked.Count -eq 0); blocked = $blocked } | ConvertTo-Json -Compress -Depth 4
    if ($blocked.Count) { exit 2 }
    exit 0
}
if ($blocked.Count) {
    foreach ($entry in $blocked) {
        Write-Warning "YELLOW: no launch; pickup #$($entry.pickupObjectId): $($entry.reason)."
    }
    exit 2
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
