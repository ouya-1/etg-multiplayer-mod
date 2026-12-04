#requires -Version 7.0
param(
    [string]$SourceRoot = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$SourceRevision,
    [ValidateSet('none','terminal-budget','terminal-capacity')][string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'

function Read-ProductSource([string]$name) {
    if (-not $SourceRevision) { return [IO.File]::ReadAllText((Join-Path $SourceRoot $name)) }
    $lines = & git -C (Split-Path -Parent $PSScriptRoot) show "${SourceRevision}:src/$name"
    if ($LASTEXITCODE -ne 0) { throw "PRODUCT_SOURCE_UNAVAILABLE: $SourceRevision src/$name" }
    return ($lines -join "`n").TrimStart([char]0xFEFF)
}

function Get-ProductMethod([string]$source, [string]$name) {
    $matches = [regex]::Matches($source, '(?ms)^        private [^\r\n]*\b' + [regex]::Escape($name) + '\([^)]*\)[^\r\n]*\r?\n        \{.*?^        \}')
    if ($matches.Count -ne 1) { throw "PRODUCT_METHOD_NOT_UNIQUE: $name ($($matches.Count))" }
    return $matches[0].Value
}

$world = Read-ProductSource 'EtgMultiplayerWorld.cs'
$rooms = Read-ProductSource 'EtgMultiplayerRooms.cs'
if ($NegativeControl -eq 'terminal-budget') { $rooms = $rooms.Replace('int remaining = 16;', 'int remaining = 1;') }
if ($NegativeControl -eq 'terminal-capacity') { $rooms = $rooms.Replace('if (pendingClientRoomClearTerminals.Count >= 512) return;', '') }
$mod = Read-ProductSource 'EtgMultiplayerMod.cs'
$projectiles = Read-ProductSource 'EtgMultiplayerProjectiles.cs'
$placement = Read-ProductSource 'EtgMultiplayerEnemySpawnPosition.cs'
$history = Read-ProductSource 'EtgMultiplayerSampleHistory.cs'
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'EnemySpawnPositionTests.cs'))
$scheduler = Read-ProductSource 'EtgMultiplayerWorkScheduler.cs'
$spawnMethod = Get-ProductMethod $mod 'MaterializeEnemySpawn'
$creationBoundary = $spawnMethod.IndexOf('            AIActor prefab = null;', [StringComparison]::Ordinal)
if ($creationBoundary -lt 0) { throw 'SPAWN_RESOURCE_BOUNDARY_NOT_FOUND' }
$birthCallback = [regex]::Match($spawnMethod, '(?m)^            NoteClientRoomClearBirth\([^;]+;').Value
$spawnMaterialization = $spawnMethod.Substring(0, $creationBoundary) +
    "            RecordSpawnForTest(data, spawnPosition, spawnReceivedAt, toadieEvents);`n            if (roomClearMaterializedActor != null) { var st = new EnemyState { actor = roomClearMaterializedActor, guid = guid }; enemyStates[id] = st; var go = st.actor.gameObject; $birthCallback if (throwAfterRoomBirth) throw new InvalidOperationException(); }`n            return enemyStates.ContainsKey(id);`n        }"
$transmog = Read-ProductSource 'EtgMultiplayerEnemyTransmogrify.cs'
$transform = Get-ProductMethod $transmog 'SwapOrMaterializeTransmogrifiedReplica'
# Exercise the new-ID admission and post-registration placement, excluding Unity object setup.
$admission = [regex]::Match($transform, '(?ms)^            if \([^\r\n]+\)\r?\n            \{\r?\n                pendingTransmogrifiedIds\.Add\(newEntityId\);\s*return;\s*\}\s*(?=GameObject go =)')
if (-not $admission.Success) { throw 'TRANSFORM_ADMISSION_BOUNDARY_NOT_FOUND' }
$placementTail = [regex]::Match($transform, '(?s)ApplyPendingLichCosmics\(\);(?<body>.*?)ConfigureEnemyHitCollider\(st\);')
if (-not $placementTail.Success) { throw 'TRANSFORM_PLACEMENT_BOUNDARY_NOT_FOUND' }

$remove = Get-ProductMethod $mod 'HandleEnemyRemove'
$burialBoundary = $remove.IndexOf('                DropEnemyFlash(id,', [StringComparison]::Ordinal)
$dropState = [regex]::Match($remove, '(?m)^                    enemyStates\.Remove\(id\);').Value
$retire = Get-ProductMethod $transmog 'RetireTransmogrifiedReplica'
$retireBoundary = $retire.IndexOf('            DropEnemyFlash(oldId,', [StringComparison]::Ordinal)
if ($burialBoundary -lt 0 -or $retireBoundary -lt 0 -or !$dropState) { throw 'ROOM_CLEAR_TERMINAL_BOUNDARY_NOT_FOUND' }
$resetSpawn = [regex]::Match((Get-ProductMethod $mod 'ClearEnemies'), '(?ms)pendingEnemySpawns\.Clear\(\);.*?pendingEnemyPoses\.Clear\(\);')
$resetRoom = [regex]::Matches((Get-ProductMethod $rooms 'ClearNetworkRooms'), '(?m)\b(?:networkRooms|clientRoomClearEnemyRooms|clientRoomClearWitnesses)\.Clear\(\);')
if (-not $resetSpawn.Success -or $resetRoom.Count -ne 3) { throw 'ROOM_CLEAR_RESET_BOUNDARY_NOT_FOUND' }
$roomMembers = @()
$roomMembers += [regex]::Match($rooms, '(?m)^        private readonly [^;]+ roomClearTerminalRoomsScratch = [^;]+;').Value
if ($rooms.Contains('private struct ClientRoomClearBirthStamp')) {
    $roomMembers += [regex]::Matches($rooms, '(?ms)^        private struct (?:ClientRoomClearBirthStamp|PendingClientRoomClearTerminal)[^\r\n]*\r?\n.*?^        \}').Value
    $roomMembers += [regex]::Matches($rooms, '(?m)^        private readonly [^;]+ pendingClientRoomClear(?:Births|Terminals|Keys) = [^;]+;').Value
    foreach ($name in 'TryReadRoomClearSpawnPosition','CaptureClientRoomClearBirth','ResolveClientRoomClearBirth',
        'QueuePendingClientRoomClearTerminal','ApplyPendingClientRoomClearTerminal','DrainPendingClientRoomClearTerminals','AdvanceRoomClearBirthSequence') {
        $roomMembers += Get-ProductMethod $rooms $name
    }
}
$cacheFields = [regex]::Matches($world, '(?m)^        private [^\r\n;]+ (?:MaxPendingEnemyPoses|MaxPendingEnemySpawns|MaxMissingEnemyIds|PendingEnemyPoseSeconds|EnemyTombstoneSeconds|removedEnemyIds|missingEnemyIds|scratchEnemyIds|enemyPoseExpiries|enemyPoseRejects|enemySpawnEvictions|enemyTombstoneEvictions|enemyMissingClears|enemyCacheMaintainAt|enemyCacheLogAt|evictedEnemyTombstoneCount|exactDeadEnemyIds)(?: = [^;]+)?;').Value
$body = @(
    'using System.Text; using System.Collections.Generic; using UnityEngine;'
    $history
    ($scheduler -replace '(?m)^using .*?;\r?\n', '')
    ((Read-ProductSource 'EtgMultiplayerTombstoneLedger.cs') -replace '(?m)^using .*?;\r?\n', '')
    $fixture
    ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'EnemyRoomClearTests.cs')))
    'namespace EtgMultiplayer { static class BulletKingToadieWire { public class Record { } } public partial class EtgMultiplayerPlugin {'
    'private readonly Dictionary<int, List<BulletKingToadieWire.Record>> pendingToadieEvents = new Dictionary<int, List<BulletKingToadieWire.Record>>();'
    'private uint enemySnapBatchSeq;'
    (Get-ProductMethod $mod 'NextEnemySnapSeq')
    (Get-ProductMethod $mod 'EnemyGuidFromSpawnPacket')
    (Get-ProductMethod $world 'BuildEnemyDefinition')
    (Get-ProductMethod $world 'TryReadEnemyDefinitionSampleSequence')
    (Get-ProductMethod $mod 'IsEnemySampleNewer')
    (Get-ProductMethod $mod 'ApplyEnemySpawnDefinitionPosition')
    (Get-ProductMethod $mod 'ApplyEnemySnapSample')
    (Get-ProductMethod $mod 'ApplyPendingEnemyPoseAfterSpawn')
    ('private void ApplyTransformPlacementForTest(int newEntityId, EnemyState st, GameObject go) { Vector3 position = st.net; ' + $admission.Value + $placementTail.Groups['body'].Value + '}')
    (Get-ProductMethod $mod 'HandleEnemySpawn')
    (Get-ProductMethod $mod 'RegisterRoomEnemyArrival')
    (Get-ProductMethod $mod 'DrainPendingEnemySpawns')
    (Get-ProductMethod $rooms 'NetworkRoomKey')
    (Get-ProductMethod $rooms 'GetClientRoomClearWitness')
    (Get-ProductMethod $rooms 'NoteClientRoomClearBirth')
    (Get-ProductMethod $rooms 'NoteClientRoomClearTerminal')
    (Get-ProductMethod $rooms 'ConsumeClientRoomClear')
    $roomMembers
    $cacheFields
    ($remove.Substring(0, $burialBoundary) + "                if (hadState) { $dropState }`n            }`n        }")
    ($retire.Substring(0, $retireBoundary) + '        }')
    ('private void ResetRoomClearForTest() { ' + ($resetRoom.Value -join ' ') + ' ' + $resetSpawn.Value + ' tombstones.Clear(); }')
    (Get-ProductMethod $world 'MaintainEnemyCaches')
    $spawnMaterialization
    (Get-ProductMethod $mod 'InterpEntity')
    (Get-ProductMethod $mod 'InterpEntityHistory')
    (Get-ProductMethod $mod 'InterpEnemyHistory')
    (Get-ProductMethod $projectiles 'TryFindEnemyActor')
    (Get-ProductMethod $placement 'TrackEnemySpawnPosition')
    (Get-ProductMethod $placement 'CompletePendingEnemySpawnPositions')
    (Get-ProductMethod $placement 'PublishEnemySpawnPosition')
    '} }'
) -join "`r`n"
Add-Type -TypeDefinition $body -Language CSharp -CompilerOptions '/langversion:5', '/nowarn:0169,0414,0649'
if ([EtgMultiplayer.EtgMultiplayerPlugin]::Run() -ne 0) { throw 'Enemy spawn position contract failed' }

$complete = $mod
$required = @(
    'TryReadEnemyDefinitionSampleSequence(data, positionOffset,',
    'ApplyEnemySpawnDefinitionPosition(existing, spawnPosition, spawnSampleSequence);',
    'ApplyPendingEnemyPoseAfterSpawn(id, st, go);',
    'out spawnSampleSequence);',
    'st.sampleSeq = 0;',
    'st.hasSampleSeq = false;',
    'if (state.hasSampleSeq && !IsEnemySampleNewer(sample.seq, state.sampleSeq)) return false;',
    'if (!ApplyEnemySnapSample(st, s, arrivalTime)) { stale++; continue; }',
    'if (!appliedPendingPose && IsClient && st.actor != null)',
    'InstallEnemySpawnPositionHooks(h)'
    'st.positionReceivedAt = Time.unscaledTime;'
    'state.positionReceivedAt = arrivalTime;'
    'state.positionReceivedAt = pose.receivedAt;'
    'Time.unscaledTime - state.positionReceivedAt'
)
foreach ($anchor in $required) {
    if (-not $complete.Contains($anchor)) { throw "MISSING_SPAWN_SEQUENCE_INTEGRATION: $anchor" }
}
if (-not $placement.Contains('typeof(SpawnEnemyOnDeath), "HandleSpawn"')) { throw 'SPAWN_POSITION_HOOK_TARGET_MISSING' }
if (-not $placement.Contains('AccessTools.Method(typeof(PhysicsEngine), "LateUpdate")')) { throw 'POST_PHYSICS_HOOK_TARGET_MISSING' }
if (-not $placement.Contains('plugin.TrackEnemySpawnPosition(spawnedActor);')) { throw 'SPAWN_TRACKING_HOOK_MISSING' }
if (-not $placement.Contains('plugin.CompletePendingEnemySpawnPositions();')) { throw 'POST_PHYSICS_COMPLETION_MISSING' }
if (-not $world.Contains('state.publishedPosition = position;')) { throw 'DEFINITION_POSITION_WATERMARK_MISSING' }
if (-not $spawnMethod.Contains('NoteClientRoomClearBirth(id, st.actor, haveSpawnPosition ? spawnPosition : go.transform.position);')) { throw 'SPAWN_ROOM_CLEAR_FALLBACK_MISSING' }
if (-not $remove.Contains('NoteClientRoomClearTerminal(id, (flags & CompanionAdmission.DeathFlagsSilentRetire) != 0);')) { throw 'REMOVE_ROOM_CLEAR_TERMINAL_MISSING' }
if (-not $complete.Contains('state.publishedPosition = p;')) { throw 'SNAPSHOT_POSITION_WATERMARK_MISSING' }
if (-not $placement.Contains('position.x == state.publishedPosition.x')) { throw 'POSITION_CORRECTION_WATERMARK_MISSING' }
Write-Output 'PASS enemy spawn position integration: optional legacy sequence, post-physics Harmony hook, deferred placement, independent snapshot/position watermarks, resend sequencing, real sample history'
