#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('headless','desktop')][string]$Mode = 'headless',
    [ValidateRange(1,3600)][int]$TimeoutSec = 300,
    [ValidateRange(1,2147483647)][int]$Seed = 892748981,
    [string]$CandidateDll = '',
    [string]$OutDir = '',
    [switch]$ValidateOnly,
    [switch]$Extra
)
$ErrorActionPreference = 'Stop'
$scenario = 'shrine_pair_sweep'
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
if (-not $driverText.Contains('"' + $scenario + '"')) { $missing.Add('Driver scenario dispatch') }
$extraCases = @('extra_ammo_client','extra_ammo_host','extra_dice_client','extra_dice_host','extra_blank_client','extra_blank_host')
if ($Extra -and (-not $driverText.Contains('Env("SHRINE_EXTRA")') -or
    -not $driverText.Contains('\"extra_terminal\"') -or
    @($extraCases | Where-Object { -not $driverText.Contains('"' + $_ + '"') }).Count -ne 0)) {
    $missing.Add('Driver Extra shrine cases and terminal evidence')
}
if ($Extra -and (-not $driverText.Contains('"shrine_fixture_preflight"') -or
    -not $driverText.Contains('"shrine_blank_outcome"'))) {
    $missing.Add('Driver Blank bilateral footprint/result evidence')
}
if (-not [IO.File]::ReadAllText($probe).Contains('"' + $scenario + '_probe_ready"')) { $missing.Add('Probe readiness event') }
if (-not (Test-Path -LiteralPath $analyzer -PathType Leaf)) { $missing.Add('analyzer') }
elseif ($Extra -and -not [IO.File]::ReadAllText($analyzer).Contains('--extra')) { $missing.Add('analyzer Extra mode') }
if ($ValidateOnly) {
    $plan = [ordered]@{scenario=$scenario; mode=$Mode; seed=$Seed; timeoutSec=$TimeoutSec; outDir=$OutDir
        candidateDll=$CandidateDll; integrated=($missing.Count -eq 0); missing=$missing}
    if ($Extra) { $plan['cases'] = @('yv_case','glass_case') + $extraCases }
    $plan | ConvertTo-Json -Compress
    if ($missing.Count) { exit 2 }
    exit 0
}
if ($missing.Count) {
    Write-Warning ('YELLOW: no launch; integrate ' + ($missing -join ', ') + '.')
    exit 2
}
$python = Get-Command python -CommandType Application -ErrorAction Stop | Select-Object -First 1
$parameters = @{Scenario=$scenario; Mode=$Mode; Seed=$Seed; TimeoutSec=$TimeoutSec
    CandidateDll=$CandidateDll; OutDir=$OutDir; SkipCompare=$true}
$launchExit = 2
$previousExtra = $env:ETG_LAB_SHRINE_EXTRA
try {
    # Both game roles inherit this; an ambient flag must not change the default cases.
    $env:ETG_LAB_SHRINE_EXTRA = if ($Extra) { '1' } else { '0' }
    $global:LASTEXITCODE = 0
    & $launcher @parameters
    $launchExit = $LASTEXITCODE
} catch { Write-Warning ('Launcher: ' + $_.Exception.Message) }
finally {
    if ($null -eq $previousExtra) { Remove-Item Env:ETG_LAB_SHRINE_EXTRA -ErrorAction SilentlyContinue }
    else { $env:ETG_LAB_SHRINE_EXTRA = $previousExtra }
}
Assert-LocalLabPath $OutDir
$manifest = Join-Path $OutDir 'run.json'
Assert-LocalLabPath $manifest
if (-not (Test-Path -LiteralPath $manifest -PathType Leaf)) {
    Write-Warning "YELLOW: no run manifest (launcher exit $launchExit)."
    exit 2
}
$analyzerArgs = @('--run-dir', $OutDir, '--launcher-exit', $launchExit)
if ($Extra) { $analyzerArgs += '--extra' }
& $python.Source -I -S -B $analyzer @analyzerArgs
exit $LASTEXITCODE
