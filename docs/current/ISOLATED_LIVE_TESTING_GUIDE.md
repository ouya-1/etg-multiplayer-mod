# 无感隔离启动真实《挺进地牢》测试指南（给 Agent 与开发者）

> **一句话定位**：在不改动游戏正式 `BepInEx\plugins\`、不碰用户真实 `Slot*.save` 存档、也不在用户当前桌面与任务栏弹窗抢焦点的前提下，在后台隐藏的 **Windows 私有桌面（Private Desktop）** 中启动真实的 `EtG.exe` 进行实机截图、UI 验证与局部机制测试。
>
> 实机长期授权与测试边界见 [实机长期授权](NATIVE_TEST_AUTHORIZATION.md)；标准多开全流程实机参见 [开发与发版工作流](WORKFLOW_PLAYBOOK.md) 第三节。

---

## 一、四条隔离红线（缺一不可）

1. **不动正式插件目录**：不在游戏根目录的 `BepInEx\plugins\` 覆盖或放入测试/开发 DLL（编译产物先输出到 `multiplayer_mod\build\`，测试只拷贝到 `$env:TEMP` 独占运行目录）。
2. **不动真实玩家存档**：通过预加载补丁将 `SaveManager.SavePath` / `OldSavePath` 重定向到 `$env:TEMP` 运行目录下的 `save\`；只可按需只读复制 `.options` 设置文件，**绝不读取、写入或修改 `Slot*.save`**。
3. **不打扰用户当前桌面与任务栏**：由仓库自带的 [ProbeBackgroundDesktop.cs](../../etg-test-lab/probes/ProbeBackgroundDesktop.cs) 创建隐藏私有桌面启动 `EtG.exe`（在 Windows 默认桌面与任务栏完全不可见，不会弹窗抢鼠标/键盘焦点）。
4. **只杀自己启动的进程并收尾清理**：若已有用户自己在玩的 `EtG.exe` 进程，禁止启动或强杀；跑完立即销毁临时私有桌面与自有进程，删除 `$env:TEMP` 下独占运行目录（仅保留拷出的截图或轻量结果）。

---

## 二、三层隔离分别靠什么实现？（各司其职）

| 隔离维度 | 实现组件 | 作用范围 | 说明 |
|---|---|---|---|
| **1. 插件与配置隔离** | `EtG.exe --doorstop-enable true --doorstop-target "$bep\core\BepInEx.Preloader.dll"` | 仅本次进程加载 `$env:TEMP\...\A\BepInEx\` | 完整绕开游戏目录下的正式 `BepInEx\plugins` 与个人 `.cfg` |
| **2. 存档目录隔离** | [ProbeSaveIsolationPatcher.cs](../../etg-test-lab/probes/ProbeSaveIsolationPatcher.cs) + `generation-probe-owned.txt` | 在 `SaveManager..cctor` 运行前用 Mono.Cecil 改写 `SavePath`/`OldSavePath` | 需要把运行目录上层绝对路径写进 `$runtime\generation-probe-owned.txt` 才能通过所有权校验 |
| **3. 隐藏私有桌面隔离** | [ProbeBackgroundDesktop.cs](../../etg-test-lab/probes/ProbeBackgroundDesktop.cs)（`CreateDesktop` + `CreateProcess(lpDesktop)` + Job Object `KILL_ON_JOB_CLOSE`） | 仅窗口展示层面：不出现在主桌面与任务栏 | **不是**文件系统或 Steam 沙盒；依赖 `$owner.Dispose()` 自动销毁桌面并杀死孤儿子进程 |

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
        (Join-Path $mod 'etg-test-lab\probes\ProbeSaveIsolationPatcher.cs')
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
    Add-Type -Path (Join-Path $mod 'etg-test-lab\probes\ProbeBackgroundDesktop.cs')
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

当你需要测试**主机 + 客机双端同步、战斗压测、Boss 房、切层或重连**时，优先直接调用仓库现有双开框架 [run_real_play_probe.ps1](../../etg-test-lab/probes/run_real_play_probe.ps1)：

- 完整参数开关与 0 异常通过判据（如 `$env:ETGM_PROBE_COMPACT_WINDOW = '1'`、`$env:ETGM_PROBE_STARTUP_SECONDS = '60'`、`ALLOC-ATTR` / `FRAME-STATS` / `LogOutput.log` 核对）详见 [WORKFLOW_PLAYBOOK.md](WORKFLOW_PLAYBOOK.md) 第三节。
- **注意差异**：`run_real_play_probe.ps1` 默认在可见桌面上以网格排布两个窗口便于 `DesktopCapture`；若只需静默后台渲染截图或单端测 UI，优先采用上文**场景 A**（`ProbeBackgroundDesktop.cs` + `ScreenCapture.CaptureScreenshot`）。

---

## 四点五、场景 C：无头后台双端隔离实机战斗回归（适用 `SessionId=0` 服务会话 / 无 DX11 环境）

### 适用边界与为什么需要它
- 当自动化工具或 MCP 守护进程运行在 Windows 后台服务会话（**`SessionId=0`**）而非用户交互桌面（**`SessionId=1` / `console`**）时，虚拟显示设备（`WinDisc` `1024x768`）无法切换 DX11 分辨率，`-force-glcore` 也会在 `UnityPlayer.dll` 崩溃，且 `ProbeWindowLayout.ps1` 会因屏幕太小拒绝并排 `960x540` 窗口。
- 在这种环境下，**无法验证 DX11 渲染与 `ScreenCapture` 截图**（需要画面/截图时必须在用户桌面 `SessionId=1` 跑场景 A 或场景 B），但**可以完整运行真实双端实机逻辑回归**：包括真实 Unity/Mono 进程、BepInEx 5.4、全部 Harmony Hook 挂载、真实本机 UDP 握手、大厅选人、联机入口门 `StartSession()`、第一层 `CASTLEGEON` 切层、远端复制体生成、同房实机刷怪与开火战斗、`ALLOC-ATTR`/`FRAME-STATS` 与 `BepInEx/LogOutput.log` 零异常核验。

### 关键启动参数与流程要点（已实测跑通）
1. **严格隔离（与场景 A 相同）**：
   - 在 `$env:TEMP\etgm-dual-combat-<id>\` 下分别为 Host A 与 Client B 搭建独立 `BepInEx/{core,plugins,patchers,config}` 与 `saves/` 目录；
   - 两端均加载现编的 `ProbeSaveIsolationPatcher.dll`（`-etgm-probe-save-dir`）与 `build\EtgMultiplayerMod.dll` + 临时编译的探针插件；
   - 通过 `etg-test-lab\probes\ProbeBackgroundDesktop.cs`（`[ProbeBackgroundDesktop]::Start($exe, $argStr, $gameDir)`）在隐藏私有桌面启动，结束后统一 `Dispose()` 并核验 `RESIDUAL_ETG=0`、删除临时目录。
2. **无头参数与本机 UDP 自动组队参数**：
   - 两端均传 `-batchmode -nographics --doorstop-enable true --doorstop-target "<roleBepDir>\core\BepInEx.Preloader.dll"`；
   - **Host A 必须传**：`-etgm-listen 27789 -etgm-autohost`（缺少 `-etgm-autohost` 不会自动开房，`lobbyFoyerMask` 会一直为 `0`）；
   - **Client B 必须传**：`-etgm-listen 27790 -etgm-connect 127.0.0.1:27789`（先起 Host A，间隔 ~1.5s 再起 Client B）。
3. **大厅选人 → 正式联机入口门开局 → 第一层同房战斗**：
   - 两端等 `MainMenuFoyerController.Initialized` 后调用 `NewGameInternal()`，再调用 `Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, selected))`（如 A 选 `PlayerRogue`、B 选 `PlayerMarine`）；
   - 等待双端 `lobbyFoyerMask == 3 && lobbyMembers == 3`；
   - Host A 调用 `GameManager.Instance.InitializeForRunWithSeed(892748981)`，随后**双端**读取 Mod 字段 `foyerPartyDoor` 并 `WarpToPoint(door.specRigidbody.UnitCenter + Vector2.down * 1.5f + offset, false, true)` 走正式联机开局门触发 `StartSession()`（**切勿**只由主机直调 `LoadNextLevel()`，否则会绕过联机开局广播导致客机留在大厅）；
   - **判断第一层加载完成的正确条件**：`!GameManager.Instance.IsFoyer && !GameManager.Instance.IsLoadingLevel && GameManager.Instance.Dungeon != null && GameManager.Instance.Dungeon.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.CASTLEGEON`（注意：`tt_castle` 是附加加载场景，`SceneManager.GetActiveScene().name` 会保持 `LoadingDungeon`，不能按场景名等于 `tt_castle` 判断）；
   - 验证 `sessionStarted == true` 且双端 `remotePlayers` 已生成远端玩家复制体；
   - 按房间名排序确定性选取同一个 `RoomCategory.NORMAL`（非 Entrance）战斗房，Host A 先入房 ~0.4s 触发封门刷怪，Client B 紧跟入房，持续 12 秒（~720 帧）循环 `gun.HandleAimRotation(...)` + `gun.CeaseAttack(false, null)` + `gun.Attack()` 真实开火（血量低于 2 时补回 3 防止中途暴毙中断压测）。
4. **验收判据**：
   - 双端均通过 `dual-foyer-roster-synced`、`dual-floor1-loaded`（`CASTLEGEON` + `sessionStarted=True`）、`floor1-remote-replica-spawned`、`entered-floor1-combat-room`，双端真实开火 `shots >= 3`（实测 32 发/12 秒），主机房内存在真实敌人与敌方弹幕（注：客机侧敌人与弹幕由 Mod 复制体接管，不走原生 `RoomHandler.GetActiveEnemies`）；
   - 双端 `BepInEx/LogOutput.log` 扫描 Mod 错误/异常 `hits=0`，`ALLOC-ATTR` / `FRAME-STATS` 输出正常，且退出后 `RESIDUAL_ETG=0`、临时目录清空。

---

## 五、直接复制给其他 Agent 的 Prompt 模板

### 模板 1：让别的 Agent 无感后台单开截图 / 测单个 UI
```text
请先阅读 multiplayer_mod/docs/current/ISOLATED_LIVE_TESTING_GUIDE.md 和 NATIVE_TEST_AUTHORIZATION.md。
严格按照指南的“场景 A（无感后台私有桌面）”在隐藏 Windows 私有桌面启动一次隔离的 1280x720 窗口化 EtG.exe 来测试/截图【写明目标界面或机制】：
1. 不修改正式 BepInEx\plugins\、不碰真实存档 Slot*.save、不改动仓库已提交源码；
2. 用 `--doorstop-target` 指向 $env:TEMP 独占运行目录，编译 `etg-test-lab\probes\ProbeSaveIsolationPatcher.cs` 隔离存档，并用 `etg-test-lab\probes\ProbeBackgroundDesktop.cs` 启动保证不出现在我的主桌面与任务栏；
3. 游戏内用 `ScreenCapture.CaptureScreenshot` 导出截图，结束后确认 0 残留 `EtG.exe` 并清理 `$env:TEMP` 临时运行目录，最后把截图展示给我。
```

### 模板 2：让别的 Agent 跑标准双开联机回归
```text
请先阅读 multiplayer_mod/AGENTS.md、docs/current/NATIVE_TEST_AUTHORIZATION.md 与 docs/current/WORKFLOW_PLAYBOOK.md 第三节。
调用 `etg-test-lab/probes/run_real_play_probe.ps1` 在隔离目录下运行双开实机验证【写明对应场景参数】，结束后核查 player.log 与 BepInEx/LogOutput.log 无异常且无残留 EtG.exe，不永久部署到正式插件目录，并清理临时拷贝。
```

### 模板 3：让跑在 `SessionId=0`（无显卡/MCP 后台）的 Agent 跑无头双端第一层实机战斗回归
```text
请先阅读 multiplayer_mod/docs/current/ISOLATED_LIVE_TESTING_GUIDE.md（重点看场景 C）与 NATIVE_TEST_AUTHORIZATION.md。
使用 `-batchmode -nographics` + `etg-test-lab\probes\ProbeBackgroundDesktop.cs` + `etg-test-lab\probes\ProbeSaveIsolationPatcher.cs` 在 `$env:TEMP` 隔离目录启动 Host A（`-etgm-listen 27789 -etgm-autohost`）与 Client B（`-etgm-listen 27790 -etgm-connect 127.0.0.1:27789`）：
1. 完成大厅选人、双端 `lobbyFoyerMask==3 && lobbyMembers==3` 同步，并通过 `foyerPartyDoor` 正式触发 `StartSession()` 一起切入第一层 `CASTLEGEON`；
2. 核验双端 `sessionStarted=True`、远端复制体生成、进入同一第一层战斗房并持续 12 秒真实开火交战；
3. 扫描双端 `BepInEx/LogOutput.log` 确认 0 条 Mod 异常并汇报 `ALLOC-ATTR` / `FRAME-STATS`，结束后保证 `RESIDUAL_ETG=0` 且清理 `$env:TEMP` 临时目录，不碰正式插件与正式存档。
```
