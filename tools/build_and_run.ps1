#requires -Version 7.0
param([switch]$BuildOnly, [string]$BuildGameRoot)
$ErrorActionPreference = 'Stop'
if (-not $BuildOnly) { throw 'This entry requires -BuildOnly.' }
$arguments = @('-BuildOnly')
if ($BuildGameRoot) { $arguments += @('-BuildGameRoot', $BuildGameRoot) }
& (Join-Path $PSHOME 'pwsh.exe') -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot '../build_and_run.ps1') @arguments
exit $LASTEXITCODE
