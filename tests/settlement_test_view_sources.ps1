# Included after the first namespace; use the view dependencies of the selected revision.
param([string]$Project, [string]$BaselineRevision, [string]$Score, [bool]$HasEquipmentPages)
$files = @()
if ($Score.Contains('SettlementViewKeyCache.Key')) { $files += 'EtgMultiplayerSettlementViewKey.cs' }
else {
    $legacy = [regex]::Match($Score, '(?ms)^        private string SettlementNamesVersion\(\).*?^        \}')
    if (-not $legacy.Success) { throw 'Legacy settlement name key missing' }
    'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $legacy.Value + '} }'
}
if ($HasEquipmentPages) { & "$PSScriptRoot/settlement_test_equipment_sources.ps1" (Join-Path $Project 'src') $BaselineRevision }
foreach ($name in $files) {
    $text = if ($BaselineRevision) {
        $lines = & git -C $Project show "${BaselineRevision}:src/$name"
        if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline source: $name" }
        $lines -join "`n"
    } else { [IO.File]::ReadAllText((Join-Path $Project "src/$name")) }
    # The fixture already imports System, Collections.Generic, Globalization and Text.
    $text.Substring($text.IndexOf('namespace EtgMultiplayer', [StringComparison]::Ordinal))
}
