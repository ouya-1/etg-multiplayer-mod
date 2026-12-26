#requires -Version 7.0
[CmdletBinding()]
param([ValidatePattern('^[0-9a-f]{8,40}$')][string]$Baseline)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../contracts/PacketDomainProjection.ps1')
$index = New-PacketDomainIndex @PSBoundParameters
$history = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.PositionSampleHistory').Source
$plugin = $index.Compilation.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin')
$playback = $index.Compilation.GetTypeByMetadataName('EtgMultiplayer.ReplicaPlaybackFlow')
$lookup = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers', [type[]]@([string]))
$methods = foreach ($name in 'IsEnemySampleNewer','ApplyEnemySpawnDefinitionPosition','InterpEnemyHistory','InterpEntityHistory') {
    $owner = if ($name -eq 'InterpEntityHistory') { $playback } else { $plugin }
    $method = $lookup.Invoke($owner, [object[]]@($name))[0]
    $method.DeclaringSyntaxReferences[0].GetSyntax([Threading.CancellationToken]::None).ToString()
}
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
namespace EtgMultiplayer {
    $history
    public class EnemyPrediction {
        public struct Vector3 {
            public float x, y, z;
            public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        }
        static class Time { public static float unscaledTime; }
        float SampleArrivalTime() { return Time.unscaledTime; }
        static Vector3 InterpEntity(Vector3 prev, Vector3 net, float at, float interval) {
            throw new Exception("Unexpected fallback without position history");
        }
        class EnemyState {
            public readonly PositionSampleHistory history = new PositionSampleHistory(1f / 60f);
            public uint positionSeq;
            public bool hasPositionSeq;
            public Vector3 prev, net;
            public float lastPacket = -99f, positionReceivedAt, lastPoseAt;
            public long poses;
        }
        $($methods -join "`n")
        readonly EnemyState enemy = new EnemyState();
        void Receive(uint seq, float at, float x) {
            Time.unscaledTime = at;
            ApplyEnemySpawnDefinitionPosition(enemy, new Vector3(x, 4f, 7f), seq);
        }
        void Check(float now, float expected, string scenario) {
            Time.unscaledTime = now;
            Vector3 position = InterpEnemyHistory(enemy, 1f / 60f);
            if (position.x != expected || position.y != 4f || position.z != 7f)
                throw new Exception(scenario + ": expected (" + expected + ",4,7), got ("
                    + position.x + "," + position.y + "," + position.z + ")");
        }
        public void Run() {
            Receive(1, 1f, 0f);
            Receive(2, 1.125f, 12f);
            Check(1.1875f, 12f, "two samples after teleport");
            Receive(3, 1.25f, 13f);
            Check(1.3125f, 13f, "teleport still in history");
            Receive(4, 1.375f, 14f);
            Check(1.4375f, 14.5f, "two continuous segments");
            Receive(3, 1.4375f, 0f);
            Check(1.5f, 15f, "late correction preserves prediction age");
        }
    }
}
"@
[EtgMultiplayer.EnemyPrediction]::new().Run()
'PASS enemy position prediction, teleport, recovery and stale correction'
