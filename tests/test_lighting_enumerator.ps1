param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
& (Join-Path $PSHOME 'pwsh.exe') -NoProfile -File (Join-Path $PSScriptRoot 'test_room_lighting_visual.ps1') -SourceRoot $SourceRoot -OutputDirectory $OutputDirectory -Mode enumerator
exit $LASTEXITCODE
