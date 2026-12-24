param(
    [string]$OutputDirectory = (Join-Path ([IO.Path]::GetTempPath()) ('etgm-rescue-' + [guid]::NewGuid())),
    [string]$NativeSource = $env:ETGM_DECOMPILED_ROOT
)
$ErrorActionPreference = 'Stop'
if (!$NativeSource) { $NativeSource = Join-Path $PSScriptRoot '../../../../decompiled' }
$NativeSource = [IO.Path]::GetFullPath($NativeSource)
$required = 'PathingTrapController','DeadlyDeadlyGoopManager','GameManager','BasicTrapController','ProjectileTrapController',
    'ForgeHammerController','KnockbackDoer','GameActor','PlayerController','OverridableBool','ActiveKnockbackData'
$missing = @($required | Where-Object { ![IO.File]::Exists([IO.Path]::Combine($NativeSource, "$_.cs")) })
if ($missing.Count) {
    Write-Output "BLOCKED: missing native sources in $NativeSource ($($missing -join ', ')); set -NativeSource or ETGM_DECOMPILED_ROOT"
    exit 2
}
$nativeRoot = [IO.Path]::TrimEndingDirectorySeparator($NativeSource) + [IO.Path]::DirectorySeparatorChar
if ([IO.Path]::GetFullPath($OutputDirectory).StartsWith($nativeRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'BLOCKED: native sources are read-only; select an external output directory'
}
$root = Join-Path $PSScriptRoot '../../..'
$run = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$source = Join-Path $root 'src'
$members = @{
    'EtgMultiplayerLifecycle.cs' = @(
        'CoopLife','LifePhaseAlive','LifeReasonNone','LifeProfileNone','LifeReasonMidRunWait','LifeReasonRescuerLost',
        'RescueChannel','RescueRadius','IsCoopDown','CoopSlotConnected','TryCoopPosition','TryCoopAnchor',
        'FindLocalRescueTarget','RescueInRange','RelocateDownedAnchorsTo','GetCoopLife','SetLifePhase','LifeIsDown',
        'BuildCoopLifePacket','HandleCoopLife','LifecycleWord','CoopLifeRecordSize','MsgCoopLife','receivedCoopLifeRevision',
        'hasCoopLifeRevision','coopLifeStaleSlots','LifePhaseDowned','LifePhaseReviving','LifePhaseCancelled',
        'LifePhaseReviveCommitted','LifePhaseRecovering','LifeProfileDowned','LifeProfileReviving','LifeProfileRecovering',
        'LifeReasonLethal','LifeReasonCommitted','LifeReasonFloorLoad','LifeReasonRecovered'
    )
    'EtgMultiplayerSessionAuthorityAccess.cs' = 'ParticipantForSlot','ReadParticipantId'
    'EtgMultiplayerEnvironmentNativeHooks.cs' = @(
        'IsPointNearDownedTeammate','IsTrapNearDownedTeammate','IsSegmentNearDownedTeammate','ShouldSuppressTrapDamageForRescue',
        'BasicTrapDamageRescueGuardPrefix','ProjectileTrapRescueGuardPrefix','PathingTrapDamageRescueGuardPrefix',
        'BasicTrapTriggerTrapPrefix','BasicTrapTriggerTrapPostfix','IsRegularBasicTrap','IsRoomOrAdjacent','IsAnyPlayerInRoomOrAdjacent'
    )
    'EtgMultiplayerRooms.cs' = 'ResolveRemoteRoom'
    'EtgMultiplayerRoomAdmission.cs' = 'IsLivingLocalRoomOccupant'
    'EtgMultiplayerForgeHammer.cs' = @(
        'ForgeHammerBinding','forgeHammers','forgeHammerIds','forgeHammerTargets','forgeHammerIdCursor','ForgeHammerIdCursorCore',
        'ForgeHammerStartPostfix','RegisterForgeHammer','ForgeHammerLocalCyclePrefix','CollectForgeHammerTargets',
        'HasAnyLivingRoomOccupant','ForgeHammerUpdatePrefix','ForgeHammerStatePrefix','ForgeHammerStatePostfix',
        'TrackForgeHammer','ForgeHammerMovementPrefix','PublishForgeHammer','TickForgeHammerPublication',
        'TickForgeHammers','HandleForgeHammer','ApplyForgeHammer','OnForgeHammerObstacleReinitialized'
    )
    'EtgMultiplayerChallengePlaceables.cs' = @(
        'ChallengeTrapPhase','ChallengeTrapDisabledTimer','ChallengeTrapTriggerTimer','ChallengeTrapFootprint','ChallengeTrapDamage',
        'RoomChallengeTrapUpdatePrefix','RoomChallengeTrapTriggerPrefix','RoomChallengeTrapNearRoom','RoomChallengeTrapStatePostfix'
    )
    'EtgMultiplayerProjectileTrapBridge.cs' = @(
        'ProjectileTrapFirePrefix','ProjectileTrapFirePostfix','ProjectileTrapFireFinalizer','SpawnProjectileCapturePostfix',
        'NoteProjectileTrapModuleSpawn','RegisterProjectileTrapModuleShots','TrapSuppressionAllowed','TrapBulletResourceHash',
        'TrapBulletHash','LookupTrapBulletPrefab','replayingModuleHash'
    )
    'EtgMultiplayerProjectiles.cs' = 'ProjectileHeaderSize','ProjectileSourceOffset','ProjectileRecordSize','TrapOwnerFamily'
    'EtgMultiplayerProjectileNativeCapture.cs' = 'RegisterHostProjectile'
    'EtgMultiplayerPlayerProjectileTargets.cs' = 'BroadcastProjectileChunk','BroadcastProjectilePacket','HandleProjectileSnapshot'
    'EtgMultiplayerGhostExploration.cs' = 'IsNetworkGhost'
    'EtgMultiplayerCombat.cs' = 'NetworkDamagePrefix'
    'EtgMultiplayerShadowPlayer.cs' = 'ShadowPlayerSuppressesDamage'
    'EtgMultiplayerVitals.cs' = 'BeforePlayerDamage','PlayerDamageObservation'
    'EtgMultiplayerGoopFriendly.cs' = 'ShouldSuppressFriendlyGoopDamage'
    'EtgMultiplayerGoopCaptureHooks.cs' = @(
        'GoopEffectAllowed','GoopProcessActorPrefix','GoopPlayerStepAllowed','GoopTimelessEffectPrefix','GoopEffectPrefix',
        'EnforceFiniteGoopDecayAtCell','SanitizeGoopFadePeriod','IsFiniteGoopCell'
    )
}
$product = Join-Path $run 'Environment.cs'
& "$root/tools/extract_product_members.ps1" -Source $source -Out $product -Members $members -Usings System.Reflection,System.Runtime.InteropServices,HarmonyLib,Dungeonator
function NativeMethods([string]$Type, [string[]]$Names, [string[]]$Wrapped) {
    $path = Join-Path $NativeSource "$Type.cs"
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    $methods = $tree.GetRoot().Members.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]
    }
    "public partial class $Type {"
    foreach ($name in $Names) {
        $method = @($methods | Where-Object { $_.Identifier.ValueText -ceq $name })
        if ($name -eq 'ApplyKnockback' -and $method.Count) {
            foreach ($overload in $method) { $overload.ToString() }
            continue
        }
        if ($method.Count -ne 1) { throw "Expected one $Type.$name" }
        $method = $method[0]
        if ($Wrapped -ccontains $name) {
            $method = $method.WithIdentifier([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::Identifier("Native$name"))
        }
        $code = $method.ToString()
        if ($Type -eq 'BasicTrapController' -and $name -eq 'Update') {
            $code = $code.Replace('GameManager.Instance.PlayerIsNearRoom(m_parentRoom)',
                'EtgMultiplayer.EtgMultiplayerPlugin.RoomChallengeTrapNearRoom(GameManager.Instance, m_parentRoom, this)')
        }
        if ($name -eq 'TriggerTrap') {
            $code = $code.Replace('protected virtual void NativeTriggerTrap', 'private void NativeTriggerTrap').Replace(
                'protected override void NativeTriggerTrap', 'private void NativeTriggerTrap')
        }
        if ($name -eq 'GetNextTriggerTimerDelay') { $code = $code.Replace('protected float', 'public float') }
        if ($Type -eq 'ForgeHammerController') { $code = $code.Replace('private void UpdateState', 'public void UpdateState') }
        if ($Type -eq 'BasicTrapController' -and $name -eq 'state') {
            $code = $code.Replace('BeginState(m_state);', 'BeginState(m_state); EtgMultiplayer.EtgMultiplayerPlugin.RoomChallengeTrapStatePostfix(this);')
        }
        $code
    }
    '}'
}
$identityTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $source 'Session/EtgMultiplayerIdentity.cs')))
$identityMethods = $identityTree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -eq 'ParticipantIdentityFlow' } |
    ForEach-Object { $_.Members } | Where-Object { $_.Identifier.ValueText -in 'ParticipantForSlot','ReadParticipantId' }
$native = @(
    'using System; using System.Collections.Generic; using UnityEngine; using Dungeonator;'
    'namespace EtgMultiplayer { internal sealed class ParticipantIdentityFlow {'
    $identityMethods | ForEach-Object { $_.ToString() }
    '} }'
    NativeMethods PathingTrapController @('OnTriggerCollision','Damage') @('Damage')
    NativeMethods DeadlyDeadlyGoopManager @('ProcessGameActor','IsPositionInGoop','InitialGoopEffect','DoTimelessGoopEffect','DoGoopEffect') @('ProcessGameActor','DoTimelessGoopEffect','DoGoopEffect')
    NativeMethods GameManager @('PlayerIsNearRoom')
    NativeMethods BasicTrapController @('Start','Update','TriggerTrap','GetNextTriggerTimerDelay','OnTriggerCollision','state','BeginState','UpdateState','EndState','ArePlayersNearby','ArePlayersSortOfNearby') @('Update','TriggerTrap')
    NativeMethods ProjectileTrapController @('Start','TriggerTrap','ShootProjectileInDirection') @('TriggerTrap')
    NativeMethods ForgeHammerController @('State','BeginState','UpdateState','EndState','HandleAnimationEvent','LocalDeltaTime') @('BeginState')
    NativeMethods KnockbackDoer @('SetImmobile','ApplyKnockback','Update','Awake')
    NativeMethods GameActor @('ApplyMovementModifiers')
    $player = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $NativeSource 'PlayerController.cs')))
    $voluntary = $player.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and $_.Identifier.ValueText -eq 'voluntaryVel'
    }
    $motion = $voluntary.Parent.Parent.Parent.Parent.Parent
    if ($motion -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax]) { throw 'Missing player movement branch' }
    'public partial class PlayerController { public void ApplyMotion() {'
    $motion.ToString()
    '} }'
) -join [Environment]::NewLine
$files = @($product,(Join-Path $PSScriptRoot 'EnvironmentRescueTests.cs'),(Join-Path $PSScriptRoot 'ProjectileTrapCadenceTests.cs'),
    (Join-Path $PSScriptRoot '../Networking/ForgeHammerImpactTests.cs'),(Join-Path $NativeSource 'OverridableBool.cs'),(Join-Path $NativeSource 'ActiveKnockbackData.cs'))
foreach ($unit in 'Session/EtgMultiplayerLobbyRules','Session/EtgMultiplayerCoopLifeReplicationCore',
    'Gameplay/Combat/EtgMultiplayerProjectileCaptureLedgerCore','Gameplay/Combat/EtgMultiplayerProjectileSnapshotRoute',
    'Gameplay/Combat/EtgMultiplayerProjectileMotion','Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBirthGroupPolicy',
    'Networking/EtgMultiplayerProjectileWire','Networking/EtgMultiplayerProtocol','Networking/EtgMultiplayerReliableStream','Networking/EtgMultiplayerForgeHammerWire') {
    $files += Join-Path $source "$unit.cs"
}
. (Join-Path $PSScriptRoot 'test_v8_c1_environment_attribution.ps1')
$c1Options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default
$texts = @($native) + @($files | ForEach-Object { [IO.File]::ReadAllText($_) })
$fixture = (New-C1Assembly -Texts $texts).GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true)
$failed = $fixture::RunRescueChecks()
$failed += $fixture::RunCadenceChecks((Join-Path $run 'frames.csv'))
$failed += $fixture::RunHammerChecks()
if ($failed) { throw "$failed rescue regressions" }
