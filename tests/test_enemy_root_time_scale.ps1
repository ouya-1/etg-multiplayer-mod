#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$NativeDirectory = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\decompiled'
)
$ErrorActionPreference = 'Stop'
$run = [IO.Path]::GetFullPath($OutputDirectory)
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or (Test-Path -LiteralPath $run)) { throw 'FRESH_ABSOLUTE_OUTPUT_REQUIRED' }
$null = New-Item -ItemType Directory -Path $run
function Block([string]$Text, [string]$Marker) {
    $start = $Text.IndexOf($Marker, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing block $Marker" }
    $open = $Text.IndexOf('{', $start)
    $depth = 0
    for ($index = $open; $index -lt $Text.Length; $index++) {
        if ($Text[$index] -eq '{') { $depth++ }
        if ($Text[$index] -eq '}') { $depth--; if ($depth -eq 0) { return $Text.Substring($start, $index - $start + 1) } }
    }
    throw "Unbalanced block $Marker"
}
$members = @{
    'EtgMultiplayerMod.cs' = @('BroadcastEnemySnapshotChunk', 'HandleEnemySnap', 'IsEnemySampleNewer',
        'NextEnemySnapSeq', 'enemySnapBatchSeq',
        'ApplyEnemySnapSample', 'ApplyPendingEnemyPoseAfterSpawn',
        'GetEnemySample', 'EnemySample', 'EnemySnapshotRecordSize', 'EnemySnapshotChunkSize', 'MsgEnemySnap',
        'EnemySnapFlagFlip', 'EnemySnapFlagHittable', 'EnemySnapFlagVisible', 'EnemySnapFlagGunHidden',
        'EnemySnapFlagHandHidden', 'EnemySnapFlagGone', 'EnemySnapFlagInactive', 'EnemySnapFlagEngaged',
        'ApplyEnemyBodyFrame', 'ReplicaFrameDriftMax', 'ReplicaFrameNudgeSeconds')
    'EtgMultiplayerWorld.cs' = @('PendingEnemyPose')
    'EtgMultiplayerEnemyReplicaLifecycle.cs' = @('?ReplicaRootDeltaTimePrefix')
    'EtgMultiplayerBosses.cs' = @('TryStartClientMeduziIntro')
    'EtgMultiplayerMeduziBodyAnimation.cs' = @('MeduziBodyReplay','MeduziBodyReplayFor','ReleaseMeduziRootAudio',
        'EndClientMeduziIntro','DropMeduziRoot','ApplyMeduziRootFrame')
}
$slice = Join-Path $run 'RootPipeline.cs'
foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $name)
}
$declarations = [Collections.Generic.List[string]]::new()
foreach ($file in ($members.Keys | Sort-Object)) {
    $text = [IO.File]::ReadAllText((Join-Path $SourceDirectory $file))
    $syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    foreach ($requested in $members[$file]) {
        $optional = $requested.StartsWith('?')
        $name = $requested.TrimStart('?')
        $nodes = @($syntax.DescendantNodes() | Where-Object {
            if ($_.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { return $false }
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
        })
        if ($optional -and $nodes.Count -eq 0) { continue }
        if ($nodes.Count -ne 1) { throw "Expected one product member: $file / $name" }
        $declarations.Add($text.Substring($nodes[0].Span.Start, $nodes[0].Span.Length))
    }
}
[IO.File]::WriteAllText($slice,
    "using System; using System.Collections.Generic; using UnityEngine; using GameObject = GameSurface;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    ($declarations -join "`n") + "`n} }", [Text.UTF8Encoding]::new($false))
$mod = Get-Content -Raw -LiteralPath (Join-Path $SourceDirectory 'EtgMultiplayerMod.cs')
$admission = [regex]::Match($mod, '(?s)case MsgEnemySnap:(.*?)case MsgEnemyRemove:').Groups[1].Value
$lifecycle = Get-Content -Raw -LiteralPath (Join-Path $SourceDirectory 'EtgMultiplayerEnemyReplicaLifecycle.cs')
$marker = Block $lifecycle 'internal sealed class NetworkEnemyReplica'
$prefix = if ($lifecycle.Contains('bool ReplicaRootDeltaTimePrefix')) { '' } else {
    'public static bool ReplicaRootDeltaTimePrefix(tk2dSpriteAnimator animator, ref float result) { return true; }'
}
$native = Get-Content -Raw -LiteralPath (Join-Path $NativeDirectory 'tk2dSpriteAnimator.cs')
$delta = Block $native 'private float GetDeltaTime()'
$actor = Get-Content -Raw -LiteralPath (Join-Path $NativeDirectory 'AIActor.cs')
$localDelta = Block $actor 'public float LocalDeltaTime'
$playback = Get-Content -Raw -LiteralPath (Join-Path $SourceDirectory 'EtgMultiplayerEnemyChildPlayback.cs')
$seek = Block $playback 'internal static void Seek('
$drift = Block $playback 'public static int Drift('
$boundary = @"
using System; using UnityEngine;
public sealed partial class AIActor { $localDelta }
public sealed partial class tk2dSpriteAnimator { $delta public float NativeDelta() { return GetDeltaTime(); } }
namespace EtgMultiplayer {
$marker
internal static class EnemyChildPlayback { $seek $drift }
public partial class EtgMultiplayerPlugin {
$prefix
private static bool CompleteRootPacket(byte[] data) { $admission }
}}
"@
$boundaryFile = Join-Path $run 'NativeBoundary.cs'
[IO.File]::WriteAllText($boundaryFile, $boundary, [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'EnemyRootTimeScaleTests.exe'
$sources = @($slice, $boundaryFile, (Join-Path $PSScriptRoot 'EnemyBodyAnimationClockTests.cs'),
    (Join-Path $PSScriptRoot 'EnemyRootTimeScaleTests.cs'))
$sources += @('EtgMultiplayerReplicaRootPlayback.cs','EtgMultiplayerEnemyGunPoseWire.cs','EtgMultiplayerEnemySnapWire.cs','EtgMultiplayerProjectileWire.cs') |
    ForEach-Object { Join-Path $SourceDirectory $_ }
$compile = @(& $compiler /nologo /noconfig /utf8output /langversion:5 /codepage:65001 /define:ROOT_TIME_SCALE /main:EnemyRootTimeScaleRunner "/out:$exe" ("/r:" + (Join-Path (Split-Path -Parent $compiler) 'System.dll')) ("/r:" + (Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')) @sources 2>&1)
$compileExit = $LASTEXITCODE
$compile | Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8
if ($compileExit -ne 0) { $compile; throw 'ROOT_TIME_SCALE_COMPILE_FAILED' }
$output = @(& $exe 2>&1)
$runExit = $LASTEXITCODE
$output | Set-Content -LiteralPath (Join-Path $run 'result.log') -Encoding utf8
[ordered]@{ sourceDirectory=$SourceDirectory; nativeDirectory=$NativeDirectory; compileExit=$compileExit;
    runExit=$runExit; nativeUnityExecution=$false; boundary='real product members and native GetDeltaTime/LocalDeltaTime with Unity/clock stubs';
    result=$output } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
$output
if ($runExit -ne 0) { throw 'ROOT_TIME_SCALE_TEST_FAILED' }
