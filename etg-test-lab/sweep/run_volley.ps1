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
$scenario = 'volley'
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
$candidateAvailable = Test-Path -LiteralPath $CandidateDll -PathType Leaf
if (-not $candidateAvailable -and -not $ValidateOnly) { throw 'CandidateDll does not exist.' }

$launcher = Join-Path $lab 'run_e2e_duo.ps1'
$analyzer = Join-Path $PSScriptRoot 'volley_gate.py'
$required = [ordered]@{
    'run_e2e_duo.ps1' = @("'volley'",'Compile-ModPlugin $driverSources','Compile-ModPlugin $probeSources')
    'runner\DriverPlugin.cs' = @('RunVolley(mod, player)')
    'probes\RuntimeDiffProbe.cs' = @('InstallChestVolleyProbe(labScenario)')
    'runner\ChestVolleyDriver.cs' = @('partial void RunVolley(', '"volley_fire"')
    'probes\ChestVolleyProbe.cs' = @('partial void InstallChestVolleyProbe(', '"volley_probe_ready"')
    'sweep\volley_gate.py' = @('--run-dir', '--launcher-exit')
}
$missing = [Collections.Generic.List[string]]::new()
if (-not $candidateAvailable) { $missing.Add('worktree candidate DLL') }
foreach ($name in $required.Keys) {
    $path = Join-Path $lab $name
    Assert-LocalLabPath $path
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { $missing.Add($name); continue }
    $source = [IO.File]::ReadAllText($path)
    foreach ($token in $required[$name]) {
        if (-not $source.Contains($token)) { $missing.Add("$name missing $token") }
    }
}
if ($ValidateOnly) {
    [ordered]@{scenario=$scenario; mode=$Mode; seed=$Seed; candidateDll=$CandidateDll; timeoutSec=$TimeoutSec
        outDir=$OutDir; triggers=12; gun=38; passives=@(287,241); integrated=($missing.Count -eq 0); missing=$missing} |
        ConvertTo-Json -Compress
    if ($missing.Count) { exit 3 }
    exit 0
}
if ($missing.Count) { Write-Warning ('INVALID: missing ' + ($missing -join '; ')); exit 3 }
$python = Get-Command python -CommandType Application -ErrorAction Stop | Select-Object -First 1
$launchExit = 3
try {
    $global:LASTEXITCODE = 0
    & $launcher -Scenario volley -SkipCompare -Mode $Mode -Seed $Seed -TimeoutSec $TimeoutSec -CandidateDll $CandidateDll -OutDir $OutDir
    $launchExit = $LASTEXITCODE
} catch { Write-Warning ('Launcher: ' + $_.Exception.Message) }
Assert-LocalLabPath $OutDir
$manifest = Join-Path $OutDir 'run.json'
Assert-LocalLabPath $manifest
if (-not (Test-Path -LiteralPath $manifest -PathType Leaf)) {
    Write-Warning "INVALID: no run manifest (launcher exit $launchExit)."
    exit 3
}
& $python.Source -I -S -B $analyzer --run-dir $OutDir --launcher-exit $launchExit
exit $LASTEXITCODE
