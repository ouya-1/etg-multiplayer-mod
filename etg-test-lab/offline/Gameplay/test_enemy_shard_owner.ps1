#requires -Version 7.0
# Reuse the zero-id capture fixture for the two sides of the host death sweep.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. "$root/tools/test_input_index.ps1"
$fixture = "$root/etg-test-lab/offline/Networking/restored/EnemyShardZeroCaptureTests.cs"
$index = New-TestInputIndex -SourceFiles @(
    $fixture,
    "$root/src/Gameplay/Combat/EtgMultiplayerEnemyShardFx.cs",
    "$root/src/Networking/EtgMultiplayerEnemyDeathDropWire.cs")
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$members = @(
    foreach ($field in 'EnemyShardBurstDeathOwnerMax','EnemyShardBurstPerDeathMax') {
        (Get-TestMember -Index $index -Id "F:$plugin.$field").Source
    }
    foreach ($method in 'NoteDeathShardOwner','ShardWireIdFor','ShardSpawnPrefix','ShardSpawnPostfix') {
        (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $method).Source
    }
)
$wire = 'EtgMultiplayer.EnemyDeathDropWire'
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using UnityEngine;
$([IO.File]::ReadAllText($fixture))
namespace EtgMultiplayer {
    static class EnemyDeathDropWire {
        $((Get-TestMember -Index $index -Id "F:$wire.HeightUnits").Source)
        $((Get-TestMember -Index $index -TypeName $wire -Kind Method -Name QuantizeHeight).Source)
        $((Get-TestMember -Index $index -TypeName $wire -Kind Method -Name QuantizeAdditionalHeightBoost).Source)
    }
    public partial class EtgMultiplayerPlugin {
        $members

        public static void CheckReusedInstance() {
            var host = new EtgMultiplayerPlugin();
            var first = Owner(42);
            host.actorIds[first.aiActor] = 0;
            host.NoteDeathShardOwner(42, 0);
            host.actorIds.Remove(first.aiActor);
            Capture(host, first);
            Check(host.captured.Count == 1 && host.captured[0].id == 0, "late shards of first actor");

            // OnDeath can fire before the FinalizeDeath postfix records the new death.
            var next = Owner(42);
            host.actorIds[next.aiActor] = 17;
            Capture(host, next);
            Check(host.captured.Count == 2, "one record from the new actor");
            Check(host.captured[1].id == 17, "reused instance expected 17, got " + host.captured[1].id);

            host.NoteDeathShardOwner(42, 17);
            host.actorIds.Remove(next.aiActor);
            Capture(host, next);
            Check(host.captured.Count == 3 && host.captured[2].id == 17, "late shards of second actor");
        }
    }
}
"@
if ([EtgMultiplayer.EtgMultiplayerPlugin]::Main() -ne 0) { throw 'Shard capture controls failed' }
[EtgMultiplayer.EtgMultiplayerPlugin]::CheckReusedInstance()
'PASS 0x1B captured owners 0,17,17 across instance reuse and delayed callbacks'
