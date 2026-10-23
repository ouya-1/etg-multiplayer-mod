# #308 低噪声测量台 — 结果（2026-10-23）

- 票：#308（父 #23）；相关：#307、#306。
- 预注册 v1：[issue308-bench-prereg-20261023.md](issue308-bench-prereg-20261023.md)（`bdb0996b…`）；v2：[issue308-bench-prereg-v2-20261023.md](issue308-bench-prereg-v2-20261023.md)（`6f8787e7…`）。
- **productAcceptance=false**。下文的「台内测量」不是产品验收，也不构成因果结论。
- 产品二进制全程冻结：`build/EtgMultiplayerMod.dll` SHA256 `8c8c7df87305bad00e95dd1195d2feb5abdd22919e131bdf64a3f01f41f12d4c`（4,365,312 B）。
- 探针 47 列（armId + 4 个命中计数）；分析器：`tools/analyze_phase_arms.py`（v2，自测 8/8 通过）、`tools/analyze_hit_trace.py`（#307）。

## 1. 台是什么（已建成）

- 产品内运行时开关 `src/EtgMultiplayerPerfArms.cs`：`ETGM_PERF_ARMS`（1..4，默认 1）、`ETGM_PERF_ARM_SECONDS`（5..120）、`ETGM_PERF_ARM_ITEM`（none|A|B）；A/B 都只门控 arm 1，arm 0 恒为基线，同一二进制内交替，不跨窗比。
- 帧表新增 `armId` + `hitDamageCalls`/`hitEnemyDieInAir`/`hitEnemyDieInAirNear64`/`hitPostEvents`（47 列；0 是有效读数，-1 才是不可观测）。
- 加压场景：`tests/RealPlayProjectileApproach.cs` 参数化（bullets/radius/spawn/alt/seconds/travel/near-radius）；72 发/波、1s 波间隔、200px 环、0.4s 名义到达、7s on / 7s off。
- 臂 5s 与场景半周期 7s 不整除，避免臂-相位锁定（14s/14s 的相位对齐窗 N0c 也实测两臂都有样本，保留为开发窗）。
- 候选 A（`DiscoverLocalPlayerMeshesArmListReuse`）与候选 B（分包/移除缓冲复用）已在产品 DLL 内（二进制反射 `VerifyPerfArms` 与 `grep` 元数据均通过）。

## 2. 空对照（N0d/N1d）与台的实测分辨率

两个官方空对照窗（item=none，其余 env 相同）：

| 窗口 | 桶 | arm0 段/帧 | arm1 段/帧 | 中位 ms (arm0→arm1) | Δ% | 95% CI | 状态 |
|---|---|---|---|---|---|---|---|
| N0d `native-null-3-20261023-2120` | B0-10 | 18 / 1922 | 19 / 2991 | 0.816 → 0.771 | **-5.54** | [-27.90, +7.27] | INCONCLUSIVE |
| | B61 | 32 / 5142 | 34 / 5131 | 0.924 → 0.909 | -1.60 | [-16.04, +23.61] | |
| N1d `native-null-4-20261023-2126` | B0-10 | 23 / 3030 | 21 / 3403 | 0.832 → 0.772 | **-7.21** | [-22.15, +10.94] | INCONCLUSIVE |
| | B61 | 27 / 3251 | 31 / 3268 | 1.088 → 1.116 | +2.57 | [-15.80, +29.87] | |

- 61+ 桶空对照点估计 -1.60% / +2.57%（好），0–10 桶 -5.54% / -7.21%（偏低，两窗同号）。
- 单窗 95% CI 半宽约 ±17…23%；**5% MDE 的单窗可证伪性不成立**：两窗都判 INCONCLUSIVE，按 v2 §6 台 **未成立（not qualified）**。
- 如实结论：#308 的 61+ 覆盖已解决（每臂 3000–5900 帧），但 0–10 桶存在 ~5–7% 的系统偏移、单窗噪声带 ~±20%；**这台能分辨 ≳20% 的变化，不能分辨 5%**。
- 开发窗（不作判定输入）：pilot-v2a Δ=+3.09% / -0.17%（ZERO_WITHIN_BAND）；N0c（ALT=14、arm 14s）Δ=-4.24% / -1.69%（ZERO_WITHIN_BAND）；v1 N0b（14s 段、exact-0 桶）B61 -5.98%、B0 样本不足。

## 3. 候选（#306）台内测量 — 台未成立，只作 exploratory

按 v2 §6，N0d/N1d 未同时 ZERO_WITHIN_BAND，CA/CB 的结果不能作为候选判定；以下只作原始记录：

| 窗口 | 桶 | arm0 段/帧 | arm1 段/帧 | 中位 ms (arm0→arm1) | Δ% | 95% CI | 状态 |
|---|---|---|---|---|---|---|---|
| CA `native-ca-20261023-2137`（item=A） | B0-10 | 17 / 1998 | 14 / 2227 | 0.794 → 0.833 | +4.85 | [-5.62, +25.10] | INCONCLUSIVE |
| | B61 | 29 / 5643 | 28 / 5936 | 0.801 → 0.884 | +10.36 | [-11.23, +29.06] | |
| CB `native-cb-20261023-2144`（item=B） | B0-10 | 18 / 2127 | 15 / 2659 | 0.822 → 0.880 | +7.06 | [-7.50, +22.35] | INCONCLUSIVE |
| | B61 | 28 / 4177 | 28 / 4722 | 0.910 → 0.961 | +5.58 | [-21.65, +22.80] | |

- 候选 A 的 B61 点估计 +10.4%、候选 B 的 B61 +5.6%，都指向「更慢」，但 CI 均含 0，且与空对照窗间波动（-6%…+3%）同量级 → 不能读成方向性结论。
- 结果标签：`NOT_EVALUATED(bench-not-qualified)`；不得写成「无收益」或「有收益」。

## 4. #307 命中同帧（H 窗）

窗口 H1 `native-h-20261023-2152`：`ETGM_HIT_TRACE=1`，夹具半径 20px、6 发/波、1s 波间隔、7s on/7s off、血量 5000；hit trace `patches=4/4 on=1`。
该窗在 521.5s 时被 runner 判 `PROBE_FAILED(boss-assembly-timeout)`（floor 2 boss 装配 gate，非 RUNTIME_EXCEPTION），所以只分析到失败前的 9,650 个有效帧；这一限制不改变下面的同帧分组结论，但整窗不能记为 PASS。

| 组（near = nearestEnemyProjDistPx < 32px） | 帧数 | totalMs p50 / p95 / mean | modHookMs p50 / p95 | 长帧率 |
|---|---|---|---|---|
| near & 任一命中事件 | 1264 | 35.062 / 64.603 / 105.2 | 0.994 / 15.448 | 4.59% |
| near & 无命中事件 | 1212 | 33.795 / 50.029 / 63.4 | 0.786 / 14.309 | 1.73% |
| 差 | | **+1.267** / +14.57 / +41.8 | **+0.208** / +1.14 | 2.6× |

分计数器（都用 near 组）：
- `hitPostEvents`：有事件 1238 帧 / 无事件 1238 帧；totalMs p50 **35.067 vs 33.814（+1.253）**，modHookMs **0.994 vs 0.788（+0.206）**，长帧率 4.52% vs 1.86%。
- `hitDamageCalls`：near 组内只有 94 帧（<100 门槛）→ `UNCOVERED(insufficient-near-frames-for-counter)`。
- `hitEnemyDieInAir`：21 帧；`hitEnemyDieInAirNear64`：1 帧 → 均 UNCOVERED。

**回答 #307 的单一问题**：<32px 的慢帧与**命中音频事件（Wwise PostEvent）同帧**——near 组内音频事件帧比无事件帧中位慢 1.25ms、长帧率 2.4×、p95 慢 14.6ms；其中 mod 自身只占 0.21ms（约 17%），引擎/音频侧约 1.05ms（83%）。**真正的玩家伤害结算帧在 near 组里只有 94 帧，样本不足，不能判定**；因此不能把 +7–10ms 归因于「客机命中结算」。
按 #307 的规则：机制在引擎侧（音频事件同帧）为主，**记录机制、不修 mod 行为**；mod 侧新增的 4 个逐帧计数保持只读。

H2 复跑 `native-h2-20261023-2203`（半径 8px、6 发/2s、ALT=14、血量 5000）复现同一方向（到 559s 的部分数据，2,377 个 near 帧）：
- near & 任一事件 1106 帧 vs near & 无事件 1271 帧：totalMs p50 35.212 vs 34.079（**+1.133**）、modHook 0.954 vs 0.725（**+0.229**）、长帧率 4.43% vs 2.05%。
- 分计数器：`hitPostEvents` +1.101ms（mod +0.230）；`hitDamageCalls` 55 帧 → 仍 UNCOVERED。
- 与 H1 一致：**音频事件同帧、mod 份额 ~0.23ms/20%、引擎侧 ~0.9ms/80%**，伤害结算帧样本不足。
- H2 最终在 floor 2 被 runner 判 `PROBE_FAILED B: combat-f2-room3`（walk-room-deadline），共 11,465 行；与 H1 相同，按**部分窗**记录，不记为 PASS。两次 H 窗都是「hit trace 开启 + 贴脸弹幕 → 帧率 18–25fps → 探针进度 gate 超时」，不是 RUNTIME_EXCEPTION，数据段完整（47 列、loading 已排除）。

## 5. 结论与诚实边界

1. #308 台**已建成**（同二进制、同场景、只切 arm；47 列；61+ 桶有 3000+ 帧/臂；0–10 桶有 1900+ 帧/臂）。
2. 台**未达到 5% MDE**：单窗空对照 CI 约 ±20%，0–10 桶有 5–7% 偏移；按预注册 §5 两窗均 INCONCLUSIVE，台 not qualified。
3. 因此 #306 候选只能记 `NOT_EVALUATED(bench-not-qualified)`；这是「已定位、分辨率以下」，不是「无收益」。
4. #307 的机制结论单独成立（见 §4），不受台是否 qualified 影响。
5. v1 的 exact-0 桶不可得（自然敌人开火地板 ~5 发），v2 按票面「0–10 弹桶」改为 0–10；exact-0 只作 exploratory 并记 `UNCOVERED(exact-zero-ambient-floor)`。