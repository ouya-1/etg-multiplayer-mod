$authority = Get-LifeAuthority
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$index = New-TestInputIndex -ReferencePath ([Net.IPEndPoint].Assembly.Location) -VirtualSource @(
    @{ Path = 'VectorSignature.cs'; Text = 'namespace UnityEngine { public struct Vector3 {} }' }
    foreach ($part in 'SessionLeave','TeamEntry','Menu','Restart','Reconnect','RecoveryState','CoopPastDuel',
        'Transport','SteamBridge','Floors','FoyerLobby','ProjectileWire','Protocol','Mod') {
        $path = Get-LifePath $part
        @{ Path = $path; Text = [IO.File]::ReadAllText($path) }
    }
    foreach ($leaf in ($lifeSources.Keys | Where-Object { $_ -like "EtgMultiplayerMod?*.cs" } | Sort-Object)) {
        $path = $lifeSources[$leaf]
        @{ Path = $path; Text = [IO.File]::ReadAllText($path) }
    }
)
$methods = @(
    'LeaveMultiplayerToMainMenu LeaveMultiplayerToMainMenuInternal FinishLeaveMultiplayerAfterFlushCR FinishLeaveMultiplayerTeardown'
    'DeferExitForRewardAcks WaitCoopPastRewardsThenExitCR NotifyManualPeerOfLeave ShouldClearRunMidGameSave RetireSessionForMainMenu'
    'HandleRemoteLeave TryConsumeRemoteLeave TickRemoteLeave FlushRecoveryWrites TickNativeSessionExit TickNativeSessionExitTeardown'
    'RestartToFoyer RestartToFoyerInternal RestartWrite32 HandleRestartFoyerPacket TickFoyerRestartRelay TickFoyerRestart'
    'EnterFoyerRestart RetireRunForFoyer RetireFoyerRecovery RetireSessionRecovery RetireFoyerLobby InvokeNativeCoopRestart'
    'TeamRoomOpen LeaveTeamRoom CloseTeamRoom LeaveNetworkSession ClearPendingSteamJoin CancelPendingMenuJoin BackFromNetworkMenu'
    'BeginClientConnection StartHostSession ClearPeersAndEnemiesForEntry ReconnectCurrentClient ParseConnectTarget UseUdpTransport'
    'SetManualPeer ClearManualPeer SteamSessionTeardown ResetLocalSessionState BuildPacket WritePacketHeader'
) -split ' '
$fields = @(
    'Magic PacketSize MsgLeaveSession NativeLeaveSendCount MsgRestartFoyer PluginVersion RecoveryPersistSeconds CoopPastDuelExitAckBudgetSeconds'
    'leavingSession reopenNetworkMenuAfterLeave localSessionLeftNatively nativeSessionExitTeardownPending'
    'remoteLeavePending remoteLeaveWire remoteLeaveEpoch remoteLeaveSource remoteLeavePeer remoteLeaveRetryAt'
    'coordinatedRestart pendingFoyerRestart enteringFoyerRestart foyerRestartSequence appliedFoyerRestartSequence'
    'foyerRestartPacket foyerRestartRemaining foyerRestartRetryAt recoveringIntoFoyer foyerRecoveryCharacter foyerRecoverySlot foyerRecoveryHost'
    'pendingStartSeen startLoadTimer followLoadTimer manualPeer HasManualPeer'
    'connectionState steamNoticeCore steamJoining steamJoinLobbyTarget networkMenuView networkMenuBackFrame teamRoomJoined teamLeaveConfirmUntil clientTeamEntryGranted'
) -split ' '
$product = New-TestProjection -Index $index -MemberIds @(
    "P:$owner.link", "P:$owner.linkError", "P:$owner.sinceLastRx"
    'T:EtgMultiplayer.PeerHandle', 'T:EtgMultiplayer.ProjectileWire', 'P:EtgMultiplayer.EtgMultiplayerPlugin.IsClient'
    'F:EtgMultiplayer.WireProtocol.Revision', 'F:EtgMultiplayer.WireProtocol.CompatibilityRevision'
    foreach ($name in 'RestartBytes','ClientRecoverySaveResult','NetworkMenuView','TransportKind') { "T:$owner.$name" }
    foreach ($field in $fields) { "F:$owner.$field" }
    foreach ($method in $methods) { (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $method).Id }
)
