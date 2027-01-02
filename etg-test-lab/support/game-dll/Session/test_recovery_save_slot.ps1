param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][string]$RoslynDirectory,
    [string]$HarmonyPath = '',
    [string]$Game = '',
    [switch]$FramingOnly,
    [switch]$CompileOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = (Join-Path $PSScriptRoot '../../../..')
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
if (-not $Out.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a new TEMP directory.' }
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
if ($FramingOnly -and $CompileOnly) { throw 'Choose FramingOnly or CompileOnly, not both.' }
if ($FramingOnly) {
    # This intentionally does not invoke or substitute for the Harmony/runtime cases.
    # The same assertions run in both modes, using the real recovery frame codec.
    . (Join-Path $project 'tools/test_input_index.ps1')
    $index = New-TestInputIndex -SourceDirectory $Source
    $plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
    function Exact([string]$id, [string]$leaf) {
        $member = Get-TestMember -Index $index -Id $id
        if ([IO.Path]::GetFileName($member.Path) -cne $leaf) { throw "Unexpected production owner: $id ($($member.Path))" }
        $member
    }
    $checkpointCodec = Exact 'T:EtgMultiplayer.HostCheckpointCodecAndState' 'EtgMultiplayerHostCheckpointState.cs'
    $null = Exact 'F:EtgMultiplayer.HostCheckpointCodecAndState.MaxCheckpointPlayerBytes' 'EtgMultiplayerHostCheckpointState.cs'
    $alias = Exact "F:$plugin.MaxCheckpointPlayerBytes" 'EtgMultiplayerDifficultyScaling.cs'
    $null = Exact "T:$plugin.CheckpointPlayer" 'EtgMultiplayerDifficultyScaling.cs'
    $null = Exact "T:$plugin.HostCheckpoint" 'EtgMultiplayerDifficultyScaling.cs'
    $null = Exact "T:$plugin.ClientRecoveryJournal" 'EtgMultiplayerRecoveryCompletion.cs'
    $journalCodec = Exact 'T:EtgMultiplayer.ClientJournalCodecPolicy' 'EtgMultiplayerRecoveryJournal.cs'
    $retire = Exact "M:$plugin.RetireSessionRecovery" 'EtgMultiplayerFoyerGate.cs'
    $release = Exact "M:$plugin.ReleaseClientCheckpoint" 'EtgMultiplayerRoomAdmission.cs'
    $flow = Exact 'T:EtgMultiplayer.CheckpointTransferFlow' 'EtgMultiplayerCheckpointTransfer.cs'
    $effect = @($flow.Node.Members | Where-Object { $_.Identifier.ValueText -ceq 'ReleaseClientCheckpoint' })
    $flowSteps = @($effect.Body.Statements | ForEach-Object ToString)
    if ($alias.Source -cnotmatch 'HostCheckpointCodecAndState\.MaxCheckpointPlayerBytes' -or
        $release.Node.Body.Statements.Count -ne 1 -or
        $release.Node.Body.Statements[0].ToString() -cne 'CheckpointTransferFlow.ReleaseClientCheckpoint(CheckpointPort);' -or
        $effect.Count -ne 1 -or $flowSteps.Count -ne 3 -or
        $flowSteps[0] -cne 'port.RememberRelease(port.Client);' -or $flowSteps[1] -cne 'port.Client = null;' -or
        $flowSteps[2] -cnotmatch '^if \(!port\.RecoveryBlocked && !LocalBlocked\(port\)\) port\.Unprotect\(\);$') {
        throw 'Checkpoint limit or release path no longer binds to the current owner'
    }

    # Check the slot-bearing real bodies and their adapters without loading game DLLs.
    function OneCode($type, [string]$name) {
        $members = @($type.Node.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
        if ($members.Count -ne 1) { throw "Missing/ambiguous owner member: $name" }
        ($members[0].DescendantTokens() | ForEach-Object Text) -join ''
    }
    foreach ($pair in @(
        @((OneCode $checkpointCodec EncodeCheckpointPlayer),'writer.Write((byte)player.nativeSaveSlot);'),
        @((OneCode $checkpointCodec DecodeCheckpointPlayer),'player.nativeSaveSlot=(SaveManager.SaveSlot)reader.ReadByte();'),
        @((OneCode $checkpointCodec EncodeHostCheckpoint),'checkpoint.WriteRosterEntry('),
        @((OneCode $checkpointCodec DecodeHostCheckpointBody),'checkpoint.ReadRosterEntry('),
        @((OneCode $journalCodec Encode),'writer.Write((byte)journal.nativeSaveSlot);'),
        @((OneCode $journalCodec Decode),'journal.nativeSaveSlot=(SaveManager.SaveSlot)reader.ReadByte();'),
        @((OneCode $journalCodec ValidateWorld),'journal.nativeSaveSlot<=SaveManager.SaveSlot.D'),
        @((($retire.Node.DescendantTokens() | ForEach-Object Text) -join ''),'clientRecoveryGate.DiscardJournal();')
    )) {
        if (!$pair[0].Contains($pair[1])) { throw "Missing checkpoint/journal owner step: $($pair[1])" }
    }
    $capture = Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name CaptureCheckpointPlayer
    $captureClient = Exact "M:$plugin.CaptureClientJournal" 'EtgMultiplayerRecoveryCompletion.cs'
    if ([IO.Path]::GetFileName($capture.Path) -cne 'EtgMultiplayerDifficultyScaling.cs' -or
        $capture.Source -cnotmatch '\bnativeSaveSlot\s*=\s*SaveManager\.CurrentSaveSlot\b' -or
        $captureClient.Source -cnotmatch '\bnativeSaveSlot\s*=\s*SaveManager\.CurrentSaveSlot\b') {
        throw 'Native slot capture no longer binds to the live adapters'
    }
    $fixturePath = Join-Path $PSScriptRoot '../../../offline/Session/RecoverySaveSlotTests.cs'
    $fixtureIndex = New-TestInputIndex -SourceFiles @($fixturePath) -Defines ETGM_SAVE_SLOT_MANAGED_PROJECTION
    $program = @(
        'using System; using System.Collections.Generic; using System.IO; using System.Text; using System.Security.Cryptography;'
        'namespace EtgMultiplayer { using Port = EtgMultiplayerPlugin.CheckpointTransferAccess; internal static class NpcHostJournalPolicy {'
        foreach ($n in 'RecoveryKind','Format') {
            (Exact "F:EtgMultiplayer.NpcHostJournalPolicy.$n" 'EtgMultiplayerNpcHostJournal.cs').Source
        }
        '}'
        'internal static class CheckpointTransferFlow {'
        'internal abstract class HostBarrier { }' # Only null/non-null is observed by LocalBlocked.
        $effect[0].ToString()
        ($flow.Node.Members | Where-Object { $_.Identifier.ValueText -ceq 'LocalBlocked' }).ToString()
        '} public partial class EtgMultiplayerPlugin {'
        'private sealed class HostCheckpointBarrier : CheckpointTransferFlow.HostBarrier { }'
        'internal sealed class CheckpointSender { }' # No send or packet materialization is entered.
        'private bool recoveryRuntimeEnabled = true, ClientRecoveryBlocked, hostContinuationPending, clientHostResumeRequired;'
        'private int releasedProtection; private void ReleaseRecoveryProtection() { releasedProtection++; }'
        foreach ($n in 'ClientCheckpointBarrier','CheckpointBarrierReleaseCore') {
            (Exact "T:$plugin.$n" 'EtgMultiplayerRoomAdmission.cs').Source
        }
        foreach ($n in 'checkpointRelease','clientCheckpointBarrier') {
            (Exact "F:$plugin.$n" 'EtgMultiplayerRoomAdmission.cs').Source
        }
        foreach ($n in 'hostCheckpointBarrier','CheckpointPort') {
            (Exact "P:$plugin.$n" 'EtgMultiplayerRoomAdmission.cs').Source
        }
        $release.Source
        $access = (Exact "T:$plugin.CheckpointTransferAccess" 'EtgMultiplayerRoomAdmission.cs').Node
        'internal struct CheckpointTransferAccess {'
        foreach ($n in 'owner','CheckpointTransferAccess','Enabled','Host','Client','ContinuationPending','ResumeRequired','RecoveryBlocked','RememberRelease','Unprotect') {
            $node = @($access.Members | Where-Object { $_.Identifier.ValueText -ceq $n -or $_.Declaration.Variables.Identifier.ValueText -ccontains $n })
            if ($node.Count -ne 1) { throw "Expected one CheckpointTransferAccess.$n" }
            $node[0].ToString()
        }
        '}'

        foreach ($n in 'MaxRecoveryBytes','RecoveryMagic','RecoveryFormat','HostCheckpointFormat','ClientJournalFormat') {
            (Exact "F:$plugin.$n" 'EtgMultiplayerRecoveryState.cs').Source
        }
        foreach ($n in 'RecoveryKindNpcHost','NpcHostJournalFormat') {
            (Exact "F:$plugin.$n" 'EtgMultiplayerNpcGunPayment.cs').Source
        }
        (Exact "F:$plugin.RecoveryKindIncome" 'EtgMultiplayerCurrency.cs').Source
        foreach ($n in 'RequireRecovery','RecoveryBodyFormat','PackRecoveryFile','UnpackRecoveryFile') {
            (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $n).Source
        }
        foreach ($n in 'checks','caseNames') {
            (Get-TestMember -Index $fixtureIndex -Id "F:$plugin.$n").Source
        }
        foreach ($n in 'Check','CheckRecoveryFraming','RunRecoveryFramingOnly','RunCheckpointReleaseOnly') {
            (Get-TestMember -Index $fixtureIndex -TypeName $plugin -Kind Method -Name $n).Source
        }
        '} }'
    ) -join [Environment]::NewLine
    # The real DTO contains fields used by the unentered transfer sender.
    Add-Type -TypeDefinition $program -CompilerOptions '/langversion:5','/nowarn:0649'
    $exit = [EtgMultiplayer.EtgMultiplayerPlugin]::RunRecoveryFramingOnly()
    if ($exit -ne 0) { throw 'Managed framing checks failed.' }
    if ([EtgMultiplayer.EtgMultiplayerPlugin]::RunCheckpointReleaseOnly() -ne 0) { throw 'Managed checkpoint release checks failed.' }
    return
}
if (-not $Game) { $Game = Split-Path -Parent $project }
if (-not $HarmonyPath) { $HarmonyPath = Join-Path $Game 'BepInEx/core/0Harmony.dll' }
$HarmonyPath = (Resolve-Path -LiteralPath $HarmonyPath).Path
$null = New-Item -ItemType Directory -Path $Out
$result = [ordered]@{ status = 'INCOMPLETE'; source = $Source; nativeExecution = $false; harmonyExecution = $false;
    boundary = 'Actual projected recovery paths and codecs; native, inventory, NPC, transfer and file I/O are stand-ins.' }
try {
    foreach ($assemblyName in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $RoslynDirectory ($assemblyName + '.dll'))
    }
    . (Join-Path $PSScriptRoot '../../../offline/Session/session_authority_projection.ps1')
    $sources = Get-EtgmSourceFile $Source | Group-Object Name -AsHashTable -AsString
    $authority = Get-SessionAuthorityProjection $sources['EtgMultiplayerSessionAuthorityCore.cs'].DirectoryName
    $order = @{
        BeginHostContinuation = @('checkpoint.players[0].nativeSaveSlot==SaveManager.CurrentSaveSlot',
            'ValidateHostCheckpointAssets(checkpoint);','PersistHostContinuationEpoch(checkpoint,epoch);',
            'ClearPeerState();','sessionAuthority.InstallEpoch(epoch);','EnsureWireSession();',
            'sessionAuthority.RestoreHost();','OnCultistSessionJoinedInFoyer();',
            'sessionAuthority.RestoreHostFloors(checkpoint.floor.generation);','ResetHeartStorageSession();')
        ResetLocalSessionState = @('RetireSessionRecovery();','ClearPeerState();','ClearManualPeer();',
            'wireAdmission.Leave();','sessionAuthority.LeaveSessionFlags();','ResetHeartStorageSession();',
            'sessionAuthority.ClearFloors();','sessionAuthority.ReleaseSlot();')
    }
    $members = @{
        'EtgMultiplayerMod.cs' = @('MaxPeers','sessionFloorFollow','peerFloorMismatchSince','sessionSeedCache')
        'EtgMultiplayerCombat.cs' = @('PlayerRunStats','RoomLedgerShare','StatsRecordSize','StatsIdentityOffset','StatsParticipationOffset',
            'StatsShareSize','StatsMaxShares','StatsSharesSize','StatsMaxCardItems','StatsCardItemsSize','StatsCardItemsTextBytes',
            'StatsCardResourceBytes','StatsCardSize','StatsSharesOffset','StatsCardOffset','StatsFlagDeparted','StatsFlagRetired',
            'StatsMaxHistoryRecords','StatsBytes','StatsIdentityBytes','StatsShareOrder','StatsShareCompare','RoomShareHash',
            'statsSendEquipment','nextStatsSendEquipment','StatsWireEquipment','combatState','combatProgress','WriteRunStatsRecord',
            'WriteRunStatsCard','WriteCardText','ReadCardText','WriteRunStatsShares','ReadRunStatsRecord','CloneRunStats')
        'EtgMultiplayerBlanks.cs' = @('gameplayRunBranchIdentity','GameplayRunBranchIdentityCore')
        'EtgMultiplayerFoyerLobby.cs' = @('lobbyRuleSnapshot')
        'EtgMultiplayerGhostEquipment.cs' = @('hostCommittedRecoveryJournals')
        'EtgMultiplayerMenu.cs' = @('MenuText')
        'EtgMultiplayerPickupState.cs' = @('EquipmentKind','PickupState','PickupStateMinimum','MaxPickupStateBytes',
            'PickupStateEncodedSize','TryMetronomeLayout','TryMetronomeGun','EncodePickupState','EncodePickupStateCore','DecodePickupState','DecodePickupStateCore')
        'EtgMultiplayerSessionAuthorityAccess.cs' = @('pickupWireMap','wireAdmission','wireSessionId','EnsureWireSession',
            'wireSessionHolders','originBindings','localIncarnationId','connectionNonce','DeriveGuid','ReadParticipantId','runIdentityHello','runId','ParticipantForSlot')
        'EtgMultiplayerSteamBridge.cs' = @('steamLobby','SteamHasLobby','SteamIsHostSide','OwnSteamIdValue',
            'SteamIdText','cachedOwnSteamId','cachedOwnSteamIdText')
        'EtgMultiplayerModNetworkHeartbeat.cs' = @('boundPort','requestedSteamBackend','SelectedSteamBackendKind','UseHybridHostTransport','connectionState','link','linkError')
        'EtgMultiplayerGoop.cs' = @('goopState','ResetGoopWireSession')
        'EtgMultiplayerGoopBaseline.cs' = @('baselineReceipts')
        'EtgMultiplayerNpcGunslingTaskRecovery.cs' = @('NpcGunslingPhase','NpcGunslingTask','WriteNpcGunslingTasks','ReadNpcGunslingTasks')
        'EtgMultiplayerNpcShopRecovery.cs' = @('NpcShopPersonal','NpcShopRecovery','NpcShopState','NpcShopSlot',
            'WriteNpcShopPersonal','ReadNpcShopPersonal','WriteNpcShopRecovery','ReadNpcShopRecovery','WriteNpcShopState','ReadNpcShopState')
        'EtgMultiplayerNpcContributions.cs' = @('NpcDebitEvidence','NpcContribution','MaxNpcContributions','SameNpcEquipment',
            'WriteNpcRewardEvidence','ReadNpcRewardEvidence','ValidateNpcRewardGroups','NpcReceiptOperation','WriteNpcContributions','ReadNpcContributions')
        'EtgMultiplayerNpcWinchesterRecovery.cs' = @('NpcWinchesterPhase','NpcWinchesterGame','NpcWinchesterBitCount','WriteNpcWinchesterGames','ReadNpcWinchesterGames')
        'EtgMultiplayerNpcWinchesterChestRecovery.cs' = @('NpcWinchesterChest','NpcWinchesterChestItem','WriteNpcWinchesterChest','ReadNpcWinchesterChest')
        'EtgMultiplayerNpcWinchesterShotsRecovery.cs' = @('NpcWinchesterShot','WriteNpcWinchesterShots','ReadNpcWinchesterShots')
        'EtgMultiplayerVitals.cs' = @('PlayerVitals','VitalsRecordSize','VitalsCoreSize','VitalsEquipBytes',
            'WriteVitalsRecord','WriteVitalsCore','ReadVitalsRecord','ReadVitalsCore','ReadRecoveryVitals','localVitalsCheckpoint','LocalVitalsCheckpointCore')
        'EtgMultiplayerDeathSummaryRegistry.cs' = @('CardItemsText','RecoveryInventoryItems','AddRecoveryItem','ApplyCardItemsText')
        'EtgMultiplayerNpcJailKey.cs' = @('NpcJailKeyId')
        'EtgMultiplayerPickups.cs' = @('PickupGrantJournalCapacity','PickupDropJournalCapacity')
        'EtgMultiplayerModSessionFloorBridge.cs' = @('ResetLocalSessionState')
        'EtgMultiplayerReconnect.cs' = @('InitializeRecovery','RecoverySaveSlotLoadedPostfix','RecoverySlotPath',
            'RefreshRecoverySaveSlot','PrepareClientRecovery','ClearClientInventoryPreparation',
            'RetireClientInventoryPreparation','ClientInventoryPreparationOwnerMatches','ClientInventoryPreparationMatches',
            'RequireClientInventoryPreparation','PrepareRecoveryForFloorLoad','ClientRecoveryHandshake',
            'clientInventoryPreparationInFlight','clientRecoveryReloadRequired','bufferedClientJournal','recoveryFlagSearchFoyer',
            'recoveryFlagSearchJournal','recoveryFlagSearchAt','connectionProcessId','RotateConnectionProcessId','failedClientRecoveryWrites',
            'TryLoadBufferedClientJournal','LoadBufferedClientJournal','TryMatchCrossTransportClientJournal')
        'EtgMultiplayerFoyerGate.cs' = @('RetireSessionRecovery')
        'EtgMultiplayerCrestConversation.cs' = @('CrestRecoverySnapshot','ValidateCrestRecovery','WriteCrestRecovery','ReadCrestRecovery',
            'CaptureCrestRecoveryInventory','CaptureCrestRecovery','CrestOfferingTransaction','crestOfferings','crestBindings','CrestItemToken')
        'EtgMultiplayerCrestState.cs' = @('CrestDoorBinding','CrestDoorOffering')
        'EtgMultiplayerMasteryAchievements.cs' = @('teamMasteryThisRun')
        'EtgMultiplayerHostContinuation.cs' = @('InstallHostCheckpointHooks','InitializeHostCheckpoint',
            'HostCheckpointSlotPath','NextHostContinuationEpoch','PersistHostContinuationEpoch',
            'BeginHostContinuation','EndHostCheckpoint','HandleHostRestoreChunk','ResetClientHostContinuation',
            'CheckpointGenerationFlagPrefix','CheckpointGenerationStatPrefix','bufferedHostCheckpoint','bufferedHostCheckpointVersion',
            'TryLoadBufferedHostCheckpoint','SetHostCheckpointError','finishCheckpointCapture','captureCheckpointLayout','checkpointHandoff','CheckpointDestinationMatches',
            'activeCheckpointNativeRestore','availableHostCheckpoint','clientCheckpointNativeRestore','clientHostCheckpoint',
            'clientHostResumeCompletedEpoch','continuingHostCheckpoint','hostCheckpointError','hostCheckpointNativeRestore',
            'hostCheckpointNoticeUntil','hostCheckpointRetry','hostContinuationPending','hostContinuationPrepared','hostSelectingCharacter',
            'pendingHostCheckpoint','CheckpointNativeRestore','checkpointNativeRestores')
        'EtgMultiplayerRoomAdmission.cs' = @('ReleaseClientCheckpoint','CheckpointBarrierReleaseCore','checkpointRelease',
            'clientCheckpointBarrier','hostCheckpointBarrier','ClientCheckpointBarrier','HostCheckpointBarrier','CheckpointLocalBlocked','CheckpointPort','CheckpointSender','CheckpointReceiver')
        'EtgMultiplayerDifficultyScaling.cs' = @('MaxCheckpointPlayerBytes','CheckpointPlayer','HostCheckpoint','CheckpointNativeContext',
            'CheckpointMaxRecoveryBytes','CheckpointResourcefulRatScene','CheckpointRatSolutionBytes','CheckpointCurrentFormat','CheckpointStableFormat',
            'CheckpointValidPastRoute','CheckpointValidShortcutRoute','CheckpointValidRatSolution','RequirePickupReference','RecoveryPickupKind','CurrentRecoveryPickupMap',
            'ReadCheckpointBytes','WriteCheckpointString','ReadCheckpointString','ReadCheckpointBool',
            'EncodeCheckpointPlayer','DecodeCheckpointPlayer','EncodeHostCheckpoint','DecodeHostCheckpoint',
            'NativeSessionStats','CaptureCheckpointPlayer','DecodeHostCheckpointBody','CheckpointLayoutHash',
            'WriteRecoveryStatsRecord','ReadRecoveryStatsRecord')
        'EtgMultiplayerRecoveryCompletion.cs' = @('RecoveryDrop','ClientRecoveryJournal','ValidateClientJournal','ClientJournalCodecPort',
            'EncodeClientJournal','DecodeClientJournal','CaptureClientJournal','clientRecoveryGate','clientRecoveryRequired','pendingClientJournal','clientRecoveryHandshake',
            'RecoveryJournalBytes','RecoveryJournalWrite','coopRecoveryInteraction','clientRecoveryCompletionGate','ClientRecoveryCompletionGateCore')
        'EtgMultiplayerRecoveryState.cs' = @('MaxRecoveryBytes','RecoveryMagic','RecoveryFormat',
            'ClientInventoryPreparation','ClientInventoryPreparationPhase','CheckRecoveryInventoryQuarantine',
            'recoveryInventoryQuarantine','HostCheckpointFormat','ClientJournalFormat','RecoveryEquipment','WriteRecoveryEquipment',
            'ReadRecoveryEquipment','RecoveryInventory','ValidateRecoveryInventory','EncodeRecoveryInventory','DecodeRecoveryInventory',
            'EncodeRecoveryPickupState','DecodeRecoveryPickupState','RequireRecovery','RecoveryBodyFormat','PackRecoveryFile','UnpackRecoveryFile',
            'clientRecoveryProgress','clientRecoveryApplied','clientRecoveryCompletedEpoch','recoveryProtectedPlayer','recoverySavedPreventDamage',
            'ClientRecoveryPersistInterval','RecoveryPersistSeconds')
        'EtgMultiplayerGunSoulRecovery.cs' = @('GunSoulRecovery','GunSoulPileRecovery','GunSoulBonfireRecovery',
            'WriteGunSoulRecovery','ReadGunSoulRecovery')
        'EtgMultiplayerFloors.cs' = @('FloorDescriptor','ValidPastRoute','ValidShortcutRoute','PastSceneNames','IsPastScene',
            'ResourcefulRatScene','RatSolutionBytes','ValidRatSolution','RatSolutionMatches','FloorWindowState','GameplayRunId','FloorsWireBits','CopyFloorsWire',
            'floorsState','ClearTimedOutFloorGate')
        'EtgMultiplayerCurrency.cs' = @('RecoveryKindIncome')
        'EtgMultiplayerNpcGunPayment.cs' = @('RecoveryKindNpcHost','NpcHostJournalFormat','ValidateNpcTradeEquipment',
            'EncodeNpcTradeEquipment','DecodeNpcTradeEquipment','WriteNpcTradeJournal','ReadNpcTradeJournal','NpcGunPayment')
    }
    # The executable and the metadata gate exercise the same managed owners. Only
    # the metadata gate binds real Steam, UDP, and native scene adapters.
    function Add-SaveSlotRuntimeMembers {
        if ($CompileOnly) {
            $members['EtgMultiplayerDeathSummaryRegistry.cs'] += @('settlementDisplay','settlementPending')
        }
        $members['EtgMultiplayerHeartStorageDrops.cs'] = @('HeartStorageDropSource','IsHeartStorageDrop',
            'heartLastNativeWithdrawTxn','HeartStorageDropOrigin','heartStorageDropSources','heartStoragePaidDrops','pendingHeartStorageDropSpawns')
        $members['EtgMultiplayerHeartStorage.cs'] = @('HeartStorageAuthorityEnabled','heartHalfHearts','heartTransactions',
            'HeartStorageLocalState','heartStorageLocalState','heartLocalHalfHearts','heartSlotRevisions','PendingHeartRequest',
            'pendingHeartRequests','heartWithdrawalDebt','LocalHeartSlot','HeartStorageOn','HeartStorageMirrorToNative',
            'ResetHeartStorageFloor','ResetHeartStorageSession')
        $members['EtgMultiplayerSequentialPasts.cs'] = @('SequentialPastEntry','SavedGunEntry','PreArkLoadoutSnapshot',
            'SequentialPastPhase','SequentialPastTransitionStateCore','SeqPastOverlayPhase','SequentialPastsState',
            'seqPastState','pastTransition','preArkLoadoutSnapshot','seqPastOverlayPhase',
            'PixelatorFadeLockedField','ResetPixelatorForSequentialPastExit','ClearSequentialPastTransitionOverlay','ResetSequentialPastQueue')
        $members['EtgMultiplayerPickups.cs'] += @('PendingDrop','LocalDrop','AcknowledgeDurablePickupGrants',
            'pendingRecoveryPickupAcks','pickupOutcomes','PickupOutcome','SharedKeyChimeClaim','BuildPickupControl','PickupWireBytes','MsgPickupAck')
        $members['EtgMultiplayerWorld.cs'] = @('SendRunPacket','WrapRunPacket','WrapWithScope','MsgWorldEnvelope','WorldEnvelopeSize')
        $members['EtgMultiplayerCrestConversation.cs'] += @('RestoreCrestTransactions','RestoreCrestRecovery','RetainMountedCrestBindings')
        $members['EtgMultiplayerSessionAuthorityAccess.cs'] += @('retiredProjectileOrigins','retiredProjectileOrder','retiredProjectileWire','retiredProjectileEpoch')
        $members['EtgMultiplayerPlayerMeshes.cs'] = @('PlayerMeshIdCursorCore','playerMeshIdCursor')
        $members['EtgMultiplayerReconnect.cs'] += 'ReportClientSaveFailure'
        $members['EtgMultiplayerSessionAuthorityAccess.cs'] += @('identityAdmission','ResetIdentityAnnouncements',
            'localOriginBinding','LocalOriginBinding','RemoteIdentityAdmitted','ProtocolRevision','MsgHello')
        $members['EtgMultiplayerSession.cs'] = @('associatedMeshOfferAttempt','rosterAnnouncements','remotePlayers','lastRosterEpoch',
            'StampSessionOffer','HelloBoundVisualPages','BoundSessionLayoutMask','nativeLeaveSendsBlocked')
        $members['EtgMultiplayerFloors.cs'] += @('clientLoadingFloor','floorArrival')
        $members['EtgMultiplayerPastScene.cs'] = @('hostSeqTransitionPackets')
        if ($CompileOnly) { $members['EtgMultiplayerPastScene.cs'] += @('pastSceneArk','hostEndingWatchdogActive') }
        $members['EtgMultiplayerMod.cs'] += @('lastFollowedFloor','BuildPacket','WritePacketHeader','Magic','PacketSize',
            'MsgSlotAssign','localSessionLeftNatively','packetsOut')
        $members['EtgMultiplayerReconnect.cs'] += @('CompleteClientRecoveryWrite','RetryFailedClientRecoveryWrite','ReconnectTailState',
            'reconnectTailState','clientRecoveryDirty','clientRecoveryWrites','RecoveryHandshakeNonceOffset','ClientRecoveryHandshakeMatches',
            'ClientRecoveryHandshakeCurrent','RecoveryHandshakeOwnerReady')
        if ($CompileOnly) {
            $members['EtgMultiplayerRecoveryState.cs'] += @('recoveryFileWriter','WriteRecoveryFileCore')
        } else {
            # No native input lock exists in this fixture, but its owning cleanup is still real.
            $members['EtgMultiplayerSequentialPasts.cs'] += @('seqPastInputLocked','ReleaseSequentialPastInputLockOnly')
        }
        $members['EtgMultiplayerHostContinuation.cs'] += 'clientHostTransfer'
        $members['EtgMultiplayerCurrency.cs'] += @('currencyState','IncomePersistRetrySeconds','IncomePersistMaxAttempts','AckDurable',
            'MsgCoinGrantAck','CoinGrantAckPacketSize','CoinNativeWords')
        $members['EtgMultiplayerRecoveryCompletion.cs'] += @('WaitForIncomeRecoveryWrite','IncomeBranch')
        $members['EtgMultiplayerBlanks.cs'] += 'CurrentBranchId'
        $members['EtgMultiplayerCoinAttract.cs'] = @('SendIncomeAck','CurrencyClaims','CoinAttractLocalState','coinAttractLocalState')
        $members['EtgMultiplayerCultistSelection.cs'] = @('OnCultistSessionJoinedInFoyer','OnCultistSessionLeftInFoyer',
            'cultistOnlineFoyerApplied','cultistOnlineFoyerInstance')
        if ($CompileOnly) {
            $members['EtgMultiplayerCultistSelection.cs'] += @('FindCultistFoyerFlag','GetOrAddCultistAdapter',
                'cachedCultistFoyerFlag','activeCharacterSelectIteratorRef','TryInsertCultistIntoActiveCharacterSelect','IsOnlineCultistSelectionActive')
            $members['EtgMultiplayerSteamBridge.cs'] += @('BeginSteamHostListener','steamSocketsRoomPolicy',
                'steamSocketsNative','steamSocketsContextToken','steamSocketsFailure','SteamSocketsVirtualPort',
                'steamSocketsOperation','SteamSocketsBackendReady','steamBridgeState')
            $members['EtgMultiplayerHostContinuation.cs'] += @('steamBackendTransportSlots','steamTransport',
                'steamSocketsTransport','InstallSteamTransport','SelectedSteamTransportInstance')
            $members['EtgMultiplayerModNetworkHeartbeat.cs'] += @('ActiveSteamTransportCapability','TransportName','sessionUdp','udpTransport')
            $members['EtgMultiplayerFoyerBossRush.cs'] = @('steamDirectory','IsSteamControlPeer')
            $members['EtgMultiplayerSteamBridge.cs'] += 'steamLobbyId'
        }
        $members['EtgMultiplayerModNetworkHeartbeat.cs'] += @('TransportKind','hostTransportSelection',
            'boundReceiveTransport','activeTransport','peers','connectionGenerationCounter')
        $members['EtgMultiplayerChallengeRoomTransport.cs'] = @('receiveFlow','ClearDeferredDatagrams','sendFlow','stateCoalescer','SendTo','TrySendTo')
        $members['EtgMultiplayerFoyerLobby.cs'] += @('lobbyRemovedSteamIds','lobbyReturning','lobbyReadiness','lobbyStage','lobbyHolds','LobbySeatHeld')
        $members['EtgMultiplayerSessionAuthorityAccess.cs'] += 'OccupiedRunSeats'
        $members['EtgMultiplayerBlankBossCap.cs'] = @('blankBossCap','pendingBlankBossCap','BlankBossCapTailState',
            'blankBossCapTailState','ResetBlankBossCapForNewRun')
        $members['EtgMultiplayerPersonalGunSelect.cs'] = @('personalGunSelectSources')
        $members['EtgMultiplayerProfiler.cs'] = @('profileClock','profileEnabled','profilerState','ProfileSend')
        $members['EtgMultiplayerPerfSwitches.cs'] = @('NotePeerTrace')
        $members['EtgMultiplayerModNetworkHeartbeat.cs'] += @('LinkTraceEntry','LinkTraceSize')
        $members['EtgMultiplayerModEnemyLifecycle.cs'] = @('enemyReplicaAdmission')
        if ($CompileOnly) {
            $members['EtgMultiplayerGhostEquipment.cs'] += @('midRunGhostWait','MidRunJoin','MidRunPort','MidRunJoinAllowedInCurrentScene')
            $members['EtgMultiplayerFloors.cs'] += 'hostFloorLoading'
            $members['EtgMultiplayerMinigameAuthority.cs'] = @('minigameAuthority','minigameRuntime','parallelPunchoutLocal',
                'parallelPunchoutActiveSessionId','IsParallelPunchoutActive')
        }
        $members['EtgMultiplayerLifecycle.cs'] = @('coopLifeReplication')
        $members['EtgMultiplayerDifficultyScaling.cs'] += @('checkpointCodecAndState','ApplyContinuationRunDifficulty')
        $members['EtgMultiplayerRecoveryCompletion.cs'] += @('DurableActiveItemOrdinal','CaptureActiveItemOrdinalReservation')
        $members['EtgMultiplayerActiveEffects.cs'] = @('activeEffectsState')
        $members['EtgMultiplayerWorldLoot.cs'] = @('personalSlotSeenPickups')
        $members['EtgMultiplayerPersonalLootDedup.cs'] = @('recordedSlotEquipment','RecordPersonalSlotEquipmentText','coinNamespaceInstall','StampCoinPacket')
    }
    Add-SaveSlotRuntimeMembers
    # Reset and host checkpoint import both use the live ledger, including the pre-405 wallet migration.
    $members['EtgMultiplayerSharedKeys.cs'] = @('sharedKeyLedger','sharedKeyRun','sharedKeyFloor',
        'sharedKeyVersion','sharedKeyMirrorApplying','sharedKeyTransactionIds','SharedKeyTransactionIdCore',
        'SharedKeysActive','ApplySharedKeyMirror','ClearSharedKeyFloorState','ResetSharedKeysForNewRun',
        'ImportSharedKeyCheckpoint','SharedKeySnapshot','BroadcastSharedKeySnapshot','SharedKeysLocalState',
        'sharedKeysLocalState','SharedKeyCastle','SharedKeyStock','SharedKeyOrder','SharedKeyLease',
        'sharedKeyOrders','sharedKeyLeases','sharedKeyReplaying','SharedKeyCheckStock','SharedKeyAvailability')
    $members['EtgMultiplayerShrines.cs'] = @('SharedShrineKeys','sharedKeyShrines','shrineRollContext','ShrineSharedKeyRollContextCore')
    $members['EtgMultiplayerDifficultyScaling.cs'] += @('runFloorDifficulty','activeFloorDifficultyRules','GetActiveFloorDifficultyRules')
    $members['EtgMultiplayerSessionAuthorityAccess.cs'] += 'RecoveryIdentityMatches'
    $members['EtgMultiplayerModSessionFloorBridge.cs'] += @('ModSessionFloorBridgeTailState','modSessionFloorBridgeTailState',
        'clientJournalRestores','clientJournalRestoreGuard','clientJournalRestoreActive','ClientJournalRestoreCommitted')
    $members['EtgMultiplayerTeleporterEye.cs'] = @('TeleporterPositionTicket')
    # Compile the genuine codec owners as separate units, with their namespace aliases intact.
    $units = @(
        'EtgMultiplayerHostCheckpointState.cs','EtgMultiplayerRecoveryJournal.cs',
        'EtgMultiplayerRecoveryPickupRefs.cs','EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatEquipmentRefs.cs',
        'EtgMultiplayerDifficultyRules.cs','EtgMultiplayerDifficultyWire.cs','EtgMultiplayerCompatCatalogHello.cs',
        'EtgMultiplayerDifficultyRun.cs','EtgMultiplayerNpcHostJournal.cs','EtgMultiplayerCrestOfferingWire.cs',
        'CoinWire.cs','PickupWire.cs','EtgMultiplayerTeamEntryWire.cs',
        'EtgMultiplayerCrestRecovery.cs','EtgMultiplayerShrineMeta.cs','EtgMultiplayerCrestBindingCore.cs',
        'BossRushRoutes.cs','EtgMultiplayerHostCheckpointHandoffCore.cs','EtgMultiplayerClientRecoveryGateCore.cs',
        'EtgMultiplayerCheckpointDeflate.cs','EtgMultiplayerCompatCustomFloor.cs','EtgMultiplayerWireSessionAdmissionIdentityCore.cs',
        'EtgMultiplayerSessionFloorFollowStateCore.cs','NpcTradeLedger.cs',
        'EtgMultiplayerRecoveryPickupState.cs','EtgMultiplayerRecoveryRecordRefs.cs',
        'EtgMultiplayerVitalsEquipmentWire.cs','EtgMultiplayerMeterWire.cs','EtgMultiplayerProjectileWire.cs','EtgMultiplayerNpcRewardReceipt.cs',
        'EtgMultiplayerRunIdentityHelloStateCore.cs','EtgMultiplayerConnectionStateCore.cs',
        'EtgMultiplayerCoopRecoveryInteractionCore.cs','EtgMultiplayerLobbyRules.cs','EtgMultiplayerUdpConnectTarget.cs'
    )
    if ($CompileOnly) {
        $units += @('EtgMultiplayerTransport.cs','EtgMultiplayerTransportPolicy.cs','EtgMultiplayerSteamTransport.cs',
            'EtgMultiplayerSteamSocketsTransport.cs','EtgMultiplayerSteamSocketsNative.cs',
            'EtgMultiplayerSteamBackendTransportSlotsCore.cs','EtgMultiplayerSteamRoomDispositionCore.cs','SteamSocketsRoomPolicy.cs',
            'EtgMultiplayerHostTransportSelectionCore.cs','EtgMultiplayerHybridTransport.cs','EtgMultiplayerUdpTransport.cs',
            'EtgMultiplayerSessionUdpTransportOwnerCore.cs','EtgMultiplayerSteamLobby.cs','EtgMultiplayerSteamParticipantBindings.cs',
            'EtgMultiplayerSteamRoomDirectoryVisibilityCore.cs','EtgMultiplayerLobbyReadinessCore.cs',
            'EtgMultiplayerBlankBossCapCore.cs','EtgMultiplayerMinigameAuthorityState.cs','EtgMultiplayerMinigameAuthorityWire.cs',
            'EtgMultiplayerParallelPunchoutState.cs','EtgMultiplayerStateCoalesce.cs','EtgMultiplayerPacketSlice.cs',
            'EtgMultiplayerRecoveryFileWriter.cs','EtgMultiplayerIdentityRosterCore.cs','EtgMultiplayerRosterAnnouncementLedgerCore.cs',
            'EtgMultiplayerCultistSelectionRules.cs','EtgMultiplayerPastSceneWire.cs','EtgMultiplayerIncomeBaselinePersistenceCore.cs',
            'EtgMultiplayerPastSceneVisual.cs','EtgMultiplayerSceneAssetCache.cs',
            'EtgMultiplayerHeartStorageWire.cs','EtgMultiplayerFloorArrivalHandoffCore.cs')
    } else {
        # No UDP, Steam, native scene adapter, or disk writer sink is linked to this executable.
        $units += @('EtgMultiplayerTransport.cs','EtgMultiplayerTransportPolicy.cs','EtgMultiplayerHybridTransport.cs',
            'EtgMultiplayerHostTransportSelectionCore.cs','EtgMultiplayerStateCoalesce.cs','EtgMultiplayerPacketSlice.cs',
            'EtgMultiplayerBlankBossCapCore.cs','EtgMultiplayerLobbyReadinessCore.cs','EtgMultiplayerRecoveryFileWriter.cs',
            'EtgMultiplayerIdentityRosterCore.cs','EtgMultiplayerRosterAnnouncementLedgerCore.cs','EtgMultiplayerCultistSelectionRules.cs',
            'EtgMultiplayerIncomeBaselinePersistenceCore.cs','EtgMultiplayerSceneAssetCache.cs','EtgMultiplayerHeartStorageWire.cs',
            'EtgMultiplayerFloorArrivalHandoffCore.cs')
    }
    function UnitPath([string]$leaf) {
        if ($sources[$leaf].Count -ne 1) { throw "Expected one production codec unit: $leaf" }
        $sources[$leaf][0].FullName
    }
    $unitPaths = @(foreach ($leaf in $units) { UnitPath $leaf })
    function OwnerNodes([string]$leaf) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((UnitPath $leaf))).
            GetRoot().Members[0].Members
    }
    $crestOwner = @(OwnerNodes 'EtgMultiplayerCrestOffering.cs' | Where-Object { $_.Identifier.ValueText -ceq 'CrestOfferingCoordinator' })
    $crestBase = @($crestOwner.Members | Where-Object { $_.Identifier.ValueText -ceq 'RecoverySnapshot' })
    if ($crestOwner.Count -ne 1 -or $crestBase.Count -ne 1) { throw 'Expected real CrestOfferingCoordinator.RecoverySnapshot' }
    $crestNames = @('RecoverySnapshot','Transaction','CaptureTransactions','RestoreTransactions')
    $crestMembers = @(foreach ($name in $crestNames) {
        $node = @($crestOwner[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
        if ($node.Count -ne 1) { throw "Missing CrestOfferingCoordinator.$name" }
        $node[0].ToString()
    })
    $ownerProjection = 'namespace EtgMultiplayer { internal static class CrestOfferingCoordinator {' +
        ($crestMembers -join [Environment]::NewLine) + '} }'
    # This lifecycle fixture never dispatches a transport packet; retain recovery state and transitions.
    $progress = @(OwnerNodes 'EtgMultiplayerClientRecoveryProgressCore.cs' | Where-Object { $_.Identifier.ValueText -ceq 'ClientRecoveryProgressCore' })
    if ($progress.Count -ne 1) { throw 'Expected real ClientRecoveryProgressCore' }
    $progressMembers = $progress[0].Members
    $dispatch = @($progressMembers | Where-Object { $_.Identifier.ValueText -ceq 'DispatchPendingHandshake' })
    if ($dispatch.Count -ne 1) { throw 'Expected one unentered transport dispatcher' }
    $ownerProjection += [Environment]::NewLine + 'namespace EtgMultiplayer {' +
        $progress[0].WithMembers($progressMembers.Remove($dispatch[0])).ToString() + '}'
    function DirectMembers($type, [string[]]$names) {
        foreach ($name in $names) {
            $nodes = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
            if ($nodes.Count -ne 1) { throw "Missing/ambiguous $($type.Identifier.ValueText).$name" }
            $nodes[0].ToString()
        }
    }
    # Keep the real read-only Steam lobby views and session namespace transition.
    # The compile-only seam deliberately cannot execute any Steam or game adapter.
    $steamLobbyOwner = @(OwnerNodes 'EtgMultiplayerSteamLobby.cs' | Where-Object { $_.Identifier.ValueText -ceq 'SteamLobbySession' })
    $identityOwner = @(OwnerNodes 'EtgMultiplayerIdentity.cs' | Where-Object { $_.Identifier.ValueText -ceq 'ParticipantIdentityFlow' })
    $identityAccess = @(OwnerNodes 'EtgMultiplayerSessionAuthorityAccess.cs' | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    $identityPort = @($identityAccess.Members | Where-Object { $_.Identifier.ValueText -ceq 'ParticipantIdentityPort' })
    $identityProtocol = @(OwnerNodes 'EtgMultiplayerProtocol.cs' | Where-Object { $_.Identifier.ValueText -cin 'OriginBindingTable','WireSessionKey' })
    if ($steamLobbyOwner.Count -ne 1 -or $identityOwner.Count -ne 1 -or $identityPort.Count -ne 1 -or $identityProtocol.Count -ne 2) {
        throw 'Expected real lobby and wire-session owners'
    }
    $ownerProjection += [Environment]::NewLine + (@(
        'namespace EtgMultiplayer {'
        if (!$CompileOnly) {
            'public sealed class SteamLobbySession {'
            DirectMembers $steamLobbyOwner[0] @('currentLobbyId','CurrentLobbyId','HostSteamIdValue')
            '}'
        }
        'internal sealed class ParticipantIdentityFlow {'
        DirectMembers $identityOwner[0] @('DeriveGuid','BeginWireSession','EnsureWireSession','ReadParticipantId')
        DirectMembers $identityOwner[0] @('OccupiedRunSeats','ParticipantSlotReserved','LocalOriginBinding','EnsureLocalIncarnation','ProtocolRevision','MsgHello','RecoveryIdentityMatches','ParticipantForSlot')
        '}'
        $identityProtocol
        'public partial class EtgMultiplayerPlugin { internal struct ParticipantIdentityPort {'
        DirectMembers $identityPort[0] @('owner','ParticipantIdentityPort','wireSessionId','ResetGoopWireSession','wireAdmission',
            'participantId','boundPort','wireSessionHolders','originBindings','localIncarnationId','connectionNonce','LogBoth')
        DirectMembers $identityPort[0] @('sessionStarted','participants','peers','MaxPeers','LobbySeatHeld',
            'IsClient','localOriginBinding','remotePlayers','runId','sessionEpoch','mySlot','hosting')
        '} } }'
    ) -join [Environment]::NewLine)
    # Project the state actually reset by EnsureWireSession, not a second state
    # machine or an empty reset. The receipt's packet sender is outside this path.
    function CodecOwner([string]$leaf,[string]$name) {
        $nodes = @(OwnerNodes $leaf | Where-Object { $_.Identifier.ValueText -ceq $name })
        if ($nodes.Count -ne 1) { throw "Expected exact owner $name in $leaf" }
        $nodes[0]
    }
    $combatHost = CodecOwner 'EtgMultiplayerCombat.cs' 'EtgMultiplayerPlugin'
    $combatStats = @($combatHost.Members | Where-Object { $_.Identifier.ValueText -ceq 'CombatState' })
    if ($combatStats.Count -ne 1) { throw 'Expected exact CombatState owner for the stats share scratch' }
    $floorHost = CodecOwner 'EtgMultiplayerFloors.cs' 'EtgMultiplayerPlugin'
    $floorState = @($floorHost.Members | Where-Object { $_.Identifier.ValueText -ceq 'FloorsState' })
    $timedGate = @($floorHost.Members | Where-Object { $_.Identifier.ValueText -ceq 'TimedOutFloorGate' })
    if ($floorState.Count -ne 1 -or $timedGate.Count -ne 1) { throw 'Expected timed-out floor gate and owning state' }
    $floorWire = @($floorHost.Members | Where-Object {
        $_.Identifier.ValueText -ceq 'WriteFloorsWire' -and $_.ParameterList.Parameters.Count -eq 3 -and
        $_.ParameterList.Parameters[2].Type.ToString() -ceq 'uint'
    })
    if ($floorWire.Count -ne 1) { throw 'Expected the real uint floor writer' }
    $ownerProjection += [Environment]::NewLine + (@(
        'namespace EtgMultiplayer { internal static class EnvelopeCodec {'
        DirectMembers (CodecOwner 'EtgMultiplayerProtocol.cs' 'EnvelopeCodec') @('ReadGuid')
        DirectMembers (CodecOwner 'EtgMultiplayerProtocol.cs' 'EnvelopeCodec') @('cachedWireSessionId','wireSessionIdBytes','Write','WriteInto')
        '}'
        (CodecOwner 'EtgMultiplayerFoyerLobby.cs' 'LobbyRuleSnapshotCore').ToString()
        (CodecOwner 'EtgMultiplayerDeferredRewardLedger.cs' 'DeferredRewardDeliveryState').ToString()
        'internal static class StatsEquipmentPageTransfer {'
        DirectMembers (CodecOwner 'EtgMultiplayerStatsEquipment.cs' 'StatsEquipmentPageTransfer') @('WireText')
        '} internal sealed class CombatReplicationProgressCore {'
        DirectMembers (CodecOwner 'EtgMultiplayerCombatReplicationProgressCore.cs' 'CombatReplicationProgressCore') @('statsRevision','BeginHostContinuation')
        '} public partial class EtgMultiplayerPlugin {'
        $floorWire[0].ToString()
        $timedGate[0].ToString()
        'private sealed class FloorsState {'
        DirectMembers $floorState[0] @('timedOutFloorGate','timedOutFloorSuppressLogged')
        '} private sealed class CombatState {'
        DirectMembers $combatStats[0] @('statsShareScratch')
        '} } }'
    ) -join [Environment]::NewLine)
    $vitalsHost = CodecOwner 'EtgMultiplayerVitals.cs' 'EtgMultiplayerPlugin'
    $equipmentReaders = @($vitalsHost.Members | Where-Object {
        $_.Identifier.ValueText -ceq 'ReadRecoveryEquipmentText' -and $_.ParameterList.Parameters.Count -eq 3
    })
    if ($equipmentReaders.Count -ne 1) { throw 'Expected the catalog-aware equipment reader' }
    $ownerProjection += [Environment]::NewLine + 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
        $equipmentReaders[0].ToString() + '} }'
    $goopState = CodecOwner 'EtgMultiplayerGoopState.cs' 'EtgMultiplayerGoopState'
    $goopCapture = CodecOwner 'EtgMultiplayerGoopCaptureReplayCore.cs' 'GoopCaptureReplayCore'
    $goopRepair = CodecOwner 'EtgMultiplayerGoopRepairWatermarkCore.cs' 'GoopRepairWatermarkCore'
    $goopReceipts = CodecOwner 'EtgMultiplayerGoopBaselineReceiptCore.cs' 'GoopBaselineReceiptCore'
    $appliedReceipt = @($goopReceipts.Members | Where-Object { $_.Identifier.ValueText -ceq 'AppliedReceipt' })[0]
    $buildApplied = @($appliedReceipt.Members | Where-Object { $_.Identifier.ValueText -ceq 'BuildPacket' })
    if ($buildApplied.Count -ne 1) { throw 'Expected the independent Goop receipt builder' }
    $ownerProjection += [Environment]::NewLine + (@(
        'namespace EtgMultiplayer { internal sealed class EtgMultiplayerGoopState {'
        DirectMembers $goopState @('Capture','Repair','appliedGoopOpIds','appliedGoopOpOrder')
        '} internal sealed class GoopCaptureReplayCore {'
        DirectMembers $goopCapture @('nextGoopOpId','goopNextExpectedOpId','appliedGoopOpPrefix','goopCutApplied',
            'goopSequence','appliedGoopSequence','hasAppliedGoopSequence','ResetOpIds','ResetWireSequences','ForgetLiveSequence')
        '} internal sealed class GoopRepairWatermarkCore {'
        DirectMembers $goopRepair @('goopRepairResidualPending','DiscardResidual')
        '} internal sealed class GoopBaselineReceiptCore {'
        $appliedReceipt.WithMembers($appliedReceipt.Members.Remove($buildApplied[0])).ToString()
        DirectMembers $goopReceipts @('hostGoopBaselineId','goopBaselineAppliedReceipt','ResetHostSession','ForgetApplied')
        '}'
        (CodecOwner 'EtgMultiplayerNpcShopRecovery.cs' 'NpcShopBelloState').ToString()
        '}'
    ) -join [Environment]::NewLine)
    function Get-SaveSlotRuntimeOwners {
        $ownerProjection = ''
        $pastOwner = CodecOwner 'EtgMultiplayerSequentialPasts.cs' 'EtgMultiplayerPlugin'
        $pastScope = @($pastOwner.Members | Where-Object { $_.Identifier.ValueText -ceq 'SeqPastSuppressionScope' })
        $pickupOwner = CodecOwner 'EtgMultiplayerPickups.cs' 'EtgMultiplayerPlugin'
        $destroyPickup = @($pickupOwner.Members | Where-Object {
            $_.Identifier.ValueText -ceq 'DestroyGroundPickup' -and $_.ParameterList.Parameters.Count -eq 2
        })
        if ($pastScope.Count -ne 1 -or $destroyPickup.Count -ne 1) { throw 'Expected real past suppression scope and pickup destruction boundary' }
        $ownerProjection += [Environment]::NewLine + (@(
            'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private sealed class SeqPastSuppressionScope {'
            DirectMembers $pastScope[0] @('active','suppressedRenderers','suppressedBehaviours','ReleaseWithoutRestore')
            '}'
            $destroyPickup[0].ToString()
            # Only game-operation boundaries stand in here; compile mode does not execute any of them.
            'private void DestroyGroundPickup(PickupObject pickup, string reason, DebrisObject debris) { throw new InvalidOperationException("Native pickup destruction is not an offline operation."); }'
            'private void StopCoroutine(UnityEngine.Coroutine task) { throw new InvalidOperationException("Native coroutine stop is not an offline operation."); }'
            if ($CompileOnly) {
                'private void ReleaseSequentialPastInputLockOnly() { throw new InvalidOperationException("Native input release is not an offline operation."); }'
            }
            '} }'
        ) -join [Environment]::NewLine)
        $identityAccessOwner = CodecOwner 'EtgMultiplayerSessionAuthorityAccess.cs' 'EtgMultiplayerPlugin'
        $identityAccessType = @($identityAccessOwner.Members | Where-Object {$_.Identifier.ValueText -ceq 'IdentityAnnouncementAccess'})
        $peerDeclaration = @((CodecOwner 'EtgMultiplayerModNetworkHeartbeat.cs' 'EtgMultiplayerPlugin').Members |
            Where-Object {$_.Identifier.ValueText -ceq 'Peer'})
        if ($identityAccessType.Count -ne 1 -or $peerDeclaration.Count -ne 1) { throw 'Expected real identity port and Peer owner' }
        $ownerProjection += [Environment]::NewLine + (@(
            'namespace EtgMultiplayer { using Peer = EtgMultiplayerPlugin.Peer; using Access = EtgMultiplayerPlugin.IdentityAnnouncementAccess; internal sealed class SettlementScoreboard {'
            DirectMembers (CodecOwner 'EtgMultiplayerScoreboard.cs' 'SettlementScoreboard') @('pending','Pending')
            '} internal sealed partial class EtgMultiplayerCurrencyState {'
            DirectMembers (CodecOwner 'EtgMultiplayerCurrencyState.cs' 'EtgMultiplayerCurrencyState') @(
                'walletPersistAfterLocalChange','coinIncomeProgress','incomeBaselinePersistence','incomeRecoveryWrite','incomePersistAttempts',
                'writingIncomePayload','failedIncomeJournalPath','failedIncomeJournalBranch','writingIncomeWallet','writingIncomeBranch',
                'writingIncomeCommit','writingIncomeCumulative','incomePersistFailures','incomePersistWrites','incomePersistPending',
                'incomeBranchAuthority','incomeAcksSent')
            '} internal sealed class CoinIncomeProgressCore {'
            DirectMembers (CodecOwner 'EtgMultiplayerCoinIncomeProgressCore.cs' 'CoinIncomeProgressCore') @(
                'incomePersistPending','incomePersistInFlight','incomePersistAttempts','persistCommitSeq','persistCumulative',
                'IncomePersistPending','IncomePersistAttempts','EndPersist','RecordPersistFailure','RecordPersistSuccess',
                'QueuePersist','ReconcilePersist','CaptureWatermark')
            '}'
            (CodecOwner 'EtgMultiplayerIncome.cs' 'PersistState').ToString()
            (CodecOwner 'EtgMultiplayerIncome.cs' 'WalletApplication').ToString()
            $income = CodecOwner 'EtgMultiplayerCurrencyDurability.cs' 'IncomeJournalDurability'
            $incomePort = @($income.Members | Where-Object { $_.Identifier.ValueText -ceq 'IPort' })
            $incomeHost = @( (CodecOwner 'EtgMultiplayerRecoveryCompletion.cs' 'EtgMultiplayerPlugin').Members |
                Where-Object { $_.Identifier.ValueText -ceq 'IncomeJournalPort' } )
            if ($incomePort.Count -ne 1 -or $incomeHost.Count -ne 1) { throw 'Expected genuine income journal port owners' }
            $waitMembers = @('Now','RetrySeconds','MaxAttempts','Client','LocalWallet','Done','Wait','Log','Ack')
            'internal static class IncomeJournalDurability { internal interface IPort {'
            DirectMembers $incomePort[0] $waitMembers
            '}'
            DirectMembers $income @('WaitForIncomeRecoveryWrite','CompleteIncomeRecoveryWrite')
            '} public partial class EtgMultiplayerPlugin { private struct IncomeJournalPort : IncomeJournalDurability.IPort {'
            DirectMembers $incomeHost[0] (@('owner','IncomeJournalPort') + $waitMembers)
            '} }'
            'internal sealed class CoinNamespaceInstallCore {'
            DirectMembers (CodecOwner 'EtgMultiplayerCoinNamespace.cs' 'CoinNamespaceInstallCore') @(
                'coinNamespace','Active','CoinNamespaceBytes','CoinNamespaceWrite64','StampCoinPacket')
            '}'
            (CodecOwner 'EtgMultiplayerIdentityAnnouncements.cs' 'IdentityAnnouncementCursor').ToString()
            'internal static class IdentityAnnouncementAdmission {'
            DirectMembers (CodecOwner 'EtgMultiplayerIdentityAnnouncements.cs' 'IdentityAnnouncementAdmission') @(
                'State','IdentityAnnouncementSequenceCore','ContextCurrent','Current','Admitted')
            '} public partial class EtgMultiplayerPlugin { internal struct IdentityAnnouncementAccess {'
            DirectMembers $identityAccessType[0] @('owner','IdentityAnnouncementAccess','State','Wire','Epoch','Client','Hosting',
                'LocalSlot','LocalBinding','Host','Peers','Players','Announcements','RosterEpoch')
            '} internal sealed partial class Peer {'
            DirectMembers $peerDeclaration[0] @('handle','originBinding','connectionGeneration','transportRecoveryPending','contentVerified',
                'associatedMeshes','marker77Wire','marker77Binding','marker77Handle',
                'lastTxAt','trace','traceWrites','datagramsSentTo')
            '} } }'
            # This real adapter consumes native Foyer event delegates. Its parameter's
            # PlayerController must be the installed metadata type, not the save-slot fixture.
            if ($CompileOnly) {
                'namespace EtgMultiplayer { using PlayerController = InstalledGame::PlayerController; using GameManager = InstalledGame::GameManager;'
                (CodecOwner 'EtgMultiplayerCultistSelection.cs' 'CultistFoyerSelectionAdapter').ToString()
                '}'
            }
        ) -join [Environment]::NewLine)
        $claimOwner = CodecOwner 'EtgMultiplayerCoinAttract.cs' 'EtgMultiplayerPlugin'
        $claimPort = @($claimOwner.Members | Where-Object { $_.Identifier.ValueText -ceq 'CurrencyClaimPort' })
        if ($claimPort.Count -ne 1) { throw 'Expected one real currency claim ACK port' }
        $ownerProjection += [Environment]::NewLine + (@(
            'namespace EtgMultiplayer { using Port = EtgMultiplayerPlugin.CurrencyClaimPort; using CoinWords = EtgMultiplayerPlugin.CoinNativeWords;'
            'internal sealed class CurrencyClaimCoordinator {'
            DirectMembers (CodecOwner 'EtgMultiplayerCurrencyClaims.cs' 'CurrencyClaimCoordinator') @('SendIncomeAck')
            '} public partial class EtgMultiplayerPlugin { internal struct CurrencyClaimPort {'
            DirectMembers $claimPort[0] @('owner','CurrencyClaimPort','State','ManualPeer','LocalSlot','IsClient','Started',
                'StampCoinPacket','SendRunPacket','IncomeBranch','LocalWallet','CoinGrantAckPacketSize','MsgCoinGrantAck',
                'ProtocolRevision','Magic')
            '} } }'
        ) -join [Environment]::NewLine)
        $heartbeatHost = CodecOwner 'EtgMultiplayerModNetworkHeartbeat.cs' 'EtgMultiplayerPlugin'
        $binding = @($heartbeatHost.Members | Where-Object {$_.ExplicitInterfaceSpecifier -and $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'IHostTransportBinding'})
        if ($binding.Count -ne 3 -or @($binding | Where-Object {
            $_ -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -or
            $_.Identifier.ValueText -cnotin 'Udp','ListenFailed','Active'
        }).Count -ne 0 -or @($binding.Identifier.ValueText | Sort-Object -Unique).Count -ne 3) {
            throw 'Expected exact UDP, readiness and active binding properties'
        }
        $receive = CodecOwner 'EtgMultiplayerModReceivePump.cs' 'DatagramReceiveFlow'
        $challenge = CodecOwner 'EtgMultiplayerChallengeRoomTransport.cs' 'EtgMultiplayerPlugin'
        $receiveOpcode=@($challenge.Members | Where-Object { $_.Identifier.ValueText -ceq 'ReceiveOpcode' })
        $readInner=@($receive.Members | Where-Object { $_.Identifier.ValueText -ceq 'InnerTypeOf' })
        $forwardInner=@($challenge.Members | Where-Object { $_.Identifier.ValueText -ceq 'InnerTypeOf' -and $_.ParameterList.Parameters.Count -eq 1 })
        $profilerType=@( (CodecOwner 'EtgMultiplayerProfiler.cs' 'EtgMultiplayerPlugin').Members | Where-Object { $_.Identifier.ValueText -ceq 'ProfilerState' })
        if ($receiveOpcode.Count -ne 1 -or $readInner.Count -ne 2 -or $forwardInner.Count -ne 1 -or $profilerType.Count -ne 1) {
            throw 'Expected actual send opcode and profiling declarations'
        }
        $ownerProjection += [Environment]::NewLine + (@(
            'namespace EtgMultiplayer { internal sealed class DatagramReceiveFlow {'
            DirectMembers $receive @('DeferredDatagram','deferredDatagrams',
                'deferredQueueBytes','receivePreferDeferred','udpClientReceiveLimited','ClearDeferredDatagrams')
            $readInner | ForEach-Object ToString
            '} internal sealed class ShutdownLogFlow {'
            DirectMembers (CodecOwner 'EtgMultiplayerModLoggingShutdown.cs' 'ShutdownLogFlow') @('NotePeerTrace')
            '}'
            (CodecOwner 'EtgMultiplayerEnemyReplicaAdmissionRuntimeCore.cs' 'EnemyReplicaAdmissionRuntimeCore').ToString()
            'public partial class EtgMultiplayerPlugin { internal static class ReceiveOpcode {'
            DirectMembers $receiveOpcode[0] @('MsgWorldEnvelope','WorldEnvelopeSize')
            '} private sealed class ProfilerState {'
            DirectMembers $profilerType[0] @('profileSends','profileSendBytes')
            '}'
            $forwardInner[0].ToString()
            '} public partial class EtgMultiplayerPlugin : IHostTransportBinding {'
            $binding | ForEach-Object ToString
            '} }'
        ) -join [Environment]::NewLine)
        if ($CompileOnly) {
            $ghostHost = CodecOwner 'EtgMultiplayerGhostEquipment.cs' 'EtgMultiplayerPlugin'
            $minigameHost = CodecOwner 'EtgMultiplayerMinigameAuthority.cs' 'EtgMultiplayerPlugin'
            $miniState = @($minigameHost.Members | Where-Object {$_.Identifier.ValueText -ceq 'MinigameRuntimeState'})
            $joinOwner = @($ghostHost.Members | Where-Object {$_.Identifier.ValueText -ceq 'MidRunGhostWaitFlagCore'})
            $joinPort = @($ghostHost.Members | Where-Object {$_.Identifier.ValueText -ceq 'MidRunJoinPort'})
        }
        $sendOwner = CodecOwner 'EtgMultiplayerModSendCoalesce.cs' 'SendCoalesceFlow'
        $sendState = @($sendOwner.Members | Where-Object {$_.Identifier.ValueText -ceq 'State'})
        $sendPort = @($sendOwner.Members | Where-Object {$_.Identifier.ValueText -ceq 'IPort'})
        $sendPortNames=@('SendState','LeftNatively','HasTransport','TryGetPeer','IsCongested','Send','StampOfferIfNeeded',
            'InnerType','CountLeaveBlock','CountPacketOut','TraceSend','ProfileSend','RecordStateBackpressure','Log')
        $sendBindings=@($challenge.Members | Where-Object {
            $_.ExplicitInterfaceSpecifier -and $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'SendCoalesceFlow.IPort' -and
            $_.Identifier.ValueText -cin $sendPortNames
        })
        if ($sendPort.Count -ne 1 -or $sendBindings.Count -ne $sendPortNames.Count -or
            @($sendBindings.Identifier.ValueText | Sort-Object -Unique).Count -ne $sendPortNames.Count) {
            throw 'Expected concrete run send port members'
        }
        if (($CompileOnly -and ($miniState.Count -ne 1 -or $joinOwner.Count -ne 1 -or $joinPort.Count -ne 1)) -or $sendState.Count -ne 1) {
            throw 'Expected the live mid-run, minigame and send ownership declarations'
        }
        $ownerProjection += [Environment]::NewLine + (@(
            'namespace EtgMultiplayer { using Peer=EtgMultiplayerPlugin.Peer;'
            if ($CompileOnly) { 'using Port=EtgMultiplayerPlugin.MidRunJoinPort;' }
            'public static class DifficultyBossRegistry {'
            DirectMembers (CodecOwner 'EtgMultiplayerDifficultyBoss.cs' 'DifficultyBossRegistry') @('IsAllowedCombatTileset')
            '}'
            if ($CompileOnly) {
                'public static class MidRunJoinRules {'
                DirectMembers (CodecOwner 'EtgMultiplayerMidRunJoin.cs' 'MidRunJoinRules') @('IsForbiddenMidRunScene')
                '} internal sealed class MidRunJoinFlow {'
                DirectMembers (CodecOwner 'EtgMultiplayerMidRunJoin.cs' 'MidRunJoinFlow') @('allowMidRunJoin','MidRunJoinAllowedInCurrentScene')
                '}'
            }
            'internal sealed class CoopLifeReplicationCore {'
            DirectMembers (CodecOwner 'EtgMultiplayerCoopLifeReplicationCore.cs' 'CoopLifeReplicationCore') @('coopLifeRevision','BeginHostContinuation')
            '} internal sealed class EtgMultiplayerActiveEffectsState {'
            DirectMembers (CodecOwner 'EtgMultiplayerActiveEffectsState.cs' 'EtgMultiplayerActiveEffectsState') @('activeUseLedger',
                'applyingDamageCredit','damageCreditAppliedGeneration','damageCreditAppliedTotal','damageCreditAppliedSequence','activeItemUseOrdinal')
            '} internal sealed class ActiveUseLedgerCore {'
            DirectMembers (CodecOwner 'EtgMultiplayerActiveUseLedgerCore.cs' 'ActiveUseLedgerCore') @(
                'damageCreditAppliedGeneration','damageCreditAppliedTotal','damageCreditAppliedSequence','activeItemUseOrdinal',
                'DamageCreditAppliedGeneration','DamageCreditAppliedTotal','DamageCreditAppliedSequence','UseOrdinal')
            '} internal static class PersonalLootDedupRules {'
            DirectMembers (CodecOwner 'EtgMultiplayerPersonalLootDedupRules.cs' 'PersonalLootDedupRules') @('ParseEquipmentIds')
            '} internal static class SendCoalesceFlow {'
            $sendState[0].ToString()
            'internal interface IPort {'
            DirectMembers $sendPort[0] $sendPortNames
            '}'
            DirectMembers $sendOwner @('TrySendTo','BeginAttempt','HasDestination','RejectSendTo','RecordAccepted','CompleteSendTo')
            '} public partial class EtgMultiplayerPlugin : SendCoalesceFlow.IPort {'
            $sendBindings | ForEach-Object ToString
            if ($CompileOnly) {
                'private sealed class MidRunGhostWaitFlagCore {'
                DirectMembers $joinOwner[0] @('Flow')
                '} internal struct MidRunJoinPort {'
                DirectMembers $joinPort[0] @('owner','MidRunJoinPort','SessionStarted','CheckpointPending','CurrentFloor',
                    'InArk','PunchoutActive','Ending','FloorLoading','SettlementPending','SettlementFinalized')
                '} private sealed class MinigameRuntimeState {'
                DirectMembers $miniState[0] @('parallelPunchoutState','parallelPunchoutClientFinished')
                '}'
            }
            '} }'
        ) -join [Environment]::NewLine)
        if (!$CompileOnly) {
            $ownerProjection += [Environment]::NewLine + (@(
                'namespace EtgMultiplayer { internal static class PastSceneVisual {'
                DirectMembers (CodecOwner 'EtgMultiplayerPastSceneVisual.cs' 'PastSceneVisual') @('pastSceneShaders','missingShaders','missingShaderOwners','ClearShaderCache')
                '} }'
            ) -join [Environment]::NewLine)
            return $ownerProjection
        }
        $steamHost = CodecOwner 'EtgMultiplayerSteamBridge.cs' 'EtgMultiplayerPlugin'
        $bridgeState = @($steamHost.Members | Where-Object { $_.Identifier.ValueText -ceq 'SteamBridgeState' })
        if ($bridgeState.Count -ne 1) { throw 'Expected Steam bridge state owner' }
        $ownerProjection += [Environment]::NewLine + (@(
            'namespace EtgMultiplayer {'
            (CodecOwner 'EtgMultiplayerProtocol.cs' 'WireProtocol').ToString()
            (CodecOwner 'EtgMultiplayerSteamDirectory.cs' 'SteamRoomVisibility').ToString()
            'internal sealed class SteamDirectoryCoordinator {'
            DirectMembers (CodecOwner 'EtgMultiplayerSteamDirectory.cs' 'SteamDirectoryCoordinator') @(
                'port','SteamDirectoryCoordinator','steamDirectoryVisibility','RoomVisibility','steamParticipantBindings',
                'SteamMembershipRefreshSeconds','steamMembershipSnapshot','steamMembershipOrder','steamMembershipNames',
                'steamMembershipLobby','steamMembershipSession','steamMembershipOperation','steamMembershipPublishedVersion',
                'RefreshSteamMembership','ExpectedSteamLobbyMember','IsSteamControlPeer')
            '} public partial class EtgMultiplayerPlugin {'
            $directoryHost = CodecOwner 'EtgMultiplayerFoyerBossRush.cs' 'EtgMultiplayerPlugin'
            $directoryPort = @($directoryHost.Members | Where-Object {$_.Identifier.ValueText -ceq 'SteamDirectoryHost'})
            $directoryCtor = @($directoryHost.Members | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax] -and $_.ParameterList.Parameters.Count -eq 0
            })
            if ($directoryPort.Count -ne 1 -or $directoryCtor.Count -ne 1) { throw 'Expected the actual Steam directory owner and host port' }
            $directoryInit = @($directoryCtor[0].Body.Statements | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
                $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and
                $_.Expression.Left.ToString() -ceq 'steamDirectory'
            })
            if ($directoryInit.Count -ne 1) { throw 'Expected unique actual Steam directory constructor binding' }
            $ctorBody = $directoryCtor[0].Body.WithStatements(
                [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::SingletonList[Microsoft.CodeAnalysis.CSharp.Syntax.StatementSyntax]($directoryInit[0]))
            $directoryCtor[0].WithBody($ctorBody).ToString()
            'internal struct SteamDirectoryHost {'
            DirectMembers $directoryPort[0] @('owner','SteamDirectoryHost','Lobby','LobbyId','Removed','IsHostSide','Started',
                'Returning','Stage','AllowJoinHere','OccupiedSeats')
            '} private sealed class SteamBridgeState {'
            DirectMembers $bridgeState[0] @('steamSocketsFaulted')
            '} } }'
        ) -join [Environment]::NewLine)
        $ownerProjection
    }
    $ownerProjection += Get-SaveSlotRuntimeOwners
    $transfers = @(OwnerNodes 'EtgMultiplayerCheckpointTransfer.cs' | Where-Object { $_.Identifier.ValueText -ceq 'CheckpointTransferFlow' })
    $transHost = @(OwnerNodes 'EtgMultiplayerRoomAdmission.cs' | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    $transPort = @($transHost.Members | Where-Object { $_.Identifier.ValueText -ceq 'CheckpointTransferAccess' })
    if ($transfers.Count -ne 1 -or $transPort.Count -ne 1) { throw 'Expected checkpoint transfer flow and host port' }
    $ownerProjection += [Environment]::NewLine + (@(
        'namespace EtgMultiplayer {'
        'using Port=EtgMultiplayerPlugin.CheckpointTransferAccess; using FloorDescriptor=EtgMultiplayerPlugin.FloorDescriptor;'
        'using ClientCheckpointBarrier=EtgMultiplayerPlugin.ClientCheckpointBarrier; using CheckpointReceiver=EtgMultiplayerPlugin.CheckpointReceiver;'
        'using Peer=EtgMultiplayerPlugin.Peer; internal static class CheckpointTransferFlow {'
        DirectMembers $transfers[0] @('HostBarrier','LocalBlocked','ReleaseClientCheckpoint')
        '} public partial class EtgMultiplayerPlugin { internal struct CheckpointTransferAccess {'
        DirectMembers $transPort[0] @('owner','CheckpointTransferAccess','Enabled','Host','Client','ContinuationPending','ResumeRequired','RecoveryBlocked','RememberRelease','Unprotect')
        '} } }'
    ) -join [Environment]::NewLine)
    $keyDeclarations = @(OwnerNodes 'EtgMultiplayerSharedKeysCore.cs') # first namespace is the policy
    $keyRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText((UnitPath 'EtgMultiplayerSharedKeysCore.cs'))).GetRoot()
    $keyTypes = @($keyRoot.Members | Where-Object { $_.Name.ToString() -ceq 'EtgMultiplayer' } | ForEach-Object Members)
    $keyProjection = @(
        'namespace EtgMultiplayerMod {'
        $keyDeclarations
        '} namespace EtgMultiplayer {'
        foreach ($name in 'SharedKeyCategory','SharedKeyReason','SharedKeyPhase','SharedKeyTxOutcome','SharedKeyPurchase','SharedKeyCheckpoint','SharedKeyLedger') {
            $node = @($keyTypes | Where-Object { $_.Identifier.ValueText -ceq $name })
            if ($node.Count -ne 1) { throw "Expected production $name" }
            $node[0].ToString()
        }
        '}'
    ) -join [Environment]::NewLine
    $keyProjection += [Environment]::NewLine + (@(
        'namespace EtgMultiplayer {'
            (CodecOwner 'EtgMultiplayerSharedKeys.cs' 'SharedKeyBottleBook').ToString()
            foreach ($name in 'SharedKeyPacket','SharedKeyWire') {
                $node = @($keyTypes | Where-Object {$_.Identifier.ValueText -ceq $name})
                if ($node.Count -ne 1) { throw "Expected production $name" }
                $node[0].ToString()
            }
            (CodecOwner 'EtgMultiplayerShrineRules.cs' 'ShrineTransactionKey').ToString()
            'internal static class DoorLockWire {'
            DirectMembers (CodecOwner 'EtgMultiplayerDoorLockWire.cs' 'DoorLockWire') @('MsgDoorLockRequest','MsgDoorLockState')
            '}'
        if (!$CompileOnly) { (CodecOwner 'EtgMultiplayerProtocol.cs' 'WireProtocol').ToString() }
        '}'
    ) -join [Environment]::NewLine)
    $catalog = @(OwnerNodes 'EtgMultiplayerCompatPickups.cs' | Where-Object { $_.Identifier.ValueText -ceq 'CompatPickupCatalog' })
    if ($catalog.Count -ne 1) { throw 'Expected real CompatPickupCatalog' }
    $ownerProjection += [Environment]::NewLine + $keyProjection + [Environment]::NewLine +
        'namespace EtgMultiplayer {' + $catalog[0].ToString() + '}'
    # The handshake checks the actual journal receipt, not a stand-in for a completed write.
    function Get-SaveSlotCommitProjection {
        $bridgeOwner = CodecOwner 'EtgMultiplayerModSessionFloorBridge.cs' 'EtgMultiplayerPlugin'
        $restorePort = @($bridgeOwner.Members | Where-Object {$_.Identifier.ValueText -ceq 'RecoveryCommitPort'})
        $restoreReceipt = @($bridgeOwner.Members | Where-Object {$_.Identifier.ValueText -ceq 'ClientJournalRestore'})
        if ($restorePort.Count -ne 1 -or $restoreReceipt.Count -ne 1) { throw 'Expected exact journal port and receipt' }
        $commitHost = CodecOwner 'EtgMultiplayerRecoveryCommit.cs' 'IRecoveryCommitHost'
        $commit = CodecOwner 'EtgMultiplayerRecoveryCommit.cs' 'RecoveryCommitCoordinator'
        $receiptConstructors = @($restoreReceipt[0].Members | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax]})
        if ($receiptConstructors.Count -ne 2) { throw 'Expected both production journal receipt constructors' }
        $commitPortMembers = @('Floor','FollowedFloor','Loading','Descriptor','Encode','Identified')
        [Environment]::NewLine + (@(
            'namespace EtgMultiplayer {'
            (CodecOwner 'EtgMultiplayerRecoveryCommit.cs' 'RecoveryCommitReceipt').ToString()
            $commitHost.ToString().Split('{')[0] + '{'
            DirectMembers $commitHost $commitPortMembers
            '}'
            $commit.ToString().Split('{')[0] + '{'
            DirectMembers $commit @('attempts','Guard','TryGetValue','Clear','RequireRecovery','ClientJournalRestoreGuardCore',
                'RecoveryBytesSame','PayloadCurrent','Current','WorldCurrent','Committed')
            '} public partial class EtgMultiplayerPlugin {'
            $restoreReceipt[0].ToString().Split('{')[0] + '{'
            DirectMembers $restoreReceipt[0] @('teleporterTicket')
            $receiptConstructors | ForEach-Object ToString
            '}'
            $restorePort[0].ToString().Split('{')[0] + '{'
            DirectMembers $restorePort[0] ($commitPortMembers + @('plugin','RecoveryCommitPort','OwnerCurrent'))
            '}'
            '} }'
        ) -join [Environment]::NewLine)
    }
    $ownerProjection += Get-SaveSlotCommitProjection
    $declarations = [Collections.Generic.List[string]]::new()

    $locations = [Collections.Generic.List[object]]::new()
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($fileName in ($members.Keys | Sort-Object)) {
        if ($sources[$fileName].Count -ne 1) { throw "Expected one production source: $fileName" }
        $sourcePath = $sources[$fileName][0].FullName
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($sourcePath))
        $root = $tree.GetRoot()
        foreach ($memberName in $members[$fileName]) {
            $nodes = @($root.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
                (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $memberName) -or
                    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                        $_.Declaration.Variables.Identifier.ValueText -ccontains $memberName)) -and
                $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
            })
            if ($memberName -ceq 'MaxPeers') {
                $nodes = @($nodes | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })
            }
            if ($nodes.Count -ne 1) { throw "Expected one member: $fileName $memberName" }
            if ($order.ContainsKey($memberName)) {
                $body = ($nodes[0].Body.DescendantTokens() | ForEach-Object Text) -join ''
                $at = 0
                foreach ($step in $order[$memberName]) {
                    $at = $body.IndexOf($step, $at, [StringComparison]::Ordinal)
                    if ($at -lt 0) { throw "$memberName missing or out of order: $step" }
                    $at += $step.Length
                }
            }
            # Do not copy unmatched outer-region/preprocessor trivia with a selected declaration.
            if ($seen.Add($fileName + ':' + $nodes[0].SpanStart)) { $declarations.Add($nodes[0].ToString()) }
            $locations.Add([ordered]@{file=$fileName;member=$memberName;
                line=$tree.GetLineSpan($nodes[0].Span).StartLinePosition.Line + 1})
        }
    }
    $generated = 'using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Net; using System.Text; '
    $fixtureConsumablesAlias = 'using PlayerConsumables = global::FixtureConsumables; '
    if ($CompileOnly) {
        $generated = 'extern alias InstalledGame; ' + $generated +
            'using Steamworks; using System.Diagnostics; using HutongGames.PlayMaker; using HutongGames.PlayMaker.Actions; '
    } else {
        $generated += 'using Steamworks; using System.Diagnostics; '
    }
    $generated += 'using System.Security.Cryptography; using System.Reflection; using UnityEngine; using BepInEx; using HarmonyLib; using EtgMultiplayerMod; using EtgMultiplayer; using Dungeonator; '
    $generated += 'namespace EtgMultiplayer { ' + $fixtureConsumablesAlias + 'public partial class EtgMultiplayerPlugin {' + "`n"
    $generated += $authority.Members + "`n" + ($declarations -join "`n") + "`n} }`n" + $authority.Core + [Environment]::NewLine + $ownerProjection
    $sourceOutput = Join-Path $Out 'RecoverySaveSlotProduct.cs'
    [IO.File]::WriteAllText($sourceOutput, $generated, [Text.UTF8Encoding]::new($false))
    $result.members = $locations
    $result.sourceUnits = $units
    $coreDirectory = Split-Path -Parent $HarmonyPath
    if (-not $CompileOnly) {
        foreach ($library in @('0Harmony.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll')) {
            Copy-Item -LiteralPath (Join-Path $coreDirectory $library) -Destination (Join-Path $Out $library)
        }
    }
    # The fixture stages the projected authority directly; compile the exact same source in both modes.
    $fixtureSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../offline/Session/RecoverySaveSlotTests.cs'))
    $fixture = Join-Path $Out 'RecoverySaveSlotTests.cs'
    [IO.File]::WriteAllText($fixture, $fixtureSource, [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $executable = Join-Path $Out 'RecoverySaveSlotTests.exe'
    $arguments = @('/nologo','/utf8output','/codepage:65001','/langversion:5','/optimize-',
        "/out:$executable", "/reference:$HarmonyPath", $sourceOutput, $fixture) + $unitPaths
    if ($CompileOnly) {
        # Compiler metadata only: never load or launch the fixture or the game.
        $arguments += '/define:RECOVERY_SAVE_SLOT_METADATA_CLOCK'
        foreach ($file in 'BepInEx/core/BepInEx.dll','EtG_Data/Managed/Assembly-CSharp.dll',
            'EtG_Data/Managed/Assembly-CSharp-firstpass.dll','EtG_Data/Managed/PlayMaker.dll',
            'EtG_Data/Managed/UnityEngine.dll','EtG_Data/Managed/UnityEngine.CoreModule.dll','EtG_Data/Managed/UnityEngine.ParticleSystemModule.dll') {
            $metadata = (Resolve-Path -LiteralPath (Join-Path $Game $file)).Path
            if ($file -ceq 'EtG_Data/Managed/Assembly-CSharp.dll') {
                # Only this checkout's publicized metadata is eligible, never a shared
                # build. The authorized installed assembly remains the diagnostic fallback.
                function Get-RecoveryGameMetadata([string]$path) {
                    for ($entry=Get-Item -LiteralPath $path -Force; $null -ne $entry;
                        $entry=if ($entry.PSIsContainer) { $entry.Parent } else { $entry.Directory }) {
                        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked game metadata: $path" }
                    }
                    $stream=[IO.File]::OpenRead($path)
                    try {
                        $pe=[System.Reflection.PortableExecutable.PEReader]::new($stream)
                        try {
                            $reader=[System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
                            $assembly=$reader.GetAssemblyDefinition()
                            $id=$reader.GetGuid($reader.GetModuleDefinition().Mvid)
                            $visibility=@(foreach ($handle in $reader.TypeDefinitions) {
                                $type=$reader.GetTypeDefinition($handle)
                                if ($reader.GetString($type.Name) -cne 'FoyerCharacterSelectFlag') { continue }
                                foreach ($methodHandle in $type.GetMethods()) {
                                    $method=$reader.GetMethodDefinition($methodHandle)
                                    if ($reader.GetString($method.Name) -ceq 'ToggleSelf') {
                                        $method.Attributes -band [System.Reflection.MethodAttributes]::MemberAccessMask
                                    }
                                }
                            })
                            [pscustomobject]@{ Key="$($reader.GetString($assembly.Name))/$($assembly.Version)/$id"; Visibility=$visibility }
                        } finally { $pe.Dispose() }
                    } finally { $stream.Dispose() }
                }
                $installedMeta=Get-RecoveryGameMetadata $metadata
                $candidate=[IO.Path]::GetFullPath((Join-Path $project 'build/publicized/Assembly-CSharp.dll'))
                if (Test-Path -LiteralPath $candidate -PathType Leaf) {
                    $candidateMeta=Get-RecoveryGameMetadata $candidate
                    if ($candidateMeta.Key -cne $installedMeta.Key -or $candidateMeta.Visibility.Count -ne 1 -or
                        $candidateMeta.Visibility[0] -ne [System.Reflection.MethodAttributes]::Public) {
                        throw 'Checkout publicized metadata does not match the authorized installed game.'
                    }
                    $metadata=$candidate
                    Write-Output "SAVE_SLOT checkout publicized compile metadata matched: $metadata"
                } else {
                    Write-Output "SAVE_SLOT checkout publicized metadata missing: $candidate; installed-only diagnostics"
                }
                $arguments += @("/reference:$metadata","/reference:InstalledGame=$metadata")
            } else { $arguments += "/reference:$metadata" }
        }
    }
    $result.compileCommand = @($compiler) + $arguments
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) {
        $diagnostics = @($compile | Where-Object { "$_" -match 'error CS' })
        if ($CompileOnly) {
            Write-Output ("SAVE_SLOT COMPILE_ONLY compilerExit={0} errors={1} fixtureExecuted=false Harmony=false" -f $result.compileExit,$diagnostics.Count)
            $diagnostics | Select-Object -First 25 | Write-Output
        }
        throw "Fixture compilation failed (compiler exit $($result.compileExit), errors=$($diagnostics.Count)): $($diagnostics[0]); see compile.log."
    }
    if ($CompileOnly) {
        $result.status = 'PASS_COMPILE_ONLY'
        Write-Output 'PASS SAVE_SLOT COMPILE_ONLY compilerExit=0 fixtureExecuted=false Harmony=false'
        return
    }
    $output = @(& $executable $Out 2>&1)
    $result.testExit = $LASTEXITCODE
    # Reaching the exe is not proof that Harmony ran. Null means an attempted stage was interrupted or unconfirmed.
    $result.harmonyExecution = if ($output -ccontains 'SAVE_SLOT_STEP install-host-checkpoint-hooks') { $true }
        elseif ($output -ccontains 'SAVE_SLOT_STEP construct-harmony') { $null } else { $false }
    $result.nativeDetourExecution = if ($output -ccontains 'PASS load-postfix-selects-initial-b-slot') { $true }
        elseif ($output -ccontains 'SAVE_SLOT_STEP install-host-checkpoint-hooks') { $null } else { $false }
    $output | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    $expected = @('initialization-waits-for-native-load','load-postfix-selects-initial-b-slot',
        'same-slot-load-preserves-active-recovery','changed-slot-removes-old-available-and-pending-records',
        'changed-slot-releases-old-preparation-and-completion-caches','host-and-client-paths-scope-to-current-slot',
        'returning-to-original-slot-retains-own-continue-records','same-slot-journal-admitted-for-current-host-connection',
        'same-slot-journal-prepares-inventory-before-floor-load','initialization-after-native-load-uses-ready-slot',
        'role-and-native-slot-form-distinct-paths','checkpoint-player-rejects-out-of-range-native-slot',
        'client-journal-rejects-out-of-range-native-slot','host-mastery-formats-21-22','client-file-format-twenty',
        'income-file-format-ten-unchanged','npc-file-format-two-unchanged','old-unscoped-formats-are-not-inferred-or-migrated',
        'framing-only-cj12-through14-admitted-cj15-and-hcp14-refused',
        'legacy-host-checkpoint-framing','framing-legacy-version-must-match-stock-or-catalog-body-kind',
        'recovery-frame-rejects-wrong-kind',
        'client-file-mismatched-slot-rejected-before-admission','mismatched-client-record-cannot-reach-inventory-preparation',
        'host-continue-mismatched-slot-rejected-before-assets-or-write','ending-old-host-checkpoint-writes-its-original-slot',
        'same-slot-host-continue-keeps-existing-continuation','host-a-client-b-is-legal-and-preserves-both-native-slots',
        'client-c-rejects-authoritative-b-record-before-restore','old-unscoped-paths-explain-no-migration-without-admission',
        'old-unscoped-fixture-files-are-not-rewritten-or-copied','checkpoint-roundtrip-retains-rat-solution',
        'checkpoint-encode-rejects-missing-rat-solution','checkpoint-encode-rejects-invalid-rat-solution',
        'checkpoint-decode-rejects-truncated-rat-solution','checkpoint-decode-rejects-invalid-rat-solution',
        'reconnect-checkpoint-restores-the-same-rat-solution','reconnect-checkpoint-rejects-a-different-rat-solution')
    foreach ($saveSlot in @('A','B','C','D')) {
        $expected += 'production-checkpoint-capture-uses-current-native-slot-' + $saveSlot
        $expected += 'production-client-capture-uses-current-native-slot-' + $saveSlot
        $expected += 'checkpoint-player-codec-retains-native-slot-' + $saveSlot
        $expected += 'client-journal-codec-retains-native-slot-' + $saveSlot
    }
    foreach ($version in 16..20) {
        $expected += "hcp$version-layout-uses-host-count-1", "hcp$version-layout-uses-host-count-0",
            "hcp$version-guest-qualifies-next-floor-only"
    }
    $actual = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' } | ForEach-Object { $_.ToString().Substring(5) })
    $caseDifferences = @(Compare-Object ($expected | Sort-Object) ($actual | Sort-Object))
    if ($result.testExit -ne 0 -or $result.failures.Count -ne 0 -or
        $actual.Count -ne $expected.Count -or $caseDifferences.Count -ne 0) {
        throw 'Fixture failed; see test.log.'
    }
    $result.status = 'PASS_OFFLINE_NOT_NATIVE'
    Write-Output ("PASS SAVE_SLOT checks={0} failures={1} out={2}" -f $result.checks,$result.failures.Count,$Out)
}
catch {
    $result.failure = $_.Exception.Message
    throw
}
finally {
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
