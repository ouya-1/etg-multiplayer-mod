#requires -Version 7.0
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../contracts/PacketDomainProjection.ps1')
$index = New-PacketDomainIndex
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
function Source([string]$id) { (Get-TestMember -Index $index -Id $id).Source }
$members = @(
    Source "T:$plugin.FuselierTrapsState"
    Source "T:$plugin.FuselierTrapReplica"
    Source "F:$plugin.fuselierTrapsState"
    Source "F:$plugin.FuselierPendingCapacity"
    Source "F:$plugin.FuselierPendingLifetime"
    foreach ($name in 'HandleFuselierTraps','ClearFuselierTrapEnemy','ClearFuselierTrapPending',
        'RemoveFuselierTrapPending','RetryFuselierTrapPending','DrainFuselierTrapPending',
        'TryCreateFuselierTrapReplica','HandleFuselierTrapRecord') {
        (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $name).Source
    }
)

# Receive actual 0xF3 packets before either owner is defined. Observe spawns at the Unity boundary.
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace EtgMultiplayer {
    static class WireProtocol {
        $(Source 'F:EtgMultiplayer.WireProtocol.Magic')
        $(Source 'F:EtgMultiplayer.WireProtocol.Revision')
    }
    $(Source 'T:EtgMultiplayer.PacketSlice')
    $(Source 'T:EtgMultiplayer.FuselierTrapWire')

    public class TrapClient {
        #pragma warning disable CS0649
        $($members -join "`n")
        const byte ProtocolRevision = WireProtocol.Revision;
        bool IsClient = true, sessionStarted = true;
        int myFloor = 5;
        static class Time { public static float unscaledTime = 1f; }
        class FuselierTrapOwner {}
        class FuselierTrapBinding {}
        class FuselierTrapPoof { public GameObject instance; }
        class GameObject { public T GetComponent<T>() where T : new() { return new T(); } }
        class TrapSpawnerController {
            public GameObject Trap = new GameObject();
            public GameObject PoofVfx;
            public float AdditionalTriggerDelayTime;
        }
        class EnemyState { public GameObject actor = new GameObject(); }
        Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        class RoomHandler {}
        struct Vector3 { public Vector3(float x, float y, float z) {} }
        RoomHandler FuselierTrapRoomAt(Vector3 position) { return null; }
        static class SpawnManager { public static void Despawn(GameObject obj) { throw new Exception(); } }
        void SpawnFuselierPoof(int enemy, GameObject prefab, Vector3 position) { throw new Exception(); }
        void DestroyFuselierTrapReplica(FuselierTrapReplica replica) { throw new Exception(); }
        List<string> spawned = new List<string>();
        void SpawnFuselierTrap(FuselierTrapReplica replica, Vector3 position) {
            spawned.Add(replica.enemy + "/" + replica.ordinal);
        }

        uint sequence;
        void Receive(ushort enemy, ushort ordinal, byte kind) {
            var record = new FuselierTrapWire.Record {
                enemy = enemy, ordinal = ordinal, kind = kind, sequence = ++sequence
            };
            HandleFuselierTraps(FuselierTrapWire.Build(ProtocolRevision, record));
        }

        public bool CheckClear(ushort target) {
            const ushort other = 5;
            var pending = fuselierTrapsState.fuselierTrapPending;
            var expiry = fuselierTrapsState.fuselierTrapPendingExpiry;
            for (ushort ordinal = 1; ordinal <= 4; ordinal++) {
                Receive(target, ordinal, FuselierTrapWire.KindSpawn);
                Receive(other, ordinal, FuselierTrapWire.KindSpawn);
            }
            if (pending.Count != 8 || expiry.Count != 8 || spawned.Count != 0)
                throw new Exception("Missing definitions should queue all eight spawns");

            Receive(target, 0, FuselierTrapWire.KindClear);
            int remaining = pending.Count, deadlines = expiry.Count;
            bool keptOther = true;
            foreach (var pair in pending)
                keptOther &= pair.Value[0].enemy == other && expiry.ContainsKey(pair.Key);

            enemyStates[target] = new EnemyState();
            enemyStates[other] = new EnemyState();
            RetryFuselierTrapPending();
            RetryFuselierTrapPending();
            spawned.Sort();
            string replay = string.Join(",", spawned);
            Console.WriteLine("enemy={0} after clear: pending={1} expiry={2} replay={3}",
                target, remaining, deadlines, replay);
            return remaining == 4 && deadlines == 4 && keptOther && replay == "5/1,5/2,5/3,5/4"
                && pending.Count == 0 && expiry.Count == 0;
        }
    }
}
"@

$failed = foreach ($enemy in 0,32767,32768,65535) {
    if (![EtgMultiplayer.TrapClient]::new().CheckClear($enemy)) { $enemy }
}
if ($null -ne $failed) { throw "Fuselier pending clear failed for $($failed -join ', ')" }
'PASS Fuselier pending clear and late definition replay'
