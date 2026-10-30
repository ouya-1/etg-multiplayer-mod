param(
    # 掉落物信息卡的**单进程视觉夹具**：受控分辨率 + 引擎帧缓冲截图（R8 方法，不用桌面截图）。
    # 一次跑一档分辨率；`-AllTiers` 顺序跑三档（同一时刻只允许一个 EtG 进程）。
    [string]$Window = '1920x1080',
    [string]$Pos = '0,60',
    [string]$Tag = '',
    [string]$OutDirectory = '',
    [int]$Item = 0,
    [int]$ListenPort = 18450,
    [int]$TimeoutSeconds = 420,
    [switch]$AllTiers,
    [switch]$CompileOnly,
    [switch]$NoLaunch,
    # #375：三条新来源各拍一轮（ground 是原有那条地面路径）。
    [ValidateSet('ground', 'pedestal', 'shop', 'thrown')][string]$Source = 'ground',
    # 原生存储隔离仍未验收；实机测试按 docs/current/NATIVE_TEST_AUTHORIZATION.md 的长期授权执行。
    [switch]$LaunchGame,
    [switch]$UserAuthorizedLive,
    [switch]$SaveProtectionWaived
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')
# 默认（不传授权开关）仍然按原生存储隔离未验收处理：报 NATIVE_STORAGE_ISOLATION_UNVERIFIED，
# 并由 tests/test_probe_historical_entry_block.ps1 守着。只有显式 -LaunchGame + -UserAuthorizedLive
# + -SaveProtectionWaived 才按 docs/current/NATIVE_TEST_AUTHORIZATION.md 的长期授权执行
#（与 tests/run_real_play_probe.ps1 同一套入口，且仍然如实记 nativeStorageIsolationVerified=false）。
if ($LaunchGame) {
    Assert-ProbeLaunchMode -LaunchRequested $true -UserAuthorizedLive ([bool]$UserAuthorizedLive) `
        -SaveProtectionWaived ([bool]$SaveProtectionWaived)
}
Assert-ProbeNativeStorageLaunch -LaunchRequested (-not [bool]$CompileOnly) -StorageIsolationWaived:$LaunchGame
$project = Split-Path -Parent $PSScriptRoot
$root = Split-Path -Parent $project
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$managed = Join-Path $root 'EtG_Data\Managed'
$product = Join-Path $project 'build\EtgMultiplayerMod.dll'
$output = Join-Path $project 'build\EtgDropInfoVisual.dll'
$deployed = Join-Path $root 'BepInEx\plugins\EtgDropInfoVisual.dll'

if ((Get-FileHash -LiteralPath $product).Hash -ne
    (Get-FileHash -LiteralPath (Join-Path $root 'BepInEx\plugins\EtgMultiplayerMod.dll')).Hash) {
    throw 'Build and deployed product plugins differ.'
}

$references = @(
    "$managed\mscorlib.dll", "$managed\System.dll", "$managed\System.Core.dll",
    "$managed\Assembly-CSharp.dll", "$managed\Assembly-CSharp-firstpass.dll",
    "$managed\UnityEngine.dll", "$managed\UnityEngine.CoreModule.dll",
    "$managed\UnityEngine.PhysicsModule.dll", "$managed\UnityEngine.ScreenCaptureModule.dll",
    "$managed\UnityEngine.JSONSerializeModule.dll",
    "$root\BepInEx\core\BepInEx.dll", "$root\BepInEx\core\0Harmony.dll", $product
) | ForEach-Object { "-r:$_" }

& $csc -nologo -codepage:65001 -noconfig -nostdlib+ -target:library -langversion:5 `
    "-out:$output" (Join-Path $PSScriptRoot 'DropInfoVisualHarness.cs') @references
if ($LASTEXITCODE -ne 0) { throw 'Drop-Info visual harness compilation failed.' }
Write-Output ("DROPINFO-HARNESS BUILD-OK " + $output)
if ($CompileOnly) { return }

Copy-Item -LiteralPath $output -Destination $deployed -Force

# 三份 JSON：默认模板 / 改过文案 / 写坏 —— 夹具会在运行中把后两份先后覆盖到产品正在读的那份上，
# 用日志证明"改文件生效（热更新）"与"写坏回落内置默认且仍画卡"。
function New-Bundle([string]$bundle) {
    New-Item -ItemType Directory -Path $bundle -Force | Out-Null
    $default = @'
{
    "version": 1,
    "title": "掉落物",
    "qualityLabel": "品质",
    "styleLabel": "风格",
    "styleSeparator": " · ",
    "cycleHint": "{0} 切换 · 循环回自动",
    "ellipsis": "…",
    "qualityKeys": ["EXCLUDED", "SPECIAL", "COMMON", "D", "C", "B", "A", "S"],
    "qualityTexts": ["特殊", "特殊", "普通", "D", "C", "B", "A", "S"],
    "styleKeys": ["Automatic", "Beam", "Burst", "Charged", "SemiAutomatic"],
    "styleTexts": ["全自动的", "光束", "点射", "蓄力", "半自动的"],
    "ownerPendingShare": "我的掉落物 · 共享中",
    "ownerMineShared": "我的掉落物 · {0} 共享",
    "ownerSharedAnyone": "已共享 · 任何人都能捡",
    "ownerTeammate": "队友掉落物"
}
'@
    $override = $default.Replace('"title": "掉落物"', '"title": "掉落物X"').Replace('"qualityLabel": "品质"', '"qualityLabel": "质"')
    # 无 BOM 的 UTF-8（仓内既有 JSON 就是无 BOM；PowerShell 重定向会加 BOM，必须避开）。
    [IO.File]::WriteAllText((Join-Path $bundle 'default.json'), $default, (New-Object Text.UTF8Encoding($false)))
    [IO.File]::WriteAllText((Join-Path $bundle 'override.json'), $override, (New-Object Text.UTF8Encoding($false)))
    [IO.File]::WriteAllText((Join-Path $bundle 'broken.json'), $default.Replace('"version": 1,', '"version": 1'), (New-Object Text.UTF8Encoding($false)))
}

function Invoke-Tier([string]$size, [string]$pos, [int]$port, [string]$dir, [string]$tag) {
    if (-not $dir) {
        $dir = Join-Path $project ('build\visual\dropinfo-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + $size)
    }
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    if (-not $tag) { $tag = 'R' + $size }
    $bundle = Join-Path $dir 'json'
    New-Bundle $bundle
    # 刻意**不**预放 live.json：让产品跑它的"首次运行"路径（写出内置默认模板再读回来），
    # 这样模板的 ToJson/FromJson 往返也在实跑里被验证（日志 `wrote default template` + `quality=8 style=5`）。
    $live = Join-Path $bundle 'live.json'
    if (Test-Path -LiteralPath $live) { Remove-Item -LiteralPath $live -Force }
    $logPath = [IO.Path]::GetFullPath((Join-Path $dir 'player.log'))

    $dimensions = $size.Split('x')
    $arguments = @(
        '-windowed', '-screen-width', $dimensions[0], '-screen-height', $dimensions[1],
        '-etgm-window', $size, '-etgm-pos', $pos,
        '-etgm-listen', $port.ToString(), '-etgm-tag', $tag, '-etgm-autohost', '-etgm-godmode', 'false',
        '-etgm-client-id', '00000000-0000-0000-0000-000000000006',
        '-etgm-dropinfo-file', "`"$live`"",
        '-logFile', "`"$logPath`"",
        '-etgm-dropinfo-visual', '-etgm-dropinfo-tag', $tag, '-etgm-dropinfo-window', $size,
        '-etgm-dropinfo-out', "`"$dir`"", '-etgm-dropinfo-bundle', "`"$bundle`"",
        '-etgm-dropinfo-hold', '1.5', '-etgm-dropinfo-item', $Item.ToString(),
        '-etgm-dropinfo-source', $Source
    )
    if ($NoLaunch) {
        Write-Output ("DROPINFO-HARNESS ARGS " + ($arguments -join ' '))
        Write-Output ("DROPINFO-HARNESS DIR " + $dir)
        return
    }

    if (Get-Process -Name EtG -ErrorAction SilentlyContinue) {
        throw 'Close the existing game instances before running the drop-info visual harness.'
    }
    $process = Start-Process -FilePath (Join-Path $root 'EtG.exe') -WorkingDirectory $root `
        -ArgumentList $arguments -PassThru
    $process.Id | Set-Content -LiteralPath (Join-Path $dir 'pid.txt') -Encoding ASCII
    Write-Output ("DROPINFO-HARNESS LAUNCH pid={0} window={1} tag={2} dir={3}" -f $process.Id, $size, $tag, $dir)

    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while (-not $process.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 2 }
    if (-not $process.HasExited) {
        Write-Output ("DROPINFO-HARNESS TIMEOUT after {0}s stopping only this PID" -f $TimeoutSeconds)
        Stop-Process -Id $process.Id -Force
        Start-Sleep -Seconds 2
    }
    $reportPath = Join-Path $dir ('report-' + $tag + '.log')
    if (Test-Path -LiteralPath $reportPath) {
        Get-Content -LiteralPath $reportPath | ForEach-Object { Write-Output ('REPORT ' + $_) }
    } else {
        Write-Output 'DROPINFO-HARNESS no report file'
    }
    Write-Output ("DROPINFO-HARNESS DIR " + $dir)
}

if ($AllTiers) {
    # 四档（位置都落在 6000x3840 的物理桌面内）：
    #   1920x1080 scale 1.0000（16:9，相机 = 全屏）
    #   1280x1440 scale 1.3333（R8 指定的"1440p 高窗口"档；8:9 非标准比例 ⇒ 游戏把**相机**信箱化到 960x540，
    #                          所以这一档量的是 Screen.height 驱动的 UI 缩放，世界层不缩放 —— 报告中如实写）
    #   2560x1440 scale 1.3333（标准 QHD，相机 = 全屏 ⇒ 世界层也真的按 1.3333 渲染）
    #   3840x2160 scale 2.0000（16:9，相机 = 全屏）
    Invoke-Tier '1920x1080' '0,60' $ListenPort '' ''
    Invoke-Tier '1280x1440' '1920,60' ($ListenPort + 1) '' ''
    Invoke-Tier '2560x1440' '0,1520' ($ListenPort + 2) '' ''
    Invoke-Tier '3840x2160' '0,0' ($ListenPort + 3) '' ''
    Write-Output 'DROPINFO-HARNESS ALL-TIERS DONE'
    return
}
Invoke-Tier $Window $Pos $ListenPort $OutDirectory $Tag
