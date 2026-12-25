#requires -Version 7.2
$ErrorActionPreference = 'Stop'
$runner = Join-Path $PSScriptRoot 'run_offline.ps1'
$beam = 'offline/Networking/test_compat_beam_relay.ps1'
$hazard = 'offline/Gameplay/test_t3_p3_w11_09.ps1'
foreach ($case in @(
    @('src/Presentation/EtgMultiplayerShadowPlayer.cs', $beam),
    @('src/Networking/EtgMultiplayerMovingHazardWire.cs', $hazard),
    @('src/Presentation/EtgMultiplayerPlayerMeshes.cs', $beam)
)) {
    $selected = @(& $runner -Suite Affected -ChangedPaths $case[0] -ListOnly)
    if ($case[1] -notin $selected -or 'contracts/test_input_index_self.ps1' -notin $selected) {
        throw "Missing consumer or Core: $($case[0]) => $($case[1])"
    }
    Write-Output "PASS $($case[0]) => $($case[1]) ($($selected.Count) selected)"
}
$exact = @(& $runner -Suite Affected -Domain Presentation -ListOnly)
if ($beam -in $exact -or $hazard -in $exact) { throw 'Explicit domain widened without a changed path' }
Write-Output 'PASS explicit Presentation excludes both cross-domain consumers'
