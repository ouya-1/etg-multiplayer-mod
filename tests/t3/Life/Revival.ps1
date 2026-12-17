# Keep the original member text, including attributes and optional parameters.
# Index members across partial declarations; a property is not necessarily a const.
function Take($file, $names, $owner = 'EtgMultiplayerPlugin') {
    $path = Get-LifePath $file
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    $types = @($tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq $owner })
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
        CoopLife RescueChannel coopLives rescueChannels coopLifeRevision receivedCoopLifeRevision hasCoopLifeRevision
        localRescueTarget coopLifeSendTimer localDownAnchor
        coopReviveCameraFeedback coopReviveRetries coopLifeStaleSlots coopProtectedPlayer coopProtectedPlayerId
        coopSavedPreventDamage coopSavedCollisions coopSavedColor wipeHoldSeconds
        BeginLocalRecovery BeginLocalRecoveryAt
        SetLocalAliveAndClearRecoveryStart ResetCoopSession rescueSequences localRescueSequence rescueSendTimer
        gameOverRequested suppressWipeDeathAnimation RunCleanupStepIsolated ClearTransientRevivals
        GetCoopLife SetLifePhase LifeIsDown ProtectCoopPlayer DownLocalPlayer ApplyLocalDowning
        ValidateCoopNative ApplyCoopDowningNative ObserveCoopVitals RestoreCoopPlayer RestoreCoopPlayerNative
        RestoreCoopStatusLayer ApplyLocalCoopRevival UpdateLocalRecovery CommitCoopRevival LifecycleWord
        BuildCoopLifePacket BroadcastCoopLife HandleCoopLife TickCoopLifecycle PrepareCoopFloorLoad'
    Take GhostForm 'GhostFormColor GhostChargedColorField GhostUnchargedColorField GhostQueuedAnimationField
        ghostFormPlayer ghostSavedChargedColor ghostSavedShaderFlag localGhostSpeed'
    Take HeroSacrifice $null CoopRevivalKind
    Take Mod 'Magic MaxPeers'
    Take Vitals 'PlayerVitals localVitals vitalsSendTimer LocalVitalsReady'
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
