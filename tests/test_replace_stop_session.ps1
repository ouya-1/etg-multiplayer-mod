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
if (Test-Path -LiteralPath (Join-Path $SourceDirectory 'src/EtgMultiplayerMenu.cs')) { $SourceDirectory = Join-Path $SourceDirectory 'src' }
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
    $members = @($Type.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
        } else { $_.Identifier.ValueText -ceq $Name }
    })
    if ($members.Count -ne 1) { throw "Member missing or ambiguous: $Name" }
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
$members = [ordered]@{}
$types = @{}
$specifications = [ordered]@{
    EtgMultiplayerMenu = @('NetworkMenuView', 'BackFromNetworkMenu', 'BeginClientConnection')
    EtgMultiplayerMod = @('ResetLocalSessionState', 'SetManualPeer', 'ClearManualPeer', 'IsClient', 'UseUdpTransport', 'ParseConnectTarget',
        'BuildPacket', 'WritePacketHeader', 'Magic', 'MsgSlotAssign', 'MsgLeaveSession', 'PacketSize', 'NativeLeaveSendCount')
    EtgMultiplayerRestart = @('RetireSessionRecovery')
    EtgMultiplayerHostContinuation = @('ResetClientHostContinuation')
    EtgMultiplayerReconnect = @('PrepareClientRecovery', 'ClearClientInventoryPreparation', 'ReleaseRecoveryProtection',
        'ResetCurrentClientForReconnect', 'ReconnectCurrentClient')
    EtgMultiplayerIdentity = @('BuildSlotAssignment', 'ProtocolRevision')
    EtgMultiplayerSession = @('HandlePeerLeaveRequest', 'DropConnection', 'ReleaseDepartedSeat', 'ReleaseDrillRoomsOnDisconnect')
    EtgMultiplayerSessionLeave = @('HandleRemoteLeave')
    EtgMultiplayerSteamBridge = @('SteamSessionTeardown')
    EtgMultiplayerTeamEntry = @('TeamRoomOpen', 'LeaveNetworkSession', 'CloseTeamRoom')
    EtgMultiplayerFoyerLobby = @('LocalFoyerReady', 'ConnectedLobbyMembers', 'LobbyAdmissionsClear', 'LobbyCharactersKnown',
        'ResetFoyerLobby', 'NoteLobbyEvent', 'NoteMemberMaskChange', 'UpdateLobbyHolds', 'ReleaseLobbyHold',
        'ResetLobbyReadiness', 'CollectLobbyCharacterMask', 'FirstConflictSlot', 'SetOwnLobbyReady',
        'CancelLobbyStart', 'RequestLobbyStart', 'LobbyExclusiveWorkClear', 'LobbyBindingsValid', 'LobbyMissingMembers',
        'TickFoyerLobby', 'AcceptFoyerReady', 'AcceptLobbyAck')
    EtgMultiplayerFoyerGate = @('IsMainFoyerDoor', 'FoyerAssemblyPoint', 'ObserveFoyerSlot', 'FoyerAssemblyMask')
}
if ($SteamPendingSuite) {
    $specifications['EtgMultiplayerMod'] += 'UseSteamTransport'
    $specifications['EtgMultiplayerSteamBridge'] += @('LeaveSteamLobby', 'CloseSteamTransportSessions',
        'SteamIsHostSide', 'StartSteamClientConnect', 'FailSteamConnectAttempt', 'HandleSteamSocketsEvent',
        'CompleteSteamClientBinding', 'SteamIdText')
    $specifications['EtgMultiplayerSteamDirectory'] = @('IsExpectedSteamMember')
}
foreach ($file in $specifications.Keys) {
    $type = Read-Type (Join-Path $SourceDirectory ($file + '.cs')) 'EtgMultiplayerPlugin'
    $types[$file] = $type
    foreach ($name in $specifications[$file]) { $members[$name] = (Read-Member $type $name).ToString() }
}
$dispatch = Read-Member $types['EtgMultiplayerSession'] 'HandlePacket'
$assignment = @($dispatch.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'type == MsgSlotAssign'
})
$leave = @($dispatch.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'type == MsgLeaveSession'
})
$clientLeave = @($dispatch.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'type == MsgLeaveSession' -and
    $_.Statement.ToString().Contains('HandleRemoteLeave();')
})
if ($assignment.Count -ne 1 -or $leave.Count -ne 1 -or $clientLeave.Count -ne 1) { throw 'Admission/leave projection missing or ambiguous.' }
$members['FixtureApplySlotAssignment'] = 'private void FixtureApplySlotAssignment(byte[] data) { byte type = data[4]; ' + $assignment[0].ToString() + '}'
$members['FixtureDispatchHostLeave'] = 'private void FixtureDispatchHostLeave(byte[] data, PeerHandle from) { byte type = data[4]; ' + $leave[0].ToString() + '}'
$members['FixtureDispatchClientLeave'] = 'private void FixtureDispatchClientLeave(byte[] data) { byte type = data[4]; ' + $clientLeave[0].ToString() + '}'
$panel = Read-Member $types['EtgMultiplayerMod'] 'DrawPanel'
$button = @($panel.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Condition.ToString().StartsWith('GUILayout.Button("停止主机 (踢出所有玩家)"')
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
        $_.Condition.ToString().StartsWith('GUILayout.Button("开启主机 (等待玩家加入)"')
    })
    if ($openButton.Count -ne 1 -or $openButton[0].Parent.Parent -ne $hostBranch -or
        $openButton[0].Parent -ne $hostBranch.Statement) { throw 'Open button host branch changed.' }
    $members['ProjectionDrawPanelOpenButton'] = 'private void ProjectionDrawPanelOpenButton() {' + $roleLocal[0].ToString() +
        'if (' + $roleBranch.Condition.ToString() + ') { if (' + $hostBranch.Condition.ToString() + ') {' + $openButton[0].ToString() + '}}}'
    if ($NegativeControl -eq 'ignore-f9-result') {
        $members['ProjectionDrawPanelOpenButton'] = Replace-Once $members['ProjectionDrawPanelOpenButton'] 'if (UseUdpTransport())' 'if (true)'
    }
    $selector = Read-Member $types['EtgMultiplayerMod'] 'UseUdpTransport'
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
    'skip-client-notify' = @('LeaveNetworkSession', 'SendTo(leave, manualPeer);', ';', 'replacement releases old host seat through leave receiver')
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
    'skip-remote-consumer' = @('FixtureDispatchClientLeave', 'HandleRemoteLeave();', ';', 'assigned peer consumes host leave once without reply loop')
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
$generated = @'
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Globalization;
using UnityEngine;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
'@
$generated += ($members.Values -join "`n") + "`n}}`n"
if ($SteamPendingSuite) {
    $capabilities = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerTransport.cs') 'SteamTransportCapabilities'
    $generated = "using Steamworks;`n" + $generated + 'namespace EtgMultiplayer { internal static class SteamTransportCapabilities {' +
        (Read-Member $capabilities 'Sockets').ToString() + '}}'
}
$protocol = Read-Type (Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs') 'WireProtocol'
$generated += 'namespace EtgMultiplayer { public static class WireProtocol {' +
    (Read-Member $protocol 'Revision').ToString() + (Read-Member $protocol 'CompatibilityRevision').ToString() + '}}'
Assert-NoReparseAncestors $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$suiteName = if ($SteamPendingSuite) { 'SteamPendingEntry' } else { 'ReplaceStopSession' }
$generatedPath = Join-Path $output ($suiteName + 'Source.cs')
$executable = Join-Path $output ($suiteName + 'Tests.exe')
$scratch = @($generatedPath, $executable)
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
    $result.boundary = 'Reuses replace/stop product extraction and cleanup. Full SteamLobbySession, SteamConnectFlow and SteamParticipantBindings execute; native SDK/adapters, no-ICE routing policy, member list and game services are bounded endpoints. Phases use actual state-machine methods, never setters/reflection. ValidatingMetadata is synchronous and cannot normally receive a UI click: a named observation is inserted immediately after its unique real phase assignment in a generated copy, and tests only refusal without changing lobby state. Other phases use public transitions; transport/role combinations in the phase matrix isolate selector behavior, while the concrete OpeningTransport attempt uses real StartSteamClientConnect/UseSteamTransport and IsExpectedSteamMember/ExpectedPeer. CompleteSteamClientBinding and HandleSteamSocketsEvent execute for first completion and late completion after cancellation. Full BackFromNetworkMenu, ResetLocalSessionState/retirement, LeaveSteamLobby and CloseSteamTransportSessions perform cancellation over SDK endpoints. F9 AST projection retains isClient initializer, original role/host conditions and full open-button if; layout and unrelated controls are omitted. No actual SDK, Unity, socket, scene load, disk save, full Hello admission, or recovery reconnect rebind. Old replace/stop suite and its 16 controls remain separately selectable; its UDP scenarios now use Idle instead of the former artificial CreatingLobby default. No hashes or WINDOW evidence.'
}
try {
    [IO.File]::WriteAllText($generatedPath, $generated, [Text.UTF8Encoding]::new($false))
    $suiteSources = @((Join-Path $PSScriptRoot 'CancelJoinRecoveryNativeStubs.cs'),
        (Join-Path $PSScriptRoot 'ReplaceStopSessionNativeStubs.cs'))
    if ($SteamPendingSuite) {
        $lobbySource = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerSteamLobby.cs'))
        $lobbySource = Replace-Once $lobbySource 'Phase = SteamLobbyPhase.ValidatingMetadata;' `
            'Phase = SteamLobbyPhase.ValidatingMetadata; SteamPendingObservation.ObserveValidating(this);'
        [IO.File]::WriteAllText($observedLobbyPath, $lobbySource, [Text.UTF8Encoding]::new($false))
        $suiteSources += @($observedLobbyPath, (Join-Path $SourceDirectory 'EtgMultiplayerSteamConnectFlow.cs'),
            (Join-Path $SourceDirectory 'EtgMultiplayerSteamParticipantBindings.cs'),
            (Join-Path $PSScriptRoot 'SteamConnectionRoomPolicyStub.cs'),
            (Join-Path $PSScriptRoot 'SteamPendingEntryNativeStubs.cs'), (Join-Path $PSScriptRoot 'SteamPendingEntryTests.cs'))
    } else {
        $suiteSources += @((Join-Path $PSScriptRoot 'CancelJoinRecoveryTests.cs'), (Join-Path $PSScriptRoot 'ReplaceStopSessionTests.cs'))
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        "/main:EtgMultiplayer.$($suiteName)Tests",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')", "/out:$executable", $generatedPath,
        (Join-Path $SourceDirectory 'EtgMultiplayerLobbyRules.cs'), (Join-Path $SourceDirectory 'EtgMultiplayerTeamEntryWire.cs'),
        (Join-Path $SourceDirectory 'EtgMultiplayerProjectileWire.cs'), (Join-Path $SourceDirectory 'EtgMultiplayerCompatCatalogHello.cs'),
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
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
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
