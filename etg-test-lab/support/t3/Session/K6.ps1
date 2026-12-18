# K6 keeps strict historical text equality. Select its intervals by their
# enclosing declaration and compare the original, unnormalized source spans.
. (Join-Path $PSScriptRoot 'RecoveryHandshake.ps1')
$k6Windows = @{
    Identity = 'pickupWireMap','LocalContentFingerprint'
    ModNetworkHeartbeat = 'localPoseRefs','TickSend'
    Session = 'poseBatchScratch','ApplyRemotePlayerPacket'
}
function Get-K6LegacyFetch($Heartbeat) {
    $tick = Get-T3Node $Heartbeat TickSend
    Get-T3Statements $tick 'if:ps != null && (localPoseSprite != ps || localPoseAnimator == null)' 'var:pa'
}

function Members($unit, $list) {
    foreach ($id in $list.Split(' ')) {
        $found = @($pluginTypes[$unit].Members | Where-Object {
            $_.Identifier.ValueText -ceq $id -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -ceq $id)
        })
        if ($found.Count -ne 1) { throw "$unit.$id projection count: $($found.Count)" }
        $found[0].ToString()
    }
}
function Get-K6Projection {
    $recoveryGate
    Members Lifecycle 'coopWipeVerdictSnapshot TickCoopUiRestore'
    Members Identity 'ContentPrewarmRetrySeconds TickContentPrewarm ReadParticipantId ProtocolRevision'
    Members ModSessionFloorBridge 'LogFloorFingerprint'
    'int ClipIndex(tk2dSpriteAnimationClip[] clips, tk2dSpriteAnimationClip current, bool pilotPose) {'
    $tick = Get-T3Node $pluginTypes.ModNetworkHeartbeat TickSend
    Get-T3Statements $tick 'if:localPoseRefs.ClipChanged(current, clips) || modNetworkHeartbeatTailState.localPosePilot != pilotPose' 'var:idx'
    'return idx; }'
    Members Session 'PeerTimeout ResetRemotePoseState'
    Members Reconnect ('connectionProcessId recoveryRuntimeEnabled recoveryDirectory availableClientJournal lastClientJournalBytes ' +
        'clientRecoveryApplied clientRecoveryDirty clientRecoveryReloadRequired failedClientRecoveryWrites clientRecoveryWrites ' +
        'BuildRecoveryHandshake CompleteClientRecoveryWrite RetryFailedClientRecoveryWrite')
    Members DemonWallDeathTransport ('DemonWallDeathStream demonWallDeathStreams demonWallDeathErrors EnsureDemonWallDeathScope ' +
        'AdvanceDemonWallDeathClock DisposeDemonWallDeathView CloseDemonWallDeathStream ClearDemonWallDeathStreams')
    Members MineFlayerTrailTransport ('MineFlayerTrailStream mineFlayerTrailStreams mineFlayerTrailStreamRemovals ' +
        'DisposeMineFlayerTrailStream HideMineFlayerTrailStream RetireMineFlayerTrail ClearMineFlayerTrailStreams')
    Members SteamDirectory ('DiscoveryMod directoryRooms directoryVisible directoryOnlyCompatible DirectoryRefreshSeconds ' +
        'directoryLocations directoryRefreshAt directoryError directoryCompletedAt directoryCompletedClock directoryRevision ' +
        'directoryStale EnsureDirectoryCallback RequestSteamDirectory CompleteDirectory FailDirectory OnDirectoryData ' +
        'JoinDirectoryRoom TickSteamDirectory CancelSteamDirectory')
}
