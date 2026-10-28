# #366 断流保留：竞态修复、队友身体与原生验收（2026-10-29）

#366 验收第 1 条要求在 UDP 延迟/抖动/丢包仿真下做双端原生观察，看三件事：远端角色无回拉、2 秒级断流后客机不冻结、
屏幕内敌人不消失，同时记录 `po=`/`playout=` 读数。本轮在 UiCapture 原生流程里加了一个断流窗口。
第一次实测就发现 10-27 上线的「断流保留敌人副本」规则从未生效，修复后又跑了三轮原生。

## 断流窗口（探针，`tests/RealPlayUiNetCapture.cs`）

- 只在 `ETGM_UINET_OUTAGE_SECONDS>0` 时启用；缺省时第一行就返回，原有流程逐字不变。
- 准备：A 在本房间、客机身体附近生成 3 只原版 BulletMan，停掉行为、设为无敌。
  B 用产品自己的 `LocalGameplayViewport`（反射调用）确认 3 只副本都在屏幕内。
- 断流：A 把产品测试劣化层的出站丢包率临时设为 100%，持续 N 秒，然后恢复原值。
  这相当于主机到客机的整条下行断流。B 在此期间左右移动。
- B 端判据：
  - 副本数和屏内数都不减少；
  - 产品计数 `enemyReplicasHeldInOutage` 有增长；
  - B 本端照常移动；
  - 主机身体在 B 屏幕上一帧都不缺。
- A 端判据：断流期间仍持续收到 B 的姿态，即客机上行没有静音。
- 收尾：恢复后 3 秒内链路和副本都要回来；A 再用原生方式抹除这 3 只敌人。
- 运行方式（仅测试加载，不部署正式插件）：先设环境变量 `ETGM_NET_LATENCY_MS=80`、`ETGM_NET_JITTER_MS=30`、
  `ETGM_NET_LOSS_PCT=2`、`ETGM_NET_SEED=366`、`ETGM_UINET_OUTAGE_SECONDS=4`，再执行
  `tests/run_real_play_probe.ps1 -LaunchGame -UiCapture -FloorCount 2 -RoleCount 2 -NetworkProfile Direct -PrimaryDisplay
  -OutputDirectory <新目录> -ProductPath <候选 EtgMultiplayerMod.dll> -GameDirectory <游戏目录> -TimeoutSeconds 720
  -UserAuthorizedLive -SaveProtectionWaived -HostSaveDirectory <SlotA 复制件 A> -ClientSaveDirectory <SlotA 复制件 B>`。
  传输为回环 UDP。正式存档只做前后哈希审计，四轮均为 0 变化。

## 修前对照：10-27 规则从不触发（native-outage-a）

产品为 main `e762d39a` 原样，只加了探针（DLL `64E8DED1…`）。B 的读数：
`maxSilence=4.01 replicasBefore=62 minDuring=59 minOnScreen=0 heldTicks=0`。
屏幕内 3 只副本全部被销毁，保留分支一次都没走到，runner 判 `PROBE_FAILED`。

原因是一个竞态：

- 10-27 的条件是 `IsClient && sinceLastRx >= 3f`，和副本自己的 3 s 快照超时用的是同一个阈值。
- 敌人快照按 10Hz 在跟踪集合里轮转，单只屏内敌人约每 0.3 s 才刷新一次；姿态和心跳则每帧都到。
- 所以断流开始时，每只敌人的最后一次快照都早于链路的最后一包。
- 它的 3 s 超时触发时，`sinceLastRx` 一定还差一点不到 3 s，于是直接走销毁分支。同阈值比较永远赢不了。

同一时段还有一个问题：客机上的队友身体（`TickGhosts` 的身体对象、`TickPresentation` 的显示）按「姿态 3 s 不新鲜就隐藏」处理，
断流超过 3 s 时主机身体会从客机屏幕上消失，恢复后再弹回来。这是读源码得出的结论，run b 没有测这一项；
加入身体保留之后，run c 和 run d 实测缺帧都是 0。

## 修复（`src/EtgMultiplayerMod.cs`、`src/EtgMultiplayerPlayerPresentation.cs`）

- `ReplicaHeldByOutage(replicaSilence, linkSilence, lastGap, sinceGapEnded)`：
  - 链路静默加 0.5 s 余量（`EnemyOutageHoldSlack`）不小于副本自己的静默时，才保留该副本。
  - 刚结束的那次断流在 1.5 s 恢复宽限内（`EnemyOutageRecoveryGrace`）按「断流时长 + 已恢复时长」计入，
    给快照轮转留出追上来的时间。
  - 链路还活着时就已停更的敌人，照旧销毁。
- `AdvanceDownlinkSilence`（在 `TickSend` 里每帧调用，替换原来的 `sinceLastRx += dt`）：
  - `sinceLastRx` 回落，说明一次断流结束。
  - 只记录时长在 [1 s, PeerTimeout) 内的真实断流。
  - 连接和重连路径会把 `sinceLastRx` 直接置为 999 或 PeerTimeout，这类回落不算断流。
- `EnemyReplicaHeldByOutage`：仅客机生效。
  - `sinceLastRx >= PeerTimeout`（8 s，链路已判掉线；重连路径也置为该值）时，全部副本冻住等恢复，与 10-27 的行为一致。
  - 低于 PeerTimeout 时按上面的规则判断。
- `RemotePoseFresh`：身体对象和显示共用这一条新鲜度规则。
  - 主机端不变，仍是姿态年龄 < 3 s。
  - 客机端在断流能解释姿态静默时保留身体（冻在原地）。
  - 下行静默达到 PeerTimeout 时隐藏身体，不会无限期冻住。

## 离线（`tests/test_outage_hold.ps1 -Mutations`）

测试从产品源码切出：规则本身、两个调用方、每帧记账函数、6 个常量和字段，以及 `EtgMultiplayerSession.cs` 中的 `PeerTimeout`。
`Time`、`Peer`、`IsClient` 用桩代替。测试内容：

- 规则的点检查；
- 4 s 和 2 s 断流的时间线回放；
- 断流前就已丢失的敌人；
- 恢复后不再刷新的敌人；
- 无断流时的普通超时；
- 999 和 PeerTimeout 哨兵；
- 掉线期间的全部冻住；
- 主机行为不变；
- 身体的保留、上限和隐藏。

结果为 **22/0**，10 个变异全部被拒：`same-threshold`（即 10-27 的原形）、`no-slack`、`no-recovery-grace`、
`every-reset-is-a-gap`、`always-hold`、`reconnect-is-a-gap`、`lost-link-not-held`、`host-enemy-held`、
`body-past-peer-timeout`、`host-body-held`。该套件已登记进 `run_real_play_probe.ps1` 的离线清单。

## 原生结果（4 s 下行断流）

| 轮次 | 产品 DLL | 结论 | B 副本 前→最少（屏内最少） | heldTicks | 主机身体缺帧 | B 断流中本端移动 | A 断流中收到 B 姿态 |
|---|---|---|---|---|---|---|---|
| a | `64E8DED1…`（main 原样） | FAIL | 62→59（0） | 0 | 未测 | 487 | 396 |
| b | `41E251F7…`（竞态修复） | PASS | 62→62（3） | 435 | 未测 | 488 | 398 |
| c | `2FE3168E…`（+身体保留） | PASS | 62→62（3） | 375 | 0 | 485 | 390 |
| d | `D91AD85C…`（最终：+PeerTimeout 边界） | **PASS**（232 项 True / 0 项 False） | 62→62（3） | 387 | 0 | 484 | 393 |

run d 恢复后读数为 `replicas=62 sinceLastRx=0.02`，A 端的丢包率已恢复为 2。
四轮正式存档都是 0 变化，进程收尾无残留。

## 播放缓冲读数（同一批运行的 12 s 往返移动窗口，指令换向 13 次）

`on` 表示播放缓冲路径，`off` 表示旧外推路径（`Network/RemotePlayerPlayout` 关闭）。
「回退事件」指运动中出现一段与前后方向相反、持续不到 0.25 s 的反向位移，脚本见 `tests/analyze_motion_backsteps.py`。

| 轮次 | 侧（看谁） | 窗口 | flips | 回退事件（幅度） | speedCv | maxStep | delayMs/lateMs | playout 插值/外推/旧 |
|---|---|---|---|---|---|---|---|---|
| a | A（看客机） | on | 13 | 0 | 0.296 | 0.574 | 106.1/36.5 | 1421/15/0 |
| a | A | off | 14 | 0 | 0.406 | 0.687 | 107.8/38.8 | 0/0/1436 |
| a | B（看主机） | on | 13 | 0 | 0.208 | 0.344 | 203.4/102.9 | 1436/0/0 |
| a | B | off | 14 | 0 | 0.406 | 0.758 | 110.5/38.3 | 0/0/1436 |
| b | A | on | 15 | 1（0.0715 格） | 0.241 | 0.458 | 109.4/39.6 | 1425/11/0 |
| b | B | on | 13 | 0 | 0.272 | 0.446 | 211.2/110.1 | 1436/0/0 |
| c | A | on | 15 | 1（0.0485 格） | 0.257 | 0.532 | 107.9/38.4 | 1416/20/0 |
| c | B | on | 13 | 0 | 0.196 | 0.540 | 216.8/117.2 | 1436/0/0 |
| d | A | on | 15 | 1（0.0409 格） | 0.284 | 0.583 | 105.5/35.7 | 1419/17/0 |
| d | A | off | 14 | 0 | 0.395 | 0.704 | 103.7/35.6 | 0/0/1436 |
| d | B | on | 13 | 0 | 0.195 | 0.270 | 207.0/106.8 | 1436/0/0 |
| d | B | off | 14 | 0 | 0.421 | 0.771 | 112.8/39.6 | 0/0/1436 |

（b、c 的 off 窗口与 a、d 同形：flips 14、回退 0、speedCv 0.400–0.441。）

- **客机看主机**（B，本票主体）：四轮 on 窗口都没有回退，flips 与指令一致（13/13）。
- **主机看客机**（A）：b、c、d 各出现 1 次单帧回退，幅度 0.04–0.07 格（≤1.1 个游戏像素）；a 没有。来源已逐帧对上：
  - 客机自己每个窗口约 3.9 s 处有一帧 73–78 ms 的卡顿（a 3.98 s / b 3.90 s / c 3.96 s / d 3.98 s）。
  - 卡顿期间客机不发包，主机按上一段速度外推（上限 0.1 s）。
  - ETG 的玩家位移以 1/16 格为量子，卡顿帧的位移在下一帧才落到 transform 上（采样依次为 +0.0625、+0.5）。
  - 因此卡顿后第一个样本落在外推位置之后，主机端回退一帧；随后按客机真实采样先慢行，再追上约 0.5 格。
- 判定：原诉求「身体前冲再被拽回」指抖动下的反复回拉；离线反例中，旧路径在 0–80 ms 抖动下有 97/711 帧回退。
  本轮实测里，客机视角为 0；主机视角每 12 s 最多一次不超过 1 像素的单帧修正，而且只在发送端自己卡顿约 75 ms 时出现。
  按「无回拉」验收，这个残留如实记录，不作隐藏。
- 在这一档较温和的劣化下，旧路径同样没有回退。播放缓冲的收益体现在速度均匀度：speedCv 0.20–0.30，旧路径为 0.40–0.44；
  最大单步也更小。
- 客机看主机的播放延迟约 205–217 ms，主机看客机约 105–110 ms：主机下行姿态的迟到量估计在 100 ms 以上，是上行的约 3 倍。
  这一项记为读数，不在本票验收内。
- 断流恢复后，B 的 `po=` 升到 297–300/354–410（延迟夹在 MaxDelay 300 ms），之后按慢降回落
  （run d 依次为 291/196、201/94）。也就是断流后约 2–3 s 内主机身体多滞后约 0.3 s，属于设计内的自适应。
  连接初期的第一条 `po=300/1225…1396` 是时间轴尚未建立时的瞬态。

## 独立核验

- 第一轮（Opus，静态，针对竞态修复和身体规则）：
  - 结论 2–5 confirmed。
  - 结论 1「同阈值比较永远走不到保留」为 unverifiable，原因是推理成立但部分前提（快照包是否都经过 Session.cs:107 的重置）没有读全。
    run a 的 `heldTicks=0` 是直接的原生证据。
  - 指出三条风险，本轮都已处理：
    - (a) 持续断流时冻住没有上限：敌人沿用 10-27 的掉线冻住设计；身体加了 PeerTimeout 上限。
    - (b) 999 哨兵之后的第一个包会被记成一次约 999 s 的断流，误开 1.5 s 宽限：现在 ≥PeerTimeout 的回落不记录。
    - (c) 重连路径把 `sinceLastRx` 置为 PeerTimeout，可能在长断流中把它调低，伪造一次断流结束：现在 ≥PeerTimeout 时全部冻住，且不记录该回落。
- 第二轮（Opus，静态，针对 PeerTimeout 边界这一增量）：5 条结论全部 confirmed。
  - 主机端敌人和身体的行为与基线等价。
  - 客机在 `sinceLastRx ≥ PeerTimeout` 时，未停放的超时副本全部保留。
  - 身体超过 PeerTimeout 必隐藏。
  - 999 和 PeerTimeout 停靠值不会打开宽限，[1 s, 8 s) 的断流仍会记录。
  - 没有其他按不同语义保留的调用点。
  - 边角：若重连停靠和收包发生在同一帧且早于 `TickSend`，停靠前那次真实断流（[1, 8) s）仍会打开 ≤1.5 s 宽限。
    这时记录的是真实断流，不是哨兵值，所以保留不改。
  - 断流期间，其他功能里 1.5 s 的 `lastPacketTime` 新鲜度检查会把冻住的队友位置视为过期。这与「断流中队友位置未知」一致。

## 范围外

- 真实 Steam 和异地网络由 #15 追踪，本票不宣称。
- 票内「未做（后续候选）」几项不属于本票验收：敌人快照的播放缓冲、弹丸时钟偏移重估、Steam 事件类消息的可靠性、客机命中反馈延迟。
