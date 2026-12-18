#requires -Version 7.0
param([string]$GameRoot = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)))
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path -LiteralPath $GameRoot -PathType Container)) { throw "BLOCKED: missing GameRoot: $GameRoot" }
$game = (Resolve-Path -LiteralPath $GameRoot).Path
# Report missing installation metadata as unavailable, rather than a skipped check.
foreach ($reference in 'EtG_Data/Managed/Assembly-CSharp.dll','BepInEx/core/0Harmony.dll','BepInEx/core/Mono.Cecil.dll') {
    if (-not (Test-Path -LiteralPath (Join-Path $game $reference) -PathType Leaf)) { throw "BLOCKED: missing installed assembly $reference under $game" }
}
# An inherited BuildOnly override must never import a DLL from a sibling checkout.
if ($env:ETGM_PUBLICIZED_ASSEMBLY_CSHARP) {
    $override = Get-Item -LiteralPath $env:ETGM_PUBLICIZED_ASSEMBLY_CSHARP -ErrorAction SilentlyContinue
    if (!$override -or $override.PSIsContainer) { throw 'BLOCKED: publicized assembly override is missing.' }
    $allowedRoots = @($project, $game) | Where-Object {
        $relative = [IO.Path]::GetRelativePath($_, $override.FullName)
        -not [IO.Path]::IsPathRooted($relative) -and $relative -notmatch '^\.\.(?:[/\\]|$)'
    }
    if (!$allowedRoots) { throw 'BLOCKED: publicized assembly override is outside this checkout and GameRoot.' }
}
$pwsh = Join-Path $PSHOME 'pwsh.exe'
& $pwsh -NoProfile -NonInteractive -File (Join-Path $project 'build_and_run.ps1') -BuildOnly -BuildGameRoot $game
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Output "RUN check_harmony_contracts"
& $pwsh -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot 'check_harmony_contracts.ps1') `
    -ModDll (Join-Path $project 'build\EtgMultiplayerMod.dll') `
    -ManagedDir (Join-Path $game 'EtG_Data\Managed') `
    -BepInExCoreDir (Join-Path $game 'BepInEx\core')
if ($LASTEXITCODE -ne 0) { throw "Harmony contract verification failed (exit $LASTEXITCODE)" }

# These installed-artifact checks are not offline contracts. Keep their game/assembly inputs.
$suites = @('packet_range_2096','sewer_perf_latency_fix','boss_intro_native_il','boss_assembly_behavior')
$failed = @()
foreach ($suite in $suites) {
    $arguments = if ($suite -eq 'boss_assembly_behavior') { @('-GameDirectory', $game) } else { @('-GameRoot', $game) }
    $installedCheck = Join-Path $project "etg-test-lab/support/test_$suite.ps1"
    if (-not (Test-Path -LiteralPath $installedCheck -PathType Leaf)) { throw "Missing installed-artifact check: $installedCheck" }
    & $pwsh -NoProfile -NonInteractive -File $installedCheck @arguments
    if ($LASTEXITCODE -ne 0) { $failed += $suite }
}
if ($failed.Count) { throw "Failed installed-artifact checks: $($failed -join ', ')" }
# Installation-dependent checks remain outside the offline dispatcher. A blocked
# installation gate is not a pass; still collect independent Full evidence.
$gameDllRunner = Join-Path $project 'etg-test-lab/support/game-dll/run_game_dll_contracts.ps1'
if (-not (Test-Path -LiteralPath $gameDllRunner -PathType Leaf)) { throw "BLOCKED: missing game DLL gate $gameDllRunner" }
Write-Output "RUN game DLL contracts"
& $pwsh -NoProfile -NonInteractive -File $gameDllRunner -GameRoot $game
$gameDllExit = $LASTEXITCODE
if ($gameDllExit -eq 2) { [Console]::Error.WriteLine('BLOCKED: game DLL gate has unavailable inputs; see its item results.') }
elseif ($gameDllExit -ne 0) { [Console]::Error.WriteLine("FAIL: game DLL gate exited $gameDllExit; see its item results.") }

# These are runner IDs, not basenames. A namesake, skipped test, or previous
# run's JSON is not evidence that this checkout passed a historical build gate.
$requiredOffline = @(
    'offline/Session/test_forge_hammer_product.ps1'
    'offline/Networking/test_compat_beam_relay.ps1'
    'offline/World/test_boss_intro_selection.ps1'
    'offline/World/test_boss_assembly_doors.ps1'
    'offline/World/test_boss_boarding_ownership.ps1'
    'offline/Gameplay/test_past_scene_outcome.ps1'
    'offline/Gameplay/test_past_scene_send_states.ps1'
    'offline/World/test_floor5_past_perf_cache.ps1'
    'offline/World/test_environment_trap_index.ps1'
    'offline/Gameplay/test_state_frame_coalesce.ps1'
    'contracts/test_simple_packet_range.ps1'
    'contracts/test_version_badge.ps1'
)

function Assert-OfflineFullResults($Report, [string[]]$RequiredIds, [int]$ProcessExit) {
    function Test-JsonInt($Value, [int]$Expected) {
        return (($Value -is [long] -or $Value -is [int]) -and $Value -eq $Expected)
    }
    $errors = [Collections.Generic.List[string]]::new()
    if ($ProcessExit -ne 0) { $errors.Add("Full process exit $ProcessExit") }
    if ($Report.suite -isnot [string] -or $Report.suite -cne 'Full' -or !(Test-JsonInt $Report.schemaVersion 1) -or $Report.results -isnot [array]) {
        $errors.Add('Invalid Full report schema, suite or results')
    }
    if (!(Test-JsonInt $Report.exitCode 0)) {
        $errors.Add("Full report exit '$($Report.exitCode)'")
    }
    foreach ($id in $RequiredIds) {
        $matchesForId = @($Report.results | Where-Object { $_.id -is [string] -and $_.id -ceq $id })
        if ($matchesForId.Count -ne 1) { $errors.Add("${id}: expected exactly one actual result, got $($matchesForId.Count)"); continue }
        $row = $matchesForId[0]
        if ($row.status -isnot [string] -or $row.status -cne 'PASS' -or !(Test-JsonInt $row.exitCode 0)) {
            $errors.Add("${id}: status='$($row.status)', exit='$($row.exitCode)'")
        }
    }
    if ($errors.Count) { throw "Offline Full verification failed: $($errors -join '; ')" }
}

$reportName = 'build-verify-full-{0}.json' -f [Guid]::NewGuid().ToString('N')
$fullReportPath = Join-Path $project "etg-test-lab/runs/offline/$reportName"
if (Test-Path -LiteralPath $fullReportPath) { throw "Refusing existing Full report: $fullReportPath" }
$offlineRunner = Join-Path $project 'etg-test-lab/run_offline.ps1'
& $pwsh -NoProfile -NonInteractive -File $offlineRunner -Suite Full -JsonOut $reportName
$fullExit = $LASTEXITCODE
if (-not (Test-Path -LiteralPath $fullReportPath -PathType Leaf)) { throw "Full exited $fullExit without creating $fullReportPath" }
$fullReport = Get-Content -LiteralPath $fullReportPath -Raw | ConvertFrom-Json -ErrorAction Stop
Assert-OfflineFullResults $fullReport $requiredOffline $fullExit
Write-Output "Offline Full PASS: all $($requiredOffline.Count) historical gates passed; $fullReportPath"
if ($gameDllExit -ne 0) { exit $gameDllExit }
