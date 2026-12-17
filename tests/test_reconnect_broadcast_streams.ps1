#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$OutputDirectory,
    [ValidateSet('none', 'drop-all', 'host-generation', 'adapter-host')][string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
. (Join-Path $PSScriptRoot 'test_track_n3_state.ps1')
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
    'EtgMultiplayerSteamBridge.cs' = @('steamNoticeCore')
    'EtgMultiplayerReconnect.cs' = @('ReconnectCurrentClient', 'ResetCurrentClientForReconnect', 'ResetUnstartedClientForRebind', 'RebindSteamClientForReconnect')
    'EtgMultiplayerMenu.cs' = @('BeginClientConnection', 'ClearPeersAndEnemiesForEntry')
    'EtgMultiplayerModNetworkHeartbeat.cs' = @('connectionState','link','linkError','sinceLastRx','IsClient', 'ParseConnectTarget', 'SetManualPeer', 'ClearManualPeer')
    'EtgMultiplayerModReceivePump.cs' = @('DropDeferredPacketsFrom', 'DeferredDatagram')
    'EtgMultiplayerModEnemyLifecycle.cs' = @('ClearDeathDescriptorResends')
    'EtgMultiplayerMod.cs' = @('MsgLeaveSession', 'NativeLeaveSendCount', 'PacketSize', 'BuildPacket', 'WritePacketHeader')
    'EtgMultiplayerSession.cs' = @('ClearRetiredSlotVisuals','DiscardConnectionWork', 'ReleaseDrillRoomsOnDisconnect')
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
        'ClearBlankTransactions')
    'EtgMultiplayerDeathStream.cs' = @('DeathAckMinInterval', 'DeathAckKeepalive', 'DeathStreamGapGrace',
        'DeathStreamHoldCapacity', 'DeathStreamState', 'deathStreamState', 'DeathStreamNamespace', 'NormalizedDeathFloor',
        'DeathStreamReceiver', 'NextDeathStreamSeq', 'OfferDeathPacketToStream', 'ConsumeDeathHoldInOrder',
        'TickDeathStreamGap', 'SendDeathAckIfDue', 'HandleDeathAckPacket', 'ForgetDeathAckForSlot', 'ClearDeathStreamState')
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
    if ($connectionEntry.ToString().Contains('LeaveNetworkSession(')) {
        $specifications['EtgMultiplayerTeamEntry.cs'] = @('LeaveNetworkSession', 'ClearPendingSteamJoin')
        $specifications['EtgMultiplayerSessionLeave.cs'] = @('NotifyManualPeerOfLeave')
    }
    $declarations = [Collections.Generic.List[string]]::new()
    foreach ($file in $specifications.Keys) {
        $type = Read-Plugin $file
        $seen = [Collections.Generic.HashSet[int]]::new()
        foreach ($name in $specifications[$file]) {
            $node = Read-Member $type $name
            if (-not $seen.Add($node.SpanStart)) { continue }
            $text = $node.ToString() # omit surrounding partial guard trivia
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
    . (Join-Path $PSScriptRoot 'session_authority_projection.ps1')
    $authority = Get-SessionAuthorityProjection (Split-Path -Parent (Resolve-N3Source $source 'EtgMultiplayerSessionAuthorityCore.cs'))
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
    private long blankExecutions;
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
    # Only the scratch copies change: seed one real authority, retain every stream assertion.
    $native = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ReconnectBroadcastStreamNativeStubs.cs'))
    $native = $native.Replace('private enum LinkState { Idle, Listening, Connecting, Connected }','')
    $native = $native.Replace('private float sinceLastRx, helloTimer;', 'private float helloTimer;')
    $native = $native.Replace('private LinkState link = LinkState.Connected;', '')
    $native = $native.Replace('private string linkError = "", ipField = "";', 'private string ipField = "";')
    $native = $native.Replace('void ClearClientDisconnectExtras()', 'void ClearClientDisconnectExtras(string phase)')
    $native = $native.Replace('private bool hosting, sessionStarted = true, recoveryRuntimeEnabled', 'private bool recoveryRuntimeEnabled')
    $native = $native.Replace('private byte mySlot = 1;', '').Replace('private int myFloor = 2, hostFloorCounter = 2;', '')
    $native = $native.Replace('private uint sessionEpoch = 7, currentEnvelopeBinding', 'private uint currentEnvelopeBinding')
    $native = $native.Replace('hosting = sessionStarted = false;', 'sessionAuthority.LeaveSessionFlags();').Replace('sessionEpoch = 0;', '')
    $native = $native.Replace('hostFloorCounter = myFloor = 0;', 'sessionAuthority.ClearFloors();')
    $native = $native.Replace('private readonly float[] blankServiceAt = new float[4];', '')
    $native = $native.Replace('class BlankEffectSpec { }', 'class BlankEffectSpec { public bool reflectsEnemyBullets; }')
    $native = $native.Replace('void ExecuteHostBlank(PendingBlankReplay pending) { hostExecutions++; }',
        'BlankEffectOutcome ExecuteHostBlank(PendingBlankReplay pending) { hostExecutions++; throw new NotSupportedException("Host effects are not fixture inputs"); }')
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ReconnectBroadcastStreamTests.cs'))
    $fixture = $fixture.Replace('new EtgMultiplayerPlugin { hosting = host };',
        'new EtgMultiplayerPlugin(); plugin.connectionState.SetLink(LinkState.Connected); plugin.connectionState.ResetSinceLastRx(); plugin.SeedSessionAuthority(host:host, started:true, slot:1, floor:2, hostFloor:2, epoch:7);')
    $fixture = $fixture.Replace('plugin.mySlot = 0;', 'plugin.SeedSessionAuthority(slot:0);')
    $fixture = $fixture.Replace('mySlot = 1;', 'SeedSessionAuthority(slot:1);').Replace('plugin.myFloor = 3;', 'plugin.SeedSessionAuthority(floor:3);')
    $result.boundary += ' Client setup seeds the accepted stream cuts (Blank 7, Death 10); each host request uses its own admitted envelope binding. Initial stream admission is not exercised.'
    # The synthetic relay stream starts at 7, like the seeded Death stream at 10.
    # Preserve that initial cut across reconnects, never re-seed on retry or floor change.
    $fixture = $fixture.Replace('plugin.DeathStreamReceiver().SetBase(10);',
        'plugin.DeathStreamReceiver().SetBase(10); if (!host) plugin.BlankRelayReceiver(0).SetBase(7);')
    $fixture = $fixture.Replace('otherRequest[5] = (byte)other.assignedSlot;',
        'otherRequest[5] = (byte)other.assignedSlot; plugin.currentEnvelopeBinding = other.originBinding;')
    $code = @($product,$native,$fixture)
    foreach ($name in 'EtgMultiplayerSteamNoticeCore.cs','EtgMultiplayerConnectionStateCore.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs','EtgMultiplayerDeathStreamWire.cs','EtgMultiplayerProjectileWire.cs') {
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
