#requires -Version 7.0
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }

$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$srcDir = Join-Path $project 'src'
$rulesPath = Join-Path $srcDir 'EtgMultiplayerTeleportOverlapRules.cs'
$ghostPath = Join-Path $srcDir 'EtgMultiplayerTeleportOverlapGhost.cs'
$patchesPath = Join-Path $srcDir 'EtgMultiplayerTeleportOverlapPatches.cs'
$modPath = Join-Path $srcDir 'EtgMultiplayerMod.cs'
$kickablePath = Join-Path $srcDir 'EtgMultiplayerKickable.cs'
$envPath = Join-Path $srcDir 'EtgMultiplayerEnvironment.cs'
$minecartPath = Join-Path $srcDir 'EtgMultiplayerMineCart.cs'
$hazardPath = Join-Path $srcDir 'EtgMultiplayerMovingHazards.cs'
$drillPath = Join-Path $srcDir 'EtgMultiplayerDrillRooms.cs'
$challengePath = Join-Path $srcDir 'EtgMultiplayerChallengePlaceables.cs'
$blocknerPath = Join-Path $srcDir 'EtgMultiplayerNpcBlockner.cs'
$hammerPath = Join-Path $srcDir 'EtgMultiplayerForgeHammer.cs'
$lifecyclePath = Join-Path $srcDir 'EtgMultiplayerLifecycle.cs'
$replicaPartsPath = Join-Path $srcDir 'EtgMultiplayerReplicaParts.cs'
$challengeConsPath = Join-Path $srcDir 'EtgMultiplayerChallengeConsumers.cs'
$gunSoulWorldPath = Join-Path $srcDir 'EtgMultiplayerGunSoulWorld.cs'
$pastScenePath = Join-Path $srcDir 'EtgMultiplayerPastScene.cs'
$heroSacrificePath = Join-Path $srcDir 'EtgMultiplayerHeroSacrifice.cs'
$duelPath = Join-Path $srcDir 'EtgMultiplayerCoopPastDuel.cs'
$shopRecoveryPath = Join-Path $srcDir 'EtgMultiplayerNpcShopRecovery.cs'
$winchesterPath = Join-Path $srcDir 'EtgMultiplayerNpcWinchesterRecovery.cs'
$fixturePath = Join-Path $PSScriptRoot 'TeleportOverlapGhostTests.cs'

foreach ($pair in @(
    @('Kickable', $kickablePath, 'OnTeleportedObstacleReinitialized\(', 1),
    @('Environment', $envPath, 'OnTeleportedObstacleReinitialized\(', 2),
    @('MineCart', $minecartPath, 'OnTeleportedObstacleReinitialized\(', 2),
    @('MovingHazards', $hazardPath, 'OnTeleportedObstacleReinitialized\(', 1),
    @('DrillRooms', $drillPath, 'OnDrillObstacleReinitialized\(', 2),
    @('ChallengePlaceables', $challengePath, 'OnChallengeObstacleReinitialized\(', 2),
    @('NpcBlockner', $blocknerPath, 'OnNpcBlocknerObstacleReinitialized\(', 3),
    @('ForgeHammer', $hammerPath, 'OnForgeHammerObstacleReinitialized\(', 2),
    @('Lifecycle', $lifecyclePath, 'OnTeleportedPlayerReinitialized\(', 3),
    @('ReplicaParts', $replicaPartsPath, 'AddCollisionLayerIgnoreOverride\(ReplicaPlayerBodyIgnoreMask\)', 1),
    @('ChallengeConsumers', $challengeConsPath, 'OnChallengeZoneBoxReinitialized\(', 2),
    @('GunSoulWorld', $gunSoulWorldPath, 'OnGunSoulWorldObstacleReinitialized\(', 2),
    @('PastScene', $pastScenePath, 'OnPastSceneObstacleReinitialized\(', 2),
    @('HeroSacrifice', $heroSacrificePath, 'OnHeroSacrificePlayerRestored\(', 2),
    @('CoopPastDuel', $duelPath, 'OnCoopPastDuelPlayerRestored\(', 3),
    @('NpcShopRecovery', $shopRecoveryPath, 'OnNpcShopKeeperReenabled\(', 2),
    @('NpcWinchesterRecovery', $winchesterPath, 'RegisterOverlappingGhostCollisionExceptions\(', 2)
)) {
    $name = $pair[0]
    $filePath = $pair[1]
    $pattern = $pair[2]
    $minCount = [int]$pair[3]
    $text = [IO.File]::ReadAllText($filePath)
    $count = ([regex]::Matches($text, $pattern)).Count
    if ($count -lt $minCount) {
        throw "MISSING_OVERLAP_HOOK_${name}_COUNT_${count}_EXPECTED_${minCount}"
    }
}

$hammerText = [IO.File]::ReadAllText($hammerPath)
$impactIdx = $hammerText.IndexOf('RegisterOverlappingGhostCollisionExceptions(body);', [StringComparison]::Ordinal)
$hammerHookIdx = $hammerText.IndexOf('OnForgeHammerObstacleReinitialized(body);', [StringComparison]::Ordinal)
if ($impactIdx -lt 0 -or $hammerHookIdx -le $impactIdx) {
    throw 'FORGE_HAMMER_HOOK_MUST_RUN_AFTER_GROUNDED_IMPACT'
}

$challengeConsText = [IO.File]::ReadAllText($challengeConsPath)
$zoneReinitIdx = $challengeConsText.IndexOf('boxes[index].specRigidbody.Reinitialize();', [StringComparison]::Ordinal)
$zoneHookIdx = $challengeConsText.IndexOf('OnChallengeZoneBoxReinitialized(boxes[index].specRigidbody);', [StringComparison]::Ordinal)
if ($zoneReinitIdx -lt 0 -or $zoneHookIdx -le $zoneReinitIdx) {
    throw 'ZONE_BOX_HOOK_MUST_RUN_AFTER_REINITIALIZE'
}

$patchesText = [IO.File]::ReadAllText($patchesPath)
if ($patchesText -notmatch '"WarpToPoint"' -or $patchesText -notmatch '"Reinitialize"') {
    throw 'MISSING_PLAYER_WARP_OR_REINITIALIZE_PATCH'
}
$modText = [IO.File]::ReadAllText($modPath)
if ($modText -notmatch 'InstallTeleportOverlapGhostPatches\(') {
    throw 'MISSING_INSTALL_TELEPORT_OVERLAP_PATCHES_CALL'
}

$ghostText = [IO.File]::ReadAllText($ghostPath)
if ($ghostText -notmatch 'obstacle\.RegisterGhostCollisionException\(playerBody\)' -or
    $ghostText -notmatch 'playerBody\.RegisterGhostCollisionException\(obstacle\)') {
    throw 'MISSING_MUTUAL_GHOST_REGISTRATION'
}
Write-Output 'PASS source-wiring-contracts'

$tempOut = Join-Path ([IO.Path]::GetTempPath()) ('etgm-overlap-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempOut
try {
    $exePath = Join-Path $tempOut 'TeleportOverlapGhostTests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $out = @(& $compiler /nologo /noconfig /utf8output /langversion:5 /debug- /target:exe "/out:$exePath" /reference:System.dll $rulesPath $ghostPath $fixturePath 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        $out | ForEach-Object { Write-Output $_ }
        throw 'OVERLAP_TEST_COMPILE_FAILED'
    }
    $run = @(& $exePath 2>&1 | ForEach-Object { "$_" })
    foreach ($line in $run) { Write-Output $line }
    if ($LASTEXITCODE -ne 0 -or -not ($run -contains 'SUMMARY PASS')) {
        throw 'OVERLAP_TESTS_FAILED'
    }
} finally {
    if (Test-Path -LiteralPath $tempOut) { Remove-Item -LiteralPath $tempOut -Recurse -Force }
}
