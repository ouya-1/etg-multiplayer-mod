#requires -Version 7.3
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test_reconnect_wait.ps1') -B09Projection
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$index = New-PacketDomainIndex
$core = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.IdentityRosterCore'
$holder = Get-TestMember -Index $index -Id 'F:EtgMultiplayer.IdentityAnnouncementAdmission.State.Roster'
$view = Get-TestMember -Index $index -Id "P:$plugin.identityRosterCore"
if ($holder.Node.Modifiers.Text -cnotcontains 'readonly' -or $holder.Node.Modifiers.Text -ccontains 'static' -or
    $view.Node.Modifiers.Text -cnotcontains 'private' -or $view.Node.AccessorList.Accessors.Keyword.ValueText -ccontains 'set') {
    throw 'Expected an instance-owned roster and private read-only access'
}
$commands = 'Reset','Contains','MatchesMask','BeginLease','SetMask','IsCurrent'
foreach ($member in $core.Node.Members) {
    if ($member.Modifiers.Text -ccontains 'static') { throw "Shared roster storage: $member" }
    if ($member.Modifiers.Text -ccontains 'private') { continue }
    if ($member -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
        $member.Identifier.ValueText -cnotin $commands -or $member.ParameterList.ToString() -match '\b(ref|out)\b' -or
        $member.ReturnType.ToString() -cnotin 'void','bool','object') { throw "Roster export: $member" }
}

function Find-Q8Violations($idx) {
    foreach ($tree in $idx.Compilation.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'identityRoster|IdentityRosterCore|\bRoster\b|\\[uU]') { continue }
        foreach ($token in $tree.GetRoot().DescendantTokens()) {
            if ($token.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            if ($tree.FilePath -ceq $core.Path -and $core.Node.Span.Contains($token.Span)) { continue }
            if ($tree.FilePath -ceq $holder.Path -and $holder.Node.Span.Contains($token.Span)) { continue }
            if ($tree.FilePath -ceq $view.Path -and $view.Node.Span.Contains($token.Span)) { continue }
            if ($token.ValueText -cin 'identityRosterMask','identityRosterLease','IdentityRosterCore') {
                "storage:$($token.ValueText)"; continue
            }
            $receiver = $token.Parent
            if ($token.ValueText -ceq 'Roster') {
                if ($receiver -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { continue }
                $model = $idx.Compilation.GetSemanticModel($tree)
                $symbol = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$receiver).Symbol
                if (!$symbol -or $symbol.GetDocumentationCommentId() -cne $holder.Id) { continue }
            } elseif ($token.ValueText -cne 'identityRosterCore') { continue }
            if ($receiver.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
                $receiver.Parent.Name -eq $receiver) { $receiver = $receiver.Parent }
            $access = $receiver.Parent
            if ($access -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or
                $access.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -or
                $access.Name.Identifier.ValueText -cnotin $commands) { "owner:$access" }
        }
    }
}
$bad = New-TestInputIndex -VirtualSource @(@{Path='Q8Negative.cs';Text=@'
namespace EtgMultiplayer {
    class IdentityAnnouncementAdmission {
        class State {
            object Roster;
            object Leak() { return this.Roster; }
        }
    }
}
class Bad {
    void Change() {
        this.identityRoster\u004dask |= 1;
        identityRosterLease = null;
        object leak = identityRosterLease;
        var other = new IdentityRosterCore();
        var alias = identityRosterCore;
        identityRosterCore = alias;
        Share(ref identityRosterCore, out identityRosterCore);
        var callback = identityRosterCore.BeginLease;
        identityRosterCore.Mask = 1;
    }
}
'@})
$controls = @(Find-Q8Violations $bad)
if ($controls.Count -ne 11 -or $controls -cnotcontains 'owner:return this.Roster;') { throw "Missed negative controls: $controls" }
$violations = @(Find-Q8Violations $index)
if ($violations.Count) { throw "Q8 storage or alias violations: $violations" }

$ids = @(
    "T:$plugin.IdentityAnnouncementAccess"
    "T:$plugin.SessionWireBits"
    foreach ($field in ('Magic MaxPeers MsgRoster MsgIdentity ProtocolRevision MaxLobbyCharacterIdentity PacketSize PeerTimeout
        IdentityAnnouncementSize identityAdmission rosterAnnouncements lastRosterEpoch lastRosterRevision remotePlayers
        retiredProjectileOrigins retiredProjectileOrder retiredProjectileWire retiredProjectileEpoch connectionState PluginVersion' -split '\s+')) {
        "F:$plugin.$field"
    }
    foreach ($name in 'identityRosterCore','identityAnnouncements','identityAnnouncementWire','retiredIdentityBindings',
        'identityAnnouncementSequenceCore','rosterRevision') { "P:$plugin.$name" }
    foreach ($method in 'ApplyRoster','BroadcastRoster','ReadParticipantId','ResetIdentityAnnouncements',
        'EnsureIdentityAnnouncementNamespace','HandleIdentityAnnouncement','RemoteIdentityAdmitted','RetireRemoteIdentity') {
        (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $method).Id
    }
)
$validator = Get-B09PacketProjection $index @{ B01='MsgRoster' } -WholeOnly
$projection = New-TestProjection -Index $index -MemberIds $ids -Suffix $validator
$body = @(
    'using System; using System.Net; using System.Collections.Generic; using System.Runtime.InteropServices;'
    'using Access = EtgMultiplayer.EtgMultiplayerPlugin.IdentityAnnouncementAccess;'
    'using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer; namespace EtgMultiplayer {'
    $core.Source
    foreach ($name in 'PeerHandle','LinkState','IdentityAnnouncementCursor','IdentityAnnouncementAdmission',
        'IdentityAnnouncementWire','RosterAnnouncementLedgerCore','EtgMultiplayerConnectionStateCore') {
        (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$name").Source
    }
    'static class EnvelopeCodec {'
    (Get-TestMember -Index $index -Id 'M:EtgMultiplayer.EnvelopeCodec.ReadGuid(System.Byte[],System.Int32)').Source
    '} static class WireProtocol {'
    foreach ($name in 'Revision','CompatibilityRevision','BasePacketSize','MaxPeers','Magic') {
        (Get-TestMember -Index $index -Id "F:EtgMultiplayer.WireProtocol.$name").Source
    }
    '} static class ParticipantIdentityFlow {'
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.ParticipantIdentityFlow.ProtocolRevision').Source
    (Get-TestMember -Index $index -Id 'M:EtgMultiplayer.ParticipantIdentityFlow.ReadParticipantId(System.Byte[],System.Int32)').Source
    '} static class AuthoredAudioDeliverySender {'
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.AuthoredAudioDeliverySender.Capacity').Source
    '} static class ProjectileWire {'
    (Get-TestMember -Index $index -TypeName EtgMultiplayer.ProjectileWire -Kind Method -Name WriteUInt16).Source
    '} public partial class EtgMultiplayerPlugin {'
    $projection.Code
@'
    internal sealed class Peer {
        internal PeerHandle handle;
        internal int assignedSlot;
        internal byte claimedSlot, charIdentity;
        internal uint originBinding;
        internal Guid participantId, incarnationId;
        internal bool transportRecoveryPending, contentVerified, recoveryRequired, hasIdentity;
        internal float lastRx;
    }
    readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
    PeerHandle manualPeer = new PeerHandle { id = 7 };
    bool IsClient = true, sessionStarted = true, hosting;
    byte mySlot = 3;
    uint sessionEpoch = 44, localOriginBinding = 9;
    Guid wireSessionId = Guid.NewGuid();
    readonly WaitProbe reconnectWait = new WaitProbe();
    Action onRemove;
    int removes;
    static int checks;
    static void Check(bool ok, string label) {
        checks++;
        if (!ok) throw new InvalidOperationException(label);
    }
    sealed class WaitProbe {
        internal byte Slot;
        internal int calls;
        internal Action onAccept;
        internal void Accept(EtgMultiplayerPlugin p, byte[] packet) {
            calls++;
            Check(p.rosterAnnouncements.HasReceivedRoster && p.lastRosterEpoch == p.sessionEpoch &&
                p.lastRosterRevision == BitConverter.ToUInt32(packet, 8) &&
                p.identityRosterCore.MatchesMask(packet[6]) && !p.identityRosterCore.IsCurrent(null),
                "revision, mask and lease must commit before Accept");
            Action callback = onAccept;
            onAccept = null;
            if (callback != null) callback();
        }
    }
    void RemoveRemotePlayer(int slot) {
        removes++;
        Peer old;
        remotePlayers.TryGetValue(slot, out old);
        remotePlayers.Remove(slot);
        RetireRemoteIdentity(slot, old);
        Action callback = onRemove;
        onRemove = null;
        if (callback != null) callback();
    }
    void ResetLobbyReadiness() { throw new InvalidOperationException("host only"); }
    void RetireActiveItemAnswersForRebind(int slot, Guid id) { throw new InvalidOperationException("host only"); }
    byte[] BuildIdentityPacket(int slot, byte character, Guid id) { throw new InvalidOperationException("unexpected forwarding"); }
    void SendTo(byte[] packet, PeerHandle to) { throw new InvalidOperationException("unexpected send"); }
    void ClearActiveItemSlotReceipts(int slot) {}
    void LogBoth(string message) {}
    static void Word(byte[] p, int at, uint value) { BitConverter.GetBytes(value).CopyTo(p, at); }
    byte[] Roster(uint revision, byte mask) {
        byte[] p = new byte[40];
        Word(p, 0, Magic); p[4] = 7; p[6] = mask; p[7] = 255;
        Word(p, 8, revision); Word(p, 12, sessionEpoch);
        wireSessionId.ToByteArray().CopyTo(p, 24);
        return p;
    }
    byte[] Announce(uint revision, uint binding) {
        byte[] p = new byte[56];
        Word(p, 0, Magic); p[4] = 6; p[5] = 1; p[6] = 2; p[7] = 255;
        Guid.NewGuid().ToByteArray().CopyTo(p, 8); Word(p, 24, binding);
        wireSessionId.ToByteArray().CopyTo(p, 28);
        Word(p, 44, sessionEpoch); Word(p, 48, 1); Word(p, 52, revision);
        return p;
    }
    byte[] sent;
    int hostFloorCounter = 257;
    struct Vector3 { internal static Vector3 zero; }
    float EffectivePeerTimeout(Peer peer) { return PeerTimeout; }
    byte[] BuildPacket(byte message, byte slot, Vector3 pos, byte mask) {
        byte[] packet = new byte[PacketSize];
        Word(packet, 0, Magic); packet[4] = message; packet[5] = slot; packet[6] = mask;
        return packet;
    }
    void BroadcastPacket(byte[] packet) { sent = packet; }
    void Exercise() {
        Check(ProtocolRevision == 255 && WireProtocol.CompatibilityRevision == 415 &&
            PluginVersion == "0.415.0" && MsgRoster == 7 && MsgIdentity == 6 &&
            PacketSize + 16 == 40 && IdentityAnnouncementSize == 56, "wire layout");
        BroadcastRoster();
        Check(sent == null, "client cannot publish");
        var host = new EtgMultiplayerPlugin { IsClient = false, hosting = true, wireSessionId = wireSessionId };
        host.peers[manualPeer] = new Peer { assignedSlot = 1 };
        host.peers[new PeerHandle { id = 8 }] = new Peer { assignedSlot = 2, lastRx = PeerTimeout };
        host.reconnectWait.Slot = 2;
        host.BroadcastRoster();
        Check(host.sent.Length == 40 && host.sent[4] == 7 && host.sent[6] == 3 && host.sent[7] == 255 &&
            BitConverter.ToUInt32(host.sent,8) == 1 && BitConverter.ToUInt32(host.sent,12) == sessionEpoch &&
            host.sent[16] == 2 && BitConverter.ToUInt16(host.sent,22) == 257 && ReadParticipantId(host.sent,24) == wireSessionId,
            "broadcast active seats, revision, wait slot, floor and wire");
        peers[manualPeer] = new Peer { handle = manualPeer };
        IdentityRosterCore core = identityRosterCore;
        Check(core.MatchesMask(0) && core.IsCurrent(null), "fresh state");
        core.SetMask(5);
        Check(core.Contains(0) && !core.Contains(1) && core.Contains(2) && !core.Contains(3), "slot bits");
        object a = core.BeginLease(), b = core.BeginLease();
        Check(a != null && b != null && !ReferenceEquals(a,b) && !core.IsCurrent(a) && core.IsCurrent(b) &&
            core.MatchesMask(5) && host.identityRosterCore.MatchesMask(0) && host.identityRosterCore.IsCurrent(null), "fresh isolated lease");
        byte[] first = Roster(10,15);
        ApplyRoster(first);
        Check(reconnectWait.calls == 1 && remotePlayers.Count == 3 && !remotePlayers.ContainsKey(3),
            "accepted roster without own slot");
        object previous = core.BeginLease();
        ApplyRoster(Roster(10,9));
        ApplyRoster(Roster(9,9));
        byte[] wrongWire = Roster(11,9); Guid.NewGuid().ToByteArray().CopyTo(wrongWire,24);
        ApplyRoster(wrongWire);
        byte[] wrongEpoch = Roster(11,9); wrongEpoch[12]++;
        ApplyRoster(wrongEpoch);
        ApplyRoster(Roster(11,14));
        byte[] shortRoster = Roster(11,9); Array.Resize(ref shortRoster,39);
        ApplyRoster(shortRoster);
        Peer rosterHost = peers[manualPeer]; peers.Remove(manualPeer);
        ApplyRoster(Roster(11,9));
        peers[manualPeer] = rosterHost;
        Check(reconnectWait.calls == 1 && core.IsCurrent(previous) && core.MatchesMask(15) &&
            lastRosterRevision == 10 && removes == 0, "same revision mask mismatch, stale or invalid roster mutated state");
        ApplyRoster(first);
        Check(reconnectWait.calls == 2 && !core.IsCurrent(previous) && !core.IsCurrent(null), "repeat renews lease");
        byte[] reduced = Roster(11,9);
        reconnectWait.onAccept = delegate { ApplyRoster(reduced); };
        ApplyRoster(reduced);
        Check(reconnectWait.calls == 4 && removes == 2 && remotePlayers.Count == 1, "nested replay: outer lease survived Accept");
        ApplyRoster(Roster(12,15));
        Peer second = remotePlayers[2];
        onRemove = delegate { ApplyRoster(Roster(14,15)); };
        ApplyRoster(Roster(13,9));
        Check(removes == 3 && lastRosterRevision == 14 && core.MatchesMask(15) &&
            ReferenceEquals(second, remotePlayers[2]), "stale loop continued after removal reentry");

        byte[] identity = Announce(14,40);
        HandleIdentityAnnouncement(identity,manualPeer);
        IdentityAnnouncementCursor cursor = identityAnnouncements[1];
        Check(cursor != null && RemoteIdentityAdmitted(1,40,cursor.player), "current binding admitted");
        peers[manualPeer] = new Peer { handle = manualPeer };
        Check(!RemoteIdentityAdmitted(1,40,cursor.player), "replacement transport cannot inherit the old cursor");
        peers[manualPeer] = rosterHost;
        peers[manualPeer].lastRx = 3f;
        HandleIdentityAnnouncement(identity,manualPeer);
        HandleIdentityAnnouncement(Announce(13,41),manualPeer);
        HandleIdentityAnnouncement(new byte[55],manualPeer);
        byte[] staleIdentity = Announce(14,41); staleIdentity[44]++;
        HandleIdentityAnnouncement(staleIdentity,manualPeer);
        byte[] foreign = Announce(14,41); Guid.NewGuid().ToByteArray().CopyTo(foreign,28);
        HandleIdentityAnnouncement(foreign,manualPeer);
        Check(identityAnnouncements[1] == cursor && peers[manualPeer].lastRx == 3f && removes == 3,
            "duplicate sequence, stale revision or epoch, foreign wire and short packet");
        core.SetMask(13);
        HandleIdentityAnnouncement(Announce(14,41),manualPeer);
        Check(identityAnnouncements[1] == cursor && !RemoteIdentityAdmitted(1,40,cursor.player) && removes == 3,
            "masked context rejects a new binding and the original player");
        core.SetMask(15);
        Check(RemoteIdentityAdmitted(1,40,cursor.player), "unchanged cursor re-enabled");
        ApplyRoster(Roster(15,13));
        Check(!RemoteIdentityAdmitted(1,40,cursor.player) && retiredIdentityBindings[1] == 40 &&
            retiredProjectileOrigins.Contains((1UL << 32) | 40), "removed seat retires cursor");
        ApplyRoster(Roster(16,15));
        HandleIdentityAnnouncement(Announce(16,40),manualPeer);
        Check(identityAnnouncements[1] == cursor && !remotePlayers[1].hasIdentity, "retired binding cannot rejoin");
        HandleIdentityAnnouncement(Announce(16,41),manualPeer);
        cursor = identityAnnouncements[1];
        Check(cursor != null && RemoteIdentityAdmitted(1,41,cursor.player), "fresh binding re-admitted");

        for (int i = 0; i < 8; i++) identityAnnouncementSequenceCore.AdvanceForPacket();
        object live = core.BeginLease();
        Guid wire = wireSessionId;
        wireSessionId = Guid.Empty;
        Check(!EnsureIdentityAnnouncementNamespace() && core.IsCurrent(live) && core.MatchesMask(15) && rosterAnnouncements.HasReceivedRoster,
            "empty wire cannot erase state");
        wireSessionId = wire;
        Check(EnsureIdentityAnnouncementNamespace() && core.IsCurrent(live) && RemoteIdentityAdmitted(1,41,cursor.player) &&
            identityAnnouncementSequenceCore.AdvanceForPacket() == 9, "same wire cannot erase state");
        wireSessionId = Guid.NewGuid();
        Check(EnsureIdentityAnnouncementNamespace() && !core.IsCurrent(live) && core.IsCurrent(null) &&
            core.MatchesMask(0) && !rosterAnnouncements.HasReceivedRoster && !RemoteIdentityAdmitted(1,41,cursor.player) &&
            retiredIdentityBindings[1] == 0 && identityAnnouncements[1] == null && identityAnnouncementSequenceCore.AdvanceForPacket() == 1,
            "wire switch clears namespace and rejects old cursor");
        ApplyRoster(Roster(1,15));
        Check(lastRosterRevision == 1 && !RemoteIdentityAdmitted(1,41,cursor.player), "new wire accepts lower revision, not old cursor");
        ResetIdentityAnnouncements();
        Check(identityAnnouncementWire == Guid.Empty && !rosterAnnouncements.HasReceivedRoster && core.MatchesMask(0) &&
            core.IsCurrent(null) && retiredProjectileOrigins.Count == 0 && retiredProjectileOrder.Count == 0, "full reset");
    }
    public static int Run() { new EtgMultiplayerPlugin().Exercise(); return checks; }
} }
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $body -CompilerOptions ($projection.CompilerOptions + '/nowarn:0649,0414')
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"Q8 PASS C#5 sources=$($index.Sources.Count) controls=$($controls.Count) runtimeChecks=$count wire=255 compat=415 roster=40 identity=56"
