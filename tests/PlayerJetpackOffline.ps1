#requires -Version 7.0
param(
    [ValidateSet('None', 'NoCapture', 'DoubleDepth', 'NoHeartbeat')]
    [string]$Mutation = 'None',
    [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-r14-jetpack-offline-'
$result = [ordered]@{ status = 'blocked'; mutation = $Mutation; nativeExecution = $false; networkExecution = $false;
    runs = $run.Runs; extracted = @(); cleanup = 'NOT_ATTEMPTED'; compileExit = $null; testExit = $null
    boundary = 'Actual JetpackItem, attachment methods and product capture/codec/receive/visual execute. Harmony hooks are invoked explicitly; transforms, scheduling, SDK, native gameplay endpoints and tile geometry are substitutes. No Unity pixels, clipping geometry or real network timing is verified.' }
$failure = $null
try {
    foreach ($assemblyName in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $PSHOME ($assemblyName + '.dll'))
    }
    function Read-Class([string]$sourceText, [string]$className) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sourceText)
        $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -eq $className
        })
        if ($classes.Count -ne 1) { throw "Expected one actual class: $className" }
        return $sourceText.Substring($classes[0].Span.Start, $classes[0].Span.Length)
    }
    function Read-Method([string]$sourceText, [string]$className, [string]$methodName) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sourceText)
        $methods = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -eq $className -and $_.Identifier.ValueText -eq $methodName
        })
        if ($methods.Count -ne 1) { throw "Expected one actual method: $className.$methodName" }
        return $sourceText.Substring($methods[0].Span.Start, $methods[0].Span.Length)
    }
    function Read-Field([string]$sourceText, [string]$className, [string]$fieldName) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sourceText)
        $fields = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -eq $className -and $_.Declaration.Variables.Identifier.ValueText -contains $fieldName
        })
        if ($fields.Count -ne 1) { throw "Expected one actual field: $className.$fieldName" }
        return $sourceText.Substring($fields[0].Span.Start, $fields[0].Span.Length)
    }
    $native = Join-Path $GameRoot 'multiplayer_mod/decompiled'
    $itemPath = Join-Path $run.Scratch 'JetpackItem.cs'
    $itemSource = Read-Class ([IO.File]::ReadAllText((Join-Path $native 'JetpackItem.cs'))) 'JetpackItem'
    $itemSource = $itemSource.Replace('value: true, "jetpack"', 'value: true, reason: "jetpack"')
    $itemSource = $itemSource.Replace('value: false, "jetpack"', 'value: false, reason: "jetpack"')
    [IO.File]::WriteAllText($itemPath, ("using UnityEngine;`n" + $itemSource))
    $result.extracted += 'JetpackItem: whole current native class'
    $playerControllerSource = [IO.File]::ReadAllText((Join-Path $native 'PlayerController.cs'))
    $playerControllerMethods = @('RegisterAttachedObject', 'DeregisterAttachedObject', 'HandleAttachedSpriteDepth') |
        ForEach-Object { Read-Method $playerControllerSource 'PlayerController' $_ }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'PlayerControllerExtracted.cs'),
        ("using System.Collections.Generic; using UnityEngine;`npublic partial class PlayerController {" + ($playerControllerMethods -join "`n") + '}'))
    $result.extracted += 'PlayerController.RegisterAttachedObject/DeregisterAttachedObject/HandleAttachedSpriteDepth'
    $baseSource = [IO.File]::ReadAllText((Join-Path $native 'tk2dBaseSprite.cs'))
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'tk2dBaseSpriteExtracted.cs'),
        ("using UnityEngine;`npublic partial class tk2dBaseSprite {" + (Read-Method $baseSource 'tk2dBaseSprite' 'UpdateZDepthAttached') + '}'))
    $result.extracted += 'tk2dBaseSprite.UpdateZDepthAttached'
    $clipSource = [IO.File]::ReadAllText((Join-Path $native 'TileSpriteClipper.cs'))
    $clipMethods = @('DoClip', 'OnDisable') | ForEach-Object { Read-Method $clipSource 'TileSpriteClipper' $_ }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'TileSpriteClipperExtracted.cs'),
        ("using UnityEngine;`npublic partial class TileSpriteClipper {" + ($clipMethods -join "`n") + '}'))
    $result.extracted += 'TileSpriteClipper.DoClip/OnDisable (tile geometry intentionally stubbed)'
    $protocolSource = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerProtocol.cs'))
    $magicField = Read-Field $protocolSource 'WireProtocol' 'Magic'
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'WireProtocolMagic.cs'),
        ('namespace EtgMultiplayer { public static class WireProtocol {' + $magicField + '} }'))
    $result.extracted += 'WireProtocol.Magic: current source field'

    $fixturePath = Join-Path $run.Scratch 'PlayerJetpackFixture.cs'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PlayerJetpackFixture.cs') -Destination $fixturePath
    $runtimePath = Join-Path $run.Scratch 'EtgMultiplayerPlayerJetpack.cs'
    $visualPath = Join-Path $run.Scratch 'PlayerJetpackVisual.cs'
    $runtimeText = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerPlayerJetpack.cs'))
    $visualText = [IO.File]::ReadAllText((Join-Path $project 'src/PlayerJetpackVisual.cs'))
    switch ($Mutation) {
        'NoCapture' { $runtimeText = $runtimeText.Replace('PlayerJetpackWire.Frame frame = CapturePlayerJetpack(owner);', 'PlayerJetpackWire.Frame frame = new PlayerJetpackWire.Frame();') }
        'DoubleDepth' { $visualText = $visualText.Replace('sprite.ignoresTiltworldDepth = true;', 'sprite.ignoresTiltworldDepth = false;') }
        'NoHeartbeat' { $runtimeText = $runtimeText.Replace('jetpackNextSample = Time.unscaledTime + (frame.Instance != 0 ? ProjectileSnapshotInterval : GameplayHeartbeatInterval);', 'jetpackNextSample = Time.unscaledTime + (frame.Instance != 0 ? ProjectileSnapshotInterval : float.PositiveInfinity);') }
    }
    [IO.File]::WriteAllText($runtimePath, $runtimeText)
    [IO.File]::WriteAllText($visualPath, $visualText)
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $exe = Join-Path $run.Scratch 'PlayerJetpackOffline.exe'
    $sources = @($fixturePath, $itemPath,
        (Join-Path $run.Scratch 'PlayerControllerExtracted.cs'),
        (Join-Path $run.Scratch 'tk2dBaseSpriteExtracted.cs'),
        (Join-Path $run.Scratch 'TileSpriteClipperExtracted.cs'),
        (Join-Path $run.Scratch 'WireProtocolMagic.cs'),
        (Join-Path $project 'src/PlayerJetpackWire.cs'),
        $runtimePath,
        $visualPath,
        (Join-Path $project 'src/EtgMultiplayerProjectileWire.cs'))
    $arguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
        '-target:exe', '-nowarn:0649,0414,0169', "-out:$exe",
        ('-r:' + (Join-Path $framework 'System.dll')), ('-r:' + (Join-Path $framework 'System.Core.dll'))) + $sources
    $compile = Invoke-OfflineFixtureProcess $run (Join-Path $framework 'csc.exe') $arguments 'compile'
    $result.compileExit = $compile.ExitCode
    if ($compile.ExitCode -ne 0) { throw 'PlayerJetpack fixture compile failed.' }
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    $result.testExit = $test.ExitCode
    if ($test.Text -notmatch 'PLAYER_JETPACK checks=(\d+) failures=(\d+)') { throw 'PlayerJetpack behavior summary missing.' }
    $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]
    if ($Mutation -eq 'None') {
        if ($test.ExitCode -ne 0 -or $result.failures -ne 0) { throw 'PlayerJetpack behavior fixture failed.' }
        $result.status = 'passed'
    } else {
        $target = switch ($Mutation) {
            'NoCapture' { 'FAIL source Sample sends one active state' }
            'DoubleDepth' { 'FAIL final body depth residual applied once' }
            'NoHeartbeat' { 'FAIL absent heartbeat restates after a dropped terminal' }
        }
        if ($test.ExitCode -ne 1 -or !$test.Text.Contains($target) -or $test.Text.Contains('ERROR ')) {
            throw 'PlayerJetpack negative control missed its intended behavior.'
        }
        $result.status = 'negative-control-rejected'
        $result.target = $target
    }
} catch {
    $failure = $_
    $result.status = if ($null -ne $result.testExit) { 'failed' } else { 'blocked' }
    $result.error = $_.Exception.Message
} finally {
    try {
        Remove-OfflineFixtureScratch $run
        $result.cleanup = 'REMOVED_SCRATCH'
    } catch {
        $result.cleanup = 'BLOCKED'
        $result.cleanupError = $_.Exception.Message
        if (-not $failure) { $failure = $_; $result.status = 'blocked' }
    }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
}
if ($failure) { Write-Error $failure; exit 1 }
