#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$src = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../src/EtgMultiplayerPlayerShotProduction.cs')).Replace("`r`n", "`n")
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
public class Shot2311G5
{
    class PlayerController { }
    class PlayerShotOwnerLease { }
    class Projectile { }
    class Frame { public Projectile projectile; }
    class PlayerShot {
        public Frame frame = new Frame();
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
    const int PlayerShotHeaderSize = 24, PlayerShotRecordSize = 48;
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
    readonly List<PlayerShotProductionEntry> window = new List<PlayerShotProductionEntry>();
    readonly PlayerShotRoute[] routes = new PlayerShotRoute[3];
    readonly PlayerShotOwnerLease[] owners = new PlayerShotOwnerLease[4];
    readonly List<string> trace = new List<string>();
    Shot2311G5() {
        for (int i = 0; i < 3; i++) routes[i] = new PlayerShotRoute(new Peer { assignedSlot = i + 1 }, null);
        for (int i = 0; i < 4; i++) owners[i] = new PlayerShotOwnerLease();
    }
    readonly PlayerShotProductionEntry[] playerShotPreviousBatchEntries = new PlayerShotProductionEntry[240];
    bool PlayerShotProductionEntryCurrent(PlayerShotProductionEntry entry) { return entry.owner != null; }
    bool PlayerShotTargetIdentityCurrent(PlayerShotProductionTarget target) { return !target.retired; }
    void PruneStalePlayerShotRecipients() { }
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
'@
$code += "`n" + (Span 'private const int PlayerShotSendBudget' 'private sealed class PlayerShotCaptureCandidate')
$code += (Member 'private void AddPlayerShotProduction(') + $remove + (Member 'private void ClearPlayerShotProduction(')
$code += Span 'private bool PlayerShotTargetCurrent(' 'private byte[] BuildPlayerShotProductionBatch('
$code += @'
    void Replay(PlayerShotProductionEntry entry) {
        PlayerShot shot = entry.local;
        entry.ended = true;
        entry.replayUntil = Time.unscaledTime + .2f;
'@
$code += "`n" + (Span 'pendingPlayerShotEnds[shot.frame.id] = entry.replayUntil;' 'private void EnqueuePlayerShotRelay(').Replace('shot.frame.id','entry.id')
$code += @'
    void Flush() {
        List<PlayerShotProductionEntry> batch = new List<PlayerShotProductionEntry>();
        List<PlayerShotProductionTarget> targets = new List<PlayerShotProductionTarget>();
        uint[] versions = new uint[240];
'@
$code += "`n" + (Span 'for (int pass = 0; pass < PlayerShotSendBudget; pass++)' 'long encodeStart = PlayerShotModel.Diag')
$code += @'
            Check(batch.Count > 0 && batch.Count <= (ending ? 240 : 20), "batch bounds");
            trace.Add((ending ? "E" : "F") + first.id);
            for (int i = 0; i < batch.Count; i++) {
                var t = targets[i];
                if (ending) {
                    if (!t.endSent) t.firstEndAt = Time.unscaledTime;
                    t.endSent = true;
                    t.nextEndAt = Time.unscaledTime + .05f;
                } else {
                    Check(batch[i].sampleMillis == first.sampleMillis, "mixed sample");
                    t.birthSent = true;
                    t.sentVersion = versions[i];
                    t.nextFrameAt = Time.unscaledTime + .05f;
                }
            }
        }
    }
    PlayerShotProductionEntry Make(uint id, int source, uint sample, int recipients) {
        var e = new PlayerShotProductionEntry { id = id, key = id, slot = source, context = playerShotProductionContext,
            owner = owners[source], local = source == 0 ? new PlayerShot() : null, sampleMillis = sample,
            version = 1, observedAt = Time.unscaledTime, relaySequence = sample, record = source == 0 ? null : new byte[48] };
        for (int i = 0; i < 3 && e.TargetCount < recipients; i++)
            if (i + 1 != source) e.AddTarget(new PlayerShotProductionTarget(routes[i]));
        if (e.local != null) playerShotLocalReserved++;
        window.Add(e);
        AddPlayerShotProduction(e);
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
            var e = host.window[i];
            Check(Time.unscaledTime < e.replayUntil && e.TargetCount == 3, "window");
            for (int j = 0; j < 3; j++) if (!e.GetTarget(j).birthSent) missed++;
        }
        Check(missed == 0, "missed local first poses: " + missed);
        Time.unscaledTime = 10f;
        var p = new Shot2311G5();
        var refresh = p.Make(1, 0, 1, 1);
        refresh.GetTarget(0).birthSent = true;
        var retry = p.Make(2, 0, 2, 1);
        retry.ended = retry.GetTarget(0).endSent = true;
        retry.GetTarget(0).firstEndAt = 9.9f;
        var late = p.Make(3, 0, 3, 1);
        late.GetTarget(0).nextFrameAt = 9f;
        var relay = p.Make(4, 1, 4, 1);
        relay.ended = true;
        relay.record[9] = PlayerShotTerminalReplay;
        relay.GetTarget(0).nextFrameAt = 8f;
        var first = p.Make(5, 2, 5, 1);
        first.ended = true;
        first.GetTarget(0).nextEndAt = 9f;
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
            var e = p.window[i];
            p.RemovePlayerShotProduction(e);
            Check(e.replayListIndex == -1 && p.pendingPlayerShotReplays.Count == i && e.context.replayEntries.Count == i, "reverse retirement");
        }
        Check(PlayerShot.scans == 0 && p.playerShotProduction.Count == 0, "linear lookup or stale entry");
        var a = p.Make(301, 0, 1, 0);
        var b = p.Make(302, 0, 1, 0);
        var c = p.Make(303, 0, 1, 0);
        p.Replay(a); p.Replay(b); p.Replay(c);
        p.RemovePlayerShotProduction(b);
        Check(c.replayListIndex == 1 && ReferenceEquals(p.pendingPlayerShotReplays[1], c.local), "swap");
        p.RemovePlayerShotProduction(c);
        p.RemovePlayerShotProduction(c);
        Check(p.pendingPlayerShotReplays.Count == 1 && a.replayListIndex == 0, "moved entry retirement");
        p.ClearPlayerShotProduction();
        Check(a.replayListIndex == -1 && a.context.replayEntries.Count == 0 && p.pendingPlayerShotReplays.Count == 0, "clear");
    }
    public static void Run() { Priority(); Retire(); }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
[Shot2311G5]::Run()
'PASS #2311 G5: 300/300 first poses within 200ms; 256 reverse retirements, 0 scans; tier, swap and clear controls'
