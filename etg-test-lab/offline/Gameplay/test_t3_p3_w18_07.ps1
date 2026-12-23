$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$source=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Economy/EtgMultiplayerCurrencyBaseline.cs'))
$bridge=[IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerShopStealable.cs'))
function Assert($condition,$name) { if (-not $condition) { throw $name }; Write-Host "PASS $name" }
function Method($s,$name) {
    $m=[regex]::Match($s, '(?ms)^        (?:internal static|private static|private) [^\r\n]+? '+$name+'(?:<T>)?\([^{}]*?^        \{.*?^        \}')
    if (!$m.Success) { throw "missing $name" }; return $m.Value
}
Assert ($source.Contains('internal static class CurrencyBaselineFlow') -and !$source.Contains('partial class EtgMultiplayerPlugin')) 'baseline exited plugin partial'
Assert ($bridge.Contains('private static void HostShopStealableSyncPostfix(') -and $bridge.Contains('private static bool TryReplayShopStealableTrapPrefix(')) 'existing shop handler signatures'
$receive=Method $source 'HandleCoinBaseline'
$install=Method $source 'InstallIncomeBaseline'
Assert ($receive.IndexOf('generation < port.Namespace.Active') -lt $receive.IndexOf('port.Namespace.BeginClientInstall')) 'stale namespace gate precedes install'
Assert ($receive.Contains('coinOffset + coinCount * port.CoinSize != packet.Length') -and $receive.IndexOf('ValidateLiveCoinBaselineRows') -lt $receive.IndexOf('port.Namespace.BeginClientInstall')) 'malformed length and conflicting rows gated before begin'
Assert ($install.IndexOf('TryPrepareBaselineCoinState') -lt $install.IndexOf('AdoptAuthoritativeBranch') -and $install.IndexOf('port.Template') -lt $install.IndexOf('TryPrepareBaselineCoinState')) 'templates and terminal cut prepared before wallet mutation'
Assert ($install.Contains('if (port.Restored)') -and $install.Contains('wallet.AdoptPendingBaseline') -and $install.Contains('IncomeApplicator.Apply')) 'restored adoption and fresh credit paths retained'
$validate=Method $source 'ValidateLiveCoinBaselineRows'
$id=Method $source 'baselineIdFrom'
$testType='using System; using System.Collections.Generic; public static class W1807 { '+$validate.Replace('internal static','public static')+' '+$id.Replace('internal static','public static')+' }'
Add-Type -TypeDefinition $testType -CompilerOptions '/langversion:5'
$empty=[byte[]]::new(0); Assert ([W1807]::ValidateLiveCoinBaselineRows($empty,0,0,36)) 'valid empty live table'
$rows=[byte[]]::new(72); $rows[0]=1; $rows[36]=2; Assert ([W1807]::ValidateLiveCoinBaselineRows($rows,0,2,36)) 'valid distinct live ids'
$rows[36]=1; $rows[42]=254; Assert (!([W1807]::ValidateLiveCoinBaselineRows($rows,0,2,36))) 'conflicting duplicate rejected'
$rows[0]=0; Assert (!([W1807]::ValidateLiveCoinBaselineRows($rows,0,2,36))) 'invalid zero id rejected'
$g=[guid]::Parse('11223344-5566-7788-99aa-bbccddeeff00'); $expect=$g.ToByteArray()
[BitConverter]::GetBytes([uint64]0x0807060504030201).CopyTo(($first=[byte[]]::new(8)),0)
for ($i=0;$i -lt 8;$i++) { $expect[$i]=$expect[$i] -bxor $first[$i]; $expect[$i+8]=$expect[$i+8] -bxor 255 }
$expect[0]=$expect[0] -bxor 0x52; $expect[1]=$expect[1] -bxor 0x33
Assert ([W1807]::baselineIdFrom($g,[uint64]0x0807060504030201,-1) -eq [guid]::new($expect)) 'baseline identity wire bytes'
