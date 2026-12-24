#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
. (Join-Path $PSScriptRoot 'helpers/TrackFixtureHarness.ps1') -HarnessOnly
$units = Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src') | Group-Object Name -AsHashTable -AsString
$projection = @{
    Combat = @'
        DamageObservation PlayerRunStats RoomLedgerEntry RoomLedgerShare runStats roomLedger roomLedgerOrder
        roomLedgerEvents recordedRoomDeathBodies recordedRoomDeathFloor nativeCombatDeathOwners spareDamageObservation
        combatProgress combatHitScope applyingHitSlot effectAttributionState applyingEffectAttributionSlot
        BeginEffectAttributionScope EndEffectAttributionScope TryFindEnemy BeforeEnemyDamage AfterEnemyDamage
        RoomLedgerKey RoomLedgerFor RoomShareFor RoomShareHash RecordRoomHit NoteEnemyDeathCredit
        FindRecordedParticipant RecordEnemyRoomDeath RecordRoomKill MsgEnemyHitAck BuildHitAck
        CombatFloatBits WriteCombatUInt16 WriteCombatUInt32 WriteCombatSingle RemoteHitSource hitSourceBySlot
        CombatState combatState CollectedHitAck MsgEnemyHit pendingEnemyHits pendingEnemyHitsDroppedNoSession
        hostHitRequestsReceived hostHitUnexplainedLast hostHitEnemyDead hitHistories HitHistory
        HitCapacity HitSlotPool hitPool HitTicket PendingEnemyHit hitLease initialHitOrder firstRetry
        PublishHit ReserveHit ReturnHit RetireIfCurrent IsCurrentHit HitSessionMatches ActiveHit TrySendableHit
        DispatchInitialHit SendHitSingle hitSend68 dispatchingHits QueueEnemyHit SharkHitBinding currentSharkHit
        EnemyHitGlitter EnemyHitCorpse EncodeEnemyHitEffects TryReadEnemyHitEffects ApplyRemoteGlitter
        enemyHitsReported enemyHitsApplied appliedHitOrdinal HostHitsPerFrameInline hostHitBudget
        HostHitQueueCapacity HostHitQueueCapacityPerConnection deferredHostHitQueues deferredHostHitCursor
        deferredHostHitCount hostHitsQueueRejected hostHitsDeferred hostHitsAppliedDeferred hostHitsQueueMax
        DeferredHostHit DeferredHostHitQueue DeferredHitQueueFor DequeueFairHit HandleEnemyHit DrainHitRecords ReplyFinalHit
'@
    Devolver = @'
        devolvingHealth TransformDevolverEnemy ApplyRemoteDevolver ReadDevolverTargets EnemyHitDevolver
        DevolverScope DevolverHit devolverScope BeginDevolverScope ShouldHoldDevolverHit HoldDevolverHit
        DevolverScopeFinalizer FinishHeldHits DevolverTransmogrify
'@
    FreezeHits = @'
        EnemyHitFreeze DirectGunStatus FreezeHitAction freezeHitAttribution BuildFreezeHitPacket
        ReadFreezeHitActions ApplyRemoteFreezeHits FreezeHitPacketValid HeldHitEffects CaptureProjectileEffect
'@
    StatusMorphKillSynergies = @'
        ClientBeamTransmogTrapAction ApplyClientBeamTransmogTrapPrefix ClientBeamTransmogrifyPrefix
        ClientBeamTransmogScopeFinalizer ClientBulletStatusBeamTickPrefix ClientChaosBeamTickPrefix
        clientBeamTransmogItemId ApplyBeamTransmog
'@
    MasteryHiddenFloorRules = 'IsClientBeamTransmogTrapRequest ShouldSendClientBeamTransmogRequest'
    RollDamage = 'EnemyHitNativePlayerRoll EnemyHitNativePlayerFrozenRoll ApplyRemoteEnemyDamage'
    EnvActionSendSynergies = 'EnvironmentWirePickupId EnvironmentPickupPrefab'
    CompatWireMap = 'toWire fromWire localGuns ToWirePickupId FromWirePickupId'
    Mod = 'Magic PacketSize MaxPeers BuildPacket WritePacketHeader'
}
$source = @(
    'using System; using System.Collections.Generic; using System.Globalization; using System.Runtime.InteropServices;'
    'namespace EtgMultiplayer {'
    foreach ($unit in $projection.Keys) {
        $path = $units["EtgMultiplayer$unit.cs"][0].FullName
        $tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot()
        $owner = switch ($unit) {
            MasteryHiddenFloorRules { $unit }
            CompatWireMap { 'CompatPickupWireMap' }
            default { 'EtgMultiplayerPlugin' }
        }
        if ($unit -eq 'FreezeHits') {
            ($tree.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'FreezeHitAttributionSlotCore' }).ToString()
        }
        $type = $tree.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $owner }
        "partial class $owner {"
        $names = $projection[$unit].Trim() -split '\s+'
        foreach ($member in $type.Members) {
            $keys = if ($member -is [Syntax.FieldDeclarationSyntax]) { $member.Declaration.Variables.Identifier.ValueText } else { $member.Identifier.ValueText }
            if ($keys | Where-Object { $_ -cin $names }) { $member.ToString() }
        }
        '}'
    }
    '}'
) -join "`n"
$files = @(
    Join-Path $PSScriptRoot 'BeamTransmogrifyTests.cs'
    foreach ($core in 'CombatHitScopeCore','CombatReplicationProgressCore','EffectAttributionState',
        'StatusDamageAttributionScopeCore','Protocol','ReliableStream','ProjectileWire') {
        $units["EtgMultiplayer$core.cs"][0].FullName
    }
    $units['FreezeHitWire.cs'][0].FullName
)
Invoke-P2Fixture $source $files 'EtgMultiplayer.EtgMultiplayerPlugin'
