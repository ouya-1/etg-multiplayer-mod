#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('headless','desktop')][string]$Mode='headless',
    [ValidateRange(1,3600)][int]$TimeoutSec=110,
    [ValidateRange(1,2147483647)][int]$Seed=892748981,
    [string]$CandidateDll='',
    [string[]]$Cases=@('deploy_hooks','lifecycle_revive','map_teleport_dwell','exit_foyer_cleanup'),
    [switch]$ValidateOnly
)
$ErrorActionPreference = 'Stop'
$scenario = 'refactor_live_verify'
$lab = Split-Path -Parent $PSScriptRoot
$repo = Split-Path -Parent $lab
$runs = Join-Path $lab 'runs'
$launcher = Join-Path $lab 'run_e2e_duo.ps1'
$analyzer = Join-Path $PSScriptRoot 'analyze_refactor_live_verify.py'
$driver = Join-Path $lab 'runner\DriverPlugin.cs'
$probe = Join-Path $lab 'probes\RuntimeDiffProbe.cs'
function Assert-LocalLabPath([string]$p) {
    if ($p -notmatch '^[A-Za-z]:\\' -or $p.Substring(2).Contains(':') -or
        $p -match '(?i)\\(\.codex|userdata|remote|steamcloud)(\\|$)') { throw 'Forbidden lab path.' }
    for (; $p; $p = [IO.Path]::GetDirectoryName($p)) {
        if ((Test-Path -LiteralPath $p) -and ((Get-Item -Force -LiteralPath $p).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Lab paths cannot use links or reparse points.'
        }
    }
}
$allowed = 'deploy_hooks','lifecycle_revive','map_teleport_dwell','exit_foyer_cleanup'
$selected = @((($Cases -join ',') -split ',').Trim())
if (!$selected.Count -or @($selected | Where-Object { $_ -cnotin $allowed }).Count -or
    @($selected | Select-Object -Unique).Count -ne $selected.Count) { throw 'Unknown, empty or duplicate -Cases entry.' }
$explicit = [bool]$CandidateDll
if (!$CandidateDll) { $CandidateDll = Join-Path $repo 'build\EtgMultiplayerMod.dll' }
$CandidateDll = [IO.Path]::GetFullPath($CandidateDll,$PWD.ProviderPath)
if (!$CandidateDll.StartsWith($repo + '\',[StringComparison]::OrdinalIgnoreCase) -or
    [IO.Path]::GetExtension($CandidateDll) -ine '.dll') { throw 'CandidateDll must be a DLL within the repository.' }
foreach ($p in $launcher,$driver,$probe,$analyzer,$CandidateDll,$runs) { Assert-LocalLabPath $p }
$candidateReady = Test-Path -LiteralPath $CandidateDll -PathType Leaf
if (!$candidateReady -and ($explicit -or !$ValidateOnly)) { throw 'CandidateDll does not exist.' }

# run_e2e_duo resolves its game root from the checkout. Never fall back to another installation.
$gameRoot = Split-Path -Parent $repo
$missingRuntime = @('EtG.exe','EtG_Data\Managed\Assembly-CSharp.dll','BepInEx\core\BepInEx.dll' |
    Where-Object { !(Test-Path -LiteralPath (Join-Path $gameRoot $_) -PathType Leaf) })
$launchText = [IO.File]::ReadAllText($launcher)
$driverText = [IO.File]::ReadAllText($driver)
$analysisText = [IO.File]::ReadAllText($analyzer)
$missing = [Collections.Generic.List[string]]::new()
if ($launchText -notmatch "(?m)ValidateSet\([^\r\n]*'$scenario'" -or
    $launchText -notmatch "(?m)'$scenario'[^\r\n]*sweep-output\.txt" -or
    !$launchText.Contains("['refactorCase']") -or !$launchText.Contains("['timeoutSec']")) { $missing.Add('launcher integration') }
if (!$driverText.Contains('scenario == "refactor_live_verify"') -or !$driverText.Contains('Env("REFACTOR_CASE")') -or
    ![IO.File]::ReadAllText($probe).Contains('"probe_awake"')) { $missing.Add('driver/probe integration') }
$stamp = Get-Date -Format yyyyMMdd_HHmmss_fff
$plan = foreach ($id in $selected) {
    if (!$driverText.Contains('"' + $id + '"') -or !$analysisText.Contains('"' + $id + '"')) { $missing.Add($id) }
    $out = Join-Path $runs ($stamp + '_' + $scenario + '_' + $id)
    Assert-LocalLabPath $out
    if (Test-Path -LiteralPath $out) { throw "Output already exists: $out" }
    [ordered]@{caseId=$id; outDir=$out}
}
if ($ValidateOnly) {
    [ordered]@{scenario=$scenario; mode=$Mode; seed=$Seed; timeoutSec=$TimeoutSec; cases=@($plan)
        candidateDll=$CandidateDll; candidateReady=$candidateReady; integrated=($missing.Count -eq 0)
        missing=$missing; gameRoot=$gameRoot; missingRuntime=$missingRuntime} | ConvertTo-Json -Depth 4 -Compress
    if ($missing.Count) { exit 2 }
    exit 0
}
if ($missing.Count -or $missingRuntime.Count) {
    Write-Warning "INVALID: no launch. Integration: $missing. Required under $gameRoot : $missingRuntime"
    exit 2
}
$python = Get-Command python -CommandType Application | Select-Object -First 1
$previous = $env:ETG_LAB_REFACTOR_CASE
$exitCode = 0
try {
    foreach ($item in $plan) {
        $env:ETG_LAB_REFACTOR_CASE = $item.caseId
        # A fresh process isolates each launcher's Add-Type assembly and ETG_LAB_* environment.
        $parameters = @('-Scenario',$scenario,'-Mode',$Mode,'-Seed',$Seed,'-TimeoutSec',$TimeoutSec,
            '-CandidateDll',$CandidateDll,'-OutDir',$item.outDir,'-SkipCompare')
        $launchExit = 2
        try {
            & (Join-Path $PSHOME 'pwsh.exe') -NoProfile -NonInteractive -File $launcher @parameters
            $launchExit = $LASTEXITCODE
        } catch { Write-Warning ('Launcher: ' + $_.Exception.Message) }
        Assert-LocalLabPath $item.outDir
        & $python.Source -I -S -B $analyzer --run-dir $item.outDir --case $item.caseId --launcher-exit $launchExit
        if ($LASTEXITCODE -eq 1) { $exitCode = 1 }
        elseif ($LASTEXITCODE -ne 0 -and $exitCode -eq 0) { $exitCode = 2 }
        if ($launchExit -ne 0) { break } # do not start another pair on an unclean run
    }
} finally { $env:ETG_LAB_REFACTOR_CASE = $previous }
exit $exitCode
