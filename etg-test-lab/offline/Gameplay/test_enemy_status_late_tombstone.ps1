#requires -Version 7.0
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$sources = foreach ($file in Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src')) {
    @{ Path = $file.FullName; Text = Get-Content -LiteralPath $file.FullName -Raw }
}
$types = 'public class AIActor {} namespace UnityEngine { public struct Color {} }'
$index = New-TestInputIndex -VirtualSource ($sources + @{ Path = 'StatusTypes.cs'; Text = $types })
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$methods = foreach ($name in 'HandleEnemyStatus','DiscardPendingEnemyUpdates','DropEnemyStatusVfx','IsEnemyTombstoned',
                            'DeferEnemyStatus','TickPendingEnemyStatus','ExpirePendingEnemyStatus','ApplyPendingEnemyStatus') {
    (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $name).Source
}
$pendingMembers = foreach ($id in "T:$plugin.PendingEnemyStatus", "F:$plugin.enemyStatusPending",
                                "F:$plugin.EnemyStatusPendingMax", "F:$plugin.EnemyStatusPendingSeconds") {
    (Get-TestMember -Index $index -Id $id).Source
}

$harness = @"
using System;
using System.Collections.Generic;
using UnityEngine;
$((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.TombstoneLedger').Source)
namespace UnityEngine {
    public static class Time { public static float unscaledTime; }
    public static class Object { public static void Destroy(GameObject target) {} }
    public class GameObject { public GameObject transform, parent, gameObject; }
    public static class SpawnManager { public static void Despawn(GameObject target) {} }
    public struct Color {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r=r; this.g=g; this.b=b; this.a=a; }
    }
}
public class AIActor {}
public class EnemyState { public AIActor actor; }
public static class EnemyStatusWire {
    public const int HeaderSize=8, FlashColliderOffset=12, EliteKindOffset=16;
}
public class EnemyStatusLateTombstoneHarness {
    const int EnemyStatusRecordSize=17;
    class EnemyStatusCounters {
        public int enemyStatusReceived, enemyStatusMissing, VfxRemoved;
        public int enemyStatusDeferred, enemyStatusDeferredApplied, enemyStatusDeferredExpired, enemyStatusDeferLogged;
        public float PendingTimer;
        public readonly List<int> PendingScratch = new List<int>();
    }
    $($pendingMembers -join [Environment]::NewLine)
    readonly EnemyStatusCounters enemyStatusState = new EnemyStatusCounters();
    $((Get-TestMember -Index $index -Id "F:$plugin.enemyStatusSequenceSeen").Source)
    readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    readonly TombstoneLedger exactDeadEnemyIds = new TombstoneLedger();
    readonly Dictionary<int, float> removedEnemyIds = new Dictionary<int, float>();
    readonly HashSet<int> pendingToadieEvents = new HashSet<int>();
    readonly HashSet<int> pendingTransmogrifiedIds = new HashSet<int>();
    readonly HashSet<int> pendingEnemySpawnAt = new HashSet<int>();
    readonly HashSet<int> pendingEnemyPoses = new HashSet<int>();
    class HealthState {
        public readonly HashSet<int> enemyHealthPending = new HashSet<int>();
        public readonly HashSet<int> enemyHealthSeqSeen = new HashSet<int>();
        public readonly HashSet<int> enemyHealthMirrored = new HashSet<int>();
        public readonly HashSet<int> enemyHealthLogAt = new HashSet<int>();
    }
    readonly HealthState enemyHealthState = new HealthState();
    class FormState {
        public readonly HashSet<int> Pending = new HashSet<int>();
        public readonly Dictionary<int, byte> SeqSeen = new Dictionary<int, byte>();
    }
    readonly FormState enemyFormState = new FormState();
    class EnemyStatusVfx {
        public readonly List<GameObject> objects = new List<GameObject>();
        public GameObject stunVfx = null, fearVfx = null, debuffVfx = null;
    }
    readonly Dictionary<int, EnemyStatusVfx> enemyStatusVfxByEntity = new Dictionary<int, EnemyStatusVfx>();
    void DropEnemyEliteMarker(int id) {}
    int deferred { get { return enemyStatusState.enemyStatusDeferred; } }
    int applied, appliedId = -1;
    byte appliedFlags;
    void LogBoth(string message) {}
    void ReceiveEnemyFlashSequence(int id, byte flashSeq, int flashCollider) {}
    void ApplyEnemyStatusToActor(int id, AIActor actor, byte flags, Color tint, byte eliteKind) {
        applied++;
        appliedId = id;
        appliedFlags = flags;
    }
    $($methods -join [Environment]::NewLine)
    void Retire(int id) {
        DiscardPendingEnemyUpdates(id);
        exactDeadEnemyIds.Add(id);
        DropEnemyStatusVfx(id);
        enemyStates.Remove(id);
    }
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static byte[] Frame(ushort id, uint sequence = 100, byte flags = 1) {
        byte[] data = new byte[8 + EnemyStatusRecordSize];
        data[6] = 1;
        int off = 8;
        Array.Copy(BitConverter.GetBytes(id), 0, data, off, 2);
        data[off + 2] = flags;
        data[off + 3] = 10; data[off + 4] = 20; data[off + 5] = 30; data[off + 6] = 255;
        data[off + 7] = 2;
        Array.Copy(BitConverter.GetBytes(sequence), 0, data, off + 8, 4);
        Array.Copy(BitConverter.GetBytes(-1), 0, data, off + 12, 4);
        return data;
    }
    public void RefreshPending(float now, bool sweepFirst, int expectedExpired) {
        Time.unscaledTime = 0f;
        HandleEnemyStatus(Frame(5, 100));
        Time.unscaledTime = now;
        if (sweepFirst) TickPendingEnemyStatus(0.5f);
        HandleEnemyStatus(Frame(5, 101, 2));
        if (!sweepFirst) TickPendingEnemyStatus(0.5f);
        HandleEnemyStatus(Frame(5, 100));

        AIActor actor = new AIActor();
        ApplyPendingEnemyStatus(5, actor);
        ApplyPendingEnemyStatus(5, actor);
        Check(deferred == 2 && enemyStatusSequenceSeen[5] == 101 && enemyStatusPending.Count == 0
            && applied == 1 && appliedId == 5 && appliedFlags == 2 && enemyStatusState.enemyStatusDeferredApplied == 1,
            "refresh failed to reject stale status or replay the newest status exactly once");
        Check(enemyStatusState.enemyStatusDeferredExpired == expectedExpired,
            "refresh at " + now + ", sweepFirst=" + sweepFirst + ": expected expired=" + expectedExpired
            + ", got " + enemyStatusState.enemyStatusDeferredExpired);
    }
    public void FullPendingTable(bool sweepFirst) {
        Time.unscaledTime = 0f;
        HandleEnemyStatus(Frame(0));
        Time.unscaledTime = 1f;
        for (ushort id = 1; id < 64; id++) HandleEnemyStatus(Frame(id));
        Time.unscaledTime = 5.9f;
        HandleEnemyStatus(Frame(1, 101));
        HandleEnemyStatus(Frame(64));
        Check(enemyStatusPending.Count == 64 && !enemyStatusSequenceSeen.ContainsKey(64)
            && enemyStatusPending.ContainsKey(0) && enemyStatusSequenceSeen[1] == 101 && deferred == 65,
            "live full table lost an entry, rejected a refresh or consumed a new sequence");

        Time.unscaledTime = 6f;
        if (sweepFirst) TickPendingEnemyStatus(0.5f);
        HandleEnemyStatus(Frame(64));
        if (!sweepFirst) TickPendingEnemyStatus(0.5f);
        Check(enemyStatusPending.ContainsKey(64) && enemyStatusPending.Count == 64,
            "six-second expiry: sweepFirst=" + sweepFirst + ", pending=" + enemyStatusPending.Count
            + ", admitted=" + enemyStatusPending.ContainsKey(64));
        Check(!enemyStatusPending.ContainsKey(0) && enemyStatusSequenceSeen[64] == 100
            && enemyStatusState.enemyStatusDeferredExpired == 2 && deferred == 66,
            "expected one capacity rejection and one expired record");
        AIActor actor = new AIActor();
        ApplyPendingEnemyStatus(64, actor);
        ApplyPendingEnemyStatus(64, actor);
        HandleEnemyStatus(Frame(0, 99));
        Check(applied == 1 && appliedId == 64 && enemyStatusState.enemyStatusDeferredApplied == 1
            && enemyStatusPending.Count == 63 && !enemyStatusPending.ContainsKey(0),
            "binding replayed the wrong record or expiry admitted an older sequence");
        Time.unscaledTime = 7f;
        TickPendingEnemyStatus(0.5f);
        Check(enemyStatusPending.Count == 1 && enemyStatusPending.ContainsKey(1), "refreshed live status lost");
    }
    public void Run() {
        exactDeadEnemyIds.Add(7);
        HandleEnemyStatus(Frame(7));
        Check(enemyStatusState.enemyStatusReceived == 1, "late tombstone packet was not received");
        Check(enemyStatusState.enemyStatusMissing == 0 && deferred == 0, "tombstone entered missing/deferred path");
        Check(enemyStatusPending.Count == 0 && !enemyStatusSequenceSeen.ContainsKey(7), "tombstone consumed pending state or sequence");

        HandleEnemyStatus(Frame(8));
        Check(enemyStatusState.enemyStatusMissing == 1 && deferred == 1 && enemyStatusPending.ContainsKey(8), "unbound live enemy did not defer");
        Check(enemyStatusSequenceSeen.ContainsKey(8), "deferred live enemy sequence was not remembered");

        enemyStates[9] = new EnemyState { actor = new AIActor() };
        HandleEnemyStatus(Frame(9));
        Check(applied == 1 && !enemyStatusPending.ContainsKey(9), "bound live enemy did not apply");
        Check(enemyStatusState.enemyStatusReceived == 3, "receiver count drifted");

        enemyStates[0] = new EnemyState { actor = new AIActor() };
        HandleEnemyStatus(Frame(0));
        Check(applied == 2 && enemyStatusSequenceSeen.Count == 3, "missing live or pending baseline");
        Retire(0);
        Retire(0);
        Retire(8);
        Check(enemyStatusSequenceSeen.Count == 1 && enemyStatusSequenceSeen.ContainsKey(9),
            "retired status sequences retained, total including one survivor: " + enemyStatusSequenceSeen.Count);
        HandleEnemyStatus(Frame(0, 101));
        HandleEnemyStatus(Frame(8, 101));
        Check(enemyStatusPending.Count == 0 && enemyStatusSequenceSeen.Count == 1 && deferred == 1,
            "late records repopulated retired status");

        HandleEnemyStatus(Frame(9, 99));
        Check(applied == 2, "retiring another replica reset live sequence");
        DropEnemyStatusVfx(9);
        enemyStates.Remove(9);
        HandleEnemyStatus(Frame(9, 100));
        Check(deferred == 1, "temporary unbind admitted a duplicate");
        enemyStates[9] = new EnemyState { actor = new AIActor() };
        HandleEnemyStatus(Frame(9, 101));
        Check(applied == 3 && enemyStatusSequenceSeen[9] == 101, "rebound replica missed fresh status");
    }
}
"@
$code = $harness
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $code
[EnemyStatusLateTombstoneHarness]::new().Run()
[EnemyStatusLateTombstoneHarness]::new().FullPendingTable($true)
[EnemyStatusLateTombstoneHarness]::new().FullPendingTable($false)
foreach ($sweepFirst in $true, $false) {
    [EnemyStatusLateTombstoneHarness]::new().RefreshPending(5.9, $sweepFirst, 0)
    [EnemyStatusLateTombstoneHarness]::new().RefreshPending(6, $sweepFirst, 1)
    [EnemyStatusLateTombstoneHarness]::new().RefreshPending(6.1, $sweepFirst, 1)
}
'ENEMY-STATUS-PENDING PASS: full table, six-second expiry in both orders, refresh, sequence and single replay'
'ENEMY-STATUS-LATE-TOMBSTONE PASS: retirement frees sequences, late records drop, temporary unbind preserves ordering'
