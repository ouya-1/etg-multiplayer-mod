#requires -Version 7.0
# Exercise 0xD2 reception and retries up to the point where the renderer takes the actor.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. "$root/tools/test_input_index.ps1"
$index = New-TestInputIndex -SourceFiles @(
    "$root/src/Gameplay/Combat/EtgMultiplayerEnemyChildAnimator.cs",
    "$root/src/Networking/EtgMultiplayerEnemyChildAnimatorWire.cs",
    "$root/src/Networking/EtgMultiplayerProjectileWire.cs",
    "$root/src/Networking/EtgMultiplayerProtocol.cs")
function Source([string]$id) { (Get-TestMember -Index $index -Id $id).Source }
$protocol = foreach ($field in 'Magic','Revision','DatagramBudget','EnvelopeSize','MaxInnerPayload') {
    Source "F:EtgMultiplayer.WireProtocol.$field"
}
$codec = foreach ($method in 'WriteUInt16(System.Byte[],System.Int32,System.UInt16)',
    'WriteUInt32(System.Byte[],System.Int32,System.UInt32)', 'WriteSingle(System.Byte[],System.Int32,System.Single)',
    'ReadSingle(System.Byte[],System.Int32)') { Source "M:EtgMultiplayer.ProjectileWire.$method" }
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$apply = Source "M:$owner.ApplyEnemyChildRecord(EtgMultiplayer.EnemyChildAnimatorWire.Record)"
$render = $apply.IndexOf('EnemyChildEntity entity = EnemyChildEntityFor(')
$receive = $apply.Substring(0, $render) + 'presented.Add(actor); sequences.Add(record.seq); return true; }'
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
namespace EtgMultiplayer {
static class WireProtocol { $protocol }
static class ProjectileWire {
    $(Source 'T:EtgMultiplayer.ProjectileWire.FloatBits')
    $codec
}
$(Source 'T:EtgMultiplayer.EnemyChildAnimatorWire')
public class ChildPendingProbe {
    $(Source "F:$owner.EnemyChildPendingSeconds")
    $(Source "F:$owner.EnemyChildPendingMax")
    $(Source "T:$owner.EnemyChildPending")
    static class Time { public static float unscaledTime = 0; public static int frameCount = 0; }
    class AIActor { public string EnemyGuid = "enemy"; }
    class EnemyState { public AIActor actor; public string guid = "enemy"; }
    class EnemyChildEntity { public AIActor actor = null; }
    class State {
        public readonly Dictionary<int,EnemyChildPending> enemyChildPending = new Dictionary<int,EnemyChildPending>();
        public readonly List<int> enemyChildPendingKeys = new List<int>();
        public readonly List<ushort> enemyChildStale = new List<ushort>();
        public readonly Dictionary<ushort,EnemyChildEntity> enemyChildEntities = new Dictionary<ushort,EnemyChildEntity>();
        public int enemyChildReceived, enemyChildRejected, enemyChildPendingExpired, enemyChildQueuedPending, enemyChildPendingOverflow;
        public int enemyChildStaleSeq = 0;
    }
    readonly State childAnimState = new State();
    readonly Dictionary<int,EnemyState> enemyStates = new Dictionary<int,EnemyState>();
    readonly HashSet<int> tombstones = new HashSet<int>();
    readonly AIActor dying = new AIActor();
    readonly List<AIActor> presented = new List<AIActor>();
    readonly List<uint> sequences = new List<uint>();
    const byte ProtocolRevision = WireProtocol.Revision;
    bool IsClient = true;
    bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
    AIActor EnemyVfxDyingBodyFor(ushort id) { return id == 1 ? dying : null; }
    bool EnemyChildTraceOn() { return false; }
    void EnemyChildTrace(string line) {}
    void RemoveEnemyChildEntity(ushort id) { throw new Exception("unexpected view removal"); }
    void ObserveEnemyChildren(int frame) {}
    void LogEnemyChildSummary() {}
    $(Source "M:$owner.EnemyChildClientActor(System.UInt16,System.String@)")
    $receive
    $(Source "M:$owner.HandleEnemyChildAnimator(System.Byte[])")
    $(Source "M:$owner.QueueEnemyChildRecord(EtgMultiplayer.EnemyChildAnimatorWire.Record)")
    $(Source "M:$owner.TickEnemyChildAnimatorClient")
    void Receive(ushort id, uint seq = 1, byte slot = 0, uint path = 1) {
        var record = new EnemyChildAnimatorWire.Record { id = id, slot = slot, pathHash = path, seq = seq };
        HandleEnemyChildAnimator(EnemyChildAnimatorWire.Build(new[] { record }, 0, 1, ProtocolRevision));
    }
    public void BindAndReceive(uint queued, uint incoming, float delay, byte slot, uint path, string expected) {
        Time.unscaledTime = 0;
        Receive(600, queued, 2);
        enemyStates[600] = new EnemyState { actor = new AIActor() };
        Time.unscaledTime = delay;
        Receive(600, incoming, slot, path);
        TickEnemyChildAnimatorClient();
        string actual = String.Join(",", sequences);
        if (childAnimState.enemyChildPendingExpired != (delay > EnemyChildPendingSeconds ? 1 : 0))
            throw new Exception("incorrect pending expiry count");
        if (actual != expected || childAnimState.enemyChildPending.Count != 0)
            throw new Exception("on bind: expected " + expected + ", got " + actual + ", pending=" + childAnimState.enemyChildPending.Count);
    }
    public void RefreshBeforeBind(float delay, bool sweepFirst, int expired) {
        Time.unscaledTime = 0;
        Receive(600, 8, 2);
        Time.unscaledTime = delay;
        if (sweepFirst) TickEnemyChildAnimatorClient();
        Receive(600, 9, 2);
        enemyStates[600] = new EnemyState { actor = new AIActor() };
        TickEnemyChildAnimatorClient();
        TickEnemyChildAnimatorClient();
        if (String.Join(",", sequences) != "9" || childAnimState.enemyChildPending.Count != 0)
            throw new Exception("Expected only the replacement to reach the renderer");
        if (childAnimState.enemyChildPendingExpired != expired || childAnimState.enemyChildQueuedPending != 1 + expired)
            throw new Exception("Refresh before bind: expected expired/queued=" + expired + "/" + (1 + expired)
                + ", got " + childAnimState.enemyChildPendingExpired + "/" + childAnimState.enemyChildQueuedPending);
    }
    public void FullTableAtExpiry(bool sweepFirst) {
        Time.unscaledTime = 0;
        for (ushort id = 100; id < 116; id++)
            for (byte slot = 0; slot < 16; slot++) Receive(id, 1, slot);
        Time.unscaledTime = 3;
        Receive(100, 2);
        Time.unscaledTime = 4;
        Receive(600, 7);
        if (childAnimState.enemyChildPending.Count != 256 || childAnimState.enemyChildPendingOverflow != 1
            || childAnimState.enemyChildPendingExpired != 0 || childAnimState.enemyChildQueuedPending != 256)
            throw new Exception("All 256 slots are live at the four-second deadline");

        Time.unscaledTime = 4.1f;
        if (sweepFirst) TickEnemyChildAnimatorClient();
        var refreshed = new AIActor();
        enemyStates[100] = new EnemyState { actor = refreshed };
        Receive(600, 9);
        if (presented.Count != 0) throw new Exception("Admission replayed another slot before Tick");
        var incoming = new AIActor();
        enemyStates[600] = new EnemyState { actor = incoming };
        TickEnemyChildAnimatorClient();
        TickEnemyChildAnimatorClient();
        if (presented.Count != 2 || !presented.Contains(refreshed) || !presented.Contains(incoming)
            || sequences[presented.IndexOf(refreshed)] != 2 || sequences[presented.IndexOf(incoming)] != 9
            || childAnimState.enemyChildPending.Count != 0 || childAnimState.enemyChildPendingExpired != 255
            || childAnimState.enemyChildQueuedPending != 257 || childAnimState.enemyChildPendingOverflow != 1)
            throw new Exception("Full table: sweepFirst=" + sweepFirst + ", sequences=" + String.Join(",", sequences)
                + ", expired/queued/overflow=" + childAnimState.enemyChildPendingExpired + "/"
                + childAnimState.enemyChildQueuedPending + "/" + childAnimState.enemyChildPendingOverflow);
    }
    public void Run() {
        tombstones.Add(1);
        Receive(1);
        if (presented.Count != 1 || presented[0] != dying) throw new Exception("dying actor lost its animation");
        for (ushort id = 2; id < EnemyChildPendingMax + 2; id++) {
            tombstones.Add(id);
            Receive(id);
        }
        Receive(500);
        Receive(501);
        if (childAnimState.enemyChildReceived != EnemyChildPendingMax + 3 || childAnimState.enemyChildQueuedPending != 2 ||
            childAnimState.enemyChildPending.Count != 2 || childAnimState.enemyChildPendingOverflow != 0)
            throw new Exception("bodyless tombstones displaced live animation: queued=" + childAnimState.enemyChildQueuedPending +
                " overflow=" + childAnimState.enemyChildPendingOverflow);
        tombstones.Add(500);
        var live = new AIActor();
        enemyStates[501] = new EnemyState { actor = live };
        TickEnemyChildAnimatorClient();
        if (presented.Count != 2 || presented[1] != live || childAnimState.enemyChildPending.Count != 0 ||
            childAnimState.enemyChildPendingExpired != 0) throw new Exception("retry must release tombstone and present live actor");
    }
}
}
"@
[EtgMultiplayer.ChildPendingProbe]::new().Run()
[EtgMultiplayer.ChildPendingProbe]::new().BindAndReceive(8, 7, 0, 2, 1, '8')
[EtgMultiplayer.ChildPendingProbe]::new().BindAndReceive(8, 8, 4, 2, 1, '8')
[EtgMultiplayer.ChildPendingProbe]::new().BindAndReceive(1, [uint32]::MaxValue, 1, 2, 1, '1')
[EtgMultiplayer.ChildPendingProbe]::new().BindAndReceive([uint32]::MaxValue, 1, 1, 2, 1, '1')
[EtgMultiplayer.ChildPendingProbe]::new().BindAndReceive(8, 7, 4.1, 2, 1, '7')
[EtgMultiplayer.ChildPendingProbe]::new().BindAndReceive(8, 7, 1, 3, 1, '7,8')
[EtgMultiplayer.ChildPendingProbe]::new().BindAndReceive(8, 7, 1, 2, 2, '7,8')
'PASS 0xD2 tombstones, dying body, capacity, live replay, bind order, wraparound, expiry, slot and path isolation'
[EtgMultiplayer.ChildPendingProbe]::new().RefreshBeforeBind(4, $false, 0)
[EtgMultiplayer.ChildPendingProbe]::new().RefreshBeforeBind(4.1, $true, 1)
[EtgMultiplayer.ChildPendingProbe]::new().RefreshBeforeBind(4.1, $false, 1)
'PASS 0xD2 pending replacement at the deadline and after expiry with either receive/tick order'
[EtgMultiplayer.ChildPendingProbe]::new().FullTableAtExpiry($true)
[EtgMultiplayer.ChildPendingProbe]::new().FullTableAtExpiry($false)
'PASS 0xD2 full table at four seconds, expired capacity in both orders and replay only on Tick'
