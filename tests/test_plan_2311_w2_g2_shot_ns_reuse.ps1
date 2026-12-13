#requires -Version 7.0
$ErrorActionPreference = 'Stop'
function Read-Source([string]$file) {
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot "../src/$file")).Replace([string][char]13, '')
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
$code = 'using System.Collections.Generic; using EtgMultiplayer; using PeerHandle = System.Int32;' + [char]10 + $wire + [char]10
$code += @'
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
        public uint id;
        public ushort template, spriteId;
        public byte module, variant, flags, kind = 2;
        public Vec position, velocity, scale;
        public float angle;
    }
    class PlayerShot {
        public PlayerShotOwnerLease ownerLease;
        public NetworkProjectile frame = new NetworkProjectile();
        public Color color;
        public float height;
        public bool shell = true;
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
    long playerShotModelEncodeTicks, playerShotFramesSent, playerShotEndsSent, playerShotReplayFramesSent;
    bool IsFinite(float n) { return !float.IsInfinity(n) && !float.IsNaN(n); }
    bool RemoteIdentityAdmitted(int slot, uint b, Peer peer) { return true; }
    uint LocalOriginBinding() { return binding; }
    bool LocalVitalsReady() { return true; }
    bool PlayerShotTrackedByWorld(Projectile p) { return false; }
    void LogBeginCaptureReject(string reason, Projectile p) { }
    void RefreshPlayerShotCaptureBudget() { }
    Peer FindPeerBySlot(int slot) { Peer peer; peers.TryGetValue(slot, out peer); return peer; }
    bool PlayerShotOwnerCurrent(PlayerShotOwnerLease o) { return o != null; }
    uint SourceMillisNow() { return 99; }
    float PlayerShotModelNextInterval(PlayerShotProductionEntry e, int count) { return .05f; }
    void PlayerShotModelNoteBatchSent(List<PlayerShotProductionEntry> batch, float now, int length) { }
    void ShotDropLog(string label, string msg) { }
    enum SendResult { Sent, WouldBlock, NotConnected, Dropped }
    static class WireProtocol { public const byte ScopeFloor = 1; }
    static class EnvelopeCodec {
        public static int rented;
        public static byte[] RentForSend(byte[] b, int n, byte scope, ushort f, uint epoch, Guid session, uint binding) {
            byte[] copy = new byte[n]; Array.Copy(b, copy, n); rented++; return copy;
        }
        public static void ReturnAfterSend(byte[] b) { rented--; }
    }
    int builds;
    readonly List<byte[]> sent = new List<byte[]>();
    Func<int, SendResult> callback;
    SendResult TrySendTo(byte[] data, int handle) {
        sent.Add(data);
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
$code += Slice $p 'private const int PlayerShotProductionCapacity' 'private void RefreshPlayerShotCaptureBudget('
$code += Member $p 'private bool BeginPlayerShotCapture('
$code += Member $p 'private static bool PlayerShotPeerUnchanged('
$code += Member $p 'private bool PlayerShotTargetIdentityCurrent('
$code += Member $p 'private bool PlayerShotProductionEntryCurrent('
$code += Slice $p 'private bool PlayerShotTargetCurrent(' 'private byte[] BuildPlayerShotProductionBatch('
$builder = Member $p 'private byte[] BuildPlayerShotProductionBatch('
$code += $builder.Insert($builder.IndexOf('{') + 1, ' builds++;')
$code += Member $p 'private void FlushPlayerShotProduction('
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
        IsClient = true; hosting = false; playerShotAcceptedRecipients[0] = live;
        Check(PreparePlayerShotProduction() && playerShotAcceptedRecipients[0] == live, "client active");
        nextPlayerShotId = 321; peers[0].connectionGeneration++;
        Check(PreparePlayerShotProduction() && nextPlayerShotId == 321, "client reconnect");
        mySlot++;
        Check(PreparePlayerShotProduction() && nextPlayerShotId == 0, "client slot");
        sessionStarted = false; ClearPlayerShotProduction();
        Check(playerShotAcceptedRecipients[0] == null && playerShotProductionContext == null, "client leave");
    }
    void Seed(int count, bool relay) {
        var owner = relay ? new PlayerShotOwnerLease { slot = 3, binding = 5, floor = 1, epoch = 1 } : localPlayerShotOwner;
        for (int i = 1; i <= count; i++) {
            var entry = new PlayerShotProductionEntry { key = (uint)i, id = (uint)i, version = 1, sampleMillis = 1234,
                context = playerShotProductionContext, owner = owner, slot = owner.slot, relaySequence = 42 };
            if (relay) {
                entry.origin = playerShotAcceptedRecipients[2];
                entry.record = new byte[PlayerShotRecordSize];
                ProjectileWire.WriteUInt32(entry.record, 0, entry.id);
                entry.record[8] = CompatShotShell.Kind;
            } else {
                entry.local = new PlayerShot { ownerLease = owner };
                entry.local.frame.id = entry.id;
            }
            for (int j = 0; j < (relay ? 2 : 3); j++) entry.AddTarget(new PlayerShotProductionTarget(playerShotAcceptedRecipients[j].route));
            playerShotProduction[entry.key] = entry;
            playerShotWindowScratch.Add(entry);
        }
    }
    void Flush() {
        FlushPlayerShotProduction(playerShotWindowScratch);
        Check(EnvelopeCodec.rented == 0, "send pool release");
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
    public static void Run() {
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
                var last = p.playerShotWindowScratch[1];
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
        var entry = p.playerShotWindowScratch[0];
        Check(p.builds == 1 && p.playerShotProductionWouldBlock == 1 && p.playerShotProductionSendFailures == 1 &&
            p.playerShotFramesSent == 1 && !entry.GetTarget(0).birthSent && !entry.GetTarget(1).birthSent &&
            entry.GetTarget(2).birthSent, "send accounting");
        p = new Shot2311G2();
        p.Seed(1, false);
        p.callback = delegate(int h) { p.ClearPlayerShotProduction(); return SendResult.Sent; };
        p.Flush();
        Check(p.sent.Count == 1 && !p.playerShotWindowScratch[0].GetTarget(0).birthSent &&
            p.playerShotPreviousBatchEntries[0] == null, "callback invalidation");
        p = new Shot2311G2();
        p.Seed(1, false);
        p.playerShotWindowScratch[0].ended = true;
        p.Flush();
        Check(p.builds == 3 && p.playerShotEndsSent == 3 && p.sent[2].Length == 28 &&
            p.sent[2][4] == MsgPlayerShotEnds, "end records are not cached");
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
[Shot2311G2]::Run()
'PASS #2311 G2: value-only namespace, reconnect/exhaustion, stale recipients, fanout reuse and invalidation'
