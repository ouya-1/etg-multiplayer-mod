#requires -Version 7.0
param(
    [string]$Out,
    [ValidateSet('None','Collision','Duplicate','Source','DeathFlag','Freeze','Mask')][string]$Mutation='None',
    [string]$NativeRoot='C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [string]$CoreDirectory='C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core'
)
$ErrorActionPreference='Stop'
$project=Split-Path -Parent $PSScriptRoot
if(-not $Out) { $Out=Join-Path $project ('build/roll-damage-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff')+'-'+$Mutation) }
$Out=[IO.Path]::GetFullPath($Out)
if(Test-Path -LiteralPath $Out) { throw 'Use a fresh test output directory.' }
$null=New-Item -ItemType Directory -Path $Out
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Members([string]$text,[string]$class,[string[]]$names) {
    $root=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $owner=@($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $class })
    $seen=[Collections.Generic.HashSet[int]]::new()
    foreach($name in $names) {
        $found=@($owner.Members | Where-Object {
            if($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
            else { $_.Identifier.ValueText -ceq $name }
        })
        if($found.Count -ne 1) { throw "Missing unique member $class.$name" }
        if($seen.Add($found[0].Span.Start)) { $found[0].ToFullString() }
    }
}
function Product([string]$name) { [IO.File]::ReadAllText((Join-Path $project ('src/'+$name))) }
function Generated([string]$name,[string]$text) {
    $path=Join-Path $Out $name
    [IO.File]::WriteAllText($path,$text)
    $path
}
$names=@('MsgEnemyHit','MsgEnemyHitAck','pendingEnemyHits','pendingEnemyHitsDroppedNoSession','hostHitRequestsReceived',
    'hostHitUnexplainedLast','preHitHealth','hostHitEnemyDead','hitHistories','nextHitSequence','applyingHitSlot',
    'applyingEffectAttributionSlot','landingRemoteHit','applyingEffectSlot','effectCauseSlot','effectCauseUntil',
    'enemyHitsReported','enemyHitsApplied','appliedHitOrdinal','HostHitsPerFrameInline','HostHitQueueCapacity',
    'HostHitQueueCapacityPerConnection','deferredHostHitQueues','deferredHostHitCount','deferredHostHitCursor',
    'hostHitsQueueRejected','hostHitsDeferred','hostHitsAppliedDeferred','hostHitsQueueMax','hostHitsInlineOverflow',
    'DeferredHostHitQueue','DeferredHitQueueFor','DequeueFairHit','DeferredHostHit','PendingEnemyHit','hostHitBudget',
    'HitHistory','DamageObservation','InstallCombatHooks','NetworkDamagePrefix','BeforeEnemyDamage','TryFindEnemy',
    'QueueEnemyHit','HandleEnemyHit','DrainDeferredHostHits','BuildHitAck','HandleEnemyHitAck','TickCombat',
    'HostHitsPerFrameDrain','statsTimer','StatsSnapshotSeconds')
$pieces=@(Members (Product 'EtgMultiplayerCombat.cs') 'EtgMultiplayerPlugin' $names)
$pieces+=Members (Product 'EtgMultiplayerPlayerOrbitalDamage.cs') 'EtgMultiplayerPlugin' @('EnemyHitNativeBlueGuon')
$pieces+=Members (Product 'EtgMultiplayerMod.cs') 'EtgMultiplayerPlugin' @('Magic','PacketSize','BuildPacket','WritePacketHeader')
$pieces+=Members (Product 'EtgMultiplayerWorld.cs') 'EtgMultiplayerPlugin' @('BuildEnemyDeathPacket','ParseDeathRecords')
foreach($pair in @(@('EtgMultiplayerPlayerExplosionDamage.cs','EnemyHitNativePlayerExplosion'),
    @('EtgMultiplayerPlayerChainLightningDamage.cs','EnemyHitNativePlayerChainLightning'),
    @('EtgMultiplayerPlayerLifeOrbBurst.cs','EnemyHitNativePlayerLifeOrbBurst'),
    @('EtgMultiplayerPlayerInstantEffectDamage.cs','EnemyHitNativePlayerInstantEffect'),
    @('EtgMultiplayerKnifeDamage.cs','EnemyHitNativePlayerKnife'))) {
    $pieces+=Members (Product $pair[0]) 'EtgMultiplayerPlugin' @($pair[1])
}
$modRoot=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Product 'EtgMultiplayerMod.cs')).GetRoot()
$deathFlag=@($modRoot.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Statement.ToString() -ceq 'death.flags |= EnemyDeathProfiles.FlagDodgeRollDeath;'
})
if($deathFlag.Count -ne 1) { throw 'Missing authored roll death capture.' }
$deathText=$deathFlag[0].ToFullString()
if($Mutation -eq 'DeathFlag') { $deathText='' }
$pieces+='private static byte CaptureRollDeathFlag(AIActor a,byte variant) { var death=new EnemyDeathDescriptor { variant=variant };var deathAnimator=a.spriteAnimator;'+$deathText+'return death.flags; }'
$sources=@(Generated 'Combat.cs' ('using System;using System.Collections.Generic;using System.Globalization;using System.Reflection;using UnityEngine;using HarmonyLib;namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'+($pieces -join "`n")+'}}'))
$sources+=Join-Path $PSScriptRoot 'NonDevolverCombatStubs.cs'
$sources+=Join-Path $PSScriptRoot 'NonFreezeHitStubs.cs'
$sources+=Join-Path $PSScriptRoot 'NonExplosionFreezeStubs.cs'
$roll=Product 'EtgMultiplayerRollDamage.cs'
switch($Mutation) {
    Collision { $roll=$roll.Replace('if (RollCheckTableRaycast(actor, __2, __0)) __instance.ApplyRollDamage(actor);','') }
    Source { $roll=$roll.Replace('kind == EnemyHitNativePlayerRoll ? "DODGEROLL"','kind == EnemyHitNativePlayerRoll ? "fixture-wrong-roll"') }
    Freeze { $roll=$roll.Replace('if (!__2.aiActor.HasSourcedOverrideColor("freeze")','if (true').Replace('actor.IsFrozen || actor.HasSourcedOverrideColor("freeze")','actor.IsFrozen') }
    Mask { $roll=$roll.Replace('body.RemoveCollisionLayerIgnoreOverride(ReplicaPlayerBodyIgnoreMask)','body.AddCollisionLayerIgnoreOverride(ReplicaPlayerBodyIgnoreMask)') }
}
$sources+=Generated 'Roll.cs' $roll
$native=[IO.File]::ReadAllText((Join-Path $NativeRoot 'PlayerController.cs'))
$nativeRoll=(Members $native 'PlayerController' @('m_rollDamagedEnemies','lockedDodgeRollDirection','OnPreRigidbodyCollision','ApplyRollDamage')) -join "`n"
if($Mutation -eq 'Duplicate') { $nativeRoll=$nativeRoll.Replace('m_rollDamagedEnemies.Add(actor);','') }
$sources+=Generated 'NativeRoll.cs' ('using System;using System.Collections.Generic;using UnityEngine;public partial class PlayerController {'+$nativeRoll+'}')
foreach($file in @('EtgMultiplayerProjectileWire.cs','EtgMultiplayerEnemyDeathProfiles.cs','EtgMultiplayerDeathStreamWire.cs')) { $sources+=Generated $file (Product $file) }
foreach($file in @('SwordDamageStubs.cs','RollDamageStubs.cs','RollDamageFixture.cs')) {
    $sources+=Generated $file ([IO.File]::ReadAllText((Join-Path $PSScriptRoot $file)))
}
$framework=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$refs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach($file in @('mscorlib.dll','System.dll','System.Core.dll')) { $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework $file))) }
foreach($file in @('0Harmony.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll')) {
    $path=Join-Path $Out $file
    Copy-Item -LiteralPath (Join-Path $CoreDirectory $file) -Destination $path
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
}
$trees=[Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach($path in $sources) { $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path),[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default,$path)) }
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
$compilation=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('RollDamageFixture',$trees.ToArray(),$refs.ToArray(),$options)
$exe=Join-Path $Out 'RollDamageFixture.exe'
$stream=[IO.File]::Create($exe)
try { $result=$compilation.Emit($stream) } finally { $stream.Dispose() }
$result.Diagnostics | ForEach-Object ToString | Set-Content -LiteralPath (Join-Path $Out 'compile.log')
if(-not $result.Success) { $result.Diagnostics | ForEach-Object ToString;throw 'Roll fixture compile failed.' }
$output=& $exe 2>&1
$exit=$LASTEXITCODE
$output | Tee-Object -FilePath (Join-Path $Out 'result.txt')
$expected=@{
    Collision='FAIL native roll list deduplicates preCollision/postfix and repeat contacts'
    Duplicate='FAIL native OnRolledIntoEnemy fires once on owning client'
    Source='FAIL host roll source and participant attribution'
    DeathFlag='FAIL client resolves same authored slime roll death'
    Freeze='FAIL no unintended roll damage or buff: freeze-mirror'
    Mask='FAIL roll start enables player contact'
}
$pass=if($Mutation -eq 'None') { $exit -eq 0 } else { $exit -eq 1 -and ($output -join "`n").Contains($expected[$Mutation]) }
[ordered]@{pass=$pass;exit=$exit;mutation=$Mutation;nativeUnity=$false;window='NOT_USED';boundary='Native roll methods, actual Harmony hooks and Combat request/queue/retry run against CLR health/physics/transport models; Unity collision scheduling and native death animation playback are not executed.'} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Out 'result.json')
if(-not $pass) { throw "Roll test failed: $Out" }
Write-Output "PASS $Mutation evidence=$Out"
