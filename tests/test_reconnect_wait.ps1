#requires -Version 7
# In-memory product slices; no game launch, sockets, reports or file output.
param([string]$LifecycleRevision)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $root 'tools/test_input_index.ps1')
$src = Get-TestInputPlainItem (Join-Path $root 'src')
$type = 'EtgMultiplayer.EtgMultiplayerPlugin'

# Bind external parameter types without game assemblies. Only the optional revision
# overlay is file-specific; all product lookups are by symbol across the partials.
$index = New-TestInputIndex -VirtualSource @(
    @{ Path = 'WaitSignatures.cs'; Text = 'namespace UnityEngine { public struct Vector3 {} } public class PlayerController {}' }
    foreach ($file in (Get-EtgmSourceFile $src.FullName)) {
        $path = (Get-TestInputPlainItem $file.FullName).FullName
        $text = if ($LifecycleRevision -and $file.Name -eq 'EtgMultiplayerLifecycle.cs') {
            $lines = git -C $root show --end-of-options "${LifecycleRevision}:src/$($file.Name)"
            if ($LASTEXITCODE) { throw "Cannot read ${LifecycleRevision}:$($file.Name)" }
            $lines -join "`n"
        } else { [IO.File]::ReadAllText($path) }
        @{ Path = $path; Text = $text }
    }
)

$fields = @(
    'PeerTimeout FloorLoadPeerTimeout MsgRoster rosterRevision lastRosterRevision lastRosterEpoch hasRosterRevision'
    'leavingSession pendingStartSeen followLoadTimer slotLabels Magic MaxPeers PacketSize MsgHeartbeat'
    'HeartbeatDatagramCountSize HeartbeatPingSize HeartbeatPingTableSize PingTableFlag PingUnknown PingReportInterval'
    'heartbeatPingTable heartbeatFallbackPacket GameplayHeartbeatInterval RttStaleMs reconnectWait'
    'remoteLeavePending remoteLeaveWire remoteLeaveEpoch remoteLeaveSource remoteLeavePeer remoteLeaveRetryAt RecoveryPersistSeconds'
    'FoyerLobbyInput coopPastDuelInputLocked seqPastInputLocked midRunHydrateLockedPlayer MidRunHydrateInput'
    'localGhostSpeed ghostExploredRooms coopLives coopLifeSendTimer coopLifeRevision receivedCoopLifeRevision hasCoopLifeRevision'
    'coopLifeStaleSlots coopReviveRetries coopReviveCameraFeedback localRecoveryStart localLifePhase activeFloorDifficultyRules'
    'MsgCoopLife CoopLifeRecordSize RecoverySeconds'
    'LifePhaseAlive LifePhaseDowned LifePhaseReviving LifePhaseCancelled LifePhaseReviveCommitted LifePhaseRecovering'
    'LifeProfileNone LifeProfileDowned LifeProfileReviving LifeProfileRecovering'
    'LifeReasonNone LifeReasonCommitted LifeReasonRecovered LifeReasonFloorLoad LifeReasonMidRunWait'
) -split ' '
$methods = @(
    'BroadcastRoster ApplyRoster TickPeerMaintenance HandlePeerLeaveRequest EffectivePeerTimeout RemovePeerAndRetire'
    'ParticipantForSlot ParticipantSlotReserved EnsureIdentityAnnouncementNamespace'
    'BuildPacket WritePacketHeader NativeBreachReturnSignal SendHeartbeatBatch SendHeartbeatTo FillHeartbeatPacket NowStampMs'
    'NativePlayerInputReady HandleRemoteLeave TryConsumeRemoteLeave ShouldClearRunMidGameSave RetireSessionForMainMenu TickRemoteLeave ApplyHostDirectedGhostWait'
    'GetCoopLife SetLifePhase LifeIsDown BuildCoopLifePacket HandleCoopLife TickCoopLifecycle ApplyLocalCoopRevival'
    'SetLocalDowned SetLocalLifePhase SetLocalRecoveryStart SetLocalAliveAndClearRecoveryStart'
    'GetActiveFloorPlayerCount GetActiveFloorDifficultyRules'
) -split ' '
$ids = @(
    foreach ($field in $fields) { "F:$type.$field" }
    "T:$type.ReconnectWait"
    "T:$type.SessionWireBits"
    "T:$type.CoopLife"
    "T:$type.LifecycleWord"
    "P:$type.RescueDuration"
    foreach ($method in $methods) {
        (Get-TestMember -Index $index -TypeName $type -Kind Method -Name $method).Id
    }
)
$shared = New-TestProjection -Index $index -Prefix 'using System.Globalization;' -MemberIds @(
    'T:EtgMultiplayer.ProjectileWire'
    'T:EtgMultiplayer.ReadinessPolicy'
    'T:EtgMultiplayer.DifficultyPresetId'
    'T:EtgMultiplayer.RunDifficultyRules'
    'T:EtgMultiplayerMod.DifficultyRewardsPolicy'
)

# Keep the real byte[] overload's guards, roster case and default rejection.
$shape = (Get-TestMember -Index $index -Id "M:$type.IsCompletePacket(System.Byte[])").Node
$dispatch = $shape.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] }
$roster = @($dispatch.Sections | Where-Object { $_.Labels.Value.Identifier.ValueText -ccontains 'MsgRoster' })
$reject = @($dispatch.Sections | Where-Object { $_.Labels.Keyword.ValueText -ccontains 'default' })
if ($roster.Count -ne 1 -or $reject.Count -ne 1) { throw 'Missing roster shape' }
$sections = [Activator]::CreateInstance($dispatch.Sections.GetType())
$onlyRoster = $dispatch.WithSections($sections.Add($roster[0]).Add($reject[0]))
$validator = $shape.WithBody($shape.Body.WithStatements($shape.Body.Statements.Replace($dispatch, $onlyRoster)))
$product = New-TestProjection -Index $index -MemberIds $ids -Suffix $validator.ToString()

# Complete the external doubles in memory only. The field-rescue call uses the
# original fixture's restore counter and input/health effects, never a new receipt.
$adapters = @'
private EtgMultiplayerPlugin()
{
    activeFloorDifficultyRules = RunDifficultyRules.CreateNormal();
    activeFloorDifficultyRules.ActiveFloorPlayerCount = MaxPeers + 1;
}
private void RestoreCoopPlayer(bool heal, bool fieldRescue)
{
    if (!heal || !fieldRescue) throw new InvalidOperationException("Expected ordinary field rescue");
    RestoreCoopPlayer(heal);
}
private partial class Peer { public Guid incarnationId; }
private void RetireCoinAnnounceWindow(Guid participant, Guid incarnation) {}
private void FlushRelayedPlayerPoseBatches() {}
private static class Dungeonator { public static class Dungeon { public static bool IsGenerating; } }
private static class SaveManager { public static void DeleteCurrentSlotMidGameSave() { throw UnexpectedLeave(); } }
private void EndPersonalBook() { throw new InvalidOperationException("Unexpected personal book"); }
private void HandoffPersonalPause() { throw new InvalidOperationException("Unexpected personal pause"); }
private void ResetSequentialPastQueue() { throw UnexpectedLeave(); }
private partial class PlayerController
{
    public RoomHandler CurrentRoom { get { throw UnexpectedMidRunJoin(); } }
    public void ForceChangeRoom(RoomHandler room) { throw UnexpectedMidRunJoin(); }
}
private partial class GameManager
{
    public CameraController MainCameraController { get { throw UnexpectedMidRunJoin(); } }
}
private class CameraController { public void ForceToPlayerPosition(PlayerController p) { throw UnexpectedMidRunJoin(); } }
private float ComputeLocalGhostSpeed(PlayerController p) { throw UnexpectedMidRunJoin(); }
private void ShowGhostRoom(RoomHandler room, PlayerController p, bool restoring) { throw UnexpectedMidRunJoin(); }
'@
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ReconnectWaitTests.cs'))
$fixture = $fixture -creplace '\bclass (Peer|PlayerController|GameManager)\b', 'partial class $1'
$code = $fixture.Replace('/* PRODUCT */', $product.Code + "`n" + $adapters).Replace('/* SHARED */', $shared.Code)
Add-Type -TypeDefinition $code -CompilerOptions ($product.CompilerOptions + '/nowarn:0649,0414')
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
