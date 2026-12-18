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
function Slice($text, $first, $stop) {
    $i = $text.IndexOf($first, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing: $first" }
    $j = $text.IndexOf($stop, $i + $first.Length, [StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing: $stop" }
    $text.Substring($i, $j - $i)
}
$protocol = Source Protocol
$identity = Source Identity
$world = Source World
$spice = Source Spice
$code = @(
    'using System; using System.Collections.Generic; using System.Net; using System.Runtime.InteropServices; using System.Text;'
    Block $protocol 'public static class WireProtocol' 4
    Block $protocol 'public sealed class OriginBindingTable' 4
    Block $protocol 'public struct WireEnvelope' 4
    Block $protocol 'public static class EnvelopeCodec' 4
    Block (Source Transport) 'public struct PeerHandle :' 4
@'
public class EtgMultiplayerPlugin
{
    class Peer {
        public Guid participantId = Guid.NewGuid(), incarnationId;
        public uint originBinding, spiceSequence, cloverSequence, superhotSequence;
        public int assignedSlot = 1, superhotFloor;
        public byte spiceStage;
        public bool recoveryRequired, hasClover, hasChestFriendship, hasBankBag;
        public SuperhotSample superhot;
        public float lastRx;
    }
    struct SuperhotSample {}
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
'@
    Block $identity 'private uint BindPeerOrigin('
    Block $identity 'private void ReleasePeerOrigin('
    Slice $spice '[StructLayout(' 'private void InstallSpiceHooks('
    Block $spice 'public static int SpiceLootCount('
    Block $spice 'private void PublishSpiceState('
    Block $spice 'private void HandleSpiceState('
    Block $world 'private bool TryGetClientWorldSender('
    Slice $world 'private void HandleClientWorldPacket(' 'if (packet[4] == CrestOfferingWire.Message'
    Slice $world 'if (connection.recoveryRequired && packet[4] != MsgEnemyRequest)' '// #220'
    Slice $world 'if (packet[4] == MsgSpiceState)' 'else if (packet[4] == MsgCloverReport'
    '}'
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
        Check(ProtocolRevision == 255 && WireProtocol.CompatibilityRevision == 403 && MsgSpiceState == 0xEB, "protocol");
        Peer p = new Peer();
        peers.Add(source, p);
        uint old = BindPeerOrigin(p);
        Receive(Report(old, 7999, 3));
        Check(p.spiceSequence == 7999 && p.spiceStage == 3 && broadcasts == 1 && spiceStage == 4, "initial team stage");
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
        Check(p.spiceSequence == 2 && p.spiceStage == 2 && spiceStage == 3 && broadcasts == 3, "same-binding ordering");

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
        spiceStateSequence = 0;
        spiceStage = 0;
        HandleSpiceState(lastBroadcast);
        Check(spiceStage == 3 && spiceStateSequence == 3, "client still accepts host state");
        Console.WriteLine("R18C checks={0} failures=0 warmGateIterations={1} allocatedBytes={2} wire={3} compat={4} nativeUnityExecution=false network=false",
            checks, n, bytes, ProtocolRevision, WireProtocol.CompatibilityRevision);
    }
    public static int Main() {
        try { new EtgMultiplayerPlugin().Run(); return 0; }
        catch (Exception e) { Console.Error.WriteLine("R18C failures=1 " + e.Message); return 1; }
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
