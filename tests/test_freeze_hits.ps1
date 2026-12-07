#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$DevolverFixturePath = (Join-Path $PSScriptRoot 'DevolverTests.cs'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none','raw-source-write','raw-source-read','missing-hook','missing-direct-gun','broad-direct-gun','missing-projectile-transmog','lost-amount','lost-partial','missing-deferred','local-apply','reverse-order','probability','beam-lethal','lost-thaw-owner','missing-destroy-cleanup','missing-derived-hook')]
    [string]$NegativeControl = 'none',
    [ValidateSet('Freeze','Stun','ExplosionFreeze','Blank','HealthFire','Wolf')][string]$Suite = 'Freeze',
    [ValidateSet('none','missing-projectile-transpiler','missing-beam-transpiler','missing-deferred',
        'lost-vfx','wrong-lethal','reverse-order','probability','accumulate-timer','skip-uninterruptible',
        'missing-stun-owner','missing-beam-decay','recheck-status-death')]
    [string]$StunNegativeControl = 'none',
    [ValidateSet('none','missing-freeze-transpiler','missing-finalizer','early-send','missing-deferred',
        'wrong-radius','lost-amount','wrong-gone','wrong-lethal','lost-thaw-owner','after-only','lost-host-owner','zero-apply')]
    [string]$ExplosionNegativeControl = 'none',
    [ValidateSet('none','missing-additional','missing-force','lost-owner','missing-owner-scope','duplicate-effects',
        'missing-gold-transpiler','gold-radius','gold-instance','gold-caps','gold-restore','blank-repeat','blank-overprotect','blank-pool-reuse','blank-registry-reset')]
    [string]$BlankNegativeControl = 'none',
    [ValidateSet('none','missing-capture','missing-owner-hook','missing-deferred','early-send','reverse-order',
        'probability','wrong-lethal','lost-partial','unknown-fallback','recheck-status-death','lost-finalizer')]
    [string]$HealthNegativeControl = 'none',
    [ValidateSet('none','missing-hook','missing-damage-transpiler','early-send','missing-deferred','zero-apply',
        'wrong-lethal','lost-host-owner','lost-finalizer')][string]$WolfNegativeControl = 'none'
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
Write-Output "$($Suite.ToUpperInvariant())_OUTPUT=$output"
$core = Join-Path $GameDirectory 'BepInEx/core'
$nativeRoot = Join-Path $GameDirectory 'multiplayer_mod/decompiled'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$executable = Join-Path $output ($Suite + 'HitTests.exe')
$scratch = [Collections.Generic.List[string]]::new()
$scratch.Add($executable)
$result = [ordered]@{
    status = 'INCOMPLETE'; suite = $Suite; negativeControl = $(if ($Suite -eq 'Stun') { $StunNegativeControl } elseif ($Suite -eq 'ExplosionFreeze') { $ExplosionNegativeControl } elseif ($Suite -eq 'Blank') { $BlankNegativeControl } elseif ($Suite -eq 'HealthFire') { $HealthNegativeControl } elseif ($Suite -eq 'Wolf') { $WolfNegativeControl } else { $NegativeControl }); compileExit = $null; testExit = $null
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
    $stun = Product 'EtgMultiplayerStunHits.cs'
    $health = Product 'EtgMultiplayerHealthEffects.cs'
    $projectile = Native 'Projectile'
    $behavior = Native 'BehaviorSpeculator'
    $beamSource = Native 'BasicBeamController'
    $explosion = Product 'EtgMultiplayerPlayerExplosionDamage.cs'
    $exploder = Native 'Exploder'
    $expected = ''
    if ($Suite -eq 'Wolf') {
        $wolf = Product 'EtgMultiplayerWolfHits.cs'
        switch ($WolfNegativeControl) {
            'missing-hook' {
                $combat = Mutate $combat 'InstallWolfHitHooks(harmony);' ''
                $expected = 'FAIL native Wolf End sends one combined request'
            }
            'missing-damage-transpiler' {
                $wolf = Mutate $wolf 'bool damageCall = instruction.Calls(damage);' 'bool damageCall = false;'
                $expected = 'FAIL native Wolf direct damage is five once'
            }
            'early-send' {
                $combat = Mutate $combat ' && !HoldWolfHit(id, packet, pending)' ''
                $expected = 'FAIL native Wolf End sends one combined request'
            }
            'missing-deferred' {
                $combat = Mutate $combat 'deferred.freezeActions = freezeActions;' 'deferred.freezeActions = null;'
                $expected = 'FAIL Wolf host and deferred native source preserve direct five then percentage'
            }
            'zero-apply' {
                $combat = Mutate $combat 'damage > 0f || (!nativeDevolver && !nativeFreeze && !explosionFreeze && !nativeWolf)' 'damage > 0f || (!nativeDevolver && !nativeFreeze && !explosionFreeze)'
                $expected = 'FAIL Wolf effect-only B never fabricates ApplyDamage zero'
            }
            'wrong-lethal' {
                $freeze = Mutate $freeze 'if (effect != null) actor.ApplyEffect(effect);' 'if (effect != null && !actor.healthHaver.IsDead) actor.ApplyEffect(effect);'
                $expected = 'FAIL Wolf native debuff call remains eligible after lethal direct damage'
            }
            'lost-host-owner' {
                $wolf = Mutate $wolf 'plugin.applyingEffectAttributionSlot = 0;' ''
                $expected = 'FAIL Wolf direct damage alone credits player and room'
            }
            'lost-finalizer' {
                $wolf = Mutate $wolf 'plugin.wolfHitScope = scope.previous;' ''
                $expected = 'FAIL Wolf exception finalizer restores previous capture scope'
            }
        }
    }
    switch ($HealthNegativeControl) {
        'missing-capture' {
            $devolver = Mutate $devolver 'InstallFreezeHitHooks(harmony);' ''
            $expected = 'FAIL Health client never applies status or damage'
        }
        'missing-owner-hook' {
            $devolver = Mutate $devolver 'InstallHealthEffectHooks(harmony);' ''
            $expected = 'FAIL Health real ApplyEffect call edge records initial owner'
        }
        'missing-deferred' {
            $combat = Mutate $combat 'deferred.freezeActions = freezeActions;' 'deferred.freezeActions = null;'
            $expected = 'FAIL Health deferred action survives queue False'
        }
        'early-send' {
            $devolver = Mutate $devolver 'devolverScope.hits.Add(new DevolverHit { id = id, packet = packet, pending = pending });' 'devolverScope.hits.Add(new DevolverHit { id = id, packet = packet, pending = pending }); SendTo(pending.packet, manualPeer);'
            $expected = 'FAIL Health native collision emits one complete request'
        }
        'reverse-order' {
            $freeze = Mutate $freeze 'foreach (FreezeHitAction action in actions)' 'Array.Reverse(actions); foreach (FreezeHitAction action in actions)'
            $expected = 'FAIL Health mixed host native action order False/False'
        }
        'probability' {
            $projectile = Mutate $projectile 'AppliesPoison && UnityEngine.Random.value < PoisonApplyChance' 'AppliesPoison'
            $expected = 'FAIL Health native probability selects once False/False/False'
        }
        'wrong-lethal' {
            $freeze = Mutate $freeze 'action.kind == 2 || action.kind >= 6 || survivedDirectHit' 'action.kind == 2 || survivedDirectHit'
            $expected = 'FAIL Health direct lethal ordinary skips but beam calls native effect False/True/False'
        }
        'lost-partial' {
            $freeze = Mutate $freeze 'action.partial = BitConverter.ToSingle(packet, offset + 12);' 'action.partial = 1f;'
            $expected = 'FAIL Health receiver passes decoded actual partial to native ApplyEffect'
        }
        'unknown-fallback' {
            $combat = Mutate $combat 'if (slot < 0 && !healthEffectDamageSlot.HasValue) slot = EnvironmentAttributionSlot();' 'if (slot < 0) slot = EnvironmentAttributionSlot();'
            $expected = 'FAIL Health explicit unknown bypasses active cause and environment fallbacks environment'
        }
        'recheck-status-death' {
            $freeze = Mutate $freeze 'action.kind == 2 || action.kind >= 6 || survivedDirectHit' 'action.kind == 2 || action.kind >= 6 || !actor.healthHaver.IsDead'
            $expected = 'FAIL Health cached direct-hit survival keeps status calls after native self-immolation False/False'
        }
        'lost-finalizer' {
            $health = Mutate $health 'if (Instance != null) Instance.healthEffectDamageSlot = __state;' ''
            $expected = 'FAIL Health tick and receive scopes restore'
        }
    }
    if ($BlankNegativeControl -eq 'lost-owner') {
        $freeze = Mutate $freeze 'plugin.applyingEffectAttributionSlot = owner.slot;' ''
        $expected = 'FAIL blank direct and natural thaw retain owner and room False'
    }
    switch ($NegativeControl) {
        'raw-source-write' {
            $freeze = Mutate $freeze 'Instance.pickupWireMap.ToWirePickupId(action.source.pickup)' 'action.source.pickup'
            $expected = 'FAIL freeze sends stable pickup 1000'
        }
        'raw-source-read' {
            $freeze = Mutate $freeze 'Instance.pickupWireMap.FromWirePickupId(wire)' 'wire'
            $expected = 'FAIL unresolved freeze wire skips only status, no raw slot fallback unknown'
        }
        'missing-direct-gun' {
            $stun = Mutate $stun 'bool direct = !beam && i >= 3' 'bool direct = false && i >= 3'
            $expected = 'FAIL native roll once, no direct status on replica True'
        }
        'broad-direct-gun' {
            $freeze = Mutate $freeze 'return CaptureProjectileEffect(__instance, effect, sourcePartialAmount, null);' 'return CaptureProjectileEffect(__instance, effect, sourcePartialAmount, Instance != null && Instance.devolverScope != null && (effect is GameActorCharmEffect || effect is GameActorCheeseEffect) ? Instance.devolverScope.projectile : null);'
            $expected = 'FAIL same cheese reference stays native outside the direct field call OnHitEnemy'
        }
        'missing-projectile-transmog' {
            $collisionScope = if ($devolver.Contains('class DevolverCollisionHooks')) { 'DevolverCollisionHooks' } else { 'EtgMultiplayerPlugin' }
            $devolver = Mutate $devolver ('transpiler: new HarmonyMethod(typeof(' + $collisionScope + '), "DevolverTranspiler"),') ''
            $expected = 'FAIL plain projectile sends damage and selected GUID together'
        }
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
            $freeze = Mutate $freeze 'action.kind == 2 || action.kind >= 6 || survivedDirectHit' 'action.kind >= 6 || survivedDirectHit'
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
    switch ($StunNegativeControl) {
        'missing-projectile-transpiler' {
            $stun = Mutate $stun 'typeof(Projectile), "HandleDamage"' 'typeof(Projectile), "Dispatch"'
            $expected = 'FAIL replica never executes native stun'
        }
        'missing-beam-transpiler' {
            $stun = Mutate $stun 'typeof(BasicBeamController), "FrameUpdate"' 'typeof(Projectile), "Dispatch"'
            $expected = 'FAIL beam replica never executes native stun'
        }
        'missing-deferred' {
            $combat = Mutate $combat 'deferred.freezeActions = freezeActions;' 'deferred.freezeActions = null;'
            $expected = 'FAIL deferred native stun applied once'
        }
        'lost-vfx' {
            $freeze = Mutate $freeze '(action.stunFlags & 1) != 0' 'false'
            $expected = 'FAIL native stun creates one requested VFX'
        }
        'wrong-lethal' {
            $freeze = Mutate $freeze '(action.stunFlags & 2) != 0 || survivedDirectHit' 'survivedDirectHit'
            $expected = 'FAIL lethal beam reaches native stun which rejects dead invulnerable target'
        }
        'reverse-order' {
            $freeze = Mutate $freeze 'foreach (FreezeHitAction action in actions)' 'Array.Reverse(actions); foreach (FreezeHitAction action in actions)'
            $expected = 'FAIL host mixed ordinary order freeze stun devolve'
        }
        'probability' {
            $projectile = Mutate $projectile 'AppliesStun && UnityEngine.Random.value < StunApplyChance' 'AppliesStun'
            $beamSource = Mutate $beamSource 'base.projectile.AppliesStun && (bool)gameActor.behaviorSpeculator && UnityEngine.Random.value < BraveMathCollege.SliceProbability(statusEffectChance, BraveTime.DeltaTime)' 'base.projectile.AppliesStun && (bool)gameActor.behaviorSpeculator'
            $expected = 'FAIL native projectile probability miss retains damage only'
        }
        'accumulate-timer' {
            $behavior = Mutate $behavior 'm_stunTimer = Mathf.Max(m_stunTimer, duration);' 'm_stunTimer += duration;'
            $expected = 'FAIL native stun timer takes max rather than adding'
        }
        'skip-uninterruptible' {
            $behavior = Mutate $behavior 'm_stunTimer = Mathf.Max(m_stunTimer, duration);' 'if (!IsInterruptable) return; m_stunTimer = Mathf.Max(m_stunTimer, duration);'
            $expected = 'FAIL uninterruptible behavior still receives timer VFX and path clear'
        }
        'missing-stun-owner' {
            $stun = Mutate $stun 'applyingEffectAttributionSlot = slot;' ''
            $expected = 'FAIL native self-immolation credits requester damage15 kill1 without unknown'
        }
        'recheck-status-death' {
            $freeze = Mutate $freeze 'action.kind == 2 || action.kind >= 6 || survivedDirectHit' 'action.kind == 2 || action.kind >= 6 || !actor.healthHaver.IsDead'
            $freeze = Mutate $freeze '(action.stunFlags & 2) != 0 || survivedDirectHit' '(action.stunFlags & 2) != 0 || !actor.healthHaver.IsDead'
            $expected = 'FAIL ordinary status list freeze still invokes native effect after stun self-immolation'
        }
    }
    switch ($ExplosionNegativeControl) {
        'missing-freeze-transpiler' {
            $explosion = Mutate $explosion 'else if (instruction.Calls(effect))' 'else if (false)'
            $expected = 'FAIL replica never applies explosion damage or native freeze'
        }
        'missing-finalizer' {
            $explosion = Mutate $explosion 'finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerExplosionMoveNextFinalizer")' 'finalizer: null'
            $expected = 'FAIL native explosion sends one combined target request'
        }
        'early-send' {
            $combat = Mutate $combat '!HoldPlayerExplosionHit(id, packet, pending) && ' ''
            $expected = 'FAIL explosion first send waits for complete native target iteration'
        }
        'missing-deferred' {
            $combat = Mutate $combat 'deferred.freezeActions = freezeActions;' 'deferred.freezeActions = null;'
            $expected = 'FAIL deferred explosion retains native freeze'
        }
        'wrong-radius' {
            $exploder = Mutate $exploder 'float damageRadius = data.GetDefinedDamageRadius();' 'float damageRadius = data.damageRadius;'
            $expected = 'FAIL resource blast radius3 includes distance2.5 target 130'
        }
        'lost-amount' {
            $freeze = Mutate $freeze 'action.amount = BitConverter.ToSingle(packet, offset + 8);' 'action.amount = 10f;'
            $expected = 'FAIL actual configured resource amount reaches native accumulation 130'
        }
        'wrong-gone' {
            $anchor = 'if (!nativePlayerExplosion || !enemy.actor.IsGone)'
            if ([regex]::Matches($combat, [regex]::Escape($anchor)).Count -ne 2) { throw 'Expected inline and deferred explosion gone boundaries.' }
            $combat = $combat.Replace($anchor, 'if (true)')
            $expected = 'FAIL explosion damages gone target but rejects freeze'
        }
        'wrong-lethal' {
            $freeze = Mutate $freeze 'action.kind == 2 || action.kind >= 6 || survivedDirectHit' 'action.kind == 1 || action.kind == 2 || action.kind >= 6 || survivedDirectHit'
            $expected = 'FAIL lethal explosion never invokes native freeze'
        }
        'lost-thaw-owner' {
            $freeze = Mutate $freeze 'plugin.applyingEffectAttributionSlot = owner.slot;' ''
            $expected = 'FAIL direct explosion and natural thaw credit requester and room'
        }
        'after-only' {
            $explosion = Mutate $explosion 'finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerExplosionMoveNextFinalizer")' 'finalizer: null'
            $explosion = Mutate $explosion 'delegate(PlayerExplosionSource value) { activePlayerExplosionSource = value; }, null);' 'delegate(PlayerExplosionSource value) { activePlayerExplosionSource = value; }, delegate(PlayerExplosionSource value) { PlayerExplosionMoveNextFinalizer(null); });'
            $expected = 'FAIL exception MoveNext finalizer flushes completed target before scope restoration'
        }
        'lost-host-owner' {
            $explosion = Mutate $explosion 'plugin.applyingEffectAttributionSlot = 0;' ''
            $expected = 'FAIL direct explosion and natural thaw credit requester and room'
        }
        'zero-apply' {
            $combat = Mutate $combat 'damage > 0f || (!nativeDevolver && !nativeFreeze && !explosionFreeze' 'damage > 0f || (!nativeDevolver && !nativeFreeze'
            $expected = 'FAIL pure explosion freeze never fabricates damage call'
        }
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
        'DrainDeferredHostHits','BuildHitAck','HandleEnemyHitAck','TickCombat','statsTimer','StatsSnapshotSeconds',
        'damagePostfixCalls','damagePostfixLastSeen','hostAttributionSlot','hostAttributionTotal',
        'hostAttributionLast','worldUnknownDamage','worldUnknownDamageEvents','effectAttributedDamage',
        'effectAttributedDamageEvents','statsRevision','PlayerRunStats','runStats','participantHistory',
        'NoteEnemyDeathCredit','FindRecordedParticipant','RecordRoomHit','RoomShareFor','RoomShareHash','RoomLedgerShare',
        'RoomLedgerEntry','roomLedger','roomLedgerOrder','roomLedgerEvents','RoomLedgerKey','RoomLedgerFor',
        'recordedRoomDeathBodies','recordedRoomDeathFloor','RecordEnemyRoomDeath','RecordRoomKill')
    $pieces = @(Members $combat 'EtgMultiplayerPlugin' $names)
    $pieces += Members (Product 'EtgMultiplayerShadowPlayer.cs') 'EtgMultiplayerPlugin' @('ShadowPlayerSuppressesDamage','IsShadowPlayer','shadowPlayerSet','shadowActionDepth','shadowEffectDepth','ShadowPlayerActorName')
    $pieces += Members (Product 'EtgMultiplayerFreezeResources.cs') 'EtgMultiplayerPlugin' @('FreezeEffectSource')
    $mod = Product 'EtgMultiplayerMod.cs'
    $pieces += Members $mod 'EtgMultiplayerPlugin' @('Magic','PacketSize','BuildPacket','WritePacketHeader','PluginVersion')
    $pieces += Members (Product 'EtgMultiplayerBlackHoleAuthority.cs') 'EtgMultiplayerPlugin' @('EnemyHitBlackHoleNova')
    $pieces += Members (Product 'EtgMultiplayerInstantSingle.cs') 'EtgMultiplayerPlugin' @('EnemyHitInstantSingle')
    foreach ($selection in @(
        @('EtgMultiplayerRollDamage.cs','EnemyHitNativePlayerRoll','EnemyHitNativePlayerFrozenRoll','ApplyRemoteEnemyDamage'),
        @('EtgMultiplayerSwordDamage.cs','EnemyHitNativePlayerSword'),
        @('EtgMultiplayerKnifeDamage.cs','EnemyHitNativePlayerKnife'),
        @('EtgMultiplayerPlayerExplosionDamage.cs','EnemyHitNativePlayerExplosion'),
        @('EtgMultiplayerPlayerChainLightningDamage.cs','EnemyHitNativePlayerChainLightning'),
        @('EtgMultiplayerPlayerLifeOrbBurst.cs','EnemyHitNativePlayerLifeOrbBurst'),
        @('EtgMultiplayerPlayerInstantEffectDamage.cs','EnemyHitNativePlayerInstantEffect'))) {
        if ($selection[0] -eq 'EtgMultiplayerPlayerExplosionDamage.cs' -and $Suite -eq 'ExplosionFreeze') { continue }
        $pieces += Members (Product $selection[0]) 'EtgMultiplayerPlugin' $selection[1..($selection.Length - 1)]
    }
    $modRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($mod).GetRoot()
    if ($Suite -eq 'HealthFire') {
        $pieces += Members (Product 'EtgMultiplayerBlanks.cs') 'EtgMultiplayerPlugin' @('EnvironmentAttributionSlot','environmentActorSlot','environmentActorExpiresAt')
    }
    if ($Suite -in @('Stun','HealthFire')) {
        $ghostMethod = @($modRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'TickEnemyGhosts' })[0]
        $ghostLoop = @($ghostMethod.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForEachStatementSyntax] })[0]
        $decay = $ghostLoop.Statement.Statements[2]
        if (-not $decay.ToString().StartsWith('st.actor.BeamStatusAmount =') -or
            $ghostLoop.Statement.Statements[1].Condition.ToString() -cne 'st.actor == null || st.actor.gameObject == null' -or
            -not $ghostLoop.Statement.Statements[3].ToString().StartsWith('float lastSeen =')) {
            throw 'Replica beam decay is not immediately after the actor boundary and before timeout/parked/snapshot decisions.'
        }
        $tickCall = @($modRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.ToString() -ceq 'TickEnemyGhosts(dt);' })
        if ($tickCall.Count -ne 1) { throw 'Missing unique replica tick call.' }
        $clientBranch = $tickCall[0].Parent.Parent.Parent
        if ($clientBranch.Condition.ToString() -cne 'IsClient' -or $clientBranch.Parent.Parent.Condition.ToString() -cne 'hosting' -or
            $clientBranch.Parent.Parent.Parent.Parent.Identifier.ValueText -cne 'TickEnemySync') {
            throw 'Replica decay call no longer belongs to the non-host client branch of TickEnemySync.'
        }
        $driver = $clientBranch.Statement.Statements[-2].ToFullString() + $clientBranch.Statement.Statements[-1].ToFullString()
        $driver = $driver.Replace('TickEnemyGhosts(dt);', 'TickReplicaBeamStatus();')
        $prefix = ($ghostLoop.Statement.Statements[0..2] | ForEach-Object ToFullString) -join "`n"
        if ($StunNegativeControl -eq 'missing-beam-decay') {
            $prefix = Mutate $prefix $decay.ToFullString() ''
            $expected = 'FAIL replica production decay matches native accumulation every tick'
        }
        $pieces += 'private void TickReplicaBeamStatus() { List<int> gone = new List<int>(); foreach (KeyValuePair<int, EnemyState> kv in enemyStates) {' + $prefix + '}}'
        $pieces += 'private void TickBeamClientBoundary() { if (hosting) {} else if (IsClient) {' + $driver + '}}'
        $result.beamDecayStaticBoundary = 'One call in TickEnemySync non-host IsClient branch, loading/start/follow guards retained. Exact foreach prefix after actor null guard and before timeout/parked/snapshot branches. No claim of Unity frame scheduling.'
    }
    $packetMethod = @($modRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'IsCompletePacket'
    })[0]
    $packetSwitch = @($packetMethod.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] })[0]
    $hitSection = @($packetSwitch.Sections | Where-Object { $_.Labels.ToString() -ceq 'case MsgEnemyHit:' })
    if ($hitSection.Count -ne 1) { throw 'Missing unique actual MsgEnemyHit shape section.' }
    $blankSection = if ($Suite -eq 'Blank') { ($packetSwitch.Sections | Where-Object { $_.Labels.ToString().Contains('case MsgBlankUsed:') } | ForEach-Object ToFullString) -join "`n" } else { '' }
    if ($Suite -eq 'Wolf') {
        $blankSection += ($packetSwitch.Sections | Where-Object { $_.Labels.ToString().Contains('case EnemyHealthWire.Message:') } | ForEach-Object ToFullString) -join "`n"
        $pieces += Members $mod 'EtgMultiplayerPlugin' @('IsEnemySampleNewer')
        $pieces += Members (Product 'EtgMultiplayerIdentity.cs') 'EtgMultiplayerPlugin' @('ProtocolRevision')
    }
    $pieces += 'private static bool IsCompletePacket(byte[] data) {' + $packetMethod.Body.Statements[0].ToFullString() +
        'switch (data[4]) {' + $hitSection[0].ToFullString() + $blankSection + ' default: return false; }}'
    $sources = @()
    foreach ($file in @('EtgMultiplayerCompatPickups.cs','EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatCatalogHello.cs')) { $sources += Join-Path $sourceRoot $file }
    $consumables = Join-Path $PSScriptRoot 'CompatConsumableTypes.cs'
    if (Test-Path -LiteralPath $consumables) { $sources += $consumables }
    $sources += Generated 'FreezeBlueBoundary.cs' 'using System; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private const byte EnemyHitNativeBlueGuon = 0x34; private void InstallBlueGuonOrbitalHooks(Harmony harmony) {} } }'
    $pieces += Members $combat 'EtgMultiplayerPlugin' @('MarkStatsBroadcastDirty')
    $pieces += 'private bool ShouldSuppressTrapDamageForRescue(HealthHaver health, string sourceName, DamageCategory category) { return false; }'
    $sources += Generated 'FreezeCombat.cs' ('using System; using System.Collections.Generic; using System.Globalization; using System.Reflection; using UnityEngine; using HarmonyLib; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($pieces -join "`n") + '}}')
    $sources += Generated 'FreezeProduct.cs' $freeze
    $sources += Generated 'FreezeDevolver.cs' $devolver
    $sources += Generated 'StunProduct.cs' $stun
    $sources += Generated 'HealthProduct.cs' $health
    if ($Suite -eq 'Wolf') {
        $sources += Generated 'WolfProduct.cs' $wolf
        $sources += Join-Path $nativeRoot 'AIActorDebuffEffect.cs'
        $sources += Join-Path $PSScriptRoot 'WolfTests.cs'
        foreach ($class in @('WolfCompanionAttackBehavior','BehaviorBase','AttackBehaviorBase','BehaviorResult','ContinuousBehaviorResult')) {
            $sources += Join-Path $nativeRoot ($class + '.cs')
        }
        $specMembers = Members (Native 'BehaviorSpeculator') 'BehaviorSpeculator' @(
            'RegisterBehaviors','StartBehaviors','UpkeepBehaviors','UpdateBehaviors','UpdateBehaviorClass',
            'EndContinuousBehavior','EndClassSpecificContinuousBehavior','Interrupt','m_behaviors',
            'm_activeContinuousBehavior','m_classSpecificContinuousBehavior','m_tickTimer','m_attackCooldownTimer')
        $sources += Generated 'WolfNativeSpeculator.cs' ('using System.Collections; using System.Collections.Generic; using System.Linq; using UnityEngine; public partial class BehaviorSpeculator {' + ($specMembers -join "`n") + '}')
        $sources += Join-Path $sourceRoot 'EtgMultiplayerEnemyHealth.cs'
        $sources += Join-Path $sourceRoot 'EtgMultiplayerEnemyHealthWire.cs'
        $healthMembers = Members (Native 'HealthHaver') 'HealthHaver' @('SetHealthMaximum','GetCurrentHealthPercentage','ForceSetCurrentHealth')
        $sources += Generated 'WolfNativeHealth.cs' ('using UnityEngine; public partial class HealthHaver {' + ($healthMembers -join "`n") + '}')
        $result.boundary = 'Complete native WolfCompanionAttackBehavior, BehaviorBase, AttackBehaviorBase and AIActorDebuffEffect; native Speculator Register/Start/Upkeep/UpdateBehaviors/UpdateBehaviorClass/Interrupt/End dispatch, HealthHaver.SetHealthMaximum/GetCurrentHealthPercentage/ForceSetCurrentHealth and GameActor effect lifecycle. Real production Wolf Harmony prefix/transpiler/finalizer, Combat immediate/deferred/retry/ACK/room accounting, Mod admission and EnemyHealth sampling/codec/receiver execute. Resource inputs are leapDistance2, leapTime0.3, leadAmount1, target distance1.5 and debuff identifier effect/duration5/health0.5/speed0.5/AffectsPlayers=false with non-null overhead VFX. Wolf VFX instantiation is a boundary that supplies a distinct sprite-bearing runtime object; positioning/rendering are not validated. ResolveWolfDebuff uses the configured enemy prefab. Target/owner switch uses a synthetic synergy-query callback after the native damage call edge to verify End rereads and does not append the effect to the previous target request; this is not native death callback reentry. Animation completion, clock and dispatch entry are bounded drivers; no full Unity frame scheduler, physics or navigation. Health subtraction and adjusted maximum (unmodified maximum), transport and Unity lifecycle remain boundaries; no game/Unity/Steam execution.'
    }
    elseif (Test-Path -LiteralPath (Join-Path $sourceRoot 'EtgMultiplayerWolfHits.cs')) {
        $wolfKind = Members (Product 'EtgMultiplayerWolfHits.cs') 'EtgMultiplayerPlugin' @('EnemyHitWolf')
        $sources += Generated 'UnusedWolfBoundary.cs' ('using System; using HarmonyLib; public class AIActorDebuffEffect : GameActorEffect {} namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $wolfKind + ' private void InstallWolfHitHooks(Harmony harmony) {} private bool HoldWolfHit(int id, byte[] packet, PendingEnemyHit pending) { return false; } private static AIActorDebuffEffect ResolveWolfDebuff(Guid guid) { return null; } }}')
        $result.boundary += ' Wolf hooks and resolution are unexecuted dependency boundaries outside Suite Wolf.'
    }
    if ($Suite -eq 'HealthFire') {
        $sources += Join-Path $nativeRoot 'GameActorHealthEffect.cs'
        $sources += Join-Path $nativeRoot 'GameActorFireEffect.cs'
        $sources += Join-Path $PSScriptRoot 'HealthFireTests.cs'
        $result.boundary = 'Native Projectile.HandleDamage/HandleDelayedDamage and GameActor.ApplyEffect/RemoveEffect/lifecycle update block, complete Health/Fire/Freeze effects and runtime data. Production Combat, ordered action codec/Mod admission, immediate/deferred/retry/ACK, HealthEffect Apply/Remove call-edge transpilers, Health tick scope and derived AIActor destruction hooks execute through real Harmony installation. Health/Fire address description and resolution are configured boundaries returning original references; real resource discovery is tested independently. Beam traversal/charge rendering are bounded drivers retaining native damage/OnHitEnemy and full gameActor status block inside patched FrameUpdate, followed by native player/passive beam callbacks. Health arithmetic, Unity lifecycle/VFX/particles/goop and transport are observed boundaries; no Unity/Steam/game execution, no pixels or full scheduler claim.'
    }
    if ($Suite -eq 'ExplosionFreeze') {
        $installCall = @($modRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
                $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and
                $_.Expression.Identifier.ValueText -ceq 'InstallPlayerExplosionDamageHooks' -and
                $_.ArgumentList.Arguments.Count -eq 1 -and $_.ArgumentList.Arguments[0].Expression.ToString() -ceq 'h'
        })
        if ($installCall.Count -ne 1) { throw 'Missing unique actual Mod explosion installer call.' }
        $sources += Generated 'ExplosionProduct.cs' $explosion
        $sources += Join-Path $sourceRoot 'EtgMultiplayerScopedNativeIterator.cs'
        $markerRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Product 'EtgMultiplayerEnemyReplicaLifecycle.cs')).GetRoot()
        $marker = @($markerRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'NetworkEnemyReplica' })[0]
        $sources += Generated 'ExplosionReplicaMarker.cs' ('using UnityEngine; namespace EtgMultiplayer {' + $marker.ToFullString() + '}')
        $nativeMembers = Members $exploder 'Exploder' @('OnExplosionTriggered','Explode','DoDefaultExplosion','DoExplode','HandleExplosion')
        $sources += Generated 'ExplosionNativeIterator.cs' ('using System; using System.Collections; using System.Collections.Generic; using Dungeonator; using UnityEngine; public partial class Exploder : MonoBehaviour {' + ($nativeMembers -join "`n") + '}')
        foreach ($name in @('ExplosiveModifier','ExplosionData','CoreDamageTypes')) { $sources += Join-Path $nativeRoot ($name + '.cs') }
        foreach ($selection in @(
            @('CerebralBoreProjectile','explosionData','boreTime','boreCurve','m_targetEnemy','m_hasExploded','m_elapsedBore','HandleBoring','OnDestroy'),
            @('MatterAntimatterProjectileModifier','isAntimatter','m_hasAnnihilated','antimatterExplosion','OnPreCollision'),
            @('BraveMathCollege','ClosestPointOnLineSegment','ClosestPointOnRectangle','DistToRectangle'))) {
            $class = $selection[0]
            $members = Members (Native $class) $class $selection[1..($selection.Length - 1)]
            $sources += Generated ("ExplosionNative$class.cs") ('using System; using System.Collections; using UnityEngine; public partial class ' + $class + ' {' + ($members -join "`n") + '}')
        }
        $explosionFixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ExplosionFreezeTests.cs'))
        $explosionFixtureRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($explosionFixture).GetRoot()
        $oldHealthType = @($explosionFixtureRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'GameActorHealthEffect'
        })[0]
        $sources += Generated 'ExplosionCompatibleFixture.cs' ($explosionFixture.Remove($oldHealthType.Span.Start, $oldHealthType.Span.Length))
        $oldBoundaryRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerExplosionDamageStubs.cs'))).GetRoot()
        $environment = @($oldBoundaryRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -in @('FixtureScheduler','ExplosionManager','SharedSettings','Dungeon','CameraController','DeadlyDeadlyGoopManager',
                'MajorBreakable','RatTrapdoor','StickyFrictionManager','HelmetItem','GameStatsManager','ExplosionDebrisLauncher') } | ForEach-Object ToFullString)
        $environmentText = ($environment -join "`n").Replace('public static class FixtureScheduler', 'public static partial class FixtureScheduler').Replace('public class Dungeon :', 'public partial class Dungeon :')
        $sources += Generated 'ExplosionEnvironmentBoundary.cs' ('using System; using System.Collections; using System.Collections.Generic; using UnityEngine; using Dungeonator;' + $environmentText)
        $result.boundary += ' Explosion suite executes complete native ExplosiveModifier/ExplosionData and verbatim Exploder factories plus complete HandleExplosion iterator; real production source/factory/MoveNext transpiler and finalizer with ScopedNativeIterator. Native rectangle distance methods execute on configured hitboxes. Existing freeze health/Combat/room model is reused. CLR coroutine clock and Unity destruction truthiness are boundaries; graphics, force, goop, unrelated explosion notifications and bullet deletion are sinks. CerebralBore and MatterAntimatter call sites are installed but not claimed as this suite coverage. Configured freeze resource addresses are injected; resource discovery is tested separately.'
    }
    if ($Suite -eq 'Freeze') {
        $sources += Join-Path $nativeRoot 'GameActorCharmEffect.cs'
        $sources += Join-Path $nativeRoot 'GameActorCheeseEffect.cs'
        $result.boundary += ' Native direct charm and cheese effects execute against the authority. Target flags and cheese accumulation are observed; AI target selection, Unity clones, audio/graphics, death goop and transport remain boundaries. Gun ID/prefab inputs and effect address resolution are configured here; resource discovery runs separately. The non-unit partial is injected at the direct call adapter (ordinary native partial is 1). Same-reference list and extra OnHitEnemy calls stay native on the replica.'
    }
    $sources += Join-Path $sourceRoot 'EtgMultiplayerProjectileWire.cs'
    $wire = Members (Product 'EtgMultiplayerProtocol.cs') 'WireProtocol' @('Revision','CompatibilityRevision','MaxInnerPayload','DatagramBudget','EnvelopeSize')
    if ($Suite -eq 'Wolf') { $wire += Members (Product 'EtgMultiplayerProtocol.cs') 'WireProtocol' @('Magic') }
    if ($Suite -ne 'Blank') { $sources += Generated 'FreezeWire.cs' ('namespace EtgMultiplayer { public static class WireProtocol {' + ($wire -join "`n") + '}}') }
    foreach ($selection in @(
        @('Projectile','CanTransmogrify','HandleDamageResult','HandleDamage','HandleDelayedDamage'),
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
            $members += 'public void TickNativeBeamStatus() {' + $update.Body.Statements[0].ToFullString() + '}'
        }
        $sources += Generated ("FreezeNative$class.cs") ('using System; using System.Collections; using System.Collections.Generic; using UnityEngine; using Random = UnityEngine.Random; public partial class ' + $class + ' {' + ($members -join "`n") + '}')
    }
    if ($Suite -in @('Stun','Blank','HealthFire')) {
        $members = @(Members $behavior 'BehaviorSpeculator' @('Stun','IsStunned','ImmuneToStun','IsInterruptable',
            'Interrupt','InterruptAndDisable','EndContinuousBehavior','EndClassSpecificContinuousBehavior',
            'UpdateStunVFX','UpdateStun','EndStun','OnPreDeath','m_stunTimer','m_extantStunVFX',
            'm_activeContinuousBehavior','m_classSpecificContinuousBehavior','m_behaviors'))
        $update = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Members $behavior 'BehaviorSpeculator' @('Update'))).GetRoot()
        $timer = @($update.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
            ($_.ToString().StartsWith('m_stunTimer =') -or $_.ToString() -ceq 'UpdateStunVFX();') })
        if ($timer.Count -ne 2) { throw 'Missing native stun timer update block.' }
        $members += 'public void TickNativeStun() {' + (($timer | ForEach-Object ToFullString) -join "`n") + '}'
        $sources += Generated 'StunNativeBehavior.cs' ('using System; using System.Collections; using System.Collections.Generic; using UnityEngine; public partial class BehaviorSpeculator {' + ($members -join "`n") + '}')
        $explosion = Members (Native 'ExplodeInRadius') 'ExplodeInRadius' @('EndContinuousUpdate')
        $sources += Generated 'StunNativeExplodeInRadius.cs' ('using UnityEngine; public partial class ExplodeInRadius {' + $explosion + '}')
        if ($Suite -eq 'Stun') {
            $stunFixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'StunHitTests.cs'))
            $stunFixture = Mutate $stunFixture 'unknown[32] = 4;' 'unknown[32] = 8;'
            $sources += Generated 'StunCompatibleFixture.cs' ($stunFixture.Replace('unknown kind4 rejected', 'unknown kind8 rejected'))
        }
        else {
            $stunFixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'StunHitTests.cs'))
            $stunRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($stunFixture).GetRoot()
            $stunBoundary = $stunRoot.Members | Where-Object {
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and $_.Name.ToString() -ceq 'UnityEngine') -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -cne 'StunEntry')
            } | ForEach-Object ToFullString
            $stunObserver = Members $stunFixture 'EtgMultiplayerPlugin' @('ObserveStun')
            $sources += Generated 'BlankStunBoundary.cs' ('using System; using System.Collections; using System.Collections.Generic; using UnityEngine;' + ($stunBoundary -join "`n") + 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $stunObserver + '}}')
        }
        if ($Suite -eq 'HealthFire') {
            $result.boundary += ' Mixed cases execute native BehaviorSpeculator.Stun/Interrupt/EndContinuousBehavior and ExplodeInRadius.EndContinuousUpdate self-immolation through production damage/room accounting. Other extracted Stun members are dependencies, not separate HealthFire timer acceptance. HealthFire beam probability/time values configure branch coverage; no Gun331 resource or full beam scheduler claim. Fire private timer executes on the original shared effect object with empty FlameVfx; particles and goop are sinks, and resource resolution identity is an injected boundary. Replica decay uses the actual production foreach prefix and checked client call guards, compared with the native GameActor.Update first statement.'
        }
        else {
            $result.boundary += ' Stun suite additionally executes verbatim BehaviorSpeculator.Stun/IsInterruptable/Interrupt/EndContinuousBehavior/EndClassSpecificContinuousBehavior/OnPreDeath/UpdateStunVFX/EndStun and the native timer decrement. Full AI scheduler and Unity VFX implementation are not executed; VFX and generic behavior termination are observed sinks. ExplodeInRadius.EndContinuousUpdate is verbatim and its self-immolation calls the shared health boundary through actual NetworkDamagePrefix/Postfix and room/death credit. Native beam Stun stays inline in FrameUpdate for the production transpiler, with native firing, charge-time, accumulated status and SliceProbability gates; target traversal and charge render/bone work are bounded drivers. Replica decay executes the production foreach prefix with statically checked actual client call guards; comparison executes the native GameActor.Update first statement. Gun331 values come from the independent resource report, not runtime resource loading; no Unity frame scheduling claim.'
        }
    }
    $beamNative = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($beamSource).GetRoot()
    $beamFreeze = @($beamNative.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'base.projectile.AppliesFreeze'
    })
    if ($beamFreeze.Count -ne 1) { throw 'Missing native beam freeze branch.' }
    $beamDamage = @($beamNative.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BlockSyntax] -and $_.Statements.ToString().Contains('bool arg3 = isAlive3')
    } | Sort-Object { $_.Span.Length })[0]
    $damageStart = @($beamDamage.Statements | Where-Object { $_.ToString() -ceq 'HealthHaver obj2 = speculativeRigidbody.healthHaver;' })[0]
    $damageEnd = @($beamDamage.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'base.projectile.OnHitEnemy != null' })[0]
    $beamText = $beamSource.Substring($damageStart.Span.Start, $damageEnd.Span.End - $damageStart.Span.Start)
    $beamStun = @($beamNative.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().StartsWith('base.projectile.AppliesStun &&') })
    $statusGate = $beamStun[0].Parent.Parent.Condition.ToString()
    $statusAccumulate = @($beamNative.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.ToString().StartsWith('gameActor.BeamStatusAmount +=') })
    $firingGate = @($beamNative.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'State != BeamState.Firing && State != BeamState.Disconnected' })
    $chargeIncrement = @($beamNative.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.ToString() -ceq 'm_chargeTimer += BraveTime.DeltaTime;' })
    $chargeGate = @($beamNative.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'm_chargeTimer >= chargeDelay' })
    if ($beamStun.Count -ne 1 -or $statusAccumulate.Count -ne 1 -or $firingGate.Count -ne 1 -or $chargeGate.Count -ne 1 -or $chargeIncrement.Count -ne 1) { throw 'Missing unique native beam gate.' }
    $beamStatuses = ' GameActor gameActor = speculativeRigidbody.gameActor;' + $statusAccumulate[0].ToFullString() + 'if (' + $statusGate + ') {' + $beamStun[0].ToFullString() + '}' + $beamFreeze[0].ToFullString()
    if ($Suite -eq 'HealthFire') {
        $actorStatusBlock = @($beamNative.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq '(bool)speculativeRigidbody.gameActor'
        })
        if ($actorStatusBlock.Count -ne 1) { throw 'Missing unique native beam gameActor status block.' }
        $beamStatuses = $actorStatusBlock[0].ToFullString()
    }
    $sources += Generated 'FreezeNativeBeam.cs' ('using UnityEngine; using System.Runtime.CompilerServices; public partial class BasicBeamController { [MethodImpl(MethodImplOptions.NoInlining)] public void FrameUpdate() {' +
        'if (State == BeamState.Charging) {' + $chargeIncrement[0].ToFullString() + 'if (' + $chargeGate[0].Condition + ') State = BeamState.Firing; return; }' + $firingGate[0].ToFullString() +
        'foreach (SpeculativeRigidbody speculativeRigidbody in targets) { bool isAlive3 = !speculativeRigidbody.healthHaver.IsDead; float num6 = projectile.baseData.damage * BraveTime.DeltaTime; string empty = projectile.OwnerName; PixelCollider pixelCollider = speculativeRigidbody.PixelColliders[0];' + $beamText +
        $beamStatuses +
        ' GameManager.Instance.PrimaryPlayer.DoPostProcessBeamTick(this, speculativeRigidbody, BraveTime.DeltaTime); } if (tail != null) tail(); }}')
    foreach ($name in @('GameActorEffect','GameActorFreezeEffect','RuntimeGameActorEffectData','ActorEffectResistance','EffectResistanceType','DevolverModifier','DevolverTier')) {
        $sources += Join-Path $nativeRoot ($name + '.cs')
    }
    $boundary = [IO.File]::ReadAllText($devolverFixture)
    $boundary = Mutate $boundary 'public sealed partial class Gun { public int PickupObjectId; }' 'public sealed partial class Gun { }'
    $boundaryRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($boundary).GetRoot()
    $remove = @($boundaryRoot.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -in @(
            'BasicBeamController','SpawnManager','BehaviorSpeculator','GameActorFreezeEffect','PassiveItem','BulletStatusEffectItem','ChaosBulletsItem')) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ApplyEffect' -and $_.Parent.Identifier.ValueText -ceq 'GameActor') -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Parent.Identifier.ValueText -ceq 'PlayerController' -and
            $_.Declaration.Variables.Identifier.ValueText -ccontains 'passiveItems')
    } | Sort-Object { $_.Span.Start } -Descending)
    if ($Suite -in @('ExplosionFreeze','Blank')) {
        $remove += @($boundaryRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'CoreDamageTypes' })
        $remove = $remove | Sort-Object { $_.Span.Start } -Descending
    }
    if ($Suite -eq 'Blank') {
        $remove += @($boundaryRoot.DescendantNodes() | Where-Object {
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -in @('KnockbackDoer','DungeonData')) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'PeerHandle') -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EnvironmentAttributionSlot')
        })
        $remove = $remove | Sort-Object { $_.Span.Start } -Descending
    }
    if ($Suite -eq 'HealthFire') {
        $remove += @($boundaryRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EnvironmentAttributionSlot'
        })
        $remove = $remove | Sort-Object { $_.Span.Start } -Descending
    }
    foreach ($node in $remove) { $boundary = $boundary.Remove($node.Span.Start, $node.Span.Length) }
    if ($Suite -eq 'Freeze') {
        # Keep the native roll, prefab selection and call in the actual Harmony target, not in a fixture helper.
        $collision = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Members $projectile 'Projectile' @('OnRigidbodyCollision'))).GetRoot()
        $proc = @($collision.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().StartsWith('CanTransmogrify &&') })
        if ($proc.Count -ne 1) { throw 'Missing unique native projectile transmogrify branch.' }
        $boundary = Mutate $boundary 'Dispatch(body);' ('SpeculativeRigidbody otherRigidbody = body; bool killedTarget;
            HandleDamageResult handleDamageResult = HandleDamage(body, body.PixelColliders[0], out killedTarget, body.gameActor as PlayerController);
            bool flag = handleDamageResult != HandleDamageResult.NO_HEALTH;
            if (flag && OnHitEnemy != null) OnHitEnemy(this, body, killedTarget);' + $proc[0].ToFullString())
        $result.boundary += ' Ordinary collision executes the native CanTransmogrify branch after damage and OnHitEnemy; other collision traversal remains a fixture.'
    }
    foreach ($class in @('Object','GameObject','Component','BraveBehaviour','GameActor','PlayerController','GameManager','RoomHandler','PixelCollider','SpeculativeRigidbody','BehaviorSpeculator','ExplodeOnDeath','Mathf','Vector2','Vector3','Quaternion','Random')) {
        $boundary = [regex]::Replace($boundary, "public (?:sealed )?class $class\b", "public partial class $class")
        $boundary = $boundary.Replace("public struct $class", "public partial struct $class")
    }
    $boundary = $boundary.Replace('public static class Mathf', 'public static partial class Mathf').Replace('public static class Random', 'public static partial class Random')
    $boundary = $boundary.Replace('        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
', '')
    $boundary = $boundary.Replace('public object healthEffect, speedEffect, charmEffect, freezeEffect, cheeseEffect, bleedEffect, fireEffect;', 'public GameActorEffect healthEffect, speedEffect, charmEffect, freezeEffect, cheeseEffect, bleedEffect, fireEffect;')
    $boundary = $boundary.Replace('List<object> statusEffectsToApply = new List<object>()','List<GameActorEffect> statusEffectsToApply = new List<GameActorEffect>()')
    $boundary = $boundary.Replace('AnimatorBoundary spriteAnimator', 'tk2dSpriteAnimator spriteAnimator').Replace('new AnimatorBoundary()', 'new tk2dSpriteAnimator()')
    $boundary = $boundary.Replace('None = 0, Fire = 4', 'None = 0, Ice = 2, Fire = 4')
    $boundary = $boundary -replace '(Normal, DoT, Collision, (?:Environment, )?BlackBullet, Unstoppable)(?=\s*\})', '$1, DamageOverTime = DoT'
    $boundary = $boundary.Replace('currentHealth = Math.Max(0f, currentHealth - damage);','currentHealth = Math.Max(0f, currentHealth - damage); if (IsDead && OnPreDeath != null) OnPreDeath(direction);')
    if ($Suite -eq 'HealthFire') {
        $boundary = Mutate $boundary 'public static float value { get { draws++; return sample; } }' 'public static float value { get { draws++; return samples.Count > 0 ? samples.Dequeue() : sample; } }'
    }
    if ($Suite -eq 'ExplosionFreeze') {
        $boundary = $boundary.Replace('public sealed class CollisionData ', 'public sealed partial class CollisionData ').Replace('public sealed class Dungeon ', 'public sealed partial class Dungeon ')
        $boundary = $boundary.Replace('public class MonoBehaviour', 'public partial class MonoBehaviour')
        $boundary = Mutate $boundary 'return !ReferenceEquals(value, null);' 'return !ReferenceEquals(value, null) && !value.destroyRequested && (!(value is Component) || !((Component)value).gameObject.destroyRequested);'
        $boundary = Mutate $boundary 'IsGone, HasBeenEngaged = true;' 'IsGone;'
        $boundary = Mutate $boundary 'actor.healthHaver.currentHealth = health;' 'actor.healthHaver.currentHealth = health; actor.healthHaver.healthHaver = actor.healthHaver;'
        $boundary = Mutate $boundary 'actor.specRigidbody.PixelColliders.Add(new PixelCollider());' 'actor.specRigidbody.PixelColliders.Add(new PixelCollider()); actor.healthHaver.specRigidbody = actor.specRigidbody;'
    }
    if ($Suite -eq 'Blank') {
        $boundary = $boundary.Replace('public class MonoBehaviour', 'public partial class MonoBehaviour')
        $boundary = $boundary.Replace('public SpeculativeRigidbody specRigidbody;', 'public SpeculativeRigidbody specRigidbody { get; set; }')
        $boundary = $boundary.Replace('private sealed class Peer', 'private sealed partial class Peer')
        $boundary = Mutate $boundary 'public sealed class DamageCall' 'public sealed partial class DamageCall'
        $boundary = Mutate $boundary 'new DamageCall { damage = damage, source = sourceName, category = damageCategory }' 'new DamageCall { damage = damage, source = sourceName, category = damageCategory, ignoreFrames = ignoreInvulnerabilityFrames, ignoreCaps = ignoreDamageCaps }'
        $boundary = Mutate $boundary 'private void LogBoth(string text) { }' 'private void LogBoth(string text) { blankLogs.Add(text); }'
        $boundary = Mutate $boundary 'public IntVector2 ToIntVector2(VectorConversions conversion) { return new IntVector2(); }' ''
        $boundary = Mutate $boundary 'public enum VectorConversions { Floor }' ''
        $boundary = $boundary.Replace('public static float value { get { draws++; return sample; } }', 'public static float value { get { draws++; return samples.Count > 0 ? samples.Dequeue() : sample; } }')
        $boundary = $boundary.Replace('actor.healthHaver.currentHealth = health;', 'actor.healthHaver.currentHealth = health; actor.healthHaver.healthHaver = actor.healthHaver;')
        $boundary = $boundary.Replace('actor.specRigidbody.PixelColliders.Add(new PixelCollider());', 'actor.specRigidbody.PixelColliders.Add(new PixelCollider()); actor.healthHaver.specRigidbody = actor.specRigidbody;')
        $healthRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Native 'HealthHaver')).GetRoot()
        $directional = @($healthRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ApplyDamageDirectional'
        })[0]
        $cap = @($directional.Body.Statements | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq '!m_player && !ignoreInvulnerabilityFrames && damage <= 999f && !ignoreDamageCaps'
        })
        $invulnerability = @($directional.Body.Statements | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'ignoreInvulnerabilityFrames'
        })
        if ($cap.Count -ne 1 -or $invulnerability.Count -ne 1) { throw 'Missing native HealthHaver caps or invulnerability branch.' }
        $boundary = Mutate $boundary 'if (!IsVulnerable) return;' $invulnerability[0].ToFullString()
        $boundary = Mutate $boundary 'currentHealth = Math.Max(0f, currentHealth - damage);' ($cap[0].ToFullString() + 'if (damage <= 0f) return; currentHealth = Math.Max(0f, currentHealth - damage);')
        $capFields = Members (Native 'HealthHaver') 'HealthHaver' @('m_damageCap','m_bossDpsCap','m_recentBossDps')
        $sources += Generated 'BlankNativeHealthCaps.cs' ('public partial class HealthHaver {' + ($capFields -join "`n") + '}')
    }
    $sources += Generated 'FreezeSharedBoundary.cs' $boundary
    if ($Suite -eq 'Wolf') {
        $sharedFixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'FreezeHitTests.cs'))
        $sharedFixture = Mutate $sharedFixture 'public class AIAnimator : UnityEngine.Object' 'public partial class AIAnimator : Component'
        $sharedFixture = Mutate $sharedFixture 'public static class BraveUtility' 'public static partial class BraveUtility'
        $sharedFixture = Mutate $sharedFixture 'public struct Color' 'public partial struct Color'
        $sharedFixture = Mutate $sharedFixture 'public static T Instantiate<T>(T original) where T : Object { return original; }' 'public static T Instantiate<T>(T original) where T : Object { return WolfVfxBoundary.Instantiate(original); }'
        $sources += Generated 'WolfSharedFixture.cs' $sharedFixture
    }
    else { $sources += Join-Path $PSScriptRoot 'FreezeHitTests.cs' }
    if ($Suite -eq 'Blank') {
        $blank = Product 'EtgMultiplayerBlanks.cs'
        switch ($BlankNegativeControl) {
            'blank-repeat' {
                $blank = Mutate $blank 'remoteBlankReflections.Contains(projectile)' 'false'
                $expected = 'FAIL H3 expansion reflects exactly once'
            }
            'blank-overprotect' {
                $blank = Mutate $blank 'remoteBlankReflections.Contains(projectile)' 'true'
                $expected = 'FAIL H3 unmarked ownerless shot remains blankable'
            }
            'blank-pool-reuse' {
                $blank = Mutate $blank 'remoteBlankReflections.Remove(__0);' 'return;'
                $expected = 'FAIL H3 pooled shot is blankable after deregistration'
            }
            'blank-registry-reset' {
                $blank = Mutate $blank 'remoteBlankReflections.Clear();' ''
                $expected = 'FAIL H3 registry reset releases reflected shot'
            }
            'missing-gold-transpiler' {
                $blank = Mutate $blank 'transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BlankNativeDamageTranspiler"),' ''
                $expected = 'FAIL Gold center receives one native60 False'
            }
            'gold-radius' {
                $blank = Mutate $blank 'radius = Mathf.Max(radius, blankDamageCapability.damageRadius);' ''
                $expected = 'FAIL Gold outside7 inside25 receives one native60 False'
            }
            'gold-instance' {
                $blank = Mutate $blank 'ReferenceEquals(silencer, blankDamageSilencer) && blankDamageCapability != null' 'blankDamageCapability != null'
                $expected = 'FAIL Gold nested silencer avoids outer bonus then resumes correct damage True'
            }
            'gold-caps' {
                $blank = Mutate $blank 'Exploder.DoRadialDamage(damage, position, radius, damagePlayers, damageEnemies, ignoreDamageCaps, hitVFX);' 'Exploder.DoRadialDamage(damage, position, radius, damagePlayers, damageEnemies, true, hitVFX);'
                $expected = 'FAIL Gold combined110 passes through real per-hit cap once False'
            }
            'gold-restore' {
                $blank = Mutate $blank 'blankDamageSilencer = previousSilencer;' 'blankDamageSilencer = null;'
                $blank = Mutate $blank 'blankDamageCapability = previousCapability;' 'blankDamageCapability = null;'
                $expected = 'FAIL Gold nested context restores outer then clears root False'
            }
            'missing-additional' {
                $blank = Mutate $blank 'blankAdditionalEffects(silencer, item, center, null);' ';'
                $expected = 'FAIL native additional delegate executes configured stun 322'
            }
            'missing-force' {
                $blank = Mutate $blank '140f * (capability != null ? capability.forceMultiplier : 1f)' '140f'
                $expected = 'FAIL duplicate 322 force25 follows native distance attenuation once'
            }
            'missing-owner-scope' {
                $blank = Mutate $blank 'applyingFreezeHitSlot = pending.slot;' ''
                $blank = Mutate $blank 'plugin.applyingFreezeHitSlot = 0;' ''
                $expected = 'FAIL blank direct and natural thaw retain owner and room False'
            }
            'duplicate-effects' {
                $request = (Members $blank 'EtgMultiplayerPlugin' @('HandleBlankUsed')) -join "`n"
                $mutatedRequest = Mutate $request 'blankRequestsDuplicate++;' @'
blankRequestsDuplicate++;
if (decision.State == TxnState.Executed)
    ExecuteBlankEffect(new Vector2(x, y), radius, timeAtMaxRadius,
        (packet[6] & BlankFlagSilent) != 0, (packet[6] & BlankFlagBreaksWalls) != 0,
        (packet[6] & BlankFlagBreaksObjects) != 0, true, ReadBlankCapability(packet, connection.assignedSlot));
'@
                $blank = Mutate $blank $request $mutatedRequest
                $expected = 'FAIL completed retry never rerolls freeze 0.49'
            }
        }
        $blankRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($blank).GetRoot()
        $blankClass = @($blankRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })[0]
        $blankPieces = @($blankClass.Members | Where-Object {
            $_ -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or $_.Identifier.ValueText -notin @(
                'CurrentBranchId','BeginBlankFloorNamespace','FlushSlowHandlerSamples')
        } | ForEach-Object ToFullString)
        $blankPieces += Members (Product 'EtgMultiplayerEnemyStatus.cs') 'EtgMultiplayerPlugin' @('EnemyStunPrefix')
        $blankPieces += Members (Product 'EtgMultiplayerIdentity.cs') 'EtgMultiplayerPlugin' @('ProtocolRevision')
        $blankPieces += Members (Product 'EtgMultiplayerLifecycle.cs') 'EtgMultiplayerPlugin' @('localDowned','IsCoopDown','CoopLife','coopLives','LifePhaseAlive','LifeReasonNone','LifeReasonMidRunWait','LifeProfileNone')
        $blankPieces += Members (Product 'EtgMultiplayerVitals.cs') 'EtgMultiplayerPlugin' @('PlayerVitals','playerVitals')
        $blankPieces += Members (Product 'EtgMultiplayerFriendshipCookie.cs') 'EtgMultiplayerPlugin' @('cookieRevivingPlayer')
        $hero = Product 'EtgMultiplayerHeroSacrifice.cs'
        $blankPieces += Members $hero 'EtgMultiplayerPlugin' @('heroSacrificePlayer')
        $heroRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($hero).GetRoot()
        $revivalKind = @($heroRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'CoopRevivalKind' })[0]
        $sources += Generated 'BlankCoopRevivalKind.cs' ('namespace EtgMultiplayer {' + $revivalKind.ToFullString() + '}')
        $equipmentPage = Members (Product 'EtgMultiplayerVitalsEquipmentWire.cs') 'VitalsEquipmentWire' @('Page')
        $sources += Generated 'BlankVitalsEquipmentPage.cs' ('namespace EtgMultiplayer { internal static class VitalsEquipmentWire {' + $equipmentPage + '}}')
        $blankPieces += Members $mod 'EtgMultiplayerPlugin' @('EnemyIdForActor')
        $blankCompatStubs = "`nprivate readonly Dictionary<SilencerInstance, int> duelBlankerSlots = new Dictionary<SilencerInstance, int>();`nprivate readonly Dictionary<Projectile, int> remoteProjectileIds = new Dictionary<Projectile, int>();`nprivate void RegisterCoopPastDuelBlanker(SilencerInstance silencer, int blankerSlot) { if (silencer != null) duelBlankerSlots[silencer] = blankerSlot; }`npublic static void CoopPastDuelBlankRangePostfix(Vector2 centerPoint, float radius, PlayerController user) { }`n"
        $sources += Generated 'BlankProduct.cs' ('using System; using System.Collections.Generic; using System.Net; using System.Reflection; using System.Reflection.Emit; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($blankPieces -join "`n") + $blankCompatStubs + '}}')
        foreach ($file in @('EtgMultiplayerEffectProfiles.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs')) { $sources += Join-Path $sourceRoot $file }
        $sources += Join-Path $nativeRoot 'CoreDamageTypes.cs'
        $sources += Join-Path $nativeRoot 'VectorConversions.cs'
        $vectorConversion = Members (Native 'Vector2Extensions') 'Vector2Extensions' @('ToIntVector2')
        $sources += Generated 'BlankNativeVectorConversion.cs' ('using UnityEngine; public static class Vector2Extensions {' + $vectorConversion + '}')
        foreach ($selection in @(
            @('SilencerInstance','TriggerSilencer','HandleSilence','DestroyBulletsInRange','CleanupDistortion','ProcessBlankModificationItemAdditionalEffects','s_MaxRadiusLimiter','m_camera','m_distortionMaterial','dIntensity','dRadius','ForceNoDamage','UsesCustomProjectileCallback','OnCustomBlankedProjectile','GetCenterPointInScreenUV'),
            @('PassiveReflectItem','ReflectBullet'),
            @('PlayerController','ForceBlank','IsGhost'), @('Exploder','DoRadialDamage','DoRadialKnockback'),
            @('BraveMathCollege','ClosestPointOnLineSegment','ClosestPointOnRectangle','DistToRectangle'))) {
            $class = $selection[0]
            $nativePieces = Members (Native $class) $class $selection[1..($selection.Length - 1)]
            $sources += Generated ("BlankNative$class.cs") ('using System; using System.Collections; using System.Collections.Generic; using System.Collections.ObjectModel; using UnityEngine; using Dungeonator; public partial class ' + $class + ' {' + ($nativePieces -join "`n") + '}')
        }
        $blankItemRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Native 'BlankModificationItem')).GetRoot()
        $itemFields = $blankItemRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Parent.Identifier.ValueText -ceq 'BlankModificationItem' } | ForEach-Object ToFullString
        $sources += Generated 'BlankNativeItemFields.cs' ('public class BlankModificationItem : PassiveItem {' + ($itemFields -join "`n") + '}')
        $explosionBoundaryRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ExplosionFreezeTests.cs'))).GetRoot()
        $reused = @($explosionBoundaryRoot.DescendantNodes() | Where-Object {
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax]) -and
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and $_.Parent.Name.ToString() -ceq 'UnityEngine' -and $_.Identifier.ValueText -notin @('Object','MonoBehaviour')
        } | ForEach-Object ToFullString)
        $sources += Generated 'BlankUnityBoundary.cs' ('using System; using System.Collections; using System.Collections.Generic; using UnityEngine; namespace UnityEngine {' + ($reused -join "`n") + '}')
        $outside = @($explosionBoundaryRoot.ChildNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -in @(
                'PixelCollider','SpeculativeRigidbody','HealthHaver','PassiveItem','MinorBreakable','StaticReferenceManager')
        } | ForEach-Object ToFullString)
        $sources += Generated 'BlankActorBoundary.cs' ('using System; using System.Collections.Generic; using UnityEngine;' + ($outside -join "`n"))
        $sources += Join-Path $PSScriptRoot 'BlankCapabilityTests.cs'
        $result.boundary = 'Complete native SilencerInstance.TriggerSilencer/ProcessBlankModificationItemAdditionalEffects, PlayerController.ForceBlank, Exploder.DoRadialDamage/DoRadialKnockback, geometry and Vector2.ToIntVector2; real Harmony Blank installer/private delegate/Gold call-edge transpiler, production Emit/HandleBlankUsed/TickDeferredBlanks/ExecuteHostBlank/profile/ACK and reliable ledger. The reflection cases advance the actual HandleSilence iterator, DestroyBulletsInRange and PassiveReflectItem.ReflectBullet; physics contacts, audio, rendering and Unity scheduling are not executed. Shared native Freeze application/EffectTick/IsFinished/OnEffectRemoved, BehaviorSpeculator.Stun/Interrupt/EndContinuousBehavior, ExplodeInRadius.EndContinuousUpdate and production Combat damage/room attribution. Exact HealthHaver.ApplyDamageDirectional invulnerability and per-hit/boss-DPS cap branches run inside the shared health boundary; unrelated HealthHaver modifier/death internals remain outside scope. Gold ForceNoDamage case sets the native flag at Trigger entry. Nested/throwing calls are synthetic drivers injected by a test prefix on DoRadialKnockback, proving scope behavior only: native knockback has no such callback and no natural nested trigger or damage-callback blank is claimed. Gold negative controls are targeted mutations, not reconstruction of the old manual damage loop. Pickup DB values are configured resource boundaries; 325 fire/poison internals are sinks and their DOT attribution is not tested. Coordinate-to-room registry, health subtraction, physical knockback, empty FreezeCrystals and VFX are boundaries. Each target exposes one body rigidbody; multiple-body traversal is not tested. Health death does not deregister active-room/global lists, so live-list removal and skipped-enemy iteration are not validated. Native client room excludes network replicas but includes legitimate local actors. No Unity/Steam/game execution; no visual or scheduler acceptance.'
    }
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    foreach ($name in @('mscorlib.dll','System.dll','System.Core.dll')) { $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework $name))) }
    $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $core '0Harmony.dll')))
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    $parseOptions = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default
    if ($Suite -eq 'Freeze') { $parseOptions = $parseOptions.WithPreprocessorSymbols([string[]]@('DIRECT_GUN_TESTS')) }
    if ($Suite -in @('Stun','Blank')) { $parseOptions = $parseOptions.WithPreprocessorSymbols([string[]]@('STUN_TESTS')) }
    if ($Suite -eq 'HealthFire') { $parseOptions = $parseOptions.WithPreprocessorSymbols([string[]]@('STUN_TESTS','HEALTH_FIRE_TESTS')) }
    if ($Suite -eq 'ExplosionFreeze') { $parseOptions = $parseOptions.WithPreprocessorSymbols([string[]]@('EXPLOSION_TESTS')) }
    foreach ($path in $sources) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $parseOptions, $path))
    }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName($Suite + 'Entry')
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($Suite + 'HitTests', $trees.ToArray(), $references.ToArray(), $options)
    $stream = [IO.File]::Create($executable)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
    $result.compileExit = if ($emitted.Success) { 0 } else { 1 }
    $emitted.Diagnostics | ForEach-Object ToString | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw "$Suite fixture compilation failed; see compile.log." }
    $testOutput = @(& $executable $core $result.negativeControl 2>&1)
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
    if (-not ($testOutput -match ('^' + $Suite.ToUpperInvariant() + ' checks='))) { throw 'Missing completed fixture summary.' }
    if ($Suite -in @('Blank','HealthFire','Wolf') -and ($testOutput -match '^FAIL case ')) { throw 'Unexpected case exception; not negative-control evidence.' }
    if ($result.negativeControl -ne 'none') {
        if ($result.testExit -ne 1 -or -not ($testOutput -contains $expected)) { throw 'Negative control escaped its intended assertion.' }
        $result.status = 'NEGATIVE_CONTROL_REFUTED'
    } else {
        if ($result.testExit -ne 0) { throw "$Suite fixture failed; see test.log." }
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
