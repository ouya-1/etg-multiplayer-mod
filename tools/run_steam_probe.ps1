param(
    [int]$WaitSeconds = 120,
    [string]$OutputDirectory = ''
)
# R13 (plan 16.1/16.4): run the *single-account* Steam control-plane probe and print the readings.
#
# It launches the real game with `-etgm-steam-probe`; the mod then creates a FriendsOnly lobby,
# publishes its metadata, reads it back, opens a self P2P session, tries one oversize send and one
# join of a non-existent lobby, leaves, and writes `steam-probe.tsv` into the recovery directory.
#
# What this closes: the plugin is really reached by the game's `SteamAPI.RunCallbacks()` (the
# capability table says that must be measured, not assumed), lobby create/metadata/joinable/owner,
# the 1200B send limit with a named error instead of truncation, and the failed-join path.
# What it does NOT close: two-account/remote-NAT connectivity and relay (`m_bUsingRelay`) results.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../etg-test-lab/probes/ProbeRunRules.ps1')
Assert-ProbeNativeStorageLaunch -LaunchRequested $true
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$probe = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon\..\..\..\Roaming'
$recovery = Join-Path $game 'BepInEx\config\EtgMultiplayerRecovery'
$evidence = Join-Path $recovery 'steam-probe.tsv'
if ($OutputDirectory) {
    $out = [IO.Path]::GetFullPath($OutputDirectory)
    $null = New-Item -ItemType Directory -Path $out -Force
} else {
    $out = Join-Path $project ('build\next-round\steam-probe-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
    $null = New-Item -ItemType Directory -Path $out
}
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Close existing game instances first.' }
if (Test-Path -LiteralPath $evidence) { Remove-Item -LiteralPath $evidence -Force }
Start-Process -FilePath (Join-Path $game 'EtG.exe') -WorkingDirectory $game `
    -ArgumentList '-windowed', '-etgm-window', '960x540', '-etgm-pos', '100,100', '-etgm-steam-probe'
$deadline = (Get-Date).AddSeconds($WaitSeconds)
while ((Get-Date) -lt $deadline -and -not (Test-Path -LiteralPath $evidence)) { Start-Sleep -Seconds 2 }
if (-not (Test-Path -LiteralPath $evidence)) {
    Get-Process -Name EtG -ErrorAction SilentlyContinue | Stop-Process -Force
    throw "Steam probe produced no evidence within $WaitSeconds seconds; inspect the newest $game\BepInEx\plugins\etgm_logs\etgm_pid*.log"
}
Copy-Item -LiteralPath $evidence -Destination (Join-Path $out 'steam-probe.tsv') -Force
$newestLog = Get-ChildItem -LiteralPath (Join-Path $game 'BepInEx\plugins\etgm_logs') -Filter 'etgm_pid*.log' |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if ($newestLog) { Copy-Item -LiteralPath $newestLog.FullName -Destination (Join-Path $out 'player.log') -Force }
Get-Process -Name EtG -ErrorAction SilentlyContinue | Stop-Process -Force
Write-Output ('STEAM-PROBE-EVIDENCE ' + (Join-Path $out 'steam-probe.tsv'))
Get-Content -LiteralPath (Join-Path $out 'steam-probe.tsv') | ForEach-Object { Write-Output ('  ' + $_) }
