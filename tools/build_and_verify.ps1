#requires -Version 7.0
param([string]$GameRoot = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)))
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = (Resolve-Path -LiteralPath $GameRoot).Path
$pwsh = Join-Path $PSHOME 'pwsh.exe'
& $pwsh -NoProfile -NonInteractive -File (Join-Path $project 'build_and_run.ps1') -BuildOnly -BuildGameRoot $game
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Output "RUN check_harmony_contracts"
& $pwsh -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot 'check_harmony_contracts.ps1') `
    -ModDll (Join-Path $project 'build\EtgMultiplayerMod.dll') `
    -ManagedDir (Join-Path $game 'EtG_Data\Managed') `
    -BepInExCoreDir (Join-Path $game 'BepInEx\core')
if ($LASTEXITCODE -ne 0) { throw "Harmony contract verification failed (exit $LASTEXITCODE)" }

$suites = @(
    'forge_hammer_product', 'compat_beam_relay', 'boss_intro_selection', 'boss_intro_native_il',
    'boss_assembly_behavior', 'boss_assembly_doors', 'boss_boarding_ownership', 'past_scene_outcome',
    'past_scene_send_states', 'floor5_past_perf_cache',
    'environment_trap_index', 'sewer_perf_latency_fix', 'state_frame_coalesce', 'simple_packet_range',
    'packet_range_2096', 'version_badge'
)
$failed = @()
foreach ($suite in $suites) {
    $arguments = @()
    if ($suite -in 'past_scene_outcome', 'past_scene_send_states') {
        $arguments = @('-OutputDirectory', (Join-Path $env:TEMP ("etgm-$suite-" + [guid]::NewGuid().ToString('N'))))
    }
    if ($suite -in 'packet_range_2096', 'sewer_perf_latency_fix', 'boss_intro_native_il') { $arguments += @('-GameRoot', $game) }
    if ($suite -in 'boss_assembly_behavior') { $arguments += @('-GameDirectory', $game) }
    Write-Output "RUN test_$suite"
    & $pwsh -NoProfile -NonInteractive -File (Join-Path $project "tests/test_$suite.ps1") @arguments
    if ($LASTEXITCODE -ne 0) { $failed += $suite }
}
Write-Output ("Core offline suites: {0}/{1} passed" -f ($suites.Count - $failed.Count), $suites.Count)
if ($failed.Count) { throw "Failed suites: $($failed -join ', ')" }
