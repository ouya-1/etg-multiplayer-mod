#requires -Version 7.0
param([ValidateSet(1)][int]$MaxParallel = 1)
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../..'
. (Join-Path $root 'tools/test_input_index.ps1')
$ui = Join-Path $root 'src/Gameplay/ItemsAndOther/UI'
$index = New-TestInputIndex -SourceFiles @(
    (Join-Path $ui 'EtgMultiplayerMinimap.cs')
    (Join-Path $PSScriptRoot 'MinimapPartyRevealTests.cs')
)
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$code = @(
    Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'MinimapPartyRevealTests.cs')
    Get-Content -Raw -LiteralPath (Join-Path $ui 'EtgMultiplayerMinimapCoopRules.cs')
    'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
    (Get-TestMember -Index $index -TypeName $plugin -Kind NestedType -Name MinimapDisplayState).Source
    (Get-TestMember -Index $index -TypeName $plugin -Kind Field -Name minimapDisplayState).Source
    foreach ($name in 'MinimapRevealCoopPrefix','MinimapLateUpdatePartyFillPrefix',
                      'PaintPartyExploredObscuredRoom','IsMinimapFloorSide') {
        (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $name).Source
    }
    '}}'
)
Add-Type -TypeDefinition ($code -join "`n") -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.EtgMultiplayerPlugin]::RunMinimapPartyRevealTests()
Write-Output 'PASS minimap party reveal: isolated, overlapping, current, secret, map-only and changed room'
