#requires -Version 7.0
$ErrorActionPreference = 'Stop'
function Resolve-GameplaySourceLeaf([string]$directory,[string]$leaf) {
    if ($leaf -notmatch '^EtgMultiplayer[A-Za-z0-9_]+\.cs$') { throw "Unexpected source leaf: $leaf" }
    $hit = @(Get-ChildItem -LiteralPath $directory -File -Recurse -Filter $leaf |
        Where-Object { $_.Name -ceq $leaf -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })
    if ($hit.Count -ne 1) { throw "Expected one current source $leaf; found $($hit.Count)" }
    $hit[0].FullName
}

function Read-Source([string]$file) {
    [IO.File]::ReadAllText((Resolve-GameplaySourceLeaf (Join-Path $PSScriptRoot "../../../src") $file)).Replace([string][char]13, '')
}
function Slice([string]$source, [string]$start, [string]$stop) {
    $i = $source.IndexOf($start, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing: $start" }
    $j = $source.IndexOf($stop, $i + $start.Length, [StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing: $stop" }
    $source.Substring($i, $j - $i)
}
function Member([string]$source, [string]$start) {
    (Slice $source $start ([string][char]10 + '        }')) + [char]10 + '        }' + [char]10
}
$p = Read-Source 'EtgMultiplayerPlayerShotProduction.cs'
$l = Read-Source 'EtgMultiplayerPlayerShotLease.cs'
$s = Read-Source 'EtgMultiplayerPlayerShots.cs'
$wire = Read-Source 'EtgMultiplayerProjectileWire.cs'
$visual = Read-Source 'EtgMultiplayerBigShotgunPresentation.cs'
$visualWire = Read-Source 'EtgMultiplayerBigShotgunWire.cs'
$code = 'using System.Collections.Generic; using EtgMultiplayer; using PeerHandle = System.Int32; using EtgMultiplayerPlugin = Shot2311G2;' + [char]10 + $wire + [char]10
$code += $visualWire.Substring($visualWire.IndexOf('namespace EtgMultiplayer')) + [char]10
$code += @'
namespace EtgMultiplayer {
    internal static class WireProtocol { public const uint Magic = 123; public const byte ScopeFloor = 1; }
}
public class Shot2311G2
{
    const int MaxPeers = 3, PlayerShotRecordSize = 52;
    const uint Magic = 123;
    const byte MsgPlayerShots = 0x77, MsgPlayerShotEnds = 0x78, ProtocolRevision = 135, PlayerShotTerminalReplay = 16;
    const float ProjectileSnapshotInterval = .05f;
    class Peer {
        public int handle, assignedSlot;
        public uint originBinding = 1, connectionGeneration = 1;
        public Guid participantId = Guid.NewGuid();
        public bool playerShotShell = true, recoveryRequired, transportRecoveryPending;
    }
    class PlayerController { }
    class GameManager {
        public static bool HasInstance = true;
        public static GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    class Projectile { public PlayerController Owner = GameManager.Instance.PrimaryPlayer; }
    struct LinearShotModel { }
    enum PlayerShotSendDecision { None, Correction }
    static class PlayerShotModel { public static bool Diag; }
    static class Time { public static float unscaledTime = 10f; }
    static class AllocA1Pilot {
        public const int PlayerShotWireBit = 1;
        public static bool Legacy(int bit) { return false; }
    }
    static class CompatShotShell {
        public const byte Kind = 5, ChargedArt = 32;
        public static byte ArtKind(byte kind, ushort template, byte flags) { return 1; }
    }
    struct Vec { public float x, y, z; }
    struct Color { public byte r, g, b, a; }
    class NetworkProjectile {
        public Projectile projectile;
        public uint id;
        public ushort template, spriteId;
        public byte module, variant, flags, kind = 2;
        public Vec position, velocity, scale;
        public float angle;
    }
    class PlayerShot {
        public ulong productionLease;
        public PlayerShotOwnerLease ownerLease;
        public NetworkProjectile frame = new NetworkProjectile();
        public Color color;
        public float height;
        public bool shell = true;
    }
    static void ResetTeammateShot(PlayerShot shot, PlayerShotOwnerLease owner, int calibration, bool local) {
        shot.productionLease = 0; shot.ownerLease = null; shot.frame.projectile = null;
    }
    readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>(), remotePlayers = new Dictionary<int, Peer>();
    readonly Dictionary<Projectile, PlayerShot> localPlayerShots = new Dictionary<Projectile, PlayerShot>();
    readonly List<PlayerShot> pendingPlayerShotReplays = new List<PlayerShot>();
    readonly List<uint> pendingPlayerShotEnds = new List<uint>();
    bool IsClient, sessionStarted = true, hosting = true, settlementFinalized, gameOverRequested, ClientRecoveryBlocked;
    bool TransportReady = true;
    Guid wireSessionId = Guid.NewGuid(), participantId = Guid.NewGuid();
    uint sessionEpoch = 1, binding = 17, nextPlayerShotId, playerShotSequence;
    int myFloor = 1, mySlot = 1, hostFloorCounter = 1, manualPeer;
    float playerShotTimer;
    long playerShotModelScanTicks, playerShotModelEncodeTicks, playerShotFramesSent, playerShotEndsSent, playerShotReplayFramesSent;
    bool IsFinite(float n) { return !float.IsInfinity(n) && !float.IsNaN(n); }
    bool RemoteIdentityAdmitted(int slot, uint b, Peer peer) { return true; }
    uint LocalOriginBinding() { return binding; }
    bool LocalVitalsReady() { return true; }
    bool PlayerShotTrackedByWorld(Projectile p) { return false; }
    void LogBeginCaptureReject(string reason, Projectile p) { }
    void RefreshPlayerShotCaptureBudget() { }
    void ProcessPlayerShotCaptureCandidates() { }
    void RescanPlayerShotCandidates() { }
    bool UpdatePlayerShotProductionEntry(PlayerShotProductionEntry.EntryTicket ticket) {
        return ticket.Matches(this) && PlayerShotProductionEntryCurrent(ticket.entry);
    }
    Peer FindPeerBySlot(int slot) { Peer peer; peers.TryGetValue(slot, out peer); return peer; }
    bool PlayerShotOwnerCurrent(PlayerShotOwnerLease o) { return o != null; }
    uint SourceMillisNow() { return 99; }
    float PlayerShotModelNextInterval(PlayerShotProductionEntry e, int count) { return .05f; }
    void PlayerShotModelNoteBatchSent(List<PlayerShotProductionEntry> batch, float now, int length) { }
    void ShotDropLog(string label, string msg) { }
    enum SendResult { Sent, WouldBlock, NotConnected, Dropped, BufferConsumed }
    static class EnvelopeCodec {
        public static int rented;
        public static byte[] Write(byte[] b, byte scope, ushort f, uint epoch, Guid session, uint binding) { return b; }
        public static byte[] RentForSend(byte[] b, int n, byte scope, ushort f, uint epoch, Guid session, uint binding) {
            byte[] copy = new byte[n]; Array.Copy(b, copy, n); rented++; return copy;
        }
        public static void ReturnAfterSend(byte[] b) { rented--; }
    }
    int builds;
    readonly List<byte[]> sent = new List<byte[]>();
    readonly List<int> handles = new List<int>();
    Func<int, SendResult> callback;
    SendResult TrySendTo(byte[] data, int handle) {
        sent.Add(data);
        handles.Add(handle);
        return callback == null ? SendResult.Sent : callback(handle);
    }
'@
$code += [char]10
$code += Slice $l 'private const int PlayerShotHeaderSize' 'private static bool IsCompletePlayerShotPacket('
$code += Member $l 'private bool PrepareLocalPlayerShotOwner('
$code += Member $l 'private byte[] BuildPlayerShotHeader('
$code += Member $l 'private static void WritePlayerShotHeader('
$code += Member $l 'private byte[] BuildPlayerShotEndsPacket('
$code += Member $s 'private byte[] BuildPlayerShotPacket('
$code += Member $s 'private static ulong PlayerShotKey('
$code += Member $visual 'private sealed class BigShotgunVisualSend'
$code += Slice $visual 'private readonly Dictionary<ulong, BigShotgunVisualSend>' 'private readonly List<Transform>'
$code += Slice $visual 'private void FlushBigShotgunVisualSends(' 'private void HandleBigShotgunVisual('
$code += Slice $p 'private const int PlayerShotProductionCapacity' 'private void RefreshPlayerShotCaptureBudget('
$code += Member $p 'private bool BeginPlayerShotCapture('
$code += Member $p 'private PlayerShotProductionTarget CapturePlayerShotTarget('
$code += Member $p 'private bool AddPlayerShotProduction('
$code += Member $p 'private void RemovePlayerShotProduction('
$code += Member $p 'private static bool PlayerShotPeerUnchanged('
$code += Member $p 'private bool PlayerShotTargetIdentityCurrent('
$code += Member $p 'private bool PlayerShotProductionEntryCurrent('
$code += Slice $p 'private bool PlayerShotTargetCurrent(' 'private byte[] BuildPlayerShotProductionBatch('
$builder = Member $p 'private byte[] BuildPlayerShotProductionBatch('
$code += $builder.Insert($builder.IndexOf('{') + 1, ' builds++;')
$code += Member $p 'private void FlushPlayerShotProduction('
$code += Member $p 'private void TickPlayerShotProduction('
$code += @'
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
    Shot2311G2() {
        for (int i = 0; i <= MaxPeers; i++) {
            var peer = new Peer { assignedSlot = i, handle = i };
            peers[i] = peer;
            if (i == 0) remotePlayers[0] = peer;
            else playerShotAcceptedRecipients[i-1] = new PlayerShotProductionTarget(new PlayerShotRoute(peer, null));
        }
        nextPlayerShotId = 321;
        Check(PreparePlayerShotProduction() && nextPlayerShotId == 321, "initial watermark");
    }
    void ResetChecks() {
        var type = typeof(PlayerShotIdNamespace);
        Check(type.IsValueType && type.GetFields().Length == 6, "namespace shape");
        foreach (var field in type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            Check(field.FieldType == typeof(Guid) || field.FieldType.IsPrimitive, "retained reference " + field.Name);
        var live = playerShotAcceptedRecipients[0];
        peers[2].connectionGeneration++;
        peers.Remove(3);
        ClearPlayerShotProduction();
        Check(playerShotAcceptedRecipients[0] == live && playerShotAcceptedRecipients[1] == null &&
            playerShotAcceptedRecipients[2] == null, "active, replaced and disconnected peers");
        playerShotLifetime = new object();
        GameManager.Instance.PrimaryPlayer = new PlayerController();
        Check(PreparePlayerShotProduction() && nextPlayerShotId == 321, "same namespace");
        nextPlayerShotId = uint.MaxValue;
        ClearPlayerShotProduction();
        PlayerShotProductionContext context;
        Check(!BeginPlayerShotCapture(new Projectile(), out context) && playerShotIdExhausted == 1 &&
            nextPlayerShotId == uint.MaxValue, "exhaustion");
        hostFloorCounter++;
        Check(PreparePlayerShotProduction() && nextPlayerShotId == 0 && playerShotAcceptedRecipients[0] == live, "floor");
        nextPlayerShotId = 321; sessionStarted = false;
        ClearPlayerShotProduction();
        Check(playerShotAcceptedRecipients[0] == null && !PreparePlayerShotProduction(), "host leave");
        sessionStarted = true;
        Check(PreparePlayerShotProduction() && nextPlayerShotId == 321, "reconnect");
        binding++;
        Check(PreparePlayerShotProduction() && nextPlayerShotId == 0, "binding change");
        nextPlayerShotId = 7; sessionEpoch++;
        Check(PreparePlayerShotProduction() && nextPlayerShotId == 0, "epoch change");
        nextPlayerShotId = 8; wireSessionId = Guid.NewGuid();
        Check(PreparePlayerShotProduction() && nextPlayerShotId == 0, "session change");
        IsClient = true; hosting = false;
        Check(PreparePlayerShotProduction() && playerShotAcceptedRecipients[0] == null
            && PlayerShotTargetIdentityCurrent(playerShotProductionContext.hostTarget), "client transition prunes host recipients");
        playerShotAcceptedRecipients[0] = live;
        Check(PreparePlayerShotProduction() && playerShotAcceptedRecipients[0] == live, "client active");
        nextPlayerShotId = 321; peers[0].connectionGeneration++;
        Check(PreparePlayerShotProduction() && nextPlayerShotId == 321, "client reconnect");
        mySlot++;
        Check(PreparePlayerShotProduction() && nextPlayerShotId == 0, "client slot");
        sessionStarted = false; ClearPlayerShotProduction();
        Check(playerShotAcceptedRecipients[0] == null && playerShotProductionContext == null, "client leave");
    }
    void Seed(int count, bool relay) {
        var owner = relay ? new PlayerShotOwnerLease { owner = peers[3], slot = 3, binding = 1, floor = 1, epoch = 1 } : localPlayerShotOwner;
        for (int i = 1; i <= count; i++) {
            var entry = productionPool.Reserve(PlayerShotKey(owner.slot, (uint)i), !relay);
            Check(entry != null, "reserve");
            entry.id = (uint)i; entry.version = 1; entry.sampleMillis = 1234;
            entry.context = playerShotProductionContext; entry.owner = owner;
            entry.slot = owner.slot; entry.relaySequence = 42;
            if (relay) {
                entry.origin = playerShotAcceptedRecipients[2];
                entry.hasRecord = true;
                ProjectileWire.WriteUInt32(entry.record, 0, entry.id);
                entry.record[8] = CompatShotShell.Kind;
            } else {
                entry.local.ownerLease = owner;
                entry.local.frame.projectile = new Projectile();
                entry.local.frame.id = entry.id;
            }
            for (int j = 0; j < (relay ? 2 : 3); j++) Check(entry.AddTarget(playerShotAcceptedRecipients[j]), "add recipient");
            Check(AddPlayerShotProduction(entry), "publish");
            productionPool.Unpin(entry.Ticket);
        }
    }
    void Flush() {
        TickPlayerShotProduction(.051f);
        Check(EnvelopeCodec.rented == 0 && playerShotWindowScratch.Count == 0 && !playerShotProductionActive,
            "send pool and window release");
    }
    void Fanout(int count, bool relay) {
        Seed(count, relay);
        playerShotSequence = uint.MaxValue - 1;
        Flush();
        Check(builds == 1 && sent.Count == (relay ? 2 : 3), "one serialization per fanout");
        for (int i = 0; i < sent.Count; i++) {
            byte[] data = sent[i];
            Check(data[6] == (count | (count > 1 ? 128 : 0)) && data[4] == MsgPlayerShots, "packed flag / count");
            Check(BitConverter.ToUInt32(data, 8) == (relay ? 42u : (i == 0 ? uint.MaxValue : (uint)i)) &&
                BitConverter.ToUInt32(data, 20) == 1234, "recipient sequence / sample");
            Check(data.Length == sent[0].Length && data.Length == (count == 1 ? 76 : 78 + (count - 1) * 4), "packet length");
            for (int k = 24; k < data.Length; k++) Check(data[k] == sent[0][k], "body mismatch");
        }
    }
'@
$code += [char]10
$code += @'
    void VisualPoseReplaced() {
        var owner = new PlayerShotOwnerLease { slot = 1, owner = peers[1], floor = 1, binding = 1, epoch = 1 };
        var frame = new BigShotgunFrame { Slot = 1, Id = 7, Sequence = 41, Floor = 1, Enemy = Guid.NewGuid() };
        ulong key = PlayerShotKey(frame.Slot, frame.Id);
        QueueBigShotgunVisual(frame, owner, false, peers[1]);
        var pending = bigShotgunVisualSends[key];
        callback = delegate(int h) {
            frame.End = true;
            frame.Sequence++;
            QueueBigShotgunVisual(frame, owner, false, peers[1]);
            FlushBigShotgunVisualSends(true);
            return SendResult.Sent;
        };
        FlushBigShotgunVisualSends(true);
        Check(sent.Count == 1 && handles[0] != 1 && sent[0][6] == 0 && BitConverter.ToUInt32(sent[0], 12) == 41,
            "old pose only; no recursive fanout");
        Check(bigShotgunVisualSends[key] == pending && pending.End && pending.Sequence == 42
            && pending.Targets.Count == 2 && pending.Targets[0].sentVersion == 0 && pending.Targets[1].sentVersion == 0,
            "pose receipt credited or retired the unsent end");
        callback = delegate(int h) { return h == 3 ? SendResult.WouldBlock : SendResult.Sent; };
        FlushBigShotgunVisualSends(true);
        Check(sent.Count == 3 && handles[1] != handles[2] && handles[1] != 1 && handles[2] != 1
            && bigShotgunVisualSends.ContainsKey(key), "blocked end must survive");
        foreach (var d in pending.Targets)
            Check(d.sentVersion == (d.slot == 3 ? 0u : 42u), "wrong recipient credited");
        callback = delegate(int h) { return SendResult.BufferConsumed; };
        FlushBigShotgunVisualSends(true);
        Check(sent.Count == 4 && handles[3] == 3 && !bigShotgunVisualSends.ContainsKey(key), "retry only blocked end");
        for (int i = 1; i < sent.Count; i++)
            Check(sent[i][6] == 1 && BitConverter.ToUInt32(sent[i], 12) == 42, "wrong end payload");
    }
    void VisualTargetRemoval() {
        var frame = new BigShotgunFrame { Id = 8, Sequence = 10, Floor = 1, Enemy = Guid.NewGuid() };
        ulong key = PlayerShotKey(frame.Slot, frame.Id);
        QueueBigShotgunVisual(frame, localPlayerShotOwner, true, null);
        var pending = bigShotgunVisualSends[key];
        callback = delegate(int h) {
            if (sent.Count == 1) peers.Remove(h);
            if (sent.Count == 3) {
                frame.End = true;
                frame.Sequence++;
                QueueBigShotgunVisual(frame, localPlayerShotOwner, true, null);
                Check(pending.Targets.Count == 3, "queue pruned under an outstanding index");
            }
            return SendResult.Sent;
        };
        FlushBigShotgunVisualSends(true);
        Check(sent.Count == 3 && pending.Targets[0].sentVersion == 0 && pending.Targets[1].sentVersion == 10
            && pending.Targets[2].sentVersion == 0 && bigShotgunVisualSends[key] == pending, "stale destination credit");
        callback = null;
        FlushBigShotgunVisualSends(true);
        Check(pending.Targets.Count == 2 && sent.Count == 5 && handles[3] != handles[4]
            && handles[3] != handles[0] && handles[4] != handles[0] && !bigShotgunVisualSends.ContainsKey(key),
            "survivors did not receive their own end");
        for (int i = 3; i < 5; i++)
            Check(sent[i][6] == 1 && BitConverter.ToUInt32(sent[i], 12) == 11, "survivor received stale pose");
    }
    public static void Run() {
        new Shot2311G2().VisualPoseReplaced();
        new Shot2311G2().VisualTargetRemoval();
        new Shot2311G2().ResetChecks();
        new Shot2311G2().Fanout(1, false);
        new Shot2311G2().Fanout(20, false);
        new Shot2311G2().Fanout(3, true);
        var p = new Shot2311G2();
        p.Seed(1, false);
        p.peers[2].playerShotShell = p.peers[3].playerShotShell = false;
        p.Flush();
        Check(p.builds == 2 && p.sent[0][32] == 5 && p.sent[1][32] == 2 && p.sent[2][32] == 2, "shell separation");
        p = new Shot2311G2();
        p.Seed(2, false);
        p.callback = delegate(int h) {
            if (h == 1) {
                var last = p.playerShotWindowScratch[1].entry;
                last.version++; last.local.frame.id = 91;
            }
            return SendResult.Sent;
        };
        p.Flush();
        Check(p.builds == 2 && BitConverter.ToUInt32(p.sent[1], 78) == 91, "second entry version changed");
        p = new Shot2311G2();
        p.Seed(2, false);
        p.callback = delegate(int h) {
            if (h == 1) p.playerShotWindowScratch.Reverse();
            return SendResult.Sent;
        };
        p.Flush();
        Check(p.builds == 2 && BitConverter.ToUInt32(p.sent[1], 24) == 2, "reference order changed");
        p = new Shot2311G2();
        p.Seed(1, false);
        p.callback = delegate(int h) {
            if (h == 1) return SendResult.WouldBlock;
            if (h == 2) throw new Exception("simulated send failure");
            return SendResult.Sent;
        };
        p.Flush();
        var entry = p.playerShotProductionHead;
        Check(p.builds == 1 && p.playerShotProductionWouldBlock == 1 && p.playerShotProductionSendFailures == 1 &&
            p.playerShotFramesSent == 1 && !entry.GetTarget(0).birthSent && !entry.GetTarget(1).birthSent &&
            entry.GetTarget(2).birthSent, "send accounting");
        p = new Shot2311G2();
        p.Seed(1, false);
        var held = p.playerShotProductionHead.Ticket;
        held.entry.pins++;
        p.callback = delegate(int h) { p.ClearPlayerShotProduction(); return SendResult.Sent; };
        p.Flush();
        Check(p.sent.Count == 1 && !held.Matches(p) && !held.entry.GetTarget(0).birthSent
            && p.playerShotPreviousBatchEntries[0].entry == null && held.entry.pins == 1, "callback invalidation");
        p.productionPool.Unpin(held);
        Check(p.productionPool.detachedEntries == 0, "callback leaked a pin");
        p = new Shot2311G2();
        p.Seed(1, false);
        p.playerShotProductionHead.ended = true;
        p.Flush();
        Check(p.builds == 3 && p.playerShotEndsSent == 3 && p.sent[2].Length == 28 &&
            p.sent[2][4] == MsgPlayerShotEnds, "end records are not cached");
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
[Shot2311G2]::Run()
'PASS #2311 G2: value-only namespace, reconnect/exhaustion, stale recipients, fanout reuse and invalidation'
'PASS WF-4: visual pose-to-end reentry, blocked retry and target removal during dispatch'
