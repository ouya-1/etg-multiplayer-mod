#requires -Version 7.0
param(
    [ValidateSet('None', 'NoCapture', 'ReferenceOnly', 'InventoryOnly', 'KeepTerminal', 'NoUiPose', 'AutoFrame', 'NoBodyRebind', 'NoPoolEnd', 'ForgetOnReject')]
    [string]$Mutation = 'None',
    [switch]$CompileOnly,
    [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$OutputDirectory = '',
    [string]$SourceDirectory = '',
    [string]$OutputPrefix = 'etgm-r14-rage-'
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$productSource = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path $project 'src' }
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory $OutputPrefix
$result = [ordered]@{ status = 'blocked'; mutation = $Mutation; nativeExecution = $false; runs = $run.Runs }
$failure = $null
try {
    foreach ($assemblyName in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $PSHOME ($assemblyName + '.dll'))
    }
    function Read-Node([string]$SourceText, [string]$Kind, [string]$Name, [string]$Parent = '') {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($SourceText)
        $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.GetType().Name -eq ($Kind + 'Syntax') -and
            $(if ($Kind -eq 'NamespaceDeclaration') { $_.Name.ToString() -eq $Name } else { $_.Identifier.ValueText -eq $Name }) -and
            (!$Parent -or $_.Parent.Identifier.ValueText -eq $Parent)
        })
        if ($nodes.Count -ne 1) { throw "Expected one source node: $Parent.$Name" }
        return $SourceText.Substring($nodes[0].Span.Start, $nodes[0].Span.Length)
    }
    $native = Join-Path (Join-Path $GameRoot 'multiplayer_mod') 'decompiled'
    $chunks = [Collections.Generic.List[string]]::new()
    foreach ($class in @('RagePassiveItem', 'SmartOverheadVFXController')) {
        $text = [IO.File]::ReadAllText((Join-Path $native ($class + '.cs')))
        $chunks.Add((Read-Node $text 'ClassDeclaration' $class))
    }
    $extracts = @(
        @{ Class = 'GameActor'; Methods = @('PlayEffectOnActor') },
        @{ Class = 'tk2dBaseSprite'; Methods = @('UpdateZDepthAttached') },
        @{ Class = 'tk2dSpriteAnimator'; Methods = @('PlayAndDestroyObject', 'StopAndDestroyGameObject') }
    )
    foreach ($entry in $extracts) {
        $text = [IO.File]::ReadAllText((Join-Path $native ($entry.Class + '.cs')))
        $methods = foreach ($method in $entry.Methods) { Read-Node $text 'MethodDeclaration' $method $entry.Class }
        $chunks.Add('public partial class ' + $entry.Class + ' {' + ($methods -join "`n") + '}')
    }
    $nativePath = Join-Path $run.Scratch 'RageExtracted.cs'
    [IO.File]::WriteAllText($nativePath, ('using System; using System.Collections; using UnityEngine;' + ($chunks -join "`n")))
    $boundaryText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerBattleStandardFixture.cs'))
    $boundary = Read-Node $boundaryText 'NamespaceDeclaration' 'UnityEngine'
    $boundary = $boundary.Replace('public struct Vector3', 'public partial struct Vector3').Replace('public struct Vector2', 'public partial struct Vector2').Replace('public static class Mathf', 'public static partial class Mathf')
    $boundaryPath = Join-Path $run.Scratch 'UnityBoundary.cs'
    [IO.File]::WriteAllText($boundaryPath, ('using System; using System.Collections.Generic; using System.Linq;' + $boundary))
    $runtime = [IO.File]::ReadAllText((Join-Path $productSource 'EtgMultiplayerPlayerRageFace.cs'))
    $visual = [IO.File]::ReadAllText((Join-Path $productSource 'PlayerRageFaceVisual.cs'))
    $pool = [IO.File]::ReadAllText((Join-Path $productSource 'PlayerRageFacePoolReference.cs'))
    $wire = [IO.File]::ReadAllText((Join-Path $productSource 'PlayerRageFaceWire.cs'))
    switch ($Mutation) {
        'NoCapture' { $runtime = $runtime.Replace('plugin.rageFaceSources.Add(animator, source);', '') }
        'ReferenceOnly' { $runtime = $runtime.Replace('if (source.Ended || source.Animator == null || source.Owner == null) return frame;', 'if (source.Ended || source.Animator == null || source.Owner == null || source.Animator.CurrentClip.name == "rage_face_vfx_out") return frame;') }
        'InventoryOnly' { $runtime = $runtime.Replace('if (!sessionStarted || !LocalVitalsReady()) return;', 'if (!sessionStarted || !LocalVitalsReady() || source.Owner.passiveItems.Count == 0) return;') }
        'KeepTerminal' { $runtime = $runtime.Replace('view.Visual.Clear(); rageFaceViews.Remove(key);', 'rageFaceViews.Remove(key);') }
        'NoUiPose' { $runtime = $runtime.Replace('frame.Euler = ', 'frame.Position.y = 1.375f; frame.Euler = ') }
        'AutoFrame' { $visual = $visual.Replace('Sprite.SetSprite(template.Collection, frame.Sprite);', 'Sprite.SetSprite(template.Collection, 190);') }
        'NoBodyRebind' { $visual = $visual.Replace('if (body != finalBody || instance != frame.Instance) Clear();', 'if (instance != frame.Instance) Clear();') }
        'NoPoolEnd' { $pool = $pool.Replace('Source.Ended = true;', 'Source = null; return;') }
        'ForgetOnReject' { $runtime = $runtime.Replace('if (result == SendResult.Sent || result == SendResult.BufferConsumed) target.Accepted = true;', 'if (true) target.Accepted = true;') }
    }
    $runtimePath = Join-Path $run.Scratch 'EtgMultiplayerPlayerRageFace.cs'
    $visualPath = Join-Path $run.Scratch 'PlayerRageFaceVisual.cs'
    $poolPath = Join-Path $run.Scratch 'PlayerRageFacePoolReference.cs'
    $wirePath = Join-Path $run.Scratch 'PlayerRageFaceWire.cs'
    [IO.File]::WriteAllText($runtimePath, $runtime)
    [IO.File]::WriteAllText($visualPath, $visual)
    [IO.File]::WriteAllText($poolPath, $pool)
    [IO.File]::WriteAllText($wirePath, $wire)
    $sources = @((Join-Path $PSScriptRoot 'RageFaceRetirementTests.cs'), $nativePath, $boundaryPath, $runtimePath, $visualPath, $poolPath) + @(
        $wirePath, 'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs'
    ) | ForEach-Object { if ([IO.Path]::IsPathRooted($_)) { $_ } else { Join-Path $productSource $_ } }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $core = Join-Path $GameRoot 'BepInEx/core'
    $exe = Join-Path $run.Scratch 'PlayerRageFaceOffline.exe'
    $arguments = @('-nologo', '-noconfig', '-langversion:5', '-target:exe', '-nowarn:0649,0414,0169', '-utf8output',
        "-out:$exe", "-r:$framework/System.dll", "-r:$framework/System.Core.dll",
        ('-r:' + (Join-Path $core '0Harmony.dll')), ('-r:' + (Join-Path $core 'Mono.Cecil.dll'))) + $sources
    $compile = Invoke-OfflineFixtureProcess $run (Join-Path $framework 'csc.exe') $arguments 'compile'
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'Rage fixture compile failed; not a negative control.' }
    $result.extracted = @('RagePassiveItem (whole)', 'SmartOverheadVFXController (whole)', 'GameActor.PlayEffectOnActor',
        'tk2dBaseSprite.UpdateZDepthAttached', 'tk2dSpriteAnimator.PlayAndDestroyObject', 'tk2dSpriteAnimator.StopAndDestroyGameObject')
    $result.boundary = 'Whole production source and extracted native methods in CLR boundary models. Unity transforms, scheduling and animation steps are substitutes, not native timing or pixel acceptance. Shared integration is owned by mainline.'
    if ($CompileOnly) { $result.status = 'compiled-only' }
    else {
        foreach ($dependency in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
            Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $run.Scratch
        }
        $test = Invoke-OfflineFixtureProcess $run $exe @($Mutation, $GameRoot) 'test'
        Write-Output ($test.Text -split "`r?`n" | Where-Object { $_ -match '^(FAIL |ERROR |PLAYER_RAGE_FACE )' })
        if ($test.Text -notmatch 'PLAYER_RAGE_FACE checks=(\d+) failures=(\d+)') { Write-Output $test.Text; throw 'Rage behavior summary missing.' }
        $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]
        if ($Mutation -eq 'None') {
            if ($test.ExitCode -ne 0 -or $result.failures -ne 0) { throw 'Rage behavior suite failed.' }
            $result.status = 'passed'
        } else {
            $target = switch ($Mutation) {
                'NoCapture' { 'FAIL first native damage registers source' }
                'ReferenceOnly' { 'FAIL cleared item reference retains outgoing instance' }
                'InventoryOnly' { 'FAIL dropped item coroutine continues source capture' }
                'KeepTerminal' { 'FAIL terminal removes only completed face' }
                'NoUiPose' { 'FAIL real SmartOverhead UI offset reaches visual' }
                'AutoFrame' { 'FAIL sampled outgoing frame reaches visual' }
                'NoBodyRebind' { 'FAIL body replacement retires old visual' }
                'NoPoolEnd' { 'FAIL pool retirement sends immediate terminal' }
                'ForgetOnReject' { 'FAIL rejected terminal stays pending and blocks newer lifecycle before retry' }
            }
            if ($test.ExitCode -ne 1 -or !$test.Text.Contains($target) -or $test.Text.Contains('ERROR ')) { throw 'Negative control missed intended behavior.' }
            $result.status = 'negative-control-rejected'; $result.target = $target
        }
    }
} catch {
    $failure = $_; $result.error = $_.Exception.Message
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupError = $_.Exception.Message; if (!$failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
}
if ($failure) { Write-Error $failure; exit 1 }
