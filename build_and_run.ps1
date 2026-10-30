param(
    [switch]$BuildOnly,
    [switch]$DeployOnly
)

$ErrorActionPreference = 'Stop'
if ($BuildOnly -and $DeployOnly) { throw 'Choose either -BuildOnly or -DeployOnly.' }
# Neither deployment nor the default dual launch may precede the unresolved
# native-storage boundary. BuildOnly remains an offline operation.
. (Join-Path $PSScriptRoot 'tests\ProbeRunRules.ps1')
Assert-ProbeNativeStorageLaunch -LaunchRequested (-not [bool]$BuildOnly)
$root = Split-Path -Parent $PSScriptRoot
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $PSScriptRoot 'build\EtgMultiplayerMod.dll'
$src = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' -File |
    Sort-Object Name | ForEach-Object { $_.FullName })
$managed = Join-Path $root 'EtG_Data\Managed'

# 注意: UnityEngine.JsonUtility 位于引擎的独立模块程序集（不是 CoreModule），
# 掉落物信息卡文案的 JSON 装载/默认模板写出需要它（src/EtgMultiplayerDropInfoText.cs）。
$references = @(
    "$managed\mscorlib.dll",
    "$managed\System.dll",
    "$managed\System.Core.dll",
    "$root\BepInEx\core\BepInEx.dll",
    "$root\BepInEx\core\0Harmony.dll",
    "$managed\Assembly-CSharp.dll",
    "$managed\Assembly-CSharp-firstpass.dll",
    "$managed\PlayMaker.dll",
    "$managed\UnityEngine.dll",
    "$managed\UnityEngine.CoreModule.dll",
    "$managed\UnityEngine.ImageConversionModule.dll",
    "$managed\UnityEngine.PhysicsModule.dll",
    "$managed\UnityEngine.Physics2DModule.dll",
    "$managed\UnityEngine.AnimationModule.dll",
    "$managed\UnityEngine.IMGUIModule.dll"
    "$managed\UnityEngine.ParticleSystemModule.dll",
    "$managed\UnityEngine.TextRenderingModule.dll",
    "$managed\UnityEngine.JSONSerializeModule.dll"
) | ForEach-Object { "-r:$_" }

# Independent original sprites are embedded so a deployed DLL needs no writable
# docs directory. Missing resources still fall back to the native text UI.
$spriteResources = @(
    foreach ($folder in @('sprites', 'browser-sprites')) {
        Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot "docs\lobby-v1\assets\$folder") -Filter '*.png' -File |
            ForEach-Object { "-resource:$($_.FullName),EtgmSprites.$folder.$($_.Name)" }
    }
)
# The full source/resource/reference command now exceeds Windows' 32767-character
# process command-line limit. csc response files preserve all inputs without the
# misleading PowerShell StandardOutputEncoding launch failure at that limit.
$response = Join-Path $PSScriptRoot 'build\product-compile.rsp'
# build\ is gitignored, so a fresh checkout has no folder for the response file or the output DLL.
[void](New-Item -ItemType Directory -Force -Path (Split-Path -Parent $response))
$compileArgs = @('-nologo', '-utf8output', '-codepage:65001', '-nostdlib+', '-target:library',
    '-langversion:5', '-optimize+', "-out:$out") + $src + $references + $spriteResources
[IO.File]::WriteAllLines($response, @($compileArgs | ForEach-Object { '"' + $_ + '"' }),
    [Text.UTF8Encoding]::new($true))
& $csc -noconfig "@$response"
if ($LASTEXITCODE -ne 0) { throw 'BUILD-FAILED-NOT-DEPLOYED' }
if ($BuildOnly) {
    Write-Host 'BUILD-OK NOT-DEPLOYED'
    return
}
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) {
    throw 'BUILD-OK NOT-DEPLOYED: close running game instances before replacing the plugin.'
}

Copy-Item -LiteralPath $out -Destination (Join-Path $root 'BepInEx\plugins\EtgMultiplayerMod.dll') -Force

# Sockets 后端的 bridge 从 Mod 自己的插件依赖目录加载（受信根 BepInEx\plugins\etgm_native，
# 见 EtgMultiplayerSteamBridge.cs 的 SteamSocketsBridgeRoot）。bridge 没构建过不算部署失败：
# 迁移期默认后端仍是 p2p，显式选 sockets 时会以 bridge-load:ModuleMissing 明确失败。
$bridgeDir = Join-Path $PSScriptRoot 'native\steamnet_bridge\build\x64\Release'
$bridgeDll = Join-Path $bridgeDir 'etgm_steamnet_bridge.dll'
$bridgeStamp = "$bridgeDll.build.txt"
$bridgeTarget = Join-Path $root 'BepInEx\plugins\etgm_native'
if ((Test-Path -LiteralPath $bridgeDll) -and (Test-Path -LiteralPath $bridgeStamp)) {
    New-Item -ItemType Directory -Path $bridgeTarget -Force | Out-Null
    Copy-Item -LiteralPath $bridgeDll -Destination $bridgeTarget -Force
    Copy-Item -LiteralPath $bridgeStamp -Destination $bridgeTarget -Force
    Write-Host ('BRIDGE-DEPLOYED ' + (Split-Path -Leaf $bridgeDll))
} else {
    Write-Host 'BRIDGE-NOT-BUILT (the sockets backend would report bridge-load:ModuleMissing)'
}
if ($DeployOnly) {
    Write-Host 'BUILD-OK DEPLOYED-NOT-STARTED'
    return
}

# Invoking the script without a mode requests the interactive dual-box test.
Start-Process -FilePath (Join-Path $root 'EtG.exe') -WorkingDirectory $root `
    -ArgumentList '-windowed','-etgm-listen','7777','-etgm-tag','A','-etgm-showui','-etgm-autohost','-etgm-window','960x540','-etgm-pos','0,100'
Start-Sleep -Seconds 4
Start-Process -FilePath (Join-Path $root 'EtG.exe') -WorkingDirectory $root `
    -ArgumentList '-windowed','-etgm-listen','7778','-etgm-connect','127.0.0.1:7777','-etgm-tag','B','-etgm-showui','-etgm-window','960x540','-etgm-pos','960,100'
Write-Host 'BUILD-OK DEPLOYED-AND-STARTED'
