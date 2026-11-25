#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [string]$NativeSourceDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$nativeRoot = (Resolve-Path -LiteralPath $NativeSourceDirectory).Path
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-r13-cosmic-'
$failure = $null
$cleanup = 'NOT_ATTEMPTED'
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

    function Select-Member([string]$Text, [string]$Class, [string]$Name) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
        $selected = @($tree.GetRoot().DescendantNodes() | Where-Object {
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
             $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) -and
            $_.Identifier.ValueText -eq $Name -and $_.Parent.Identifier.ValueText -eq $Class
        })
        if ($selected.Count -ne 1) { throw "Member selection failed: $Class.$Name" }
        return $selected[0].ToFullString()
    }

    $playerText = [IO.File]::ReadAllText((Join-Path $nativeRoot 'PlayerController.cs'))
    $playerMembers = @('IsTemporaryEeveeForUnlock', 'LocalShaderName', 'ClearOverrideShader') | ForEach-Object {
        Select-Member $playerText 'PlayerController' $_
    }
    $portalText = [IO.File]::ReadAllText((Join-Path $nativeRoot 'ParadoxPortalController.cs'))
    $interact = Select-Member $portalText 'ParadoxPortalController' 'Interact'
    $nativePath = Join-Path $run.Scratch 'NativeCosmicSource.cs'
    [IO.File]::WriteAllText($nativePath, "using UnityEngine;`npublic partial class PlayerController {`n" +
        ($playerMembers -join "`n") + "`n}`npublic partial class ParadoxPortalController {`n" + $interact + "`n}")

    $presentation = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerPlayerPresentation.cs'))
    $metal = Select-Member $presentation 'EtgMultiplayerPlugin' 'ApplyRemoteMetalSkin'
    $metalPath = Join-Path $run.Scratch 'NativeOrderConsumer.cs'
    [IO.File]::WriteAllText($metalPath, "using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + $metal + "`n} }")

    $product = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerPlayerCosmic.cs'))
    $visual = [IO.File]::ReadAllText((Join-Path $sourceRoot 'PlayerCosmicVisual.cs'))
    $variants = [ordered]@{
        product = @{ product = $product; visual = $visual; failure = $null }
        ordinary_empty_heartbeat = @{ product = $product.Replace('if (playerCosmicLast == null && !player.IsTemporaryEeveeForUnlock) return;', '');
            visual = $visual; failure = 'never-active ordinary player neither samples resources nor publishes empty state' }
        no_capture = @{ product = $product.Replace('frame.Flags = PlayerCosmicWire.CanonicalRoot;', 'return frame;');
            visual = $visual; failure = 'final host body cosmic' }
        no_final_consumer = @{ product = $product.Replace('view.Visual.Apply(body, view.Frame, ResolvePlayerCosmicTexture(), GameOptions.SupportsStencil,',
            'view.Visual.Apply(null, view.Frame, ResolvePlayerCosmicTexture(), GameOptions.SupportsStencil,');
            visual = $visual; failure = 'final host body cosmic' }
        no_texture = @{ product = $product; visual = $visual.Replace('material.SetTexture("_EeveeTex", canonical);', 'material.SetTexture("_EeveeTex", null);');
            failure = 'host canonical prefab reference' }
        wrong_no_stencil = @{ product = $product;
            visual = $visual.Replace('!supportsStencil || frame.Shader == PlayerCosmicWire.NoStencilShader', 'false');
            failure = 'NoStencil source reaches final body' }
        stale_restore_baseline = @{ product = $product;
            visual = $visual.Replace('body = null;', '').Replace('material = null;', '').Replace('OriginalShader = AppliedShader = null;', '').Replace('originalTexture = appliedTexture = null;', '');
            failure = 'second activation restores latest standard body shader' }
        stale_metal_cache = @{ product = $product.Replace('metalSkinOriginalShader[pair.Key] = view.Visual.OriginalShader;',
            'metalSkinOriginalShader[pair.Key] = cachedShader;'); visual = $visual;
            failure = 'metal restore cache no longer owns temporary cosmic shader' }
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    foreach ($variant in $variants.GetEnumerator()) {
        if ($variant.Key -ne 'product' -and $variant.Value.product -eq $product -and $variant.Value.visual -eq $visual) {
            throw "Ineffective negative-control edit: $($variant.Key)"
        }
        $productPath = Join-Path $run.Scratch ($variant.Key + '-Product.cs')
        $visualPath = Join-Path $run.Scratch ($variant.Key + '-Visual.cs')
        $exe = Join-Path $run.Scratch ($variant.Key + '.exe')
        [IO.File]::WriteAllText($productPath, $variant.Value.product)
        [IO.File]::WriteAllText($visualPath, $variant.Value.visual)
        $arguments = @('-nologo', '-noconfig', '-langversion:5', '-utf8output', '-codepage:65001',
            '-r:System.dll', '-r:System.Core.dll', "-out:$exe", $productPath, $visualPath, $nativePath, $metalPath,
            (Join-Path $sourceRoot 'EtgMultiplayerPlayerCosmicWire.cs'), (Join-Path $PSScriptRoot 'PlayerCosmicTests.cs'))
        $compile = Invoke-OfflineFixtureProcess $run $compiler $arguments ($variant.Key + '-compile')
        if ($compile.ExitCode -ne 0) { throw $compile.Text }
        $test = Invoke-OfflineFixtureProcess $run $exe @() ($variant.Key + '-behavior')
        if ($variant.Value.failure) {
            if ($test.ExitCode -ne 1 -or $test.Text.Trim() -ne ('FAIL ' + $variant.Value.failure)) {
                throw "Negative control missed its intended behavior: $($variant.Key): $($test.Text)"
            }
        } elseif ($test.ExitCode -ne 0 -or $test.Text -notmatch '^PASS PlayerCosmic source-to-wire-to-final-body checks=\d+') {
            throw $test.Text
        }
        Write-Output ($variant.Key + ': ' + $test.Text.Trim())
    }
} catch { $failure = $_ }
finally {
    try { Remove-OfflineFixtureScratch $run; $cleanup = 'REMOVED_SCRATCH' }
    catch { $cleanup = 'BLOCKED: ' + $_.Exception.Message }
}
[ordered]@{
    sourceDirectory = $sourceRoot; sourceCommit = (& git -C (Split-Path -Parent $sourceRoot) rev-parse HEAD)
    nativeSourceDirectory = $nativeRoot; runs = $run.Runs.ToArray(); cleanup = $cleanup
    result = if ($failure) { 'FAILED' } else { 'COMPLETED' }
    failure = if ($failure) { $failure.ToString() } else { $null }
    scope = 'Actual native Interact, temporary setter, LocalShaderName, ClearOverrideShader and actual product capture/codec/uplink/receiver/final visual/metal consumer. Managed asset, transport and material boundary. No game, Unity, Wwise, Steam, deployment or WINDOW.'
    limits = 'Fixture calls the product handlers and final consumer directly; shared hook/dispatch/tick placement requires separate source review. No real ShaderCache load, tk2d/GPU material lifetime, native timing or pixel acceptance.'
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
Write-Output "PLAYER_COSMIC_CLEANUP $cleanup"
Write-Output "PLAYER_COSMIC_EVIDENCE $($run.Output)"
if ($failure) { throw $failure }
