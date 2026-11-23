#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) { throw 'Output must be a fresh direct TEMP child.' }
function Assert-Output {
    $cursor = [IO.DirectoryInfo]::new($output)
    while ($null -ne $cursor) {
        if ($cursor.Exists -and ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse output ancestor.' }
        $cursor = $cursor.Parent
    }
}
Assert-Output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$scratch = [Collections.Generic.List[string]]::new()
$exe = Join-Path $output 'CompanionTargetTests.exe'
$scratch.Add($exe)
$sourceRoot = [IO.Path]::GetFullPath($SourceDirectory)
$nativeRoot = Join-Path $GameDirectory 'multiplayer_mod/decompiled'
$core = Join-Path $GameDirectory 'BepInEx/core'
$result = [ordered]@{ status='INCOMPLETE'; compileExit=$null; testExit=$null; cleanup='NOT_RUN'; sourceDirectory=$sourceRoot; nativeUnityExecution=$false; window='NOT_USED'; boundary='Complete native TargetPlayerBehavior Init/Start/Upkeep/Update with actual BehaviorBase and TargetBehaviorBase. Real Harmony product installer, query transpiler, replica room selection/marker and existing HasActiveEnemies prefix. Native RoomHandler list/action/has methods and position-based parent room query. Unity objects, dungeon geometry, player inventory/owner and health eligibility flags are configured boundaries; no damage, pathfinder, AI scheduler, Unity or pixels acceptance.' }
Write-Output "COMPANION_OUTPUT=$output"
function Product([string]$name) { [IO.File]::ReadAllText((Join-Path $sourceRoot $name)) }
function Native([string]$name) { [IO.File]::ReadAllText((Join-Path $nativeRoot ($name + '.cs'))) }
function Generated([string]$name, [string]$text) { $path=Join-Path $output $name; $scratch.Add($path); [IO.File]::WriteAllText($path,$text); $path }
function Members([string]$text,[string]$class,[string[]]$names) {
    $root=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $type=@($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $class })[0]
    foreach ($name in $names) {
        $nodes=@($type.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
            else { $_.Identifier.ValueText -ceq $name -and ($name -ne 'GetActiveEnemies' -or $_.ParameterList.Parameters.Count -eq 1) }
        })
        if ($nodes.Count -ne 1) { throw "Missing unique member $class.$name" }
        $nodes[0].ToFullString()
    }
}
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $sources=@((Join-Path $sourceRoot 'EtgMultiplayerCompanionTargets.cs'),(Join-Path $sourceRoot 'EtgMultiplayerPlayerProjectileTargets.cs'),(Join-Path $PSScriptRoot 'CompanionTargetTests.cs'))
    foreach ($name in @('TargetPlayerBehavior','TargetBehaviorBase','BehaviorBase','BehaviorResult','ContinuousBehaviorResult')) { $sources+=Join-Path $nativeRoot ($name+'.cs') }
    $shared=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'MeleeTargetsFixture.cs'))).GetRoot()
    $unity=@($shared.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and $_.Name.ToString() -ceq 'UnityEngine' })[0].ToFullString()
    foreach ($name in @('Component','Transform')) { $unity=$unity.Replace("class $name", "partial class $name") }
    $unity=$unity.Replace('static class Mathf','static partial class Mathf')
    $types=@($shared.Members | Where-Object { $_.Identifier.ValueText -in @('IntVector2','HomingModifier','CerebralBoreProjectile','SpawnProjModifier','ChainBulletsModifier','InstantlyDamageAllProjectile') } | ForEach-Object ToFullString)
    $sources+=Generated 'SharedTargetsBoundary.cs' ('using System; using UnityEngine;'+$unity+($types -join "`n"))
    $room=Members (Native 'Dungeonator/RoomHandler') 'RoomHandler' @('activeEnemies','ActiveEnemyType','GetActiveEnemies','ApplyActionToNearbyEnemies','HasActiveEnemies')
    $sources+=Generated 'NativeRoom.cs' ('using System; using System.Collections.Generic; using System.Linq; using UnityEngine; namespace Dungeonator { public partial class RoomHandler {'+($room -join "`n")+'}}')
    $actor=Members (Native 'AIActor') 'AIActor' @('TargetRigidbody')
    $sources+=Generated 'NativeActor.cs' ('using UnityEngine; public partial class AIActor {'+($actor -join "`n")+'}')
    $parent=Members (Native 'DungeonPlaceableBehaviour') 'DungeonPlaceableBehaviour' @('GetAbsoluteParentRoom')
    $sources+=Generated 'NativeParentRoom.cs' ('using Dungeonator; public partial class GameActor {'+$parent+'}')
    $behavior=Members (Native 'BehaviorSpeculator') 'BehaviorSpeculator' @('PlayerTarget','TargetRigidbody')
    $sources+=Generated 'NativeSpeculator.cs' ('public partial class BehaviorSpeculator {'+($behavior -join "`n")+'}')
    $mod=Product 'EtgMultiplayerMod.cs'
    $modRoot=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($mod).GetRoot()
    $install=@($modRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.ToString() -ceq 'InstallPlayerProjectileTargetHooks(h);' })
    $roomHook=@($modRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.ToString().Contains('h.Patch(typeof(Dungeonator.RoomHandler).GetMethod("HasActiveEnemies")') })
    if ($install.Count -ne 1 -or $roomHook.Count -ne 1) { throw 'Actual Mod installer call not found.' }
    $pieces=@(Members $mod 'EtgMultiplayerPlugin' @('ClientHasNoActiveEnemies'))
    $pieces+=Members (Product 'EtgMultiplayerRooms.cs') 'EtgMultiplayerPlugin' @('NetworkRoom','networkRooms','NetworkRoomKey')
    $pieces+='private static void InstallFixtureRoomHook(Harmony h) {'+$roomHook[0].ToFullString()+'}'
    $lifecycle=Product 'EtgMultiplayerEnemyReplicaLifecycle.cs'
    $pieces+=Members $lifecycle 'EtgMultiplayerPlugin' @('IsNetworkEnemyReplica')
    $sources+=Generated 'SharedProduct.cs' ('using System; using System.Collections.Generic; using UnityEngine; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'+($pieces -join "`n")+'}}')
    $marker=@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($lifecycle).GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'NetworkEnemyReplica' })[0]
    $sources+=Generated 'ReplicaMarker.cs' ('using UnityEngine; namespace EtgMultiplayer {'+$marker.ToFullString()+'}')
    $refs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $framework=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    foreach ($name in @('mscorlib.dll','System.dll','System.Core.dll')) { $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework $name))) }
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $core '0Harmony.dll')))
    $trees=[Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    foreach ($path in $sources) { $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path),$null,$path)) }
    $options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName('CompanionEntry')
    $compilation=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('CompanionTargetTests',$trees.ToArray(),$refs.ToArray(),$options)
    $stream=[IO.File]::Create($exe)
    try { $emitted=$compilation.Emit($stream) } finally { $stream.Dispose() }
    $result.compileExit=if ($emitted.Success) {0} else {1}
    $emitted.Diagnostics | ForEach-Object ToString | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if (-not $emitted.Success) { throw 'Fixture compile failed; see compile.log.' }
    $log=@(& $exe $core 2>&1); $result.testExit=$LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $log | Write-Output
    if ($result.testExit -ne 0 -or -not ($log -match '^COMPANION checks=')) { throw 'Fixture failed; see test.log.' }
    $result.status='PASS_OFFLINE_ONLY'
}
catch { $result.status='FAILED'; $result.failure=$_.Exception.Message; throw }
finally {
    try {
        Assert-Output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers=@(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output+'\',[StringComparison]::OrdinalIgnoreCase)) -or ($_.CommandLine -and $_.CommandLine.Contains($output))) })
        if ($consumers.Count) { throw 'Output has active consumers.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Scratch outside output.' }
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        }
        $result.cleanup='SCRATCH_REMOVED_LOGS_RETAINED'
    } catch { $result.cleanup='BLOCKED: '+$_.Exception.Message }
    $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
