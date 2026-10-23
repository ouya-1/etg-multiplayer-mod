# #308 低噪声测量台 预注册（v3）— 2026-10-23

- 票：#308（父 #23）；状态：v3 冻结，官方 N0e/N1e 尚未启动。
- v1：`issue308-bench-prereg-20261023.md`（bdb0996b…）；v2：`issue308-bench-prereg-v2-20261023.md`（6f8787e7…）；v1/v2 结果：`issue308-bench-results-20261023.md`。
- productAcceptance=false；只报告测量，不写产品收益。

## 1. 为什么有 v3（v2 空对照失败，如实记录）

v2（5s 臂、0–10 桶）两个官方空对照都 INCONCLUSIVE：

| 窗 | B0-10 Δ% | B61 Δ% | 95% CI（B0-10） |
|---|---|---|---|
| N0d | −5.54 | −1.60 | [−27.90, +7.27] |
| N1d | −7.21 | +2.57 | [−22.15, +10.94] |

- 61+ 桶点估计 −1.60/+2.57（好），0–10 桶两窗同号偏低 5–7%。
- 现有 N0d/N1d 的逐计数重算显示：0–10 桶内 arm0/arm1 的计数组成不同（8 发附近占比都很高），但按精确计数配对后 Δ 仍随窗漂移（N0d 多数计数 −5…−6%，N1d 混合 +28…−19%）→ 不是单一组成偏差，而是**每窗只有 ~20 段/臂时的段中位数噪声**。
- v2 的 5s 段已是产品允许的最小值；要让单窗点估计进入 ±5%，需要更多段/臂。

## 2. v3 的唯一改动

- 产品 `src/EtgMultiplayerPerfArms.cs`：`MinSeconds` **5 → 1**（`ETGM_PERF_ARM_SECONDS` 1..120；默认与非 1s 行为不变；Tick/ArmAt/Candidate 逻辑不变）。重建后产品 DLL SHA256 = `4a5da4f9f4ba079c83ad67cb3bed2632fea1902599efffb54892a9ad9de40537a`（4,365,312 B；`VerifyPerfArms` 全 PASS，CONFIG arms=2 seconds=1 item=B）。
- 官方臂长 **1s**；场景不变（72 发/波、1s 波间隔、200px、0.4s 到达、7s on/7s off）；分析器不变（段 = armId 连续区间，段长 >=0.6s）。
- 统计量不变：每段每桶 modHookMs 中位数 → 每臂段中位数的中位数 → Δ%；bootstrap 10,000（seed=20261023），CI 只报告；MDE 仍 5%。
- 样本门槛：每臂每桶 **>=80 段** 且 **>=300 帧**（1s 段数量足够；帧数门槛保持）。
- 1s 臂与场景半周期 7s 不整除，臂-相位不锁定；1s 臂也与 mod 的 20Hz/10Hz/1Hz 定时器边界对齐，两臂看到的定时器相位相同。

## 3. 身份（冻结）

| 项 | SHA256 |
|---|---|
| 产品 DLL build/EtgMultiplayerMod.dll | `4a5da4f9f4ba079c83ad67cb3bed2632fea1902599efffb54892a9ad9de40537a` |
| 探针编译 fixture（product 4A5D… + 47 列源码） | `0c0461d0ac410bc81ef24df2069aab52d9317fce4124e8ee762cc4ac88bc6997` |
| tools/analyze_phase_arms.py | 运行前后取 SHA256，写入窗口回执 |

## 4. 运行矩阵

| 窗口 | item | 用途 |
|---|---|---|
| N0e / N1e | none | 空对照；两台都 ZERO_WITHIN_BAND 才算台成立 |
| CAe / CBe | A / B | 候选 A/B（台成立后才用于判定） |
| H | none + hit trace + near 20 | #307，不参与臂判定 |

固定 env：`ETGM_PROJECTILE_APPROACH=1`、`BULLETS=72`、`RADIUS_PX=200`、`SPAWN_SECONDS=1`、`ALT_SECONDS=7`、`SECONDS=0`、`TRAVEL_SECONDS=0.4`、`NEAR_RADIUS_PX=0`、`ETGM_PERF_ARMS=2`、`ETGM_PERF_ARM_SECONDS=1`、`ETGM_PERF_ARM_ITEM=<none|A|B>`、`ETGM_PHASE_TRACE=1`、`ETGM_PHASE_STRIDE=1`、`ETGM_PHASE_ROW_LIMIT=200000`；窗口调用同 v2（3 层、300s 预算、CombatCapture、Full）。

## 5. 状态机（与 v2 相同）

- 表头非 47 列 / 缺列 → `UNCOVERED(header)`；无窗/无效帧 → `NOT_EVALUATED(...)`。
- 任一桶无数据 → `NOT_EVALUATED(no-bucket-data)`；任一样本门槛不满足 → `NOT_EVALUATED(sample-insufficient)`。
- 两桶 |Δ|<5% 且达标 → `ZERO_WITHIN_BAND`；某桶 |Δ|>=5% 且 CI 不含 0 → `OBSERVED_EFFECT`；|Δ|>=5% 且 CI 含 0 → `INCONCLUSIVE`。
- exact-0 仍只作 exploratory（`UNCOVERED(exact-zero-ambient-floor)` 不判整台失败）。

## 6. 候选判定

- 仅当 N0e 与 N1e 都 ZERO_WITHIN_BAND：CAe/CBe 两桶 |Δ|<5% 且达标 → `NOT_DETECTABLE(below-MDE)`；|Δ|>=5% 且 CI 不含 0 → `OBSERVED_EFFECT`；其余 `INCONCLUSIVE`。
- 台不成立 → 候选全部 `NOT_EVALUATED(bench-not-qualified)`。

## 7. 提前写好的诚实结局

1. 好结局：N0e/N1e 均 ZERO_WITHIN_BAND；CAe/CBe 有 |Δ|>=5% 且 CI 不含 0 → 记录可测候选；否则 NOT_DETECTABLE。
2. 第二种结局：N0e/N1e 仍不能同时进 ±5% → 台的分辨率就是 ≳5–10%，候选记 NOT_EVALUATED(bench-not-qualified)；不再为凑 5% 改判据。
3. 场景不足：任一桶 <300 帧/臂 → 该桶 UNCOVERED，失败关闭。
