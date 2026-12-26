#requires -Version 7.0
# Use the 0xD3 codec and client queue, recording calls at the native replay boundary.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. "$root/tools/test_input_index.ps1"
$index = New-TestInputIndex -SourceFiles @(
    "$root/src/Gameplay/Combat/EtgMultiplayerEnemyDeathDrop.cs",
    "$root/src/Networking/EtgMultiplayerEnemyDeathDropWire.cs",
    "$root/src/Networking/EtgMultiplayerProjectileWire.cs",
    "$root/src/Networking/EtgMultiplayerProtocol.cs")
function Source([string]$id) { (Get-TestMember -Index $index -Id $id).Source }
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$protocol = foreach ($field in 'Magic','Revision','DatagramBudget','EnvelopeSize','MaxInnerPayload') {
    Source "F:EtgMultiplayer.WireProtocol.$field"
}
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
public class DeathDropProbe {
    $(Source "F:$owner.DeathDropPendingTtl")
    $(Source "T:$owner.EnemyDeathDropState")
    $(Source "F:$owner.enemyDeathDropState")
    const byte ProtocolRevision = WireProtocol.Revision;
    bool IsClient = true;
    long deathDropDropped, deathDropInvalid;
    static class Time { public static float unscaledTime; }
    readonly HashSet<ushort> ready = new HashSet<ushort>();
    int missingIndex = -1;
    readonly List<byte> replayed = new List<byte>();
    int firstAttempts;
    bool CanTraceDeathDrop() { return false; }
    void DeathDropTrace(string line) {}
    string DeathDropGuidFor(ushort id) { return ""; }
    string DeathDropKindName(byte kind) { return ""; }
    int DeathDropClock() { return 0; }
    void LogEnemyDeathDropClient() {}
    bool ReplayDeathDrop(EnemyDeathDropWire.Record record, bool countMissing) {
        if (countMissing) firstAttempts++;
        if (!ready.Contains(record.id) || record.index == missingIndex) return false;
        replayed.Add(record.index);
        return true;
    }
    $(Source "M:$owner.HandleEnemyDeathDrop(System.Byte[])")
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
