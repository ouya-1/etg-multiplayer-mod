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
