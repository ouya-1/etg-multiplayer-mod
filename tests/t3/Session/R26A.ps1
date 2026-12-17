# R26A: compile live session, identity, active effect and journal projections.
. (Join-Path $PSScriptRoot 'RecoveryHandshake.ps1')
$r26Inputs = 'RecoveryJournal','ConnectionStateCore','MidRunCatchUpState' | ForEach-Object { Get-T3Path $_ }
$r26Guid = Get-T3Members Protocol ReadGuid EnvelopeCodec
$reconnectType = Get-T3Owner Reconnect EtgMultiplayerPlugin
$r26Members = @(
    Get-T3Members Transport SendResult ''
    Get-T3Members Protocol 'Revision CompatibilityRevision Magic' WireProtocol
    Get-T3Members Mod 'MaxPeers PacketSize'
    Get-T3Members Session 'MaxLobbyCharacterIdentity PeerTimeout'
    foreach ($field in (Get-T3Owner ActiveEffects EtgMultiplayerPlugin).Members) {
        if ($field.Modifiers.Text -ccontains 'const' -and
            $field.Declaration.Variables[0].Identifier.ValueText -cmatch '^(ActiveProfile\w+|ActiveItem\w+|MsgActiveItem\w+|MsgDamageCredit|ActiveDamageCreditInterval|DamageCreditSkipLogIntervalSeconds)$') {
            $field.ToString()
        }
    }
    Get-T3Members RecoveryState 'MaxRecoveryBytes RecoveryMagic RecoveryFormat HostCheckpointFormat ClientJournalFormat'
    Get-T3Members Combat IsFinite
    Get-T3Members Identity 'ReadParticipantId ParticipantForSlot RecoveryIdentityMatches'
    Get-T3Members ModNetworkHeartbeat 'connectionState link'
    Get-T3Members MidRunJoin midRunCatchUpState
    Get-T3Members CurrencyBaseline OnIncomeRecoveryCancelled
    'Mod currencyState { get { return this; } }'
    Get-T3Members IncomeBaselineGateCore 'IncomeBaselineGateCore gate incomeBaselineInstalled liveCoinsInstalled
        incomeWalletRestored InvalidatePair InstallIncome PublishPair InstallLocal ClearIncome SetWalletRestored' EtgMultiplayerCurrencyState
    'Mod activeEffectsState { get { return this; } }'
    Get-T3Members IdentityRosterCore IdentityRosterCore
    Get-T3Members IdentityAnnouncements 'IdentityAnnouncementSize IdentityAnnouncementCursor identityAnnouncements
        retiredIdentityBindings identityAnnouncementWire identityAnnouncementSequence identityRosterCore
        ResetIdentityAnnouncements EnsureIdentityAnnouncementNamespace IsCompleteIdentityPacket IdentityAnnouncementContextCurrent
        IdentityAnnouncementNewer IdentityAnnouncementCurrent RemoteIdentityAdmitted RetireRemoteIdentity AcceptIdentityAnnouncement'
    Get-T3Members ActiveEffects ActiveEffectWord
    Get-T3Members ActiveEffectsState 'damageCreditGeneration damageCreditLedgerTotal damageCreditLedgerEvents
        damageCreditSentTotal damageCreditDirtySlots damageCreditNextSendAt damageCreditSequence damageCreditJoinWorld
        damageCreditJoinTotals damageCreditSend damageCreditPending applyingDamageCredit damageCreditLogged
        activeItemDamageCreditSent activeItemDamageCreditEvents activeItemDamageCreditAmount damageCreditDiagnostic
        activeItemDamageCreditReceived activeItemDamageCreditAppliedAmount activeItemDamageCreditIgnored
        damageCreditSkipLogAt damageCreditSkipLogSuppressed activeItemDamageCreditAppliedTotal activeItemUseOrdinal
        activeItemRestoredOrdinal activeItemLocalBoundSlot lastActiveItemRequestPacket lastActiveItemRequestByProfile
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
    Get-SessionInterval $reconnectType $handshakeLayout[1].Live $handshakeLayout[1].Before
    Get-T3Members Reconnect 'BuildRecoveryHandshake TickPendingRecoveryHandshake'
    Get-T3Members RecoveryState 'RequireRecovery RecoveryBodyFormat PackRecoveryFile UnpackRecoveryFile'
    Get-T3Members RecoveryCommit 'ClientJournalRestoreCapacity clientJournalRestores clientJournalRestoreActive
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
$r26Timer = Get-T3Statements $recoveryTick 'recoveryHandshakeTimer -= dt;' 'if:recoveryHandshakeTimer <= 0f'
$clearState = Get-T3Member ActiveEffects ClearActiveItemState
$r26Answers = Get-T3Statements $clearState 'activeEffectsState.activeItemAnswerGeneration++;'
$r26Damage = Get-T3Statements $clearState 'activeEffectsState.damageCreditGeneration++;' 'activeEffectsState.damageCreditAppliedSequence = 0;'
