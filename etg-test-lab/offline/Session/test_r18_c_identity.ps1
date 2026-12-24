#requires -Version 7
# Offline C# 5. Real binding table, envelope codec, host admission, recovery
# gates and Spice logic. Only unrelated routes, game state and sends are stubbed.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
function Plain($path) {
    for ($f = Get-Item -LiteralPath $path -Force; $f;) {
        if (($f.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $f.LinkType) { throw "Linked path: $path" }
        if ($f.PSIsContainer) { $f = $f.Parent } else { $f = $f.Directory }
    }
}
Plain $PSCommandPath
$sourceFiles = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force)
function Source($name) {
    $leaf = "EtgMultiplayer$name.cs"
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under src, found $($found.Count)" }
    $path = $found[0].FullName
    Plain $path
    [IO.File]::ReadAllText($path)
}
function Block($text, $signature, $indent = 8) {
    $pad = ' ' * $indent
    $matchesFound = [regex]::Matches($text, '(?ms)^' + $pad + [regex]::Escape($signature) + '.*?^' + $pad + '\}\r?$')
    if ($matchesFound.Count -ne 1) { throw "Missing or ambiguous: $signature" }
    $matchesFound[0].Value
}
$protocol = Source Protocol
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root src)
$pluginType = 'EtgMultiplayer.EtgMultiplayerPlugin'
$port = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EtgMultiplayerPlugin.ParticipantIdentityPort'
$ctor = @($port.Node.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax] })
if ($ctor.Count -ne 1 -or [IO.Path]::GetFileName($port.Path) -cne 'EtgMultiplayerSessionAuthorityAccess.cs') { throw 'Expected the actual participant identity port' }
function World-Method([string]$name) {
    $member = Get-TestMember -Index $index -TypeName $pluginType -Kind Method -Name $name
    if ([IO.Path]::GetFileName($member.Path) -cne 'EtgMultiplayerWorld.cs') { throw "Unexpected owner of $name" }
    $member.Node
}
function Tokens($node) { ($node.DescendantTokens() | ForEach-Object Text) -join '' }
function Calls($node,[string]$name) {
    $node.DescendantNodes() | Where-Object {
        $_.Kind() -eq 'InvocationExpression' -and
            ($_.Expression.Identifier.ValueText -ceq $name -or $_.Expression.Name.Identifier.ValueText -ceq $name)
    }
}
function Read-SpiceRoute($ingress, $combat) {
    # Only executable top-level returns can establish this ingress ordering.
    $conditions = @(
        '!TryGetClientWorldSender(source,packet[4],outconnection,packet)'
        'connection.recoveryRequired&&packet[4]!=MsgEnemyRequest'
        'packet[4]!=MsgEnemyRequest&&!recoveryReadiness.AllowGameplayRequest()'
        'TryUpCombatAndStats(packet,source,connection)'
    )
    $gates = @()
    foreach ($condition in $conditions) {
        $nodes = @($ingress.Body.Statements | Where-Object {
            $_.Kind() -eq 'IfStatement' -and (Tokens $_.Condition) -ceq $condition
        })
        if ($nodes.Count -ne 1 -or $nodes[0].Else) { throw "Spice ingress boundary: $condition" }
        $exitNode = $nodes[0].Statement
        if ($gates.Count -in 1,2) {
            if ($exitNode.Kind() -ne 'Block' -or $exitNode.Statements.Count -ne 2 -or
                $exitNode.Statements[0].Kind() -ne 'IfStatement') { throw "Spice ingress boundary: $condition" }
            $exitNode = $exitNode.Statements[1]
        }
        if ((Tokens $exitNode) -cne 'return;' -or ($gates.Count -gt 0 -and $nodes[0].SpanStart -le $gates[-1].SpanStart)) {
            throw "Spice ingress order: $condition"
        }
        $gates += $nodes[0]
    }
    if (@(Calls $ingress 'TryUpCombatAndStats').Count -ne 1 -or @(Calls $ingress 'HandleSpiceState').Count -ne 0) {
        throw 'Spice ingress boundary: duplicate or direct handler'
    }
    # Project exactly the real Spice arm of the combat chain and its real
    # consumed/unmatched returns; unrelated combat actions are outside this fixture.
    $body = $combat.Body.Statements
    if ($body.Count -ne 2 -or (Tokens $body[1]) -cne 'returntrue;') { throw 'Spice combat route: consumed return' }
    $arm = @()
    $current = $body[0]
    while ($current -and $current.Kind() -eq 'IfStatement') {
        if ((Tokens $current.Condition) -ceq 'packet[4]==MsgSpiceState') { $arm += $current }
        $current = $current.Else.Statement
    }
    if (!$current -or (Tokens $current) -cne 'returnfalse;' -or $arm.Count -ne 1 -or
        (Tokens $arm[0].Statement) -cne 'HandleSpiceState(packet,connection);' -or @(Calls $combat 'HandleSpiceState').Count -ne 1) {
        throw 'Spice combat route: executable handler or unmatched return'
    }
    $signature = $combat.ToString().Substring(0, $combat.Body.SpanStart - $combat.SpanStart)
    [pscustomobject]@{
        Gates = $gates
        Arm = $arm[0]
        Code = "$signature { $($arm[0].WithElse($null)) else $current $($body[1]) }"
    }
}
$ingress = World-Method HandleClientWorldPacket
$combat = World-Method TryUpCombatAndStats
$route = Read-SpiceRoute $ingress $combat
function Mutate-Method($method,[int]$start,[int]$end,[string]$replacement) {
    $text = $method.ToString().Remove($start - $method.SpanStart,$end - $start).Insert($start - $method.SpanStart,$replacement)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class Mutant { $text }")
    if ($tree.GetDiagnostics() | Where-Object Severity -eq Error) { throw 'Invalid syntax in R18C negative control' }
    $tree.GetRoot().Members[0].Members[0]
}
$dispatch = $route.Gates[3]
$peerGate = $route.Gates[1]
$readyGate = $route.Gates[2]
$handler = $route.Arm.Statement
$mutations = @(
    @{ Name='comment-only-combat-dispatch'; Ingress=(Mutate-Method $ingress $dispatch.Span.Start $dispatch.Span.End "/* $dispatch */");
        Combat=$combat; Expected='Spice ingress boundary:' }
    @{ Name='comment-only-spice-handler'; Ingress=$ingress;
        Combat=(Mutate-Method $combat $handler.Span.Start $handler.Span.End "{ /* $handler */ }"); Expected='Spice combat route:' }
    @{ Name='reversed-recovery-gates'; Ingress=(Mutate-Method $ingress $peerGate.Span.Start $readyGate.Span.End "$readyGate $peerGate");
        Combat=$combat; Expected='Spice ingress order:' }
)
foreach ($case in $mutations) {
    try { $null = Read-SpiceRoute $case.Ingress $case.Combat; throw "Missed R18C negative: $($case.Name)" }
    catch { if (!$_.Exception.GetBaseException().Message.StartsWith($case.Expected,[StringComparison]::Ordinal)) { throw } }
    Write-Output "R18C negative PASS $($case.Name)"
}
$spiceAst = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source Spice)).GetRoot()
$spiceOwner = @($spiceAst.Members | Where-Object { $_.Kind() -eq 'NamespaceDeclaration' -and $_.Name.ToString() -ceq 'EtgMultiplayer' } |
    ForEach-Object Members | Where-Object { $_.Kind() -eq 'ClassDeclaration' -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Arity -eq 0 })
if ($spiceOwner.Count -ne 1) { throw 'Expected the production Spice owner' }
$code = @(
    'using System; using System.Collections.Generic; using System.Net; using System.Runtime.InteropServices; using System.Text; using System.Globalization; using System.Reflection;'
    'namespace EtgMultiplayer {'
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.SpiceWire').Source
    Block $protocol 'public static class WireProtocol' 4
    Block $protocol 'public sealed class OriginBindingTable' 4
    Block $protocol 'public struct WireEnvelope' 4
    Block $protocol 'public static class EnvelopeCodec' 4
    Block (Source Transport) 'public struct PeerHandle :' 4
    'static class DoorLockWire {'
    (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.DoorLockWire' -Kind Field -Name MsgDoorLockRequest).Source
    '} static class SharedKeyWire {'
    (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.SharedKeyWire' -Kind Field -Name Size).Source
    '} internal static class ParticipantIdentityFlow {'
    foreach ($name in 'BindPeerOrigin','ReleasePeerOrigin') {
        (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.ParticipantIdentityFlow' -Kind Method -Name $name).Source
    }
    '}'
@'
public class EtgMultiplayerPlugin
{
    internal class Peer {
        public Guid participantId = Guid.NewGuid(), incarnationId;
        public uint originBinding, spiceSequence, cloverSequence, superhotSequence;
        public int assignedSlot = 1, superhotFloor;
        public byte spiceStage;
        public bool recoveryRequired, hasClover, hasChestFriendship, hasBankBag;
        public SuperhotSample superhot;
        public float lastRx;
    }
    internal struct SuperhotSample {}
    class AdrenalineRoomState { public readonly HashSet<uint> RemoteAttempts = new HashSet<uint>(); }
    readonly Dictionary<int,AdrenalineRoomState> adrenalineRooms = new Dictionary<int,AdrenalineRoomState>();
    readonly OriginBindingTable originBindings = new OriginBindingTable();
    readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
    readonly PeerHandle source = new PeerHandle { id = 7 };
    void ClearSlotVitalsEquipment(int slot) {}
    void RetireCoinAnnounceWindow(Guid participant, Guid incarnation) {}
    void RetirePlayerShotPeer(Peer p) {}
    void ViewportGateRejected(string reason, string context) { throw new Exception(reason); }
    class Recovery {
        public bool ready = true;
        public string StageName = "test";
        public bool AllowGameplayRequest() { return ready; }
    }
    readonly Recovery recoveryReadiness = new Recovery();
    const byte MsgPlayerViewport = 0x7B, MsgActiveItemUse = 0x5B, MsgGoopBaselineApplied = 0x86, MsgEnemyRequest = 0x14;
    const byte ProtocolRevision = WireProtocol.Revision;
    const uint Magic = WireProtocol.Magic;
    const float PeerTimeout = 8f;
    uint currentEnvelopeBinding;
    bool hosting = true, sessionStarted = true, IsClient, generationAssemblyOpen, applyingRecovery, ClientRecoveryBlocked;
    object clientInventoryPreparation;
    public class PlayerController { public int spiceCount = 1; }
    class GameManager {
        public static readonly GameManager Instance = new GameManager();
        public readonly PlayerController PrimaryPlayer = new PlayerController();
    }
    static EtgMultiplayerPlugin Instance;
    byte mySlot = 1;
    PeerHandle manualPeer;
    bool LocalVitalsReady() { return true; }
    int broadcasts;
    byte[] lastBroadcast;
    void BroadcastWorldPacket(byte[] packet) { broadcasts++; lastBroadcast = packet; }
    void SendWorldPacket(byte[] packet, PeerHandle target) { throw new Exception("unexpected client send"); }
    // Unrelated routes are not tested here. A Spice packet must be consumed
    // by the executable combat arm before it can reach any later route.
    bool TryUpBeforeRecovery(byte[] packet, PeerHandle handle, Peer connection) { return false; }
    bool TryUpAudioAndEffects(byte[] packet, PeerHandle handle, Peer connection) { return false; }
    bool TryUpPlayerPresentation(byte[] packet, Peer connection) { return false; }
    bool TryUpTransactions(byte[] packet, PeerHandle handle, Peer connection) { throw new Exception("Spice fell through combat"); }
    bool TryUpRelaysAndObjects(byte[] packet, PeerHandle handle, Peer connection) { throw new Exception("unexpected relay"); }
    bool TryUpMotionAndDescriptors(byte[] packet, PeerHandle handle, Peer connection) { throw new Exception("unexpected motion"); }
'@
    'internal struct ParticipantIdentityPort {'
    (Get-TestMember -Index $index -TypeName ($pluginType+'+ParticipantIdentityPort') -Kind Field -Name owner).Source
    $ctor[0].ToString()
    (Get-TestMember -Index $index -TypeName ($pluginType+'+ParticipantIdentityPort') -Kind Property -Name originBindings).Source
    foreach ($name in 'ReleaseAttempts','ClearSlotVitalsEquipment','RetireCoinAnnounceWindow','RetirePlayerShotPeer') {
        (Get-TestMember -Index $index -TypeName ($pluginType+'+ParticipantIdentityPort') -Kind Method -Name $name).Source
    }
    '}'
    foreach ($name in 'BindPeerOrigin','ReleasePeerOrigin') {
        (Get-TestMember -Index $index -TypeName $pluginType -Kind Method -Name $name).Source
    }
    foreach ($name in 'SpiceNative','MsgSpiceState','SpiceStageSyncCore','spiceStageSync','GenerationSpiceStageCore','generationSpice',
        'SpiceLootCount','PublishSpiceState','HandleSpiceState') {
        $members = @($spiceOwner[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($members.Count -ne 1) { throw "Missing or ambiguous Spice member: $name" }
        $members[0].ToString()
    }
    (World-Method TryGetClientWorldSender).ToString()
    $ingress.ToString()
    $route.Code
@'
    readonly Guid session = Guid.NewGuid();
    readonly byte[] inner = new byte[12];
    byte[] Report(uint binding, uint seq, byte stage) {
        byte[] data = new byte[12];
        new SpiceNative { Value = Magic }.Write32(data, 0);
        data[4] = MsgSpiceState; data[5] = 1; data[6] = stage; data[7] = ProtocolRevision;
        new SpiceNative { Value = seq }.Write32(data, 8);
        return EnvelopeCodec.Write(data, WireProtocol.ScopeRun, 0, 1, session, binding);
    }
    void Receive(byte[] packet) {
        WireEnvelope envelope;
        string error;
        if (!EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out error)) throw new Exception(error);
        currentEnvelopeBinding = envelope.OriginBindingId;
        Buffer.BlockCopy(packet, envelope.InnerOffset, inner, 0, envelope.InnerLength);
        HandleClientWorldPacket(inner, source);
    }
    int checks;
    void Check(bool ok, string why) { checks++; if (!ok) throw new Exception(why); }
    void Run() {
        Instance = this;
        // The historical R18C run was compat 403. This candidate tests the current 413 handshake family.
        Check(ProtocolRevision == 255 && WireProtocol.CompatibilityRevision == 413 && MsgSpiceState == 0xEB, "current protocol");
        Peer p = new Peer();
        peers.Add(source, p);
        uint old = BindPeerOrigin(p);
        Receive(Report(old, 7999, 3));
        Check(p.spiceSequence == 7999 && p.spiceStage == 3 && broadcasts == 1 && spiceStageSync.Stage == 4, "initial team stage");
        byte[] late = Report(old, 8000, 4), zero = Report(0, 8001, 4);
        ReleasePeerOrigin(p);
        Check(p.originBinding == 0 && p.spiceSequence == 0 && p.spiceStage == 0, "release resets Spice");
        uint active = BindPeerOrigin(p);
        Check(active != 0 && active != old, "fresh origin on same peer and handle");
        byte[] first = Report(active, 1, 1);
        p.recoveryRequired = true;
        Receive(first);
        Check(p.spiceSequence == 0 && broadcasts == 1, "peer recovery barrier");
        p.recoveryRequired = false;
        recoveryReadiness.ready = false;
        Receive(first);
        Check(p.spiceSequence == 0 && broadcasts == 1, "host readiness barrier");
        recoveryReadiness.ready = true;
        p.lastRx = 5f;
        Receive(late);
        Check(p.lastRx == 5f && p.spiceSequence == 0 && p.spiceStage == 0 && broadcasts == 1,
            "late old binding refreshed lastRx or committed high sequence after recovery");
        Receive(zero);
        Check(p.lastRx == 5f && p.spiceSequence == 0 && broadcasts == 1, "zero binding");
        Receive(first);
        Check(p.lastRx == 0f && p.spiceSequence == 1 && p.spiceStage == 1 && broadcasts == 2, "new sequence one");
        Check(lastBroadcast.Length == 12 && lastBroadcast[5] == 0 && lastBroadcast[6] == 2, "team stage recovered");
        Receive(Report(active, 2, 2));
        Receive(Report(active, 1, 4));
        Check(p.spiceSequence == 2 && p.spiceStage == 2 && spiceStageSync.Stage == 3 && broadcasts == 3, "same-binding ordering");

        // Exercise both outcomes of the changed gate. A valid duplicate reaches
        // the handler but does not build a new outgoing packet.
        byte[] duplicate = Report(active, 2, 4);
        const int n = 10000;
        long start = 0;
        for (int i = -512; i < n; ++i) {
            if (i == 0) start = GC.GetAllocatedBytesForCurrentThread();
            p.lastRx = 5f;
            Receive(late);
            Receive(zero);
            if (p.lastRx != 5f) throw new Exception("stale refresh");
            Receive(duplicate);
            if (p.lastRx != 0f) throw new Exception("valid binding rejected");
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(p.spiceSequence == 2 && p.spiceStage == 2 && broadcasts == 3, "warmed sequence and stage");
        Check(bytes == 0, "warm gate allocated bytes: " + bytes);
        ReleasePeerOrigin(p);
        p.lastRx = 5f;
        Receive(zero);
        Check(p.lastRx == 5f && p.spiceSequence == 0 && broadcasts == 3, "both bindings zero must fail");
        Peer sender;
        Check(!TryGetClientWorldSender(source, 0xE2, out sender) && TryGetClientWorldSender(source, 0x18, out sender),
            "neighboring routes unchanged");
        IsClient = true;
        spiceStageSync.ResetSession();
        HandleSpiceState(lastBroadcast);
        uint clientSpiceSequence = (uint)typeof(SpiceStageSyncCore).GetField("spiceStateSequence",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(spiceStageSync);
        Check(spiceStageSync.Stage == 3 && clientSpiceSequence == 3, "client still accepts host state");
        Console.WriteLine("R18C checks={0} failures=0 warmGateIterations={1} allocatedBytes={2} wire={3} compat={4} historicalCompat=403 nativeUnityExecution=false network=false",
            checks, n, bytes, ProtocolRevision, WireProtocol.CompatibilityRevision);
    }
    public static int Main() {
        try { new EtgMultiplayerPlugin().Run(); return 0; }
        catch (Exception e) { Console.Error.WriteLine("R18C failures=1 " + e.Message); return 1; }
    }
}
}
'@
) -join [Environment]::NewLine

$fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$dir = Join-Path $env:TEMP ('.r18c-' + [Guid]::NewGuid().ToString('N'))
$cs = Join-Path $dir 'Identity.cs'
$exe = Join-Path $dir 'Identity.exe'
$temp, $tmp = $env:TEMP, $env:TMP
$null = New-Item -ItemType Directory -Path $dir
try {
    Plain $dir
    $env:TEMP = $env:TMP = $dir
    [IO.File]::WriteAllText($cs, $code)
    & "$fw/csc.exe" /nologo /noconfig /target:exe /langversion:5 /optimize+ /codepage:65001 /nowarn:0649,0169 "/r:$fw/System.dll" "/r:$fw/System.Core.dll" "/out:$exe" $cs
    if ($LASTEXITCODE) { throw "C# 5 compile failed: $LASTEXITCODE" }
    Plain $exe
    & $exe
    if ($LASTEXITCODE) { throw "R18C test failed: $LASTEXITCODE" }
} finally {
    $env:TEMP, $env:TMP = $temp, $tmp
    Plain $dir
    foreach ($file in $cs, $exe) {
        if (Test-Path -LiteralPath $file) { Plain $file; [IO.File]::Delete($file) }
    }
    [IO.Directory]::Delete($dir, $false)
}
