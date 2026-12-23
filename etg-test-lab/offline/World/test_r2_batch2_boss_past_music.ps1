#requires -Version 7.0
param()
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $repoRoot 'tools/test_input_index.ps1')
$sourceRoot = (Get-TestInputPlainItem (Join-Path $repoRoot 'src')).FullName

function Resolve-EtgmSrc([string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath $sourceRoot -Recurse -File -Force -Filter $FileName |
        Where-Object Name -EQ $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    (Get-TestInputPlainItem $hits[0].FullName).FullName
}

function Extract-Block([string]$FileName, [string]$pattern, [string]$label) {
    $text = Get-Content -LiteralPath (Resolve-EtgmSrc $FileName) -Raw -Encoding UTF8
    $m = [regex]::Match($text, $pattern)
    if (-not $m.Success) { throw "Failed to extract $label from $FileName" }
    $m.Value
}

$discardSource = Resolve-EtgmSrc 'EtgMultiplayerReplicaDiscard.cs'
$gunonQuery = Extract-Block 'EtgMultiplayerGunonDeathReplay.cs' '(?s)private bool HasActiveGunonReplayLease\(AIActor actor\).*?\n        \}' 'Gunon replay lease query'
$discardPorts = Extract-Block 'EtgMultiplayerModEnemyLifecycle.cs' '(?s)bool IReplicaDiscardHost\.HasGunonReplay\(AIActor actor\).*?bool IReplicaDiscardHost\.IsPresenting\(AIActor actor\).*?\n        \}' 'discard host projections'
$b08 = Extract-Block 'EtgMultiplayerPastSceneVisual.cs' '(?s)public const string SpriteFromTexturePrefix.*?\n        \}' 'ResolveMaterialTextureKey'
$b09Enum = Extract-Block 'EtgMultiplayerBossMusic.cs' '(?s)internal enum ParallelPunchoutMusicAction.*?\n        \}' 'ParallelPunchoutMusicAction'
$b09Fn = Extract-Block 'EtgMultiplayerBossMusic.cs' '(?s)internal static ParallelPunchoutMusicAction EvaluateParallelPunchoutMusicControl\(.*?\n        \}' 'EvaluateParallelPunchoutMusicControl'
$b09 = $b09Enum + "`n" + $b09Fn
$b10 = Extract-Block 'EtgMultiplayerPastScene.cs' '(?s)internal static Dictionary<string, List<string>> BuildBundlePrefabIndexFromNames\(.*?\n        \}' 'BuildBundlePrefabIndexFromNames'
$b12 = Extract-Block 'EtgMultiplayerDragunIntroTransport.cs' '(?s)internal static bool ShouldAcceptDragunIntroForWorld\(.*?\n        \}' 'ShouldAcceptDragunIntroForWorld'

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

# Compile the same three units and call the unchanged C# fixture entry point in this CLR.
foreach ($dll in 'Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') {
    Add-Type -Path (Join-Path $PSHOME $dll)
}
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$fixturePath = Join-Path $PSScriptRoot 'Batch2BossPastMusicTests.cs'
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($extractCode, $parse, 'Batch2Extracted.cs')
    foreach ($path in $discardSource, $fixturePath) {
        $source = Get-TestInputPlainItem $path
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText($source.FullName), $parse, $source.FullName)
    }
)
$references = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' -File) {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($file.FullName)
    }
)
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
$program = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('Batch2BossPastMusicTests', $trees, $references, $options)
$image = [IO.MemoryStream]::new()
try {
    $emit = $program.Emit($image)
    if (!$emit.Success) {
        throw ('Failed to compile Batch2BossPastMusicTests.cs: ' +
            (($emit.Diagnostics | Where-Object Severity -eq 'Error') -join [Environment]::NewLine))
    }
    $entry = [Reflection.Assembly]::Load($image.ToArray()).EntryPoint
    $fixtureExit = $entry.Invoke($null, $null)
    if ($fixtureExit -ne 0) { throw "Batch2BossPastMusicTests failed (exit $fixtureExit)" }
} finally {
    $image.Dispose()
}
