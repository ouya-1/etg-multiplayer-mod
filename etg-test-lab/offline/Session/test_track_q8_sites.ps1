#requires -Version 7.3
# Q8 / #2580: syntax + symbols across src, then real roster/identity methods in memory.
# Wait and remote teardown are callback seams, not Unity or transport tests.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test_reconnect_wait.ps1') -B09Projection
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$rosterType = 'EtgMultiplayer.IdentityRosterCore'
$legacy = 'identityRosterMask','identityRosterLease'
$reference = New-PacketDomainIndex -Baseline e1154440
$index = New-PacketDomainIndex

function Direct-Fields($idx) {
    $owner = $idx.Compilation.GetTypeByMetadataName($plugin)
    $lookup = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@())
    foreach ($m in $lookup.Invoke($owner,[object[]]@())) {
        # Symbols are per variable, not per declaration. GetMembers does not enter nested types.
        if ($m.Kind.ToString() -eq 'Field' -and !$m.IsStatic -and !$m.IsImplicitlyDeclared) { $m }
    }
}
$old = @(Direct-Fields $reference)
$live = @(Direct-Fields $index)
if ($old.Count -ne 3511) { throw "Unexpected e1154440 field count: $($old.Count)" }
$delta = 0
foreach ($row in @(@('IdentityAnnouncements',6,5),@('Session',20,20),@('IdentityRosterCore',0,0))) {
    $leaf = "EtgMultiplayer$($row[0]).cs"
    $prior = @($old | Where-Object { $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -ceq "e1154440:src/Session/$leaf" })
    $path = Join-Path $root "src/Session/$leaf"
    $now = @($live | Where-Object { $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -ceq $path })
    # Keep the isolated Q8 counts and ordered inventory; then apply the separate
    # Phase 2 owner changes before comparing against every live direct field.
    $q8 = @($prior | ForEach-Object Name | Where-Object { $_ -cnotin $legacy })
    if ($row[0] -eq 'IdentityAnnouncements') { $q8 += 'identityRosterCore' }
    $expected = @(foreach ($name in $q8) {
        switch -CaseSensitive ($name) {
            'identityAnnouncementSequence' { 'identityAnnouncementSequenceCore' }
            'sessionFullRejections' { 'rosterAnnouncements' }
            'followingHostLoad' { 'sessionAdmission' }
            { $_ -cin 'peerAnnounceTimer','identityAnnounceTimer','rosterRevision','hasRosterRevision' } { }
            default { $name }
        }
    })
    if ($prior.Count -ne $row[1] -or $q8.Count -ne $row[2] -or
        $now.Count -ne $(if ($row[0] -eq 'Session') { 16 } else { $row[2] }) -or
        ($expected -join ',') -cne ($now.Name -join ',')) { throw "Q8 direct fields: $leaf $($prior.Count)->$($q8.Count)->$($now.Count)" }
    $delta += $q8.Count - $prior.Count
}

# Each name missing from the direct inventory must still have its typed storage,
# initializer and visibility in the particular Phase 2 owner, not simply disappear.
foreach ($move in @(
    @('identityAnnouncementSequence',"$plugin.IdentityAnnouncementSequenceCore",'lastIdentityAnnouncementSequence'),
    @('sessionFullRejections','EtgMultiplayer.RosterAnnouncementLedgerCore','sessionFullRejections'),
    @('peerAnnounceTimer','EtgMultiplayer.RosterAnnouncementLedgerCore','peerAnnounceTimer'),
    @('rosterRevision','EtgMultiplayer.RosterAnnouncementLedgerCore','rosterRevision'),
    @('hasRosterRevision','EtgMultiplayer.RosterAnnouncementLedgerCore','hasRosterRevision'),
    @('identityAnnounceTimer',"$plugin.HeartbeatIdentityAnnouncementCore",'identityAnnounceTimer'),
    @('followingHostLoad','EtgMultiplayer.SessionAdmissionTransitionsCore','followingHostLoad')
)) {
    $from = Get-TestMember -Index $reference -Id "F:$plugin.$($move[0])"
    $to = Get-TestMember -Index $index -Id "F:$($move[1]).$($move[2])"
    if ($to.Node.ToString() -cne $from.Node.ToString().Replace($move[0],$move[2])) { throw "Changed Phase 2 storage: $($move[0])" }
}

$core = Get-TestMember -Index $index -Id "T:$rosterType"
$holder = Get-TestMember -Index $index -Id "F:$plugin.identityRosterCore"
if ($core.Path -cne (Join-Path $root 'src/Session/EtgMultiplayerIdentityRosterCore.cs') -or
    $core.Node.Modifiers.ToString() -cne 'internal sealed' -or $core.Node.BaseList -or
    $core.Node.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
    $core.Node.Members.Count -ne 8 -or
    $holder.Path -cne (Join-Path $root 'src/Session/EtgMultiplayerIdentityAnnouncements.cs') -or
    $holder.Source -cne 'private readonly IdentityRosterCore identityRosterCore = new IdentityRosterCore();' -or
    @($live | Where-Object { $_.Type.ToString() -ceq $rosterType }).Count -ne 1) {
    throw 'Expected a single readonly holder and namespace-level internal sealed Core'
}
foreach ($field in $legacy) {
    $f = Get-TestMember -Index $index -Id "F:$rosterType.$field"
    if ($f.Node.Modifiers.ToString() -cne 'private' -or $f.Node.Declaration.Variables.Count -ne 1) {
        throw "Storage escaped: $field"
    }
}
$api = @{
    'Reset' = 'void'; 'Contains(System.Int32)' = 'bool'; 'MatchesMask(System.Byte)' = 'bool'
    'BeginLease' = 'object'; 'SetMask(System.Byte)' = 'void'; 'IsCurrent(System.Object)' = 'bool'
}
foreach ($name in $api.Keys) {
    $m = Get-TestMember -Index $index -Id "M:$rosterType.$name"
    if ($m.Node.Modifiers.ToString() -cne 'internal' -or $m.Node.ReturnType.ToString() -cne $api[$name]) {
        throw "Bad Core API: $name"
    }
}
$current = Get-TestMember -Index $index -Id "M:$rosterType.IsCurrent(System.Object)"
if (($current.Node.Body.DescendantTokens().Text -join '') -cne '{returnobject.ReferenceEquals(identityRosterLease,lease);}') {
    throw 'Lease identity must use ReferenceEquals'
}

# No external reads/writes, ref/out, second owners, method groups, or mutable exports.
# Token.ValueText catches escaped identifiers without mistaking comments for code.
function Find-Q8Violations($idx) {
    foreach ($tree in $idx.Compilation.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'identityRoster|IdentityRosterCore|\\[uU]') { continue }
        foreach ($t in $tree.GetRoot().DescendantTokens()) {
            if ($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            if ($tree.FilePath -ceq $core.Path -and $core.Node.Span.Contains($t.Span)) { continue }
            if ($tree.FilePath -ceq $holder.Path -and $holder.Node.Span.Contains($t.Span)) { continue }
            if ($t.ValueText -cin $legacy -or $t.ValueText -ceq 'IdentityRosterCore') { "storage:$($t.ValueText)"; continue }
            if ($t.ValueText -cne 'identityRosterCore') { continue }
            $access = $t.Parent.Parent
            if ($access -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -or
                $access.Expression -ne $t.Parent -or
                $access.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -or
                $access.Name.ToString() -cnotin 'Reset','Contains','MatchesMask','BeginLease','SetMask','IsCurrent') {
                "owner:$($access.ToString())"
            }
        }
    }
}
$bad = New-TestInputIndex -VirtualSource @(@{Path='Q8Negative.cs';Text=@'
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
if ($controls.Count -ne 10) { throw "Missed negative controls: $controls" }
$violations = @(Find-Q8Violations $index)
if ($violations.Count) { throw "Q8 storage or alias violations: $violations" }

# Preserve validation and order, including the revision commit before Accept and the lease
# check inside the loop. Compare only the affected routes, not concurrent workers' files.
foreach ($method in 'ApplyRoster','BroadcastRoster','ResetIdentityAnnouncements','EnsureIdentityAnnouncementNamespace',
    'IdentityAnnouncementContextCurrent','IsCompleteIdentityPacket','AcceptIdentityAnnouncement','IdentityAnnouncementCurrent') {
    $original = Get-TestMember -Index $reference -TypeName $plugin -Kind Method -Name $method
    $actual = Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $method
    $want = $original.Node.DescendantTokens().Text -join ''
    $want = $want.Replace('identityRosterMask=0;identityRosterLease=null;','identityRosterCore.Reset();').
        Replace('(identityRosterMask&(1<<cursor.slot))!=0','identityRosterCore.Contains(cursor.slot)').
        Replace('packet[6]!=identityRosterMask','!identityRosterCore.MatchesMask(packet[6])').
        Replace('objectlease=newobject();identityRosterLease=lease;','objectlease=identityRosterCore.BeginLease();').
        Replace('identityRosterMask=packet[6];','identityRosterCore.SetMask(packet[6]);').
        Replace('object.ReferenceEquals(identityRosterLease,lease)','identityRosterCore.IsCurrent(lease)').
        Replace('identityAnnouncementSequence=0;','identityAnnouncementSequenceCore.Reset();').
        Replace('hasRosterRevision=true;','rosterAnnouncements.AcceptRoster();').
        Replace('hasRosterRevision=false;','rosterAnnouncements.InvalidateReceivedRoster();').
        Replace('hasRosterRevision','rosterAnnouncements.HasReceivedRoster')
    if ($want -cne ($actual.Node.DescendantTokens().Text -join '')) { throw "Unexpected route change: $method" }
}

$ids = @(
    "T:$plugin.IdentityAnnouncementCursor"
    "T:$plugin.IdentityAnnouncementSequenceCore"
    foreach ($field in ('Magic MaxPeers MsgRoster MsgIdentity ProtocolRevision MaxLobbyCharacterIdentity PacketSize ' +
        'IdentityAnnouncementSize identityRosterCore identityAnnouncements identityAnnouncementWire retiredIdentityBindings ' +
        'identityAnnouncementSequenceCore rosterAnnouncements lastRosterEpoch lastRosterRevision remotePlayers connectionState PluginVersion').Split(' ')) {
        "F:$plugin.$field"
    }
    foreach ($method in 'ApplyRoster','ReadParticipantId','ResetIdentityAnnouncements','EnsureIdentityAnnouncementNamespace',
        'IdentityAnnouncementContextCurrent','IdentityAnnouncementCurrent','IdentityAnnouncementNewer','IsCompleteIdentityPacket',
        'AcceptIdentityAnnouncement','RemoteIdentityAdmitted','RetireRemoteIdentity') {
        (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $method).Id
    }
)
$validator = Get-B09PacketProjection $index @{ B01='MsgRoster' } -WholeOnly
$projection = New-TestProjection -Index $index -MemberIds $ids -Suffix $validator
$body = @(
    'using System; using System.Net; using System.Collections.Generic; namespace EtgMultiplayer {'
    $core.Source
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.PeerHandle').Source
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.LinkState').Source
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.RosterAnnouncementLedgerCore').Source
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EtgMultiplayerConnectionStateCore').Source
    'static class EnvelopeCodec {'
    (Get-TestMember -Index $index -Id 'M:EtgMultiplayer.EnvelopeCodec.ReadGuid(System.Byte[],System.Int32)').Source
    '} static class WireProtocol {'
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.WireProtocol.Revision').Source
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.WireProtocol.CompatibilityRevision').Source
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.WireProtocol.BasePacketSize').Source
    '} public partial class EtgMultiplayerPlugin {'
    $projection.Code
@'
    sealed class Peer {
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
    void Exercise() {
        Check(ProtocolRevision == 255 && WireProtocol.CompatibilityRevision == 410 &&
            PluginVersion == "0.410.0" && MsgRoster == 7 && MsgIdentity == 6 &&
            PacketSize + 16 == 40 && IdentityAnnouncementSize == 56, "wire layout");
        peers[manualPeer] = new Peer { handle = manualPeer };
        IdentityRosterCore core = identityRosterCore;
        Check(core.MatchesMask(0) && core.IsCurrent(null), "fresh state");
        core.SetMask(5);
        Check(core.Contains(0) && !core.Contains(1) && core.Contains(2) && !core.Contains(3), "slot bits");
        object a = core.BeginLease(), b = core.BeginLease();
        Check(a != null && b != null && !ReferenceEquals(a,b) &&
            !core.IsCurrent(a) && core.IsCurrent(b) && core.MatchesMask(5), "fresh identity");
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
        ApplyRoster(new byte[39]);
        Check(reconnectWait.calls == 1 && core.IsCurrent(previous) && core.MatchesMask(15) &&
            lastRosterRevision == 10 && removes == 0, "same revision mask mismatch, stale or invalid roster mutated state");
        ApplyRoster(first);
        Check(reconnectWait.calls == 2 && !core.IsCurrent(previous) && !core.IsCurrent(null), "repeat renews lease");

        // An exact replay from Accept should run only the nested removal loop.
        byte[] reduced = Roster(11,9);
        reconnectWait.onAccept = delegate { ApplyRoster(reduced); };
        ApplyRoster(reduced);
        Check(reconnectWait.calls == 4 && removes == 2 && remotePlayers.Count == 1, "nested replay: outer lease survived Accept");
        // Reentry in the first removal must preserve the second player from the newer roster.
        ApplyRoster(Roster(12,15));
        Peer second = remotePlayers[2];
        onRemove = delegate { ApplyRoster(Roster(14,15)); };
        ApplyRoster(Roster(13,9));
        Check(removes == 3 && lastRosterRevision == 14 && core.MatchesMask(15) &&
            ReferenceEquals(second, remotePlayers[2]), "stale loop continued after removal reentry");

        byte[] identity = Announce(14,40);
        IdentityAnnouncementCursor cursor = AcceptIdentityAnnouncement(identity,manualPeer);
        Check(cursor != null && RemoteIdentityAdmitted(1,40,cursor.player), "current binding admitted");
        Check(AcceptIdentityAnnouncement(identity,manualPeer) == null &&
            AcceptIdentityAnnouncement(Announce(13,41),manualPeer) == null, "duplicate sequence and stale revision");
        core.SetMask(13);
        Check(!IdentityAnnouncementContextCurrent(cursor) && !IdentityAnnouncementCurrent(cursor),
            "masked cursor rejected even with its original player and binding");
        core.SetMask(15);
        Check(IdentityAnnouncementCurrent(cursor), "unchanged cursor re-enabled");
        ApplyRoster(Roster(15,13));
        Check(!IdentityAnnouncementCurrent(cursor) && !RemoteIdentityAdmitted(1,40,cursor.player) &&
            retiredIdentityBindings[1] == 40, "removed seat retires cursor");
        ApplyRoster(Roster(16,15));
        Check(AcceptIdentityAnnouncement(Announce(16,40),manualPeer) == null, "retired binding cannot rejoin");
        cursor = AcceptIdentityAnnouncement(Announce(16,41),manualPeer);
        Check(cursor != null && IdentityAnnouncementCurrent(cursor), "fresh binding re-admitted");

        for (int i = 0; i < 8; i++) identityAnnouncementSequenceCore.AdvanceForPacket();
        object live = core.BeginLease();
        Guid wire = wireSessionId;
        wireSessionId = Guid.Empty;
        Check(!EnsureIdentityAnnouncementNamespace() && core.IsCurrent(live) && core.MatchesMask(15) && rosterAnnouncements.HasReceivedRoster,
            "empty wire cannot erase state");
        wireSessionId = wire;
        Check(EnsureIdentityAnnouncementNamespace() && core.IsCurrent(live) && IdentityAnnouncementCurrent(cursor) &&
            ObservedIdentitySequence() == 8, "same wire cannot erase state");
        wireSessionId = Guid.NewGuid();
        Check(EnsureIdentityAnnouncementNamespace() && !core.IsCurrent(live) && core.IsCurrent(null) &&
            core.MatchesMask(0) && !rosterAnnouncements.HasReceivedRoster && !IdentityAnnouncementCurrent(cursor) &&
            retiredIdentityBindings[1] == 0 && identityAnnouncements[1] == null && ObservedIdentitySequence() == 0,
            "wire switch clears namespace and rejects old cursor");
        ApplyRoster(Roster(1,15));
        Check(lastRosterRevision == 1 && !IdentityAnnouncementCurrent(cursor), "new wire accepts lower revision, not old cursor");
        ResetIdentityAnnouncements();
        Check(identityAnnouncementWire == Guid.Empty && !rosterAnnouncements.HasReceivedRoster && core.MatchesMask(0) &&
            core.IsCurrent(null), "full reset");
    }
    // A passive test-only read leaves the sequence untouched across namespace operations.
    uint ObservedIdentitySequence() {
        return (uint)typeof(IdentityAnnouncementSequenceCore).GetField("lastIdentityAnnouncementSequence",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(identityAnnouncementSequenceCore);
    }
    public static int Run() { new EtgMultiplayerPlugin().Exercise(); return checks; }
} }
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $body -CompilerOptions ($projection.CompilerOptions + '/nowarn:0649,0414')
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"Q8 PASS C#5 sources=$($index.Sources.Count) Q8Fields=6->5,20->20,0->0 Phase2Session=16 delta=$delta isolated=$($old.Count)->$($old.Count+$delta) live=$($live.Count) externalWrites=0 controls=$($controls.Count) runtimeChecks=$count wire=255 compat=410 roster=40 identity=56"
