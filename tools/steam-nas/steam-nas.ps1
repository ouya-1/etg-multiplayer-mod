[CmdletBinding()]
param(
    [ValidateSet('Check', 'Inspect', 'Relay', 'Credentials')]
    [string]$Action = 'Check'
)
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$tools = Join-Path $project 'native\steamnet_bridge\tools'
$python = Get-Command py -ErrorAction Stop
$env:PYTHONIOENCODING = 'utf-8'
$arguments = @('-3.13')
switch ($Action) {
    'Check' {
        $arguments += Join-Path $tools 'run_nas_relay.py'
    }
    'Inspect' {
        $out = Join-Path $project ('build\next-round\nas-inspect-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
        $arguments += @( (Join-Path $tools 'inspect_steam_guest.py'), '--inspect', '--out-dir', $out )
    }
    'Relay' {
        $arguments += @( (Join-Path $tools 'run_nas_relay.py'), '--live' )
    }
    'Credentials' {
        # Password prompt is hidden. Never pass a password on the command line.
        $arguments += @( (Join-Path $tools 'steam_nas_lab\secrets_store.py'), '--replace' )
    }
}
& $python.Source @arguments
exit $LASTEXITCODE
