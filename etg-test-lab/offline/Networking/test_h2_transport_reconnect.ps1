#requires -Version 7.0
param([string]$OutputDirectory = '')

$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$source = Join-Path $project 'src'
$build = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + [IO.Path]::DirectorySeparatorChar
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $build ('h2-transport-' + [Guid]::NewGuid().ToString('N')) }
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $out.StartsWith($build, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $out)) {
    throw 'OutputDirectory must be a fresh directory under TEMP.'
}
$null = New-Item -ItemType Directory -Path $out
$extraction = Join-Path $out 'Product.cs'
& (Join-Path $project 'tools/extract_product_members.ps1') -Source $source -Out $extraction -Members @{
    'EtgMultiplayerFoyerLobby.cs' = @('TryHoldLobbySeat','PublishLobbyHoldChange','lobbyMembership','lobbyReadiness')
    'EtgMultiplayerFoyerBossRush.cs' = @('admissionAttemptId')
    'EtgMultiplayerAuthoredAudioPlayerImpactCapture.cs' = @('authoredAudioInbox')
    'EtgMultiplayerLifecycle.cs' = @('RunCleanupStepIsolated','ClearTransientRevivals','ClearClientLinkEffects','ClearClientLinkPresentation')
    'EtgMultiplayerSessionAuthorityAccess.cs' = @('MsgHello','sessionAuthority','runIdentityHello','wireAdmission','contentGateReadyLogged','contentManifestMatches')
    'EtgMultiplayerRecoveryCompletion.cs' = @('clientRecoveryGate')
    'EtgMultiplayerRecoveryState.cs' = @('ClientInventoryPreparationPhase')
    'EtgMultiplayerReconnect.cs' = @('ResetCurrentClientForReconnect','RetireClientInventoryPreparation','clientRecoveryInventoryPrepared','clientInventoryPreparation')
    'EtgMultiplayerModNetworkHeartbeat.cs' = @('TransportKind','connectionState')
    'EtgMultiplayerMod.cs' = @('BuildPacket','WritePacketHeader','Magic','PacketSize')
    'EtgMultiplayerSession.cs' = @('PeerTimeout','DropConnection','CloseHostPeer','ReleaseDrillRoomsOnDisconnect','sessionAdmission','rosterAnnouncements',
        'ClearClientDisconnectExtras','HandleSessionHello','MsgReject','RejectReasonProtocol','RejectReasonContentManifest',
        'HelloBoundVisualPages','BoundSessionLayoutMask')
    'EtgMultiplayerCombat.cs' = @('HitCapacity','pendingEnemyHits','PendingEnemyHit','HitSlotPool','HitTicket','hitPool',
        'hitGeneration','initialHitOrder','hitDiscard','firstRetry','PublishHit','ReserveHit','ReturnHit','IsCurrentHit',
        'RetireIfCurrent','ClearPendingEnemyHits')
    'EtgMultiplayerSteamBridge.cs' = @('pendingInboundHandshakeAt', 'expiredInboundHandshakes','SteamBoundPeerHandleCore','steamBoundPeerHandle',
        'HandleSteamClientPeerTimeout', 'HandleSteamHostPeerDisconnected', 'NoteSteamInboundConnected',
        'TickSteamInboundHandshakeTimeout')
}
$session = [IO.File]::ReadAllText((Join-Path $source 'Session/EtgMultiplayerSession.cs'))
$hello = [regex]::Matches($session, '(?ms)^            if \(type == MsgHello\)\r?\n            \{.*?^            \}')
if ($hello.Count -ne 1) { throw 'Expected one Hello dispatch branch.' }
$identity = [IO.File]::ReadAllText((Join-Path $source 'Session/EtgMultiplayerIdentity.cs'))
$helloFields = [regex]::Matches($identity, '(?m)^\s*internal const byte MsgHello\s*=\s*[^;]+;')
if ($helloFields.Count -ne 1) { throw 'Expected exactly one current MsgHello opcode' }
$helloOpcode = $helloFields[0].Value
function Exact-H2Owner([string]$text,[string]$name) {
    $unit=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $nodes=@($unit.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq $name -and $null -eq $_.TypeParameterList
    })
    if ($unit.ContainsDiagnostics -or $nodes.Count -ne 1) { throw "Expected exact H2 owner $name" }
    $nodes[0]
}
function Exact-H2Members($node,[string[]]$names) {
    foreach ($name in $names) {
        $member=@($node.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($member.Count -ne 1) { throw "Expected one $($node.Identifier.ValueText).$name" }
        $member[0].ToString()
    }
}
$identityOwner=Exact-H2Owner $identity 'ParticipantIdentityFlow'
$gateBody=@(($identityOwner.Members | Where-Object {$_.Identifier.ValueText -ceq 'HandleParticipantHello'}).Body.Statements)
$gateEnd=[Array]::IndexOf([string[]]@($gateBody.ForEach({$_.ToString()})), 'port.contentManifestMatches++;')
if ($gateEnd -lt 1) { throw 'Missing executable production catalog/admission boundary' }
$catalogGate=@($gateBody[0..$gateEnd].ForEach({$_.ToString()})) -join [Environment]::NewLine
$identityPort=Exact-H2Owner ([IO.File]::ReadAllText((Join-Path $source 'Session/EtgMultiplayerSessionAuthorityAccess.cs'))) 'ParticipantIdentityPort'
$identityPortMembers=Exact-H2Members $identityPort @('owner','ParticipantIdentityPort','IsClient','hosting','wireAdmission','MsgReject',
    'RejectReasonProtocol','BuildPacket','SendTo','contentManifestDeferred','contentManifestMatches','contentGateReadyLogged',
    'pickupWireMap','RejectReasonContentManifest','LogBoth')
$identityConsts=Exact-H2Members $identityOwner @('ProtocolRevision','HelloRequesterBoundBlankAck')
$manifestOwner=Exact-H2Owner ([IO.File]::ReadAllText((Join-Path $source 'Gameplay/Combat/EtgMultiplayerProjectileDescriptor.cs'))) 'ContentManifest'
$manifestFields=Exact-H2Members $manifestOwner @('HelloSize','HelloCompatibilityOffset','HelloFingerprintOffset')
$prepOwner=Exact-H2Owner ([IO.File]::ReadAllText((Join-Path $source 'Session/EtgMultiplayerRecoveryState.cs'))) 'ClientInventoryPreparation'
$prepPhase=Exact-H2Members $prepOwner @('phase')
# Keep the live lookup, not the old plug-in partial or a test-side boolean.
$removalSource = [IO.File]::ReadAllText((Join-Path $source 'Session/EtgMultiplayerLobbyRemoval.cs'))
$removal = [regex]::Matches($removalSource, '(?ms)^        internal static bool HasPendingLobbyRemovalForHandle<T>\(T port, PeerHandle handle\) where T : struct, IPort\s*(?<body>\{.*?^        \})')
$removalHost = [IO.File]::ReadAllText((Join-Path $source 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerBossRush.cs'))
$removalDirectory = [IO.File]::ReadAllText((Join-Path $source 'Networking/EtgMultiplayerSteamDirectory.cs'))
if ($removal.Count -ne 1 -or !$removalHost.Contains('return steamDirectory.HasPendingLobbyRemovalForHandle(handle);') -or
    !$removalDirectory.Contains('return LobbyRemovalFlow.HasPendingLobbyRemovalForHandle(new LobbyRemovalPort(this), handle);')) {
    throw 'Expected the actual LobbyRemoval forwarders and exact lookup'
}
$removalBody = $removal[0].Groups['body'].Value.Replace('port.Entries','pendingLobbyRemovals')

# Pull just the independently executable scheduling part of the real hello owner.
$helloStateFile = Join-Path $source 'Session/EtgMultiplayerRunIdentityHelloStateCore.cs'
$helloStateUnit = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($helloStateFile)).GetRoot()
$helloState = @($helloStateUnit.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'RunIdentityHelloStateCore'
})
if ($helloStateUnit.ContainsDiagnostics -or $helloState.Count -ne 1) { throw 'Missing unique real hello timer owner.' }
$timerMembers = foreach ($name in 'remainingHelloSeconds','RequestImmediateHello','TryBeginHello','DeferForMissingFingerprint') {
    $match = @($helloState[0].Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $_.Declaration.Variables.Count -eq 1 -and $_.Declaration.Variables[0].Identifier.ValueText -ceq $name
        } elseif ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
            $_.Identifier.ValueText -ceq $name -and $_.Body
        }
    })
    if ($match.Count -ne 1) { throw "Expected one real hello timer member: $name" }
    $match[0].ToString()
}

function Set-H2FixtureSite([string]$text, [string]$from, [string]$to) {
    if ([regex]::Matches($text,[regex]::Escape($from)).Count -ne 1) { throw "Unexpected H2 fixture site: $from" }
    return $text.Replace($from,$to)
}
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../offline/Networking/restored/H2TransportReconnectTests.cs'))
$fixture = Set-H2FixtureSite $fixture 'private enum LinkState { Connecting }' ''
$fixture = Set-H2FixtureSite $fixture 'pendingDrillRoomEvents = new List<int>(), pendingEnemyHits = new List<int>();' 'pendingDrillRoomEvents = new List<int>();'
$fixture = Set-H2FixtureSite $fixture 'private object gunSoulReset, clientRecoveryHandshake;' 'private object gunSoulReset;'
$fixture = Set-H2FixtureSite $fixture 'lobbyReturning, hasRosterRevision, protectedForRecovery;' 'lobbyReturning, protectedForRecovery;'
$fixture = Set-H2FixtureSite $fixture 'lobbyEpoch = 1, mySlot, lobbyRevision, rosterRevision, worldState;' 'lobbyEpoch = 1, lobbyRevision, rosterRevision, worldState;'
$fixture = Set-H2FixtureSite $fixture 'private float sinceLastRx, helloTimer;' ''
$fixture = Set-H2FixtureSite $fixture 'private LinkState link;' ''
$fixture = Set-H2FixtureSite $fixture 'private string linkError;' ''
$fixture = Set-H2FixtureSite $fixture 'private void ClearClientDisconnectExtras() { }' ''
$fixture = Set-H2FixtureSite $fixture 'private Guid admissionAttemptId = Guid.NewGuid();' ''
$fixture = Set-H2FixtureSite $fixture 'Guid identity = plugin.participantId, previousAttempt = plugin.admissionAttemptId;' 'plugin.sessionAdmission.BeginAdmissionAttempt(); Guid identity = plugin.participantId, previousAttempt = plugin.admissionAttemptId;'
$fixture = Set-H2FixtureSite $fixture 'private PeerHandle rejectedHelloPeer, removalHelloPeer;' 'private PeerHandle removalHelloPeer;'
$fixture = Set-H2FixtureSite $fixture 'if (from.Equals(rejectedHelloPeer)) return;' ''
$fixture = Set-H2FixtureSite $fixture 'private void HandleParticipantHello(byte[] data, PeerHandle from)' 'private void AcceptOfflineSeatOutcome(byte[] data, PeerHandle from)'
$fixture = Set-H2FixtureSite $fixture 'plugin.rejectedHelloPeer = rejected;' ''
$fixture = Set-H2FixtureSite $fixture 'plugin.DispatchHelloFixture(MsgHello, null, hello);' @'
var offer=plugin.BoundHelloForFixture();
            var unbound=(byte[])offer.Clone();
            unbound[7]=(byte)(unbound[7] & ~HelloBoundVisualPages);
            plugin.DispatchHelloFixture(MsgHello, unbound, hello);
            Check(!plugin.peers.ContainsKey(hello)
                && plugin.wireAdmission.ProtocolMismatchRejects==1 && plugin.rejectionPeer.Equals(hello)
                && plugin.rejection[4]==MsgReject && plugin.rejection[6]==RejectReasonProtocol,"bug32-unbound-hello-refused");
            byte stamp=offer[ContentManifest.HelloSize+8];
            plugin.DispatchHelloFixture(MsgHello, offer, hello);
            Check(offer[ContentManifest.HelloSize+8]==stamp,"bug32-bound-hello-restores-layout");
'@
$fixture = Set-H2FixtureSite $fixture 'plugin.DispatchHelloFixture(MsgHello, null, kicked);' 'plugin.DispatchHelloFixture(MsgHello, plugin.BoundHelloForFixture(), kicked);'
$fixture = Set-H2FixtureSite $fixture 'plugin.DispatchHelloFixture(MsgHello, null, rejected);' @'
var wrongCatalog=plugin.BoundHelloForFixture();
            wrongCatalog[ContentManifest.HelloSize]^=1;
            plugin.DispatchHelloFixture(MsgHello, wrongCatalog, rejected);
            Check(plugin.wireAdmission.ContentManifestRejections==1 && plugin.rejectionPeer.Equals(rejected)
                && plugin.rejection[4]==MsgReject && plugin.rejection[6]==RejectReasonContentManifest,"bug32-catalog-hello-refused");
'@
$fixture = Set-H2FixtureSite $fixture 'plugin.ResetCurrentClientForReconnect();' @'
plugin.clientInventoryPreparation=new ClientInventoryPreparation { phase=ClientInventoryPreparationPhase.Prepared };
            plugin.clientRecoveryInventoryPrepared=true;
            plugin.ResetCurrentClientForReconnect();
            Check(!plugin.clientRecoveryInventoryPrepared && plugin.clientInventoryPreparation.phase==ClientInventoryPreparationPhase.Retired
                && plugin.disconnectNativeCalls=="CMPBR","bug11-real-disconnect-extras");
'@
$fixture = Set-H2FixtureSite $fixture 'private PeerHandle steamSocketsBoundPeer, manualPeer;' 'private PeerHandle manualPeer;'
$fixture = Set-H2FixtureSite $fixture 'manualPeer = handle, steamSocketsBoundPeer = handle };' 'manualPeer = handle }; plugin.steamBoundPeerHandle.Bind(handle);'
$fixture = Set-H2FixtureSite $fixture '!plugin.steamSocketsBoundPeer.IsValid' '!plugin.steamBoundPeerHandle.Matches(closed)'
$fixture = Set-H2FixtureSite $fixture 'manualPeer = reconnectHandle, steamSocketsBoundPeer = reconnectHandle };' 'manualPeer = reconnectHandle }; reconnecting.steamBoundPeerHandle.Bind(reconnectHandle);'
$fixture = Set-H2FixtureSite $fixture 'reconnecting.steamSocketsBoundPeer = default(PeerHandle);' 'reconnecting.steamBoundPeerHandle.Clear();'
$fixture = Set-H2FixtureSite $fixture 'var plugin = new EtgMultiplayerPlugin { IsClient = true, mySlot = 2, worldState = 255, hasRosterRevision = true };' @'
var plugin = new EtgMultiplayerPlugin { IsClient = true, worldState = 255 };
            plugin.sessionAuthority.AssignSlot(2);
            plugin.rosterAnnouncements.AcceptRoster();
            plugin.runIdentityHello.DeferForMissingFingerprint();
            plugin.connectionState.SetLinkWithError(LinkState.Connected, "previous");
'@
$fixture = Set-H2FixtureSite $fixture 'plugin.pendingEnemyHits.Add(1);' 'plugin.PublishHit(plugin.ReserveHit(1u, false));'
$fixture = Set-H2FixtureSite $fixture 'plugin.clientRecoveryHandshake = new object();' 'plugin.clientRecoveryGate.BindValidatedHandshake(new object()); plugin.clientRecoveryGate.StageJournal(plugin.journal);'
$fixture = Set-H2FixtureSite $fixture 'plugin.clientRecoveryHandshake == null' 'plugin.clientRecoveryGate.Handshake == null && ReferenceEquals(plugin.clientRecoveryGate.Journal, retainedJournal)'
$fixture = Set-H2FixtureSite $fixture 'plugin.mySlot == 0 && !plugin.hasRosterRevision' 'plugin.sessionAuthority.MySlot == 0 && !plugin.rosterAnnouncements.HasReceivedRoster'
$fixture = Set-H2FixtureSite $fixture 'plugin.sinceLastRx == PeerTimeout && plugin.helloTimer == 0f && plugin.linkError == ""' 'plugin.connectionState.SinceLastRx == PeerTimeout && plugin.runIdentityHello.TryBeginHello(true, 0f) && plugin.connectionState.Link == LinkState.Connecting && plugin.connectionState.LinkError == ""'
$fixturePath = Join-Path $out 'H2Fixture.cs'
[IO.File]::WriteAllText($fixturePath,$fixture)

# The generic gate stays production code; opaque anchors stand for the fixture's in-memory journal and handshake.
$product = [IO.File]::ReadAllText($extraction).
    Replace('EtgMultiplayer.ParticipantIdentityFlow.MsgHello','ParticipantIdentityFlow.MsgHello').
    Replace('ClientRecoveryGateCore.State<ClientRecoveryJournal, ClientRecoveryHandshake>', 'ClientRecoveryGateCore.State<object, object>') + @"
namespace UnityEngine {
    internal struct Vector3 { public float x,y,z; public static Vector3 zero { get { return default(Vector3); } } }
}
namespace EtgMultiplayer {
internal sealed class RunIdentityHelloStateCore { $timerMembers }
internal sealed class PunchoutGunController { } // Opaque unused native handle in the real hit slot.
internal static class ContentManifest { $manifestFields }
internal sealed class CompatPickupWireMap {
    internal const ulong Catalog=0x854412UL, Layout=0x1317UL;
    internal ulong CatalogStamp { get { return Catalog; } }
    internal ulong LayoutStamp { get { return Layout; } }
}
}
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
internal sealed class KillSynergyCollision {}
    private sealed class ClientInventoryPreparation { $prepPhase }
    internal struct ParticipantIdentityPort { $identityPortMembers }
    private sealed class ParticipantIdentityFlow {
        $helloOpcode
        $identityConsts
        internal const uint FixtureContentStamp=0x4E67u;
        // Content database is outside this offline fixture; bind one deterministic ready manifest.
        private static uint LocalContentFingerprint(ParticipantIdentityPort port) { return FixtureContentStamp; }
        private static void NoteContentDeferral(ParticipantIdentityPort port,string role) { throw new InvalidOperationException("unexpected content deferral"); }
        internal static void HandleCatalogThenSeat(EtgMultiplayerPlugin host, byte[] packet, PeerHandle endpoint) {
            var port = new ParticipantIdentityPort(host);
            $catalogGate
            host.AcceptOfflineSeatOutcome(packet,endpoint);
        }
    }
    private byte[] BoundHelloForFixture() {
        byte[] packet=new byte[ContentManifest.HelloSize+CompatCatalogHello.TrailerBytes];
        packet[6]=ParticipantIdentityFlow.ProtocolRevision;
        packet[7]=HelloBoundVisualPages|ParticipantIdentityFlow.HelloRequesterBoundBlankAck;
        Array.Copy(BitConverter.GetBytes(ParticipantIdentityFlow.FixtureContentStamp),0,packet,ContentManifest.HelloFingerprintOffset,4);
        Array.Copy(BitConverter.GetBytes(WireProtocol.CompatibilityRevision),0,packet,ContentManifest.HelloCompatibilityOffset,4);
        CompatCatalogHello.Write(packet,ContentManifest.HelloSize,pickupWireMap.CatalogStamp,pickupWireMap.LayoutStamp^BoundSessionLayoutMask);
        return packet;
    }
    private CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
    private byte[] rejection;
    private PeerHandle rejectionPeer;
    private void SendTo(byte[] packet, PeerHandle from) { rejection = packet; rejectionPeer = from; }
    private void HandleParticipantHello(byte[] packet, PeerHandle from) { ParticipantIdentityFlow.HandleCatalogThenSeat(this,packet,from); }

    // Native effects are observed at their existing call boundary. Game/SDK code is never loaded.
    private string disconnectNativeCalls = "";
    private sealed class GameManager {
        internal static bool HasInstance { get { return true; } }
        internal static readonly GameManager Instance=new GameManager();
        internal readonly OfflinePlayer PrimaryPlayer=new OfflinePlayer();
    }
    private sealed class OfflinePlayer {
        internal Action<string> OnClear;
        internal void ClearInputOverride(string id) { OnClear(id); }
    }
    private void ForceCleanupCheeseWheel(object user,object item) {
        if(user!=null || item!=null) throw new InvalidOperationException("wrong cheese cleanup scope");
        disconnectNativeCalls+="C";
    }
    private void ClearMinigameAuthority(bool native) {
        if(!native) throw new InvalidOperationException("wrong minigame cleanup scope");
        disconnectNativeCalls+="M";
        GameManager.Instance.PrimaryPlayer.OnClear=delegate(string id) {
            if(id!="punchout") throw new InvalidOperationException("wrong input override scope");
            disconnectNativeCalls+="P";
        };
        throw new InvalidOperationException("isolated presentation failure control");
    }
    private void ClearBossCameraLeaseOnDisconnect() { disconnectNativeCalls+="B"; }
    private void ReleaseClientMechCamera() { disconnectNativeCalls+="R"; }
    private bool HasPendingLobbyRemovalForHandle(PeerHandle handle) $removalBody
    private void DispatchHelloFixture(byte type, byte[] data, PeerHandle from) {
$($hello[0].Value)
    }
} }
"@

. (Join-Path $PSScriptRoot '../Session/session_authority_projection.ps1')
$product = Expand-SessionCleanup $product $session
$controls = @(
    @{ name = 'candidate'; expected = 'PASS BUG-11/30/31/32' },
    @{ name = 'skip-ping-cleanup'; before = 'ClearPingSnapshot();'; after = ''; owner = 'ResetCurrentClientForReconnect'; expected = 'FAIL bug11-world-cleanup' },
    @{ name = 'forget-before-close'; before = 'activeTransport.Close(handle, close);'; after = 'hybridHostTransport.ForgetPeer(handle); activeTransport.Close(handle, close);'; expected = 'FAIL bug30-close-uses-original-route' },
    @{ name = 'close-kick'; before = 'if (reason != "removed") CloseHostPeer(handle, reason);'; after = 'CloseHostPeer(handle, reason);'; expected = 'FAIL bug30-kick-route-still-live' },
    @{ name = 'close-before-unbind'; before = 'steamBoundPeerHandle.Clear();'; after = ''; expected = 'FAIL bug31-unbind-close-notify-order' },
    @{ name = 'close-udp'; before = 'if (activeTransportKind != TransportKind.Steam) return;'; after = 'if (activeTransportKind != TransportKind.Steam) { activeTransport.Close(manualPeer, DisconnectReason.Timeout); return; }'; expected = 'FAIL bug31-close-sockets-only' },
    @{ name = 'skip-session-failure'; before = 'steamLobby.NoteSessionFailure("peer-timeout");'; after = ''; expected = 'FAIL bug31-schedules-reconnect' },
    @{ name = 'double-suspend-during-reconnect'; before = '&& steamLobby.Phase != SteamLobbyPhase.Reconnecting)'; after = '|| true)'; expected = 'FAIL bug31-no-double-suspend-during-reconnect' },
    @{ name = 'leak-disconnected-handshake'; before = 'pendingInboundHandshakeAt.Remove(handle);'; after = ''; owner = 'HandleSteamHostPeerDisconnected'; expected = 'FAIL bug32-disconnect-without-business-peer' },
    @{ name = 'ignore-loading-grace'; before = 'if (now < steamTimeoutGraceUntil) return;'; after = ''; expected = 'FAIL bug32-loading-grace' },
    @{ name = 'keep-half-open'; before = 'steamSocketsTransport.Close(handle, DisconnectReason.Timeout);'; after = ''; expected = 'FAIL bug32-rejected-hello-expires-and-forgets-origin' },
    @{ name = 'remove-hello-before-admit'; before = '&& (peers.ContainsKey(from) || HasPendingLobbyRemovalForHandle(from)))'; after = ')'; expected = 'FAIL bug32-rejected-hello-stays-tracked' },
    @{ name = 'skip-forget-origin-on-timeout'; before = 'if (hybridHostTransport != null) hybridHostTransport.ForgetPeer(handle);'; after = ''; expected = 'FAIL bug32-rejected-hello-expires-and-forgets-origin' }
)
$sources = @('EtgMultiplayerTransport.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerHybridTransport.cs',
    'EtgMultiplayerSteamLobby.cs','EtgMultiplayerFoyerLobbyMembershipCore.cs','EtgMultiplayerSessionAdmissionTransitionsCore.cs',
    'EtgMultiplayerClientRecoveryGateCore.cs','EtgMultiplayerSessionAuthorityCore.cs',
    'EtgMultiplayerConnectionStateCore.cs','EtgMultiplayerRosterAnnouncementLedgerCore.cs',
    'EtgMultiplayerLobbyReadinessCore.cs','EtgMultiplayerDifficultyRules.cs','EtgMultiplayerWireSessionAdmissionIdentityCore.cs',
    'EtgMultiplayerCompatCatalogHello.cs','EtgMultiplayerProjectileWire.cs','EtgMultiplayerAuthoredAudioDelivery.cs' | ForEach-Object {
        $leaf=$_
        $hit=@(Get-ChildItem -LiteralPath $source -Recurse -File -Filter $leaf)
        if($hit.Count -ne 1){throw "Expected exactly one reconnect source: $leaf"}
        $hit[0].FullName
    })
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$projectedSyntax=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($product).GetRoot()
if ($projectedSyntax.ContainsDiagnostics) { throw 'Invalid projected H2 C# syntax' }
foreach ($control in $controls) {
    $variant = $product
    if ($control.before) {
        $matches = [regex]::Matches($product, [regex]::Escape($control.before))
        if ($control.owner) {
            $method=@($projectedSyntax.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
                $_.Identifier.ValueText -ceq $control.owner -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
            })
            if ($method.Count -ne 1 -or !$method[0].Body) { throw "Missing mutation owner $($control.owner)" }
            $span=$method[0].Body.Span
            $matches=@($matches | Where-Object { $_.Index -ge $span.Start -and $_.Index + $_.Length -le $span.End })
        }
        if ($matches.Count -ne 1) { throw "Mutation target missing or ambiguous: $($control.name)" }
        $target = $matches[0]
        $variant = $product.Remove($target.Index, $target.Length).Insert($target.Index, $control.after)
    }
    $generated = Join-Path $out "$($control.name).cs"
    [IO.File]::WriteAllText($generated, $variant)
    $exe = Join-Path $out "$($control.name).exe"
    & $compiler -nologo -utf8output -codepage:65001 -langversion:5 -nowarn:0414,0649 -target:exe "-out:$exe" @sources `
        $fixturePath $generated
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $($control.name)" }
    $result = @(& $exe)
    $exitCode = if ($control.before) { 1 } else { 0 }
    if ($LASTEXITCODE -ne $exitCode -or $result.Count -ne 1 -or $result[0] -cne $control.expected) {
        throw "$($control.name): unexpected exit=$LASTEXITCODE result=$result"
    }
    Write-Output "$($control.name): $result"
}
Write-Output "H2 transport: candidate and $($controls.Count - 1) negative controls verified; $out"
exit 0
