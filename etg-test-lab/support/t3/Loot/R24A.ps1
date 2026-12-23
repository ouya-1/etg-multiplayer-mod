# R24A receipt and audio manifest. Keep the production declarations intact;
# grouped fields are selected once by their first declarator.
$files = foreach ($name in 'HeartStorageWire','TeamEntryWire','CompatCatalogHello','AuthoredAudioDelivery',
    'AuthoredAudioJournal','AuthoredAudioTransport','AuthoredAudioPlayback') { Get-T3Path $name }

$manifest = Get-T3Member ProjectileDescriptor ContentManifest ''
$r24Wire = @(
    Get-T3Members Protocol 'WireProtocol OriginBindingTable WireEnvelope EnvelopeCodec' ''
    Get-T3Members Transport PeerHandle ''
    Get-T3Span $manifest $manifest.OpenBraceToken
    Get-T3Members ProjectileDescriptor 'HelloFingerprintOffset HelloAttemptOffset HelloCompatibilityOffset HelloSize' ContentManifest
) -join [Environment]::NewLine

$r24Receipts = @(
    Get-T3Members Identity 'IdentityWireBits MsgHello HelloRequesterBoundBlankAck ReadParticipantId
        BindPeerOrigin ReleasePeerOrigin HandleParticipantHello BuildSlotAssignment'
    Get-T3Members Session 'PeerTimeout FloorLoadPeerTimeout EffectivePeerTimeout StampSessionOffer
        HandleSessionHello assignedAdmissionAttempt HelloBoundVisualPages BoundSessionLayoutMask
        retiredAssignmentWires TryAdmitSlotAssignment HandlePeerLeaveRequest ReleaseDepartedSeat
        RemovePeerAndRetire TickPeerMaintenance'
    Get-T3Members HeartStorage 'HeartStorageAuthorityEnabled MsgHeartStorage MsgHeartDeposit MsgHeartWithdraw
        HeartNoGrantee HeartRequestRetryInterval HeartRequestTotalTimeout HeartColdRetryInterval HeartColdBudget
        heartHalfHearts HeartDepositDecision heartTransactions HeartStorageLocalState heartStorageLocalState
        heartLocalHalfHearts heartSlotRevisions PendingHeartRequest pendingHeartRequests heartWithdrawalDebt
        LocalHeartSlot HeartStorageOn HandleHeartWithdrawPacket CurrentHeartOrDropReceipt HeartLedger ResetHeartStorageSlot'
    Get-T3Members HeartStorageDrops 'HeartStorageDropSource heartLastNativeWithdrawTxn HeartStorageDropOrigin
        heartStorageSpawning heartStorageDropSources heartStoragePaidDrops pendingHeartStorageDropSpawns IsHeartStorageDrop'
    Get-T3Members PickupState 'MaxPickupStateBytes PickupStateMinimum PickupState PickupStateEncodedSize
        TryMetronomeLayout TryMetronomeGun EncodePickupState EncodePickupStateCore DecodePickupState DecodePickupStateCore'
    # Keep SharedKeyChimeClaim and NetPickup; the two chime actions aren't on the receipt path.
    Get-T3Members Pickups 'MsgPickupDrop MsgPickupSpawn MsgPickupClaim MsgPickupRemove MsgPickupAck
        MsgPickupDropAck MsgPickupReject MsgPickupRetract PickupHeaderSize PickupSpawnLength PickupDropLength
        PickupRemoveLength PickupClaimLength PickupRetryInterval PickupWaitTtl PickupSpawnRetryLimit
        PickupDropRecoveryInterval PickupOutcomeRecoveryInterval PickupSpawnCapacity PickupOutcomeCapacity
        PickupOutstandingCapacity PickupGrantJournalCapacity PickupDropJournalCapacity DropReceiptWindowSize
        DropReceiptPeerCapacity PickupRetractResendCount PickupRetractResendInterval SharedKeyChimeClaim
        NetPickup LocalDrop PendingDrop PickupOutcome DropReceiptWindow netPickupsById netPickupsByObject
        pendingLocalDrops pendingDrops dropReceiptWindows PickupWireBytes BuildPickupMessage IsCompletePickupStatePacket
        ReadPickupMessage BuildPickupControl SendPendingDrop HandlePickupDrop SendPickupDropReceipt HandlePickupDropAck'
    Get-T3Members World 'WrapWithScope WrapRunPacket'
    Get-T3Members AuthoredAudioCapture 'AuthoredAudioObservationCapacity authoredAudioFastClient AuthoredAudioNameLimit
        AuthoredAudioSourceEnemy AuthoredAudioObservationEvent AuthoredAudioSwitchGroup AuthoredAudioDuckLower
        AuthoredAudioDuckStop AuthoredAudioObservation AuthoredAudioEmitterOwner AuthoredAudioEnemyOwner
        AuthoredAudioGunSource AuthoredAudioGunTenure AuthoredAudioOrigin authoredAudioObservations
        authoredAudioJournal authoredAudioObservationHead authoredAudioPostsInFlight authoredAudioSequence
        authoredAudioObserved authoredAudioCaptureLease authoredAudioCaptureEpoch authoredAudioCaptureFloor
        authoredAudioCaptureWire authoredAudioCaptureReady authoredAudioGunTenures AuthoredAudioCaptureTailState
        audioCaptureTail authoredAudioDuckLowerTenure authoredAudioGunHooksReady authoredAudioGunSwitchReady
        authoredAudioNativePlaybackDepth AuthoredAudioGunPostPrefix AuthoredAudioGunSwitchPrefix AuthoredAudioObserveGunPost
        AuthoredAudioObserveGunSwitch AuthoredAudioPublishGunEvent AuthoredAudioGunSourceOf AuthoredAudioLocalPlayerGun
        AuthoredAudioDuckTenure AuthoredAudioGunObservationValid PublishAuthoredAudioObservation AuthoredAudioGunObject
        AuthoredAudioTenureForEmitter AuthoredAudioTenureForGun AuthoredAudioPrimaryPlayer AuthoredAudioGameManagerObject
        AuthoredAudioPluginLocalSlot AuthoredAudioOriginFloor AuthoredAudioGunSourceCurrent AuthoredAudioValidateGunTenures
        AuthoredAudioObservationAdmitted AuthoredAudioObservationCurrent AuthoredAudioNativeSetSwitch
        AuthoredAudioBeginNativePlayback AuthoredAudioEndNativePlayback CaptureAuthoredAudioOrigin ClearAuthoredAudioCapture'
) -join [Environment]::NewLine

# RouteClientSession also has an envelope branch; only the host branch is in scope.
$r24HostEnvelope = Get-T3Statements (Get-T3Member Session RouteHostSession) 'if:type == MsgWorldEnvelope'
if (!$r24HostEnvelope) { throw 'Missing host envelope entry' }
