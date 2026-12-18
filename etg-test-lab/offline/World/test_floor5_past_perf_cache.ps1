#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'),
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-floor5-past-perf-cache-' + [guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
. (Join-Path $PSScriptRoot 'test_v8_c1_environment_attribution.ps1')
function Get-Members([string]$FilePath, [string]$ClassName, [string[]]$Names) {
    $text = if ([IO.Path]::GetFileName($FilePath) -eq 'EtgMultiplayerEnvironment.cs') {
        & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Split-Path $FilePath) -Domain Environment
    } else { [IO.File]::ReadAllText((Get-C1Source $source ([IO.Path]::GetFileName($FilePath)))) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $cls = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $ClassName
    })
    if ($cls.Count -ne 1) { throw "Class not unique: $ClassName in $FilePath" }
    $out = [Collections.Generic.List[string]]::new()
    foreach ($name in $Names) {
        $matches = @($cls[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($matches.Count -ne 1) { throw "Member not unique: $name in $FilePath" }
        $out.Add($matches[0].ToFullString())
    }
    return $out -join "`n"
}

$envMembers = Get-Members (Join-Path $source 'EtgMultiplayerEnvironment.cs') 'EtgMultiplayerPlugin' @(
    'IsRoomOrAdjacent',
    'FloorTrapTargets', 'TrapIndexRefreshSeconds', 'trapIndexDungeon', 'trapIndexScenes', 'trapIndexRefreshAt', 'trapIndexRoots', 'trapIndexScratch',
    'cachedHangingTraps', 'cachedBasicTraps', 'cachedCrushDoors', 'cachedFlamePipes', 'cachedBraziers',
    'cachedMineCartSwitches', 'cachedAlarmMushrooms', 'RebuildTrapLookupCaches', 'FindFloorTrap', 'ApplyEnvironmentTrapRequest',
    'FloorTrapStartedPostfix', 'IndexFloorTrap', 'IsFloorTrapIdIndexed',
    'TryApplyQueuedEnvironmentTrapRequest', 'SendEnvironmentAck',
    'ClearTrapLookupCaches', 'FindHanging', 'FindTrap', 'FindCrushDoor', 'FindFlamePipe', 'FindBrazier', 'FindMineCartSwitch', 'FindAlarmMushroom'
)
$pastMembers = Get-Members (Join-Path $source 'EtgMultiplayerPastScene.cs') 'EtgMultiplayerPlugin' @(
    'PastSceneSource'
)

$state = [IO.File]::ReadAllText((Get-C1Source $source 'EtgMultiplayerEnvironmentState.cs'))
$slot = [regex]::Matches($state, '(?m)^\s*internal EtgMultiplayerPlugin\.(PendingEnvironmentRequest resolvingEnvironmentTrap;)')
if ($slot.Count -ne 1) { throw 'Expected one EnvironmentState trap request slot' }
$slice = @"
using System; using System.Collections.Generic; using Dungeonator; using UnityEngine;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
    private EtgMultiplayerPlugin environmentState { get { return this; } }
    private $($slot[0].Groups[1].Value)
    $envMembers
    $pastMembers
} }
"@
$texts = @($slice)
foreach ($name in 'FloorScenes','ProjectileWire','TrapLookupCache','PastSceneWire','Protocol','ReliableStream','TransactionLedger','EnvironmentAttributionCore') {
    $texts += [IO.File]::ReadAllText((Get-C1Source $source "EtgMultiplayer$name.cs"))
}
foreach ($name in 'EnvironmentTrapIndexTests.cs','Floor5PastPerfCacheTests.cs') {
    $texts += [IO.File]::ReadAllText((Join-Path $PSScriptRoot $name))
}
$fixture = (New-C1Assembly $texts).GetType('EtgMultiplayer.EtgMultiplayerPlugin')
if ($fixture.GetMethod('Main').Invoke($null,$null)) { throw 'Floor5PastPerfCacheTests failed' }
