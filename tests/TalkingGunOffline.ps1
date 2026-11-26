#requires -Version 7.0
param(
    [ValidateSet('None', 'NoCapture', 'NoClear', 'RestartBox', 'RestartOnWait')][string]$Mutation = 'None',
    [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [Parameter(Mandatory)][string]$ResourceEvidence,
    [string]$SourceDirectory = '',
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$productSource = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path $project 'src' }
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-r15-talking-gun-'
$result = [ordered]@{ status = 'blocked'; mutation = $Mutation; nativeExecution = $false; networkExecution = $false;
    runs = $run.Runs; cleanup = 'NOT_ATTEMPTED'; compileExit = $null; testExit = $null }
$failure = $null
try {
    foreach ($assembly in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $PSHOME ($assembly + '.dll'))
    }
    function Read-Node([string]$Text, [string]$Kind, [string]$Name, [string]$Parent = '') {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
        $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.GetType().Name -eq ($Kind + 'Syntax') -and
            $(if ($Kind -eq 'FieldDeclaration') { $_.Declaration.Variables.Identifier.ValueText -contains $Name } else { $_.Identifier.ValueText -eq $Name }) -and
            (!$Parent -or $_.Parent.Identifier.ValueText -eq $Parent)
        })
        if ($nodes.Count -ne 1) { throw "Expected one actual source node: $Parent.$Name" }
        return $Text.Substring($nodes[0].Span.Start, $nodes[0].Span.Length)
    }
    $native = Join-Path $GameRoot 'multiplayer_mod/decompiled'
    $talkingSource = Read-Node ([IO.File]::ReadAllText((Join-Path $native 'TalkingGunModifier.cs'))) 'ClassDeclaration' 'TalkingGunModifier'
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'TalkingGunModifier.cs'),
        ('using System; using System.Collections; using System.Collections.Generic; using Dungeonator; using UnityEngine;' + $talkingSource))
    $boxSource = [IO.File]::ReadAllText((Join-Path $native 'TextBoxManager.cs'))
    $methods = @('ShowTextBox', 'ShowBoxInternal', 'HasTextBox', 'ClearTextBoxImmediate', 'ClearTextBox',
        'HandleLifespan', 'TextBoxLifespanCR', 'HandleScaleUp', 'HandleScaleDown')
    $boxChunks = @((Read-Node $boxSource 'EnumDeclaration' 'BoxSlideOrientation' 'TextBoxManager'))
    $boxChunks += @('extantTextPointList', 'extantTextBoxMap', 'BOX_PADDING') |
        ForEach-Object { Read-Node $boxSource 'FieldDeclaration' $_ 'TextBoxManager' }
    $boxChunks += $methods | ForEach-Object { Read-Node $boxSource 'MethodDeclaration' $_ 'TextBoxManager' }
    $boxExtract = ($boxChunks -join "`n").Replace('showContinueText: true, UseAlienLanguage, prefabName == "ThoughtBubble"',
        'true, UseAlienLanguage, prefabName == "ThoughtBubble"')
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'TextBoxExtracted.cs'),
        ('using System.Collections; using System.Collections.Generic; using UnityEngine; public partial class TextBoxManager : MonoBehaviour {' + $boxExtract + '}'))
    $protocolText = [IO.File]::ReadAllText((Join-Path $productSource 'EtgMultiplayerProtocol.cs'))
    $protocolChunks = @('Magic', 'EnvelopeSize', 'DatagramBudget', 'MaxInnerPayload') |
        ForEach-Object { Read-Node $protocolText 'FieldDeclaration' $_ 'WireProtocol' }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'ProtocolFields.cs'),
        ('namespace EtgMultiplayer { public static class WireProtocol {' + ($protocolChunks -join "`n") + '} }'))
    $resource = Get-Content -LiteralPath $ResourceEvidence -Raw | ConvertFrom-Json
    if (!$resource.checks.actual338 -or !$resource.checks.actualTalkingPoint -or !$resource.mask.talk) {
        throw 'Actual 338 TalkingGunModifier resource evidence is required.'
    }
    $config = @($resource.mask.talk.roomsToRankUp, $resource.mask.talk.ChanceToGainFriendship,
        $resource.mask.point.m_LocalPosition.x, $resource.mask.point.m_LocalPosition.y, $resource.mask.point.m_LocalPosition.z) |
        ForEach-Object { ([double]$_).ToString('R', [Globalization.CultureInfo]::InvariantCulture) }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'TalkingGunResource.cs'),
        ("public static class TalkingGunResource { public const int Rooms = $($config[0]); public const float Chance = $($config[1])f; public static readonly UnityEngine.Vector3 Point = new UnityEngine.Vector3($($config[2])f,$($config[3])f,$($config[4])f); }"))
    $result.resource = [ordered]@{ input = [IO.Path]::GetFullPath($ResourceEvidence); gunId = 338;
        roomsToRankUp = $resource.mask.talk.roomsToRankUp; chance = $resource.mask.talk.ChanceToGainFriendship;
        point = $resource.mask.point.m_LocalPosition; rotation = $resource.mask.point.m_LocalRotation }
    $runtime = [IO.File]::ReadAllText((Join-Path $productSource 'EtgMultiplayerTalkingGun.cs'))
    $visual = [IO.File]::ReadAllText((Join-Path $productSource 'TalkingGunVisual.cs'))
    switch ($Mutation) {
        'NoCapture' { $runtime = $runtime.Replace('plugin.talkingGunSources[gun] = new TalkingGunSource', 'TalkingGunSource ignored = new TalkingGunSource') }
        'NoClear' {
            $visual = $visual.Replace('TextBoxManager.ClearTextBoxImmediate(Point);', '').Replace('Object.Destroy(Point.gameObject);', '')
        }
        'RestartBox' { $visual = $visual.Replace("if (created)`n                TextBoxManager.ShowTextBox", "if (true)`n                TextBoxManager.ShowTextBox").Replace("if (created)`r`n                TextBoxManager.ShowTextBox", "if (true)`r`n                TextBoxManager.ShowTextBox") }
        'RestartOnWait' { $visual = $visual.Replace('if (!ready && Point == null) return;', 'if (!ready) { Clear(); return; }') }
    }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'EtgMultiplayerTalkingGun.cs'), $runtime)
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'TalkingGunVisual.cs'), $visual)
    $result.extracted = @('TalkingGunModifier whole current class', ('TextBoxManager.' + ($methods -join '/')),
        'TextBoxManager native registries and orientation enum', 'WireProtocol actual size and magic fields')
    $result.boundary = 'Actual Harmony hooks and native TalkingGunModifier/ShowBoxInternal/HasTextBox/lifespan/clear/scale methods execute with complete product capture, codec, receive, uplink and visual sources in CLR. Unity transforms, coroutine clock, text mesh rendering/reveal, localization strings, final descriptor helper and transport endpoints are modeled. No Unity, Wwise, Steam, pixels, real networking or integration acceptance. No WINDOW.'
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $core = Join-Path $GameRoot 'BepInEx/core'
    $exe = Join-Path $run.Scratch 'TalkingGunOffline.exe'
    $sources = @((Join-Path $PSScriptRoot 'TalkingGunFixture.cs'),
        (Join-Path $run.Scratch 'TalkingGunModifier.cs'), (Join-Path $run.Scratch 'TextBoxExtracted.cs'),
        (Join-Path $run.Scratch 'ProtocolFields.cs'), (Join-Path $run.Scratch 'TalkingGunResource.cs'),
        (Join-Path $run.Scratch 'EtgMultiplayerTalkingGun.cs'), (Join-Path $run.Scratch 'TalkingGunVisual.cs'),
        (Join-Path $productSource 'TalkingGunWire.cs'), (Join-Path $productSource 'EtgMultiplayerProjectileWire.cs'))
    $arguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5', '-target:exe',
        '-nowarn:0649,0414,0169', "-out:$exe", "-r:$framework/System.dll", "-r:$framework/System.Core.dll",
        ('-r:' + (Join-Path $core '0Harmony.dll'))) + $sources
    $compile = Invoke-OfflineFixtureProcess $run (Join-Path $framework 'csc.exe') $arguments 'compile'
    $result.compileExit = $compile.ExitCode
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'TalkingGun CLR compilation failed; not a negative control.' }
    foreach ($dependency in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
        Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $run.Scratch
    }
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    $result.testExit = $test.ExitCode
    Write-Output ($test.Text -split "`r?`n" | Where-Object { $_ -match '^(FAIL |ERROR |TALKING_GUN )' })
    if ($test.Text -notmatch 'TALKING_GUN checks=(\d+) failures=(\d+)') { Write-Output $test.Text; throw 'TalkingGun behavior summary missing.' }
    $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]
    if ($Mutation -eq 'None') {
        if ($test.ExitCode -ne 0 -or $result.failures -ne 0) { throw 'TalkingGun CLR behavior failed.' }
        $result.status = 'passed'
    } else {
        $target = switch ($Mutation) {
            'NoCapture' { 'FAIL real native selected text reaches capture' }
            'NoClear' { 'FAIL native OnDisable also retires remote point and box' }
            'RestartBox' { 'FAIL same text instance never rebuilds box' }
            'RestartOnWait' { 'FAIL existing dialogue survives same gun descriptor wait without restarting' }
        }
        if ($test.ExitCode -ne 1 -or !$test.Text.Contains($target) -or $test.Text.Contains('ERROR ')) {
            throw 'TalkingGun negative control missed its intended behavior.'
        }
        $result.status = 'negative-control-rejected'; $result.target = $target
    }
} catch {
    $failure = $_; $result.error = $_.Exception.Message
    $result.status = if ($null -ne $result.testExit) { 'failed' } else { 'blocked' }
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'REMOVED_SCRATCH' }
    catch { $result.cleanup = 'BLOCKED'; $result.cleanupError = $_.Exception.Message; if (!$failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
}
if ($failure) { Write-Error $failure; exit 1 }
