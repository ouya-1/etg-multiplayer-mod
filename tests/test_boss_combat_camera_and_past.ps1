param(
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $project ('build\boss-camera-past-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$run = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $run) { throw "OutputDirectory must be a fresh path: $run" }
[void](New-Item -ItemType Directory -Path $run)

Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Extract-Methods([string]$filePath, [string[]]$names) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($filePath)).GetRoot()
    $out = [Collections.Generic.List[string]]::new()
    foreach ($name in $names) {
        $matches = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
        })
        if ($matches.Count -ne 1) { throw "Expected unique method '$name' in $filePath (found $($matches.Count))" }
        $out.Add($matches[0].ToFullString())
    }
    return ($out -join "`r`n")
}

$src = Join-Path $project 'src'
$pastText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerPastScene.cs'))
$bossesText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerBosses.cs'))
$assemblyText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerBossAssembly.cs'))
$replicaText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerEnemyReplicaLifecycle.cs'))
$protocolText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerProtocol.cs'))
$pilotText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerPilotPast.cs'))
$visualText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerPastSceneVisual.cs'))
$weaponsText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerWeapons.cs'))
$modText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerMod.cs'))
$meduziText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerMeduziVisuals.cs'))
$specialText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerSpecialBosses.cs'))
$mimicBeamText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerMimicBeam.cs'))
$mimicWireText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerMimicBeamWire.cs'))
$envText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerEnvironment.cs'))
$policyText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerTransportPolicy.cs'))
$worldText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerWorld.cs'))
$hazardText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerMovingHazards.cs'))
$trapRulesText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerTrapAndFuseRules.cs'))

# Source-level hook & protocol contract checks
$checks = 0
$failures = 0
function Assert-Source([bool]$cond, [string]$desc) {
    $script:checks++
    if (-not $cond) { $script:failures++; Write-Output "FAIL $desc" }
}
Assert-Source $pastText.Contains('PastSceneBulletRoomBClearedPostfix') 'PastScene hooks HandleRoomBCleared'
Assert-Source $pastText.Contains('PastSceneBulletGunonPitfallPrefix') 'PastScene hooks PitfallIntoGunonRoom'
Assert-Source $bossesText.Contains('BossPacketFlagHostLockToRoom = 2') 'Bosses defines LockToRoom flag bit1'
Assert-Source $bossesText.Contains('BossPacketFlagHostPitTilesBlocked = 4') 'Bosses defines PitTilesBlocked flag bit2'
Assert-Source $bossesText.Contains('BossPacketFlagHostSpotlight = 8') 'Bosses defines HostSpotlight flag bit3'
Assert-Source $bossesText.Contains('TickClientDragunSpotlight') 'Bosses ticks client DraGun spotlight'
Assert-Source $assemblyText.Contains('ClientDraGunRoomUpdatePrefix') 'BossAssembly hooks DraGunRoomPlaceable.Update'
Assert-Source $replicaText.Contains('HostDragunPitTilesPostfix') 'ReplicaLifecycle hooks DraGunController.BlockPitTiles postfix'
Assert-Source ($protocolText -match 'CompatibilityRevision = 360;') 'CompatibilityRevision == 360'
Assert-Source $pastText.Contains('if (type != typeof(PilotPastController))') 'PastScene keeps PilotPastController.Update unblocked on client'
Assert-Source $pastText.Contains('StampRogueBeamDamageFlag') 'PastScene stamps rogue beam firing state on host'
Assert-Source $visualText.Contains('RogueBeamDamaging') 'PastSceneVisual exposes RogueBeamDamaging'
Assert-Source $weaponsText.Contains('PlayerSpaceshipController') 'Weapons footer encodes PlayerSpaceshipController m_aimAngle'
Assert-Source $modText.Contains('ApplyGhostShipRotation') 'Mod applies ghost spaceship rotation'
Assert-Source $modText.Contains('TickClientPilotPastPlay') 'Mod ticks client Pilot Past viewport bounds and beam damage'
Assert-Source $pilotText.Contains('ClientPilotCameraBoundsRestrictor') 'PilotPast implements ClientPilotCameraBoundsRestrictor'
Assert-Source $meduziText.Contains('TickClientMeduziStoneWaves') 'MeduziVisuals ticks client stone wave petrification'
Assert-Source $specialText.Contains('TickClientDragunSpotlight') 'SpecialBosses implements client DraGun spotlight'
Assert-Source $mimicWireText.Contains('Damaging = 16') 'MimicBeamWire defines Damaging bit4'
Assert-Source $mimicBeamText.Contains('BossFinalRobotDeathController') 'MimicBeam captures BossFinalRobot 360 beam'
Assert-Source $modText.Contains('TickClientEnemyBeamDamage') 'Mod ticks client enemy beam damage'
Assert-Source $specialText.Contains('TickClientEnemyBeamDamage') 'SpecialBosses implements client enemy beam damage'
Assert-Source $bossesText.Contains('TickClientDemonWallPlay') 'Bosses ticks client DemonWall bounds and crush'
Assert-Source $bossesText.Contains('ClearClientDemonWallPlay') 'Bosses clears client DemonWall state'
Assert-Source $specialText.Contains('ClientDemonWallMovementRestrictor') 'SpecialBosses implements client DemonWall movement restrictor'
Assert-Source $specialText.Contains('ShouldDemonWallCrushHit') 'SpecialBosses implements ShouldDemonWallCrushHit'
Assert-Source $pastText.Contains('FogUpdateParticleSystem') 'PastScene caches DimensionFog UpdateParticleSystem'
Assert-Source $pastText.Contains('fog.enabled = true;') 'PastScene keeps client DimensionFog enabled for particle emission'
Assert-Source $bossesText.Contains('BossPacketFlagHostBlankLimited = 16') 'Bosses defines HostBlankLimited bit4'
Assert-Source $bossesText.Contains('TickClientBossArenaPlay') 'Bosses ticks client DraGun/Agunim/HighPriest arena bounds'
Assert-Source $bossesText.Contains('TickClientBossBlankLimiter') 'Bosses ticks client DraGun blank radius limiter'
Assert-Source $specialText.Contains('ClientBossArenaMovementRestrictor') 'SpecialBosses implements ClientBossArenaMovementRestrictor'
Assert-Source $specialText.Contains('IsBossArenaMoveBlocked') 'SpecialBosses implements IsBossArenaMoveBlocked'
Assert-Source $specialText.Contains('TickClientBossBlankLimiter') 'SpecialBosses implements TickClientBossBlankLimiter'
Assert-Source $mimicBeamText.Contains('actor.GetComponent<AIBeamShooter>() != null') 'MimicBeam captures all non-boss AIBeamShooter actors'
Assert-Source $envText.Contains('CrushDoorTriggerPrefix') 'Environment hooks ForgeCrushDoorController.HandleTrigger'
Assert-Source $envText.Contains('CrushDoorImpactPrefix') 'Environment gates ForgeCrushDoorController.HandleAnimationEvent on client'
Assert-Source $modText.Contains('TickClientGunjurerBulletAbsorb') 'Mod ticks client Gunjurer bullet absorb parity'
Assert-Source $specialText.Contains('IsWithinGunjurerCatchRadius') 'SpecialBosses implements IsWithinGunjurerCatchRadius'
Assert-Source $policyText.Contains('Row(0x7F,') 'TransportPolicy registers 0x7F MsgMovingHazard'
Assert-Source $worldText.Contains('MovingHazardWire.Message') 'World allows 0x7F MovingHazardWire.Message'
Assert-Source $modText.Contains('HandleMovingHazards') 'Mod dispatches 0x7F MovingHazardWire.Message'
Assert-Source $hazardText.Contains('ComputeMovingHazardCorrection') 'MovingHazards implements ComputeMovingHazardCorrection'
Assert-Source $envText.Contains('BasicTrapTriggerTrapPrefix') 'Environment hooks BasicTrapController.TriggerTrap'
Assert-Source $envText.Contains('ChestRoomEnteredPrefix') 'Environment hooks Chest.RoomEntered'
Assert-Source $envText.Contains('ChestExplodeInSadnessPrefix') 'Environment gates Chest.ExplodeInSadness on client'
Assert-Source $envText.Contains('MineCartSwitchCollisionPrefix') 'Environment hooks MineCartSwitch.HandleRigidbodyCollision'
Assert-Source $trapRulesText.Contains('ShouldApplyChestFuseTransition') 'TrapAndFuseRules defines chest fuse rules'
Assert-Source $envText.Contains('FlamePipeCollisionPrefix') 'Environment hooks ForgeFlamePipeController.HandleRigidbodyCollision'
Assert-Source $envText.Contains('FlamePipeBeamPrefix') 'Environment hooks ForgeFlamePipeController.HandleBeamCollision'
Assert-Source $envText.Contains('BrazierInteractPrefix') 'Environment hooks BrazierController.Interact'
Assert-Source $envText.Contains('BrazierCollisionPrefix') 'Environment hooks BrazierController.OnPlayerCollision'
Assert-Source $envText.Contains('WarpWingTriggerPrefix') 'Environment guards WarpWingPortalController trigger'
Assert-Source $envText.Contains('MarineLavaTriggerPrefix') 'Environment guards BossFinalMarineLavaController trigger'
Assert-Source $trapRulesText.Contains('EncodeBrazierFlipVector') 'TrapAndFuseRules defines EncodeBrazierFlipVector'
Assert-Source $envText.Contains('AlarmMushroomCollisionPrefix') 'Environment hooks AlarmMushroom'
Assert-Source $envText.Contains('WarpPointTriggerPrefix') 'Environment guards WarpPointHandler'
Assert-Source $envText.Contains('BabyDragunJailUpdatePrefix') 'Environment hooks BabyDragunJailController'
Assert-Source $envText.Contains('SimpleSecretSwitchInteractPrefix') 'Environment hooks SimpleSecretRoomTrigger'
Assert-Source $envText.Contains('PortalGunTriggerPrefix') 'Environment guards PortalGunPortalController'
Assert-Source $envText.Contains('SlideSurfaceCollisionPrefix') 'Environment guards SlideSurface'
Assert-Source $trapRulesText.Contains('EncodeBabyDragunJailAction') 'TrapAndFuseRules defines EncodeBabyDragunJailAction'
Assert-Source $envText.Contains('InvisibleBridgeRegeneratePrefix') 'Environment hooks InvisibleBridgeMaker.RegenerateBridge'
Assert-Source $envText.Contains('InvisibleBridgeDamagedPrefix') 'Environment hooks InvisibleBridgeMaker.HandlePlayerDamaged'
Assert-Source $envText.Contains('TrapEnemyActivatePrefix') 'Environment hooks TrapEnemyConfigurator.Activate'
Assert-Source $envText.Contains('TrapEnemyUpdatePrefix') 'Environment hooks TrapEnemyConfigurator.Update'
Assert-Source $envText.Contains('GungeonEggTriggerPrefix') 'Environment guards GungeonEggItem.HandleTriggerCollision'
Assert-Source $envText.Contains('GungeonEggHatchPrefix') 'Environment hooks GungeonEggItem.HatchToDragun'
Assert-Source $trapRulesText.Contains('ComputeInvisibleBridgeSeed') 'TrapAndFuseRules defines ComputeInvisibleBridgeSeed'

$pastMethods = Extract-Methods (Join-Path $src 'EtgMultiplayerPastScene.cs') @(
    'PastSceneBulletRoomBClearedPostfix', 'PastSceneBulletGunonPitfallPrefix',
    'PublishPastScene', 'PublishPastSceneView', 'PublishPastScenePlayer',
    'ApplyPastSceneView', 'ApplyPastSceneFrame'
)
$bossMethods = Extract-Methods (Join-Path $src 'EtgMultiplayerBosses.cs') @(
    'HasActiveBossFrameInRoom', 'TickBossCombatViewLease', 'ReleaseBossCombatViewLease', 'ApplyBossRoomPitTiles'
)
$replicaMethods = Extract-Methods (Join-Path $src 'EtgMultiplayerEnemyReplicaLifecycle.cs') @('HostDragunPitTilesPostfix')
$assemblyMethods = Extract-Methods (Join-Path $src 'EtgMultiplayerBossAssembly.cs') @('ClientDraGunRoomUpdatePrefix')
$pilotMethods = Extract-Methods (Join-Path $src 'EtgMultiplayerPilotPast.cs') @(
    'RogueBeamMeshOverlapsLocalQuad', 'TriangleEdgesOverlapQuad', 'SegmentIntersectsQuad2D',
    'Cross2D', 'PointInTriangle2D', 'PointInConvexQuad2D', 'SegmentsIntersect2D', 'ComputeShipRotatePointZ'
)
$specialMethods = Extract-Methods (Join-Path $src 'EtgMultiplayerSpecialBosses.cs') @('ShouldMeduziStoneWaveHit', 'ShouldDemonWallCrushHit', 'IsBossArenaMoveBlocked', 'IsWithinGunjurerCatchRadius')
$hazardMethods = Extract-Methods (Join-Path $src 'EtgMultiplayerMovingHazards.cs') @('ComputeMovingHazardCorrection', 'ShouldCorrectSpinningTrapAngle')

$extractedPath = Join-Path $run 'ExtractedMethods.cs'
$extractedBody = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
$pastMethods
$bossMethods
$replicaMethods
$assemblyMethods
$pilotMethods
$specialMethods
$hazardMethods
        private static void ClearClientPilotPastPlay() { }
        private static void StampRogueBeamDamageFlag(UnityEngine.Renderer r, string id, PastSceneWire.Frame f) { }
    }
}
"@
[IO.File]::WriteAllText($extractedPath, $extractedBody, [Text.UTF8Encoding]::new($false))

$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$exe = Join-Path $run 'BossCombatCameraAndPastTests.exe'

try {
    & $compiler -nologo -noconfig -codepage:65001 -langversion:5 "-out:$exe" `
        "-r:$framework\System.dll" "-r:$framework\System.Core.dll" `
        (Join-Path $src 'EtgMultiplayerProtocol.cs') `
        (Join-Path $src 'EtgMultiplayerReliableStream.cs') `
        (Join-Path $src 'EtgMultiplayerPastSceneWire.cs') `
        (Join-Path $src 'EtgMultiplayerMimicBeamWire.cs') `
        (Join-Path $src 'EtgMultiplayerMovingHazardWire.cs') `
        (Join-Path $src 'EtgMultiplayerTrapAndFuseRules.cs') `
        $extractedPath `
        (Join-Path $PSScriptRoot 'BossCombatCameraAndPastTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $run" }
    $out = @(& $exe)
    if ($LASTEXITCODE -ne 0) { throw "Tests failed ($LASTEXITCODE): $($out -join '; ')" }
    Write-Output ($out -join "`n")
    Write-Output "SOURCE_CONTRACTS checks=$checks failures=$failures"
    if ($failures -ne 0) { throw "Source contract checks failed: $failures" }
} finally {
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue }
}
exit 0
