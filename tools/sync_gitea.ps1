#requires -Version 7.0
[CmdletBinding(DefaultParameterSetName = 'Commit')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Commit')]
    [string]$Message,
    [Parameter(Mandatory, ParameterSetName = 'Commit')]
    [string[]]$Paths,
    [Parameter(Mandatory, ParameterSetName = 'Push')]
    [switch]$PushOnly,
    [Parameter(Mandatory, ParameterSetName = 'Check')]
    [switch]$Check
)
$ErrorActionPreference = 'Stop'
$python = Get-Command python -CommandType Application -ErrorAction Stop | Select-Object -First 1
$arguments = @((Join-Path $PSScriptRoot 'gitea_sync.py'))
switch ($PSCmdlet.ParameterSetName) {
    'Commit' { $arguments += @('sync', '--message', $Message, '--paths') + $Paths }
    'Push' { $arguments += 'push' }
    'Check' { $arguments += 'check' }
}
& $python.Source @arguments
if ($LASTEXITCODE -ne 0) {
    throw "Gitea synchronization/check failed (exit $LASTEXITCODE). Work is not confirmed synchronized."
}
