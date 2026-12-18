param()
$ErrorActionPreference = "Stop"

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$repoRoot = (Join-Path $PSScriptRoot '../../..')
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }

function Extract-Block([string]$relPath, [string]$pattern, [string]$label) {
    $text = Get-Content -LiteralPath (Resolve-EtgmSrc $repoRoot $relPath) -Raw -Encoding UTF8
    $m = [regex]::Match($text, $pattern)
    if (-not $m.Success) { throw "Failed to extract $label from $relPath" }
    return $m.Value
}

$tmpDir = Join-Path $env:TEMP ("etgm-batch2-tests-" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null

try {
    $discardSource = Resolve-EtgmSrc $repoRoot 'EtgMultiplayerReplicaDiscard.cs'
    $gunonQuery = Extract-Block 'EtgMultiplayerGunonDeathReplay.cs' '(?s)private bool HasActiveGunonReplayLease\(AIActor actor\).*?\n        \}' 'Gunon replay lease query'
    $discardPorts = Extract-Block 'EtgMultiplayerModEnemyLifecycle.cs' '(?s)bool IReplicaDiscardHost\.HasGunonReplay\(AIActor actor\).*?bool IReplicaDiscardHost\.IsPresenting\(AIActor actor\).*?\n        \}' 'discard host projections'
    $b08 = Extract-Block 'EtgMultiplayerPastSceneVisual.cs' '(?s)public const string SpriteFromTexturePrefix.*?\n        \}' 'ResolveMaterialTextureKey'
    $b09Enum = Extract-Block 'EtgMultiplayerBossMusic.cs' '(?s)internal enum ParallelPunchoutMusicAction.*?\n        \}' 'ParallelPunchoutMusicAction'
    $b09Fn = Extract-Block 'EtgMultiplayerBossMusic.cs' '(?s)internal static ParallelPunchoutMusicAction EvaluateParallelPunchoutMusicControl\(.*?\n        \}' 'EvaluateParallelPunchoutMusicControl'
    $b09 = $b09Enum + "`n" + $b09Fn
    $b10 = Extract-Block 'EtgMultiplayerPastScene.cs' '(?s)internal static Dictionary<string, List<string>> BuildBundlePrefabIndexFromNames\(.*?\n        \}' 'BuildBundlePrefabIndexFromNames'
    $b12 = Extract-Block 'EtgMultiplayerDragunIntroTransport.cs' '(?s)internal static bool ShouldAcceptDragunIntroForWorld\(.*?\n        \}' 'ShouldAcceptDragunIntroForWorld'

    $extractCs = Join-Path $tmpDir 'Batch2Extracted.cs'
    $extractCode = @"
using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value) { value.destroyed = true; }
    }
    public class MonoBehaviour : Object {}
    public sealed class GameObject : Object
    {
        public bool activeInHierarchy = true;
        public int leases, despawnMode;
        public MonoBehaviour latest;
        public string calls = "";
        public int GetInstanceID() { return GetHashCode(); }
        public T AddComponent<T>() where T : MonoBehaviour, new()
        {
            T value = new T(); latest = value; leases++; return value;
        }
    }
    public static class Time { public static float unscaledTime; }
}
public sealed class AIActor { public readonly UnityEngine.GameObject gameObject = new UnityEngine.GameObject(); }
public static class SpawnManager
{
    public static bool Despawn(UnityEngine.GameObject body)
    {
        body.calls += "D";
        if (body.despawnMode == 2) throw new InvalidOperationException();
        return body.despawnMode == 1;
    }
}
namespace EtgMultiplayer
{
    internal static class DrawSmoothing
    {
        internal static void Clear(AIActor actor) { actor.gameObject.calls += "S"; }
    }
    public static class PastSceneCapture
    {
        $b08
    }

    public partial class EtgMultiplayerPlugin : IReplicaDiscardHost
    {
        internal sealed class EnemyState { internal AIActor actor; internal bool clientTerminal; }
        internal sealed class EnemyDeathPlayback { internal UnityEngine.GameObject body; }
        internal sealed class PendingEnemyDeathVisual { internal EnemyState state; }
        internal readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        internal readonly Dictionary<int, EnemyDeathPlayback> activeEnemyDeaths = new Dictionary<int, EnemyDeathPlayback>();
        internal readonly List<PendingEnemyDeathVisual> pendingEnemyDeathVisuals = new List<PendingEnemyDeathVisual>();
        internal sealed class GunonReplayLease { internal AIActor Actor; internal bool Finished; }
        internal readonly Dictionary<int, GunonReplayLease> gunonReplayLeases = new Dictionary<int, GunonReplayLease>();
        $gunonQuery
        private void DropReplicaBodyPartsFor(AIActor actor) { actor.gameObject.calls += "P"; }
        $discardPorts
        $b09
        $b10
        $b12
    }
}
"@
    [System.IO.File]::WriteAllText($extractCs, $extractCode, [System.Text.Encoding]::UTF8)

    $exePath = Join-Path $tmpDir "Batch2BossPastMusicTests.exe"
    $srcPath = Join-Path $PSScriptRoot "Batch2BossPastMusicTests.cs"
    & $csc /nologo /utf8output /langversion:5 /target:exe "/out:$exePath" $extractCs $discardSource $srcPath
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to compile Batch2BossPastMusicTests.cs (exit $LASTEXITCODE)"
    }
    & $exePath
    if ($LASTEXITCODE -ne 0) {
        throw "Batch2BossPastMusicTests failed (exit $LASTEXITCODE)"
    }
}
finally {
    if (Test-Path $tmpDir) {
        Remove-Item -Recurse -Force $tmpDir -ErrorAction SilentlyContinue
    }
}
