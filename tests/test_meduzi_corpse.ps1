#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$NativeRoot,
    [Parameter(Mandatory)][string]$HarmonyPath,
    [string]$BaselineReplayRevision
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or
    -not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $output)) { throw 'OUTPUT_MUST_BE_FRESH_ABSOLUTE_TEMP' }
$ancestorPath = [IO.Path]::GetDirectoryName($output)
while ($ancestorPath) {
    if ((Get-Item -LiteralPath $ancestorPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "REPARSE_ANCESTOR: $ancestorPath"
    }
    $ancestorPath = [IO.Path]::GetDirectoryName($ancestorPath)
}
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Read-Members([string]$Text, [string]$Type, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    foreach ($name in $Names) {
        $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq $Type -and $_.PSObject.Properties['Identifier'] -and
            $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "MEMBER_COUNT: $Type.$name $($nodes.Count)" }
        $nodes[0].ToFullString()
    }
}
$boss = Get-Content -LiteralPath (Join-Path $project 'src/EtgMultiplayerBossDeath.cs') -Raw
if ($BaselineReplayRevision) {
    $bossLines = @(& git -C $project show "${BaselineReplayRevision}:src/EtgMultiplayerBossDeath.cs")
    if ($LASTEXITCODE) { throw 'BASELINE_REPLAY_READ_FAILED' }
    $boss = $bossLines -join "`n"
}
$death = Get-Content -LiteralPath (Join-Path $project 'src/EtgMultiplayerDeathFx.cs') -Raw
$projectiles = Get-Content -LiteralPath (Join-Path $project 'src/EtgMultiplayerProjectiles.cs') -Raw
$mod = Get-Content -LiteralPath (Join-Path $project 'src/EtgMultiplayerMod.cs') -Raw
$modTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($mod)
$discard = @($modTree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Condition.ToString() -ceq 'IsClient && replicaDiscardDeadlines.Count > 0'
})
if ($discard.Count -ne 1) { throw "REPLICA_DISCARD_BLOCK_COUNT: $($discard.Count)" }
$members = @(Read-Members $boss 'EtgMultiplayerPlugin' @('ReplayMeduziDeathShow', 'ReplayMeduziDeathShowRoutine', 'RetireBossBody'))
$members += Read-Members $death 'EtgMultiplayerPlugin' @('ClearDeathFx')
$members += Read-Members $projectiles 'EtgMultiplayerPlugin' @('TryFindEnemyActor')
$members += Read-Members $mod 'EtgMultiplayerPlugin' @('BroadcastPacket')
$world = Get-Content -LiteralPath (Join-Path $project 'src/EtgMultiplayerWorld.cs') -Raw
$members += Read-Members $world 'EtgMultiplayerPlugin' @('SendWorldPacket')
$transport = Get-Content -LiteralPath (Join-Path $project 'src/EtgMultiplayerTransport.cs') -Raw
$transportTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($transport)
$peerHandle = @($transportTree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'PeerHandle'
})
if ($peerHandle.Count -ne 1) { throw "PEER_HANDLE_TYPE_COUNT: $($peerHandle.Count)" }
$arguments = if ($BaselineReplayRevision) { 'actor, controller, actor.gameObject.GetInstanceID()' } else { 'actor, actor.gameObject.GetInstanceID(), id' }
$generated = "using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using System.Net; using UnityEngine; namespace EtgMultiplayer {" +
    $peerHandle[0].ToFullString() + "`npublic partial class EtgMultiplayerPlugin {`n" +
    ($members -join "`n") + "`nprivate void BeginMeduziForTest(AIActor actor, Component controller, ushort id) { retiringVisuals.Begin(actor.gameObject.GetInstanceID(), Time.unscaledTime); ReplayMeduziDeathShow($arguments); }" +
    "`nprivate void TickReplicaDiscardForTest() {" + $discard[0].ToFullString() + "`n} } }"
$pedestal = Get-Content -LiteralPath (Join-Path $NativeRoot 'RewardPedestal.cs') -Raw
$start = $pedestal.IndexOf('List<CollisionData> overlappingRigidbodies')
$end = $pedestal.IndexOf('PhysicsEngine.Instance.RegisterOverlappingGhostCollisionExceptions', $start)
if ($start -lt 0 -or $end -le $start) { throw 'NATIVE_REWARD_OVERLAP_BLOCK_MISSING' }
$nativeReward = "using System.Collections.Generic; public class RewardPedestal : BraveBehaviour { public void FinishOverlap() {`n" +
    $pedestal.Substring($start, $end - $start) + "`n} }"
$scratch = @()
$compileExit = $null
$testExit = $null
$cleanup = 'NOT_ATTEMPTED'
try {
    foreach ($entry in @(
        @{ name = 'ProductMembers.cs'; text = $generated },
        @{ name = 'MeduziDeathController.cs'; text = (Get-Content -LiteralPath (Join-Path $NativeRoot 'MeduziDeathController.cs') -Raw) },
        @{ name = 'RewardOverlap.cs'; text = $nativeReward }
    )) {
        $path = Join-Path $output $entry.name
        [IO.File]::WriteAllText($path, $entry.text, [Text.UTF8Encoding]::new($false))
        $scratch += $path
    }
    foreach ($dependency in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll')) {
        $path = Join-Path $output $dependency
        Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $HarmonyPath) $dependency) -Destination $path
        $scratch += $path
    }
    $executable = Join-Path $output 'MeduziCorpseTests.exe'
    $scratch += $executable
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compileArguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5',
        '/nowarn:0649', '/reference:System.dll', '/reference:System.Core.dll',
        "/reference:$(Join-Path $output '0Harmony.dll')", "/out:$executable") +
        @($scratch | Where-Object { $_.EndsWith('.cs') }) + @(
        (Join-Path $project 'src/EtgMultiplayerMeduziCorpse.cs'),
        (Join-Path $project 'src/EtgMultiplayerMeduziCorpseWire.cs'),
        (Join-Path $project 'src/EtgMultiplayerRetiring.cs'),
        (Join-Path $PSScriptRoot 'MeduziCorpseTests.cs'))
    $compileLog = @(& $compiler @compileArguments 2>&1)
    $compileExit = $LASTEXITCODE
    $compileLog | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($compileExit) { $compileLog; throw "MEDUZI_CORPSE_COMPILE_FAILED: $compileExit" }
    $testLog = @(& $executable 2>&1)
    $testExit = $LASTEXITCODE
    $testLog | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testLog
} finally {
    $ancestor = Get-Item -LiteralPath $output -Force
    while ($ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "REPARSE_ANCESTOR: $($ancestor.FullName)" }
        $ancestor = $ancestor.Parent
    }
    if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
        (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
        ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
    if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
    foreach ($path in $scratch) {
        if (-not (Test-Path -LiteralPath $path)) { continue }
        $item = Get-Item -LiteralPath $path -Force
        if ($item.DirectoryName -ne $output -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "SCRATCH_NOT_OWNED: $path" }
    }
    foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force } }
    $cleanup = 'DELETED_OWNED_SCRATCH'
    [ordered]@{
        baselineReplay = $BaselineReplayRevision; observerAndWire = 'current isolated source'; compileExit = $compileExit
        testExit = $testExit; productionMessage = '0xC7'
        owner = $owner; cleanup = $cleanup; nativeExecution = $false; window = 'NOT_USED'
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
exit $testExit
