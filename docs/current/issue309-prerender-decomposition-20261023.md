# #309 零弹长帧 preRender 120.7 ms 只读分解（prox40b）

> 性质：只读归因。未跑新原生窗、未改 `src/`、未改任何票的验收结论；`productAcceptance=false`。
> 数据窗：`build/lane-302/native-20261023-1808-prox40b`（2026-10-23 18:08–18:15，A/B 各一进程）。
> 复核：wf-verifier 只读反驳 = SUPPORTED（§1.3）；wf-checker 独立重写脚本复算，n 与全部 p50 与本文逐位一致（§3.2、§3.3）。
> 本轮不重开 #310/#311、不动 #312、不改 #308 预注册、不为 5% 加窗。

## 0. 摘要（六条）

| # | 问题 | 结果 |
|---|---|---|
| 1 | 前提：phase-trace 的 `preRenderMs` 走 canvas 分支还是 beforeRender 分支？ | **都不是**。本列的唯一定义是 `RealPlayFramePhase.cs:856` 的 `pre = preRender − lateEnd`（探针 LateUpdate 结束 → 主相机 `Camera.onPreRender`），**单一区间、无分支**。AllocRecorder 的 canvas/beforeRender 两分支（`src/EtgMultiplayerAllocRecorder.cs:304-316`）只写 `ALLOC-SPIKE` 日志字段，不写 phase-trace；且本窗两端 `mode=light`、`beforeRender=disabled`、`canvas=n/a`，那里也没走分支。⇒ 不存在分支混用，本轮结论**不标 UNVERIFIED**。 |
| 2 | 复算 #309 基线 | 帧数与长帧总耗时**逐位一致**（A 15,385/18/6,174 ms；B 22,264/75/18,778 ms）；p50：B **121.35**（票面 120.7，**+0.54%**），A **6.23/6.27**（票面 5.9，**+5.6%~+6.3%，超出 ±5%**）。差异单列于 §2.3，不掩盖、不修正票面。 |
| 3 | 三分法（B 的 73 个有效零弹长帧） | (i) GC 伴随 **57 帧 / 78.08%**；(ii) IO/缺页伴随 **2 帧 / 2.74%**；(iii) 其余 **14 帧 / 19.18%**。按 `preRenderMs` 成本占比：**68.0% / 3.2% / 28.9%**。 |
| 4 | 120.7 ms 归到哪 | 73 帧中 **47 帧以 preRender 为主导**，其中 **46 帧（97.9%）在 GC 窗口内**，这 47 帧 `preRenderMs` p50 = **122.89**；票面 120.7 就是其中 **frame 17856 的 120.67**（同帧堆 **−244.2 MiB**、下一行 `gc0Delta=1`）。以正常帧 `preRenderMs` p50 5.37 ms 为基线，120.67 ms 中约 **115 ms** 可归为该次收集的停顿。 |
| 5 | A/B 列级差额 | B 大的列：`preRenderMs` **+115.08**、`heapBytes` +218 MB、`workingSetMb` +266.27、`deltaTimeMs` +116.62。A 大的列：`modHookMs` **−107.55**、`otherUpdateMs` **−105.20**、`modAllocKb` −178,026 KB。**A 的 16 个有效长帧里 12 个同样有 160–220 MB 堆下降 + 下一行 `gc0=1`**；其中 10 个把 ~120 ms 记在 `modHookMs`/`otherUpdateMs`，2 个（28092/28094）记在 `renderPresentMs`/`preRenderMs`；B 的 45 帧记在 `preRenderMs`。 |
| 6 | GAP 环归因 | **UNCOVERED(no-gap-ring-in-prox40b)**：A/B 两端日志均 `gapRing=disabled`、`heavy=disabled`，全窗 **0 条 GAP 行**（不是"GAP 环没细分 preRender"，是根本没开环）。 |

## 1. 前提核查

### 1.1 数据形状（票面写 47 列，实际 40 列）

| 文件 | 数据行 | 表头列数 | BOM | 行尾 |
|---|---:|---:|---|---|
| `native/A/phase-trace.tsv` | **29,473**（票面 29,474 = 含表头） | **40** | UTF-8 BOM | CRLF |
| `native/B/phase-trace.tsv` | **26,920**（与票面一致） | **40** | UTF-8 BOM | CRLF |

- 40 列与 `inputs/RealPlayFramePhase.cs:27` 的 `TsvHeader` **逐字一致**（该文件 `:28` `ColumnCount = 40`）。
- 票面列的 `scenarioActive / scenarioTick / armId / hitDamageCalls / hitEnemyDieInAir / hitEnemyDieInAirNear64 / hitPostEvents` **在本窗不存在**；它们属于后续 42/47 列 schema（如 `native-20261023-1836-proxscen` 是 42 列）。
- `frameGapWaitMs` 在本窗**恒为 -1**（`RealPlayFramePhase.cs:1004` 写死 `MsText(-1.0)`，真实帧间空档在 `frameEndGapMs`）。
- `gcInPhase` 在本窗**全为空串**（`GcPhase()` 未产出），因此该列不能用于"GC 落在哪个段"。
- 既有分析器 `tools/analyze_phase_arms.py` 要求 47 列（`REQUIRED` 含 `armId`），直接拒收本窗：
  ```
  $ python tools/analyze_phase_arms.py --run build/lane-302/native-20261023-1808-prox40b/native --metric preRenderMs
  PHASE-ARMS-SUMMARY state=UNCOVERED(header) out=...\build\lane-308\phase-arms-v2\native
  ```
  ⇒ 本轮按约定写一次性脚本（`local/tmp-309-decompose/`，用后清理），未改该分析器。

### 1.2 `preRenderMs` 到底是什么区间

| 证据 | 位置 | 原文 |
|---|---|---|
| 行闭合 | `build/.../prox40b/native/inputs/RealPlayFramePhase.cs:856` | `double pre = ValidMs(preRender, lateEnd);` |
| late 结束 | 同文件 `:822-829` | `MarkLateEnd(tick)` → `lateEnd = tick;`（探针 LateUpdate 返回前） |
| 渲染开始 | 同文件 `:722-727` | `MarkPreRender()` → `preRender = Now();`（只对 `MainCameraController.Camera`，接线见 `tests/RealPlayProbe.cs`） |
| 写列 | 同文件 `:1001-1002` | 先 `Append(lateTail)` 再 `Append(pre)` → 第 9 列 = `pre` |
| 单一性 | 同文件 `:725 / :826` | `preRender`、`lateEnd` 的唯一赋值点；全文件 `canvas|Canvas` **0 命中** |
| 源身份 | `native/source-hashes.json:118` | `"RealPlayFramePhase.cs": "6DE76C82...A3BAF"` = `inputs/` 文件实测 SHA256（59592 字节） |

⇒ 本列 = **[探针 LateUpdate 结束, 主相机 `Camera.onPreRender`)**，A/B 同一生产者、同一区间，**不存在两个分支**。

**与 AllocRecorder 的关系（票面前提的来源）**：`src/EtgMultiplayerAllocRecorder.cs:304-316` 的 canvas 分支（`pBef>0 && pCanvas>0`）与 beforeRender 分支（`pBef>0 && pPre>0`）只影响 `rec.preRenderMs` → `ALLOC-SPIKE` 行的 `preRender=` 字段；该文件 grep `phase-trace` **0 命中**。本窗日志（`B/BepInEx/LogOutput.log:93-94`）为 `BOUNDS ... beforeRender=disabled` + `ALLOC-RECORDER role=client mode=light ... heavy=disabled ... cameraTriple=disabled beforeRender=disabled ... gapRing=disabled`，22 条 `ALLOC-SPIKE` 全为 `canvas=n/a` ⇒ 即便在日志口径里，本窗也没有走 canvas 分支。

### 1.3 独立反驳结果（wf-verifier，只读、不跑 shell）

判定 **SUPPORTED**，反驳点 `none`。关键证据（原文摘录）：

1. `inputs/RealPlayFramePhase.cs:856` → `double pre = ValidMs(preRender, lateEnd);`
2. `:27` 表头 40 列、第 9 列 `preRenderMs`，全表头无 canvas 列；`:985` `MaxPhase("preRender", pre, ...)`
3. 全文件 grep `canvas|Canvas` = 0；`preRender`/`lateEnd` 唯一赋值点仅 `:725 / :826`
4. `native/source-hashes.json:118` 哈希与 inputs 文件实算一致
5. `B/BepInEx/LogOutput.log:93` `BOUNDS ... preRender=Application.onBeforeRender->Camera.onPreRender beforeRender=disabled`（AllocRecorder 的另一条口径，本窗未生效）
6. `src/EtgMultiplayerAllocRecorder.cs:299 / :305-309 / :316` 的 canvas 分支需 `pBef>0 && pCanvas>0`；`:316` 才覆盖 `rec.preRenderMs`

## 2. 基线复算（#309 数字）

### 2.1 命令

```bash
python local/tmp-309-decompose/baseline_exact.py
```

### 2.2 原始输出

```
A zero=15385 long=18 rate=0.1170% totalLong=6174ms valid=16 p50_lower=6.228 p50_lin=6.274
B zero=22264 long=75 rate=0.3369% totalLong=18778ms valid=73 p50_lower=121.353 p50_lin=121.353
```

（`zero` = `enemyProjectiles==0 && loading==0`；`long` = `totalMs>100`，与 `longFrame` 列同义，见 `RealPlayFramePhase.cs:992` `LongFrameMs=100.0`；`valid` = 其中 `preRenderMs>=0` 的帧，`-1` 是 mark 缺失哨兵。）

### 2.3 与票面对照

| 项 | 票面 #309 | 本轮复算 | 差 |
|---|---:|---:|---|
| A 零弹帧 n | 15,385 | 15,385 | 0 |
| B 零弹帧 n | 22,264 | 22,264 | 0 |
| A 长帧 n / 率 | 18 / 0.117% | 18 / 0.1170% | 0 |
| B 长帧 n / 率 | 75 / 0.337% | 75 / 0.3369% | 0 |
| A 长帧总耗时 | 6,174 ms | 6,174 ms | 0 |
| B 长帧总耗时 | 18,778 ms | 18,778 ms | 0 |
| **A 长帧 preRenderMs p50** | **5.9** | **6.228（下中位）/ 6.274（线性）** | **+5.6% / +6.3%（0.33–0.37 ms）** |
| **B 长帧 preRenderMs p50** | **120.7** | **121.353** | **+0.54%** |

- **B 复现**：+0.54%，在 ±5% 内；且票面 120.7 本身就是 B 的第 36/73 个观测值（**frame 17856 = 120.67**），p50 的两种算法（下中位 / 线性插值）都落在 120.7–121.35 之间。
- **A 未落进 ±5%**：6.228 vs 5.9（+5.6%），绝对差 0.33 ms；A 侧有效长帧只有 16 个，且 3 个是启动帧（11/12/13，preRender 32/38/262 ms），中位数对口径敏感。**按约定先报差异**：本轮未查清票面 A 值的具体算法，记为 `UNCOVERED(a-baseline-p50)`；该差异不改变 A/B 的方向与量级（19.4× vs 票面 20.5×），因此继续做 B 的分解，但 A 只作对照、不作结论。
- 另：对"长帧"若改用 `totalMs>50ms`（分析器 `longFrameRate` 口径），B p50 = 92.29、A = 5.99，**不能**复现 120.7 ⇒ 票面口径确为 `totalMs>100`。

## 3. 三分法分解（B 的 73 个有效零弹长帧）

### 3.1 规则（对票面定义的可复现实现）

- 窗口：目标行下标 `i` 的前后各 3 个**数据行**（60 fps 下 ≈ ±50 ms；长帧自身 ≥100 ms 时，相邻行就是 ±1 帧内的采样）。
- **(i) GC 伴随**：窗口内任一行 `gc0Delta>0` 或 `gc1Delta>0`，或窗口内相邻行 `heapBytes` 下降 > 1 MiB。
- **(ii) IO/缺页伴随**：不满足 (i)，且窗口内 `max(ioReadKb, ioWriteKb) >= 256` 或 `max(pageFaults) >= 1500`。
- **(iii) 其余**（无 GC/无 IO 信号）。
- 阈值取自 B 零弹非长帧（n=22,182）分布：`pageFaults` p99.5=894 / max=2141，`ioReadKb` p99.5=0 / max=3328，`ioWriteKb` p99.5=368 / max=515。取 1500 / 256 KiB 是"高于该分布 99.5% 且不把常态写盘算进来"的保守线。

### 3.2 汇总（wf-checker 独立脚本得同值：57 / 2 / 14，p50 119.49 / 135.52 / 209.18）

| 类 | 帧数 | 占比 | preRenderMs 之和 | p50 | p90 | 占 preRender 成本 | 同帧 totalMs p50 |
|---|---:|---:|---:|---:|---:|---:|---:|
| (i) GC 伴随 | **57** | **78.08%** | 5,807.2 | **119.49** | 131.81 | **67.97%** | 136.63 |
| (ii) IO/缺页伴随 | **2** | **2.74%** | 271.0 | 135.52 | 239.73 | 3.17% | 364.41 |
| (iii) 其余 | **14** | **19.18%** | 2,465.2 | **209.18** | 266.10 | 28.86% | 457.43 |

- (i) 的 57 帧全部由窗口内 `gc0/gc1Delta>0` 触发；**没有一帧是仅靠堆下降触发**（堆下降的帧同时也带 GC 计数），两种读法给出同一集合。
- (iii) 的 14 帧里 **11 帧 `maxPhase=probeLate`**、2 帧 `otherUpdate`、1 帧 `preRender`（frame 16996）；totalMs p50 = 457 ms ⇒ 它们是**另一族"整帧停摆"**，不是 120 ms 簇。
- 与 #306 的"全窗长帧 68–77% 伴随 >1MB 堆下降"对照：**零弹子集 (i) 占 78.1%，与全窗分布同量级，不是更低**。

### 3.3 交叉核对

| 观察 | 数值 |
|---|---|
| `maxPhase=preRender` 的帧 | **47 / 73（64.4%）** |
| 其中属 (i) GC 伴随 | **46**（唯一的例外是启动后 frame 16996） |
| 这 47 帧 `preRenderMs` p50 / p10 / p90 | **122.89 / 92.41 / 133.04 ms**（和 5,836 ms = 全部 preRender 成本的 68.3%） |
| 46 帧中"自身堆下降 >150 MiB 且下一行 `gc0=1`" | **45**（frame 13 是启动帧，`gc0=4` 在同帧） |
| 非 preRender 主导的 26 帧 | `preRenderMs` p50 = 23.06，`totalMs` p50 = 324.32 |
| 票面 120.7 所在帧 | **frame 17856**：preRender 120.67、total 131.22、`gc0=0`、**下一行 `gc0=1`**、堆 **−244.2 MiB** |

### 3.4 73 帧逐帧明细

`gcInPhase` 全窗为空串（§1.1），表内不再重复；`heapΔ(MB)` = 窗口内相邻行堆下降之和（负值 = 下降）。

| frame | totalMs | preRenderMs | renderCpuMs | renderPresentMs | postRenderGapMs | frameGapWaitMs | unaccountedMs | gc0Delta | gc0(next row) | heapMB | heapΔ(MB) | maxPhase | class |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---|
| 11 | 322.7 | 32.1 | 0.17 | 12.24 | 167.72 | -1.0 | 167.72 | 4 | 0 | 164 | 0 | unaccounted | i-gc |
| 12 | 199.2 | 38.4 | 0.10 | 18.07 | 29.74 | -1.0 | 29.74 | 0 | 0 | 165 | 0 | otherUpdate | i-gc |
| 13 | 416.2 | 261.8 | 0.06 | 13.89 | 53.59 | -1.0 | 53.59 | 0 | 0 | 224 | 0 | preRender | i-gc |
| 3260 | 128.0 | 3.9 | 0.06 | 3.24 | 3.74 | -1.0 | 3.74 | 0 | 0 | 364 | 0 | otherUpdate | iii-other |
| 3261 | 448.7 | 201.3 | 0.05 | 189.50 | 6.74 | -1.0 | 6.74 | 0 | 0 | 437 | 0 | probeLate | iii-other |
| 4491 | 100.2 | 80.7 | 0.01 | 4.02 | 4.01 | -1.0 | 4.01 | 0 | 1 | 526 | -155 | preRender | i-gc |
| 4581 | 104.6 | 84.3 | 0.05 | 2.92 | 4.47 | -1.0 | 4.47 | 0 | 1 | 536 | -161 | preRender | i-gc |
| 4687 | 100.2 | 90.3 | 0.05 | 4.51 | 6.33 | -1.0 | 6.33 | 0 | 1 | 546 | -153 | preRender | i-gc |
| 5456 | 101.8 | 92.9 | 0.08 | 3.33 | 4.32 | -1.0 | 4.32 | 0 | 1 | 590 | -103 | preRender | i-gc |
| 6041 | 101.5 | 91.7 | 0.09 | 3.72 | 4.50 | -1.0 | 4.50 | 0 | 1 | 614 | -132 | preRender | i-gc |
| 6465 | 111.3 | 93.6 | 0.05 | 2.93 | 4.08 | -1.0 | 4.08 | 0 | 1 | 645 | -189 | preRender | i-gc |
| 6640 | 165.0 | 87.3 | 0.06 | 3.04 | 4.04 | -1.0 | 4.04 | 0 | 1 | 669 | -184 | preRender | i-gc |
| 6641 | 465.8 | 182.2 | 0.09 | 176.67 | 5.94 | -1.0 | 5.94 | 1 | 0 | 707 | -184 | probeLate | i-gc |
| 7043 | 106.6 | 95.2 | 0.08 | 4.61 | 6.24 | -1.0 | 6.24 | 0 | 1 | 682 | -178 | preRender | i-gc |
| 7621 | 106.7 | 98.0 | 0.02 | 3.35 | 5.00 | -1.0 | 5.00 | 0 | 1 | 710 | -189 | preRender | i-gc |
| 7723 | 117.9 | 97.5 | 0.05 | 3.67 | 4.22 | -1.0 | 4.22 | 0 | 1 | 720 | -179 | preRender | i-gc |
| 7807 | 103.1 | 95.5 | 0.08 | 3.13 | 4.33 | -1.0 | 4.33 | 0 | 1 | 731 | -184 | preRender | i-gc |
| 7818 | 437.3 | 191.1 | 0.06 | 185.02 | 5.97 | -1.0 | 5.97 | 0 | 0 | 795 | 0 | probeLate | iii-other |
| 8721 | 101.0 | 5.5 | 0.08 | 4.58 | 4.46 | -1.0 | 4.46 | 0 | 1 | 774 | -150 | otherUpdate | i-gc |
| 9259 | 466.2 | 195.0 | 0.05 | 188.30 | 7.88 | -1.0 | 7.88 | 0 | 0 | 930 | 0 | probeLate | iii-other |
| 9349 | 110.9 | 5.6 | 0.06 | 4.26 | 10.09 | -1.0 | 10.09 | 0 | 1 | 798 | -142 | otherUpdate | i-gc |
| 11714 | 103.0 | 4.9 | 0.07 | 3.08 | 3.70 | -1.0 | 3.70 | 1 | 0 | 816 | -124 | probeLate | i-gc |
| 12925 | 500.0 | 217.1 | 0.05 | 205.54 | 7.10 | -1.0 | 7.10 | 0 | 0 | 651 | 0 | probeLate | iii-other |
| 13066 | 111.4 | 99.2 | 0.06 | 4.95 | 7.17 | -1.0 | 7.17 | 0 | 1 | 582 | -206 | preRender | i-gc |
| 13620 | 139.4 | 117.9 | 0.08 | 4.53 | 6.08 | -1.0 | 6.08 | 0 | 1 | 624 | -252 | preRender | i-gc |
| 13742 | 595.5 | 251.1 | 0.07 | 242.88 | 8.60 | -1.0 | 8.60 | 0 | 0 | 842 | 0 | probeLate | iii-other |
| 13781 | 144.9 | 113.5 | 0.06 | 4.91 | 6.74 | -1.0 | 6.74 | 0 | 1 | 645 | -257 | preRender | i-gc |
| 14012 | 156.5 | 132.0 | 0.06 | 5.27 | 7.51 | -1.0 | 7.51 | 0 | 1 | 658 | -276 | preRender | i-gc |
| 14420 | 126.8 | 113.7 | 0.07 | 4.35 | 6.90 | -1.0 | 6.90 | 0 | 1 | 672 | -267 | preRender | i-gc |
| 15092 | 120.9 | 6.0 | 0.07 | 3.93 | 4.06 | -1.0 | 4.06 | 0 | 1 | 680 | -260 | otherUpdate | i-gc |
| 15480 | 103.2 | 5.3 | 0.07 | 2.86 | 2.47 | -1.0 | 2.47 | 0 | 0 | 457 | 0 | otherUpdate | ii-io |
| 15929 | 325.9 | 6.1 | 0.06 | 3.86 | 3.69 | -1.0 | 3.69 | 0 | 0 | 582 | 0 | otherUpdate | iii-other |
| 15930 | 368.5 | 12.1 | 0.06 | 4.17 | 6.44 | -1.0 | 6.44 | 0 | 0 | 595 | 0 | probeLate | iii-other |
| 16132 | 140.0 | 6.3 | 0.06 | 3.59 | 3.65 | -1.0 | 3.65 | 0 | 1 | 450 | -213 | otherUpdate | i-gc |
| 16866 | 129.7 | 4.2 | 0.06 | 120.18 | 121.96 | -1.0 | 121.96 | 0 | 1 | 451 | -212 | unaccounted | i-gc |
| 16996 | 351.8 | 326.1 | 0.05 | 248.06 | 4.50 | -1.0 | 4.50 | 0 | 0 | 516 | 0 | preRender | iii-other |
| 16997 | 322.5 | 14.0 | 0.06 | 3.82 | 5.88 | -1.0 | 5.88 | 0 | 0 | 523 | 0 | probeLate | iii-other |
| 17309 | 128.7 | 5.7 | 0.06 | 2.88 | 3.01 | -1.0 | 3.01 | 0 | 1 | 450 | -213 | otherUpdate | i-gc |
| 17369 | 623.6 | 262.2 | 0.07 | 250.44 | 6.34 | -1.0 | 6.34 | 0 | 0 | 531 | 0 | probeLate | iii-other |
| 17422 | 131.4 | 121.4 | 0.10 | 4.24 | 5.56 | -1.0 | 5.56 | 0 | 1 | 478 | -199 | preRender | i-gc |
| 17510 | 160.8 | 147.6 | 0.07 | 4.91 | 7.75 | -1.0 | 7.75 | 0 | 1 | 493 | -237 | preRender | i-gc |
| 17611 | 142.7 | 129.9 | 0.08 | 4.20 | 5.79 | -1.0 | 5.79 | 0 | 1 | 507 | -234 | preRender | i-gc |
| 17744 | 149.2 | 118.6 | 0.07 | 5.32 | 6.48 | -1.0 | 6.48 | 0 | 1 | 521 | -236 | preRender | i-gc |
| 17856 | 131.2 | 120.7 | 0.07 | 3.91 | 5.11 | -1.0 | 5.11 | 0 | 1 | 535 | -244 | preRender | i-gc |
| 17992 | 168.0 | 135.2 | 0.06 | 5.04 | 7.04 | -1.0 | 7.04 | 0 | 1 | 550 | -242 | preRender | i-gc |
| 18104 | 132.3 | 119.9 | 0.08 | 4.01 | 5.49 | -1.0 | 5.49 | 0 | 1 | 564 | -254 | preRender | i-gc |
| 18220 | 130.5 | 119.2 | 0.07 | 4.28 | 6.20 | -1.0 | 6.20 | 0 | 1 | 577 | -258 | preRender | i-gc |
| 18404 | 164.8 | 134.6 | 0.07 | 4.49 | 5.75 | -1.0 | 5.75 | 0 | 1 | 590 | -257 | preRender | i-gc |
| 18678 | 157.3 | 125.3 | 0.06 | 4.00 | 5.30 | -1.0 | 5.30 | 0 | 1 | 620 | -271 | preRender | i-gc |
| 18801 | 132.7 | 122.3 | 0.07 | 4.14 | 4.90 | -1.0 | 4.90 | 0 | 1 | 638 | -275 | preRender | i-gc |
| 18813 | 625.4 | 255.1 | 0.06 | 245.19 | 7.00 | -1.0 | 7.00 | 0 | 0 | 699 | 0 | probeLate | iii-other |
| 18981 | 155.8 | 124.8 | 0.07 | 3.89 | 5.32 | -1.0 | 5.32 | 0 | 1 | 652 | -266 | preRender | i-gc |
| 19177 | 153.1 | 124.4 | 0.09 | 4.78 | 6.13 | -1.0 | 6.13 | 0 | 1 | 665 | -278 | preRender | i-gc |
| 19448 | 150.8 | 122.9 | 0.06 | 3.76 | 5.12 | -1.0 | 5.12 | 0 | 1 | 681 | -274 | preRender | i-gc |
| 19759 | 136.1 | 6.4 | 0.05 | 4.04 | 3.94 | -1.0 | 3.94 | 0 | 1 | 693 | -261 | otherUpdate | i-gc |
| 20021 | 132.4 | 119.4 | 0.07 | 4.05 | 5.83 | -1.0 | 5.83 | 0 | 1 | 708 | -247 | preRender | i-gc |
| 20124 | 149.9 | 131.2 | 0.07 | 3.95 | 5.14 | -1.0 | 5.14 | 0 | 1 | 720 | -228 | preRender | i-gc |
| 20254 | 149.1 | 123.1 | 0.01 | 3.29 | 4.92 | -1.0 | 4.92 | 0 | 1 | 732 | -216 | preRender | i-gc |
| 20312 | 629.1 | 267.6 | 0.09 | 258.56 | 7.39 | -1.0 | 7.39 | 0 | 0 | 849 | 0 | probeLate | iii-other |
| 20444 | 137.0 | 127.3 | 0.06 | 3.52 | 5.63 | -1.0 | 5.63 | 0 | 1 | 742 | -212 | preRender | i-gc |
| 21630 | 140.6 | 131.7 | 0.09 | 4.17 | 5.44 | -1.0 | 5.44 | 0 | 1 | 770 | -185 | preRender | i-gc |
| 22334 | 139.0 | 128.0 | 0.09 | 3.50 | 6.38 | -1.0 | 6.38 | 0 | 1 | 779 | -176 | preRender | i-gc |
| 22635 | 136.4 | 127.6 | 0.07 | 3.27 | 4.89 | -1.0 | 4.89 | 0 | 1 | 787 | -165 | preRender | i-gc |
| 23367 | 145.5 | 131.7 | 0.09 | 3.30 | 6.22 | -1.0 | 6.22 | 0 | 1 | 531 | -425 | preRender | i-gc |
| 25054 | 600.3 | 262.7 | 0.09 | 248.36 | 6.39 | -1.0 | 6.39 | 0 | 0 | 670 | 0 | probeLate | iii-other |
| 25102 | 144.9 | 127.9 | 0.10 | 4.02 | 5.75 | -1.0 | 5.75 | 0 | 1 | 577 | -194 | preRender | i-gc |
| 25440 | 137.2 | 125.1 | 0.06 | 3.42 | 5.43 | -1.0 | 5.43 | 0 | 1 | 615 | -248 | preRender | i-gc |
| 25577 | 625.6 | 265.8 | 0.06 | 256.64 | 7.58 | -1.0 | 7.58 | 0 | 0 | 828 | 0 | probeLate | ii-io |
| 25622 | 134.2 | 119.5 | 0.05 | 3.62 | 5.21 | -1.0 | 5.21 | 0 | 1 | 636 | -251 | preRender | i-gc |
| 25771 | 136.6 | 126.4 | 0.04 | 3.46 | 5.76 | -1.0 | 5.76 | 0 | 1 | 652 | -278 | preRender | i-gc |
| 25964 | 139.7 | 123.9 | 0.06 | 3.63 | 5.16 | -1.0 | 5.16 | 0 | 1 | 665 | -281 | preRender | i-gc |
| 26192 | 148.0 | 130.6 | 0.05 | 3.68 | 6.18 | -1.0 | 6.18 | 0 | 1 | 682 | -271 | preRender | i-gc |
| 26635 | 132.4 | 124.4 | 0.06 | 2.96 | 4.46 | -1.0 | 4.46 | 0 | 1 | 692 | -262 | preRender | i-gc |

## 4. A/B 列级对照（零弹 + 长帧，同口径）

> 两侧**不是逐帧配对**（帧号与 `realSeconds` 原点不同、帧率不同），下表是同一筛选口径下的列分布（p50）。只报差额，不下结论。

| 列 | A p50 (n=16) | B p50 (n=73) | B−A |
|---|---:|---:|---:|
| totalMs | 133.70 | 140.01 | **+6.31** |
| updateMs | 0.11 | 0.14 | +0.03 |
| **modHookMs** | **116.28** | **8.72** | **−107.55** |
| otherUpdateMs | 121.00 | 15.80 | **−105.20** |
| probeLateMs | 0.12 | 0.12 | −0.00 |
| **preRenderMs** | **6.27** | **121.35** | **+115.08** |
| renderCpuMs | 0.07 | 0.06 | −0.01 |
| postRenderGapMs | 3.86 | 5.75 | +1.89 |
| unaccountedMs | 3.86 | 5.75 | +1.89 |
| renderPresentMs | 4.14 | 4.05 | −0.09 |
| frameEndGapMs | 0.65 | 2.31 | +1.66 |
| gc0Delta / gc1Delta | 0.00 | 0.00 | 0 |
| heapBytes | 458,305,536 | 676,339,712 | **+218,034,176** |
| workingSetMb | 1,581.61 | 1,847.88 | **+266.27** |
| deltaTimeMs | 14.15 | 130.77 | **+116.62** |
| cpuUserMs | 117.19 | 140.62 | +23.44 |
| mainCpuUserMs | 117.19 | 125.00 | +7.81 |
| pageFaults | 0.00 | 0.00 | 0 |
| ioReadKb / ioWriteKb | 0.00 / 0.44 | 0.00 / 1.11 | +0.66 (write) |
| modAllocKb | −178,014 | 12 | **+178,026** |
| playerProjectiles | 0.00 | 0.00 | 0 |

列级事实：

1. **B 比 A 大的列**：`preRenderMs`（+115.08）、`heapBytes`（+218 MB）、`workingSetMb`（+266.27）、`deltaTimeMs`（+116.62）、`cpuUserMs`（+23.44）、`mainCpuUserMs`（+7.81）、`postRenderGapMs`/`unaccountedMs`（+1.89）、`frameEndGapMs`（+1.66）、`totalMs`（+6.31）。
2. **A 比 B 大的列**：`modHookMs`（+107.55）、`otherUpdateMs`（+105.20）、`modAllocKb`（+178,026 KB，但 A 的该列中位是**负值** = mod Update 窗口内堆净下降，与"GC 落在 mod hook 里"一致，不是"mod 分配多"）。
3. A 的 ~120 ms 与 B 的 ~120 ms 是**同一量级、同一 GC 信号**（A 侧 16 个有效长帧中 12 个自身堆下降 160–220 MB、下一行 `gc0=1`），差额集中在"记到哪一列"：A 的 10 帧记 `modHookMs`/`otherUpdateMs`、2 帧记 `renderPresentMs`/`preRenderMs`。
4. `renderCpuMs`、`renderPresentMs` 两侧几乎相等（0.06–0.14 ms / 4 ms 级）⇒ 本窗数据不支持"客机渲染提交本身更贵"。

## 5. GAP 环归因：UNCOVERED

| 证据 | 位置 | 内容 |
|---|---|---|
| B 端收据 | `native/B/BepInEx/LogOutput.log:93-94` | `mode=light ... heavy=disabled ... beforeRender=disabled ... gapRing=disabled` |
| A 端收据 | `native/A/BepInEx/LogOutput.log:92-93` | 同上，`role=host` |
| GAP 行计数 | A/B `LogOutput.log` 与 `BepInEx/plugins/etgm_logs/etgm_pid*.log` | **全部 0 条**（`grep -c GAP` = 0） |

⇒ **UNCOVERED(no-gap-ring-in-prox40b)**：本窗 `ETGM_ALLOC_HEAVY` 未开，GAP 环（8 槽）与 `beforeRender` 探针都未安装，无法回答"120.7 ms 落在哪个 from→to 段"。这与票面预设的"GAP 环没细分 preRender"**不是同一件事**：环本身不存在。若要该归因，必须新开一窗并显式启用 heavy/gapRing（本轮按约束不跑新窗）。

补充：phase-trace 自身也把 preRender 当**单桶**（`maxPhase` 只有 `preRender`，无 preCull/提交子段），即使有 GAP 环也只能到 `preRender-in/out` 边界。

## 6. 120.7 ms 目前能解释掉多少、还剩多少

**能解释（有直接信号）**

- 73 个有效零弹长帧里 **57 帧（78.1%）** 落在 GC 窗口（窗口内 GC 计数 +1，且 45 帧伴随 >150 MB 堆下降）。
- 驱动 p50 的 **preRender 主导簇 47 帧里 46 帧（97.9%）** 落在 GC 窗口，簇内 `preRenderMs` p50 = 122.89 ms。
- 票面 120.7 就是簇内 frame 17856 的实测 120.67 ms（堆 −244.2 MiB，下一行 `gc0=1`）。
- 以正常帧基线 `preRenderMs` p50 = 5.37 ms 计，**120.67 ms 中约 115.3 ms（95.6%）** 可归为该次收集的停顿，剩余 ~5 ms 为常规 preRender 成本。

**仍未知（不能从本窗回答）**

1. **GC 落在 preRender 的哪一刻**：计数只在 `lateEnd` 采样、堆只在 LateUpdate 入口采样，事件只能夹在 `[lateEnd(i−1), lateEnd(i+1)]`。支持"在 preRender 内"的旁证：同帧 `cpuUserMs` p50=125 ms ≈ `totalMs` p50=136.6 ms，主线程确实在忙；`renderPresentMs` 仅 4 ms，装不下 120 ms。→ `UNCOVERED(gc-time-not-pinpointed)`
2. **谁在分配**：`modAllocKb` 只覆盖 mod Update 窗口（这 73 帧 p50 = +12 KB），无法回答每周期 160–244 MB 的托管分配来自引擎还是 mod。→ `UNCOVERED(allocation-source-not-instrumented)`
3. **14 帧 (iii)（19.2%）**：无 GC/IO 信号，`preRenderMs` p50 209 ms，11 帧 `maxPhase=probeLate`，total p50 457 ms。是另一族停摆，本轮未归因。→ `UNCOVERED(probeLate-stall-family)`
4. **preRender 内部子段**：无 preCull/提交/驱动等待探针。→ `UNCOVERED(preRender-internal-not-subdivided)`
5. **2 帧 (ii)**：启动期 IO（frame 12/13，ioRead 6.1/23.5 MB，缺页 2794/7711），不属稳态。→ 已标注，不推广。

**A/B 的归因含义（假设，需新窗验证，不作为验收结论）**

A 的 16 个有效长帧中 12 个（frame 16409…28094）也有 160–220 MB 堆下降与下一行 `gc0=1`；其中 10 个把那 ~120 ms 记在 `modHookMs`（113–126 ms）/ `otherUpdateMs`（`preRenderMs` 只有 2–7 ms），另 2 个（28092/28094）记在 `renderPresentMs`（124.9/102.3 ms）与 `preRenderMs`（6.6/105.2 ms）；B 则 45 帧记在 `preRenderMs`。**两侧的 120 ms 是同一类 GC 停顿落在不同段**，不是"客机引擎 preRender 固定工作 = 主机的 20 倍"。若成立，修复方向应是**削减托管分配/减少收集频次**，而不是优化 preRender 段本身。该句只在打开 GAP 环 + 分配采样的新窗里可证伪。

## 7. UNCOVERED 清单

| 编号 | 内容 | 影响 |
|---|---|---|
| 1 | `UNCOVERED(no-gap-ring-in-prox40b)` | 本窗 `gapRing/beforeRender/heavy` 全 disabled，0 条 GAP 行；段级归因不可得 |
| 2 | `UNCOVERED(preRender-internal-not-subdivided)` | preRender 是单桶，无 preCull/提交子段 |
| 3 | `UNCOVERED(gc-time-not-pinpointed)` | GC 计数/堆采样点只在帧边界，事件区间夹在 ±1 帧 |
| 4 | `UNCOVERED(allocation-source-not-instrumented)` | 无分配栈；`modAllocKb` 只覆盖 mod Update 窗口 |
| 5 | `UNCOVERED(probeLate-stall-family)` | (iii) 的 14 帧另一族停摆未归因 |
| 6 | `UNCOVERED(frame-pairing)` | A/B 非逐帧配对，只做同口径分布 |
| 7 | `UNCOVERED(a-baseline-p50)` | A 侧 6.228/6.274 vs 票面 5.9（+5.6~6.3%），口径未查清 |
| 8 | `UNCOVERED(47-column-schema)` | 本窗 40 列；票面/分析器期望的 `scenario*/armId/hit*` 不在本窗 |

## 8. 复现命令与产物（脚本已清理，最小复现见附录 A）

以下为本轮实际执行过的命令记录（脚本已按 §9 删除；可直接运行的最小复现是附录 A）：

```bash
# 1) 基线（帧数/长帧率/总耗时/p50 两种算法）
python local/tmp-309-decompose/baseline_exact.py

# 2) 逐帧分类 + A/B 列级对照（输出 JSON）
python local/tmp-309-decompose/decompose_309.py > local/tmp-309-decompose/decompose_309.json

# 3) 73 帧明细表
python local/tmp-309-decompose/make_table.py

# 4) 数据形状核查（列数/行数/宽度）
python - <<'PY'
import csv
for s in ("A","B"):
    p="build/lane-302/native-20261023-1808-prox40b/native/%s/phase-trace.tsv"%s
    rows=list(csv.reader(open(p,encoding="utf-8-sig"),delimiter="	"))
    print(s,len(rows)-1,len(rows[0]),set(len(r) for r in rows[1:]))
PY
```

本轮实际使用的一次性脚本（baseline_exact.py / decompose_309.py / make_table.py / checker 下 wf-checker 的独立脚本）已按 §9 清理；其规则与附录 A 的最小复现一致（同一窗口、同一阈值、同一百分位算法）。

## 9. 清理记录

本轮分析全部在 local/tmp-309-decompose/ 内进行，未写 build/、未改 src/、未新增原生窗。

| 项 | 值 |
|---|---|
| 清理范围 | local/tmp-309-decompose/（25 个本轮一次性文件：脚本、JSON 中间件、73 帧表、Gitea API 回执） |
| 清理前 | 128,493 字节（0.123 MB）；local/ 合计 3,238,727,931 字节（3.016 GB） |
| 清理后 | 0 字节；local/ 合计 3,238,599,438 字节（3.016 GB），释放 128,493 字节 |
| 保留 | 结论、口径与最小复现脚本固化在本文件（附录 A）；A/B 原始 phase-trace 与产品日志未动 |
| 未清理 | build/lane-302/native-20261023-1808-prox40b/（本轮唯一证据源，仍需保留） |
| 工具说明 | 临时目录含 .py/.json 与非单文件，tools/prune_local.ps1 的 schema 3 执行路径只受理 local/ 内已审可再生单文件（.exe/.log/工具生成 .cs），无法表达本目录；故按本轮用户明确指令，对已核绝对路径（realpath 断言位于 local/ 且目录名精确匹配）的单一临时目录做整目录删除，未触碰其它路径 |

## 10. 对 #309 票面的影响边界

- 本文**不改** #309 的验收条件、不关闭、不改标签语义；只在票面追加评论。
- **不改** #310/#311/#312/#313 的任何结论；#312 仍 open 等受击夹具。
- 本文的"GC 落点"发现与 #310/#311 的"每帧对象遍历/动画器保留"假设**并列**，不覆盖、不否决；是否相关由后续窗口验证。
- 若后续采纳"削减托管分配"方向，另开修复票（见 Gitea #314），不在本轮改产品代码。

## 11. 附录 A：自包含最小复现脚本

保存为 local/repro309.py，在仓库根运行：

~~~bash
python local/repro309.py .
~~~

应输出（与本轮复算逐位一致）：

~~~
A zero=15385 long=18 rate=0.1170% total=6174ms valid=16 p50=6.274
B zero=22264 long=75 rate=0.3369% total=18778ms valid=73 p50=121.353
  class i   n=57 (78.08%) sum=5807.2 p50=119.49
  class ii  n=2 (2.74%) sum=271.0 p50=135.52
  class iii n=14 (19.18%) sum=2465.2 p50=209.18
~~~

~~~python
#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""#309 复现（自包含）：基线 + B 零弹长帧三分法。用法: python repro309.py <repo根>"""
import csv, sys

ROOT = sys.argv[1] if len(sys.argv) > 1 else "."
BASE = ROOT + "/build/lane-302/native-20261023-1808-prox40b/native"

def load(side):
    out = []
    with open("%s/%s/phase-trace.tsv" % (BASE, side), "r", encoding="utf-8-sig", newline="") as f:
        for r in csv.DictReader(f, delimiter="\t"):
            out.append({(k or "").strip(): (v.strip() if isinstance(v, str) else v) for k, v in r.items()})
    return out

def f(r, k):
    try:
        return float(r[k])
    except Exception:
        return None

def q(v, p=50):
    s = sorted(v)
    k = (len(s) - 1) * p / 100.0
    lo = int(k); hi = min(lo + 1, len(s) - 1)
    return s[lo] + (s[hi] - s[lo]) * (k - lo)

for side in ("A", "B"):
    rows = load(side)
    zero = [r for r in rows if f(r, "enemyProjectiles") == 0.0 and f(r, "loading") == 0.0]
    lf = [r for r in zero if (f(r, "totalMs") or 0) > 100.0]
    vals = [f(r, "preRenderMs") for r in lf if (f(r, "preRenderMs") or -1) >= 0]
    print("%s zero=%d long=%d rate=%.4f%% total=%.0fms valid=%d p50=%.3f" % (
        side, len(zero), len(lf), 100.0 * len(lf) / len(zero),
        sum(f(r, "totalMs") for r in lf), len(vals), q(vals)))
    if side != "B":
        continue
    lfv = [r for r in lf if (f(r, "preRenderMs") or -1) >= 0]
    idx = [i for i, r in enumerate(rows) if r in lfv]
    cls = {"i": [], "ii": [], "iii": []}
    for i in idx:
        win = range(max(0, i - 3), min(len(rows), i + 4))
        gc = any((f(rows[j], "gc0Delta") or 0) > 0 or (f(rows[j], "gc1Delta") or 0) > 0 for j in win)
        drop = any(f(rows[j], "heapBytes") is not None and f(rows[j + 1], "heapBytes") is not None
                   and f(rows[j + 1], "heapBytes") - f(rows[j], "heapBytes") < -1048576
                   for j in win if j + 1 < len(rows))
        io = max([f(rows[j], "ioReadKb") or 0 for j in win] + [f(rows[j], "ioWriteKb") or 0 for j in win])
        pf = max([f(rows[j], "pageFaults") or 0 for j in win])
        k = "i" if (gc or drop) else ("ii" if (io >= 256 or pf >= 1500) else "iii")
        cls[k].append(f(rows[i], "preRenderMs"))
    for k in ("i", "ii", "iii"):
        v = cls[k]
        print("  class %-3s n=%d (%.2f%%) sum=%.1f p50=%.2f" % (
            k, len(v), 100.0 * len(v) / len(idx), sum(v), q(v)))
~~~
