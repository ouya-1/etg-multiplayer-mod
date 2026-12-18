#requires -Version 7.0
param([string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
function SourcePath($leaf) {
    $p = @(Get-ChildItem "$project/src" -Recurse -File -Filter $leaf)
    if ($p.Count -ne 1) { throw "Expected one $leaf" }
    $p[0].FullName
}
$build = Join-Path $project 'build'
$tempRoot = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())
if (!$OutputDirectory) { $OutputDirectory = Join-Path $tempRoot ('scene-assets-2105-' + [guid]::NewGuid().ToString('N')) }
$out = [IO.Path]::GetFullPath($OutputDirectory)
if ((!$out.StartsWith($build + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -and
    [IO.Path]::GetDirectoryName($out) -ne $tempRoot) -or (Test-Path -LiteralPath $out)) {
    throw 'Use a fresh output directory in this worktree build root or directly under the process temp directory.'
}
$null = New-Item -ItemType Directory -Path $out
$src = Join-Path $project 'src'
$extractor = Join-Path $project 'tools/extract_product_members.ps1'
$projection = Join-Path $out 'SceneAssetMembers.cs'
& $extractor -Source $src -Out $projection -Usings @('System.Reflection', 'Dungeonator', 'HutongGames.PlayMaker') -Members @{
    'EtgMultiplayerDoorLordScene.cs' = @('DoorLordScene', 'FindDoorLordDoor')
    'EtgMultiplayerBabyDragun.cs' = @('babyDragunPrefabChecks', 'IsBabyDragunPrefab')
    'EtgMultiplayerRocketSync.cs' = @('RocketFrame', 'RocketTemplateKey', 'rocketTemplates', 'ResolveRocketTemplate')
    'EtgMultiplayerPastScene.cs' = @('pastSceneTextures', 'pastSceneCollections', 'FindPastSceneCollection', 'LoadPastSceneCollection', 'ResolvePastSceneTexture')
    'EtgMultiplayerChallengeFriendlyFire.cs' = @('friendlyFireGoops', 'friendlyFireUnresolved', 'friendlyFireUnresolvedOrder', 'friendlyFireGoopScanAt', 'FindFriendlyFireGoop')
    'EtgMultiplayerReconnect.cs' = @('recoveryFlagSearchFoyer', 'recoveryFlagSearchJournal', 'recoveryFlagSearchAt', 'RecoveredCharacterFlag', 'SelectRecoveredCharacter')
    'EtgMultiplayerRatBossRooms.cs' = @('ResourcefulRatBossGuid','RatRoomCacheState','ratRoomCacheState','PendingRatMouseTrap','ResolveClientRatBossRooms','FindRatSceneController','FindHostBulletRoomCandidates','TrySpawnClientRatMouseTrap', 'RetryClientRatMouseTraps')
    'EtgMultiplayerNpcJailRecovery.cs' = @('npcJailFsmDungeon', 'npcJailFsms', 'npcJailRoots', 'npcJailFsmScratch', 'CollectNpcJailFsms',
        'IsNpcJailFsm', 'TrackNpcJailFsm', 'ClearNpcJailFsmIndex', 'npcJailScenes')
    'EtgMultiplayerGunSoulRecovery.cs' = @('GunSoulRecoveryPileSeen', 'GunSoulRecoveryPileRemoved', 'HasLiveGunSoulRecoveryPile')
}
function Extra-Type([string]$file, [string]$class, [string[]]$names) {
    $text = [IO.File]::ReadAllText((SourcePath $file))
    $node = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $class
    })
    if ($node.Count -ne 1) { throw "Expected one product class: $class" }
    if ($names.Count -eq 0) { return $node[0].ToFullString() }
    $members = foreach ($name in $names) {
        $matches = @($node[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($matches.Count -ne 1) { throw "Expected one product member: $class.$name" }
        $matches[0].ToFullString()
    }
    return "internal sealed class $class {`n$($members -join "`n")`n}"
}
$extra = Join-Path $out 'SceneAssetAuxiliary.cs'
$shader = Extra-Type 'EtgMultiplayerPastSceneVisual.cs' 'PastSceneVisual' @('pastSceneShaders', 'missingShaders', 'missingShaderOwners', 'FindLoadedShader', 'ClearShaderCache')
$pile = Extra-Type 'EtgMultiplayerGunSoulRecovery.cs' 'GunSoulRecoveryPile' @()
[IO.File]::WriteAllText($extra, "using System.Collections.Generic; using Dungeonator; using UnityEngine; namespace EtgMultiplayer { $shader`n$pile }")
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dll = Join-Path $out 'SceneAssets2105.dll'
& $compiler -nologo -codepage:65001 -utf8output -langversion:5 -optimize+ -target:library "-out:$dll" $projection $extra `
    (SourcePath 'EtgMultiplayerSceneAssetCache.cs') (SourcePath 'EtgMultiplayerFloorScenes.cs') `
    (SourcePath 'EtgMultiplayerRecoveryScenes.cs') (Join-Path $PSScriptRoot 'SceneAssets2105Tests.cs')
if ($LASTEXITCODE) { throw 'Scene asset fixture compilation failed' }
$method = [Reflection.Assembly]::LoadFile($dll).GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('RunSceneAssets2105')
$result = $method.Invoke($null, $null)
if ($result) { throw "Scene asset checks failed: $result" }
Write-Output "SCENE-ASSETS-EVIDENCE $out"
