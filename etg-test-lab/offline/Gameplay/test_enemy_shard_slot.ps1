#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. "$root/tools/test_input_index.ps1"
$types = @'
    class GameObject { public string name; }
    class DebrisObject {
        public GameObject gameObject;
        public DebrisObject(string name) { gameObject = new GameObject { name = name }; }
    }
    class ShardCluster { public DebrisObject[] clusterObjects; }
    class SpawnShardsOnDeath { public ShardCluster[] shardClusters; }
'@
$path = "$root/src/Gameplay/Combat/EtgMultiplayerEnemyShardFx.cs"
$index = New-TestInputIndex -VirtualSource @(
    @{ Path = $path; Text = [IO.File]::ReadAllText($path) },
    @{ Path = 'ShardTypes.cs'; Text = $types })
$resolve = Get-TestMember -Index $index -TypeName 'EtgMultiplayer.EtgMultiplayerPlugin' -Kind Method -Name ResolveShardSlot

Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
$types
public class ShardSlotProbe {
    $($resolve.Source)

    public void Run() {
        var owner = new SpawnShardsOnDeath { shardClusters = new[] {
            new ShardCluster { clusterObjects = new[] { new DebrisObject("Shard"), new DebrisObject("Shard2") } },
            new ShardCluster { clusterObjects = new[] { new DebrisObject("Dust"), new DebrisObject("ShardLarge") } }
        } };
        Check(owner, "ShardLarge(Clone)", 5, 1);
        Check(owner, "ShardLarge(Clone)012", 5, 1);
        Check(owner, "ShardLarge", 5, 1);
        Check(owner, "Shard2(Clone)1000", 4, 1);
        Check(owner, "Shard2", 4, 1);
        Check(owner, "Shard(Clone)001", 4, 0);
        Check(owner, "ShardOther(Clone)", -1, -1);
        Check(owner, "Shard(Clone)012extra", -1, -1);
        owner.shardClusters = new[] { new ShardCluster { clusterObjects = new[] { new DebrisObject("Dust") } } };
        Check(owner, "renamed", 4, 0);
    }
    void Check(SpawnShardsOnDeath owner, string name, int expectedCluster, int expectedIndex) {
        byte cluster, index;
        bool found = ResolveShardSlot(owner, new DebrisObject(name), owner.shardClusters.Length, 4, out cluster, out index);
        if (found != (expectedCluster >= 0) || (found && (cluster != expectedCluster || index != expectedIndex)))
            throw new Exception(name + " expected " + expectedCluster + "/" + expectedIndex +
                ", got " + (found ? cluster + "/" + index : "no match"));
    }
}
"@
[ShardSlotProbe]::new().Run()
'PASS 0x1B shard slot names, clone counters, cluster offset, unknown names and single-slot fallback'
