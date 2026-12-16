#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-floor5-past-perf-cache-' + [guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh output required' }
New-Item -ItemType Directory -Path $output | Out-Null

Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Get-Members([string]$FilePath, [string]$ClassName, [string[]]$Names) {
    $text = if ([IO.Path]::GetFileName($FilePath) -eq 'EtgMultiplayerEnvironment.cs') {
        & (Join-Path $PSScriptRoot '../tools/extract_product_members.ps1') -Source (Split-Path $FilePath) -Domain Environment
    } else { [IO.File]::ReadAllText($FilePath) }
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
    'TryApplyQueuedEnvironmentTrapRequest', 'SendEnvironmentAck', 'resolvingEnvironmentTrap',
    'ClearTrapLookupCaches', 'FindHanging', 'FindTrap', 'FindCrushDoor', 'FindFlamePipe', 'FindBrazier', 'FindMineCartSwitch', 'FindAlarmMushroom'
)
$pastMembers = Get-Members (Join-Path $source 'EtgMultiplayerPastScene.cs') 'EtgMultiplayerPlugin' @(
    'PastSceneSource'
)

$slicePath = Join-Path $output 'Floor5PastPerfSlice.cs'
[IO.File]::WriteAllText($slicePath,
    "using System;`nusing System.Collections.Generic;`nusing Dungeonator;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    $envMembers + "`n" + $pastMembers + "`n} }`n",
    [Text.UTF8Encoding]::new($false))

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $output 'Floor5PastPerfCacheTests.exe'
$compileSources = @(
    $slicePath,
    (Join-Path $source 'EtgMultiplayerFloorScenes.cs'),
    (Join-Path $source 'EtgMultiplayerProjectileWire.cs'),
    (Join-Path $source 'EtgMultiplayerTrapLookupCache.cs'),
    (Join-Path $source 'EtgMultiplayerPastSceneWire.cs'),
    (Join-Path $source 'EtgMultiplayerProtocol.cs'),
    (Join-Path $source 'EtgMultiplayerReliableStream.cs'),
    (Join-Path $source 'EtgMultiplayerTransactionLedger.cs'),
    (Join-Path $PSScriptRoot 'EnvironmentTrapIndexTests.cs'),
    (Join-Path $PSScriptRoot 'Floor5PastPerfCacheTests.cs')
)

try {
    & $compiler -nologo -utf8output -codepage:65001 -langversion:5 -optimize+ -target:exe "-out:$exe" @compileSources
    if ($LASTEXITCODE -ne 0) { throw 'Floor5PastPerfCacheTests compilation failed' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Floor5PastPerfCacheTests failed (exit=$LASTEXITCODE)" }
    exit 0
}
finally {
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output -Recurse -Force }
}
