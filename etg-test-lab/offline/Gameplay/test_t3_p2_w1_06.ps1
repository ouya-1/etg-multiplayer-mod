#requires -Version 7.0
# #2635: check storage across src, then run the real receiver, both draw paths up
# to sprite selection, and teardown in memory. No renderer, transport or files.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$state = 'EtgMultiplayer.EtgMultiplayerWeaponsState'
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$targets = 'descriptorCollectionUnresolved','descriptorHashMismatch','descriptorLastRefusal'
$commands = 'RefuseReceivedHash','RefuseReceivedCollection','RefusePrimaryDrawHash',
    'RefusePrimaryDrawCollection','RefuseSecondaryDrawHash'

function Member([string]$id) { Get-TestMember -Index $index -Id $id }
$core = Member "T:$state.DescriptorRefusalCore"
$holder = Member "F:$state.descriptorRefusals"
$report = Get-TestMember -Index $index -TypeName 'EtgMultiplayer.RemoteWeaponVisualRuntime' -Kind Method -Name 'DescribeRemoteGuns'
if ($core.Node.Modifiers.ToString() -cne 'private sealed' -or
    $holder.Node.Modifiers.ToString() -cne 'private readonly' -or
    $holder.Node.Declaration.Variables[0].Initializer.Value.ToString() -cne 'new DescriptorRefusalCore()') {
    throw 'Expected a private per-instance owner'
}
foreach ($name in $targets) {
    $field = Member "F:$state.DescriptorRefusalCore.$name"
    $view = Member "P:$state.$name"
    if ($field.Node.Modifiers.ToString() -cne 'private' -or
        $view.Node.AccessorList.Accessors.Count -ne 1 -or
        $view.Node.AccessorList.Accessors[0].Keyword.ValueText -cne 'get') { throw "Mutable view: $name" }
}
foreach ($m in $core.Node.Members) {
    if ($m.Modifiers.Text -ccontains 'static') { throw "Static member: $m" }
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
        foreach ($f in $m.Declaration.Variables) {
            if ($f.Identifier.ValueText -cnotin $targets) { throw "Unexpected storage: $f" }
        }
    } elseif ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
        if ($m.Type.ToString() -cnotin 'long','EtgMultiplayerPlugin.DescriptorRefusal' -or
            $m.AccessorList.Accessors.Count -ne 1 -or $m.AccessorList.Accessors[0].Keyword.Text -cne 'get') {
            throw "Non-value view: $m"
        }
    } elseif ($m -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
              $m.ReturnType.ToString() -cne 'void') { throw "Unexpected core API: $m" }
}

# Allow only the three value reads in the diagnostic concatenation. This also
# rejects assignments to snapshot members, compound writes and ref/out aliases.
function Find-Leaks($tree) {
    if ($tree.ToString() -cnotmatch 'descriptor(CollectionUnresolved|HashMismatch|LastRefusal)|\\[uU]') { return }
    foreach ($t in $tree.GetRoot().DescendantTokens()) {
        if ($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken -or
            $t.ValueText -cnotin $targets) { continue }
        if ($tree.FilePath -ceq $core.Path -and $core.Node.Span.Contains($t.Span)) { continue }
        if ($t.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and
            $t.Parent.Parent -eq $core.Node.Parent) { continue }
        if ($tree.FilePath -ceq $report.Path -and $report.Node.Span.Contains($t.Span)) {
            $access = $t.Parent.Parent
            if ($access.Expression.ToString() -ceq 'weaponsState') {
                if ($t.ValueText -ceq 'descriptorLastRefusal' -and $access.Parent.Name.Identifier.ValueText -ceq 'ToString') {
                    $access = $access.Parent.Parent
                }
                if ($access.Parent.RawKind -eq [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::AddExpression) { continue }
            }
        }
        "$($tree.FilePath):$($t.GetLocation().GetLineSpan().StartLinePosition.Line + 1) $($t.ValueText)"
    }
}
$leaks = @(foreach ($tree in $index.Compilation.SyntaxTrees) { Find-Leaks $tree })
if ($leaks.Count) { throw "External access: $leaks" }
if ($core.Node.DescendantTokens().ValueText -cmatch '^(ref|out)$') { throw 'Core alias escape' }
$negative = @('s.descriptorHashMismatch++;','s.descriptorCollectionUnresolved += 1;',
    's.descriptorLastRefusal = default(Snapshot);','s.descriptorLastRefusal.gun = 5;',
    'Copy(ref s.descriptorHashMismatch);','Copy(out s.descriptorCollectionUnresolved);',
    's.\u0064escriptorHashMismatch = 0;')
foreach ($change in $negative) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        "class Probe { void Change(State s) { $change } }", $core.Node.SyntaxTree.Options)
    if (@($tree.GetDiagnostics()).Count -or @(Find-Leaks $tree).Count -ne 1) { throw "Missed mutation: $change" }
}

# Unity's GameObject is not a metadata input. Pick unique methods on the same
# partial as DescribeRemoteGuns; stop just before sprite selection in each hand.
function Draw-Method([string]$name) {
    $methods = @($report.Node.Parent.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($methods.Count -ne 1) { throw "Expected one $name" }
    $m = $methods[0]
    $body = $m.ToString()
    if ($name -in 'UpdateRemotePrimaryGunVisual','UpdateRemoteSecondaryGunVisual') {
        $end = @($m.Body.Statements | Where-Object { $_.Condition -and $_.Condition.DescendantTokens().ValueText -ccontains 'GunSpriteDrawable' })
        if ($end.Count -ne 1) { throw "Missing sprite boundary: $name" }
        $body = $body.Substring(0, $end[0].SpanStart - $m.SpanStart) + '}'
    }
    $body
}
$wireType = 'EtgMultiplayer.WeaponDescriptorFlow'
function Wire-Method([string]$name) {
    (Get-TestMember -Index $index -TypeName $wireType -Kind Method -Name $name).Source
}
function Port-Members([string]$type, [string[]]$ids) {
    $port = (Member "T:$plugin.$type").Node
    foreach ($id in $ids) {
        $hit = @($port.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $_.Declaration.Variables.Identifier.ValueText -ccontains $id
            } else { $_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $id }
        })
        if ($hit.Count -ne 1) { throw "Expected one $type.$id" }
        $hit[0].ToString()
    }
}
$visualPort = Port-Members 'RemoteWeaponVisualPort' @(
    'owner','RemoteWeaponVisualPort','ChargePhase','State','Presentation','DescriptorFor','EnvelopeReady',
    'RequestDescriptor','ConsumeOperation','LogRemoteGun','InvalidatePublication')
$descriptorPort = Port-Members 'WeaponDescriptorPort' @(
    'owner','WeaponDescriptorPort','HandOffsetScale','Magic','MsgWeaponDescriptor','WireSession','Epoch','Ready','Broadcast',
    'FromWireGunId','OriginCurrent','ResolveGun','ResolveForm','ResolveAtlas')
$ingestBridge = Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name IngestWeaponDescriptor
# The reference-free source index deliberately has no Unity metadata for GameObject.
# Bind the exact executable adapter in the actual host by syntax instead.
$cue = @($index.Compilation.SyntaxTrees | Where-Object {
    [IO.Path]::GetFileName($_.FilePath) -ceq 'EtgMultiplayerShooterContactCue.cs'
})
if ($cue.Count -ne 1) { throw 'Expected one render adapter host' }
$draw = @($cue[0].GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
    $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Identifier.ValueText -ceq 'UpdateRemoteGunVisual' -and
    (($_.ParameterList.Parameters | ForEach-Object { $_.Type.ToString() }) -join ',') -ceq 'Peer,GameObject'
})
if ($draw.Count -ne 1 -or ($draw[0].Body.DescendantTokens().Text -join '') -cne '{remoteWeaponVisuals.UpdateRemoteGunVisual(RemoteVisualPort,peer,ghost);}') {
    throw 'Expected one executable render adapter using its production port'
}
$drawBridge = [pscustomobject]@{ Source=$draw[0].ToString(); Path=$cue[0].FilePath }
$disposeBridge = Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name DisposeAllRemoteGunVisuals
$requestBridge = Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name RequestWeaponDescriptor
if ([IO.Path]::GetFileName($ingestBridge.Path) -cne 'EtgMultiplayerPlayerMeshes.cs' -or
    [IO.Path]::GetFileName($requestBridge.Path) -cne 'EtgMultiplayerPlayerMeshes.cs' -or
    [IO.Path]::GetFileName($drawBridge.Path) -cne 'EtgMultiplayerShooterContactCue.cs' -or
    [IO.Path]::GetFileName($disposeBridge.Path) -cne 'EtgMultiplayerShooterContactCue.cs') { throw 'Wrong production forwarding owner' }
$stateFields = 'descriptorRefusals','publication','remoteSecondaryCollectionMismatches','descriptorAccepted',
    'descriptorDrawnFromHash','remoteSecondaryAwaitingDescriptor','remoteGunOutOfHandFrames',
    'remoteGunDescriptors','remoteWeaponDescriptorHeads','remoteGunVisuals','remoteSecondaryGunVisuals',
    'remoteSecondarySamples','remoteGunLogAt','remoteGunOperations','remoteReloadOrigins',
    'scratchGunSlots','scratchSecondaryGunSlots','lastLocalGunId',
    'lastLocalGunCollection','lastLocalSecondaryGunId','lastLocalSecondaryPresent',
    'lastLocalSecondaryCollectionHash','lastLocalSecondaryContentHash','lastLocalSecondaryClipCount',
    'lastLocalSecondaryBaseSprite'
$pluginFields = 'weaponsState','WeaponDescriptorSize','WeaponDescriptorKindGun','MsgWeaponDescriptor','MsgWeaponDescriptorRequest','remoteWeaponVisuals',
    'NoRemoteGun','MaxPeers','Magic','ProtocolRevision','HandOffsetScale','SlashLatchSeconds','FlagFireCaptured',
    'FlagFinalPool','FlagCriticalPool','PhaseCharge','PhaseThrownOut'
$methods = 'WeaponDescriptorOriginCurrent','WeaponOwnerForSlot','DescriptorFor',
    'InvalidateLocalWeaponDescriptorPublication','ResetLocalWeaponSendState'
$source = @(
    'using System; using System.Collections.Generic; using System.Runtime.InteropServices; namespace EtgMultiplayer {'
    'static class WireProtocol {'
    (Member 'F:EtgMultiplayer.WireProtocol.Revision').Source
    (Member 'F:EtgMultiplayer.WireProtocol.MaxPeers').Source
    '} internal sealed class ParticipantIdentityFlow {'
    (Member 'F:EtgMultiplayer.ParticipantIdentityFlow.ProtocolRevision').Source
    '} internal sealed class EtgMultiplayerWeaponsState {'
    foreach ($n in $stateFields) { (Member "F:$state.$n").Source }
    foreach ($n in $targets) { (Member "P:$state.$n").Source }
    foreach ($n in $commands) { (Get-TestMember -Index $index -TypeName $state -Kind Method -Name $n).Source }
    $core.Source
    (Member "P:$state.descriptorRefused").Source
    (Member "P:$state.localEquipmentRevision").Source
    foreach ($n in 'RefuseDescriptor','InvalidatePublication') {
        (Get-TestMember -Index $index -TypeName $state -Kind Method -Name $n).Source
    }
    'internal byte[] ProbeLastBuilt { get { return publication.ProbeLastBuilt; } set { publication.ProbeLastBuilt=value; } }'
    'private sealed class WeaponDescriptorPublicationCore {'
    foreach ($n in 'localEquipmentRevision','descriptorResendAt','weaponDescriptorFailStreak','weaponDescriptorFailSuppressed','weaponDescriptorHadFailure','descriptorRefused','lastBuiltWeaponDescriptor') {
        (Member "F:$state.WeaponDescriptorPublicationCore.$n").Source
    }
    (Member "P:$state.WeaponDescriptorPublicationCore.Refused").Source
    (Member "P:$state.WeaponDescriptorPublicationCore.Revision").Source
    foreach ($n in 'Refuse','Invalidate') {
        (Get-TestMember -Index $index -TypeName ($state+'+WeaponDescriptorPublicationCore') -Kind Method -Name $n).Source
    }
    'internal byte[] ProbeLastBuilt { get { return lastBuiltWeaponDescriptor; } set { lastBuiltWeaponDescriptor=value; } }'
    '} } public class EtgMultiplayerPlugin : RemoteGunPresentationService.IHost {'
    'internal struct RemoteWeaponVisualPort {'
    $visualPort
    '} internal struct WeaponDescriptorPort {'
    $descriptorPort
    '}'
    (Member "P:$plugin.RemoteVisualPort").Source
    $ingestBridge.Source
    $requestBridge.Source
    $drawBridge.Source
    $disposeBridge.Source
    foreach ($n in $pluginFields) { (Member "F:$plugin.$n").Source }
    foreach ($n in 'DescriptorRefusal','RemoteWeaponDescriptor','RemoteSecondarySample') { (Member "T:$plugin.$n").Source }
    foreach ($n in $methods) { (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $n).Source }

@'
    // Stand-ins only for the catalog, scene effects, session and clock.
    internal struct Vector2 { public Vector2(float x, float y) {} }
    internal struct RemoteGunVisual { public object go; public bool drawReady; }
    internal struct RemoteReloadOrigin {}
    internal class RemoteGunOperation {}
    internal class Peer {
        public int assignedSlot = 1;
        public ushort remoteGunId = 7;
        public uint originBinding = 4;
        public bool remoteGunGated;
        public byte remoteGunState, remotePhase; public float lastDescriptorRequestAt;
    }
    internal class GameObject {}
    internal class GunVisualResource { public tk2dSpriteCollectionData collection; }

    readonly Guid wireSessionId = Guid.NewGuid();
    readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
    readonly Peer peer = new Peer();
    readonly GameObject ghost = new GameObject();
    bool sessionStarted = true, IsClient;
    uint sessionEpoch = 2;
    int myFloor, hostFloorCounter = 3;
    GunVisualResource primary, secondary, byHash, proven;
    static GunVisualResource Asset(ushort hash) {
        return new GunVisualResource { collection = new tk2dSpriteCollectionData { hash = hash } };
    }
    internal static ushort CollectionHash(tk2dSpriteCollectionData c) { return c.hash; }
    internal GunVisualResource ResolveGunVisual(ushort gun) { return gun == 7 ? primary : secondary; }
    internal GunVisualResource ResolveGunVisualByHash(ushort hash, ushort sprite) {
        return byHash != null && byHash.collection.hash == hash ? byHash : null;
    }
    internal GunVisualResource ResolveProvenFormGunVisual(ushort gun, ushort hash, ushort sprite) { return proven; }
    ushort FromWireGunId(int id) { return (ushort)id; }
    bool IsWorldSessionEnvelopeReady() { return true; }
    bool BroadcastWorldPacket(byte[] data) { return data.Length == 12; }
    void ConsumeRemoteGunOperation(Peer p) {}
    void LogRemoteGun(int slot, Peer p, string why) {}
    internal void RetireRemoteCharge(int slot, string why) {}
    internal void RetireRemoteGunPresentation(int slot, string why) {}

    string order = "";
    internal void RetireAllRemoteGunPresentations(string why) { order += "P"; }
    internal void DisposeRemoteGunVisual(int slot, string why) { order += "1"; }
    internal void DisposeRemoteSecondaryGunVisual(int slot, string why) { order += "2"; }
    internal void RetireAllRemoteCharges(string why) {
        Check(weaponsState.remoteSecondarySamples.Count == 0 && weaponsState.remoteGunDescriptors.Count == 1,
            "sample release precedes charge retirement, descriptor release follows");
        order += "C";
    }
    internal void InvalidateGunVisualResources() { order += "I"; }
    internal void ClearLocalGunVfxQueues() {
        Check(weaponsState.remoteGunDescriptors.Count == 0 && weaponsState.remoteWeaponDescriptorHeads.Count == 0
            && weaponsState.ProbeLastBuilt != null, "descriptors cleared before queues, publication after");
        order += "Q";
    }
    void ResetLocalAimDeadzoneState() {
        Check(weaponsState.ProbeLastBuilt == null, "publication invalidated before aim reset");
        order += "A";
    }

    // Only well-formed in-memory equipment snapshots. Asset availability varies locally.
    byte[] Sample(byte revision, byte hash) {
        var b = new byte[WeaponDescriptorSize];
        BitConverter.GetBytes(Magic).CopyTo(b, 0);
        b[4] = MsgWeaponDescriptor; b[5] = (byte)peer.assignedSlot; b[6] = ProtocolRevision;
        b[7] = WeaponDescriptorKindGun; b[8] = revision; b[10] = 7; b[12] = 31; b[14] = hash;
        b[28] = revision; b[32] = (byte)hostFloorCounter; b[36] = (byte)peer.originBinding;
        b[40] = 8; b[42] = 46; b[44] = 201; b[57] = 1;
        return b;
    }
    static int checks;
    static void Check(bool ok, string why) {
        if (!ok) throw new Exception(why);
        checks++;
    }
    void Expect(long missing, long mismatch, long refused, long second, string last) {
        var s = weaponsState;
        Check(s.descriptorCollectionUnresolved == missing, "collection count: " + last);
        Check(s.descriptorHashMismatch == mismatch, "hash count: " + last);
        Check(s.descriptorRefused == refused, "packet count: " + last);
        Check(s.remoteSecondaryCollectionMismatches == second, "offhand count: " + last);
        Check(s.descriptorLastRefusal.ToString() == last, "diagnostic: " + s.descriptorLastRefusal);
    }
    void Exercise() {
        var other = new EtgMultiplayerPlugin();
        var s = weaponsState;
        Expect(0,0,0,0,""); other.Expect(0,0,0,0,"");
        Check(s.descriptorLastRefusal.Equals(default(DescriptorRefusal)), "default snapshot");
        remotePlayers.Add(1, peer);
        primary = Asset(101); secondary = Asset(201);
        Check(IngestWeaponDescriptor(peer, Sample(1,101)) && s.descriptorAccepted == 1, "first sample");
        RemoteWeaponDescriptor installed = DescriptorFor(1);
        byte[] changed = Sample(2,102);
        Check(IngestWeaponDescriptor(peer, changed) && DescriptorFor(1) == installed, "fresh mismatch retains old");
        Expect(0,1,1,0,"gun7 remote102 local101 sprite31");
        DescriptorRefusal copy = s.descriptorLastRefusal;
        copy.gun = 99;
        Check(s.descriptorLastRefusal.gun == 7, "snapshot returned by value");
        proven = Asset(102);
        Check(!IngestWeaponDescriptor(peer, changed) && s.descriptorAccepted == 2, "proven form retry, no relay");
        Expect(0,1,1,0,"gun7 remote102 local101 sprite31");
        primary = proven = null;
        changed = Sample(3,103);
        Check(IngestWeaponDescriptor(peer, changed) && DescriptorFor(1).equipmentRevision == 2, "missing retains old");
        Expect(1,1,2,0,"gun7 atlas103 unresolved");
        Check(s.descriptorLastRefusal.label == null && s.descriptorLastRefusal.sprite == 0
            && s.descriptorLastRefusal.local == 0, "previous hash details discarded");
        byHash = Asset(103);
        Check(!IngestWeaponDescriptor(peer, changed) && s.descriptorAccepted == 3, "atlas available on retry");
        Check(!IngestWeaponDescriptor(peer, changed) && s.descriptorStale == 1, "installed repeat not recounted");
        s.remoteSecondarySamples[1] = new RemoteSecondarySample { present = true, versioned = true, owner = peer,
            wire = wireSessionId, epoch = sessionEpoch, binding = peer.originBinding, floor = hostFloorCounter,
            equipmentRevision = 3, gunId = 8 };
        UpdateRemoteGunVisual(peer, ghost);
        Check(s.descriptorDrawnFromHash == 1, "atlas fallback succeeds");
        Expect(1,1,2,0,"gun7 atlas103 unresolved");
        byHash = secondary = null;
        UpdateRemoteGunVisual(peer, ghost);
        Expect(2,1,2,0,"gun7 atlas103 unresolved at draw");
        Check(s.remoteSecondaryAwaitingDescriptor == 1, "missing secondary only waits");
        primary = Asset(104); secondary = Asset(201);
        UpdateRemoteGunVisual(peer, ghost);
        Expect(2,2,2,0,"draw gun7 remote103 local104 sprite31");
        secondary = Asset(202); primary = Asset(103);
        UpdateRemoteGunVisual(peer, ghost);
        const string offhand = "secondary gun8 remote201 local202 sprite46";
        Expect(2,2,2,1,offhand);
        primary = Asset(104);
        UpdateRemoteGunVisual(peer, ghost);
        Expect(2,3,2,2,offhand);
        other.Expect(0,0,0,0,"");
        other.weaponsState.RefusePrimaryDrawCollection(65535,65534);
        other.Expect(1,0,0,0,"gun65535 atlas65534 unresolved at draw");
        Expect(2,3,2,2,offhand);

        const int warm = 1024, iterations = 8192;
        for (int i = 0; i < warm; i++) UpdateRemoteGunVisual(peer, ghost);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < iterations; i++) UpdateRemoteGunVisual(peer, ghost);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(bytes == 0, "draw miss bytes: " + bytes);
        Expect(2,3+warm+iterations,2,2+warm+iterations,offhand);

        // Both resets leave the cumulative diagnostics intact.
        s.ProbeLastBuilt = changed;
        ResetLocalWeaponSendState();
        Check(order == "A" && s.remoteGunDescriptors.Count == 1, "send reset only");
        Expect(2,3+warm+iterations,2,2+warm+iterations,offhand);
        s.ProbeLastBuilt = changed;
        s.remoteGunVisuals[1] = new RemoteGunVisual();
        s.remoteSecondaryGunVisuals[1] = new RemoteGunVisual();
        DisposeAllRemoteGunVisuals("floor");
        Check(order == "AP12CIQ" && s.ProbeLastBuilt == null, "teardown order");
        Expect(2,3+warm+iterations,2,2+warm+iterations,offhand);
        other.Expect(1,0,0,0,"gun65535 atlas65534 unresolved at draw");
    }
    public static string Run() {
        new EtgMultiplayerPlugin().Exercise();
        return "checks=" + checks + " instances=2 resets=2 drawPairs=8192 drawMissBytes=0 descriptorBytes=" + WeaponDescriptorSize;
    }
}
internal class tk2dSpriteCollectionData { public ushort hash; }
internal static class Time { internal const float unscaledTime = 1; }
internal sealed class RemoteGunPresentationService {
    internal interface IHost {}
    internal void Retire(IHost host,int slot,string why) { ((EtgMultiplayerPlugin)host).RetireRemoteGunPresentation(slot,why); }
    internal void RetireAll(IHost host,string why) { ((EtgMultiplayerPlugin)host).RetireAllRemoteGunPresentations(why); }
}
}
'@
    'namespace EtgMultiplayer { using Plugin = EtgMultiplayerPlugin; using Port = EtgMultiplayerPlugin.WeaponDescriptorPort;'
    'using Peer = EtgMultiplayerPlugin.Peer; using RemoteWeaponDescriptor = EtgMultiplayerPlugin.RemoteWeaponDescriptor; using GunVisualResource = EtgMultiplayerPlugin.GunVisualResource; using Vector2 = EtgMultiplayerPlugin.Vector2;'
    'internal static class WeaponDescriptorFlow {'
    'private static ushort CollectionHash(tk2dSpriteCollectionData c) { return EtgMultiplayerPlugin.CollectionHash(c); }'
    foreach ($n in 'IngestWeaponDescriptor','RequestWeaponDescriptor','ReadQuantised','SameWeaponIdentity','SameWeaponSample') { Wire-Method $n }
    '}'
    (Member 'T:EtgMultiplayer.ProjectileWire').Source
    '}'
    'namespace EtgMultiplayer { using Port = EtgMultiplayerPlugin.RemoteWeaponVisualPort;'
    'using Peer = EtgMultiplayerPlugin.Peer; using RemoteWeaponDescriptor = EtgMultiplayerPlugin.RemoteWeaponDescriptor; using GameObject = EtgMultiplayerPlugin.GameObject;'
    'using GunVisualResource = EtgMultiplayerPlugin.GunVisualResource; using RemoteGunVisual = EtgMultiplayerPlugin.RemoteGunVisual; using RemoteSecondarySample = EtgMultiplayerPlugin.RemoteSecondarySample;'
    'internal sealed class RemoteWeaponVisualRuntime {'
    (Member 'F:EtgMultiplayer.RemoteWeaponVisualRuntime.gunPresentation').Source
    Draw-Method 'UpdateRemoteGunVisual'
    Draw-Method 'UpdateRemotePrimaryGunVisual'
    Draw-Method 'UpdateRemoteSecondaryGunVisual'
    Draw-Method 'DisposeAllRemoteGunVisuals'
    @'
    // These are the native scene/catalog boundaries. The real forwarding ports
    // and the production draw and teardown methods are kept unchanged.
    private static EtgMultiplayerPlugin Scene(Port port) { return (EtgMultiplayerPlugin)port.Presentation; }
    private void RetireRemoteCharge(Port p,int slot,string why) { Scene(p).RetireRemoteCharge(slot,why); }
    private void DisposeRemoteGunVisual(Port p,int slot,string why) { Scene(p).DisposeRemoteGunVisual(slot,why); }
    private void DisposeRemoteSecondaryGunVisual(Port p,int slot,string why) { Scene(p).DisposeRemoteSecondaryGunVisual(slot,why); }
    private void RetireAllRemoteCharges(Port p,string why) { Scene(p).RetireAllRemoteCharges(why); }
    private void InvalidateGunVisualResources(Port p) { Scene(p).InvalidateGunVisualResources(); }
    private void ClearLocalGunVfxQueues(Port p) { Scene(p).ClearLocalGunVfxQueues(); }
    private GunVisualResource ResolveGunVisual(Port p,ushort id) { return Scene(p).ResolveGunVisual(id); }
    private GunVisualResource ResolveGunVisualByHash(Port p,ushort hash,ushort sprite) { return Scene(p).ResolveGunVisualByHash(hash,sprite); }
    private GunVisualResource ResolveProvenFormGunVisual(Port p,ushort id,ushort hash,ushort sprite) { return Scene(p).ResolveProvenFormGunVisual(id,hash,sprite); }
} }
'@
) -join [Environment]::NewLine
$fixtureIndex = New-TestInputIndex -VirtualSource @(@{Path='RefusalTest.cs';Text=$source})
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).
    WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
$memory = [IO.MemoryStream]::new()
try {
    $emission = $fixtureIndex.Compilation.WithOptions($options).Emit($memory)
    if (!$emission.Success) { throw (($emission.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
    $fixtureAssembly = [Reflection.Assembly]::Load($memory.ToArray())
    $result = $fixtureAssembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('Run').Invoke($null,$null)
} finally { $memory.Dispose() }
"PASS T3-P2-W1-06 C#5 src=$($index.Sources.Count) private=3 externalWrites=0 refOut=0 mutableExports=0 negatives=$($negative.Count) $result"
