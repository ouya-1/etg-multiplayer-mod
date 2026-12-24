#requires -Version 7.0
# Compile the production end handler, per-slot latch, row mask and lease checks in
# memory. The host, logging, transport and Unity visual/observer callbacks are fixtures.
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
$leaseHost = [IO.File]::ReadAllText((SourcePath 'BigShotgun'))
$index = New-TestInputIndex -SourceFiles @((SourcePath 'Protocol'), (SourcePath 'Mod'), (SourcePath 'BigShotgun'),
    (SourcePath 'ProjectileWire'), (SourcePath 'PlayerShotProduction'), (SourcePath 'Weapons'), (SourcePath 'Transport'))
$wire = 'EtgMultiplayer.WireProtocol'
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'

$cs = @'
using System;
using System.Collections.Generic;
using EtgMultiplayer;
namespace EtgMultiplayer {
using Port = EtgMultiplayer.EtgMultiplayerPlugin.PlayerShotProductionPort;
internal struct PeerHandle {}
public sealed class EtgMultiplayerPlugin {
'@
$cs += (Get-TestMember -Index $index -TypeName $wire -Kind Field -Name Revision).Source
$cs += (Get-TestMember -Index $index -TypeName $wire -Kind Field -Name CompatibilityRevision).Source
$cs += (Get-TestMember -Index $index -TypeName $plugin -Kind Field -Name PluginVersion).Source
$cs += (Get-TestMember -Index $index -TypeName $plugin -Kind Field -Name MaxPeers).Source
$cs += (Get-TestMember -Index $index -TypeName $plugin -Kind Field -Name Magic).Source
$cs += (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.PlayerShotProductionFlow.PlayerShotProductionCapacity').Source
$cs += 'class PlayerShotProductionEntry {'
$cs += (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.PlayerShotProductionFlow.Entry.AdmittedRows').Source
$cs += '}'
# Use the real receive-side port, lease storage and forwarding methods on their host.
$cs += (Slice $leaseHost 'internal struct PlayerShotLeasePort' 'internal uint LocalBinding()') + '}'
$cs += (Get-TestMember -Index $index -TypeName $plugin -Kind Property -Name ShotLeasePort).Source
$cs += Slice $leaseHost 'private const int PlayerShotHeaderSize =' 'private void RetirePlayerShotOwner('
$cs += Slice $leaseHost 'private static void WritePlayerShotHeader(' 'private byte[] BuildPlayerShotEndsPacket('
$cs += Slice $shots 'private const byte MsgPlayerShots =' 'private const byte PlayerShotTerminalReplay ='
$cs += Slice $shots 'private const int TeammateShotCapacity =' 'private readonly Queue<GameObject> deferredShotDestroyQueue'
$cs += Slice $shots 'private static SlotEndedShots[] CreateEndedTeammateShotsBySlot(' 'private void ClearEndedTeammateShotsForSlot('
$cs += Slice $shots 'private static ulong PlayerShotKey(' 'private static tk2dBaseSprite PlayerShotSprite('
$cs += Slice $shots 'private bool HandlePlayerShotEnds(' 'private void TickPlayerShots('
# The flush body belongs to the flow; retain its real port calls to the fixture transport.
$flow = 'EtgMultiplayer.PlayerShotProductionFlow'
$cs += (New-TestProjection -Index $index -MemberIds @(
    "T:$flow.PendingPlayerShotEnd"
    "T:$flow.PlayerShotEndQueue"
    "F:$flow.PlayerShotEndBatchLimit"
    "F:$flow.playerShotEndScratch"
    "F:$flow.playerShotEndIndices"
    "F:$flow.playerShotEndBatchIds"
    "F:$flow.sendingPlayerShotEnds"
)).Code
foreach($name in 'SendPlayerShotEndBatch','SendPlayerShotEndBatchCore'){
    $cs += (Get-TestMember -Index $index -TypeName $flow -Kind Method -Name $name).Source
}
$port = "$plugin.PlayerShotProductionPort"
$cs += 'internal struct PlayerShotProductionPort {'
$cs += (New-TestProjection -Index $index -MemberIds @(
    "F:$port.host"
    "M:$port.#ctor(EtgMultiplayer.EtgMultiplayerPlugin)"
    "F:$port.PlayerShotHeaderSize"
    "F:$port.MsgPlayerShotEnds"
    "F:$port.ProjectileSnapshotInterval"
)).Code
foreach($name in 'BuildEnds','WriteHeader','Send','Drop','NoteEndsSent'){
    $cs += (Get-TestMember -Index $index -TypeName "$plugin+PlayerShotProductionPort" -Kind Method -Name $name).Source
}
$cs += '}'
$cs += @'
    const byte ProtocolRevision = Revision;
    internal class Peer {
        public bool playerShotShell;
        public uint originBinding = 11;
        public ushort floor;
        public int loadedFloor;
        public bool recoveryRequired, transportRecoveryPending;
    }
    readonly Peer[] senders = { null, new Peer(), new Peer(), new Peer() };
    readonly Guid wireSessionId = Guid.NewGuid();
    readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
    PeerHandle manualPeer;
    bool IsClient, ClientRecoveryBlocked, sessionStarted = true;
    int mySlot, myFloor, hostFloorCounter = 4;
    uint sessionEpoch = 1, currentEnvelopeBinding = 11;
    Peer FindPeerBySlot(int slot) { return slot > 0 && slot < senders.Length ? senders[slot] : null; }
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
    void ChallengeFriendlyFireVisualEnded(ulong key) { notifications++; lastKey = key; if (nestedPacket != null) { var p = nestedPacket; nestedPacket = null; Check(HandlePlayerShotEnds(p), "nested end"); } }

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
    }
    // Count production row decoding, excluding fixed header reads. A previous-row
    // scan incurs 28,680 extra reads per full packet even though its mask is correct.
    internal static class BitConverter {
        public static int reads;
        public static byte[] GetBytes(uint value) { return System.BitConverter.GetBytes(value); }
        public static byte[] GetBytes(int value) { return System.BitConverter.GetBytes(value); }
        public static uint ToUInt32(byte[] data, int offset) {
            if (offset >= PlayerShotHeaderSize) reads++;
            return System.BitConverter.ToUInt32(data, offset);
        }
        public static int ToInt32(byte[] data, int offset) {
            return System.BitConverter.ToInt32(data, offset);
        }
    }
    void Burst(byte[] packet, uint sequence) {
        // Same 240 IDs across senders, fresh every iteration to force full commits.
        uint first = (sequence - 1) * 240 + 1;
        Put(packet, 8, sequence);
        for (int i = 0; i < 240; i++) Row(packet, i, first + (uint)i);
        BitConverter.reads = 0;
        int before = notifications;
        for (byte slot = 1; slot <= 3; slot++) {
            packet[5] = slot;
            PlayerShotProductionEntry.AdmittedRows mask;
            Check(HandlePlayerShotEnds(packet, out mask), "valid burst rejected");
            for (int i = 0; i < 240; i++) Check(mask.Test(i), "lost distinct end");
            Check(lastKey == PlayerShotKey(slot, first + 239), "wrong last callback");
        }
        Check(notifications - before == 720, "wrong burst callback count");
        Check(BitConverter.reads == 1440, "expected one admission and one commit read per row");
    }
    void Warm() {
        var packet = Ends(240);
        const int warmup = 128, iterations = 5000;
        for (uint i = 1; i <= warmup; i++) Burst(packet, i);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (uint i = 1; i <= iterations; i++) Burst(packet, warmup + i);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Console.WriteLine("R40B warm iterations={0} senders=3 rows=240 reads/burst={1} allocated={2} B",
            iterations, BitConverter.reads, bytes);
        Check(bytes == 0, "warm path allocated");
    }
    class PlayerShotProductionTarget { public Peer peer = new Peer(); public PeerHandle handle; }
    readonly object playerShotProductionContext = new object();
    const float ProjectileSnapshotInterval = 0.05f;
    readonly byte[] playerShotBatchBuffer = new byte[1024];
    long playerShotProductionSendFailures, playerShotProductionWouldBlock, playerShotEndsSent;
    static class WireProtocol { public const int ScopeFloor = 1; /*WIRE_MAX_PEERS*/ }
    static class EnvelopeCodec {
        public static byte[] RentForSend(byte[] a, int n, int scope, ushort floor, uint epoch, Guid session, uint binding) {
            Check(n == PlayerShotHeaderSize + 4 * a[6], "wire size");
            return a;
        }
        public static void ReturnAfterSend(byte[] a) {}
    }
    byte[] BuildPlayerShotEndsPacket(List<uint> ids, PlayerShotOwnerLease lease, byte[] a) {
        throw new Exception("expected relay");
    }
    bool PlayerShotProductionContextCurrent(Port port, object c) { return true; }
    bool PlayerShotTargetIdentityCurrent(Port port, PlayerShotProductionTarget t) { return true; }
    bool PlayerShotEndOwnerCurrent(Port port, PendingPlayerShotEnd e) { return true; }
    bool SendPlayerShotEndBatch(PlayerShotEndQueue q, int first, float now) {
        return SendPlayerShotEndBatch(new Port(this), q, first, now);
    }
    void ShotDropLog(string tag, string why) { throw new Exception(why); }
    internal enum SendResult { Sent, WouldBlock, NotConnected }
    PlayerShotEndQueue nested;
    bool block;
    SendResult TrySendTo(byte[] a, PeerHandle h) {
        if (nested != null) {
            var saved = nested;
            nested = null;
            Check(!SendPlayerShotEndBatch(saved, 0, 20), "nested flush must defer");
        }
        return block ? SendResult.WouldBlock : SendResult.Sent;
    }
    byte[] nestedPacket;
    void NestedAdmission() {
        var outer = Ends(3);
        Row(outer, 0, 9); Row(outer, 1, 10); Row(outer, 2, 9);
        nestedPacket = Ends(1); Row(nestedPacket, 0, 15);
        PlayerShotProductionEntry.AdmittedRows mask;
        Check(HandlePlayerShotEnds(outer, out mask) && mask.Test(0) && mask.Test(1) && !mask.Test(2)
            && notifications == 3 && IsTeammateShotEnded(1, 15), "reentrant receive");
    }
    void RepeatedQueue() {
        var q = new PlayerShotEndQueue { destination = new PlayerShotProductionTarget() };
        var item = new PendingPlayerShotEnd {
            owner = new PlayerShotOwnerLease(), origin = new PlayerShotProductionTarget(), id = UInt32.MaxValue
        };
        for (int i = 0; i < PlayerShotProductionCapacity; i++) q.rows.Add(item);
        item.sequence = 1;
        q.rows[0] = item;
        item.sequence = 0; item.neutralShell = true;
        q.rows[1] = item;
        item.neutralShell = false; item.nextAttemptAt = 10;
        q.rows[2] = item;
        Check(SendPlayerShotEndBatch(q, 200, 1), "wrapped batch");
        Check(playerShotBatchBuffer[6] == 1 && System.BitConverter.ToUInt32(playerShotBatchBuffer,
            PlayerShotHeaderSize) == UInt32.MaxValue, "duplicate queue not coalesced");
        for (int i = 0; i < q.rows.Count; i++)
            Check(q.rows[i].sent == (i >= 3), "eligible queue indices");
    }
    void Outgoing() {
        var q = new PlayerShotEndQueue { destination = new PlayerShotProductionTarget() };
        var owner = new PlayerShotOwnerLease { slot = 2, floor = 4, binding = 11 };
        var item = new PendingPlayerShotEnd { owner = owner, origin = new PlayerShotProductionTarget(),
            sequence = 0x11223344, sampleMillis = 0x89ABCDEF };
        for (uint id = 1; id <= 241; id++) {
            item.id = id;
            q.rows.Add(item);
            if (id == 1) q.rows.Add(item);
        }
        nested = q;
        Check(SendPlayerShotEndBatch(q, 0, 1), "send failed");
        Check(playerShotBatchBuffer[6] == 240 && playerShotEndsSent == 240, "expected 240 unique IDs");
        Check(System.BitConverter.ToUInt32(playerShotBatchBuffer, 0) == Magic
            && playerShotBatchBuffer[4] == MsgPlayerShotEnds && playerShotBatchBuffer[5] == 2
            && playerShotBatchBuffer[7] == Revision
            && System.BitConverter.ToUInt32(playerShotBatchBuffer, 8) == item.sequence
            && System.BitConverter.ToInt32(playerShotBatchBuffer, 12) == owner.floor
            && System.BitConverter.ToUInt32(playerShotBatchBuffer, 16) == owner.binding
            && System.BitConverter.ToUInt32(playerShotBatchBuffer, 20) == item.sampleMillis, "relayed end header");
        for (int i = 0; i < 240; i++) {
            Check(System.BitConverter.ToUInt32(playerShotBatchBuffer, PlayerShotHeaderSize + 4*i) == i+1, "wire order");
            Check(q.rows[i].sent, "unacknowledged selected row");
        }
        Check(q.rows[240].sent && !q.rows[241].sent, "wrong selected indices");
        block = true;
        Check(!SendPlayerShotEndBatch(q, 241, 1) && !q.rows[241].sent, "blocked send committed");
        block = false;
        q.rows.RemoveAt(241);
        q.rows.RemoveAt(1);
        for (int i = 0; i < 128; i++) Check(SendPlayerShotEndBatch(q, 0, 2+i), "send warmup");
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 5000; i++) {
            Check(SendPlayerShotEndBatch(q, 0, 200+i) && playerShotBatchBuffer[6] == 240, "send warm loop");
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Console.WriteLine("R40B send iterations=5000 rows=240 allocated={0} B", bytes);
        Check(bytes == 0, "send allocated");
    }
    public static void Run() {
        Check(MaxPeers == 3, "peer limit drift");
        Check(Revision == 255 && CompatibilityRevision == 414 && PluginVersion == "0.414.0", "protocol drift");
        new EtgMultiplayerPlugin().NestedAdmission();
        new EtgMultiplayerPlugin().RepeatedQueue();
        new EtgMultiplayerPlugin().Outgoing();
        new EtgMultiplayerPlugin().MaximumPacket();
        new EtgMultiplayerPlugin().Warm();
        Console.WriteLine("R40B failures=0 wire={0} compat={1} maxRows=240 admitted=235", Revision, CompatibilityRevision);
    }
}
}
'@
# Both owners use the counting BitConverter: moving row reads must not hide a rescan.
$cs += [Environment]::NewLine + 'namespace EtgMultiplayer {' + [Environment]::NewLine
$cs += 'using BitConverter = EtgMultiplayer.EtgMultiplayerPlugin.BitConverter;' + [Environment]::NewLine
$cs += Slice $lease 'using Lease =' 'namespace EtgMultiplayer'
$cs += Slice $lease 'internal static class PlayerShotLeasePolicy' 'internal static void RetirePlayerShotPeer('
$cs += Slice $lease 'internal static void WritePlayerShotHeader(' 'internal static byte[] BuildPlayerShotEndsPacket('
$cs += '}'
$cs += 'internal static class ProjectileWire {'
$cs += (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.ProjectileWire' -Kind Method -Name WriteUInt32).Source
$cs += '}'
$cs += '}'
# Include the production shape and its wire pins; keep per-row instrumentation in its namespace.
$shapeIndex = New-TestInputIndex -SourceFiles @((Get-TestInputPlainItem $sourcePaths['PlayerShotShapeWire.cs']).FullName)
$cs += [Environment]::NewLine + 'namespace EtgMultiplayer {' + [Environment]::NewLine
$cs += 'using BitConverter = EtgMultiplayer.EtgMultiplayerPlugin.BitConverter;' + [Environment]::NewLine
$cs += (Get-TestMember -Index $shapeIndex -Id 'T:EtgMultiplayer.PlayerShotShapeWire').Source + [Environment]::NewLine
$cs += 'internal static class WireProtocol {' + [Environment]::NewLine
foreach ($pin in 'Magic','Revision') { $cs += (Get-TestMember -Index $index -TypeName $wire -Kind Field -Name $pin).Source + [Environment]::NewLine }
$cs += '} }' + [Environment]::NewLine
$cs += [Environment]::NewLine + [IO.File]::ReadAllText((SourcePath 'PlayerShotLifecycleCountersCore'))
$cs = $cs.Replace('/*WIRE_MAX_PEERS*/',(Get-TestMember -Index $index -TypeName $wire -Kind Field -Name MaxPeers).Source)
Add-Type -TypeDefinition $cs -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649,0169,0414'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
