#requires -Version 7.0
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }

$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$srcDir = Join-Path $project 'src'
$rulesPath = Join-Path $srcDir 'EtgMultiplayerMinimapCoopRules.cs'
$minimapPath = Join-Path $srcDir 'EtgMultiplayerMinimap.cs'
$teleportPath = Join-Path $srcDir 'EtgMultiplayerMapTeleport.cs'
$roomsPath = Join-Path $srcDir 'EtgMultiplayerRooms.cs'
$masteryPath = Join-Path $srcDir 'EtgMultiplayerMasteryHiddenFloor.cs'
$fixturePath = Join-Path $PSScriptRoot 'MinimapCoopRulesTests.cs'

$minimapText = [IO.File]::ReadAllText($minimapPath)
$teleportText = [IO.File]::ReadAllText($teleportPath)
$roomsText = [IO.File]::ReadAllText($roomsPath)
$masteryText = [IO.File]::ReadAllText($masteryPath)

if ($teleportText -notmatch 'InstallMinimapCoopHooks\(harmony\)') { throw 'MISSING_MINIMAP_COOP_HOOK_INSTALL' }
foreach ($marker in @(
    'MinimapCameraBasePositionPostfix',
    'MinimapRevealCoopPrefix',
    'MinimapLateUpdatePartyFillPrefix',
    'ReleaseAbandonedBossIntroMinimap',
    'ShouldFallbackMinimapCameraBasePosition',
    'ResolveRevealIsCurrentRoom',
    'ShouldPaintPartyExploredObscuredRoom',
    'ShouldShowRemoteMinimapMarker',
    'ShouldTrackRemoteMinimapOnFloor')) {
    if ($minimapText -notmatch [regex]::Escape($marker)) { throw "MISSING_MINIMAP_WIRING_$marker" }
}
if ($roomsText -notmatch 'IsNetworkRoomSealedOrOccupied' -or $roomsText -notmatch 'Minimap\.Instance != null') {
    throw 'MISSING_ROOMS_MINIMAP_GUARD_OR_TELEPORT_CHECK'
}
if ($masteryText -notmatch 'IsRoomEligibleForTeammateTeleporter' -or $masteryText -notmatch 'IsNetworkRoomSealedOrOccupied') {
    throw 'MISSING_MASTERY_TELEPORTER_ELIGIBILITY_CALL'
}
Write-Output 'PASS minimap-coop-wiring-contracts'

$tempOut = Join-Path ([IO.Path]::GetTempPath()) ('etgm-minimap-coop-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempOut
try {
    $exePath = Join-Path $tempOut 'MinimapCoopRulesTests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $out = @(& $compiler /nologo /noconfig /utf8output /langversion:5 /debug- /target:exe "/out:$exePath" /reference:System.dll $rulesPath $fixturePath 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        $out | ForEach-Object { Write-Output $_ }
        throw 'MINIMAP_COOP_TEST_COMPILE_FAILED'
    }
    $run = @(& $exePath 2>&1 | ForEach-Object { "$_" })
    foreach ($line in $run) { Write-Output $line }
    if ($LASTEXITCODE -ne 0 -or -not ($run -match '^MINIMAP-COOP-RULES checks=\d+ failures=0$')) {
        throw 'MINIMAP_COOP_TESTS_FAILED'
    }
    Write-Output 'SUMMARY PASS'
} finally {
    if (Test-Path -LiteralPath $tempOut) { Remove-Item -LiteralPath $tempOut -Recurse -Force }
}
