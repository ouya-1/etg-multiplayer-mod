#requires -Version 7.0
param([string]$Revision)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
# No game/library or filesystem output; run each revision in its own pwsh process.
$env:ETGM_PLAYER_SHOT_MODEL = 'hybrid'
$parts = foreach ($name in 'PlayerShots','PlayerShotLease','PlayerShotProduction','ProjectileWire','AllocA1Pilot','Protocol','ReliableStream','ProjectileMotion') {
    $path = "src/EtgMultiplayer$name.cs"
    if ($Revision) {
        $lines = git -C $project show "${Revision}:$path"
        if ($LASTEXITCODE) { throw "Cannot read $path at $Revision" }
        ($lines -join "`n").TrimStart([char]0xFEFF)
    } else { [IO.File]::ReadAllText((Join-Path $project $path)) }
}
$parts += foreach ($name in 'PlayerShotModelTests','PlayerShotCorrectionFlushTests') { [IO.File]::ReadAllText((Join-Path $PSScriptRoot "$name.cs")) }
$usings = $parts | ForEach-Object { [regex]::Matches($_, '(?m)^using [^;\r\n]+;') | ForEach-Object Value } | Select-Object -Unique
$body = $parts | ForEach-Object { [regex]::Replace($_, '(?m)^using [^;\r\n]+;\r?\n', '') }
$options = @('/nowarn:0649,0414,0169')
if ($parts -match '\bclass\s+ShotRecordLayout\b') { $options += '/define:SHOT_LAYOUT_380' }
Add-Type -TypeDefinition (($usings -join "`n") + "`n" + ($body -join "`n")) -CompilerOptions $options
exit [EtgMultiplayer.EtgMultiplayerPlugin]::RunCorrectionFlush()
