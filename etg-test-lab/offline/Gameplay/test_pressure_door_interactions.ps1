#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../..'
. (Join-Path $root 'tools/test_input_index.ps1')
$units = 'EtgMultiplayerPressureDoorBindings.cs','EtgMultiplayerPressureCollisionOrigin.cs','EtgMultiplayerPressureDoorContact.cs'
$sources = $units + @('EtgMultiplayerPressureDoorState.cs','EtgMultiplayerPressureDoorWire.cs','EtgMultiplayerCombat.cs')
$files = Get-EtgmSourceFile (Join-Path $root 'src') | Where-Object Name -In $sources
$index = New-TestInputIndex -SourceFiles $files.FullName
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$code = @(
    Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'PressureDoorInteractionsTests.cs')
    foreach ($tree in $index.Compilation.SyntaxTrees) {
        if ([IO.Path]::GetFileName($tree.FilePath) -in $units) {
            foreach ($member in $tree.GetRoot().Members) { $member.ToString() }
        }
    }
    'namespace EtgMultiplayer {'
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.PressureDoorEvent').Source
    'internal static class PressureDoorWire {'
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.PressureDoorWire.EnvironmentKind').Source
    '}'
    'public partial class EtgMultiplayerPlugin {'
    (Get-TestMember -Index $index -TypeName $plugin -Kind NestedType -Name PressureDoorTerminal).Source
    foreach ($name in 'PressureDoorTerminalCapacity','pressureDoorTerminals') {
        (Get-TestMember -Index $index -TypeName $plugin -Kind Field -Name $name).Source
    }
    (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name IsFinite).Source
    '}}'
)
Add-Type -TypeDefinition ($code -join "`n") -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.EtgMultiplayerPlugin]::RunPressureDoorInteractionsTests()
Write-Output 'PASS pressure doors: trigger scopes, collision origins, binding lifetime (offline)'
