# A 侧 holdFrames 基线容差（#284）

- 状态：**冻结（跑前）**，2026-10-22；作者 lane：minilead-284-a1（#284）；基线 main=origin/main=`32d081b`（epoch32，Rev138）。
- 适用场景：`metalgearrat-laser-hold` A 侧（主机）每轮 hold 窗帧数，Performance/8/90、每 run 8 个 kept/validated invocation。
- 数据记录：`tests/fixtures/holdframes-tolerance/holdframes-baseline-20261022.json`（3 run × 8 值 = 24 值；来源与 SHA256 见文件）。
- 参考判据/反例测试：`tests/holdframes_tolerance.ps1`、`tests/test_holdframes_tolerance.ps1`（tests-only、离线、无 native）。
- 本文件为判据文档。

## 1. 为什么不能再用单 run 的 [min,max]

#281 曾把 r1 的 min(369) 与 #68 R1 的 max(386) 冻结成 per-round [369,386]；#281 r2 的 8 值（363/388 越界）令 C6 FAIL，但 A 侧未改代码——这是**基线抖动误判**。三次 run 的分布统计：

- run 均值 379.125 / 377.625 / 378.125（极差 1.5）；run 中位 381 / 380 / 379（极差 2）。
- 单因素方差：ANOVA F=0.13（F0.95(2,21)=3.47）、Kruskal-Wallis H=0.56（χ²0.95(2)=5.99）、Brown-Forsythe 0.17 ⇒ run 间无可判位移。
- 轮内 sd=6.03；24 值 pooled：min=363、max=388、Q1=375.75、Q3=382、IQR=6.25、mean=378.29、sd=5.80。
- 8 值/run 的次序统计期望极差≈2.85σ≈17 帧；实测 16/13/25 ⇒ 外观「370–386 / 369–382 / 363–388」的差异是采样噪声，不是基线移动。
- 旧 [369,386] 对同分布下一 run 的正态外推误判率≈65%，与 r2 实际击穿一致。

## 2. 冻结容差（C6-HF）

```
band_low  = ceil(pooled_min - 1.5 * pooled_IQR)  = ceil(363 - 9.375)  = 354
band_high = floor(pooled_max + 1.5 * pooled_IQR) = floor(388 + 9.375) = 397
FROZEN BAND = [354, 397]   # k=1.5，派生自冻结记录 24 值；不得事后修改
```

历史回放：R1/r1/r2 全部 8/8 在带内（24/24）；旧 [369,386] r2 FAIL(363,388)、[370,386] r1 FAIL(369)/r2 FAIL、P5–P95 [370,385] 3/3 FAIL（百分位方案被证伪）、Tukey [367,391] r2 FAIL(363)。k=1.0 [356,395] 亦可回放通过，但同分布误判≈1.2%>1%，故不采用。

## 3. 判据与处置

| 条件 | 处置 |
|---|---|
| 8/8 轮 ∈ [354,397] 且 A 侧 src/tests diff=0 | **C6 PASS** |
| 任一轮带外 且 A 侧 src/tests diff=0 | **C6 UNCOVERED（基线抖动）**：保留 8 值原文+越界轮号；不得改带、不得写产品 FAIL |
| 任一轮带外 且 A 侧 src/tests diff≠0 | **C6 FAIL** |
| <3 run 或任一 run≠8 值 | **UNCOVERED（不可冻结/不可用）** |

诊断（只报告，不判 FAIL）：run median∈[376,384]、run mean∈[375,382]、轮内极差≤25。

## 4. 检测力与边界

- 粗包络：均匀整体移位 +10 帧检出≈37%、+14≈80%、+16≈94%；≤±9 帧不可检（正态外推、8 值独立近似）。
- A 侧结构身份仍由既有 A 检查（#68/#281 149 项：laserNodes=112、14/25/350/4 等）与 src/tests diff 承担；本带只做分布一致性 guard。
- 样本仅 n=3 run（票面下限），不能估计 95/95 容差或声称显著性；band 只在观测范围附近外推。
- 记录追加：新 run 只追加；下一轮若换带，必须用新记录在**跑前**重新冻结，旧记录与旧带保留。

## 5. 变更记录

- 2026-10-22：首次冻结 [354,397]（#284）；依据 REPORT-284-A1.md（sha256 `BFB7FCB825F170E8E6A844F8A7722136207AF7450F1913C361584ABBF86B43EF`）与 24 值 fixture；旧单 run 冻结 [369,386] 作废（保留为反例，不删除）。

## 6. a1 重算（2026-10-23，新场景身份）

- 触发：a0 记录 provenance 的 fixture(.cs)（6F5F7C4D…）与 wrapper（A3415DC4…）已被 #282/#283/#287 改到新身份，旧记录不覆盖 a1 run；a1 用新身份实测 3 run×8 值，跑前按 §3 公式冻结 k=1.5，跑后一次性派生（recompute_allowed=1）。
- 身份（a1，实测）：fixture `tests/MetalGearRatLaserInstance.cs` `ab88c2cf…`；wrapper `tests/test_metalgearrat_laser_native.ps1` `8c7acbcd…`；场景 `tests/projectile-instances/metalgearrat-laser-hold.json` `1237dd77…`（未变）；runner `tests/run_real_play_probe.ps1` `5049dc4f…`；probe `tests/RealPlayProbe.cs` `224cedea…`；worktree HEAD=base `c2b77c2`；观测到 origin/main `4cecb67`（仅记录，未并入本树）。记录文件：`tests/fixtures/holdframes-tolerance/holdframes-baseline-20261023.json`（`cff67506…`/9,872B；Test-HoldFramesRecordFrozen Ok=true）。
- 8 值原文（A 侧 invocations[].holdFrames，每 run 8 kept/validated）：

| run | 8 值 | run 均值 | run 中位 |
|---|---|---|---|
| r1 | 379, 372, 378, 374, 380, 374, 364, 368 | 373.625 | 374 |
| r2 | 372, 384, 378, 374, 380, 380, 369, 362 | 374.875 | 376 |
| r3 | 373, 380, 384, 380, 374, 373, 358, 362 | 373.0 | 373.5 |

- pooled derived（helper 计算，n=24）：min=358、max=384、Q1=371.25、Q3=380、IQR=8.75、mean=373.8333、sd=7.0752。
- 新带（k=1.5）：low=ceil(358−1.5×8.75)=ceil(344.875)=**345**；high=floor(384+1.5×8.75)=floor(397.125)=**397** ⇒ **A 侧当前带 = [345,397]**（新身份当前带）。
- 与旧带对照：[354,397] 仅为 a0 历史/反例；Δlow=−9、Δhigh=0，relation=in-envelope（旧带 ⊆ 新带：345≤354 且 397=397；新带下界外扩 9 帧、上界不变，新带不被旧带包含）。
- 双向包含交叉核对：a1 24/24 值也全部落在旧带 [354,397] 内（min 358≥354、max 384≤397）⇒ 24/24 同时满足新旧带；带差异是**变宽与下移并存**：IQR 6.25→8.75、pooled mean 378.29→373.83、三 run 均值 379.13/377.63/378.13 → 373.63/374.88/373.00、run 中位 381/380/379 → 374/376/373.5；A 侧 src/tests 场景 5 文件 diff=0，故记同族基线分布变化，新带按 PREREG 发布。
- 判定不变：**容差由分布得出，不由单次运行收紧**；PASS/UNCOVERED/FAIL 处置仍按 §3 表（越界+diff=0 ⇒ UNCOVERED(基线抖动)、不得改带；越界+diff≠0 ⇒ FAIL；样本不足 ⇒ UNCOVERED(不可用)）。
- 检测力（诊断外推，未实测）：带边界距 min/max 各 13 帧（358−345、397−384）⇒ 整体均匀移位 ≤13 帧不可检、≥14 帧起由单值越界检出；n=3，不能估计 95/95 容差，也不能据此声称显著性。
- 勘误（AM-1，不改写 a0 §2 原文）：a0 §2 中 k=1.0 的 [356,395] 系 IQR=7.0 口径；按本记录 IQR=6.25 实为 [357,394]；冻结带 [354,397] 不受影响。
- 判据落地：新增 `tests/analyze_holdframes_band.ps1`（C6 带判据；band 只从记录派生、内嵌 AM-2 diff 命令/stdout、exit 0/1/3）与 `tests/test_holdframes_band_analyzer.ps1`（五例离线）；对 a1 三个 run 各跑一次 analyzer：3/3 exit 0 / PASS / outside=[]（证据 build/lane-284-a1/a1/hephaestus/analyze/（主树回执；worktree 原始 <wt>/build/lane-284-a1/a1/analyze/））。
- externalMonitoring（实况，AM-9）：r1 UNCOVERED(no-coverage:marker-not-found)；r2/r3 COVERED(fallback，7.938s/3,947 样本/239 帧；11.406s/5,713/437)；classification=diagnostic-instrumented；覆盖帧只作诊断，不进 A3/holdFrames 判据。
- T3 修改使 `tests/test_holdframes_tolerance.ps1` 哈希变化（`1145d71e…`；a0 回执 `52058275…` 成为历史值）；helper `tests/holdframes_tolerance.ps1` 语义冻结未改（`438c86a8…`）。
- provenance 口径（跑后澄清，PREREG-ADDENDUM-B-A1.md sha af8822e4a4eedc62144bae00f0882fe03ba35972ec89c4f25280eefedf7ddc92）：『漂移』只指场景身份 5 文件与 src/**；origin/main 的 docs-only 前进（c2b77c2→4cecb67→c67dd80）只记录、不判 UNCOVERED；跑后实测场景 5 文件哈希与 r1 前完全一致（ab88c2cf…/8c7acbcd…/1237dd77…/5049dc4f…/224cedea…），src diff=0。
- **UNCOVERED（U-X）**：a1 的 3 run 是新带的派生样本（带内自证），不构成「后续 run 不再误判 C6」的证据；该票面条款在下一独立 run 使用新带前保持 UNCOVERED。本段为追加，不改写历史。
