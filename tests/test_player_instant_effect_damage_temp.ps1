#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Current', 'Baseline')][string]$Control = 'Current',
    [switch]$CompileOnly,
    [switch]$BlackHoleNova,
    [string]$NativeRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [string]$NativeAssembly = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/EtG_Data/Managed/Assembly-CSharp.dll',
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core',
    [string]$ParserDirectory = $PSHOME,
    [ValidateRange(1, 60)][int]$TimeoutSeconds = 60
)
$ErrorActionPreference = 'Stop'
if ($BlackHoleNova -and $Control -ne 'Current') { throw 'BlackHoleNova exercises the current host damage subtype.' }
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$baseline = '0bdd6c6c54ba72d61cd3c6f6ed50ccf86514ad95'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Out must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Out must be a fresh direct child of TEMP.'
}
function Assert-PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($ancestor.FullName)"
        }
        $ancestor = $ancestor.Parent
    }
}
Assert-PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$outputOwner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$owned = [Collections.Generic.List[object]]::new()
$spans = [Collections.Generic.List[object]]::new()
$cases = @('installer-roslyn-movenext-and-outer-callback', 'yield-move-to-other-room',
    'local-inline-ack', 'local-deferred-ack', 'strict-radius-ten', 'negative-radius-native-start',
    'adapter-linear-distance', 'room-floor-nonreplica-and-parent-marker', 'native-normal-health-gone-rules',
    'boss-modified-damage-no-extra-multiplier', 'resource390-execution-time-modified-damage', 'host-native-control', 'offline-native-control',
    'foreign-null-nonplayer-owner', 'session-disabled-native-control', 'yield-vfx-radial-die-preserved',
    'radial-nonplayer-guard-control', 'host-flag32-inline-admission', 'host-flag32-deferred-admission', 'host-flag32-source-inline-deferred',
    'host-nonnormal-zero-ack', 'host-dead-health-floor-controls', 'deferred-normal-recheck',
    'deferred-health-floor-recheck-controls', 'queued-and-applied-duplicate', 'zero-and-fatal-ack',
    'ordinary-flags-multiplier-regression', 'explosion-flag4-regression', 'chain-flag8-regression', 'lifeorb-flag16-regression')
$baselineAssertions = [ordered]@{
    'installer-roslyn-movenext-and-outer-callback' = 'instant installer is absent'
    'yield-move-to-other-room' = 'local instant effect did not queue one request'
    'local-inline-ack' = 'local instant effect did not queue one request'
    'local-deferred-ack' = 'local instant effect did not queue one request'
    'strict-radius-ten' = 'local instant effect did not queue one request'
    'negative-radius-native-start' = 'local instant effect did not queue one request'
    'adapter-linear-distance' = 'instant room adapter is absent'
    'room-floor-nonreplica-and-parent-marker' = 'local instant effect did not queue one request'
    'native-normal-health-gone-rules' = 'local instant effect did not queue one request'
    'boss-modified-damage-no-extra-multiplier' = 'local instant effect did not queue one request'
    'resource390-execution-time-modified-damage' = 'execution-time instant damage request is absent'
    'yield-vfx-radial-die-preserved' = 'instant scope leaked into radial ordinary damage or instant request missing'
    'host-flag32-inline-admission' = 'instant host incorrectly required Gone engagement or collider'
    'host-flag32-deferred-admission' = 'valid request was not deferred'
    'host-flag32-source-inline-deferred' = 'instant native damage arguments changed'
    'host-nonnormal-zero-ack' = 'host accepted nonnormal instant enemy'
    'deferred-normal-recheck' = 'deferred instant ignored current normal-enemy state'
    'queued-and-applied-duplicate' = 'local instant effect did not queue one request'
    'zero-and-fatal-ack' = 'local instant effect did not queue one request'
}
if ($BlackHoleNova) {
    $cases += @('black-hole-nova-inline-and-deferred', 'black-hole-nova-native-targets', 'black-hole-nova-deferred-recheck')
}
$result = [ordered]@{
    issue = $(if ($BlackHoleNova) { 47 } else { 1142 }); blackHoleNova = $BlackHoleNova.IsPresent
    status = 'INCOMPLETE'; control = $Control; sourceHead = $null; baseline = $baseline
    outputDirectory = $Out; outputOwnerAtCreation = $outputOwner
    sourceMode = $(if ($Control -eq 'Baseline') { 'TRUE_BASELINE_GIT_SHOW' } else { 'CURRENT_WORKTREE_FILES' })
    nativeUnity = $false; window = 'NOT_USED'; compileSuccess = $false; testExit = $null
    compileOnly = [bool]$CompileOnly
    boundary = 'Self-check only. Verbatim Roslyn native class/Start and RoomHandler range method; actual product installer, targets, Combat inline/deferred and ACK. Cecil reads game Mono metadata only. Unity objects, dungeon cells, health effects, VFX, radial sink and transport are CLR models. Legacy flags exercise actual adapters/Combat, not full explosion/chain/LifeOrb native lifecycles. No native execution, deployment, full plugin build or independent acceptance.'
    baselineAdaptation = 'Fixed 0bdd6c6c product sources only; same model and native extraction. Absent instant installer is skipped then fails its explicit assertion; no candidate hooks constants or helpers transplanted.'
    commands = @(); cases = $cases; expectedBaselineFailures = $baselineAssertions
    failures = @(); errors = @(); cleanup = 'NOT_ATTEMPTED'; nativeMono = $null
}
function Register-Generated([string]$Path, [string]$Origin) {
    $owned.Add([ordered]@{path=$Path;origin=$Origin;
        ownerAtCreation=(Get-Acl -LiteralPath $Path).GetOwner([Security.Principal.SecurityIdentifier]).Value})
}
function Generated([string]$Name, [string]$Text, [string]$Origin) {
    $path = Join-Path $Out $Name
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    Register-Generated $path $Origin
    return $path
}
function Product([string]$Name) {
    if ($Control -eq 'Current') { return [IO.File]::ReadAllText((Join-Path $project "src/$Name")) }
    $text = & git -C $project show "${baseline}:src/$Name"
    if ($LASTEXITCODE -ne 0) { throw "Missing baseline product: $Name" }
    return $text -join "`n"
}
function Root([string]$Text, [string]$Path) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Syntax errors: $Path" }
    return $tree.GetRoot()
}
function Span([string]$Text, [string]$Path, $Node, [string]$Name) {
    $spans.Add([ordered]@{file=$Path;member=$Name;start=$Node.Span.Start;length=$Node.Span.Length;
        line=$Node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
    return $Text.Substring($Node.Span.Start, $Node.Span.Length)
}
function Find-Class([string]$Text, [string]$Path, [string]$Name) {
    $root = Root $Text $Path
    $classes = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($classes.Count -ne 1) { throw "Expected one class: $Path/$Name" }
    return $classes[0]
}
function Members([string]$Text, [string]$Path, [string]$ClassName, [string[]]$Names) {
    $class = Find-Class $Text $Path $ClassName
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($class.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one member: $Path/$ClassName/$name" }
        if ($seen.Add($nodes[0].Span.Start)) { Span $Text $Path $nodes[0] $name }
    }
}
$selections = [ordered]@{
    'EtgMultiplayerCombat.cs' = @('MsgEnemyHit', 'MsgEnemyHitAck', 'pendingEnemyHits', 'pendingEnemyHitsDroppedNoSession',
        'hostHitRequestsReceived', 'hostHitUnexplainedLast', 'preHitHealth', 'hostHitEnemyDead', 'hitHistories',
        'nextHitSequence', 'applyingHitSlot', 'landingRemoteHit', 'applyingEffectSlot', 'effectCauseSlot', 'effectCauseUntil',
        'enemyHitsReported', 'enemyHitsApplied', 'appliedHitOrdinal', 'HostHitsPerFrameInline', 'HostHitQueueCapacity',
        'HostHitQueueCapacityPerConnection', 'deferredHostHitQueues', 'deferredHostHitCount', 'deferredHostHitCursor',
        'hostHitsQueueRejected', 'hostHitsDeferred', 'hostHitsAppliedDeferred', 'hostHitsQueueMax', 'hostHitsInlineOverflow',
        'DeferredHostHitQueue', 'DeferredHitQueueFor', 'DequeueFairHit', 'DeferredHostHit', 'PendingEnemyHit',
        'hostHitBudget', 'HitHistory', 'DamageObservation', 'NetworkDamagePrefix', 'BeforeEnemyDamage', 'TryFindEnemy',
        'QueueEnemyHit', 'HandleEnemyHit', 'DrainDeferredHostHits', 'BuildHitAck', 'HandleEnemyHitAck')
    'EtgMultiplayerMod.cs' = @('EnemyState', 'EnemySample', 'Magic', 'PacketSize', 'BuildPacket', 'WritePacketHeader')
    'EtgMultiplayerWorld.cs' = @('PendingEnemyPose')
    'EtgMultiplayerEnemyReplicaLifecycle.cs' = @('IsNetworkEnemyReplica')
    'EtgMultiplayerPlayerProjectileTargets.cs' = @('playerProjectileTargets', 'PlayerProjectileNearbyEnemyAction', 'PlayerProjectileRoomTargets')
    'EtgMultiplayerPlayerExplosionDamage.cs' = @('EnemyHitNativePlayerExplosion', 'PlayerExplosionSource',
        'activePlayerExplosionSource', 'PlayerExplosionSourceCurrent', 'ApplyPlayerExplosionDamage')
    'EtgMultiplayerPlayerChainLightningDamage.cs' = @('EnemyHitNativePlayerChainLightning', 'ApplyPlayerChainLightningDamage')
    'EtgMultiplayerPlayerLifeOrbBurst.cs' = @('EnemyHitNativePlayerLifeOrbBurst', 'ApplyPlayerLifeOrbBurstDamage')
}
$failed = $false
if ($Control -eq 'Current') {
    $selections['EtgMultiplayerPlayerProjectileTargets.cs'] += 'PlayerReplicaRoomTargets'
}
try {
    $result.sourceHead = & git -C $project rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read source HEAD.' }
    $null = & git -C $project cat-file -e "${baseline}^{commit}"
    if ($LASTEXITCODE -ne 0) { throw 'Missing fixed true baseline.' }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    Add-Type -Path (Join-Path $CoreDirectory 'Mono.Cecil.dll')
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($NativeAssembly)
    try {
        $nativeType = @($assembly.MainModule.Types | Where-Object Name -ceq 'InstantProjectileEffectModifier')
        if ($nativeType.Count -ne 1) { throw 'Expected actual native modifier type.' }
        $start = @($nativeType[0].Methods | Where-Object Name -ceq 'Start')
        $iteratorConstructors = @($start[0].Body.Instructions | Where-Object { $_.OpCode.Name -ceq 'newobj' })
        if ($iteratorConstructors.Count -ne 1) { throw 'Actual native Start iterator construction changed.' }
        $iterator = $iteratorConstructors[0].Operand.DeclaringType.Resolve()
        $moveNext = @($iterator.Methods | Where-Object Name -ceq 'MoveNext')
        $ownerField = @($iterator.Fields | Where-Object { $_.FieldType.FullName -ceq 'InstantProjectileEffectModifier' })
        $callbacks = @($moveNext[0].Body.Instructions | Where-Object { $_.OpCode.Name -ceq 'ldftn' } | ForEach-Object { $_.Operand.Resolve() } | Where-Object {
            $_.Parameters.Count -eq 2 -and $_.Parameters[0].ParameterType.FullName -ceq 'AIActor' -and $_.Parameters[1].ParameterType.FullName -ceq 'System.Single'
        })
        $ranges = @($moveNext[0].Body.Instructions | Where-Object {
            $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -ceq 'ApplyActionToNearbyEnemies'
        })
        if ($ownerField.Count -ne 1 -or $ownerField[0].Name -cne '$this' -or $callbacks.Count -ne 1 -or
            $callbacks[0].Name -cne '<>m__0' -or $callbacks[0].DeclaringType -ne $iterator -or $ranges.Count -ne 1) {
            throw 'Actual Mono iterator/$this/<>m__0/range shape changed.'
        }
        $damages = @($callbacks[0].Body.Instructions | Where-Object {
            $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -ceq 'ApplyDamage'
        })
        if ($damages.Count -ne 1 -or $damages[0].Operand.DeclaringType.FullName -cne 'HealthHaver') { throw 'Actual Mono damage callback changed.' }
        $damageMethod = $damages[0].Operand.Resolve()
        $defaults = @($damageMethod.Parameters | ForEach-Object {
            [ordered]@{name=$_.Name;type=$_.ParameterType.FullName;optional=$_.IsOptional;default=$_.Constant}
        })
        if ($damageMethod.Parameters.Count -ne 8 -or [int]$defaults[4].default -ne 0 -or $defaults[5].default -ne $false -or
            $null -ne $defaults[6].default -or $defaults[7].default -ne $false) { throw 'Actual ApplyDamage default flags changed.' }
        $result.nativeMono = [ordered]@{assembly=$NativeAssembly;mode='CECIL_READ_ONLY_NOT_EXECUTED';
            start=$start[0].FullName;iterator=$iterator.FullName;ownerField=$ownerField[0].Name;
            installerLdftnTarget=$callbacks[0].FullName;rangeOffset=$ranges[0].Offset;damageOffset=$damages[0].Offset;
            damageDefaults=$defaults;moveNextIl=@($moveNext[0].Body.Instructions | ForEach-Object ToString);
            callbackIl=@($callbacks[0].Body.Instructions | ForEach-Object ToString)}
    } finally { $assembly.Dispose() }
    $pieces = [Collections.Generic.List[string]]::new()
    if ((Product 'EtgMultiplayerCombat.cs').Contains('EnemyHitNativePlayerSword')) {
        $selections['EtgMultiplayerSwordDamage.cs'] = @('EnemyHitNativePlayerSword')
    }
    if ((Product 'EtgMultiplayerCombat.cs').Contains('private int applyingEffectAttributionSlot')) {
        $selections['EtgMultiplayerCombat.cs'] += 'applyingEffectAttributionSlot'
    }
    if ($Control -eq 'Current') {
        $selections['EtgMultiplayerRollDamage.cs'] = @('EnemyHitNativePlayerRoll',
            'EnemyHitNativePlayerFrozenRoll', 'ApplyRemoteEnemyDamage')
        $selections['EtgMultiplayerPlayerOrbitalDamage.cs'] = @('EnemyHitNativeBlueGuon')
        $selections['EtgMultiplayerDevolver.cs'] = @('DevolverHit')
    }
    foreach ($file in $selections.Keys) {
        foreach ($piece in (Members (Product $file) "src/$file" 'EtgMultiplayerPlugin' $selections[$file])) { $pieces.Add($piece) }
    }
    if ($Control -eq 'Current' -and (Product 'EtgMultiplayerCombat.cs').Contains('EnemyHitNativePlayerKnife')) {
        foreach ($piece in (Members (Product 'EtgMultiplayerKnifeDamage.cs') 'src/EtgMultiplayerKnifeDamage.cs' `
            'EtgMultiplayerPlugin' @('EnemyHitNativePlayerKnife'))) { $pieces.Add($piece) }
    }
    $mod = Product 'EtgMultiplayerMod.cs'
    $root = Root $mod 'src/EtgMultiplayerMod.cs'
    $acks = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'type == MsgEnemyHitAck'
    })
    if ($acks.Count -ne 1) { throw 'Expected one actual ACK dispatch block.' }
    $pieces.Add('private void ReceiveFixtureAck(byte[] data) ' + (Span $mod 'src/EtgMultiplayerMod.cs' $acks[0].Statement 'ACK-dispatch-body'))
    $sources = @()
    if ($Control -eq 'Current') {
        $sources += Join-Path $PSScriptRoot 'NonDevolverCombatStubs.cs'
        $sources += Join-Path $PSScriptRoot 'NonFreezeHitStubs.cs'
        $sources += Join-Path $PSScriptRoot 'NonExplosionFreezeStubs.cs'
        $result.boundary += ' Devolver and freeze hit dependencies are non-applicable stubs; no Devolver or freeze authority coverage.'
    }
    $sources += Generated 'ProjectileWire.cs' (Product 'EtgMultiplayerProjectileWire.cs') 'Complete product scalar writer dependency'
    if ($Control -eq 'Current') { $sources += Join-Path $project 'src/EtgMultiplayerEnemyGunPoseWire.cs' }
    $sources += Generated 'ProductMembers.cs' ('using System; using System.Collections.Generic; using System.Globalization;' +
        'using System.Reflection; using System.Reflection.Emit; using Dungeonator; using HarmonyLib; using UnityEngine;' +
        'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '} }') 'Selected verbatim product spans'
    $markerText = Product 'EtgMultiplayerEnemyReplicaLifecycle.cs'
    $marker = Find-Class $markerText 'src/EtgMultiplayerEnemyReplicaLifecycle.cs' 'NetworkEnemyReplica'
    $sources += Generated 'ReplicaMarker.cs' ('using UnityEngine; namespace EtgMultiplayer {' +
        (Span $markerText 'src/EtgMultiplayerEnemyReplicaLifecycle.cs' $marker 'NetworkEnemyReplica') + '}') 'Product replica marker'
    $sources += Generated 'SampleHistory.cs' (Product 'EtgMultiplayerSampleHistory.cs') 'Complete product sample history dependency'
    $spans.Add([ordered]@{file='src/EtgMultiplayerSampleHistory.cs';member='COMPLETE_FILE';control=$Control})
    if ($Control -eq 'Current') {
        $installCalls = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
                $_.Expression.ToString() -ceq 'InstallPlayerInstantEffectDamageHooks'
        })
        if ($installCalls.Count -ne 1) { throw 'Expected one actual Mod instant installation call.' }
        $null = Span $mod 'src/EtgMultiplayerMod.cs' $installCalls[0] 'instant-installation-call'
        $instant = Product 'EtgMultiplayerPlayerInstantEffectDamage.cs'
        $instantClass = Find-Class $instant 'src/EtgMultiplayerPlayerInstantEffectDamage.cs' 'EtgMultiplayerPlugin'
        $sources += Generated 'InstantProduct.cs' ('using System; using System.Collections.Generic; using System.Reflection;' +
            'using System.Reflection.Emit; using Dungeonator; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer {' +
            (Span $instant 'src/EtgMultiplayerPlayerInstantEffectDamage.cs' $instantClass 'COMPLETE_CLASS') + '}') 'Verbatim complete instant product class'
    }
    $stubPath = Join-Path $PSScriptRoot 'PlayerExplosionDamageStubs.cs'
    $stubs = [IO.File]::ReadAllText($stubPath)
    $stubs = [regex]::Replace($stubs, 'public class GameActor : BraveBehaviour\s*\{',
        'public class GameActor : BraveBehaviour { public KnockbackDoer knockbackDoer;')
    $projectile = Find-Class $stubs $stubPath 'Projectile'
    $die = @($projectile.Members | Where-Object { $_.Identifier.ValueText -ceq 'DieInAir' })
    if ($die.Count -ne 1) { throw 'Expected one shared projectile death sink.' }
    $stubs = $stubs.Remove($die[0].Span.Start, $die[0].Span.Length)
    $projectile = Find-Class $stubs $stubPath 'Projectile'
    $modifiedDamage = @($projectile.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Declaration.Variables.Identifier.ValueText -ccontains 'ModifiedDamage'
    })
    if ($modifiedDamage.Count -ne 1) { throw 'Expected one shared ModifiedDamage field.' }
    $stubs = $stubs.Remove($modifiedDamage[0].Span.Start, $modifiedDamage[0].Span.Length)
    $replacements = [ordered]@{
        'public static class Mathf' = 'public static partial class Mathf'
        'public class RoomHandler' = 'public partial class RoomHandler'
        'public class AIActor : GameActor' = 'public partial class AIActor : GameActor'
        'public class Projectile : BraveBehaviour' = 'public partial class Projectile : BraveBehaviour'
        'public class Dungeon : MonoBehaviour' = 'public partial class Dungeon : MonoBehaviour'
        'public class CameraController' = 'public partial class CameraController'
    }
    foreach ($old in $replacements.Keys) {
        if ([regex]::Matches($stubs, [regex]::Escape($old)).Count -ne 1) { throw "Shared model declaration changed: $old" }
        $stubs = $stubs.Replace($old, $replacements[$old])
    }
    $sources += Generated 'SharedExplosionModel.cs' $stubs 'Read-only shared model; TEMP-only partial declarations and observed death sink'
    if ($Control -eq 'Current') { $sources += Generated 'PlayerDamageBoundaryStubs.cs' @'
namespace EtgMultiplayer {
internal sealed class ReplicaRootPlayback { internal void Restore() { } }
}
'@ 'Non-applicable replica animation lifecycle boundary' }
    $sources += Generated 'PlayerInstantEffectDamageFixture.cs' ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerInstantEffectDamageFixture.cs'))) 'Fixture scenarios and explicit CLR boundaries'
    $nativePath = Join-Path $NativeRoot 'InstantProjectileEffectModifier.cs'
    $nativeText = [IO.File]::ReadAllText($nativePath)
    $nativeClass = Find-Class $nativeText $nativePath 'InstantProjectileEffectModifier'
    $sources += Generated 'NativeInstant.cs' ('using System.Collections; using Dungeonator; using UnityEngine;' +
        (Span $nativeText $nativePath $nativeClass 'COMPLETE_CLASS_WITH_START')) 'Verbatim complete native modifier class'
    $nativePath = Join-Path $NativeRoot 'Dungeonator/RoomHandler.cs'
    $nativeMembers = Members ([IO.File]::ReadAllText($nativePath)) $nativePath 'RoomHandler' @('ApplyActionToNearbyEnemies')
    $sources += Generated 'NativeRoom.cs' ('using System; using UnityEngine; namespace Dungeonator { public partial class RoomHandler {' +
        ($nativeMembers -join "`n") + '} }') 'Verbatim native range method; activeEnemies is explicit CLR model list'
    $nativePath = Join-Path $NativeRoot 'Projectile.cs'
    $nativeMembers = Members ([IO.File]::ReadAllText($nativePath)) $nativePath 'Projectile' @('ModifiedDamage')
    $sources += Generated 'NativeModifiedDamage.cs' ('public partial class Projectile {' +
        ($nativeMembers -join "`n") + '}') 'Verbatim native ModifiedDamage property; baseData is explicit CLR model'
    $libraries = @()
    foreach ($file in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $path = Join-Path $Out $file
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $file) -Destination $path
        Register-Generated $path (Join-Path $CoreDirectory $file)
        $libraries += $path
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp7_2)
    if ($BlackHoleNova) { $options = $options.WithPreprocessorSymbols([string[]]@('BLACK_HOLE_NOVA')) }
    foreach ($path in $sources) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $options, $path, [Text.Encoding]::UTF8))
    }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $referencePaths = @(@('mscorlib.dll', 'System.dll', 'System.Core.dll') | ForEach-Object { Join-Path $framework $_ }) + $libraries
    foreach ($path in $referencePaths) { $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)) }
    $compileOptions = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
        [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName('EtgMultiplayer.EtgMultiplayerPlugin')
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('PlayerInstantEffectFixture', $trees.ToArray(), $references.ToArray(), $compileOptions)
    $exe = Join-Path $Out 'PlayerInstantEffectFixture.exe'
    $result.commands += [ordered]@{program='Roslyn.Emit';sources=$sources;references=$referencePaths}
    $stream = [IO.File]::Create($exe)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose(); Register-Generated $exe 'Roslyn compilation of recorded source spans and model' }
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]@($emitted.Diagnostics | ForEach-Object { $_.ToString() }))
    $result.compileSuccess = $emitted.Success
    if (-not $emitted.Success) { throw 'Compilation failed; not a behavioral negative control.' }
    if ($CompileOnly) { $result.status = 'COMPILED_BEHAVIOR_NOT_RUN' }
    else {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $exe; $start.WorkingDirectory = $Out; $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8; $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    $process = [Diagnostics.Process]::new(); $process.StartInfo = $start
    $result.commands += [ordered]@{program=$exe;timeoutSeconds=$TimeoutSeconds}
    $stdout = $stderr = $null
    try {
        if (-not $process.Start()) { throw 'Fixture process did not start.' }
        $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            $process.Kill($true); $process.WaitForExit(); throw 'Fixture timed out; not a negative control.'
        }
        $result.testExit = $process.ExitCode
    } finally {
        if ($null -ne $stdout) { [IO.File]::WriteAllText((Join-Path $Out 'test.log'), $stdout.GetAwaiter().GetResult()) }
        if ($null -ne $stderr) { [IO.File]::WriteAllText((Join-Path $Out 'test.stderr.log'), $stderr.GetAwaiter().GetResult()) }
        $process.Dispose()
    }
    $lines = [IO.File]::ReadAllLines((Join-Path $Out 'test.log'))
    $summary = @($lines | Where-Object { $_ -match '^PLAYER_INSTANT_EFFECT ' })
    if ($summary.Count -ne 1 -or $summary[0] -notmatch '^PLAYER_INSTANT_EFFECT cases=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false$') {
        throw 'Missing complete fixture summary.'
    }
    $counts = @([int]$Matches[1], [int]$Matches[2], [int]$Matches[3])
    $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
    $actualCases = @($outcomes | ForEach-Object { ($_ -split ' ', 3)[1] })
    $result.failures = @($outcomes | Where-Object { $_ -match '^FAIL ' })
    $result.errors = @($outcomes | Where-Object { $_ -match '^ERROR ' })
    if ($counts[0] -ne $cases.Count -or $outcomes.Count -ne $cases.Count -or
        @(Compare-Object ($cases | Sort-Object) ($actualCases | Sort-Object) -CaseSensitive).Count -ne 0 -or
        @($actualCases | Sort-Object -Unique).Count -ne $cases.Count -or
        $counts[1] -ne $result.failures.Count -or $counts[2] -ne $result.errors.Count -or $counts[2] -ne 0) {
        throw 'Incomplete cases or unexpected runtime error; not a negative control.'
    }
    if ($Control -eq 'Baseline') {
        $expected = @($baselineAssertions.Keys | ForEach-Object {
            'FAIL ' + $_ + ' | EtgMultiplayer.EtgMultiplayerPlugin+FixtureAssertion | ' + $baselineAssertions[$_]
        })
        if ($result.testExit -ne 1 -or @(Compare-Object ($expected | Sort-Object) ($result.failures | Sort-Object) -CaseSensitive).Count -ne 0) {
            throw 'Baseline did not produce exact expected assertion types/messages and passing controls.'
        }
        $result.status = 'EXPECTED_PRODUCT_REGRESSION'
    } else {
        if ($result.testExit -ne 0 -or $result.failures.Count -ne 0) { throw 'Current fixture failed.' }
        $result.status = 'PASS_OFFLINE_SELF_CHECK_NOT_ACCEPTANCE'
    }
    }
} catch {
    $failed = $true; $result.status = 'FAIL_EXECUTION_OR_VALIDATION'; $result.error = $_.Exception.Message
} finally {
    $canWrite = $false
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Out)) -ine $tempRoot) { throw 'Cleanup escaped TEMP child.' }
        Assert-PlainAncestors $Out
        if ((Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) { throw 'Output owner changed.' }
        $canWrite = $true
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $item = $_
            $uses = $item.ExecutablePath -and $item.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
            if (-not $uses -and $item.CommandLine) {
                foreach ($generated in $owned) { if ($item.CommandLine.IndexOf($generated.path, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $uses = $true; break } }
            }
            $item.ProcessId -ne $PID -and $uses
        })
        if ($live.Count) { throw 'Live process consumes generated inputs.' }
        $remove = [Collections.Generic.List[string]]::new()
        foreach ($generated in $owned) {
            $absolute = [IO.Path]::GetFullPath($generated.path)
            if ([IO.Path]::GetDirectoryName($absolute) -ine $Out) { throw 'Cleanup path escaped output.' }
            if (-not (Test-Path -LiteralPath $absolute)) { continue }
            $item = Get-Item -LiteralPath $absolute -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Generated input changed kind.' }
            if ((Get-Acl -LiteralPath $absolute).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $generated.ownerAtCreation) { throw 'Generated input owner changed.' }
            $remove.Add($absolute)
        }
        foreach ($path in $remove) { Remove-Item -LiteralPath $path }
        $result.cleanup = 'REMOVED_OWNED_SOURCE_EXE_DLL_COPIES; RETAINED_LOGS_SPANS_PROVENANCE_RESULT'
    } catch { $failed = $true; $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    if ($canWrite) {
        $spans | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
        $owned | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'generated-sources.json') -Encoding utf8NoBOM
        $result | ConvertTo-Json -Depth 9 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    }
    [ordered]@{status=$result.status;control=$Control;compileSuccess=$result.compileSuccess;testExit=$result.testExit;
        failures=$result.failures;errors=$result.errors;error=$result.error;cleanup=$result.cleanup;out=$Out} | ConvertTo-Json -Depth 4
}
if ($failed) { throw 'Player instant effect execution or cleanup failed; inspect retained result/logs.' }
