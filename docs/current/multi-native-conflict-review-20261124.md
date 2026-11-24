# 多人×原版冲突审查 2026-11-24（分支剧情 / 单人→多人 / 目标与奖励）

本轮是「多人与原版逻辑冲突」「分支剧情通关流程」「单人玩法→多人玩法」三个方向的定向审查。
**核心结果不是找到多少缺陷，而是发现并纠正了我自己 4 个误报。**

## 结论摘要

| 方向 | 审查代理 | 报告 | 我开票 | 核实后成立 | 我的误报 |
|---|---|---|---|---|---|
| 分支剧情通关流程 | F1 / F3 | high 2 / medium 3 | 4 | 1（#1479，由复查派生） | 3 |
| 目标选择与奖励分配 | S3 | high 3 / medium 2 | 2 | 0 | 2 |
| 一次性消费归属 | S1 | high 0 / medium 7 | 0 | 0 | 0 |
| 与原生状态机/计时器冲突 | C4 | 待回 | — | — | — |
| 楼层进阶 / BossRush / 特殊路线 | F2 | 待回 | — | — | — |
| 单人小游戏/场景改造 | S2 | 取消（挂起） | — | — | — |

**已合入的实际修复**：#1467 / PR #1480（敌人扫描 scratch 入口清空、Goop 包长度前置校验）。
**已开待实现**：#1479（鼠钥匙与拳击赛奖励 3 个边界缺口）。

## 四个误报与它们的根因

### 误报 1（#1475）：Punchout 客机没有鼠钥匙与奖励

**我的判断**：`EtgMultiplayerMinigameAuthority.cs` 客机接收端 `minigameTerminalKeys` 只有声明/赋值/日志/UI 四处，
零 `LootEngine.SpawnItem` ⇒ 客机拿不到钥匙。

**实际**：主机 `TickGroundLootSweep`（`EtgMultiplayerWorldLoot.cs:692-751`）每秒扫描场景内全部 `PickupObject`，
`EquipmentKind` 把 `KeyBulletPickup` 归为 kind 4（`EtgMultiplayerPickupState.cs:38`），随后
`ObserveLocalDrop` → `RegisterPersonalWorldLoot` → `MaterializePersonalLoot` 为 slot 0..3 各生成一份，
经 `MsgPickupSpawn (0x51)` 下发。客机接收端只记录、不本地发奖是**刻意设计**，由
`tests/MinigameAuthorityRuntimeTests.cs:669` 的断言 `client preserves actual host escape, key and reward result without locally awarding it` 明确锁定。

**根因**：只查"客机不做 X"，不查"X 是否由另一条路径完成"。

### 误报 2（#1476）：鼠迷宫失败房电梯应该允许单人触发

**我的判断**：原生失败房是"任意存活玩家踏入即走"的单人兜底，mod 强制四人集合会卡关。

**实际**：`decompiled/ElevatorDepartureController.cs:424-439`（正常）与 `:451-466`（Cryo）在
`CurrentGameType == COOP_2_PLAYER` 下都要求**每一名未死亡玩家**都在平台内；该类**没有子类**，
全类无任何按 `FailRoom` / `RATGEON` / `UsesOverrideTargetFloor` 的放宽分支。鼠迷宫失败房
`RAT_FailRoom_Elevator` 用的就是通用 `Elevator_Departure`，与通关后的 `Rat Exit Catacombs` 同一个 prefab。
原生失败房传人是 `ResourcefulRatMazeSystemController.cs:311` 的 `cp.WarpToPointAndBringCoopPartner(...)`，
即把队友**一起**送进失败房。

另外本票担心的"掉线/倒地卡电梯"也不成立：`EtgMultiplayerExits.cs:113-118` 与 `:281-287` 已对
`!connected` 与 `IsCoopDown` 置 `blocking = false`。

**根因**：把"mod 的行为"与"我认为的原生行为"对照，而没有真读原生。

### 误报 3（#1477）：Past 死亡演出被 `PastSceneDeathPrefix` 中断

**我的判断**：`PastScene.cs:209` 客机 `return false` 拦住 `OnBossDeath`，而 `BossDeath.cs:226-241`
的客机重放正是反射调用 `OnBossDeath` ⇒ 两条路径互斥，客机看不到演出。

**实际**：`EtgMultiplayerMod.cs:4664` 的

```csharp
bool streamedDeath = wallDeath || (hadState && (TryRetainPastSceneTerminal(id, st.actor) || ...));
```

对 `PastSceneDeathTypes` 里的 7 个控制器必然命中并返回 `true`，于是 `:4686` 的

```csharp
if (!streamedDeath && (flags & DeathFlagsBoss) != 0) ReplayBossDeathShow(st);
```

**根本不会执行**。客机 Past Boss 演出走主机驱动的 `PastScene` 流式通道（主机登记 `body/<id>` 与 VFX prefab，
`TickPastScene` 逐帧推 mesh/particle/位置/可见性；客机 `TryRetainPastSceneTerminal` 隐藏本地冻结副本让位）。

4 个 Native IL 测试锁定该拦截：`GunslingerPastFlagNativeIlTests.cs:90-97`、`HellClearProgressNativeIlTests.cs:82-90`、
`SuperBossRushFlagNativeIlTests.cs:109-113`、`SuperRushMetaNativeIlTests.cs:156-160`。

**根因**：只读被 patch 的方法本身，不读调用点之前的短路条件。

### 误报 4（#1478）：BossRush 胜利被误判为 Past 胜利

**我的判断**：BossRush 有独立的结算页，`CoopVictoryPagePrefix` 只看两个 bool 参数，会把 BossRush 当 Past。

**实际**：原版**没有**独立的 BossRush 结算页。全部 15 处 `OpenAmmonomicon(true, true)` 打开同一个
`AmmonomiconDeathPageController`；BossRush 靠 `decompiled/AmmonomiconDeathPageController.cs:493-497` 的
`CurrentGameMode == GameMode.BOSSRUSH` 选 `Win_Pic_BossRush_001`（并在 `:674-676` 设 `result.BossRush = true`）。
客机加载 BossRush 层时已恢复 `CurrentGameMode = BOSSRUSH`（`EtgMultiplayerBossRushFloors.cs:88-100`），
所以 `OpenClientPastVictoryPage()` 打开的**就是**原版 BossRush 胜利页。

且按我原来的建议在 BOSSRUSH 下 `return true` 会直接回退 #1361：客机 Dragun 走流式死亡副本，
本地永不执行 `DraGunDeathController.OnDeathExplosionsCR()`，若主机也不发 `Outcome` 就永远停在空房间。
`tests/TerminalSettlementTests.cs:83-85` 明确断言 `hostVictoryOutcomePackets != null` **仅当** `mode == BOSSRUSH`。

**根因**：把命名（`PastSceneWire.Outcome` / `OpenClientPastVictoryPage`）当成行为证据。

## 由此确立的开票前必答三问

本轮之后，任何"疑似缺陷"在开票前必须答完这三问，任一答不上就不开票：

1. **【替代路径】** 这个"缺失"是否已由另一条已知通道完成？对偶方向是什么（主机侧生成/下发）？
2. **【调用点】** 我引用的两处代码，运行时是否都能到达？读**所有**调用者的前置条件与短路。
3. **【原生对照】** 原生在同一场景下本来是什么行为？我是否把"原生本来就如此"或"mod 的刻意加固"当成了缺陷？

**并记一条**：报缺陷所需的验证深度必须 **≥** 实现修复所需的验证深度。
本轮 4 个误报全部由"本该只做实现"的代理在动手前核验时拦下——它们必须真正理解代码才能改，
于是读到了我漏掉的路径。

## 本轮确立的真实缺陷

### #1479：鼠钥匙与拳击赛奖励的 3 个边界缺口

均由实现代理在复查 #1475 时发现，我逐条核实成立：

1. **非枪非币掉落的 1 秒扫描窗口**：`EtgMultiplayerWorldLoot.cs:534-555 WorldLootSpawnPostfix` 只处理
   `CurrencyPickup`；枪与币有即时入口，`KeyBulletPickup` / `HealthPickup` / `AmmoPickup` / `PassiveItem` /
   `PlayerItem` 只能等 1Hz 的 `TickGroundLootSweep`。主机在 `TeardownPunchout` 后 0–1 秒内踩到鼠钥匙，
   原生 `KeyBulletPickup.OnPreCollision` 会直接吃掉并销毁该对象，客机的个人份永远不生成。
2. **客机离房自动吸取鼠钥匙被距离门禁拒绝**：原生 `decompiled/KeyBulletPickup.cs:41-49` 在玩家离开鼠王房时自动
   `Pickup(bestActivePlayer)`。客机触发后 `ClaimIsInReach`（`EtgMultiplayerPickups.cs:608-633`）的
   `sqrMagnitude <= 9f` 只有 `NPCCellKeyItem` 一个跨房豁免，鼠钥匙被 `PICKUP-REJECT (reach-or-stale)`。
3. **`ITEMSPECIFIC_BOXING_GLOVE` 未同步**：`sharedBossFlags`（`EtgMultiplayerBossFlagProgress.cs:16-40`）不含该旗标，
   `EtgMultiplayerMod.cs:1661-1709` 也未对 `TeardownPunchout` 挂 `BossFlagProgressTranspiler`。客机终态永不写该旗标。

## 判定为"不构成缺陷"的项（供后续轮次避免重复排查）

### S3（目标选择与奖励）
- **`GiveToBothPlayers`**：`SpawnPickup.OnEnter` 在**每个进程**都执行（客机 `TalkDoerLite` 未被禁用，
  `PastScene.cs:411` 明确对客机保留）。客机的 `PrimaryPlayer` 是本进程玩家，所以客机拿到自己那份。
  `SecondaryPlayer == null` 只会让主机少给一个不存在的玩家。**不修改。**
- **Master Round 的 run 计数**：`EnemyKillStatTranspiler`（`EnemyKillProgress.cs:47-60`）广播
  `MASTERY_TOKENS_RECEIVED`，客机 `HandleEnemyKillProgress:118-123` 对**本进程** `PrimaryPlayer` 累加。
  `tests/EnemyKillProgressTests.cs:611-626` 与 `EnemyKillProgressNativeIlTests.cs:189-192` 明确断言。
  `CountMasteryTokenPickup` 不写计数器是**刻意防重复**。
- **`AIBulletBank.PlayerPosition` 单点**：`AIActor.TargetRigidbody` 优先返回 `OverrideTarget`（`AIActor.cs:562-573`），
  而 `UpdateNetworkEnemyTarget` 给可攻击玩家的敌/Boss 设 `OverrideTarget` = 远端代理
  （`Targets.cs:246-316`），所以 `PlayerPosition` 的 `aiActor` 分支返回代理位置——**追踪弹确实会追代理玩家**。
  唯一残差是 `!aiActor` 的无主 bullet bank 走 `GetActivePlayerClosestToPoint`（该 API 全局 0 处 mod 覆盖），
  已并入既有的「closest-point 零覆盖」待办，不单列。
- **Flee / MoveErratically / Dash / `TeleportSomewhere` 的 `COOP_2_PLAYER` 分支**：
  本 mod **从不**在游戏内把 `CurrentGameType` 置成 `COOP_2_PLAYER`（唯二写入点是前厅选人与前厅 2P 合流
  `ChangeCoopMode.HandleCharacterChange`）。原生这些分支在本拓扑下本来就不执行，mod 行为与原生单人一致。
  "把 P3/P4 纳入避让"属**新功能**，不是修复。

### S1（一次性消费归属）
7 条 medium 全部不构成修复目标：S1 自己就写明「没有 high、没有双份获得、没有永久阻塞」。
逐条核对后，"纹章全员成员"是原生全员语义的多人加固（原生 `CrestDoorController.Open()` 也遍历
`AllPlayers` 摘所有持有者）；"GunSoul 重复/丢失"已被 `CaptureGunSoulRecovery:206-227` 的
`livePiles` + `pending` 双轨合并与 `RequireRecovery` 覆盖；其余均为"客机自报/单端知道"，
没有给出实际的重复或永久拿不到路径。

### F1（分支剧情）
- **Past boss 死亡演出**：见误报 3，走 `PastScene` 流式通道，正常。
- **`CoopVictoryPagePrefix` 场景判定**：见误报 4，是 #1361 的刻意设计。
- **`CoopPastDuelSceneActive` 的 `IsFoyer` 前置**：F1 自己标"需实机确认 `fs_coop` 加载时 `IsFoyer` 的值"，
  本轮不做实机 ⇒ 保持缺证，不写成缺陷也不写成通过。

### F3（分支剧情，质量最高的一份）
F3 逐条**静态反驳**了 7 个曾怀疑点（鼠迷宫共享单实例、鼠锁咬痕钥匙、NPC 监狱钥匙、纹章交付、
Coop Past Duel 关系、BossRush 路线、结局结算 4 条记录、重开清场），都给了具体源码依据。
它报的 2 条 medium 中，「Punchout 客机无钥匙」经核实**证伪**（误报 1），
「失败房/支路电梯被要求全员集合」经核实**也是误报**（误报 2）。

## 证据边界

- 本轮全部为**静态源码核查 + 离线测试**，**未做实机测试**（符合当前积压处理口径）。
- 编译仅覆盖 `tools/build_review_candidate.ps1` 的产品目标，未做双端联调。
- `goop` 离线套件里 `P301_install_withheld_on_dropped_cell` 与 `R1_claim_lifecycle` 两个
  `HARNESS_FAIL` 来自既有 fixture 断言，与本轮合入的 #1467 无关，未改动。
- 本轮未登记 `WINDOW` 配对（没有运行游戏），所有帧序/时间敏感项保持缺证。

## 相关票

- 已合：**#1467** / PR **#1480**
- 待实现：**#1479**
- 已按误报关闭：**#1475**、**#1476**、**#1477**、**#1478**

---

# R2 轮：全量重跑（同一套检查，带三问与排除清单）

基线 `origin/main = 86904de7`（R1 四个修复已合入）。564 个 `src/*.cs` 切成 10 块，
每块派一个 deepseek 代理读完全部文件。与 R1 相比，提示里多了三样：

1. **类型 A/B 分类**：类型 B（"客机没做 X"）必须答完证伪三问才能上报
2. **13 项已排除清单**：避免重复排查已确认的设计意图
3. **明确允许空报告**："宁可漏报也不要报未经验证的猜测"

## 结果

| bucket | 结果 | 核实 |
|---|---|---|
| 1、2、3、4、5、7/8 | 空报告 | 全部抽查通过 |
| 6 | 确证 → **#1489** | 已合并 PR #1490 |
| 10 | 确证 → **#1488** | 已合并 PR #1491 |
| 9 | **误报** | 见下 |

**9 份有结论的报告：2 确证、1 误报、6 空。**

## R2 的两条真实缺陷（都是「演进遗留」型）

### #1489：`TickSend` / `BroadcastEnemySnap` 无条件查 UDP 的 `listenFailed`

`TransportReady`（`Mod.cs:698-708`）在 R13.3 改成按本局选定 transport 判定，注释也写明
「它问的是本局选定的 transport，而不是写死的 UDP」，但这两条上行路径仍写死 `udpTransport == null || listenFailed`。

触发链：`StartListen()` 在插件初始化时**无条件执行** → UDP 端口被占则 `listenFailed = true`（`udpTransport` 仍非空）
→ 用户走 Steam 房间，`UseSteamTransport` / `BeginSteamHostSession` / `BeginSteamClientSession` **都不重置该位**
→ 姿态、心跳、敌人快照与 0x11 移除包全部停发。界面显示连接正常，实际上行全停。

### #1488：`BuildCatalogChunk` 的 null 返回被直接解引用

`ProjectileDescriptor.cs:131-143` 有三条 `return null`（越界、count 超限、`guid.Length > 64`），
而 `World.cs:1401` 直接传给 `BroadcastWorldPacket`（`:587` 首句就是 `packet[4]`）。
`CatalogIdFor` 原只校验 `MaxCatalogEntries`、**不校验 GUID 长度**，而 GUID 来自第三方 mod 的外部数据。
异常在 `catalogBroadcastCursor +=` 之前抛出 ⇒ 游标不推进 ⇒ **每个 host tick 重复抛同一异常**。

修复同时做了两件事：源头拒绝超长 GUID，以及广播侧判空后**照常推进游标**（否则任何 null 路径都会变成死循环）。

## R2 的 1 条误报（抽查发现）

bucket 9 报 `ApplyRatTrapdoorRequest` 缺 Goop 分支。**实际存在**（`EtgMultiplayerRatTrapdoor.cs:207-216`），
且与 `RatTrapdoorWire.Goop` 的 32 字节位图布局完全对应。代理自己看漏了 else-if 链中间的一段。

## 我自己的两次「差点误报」（抽查时的自我纠正）

抽查排除项不只是「看它有没有道理」，还要**主动构造反例**：

1. `EnemyForm.cs:385 if (delta < 0) delta += 255` —— 我以为 byte 回绕该是 `+256`，
   查到发送端 `:307` 的 `seq == 255 ? (byte)1 : (byte)(seq + 1)` 才知道序列号**跳过 0、周期 255**，
   `+255` 是对的（写 `+256` 反而错成 2）。
2. `Bosses.cs:1100 if (frame.gunSprite < Collection.spriteDefinitions.Length)` 只判上界 ——
   我以为 `-1` 可达，查到 `:243` 注释说明 `accessoryConfirmed` 在当前版本**恒为 false**
   ⇒ gun 分支永不执行 ⇒ 不可达。

## 误报率对比

| 轮次 | 判断者 | 有结论的项 | 误报 | 误报率 |
|---|---|---|---|---|
| R1 | 我 | 5 | 4 | 80% |
| R2 | 10 路复核代理 | 9 | 1 | 11% |

空报告占 2/3，但真问题仍被找出（2 条都是跨文件、单看一个文件看不出来的类型）——
说明带了三问约束后**没有变得过于宽松**。

## R2 记入待决策（低概率边界，未擅自改）

- ~~**鼠锁** `RESOURCEFUL_RAT` / `RAT_REWARD` 各端各付~~ —— **2026-11-24 用户裁定改为「任何人付、
  全队通行」**，见 Issue #1493。原文引用的 `DoorLock.cs:203-205` 是笔误（仓库中无此文件），
  实际出处是 `src/EtgMultiplayerDoorLock.cs:205-207`。
- **`NpcWinchesterChestRecovery.cs:366`** 的 `GetById(...).gameObject` 未判空
  （仅在「存 journal 后换游戏版本 / 删 mod」时触发；同文件 `:303` 是 null 容忍写法，不一致）
- **`PlayerExplosionMoveNextFinalizer:209`** 的 `plugin` 未判空
  （仅在 BepInEx 热重载导致静态字段残留时触发；同文件 `:157`/`:172` 都有守卫，不一致）

## R2 证据边界

- 全部为静态源码核查 + 离线测试，**未做实机测试**。
- 无 `WINDOW` 配对（未运行游戏）。
- bucket 8 的审查因 `max_output_tokens` 失败，它留下的 `GetById` 线索由我独立核实并归入待决策。
- 各代理的 `files_read` 均为 57/57（bucket 10 为 51），已交叉确认清单行数。

## R2 相关票

- 已合：**#1488** / PR **#1491**、**#1489** / PR **#1490**
- 已按误报关闭：无（bucket 9 的误报在开票前被抽查否证）
