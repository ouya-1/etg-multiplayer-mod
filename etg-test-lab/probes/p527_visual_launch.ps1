param(
    # One game instance with the product plugin only (no fixture): used to check what the host
    # actually renders at a given window size before/independently of the four-player runner.
    [string]$Tag = 'V',
    [string]$Window = '1280x1440',
    [string]$Pos = '0,168',
    [string]$ExtraArgs = '',
    [string]$LogDirectory = '',
    [int]$ListenPort = 18300
)
$probeAssetBase = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../offline/Presentation'))
$ErrorActionPreference = 'Stop'
. (Join-Path $probeAssetBase '../../probes/ProbeRunRules.ps1')
Assert-ProbeNativeStorageLaunch -LaunchRequested $true
$project = (Join-Path $probeAssetBase '../../..')
$root = Split-Path -Parent $project
$plugins = Join-Path $root 'BepInEx\plugins'

if (-not $LogDirectory) {
    $LogDirectory = Join-Path $project ('build\visual\p527-launch-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$logPath = [IO.Path]::GetFullPath((Join-Path $LogDirectory 'player.log'))
New-Item -ItemType Directory -Path (Split-Path -Parent $logPath) -Force | Out-Null

$size = $Window.Split('x')
$arguments = @(
    '-windowed', '-screen-width', $size[0], '-screen-height', $size[1],
    '-etgm-window', $Window,
    '-etgm-pos', $Pos,
    '-etgm-listen', $ListenPort.ToString(),
    '-etgm-tag', $Tag,
    '-etgm-client-id', '00000000-0000-0000-0000-000000000009',
    '-logFile', "`"$logPath`""
)
if ($ExtraArgs) { $arguments += $ExtraArgs.Split(' ', [StringSplitOptions]::RemoveEmptyEntries) }

$process = Start-Process -FilePath (Join-Path $root 'EtG.exe') -WorkingDirectory $root `
    -ArgumentList $arguments -PassThru
$process.Id | Set-Content -LiteralPath (Join-Path $LogDirectory 'pid.txt') -Encoding ASCII
Write-Output ("P527-LAUNCH pid={0} window={1} pos={2} log={3}" -f $process.Id, $Window, $Pos, $logPath)
Write-Output ("P527-LAUNCH-DIR " + (Split-Path -Parent $logPath))
