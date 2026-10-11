# NPC-10 — Bowler / Sorceress / Tonic / Daisuke 模式服务：实现追踪

日期: 2026-10-06
范围: 只读追踪 `multiplayer_mod/src/`（数百个 `EtgMultiplayer*.cs`）与 `docs/` 裁定,对照 `GOAL.md` NPC-10 条目。
结论标签: 🟡 **部分(仅检查点捕获,无会话内模式提交/确认)**

---

## 0. GOAL 原文（GOAL.md:433-437）

```
- [ ] **NPC-10/P1 Bowler、Sorceress、Tonic、Daisuke模式服务。**
  - 现状:会话同步不等于模式开关、费用和原生全局规则已一致接入;尚未证明这些NPC能完整使用。
  - 实现:核实各模式现有入口及本地前置条件,补会话模式提交/确认、启动状态和退出恢复,费用与永久条件继续按个人裁定;避免各端自行切出不同玩法。
  - 验收:不同解锁/余额、同时选择、取消/拒绝、晚加入、换层/重连,以及Rainbow对奖励的影响;只包含EtG行为,不混入XtG服务或擅改默认模式。
```
GOAL.md:249 说明这 13 个 NPC 任务于 2026-10-03 由 NPC 复核开启;GOAL.md:493 引用 `docs/NPC联机缺口与Wiki主复核_2026-10-03.md` 与 `build/npc-main-review-20261003/handoff-verification/result.json`。

---

## 1. 四个模式 NPC 在 src/ 中的实际接入情况

**没有任何源码以 NPC 名命名,也没有进入这些 NPC 的对话/FSM。**

grep `Bowler|Sorceress|Daisuke|Tonic|Sorceress|Challenge|Rainbow|rainbow|HeroMode|blessing|isTurbo|challengeMode|StartRun` 的结果:

| 命中点 | file:line | 性质 |
|---|---|---|
| `mode` 变量 | src/EtgMultiplayerShrineRules.cs:482 | 仅某 use-effect 请求的 kind 字段,**与模式无关**;:348,:360 注释提到 Daisuke/Rainbow 仅在神龛说明文字里 |
| `ChallengeManager.ChallengeModeType` 捕获 | src/EtgMultiplayerRecoveryState.cs:86 | **按玩家**存入 RecoveryInventory.challenge |
| 同上校验/恢复 | src/EtgMultiplayerRecoveryState.cs:115 / :416 | 校验 `Enum.IsDefined(typeof(ChallengeModeType), inventory.challenge)`,恢复时写回 `ChallengeManager.ChallengeModeType` |
| `gm.CurrentGameMode` 捕获 | src/EtgMultiplayerHostCheckpointState.cs:289 | 存入 `CheckpointNativeContext.mode`(主机单份) |
| `stats.isTurboMode` / `stats.rainbowRunToggled` 捕获 | src/EtgMultiplayerHostCheckpointState.cs:290 | 存入 `CheckpointNativeContext.turbo` / `.rainbow`(主机单份) |
| 三者的恢复 | src/EtgMultiplayerHostContinuation.cs:274 / :282-283 | `ApplyCheckpointNativeContext()` 只在**主机**续局时写回 |
| rainbow/turbo 仅日志 | src/EtgMultiplayerLayoutBarrier.cs:381-382 | `DescribeGenerationInputs()` 只把标志拼进诊断字符串,不设值 |
| debug 强制 turbo | src/EtgMultiplayerMod.cs:962(配置项 ForceTurbo) / :2907-2909(每帧 `stats.isTurboMode=true`) | 调试开关,非服务接入 |

**结论:**
- 没有 `Bowler` / `Sorceress` / `Daisuke` / `Tonic` 相关代码。
- src/ 中不存在 `blessing` / `HeroMode` / `BeginBlessed` / `BeginChallenge` / 任何模式开关协议的标识符。
- 原生行为控制器存在于 `decompiled/`(如 `BowlerSitController.cs`、`ChallengeManager.cs`、`ChallengeModeType.cs`、`ChallengeShrineController.cs`、`TonicWalletController.cs`、`GunQueueChallengeModifier.cs`、`FriendlyFireChallengeModifier.cs`、`DragunRageChallengeModifier.cs` 等),**mod 完全未集成**。

---

## 2. 模式/种子/全局规则的决定与提交路径

### 2.1 种子(唯一被同步的 run 决策) — 主机权威
- `src/EtgMultiplayerMod.cs:2800-2845` `StartSession()`:读 `gm.CurrentRunSeed`(:2804),为 0 时用 `Environment.TickCount`;设 `hostSeed`;铸 `sessionEpoch`;`gm.SetNextLevelIndex(1)`(:2839);`seed=DerivedSeed(hostSeed,1)`;`gm.InitializeForRunWithSeed(seed)`(:2845)。
- `DerivedSeed = (baseSeed + floor*SeedFloorStride) & 0x7FFFFFFF`(:2737-2740)。

### 2.2 线上消息**不含任何模式字段**
- `MsgSessionStart = 0x04`:载荷仅 `[8..11] seed`, `[16..19] epoch`。
- `MsgFloorSync = 0x05`:载荷仅 `[8..11] seed`, `[12..15] floor`。
- 客户端接受:`src/EtgMultiplayerSession.cs:948-1008` `AcceptSessionControl()`,读 seed(:950)/floor(:951)/epoch(:952),`sessionSeedCache=seed`(:981),`InitializeSeed(seed)`。**只采纳主机种子/epoch,不携带模式。**
- 分派:`src/EtgMultiplayerMod.cs:5002`(流控闸)与 :5240-5242(dispatch case);`ControlScopedTypes` 见 `src/EtgMultiplayerProtocol.cs:538-559`(含 0x04/0x05),**无模式消息**。

### 2.3 模式/全局标志只在**检查点**里搬运(唯一的传输通道)
- 结构:`src/EtgMultiplayerHostCheckpointState.cs:33` `CheckpointNativeContext{ int mode,shortcut; bool turbo,rainbow; string injectedFlow; RunData run; shop; generationStats; flags; shrine }`。
- 捕获:`...CheckpointState.cs:284-306` `CaptureCheckpointNativeContext()`,`mode=(int)gm.CurrentGameMode`(:289)、`turbo=stats.isTurboMode`(:290)、`rainbow=stats.rainbowRunToggled`。写入:`:308+` `WriteCheckpointNativeContext`(带 `Enum.IsDefined(GameManager.GameMode, context.mode)` 校验);读取 `:344+`;`HostCheckpoint.native` 存 :57,写 :400,读 :457。
- 发送:`src/EtgMultiplayerHostContinuation.cs:353` `SendCheckpointChunks(...)`。
- **恢复只在主机**:`...HostContinuation.cs:270-284` `ApplyCheckpointNativeContext()`:`gm.CurrentGameMode`(:274)、`isTurboMode`(:282)、`rainbowRunToggled`(:283)。该函数在主机的 continuation 续局流程中调用(续局时 `hostSeed=checkpoint.hostSeed`,:159)。
- Challenge 走**按玩家**路径:`RecoveryState.cs:86` 捕获进 `RecoveryInventory.challenge`,:416 恢复。即:challenge 与 turbo/rainbow/gamemode 的存储粒度不一致(前者 per-player,后三者单份 host context)。

### 2.4 结论
- **没有任何"会话开始协商模式"的代码**(master doc R-6 的建议"会话开始时协商一次 Turbo 状态,以 host 为准"**尚未实现**)。
- **没有模式开关请求/确认/拒绝/取消消息**。
- **没有退出/返回大厅时的模式还原逻辑**,除主机续局时从检查点恢复之外。
- 因此:各端完全可能**自行切出不同玩法**(例如各机在 Foyer 各自触发 Bowler/Challenge),直到主机检查点续局时才被主机那一份 `CheckpointNativeContext` 统一覆盖——但那已是回滚/续局路径,不是正常运行期的会话同步。

---

## 3. 会话同步 vs 各自独立的逐项判定

| 项目 | 是否同步? | 依据 |
|---|---|---|
| **模式选择** | ❌ 不同步(仅主机检查点捕获一次) | HostCheckpointState.cs:289-290 / HostContinuation.cs:274,282-283;无模式 packet |
| **模式费用 / 霸权币(HC)** | ❌ 各机独立,明确排除共享 | EtgMultiplayerCurrency.cs:463-468(注释"Meta currency (Hegemony credits) never enters the team ledger")、:380 守卫 `!coin.IsMetaCurrency`、:470 ObserveWorldCoin 守卫;EtgMultiplayerWorldLoot.cs:526-531("stays native")、:656 仅计数不入账。符合 D32/R-16 |
| **启动状态(seed/floor)** | ✅ 同步(主机权威) | Mod.cs:2800-2845;MsgSessionStart/MsgFloorSync;Session.cs:948-1008 |
| **退出恢复(模式/全局)** | ⚠️ 仅主机续局恢复 | HostContinuation.cs:270-284;客户端无独立退出模式还原路径 |
| **永久前置条件(解锁/角色/捷径)** | ❌ 各机独立 | NPC 复核 line 41;master D33(解锁/成就/元进度各机独立;主机开的捷径仅本会话可用) |
| **Challenge 修饰符行为** | ❌ 未复制(仅 per-player 标志) | RecoveryState.cs:86,416;master §2.8 line ~767“会话内模式变更与模式事件完全未复制” |
| **Rainbow 对奖励的影响** | ❌ 未同步(无会话内模式事件转发) | LayoutBarrier.cs:381-382 仅日志;master §2.8 与 §5.14 |

---

## 4. 文档裁定对照

### 4.1 `docs/4p-sync-and-rulings-master-2026-09-19.md`
- **§2.8(约 line 765-797)"模式变体 🟡 仅检查点捕获,无会话内同步"**:原文陈述 "Turbo/Rainbow/Challenge/游戏模式/捷径层/注入流程路径已在主机检查点与恢复中捕获 (HostCheckpointState.cs:271-294, HostContinuation.cs:247-248, RecoveryState.cs:72,286),但**会话内模式变更与模式事件完全未复制**"。本追踪与之一致。
- **M-1 Turbo**:玩家速 x1.4、翻滚 x1.4、敌弹 x1.3、敌移 x1.5、spawn 动画;原生只对 P1(至 P1 死),4P 需替换(建议全体);Past 无效。
- **M-2 Rainbow**:每层开场 Bowler 给彩虹箱选 1;4 枪 + 4 物;≥1 S + ≥1 A;分布 ~12% S / 41% A / 23% B / 12% C / 12% D;移除商店/底座/Lost Adventurer/Gunsling King 奖励;联机时 Bowler 坐在复活箱上但复活仍可用;v2.1.8 修复 double-grab;**开箱前死亡的玩家会把彩虹箱变复活箱,直到被复活**。
- **M-3 Blessed(Sorceress)**:持续一局;每 200 伤害 / 5 杀 / 空弹匣 / 20s 战斗换枪;影响起手枪;只有一把枪(无背包);Boss 不给 HC;商店无枪;捷径锁定;Muncher 不可喂;带 blessing 杀 Dragun → Gunther。
- **M-4 Challenge**:每个战斗房 1-3 个随机修饰符,随深度增加;Hollow/Forge boss 固定修饰符;Dragun 后 Double Challenge;**Gun Queue bug(联机死亡丢失全部持枪,复活只剩起手枪)**;**Unfriendly Fire(反弹前玩家可互击)**。
- **M-5 Boss Rush**:Forge 捷径解锁;3 HC(首次免费);无 DPS cap;Boss 不给 HC;重进再收 3 HC 的 bug。
- **R-6 / D17(line ~988-1026)Turbo 4P**:全玩家生效;移除原生 `if (IsPrimaryPlayer)` 守卫;`isTurboMode` 为跨局持久存档标志;**同步建议"会话开始时协商一次 Turbo 状态,以 host 为准"(未实现)**。`TurboModeController` 静态参数 `sEnemyBulletSpeedMultiplier=1.3`;敌移/spawn 读 `GameManager.IsTurboMode` 全局故天然一致。D36:不保留 `COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER=0.9`,4P 回到 x1.0。
- **R-16 / D32(line ~1394-1410)霸权币**:各机独立(非共享钱包),与 D1 一致;HC 是元进度货币(存档级),不入局内账 → src 已按此实现(见 §3)。
- **D33**:解锁/成就/元进度各机独立;主机开的捷径仅本会话可用。
- **D34**:Mimic 按 4 人平均判定,主机权威。
- **Resolution 表(line ~2283)**:"Sledge-Dog (Turbo) / Challenger (Challenge) / Gun Game (Blessed) | **模式开关是队伍级但由 P1 触发**"。
- **§1.3.3 item 6(line ~445)**:“模式变体(§9) — §20.2 未列 Rainbow/Blessed/Challenge/Turbo 的行为同步(仅检查点捕获了标志位)”。
- **§X-4(line ~796)RNG/种子**:层生成用派生种子 `seed=baseSeed+floor*7919`,但掉落质量/Mimic/Jammed/秘密房/Rat 时机/神龛结果/**Challenge 修饰符**尚无统一种子化 RNG 策略——是 NPC-10 半数条目的共同前置。
- **§X-6(line ~797)**:协议空间 0x01..0x8B 已用,新增系统(含 mode)需先预留位(空闲块 0x0A, 0x1B-0x1F, 0x23-0x2F, 0x36-0x3F, 0x5C-0x5D, 0x64-0x6F, 0x7F, ≥0x8C)。
- **§5.14(lines ~2196-2255)**:完整模式参数(Turbo 倍率;Rainbow 4 枪+4 物与 20 件不可掉落清单;Blessed;Challenge 修饰符全表;Boss Rush 楼层)。

### 4.2 `docs/NPC联机缺口与Wiki主复核_2026-10-03.md`
- 只读研究文档(入场 `wiki.gg/wiki/NPCs`),不改源码/协议/游戏。
- 名单:EtG 34 行(31 主要 + 3 次要),XtG 22 行;34 ≠ 34 自然人不变量。
- 模式 NPC 分类表(line 91/107/108/109):`Bowler | L/Q/W | 模式启用和救援; EtG与XtG的前置条件分开`;`Sorceress | L/Q/W | 模式成本、起始状态与永久前置条件`;`Tonic | L/Q/W | 模式成本、会话配置与元进度`;`Daisuke | L/Q/W | 挑战模式及会话规则, 不照搬XtG任务`。类型码:L=保留本地服务并验恢复;Q=任务/一次性给物/解锁需专项核实;W=世界状态或换层。
- line 30:`NPC-09/10 | 救援/Breach元服务和模式启动, 个人永久进度与会话世界状态分开`。
- line 41:`霸权币、永久解锁和元进度各机独立; 主机开放的捷径可供本次会话使用, 不等于写入所有人的永久解锁.`
- 需保留的既有裁定(D1/D2, D6/D7, D28/D29, D32/D33, D37):商店货架/购买/扣款/激怒保持本地(不共享背包,主机不为玩家扣款);HC/解锁/元进度各机独立;所有 NPC 服务应可用;Old Man 发放者在范围内;D29 未排除 Winchester;区分主机世界奖励 vs 客户端个人奖励 vs F 共享原版 vs 固定任务奖励;本地扣款需恢复一致性,钱包变更监控 + 周期恢复已存在(line ~68:`src/EtgMultiplayerCurrency.cs:2103` 比较客户端本地 Currency 后 `PersistClientRecovery`;`src/EtgMultiplayerReconnect.cs:409` 每 0.5s 落盘;`src/EtgMultiplayerRecoveryJournal.cs:196` 捕获恢复背包)。
- 实现闸门(line ~124-130):选定 local/personal/world 权威前须先确定真实 prefab/TalkDoer/FSM/trigger/giver 来源;稳定标识须分离 participant/operation/run-floor/NPC-facility/result;重连换槽、同序并发、旧 epoch 队列需反例;定义 reserve/commit/apply/recovery;已扣费但结果未知时应查询裁决,超时既不可重发原生副作用也不退款;不运行远端原生 AI/伤害/奖励;固定奖励 vs 随机个人奖励 vs F 共享原版须分别测试。本轮**无真机性能/网络/截图/存档隔离指标**。

---

## 5. 与 GOAL 验收项的差距(实现缺口)

- **会话模式提交/确认**:缺失(无 packet、无 NPC 对话接入)。
- **启动状态同步**:种子/层已同步;模式标志未随会话开始同步(仅检查点)。
- **退出恢复**:仅主机续局路径;客户端无独立模式还原。
- **费用与永久条件按个人裁定**:HC 已正确保持各机独立(§3);但"个人永久前置条件"缺少验收入口——未证明四 NPC 能完整使用。
- **不同解锁/余额、同时选择、取消/拒绝、晚加入、换层/重连、Rainbow 对奖励影响**:均**无对应代码或测试证据**。
- **不混入 XtG 服务**:源码未见 XtG 模式服务,符合要求(尚无须排除项)。

---

## 6. 关键引用一览(file:line)

- `src/EtgMultiplayerMod.cs:2800-2845` StartSession 种子/epoch 铸造
- `src/EtgMultiplayerMod.cs:2730-2740` InitializeSeed / DerivedSeed
- `src/EtgMultiplayerMod.cs:5002, 5240-5242` session control 流控与分派
- `src/EtgMultiplayerMod.cs:962, 2907-2909` debug 强制 Turbo
- `src/EtgMultiplayerSession.cs:948-1008` AcceptSessionControl(仅 seed/epoch)
- `src/EtgMultiplayerProtocol.cs:538-559` ControlScopedTypes(无模式消息)
- `src/EtgMultiplayerHostCheckpointState.cs:33, 57, 284-306, 308+, 344+, 400, 457` CheckpointNativeContext 捕获/编解码
- `src/EtgMultiplayerHostContinuation.cs:159, 270-284, 353` 主机续局恢复模式标志 、检查点发送
- `src/EtgMultiplayerRecoveryState.cs:86, 115, 416` per-player ChallengeModeType
- `src/EtgMultiplayerLayoutBarrier.cs:381-382` rainbow/turbo 只读诊断
- `src/EtgMultiplayerCurrency.cs:380, 463-468, 470` HC 不入队内账
- `src/EtgMultiplayerWorldLoot.cs:526-531, 656` HC 保持原生
- `docs/4p-sync-and-rulings-master-2026-09-19.md` §2.8(~765-797), R-6/D17(~988-1026), R-16/D32(~1394-1410), D33, D34, §1.3.3 item 6(~445), §X-4/§X-6(~796-797), §5.14(~2196-2255), Resolution 表(~2283)
- `docs/NPC联机缺口与Wiki主复核_2026-10-03.md` line 30, 41, 91/107/108/109, ~68, ~124-130
- `GOAL.md:433-437`, `GOAL.md:249`, `GOAL.md:493`
