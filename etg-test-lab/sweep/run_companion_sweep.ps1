#requires -Version 7.0
# Accept CSV or a PowerShell array. Preserve the order used by DriverPlugin.
[CmdletBinding()]
param(
    [string[]]$Cases = @('simple_turtle','portable_turret','gatling_gull','payday'),
    [ValidateRange(1,3600)][int]$TimeoutSec = 300,
    [ValidateSet('headless','desktop')][string]$Mode = 'headless',
    [ValidateRange(1,2147483647)][int]$Seed = 892748981,
    [string]$CandidateDll = '',
    [string]$OutDir = '',
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
$scenario = 'companion_sweep'
$lab = Split-Path -Parent $PSScriptRoot
$repo = Split-Path -Parent $lab
$runs = Join-Path $lab 'runs'
$launcher = Join-Path $lab 'run_e2e_duo.ps1'
$analyzer = Join-Path $PSScriptRoot 'analyze_companion_sweep.py'
$driver = Join-Path $lab 'runner\DriverPlugin.cs'

function Assert-LabPath([string]$path) {
    if ($path -notmatch '^[A-Za-z]:\\' -or $path.Substring(2).Contains(':') -or
        $path -match '\\(\.codex|userdata|remote|steamcloud)(\\|$)') { throw 'Forbidden lab path.' }
    for ($p = $path; $p; $p = [IO.Path]::GetDirectoryName($p)) {
        $info = [IO.FileInfo]::new($p)
        if ($info.Attributes -ne -1 -and ($info.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse point not permitted: $p"
        }
    }
}

try {
    $ordered = @(($Cases -join ',').Split(',') | ForEach-Object { $_.Trim() })
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($name in $ordered) {
        if ($name -cnotin @('simple_turtle','portable_turret','gatling_gull','payday') -or -not $seen.Add($name)) {
            throw "Unknown or duplicate companion case: $name"
        }
    }
    $csv = $ordered -join ','
    if (-not $OutDir) { $OutDir = Join-Path $runs ((Get-Date -Format yyyyMMdd_HHmmss_fff) + '_' + $scenario) }
    $OutDir = [IO.Path]::GetFullPath($OutDir,$PWD.ProviderPath).TrimEnd('\')
    if ([IO.Path]::GetDirectoryName($OutDir) -ine $runs -or
        [IO.Path]::GetFileName($OutDir) -cnotmatch '\A[A-Za-z0-9_-]{2,100}\z' -or
        [IO.Path]::GetFileName($OutDir) -match '^(CON|PRN|AUX|NUL|COM\d|LPT\d)$') {
        throw 'Use a fresh direct child of etg-test-lab\runs.'
    }
    Assert-LabPath $OutDir
    if (Test-Path -LiteralPath $OutDir) { throw 'OutDir already exists.' }
    if (-not $CandidateDll) { $CandidateDll = Join-Path $repo 'build\EtgMultiplayerMod.dll' }
    $CandidateDll = [IO.Path]::GetFullPath($CandidateDll,$PWD.ProviderPath)
    if (-not $CandidateDll.StartsWith($repo + '\',[StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetExtension($CandidateDll) -ine '.dll') { throw 'Use a DLL within this repository.' }
    foreach ($p in $CandidateDll,$launcher,$analyzer,$driver,(Join-Path $lab 'probes\RuntimeDiffProbe.cs')) {
        Assert-LabPath $p
        if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { throw "Missing input: $p" }
    }
    $driverText = [IO.File]::ReadAllText($driver)
    if (-not $driverText.Contains('Env("COMPANION_CASES")') -or
        -not $driverText.Contains('scenario == "companion_sweep"') -or
        -not (Get-Command $launcher).Parameters.ContainsKey('CompanionCases')) {
        throw 'Companion selection not integrated. Refusing to launch.'
    }
    $python = Get-Command python -CommandType Application | Select-Object -First 1
    if ($ValidateOnly) {
        [ordered]@{scenario=$scenario; cases=$ordered; mode=$Mode; seed=$Seed; timeoutSec=$TimeoutSec
            outDir=$OutDir; candidateDll=$CandidateDll} | ConvertTo-Json -Compress
        exit 0
    }
} catch {
    Write-Warning "YELLOW: no launch: $($_.Exception.Message)"
    exit 2
}

$params = @{Scenario=$scenario; CompanionCases=$csv; TimeoutSec=$TimeoutSec; Mode=$Mode; Seed=$Seed
    OutDir=$OutDir; CandidateDll=$CandidateDll; SkipCompare=$true}
try {
    & $launcher @params
    $launchExit = $LASTEXITCODE
    Assert-LabPath $OutDir
    if (-not (Test-Path -LiteralPath $OutDir -PathType Container)) { throw 'No run directory.' }
    & $python.Source -I -S -B $analyzer --run-dir $OutDir --cases $csv --launcher-exit $launchExit
    exit $LASTEXITCODE
} catch {
    Write-Warning "YELLOW: $($_.Exception.Message)"
    exit 2
}
