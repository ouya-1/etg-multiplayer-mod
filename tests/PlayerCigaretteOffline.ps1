#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [ValidateSet('None', 'Original', 'NoCapture', 'MissingSmoke', 'WrongResource', 'GroundKillsRoot', 'RawAlpha', 'LoseOrigin', 'InactiveEnds', 'PoolReferenceOff', 'MixedLaneAssembly', 'LegacyPitfall', 'RootRejectBlocksSmoke', 'PitfallTextureOff', 'BulkClearOff')]
    [string]$Mutation = 'None',
    [ValidateSet('All', 'Pitfall', 'Disconnect')][string]$Case = 'All',
    [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-r11-cigarette-'
$result = [ordered]@{ status = 'blocked'; mutation = $Mutation; case = $Case; nativeUnityExecution = $false; runs = $run.Runs }
$failure = $null
try {
    $runtime = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerPlayerCigarette.cs'))
    $visual = [IO.File]::ReadAllText((Join-Path $project 'src/PlayerCigaretteVisual.cs'))
    switch ($Mutation) {
        'NoCapture' { $runtime = $runtime.Replace('plugin.cigaretteSources.Add(source);', 'if (false) plugin.cigaretteSources.Add(source);') }
        'MissingSmoke' { $runtime = $runtime.Replace('ParticleSystem smoke = source.Smoke;', 'ParticleSystem smoke = null;') }
        'WrongResource' { $runtime = $runtime.Replace('__instance.PickupObjectId != PlayerCigaretteWire.ItemId', '__instance.PickupObjectId != 204') }
        'GroundKillsRoot' { $runtime = $runtime.Replace('if (source.Root != null)', 'if (source.Root != null && source.Root.GetComponent<tk2dSpriteAnimator>().Playing)') }
        'RawAlpha' { $runtime = $runtime.Replace('Color = particle.GetCurrentColor(smoke)', 'Color = particle.startColor') }
        'LoseOrigin' { $runtime = $runtime.Replace('connection.originBinding);', '999u);') }
        'InactiveEnds' {
            $runtime = $runtime.Replace('if (source.Root != null)', 'if (source.Root != null && source.Root.activeInHierarchy)')
            $runtime = $runtime.Replace('if (smoke != null)', 'if (smoke != null && smoke.gameObject.activeInHierarchy)')
        }
        'PoolReferenceOff' { $runtime = $runtime.Replace('reference.Source = source;', 'reference.Source = null;') }
        'MixedLaneAssembly' { $runtime = $runtime.Replace('(packet[4] == PlayerCigaretteWire.EventMessage ? view.Events : view.State)', 'view.State') }
        'LegacyPitfall' {
            $runtime = $runtime.Replace('if (materialIndex < 0) materialIndex = Array.FindIndex(materials, candidate => candidate.mainTexture == material.mainTexture);', '')
            $visual = $visual.Replace('bool rootApplied = ApplyRoot(frame);', 'bool rootApplied = ApplyRoot(frame); if (!rootApplied) return false;')
        }
        'RootRejectBlocksSmoke' { $visual = $visual.Replace('bool rootApplied = ApplyRoot(frame);', 'bool rootApplied = ApplyRoot(frame); if (!rootApplied) return false;') }
        'PitfallTextureOff' { $runtime = $runtime.Replace('frame.Material = (ushort)materialIndex;', 'frame.Material = 0;') }
    }
    $runtimePath = Join-Path $run.Scratch 'EtgMultiplayerPlayerCigarette.cs'
    [IO.File]::WriteAllText($runtimePath, $runtime)
    $visualPath = Join-Path $run.Scratch 'PlayerCigaretteVisual.cs'
    [IO.File]::WriteAllText($visualPath, $visual)
    foreach ($assemblyName in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $PSHOME ($assemblyName + '.dll'))
    }
    $nativeSource = Join-Path (Join-Path $GameRoot 'multiplayer_mod') 'decompiled'
    $nativeText = [IO.File]::ReadAllText((Join-Path $nativeSource 'DebrisObject.cs'))
    $sessionText = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerSession.cs'))
    function Read-Method([string]$SourceText, [string]$Class, [string]$Name) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($SourceText)
        $methods = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -eq $Class -and $_.Identifier.ValueText -eq $Name
        })
        if ($methods.Count -ne 1) { throw "Expected one actual source method: $Class.$Name" }
        return $SourceText.Substring($methods[0].Span.Start, $methods[0].Span.Length)
    }
    $clear = Read-Method $sessionText 'EtgMultiplayerPlugin' 'ClearRemotePlayers'
    if ($Mutation -eq 'BulkClearOff') { $clear = $clear.Replace('foreach (int slot in remotePlayers.Keys) ClearPlayerCigaretteSlot(slot);', '') }
    $nativeMethods = @('FallIntoPit', 'FadeToOverrideColor', 'HandleOverrideColorFade' | ForEach-Object { Read-Method $nativeText 'DebrisObject' $_ })
    $managerText = [IO.File]::ReadAllText((Join-Path $nativeSource 'GameManager.cs'))
    $pitDepth = [regex]::Match($managerText, 'public static float PIT_DEPTH\s*=[^;]+;')
    if (-not $pitDepth.Success) { throw 'Actual native PIT_DEPTH declaration missing.' }
    $extractedPath = Join-Path $run.Scratch 'PlayerCigaretteExtracted.cs'
    [IO.File]::WriteAllText($extractedPath, ('using System; using System.Collections; using UnityEngine;' +
        'public partial class DebrisObject {' + ($nativeMethods -join "`n") + '}' +
        'public sealed partial class GameManager {' + $pitDepth.Value + '}' +
        'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $clear + '}}'))
    $result.extracted = @('DebrisObject.FallIntoPit', 'DebrisObject.FadeToOverrideColor',
        'DebrisObject.HandleOverrideColorFade', 'GameManager.PIT_DEPTH', 'EtgMultiplayerPlugin.ClearRemotePlayers')
    $result.boundary = 'Actual native source methods run only in a CLR model of renderers, material cloning, terrain and coroutine scheduling. Native game and Unity assemblies are read only as metadata. Actual product bulk cleanup is extracted verbatim; DropConnection call chain is checked passively.'
    $sources = @((Join-Path $PSScriptRoot 'PlayerCigaretteFixture.cs'), $runtimePath, $visualPath, $extractedPath) + @(
        'PlayerCigaretteWire.cs', 'PlayerCigarettePoolReference.cs', 'EtgMultiplayerProjectileWire.cs',
        'EtgMultiplayerProtocol.cs', 'EtgMultiplayerTransport.cs', 'EtgMultiplayerTransportPolicy.cs',
        'EtgMultiplayerReliableStream.cs'
    ) | ForEach-Object { if ([IO.Path]::IsPathRooted($_)) { $_ } else { Join-Path (Join-Path $project 'src') $_ } }
    $result.sources = @($sources | Where-Object { $_ -notin @($runtimePath, $visualPath, $extractedPath) }) + @(
        (Join-Path $project 'src/EtgMultiplayerPlayerCigarette.cs'), (Join-Path $project 'src/PlayerCigaretteVisual.cs'),
        (Join-Path $project 'src/EtgMultiplayerSession.cs'), (Join-Path $nativeSource 'DebrisObject.cs'), (Join-Path $nativeSource 'GameManager.cs'))
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $core = Join-Path $GameRoot 'BepInEx/core'
    $exe = Join-Path $run.Scratch 'PlayerCigaretteOffline.exe'
    $arguments = @('-nologo', '-noconfig', '-langversion:5', '-target:exe', '-nowarn:0649,0414,0169',
        '-utf8output', "-out:$exe", "-r:$framework/System.dll", "-r:$framework/System.Core.dll",
        ('-r:' + (Join-Path $core '0Harmony.dll')), ('-r:' + (Join-Path $core 'Mono.Cecil.dll'))) + $sources
    $compile = Invoke-OfflineFixtureProcess $run (Join-Path $framework 'csc.exe') $arguments 'compile'
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'Cigarette fixture compilation failed; not an accepted negative control.' }
    foreach ($dependency in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
        Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $run.Scratch
    }
    $test = Invoke-OfflineFixtureProcess $run $exe @($Mutation, $GameRoot, [IO.Path]::GetFullPath($ProductPath), $Case) 'test'
    Write-Output ($test.Text -split "`r?`n" | Where-Object { $_ -match '^(FAIL |PLAYER_CIGARETTE )' })
    if ($test.Text -notmatch 'PLAYER_CIGARETTE checks=(\d+) failures=(\d+)') { Write-Output $test.Text; throw 'Cigarette runtime summary missing.' }
    $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]
    if ($Mutation -eq 'None') {
        if ($test.ExitCode -ne 0 -or $result.failures -ne 0) { throw 'Normal cigarette runtime failed.' }
        $result.status = 'passed'
    } else {
        $target = switch ($Mutation) {
            'Original' { 'FAIL captured actual spawn source and detached smoke' }
            'NoCapture' { 'FAIL captured actual spawn source and detached smoke' }
            'MissingSmoke' { 'FAIL observer consumes both root and independent smoke' }
            'WrongResource' { 'FAIL captured actual spawn source and detached smoke' }
            'GroundKillsRoot' { 'FAIL ground stop preserves root last frame and natural tail' }
            'RawAlpha' { 'FAIL actual per-particle pose evaluated alpha size seed and life survive transport' }
            'LoseOrigin' { 'FAIL real envelope keeps source binding floor and session' }
            'InactiveEnds' { 'FAIL hiding does not end root or detached smoke identity' }
            'PoolReferenceOff' { 'FAIL reborrowed smoke cannot reattach the old source instance' }
            'MixedLaneAssembly' { 'FAIL reliable terminal survives a newer incomplete state frame' }
            'LegacyPitfall' { 'FAIL actual pitfall frame advances independent smoke' }
            'RootRejectBlocksSmoke' { 'FAIL rejected root resource still consumes independent smoke' }
            'PitfallTextureOff' { 'FAIL instanced pitfall uses its actual atlas binding instead of material zero' }
            'BulkClearOff' { 'FAIL actual batch disconnect clears retired remote views' }
        }
        if ($test.ExitCode -ne 1 -or !$test.Text.Contains($target)) { throw 'Cigarette negative control missed its runtime target.' }
        $result.status = 'negative-control-rejected'; $result.target = $target
    }
} catch {
    $failure = $_; $result.error = $_.Exception.Message
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupError = $_.Exception.Message; if (!$failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
}
if ($failure) { Write-Error $failure; exit 1 }
