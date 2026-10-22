# 卡顿诊断 run 记录：diag1–diag4（2026-10-23）

> 本文件只记录**证据与判定分类**，不写产品结论、不写修复承诺。判定词限定：OBSERVED / UNCOVERED(原因) / INVALID(分类) / ENV / BLOCKED(原因)。**诊断成功 ≠ 修复**；本文件不构成 #23/#289/#290/#291 的通过或关闭依据。

## 1. 目的与边界

- 目标：为「客机（B）视角敌弹接近时卡顿」建立可复算的**外部时间线证据入口**（帧表 + Very Sleepy 采样 + 距离窗），先定位，不先改产品。
- 边界：不改 `src/`、不改协议（wire Rev=138）、不减少弹丸/不隐藏特效、不把诊断数据当 FPS 或产品验收；采集件与正式部署分开记录。
- 继承口径：`docs/current/STUTTER-CAPTURE-KIT.md`（§0 默认层、§1 sleepy 触发、§4 场景构造、§5 收据字段、§6 工具状态）；三票工具/方法来源见 `build/stutter-kit/SOURCES-289-290-291.md`。

## 2. 身份（各 run 共用固定项）

| 项 | 值 | 来源 |
|---|---|---|
| 部署件 | `C1DDC5B26EC59D0735E3DDFD0A4BE28FCAADB37B6D956F35BFCE79472914535C` / 4,337,152B（未变、未部署新件） | diag1 receipt §1；diag2 result.json |
| cameraView | **room**（room-wide 口径；与旧视野基线**不可直接比**） | diag1/diag2 result.json |
| clockSource / probeProfile | product / Performance | 同上 |
| teammateCapture / graphicsBackend | off / native | diag1 receipt §1 |
| wire | `Revision=138`（未变） | diag1 receipt §0/§1 |
| diag1 HEAD | `8675b60bae9cb62ec70e49d50e0a83c5afe1911e`（=origin/main；本 run 无 src 改动） | diag1 receipt §1 |

## 3. diag1（bashellisk-side-wave 压力场景）

### 3.1 位置与体量
- run：`build/lane-stutter/native/20261023-000709-diag1`（62MB）；support：`…-diag1-support`（16MB，save-before + formal-save-backup + save-after-audit）。
- 收据：`build/lane-stutter/RUN-RECEIPT-diag1.md`（9,846B / `d3c54fd9…2a00`）；栈分析：`build/lane-stutter/SLEEPY-ANALYSIS-diag1.md`（15,466B / `f1bdc818…ec227`）。

### 3.2 场景与身份
- argv：`-ProjectileInstance bashellisk-side-wave -ProjectileInstanceArena -ProjectileWaveMode script-overlap -ProjectileWaveCount 256 -ProjectileSeconds 45`（result.json `projectileCount=48`）。
- 该 256 waves / 512 弹为**指定换场景**（非执行偏差）；本轮无 aim-B。
- result.json：`status=PASS`、`launched=2`、`failure=""`、`cameraView=room`。

### 3.3 帧统计（非 loading，跳过前 120 帧）

| 角色 | rows | mean | p50 | p95 | p99 | max | >50ms | >100ms |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| A（主机） | 9628 | 7.965 | 7.812 | 11.604 | 14.371 | 329.685 | 9 | 2 |
| **B（客机）** | 6541 | 9.589 | 9.341 | 13.611 | 18.516 | **390.170** | 9 | 2 |

（instrumented；B 的 p95/p99 高于 A，仅记观察，不作产品结论。）

### 3.4 关键长帧（B 视角）
- **frame 1861，390.17ms**：`gc0/1/2` 均 70 不变；heap **+19.0MB**；ledger `L0h` 301,821,952 → 320,778,240（LateUpdate 段 +18.08MB）；**pluginFrame=0.38ms**；residualKB=−1561（块级恒等式未闭合）⇒ **不是插件阶段耗时**；同帧伴随 18MB LateUpdate 段堆增长且未跨 GC ⇒ 归因 **UNCOVERED（无逐次分配树/负残差）**。
- frame 1862，76.93ms：heap +28.1MB，GC 不变。
- frame 2012，166.31ms：`gc0` 70→71（发生一次 GC），heap −60MB，插件帧 8.97ms ⇒ 与 GC 同帧出现，**不据此归因 GC**。
- A 侧 frame 4464，329.69ms：日志前一行 `WAIT/READY bashellisk pressure source registered by product` ⇒ **场景装载 spike（ENV/setup）**，不作战斗归因。

### 3.5 Very Sleepy 触发与符号
- 触发条件（kit §1）：跳过前 120 帧后连续 3 帧 `deltaMs>50`。**A/B 均未触发**（最大连续=2；skip60 亦 2）⇒ **UNCOVERED(SLEEPY-NO-TRIGGER)**。
- 实际采样 `derived/approach-window.sleepy`（239,260B / `5797BBEA…61527`，`sleepy.exe` `EF3991B0…` v0.91，15.016s、pid 21524）覆盖 B frame 1861/2012 ⇒ 标 **OUT-OF-TRIGGER(opportunistic)**，只作探索材料，**不冒充触发式长帧证据**。
- 符号：`moduleExclusive=UNMAPPED_JIT_OR_OTHER` **100%**、`missingSymbolLabelWeightPercent=53.86%`、`unverifiedFunctionWeightPercent=100%` ⇒ 归因 **BLOCKED(UNMAPPED)**。
- 复算更正（SLEEPY 分析 §6.1）：模块权重 UnityPlayer 29.11% / amdenc64 27.48% / ntdll 24.60% / mono 18.16%；**等待原语栈顶层权重 23.101%**（此前「≈19.4%」是 IP 级，两口径不可互加）；top15 栈合计仅 9.70%，无单栈 ≥3%。其中 amdenc64 27.48% + ntdll 等待 24.60% = **52.08% 属 ENV/外部因子**（第三方 overlay/录制路径），**不得读作游戏 CPU/渲染卡顿证据**。
- 触发差异更正（momus 计划审 N3）：diag1 采集脚本 `build/lane-b23-approach/native/b23-sleepy.ps1:36-44` 只 Skip 121 行、不剔 loading ⇒ 实际触发在 20.383s 的 loading 簇（54.6/411.5/500ms 连续三行，全 `loading=True`）；kit 正式口径未达 ⇒ **UNCOVERED(SLEEPY-NO-TRIGGER) 不变**。

### 3.6 diag1 判词汇总
- OBSERVED：A/B 帧表、frame-heap-ledger、save 前快照与备份、sleepy 样本、room 相机记录。
- UNCOVERED：`SLEEPY-NO-TRIGGER`、`aim=B（未设目标 rig，场景非瞄 B）`、`distance-window（无逐弹→B 距离采样）`、`gc/alloc 语义`、`per-sample-timeline`、`no-cpu-baseline`。
- BLOCKED：`UNMAPPED`（符号 100% 未映射，禁止因果结论）。
- ENV：`save-audit`（changed=0；failures=`FORMAL_SAVE_MISSING`/`SAVE_FILE_SET_CHANGED`/`FORMAL_SAVE_METADATA_CHANGED`，系统性既有）。INVALID：无。

## 4. diag2 / diag3 / diag4（aim-B staging 及其后续；数据仅观察）

### 4.1 位置与身份
- run：`etgm-stutter-a1/build/lane-stutter/native/20261023-002628-diag2`（44 files）+ `…-diag2-support`（worktree 内；与主干 `build/lane-stutter/` 分账）。
- `result.json`：4,388B / `8a390d32…63f38`；`status=PASS`、`launched=2`、`cameraView=room`、`probeProfile=Performance`。
- 采集收据：`A/stutter-capture.json`、`B/stutter-capture.json`；帧表：`A/frame-times.tsv`（556,777B / `3a5720c8…a82`）、`B/frame-times.tsv`（344,964B / `9fc9ce93…cebb`）。

### 4.2 瞄准（aim）状态：**A 端已 STAGED，B 端按角色设计 UNCOVERED**
- **A 端**：`aimStatus=STAGED`；`aimSource=native-AIActor.TargetRigidbody(OverrideTarget→remote proxy)`；`proxyName=EtgmTarget_slot1`、`proxySlot=1`、`proxyCount=1`、`targetIsProxy=true`、`overrideApplied=true`、**`reasserts=604` / `reassertRepairs=0`**、`restored=true`；`aimOverride=false`（未走 override 路径，走 proxy 路径）。
- **B 端**：`aimStatus=UNCOVERED(ROLE-NOT-AUTHORITY)` —— 这是**角色设计**（客机不设 override／不持有权威目标），**不是瞄准失败**，也不代表 A 端未布置。

### 4.3 帧统计：**分人群 nearest-rank**（口径已与 momus 对齐）

| 人群 | rows | p50 | p95 | p99（nearest-rank） | max | >50ms | >100ms |
|---|---:|---:|---:|---:|---:|---:|---:|
| **全行（含 loading）** | 3,418 | 5.40 | 17.24 | **29.109** | 2419.36 | **18** | **11** |
| **非 loading（剔除 29 行）** | 3,389 | 5.39 | 17.20 | **28.296** | 2419.36 | **11** | **7** |
| **kit 窗（非 loading 且 frame>120）** | 3,270 | — | — | **25.554** | — | — | — |

- 剔除规则：`loading=true` 共 **29** 行（`B/frame-times.tsv` 的 `loading` 列）；kit 窗另加 `frame>120` 过滤，得 3,270 行。
- 分位约定：nearest-rank（`ceil(p·n)−1`）；floor 变体同人群相差 ≤0.38ms（如非 loading 27.92、linear 27.965），属索引约定差异，不改结论。
- 三人群 p99 = **29.109 / 28.296 / 25.554**，>50ms/>100ms 计数不变（**18/11**、**11/7**）；**跨人群 p99 不可互相替换**，报告须注明所用人群。

### 4.4 距离窗与窗内长帧
- `approachWindow`（B 端，`local PrimaryPlayer hitbox center`）：**25.6217–38.6244s**（13.0028s、sampleCount 778、rows 28,561、`drops=0`、`minDistance=1.7700m @28.3808s`、`minWorldId=10`）。
- `approachWindow`（A 端，`remoteTargetBodies[1] hitbox center`）：**35.8243–48.8303s**（13.0060s、sampleCount 785、rows 28,896、`minDistance=1.0933m @38.5427s`、`minWorldId=33`）—— 两端窗不同源，**不可直接合并比较**。
- **口径偏离**：`approachWindow.N=25.0`，plan 期望 **3.0** ⇒ 偏离，momus 记 **N5**；本文件按实跑值记录，不追认为合规。
- **窗内 >50ms：仅 1 帧** —— `frame 3054 = 71.6ms @32.542s`（非 loading）。
- 窗外 >50ms 共 **17** 帧，构成：早期启动 7 帧（f2 2419.4 / f10 1175.9 / f11 336.6 / f12 185.9 / f13 501.0 / f64 78.4 / f85 58.7，6.72–9.63s）＋ `loading=true` 7 帧（f1552–f1578，17.80–19.42s）＋ **窗前簇 3 帧**（见 4.5）。
- 结论词：**未复现「接近窗内卡顿」**（窗内仅 1 帧 71.6ms；不写产品结论）。

### 4.5 NOTE-3：窗前 2–4s 帧簇（线索，不改判定词）
- `frame 2518 = 228.6ms @23.423s`、`frame 2519 = 104.3ms @23.527s`、`frame 2521 = 71.4ms @23.609s`（均 `loading=false`）。
- 距 B 端窗起点（25.622s）**2.01–2.20s** ⇒ 记为「**接近前 2–4s**」候选线索，供下一轮选窗/触发阈值参考；**不升级为判定、不改变 UNCOVERED 词**。

### 4.6 Very Sleepy 触发（diag2）
- **watcher 早退**：run 目录未创建 ⇒ 本轮**无触发采样**（无 `.sleepy` 产物）。
- 判定：**UNCOVERED(SLEEPY-NO-TRIGGER)**（不是「采样为空」，而是触发流程未建立）。

### 4.7 diag2 判词汇总
- OBSERVED：run 执行与帧统计（两口径）、两臂 `stutter-capture.json`（aim/distance/approachWindow）、`drops=0`。
- UNCOVERED：`SLEEPY-NO-TRIGGER`（watcher 早退）、`ROLE-NOT-AUTHORITY`（B 端角色设计）、窗内卡顿未复现、符号/归因（本轮无 sleepy 归因链）。
- INVALID(staging)：`c50b562` 被 minos **REJECT plan_scope** ⇒ 数据**不正式绑定**，仅观察。
- 另注：同 worktree 已有 `native/20261023-002945-diag3` 起跑，**本文件不含 diag3 数据**。

### 4.8 diag3（run `20261023-002945-diag3`；main `7467916` = exploratory-unbindable）

- 位置：`etgm-stutter-a1/build/lane-stutter/native/20261023-002945-diag3`（worktree 内，与主干分账）。
- 身份：`status=PASS`、`launched=2`、61.5s、`cameraView=room`；main=`7467916`（**exploratory-unbindable**，不作候选绑定依据）。
- aim：A `aimStatus=STAGED`（`EtgmTarget_slot1`/slot1、`reasserts=599`/`reassertRepairs=0`、`targetIsProxy=true`、`restored=true`）；B `UNCOVERED(ROLE-NOT-AUTHORITY)`（角色设计，非失败）。
- 距离窗（实文件 `A|B/stutter-capture.json`）：**B `N=25.0`**、23.782–36.767s、`minDistance=1.6358m @26.51s`、rows 56,790、sampleCount 774、`drops=0`；A `N=25.0`、35.136–48.140s、`minDistance=0.9763m @37.88s`、rows 57,408、sampleCount 780、`drops=0`。
- 帧统计（B，独立复算 `B/frame-times.tsv`）：**全行 3,178** → p50 6.03 / p95 17.32 / p99 30.38 / max 2158.21、>50ms **16**、>100ms **11**；**剔除 29 行 loading（3,149 行）** → p50 6.03 / p95 17.29 / p99 28.76、>50ms **11**、>100ms **7**。
- 窗内长帧：**`frame 2736 = 71.5ms @29.408s`**（非 loading，窗内唯一 >50ms）。
- Sleepy：**watcher 列序 bug（entries=0）** ⇒ 无有效触发采样，判决 **`UNCOVERED(watcher-bug)`**（与 diag2 的 `SLEEPY-NO-TRIGGER` 区分）。
- 口径偏离：`approachWindow.N=25.0`（同 diag2，plan 期望 3.0）。

### 4.9 diag4（run `20261023-003420-diag4`）

- 位置：`build/lane-stutter/native/20261023-003420-diag4`（主干）+ `…-diag4-support`。
- 身份：`exit 0` / `status=PASS` / 60.5s / `cameraView=room`；A `aimStatus=STAGED`、`proxySlot=1`（`reasserts=599`/`reassertRepairs=0`）；B `UNCOVERED(ROLE-NOT-AUTHORITY)`。
- 距离窗（实文件）：**B `N=3.0`（已回到 plan 值）**、27.372–37.988s、`minDistance=1.6129m @27.72s`、rows 56,449、sampleCount 630、`drops=0`；A `N=3.0`、36.215–47.846s、`minDistance=0.9882m @37.64s`、rows 57,312、sampleCount 699、`drops=0`。
- 帧统计（B，独立复算）：**全行 2,336** → p50 9.90 / p95 18.03 / p99 33.41 / max 2163.25、>50ms **18**、>100ms **12**；**剔除 29 行 loading（2,307 行）** → p50 9.89 / p95 17.89 / p99 30.25、>50ms **11**、>100ms **8**。
- kit 窗（**协调者广播口径，未在收据字段中复核**）：p95 17.749 / max 259.4 / >50ms 4。
- 窗内长帧：**`frame 2146 = 72.5ms @34.814s`**（非 loading，窗内唯一 >50ms）；该帧 ±0.5s 距离 `minDist 4.125` / `max 9.022`（**广播口径**，收据字段未含窗口内距离极值；±0.5s 窗内共 659 行）。
- Sleepy **两轨分记，不互推**：
  - **轨 1（kit 正式口径）**：未满足 kit §1「跳前 120 帧后连续 3 帧 >50ms」⇒ **`UNCOVERED`**；kit 窗内 >50ms 仅 4 帧（广播口径，收据字段未复核）。
  - **轨 2（long-capture 长采）**：命中 `f969`（56.2ms 连 3 帧）触发 15s profile，产物 201,683B；符号仍 **UNMAPPED** ⇒ 归因 **`BLOCKED(UNMAPPED)`**。
  - 两轨判定互不推导：轨 2 的命中**不**把轨 1 的 UNCOVERED 改写成已覆盖，轨 1 的未触发**也不**否定轨 2 的采样存在。
- `short=0 deviation`。

### 4.10 跨 run「68–92ms 窗内长帧」对照（只列观察，不改判定词）

| run | 帧 | deltaMs | 时刻 s | 相对 B 距离窗 | 全代 GC 计数 | 与全代 GC 同帧 | heap Δ |
|---|---|---:|---:|---|---|---|---:|
| diag1 | f1862 | 76.93 | 25.952 | 无距离窗 | 70/70/70（不变） | **否** | **+26.8MB** |
| diag2 | f3054 | 71.6 | 32.542 | 窗内（25.62–38.62） | 71→72 | 是 | −53.9MB |
| diag3 | f2736 | 71.5 | 29.408 | 窗内（23.78–36.77） | 71→72 | 是 | −53.2MB |
| diag4 | f2146 | 72.5 | 34.814 | 窗内（27.37–37.99） | 70→71 | 是 | −51.0MB |
| diag5 | f2091 | 80.8 | 32.765 | 窗内（27.70–38.35） | 71→72 | 是 | −50.9MB |
| diag6 | f2117 | 68.2 | 32.587 | 窗内（25.30–35.92） | 70→71 | 是 | −50.9MB |
| diag7 | f2168 | 92.39 | 34.503 | 窗内（27.24–37.84） | 71→72 | 是 | −50.7MB |
| diag8 | f2196 | 88.84 | 34.380 | 窗内（27.11–37.75） | 71→72 | 是 | −50.9MB |

窗前同型（同样 GC 同帧）：

| run | 帧 | deltaMs | 时刻 s | 全代 GC 计数 | 与全代 GC 同帧 | heap Δ |
|---|---|---:|---:|---|---|---:|
| diag5 | f1617 | 72.1 | 24.776 | 70→71 | 是 | −54.9MB |
| diag6 | f1541 | 85.0 | 22.875 | 69→70 | 是 | −55.5MB |

- 观察：**diag2–diag8 的窗内长帧（68.2–92.39ms）全部与全代 GC 同帧**（`gc0/1/2` 同步 +1、heap −50…−55MB；diag7/diag8 累计 **7/7**）；**diag1 的 76.93ms 是例外**（GC 计数不变、heap **+26.8MB**）。
- 该列只写**事实**：与全代 GC 同帧 ⇒ **不据此归因 GC**（无逐次分配树、符号受限），是否为 GC 诱发仍 UNCOVERED。
- 数据来源：各 run `B/frame-times.tsv` 逐帧复算（`deltaMs`、`gc0/1/2`、`heapBytes`），非广播口径；diag1 的 76.93ms 与 `RUN-RECEIPT-diag1.md §4`「frame 1862 @00:08:05.038」同源。
- Sleepy 四态并列：diag2 **watcher 早退**（run 目录未建）⇒ `UNCOVERED(SLEEPY-NO-TRIGGER)`；diag3 **watcher 列序 bug（entries=0）** ⇒ `UNCOVERED(watcher-bug)`；diag4 **长采命中但符号 UNMAPPED** ⇒ `BLOCKED(UNMAPPED)`；diag7 **marker 触发成功但读日志滞后 ~10.7s ⇒ 长采 0 帧覆盖** ⇒ `UNCOVERED(long-sample-does-not-cover)`。

### 4.11 diag5（run `20261023-005622-diag5`）

- 身份：`status=PASS`、`launched=2`、68.1s、`cameraView=room`；B `aimStatus=UNCOVERED(ROLE-NOT-AUTHORITY)`。
- 距离窗（B，实文件）：**27.703–38.3464s**、`N=3.0`、`minDistance=1.5934m @28.09s`、rows **56,764**（frames 780）、sampleCount **635**、`drops=0`。
- 帧统计（B，独立复算）：**全行 2,425** → p50 9.40 / p95 17.53 / p99 35.08 / max 2986.94、>50ms **17**、>100ms **10**；**剔除 loading（2,396 行）** → >50ms **11**、>100ms **6**。
- 窗内长帧：**`f2091 = 80.8ms @32.765s`**，同帧 `gc 71/71/71 → 72/72/72`、heap 347.3 → 296.4MB（**−50.9MB**）⇒ **与全代 GC 同帧**（事实，不归因）。
- 窗前同型：`f1617 = 72.1ms @24.776s`，`gc 70→71`、heap 345.9 → 291.0MB（−54.9MB）。
- `PreArm` 触发 `dist=2.938 @27.703s`。
- Sleepy：**FrameShort 3 次全 `BLOCKED(SLEEPY-EXIT--1 路径空格)`**，长采被 break 跳过 ⇒ `symbolicate BLOCKED(NO-PROFILE)`；watcher 三处已修。

### 4.12 diag6（run `20261023-010157-diag6`；watcher 修复后）

- 身份：`status=PASS`、`launched=2`、59.9s、`cameraView=room`；B `UNCOVERED(ROLE-NOT-AUTHORITY)`。
- 距离窗（B）：**25.3007–35.9203s**、`N=3.0`、`minDistance=1.7678m @25.67s`、rows **56,737**（frames 777）、sampleCount **632**、`drops=0`。
- 帧统计（B）：**全行 2,319** → p50 9.72 / p95 17.87 / p99 31.08 / max 2265.43、>50ms **16**、>100ms **10**；**剔除 loading（2,290 行）** → >50ms **11**、>100ms **6**。
- 窗内长帧：**`f2117 = 68.2ms @32.587s`**，同帧 `gc 70→71`、heap 347.3 → 296.4MB（−50.9MB）⇒ **与全代 GC 同帧**。
- 窗前同型：`f1541 = 85.0ms @22.875s`，`gc 69→70`、heap 347.3 → 291.8MB（−55.5MB）。
- Sleepy：**三条轨道全部产出**（PreArm 7,764B；FrameShort 4/4 45–52KB）；`symbolicate OBSERVED(bases)`——模块 mono **65.5%** / UNMAPPED **32.7%** / UnityPlayer 1.9%；函数名可读（`mono_metadata_parse_signature` 15%、`mono_signature_get_params` 8.6%、`NtWaitForSingleObject` 17.6%）但 `functionRangeVerified=false`；`mscorlib` **UNCOVERED(module-absent)**。

### 4.13 diag7（run `20261023-012346-diag7`；marker 触发版 watcher）

- 身份：`status=PASS`、`launched=2`、61.7s、`cameraView=room`；B `UNCOVERED(ROLE-NOT-AUTHORITY)`。
- 距离窗（B）：**27.2415–37.8395s**、`N=3.0`、`minDistance=1.7678m @27.58s`、rows 56,737、sampleCount **630**、`drops=0`。
- 帧统计（B）：**全行 2,372** → p50 9.79 / p95 17.92 / p99 33.60 / max 2280.59、>50ms **19**、>100ms **11**；**剔除 loading（2,343 行）** → >50ms **12**、>100ms **7**。
- 窗内长帧：**`f2168 = 92.39ms @34.503s`**，同帧 `gc 71→72`、heap 347.3 → 296.6MB（−50.7MB）⇒ **与全代 GC 同帧**（跨 run 记 **6/6**）。
- Sleepy：**marker 触发成功**（`triggerLine 179`、`markerSeconds 27.24154`），但**读日志滞后 ~10.7s**（FileShare 冲突）⇒ 长采仅覆盖 37.93–52.93s / 2.5s / 1,227 样本、**0 帧覆盖目标窗** ⇒ **`UNCOVERED(long-sample-does-not-cover)`**。
- 函数级 ranges：`2CC4DEA8…`；mono verified **11.46%**；模块 mono **58.0%** / ntdll **27.7%（ENV）** / UNMAPPED **9.3%** / UnityPlayer **5.0%**。

### 4.14 diag8（run `20261023-012832-diag8`；watcher v3.1 `FileShare.ReadWrite`，**外部监测覆盖首次成立**）

- 身份：`status=PASS`、`launched=2`、62.1s、`cameraView=room`。
- 距离窗（B）：**27.1054–37.7466s**、`N=3.0`、`minDistance=1.7241m`、rows 56,838、sampleCount 632、`drops=0`。
- 帧统计（B，独立复算）：**全行 2,396** → p50 9.45 / p95 17.77 / p99 33.35 / max 2310.53、>50ms **18**、>100ms **10**；**剔除 loading（2,367 行）** → >50ms **11**、>100ms **6**。
- 窗内长帧：**`f2196 = 88.84ms @34.380s`**，同帧 `gc 71→72`、heap 347.3 → 296.4MB（−50.9MB）⇒ **与全代 GC 同帧**（跨 run 累计 **7/7**）。
- **覆盖（首次成立）**：v3.1 marker 读到 **26.67s**；长采 **13.188s / 6,614 samples**、**覆盖目标帧 f2196** ⇒ 记 `OBSERVED(coverage)`，不再是 `UNCOVERED(long-sample-does-not-cover)`。
- 符号：函数级 `mono verified **16.77%**`；模块 **ntdll 46.9%**（**ENV wait**，非产品内耗时；与 diag1 的 amdenc64+ntdll 52.08% 同类提示）。
- 口径：全部数据 **diagnostic / instrumented**，不作产品通过或性能验收。

### 4.15 切片结论（`SLICE-diag8-f2196.md`，只读留证）

- **来源**：`build/lane-stutter/SLICE-diag8-f2196.md`（3,452B / `a66cb7fe…1c2b`，只读切片，不跑游戏、不改数据）；请求窗口 **34.280–34.480s**（f2196 88.84ms @34.380 ±0.05s）；profile 覆盖 **26.67–41.67s**（`coverage=COVERED`）。
- **窗口样本数 = `UNCOVERED(slice-not-time-resolvable)`**：`.sleepy` 是**聚合格式**（`Stats/IPCounts/Callstacks`），**无逐样本时间戳** ⇒ 无法从 6,614 样本切出 0.2s 子集；只能给速率估算（6,614 / 13.188s ≈ 501.5 samples/s ⇒ 0.2s 理论 ≈100 样本，**估算非实测**）。②③⑤ 均为整段 profile（含目标窗，但不可归因到该 0.2s）。
- **GC 入口检查（整段）**：搜索 `mono_gc`/`sgen_gc`/`gc_collect`/`gc_alloc`/`gc_init`/`gc_final` 符号 → **0 行、权重 0.000s**（1,907 IP 行全量搜索）。
- **mono 侧**：总权重 2.3933s（18.2%），首项 `mono_domain_finalize` 1.579%（整段含 target 退出/收尾）；ranges 已验证 99/386（25.6%），**mono verified 权重 16.77%**，其余 `unverified`（EXPORT-NOT-FUNCTION-START / OUT-OF-RANGE）⇒ 函数名只能作标签。
- **模块**：**ntdll 46.9% 全为 ENV wait**（`ZwDelayExecution` 28.4%、`ZwReleaseSemaphore` 7.7%、`NtWaitForSingleObject` 2.8%，进程退出/等待路径），**不作游戏 CPU 证据**。
- **结论（原文照录）**：**「GC 同帧 7/7 成立、函数级未见 GC 入口、不归因」** —— 不能反证 GC 停顿，也不能据此写 GC 根因。

### 4.16 GC 二轮（Frida 单仪器，epoch2）

- **执行**：probe **PASS / epoch2**（`installedHash E013B76D`）；attach **90.01s**，覆盖 **2,398 帧**；收据 `C041FFB5…`。
- **GC 停顿（事实）**：本轮捕获 **9 个 GC 区间（14–69ms）**；`forced` **18ms 正控 PASS** ⇒ GC 停顿在本仪器下可测。
- **`UNCOVERED(no-raw-events)`**：`gc-events` 原始回调 **0 条**（Frida 侧回调未挂上或未命中）。
- **`UNCOVERED(no-long-frames)`**：approach 窗 **33.294–44.006s** 内**长帧 0 条**。
- **alloc 托管名 top（事实）**：**MonoMod/Cecil 反射链**（`mono_string_new` ← `mono_domain_finalize` ← `MonoType:get_Name` 等），**与弹幕逐帧无关**；仅记本轮观测，不推广到其它场景。
- **与 diag1–8 的关系**：diag1–8 的「窗内长帧与全代 GC 同帧 7/7」属**另一批样本**；本轮窗口**无长帧** ⇒ 两者**既不互证也不冲突**，不得用本轮确认或否定同帧假设。
- **边界**：全部 **diagnostic / instrumented**，不写产品通过、不作性能结论。

### 4.17 GC 三轮（GC3：关闭 distance trace 的对照臂；Frida，epoch2）

- **执行**：probe **PASS / epoch2**；attach **90s**；收据 `33B194D5…`。
- **对照结论（事实）**：关闭 distance trace 后 `string_new_size` = **4,096,206** vs GC2 **4,384,444**（**−6.6%**）；`object_new_fast` / `string_new` **几乎不变** ⇒ **距离行不是分配主因**，**「探针诱发污染」假设不被支持**（仅限本对照本轮样本）。
- **GC**：捕获 **9 个区间（2–56ms）**；`forced` **5ms** 正控通过。
- **长帧**：marker 等效段内**长帧 0 条**；全 run 共 3 个长帧，**均在段外**（`f1505` / `f1506` / `f1619`）。
- **`UNCOVERED(alloc-samples-startup-dominated)`**：alloc 采样 **800/800 落在首帧前**（启动期主导，无法代表稳态分配）。
- **`UNCOVERED(mono_gc_enable_events-no-callback)`**：`gc-events` 仍 **0 回调**。
- **与 §4.16 / diag1–8 的关系**：本轮段内无长帧 ⇒ 与「长帧与全代 GC 同帧 7/7」**不互证也不冲突**；分配侧结论只适用于「trace on/off」这一比较，**不外推到长帧成因**。
- **边界**：全部 **diagnostic / instrumented**，不写产品通过、不作性能结论。

### 4.18 GC4（**INVALID**：pre-frame-probe-fail；1 run 不重试）

- **判定**：**`INVALID(pre-frame-probe-fail)`**。probe `exit1` / **31.5s**；`WINDOW_OUTSIDE_TEST_CELL A`、`FAIL_FRAME_TABLE_EMPTY role=B dataRows=0`；**B 早退**（`Connection retry 1`、A `peers=0`）。
- **仪器**：Frida attach 正确，但 **T+30s `startSampling` 时进程已退出** ⇒ **无有效数据**（`alloc samples=0`、frame-times 仅表头）。
- **身份**：`installedHash=E013B76D`（epoch2）；收据 `125FE898…`；`uncoveredReason=probe-failed-window-outside-test-cell`。
- **纪律**：**1 run 不重试**；**不进入任何归因链**，与 §4.16 / §4.17 及 diag1–8 **不互证**。
- **跨票信号（只记事实）**：本轮 `A peers=0` / `Connection retry 1` / B 早退 与 #251 R0/R1 的 `connections=1 remotes=1\|3 ghosts=0` **同型** ⇒ 排查应**优先环境/会话组装回归**（transport/config/Steam 状态/plugins 列表/端口占用、与 10-21 #241 PASS 环境对照），**再考虑产品 commit 二分**；证据包 `build/lane-251-a1/BASELINE-REGRESSION-PACKAGE.md`（2,426B / `7dd0c540…d825`），票面见 #299。

### 4.19 GC4B（Frida，epoch2，`--sample-start 30`；alloc 采样已进 gameplay）

- **preflight**：**G1–G6 全 PASS**（`fits=true` 960×540）；Frida **90s**，B pid **33432**。
- **alloc 采样 370 条**（T+30s 起，**已进 gameplay**）—— 相对 §4.16/§4.17「800/800 落在首帧前」是**口径改进**：本轮采样点不再被启动段主导。
- **approach 窗（33.453–44.086s）内样本 110 条**；该窗内 **`MonoType:get_Name` / `MonoMod.Utils.Extensions.Is` / LINQ 均为 0 次**，**`FieldInfo[]` 枚举仅 6 次**（窗内反射不是主项；与全 run/启动期以反射为主并不矛盾）。
- **GC**：**9 个区间（2–56ms）** + `forced` **2**。
- **窗内长帧 1 条**：**`f2175 = 68.00ms @40.363s`**（`B/frame-times.tsv:2175`）。~~「不与任何 GC 区间重叠 ⇒ `UNCOVERED(no-overlap)`」~~ —— **该判词已被 §4.19.1 更正撤回**（Frida hook 抓不到 SGen 自然 GC，不等于无 GC）。
- **注脚①**：f2175 **无 alloc 样本**（采样止于 **+35.24s**）⇒ **`UNCOVERED(no-alloc-samples-at-f2175)`**。
- **注脚②**：A 侧 **293.6ms FRAME-SPIKE**（墙钟 **03:57:43.667**）对应 **B `f1508`**，**不是 f2175** —— 两个事件不可混用。
- **gameplay 分配栈 top = 反射类**：`MonoCustomAttrs:IsDefinedInternal`、`FieldInfo[]` 枚举器、`Array:Resize`、`object_new_specific` ⇒ 与 `ALLOC-HOTSPOTS.md` **#12/#13**（反射链：`new object[7]`、`GetMethod`+`Invoke`）**吻合**，与 §4.16「MonoMod/Cecil 反射链」同向。
- **与 diag1–8 的关系（更正版）**：diag1–8 的 **7 条**窗内长帧均与全代 GC 同帧；本轮 **f2175 按帧表口径同样与全代 GC 同帧**（见 §4.19.1）⇒ 累计 **8/8**；此前「被 1 条反例否证」的说法**已撤回**。Frida `mono_gc_collect` hook 口径在本轮**不可用**（抓不到 SGen 自然 GC），不能用来判「有无 GC」。
- **边界**：全部 **diagnostic / instrumented**，不写产品通过、不作性能结论。

#### 4.19.1 更正（Lead 定，2026-10-23；撤回原 `UNCOVERED(no-overlap)` 判词）

- **事实（帧表口径，可复核）**：`B/frame-times.tsv:2175` 行 —— `frame=2175`、`seconds=40.363`、`deltaMs=68.000`、**`gc0/1/2 = 71 → 72`**、`heapBytes` **347.2 MiB → 296.3 MiB（−50.9 MiB）**、`loading=False` ⇒ **f2175 是客机 B 的完整 GC 同帧**。同墙钟 A 侧 **16.2ms 正常** ⇒ **客机侧 GC**，非双端同时停顿。
- **原判词为什么错**：`UNCOVERED(no-overlap)` 依据的是 Frida `mono_gc_collect` hook 的 GC 区间列表；该 hook **抓不到 SGen 自然 GC**（方法局限），**不等于「无 GC」** ⇒ **撤回**「f2175 与 GC 不重叠」这一表述。
- **连带撤回**：§4.10/§4.19 中「长帧必然与全代 GC 同帧**被 1 条反例否证**」的说法**作废**；更正为 —— **帧表口径下 GC 仍是强候选**（diag1–8 + f2175 共 **8/8**），**hook 口径不可用于判断有无 GC**。
- **另一事件（勿混用）**：A 侧 **293.6ms FRAME-SPIKE**（墙钟 **03:57:43.667**）对应 **B `f1508`**，与 f2175 无关。
- **仍然成立的部分**：f2175 **无 alloc 样本**（采样止于 +35.24s）⇒ `UNCOVERED(no-alloc-samples-at-f2175)`；§4.19 的 alloc 桶分布结论（approach 窗 110 条、反射窗内仅 6 次）**不受影响**。
- **边界**：本次更正**不改变** `diagnostic/instrumented` 与 `productPass=false`；GC 同帧只是**关联事实**，仍**不作因果结论**。

## 5. kit 与工具引用

| 件 | 路径 | 哈希 |
|---|---|---|
| 三票方法/前置/步骤汇总 | `build/stutter-kit/SOURCES-289-290-291.md` | 13,290B / `d975ee17…c7ceb` |
| aim-B 场景设计 | `build/stutter-kit/DESIGN-AIM-B.md` | 3,502B / `0e9ba1c5…14ad5` |
| 工具安装记录 | `build/stutter-kit/TOOLS-INSTALL-20261022.json` | 1,765B / `cb006899…5f592` |
| diag1 原生记录 | `build/lane-stutter/NATIVE-RECORD-diag1-20261023.json` | 2,333B / `c0019d85…095da` |
| diag1 计划审（momus PASS_WITH_NOTES） | `build/lane-stutter/momus-plan-review.md` | 8,149B / `dcde54bc…757fe` |

工具状态（`TOOLS-INSTALL-20261022.json`，2026-10-23 00:00 记）：**WPA/WPT = BLOCKED**（`wpa.exe` 不存在、winget 挂起已终止；WPR `0xc5585011` + 非管理员 + 缺 WPA/Exporter）；**Simple Mono Profiler = BLOCKED**（本机无副本、GitHub 域名解析非公网 IP、无离线包）；**Frida = PARTIAL**（`frida 17.24.3` / `frida-tools 14.11.0` 已装于 `C:\Users\17559\AppData\Roaming\Python\Python313\site-packages`；Mono GC root/alloc 回调缺失且未做正控 ⇒ **BLOCKED(no-positive-control)**，不写读数）。

### 5.1 外部监测硬令（Lead 2026-10-23 01:3x 起立即生效，适用所有 lane 的 native run）

1. **PREREG 必须写外部监测方案**：至少 Very Sleepy attach；有提权则 WPR；若已装 Mono Profiler 则一并挂上。
2. **采样须在目标帧前起采**（先起采、后等目标帧），禁止事后补采。
3. **收据必须记**：`Duration`、样本数、起止秒、**覆盖帧数**，以及 `externalMonitoring` 段（工具/版本/参数/attach 时刻）。
4. **覆盖不成立** ⇒ 记 **`UNCOVERED(no-coverage)`**（diag7 记的 `long-sample-does-not-cover` 属同类；本文件保留原文，后续新 run 统一用 `no-coverage`）。
5. 全部外部监测数据一律标 **diagnostic / instrumented**，**不写产品通过**、不作性能验收。

### 5.2 采集件约束：单层（`Floors=N`）场景的 monitor 触发条件

- **约束（2026-10-23 由 #274 sanity 暴露）**：若 `externalMonitoring` 的 monitor 触发条件写成 `PROGRESSION-DEPART floor=N`，则在 **`Floors=N`（单层）** 场景里该事件**永不出现** ⇒ attach 不会触发、`sampling` 不会开始，收据只能记 `coverageOk=false` / `UNCOVERED(no-coverage)`。
- **要求**：单层 run **必须**改用 `PROGRESSION-ENTER` / first-frame 触发（或等价的前置帧事件），并在 PREREG 里写明所选触发条件；若确实无法改，须在 PREREG **预先声明** `coverageOk=false(no-coverage)`，不得事后才解释。
- **性质说明**：这是**采集件设计缺陷**（触发条件与场景层数耦合），**不是被测产品失败**；遇到时如实记 `UNCOVERED(no-coverage)`、**不记 FAIL、不重试**，也不据此推断任何性能或分配结论。

## 6. 清理账

- diag1：**保留** run + support（62MB + 16MB，唯一诊断 run，含 kit 全层证据与 save 备份）；**已清** `build/lane-stutter/tools/_selftest-kitsummary.json`、`_selftest-sleepy-trigger.json`（工具自测临时文件，删除前核过绝对路径）；**新增保留** 4 个本地聚合/触发工具脚本（`kit-summary`/`trigger-check`/`save-audit`/`sleepy-watch`，不入 Git）。
- diag2：**未获得清理回执** ⇒ **UNCOVERED(cleanup-receipt-missing)**；本轮不代填、不宣称已清理。
- 主干 `build/lane-stutter/` 与 worktree `etgm-stutter-a1/build/lane-stutter/` 分别记账，不混算体量。

## 7. 未纳入与下一轮

- 已纳入本文件：diag1（§3）、diag2（§4.1–4.7）、diag3（§4.8）、diag4（§4.9）、跨 run 对照（§4.10）。
- 未纳入：diag5 及之后（如有）、Very Sleepy 符号化方案（`BLOCKED(UNMAPPED)`）、B 端 role-authority 语义（按设计 UNCOVERED，不追认为缺陷）。
- 下一轮依据：①diag1 无 3 连 >50ms ⇒ 按 kit §4 换场景/密度/距离窗；②diag2 窗前 2s 有 228.6/104.3/71.4ms 簇、diag2/diag3 的 `approachWindow.N=25.0` 偏离 plan（diag4 已回到 `N=3.0`）⇒ 选窗与触发阈值按 plan 值重设；③diag2/diag3 的 watcher 缺陷（早退 / 列序 bug）需先修再谈 sleepy 触发覆盖。
- 本文件不关闭任何票；#289/#290/#291 状态与后续由对应票面与协调者决定。
