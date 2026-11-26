# Included inside the generated CLR compilation unit, after its first namespace.
# Match the selected product revision; older tables contained the equipment inline.
param([string]$Project, [string]$BaselineRevision)
foreach ($name in 'EtgMultiplayerStatsEquipment.cs', 'EtgMultiplayerVitalsEquipmentWire.cs') {
    $text = if ($BaselineRevision) {
        $lines = & git -C $Project show "${BaselineRevision}:src/$name"
        if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline source: $name" }
        $lines -join "`n"
    } else { [IO.File]::ReadAllText((Join-Path $Project "src/$name")) }
    # System, Collections.Generic and Text are already imported by both runners.
    $text.Substring($text.IndexOf('namespace EtgMultiplayer', [StringComparison]::Ordinal))
}
