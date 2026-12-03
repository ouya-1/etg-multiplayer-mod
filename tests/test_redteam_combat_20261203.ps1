param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$GameDirectory,
    [ValidateSet('Current','ReplicaBomb','RoomBeforeTick','ScopeLeak','WatchLeak','WrongBossOwner','HostBossTwice')]
    [string]$Control = 'Current'
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (Test-Path -LiteralPath $out) { throw 'Use a fresh output directory.' }
$null = New-Item -ItemType Directory -Path $out
$src = Join-Path $project 'src'
$product = Join-Path $out 'Combat.cs'
& (Join-Path $project 'tools/extract_product_members.ps1') -Source $src -Out $product -Usings @('System.Collections','System.Reflection','Dungeonator','HarmonyLib') -Members @{
    'EtgMultiplayerMasteryHiddenFloor.cs' = @('BombCompanionAppProjectileTranspiler','BombCompanionAppRetireProjectile','RetireBombCompanionAppProjectiles')
    'EtgMultiplayerProjectiles.cs' = @('watchedProjectiles','WatchProjectile','OnNetworkProjectileDestroyed','OnWatchedProjectileDestroying')
    'EtgMultiplayerCompatShadowGuns.cs' = @('firedShotSources','ForgetFiredShot')
    'EtgMultiplayerRooms.cs' = @('RoomRecordSize','NetworkRoom','networkRooms','?roomStateIncoming','NetworkRoomKey','ClientRoomClearWitness',
        'clientRoomClearWitnesses','clientRoomClearEnemyRooms','ClientRoomClearBirthStamp','pendingClientRoomClearBirths',
        'latestClientRoomSequence','CaptureClientRoomClearBirth','ResolveClientRoomClearBirth','AdvanceRoomClearBirthSequence',
        'HandleRoomState','GetClientRoomClearWitness',
        'NoteClientRoomClearBirth','NoteClientRoomClearTerminal','ConsumeClientRoomClear')
    'EtgMultiplayerCombat.cs' = @('NativeCombatOwner','nativeCombatOwner','nativeCombatDeathOwners','LocalCombatOwnerSlot','CaptureNativeCombatOwner',
        'NativeCombatOwnerSlot','PinballOwnerSlot','EnterNativeCombatOwner','InstallNativeCombatOwnerHooks',
        'SwordCombatOwnerPatch','PinballCombatOwnerPatch','OrbitalCombatOwnerPatch','DelayedCombatOwnerPatch','TryFindEnemy',
        'NetworkDamagePrefix','BeforeEnemyDamage','DamageObservation')
    'EtgMultiplayerInstantSingle.cs' = @('EnemyHitInstantSingle')
}
$native = [IO.File]::ReadAllText((Join-Path $game 'multiplayer_mod/decompiled/BombCompanionAppItem.cs'))
$tail = [regex]::Match($native, '(?ms)^\s*List<Projectile> list = new List<Projectile>\(\);.*?^\t\}')
if (!$tail.Success) { throw 'Native iBomb projectile loop missing.' }
$nativeOut = Join-Path $out 'NativeBomb.cs'
[IO.File]::WriteAllText($nativeOut, 'using System.Collections.Generic; using System.Runtime.CompilerServices; public partial class BombCompanionAppItem { [MethodImpl(MethodImplOptions.NoInlining)] public void DoEffect() {' + $tail.Value + '}')
$gameHealth = [IO.File]::ReadAllText((Join-Path $game 'multiplayer_mod/decompiled/HealthHaver.cs'))
$nativeMultiply = [regex]::Match($gameHealth, '(?ms)^\t\tif \(IsBoss && !string\.IsNullOrEmpty\(damageSource\)\)\s*\{.*?^\t\t\}')
if (!$nativeMultiply.Success) { throw 'Native boss source multiplier missing.' }
$combat = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerCombat.cs'))).GetRoot()
$setup = 'bool IsBoss = true, nativeInstantSingle = true, nativeBlueGuonOrbital = false, nativePlayerExplosion = false, nativePlayerChainLightning = false, nativePlayerInstantEffect = false, nativeBlackHoleNova = false, nativePlayerKnife = false; var connection = new { assignedSlot = 2 }; var hit = new { connection = connection };'
$replay = @()
foreach ($method in 'HandleEnemyHit', 'DrainDeferredHostHits') {
    $node = @($combat.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $method })
    $call = @($node[0].DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'ApplyRemoteEnemyDamage' })
    if ($node.Count -ne 1 -or $call.Count -ne 1) { throw "Expected one authoritative native damage call in $method." }
    $expression = $call[0].ArgumentList.Arguments[3].Expression.ToString()
    if ($Control -eq 'HostBossTwice') { $expression = 'nativeInstantSingle ? "primaryplayer" : (' + $expression + ')' }
    $replay += "private static float Test${method}Boss(float damage) { $setup string damageSource = $expression; $($nativeMultiply.Value) return damage; }"
}
$replayOut = Join-Path $out 'HostBossReplay.cs'
[IO.File]::WriteAllText($replayOut, 'using System; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($replay -join "`n") + '} }')
$code = [IO.File]::ReadAllText($product)
switch ($Control) {
    ReplicaBomb { $code = $code.Replace('(plugin.remoteProjectileIds.ContainsKey(projectile) || plugin.preparedProjectileIds.ContainsKey(projectile))', 'false') }
    RoomBeforeTick { $code = $code.Replace('if (pair.Value.enemies > 0) GetClientRoomClearWitness(pair.Key).seenEnemyCount = true;', '') }
    ScopeLeak { $code = $code.Replace('private static void Finalizer(NativeCombatOwner __state) { nativeCombatOwner = __state; }', 'private static void Finalizer(NativeCombatOwner __state) { }') }
    WatchLeak { $code = $code.Replace('plugin.OnNetworkProjectileDestroyed(__instance);', 'GC.KeepAlive(plugin);') }
    WrongBossOwner { $code = $code.Replace('|| nativePlayerDamageFlags == EnemyHitInstantSingle','') }
}
if ($Control -notin @('Current','HostBossTwice') -and $code -ceq [IO.File]::ReadAllText($product)) { throw 'Negative control did not change a product member.' }
[IO.File]::WriteAllText($product, $code)
foreach ($dependency in '0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll') {
    Copy-Item -LiteralPath (Join-Path $game "BepInEx/core/$dependency") -Destination $out
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'RedteamCombatFixture.exe'
& $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 -optimize+ -r:System.dll -r:System.Core.dll "-out:$exe" "-r:$out/0Harmony.dll" `
    $product $nativeOut $replayOut (Join-Path $src 'EtgMultiplayerScopedNativeIterator.cs') (Join-Path $PSScriptRoot 'RedteamCombat20261203Fixture.cs') 2>&1 | Tee-Object -FilePath (Join-Path $out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "Combat fixture did not compile: $out" }
$run = @(& $exe | Tee-Object -FilePath (Join-Path $out 'run.log'))
$exit = $LASTEXITCODE
$run
if ($Control -eq 'Current' -and $exit -ne 0) { throw "Combat fixture failed: $out" }
if ($Control -ne 'Current') {
    $expected = switch ($Control) {
        ReplicaBomb { 'FAIL iBomb keeps replicated bullets' }
        RoomBeforeTick { 'FAIL accepted enemy count survives two packets before a frame' }
        ScopeLeak { 'FAIL exception restores outer sword owner' }
        WatchLeak { 'FAIL actual OnDestroy forgets source and detaches watcher' }
        WrongBossOwner { 'FAIL instant single uses sender boss factor' }
        HostBossTwice { 'FAIL instant single replay never multiplies with host boss factor' }
    }
    if ($exit -ne 1 -or $run -cnotcontains $expected) { throw "Expected behavioral failure not observed: $out" }
}
