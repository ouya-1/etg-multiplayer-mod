#requires -Version 7.0
# Exercise the 0xD3 and 0x1B client queues and their shared diagnostic line.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. "$root/tools/test_input_index.ps1"
$index = New-TestInputIndex -SourceFiles @(
    "$root/src/Gameplay/Combat/EtgMultiplayerEnemyDeathDrop.cs",
    "$root/src/Gameplay/Combat/EtgMultiplayerEnemyShardFx.cs",
    "$root/src/Networking/EtgMultiplayerEnemyDeathDropWire.cs",
    "$root/src/Networking/EtgMultiplayerEnemyShardFxWire.cs",
    "$root/src/Networking/EtgMultiplayerProjectileWire.cs",
    "$root/src/Networking/EtgMultiplayerProtocol.cs")
function Source([string]$id) { (Get-TestMember -Index $index -Id $id).Source }
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$protocol = foreach ($field in 'Magic','Revision','DatagramBudget','EnvelopeSize','MaxInnerPayload') {
    Source "F:EtgMultiplayer.WireProtocol.$field"
}
$shards = @(
    foreach ($field in 'MsgEnemyShardBurst','EnemyShardBurstHeaderSize','EnemyShardBurstRecordSize',
            'EnemyShardBurstMaxRecords','EnemyShardBurstPendingMax','enemyShardFxState') {
        Source "F:$owner.$field"
    }
    foreach ($method in 'BuildEnemyShardBurstPacket','ReadEnemyShardBurstRecord','HandleEnemyShardBurst','TickEnemyShardFx') {
        (Get-TestMember -Index $index -TypeName $owner -Kind Method -Name $method).Source
    }
)
Add-Type -CompilerOptions '/langversion:5','/nowarn:0649' -TypeDefinition @"
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
static class WireProtocol { $protocol }
static class ProjectileWire {
    $(Source 'M:EtgMultiplayer.ProjectileWire.WriteUInt16(System.Byte[],System.Int32,System.UInt16)')
    $(Source 'M:EtgMultiplayer.ProjectileWire.WriteUInt32(System.Byte[],System.Int32,System.UInt32)')
}
$(Source 'T:EtgMultiplayer.EnemyDeathDropWire')
$(Source 'T:EtgMultiplayer.EnemyShardFxWire')
public class DeathDropProbe {
    $(Source "T:$owner.EnemyShardBurstRecord")
    $(Source "T:$owner.EnemyShardFxState")
    $shards
    $(Source "F:$owner.DeathDropPendingTtl")
    $(Source "T:$owner.EnemyDeathDropState")
    $(Source "F:$owner.enemyDeathDropState")
    const byte ProtocolRevision = WireProtocol.Revision;
    bool IsClient = true;
    long deathDropMissing, deathDropDropped, deathDropInvalid;
    long shardRecordsReceived, shardReplays, shardReplayMissing, shardDropped, shardInvalid;
    static class Time { public static float unscaledTime; public static int frameCount; }
    readonly List<string> lines = new List<string>();
    void LogBoth(string line) { lines.Add(line); }
    readonly HashSet<ushort> ready = new HashSet<ushort>();
    int missingIndex = -1;
    readonly List<byte> replayed = new List<byte>();
    int firstAttempts;
    bool CanTraceDeathDrop() { return false; }
    void DeathDropTrace(string line) {}
    string DeathDropGuidFor(ushort id) { return ""; }
    string DeathDropKindName(byte kind) { return ""; }
    int DeathDropClock() { return 0; }
    bool CanTraceShard() { return false; }
    void ShardTrace(string line) {}
    string ShardGuidFor(ushort id) { return ""; }
    int ShardClock() { return 0; }
    bool ReplayShardRecord(EnemyShardBurstRecord record, bool countMissing = true) {
        if (countMissing) shardReplayMissing++;
        return false;
    }
    bool ReplayDeathDrop(EnemyDeathDropWire.Record record, bool countMissing) {
        if (countMissing) firstAttempts++;
        if (!ready.Contains(record.id) || record.index == missingIndex) return false;
        replayed.Add(record.index);
        return true;
    }
    $(Source "M:$owner.HandleEnemyDeathDrop(System.Byte[])")
    $(Source "M:$owner.LogEnemyDeathDropClient")
    $(Source "M:$owner.TickEnemyDeathDrop")
    $(Source "M:$owner.RetryPendingDeathDrops(System.Int32)")

    static EnemyDeathDropWire.Record Drop(ushort id, byte index) {
        return new EnemyDeathDropWire.Record {
            id = id, index = index, kind = EnemyDeathDropWire.KindDebris,
            nameHash = EnemyDeathDropWire.NameHash("debris" + index)
        };
    }
    void Receive(params EnemyDeathDropWire.Record[] records) {
        HandleEnemyDeathDrop(EnemyDeathDropWire.Build(ProtocolRevision, records, 0, records.Length));
    }
    void Expect(string expected) {
        string actual = String.Join(",", replayed);
        if (actual != expected) throw new Exception("expected " + expected + ", got " + actual);
    }
    void Tick(int frame, float seconds) {
        Time.frameCount = frame;
        Time.unscaledTime = seconds;
        TickEnemyShardFx();
        TickEnemyDeathDrop();
    }
    public void LogExpiry(bool shard) {
        Time.unscaledTime = 0;
        if (shard) {
            var records = new List<EnemyShardBurstRecord> { new EnemyShardBurstRecord { id = 1 } };
            HandleEnemyShardBurst(BuildEnemyShardBurstPacket(ProtocolRevision, records, 0, 1));
        } else {
            Receive(Drop(1, 0));
        }
        Tick(0, 0);
        Tick(360, 6);
        if (lines.Count != 1) throw new Exception("Expected just the initial line at the six-second deadline");
        Tick(375, 6.25f);
        Tick(376, 6.27f);
        if (shard) ExpectUpdate("shardDropped", shardDropped);
        else ExpectUpdate("dropped", deathDropDropped);
    }
    public void LogInvalid(bool shard) {
        Tick(0, 0);
        if (lines.Count != 1 || !lines[0].StartsWith("DEATH-DROP-CLIENT tc="))
            throw new Exception("Missing initial death-drop line");
        if (shard) HandleEnemyShardBurst(new byte[0]);
        else HandleEnemyDeathDrop(new byte[0]);
        Tick(14, 0.2f);
        if (lines.Count != 1) throw new Exception("Logged before the 15-frame throttle elapsed");
        Tick(15, 0.25f);
        if (shard) ExpectUpdate("shardInvalid", shardInvalid);
        else ExpectUpdate("invalid", deathDropInvalid);
    }
    void ExpectUpdate(string field, long count) {
        if (count != 1 || lines.Count != 2 || !lines[1].Contains(" " + field + "=1 "))
            throw new Exception(field + "=" + count + ", expected one update after initial line, got " + (lines.Count - 1));
        Tick(Time.frameCount + 15, Time.unscaledTime + 0.25f);
        if (lines.Count != 2) throw new Exception("Repeated unchanged " + field);
    }
    public void ReceiveAfterBinding() {
        Time.unscaledTime = 0;
        Receive(Drop(1, 0), Drop(1, 1));
        TickEnemyDeathDrop();
        // The enemy spawn drain follows the retry tick. Next frame receives first.
        ready.Add(1);
        ready.Add(2);
        Time.unscaledTime = 0.02f;
        Receive(Drop(2, 2));
        Expect("2");
        Receive(Drop(1, 3));
        Expect("2,0,1,3");
        TickEnemyDeathDrop();
        TickEnemyDeathDrop();
        Expect("2,0,1,3");
    }
    public void MissingPrefab() {
        Time.unscaledTime = 0;
        Receive(Drop(1, 0), Drop(1, 1));
        ready.Add(1);
        missingIndex = 0;
        Time.unscaledTime = 6;
        Receive(Drop(1, 2), Drop(1, 3));
        Expect("1,2,3");
        missingIndex = -1;
        Time.unscaledTime = 6.25f;
        Receive(Drop(1, 4));
        TickEnemyDeathDrop();
        Expect("1,2,3,4");
        if (deathDropDropped != 1 || firstAttempts != 5)
            throw new Exception("retry changed the original expiry or first-attempt count");
    }
    public void Run() {
        Time.unscaledTime = 0;
        ready.Add(0);
        Receive(Drop(1, 0), Drop(2, 1), Drop(1, 2), Drop(0, 3));
        Expect("3");
        Time.unscaledTime = 1;
        Receive(Drop(2, 4), Drop(1, 5), Drop(2, 6));
        TickEnemyDeathDrop();
        Expect("3");

        // The first batch is still valid at exactly six seconds.
        Time.unscaledTime = 6;
        ready.Add(1);
        TickEnemyDeathDrop();
        Expect("3,0,2,5");
        // Only index 1 has expired. The later records retain their own deadlines.
        Time.unscaledTime = 6.25f;
        ready.Add(2);
        TickEnemyDeathDrop();
        TickEnemyDeathDrop();
        Expect("3,0,2,5,4,6");
        if (deathDropDropped != 1 || deathDropInvalid != 0 || firstAttempts != 7)
            throw new Exception("incorrect expiry, validation or retry accounting");
    }
}
}
"@
[EtgMultiplayer.DeathDropProbe]::new().Run()
[EtgMultiplayer.DeathDropProbe]::new().ReceiveAfterBinding()
[EtgMultiplayer.DeathDropProbe]::new().MissingPrefab()
'PASS 0xD3 immediate replay, binding and pending order across batches, independent bodies, missing prefab and six-second expiry'
$failures = foreach ($shard in $false,$true) {
    foreach ($scenario in 'LogExpiry','LogInvalid') {
        try { [EtgMultiplayer.DeathDropProbe]::new().$scenario($shard) }
        catch { $_.Exception.GetBaseException().Message }
    }
}
if ($failures) { throw ($failures -join [Environment]::NewLine) }
'PASS 0xD3 and 0x1B isolated expiry and invalid diagnostics, 15-frame throttle and unchanged silence'
