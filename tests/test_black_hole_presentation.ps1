#requires -Version 7.0
param(
    [ValidateSet('None', 'PrefabStrength', 'NoEnd', 'FrozenCenter', 'ForgetOnPoseFloor')][string]$Mutation = 'None',
    [string]$SourceDirectory = '',
    [Parameter(Mandatory)][string]$ResourceFile,
    [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$productSource = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path $project 'src' }
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-r16-black-hole-'
$result = [ordered]@{ status = 'blocked'; mutation = $Mutation; sourceDirectory = $productSource;
    nativeExecution = $false; networkExecution = $false; runs = $run.Runs;
    cleanup = 'NOT_ATTEMPTED'; compileExit = $null; testExit = $null;
    boundary = 'Actual complete three product sources, actual codec/ProjectileWire/Magic and Harmony-installed hooks execute in CLR. Selected native BlackHoleDoer methods are extracted from local decompiled input; Core gameplay is a counter substitute. Unity objects, materials, Pixelator registration, cameras, animator clip, clock, shared world boundary and transport endpoints are substitutes. No game/Unity/Wwise/Steam, shader pixels, real network or native timing acceptance. No WINDOW.' }
$failure = $null
try {
    $resourceProbe = Invoke-OfflineFixtureProcess $run (Get-Command python -ErrorAction Stop).Source @(
        '-B', (Join-Path $PSScriptRoot 'BlackHoleResources.py'), $ResourceFile) 'resources'
    if ($resourceProbe.ExitCode -ne 0) { Write-Output $resourceProbe.Text; throw 'Actual resource snapshot check failed.' }
    $result.resources = $resourceProbe.Text | ConvertFrom-Json
    foreach ($assembly in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $PSHOME ($assembly + '.dll'))
    }
    function Read-Node([string]$Text, [string]$Kind, [string]$Name, [string]$Parent) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
        $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.GetType().Name -eq ($Kind + 'Syntax') -and (!$Parent -or $_.Parent.Identifier.ValueText -eq $Parent) -and
            $(if ($Kind -eq 'FieldDeclaration') { $_.Declaration.Variables.Identifier.ValueText -contains $Name }
              else { $_.Identifier.ValueText -eq $Name })
        })
        if ($nodes.Count -ne 1) { throw "Expected one actual source node: $Parent.$Name" }
        return $Text.Substring($nodes[0].Span.Start, $nodes[0].Span.Length)
    }
    $nativeText = [IO.File]::ReadAllText((Join-Path $GameRoot 'multiplayer_mod/decompiled/BlackHoleDoer.cs'))
    $nativeClass = Read-Node $nativeText 'ClassDeclaration' 'BlackHoleDoer' ''
    $nativeTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($nativeClass)
    $fields = @($nativeTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Parent.Identifier.ValueText -eq 'BlackHoleDoer'
    } | ForEach-Object { $_.Modifiers.ToString() + ' ' + $_.Declaration.ToString() + ';' })
    $methods = @('Start', 'GetCenterPointInScreenUV', 'HoldPortalOpen', 'LateUpdate', 'LateUpdateIntro',
        'LateUpdateOutro', 'LateUpdateOutro_Fade', 'LateUpdateOutro_Nova', 'OnDestroy')
    $chunks = @('using System.Collections; using UnityEngine; public partial class BlackHoleDoer : SpawnObjectItem {') + $fields
    $chunks += @('BlackHoleIntroStyle', 'BlackHoleOutroStyle') | ForEach-Object { Read-Node $nativeText 'EnumDeclaration' $_ 'BlackHoleDoer' }
    $chunks += $methods | ForEach-Object { Read-Node $nativeText 'MethodDeclaration' $_ 'BlackHoleDoer' }
    $chunks += '}'
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'BlackHoleNative.cs'), ($chunks -join "`n"))
    $result.extracted = @('BlackHoleDoer native fields without inspector attributes, both enums',
        ('BlackHoleDoer.' + ($methods -join '/')), 'WireProtocol.Magic from requested product source')
    $protocolText = [IO.File]::ReadAllText((Join-Path $productSource 'EtgMultiplayerProtocol.cs'))
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'ProtocolMagic.cs'),
        ('namespace EtgMultiplayer { public static class WireProtocol {' + (Read-Node $protocolText 'FieldDeclaration' 'Magic' 'WireProtocol') + '}}'))
    function Scalar($value) { return ([double]$value).ToString('R', [Globalization.CultureInfo]::InvariantCulture) + 'f' }
    $entries = foreach ($resource in $result.resources.cases) {
        'new BlackHoleResource { Id=' + $resource.id + ',Strength=' + (Scalar $resource.strength) +
        ',TimePulse=' + (Scalar $resource.timePulse) + ',RadiusFactor=' + (Scalar $resource.radiusFactor) +
        ',IntroDuration=' + (Scalar $resource.introDuration) + ',CoreDuration=' + (Scalar $resource.coreDuration) +
        ',OutroDuration=' + (Scalar $resource.outroDuration) + '}'
    }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'BlackHoleResource.cs'),
        ('internal static class BlackHoleResources { internal static readonly BlackHoleResource[] All = {' + ($entries -join ',') + '}; }'))
    $runtime = [IO.File]::ReadAllText((Join-Path $productSource 'EtgMultiplayerBlackHolePresentation.cs'))
    $visual = [IO.File]::ReadAllText((Join-Path $productSource 'BlackHolePresentationVisual.cs'))
    $result.mutationMatches = 0
    if ($Mutation -ne 'None') {
        if ($Mutation -eq 'ForgetOnPoseFloor') { $runtime = $runtime -replace "`r`n?", "`n" }
        $target = switch ($Mutation) {
            'PrefabStrength' { 'Strength = ___m_distortMaterial.GetFloat("_Strength")' }
            'NoEnd' { 'if (frame.Ended) { Clear(); return; }' }
            'FrozenCenter' { 'foreach (BlackHoleView view in plugin.blackHoleViews.Values) view.Visual.RefreshCenter();' }
            'ForgetOnPoseFloor' { "else if (owner.floor != (IsClient ? myFloor : hostFloorCounter)`n                    || (!view.Ended && Time.unscaledTime - view.LastReceived > BlackHoleLeaseSeconds)) view.Visual.Clear();" }
        }
        $replacement = switch ($Mutation) {
            'PrefabStrength' { 'Strength = __instance.distortStrength' }
            'NoEnd' { 'if (frame.Ended) { return; }' }
            'FrozenCenter' { 'return;' }
            'ForgetOnPoseFloor' { "else if (owner.floor != (IsClient ? myFloor : hostFloorCounter)) { view.Visual.Clear(); blackHoleRetiredViews.Add(pair.Key); }`n                else if (!view.Ended && Time.unscaledTime - view.LastReceived > BlackHoleLeaseSeconds) view.Visual.Clear();" }
        }
        $result.mutationMatches = [regex]::Matches(($runtime + $visual), [regex]::Escape($target)).Count
        if ($result.mutationMatches -ne 1) { throw 'Negative control must change exactly one actual product target.' }
        $runtime = $runtime.Replace($target, $replacement)
        $visual = $visual.Replace($target, $replacement)
    }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'EtgMultiplayerBlackHolePresentation.cs'), $runtime)
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'BlackHolePresentationVisual.cs'), $visual)
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $core = Join-Path $GameRoot 'BepInEx/core'
    $exe = Join-Path $run.Scratch 'BlackHolePresentationOffline.exe'
    $sources = @((Join-Path $PSScriptRoot 'BlackHolePresentationFixture.cs'),
        (Join-Path $run.Scratch 'BlackHoleNative.cs'), (Join-Path $run.Scratch 'BlackHoleResource.cs'),
        (Join-Path $run.Scratch 'ProtocolMagic.cs'), (Join-Path $run.Scratch 'EtgMultiplayerBlackHolePresentation.cs'),
        (Join-Path $run.Scratch 'BlackHolePresentationVisual.cs'), (Join-Path $productSource 'BlackHolePresentationWire.cs'),
        (Join-Path $productSource 'EtgMultiplayerProjectileWire.cs'))
    $arguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5', '-target:exe',
        '-nowarn:0649,0414,0169', "-out:$exe", "-r:$framework/System.dll", "-r:$framework/System.Core.dll",
        ('-r:' + (Join-Path $core '0Harmony.dll'))) + $sources
    $compile = Invoke-OfflineFixtureProcess $run (Join-Path $framework 'csc.exe') $arguments 'compile'
    $result.compileExit = $compile.ExitCode
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'CLR compilation failed; not a rejected negative control.' }
    foreach ($dependency in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
        Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $run.Scratch
    }
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    $result.testExit = $test.ExitCode
    Write-Output ($test.Text -split "`r?`n" | Where-Object { $_ -match '^(FAIL |ERROR |BLACK_HOLE |CASE )' })
    if ($test.Text -notmatch 'BLACK_HOLE checks=(\d+) failures=(\d+)') { Write-Output $test.Text; throw 'Behavior summary missing.' }
    $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]
    if ($Mutation -eq 'None') {
        if ($test.ExitCode -ne 0 -or $result.failures -ne 0) { throw 'Black hole CLR behavior failed.' }
        $result.status = 'passed'
    } else {
        $expectedFailure = switch ($Mutation) {
            'PrefabStrength' { 'FAIL native fade current material reaches receiver 169' }
            'NoEnd' { 'FAIL received End immediately removes registered pass' }
            'FrozenCenter' { 'FAIL local camera UV recomputes every render without packets' }
            'ForgetOnPoseFloor' { 'FAIL lagging peer-floor update preserves End tombstone' }
        }
        if ($test.ExitCode -ne 1 -or !$test.Text.Contains($expectedFailure) -or $test.Text.Contains('ERROR ')) {
            throw 'Negative control failed to reach its specific behavior assertion.'
        }
        $result.status = 'negative-control-rejected'; $result.target = $expectedFailure
    }
} catch {
    $failure = $_; $result.error = $_.Exception.Message
    $result.status = if ($null -ne $result.testExit) { 'failed' } else { 'blocked' }
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'REMOVED_SCRATCH' }
    catch {
        $result.cleanup = 'BLOCKED'; $result.cleanupError = $_.Exception.Message
        if (!$failure) { $failure = $_; $result.status = 'blocked' }
    }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
}
if ($failure) { Write-Error $failure; exit 1 }
