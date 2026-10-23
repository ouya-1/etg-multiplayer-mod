# #308 低噪声测量台 预注册（v2）— 2026-10-23（修订 1）

- 票：#308（父 #23）；状态：修订 1 冻结，官方 N0d/N1d/CA/CB 尚未启动。
- v1 见 [issue308-bench-prereg-20261023.md](issue308-bench-prereg-20261023.md)，其空对照失败见 §1。
- productAcceptance=false。只报告测量与状态，不据此宣称产品收益。

## 1. v1 空对照失败与 v2 设计依据（如实记录）

v1（SHA256 `bdb0996b…`，修订 1）在 N0b 窗口失败：

| 桶 | arm0 段/帧 | arm1 段/帧 | Δ% | 95% CI | 状态 |
|---|---|---|---|---|---|
| B0（exact 0） | 3 / 298 | 2 / 909 | -6.56% | [-21.12, +4.87] | 样本不足 |
| B61（>=61） | 13 / 4547 | 12 / 4561 | -5.98% | [-23.75, +14.97] | INCONCLUSIVE |

实测原因：真实战斗房间的自然敌人开火把 exact-0 抬到 ~5 发（26,033 有效帧里 exact-0 仅 298/924 帧），exact-0 桶不可得；14s 段/13 段每臂的单窗点估计也不稳。

开发窗（**不作为判定输入**）：
- `pilot-v2a`（ALT=7、72 发/1s、travel 0.4s、arm 5s）：5s 段 23/22 段（B0-10）与 30/27 段（B61），Δ=+3.09% / -0.17%，原始样本充足；这是 v2 形态的来源。
- `null-2`（ALT=14、arm 14s）：本意是相位对齐检查（臂长等于半周期）；实测两个桶在两臂都有样本（B0-10 6/7 段、B61 12/13 段），Δ=-4.24% / -1.69%，ZERO_WITHIN_BAND。说明该窗没有退化成单臂样本，但仍按开发窗处理（不参与判定），因为官方配置固定为 5s 臂（段数更多、同一窗内臂-相位组合更分散）。

## 2. 身份（冻结）

| 项 | SHA256 |
|---|---|
| 产品 DLL build/EtgMultiplayerMod.dll（4,365,312 B） | `8c8c7df87305bad00e95dd1195d2feb5abdd22919e131bdf64a3f01f41f12d4c` |
| tests/RealPlayProjectileApproach.cs | `fcdebd78399fa4dcd29249cf2fceab35beda203aa34626c230ba9da6281eedc4` |
| tests/RealPlayFramePhase.cs（47 列） | `607cc911b1f9b297a0a63c693bb2cd8ac7bacd22ee26ec198b4086e710888b5f` |
| tests/RealPlayHitTrace.cs | `4d0ff36eaa37ccdff44d5cf38295d3ed8772a92f883822f9b763e162c22c42ce` |
| tools/analyze_phase_arms.py | 运行前后各取 SHA256，写入窗口回执 |

## 3. 场景与运行矩阵（官方）

固定 env：

```
ETGM_PHASE_TRACE=1 ETGM_PHASE_STRIDE=1 ETGM_PHASE_ROW_LIMIT=200000
ETGM_PROJECTILE_APPROACH=1
ETGM_PROJECTILE_APPROACH_BULLETS=72
ETGM_PROJECTILE_APPROACH_RADIUS_PX=200
ETGM_PROJECTILE_APPROACH_SPAWN_SECONDS=1
ETGM_PROJECTILE_APPROACH_ALT_SECONDS=7
ETGM_PROJECTILE_APPROACH_SECONDS=0
ETGM_PROJECTILE_APPROACH_TRAVEL_SECONDS=0.4
ETGM_PROJECTILE_APPROACH_NEAR_RADIUS_PX=0
ETGM_PERF_ARMS=2 ETGM_PERF_ARM_SECONDS=5
ETGM_HIT_TRACE=0
```

臂长 5s 与场景半周期 7s 不整除（每 35s 漂移一个 on/off 相位），避免臂-相位锁定。

| 窗口 | item | 用途 |
|---|---|---|
| N0d / N1d | none | 空对照；两台都 ZERO_WITHIN_BAND 才算台成立 |
| CA | A | 候选 A（mesh 扫描 List 复用） |
| CB | B | 候选 B（分包/移除缓冲复用） |
| H（#307） | none + `ETGM_HIT_TRACE=1`、`NEAR_RADIUS_PX=20`、`FIXTURE_HEALTH=5000` | 命中同帧诊断；不参与 #308 臂判定 |

窗口调用：`tests/test_floor_progression_native.ps1 -ProductPath build/EtgMultiplayerMod.dll -Out build/lane-308/native-<id> -Floors 3 -Seconds 300 -CombatCapture -ProbeProfile Full`；单槽串行。

## 4. 分析窗与统计量

- 分析窗起点：首个 `scenarioActive==1 && enemyProjectiles>0` 帧。
- 排除：`loading==1`、`totalMs<0`、`armId<0`。
- 段：`armId` 连续极大区间，段长 >=4s（5s 臂在掉帧/边界的实测段长下限）。
- 桶：`B0-10`（0..10）与 `B61`（>=61）；exact-0 只作 exploratory。
- 每段每桶取 modHookMs 中位数 → 每臂取段中位数的中位数 → Δ% = (arm1-arm0)/arm0*100。
- bootstrap：按段重采样 10,000 次，seed=20261023，95% 百分位区间；区间只报告，不参与 ZERO 点估计判定。
- 样本门槛：每臂每桶 >=20 段且 >=300 帧。
- 分析器：`tools/analyze_phase_arms.py`（v2，自测 8/8 状态机用例通过）。

## 5. 状态机（fail-closed）

- 表头非 47 列 / 缺列 / 行宽不符 → `UNCOVERED(header)`。
- 无分析窗 / 无有效帧 → `NOT_EVALUATED(...)`。
- 任一桶无数据 → `NOT_EVALUATED(no-bucket-data)`。
- 任一样本门槛不满足 → `NOT_EVALUATED(sample-insufficient)`。
- 两桶 |Δ|<5% 且样本达标 → `ZERO_WITHIN_BAND`。
- 某桶 |Δ|>=5% 且 95% CI 不含 0 → `OBSERVED_EFFECT`。
- 某桶 |Δ|>=5% 且 CI 含 0 → `INCONCLUSIVE`。
- 其他 → `NOT_EVALUATED(incomplete)`。
- exact-0 样本不足只记 `UNCOVERED(exact-zero-ambient-floor)`，不作为整台失败。

## 6. 候选判定（#306）

只有 N0d 与 N1d 都 ZERO_WITHIN_BAND 时，CA/CB 才用于候选判定：
- 两桶 |Δ|<5% 且样本达标 → `NOT_DETECTABLE(below-MDE)`（不得写成「无收益」）。
- 某桶 |Δ|>=5% 且 CI 不含 0 → `OBSERVED_EFFECT`（台内测量，不是产品验收）。
- 其余 → `INCONCLUSIVE` / `NOT_EVALUATED`。
- 台不成立 → 候选一律 `NOT_EVALUATED(bench-not-qualified)`。

## 7. 提前写好的诚实结局

1. **好结局**：N0d/N1d 均 ZERO_WITHIN_BAND；CA/CB 在 0–10 或 61+ 桶 |Δ|>=5% 且 CI 不含 0 → 记录可测候选；否则 NOT_DETECTABLE。
2. **第二种结局**：N0d/N1d 不能同时进 ±5% → 台的实测分辨率就是点估计 ±5% 但 CI ~±20%；#306 候选一律 NOT_EVALUATED(bench-not-qualified)，只保留 #307 机制结论。不得把「台定位成功」写成「候选有效」。
3. **场景不足**：任一桶 <300 帧/臂 → 该桶 UNCOVERED，按 §5/§6 失败关闭。

## 8. 记录

- N0c（ALT=14、arm 14s）作为相位对齐开发窗保留（实测 ZERO_WITHIN_BAND，B0-10 Δ=-4.24%、B61 Δ=-1.69%），不参与判定；pilot-v2a（arm 5s，Δ=+3.09% / -0.17%）同为开发窗，不参与判定。
- N0（第一次尝试）因夹具在 bank/prefab 过渡帧抛 NRE 被 runner 判 RUNTIME_EXCEPTION A；夹具已加 try/catch + 只挑有 prefab 的 bank，该窗只作失败证据。
- N0b 为 v1 窗，只用于 §1 的失败记录。