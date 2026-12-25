#requires -Version 7.3
# #2482: independent of A4's remaining writes. Run with pwsh -NoProfile.
$ErrorActionPreference = 'Stop'
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
. (Join-Path $PSScriptRoot 'session_authority_projection.ps1')
$authority = Get-SessionAuthorityProjection (Join-Path $src Session)
$units = 'Menu','SteamBridge','Session','Reconnect','ModPresentationUi'
$barrierUnits = 'Identity','Protocol','WireSessionAdmissionIdentityCore','ModSessionFloorBridge','RecoveryReadiness'
$index = New-TestInputIndex -SourceFiles @(foreach ($unit in $units + $barrierUnits + @('PlayerMeshes','TeamEntryWire','CorpsePresentation','ModProtocolIngress','IngressAdapter','SessionAuthorityCore','SessionAuthorityAccess','Lifecycle','ModNetworkHeartbeat','ConnectionStateCore','SessionAdmissionTransitionsCore','CoopRecoveryInteractionCore','HostContinuation','ClientRecoveryGateCore','RecoveryCompletion','MidRunJoinWarpIntentCore','FloorReadyCore','FloorArrivalHandoffCore','LobbyRules','Mod')) {
    (Get-ChildItem $src -Recurse -File -Filter "EtgMultiplayer$unit.cs").FullName
})
$names = 'sessionStarted','hosting','hostFloorCounter','mySlot','myFloor','sessionEpoch'
$checks = 0
$methods = @{}
$commands = 0
foreach ($tree in $index.Compilation.SyntaxTrees) {
    $unit = [IO.Path]::GetFileNameWithoutExtension($tree.FilePath).Substring('EtgMultiplayer'.Length)
    if ($unit -notin $units -and $unit -notin 'ModProtocolIngress','IngressAdapter','Lifecycle') { continue }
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
    'PrepareClientRecovery(handle);sessionAuthority.PrepareJoin();sessionAdmission.RevokeTeamEntry();SetManualPeer(handle);connectionState.SetLinkWithError(LinkState.Connecting,"");'
)
Assert-Order Menu.StartHostSession @(
    'if(!UseUdpTransport())','ClearPeersAndEnemiesForEntry();ClearManualPeer();sessionAuthority.OpenHostLobby();connectionState.SetLinkWithError(LinkState.Listening,"");'
)
$steamJoin = 'if(ReconnectCurrentClient(target))return;PrepareClientRecovery(target);ClearPeerState();ClearEnemies();sessionAuthority.PrepareJoin();SetManualPeer(target);'
Assert-Order SteamBridge.BeginSteamClientSession @('if(!UseSteamTransport())','if(!target.IsValid)',$steamJoin,'connectionState.SetLinkWithError(LinkState.Connecting,"");')
Assert-Order SteamBridge.CompleteSteamClientBinding @(
    'recovering=completed.Recovering;if(recovering){if(!RebindSteamClientForReconnect(target,ev.RemoteSteamId))'
    'steamLobby.NoteReconnectEstablished();', 'return;}', $steamJoin
    'steamSocketsBoundHost=ev.RemoteSteamId;steamBoundPeerHandle.Bind(target);connectionState.SetLinkWithError(LinkState.Connecting,"");'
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
    'actualHost!=host)returnfalse;', 'FlushRecoveryWrites();SetManualPeer(target);steamBoundPeerHandle.Bind(target);DropDeferredPacketsFrom(old);'
    'domainRoutes.Cleanup(EtgCleanupReason.Rebind);returntrue;'
)
Assert-Order Session.ApplyAdmittedSlot @(
    'sessionChanged=AcceptWireSession(announcedSession);', 'if(bindingChanged)localOriginBinding=announcedBinding;'
    'EnsureBlankRequestNamespace();', 'BeginRecoveryBarrier('
    'if(data[6]==2&&(!sessionStarted||clientHostResumeCompletedEpoch!=sessionEpoch)){coopRecoveryInteraction.RequireHostResume();clientRecoveryGate.YieldToHostResume();}'
    'if(data[6]==1&&!clientHostResumeRequired&&(!sessionStarted||clientRecoveryCompletedEpoch!=sessionEpoch))clientRecoveryGate.RequireJournalRecovery();'
    'if(firstSlotAssignment||sessionChanged||bindingChanged||mySlot!=data[5])'
    'ClearLocalActiveItemBinding(mySlot,data[5],sessionChanged,false);if(mySlot!=data[5]){sessionAuthority.AssignSlot(data[5]);heartbeatIdentity.ResetForSlotChange();RemoveRemotePlayer(mySlot);'
    'connectionState.SetLinkWithError(LinkState.Connected,"");', 'floorReadyCore.RebindWait(clientFloorWait,sessionEpoch,myFloor,manualPeer,wireSessionId,mySlot);'
)
Assert-Order Session.ClearPeerState @('peers.Clear();participants.Clear();','ClearRemotePlayers();sessionAuthority.ReleaseSlot();heartbeatIdentity.ResetForSlotChange();')
# Both detach paths must finish the extracted presentation cleanup before releasing the seat.
Assert-Order Lifecycle.ClearClientLinkPresentation @(
    'ClearClientDisconnectExtras(phase);'
    'RunCleanupStepIsolated(phase,"ClearTreadnaughtPresentation",ClearTreadnaughtPresentation);}'
)
$detach = 'sessionAuthority.ReleaseSlot();RunCleanupStepIsolated(cleanupPhase,"ClearPendingEnemyHits",ClearPendingEnemyHits);rosterAnnouncements.InvalidateReceivedRoster();'
Assert-Order Session.DropConnection @(
    'if(IsClient){conststringcleanupPhase="disconnect";'
    'RunCleanupStepIsolated(cleanupPhase,"ResetMidRunJoinState",delegate{ResetMidRunJoinState(preserveLocalGhostWait:true);});'
    ('domainRoutes.Cleanup(EtgCleanupReason.Disconnect);' + $detach), 'connectionState.SetLinkWithError(LinkState.Connecting,"Host timed out; reconnecting.");'
)
Assert-Order Reconnect.ResetCurrentClientForReconnect @(
    'conststringcleanupPhase="reconnect";'
    'RunCleanupStepIsolated(cleanupPhase,"ClearClientInventoryPreparation",delegate{ClearClientInventoryPreparation();});'
    'clientRecoveryGate.InvalidateHandshake();', ('ClearClientLinkPresentation(cleanupPhase);' + $detach), 'connectionState.SetLinkWithError(LinkState.Connecting,"");', 'ProtectForRecovery();'
)
Assert-Order Reconnect.ResetUnstartedClientForRebind @(
    'ClearGhosts();ResetMapTeleportPending();sessionAuthority.ReleaseSlot();rosterAnnouncements.InvalidateReceivedRoster();'
    'connectionState.SetLinkWithError(LinkState.Connecting,"");'
)
Assert-Order ModPresentationUi.DrawPanel @(
    'GUILayout.Button(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Clear Session",', '{host.ClearSessionFromMenu();host.LogBoth("Peer table cleared.");}'
)
Assert-Order Session.AcceptSessionControl @(
    'if(newSession){ResetClientRecoveryForEpoch(epoch);ResetRemotePoseState("session-epoch");ResetCombatSession();sessionAuthority.AcceptClientEpoch(epoch);'
    'lobbyReadiness.EnterSession();sessionAuthority.ResetLocalFloor();ResetHeartStorageSession();', 'RequestIncomeBaseline("session-start");'
    'if(!newSession&&floor>myFloor){ClearEnemies();BeginBlankFloorNamespace(myFloor,floor);ResetHeartStorageFloor();}'
    'sessionFloorFollow.AcceptFloorSeed(seed);sessionAuthority.PublishClientFloor(floor);InvalidateRemoteFloorPosition();','InitializeSeed(seed);sessionFloorFollow.ScheduleFollowRetry();'
)
Assert-Order ModProtocolIngress.HandleWorldPacket @(
    'if(port.TryHandleControl(type,data))return;', 'if(type==StateFrameCoalesceWire.Message)'
)
Assert-Order IngressAdapter.TryHandleControl @(
    'if(type==MsgFloorDescriptor){owner.AcceptFloorDescriptor(data);returntrue;}returntype==MsgSessionStart||type==MsgFloorSync;'
)
"PASS A5 syntax: checks=$checks files=5 directWrites=0 commands=$commands (C# 5; legacy dispatch disabled)"

# The real admitted-slot method with local callback probes. No packet routing or game runtime.
$fixture = @'
using System;
using System.Collections.Generic;
using EtgMultiplayer;
using PeerHandle = System.Int32;
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    /* MEMBERS */
    internal struct NetworkUiHost { __UI_COMMAND__ }
    void ClearPeerState() { trace += "peers" + mySlot; }
    void ClearEnemies() { trace += "enemies" + mySlot; }
    const int PacketSize = 24;
    string trace;
    readonly SessionAdmissionTransitionsCore sessionAdmission = new SessionAdmissionTransitionsCore();
    readonly FloorArrivalHandoffCore floorArrival = new FloorArrivalHandoffCore();
    readonly FloorReadyCore floorReadyCore = new FloorReadyCore();
    readonly MidRunJoinWarpIntentCore midRunJoinWarpIntent = new MidRunJoinWarpIntentCore();
    int lobbyLoadMembers { get { return floorArrival.LobbyMembers; } }
    bool lobbyGameplayBegun, pendingRuleEditMenu, changeWire;
    int manualPeer;
    uint clientHostResumeCompletedEpoch, clientRecoveryCompletedEpoch, localOriginBinding;
    class ClientRecoveryJournal {} class ClientRecoveryHandshake {}
    readonly Guid participantId = Guid.NewGuid(), runId = Guid.NewGuid(), branch = Guid.NewGuid();
    Guid IncomeBranch() { return branch; }
    bool RecoveryBaselineReady(RecoveryBaseline baseline) { throw new Exception("unexpected install"); }
    class IncomeDomainProvider : IRecoveryDomainProvider {
        public string Domain { get; private set; }
        public IncomeDomainProvider(EtgMultiplayerPlugin owner, string domain) { Domain = domain; }
        public bool IsReady(RecoveryBaseline baseline) { throw new Exception("unexpected probe"); }
        public void OnRecoveryCancelled(string reason) {}
    }
    internal class ParticipantIdentityPort {
        internal WireSessionAdmissionIdentityCore.State wireAdmission;
        internal Guid wireSessionId { get { return wireAdmission.WireSessionId; } }
        internal List<uint> originBindings = new List<uint>();
        internal Guid localIncarnationId;
        internal uint connectionNonce;
        internal ParticipantIdentityPort(EtgMultiplayerPlugin plugin) {
            plugin.trace += "wire" + plugin.mySlot;
            wireAdmission = plugin.wireAdmission;
        }
        internal void ClearGoopState() {}
        internal void ResetGoopWireSession() {}
    }
    class Peer { public Guid marker77Wire;public uint marker77Binding,marker77Generation,connectionGeneration;public PeerHandle marker77Handle,handle; public bool checkpointDeflate, playerShotShell, stablePoof, associatedMeshes; }
    internal sealed class FloorDescriptor { public int generation, lobbyMembers; public uint epoch; public bool restart, resume; }
    FloorDescriptor currentFloorDescriptor, clientFloorWait = new FloorDescriptor { epoch = 9, generation = 3 };
    class Lobby { public void NoteSessionEstablished() {} public void NoteBaselineInstalled() {} }
    Lobby steamLobby;
    void ResetRatMazeRecoveryBaseline() { trace += "reset"; }
    void EnsureBlankRequestNamespace() { trace += "bind" + localOriginBinding; }
    void RotateLocalIncarnation(string reason) { trace += "rotate"; }
    void ClearStatusCrystals() {}
    void ResetRemotePoseState(string reason) {}
    void ClearLocalActiveItemBinding(int oldSeat, int newSeat, bool changed, bool reset) {
        if (mySlot != oldSeat || changed != changeWire || reset) throw new Exception("stale item binding");
        trace += "item" + oldSeat + "to" + newSeat;
    }
    void RemoveRemotePlayer(int slot) {
        if (slot != mySlot || lastSentIdentity != 255) throw new Exception("seat not published");
        trace += "seat" + slot;
    }
    void LogBoth(string text) {
        if (text.Contains("(wire-session)")) trace += "session" + mySlot;
        if (text.Contains("(slot-assignment)")) trace += "assignment" + mySlot;
    }
    void TryMatchCrossTransportClientJournal() {}
    void Step(byte slot, uint binding, Guid wire, string expected, byte recoveryMode = 0) {
        trace = ""; changeWire = wire != wireSessionId;
        Guid previous = recoveryReadiness.Current.BaselineId;
        bool rebind = changeWire || binding != localOriginBinding;
        if (mySlot != slot) { bool identityChanged; heartbeatIdentity.TryBeginAnnouncement(MsgPlayerState, 7, out identityChanged); }
        byte[] admitted = new byte[68]; admitted[5] = slot; admitted[6] = recoveryMode;
        participantId.ToByteArray().CopyTo(admitted, 8);
        wire.ToByteArray().CopyTo(admitted, 24);
        BitConverter.GetBytes(binding).CopyTo(admitted, 40);
        connectionState.SetLinkWithError(LinkState.Connecting, "stale");
        ApplyAdmittedSlot(admitted, new Peer());
        RecoveryBaseline baseline = recoveryReadiness.Current;
        if (recoveryReadiness.Stage != RecoveryStage.LoadingFloor || !baseline.IsValid || baseline.Floor != 1
            || wireSessionId != wire || baseline.WireSessionId != wire || baseline.SessionEpoch != 9
            || baseline.RunId != runId || baseline.BranchId != branch || baseline.OriginBinding != binding
            || (previous != baseline.BaselineId) != rebind)
            throw new Exception("admission barrier " + recoveryReadiness.Describe());
        if (link != LinkState.Connected || linkError != "") throw new Exception("admission did not publish a clean link");
        if (trace != expected || mySlot != slot || localOriginBinding != binding || !floorReadyCore.MatchesWait(wireSessionId,manualPeer,slot,false)
            || !sessionStarted || sessionEpoch != 9 || myFloor != 3 || hostFloorCounter != 6 || hosting)
            throw new Exception("slot trace " + trace + " expected " + expected);
    }
    static void Main() {
        var saturated = new PlayerMeshIdCursorCore();
        saturated.PublishRecoveredId(uint.MaxValue-1); saturated.NonWrapping = true;
        if (saturated.AllocateMeshId() != uint.MaxValue || saturated.AllocateMeshId() != 0)
            throw new Exception("association id exhaustion");
        saturated.PublishRecoveredId(1);
        if (saturated.AllocateMeshId() != 0) throw new Exception("stale recovery reused mesh id");
        var legacy = new PlayerMeshIdCursorCore(); legacy.PublishRecoveredId(uint.MaxValue);
        if (legacy.AllocateMeshId() != 1) throw new Exception("legacy id rollover changed");
        Console.WriteLine("PASS non-reusable mesh ID and unchanged legacy rollover");
        var t = new EtgMultiplayerPlugin();
        t.SeedSessionAuthority(started:true, epoch:9, floor:3, hostFloor:6);
        t.BeginRecoveryBarrier("no-wire", 1);
        if (t.recoveryReadiness.Stage != RecoveryStage.Suspended) throw new Exception("empty wire bound");
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        t.Step(1, 7, first, "wire0resetbind7rotatesession0item0to1seat1");
        t.Step(1, 7, first, "wire1");
        t.Step(1, 8, first, "wire1resetbind8rotateassignment1item1to1");
        t.Step(2, 8, first, "wire1item1to2seat2");
        t.Step(1, 264, first, "wire2resetbind264rotateassignment2item2to1seat1");
        t.Step(2, 8, second, "wire1resetbind8rotatesession1item1to2seat2");
        t.Step(2, 8, first, "wire2resetbind8session2item2to2");
        Console.WriteLine("PASS A5 wire admission, barrier binding, seat changes and replay");
        // Use the real host getters and gate for journal admission, host takeover and a late journal flag.
        var journal = new ClientRecoveryJournal();
        var handshake = new ClientRecoveryHandshake();
        t.clientRecoveryGate.StageJournal(journal);
        t.clientRecoveryGate.BindValidatedHandshake(handshake);
        t.Step(2, 8, first, "wire2", 1);
        if (!t.clientRecoveryRequired || t.clientHostResumeRequired || t.pendingClientJournal != journal || t.clientRecoveryHandshake != handshake)
            throw new Exception("journal admission");
        t.Step(2, 8, first, "wire2", 2);
        if (t.clientRecoveryRequired || !t.clientHostResumeRequired || t.pendingClientJournal != null || t.clientRecoveryHandshake != handshake)
            throw new Exception("journal did not yield to host resume");
        t.Step(2, 8, first, "wire2", 1);
        if (t.clientRecoveryRequired || !t.clientHostResumeRequired || t.pendingClientJournal != null || t.clientRecoveryHandshake != handshake)
            throw new Exception("late journal flag overrode host resume");
        Console.WriteLine("PASS A5 recovery admissions=3 failures=0 (offline C# 5)");
        t.BeginRecoveryBarrier("no-floor", 0);
        if (t.recoveryReadiness.Stage != RecoveryStage.Suspended || t.recoveryReadiness.LastReason != "suspended:waiting-floor")
            throw new Exception("zero floor did not suspend");
        t.trace = "";
        new NetworkUiHost(t).ClearSessionFromMenu();
        if (t.trace != "peers2enemies2" || t.mySlot != 0 || !t.sessionStarted || t.sessionEpoch != 9)
            throw new Exception("menu release order: " + t.trace + " slot=" + t.mySlot);
        Console.WriteLine("PASS A5 menu command: peers, enemies, slot release");
    }
}
}
'@
$connection = New-TestProjection -Index $index -MemberIds @(
    'F:EtgMultiplayer.EtgMultiplayerPlugin.connectionState'
    'P:EtgMultiplayer.EtgMultiplayerPlugin.link'
    'P:EtgMultiplayer.EtgMultiplayerPlugin.linkError'
)
$connectionFile = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EtgMultiplayerConnectionStateCore').Path
$members = $authority.Members, $connection.Code, $methods['Session.ApplyAdmittedSlot'][0].ToString(), $methods['Session.ClearSessionFromMenu'][0].ToString() -join [Environment]::NewLine
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$ui = New-TestProjection -Index $index -MemberIds @(
    "F:$owner.NetworkUiHost.owner"; "M:$owner.NetworkUiHost.#ctor($owner)"; "M:$owner.NetworkUiHost.ClearSessionFromMenu"
)
$fixture = $fixture.Replace('__UI_COMMAND__', $ui.Code)
$slotOwners = New-TestProjection -Index $index -MemberIds @(
    "F:$owner.wireAdmission"; "P:$owner.wireSessionId"; "F:$owner.recoveryReadiness"
    "M:$owner.AcceptWireSession(System.Guid)"; "M:$owner.ReadParticipantId(System.Byte[],System.Int32)"
    "M:$owner.BeginRecoveryBarrier(System.String,System.UInt16)"
    "T:$owner.PlayerMeshIdCursorCore"; "F:$owner.playerMeshIdCursor"
    "F:$owner.disabledMeshAssignmentWire"; "F:$owner.disabledMeshAssignmentBinding"; "M:$owner.AdmittedMeshAssignment(System.Byte[])"
    "T:$owner.HeartbeatIdentityAnnouncementCore"; "F:$owner.heartbeatIdentity"; "P:$owner.lastSentIdentity"; "F:$owner.MsgPlayerState"
    "F:$owner.coopRecoveryInteraction"; "P:$owner.clientHostResumeRequired"
    # The recovery holder and its three views live on the RecoveryCompletion partial.
    "F:$owner.clientRecoveryGate"; "P:$owner.clientRecoveryRequired"; "P:$owner.pendingClientJournal"; "P:$owner.clientRecoveryHandshake"
)
$coreTypes = New-TestProjection -Index $index -MemberIds @(
    'T:EtgMultiplayer.WireSessionKey'; 'T:EtgMultiplayer.WireSessionAdmissionIdentityCore'
    'T:EtgMultiplayer.ClientRecoveryGateCore', 'T:EtgMultiplayer.CoopRecoveryInteractionCore', 'T:EtgMultiplayer.FloorReadyCore', 'T:EtgMultiplayer.MidRunJoinWarpIntentCore'
)
$count = Get-TestMember -Index $index -TypeName 'EtgMultiplayer.FoyerLobbyRules' -Kind Method -Name Count
$assignment = New-TestProjection -Index $index -MemberIds @(
    'F:EtgMultiplayer.TeamEntryWire.AssignmentSize'; 'F:EtgMultiplayer.TeamEntryWire.AssociationBit'; 'M:EtgMultiplayer.TeamEntryWire.CatalogOffset(System.Byte[])'
)
$code = $fixture.Replace('/* MEMBERS */', ($members + [Environment]::NewLine + $slotOwners.Code)) + [Environment]::NewLine + $authority.Core
$identity = New-TestProjection -Index $index -MemberIds @(
    "M:EtgMultiplayer.ParticipantIdentityFlow.AcceptWireSession($owner.ParticipantIdentityPort,System.Guid)"
    'M:EtgMultiplayer.ParticipantIdentityFlow.ReadParticipantId(System.Byte[],System.Int32)'
)
$reader = Get-TestMember -Index $index -TypeName 'EtgMultiplayer.EnvelopeCodec' -Kind Method -Name ReadGuid
$code += "`nnamespace EtgMultiplayer { static class ParticipantIdentityFlow { $($identity.Code) } static class EnvelopeCodec { $($reader.Source) } }"
$readiness = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.RecoveryReadiness').Path
$code += [Environment]::NewLine + "namespace EtgMultiplayer { $($coreTypes.Code) internal static class TeamEntryWire { $($assignment.Code) } }"
$code += [Environment]::NewLine + "namespace EtgMultiplayer { internal static class FoyerLobbyRules { $($count.Source) } }"
$work = Join-Path ([IO.Path]::GetTempPath()) ('etgm-a5-' + [guid]::NewGuid().ToString('N'))
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$cs = Join-Path $work 'SlotTrace.cs'
$exe = Join-Path $work 'SlotTrace.exe'
$null = New-Item -ItemType Directory -Path $work
try {
    $null = Get-TestInputPlainItem $work
    [IO.File]::WriteAllText($cs, $code)
    & $csc /nologo /noconfig /langversion:5 /codepage:65001 /utf8output /nowarn:0649,0414,0169 "/out:$exe" $cs $connectionFile $readiness $((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.SessionAdmissionTransitionsCore').Path) $((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.FloorArrivalHandoffCore').Path)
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
