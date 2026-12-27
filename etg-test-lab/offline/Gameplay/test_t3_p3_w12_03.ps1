#requires -Version 7.0
# Exercise the actual health domain, plugin adapters and codec; only the game,
# time, logging and packet transport are stand-ins. Nothing is emitted to disk.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. "$root/tools/test_input_index.ps1"
$src = "$root/src"
$health = "$src/Gameplay/Combat/EtgMultiplayerEnemyHealth.cs"
$adapterPath = "$src/Gameplay/Combat/EtgMultiplayerBossRevival.cs"
$index = New-TestInputIndex -SourceFiles @($health,$adapterPath,
    "$src/Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs",
    "$src/Networking/EtgMultiplayerEnemyHealthWire.cs","$src/Networking/EtgMultiplayerProjectileWire.cs",
    "$src/Networking/EtgMultiplayerProtocol.cs","$src/Session/EtgMultiplayerIdentity.cs","$src/Session/EtgMultiplayerSessionAuthorityAccess.cs")
function Source([string]$id) { (Get-TestMember -Index $index -Id $id).Source }
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$domain = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EnemyHealthReplication'
$trees = @($index.Compilation.SyntaxTrees.Where({ [IO.Path]::GetFullPath($_.FilePath) -ceq [IO.Path]::GetFullPath($health) }))
if ($trees.Count -ne 1) { throw 'Missing health syntax tree' }
$unit = $trees[0].GetRoot()
if ($unit.Members.Count -ne 1 -or $unit.Members[0].Name.ToString() -cne 'EtgMultiplayer' -or
    $unit.Members[0].Members.Count -ne 1 -or $domain.Node.Modifiers.ToString() -cne 'internal static' -or
    [IO.Path]::GetFullPath($domain.Path) -cne [IO.Path]::GetFullPath($health)) {
    throw 'Expected one standalone EnemyHealthReplication, no plugin partial'
}
$adapterTree = @($index.Compilation.SyntaxTrees.Where({ [IO.Path]::GetFullPath($_.FilePath) -ceq [IO.Path]::GetFullPath($adapterPath) }))
if ($adapterTree.Count -ne 1) { throw 'Missing BossRevival adapter syntax tree' }
$hostType = @($adapterTree[0].GetRoot().Members[0].Members.Where({ $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }))
if ($hostType.Count -ne 1) { throw 'Missing or duplicate BossRevival plugin host' }
# AIActor is deliberately not referenced by the index. Select each host declaration
# in that file by its unique identifier; the driver compiles the actual signatures.
$bridge = foreach ($name in 'EnemyHealthState','EnemyHealthPort','enemyHealthState','TickEnemyHealth',
    'HandleEnemyHealth','ApplyPendingEnemyHealth','TickPendingEnemyHealth','ReapplyEnemyHealthMirror',
    'ResetEnemyHealthState','DescribeEnemyHealth') {
    $members = @($hostType.Members.Where({ $_.Identifier.ValueText -ceq $name -or
        $name -cin @($_.Declaration.Variables.Identifier.ValueText) }))
    if ($members.Count -ne 1) { throw "Missing or duplicate adapter: $name" }
    $members[0].ToString()
}
$protocol = foreach ($n in 'Magic','Revision','DatagramBudget','EnvelopeSize','MaxInnerPayload') {
    Source "F:EtgMultiplayer.WireProtocol.$n"
}
$projectile = @(Source 'T:EtgMultiplayer.ProjectileWire.FloatBits') + @(foreach ($n in
    'WriteUInt16(System.Byte[],System.Int32,System.UInt16)',
    'WriteUInt32(System.Byte[],System.Int32,System.UInt32)',
    'WriteSingle(System.Byte[],System.Int32,System.Single)') { Source "M:EtgMultiplayer.ProjectileWire.$n" })
$stubs = @'
namespace UnityEngine { public static class Time { public static float unscaledTime; } }
public sealed class AIActor { public HealthHaver healthHaver; }
public sealed class HealthHaver {
    public float current, maximum;
    public string writes = "";
    public bool refuseCurrent;
    public float GetCurrentHealth() { return current; }
    public float GetMaxHealth() { return maximum; }
    public void SetHealthMaximum(float value) { writes += "M"; maximum = value; }
    public void ForceSetCurrentHealth(float value) {
        writes += "C"; if (refuseCurrent) throw new InvalidOperationException("fixture current");
        current = Math.Min(maximum, value);
    }
}
'@
$driver = @'
    readonly HashSet<int> pendingToadieEvents = new HashSet<int>();
    readonly HashSet<int> pendingTransmogrifiedIds = new HashSet<int>();
    readonly HashSet<int> pendingEnemySpawnAt = new HashSet<int>();
    readonly HashSet<int> pendingEnemyPoses = new HashSet<int>();
    readonly Dictionary<int, uint> enemyStatusSequenceSeen = new Dictionary<int, uint>();
    sealed class FormState {
        public readonly HashSet<int> Pending = new HashSet<int>();
        public readonly Dictionary<int, byte> SeqSeen = new Dictionary<int, byte>();
    }
    readonly FormState enemyFormState = new FormState();
    sealed class EnemyState { public AIActor actor; public int floor; }
    readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    readonly HashSet<int> tombstones = new HashSet<int>();
    bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
    bool IsClient, verboseLogs, sessionStarted = true;
    int hostFloorCounter = 7, budget = int.MaxValue, attempts;
    readonly List<byte[]> sent = new List<byte[]>();
    readonly List<string> logs = new List<string>();
    bool BroadcastWorldPacket(byte[] data) {
        attempts++;
        if (budget == 0) return false;
        budget--; sent.Add(data); return true;
    }
    void LogBoth(string line) { logs.Add(line); }
    HealthHaver Put(int id, float current, float max) {
        HealthHaver health = new HealthHaver { current = current, maximum = max };
        enemyStates[id] = new EnemyState { actor = new AIActor { healthHaver = health }, floor = hostFloorCounter };
        return health;
    }
    static int checks;
    static void Check(bool ok, string error) { checks++; if (!ok) throw new Exception(error); }
    static byte[] Packet(int id, float current, float max, uint seq, byte mode) {
        return EnemyHealthWire.Build(mode, ProtocolRevision, new ushort[] { (ushort)id }, new float[] { current },
            new float[] { max }, new uint[] { seq }, 0, 1);
    }
    static void Row(byte[] data, int id, float current, float max, uint seq, byte mode) {
        Check(data.Length == 22 && BitConverter.ToUInt32(data, 0) == WireProtocol.Magic &&
            data[4] == 0xC2 && data[5] == mode && data[6] == 1 && data[7] == ProtocolRevision, "single-record header");
        Check(BitConverter.ToUInt16(data, 8) == id && BitConverter.ToSingle(data, 10) == current &&
            BitConverter.ToSingle(data, 14) == max && BitConverter.ToUInt32(data, 18) == seq, "single-record payload");
    }
    static void SendCadence() {
        var h = new EtgMultiplayerPlugin { verboseLogs = true };
        var live = h.Put(31, 7, 10);
        h.Put(32, 4, 4); h.enemyStates[32].floor++;
        h.enemyStates[33] = null; h.enemyStates[34] = new EnemyState();
        h.enemyStates[35] = new EnemyState { actor = new AIActor(), floor = 7 };
        h.Put(36, float.NaN, 1); h.Put(37, -1, 1); h.Put(38, 1, float.PositiveInfinity);
        h.TickEnemyHealth(.099f); Check(h.attempts == 0, "sub-sample");
        h.TickEnemyHealth(.0011f); Check(h.sent.Count == 1, "first sample and exclusions"); Row(h.sent[0],31,7,10,1,2);
        Check(h.logs.Count == 1 && h.logs[0] == "ENEMY-HEALTH key=31 host=7 local=7 max=10 src=spawn", "host diagnostic");
        h.TickEnemyHealth(.1f); Check(h.sent.Count == 1, "unchanged before snapshot");
        live.current = 6; h.TickEnemyHealth(.1f); Row(h.sent[1],31,6,10,2,0);
        h.TickEnemyHealth(.699f); Check(h.sent.Count == 2, "before one-second snapshot");
        h.TickEnemyHealth(.001f); Check(h.sent.Count == 3, "one-second snapshot bypasses sample timer"); Row(h.sent[2],31,6,10,3,1);
        h.sessionStarted = false; h.TickEnemyHealth(.1f); Row(h.sent[3],32,4,4,1,2);
        var mix = new EtgMultiplayerPlugin();
        var change = mix.Put(1, 5, 10); mix.Put(2, 8, 10); mix.TickEnemyHealth(.125f);
        change.current = 4; mix.Put(3, 3, 10); mix.TickEnemyHealth(.875f);
        Check(mix.sent.Count == 4, "all three channels due"); Row(mix.sent[1],3,3,10,1,2);
        Row(mix.sent[2],1,4,10,2,0); Row(mix.sent[3],2,8,10,2,1);
        var m = mix.enemyHealthState;
        Check(m.enemyHealthSentRecords == 5 && m.enemyHealthSpawnRecords == 3 &&
            m.enemyHealthDeltaRecords == 1 && m.enemyHealthSnapshotRecords == 1, "per-mode accounting");
    }
    static void BatchAndRetire() {
        var h = new EtgMultiplayerPlugin { budget = 1 };
        int n = EnemyHealthWire.MaxRecords;
        Check(n == 82, "packet budget");
        for (int i = 1; i <= n + 1; i++) h.Put(i, i, 100);
        h.TickEnemyHealth(.125f);
        var s = h.enemyHealthState;
        Check(h.attempts == 2 && h.sent.Count == 1 && s.enemyHealthSent.Count == n &&
            s.enemyHealthSpawnRecords == n && s.enemyHealthSpawnBatch.Count == 0, "failed tail not committed");
        var batch = h.sent[0]; var ids = new HashSet<ushort>();
        Check(batch.Length == 1156 && batch[6] == n && EnemyHealthWire.Validate(batch,ProtocolRevision), "82-record frame");
        for (int i = 0; i < n; i++) {
            ushort id; float cur, max; uint seq;
            Check(EnemyHealthWire.ReadRecord(batch,i,out id,out cur,out max,out seq) && ids.Add(id) &&
                cur == id && max == 100 && seq == 1 && s.enemyHealthSent.ContainsKey(id), "batch row");
        }
        h.budget = 1; h.TickEnemyHealth(.125f);
        var retry = h.sent[1]; int tail = BitConverter.ToUInt16(retry,8);
        Check(!ids.Contains((ushort)tail) && h.attempts == 3 && s.enemyHealthSpawnRecords == n + 1, "retry exactly undelivered id");
        Row(retry,tail,tail,100,1,2);
        h.enemyStates[tail].actor.healthHaver.current = 0;
        h.TickEnemyHealth(.125f); Check(s.enemyHealthSent[tail].seq == 1 && s.enemyHealthDeltaRecords == 0, "failed delta not acknowledged");
        h.budget = 1; h.TickEnemyHealth(.125f); Row(h.sent[2],tail,0,100,2,0);
        var p = new EtgMultiplayerPlugin();
        for (int i = 1; i <= 18; i++) p.Put(i, 2, 2);
        p.TickEnemyHealth(.125f);
        for (int i = 1; i <= 16; i++) p.enemyStates.Remove(i);
        p.TickEnemyHealth(.125f); Check(p.enemyHealthState.enemyHealthSent.Count == 18, "host retirement threshold equality");
        p.enemyStates.Remove(17); p.TickEnemyHealth(.125f);
        Check(p.enemyHealthState.enemyHealthSent.Count == 1 && p.enemyHealthState.enemyHealthSent.ContainsKey(18), "host retirement over threshold");
        p.enemyStates.Clear(); p.TickEnemyHealth(.125f); Check(p.enemyHealthState.enemyHealthSent.Count == 0, "empty host retirement");
    }
    static void LateHealthAfterRemoval() {
        var client = new EtgMultiplayerPlugin { IsClient = true };
        var state = client.enemyHealthState;
        client.tombstones.Add(7);
        client.tombstones.Add(8);
        var retiring = client.Put(8, 1, 10);
        var live = client.Put(10, 2, 10);
        client.HandleEnemyHealth(EnemyHealthWire.Build(EnemyHealthWire.ModeSnapshot, ProtocolRevision,
            new ushort[] { 7, 8, 9, 10 }, new float[] { 3, 4, 5, 6 }, new float[] { 20, 20, 20, 20 },
            new uint[] { 11, 12, 13, 14 }, 0, 4));

        Check(state.enemyHealthReceived == 4 && state.enemyHealthMissing == 0, "mixed snapshot accounting");
        Check(state.enemyHealthPending.Count == 1 && state.enemyHealthPending.ContainsKey(9) &&
            state.enemyHealthDeferred == 1, "only the unbound live enemy should defer");
        Check(retiring.writes == "" && !state.enemyHealthSeqSeen.ContainsKey(8) &&
            !state.enemyHealthMirrored.ContainsKey(8), "late health reached a retiring actor");
        Check(live.writes == "MC" && live.maximum == 20 && live.current == 6 &&
            state.enemyHealthApplied == 1 && state.enemyHealthSeqSeen[10] == 14, "live row after tombstones");
        var spawned = client.Put(9, 1, 10);
        client.ApplyPendingEnemyHealth(9, client.enemyStates[9].actor);
        Check(spawned.current == 5 && spawned.maximum == 20 && state.enemyHealthPending.Count == 0 &&
            state.enemyHealthDeferredApplied == 1, "live deferred row after spawn");
    }
    static void DeferredAndNativeWrites() {
        const int id = 51; Time.unscaledTime = 100;
        var a = new EtgMultiplayerPlugin { IsClient = true, verboseLogs = true }; var s = a.enemyHealthState;
        a.HandleEnemyHealth(Packet(id,11,20,10,2)); var pending = s.enemyHealthPending[id];
        Time.unscaledTime = 101;
        a.HandleEnemyHealth(Packet(id,2,2,10,0)); a.HandleEnemyHealth(Packet(id,1,1,9,1));
        Check(object.ReferenceEquals(pending,s.enemyHealthPending[id]) && pending.until == 106 && s.enemyHealthDeferred == 1, "old/duplicate cannot replace or extend pending");
        a.HandleEnemyHealth(Packet(id,18,20,11,0)); a.ApplyPendingEnemyHealth(id,null);
        Check(s.enemyHealthPending[id].until == 107 && s.enemyHealthDeferred == 2 && s.enemyHealthApplied == 0, "newer pending and null actor");
        Time.unscaledTime = 106.999f; var hp = a.Put(id,2,3); var actor = a.enemyStates[id].actor;
        Check(hp.writes == "" && hp.current == 2, "no native write before spawn callback");
        a.ApplyPendingEnemyHealth(id,actor); a.ApplyPendingEnemyHealth(id,actor);
        Check(hp.writes == "MC" && hp.maximum == 20 && hp.current == 18 && s.enemyHealthPending.Count == 0 &&
            s.enemyHealthDeferredApplied == 1 && s.enemyHealthApplied == 1, "one pre-spawn write, maximum first");
        Check(a.logs.Count == 1 && a.logs[0] == "ENEMY-HEALTH key=51 host=18 local=18 max=20 src=delta", "client diagnostic after application");
        a.HandleEnemyHealth(Packet(id,0,1,11,2)); a.HandleEnemyHealth(Packet(id,0,1,10,2));
        Check(hp.writes == "MC" && s.enemyHealthStale == 2 && s.enemyHealthSeqSeen[id] == 11, "duplicate/older cannot change live replica");
        a.HandleEnemyHealth(Packet(id,18,20,12,1));
        Check(hp.writes == "MC" && s.enemyHealthApplied == 2 && a.logs.Count == 1, "new unchanged snapshot does not rewrite");
        a.HandleEnemyHealth(Packet(id,17,20,13,0));
        Check(hp.writes == "MCC" && hp.current == 17, "current-only native write");
        hp.maximum = 40; hp.current = 34; hp.writes = "";
        a.HandleEnemyHealth(Packet(id,2,20,12,0));
        Check(hp.writes == "" && hp.current == 34, "ordinary stale packet triggered a mirror write");
        long reapplied = s.enemyHealthReapplied;
        a.ReapplyEnemyHealthMirror(id,actor);
        Check(hp.writes == "MC" && hp.maximum == 20 && hp.current == 17 && s.enemyHealthReapplied == reapplied + 1, "Jammed replay restores mirror");
        hp.refuseCurrent = true; a.HandleEnemyHealth(Packet(id,2,20,14,0));
        Check(s.enemyHealthFailed == 1 && s.enemyHealthSeqSeen[id] == 13 && s.enemyHealthMirrored[id].current == 17, "failed native write not committed");
        hp.refuseCurrent = false; a.HandleEnemyHealth(Packet(id,2,20,14,0));
        Check(hp.current == 2 && s.enemyHealthSeqSeen[id] == 14, "same sequence may retry failed write");
        a.HandleEnemyHealth(Packet(id,-1,20,15,0));
        Check(s.enemyHealthFailed == 2 && s.enemyHealthSeqSeen[id] == 14 && hp.current == 2, "negative health not accepted");
        a.Put(52, 1, 1); a.enemyStates[52].actor.healthHaver = null; a.HandleEnemyHealth(Packet(52,1,1,1,2));
        a.HandleEnemyHealth(Packet(53,1,1,1,2)); a.ApplyPendingEnemyHealth(53,new AIActor());
        Check(s.enemyHealthMissing == 2 && !s.enemyHealthPending.ContainsKey(52) && !s.enemyHealthPending.ContainsKey(53), "missing native HealthHaver immediate/deferred");
        a.Put(54,1,9); a.HandleEnemyHealth(Packet(54,5,9,uint.MaxValue,0));
        a.HandleEnemyHealth(Packet(54,4,9,0,0)); a.HandleEnemyHealth(Packet(54,8,9,0x80000000u,0));
        Check(s.enemyHealthSeqSeen[54] == 0 && a.enemyStates[54].actor.healthHaver.current == 4, "uint wrap and half-range stale");
    }
    static void DeferredApplicationCounts() {
        Time.unscaledTime = 10;
        var client = new EtgMultiplayerPlugin { IsClient = true };
        var state = client.enemyHealthState;
        client.Put(7,20,20);
        client.HandleEnemyHealth(Packet(7,9,20,10,2));
        client.enemyStates.Remove(7);
        client.TickPendingEnemyHealth(.5f);
        client.HandleEnemyHealth(Packet(7,12,20,9,0));
        var rebound = client.Put(7,9,20);
        client.ApplyPendingEnemyHealth(7,client.enemyStates[7].actor);
        Check(rebound.writes == "" && state.enemyHealthStale == 1 && state.enemyHealthSeqSeen[7] == 10 &&
            state.enemyHealthMirrored[7].current == 9 && state.enemyHealthDeferredApplied == 0,
            "stale deferred health counted as applied on rebind");

        var packet = Packet(8,3,20,1,2);
        client.HandleEnemyHealth(packet);
        var hp = client.Put(8,20,20);
        hp.refuseCurrent = true;
        client.ApplyPendingEnemyHealth(8,client.enemyStates[8].actor);
        Check(hp.current == 20 && state.enemyHealthFailed == 1 && state.enemyHealthApplied == 1 &&
            !state.enemyHealthSeqSeen.ContainsKey(8) && !state.enemyHealthMirrored.ContainsKey(8) &&
            client.DescribeEnemyHealth().Contains(":defer2/0/0:"), "failed deferred write counted as applied");
        hp.refuseCurrent = false;
        client.HandleEnemyHealth(packet);
        Check(hp.current == 3 && state.enemyHealthApplied == 2 && state.enemyHealthDeferredApplied == 0,
            "immediate retry counted as deferred");

        client.enemyStates.Remove(8);
        client.HandleEnemyHealth(Packet(8,3,20,2,1));
        var same = client.Put(8,3,20);
        client.ApplyPendingEnemyHealth(8,client.enemyStates[8].actor);
        Check(same.writes == "" && state.enemyHealthSeqSeen[8] == 2 && state.enemyHealthApplied == 3 &&
            client.DescribeEnemyHealth().Contains(":defer3/1/0:"), "unchanged deferred snapshot was accepted but not counted");
    }
    static void RebuildHealth() {
        Time.unscaledTime = 30;
        var client = new EtgMultiplayerPlugin { IsClient = true };
        var state = client.enemyHealthState;
        client.Put(41,5,5);
        client.HandleEnemyHealth(Packet(41,9,20,10,2));
        client.enemyStates.Remove(41);
        var rebuilt = client.Put(41,5,5);
        client.ApplyPendingEnemyHealth(41,client.enemyStates[41].actor);
        Check(rebuilt.current == 9 && rebuilt.maximum == 20 && rebuilt.writes == "MC" &&
            state.enemyHealthApplied == 1 && state.enemyHealthDeferredApplied == 0,
            "no pending record on rebuild: hp=" + rebuilt.current + "/" + rebuilt.maximum + ", writes=" + rebuilt.writes);

        client.enemyStates.Remove(41);
        client.HandleEnemyHealth(Packet(41,8,20,11,1));
        Time.unscaledTime = 36;
        rebuilt = client.Put(41,5,5);
        client.ApplyPendingEnemyHealth(41,client.enemyStates[41].actor);
        Check(rebuilt.current == 9 && rebuilt.maximum == 20 && state.enemyHealthDeferredExpired == 1 &&
            state.enemyHealthSeqSeen[41] == 10 && state.enemyHealthDeferredApplied == 0, "expired record displaced mirror");

        client.enemyStates.Remove(41);
        client.HandleEnemyHealth(Packet(41,7,24,12,1));
        rebuilt = client.Put(41,5,5);
        client.ApplyPendingEnemyHealth(41,client.enemyStates[41].actor);
        Check(rebuilt.current == 7 && rebuilt.maximum == 24 && rebuilt.writes == "MC" &&
            state.enemyHealthSeqSeen[41] == 12 && state.enemyHealthDeferredApplied == 1 && state.enemyHealthApplied == 2,
            "fresh pending record must apply without an intermediate mirror write");
    }
    static void ExpiryAndCapacity() {
        var a = new EtgMultiplayerPlugin { IsClient = true }; var s = a.enemyHealthState;
        Time.unscaledTime = 0; a.HandleEnemyHealth(Packet(1,9,10,1,2)); a.HandleEnemyHealth(Packet(2,7,10,1,2));
        Time.unscaledTime = 5.999f; a.TickPendingEnemyHealth(.5f);
        Check(s.enemyHealthPending.Count == 2 && s.enemyHealthDeferredExpired == 0, "not expired before six seconds");
        Time.unscaledTime = 6; var hp = a.Put(1,1,3); a.ApplyPendingEnemyHealth(1,a.enemyStates[1].actor);
        Check(s.enemyHealthDeferredExpired == 1 && hp.writes == "" && hp.current == 1, "exact six-second spawn expiry");
        a.TickPendingEnemyHealth(.375f); Check(s.enemyHealthPending.ContainsKey(2), "sweep waits half a second");
        a.TickPendingEnemyHealth(.125f); Check(s.enemyHealthPending.Count == 0 && s.enemyHealthDeferredExpired == 2, "exact six-second sweep expiry");
        for (int i = 10; i < 138; i++) a.HandleEnemyHealth(Packet(i,2,3,1,2));
        a.HandleEnemyHealth(Packet(138,2,3,1,2)); a.HandleEnemyHealth(Packet(10,1,3,2,0));
        Check(s.enemyHealthPending.Count == 128 && !s.enemyHealthPending.ContainsKey(138) &&
            s.enemyHealthPending[10].seq == 2 && s.enemyHealthDeferredExpired == 3, "capacity refuses new id, allows existing id update");
        a.DiscardPendingEnemyUpdates(11);
        a.DiscardPendingEnemyUpdates(11);
        Check(s.enemyHealthPending.Count == 127 && !s.enemyHealthPending.ContainsKey(11) &&
            s.enemyHealthDeferredExpired == 3, "retirement frees one slot without expiring health");
        a.HandleEnemyHealth(Packet(138,2,3,1,2));
        Check(s.enemyHealthPending.Count == 128 && s.enemyHealthPending.ContainsKey(138) &&
            s.enemyHealthDeferredExpired == 3, "live health reuses the slot before the next sweep");
        var existing = a.Put(10,3,3);
        var incoming = a.Put(138,3,3);
        a.ApplyPendingEnemyHealth(10,a.enemyStates[10].actor);
        a.ApplyPendingEnemyHealth(138,a.enemyStates[138].actor);
        Check(existing.current == 1 && incoming.current == 2 && s.enemyHealthDeferredApplied == 2,
            "existing and newly admitted live health both replay");
        FullTableAtExpiry(true);
        FullTableAtExpiry(false);
        foreach (bool sweepFirst in new[] { true, false }) {
            RefreshAtExpiry(5.9f, sweepFirst, 0);
            RefreshAtExpiry(6f, sweepFirst, 1);
            RefreshAtExpiry(6.1f, sweepFirst, 1);
        }
    }
    static void RefreshAtExpiry(float now, bool sweepFirst, int expectedExpired) {
        var client = new EtgMultiplayerPlugin { IsClient = true };
        var state = client.enemyHealthState;
        Time.unscaledTime = 0f;
        client.HandleEnemyHealth(Packet(5,2,3,1,2));
        Time.unscaledTime = now;
        if (sweepFirst) client.TickPendingEnemyHealth(.5f);
        client.HandleEnemyHealth(Packet(5,7,24,2,2));
        if (!sweepFirst) client.TickPendingEnemyHealth(.5f);
        client.HandleEnemyHealth(Packet(5,2,3,1,2));
        var hp = client.Put(5,5,5);
        client.ApplyPendingEnemyHealth(5,client.enemyStates[5].actor);
        string scenario = "refresh at " + now + ", sweepFirst=" + sweepFirst;
        Check(state.enemyHealthDeferredExpired == expectedExpired,
            scenario + ": expected expired=" + expectedExpired + ", got " + state.enemyHealthDeferredExpired);
        Check(state.enemyHealthDeferred == 2 && state.enemyHealthDeferredApplied == 1 && state.enemyHealthSeqSeen[5] == 2
            && state.enemyHealthPending.Count == 0 && hp.maximum == 24 && hp.current == 7 && hp.writes == "MC",
            scenario + ": reject older health and replay the new maximum then current exactly once");
    }
    static void FullTableAtExpiry(bool sweepFirst) {
        var client = new EtgMultiplayerPlugin { IsClient = true };
        var state = client.enemyHealthState;
        Time.unscaledTime = 10f;
        for (int id = 0; id < 128; id++) client.HandleEnemyHealth(Packet(id,2,3,1,2));
        Time.unscaledTime = 15f;
        client.HandleEnemyHealth(Packet(1,1,3,2,0));
        Time.unscaledTime = 16f;
        if (sweepFirst) client.TickPendingEnemyHealth(.5f);
        client.HandleEnemyHealth(Packet(128,7,24,3,2));
        if (!sweepFirst) client.TickPendingEnemyHealth(.5f);
        var hp = client.Put(128,5,5);
        client.ApplyPendingEnemyHealth(128,client.enemyStates[128].actor);
        Check(hp.maximum == 24 && hp.current == 7 && hp.writes == "MC" && state.enemyHealthDeferredApplied == 1,
            "expiry at capacity: sweepFirst=" + sweepFirst + ", hp=" + hp.current + "/" + hp.maximum + ", writes=" + hp.writes);
        Check(state.enemyHealthDeferredExpired == 127 && state.enemyHealthPending.Count == 1
            && state.enemyHealthPending[1].seq == 2 && state.enemyHealthSeqSeen[128] == 3,
            "expiry must retain the refreshed id and the newly bound health sequence");
    }
    static void ClientRetirementAndIsolation() {
        Time.unscaledTime = 50;
        var a = new EtgMultiplayerPlugin { IsClient = true, verboseLogs = true };
        var b = new EtgMultiplayerPlugin { IsClient = true };
        var s = a.enemyHealthState; var bHp = b.Put(1,1,2);
        for (int i = 1; i <= 35; i++) {
            a.Put(i,3,20); a.HandleEnemyHealth(Packet(i,10,20,10,2));
        }
        b.HandleEnemyHealth(Packet(1,1,2,1,2)); b.HandleEnemyHealth(Packet(90,4,5,7,0));
        for (int i = 1; i <= 32; i++) {
            a.DiscardPendingEnemyUpdates(i);
            a.tombstones.Add(i);
            a.enemyStates.Remove(i);
        }
        a.DiscardPendingEnemyUpdates(1);
        Check(s.enemyHealthSeqSeen.Count == 3 && s.enemyHealthMirrored.Count == 3 && s.enemyHealthLogAt.Count == 3,
            "permanent retirement must release only retired records before the next sweep");
        a.TickPendingEnemyHealth(.5f);
        // A timed-out replica can be rebuilt under the same ID on this floor.
        a.enemyStates.Remove(33);
        a.HandleEnemyHealth(Packet(33,17,20,9,0));
        a.TickPendingEnemyHealth(.5f);
        var rebound = a.Put(33,20,20);
        a.ApplyPendingEnemyHealth(33,a.enemyStates[33].actor);
        Check(rebound.writes == "C" && rebound.current == 10 && s.enemyHealthStale == 1 && s.enemyHealthSeqSeen[33] == 10 &&
            s.enemyHealthDeferredApplied == 0, "stale health after sweep: hp=" + rebound.current + ", applied=" + s.enemyHealthDeferredApplied);
        Check(s.enemyHealthReapplied == 1, "lost mirror after temporary unbind");
        Check(s.enemyHealthMirrored.Count == 3 && s.enemyHealthSeqSeen.Count == 3 && s.enemyHealthLogAt.Count == 3 &&
            s.enemyHealthLoggedOnce.Count == 35 && s.enemyHealthMirrored.ContainsKey(35), "retired ids removed, live ids and log-once kept");
        a.HandleEnemyHealth(Packet(33,8,20,11,0));
        Check(rebound.current == 8 && s.enemyHealthSeqSeen[33] == 11, "new health after rebind");
        a.HandleEnemyHealth(Packet(1,5,20,11,0));
        Check(!s.enemyHealthPending.ContainsKey(1) && !s.enemyHealthMirrored.ContainsKey(1), "retired health recreated");
        a.HandleEnemyHealth(Packet(90,3,3,1,2)); a.ResetEnemyHealthState(); a.ResetEnemyHealthState();
        Check(s.enemyHealthPending.Count == 0 && s.enemyHealthMirrored.Count == 0 && s.enemyHealthSeqSeen.Count == 0 &&
            s.enemyHealthLoggedOnce.Count == 0 && s.enemyHealthApplied == 36, "floor reset clears records, retains totals");
        a.tombstones.Clear();
        var replacement = a.Put(1,1,2); a.ReapplyEnemyHealthMirror(1,a.enemyStates[1].actor);
        Check(replacement.writes == "", "retired mirror cannot write replacement");
        a.HandleEnemyHealth(Packet(1,2,3,1,2));
        Check(replacement.current == 2 && bHp.current == 1 && b.enemyHealthState.enemyHealthApplied == 1, "reused id, same-id instances isolated");
        Check(b.enemyHealthState.enemyHealthSeqSeen[1] == 1 && b.enemyHealthState.enemyHealthPending[90].seq == 7 &&
            !object.ReferenceEquals(s.enemyHealthSpawnBatch,b.enemyHealthState.enemyHealthSpawnBatch), "reset/buffers isolated");
        var late = b.Put(90,1,1); b.ApplyPendingEnemyHealth(90,b.enemyStates[90].actor);
        Check(late.current == 4 && late.maximum == 5 && b.DescribeEnemyHealth().Contains(":defer1/1/0"), "other instance still replays pending record");
    }
    static void AdmissionAndIdle() {
        var a = new EtgMultiplayerPlugin(); var hp = a.Put(1,2,3); var s = a.enemyHealthState;
        var good = Packet(1,4,9,5,2); a.HandleEnemyHealth(good);
        Check(s.enemyHealthReceived == 0 && hp.writes == "", "host does not receive");
        a.IsClient = true;
        a.HandleEnemyHealth(null); var shortPacket = new byte[good.Length-1]; Array.Copy(good,shortPacket,shortPacket.Length); a.HandleEnemyHealth(shortPacket);
        foreach (int offset in new int[] {0,4,5,6,7}) {
            var bad = (byte[])good.Clone(); bad[offset] ^= 0xFF; a.HandleEnemyHealth(bad);
        }
        a.HandleEnemyHealth(Packet(1,float.NaN,9,5,2));
        Check(s.enemyHealthReceived == 0 && s.enemyHealthPending.Count == 0 && hp.writes == "", "invalid frames never reach application");
        a.HandleEnemyHealth(good); Check(s.enemyHealthReceived == 1 && hp.writes == "MC", "valid after rejections");
        var idle = new EtgMultiplayerPlugin();
        for (int i = 0; i < 8192; i++) { idle.TickEnemyHealth(.125f); idle.TickPendingEnemyHealth(.5f); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 65536; i++) { idle.TickEnemyHealth(.125f); idle.TickPendingEnemyHealth(.5f); }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(bytes == 0 && idle.attempts == 0, "idle bridge allocations/packets: " + bytes);
    }
    public static string RunHealthChecks() {
        checks = 0; SendCadence(); BatchAndRetire(); DeferredAndNativeWrites(); ExpiryAndCapacity();
        ClientRetirementAndIsolation(); AdmissionAndIdle(); LateHealthAfterRemoval(); DeferredApplicationCounts();
        RebuildHealth();
        return "W12-03 PASS: 9 groups, " + checks + " checks; packet 0xC2/8+14n, max 82; idle 65536 x 2 calls 0 B (offline C# 5)";
    }
'@
$source = (@($unit.Usings.ToString(), 'using System.Runtime.InteropServices;', $stubs, 'namespace EtgMultiplayer {',
    'public static class WireProtocol {') + $protocol + @('}',
    'internal sealed class ParticipantIdentityFlow {', (Source 'F:EtgMultiplayer.ParticipantIdentityFlow.ProtocolRevision'), '}',
    'internal static class ProjectileWire {') + $projectile +
    @('}', (Source 'T:EtgMultiplayer.EnemyHealthWire'), $domain.Source, 'public partial class EtgMultiplayerPlugin {',
    (Source "F:$owner.ProtocolRevision"), (Source "M:$owner.IsEnemySampleNewer(System.UInt32,System.UInt32)")) +
    $bridge + @((Source "M:$owner.DiscardPendingEnemyUpdates(System.Int32)"), $driver, '}', '}')) -join [Environment]::NewLine
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5' -ErrorAction Stop
[EtgMultiplayer.EtgMultiplayerPlugin]::RunHealthChecks()
