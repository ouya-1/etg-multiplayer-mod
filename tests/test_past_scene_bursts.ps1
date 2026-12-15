#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory,
    [string]$GameDirectory = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon',
    [string]$BaselineRevision)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or (Test-Path -LiteralPath $output)) { throw 'Use a fresh absolute output directory' }
$null = New-Item -ItemType Directory -Path $output
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$text = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerPastScene.cs'))
if ($BaselineRevision) {
    $text = (git -C $project show "${BaselineRevision}:src/EtgMultiplayerPastScene.cs") -join "`n"
    if ($LASTEXITCODE) { throw 'Baseline source unavailable' }
}
$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
$methods = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })
$names = @('PastSceneDeathPrefix','PastSceneSpawnPostfix','PastSceneActorEffectPostfix','PastSceneId',
    'RegisterPastSceneObject','PublishPastScene','SendPastSceneStates','HandlePastScene','ApplyPastSceneFrame')
$members = foreach ($name in $names) {
    $method = @($methods | Where-Object { $_.Identifier.ValueText -eq $name })
    if ($method.Count -ne 1) { throw "Method not unique: $name" }
    $method[0].ToFullString()
}
if ($text.Contains('CanStreamPastSceneDeath(')) {
    $members += 'private sealed class FloorDescriptor { public string scene = ""; } private FloorDescriptor currentFloorDescriptor = null;'
}
$members += @($methods | Where-Object { $_.Identifier.ValueText -in 'CanStreamPastSceneDeath','PastSceneField','ReadPastSceneRenderer','PublishPastSceneRenderer','ApplyPastSceneControl' } |
    ForEach-Object ToFullString)
$declarations = 'pastSceneRemovedScratch','pastSceneRootScans','pastSceneSendIds','PastSceneDeathFields','PastSceneFields',
    'EmptyPastComponents','pastSceneCachedFog','pastSceneClientFogAt','pastSceneLastViewAt'
$members += @($root.DescendantNodes() | Where-Object {
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -eq 'PastSceneSource') -or
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -cin $declarations }).Count -ne 0)
} | ForEach-Object ToFullString)
$pilotText = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerPilotPast.cs'))
$pilot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($pilotText).GetRoot()
$members += @($pilot.DescendantNodes() | Where-Object {
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'StampRogueBeamDamageFlag') -or
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Declaration.Variables.Identifier.ValueText -ccontains 'RogueBeamFiringTag')
} | ForEach-Object ToFullString)
$install = $methods | Where-Object { $_.Identifier.ValueText -eq 'InstallPastSceneHooks' }
$hooks = @($install.Body.Statements | Where-Object { $_.ToString().Contains('typeof(SpawnManager), "SpawnVFX"') })
if ($hooks.Count -eq 0) { throw 'Spawn hooks absent' }
$members += 'private void InstallSpawnHooks(Harmony harmony) {' + (($hooks | ForEach-Object { $_.ToFullString() }) -join "`n") + '}'
$sample = @($root.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForEachStatementSyntax] -and
    $_.Expression.ToString() -eq 'hostPastSceneSources' -and $_.Statement.ToString().Contains('StampRogueBeamDamageFlag')
})
if ($sample.Count -ne 1) { throw 'Renderer sampling loop not unique' }
$members += 'private void SampleRendererSources() { pastSceneRemovedScratch.Clear(); float now = Time.unscaledTime;' +
    $sample[0].ToFullString() + 'foreach (Renderer renderer in pastSceneRemovedScratch) hostPastSceneSources.Remove(renderer); }'
$product = Join-Path $output 'PastSceneBurstProduct.cs'
[IO.File]::WriteAllText($product, 'using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '} }', [Text.UTF8Encoding]::new($false))
$references = @('0Harmony.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll') | ForEach-Object {
    $source = Join-Path $GameDirectory "BepInEx/core/$_"
    Copy-Item -LiteralPath $source -Destination $output
    "-r:$source"
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $output 'PastSceneBurstTests.exe'
& $compiler /nologo /utf8output /codepage:65001 /langversion:5 /main:EtgMultiplayer.EtgMultiplayerPlugin "/out:$exe" @references $product `
    (Join-Path $project 'src/EtgMultiplayerPastSceneVisual.cs') (Join-Path $project 'src/EtgMultiplayerPastSceneWire.cs') `
    (Join-Path $project 'src/EtgMultiplayerSceneAssetCache.cs') `
    (Join-Path $project 'src/EtgMultiplayerProtocol.cs') (Join-Path $project 'src/EtgMultiplayerReliableStream.cs') `
    (Join-Path $PSScriptRoot 'PastSceneVisualTests.cs') (Join-Path $PSScriptRoot 'PastSceneBurstTests.cs')
if ($LASTEXITCODE) { throw 'Burst slice compilation failed' }
$testArguments = @()
if (-not $text.Contains('pastSceneClientFogAt')) { $testArguments += '--uncached-fog' }
& $exe @testArguments | Tee-Object -FilePath (Join-Path $output 'checks.txt')
exit $LASTEXITCODE
