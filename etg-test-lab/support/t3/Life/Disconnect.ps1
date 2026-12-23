function ReadUnit($name) {
    [IO.File]::ReadAllText((Get-LifePath $name))
}
function Method($unit, $name) {
    $m = [regex]::Match($unit, "(?ms)^        private void $name\([^\r\n]*\)\r?\n        \{.*?^        \}")
    if (!$m.Success) { throw "Missing $name" }
    $m.Value
}
$life = ReadUnit Lifecycle
$session = ReadUnit Session
$reconnect = ReadUnit Reconnect
$drop = Method $session DropConnection
$reset = Method $reconnect ResetCurrentClientForReconnect
$floor = Method $life PrepareCoopFloorLoad
$shared = 'ClearTransientRevivals','ClearClientLinkEffects','ClearClientLinkPresentation'
$methods = @('RunCleanupStepIsolated') + $shared | ForEach-Object { Method $life $_ }
$methods += Method $session ClearClientDisconnectExtras
$discard = Method $session DiscardConnectionWork
$methods += Method $session RunSlotCleanupIsolated
$methods += Method $session ClearRetiredSlotVisuals
$methods += @($floor, $discard, $reset, $drop)
$slots = 'ClearCompanionPetSlot ClearPlayerBurnBurstSlot ClearPlayerCosmicSlot ClearCompatPersistentVisualSlot ClearPlayerBattleStandardSlot ClearPlayerRageFaceSlot ClearPlayerJetpackSlot ClearGunLightSlot ClearTalkingGunSlot ClearBlackHolePresentationSlot ClearInstantSingleVisualSlot ClearCompatProjectileImpactVfxSlot ClearCompatAttachedVfxSlot ClearCompatWorldPointVfxSlot'
$slotStubs = foreach ($name in $slots.Split(' ')) {
    'void ' + $name + '(int slot) { Step("' + $name + '" + slot); }'
}
$linkStubs = foreach ($name in 'ResetRatMazeRecoveryBaseline BeginGunSoulWorldRecovery CancelLocalClone ReleaseDrillRoomsOnDisconnect ClearBossAssemblies ClearPastScene ClearPingSnapshot ClearClientInventoryPreparation EndPersonalBook HandoffPersonalPause ClearGhosts ClearRemotePlayers ClearPendingEnemyHits HandleSteamClientPeerTimeout ResetLobbyReadiness ProtectForRecovery'.Split(' ')) {
    'void ' + $name + '() { Step("' + $name + '"); }'
}
$rev = 'ClearBossRevival ClearChestRevival ClearCookieRevival SetCoopChestMode'
$effects = 'ClearPlayerShotState ClearCoopPastDuel ClearSuperhotClock ClearNetworkChallengeRooms ClearRoomChallengePlaceables ClearGhostCorpses ClearAuthoredAudioPlayback'
$tail = 'ResetMapTeleportPending EndClientBossIntro ClearBossDeathView ResetCameraZoomLeases ClearBossMusicState ClearTreadnaughtPresentation'
$floorDomains = 'coopSignals ClearHeroSacrifice ClearGunSoulReset ClearGunSoulRecoveryWorld ClearGhostShots ClearGhostCorpses ReleaseMinimapMarkers ClearGhostExploration ghostExploredRooms ClearRevivalTraversalTrace rescueChannels RestoreFloorPlayer'
