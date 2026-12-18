#requires -Version 7.0
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$src = [IO.File]::ReadAllText((Resolve-EtgmSrc ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'EtgMultiplayerPlayerShotProduction.cs')).Replace("`r`n", "`n")
function Span([string]$start, [string]$stop) {
    $i = $src.IndexOf($start, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing start: $start" }
    $j = $src.IndexOf($stop, $i + $start.Length, [StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing end: $stop" }
    $src.Substring($i, $j - $i)
}
function Member([string]$start) { (Span $start "`n        }") + "`n        }`n" }
$remove = Member 'private void RemovePlayerShotProduction('
if ($remove -match '\b(?:for|foreach|while)\s*\(|(?:pendingPlayerShotReplays|replays)\s*\.\s*(?:Remove|IndexOf|FindIndex|Contains)\s*\(') { throw 'Linear retirement' }
$code = @'
using System;
using System.Collections.Generic;
using EtgMultiplayerPlugin = Shot2311G5;
public class Shot2311G5
{
    class PlayerController { }
    class PlayerShotOwnerLease { public object lifetime; }
    class Projectile { }
    class NetworkProjectile { public Projectile projectile; public uint id; }
    class PlayerShot {
        public NetworkProjectile frame;
        public ulong productionLease;
        public static int scans;
        public override bool Equals(object value) { scans++; return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    struct LinearShotModel { }
    enum PlayerShotSendDecision { None, Correction }
    struct PeerHandle { }
    class Peer {
        public PeerHandle handle;
        public int assignedSlot;
        public uint originBinding, connectionGeneration;
        public Guid participantId;
        public bool playerShotShell, recoveryRequired, transportRecoveryPending;
    }
    static class Time { public static float unscaledTime = 10f; }
    const byte PlayerShotTerminalReplay = 16;
    const int MaxPeers = 3, PlayerShotHeaderSize = 24, PlayerShotRecordSize = 52;
    readonly object playerShotLifetime = new object();
    PlayerShotOwnerLease localPlayerShotOwner;
    readonly PlayerShotProductionTarget[] fallbackTargets = new PlayerShotProductionTarget[MaxPeers + 1];
    readonly Dictionary<Projectile, PlayerShot> localPlayerShots = new Dictionary<Projectile, PlayerShot>();
    readonly Dictionary<uint, float> pendingPlayerShotEnds = new Dictionary<uint, float>();
    readonly List<PlayerShot> pendingPlayerShotReplays = new List<PlayerShot>();
    readonly Dictionary<ulong, PlayerShotProductionEntry> playerShotProduction = new Dictionary<ulong, PlayerShotProductionEntry>();
    readonly Queue<int> playerShotCaptureCandidates = new Queue<int>();
    readonly HashSet<int> queuedPlayerShotCaptures = new HashSet<int>();
    PlayerShotProductionContext playerShotProductionContext = new PlayerShotProductionContext();
    PlayerShotProductionEntry playerShotProductionHead, playerShotProductionTail, playerShotProductionCursor;
    int playerShotLocalReserved, playerShotRescanCursor;
    long playerShotProductionRetired;
    readonly List<PlayerShotProductionEntry.EntryTicket> window = new List<PlayerShotProductionEntry.EntryTicket>();
    readonly PlayerShotRoute[] routes = new PlayerShotRoute[3];
    readonly PlayerShotOwnerLease[] owners = new PlayerShotOwnerLease[4];
    readonly List<string> trace = new List<string>();
    Shot2311G5() {
        for (int i = 0; i < 3; i++) routes[i] = new PlayerShotRoute(new Peer { assignedSlot = i + 1 }, null);
        for (int i = 0; i < 4; i++) owners[i] = new PlayerShotOwnerLease { lifetime = playerShotLifetime };
        localPlayerShotOwner = owners[0];
    }
    static void ResetTeammateShot(PlayerShot shot, PlayerShotOwnerLease lease, int calibration, bool local) {
        shot.productionLease = 0;
        shot.frame.projectile = null;
    }
    bool PlayerShotProductionContextCurrent(PlayerShotProductionContext context) { return context == playerShotProductionContext; }
    bool PlayerShotOwnerCurrent(PlayerShotOwnerLease owner) { return owner != null && owner.lifetime == playerShotLifetime; }
    bool PlayerShotProductionEntryCurrent(PlayerShotProductionEntry entry) { return entry.Ticket.Matches(this) && PlayerShotOwnerCurrent(entry.owner); }
    bool PlayerShotTargetIdentityCurrent(PlayerShotProductionTarget target) { return target != null; }
    void PruneStalePlayerShotRecipients() { }
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
'@
$code += "`n" + (Span 'private const int PlayerShotProductionCapacity' 'private struct PlayerShotCaptureCandidate')
$code += (Member 'private bool AddPlayerShotProduction(') + $remove + (Member 'private void ClearPlayerShotProduction(')
$code += Span 'private bool PlayerShotTargetCurrent(' 'private byte[] BuildPlayerShotProductionBatch('
$code += @'
    void Replay(PlayerShotProductionEntry entry) {
        PlayerShot shot = entry.local;
        entry.ended = true;
        entry.replayUntil = Time.unscaledTime + .2f;
'@
$code += "`n" + (Span 'pendingPlayerShotEnds[shot.frame.id] = entry.replayUntil;' 'private void EnqueuePlayerShotRelay(')
$code += @'
    void Flush() {
        List<PlayerShotProductionEntry> batch = new List<PlayerShotProductionEntry>();
        var sendTickets = new PlayerShotProductionEntry.SendTicket[240];
'@
$code += "`n" + (Span 'for (int pass = 0; pass < PlayerShotSendBudget; pass++)' 'long encodeStart = PlayerShotModel.Diag')
$code += @'
            Check(batch.Count > 0 && batch.Count <= (ending ? 240 : 20), "batch bounds");
            trace.Add((ending ? "E" : "F") + first.id);
            for (int i = 0; i < batch.Count; i++) {
                var sent = sendTickets[i];
                Check(sent.Installed(this), "stale delivery");
                var t = batch[i].GetTarget(sent.index);
                if (ending) {
                    if (!t.endSent) t.firstEndAt = Time.unscaledTime;
                    t.endSent = true;
                    t.nextEndAt = Time.unscaledTime + .05f;
                } else {
                    Check(batch[i].sampleMillis == first.sampleMillis, "mixed sample");
                    t.birthSent = true;
                    t.sentVersion = t.attemptedFrameVersion = sent.version;
                    t.nextFrameAt = Time.unscaledTime + .05f;
                }
                batch[i].SetTarget(sent.index, t);
            }
        }
    }
    PlayerShotProductionEntry Make(uint id, int source, uint sample, int recipients) {
        var e = productionPool.Reserve(id, source == 0);
        Check(e != null, "reserve");
        e.id = id; e.slot = source; e.context = playerShotProductionContext;
        e.owner = owners[source]; e.sampleMillis = sample;
        e.version = 1; e.observedAt = Time.unscaledTime; e.relaySequence = sample;
        if (source == 0) {
            e.local.frame.id = id;
            e.local.frame.projectile = new Projectile();
        } else {
            e.origin = new PlayerShotProductionTarget(routes[source - 1]);
            e.hasRecord = true;
        }
        for (int i = 0; i < 3 && e.TargetCount < recipients; i++)
            if (i + 1 != source) Check(e.AddTarget(new PlayerShotProductionTarget(routes[i])), "add recipient");
        Check(AddPlayerShotProduction(e), "publish");
        window.Add(e.Ticket);
        productionPool.Unpin(e.Ticket);
        return e;
    }
    void OldEnds() {
        for (int s = 0; s < 4; s++) {
            var e = Make((uint)(500 + s), s, 1, 3);
            e.ended = true;
            for (int j = 0; j < e.TargetCount; j++) {
                var t = e.GetTarget(j);
                t.birthSent = t.endSent = true;
                t.firstEndAt = 9.9f;
                e.SetTarget(j, t);
            }
        }
    }
    static void Priority() {
        Time.unscaledTime = 10f;
        Check(PlayerShotSendBudget == 12, "send budget");
        var control = new Shot2311G5();
        control.OldEnds();
        control.Flush();
        Check(control.trace.Count == 9, "four sources must consume nine resend passes when idle");
        var host = new Shot2311G5();
        host.OldEnds();
        for (uint i = 0; i < 100; i++) host.Replay(host.Make(i + 1, 0, 100 + i / 20, 3));
        for (int tick = 0; tick < 4; tick++) {
            Time.unscaledTime = 10f + tick * .051f;
            int before = host.trace.Count;
            host.Flush();
            Check(host.trace.Count - before <= 12, "pass overflow");
            if (tick == 0) Check(host.trace.Count == 12 && host.trace[0] == "F1", "old end starved birth");
        }
        int missed = 0;
        for (int i = 4; i < 104; i++) {
            var e = host.window[i].entry;
            Check(Time.unscaledTime < e.replayUntil && e.TargetCount == 3, "window");
            for (int j = 0; j < 3; j++) if (!e.GetTarget(j).birthSent) missed++;
        }
        Check(missed == 0, "missed local first poses: " + missed);
        Time.unscaledTime = 10f;
        var p = new Shot2311G5();
        var refresh = p.Make(1, 0, 1, 1);
        var t = refresh.GetTarget(0);
        t.birthSent = true; refresh.SetTarget(0, t);
        var retry = p.Make(2, 0, 2, 1);
        t = retry.GetTarget(0);
        retry.ended = t.endSent = true;
        t.firstEndAt = 9.9f; retry.SetTarget(0, t);
        var late = p.Make(3, 0, 3, 1);
        t = late.GetTarget(0);
        t.nextFrameAt = 9f; late.SetTarget(0, t);
        var relay = p.Make(4, 1, 4, 1);
        relay.ended = true;
        relay.record[9] = PlayerShotTerminalReplay;
        t = relay.GetTarget(0);
        t.nextFrameAt = 8f; relay.SetTarget(0, t);
        var first = p.Make(5, 2, 5, 1);
        first.ended = true;
        t = first.GetTarget(0);
        t.nextEndAt = 9f; first.SetTarget(0, t);
        p.Flush();
        Check(string.Join(",", p.trace.ToArray()) == "E5,F4,E4,F3,E2,F1", "tier, deadline or relay end ordering");
    }
    static void Retire() {
        var p = new Shot2311G5();
        for (uint i = 1; i <= 256; i++) {
            var e = p.Make(i, 0, 1, 0);
            Check(e.replayListIndex == -1, "not queued");
            p.Replay(e);
            Check(e.replayListIndex == (int)i - 1, "insert index");
        }
        PlayerShot.scans = 0;
        for (int i = 255; i >= 0; i--) {
            var ticket = p.window[i];
            p.RemovePlayerShotProduction(ticket);
            Check(ticket.entry.replayListIndex == -1 && p.pendingPlayerShotReplays.Count == i
                && p.playerShotProductionContext.replayEntries.Count == i && !ticket.Matches(p), "reverse retirement");
        }
        Check(PlayerShot.scans == 0 && p.playerShotProduction.Count == 0, "linear lookup or stale entry");
        var a = p.Make(301, 0, 1, 0);
        var b = p.Make(302, 0, 1, 0);
        var c = p.Make(303, 0, 1, 0);
        p.Replay(a); p.Replay(b); p.Replay(c);
        p.RemovePlayerShotProduction(b.Ticket);
        Check(c.replayListIndex == 1 && ReferenceEquals(p.pendingPlayerShotReplays[1], c.local), "swap");
        var moved = c.Ticket;
        p.RemovePlayerShotProduction(moved);
        p.RemovePlayerShotProduction(moved);
        Check(p.pendingPlayerShotReplays.Count == 1 && a.replayListIndex == 0, "moved entry retirement");
        var context = a.context;
        p.ClearPlayerShotProduction();
        Check(a.replayListIndex == -1 && context.replayEntries.Count == 0 && p.pendingPlayerShotReplays.Count == 0
            && p.playerShotProduction.Count == 0 && p.productionPool.freeLocalShots.Count == PlayerShotLocalCapacity
            && p.productionPool.freeProduction.Count == PlayerShotProductionCapacity, "clear");
    }
    public static void Run() { Priority(); Retire(); }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
[Shot2311G5]::Run()
'PASS #2311 G5: 300/300 first poses within 200ms; 256 reverse retirements, 0 scans; tier, swap and clear controls'
