# EtgMultiplayerMod 测试指南

## 1. 测试实验室做什么

`etg-test-lab` 用来检查候选 DLL 的静态规则、双端运行行为和可复核的回归证据。

| 层级 | 入口 | 能回答的问题 |
|---|---|---|
| L0 静态审计 | `etg-audit/run_audit.ps1` | 用 Cecil 检查 IL，哪些规则已验证、失败或仍需调查？不启动游戏。 |
| L2 双端实跑 | `run_e2e_duo.ps1` | 隔离启动 host 和 client，原生游戏流程及联机行为是否符合预期？默认 headless。 |
| 离线判定 | `compare/compare_run.py` | 根据一次运行留下的证据判定 `PASS`、`FAIL` 或 `INVALID`，无需重新启动游戏。 |

当前双端入口支持 `foyer` 和 `kickable`。`drill`、`bullat`、`quarantine` 已有探针和离线判据，尚未接入双端自动编排。

### 三条红线

1. **无头兼容只改 `runner/DriverPlugin.cs`。** 必须以 `GraphicsDeviceType.Null` 为保护条件。不得为了让实验室通过而在产品的 `src/`、`tests/`、`tools/` 中加入绕过逻辑。
2. **不触碰 `.codex/` 或 Steam 存档。** 使用实验室隔离的配置和存档，不拿真实玩家数据做测试。
3. **双端任务串行运行，结束后核验 `RESIDUAL_ETG=0`。** 启动器检测到任何已有的 `EtG.exe` 都会拒绝启动。等待已有游戏正常退出，不绕过保护，不批量结束无关进程。

## 2. 30 秒上手

以下命令可在 Windows PowerShell 中逐段执行。30 秒指开始操作所需的时间，不是双端实跑耗时。

```powershell
Set-Location -LiteralPath 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon\multiplayer_mod\etg-test-lab' -ErrorAction Stop
```

**① L0：检查默认候选 DLL。**

```powershell
.\etg-audit\run_audit.ps1
```

只检查指定规则时，逗号列表用引号包起来：

```powershell
.\etg-audit\run_audit.ps1 -Rules 'quarantine,deregister,animator'
```

**② 离线自测：确认比对器能识别故障。**

```powershell
python .\compare\test_compare_self.py
```

**③ L2：先跑大厅，再跑踢桶。** 每次结束后确认 `RESIDUAL_ETG=0`，再启动下一次。

```powershell
.\run_e2e_duo.ps1 -Scenario foyer -Mode headless
```

```powershell
.\run_e2e_duo.ps1 -Scenario kickable -Mode headless
```

**④ 离线复核历史运行。** 以下示例要求对应目录仍在本机。`--out -` 将结果输出到终端，保留原有 `result.json`。

```powershell
python .\compare\compare_run.py --run-dir .\runs\20261215_114000_foyer --scenario foyer --out -
$LASTEXITCODE
```

```powershell
python .\compare\compare_run.py --run-dir .\runs\20261215_113821_kickable --scenario kickable --out -
$LASTEXITCODE
```

## 3. 目录与职责

```text
etg-test-lab/
├── run_e2e_duo.ps1             双端主入口：编译、隔离、启动、比对、清理
├── etg-audit/
│   ├── run_audit.ps1          L0 静态审计入口
│   └── bin/audit.json         默认审计输出
├── runner/
│   ├── DriverPlugin.cs        场景编排、运行里程碑、无头兼容
│   ├── Invoke-Duo.ps1         旧入口，已过时
│   └── README.md              旧说明，已过时
├── probes/
│   └── RuntimeDiffProbe.cs    双端运行时事件采集
├── compare/
│   ├── compare_run.py         单次运行的离线判定
│   └── test_compare_self.py   比对器自测及故障注入
├── runs/
│   └── <时间戳>_<场景>/
│       ├── run.json           本次运行信息
│       ├── result.json        比对结果（执行比对后）
│       └── …                  host/client 日志及各端 *.events.ndjson
├── TESTING_GUIDE.md           本指南
└── ISSUES.md                  已知问题、缓解措施及验收标准
```

双端运行以**实验室根目录的 `run_e2e_duo.ps1`** 为准，不按旧版 `runner/README.md` 启动。

## 4. 命令行参考

下文中，`<modRoot>` 指 `multiplayer_mod`，`<labRoot>` 指其下的 `etg-test-lab`。

### 4.1 L0：`etg-audit/run_audit.ps1`

使用本地 Cecil 和 .NET Framework `csc`，不启动游戏。

| 参数 | 默认值 | 说明 |
|---|---|---|
| `-ModDll` | `<modRoot>\build\EtgMultiplayerMod.dll` | 待审计 DLL |
| `-NativeDir` | 原版游戏的 `EtG_Data\Managed` | 原生程序集目录 |
| `-Rules` | `all` | 全部规则，或逗号分隔的规则名 |
| `-OutJson` | `<labRoot>\etg-audit\bin\audit.json` | 审计结果路径 |

可选规则：`harmony`、`quarantine`、`deregister`、`loopaudio`、`animator`、`boxing`。

按四类状态分别复核：`VERIFIED` 已验证，`LEAD` 待核实线索，`FAIL` 规则失败，`UNKNOWN` 暂无结论。`FAIL 0` 不代表其余条目全部通过。

### 4.2 L2：`run_e2e_duo.ps1`

| 参数 | 默认值 | 说明 |
|---|---|---|
| `-Scenario` | `kickable` | `foyer` 或 `kickable` |
| `-Mode` | `headless` | `headless` 或 `desktop` |
| `-CandidateDll` | `<modRoot>\build\EtgMultiplayerMod.dll` | 双端加载的候选 DLL |
| `-Seed` | `892748981` | 整数种子 |
| `-TimeoutSec` | `150` | 超时秒数，整数 |
| `-OutDir` | `<labRoot>\runs\<yyyyMMdd_HHmmss>_<Scenario>` | 本次运行输出目录 |
| `-SkipCompare` | 不启用 | 开关；跳过自动比对，之后须单独判定 |

启动器使用 .NET Framework C# 5 编译器，将 Driver 和 Probe 即时编译到 `%TEMP%\etg-test-lab-<guid>\bin`。host 和 client 分别使用隔离的 BepInEx、配置和存档。结束时启动器清理本次启动的进程，并检查残留。

**无头兼容边界：** 仅当图形设备为 `GraphicsDeviceType.Null` 且分辨率列表为空时，Driver 对 `LoadResolutionFromOptions`、`BraveOptionsMenuItem.UpdateInfoControl` 加保护，并让 `GameOptions.GetRecommendedResolution` 回退到 `1280×720 @ 60 Hz`。仅在无头环境且 `SteamManager` 未初始化时，首选语言回退到 `ENGLISH`。不得把这些处理扩展到正常桌面路径。

### 4.3 离线比对与自测

使用 Python 3 标准库。

```text
python .\compare\compare_run.py --run-dir <dir> [--scenario auto|foyer|kickable|quarantine|drill|bullat] [--out result.json|-]
python .\compare\test_compare_self.py
```

- `--run-dir`：一次运行的目录，包含双端证据。
- `--scenario`：自动识别或明确选择判据。离线支持的场景多于当前双端入口。
- `--out`：指定结果文件，或用 `-` 输出到终端。

| `compare_run.py` 退出码 | 判定 | 如何处理 |
|---:|---|---|
| `0` | `PASS` | 已采集证据满足对应判据。 |
| `1` | `FAIL` | 证据显示违反判据，定位具体事件和角色。 |
| `2` | `INVALID` | 缺少必要证据，先修复采集或补跑，不能当作通过。 |

此表只适用于 `compare_run.py`。不要将其退出码含义套用到 L0 或 L2 启动脚本。

## 5. 一次改动前后怎么测

### 改动前：保存基线

1. 确认审计和实跑使用同一份候选 DLL。若不用默认构建，分别指定 `-ModDll` 和 `-CandidateDll`。
2. 跑 L0，用 `-OutJson` 单独保存改动前的报告，避免下一次审计覆盖它。
3. 跑比对器自测，再串行跑 `foyer` 和 `kickable`。记录 DLL 版本、场景、模式、种子、运行目录及残留数。
4. 保留 `run.json`、`result.json`、双端事件流和日志，不只记录一行 `PASS`。

### 改动后：按相同条件复跑

使用相同场景、模式和种子，换成新 DLL，使用新的输出目录。对比 L0 条目变化，再逐次离线判定前后两次运行。`compare_run.py` 每次读一个运行目录，不会自动对两个版本做差异分析。

按以下顺序复核：

1. **`run.json`**：确认检查的是正确运行，核对场景和运行参数。
2. **`result.json`**：先看判定，再定位失败或缺证据的项目。使用了 `-SkipCompare` 时先手动比对。
3. **各端 `*.events.ndjson`**：按角色、对象和事件顺序对照，找出最早出现分歧的位置。
4. **host/client 日志**：回看对应阶段的加载、异常和探针告警，并核验双端退出情况及 `RESIDUAL_ETG=0`。

示例：从历史踢桶运行筛出关键事件。检查新运行时替换 `$run`。

```powershell
$run = '.\runs\20261215_113821_kickable'
Get-Content -Raw (Join-Path $run 'run.json')
Get-Content -Raw (Join-Path $run 'result.json')
Get-ChildItem -LiteralPath $run -Recurse -Filter '*.events.ndjson' |
    Select-String -Pattern 'driver_milestone|deregister_call|kickable_snapshot|unity_error|bepinex_error|probe_hook_warn'
```

### 探针速查

Probe 使用 `ETG_LAB_ROLE`、`ETG_LAB_OUT_DIR`、`ETG_LAB_EVENTS_FILE` 确定角色、输出目录和事件文件。

| 事件 | 重点检查 |
|---|---|
| `driver_milestone` | 双端分别推进到了哪个阶段。 |
| `unity_error`、`bepinex_error` | Unity 或 BepInEx 报错发生在哪一端、哪个阶段。 |
| `probe_hook_warn` | 探针挂接是否异常，相关判据是否因此缺少证据。 |
| `deregister_call` | 注销对象及调用前的注册状态，尤其是 `wasRegistered`。 |
| `kickable_snapshot` | 安全检查动画状态，并以位移平方 `sqrMagnitude > 0.0025f` 补充识别滚动。 |
| `quarantine_event` | `AIActor.OnPlayerEntered` 的触发及隔离行为。 |
| `audio_event` | Wwise 循环音频的 `PostEvent` 与 `StopPlayingID`。 |
| `animator_sample` | Bullat 的运行时动画采样。 |

## 6. 历史基线

以下数字来自已有记录，**本次编写指南时未重新运行**。它们不能证明当前候选 DLL 或新增场景已通过。

| 双端运行目录 | 判定 | 耗时 | 启动脚本退出码 | host / client 退出码 | 残留 |
|---|---|---:|---:|---|---:|
| `runs/20261215_114000_foyer` | PASS | 60.52 s | 0 | 0 / 0 | 0 |
| `runs/20261215_113821_kickable` | PASS | 84.78 s | 0 | 0 / 0 | 0 |

历史 `kickable` 的关键证据：

- 双端均完成原生 `CASTLEGEON` 的 `EndLoad`，`GENAUTH` 为 `30/30`。
- 原生桶 ID 为 `859399114`；客户端对应的 `deregister_call` 显示 `wasRegistered:true`。
- 客户端连续 8 次采样满足 `rollingCount >= 1`，错误数为 0。

桶 ID 用于定位这次记录，不应硬编码为所有运行的验收条件。

历史 L0 审计退出码为 `0`，耗时 `780 ms`：`VERIFIED 601`、`LEAD 646`、`FAIL 0`、`UNKNOWN 930`。其中 `quarantine`、`deregister`、`animator` 各有 1 条 `VERIFIED`。

历史比对器自测记录为 7 项测试、18 个故障注入用例，耗时 `1.08 s`。离线自测不替代双端实跑。

## 7. 如何扩展场景

接入新场景时，逐一检查以下四个文件。已有探针和判据应优先复用，补齐缺失的编排与证据。

| 文件 | 工作 |
|---|---|
| `run_e2e_duo.ps1` | 扩展 `-Scenario` 可选值，将场景传给双端，保留隔离、超时和清理。 |
| `runner/DriverPlugin.cs` | 编排原生场景触发、双端同步、观察窗口和结束条件，记录里程碑。 |
| `probes/RuntimeDiffProbe.cs` | 确认能采集区分成功、失败与未触发所需的双端事件。 |
| `compare/compare_run.py` | 接入或复核场景判据，明确何时返回 `PASS`、`FAIL`、`INVALID`。 |

另在 `compare/test_compare_self.py` 补齐离线对照：正常样本应 `PASS`，故障注入应 `FAIL`，移除必要证据应 `INVALID`。

### 三个待接入场景的验收建议

以下是建议的验收设计，不是已有实跑结论。

| 场景 | 正常样本要证明什么 | 反例与缺证据检查 |
|---|---|---|
| `drill` | 在完整观察窗口内，循环音频启动与停止能按同一播放 ID 配对。 | 完整窗口内漏停或停止 ID 错配应失败；窗口不完整不能判通过。 |
| `bullat` | 从真实运行时取得实际与参考动画的片段、帧采样，按对应阶段核对。 | 注入错误片段或帧偏差应失败；缺少实际或参考采样应判无效。 |
| `quarantine` | host 对照证明原生路径确实触发；client 有明确的抑制证据，且未出现禁止的副作用。 | 注入禁止的副作用应失败；仅因客户端没有事件，不能推断隔离成功。 |

接入完成后，每个场景都应能从根目录入口独立运行，保留双端日志、事件和判定结果，并核验 `RESIDUAL_ETG=0`。没有真实双端证据前，不计入已通过场景。

## 8. FAQ

**为什么启动器拒绝运行？**  
先检查是否已有 `EtG.exe`。已有游戏或另一组实验室任务运行时，等待它正常退出。不要绕过进程保护。见 [ISSUES.md](./ISSUES.md) 的 ISS-007。

**为什么双端都退出了，仍不能报 PASS？**  
进程退出不代表场景证据完整。检查 `result.json`、双端里程碑及 `probe_hook_warn`。缺少必要证据时按 `INVALID` 处理。

**客户端动画停了，为什么桶仍可能在滚动？**  
客户端回放可能停止 `spriteAnimator`。检查 `kickable_snapshot` 的安全动画采样和位移证据，避免无保护地调用原生滚动判定。见 ISS-003。

**出现 `Deregistering an unregistered interactable. Talk to Brent.` 可以忽略吗？**  
不能只凭告警文本放行。按对象 ID 对照 `deregister_call` 和注册状态；历史桶的证据不适用于其他对象。见 ISS-004。

**为什么比对器接受 `drill`，双端脚本却不接受？**  
离线判据和自动场景编排是两部分。当前双端入口只支持 `foyer`、`kickable`。见 ISS-001。

**Headless 通过能证明画面和声音正常吗？**  
不能。画面、Shader、UI 显示和 Wwise 实际听感需要桌面模式及人工验收。例如：

```powershell
.\run_e2e_duo.ps1 -Scenario kickable -Mode desktop
```

将人工检查结果与自动判定分开记录。更多已知限制、缓解措施及验收标准见 [ISSUES.md](./ISSUES.md)。