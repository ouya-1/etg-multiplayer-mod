#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../..'
. (Join-Path $root 'tools/test_input_index.ps1')
$fixture = Join-Path $PSScriptRoot 'DaisukePaymentTests.cs'
$files = Get-EtgmSourceFile (Join-Path $root 'src') | Where-Object Name -In 'EtgMultiplayerNpcModeServices.cs','EtgMultiplayerMenu.cs'
$index = New-TestInputIndex -SourceFiles ($files.FullName + $fixture)
$code = @(
    Get-Content -Raw -LiteralPath $fixture
    'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
    foreach ($name in 'NpcDaisukePaymentPrefix','MenuText') {
        (Get-TestMember -Index $index -TypeName EtgMultiplayer.EtgMultiplayerPlugin -Kind Method -Name $name).Source
    }
    '}}'
)
Add-Type -TypeDefinition ($code -join "`n") -CompilerOptions '/langversion:5'
[EtgMultiplayer.EtgMultiplayerPlugin]::RunDaisukePaymentTests()
Write-Output 'PASS Daisuke foyer payment: client, host, native controls (offline)'
