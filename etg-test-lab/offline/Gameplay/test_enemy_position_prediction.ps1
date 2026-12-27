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
$methods = foreach ($name in 'IsEnemySampleNewer','ApplyEnemySpawnDefinitionPosition','ApplyPendingEnemyPoseAfterSpawn','ApplyEnemySnapSample','InterpEnemyHistory','InterpEntityHistory') {
    $owner = if ($name -eq 'InterpEntityHistory') { $playback } else { $plugin }
    $method = $lookup.Invoke($owner, [object[]]@($name))[0]
    $method.DeclaringSyntaxReferences[0].GetSyntax([Threading.CancellationToken]::None).ToString()
}
# Direct placement and recovery selection run against replicas in the local viewport.
$swap = $lookup.Invoke($plugin, [object[]]@('SwapOrMaterializeTransmogrifiedReplica'))[0]
$placement = $swap.DeclaringSyntaxReferences[0].GetSyntax([Threading.CancellationToken]::None).Body.Statements |
    Where-Object { $_.ToString() -cmatch '^st\.(prev|createdAt|lastPoseAt|visible|clientTerminal|hittable)\s*=|^if \(!ApplyPendingEnemyPoseAfterSpawn' }
$recovery = $lookup.Invoke($plugin, [object[]]@('TickEnemyRecovery'))[0]
$selection = $recovery.DeclaringSyntaxReferences[0].GetSyntax([Threading.CancellationToken]::None).Body.Statements |
    Where-Object { $_.ToString().Contains('staleReplicaRequests') }
Add-Type -CompilerOptions '/langversion:5','/nowarn:0649' -TypeDefinition @"
using System;
using System.Collections.Generic;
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
        struct EnemyGunPose {}
        class GameObject {
            public GameObject transform { get { return this; } }
            public Vector3 position;
        }
        class Replica { public bool engaged; }
        class EnemyState {
            public object actor = new object();
            public Replica replica = new Replica();
            public bool flip, beamHoldActive, gunHidden, handHidden, hittable, visible, gone, inactive, engaged;
            public bool clientTerminal, hasSampleSeq, bodyFrameRewound;
            public uint sampleSeq;
            public byte clipIndex, frameIndex, shadowSprite;
            public float createdAt, clipFps, rootTimeScale, bodyHeight;
            public EnemyGunPose gunPose;
            public readonly PositionSampleHistory history = new PositionSampleHistory(1f / 60f);
            public uint positionSeq;
            public bool hasPositionSeq;
            public Vector3 prev, net;
            public float lastPacket = -99f, positionReceivedAt, lastPoseAt;
            public long poses;
        }
        $($methods -join "`n")
        $((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EtgMultiplayerPlugin.EnemySample').Source)
        $((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EtgMultiplayerPlugin.PendingEnemyPose').Source)
        $((Get-TestMember -Index $index -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.PendingEnemyPoseSeconds').Source)
        $((Get-TestMember -Index $index -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.enemyPoseExpiries').Source)
        readonly Dictionary<int, PendingEnemyPose> pendingEnemyPoses = new Dictionary<int, PendingEnemyPose>();
        void ApplyEnemyPresence(EnemyState state) {}
        void ApplyEnemyVisibility(EnemyState state) {}
        readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        readonly Dictionary<int, object> pendingDeathDescriptors = new Dictionary<int, object>();
        bool sessionStarted = true;
        readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        struct Rect {}
        bool IsClient = true;
        bool LocalGameplayViewport(out Rect rect) { rect = new Rect(); return true; }
        bool EnemyReplicaParked(EnemyState state, Rect rect, bool hasViewport) { return false; }
        class Cache { public int staleReplicaLogs; }
        readonly Cache worldCache = new Cache();
        int staleReplicaRequests;
        void LogBoth(string message) {}
        void CheckRecovery(float now, int expected) {
            Time.unscaledTime = now;
            var ids = new List<int>();
            $selection
            if (ids.Count != expected)
                throw new Exception("stale recovery at " + now + ": expected " + expected + ", got " + string.Join(",", ids));
        }
        EnemyState Transform(int newEntityId) {
            var st = new EnemyState();
            var position = new Vector3(3f, 4f, 0f);
            var go = new GameObject { position = position };
            $($placement -join [Environment]::NewLine)
            enemyStates.Add(newEntityId, st);
            return st;
        }
        void CheckTransformedBirth() {
            Time.unscaledTime = 20f;
            var initial = Transform(25);
            pendingEnemyPoses[26] = new PendingEnemyPose {
                receivedAt = 18f, seq = 7, position = new Vector3(8f, 9f, 0f), visible = false
            };
            var buffered = Transform(26);
            if (!initial.visible || initial.hasSampleSeq || initial.net.x != 3f || initial.lastPacket != -99f)
                throw new Exception("event placement or initial flags lost");
            if (buffered.visible || buffered.sampleSeq != 7 || buffered.net.x != 8f || buffered.lastPacket != 18f)
                throw new Exception("buffered pose or original arrival time lost");
            CheckRecovery(20f, 0);
            CheckRecovery(21f, 0);
            CheckRecovery(21.25f, 2);
        }
        void CheckPendingAgeAtBirth() {
            // The last sweep at 35s kept both records. Creation precedes the next sweep.
            Time.unscaledTime = 35.25f;
            pendingEnemyPoses[27] = new PendingEnemyPose {
                receivedAt = 20f, seq = 7, position = new Vector3(8f, 9f, 0f), visible = false, hittable = true
            };
            pendingEnemyPoses[28] = new PendingEnemyPose {
                receivedAt = 20.25f, seq = 7, position = new Vector3(8f, 9f, 0f), visible = true, hittable = true
            };
            var direct = Transform(27);
            if (!direct.visible || direct.hittable || direct.hasSampleSeq || direct.hasPositionSeq
                || direct.net.x != 3f || direct.lastPacket != -99f || direct.history.Count != 1)
                throw new Exception("expired pose at birth: visible=" + direct.visible + ", x=" + direct.net.x
                    + ", hittable=" + direct.hittable + ", seq=" + direct.sampleSeq);
            var go = new GameObject { position = new Vector3(5f, 4f, 0f) };
            var defined = new EnemyState { net = go.position, hasPositionSeq = true, positionSeq = 8 };
            if (!ApplyPendingEnemyPoseAfterSpawn(28, defined, go) || !defined.visible || !defined.hittable
                || defined.sampleSeq != 7 || defined.lastPacket != 20.25f || defined.positionSeq != 8
                || defined.net.x != 5f || go.position.x != 5f)
                throw new Exception("15s sample lost or moved a newer definition");
            if (pendingEnemyPoses.Count != 0 || enemyPoseExpiries != 1)
                throw new Exception("pending pose cleanup or expiry count");
            var fresh = new EnemySample { seq = 8, x = 6f, y = 4f, visible = true };
            if (!ApplyEnemySnapSample(direct, fresh, Time.unscaledTime) || direct.net.x != 6f || direct.sampleSeq != 8)
                throw new Exception("fresh snapshot after expiry lost");
        }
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
            CheckTransformedBirth();
            CheckPendingAgeAtBirth();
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
'PASS enemy position prediction, teleport, transformed birth recovery, pending expiry and stale correction'
