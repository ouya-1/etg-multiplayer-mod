#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'skip-client-notify', 'skip-host-notify', 'skip-reset', 'skip-retirement',
        'skip-same-target-reconnect', 'same-target-retry-leaves', 'leave-before-validation', 'skip-transport-guard',
        'reset-before-notify', 'steam-before-reset', 'skip-panel-leave', 'panel-load-menu', 'close-no-ui',
        'notify-unassigned', 'prepare-before-leave', 'skip-remote-consumer',
        'skip-pending-gate', 'pending-after-fastpath', 'ignore-f9-result')]
    [string]$NegativeControl = 'none',
    [switch]$SteamPendingSuite
)
$ErrorActionPreference = 'Stop'
$pendingControls = @('skip-pending-gate', 'pending-after-fastpath', 'ignore-f9-result')
if (($SteamPendingSuite -and $NegativeControl -ne 'none' -and $NegativeControl -notin $pendingControls) -or
    (-not $SteamPendingSuite -and $NegativeControl -in $pendingControls)) { throw 'Negative control belongs to a different suite.' }
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'src') -PathType Container) { $SourceDirectory = Join-Path $SourceDirectory 'src' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a fresh direct TEMP child.'
}
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $assembly) }
function Read-Type([string]$Path, [string]$Name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count) { throw "Source parse failed: $Path $errors" }
    $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($types.Count -ne 1) { throw "Type missing or ambiguous: $Path $Name" }
    return $types[0]
}
function Read-Member($Type, [string]$Name) {
    $members = @($Type | ForEach-Object { $_.Members } | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
        } else { $_.Identifier.ValueText -ceq $Name }
    })
    if ($members.Count -ne 1) { throw "Member missing or ambiguous: $Name (matches=$($members.Count))" }
    return $members[0]
}
function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) { throw "Mutation target missing or ambiguous: $NegativeControl" }
    return $Text.Replace($Before, $After)
}
function Assert-NoReparseAncestors([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Reparse ancestor: $cursor" }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
. (Join-Path $PSScriptRoot 'session_authority_projection.ps1')

$sourceFiles = @{}
foreach ($file in Get-EtgmSourceFile $SourceDirectory) {
    if ($sourceFiles.ContainsKey($file.Name)) { throw "Ambiguous source basename: $($file.Name)" }
    $sourceFiles[$file.Name] = $file.FullName
}
function Source-File([string]$Name) {
    if (!$sourceFiles.ContainsKey($Name)) { throw "Missing source: $Name" }
    $sourceFiles[$Name]
}
$authority = Get-SessionAuthorityProjection (Split-Path -Parent (Source-File 'EtgMultiplayerSessionAuthorityCore.cs'))
# The selector uses actual partial declarations, not a second hardcoded member-to-file map.
# Parse this suite's runtime slice; validation still looks across every partial in the slice.
$partialFiles = @($sourceFiles.Keys | Where-Object {
    $_ -match '^EtgMultiplayer(?:Mod\w*|Session\w*|Menu|Restart|HostContinuation|Reconnect|RecoveryState|RecoveryCompletion|Lifecycle|HeroSacrifice|Identity|SteamBridge|SteamDirectory|TeamEntry|FoyerLobby|FoyerGate)\.cs$'
} | ForEach-Object { $sourceFiles[$_] })
$index = New-TestInputIndex -SourceFiles $partialFiles
$plugin = $index.Compilation.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin')
if (!$plugin) { throw 'Missing EtgMultiplayerPlugin' }
$partials = @($plugin.DeclaringSyntaxReferences | ForEach-Object { $_.GetSyntax([Threading.CancellationToken]::None) })
$members = [ordered]@{}
$specifications = [ordered]@{
    EtgMultiplayerMenu = @('NetworkMenuView', 'BackFromNetworkMenu', 'BeginClientConnection', 'ClearPeersAndEnemiesForEntry', 'CancelPendingMenuJoin')
    EtgMultiplayerMod = @('ResetLocalSessionState', 'SetManualPeer', 'ClearManualPeer', 'IsClient', 'UseUdpTransport', 'ParseConnectTarget',
        'BuildPacket', 'WritePacketHeader', 'Magic', 'MsgSlotAssign', 'MsgLeaveSession', 'PacketSize', 'NativeLeaveSendCount')
    EtgMultiplayerModNetworkHeartbeat = @('connectionState', 'link', 'linkError', 'sinceLastRx', 'TransportKind')
    EtgMultiplayerLifecycle = @('RunCleanupStepIsolated', 'ClearTransientRevivals', 'ClearClientLinkEffects', 'ClearClientLinkPresentation',
        'CoopLife', 'coopLives', 'GetCoopLife', 'LifePhaseAlive', 'LifeReasonNone', 'LifeProfileNone')
    EtgMultiplayerRecoveryCompletion = @('RecoveryLifeSame')
    EtgMultiplayerRecoveryState = @('ClientInventoryPreparationPhase', 'ClientInventoryPreparation')
    EtgMultiplayerRestart = @('RetireSessionRecovery')
    EtgMultiplayerHostContinuation = @('ResetClientHostContinuation')
    EtgMultiplayerReconnect = @('PrepareClientRecovery', 'ClearClientInventoryPreparation', 'ReleaseRecoveryProtection',
        'ResetCurrentClientForReconnect', 'ReconnectCurrentClient', 'ClientRecoveryHandshake', 'RetireClientInventoryPreparation')
    EtgMultiplayerIdentity = @('BuildSlotAssignment', 'ProtocolRevision', 'IdentityWireBits', 'ParticipantForSlot')
    EtgMultiplayerSession = @('HandlePeerLeaveRequest', 'DropConnection', 'ReleaseDepartedSeat',
        'ReleaseDrillRoomsOnDisconnect', 'RemovePeerAndRetire', 'ApplyAdmittedSlot', 'ClearClientDisconnectExtras')

    EtgMultiplayerSessionLeave = @('HandleRemoteLeave', 'TickRemoteLeave', 'TryConsumeRemoteLeave',
        'ShouldClearRunMidGameSave', 'RetireSessionForMainMenu', 'NotifyManualPeerOfLeave',
        'remoteLeavePending', 'remoteLeaveWire', 'remoteLeaveEpoch', 'remoteLeaveSource', 'remoteLeavePeer', 'remoteLeaveRetryAt')
    EtgMultiplayerSteamBridge = @('steamNoticeCore','SteamSessionTeardown')
    EtgMultiplayerTeamEntry = @('TeamRoomOpen', 'LeaveNetworkSession', 'CloseTeamRoom', 'ClearPendingSteamJoin')
    EtgMultiplayerFoyerLobby = @('LocalFoyerReady', 'ConnectedLobbyMembers', 'LobbyAdmissionsClear', 'LobbyCharactersKnown',
        'ResetFoyerLobby', 'NoteLobbyEvent', 'NoteMemberMaskChange', 'UpdateLobbyHolds', 'ReleaseLobbyHold',
        'ResetLobbyReadiness', 'CollectLobbyCharacterMask', 'FirstConflictSlot', 'SetOwnLobbyReady',
        'CancelLobbyStart', 'RequestLobbyStart', 'LobbyExclusiveWorkClear', 'LobbyBindingsValid', 'LobbyMissingMembers',
        'TickFoyerLobby', 'AcceptFoyerReady', 'AcceptLobbyAck')
    EtgMultiplayerFoyerGate = @('IsMainFoyerDoor', 'FoyerAssemblyPoint', 'ObserveFoyerSlot', 'FoyerAssemblyMask')
}
if ($SteamPendingSuite) {
    $specifications['EtgMultiplayerMod'] += 'UseSteamTransport'
    $specifications['EtgMultiplayerModNetworkHeartbeat'] += @('boundPort', 'hybridHostTransport')
    $specifications['EtgMultiplayerMenu'] += @('BeginUnifiedHostSession', 'StartHostSession')
    $specifications['EtgMultiplayerSteamBridge'] += @('LeaveSteamLobby', 'CloseSteamTransportSessions',
        'SteamIsHostSide', 'StartSteamClientConnect', 'FailSteamConnectAttempt', 'HandleSteamSocketsEvent',
        'CompleteSteamClientBinding', 'SteamIdText', 'SetSteamNotice', 'pendingSteamRemovedReturnToMenu',
        'OwnSteamId', 'OwnSteamIdValue', 'cachedOwnSteamId', 'cachedOwnSteamIdText')
    $specifications['EtgMultiplayerSteamDirectory'] = @('IsExpectedSteamMember', 'ExpectedSteamLobbyMember',
        'RefreshSteamMembership', 'SteamMembershipRefreshSeconds', 'steamMembershipSnapshot', 'steamMembershipOrder',
        'steamMembershipNames', 'steamMembershipRefreshAt', 'steamMembershipLobby', 'steamMembershipSession',
        'steamMembershipOperation', 'steamMembershipPublishedVersion')
}
foreach ($file in $specifications.Keys) {
    foreach ($name in $specifications[$file]) {
        # Session declares an optional native partial hook. Keep that declaration
        # rather than pulling a game-specific implementation into this fixture.
        $scope = if ($name -ceq 'ReleaseDrillRoomsOnDisconnect') {
            (Read-Type (Source-File 'EtgMultiplayerSession.cs') 'EtgMultiplayerPlugin')
        } else { $partials }
        $members[$name] = (Read-Member $scope $name).ToString()
    }
}
$clientDispatch = Read-Member $partials 'RouteClientSession'
$hostDispatch = Read-Member $partials 'RouteHostSession'
$assignment = @($clientDispatch.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'type == MsgSlotAssign'
})
$admitAssignment = @($clientDispatch.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'type == MsgSlotAssign && !TryAdmitSlotAssignment(data)'
})
$connectionSetup = @($clientDispatch.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq '!peers.TryGetValue(from, out connection)'
})
$leave = @($hostDispatch.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'type == MsgLeaveSession'
})
$clientLeave = @($clientDispatch.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'type == MsgLeaveSession' -and
    $_.Statement.ToString().Contains('HandleRemoteLeave();')
})
if ($assignment.Count -ne 1 -or $admitAssignment.Count -ne 1 -or $connectionSetup.Count -ne 1 -or $leave.Count -ne 1 -or $clientLeave.Count -ne 1) { throw 'Admission/leave projection missing or ambiguous.' }
$binding = 'PeerHandle from = manualPeer; Peer connection; ' + $connectionSetup[0].ToString()
$members['FixtureApplySlotAssignment'] = 'private void FixtureApplySlotAssignment(byte[] data) { byte type = data[4]; ' +
    $binding + $assignment[0].ToString() + '}'
$members['FixtureDispatchHostLeave'] = 'private void FixtureDispatchHostLeave(byte[] data, PeerHandle from) { byte type = data[4]; ' + $leave[0].ToString() + '}'
# Process the real queued consumer after the real receive branch has returned, as the next fixture tick.
$members['FixtureDispatchClientLeave'] = 'private void FixtureDispatchClientLeave(byte[] data) { if (!HasManualPeer) return; FixtureQueueClientLeave(data); TickRemoteLeave(); }'
$members['FixtureQueueClientLeave'] = 'private void FixtureQueueClientLeave(byte[] data) { byte type = data[4]; ' + $binding + $clientLeave[0].ToString() + '}'
$panel = Read-Member $partials 'DrawPanel'
$button = @($panel.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Condition.ToString().StartsWith('GUILayout.Button(MenuText("Stop Host (Disconnect All)", "停止主机 (踢出所有玩家)")', [StringComparison]::Ordinal)
})
if ($button.Count -ne 1) { throw 'DrawPanel stop button projection missing or ambiguous.' }
$hostBranch = $button[0].Parent.Parent.Parent
if ($hostBranch -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -or $hostBranch.Condition.ToString() -ne '!hosting' -or
    $button[0].Parent.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ElseClauseSyntax]) { throw 'Stop button host branch changed.' }
$roleBranch = $hostBranch.Parent.Parent
if ($roleBranch -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -or $roleBranch.Condition.ToString() -ne '!isClient') {
    throw 'Stop button client branch changed.'
}
$roleLocal = @($panel.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
    @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -eq 'isClient' }).Count -eq 1
})
if ($roleLocal.Count -ne 1) { throw 'Stop button role local missing or ambiguous.' }
$members['ProjectionDrawPanelStopButton'] = 'private void ProjectionDrawPanelStopButton() {' + $roleLocal[0].ToString() +
    'if (' + $roleBranch.Condition.ToString() + ') { if (' + $hostBranch.Condition.ToString() + ') {} else {' + $button[0].ToString() + '}}}'
if ($SteamPendingSuite) {
    $openButton = @($panel.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString().StartsWith('GUILayout.Button(MenuText("Start Host (Wait for Players)", "开启主机 (等待玩家加入)")', [StringComparison]::Ordinal)
    })
    if ($openButton.Count -ne 1 -or $openButton[0].Parent.Parent -ne $hostBranch -or
        $openButton[0].Parent -ne $hostBranch.Statement) { throw 'Open button host branch changed.' }
    $members['ProjectionDrawPanelOpenButton'] = 'private void ProjectionDrawPanelOpenButton() {' + $roleLocal[0].ToString() +
        'if (' + $roleBranch.Condition.ToString() + ') { if (' + $hostBranch.Condition.ToString() + ') {' + $openButton[0].ToString() + '}}}'
    if ($NegativeControl -eq 'ignore-f9-result') {
        # F9 now reaches the UDP gate through BeginUnifiedHostSession's LAN fallback.
        $members['StartHostSession'] = Replace-Once $members['StartHostSession'] 'if (!UseUdpTransport())' 'if (false)'
    }
    $selector = Read-Member $partials 'UseUdpTransport'
    $pendingGate = @($selector.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().Contains('steamLobby.Phase')
    })
    $udpFastpath = @($selector.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().Contains('activeTransportKind == TransportKind.Udp')
    })
    if ($pendingGate.Count -ne 1 -or $udpFastpath.Count -ne 1) { throw 'UDP pending/fastpath extraction changed.' }
    if ($NegativeControl -in @('skip-pending-gate', 'pending-after-fastpath')) {
        $members['UseUdpTransport'] = Replace-Once $members['UseUdpTransport'] $pendingGate[0].ToString() ''
        if ($NegativeControl -eq 'pending-after-fastpath') {
            $members['UseUdpTransport'] = Replace-Once $members['UseUdpTransport'] $udpFastpath[0].ToString() `
                ($udpFastpath[0].ToString() + "`n" + $pendingGate[0].ToString())
        }
    }
}
$mutations = @{
    'skip-client-notify' = @('NotifyManualPeerOfLeave', 'SendTo(leave, manualPeer);', ';', 'replacement releases old host seat through leave receiver')
    'skip-host-notify' = @('LeaveNetworkSession', 'SendTo(leave, peer.Key);', ';', 'host exit notifies every assigned peer only when requested')
    'skip-reset' = @('LeaveNetworkSession', 'ResetLocalSessionState();', ';', 'shared Steam teardown enters after session flags clear')
    'skip-retirement' = @('ResetLocalSessionState', 'RetireSessionRecovery();', ';', 'replacement or stop retires old recovery work')
    'skip-same-target-reconnect' = @('BeginClientConnection', 'if (ReconnectCurrentClient(handle)) return true;', ';', 'same target reconnect preserves session and recovery through actual reset')
    'same-target-retry-leaves' = @('BeginClientConnection', 'hosting || (HasManualPeer && !manualPeer.Equals(handle))', 'hosting || HasManualPeer', 'same target pre-run retry prepares without retiring network session')
    'leave-before-validation' = @('BeginClientConnection', 'if (listenFailed)', 'LeaveNetworkSession("replace-session", true); if (listenFailed)', 'rejected entry preserves old session before any leave')
    'skip-transport-guard' = @('BeginClientConnection', 'if (!UseUdpTransport())', 'if (false)', 'rejected entry preserves old session before any leave')
    'skip-panel-leave' = @('ProjectionDrawPanelStopButton', 'LeaveNetworkSession("panel-stop", true);', ';', 'host exit notifies every assigned peer only when requested')
    'panel-load-menu' = @('ProjectionDrawPanelStopButton', 'LeaveNetworkSession("panel-stop", true);', 'LeaveNetworkSession("panel-stop", true); GameManager.Instance.LoadMainMenu();', 'local panel or replacement never loads main menu')
    'close-no-ui' = @('CloseTeamRoom', 'SetNetworkMenuView(NetworkMenuView.Choose);', ';', 'remote host-left keeps native menu destination for current phase')
    'notify-unassigned' = @('LeaveNetworkSession', 'if (peer.Value.assignedSlot > 0)', 'if (true)', 'host notifies assigned peers before local retirement')
    'skip-remote-consumer' = @('FixtureQueueClientLeave', 'HandleRemoteLeave();', ';', 'assigned peer consumes host leave once without reply loop')
}
$expectedFailure = ''
if ($SteamPendingSuite -and $NegativeControl -ne 'none') {
    $expectedFailure = if ($NegativeControl -eq 'ignore-f9-result') { 'FAIL F9 open honors UDP refusal' }
        else { 'FAIL pending Steam rejects actual client entry' }
}
if ($mutations.ContainsKey($NegativeControl)) {
    $mutation = $mutations[$NegativeControl]
    $members[$mutation[0]] = Replace-Once $members[$mutation[0]] $mutation[1] $mutation[2]
    $expectedFailure = 'FAIL ' + $mutation[3]
}
if ($NegativeControl -eq 'reset-before-notify') {
    $members['LeaveNetworkSession'] = Replace-Once $members['LeaveNetworkSession'] 'ResetLocalSessionState();' ';'
    $members['LeaveNetworkSession'] = Replace-Once $members['LeaveNetworkSession'] 'byte[] leave = BuildPacket(MsgLeaveSession, 0, Vector3.zero);' `
        'ResetLocalSessionState(); byte[] leave = BuildPacket(MsgLeaveSession, 0, Vector3.zero);'
    $expectedFailure = 'FAIL replacement releases old host seat through leave receiver'
}
if ($NegativeControl -eq 'steam-before-reset') {
    $members['LeaveNetworkSession'] = Replace-Once $members['LeaveNetworkSession'] 'SteamSessionTeardown(reason);' ';'
    $members['LeaveNetworkSession'] = Replace-Once $members['LeaveNetworkSession'] 'ResetLocalSessionState();' 'SteamSessionTeardown(reason); ResetLocalSessionState();'
    $expectedFailure = 'FAIL shared Steam teardown enters after session flags clear'
}
if ($NegativeControl -eq 'prepare-before-leave') {
    $members['BeginClientConnection'] = Replace-Once $members['BeginClientConnection'] 'PrepareClientRecovery(handle);' ';'
    $members['BeginClientConnection'] = Replace-Once $members['BeginClientConnection'] 'if (hosting || (HasManualPeer && !manualPeer.Equals(handle)))' `
        'PrepareClientRecovery(handle); if (hosting || (HasManualPeer && !manualPeer.Equals(handle)))'
    $expectedFailure = 'FAIL replacement notifies old host before reset and rebinding'
}
# The retired fixture deliberately substitutes game/transport/filesystem endpoints.
# All admission/leave/rebind methods and all business assertions above remain product.
$fixtureEndpoints = @"
private readonly List<int> stateCoalescer = new List<int>(), personalGunSelectSources = new List<int>(), peerFloorMismatchSince = new List<int>(), hostCommittedRecoveryJournals = new List<int>();
private Guid runId;
private void ClearTimedOutFloorGate() {}
private void ResetSequentialPastQueue() {}
private static class PastSceneVisual { public static void ClearShaderCache() {} }
private void ResetGoopWireSession() {}
private void ResetIdentityAnnouncements() {}
private void ResetSharedKeysForNewRun() {}
private void ResetBlankBossCapForNewRun() {}
private void OnCultistSessionLeftInFoyer() {}
private void ResetHeartStorageSession() {}
private void CompleteClientRecoveryWrite(bool wait) {}
private void WaitForIncomeRecoveryWrite() {}
private string clientRecoveryPath, lobbyStartRefusal;
private bool clientRecoveryReloadRequired, pickupOutcomeCapacityBlocked;
private readonly Dictionary<string,byte[]> failedClientRecoveryWrites = new Dictionary<string,byte[]>();
private byte[] bufferedClientJournal;
private void RetryFailedClientRecoveryWrite(string path) { throw new InvalidOperationException("Unexpected file retry"); }
private byte[] ReadRecoveryFile(string path, byte kind) { throw new InvalidOperationException("Unexpected file read"); }
private void LoadBufferedClientJournal() { throw new InvalidOperationException("Unexpected file decode"); }
private void SetRecoveryError(string text) { throw new InvalidOperationException(text); }
private object recoveryFlagSearchFoyer, recoveryFlagSearchJournal;
private float recoveryFlagSearchAt;
private void ResetRatMazeRecoveryBaseline() {}
private void CancelLocalClone() {}
private void ClearBossAssemblies() {}
private void ClearPastScene() {}
private void ClearPendingEnemyHits() { pendingEnemyHits.Clear(); }
private bool FlushRecoveryWrites(bool journal = false, bool income = false) { PersistClientRecovery(); return true; }
private void ClearRemotePlayers() { remotePlayers.Clear(); }
private sealed class ShrineFixture { public void ReleaseReservationsForSlot(int slot, uint binding) {} }
private readonly ShrineFixture shrineLedger = new ShrineFixture();
private readonly Dictionary<Guid,int> dropReceiptWindows = new Dictionary<Guid,int>();
private void RetireActiveItemAnswersForRebind(int slot, Guid identity) {}
private void ResetHeartStorageSlot(byte slot) {}
private void ClearSlotVitalsEquipment(int slot) {}
private void RetireCoinAnnounceWindow(Guid identity, Guid incarnation) {}
private void EnsureBlankRequestNamespace() {}
private void ClearLocalActiveItemBinding(int oldSlot, int newSlot, bool wireChanged, bool resetOrdinal) {}
private bool TryMatchCrossTransportClientJournal() { return pendingClientJournal != null; }
private bool lobbyGameplayBegun, lobbyGameplayBeginSeen, clientHotJoinWarpPending, pendingRuleEditMenu, leavingSession;
private int lobbyLoadMembers, clientHotJoinWarpFloor;
private sealed class FloorDescriptor { public int generation; public uint epoch; public byte lobbyMembers; }
private FloorDescriptor currentFloorDescriptor, clientFloorWait;
private PeerHandle clientFloorWaitHost;
private const float RecoveryPersistSeconds = 3f;
private bool settlementPending, settlementFinalized;
private static class SaveManager { public static void DeleteCurrentSlotMidGameSave() {} }
private uint challengeCommitEpoch, challengeCommitStartId, lobbyConfigRevision, rejectedConfigRevision;
private int rejectedBalance;
private bool lobbyStartSuppressed, lobbyDifficultyKnown, foyerRushFrozen;
private byte lobbySteamOriginMask, lastPublishedLobbyHoldMask;
private RunDifficultyRules lobbyDifficulty = RunDifficultyRules.CreateNormal();
private RunDifficultyRules LoadLocalHostDifficultyPreference() { return RunDifficultyRules.CreateNormal(); }
private bool IsSteamPeerHandle(PeerHandle peer) { return activeTransportKind == TransportKind.Steam; }
private void SendFoyerShortcutStateToPeer(Peer peer) {}
private void ShowLayoutNotice(string value, float seconds) {}
private void ShowTeamRoom() { SetNetworkMenuView(NetworkMenuView.Choose); }
private void TickCultistFoyerOnlineState() {}
private sealed class RushSelectionFixture { public bool IsBossRush, IsSuperBossRush; }
private sealed class RushSelectionBox { public RushSelectionFixture Value = new RushSelectionFixture(); }
private readonly RushSelectionBox foyerRushSelection = new RushSelectionBox();
private sealed class FixtureRushElevator {
    public object TriggerShortcut() { throw new InvalidOperationException("Unexpected shortcut"); }
    public void StartCoroutine(object routine) { throw new InvalidOperationException("Unexpected shortcut coroutine"); }
}
private FixtureRushElevator foyerRushElevator;
private sealed class FixtureNetworkMenu { public bool IsVisible = true; }
private bool CommitLobbyChallengeStart() { return lobbyDifficulty.ChallengeMode == 0; }
private enum TrackedStats { META_CURRENCY }
private sealed class GameStatsManager {
    public static readonly GameStatsManager Instance = new GameStatsManager();
    public float GetPlayerStatValue(TrackedStats stat) { return 0f; }
}
"@
$members['FixtureNativeEndpoints'] = $fixtureEndpoints
$members['SessionAuthority'] = $authority.Members
$generated = @'
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Globalization;
using System.Runtime.InteropServices;
using UnityEngine;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
'@
$generated += ($members.Values -join "`n") + "`n}}`n" + $authority.Core + "`n"
if ($SteamPendingSuite) {
    $capabilities = Read-Type (Source-File 'EtgMultiplayerTransport.cs') 'SteamTransportCapabilities'
    $roomText = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.SteamRoomText'
    $generated = "using Steamworks; using System.Text;`n" + $generated + 'namespace EtgMultiplayer {' + $roomText.Source +
        'internal static class SteamTransportCapabilities {' +
        (Read-Member $capabilities 'Sockets').ToString() + '}}'
}
$revival = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CoopRevivalKind'
$generated += 'namespace EtgMultiplayer {' + $revival.Source + '}'
$protocol = Read-Type (Source-File 'EtgMultiplayerProtocol.cs') 'WireProtocol'
$generated += 'namespace EtgMultiplayer { public static class WireProtocol {' +
    (Read-Member $protocol 'Revision').ToString() + (Read-Member $protocol 'CompatibilityRevision').ToString() + '}}'
Assert-NoReparseAncestors $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$suiteName = if ($SteamPendingSuite) { 'SteamPendingEntry' } else { 'ReplaceStopSession' }
$generatedPath = Join-Path $output ($suiteName + 'Source.cs')
$executable = Join-Path $output ($suiteName + 'Tests.exe')
$nativeFixturePath = Join-Path $output 'CancelJoinRecoveryNativeAdapted.cs'
$menuFixturePath = Join-Path $output 'ReplaceStopSessionNativeAdapted.cs'
$scratch = @($generatedPath, $executable, $nativeFixturePath, $menuFixturePath)
$observedLobbyPath = Join-Path $output 'SteamLobbyObserved.cs'
if ($SteamPendingSuite) { $scratch += $observedLobbyPath }
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1108; negativeControl = $NegativeControl; expectedFailure = $expectedFailure
    expectedFailureMatched = $null; sourceDirectory = $SourceDirectory
    compileExit = $null; testExit = $null; cleanup = 'NOT_RUN'; outputOwner = $owner
    nativeUnityExecution = $false; gameAssemblyLoaded = $false; window = 'NOT_USED'
    boundary = 'Full product BeginClientConnection, IPv4 parser, UseUdpTransport, ReconnectCurrentClient/ResetCurrentClientForReconnect, LeaveNetworkSession, CloseTeamRoom, ResetLocalSessionState, RetireSessionRecovery, recovery preparation/protection release and HandleRemoteLeave execute. Reuses #1094 host leave/slot assignment projections, full BuildPacket/WritePacketHeader/BuildSlotAssignment, TeamEntryWire and full host seat release methods. Named AST DrawPanel projection retains isClient initializer, original host/client conditions and complete stop-button if; omits surrounding layout and unrelated controls. Client host-left projection retains original MsgLeaveSession branch; packet admission/authentication and transport acceptance are outside scope. Seeded two admitted recipients and one unassigned connection exercise actual notification loops. SendTo synchronously dispatches bytes to recipients with separate GameManager stand-ins; LoadMainMenu and ForceUnpause count endpoints, no native scene load. SteamSessionTeardown is actual; LeaveSteamLobby records endpoint entry flags only for shared leave callers, while existing in-run host-left teardown order is preserved. UDP HandleFor maps distinct fixture ports to handles, not real sockets; same-target identity, persistence and ProtectForRecovery endpoints do not establish disk or network reconnect. Retirement and recovery save references are real product control flow over seeded in-memory records; combat/peer/floor/NPC/UI services remain #1094 endpoints. This is #1108 replacement/stop coverage, not #709 B/C epoch or binding self-healing evidence; no Unity, Steam, pixels or full recovery transaction execution.'
}
if ($SteamPendingSuite) {
    $result.issue = 1119
    $result.boundary = 'Reuses replace/stop product extraction and cleanup. Full SteamLobbySession, SteamConnectFlow and SteamParticipantBindings execute; native SDK/adapters, no-ICE routing policy, member list and game services are bounded endpoints. Phases use actual state-machine methods, never setters/reflection. ValidatingMetadata is synchronous and cannot normally receive a UI click: a named observation is inserted immediately after its unique real phase assignment in a generated copy, and tests only refusal without changing lobby state. Other phases use public transitions; transport/role combinations in the phase matrix isolate selector behavior, while the concrete OpeningTransport attempt uses real StartSteamClientConnect/UseSteamTransport and IsExpectedSteamMember/ExpectedPeer. CompleteSteamClientBinding and HandleSteamSocketsEvent execute for first completion and late completion after cancellation. Full BackFromNetworkMenu, ResetLocalSessionState/retirement, LeaveSteamLobby and CloseSteamTransportSessions perform cancellation over SDK endpoints. F9 AST projection retains isClient initializer, original role/host conditions and full open-button if; unified hosting executes the LAN fallback with native content unavailable. RefreshSteamMembership reads the fixture SDK roster. Layout and unrelated controls are omitted. No actual SDK, Unity, socket, scene load, disk save, full Hello admission, or recovery reconnect rebind. Old replace/stop suite and its 16 controls remain separately selectable; its UDP scenarios now use Idle instead of the former artificial CreatingLobby default. No hashes or WINDOW evidence.'
}
try {
    [IO.File]::WriteAllText($generatedPath, $generated, [Text.UTF8Encoding]::new($false))
    # The shared fixture has two declarations for the same flag. Normalize the
    # generated copy only; the field itself and all user-visible checks remain.
    $nativeFixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CancelJoinRecoveryNativeStubs.cs'))
    # Use one production core. Adapt only the isolated legacy fixture declarations and staging calls.
    $nativeFixture = Replace-Once $nativeFixture 'private bool hosting, sessionStarted, HasManualPeer,' 'private bool HasManualPeer,'
    $nativeFixture = Replace-Once $nativeFixture 'private byte mySlot, lastSentIdentity' 'private byte lastSentIdentity'
    $nativeFixture = Replace-Once $nativeFixture 'private uint sessionEpoch, localOriginBinding,' 'private uint localOriginBinding,'
    $nativeFixture = Replace-Once $nativeFixture 'private int hostFloorCounter, myFloor;' ''
    # The connection and recovery cores own these values; never shadow their read-only aliases.
    $nativeFixture = Replace-Once $nativeFixture 'private enum LinkState { Idle, Listening, Connecting, Connected }' ''
    $nativeFixture = Replace-Once $nativeFixture 'private LinkState link;' ''
    $nativeFixture = Replace-Once $nativeFixture 'private enum TransportKind { Udp, Steam }' ''
    $nativeFixture = Replace-Once $nativeFixture 'private string linkError;' ''
    $nativeFixture = Replace-Once $nativeFixture 'startLoadTimer, sinceLastRx, helloTimer' 'startLoadTimer, helloTimer'
    $nativeFixture = Replace-Once $nativeFixture 'ClientRecoveryJournal pendingClientJournal, availableClientJournal;' 'ClientRecoveryJournal availableClientJournal;'
    $nativeFixture = Replace-Once $nativeFixture 'bool clientRecoveryRequired, clientRecoveryApplied,' 'bool clientRecoveryApplied,'
    $nativeFixture = Replace-Once $nativeFixture 'object clientRecoveryHandshake, clientHostReceiver, checkpointGenerationContext, clientInventoryPreparation;' 'object clientHostReceiver, checkpointGenerationContext; private ClientInventoryPreparation clientInventoryPreparation;'
    $nativeFixture = Replace-Once $nativeFixture 'private void ClearClientDisconnectExtras() { }' ''
    $nativeFixture = Replace-Once $nativeFixture 'mySlot = 0;' 'sessionAuthority.ReleaseSlot();'
    $nativeFixture = Replace-Once $nativeFixture 'sessionStarted = true;' 'sessionAuthority.PublishSessionStart();'
    $nativeFixture = Replace-Once $nativeFixture 'private bool recoverySavedPreventDamage, localDowned, DebugModeEnabled, DebugGodModeSelected;' 'private bool recoverySavedPreventDamage, DebugModeEnabled, DebugGodModeSelected;'
    $nativeFixture = Replace-Once $nativeFixture 'public uint binding = 17;' 'public uint binding = 17, originBinding = 17; public bool checkpointDeflate, playerShotShell, stablePoof; public Guid incarnationId; public int lastDropOperation;'
    $nativeFixture = Replace-Once $nativeFixture 'coopLives = new Dictionary<int, int>(), ' ''
    $nativeFixture = Replace-Once $nativeFixture 'object crestConversation, clientFloorWait;' 'object crestConversation;'
    $nativeFixture = Replace-Once $nativeFixture 'HashSet<Guid> acknowledged = new HashSet<Guid>();' 'HashSet<Guid> acknowledged = new HashSet<Guid>(), beneficiaries = new HashSet<Guid>();'
    $nativeFixture = Replace-Once $nativeFixture 'public string CurrentLobbyId = ""; public SteamLobbyPhase Phase;' 'public string CurrentLobbyId = ""; public SteamLobbyPhase Phase; public void NoteSessionEstablished() {} public void NoteBaselineInstalled() {}'
    [IO.File]::WriteAllText($nativeFixturePath, $nativeFixture, [Text.UTF8Encoding]::new($false))
    $menuFixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ReplaceStopSessionNativeStubs.cs'))
    $menuFixture = Replace-Once $menuFixture 'private object networkMenu = new object();' 'private FixtureNetworkMenu networkMenu = new FixtureNetworkMenu();'
    [IO.File]::WriteAllText($menuFixturePath, $menuFixture, [Text.UTF8Encoding]::new($false))
    $suiteSources = @($nativeFixturePath, $menuFixturePath, (Source-File 'EtgMultiplayerSteamNoticeCore.cs'))
    if ($SteamPendingSuite) {
        $lobbySource = [IO.File]::ReadAllText((Source-File 'EtgMultiplayerSteamLobby.cs'))
        $lobbySource = Replace-Once $lobbySource 'Phase = SteamLobbyPhase.ValidatingMetadata;' `
            'Phase = SteamLobbyPhase.ValidatingMetadata; SteamPendingObservation.ObserveValidating(this);'
        [IO.File]::WriteAllText($observedLobbyPath, $lobbySource, [Text.UTF8Encoding]::new($false))
        $suiteSources += @($observedLobbyPath, (Source-File 'EtgMultiplayerSteamConnectFlow.cs'),
            (Source-File 'EtgMultiplayerSteamParticipantBindings.cs'),
            (Join-Path $PSScriptRoot 'SteamConnectionRoomPolicyStub.cs'))
        $fixtures = @{
            SteamPendingEntryNativeStubs = @{
                'public static class SteamMatchmaking' = 'public static partial class SteamMatchmaking'
                'private static string OwnSteamId()' = 'internal static string FixtureOwnSteamId()'
                'private readonly List<string> steamMembershipSnapshot = new List<string>();' = ''
            }
            SteamPendingEntryTests = @{
                'plugin.steamMembershipSnapshot.AddRange(plugin.actualSteamMembers);' = 'SteamMatchmaking.Members = new System.Collections.Generic.List<string>(plugin.actualSteamMembers);'
                'plugin.pendingClientJournal = plugin.availableClientJournal;' = 'plugin.clientRecoveryGate.StageJournal(plugin.availableClientJournal);'
                'plugin.hosting = role == "host"; plugin.sessionStarted = role == "session";' = 'plugin.SeedSessionAuthority(host:role == "host", started:role == "session");'
            }
        }
    } else {
        $fixtures = @{
            CancelJoinRecoveryTests = @{
                'networkMenuView = NetworkMenuView.Connecting, link = LinkState.Connecting,' = 'networkMenuView = NetworkMenuView.Connecting,'
                'steamLobby = new SteamLobby { Phase = SteamLobbyPhase.Idle }, linkError = "old error"' = 'steamLobby = new SteamLobby { Phase = SteamLobbyPhase.Idle }'
                'Instance = plugin;' = 'plugin.connectionState.SetLinkWithError(LinkState.Connecting, "old error"); Instance = plugin;'
                'clientRecoveryRequired = clientRecoveryApplied = recoverySelectingCharacter = true;' = 'clientRecoveryGate.RequireJournalRecovery(); clientRecoveryApplied = recoverySelectingCharacter = true;'
                'clientRecoveryHandshake = new object(); clientInventoryPreparation = new object();' = 'clientRecoveryGate.BindValidatedHandshake(new ClientRecoveryHandshake()); clientInventoryPreparation = new ClientInventoryPreparation { phase = ClientInventoryPreparationPhase.Prepared };'
                'host.coopLives.Add(1, 9);' = 'host.coopLives.Add(1, new CoopLife { identity = seat.participantId, lifeRevision = 9u });'
                'hosting = true; Foyer.DoMainMenu' = 'SeedSessionAuthority(host:true); Foyer.DoMainMenu'
                'new EtgMultiplayerPlugin { hosting = true, sessionStarted = inRun };' = 'new EtgMultiplayerPlugin(); host.SeedSessionAuthority(host:true, started:inRun);'
                'client.hosting = !target; client.sessionStarted = true;' = 'client.SeedSessionAuthority(host:!target, started:true);'
                'client.sessionStarted = true; client.SeedRecoveryWork();' = 'client.SeedSessionAuthority(started:true); client.SeedRecoveryWork();'
                'client.mySlot = 1;' = 'client.SeedSessionAuthority(slot:1);'
            }
            ReplaceStopSessionTests = @{
                'plugin.hosting = host; plugin.sessionStarted = started; plugin.sessionEpoch = 37;' = 'plugin.SeedSessionAuthority(host:host, started:started, epoch:37);'
                'new EtgMultiplayerPlugin { hosting = true, sessionStarted = true };' = 'new EtgMultiplayerPlugin(); oldHost.SeedSessionAuthority(host:true, started:true);'
            }
        }
    }
    foreach ($name in $fixtures.Keys) {
        $text = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "$name.cs"))
        foreach ($pair in $fixtures[$name].GetEnumerator()) { $text = Replace-Once $text $pair.Key $pair.Value }
        $path = Join-Path $output "$name.cs"
        $scratch += $path
        [IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($false))
        $suiteSources += $path
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        "/main:EtgMultiplayer.$($suiteName)Tests",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')", "/out:$executable", $generatedPath,
        (Source-File 'EtgMultiplayerConnectionStateCore.cs'), (Source-File 'EtgMultiplayerClientRecoveryGateCore.cs'),
        (Source-File 'PoseBufferSlot.cs'), (Source-File 'EtgMultiplayerLobbyRules.cs'), (Source-File 'EtgMultiplayerTeamEntryWire.cs'),
        (Source-File 'EtgMultiplayerProjectileWire.cs'), (Source-File 'EtgMultiplayerCompatCatalogHello.cs'), (Source-File 'EtgMultiplayerDifficultyRules.cs'),
        (Join-Path $PSScriptRoot 'StockPickupWireMapStub.cs')) + $suiteSources
    if ($SteamPendingSuite) { $arguments += '/define:STEAM_PENDING' }
    $compile = @(& $compiler @arguments 2>&1); $result.compileExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $output 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
    if ($result.compileExit -ne 0) { throw 'Fixture compile failed; see compile.log.' }
    $testOutput = @(& $executable 2>&1); $result.testExit = $LASTEXITCODE
    $testOutput = [string[]]$testOutput
    [IO.File]::WriteAllLines((Join-Path $output 'test.log'), $testOutput, [Text.UTF8Encoding]::new($false))
    $testOutput | Write-Output
    $result.checks = @($testOutput | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($testOutput | Where-Object { $_ -match '^FAIL ' })
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.checks -eq 0 -or $result.failures.Count) { throw 'Replace/stop baseline failed; see test.log.' }
        if ($SteamPendingSuite -and @($testOutput | Where-Object { $_ -match '^STEAM_PENDING_ENTRY checks=\d+ failures=0$' }).Count -ne 1) {
            throw 'Steam pending suite did not finish normally.'
        }
        $result.status = 'PASS_OFFLINE_ONLY'
    } else {
        $result.expectedFailureMatched = $result.failures.Count -eq 1 -and $result.failures[0] -ceq $expectedFailure
        if ($result.testExit -ne 1 -or -not $result.expectedFailureMatched) { throw "Negative control missed expected FAIL: $expectedFailure" }
        $result.status = 'EXPECTED_BUSINESS_REJECTION'
    }
}
catch { $result.status = 'FAIL'; $result.failure = $_.Exception.Message; throw }
finally {
    $canWriteResult = $false
    try {
        Assert-NoReparseAncestors $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $canWriteResult = $true
        $exeName = [IO.Path]::GetFileName($executable)
        $consumers = @(Get-CimInstance Win32_Process -Filter "Name='$exeName'" -Property ProcessId,ExecutablePath -ErrorAction Stop |
            Where-Object { $_.ExecutablePath -and [StringComparer]::OrdinalIgnoreCase.Equals($_.ExecutablePath, $executable) })
        if ($consumers.Count) { throw 'Output has an active consumer.' }
        foreach ($path in $scratch) {
            $absolute = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($absolute) -ne $output) { throw "Scratch outside output: $path" }
            Assert-NoReparseAncestors $absolute
            if (Test-Path -LiteralPath $absolute) {
                if ((Get-Item -LiteralPath $absolute -Force).PSIsContainer) { throw "Scratch is a directory: $absolute" }
                if ((Get-Acl -LiteralPath $absolute).Owner -ne $owner) { throw "Scratch owner changed: $absolute" }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $result.cleanup = 'DELETED_SCRATCH_LOGS_RETAINED'
    }
    catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally {
        if ($canWriteResult) { $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8 }
        else { $result | ConvertTo-Json -Depth 5 | Write-Output }
    }
}
