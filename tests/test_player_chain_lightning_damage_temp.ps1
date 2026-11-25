#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Current', 'Baseline')][string]$Control = 'Current',
    [switch]$CompileOnly,
    [string]$NativeRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core',
    [string]$ParserDirectory = $PSHOME,
    [ValidateRange(1, 60)][int]$TimeoutSeconds = 60
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$baseline = '36ddf42414772697a263e51bb8e67c4a8b3835b0'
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
$owned = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$cases = @('installer-enemy-only-il', 'local-engaged-inline-ack', 'local-engaged-deferred-ack',
    'replica-false-native-true', 'replica-parent-engaged', 'native-line-aabb-geometry', 'native-enemy-selection',
    'native-cooldown-repeat', 'client-cooldown-new-sequence', 'host-native-control', 'offline-native-control',
    'foreign-null-nonplayer-owner', 'no-plugin-session-marker-fallback', 'player-only-branch',
    'mixed-enemy-player-branches', 'ordinary-inline-deferred-regression', 'explosion-flag4-regression',
    'host-flag8-inline-source', 'host-flag8-deferred-source', 'host-chain-engagement-gates',
    'deferred-engagement-recheck', 'duplicate-before-after-ack', 'boss-chain-no-extra-multiplier',
    'zero-ack-retains-native-result')
$baselineAssertions = [ordered]@{
    'installer-enemy-only-il' = 'chain installer did not patch ApplyLinearDamage'
    'local-engaged-inline-ack' = 'local engaged chain did not queue its native intersection'
    'local-engaged-deferred-ack' = 'local engaged chain did not queue its native intersection'
    'replica-false-native-true' = 'replica false engagement did not suppress native intersection and cooldown'
    'replica-parent-engaged' = 'ancestor replica engagement did not enable native chain intersection'
    'client-cooldown-new-sequence' = 'client cooldown case did not queue first chain hit'
    'mixed-enemy-player-branches' = 'mixed native method did not forward only enemy branch as flag8'
    'host-flag8-inline-source' = 'host flag8 did not retain Chain Lightning source'
    'host-flag8-deferred-source' = 'host flag8 did not retain Chain Lightning source'
    'host-chain-engagement-gates' = 'host accepted unengaged flag8 request'
    'deferred-engagement-recheck' = 'deferred flag8 ignored current engagement'
    'boss-chain-no-extra-multiplier' = 'Boss chain did not reach the damage queue'
    'zero-ack-retains-native-result' = 'zero-ACK case did not queue native chain hit'
}
$result = [ordered]@{
    issue = 1124; status = 'INCOMPLETE'; control = $Control; sourceHead = $null; baseline = $baseline
    outputDirectory = $Out
    sourceMode = $(if ($Control -eq 'Baseline') { 'TRUE_BASELINE_GIT_SHOW' } else { 'CURRENT_WORKTREE_FILES' })
    nativeUnity = $false; window = 'NOT_USED'; compileSuccess = $false; testExit = $null
    compileOnly = [bool]$CompileOnly
    boundary = 'Actual Harmony chain installer/transpiler on complete native ApplyLinearDamage enemy/player branches; actual HandleDamageCooldown, LineIntersectsAABB/LineIntersectsLine and HasBeenEngaged property/field extracted to TEMP. Selected complete Combat members and ACK dispatch; actual explosion installer/native methods for flag4 regression. CLR Unity objects, scheduler, health effects, transport wrapping/sending, connection admission, player-damage policy and engagement setter side effects are explicit boundaries. Move invokes ApplyLinearDamage reflectively, not physics movement or a product helper. No Unity, physical transport, full plugin build, VFX or complete chain lifecycle claim.'
    baselineAdaptation = 'Same fixture/model/native extraction for both controls. Baseline uses only fixed git-show product sources, original bool callers and explosion installer. Missing chain installer is skipped and asserted as the exact expected failure; no candidate constant helper signature or hook is transplanted.'
    commands = @(); cases = $cases; failures = @(); errors = @(); cleanup = 'NOT_ATTEMPTED'
}
function Generated([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    $owned.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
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
function Members([string]$Text, [string]$Path, [string]$Class, [string[]]$Names) {
    $root = Root $Text $Path
    $classes = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Class
    })
    if ($classes.Count -ne 1) { throw "Expected one class: $Path/$Class" }
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($classes[0].Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected one member: $Path/$Class/$name" }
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
        'QueueEnemyHit', 'HandleEnemyHit', 'DrainDeferredHostHits', 'BuildHitAck')
    'EtgMultiplayerMod.cs' = @('EnemyState', 'EnemySample', 'Magic', 'PacketSize', 'BuildPacket', 'WritePacketHeader')
    'EtgMultiplayerWorld.cs' = @('PendingEnemyPose')
}
$failed = $false
try {
    $result.sourceHead = & git -C $project rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read source HEAD.' }
    $null = & git -C $project cat-file -e "${baseline}^{commit}"
    if ($LASTEXITCODE -ne 0) { throw 'Missing fixed true baseline.' }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $mod = Product 'EtgMultiplayerMod.cs'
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
    if ((Product 'EtgMultiplayerCombat.cs').Contains('private void HandleEnemyHitAck(')) {
        $selections['EtgMultiplayerCombat.cs'] += 'HandleEnemyHitAck'
    }
    foreach ($file in $selections.Keys) {
        foreach ($piece in (Members (Product $file) "src/$file" 'EtgMultiplayerPlugin' $selections[$file])) { $pieces.Add($piece) }
    }
    if ($Control -eq 'Current' -and (Product 'EtgMultiplayerCombat.cs').Contains('EnemyHitNativePlayerKnife')) {
        foreach ($piece in (Members (Product 'EtgMultiplayerKnifeDamage.cs') 'src/EtgMultiplayerKnifeDamage.cs' `
            'EtgMultiplayerPlugin' @('EnemyHitNativePlayerKnife'))) { $pieces.Add($piece) }
    }
    foreach ($damageKind in @('LifeOrbBurst', 'InstantEffect')) {
        $constant = 'EnemyHitNativePlayer' + $damageKind
        if (-not (Product 'EtgMultiplayerCombat.cs').Contains($constant)) { continue }
        $file = if ($damageKind -eq 'LifeOrbBurst') { 'EtgMultiplayerPlayerLifeOrbBurst.cs' }
            else { 'EtgMultiplayerPlayerInstantEffectDamage.cs' }
        foreach ($piece in (Members (Product $file) "src/$file" 'EtgMultiplayerPlugin' @($constant))) {
            $pieces.Add($piece)
        }
    }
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
        $result.boundary += ' Devolver and freeze hit dependencies are non-applicable stubs; no Devolver or freeze authority coverage.'
    }
    if ($Control -eq 'Current') { $sources += Join-Path $project 'src/EtgMultiplayerEnemyGunPoseWire.cs' }
    $sources += Generated 'ProductMembers.cs' ('using System; using System.Collections.Generic; using System.Globalization; using UnityEngine;' +
        'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '} }')
    $markerText = Product 'EtgMultiplayerEnemyReplicaLifecycle.cs'
    $markerRoot = Root $markerText 'src/EtgMultiplayerEnemyReplicaLifecycle.cs'
    $marker = @($markerRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'NetworkEnemyReplica'
    })
    if ($marker.Count -ne 1) { throw 'Expected one product replica marker.' }
    $sources += Generated 'ReplicaMarker.cs' ('using UnityEngine; namespace EtgMultiplayer {' +
        (Span $markerText 'src/EtgMultiplayerEnemyReplicaLifecycle.cs' $marker[0] 'NetworkEnemyReplica') + '}')
    foreach ($file in @('EtgMultiplayerScopedNativeIterator.cs', 'EtgMultiplayerSampleHistory.cs', 'EtgMultiplayerPlayerExplosionDamage.cs', 'EtgMultiplayerProjectileWire.cs')) {
        $sources += Generated $file (Product $file)
        $spans.Add([ordered]@{file="src/$file";member='COMPLETE_FILE';control=$Control})
    }
    if ($Control -eq 'Current') { $sources += Generated 'PlayerDamageBoundaryStubs.cs' @'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
internal sealed class ReplicaRootPlayback { internal void Restore() { } }
public partial class EtgMultiplayerPlugin {
private static bool TryDescribeFreezeEffect(GameActorFreezeEffect effect, out FreezeEffectSource source) { throw new NotSupportedException("Explosion freeze sources are outside this regression fixture."); }
}
}
'@ }
    if ([regex]::Matches($mod, [regex]::Escape('InstallPlayerExplosionDamageHooks(h);')).Count -ne 1) {
        throw 'Expected one explosion installation call in selected Mod.'
    }
    if ($Control -eq 'Current') {
        if ([regex]::Matches($mod, [regex]::Escape('InstallPlayerChainLightningDamageHooks(h);')).Count -ne 1) {
            throw 'Expected one chain installation call in selected Mod.'
        }
        $sources += Generated 'PlayerChainLightningProduct.cs' (Product 'EtgMultiplayerPlayerChainLightningDamage.cs')
        $spans.Add([ordered]@{file='src/EtgMultiplayerPlayerChainLightningDamage.cs';member='COMPLETE_FILE';control=$Control})
    }
    $stubPath = Join-Path $PSScriptRoot 'PlayerExplosionDamageStubs.cs'
    $stubs = [IO.File]::ReadAllText($stubPath)
    $stubs = [regex]::Replace($stubs, 'public class GameActor : BraveBehaviour\s*\{',
        'public class GameActor : BraveBehaviour { public KnockbackDoer knockbackDoer;')
    $stubRoot = Root $stubs $stubPath
    $actor = @($stubRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'AIActor'
    })
    if ($actor.Count -ne 1) { throw 'Expected one shared AIActor model.' }
    $property = @($actor[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'HasBeenEngaged' })
    if ($property.Count -ne 1) { throw 'Expected one shared engagement model property.' }
    $stubs = $stubs.Remove($property[0].Span.Start, $property[0].Span.Length)
    $replacements = [ordered]@{
        'public struct Vector2' = 'public partial struct Vector2'
        'public class AIActor : GameActor' = 'public partial class AIActor : GameActor'
        'public class PlayerController : GameActor' = 'public partial class PlayerController : GameActor'
        'public class HealthHaver : BraveBehaviour' = 'public partial class HealthHaver : BraveBehaviour'
        'public static class StaticReferenceManager' = 'public static partial class StaticReferenceManager'
        'public class GameManager' = 'public class GameManager : MonoBehaviour'
    }
    foreach ($old in $replacements.Keys) {
        if ([regex]::Matches($stubs, [regex]::Escape($old)).Count -ne 1) { throw "Shared model declaration changed: $old" }
        $stubs = $stubs.Replace($old, $replacements[$old])
    }
    $sources += Generated 'SharedExplosionModel.cs' $stubs
    $sources += Generated 'PlayerChainLightningDamageFixture.cs' ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerChainLightningDamageFixture.cs')))
    $nativePath = Join-Path $NativeRoot 'AIActor.cs'
    $nativeMembers = Members ([IO.File]::ReadAllText($nativePath)) $nativePath 'AIActor' @('m_hasBeenEngaged', 'HasBeenEngaged')
    $sources += Generated 'NativeEngagement.cs' ('public partial class AIActor {' + ($nativeMembers -join "`n") + '}')
    $nativePath = Join-Path $NativeRoot 'ChainLightningModifier.cs'
    $nativeMembers = Members ([IO.File]::ReadAllText($nativePath)) $nativePath 'ChainLightningModifier' @(
        'damageTypes', 'damagePerHit', 'damageCooldown', 'DamagesPlayers', 'DamagesEnemies', 'm_damagedEnemies',
        'HandleDamageCooldown', 'ApplyLinearDamage')
    $sources += Generated 'NativeChainLightning.cs' ('using System; using System.Collections; using System.Collections.Generic; using UnityEngine;' +
        'public class ChainLightningModifier : BraveBehaviour {' + ($nativeMembers -join "`n") + '}')
    $nativePath = Join-Path $NativeRoot 'BraveUtility.cs'
    $nativeMembers = Members ([IO.File]::ReadAllText($nativePath)) $nativePath 'BraveUtility' @('LineIntersectsAABB', 'LineIntersectsLine')
    $sources += Generated 'NativeGeometry.cs' ('using UnityEngine; public static class BraveUtility {' + ($nativeMembers -join "`n") + '}')
    $nativePath = Join-Path $NativeRoot 'Exploder.cs'
    $nativeMembers = Members ([IO.File]::ReadAllText($nativePath)) $nativePath 'Exploder' @('OnExplosionTriggered', 'Explode', 'DoDefaultExplosion', 'DoExplode', 'HandleExplosion')
    $sources += Generated 'NativeExploder.cs' (@'
using System; using System.Collections; using System.Collections.Generic; using Dungeonator; using UnityEngine;
public class Exploder : MonoBehaviour {
'@ + ($nativeMembers -join "`n") + @'
private IEnumerator HandleCurrentExplosionNotification(float time) { yield break; }
private IEnumerator HandleBulletDeletionFrames(Vector3 center, float radius, float duration) { yield break; }
private static bool IsPlayerBlockedByWall(PlayerController player, Vector3 position) { return false; }
public static void DoRadialPush(Vector3 position, float force, float radius) { }
public static void DoDistortionWave(Vector3 position, float intensity, float radius, float maximum, float duration) { }
}
'@)
    $nativePath = Join-Path $NativeRoot 'ExplosiveModifier.cs'
    $sources += Generated 'NativeExplosiveModifier.cs' ([IO.File]::ReadAllText($nativePath))
    $spans.Add([ordered]@{file=$nativePath;member='COMPLETE_FILE'})
    $nativePath = Join-Path $NativeRoot 'CerebralBoreProjectile.cs'
    $nativeMembers = Members ([IO.File]::ReadAllText($nativePath)) $nativePath 'CerebralBoreProjectile' @('explosionData', 'boreTime', 'boreCurve',
        'm_targetEnemy', 'm_hasExploded', 'm_elapsedBore', 'HandleBoring', 'OnDestroy')
    $sources += Generated 'NativeCerebralBore.cs' ('using UnityEngine; public class CerebralBoreProjectile : Projectile {' + ($nativeMembers -join "`n") + '}')
    $libraries = @()
    foreach ($file in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $path = Join-Path $Out $file; $owned.Add($path)
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $file) -Destination $path
        $libraries += $path
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp7_2)
    foreach ($path in $sources) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $options, $path, [Text.Encoding]::UTF8))
    }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    $referencePaths = @(@('mscorlib.dll', 'System.dll', 'System.Core.dll') | ForEach-Object { Join-Path $framework $_ }) + $libraries
    foreach ($path in $referencePaths) { $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)) }
    $compileOptions = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
        [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName('EtgMultiplayer.EtgMultiplayerPlugin')
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('PlayerChainLightningFixture', $trees.ToArray(), $references.ToArray(), $compileOptions)
    $exe = Join-Path $Out 'PlayerChainLightningFixture.exe'; $owned.Add($exe)
    $result.commands += [ordered]@{program='Roslyn.Emit';sources=$sources;references=$referencePaths}
    $stream = [IO.File]::Create($exe)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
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
    $summary = @($lines | Where-Object { $_ -match '^PLAYER_CHAIN_LIGHTNING ' })
    if ($summary.Count -ne 1 -or $summary[0] -notmatch '^PLAYER_CHAIN_LIGHTNING cases=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false$') {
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
            throw 'Baseline did not produce the exact expected assertion types/messages and passing controls.'
        }
        $result.status = 'EXPECTED_PRODUCT_REGRESSION'
    } else {
        if ($result.testExit -ne 0 -or $result.failures.Count -ne 0) { throw 'Current fixture failed.' }
        $result.status = 'PASS_OFFLINE_NOT_NATIVE'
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
                foreach ($path in $owned) { if ($item.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $uses = $true; break } }
            }
            $item.ProcessId -ne $PID -and $uses
        })
        if ($live.Count) { throw 'Live process consumes generated inputs.' }
        $remove = [Collections.Generic.List[string]]::new()
        foreach ($path in $owned) {
            $absolute = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($absolute) -ine $Out) { throw 'Cleanup path escaped output.' }
            if (-not (Test-Path -LiteralPath $absolute)) { continue }
            $item = Get-Item -LiteralPath $absolute -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Generated input changed kind.' }
            if ((Get-Acl -LiteralPath $absolute).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) { throw 'Generated input owner changed.' }
            $remove.Add($absolute)
        }
        foreach ($path in $remove) { Remove-Item -LiteralPath $path }
        $result.cleanup = 'REMOVED_OWNED_SOURCE_EXE_DLL_COPIES; RETAINED_LOGS_SPANS_RESULT'
    } catch { $failed = $true; $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    if ($canWrite) {
        $spans | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
        $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    }
    $result | ConvertTo-Json -Depth 7
}
if ($failed) { throw 'Player chain lightning execution or cleanup failed; inspect retained result/logs.' }
