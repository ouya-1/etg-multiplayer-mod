$authority = Get-LifeAuthority
$files = 'Lifecycle BossRevival HeroSacrifice Session Mod ModNetworkHeartbeat ModSendCoalesce ModProtocolIngress Transport Identity Combat Pickups FoyerLobby HostContinuation DifficultyRewards'
$index = New-TestInputIndex -SourceFiles @(foreach ($file in $files.Split(' ')) {
    Get-LifePath $file
})
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$fields = @(
    'LifePhaseAlive LifePhaseDowned LifePhaseReviving LifePhaseCancelled LifePhaseReviveCommitted LifePhaseRecovering'
    'LifeReasonNone LifeReasonFloorLoad LifeReasonRescuerLost LifeProfileNone LifeProfileDowned LifeProfileReviving LifeProfileRecovering'
    'coopLives rescueChannels rescueSequences coopLifeRevision receivedCoopLifeRevision hasCoopLifeRevision localRescueSequence'
    'localRescueTarget rescueSendTimer coopLifeSendTimer localLifeState localDownAnchor connectionState'
    'coopProtectedPlayer coopProtectedPlayerId wipeHoldSeconds gameOverRequested victorySettlementRequested suppressWipeDeathAnimation'
    'bossRevival bossNativeRevival bossRevivingPlayer bossRevivalAborted'
    'bossMetaRewardDedup MaxPeers PeerTimeout FloorLoadPeerTimeout peers participants remotePlayers pendingTransportRecovery'
    'peerAnnounceTimer peerSeatsReleased peerLeaveRequests lastSentIdentity'
    'hitHistories deferredHostHitQueues deferredHostHitCount deferredHostHitCursor rosterRevision hasRosterRevision'
    'DropReceiptWindowSize dropReceiptWindows pickupOutcomes pickupOutcomeCapacityBlocked LobbyReconnectHoldSeconds'
    'lobbyHolds lobbyHoldMask lobbyHoldSeconds lobbyMembers lobbyEpoch lobbyNames lobbyReturning lobbyRemovedIdentities lobbyRemovedSteamIds'
) -split ' '
$methods = @(
    'RunCleanupStepIsolated ClearTransientRevivals ClearClientLinkEffects ClearClientLinkPresentation ClearRetiredSlotVisuals PrepareCoopFloorLoad ResetCoopSession ClearBossRevival ResetBossMetaRewardDedup SetLifePhase LifeIsDown GetCoopLife'
    'SetLocalDowned SetLocalLifePhase SetLocalRecoveryStart SetLocalAliveAndClearRecoveryStart CancelRescueChannel PublishRescueCancellation'
    'TickPeerMaintenance EffectivePeerTimeout RemovePeerAndRetire DiscardConnectionWork DiscardHostHitQueue RemoveRemotePlayer'
    'DropConnection CloseHostPeer HandlePeerLeaveRequest ReleaseDepartedSeat ParticipantSlotReserved ParticipantForSlot'
    'TryHoldLobbySeat UpdateLobbyHolds ReleaseLobbyHold RemoveLobbyMember FindAbsentHostSeat ReleaseAbsentHostSeat'
) -split ' '
$product = New-TestProjection -Index $index -MemberIds @(
    'T:EtgMultiplayer.CoopRevivalKind', 'T:EtgMultiplayer.PeerHandle', 'T:EtgMultiplayer.DisconnectReason'
    foreach ($nested in 'CoopLife','RescueChannel','HitHistory','DeferredHostHitQueue','PickupOutcome','DropReceiptWindow','SharedKeyChimeClaim') {
        "T:$owner.$nested"
    }
    "P:$owner.localDowned", "P:$owner.localLifePhase", "P:$owner.localRecoveryStart"
    foreach ($field in $fields) { "F:$owner.$field" }
    foreach ($method in $methods) { (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $method).Id }
)
$peerFields = @(
    'handle participantId incarnationId admissionAttempt assignedSlot contentVerified hasIdentity charIdentity lastRx originBinding'
    'lastSentStamp lastPeerStamp rttMs lastRttSampleAt nextPingAt rttEchoMisses loadedFloor floorReplayedFloor hostResumeRequired'
    'drillRoomReplayCursor drillRoomAcknowledgedCursor drillRoomRetryAt drillRoomReplayCut drillRoomReplayStarted'
    'layoutFloor layoutHash layoutJudgedFloor genAuthoritySend transportRecoveryPending blankLedger environmentLedger environmentInFlight lastDropOperation'
) -split ' '
$peer = New-TestProjection -Index $index -MemberIds @(foreach ($field in $peerFields) { "F:$owner.Peer.$field" })

# Keep unobserved native presentation and transport endpoints explicit and inert.
$seams = @(
    'void ClearClientDisconnectExtras(string phase) {}'
    foreach ($name in ('ResetRatMazeRecoveryBaseline BeginGunSoulWorldRecovery ReleaseDrillRoomsOnDisconnect ClearBossAssemblies ' +
        'ClearPastScene ClearPingSnapshot ClearPlayerShotState ClearCoopPastDuel ClearSuperhotClock ClearNetworkChallengeRooms ' +
        'ClearRoomChallengePlaceables ClearAuthoredAudioPlayback EndPersonalBook HandoffPersonalPause ClearGhosts ResetMapTeleportPending ' +
        'EndClientBossIntro ClearBossDeathView ResetCameraZoomLeases ClearBossMusicState ClearTreadnaughtPresentation ' +
        'ClearPendingEnemyHits').Split(' ')) { "void $name() {}" }
    foreach ($name in ('ClearCompanionPetSlot ClearPlayerBurnBurstSlot ClearPlayerCosmicSlot ClearCompatPersistentVisualSlot ' +
        'ClearPlayerBattleStandardSlot ClearPlayerRageFaceSlot ClearPlayerJetpackSlot ClearGunLightSlot ClearTalkingGunSlot ' +
        'ClearBlackHolePresentationSlot ClearInstantSingleVisualSlot ClearCompatProjectileImpactVfxSlot ClearCompatAttachedVfxSlot ' +
        'ClearCompatWorldPointVfxSlot CleanupSlotFromAllMineCarts ClearPlayerCigaretteSlot ClearPlayerDownwellAfterImageSlot ' +
        'ClearSlotVitalsEquipment RemoveBelloParticipant RemoveDoctorParticipant ReleaseGhostCorpse ReleaseMinimapMarker InvalidatePingSlot ' +
        'RemoveRemoteTarget ReleasePresentation DestroyShadowPeer RetirePlayerCheeseGhost RetirePlayerCardboardGhost ReleaseGhostMinimapForSlot'
    ).Split(' ')) { "void $name(int slot) {}" }
) -join [Environment]::NewLine
