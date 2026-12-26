#requires -Version 7
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../Gameplay/helpers/GameplayOfflineCompilation.ps1"
$index = Get-H2UnitIndex "$PSScriptRoot/../../../src"
$units = foreach ($unit in 'ShrineTransactions','ShrineMeta','ShrineRules','PacketSlice','SharedKeysCore') {
    $index.get_Item("EtgMultiplayer$unit.cs")
}
$fixture = Get-Content -LiteralPath "$PSScriptRoot/ShrineTransactionTests.cs" -Raw
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($index.get_Item('EtgMultiplayerShrines.cs'))).GetRoot()
$members = $tree.Members[0].Members[0].Members | Where-Object {
    $_.Identifier.ValueText -notin 'InstallSharedShrineKeyHooks','InstallShrineHooks','PatchShrineEffect','BeholsterFlagTranspiler'
}
$transport = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($index.get_Item('EtgMultiplayerTransport.cs'))).GetRoot()
$types = $transport.Members[0].Members | Where-Object { $_.Identifier.ValueText -in 'PeerHandle','SendResult' }
$protocol = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($index.get_Item('EtgMultiplayerProtocol.cs'))).GetRoot()
$types += $protocol.Members[0].Members.Where({$_.Identifier.ValueText -eq 'OriginBindingTable'})
$keys = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($index.get_Item('EtgMultiplayerSharedKeys.cs'))).GetRoot()
$authority = $keys.Members[0].Members.Where({$_.Identifier.ValueText -eq 'SharedKeySettlement'}).Members.Where({$_.Identifier.ValueText -eq 'UseAuthority'})
$blank = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($index.get_Item('EtgMultiplayerBlankBossCap.cs'))).GetRoot()
$members += $blank.Members[0].Members.Where({$_.Identifier.ValueText -eq 'EtgMultiplayerPlugin'}).Members.Where({
    $_.Identifier.ValueText -in 'BlankBossUse','TryBeginBlankBossUse','BlankBossManualInput' -or $_.Declaration.Variables.Identifier.ValueText -in 'blankBossUse','nativeInputBlank'
})
$fixture += "namespace EtgMultiplayer { $types internal static class SharedKeySettlement { $authority } public partial class EtgMultiplayerPlugin { $($members -join "`n") } }"
Invoke-H2Fixture ShrineTransactions $fixture $units
