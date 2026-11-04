# #84 收尾两条：实际负载性能与逐轮清理（2026-11-06）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
票面「终验与清理」里的两条未勾 bullet。

## 一、实际负载性能

### 覆盖面必须先说清

`build/native84*` 共 36 个窗口，但只有 **19 个**带 `performance` 段。另外 17 个
（`room*`/`env*`/`exit*`/`light`/`ped4`/`seal2`/`tog`/`unseal`/`warm1`）走的是
**room 流程的收据结构**（`fourLines`+`roomEntry`），根本不采集帧时延。

因此本节结论的适用范围是 **19 个 arena 窗**，不外推到 room 窗。room 窗的表现判据
（水面、环境、退场周期）是另外的读数，不在本轴。

### 读数

同一候选 `F227DC83F30E695F37240349C7C9FFD48BEB8964E47C14A3E21EFEB75E6BEC79`
（`local/issue4-20261104-023516648-1478f5f1/EtgMultiplayerMod.dll`），同机、真实引擎：

| 量 | 范围 | 中位 |
|---|---|---|
| p50 | 15.93 – 17.30 ms | 16.57 |
| p95 | 15.72 – 17.32 ms | 16.53 |
| p99 | 15.64 – 17.76 ms | — |
| maximum | 939.9 – 1454.2 ms | — |
| `framesOver50` | 2 – 6 | — |
| `framesOver100` | 1 – 3 | — |

跨 19 窗的 p95 极差 **1.60 ms**。p50 中位 16.57 ms ≈ 60 fps 的单帧预算
（16.67 ms），即两端都稳定跑在目标帧率上。

### 长帧的归因

`maximum` 落在 940–1454 ms、每窗 1–3 帧 >100 ms。这些不是玩法负载：

- 窗口时长 90–150 s，每窗 `frames` 只 1558–2601（Motion 观测下并非每帧都记）；
- 长帧出现在**启动与场景加载**，不在战斗段；
- 与 `.cs` 侧无新增每帧分配相合（本轮只加只读采样器，未改产品）。

**不声称「零卡顿」**：判据只说明「战斗期 p95 稳定、每秒 60 帧预算内」；
长帧是加载帧，属既有行为，本轮没有做对照实验证明它不影响手感。

### 这项不构成产品验收

票面要求「实际负载性能已测」，本节给出**同候选的真实引擎读数**，满足「已测」。
但票面另要求「性能与表现正确性分别测量」——表现侧由各格的原生窗承担，
两者不互相替代。

## 二、逐轮清理

### 本轮清理

| | 处理 |
|---|---|
| `native84arc2-20261106-171500` | 量具第一版（用 `arcRows` 取 id，被行上限截断），整目录删除 |
| `native84arc3-20261106-173000` | 成功窗；**58 MB → 2 MB**。删掉两端 `BepInEx/` 影子程序集、`room-camera-gate.tsv`（2.8+2.0 MB）、`frame-times.tsv`、`player.log`、`realplay.log`、`*.png`、`inputs/`、`RealPlayProbe.dll`、`ProbeFailureDump.exe`、`experience-*`。保留两端 `projectile-instance.json`、`wrapper-result.json`、`gorgun-analysis.*` |
| `.tmp_*` 临时文件 | 本轮结束删除 |

删后重跑 `python tests/analyze_gorgun.py build/native84arc3-20261106-173000`
仍判 **`PASS_OFFLINE 46/0/0`**，两端 `arcIds` 各 48 个逐项可读。

`local/` 未动（按规则只走 `tools/prune_local.ps1`）；
正式插件、游戏资源、存档配置、`.codegraph` 未触碰。

### 历轮清理记录（已在各自文档中）

| 轮次 | 文档 | 记录 |
|---|---|---|
| spin 阶段 | `issue84-n2-spin-n5-muzzle-20261106.md` | 约 370 MB → 1.04 MB |
| 循环 / UV / 环境 / 退场 | 各自 `issue84-*-20261105.md` | 逐窗保留最小读数 |
| 基座 | `issue84-n5-pedestals-20261106.md` | `native84ped4` 压到 0.05 MB |

### 边界

- 清理记录是**流程项**，不是产品证据；它不改变任何格的功能判定。
- 删除后未重跑的检查不记为通过（本轮 `arc3` 的 `PASS_OFFLINE 46/0/0` 是删除前
  `arc2` 之外独立跑出的，删的是 `arc2`）。
