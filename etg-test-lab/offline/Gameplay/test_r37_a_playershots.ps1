#requires -Version 7.0
# Compile the production end handler, per-slot latch, row mask and lease checks in
# memory. The host, logging, and Unity visual/observer callbacks are fixtures.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function NoLink($path) {
    if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Unexpected link: $path"
    }
}
for ($dir = $PSScriptRoot; $dir; $dir = Split-Path -Parent $dir) { NoLink $dir }
NoLink (Join-Path $root 'tools')
$helper = Join-Path $root 'tools/test_input_index.ps1'
NoLink $helper
. $helper

# Add, rather than overwrite, so duplicate leaf names cannot select a different fixture.
$sourcePaths = @{}
foreach ($file in Get-EtgmSourceFile (Join-Path $root 'src')) {
    $sourcePaths.Add($file.Name, $file.FullName)
}
function SourcePath($name) {
    $leaf = "EtgMultiplayer$name.cs"
    if (!$sourcePaths.ContainsKey($leaf)) { throw "Missing $leaf" }
    (Get-TestInputPlainItem $sourcePaths[$leaf]).FullName
}
function Slice($text, $start, $end) {
    $i = $text.IndexOf($start, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $start" }
    $j = $text.IndexOf($end, $i + $start.Length, [StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $end" }
    $text.Substring($i, $j - $i)
}
$shots = [IO.File]::ReadAllText((SourcePath 'PlayerShots'))
$lease = [IO.File]::ReadAllText((SourcePath 'PlayerShotLease'))
$leaseHostPath = SourcePath 'BigShotgun'
$leaseHost = [IO.File]::ReadAllText($leaseHostPath)
$index = New-TestInputIndex -SourceFiles @((SourcePath 'Protocol'), (SourcePath 'Mod'), $leaseHostPath, (SourcePath 'PlayerShotProduction'))
$wire = 'EtgMultiplayer.WireProtocol'
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'

$cs = @'
using System;
using System.Collections.Generic;
using EtgMultiplayer;
namespace EtgMultiplayer {
internal struct PeerHandle {}
public sealed class EtgMultiplayerPlugin {
'@
$cs += (Get-TestMember -Index $index -TypeName $wire -Kind Field -Name Revision).Source
$cs += (Get-TestMember -Index $index -TypeName $wire -Kind Field -Name CompatibilityRevision).Source
$cs += (Get-TestMember -Index $index -TypeName $plugin -Kind Field -Name PluginVersion).Source
$cs += 'static class WireProtocol {' + (Get-TestMember -Index $index -TypeName $wire -Kind Field -Name MaxPeers).Source + '}'
$cs += (Get-TestMember -Index $index -TypeName $plugin -Kind Field -Name MaxPeers).Source
$cs += (Get-TestMember -Index $index -TypeName $plugin -Kind Field -Name Magic).Source
$cs += (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.PlayerShotProductionFlow.PlayerShotProductionCapacity').Source
$cs += 'class PlayerShotProductionEntry {'
$cs += (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.PlayerShotProductionFlow.Entry.AdmittedRows').Source
$cs += '}'
# Receive-side port and forwarding members keep their production owner.
$cs += (Slice $leaseHost 'internal struct PlayerShotLeasePort' 'internal uint LocalBinding()') + '}'
$cs += (Get-TestMember -Index $index -TypeName $plugin -Kind Property -Name ShotLeasePort).Source
$cs += Slice $leaseHost 'private const int PlayerShotHeaderSize =' 'private void RetirePlayerShotOwner('
$cs += Slice $shots 'private const byte MsgPlayerShots =' 'private const byte PlayerShotTerminalReplay ='
$cs += Slice $shots 'private const int TeammateShotCapacity =' 'private readonly Queue<GameObject> deferredShotDestroyQueue'
$cs += Slice $shots 'private static SlotEndedShots[] CreateEndedTeammateShotsBySlot(' 'private void ClearEndedTeammateShotsForSlot('
$cs += Slice $shots 'private static ulong PlayerShotKey(' 'private static tk2dBaseSprite PlayerShotSprite('
$cs += Slice $shots 'private bool HandlePlayerShotEnds(' 'private void TickPlayerShots('
$cs += @'
    const byte ProtocolRevision = Revision;
    internal class Peer {
        public uint originBinding = 11;
        public ushort floor;
        public int loadedFloor;
        public bool recoveryRequired, transportRecoveryPending;
    }
    readonly Peer sender = new Peer();
    readonly Guid wireSessionId = Guid.NewGuid();
    readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
    PeerHandle manualPeer;
    bool IsClient, ClientRecoveryBlocked, sessionStarted = true;
    int mySlot, myFloor, hostFloorCounter = 4;
    uint sessionEpoch = 1, currentEnvelopeBinding = 11;
    Peer FindPeerBySlot(int slot) { return slot == 1 ? sender : null; }
    void RetirePlayerShotOwner(int slot, PlayerShotOwnerLease owner) { throw new Exception("unexpected lease change"); }

    class Frame { public int owner; public uint sequence; }
    class PlayerShot { public float firstSeen; public object visual; public Frame frame; }
    static class PlayerShotModel { public static bool Trace; }
    static class Time { public static float unscaledTime; }
    static class Mathf { public static int RoundToInt(float value) { return (int)Math.Round(value); } }
    bool verboseLogs;
    int shotEndArrivalLogs, notifications;
    readonly PlayerShotLifecycleCountersCore playerShotLifecycleCounters = new PlayerShotLifecycleCountersCore();
    ulong lastKey;
    void LogBoth(string line) { throw new Exception(line); }
    void ReleaseTeammateShotToPool(PlayerShot shot) { throw new Exception("unexpected visual"); }
    void ChallengeFriendlyFireVisualEnded(ulong key) { notifications++; lastKey = key; }

    static void Check(bool ok, string why) {
        if (!ok) throw new InvalidOperationException(why);
    }
    static void Put(byte[] packet, int offset, uint value) {
        for (int n = 0; n < 4; n++) packet[offset + n] = (byte)(value >> (8 * n));
    }
    static void Row(byte[] packet, int index, uint id) {
        Put(packet, PlayerShotHeaderSize + 4 * index, id);
    }
    static byte[] Ends(byte count) {
        var packet = new byte[PlayerShotHeaderSize + 4 * count];
        Put(packet, 0, Magic);
        packet[4] = MsgPlayerShotEnds;
        packet[5] = 1;
        packet[6] = count;
        packet[7] = ProtocolRevision;
        Put(packet, 8, 1);
        Put(packet, 12, 4);
        Put(packet, 16, 11);
        return packet;
    }
    void Fill() {
        for (uint id = 1; id <= EndedShotsPerSlotCapacity; id++) MarkTeammateShotEnded(1, id);
    }
    void MaximumPacket() {
        Fill();
        MarkTeammateShotEnded(2, 1);
        var packet = Ends(240);
        Check(MsgPlayerShotEnds == 0x78 && PlayerShotHeaderSize == 24 && packet.Length == 984, "end wire layout");
        for (int i = 0; i < 240; i++) Row(packet, i, (uint)(EndedShotsPerSlotCapacity + 1 + i));
        Row(packet, 63, 0);
        Row(packet, 64, 1); // Would be evicted by row 0 if mutation were interleaved.
        Row(packet, 127, UInt32.MaxValue);
        Row(packet, 128, UInt32.MaxValue);
        Row(packet, 192, EndedShotsPerSlotCapacity + 1U);
        Row(packet, 239, 2);
        PlayerShotProductionEntry.AdmittedRows mask;
        Check(HandlePlayerShotEnds(packet, out mask), "valid maximum packet rejected");
        for (int i = 0; i < 240; i++) {
            bool accept = i != 63 && i != 64 && i != 128 && i != 192 && i != 239;
            Check(mask.Test(i) == accept, "unexpected admission at row " + i);
        }
        var latch = endedTeammateShotsBySlot[1];
        Check(notifications == 235 && latch.order.Peek() == 236 && latch.ids.Count == EndedShotsPerSlotCapacity,
            "unexpected callback count or FIFO turnover");
        Check(!IsTeammateShotEnded(1, 1) && !IsTeammateShotEnded(1, 2) && IsTeammateShotEnded(2, 1),
            "stale row reinserted or other slot touched");
        Check(IsTeammateShotEnded(1, UInt32.MaxValue), "high unsigned ID lost");
        packet[6] = 239;
        Check(!HandlePlayerShotEnds(packet) && notifications == 235, "malformed packet mutated state");
        Check(!HandlePlayerShotEnds(Ends(241)) && notifications == 235, "end row limit");
        var wrongOwner = Ends(1);
        Row(wrongOwner, 0, 9000);
        Put(wrongOwner, 16, 12);
        Check(!HandlePlayerShotEnds(wrongOwner) && !IsTeammateShotEnded(1, 9000) && notifications == 235,
            "mismatched binding admitted an end");
    }
    void Turnover(byte[] packet, uint sequence) {
        // Every packet replaces exactly its oldest ID. Force a fresh end each
        // time: measuring the same already-latched packet would skip mutations.
        uint fresh = EndedShotsPerSlotCapacity + sequence;
        Put(packet, 8, sequence);
        Row(packet, 0, fresh);
        Row(packet, 1, fresh);
        Row(packet, 2, sequence);
        PlayerShotProductionEntry.AdmittedRows mask;
        Check(HandlePlayerShotEnds(packet, out mask) && mask.Test(0) && !mask.Test(1) && !mask.Test(2),
            "new, duplicate, or pre-packet oldest misclassified");
        Check(notifications == sequence && lastKey == PlayerShotKey(1, fresh)
            && endedTeammateShotsBySlot[1].order.Peek() == sequence + 1, "wrong end applied");
    }
    void Warm() {
        Fill();
        var packet = Ends(3);
        const int warmup = 512, iterations = 8192;
        for (uint i = 1; i <= warmup; i++) Turnover(packet, i);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (uint i = 1; i <= iterations; i++) Turnover(packet, warmup + i);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Console.WriteLine("R37A warm iterations={0} allocated={1} B", iterations, bytes);
        Check(bytes == 0, "warm path allocated");
    }
    public static void Run() {
        Check(MaxPeers == 3, "peer limit drift");
        Check(Revision == 255 && CompatibilityRevision == 414 && PluginVersion == "0.414.0", "protocol drift");
        new EtgMultiplayerPlugin().MaximumPacket();
        new EtgMultiplayerPlugin().Warm();
        Console.WriteLine("R37A failures=0 wire={0} compat={1} maxRows=240 admitted=235", Revision, CompatibilityRevision);
    }
}
}
'@
# Actual lease policy and type aliases, up to the first non-receive operation.
$cs += [Environment]::NewLine + 'namespace EtgMultiplayer {' + [Environment]::NewLine
$cs += Slice $lease 'using Lease =' 'namespace EtgMultiplayer'
$cs += (Slice $lease 'internal static class PlayerShotLeasePolicy' 'internal static void RetirePlayerShotPeer(') + '} }'
# Include the production shape and its wire pins; keep per-row instrumentation in its namespace.
$shapeIndex = New-TestInputIndex -SourceFiles @((Get-TestInputPlainItem $sourcePaths['PlayerShotShapeWire.cs']).FullName)
$cs += [Environment]::NewLine + 'namespace EtgMultiplayer {' + [Environment]::NewLine
$cs += (Get-TestMember -Index $shapeIndex -Id 'T:EtgMultiplayer.PlayerShotShapeWire').Source + [Environment]::NewLine
$cs += 'internal static class WireProtocol {' + [Environment]::NewLine
foreach ($pin in 'Magic','Revision') { $cs += (Get-TestMember -Index $index -TypeName $wire -Kind Field -Name $pin).Source + [Environment]::NewLine }
$cs += '} }' + [Environment]::NewLine
$cs += [Environment]::NewLine + [IO.File]::ReadAllText((SourcePath 'PlayerShotLifecycleCountersCore'))
Add-Type -TypeDefinition $cs -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649,0169,0414'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
