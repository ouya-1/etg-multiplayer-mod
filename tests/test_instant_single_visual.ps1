#requires -Version 7.0
param(
    [ValidateSet('None', 'DropSpawnTwo', 'DropSpawnThree', 'DropSpawnFour', 'CaptureSpawnPose',
        'NoWhite', 'NoSticky', 'OnePose', 'WrongGun', 'TrustPossibleGun', 'NoDedup', 'WrongBinding', 'NoAddressCheck', 'TrustMappedGun')]
    [string]$Mutation = 'None',
    [string]$SourceDirectory = '',
    [Parameter(Mandatory)][string]$ResourceFile,
    [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$productSource = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path $project 'src' }
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-r18-instant-visual-'
$result = [ordered]@{ status = 'blocked'; mutation = $Mutation; sourceDirectory = $productSource;
    nativeExecution = $false; networkExecution = $false; window = 'NOT_USED'; runs = $run.Runs;
    compileExit = $null; testExit = $null; cleanup = 'NOT_ATTEMPTED';
    boundary = 'Both actual product files and ProjectileWire execute with installed Harmony prefix/transpiler/finalizer/postfix. Actual pickup map, shadow approval and gun-ID conversions run on separate fixture databases. Three separate SpawnManager.SpawnVFX overload bodies and unchanged local native InstantDamageOneEnemyProjectile source execute in CLR; original Move named argument syntax is lowered for C#5 only. Unity objects/math, player/enemy/room, PlayEffectOnActor placement, DieInAir hit/death endpoint placement, Spawn pooling, damage endpoint, Pixelator/StickyFriction endpoint, peer admission/envelope/transport are substitutes. No Unity/Steam/game/Wwise/native process, actual visual pixels, SDK reliability, network timing, WINDOW or gameplay acceptance.' }
$failure = $null
try {
    $resource = Get-Content -Raw -LiteralPath $ResourceFile | ConvertFrom-Json
    $targets = @($resource.targets)
    $enabled = @($resource.bindings | Where-Object { $_.criticalSettings.CanCriticalFire -eq 1 })
    if ($targets.Count -ne 1 -or $enabled.Count -ne 1 -or $enabled[0].gunId -ne 537 -or
        $enabled[0].binding -ne 'Gun.CriticalReplacementProjectile' -or
        $targets[0].resolvedReferences.DamagedEnemyVFX.name -ne 'VFX_Explosion_Firework' -or
        @($targets[0].components | Where-Object { $_.class -like '*Sprite*' }).Count -ne 0 -or
        $targets[0].parameters.DoesWhiteFlash -ne 1 -or $targets[0].parameters.DoesStickyFriction -ne 1 -or
        $targets[0].parameters.DoesCameraFlash -ne 0 -or $targets[0].parameters.DoesAmbientVFX -ne 0) {
        throw 'Supplied installed resource snapshot does not match bounded #44 scope.'
    }
    $result.resources = [ordered]@{ enabledGun = 537; disabledSamePointerGun = 761; rootSprite = $false;
        white = [bool]$targets[0].parameters.DoesWhiteFlash; sticky = [bool]$targets[0].parameters.DoesStickyFriction;
        camera = [bool]$targets[0].parameters.DoesCameraFlash; ambient = [bool]$targets[0].parameters.DoesAmbientVFX;
        stickyDuration = $targets[0].parameters.StickyFrictionDuration; effect = 'VFX_Explosion_Firework' }
    foreach ($assembly in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $PSHOME ($assembly + '.dll'))
    }
    $native = [IO.File]::ReadAllText((Join-Path $GameRoot 'multiplayer_mod/decompiled/InstantDamageOneEnemyProjectile.cs'))
    $native = $native.Replace('reverse: true, 0.1f', 'true, 0.1f')
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'InstantDamageOneEnemyProjectile.cs'), $native)
    $actorText = [IO.File]::ReadAllText((Join-Path $GameRoot 'multiplayer_mod/decompiled/GameActor.cs'))
    $actorTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($actorText)
    $actorMethods = @($actorTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -eq 'GameActor' -and $_.Identifier.ValueText -eq 'PlayEffectOnActor' })
    if ($actorMethods.Count -ne 1) { throw 'Expected actual GameActor.PlayEffectOnActor source.' }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'GameActorActual.cs'),
        ('using UnityEngine; public partial class GameActor {' + $actorMethods[0].ToString() + '}'))
    $spawnText = [IO.File]::ReadAllText((Join-Path $GameRoot 'multiplayer_mod/decompiled/SpawnManager.cs'))
    $spawnTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($spawnText)
    $spawnMethods = @($spawnTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'SpawnVFX' })
    if ($spawnMethods.Count -ne 3) { throw 'Expected native three independent SpawnVFX overload bodies.' }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'NativeSpawnVFX.cs'),
        ('using UnityEngine; public partial class SpawnManager {' + (($spawnMethods | ForEach-Object {
            '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]' + $_.ToString()
        }) -join "`n") + '}'))
    $protocol = [IO.File]::ReadAllText((Join-Path $productSource 'EtgMultiplayerProtocol.cs'))
    $magicTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($protocol)
    $magic = @($magicTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -contains 'Magic' })
    if ($magic.Count -ne 1) { throw 'Expected one product WireProtocol.Magic declaration.' }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'ProtocolMagic.cs'),
        ('namespace EtgMultiplayer { public static class WireProtocol {' + $magic[0].ToString() + '}}'))
    $weapons = [IO.File]::ReadAllText((Join-Path $productSource 'EtgMultiplayerWeapons.cs'))
    $gunIds = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($weapons).GetRoot().DescendantNodes() | Where-Object {
        $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and $_.Identifier.ValueText -in 'ToWireGunId', 'FromWireGunId' }
    $policy = [IO.File]::ReadAllText((Join-Path $productSource 'EtgMultiplayerCompatShadowGuns.cs'))
    $shadow = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($policy).GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -eq 'CompatPickupWireMap' }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'GunIds.cs'), ('using System.Collections.Generic; namespace EtgMultiplayer {' +
        $shadow.ToString() + 'public partial class EtgMultiplayerPlugin {' + (($gunIds | ForEach-Object ToString) -join "`n") + '}}'))
    $cecil = Join-Path $GameRoot 'BepInEx/core/Mono.Cecil.dll'
    $assemblyPath = Join-Path $GameRoot 'EtG_Data/Managed/Assembly-CSharp.dll'
    Add-Type -Path $cecil
    $nativeAssembly = [Mono.Cecil.ModuleDefinition]::ReadModule($assemblyPath)
    $nativeType = $nativeAssembly.GetType('InstantDamageOneEnemyProjectile')
    $move = @($nativeType.Methods | Where-Object { $_.Name -eq 'Move' -and $_.Parameters.Count -eq 0 })
    $process = @($nativeType.Methods | Where-Object { $_.Name -eq 'ProcessEnemy' -and $_.Parameters.Count -eq 2 })
    $nativeCalls = @($move[0].Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] } |
        ForEach-Object { $_.Operand.DeclaringType.Name + '::' + $_.Operand.Name })
    $processCalls = @($process[0].Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] } |
        ForEach-Object { $_.Operand.DeclaringType.Name + '::' + $_.Operand.Name })
    if ($move.Count -ne 1 -or $process.Count -ne 1 -or
        $nativeCalls -notcontains 'Pixelator::FadeToColor' -or
        $nativeCalls -notcontains 'Pixelator::TimedFreezeFrame' -or
        $nativeCalls -notcontains 'StickyFrictionManager::RegisterCustomStickyFriction' -or
        $nativeCalls -notcontains 'InstantDamageOneEnemyProjectile::ProcessEnemy' -or
        $nativeCalls -notcontains 'Projectile::DieInAir' -or
        $processCalls -notcontains 'GameActor::PlayEffectOnActor') {
        throw 'Installed Assembly-CSharp Move/ProcessEnemy does not expose expected call sites.'
    }
    $spawnType = $nativeAssembly.GetType('SpawnManager')
    $spawnMethods = @($spawnType.Methods | Where-Object { $_.Name -eq 'SpawnVFX' })
    if ($spawnMethods.Count -ne 3) { throw 'Installed SpawnManager no longer has three SpawnVFX overloads.' }
    $spawnSignatures = @($spawnMethods | ForEach-Object {
        ($_.Parameters | ForEach-Object { $_.ParameterType.FullName }) -join ','
    } | Sort-Object)
    $expectedSpawnSignatures = @('UnityEngine.GameObject,System.Boolean',
        'UnityEngine.GameObject,UnityEngine.Vector3,UnityEngine.Quaternion',
        'UnityEngine.GameObject,UnityEngine.Vector3,UnityEngine.Quaternion,System.Boolean') | Sort-Object
    if (($spawnSignatures -join ';') -cne ($expectedSpawnSignatures -join ';')) {
        throw 'Installed SpawnManager overload parameter signatures changed.'
    }
    foreach ($spawnMethod in $spawnMethods) {
        if ($spawnMethod.Body.Instructions | Where-Object {
            $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -eq 'SpawnVFX' }) {
            throw 'SpawnVFX overload calls another SpawnVFX overload; explicit overload capture needs reevaluation.'
        }
    }
    $result.installedIl = 'Installed Assembly-CSharp read via Mono.Cecil; Move/ProcessEnemy call sites verified; three non-forwarding SpawnVFX overloads verified.'
    $result.nativeCalls = $nativeCalls
    $result.processCalls = $processCalls
    $result.spawnVfxOverloads = $spawnMethods.Count
    $result.spawnVfxSignatures = $spawnSignatures
    $nativeAssembly.Dispose()
    $duration = ([double]$targets[0].parameters.StickyFrictionDuration).ToString('R', [Globalization.CultureInfo]::InvariantCulture)
    $white = ([bool]$targets[0].parameters.DoesWhiteFlash).ToString().ToLowerInvariant()
    $sticky = ([bool]$targets[0].parameters.DoesStickyFriction).ToString().ToLowerInvariant()
    $camera = ([bool]$targets[0].parameters.DoesCameraFlash).ToString().ToLowerInvariant()
    $ambient = ([bool]$targets[0].parameters.DoesAmbientVFX).ToString().ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'InstantSingleResource.cs'),
        ('internal static class InstantSingleResource { internal const bool White=' + $white + ', Sticky=' + $sticky +
            ', Camera=' + $camera + ', Ambient=' + $ambient + '; internal const float Duration=' + $duration + 'f; }'))
    $runtime = [IO.File]::ReadAllText((Join-Path $productSource 'EtgMultiplayerInstantSingleVisual.cs')).Replace("`r`n", "`n")
    $result.mutationMatches = 0
    if ($Mutation -ne 'None') {
        $target = switch ($Mutation) {
            'DropSpawnTwo' { 'RecordInstantSingleVisualSpawn(__0, __result, __1);' }
            'DropSpawnThree' { 'RecordInstantSingleVisualSpawn(__0, __result, false);' }
            'DropSpawnFour' { 'RecordInstantSingleVisualSpawn(__0, __result, __3);' }
            'CaptureSpawnPose' { 'Position = spawned.transform.position,' }
            'NoWhite' { 'wrapper = "InstantSingleVisualWhite";' }
            'NoSticky' { 'wrapper = "InstantSingleVisualFriction";' }
            'OnePose' { 'new InstantSingleVisualWire.Pose[capture.Spawned.Count]' }
            'TrustMappedGun' { 'pickupWireMap.ShadowGun(FromWireGunId(frame.GunId))' }
            'WrongGun' { 'GameObject prefab = critical.DamagedEnemyVFX;' }
            'TrustPossibleGun' { 'gunId = plugin.ToWireGunId(gun.PickupObjectId);' }
            'NoDedup' { '&& unchecked((int)(frame.Sequence - seen.Value)) <= 0) return false;' }
            'WrongBinding' { 'WrapPoseForOrigin(packet, (ushort)hostFloorCounter, connection.originBinding)' }
            'NoAddressCheck' { '|| critical == null' }
        }
        $replacement = switch ($Mutation) {
            'DropSpawnTwo' { '' }
            'DropSpawnThree' { '' }
            'DropSpawnFour' { '' }
            'CaptureSpawnPose' { 'Position = new Vector3(-999, -999, -999),' }
            'NoWhite' { 'wrapper = null;' }
            'NoSticky' { 'wrapper = null;' }
            'OnePose' { 'new InstantSingleVisualWire.Pose[Math.Min(1, capture.Spawned.Count)]' }
            'TrustMappedGun' { '(PickupObjectDatabase.GetById(FromWireGunId(frame.GunId)) as Gun)' }
            'WrongGun' { 'GameObject prefab = gun.DefaultProjectile.GetComponent<InstantDamageOneEnemyProjectile>().DamagedEnemyVFX;' }
            'TrustPossibleGun' { 'gunId = plugin.ToWireGunId(__instance.PossibleSourceGun != null ? __instance.PossibleSourceGun.PickupObjectId : gun.PickupObjectId);' }
            'NoDedup' { '&& false) return false;' }
            'WrongBinding' { 'WrapPoseForOrigin(packet, (ushort)hostFloorCounter, 0)' }
            'NoAddressCheck' { '|| false' }
        }
        $result.mutationMatches = [regex]::Matches($runtime, [regex]::Escape($target)).Count
        if ($result.mutationMatches -ne 1) { throw 'Negative control must edit one actual product target.' }
        $runtime = $runtime.Replace($target, $replacement)
    }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'EtgMultiplayerInstantSingleVisual.cs'), $runtime)
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $core = Join-Path $GameRoot 'BepInEx/core'
    $exe = Join-Path $run.Scratch 'InstantSingleVisualOffline.exe'
    $sources = @((Join-Path $PSScriptRoot 'InstantSingleVisualFixture.cs'), (Join-Path $PSScriptRoot 'CompatConsumableTypes.cs'),
        (Join-Path $run.Scratch 'InstantDamageOneEnemyProjectile.cs'), (Join-Path $run.Scratch 'GameActorActual.cs'),
        (Join-Path $run.Scratch 'NativeSpawnVFX.cs'),
        (Join-Path $run.Scratch 'ProtocolMagic.cs'), (Join-Path $run.Scratch 'InstantSingleResource.cs'),
        (Join-Path $run.Scratch 'EtgMultiplayerInstantSingleVisual.cs'),
        (Join-Path $run.Scratch 'GunIds.cs'), (Join-Path $productSource 'EtgMultiplayerCompatPickups.cs'),
        (Join-Path $productSource 'EtgMultiplayerCompatWireMap.cs'), (Join-Path $productSource 'EtgMultiplayerCompatCatalogHello.cs'),
        (Join-Path $productSource 'InstantSingleVisualWire.cs'), (Join-Path $productSource 'EtgMultiplayerProjectileWire.cs'))
    $compile = Invoke-OfflineFixtureProcess $run (Join-Path $framework 'csc.exe') (@(
        '-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5', '-target:exe',
        '-nowarn:0649,0414,0169', "-out:$exe", "-r:$framework/System.dll", "-r:$framework/System.Core.dll",
        ('-r:' + (Join-Path $core '0Harmony.dll'))) + $sources) 'compile'
    $result.compileExit = $compile.ExitCode
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'CLR compilation failed; not an effective negative control.' }
    foreach ($dependency in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
        Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $run.Scratch
    }
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    $result.testExit = $test.ExitCode
    Write-Output ($test.Text -split "`r?`n" | Where-Object { $_ -match '^(FAIL |ERROR |INSTANT_SINGLE_VISUAL )' })
    if ($test.Text -notmatch 'INSTANT_SINGLE_VISUAL checks=(\d+) failures=(\d+)') { Write-Output $test.Text; throw 'Behavior summary missing.' }
    $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]
    if ($Mutation -eq 'None') {
        if ($test.ExitCode -ne 0 -or $result.failures -ne 0) { throw 'Instant single visual CLR behavior failed.' }
        $result.status = 'passed'
    } else {
        $expectedFailure = switch ($Mutation) {
            'DropSpawnTwo' { 'FAIL all three SpawnVFX overload instances captured' }
            'DropSpawnThree' { 'FAIL all three SpawnVFX overload instances captured' }
            'DropSpawnFour' { 'FAIL all three SpawnVFX overload instances captured' }
            'CaptureSpawnPose' { 'FAIL actor final placement captured after SpawnVFX' }
            'NoWhite' { 'FAIL only performed callbacks captured in native order' }
            'NoSticky' { 'FAIL only performed callbacks captured in native order' }
            'OnePose' { 'FAIL all three SpawnVFX overload instances captured' }
            'TrustMappedGun' { 'FAIL mapped but undeclared gun cannot read or replay native critical VFX' }
            'WrongGun' { 'FAIL receiver resolves critical replacement prefab 0' }
            'TrustPossibleGun' { 'FAIL critical VFX resolves gun database address instead of primary PossibleSourceGun' }
            'NoDedup' { 'FAIL duplicate origin sequence rejected' }
            'WrongBinding' { 'FAIL uplink relay preserves source binding and excludes origin' }
            'NoAddressCheck' { 'FAIL receiver rejects wrong critical component' }
        }
        if ($test.ExitCode -ne 1 -or !$test.Text.Contains($expectedFailure) -or $test.Text.Contains('ERROR ')) {
            throw 'Negative control did not reach the named behavior assertion cleanly.'
        }
        $result.status = 'negative-control-rejected'; $result.target = $expectedFailure
    }
} catch {
    $failure = $_; $result.error = $_.Exception.Message
    $result.status = if ($null -ne $result.testExit) { 'failed' } else { 'blocked' }
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'REMOVED_SCRATCH' }
    catch {
        $result.cleanup = 'BLOCKED'; $result.cleanupError = $_.Exception.Message
        if (!$failure) { $failure = $_; $result.status = 'blocked' }
    }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
}
if ($failure) { Write-Error $failure; exit 1 }
