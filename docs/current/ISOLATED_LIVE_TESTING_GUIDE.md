# 无感隔离启动真实《挺进地牢》测试指南（给 Agent 与开发者）

> **一句话定位**：在不改动游戏正式 `BepInEx\plugins\`、不碰用户真实 `Slot*.save` 存档、也不在用户当前桌面与任务栏弹窗抢焦点的前提下，在后台隐藏的 **Windows 私有桌面（Private Desktop）** 中启动真实的 `EtG.exe` 进行实机截图、UI 验证与局部机制测试。
>
> 实机长期授权与测试边界见 [实机长期授权](NATIVE_TEST_AUTHORIZATION.md)；标准多开全流程实机参见 [开发与发版工作流](WORKFLOW_PLAYBOOK.md) 第三节。

---

## 一、四条隔离红线（缺一不可）

1. **不动正式插件目录**：不在游戏根目录的 `BepInEx\plugins\` 覆盖或放入测试/开发 DLL（编译产物先输出到 `multiplayer_mod\build\`，测试只拷贝到 `$env:TEMP` 独占运行目录）。
2. **不动真实玩家存档**：通过预加载补丁将 `SaveManager.SavePath` / `OldSavePath` 重定向到 `$env:TEMP` 运行目录下的 `save\`；只可按需只读复制 `.options` 设置文件，**绝不读取、写入或修改 `Slot*.save`**。
3. **不打扰用户当前桌面与任务栏**：由仓库自带的 [ProbeBackgroundDesktop.cs](../../tests/ProbeBackgroundDesktop.cs) 创建隐藏私有桌面启动 `EtG.exe`（在 Windows 默认桌面与任务栏完全不可见，不会弹窗抢鼠标/键盘焦点）。
4. **只杀自己启动的进程并收尾清理**：若已有用户自己在玩的 `EtG.exe` 进程，禁止启动或强杀；跑完立即销毁临时私有桌面与自有进程，删除 `$env:TEMP` 下独占运行目录（仅保留拷出的截图或轻量结果）。

---

## 二、三层隔离分别靠什么实现？（各司其职）

| 隔离维度 | 实现组件 | 作用范围 | 说明 |
|---|---|---|---|
| **1. 插件与配置隔离** | `EtG.exe --doorstop-enable true --doorstop-target "$bep\core\BepInEx.Preloader.dll"` | 仅本次进程加载 `$env:TEMP\...\A\BepInEx\` | 完整绕开游戏目录下的正式 `BepInEx\plugins` 与个人 `.cfg` |
| **2. 存档目录隔离** | [ProbeSaveIsolationPatcher.cs](../../tests/ProbeSaveIsolationPatcher.cs) + `generation-probe-owned.txt` | 在 `SaveManager..cctor` 运行前用 Mono.Cecil 改写 `SavePath`/`OldSavePath` | 需要把运行目录上层绝对路径写进 `$runtime\generation-probe-owned.txt` 才能通过所有权校验 |
| **3. 隐藏私有桌面隔离** | [ProbeBackgroundDesktop.cs](../../tests/ProbeBackgroundDesktop.cs)（`CreateDesktop` + `CreateProcess(lpDesktop)` + Job Object `KILL_ON_JOB_CLOSE`） | 仅窗口展示层面：不出现在主桌面与任务栏 | **不是**文件系统或 Steam 沙盒；依赖 `$owner.Dispose()` 自动销毁桌面并杀死孤儿子进程 |

---

## 三、场景 A：轻量单开无感后台截图 / 局部 UI 与机制实测（完整可执行脚本骨架）

适合：**快速查看自绘 IMGUI/HUD 长相、局部菜单交互、人物/道具加载表现，或单个场景局部状态核对**。完整启动到自动退出通常只需 **20–40 秒**。

### 1. 环境准备规则（易踩坑必读）
- **编译器**：使用 `.NET 4.x` 编译器 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`，务必同时加 `/noconfig /nostdlib+ /langversion:5`，显式引用游戏 `EtG_Data\Managed\mscorlib.dll`（否则会报 `CS1703 mscorlib 重复引用` 冲突，且插件目标代码必须严格遵循 C# 5 语法）。
- **协程异常规则（CS1626）**：C# 5 不允许在包含 `catch` 的 `try` 块中出现 `yield return`，应把反射注入或初始化代码放进独立 `SetupState()` 普通方法内捕获异常。
- **截图规则**：隐藏私有桌面无法靠“截主桌面截图工具”截到，必须在游戏内探针中调用 `ScreenCapture.CaptureScreenshot(path)` 直接导出 Unity 渲染帧缓冲；因该方法异步落盘，需在协程里轮询等待 `File.Exists(path) && Length > 1024` 再继续。Windows 下该接口**不含系统硬件鼠标指针图层**。
- **Steam 原生桥（可选）**：若测试需要联网/Steam Sockets，一并拷贝 `etgm_native\` 到 `$bep\plugins\etgm_native\`；仅测试单机/UI 时可不拷（日志里会有一条 `bridge-load:ModuleMissing` 提示但不影响渲染）。
- **临时代码位置**：临时探针源码 `.cs` 与 `.dll` 只放在 `$env:TEMP\etgm-ui-preview-<guid>\` 内，**禁止放到 `multiplayer_mod` 工作树里**。

### 2. PowerShell 7 完整调用模板

```powershell
# pwsh -NoProfile -NonInteractive 下执行
$ErrorActionPreference = 'Stop'
$game     = 'c:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'
$mod      = Join-Path $game 'multiplayer_mod'
$managed  = Join-Path $game 'EtG_Data\Managed'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

# 安全守卫：绝不打扰用户已经在玩的 EtG 进程
if (Get-Process -Name 'EtG' -ErrorAction SilentlyContinue) {
    throw 'Detected existing EtG.exe process; aborting isolated run.'
}

# 1) 创建独占运行目录
$run     = Join-Path $env:TEMP ('etgm-bg-probe-' + [guid]::NewGuid().ToString('N'))
$runtime = Join-Path $run 'A'
$bep     = Join-Path $runtime 'BepInEx'
$null = New-Item -ItemType Directory -Path "$bep\plugins","$bep\patchers","$bep\config","$runtime\save"
Copy-Item -LiteralPath "$game\BepInEx\core" -Destination "$bep\core" -Recurse
Copy-Item -LiteralPath "$mod\build\EtgMultiplayerMod.dll" -Destination "$bep\plugins\EtgMultiplayerMod.dll"
[IO.File]::WriteAllText("$runtime\generation-probe-owned.txt", $run)

# 可选：只读复制 .options（语言/分辨率选项），绝不复制 Slot*.save
$realSaveRoot = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
if (Test-Path $realSaveRoot) {
    foreach ($opt in (Get-ChildItem -LiteralPath $realSaveRoot -Filter '*.options' -File -ErrorAction SilentlyContinue)) {
        Copy-Item -LiteralPath $opt.FullName -Destination "$runtime\save" -Force
    }
}

try {
    # 2) 编译存档隔离 Preloader 补丁
    & $compiler /nologo /noconfig /nostdlib+ /utf8output /langversion:5 /debug- /target:library `
        "/out:$bep\patchers\ProbeSaveIsolationPatcher.dll" `
        "/r:$managed\mscorlib.dll" "/r:$managed\System.dll" "/r:$managed\System.Core.dll" `
        "/r:$game\BepInEx\core\Mono.Cecil.dll" `
        (Join-Path $mod 'tests\ProbeSaveIsolationPatcher.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Compile ProbeSaveIsolationPatcher failed' }

    # 3) 编写并编译临时探针插件（放 $run 下）
    $probeCs = Join-Path $run 'LiveProbePlugin.cs'
    [IO.File]::WriteAllText($probeCs, @'
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using BepInEx;
using UnityEngine;

[BepInPlugin("etgm.bg.probe", "BgProbe", "1.0.0")]
[BepInDependency("com.local.etg.multiplayer", BepInDependency.DependencyFlags.HardDependency)]
public sealed class BgProbe : BaseUnityPlugin
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static bool started;

    private void Update()
    {
        if (started) return;
        if (!GameManager.HasInstance || GameManager.Instance == null) return;
        if (typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("Instance", Flags).GetValue(null) == null) return;
        started = true;
        StartCoroutine(Run());
    }

    private IEnumerator Run()
    {
        string outDir = Environment.GetEnvironmentVariable("ETGM_BG_PROBE_OUT");
        bool enteredFoyer = false;
        float deadline = Time.unscaledTime + 35f;
        while (Time.unscaledTime < deadline)
        {
            if (!enteredFoyer)
            {
                MainMenuFoyerController mm = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
                if (mm != null && !GameManager.Instance.IsLoadingLevel)
                {
                    MethodInfo ng = typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Flags);
                    if (ng != null) { try { ng.Invoke(mm, null); enteredFoyer = true; } catch { } }
                }
            }
            if (Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null
                && !GameManager.Instance.IsLoadingLevel && PickupObjectDatabase.Instance != null)
                break;
            yield return null;
        }
        try { Screen.SetResolution(1280, 720, false); } catch { }
        for (int i = 0; i < 15; i++) yield return null;

        // TODO: 在此处通过反射/Mod 入口触发要测试的界面或机制（避开在 try/catch 内写 yield return）
        for (int i = 0; i < 10; i++) yield return null;

        string pngPath = Path.Combine(outDir, "capture.png");
        ScreenCapture.CaptureScreenshot(pngPath);
        float shotDeadline = Time.unscaledTime + 8f;
        while (Time.unscaledTime < shotDeadline)
        {
            if (File.Exists(pngPath) && new FileInfo(pngPath).Length > 1024) break;
            yield return null;
        }
        for (int i = 0; i < 6; i++) yield return null;

        File.WriteAllText(Path.Combine(outDir, "done.txt"), "CAPTURE_DONE\n");
        Application.Quit();
        yield return new WaitForSeconds(0.5f);
        Environment.Exit(0);
    }
}
'@, [Text.UTF8Encoding]::new($false))

    & $compiler /nologo /noconfig /nostdlib+ /utf8output /langversion:5 /debug- /target:library `
        "/out:$bep\plugins\LiveProbePlugin.dll" `
        "/r:$managed\mscorlib.dll" "/r:$managed\System.dll" "/r:$managed\System.Core.dll" `
        "/r:$managed\Assembly-CSharp.dll" "/r:$managed\UnityEngine.dll" `
        "/r:$managed\UnityEngine.CoreModule.dll" "/r:$managed\UnityEngine.IMGUIModule.dll" `
        "/r:$managed\UnityEngine.ScreenCaptureModule.dll" `
        "/r:$game\BepInEx\core\BepInEx.dll" "/r:$mod\build\EtgMultiplayerMod.dll" `
        $probeCs
    if ($LASTEXITCODE -ne 0) { throw 'Compile LiveProbePlugin failed' }

    # 4) 在隐藏 Windows 私有桌面上启动 EtG.exe（任务栏完全不可见，关闭 Job 即自动清理）
    Add-Type -Path (Join-Path $mod 'tests\ProbeBackgroundDesktop.cs')
    $env:ETGM_BG_PROBE_OUT = $run
    $argStr = "--doorstop-enable true --doorstop-target `"$bep\core\BepInEx.Preloader.dll`" " +
              "-windowed -screen-width 1280 -screen-height 720 -screen-fullscreen 0 -logFile `"$runtime\player.log`""
    $owner = [ProbeBackgroundDesktop]::Start((Join-Path $game 'EtG.exe'), $argStr, $game)
    try {
        $waitUntil = [DateTime]::UtcNow.AddSeconds(90)
        while ([DateTime]::UtcNow -lt $waitUntil) {
            if ((Test-Path "$run\done.txt") -or $owner.Process.HasExited) { break }
            Start-Sleep -Milliseconds 400
        }
    } finally {
        $owner.Dispose() # 关闭私有桌面并通过 Job Object 终止本轮自有 EtG.exe
    }

    # 5) 把需要的截图/结果复制到输出或 Artifact 目录后再继续后续查看
    # Copy-Item "$run\capture.png" ...
} finally {
    Remove-Item Env:ETGM_BG_PROBE_OUT -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue }
}
```

---

## 四、场景 B：标准双开 / 多开联机自动化实机

当你需要测试**主机 + 客机双端同步、战斗压测、Boss 房、切层或重连**时，优先直接调用仓库现有双开框架 [run_real_play_probe.ps1](../../tests/run_real_play_probe.ps1)：

- 完整参数开关与 0 异常通过判据（如 `$env:ETGM_PROBE_COMPACT_WINDOW = '1'`、`$env:ETGM_PROBE_STARTUP_SECONDS = '60'`、`ALLOC-ATTR` / `FRAME-STATS` / `LogOutput.log` 核对）详见 [WORKFLOW_PLAYBOOK.md](WORKFLOW_PLAYBOOK.md) 第三节。
- **注意差异**：`run_real_play_probe.ps1` 默认在可见桌面上以网格排布两个窗口便于 `DesktopCapture`；若只需静默后台渲染截图或单端测 UI，优先采用上文**场景 A**（`ProbeBackgroundDesktop.cs` + `ScreenCapture.CaptureScreenshot`）。

---

## 五、直接复制给其他 Agent 的 Prompt 模板

### 模板 1：让别的 Agent 无感后台单开截图 / 测单个 UI
```text
请先阅读 multiplayer_mod/docs/current/ISOLATED_LIVE_TESTING_GUIDE.md 和 NATIVE_TEST_AUTHORIZATION.md。
严格按照指南的“场景 A（无感后台私有桌面）”在隐藏 Windows 私有桌面启动一次隔离的 1280x720 窗口化 EtG.exe 来测试/截图【写明目标界面或机制】：
1. 不修改正式 BepInEx\plugins\、不碰真实存档 Slot*.save、不改动仓库已提交源码；
2. 用 `--doorstop-target` 指向 $env:TEMP 独占运行目录，编译 `tests\ProbeSaveIsolationPatcher.cs` 隔离存档，并用 `tests\ProbeBackgroundDesktop.cs` 启动保证不出现在我的主桌面与任务栏；
3. 游戏内用 `ScreenCapture.CaptureScreenshot` 导出截图，结束后确认 0 残留 `EtG.exe` 并清理 `$env:TEMP` 临时运行目录，最后把截图展示给我。
```

### 模板 2：让别的 Agent 跑标准双开联机回归
```text
请先阅读 multiplayer_mod/AGENTS.md、docs/current/NATIVE_TEST_AUTHORIZATION.md 与 docs/current/WORKFLOW_PLAYBOOK.md 第三节。
调用 `tests/run_real_play_probe.ps1` 在隔离目录下运行双开实机验证【写明对应场景参数】，结束后核查 player.log 与 BepInEx/LogOutput.log 无异常且无残留 EtG.exe，不永久部署到正式插件目录，并清理临时拷贝。
```
