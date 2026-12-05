#requires -Version 7.0
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }

$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$srcDir = Join-Path $project 'src'
$rulesPath = Join-Path $srcDir 'EtgMultiplayerNpcCoopRules.cs'
$fixesPath = Join-Path $srcDir 'EtgMultiplayerNpcCoopFixes.cs'
$modPath = Join-Path $srcDir 'EtgMultiplayerMod.cs'
$roomsPath = Join-Path $srcDir 'EtgMultiplayerRooms.cs'
$gunslingPath = Join-Path $srcDir 'EtgMultiplayerNpcGunslingChallenge.cs'
$fixturePath = Join-Path $PSScriptRoot 'NpcCoopRulesTests.cs'

$modText = [IO.File]::ReadAllText($modPath)
if ($modText.IndexOf('InstallNpcCoopFixesHooks(', [StringComparison]::Ordinal) -lt 0) {
    throw 'MISSING_INSTALL_NPC_COOP_FIXES_HOOKS'
}

$fixesText = [IO.File]::ReadAllText($fixesPath)
foreach ($needle in @(
    'FoyerCharacterSelectFlag',
    'NpcCoopCultistUpdatePrefix',
    'ChangeCoopMode',
    'NpcChangeCoopModePrefix',
    'RevealMinimapRoom',
    'NpcMinimapRevealPrefix',
    'NpcMinimapRevealPostfix',
    'OnAnyRoomVisited',
    'CheckTargetRoomComplete',
    'NpcGunslingCheckRoomPrefix',
    'PlayerEnteredRoom',
    'PlayerExitedRoom',
    'NpcSyntheticRoomEventPrefix',
    'ForceSteal',
    'NpcShopForceStealPrefix',
    'CheckNpcRoomExplored',
    'IsRoomExploredByParty',
    'HandleArcadeMusicEvents',
    'BaseShopController',
    'HandleEnter',
    'ShopController',
    'OnRoomEnter',
    'OnRoomExit',
    'MetaShopController',
    'ArtfulDodgerCameraManipulator',
    'OnDestroy',
    'NpcWinchesterCameraDestroyPrefix',
    'ActivateBossRushElevator',
    'NpcClientBossRushTakePrefix',
    'NpcClientActivateBossRushPrefix',
    'SmashTentController',
    'HandleSmash',
    'WaitForPlayerPosition',
    'NpcDoctorSmashSafetyPostfix',
    'NpcDoctorWaitPositionPostfix',
    'smash test',
    'ShrineController',
    'AdvancedShrineController',
    'BeholsterShrineController',
    'ChallengeShrineController',
    'HeartDispenser',
    'LedgeGoblinHelmetController',
    'NpcLocalInteractGatePrefix',
    'HandleShrineConversation',
    'HandleSpentText',
    'shrineConversation',
    'WarpToPoint',
    'NpcBeforeLocalWarpPrefix',
    'TickNpcCoopInteractionLeases',
    'ObserveNpcCoopBarOpening'
)) {
    if ($fixesText.IndexOf($needle, [StringComparison]::Ordinal) -lt 0) {
        throw "MISSING_NPC_COOP_FIXES_WIRING_$needle"
    }
}

$roomsText = [IO.File]::ReadAllText($roomsPath)
if ($roomsText.IndexOf("remoteRoomEntryDepth++;`r`n                try", [StringComparison]::Ordinal) -lt 0 -and
    $roomsText.IndexOf("remoteRoomEntryDepth++;`n                try", [StringComparison]::Ordinal) -lt 0) {
    throw 'MISSING_NATIVE_ROOM_EXITED_DEPTH_WRAP'
}

$gunslingText = [IO.File]::ReadAllText($gunslingPath)
if ($gunslingText.IndexOf('CheckNpcRoomExplored(', [StringComparison]::Ordinal) -lt 0) {
    throw 'MISSING_GUNSLING_PARTIAL_ROOM_EXPLORED'
}
Write-Output 'PASS source-wiring-contracts'

$tempOut = Join-Path ([IO.Path]::GetTempPath()) ('etgm-npc-coop-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempOut
try {
    $exePath = Join-Path $tempOut 'NpcCoopRulesTests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $out = @(& $compiler /nologo /noconfig /utf8output /langversion:5 /debug- /target:exe "/out:$exePath" /reference:System.dll $rulesPath $fixturePath 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        $out | ForEach-Object { Write-Output $_ }
        throw 'NPC_COOP_TEST_COMPILE_FAILED'
    }
    $run = @(& $exePath 2>&1 | ForEach-Object { "$_" })
    foreach ($line in $run) { Write-Output $line }
    if ($LASTEXITCODE -ne 0 -or -not ($run -contains 'SUMMARY PASS')) {
        throw 'NPC_COOP_TESTS_FAILED'
    }
} finally {
    if (Test-Path -LiteralPath $tempOut) { Remove-Item -LiteralPath $tempOut -Recurse -Force }
}
