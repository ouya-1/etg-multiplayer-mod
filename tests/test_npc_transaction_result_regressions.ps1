param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [string]$OutputDirectory,
    [switch]$NoBaseline
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; invoke pwsh -NoProfile.' }
$arguments = @{ SourceDirectory = $SourceDirectory; Suite = 'ResultRegressions'; NoBaseline = $NoBaseline }
if ($OutputDirectory) { $arguments.OutputDirectory = $OutputDirectory }
& (Join-Path $PSScriptRoot 'test_npc_transactions.ps1') @arguments
exit $LASTEXITCODE
