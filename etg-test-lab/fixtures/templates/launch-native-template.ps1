#requires -Version 7.0
# Product-native launcher template (task-24).
# One GO = one window = one run. Copy this file per lane and change only the header values
# (Axis / WindowId / OutputDirectory / Candidate / ProjectileInstance / window lengths).
# The splat key set is checked against etg-test-lab/probes/run_real_play_probe.ps1 by
# etg-test-lab/support/check-launcher-binding.ps1; do not add keys that the runner does not declare.
#
# Usage:
#   pwsh -NoProfile -File etg-test-lab/fixtures/templates/launch-native-template.ps1 -Axis motion -WindowId <id> \
#        -OutputDirectory <absolute fresh path> -DryRun      # binding + 4 preflight checks only
#   pwsh -NoProfile -File etg-test-lab/fixtures/templates/launch-native-template.ps1 -Axis motion -WindowId <id> \
#        -OutputDirectory <absolute fresh path>              # real native window (prometheus only)
param(
    [Parameter(Mandatory = $true)][ValidateSet('motion', 'performance', 'full')][string]$Axis,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$WindowId = 'native-template-window',
    [string]$Candidate = 'G:/SteamLibrary/steamapps/common/Enter the Gungeon/multiplayer_mod/build/EtgMultiplayerMod.dll',
    [string]$ProjectileInstance = 'boss-presentation-killpillars',
    [ValidateRange(5, 240)][int]$ProjectileSeconds = 180,
    [ValidateRange(60, 1800)][int]$TimeoutSeconds = 1200,
    [ValidateSet('room', 'native')][string]$CameraView = 'room',
    [string]$BossPresentationCases = 'all',
    [ValidateRange(1, 5)][int]$BossPresentationRepeats = 1,
    [switch]$DryRun
)
$ErrorActionPreference = 'Stop'
if (-not [IO.Path]::IsPathRooted($OutputDirectory)) { throw 'OutputDirectory must be an absolute path.' }
$project = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$runner = Join-Path $project 'etg-test-lab\probes\run_real_play_probe.ps1'
$out = [IO.Path]::GetFullPath($OutputDirectory)
$observation = if ($Axis -eq 'performance') { 'Performance' } elseif ($Axis -eq 'motion') { 'Motion' } else { 'Performance' }
$teammate = if ($Axis -eq 'performance') { 'off' } else { 'default' }
$splat = @{
    LaunchGame = $true
    UserAuthorizedLive = $true
    SaveProtectionWaived = $true
    ProductPath = $Candidate
    OutputDirectory = $out
    ProjectileInstance = $ProjectileInstance
    ProjectileInstanceArena = $true
    ProjectileObservation = $observation
    ProjectileSeconds = $ProjectileSeconds
    TimeoutSeconds = $TimeoutSeconds
    ProbeProfile = $observation
    TeammateCapture = $teammate
    BossPresentationCases = $BossPresentationCases
    BossPresentationRepeats = $BossPresentationRepeats
    CameraView = $CameraView
}
if ($DryRun) {
    & (Join-Path $project 'etg-test-lab\support\check-launcher-binding.ps1') -Launcher $PSCommandPath -Runner $runner -OutputDirectory $out -Candidate $Candidate -DryRun
    exit $LASTEXITCODE
}
Write-Output ('LAUNCH native axis={0} window={1} project={2} out={3}' -f $Axis, $WindowId, $project, $out)
& $runner @splat
exit $LASTEXITCODE
