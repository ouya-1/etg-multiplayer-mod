# #23 客机卡顿复测：GC 节拍与负载无关，复制弹丸每帧成本 ≤1 ms（2026-10-19 14:45–15:20）

冻结身份：`HEAD 9bc5219`，candidate `40ED93A52C72EA0A78B5ebb8599c40d6d1e5358cb338de8cbf4a30fb36694317`
（= 当前 `build/EtgMultiplayerMod.dll`，三个开关默认关）。本轮未改产品源码。

夹具（两轮相同）：`ETGM_HURT_MOVE=1 ETGM_ALLOC_INTERVAL=2` +
`-ProjectileInstance shotgrub-grub-wiggle -ProjectileInstanceArena -ProjectileSeconds 30 -ProjectileCount 6
-ProjectileObservation Performance -ProjectileFrameRate 60 -RoleCount 2 -DifferentCharacters
-ClockSource product -CameraView room -GraphicsBackend native -GraphicsThreading default
-ScreenshotCapture unity -TimeoutSeconds 400`。

| run | 目录 | 差异 | wrapper |
| --- | --- | --- | --- |
| run89 | `build/hurtmove-run89-20261019-1455` | 全部复制体开关关（基线） | `FAIL RUNTIME_EXCEPTION A`（A 日志已 `PASS real play`，与 run58/60/61/62 同一已知收尾假失败） |
| run90 | `build/hurtmove-run90-20261019-1510` | `ETGM_REPLICA_OFF=1` | 夹具判据 `no frame with live bullets` 失败（客机无复制弹丸是预期），窗口数据完整 |

## 1. 逐帧回归：弹丸数对帧耗时的斜率（本轮最有判别力的一条）

数据源 `*/shotgrub-frames.tsv`（每帧 `frameMs` + `worldProjectiles` + `gc0`）。剔除 `gc0` 增加的帧后，
对每端做 `frameMs = a + b × 弹丸数` 最小二乘：

| run | 端 | 帧数 | 弹丸中位/峰值 | a (ms) | b (ms/颗) | 300 颗的代价 |
| --- | --- | --- | --- | --- | --- | --- |
| run82（旧候选 8D71D941） | 主机 A | 1800 | 282 / 552 | 17.47 | **0.007** | 2.1 ms |
| run82 | 客机 B | 1861 | 283 / 512 | 17.22 | **0.002** | 0.6 ms |
| run89（40ED93A5） | 主机 A | 1587 | 368 / 624 | 17.15 | **0.015** | 4.5 ms |
| run89 | 客机 B | 1725 | 388 / 624 | 18.10 | **0.003** | 0.9 ms |
| run90（REPLICA_OFF） | 客机 B | 1906 | 0 / 0 | 17.14 | 0 | — |

结论：**客机每颗复制弹丸每帧约 0.002–0.003 ms**，300 颗在飞也只有 0.6–0.9 ms；
主机原生弹丸的斜率反而更大（0.007–0.015）。复制弹丸的逐帧 CPU 成本不是客机卡顿来源。

## 2. GC 次数不随弹丸负载变化

run82 客机 10 s 窗口（`hookProjCalls/f` → `gc`）：0 颗/帧 0.5–0.8 次/s；304 颗/帧 0.6 次/s；
263 颗/帧 0.5 次/s；338 颗/帧 0.3 次/s。run89/90 窗口同样在 0.5 次/s 左右。
即：客机弹丸分配（前夜测到的≈3 KB/颗/帧，方向性数字）**没有把 GC 次数推高**，
因为 ETG 的 Boehm 收集节拍由堆增长/引擎自身触发，而不是由每帧分配速率线性决定。
这条直接否掉「减分配 → 少卡顿」的因果链。

## 3. 整段 REPLICA_OFF 对照：不超过 1 ms，且被主机对照的 run 间波动淹没

35–70 s 战斗窗口（`local/window_frames.py 35 70`）：

| run | 端 | 帧数 | fps | p50 | p95 | p99 | >60 ms | GC 帧 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| run89 | 主机 A | 1459 | 41.7 | 20.37 | 31.19 | 134.25 | 36 | 15 |
| run89 | 客机 B | 1170 | 33.4 | 17.09 | 30.07 | 117.20 | 34 | 12 |
| run90 | 主机 A | 1680 | 48.0 | 17.25 | 25.64 | 65.77 | 23 | 12 |
| run90 | 客机 B | 1260 | 36.0 | 16.59 | 24.28 | 44.49 | 12 | 11 |

`ETGM_REPLICA_OFF` 只作用于客机，但**主机**的 p99 从 134.25 掉到 65.77、fps 从 41.7 升到 48.0。
主机行为未改而指标翻倍 ⇒ 这一对的 run 间波动大于客机侧的差异，不能把客机 p99 117→44 记成复制体收益。
逐帧回归（第 1 节）才是可用的口径：客机基线 18.10 + 0.003×弹丸，REPLICA_OFF 17.14 + 0，
差值 ≤1 ms，落在同一分布的噪声内。

## 4. 对 #244（批量绘制）的处置

- 前夜 `9bc5219` 设计输入的前提是「复制弹丸的分配/逐帧驱动是客机卡顿主因」。
  本轮两条独立证据（逐帧斜率 ≤1 ms；GC 次数与负载无关；REPLICA_OFF 整段无可分辨收益）不成立。
- 因此 **#244 不作为性能票推进**：即使把 750 个 GameObject 换成一次 mesh，可回收的上限也只有
  ~1 ms/帧与 ~8–14% 堆高水位，属于测量噪声以下。设计文档保留，供将来做视觉统一/状态合并时参考，
  不排期、不实现。
- 客机与主机在 30 s 高负载窗口里同样受 Boehm 整堆回收支配（前夜 `GOAL_TICKET_ROUND_20261019B`
  §4：>100 ms 长帧 100% 伴随 `gc0`+1，124–194 ms），这一点没有变化；
  能改的只有堆高水位（复制体约占 200 MB），不改变收集次数。

## 5. 理想网络下复制弹丸不跳变

用既有轨迹 `build/issue25-native-g180-single-motion-pooling-20261016/native/B/projectile-motion.tsv`
（`phase=late`，48 个被采样的复制弹丸、5311 个相邻帧步）复算：
逐帧实际位移与 `|v|×dt` 的偏差中位数 −0.02…−0.13，最大 0.07；
**跳变（位移 > 3×期望 + 0.5）0 次、方向反转 0 次**。
⇒ 直连（无丢包/无抖动）复现不出用户说的「来回跳动/瞬移」。
用户的跳变症状要在带损伤的网络下才能复现：`run_real_play_probe.ps1` 有 `Delay80`/`Weak80`，
但要求 `-FullRun` 回环 UDP，竞技场夹具用不了。
下一步（未做）：全流程 + `Weak80` + `-etgm-projectile-motion true` 取真实抖动轨迹，再决定
「插值延迟自适应 / 修正速度限幅」是否必要。

## 6. 未验证与清理

- 未验证：真实实机（第二段）本轮未跑；`Weak80` 抖动轨迹未取；#245 的五层走路失败未修。
- 未验证：本轮 run89/90 各只有一次，「主机对照波动」只证明了噪声量级，没有给出置信区间。
- 清理：本轮无删除；新增 run89 224 MB、run90 160 MB，作为当前候选的卡顿基线保留（`build` 21 GB）。
- 口径提醒：所有 `ALLOC-ATTR` 的 KB/f、GB 数是「正增量之和」，GC 负帧被截断（约 1% 帧），
  只能作方向性证据，不能当分配总量。

## 7. 追加（run91）：复制弹丸「冻结 5–9 帧再跳 1 个单位」的直接证据

同夹具、同候选跑 `build/hurtmove-run91-20261019-1600`，只给夹具加了一条只读探针：
每帧 `Time.timeScale < 0.999` 时写 `SHOTGRUB-TIMESCALE frame=… scale=… dt=… brave=…`
（上限 200 行，默认路径不变；A/B 两端日志均 `PASS real play`）。

用 `shotgrub-remote-series.tsv`（每帧每颗复制弹丸的世界坐标）复算：

| 口径 | run89 基线 | run91 复测 | run82（旧候选） |
| --- | --- | --- | --- |
| 采样复制弹丸 / 相邻帧步 | 4332 / 599108 | 4257 / 540041 | 3668 / 520287 |
| 「≥3 帧不动、随后单帧 >0.25」事件 | 9506 | 9859 | 6860 |
| 其中**全程在屏**（用户看得见） | **3744** | **4677** | **3942** |
| 被判定为全复制体同时冻结的帧 | 232 / 1654 | 194 | — |

即：客机每 60 s 有 ~4000 次可见的「停住 → 单帧跳 0.3–1.3 个单位」，约 14% 的采样帧里所有复制弹丸一起不动。

**原因链已确认两条：**

1. **本地 hit-stop**：`Time.timeScale=0` 的帧里 `BraveTime.DeltaTime=0`，而复制体驱动写的是
   `specRigidbody.Velocity = (target - pos) / BraveTime.DeltaTime`（`src/EtgMultiplayerProjectiles.cs:811`），
   分母为 0 时走守门分支 ⇒ 速度直接归零；另一侧插值目标用的是 `Time.unscaledTime`
   （`:797`、`:1152`），真实时间照走。两边时钟不一致 ⇒ 冻结结束后目标已领先，单帧追赶 = 瞬移。
   run91 里 194 个冻结帧有 66 个（34%）能对上 `scale=0` 的 hit-stop 帧，例如 frame 2734–2738
   是 hit-stop，而 id=6 的复制弹丸从 2734 一直停到 2748 才继续。
2. **主机侧冻结**（其余 66%）：主机自己的 hit-stop/卡顿让弹丸坐标不前进，
   但包仍按到达时间进入插值历史 ⇒ 客机侧同样「先停后跳」。
   这条不需要客机 `timeScale=0`，所以探针抓不到。

**下一步（未做，产品改动）**：把复制弹丸的「表现时钟」从 `Time.unscaledTime` 改成随游戏时间推进的
独立时钟，并在本地 hit-stop 期间冻结它；历史样本与查询用同一时钟，配合有界的追赶
（冻结结束后用 ~5–10% 的额外速度把落后的 ~100 ms 平滑追回，而不是单帧瞬移）。
验收就用本节口径：可见 freeze-then-jump 事件数从 ~4000/60 s 降到接近 0，且平均帧耗时、GC 次数不退化。

未验证：主机侧冻结占比只有间接证据（时间戳口径），没有 host 侧 hit-stop 的逐帧记录；
本节没有改动任何产品源码，只加夹具探针。

## 8. 产品改动：复制弹丸表现时钟（`89064f5`）+ 同 DLL A/B

改了三处，都在复制弹丸的插值路径上，没有动伤害/碰撞/权限/数量：

1. `src/EtgMultiplayerProjectileMotion.cs`：历史样本 4 → **8**（同一组固定字段，零逐帧分配）。
   依据：快照间隔中位数 50.8 ms、p90 135.5 ms、最长 503 ms；4 样本只覆盖 ~152 ms，
   而「75 ms 延迟 + p90 抖动」需要 ~210 ms。
2. `src/EtgMultiplayerProjectiles.cs`：新增 `replicaPresentationTime`，按 **`BraveTime.DeltaTime`**
   推进（本地 hit-stop 期间 `DeltaTime=0` ⇒ 时钟停住，不再让真实时间把目标甩到前面），
   并用有界追赶回到 `real - Delay`（正常 1.15 倍、落后 >250 ms 时 2 倍）。
3. 对照开关 `ETGM_REPLICA_LEGACY_CLOCK=1`（默认关）：恢复旧口径，用于同 DLL 的 A/B。

同夹具、同 DLL 家族、只差开关（run92 新口径 DLL `0191D050…`，run93 旧口径 DLL `9E522797…`，
两端日志都有 `REPLICA-CLOCK legacy=1`）：

| 口径（可见 freeze-then-jump） | run92 新时钟 | run93 旧时钟 |
| --- | --- | --- |
| 事件数 | 3205 | 3514 |
| 跳跃幅度 p50 / p90 / p99 / max | **0.44 / 0.80 / 1.25 / 1.53** | 0.99 / 1.63 / 2.12 / **4.77** |
| 采样帧步 | 491466 | 436108 |

对照前两轮旧实现（run89 p90 1.39 / max 2.26，run91 p90 1.33 / max 2.52）：跳跃幅度 p90 约减半、
max 降到 1.5 左右；**事件数没有同比例下降**（3205 vs 3514），说明「弹丸停住」本身还没解决，
只是恢复时的瞬移幅度小了。

帧耗时没有退化（客机 p99 61.15 vs 58.16 ms，GC 27 vs 30，堆峰值 755 vs 724 MB）。

**正常路径回归**：`tests/test_floor_progression_native.ps1 -Floors 2 -Seconds 180` →
`build/flowrun-20261019-1510-clock`：`PROGRESSION PASS floors=2 departures=1`，
两端 `layoutMismatches=0`，native result `PASS`。

未验证：五层全通（#245 走路失败仍未修）、真实实机、长会话；也没证明事件数下降。
下一步：在 8 样本基础上做「样本不足时的有界外推 + 平滑回正」，验收仍是同一口径的事件数。
