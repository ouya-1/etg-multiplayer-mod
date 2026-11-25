param(
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $project ('build\boss-camera-past-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$run = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $run) { throw "OutputDirectory must be a fresh path: $run" }
[void](New-Item -ItemType Directory -Path $run)

Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Extract-Methods([string]$filePath, [string[]]$names) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($filePath)).GetRoot()
    $out = [Collections.Generic.List[string]]::new()
    foreach ($name in $names) {
        $matches = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
        })
        if ($matches.Count -ne 1) { throw "Expected unique method '$name' in $filePath (found $($matches.Count))" }
        $out.Add($matches[0].ToFullString())
    }
    return ($out -join "`r`n")
}

$src = Join-Path $project 'src'
$pastText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerPastScene.cs'))
$bossesText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerBosses.cs'))
$assemblyText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerBossAssembly.cs'))
$replicaText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerEnemyReplicaLifecycle.cs'))
$protocolText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerProtocol.cs'))

# Source-level hook & protocol contract checks
$checks = 0
$failures = 0
function Assert-Source([bool]$cond, [string]$desc) {
    $script:checks++
    if (-not $cond) { $script:failures++; Write-Output "FAIL $desc" }
}
Assert-Source $pastText.Contains('PastSceneBulletRoomBClearedPostfix') 'PastScene hooks HandleRoomBCleared'
Assert-Source $pastText.Contains('PastSceneBulletGunonPitfallPrefix') 'PastScene hooks PitfallIntoGunonRoom'
Assert-Source $bossesText.Contains('BossPacketFlagHostLockToRoom = 2') 'Bosses defines LockToRoom flag bit1'
Assert-Source $bossesText.Contains('BossPacketFlagHostPitTilesBlocked = 4') 'Bosses defines PitTilesBlocked flag bit2'
Assert-Source $assemblyText.Contains('ClientDraGunRoomUpdatePrefix') 'BossAssembly hooks DraGunRoomPlaceable.Update'
Assert-Source $replicaText.Contains('HostDragunPitTilesPostfix') 'ReplicaLifecycle hooks DraGunController.BlockPitTiles postfix'
Assert-Source ($protocolText -match 'CompatibilityRevision = 351;') 'CompatibilityRevision bumped to 351'

$pastMethods = Extract-Methods (Join-Path $src 'EtgMultiplayerPastScene.cs') @(
    'PastSceneBulletRoomBClearedPostfix', 'PastSceneBulletGunonPitfallPrefix',
    'PublishPastScene', 'PublishPastSceneView', 'PublishPastScenePlayer',
    'ApplyPastSceneView', 'ApplyPastSceneFrame'
)
$bossMethods = Extract-Methods (Join-Path $src 'EtgMultiplayerBosses.cs') @(
    'HasActiveBossFrameInRoom', 'TickBossCombatViewLease', 'ReleaseBossCombatViewLease', 'ApplyBossRoomPitTiles'
)
$replicaMethods = Extract-Methods (Join-Path $src 'EtgMultiplayerEnemyReplicaLifecycle.cs') @('HostDragunPitTilesPostfix')
$assemblyMethods = Extract-Methods (Join-Path $src 'EtgMultiplayerBossAssembly.cs') @('ClientDraGunRoomUpdatePrefix')

$extractedPath = Join-Path $run 'ExtractedMethods.cs'
$extractedBody = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
$pastMethods
$bossMethods
$replicaMethods
$assemblyMethods
    }
}
"@
[IO.File]::WriteAllText($extractedPath, $extractedBody, [Text.UTF8Encoding]::new($false))

$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$exe = Join-Path $run 'BossCombatCameraAndPastTests.exe'

try {
    & $compiler -nologo -noconfig -codepage:65001 -langversion:5 "-out:$exe" `
        "-r:$framework\System.dll" "-r:$framework\System.Core.dll" `
        (Join-Path $src 'EtgMultiplayerProtocol.cs') `
        (Join-Path $src 'EtgMultiplayerReliableStream.cs') `
        (Join-Path $src 'EtgMultiplayerPastSceneWire.cs') `
        $extractedPath `
        (Join-Path $PSScriptRoot 'BossCombatCameraAndPastTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $run" }
    $out = @(& $exe)
    if ($LASTEXITCODE -ne 0) { throw "Tests failed ($LASTEXITCODE): $($out -join '; ')" }
    Write-Output ($out -join "`n")
    Write-Output "SOURCE_CONTRACTS checks=$checks failures=$failures"
    if ($failures -ne 0) { throw "Source contract checks failed: $failures" }
} finally {
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue }
}
exit 0
