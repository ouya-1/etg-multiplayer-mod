#requires -Version 7.0
# -Cases accepts a comma-separated list or a PowerShell array. Never silently
# run the full suite instead of an unsupported subset. -ValidateOnly is pure.
[CmdletBinding()]
param(
    [string[]]$Cases = @('shop_insuff_shells','shop_buy_dedup','shop_key_buy','shop_flynt_keypay'),
    [ValidateSet('headless','desktop')][string]$Mode = 'headless',
    [ValidateRange(1,3600)][int]$TimeoutSec = 300,
    [ValidateRange(1,2147483647)][int]$Seed = 892748981,
    [string]$CandidateDll = '',
    [string]$OutDir = '',
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
$scenario = 'shop_sweep'
$allCases = @('shop_insuff_shells','shop_buy_dedup','shop_key_buy','shop_flynt_keypay')
$requested = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($entry in (($Cases -join ',').Split(','))) {
    $name = $entry.Trim()
    if ($name -cnotin $allCases -or -not $requested.Add($name)) { throw "Unknown or duplicate shop case: $name" }
}
$ordered = @($allCases | Where-Object { $requested.Contains($_) })
$csv = $ordered -join ','
$lab = Split-Path -Parent $PSScriptRoot
$repo = Split-Path -Parent $lab
$runs = Join-Path $lab 'runs'
function Assert-LocalLabPath([string]$p) {
    if ($p -notmatch '^[A-Za-z]:\\' -or $p.Substring(2).Contains(':') -or
        $p -match '(?i)\\(\.codex|userdata|remote|steamcloud)(\\|$)') { throw 'Forbidden lab path.' }
    for (; $p; $p = [IO.Path]::GetDirectoryName($p)) {
        if ((Test-Path -LiteralPath $p) -and ((Get-Item -Force -LiteralPath $p).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Lab paths cannot use links or reparse points.'
        }
    }
}
if (-not $OutDir) { $OutDir = Join-Path $runs ((Get-Date -Format yyyyMMdd_HHmmss_fff) + '_' + $scenario) }
$OutDir = [IO.Path]::GetFullPath($OutDir, $PWD.ProviderPath).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($OutDir) -ine $runs -or
    [IO.Path]::GetFileName($OutDir) -cnotmatch '^[A-Za-z0-9_-]{2,100}$') { throw 'Use a fresh direct child of etg-test-lab\runs.' }
Assert-LocalLabPath $OutDir
if (Test-Path -LiteralPath $OutDir) { throw 'OutDir already exists.' }
if (-not $CandidateDll) { $CandidateDll = Join-Path $repo 'build\EtgMultiplayerMod.dll' }
$CandidateDll = [IO.Path]::GetFullPath($CandidateDll,$PWD.ProviderPath)
if (-not $CandidateDll.StartsWith($repo + '\', [StringComparison]::OrdinalIgnoreCase) -or
    [IO.Path]::GetExtension($CandidateDll) -ine '.dll') { throw 'CandidateDll must be a DLL within the repository.' }
Assert-LocalLabPath $CandidateDll
if (-not (Test-Path -LiteralPath $CandidateDll -PathType Leaf)) { throw 'CandidateDll does not exist.' }

$launcher = Join-Path $lab 'run_e2e_duo.ps1'
$analyzer = Join-Path $PSScriptRoot ('analyze_' + $scenario + '.py')
$driver = Join-Path $lab 'runner\DriverPlugin.cs'
$probe = Join-Path $lab 'probes\RuntimeDiffProbe.cs'
foreach ($p in $launcher,$analyzer,$driver,$probe) { Assert-LocalLabPath $p }
$missing = [Collections.Generic.List[string]]::new()
$launcherText = [IO.File]::ReadAllText($launcher)
$q = [regex]::Escape("'" + $scenario + "'")
if ($launcherText -notmatch ('(?m)ValidateSet\([^\r\n]*' + $q)) { $missing.Add('launcher ValidateSet') }
if ($launcherText -notmatch ('(?m)\$Scenario\s+-in\s+@\([^)\r\n]*' + $q + '[^\r\n]*sweep-output\.txt')) {
    $missing.Add('launcher sweep-output ownership marker')
}
$driverText = [IO.File]::ReadAllText($driver)
if ($driverText -cnotmatch 'scenario\s*==\s*"shop_sweep"') { $missing.Add('Driver scenario dispatch') }
foreach ($token in @('shop_case_start','shop_case_end','shop_snapshot','shop_fixture_key') + $ordered) {
    if (-not $driverText.Contains('"' + $token + '"')) { $missing.Add("Driver $token") }
}
if ($ordered.Count -lt 4 -and $driverText -cnotmatch '(?:ETG_LAB_|Env\(")SHOP_CASES"') {
    $missing.Add('Driver only implements the fixed four-case suite (no ETG_LAB_SHOP_CASES)')
}
if (-not [IO.File]::ReadAllText($probe).Contains('"' + $scenario + '_probe_ready"')) { $missing.Add('Probe readiness event') }
if (-not (Test-Path -LiteralPath $analyzer -PathType Leaf)) { $missing.Add('analyzer') }
if ($ValidateOnly) {
    [ordered]@{scenario=$scenario; cases=$ordered; mode=$Mode; seed=$Seed; timeoutSec=$TimeoutSec; outDir=$OutDir
        candidateDll=$CandidateDll; integrated=($missing.Count -eq 0); missing=$missing} | ConvertTo-Json -Compress
    if ($missing.Count) { exit 2 }
    exit 0
}
if ($missing.Count) {
    Write-Warning ('YELLOW: no launch; integrate ' + ($missing -join ', ') + '.')
    exit 2
}
$python = Get-Command python -CommandType Application -ErrorAction Stop | Select-Object -First 1
$parameters = @{Scenario=$scenario; ShopCases=$csv; Mode=$Mode; Seed=$Seed; TimeoutSec=$TimeoutSec
    CandidateDll=$CandidateDll; OutDir=$OutDir; SkipCompare=$true}
$launchExit = 2
try {
    $global:LASTEXITCODE = 0
    & $launcher @parameters
    $launchExit = $LASTEXITCODE
} catch { Write-Warning ('Launcher: ' + $_.Exception.Message) }
Assert-LocalLabPath $OutDir
$manifest = Join-Path $OutDir 'run.json'
Assert-LocalLabPath $manifest
if (-not (Test-Path -LiteralPath $manifest -PathType Leaf)) {
    Write-Warning "YELLOW: no run manifest (launcher exit $launchExit)."
    exit 2
}
& $python.Source -I -S -B $analyzer --run-dir $OutDir --cases $csv --launcher-exit $launchExit
exit $LASTEXITCODE
