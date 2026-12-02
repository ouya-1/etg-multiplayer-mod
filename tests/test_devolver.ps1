#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'missing-install', 'missing-transpiler', 'early-send', 'missing-deferred',
        'lethal-first', 'post-erasure-ack', 'fake-zero-damage', 'missing-finalizer', 'erasure-counted',
        'blue-radius', 'blue-host', 'blue-ack')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$sourceRoot = [IO.Path]::GetFullPath($SourceDirectory)
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot) { throw 'Output must be a fresh direct TEMP child.' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists.' }
function Assert-OutputPath {
    $cursor = [IO.DirectoryInfo]::new($output)
    while ($null -ne $cursor) {
        if ($cursor.Exists -and ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($cursor.FullName)"
        }
        $cursor = $cursor.Parent
    }
}
Assert-OutputPath
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
Write-Output "DEVOLVER_OUTPUT=$output"
$core = Join-Path $GameDirectory 'BepInEx/core'
$nativeRoot = Join-Path $GameDirectory 'multiplayer_mod/decompiled'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$executable = Join-Path $output 'DevolverTests.exe'
$scratch = [Collections.Generic.List[string]]::new()
$scratch.Add($executable)
$result = [ordered]@{
    status = 'INCOMPLETE'; negativeControl = $NegativeControl; compileExit = $null; testExit = $null
    cleanup = 'NOT_RUN'; nativeUnityExecution = $false; window = 'NOT_USED'
    boundary = 'Complete native DevolverModifier/DevolverTier; native Projectile.HandleDamage/HandleDelayedDamage, AIActor.Transmogrify/EraseFromExistence and HealthHaver.IsVulnerable execute verbatim. Real production Combat installer, Harmony transpiler, Devolver, send/receive/deferred/retry/ACK and Mod IsCompletePacket entry plus 0x20 switch section execute. Collision/beam traversal, Unity objects, random input, coroutine scheduling, health sink, reward/spawn sinks, stats storage and transport are CLR fixtures. No game/Unity, real reward contents, physics, pixels or full plugin build claim.'
}
function Members([string]$text, [string]$class, [string[]]$names) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $ownerNode = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $class
    })
    if ($ownerNode.Count -ne 1) { throw "Missing unique class $class" }
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $names) {
        $found = @($ownerNode[0].Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            } else { $_.Identifier.ValueText -ceq $name }
        })
        if ($found.Count -ne 1) { throw "Missing unique member $class.$name" }
        if ($seen.Add($found[0].Span.Start)) { $found[0].ToFullString() }
    }
}
function Product([string]$name) { [IO.File]::ReadAllText((Join-Path $sourceRoot $name)) }
function Generated([string]$name, [string]$text) {
    $path = Join-Path $output $name
    $scratch.Add($path)
    [IO.File]::WriteAllText($path, $text)
    $path
}
function Mutate([string]$text, [string]$anchor, [string]$replacement) {
    if ([regex]::Matches($text, [regex]::Escape($anchor)).Count -ne 1) { throw 'Mutation anchor missing or ambiguous.' }
    $text.Replace($anchor, $replacement)
}
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $combat = Product 'EtgMultiplayerCombat.cs'
    $devolver = Product 'EtgMultiplayerDevolver.cs'
    $result.boundary += ' Freeze, stun, health/fire, explosion-freeze and Wolf hit dependencies and installers are non-applicable stubs; healthEffectDamageSlot stays null. Health/Fire types preserve native inheritance for scope eligibility only, and BehaviorSpeculator.Stun(float,bool) is a signature-only boundary. No freeze/stun/health/fire/Wolf authority, DOT ownership, kind-3 through kind-8 action or 0x2C-0x33 packet coverage.'
    $result.boundary += ' Production shadow/rescue guards and stats deadline run against enemy targets; player trap rescue proximity is outside the fixture.'
    $expected = ''
    switch ($NegativeControl) {
        'missing-install' {
            $combat = Mutate $combat 'InstallDevolverHooks(harmony);' ''
            $expected = 'FAIL first request carries selected native target'
        }
        'missing-transpiler' {
            $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($devolver).GetRoot()
            $install = @($root.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
                $_.ToString().Contains('typeof(DevolverModifier), "HandleHitEnemy"')
            })
            if ($install.Count -ne 1) { throw 'Missing unique transpiler installation.' }
            $devolver = Mutate $devolver $install[0].ToString() ''
            $expected = 'FAIL first request carries selected native target'
        }
        'early-send' {
            $combat = Mutate $combat "if (!HoldPlayerExplosionHit(id, packet, pending) && !HoldWolfHit(id, packet, pending)`n                && !HoldDevolverHit(id, packet, pending))" '{ HoldPlayerExplosionHit(id, packet, pending); HoldWolfHit(id, packet, pending); HoldDevolverHit(id, packet, pending); }'
            $expected = 'FAIL first send follows complete native callback list'
        }
        'missing-deferred' {
            $combat = Mutate $combat 'deferred.devolverTargets = devolverTargets;' 'deferred.devolverTargets = null;'
            $expected = 'FAIL deferred request transforms once'
        }
        'lethal-first' {
            $combat = Mutate $combat 'ApplyRemoteDevolver(enemy.actor, devolverTargets, connection.assignedSlot);' ''
            $combat = Mutate $combat 'preHitHealth = before;' 'preHitHealth = before; ApplyRemoteDevolver(enemy.actor, devolverTargets, connection.assignedSlot);'
            $expected = 'FAIL lethal direct hit never transforms'
        }
        'post-erasure-ack' {
            $combat = Mutate $combat 'ApplyRemoteDevolver(enemy.actor, devolverTargets, connection.assignedSlot);' 'ApplyRemoteDevolver(enemy.actor, devolverTargets, connection.assignedSlot); remaining = health.GetCurrentHealth(); applied = Mathf.Max(0f, before - remaining);'
            $expected = 'FAIL ACK retains direct damage and pre-erasure remaining'
        }
        'fake-zero-damage' {
            $combat = Mutate $combat 'if (damage > 0f || (!nativeDevolver && !nativeFreeze && !explosionFreeze && !nativeWolf)) ApplyRemoteEnemyDamage' 'ApplyRemoteEnemyDamage'
            $expected = 'FAIL zero damage effect makes no direct ApplyDamage call'
        }
        'missing-finalizer' {
            $devolver = Mutate $devolver 'plugin.devolverScope = scope.previous;' ''
            $expected = 'FAIL exception finalizer restores previous scope'
        }
        'erasure-counted' {
            $combat = Mutate $combat 'if (observation.devolverErasure) return;' ''
            $expected = 'FAIL player and room damage exclude native erasure'
        }
        'blue-radius' { $expected = 'FAIL Blue client sends only strict inside replica' }
        'blue-host' { $expected = 'FAIL Blue host attributes PrimaryPlayer damage to slot zero' }
        'blue-ack' { $expected = 'FAIL Blue deferred applies empty source and native damage' }
    }
    $names = @('MsgEnemyHit','MsgEnemyHitAck','pendingEnemyHits','pendingEnemyHitsDroppedNoSession',
        'NativeCombatOwner','nativeCombatOwner','NativeCombatOwnerSlot','nativeCombatDeathOwners',
        'hostHitRequestsReceived','hostHitUnexplainedLast','preHitHealth','hostHitEnemyDead','hitHistories',
        'nextHitSequence','applyingHitSlot','applyingEffectAttributionSlot','landingRemoteHit','applyingEffectSlot',
        'effectCauseSlot','effectCauseUntil','enemyHitsReported','enemyHitsApplied','appliedHitOrdinal',
        'HostHitsPerFrameInline','HostHitsPerFrameDrain','HostHitQueueCapacity','HostHitQueueCapacityPerConnection',
        'deferredHostHitQueues','deferredHostHitCount','deferredHostHitCursor','hostHitsQueueRejected',
        'hostHitsDeferred','hostHitsAppliedDeferred','hostHitsQueueMax','hostHitsInlineOverflow',
        'DeferredHostHitQueue','DeferredHitQueueFor','DequeueFairHit','DeferredHostHit','PendingEnemyHit',
        'hostHitBudget','HitHistory','DamageObservation','InstallCombatHooks','NetworkDamagePrefix',
        'NetworkDamagePostfix','BeforeEnemyDamage','TryFindEnemy','QueueEnemyHit','HandleEnemyHit',
        'DrainDeferredHostHits','BuildHitAck','HandleEnemyHitAck','TickCombat','statsTimer','StatsSnapshotSeconds','MarkStatsBroadcastDirty',
        'damagePostfixCalls','damagePostfixLastSeen','hostAttributionSlot','hostAttributionTotal',
        'hostAttributionLast','worldUnknownDamage','worldUnknownDamageEvents','effectAttributedDamage',
        'effectAttributedDamageEvents','statsRevision','PlayerRunStats','runStats','participantHistory',
        'NoteEnemyDeathCredit','FindRecordedParticipant','RecordRoomHit','RoomShareFor','RoomShareHash','RoomLedgerShare',
        'RoomLedgerEntry','roomLedger','roomLedgerOrder','roomLedgerEvents','RoomLedgerKey','RoomLedgerFor',
        'recordedRoomDeathBodies','recordedRoomDeathFloor','RecordEnemyRoomDeath','RecordRoomKill')
    $pieces = @(Members $combat 'EtgMultiplayerPlugin' $names)
    $pieces += Members (Product 'EtgMultiplayerBlackHoleAuthority.cs') 'EtgMultiplayerPlugin' @('EnemyHitBlackHoleNova')
    $pieces += Members (Product 'EtgMultiplayerInstantSingle.cs') 'EtgMultiplayerPlugin' @('EnemyHitInstantSingle')
    $pieces += Members (Product 'EtgMultiplayerShadowPlayer.cs') 'EtgMultiplayerPlugin' @('ShadowPlayerSuppressesDamage',
        'ShadowPlayerActorName','shadowPlayerSet','shadowActionDepth','shadowEffectDepth','IsShadowPlayer')
    $pieces += Members (Product 'EtgMultiplayerEnvironment.cs') 'EtgMultiplayerPlugin' @('ShouldSuppressTrapDamageForRescue')
    $mod = Product 'EtgMultiplayerMod.cs'
    $pieces += Members $mod 'EtgMultiplayerPlugin' @('Magic','PacketSize','BuildPacket','WritePacketHeader','PluginVersion')
    foreach ($selection in @(
        @('EtgMultiplayerRollDamage.cs','EnemyHitNativePlayerRoll','EnemyHitNativePlayerFrozenRoll','ApplyRemoteEnemyDamage'),
        @('EtgMultiplayerSwordDamage.cs','EnemyHitNativePlayerSword'),
        @('EtgMultiplayerKnifeDamage.cs','EnemyHitNativePlayerKnife'),
        @('EtgMultiplayerPlayerExplosionDamage.cs','EnemyHitNativePlayerExplosion'),
        @('EtgMultiplayerPlayerChainLightningDamage.cs','EnemyHitNativePlayerChainLightning'),
        @('EtgMultiplayerPlayerLifeOrbBurst.cs','EnemyHitNativePlayerLifeOrbBurst'),
        @('EtgMultiplayerPlayerInstantEffectDamage.cs','EnemyHitNativePlayerInstantEffect'),
        @('EtgMultiplayerPlayerProjectileTargets.cs','PlayerReplicaRoomTargets'))) {
        $pieces += Members (Product $selection[0]) 'EtgMultiplayerPlugin' $selection[1..($selection.Length - 1)]
    }
    $modRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($mod).GetRoot()
    $packetMethod = @($modRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'IsCompletePacket'
    })[0]
    $packetSwitch = @($packetMethod.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] })[0]
    $hitSection = @($packetSwitch.Sections | Where-Object { $_.Labels.ToString() -ceq 'case MsgEnemyHit:' })
    if ($hitSection.Count -ne 1) { throw 'Missing unique actual MsgEnemyHit shape section.' }
    $pieces += 'private static bool IsCompletePacket(byte[] data) {' + $packetMethod.Body.Statements[0].ToFullString() +
        'switch (data[4]) {' + $hitSection[0].ToFullString() + ' default: return false; }}'
    $sources = @()
    $sources += Join-Path $PSScriptRoot 'NonFreezeHitStubs.cs'
    $sources += Join-Path $PSScriptRoot 'NonExplosionFreezeStubs.cs'
    $sources += Generated 'DevolverHealthBoundary.cs' 'public class GameActorHealthEffect { } public class GameActorFireEffect : GameActorHealthEffect { }'
    $combatText = 'using System; using System.Collections.Generic; using System.Globalization; using System.Reflection; using UnityEngine; using HarmonyLib; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '}}'
    if ($NegativeControl -eq 'blue-ack') {
        $combatText = $combatText.Replace('nativeBlueGuonOrbital ? string.Empty', 'nativeBlueGuonOrbital ? "etgm-player"')
    }
    $sources += Generated 'DevolverCombat.cs' $combatText
    $sources += Generated 'DevolverProduct.cs' $devolver
    $orbital = Product 'EtgMultiplayerPlayerOrbitalDamage.cs'
    if ($NegativeControl -eq 'blue-radius') {
        $orbital = Mutate $orbital 'if (offset.sqrMagnitude >= squaredRadius) continue;' 'if (offset.sqrMagnitude > squaredRadius) continue;'
    }
    if ($NegativeControl -eq 'blue-host') {
        $orbital = Mutate $orbital 'plugin.applyingHitSlot = 0;' 'plugin.applyingHitSlot = 1;'
    }
    $sources += Generated 'BlueGuonProduct.cs' $orbital
    $sources += Join-Path $sourceRoot 'EtgMultiplayerProjectileWire.cs'
    $wire = Members (Product 'EtgMultiplayerProtocol.cs') 'WireProtocol' @('Revision','CompatibilityRevision','MaxInnerPayload','DatagramBudget','EnvelopeSize')
    $sources += Generated 'DevolverWire.cs' ('namespace EtgMultiplayer { public static class WireProtocol {' + ($wire -join "`n") + '}}')
    foreach ($selection in @(
        @('Projectile','CanTransmogrify','HandleDamageResult','HandleDamage','HandleDelayedDamage'),
        @('AIActor','Transmogrify','EraseFromExistence'),
        @('HealthHaver','IsVulnerable'))) {
        $class = $selection[0]
        $native = [IO.File]::ReadAllText((Join-Path $nativeRoot ($class + '.cs')))
        $members = Members $native $class $selection[1..($selection.Length - 1)]
        $sources += Generated ("DevolverNative$class.cs") ('using System; using System.Collections; using System.Collections.Generic; using UnityEngine; public partial class ' + $class + ' {' + ($members -join "`n") + '}')
    }
    $sources += Join-Path $nativeRoot 'DevolverModifier.cs'
    $sources += Join-Path $nativeRoot 'DevolverTier.cs'
    $sources += Join-Path $PSScriptRoot 'DevolverTests.cs'
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    foreach ($name in @('mscorlib.dll','System.dll','System.Core.dll')) {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework $name)))
    }
    $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $core '0Harmony.dll')))
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    foreach ($path in $sources) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path),
            [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default, $path))
    }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('DevolverTests', $trees.ToArray(), $references.ToArray(), $options)
    $stream = [IO.File]::Create($executable)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
    $result.compileExit = if ($emitted.Success) { 0 } else { 1 }
    $emitted.Diagnostics | ForEach-Object ToString | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'Devolver fixture compilation failed; see compile.log.' }
    $testOutput = @(& $executable $core 2>&1)
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
    if (-not ($testOutput -match '^DEVOLVER checks=')) { throw 'Missing completed fixture summary.' }
    if ($NegativeControl -ne 'none') {
        if ($result.testExit -ne 1 -or -not ($testOutput -contains $expected)) { throw 'Negative control escaped its intended assertion.' }
        $result.status = 'NEGATIVE_CONTROL_REFUTED'
    } else {
        if ($result.testExit -ne 0) { throw 'Devolver fixture failed; see test.log.' }
        $result.status = 'PASS_OFFLINE_ONLY'
    }
}
catch { $result.status = 'FAILED'; $result.failure = $_.Exception.Message; throw }
finally {
    try {
        Assert-OutputPath
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.Contains($output)))
        })
        if ($consumers.Count) { throw 'Output has active consumers.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Scratch outside output.' }
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        }
        $result.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    }
    catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
