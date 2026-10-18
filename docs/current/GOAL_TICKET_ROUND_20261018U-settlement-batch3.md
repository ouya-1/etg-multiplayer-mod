# 票收口 U 轮 — 第 3 批（第 2 个 goal round）

日期：2026-10-18
承接：`GOAL_TICKET_ROUND_20261018U-settlement.md`（第 1 批）、`…-batch2.md`（第 2 批）
冻结身份：源码 `5745a166570e9f0a4e9cd01089573eabec4adfc3`（此后仅 tests/ 变更，产品未变）/ DLL `6243DA76A5A6C0EB96D3671C16236DD42002EE8083DBEFDB0CAF838F822AFBD8`（`local/issue4-20261018-180006467-1e86a86f/`）

## 一、本批已定状态的票

| 票 | 贴纸 | 证据指针 | 结论要点 |
|---|---|---|---|
| **#48** trail-zone-delayed-hit | 退回修正（第 1 次，评论 5060） | `native48-motion-…100047Z`、`native48-perf-…100214Z` | 夹具已修好：A 端 16 项全绿（`created=6 zonesSpawned=42 delayed=42 despawned=42`）。卡在**产品侧缺口**：客机侧没有 `Projectile`（只有幽灵 sprite，`src/EtgMultiplayerPlayerShots.cs:846-856`），`ProjectileSpawnedTrailModifier` 客机永不执行 ⇒ `spawned=0`。 |
| **#52** blue-shotgun-staggered-waves | 退回修正（第 1 次，评论 5061） | `native52-motion-…100400Z`、`native52-perf-…100556Z` | 子 runner 两轴 PASS（A 227/878 项、B 10 项，0 失败），卡在 wrapper:261 客机聚簇上限：实测 `size=9`（跨两个 case 的复制体被并进同一簇）。**附带真实帧耗时尖峰**（见第四节）。 |
| **#59** mineflayer-seeking-mine-convert | 退回修正（第 2 次，评论 5063） | `native59-motion-…100801Z`、`native59-perf-…100927Z(+retry)` | `Destroy` 补丁已修好、探针能跑完：60 tick 直飞、3.5 单位正弦弧（残差 1e-4 量级）、14 单位圆、落地 prefab 身份**全部实测通过**。卡在 kill loop：`aliveAtKillWindow=False` ×9、`ExplodeOnDeath 6 of 9`、击杀源名不对。Performance 轴两次启动期卡死。 |
| **#43** grenade-height-bounce | 退回修正（第 2 次，评论 5065） | `native43-motion-…101155Z`、`native43-perf-…101312Z` | 开火链路已修好（`created=6 heightObserved=True gravityObserved=True`）。卡在弹道形状：`bounces=0 wallBounces=6` —— 6 发全部撞墙，一次落地弹跳都没有；连带 `gravity residual=8.997`、`ended=0 of 6`。 |
| **#46** raiden-multitarget-beam | 退回修正（第 2 次，评论 5074） | `native46-motion-…101803Z`、`native46-perf-…101939Z` | 两轴 `positive=20.0277576446533 / required=24.25 / laneCandidate 9/10`，与上一轮**逐位相同**：改准入表只改了候选枚举（8→10），**运行时房间没换**，仍是 40×30 净空 20.03 < 24.25。 |

## 二、真实帧耗时尖峰（跨票性能证据，供 #23）

本批第一次拿到不是噪声的尖峰（默认负载均为 `-Seconds 45` 量级）：

| 票/轴 | 负载 | A p99 / max | A >100ms | B p99 / max | B >100ms |
|---|---|---|---|---|---|
| #52 Performance | 12 样本、峰值 52 发同活 | **293.60 / 332.50 ms** | **54 / 1963 帧** | **301.72 / 328.11 ms** | **52 / 1890 帧** |
| #52 Motion | 3 样本、峰值 23 发 | 22.31 / 83.73 ms | 0 | 23.64 / 87.72 ms | 0 |
| #59 Motion | `-Groups 1 -Seconds 40` | 22.31 / 110.81 ms | 3 | 31.95 / **518.30 ms** | 5 |

其余各轴 p99 都在 20-32ms、>100ms 为 0，说明尖峰是特定负载形状下的**真实卡顿**，不是测量噪声。

## 三、两条调度纪律（本批实测得到）

1. **探针有全局命名 mutex**：同一时刻只允许一个有控制的探针。并行工作树里跑 options/编译脚本会占用它，原生跑测会被直接拒绝（原文 `Another controlled probe is active.`）。⇒ 跑原生时不得有任何工作树在做 options/编译。
2. **换层卡死要就地重跑**：`FRAME_HEARTBEAT_STALLED` 是产品侧客机 foyer→第 1 层过渡期主线程停住（`lastFrameDeltaMs≈1990-1999ms`、`floorCounter=0 foyer=True`），发生率约 1/4。处置：同一轴最多重试 2 次，卡死不计入票面判负。

## 四、已合入的 `#56` 上游修正

`d9e9c99`（重瞄判据改为"确实复位"的比较，阈值由原版机制推导）与 `4d05422`（"必须命中玩家"只归 #54）此前只在分支 `w56-gap`/`w7-trunk` 上，从未进 main。本批已 cherry-pick 进 main（`7919f74`、`32c200e`）并推送，避免 #56 因为已知夹具假红再被误判。

## 五、已关闭（通过）的票

| 票 | 结局 | 关键读数 |
|---|---|---|
| **#41** robotech-lock-countercurve | **通过 / closed**（评论 5085） | 两轴 A 13+16 项、B 7+7 项，0 失败；`initialFlightObserved/targetLockedObserved/counterCurveBendObserved` 全 True；`created=12`，Performance `peakAlive=7`；p99 20.7-22.0ms、>100ms 0；gc0 1-2。未覆盖：`lockLossObserved=False`（六发均未失锁）。 |
| **#42** tachyon-endpoint-reverse | **通过 / closed**（评论 5089） | 两轴 A 12+12、B 5+5，0 失败；**`endPaths=despawn_out_of_bounds=6`**（`created=6` 全部有真实结束）、`roomRuleInForce=True roomRuleFrames=2773`、`vanished=False`；`measuredEndpointDistance=36.888355255127`；p99 21.0-22.5ms、>100ms 0。未覆盖：room-leave 与碰撞两条结束路径本轮未触发。 |
| **#57** gatlinggull-bigshot-death-ring | **通过 / closed**（评论 5093） | 两轴 A 1130+2961、B 15+15，0 失败；`roundsRun=8 hostCreatedCount=278 ringPhases=8`；`hostIds=264`；客机 `remoteReceived=275`。**真实卡顿**：客机 p99=231.5ms、35 帧 >100ms、max=574.5ms；权威端 20 帧 >100ms、max=320.0ms。未覆盖：禁止派生分支未单独构造。 |

## 六、帧尖峰证据汇总（供 #23 主线）

| 票/轴 | 负载 | A p99/max | A >100ms | B p99/max | B >100ms |
|---|---|---|---|---|---|
| #52 Performance | 12 样本、峰值 52 发 | 293.6 / 332.5 ms | 54 | 301.7 / 328.1 ms | 52 |
| #57 Performance | 8 轮死亡环、278 个权威创建 | 27.2 / 320.0 ms | 20 | **231.5 / 574.5 ms** | **35** |
| #57 Motion | 3 轮死亡环 | 22.1 / 94.8 ms | 0 | 77.1 / 562.6 ms | 8 |
| #59 Motion | 单组地雷 | 22.3 / 110.8 ms | 3 | 32.0 / 518.3 ms | 5 |

其余各轴 p99 均在 20-32ms、>100ms 为 0。⇒ **尖峰集中在"大量子体同时生成/复制"的负载上，且客机侧明显比权威端重**（#57 客机 35 帧 vs 权威 20 帧；#52 两端接近）。

## 七、第二批：再 4 票关闭、7 票退回，以及一条影响所有测量结论的发现

### 已关闭（通过）
| 票 | 结局 | 关键读数 |
|---|---|---|
| **#43** grenade-height-bounce | **通过 / closed**（评论 5117） | 两轴 A 16/B 5 全过；`totalBounces=20`、`wallBounces=6`、`heightResidualMaximum=0.0`、`gravityResidualMaximum=2.35e-07`、六发 `end=HandleDestruction:TileMap`；p99≈21ms、>100ms 0。 |

累计已关闭：**#41、#42、#43、#57**（4 张）。

### 本轮退回（含次数）
| 票 | 次 | 卡点 |
|---|---|---|
| #36 | 3 | Performance 轴**已全绿**（A 652/0、64 波 320 发、峰值 181、loadFrames=5289）；Motion 剩 `teleports=1 stalls=76~83` 与 4 条 lane（excursion 仍比 lane 长 0.9~1.3） |
| #46 | 3 | 场地已修好（`positive=39 > required=24.25`、`laneCandidate=0/1`）；剩 `unbound=2`、`changes=0`、光束未退场、`rowsDropped=1284` |
| #59 | 3 | Performance 首次拿到读数；`ExplodeOnDeath` 移除 0/9、4/9、5/9，击杀源名不对，客机 16 窗口只有 2 个含活弹 |
| #37 | 2 | Performance 首次拿到读数；`peakAlive=1 < floor=2`，load level 2/3 并发没保持 |
| #44 | 1 | 只剩 `vfx=0` 一条（`created=2`、其余全过） |
| #45 | 1 | 两轴 `created=0`（蓄力模块需按 ChargeTime 0.25s 真实按住） |
| #48 | 1 | 产品缺口：客机无 `Projectile`，`ProjectileSpawnedTrailModifier` 客机永不执行 |
| #51 | 1 | wiggle 波形残差 0.05~1.48；客机少收 6/280 个 host id |
| #52 | 1 | 客机聚簇拒收（已改按波次分段） |
| #56 | 1 | 判据全绿但缺票面第 1 条要求的隐藏窗口/VFX/剩余寿命（已补） |
| #60 | 1 | 原版脚本未走到最后一对 double ring；客机到达帧恒 0 |
| #66 / #67 | 1 / 1 | 火箭从不命中玩家、A 端 id 上限每轮差 1、B 端 0 轮 |
| #81 | 1 | A 端没生成真正的 boss actor，12 条由其派生 |

### **关键发现：此前所有「FRAME_HEARTBEAT_STALLED」都是看门狗门槛误判**

跑测目录里的 `player.log`（Unity 侧）有 `FRAME-STATS` 行。把被判定卡死的运行逐个翻出来后：

| 票/轴 | 口径 | 客机最长单帧 |
|---|---|---|
| #37 Performance | 心跳 20s / Responding 15s | **1709.17ms**（本来就不该判死） |
| #59 Performance | 同上 | 21062.79ms |
| #59 Performance | 45s / 45s | **45610.68ms** |
| #59 Performance | **90s / 90s 且不并行编译** | **1573.71ms** |

同一张票、同一候选，唯一变量是"同时有几个 csc 编译进程在抢 CPU"。⇒ 客机是在**主线程上同步生成整层**，机器被占满时单帧可拖到 21~46 秒；探针两道看门狗（心跳 20 秒、`Process.Responding` 15 秒）比它短，于是运行在加载完成前就被判死。

处置：`tests/run_real_play_probe.ps1` 两道门统一放宽到 **90 秒**，慢加载改由 `FRAME-STATS` 的 `maxMs` 如实记录。**这条更正使 #37、#59 的 Performance 轴从「无读数」变为「有读数」**，且那几次卡死不计入票面失败次数。

调度纪律补充：**跑原生时不得并行任何编译**。

## 八、换层加载优化（票 #237，用户新需求）

用户明确：「改加载是新需求，和卡住没关系」。

已合入第一步：客机换层请求不再被 `ClientDelayedFloorGuard` 静默丢弃，改为**有界记账（3 槽，同类只留最新 1 条）+ 在 follow 装载的两个消费点重放**，并带 `FLOOR-DEFERRED*` 有界日志。反证同时记入票内：卡死样本里 `sessionStarted=False`，旧 guard 当时并未阻挡，所以该改动**不是**卡死的原因。

下一步（进行中）：**描述符前移 + 两端并行生成**——在"目的地与种子已确定、主机尚未开始加载"时即广播 `MsgFloorDescriptor`，使客机与主机同时生成；布局一致性屏障（`MsgFloorReady` 布局指纹）保持不变；新增 `FLOOR-TIMING` 日志用于量出"客机开始加载 − 主机开始加载"的重叠时长。
