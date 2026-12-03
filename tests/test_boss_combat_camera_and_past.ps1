param(
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $project ('build\boss-camera-past-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}

function Normalize-OutputPath([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path)
    $root = [IO.Path]::GetPathRoot($full)
    if ($full.Length -gt $root.Length) { $full = $full.TrimEnd('\', '/') }
    return $full
}

function Assert-NoReparseAncestors([string]$Path) {
    $current = [IO.Path]::GetFullPath($Path)
    while (-not [string]::IsNullOrEmpty($current)) {
        if (Test-Path -LiteralPath $current) {
            $item = Get-Item -LiteralPath $current -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Reparse point in output ancestry: $current"
            }
        }
        $parent = [IO.Directory]::GetParent($current)
        if ($null -eq $parent) { break }
        $current = $parent.FullName
    }
}

$run = Normalize-OutputPath $OutputDirectory
$allowedRoots = @((Normalize-OutputPath (Join-Path $project 'build')))
if (-not [string]::IsNullOrWhiteSpace($env:TEMP)) {
    $allowedRoots += Normalize-OutputPath $env:TEMP
}
$withinAllowedRoot = $false
foreach ($allowedRoot in $allowedRoots) {
    $rootPrefix = $allowedRoot.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    if ($run.StartsWith($rootPrefix, [StringComparison]::OrdinalIgnoreCase)) {
        $withinAllowedRoot = $true
        break
    }
}
if (-not $withinAllowedRoot) { throw "OutputDirectory must be beneath TEMP or this worktree's build directory: $run" }
if (Test-Path -LiteralPath $run) { throw "OutputDirectory must be fresh: $run" }
Assert-NoReparseAncestors $run

$runCreated = $false
$runOwner = $null
$resultOwner = $null
$generatedFiles = [Collections.Generic.List[string]]::new()
$generatedFileOwners = @{}
$runStatus = 'INCOMPLETE'
$runDetail = 'Runner did not complete.'
$cleanupStatus = 'not-run'
$checks = 0
$failures = 0

try {
[void](New-Item -ItemType Directory -Path $run)
$runCreated = $true
Assert-NoReparseAncestors $run
$runOwner = (Get-Acl -LiteralPath $run).Owner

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
$enemyBeamDamageMethod = Extract-Methods (Join-Path $src 'EtgMultiplayerSpecialBosses.cs') @('TickClientEnemyBeamDamage')
$rogueBeamDamageMethod = Extract-Methods (Join-Path $src 'EtgMultiplayerPilotPast.cs') @('TickClientRogueBeamDamage')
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
$compatibilityMatch = [regex]::Match($protocolText, 'CompatibilityRevision = (\d+);')
Assert-Source ($compatibilityMatch.Success -and [int]$compatibilityMatch.Groups[1].Value -ge 367) 'Moving hazard wire requires compatibility 367 or newer'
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
Assert-Source $specialText.Contains('CanClientBeHitByBeam(player)') 'Enemy beam uses native player beam-hit eligibility'
Assert-Source $pilotText.Contains('CanClientBeHitByBeam(player)') 'Pilot past beam uses native player beam-hit eligibility'
Assert-Source $specialText.Contains('DamageCategory.BlackBullet') 'Client beam preserves native Jammed damage category'
Assert-Source $specialText.Contains('hold.actor, sourceName') 'Rat beam damage retains its native attacker for Jammed damage category'
Assert-Source $specialText.Contains('attacker, sourceName') 'Captured boss/enemy beam damage retains its native attacker'
Assert-Source $pilotText.Contains('ApplyClientBeamDamage(player, hitbox, dir, "H.M. Absolution", null)') 'Rogue beam applies the shared normal damage rule'
Assert-Source (-not $enemyBeamDamageMethod.Contains('player.IsDodgeRolling')) 'Enemy beam does not suppress the entire dodge-roll state'
Assert-Source (-not $rogueBeamDamageMethod.Contains('player.IsDodgeRolling')) 'Rogue beam does not suppress the entire dodge-roll state'
Assert-Source $bossesText.Contains('TickClientDemonWallPlay') 'Bosses ticks client DemonWall bounds and crush'
Assert-Source $bossesText.Contains('ClearClientDemonWallPlay') 'Bosses clears client DemonWall state'
Assert-Source $specialText.Contains('ClientDemonWallMovementRestrictor') 'SpecialBosses implements client DemonWall movement restrictor'
Assert-Source $specialText.Contains('ShouldDemonWallCrushHit') 'SpecialBosses implements ShouldDemonWallCrushHit'
Assert-Source $pastText.Contains('__instance.UpdateParticleSystem()') 'PastScene calls DimensionFog UpdateParticleSystem directly'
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
    'ApplyPastSceneView', 'ApplyPastSceneFrame', 'ApplyPastSceneControl'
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
$specialMethods = Extract-Methods (Join-Path $src 'EtgMultiplayerSpecialBosses.cs') @(
    'ShouldMeduziStoneWaveHit', 'ShouldDemonWallCrushHit', 'IsBossArenaMoveBlocked',
    'IsWithinGunjurerCatchRadius', 'CanClientBeHitByBeam', 'ClientBeamDamageCategory', 'ApplyClientBeamDamage'
)
$hazardMethods = Extract-Methods (Join-Path $src 'EtgMultiplayerMovingHazards.cs') @('ComputeMovingHazardCorrection', 'ShouldCorrectSpinningTrapAngle')

$extractedPath = Join-Path $run 'ExtractedMethods.cs'
$generatedFiles.Add($extractedPath)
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
$generatedFileOwners[$extractedPath] = (Get-Acl -LiteralPath $extractedPath).Owner

$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$exe = Join-Path $run 'BossCombatCameraAndPastTests.exe'
$generatedFiles.Add($exe)

& $compiler -nologo -noconfig -codepage:65001 -langversion:5 "-out:$exe" `
    "-r:$framework\System.dll" "-r:$framework\System.Core.dll" `
    (Join-Path $src 'EtgMultiplayerProtocol.cs') `
    (Join-Path $src 'EtgMultiplayerReliableStream.cs') `
    (Join-Path $src 'EtgMultiplayerPastSceneWire.cs') `
    (Join-Path $src 'EtgMultiplayerMimicBeamWire.cs') `
    (Join-Path $src 'EtgMultiplayerMovingHazardWire.cs') `
    (Join-Path $src 'EtgMultiplayerPacketSlice.cs') `
    (Join-Path $src 'EtgMultiplayerTrapAndFuseRules.cs') `
    $extractedPath `
    (Join-Path $PSScriptRoot 'BossCombatCameraAndPastTests.cs')
$compileExit = $LASTEXITCODE
if (Test-Path -LiteralPath $exe) { $generatedFileOwners[$exe] = (Get-Acl -LiteralPath $exe).Owner }
if ($compileExit -ne 0) { throw "Compilation failed: $run" }
$out = @(& $exe)
$testExit = $LASTEXITCODE
if ($testExit -ne 0) { throw "Tests failed ($testExit): $($out -join '; ')" }
Write-Output ($out -join "`n")
Write-Output "SOURCE_CONTRACTS checks=$checks failures=$failures"
if ($failures -ne 0) { throw "Source contract checks failed: $failures" }
$runStatus = 'PASS'
$runDetail = "checks=$checks failures=$failures"
} catch {
    $runStatus = 'FAIL'
    $runDetail = ($_.Exception.Message -replace '[\r\n]+', ' ')
    if ($runDetail.Length -gt 300) { $runDetail = $runDetail.Substring(0, 300) }
    throw
} finally {
    if ($runCreated) {
        $resultPath = Join-Path $run 'result.txt'
        try {
            Assert-NoReparseAncestors $run
            $runItem = Get-Item -LiteralPath $run -Force
            if (-not $runItem.PSIsContainer) { throw 'Output path is no longer a directory.' }
            if ((Get-Acl -LiteralPath $run).Owner -ne $runOwner) { throw 'Output directory owner changed.' }
            [IO.File]::WriteAllText($resultPath,
                "status=$runStatus`ndetail=$runDetail`ncleanup=pending`n", [Text.UTF8Encoding]::new($false))
            $resultOwner = (Get-Acl -LiteralPath $resultPath).Owner

            $consumerProcesses = @(Get-CimInstance -ClassName Win32_Process `
                -Filter "Name='BossCombatCameraAndPastTests.exe'")
            foreach ($process in $consumerProcesses) {
                if ([string]::IsNullOrWhiteSpace($process.ExecutablePath)) {
                    throw "Cannot confirm executable path for process $($process.ProcessId)."
                }
                if ((Normalize-OutputPath $process.ExecutablePath).Equals($exe,
                    [StringComparison]::OrdinalIgnoreCase)) {
                    throw "Generated executable is still in use by process $($process.ProcessId)."
                }
            }

            $filesToRemove = [Collections.Generic.List[string]]::new()
            $runPrefix = $run.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
            foreach ($generatedFile in $generatedFiles) {
                $fullPath = Normalize-OutputPath $generatedFile
                if (-not $fullPath.StartsWith($runPrefix, [StringComparison]::OrdinalIgnoreCase)) {
                    throw "Generated file escaped the output directory: $fullPath"
                }
                if (-not (Test-Path -LiteralPath $fullPath)) { continue }
                $file = Get-Item -LiteralPath $fullPath -Force
                if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                    throw "Generated path is not a regular file: $fullPath"
                }
                if (-not $generatedFileOwners.ContainsKey($fullPath) -or
                    (Get-Acl -LiteralPath $fullPath).Owner -ne $generatedFileOwners[$fullPath]) {
                    throw "Generated file owner is unknown or changed: $fullPath"
                }
                $filesToRemove.Add($fullPath)
            }
            Assert-NoReparseAncestors $run
            if ((Get-Acl -LiteralPath $run).Owner -ne $runOwner) { throw 'Output directory owner changed before cleanup.' }
            foreach ($generatedFile in $filesToRemove) {
                Remove-Item -LiteralPath $generatedFile -Force
            }
            $cleanupStatus = "removed $($filesToRemove.Count) generated files; result.txt kept"

            Assert-NoReparseAncestors $run
            if ((Get-Acl -LiteralPath $run).Owner -ne $runOwner -or
                (Get-Acl -LiteralPath $resultPath).Owner -ne $resultOwner) {
                throw 'Output or result owner changed before recording cleanup.'
            }
            [IO.File]::WriteAllText($resultPath,
                "status=$runStatus`ndetail=$runDetail`ncleanup=$cleanupStatus`n", [Text.UTF8Encoding]::new($false))
        } catch {
            $cleanupStatus = 'BLOCKED: ' + (($_.Exception.Message -replace '[\r\n]+', ' '))
            if ($cleanupStatus.Length -gt 300) { $cleanupStatus = $cleanupStatus.Substring(0, 300) }
            Write-Warning $cleanupStatus
            if ((Test-Path -LiteralPath $resultPath) -and $null -ne $resultOwner) {
                try {
                    Assert-NoReparseAncestors $run
                    if ((Get-Acl -LiteralPath $run).Owner -eq $runOwner -and
                        (Get-Acl -LiteralPath $resultPath).Owner -eq $resultOwner) {
                        [IO.File]::WriteAllText($resultPath,
                            "status=$runStatus`ndetail=$runDetail`ncleanup=$cleanupStatus`n", [Text.UTF8Encoding]::new($false))
                    }
                } catch { Write-Warning 'Could not update result.txt; output was retained.' }
            }
        }
    }
}
exit 0
