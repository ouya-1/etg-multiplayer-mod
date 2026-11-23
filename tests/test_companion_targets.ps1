#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none','missing-hook','wrong-owner','wrong-room','shared-scratch','missing-room-sync','extra-radius')]
    [string]$NegativeControl = 'none'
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
$result = [ordered]@{ status='INCOMPLETE'; negativeControl=$NegativeControl; compileExit=$null; testExit=$null; cleanup='NOT_RUN'; sourceDirectory=$sourceRoot; nativeUnityExecution=$false; window='NOT_USED'; boundary='Complete native TargetPlayerBehavior, BehaviorBase/TargetBehaviorBase, MovementBehaviorBase/RangedMovementBehavior, CompanionFollowPlayerBehavior and SeekTargetBehavior. Verbatim BehaviorSpeculator Start/Upkeep/UpdateBehaviors/UpdateBehaviorClass/EndContinuous and native target/distance/range properties execute with a bounded tick driver; complete Unity Update scheduling is not executed. Real Harmony product installer, query transpiler, original protected actor field, replica room selection/marker and existing ClientHasNoActiveEnemies prefix execute. Native RoomHandler list/has queries and position-based absolute-parent lookup execute; nearby-action method and six old projectile/melee hook targets are installation dependencies, not suite coverage. Dungeon cells/LOS, owner/configuration, health flags, animation/VFX are boundaries. PathfindToPosition records requests only: no route solving, physical movement, attack, damage, full AI/23-prefab execution, Unity or pixels acceptance. The missing-room-sync negative mutates the existing room prefix installation as adjacent regression evidence, not a new Follow hook.' }
Write-Output "COMPANION_OUTPUT=$output"
$result.boundary += ' Movement inputs use the independently inspected wolf Target/Follow/Seek configuration, with owner at2, companion at0 and enemy at20; no Wolf attack or CopMovement executes. GridPosition follows transform and agrees with body center in scenarios, so offset geometry is not tested. The flags0 case is an ordinary state control.'
function Product([string]$name) { [IO.File]::ReadAllText((Join-Path $sourceRoot $name)) }
function Native([string]$name) { [IO.File]::ReadAllText((Join-Path $nativeRoot ($name + '.cs'))) }
function Generated([string]$name, [string]$text) { $path=Join-Path $output $name; $scratch.Add($path); [IO.File]::WriteAllText($path,$text); $path }
function Mutate([string]$text,[string]$anchor,[string]$replacement) {
    if ([regex]::Matches($text,[regex]::Escape($anchor)).Count -ne 1) { throw "Mutation anchor missing or ambiguous: $anchor" }
    $text.Replace($anchor,$replacement)
}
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
    $companion=Product 'EtgMultiplayerCompanionTargets.cs'
    $projectile=Product 'EtgMultiplayerPlayerProjectileTargets.cs'
    $expected=''
    switch ($NegativeControl) {
        'missing-hook' {
            $productRoot=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($projectile).GetRoot()
            $hook=@($productRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.ToString().Contains('harmony.Patch(AccessTools.Method(typeof(TargetPlayerBehavior), "Update")') })
            if ($hook.Count -ne 1) { throw 'Missing unique Target installation.' }
            $projectile=Mutate $projectile $hook[0].ToString() ''
            $expected='FAIL native Target Init Update selects nearest remote body beyond Radius'
        }
        'wrong-owner' {
            $companion=Mutate $companion ' || companion.CompanionOwner != GameManager.Instance.PrimaryPlayer' ''
            $expected='FAIL actual query preserves owner and mode gate foreign'
        }
        'wrong-room' {
            $companion=Mutate $companion 'plugin.PlayerReplicaRoomTargets(room, plugin.companionTargets)' 'plugin.PlayerReplicaRoomTargets(companion.CompanionOwner.CurrentRoom, plugin.companionTargets)'
            $expected='FAIL actual selector uses companion room floor and replica marker False'
        }
        'shared-scratch' {
            $companion=Mutate $companion 'plugin.PlayerReplicaRoomTargets(room, plugin.companionTargets)' 'plugin.PlayerReplicaRoomTargets(room, plugin.playerProjectileTargets)'
            $expected='FAIL companion scratch survives projectile and melee room queries'
        }
        'missing-room-sync' { $expected='FAIL native Follow yields to Seek only with synchronized enemy flag True' }
        'extra-radius' {
            $companion=Mutate $companion 'return plugin.PlayerReplicaRoomTargets(room, plugin.companionTargets);' 'return plugin.PlayerReplicaRoomTargets(room, plugin.companionTargets).FindAll(actor => UnityEngine.Vector2.Distance(actor.CenterPosition, companion.CenterPosition) < 10f);'
            $expected='FAIL native Target Init Update selects nearest remote body beyond Radius'
        }
    }
    $sources=@((Generated 'CompanionProduct.cs' $companion),(Generated 'TargetsProduct.cs' $projectile),(Join-Path $PSScriptRoot 'CompanionTargetTests.cs'))
    foreach ($name in @('TargetPlayerBehavior','TargetBehaviorBase','BehaviorBase','BehaviorResult','ContinuousBehaviorResult',
        'MovementBehaviorBase','RangedMovementBehavior','CompanionFollowPlayerBehavior','SeekTargetBehavior','AttackBehaviorBase','FleePlayerData')) { $sources+=Join-Path $nativeRoot ($name+'.cs') }
    $shared=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'MeleeTargetsFixture.cs'))).GetRoot()
    $unity=@($shared.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and $_.Name.ToString() -ceq 'UnityEngine' })[0].ToFullString()
    foreach ($name in @('Component','Transform')) { $unity=$unity.Replace("class $name", "partial class $name") }
    $unity=$unity.Replace('static class Mathf','static partial class Mathf')
    $unity=$unity.Replace('struct Vector2','partial struct Vector2')
    $types=@($shared.Members | Where-Object { $_.Identifier.ValueText -in @('IntVector2','HomingModifier','CerebralBoreProjectile','SpawnProjModifier','ChainBulletsModifier','InstantlyDamageAllProjectile') } | ForEach-Object ToFullString)
    $sources+=Generated 'SharedTargetsBoundary.cs' ('using System; using UnityEngine;'+$unity+(($types -join "`n").Replace('struct IntVector2','partial struct IntVector2')))
    $room=Members (Native 'Dungeonator/RoomHandler') 'RoomHandler' @('activeEnemies','ActiveEnemyType','GetActiveEnemies','ApplyActionToNearbyEnemies','HasActiveEnemies')
    $sources+=Generated 'NativeRoom.cs' ('using System; using System.Collections.Generic; using System.Linq; using UnityEngine; namespace Dungeonator { public partial class RoomHandler {'+($room -join "`n")+'}}')
    $actor=Members (Native 'AIActor') 'AIActor' @('TargetRigidbody','DistanceToTarget','DesiredCombatDistance')
    $sources+=Generated 'NativeActor.cs' ('using UnityEngine; public partial class AIActor {'+($actor -join "`n")+'}')
    $parent=Members (Native 'DungeonPlaceableBehaviour') 'DungeonPlaceableBehaviour' @('GetAbsoluteParentRoom')
    $sources+=Generated 'NativeParentRoom.cs' ('using Dungeonator; public partial class GameActor {'+$parent+'}')
    $behavior=Members (Native 'BehaviorSpeculator') 'BehaviorSpeculator' @('PlayerTarget','TargetRigidbody',
        'StartBehaviors','UpkeepBehaviors','UpdateBehaviors','UpdateBehaviorClass','EndContinuousBehavior','EndClassSpecificContinuousBehavior',
        'GetDesiredCombatDistance','m_behaviors','m_activeContinuousBehavior','m_classSpecificContinuousBehavior','m_tickTimer','m_attackCooldownTimer')
    $sources+=Generated 'NativeSpeculator.cs' ('using System; using System.Collections; using System.Collections.Generic; using System.Linq; using UnityEngine; public partial class BehaviorSpeculator {'+($behavior -join "`n")+'}')
    $mod=Product 'EtgMultiplayerMod.cs'
    $modRoot=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($mod).GetRoot()
    $install=@($modRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.ToString() -ceq 'InstallPlayerProjectileTargetHooks(h);' })
    $roomHook=@($modRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.ToString().Contains('h.Patch(typeof(Dungeonator.RoomHandler).GetMethod("HasActiveEnemies")') })
    if ($install.Count -ne 1 -or $roomHook.Count -ne 1) { throw 'Actual Mod installer call not found.' }
    $pieces=@(Members $mod 'EtgMultiplayerPlugin' @('ClientHasNoActiveEnemies'))
    $pieces+=Members (Product 'EtgMultiplayerRooms.cs') 'EtgMultiplayerPlugin' @('NetworkRoom','networkRooms','NetworkRoomKey')
    $roomInstall=if ($NegativeControl -eq 'missing-room-sync') { '' } else { $roomHook[0].ToFullString() }
    $pieces+='private static void InstallFixtureRoomHook(Harmony h) {'+$roomInstall+'}'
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
    if (-not ($log -match '^COMPANION checks=') -or ($log -match '^FIXTURE-ERROR')) { throw 'Fixture did not complete; not negative-control evidence.' }
    if ($NegativeControl -ne 'none') {
        if ($result.testExit -ne 1 -or -not ($log -contains $expected)) { throw 'Negative control escaped its intended assertion.' }
        $result.status='NEGATIVE_CONTROL_REFUTED'
    } else {
        if ($result.testExit -ne 0) { throw 'Fixture failed; see test.log.' }
        $result.status='PASS_OFFLINE_ONLY'
    }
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
