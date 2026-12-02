#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory, [string]$Revision, [string]$NativeRoot)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or [IO.Path]::GetDirectoryName($out) -ne $tempRoot) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_NOT_FRESH' }
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
$generated = [Collections.Generic.List[string]]::new()
$null = Start-Transcript -LiteralPath (Join-Path $out 'result.log')
function Product([string]$name) {
    if (!$Revision) { return [IO.File]::ReadAllText((Join-Path $root "src/$name")) }
    $text = git -C $root show "${Revision}:src/$name"
    if ($LASTEXITCODE) { throw "PRODUCT_MISSING $name" }
    return $text -join "`n"
}
function Generate([string]$name, [string]$text) {
    $path = Join-Path $out $name
    $generated.Add($path)
    [IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($false))
    return $path
}
try {
    Write-Output "CHILD_VISUAL candidate=$root revision=$Revision output=$out"
    $boundary = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'EnemyChildPlaybackTests.cs'))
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
    $dependencies = @"
using System;
$boundary
namespace UnityEngine {
    public static class Shader { public static int PropertyToID(string name) { return name == "_EmissivePower" ? 1 : 0; } }
}
namespace EtgMultiplayer {
"@
    $protocol = Product 'EtgMultiplayerProtocol.cs'
    $dependencies += "public static class WireProtocol {`n"
    foreach ($name in 'Magic','EnvelopeSize','DatagramBudget','MaxInnerPayload') {
        $dependencies += [regex]::Match($protocol, '(?m)^        public const \w+ ' + $name + ' = [^;]+;').Value + "`n"
    }
    $dependencies += "}`n"
    foreach ($wire in 'EnemyChildAnimationWire','EnemyChildAnimWire','EnemyChildPoseWire','EnemySubPartsWire') {
        $dependencies += "public static class $wire {`n"
        foreach ($match in [regex]::Matches((Product "EtgMultiplayer$wire.cs"), '(?m)^        public const string \w*Guid = [^;]+;')) { $dependencies += $match.Value + "`n" }
        $dependencies += "}`n"
    }
    $dependencies += "}`n"
    $visibility = [regex]::Match((Product 'EtgMultiplayerMod.cs'), '(?ms)^        private void ApplyEnemyChildVisibility\([^)]*\).*?^        \}')
    $dependencies += @"
namespace EtgMultiplayer {
    using System.Collections.Generic;
    using UnityEngine;
    public partial class EtgMultiplayerPlugin {
$($visibility.Value)
    }
}
"@
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'EnemyChildVisualStateTests.cs'))
    if ($NativeRoot) {
        $native = [IO.File]::ReadAllText((Join-Path $NativeRoot 'tk2dBaseSprite.cs'))
        $depth = [regex]::Match($native, '(?ms)^\tpublic void UpdateZDepthAttached\(.*?^\t\}')
        if (!$depth.Success) { throw 'NATIVE_DEPTH_METHOD_MISSING' }
        $fixture = $fixture.Replace('public void RootDepthUpdate(float parentDepth) { depth = parentDepth - HeightOffGround; }',
            'public void RootDepthUpdate(float parentDepth) { UpdateZDepthAttached(parentDepth, 0f, true); }' + "`n" + $depth.Value)
        Write-Output "NATIVE method=tk2dBaseSprite.UpdateZDepthAttached source=$NativeRoot"
        $forceMaterial = [regex]::Match($native, '(?ms)^\tpublic void ForceUpdateMaterial\(\).*?^\t\}')
        if (!$forceMaterial.Success) { throw 'NATIVE_FORCE_MATERIAL_METHOD_MISSING' }
        $fixture = $fixture.Replace('public void ForceUpdateMaterial() { renderer.sharedMaterial = frameMaterial; }', $forceMaterial.Value)
        Write-Output "NATIVE method=tk2dBaseSprite.ForceUpdateMaterial source=$NativeRoot"
    }
    $inputs = @((Generate 'Dependencies.cs' $dependencies), (Generate 'VisualStateTests.cs' $fixture))
    foreach ($name in 'EtgMultiplayerEnemyChildAnimator.cs','EtgMultiplayerEnemyChildAnimatorWire.cs','EtgMultiplayerEnemyChildPlayback.cs','EtgMultiplayerProjectileWire.cs') {
        $inputs += Generate $name (Product $name)
    }
    $exe = Join-Path $out 'ChildVisual.exe'; $generated.Add($exe)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    & $compiler /nologo /noconfig /utf8output /codepage:65001 /langversion:5 /target:exe "/out:$exe" ("/reference:" + (Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')) ("/reference:" + (Join-Path (Split-Path -Parent $compiler) 'System.dll')) @inputs
    if ($LASTEXITCODE) { throw 'CHILD_VISUAL_COMPILE_FAILED' }
    & $exe
    $result = $LASTEXITCODE
    Write-Output "CHILD_VISUAL testExit=$result"
    if (!$Revision) {
        foreach ($suite in 'AnimatorWire','Playback') {
            $suiteExe = Join-Path $out "$suite.exe"; $generated.Add($suiteExe)
            $suiteInputs = @((Join-Path $root "src/EtgMultiplayerEnemyChild$suite.cs"), (Join-Path $PSScriptRoot "EnemyChild${suite}Tests.cs"))
            if ($suite -eq 'AnimatorWire') {
                $wireDependencies = 'namespace EtgMultiplayer { public static class WireProtocol {'
                foreach ($name in 'Magic','EnvelopeSize','DatagramBudget','MaxInnerPayload') {
                    $wireDependencies += [regex]::Match($protocol, '(?m)^        public const \w+ ' + $name + ' = [^;]+;').Value
                }
                $suiteInputs += Generate 'WireDependencies.cs' ($wireDependencies + '} }')
                $suiteInputs += Join-Path $root 'src/EtgMultiplayerProjectileWire.cs'
            }
            & $compiler /nologo /noconfig /utf8output /codepage:65001 /langversion:5 /target:exe "/out:$suiteExe" ("/reference:" + (Join-Path (Split-Path -Parent $compiler) 'System.dll')) @suiteInputs
            if ($LASTEXITCODE) { throw "${suite}_COMPILE_FAILED" }
            & $suiteExe
            if ($LASTEXITCODE) { $result = 1 }
        }
        if ($NativeRoot) {
            & (Join-Path $PSHOME 'pwsh.exe') -NoProfile -File (Join-Path $PSScriptRoot 'test_enemy_freeze_rate.ps1') -NativeRoot $NativeRoot
            if ($LASTEXITCODE) { $result = 1 }
        }
    }
} finally {
    $ancestor = Get-Item -LiteralPath $out
    while ($null -ne $ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE' }
        $ancestor = $ancestor.Parent
    }
    if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and $_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase) })
    if ($consumers.Count) { throw 'OUTPUT_HAS_CONSUMER' }
    foreach ($path in $generated) {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $out) { throw 'GENERATED_OUTSIDE_OUTPUT' }
        if (Test-Path -LiteralPath $path) {
            if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'GENERATED_REPARSE' }
            if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'GENERATED_OWNER_CHANGED' }
            Remove-Item -LiteralPath $path -Confirm:$false
        }
    }
    Write-Output 'CHILD_VISUAL generated source/EXE removed; result.log retained'
    $null = Stop-Transcript
}
exit $result
