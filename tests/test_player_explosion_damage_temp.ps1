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
$cases = @('modifier-inline-ack', 'modifier-deferred-ack', 'bore-completion-source', 'bore-destroy-source',
    'matter-antimatter-source', 'matter-antimatter-nonlocal-control',
    'destroyed-source-delayed', 'callback-nested-isolation', 'boss-native-damage', 'ordinary-hit-control',
    'snapshot-live-engaged-order', 'snapshot-pending-engaged', 'native-unengaged-control',
    'native-selection-controls', 'host-explosion-inline-eligibility', 'host-explosion-deferred-eligibility',
    'host-unengaged-and-ordinary-gates', 'deferred-engaged-recheck', 'host-native-invulnerability',
    'source-session-floor-player-expiry', 'host-and-other-owner-control', 'iterator-exception-restores-source',
    'default-explosion-factory', 'source-il-labels-and-stack')
$baselineAssertions = [ordered]@{
    'modifier-inline-ack' = 'native local explosion did not queue its damage request'
    'modifier-deferred-ack' = 'native local explosion did not queue its damage request'
    'bore-completion-source' = 'Bore completion did not retain ordinary hit plus explosion'
    'bore-destroy-source' = 'Bore OnDestroy did not bind the local explosion source'
    'matter-antimatter-source' = 'Matter/Antimatter OnPreCollision is not wired to the local explosion source'
    'destroyed-source-delayed' = 'destroyed projectile lost delayed local explosion provenance'
    'callback-nested-isolation' = 'outer source was not restored after unrelated nested explosion'
    'boss-native-damage' = 'Boss explosion damage did not reach QueueEnemyHit'
    'snapshot-live-engaged-order' = 'engaged bit did not reach the live replica marker'
    'snapshot-pending-engaged' = 'pending true engaged pose did not reach marker without setter'
    'host-explosion-inline-eligibility' = 'host explosion incorrectly used ordinary hit eligibility'
    'host-explosion-deferred-eligibility' = 'host explosion incorrectly used ordinary hit eligibility'
    'host-unengaged-and-ordinary-gates' = 'host accepted unengaged explosion'
    'deferred-engaged-recheck' = 'deferred explosion ignored current engagement'
    'default-explosion-factory' = 'default explosion factory did not consume the local pending source'
    'source-il-labels-and-stack' = 'player explosion source transpiler is absent'
}
$result = [ordered]@{
    issue = 1104; status = 'INCOMPLETE'; control = $Control; sourceHead = $null; baseline = '2fe41037'
    sourceMode = $(if ($Control -eq 'Baseline') { 'TRUE_BASELINE_GIT_SHOW' } else { 'CURRENT_WORKTREE_FILES' })
    nativeUnity = $false; window = 'NOT_USED'; compileSuccess = $false; testExit = $null
    compileOnly = [bool]$CompileOnly
    boundary = 'Complete native Exploder.HandleExplosion iterator and actual Explode/DoDefaultExplosion/DoExplode, complete ExplosiveModifier, actual CerebralBore HandleBoring/OnDestroy and their used fields extracted to TEMP. Actual Harmony source/factory/MoveNext hooks and actual product BeforeEnemyDamage/QueueEnemyHit/inline/deferred/dedup/ACK plus sender/decoder/pending adoption. Unity objects, scheduler, geometry math, HealthHaver.ApplyDamage health effects, unrelated environment/Goop/force/audio, transport wrapping/sending and connection admission are explicit CLR boundaries. No in-game native, pixels, physical transport, full plugin build, run-scope cross-floor or complete explosion synchronization claim.'
    baselineAdaptation = 'No product replacements. Missing new installer is not invoked; marker fields are accessed reflectively so the empty baseline marker compiles. Actual baseline NetworkDamagePrefix calls its original required signature. No direct test call to BeforeEnemyDamage or QueueEnemyHit.'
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
    $text = & git -C $project show "$($result.baseline):src/$Name"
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
    'EtgMultiplayerMod.cs' = @('EnemyState', 'EnemySample', 'GetEnemySample', 'IsEnemySampleNewer', 'HandleEnemySnap',
        'BroadcastEnemySnapshotChunk', 'Magic', 'PacketSize', 'EnemySnapshotRecordSize', 'MsgEnemySnap',
        'EnemySnapFlagFlip', 'EnemySnapFlagHittable', 'EnemySnapFlagVisible', 'EnemySnapFlagGunHidden',
        'EnemySnapFlagHandHidden', 'EnemySnapFlagGone', 'EnemySnapFlagInactive', 'EnemySnapDefinedFlags',
        'BuildPacket', 'WritePacketHeader')
    'EtgMultiplayerWorld.cs' = @('PendingEnemyPose', 'MaxPendingEnemyPoses', 'MaxMissingEnemyIds')
    'EtgMultiplayerIdentity.cs' = @('ProtocolRevision')
}
$failed = $false
try {
    $result.sourceHead = & git -C $project rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read source HEAD.' }
    $result.baseline = & git -C $project rev-parse --verify '2fe41037^{commit}'
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve fixed true baseline.' }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $mod = Product 'EtgMultiplayerMod.cs'
    $pieces = [Collections.Generic.List[string]]::new()
    if ((Product 'EtgMultiplayerCombat.cs').Contains('EnemyHitNativePlayerSword')) {
        $selections['EtgMultiplayerSwordDamage.cs'] = @('EnemyHitNativePlayerSword')
    }
    if ($Control -eq 'Current') {
        $selections['EtgMultiplayerRollDamage.cs'] = @('EnemyHitNativePlayerRoll', 'EnemyHitNativePlayerFrozenRoll', 'ApplyRemoteEnemyDamage')
        $selections['EtgMultiplayerDevolver.cs'] = @('DevolverHit')
        $selections['EtgMultiplayerMod.cs'] += @('ApplyEnemySnapSample', 'ApplyPendingEnemyPoseAfterSpawn')
        $pieces.Add('private static bool TryDescribeFreezeEffect(GameActorFreezeEffect effect, out FreezeEffectSource source) { throw new NotSupportedException("Freeze sources are outside the direct explosion damage regression fixture."); }')
    }
    if ((Product 'EtgMultiplayerCombat.cs').Contains('private int applyingEffectAttributionSlot')) {
        $selections['EtgMultiplayerCombat.cs'] += 'applyingEffectAttributionSlot'
    }
    if ($Control -eq 'Current') { $selections['EtgMultiplayerMod.cs'] += 'EnemySnapFlagEngaged' }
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
    if ((Product 'EtgMultiplayerCombat.cs').Contains('EnemyHitNativePlayerChainLightning')) {
        $chainProduct = Product 'EtgMultiplayerPlayerChainLightningDamage.cs'
        foreach ($piece in (Members $chainProduct 'src/EtgMultiplayerPlayerChainLightningDamage.cs' 'EtgMultiplayerPlugin' @('EnemyHitNativePlayerChainLightning'))) {
            $pieces.Add($piece)
        }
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
    if ($Control -eq 'Current') {
        $pieces.Add('private void AdoptFixturePose(int id, EnemyState state) { ApplyPendingEnemyPoseAfterSpawn(id, state, state.actor.gameObject); }')
    } else {
        $pending = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            $_.Condition.ToString() -ceq 'pendingEnemyPoses.TryGetValue(id, out pose)'
        })
        if ($pending.Count -ne 1) { throw 'Expected one actual pending-spawn adoption block.' }
        $pendingBody = Span $mod 'src/EtgMultiplayerMod.cs' $pending[0].Statement 'pending-spawn-body'
        $pendingCondition = Span $mod 'src/EtgMultiplayerMod.cs' $pending[0].Condition 'pending-spawn-condition'
        $pieces.Add('private void AdoptFixturePose(int id, EnemyState st) { var go = st.actor.gameObject; PendingEnemyPose pose; if (' +
            $pendingCondition + ') ' + $pendingBody + ' }')
    }
    $acks = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'type == MsgEnemyHitAck'
    })
    if ($acks.Count -ne 1) { throw 'Expected one actual ACK dispatch block.' }
    $pieces.Add('private void ReceiveFixtureAck(byte[] data) ' + (Span $mod 'src/EtgMultiplayerMod.cs' $acks[0].Statement 'ACK-dispatch-body'))
    $sources = @()
    if ($Control -eq 'Current') {
        $sources += Join-Path $PSScriptRoot 'NonDevolverCombatStubs.cs'
        $sources += Join-Path $PSScriptRoot 'NonFreezeHitStubs.cs'
        $result.boundary += ' Devolver, freeze, stun and Wolf hit dependencies are non-applicable stubs. GameActor.ApplyEffect has the native three-argument signature but rejects execution. Only direct explosion damage and ordinary 32-byte hits are covered; no explosion freeze, effect-only request, extended 0x04 packet admission, status or Wolf authority coverage.'
    }
    if ($Control -eq 'Current') {
        $sources += Join-Path $project 'src/EtgMultiplayerEnemyGunPoseWire.cs'
        $sources += Join-Path $project 'src/EtgMultiplayerProjectileWire.cs'
        $pieces.Add('private static EnemyGunPose SampleAuthorityWeaponRenderBits(AIActor actor, out bool gun, out bool hand) { gun = hand = true; return new EnemyGunPose(); }')
    }
    else { $pieces.Add('private static void SampleAuthorityWeaponRenderBits(AIActor actor, out bool gun, out bool hand) { gun = hand = true; }') }
    $sources += Generated 'ProductMembers.cs' ('using System; using System.Collections.Generic; using System.Globalization; using UnityEngine;' +
        'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '} }')
    $markerText = Product 'EtgMultiplayerEnemyReplicaLifecycle.cs'
    $markerRoot = Root $markerText 'src/EtgMultiplayerEnemyReplicaLifecycle.cs'
    $marker = @($markerRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'NetworkEnemyReplica'
    })
    if ($marker.Count -ne 1) { throw 'Expected one product replica marker.' }
    $sources += Generated 'ReplicaMarker.cs' ('using UnityEngine; namespace EtgMultiplayer { public class ReplicaRootPlayback { public void Restore() { } } ' +
        (Span $markerText 'src/EtgMultiplayerEnemyReplicaLifecycle.cs' $marker[0] 'NetworkEnemyReplica') + '}')
    $revision = Members (Product 'EtgMultiplayerProtocol.cs') 'src/EtgMultiplayerProtocol.cs' 'WireProtocol' @('Revision')
    $sources += Generated 'ProtocolRevision.cs' ('namespace EtgMultiplayer { public static class WireProtocol {' + ($revision -join "`n") + '} }')
    foreach ($file in @('EtgMultiplayerScopedNativeIterator.cs', 'EtgMultiplayerSampleHistory.cs')) {
        $sources += Generated $file (Product $file)
    }
    if ($Control -eq 'Current') {
        if ([regex]::Matches($mod, [regex]::Escape('InstallPlayerExplosionDamageHooks(h);')).Count -ne 1) {
            throw 'Expected one product installation call in Mod.'
        }
        $sources += Generated 'PlayerExplosionProduct.cs' (Product 'EtgMultiplayerPlayerExplosionDamage.cs')
    }
    foreach ($file in @('PlayerExplosionDamageStubs.cs', 'PlayerExplosionDamageTests.cs')) {
        $fixtureText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot $file))
        if ($file -eq 'PlayerExplosionDamageStubs.cs') {
            $fixtureText = [regex]::Replace($fixtureText, 'public class GameActor : BraveBehaviour\s*\{',
                'public class GameActor : BraveBehaviour { public KnockbackDoer knockbackDoer;')
            $fixtureText = $fixtureText.Replace('public bool nativeEngaged, IsGone, UniquePlayerTargetFlag;',
                'public bool IsNormalEnemy = true; public bool nativeEngaged, IsGone, UniquePlayerTargetFlag;')
        }
        $sources += Generated $file $fixtureText
    }
    $nativePath = Join-Path $NativeRoot 'Exploder.cs'
    $native = [IO.File]::ReadAllText($nativePath)
    $nativeMembers = Members $native $nativePath 'Exploder' @('OnExplosionTriggered', 'Explode', 'DoDefaultExplosion', 'DoExplode', 'HandleExplosion')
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
    $native = [IO.File]::ReadAllText($nativePath)
    $nativeMembers = Members $native $nativePath 'CerebralBoreProjectile' @('explosionData', 'boreTime', 'boreCurve',
        'm_targetEnemy', 'm_hasExploded', 'm_elapsedBore', 'HandleBoring', 'OnDestroy')
    $sources += Generated 'NativeCerebralBore.cs' ('using UnityEngine; public class CerebralBoreProjectile : Projectile {' +
        ($nativeMembers -join "`n") + '}')
    $libraries = @()
    foreach ($file in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $path = Join-Path $Out $file
        $owned.Add($path)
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
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('PlayerExplosionTests', $trees.ToArray(), $references.ToArray(), $compileOptions)
    $exe = Join-Path $Out 'PlayerExplosionTests.exe'
    $owned.Add($exe)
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
    $summary = @($lines | Where-Object { $_ -match '^PLAYER_EXPLOSION ' })
    if ($summary.Count -ne 1 -or $summary[0] -notmatch '^PLAYER_EXPLOSION cases=(\d+) failures=(\d+) errors=(\d+) nativeUnity=false$') {
        throw 'Missing complete fixture summary.'
    }
    $counts = @([int]$Matches[1], [int]$Matches[2], [int]$Matches[3])
    $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
    $actualCases = @($outcomes | ForEach-Object {
        if ($_ -match '^(?:PASS|FAIL|ERROR) (\S+)') { $Matches[1] } else { '' }
    })
    $result.failures = @($outcomes | Where-Object { $_ -match '^FAIL ' })
    $result.errors = @($outcomes | Where-Object { $_ -match '^ERROR ' })
    if ($counts[0] -ne $cases.Count -or $outcomes.Count -ne $cases.Count -or
        @(Compare-Object ($cases | Sort-Object) ($actualCases | Sort-Object) -CaseSensitive).Count -ne 0 -or
        $counts[1] -ne $result.failures.Count -or $counts[2] -ne $result.errors.Count -or $counts[2] -ne 0) {
        throw 'Incomplete cases or unexpected runtime error; not a negative control.'
    }
    if ($Control -eq 'Baseline') {
        $expected = @($baselineAssertions.Keys | ForEach-Object {
            'FAIL ' + $_ + ' | EtgMultiplayer.EtgMultiplayerPlugin+FixtureAssertion | ' + $baselineAssertions[$_]
        })
        $actual = @($lines | Where-Object { $_ -match '^FAIL ' })
        $missing = @($expected | Where-Object { $actual -cnotcontains $_ })
        $unexpected = @($actual | Where-Object { $expected -cnotcontains $_ })
        if ($result.testExit -ne 1 -or $missing.Count -ne 0 -or $unexpected.Count -ne 0) {
            $detail = 'Baseline did not produce the exact expected assertion types/messages and passing controls. missing='
            $detail += ($missing -join ' || ') + ' unexpected=' + ($unexpected -join ' || ')
            throw $detail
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
if ($failed) { throw 'Player explosion execution or cleanup failed; inspect retained result/logs.' }
