#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$NativeRoot,
    [Parameter(Mandatory)][string]$HarmonyPath,
    [string]$BaselineRevision,
    [switch]$ApplyRootWiring
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or (Test-Path -LiteralPath $output)) { throw 'OUTPUT_MUST_BE_FRESH_ABSOLUTE' }
$null = New-Item -ItemType Directory -Path $output
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Product([string]$Name) {
    if (-not $BaselineRevision) { return [IO.File]::ReadAllText((Join-Path $project "src/$Name")) }
    $lines = @(& git -C $project show "${BaselineRevision}:src/$Name")
    if ($LASTEXITCODE) { throw "SOURCE_READ_FAILED $Name" }
    return $lines -join "`n"
}
function Members([string]$Text, [string]$Owner, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    foreach ($name in $Names) {
        $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq $Owner -and
            (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
             ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name))
        })
        if ($nodes.Count -eq 0) { throw "MEMBER_MISSING $Owner.$name" }
        foreach ($node in $nodes) { $node.ToFullString() }
    }
}
$animation = Product 'EtgMultiplayerMeduziAnimation.cs'
$body = Product 'EtgMultiplayerMeduziBodyAnimation.cs'
$visual = Product 'EtgMultiplayerMeduziVisuals.cs'
$mod = Product 'EtgMultiplayerMod.cs'
$root = (Members $mod 'EtgMultiplayerPlugin' @('ApplyEnemyBodyFrame')) -join "`n"
if ($ApplyRootWiring -and -not $root.Contains('ApplyMeduziRootFrame(')) {
    $start = $root.IndexOf('                if (st.guid == MeduziMuzzleGuid')
    $end = $root.IndexOf('                if (!bossPresentation', $start)
    if ($start -lt 0 -or $end -le $start) { throw 'ROOT_WIRING_ANCHOR_MISSING' }
    $root = $root.Substring(0, $start) + @'
                if (st.guid == MeduziMuzzleGuid
                    && ApplyMeduziRootFrame(enemyId, st, liveAnim, clip)) return;

'@ + $root.Substring($end)
}
$members = @($root)
$members += Members $mod 'EtgMultiplayerPlugin' @('ReplicaFrameDriftMax','ReplicaFrameNudgeSeconds')
$members += Members (Product 'EtgMultiplayerBosses.cs') 'EtgMultiplayerPlugin' @('TryStartClientMeduziIntro')
$members += Members $visual 'EtgMultiplayerPlugin' @(
    'PushMeduziAttacks','FindMeduziUnderwaters','FindMeduziCrawl','BroadcastMeduziVisual','MeduziState',
    'HandleMeduziEvent','MeduziPendingEvent','meduziPendingEvents','meduziEventSeen')
if ($visual -match 'class ClientMeduziStoneWave\b') {
    $members += Members $visual 'EtgMultiplayerPlugin' @('ClientMeduziStoneWave','clientMeduziStoneWaves')
}
if ($visual -match 'uint\[\] meduziPending\b') { $members += Members $visual 'EtgMultiplayerPlugin' @('meduziPending') }
$generated = 'using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using UnityEngine; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '} }'
$nativeAi = [IO.File]::ReadAllText((Join-Path $NativeRoot 'AIAnimator.cs'))
$nativeTk = [IO.File]::ReadAllText((Join-Path $NativeRoot 'tk2dSpriteAnimator.cs'))
$freeze = [IO.File]::ReadAllText((Join-Path $NativeRoot 'GameActorFreezeEffect.cs'))
$freezeAmount = [regex]::Match($freeze, 'float num6 = [^;]+;').Value
$freezeWrite = [regex]::Match($freeze, 'actor\.aiAnimator\.FpsScale = \(\(!actor\.IsFalling\)[^;]+;').Value
if (-not $freezeAmount -or -not $freezeWrite) { throw 'NATIVE_FREEZE_EXTRACTION_FAILED' }
$generated += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private static void NativeFreeze(AIActor actor) {' + $freezeAmount + $freezeWrite + '} } }'
$generated += 'public partial class AIAnimator {' + ((Members $nativeAi 'AIAnimator' @('FpsScale','IsIdle','EndAnimation','EndAnimationIf','GetFps')) -join "`n") + '}'
$generated += 'public partial class tk2dSpriteAnimator {' + ((Members $nativeTk 'tk2dSpriteAnimator' @('ClipFps','UpdateAnimation','SetFrameInternal','GetDeltaTime','LateUpdate')) -join "`n") + '}'
$nativeActor = [IO.File]::ReadAllText((Join-Path $NativeRoot 'AIActor.cs'))
$generated += 'public partial class AIActor {' + ((Members $nativeActor 'AIActor' @('LocalDeltaTime')) -join "`n") + '}'
$generated += 'namespace EtgMultiplayer { internal static class EnemyChildPlayback {' + ((Members (Product 'EtgMultiplayerEnemyChildPlayback.cs') 'EnemyChildPlayback' @('Seek','Drift')) -join "`n") + '} }'
$paths = @()
foreach ($entry in @(
    @{ name='ProductMembers.cs'; text=$generated },
    @{ name='Animation.cs'; text=$animation },
    @{ name='Body.cs'; text=$body },
    @{ name='Wire.cs'; text=(Product 'EtgMultiplayerMeduziPresentationWire.cs') },
    @{ name='Policy.cs'; text=(Product 'EtgMultiplayerTransportPolicy.cs') }
)) {
    $path = Join-Path $output $entry.name
    [IO.File]::WriteAllText($path, $entry.text, [Text.UTF8Encoding]::new($false))
    $paths += $path
}
$paths += Join-Path $PSScriptRoot 'MeduziAnimationSyncTests.cs'
$harmonyCopy = Join-Path $output ([IO.Path]::GetFileName($HarmonyPath))
Copy-Item -LiteralPath $HarmonyPath -Destination $harmonyCopy
foreach ($dependency in 'Mono.Cecil.dll','MonoMod.Utils.dll','MonoMod.RuntimeDetour.dll') {
    Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $HarmonyPath) $dependency) -Destination (Join-Path $output $dependency)
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $output 'MeduziAnimationSyncTests.exe'
$compile = @(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-r:$harmonyCopy" "-out:$executable" @paths 2>&1)
$compileExit = $LASTEXITCODE
$compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
if ($compileExit) { $compile; throw 'MEDUZI_SYNC_COMPILE_FAILED' }
$log = @(& $executable 2>&1)
$runExit = $LASTEXITCODE
$log | Set-Content -LiteralPath (Join-Path $output 'result.log') -Encoding utf8
$log
[ordered]@{ baseline=$BaselineRevision; rootWiringOverlay=[bool]$ApplyRootWiring; compileExit=$compileExit; runExit=$runExit; gameRun=$false } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
exit $runExit
