# 票收口 U 轮 — 第 2 批（接续第 1 批：本批再定 6 张 + 1 张卡住了）

日期：2026-10-18（同一会话）
承接：`GOAL_TICKET_ROUND_20261018U-settlement.md`（第 1 批 #37/#40/#57/#41/#59）

## 一、本批已定状态的票

| 票 | 贴纸 | 冻结身份 | 证据指针 | 结论要点 |
|---|---|---|---|---|
| **#42** tachyon-endpoint-reverse | **退回修正**（第 1 次，评论 5029） | `fea18e3` / `EDCB490C…397D` | `build/native42-motion-20261018-093115Z`、`-perf-…093245Z` | 上轮四处修正已生效（`created=6 unbound=0`、`worldId 1..6`、客机观测 6 个 id、`measuredEndpointDistance=36.888`），两轴同卡在终止归因：`ended=0 of 6`、`roomLeft=0`。 |
| **#36** red-shotgun-spread | **退回修正**（第 1 次，评论 5034） | `a9d5cac` / `3FE5036C…989E7` | `build/native36-motion-20261018-093525Z`、`-perf-…093637Z` | Motion = `FRAME_HEARTBEAT_STALLED B`（无 peer 证据）；Performance = A `ended=3005/3030`、`captured=3030/320 still alive=175`、`requestedVolleys=0` 而 `volleysDispatched=606`、B `client observed exactly 0 replica world IDs got=3030`（判据方向写反）。`loadFrames=0`，无性能数据。 |
| **#43** grenade-height-bounce | **退回修正**（第 1 次，评论 5036） | `a9d5cac` / `3FE5036C…989E7` | `build/native43-motion-20261018-093906Z`、`-perf-…094032Z` | 两轴 `dispatched=6` 而 **`created=0`**：引擎没创建出任何可识别榴弹，高度/重力/落地判据全归零；配置值 `gravity=-10 airtime=0.4472 startingHeight=1` 正常。 |
| **#46** raiden-multitarget-beam | **退回修正**（第 1 次，评论 5037） | `a9d5cac` / `3FE5036C…989E7` | `build/native46-motion-20261018-094226Z`、`-perf-…094331Z`；驱动哈希 `RealPlayRaidenBeamInstance.cs=1F2D00DC…` | 两轴同一条 `InstanceFatal`：`beamReach=22.25` 但 `requiredClearance=24.25`、8 条 lane 实测最好 `positiveClearance=14.731` ⇒ 一发光束都没发出去（`dispatched=0`）。 |
| **#47** black-hole-base-field | **退回修正**（第 1 次，评论 5042） | `a9d5cac` / `3FE5036C…989E7` | `build/native47-motion-20261018-094744Z`、`-perf-…094852Z`；驱动哈希 `RealPlayBlackHoleInstance.cs=B7B418B9…` | Performance = A 端 `created=0`（8 条能力判据全归零，而 `IsCharging` 与 press/charge/release 都真实）；Motion = 启动期卡死，无读数。 |
| **#40** input-guided-owner-aim | **卡住了**（评论 5039，标签已贴；退回历史：3851／4856／5012 共 3 次，本次为第 4 次不通过） | `a9d5cac` / `3FE5036C…989E7`；驱动哈希 `RealPlayInputGuidedInstance.cs=1C883936…` | `build/native40-motion-20261018-094458Z`、`-perf-…094627Z` | 本轮**修好了结束归因**（`ended=6 of 6` 已为 true），剩下两处：①Motion 新加的隔离 aim 绑定按 `AimRight/AimLeft/AimUp/AimDown`（无空格）找动作，引擎真名是 `Aim Left/Aim Right/Aim Up/Aim Down`（有空格）⇒ `aimSourceReads=0 misses=820 aimBindingsIsolated=False`；②Performance 轴 `FRAME_HEARTBEAT_STALLED A`。按"最多退回三次"口径停手。 |
| **#57** gatlinggull-bigshot-death-ring | 状态不变（仍为第 1 次退回，评论 5013）；本轮重跑作废 | `a9d5cac` / `3FE5036C…989E7` | 重跑目录 `build/native57-motion-20261018-095018Z`、`-perf-…095118Z` | 两轴都在启动期 `FRAME_HEARTBEAT_STALLED`（`WAIT native floor 1`），**不计为产品判据**；上一轮基于真实读数的退回意见继续有效。 |

## 二、本轮提交（origin/main，全部 test-only，src/ 零改动）

```
6a75468 fix(#48 #52 #59): 尾迹区域夹具改走玩家弹通道并按引擎克隆名匹配；蓝霰弹 large 样本改用活体读数验证真实位移与 aim 源；MineFlayer Destroy 补丁按真实参数名 obj 绑定、Performance 改为一窗一个完整样本 refs #48 refs #52 refs #59
c4742da docs: U 轮第 1 批（#37/#40/#57/#41/#59 …）
a9d5cac fix(#40 #47 #57): input-guided 夹具接通 gamepad aim 源并把结束归因挪到 OnDestruction；black hole 夹具改走玩家弹通道并按成员收窄；GatlingGull 包装改为对权威端真实 id 全集比较 refs #40 refs #47 refs #57
093ee39 fix(#37): 回旋弹 Performance 轴改为逐级真实重叠负载（1/2/3 并发、目标数逐级增加）… refs #37
e2e673d fix(#41): Robotech 初始直飞改在 Start postfix 与首帧 Update prefix 读取，UNCOVERED 不再当通过 … refs #41
442c966 fix(#42): 补齐四条真实结束路径观测（DieInAir/HandleDestruction/SpawnManager.Despawn 与逐帧 room-leave 谓词）… refs #42
```

## 三、跨票阻塞：启动期 `FRAME_HEARTBEAT_STALLED`（本轮 12 次原生跑测里 5 次）

原始形状完全一致（native-runner 实测汇总）：
- 卡死的一端都停在 `<t> CHECK True native entrance registered` → `<t> WAIT native floor 1`；
- A 端每次都打印 `SAVE-INPUT runs=1045`，B 端每次 `runs=0`；
- `stall-threads.tsv` 里 **122-124 条线程全部处于 Wait**，最忙的那条也是 `Wait/UserRequest`（不是 Running）；`stall-threads.tsv` 没有栈帧，只有线程状态；
- 卡死端 `player.log` 尾部仍有 PROFILE 行 ⇒ 进程活着还在跑帧，**卡住的是"进第 1 层"这一步，不是游戏崩了**；
- 时间上与并行修正方的 csc 全量编译/文件写入峰值重合（5 次里 4 次贴着写入峰值），但有明确反例（`#43`、`#47` Performance 紧跟写入峰值之后也跑完了）⇒ **相关但未证因果**。

操作结论（写入下一轮纪律）：**跑原生时不要让修正方同时做全量 csc 编译**；一次只跑一票、跑前确认没有并行编译任务。这一条比调大看门狗更接近根因。


## 三补、启动期卡死的定论（跨票证据分析，只读，未改产品）

由同一下载证据在 3 次卡死（`native36` B 端、`native40` A 端、`native47` A 端）上得到的结论：

| 项 | 事实 |
|---|---|
| 等待打印点 | `tests/RealPlayProbe.cs:557`（`Wait` 内 `Log("WAIT "+label)`），调用点 `:833-843` |
| 等待判据 | 10 条 AND（sessionStarted / 层计数==1 / !IsFoyer / !IsLoadingLevel / PrimaryPlayer / Dungeon.data / CurrentRoom / !IsInputOverridden / !IsFalling / `NativeFloorReady`） |
| 探针预算 | `:566` 150 秒，**非阻塞**（`:576` 每帧 `yield return null`） |
| 心跳写出点 | `:252-258` 在 **LateUpdate**，1 Hz 写 `Time.frameCount` ⇒ 心跳跟帧走，与探针是否在 Wait 无关 |
| `FRAME_HEARTBEAT_STALLED` | `tests/run_real_play_probe.ps1:315-320`：心跳文件 LastWriteTimeUtc 距今 ≥ 20 秒 |

三条互斥解释的判决：
1. **不是探针挡住换层**：Wait 每帧 yield，唯一调用的产品函数是纯读 predicate。
2. **不是两端抢同一次换层**：每次只有一端停帧，另一端在同一次 run 里持续出帧到 dump 时刻。
3. **是主线程在换层期间卡死**：卡死端最后一帧耗时 ~2.0 秒后零帧；心跳与 `frame-times.tsv` mtime 相同（ms 级）⇒ `WAIT native floor 1` 只是它最后一条能写的日志，是卡死的**后果**不是原因。
   - `native36` 的 B 端连楼层描述符都没收到（`FLOOR-TRANSITION` 行数 0，健康客机 7 行）；
   - `native40/47` 的 A 端最后实质日志是 `Checkpoint barrier started: destination=tt_castle players=2`（`src/EtgMultiplayerCheckpointTransfer.cs:262`），之后没有 `Host world ready`（`src/EtgMultiplayerFloors.cs:700`）。
   - **不是** #78 的 0 倍时标冻结（去抖救援客机自报已跑，且 timeScale=0 不会让帧表停走）。

因此这是**产品侧跨票缺陷**（客机 foyer→第 1 层过渡期主循环间歇停住），不是任何一张票的夹具缺陷，`tests/` 内无法修。建议单独开票承接，并在其修好之前把"实机一次只跑一票、跑时不做并行全量 csc 编译"作为操作纪律。

已落地的诊断增强（判据与 20 秒规则一行未改）：
- `tests/RealPlayProbe.cs:555-579`：`Wait` 每 5 秒从等待协程内部打印 `WAIT-PROGRESS <label> elapsed=frames=budget=<detail>`；
- `:598-615` `FloorWaitDetail` 逐项打印 10 条判据；`:588-624` 屏障等待打印缺哪个 peer 的 `.ok`；
- `tests/run_real_play_probe.ps1:242-274` `Get-ProbeStallDetail`，`:317` 在同一个 `FRAME_HEARTBEAT_STALLED <role>` 标签后追加 `heartbeatStale/frame/lastFrameSeconds/lastFrameDeltaMs/lastFrameLastLoading/lastProbe`。

## 三补二、`stall-threads.tsv` 的读法（避免重复踩坑）

`tests/ProbeFailureDump.cs:44-63` 只写 threadId/state/waitReason/cpuMs，**没有任何栈帧**；而且健康端（`native36` 的 A 端，dump 前 0.5 秒还在出帧）与卡死端形状相同（主线程 `Wait/UserRequest`）。⇒ **该文件既不能定函数也不能判卡死**；`stall.dmp` 只有 ThreadInfo（0x1000），本机无 cdb/windbg，取不到托管栈。

## 四、并行审计结论（只读，未改文件）— 下一轮的待修清单

| 票 | 需先修 | 关键缺陷（文件:行号） |
|---|---|---|
| **#51** shotgrub-grub-wiggle | 4 处 | wrapper `:170-171`/`:175-208` 在 `bullets[].children[]` 上读只有 `bullets[]` 才有的键；驱动 `:42`+`:1327-1345` `ShotgrubMaxRounds=4` 但票面要 8 组；轮次阻塞串行（`:1328-1336`）不成重叠压力。 |
| **#56** purple-wizard-rogue-teleport | 3 处 | `purpleWizardUncovered` 不参与 passed（驱动 `:1660-1686`、wrapper `:73-91`）⇒ Motion 假通过；`PurpleWizardValidateRogue` 只在 Motion 调用（`:1729`）⇒ Performance 假通过；8 组串行约 66s 超出用例 20s 窗。 |
| **#60** tanktreader-area-denial-emitter | 2 处 | wrapper `:148-159`/`:173`/`:203-216` 从 `runs[].bullets[]` 读只在 `runs[].parent` 里的相位时钟（`[int]$null=0`）⇒ 两轴都抛；`:281` `hostParentIds.Count -ne 1` 与 Performance 的 8 个父弹冲突。 |
| **#66** dragun-rocket1-burst | 4 处 | `:447` `spawnTick=bullet.Tick` 在 `OnBulletSpawned` 读，恒 0 ⇒ 两轴必假；`:1731/:1733` SpeedChangingBullet 首个采样就已变档 ⇒ Motion 83 发必失败；`:1310` 峰值只发布不判读 + 轮次串行 ⇒ Performance 无压力判定；`:2129` bank 键写死常量 ⇒ 门禁空转。 |
| **#67** dragun-rocket1-shrapnel | 4 处 | 同 `:447`；`:536/:1885/:1931` 横向项符号取反（`perp=(-sinθ,cosθ)` vs `DegreesToVector(θ-90)`）⇒ Motion 两条残差判据必假；wrapper `:142` 机动 tick 收 0..9 而合法区间 2..10；`:1310` 同 #66。 |
| **#81** bossintro-blobulord | 11 处 | 大量标志只声明从未赋值（`:271/:272/:273/:274/:261/:905/:2058`）⇒ wrapper 直接抛；crawler 通道整体未接线（`:235/:242/:788/:1936/:1972`）；wrapper `:173` `clientPhaseSeen -lt 0` 恒真无门禁；`:528` 活体敌人计数用永不清空的字段。 |

## 五、已验证但尚未跑测的修正（已提交，等下一次原生）

| 票 | 修了什么 | 提交 |
|---|---|---|
| #37 | Performance 改逐级真实重叠负载（1/2/3 并发），峰值与返还段误差成为收尾判据；修掉 synergy 死判据 | `093ee39` |
| #41 | 初始直飞改在 Start postfix + 首帧 Update prefix 读取；UNCOVERED 不再当通过 | `e2e673d` |
| #42 | 四条真实结束路径（DieInAir / HandleDestruction / SpawnManager.Despawn / 逐帧 room-leave 谓词）；`ended==created && vanished==0` | `442c966` |
| #48 | 尾迹区域改走玩家弹通道 + 引擎克隆名匹配；`rows==zonesSpawned` 收紧 | `6a75468` |
| #52 | 蓝霰弹 large 样本改活体读数（hitbox 中心 staging、aim 源清 OverrideTarget、warp 同帧回读），新增 4 条前置判据 | `6a75468` |
| #59 | MineFlayer `Destroy` 补丁按真实参数名 `obj` 绑定；Performance 改一窗一样本共 16 窗 | `6a75468` |

## 六、清理（原计划）

- 原生证据目录：本批新增 12 个（`native36/40/41/42/43/46/47/57` × 两轴），各 43-53MB，**全部保留**（每张票的评论里都引用了具体路径）。
- `local/ttmp/`：本轮临时回执（票面抓取、评论体、patch、open 票分页）可再生产物，轮末由 `tools/prune_local.ps1` 统一处理。
- worktree：本会话新建 `etgm-r1-37/40/47/48/52/57/59`、`etgm-r2-41b/42b/36b/43/46`、`etgm-r3-36/stall`；修正方已完成的保留到对应票重跑完成后再删。
- `build/`：修正方各自的离线编译目录已由其自行删除（多份回执写"归零"）；跑测目录未动。

## 六补、本轮实际清理记录（清理前后占用）

| 项 | 处理 | 结果 |
|---|---|---|
| 本会话新建的 13 个 worktree（`etgm-r1-37/40/47/48/52/57/59`、`etgm-r2-41b/42b/43/46`、`etgm-r3-36/stall`） | 逐路径核对后 `git worktree remove --force`（其改动已全部 rebase 进主树并提交）+ `git worktree prune` | **121 → 108** 个 worktree。保留的 108 个是此前轮次遗留，未逐个审查归属，本轮不动 |
| 主工作树 | `git status --porcelain --untracked-files=no` | **0** 个未提交改动；`HEAD == origin/main == 24d35ba` |
| `build/` | **本轮不删** | 4.6 GB / 52 个 `build/native*` 目录。本轮 16 个（`native36/40/41/42/43/46/47/57` × 两轴）在对应票评论里作为证据指针逐条引用，删除会让票面证据悬空；其余为之前轮次产物，未逐个核对是否仍被引用 ⇒ 记为**保留未清理**，不是已清理 |
| `local/ttmp/` | **BLOCKED，未删** | 32 MB，本轮临时回执（open 票分页、票面抓取、评论体 JSON、各票 patch.diff）。按 `tools/prune_local.ps1` 的 schema 3 执行面只接受本仓库 `local/` 内**已审的可再生单文件** `.exe`/`.log`/工具生成 `.cs`，`.json`/`.diff` 不在可执行面内，我没有现场拼接删除命令绕过该限制。残留用途：本轮所有 Gitea 评论体的原始 JSON 与各票 patch，属于可再生产物但不在授权删除面内 |
| `local/` 总量 | **未删** | 2.4 GB。含此前轮次的候选冻结目录（`local/issue4-*`）与 `local/compile52/` 等，按规则 `local/` 删除必须走 `prune_local.ps1`，本轮未取得可执行计划 ⇒ 保留并如实记录 |
| 修正方各自的离线编译目录 | 由各修正方自行删除并回执 | 多份回执记"build/ 归零"；`build/` 现存的 52 个 `native*` 目录都是跑测目录，不是离线编译残留 |
