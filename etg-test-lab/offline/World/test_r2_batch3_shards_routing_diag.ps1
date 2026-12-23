#requires -Version 7.0
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$root = (Join-Path $PSScriptRoot '../../..')
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$tmp = Join-Path $env:TEMP ('etgm-r2b3-unit-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $tmp -Force | Out-Null
try {
    function Extract-Method([string]$path, [string]$sigRegex) {
        $text = [IO.File]::ReadAllText($path)
        $m = [regex]::Matches($text, '(?ms)^        ' + $sigRegex + '.*?^        \}')
        if ($m.Count -ne 1) { throw "METHOD_NOT_UNIQUE: $sigRegex in $path (count=$($m.Count))" }
        return $m[0].Value
    }

    $shardSrc = Resolve-EtgmSrc $root 'EtgMultiplayerEnemyShardFx.cs'
    $bossSrc  = Resolve-EtgmSrc $root 'EtgMultiplayerBosses.cs'
    $envSrc   = Resolve-EtgmSrc $root 'EtgMultiplayerEnvironmentIdentityIndex.cs'
    $beamSrc  = Resolve-EtgmSrc $root 'EtgMultiplayerMimicBeam.cs'
    $beamWire = Resolve-EtgmSrc $root 'EtgMultiplayerMimicBeamWire.cs'
    $projWire = Resolve-EtgmSrc $root 'EtgMultiplayerProjectileWire.cs'

    $beamText = [IO.File]::ReadAllText($beamSrc)
    $beamConsts = ([regex]::Matches($beamText, '(?m)^        internal const byte MimicBeamRejReason\w+ = \d+;') | ForEach-Object { $_.Value }) -join "`n"
    if (-not $beamConsts) { throw 'BEAM_REJ_CONSTS_MISSING' }

    $extracted = @(
        (Extract-Method $shardSrc 'internal static int FlattenShardClusterOffset\('),
        (Extract-Method $shardSrc 'internal static bool ResolveFlattenedShardClusterIndex\('),
        (Extract-Method $bossSrc  'internal static bool IsAnyBossBarActive\('),
        (Extract-Method $bossSrc  'internal static void AccumulateBossBarFrames\('),
        (Extract-Method $envSrc   'internal static bool ShouldExcludeMajorEnvironmentSync\('),
        $beamConsts,
        (Extract-Method $shardSrc 'private void FlushShardBurstBatch\('),
        (Extract-Method $beamSrc  'private static bool IsValidBeamVertexPosition\('),
        (Extract-Method $beamSrc  'internal static byte ClassifyMimicBeamGeometryRejection\('),
        (Extract-Method $beamSrc  'private static byte ClassifyMimicBeamGeometryRejectionCore\('),
        (Extract-Method $beamSrc  'private static void UpdateAbsExtrema\('),
        (Extract-Method $beamSrc  'private static void UpdateRangeExtrema\(')
    ) -join "`n`n"

    $flushStub = @"
        private const int EnemyShardBurstChunkMax = 16;
        private const int EnemyShardBurstMaxRecords = 16;
        private const ushort ProtocolRevision = 255;
        private sealed class EnemyShardBurstRecord { }
        private readonly System.Collections.Generic.List<EnemyShardBurstRecord> shardBurstBatch = new System.Collections.Generic.List<EnemyShardBurstRecord>();
        private long shardDropped, shardRecordsSent;
        public int TestBroadcastSucceedsCount;
        public long TestShardSent { get { return shardRecordsSent; } }
        public long TestShardDropped { get { return shardDropped; } }
        public int TestShardBatchCount { get { return shardBurstBatch.Count; } }
        public void TestSeedShardBatch(int n) { shardBurstBatch.Clear(); for (int i = 0; i < n; i++) shardBurstBatch.Add(new EnemyShardBurstRecord()); }
        public void TestFlushShardBurstBatch() { FlushShardBurstBatch(); }
        private static byte[] BuildEnemyShardBurstPacket(ushort rev, System.Collections.Generic.List<EnemyShardBurstRecord> list, int start, int count) { return new byte[1]; }
        private bool BroadcastWorldPacket(byte[] packet) { if (TestBroadcastSucceedsCount > 0) { TestBroadcastSucceedsCount--; return true; } return false; }
"@

    $harness = Join-Path $tmp 'Batch3Extracted.cs'
    $wireStub = "    public static class WireProtocol { public const uint Magic = 0x4D475445; public const int MaxInnerPayload = 1164; }`n"
    $content = "using System;`nnamespace EtgMultiplayer {`n" + $wireStub + "    public partial class EtgMultiplayerPlugin {`n" + $flushStub + "`n" + $extracted + "`n    }`n}`n"
    [IO.File]::WriteAllText($harness, $content, [Text.UTF8Encoding]::new($false))

    # Also verify source-level invariants statically
    $shardText = [IO.File]::ReadAllText($shardSrc)
    if ($shardText -notmatch 'ResolveEnemyResourcePrefab\(guid\)') { throw 'SHARD_PREFAB_NOT_USING_RESOLVE_ENEMY_RESOURCE' }
    if ($shardText -match 'EnemyDatabase\.GetOrLoadByGuid\(guid\)') { throw 'SHARD_PREFAB_STILL_CALLS_ENEMY_DATABASE' }
    if ($shardText -notmatch 'GetComponentsInChildren<SpawnShardsOnDeath>\(true,\s*shardComponentScratch\)') { throw 'SHARD_FLATTEN_MISSING_ZERO_ALLOC_CHILDREN_ENUM' }
    if ($shardText -notmatch 'ShardClusterOffsetFor\(SpawnShardsOnDeath owner\)[\s\S]*?return -1;') { throw 'SHARD_CLUSTER_OFFSET_MUST_RETURN_MINUS_ONE' }
    if ($shardText -notmatch 'shardBurstBatch\.Clear\(\);[\s\r\n]+return;') { throw 'SHARD_FLUSH_FAIL_MUST_CLEAR_BATCH' }
    if ($shardText -notmatch 'shardPrefabFlatClusters\.Clear\(\)') { throw 'SHARD_PREFAB_CACHE_MUST_CLEAR' }
    if ($beamText -notmatch 'mimicBeamState\.mimicBeamGeometryRejected != 0 \|\| mimicBeamState\.mimicBeamRejected != 0') { throw 'MIMIC_BEAM_DIAG_GATE_MISSING_REJECTIONS' }
    $beamWireText = [IO.File]::ReadAllText($beamWire)
    if ($beamWireText -notmatch 'internal static bool ValidHeader\(Frame frame\)') { throw 'MIMIC_BEAM_VALID_HEADER_NOT_INTERNAL' }
    $envText = [IO.File]::ReadAllText($envSrc)
    if ($envText -notmatch 'GetComponent<BashelliskBodyController>\(\)') { throw 'ENV_MISSING_BASHELLISK_EXCLUSION' }
    if ($envText -match 'GetComponentInParent<AIActor>\(\)') { throw 'ENV_FORBIDDEN_BLANKET_AIACTOR_FILTER' }
    $lootText = [IO.File]::ReadAllText((Resolve-EtgmSrc $root 'EtgMultiplayerWorldLoot.cs'))
    if ($lootText -notmatch 'environmentFrozenIdByInstance\.Remove\(__instance\.majorBreakable\.GetInstanceID\(\)\)') { throw 'WORLD_LOOT_MISSING_FROZEN_ID_REMOVE' }

    $exe = Join-Path $tmp 'Batch3ShardsRoutingDiagTests.exe'
    & $csc -nologo -noconfig -codepage:65001 -langversion:5 "-out:$exe" `
        ("-r:" + (Join-Path (Split-Path -Parent $csc) 'System.Core.dll')) `
        ("-r:" + (Join-Path (Split-Path -Parent $csc) 'System.dll')) `
        $harness (Join-Path $PSScriptRoot '../Gameplay/Batch3ShardsRoutingDiagTests.cs') $beamWire $projWire
    if ($LASTEXITCODE -ne 0) { throw 'BATCH3_TEST_COMPILE_FAILED' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'BATCH3_TEST_RUN_FAILED' }
}
finally {
    if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}
exit 0
