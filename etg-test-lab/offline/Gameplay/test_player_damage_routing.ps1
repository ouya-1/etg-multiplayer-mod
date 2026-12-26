#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../..'
. (Join-Path $root 'tools/test_input_index.ps1')
$fixture = Join-Path $PSScriptRoot 'PlayerDamageRoutingTests.cs'
$sources = 'SwordDamage','InstantSingle','PlayerInstantEffectDamage','PlayerProjectileTargets',
    'Combat','RollDamage','EffectAttributionState','World' | ForEach-Object { "EtgMultiplayer$_.cs" }
$files = Get-EtgmSourceFile (Join-Path $root 'src') | Where-Object Name -In $sources
$index = New-TestInputIndex -SourceFiles ($files.FullName + $fixture)
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$members = @{
    Method = 'ApplySwordDamage','InstantSingleTargetActive','InstantSingleDamage','InstantSingleKnockback',
        'PlayerInstantEffectEnemyAction','ApplyPlayerInstantEffectDamage','PlayerProjectileNearbyEnemyAction',
        'RentReplicaTargetList','ReturnReplicaTargetList','BeforeEnemyDamage','TryFindEnemy','TryGetEnemyStateByActor',
        'IsFinite','BeginEffectAttributionScope','EndEffectAttributionScope'
    Field = 'EnemyHitNativePlayerSword','EnemyHitInstantSingle','EnemyHitNativePlayerInstantEffect',
        'EnemyHitNativePlayerRoll','EnemyHitNativePlayerFrozenRoll','freeReplicaTargetLists',
        'effectAttributionState','spareDamageObservation','remoteHitDamage'
    Property = 'applyingEffectAttributionSlot'
    NestedType = 'DamageObservation','RemoteHitDamage'
}
$code = @(
    Get-Content -Raw -LiteralPath $fixture
    'namespace EtgMultiplayer {'
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EtgMultiplayerEffectAttributionState').Source
    'public partial class EtgMultiplayerPlugin {'
    foreach ($kind in $members.Keys) {
        foreach ($name in $members[$kind]) {
            (Get-TestMember -Index $index -TypeName $plugin -Kind $kind -Name $name).Source
        }
    }
    '}}'
)
Add-Type -TypeDefinition ($code -join "`n") -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.EtgMultiplayerPlugin]::RunPlayerDamageRoutingTests()
Write-Output 'PASS player damage routing: sword, instant single, instant effect (offline)'
