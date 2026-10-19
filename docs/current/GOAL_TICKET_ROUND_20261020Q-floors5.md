# Q 轮（2026-10-20）：5 层实机推进测试（用户直接要求的一次观察跑测）

## 结论

**5/5 层全部通过**（双端）。这是本项目近 17 次 floor 跑测里第一次在当前候选下把 5 层完整跑通并 PASS：
双端 `done.txt=PASS real play`、`native/result.json status=PASS`、`floorProgression=true / floors=5 / seconds=180`、
两端 `floor-progression.tsv` 各 5 行且 `passed=True`、每层 fingerprint 与 dungeonSha 双端一致、
departures 每端 4 条（floor1–4 全 elevator）、runner 无 REJECTED/TIMEOUT/STALLED、case status
`NATIVE_OBSERVED_REVIEW_REQUIRED`、`remainingGamePids=[]`、残留 EtG=0。

同时：**本轮没有复现 #238 的 live 三连**；游戏层长帧以整堆 GC 为主；客机侧非 GC >250ms 帧经独立复核
归因到**测试探针 LateUpdate**，不是产品/渲染开销（见下），不构成新的产品证据。

## 跑测身份与参数

- 冻结：`build/floors5-freeze-q1-20261020-0050`（json `C74915A6…5760`、md `35C86EDE…358E8`）。
- 产品：`local/issue4-20261019-215218725-4944d2f2/EtgMultiplayerMod.dll` = `9D2FA938…B11CE7`（4006400B，
  源提交 `3e11d87`；跑测时 `src/` 干净，HEAD `fdd976ae`）。**未重建候选、未改产品/夹具。**
- 命令：`pwsh -NoProfile -File tests/test_floor_progression_native.ps1 -ProductPath <候选> -Out build/238-floors5-q1-20261020-0052 -Floors 5 -Seconds 180`
  （FoyerDwell=0、NET 全 0、seed=892748981、TeammateCapture=on；runner 超时由 wrapper 推导为 1080s）。
- 输入 SHA：wrapper `1A783BE6…FD019`、runner `489446F6…E44D`、probe `982C7183…5A4DB`、
  floor driver `8923ACAA…96A89`、arena `CFFE11D1…621E`、build_and_run `D2DC93E5…5174`。

## 结果

- run：`build/238-floors5-q1-20261020-0052`，00:48:10 → 01:03:36，墙钟 **925.8s**（预算 1080s）。
- 每层进入时刻（A）：44.4 / 242.3 / 429.9 / 660.3 / 876.2s；B：33.8 / 237.3 / 425.0 / 655.4 / 872.1s；
  每层 `hostReadyToClientReadyMs` A=33/5678/5807/5779/6616。
- 帧表：A 54525 行（play 53819）、B 43047 行（play 42722）。
- 与旧候选对照：clean5b（旧候选 0459FEF7，同 seed/同参数）**floor1 就失败**（`Combat room did not clear Castle_Whirlydoos`），
  本次同一场景通过并跑到 floor5；clean12b（旧时代 5/5 PASS）的五个 fingerprint 与本次**逐层完全相同**，
  enter 时刻与总墙钟（918s vs 926s）同量级。

## 性能观察（不是验收结论）

- 游戏层长帧以 **GC 同帧** 为主：GC 间隔 p50 A 0.67–0.96s / B 0.91–1.32s，GC pause p50 A 137–161ms / B 146–180ms，
  单层最大 498–698ms（排除 loading 后）。>150ms 帧几乎全部带 gc 增量。
- **客机非 GC >250ms 帧 58 个**（f1–f4 = 10/14/12/22；A 全 run 仅 1 个）——独立复核结论：
  - 形态：40 个簇（22 单帧 + 18 两帧，**没有 ≥3 帧簇**），相邻间隔 p50 0.30s、簇起点间隔 p50 11.0s（不规律，非 6–7s）；
  - 归因：43/58 能对上 `FRAME-SPIKE`，其中 `pluginFrame` p50 17.1ms / max 40.8ms；能对上 `ALLOC-SPIKE` 明细的
    12 帧 **12/12 的 top 都是 `RealPlayProbe.LateUpdate`（222–391ms，p50≈253ms）**，相机 `renderMs` 0.1–0.5ms、
    `presentMs` 3–5ms ⇒ **是测试探针（heartbeat/flush/teammate-capture 路径）的开销，不是产品 phase、不是渲染**；
  - 它们也不是"GC 无关停顿"：58 帧中 **52 帧在 2s 内进入下一次 GC（p50 0.66s）**，帧内 heap 增长 p50 34.6MB / max 85.1MB
    ⇒ 属于"分配→GC 前置帧"。
  - 与历史同款：clean12b（旧候选）B 为 78 帧、A 4 帧，形态同样是"B 多、A 少、两帧为主"。所以**不能据此判客机产品回归**，
    Q1 的总量还低于 clean12b。
- **三连形态**：双端每层严格三连（2.5s 内 ≥3 个 >100ms、≥1 个 >350ms、≥1 个 >200ms、≥2/3 非 GC）**均为 0**；
  无 chain 碰撞行、无 6–7s 周期。旧 clean5b 的 17 个严格三连簇（周期 6.63s、B 独有）**未被复现**。
- 堆：A 314→551MB、B 258→608MB，逐层上升、无尖峰形态。

## 判定与边界

1. 这次是**观察跑测**（用户要求"跑一次看看"），不是 #238 验收基线，也不改变四项验收结论。
2. 5/5 层 PASS 说明当前候选在这条路径上**没有**旧候选 floor1 boss 房清不掉的失败；这是一条正面观察，
   但不等价于"客机卡顿已修"。
3. 客机长帧若要更干净的归因，可用现有开关做 A/B：`-etgm-teammate-capture off` 或 `ETGM_PROBE_CHUNKS=1`
   （本 run 未开，故只能定位到 probe LateUpdate，不细分子块）。
4. #238 保持 open：live 三连仍未复现于当前候选，旧证据（pre-M 本地双开）仍是唯一 REPRODUCED 记录。

## 产物

| 产物 | 路径 / SHA |
| --- | --- |
| run | `build/238-floors5-q1-20261020-0052` |
| D 摘要 | `238-q1-floors5-summary-d.md` `A63055CF…AA1CC6` |
| case-result | `8E21B509…A65C85A` |
| native/result | `0A236DA9…29216` |
| frame-times A/B | `980A8C98…A9034D` / `A9430E7A…FE45B74` |
| C 分层分析 | `local/238-q-c/floors5-analysis.md` `be8d03fd…df35ca` |
| A 读法 | `local/238-q-a/floors5-readmap.md` `0D50106E…DDF97F6` |

清理：run 目录保留 evidence/logs/analysis 后删除 native 副本与 save-backup（数字见提交说明）。
