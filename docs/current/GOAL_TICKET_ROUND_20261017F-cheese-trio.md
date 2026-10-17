# 收口进度 F 轮（2026-10-17 21:00–22:00）

本轮领 #61 / #62 / #63 三张三胞胎专项票（同驱动 `RealPlayResourcefulRatCheeseWheelInstance.cs`，同产品身份），逐票独立判定、各自独立回执，不用一张票的结果替代另一张。

## 冻结身份（三票共用）

| 项 | 值 |
|---|---|
| 源码提交（#61/#63 与 #62 的 Motion 部分） | `2e675b28df7b49e9ac06155f4ecb4b8b689921ad` |
| 源码提交（#62 的 Performance 部分） | `fc83e94990a8a591ee5d44a5944b0ba7bd370089` |
| 分支 | `w1-61-63-run` |
| 产品 DLL | `G:\...\etgm-w1-53-obs\local\issue4-20261017-161432310-2593b05b\EtgMultiplayerMod.dll` |
| DLL SHA256 | `73828BD785B9DEA8290179C505A4B8BF80760067C208C0D14E4A2FEC545FAC30` |
| 产品源码提交 | `4d05422341476a75d0aeb92b2f36847719315422` |

## 判定

| 票 | 用例 ID | 贴纸 | 被测身份 | 证据指针 | 结论 |
|---|---|---|---|---|---|
| #61 | `rat-cheese-wedge` | 退回修正 | `fc83e94` | `build/native61-wedge-motion/`；Gitea comment 4645 | 夹具读错字段 |
| #62 | `rat-cheese-wheel-burst` | **卡住了** | `fc83e94` | `build/native62-perf-cheesehp/`；Gitea comment 4641 | 缺业务决定 |
| #63 | `rat-cheese-wheel-pattern` | 退回修正 | `fc83e94` | `build/native63-pattern-motion/`、`build/native63-perf/`；Gitea comment 4648 | 夹具分波索引 |

### #61 退回修正（第一次）

失败点一处：`RealPlayResourcefulRatCheeseWheelInstance.cs:1987` 判定读 `heightOffGroundObserved`，240 条全 false，`heightOffGroundAtSpawn` 保持 `-1f` 默认值、序列化为 0.8。

**产品行为其实是对的**：同一份 JSON 的 `motionRows[].heightOffGround` 已采到真值，八个槽（bankIndex 0–7）首帧高度 12.281 / 11.180 / 10.320 / 11.350 / 12.190 / 13.191 / 14.386 / 12.299，全部落在 `[10+RampHeight, 11+RampHeight)`。原版依据 `decompiled/ResourcefulRatCheeseWheel1.cs:37` 与 `:131`。

其余 13 条断言（八个 bank 键、240 楔块解析 TargetNames、装配 180 + 走火 60、60 个走火反向 180° 且各活满 180 tick、落点最差 0.0468）全绿。

### #62 卡住了

- **Motion（票面默认）通过**：`2e675b2`，`NATIVE_OBSERVED_REVIEW_REQUIRED`、`childExit 0`，两侧 `PASS real play`，A/B `passed True`、`unobserved False`、`uncoveredCount 0`，B 收 321 个副本弹体、`remoteRowsDropped 0`。
- **Performance 卡在夹具自身开销**：A 侧单帧 **18,086 ms**，是 t=80s（测量窗口关闭）**之后唯一的一帧**，落在 `WriteCheeseEvidence()`（`:2394` 同步 `File.WriteAllText`）与 `Barrier("rat-cheese-evidence")`（log 87.02）之间。算术自洽：A JSON 101,550,396 B / 18,086 ms ≈ 5.6 MB/s；B 38,419,805 B / 5,501 ms ≈ 7.0 MB/s。五个 Performance run 全部复现（18.0/18.3/18.4/18.0/19.0 s）。runner `run_real_play_probe.ps1:261-263` 的 15 秒无响应判定必然命中。
- 帧耗时分位数（窗口 t≤80s）：A n=6641 mean 10.07 p50 5.88 p95 17.46 p99 21.79 max 2367.28；B n=5268 mean 14.05 p50 14.88 p95 17.69 p99 26.06 max 5501.46。
- **需要用户决定的**：A 改夹具让写盘不阻塞主线程（推荐）／B 裁定 Performance 对 #62 不适用／C 改 runner 把无响应判定限制在测量窗口内。

### #63 退回修正（第一次）

- **Motion 通过**：`NATIVE_OBSERVED_REVIEW_REQUIRED`、`childExit 0`，3 波 × 4 壁 × 20、12 处连续缺口、tick 350 中心轮、Boss hide/restore 65 tick 全绿；A `uncoveredCount 1`（OnForceEnded 未触发，如实记）。
- **Performance 失败点**：`:2157-2164` 分波只按 `wave` 单键分桶、忽略 `run`。`-Groups 3` 下 720 楔块塌进 3 个桶（每桶 240）而非 9 桶（每桶 80），于是
  `the pattern ran the original 3 waves per cast: 3 observed` False、
  `every observed wave laid out the original four walls of 20: 0 of 3` False、
  `every wall's five misfires were five contiguous bullets: 0 of 12` False。
  原始数据本身规整：`by run {0:240,1:240,2:240}`、`by run/wave` 九个键各 80。Motion 单次施放时同段代码通过，故此前未暴露。
- 帧耗时分位数（窗口 t≤85s）：A n=6382 mean 10.60 p50 6.23 p95 17.42 p99 21.48 max 2497.81；B n=5168 mean 14.83 p50 15.17 p95 19.02 p99 28.66 max 5164.22。
- 附带记录：同一 run 触发 `FRAME_HEARTBEAT_STALLED A`，与 #62 的写盘阻塞同源（A JSON 101,688,499 B），不在 #63 判定内。

## 未覆盖项（三票共同）

- 屏幕震动、实际伤害数值：仍待资源核实（票面原有未覆盖项，本轮未推进）。
- #62 的 Performance 有效收据、#61 的 RampHeight 断言、#63 的分波/分壁断言：均为本轮失败项，已在票面回执写明。

## 已派出的修复

- #61：worktree `etgm-w1-61-63-fix61`（分支 `w1-fix61`，基线 `fc83e94`），把 RampHeight 判定接到真正取到值的字段。
- #63：worktree `etgm-w1-61-63-fix63`（分支 `w1-fix63`，基线 `fc83e94`），分波分桶改为 `(run, wave)` 双键。

两个修复跑完需各开一次原生复测；因实机同时只跑一张，排在其他票之后。

## 进程终态与清理

三次原生 run 均 `remainingGamePids []`，正式存档还原并复核（`changed` 为空）。证据目录保留：`build/native61-wedge-motion`、`build/native62-perf-cheesehp`、`build/native63-pattern-motion`、`build/native63-perf`。

## 同步状态

`multiplayer_mod` main 领先 `origin/main` 3 个提交（`291cce2`、`11888b2`、`371d58c` 一系）。本轮判定只写 Gitea 票面，未改产品源码。
