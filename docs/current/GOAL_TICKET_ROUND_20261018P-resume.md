# 票收口 P 轮 — 恢复接续、#36/#37 实机、#21/#22 根因扫描（2026-10-18）

本轮从「上一会话残留的后台工作」接续。两个后台任务的状态与处置见第一节。

## 一、后台任务处置

| 任务 | 状态 | 处置 |
|---|---|---|
| `boss-aligned-rc`（旧王客机本体根因工作流） | **已完成**（1 个 Code agent `API Error: Upstream request failed`，其余 4 个完成） | 已收割结论，见第二节 |
| `Create #81 instance record and wrapper`（首个） | 空转 15 分钟，**只推理未落盘** | 停掉，改派更窄的机械任务 |

## 二、旧王客机本体根因（工作流结论，供 #236 用，不重开 #78）

**视觉侧（对齐后）**：客机旧王本体在 t=34.21..37.39 **存在且正常着色**，
在 **t=37.91 起完全消失**且再未回来（对齐窗到 t=53.09）。
主干证据是**机器可核对**的一侧：

```
B/enemy-visuals/*.json   totalSprites: 4   (frame-01..25, t=23.51..35.74)
                         totalSprites: 0   (tail-29 及之后每一帧)
A/enemy-visuals/*.json   totalSprites: 3   (intro-complete 各帧、frame-25/26/27、boss-attack-23/24)
```

⇒ 分歧窗口 **t=37.91..47.54（约 10 秒）**，此间主机仍枚举 3 个 boss 精灵、客机枚举 0。

**姿态侧**：客机王座对象**不动**——`EtgmEnemy_0/seat/King Sprite` 每帧都钉在
`old_bullet_king_idle_001`，而变动的是**主机没有的重复对象** `EtgmBossChild_0_1204448431`
（`idle_001→004`、`intro_001→intro_010`）。主机无此重复，王座精灵自己推进。

**判定（工作流自陈）**：
- 「客户端在场/暗色」之争 → **CONFIRMED 本体消失；触发分支 UNVERIFIABLE**；
- 「卡在暗色入场 tint」这一支 → **被反驳**；
- 裁定为**产品表现缺陷**（非纯夹具枚举缺陷），但**证不出**是隐藏、遮挡、移动还是销毁。

**结构不对称（读码）**：boss 本体颜色**只有一个写入方且带门**（新鲜窗口 + 同一个
`CanCreateEnemyDummies` 早退——即 #78 冻结的同一处），而本体精灵 id/姿态**另有写入方、另一道门**，
两路可以在同一个 actor 上互相覆盖。

## 三、#36 第 2 轮实机：**退回修正**

业务决定 A **已生效**（`instanceSelfSpawned=5 total=5`），故本轮不是 FAIL_HARNESS，是真实判据失败。

| 轮次 | teleports（弹 0/1/3/4） | excursion vs clearance | 生成计数 |
|---|---|---|---|
| 上轮（15s） | 6 | 16.333/16.833/18.583/19.916 | 5/5 ✅ |
| **本轮（30s）** | **12** | 16.250/16.750/18.500/19.916 | 5/5 ✅ |

- 失败集合**逐位相同**（弹 2 即 0° 那发始终通过）；`excursion` 几乎不变；
  `teleports` 随窗口线性增长（持续每帧判定）；两轮都有 `lane-blocked ... EnemyBulletBlocker`。
- 客机侧 **77 全 True**。
- 冻结身份：`f69f84f9f914cbce0556a98d0ff789c3711b8e0c` /
  DLL `7FC117485CB27A5B9DE57FA53AC1CAF74A0F2BAB37519D8BC4EFA6F393D61E88` / `build/native36a`。
- 未定：`teleports` 与 `excursion` 的**因果先后**（两轮都缺这一步）；`Performance` 轴未测。

## 四、#37 夹具修复（本轮提交，等待实机）

客机判据上轮读 `count=0`，根因**不是客机没收到，是读错了映射**：夹具 B 侧读
`remoteProjectileIds`（**敌方弹**通道），而产品里客机存放复制玩家弹的是
`teammateShots`（键 (slot,id)）、本机自己的是 `localPlayerShots`（键 Projectile）
—— 见 `src/EtgMultiplayerPlayerShots.cs:14-15`。夹具自己的注释早已承认这点，B 侧却仍读另一条。

修复（`etgm-w1-64-65` 提交 `8783000`）：按角色读各自真正的玩家弹通道；
`boomerangFirstSeen` 的键由裸 id 改为产品的 (slot,id) 组合（弹 id 按 slot 分配，
两名队友可带同一 id，不能折成一条 sighting）。判据口径未放宽。

## 五、进行中的专项

| 项 | 内容 | 状态 |
|---|---|---|
| #21 | 主机黑屏根因：5 个候选钩子各一路只读扫描 + 逐条反驳 | 3/5 已**反驳**（`RemoteRoomOccupancyPostfix`、`RemoteEntrySealGuard` 族、`KeepOccupiedRoomActive`），余 2 路在跑 |
| #22 | unsupported primitive 的生产者定位：4 路只读扫描 + 反驳 | 扫描中 |
| #19 | mod 侧 ESC 上传入口（交付物 1 缺失） | 编辑中 |
| #81 | 实例记录 + 原生包装脚本缺失 | 编辑中（第一版空转，已改派窄任务） |
| #37 | 原生 Motion 复测 | 运行中 |

## 六、本轮并入 main 的既有工作

- `e2c744f` #33 压力入口（上一会话遗留未提交，本轮核实完整后提交）
- `f69f84f` W1 进度盘
- `61a8495` batch-int 并入 main（十族弹幕驱动接线，零 `src/` 改动）

## 七、未覆盖

- #21 五个候选钩子**全部反驳后**，黑屏真因仍未定位（余 2 路在跑）。
- #36 的 `teleports`/`excursion` 因果未定。
- #37 实机结果未回。
- #19/#81 交付物未落盘完成。

---

## 八、续：本轮收口的票

| 票 | 贴纸 | 关键读数 / 证据指针 |
|---|---|---|
| #36 | 退回修正 | 三轮同点复现：失败集合逐位相同（弹 0/1/3/4），`excursion` 几乎不变，`teleports` 随窗口线性增（15s→6、30s→12）；`selfSpawned=5 total=5` ⇒ 非 FAIL_HARNESS；客机 77 全 True；因果未定 |
| #37 | 退回修正 | 夹具映射修复后客机判据 **count=0 → 6**；Motion 轴 A 82/B 83 全 True（**通过**）；Performance 轴被 wrapper 门禁拒：`Performance wrote detailed projectile trajectories`（A 侧 6 条记录带 `rows`） |
| #64 | 退回修正 | 原生判据 **A 621 / B 84 全 True、0 False**；wrapper 因夹具分支缺陷拒：`RealPlayDraGunNegativeSpaceInstance.cs:1269-1270` 的 `if(wiggle)…else…` 让 wiggle 分支永不调用唯一发布 360-tick uncovered 项的 `NegativeSpaceValidateLifetime()`，而 #64 的 wrapper **要求**该项 |
| #21 | 结论（非贴纸） | 5 个候选钩子**全部反驳**（confidence 全 high）。结构性依据：`decompiled/PlayerController.cs:8797-8801` 在 `PlayerExit` **之后无条件**写 `m_currentRoom = roomHandler` ⇒ 前缀跳不过调用方的赋值；且全 `src/` 无任何 `CurrentRoom` 赋值 |
| #81 | 还欠实现（本轮补齐） | 实例记录与原生包装缺失，已按 #80 改写并提交（`etgm-w7w20` `ce7a37c`） |

### #21 的下一步方向（候选清单之外，不追加关闭条件）

1. `RoomHandler.OnBecameVisible`（`decompiled/Dungeonator/RoomHandler.cs:906-920`）是否**根本没被触发**
   —— 即主机自己所在房从未置 `CURRENT`，而非「被卡回旧房」。这是**不同**的缺陷。
2. `Pixelator` 遮挡输入（`decompiled/Pixelator.cs:775`）读哪些计数，主机侧是否被 mod 改过。
3. 触发该状态的**最小条件**（票面自述同地牢另一次正常）。

### #64 的夹具缺陷（已定位到行）

```csharp
tests/RealPlayDraGunNegativeSpaceInstance.cs
:1269   if (branch == "wiggle") NegativeSpaceValidateClasses(run, tag);
:1270   else NegativeSpaceValidateLifetime();
```

`NegativeSpaceValidateLifetime()`（`:1451`）是唯一发布 `"the bullet's own 360-tick Vanish"`
uncovered 项的地方，而 #64 的 wrapper（`test_dragun_negative_wiggle_native.ps1:204-212`）
在 `fullLifetimeShots == 0` 时**要求**该项存在。两分支互斥 ⇒ 该条件不可能满足。
证据自洽：`fullLifetimeShots=0`、`longestNativeLifetimeTicks=234`、79 条 uncovered 中
含 360/Vanish 的 **0 条**、日志无 `NEGATIVE-SPACE-UNCOVERED ... 360-tick Vanish` 行。

## 九、清理

保留：`build/native36a`、`build/native64a`、`build/native65a`（本轮读数）、
`etgm-w1-64-65/build/native37a` 与 `native37b-perf`（#37 两轴）。
`.tmpgoal/` 为本轮临时区，收尾时清。

