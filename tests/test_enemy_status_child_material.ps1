#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$ChildSourceDirectory,
    [Parameter(Mandatory)][string]$NativeRoot,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$StatusRevision
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory)
$temporaryRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or [IO.Path]::GetDirectoryName($output) -ne $temporaryRoot -or (Test-Path -LiteralPath $output)) { throw 'OUTPUT_MUST_BE_FRESH_TEMP_CHILD' }
$null = New-Item -ItemType Directory -Path $output
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Members([string]$Text, [string]$Owner, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    foreach ($name in $Names) {
        $found = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Parent.Identifier.ValueText -ceq $Owner -and
            (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
             ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name))
        })
        if ($found.Count -eq 0) { throw "MEMBER_MISSING $Owner.$name" }
        foreach ($node in $found) { $node.ToFullString() }
    }
}
function Product([string]$Name) { [IO.File]::ReadAllText((Join-Path $ChildSourceDirectory "src/$Name")) }
function Generate([string]$Name, [string]$Text) {
    $path = Join-Path $output $Name
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
$fixture = [IO.File]::ReadAllText((Join-Path $ChildSourceDirectory 'tests/EnemyChildVisualStateTests.cs'))
$fixture = $fixture.Replace('public static class AccessTools', 'public static partial class AccessTools')
foreach ($name in 'Material','Renderer') {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture)
    $node = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($node.Count -ne 1) { throw "FIXTURE_CLASS_NOT_UNIQUE $name" }
    $fixture = $fixture.Remove($node[0].FullSpan.Start, $node[0].FullSpan.Length)
}
$fixture = $fixture.Replace('public class SpriteBoundary { public Renderer renderer = new Renderer(); }', 'public class SpriteBoundary { public Renderer renderer = new Renderer(); public int spriteId; }')
$fixture = $fixture.Replace('    public int spriteId;', '')
$fixture = $fixture.Replace('public class tk2dBaseSprite : SpriteBoundary', 'public partial class tk2dBaseSprite : SpriteBoundary')
$fixture = $fixture.Replace('if (!usesOverrideMaterial) renderer.sharedMaterial = material;', 'UpdateMaterial();')
$fixture = $fixture.Replace('if (!usesOverrideMaterial) renderer.sharedMaterial = frameMaterial;', 'UpdateMaterial();')
$fixture = $fixture.Replace('public class HealthHaver { public bool HasHealthBar; }', 'public class HealthHaver { public bool HasHealthBar; public readonly List<tk2dBaseSprite> bodySprites = new List<tk2dBaseSprite>(); }')
$fixture = $fixture.Replace('public class AIActor', 'public partial class AIActor')
$fixture = $fixture.Replace('    public HealthHaver healthHaver;', '    public HealthHaver healthHaver = new HealthHaver();')
$nativeSprite = [IO.File]::ReadAllText((Join-Path $NativeRoot 'tk2dSprite.cs'))
$nativeBase = [IO.File]::ReadAllText((Join-Path $NativeRoot 'tk2dBaseSprite.cs'))
$force = (Members $nativeBase 'tk2dBaseSprite' @('ForceUpdateMaterial')) -join "`n"
$fixture = $fixture.Replace('public void ForceUpdateMaterial() { renderer.sharedMaterial = frameMaterial; }', $force)
$nativeMethods = ((Members $nativeSprite 'tk2dSprite' @('UpdateMaterial','CopyPropertyBlock')) -join "`n").Replace('protected override void UpdateMaterial()', 'public void UpdateMaterial()')
$fixture += "`npublic partial class tk2dBaseSprite { $nativeMethods }"
$boundary = [IO.File]::ReadAllText((Join-Path $ChildSourceDirectory 'tests/EnemyChildPlaybackTests.cs'))
$boundary = $boundary.Substring($boundary.IndexOf('namespace UnityEngine'), $boundary.IndexOf('public static class EnemyChildPlaybackTests') - $boundary.IndexOf('namespace UnityEngine'))
$boundary = $boundary.Replace('public int loopStart;', 'public int loopStart; public string name;')
$boundary = $boundary.Replace('public object[] frames;', 'public tk2dSpriteAnimationFrame[] frames;')
$boundary = $boundary.Replace('public float clipTime;', @'
public float clipTime;
public float ClipFps { get { return CurrentClip.fps; } set { } }
public tk2dSpriteAnimation Library;
public UnityEngine.GameObject gameObject = new UnityEngine.GameObject();
public UnityEngine.Transform transform;
public tk2dBaseSprite Sprite;
public void ForceClearCurrentClip() { CurrentClip = null; }
'@)
$boundary = $boundary.Replace('public static int Clamp(', 'public static int Min(int first, int second) { return Math.Min(first, second); } public static int Clamp(')
$boundary = $boundary.Replace('public void SetFrame(int frame, bool events) { shownFrame = frame; }', @'
public void SetFrame(int frame, bool events) {
    shownFrame = frame;
    tk2dSpriteAnimationFrame selected = CurrentClip.frames[frame];
    if (selected != null && selected.spriteCollection != null) Sprite.SetSprite(selected.spriteCollection, selected.spriteId);
}
'@)
$boundary = $boundary.Replace('shownFrame = (int)clipTime;', 'SetFrame(Math.Min((int)clipTime, clip.frames.Length - 1), false);')
$dependencies = "using System;`n$boundary`nnamespace EtgMultiplayer { public static class WireProtocol {"
$protocol = Product 'EtgMultiplayerProtocol.cs'
foreach ($name in 'Magic','EnvelopeSize','DatagramBudget','MaxInnerPayload') {
    $dependencies += [regex]::Match($protocol, '(?m)^        public const \w+ ' + $name + ' = [^;]+;').Value
}
$dependencies += '}'
foreach ($wire in 'EnemyChildAnimationWire','EnemyChildAnimWire','EnemyChildPoseWire','EnemySubPartsWire') {
    $dependencies += "public static class $wire {"
    foreach ($match in [regex]::Matches((Product "EtgMultiplayer$wire.cs"), '(?m)^        public const string \w*Guid = [^;]+;')) { $dependencies += $match.Value }
    $dependencies += '}'
}
$dependencies += '}'
if ($StatusRevision) {
    $status = @(& git -C $project show "${StatusRevision}:src/EtgMultiplayerEnemyStatus.cs") -join "`n"
    if ($LASTEXITCODE) { throw 'STATUS_REVISION_NOT_FOUND' }
} else { $status = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerEnemyStatus.cs')) }
$statusMembers = Members $status 'EtgMultiplayerPlugin' @('EnemyFlashState','EnemyFlashSeconds','enemyFlashByEntity','enemyFlashSeqSeen','enemyStatusFlashScratch','enemyStatusFlashNative','enemyStatusSyncs','ReceiveEnemyFlashSequence','TickEnemyFlash','RestoreEnemyFlash','SyncMirrorOverrideMaterial')
if ($status.Contains('IndependentDamageFlashersField')) { $statusMembers += Members $status 'EtgMultiplayerPlugin' @('IndependentDamageFlashersField') }
if ($status -match '\bAddEnemyFlashSprite\(') { $statusMembers += Members $status 'EtgMultiplayerPlugin' @('AddEnemyFlashSprite') }
$statusSlice = 'using System; using System.Collections.Generic; using System.Reflection; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($statusMembers -join "`n") + '} }'
$inputs = @((Generate 'Status.cs' $statusSlice), (Generate 'ChildFixture.cs' $fixture), (Generate 'Dependencies.cs' $dependencies), (Join-Path $PSScriptRoot 'EnemyStatusChildMaterialTests.cs'))
foreach ($name in 'EtgMultiplayerEnemyChildAnimator.cs','EtgMultiplayerEnemyChildAnimatorWire.cs','EtgMultiplayerEnemyChildPlayback.cs','EtgMultiplayerProjectileWire.cs') { $inputs += Join-Path $ChildSourceDirectory "src/$name" }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $output 'StatusChildMaterial.exe'
& $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 -r:System.Core.dll -r:System.dll -main:EtgMultiplayer.StatusChildMaterialEntry "-out:$executable" @inputs 2>&1 | Tee-Object -FilePath (Join-Path $output 'compile.log')
if ($LASTEXITCODE) { throw 'STATUS_CHILD_COMPILE_FAILED' }
& $executable 2>&1 | Tee-Object -FilePath (Join-Path $output 'result.log')
$testExit = $LASTEXITCODE
[ordered]@{ statusRevision=$StatusRevision; childSource=$ChildSourceDirectory; compileExit=0; testExit=$testExit; gameRun=$false; nativeMethods=@('tk2dSprite.UpdateMaterial','tk2dSprite.CopyPropertyBlock','tk2dBaseSprite.ForceUpdateMaterial') } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
exit $testExit
