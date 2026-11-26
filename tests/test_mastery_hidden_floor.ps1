#requires -Version 7.0
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }

$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$srcDir = Join-Path $project 'src'
$rulesPath = Join-Path $srcDir 'EtgMultiplayerMasteryHiddenFloorRules.cs'
$implPath = Join-Path $srcDir 'EtgMultiplayerMasteryHiddenFloor.cs'
$modPath = Join-Path $srcDir 'EtgMultiplayerMod.cs'
$vitalsPath = Join-Path $srcDir 'EtgMultiplayerVitals.cs'
$crestPath = Join-Path $srcDir 'EtgMultiplayerCrestOffering.cs'
$fixturePath = Join-Path $PSScriptRoot 'MasteryHiddenFloorRulesTests.cs'

$modText = [IO.File]::ReadAllText($modPath)
foreach ($needle in @('InstallMasteryAndHiddenFloorHooks(', 'TickMasteryAndHiddenFloor(', 'ClearMasteryAndHiddenFloorState(')) {
    if ($modText.IndexOf($needle, [StringComparison]::Ordinal) -lt 0) {
        throw "MISSING_MOD_WIRING_$needle"
    }
}

$vitalsText = [IO.File]::ReadAllText($vitalsPath)
if ($vitalsText.IndexOf('ObserveBossFlawlessVitals(', [StringComparison]::Ordinal) -lt 0) {
    throw 'MISSING_VITALS_WIRING_ObserveBossFlawlessVitals'
}

$crestText = [IO.File]::ReadAllText($crestPath)
foreach ($needle in @('TryWakeCrestDoorRoom(', 'CheckCrestOfferingRange(')) {
    if ($crestText.IndexOf($needle, [StringComparison]::Ordinal) -lt 0) {
        throw "MISSING_CREST_WIRING_$needle"
    }
}

$implText = [IO.File]::ReadAllText($implPath)
foreach ($needle in @(
    'HandleBossClearReward',
    'BossMasteryPerPlayerPostfix',
    'EnemyKillStatRecorded',
    'SuppressBroadcastMasteryStatPrefix',
    'CountMasteryTokenPickup',
    'OnLocalMasteryTokenPickedUp',
    'MaterializePersonalLootMasteryPrefix',
    'ClearWorldLootMasteryPostfix',
    'CheckMasterySlotEligibility',
    'ClearMasteryTemplates',
    'ACHIEVEMENT_NOBOSSDAMAGE_HOLLOW',
    'ShouldSpawnRemoteOnlyMasteryTemplate',
    'ShouldGrantPersonalMasteryCopy',
    'TryWakeCrestDoorRoom',
    'CheckCrestOfferingRange',
    'WakeOccupiedHiddenFloorRooms',
    'CrestDoorController',
    'door.specRigidbody',
    'SecretFloorInteractableController',
    'FireplaceController',
    'SellCellController',
    'HellDragZoneController',
    'DelayedLoadCustomLevel',
    'DelayedLoadNextLevel',
    'ApplyRatTrapdoorRequest',
    'HandlePickupDrop',
    'TryResolveDoorObject',
    'ExecuteHostBlank',
    'ApplyFireplaceRequest',
    'FindSimpleSecretSwitch',
    'FindBabyDragunJail',
    'HandleBossFlagProgress',
    'ACHIEVEMENT_STARTING_GUN',
    'COMPLETE_GAME_WITH_ENCHANTED_GUN',
    'COMPLETE_GAME_WITH_CHALLENGE_MODE',
    'ResourcefulRatMinesHiddenTrapdoor',
    'MajorBreakable',
    'GetHashByComputerID',
    'SharedRatSolutionHashPrefix',
    'TeleporterController',
    'TeleporterTeammateActivatePostfix',
    'DemonFaceController',
    'HandleBeam',
    'DemonFaceWaterBeamPrefix',
    'ApplyDemonFaceWaterRequest',
    'ScanShrinesForId',
    'FindChestCarrySource',
    'FindTruthChest',
    'Black Market',
    'UnlockPlayableBulletManBehavior',
    'SECRET_BULLETMAN_SEEN_01',
    'SECRET_BULLETMAN_SEEN_05',
    'ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK',
    'ITEMSPECIFIC_DRAGUN_WITH_TURTLE',
    'SUPER_SPACE_TURTLE',
    'FindSleepingEnvTarget',
    'FindHanging',
    'FindTrap',
    'FindCrushDoor',
    'FindAlarmMushroom',
    'FindInvisibleBridge',
    'FindGungeonEgg',
    'FindFlamePipe',
    'FindBrazier',
    'FindMineCartSwitch',
    'FindColumn',
    'ApplyKickableRequest',
    'WakeKickableBeforeRequestPrefix',
    'KickableObject',
    'ApplyTorchRequest',
    'WakeTorchBeforeRequestPrefix',
    'TorchController',
    'BeamCollision',
    'TorchBeamCollisionPrefix',
    'MirrorController',
    'MirrorStartOncePrefix',
    'HandleRigidbodyCollisionWithMirror',
    'MirrorProjectileCollisionPrefix',
    'MirrorShatterBreakPostfix',
    'WakeMirrorBeforeShatterReplayPrefix',
    'FindMineCartHandle',
    'FindSleepingMineCartHandlePostfix',
    'MineCartController',
    'AcceptNpcGunslingTarget',
    'AcceptSleepingNpcGunslingTargetPostfix',
    'NPC_GunslingKing',
    'BOSSKILLED_LICH',
    'BOSSKILLED_BLOCKNER',
    'FLAG_ROLLED_BARREL_INTO_FIREPLACE',
    'KickableFireplaceFlagPrefix',
    'KickableFireplaceFlagPostfix',
    'ClientFireplaceExtinguishRequestPrefix',
    'ApplyEnvironmentTrapRequest',
    'ApplyFireplaceExtinguishTrapPrefix',
    'FireplaceExtinguishTrapAction',
    'HandleBelloFiring',
    'WakeBelloBeforeFiringPrefix',
    'ENEMIES_KILLED_WITH_PITS',
    'ENEMIES_KILLED_WITH_CHANDELIERS',
    'ENEMIES_KILLED_WHILE_IN_CARTS',
    'ClientChestFuseTimeoutPrefix',
    'ClientObserveChestFusePostfix',
    'ApplyChestFuseExtinguishTrapPrefix',
    'ChestFuseExtinguishTrapAction',
    'MineCartKillProgressPrefix',
    'MineCartKillProgressPostfix',
    'HostPassengerMineCartKillPostfix',
    'TablePitFallPrefix',
    'CheckHostTablePitFallPostfix',
    'CheckClientTablePitFallPostfix',
    'CheckForPitDeath',
    'GungeonEggHatchTrapAction',
    'GungeonEggShootTrapAction',
    'ClientGungeonEggHatchRequestPrefix',
    'ClientGungeonEggTriggerRequestPrefix',
    'ApplyGungeonEggTrapPrefix',
    'BossFlagProgressPacketValidPostfix',
    'HostChestMimicPrefirePrefix',
    'HostChestMimicPrefirePostfix',
    'HostPedestalMimicPrefirePrefix',
    'HostPedestalMimicPrefirePostfix',
    'HostPedestalMimicFlagPostfix',
    'ITEMSPECIFIC_HAS_BEEN_PEDESTAL_MIMICKED',
    'PREFIRE_ON_MIMIC',
    'ChestLockUnlockTrapAction',
    'ChestLockBreakTrapAction',
    'ChestSecretRainbowRevealTrapAction',
    'ChestForceUnlockSyncPrefix',
    'ChestForceUnlockSyncPostfix',
    'ChestBreakLockSyncPrefix',
    'ChestBreakLockSyncPostfix',
    'ChestRevealRainbowSyncPrefix',
    'ChestRevealRainbowSyncPostfix',
    'ApplyChestStateTrapPrefix',
    'TryReplayChestStateTrapPrefix',
    'RejectLockBrokenChestOpenPrefix',
    'DoorKeyBulletCollisionPrefix',
    'DoorKeyBulletCollisionPostfix',
    'RevealSecretRainbow',
    'KeyBullet',
    'WallMimicUpdatePostfix',
    'SharedTeamPassiveFlagPostfix',
    'PickupShouldBeTakenByRatPostfix',
    'ReconcileRemoteMimicPassivesOnHost',
    'WallMimicController',
    'PassiveItem',
    'IsFlagSetAtAll',
    'PickupObject',
    'ShouldBeTakenByRat',
    'KeepBelloActiveForRemotePlayerPrefix',
    'PotFairyPreventLonelySuicidePrefix',
    'DemonFaceCoopEntryPrefix',
    'ClientMimicDeathChestBrokenPostfix',
    'CollectSleepingDoorSnapshotsPostfix',
    'PotFairyEngageDoer',
    'DemonFaceController',
    'ReplayEnemyDeathVisuals',
    'CollectDoorSnapshotTargetsInto',
    'ClientConfirmedHitCallbacksPrefix',
    'SunglassesClearOnlineTimeSlowPostfix',
    'TableFlipSuppressOnlineTimeSlowPrefix',
    'MagazineRackDoEffectPostfix',
    'ApplyMagazineRackTrapPrefix',
    'TryReplayMagazineRackTrapPrefix',
    'ClientBombCompanionAppDoEffectPostfix',
    'ApplyBombCompanionAppTrapPrefix',
    'ClientIronCoinDoEffectPrefix',
    'ApplyIronCoinTrapPrefix',
    'MagazineRackSpawnTrapAction',
    'BombCompanionAppTrapAction',
    'IronCoinTrapAction',
    'HandleEnemyHitAck',
    'SunglassesItem',
    'HandleTimeSlowDuration',
    'MagazineRackItem',
    'BombCompanionAppItem',
    'IronCoinItem',
    'YellowChamberCharmTrapAction',
    'TableTechStunTrapAction',
    'TableTechHeatTrapAction',
    'TableTechHeatSynergyTrapAction',
    'ChaffGrenadeTrapAction',
    'ClientYellowChamberEnteredCombatPrefix',
    'ApplyYellowChamberTrapPrefix',
    'TickRemoteYellowChamberCharmed',
    'ClientOnDamagedPassivePostfix',
    'ClientAuraItemDoAuraPrefix',
    'ClientTableTechStunPostfix',
    'ApplyTableTechStunTrapPrefix',
    'ClientTableTechHeatPostfix',
    'ApplyTableTechHeatTrapPrefix',
    'ClientChaffGrenadeHitGroundPostfix',
    'ApplyChaffGrenadeTrapPrefix',
    'ClientEmptyBottleCanBeUsedPostfix',
    'ClientEmptyBottleFullCanBeConsumedPostfix',
    'ClientEmptyBottleDoEffectPrefix',
    'ClientSenseOfDirectionDoEffectPrefix',
    'YellowChamberItem',
    'OnDamagedPassiveItem',
    'AuraItem',
    'StunEnemiesInRoomItem',
    'EmptyBottleItem',
    'SenseOfDirectionItem',
    'BracketKeyTrapAction',
    'RadialCharmTrapAction',
    'ShrinkEnemiesTrapAction',
    'CatThroneCharmTrapAction',
    'ClientBracketKeyDoEffectPostfix',
    'ApplyBracketKeyTrapPrefix',
    'ClientRadialCharmDoEffectPostfix',
    'ApplyRadialCharmTrapPrefix',
    'ClientShrinkEnemiesDoEffectPostfix',
    'ApplyShrinkEnemiesTrapPrefix',
    'ClientSpawnObjectCanBeUsedPostfix',
    'ClientActiveSummonCanBeUsedPostfix',
    'ClientActiveSummonHandleLifespanPrefix',
    'ClientCardboardBoxCanAnyBossSeePostfix',
    'ReconcileRemoteGlobalStatPassivesOnHost',
    'ClientWingsUpdatePostfix',
    'ApplyCatThroneCharmTrapPrefix',
    'DamageEnemiesInRadiusItem',
    'RadialCharmItem',
    'ShrinkEnemiesInRoomItem',
    'ActiveSummonItem',
    'CardboardBoxItem',
    'GundromedaStrain',
    'EnemyBulletSpeedItem',
    'WingsItem',
    'AuraSynergyTrapAction',
    'BarrageSynergyTrapAction',
    'BlastBootsExplosionTrapAction',
    'SpikedArmorIgniteTrapAction',
    'PinkGuonCharmTrapAction',
    'ThrownGoopTrapAction',
    'PassiveGooperTrapAction',
    'PassiveGooperSynergyTrapAction',
    'WingsRollGoopTrapAction',
    'IgniteGoopCircleTrapAction',
    'SendCustomEnvironmentTrapRequest',
    'ClientAuraSynergyReloadPostfix',
    'ApplyAuraSynergyTrapPrefix',
    'ClientBarrageSynergyPrefix',
    'ApplyBarrageSynergyTrapPrefix',
    'ClientBlastBootsRollPrefix',
    'ApplyBlastBootsTrapPrefix',
    'ClientSpikedArmorCollisionPostfix',
    'ApplySpikedArmorIgniteTrapPrefix',
    'ClientPinkGuonHitPostfix',
    'ApplyPinkGuonCharmTrapPrefix',
    'ClientThrownGoopBouncedPostfix',
    'ApplyThrownGoopTrapPrefix',
    'ClientPassiveGooperDoGoopPostfix',
    'ApplyPassiveGooperTrapPrefix',
    'ClientWingsDoGoopPostfix',
    'ApplyWingsRollGoopTrapPrefix',
    'ClientCigaretteBouncedPostfix',
    'ClientJetpackUpdatePostfix',
    'ApplyIgniteGoopCircleTrapPrefix'
)) {
    if ($implText.IndexOf($needle, [StringComparison]::Ordinal) -lt 0) {
        throw "MISSING_IMPL_WIRING_$needle"
    }
}
Write-Output 'PASS source-wiring-contracts'

$tempOut = Join-Path ([IO.Path]::GetTempPath()) ('etgm-mastery-hidden-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempOut
try {
    $exePath = Join-Path $tempOut 'MasteryHiddenFloorRulesTests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $out = @(& $compiler /nologo /noconfig /utf8output /langversion:5 /debug- /target:exe "/out:$exePath" /reference:System.dll $rulesPath $fixturePath 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        $out | ForEach-Object { Write-Output $_ }
        throw 'MASTERY_HIDDEN_TEST_COMPILE_FAILED'
    }
    $run = @(& $exePath 2>&1 | ForEach-Object { "$_" })
    foreach ($line in $run) { Write-Output $line }
    if ($LASTEXITCODE -ne 0 -or -not ($run -contains 'SUMMARY PASS')) {
        throw 'MASTERY_HIDDEN_TESTS_FAILED'
    }
} finally {
    if (Test-Path -LiteralPath $tempOut) { Remove-Item -LiteralPath $tempOut -Recurse -Force }
}
