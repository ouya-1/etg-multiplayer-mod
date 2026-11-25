#requires -Version 7.0
param(
    [ValidateSet('None', 'NoCapture', 'GuessFront', 'DoubleDepth', 'IgnoreVisible', 'KeepAbsent', 'NoRetire', 'WrongBinding', 'WrongPose', 'StaleAnchor', 'NeverActiveFlood', 'DelayTerminal', 'NoRestatement')]
    [string]$Mutation = 'None',
    [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-r13-banner-'
$result = [ordered]@{ status = 'blocked'; mutation = $Mutation; nativeExecution = $false; runs = $run.Runs }
$failure = $null
try {
    foreach ($assemblyName in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $PSHOME ($assemblyName + '.dll'))
    }
    function Read-Method([string]$SourceText, [string]$Class, [string]$Name) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($SourceText)
        $methods = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -eq $Class -and $_.Identifier.ValueText -eq $Name
        })
        if ($methods.Count -ne 1) { throw "Expected one actual source method: $Class.$Name" }
        return $SourceText.Substring($methods[0].Span.Start, $methods[0].Span.Length)
    }
    $native = Join-Path (Join-Path $GameRoot 'multiplayer_mod') 'decompiled'
    $nativeItem = Join-Path $native 'BattleStandardItem.cs'
    Copy-Item -LiteralPath $nativeItem -Destination (Join-Path $run.Scratch 'BattleStandardItem.cs')
    $extracts = @(
        @{ File = 'PlayerController.cs'; Class = 'PlayerController'; Methods = @('RegisterAttachedObject', 'DeregisterAttachedObject', 'HandleAttachedSpriteDepth', 'IsBackfacing') },
        @{ File = 'tk2dSpriteAttachPoint.cs'; Class = 'tk2dSpriteAttachPoint'; Methods = @('UpdateAttachPointTransform') },
        @{ File = 'tk2dBaseSprite.cs'; Class = 'tk2dBaseSprite'; Methods = @('UpdateZDepthAttached') }
    )
    $extracted = [Collections.Generic.List[string]]::new()
    $chunks = [Collections.Generic.List[string]]::new()
    foreach ($entry in $extracts) {
        $sourceText = [IO.File]::ReadAllText((Join-Path $native $entry.File))
        $methods = foreach ($method in $entry.Methods) {
            $extracted.Add($entry.Class + '.' + $method)
            Read-Method $sourceText $entry.Class $method
        }
        $chunks.Add('public partial class ' + $entry.Class + ' {' + ($methods -join "`n") + '}')
    }
    $nativePath = Join-Path $run.Scratch 'BattleStandardExtracted.cs'
    [IO.File]::WriteAllText($nativePath, ('using System; using UnityEngine;' + ($chunks -join "`n")))
    $runtime = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerPlayerBattleStandard.cs'))
    $visual = [IO.File]::ReadAllText((Join-Path $project 'src/PlayerBattleStandardVisual.cs'))
    switch ($Mutation) {
        'NoCapture' { $runtime = $runtime.Replace('PlayerBattleStandardWire.Frame frame = CapturePlayerBattleStandard(__instance);', 'PlayerBattleStandardWire.Frame frame = new PlayerBattleStandardWire.Frame();') }
        'GuessFront' { $runtime = $runtime.Replace('Sprite = (ushort)sprite.spriteId,', 'Sprite = PlayerBattleStandardWire.FrontSprite,') }
        'DoubleDepth' { $visual = $visual.Replace('Sprite.ignoresTiltworldDepth = true;', 'Sprite.ignoresTiltworldDepth = false;') }
        'IgnoreVisible' { $visual = $visual.Replace('Sprite.renderer.enabled = (frame.Flags & PlayerBattleStandardWire.Visible) != 0 && finalBody.renderer.enabled;', 'Sprite.renderer.enabled = true;') }
        'KeepAbsent' {
            $runtime = $runtime.Replace('if ((frame.Flags & PlayerBattleStandardWire.Present) == 0) view.Visual.Clear();', '')
        }
        'NoRetire' { $runtime = $runtime.Replace('if (view != null) view.Visual.Clear();', '') }
        'WrongBinding' { $runtime = $runtime.Replace('connection.originBinding);', '999u);') }
        'WrongPose' { $runtime = $runtime.Replace('parent.InverseTransformPoint(sprite.transform.position)', 'owner.sprite.transform.InverseTransformPoint(sprite.transform.position)') }
        'StaleAnchor' {
            $visual = $visual.Replace('bool attached = (frame.Flags & PlayerBattleStandardWire.Attached) != 0;', 'if (Sprite != null) return; bool attached = (frame.Flags & PlayerBattleStandardWire.Attached) != 0;')
        }
        'NeverActiveFlood' { $runtime = $runtime.Replace('if (!present && !plugin.battleStandardSent) return;', '') }
        'DelayTerminal' { $runtime = $runtime.Replace('if (present == plugin.battleStandardWasPresent && Time.unscaledTime < plugin.battleStandardNextSample)', 'if (Time.unscaledTime < plugin.battleStandardNextSample)') }
        'NoRestatement' { $runtime = $runtime.Replace('if (!present && !plugin.battleStandardSent) return;', 'if (!present && (!plugin.battleStandardSent || !plugin.battleStandardWasPresent)) return;') }
    }
    $runtimePath = Join-Path $run.Scratch 'EtgMultiplayerPlayerBattleStandard.cs'
    $visualPath = Join-Path $run.Scratch 'PlayerBattleStandardVisual.cs'
    [IO.File]::WriteAllText($runtimePath, $runtime)
    [IO.File]::WriteAllText($visualPath, $visual)
    $sources = @((Join-Path $PSScriptRoot 'PlayerBattleStandardFixture.cs'), $runtimePath, $visualPath, $nativePath,
        (Join-Path $run.Scratch 'BattleStandardItem.cs')) + @(
        'PlayerBattleStandardWire.cs', 'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs'
    ) | ForEach-Object { if ([IO.Path]::IsPathRooted($_)) { $_ } else { Join-Path (Join-Path $project 'src') $_ } }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $core = Join-Path $GameRoot 'BepInEx/core'
    $exe = Join-Path $run.Scratch 'PlayerBattleStandardOffline.exe'
    $arguments = @('-nologo', '-noconfig', '-langversion:5', '-target:exe', '-nowarn:0649,0414,0169', '-utf8output',
        "-out:$exe", "-r:$framework/System.dll", "-r:$framework/System.Core.dll",
        ('-r:' + (Join-Path $core '0Harmony.dll')), ('-r:' + (Join-Path $core 'Mono.Cecil.dll'))) + $sources
    $compile = Invoke-OfflineFixtureProcess $run (Join-Path $framework 'csc.exe') $arguments 'compile'
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'BattleStandard fixture compile failed; not an accepted negative control.' }
    foreach ($dependency in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
        Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $run.Scratch
    }
    $test = Invoke-OfflineFixtureProcess $run $exe @($Mutation, $GameRoot) 'test'
    Write-Output ($test.Text -split "`r?`n" | Where-Object { $_ -match '^(FAIL |ERROR |PLAYER_BATTLE_STANDARD )' })
    if ($test.Text -notmatch 'PLAYER_BATTLE_STANDARD checks=(\d+) failures=(\d+)') { Write-Output $test.Text; throw 'Behavior summary missing.' }
    $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]
    $result.extracted = @('BattleStandardItem: whole current native source') + @($extracted)
    $result.boundary = 'Actual native item and six extracted methods execute only in CLR transform/rendering/PassiveItem models. Harmony patches modeled LateUpdate; native signature is checked with Cecil. Shipping source, wire and consumer run verbatim. Shared dispatch/policy/floor hooks require mainline integration.'
    if ($Mutation -eq 'None') {
        if ($test.ExitCode -ne 0 -or $result.failures -ne 0) { throw 'BattleStandard behavior suite failed.' }
        $result.status = 'passed'
    } else {
        $target = switch ($Mutation) {
            'NoCapture' { 'FAIL pickup exists' }
            'GuessFront' { 'FAIL actual front back sprite and flip reach consumer' }
            'DoubleDepth' { 'FAIL consumer does not recompute native depth' }
            'IgnoreVisible' { 'FAIL fall hides without ending actual instance' }
            'KeepAbsent' { 'FAIL periodic absent state converges after a dropped terminal sample' }
            'NoRetire' { 'FAIL ghost retirement clears slot visual and snapshot' }
            'WrongBinding' { 'FAIL relay preserves original owner binding' }
            'WrongPose' { 'FAIL actual final body pose and native depth are consumed once' }
            'StaleAnchor' { 'FAIL current body frame moves jetpack before a new flag packet' }
            'NeverActiveFlood' { 'FAIL absent source does not flood state channel' }
            'DelayTerminal' { 'FAIL terminal sends before the next normal sample' }
            'NoRestatement' { 'FAIL periodic absent state converges after a dropped terminal sample' }
        }
        if ($test.ExitCode -ne 1 -or !$test.Text.Contains($target) -or $test.Text.Contains('ERROR ')) { throw 'Negative control missed its intended behavior.' }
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
