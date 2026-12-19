#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory,
    [string]$GameDirectory = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon',
    [string]$BaselineRevision)
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}
function Resolve-EtgmRevisionPath([string]$repo, [string]$rev, [string]$fileName, [switch]$Optional) {
    $files = @(& git -C $repo ls-tree -r --name-only --end-of-options $rev -- src |
        Where-Object { [IO.Path]::GetFileName($_) -ceq $fileName })
    if ($LASTEXITCODE -ne 0) { throw "Cannot list revision: $rev" }
    if ($Optional -and !$files.Count) { return }
    if ($files.Count -ne 1) { throw "Expected one $fileName at $rev, found $($files.Count)" }
    return $files[0]
}

$ErrorActionPreference = 'Stop'
$project = (Join-Path $PSScriptRoot '../../../..')
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or (Test-Path -LiteralPath $output)) { throw 'Use a fresh absolute output directory' }
$null = New-Item -ItemType Directory -Path $output
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$text = [IO.File]::ReadAllText((Resolve-EtgmSrc $project 'EtgMultiplayerPastScene.cs'))
if ($BaselineRevision) {
    $baselinePath = Resolve-EtgmRevisionPath $project $BaselineRevision 'EtgMultiplayerPastScene.cs'
    $text = (git -C $project show ($BaselineRevision + ':' + $baselinePath)) -join "`n"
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
$members += @($methods | Where-Object { $_.Identifier.ValueText -in 'CanStreamPastSceneDeath','PastSceneField','ReadPastSceneRenderer','PublishPastSceneRenderer','ApplyPastSceneControl','OnClientSeqPastOverlayFilter','OnClientSequentialPastTransitionFrame' } |
    ForEach-Object ToFullString)
$declarations = 'pastSceneRemovedScratch','pastSceneRootScans','pastSceneSendIds','PastSceneDeathFields','PastSceneFields',
    'EmptyPastComponents','pastSceneCachedFog','pastSceneClientFogAt','pastSceneLastViewAt'
$members += @($root.DescendantNodes() | Where-Object {
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -eq 'PastSceneSource') -or
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -cin $declarations }).Count -ne 0)
} | ForEach-Object ToFullString)
$pilotText = [IO.File]::ReadAllText((Resolve-EtgmSrc $project 'EtgMultiplayerPilotPast.cs'))
$pilot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($pilotText).GetRoot()
$stampMembers = @($pilot.DescendantNodes() | Where-Object {
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'StampRogueBeamDamageFlag') -or
    ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Declaration.Variables.Identifier.ValueText -ccontains 'RogueBeamFiringTag')
} | ForEach-Object ToFullString)
if ($text.Contains('PilotPastPlay.StampRogueBeamDamageFlag(')) {
    $members += 'internal static class PilotPastPlay {' + ($stampMembers -join "`n") + '}'
} else {
    $members += $stampMembers
}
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
    (Resolve-EtgmSrc $project 'EtgMultiplayerPastSceneVisual.cs') (Resolve-EtgmSrc $project 'EtgMultiplayerPastSceneWire.cs') `
    (Resolve-EtgmSrc $project 'EtgMultiplayerSceneAssetCache.cs') `
    (Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs') (Resolve-EtgmSrc $project 'EtgMultiplayerReliableStream.cs') `
    (Join-Path $PSScriptRoot '../../../offline/Presentation/PastSceneVisualTests.cs') (Join-Path $PSScriptRoot '../../../offline/Presentation/PastSceneBurstTests.cs')
if ($LASTEXITCODE) { throw 'Burst slice compilation failed' }
$testArguments = @()
if (-not $text.Contains('pastSceneClientFogAt')) { $testArguments += '--uncached-fog' }
& $exe @testArguments | Tee-Object -FilePath (Join-Path $output 'checks.txt')
exit $LASTEXITCODE
