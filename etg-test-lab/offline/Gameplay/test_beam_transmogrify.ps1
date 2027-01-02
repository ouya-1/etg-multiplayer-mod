#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
param([string]$NativeRoot)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
. (Join-Path $PSScriptRoot 'helpers/TrackFixtureHarness.ps1') -HarnessOnly
$units = Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src') | Group-Object Name -AsHashTable -AsString
$projection = @{
    Combat = @'
        DamageObservation RemoteHitDamage remoteHitDamage RemoteHitDamagePostfix PlayerRunStats RoomLedgerEntry RoomLedgerShare runStats roomLedger roomLedgerOrder
        nextEnemyDamageEvent BroadcastEnemyDamage NewHitBatch hitBatchBuffers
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
        clientBeamTransmogItemId ApplyBeamTransmog NoteKillSynergyHitPublished
'@
    MasteryHiddenFloorRules = 'IsClientBeamTransmogTrapRequest ShouldSendClientBeamTransmogRequest'
    RollDamage = 'EnemyHitNativePlayerRoll EnemyHitNativePlayerFrozenRoll ApplyRemoteEnemyDamage'
    EnvActionSendSynergies = 'EnvironmentWirePickupId EnvironmentPickupPrefab'
    CompatWireMap = 'toWire fromWire localGuns ToWirePickupId FromWirePickupId'
    Mod = 'Magic PacketSize MaxPeers BuildPacket WritePacketHeader'
}
if ($NativeRoot) {
    $projection.Combat += ' CaptureHitAck TryGetAckHit HandleEnemyHitAck'
    $projection.Devolver += ' DevolverBeamPrefix'
    $projection.StatusMorphKillSynergies += @'
        KillSynergyCollision ClientOnKilledSynergyHitPostfix TryTriggerClientOnKilledSynergy
        OnKilledSynergyLastActiveTimeField StatusMorphKillSynergiesTailState statusMorphKillSynergiesTailState
'@
    $projection.HitCallbacksRoomItems = @'
        ClientConfirmedHitCallbacksPrefix PlayerOnDealtDamageField PlayerOnDealtDamageContextField
        PlayerOnKilledEnemyField PlayerOnKilledEnemyContextField PlayerEnemiesKilledField
        PlayerGunGameThresholdField clientHitCallbackAckHistory EnemyDamageEvents clientEnemyDamageEvents
'@
    $projection.MasteryHiddenFloorRules += @'
        ShouldRecordClientOnKilledSynergyHit ShouldTriggerClientOnKilledSynergy ShouldDispatchClientConfirmedHitCallbacks
        ShouldInvokeClientAnyEnemyDamagedCallback ShouldInvokeClientDealtDamageContextCallback CountClientBlessedRunGunSwaps
'@
}
$source = @(
    'using System; using System.Collections.Generic; using System.Globalization; using System.Runtime.InteropServices; using System.Reflection;'
    'namespace EtgMultiplayer {'
    if ($NativeRoot) {
        'partial class EtgMultiplayerPlugin {'
        $processor = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $NativeRoot 'OnKilledEnemySynergyProcessor.cs'))).GetRoot().Members[0]
        $processor.ToString().Replace('public class OnKilledEnemySynergyProcessor','internal class OnKilledEnemySynergyProcessor')
        foreach ($name in 'RatchetScouterItem','MultiTemporaryOrbitalSynergyProcessor','ExplodingEnemiesChallengeModifier') {
            $consumer = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $NativeRoot "$name.cs"))).GetRoot().Members[0]
            $consumer.ToString().Replace("public class $name", "internal class $name")
        }
        $regen = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $NativeRoot 'RegenerationPassiveItem.cs'))).GetRoot().Members[0]
        'class RegenerationPassiveItem : PassiveItem {'
        foreach ($member in $regen.Members) {
            if ($member -is [Syntax.FieldDeclarationSyntax] -or $member.Identifier.ValueText -cin 'Pickup','PlayerDealtDamage') { $member.ToString() }
        }
        'public float Counter { get { return m_damageDealtCounter; } } }'
        $native = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $NativeRoot 'HealthHaver.cs'))).GetRoot().Members[0]
        $directional = $native.Members | Where-Object { $_.Identifier.ValueText -ceq 'ApplyDamageDirectional' }
        $start = $directional.Body.Statements | Where-Object { $_.ToString().StartsWith('damage *= AllDamageMultiplier;') }
        $end = $directional.Body.Statements | Where-Object { $_.ToString().StartsWith('currentHealth = Mathf.Clamp(') }
        if (@($start).Count -ne 1 -or @($end).Count -ne 1) { throw 'Missing native damage range' }
        'internal partial class HealthHaver { partial void ResolveDamage(float damage, bool ignoreInvulnerabilityFrames, bool ignoreDamageCaps, ref bool resolved) {'
        'resolved = true; if (!IsVulnerable) return;'
        foreach ($statement in $directional.Body.Statements) {
            if ($statement.SpanStart -lt $start.SpanStart -or $statement.SpanStart -gt $end.SpanStart) { continue }
            if ($statement.Condition -and $statement.Condition.ToString() -in 'OnlyAllowSpecialBossDamage && (damageTypes & CoreDamageTypes.SpecialBossDamage) != CoreDamageTypes.SpecialBossDamage',
                'IsBoss && !string.IsNullOrEmpty(damageSource)','(bool)m_player && !ignoreInvulnerabilityFrames',
                '(bool)m_player && damageCategory == DamageCategory.BlackBullet','TrackPixelColliderDamage','isPlayerCharacter','quantizeHealth') { continue }
            $statement.ToString()
        }
        'RemoteHitDamagePostfix(this, damage);'
        '} }'
        '}'
    } else {
        'partial class EtgMultiplayerPlugin { internal class KillSynergyCollision { public static KillSynergyCollision current; public bool beam; public int enemy; public HitTicket hit; } }'
    }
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
            if ($member.ExplicitInterfaceSpecifier) { continue }
            $keys = if ($member -is [Syntax.FieldDeclarationSyntax]) { $member.Declaration.Variables.Identifier.ValueText } else { $member.Identifier.ValueText }
            if ($keys | Where-Object { $_ -cin $names }) { $member.ToString() }
        }
        '}'
    }
    '}'
) -join "`n"
$files = @(
    Join-Path $PSScriptRoot 'BeamTransmogrifyTests.cs'
    if ($NativeRoot) {
        Join-Path $PSScriptRoot 'HitCallbackTests.cs'
        $units['EtgMultiplayerClientHitCallbackAckHistory.cs'][0].FullName
    }
    foreach ($core in 'CombatHitScopeCore','CombatReplicationProgressCore','EffectAttributionState',
        'StatusDamageAttributionScopeCore','Protocol','ReliableStream','ProjectileWire','EnemyHitBatchAckWire') {
        $units["EtgMultiplayer$core.cs"][0].FullName
    }
    $units['FreezeHitWire.cs'][0].FullName
)
Invoke-P2Fixture $source $files 'EtgMultiplayer.EtgMultiplayerPlugin'
