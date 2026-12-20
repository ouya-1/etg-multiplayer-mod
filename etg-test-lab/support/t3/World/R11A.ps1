# R11A: production wire units and the named world/slot projections.
$inputs = 'Protocol','ReliableStream','TransactionLedger','GoopWire','PacketSlice','BaselineTransfer',
    'WorkScheduler','TeamEntryWire','CompatCatalogHello','ProjectileWire','PoseBufferSlot',
    'SessionAuthorityCore','ConnectionStateCore','ClientRecoveryGateCore' | ForEach-Object { Get-T3Path $_ }
$inputs += Source-File 'EnvironmentWire.cs'
$r11Handle = Get-T3Members Transport PeerHandle ''
$r11Admission = @(
    Get-T3Members Identity 'IdentityWireBits MsgHello HelloRequesterBoundBlankAck ReadParticipantId
        AcceptWireSession BindPeerOrigin BuildSlotAssignment'
    Get-T3Members Session 'StampSessionOffer ApplyAdmittedSlot'
    Get-T3Members Blanks 'BlankFlagBossManual WriteBlankBossMarker'
    Get-T3Members Mod 'BuildPacket WritePacketHeader'
    Get-T3Members Session 'assignedAdmissionAttempt HelloBoundVisualPages BoundSessionLayoutMask
        retiredAssignmentWires TryAdmitSlotAssignment'
    Get-T3Members Blanks 'PendingBlankRequest blankPendingRequests EnsureBlankRequestNamespace
        BeginBlankRequest lastBlankRequestPacket TickBlankRequests'
) -join [Environment]::NewLine

$clientRoute = Get-T3Member Session RouteClientSession
$r11Sender = Get-T3Statements $clientRoute 'if:!manualPeer.Equals(from)' 'if:type == MsgSlotAssign && !TryAdmitSlotAssignment(data)'
$r11Connection = Get-T3Statements $clientRoute 'if:!peers.TryGetValue(from, out connection)' 'connectionState.ResetSinceLastRx();'
$r11Assign = Get-T3Statements $clientRoute 'if:type == MsgSlotAssign'

$r11Environment = @(
    Get-T3Members Environment 'MsgEnvironmentState TableFlipPacketSize EnvironmentPacketSize ChestFuseDuration
        EnvironmentMinor EnvironmentMajor EnvironmentObject EnvironmentTableSpawn EnvironmentChest EnvironmentTrap
        EnvironmentAlive EnvironmentBroken EnvironmentSpawned EnvironmentOpened EnvironmentDamaged EnvironmentTriggered
        EnvironmentFlipRequest EnvironmentTrapRequest EnvironmentFlipDirectionOffset ClientEnvironmentRequest
        PendingEnvironmentRequest HostEnvironmentQueue PendingHostRequestCapacity PendingHostRequestPerConnection
        HostEnvironmentRequestsPerFrame MsgEnvironmentAck EnvironmentAckApplied EnvironmentAckTerminal
        EnvironmentAckUnknown EnvironmentAckBusy EnvironmentLedgerRetryable'
    Get-T3Members TrailsGoopCollisionFx CheeseWheelEatEnemyTrapAction
    'class EnvironmentFixture {'
    Get-T3Members EnvironmentState 'pendingEnvironmentSends pendingEnvironmentRequests pendingHostEnvironmentRequests
        pendingHostEnvironmentCount pendingHostEnvironmentCursor environmentRequestsDeferred environmentRequestDuplicates
        environmentQueueRejects environmentTerminalAtAdmission environmentRequestsStale environmentRequestsApplied' EtgMultiplayerEnvironmentState
    '}'
    Get-T3Members Environment 'HandleEnvironmentRequest HostEnvironmentQueueFor TickHostEnvironmentRequests'
    Get-T3Members BigShotgun 'BigShotgunEnvironmentKind PendingBigShotgun pendingBigShotgun bigShotgunClientTargets
        bigShotgunConsumedEnemies ValidBigShotgunRequest ValidBigShotgunRequestSlice CurrentBigShotgunOwner
        ApplyBigShotgunRequest RetireBigShotgunRequests'
) -join [Environment]::NewLine

$r11Goop = @(
    Get-T3Members Goop GoopLiveCoverage
    'class GoopFixture {'
    Get-T3Members GoopState goopLiveCoverage EtgMultiplayerGoopState
    '}'
    Get-T3Members GoopBaseline 'goopBaselineInstalledCells goopBaselineRefusedReports baselineReceipts
        goopBaselineAppliedPeer goopBaselineAppliedEpoch goopBaselineReplyAt goopBaselineReplyBuffers
        pendingGoopBaselineRefuseId pendingGoopBaselineRefuseFloor pendingGoopBaselineRefuseHash
        ClearPendingGoopBaselineRefusal GoopChargeRepair goopChargeRepairs GoopChargeRepairFor
        NoteGoopChargeTransfer GoopTransferFloor BaselineStreamPeer PruneSentBaselineAggregates
        ReleaseSentBaselineAggregate HandleGoopBaselineApplied goopBaselineSentAggregates goopBaselineSentOrder
        GoopBaselineSentHistory RememberSentBaselineAggregate goopBaselineLastAppliedHash goopBaselineLastAppliedCells
        goopBaselineLastAppliedSlot goopBaselineLastAppliedFloor'
) -join [Environment]::NewLine

# Preserve the original entry signatures, guards and complete Goop ACK branch.
# The environment branch belongs to a chain; omit only the unrelated successor.
$beforeRecovery = Get-T3Member World TryUpBeforeRecovery
$worldPacket = Get-T3Member World HandleClientWorldPacket
$environmentRoute = Get-T3Statement (Get-T3Member World TryUpMotionAndDescriptors) 'if:packet[4] == MsgEnvironmentState'
$r11World = @(
    Get-T3Members World 'envelopeBorrowBuffers CanBorrowEnvelopeInner BorrowEnvelopeInnerBuffer'
    Get-T3Members BossFlagProgress 'MsgBossFlagProgress MsgBossFlagProgressAck BossFlagRelayRetry CharacterRelaySize'
    Get-T3Members World 'bossProgressReceive bossCharacterReceive bossAckReceive DispatchWorldEnvelope
        AdmitWorldEnvelope DeliverWorldInner TryGetClientWorldSender'
    'class DoorLockWire {'
    Get-T3Members DoorLockWire MsgDoorLockRequest DoorLockWire
    '}'
    'class SharedKeyWire {'
    Get-T3Members SharedKeysCore Size SharedKeyWire
    '}'
    Get-T3Span $beforeRecovery $beforeRecovery.Body.OpenBraceToken
    Get-T3Statements $beforeRecovery 'if:packet[4] == MsgGoopBaselineApplied'
    'return false; }'
    Get-T3Span $worldPacket (Get-T3Statement $worldPacket 'if:packet[4] != MsgEnemyRequest && !recoveryReadiness.AllowGameplayRequest()')
    $environmentRoute.WithElse($null).ToString()
) -join [Environment]::NewLine
