# Keep the original member text, including attributes and optional parameters.
# Index members across partial declarations; a property is not necessarily a const.
function Take($file, $names, $owner = 'EtgMultiplayerPlugin') {
    $path = Get-LifePath $file
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    $top = @($tree.GetRoot().Members.Members)
    $types = @(@($top + @($top.Members)) | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $owner })
    if (!$names) {
        if ($types.Count -ne 1) { throw "Expected one $owner in $file" }
        return $types[0].ToString()
    }
    $wanted = $names.Trim() -split '\s+'
    $found = @{}
    foreach ($member in $types.Members) {
        $ids = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $member.Declaration.Variables.Identifier.ValueText
        } else { $member.Identifier.ValueText }
        foreach ($id in $ids) {
            if ($id -cin $wanted) { $found.Add($id, $member.ToString()) }
        }
    }
    foreach ($name in $wanted) {
        if (!$found.ContainsKey($name)) { throw "Missing $file/$owner.$name" }
        $found[$name]
    }
}

function Take-CoreSlice($file, $owner, $names) {
    "private sealed class $owner {"
    Take $file $names $owner
    '}'
}

$current = (Take Lifecycle 'localLifeState localDowned localLifePhase localRecoveryStart
    SetLocalDowned SetLocalLifePhase SetLocalRecoveryStart') -join [Environment]::NewLine
$state = Take LocalLifeState $null EtgMultiplayerLocalLifeState

# Reconnection publishes the captured time, even if publication is delayed.
$capture = Take RecoveryCompletion 'ApplyClientRecoveryCompletion'
$publish = Take RecoveryCompletion 'PublishClientRecoveryCompletion'

$product = @(
    Take Lifecycle '
        MsgCoopLife CoopLifeRecordSize RescueDuration RecoverySeconds CoopDownInput CoopResultsInput
        LifePhaseAlive LifePhaseDowned LifePhaseReviving LifePhaseCancelled LifePhaseReviveCommitted LifePhaseRecovering
        LifeReasonNone LifeReasonLethal LifeReasonCommitted LifeReasonRecovered LifeReasonFloorLoad LifeReasonMidRunWait
        LifeProfileNone LifeProfileDowned LifeProfileReviving LifeProfileRecovering
        CoopLife RescueChannel coopLives rescueChannels coopLifeReplication receivedCoopLifeRevision hasCoopLifeRevision
        coopProtection localDownAnchor
        coopReviveCameraFeedback coopReviveRetries coopLifeStaleSlots coopProtectedPlayer coopProtectedPlayerId
        coopSavedPreventDamage coopSavedCollisions coopSavedColor wipeHoldSeconds
        BeginLocalRecovery BeginLocalRecoveryAt
        SetLocalAliveAndClearRecoveryStart ResetCoopSession rescueSequences localRescueSequence rescueSendTimer
        gameOverRequested VictorySettlementRequestGateCore victorySettlementGate victorySettlementRequested RunCleanupStepIsolated ClearTransientRevivals
        GetCoopLife SetLifePhase LifeIsDown ProtectCoopPlayer DownLocalPlayer ApplyLocalDowning
        ValidateCoopNative ApplyCoopDowningNative ObserveCoopVitals RestoreCoopPlayer RestoreCoopPlayerNative
        RestoreCoopStatusLayer ApplyLocalCoopRevival UpdateLocalRecovery CommitCoopRevival LifecycleWord
        BuildCoopLifePacket BroadcastCoopLife HandleCoopLife TickCoopLifecycle PrepareCoopFloorLoad'
    Take GhostForm 'GhostFormColor GhostChargedColorField GhostUnchargedColorField GhostQueuedAnimationField
        ghostFormPlayer ghostSavedChargedColor ghostSavedShaderFlag localGhostSpeed'
    Take HeroSacrifice $null CoopRevivalKind
    Take Mod 'Magic MaxPeers'
    (Take CoopLifeReplicationCore $null CoopLifeReplicationCore).Replace('internal sealed class','private sealed class')
    Take-CoreSlice CoopProtectionManager CoopProtectionManager 'coopProtectedPlayer coopProtectedPlayerId coopSavedPreventDamage coopSavedCollisions coopSavedColor Player PlayerId SavedPreventDamage SavedCollisions SavedColor Protect ClearIdentity'
    Take Vitals 'PlayerVitals LocalVitalsCheckpointCore localVitalsCheckpoint localVitals localRecoveryVitals vitalsSendTimer LocalVitalsReady'
    Take-CoreSlice Vitals LocalRecoveryVitalsCore 'vitalsSendTimer localGhostSpeed localGunSoulWaiting ReportCountdown GhostSpeed ClearGhostSpeed ClearGunSoulWait RequestImmediateReport'
    Take CoopRecoveryInteractionCore 'CoopRecoveryInteractionCore coopRecoveryInteraction'
    Take MidRunJoin 'MidRunGhostWaitFlagCore midRunGhostWait localMidRunGhostWaiting'
    Take Clone 'TeamCloneWaitSlotCore teamCloneWaitSlot CloneFloorPreparationCore cloneFloorPreparation'
    Take HeroSacrifice 'HeroSacrificeFlowCore heroSacrificeFlow heroSacrificeRoutine localHeroEligible localHeroFinished'
    Take ChestRevival 'CoopChestRevivalContextCore chestRevivalContext chestRevival chestRevivingPlayer coopChestMode'
    Take BossRevival 'BossRevivalInvocationCore bossRevivalInvocation bossRevival bossRevivingPlayer'
    Take FriendshipCookie 'cookieRevivalLease cookieRevivingPlayer'
    Take-CoreSlice FriendshipCookie FriendshipCookieRevivalLeaseCore 'cookieRevivingPlayer cookieRevival Player StartRevival'
    Take GhostExploration 'ghostExplorationAnchor GhostExplorationAnchorCore'
    Take GhostShots 'ghostShotReceiveSequence'
    Take-CoreSlice GhostShots GhostShotReceiveSequenceCore 'receivedGhostShotSequence ResetForNewRun'
    Take Combat 'combatProgress'
    Take-CoreSlice CombatReplicationProgressCore CombatReplicationProgressCore 'statsRevision statsTimer RecordRevival RecordStatsChange ScheduleImmediateSnapshot'
    Take Scoreboard 'SettlementDisplayStateCore settlementDisplay settlementPending settlementFinalized'
    Take TerminalCoordination 'TerminalReplaySettlementCore terminalReplaySettlement terminalSettlementPhase'
    Take Reconnect 'ClientRecoveryBlocked'
    Take Combat 'IsFinite'
    Take Identity 'ReadParticipantId'
    'static class EnvelopeCodec {'
    Take Protocol 'ReadGuid' EnvelopeCodec
    '}'
    'static class DifficultyRewardsPolicy {'
    Take DifficultyRewards 'GetRescueDurationMs GetRescueDurationSeconds GetRescueRecoveryVitals' DifficultyRewardsPolicy
    '}'
) -join [Environment]::NewLine
