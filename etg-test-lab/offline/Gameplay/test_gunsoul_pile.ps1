#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../..'
. (Join-Path $root 'tools/test_input_index.ps1')
$fixture = Join-Path $PSScriptRoot 'GunSoulPileTests.cs'
$sources = 'EtgMultiplayerGunSoulPile.cs','EtgMultiplayerGunSoulRecovery.cs','EtgMultiplayerPickups.cs'
$files = Get-EtgmSourceFile (Join-Path $root 'src') | Where-Object Name -In $sources
$index = New-TestInputIndex -SourceFiles ($files.FullName + $fixture)
$code = @(
    Get-Content -Raw -LiteralPath $fixture
    'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
    foreach ($name in 'GunSoulPilePickedUp','gunSoulRecoveryPickupActive','droppingGunSoulIntoPile','retiredPickupObjects') {
        (Get-TestMember -Index $index -TypeName EtgMultiplayer.EtgMultiplayerPlugin -Kind Field -Name $name).Source
    }
    foreach ($name in 'GunSoulRecoveryPickupPrefix','GunSoulRecoveryPickupPostfix','GunSoulRecoveryPickupFinished','DropGunSoulIntoPile') {
        (Get-TestMember -Index $index -TypeName EtgMultiplayer.EtgMultiplayerPlugin -Kind Method -Name $name).Source
    }
    '}}'
)
Add-Type -TypeDefinition ($code -join "`n") -CompilerOptions '/langversion:5'
[EtgMultiplayer.EtgMultiplayerPlugin]::RunGunSoulPileTests()
Write-Output 'PASS Gun Soul pile: pickup ownership, persistence, drop and exception cleanup (offline)'
