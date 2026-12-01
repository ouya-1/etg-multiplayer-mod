#requires -Version 7.0
param([string]$OutputDirectory = '', [string]$GameDirectory = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $project ('build/scene-20261201-' + [guid]::NewGuid().ToString('N')) }
$output = [IO.Path]::GetFullPath($OutputDirectory)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build'))
if (-not $output.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be below candidate build directory' }
if (Test-Path -LiteralPath $output) { throw 'Fresh output required' }
[void](New-Item -ItemType Directory -Path $output)
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Read-Members([string]$file, [string[]]$names) {
    $text = [IO.File]::ReadAllText((Join-Path $project "src/$file"))
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $type = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })[0]
    foreach ($name in $names) {
        $members = @($type.Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($members.Count -eq 0) { throw "Missing product member $name" }
        $members | ForEach-Object { $_.ToFullString() }
    }
}
$members = @(
    Read-Members 'EtgMultiplayerPastScene.cs' @('PastSceneSource','PastSceneSend','PublishPastSceneSample','PublishPastScene','SendPastSceneStates','pastSceneSampleStates','pastSceneControls','pastSceneLatestStates','pastSceneSends','pastSceneSequence','pastSceneSent','pastBodyPackets','pastSceneDiscoverAt','pastSceneDiscoverStage','pastSceneViewFlags','pastSceneArk')
    Read-Members 'EtgMultiplayerEnvironment.cs' @('EnvironmentObjectStarted','EnvironmentIndexRebuild','EnvironmentScanAllowed','CollectEnvironmentSceneObjects','minorList','majorList','breakableList','tableList','environmentSceneObjects','environmentKindWarm','environmentKindNextRebuildAt','EnvironmentScansPerFrame','environmentScansThisFrame','environmentScanBudgetHits','environmentIndexRebuilds','environmentIndexScans','environmentMaintenanceStage','environmentSnapshotTimer')
    Read-Members 'EtgMultiplayerShadowPlayer.cs' @('SyncShadowBodyPosition')
    Read-Members 'EtgMultiplayerTreadnaughtPresentation.cs' @('TreadnaughtIterator','CaptureTreadnaughtFlyer')
)
$pastTick = (Read-Members 'EtgMultiplayerPastScene.cs' @('TickPastScene')) -join "`n"
$pastTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText('class Slice {' + $pastTick + '}').GetRoot()
$discovery = @($pastTree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'Time.unscaledTime >= pastSceneDiscoverAt' })
if ($discovery.Count -ne 1) { throw 'Discovery statement not unique' }
$members += 'private void TestDiscoveryTick() {' + $discovery[0].ToFullString() + '}'
$applyView = (Read-Members 'EtgMultiplayerPastScene.cs' @('ApplyPastSceneFrame')) -join "`n"
$applyTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText('class Slice {' + $applyView + '}').GetRoot()
$view = @($applyTree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'frame.Kind == PastSceneWire.View' })
if ($view.Count -ne 1) { throw 'View receive statement not unique' }
$members += 'private PastSceneWire.Frame pastSceneViewFrame; private void TestReceiveView(PastSceneWire.Frame frame) {' + $view[0].ToFullString() + '}'
$environmentTick = (Read-Members 'EtgMultiplayerEnvironment.cs' @('TickEnvironment')) -join "`n"
$environmentTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText('class Slice {' + $environmentTick + '}').GetRoot()
$method = @($environmentTree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })[0]
$maintenance = @()
$collecting = $false
foreach ($statement in $method.Body.Statements) {
    if ($statement.ToString() -ceq 'environmentSnapshotTimer -= dt;') { $collecting = $true }
    if ($collecting) { $maintenance += $statement.ToFullString() }
    if ($statement.ToString() -ceq 'environmentSnapshotTimer = 0.75f;') { $collecting = $false; break }
}
if ($maintenance.Count -ne 6) { throw 'Maintenance statement range changed' }
$members += 'private void TestMaintenanceTick(float dt) {' + ($maintenance -join "`n") + '}'
$clearEnvironment = (Read-Members 'EtgMultiplayerEnvironment.cs' @('ClearEnvironmentState')) -join "`n"
$clearTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText('class Slice {' + $clearEnvironment + '}').GetRoot()
$clearMethod = @($clearTree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })[0]
$cacheClears = @($clearMethod.Body.Statements | Where-Object { $_.ToString() -match '^(minorList|majorList|breakableList|tableList|environmentSceneObjects)\.Clear\(\);$' })
if ($cacheClears.Count -ne 5) { throw 'Environment lists and membership must reset together' }
$members += 'private void TestClearEnvironmentCaches() {' + (($cacheClears | ForEach-Object { $_.ToFullString() }) -join "`n") + '}'
$slice = Join-Path $output 'SceneProduct.cs'
[IO.File]::WriteAllText($slice, "using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + "`n} }", [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $output 'SceneTests.exe'
& $compiler /nologo /utf8output /langversion:5 "/out:$exe" $slice (Join-Path $PSScriptRoot 'test_20261201_scene.cs') (Join-Path $project 'src/EtgMultiplayerPastSceneWire.cs') (Join-Path $project 'src/EtgMultiplayerProtocol.cs') (Join-Path $project 'src/EtgMultiplayerReliableStream.cs')
if ($LASTEXITCODE) { throw 'Scene product slice compilation failed' }
& $exe | Tee-Object -FilePath (Join-Path $output 'checks.txt')
if ($LASTEXITCODE) { throw 'Scene product tests failed' }
Add-Type -Path (Join-Path $GameDirectory 'BepInEx/core/Mono.Cecil.dll')
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameDirectory 'EtG_Data/Managed/Assembly-CSharp.dll'))
try {
    $tank = $assembly.MainModule.Types | Where-Object Name -CEQ 'TankTreaderController'
    $iterator = @($tank.NestedTypes | Where-Object Name -Like '*PopHatchCR*')
    $flyer = @($iterator.Fields | Where-Object { $_.Name -like '*flyingHatch*' -and $_.FieldType.FullName -ceq 'tk2dSprite' })
    if ($flyer.Count -ne 1) { throw 'Native PopHatchCR flyer field is not unique' }
    Write-Output ('SCENE_NATIVE_API flyer=' + $flyer[0].Name)
    foreach ($typeName in @('MinorBreakable','MajorBreakable','BreakableObject','FlippableCover')) {
        $native = $assembly.MainModule.Types | Where-Object Name -CEQ $typeName
        if (@($native.Methods | Where-Object Name -CEQ 'Start').Count -ne 1) { throw "Native Start hook absent: $typeName" }
    }
    Write-Output 'SCENE_NATIVE_API Start-hooks=4 PASS'
} finally { $assembly.Dispose() }
Write-Output "SCENE_OUTPUT=$output"
