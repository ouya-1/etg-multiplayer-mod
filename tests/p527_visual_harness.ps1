param(
    # P5-27 临时夹具：单进程把提示/toast 画出来 + 引擎帧缓冲截图（受控分辨率）。
    [string]$Window = '1280x1440',
    [string]$Pos = '0,168',
    [string]$Tag = 'V',
    [string]$OutDirectory = '',
    [switch]$FoyerHint,
    [switch]$ExitHint,
    [switch]$Kill,
    [switch]$Settle,
    [int]$TimeoutSeconds = 300,
    [switch]$CompileOnly,
    [switch]$NoLaunch
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
# -NoLaunch still deploys to the formal plugin directory; only compilation is safe.
Assert-ProbeNativeStorageLaunch -LaunchRequested (-not [bool]$CompileOnly)
$project = Split-Path -Parent $PSScriptRoot
$root = Split-Path -Parent $project
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$managed = Join-Path $root 'EtG_Data\Managed'
$product = Join-Path $project 'build\EtgMultiplayerMod.dll'
$output = Join-Path $project 'build\EtgP527Visual.dll'
$deployed = Join-Path $root 'BepInEx\plugins\EtgP527Visual.dll'

if (Get-Process -Name EtG -ErrorAction SilentlyContinue) {
    throw 'Close the existing game instances before running the P5-27 visual harness.'
}
if ((Get-FileHash -LiteralPath $product).Hash -ne
    (Get-FileHash -LiteralPath (Join-Path $root 'BepInEx\plugins\EtgMultiplayerMod.dll')).Hash) {
    throw 'Build and deployed product plugins differ.'
}

$references = @(
    "$managed\mscorlib.dll", "$managed\System.dll", "$managed\System.Core.dll",
    "$managed\Assembly-CSharp.dll", "$managed\Assembly-CSharp-firstpass.dll",
    "$managed\UnityEngine.dll", "$managed\UnityEngine.CoreModule.dll",
    "$managed\UnityEngine.PhysicsModule.dll", "$managed\UnityEngine.ScreenCaptureModule.dll",
    "$root\BepInEx\core\BepInEx.dll", $product
) | ForEach-Object { "-r:$_" }

& $csc -nologo -codepage:65001 -noconfig -nostdlib+ -target:library -langversion:5 `
    "-out:$output" (Join-Path $PSScriptRoot 'P527VisualHarness.cs') @references
if ($LASTEXITCODE -ne 0) { throw 'P5-27 visual harness compilation failed.' }
Write-Output ("P527-HARNESS BUILD-OK " + $output)
if ($CompileOnly) { return }

Copy-Item -LiteralPath $output -Destination $deployed -Force

if (-not $OutDirectory) {
    $OutDirectory = Join-Path $project ('build\visual\p527-harness-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
New-Item -ItemType Directory -Path $OutDirectory -Force | Out-Null
$logPath = [IO.Path]::GetFullPath((Join-Path $OutDirectory 'player.log'))

$size = $Window.Split('x')
$arguments = @(
    '-windowed', '-screen-width', $size[0], '-screen-height', $size[1],
    '-etgm-window', $Window, '-etgm-pos', $Pos,
    '-etgm-listen', '18340', '-etgm-tag', $Tag, '-etgm-autohost', '-etgm-godmode', 'false',
    '-etgm-client-id', '00000000-0000-0000-0000-000000000005',
    '-logFile', "`"$logPath`"",
    '-etgm-p527-visual', '-etgm-p527-tag', $Tag, '-etgm-p527-window', $Window,
    '-etgm-p527-out', "`"$OutDirectory`"", '-etgm-p527-hold', '2', '-etgm-p527-frames', '3'
)
if ($FoyerHint) { $arguments += '-etgm-p527-foyer-hint' }
if ($ExitHint) { $arguments += '-etgm-p527-exit-hint' }
if ($Kill) { $arguments += '-etgm-p527-kill' }
if ($Settle) { $arguments += '-etgm-p527-settle' }
if ($NoLaunch) {
    Write-Output ("P527-HARNESS ARGS " + ($arguments -join ' '))
    Write-Output ("P527-HARNESS DIR " + $OutDirectory)
    return
}

$process = Start-Process -FilePath (Join-Path $root 'EtG.exe') -WorkingDirectory $root `
    -ArgumentList $arguments -PassThru
$process.Id | Set-Content -LiteralPath (Join-Path $OutDirectory 'pid.txt') -Encoding ASCII
Write-Output ("P527-HARNESS LAUNCH pid={0} window={1} tag={2} out={3}" -f $process.Id, $Window, $Tag, $OutDirectory)

$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
while (-not $process.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 2 }
if (-not $process.HasExited) {
    Write-Output 'P527-HARNESS TIMEOUT stopping only this PID'
    Stop-Process -Id $process.Id -Force
    Start-Sleep -Seconds 2
}
$reportPath = Join-Path $OutDirectory ('report-' + $Tag + '.log')
if (Test-Path -LiteralPath $reportPath) {
    Get-Content -LiteralPath $reportPath | ForEach-Object { Write-Output ('REPORT ' + $_) }
} else {
    Write-Output 'P527-HARNESS no report file'
}
Write-Output ("P527-HARNESS DIR " + $OutDirectory)
