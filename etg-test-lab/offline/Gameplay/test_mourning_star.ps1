#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $repo 'tools/test_input_index.ps1')
$fixture = Join-Path $PSScriptRoot 'MourningStarTests.cs'
$inputs = @(
    'StatusMorphKillSynergies','EnemyStatus','Combat','ShadowPlayer','MasteryHiddenFloorRules',
    'ClientBleed','ClientBleedEffects','OrbitalsCompanionsDot','World','RoomDamageControlSummons',
    'PlayerInstantEffectDamage','PlayerMeshes','RollDamage','CombatHitScopeCore'
) | ForEach-Object { "EtgMultiplayer$_.cs" }
$paths = @(Get-EtgmSourceFile (Join-Path $repo 'src') | Where-Object Name -in $inputs | ForEach-Object FullName)
$index = New-TestInputIndex -SourceFiles ($paths + $fixture)
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$members = @{
    NestedType = 'ClientDawnCharge','OrbitalsCompanionsDotState','NativeCombatOwner','DamageObservation','RemoteHitDamage'
    Property = 'applyingHitSlot'
    Field = 'remoteHitDamage','clientStatusEffectFloor','cachedStandardCharmEffect','cachedStandardSlowEffect','cachedStandardCheeseEffect',
        'clientSpeedStatusLastSentAt','clientCheesePartialAccum','ClientCharmStatusTrapAction','ClientSpeedStatusTrapAction',
        'ClientCheeseStatusTrapAction','shadowProjectiles','shadowBeams','HammerOwnerField','HammerProjectileField',
        'HammerHasDisposedField','HammerInputScaleField','cachedHammerFireGoop','HammerOfDawnFireGoopTrapAction',
        'orbitalsCompanionsDotState','EnemyHitNativePlayerInstantEffect','dawnOwner','nativeCombatOwner','combatHitScope'
    Method = 'ClientEnemyStatusEffectPrefix','ClientEnemyStatusEffectPostfix','TickClientDawnCharges',
        'TryFindEnemy','TryGetEnemyStateByActor','CanBoomerangTargetReplica','BoomerangTargetAlive',
        'IsShadowProjectile','IsShadowBeam','LocalCombatOwnerSlot','CaptureNativeCombatOwner','NativeCombatOwnerSlot',
        'IsLocalDawnSource','ClientHammerOfDawnStartPostfix','ClientHammerOfDawnUpdatePostfix','QueueClientRoomReplicaDamage',
        'AccumulateAndFlushReplicaAuraDamage','NetworkDamagePrefix','BeforeEnemyDamage','ApplyRemoteEnemyDamage','CaptureDawnColumns',
        'CaptureLocalPlayerMeshInternal','ResolveLocalBeamGunIdTracked','TryExtractAtlasFromProjectile',
        'MatchesBeamAtlas'
}
$source = @(
    [IO.File]::ReadAllText($fixture)
    'namespace EtgMultiplayer {'
    foreach ($name in 'IClientBleedSender','ClientBleedCore','EtgMultiplayerClientBleedEffects','MasteryHiddenFloorRules','CombatHitScopeCore') {
        (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$name").Source
    }
    'partial class EtgMultiplayerPlugin {'
    foreach ($kind in $members.Keys) {
        foreach ($name in $members[$kind]) {
            (Get-TestMember -Index $index -TypeName $plugin -Kind $kind -Name $name).Source
        }
    }
    (Get-TestMember -Index $index -TypeName "$plugin+DawnCombatOwnerPatch" -Kind Method -Name Apply).Source
    '} }'
) -join "`n"
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649,0414'
[EtgMultiplayer.MourningStarTests]::Run()
