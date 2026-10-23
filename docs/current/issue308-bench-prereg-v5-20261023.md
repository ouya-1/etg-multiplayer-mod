# #308 低噪声测量台 预注册（v5）— 2026-10-23

- 票：#308（父 #23）。状态：**v5 冻结**，本文件在任何 v5 native 运行之前写死；运行开始后不改主指标、MDE、桶、样本门槛或统计量。
- 前置：[v1](issue308-bench-prereg-20261023.md)（bdb0996b…）、[v2](issue308-bench-prereg-v2-20261023.md)（6f8787e7…）、[v3](issue308-bench-prereg-v3-20261023.md)（16537e9b…）、[v4](issue308-bench-prereg-v4-20261023.md)（297b1d16…）。**v1–v4 原文不改**。
- productAcceptance=false。v5 只服务于 #309 派生的 #310/#311/#312 三张修复票的**方向判断**；不构成产品验收、不构成「已修复」。

## 1. 为什么新开 v5（只改主指标与 MDE）

- #309 的核心观测是：客机零弹非加载长帧（`totalMs>100ms`）的 `preRenderMs` p50 = **120.7ms**，主机 **5.9ms**；成本落在 **`preRender` 段与引擎侧**（LANE-LEDGER §19.41/§19.50）。
- v1–v4 的主指标 `modHookMs` **只圈插件自己的 Update**（探针 `modHookMs` 列），评 #310/#311/#312 会系统性给出假「无效果」。因此 v5 把主指标换成 `totalMs`/`preRenderMs`/长帧率。
- v4 的 MDE=5% 与实测分辨率不符：v2 空对照 CI ±17–23%，v3 1s 臂只到 78/73 段，v4 未认证（N0f 探针 gate 失败、N0g 低桶 +10.85%/40 段）⇒ 台的真实分辨率 **≈±9–12%**（#308 评论 7092、HANDOFF-20261023:95）。**v5 把 MDE 定为 10%**，不承诺 5%，也不再为 5% 加窗或改判据。

## 2. v5 判据（冻结）

### 2.1 主指标（判词只看主指标）

1. `totalMs` **p50**（非 loading 帧，按桶 B0-10 / B61+；段内取 p50 → 臂内取 p50 → Δ%）。
2. 判词（逐桶）：
   - `|Δ| < 10%` ⇒ `NOT_DETECTABLE(below-MDE)`；
   - `|Δ| ≥ 10%` 且 95% CI 不含 0 ⇒ `OBSERVED(effect)`；
   - `|Δ| ≥ 10%` 且 95% CI 含 0 ⇒ `INCONCLUSIVE`。
3. 两桶合并口径：任一桶 `OBSERVED(effect)` ⇒ 该窗记 `OBSERVED(effect)`（并写明桶）；两桶都 `NOT_DETECTABLE` ⇒ `NOT_DETECTABLE(below-MDE)`；其余 ⇒ `INCONCLUSIVE`/`NOT_EVALUATED`。

### 2.2 必报旁证（不参与判词，但票面必须写）

- `preRenderMs` **p50**（同一段/臂/桶管线；**剔除 `preRenderMs < 0` 的哨兵帧**，剔除数记入 summary 的 `excludedMetricSentinel`）。
- **长帧率**：段内 `totalMs > 50ms` 帧占比（%）；段值 → 臂中位 → Δ%。
- 若主指标与旁证方向相反（一个降一个升），票面必须写明「方向不一致」，不得只引有利的一侧。

### 2.3 样本与台门槛（沿用 v4，不变）

- 臂：`ETGM_PERF_ARMS=2`、`ETGM_PERF_ARM_SECONDS=1`；每窗只带一个候选；`armId` 由探针逐帧记录，`arm 0` 恒基线。
- 段：`armId` 连续段，段长 ≥0.6s 才算合格段；**每桶每臂 ≥60 段且 ≥300 帧**；不满足 ⇒ `NOT_EVALUATED(sample-insufficient)`。
- 可证伪性：任一桶 95% CI 半宽 >12% ⇒ `NOT_EVALUATED(ci-too-wide)`。
- 统计量：段中位数 → 臂中位数 → Δ%；bootstrap 10,000 次、seed 20261023；exact-0 只作 exploratory。
- 分析窗起点：首个同时满足 `scenarioActive=1` 且 `enemyProjectiles>0` 的帧；排除 `loading=1`、`totalMs<0`、`armId<0` 帧（同 v2）。

### 2.4 窗口与场景（沿用 v4，不变）

- 调用：`pwsh -NoProfile -File tests\test_floor_progression_native.ps1 -ProductPath build\EtgMultiplayerMod.dll -Out build\lane-308\native-<ts> -Floors 3 -Seconds 300 -CombatCapture -ProbeProfile Full -TimeoutSeconds 1200`（单槽串行；`-ProductPath` basename 必须是 `EtgMultiplayerMod.dll`）。
- 场景 env：`ETGM_PROJECTILE_APPROACH=1`、`_BULLETS=72`、`_RADIUS_PX=200`、`_SPAWN_SECONDS=1.00`、`_ALT_SECONDS=7`、`_SECONDS=0`、`_NEAR_RADIUS_PX=0`、`_TRAVEL_SECONDS=0.40`；`ETGM_FIXTURE_HEALTH=1000`；帧表 `ETGM_PHASE_TRACE=1`、`ETGM_PHASE_STRIDE=1`、`ETGM_PHASE_ROW_LIMIT=200000`。
- 产品身份：每窗记录 `productSha256` 与字节数。产品非逐字节可重建（deviation `candidate-dll-not-byte-reproducible`），身份以「源 SHA + 大小 + IL 判据」记录；同一判据窗内不得换 DLL。

## 3. 候选槽分配（本轮，避免与 #308 自己的 A/B 候选混淆）

| 票 | `ETGM_PERF_ARM_ITEM` | 候选内容 |
|---|---|---|
| #310 | `C` | `NativeEnemyQuarantine` 每帧 O(1) 渲染哨兵 |
| #311 | `D` | 客机弹丸副本默认不启动 `tk2dSpriteAnimator`（现成开关 `ETGM_REPLICA_NO_ANIMATOR` 的 arm 化） |
| #312 | `E` | 客机弹丸副本跳过 `Projectile.Update`、保留 `specRigidbody` |

- `A`/`B` 仍是 #308 自己的候选（PlayerMeshes 列表复用 / 包体 scratch），**本轮不复用**。
- 基建改动（`src/EtgMultiplayerPerfArms.cs` 支持 C/D/E）默认 `none` 行为不变：`Count=1` 时 `Candidate` 恒 false。
- 每窗只带一个候选；候选以 `PerfArms.Candidate("<字母>")` 门控，arm 0 必须与改动前行为一致（逐路径复核）。

## 4. 分析入口（v5）

```
python tools/analyze_phase_arms.py --run <window> --buckets 0-10,61+ \
  --metric totalMs --mde 10 --min-segments 60 --min-frames 300 \
  --min-segment-seconds 0.6 --max-ci-halfwidth 12 \
  --prereg docs/current/issue308-bench-prereg-v5-20261023.md --out build/lane-308/phase-arms-v5/<id>-totalMs
```
对同一窗再用 `--metric preRenderMs` 与 `--metric longFrameRate` 各跑一次（同参数），三份 summary 一起入证据。分析器默认 `--metric modHookMs` 时行为与 v2/v4 一致（历史回执可复算）。

## 5. 状态与诚实结局

1. 台状态：v4 未认证（`NOT_EVALUATED`）。v5 **不重跑空对照**；所有 v5 判词必须同时带 `bench-unqualified(±9–12%)` 标注，不得把「没测到」写成「没有成本」。
2. 好结局（对票）：某桶 `|Δ|≥10%` 且 CI 不含 0 ⇒ `OBSERVED(effect)`，票按修复推进（仍需可见性/受击回归）。
3. 诚实结局：`NOT_DETECTABLE(below-MDE)` 是**有效产出**——票记录并关闭/收口，不再加窗，不改判据。
4. 样本不足/CI 过宽 ⇒ `NOT_EVALUATED(...)`，票不得据此判「无效」，也不得为凑结论加窗。

## 6. 不写什么

- 不写「无效」、不写「已修复」、不写「台成立」。
- 不把编译通过、离线门通过写成原生通过。
- 不引用已被 §19.50 `CORRECTION(proximity-dose-response)` 否决的「越近越慢 30–40×」。
