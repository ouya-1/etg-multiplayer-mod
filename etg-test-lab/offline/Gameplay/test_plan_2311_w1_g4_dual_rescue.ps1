function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$source = [IO.File]::ReadAllText((Resolve-EtgmSrc ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'EtgMultiplayerLifecycle.cs'))
function Get-Section([string]$start, [string]$end) {
    $a = $source.IndexOf($start, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $start" }
    $b = $source.IndexOf($end, $a, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $end" }
    return $source.Substring($a, $b - $a)
}
$cancel = Get-Section '        private void CancelRescueChannel(' '        private const float WipeHoldSeconds'
$tick = Get-Section '        private void TickHostRescues(' '        private bool CommitCoopRevival('
$replication = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'EtgMultiplayerCoopLifeReplicationCore.cs')
$core = [regex]::Match($replication,'(?ms)^    internal sealed class CoopLifeReplicationCore\b.*?^    \}').Value.Replace('internal sealed class CoopLifeReplicationCore','private sealed class CoopLifeReplicationCore')
if (!$core) { throw 'Missing life replication owner' }
$code = @"
using System;
using System.Collections.Generic;
public sealed class DualRescue2311
{
    const int MaxPeers = 3;
    const float RescueDuration = 3f, RescuePulseTimeout = 0.5f, RescueRadius = 2.5f;
    const byte LifePhaseDowned = 1, LifePhaseReviving = 2, LifePhaseCancelled = 3, Committed = 4;
    const byte LifeReasonRescuerLost = 1, LifeReasonRescuerDamaged = 2, LifeReasonRescuerMoved = 3, LifeReasonProgress = 4;
    bool settlementPending = false, settlementFinalized = false;
    int hostFloorCounter = 1, commits, cancels, winner = -1;
    $core
    readonly CoopLifeReplicationCore coopLifeReplication = new CoopLifeReplicationCore();
    float coopLifeSendTimer { get { return (float)typeof(CoopLifeReplicationCore).GetField("coopLifeSendTimer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(coopLifeReplication); } }
    DualRescue2311() { coopLifeReplication.RestartBroadcastInterval(); }
    class GameManager { public static GameManager Instance = new GameManager(); public bool IsPaused = false; }
    static class Time { public static float unscaledTime = 0f; }
    static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
    }
    struct Vector2
    {
        public float x;
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2 { x = a.x - b.x }; }
    }
    class CoopLife
    {
        public bool downed = true;
        public int deaths = 7, rescuer = -1;
        public byte phase = LifePhaseDowned, reason = 0;
        public float progress = 0f;
    }
    class RescueChannel
    {
        public int target = 3, death = 7;
        public float progress = 0f, lastPulse = 0f;
        public double damageAtStart = 0;
        public Vector2 anchor = Vector2.zero;
    }
    class Stats { public double damageTaken = 0; }
    readonly Stats[] stats = { new Stats(), new Stats(), new Stats(), new Stats() };
    readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
    readonly Dictionary<int, RescueChannel> rescueChannels = new Dictionary<int, RescueChannel>();
    int moved = -1, lost = -1;
    CoopLife GetCoopLife(int slot) { return coopLives[slot]; }
    Stats GetRunStats(int slot) { return stats[slot]; }
    bool IsCoopDown(int slot) { return false; }
    bool TryCoopPosition(int slot, out Vector2 p) { p = new Vector2 { x = slot == moved ? 0.4f : 0f }; return slot != lost; }
    bool TryCoopAnchor(int slot, out Vector2 p) { p = Vector2.zero; return true; }
    bool RescueInRange(Vector2 a, Vector2 b, float radius) { return (a - b).sqrMagnitude <= radius * radius; }
    bool LifeIsDown(byte phase) { return phase == LifePhaseDowned || phase == LifePhaseReviving || phase == LifePhaseCancelled; }
    void LogBoth(string message) { }
    void SetLifePhase(CoopLife life, byte phase, byte reason)
    {
        if (phase == LifePhaseCancelled) cancels++;
        life.phase = phase; life.reason = reason; life.downed = LifeIsDown(phase);
    }
    bool CommitCoopRevival(int slot, int death, int rescuer, int floor)
    {
        commits++;
        CoopLife t = GetCoopLife(slot);
        Check(t.downed && death == t.deaths && floor == 1, "duplicate or stale commit");
        winner = rescuer; t.progress = 0f; t.rescuer = -1;
        SetLifePhase(t, Committed, 0);
        return true;
    }
$cancel
$tick
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
    static DualRescue2311 Start(int first)
    {
        DualRescue2311 h = new DualRescue2311();
        h.coopLives.Add(3, new CoopLife());
        h.rescueChannels.Add(first, new RescueChannel());
        h.rescueChannels.Add(3 - first, new RescueChannel());
        h.TickHostRescues(0.1f);
        Check(Math.Abs(h.coopLives[3].progress - 0.1f) < 0.00001f, "stacked progress");
        return h;
    }
    static void Survives(DualRescue2311 h)
    {
        CoopLife t = h.coopLives[3];
        Check(t.phase == LifePhaseReviving && t.rescuer == 2 && h.cancels == 0, "survivor cancelled");
        Check(Math.Abs(t.progress - 0.20f) < 0.00001f && h.commits == 0, "best progress must be 0.20s");
        for (int i = 0; i < 35; i++) h.TickHostRescues(0.1f);
        Check(h.commits == 1 && h.winner == 2 && t.phase == Committed && h.cancels == 0, "expected one survivor commit");
    }
    public static void Run()
    {
        for (int first = 1; first <= 2; first++)
        {
            for (int mode = 0; mode < 4; mode++)
            {
                DualRescue2311 h = Start(first);
                if (mode == 0) h.moved = 1;
                if (mode == 1) h.stats[1].damageTaken = 1;
                if (mode == 2) h.lost = 1;
                if (mode == 3) h.CancelRescueChannel(1, LifeReasonRescuerLost);
                h.TickHostRescues(0.1f);
                Survives(h);
            }
            DualRescue2311 all = Start(first);
            all.moved = 1; all.stats[2].damageTaken = 1;
            all.TickHostRescues(0.1f);
            CoopLife t = all.coopLives[3];
            Check(t.phase == LifePhaseCancelled && t.progress == 0f && t.rescuer == -1, "all interrupted");
            Check(all.commits == 0 && all.cancels == 1 && all.rescueChannels.Count == 0 && all.coopLifeSendTimer == 0f, "cancel once");
            DualRescue2311 both = Start(first);
            both.rescueChannels[1].progress = 2.95f; both.rescueChannels[2].progress = 2.95f;
            both.TickHostRescues(0.1f);
            Check(both.commits == 1 && both.winner == 1 && both.rescueChannels.Count == 0, "simultaneous finish");
            DualRescue2311 finish = Start(first);
            finish.lost = 1; finish.rescueChannels[2].progress = 2.95f;
            finish.TickHostRescues(0.1f);
            Check(finish.commits == 1 && finish.cancels == 0 && finish.coopLives[3].phase == Committed, "finish beats cancel");
            DualRescue2311 stale = Start(first);
            stale.rescueChannels[2].death = 6;
            stale.CancelRescueChannel(1, LifeReasonRescuerLost);
            Check(stale.coopLives[3].phase == LifePhaseCancelled && stale.coopLives[3].progress == 0f, "old death blocked withdrawal");
            DualRescue2311 zero = Start(first);
            zero.coopLives[3].phase = LifePhaseDowned;
            zero.rescueChannels[1].progress = 0f; zero.rescueChannels[2].progress = 0f;
            zero.moved = 1; zero.lost = 2;
            zero.TickHostRescues(0.1f);
            Check(zero.cancels == 0 && zero.rescueChannels.Count == 0, "unstarted channels cancelled");
            DualRescue2311 stranded = Start(first);
            stranded.rescueChannels[2].progress = 0f;
            stranded.CancelRescueChannel(1, LifeReasonRescuerLost);
            stranded.CancelRescueChannel(2, LifeReasonRescuerLost);
            Check(stranded.coopLives[3].phase == LifePhaseCancelled && stranded.rescueChannels.Count == 0, "zero-progress last withdrawal reconciles reviving");
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5' -ErrorAction Stop
[DualRescue2311]::Run()
Write-Output 'PASS #2311 G4 dual rescue: both orders, 0.20s, single commit, cancellation controls'
