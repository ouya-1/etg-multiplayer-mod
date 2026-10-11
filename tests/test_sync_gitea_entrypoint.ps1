#requires -Version 7.0
param([string]$WrapperPath)
$ErrorActionPreference = 'Stop'
$wrapper = if ($WrapperPath) { $WrapperPath } else {
    Join-Path (Split-Path $PSScriptRoot -Parent) 'tools/sync_gitea.ps1'
}
$helper = Join-Path (Split-Path $wrapper -Parent) 'gitea_sync.py'
$global:GiteaEntrypointFixture = @{
    Received = @()
    ExitCode = 0
}
$script:checks = 0

function Get-Command {
    [CmdletBinding()]
    param(
        [Parameter(Position = 0)][string]$Name,
        [string]$CommandType
    )
    if ($Name -ne 'python' -or $CommandType -ne 'Application') {
        throw 'Unexpected command resolution in the wrapper.'
    }
    @(
        [pscustomobject]@{ Source = 'Invoke-GiteaPythonFixture' }
        [pscustomobject]@{ Source = 'ThisSecondPythonMustNeverRun' }
    )
}

function Invoke-GiteaPythonFixture {
    $global:GiteaEntrypointFixture.Received = @($args)
    Set-Variable -Name LASTEXITCODE -Scope 1 -Value $global:GiteaEntrypointFixture.ExitCode
}

function Assert-Arguments([string[]]$Expected) {
    $received = $global:GiteaEntrypointFixture.Received
    if ($received.Count -ne $Expected.Count) {
        throw 'Argument count changed.'
    }
    $script:checks++
    for ($i = 0; $i -lt $Expected.Count; $i++) {
        if ($received[$i] -cne $Expected[$i]) {
            throw "Argument $i changed."
        }
        $script:checks++
    }
}

& $wrapper -Check
Assert-Arguments @($helper, 'check')

& $wrapper -PushOnly
Assert-Arguments @($helper, 'push')

$message = 'Reviewed change with spaces, refs #4'
$paths = @('src/file with spaces.cs', 'docs/current/PROJECT_STATUS.md')
& $wrapper -Message $message -Paths $paths
Assert-Arguments (@($helper, 'sync', '--message', $message, '--paths') + $paths)

$global:GiteaEntrypointFixture.ExitCode = 23
$rejected = $false
try {
    & $wrapper -Check
} catch {
    if ($_.Exception.Message -notmatch 'exit 23') { throw }
    $rejected = $true
}
if (-not $rejected) { throw 'A failing Python process must not report synchronization.' }
$script:checks++
$global:LASTEXITCODE = 0
"PASS: $($script:checks) entrypoint checks; no Git writes or network requests."
