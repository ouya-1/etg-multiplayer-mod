#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('headless','desktop')][string]$Mode = 'headless',
    [ValidateRange(1,3600)][int]$TimeoutSec = 300,
    [ValidateRange(1,2147483647)][int]$Seed = 892748981,
    [string]$CandidateDll = '',
    [string]$OutDir = '',
    [switch]$ValidateOnly,
    [switch]$MimicWood,
    [switch]$RequireReconnect,
    # Only Wood can run. Other names identify fixture gaps during preflight.
    [ValidateSet('wood','black','green','rat','silver','red','pedestal')][string]$MimicVariant = ''
)
$ErrorActionPreference = 'Stop'
$scenario = 'chest_key_sweep'
if ($MimicWood -and $MimicVariant) { throw 'Use either -MimicWood or -MimicVariant, not both.' }
$isWood = $MimicWood -or $MimicVariant -eq 'wood'
if ($isWood -and $RequireReconnect) { throw 'Wood retires the source; reconnect applies only to the ordinary C case.' }
if ($MimicVariant -and -not $isWood) {
    $variant = $MimicVariant.ToLowerInvariant()
    $reason = switch ($variant) {
        'rat' { 'Native rat chest origin and lock/payment rule are not bound by this Driver.' }
        'pedestal' { 'RewardPedestal requires a separate native source and retirement fixture.' }
        default { 'No native chest prefab-to-Mimic binding for this variant in the Driver.' }
    }
    if ($ValidateOnly) {
        [ordered]@{scenario=$scenario; mimicVariant=$variant; integrated=$false; missing=@($reason)} |
            ConvertTo-Json -Compress
    } else { Write-Warning "YELLOW: no launch; $variant Mimic: $reason" }
    exit 2
}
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
$analyzer = Join-Path $PSScriptRoot ('analyze_' + $scenario + '.py')
$driver = Join-Path $lab 'runner\DriverPlugin.cs'
$probe = Join-Path $lab 'probes\RuntimeDiffProbe.cs'
$visual = Join-Path $lab 'probes\ChestVolleyProbe.cs'
foreach ($p in $launcher,$analyzer,$driver,$probe,$visual) { Assert-LocalLabPath $p }
$missing = [Collections.Generic.List[string]]::new()
if (-not $candidateAvailable) { $missing.Add('worktree candidate DLL') }
$launcherText = [IO.File]::ReadAllText($launcher)
$q = [regex]::Escape("'" + $scenario + "'")
if ($launcherText -notmatch ('(?m)ValidateSet\([^\r\n]*' + $q)) { $missing.Add('launcher ValidateSet') }
if ($launcherText -notmatch ('(?m)\$Scenario\s+-in\s+@\([^)\r\n]*' + $q + '[^\r\n]*sweep-output\.txt')) {
    $missing.Add('launcher sweep-output ownership marker')
}
$driverText = [IO.File]::ReadAllText($driver)
if (-not $driverText.Contains('"' + $scenario + '"')) { $missing.Add('Driver scenario dispatch') }
if ($isWood -and (-not $driverText.Contains('Env("CHEST_MIMIC_WOOD")') -or
    -not $driverText.Contains('"chest_mimic_terminal"') -or -not $driverText.Contains('"chest_mimic_retired"'))) {
    $missing.Add('Driver Wood Mimic conversion and retirement')
}
if (-not [IO.File]::ReadAllText($probe).Contains('"' + $scenario + '_probe_ready"')) { $missing.Add('Probe readiness event') }
if (-not (Test-Path -LiteralPath $visual -PathType Leaf) -or
    -not [IO.File]::ReadAllText($probe).Contains('InstallChestVolleyProbe(labScenario)') -or
    -not [IO.File]::ReadAllText($visual).Contains('"chest_visual_ready"') -or
    -not $launcherText.Contains('Compile-ModPlugin $probeSources')) { $missing.Add('multi-source chest visual probe') }
if (-not (Test-Path -LiteralPath $analyzer -PathType Leaf)) { $missing.Add('analyzer') }
elseif ($isWood -and -not [IO.File]::ReadAllText($analyzer).Contains('--mimic-wood')) { $missing.Add('analyzer Wood Mimic mode') }
if ($ValidateOnly) {
    $plan = [ordered]@{scenario=$scenario; mode=$Mode; seed=$Seed; timeoutSec=$TimeoutSec; outDir=$OutDir
        requireReconnect=[bool]$RequireReconnect; minScaledAndWallMs=3000
        candidateDll=$CandidateDll; integrated=($missing.Count -eq 0); missing=$missing}
    if ($isWood) { $plan['caseId'] = 'chest_mimic_wood_case' }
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
$previousMimicWood = $env:ETG_LAB_CHEST_MIMIC_WOOD
try {
    # Both child processes inherit this value. Never let an ambient flag change the default C case.
    $env:ETG_LAB_CHEST_MIMIC_WOOD = if ($isWood) { '1' } else { '0' }
    $global:LASTEXITCODE = 0
    & $launcher @parameters
    $launchExit = $LASTEXITCODE
} catch { Write-Warning ('Launcher: ' + $_.Exception.Message) }
finally { $env:ETG_LAB_CHEST_MIMIC_WOOD = $previousMimicWood }
Assert-LocalLabPath $OutDir
$manifest = Join-Path $OutDir 'run.json'
Assert-LocalLabPath $manifest
if (-not (Test-Path -LiteralPath $manifest -PathType Leaf)) {
    Write-Warning "YELLOW: no run manifest (launcher exit $launchExit)."
    exit 2
}
$analyzerArgs = @('--run-dir', $OutDir, '--launcher-exit', $launchExit)
if ($isWood) { $analyzerArgs += '--mimic-wood' }
if ($RequireReconnect) { $analyzerArgs += '--require-reconnect' }
& $python.Source -I -S -B $analyzer @analyzerArgs
exit $LASTEXITCODE
