#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$DevolverFixturePath = (Join-Path $PSScriptRoot 'DevolverTests.cs'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none','missing-hook','lost-amount','lost-partial','missing-deferred','local-apply','reverse-order','probability','beam-lethal','lost-thaw-owner','missing-destroy-cleanup','missing-derived-hook')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$sourceRoot = [IO.Path]::GetFullPath($SourceDirectory)
$devolverFixture = [IO.Path]::GetFullPath($DevolverFixturePath)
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
Write-Output "FREEZE_OUTPUT=$output"
$core = Join-Path $GameDirectory 'BepInEx/core'
$nativeRoot = Join-Path $GameDirectory 'multiplayer_mod/decompiled'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$executable = Join-Path $output 'FreezeHitTests.exe'
$scratch = [Collections.Generic.List[string]]::new()
$scratch.Add($executable)
$result = [ordered]@{
    status = 'INCOMPLETE'; negativeControl = $NegativeControl; compileExit = $null; testExit = $null
    cleanup = 'NOT_RUN'; nativeUnityExecution = $false; window = 'NOT_USED'
    sourceDirectory = $sourceRoot; devolverFixture = $devolverFixture
    boundary = 'Complete native GameActorFreezeEffect/GameActorEffect/RuntimeGameActorEffectData and DevolverModifier; verbatim GameActor.ApplyEffect/resistance/removal and effect-update block, Projectile.HandleDamage/delayed iterator, AIActor.Transmogrify/EraseFromExistence/OnDestroy, HealthHaver.IsVulnerable and passive beam callbacks. Real Harmony installers, production FreezeHits/Devolver/Combat immediate/deferred/retry/ACK and Mod 0x20 validation. Destruction invokes the native AIActor override that bypasses GameActor.OnDestroy; gun VFX, room registry and callback deregistration are observed sinks, Unity destruction scheduling is not executed. Beam traversal wraps native damage/callback/freeze statements. Source description/resolution is an injected configured-address boundary; actual resource discovery is tested separately. CLR health/lifecycle, graphics, random inputs, clock, spawn/reward and transport sinks; no Unity/Steam/game execution.'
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
function Native([string]$name) { [IO.File]::ReadAllText((Join-Path $nativeRoot ($name + '.cs'))) }
function Generated([string]$name, [string]$text) {
    $path = Join-Path $output $name
    $scratch.Add($path)
    [IO.File]::WriteAllText($path, $text)
    $path
}
function Mutate([string]$text, [string]$anchor, [string]$replacement) {
    if ([regex]::Matches($text, [regex]::Escape($anchor)).Count -ne 1) { throw "Mutation anchor missing or ambiguous: $anchor" }
    $text.Replace($anchor, $replacement)
}
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $combat = Product 'EtgMultiplayerCombat.cs'
    $devolver = Product 'EtgMultiplayerDevolver.cs'
    $freeze = Product 'EtgMultiplayerFreezeHits.cs'
    $projectile = Native 'Projectile'
    $expected = ''
    switch ($NegativeControl) {
        'missing-hook' {
            $devolver = Mutate $devolver 'InstallFreezeHitHooks(harmony);' ''
            $expected = 'FAIL replica never executes native freeze application'
        }
        'lost-amount' {
            $freeze = Mutate $freeze 'action.amount = BitConverter.ToSingle(packet, offset + 8);' 'action.amount = 10f;'
            $expected = 'FAIL configured 30 amount reaches real native accumulation'
        }
        'lost-partial' {
            $freeze = Mutate $freeze 'action.partial = BitConverter.ToSingle(packet, offset + 12);' 'action.partial = 1f;'
            $expected = 'FAIL beam native partial scales accumulation'
        }
        'missing-deferred' {
            $combat = Mutate $combat 'deferred.freezeActions = freezeActions;' 'deferred.freezeActions = null;'
            $expected = 'FAIL deferred freeze survives queued request'
        }
        'local-apply' {
            $freeze = Mutate $freeze 'partial = sourcePartialAmount });' 'partial = sourcePartialAmount }); return true;'
            $expected = 'FAIL replica never executes native freeze application'
        }
        'reverse-order' {
            $freeze = Mutate $freeze 'foreach (FreezeHitAction action in actions)' 'Array.Reverse(actions); foreach (FreezeHitAction action in actions)'
            $expected = 'FAIL ordinary host preserves freeze before devolve'
        }
        'probability' {
            $projectile = Mutate $projectile 'AppliesFreeze && UnityEngine.Random.value < FreezeApplyChance' 'AppliesFreeze'
            $expected = 'FAIL native random miss sends ordinary damage only'
        }
        'beam-lethal' {
            $freeze = Mutate $freeze 'action.kind == 2 || !actor.healthHaver.IsDead' '!actor.healthHaver.IsDead'
            $expected = 'FAIL beam lethal hit still calls native freeze'
        }
        'lost-thaw-owner' {
            $freeze = Mutate $freeze 'plugin.applyingEffectAttributionSlot = owner.slot;' ''
            $expected = 'FAIL natural thaw credits first requester player and room damage'
        }
        'missing-destroy-cleanup' {
            $freeze = Mutate $freeze 'foreach (RuntimeGameActorEffectData effect in remove) plugin.freezeHitOwners.Remove(effect);' ''
            $expected = 'FAIL native OnDestroy removes only destroyed actor ownership'
        }
        'missing-derived-hook' {
            $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($freeze).GetRoot()
            $install = @($root.DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
                $_.ToString().Contains('harmony.Patch(AccessTools.Method(typeof(AIActor), "OnDestroy")')
            })
            if ($install.Count -ne 1) { throw 'Missing unique derived destruction installation.' }
            $freeze = Mutate $freeze $install[0].ToString() ''
            $expected = 'FAIL native OnDestroy removes only destroyed actor ownership'
        }
    }
    $names = @('MsgEnemyHit','MsgEnemyHitAck','pendingEnemyHits','pendingEnemyHitsDroppedNoSession',
        'hostHitRequestsReceived','hostHitUnexplainedLast','preHitHealth','hostHitEnemyDead','hitHistories',
        'nextHitSequence','applyingHitSlot','applyingEffectAttributionSlot','landingRemoteHit','applyingEffectSlot',
        'effectCauseSlot','effectCauseUntil','enemyHitsReported','enemyHitsApplied','appliedHitOrdinal',
        'HostHitsPerFrameInline','HostHitsPerFrameDrain','HostHitQueueCapacity','HostHitQueueCapacityPerConnection',
        'deferredHostHitQueues','deferredHostHitCount','deferredHostHitCursor','hostHitsQueueRejected',
        'hostHitsDeferred','hostHitsAppliedDeferred','hostHitsQueueMax','hostHitsInlineOverflow',
        'DeferredHostHitQueue','DeferredHitQueueFor','DequeueFairHit','DeferredHostHit','PendingEnemyHit',
        'hostHitBudget','HitHistory','DamageObservation','InstallCombatHooks','NetworkDamagePrefix',
        'NetworkDamagePostfix','BeforeEnemyDamage','TryFindEnemy','QueueEnemyHit','HandleEnemyHit',
        'DrainDeferredHostHits','BuildHitAck','HandleEnemyHitAck','TickCombat','statsTimer','StatsSnapshotSeconds',
        'damagePostfixCalls','damagePostfixLastSeen','hostAttributionSlot','hostAttributionTotal',
        'hostAttributionLast','worldUnknownDamage','worldUnknownDamageEvents','effectAttributedDamage',
        'effectAttributedDamageEvents','statsRevision','PlayerRunStats','runStats','participantHistory',
        'NoteEnemyDeathCredit','FindRecordedParticipant','RecordRoomHit','RoomShareFor','RoomLedgerShare',
        'RoomLedgerEntry','roomLedger','roomLedgerOrder','roomLedgerEvents','RoomLedgerKey','RoomLedgerFor',
        'recordedRoomDeathBodies','recordedRoomDeathFloor','RecordEnemyRoomDeath','RecordRoomKill')
    $pieces = @(Members $combat 'EtgMultiplayerPlugin' $names)
    $mod = Product 'EtgMultiplayerMod.cs'
    $pieces += Members $mod 'EtgMultiplayerPlugin' @('Magic','PacketSize','BuildPacket','WritePacketHeader','PluginVersion')
    foreach ($selection in @(
        @('EtgMultiplayerRollDamage.cs','EnemyHitNativePlayerRoll','EnemyHitNativePlayerFrozenRoll','ApplyRemoteEnemyDamage'),
        @('EtgMultiplayerSwordDamage.cs','EnemyHitNativePlayerSword'),
        @('EtgMultiplayerKnifeDamage.cs','EnemyHitNativePlayerKnife'),
        @('EtgMultiplayerPlayerExplosionDamage.cs','EnemyHitNativePlayerExplosion'),
        @('EtgMultiplayerPlayerChainLightningDamage.cs','EnemyHitNativePlayerChainLightning'),
        @('EtgMultiplayerPlayerLifeOrbBurst.cs','EnemyHitNativePlayerLifeOrbBurst'),
        @('EtgMultiplayerPlayerInstantEffectDamage.cs','EnemyHitNativePlayerInstantEffect'))) {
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
    $sources += Generated 'FreezeCombat.cs' ('using System; using System.Collections.Generic; using System.Globalization; using System.Reflection; using UnityEngine; using HarmonyLib; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '}}')
    $sources += Generated 'FreezeProduct.cs' $freeze
    $sources += Generated 'FreezeDevolver.cs' $devolver
    $sources += Join-Path $sourceRoot 'EtgMultiplayerProjectileWire.cs'
    $wire = Members (Product 'EtgMultiplayerProtocol.cs') 'WireProtocol' @('Revision','CompatibilityRevision','MaxInnerPayload','DatagramBudget','EnvelopeSize')
    $sources += Generated 'FreezeWire.cs' ('namespace EtgMultiplayer { public static class WireProtocol {' + ($wire -join "`n") + '}}')
    foreach ($selection in @(
        @('Projectile','HandleDamageResult','HandleDamage','HandleDelayedDamage'),
        @('AIActor','Transmogrify','EraseFromExistence','OnDestroy'), @('HealthHaver','IsVulnerable'),
        @('GameActor','ApplyEffect','GetResistanceForEffectType','m_activeEffects','m_activeEffectData','OnDestroy'),
        @('BulletStatusEffectItem','PostProcessBeamTick'), @('ChaosBulletsItem','PostProcessBeamTick'),
        @('PlayerController','DoPostProcessBeamTick'), @('BraveMathCollege','SliceProbability'))) {
        $class = $selection[0]
        $text = if ($class -eq 'Projectile') { $projectile } else { Native $class }
        $members = @(Members $text $class $selection[1..($selection.Length - 1)])
        if ($class -eq 'GameActor') {
            $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
            $ownerNode = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'GameActor' })[0]
            $members += $ownerNode.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'RemoveEffect' } | ForEach-Object ToFullString
            $update = @($ownerNode.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'Update' })[0]
            $effects = @($update.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq '!SuppressEffectUpdates' })
            if ($effects.Count -ne 1) { throw 'Missing native effect lifecycle block.' }
            $members += 'public void TickNativeEffects() {' + $effects[0].ToFullString() + '}'
        }
        $sources += Generated ("FreezeNative$class.cs") ('using System; using System.Collections; using System.Collections.Generic; using UnityEngine; using Random = UnityEngine.Random; public partial class ' + $class + ' {' + ($members -join "`n") + '}')
    }
    $beamNative = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Native 'BasicBeamController')).GetRoot()
    $beamFreeze = @($beamNative.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'base.projectile.AppliesFreeze'
    })
    if ($beamFreeze.Count -ne 1) { throw 'Missing native beam freeze branch.' }
    $beamDamage = @($beamNative.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BlockSyntax] -and $_.Statements.ToString().Contains('bool arg3 = isAlive3')
    } | Sort-Object { $_.Span.Length })[0]
    $damageStart = @($beamDamage.Statements | Where-Object { $_.ToString() -ceq 'HealthHaver obj2 = speculativeRigidbody.healthHaver;' })[0]
    $damageEnd = @($beamDamage.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'base.projectile.OnHitEnemy != null' })[0]
    $beamText = (Native 'BasicBeamController').Substring($damageStart.Span.Start, $damageEnd.Span.End - $damageStart.Span.Start)
    $sources += Generated 'FreezeNativeBeam.cs' ('using UnityEngine; public partial class BasicBeamController { public void NativeBeamTarget(SpeculativeRigidbody speculativeRigidbody) { bool isAlive3 = !speculativeRigidbody.healthHaver.IsDead; float num6 = projectile.baseData.damage * BraveTime.DeltaTime; string empty = projectile.OwnerName; PixelCollider pixelCollider = speculativeRigidbody.PixelColliders[0];' + $beamText + ' GameActor gameActor = speculativeRigidbody.gameActor;' + $beamFreeze[0].ToFullString() + ' GameManager.Instance.PrimaryPlayer.DoPostProcessBeamTick(this, speculativeRigidbody, BraveTime.DeltaTime); }}')
    foreach ($name in @('GameActorEffect','GameActorFreezeEffect','RuntimeGameActorEffectData','ActorEffectResistance','EffectResistanceType','DevolverModifier','DevolverTier')) {
        $sources += Join-Path $nativeRoot ($name + '.cs')
    }
    $boundary = [IO.File]::ReadAllText($devolverFixture)
    $boundaryRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($boundary).GetRoot()
    $remove = @($boundaryRoot.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -in @(
            'BasicBeamController','SpawnManager','GameActorFreezeEffect','PassiveItem','BulletStatusEffectItem','ChaosBulletsItem')) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ApplyEffect' -and $_.Parent.Identifier.ValueText -ceq 'GameActor') -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Parent.Identifier.ValueText -ceq 'PlayerController' -and
            $_.Declaration.Variables.Identifier.ValueText -ccontains 'passiveItems')
    } | Sort-Object { $_.Span.Start } -Descending)
    foreach ($node in $remove) { $boundary = $boundary.Remove($node.Span.Start, $node.Span.Length) }
    foreach ($class in @('Object','GameObject','Component','BraveBehaviour','GameActor','PlayerController','GameManager','RoomHandler','PixelCollider','SpeculativeRigidbody','BehaviorSpeculator','Mathf','Vector2','Vector3','Quaternion','Random')) {
        $boundary = [regex]::Replace($boundary, "public (?:sealed )?class $class\b", "public partial class $class")
        $boundary = $boundary.Replace("public struct $class", "public partial struct $class")
    }
    $boundary = $boundary.Replace('public static class Mathf', 'public static partial class Mathf').Replace('public static class Random', 'public static partial class Random')
    $boundary = $boundary.Replace('public object healthEffect, speedEffect, charmEffect, freezeEffect, cheeseEffect, bleedEffect, fireEffect;', 'public GameActorEffect healthEffect, speedEffect, charmEffect, freezeEffect, cheeseEffect, bleedEffect, fireEffect;')
    $boundary = $boundary.Replace('List<object> statusEffectsToApply = new List<object>()','List<GameActorEffect> statusEffectsToApply = new List<GameActorEffect>()')
    $boundary = $boundary.Replace('AnimatorBoundary spriteAnimator', 'tk2dSpriteAnimator spriteAnimator').Replace('new AnimatorBoundary()', 'new tk2dSpriteAnimator()')
    $boundary = $boundary.Replace('None = 0, Fire = 4', 'None = 0, Ice = 2, Fire = 4').Replace('Normal, DoT, Collision, BlackBullet, Unstoppable', 'Normal, DoT, Collision, BlackBullet, Unstoppable, DamageOverTime')
    $boundary = $boundary.Replace('currentHealth = Math.Max(0f, currentHealth - damage);','currentHealth = Math.Max(0f, currentHealth - damage); if (IsDead && OnPreDeath != null) OnPreDeath(direction);')
    $sources += Generated 'FreezeSharedBoundary.cs' $boundary
    $sources += Join-Path $PSScriptRoot 'FreezeHitTests.cs'
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    foreach ($name in @('mscorlib.dll','System.dll','System.Core.dll')) { $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework $name))) }
    $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $core '0Harmony.dll')))
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    foreach ($path in $sources) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default, $path))
    }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName('FreezeEntry')
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('FreezeHitTests', $trees.ToArray(), $references.ToArray(), $options)
    $stream = [IO.File]::Create($executable)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
    $result.compileExit = if ($emitted.Success) { 0 } else { 1 }
    $emitted.Diagnostics | ForEach-Object ToString | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'Freeze fixture compilation failed; see compile.log.' }
    $testOutput = @(& $executable $core 2>&1)
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
    if (-not ($testOutput -match '^FREEZE checks=')) { throw 'Missing completed fixture summary.' }
    if ($NegativeControl -ne 'none') {
        if ($result.testExit -ne 1 -or -not ($testOutput -contains $expected)) { throw 'Negative control escaped its intended assertion.' }
        $result.status = 'NEGATIVE_CONTROL_REFUTED'
    } else {
        if ($result.testExit -ne 0) { throw 'Freeze fixture failed; see test.log.' }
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
