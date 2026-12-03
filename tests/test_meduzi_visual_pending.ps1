#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$BaselineRevision
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or (Test-Path -LiteralPath $output)) {
    throw 'OUTPUT_MUST_BE_FRESH_ABSOLUTE'
}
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
$visual = Product 'EtgMultiplayerMeduziVisuals.cs'
$members = Members $visual 'EtgMultiplayerPlugin' @(
    'MedGunHand','MedTransparency','MedOutline','MedShadow','MedCrawl','MedCrawlSprite',
    'meduziVisualSequences','meduziGunApplied','meduziLastCapturedFlags','meduziProbeLogged',
    'meduziNormalMaterials','meduziTransparentApplied','MeduziPendingVisual','meduziPendingVisuals',
    'meduziPendingExpired','meduziVisualFrames','meduziShadowFrames','meduziBodyTraceAt',
    'MeduziPendingEvent','meduziPendingEvents','meduziEventSeen','ClientMeduziStoneWave','clientMeduziStoneWaves',
    'HandleMeduziVisual','TryApplyMeduziVisual','TickMeduziVisuals','ApplyMeduziVisual',
    'ApplyMeduziTransparency','EnsureMeduziShooterVisual','idForLog','actorForTrace','ClearMeduziVisuals')
$members += Members (Product 'EtgMultiplayerMeduziMuzzle.cs') 'EtgMultiplayerPlugin' @('MeduziMuzzleGuid')
$members += Members (Product 'EtgMultiplayerSpecialBosses.cs') 'EtgMultiplayerPlugin' @('TickClientMeduziStoneWaves','ShouldMeduziStoneWaveHit')
$members += Members (Product 'EtgMultiplayerMeduziCorpse.cs') 'EtgMultiplayerPlugin' @(
    'meduziCorpseOwners','meduziCorpseOutbound','meduziCorpseTerminals','ClearMeduziCorpses')
$members += Members (Product 'EtgMultiplayerMeduziBodyAnimation.cs') 'EtgMultiplayerPlugin' @(
    'MeduziBodyCommand','meduziPendingBody','MeduziPendingBodyMax','MeduziPendingBodyOwners','MeduziPendingBodyLifetime','HandleMeduziBodyAnimation')
$generated = 'using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '} }'
$generated += 'namespace EtgMultiplayer { public static class BossChildrenWire {' + ((Members (Product 'EtgMultiplayerBossChildrenWire.cs') 'BossChildrenWire' @('IsNewer')) -join "`n") + '} }'
$paths = @()
foreach ($entry in @(
    @{ name='ProductMembers.cs'; text=$generated },
    @{ name='MeduziWire.cs'; text=(Product 'EtgMultiplayerMeduziPresentationWire.cs') }
)) {
    $path = Join-Path $output $entry.name
    [IO.File]::WriteAllText($path, $entry.text, [Text.UTF8Encoding]::new($false))
    $paths += $path
}
$paths += Join-Path $PSScriptRoot 'MeduziVisualPendingTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $output 'MeduziVisualPendingTests.exe'
$compile = @(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$executable" @paths 2>&1)
$compileExit = $LASTEXITCODE
$compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
if ($compileExit) { $compile; throw 'MEDUZI_VISUAL_COMPILE_FAILED' }
$log = @(& $executable 2>&1)
$runExit = $LASTEXITCODE
$log | Set-Content -LiteralPath (Join-Path $output 'result.log') -Encoding utf8
$log
[ordered]@{ baseline=$BaselineRevision; compileExit=$compileExit; runExit=$runExit; gameRun=$false; scope='Actual Meduzi state receiver, pending replay, visual application and wire; Unity objects and actor binding are boundary doubles' } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
exit $runExit
