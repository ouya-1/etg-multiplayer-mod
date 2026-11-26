#requires -Version 7.0
param(
    [string]$SourceDirectory = '',
    [string]$OutputDirectory = '',
    [string]$SourceRevision = ''
)

$ErrorActionPreference = 'Stop'
if ($SourceRevision) { throw 'SourceRevision is retired; use a worktree SourceDirectory.' }
$runner = Join-Path $PSScriptRoot 'PlayerRageFaceOffline.ps1'
$arguments = @('-NoProfile', '-File', $runner, '-OutputPrefix', 'etgm-rage-face-retirement-')
if ($SourceDirectory) { $arguments += @('-SourceDirectory', $SourceDirectory) }
if ($OutputDirectory) { $arguments += @('-OutputDirectory', $OutputDirectory) }
& (Join-Path $PSHOME 'pwsh.exe') @arguments
exit $LASTEXITCODE
