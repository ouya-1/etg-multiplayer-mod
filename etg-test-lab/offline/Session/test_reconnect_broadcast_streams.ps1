#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'),
    [string]$OutputDirectory,
    [ValidateSet('none', 'drop-all', 'host-generation', 'adapter-host', 'drop-release')][string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
. (Join-Path $PSScriptRoot '../Gameplay/test_track_n3_state.ps1')
function No-Reparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
function Read-Plugin([string]$File) {
    $path = Resolve-N3Source $source $File
    No-Reparse $path
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
    if ($errors.Count) { throw "Source parse failed: $File $errors" }
    $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if (!$types.Count) { throw "Missing plugin declaration: $File" }
    # Mod.cs has two partial declarations; Read-Member still rejects duplicate members.
    foreach ($part in $types) {
        if ($part.Parent.Name.ToString() -cne 'EtgMultiplayer' -or 'partial' -cnotin $part.Modifiers.Text) {
            throw "Unexpected plugin declaration in $File"
        }
    }
    return $types
}
function Read-Member($Type, [string]$Name) {
    $found = @($Type.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
        } else { $_.Identifier.ValueText -ceq $Name }
    })
    if ($found.Count -ne 1) { throw "Member missing or ambiguous: $Name" }
    return $found[0]
}
$specifications = [ordered]@{
    'EtgMultiplayerWorld.cs' = @('catalogSendCursor','RetireCatalogTransfer')
    'EtgMultiplayerProfiler.cs' = @('workGovernor')
    'EtgMultiplayerSteamBridge.cs' = @('steamNoticeCore','steamBoundPeerHandle','SteamBoundPeerHandleCore')
    'EtgMultiplayerFoyerBossRush.cs' = @('admissionAttemptId')
    'EtgMultiplayerSessionAuthorityAccess.cs' = @('runIdentityHello')
    'EtgMultiplayerCoinAttract.cs' = @('coinAttractSnapshot','CoinAttractSnapshotFrameCore')
    'EtgMultiplayerReconnect.cs' = @('ReconnectCurrentClient', 'ResetCurrentClientForReconnect', 'ResetUnstartedClientForRebind', 'RebindSteamClientForReconnect')
    'EtgMultiplayerMenu.cs' = @('BeginClientConnection', 'ClearPeersAndEnemiesForEntry')
    'EtgMultiplayerModNetworkHeartbeat.cs' = @('connectionState','link','linkError','sinceLastRx','IsClient', 'SetManualPeer', 'ClearManualPeer')
    'EtgMultiplayerChallengeRoomTransport.cs' = @('receiveFlow','DropDeferredPacketsFrom')
    'EtgMultiplayerModEnemyLifecycle.cs' = @('ClearDeathDescriptorResends')
    'EtgMultiplayerMod.cs' = @('MsgLeaveSession', 'NativeLeaveSendCount', 'PacketSize', 'BuildPacket', 'WritePacketHeader','MaxPeers','lobbyPanelInput')
    'EtgMultiplayerSession.cs' = @('RunSlotCleanupIsolated','ClearRetiredSlotVisuals','DiscardConnectionWork', 'ReleaseDrillRoomsOnDisconnect','sessionAdmission','rosterAnnouncements')
    'EtgMultiplayerLifecycle.cs' = @('RunCleanupStepIsolated','ClearTransientRevivals','ClearClientLinkEffects','ClearClientLinkPresentation')
    'EtgMultiplayerBlanks.cs' = @('MsgBlankUsed', 'BlankDatagramSize', 'BlankCapabilityRevisionOffset',
        'BlankCapabilityCountOffset', 'BlankCapabilityIdsOffset', 'BlankFlagSilent', 'BlankFlagBreaksWalls',
        'BlankFlagBreaksObjects', 'BlankFlagRelay', 'BlankFlagReflectsBullets', 'BlankAckRejected', 'BlankAckAccepted', 'BlankAckExecuted', 'BlankReasonNone',
        'BlankReasonBusy', 'BlankReasonStale', 'BlankReasonInvalid', 'PendingBlankCapacity', 'BlankRequestsPerConnection',
        'BlankReplayExpiry', 'BlankRelayRetransmits', 'BlankRelayRetransmitInterval', 'PendingBlankRequest',
        'blankPendingRequests', 'PendingBlankReplay', 'pendingBlankReplays', 'blankStreams', 'BlankNamespace',
        'BlankReceiverFor', 'BlankRelayReceiver', 'NormalizedBlankFloor', 'DropBlankFloorNamespaces',
        'BlankRelayGapGrace', 'blankRelayGapSince', 'blankRelayGapSeq', 'TickBlankRelayGap', 'BeginBlankFloorNamespace',
        'ResetBlankRelayGap', 'TickHostBlankGaps', 'IsCurrentBlankOwner', 'BlankEffectOutcome', 'ExecuteDeferredBlank',
        'BlankFlagBossManual', 'ReadBlankBossMarker', 'BlankBaselineMarker', 'BlankAudience', 'blankAudience',
        'blankServiceAt', 'blankServiceOrder', 'blankHostGapsAbandoned', 'lastBlankRequestPacket',
        'BlankIsCausalHead', 'AbortBlankTxn', 'BlankPayloadHash', 'BlankRelay', 'blankRelays',
        'DescribeBlank', 'HandleBlankUsed', 'FindPeerBySlot', 'DiscardHostBlankQueue', 'HandleBlankRelay',
        'BroadcastBlankRelay', 'BuildBlankDatagram', 'TickBlankRelay', 'TickDeferredBlanks', 'ExecuteClientBlankReplay',
        'ClearBlankTransactions','worldReplayOrigin','WorldReplayOriginContextCore','currentEnvelopeBinding')
    'EtgMultiplayerBossRevival.cs' = @('DeathStreamState','deathStreamState','NextDeathStreamSeq',
        'OfferDeathPacketToStream','TickDeathStreamGap','SendDeathAckIfDue','HandleDeathAckPacket',
        'ForgetDeathAckForSlot','ClearDeathStreamState')
}
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = 1110; sourceDirectory = $source; negativeControl = $NegativeControl
    compileExit = $null; testExit = $null; checks = 0; failures = @(); executionErrors = @(); cleanup = 'NOT_RUN'
    nativeUnityExecution = $false; networkExecution = $false; members = @(); projections = @()
    boundary = 'Full reconnect tail, UDP BeginClientConnection and Sockets Rebind execute; IsClient, address parsing, SetManualPeer, ClearManualPeer and deferred transport retirement are product. Hosts clear the manual peer and use local slot zero. Sockets refusal checks both the caller host and a wrong identity returned by the adapter endpoint, retaining binding/admission, stream ledgers, pending work and ACK state. When the current UDP entry calls LeaveNetworkSession, that complete method and packet/header builders also execute; its ResetLocalSessionState dependency is an explicit endpoint calling the stream cleanup projection and clearing fixture session/peer fields, not complete leave/recovery acceptance. Blank receive, causal queue tick, client execution/commit, host broadcast/resends and request retirement are product; retirement preserves another binding/generation admitted through HandleBlankUsed. Full protocol registry, reliable receiver and Death wire compile unchanged; actual Death Offer/Consume/gap/ACK send and host ACK handling execute. ClearEnemies is a named projection of its two direct stream-cleanup calls, not the complete enemy/session/floor lifecycle. Slot reassignment after reconnect is fixture input, not handshake success. Native effects, descriptor application, adapters, persistence, protection and unrelated cleanup are explicit endpoints. No Unity/Harmony/Steam/UDP network, restart or disk-save acceptance.'
}
$result.boundary += ' ResetRatMazeRecoveryBaseline only records a lifecycle endpoint call; Rat Maze state and baseline recovery are not exercised. Blank relays have no capabilities and retain the 52-byte minimum; native modifier capabilities and variable-length packet admission are outside this fixture.'
try {
    foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $PSHOME $assembly)
    }
    $connectionEntry = Read-Member (Read-Plugin 'EtgMultiplayerMenu.cs') 'BeginClientConnection'
    function Code-Tokens($node) { ($node.DescendantTokens() | ForEach-Object Text) -join '' }
    $steps = $connectionEntry.Body.Statements
    $roomRoutes = @(for ($i = 1; $i -lt $steps.Count - 1; $i++) {
        if ($steps[$i] -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            (Code-Tokens $steps[$i]) -ceq 'if(hosting||(HasManualPeer&&!manualPeer.Equals(handle)))LeaveNetworkSession("replace-session",true);elseClearPeersAndEnemiesForEntry();' -and
            (Code-Tokens $steps[$i-1]) -ceq 'if(ReconnectCurrentClient(handle))returntrue;' -and
            (Code-Tokens $steps[$i+1]) -ceq 'PrepareClientRecovery(handle);') { $i }
    })
    $leaveBridge = Read-Member (Read-Plugin 'EtgMultiplayerCultistSelection.cs') 'LeaveNetworkSession'
    if ($roomRoutes.Count -ne 1 -or $leaveBridge.Body.Statements.Count -ne 1 -or
        (Code-Tokens $leaveBridge.Body.Statements[0]) -cne 'TeamRoomEntryFlow.LeaveSession(newTeamRoomPort(this),reason,notifyPeers);') {
        throw 'Expected executable replacement-session route and actual room-port forward.'
    }
    $specifications['EtgMultiplayerCultistSelection.cs'] = @('LeaveNetworkSession', 'ClearPendingSteamJoin')
    $specifications['EtgMultiplayerMenu.cs'] += 'networkMenuJoinView'
    $specifications['EtgMultiplayerSession.cs'] += 'NotifyManualPeerOfLeave'
    $declarations = [Collections.Generic.List[string]]::new()
    foreach ($file in $specifications.Keys) {
        $type = Read-Plugin $file
        $seen = [Collections.Generic.HashSet[int]]::new()
        foreach ($name in $specifications[$file]) {
            $node = Read-Member $type $name
            if (-not $seen.Add($node.SpanStart)) { continue }
            $text = $node.ToString() # omit surrounding partial guard trivia
            if ($name -ceq 'SteamBoundPeerHandleCore') {
                # Observation only: read the exact field written by Bind in the real state owner.
                $text = $text.Insert($text.LastIndexOf('}'),'internal PeerHandle FixtureBoundPeer { get { return steamSocketsBoundPeer; } }')
            }
            if ($NegativeControl -eq 'drop-all' -and $name -eq 'ResetCurrentClientForReconnect') {
                $needle = 'ProtectForRecovery();'
                if ([regex]::Matches($text, [regex]::Escape($needle)).Count -ne 1) { throw 'Reconnect mutation point missing or ambiguous.' }
                $text = $text.Replace($needle, 'blankStreams.Clear();' + "`n            " + $needle)
            }
            if ($NegativeControl -eq 'host-generation' -and $name -eq 'DiscardHostBlankQueue') {
                $needle = 'if (pending.connectionGeneration != connection.connectionGeneration) continue;'
                if ([regex]::Matches($text, [regex]::Escape($needle)).Count -ne 1) { throw 'Host generation mutation point missing or ambiguous.' }
                $text = $text.Replace($needle, '')
            }
            if ($NegativeControl -eq 'adapter-host' -and $name -eq 'RebindSteamClientForReconnect') {
                $needle = '|| actualHost != host'
                if ([regex]::Matches($text, [regex]::Escape($needle)).Count -ne 1) { throw 'Adapter host mutation point missing or ambiguous.' }
                $text = $text.Replace($needle, '')
            }
            $declarations.Add($text)
            $result.members += "${file}::$name"
        }
    }
    # Project the actual queue and release operation on the standalone receive owner.
    $receivePath = Resolve-N3Source $source 'EtgMultiplayerModReceivePump.cs'
    No-Reparse $receivePath
    $receiveRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($receivePath)).GetRoot()
    $receiveOwner = @($receiveRoot.Members.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'DatagramReceiveFlow' -and $_.Modifiers.ToString() -ceq 'internal sealed'
    })
    if ($receiveOwner.Count -ne 1) { throw 'Expected one standalone DatagramReceiveFlow' }
    $receiveNames = 'DeferredDatagram','deferredDatagrams','deferredQueueBytes','DropDeferredPacketsFrom'
    $receiveMembers = foreach ($name in $receiveNames) {
        $member = (Read-Member $receiveOwner[0] $name).ToString()
        if ($NegativeControl -eq 'drop-release' -and $name -ceq 'DropDeferredPacketsFrom') {
            $release = 'deferred.Packet.Release();'
            if ([regex]::Matches($member, [regex]::Escape($release)).Count -ne 1) { throw 'Release mutation point missing or ambiguous.' }
            $member = $member.Replace($release, '')
        }
        $member
    }
    $result.members += @($receiveNames | ForEach-Object { "DatagramReceiveFlow::$_" })
    $receiveCode = 'using System.Collections.Generic; namespace EtgMultiplayer {
        using ReceivedPacket = EtgMultiplayerPlugin.ReceivedPacket;
        internal sealed class DatagramReceiveFlow {' + ($receiveMembers -join [Environment]::NewLine) + '} }'
    . (Join-Path $PSScriptRoot 'session_authority_projection.ps1')
    $authority = Get-SessionAuthorityProjection (Split-Path -Parent (Resolve-N3Source $source 'EtgMultiplayerSessionAuthorityCore.cs'))
    $deathPath = Resolve-N3Source $source 'EtgMultiplayerDeathStream.cs'
    No-Reparse $deathPath
    $deathTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($deathPath))
    $deathOwner = @($deathTree.GetRoot().Members.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'DeathStreamReplication' -and $_.Parent.Name.ToString() -ceq 'EtgMultiplayer'
    })
    if ($deathOwner.Count -ne 1) { throw 'Expected the production DeathStreamReplication owner.' }
    $deathPort = Read-Member (Read-Plugin 'EtgMultiplayerBossRevival.cs') 'DeathStreamPort'
    $deathPortNames = 'owner','DeathStreamPort','State','IsClient','Started','HasManualPeer','Slot','Host','Floor',
        'Session','CurrentBranchId','Streams','Parse','Send','ClearRecent','Log'
    $deathPortNodes = foreach ($name in $deathPortNames) { (Read-Member $deathPort $name).ToString() }
    $declarations.Add('internal struct DeathStreamPort {' + ($deathPortNodes -join [char]10) + '}')
    $deathNames = 'DeathAckMinInterval','DeathAckKeepalive','DeathStreamGapGrace','DeathStreamHoldCapacity',
        'DeathStreamReceiver','NextDeathStreamSeq','OfferDeathPacketToStream','ConsumeDeathHoldInOrder',
        'TickDeathStreamGap','SendDeathAckIfDue','HandleDeathAckPacket','ForgetDeathAckForSlot','ClearDeathStreamState'
    $deathMembers = foreach ($name in $deathNames) {
        $member = (Read-Member $deathOwner[0] $name).ToString()
        # The fixture must inspect/seed the real registry receiver; visibility changes only in its projection.
        if ($name -ceq 'DeathStreamReceiver') { $member = $member -creplace '^private ', 'internal ' }
        $member
    }
    $deathCode = 'using System; using UnityEngine; using DeathPort = EtgMultiplayer.EtgMultiplayerPlugin.DeathStreamPort; using DeathState = EtgMultiplayer.EtgMultiplayerPlugin.DeathStreamState;
namespace EtgMultiplayer { internal static class DeathStreamReplication {' + ($deathMembers -join [char]10) + '} }'
    $declarations.Add('private ReliableTransactionReceiver DeathStreamReceiver() { return DeathStreamReplication.DeathStreamReceiver(new DeathStreamPort(this)); }')
    $deathNamespace = (Read-Member $deathOwner[0] DeathStreamReceiver).Body.Statements
    if ($deathNamespace.Count -ne 3 -or $deathNamespace[2].ToString() -cne 'return port.Streams.ReceiverFor(key);') {
        throw 'Death receiver namespace projection no longer matches the production receiver.'
    }
    $declarations.Add('private ReliableStreamRegistry.NamespaceKey DeathStreamNamespace() { var port = new DeathStreamPort(this); ' +
        $deathNamespace[0].ToString() + $deathNamespace[1].ToString() + ' return key; }')
    $recovery = Read-Plugin 'EtgMultiplayerRecoveryCompletion.cs'
    # The actual generic state is used; this fixture gives it opaque native journal/handshake payloads.
    $declarations.Add((Read-Member $recovery clientRecoveryGate).ToString().
        Replace('ClientRecoveryJournal, ClientRecoveryHandshake','object, object'))
    $declarations.Add((Read-Member $recovery clientRecoveryHandshake).ToString().Replace('ClientRecoveryHandshake','object'))
    $helloPath = Resolve-N3Source $source 'EtgMultiplayerRunIdentityHelloStateCore.cs'
    No-Reparse $helloPath
    $hello = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($helloPath)).
        GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'RunIdentityHelloStateCore' })
    if ($hello.Count -ne 1) { throw 'Expected RunIdentityHelloStateCore restart timer.' }
    $helloCode = 'namespace EtgMultiplayer { internal sealed class RunIdentityHelloStateCore {' +
        (Read-Member $hello[0] remainingHelloSeconds).ToString() + (Read-Member $hello[0] RequestImmediateHello).ToString() + '} }'
    $leaveCode = ''
    if ($specifications.Contains('EtgMultiplayerCultistSelection.cs')) {
        $roomPort = Read-Member (Read-Plugin 'EtgMultiplayerCultistSelection.cs') 'TeamRoomPort'
        $roomNames = 'owner','TeamRoomPort','LeaveCopies','LeavePacket','Hosting','IsClient','GetEnumerator','SendLeave',
            'HasManualPeer','NotifyManual','ResetSession','TeardownSteam','ClearSteamJoin','ClearNotice'
        $roomMembers = foreach ($name in $roomNames) { (Read-Member $roomPort $name).ToString() }
        $declarations.Add('internal struct TeamRoomPort {' + ($roomMembers -join [char]10) + '}')
        $entryPath = Resolve-N3Source $source 'EtgMultiplayerTeamEntry.cs'
        No-Reparse $entryPath
        $entry = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($entryPath)).
            GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'TeamRoomEntryFlow' })
        $joinPath = Resolve-N3Source $source 'EtgMultiplayerNetworkMenuJoinViewCore.cs'
        No-Reparse $joinPath
        $join = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($joinPath)).
            GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'NetworkMenuJoinViewCore' })
        if ($entry.Count -ne 1 -or $join.Count -ne 1) { throw 'Expected the real team entry and menu join owners.' }
        $joinNames = 'connectionFromBrowser','steamJoining','steamJoinLobbyTarget','FromBrowser','Joining','ClearBrowserOrigin',
            'MarkDirectoryOrigin','SteamJoinAccepted','DirectJoinAccepted','ClearSteamJoin'
        $joinMembers = foreach ($name in $joinNames) { (Read-Member $join[0] $name).ToString() }
        $leaveCode = 'using System.Collections.Generic; using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer; using Room = EtgMultiplayer.EtgMultiplayerPlugin.TeamRoomPort;
namespace EtgMultiplayer { internal static class TeamRoomEntryFlow {' + (Read-Member $entry[0] LeaveSession).ToString() +
            '} internal sealed class NetworkMenuJoinViewCore {' + ($joinMembers -join [char]10) + '} }'
    }
    $declarations.Add($authority.Members)
    # Admission now pins the receiver. Keep the real codec and queue commit path.
    $blank = Read-Plugin 'EtgMultiplayerBlanks.cs'
    $declarations.Add((Read-Member $blank 'BlankWireBits').ToString())
    foreach ($kind in 'int','uint','float') {
        $writer = @($blank.Members | Where-Object { $_.Identifier.ValueText -ceq 'WriteBlankBits' -and
            $_.ParameterList.Parameters[2].Type.ToString() -ceq $kind })
        if ($writer.Count -ne 1) { throw "Missing or ambiguous WriteBlankBits($kind)" }
        $declarations.Add($writer[0].ToString())
    }
    $declarations.Add(@'
    // Audio delivery is outside this stream fixture; retain an instance-local clearable inbox.
    private readonly Queue<byte[]> authoredAudioInbox = new Queue<byte[]>();
    private long blankExecutions;
    private sealed class FlippableCover {
        private FlippableCover() { throw new NotSupportedException("Native table replay is outside this fixture"); }
    }
    private object remoteBlankTable;
    private readonly HashSet<object> observingReflectiveBlanks = new HashSet<object>();
    private readonly HashSet<int> cartRiders = new HashSet<int>(), cartDrivers = new HashSet<int>();
    private readonly Dictionary<int,ulong> goopPeerSentDefFingerprints = new Dictionary<int,ulong>();
    private int coinAttractSnapshotFrame;
    private void ClearPendingEnemyHits() { pendingEnemyHits.Clear(); }
    private void CleanupSlotFromAllMineCarts(int slot) {}
    private void ReleaseLocalCartRole(object player) {}
    private class GameManager {
        public static bool HasInstance { get { return false; } }
        public static GameManager Instance;
        public object PrimaryPlayer;
    }
    private void ResolveBlankBossCapPlayer(PeerHandle source, int id, ref Guid player, ref int encounter) {
        throw new NotSupportedException("No boss marker in this fixture");
    }
    private void RecordHostBlankBossCapUse(PeerHandle source, Guid player, int encounter, bool early) {
        throw new NotSupportedException("No boss marker in this fixture");
    }
    private static BlankEffectOutcome ExecuteBlankEffect(Vector2 center, float radius, float duration, bool silent,
        bool walls, bool objects, bool authoritative, object capability, byte slot, bool observe) {
        ExecuteBlankEffect(center, radius, duration, silent, walls, objects, authoritative);
        return BlankEffectOutcome.Executed;
    }
'@)
    $clear = Read-Member (Read-Plugin 'EtgMultiplayerModEnemyLifecycle.cs') 'ClearEnemies'
    $selected = @($clear.Body.Statements | Where-Object {
        $_.ToString() -in @('ClearBlankTransactions();', 'ClearDeathDescriptorResends();')
    })
    if ($selected.Count -ne 2 -or $selected[0].ToString() -ne 'ClearBlankTransactions();' -or
        $selected[1].ToString() -ne 'ClearDeathDescriptorResends();') { throw 'Stream cleanup projection no longer matches the product call sites.' }
    $declarations.Add('private void ClearEnemies() { ' + (($selected | ForEach-Object { $_.ToString() }) -join "`n") + ' }')
    $result.projections = @('ClearEnemiesStreamCleanup: original direct ClearBlankTransactions then ClearDeathDescriptorResends calls; other enemy cleanup excluded.')
    $product = "using System; using System.Collections.Generic; using System.Text; using System.Net; using System.Net.Sockets; using System.Runtime.InteropServices; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        ($declarations -join "`n") + "`n} }`n" + $authority.Core
    $product = Expand-SessionCleanup $product ([IO.File]::ReadAllText((Resolve-N3Source $source 'EtgMultiplayerSession.cs')))
    # Only the scratch copies change: seed one real authority, retain every stream assertion.
    $native = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../support/ReconnectBroadcastStreamNativeStubs.cs'))
    $native = $native.Replace('private sealed class ReceivedPacket', 'internal sealed class ReceivedPacket').
        Replace('private sealed class Peer', 'internal sealed class Peer').
        Replace('private sealed class EndpointLedger', 'internal sealed class EndpointLedger').
        Replace('private readonly Queue<DeferredDatagram> deferredDatagrams = new Queue<DeferredDatagram>();', '').
        Replace('private long deferredQueueBytes;', '')
    $native = $native.Replace('private enum LinkState { Idle, Listening, Connecting, Connected }','')
    $native = $native.Replace('private float sinceLastRx, helloTimer;', 'private float helloTimer;')
    $native = $native.Replace('hasRosterRevision = true, ', '').
        Replace('private Guid admissionAttemptId = Guid.NewGuid();','').
        Replace('private object clientRecoveryHandshake = new object();','').
        Replace('private PeerHandle manualPeer = new PeerHandle(1), steamSocketsBoundPeer;', 'private PeerHandle manualPeer = new PeerHandle(1);')
    $native = $native.Replace('private LinkState link = LinkState.Connected;', '')
    $native = $native.Replace('private string linkError = "", ipField = "";', 'private string ipField = "";')
    $native = $native.Replace('void ClearClientDisconnectExtras()', 'void ClearClientDisconnectExtras(string phase)')
    $native = $native.Replace('private bool hosting, sessionStarted = true, recoveryRuntimeEnabled', 'private bool recoveryRuntimeEnabled')
    $native = $native.Replace('private byte mySlot = 1;', '').Replace('private int myFloor = 2, hostFloorCounter = 2;', '')
    $native = $native.Replace('private uint sessionEpoch = 7, currentEnvelopeBinding = 47;', '')
    $native = $native.Replace('hosting = sessionStarted = false;', 'sessionAuthority.LeaveSessionFlags();').Replace('sessionEpoch = 0;', '')
    $native = $native.Replace('hostFloorCounter = myFloor = 0;', 'sessionAuthority.ClearFloors();')
    $native = $native.Replace('private readonly float[] blankServiceAt = new float[4];', '')
    $native = $native.Replace('void ExecuteHostBlank(PendingBlankReplay pending) { hostExecutions++; }',
        'BlankEffectOutcome ExecuteHostBlank(PendingBlankReplay pending) { hostExecutions++; throw new NotSupportedException("Host effects are not fixture inputs"); }')
    $native = $native.Replace('public byte[] packet; public PeerHandle target;', 'public byte[] packet; public PeerHandle target; public bool beforeReset;').
        Replace('packet = (byte[])packet.Clone(), target = target', 'packet = (byte[])packet.Clone(), target = target, beforeReset = sessionStarted && peerClears == 0 && target.Equals(manualPeer)')
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ReconnectBroadcastStreamTests.cs'))
    $fixture = $fixture.Replace('plugin.udpTransport.result = new PeerHandle(3);',
        'int beforeLeave = plugin.sent.Count; PeerHandle oldPeer = plugin.manualPeer; plugin.udpTransport.result = new PeerHandle(3);').
        Replace('Require(plugin.prepares == 1 && plugin.peerClears == 1 && !plugin.sessionStarted', @"
                Require(NativeLeaveSendCount == 3 && plugin.sent.Count - beforeLeave == 3,
                    "Replacement must send exactly three Leave packets.");
                for (int i = beforeLeave; i < plugin.sent.Count; ++i) {
                    SentPacket tx = plugin.sent[i];
                    Require(tx.beforeReset && tx.target.Equals(oldPeer) && tx.packet[4] == 0x7E,
                        "Replacement did not notify the old peer with Leave before reset.");
                }
                Require(plugin.prepares == 1 && plugin.peerClears == 1 && !plugin.sessionStarted
"@.TrimEnd())
    $queueAnchor = @"
                foreach (int peer in new[] { 1, 3 })
                {
                    plugin.deferredDatagrams.Enqueue(new DeferredDatagram(new ReceivedPacket { buffer = new byte[4], peer = new PeerHandle(peer), count = 4 }, 12));
                    plugin.deferredQueueBytes += 4;
                }
"@ -replace '\r',''
    $queueSeed = @"
                var oldPacket = new ReceivedPacket { buffer = new byte[4], peer = new PeerHandle(1), count = 4 };
                var keptPacket = new ReceivedPacket { buffer = new byte[4], peer = new PeerHandle(3), count = 4 };
                plugin.deferredDatagrams.Enqueue(new DeferredDatagram(oldPacket, 12));
                plugin.deferredDatagrams.Enqueue(new DeferredDatagram(keptPacket, 12));
                plugin.deferredQueueBytes += 8;
"@
    $fixture = $fixture -replace '\r',''
    if ([regex]::Matches($fixture, [regex]::Escape($queueAnchor)).Count -ne 1) { throw 'Expected exact two-packet seed.' }
    $fixture = $fixture.Replace($queueAnchor, $queueSeed).Replace(
        '&& plugin.deferredQueueBytes == 4, "Sockets changed the wrong deferred transport queue.");',
        '&& plugin.deferredQueueBytes == 4, "Sockets changed the wrong deferred transport queue.");' + [char]10 +
        '                Require(oldPacket.released && !keptPacket.released && ReferenceEquals(plugin.deferredDatagrams.Peek().Packet, keptPacket), "Only the retired packet must be released.");')
    $fixture = $fixture.Replace('plugin.deferredDatagrams', 'plugin.receiveFlow.deferredDatagrams').
        Replace('plugin.deferredQueueBytes', 'plugin.receiveFlow.deferredQueueBytes').
        Replace('new DeferredDatagram(', 'new DatagramReceiveFlow.DeferredDatagram(')
    $fixture = $fixture.Replace('new EtgMultiplayerPlugin { hosting = host };',
        'new EtgMultiplayerPlugin(); plugin.connectionState.SetLink(LinkState.Connected); plugin.connectionState.ResetSinceLastRx(); plugin.SeedSessionAuthority(host:host, started:true, slot:1, floor:2, hostFloor:2, epoch:7); plugin.rosterAnnouncements.AcceptRoster(); plugin.sessionAdmission.BeginAdmissionAttempt(); plugin.clientRecoveryGate.BindValidatedHandshake(new object()); plugin.worldReplayOrigin.AdmitWorldEnvelope(47);')
    $fixture = $fixture.Replace('plugin.steamSocketsBoundPeer = plugin.manualPeer;', 'plugin.steamBoundPeerHandle.Bind(plugin.manualPeer);').
        Replace('steamSocketsBoundPeer','steamBoundPeerHandle.FixtureBoundPeer').
        Replace('hasRosterRevision','rosterAnnouncements.HasReceivedRoster').
        Replace('plugin.DeathStreamNamespace(2)','plugin.DeathStreamNamespace()')
    $fixture = $fixture.Replace('plugin.mySlot = 0;', 'plugin.SeedSessionAuthority(slot:0);')
    $fixture = $fixture.Replace('mySlot = 1;', 'SeedSessionAuthority(slot:1);').Replace('plugin.myFloor = 3;', 'plugin.SeedSessionAuthority(floor:3);')
    $result.boundary += ' Client setup seeds the accepted stream cuts (Blank 7, Death 10); each host request uses its own admitted envelope binding. Initial stream admission is not exercised.'
    # The synthetic relay stream starts at 7, like the seeded Death stream at 10.
    # Preserve that initial cut across reconnects, never re-seed on retry or floor change.
    $fixture = $fixture.Replace('plugin.DeathStreamReceiver().SetBase(10);',
        'plugin.DeathStreamReceiver().SetBase(10); if (!host) plugin.BlankRelayReceiver(0).SetBase(7);')
    $fixture = $fixture.Replace('otherRequest[5] = (byte)other.assignedSlot;',
        'otherRequest[5] = (byte)other.assignedSlot; plugin.worldReplayOrigin.AdmitWorldEnvelope(other.originBinding);').
        Replace('currentEnvelopeBinding = 91;', 'worldReplayOrigin.AdmitWorldEnvelope(91);')
    $code = @($product,$receiveCode,$deathCode,$helloCode,$leaveCode,$native,$fixture)
    foreach ($name in 'EtgMultiplayerWorkScheduler.cs','EtgMultiplayerSteamNoticeCore.cs','EtgMultiplayerConnectionStateCore.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs','EtgMultiplayerDeathStreamWire.cs','EtgMultiplayerProjectileWire.cs',
        'EtgMultiplayerClientRecoveryGateCore.cs','EtgMultiplayerRosterAnnouncementLedgerCore.cs',
        'EtgMultiplayerSessionAdmissionTransitionsCore.cs','EtgMultiplayerLobbyPanelInputSessionCore.cs','EtgMultiplayerUdpConnectTarget.cs') {
        $code += [IO.File]::ReadAllText((Resolve-N3Source $source $name))
    }
    $run = Invoke-N3Fixture $code 'ReconnectBroadcastStreamMain'
    $result.compileExit = 0
    $testLog = $run.Lines
    $result.testExit = $run.ExitCode
    $testLog | Write-Output
    $result.checks = @($testLog | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($testLog | Where-Object { $_ -match '^FAIL ' })
    $result.executionErrors = @($testLog | Where-Object { $_ -match '^ERROR ' })
    if ($result.executionErrors.Count) { throw 'Unexpected fixture exception; not negative-control evidence.' }
    $summary = @($testLog | Where-Object { $_ -match '^RECONNECT-STREAMS checks=(\d+) failures=(\d+) errors=(\d+) ' })
    if ($summary.Count -ne 1) { throw 'Missing unique summary.' }
    [void]($summary[0] -match '^RECONNECT-STREAMS checks=(\d+) failures=(\d+) errors=(\d+) ')
    if ([int]$Matches[1] -ne $result.checks -or [int]$Matches[2] -ne $result.failures.Count -or
        [int]$Matches[3] -ne 0 -or $result.checks -ne 19) { throw 'Summary/count mismatch.' }
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.failures.Count) { throw 'Positive behavioral counterexample.' }
        $result.status = 'PASS_OFFLINE_ONLY'
    } else {
        $expected = switch ($NegativeControl) {
            'drop-all' { [ordered]@{
                # With the seeded prefix, 13 remains held. The lost receiver fails on commit of 12.
                'blank-pending-retry-udp' = 'Pending Blank 7 was lost or admitted a second time.'
                'blank-pending-retry-sockets' = 'Pending Blank 7 was lost or admitted a second time.'
                'host-broadcast-retransmits-survive-client-reconnect' = 'Host retry repeated the client effect or changed broadcast numbering.'
                'blank-executed-retry-udp' = 'Executed Blank 7 replayed after reconnect.'
                'blank-executed-retry-sockets' = 'Executed Blank 7 replayed after reconnect.'
                'death-gap-13-first-udp' = 'Held Death 12 lost its receiver commit or terminal ACK.'
                'death-gap-13-first-sockets' = 'Held Death 12 lost its receiver commit or terminal ACK.'
                'death-gap-11-first-udp' = 'Held Death 12 lost its receiver commit or terminal ACK.'
                'death-gap-11-first-sockets' = 'Held Death 12 lost its receiver commit or terminal ACK.'
            } }
            'host-generation' { [ordered]@{
                'host-request-retirement-bound' = "Connection cleanup changed another binding or generation's accepted work."
                'host-request-retirement-zero-binding' = "Connection cleanup changed another binding or generation's accepted work."
            } }
            'drop-release' { [ordered]@{
                'sockets-drops-only-old-deferred-transport' = 'Only the retired packet must be released.'
            } }
            'adapter-host' { [ordered]@{
                'sockets-reject-adapter-host-without-mutation' = "Sockets accepted the adapter's wrong reported host."
            } }
        }
        if ($result.testExit -ne 1) { throw 'Negative control requires business exit 1.' }
        foreach ($name in $expected.Keys) {
            $rows = @($result.failures | Where-Object { $_ -ceq ('FAIL ' + $name + ' ' + $expected[$name]) })
            if ($rows.Count -ne 1) { throw "Target business counterexample missing: $name" }
        }
        $result.expectedFailures = @($expected.Keys)
        $result.status = 'EXPECTED_BEHAVIOR_FAILURE'
    }
} catch {
    $result.status = 'FAIL'; $result.error = $_.Exception.ToString(); $result.scriptStackTrace = $_.ScriptStackTrace
    throw
}
$result.status
