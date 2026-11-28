# Append namespaces to the settlement fixture's generated compilation unit (imports are already present).
param([string]$SourceDirectory, [string]$BaselineRevision)

function Get-ProductNamespace([string]$Name) {
    $text = if ($BaselineRevision) {
        $lines = & git -C $SourceDirectory show "${BaselineRevision}:src/$Name"
        if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline source: $Name" }
        $lines -join "`n"
    } else { [IO.File]::ReadAllText((Join-Path $SourceDirectory $Name)) }
    $text.Substring($text.IndexOf('namespace EtgMultiplayer', [StringComparison]::Ordinal))
}

Get-ProductNamespace 'EtgMultiplayerStatsEquipment.cs'
$wire = Get-ProductNamespace 'EtgMultiplayerVitalsEquipmentWire.cs'
$wire
if ($wire.Contains('CompatPickupWireMap')) {
    foreach ($name in 'EtgMultiplayerCompatEquipmentRefs.cs', 'EtgMultiplayerCompatWireMap.cs',
        'EtgMultiplayerCompatCatalogHello.cs', 'EtgMultiplayerCompatPickups.cs') {
        Get-ProductNamespace $name
    }
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'SettlementTestCatalog.cs'))
    'namespace EtgMultiplayer {'
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CompatConsumableTypes.cs'))
    '}'
}
