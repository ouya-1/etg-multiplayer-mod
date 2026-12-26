#requires -Version 7.0
param([string]$Baseline, [ValidateRange(1,20)][int]$Rounds = 5)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
if ($Baseline -and $env:DOTNET_TieredCompilation -ne '0') { throw 'Start pwsh with DOTNET_TieredCompilation=0' }
function Source([string]$name) {
    $path = "src/Presentation/EtgMultiplayer$name.cs"
    if (!$revision) { return [IO.File]::ReadAllText((Get-TestInputPlainItem (Join-Path $root $path)).FullName) }
    $lines = git -C $root show --no-ext-diff --no-textconv "${revision}:$path"
    if ($LASTEXITCODE) { throw "Missing $path at $revision" }
    $lines -join "`n"
}
function Probe([string]$revision) {
    $mesh = Source PlayerMeshes
    $syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($mesh).GetRoot()
    $members = @{}
    foreach ($node in $syntax.Members[0].Members[0].Members) {
        $names = if ($node.Declaration) { $node.Declaration.Variables.Identifier.ValueText } else { $node.Identifier.ValueText }
        foreach ($name in $names) { if ($name) { $members[$name] = $node.ToString() } }
    }
    $production = foreach ($name in @(
        'localPlayerMeshes','localPlayerTrails','startingTrails','PlayerTrailSource','LocalPlayerMesh','PlayerMeshFrame',
        'localBeamRegistry','localBeamPruneScratch','liveBeamSprites','MaxLiveBeamChildren','recycledBeamMeshes',
        'localBeamDiffCheckAt','LocalBeamDiffCheckIntervalSeconds','scratchMeshSnapshot','scratchTrailSnapshot',
        'RegisterLocalBeamImmediate','OnCreateReflectedBeamPostfix','PrimaryBeamType','DiscoverLocalPlayerMeshesFromRegistry',
        'ReconcileBeamSprites','DiscoverLocalPlayerMeshes','CaptureLocalPlayerMesh','SameTrailBinding',
        'ForgetReusedPlayerMeshes','ForgetLocalPlayerMesh','pendingPlayerMeshEnds','RemotePlayerMesh',
        'RemoteDispersalMeshCount','CanEmitRemoteDispersal','TryEmitStandardDispersal','ResolveRemoteDispersalProjectile',
        'scratchTeammateMeshSnapshot','GenericBeamAtlasEntry','genericBeamAtlasCache','globalBeamAtlasIndexBuilt',
        'globalBeamAtlasPrefabs','EnsureGlobalBeamAtlasIndex','CollectBeamPrefabsFromModule','BeamAtlasMissMatches',
        'SpriteDefMatchesFrameUv','TryExtractAtlasFromProjectile','MatchesBeamAtlas','ResolveGenericBeamAtlas',
        'ResolveGenericBeamProjectileForDispersal')) {
        if (!$members.ContainsKey($name)) { throw "Missing $name" }
        $members[$name]
    }
    $fixture = [IO.File]::ReadAllText((Get-TestInputPlainItem (Join-Path $PSScriptRoot 'MeshesDiscoveryDispersal.cs')).FullName)
    $parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source RemoteDispersal),$parse,'Emitter.cs')
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture,$parse,'Fixture.cs')
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(@"
using System; using System.Collections.Generic; using UnityEngine;
namespace EtgMultiplayer { internal partial class EtgMultiplayerPlugin {
$($production -join "`n")
}}
"@,$parse,'Meshes.cs')
    )
    $compiler = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create("Meshes$revision",$trees,$references,$options)
    $image = [IO.MemoryStream]::new()
    try {
        $result = $compiler.Emit($image)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join "`n") }
        [Reflection.Assembly]::Load($image.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
    } finally { $image.Dispose() }
}
$references = [Microsoft.CodeAnalysis.MetadataReference[]]@(Get-ChildItem "$PSHOME/ref/*.dll" | ForEach-Object {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_.FullName)
})
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('DynamicallyLinkedLibrary').WithOptimizationLevel('Release')
$probes = [ordered]@{}
if ($Baseline) {
    $commit = git -C $root rev-parse --verify --end-of-options "$Baseline^{commit}"
    if ($LASTEXITCODE) { throw "Unknown baseline: $Baseline" }
    $probes['baseline'] = Probe $commit
}
$probes['candidate'] = Probe ''
"pid=$PID CLR=$([Environment]::Version) tiered=$env:DOTNET_TieredCompilation C#5 Release rounds=$Rounds"
foreach ($item in $probes.GetEnumerator()) {
    $type = $item.Value
    $type::Verify($item.Key)
}
'source case round iterations thread_bytes projectiles/op beam_queries/op binding_queries/op linear_owner_comparisons/op hits/op'
foreach ($item in $probes.GetEnumerator()) {
    $type = $item.Value
    $type::Run($item.Key,$Rounds)
}
