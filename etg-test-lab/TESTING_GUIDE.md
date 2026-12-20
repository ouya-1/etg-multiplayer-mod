# EtgMultiplayerMod 测试指南

## 1. 测试实验室做什么

`etg-test-lab/` 是唯一正式测试根目录。唯一正式离线入口是 `etg-test-lab/run_offline.ps1 -Suite Core|Affected|Full`；从仓库根运行：

```powershell
pwsh -NoProfile -File ./etg-test-lab/run_offline.ps1 -Suite Core
pwsh -NoProfile -File ./etg-test-lab/run_offline.ps1 -Suite Affected -ChangedPaths src/Networking/EtgMultiplayerSteamLobby.cs
pwsh -NoProfile -File ./etg-test-lab/run_offline.ps1 -Suite Full
```

`Core` 查公共契约；`Affected` 按变更选择领域，共享或无法归类的路径扩大覆盖，显式 `-Domain` 不再同时扫描工作树；`Full` 查全部有效的已准入纯离线契约与领域用例。纯迁移过程检查允许直接退役，只保留具有独立长期回归价值的测试；不设最低保留比例，不要求所有历史测试重新通过。退役、合并、修复、真实失败和阻塞分开记录，退役不能统计为测试通过。三者均不启动游戏或部署。迁移未验收前，不把候选中移除旧目录当作退役完成。

仅执行入口明确列出的核心契约和 `support/offline_manifest.json` 中经审查的离线用例。登记领域用例前核对直接及间接执行路径、默认参数和独占输出，排除实机、部署或需要特殊授权的入口。登记路径必须在相应领域下，记录能力及用途，不绑定文件内容哈希。未审查的候选报 `BLOCKED`，缺失必测项报 `MISSING`，二者均非通过。合并或退役时同步调整调用方和套件；不按工单新增脚本。

下表列的是静态诊断、实机验证与既有运行证据复核，不能替代离线套件；启动实机必须另有明确授权。

| 层级 | 入口 | 能回答的问题 |
|---|---|---|
| L0 静态审计 | `etg-audit/run_audit.ps1` | 用 Cecil 检查 IL，哪些规则已验证、失败或仍需调查？不启动游戏。 |
| L2 双端实跑 | `run_e2e_duo.ps1` | 隔离启动 host 和 client，原生游戏流程及联机行为是否符合预期？默认 headless。 |
| 离线判定 | `compare/compare_run.py` | 根据一次运行留下的证据判定 `PASS`、`FAIL` 或 `INVALID`，无需重新启动游戏。 |

第 6 节列出 v0.406.0 五个场景的留存 PASS 及早先未通过的记录。范围限于对应驱动路径和当时判据，不是最新代码的复跑。

### 三条红线

1. **无头兼容只改 `runner/DriverPlugin.cs`。** 必须以 `GraphicsDeviceType.Null` 为保护条件。不得为了让实验室通过而在 `src/`、`tools/` 或测试套件中加入绕过逻辑。
2. **不触碰 `.codex/` 或 Steam 存档。** 使用实验室隔离的配置和存档，不拿真实玩家数据做测试。
3. **双端任务串行运行，结束后核验 `RESIDUAL_ETG=0`。** 启动器检测到任何已有的 `EtG.exe` 都会拒绝启动。等待已有游戏正常退出，不绕过保护，不批量结束无关进程。

## 2. 30 秒上手

使用 PowerShell 7（`pwsh -NoProfile`），不要用 Windows PowerShell 5.1。以下命令在同一会话逐段执行。30 秒指开始操作所需的时间，不是双端实跑耗时。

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

**② 专项诊断：检查审计基线和比对器，不启动游戏，不代替离线套件。**

```powershell
pwsh -NoProfile -File .\etg-audit\test_audit_baseline.ps1
```

默认使用仓库 `build\EtgMultiplayerMod.dll`、实验室 `etg-audit\bin\Mono.Cecil.dll` 和游戏 `EtG_Data\Managed`。可用 `-NativeDir` 指定含 `Assembly-CSharp.dll` 的目录。脚本在 PS7 内存编译 C# 5，核对候选哈希、同输入零差异（0）、重排且缺少 VERIFIED（1）、ID 或计数不一致、退出码类型错误、保存冲突、缺 DLL 或坏 JSON（3）。保存冲突还检查原基线不变及错误报告。退出时清理临时目录；首次扫描仍有 UNKNOWN 时 `save=2` 不是自测失败。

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
python .\compare\compare_run.py --run-dir .\runs\20261215_122322_foyer --scenario foyer --out -
$LASTEXITCODE
```

```powershell
python .\compare\compare_run.py --run-dir .\runs\20261215_124825_kickable --scenario kickable --out -
$LASTEXITCODE
```

## 3. 目录与职责

按仓库相对路径引用探针与固定输入，例如 `etg-test-lab/probes/RuntimeDiffProbe.cs`、`etg-test-lab/fixtures/pose-availability/`；不要回指已退役目录。

```text
etg-test-lab/
├── run_offline.ps1             唯一正式离线套件入口
├── contracts/                 公共构建、Harmony 和协议契约
├── offline/                   Networking、Session、World、Gameplay、Presentation、Diagnostics
├── fixtures/                  固定输入、样本及模板
├── support/                   共享辅助代码（不是测试入口）
├── run_e2e_duo.ps1             双端主入口：编译、隔离、启动、比对、清理
├── etg-audit/
│   ├── run_audit.ps1          L0 静态审计入口
│   ├── test_audit_baseline.ps1 离线基线自测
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
│       ├── .lab-claim         认领记录，非存活标记；旧运行可能没有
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
| `-SaveBaseline` | 不启用 | 保存本次审计为新基线文件，不覆盖旧证据 |
| `-Baseline` | 不启用 | 与规则、版本及格式相容的基线逐项比较 |

```powershell
.\etg-audit\run_audit.ps1 -SaveBaseline .\etg-audit\bin\before.json
# 换候选 DLL 后，按同一套规则复查
.\etg-audit\run_audit.ps1 -Baseline .\etg-audit\bin\before.json
$LASTEXITCODE
```

L0 普通扫描：0 无 FAIL 或 UNKNOWN，1 有 FAIL，2 仍有 UNKNOWN，3 扫描或输入错误。比基线：0 未检出回归，1 检出回归，3 输入或扫描错误。相对未退化不等于全量通过。

比对按 `findingId` 及出现次数匹配，不按列表顺序或分类总数。新增 FAIL/ERROR 或丢失 VERIFIED 属于回归；新增 UNKNOWN/LEAD 单列，不自动升级为回归。`diff.samples` 至多展示 50 条，查看完整变化时保留前后两份报告。

可选规则：`harmony`、`quarantine`、`deregister`、`loopaudio`、`animator`、`boxing`。

按四类状态分别复核：`VERIFIED` 已验证，`LEAD` 待核实线索，`FAIL` 规则失败，`UNKNOWN` 暂无结论。`FAIL 0` 不代表其余条目全部通过。

### 4.2 L2：`run_e2e_duo.ps1`

| 参数 | 默认值 | 说明 |
|---|---|---|
| `-Scenario` | `kickable` | `foyer`、`kickable`、`quarantine`、`drill`、`bullat` |
| `-Mode` | `headless` | `headless` 或 `desktop` |
| `-CandidateDll` | `<modRoot>\build\EtgMultiplayerMod.dll` | 双端加载的候选 DLL |
| `-Seed` | `892748981` | 整数种子 |
| `-TimeoutSec` | `150` | 超时秒数，整数 |
| `-OutDir` | `<labRoot>\runs\<yyyyMMdd_HHmmss>_<Scenario>` | 本次运行输出目录 |
| `-SkipCompare` | 不启用 | 开关；跳过自动比对，之后须单独判定 |

启动器使用 .NET Framework C# 5 编译器，将 Driver 和 Probe 即时编译到 `%TEMP%\etg-test-lab-<guid>\bin`。host 和 client 分别使用隔离的 BepInEx、配置和存档。结束时启动器清理本次启动的进程，并检查残留。

双开探针仅编译 `probes/` 下的 `RuntimeDiffProbe.cs`、`CheeseGoopProbe.cs`、`ChestVolleyProbe.cs`、`PerfOutlineProbe.cs`，不混入独立离线探针。新增双开分部需同步更新编译输入。迁移后核对实际调用点与参数位置：仍能反射到旧方法不代表业务会经过它。`desktop` 不套用 `headless` 的日志豁免；双端退出 0 或 `scenario_done` 不代替比较器或专项报告。

同一 TEMP 使用 `etg-test-lab.lock`，独占句柄内记录 PID；拒绝并发，无持有者的旧文件可重新独占，finally 释放。运行时仅用临时 GUID 目录，双端单独验预加载器标记、BepInEx、save、save-legacy；异常记 driver_error 并退出 99。此检查不能证明 Awake 之前的所有 I/O。候选限仓库内，`run.json.modSha256` 来自两端共用的候选快照。输出只接受 `runs` 直属的新建或空目录，不走重解析点。

校验输出目录后以 `FileMode.CreateNew`、`FileShare.None` 原子创建 `.lab-claim`，再检查无其他内容。句柄持有至最外层清理，文件留存运行 ID；即使中途失败也不要复用该目录。含同名文件、非空或认领冲突时改用新目录。Unity 日志先写各端临时目录，日志、事件及 JSON 归档均不覆盖已有文件。编译准备后、主机启动前再次查询 `EtG`，发现已有进程或查询异常即停止，不结束其他会话。不同 TEMP 之间仍须串行调度，目录认领不是全机进程锁。

主机启动后单独等待最多 **60 秒**，不由 `-TimeoutSec` 控制。BepInEx 日志出现 `link=Listening`、驱动状态同时为 `ready=true` 和 `stage=host_ready`，且主机仍存活，才启动客户端。超时或主机提前退出时不启客户端。

退出按本轮 job 句柄回收，最多 5 秒复核残留；残留非零或未知、进程异常等即使 `-SkipCompare` 仍非零退出。跳过判定的 0 不等于 PASS。

**无头兼容边界：** 仅当图形设备为 `GraphicsDeviceType.Null` 且分辨率列表为空时，Driver 对 `LoadResolutionFromOptions`、`BraveOptionsMenuItem.UpdateInfoControl` 加保护，并让 `GameOptions.GetRecommendedResolution` 回退到 `1280×720 @ 60 Hz`。仅在无头环境且 `SteamManager` 未初始化时，首选语言回退到 `ENGLISH`。不得把这些处理扩展到正常桌面路径。

### 4.3 离线比对与自测

使用 Python 3 标准库。

```text
python .\compare\compare_run.py --run-dir <dir> [--scenario auto|foyer|kickable|quarantine|drill|bullat] [--out result.json|-]
python .\compare\test_compare_self.py
```

- `--run-dir`：一次运行的目录，包含双端证据。
- `--scenario`：自动识别或明确选择判据。场景名与双端入口一致。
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
2. **`result.json`**：查看 `filteredNoiseCount` 和 `filteredNoiseSamples`。过滤数是被豁免的记录数，不等于原始错误数或去重后的故障数；必须保留双端原始日志。先看判定，再定位失败或缺证据的项目。使用了 `-SkipCompare` 时先手动比对。
3. **各端 `*.events.ndjson`**：按角色、对象和事件顺序对照，找出最早出现分歧的位置。
4. **host/client 日志**：回看对应阶段的加载、异常和探针告警，并核验双端退出情况及 `RESIDUAL_ETG=0`。

示例：从历史踢桶运行筛出关键事件。检查新运行时替换 `$run`。

```powershell
$run = '.\runs\20261215_124825_kickable'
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
| `kickable_snapshot` | 客户端合法注销之后，同层同房间 `rollingCount > 0` 且 `rollingObjectIds` 含同端 `objectId`。仅整次运行都没有该字段的旧记录可仅依计数；空数组不等于缺字段。 |
| `quarantine_event` | `AIActor.OnPlayerEntered` 的触发及隔离行为。 |
| `audio_event` | 每端独立配对，观察结束前按 `stop_id` 的原播放 ID 或 `stop_name` 的循环名闭合。命名停止返回的 ID 不是原播放 ID。 |
| `animator_sample` | 每端按楼层、房间、对象 ID 和本地参考片段分组。核对 sprite 映射帧和动画当前帧，每组至少两个不同帧值；不是跨端时间对齐。 |

## 6. 历史基线

### v0.406.0 五场景基线（2026-12-15）

逐目录核对已有 `run.json`、`result.json`、双端 BepInEx 加载版本及事件流。五次均为 headless、种子 `892748981`、host/client 退出码 `0/0`、`residualEtgCount=0`。候选快照 `modSha256` 均为 `47C8E4A2696DB4A9691D9C73895EC650689361C6C5CD4A60CB96AD6626090BB0`。以下是留存判定，不是最新代码的复跑；相同候选哈希不代表驱动、探针或比较器版本相同。

| 运行目录 | 留存判定 | 耗时 | 过滤数 | 证据（seq 仅在各端内有序） |
|---|---|---:|---:|---|
| `runs/20261215_122322_foyer` | PASS | 72.71 s | 44 | host 156、client 27 大厅同步，165 / 35 完成。 |
| `runs/20261215_124825_kickable` | PASS | 100.89 s | 70 | 桶 859399114；host 246、client 109 合法注销，client 111–120 在 Castle_Normal_pit_island 连续 10 次滚动包含 -92224；两端均为 broken。 |
| `runs/20261215_122615_quarantine` | PASS | 92.56 s | 70 | wireId 29；host 227 为触发里程碑，client 101 记录对象 -59244 被阻断，236 / 110 观察结束。 |
| `runs/20261215_123937_drill` | PASS | 93.94 s | 70 | host 229 播放 74、241 同名停止；client 103 播放 76、114 同名停止；清房取消后 248 / 122 观察结束。 |
| `runs/20261215_125007_bullat` | PASS | 95.45 s | 70 | host 231 原生补生，wireId 53；host 234–250、client 109–125 各 9 条 idle 采样，均为 end=window。 |

过滤数取 `filteredNoiseCount`，不等于原始错误数。上述记录不证明本次改动后的回归通过、未采样路径无缺陷或桌面画面及听感正常。

### 先前未通过的记录（保留原判定）

| 运行目录 | 判定 / 退出码 | 耗时 | 关键证据 |
|---|---|---:|---|
| `runs/20261215_122436_kickable` | INVALID / 2 | 97.17 s | 客端 101 在 Castle_Normal_pit_island 注销 -92270，随后在 Gungeon Entrance 的快照均未见滚动。 |
| `runs/20261215_122748_drill` | FAIL / 1 | 93.01 s | 客端 106 播放 78，118 同名停止（返回 80），124 观察结束；主机 230 播放 69，至 248 未匹配停止。 |
| `runs/20261215_122923_bullat` | FAIL / 1 | 179.00 s | 主机第 6 步超时，客端报对端失败；没有动画采样，不能断言帧错位。 |

### 更早的运行

以下结果只代表对应版本和采样条件，不能替代当前判据验收。

| 双端运行目录 | 判定 | 耗时 | 启动脚本退出码 | host / client 退出码 | 残留 |
|---|---|---:|---:|---|---:|
| `runs/20261215_114000_foyer` | PASS | 60.52 s | 0 | 0 / 0 | 0 |
| `runs/20261215_113821_kickable` | PASS | 84.78 s | 0 | 0 / 0 | 0 |

历史 `kickable` 的关键证据：

- 历史运行已到 `CASTLEGEON`；不能据此断言全部生成项一致或没有本地回退。
- 原生桶 ID 为 `859399114`；客户端对应的 `deregister_call` 显示 `wasRegistered:true`。
- 客户端事件流可见连续 12 次正采样；旧结果只展示前 8 次。历史 PASS 不等于原始错误数为 0，且旧报告未追记新过滤统计。

桶 ID 用于定位这次记录，不应硬编码为所有运行的验收条件。

旧说明曾记录 L0 退出码为 `0`（与现行 UNKNOWN 退出规则不一致，不当作当前基线），耗时 `780 ms`：`VERIFIED 601`、`LEAD 646`、`FAIL 0`、`UNKNOWN 930`。其中 `quarantine`、`deregister`、`animator` 各有 1 条 `VERIFIED`。

历史比对器自测记录为 7 项测试、18 次合成调用（含正常和缺证样本），耗时 `1.08 s`。离线自测不替代双端实跑。

## 7. 如何扩展场景

接入新场景时，逐一检查以下四个文件。已有探针和判据应优先复用，补齐缺失的编排与证据。

| 文件 | 工作 |
|---|---|
| `run_e2e_duo.ps1` | 扩展 `-Scenario` 可选值，将场景传给双端，保留隔离、超时和清理。 |
| `runner/DriverPlugin.cs` | 编排原生场景触发、双端同步、观察窗口和结束条件，记录里程碑。 |
| `probes/RuntimeDiffProbe.cs` | 确认能采集区分成功、失败与未触发所需的双端事件。 |
| `compare/compare_run.py` | 接入或复核场景判据，明确何时返回 `PASS`、`FAIL`、`INVALID`。 |

另在 `compare/test_compare_self.py` 补齐离线对照：正常样本应 `PASS`，故障注入应 `FAIL`，移除必要证据应 `INVALID`。

### 三个新增场景：实际入口与待验范围

在允许实跑的隔离环境中逐条执行，前一条完成并确认无残留再继续：

```powershell
.\run_e2e_duo.ps1 -Scenario quarantine
.\run_e2e_duo.ps1 -Scenario drill
.\run_e2e_duo.ps1 -Scenario bullat
```

- **quarantine**：主机用无标记原生对照，客端按 GUID 和放逐前位置匹配真实标记。双端调用 `OnPlayerEntered`，观察 2 秒。当前探针对带标记对象独立检查回调前后位移（距离平方 > 0.01）；旧记录的触发里程碑与阻断字段不能单独证明主机原方法已执行或客端全程无位移。
- **drill**：真实 625 道具与上锁宝箱经 `StartRequestedDrill` 启动。双方参与且客端循环已起后等 2.5 秒，主机、客端依次调用产品 `ClearDrillRooms` 取消并清理；双方停止后再观察 1.5 秒。只覆盖清房取消，不覆盖自然打完战斗波次、`ParticipantReturn` 或实际听感。
- **bullat**：优先选已有个体；种子未提供可用目标时，主机等待约 2 秒，再用原生 `AIActor.Spawn` 最多补生一次，经正常网络绑定后两端按 wireId 和 GUID 选中同一目标。`WarpToPoint` 只布置观察位置，不验证自然走位。
  - 存活窗口基准为 2.4 秒；届时已有采样但当前片段尚未推进，最多等到 2.75 秒。每端至少 2 条有效采样，当前片段须有帧推进。两端必须报告相同目标和终态。
  - 自毁分支要求观察至少 1.5 秒并采到 `charge`；主机须在 `OnPreDeath` 记录已死亡且伤害来源为 `Suicide Attack`，客户端须有对应死亡 GUID 或终态标记。过早死亡、无故丢失、替换绑定或观察时离开目标房间不能当成功。
  - 探针按本端实际 spriteId 和图集在当前片段中查帧，对照 `CurrentFrame`；重复图像只有确实匹配时才优先选参考索引。片段名来自本端 `CurrentClip`，无匹配时标为 `sprite_mismatch`。这能核对本地显示帧与参考帧，不能证明主客端片段、阶段或时间同步。

以下是分项验收目标，历史 PASS 不替代反例、缺证及当前版本复验。

| 场景 | 正常样本要证明什么 | 反例与缺证据检查 |
|---|---|---|
| `drill` | 在完整观察窗口内，循环音频启动与停止能按播放 ID 或同名 Stop 配对。 | 完整窗口内漏停或停止 ID 错配应失败；窗口不完整不能判通过。 |
| `bullat` | 按端核对真实 sprite 映射与当前片段参考帧，并确认片段内帧推进。 | 显示帧偏差或 sprite 不匹配应失败；缺少实际或参考采样应判无效。 |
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
不能只凭告警文本放行。Brent 豁免仅限 headless 启动早期全文匹配，每端日志与事件合计最多 4 条。按对象 ID 对照 `deregister_call` 和注册状态；过滤统计不证明每条告警均已定位。见 ISS-004。

**参数被接受就算接入验收了吗？**
不算。要看双端真实触发、完整观察窗口和判定结果。见 ISS-001。

**Headless 通过能证明画面和声音正常吗？**  
不能。画面、Shader、UI 显示和 Wwise 实际听感需要桌面模式及人工验收。例如：

```powershell
.\run_e2e_duo.ps1 -Scenario kickable -Mode desktop
```

将人工检查结果与自动判定分开记录。更多已知限制、缓解措施及验收标准见 [ISSUES.md](./ISSUES.md)。
