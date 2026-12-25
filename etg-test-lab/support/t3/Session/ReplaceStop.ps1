# Keep the original authority projection (including the offline alias checks)
# even if its two inputs no longer share a directory. The legacy helper takes
# a single directory; stage only that pair, only when necessary.
function Get-ReplaceStopAuthority {
    $pair = (Get-T3Path SessionAuthorityCore), (Get-T3Path SessionAuthorityAccess)
    $parent = Split-Path -Parent $pair[0]
    if ($parent -eq (Split-Path -Parent $pair[1])) { return Get-SessionAuthorityProjection $parent }
    $stage = Join-Path $tempRoot ('authority-' + [Guid]::NewGuid().ToString('N'))
    Assert-NoReparseAncestors $stage
    $null = New-Item -ItemType Directory -Path $stage
    $staged = @()
    try {
        foreach ($path in $pair) {
            $target = Join-Path $stage ([IO.Path]::GetFileName($path))
            [IO.File]::Copy($path, $target)
            $staged += $target
        }
        Get-SessionAuthorityProjection $stage
    } finally {
        Assert-NoReparseAncestors $stage
        foreach ($path in $staged) { Assert-NoReparseAncestors $path; [IO.File]::Delete($path) }
        [IO.Directory]::Delete($stage, $false)
    }
}

# The selector uses actual partial declarations, not a second hardcoded member-to-file map.
# Parse this suite's runtime slice; validation still looks across every partial in the slice.
$partialFiles = @($t3Leaves.Keys | Where-Object {
    $_ -match '^EtgMultiplayer(?:Mod\w*|Session\w*|Menu|Restart|HostContinuation|Reconnect|RecoveryState|RecoveryCompletion|Lifecycle|HeroSacrifice|Identity|SteamBridge|SteamDirectory|TeamEntry|FoyerLobby|FoyerGate|Floors|PlayerMeshes|MidRunJoin|Pickups)\.cs$'
} | ForEach-Object { Source-File $_ })

$specifications = [ordered]@{
    EtgMultiplayerMenu = @('NetworkMenuView', 'BackFromNetworkMenu', 'BeginClientConnection', 'ClearPeersAndEnemiesForEntry', 'CancelPendingMenuJoin')
    EtgMultiplayerMod = @('ResetLocalSessionState', 'SetManualPeer', 'ClearManualPeer', 'IsClient', 'UseUdpTransport',
        'BuildPacket', 'WritePacketHeader', 'Magic', 'MsgSlotAssign', 'MsgLeaveSession', 'PacketSize', 'NativeLeaveSendCount')
    EtgMultiplayerModNetworkHeartbeat = @('connectionState', 'link', 'linkError', 'sinceLastRx', 'TransportKind')
    EtgMultiplayerLifecycle = @('RunCleanupStepIsolated', 'ClearTransientRevivals', 'ClearClientLinkEffects', 'ClearClientLinkPresentation',
        'CoopLife', 'coopLives', 'GetCoopLife', 'LifePhaseAlive', 'LifeReasonNone', 'LifeProfileNone')
    EtgMultiplayerRecoveryCompletion = @('RecoveryLifeSame')
    EtgMultiplayerRecoveryState = @('ClientInventoryPreparationPhase', 'ClientInventoryPreparation')
    EtgMultiplayerRestart = @('RetireSessionRecovery')
    EtgMultiplayerHostContinuation = @('ResetClientHostContinuation')
    EtgMultiplayerReconnect = @('PrepareClientRecovery', 'ClearClientInventoryPreparation', 'ReleaseRecoveryProtection',
        'ResetCurrentClientForReconnect', 'ReconnectCurrentClient', 'ClientRecoveryHandshake', 'RetireClientInventoryPreparation')
    EtgMultiplayerIdentity = @('BuildSlotAssignment', 'ProtocolRevision', 'IdentityWireBits', 'ParticipantForSlot')
    EtgMultiplayerSession = @('HandlePeerLeaveRequest', 'DropConnection', 'ReleaseDepartedSeat',
        'ReleaseDrillRoomsOnDisconnect', 'RemovePeerAndRetire', 'ApplyAdmittedSlot', 'ClearClientDisconnectExtras',
        'HandleRemoteLeave', 'TickRemoteLeave', 'TryConsumeRemoteLeave',
        'ShouldClearRunMidGameSave', 'RetireSessionForMainMenu', 'NotifyManualPeerOfLeave',
        'pendingRemoteLeave')
    EtgMultiplayerSteamBridge = @('steamNoticeCore','SteamSessionTeardown')
    EtgMultiplayerTeamEntry = @('TeamRoomOpen', 'LeaveNetworkSession', 'CloseTeamRoom', 'ClearPendingSteamJoin')
    EtgMultiplayerFoyerLobby = @('LocalFoyerReady', 'ConnectedLobbyMembers', 'LobbyAdmissionsClear', 'LobbyCharactersKnown',
        'ResetFoyerLobby', 'NoteLobbyEvent', 'NoteMemberMaskChange', 'UpdateLobbyHolds', 'ReleaseLobbyHold',
        'ResetLobbyReadiness', 'CollectLobbyCharacterMask', 'FirstConflictSlot', 'SetOwnLobbyReady',
        'CancelLobbyStart', 'RequestLobbyStart', 'LobbyExclusiveWorkClear', 'LobbyBindingsValid', 'LobbyMissingMembers',
        'TickFoyerLobby', 'AcceptFoyerReady', 'AcceptLobbyAck')
    EtgMultiplayerFoyerGate = @('IsMainFoyerDoor', 'FoyerAssemblyPoint', 'ObserveFoyerSlot', 'FoyerAssemblyMask')
    Owners = @('networkMenuJoinView','steamJoining','connectionFromBrowser','MsgPlayerState','ClientRecoveryPersistInterval','sessionAdmission','runIdentityHello','lobbyPanelInput','wireAdmission','wireSessionId',
        'ipField','reopenNetworkMenuAfterLeave','clientTeamEntryGranted','clientRecoveryGate','clientRecoveryRequired',
        'pendingClientJournal','clientRecoveryHandshake','clientRecoveryProgress','clientRecoveryApplied','clientRecoveryCompletedEpoch',
        'recoveryProtectedPlayer','recoverySavedPreventDamage','coopRecoveryInteraction','clientHostResumeRequired',
        'rosterAnnouncements','HeartbeatIdentityAnnouncementCore','heartbeatIdentity','hostTransportSelection','activeTransportKind',
        'teamEntry','lobbyMembership','lobbyReadiness','lobbyRuleSnapshot','foyerLobbySelection','foyerGateDiagnostics',
        'floorArrival','floorReadyCore','pickupOutcomeCapacityGate','midRunJoinWarpIntent','sessionFloorFollow',
        'AdmittedMeshAssignment','disabledMeshAssignmentWire','disabledMeshAssignmentBinding','PlayerMeshIdCursorCore',
        'playerMeshIdCursor','PublishLobbyHoldChange')
}
$coreUnits = @('SessionAdmissionTransitionsCore','RunIdentityHelloStateCore','FloorArrivalHandoffCore',
    'LobbyPanelInputSessionCore','WireSessionAdmissionIdentityCore','ClientRecoveryProgressCore','CoopRecoveryInteractionCore',
    'HostCheckpointHandoffCore','RosterAnnouncementLedgerCore','FoyerTeamEntryStateCore','FoyerLobbyMembershipCore',
    'LobbyReadinessCore','FoyerLobbyNavigationCore','FloorReadyCore','PickupOutcomeCapacityGateCore','MidRunJoinWarpIntentCore')
if ($SteamPendingSuite) {
    $specifications['EtgMultiplayerMod'] += 'UseSteamTransport'
    $specifications['EtgMultiplayerModNetworkHeartbeat'] += @('boundPort', 'hybridHostTransport')
    $specifications['EtgMultiplayerMenu'] += @('BeginUnifiedHostSession', 'StartHostSession')
    $specifications['EtgMultiplayerSteamBridge'] += @('LeaveSteamLobby', 'CloseSteamTransportSessions',
        'SteamIsHostSide', 'StartSteamClientConnect', 'FailSteamConnectAttempt', 'HandleSteamSocketsEvent',
        'CompleteSteamClientBinding', 'SteamIdText', 'SetSteamNotice', 'steamRoomDisposition','steamBoundPeerHandle','SteamBoundPeerHandleCore',
        'OwnSteamId', 'OwnSteamIdValue', 'cachedOwnSteamId', 'cachedOwnSteamIdText')
    $coreUnits += 'SteamRoomDispositionCore','SteamRoomDirectoryVisibilityCore'
}
