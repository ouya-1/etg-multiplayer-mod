#requires -Version 7.0
# Observe the arguments and client receive-to-trigger timing of the production 0x1B replay.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. "$root/tools/test_input_index.ps1"
$types = @'
static class Time { public static int frameCount; public static float unscaledTime; }
struct Vector3 {
    public float x, y, z;
    public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
}
struct Quaternion { public static readonly Quaternion identity = new Quaternion(); }
class AIActor { public ShardCluster[] clusters; }
class ShardCluster { public DebrisObject[] clusterObjects; public float rotationMultiplier; }
class GameObject {
    public DebrisObject debris;
    public T GetComponent<T>() where T : class { return debris as T; }
}
class DebrisObject {
    public GameObject gameObject;
    public float additionalHeightBoost, spin;
    public int triggers;
    public void Trigger(Vector3 force, float height, float angularVelocityModifier) {
        triggers++;
        spin = angularVelocityModifier;
        if (force.x != -1.5f || force.y != 2f || force.z != 0.25f || height != 1.25f)
            throw new Exception("Incorrect shard force or height");
    }
}
static class SpawnManager {
    public static int calls;
    public static GameObject instance;
    public static GameObject SpawnDebris(GameObject prefab, Vector3 position, Quaternion rotation) {
        calls++;
        return instance;
    }
}
'@
$files = foreach ($file in 'Gameplay/Combat/EtgMultiplayerEnemyShardFx.cs', 'Networking/EtgMultiplayerEnemyDeathDropWire.cs',
        'Networking/EtgMultiplayerEnemyShardFxWire.cs', 'Networking/EtgMultiplayerProjectileWire.cs', 'Networking/EtgMultiplayerProtocol.cs') {
    $path = "$root/src/$file"
    @{ Path = $path; Text = [IO.File]::ReadAllText($path) }
}
$index = New-TestInputIndex -VirtualSource ($files + @{ Path = 'ShardTypes.cs'; Text = $types })
function Source([string]$id) { (Get-TestMember -Index $index -Id $id).Source }
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$protocol = foreach ($field in 'Magic','Revision','DatagramBudget','EnvelopeSize','MaxInnerPayload') {
    Source "F:EtgMultiplayer.WireProtocol.$field"
}
$receive = @(
    foreach ($field in 'MsgEnemyShardBurst','EnemyShardBurstHeaderSize','EnemyShardBurstRecordSize',
            'EnemyShardBurstMaxRecords','EnemyShardBurstPendingMax') {
        Source "F:$owner.$field"
    }
    foreach ($method in 'BuildEnemyShardBurstPacket','ReadEnemyShardBurstRecord','HandleEnemyShardBurst','TickEnemyShardFx') {
        (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $method).Source
    }
)
Add-Type -CompilerOptions '/langversion:5','/nowarn:0649' -TypeDefinition @"
using System;
using System.Collections.Generic;
$types
namespace EtgMultiplayer {
static class WireProtocol { $protocol }
static class ProjectileWire {
    $(Source 'M:EtgMultiplayer.ProjectileWire.WriteUInt16(System.Byte[],System.Int32,System.UInt16)')
    $(Source 'M:EtgMultiplayer.ProjectileWire.WriteUInt32(System.Byte[],System.Int32,System.UInt32)')
}
$(Source 'T:EtgMultiplayer.EnemyShardFxWire')
static class EnemyDeathDropWire { $(Source 'F:EtgMultiplayer.EnemyDeathDropWire.HeightUnits') }
public class ShardReplayProbe {
    $receive
    static ShardReplayProbe Instance;
    const byte ProtocolRevision = WireProtocol.Revision;
    bool IsClient = true;
    long shardRecordsReceived, shardDropped, shardInvalid;
    bool CanTraceShard() { return false; }
    void ShardTrace(string line) {}
    string ShardGuidFor(ushort id) { return ""; }
    int ShardClock() { return 0; }
    $(Source "P:$owner.ShardFxReplayFrameMax")
    $(Source "T:$owner.EnemyShardBurstRecord")
    $(Source "T:$owner.EnemyShardFxState")
    $(Source "F:$owner.enemyShardFxState")
    $(Source "F:$owner.EnemyShardBurstForceUnits")
    $(Source "F:$owner.EnemyShardBurstSpawnUnits")
    $(Source "M:$owner.ReplayShardRecord($owner.EnemyShardBurstRecord)")
    $(Source "M:$owner.ReplayShardRecord($owner.EnemyShardBurstRecord,System.Boolean)")
    long shardReplayMissing, shardReplays;
    readonly AIActor actor = new AIActor();
    bool ready = true;
    ushort? preparedId;
    AIActor ShardPrefabFor(ushort id) { return ready || id == preparedId ? actor : null; }
    ShardCluster ResolveFlattenedShardCluster(AIActor prefab, byte index) { return prefab.clusters[index]; }

    void Tick(int frame) {
        Time.frameCount = frame;
        Time.unscaledTime = frame / 60f;
        TickEnemyShardFx();
    }

    void FullTableAtExpiry(bool tickFirst, ShardCluster[] clusters) {
        Instance = this;
        actor.clusters = clusters;
        ready = false;
        var scene = new DebrisObject();
        SpawnManager.instance = new GameObject { debris = scene };
        var record = new EnemyShardBurstRecord {
            id = 42, forceX = -150, forceY = 200, forceZ = 25, height = 1250
        };
        var records = new List<EnemyShardBurstRecord> { record };
        Tick(0);
        var stale = BuildEnemyShardBurstPacket(ProtocolRevision, records, 0, 1);
        for (int i = 0; i < EnemyShardBurstPendingMax - 1; i++) HandleEnemyShardBurst(stale);
        Tick(300);
        record.id = 43;
        record.cluster = 1;
        HandleEnemyShardBurst(BuildEnemyShardBurstPacket(ProtocolRevision, records, 0, 1));

        Tick(360);
        HandleEnemyShardBurst(stale);
        if (shardDropped != 1) throw new Exception("Full queue must reject overflow at exactly six seconds");

        Time.frameCount = 361;
        Time.unscaledTime = 361 / 60f;
        if (tickFirst) TickEnemyShardFx();
        record.id = 44;
        record.cluster = 2;
        HandleEnemyShardBurst(BuildEnemyShardBurstPacket(ProtocolRevision, records, 0, 1));
        if (!tickFirst) TickEnemyShardFx();
        Tick(362);
        preparedId = 44;
        Tick(368);
        if (scene.triggers != 1 || scene.spin != 0.75f || ShardFxReplayFrameMax != 7 || shardDropped != EnemyShardBurstPendingMax)
            throw new Exception("Full queue: tickFirst=" + tickFirst + ", triggers=" + scene.triggers
                + ", frames=" + ShardFxReplayFrameMax + ", dropped=" + shardDropped);
        ready = true;
        Tick(369);
        Tick(370);
        if (scene.triggers != 2 || scene.spin != -1.5f || ShardFxReplayFrameMax != 69 || shardReplays != 2
            || shardRecordsReceived != EnemyShardBurstPendingMax + 2 || shardReplayMissing != shardRecordsReceived
            || shardInvalid != 0 || shardDropped != EnemyShardBurstPendingMax)
            throw new Exception("Lost live shard, replayed stale shard or counted retries as first attempts");
    }

    public void Run() {
        var template = new DebrisObject { gameObject = new GameObject() };
        float[] expected = { 0f, -1.5f, 0.75f };
        actor.clusters = Array.ConvertAll(expected, spin => new ShardCluster {
            rotationMultiplier = spin, clusterObjects = new[] { template }
        });
        var record = new EnemyShardBurstRecord {
            id = 42, objectIndex = 1, forceX = -150, forceY = 200, forceZ = 25, height = 1250
        };
        SpawnManager.calls = 0;
        SpawnManager.instance = new GameObject { debris = new DebrisObject() };
        if (ReplayShardRecord(record, true) || SpawnManager.calls != 0 || SpawnManager.instance.debris.triggers != 0)
            throw new Exception("Invalid object index spawned debris");
        record.objectIndex = 0;
        var errors = new List<string>();
        for (byte i = 0; i < expected.Length; i++) {
            record.cluster = i;
            var debris = new DebrisObject();
            SpawnManager.instance = new GameObject { debris = debris };
            if (!ReplayShardRecord(record, true) || SpawnManager.calls != i + 1 || debris.triggers != 1)
                throw new Exception("Expected one spawn and trigger for cluster " + i);
            if (debris.spin != expected[i]) errors.Add("expected " + expected[i] + ", got " + debris.spin);
        }
        if (errors.Count > 0) throw new Exception("Shard rotation: " + string.Join("; ", errors));

        Instance = this;
        record.hostFrame = 9000;
        var packet = BuildEnemyShardBurstPacket(ProtocolRevision, new List<EnemyShardBurstRecord> { record }, 0, 1);
        var scene = new DebrisObject();
        SpawnManager.instance = new GameObject { debris = scene };
        Tick(100);
        HandleEnemyShardBurst(packet);
        if (scene.triggers != 1 || ShardFxReplayFrameMax != 0)
            throw new Exception("Immediate replay must take zero client frames");

        ready = false;
        Tick(110);
        HandleEnemyShardBurst(packet);
        for (int frame = 111; frame <= 140; frame++) Tick(frame);
        if (scene.triggers != 1 || ShardFxReplayFrameMax != 0)
            throw new Exception("Missing prefab counted as a successful replay");
        ready = true;
        Tick(141);
        if (scene.triggers != 2 || ShardFxReplayFrameMax != 31)
            throw new Exception("Expected 2 triggers and 31 client frames, got " + scene.triggers + " and " + ShardFxReplayFrameMax);

        ready = false;
        HandleEnemyShardBurst(packet);
        ready = true;
        Tick(143);
        if (scene.triggers != 3 || ShardFxReplayFrameMax != 31)
            throw new Exception("Short retry overwrote the longest delay");
        ready = false;
        HandleEnemyShardBurst(packet);
        ready = true;
        Tick(543);
        if (shardDropped != 1 || scene.triggers != 3 || ShardFxReplayFrameMax != 31)
            throw new Exception("Expired record affected replay or maximum delay");

        new ShardReplayProbe().FullTableAtExpiry(true, actor.clusters);
        new ShardReplayProbe().FullTableAtExpiry(false, actor.clusters);
    }
}
}
"@
[EtgMultiplayer.ShardReplayProbe]::new().Run()
'PASS 0x1B shard rotation (zero, negative, positive), force, height, single trigger and invalid object index'
'PASS 0x1B client receive-to-trigger delay: immediate 0, pending 31, shorter retry and expiry'
'PASS 0x1B full queue: six-second boundary, receive before/after tick, live shard, delays and counters'
