#requires -Version 7.3
# #2482: independent of A4's remaining writes. Run with pwsh -NoProfile.
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path -Parent $PSScriptRoot) 'src'
. (Join-Path $PSScriptRoot 'session_authority_projection.ps1')
$authority = Get-SessionAuthorityProjection (Join-Path $src Session)
$units = 'Menu','SteamBridge','Session','Reconnect','ModPresentationUi'
$index = New-TestInputIndex -SourceFiles @(foreach ($unit in $units + @('ModProtocolIngress','SessionAuthorityCore','SessionAuthorityAccess','Lifecycle','ModNetworkHeartbeat','ConnectionStateCore')) {
    (Get-ChildItem $src -Recurse -File -Filter "EtgMultiplayer$unit.cs").FullName
})
$names = 'sessionStarted','hosting','hostFloorCounter','mySlot','myFloor','sessionEpoch'
$checks = 0
$methods = @{}
$commands = 0
foreach ($tree in $index.Compilation.SyntaxTrees) {
    $unit = [IO.Path]::GetFileNameWithoutExtension($tree.FilePath).Substring('EtgMultiplayer'.Length)
    if ($unit -notin $units -and $unit -notin 'ModProtocolIngress','Lifecycle') { continue }
    $nodes = $tree.GetRoot().DescendantNodes()
    foreach ($method in [Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]($nodes)) {
        $key = "$unit.$($method.Identifier.ValueText)"
        $methods[$key] += @($method)
    }
    # ValueText handles escapes. Ignore strings, comments, comparisons and unrelated symbols.
    foreach ($id in [Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]($nodes)) {
        $name = $id.Identifier.ValueText
        if ($name -ceq 'AcceptSessionControl') { throw "Legacy parser referenced from $unit" }
        if ($unit -notin $units) { continue }
        if ($name -ceq 'sessionAuthority') {
            $commands++
            if ($id.Parent.Parent.Kind().ToString() -ne 'InvocationExpression' -or
                $id.Parent.Name.Identifier.ValueText -clike 'MigrationSet*') { throw "Unexpected authority access: $($id.Parent)" }
        }
        if ($name -cnotin $names) { continue }
        $left = $id
        if ($left.Parent.Name -eq $left -and $left.Parent.Kind().ToString() -eq 'SimpleMemberAccessExpression') { $left = $left.Parent }
        while ($left.Parent.Kind().ToString() -eq 'ParenthesizedExpression') { $left = $left.Parent }
        $op = $left.Parent
        if (($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $op.Left -eq $left) -or
            $op.Kind().ToString() -in 'PreIncrementExpression','PreDecrementExpression','PostIncrementExpression','PostDecrementExpression' -or
            ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $op.RefKindKeyword.Text -in 'ref','out')) {
            $symbol = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($index.Compilation.GetSemanticModel($tree), $id).Symbol
            if (!$symbol -or ($symbol.Kind.ToString() -in 'Field','Property' -and
                $symbol.ContainingType.ToString() -ceq 'EtgMultiplayer.EtgMultiplayerPlugin')) {
                throw "Direct or unbound write: $unit at $($id.GetLocation().GetLineSpan())"
            }
        }
    }
    if ($unit -in $units) { $checks++ }
}
if ($checks -ne 5 -or $commands -ne 14) { throw "Expected 5 clean files and 14 commands, found $checks and $commands" }
$checks++

# Match the ordered C# tokens, not comments, line numbers, or indentation.
function Assert-Order([string]$key, [string[]]$steps) {
    if ($methods[$key].Count -ne 1) { throw "Missing or ambiguous method $key" }
    $body = $methods[$key][0].Body.DescendantTokens().Text -join ''
    $start = 0
    foreach ($step in $steps) {
        $at = $body.IndexOf($step, $start, [StringComparison]::Ordinal)
        if ($at -lt 0) { throw "Missing or reordered in $key : $step" }
        $start = $at + $step.Length
    }
    $script:checks++
}
Assert-Order Menu.BeginClientConnection @(
    'if(!UseUdpTransport())', 'if(!handle.IsValid)', 'if(ReconnectCurrentClient(handle))returntrue;'
    'if(hosting||(HasManualPeer&&!manualPeer.Equals(handle)))LeaveNetworkSession("replace-session",true);elseClearPeersAndEnemiesForEntry();'
    'PrepareClientRecovery(handle);sessionAuthority.PrepareJoin();clientTeamEntryGranted=false;SetManualPeer(handle);connectionState.SetLinkWithError(LinkState.Connecting,"");'
)
Assert-Order Menu.StartHostSession @(
    'if(!UseUdpTransport())','ClearPeersAndEnemiesForEntry();ClearManualPeer();sessionAuthority.OpenHostLobby();connectionState.SetLinkWithError(LinkState.Listening,"");'
)
$steamJoin = 'if(ReconnectCurrentClient(target))return;PrepareClientRecovery(target);ClearPeerState();ClearEnemies();sessionAuthority.PrepareJoin();SetManualPeer(target);'
Assert-Order SteamBridge.BeginSteamClientSession @('if(!UseSteamTransport())','if(!target.IsValid)',$steamJoin,'connectionState.SetLinkWithError(LinkState.Connecting,"");')
Assert-Order SteamBridge.CompleteSteamClientBinding @(
    'recovering=completed.Recovering;if(recovering){if(!RebindSteamClientForReconnect(target,ev.RemoteSteamId))'
    'steamLobby.NoteReconnectEstablished();', 'return;}', $steamJoin
    'steamSocketsBoundHost=ev.RemoteSteamId;steamSocketsBoundPeer=target;connectionState.SetLinkWithError(LinkState.Connecting,"");'
)
Assert-Order SteamBridge.BeginSteamHostSession @(
    'if(hosting&&UsesSteamTransport)returntrue;', 'if(!BeginSteamHostListener(outlistenError))'
    'ClearPeerState();ClearEnemies();ClearManualPeer();sessionAuthority.OpenHostLobby();connectionState.SetLinkWithError(LinkState.Listening,"");', 'EnsureWireSession();'
)
Assert-Order Reconnect.ReconnectCurrentClient @(
    'if(!recoveryRuntimeEnabled||!IsClient||!sessionStarted||!manualPeer.Equals(target))returnfalse;'
    'FlushRecoveryWrites();ResetCurrentClientForReconnect();returntrue;'
)
Assert-Order Reconnect.RebindSteamClientForReconnect @(
    'actualHost!=host)returnfalse;', 'FlushRecoveryWrites();SetManualPeer(target);steamSocketsBoundPeer=target;DropDeferredPacketsFrom(old);'
    'if(sessionStarted&&recoveryRuntimeEnabled)ResetCurrentClientForReconnect();elseResetUnstartedClientForRebind();'
)
Assert-Order Session.ApplyAdmittedSlot @(
    'sessionChanged=AcceptWireSession(announcedSession);', 'if(bindingChanged)localOriginBinding=announcedBinding;'
    'EnsureBlankRequestNamespace();', 'BeginRecoveryBarrier('
    'if(data[6]==2&&(!sessionStarted||clientHostResumeCompletedEpoch!=sessionEpoch)){clientHostResumeRequired=true;clientRecoveryGate.YieldToHostResume();}'
    'if(data[6]==1&&!clientHostResumeRequired&&(!sessionStarted||clientRecoveryCompletedEpoch!=sessionEpoch))clientRecoveryGate.RequireJournalRecovery();'
    'if(firstSlotAssignment||sessionChanged||bindingChanged||mySlot!=data[5])'
    'ClearLocalActiveItemBinding(mySlot,data[5],sessionChanged,false);if(mySlot!=data[5]){sessionAuthority.AssignSlot(data[5]);lastSentIdentity=255;RemoveRemotePlayer(mySlot);'
    'connectionState.SetLinkWithError(LinkState.Connected,"");', 'clientFloorWaitSlot=mySlot;'
)
Assert-Order Session.ClearPeerState @('peers.Clear();participants.Clear();','ClearRemotePlayers();sessionAuthority.ReleaseSlot();lastSentIdentity=255;')
# Both detach paths must finish the extracted presentation cleanup before releasing the seat.
Assert-Order Lifecycle.ClearClientLinkPresentation @(
    'ClearClientDisconnectExtras(phase);'
    'RunCleanupStepIsolated(phase,"ClearTreadnaughtPresentation",ClearTreadnaughtPresentation);}'
)
$detach = 'ClearClientLinkPresentation(cleanupPhase);sessionAuthority.ReleaseSlot();RunCleanupStepIsolated(cleanupPhase,"ClearPendingEnemyHits",ClearPendingEnemyHits);hasRosterRevision=false;'
Assert-Order Session.DropConnection @(
    'if(IsClient){conststringcleanupPhase="disconnect";'
    'RunCleanupStepIsolated(cleanupPhase,"ResetMidRunJoinState",delegate{ResetMidRunJoinState(preserveLocalGhostWait:true);});'
    $detach, 'connectionState.SetLinkWithError(LinkState.Connecting,"Host timed out; reconnecting.");'
)
Assert-Order Reconnect.ResetCurrentClientForReconnect @(
    'conststringcleanupPhase="reconnect";'
    'RunCleanupStepIsolated(cleanupPhase,"ClearClientInventoryPreparation",delegate{ClearClientInventoryPreparation();});'
    'clientRecoveryGate.InvalidateHandshake();', $detach, 'connectionState.SetLinkWithError(LinkState.Connecting,"");', 'ProtectForRecovery();'
)
Assert-Order Reconnect.ResetUnstartedClientForRebind @(
    'ClearGhosts();ResetMapTeleportPending();sessionAuthority.ReleaseSlot();hasRosterRevision=false;'
    'connectionState.SetLinkWithError(LinkState.Connecting,"");'
)
Assert-Order ModPresentationUi.DrawPanel @(
    'GUILayout.Button(MenuText("Clear Session",', '{ClearPeerState();ClearEnemies();sessionAuthority.ReleaseSlot();LogBoth("Peer table cleared.");}'
)
Assert-Order Session.AcceptSessionControl @(
    'if(newSession){ResetClientRecoveryForEpoch(epoch);ResetRemotePoseState("session-epoch");ResetCombatSession();sessionAuthority.AcceptClientEpoch(epoch);'
    'lobbyReadyPending=false;sessionAuthority.ResetLocalFloor();ResetHeartStorageSession();', 'RequestIncomeBaseline("session-start");'
    'if(!newSession&&floor>myFloor){ClearEnemies();BeginBlankFloorNamespace(myFloor,floor);ResetHeartStorageFloor();}'
    'sessionSeedCache=seed;sessionAuthority.PublishClientFloor(floor);InvalidateRemoteFloorPosition();','InitializeSeed(seed);followLoadTimer=1.5f;'
)
Assert-Order ModProtocolIngress.HandleWorldPacket @(
    'if(type==MsgFloorDescriptor){AcceptFloorDescriptor(data);return;}if(type==MsgSessionStart||type==MsgFloorSync){return;}'
)
"PASS A5 syntax: checks=$checks files=5 directWrites=0 commands=$commands (C# 5; legacy dispatch disabled)"

# The real admitted-slot method with local callback probes. No packet routing or game runtime.
$fixture = @'
using System;
using EtgMultiplayer;
class SlotTrace {
    /* MEMBERS */
    const int PacketSize = 24;
    string trace;
    byte clientFloorWaitSlot, lastSentIdentity;
    bool clientTeamEntryGranted, clientHostResumeRequired, lobbyGameplayBegun,
        lobbyGameplayBeginSeen, clientHotJoinWarpPending, pendingRuleEditMenu, changeWire;
    int lobbyLoadMembers, clientHotJoinWarpFloor, clientReadyAdvertisedFloor, manualPeer, clientFloorWaitHost;
    uint clientReadyAdvertisedEpoch, clientHostResumeCompletedEpoch, clientRecoveryCompletedEpoch, localOriginBinding;
    class ClientRecoveryJournal {} class ClientRecoveryHandshake {}
    Guid wireSessionId, clientFloorWaitWire;
    class Peer { public bool checkpointDeflate, playerShotShell, stablePoof; }
    class Floor { public int generation, lobbyMembers; public uint epoch; }
    Floor currentFloorDescriptor, clientFloorWait = new Floor { epoch = 9, generation = 3 };
    class Lobby { public void NoteSessionEstablished() {} public void NoteBaselineInstalled() {} }
    Lobby steamLobby;
    Guid ReadParticipantId(byte[] data, int offset) { return wireSessionId; }
    bool AcceptWireSession(Guid id) { trace += "wire" + mySlot; return changeWire; }
    void ResetRatMazeRecoveryBaseline() { trace += "reset"; }
    void EnsureBlankRequestNamespace() { trace += "bind" + localOriginBinding; }
    void RotateLocalIncarnation(string reason) { trace += "rotate"; }
    void ClearStatusCrystals() {}
    void ResetRemotePoseState(string reason) {}
    void BeginRecoveryBarrier(string reason, int n) { trace += "barrier" + mySlot; }
    void ClearLocalActiveItemBinding(int oldSeat, int newSeat, bool changed, bool reset) {
        if (mySlot != oldSeat || changed != changeWire || reset) throw new Exception("stale item binding");
        trace += "item" + oldSeat + "to" + newSeat;
    }
    void RemoveRemotePlayer(int slot) {
        if (slot != mySlot || lastSentIdentity != 255) throw new Exception("seat not published");
        trace += "seat" + slot;
    }
    void LogBoth(string text) {}
    void TryMatchCrossTransportClientJournal() {}
    void Step(byte slot, byte binding, bool changed, string expected) {
        trace = ""; changeWire = changed;
        byte[] admitted = new byte[48]; admitted[5] = slot; admitted[40] = binding;
        connectionState.SetLinkWithError(LinkState.Connecting, "stale");
        ApplyAdmittedSlot(admitted, new Peer());
        if (link != LinkState.Connected || linkError != "") throw new Exception("admission did not publish a clean link");
        if (trace != expected || mySlot != slot || localOriginBinding != binding || clientFloorWaitSlot != slot
            || !sessionStarted || sessionEpoch != 9 || myFloor != 3 || hostFloorCounter != 6 || hosting)
            throw new Exception("slot trace " + trace + " expected " + expected);
    }
    static void Main() {
        var t = new SlotTrace();
        t.SeedSessionAuthority(started:true, epoch:9, floor:3, hostFloor:6);
        t.Step(1, 7, true,  "wire0resetbind7rotatebarrier0item0to1seat1");
        t.Step(1, 7, false, "wire1");
        t.Step(1, 8, false, "wire1resetbind8rotatebarrier1item1to1");
        t.Step(2, 8, false, "wire1item1to2seat2");
        t.Step(2, 8, true,  "wire2resetbind8barrier2item2to2");
        Console.WriteLine("PASS A5 admitted-slot traces=5 failures=0 (offline C# 5)");
    }
}
'@
$connection = New-TestProjection -Index $index -MemberIds @(
    'F:EtgMultiplayer.EtgMultiplayerPlugin.connectionState'
    'P:EtgMultiplayer.EtgMultiplayerPlugin.link'
    'P:EtgMultiplayer.EtgMultiplayerPlugin.linkError'
)
$connectionFile = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EtgMultiplayerConnectionStateCore').Path
$members = $authority.Members, $connection.Code, $methods['Session.ApplyAdmittedSlot'][0].ToString() -join [Environment]::NewLine
$members = (& (Join-Path $PSScriptRoot 'test_v8_r3_client_recovery_gate.ps1') -ProjectionOnly) + [Environment]::NewLine + $members
$code = $fixture.Replace('/* MEMBERS */', $members) + [Environment]::NewLine + $authority.Core
$work = Join-Path ([IO.Path]::GetTempPath()) ('etgm-a5-' + [guid]::NewGuid().ToString('N'))
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$cs = Join-Path $work 'SlotTrace.cs'
$exe = Join-Path $work 'SlotTrace.exe'
$null = New-Item -ItemType Directory -Path $work
try {
    $null = Get-TestInputPlainItem $work
    [IO.File]::WriteAllText($cs, $code)
    & $csc /nologo /noconfig /langversion:5 /codepage:65001 /utf8output /nowarn:0649,0414,0169 "/out:$exe" $cs $connectionFile
    if ($LASTEXITCODE -ne 0) { throw "SlotTrace compile failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "SlotTrace failed: $LASTEXITCODE" }
} finally {
    foreach ($file in $cs,$exe) {
        if (Test-Path -LiteralPath $file) {
            $null = Get-TestInputPlainItem $file
            [IO.File]::Delete($file)
        }
    }
    [IO.Directory]::Delete($work, $false)
}
