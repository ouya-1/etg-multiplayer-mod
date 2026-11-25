param(
    [Parameter(Mandatory)][string]$SourceRoot,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [switch]$ExpectMeatBun,
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-vitals-recovery-containers-' + [guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; invoke with -NoProfile.' }
& (Join-Path $PSScriptRoot 'test_recovery_meatbun.ps1') -SourceRoot $SourceRoot -RecoveryContainers `
    -DecompiledRoot $DecompiledRoot -ExpectMeatBun:$ExpectMeatBun -OutputDirectory $OutputDirectory
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
