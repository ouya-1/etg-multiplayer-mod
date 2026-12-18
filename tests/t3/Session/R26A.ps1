# R26A: compile live session, identity, active effect and journal projections.
. (Join-Path $PSScriptRoot 'RecoveryHandshake.ps1')
$r26Inputs = 'IdentityRosterCore','RecoveryJournal','ConnectionStateCore','MidRunCatchUpState','ActiveUseLedgerCore','RosterAnnouncementLedgerCore','SessionAdmissionTransitionsCore','PickupGrantAndIdentityCore' | ForEach-Object { Get-T3Path $_ }
$r26Guid = Get-T3Members Protocol ReadGuid EnvelopeCodec
$reconnectType = Get-T3Owner Reconnect EtgMultiplayerPlugin
$r26Members = @(
    Get-T3Members Transport SendResult ''
    Get-T3Members Protocol 'Revision CompatibilityRevision Magic' WireProtocol
    Get-T3Members Mod 'MaxPeers PacketSize'
    Get-T3Members Session 'MaxLobbyCharacterIdentity PeerTimeout rosterAnnouncements'
    foreach ($field in (Get-T3Owner ActiveEffects EtgMultiplayerPlugin).Members) {
        if ($field.Modifiers.Text -ccontains 'const' -and
            $field.Declaration.Variables[0].Identifier.ValueText -cmatch '^(ActiveProfile\w+|ActiveItem\w+|MsgActiveItem\w+|MsgDamageCredit|ActiveDamageCreditInterval|DamageCreditSkipLogIntervalSeconds)$') {
            $field.ToString()
        }
    }
    Get-T3Members RecoveryState 'MaxRecoveryBytes RecoveryMagic RecoveryFormat HostCheckpointFormat ClientJournalFormat'
    Get-T3Members TeleporterEye 'TeleporterPositionTicket DeferredTeleporterJournalPositionCore deferredTeleporterPosition pendingTeleporterJournalPosition'
    Get-T3Members MidRunJoin midRunJoinWarpIntent
    # Keep the full standalone core's members with R26's private descriptor double.
    'private sealed class MidRunJoinWarpIntentCore {'
    (Get-T3Member MidRunJoinWarpIntentCore MidRunJoinWarpIntentCore '').Members | ForEach-Object { $_.ToString() }
    '}'
    Get-T3Members Session sessionAdmission
    Get-T3Members CoopRecoveryInteractionCore 'CoopRecoveryInteractionCore coopRecoveryInteraction'
    Get-T3Members HostContinuation clientHostResumeRequired
    Get-T3Members TeamEntry clientTeamEntryGranted
    Get-T3Members Pickups 'pickupGrantAndIdentity nextDropId'
    Get-T3Members Combat 'combatProgress nextHitSequence'
    # Embed the actual namespace-level declaration in the fixture with its private hit double.
    (Get-T3Members CombatReplicationProgressCore CombatReplicationProgressCore '').Replace('internal sealed class CombatReplicationProgressCore','private sealed class CombatReplicationProgressCore')
    Get-T3Members Vitals 'LocalVitalsCheckpointCore localVitalsCheckpoint localVitals'
    Get-T3Members GunSoulWorldRecovery 'GunSoulOnlineWorldReceiptCore gunSoulOnlineReceipt'
    'internal sealed class IncomeBaselinePersistenceCore {'
    Get-T3Members IncomeBaselinePersistenceCore 'incomeBaselineId incomeBranchAuthority BaselineId BranchAuthority AdoptAuthoritativeBranch AdoptWalletBaseline' IncomeBaselinePersistenceCore
    '}'
    Get-T3Members CurrencyState 'incomeBaselinePersistence incomeBaselineId incomeBranchAuthority' EtgMultiplayerCurrencyState
    Get-T3Members Combat IsFinite
    Get-T3Members Identity 'ReadParticipantId ParticipantForSlot RecoveryIdentityMatches'
    Get-T3Members ModNetworkHeartbeat 'connectionState link'
    Get-T3Members MidRunJoin midRunCatchUpState
    Get-T3Members CurrencyBaseline OnIncomeRecoveryCancelled
    'Mod currencyState { get { return this; } }'
    Get-T3Members IncomeBaselineGateCore 'IncomeBaselineGateCore gate incomeBaselineInstalled liveCoinsInstalled
        incomeWalletRestored InvalidatePair InstallIncome PublishPair InstallLocal ClearIncome SetWalletRestored' EtgMultiplayerCurrencyState
    'Mod activeEffectsState { get { return this; } }'
    Get-T3Members IdentityAnnouncements 'IdentityAnnouncementSize IdentityAnnouncementCursor identityAnnouncements
        retiredIdentityBindings identityAnnouncementWire IdentityAnnouncementSequenceCore identityAnnouncementSequenceCore identityRosterCore
        ResetIdentityAnnouncements EnsureIdentityAnnouncementNamespace IsCompleteIdentityPacket IdentityAnnouncementContextCurrent
        IdentityAnnouncementNewer IdentityAnnouncementCurrent RemoteIdentityAdmitted RetireRemoteIdentity AcceptIdentityAnnouncement'
    Get-T3Members ActiveEffects ActiveEffectWord
    Get-T3Members ActiveEffectsState 'damageCreditGeneration damageCreditLedgerTotal damageCreditLedgerEvents
        damageCreditSentTotal damageCreditDirtySlots damageCreditLedger DamageCreditLedgerCore
        pendingDamageCreditWorld ActiveEffectDamageCreditWorldCore ClaimRecoveryDamageCredit BufferRecoveryDamageCredit activeUseLedger
        AccumulateDamageCredit TryFlushDamageCredit ShouldLogDamageCreditSkip NoteDamageCreditSkipLogged ResetDamageCreditTotals ResetDamageCreditDelivery ResetDamageCreditSkipLog
        damageCreditAppliedSequence damageCreditAppliedGeneration damageCreditAppliedTotal damageCreditSequence damageCreditJoinWorld
        damageCreditJoinTotals damageCreditSend damageCreditPending applyingDamageCredit damageCreditLogged
        activeItemDamageCreditSent activeItemDamageCreditEvents activeItemDamageCreditAmount damageCreditDiagnostic
        activeItemDamageCreditReceived activeItemDamageCreditAppliedAmount activeItemDamageCreditIgnored
        damageCreditSkipLogSuppressed activeItemDamageCreditAppliedTotal activeItemUseOrdinal
        activeItemRestoredOrdinal activeItemLocalBoundSlot lastActiveItemRequestByProfile
        activeItemWatermarks activeItemRetiredBits activeItemAnswers activeItemAnswerOrder activeItemAnswerIncarnation
        activeItemAckPackets activeItemAckOrder activeItemAnswerGeneration activeItemNextAllowed activeItemLocalCheeses' EtgMultiplayerActiveEffectsState
    Get-T3Members ActiveEffects 'ActiveItemAnswer DamageCreditDiagnostic ActiveItemDamageCreditLast
        ClearActiveItemSlotReceipts RestoreActiveItemOrdinal ClearLocalActiveItemBinding RetireActiveItemAnswersForRebind
        ActiveItemAnswerTable TryPeerBySlot IsActiveItemAnswerSettled ActiveProfileHasSharedHalf PendingActiveItemRequest
        SubmitActiveProfile/7 ActiveItemHealKey MarkActiveItemHealApplied ApplyHealOnThisProcess BuildActiveItemRequest
        SendActiveItemReceipt SendActiveItemConsumerReceipt ActiveItemAckLookup RememberActiveItemAck
        HandleActiveItemAnswerConfirmation BuildActiveItemUsedPacket HandleActiveItemUsed RecordDamageCredit
        TickDamageCreditLedger HandleDamageCredit'
    Get-T3Members MidRunJoin 'NoteMidRunJoinAdmitted ClientGameplayReadiness ReadinessBlockMask ComputeClientGameplayReadiness'
    Get-SessionInterval $reconnectType $handshakeLayout[0].Live $handshakeLayout[0].Before
    $recoveryGate
    Get-T3Members RecoveryState RecoveryPersistSeconds
    Get-T3Members ClientRecoveryProgressCore 'ClientRecoveryProgressCore clientRecoveryProgress clientRecoveryApplied clientRecoveryCompletedEpoch'
    Get-SessionInterval $reconnectType pendingRecoveryHandshakePeer ClientRecoveryBlocked
    Get-T3Members Reconnect 'BuildRecoveryHandshake TickPendingRecoveryHandshake ProcessPendingRecoveryHandshake'
    Get-T3Members RecoveryState 'RequireRecovery RecoveryBodyFormat PackRecoveryFile UnpackRecoveryFile'
    Get-T3Members RecoveryCommit 'ClientJournalRestoreCapacity clientJournalRestores ClientJournalRestoreGuardCore clientJournalRestoreGuard clientJournalRestoreActive
        ClientJournalRestore RecoveryBytesSame CaptureClientJournalRestore ClientJournalOwnerCurrent
        ClientJournalRestoreIdentified ClientJournalPayloadCurrent ClientJournalRestoreCurrent ClientJournalWorldCurrent
        RequireClientJournalRestore ClientJournalRestoreCommitted ClientJournalRestoreRenewable ClientJournalFloorAdvanced
        ClientJournalInstallCurrent TryRebindClientJournal RenewClientJournalRestore RequireRecoveryManagedInputs
        InstallClientJournalNative PublishClientJournalInstallation RestoreClientJournalTransaction'
) -join [Environment]::NewLine

$r26Assignment = Get-T3Statements (Get-T3Member Session ApplyAdmittedSlot) 'var:firstSlotAssignment' 'if:firstSlotAssignment || sessionChanged || bindingChanged || mySlot != data[5]'
$r26Capture = Get-T3Statements (Get-T3Member PickupState CapturePickupStateCore) 'state.damageCooldown = Mathf.Max(0f, active.CurrentDamageCooldown);'
$r26Apply = Get-T3Statements (Get-T3Member PickupState ApplyPickupState) 'active.CurrentDamageCooldown = state.damageCooldown;'
$recoveryTick = Get-T3Member Reconnect TickClientRecovery
$r26Restore = Get-T3Statements $recoveryTick 'if:!clientRecoveryApplied && worldReady' 'if:!ClientJournalRestoreCommitted(pendingClientJournal, false) && !TryRebindClientJournal(pendingClientJournal)'
$r26Timer = Get-T3Statements $recoveryTick 'if:clientRecoveryProgress.TakeHandshakeRetry(dt)'
$clearState = Get-T3Member ActiveEffects ClearActiveItemState
$r26Answers = Get-T3Statements $clearState 'activeEffectsState.activeItemAnswerGeneration++;'
$r26Damage = Get-T3Statements $clearState 'activeEffectsState.damageCreditGeneration++;' 'activeEffectsState.activeUseLedger.ResetCredit();'
