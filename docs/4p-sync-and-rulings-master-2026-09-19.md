# 挺进地牢 4 人联机 — 同步与裁定总文档

> **这是一份合并文档**（2026-09-19）。原三份 `sync-todo-master` / `4p-rulings-explained` / `wiki-deep-dive-findings` 已合并到此处并删除。
>
> **依据**
> - wiki：`enterthegungeon.wiki.gg` 全站机制页（4 路并行深挖，约 300 页）
> - 源码：本仓库 `src/` 84 文件 / ~57,239 行（`PluginVersion = "0.9.2"`，`WireProtocol.Revision = 64`）
> - 反编译：`decompiled/`（**部分导出**，2370 类型 —— 注意 `RoomHandler.cs` 等缺失，见 §5.8）
> - 主计划：`docs/next-round-implementation-plan-2026-09-13.md`（7660 行，R1–R14）
> - 状态：`PROJECT_STATUS.md` / `PROGRESS.md` / `README.md`

> ⚠️ **三条必读的前置说明**
>
> 1. **R1–R13 已完成，R14 进行中。** 本文档**不是**主计划，是它的**缺口补集与后续 backlog**。凡主计划已覆盖的条目，本文档已标注并撤回，不要重复开工。见 §1.4。
> 2. **有些"缺口"是你刻意设计的。** 见 §1.2 的决策台账（`D1`–`D37` + `D4b`，共 38 条），其中 `D17`–`D37` 是 2026-09-19 新拍的 4P 规则裁定。凡标 🛡️ 的**不要当缺陷修**；凡标 🤔 的**需你重新裁定**。
> 3. **wiki 与代码有多处不一致。** 见 §5.8。其中"合作敌人血量"和"Boss DPS 倍率"两条 wiki 是**错的**。

---

## 目录

| 部分 | 内容 | 何时读 |
|---|---|---|
| **§0** | **全局结论**——三条架构事实、状态标记、非目标基线 | 第一次读 |
| **§1** | **定位与决策**——源码挖出的**四条**关键事实、决策台账 `D1`–`D37`、**4P 规则裁定（§1.2.1）**、与 R1–R14 主计划的对接 | **必读**（§1.2 / §1.3） |
| **§2** | **同步清单**——按 10 个系统逐项列出已做/缺口 | 查具体系统 |
| **§3** | **4P 规则裁定**——`R-1`~`R-18` 名词解释 + 裁定/建议 + 汇总表 | **必读**（做设计前） |
| **§4** | **实施顺序**——阶段 0（R14 收口）~ 阶段 F | 排期时 |
| **§5** | **wiki 深挖附录**——四条新发现、写死 2 人清单、世界/敌人/Boss/环境细节、全部数值表 | 查数值时 |
| **§6** | **待你确认的开放问题** | **必读** |
| **§7** | **Co-op 专属事实速查表** | 写代码时对照 |

**§2 的 10 个子系统**：2.1 会话/传输 · 2.2 玩家状态/呈现 · 2.3 生命/伤害/死亡/救援 · 2.4 库存/装备 · 2.5 世界/敌人/Boss · 2.6 经济/掉落/隐藏统计 · 2.7 环境/神龛/NPC · 2.8 模式变体 · 2.9 HUD/UI/结算 · 2.10 跨领域阻塞项

**§5 的 16 个附录小节**：5.1 四条最高价值发现 · 5.2 写死 2 人的清单 · 5.3 世界/敌人缺口 · 5.4 Boss 缺口 · 5.5 DPS/伤害上限 · 5.6 环境与危险 · 5.7 陷阱与可破坏物 · 5.8 **wiki↔代码不一致** · 5.9 官方已修的 bug · 5.10 确定性/RNG · 5.11 商店/经济 · 5.12 Magnificence · 5.13 属性表 · 5.14 模式变体 · 5.15 存档 · 5.16 成就/解锁

> 📌 **已知的编号跳号**：§3 的裁定条目从 `R-1` 到 `R-18`（其中 `R-14/R-15` 合并为一条，`R-19`/`R-20` 为 wiki 深挖新增）。§3.19 是汇总表。编号保留原始引用以便与历史讨论对照。

---

## 0. 全局结论

### 0.1 三条必须先接受的架构事实

> 本节已按 2026-09-19 的裁定更新（`D17`–`D37`）：**结论一**的表中 **12 条已全部裁定**；**结论三**中 2 条被裁定消解；**新增事实 4**（`EnemyProjectileSpeedMultiplier` 是玩家 stat 乘积，Turbo 四份会变 ×2.86 → 已给出实现方案）。

**结论一：原版是 2 人本地分屏，代码里没有"3 号玩家"这个概念。**
Dodge Roll 的 Brent Sodman 明确说过游戏从未打算支持超过两人。2P 永远是 **The Cultist**（邪教徒），其起始装备 `Dart Gun / Friendship Cookie / Number 2` 是硬编码的。更关键的是：**大量协作规则写成了"玩家1/玩家2"的二元分支**，4 人化必须逐条推广。

**下表已按 2026-09-19 的裁定更新（`D17`–`D22`）。** 原表的"4P 需要的新设计"一列现已变为"裁定结果"：

| 原版规则（2P 二元） | 裁定结果 | 依据 |
|---|---|---|
| Turbo 只作用于玩家1，玩家1 死了才轮到玩家2 | ✅ **全体生效**（去掉 `IsPrimaryPlayer` 守卫） | `D17` |
| Master Round 只影响持有者 | ✅ **保持**"各自持有各自结算" | `D23` |
| 死亡玩家不能激活 Blank 神龛 | ✅ **保持** | `D24` |
| Vorpal Gun 暴击率 = **两人 Coolness 之和** | ✅ **取消聚合**：取持枪者自己的 Coolness | `D18` |
| Mimic 概率 = **两人 Curse 之和** | ✅ **取消聚合**：各玩家按自己的 Curse 算 | `D19` |
| 开宝箱 | ✅ **每人独立**（与 `D5` 个人份额一致） | `D20` |
| Spread Ammo 给**队友**所有武器 +20% 弹药 | ✅ **推广为给全部队友**的所有武器 +20% | `D21` |
| 开门需要**两人同时**贴门 | ✅ **不改**——且原版实为 `DoCoopArrow` 提示，wiki 是误读 | `D22` |
| 战斗房封锁 / 分头探索 | ✅ **维持现状**——现有实现是专门设计 | `D4b` / `D22` |
| 合作模式弹药概率 ×1.5、掉落概率增量 1.5 | ✅ **维持 1.5，不按人数放大**（已核实代码语义） | `D25` |
| Boss DPS 上限（原版按血量倍率联动） | ✅ **4P 倍率 = 2.0**（血量倍率取 1.5） | `D26` |
| 矿车两人共乘、只有一人能驾驶 | ✅ **四人共乘、只有一人能驾驶** | `D27` |

**这些不是"实现细节"，是产品决策。** 十二条**已全部裁定**（`D17`–`D27`）。

**结论二：原版引擎完全没有网络层。**
合作是纯本地的（Steam Remote Play）。你是在一个为本地分屏设计的代码库上从零写 netcode，所以**不要指望游戏里有任何可复用的同步原语**——现有的 `0x01..0x8B` 协议全是自己造的。

> 📌 **补充（2026-09-19 深挖发现）**：官方**手游版**已经实现了在线合作（含房间浏览器、任意角色可当 P2、每玩家独立相机）。这是唯一已出货的联网实现，**证明引擎可以联网**；但它的"进战斗房强制同房"是 **2 人分屏**的取景约束，**不适用于本 mod**（见 §5.1 与 `D22`）。

**结论三：隐藏统计量存在跨玩家耦合，是 loot 分歧的根源。**
- Curse 每角色独立追踪，但 **Mimic 概率 = 两人 Curse 相加** → ✅ **已裁定取消求和**：改为**四人 Curse 取均值**、判定四人一致（`D19` → **`D34` 更新**，见 §1.2.1 / §3 R-7）
- Coolness 每角色独立追踪，但 **Vorpal 暴击 = 两人 Coolness 相加** → ✅ **已裁定取消**：改为**取自己的即可**（`D18`，见 §1.2.1 / §3 R-7）
- **Magnificence 是每局全局的唯一掉落调控器**（见 §2.6.3 / §5.12），它同时读取"本层生成的红/黑箱数量" → ⚠️ **仍待处理**

前两条已由裁定消解（**不再需要跨玩家聚合器**）。**剩下 Magnificence 一项**：它是真正的**每局全局**调控器（不分玩家），四个客户端的拾取都汇入同一个计数器，否则分歧会**复利累积**（谁开到好箱 → Magnificence 不同 → 后面所有箱子都不同）。这一项**仍需主机权威**。

### 0.2 清单里的状态标记

| 标记 | 含义 |
|---|---|
| ✅ | 已实现且已验证（有 `docs/` 证据） |
| 🟡 | 部分实现，有已知缺口 |
| 🔴 | 完全未实现（grep 零命中） |
| ⚠️ | 有活跃功能缺陷，阻塞其它工作 |
| 🛡️ | **受保护的设计决策**——刻意不做/刻意如此，**不要当缺陷修**。改动前须你重新拍板 |
| 🤔 | 与既有决策冲突的**新需求**，需你裁定后才能动 |

### 0.3 协议 / 非目标基线（已拍板，不在本清单讨论范围）

来自 `PROJECT_STATUS.md:2085`「非目标」与总体架构段落：

- **不做**独立专用服务端进程——主机游戏进程即服务端
- **不做**反作弊
- 架构为**主机权威**（世界生成、敌人、掉落、门/机关状态全部由主机模拟；客户端上报输入/命中，接收状态快照渲染）。这是参考 Risk of Rain 2 / 枪火重生 的成熟 P2P 合作模型，**刻意规避 lockstep 确定性模拟**——因 Unity 物理下不可行（也是 GungeonTogether 失败的原因）
- **不做**在线兜底式协调（无超时/平票随机/多数决）——只和朋友游玩，分歧像沙发一样靠沟通

---

## 1. 定位与决策

### 1.1 四条从源码挖出来的关键事实

> 这四条修正了 wiki 的说法，也改变了几个裁定的答案。

#### 事实 1：Turbo 的"只作用玩家1"不是设计，是一个 `PlayerIDX == 0` 的漏写

`PlayerController.cs:1013`：

```csharp
public bool IsPrimaryPlayer => PlayerIDX == 0;
```

`PlayerController.UpdateTurboModeStats()`（`:1972-2020`）里：

- **玩家移速 ×1.4** 和 **翻滚速度 ×1.4** → 加在 `ownerlessStatModifiers` 上，**不判断 `IsPrimaryPlayer`** → 其实**所有玩家都享受**
- **敌人子弹速度 ×1.3** → 加了 `if (IsPrimaryPlayer)` 守卫 → **只有 P1 会往自己的 `EnemyProjectileSpeedMultiplier` 上挂这个 modifier**

也就是说 wiki 说的"Turbo 只影响玩家 1，除非 P1 死了才轮到 P2"是**对这个 bug 的观测描述**，不是有意设计。真相是：**移速加成其实是全体共享的，只有"敌人子弹变快"这一项被 `IsPrimaryPlayer` 意外锁在 P1 身上**。

→ **裁定建议**：**修掉这个 bug，让 4P 全体一致**。这不是"4P 化设计"，是**修 bug**。而且移速部分原版本来就是全体生效，修完反而更接近原版本意。

#### 事实 2：Boss DPS 上限的合作公式不是"平 +70%"，而是跟血量倍率联动

`HealthHaver.cs:429-436`：

```csharp
if (IsBoss && !IsSubboss && lastLoadedLevelDefinition.bossDpsCap > 0f)
{
    float num = 1f;
    if (GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER)
    {
        num = (GameManager.Instance.COOP_ENEMY_HEALTH_MULTIPLIER + 2f) / 2f;
    }
    m_bossDpsCap = lastLoadedLevelDefinition.bossDpsCap * num;
}
```

而 `GameManager.cs:262`：`COOP_ENEMY_HEALTH_MULTIPLIER = 1.25f`。

代入：`num = (1.25 + 2) / 2 = 1.625` → 正好是 **+62.5%**。

wiki 说的"+70%"是错的（wiki 可能用了旧版本或别的常量）。

**这个公式是结构性的，不是拍脑袋的常数**：它把"DPS 上限"绑定在"敌人血量倍率"上，语义是"血量涨多少，允许的输出节奏就按比例放宽"。敌人生成时也读同一个常量（`AIActor.cs:393`）。

→ **裁定建议**：**不要引入新常数**。4P 的正解是**沿用同一个公式，只把 `COOP_ENEMY_HEALTH_MULTIPLIER` 按人数提高**，DPS 上限公式自动跟着走。见 §R-9 的具体方案。

#### 事实 3：原版 GameType 只有两个值，且大量逻辑用 `array.Length == 2` 写死

`GameManager.cs:31-34`：

```csharp
public enum GameType
{
    SINGLE_PLAYER,
    COOP_2_PLAYER
}
```

配套的硬编码点（部分）：

| 位置 | 写法 | 影响 |
|---|---|---|
| `GameManager.cs:618` | `m_players.Length == 2 && m_players[1].IsPrimaryPlayer` | 玩家数组交换逻辑 |
| `GameManager.cs:693` | `!AllPlayers[i].IsPrimaryPlayer && characterIdentity == CoopCultist` | **`SecondaryPlayer` 靠"非 P1 且是邪教徒"来认人** |
| `PlayerController.cs:1013` | `IsPrimaryPlayer => PlayerIDX == 0` | 全体"主玩家"语义 |
| `RewardManager.cs:72,74` | `CoopPickupIncrementModifier = 1.5f`、`CoopAmmoChanceModifier = 1.5f` | 合作掉落/弹药倍率 |
| `GameManager.cs:264` | `COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER = 0.9f` | **合作时敌人子弹速度 ×0.9**（wiki 没提这条！） |

注意最后一条：原版在合作模式下把**敌人子弹速度降到 90%**，作为对"两人同屏"的补偿。这条在 4P 下必须重新考虑（4 人时降不降？降多少？）。

→ **裁定建议**：mod 已经用槽位（`slot 0..3`）替代了 `PlayerIDX`，所以 `IsPrimaryPlayer` 类问题在你的架构里**已经天然解决**——你的 host 就是 slot 0，只是**不要**把原版 `IsPrimaryPlayer` 的分支逻辑照搬过来。真正要处理的是 `SecondaryPlayer` 那种"按角色身份认人"的写法。

#### 事实 4：`EnemyProjectileSpeedMultiplier` 是**玩家 stat 的乘积**，Turbo 四份会变 ×2.86 ⚠️

**这是 `D17`（Turbo 全体生效）的实现阻塞点，现已查清。**

`PlayerStats.cs:106-118`：
```csharp
public static float GetTotalEnemyProjectileSpeedMultiplier()
{
    float num = 1f;
    if (PrimaryPlayer   && ...) num *= PrimaryPlayer.stats.GetStatValue(StatType.EnemyProjectileSpeedMultiplier);
    if (SecondaryPlayer && ...) num *= SecondaryPlayer.stats.GetStatValue(StatType.EnemyProjectileSpeedMultiplier);
    return num;
}
```

`Projectile.cs:587-593`：
```csharp
float num = 1f;
if (CurrentGameType == GameType.COOP_2_PLAYER) num = COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER;  // 0.9
s_enemyBulletSpeedModfier = s_baseEnemyBulletSpeedMultiplier
                          * Dungeon.GetNewPlayerSpeedMultiplier()
                          * PlayerStats.GetTotalEnemyProjectileSpeedMultiplier()   // ← 两人 stat 相乘
                          * num;
```

**结论：这是全局生效，且是 `PrimaryPlayer × SecondaryPlayer` 的乘积。** 原版 2P 下若两人都开了 Turbo，就是 ×1.3 × ×1.3 = **×1.69**（原版就有的隐患）。

**4P 下的后果**：四个玩家各挂一份 Turbo 的 ×1.3 → **×1.3⁴ = ×2.856**。

→ ✅ **裁定（`D17` 的实现方式）**：**只由 host 挂这一份 modifier**，其余三名玩家的 `EnemyProjectileSpeedMultiplier` 保持 1.0。这样全局倍率 = ×1.3，符合 `D17`"全体生效"的语义（**效果**对所有人一致，而不是**每人各乘一次**）。

> ⚠️ 同时注意 `GetTotalEnemyProjectileSpeedMultiplier` **写死了只读 `PrimaryPlayer` 和 `SecondaryPlayer` 两个**。4P 下若想让"非 host 玩家的某些 stat"也影响敌人子弹，需要改这个函数——但按上述方案**不需要改**。

### 1.2 已有设计决策台账（**这些不是缺口**）

以下是你在历史会话中明确拍板的取舍（`D1`–`D16` + `D4b`），以及 **2026-09-19 新拍的 4P 规则裁定**（`D17`–`D37`，见 §1.2.1）。首版清单误判了其中若干项，此处集中登记，后续任何设计/审查/自查都**不得把它们当 desync bug 修复**。

| # | 决策 | 出处 | 内涵 | 首版误判 |
|---|---|---|---|---|
| **D1** | **商店有意不做同步** | `PROJECT_STATUS.md:1194-1196`（2026-09-09，按用户要求） | 货架由各机本地 RNG 各自生成（每人看到的商品本就不同），货币本地扣除，购买本地完成，物品经本地入库/journal 恢复链路自然生效。与"每人独立随机掉落"**同一设计哲学**。文末明写："**不是 desync bug，后续不要当缺陷修复**" | ❌ 我列为 🔴 高优先级缺口，并写了"需主机权威货架+价格+售罄状态+共享钱包扣款"——**方向与决策相反** |
| **D2** | 商店的**已知边界（已接受）** | `:1196` | 偷窃触发的 keeper 愤怒/敌人在客户端本地生成后走既有敌人放逐路径，不跨端一致；货架售罄状态不广播（货架本就不同）。**隔离性已逐路径审计**：购买主路径 `Interact → GivePrefabToPlayer`（枪走 `AddGunToInventory`，非枪走 `Instantiate+Pickup`）、货币本地扣减、货架 `pickedUp` 仅本机、`PurchaseItem` 仅统计/特效——A 的购买无法影响 B 的货架或物品。唯一跨机路径是枪械背包满时原生自动丢旧枪，走既有私有掉落机制（仅购买者可见，F 公开），**属设计行为** | ❌ 同 D1 |
| **D3** | **路线/分支按原版设计，放弃房间级站位投票** | `:1978`（用户拍板） | 原版双人分支没有投票：分支 = 多个独立实体电梯各绑固定目的地。**标准电梯出发条件 = 全体存活玩家物理站上平台**（`ElevatorDepartureController.OnElevatorTriggerEnter`），死亡玩家不阻塞，**无倒计时/无超时/无多数决**。分歧 = 僵局，靠沟通解决。已**删除** `EtgMultiplayerRoutes.cs`/`EtgMultiplayerVoting.cs` 及协议 `0x40-0x46` | ❌ 我在 §8.1 N-11 写"合作开门规则需推广到 N 人"时，未指出门禁已是**零新增协议的主机本地观测**实现（`EtgMultiplayerExits.cs`，`ExitGateSatisfied` 纯函数，**零阻塞玩家时 fail closed**） |
| **D4** | **房间之间移动完全自由**，不做任何"组队穿门"机制 | `:1985`、`:1699` | 普通房间探索时每名玩家独立控制移动；主机的移动或双方距离**不能**触发跟随传送（`Gameplay.FollowHost=false`）。仅保留明确的全员关卡切换、已就位的 Boss 入场、救援等**有意设计的协调操作** | — |
| **D4b** | **"4 人分头探索 + 战斗房各自封锁"是专门设计**（用户 2026-09-19 明确） | 用户澄清；实现见 `src/EtgMultiplayerRooms.cs` | 不是"还没做同房"，是**刻意为之**。实现细节：`ClientWillSealOnEntry`/`ClientRoomEnteredPostfix` 按主机权威敌人数为**每个玩家各自封门**（修复客户端冻结 AI 导致永不封门的 bug）；`RemoteEntrySealGuard` 防止转发远端进房事件时连带封住主机没进过的房；`KeepOccupiedRoom*` 让队友所在房间继续运转。**零新增协议**。已四开验收（`:1132`）。**不要改成"强制同房"** | ❌ 我在 `R-5` 建议"对齐官方手游版强制同房"——**与专门设计相反**，已撤回 |
| **D5** | **普通/Boss 掉落每人一份个人份额** | `:1376`、`:1658`、`:1778` | 每人独立 netId、分别进入原生库存；领取结果重发、迟到生成和重复领取**不复制**。已四开通过 | — |
| **D6** | **主动丢弃/自然掉落都不自动公开，靠近按 F 才公开** | `:1677-1680`、`:1778` | 此规则**覆盖旧设计**（"玩家丢枪后立即全队可见"）。自然个人掉落与玩家主动丢弃**都不能自动公开**；"仅掉到地上不代表同意共享"。公开的是原 netId，**不复制库存、绝不重新抽取** | — |
| **D7** | **固定任务奖励不做随机化** | `:1376`、`:1778` | 任务钥匙/大师弹等固定奖励**不改成随机装备**。保留来源权重与固定任务奖励限制 | — |
| **D8** | **地面掉落特效不需严格同步，各端本地计算** | `:1047`（用户明确） | 队友开火本来就通过 `MsgPlayerShots` 复制，本端在**首次看到某新 shot id**（= 一次扣扬机）时用射手武器的 `Gun.shellCasing` 本地生成弹壳并镜像原生抛壳，同一齐射用 0.04s+1.2 单位窗口去重为一枚；武器不定义 `shellCasing` 时按原生语义不掉。**不新增协议** | ❌ 我列为"主机可见的表现"待办/缺口 |
| **D9** | **只描角色、不描武器** | `:3601` | 明确要求。**有意偏离原生** | — |
| **D10** | 客户端**刻意不重放原生攻击事件** | `:1173` | Spectre 等分身的枪/手/阴影子渲染器动态开关属"完整自然攻击周期"动画状态同步，需按敌人记录扩展动画状态位，单列后续项——**不是遗漏** | ❌ 我列为缺口 |
| **D11** | 可破坏物**故意不进账本** | `:2920` | 避免与客户端本地重放双计；权威自己那份仍按原生链条回充 | — |
| **D12** | 接收端**故意不构造**实体 | `:2702`、`:2740` | 炮塔台账每帧从真实 GameObject 重算；接收端靠环境契约生成 `EtgmReplicaTable` | — |
| **D13** | 网络代理**故意不挂本机健康组件** | `:2053` | 为主机侧远端玩家的视线/瞄准代理。已专门补正 `AIBulletBank.PlayerPosition()` 对无 `HealthHaver` 固定目标返回速度的原版分支 | — |
| **D14** | **每人独立随机装备/品质 = 待评估方案，非既定实现** | `:1610`、`:1429`、`:1778` | 方向已讨论并倾向采纳（避免"四人消耗只有一人补给"、增加分享价值），**但当前代码仍是同一物品四份个人份额**。你当时追问"品质是否也随机"，结论是"当前建议"而非已验收规则 | ⚠️ 我按"就该实现"写，未标注它**尚未成为拍板决策** |
| **D15** | 弹壳等纯装饰可改为客户端本地自演 | `:1798` | 不同步、零带宽、各端自己看自己的 | — |
| **D16** | 房间扩容需**优先评估原生中型房间权重**，不整体拉伸场景 | `:1370` | — | — |

#### 1.2.1 4P 规则裁定（用户 2026-09-19 拍板，**已生效**）

以下为**正式裁定**，对应 §3 的 R 系列条目。与它们冲突的旧"建议"已作废。

| # | 裁定 | 对应 | 影响 |
|---|---|---|---|
| **D17** | **Turbo 模式：全体生效** | `R-6` | 去掉原版 `if (IsPrimaryPlayer)` 守卫（它是漏写，见 §1.1 事实 1）。⚠️ 实现前须验证 `EnemyProjectileSpeedMultiplier` 是否会在四人各挂时叠加成 ×1.3⁴ |
| **D18** | **Vorpal Gun 暴击率：取自己的即可** | `R-7` | **取消**原版"两人 Coolness 之和"的跨玩家聚合，改为按持枪者自己的 Coolness |
| **D19** | **Mimic 概率：各自算各自的** → ⚠️ **由 `D34` 更新为「取四人均值」** | `R-7` | 原裁定取消求和、各算各的；后经 `D34` 细化为**四人 Curse 取均值**、**判定结果四人一致**（主机权威）。以 `D34` 为准 |
| **D20** | **开宝箱：每个人是独立的** | `R-7`、`D5` | 与 `D5`（每人一份个人份额）一致。现有实现为主机决定 + 客户端视觉重放（`Environment.cs:1057`）；⚠️ **需确认 Mimic 判定是"每玩家独立"还是"主机判定四人一致"**（见 §3 R-7） |
| **D21** | **Spread Ammo：给队友所有武器 +20% 弹药** | `R-8` | 原版"也给另一名玩家"推广为**给全部队友**，全部武器 +20%。防叠加、`ceil` 一致、不加距离限制 |
| **D22** | **开门/战斗房封锁：维持现状，不改** | `R-5`、`D4b` | 重申 `D4b`：分头探索 + 各自封锁是专门设计。**不要**改成"强制同房"或"两人同时推门" |
| **D23** | **Master Round：保持"各自持有各自结算"** | `R-4` | 原版"只影响持有者"天然可推广，**不改**。按 `D5` 每人一份个人份额 |
| **D24** | **死亡玩家不能激活 Blank 神龛：保持** | §2.7.2 | 原版语义天然可推广，**不改**。幽灵/倒地玩家不可交互神龛 |
| **D25** | **合作掉落/弹药倍率：维持 1.5，不按人数放大** | `R-9` 相关 | 详见下方推导。**代码语义已核实**：两者都是**1.5 倍乘数或 1.5 概率分母**，不随人数增长 |
| **D26** | **Boss DPS 上限 4P 倍率 = 2.0**（血量倍率取 1.5） | `R-9` | 沿用原版公式 `(血量倍率 + 2) / 2`，4P 血量倍率取 **1.5** → DPS 倍率 **2.0**。详见下方推导 |
| **D27** | **矿车：四人共乘，只有一人能驾驶** | `R-13` | 原版"两人共乘、一人驾驶"的容量推广（2→4），驾驶权规则不变 |
| **D28** | **每人独立随机装备/品质：采纳** | `D14`、`R-3` | 正式拍板（此前停在"当前建议"）。含：品质档位限 `COMMON..S`；池耗尽允许重复；**主机 slot 0 保留原生掉落、客户端 slot 1-3 独立抽取**这一不对称**保留**，但结算页标注来源 |
| **D29** | **邪教徒 NPC 门禁：取消，全员开放** | `R-10` | 让所有 NPC 服务对所有人开放（店主、铁匠、Tailor、Winchester、Sell Creep、Muncher 等）；**Old Man 恢复给物品**；`Number 2` 的"队友死亡加成"改为**全员存活时失效**（只剩你一个才是孤军） |
| **D30** | **Cultist's Past：4 人 FFA；其他 Past 全员进入** | `R-11` | 邪教徒的 Past 改 4 人 FFA（各 1 把 Magnum、3 心、2 空响弹、保留护甲）；**最后存活者获胜，全员解锁**邪教徒 alt 服装（避免只有一人解锁的挫败）。其他角色的 Past（单人 PvE）改为**四人一起进入**，Boss 血量按人数缩放 |
| **D31** | **Rat 拳击（Punch-Out）：host 单独对战，奖励全队共享** | `R-12` | 招架是逐帧判定（Tail Whip 无黄闪、Heal 只能右拳），网络下不可精确复制。**host 进行拳击对决、其他人在旁观战，奖励全队共享**。实现须**本地判定 + 主机宽容窗口校验时间戳** |
| **D32** | **霸权币：各机独立** | `R-16` | 与 `D1` 一致。元进度是存档级，各机管各自的 |
| **D33** | **解锁/成就/元进度：各机独立，但捷径在会话内按 host 放行** | `R-17` | 各自存档各自解锁；但**只要 host 解锁了捷径，会话内允许全员使用**（host 权威，避免卡进度） |
| **D34** | **Mimic 判定：取四人均值** ⬅️ **取代 `D19`** | `R-7`、`D20` | Mimic **概率** = 四人 Curse 的**均值**（非各自独立、也非求和），判定结果**四人一致**（同一箱子对所有人都是/都不是 Mimic）。**主机权威判定**。这同时回答了 `D20` 遗留的"每人独立 vs 主机一致" |
| **D35** | **速通计时器：不需要** | `Q-12` | 不做 4P 下的"谁是主角"裁定，**相关同步不实现** |
| **D36** | **`COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER` 不保持** | 事实 3、`D26`、`D17` | **移除/不生效**。原版合作把敌人子弹降到 90%，**4P 不采用这个补偿**（即保持 ×1.0）。⚠️ 若沿用 `GameType.COOP_2_PLAYER` 会**自动生效**，必须显式覆盖为 1.0 |
| **D37** | **商店本地扣款：保持；但必须能断线重连恢复** | `D1`、`D2` | 商店**继续本地扣款/本地购买**（`D1` 不变）；**新增要求**：扣款后的钱包状态必须进入**可恢复**链路，断线重连后余额正确（不能因恢复回到扣款前的值） |

---

##### `D36` 影响：敌人子弹速度在 4P 下回到 ×1.0

原版 `Projectile.cs:587-593`：
```csharp
float num = 1f;
if (CurrentGameType == GameType.COOP_2_PLAYER) num = COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER;  // 0.9
s_enemyBulletSpeedModfier = s_baseEnemyBulletSpeedMultiplier * ... * num;
```

→ **裁定：4P 不使用这个 0.9 补偿**，`num` 保持 1.0。

**理由**：0.9 是原版对"**两人共享一块分屏、视野受限**"的补偿。本 mod 每客户端独立相机、且 `D4b` 允许分头探索，**这个受限条件不存在**，所以不需要降速补偿。

⚠️ **实现注意**：若当前沿用 `GameType.COOP_2_PLAYER`，这个 0.9 会**自动生效**（见 §1.1 事实 3）。必须**显式覆盖为 1.0**，不能只依赖"没设置"。

📌 **与 `D17`/`D26` 的联动**：这三条都碰敌人子弹/血量：
- `D26` 血量倍率 4P = 1.5（走 `COOP_ENEMY_HEALTH_MULTIPLIER`）
- `D17` Turbo 敌人子弹 ×1.3，**只由 host 挂一份**（见事实 4）
- `D36` 合作基础子弹速度补偿 = ×1.0（**取消 0.9**）

最终敌人子弹速度 = `基础 × Turbo(×1.3 或 ×1.0) × 1.0`。三者互不冲突，但**必须一起改**，否则会互相掩盖。

---

##### `D37` 说明：商店本地扣款如何做到可恢复

**好消息：现有架构基本已经支持，只需补一处。**

**① 商店扣的是原生钱包字段**
`ShopItemController.cs:506,550,578`：
```csharp
flag3 = player.carriedConsumables.Currency >= ModifiedPrice;   // 检查
player.carriedConsumables.Currency -= ModifiedPrice;           // 扣款
```
→ 扣的就是 `carriedConsumables.Currency`，**不是**收入账本里的字段。所以商店和收入账本是**同一个原生钱包**，不存在"两套账"。

**② 收入账本是"增量式"，不是绝对值覆盖**
`EtgMultiplayerIncome.cs:280`：
```csharp
long delta = commit.CumulativeEarned - wallet.InMemoryAppliedEarned;
```
`Delta` 的注释写明是 "**amount the caller must add to the native wallet**"——即**只加增量**。

→ **所以商店花的钱不会被收入提交冲掉**：收入提交只做"加上新赚的"，从不"设成某个绝对值"。之前 §6.2 担心的"双账"**不成立**。

**③ 恢复链路已经保存了钱包**
`EtgMultiplayerRecoveryState.cs:76`：
```csharp
result.currency = player.carriedConsumables.Currency;   // 存档
```
`:307`：
```csharp
player.carriedConsumables.Currency = inventory.currency;  // 恢复
```

→ **这个字段就是商店扣款的那个字段**。所以商店消费**天然会**被恢复日志保存。

**⚠️ 需要补的一处**：确认 `RecoveryJournal` 的**写盘时机**覆盖商店扣款。因为商店是**本地扣款、不经网络事务**，如果恢复日志只在"收到网络收入提交"时才 `MarkPersistCompleted`，那么**一次纯本地消费可能不会立即触发落盘** —— 断线时若上个快照早于本次购买，就会**回到扣款前的余额**（多出钱）。

**建议**：在 `ShopItemController` 扣款后**主动触发一次钱包持久化**（复用现有 `PersistState.Dirty` → 写盘链路），不必让商店走网络事务。

**验证项**：购买 → 断线 → 重连，断言行余额 = 购买后余额（而非购买前）。

---

##### `D25` 推导：合作掉落/弹药倍率为什么**不按人数放大**

我核对了代码，原版这两个 "1.5" 的**作用方式完全不同**，且都**不是随人数增长的倍率**：

**① 弹药概率 —— `LootEngine.DoAmmoClipCheck`（`LootEngine.cs:183-213`）**
```csharp
float num = baseAmmoDropChance;
if (Coop) num *= RewardManager.CoopAmmoChanceModifier;   // ×1.5
num *= 1f + Mathf.Clamp01(curse / 10f) / 2f;              // curse 修正
// 然后遍历 AllPlayers：只要有任意一名玩家持有非无限弹药枪，num4 = 1，否则 0
num *= num4;
```
→ 是**一次性 ×1.5 的乘数**，作用在"这一层/这次判定"上，**不是每玩家叠加**。而且末段的 `AllPlayers` 循环已经是**全玩家遍历**（原版就只有 2 人，所以写成了 `for AllPlayers`）——4P 下**天然就是"四人中任一人有非无限弹药枪"**，无需改。

**② 清房额外拾取 —— `RoomHandler.cs:1695` / `Dungeon.cs:821`**
```csharp
float num5 = Coop ? CoopPickupIncrementModifier : SinglePlayerPickupIncrementModifier;  // 1.5 vs 1.25
gameObject = (Random.value < 1f / num5) ? <普通奖励表> : <心>;
```
`num5` 出现在 **`1f / num5`** 里，即它控制的是**"抽到普通奖励 vs 掉落心"的分界概率**（1/1.5 = 66.7% vs 1/1.25 = 80%）。它是一个**概率分母**，同样**不是随人数叠加的倍率**。

**结论**：这两个 1.5 在原版就是"**合作模式下的单一常量**"，语义上没有"2 人 → 4 人该放大"的结构。若强行按人数放大（如 4P 给 2.25），会：
- 让弹药/拾取掉落**过量**（4P 火力本就 4 倍，补给再翻倍 → 资源过剩）
- 且由于 `D5`/`D14` 已经是**每人独立一份**（四人各得一份），**实际到手量已是单人思路的 4 倍**——再放大倍率是**双重加成**

→ **裁定：维持 1.5 不变。** 资源充足度通过 `D5` 的"每人一份"解决，不通过放大掉落率。

> 💡 若实测后觉得 4P 仍偏难，**优先调这里**（改 `CoopPickupIncrementModifier`），因为它只影响补给曲线、不影响战斗数值。但**默认维持 1.5**。

---

##### `D26` 推导：Boss DPS 上限取 2.0

**原版公式**（`HealthHaver.cs:429-436`，见 §1.1 事实 2）：
```
cap_actual = cap_base × (COOP_ENEMY_HEALTH_MULTIPLIER + 2) / 2
```
其中 `COOP_ENEMY_HEALTH_MULTIPLIER = 1.25f`（`GameManager.cs:262`）→ 原版 2P 得 **1.625**。

**这个公式是结构性的**：它的语义是"**血量涨多少，允许的输出节奏就按比例放宽**"，所以 4P 应**只调血量倍率，让公式自动跟随**，不引入新常数。

**4P 血量倍率取 1.5** 的理由：
- 原版 2P 用 1.25（+25% 血，但两人火力 = 200%）——**刻意给得保守**，因为原版认为合作时玩家互相干扰、视野变小、救援风险高
- 4P 若线性外推（每多一人 +25%）：3P = 1.5、**4P = 1.75**
- 但 4P 有 `D4b` 的**分头探索**——四人常常不在同一房间，**同时输出不如 2 人集中**，实际有效 DPS 低于 4 倍
- 因此我取更保守的 **1.5**，而非线性外推的 1.75

**代入公式**：

| 人数 | 血量倍率 | DPS 上限倍率 `(h+2)/2` | Keep 层 cap（基础 30） | Forge（基础 78） |
|---|---|---|---|---|
| 1P | 1.0 | 1.0 | 30 | 78 |
| 2P（原版） | 1.25 | 1.625 | 48.75 | 126.75 |
| 3P | 1.375 | 1.6875 | 50.6 | 131.6 |
| **4P（裁定）** | **1.5** | **2.0** | **60** | **156** |

→ **`D26` 裁定：4P 血量倍率 = 1.5，DPS 上限倍率 = 2.0。**

> ⚠️ **注意**：血量倍率 1.5 会**同时**影响 `AIActor.BaseLevelHealthModifier`（敌人实际血量）。这是**有意**的——`D26` 只调这一个常量，让"血量"和"DPS 上限"按原版设计**联动**。
>
> ⚠️ **必须一并确认**：`COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER = 0.9f`（`GameManager.cs:264`，**wiki 未提**）。原版合作把敌人子弹降到 90%。4P 是否继续？**建议保持 0.9**（4P 弹药密度已高，子弹再加速会过难），但**列为可调参数**，跑实测再定。
>
> 📌 **DPS 上限服务端唯一**：这是**每 Boss 的 3 秒滑动累加器**。若四端各算一份，有效 DPS 会**减半**——必须**主机权威**。

> 📌 **`D18` + `D19` 的架构意义**：这两条一起**消解了 §0.1「结论三」提出的跨玩家耦合顾虑**。原版把 Curse（Mimic 用）和 Coolness（Vorpal 用）的**读取**做成求和，是 loot 分歧的核心来源之一。裁定改为"各读自己"后，**不再需要主机权威聚合器**，Curse/Coolness 保持纯每玩家独立——这同时简化了 §2.6.2 的实现形状。

**使用规则**：上表任一条目若与新需求冲突，**新需求不自动生效**——需你显式重新拍板，并在本文档留下带日期的裁定记录。

### 1.3 与 R1–R14 主计划的对接（**先读这节，再看清单**）

`docs/next-round-implementation-plan-2026-09-13.md`（7660 行）是**权威主计划**。本文档是它的**缺口补集与后续 backlog**，不是替代品。

**主计划当前状态**（`PROJECT_STATUS.md:3-18` 批次完成度索引）：R1–R13 **全部完成**，**R14 进行中**（pass 1 已开跑；弱网/soak/overload、交付物矩阵、finding A 未关）。

##### 1.3.1 已被主计划关闭、本文档已同步撤回的条目

| 本文档原条目 | 实际状态 | 证据 |
|---|---|---|
| §2 会话/传输层整节 | ✅ R2/R12/R13 已交付：统一身份（RunId/BranchId/WireSessionId/IncarnationId/OriginBindingId）、双水位、可靠事务、UDP 透明适配、Steam lobby/P2P | `r2-closeout-2026-09-13.md`、主计划 §16.5、`r13-steam-capability-2026-09-19.md` |
| §5 库存/装备 | ✅ R3 关闭货币 escrow/恢复提交；装备分配链路已四开通过 | `r3-closeout-2026-09-14.md` |
| §8.1 环境（破坏物/goop/门） | ✅ R4 关闭 Goop 通路/变性语义/权威基线；R2 关闭可靠环境事务 | `r4-delivery-2026-09-14.md`（离线 cases=38 failures=0） |
| §6 敌人/弹丸/危险终态 | ✅ R5 关闭弹丸模板/mesh 双槽/危险终态 | `r5-*.md` 系列 |
| 性能预算/热路径 | ✅ R6 关闭 | `r6-*.md` 系列（p02–p14） |
| 负载阶梯/soak | ✅ R7 完成（soak 主机 4 条真实失败**已如实记录**） | `r7-load-ladder-2026-09-15.md` |
| §3 玩家呈现/武器 | ✅ R8 关闭（协议 27；皮肤/轮廓/beam） | `PROJECT_STATUS.md` §R8.2–8.6 |
| §9 主动道具 | ✅ R9 关闭（协议 29–31；`EffectProfiles`/`ActiveEffects`） | `PROJECT_STATUS.md` 2026-09-15 R9 三片 |
| §4 死亡/救援 | ✅ R10 关闭（`Lifecycle`/`DeathFx`/`EnemyDeathProfiles`/`BossDeath`） | `PROJECT_STATUS.md` §11.70–§11.88 |
| §10 HUD/结算 | ✅ R11 关闭（`Combat`/`Scoreboard`/`Income`/`DeathSummary`） | `PROJECT_STATUS.md` §11.85–§11.99 |

#### 1.3.2 ⚠️ 一处需要你确认的口径冲突：商店

主计划 §20.2（第 2052 行）把 **Shop/shrine/NPC/特殊交互**写进了实施范围：

> `| Shop/shrine/NPC/特殊交互 | 沿 Environment 做 profile：一次 host 提交、库存/价格/消耗/收益与基线；R1 测试位和 R9 接口承载。未定义分配规则的扩展单列，不自动称全部完成 |`

但 `D1`（`:1194-1196`，2026-09-09，按你要求）明写商店**有意不做同步**且"后续不要当缺陷修复"。

**我的判断是两者不必然矛盾，但口径需你确认**：

- **§20.2 更像"机制分派与占位"**：说的是"沿 Environment 做 profile"这套**机制**由 R9 接口承载，并强调"**未定义分配规则的扩展单列，不自动称全部完成**"——这是给未来扩展留接口，不是承诺商店跨端一致。
- **`D1` 是运行时行为决策**：货架各机独立 RNG、货币本地扣、购买本地完成。
- **实测确认 R9 并未把商店做成同步**：R9 实际交付的是 **11 个 active-item profile**（`ActiveProfileStrike=1` … `ActiveProfileCorpseBlast=11`，`EtgMultiplayerActiveEffects.cs:99-114`），**不含商店购买**。源码中 `BaseShopController` 只出现在三处：`HostCheckpointState.cs:274` / `HostContinuation.cs:246` 的检查点静态数据，以及 `ActiveEffects.cs:1993` 的 **Escape Rope 落点解析**（`activeItemRopeRule = "shop"`）——**没有一处是购买同步**。
- **`ShrineController` 在 `src/` 中零命中**（`grep -rn "ShrineController\|ShrineBenefit\|ShrineCost\|Pray\|Cleanse\|Beholster" src/*.cs` 无结果）。§20.2 里的 "shrine" 是**尚未落地的分派**，不是已完成项。

→ **我的结论**：商店维持 `D1`（不同步）；神龛是**真缺口且尚未实现**。请确认这个口径。

#### 1.3.3 本文档相对主计划的真正增量

主计划 §20.2 只给系统级落点分派，**未展开 wiki 机制层细节**。本文档补的是机制级清单：

1. **Curse / Coolness / 全 20 项属性**（§2.6.2）——§20.2 第 2051 行只写"本地装备能力上报为受接纳 revision，R9 effectSpec/R8 visual profile 消费；**不承诺任意第三方 synergy 自动同步**"。那是**能力上报**，不等于 Curse/Coolness 作为**权威聚合统计**（Mimic 求和、Vorpal 求和）已实现。`src/` 中 `Curse`/`Coolness` **仍零命中**。
2. **Magnificence**（§2.6.3 / §5.12）——主计划全文**未提及此机制**（仅 `:1691`/`:1779` 把"部分受 Magnificence 影响"当作原版源码依据引用）。**全局掉落调控器是本文档独有的发现。**
3. **神龛 14 种**（§8.2）——§20.2 有分派、无细节，实测未落地。
4. **同伴 / Guon**（`I-4`/`I-5`）——§20.2 第 2054 行分派给 R9 owned entity/profile、R11 归属。实测 `ActiveEffects.cs:61-66` 明确**不支持** summon（`CompanionController.Initialize` 需要 ghost 没有的 `PlayerController`）。属 R9 **已声明的范围边界**，非遗漏，但仍未做。
5. **§3 的 R 系列裁定表**——原版 2P 二元规则的 4P 化，主计划未涉及。
6. **模式变体**（§9）——§20.2 未列 Rainbow/Blessed/Challenge/Turbo 的**行为**同步（仅检查点捕获了标志位）。
7. **Rat / 生命分配器 / 秘密房 / Muncher** 等世界交互细节。

#### 1.3.4 建议的使用方式

- **R14 收口期间**：本文档不改动、不干扰。R14 的 §17.1/§17.2/§18 门槛（11 个 P1 逐项关闭、G1–G12、性能合同）是**当前唯一优先级**。
- **R14 关闭后**：本文档作为**下一轮 backlog 候选池**。届时应先按主计划 §20 的格式，把条目转成 P1/P2 编号 + 批次归属 + 联合验证，再开工。
- **§3 的 R 系列**：可在规划期先做裁定，成本低（纯决策），但会解锁 Curse/Coolness/模式变体等多条实现的形状。

**不要把本文档的 🔴 直接当成"主计划漏了"**——其中多数是主计划**刻意留到后续**、或用"未定义分配规则的扩展单列"显式圈出的部分。

---

# 2. 同步清单（按系统）

### 2.0 优先级总览

按"对四人连续通关的阻塞程度"排序。前 4 项是**当前版本的活跃故障**，不是新功能。第 10 项是**待你裁定**而非待实现。

| # | 任务 | 优先级 | 现状 | 归属 |
|---|---|---|---|---|
| **P0-1** | Goop 修复风暴 + 内核接收缓冲溢出（非主机 4~8 fps 元凶） | ⚠️ 阻塞 | 活跃故障 | R14 范围内 → 见 `nonhost-lag-consolidated-2026-09-19.md` |
| **P0-2** | 金币 `claimId` 碰撞风暴（真实会话 31/8447 领取成功） | ⚠️ 阻塞 | 活跃故障 | R3 已交付但**实测仍有此故障** → 需回 R14 或新批次 |
| **P0-3** | 环境请求 ledger 跨层泄漏（H1/H2，假 ACK） | ⚠️ 阻塞 | 活跃故障 | R2/R4 范围内 |
| **P0-4** | 跨房间环境对象注册失败（分头探索 94 次拒绝） | ⚠️ 阻塞 | 活跃故障 | R4 范围内 |
| **P1-5** | 敌人死亡描述符改为可靠投递（死亡动画不完整） | 🟡 高 | 活跃缺口 | R10 范围内（描述符 TTL/重传未做） |
| **P1-6** | 蓄力/光束弹丸队友不可见 | 🟡 高 | 活跃缺口 | R5/R8 范围内（`CaptureLocalPlayerShot` 排除） |
| **P1-7** | 同伴/宠物同步（狗、龟、猫头鹰） | 🔴 高 | R9 已声明边界 | **R9 明确不支持**（无 ghost 的 `PlayerController`） |
| **P1-8** | Curse / Coolness 权威聚合统计 | 🔴 高 | 未实现 | **主计划未覆盖 → 本文档增量** |
| **P1-9** | 神龛交互同步（14 种） | 🔴 高 | 未实现 | **§20.2 有分派无落地 → 本文档增量** |
| **P2-10** | 🤔 每人独立随机品质/装备（`D14` 未拍板） | 🤔 待裁定 | — | — |
| **P2-11** | 宝箱完整同步（复活箱、彩虹箱、协同箱、Glitch 箱） | 🟡 高 | 部分 | R4 覆盖开通箱，特殊分支未覆盖 |
| **P2-12** | Magnificence 全局掉落调控器 | 🔴 中 | 未实现 | **主计划全文未提及 → 本文档独有发现** |

> ⚠️ **P0-1/P0-2 的特殊性**：这两项在 R3/R4 的批次记录里**已标为交付**，但 `docs/nonhost-lag-consolidated-2026-09-19.md` 有**实测反证**（fps 4.3–8.8、31/8447 领取成功）。按主计划 §18.3 的证据层级，这属于"实现完成，专项待验"或"专项通过，全局 DoD 待联合回归"——**不应因为批次表写了"完成"就认为已解决**。R14 收口时必须重新裁定。
>
> 原 P1-10「商店购买同步」已**移出清单**：`D1` 明确商店有意不同步且不得当缺陷修。若改变需先重新拍板（见 §1.3.2 口径冲突 + §3 的 R-1/R-2）。
> 原「宝箱」中的 synergy 赌博箱/彩虹箱分支保留为真缺口（`:1193` 记录了"未覆盖"），但**商店相关分支**属 `D1` 范围。

### 2.1 会话 / 传输层 `✅ R2/R12/R13 已交付`

**现状**：UDP 直连 + Steam P2P 双传输；`0x01..0x0F` 会话族完整；ROSTER 24B 带 epoch/revision 隔离；HELLO 带稳定参与者 GUID + 进程 GUID；恢复日志 44B 头 + SHA256 + 原子替换 + `.bak`；主机检查点捕获原生库存/统计/RunData/商店静态数据/模式标志。

**R2 交付的统一身份模型**（主计划 §3.2）：`RunId`（一局）/ `BranchId`（检查点历史，显式回滚产生新值）/ `sessionEpoch` / `WireSessionId`（一次主机会话）/ `ParticipantId`（正常重连保持）/ `ProcessIdentity` / `IncarnationId`（一次被接纳的连接）/ `OriginBindingId`（会话内短映射）/ `FloorGeneration`。身份与协议在 R2 冻结，后续批次不得私改。

**R12 交付**：`ITransport` 透明适配，`ReceivedPacket.peer`（`PeerHandle`）取代 `IPEndPoint`；`peers` 改为 `Dictionary<PeerHandle, Peer>`；`activeTransport` + `TransportKind`，**一局固定一种 transport**，会话已绑定即拒绝切换（不合成地址、不静默回落 IP）。
**R13 交付**：Steam Lobby/邀请/P2P 走同一 `ITransport`；恢复存档地址改为连接身份文本（接受 `ip:port` 与 `steam:<id>`）。

| 文件 | 职责 |
|---|---|
| `EtgMultiplayerTransport.cs` | `ITransport` 抽象 + `PeerHandle` |
| `EtgMultiplayerUdpTransport.cs` | 监听/连接、端口 +1..8 避让 |
| `EtgMultiplayerSteamTransport.cs` / `SteamLobby.cs` / `SteamBridge.cs` | Steam P2P + 大厅状态机 + 真实回调 |
| `EtgMultiplayerIdentity.cs` | HELLO、双 GUID、`OriginBindingId` |
| `EtgMultiplayerSession.cs` | ROSTER / 槽位 |
| `EtgMultiplayerReliableStream.cs` | 可靠流 |
| `EtgMultiplayerRecovery*.cs` / `HostCheckpointState.cs` | 断线恢复 + 主机检查点 |

**TODO**

- [ ] **S-1** ⚠️ 可靠流三处缺陷：`H6` 非终态 ACK 重传覆盖、`H7` 重复键重入蒸发、`H8` 客户端重连序号空间错位导致 `NeedBaseline` 死锁（`EtgMultiplayerReliableStream.cs:241,257-288,546-560,581-592,609-624`）——**R2 已交付但仍存在**，属 R14 或新批次范围
- [ ] **S-2** ⚠️ 双传输残留：Steam↔UDP 混用时旧对等端能进入新会话（`M9`）。R12 已声明"一局固定一种 transport"，此为残留
- [ ] **S-3** 🟡 会话级迟到加入（late join）——主计划 G10 门槛要求；多个 PROJECT_STATUS 头部仍列为未关。注意 `H4` 迟到者的未共享拾取物对全队不可见
- [ ] **S-4** 🟡 **Steam 跨账号真实 P2P 未实测**（R13 明确标注，需两个独立 Steam 账号/两台机器/不同网络出口实测建房→邀请→加入→`+connect_lobby` 冷启动→满房/拒绝/取消/房主离开→跨 NAT relay `m_bUsingRelay`→重连）。单账号探针、同机四开、UDP 回归**都不能代替**
- [ ] **S-5** 🟡 快速重开后的首层检查点缺失（原版销毁旧角色后前置挂钩采不到上一局库存）
- [ ] **S-6** 🟡 公网四机连续通关从未验收——现有全部证据是同机四进程 + 真实 UDP 回环 / 弱网代理（符合主计划 §18.3「外部条件缺失」状态）

---

### 2.2 玩家状态 / 呈现 `✅ R8 已交付，2 处缺口`

**现状**：位姿包 24B + 8B 尾 + 24B 武器尾（`[6]` flags：`0x01` FlipX / `0x04` 潜行 / `0x08` 替代外观）；clip 索引 + 帧相位 + sprite 锚点补偿 `round(localPos.x*8)+128`；实体插值与采样历史；`EtgMultiplayerPlayerPresentation.cs` 单写入者决策（带修订号，迟到的可见不能覆盖更新的隐藏）；轮廓颜色 `slot×0.55`；武器描述符带 content hash；`EtgMultiplayerPlayerMeshes.cs` 分块 mesh（72 顶点/块，≤2048 顶点，48KB/tick 预算）；4 类原生光束 + AWP 拖尾已像素验证。

**TODO**

- [ ] **P-1** 🔴 **蓄力武器弹丸队友完全看不到**（弓、弩、蓄力炮、光束）。根因：`CaptureLocalPlayerShot`（`EtgMultiplayerPlayerShots.cs:137-147`）多重排除把 `BeamController` 与 `tk2dTiledSprite` 整类挡在 `0x77` 之外，且无延迟补捕。修复方向：① 移除排除 + 对 sprite 未就绪的弹丸做延迟重捕；② 或让蓄力弹走 mesh 通道
- [ ] **P-2** 🟡 换弹 / 蓄力 / 光束 End 的次级动画仅部分覆盖（`0x7A` mesh-ending 前三帧定向丢包已修）
- [ ] **P-3** 🟡 投掷中死亡 / 重连未覆盖
- [ ] **P-4** 🟡 Eevee 专用轮廓未测
- [ ] **P-5** ⚠️ `M5` `collectionHash` 负缓存污染（`EtgMultiplayerWeapons.cs:763`）会**永久**让某把 mod 枪不显示
- [ ] **P-6** 🟡 低帧率下受击闪白衰减时间线不精确（协议 55 已改为事件驱动）
- [ ] **P-7** 🔴 冻住/魅惑的覆盖色通道缺失；中毒在客户端**没有任何表现通道**

---

### 2.3 生命 / 伤害 / 死亡 / 救援 `✅ 已实现`

**现状**：`EtgMultiplayerVitals.cs` 每端自持 HP/护甲、上报累计值 + 单调序号（`0x34` 104B / `0x35`）；`EtgMultiplayerCombat.cs` 客户端命中上报在主机原生 `HealthHaver` 上重放、有界序号窗口防重复扣血；`EtgMultiplayerLifecycle.cs` 显式状态机 `Alive→Downed→Reviving→(Cancelled|ReviveCommitted)→Recovering→Alive`，56B 记录带 `lifeRevision`，救援 = 2.5u 内长按 3s、`0x61` 0.5s 脉冲；`EtgMultiplayerTargets.cs` 为主机侧三名远端玩家创建仅用于原生视线/瞄准的代理碰撞体。

**TODO**

- [ ] **V-1** 🟡 环境伤害（毒、火、陷阱、深渊）不自动归属给某玩家
- [ ] **V-2** 🟡 冻住 / 碎冰 / 连锁碎裂的死亡变体部分缺失（受预制体动画库限制）；`deathEffect` 在本 build 实测从未被设置
- [ ] **V-3** 🟡 多弹丸同帧接触同一玩家的裁决（原版多人同弹规则）
- [ ] **V-4** 🔴 命中类型 VFX（`VFX_Explosion_Flare_Shard_*` 系列）未实现
- [ ] **V-5** 🟡 倒地玩家的救援提示与原生 UI 在不同分辨率/长名字下的排版（部分修过）

---

### 2.4 库存 / 装备 `✅ 强，但 2 个真实 bug`

**现状**：`0x50..0x5A` 完整掉落/拾取/分享事务；主机仲裁、单赢家、持续重发、地面物周期补播、ACK 跨换层持久；墓碑账本 + Bloom 过滤器防复活已删除实体；装备状态 `kind 1=枪 / 2=被动 / 3=主动 / 4=消耗品`，有类型标签的序列化（无 CLR 类型名、无任意对象图）；按 (session, token, slot) 的**确定性个人掉落**（仅装备类），消耗品为精确复制共享。

**TODO**

- [ ] **I-1** ⚠️ **`H3` 拾取结算前置条件不满足时永久丢奖励**（含 Boss 奖励）。`EtgMultiplayerPickups.cs:807` `FinishClientPickupOutcome` 在 `mine==true` 但 `!LocalVitalsReady() || mySlot==0 || localDowned || settlementPending || settlementFinalized` 时直接 return，**没有任何 tick 会再调用它**；且 `HandlePickupRemove:784` 对已登记的 id 也直接 return，主机重发被吞。→ 玩家恰在此刻倒地/结算 → 该装备永久消失
- [ ] **I-2** ⚠️ **`H4` 迟到加入者的未共享拾取对全队不可见也不可共享**。`RegisterPersonalWorldLoot`（`WorldLoot.cs:590-608`）只为主机已知 slot 生成个人副本；迟到者在主机侧无条目，三条共享路径全部要求 `netPickupsById` 有对应条目
- [ ] **I-3** 🟡 胶带合枪（duct-tape merged gun）的完整 volley 不支持，丢弃会被拒绝
- [ ] **I-4** 🔴 **同伴 / 宠物 / 随从无专用同步**。源码注释已自述原因（`EtgMultiplayerActiveEffects.cs:61-66`）：`CompanionController.Initialize(PlayerController)` 需要真实 `PlayerController`，而 host 对远端玩家只有 ghost（销毁所有 MonoBehaviour），且 `CompanionController.Update` 里有**无保护**的 `m_owner.companions.Count` 解引用（主计划 `:2391-2392` 记录）。影响：狗（Hunter）、龟（R2G2）、猫头鹰、Ser Junkan 等**队友完全看不到**。
  > 📌 这属 **R9 已声明的范围边界**（§20.2 第 2054 行分派给 R9 owned entity/profile），**不是遗漏**。要做得先解决"host 侧无远端 PlayerController"这个结构问题（或改成由各客户端本地重建伴侣表现）。
- [ ] **I-5** 🔴 **Guon 石**（红/玻璃/白/清）零命中——原版有独立环绕与破裂逻辑，同属 companion/owned-entity 范畴
- [ ] **I-6** 🔴 **协同（Synergy）跨玩家共享规则未实现**。原版：被动只惠及拾取者，但**协同可共享**；Gunslinger 在场时 `Lich's Eye Bullets` 对两名玩家同时生效。
  > ⚠️ 注意协同的**属性重算**是本地触发的（`:1047` 确认 shell casing 走本地演算、`NextRecalc` 由伤害/拾取/切枪触发）。若协同共享涉及跨玩家属性联动，会与 `C-4`（属性重算事件同步）耦合。**4P 语义未定 → 见 R-7**
- [ ] **I-7** 🟡 主动道具冷却状态未在各 peer 复现；持久效果无基线；无取消路径；`EffectProfiles` 明确不支持：反射器、火焰/中毒概率与效果、自定义弹丸回调
- [ ] **I-8** 🟡 召唤类主动道具（`Summon`/`Companion` 类）不支持
- [ ] **I-9** 🔴 `AdditionalItemCapacity` 为负时原版会**静默删除**主动道具——需保证各端一致
- [ ] **I-10** 🔴 无限弹药武器语义（Dart Gun 不破秘密墙、Casey、Microtransaction Gun 无视弹药上限、Blasphemy 近战、光束以 ROF 作第二伤害乘数、蓄力武器）各自需要专门处理，通用"枪 = 弹匣 + 换弹 + 弹丸"模型不成立

---

### 2.5 世界 / 敌人 / Boss `✅ 广泛，若干缺口`

**现状**：`0x10` 敌快照 16B/敌（id、x/y 1/8、flip、clip、frame、seq），按预算分块 72 条/块；`0x11` 移除、`0x13` 出生（含位置）、`0x14` 请求、`0x1A` 死亡（14B 含 tint+RGBA）；客户端冻结原生 AI/动画播放器，只更新 sprite 帧与深度；`0x8B` 敌人状态（8B，用原生 `RegisterOverrideColor`）；`0x7B` 视口上报 44B @10Hz 驱动远端传送（`TeleportBehavior` / `SpectreTeleportBehavior` / `ShelletonRespawnController` 三处打补丁）；`0x70` Boss 状态 80B；`0x75/0x76` Boss 组装 128B + 入场门禁；`0x74` 房间状态 8B；`0x81` Spectre 相位机。

**TODO**

- [ ] **W-1** ⚠️ **`P1-5` 敌人死亡描述符走单发不可靠 UDP**（`EtgMultiplayerMod.cs:2255`），无重传、TTL 仅 5s、pending 上限 256。丢失后回退 `FindDeathClip` legacy 顺序（`DeathFx.cs:307`），对多方向变体/冻结/碎裂解析不出正确 clip → **战斗越密死得越难看**。修复：走 `ReliableTransactionStream` 或至少绑定终端重发到 ACK；终端到达而描述符未到时应**短暂挂起**而非立即回退
- [ ] **W-2** 🔴 **Jammed（诅咒敌人）变体完全未同步**。原版：生命 `health*3.5+10`（上限 `175*层倍率`）、伤害整颗心、移速与射速 +50%、冷却 −33%、获得接触伤害；Jammed Boss `health*1.2+100`。依赖 Curse 同步（§2.6.2）
- [ ] **W-3** 🔴 **Veteran 变体**（Veteran Bullet Kin / Shotgun Kin / Blue & Green Bookllet）随 Curse 出现率上升，未同步
- [ ] **W-4** 🔴 **敌人血量缩放未校验一致**。层倍率：Keep ×1.0 / Gungeon Proper ×1.3 / Oubliette ×1.3333 / Black Powder Mine ×1.6 / Abbey ×1.6666 / Hollow & Rat's Lair ×1.85 / Forge & Bullet Hell ×2.1
- [ ] **W-5** 🔴 **Boss DPS 上限未实现**（每 3 秒窗口）：Keep/Oubliette 25 / Gungeon Proper & Abbey 35 / Mines & Rat 50 / Hollow & R&G 58 / Forge 65 / Bullet Hell 70；**合作模式 +70%**；单发上限 = 上限 ×3；Boss Rush 无上限；Glass Cannon / Makeshift Cannon / Yari Launcher / Boxing Glove 三星拳 / High Kaliber 灵魂 / 单发 ≥1000 伤害 无视上限。4P 需重新标定
- [ ] **W-6** 🔴 **普通敌人单发伤害上限 300** 未实现（Boss Rush 无、单发 >1000 无视）
- [ ] **W-7** 🔴 **难度限制器**：未击败 High Dragun 且到过 Forge <5 次时，每敌人有 `10% − 2%×到访次数` 概率被移除
- [ ] **W-8** 🔴 **特殊出生行为**：Ashen Bullet/Shotgun Kin 30% 伪装成灰烬破坏物；Chancellor 受击后血量设为 1（Revenge 变体 20）；Keybullet Kin / Chance Kin 逃跑并掉钥匙/随机拾取物（Jammed 时掉落翻倍）；Red-Caped Bullet Kin 逃跑可解锁 The Bullet
- [ ] **W-9** 🔴 **敌人状态效果实体级同步**：Buff（+200% 血 / +50% 移速 / −33% 冷却，Gunsinger 来源）、Fire（4 DPS 4s，Leadbulon/Fallen Bullet Kin/Wine goop 10 DPS 10s）、Green Fire（4 DPS 120s）、Poison（5 DPS 10s）、Charm（打其它敌人，子弹仍伤玩家，Boss 免疫）、Encheesed（减速至完全停止 + 奶酪池）、Fear、Slow、**Freeze**（冻结伤害 = 基础血量 1/3，Boss 只减速永不冻结且累积抗性）、Stun（Boss 免疫）、Weakened
- [ ] **W-10** 🔴 **Jammed 敌人红黑发光覆盖色**（依赖 §2.6.2 与 W-2）
- [ ] **W-11** 🟡 多部件 Boss / 小怪部分覆盖；分身与独立子渲染器未全覆盖
- [ ] **W-12** 🟡 Boss 多阶段竞技场切换（Lich 抓取换场、Dragun 进阶第三阶段、Rat 拳击阶段）未完整覆盖
- [ ] **W-13** 🔴 **Rat 拳击阶段**（Punch-Out）零命中——该阶段把邪教徒绑起来变无用，4P 语义需重新设计
- [ ] **W-14** 🟡 `M2` `EndBossPortraitEarly` 每帧调用

---

### 2.6 经济 / 掉落 / 隐藏统计 `⚠️ 有活跃故障 + 大片空白`

#### 2.6.1 货币 `🟡`

**现状**：`EtgMultiplayerCurrency.cs` 2358 行，主机权威**累计收入提交**（commitSeq + cumulativeEarned），按参与者钱包 + 双层水位（内存 vs 持久日志），按接收者持久 ACK 命名参与者 + 化身，claim 事务记录答案，coin 终局账本免疫迟到出生，escrow。金币来源为主机校验的 `(sourceEventId, ordinal)` 对；客户端播报的金币按**主机**价值铸造。

- [ ] **E-1** ⚠️ **`P0-2` claimId 碰撞风暴**。两端 `nextCoinClaimId` 都从 1 开始（`EtgMultiplayerCurrency.cs:619`），主机按 claimId 作答 → 应答交叉。实测 **8426 次重复应答，8447 次领取仅 31 次成功**（`docs/nonhost-lag-consolidated-2026-09-19.md` §3.3）。这是功能性故障，不是理论问题
- [ ] **E-2** ⚠️ `H5` claim 应答跨连接代际丢失 → 交易饿死
- [ ] **E-3** 🟡 `L3` `worldCoins` ≥1024 静默丢弃
- [ ] **E-4** 🔴 **Hegemony Credits（霸权币）未作为共享钱包同步**。目前修了原生 HUD 隐藏 bug，让每人看见**自己**的钱包。⚠️ **但这是否算缺口取决于裁定**：霸权币是**元进度货币**（存档级，用于解锁），而 `D1` 已确立"货币本地扣除、各机独立"的哲学。若元进度也走各机独立，则**这条不是缺口**；只有当你希望四人共享元进度时才需要同步。**已由 `R-16` 裁定：各机独立**（与 `D1` 一致），故此项**不是缺口**
- [ ] **E-5** 🔴 **Shell 掉落细节**：自爆敌人不掉币；陷阱/吊灯/桶击杀给得更少；战斗中结束后自动吸附（可卡住）；掉进深渊会在玩家头顶重现并自动拾取；Loot Bag 的币不自动拾取且会消失

#### 2.6.2 Curse / Coolness / 全属性 `🔴 完全未实现`

> ✅ **本节的形状已被 2026-09-19 的裁定简化**（`D18`/`D19`，见 §1.2.1 / §3 R-7）：
> - **Vorpal 暴击取持枪者自己的 Coolness**（取消"两人求和"）
> - **Mimic 概率按各玩家自己的 Curse 算**（取消"两人相加"）
> - **不再需要跨玩家聚合器**。Curse / Coolness 保持**纯每玩家独立**，只读自己的值。
>
> 这让 C-1/C-2 从"需要设计聚合规则"降级为"**只需每玩家各自的值**"。

**grep 零命中：`Curse`、`Coolness`。** 这是当前最大的系统性空白。

**原版 Curse 效应（每点）**：Jammed 敌人概率（0 点 0% → 1 点 1% → 5 点 5% → 9 点 25% → 10+ 点 50%）、Jammed Boss 概率（7 点起 20%、9 点 30%、10+ 50%）、Mimic 概率 +2.1%/点（**无上限**，47 点全是 Mimic）、带引信宝箱 +5%/点、清房掉落概率 `(1+coolness−curse)%`、弹药概率 ×`(1+curse/20)`、≥1 点可免 100 Shell 进黑市、**10 点召唤 Lord of the Jammed**（不可杀、追击、八向弹幕；只在**属性重算**时生成；商店内所有物品变为不可购买；穿过 Clone 重生持续跟随）。

**Curse 来源**：Big Boy +1、Blank Bullets +1.5、Blood Brooch +1、Bracket Key +1、Cursed Bullets +1、Elder Blank +2、Holey Grail +1、Katana Bullets +1、Knife Shield +1、Lament Configurum +1、Scouter +1、Shelleton Key +1、Sixth Chamber +2、Yellow Chamber +2；Boxing Glove +1、Casey +2、Excaliber +2.5、Fightsabre +2、Huntsman +1、Shellegun +1、Stone Dome +1、Unicorn Horn +1、Wood Beam +1、**Finished Gun +5**；Ammo Shrine +3.5、Angel Shrine +1.5、Dice "Cursed" +5、Hero Shrine 设为 9、Cursula 购买 +2.5（+物品自身）、Witches +2、砸镜/开镜 +3.5、偷窃 +1、Badge 警察 +2、Spice +0.5 后 +1、Cormorant +3、诅咒罐 +1/罐。

**原版 Coolness 效应（每点）**：主动道具冷却 −5%（上限 −50%）、宝箱引信 −2.5%（上限 −10%）、清房掉落基础概率 `(1+coolness−curse)%`、Vorpal Gun 暴击率。来源：Ballot +3、Heart of Ice +2、Ice Cube +3、Iron Coin +2、Magic Sweet +3、Orange +2、Sunglasses +2、Cigarettes +1/次、Old Goldie +1、Rad Gun +2、Shades's Revolver +3；协同 Kung Fu Hippie +1.33、Pretty Good +2、Spicy D-Boys +2。

**清房掉落 ramp**：起始 `(1+coolness−curse)%`，每清一个房间未得奖励就加约 9%，上限第 1 层 85% / 其它层 80%；掉出奖励后回到基准。84 coolness（第1层）/79（其它层）立即触顶。

**TODO**

- [ ] **C-1** 🔴 **建立每玩家 Curse 权威值**。✅ 已裁定**无跨玩家聚合**（`D19`：Mimic 按各自 Curse 算）——只需每玩家自己的值同步到该玩家自己的判定路径
- [ ] **C-2** 🔴 **建立每玩家 Coolness 权威值**。✅ 已裁定**无跨玩家聚合**（`D18`：Vorpal 取持枪者自己的 Coolness）
- [ ] **C-3** 🔴 **物品 → Curse/Coolness 的完整映射表**（上文两份清单），并保证拾取/丢弃/使用 Cigarettes 时两边同步
- [ ] **C-4** 🔴 **属性重算（recalculation）作为离散事件同步**。原版属性不重算不生效；重算触发于受伤、拾取/丢弃任何物品或枪、切枪等。**不同步这个事件会导致 Lord of the Jammed 在不同玩家屏幕上出现/消失时机不同**，且冷却/伤害值静默漂移
- [ ] **C-5** 🔴 **Lord of the Jammed 生成与追击逻辑**（含商店封锁、穿 Clone 重生）
- [ ] **C-6** 🔴 **全 20 项属性同步**：移动速度(7)、射速(1)、**精准度(1，反向：越高越散)**、生命(3/机器人0)、冷却、伤害(1)、弹速(1)、弹药上限倍率(1/飞行员1.1)、**换弹速度(1，反向：越高越慢)**、穿透(0，向下取整)、击退(1)、冷却、**附加弹匣**(0)、弹跳(0)、**每层附加空响弹**(0)、弹丸尺寸(1)、翻滚伤害(0)、对 Boss 伤害(1)、翻滚速度(1)、其它
- [ ] **C-7** 🔴 注意反向语义：Accuracy 与 ReloadSpeed 是"越高越差"，Piercing 向下取整，AmmoCapacity 四舍五入——同步时别按"越高越好"处理

#### 2.6.3 掉落调控：Magnificence `🔴 完全未实现`

**这是最容易被忽略、但影响最大的一项。** 原版两个分量：

- **Item Magnificence**：局开始为 0，每拾取一个**新实例**的 A/S 物品或枪 +1，跨层保留，丢弃不减少
- **Generated Magnificence**：= 本层生成的红箱 + 黑箱数量；开掉/打掉其中一个就减少；**不跨层**

A/S 奖励的降级概率：`(1 − (0.006260342 + 0.9935921·e^(−1.626339·[itemMag+GenMag]))) × 100%`
**层生成宝箱用 `itemMag + GenMag×2`。** 取值：0→0%、1→79.84%、2→95.53%、3→98.62%、4→99.23%、5→99.34%。降级后只重掷到 D/C/B。

- [ ] **M-1** 🔴 **主机权威的全局 Magnificence 计数器**。四人所有拾取必须汇入**同一**计数器，否则掉落分布会剧烈分歧
- [ ] **M-2** 🔴 层生成时统计红/黑箱数量写入 Generated Magnificence；开箱/破坏时递减
- [ ] **M-3** 🔴 按降级公式重掷质量
- [ ] **M-4** 🔴 已知原版 bug：层间保存/退出会**重置** Magnificence 为 0（可利用）；Gunslinger 载入会重算；基础心容器物品不计数；Lament Configurum 虽是 B 但计数；Seven-Leaf Clover 对宝箱房覆盖

#### 2.6.4 掉落 / 宝箱 `🔴 大片空白`；商店 `🛡️ 受保护`

**清房奖励原版数值**：
- 弹药概率 = 层概率（第 1 层 6%、第 2/Oub/3/Abbey 8.5%、第 4/5/6 层 9%）× **合作 ×1.5** × `(1+curse/20)`；50% 普通弹 / 50% 散弹
- 额外拾取概率：单人 20%、**合作 30%**，权重表：半心 36.06%、钥匙 24.36%、全心 4.345%、护甲 6.09%、Supply Drop 0.03045%、Map 0.03045%、空响弹 10.64%、弹药 3.045%、霸权币 0.1479%、银币(5) 6.09%、金币(50) 0.1479%、玻璃 Guon 石 9.1176%

**宝箱**：质量色 棕=D / 蓝=C / 绿=B / 红=A / 黑=S；宝藏房箱必锁且必出物品或枪（每层一个出枪一个出物品）；引信（+5%/curse，−2.5%/coolness，上限 −10%，水/毒/血等任意非油 goop 可灭火）；棕箱 73.89% 多掉 1 件 / 1.23% 掉 3 / 0.24% 掉 6；蓝箱偏物品；同时最多 1 把枪。

**破坏宝箱产出权重**（`Chest.OnBroken`）：Junk 0.6（有 ≥1 钥匙 ×1.2；未解锁 Ser Junkan 时 20% 被替换；最终权重减去 Gold Junk 权重）、半心 0.2、爆炸 0.1、Gold Junk 0.005（持 Ser Junkan ×3）、Ser Junkan 0.01、随机物品/枪 0.1。Book of Chest Anatomy 改写为：无 Junk/Ser Junkan/爆炸、45% 随机拾取、50% 普通表物品/枪、5% 同质量物品/枪。

**特殊箱**：Synergy 箱（拯救 Synergrace 后约 5%）、Rat 箱（需 Rat 钥匙）、**Rainbow 箱 0.0333% 替换任意普通箱**（必不锁，8 件 B–S）、Secret Rainbow 箱 0.0333% 替换棕箱、Truth 箱（Albern 秘密房）、**Glitched 箱 0.1%/箱**（送玩家去打 Glitched Beholsters，巨额奖励）、Cache of the Ammulich。

**Mimic**：基础 2.25%，**+2.1%/curse，无上限**（47 点全 Mimic）；**合作模式两人 Curse 相加**；前置要求存档总游戏时长 ≥2 小时；Ring of Mimic Friendship 阻止、Mimic Tooth Necklace 强制（对 Rat 箱语义相反）；射击唤醒不造成伤害；钥匙用在 Mimic 上浪费；Trusty Lockpicks 永不唤醒。

**商店（Bello）**：主柜台 3 个随机拾取 + 0–3 个额外物品/枪/拾取，空格填充率 95%/50%/20% 独立；物品 50/50 物品 vs 枪；**S 级永不出现在商店，Original 档位下 A 级也不出现**；侧桌：空响弹 40.82% / 玻璃 Guon 8.16% / Map 2.04% / 空 48.98%；**永远至少有 1 把钥匙在售**（Forge 除外，那里是铁匠）。激怒 Bello：第 1 枪警告、第 2 枪拔霰弹枪且**价格翻倍**、第 3 枪开火后把玩家传送走并消失；**一旦离开本局永不再现**。偷窃被抓 → 本局不再出现但不攻击。Lord of the Jammed 进店也会让他消失（下层回来）。**玻璃柜**（Gungeon Proper）：Prime Primer 110 / Gnawed Key 1000（可跨局支付）。**Payday 物品** 9999 shells，必须偷。

> 🛡️ **以上商店数值仅作为「若 D1 被推翻时需要什么」的参考资料保留，不是待办。** 当前设计是各机本地 RNG 各自生成，**不需要**这些数值跨端一致（`D1`）。

**商人定价**：层倍率 Keep 100% / Oubliette & Gungeon Proper 120% / Abbey & Mines 140% / Hollow 150% / Forge 160%；基础价 玻璃 Guon 10、半心 & 空响弹 20、护甲 & 钥匙 25、全心 & 弹药 30、D 35、C 45、B 65、A 90、S 120；折扣 Goopton/Trorc −20%、Cursula −50%、黑市 −50%。偷窃：Bello 第 1 次 100% 未被发现、第 2 次 50%、之后 20%；其它商人首次 100% 之后 20%；每次 +1 curse；10 次偷窃解锁 Woodsie Lord + Shelleton Key。

> 🛡️ 定价同理：**本地扣除**（`D1`），不需要定价同步。但 **Cursula 购买 +2.5 curse** 属 Curse 系统（§2.6.2），那部分**需要**同步——因为 Curse 影响 Mimic/Jammed 概率，而 Mimic 判定是主机权威的。

**TODO**

- [ ] **L-1** 🔴 **清房奖励判定主机权威**（弹药 + 额外拾取权重表 + 合作倍率），避免各端各掷
- [ ] **L-2** 🔴 **引信宝箱**同步（引信时长、灭火、爆炸）
- [ ] **L-3** 🔴 **宝箱质量/内容主机权威**，含上面全部特殊箱分支
- [ ] **L-4** 🔴 **破坏宝箱产出表**（含 Book of Chest Anatomy 改写）
- [ ] **L-5** 🔴 **Mimic 判定**（含合作 Curse 求和裁定，见 C-1）。**注意**：宝箱 Mimic 在主机变形成敌人后走既有敌人同步（`:1191`），这部分已工作
- [ ] **L-6** 🛡️ **商店购买——`D1` 受保护：有意不做同步。** 本节原列的四项（主机权威货架 / 价格 / 售罄广播 / 共享钱包扣款）**全部与决策相反，已撤回**。现状（各机本地 RNG 各自生成货架、货币本地扣除、购买本地完成）是设计哲学而非缺陷。隔离性已逐路径审计通过。**不要修。**
- [ ] **L-7** 🛡️ **Bello 激怒/离开状态——`D2` 已接受的边界。** 检查点已保存 `MainShopkeepStealChance` / `MainShopkeepItemsStolen` / `EmptyFutureShops` / `HasDroppedSerJunkan`（`EtgMultiplayerHostCheckpointState.cs:304-308`），**跨层/重连持久是设计内的**；会话内不跨端一致是**已接受的边界**。不要修。
- [ ] **L-8** 🛡️ **偷窃判定与 keeper 愤怒**——同 `D2`，客户端本地生成后走既有敌人放逐路径，**已接受不跨端一致**。不要修。
- [ ] **L-9** 🔴 **Sell Creep**（按品质换币）——**非商店同步范围**，是独立的武器换币交互，真缺口。但 Annex NPC 池的**选择过程**若走商店 RNG，则受 `D1` 保护；需先确认它走哪条路径再决定动不动
- [ ] **L-10** 🔴 **Muncher / Evil Muncher**（吃枪换枪，绿 2 把 / 红 10+ 把；Blessed 局禁用）——真缺口，与商店无关
- [ ] **L-11** 🔴 **钥匙 / Cell Key / Rat Key** 的锁具与门（lock-a-doora 1 钥、Oubliette 活板门 2 钥、Rat 通道 Gnawed Key、Cell 锁、Rat 箱）；Cell Key 在某层生成 cell 锁时同层掉落且自动拾取
- [ ] **L-12** 🔴 **生命分配器**（`HealthDispenser`，grep 零命中）：满血时交互存心、下层入口与商店取回、**每层重置**、地图左下角画半心、Forge 在电梯房出现、Bullet Hell 入口与 Lich 前房也有；只差半颗心时捡全心**不存**半颗
- [ ] **L-13** 🔴 **Spread Ammo 跨玩家加成** ✅ **已裁定（`D21`）**：给**全部队友**的所有武器 +20%。原版给当前枪 50%、其它枪 20%。实现须防叠加、`ceil` 一致、不加距离限制
- [ ] **L-14** 🔴 **Resourceful Rat 偷窃逻辑**（grep 零命中）：离开房间时偷地面护甲/弹药/物品/枪（**永不偷生命、空响弹、钥匙、霸权币、玻璃 Guon、Master Round**）；留下嘲讽纸条；快速返回则消失且不再尝试**除非玩家离 ≥2 个房间**（相连房间无论走廊多长都算相邻）；Ring of the Resourceful Rat 补偿；带 Resourceful Indeed 协同或击杀 Rat 则不偷。**已知合作 bug**：邪教徒捡起 Rat 正在偷的物品会让 Rat 软锁到下层
- [ ] **L-15** 🔴 **Master Round**（无伤击杀本层 Boss；I–V 给心容器，机器人给 1 护甲；**合作模式下只影响持有者**；可丢弃并再拾取得到一个**空**容器；Sell Creep 3 shells；Rat 不可偷）
- [ ] **L-16** 🔴 **Boss 奖励优先级**：本层未拾取过枪则必掉枪；第 1 层 ≤3 把枪 → 80% 枪；库存 ≤2 把枪 → 70% 枪；否则 37.5% 枪 / 62.5% 物品；另掉 0–3 个拾取物（心/弹药/钥匙）
- [ ] **L-17** 🔴 **彩虹箱单人挑选锁定**（见 §9 模式）

---

### 2.7 环境 / 神龛 / NPC `🟡 + 大片空白`

#### 2.7.1 环境（破坏物 / goop / 门）`🟡`

**现状**：`EtgMultiplayerEnvironment.cs` 2245 行，种类 `1=Minor / 2=Major / 3=Object / 4=TableSpawn / 5=Chest`；挂钩 `FlippableCover.Flip` / `MinorBreakable.Break` / `MajorBreakable.Break` / `ApplyDamage` / `BreakableObject.Break`；主机权威客户端请求（`0x7D` + 翻桌请求，40B），事务账本，`0x85` ACK，5s 超时，0.35s 重试；`EtgMultiplayerGoop*` 四文件（`0x48/0x49` op/cell、`0x4C` 定义、`0x4D/0x4E/0x4F` 基线分块、`0x86` 已应用）。

**TODO**

- [ ] **N-1** ⚠️ **`P0-1` goop 修复失控循环 + 4MiB 内核接收缓冲溢出**，是非主机 5–8 fps"灾难窗口"的**首要原因**（实测 fps 4.3–8.8，`kernelPendingBytesMax=4,194,304`）
- [ ] **N-2** ⚠️ **`P0-3` `H1` 主机环境账本跨层不清**（`EtgMultiplayerEnvironment.cs:2207` `ClearEnvironmentState` 清了 pending 但不清 `environmentLedger`）。旧层已 `Admit` 的 txn 在新层永久留账，`IsNew(txn)==false` 直接回 `Applied` → **主机根本没执行破坏，客户端却收到终态确认**
- [ ] **N-3** ⚠️ **`P0-3` `H2` `environmentRequestCounter` 不参与任何楼层/会话清理**（`:69`），与 H1 是同一事务体系的两半，必须同生命周期清理
- [ ] **N-4** ⚠️ **`P0-4` 跨房间环境对象注册失败**：分头探索时出现 94 次拒绝请求（房间对象的注册是按房间的，跨房间查找失败）
- [ ] **N-5** 🟡 `M11` goop 基线接收状态跨层泄漏；`M12` 客户端 `pendingEnvironmentSends` 未清
- [ ] **N-6** 🟡 `BreakableObject` 碰撞触发路径未单独验证；Glitch 宝箱**故意跳过**
- [ ] **N-7** 🔴 **全部可交互物件类型**：爆炸桶/稀有爆炸桶（~35 伤害，翻滚撞碎不爆）、水/油/毒桶（滚动留 goop；水可灭火炉、灭引信）、桌（翻桌短暂无敌 + 清弹，翻滚 3 次（石桌 2 次）破碎，连锁滑行，可推，触发 Table Tech）、棺材（Hollow，只沿长边翻，有概率喷毒锥）、杂项 clutter（挡一发子弹，接触即碎，极小概率出 Gun Fairy；Pot Shots 挑战下会射击）、石笋（吸多发，阻挡移动）、火盆（可翻，留火痕，不提供掩体、不清弹、不触发 Table Tech）、**诅咒罐**（紫光环，站久 +1 curse 然后碎；计入 Polaris 击杀数；PS4 光环穿墙）、油灯（Mines，墙上，打碎留油）、矿车（**合作模式两人可共乘，但只有一人能驾驶**）、镜子（开镜 +3.5 curse；砸镜也 +3.5 但失去宝箱）
- [ ] **N-8** 🔴 **陷阱**：吊灯（Keep，开关掉落爆炸，可伤敌）、锯片、尖刺、滚木、火焰陷阱、火焰管（Forge，射中→10s 火）、旋转火（Forge）、活板门、塌方（Mines，红色柱塞→落石并点燃油）、炮塔、矿车炮塔、**粉碎机**（对敌 35 伤害）、火环（Bullet Hell，清房后仍发射）
- [ ] **N-9** 🔴 **goop 类型与状态**：水（可通电、可结冰）、油（可燃）、Napalm（火 goop，自燃）、毒（施加中毒）、Phase Web（玩家速度 −50%）、Blobulon goop（惰性）、Green Napalm（绿火 4 DPS 120s，不伤玩家）、奶酪（encheesed）、Mimic 唾液（玩家速度 −66%）、酒（延迟自燃）、血（惰性）、Poopulon goop（快速消退）。**状态叠加**：火/燃烧（在可燃池中蔓延）、冰/冻结（池面湿滑，冻结后不可通电）、通电（瞬时全池蔓延，对敌 10 DPS、对玩家半颗心）。三者可同时存在于同一池（如 Napalm B）
- [ ] **N-10** 🛡️ **门与锁——层间门禁已按 `D3` 实现，不要重做。** 现状：`EtgMultiplayerExits.cs` 用 Harmony prefix 拦截 `ElevatorDepartureController.DoDeparture`；会话中客户端**永远禁止出发**；主机只有在**全部存活且在线**玩家的观测位置（命中盒中心）都在平台 `spawnTransform` 半径 2.5 内时才放行；纯函数 `ExitGateSatisfied(platform, observed[], blocking[], radius)` 可单测，**零阻塞玩家时 fail closed**；主机 `TickExitGate` 每 2 秒扫描电梯实例，全员就位即主动调用 `DoDeparture`（覆盖"玩家先站好、电梯才到达、触发器不再触发"的原版死角）；死亡/幽灵玩家按原版不阻塞。**门禁纯靠主机本地观测玩家位置，零新增协议**。
  真缺口仅在：`DungeonDoorController` 的**房间级**锁（lock-a-doora、Cell 锁、Rat 门）未同步；以及**秘密房入口**的开启传播。注意原版"战斗房需两人同时贴门"是**原版 2P 语义**，`D3` 已裁定"房间之间移动完全自由、不做组队穿门"，所以**不要**把这条推广成 N 人同时贴门——4P 语义见 §3 的 `R-5`（**已裁定：维持现状**，`D4b`）
- [ ] **N-11** 🛡️ **火炉 / 水互动**——水桶 goop 已确认是本地视觉，**火焰/导电交互不跨端一致是已记录的边界**（`:1193`）。是否提升为同步目标需裁定
- [ ] **N-12** 🔴 **秘密房**：每层 90% 概率生成常规秘密房（可多个）；入口由空响弹/护甲破裂/炸弹/Lil' Bomber/引信爆炸开启；非无限弹药枪射击可裂墙（次数取决于伤害）；Brick of Cash / Map / Gungeon Blueprint / Insight 协同可揭示；敌人子弹也能揭示。**90% 概率但入口永不生成在物件后、Old Crest 房、通往 Abbey 的房间**。NPC 秘密房独立处理（每局从加权池分配一个，含 EMPTY 0.8 / Brother Albern 0.01 / Evil Muncher 0.01 / Witches 0.05 / Monster Manuel 0.05 / Old Man 0.05）。**空响弹开秘密墙已通过 `EtgMultiplayerBlanks.cs` 的事务覆盖**（capability flags 含 `breaksWalls`），需确认秘密房**生成本身**是否已随种子一致
- [ ] **N-13** 🔴 **迷你奖励房**：每层 10% 概率，不替换其它特殊房；一个随机宝箱 + 0–2 拾取物，锁在 lock-a-doora 后（需钥匙）；Bloodied Scarf 可免费传送越过闸门
- [ ] **N-14** 🔴 **地图揭示 / 小地图**：Map、Gungeon Blueprint、Lost Adventurer 制图任务、宝箱按颜色图标（**复活箱图标保持原色**）、分配器半心绘制、Turbo 模式 Tonic 头像、空响弹图标

#### 2.7.2 神龛 `🔴 完全未实现（grep 零命中）`

反编译树中确有：`ShrineController.cs`、`AdvancedShrineController.cs`、`BeholsterShrineController.cs`、`ChallengeShrineController.cs`、`FoyerAlternateGunShrineController.cs`、`ShrineBenefit.cs`、`ShrineCost.cs`。

| 神龛 | 原版效果 | 同步要点 |
|---|---|---|
| Ammo | 全武器补弹，+3.5 curse | 补弹需按玩家各自武器池 |
| Fallen Angel | −1 心容器（机器人 2 护甲），伤害 +25%，+1.5 curse | 心容器移除需跨层持久 |
| Beholster | 跨局上交 6 把特定枪 → Behold! 协同 | **跨局持久**，是元进度 |
| Blank | 附近用空响弹 90% 出箱，每次 −45%，下限 25%；Elder Blank 不触发；**合作中死亡玩家不能激活**（✅ `D24` 裁定**保持**） | 概率状态需主机持有；死亡玩家门禁天然可推广 |
| Blood | −1 心，高亮敌人并吸取回血；机器人付 2 护甲但不受益；可带入 Past；用两次解锁 Life Orb | 吸取目标选择需权威 |
| Challenge | 3 波敌人 → 宝箱（可能 Mimic）；离开房间可能消失；也可能出现在秘密房 | 波次生成需权威 |
| Cleanse | 每点 curse 收 5 shells 清零；独占房间与地图图标；**负 curse 时反向付钱** | 依赖 C-1 |
| Companion | −1 心（或 2 护甲）→ 随机随从；可多次；**Rainbow 模式给空但照样收心**；用两次解锁 Turkey | 依赖 I-4 |
| Dice | 一好一坏效果；0.1% 概率爆炸（设 1 心、×4 伤害、击退）；机器人免疫 Renewed/Bolstered/Enfeebled 与爆炸；用 3 次解锁 Daisuke；Gift 箱可能是 Mimic；可同时滚出相反效果 | 效果表需完整 |
| Glass | 给 3 个玻璃 Guon（受击破碎）；首次使用解锁 | 依赖 I-5 |
| Hero | 仅"杀过自己 Past"的角色（或 Paradox）可用；设 curse 为 9；已 ≥9 不可用 | 依赖元进度 |
| Junk | Junk → 护甲；不收 Lies / Gold Junk / Ser Junkan | |
| Peace | 用当前手持武器换回 1 心；Blessed 局可循环；不接受无限弹药枪；接受机器人枪但无收益 | |
| Y.V. | 首次 10 shells，每次 +10；有概率多开 2–4 枪；每次使用 +3.7% 概率 | 计数需共享 |
| Alt Gun（Breach） | 替换武器皮肤 | 纯元进度 |

**TODO**

- [ ] **S-1** 🔴 神龛交互主机权威事务（谁用、消耗什么、给什么、概率判定），用现有事务/ACK 框架
- [ ] **S-2** 🔴 神龛消耗对**各玩家独立**生效（心容器、护甲、shells、Junk、武器）
- [ ] **S-3** 🔴 神龛跨层/跨局持久状态（Beholster 上交计数、使用次数解锁、Cleanse 房产独有房间）
- [ ] **S-4** 🔴 **属性重算事件**（见 C-4）——神龛大量依赖它

#### 2.7.3 NPC / 对话 / 元进度 `🔴 完全未实现`

- [ ] **Q-1** 🔴 NPC 交互与对话同步（`NPCInteractable`、对话树、服务菜单）
- [ ] **Q-2** 🔴 **NPC 服务门禁**：原版"多数 NPC 对邪教徒有特殊贬低对话且需玩家 1 才能真正使用其服务"。被拒绝的包括多数 Breach NPC、多数店主、铁匠（Bullet 部件）、Tailor（Forge 心容器要求）、Ser Manuel。唯一例外是地牢里的 Winchester。**Old Man 在合作模式拒绝给物品或枪。** 4P 需逐条裁定
- [ ] **Q-3** 🔴 铁匠 Bullet 部件任务（Prime Primer / Arcane Gunpowder / Planar Lead / Obsidian Shell Casing）；**部件不可丢弃时若在邪教徒手上可能导致本局无法完成**
- [ ] **Q-4** 🔴 Tailor 电梯 / 捷径（材料跨局可给：Gungeon Proper 3 空响弹 + 3 钥匙 + 120 shells + 10 HC + Master Round I → Gunboots；Mines 3 护甲（机器人 6）+ 4 钥匙 + 180 + 15 HC + Master Round II → R2G2；Hollow 4 Junk + 5 钥匙 + 240 + 20 HC + Master Round III → Gungine；Forge 展示 6 个满心容器 + 6 钥匙 + 300 + 25 HC + Master Round IV → AKEY-47 + Boss Rush）。**合作裁定**：邪教徒不能用于满足 Forge 的 6 心容器要求（Tinker 会拒绝与他交谈）
- [ ] **Q-5** 🔴 走捷径后**入口房出现 Resourceful Rat 商人**给 3 把免费枪（2 层→1 把 D；3 层→1 把 C；4 层→2 把 B；5 层→3 把 B）；**选择只在该层击败 Boss 后才刷新**
- [ ] **Q-6** 🔴 电梯房间**保存按钮**（层末保存并退出）——对 netcode 的保存/恢复语义关键
- [ ] **Q-7** 🔴 Challenge 模式下电梯房被木板封死、捷径禁用
- [ ] **Q-8** 🔴 猎杀任务（Frifle & Grey Mauser，含 3 只 Mimic → Mimic Tooth Necklace、5 次 High Dragun → Grey Mauser）、Lost Adventurer 制图、Witches、Winchester 射击场
- [ ] **Q-9** 🔴 **元进度 / 解锁 / 成就**：现状各进程各自存档，完全未同步。反编译中存在 `Achievement.cs`、`GameManager` 的解锁标志。哪些元进度需要全队一致（解锁、霸权币购买、捷径）需要产品决策
- [ ] **Q-10** 🔴 **Breach 中心**：Doug 每次进入 Breach 随机出现（**各端会看到不同 Breach**）；Halls of Knowledge **原版明确不能进入合作模式**
- [ ] **Q-11** 🔴 **Past（过去）**：用 Gun That Can Kill The Past 瞄准准星下的人决定进入谁的 Past。合作下"多数 Past 里邪教徒只带 Dart Gun；Bullet 的 Past 里他空手并在 Bullet 同时获得第二把 Wooden Blasphemy；Pilot 的 Past 里他驾驶紫色第二艘飞船"。**Cultist's Past 是一场在空荡 Barren Breach 的 PvP 决斗**（各 1 把 Magnum、3 心、2 空响弹、桌子掩体、所有出口封死；Magnum 会打空，投掷可被任一方捡起；**空响弹与护甲带进去**，一方可拿两把枪）。**4P 下这是 4 人 FFA，需重新设计**。进入 Past 一般**丢失物品与枪、保留空响弹与护甲**（开发者疏忽，故意未修）；机器人 Past 重置护甲为 6；Galactic Medal of Valor / Number 2 / Enraging Photo 总是携带；**空响弹不进 Pilot 的 Past**
- [ ] **Q-12** 🔴 **速度计时器只能由玩家 1 启动**（4P 需裁定"谁是主角"）

#### 2.7.4 传送 `🟡`

- [ ] **T-1** 🟡 玩家传送已作为主动道具 profile 7（`TeleporterPrototypeItem`）与 profile 10（Escape Rope）实现，主机解析/校验目标房。缺：**地图点选传送**、宝箱传送器、传送到已访问房间
- [ ] **T-2** 🔴 传送时**其他玩家正在交互神龛/NPC** 的竞态（原版 v1.0.4 专门修过）
- [ ] **T-3** 🔴 Lord of the Jammed 在传送后必须追上
- [ ] **T-4** 🔴 传送进房间时诅咒罐仍会影响玩家（Challenge 模式下才明显）

---

### 2.8 模式变体 `🟡 仅检查点捕获，无会话内同步`

**现状**：Turbo / Rainbow / Challenge / 游戏模式 / 捷径层 / 注入流程路径已在主机检查点与恢复中捕获（`HostCheckpointState.cs:271-294`、`HostContinuation.cs:247-248`、`RecoveryState.cs:72,286`），但**会话内模式变更与模式事件完全未复制**。

**TODO**

- [ ] **M-1** 🔴 **Turbo 模式**：玩家移速 ×1.4、翻滚速度 ×1.4、敌人弹速 ×1.3、敌人移速 ×1.5、敌人出生动画。**不影响**：翻滚距离、换弹速度、敌人攻速、宝箱引信、射速、物件/陷阱/桶移动。**原版合作规则：只作用于玩家 1，玩家 1 死了才轮到玩家 2**——4P 必须替换为合理规则（建议全体）。Past 中无效果
- [ ] **M-2** 🔴 **Rainbow 模式**：每层开局彩虹箱选 1 件；4 枪 + 4 物品，必含 ≥1 S 与 ≥1 A，分布约 12% S / 41% A / 23% B / 12% C / 12% D。商店/基座/Lost Adventurer/Gunsling King 奖励移除；Bowler 坐在非彩虹箱上；例外清单（Master Round、任务物品、Junk/Lies/Gold Junk/Ser Junkan、Rat 拳击掉落、Munchers/Witches、天然彩虹箱可全拿、捷径枪选择、Spice、Knight's Gun 挖掘、Demon Face 水、清房生成物）。**合作：Bowler 会坐在复活箱上，但打开仍能复活**；著名 glitch：两人可同时各拿一件（时机极精确；多拿的丢弃可能消失；拿主动可能让旧主动消失）。**玩家在开彩虹箱前死亡，它会变成复活箱直到复活。** 有明确不可掉落清单
- [ ] **M-3** 🔴 **Blessed 模式（Sorceress 祝福）**：持续一局；每造成 200 伤害 / 5 击杀 / 打空弹药 / 战斗中 20s 就换一把随机枪（每次 <3 伤害按 3 计 → 光束换得极快，约 67 tick）；起始枪也受影响；拾枪会重掷；其它枪不进库存；Boss 不掉霸权币；商店不卖枪；捷径封锁；Muncher 不能喂；用祝福杀 Dragun → Gunther；完成 → Gun Game + 奖杯
- [ ] **M-4** 🔴 **Challenge 模式**：每个战斗房 1–3 个随机修饰符，随深度增加；Hollow/Forge 的 Boss 房有固定修饰符（Something Wicked / Extremely Bad Chess / Night's Watch / Dragun Rage）；击败 Dragun 后可开双倍挑战（双倍修饰符、无解锁）。完整修饰符表含多个**合作专属交互与 bug**：**Gun Queue**（合作中玩家死亡会失去所有手持枪，复活后只剩起始枪）、**Unfriendly Fire**（合作中玩家在弹跳前就能互相打到）、Blobulin Rancher × Don't Blink 刷钱漏洞、Adrenaline Rush（游戏速度 +2.5%/翻滚，上限 150%，Boss 1% 上限 130%）、Cursed Ceramics、Dark Was The Night、Don't Blink（光锥内眩晕/解 jam，锥外 jam）、Explosive Pyre、Final Attack、Ghost of the Shell、Gorgun's Gaze、Gull's Revenge、Hammer Time、High Stress（5s 内设为半心；机器人失去全部护甲）、Last Bullet Standing、Long Live The King、Poison Pursuit、Pot Shots、Rat's Revenge、Shockwave（需 ≥150 层格）、Thermal Clips、Zone Control；有互斥对
- [ ] **M-5** 🔴 **Boss Rush**：捷径修好后进入，首次免费之后每次 3 霸权币；层内只有入口 + Boss 房 + 出口；**无 DPS 上限**；Boss 不掉霸权币；**若有 Lord of the Jammed 在场且杀掉 High Dragun，会在胜利画面被杀**（清关不暂停）；完成解锁 Bracket Key
- [ ] **M-6** 🔴 **Layer 缩放校验**：确保四个客户端对同一敌人的血量/伤害缩放完全一致（见 W-4）

---

### 2.9 HUD / UI / 结算 `✅ 已实现`

**现状**：`0x82` 玩家名（≤24B UTF-8，从 Steam `loginusers.vdf` 经注册表读取真实 persona name）；队伍血条 HUD 按槽位配色；`EtgMultiplayerConsumablesHud.cs` 修原生 HUD 隐藏 bug、只在有效会话内恢复金币标签/图标可见性；小地图每个远端槽位用该角色自己的 `minimapIconPrefab`；`EtgMultiplayerScoreboard.cs` 3283 行结算（76B 头 + 校验和 + freezeTick + commitCut + membershipRevision + settlementId + 分支 + 积压 + 未确认/缺失掩码 + 4×280B 记录），含装备/资源字符串、按房间与按 Boss 分页、排序、长名 tooltip、窄窗口两行布局、网络延迟列；`EtgMultiplayerDeathSummary.cs` 用原生 `coop_page_death_*` 头像；大厅四格面板；UI 皮肤统一（深底金边/像素骨框）；F9 诊断面板。

**TODO**

- [ ] **U-1** 🟡 参与者历史 >4 人 / 离开后保留未做（记录只覆盖槽位 0..3）
- [ ] **U-2** 🟡 显式"新修订纠正包"（14.3.5）未做；Boss 房独立标记位未做
- [ ] **U-3** 🔴 真实 Steam 房间开着时的房间页观感未经夹具验证（夹具无 Steam 环境）
- [ ] **U-4** 🔴 每玩家霸权币 / 钥匙 / 空响弹数量的队伍面板（原版只显示本地）

### 2.10 跨领域阻塞项（不是某单一系统的 TODO）

- [ ] **X-1** ⚠️ **非主机随战斗加深越来越卡**——根因是 goop 修复失控循环 + 4MiB 内核接收缓冲溢出（实测 fps 4.3–8.8），战斗阶段有稳定 ~15ms/帧 的地板；金币 claimId 风暴是背景放大器（`docs/nonhost-lag-consolidated-2026-09-19.md`）
- [ ] **X-2** ⚠️ **主机卡顿**（见 `主机卡顿原因分析.md`）：命中限速队列导致客户端重传雪球（deferred 堆积）；`0x53` 在收包泵同步执行
- [ ] **X-3** 🟡 `L5` 工作预算记账用的是估算值而非实测值
- [ ] **X-4** 🔴 **RNG / 种子策略未明**：层生成用派生种子 `seed = baseSeed + floor*7919`，但**掉落质量掷点、引信、Mimic、Jammed、秘密房、Rat 偷窃时机、神龛结果、Challenge 修饰符**全部没有统一的种子化 RNG 策略。要么统一主机掷点广播结果，要么建立同步 RNG 流——**这是上面一半条目的共同前置**
  > ⚠️ **注意与 `D1`/`D14` 的关系**：`D1` 已裁定**商店**走各机本地 RNG（刻意分歧），`D14` 倾向**每人独立随机**。所以"统一 RNG"**不是**全局目标——正确表述是：**对需要跨端一致的判定（Mimic、引信、Jammed、清房奖励档位）用主机权威；对刻意分歧的（商店货架、个人掉落）保持各机独立。** 这条边界必须显式写清，否则会误把 `D1` 推翻
- [ ] **X-5** 🔴 **属性重算事件**（C-4）作为独立同步原语，被神龛 / Curse / Coolness / Lord of the Jammed / 协同 共同依赖
- [ ] **X-6** 🔴 **协议空间规划**：已用 `0x01..0x8B`；空闲块 `0x0A`、`0x1B–0x1F`、`0x23–0x2F`、`0x36–0x3F`、`0x5C–0x5D`、`0x64–0x6F`、`0x7F`、`≥0x8C`。新增系统（Curse/Coolness/神龛/宝箱/同伴/Rat/模式）需要预留；注意 `0x14` 在注释中被双重占用（历史遗留）
- [ ] **X-7** 🔴 **验收范围**：全部证据是同机四进程 + 真实 UDP 回环 / 弱网代理；**无真实四机、无跨 NAT、无跨账号 Steam**。不要把受控四开通过当作四人连续通关验收
  > 📌 `docs/adversarial-review-2026-09-11.md:230-231` 已裁定：**不得**把"更慢场景自动判宽门槛"当作正常档发布通过（14ms 豁免会连普通 60FPS 的 16.7ms 帧一起放过）；`frameP50>14` 豁免 `rxP99` **不可接受为正常档发布通过**。该文件 §7 的五条高优先级行动仍在等你确认——本清单不重复它们

---

# 3. 4P 规则裁定（R-1 ~ R-20）

> 每条含：名词解释 → 你的现状 → 4P 建议。

以下条目**与 §0.4 的既有决策冲突**，或原版只定义了 2P 语义而 4P 未被裁定。按"新需求不自动生效"的规则，**先裁定再动手**。

| # | 事项 | 冲突对象 | 需要你决定的问题 |
|---|---|---|---|
| **R-1** | 商店改为跨端一致货架 | `D1`（明确"不要当缺陷修复"） | 是维持各机独立，还是推翻 `D1`？若推翻，`D2` 的隔离性审计结论需重做 |
| **R-2** | 商店定价/售罄广播 | `D1`/`D2` | 同上。注意货币目前是**本地扣除**，若要共享钱包是更大的改动 |
| **R-3** | 品质也随机 | `D14`（尚为"当前建议"） | 你当时问过"品质是否也可以随机"，结论停在建议。是否正式拍板？参考原版 `RewardManager.GetDaveStyleItemQuality` Boss 非枪分支为 10%/30%/30%/25%/5% |
| **R-4** | 固定任务奖励是否纳入随机 | `D7`（明确不改） | 倾向维持不改；仅确认 |
| **R-5** | 战斗房开门规则 4P 化 | `D3`/`D4` | 原版是"两人同时贴门"。`D3` 已裁定不做组队穿门。4P 是：维持原版"需全员同时"？改为"≥2 人"？还是保持自由进入（当前实现）？ |
| **R-6** | Turbo 模式 4P 语义 | 原版 2P 二元（只作用玩家1，玩家1 死了才轮到玩家2） | 改为全体生效？还是镜像原版"最后一个活着的"？ |
| **R-7** | Vorpal 暴击 / Mimic 概率的 N 人聚合 | 原版"两人求和" | 四人求和会让 Mimic 概率到 4 倍（47 curse 全 Mimic）。求和并归一化？取最大值？取持枪者？ |
| **R-8** | Spread Ammo 跨玩家加成范围 | 原版"也给另一名玩家" | 给全部队友？还是仅最近者？ |
| **R-9** | Boss DPS 上限 4P 倍率 | 原版合作是 `(血量倍率+2)/2` = **1.625**（+62.5%，非 wiki 的 +70%） | ✅ 已裁定见 §1.2.1 `D26` |
| **R-10** | 邪教徒 NPC 门禁 4P 化 | 原版"需玩家1才能真正使用服务；Old Man 拒绝给物品" | 4P 下谁是"玩家1"？是否放宽到任何非邪教徒？The Cultist 在 4P 是否还存在？ |
| **R-11** | Cultist's Past 4P 化 | 原版是 1v1 Magnum 决斗 | 4 人 FFA？还是跳过？ |
| **R-12** | Rat 拳击阶段（Punch-Out） | 原版把邪教徒绑起来变无用 | 4P 下绑定谁？ |
| **R-13** | 矿车共乘 | 原版"两人共乘，只有一人能驾驶" | N 人规则 |
| **R-14** | 火炉/水/导电 goop 跨端一致 | 已记录为"本地视觉，边界"（`:1193`） | 是否提升为同步目标？（会被玩家当成"bug"的观感差异） |
| **R-15** | 水桶 goop 之外的 goop 交互 | 同上 | 同上 |
| **R-16** | 霸权币（Hegemony Credits）是否四人共享 | 原版是**存档级元进度货币**；`D1` 已确立"货币本地扣除、各机独立" | 元进度是否也各机独立？若独立，`E-4` 不是缺口；若共享，需要同步钱包 + 元进度提交 |
| **R-17** | 解锁 / 成就 / 元进度是否全队一致 | 现状各进程各自存档 | 若 `R-16` 选"各机独立"，则本条也不是缺口；否则需设计元进度提交协议 |
| **R-18** | 秘密房生成本身是否已随种子一致 | `N-12` | 需先验证（层生成种子已同步，秘密房是生成期还是运行时决定？）——这是**验证任务**，不是裁定 |

### R-1 / R-2：商店改为跨端一致货架 / 定价售罄广播

**名词解释**

- **货架（shelf）**：Bello 商店里摆出的商品槽位。原版每层生成时掷点决定摆什么：主柜台 3 个随机拾取 + 0–3 个额外物品/枪/拾取，空格填充率独立为 95%/50%/20%；侧桌另有空响弹/玻璃 Guon/Map 的独立权重表。
- **售罄状态**：某个槽位被买走后应该消失。原版是 `pickedUp` 标记，**仅本机**。
- **定价**：按层倍率（Keep 100% → Forge 160%）乘基础价（D 35 / C 45 / B 65 / A 90 / S 120），再乘折扣（Goopton/Trorc −20%、Cursula −50%、黑市 −50%、Piloto 的 Disarming Personality −15% 等）。

**你的现状（`D1`，2026-09-09 拍板）**

商店**有意不做同步**：货架由各机本地 RNG 各自生成（**每人看到的商品本就不同**），货币本地扣除，购买本地完成，物品经本地入库/journal 恢复链路自然生效。文件原话："不是 desync bug，后续不要当缺陷修复"。并已逐路径审计隔离性：`Interact → GivePrefabToPlayer`、货币本地扣减、`pickedUp` 仅本机、`PurchaseItem` 仅统计/特效——A 的购买不影响 B 的货架。唯一跨机路径是枪械背包满时原生自动丢旧枪（走既有私有掉落机制，属设计行为）。

**⚠️ 但这与"金币是主机权威累计提交"存在张力**

你的 `EtgMultiplayerCurrency.cs` 把金币做成了**主机权威的累计收入提交**（commitSeq + cumulativeEarned，每参与者钱包，双层水位 + 持久日志 + escrow）。而商店走**本地扣款**。这两者能不能共存，取决于一个问题：

> **本地扣款是否走的是同一个钱包？** 如果商店扣的是原生 `Currency` 字段，而金币同步用的是另一套 `netPos`/钱包结构，那就会**双账**——玩家花掉的钱没有反映到主机权威账本，下次收入提交把它冲回来（或反之，扣了两次）。

这个我没在源码里确认（需要读 `EtgMultiplayerIncome.cs` 的 `ApplyIncome` 与商店 `PurchaseItem` 的关系）。**这是我建议你优先自查的一项**，因为它是 `D1` 能否继续成立的**前提**，而不是一个独立的同步需求。

**4P 建议**

**维持 `D1` 不变**，理由：

1. 它是明确拍板的设计哲学，与"每人独立随机掉落"（`D14` 方向）一致；
2. 4P 下"各自货架"的体验反而更自然——四人看到不同商品，可以互相通报"我这有把好枪"，是**正向的分享玩法**；
3. 改成跨端一致要付出：主机权威货架 + 价格 + 售罄广播 + 购买仲裁 + 与金币账本的整合，**同时推翻已通过审计的隔离性设计**。

**唯一要补的是**：确认本地扣款与权威账本没双账。若存在，修**账本一致性**（不是修商店同步）。

**若你仍想改成一致**（不推荐），最小路径是：主机生成货架 → 广播槽位内容 + 价格 → 客户端购买变成请求 → 主机仲裁 + 从权威钱包扣 → 广播售罄。这会**新增约 4-6 种消息**，且需要重做 `D2` 的隔离性论证。

---

### R-3：品质也随机（每人独立随机品质/装备）

**名词解释**

- **品质（Quality）**：原版 `PickupObject.ItemQuality` 枚举 = `D / C / B / A / S`，另有 `COMMON / SPECIAL / EXCLUDED`。宝箱颜色对应：棕=D、蓝=C、绿=B、红=A、黑=S。
- **来源权重（source weighting）**：不同来源用不同权重表。原版 `FloorRewardData` 区分**宝箱 / 清房 / 商店 / Boss 枪械**四套权重，且都有 Magnificence 修正。Boss 非枪道具的一个分支是 `10% / 30% / 30% / 25% / 5%`（D/C/B/A/S），**不是全游戏统一概率**（`PROJECT_STATUS.md:1691`、`:1779` 已记录）。
- **"每人独立随机"的两层含义**：
  - **物品独立**：同一个奖励点，A 抽到枪 X、B 抽到枪 Y、C 抽到被动 Z。→ **你的代码已实现**（`RollPersonalRewardState`/`RollRewardPickupId`，按 `(session epoch, reward token, slot)` 确定性种子，品质在来源档位附近独立采样 25% 降档 / 60% 同档 / 15% 升档，池内优先避开其他 slot 已抽中的物品，写账本保证同 token 永不重抽）。
  - **品质独立**：A 抽到 B 档、B 抽到 S 档。→ **也已实现**（你说的"品质在来源档位附近独立采样"就是它）。

**你的现状（`D14`）**

方向已讨论并**倾向采纳**，但 `PROJECT_STATUS.md:1610`/`:1429`/`:1778` 的记录停在"**当前建议**"、"仍为待评估方案"。**但源码里已经写好了**——这有点矛盾，需要你确认是"已实现但文档未更新"还是"实现了但未拍板"。

**4P 建议**

**采纳，并冻结为正式决策**。理由：

1. 你已经写完了，且四开通过（模板 9 → slot1=57 / slot2=181 / slot3=334 的实测记录）；
2. 4P 下"各抽各的"是**必要的**——否则四人消耗只有一人补给，且会争抢；
3. 保留 `D7`（任务钥匙/大师弹等固定奖励不随机化）的例外，这个边界是对的。

**建议补齐规则细节**（当前实现已有，但建议显式写进决策）：

- 品质档位限制在 `COMMON..S`，不产生 `SPECIAL`/`EXCLUDED`；
- 池耗尽时允许重复（已有）；
- 主机 slot 0 保留原生掉落，客户端 slot 1-3 独立抽取（已有）——注意这是**不对称**的，slot 0 拿的是"设计好的原生内容"，slot 1-3 拿的是"同档位随机"。4P 下这是**可接受的不对称**（host 是权威），但建议在结算页标注来源，避免玩家觉得不公平。

---

### R-4：固定任务奖励是否纳入随机 `✅ 已裁定`

> **裁定（用户 2026-09-19）**：**Master Round 保持"各自持有各自结算"**（`D23`）。
> 即原版"只影响持有者"天然可推广，**不改**；结合 `D5`（每人一份个人份额），四人无伤击杀 Boss 时**各自拿到自己那份 Master Round**。
> 另：`D7`（任务钥匙/大师弹等固定奖励**不做随机化**）继续有效。


**名词解释**

**固定任务奖励**指那些"必须给特定物品"的奖励，不能随机替换：

- **大师弹（Master Round）**：无伤击杀本层 Boss 的奖励，I–V 各给一个心容器（机器人给 1 护甲）
- **任务钥匙/部件**：Prime Primer、Arcane Gunpowder、Planar Lead、Obsidian Shell Casing（Bullet That Can Kill The Past 的四件）
- **号角钥匙（Gnawed Key）**、**Busted Television**、**Old Crest** 等

**你的现状（`D7`）**：明确不改，保留来源权重与固定任务奖励限制。

**4P 建议**

**维持 `D7`**。理由：这些是**进度门禁**，随机化会导致任务链断裂。例如大师弹若被随机成别的，Sell Creep 换 R&G Dept. 的路径就断了。

**但发现一个 4P 特有的问题**：原版规则是**"co-op 中大师弹只影响持有者"**。4P 下如果四人无伤击杀 Boss，原版逻辑会给**每人一个**吗？还是只给一人？

我的判断：按"每人一份个人份额"（`D5`）的自然推广，**应该每人都拿到一个大师弹**——因为每人各自结算自己的无伤状态。这需要确认原生 `BossRewardPedestal`/`RewardManager` 在 4P 下的分支，**建议列为验证项**。

---

### R-5：战斗房开门规则 4P 化 `✅ 已裁定`

> **裁定（用户 2026-09-19）**：**维持现状，不改。** 当前 mod 的实现是专门做的（= `D4b`）。
> **不要**改成"强制同房"，**不要**引入"两人同时推门"，**不要**推广成 N 人同时贴门。
> 本节剩余内容仅为名词解释与理由存档。

**名词解释**

原版双人合作有个机制：**进入战斗房后门会封住（`IsSealed`），清完怪才开**。而 wiki 说"门需要两人同时贴门才能开，防止玩家被困在封锁战斗房外"。

**我在源码里核对了这条**（`DungeonDoorController.cs:795-815`）：

```csharp
m_isCoopArrowing = true;
while (!IsSealed && !IsOpen && !isLocked)
{
    float playerDist = GetDistanceToPlayer(nearPlayer.specRigidbody);
    if (playerDist > 1f) break;
    if (nearPlayer.IsPrimaryPlayer)
        GameManager.Instance.SecondaryPlayer.DoCoopArrow();
    else
        GameManager.Instance.PrimaryPlayer.DoCoopArrow();
    yield return null;
}
```

真相是：这**不是"必须两人同时推"的开门条件**，而是 `DoCoopArrow()` —— **画一个箭头提示另一个玩家也过来**。门本身还是单人即可交互。wiki 的措辞（"Doors may only be opened if both players press against the door simultaneously"）**是误读**。

真正的语义是：**当你去推门时，游戏会给队友画个箭头，提示他跟上**。

**你的现状（`D3`/`D4` + 你的专门设计）**

- `D3`：路线/分支按原版设计，**放弃房间级站位投票**；电梯出发条件 = **全体存活玩家物理站上平台**，死亡玩家不阻塞，无倒计时/超时/多数决。
- `D4`：**房间之间移动完全自由**，不做任何"组队穿门"机制。

**⚠️ 本节原"建议对齐官方手游版强制同房"的提案已撤回——那是错的。**

你的设计比你写的 `D4` 一句话要精细得多，且是**专门这么设计的**。从 `EtgMultiplayerRooms.cs` 的实际实现看：

| 你的机制 | 代码位置 | 设计意图 |
|---|---|---|
| **封门是"每个玩家各自的"** | `ClientWillSealOnEntry`（`:193`）、`ClientRoomEnteredPostfix`（`:206`） | 客户端因为冻结原生 AI，本地 `activeEnemies` 为空，会走"无敌人"路径**永不封门**（"只有主机的入口会关"bug）。你按**主机的权威敌人数**补上封印，让每个进入战斗房的玩家**自己的门**关上 |
| **远端进房不封主机所在的房间** | `RemoteEntrySealGuard`（`:143`） | 主机转发远端玩家的进房事件（为了生成该房敌人/增援）时，原版 `ON_ENTER_WITH_ENEMIES` 链会**连带封门**，把主机锁在他从没进过的房外。所以只在**玩家真的在里面**时才封 |
| **占用的房间保持 active/visible** | `KeepOccupiedRoomActive`（`:181`）、`KeepOccupiedRoomVisible`、`RemoteRoomOccupancyPostfix` | 让"队友所在但本地没人"的房间继续运转（敌人/状态工作） |
| **兼容性** | 全部 | **纯靠已有的按房间坐标同步**（`0x74` 房间状态 8B：origin/flags/enemies/seq），**没有新增协议** |

**已通过的四开验证**（`PROJECT_STATUS.md:1132`）：主机挑未占领的带怪房间并广播坐标 → 主机进房原生封门 → **B 在 A 被封期间进入同一房间**（入口接受 B 且 B 自己的门也关闭）→ 主机原生清房 → 主机解封 → B 等待权威清房后本端门释放。日志证据：`Client sealed own room Castle_Joe_Dance_011 from network enemy count 3` / `Client unsealed own room ... after authoritative clear`。

**"A 封门期间 B/C/D 仍可自由进入"这个需求已被真实四开验收。**

**4P 建议**

**完全维持现状。不采用手游版的"强制同房"。**

理由：

1. **你的设计已通过四开验证**，且覆盖了"分头探索 + 战斗房各自封锁 + 清房后各自解除"的完整周期；
2. **手游版是 2 人分屏**，它的"强制同房"是为了解决**同一块屏幕**的取景问题（两人不能在不同房间，否则没法显示）。你的架构**每客户端有自己的相机**，这个约束**根本不存在**；
3. **强制同房会摧毁 `D4`**（自由探索是你专门做的，"主机的移动或双方距离不能触发跟随传送"）；
4. 原版语义（`DoCoopArrow` 只是提示）本身就支持"各进各的房间"——**你在这一点上比手游版更接近原版单机的自由感**。

**唯一可选优化**：把 `DoCoopArrow` 在 4P 下改成**给所有未在附近的队友画箭头**（原版只给 `PrimaryPlayer`/`SecondaryPlayer` 二选一）。**纯表现层**、不碰封门逻辑。属可选，不做也不影响正确性。

---

### R-6：Turbo 模式 4P 语义 `✅ 已裁定`

> **裁定（用户 2026-09-19）**：**全体生效。**
>
> 即：4P 下 Turbo 的**移速 ×1.4 / 翻滚速度 ×1.4 / 敌人子弹速度 ×1.3** 对**四名玩家一律生效**。原版 `PlayerController.UpdateTurboModeStats()` 里那个 `if (IsPrimaryPlayer)` 守卫**去掉**（它是漏写，不是设计——见 §1.1 事实 1，移速部分原版本来就不带守卫）。
>
> ⚠️ **实现前必须先验证**：`EnemyProjectileSpeedMultiplier` 的消费路径。它是挂在**每个玩家自己的 stat** 上的；若该 stat 是**全屏全局生效**，四人各挂一份会导致 ×1.3⁴ = **×2.86**。届时应改为**只由 host 挂一份**。详见 §3 的 R-6 实现注意与 §6 开放问题第 2 条。

**名词解释**

见 §0 事实 1。Turbo 由 Breach 的 **Tonic** 免费开启，跨局持久（`GameStatsManager.isTurboMode`）。参数（`TurboModeController.cs:5-13`，全静态字段）：

| 参数 | 值 | 作用 |
|---|---|---|
| `sPlayerSpeedMultiplier` | 1.4 | 玩家移速 ×1.4 |
| `sPlayerRollSpeedMultiplier` | 1.4 | 翻滚**速度** ×1.4（距离不变） |
| `sEnemyBulletSpeedMultiplier` | 1.3 | 敌人子弹速度 ×1.3 |
| `sEnemyMovementSpeedMultiplier` | 1.5 | 敌人移速 ×1.5 |
| `sEnemyCooldownMultiplier` | 0.5 | *（字段存在但 `MaybeModify*` 里没用到，疑似废弃）* |
| `sEnemyWakeTimeMultiplier` | 4f | 敌人出生/唤醒动画加速 |
| `sEnemyAnimSpeed` | 1f | 敌人动画速度（默认 1，未加速） |

**不影响**：翻滚距离、换弹速度、敌人攻速、射速、宝箱引信、物件/陷阱/木桶移动。Past 中无效。

**你的现状**：检查点捕获了 `isTurboMode` 标志（`HostCheckpointState.cs:271-294`），但**会话内模式变更与行为无同步通道**。

**4P 建议**

**方案：修掉 `IsPrimaryPlayer` 漏写，让 4P 全员一致。**

具体：

1. **移速/翻滚速 ×1.4**：原版本来就全体生效（加在 `ownerlessStatModifiers`，无守卫）→ **保持**。
2. **敌人子弹 ×1.3**：原版只有 P1 挂 → **4P 下改为全体挂**（即去掉 `IsPrimaryPlayer` 判断）。
   - 注意这是在玩家自己的 `EnemyProjectileSpeedMultiplier` 上挂 modifier。4 人都挂 = 4 份 ×1.3。
   - ⚠️ **需确认是否叠加**：如果这个 stat 是"对敌人子弹的全局修饰"，4 人各挂一份可能导致 ×1.3⁴ = ×2.86。**必须先验证** `EnemyProjectileSpeedMultiplier` 的消费路径（是全屏生效还是按玩家视角）。若全屏生效，应改成**只由 host 挂一份**。
3. **敌人移速/出生动画**：走 `TurboModeController.MaybeModifyEnemyMovementSpeed` 与 `AIAnimator`/`AIActor`，读的是 `GameManager.IsTurboMode` 全局标志 → **天然全体一致，无需改**。
4. **同步需求**：Turbo 是**跨局持久**的存档标志，理论上四人应各自设置一致。若不一致（A 开了 B 没开），且敌人由 host 模拟 → **敌人的移速/动画会按 host 的开关走，而玩家移速按各自的开关走**，产生不一致。
   → **建议**：会话开始时协商一次 Turbo 状态，**以 host 为准**（host 是权威），不一致时提示客户端。这是低成本高收益项。

**⚠️ 附带发现**：`GameManager.cs:264` 有 `COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER = 0.9f` —— **原版合作模式下敌人子弹速度降到 90%**（wiki 完全没提）。这是原版对"同屏两人"的补偿。4P 下需要考虑：

- 保持 0.9（相对简单，但 4 人时敌人子弹仍会显得很快）
- 或按人数下调（如 4P 用 0.75）

**建议**：先保持 0.9，跑实际手感再调。**列为可调参数**，不要硬编码。

---

### R-7：Vorpal 暴击 / Mimic 概率的 N 人聚合 `✅ 已裁定`

> **裁定（用户 2026-09-19）**：**Vorpal 取消聚合；Mimic 改为取均值。**
>
> | 子项 | 裁定 | 含义 |
> |---|---|---|
> | **Vorpal Gun 暴击率** | **取自己的即可**（`D18`） | 不再"两人 Coolness 之和"，改为**按持枪者自己的 Coolness** 计算。跨玩家聚合**取消** |
> | **Mimic 概率** | **取四人均值**（`D34`，更新 `D19`） | 不再"两人 Curse 相加"，改为**四人 Curse 取均值**；**判定结果四人一致**（主机权威） |
> | **开宝箱** | **每个人是独立的**（`D20`） | 与 `D5`（每人一份个人份额）一致：**每个玩家的宝箱内容各自独立**。但 **Mimic 判定四人一致**（`D34`） |
>
> 📌 **`D20` 与 `D34` 的分工**：**内容**（箱子里是什么枪/物品）走 `D5` 个人份额、**每人不同**；**Mimic 判定**（这个箱子是不是怪）走 `D34` 均值、**四人一致**。这正好解答了 `D20` 遗留的"每人独立 vs 主机一致"问题——**Mimic 取主机权威判定**。
>
> **这三条一起看，等于把 §0.1「结论三：隐藏统计量存在跨玩家耦合」这条架构顾虑直接消解掉了**——不再需要"主机权威聚合器"来统一 Curse/Coolness 的跨玩家求和。Curse 与 Coolness 保持**纯每玩家独立**（本来就如此），只读自己的值。
>
> ⚠️ **对现有代码的影响**：
> - `src/` 中 `Curse` / `Coolness` **仍为零命中**——这两项本身还没实现同步（§2.6.2）。裁定后它们的形状更简单：**只需每玩家各自的值**，不需要聚合协议。
> - **宝箱**已按此实现：`EtgMultiplayerEnvironment.cs:1057` 的注释明确写"客户端只做视觉重放，**不跑原生 `Open`**，否则会 roll 客户端自己的 `DetermineContents`……**在 gamble-chest 结果和 mimic 变形上与主机分歧**"。即**主机决定、客户端不重掷**。`WorldLoot.cs:266` 的 `ConvertedPedestalMimicGuard` 也已防止 Boss 底座重复变形。
>
> 📌 **注意一处潜在张力**：本裁定说"每个人是独立的"，而现有实现是"**主机决定、客户端不重掷**"（视觉重放）。两者在**普通宝箱**上不冲突（主机掷一次 → 经个人份额给每人一份内容），但在下述情况需要你确认口径：
> - **Mimic 是"每个人的宝箱各自可能是 Mimic"，还是"主机判定这个箱子是不是 Mimic，四人一致"？**
> - 若是前者 → 需要**每玩家独立掷点**，且客户端不能只做视觉重放（要能各自变形）
> - 若是后者 → 维持现状（主机权威）
> - 我倾向**后者**（主机判定、四人一致），因为它与 `P0-4`/`0x74` 房间状态同步一致，且"同一个箱子对 A 是 Mimic、对 B 是普通箱"在物理上很怪。但这**需要你明确**。

**名词解释**

- **Vorpal Gun**：一把暴击枪。wiki 说"暴击率随机 · 冷却。**合作模式下暴击几率基于两名玩家的 Coolness 总和**，不只是持枪者。"
- **Coolness**：隐藏属性，默认 0。效果：主动道具冷却 −5%/点（上限 −50%）、宝箱引信 −2.5%/点（上限 −10%）、清房掉落基础概率 `(1 + coolness − curse)%`。来源：Ballot +3、Ice Cube +3、Magic Sweet +3、Sunglasses +2、Rad Gun +2、Shades's Revolver +3、Cigarettes +1/次 等。
- **Mimic 概率**：基础 2.25%，**+2.1%/点 curse，无上限**（47 点全 Mimic）。wiki 说"**合作模式两人 curse 相加**决定 mimic 生成概率"。
- **Curse**：隐藏属性。效果：Jammed 敌人概率、Jammed Boss 概率、Mimic +2.1%/点、引信 +5%/点、清房掉落 `(1+coolness−curse)%`、弹药 ×`(1+curse/20)`、≥1 可免 100 Shell 进黑市、**10 点召唤 Lord of the Jammed**。

**⚠️ 求和公式的定位问题（现已作废）**：我在 `decompiled/` 里没能定位到这两条求和逻辑（`grep` 未命中，可能在未导出字段里）。但**裁定取消了聚合，所以不再需要核实原版公式**——只需按"读自己的值"实现。以下为历史分析，存档备查。

**4P 建议（已被裁定取代）**

**核心问题**：四人求和会让非线性后果爆炸。举例（Mimic，+2.1%/点）：

| 聚合方式 | 4 人各 5 点 curse | 4 人各 10 点 curse |
|---|---|---|
| 求和（原版 ×2 推广到 ×4） | 2.25% + 20×2.1% = **44.25%** | 2.25% + 40×2.1% = **86.25%** |
| 取最大值 | 2.25% + 5×2.1% = **12.75%** | 2.25% + 10×2.1% = **23.25%** |
| 求和后按人数归一（总和/4，即取平均） | **12.75%** | **23.25%** |
| 求和归一到 2 人等效（总和/2） | **23.25%** | 42.75% |

**我的建议：分成两类，用不同规则。**

1. **Mimic 概率 → 取最大值（或平均）**
   - 理由：Mimic 是**每个宝箱的独立判定**，是"这个世界有多危险"的属性。四人求和会到 86%，等于"全是 Mimic"，玩法崩坏。
   - 原版求和是因为只有 2 人、且 curse 通常低，2 人求和 ≈ 平均的 2 倍，尚可接受。
   - **推荐取平均**（总和 / 参战人数），语义最接近"队伍的诅咒水平"，且随人数**自动稳定**。
   - 若你想保留"多人一起作恶更容易出 Mimic"的感觉，可用**总和 / 2**（把 4 人压到 2 人等效），但 4 人时上表显示 42.75% 已经偏高。

2. **Vorpal 暴击 → 取总和**
   - 理由：这是**持枪者一个人的输出属性**，只在触发时读一次。且求和只会让"大家一起叠 Coolness"这个 build 更有趣，**不会造成玩法崩坏**。
   - 但注意：4 人求和可能让暴击率到 100%+。**建议加个上限**（如 60%），并验证原版 Vorpal 的暴击公式是否有 clamp。

3. **Jammed 敌人概率 → 取平均**
   - 同 Mimic 逻辑（每敌人独立判定，影响整个世界）。

4. **Curse 本身 → 保持每角色独立**（原版如此，wiki 明确"tracked separately for each character"）
   - **但**：Lord of the Jammed 是"curse ≥ 10 的**个人**招来的"还是"队伍共有的"？
   - 原版 2P 下 LotJ 是**个人**跟随（谁到 10 点谁招）。4P 建议**保持个人**——一人作死一人被追，是最合理也最有趣的语义。

**⚠️ 附带**：Jammed 敌人血量公式是 `health * 3.5 + 10`（上限 `175 * 层倍率`），Jammed Boss 是 `health * 1.2 + 100`。这些是**每敌人的**，与聚合方式无关，但依赖"这个敌人是否 jammed"的判定——所以 Jammed 判定必须是**主机权威**（一次判定，广播结果），不能在四端各掷。

---

### R-8：Spread Ammo 跨玩家加成范围 `✅ 已裁定`

> **裁定（用户 2026-09-19）**：**给队友所有武器 +20% 弹药。**
>
> 即原版"50% 给当前枪 / 20% 给其它枪 / **也给另一名玩家** 20%"直接推广为：**给全部队友的所有武器 +20%**（不是只给最近者，也不是只给一人）。
>
> ⚠️ **实现注意**：
> - **防叠加**：四人若同时捡同一个散弹，不应变成 +20%×4。应由**一次权威事件**驱动（拾取者走既有拾取仲裁 → 主机广播"散弹生效" → 各端在自己本地执行弹药增加）。
> - **向上取整**：原版是 `ceil`，四端必须一致。
> - **距离限制**：原版 2P 是本地分屏、必定同屏。4P 下队友可能在**另一房间甚至另一层**——建议**不加距离限制**（弹药是抽象资源），与 `D4b` 的分头探索设计一致。

**名词解释**

- **弹药拾取物**分两种：**普通弹（regular ammo）** 和 **散弹（spread ammo）**。清房时 50%/50% 概率二选一。
- **普通弹**：给当前手持枪补满。
- **散弹（Spread Ammo）**：wiki 说"**50% 给当前枪，20% 给所有其它武器（向上取整）**"，且"**合作模式下，也会给另一名玩家所有武器 20% 弹药**"。

**你的现状**：`AmmoPickup.mode` 已序列化为 consumable kind 4，`CanGainAmmo` 已做 gating（`EtgMultiplayerPickupState.cs:56,241`）。但**跨玩家加成**未实现。

**4P 建议** ✅ **已被裁定采纳（`D21`）**

**方案：给"全队所有其他玩家"的武器 +20%，但需要防爆。**

理由：

1. 原版 +20% 是为了"一人捡弹药，队友也受益"，4P 下这个设计意图**更成立**（否则一人捡弹药三人干瞪眼）；
2. 但要防"四人同时捡同一个散弹"导致叠加。

**具体规则建议**：

- 散弹由**一个人**拾取（走既有拾取仲裁），拾取者：当前枪 +50%，其所有其它武器 +20%；
- **所有其他队友**：其**所有**武器 +20%（不是 +50%×3）；
- **主机制**：这是一次**权威事件**——host 收到拾取结果后，广播"散弹生效"给全队，各端在自己本地执行弹药增加。**不要**让客户端各自算。
- 注意原版的"向上取整"（`ceil`），要一致。

**⚠️ 一个伦理问题**：如果队友的枪在**另一个房间**甚至**另一层**呢？原版 2P 是本地分屏、一定同屏。4P 建议**不加距离限制**（弹药是抽象资源），保持简单。

---

### R-9：Boss DPS 上限 4P 倍率 `✅ 已裁定`

> **裁定（用户 2026-09-19，由我给出数值）**：**4P 血量倍率 = 1.5，DPS 上限倍率 = 2.0**（`D26`）。
> 推导与完整数值表见 **§1.2.1 的 `D26` 推导**。要点：
> - 沿用原版公式 `(血量倍率 + 2) / 2`（**结构性**，不引入新常数）
> - 4P 取 **1.5**（比线性外推的 1.75 更保守，因为 `D4b` 分头探索让四人同时输出低于 4 倍）
> - 代入得 `(1.5 + 2) / 2 = ` **2.0** → Keep 层 cap 从 30 → **60**，Forge 从 78 → **156**
> - ⚠️ **必须主机权威**（3 秒滑动累加器，四端各算会让有效 DPS 减半）
> - ⚠️ 血量倍率 1.5 **同时影响敌人实际血量**（`AIActor.BaseLevelHealthModifier`）——这是**有意**的，只调一个常量、让两者按原版设计联动
> - ⚠️ 需一并确认 `COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER = 0.9f`（原版合作把敌人子弹降到 90%，wiki 未提）；**建议保持 0.9**，列为可调


**名词解释**

- **Boss DPS 上限（boss DPS cap）**：原版对 Boss 施加的**每秒伤害上限**，按 3 秒窗口滑动（`HealthHaver.cs:54`：`c_bossDpsCapWindow = 3f`）。
- 它**不是"每秒最多打这么多"**，而是"**每 3 秒窗口内最多累计这么多**"，超出部分被削。见 `HealthHaver.cs:667-669`：

```csharp
if (m_bossDpsCap > 0f)
{
    damage = Mathf.Min(damage, m_bossDpsCap * 3f - m_recentBossDps);
}
```

即**单发上限 = DPS 上限 × 3**。

- 层别上限（`GameLevelDefinition.bossDpsCap`）：Keep/Oubliette 25、Gungeon Proper/Abbey 35、Mines/Rat 50、Hollow/R&G 58、Forge 65、Bullet Hell 70。
- **Boss Rush 无上限**。
- **免疫上限的**：Glass Cannon、Makeshift Cannon、Yari Launcher、Boxing Glove 三星拳、High Kaliber 灵魂、**任何单发 ≥1000 伤害**。

**你的现状**：**未实现**。`HealthHaver.cs:429-436` 的原生逻辑会在 4P 下**读不到 `COOP_2_PLAYER`**（你的 GameType 是什么？需确认），所以 `num` 会是 1.0 → **DPS 上限按单人算**。

→ **这是个真问题**：4 人火力下，单人 DPS 上限会让 Boss 战变得**极其拖沓**（四人打，但只能按一人的节奏掉血）。

**4P 建议（这是我认为最重要的一条）**

**沿用原版的公式结构，只改常量。不要引入新常数。**

原版公式：`cap_actual = cap_base × (COOP_ENEMY_HEALTH_MULTIPLIER + 2) / 2`

它的**语义**是：血量倍率涨了，允许的 DPS 就按比例放宽。这个结构可以直接推广。

**方案 A（推荐）：只调 `COOP_ENEMY_HEALTH_MULTIPLIER`，DPS 公式自动跟随**

| 人数 | 血量倍率 | 建议值 | DPS 上限倍率 `(h+2)/2` | Keep 层 cap |
|---|---|---|---|---|
| 1P（单机） | 1.0 | — | 1.0 | 25 |
| 2P（原版） | 1.25 | 1.25（不动） | 1.625 | 40.6 |
| 3P | ? | **1.5** | 1.75 | 43.75 |
| 4P | ? | **1.75** | 1.875 | 46.9 |

**血量倍率的建议推导**：原版 2P 用 1.25（+25% 血，但两人火力 = 200%）。看起来"血量增幅远小于火力增幅"，因为原版认为**合作时玩家会互相干扰、视野变小、复活风险高**，所以不给满额加成。

4P 若按同样保守思路，可考虑：

- 线性外推（每多一人 +25%）：3P = 1.5、4P = 1.75 → **推荐**
- 或用 `sqrt` 类衰减（每多一人 +12.5%）：3P = 1.375、4P = 1.5 → 更保守

**建议取 1.75，然后按实测调**。理由：4P 火力是 4 倍，血量只涨 75%，Boss 会偏软——但**这比偏硬好**（回合拖长体验差，而且 Boss DPS 上限才是主要瓶颈）。

**方案 B（若不改血量）：单独给 DPS cap 加人数倍率**

`cap_actual = cap_base × f(N)`，`f(2)=1.625`（与原版对齐），`f(3)=2.0`、`f(4)=2.5`。

**但我不推荐 B**，因为它把 DPS 上限和血量解耦了，日后调血量时会忘记同步调 DPS 上限。

**必须一并处理的**：

1. **`COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER = 0.9f`**（`GameManager.cs:264`）—— 4P 是否继续降敌人子弹速？建议保持 0.9 或按人数降到 0.85。**列为可调参数**。
2. **Boss Rush 无上限** —— 保持。
3. **免疫清单** —— 保持原版（Glass Cannon 等 + 单发 ≥1000）。
4. **单发上限 = cap × 3** —— 保持（`HealthHaver.cs:669` 已写）。
5. **⚠️ 需要确认你的 mod 是否让 `IsBoss && !IsSubboss` 正确判定** —— 若 4P 下 Boss 是 host 模拟的，这个判定在 host 端做即可。

---

### R-10：邪教徒 NPC 门禁 4P 化 `✅ 已裁定`

> **裁定（用户 2026-09-19）**：**取消门禁，全员开放**（`D29`）。
> 所有 NPC 服务对所有人开放；**Old Man 恢复给物品**；`Number 2` 的"队友死亡加成"改为**全员存活时失效**。
> 需一并**全局审查原版所有 `IsPrimaryPlayer` 分支**（见下方清单），但目的是**去掉身份门禁**，不是照搬。


**名词解释**

- **The Cultist（邪教徒）**：原版**只有 2P 合作时存在的第二玩家**。起始装备：`Dart Gun`（无限弹药、粘性、**不能破秘密墙**）/ `Friendship Cookie`（一次性主动，复活队友满血）/ `Number 2`（被动，**队友死亡时 +2 移速和 +41% 伤害**；不可丢弃）。
- **NPC 门禁**：原版规则是"**多数 NPC 对邪教徒有特殊贬低对话，且需要玩家 1 才能真正使用其服务**"。被拒绝的包括多数 Breach NPC、多数店主、**铁匠（Bullet 部件）**、**Tailor（Forge 捷径的心容器要求）**、Ser Manuel。唯一例外是地牢里的 Winchester。
- **Old Man** 在合作模式**拒绝给物品或枪**。
- `SecondaryPlayer` 的识别方式（`GameManager.cs:693`）：`!AllPlayers[i].IsPrimaryPlayer && characterIdentity == PlayableCharacters.CoopCultist` —— **按角色身份认人**。

**你的现状**：你说过 4P 联机里邪教徒**可能仍然存在**（取决于角色选择）。需确认 4P 下角色槽位如何分配。

**4P 建议**

**核心建议：4P 下取消"邪教徒专属"语义，让所有 NPC 对所有人开放。**

理由：

1. 原版的门禁是**叙事性的**（NPC 瞧不起邪教徒这个"不是 Gungeoneer 的跟班"），不是机制性的。4P 下"谁是主角"已经不存在（四个人都是玩家）；
2. 保留门禁会导致**进度性破坏**：铁匠拒绝给邪教徒 Bullet 部件 → **若部件在邪教徒手上，本局无法完成**（wiki 明确记录了这个风险）；
3. `D3` 已经确立了"不再做玩家1/N 的区分"的精神（放弃投票、自由移动）。

**具体规则建议**：

1. **所有 NPC 服务对所有玩家开放**（店主、铁匠、Tailor、Winchester、Sell Creep、Muncher 等）；
2. **`Old Man` 恢复给物品**（原版合作拒绝是 2P 限制，4P 无理由）；
3. **`IsPrimaryPlayer` / `SecondaryPlayer` 在你的架构里已由 slot 取代** —— 建议**全局审查原版所有 `IsPrimaryPlayer` 分支**，逐个决定 4P 语义。已知需要处理的：
   - `DungeonDoorController.cs:806` 的 `DoCoopArrow` → 改为给所有远方队友画箭头
   - `Gun.cs:3228-3232, 4541, 4870` 的 **Active Reload 分支**（`ActiveReloadActivated` vs `ActiveReloadActivatedPlayerTwo`）→ 这是**选项**，按玩家自己的设置走，不要按 slot
   - `GameUIRoot.cs:268, 1359` 的 UI 索引（`IsPrimaryPlayer ? 1 : 0`）→ 改为按 slot
   - `CameraController.cs:337`、`CogOfBattleItem.cs` → 检查语义
   - `GatlingGullIntroDoer.cs:203` → Boss 入场按首位进入者
4. **`Number 2` 的"队友死亡加成"** 在 4P 下语义不明（原版是"搭档死了"）。**建议**：改为"**任一队友死亡即生效**"（最宽松，鼓励救人）或"**全员存活时失效**"。我倾向后者——语义是"你孤军奋战"，4P 下"只剩你一个"才是真的孤军。
5. **`Friendship Cookie`**（复活队友）4P 下更强（有 3 个可救对象）→ **无需改**，自然推广。
6. **`Dart Gun` "不能破秘密墙"** → 保持（原版特性）。

---

### R-11：Cultist's Past 4P 化 `✅ 已裁定`

> **裁定（用户 2026-09-19）**：**4 人 FFA**（`D30`），**最后存活者获胜、全员解锁**邪教徒 alt 服装。
> 其他角色的 Past（单人 PvE 关卡）改为**四人一起进入**，Boss 血量按人数缩放。


**名词解释**

- **The Past（过去）**：用 **Gun That Can Kill The Past** 射击自己，进入**该角色的过去**，打败过去的自己以解锁 alt 服装等。瞄准准星下的人决定进入谁的 Past。
- **进入 Past 的一般规则**：**丢失所有物品与枪，保留空响弹与护甲**（wiki 说这是开发者疏忽，故意未修）。机器人 Past 重置护甲为 6。`Galactic Medal of Valor` / `Number 2` / `Enraging Photo` 总是携带。**空响弹不进 Pilot 的 Past**（"飞船技术上是另一个玩家角色"）。
- **Cultist's Past**：**一场 1v1 PvP 决斗**，在剥空的 Barren Breach。双方各 1 把 Magnum、3 心、2 空响弹，桌子作掩体，所有出口封死。任一方获胜解锁邪教徒 alt 服装。Magnum 会打空（投掷可造成半颗心伤害、可被任一方捡起）、**空响弹与护甲带进去**（因此有优势）、一方可拿两把枪。

**4P 建议**

**方案：4P 下把 Cultist's Past 改为 4 人 FFA 决斗场。**

理由：

1. 这是**唯一一个原版就是 PvP 的场景**，4P 化很自然；
2. 但要注意：这个场景**与主局的合作目标冲突**（四人在打 PvP，谁赢？）。原版 2P 下也是冲突的（两人互相打），只是因为它是个"彩蛋式解锁关卡"，玩家接受。

**具体建议**：

- **入口**：保持"瞄准准星下的人决定进谁的 Past"；
- **若四人中有邪教徒**：进入 Cultist's Past 时，**全员进入**（而不是只进 2 人）；
- **装备**：每人 1 把 Magnum、3 心、2 空响弹、保留护甲；
- **胜负**：**最后存活者获胜**，全员解锁邪教徒 alt 服装（避免"只有一人解锁"的挫败）；
- **其他角色的 Past**（Marine/Pilot/Hunter/Convict/Bullet/Robot）：这些是**单人 PvE 关卡**。4P 建议：
  - **选项 A**：全员一起进入（Boss 血量按人数缩放），保持合作
  - **选项 B**：只有选择该 Past 的玩家进入，其他人等待
  - **推荐 A** —— 更连贯，且避免"三人干等"

**⚠️ 必须验证**：进入 Past 会**丢失物品与枪保留空响弹护甲**。你的 mod 已有检查点/库存恢复系统（`HostCheckpointState`），需要确认 Past 的"剥离装备"是**原生逻辑**还是**你需要在 4P 下自己实现**。若原生就有，**保持**（包括"保留空响弹护甲"这个 bug 特性——它是给玩家的隐性优势，改了反而奇怪）。

---

### R-12：Rat 拳击阶段（Punch-Out） `✅ 已裁定`

> **裁定（用户 2026-09-19）**：**host 单独对战，奖励全队共享**（`D31`）。
> ⚠️ 实现须**本地判定 + 主机宽容窗口校验时间戳**——招架是逐帧判定（Tail Whip 无黄色提示、Heal 只能右拳），50ms 延迟下无法精确复制。


**名词解释**

- **Resourceful Rat（足智多谋的老鼠）**：会偷玩家掉在地上的装备的 NPC/Boss。
- **三个阶段**，其中**第三阶段是 Punch-Out 拳击游戏**：变成第一人称视角的拳击对决（致敬《Punch-Out!!》），玩家需要用闪避和反击打老鼠。
- **邪教徒的特殊处境**：wiki 说该阶段"**邪教徒被绑起来，变得无用**"——即第二玩家在这个阶段**无法参与**。

**4P 建议**

**方案：让所有玩家都参与拳击阶段。**

理由：原版让邪教徒"被绑起来"是为了**简化实现**（第二玩家没法做第一人称拳击界面的分屏），不是设计意图。

**具体选项**：

- **选项 A（推荐）**：四人**轮流**或**同时**进入拳击视角打老鼠。同时进入需要做分屏或"每人一个回合"，工程量大。
- **选项 B（务实）**：**只有 host（或发起者）进行拳击对决，其他人在旁观战**，但**奖励全队共享**。这个改动最小。
- **选项 C**：**跳过拳击阶段**，直接把 Rat 变成常规 Boss（需大量改动 Rat 的阶段机，**不推荐**）。

**建议 B** —— 最小改动、保留原版演出、奖励公平。若要更完整，可后续升级到 A。

**⚠️ 注意**：`ResourcefulRatBossRoomController` / `ResourcefulRatMazeRoomController` 等在 `decompiled/` 中存在，说明阶段机是完整可查的。

---

### R-13：矿车共乘 `✅ 已裁定`

> **裁定（用户 2026-09-19）**：**四人共乘，只有一人能驾驶**（`D27`）。
> 即原版"两人共乘、只有一人能驾驶"的**容量推广**（2 → 4），**驾驶权规则不变**（只有一人能转向）。
> ⚠️ **实现边界**：`EtgMultiplayerActiveEffects.cs` 现有注释提到"**矿车分支不做**"（`:2770-2786`）。本裁定给出的是**目标语义**；是否要**落地实现**需另行决定——若维持"不做"，则本裁定仅为规则存档。


**名词解释**

- **矿车（Minecart）**：Black Powder Mine 的可乘坐载具，沿轨道行驶。
- 原版规则（wiki）："**合作模式下两名玩家可占用同一辆矿车，但只有一人能驾驶它**"。翻滚时不按方向键会留在车上。

**4P 建议**

**方案：保持"只有一人能驾驶"，但明确"谁能驾驶"。**

理由：矿车是**单人载具**的物理实体，改成 4 人各控一部分会变成不合理的物理模拟。

**具体规则建议**：

1. **乘员上限 4 人**（原版 2，自然推广）；
2. **驾驶权 = 第一个上车的人**（原版大概率是这样，需确认 `MineCartController` 的判定）；
3. **换驾驶权**：原驾驶员下车后，交给车上**最早**上车的人；
4. **表现**：非驾驶员在车上有明确的"乘客"视觉状态（原版已有此区分）。

**⚠️ 需验证**：`ActiveEffects.cs:2770-2786` 有一句注释提到"**矿车分支不做**"（`明示替代：过场不重放、矿车分支不做`）。所以你的 mod **目前明确不支持矿车**。这个裁定可以维持"不做"，或列为后续项。

---

### R-14 / R-15：火炉/水/导电 goop 跨端一致

**名词解释**

- **Goop（黏液池）**：地面上的液体层，有 11 种类型：水、油、Napalm（火 goop，自燃）、毒、Phase Web（玩家移速 −50%）、Blobulon goop（惰性）、Green Napalm（绿火，4 DPS 120s，**不伤玩家**）、奶酪（encheesed）、Mimic 唾液（移速 −66%）、酒（延迟自燃）、血（惰性）、Poopulon goop。
- **三种叠加状态**：
  - **火/燃烧**：在可燃池中蔓延（油/Napalm/酒）
  - **冰/冻结**：可冻结的池；冻结后**不能再通电**；池面湿滑
  - **通电**：**瞬时全池蔓延**；对敌 10 DPS，对玩家**半颗心**
  - 三者可**同时存在**于同一池（如 Napalm B）
- **火炉（Fireplace）**：Keep 层的壁炉。**浇水可打开通往 Oubliette 的活板门**。水桶只有 Keep 层滚得慢（为操作便利）。
- **导电**：水 goop 通电 → 全池带电。

**你的现状（已记录的边界，`:1193`）**

> "水桶 goop 为本地视觉，**火焰/导电交互不跨端一致**"

同时 `D6` 已确立"地面掉落特效各端本地计算"的哲学。

**4P 建议**

**建议提升为同步目标**，但**分两级**：

**第一级（建议做）**：**火炉浇水 → 开 Oubliette 活板门** 必须同步。
- 理由：这是**进度门禁**。如果 A 浇了水开了活板门，B 看不到门开了，就会**卡进度**（B 无法下 Oubliette）。这不是"视觉差异"，是**玩法阻断**。

**第二级（可选）**：**导电/燃烧的状态传播**
- 理由：这是**危险状态**。A 看到的带电水池 B 看不到 → B 会走进去被电死（或反之）。
- 但考虑到你的 `D6` 哲学（本地视觉）与性能现实（goop 是最大的带宽消耗源，且 `P0-1` 指出 goop 修复风暴已经导致 4~8 fps），**建议谨慎**：
  - **最小方案**：只同步**状态位**（每个 goop cell 的 火/冰/电 三态），不同步视觉粒子
  - **或者**：接受"电/火由 host 权威施加伤害"，这样即便视觉不同步，**伤害是一致的**（玩家不会莫名掉血或安全通过）

**我的推荐**：做**第一级**（进度门禁必须一致）+ **第二级的伤害权威**（host 决定谁受伤），视觉粒子保持本地。

**⚠️ 这与 `P0-1` 强相关**：任何 goop 相关的增量都要先确认 `P0-1`（goop 修复风暴 + 4MiB 内核缓冲溢出）已修，否则会加剧现有的性能崩溃。

---

### R-16：霸权币是否四人共享 `✅ 已裁定`

> **裁定（用户 2026-09-19）**：**各机独立**（`D32`），与 `D1` 一致。


**名词解释**

- **Hegemony Credits（霸权币，HC）**：**元进度货币**（存档级，不是局内货币）。来源：Boss 掉落（无伤击杀翻倍）、部分拾取物（权重 0.1479%）。
- **用途**：在 Breach 的 **Gungeon Acquisitions Dept**（Ox & Cadence 的店）解锁物品/枪；也可用于 Tailor 的捷径材料。
- **与 Shell（弹壳）的区别**：Shell 是**局内货币**（买商店），HC 是**跨局货币**（解锁）。

**你的现状**：`E-4` —— HC 未作为共享钱包同步。目前只修了原生 HUD 隐藏 bug，让每人看见**自己**的钱包。

**4P 建议**

**建议保持"各机独立"**，与 `D1`（货币本地扣除）的哲学一致。

理由：

1. HC 是**存档级元进度**，`D1` 已确立"货币各机独立"；**没有理由让局内货币独立而元进度共享**；
2. 共享 HC 会引入一堆新问题（四个人各自的解锁进度不同，"谁花的算谁的"）；
3. 你的四人会话是**朋友间游戏**（`D3` 已确立"只和朋友玩"的前提），各自解锁各自的存档是可接受的。

**⚠️ 但要处理一个具体体验问题**：Boss 掉落的 HC 拾取物，4P 下应该**每人一份**（走 `D5` 的个人份额）。这样四人都能拾取，各自进各自的钱包。**这个需要确认是否已实现**（HC 是 kind 4 consumable 吗？若是，则已走精确复制路径）。

---

### R-17：解锁 / 成就 / 元进度是否全队一致 `✅ 已裁定`

> **裁定（用户 2026-09-19）**：**各机独立**；但**捷径在会话内按 host 放行**（`D33`）——只要 host 解锁了，会话内允许全员使用，避免卡进度。


**名词解释**

- **解锁（Unlockables）**：通过里程碑、HC 购买、任务（Frifle & Grey Mauser 狩猎任务）、捷径完成、Past 击杀等**永久解锁**枪/物品。存档级。
- **成就（Achievements）**：26.5 KB 的列表，多为存档级里程碑（如 Lead God = 一局拿 5 个大师弹、Woodsie Lord = 偷 10 次）。
- **元进度**：捷径电梯材料（可跨局收集）、Boss 击杀计数、Past 击杀标志等。

**4P 建议**

**建议保持"各机独立"**，与 `R-16` 一致。

但**有一个必须处理的例外**：**捷径电梯（Tailor）的材料提交**。原版规则是材料可**跨局**收集并提交。4P 下若四人提交到**各自的存档**，则：

- A 提交了 3 空响弹、B 提交了 3 钥匙 → 两人的进度**各自累加**，这是合理的（每人都在为自己的存档努力）
- **但**：如果四人**都想用同一个捷径**（同一次会话里下到第 3 层），那需要**四人的捷径都解锁**才行——否则 A 能坐电梯，B 不能

→ **建议**：捷径的**使用**按各自存档（A 解锁了 A 能坐），但**在 4P 会话中，只要 host 解锁了就允许全员使用**（host 是权威，且避免卡进度）。

**成就**：建议各机独立（原本就是存档级）。

**⚠️ 需要你确认的**：你的 mod 目前对**元进度写入**是怎么处理的？如果四端各写各的存档，那 `R-17` 保持独立即可。**不要**试图同步元进度——那是 `D1` 哲学的直接延伸。

---

### R-18：秘密房生成本身是否已随种子一致 `🔍 验证项（非裁定）`

> 这不是裁定，是**待验证**：需确认秘密房是"生成期决定"（随种子自动一致）还是"运行时掷点"（必须同步）。见 §6.2 第 3 项。


**名词解释**

- **秘密房（Secret Room）**：每层 **90% 概率**生成常规秘密房（可有多个）。入口由**空响弹 / 护甲破裂 / 炸弹 / Lil' Bomber / 引信爆炸**开启；非无限弹药枪射击可裂墙（次数取决于伤害）；`Brick of Cash` / `Map` / `Gungeon Blueprint` / `Insight` 协同可揭示；**敌人子弹也能揭示**。
- **90% 概率但入口永不生成在**：物件后、Old Crest 房、通往 Abbey 的房间。
- **NPC 秘密房**：独立处理，每局从加权池分配一个（`EMPTY 0.8` / Brother Albern 0.01 / Evil Muncher 0.01 / Witches 0.05 / Monster Manuel 0.05 / Old Man 0.05）。

**这不是裁定，是验证任务。**

**需要你确认的**：

1. **层生成种子已同步**（`seed = baseSeed + floor*7919`），但**秘密房是"生成期决定"还是"运行时决定"**？
   - 若是生成期决定 → 随种子自动一致 ✅
   - 若是运行时掷点 → **必须同步**

2. **空响弹开秘密墙是否已覆盖**？
   - 从代码看，`EtgMultiplayerBlanks.cs` 的 capability flags 含 `breaksWalls`（`EtgMultiplayerBlanks.cs` 的 52B datagram 有 `breaksWalls` 标志），所以**应该是已覆盖**的。但需确认"墙被打开"这个**世界状态变化**是否广播。

**建议**：列为 `R14` 后的验证项。若不成立，补一个"秘密房入口开启"的环境事务（走既有 `0x7D`/`0x85` 环境请求框架）。

### 3.19 汇总：裁定表（✅ 为用户已拍板）

| # | 事项 | **最终裁定** | 类型 | 理由要点 |
|---|---|---|---|---|
| R-1 | 商店跨端一致货架 | **维持不同步**（`D1`） | 保持 | 设计哲学；4P 下"各自货架"是正向玩法；改造成本高 |
| R-2 | 商店定价/售罄广播 | **维持不同步** | 保持 | 同上 |
| R-3 | 品质独立随机 | ✅ **裁定：采纳并冻结**（`D28`） | 采纳 | 已实现且四开通过 |
| R-4 | 固定奖励 / Master Round | ✅ **裁定：Master Round 各自持有各自结算**（`D23`）；固定奖励不随机（`D7`） | 保持 | 原版语义天然可推广 |
| R-5 | 战斗房开门 | ✅ **裁定：维持现状，不改**（`D22`/`D4b`） | 保持 | 专门设计；已四开验收；手游"强制同房"是分屏取景约束，不适用；wiki 的"两人同时推门"是误读 |
| R-6 | Turbo | ✅ **裁定：全体生效**（`D17`） | 修 bug | 移速部分原版本就全体生效；"只作用 P1"是漏写守卫。⚠️ 实现前须验证 `EnemyProjectileSpeedMultiplier` 叠加 |
| R-7a | Vorpal 暴击 | ✅ **裁定：取自己的即可**（`D18`） | 取消聚合 | 不再用"两人 Coolness 之和"，按持枪者自己算 |
| R-7b | Mimic 概率 | ✅ **裁定：取四人均值**（`D34`，**更新 `D19`**） | 取消求和 | `D19` 原为"各自算各自的"，后经 `D34` 改为**四人 Curse 取均值**、判定四人一致 |
| R-7c | 开宝箱 | ✅ **裁定：每个人独立**（`D20`）；⚠️ 待确认 Mimic 判定口径 | 与 `D5` 一致 | 现有实现是主机决定 + 客户端视觉重放 |
| R-D25 | 合作掉落/弹药倍率 | ✅ **裁定：维持 1.5，不按人数放大**（`D25`） | 保持 | 代码核实：两者都是单一常量（×1.5 乘数 / 1.5 概率分母），无按人数放大结构；`D5` 每人一份已是 4 倍补给 |
| R-8 | Spread Ammo 范围 | ✅ **裁定：给队友所有武器 +20% 弹药**（`D21`） | 新设计 | 推广为全队；需防叠加、`ceil` 一致、不加距离限制 |
| R-9 | Boss DPS 上限 | ✅ **裁定：4P 血量倍率 1.5 → DPS 上限倍率 2.0**（`D26`） | 新设计 | 沿用 `(h+2)/2` 结构性公式；(1.5+2)/2 = 2.0；须主机权威 |
| R-10 | 邪教徒 NPC 门禁 | ✅ **裁定：取消，全员开放**（`D29`） | 新设计 | 门禁会卡进度（铁匠拒绝给部件）；Old Man 恢复给物品；`Number 2` 改为全员存活时失效 |
| R-11 | Cultist's Past | ✅ **裁定：4 人 FFA**；其他 Past 全员进入（`D30`） | 新设计 | 最后存活者获胜、全员解锁 |
| R-12 | Rat 拳击 | ✅ **裁定：host 单独对战，奖励全队共享**（`D31`） | 务实方案 | 逐帧招架不可同步；须本地判定 + 主机宽容窗口 |
| R-13 | 矿车共乘 | ✅ **裁定：四人共乘，只有一人能驾驶**（`D27`） | 容量推广 | 2→4 容量；驾驶权规则不变。⚠️ 现 mod 注明"矿车分支不做"，落地与否另定 |
| R-14 | 火炉浇水开活板门 | **必须同步** | 建议做 | 进度门禁，不同步会卡进度 |
| R-15 | 导电/燃烧 goop | **同步伤害权威，视觉保持本地** | 建议做 | 需先修 `P0-1` |
| R-16 | 霸权币共享 | ✅ **裁定：各机独立**（`D32`） | 保持 | 与 `D1` 一致；元进度无理由共享 |
| R-17 | 解锁/成就/元进度 | ✅ **裁定：各机独立**；捷径按 host 放行（`D33`） | 保持 | `D1` 哲学的延伸 |
| R-18 | 秘密房一致性 | 🔍 **验证项**（非裁定） | 验证 | 需确认生成期 vs 运行时 |

---

# 4. 实施顺序

### 阶段 0：R14 收口（**当前唯一优先级，本清单不参与**）

R14 的 §17.1/§17.2/§18 门槛优先于本文档一切条目：

- 11 个 P1 必须**逐项关闭**，不能用总分 18/21 抵消一个 correctness FAIL
- G1–G12 全部门槛（四端/弱网/丢包/乱序/重连/host restart/late join/回归/性能溯源）
- 性能合同（frame p95≤40ms、plugin p95≤4ms、receive+deferred p95≤2ms 等）
- 交付物：finding→test→artifact→candidateHash 矩阵、最终清单、dist 校验
- 未关项：弱网/乱序/soak/overload、finding A（B 进程冻结）、R13 跨账号真实 P2P

**阶段 0 未关闭前，不要从本文档取任何条目开工。**

### 阶段 A：R14 关闭后的第一批（清障 + 已验证故障）
1. `P0-1` goop 风暴 + 内核缓冲（若 R14 未关闭）
2. `P0-2` 金币 claimId 风暴（**R3 已标交付但实测反证**，需重新裁定）
3. `P0-3` 环境 ledger/counter 跨层清理（H1+H2 一起改）
4. `P0-4` 跨房间环境对象注册
5. `P1-5` 死亡描述符可靠化（改动小、观感提升大）
6. `P1-6` 蓄力/光束弹丸可见

**出口标准**：非主机在密集战斗中稳定 ≥30fps；金币领取成功率 >99%；跨层破坏不再假 ACK；分头探索无拒绝风暴。

### 阶段 B：补齐已有系统的缺口
7. `I-1` `H3` 拾取结算悬置（`EtgMultiplayerPickups.cs:807`）
8. `I-2` `H4` 迟到者掉落登记（`WorldLoot.cs:590-608`）
9. `V-1` 环境伤害归属
10. `S-1`/`S-2` 可靠流三缺陷 + 双传输残留（若 R14 未关闭）
11. `X-2` 主机命中限速队列

### 阶段 C：隐藏统计与掉落权威（新地基）
12. `X-4` **先定 RNG 策略**——这是后面所有掉落相关条目的前置
13. `C-1`/`C-2`/`C-4` Curse / Coolness / 属性重算
14. `C-6` 全 20 项属性同步
15. `M-1`~`M-4` Magnificence 全局计数器
16. `L-1`/`L-3`/`L-5` 清房奖励 / 宝箱 / Mimic 主机权威
17. `W-2`/`W-3`/`W-10` Jammed 与 Veteran 变体

**出口标准**：四个客户端对同一箱子掷出同一结果；Curse 变化在四端一致；Lord of the Jammed 同时出现。

### 阶段 D：世界交互
18. `S-1`~`S-4` 神龛（14 种）
19. `L-9`/`L-10` Sell Creep / Muncher（**注意 L-6~L-8 商店项已按 `D1`/`D2` 撤回，不在本阶段**）
20. `L-12` 生命分配器
21. `L-14` Resourceful Rat
22. `L-15`/`L-16` Master Round / Boss 奖励优先级
23. `N-7`~`N-13` 物件 / 陷阱 / goop 状态 / 秘密房
24. `I-4`/`I-5` 同伴 / Guon 石

### 阶段 E：Boss 与模式
25. `W-5`/`W-6` DPS 上限与单发上限
26. `W-11`~`W-13` 多部件 Boss / 多阶段竞技场 / Rat 拳击
27. `M-1`~`M-5` 四种模式变体
28. `Q-11` Past

### 阶段 F：元进度
29. `Q-9` 解锁 / 成就策略
30. `Q-2`~`Q-8` NPC 服务与任务
31. `Q-10` Breach 一致性

**第一梯队（低成本、高收益、或修 bug）**

1. **R-6 Turbo 全体生效** ✅已裁定 —— 去掉 `IsPrimaryPlayer` 守卫。但**先验证 `EnemyProjectileSpeedMultiplier` 是否叠加**（4 份 ×1.3 会到 ×2.86）。
2. **R-9 Boss DPS 上限** —— 这是**当前最严重的玩法问题**（4P 火力按单人 cap 走，Boss 战拖沓）。改一个常量 + 确认 `IsBoss` 判定。
3. **R-5 维持现状** ✅已裁定 —— 零代码量，**只需在文档里写清**"原版是 `DoCoopArrow` 提示、我们的实现是专门设计"。
4. **R-4 / R-16 / R-17 保持** —— 零代码量，记录决策即可。

**第二梯队（中等成本、明确收益）**

5. **R-14 火炉浇水同步** —— 进度门禁，走既有环境事务框架。
6. **R-10 取消邪教徒 NPC 门禁** —— 防止进度卡死；需要审计全部 `IsPrimaryPlayer` 分支。
7. **R-8 Spread Ammo 全队加成** ✅已裁定 —— 一次权威事件 + 本地应用（防叠加、`ceil` 一致、不加距离限制）。

**第三梯队（新设计、成本较高）**

8. **R-7 Vorpal 取自己 / Mimic 各自算** ✅已裁定 —— **不再需要核实原版求和公式**（裁定取消了聚合），实现形状更简单。⚠️ 仅剩一项待确认：Mimic 判定是"每玩家独立"还是"主机判定四人一致"（见 §3 R-7）。
9. **R-15 goop 伤害权威** —— **必须等 `P0-1` 修完**。
10. **R-3 冻结 `D14`** —— 已实现，只需文档化。

**第四梯队（大工程或低优先）**

11. **R-11 Past 4P 化** —— 需处理装备剥离逻辑。
12. **R-12 Rat 拳击** —— 务实方案成本可控。
13. **R-13 矿车** —— 可维持"不做"。
14. **R-18 验证** —— 独立验证任务。

---

# 5. wiki 深挖附录

### 5.1 四条最高价值发现

#### 发现 1：官方手游版已经实现了在线合作 ⚠️ 但不是 4 人

**来源**：`Mobile_Version` 页

> "Online co-op play, as well as additional co-op features;
> - An online game browser, with both locked and public lobbies.
> - **The ability for both users to play any character, without requiring player 2 to be the Cultist**, although they can still be played if the user chooses to.
> - **You are no longer locked to be on the same camera**, although you will be forced into the same room if one player enters a combat room."

**为什么这是最重要的发现**：这是 Dodge Roll / XD 官方**已经解决过**的问题清单，且解法直接可用：

| 官方手游解决的 | 你的对应问题 | 官方解法（可直接借鉴） |
|---|---|---|
| 联网合作 | 你的整个 mod | 证明引擎**可以**联网，不是架构不可能 |
| P2 必须是邪教徒 | `R-10` 邪教徒 NPC 门禁 | **放开角色限制**，任何角色都能当 P2 |
| 共享相机 | `D4` 自由移动 | **每玩家独立相机** |
| 房间门禁 | `R-5` 开门规则 | ⚠️ **"一人进战斗房 → 强制全员进入"——这条不适用，见下方警告** |

> 🔴 **重要修正（用户澄清）**：**手游版的"进战斗房强制同房"不要借鉴。**
>
> 用户明确说明：**"4 人分头探索与战斗房封锁是我专门这么设计的。"**
>
> 并且实现远比一句话精细，已在 `src/EtgMultiplayerRooms.cs` 中落地并通过四开验证：
> - `ClientWillSealOnEntry`（`:193`）+ `ClientRoomEnteredPostfix`（`:206`）：客户端因冻结原生 AI 导致本地 `activeEnemies` 为空，会走"无敌人"路径**永不封门**（"只有主机的入口会关"bug）。按**主机权威敌人数**补封印，让每个进战斗房的玩家**自己的门**关上。
> - `RemoteEntrySealGuard`（`:143`）：主机转发远端玩家进房事件时不连带封门，避免把主机锁在他没进过的房外。
> - `KeepOccupiedRoomActive` / `KeepOccupiedRoomVisible` / `RemoteRoomOccupancyPostfix`：让"队友所在但本地没人"的房间继续运转。
> - **零新增协议**——纯靠已有的 `0x74` 房间状态（origin/flags/enemies/seq）。
> - **四开已验收**（`PROJECT_STATUS.md:1132`）：A 封门期间 B 成功进入同一房间并参战；日志 `Client sealed own room Castle_Joe_Dance_011 from network enemy count 3`。
>
> **为什么手游方案不适用**：手游是 **2 人分屏**，"强制同房"是为了解决**同一块屏幕**的取景问题（两人不能在不同房间否则没法显示）。你的架构**每客户端独立相机**，这个约束**根本不存在**。强行套用会摧毁用户专门设计的自由探索（`D4`："主机的移动或双方距离不能触发跟随传送"）。
>
> **`R-10`（放开角色限制）仍然可借鉴**，但要先确认 4P 下角色槽位如何分配。

#### 发现 2：`Chancellor` 是一个**跨层、跨局**携带的持久状态 ⚠️

**来源**：`Chancellor` 页

> 如果玩家没有伤害 Chancellor 就击杀 Bullet King，Chancellor 血量被设为 1 且不再冲锋。**若被放过，Chancellor 会在下一层 BOSS 房重新出现**——意味着 **Gatling Gull 和 Trigger Twins 也能有 Chancellor**，而 Bullet King 能有**两个**。这个状态**跨局保留**（如果你在留下他活着的那一局重启）。

- **Revenge 变体**：如果上层的 Chancellor 被放过，Gungeon Proper 的 BOSS 房会出现 **Chancellor (Revenge)**，**带剑**而不是法杖，受到伤害**或 5 秒后**自动触发冲锋（血量设为 20）。
- `Old Chancellor` 同理，用于 Old King 的房间。

**为什么重要**：这是**局级（run-level）持久标志**，不是房间级状态。你的架构里"房间状态按房间注册"（`P0-4` 的跨房间注册失败问题）会导致它**无法正确追踪**。而且它有**5 秒自动触发**的时间窗，需要主机权威计时。

**`grep Chancellor` 在 `decompiled/` 零命中**——但这是部分导出，不能据此断定不存在。**建议列为验证项**。

#### 发现 3：`Kill Pillars` 同步击杀会**跳过整个最终阶段**，且**不复活队友**

**来源**：`Kill_Pillars` 页

- 4 根柱子各 555 血（共 2220）。
- 死 1 根 → 其余眼睛发光；死 2 根 → 剩余长出第三只眼；**剩 1 根 → 变身、回满血、新攻击**。
- **若最后 2 根同时死 → 最终阶段完全跳过**。
- ⚠️ **同时击杀不掉落任何物品/钥匙/大师弹，且合作模式下不会复活死亡队友**。

**为什么重要**：这是**条件分支**依赖**同时性判定**。4P 下四人同时输出会**更容易**触发"同时击杀"，从而：
1. 跳过 Boss 最终阶段（丢失内容）
2. **丢失奖励**
3. **不复活队友**

这三条在 4P 下都是**负面体验**。需要：
- 主机权威判定"是否同时死亡"（窗口多大？）
- 决定是否保留原版语义（我认为应该保留，但**必须让玩家知道**）

**同类**：`Resourceful Rat` 击杀**也不复活**队友（wiki 明确）。所以"击杀 Boss 复活队友"有**两个例外**，4P 下要在 UI 上体现。

#### 发现 4：`Punch-Out` 的招架是**逐帧判定**，网络下不可能复制

**来源**：`Resourceful_Rat_(Boss)` 页

- 大部分招架窗口由老鼠**短暂闪黄**提示。
- **Tail Whip 的招架没有黄色闪烁**，且不给星。
- **Heal 招架在吃奶酪的那一帧**，且**只能右拳**。
- Super punch 可跳过子阶段。

**结论**：`R-12` 里我建议的"host 单独对战"是**唯一可行方案**，但要补充：**必须客户端本地预测 + 主机宽容窗口校验时间戳**，或者干脆**本地判定、主机只接收结果**。逐帧招架在 50ms 延迟下必然失败。

**另外**：Punch-Out 奖励是**按拳数计的 RNG**（每拳 15% 掉半心/护甲/玻璃 Guon，上限 3 个玻璃 Guon），且 **Rat Key 最多 6 把但锁有 7 个**——4P 下钥匙分配需要设计。

### 5.2 原版写死 2 人的清单

子 agent 找到了我之前**遗漏的**硬编码 2P 点：

| # | 机制 | 原版规则 | 4P 问题 |
|---|---|---|---|
| **N-1** | **敌人血量 +40%** | 合作模式 +40%（`Co-op` 页） | 平值，无 3/4 人公式。⚠️ 但代码里是 `COOP_ENEMY_HEALTH_MULTIPLIER = 1.25f`（+25%），**wiki 的 40% 与代码不符**——见 §7 |
| **N-2** | **Spice 掉落权重** | "基于**两人**使用 Spice 的总次数" | 4 人求和会更快触顶 |
| **N-3** | **Meatbun** | "**任一**玩家受伤则伤害效果丢失" | 4P 下"任一"= 4 倍触发概率，惩罚过重 |
| **N-4** | **钥匙（Key）** | "合作模式下**两人共享**的少数拾取物之一" | 4 人共享池 |
| **N-5** | **钱（Money）** | 早期访谈说"共享钱"，但现代 wiki 描述为普通拾取物 | ⚠️ **矛盾**：需确认。这直接影响 `D1`（商店本地扣款）的合理性 |
| **N-6** | **`High Kaliber` 灵魂** | "**两人**都能踩灵魂，无论谁持枪；**死亡玩家的幽灵也能踩**" | 4 人 + 3 幽灵都能踩 |
| **N-7** | **`Pea Shooter` 协同** | "影响**两人**，给搭档的枪加成" | 4P 是给全部？ |
| **N-8** | **`Glass Cannon` / Max Pane** | "协同**不论谁持哪个都能激活**" | 已是跨玩家语义，4P 自然推广 |
| **N-9** | **`Disarming Personality` 折扣** | "合作下折扣也适用于邪教徒" | 折扣是全局的 |
| **N-10** | **`Ring of Miserly Protection`** | "合作下，**非佩戴者**买东西不会让戒指碎" | 个人归属 |
| **N-11** | **吊灯（Chandelier）** | "同时伤害**两名玩家**和敌人" | 友伤，4P 放大 |
| **N-12** | **`Gun Soul`** | "只有在**持枪者是唯一存活玩家**时才正常激活；否则变成幽灵" | "唯一存活"在 4P 下语义不同 |
| **N-13** | **`Pig`** | "**不是最后存活者就不复活**，且**可能软锁**" | 4P 下 3/4 的死亡触发不了 |
| **N-14** | **`Ser Junkan` 圣骑士** | 同 `Pig`：不是最后存活者不复活 | 同上 |
| **N-15** | **`Clone`** | "合作下若持 Clone 者先死，Clone 被消耗但**效果不触发**" | 直接失效 |
| **N-16** | **`Sprun`** | "合作下丢下 Sprun 让第二人捡，会让第一人**失去所有枪**" | 复制 bug |
| **N-17** | **`Arcane Gunpowder`（任务部件）** | "合作下**任一**玩家持有时死亡则消失"；"邪教徒持有时**无法交给铁匠**（不可丢弃）" | **任务链软锁**，4P 下 3 倍风险 |
| **N-18** | **`Baby Good Mimic` + Paradox** | "合作下 Paradox 死亡会掉 Baby Good Mimic，**无限复制随从直到崩溃**" | 崩溃源 |
| **N-19** | **`Teleporter Prototype`** | "合作下若一人在慢动作选枪时另一人用传送，**未用传送者被冻结**（只能暂停）" | 冻结 bug |
| **N-20** | **`Face Melter`** | "合作下邪教徒换弹会把放大器掉在**另一玩家位置**" | 位置 bug |
| **N-21** | **`Winchester` 射靶** | "合作下**死亡玩家能用身体挡住移动砖块**，让另一人更容易" | 4P 下 3 个幽灵都能挡 |
| **N-22** | **`Gunsling King` 挑战** | "若 P2 在'使用给定枪'挑战中开火则失败" | 4P 下谁是"他人"？ |
| **N-23** | **速度计时器** | "**邪教徒永远不能**启动计时器" | 4P 下 3 人不能启动 |
| **N-24** | **`Number 2`** | "搭档死亡时 +41% 伤害"；"该加成比合作血量缩放高 1%，正好抵消其效果" | 3 个搭档死时是**每死一个 +41%** 还是一次？ |
| **N-25** | **`Halls of Knowledge`** | "**不能**在合作模式进入" | 4P 是否保留？ |
| **N-26** | **`The Cultist` 的 Past 传送门** | Bullet 的 Past 里他空手并在 Bullet 同时获得第二把 Wooden Blasphemy；Pilot 的 Past 里他开**紫色**第二艘飞船 | **只有 1 个搭档槽位被编码**，4P 需要 3 个紫色飞船（**内容缺口**） |
| **N-27** | **`N-27` 出生物品可堆叠** | "Cultist 能堆叠重复的起始物品" | 复制源 |
| **N-28** | **`Ammoconda` 吃炮塔** | 吃炮塔 → 回血 + 加速 + **在头后长出新节段**，可无限增长；小概率**金色节段** | 身体构成是主机权威状态 |
| **N-29** | **`Treadnaught` 分部件** | 底盘 + **4 个角落炮塔**（独立开火、独立血量）+ 主炮塔 + Tanker 舱口 | 层级实体，部件独立 |
| **N-30** | **`Rat 机甲`分部件** | 驾驶舱 + **弹鼓**（毁掉移除 Missiles 攻击）+ **尾炮**（毁掉移除 Tailgun 攻击）；损坏任一**新增 Scratch 攻击** | 部件破坏**改变攻击池** |

### 5.3 世界 / 敌人高风险缺口

#### 5.3.1 敌人死亡时的**连锁生成**（需求驱动的实体创建）

| 敌人 | 死亡行为 | 连锁 |
|---|---|---|
| **Blobulon** (20 HP) | 分裂成 **2 个 Blobuloid** | 每个 Blobuloid (10) 再分裂成 **2 个 Blobulin** (1 HP) → **最多 4 个** |
| **Poisbulon** (19.2) | 变成 1 个 Poisbuloid | → 再分裂成 2 个 Poisbulin (1) |
| **King Bullat** (26) | 生成 **3–4 个** Bullat 和 Shotgat（**数量是 RNG**） | 数量需主机决定 |
| **Spent** (4.2) | **杀死 Spent 会让更多 Spent 从地里钻出** | **递归，可能无界** |
| **Treadnaught** (1520) | `Minion Bullet` 撞墙生成 Tanker，**即使子弹被空响弹提前销毁也会生成** | 反直觉 |
| **Shelleton** (78) | **死亡后倒塌，若不摧毁会复活** | 僵尸式复活，需主机计时 |
| **Blobulord** (1333.3) | 分裂成弹跳子弹，**即使全部销毁也会重组** | 无法阻止 |
| **Gummy** (26.3) | 召唤大型 **Jammed Spent** | 强制 Jammed |
| **Fuselier** (450) | 生成 **4 个蓄力 Bullet Kin** | |

**对 netcode 的要求**：必须支持**任意时刻创建新的同步实体**（不只是房间加载时）。

#### 5.3.2 敌人**伪装 / 隐藏生成**

| 敌人 | 机制 |
|---|---|
| **Ashen Bullet Kin / Shotgun Kin** | 若房间有装饰性**灰烬破坏物**，**30% 概率**不正常生成，而是**变成**其中一个无害破坏物；被打破**或 2–6 秒后**才爆出并激活 |
| **Wall Mimic** (80 HP) | **生成在墙砖里**。被**任何**子弹（玩家**或敌人**）击中、或玩家靠太近时出现。每层概率：0 个 72.73% / 1 个 18.18% / 2 个 9.1%。**不能在 Rat's Lair / R&G Dept 生成**；不能在商店/商人/电梯维护房生成。**BOSS 房仅在 curse > 4 时可生成**（概率低 50%，**永不**在 High Dragun 房） |
| **Pedestal Mimic** (180) | 2.25% 替换 Boss 奖励台，+2.1%/curse（无上限，47 curse = 100%） |
| **Misfire Beast** (48) | **自我迷彩**并创建会攻击的分身 |
| **Killithid** (45) | 召唤传送门；**分裂成 3 个自己，其中 2 个是幻象** |

**关键**：**Ashen Kin 的 2–6 秒随机计时器**是经典 netcode 陷阱——必须主机掷点并广播"爆出"事件，否则各端弹跳时间不同。

**Wall Mimic 的"是否存在"应在**地牢生成期**由主机决定并随房间载荷下发。

#### 5.3.3 敌人**瞬移 / 相位**

`Hollowpoint`（周期消失重现）、`Wizbang`（瞬移 + 在玩家附近造爆炸分身）、`Cannonbalrog`（BOSS，房间变暗 + 随机瞬移，**瞬移期间仍可被特定武器伤害**）、`High Priest`（BOSS，房间变暗 + 淡出 + **免疫大部分伤害**，但**近战/状态效果仍有效**）、`Phaser Spider`、`Gunjurer` 系列（**吸收打向它的所有子弹**，然后连同自己召唤的 6 发一起打回）、`Red-Caped Bullet Kin`。

**关键**：`High Priest` 的"淡出时免疫但有例外"是**特殊伤害过滤器**，四端必须完全一致。瞬移必须是**单一权威状态变更**（`SetActive(false)` → 新位置 → `SetActive(true)`），**绝不能插值**。

#### 5.3.4 敌人**逃跑 / 消失**

`Keybullet Kin`（掉钥匙）、`Chance Kin`（掉随机拾取）、`Red-Caped Bullet Kin`（**未被击杀则瞬移消失**；放走 5 个解锁 The Bullet——**每存档持久计数**）、`Gunsinger` / `Ammomancer` / `Jammomancer` / `Jamerlengo`（**玩家太近或受伤则取消法术并逃跑**）。

**关键**：`Red-Caped` 的逃脱计数是**每存档持久状态**，必须主机权威。

#### 5.3.5 其他特殊敌人

| 敌人 | 机制 |
|---|---|
| **Chancellor** | 见 §0 发现 2 |
| **Mountain/Lead/Flesh Cube、Dead Blow** | **房间清完才死/消失**；`Lead Cube` **清房前无法被杀死**；`Flesh Cube` 留火痕；`Mountain Cube` 死亡时爆炸并**冻结范围内其它敌人**（爆炸不伤玩家） |
| **Gunreaper** | **免疫所有伤害**，但其它敌人全死时溶解。可被冻/晕/奶酪/魅惑。**若它是唯一敌人则立刻消失** |
| **Lord of the Jammed** | 10 curse 生成，**不可杀**，跨房间跨楼层追击，镰刀 + 8 向弹幕，**无接触伤害可穿过**。商店老板躲藏、物品不可购买。**curse 降到 10 以下仍追随到下一层**。传送后它会"追赶"且**在追赶途中不攻击** |
| **Tarnisher** (30) | 抓住玩家 → **抽干当前枪的弹药 + 永久降低该玩家所有枪的弹匣大小**，直到捡到弹药 |
| **Gripmaster** (30) | 抓住玩家 → **传送到一个已清过的房间并重置、重生所有敌人**（房间级回滚！） |
| **Bombshee** (45) | 跟随其它敌人，尖叫摧毁玩家子弹；其它敌人死后自爆 |
| **Chain Gunner** (90) | 若它是房间最后一只，眼睛变红并甩出链球 |
| **Lead Maiden** (60) | **闭合时无法被伤害**；死亡时爆炸 |
| **Shambling Round** (96) | 按受伤分 3 阶段（全向环射 → 左右交替 → 全向喷射）；死亡留帽子延迟爆炸 |

### 5.4 Boss 高风险缺口

#### 5.4.1 完整 Boss 血量表（可供校验）

| Boss | 血量 | Boss | 血量 |
|---|---|---|---|
| Bullet King | 950 | High Priest | 1757.5 |
| Gatling Gull | 700 | Kill Pillars | 555 × 4 = 2220 |
| Trigger Twins | 400 × 2 | Wallmonger | 1757.5 |
| Ammoconda | 899.6 | High Dragun | 2767.8 + 500 |
| Beholster | 1072.5 | Advanced Dragun | 5200 |
| The Gorgun | 975 | Lich | 1995 / 2100 / 2100 |
| Cannonbalrog | 1520 | Resourceful Rat | 1480 + 3515 + Punch-Out |
| Mine Flayer | 1760 | Old King | 3333.2 |
| Treadnaught | 1520 | Blobulord | 1333.3 |
| Fuselier / Shadow Magician / Blockner's Ghost | 450 each | Blockner | 1200 |
| Door Lord | 1430 / 1760 / 2035 | Agunim (R&G) | 2520 |
| Agunim (Bullet's Past) | 3（**免疫常规伤害**，只被反弹魔法球伤 1 点） | Glitched Beholsters | 2 × Beholster |

#### 5.4.2 竞技场切换（关键同步点）

| Boss | 切换 | netcode 含义 |
|---|---|---|
| **Lich P1→P2** | **一只手从地里伸出把玩家拖下去** | 必须主机权威过场。**wiki 的 bug 列表是失败模式金矿**：过场中查看地图可传送出去并软锁；被抓住前掉进坑会触发坑重生并传送出 P2；P1 击杀到抓手之间快速重开会生成游荡的手并软锁。**4P 必须在过场期间锁死所有客户端的输入、地图、传送、坑重生** |
| **Lich P2→P3** | 送到新竞技场（**漂浮平台，四周是坑**） | 离开 = 掉落 |
| **Rat P1→P2** | 竞技场中央出现洞，玩家**必须跟着跳下去** | 玩家发起，但**全员都要下去** |
| **Rat P2→P3** | Punch-Out，**邪教徒被绑住无法参与** | 见 §0 发现 4 |
| **High Dragun → Advanced** | P2 第一轮攻击后，若**持有 Serpent**，龙捏碎它、变金、**回满血**进入 P3 | Serpent 存在性是**局内库存状态**，须主机校验 |
| **Agunim (R&G)** | 屋顶，四周是掉落 | 离开中央平台 = 掉坑 |

#### 5.4.3 部件破坏改变攻击池

- **Treadnaught**：4 个角炮塔独立开火；炮弹**渐进摧毁房间柱子**（持续的战斗场地状态）
- **Rat 机甲**：毁弹鼓 → 移除 Missiles；毁尾炮 → 移除 Tailgun；损坏任一 → **新增 Scratch**
- **Ammoconda**：吃炮塔后**在头后长节段**（可无限），炮塔是独立可破坏实体；节段受伤到一定程度**不再攻击**
- **Trigger Twins**：各 400 血。**若另一只死时最后一只血量 < 50%，它回血到 50%**（条件依赖**死亡顺序 + 当前血量**，必须主机判定）

### 5.5 DPS 上限与伤害上限

#### 5.5.1 Boss DPS 上限（3 秒窗口）

wiki 逐条列出了层别表（这与我在 `decompiled/` 里找到的代码公式不同，见 §7）：

| 层 | AFtA（现行） | Classic（旧） |
|---|---|---|
| Keep / **Oubliette** | **30** | 25 |
| Gungeon Proper / **Abbey** | **42** | 35 |
| Black Powder Mine / **Rat's Lair** | **60** | 50 |
| Hollow / **R&G Dept.** | **70** | 58 |
| Forge | **78** | 65 |
| Bullet Hell | **80** | 70 |

- 单发上限 = 层上限 × 3
- 合作 +70%（wiki） / ×1.625（代码）
- **Boss Rush 完全无 DPS 上限**
- 免疫：Glass Cannon、Makeshift Cannon、Yari Launcher、Boxing Glove 三星拳、High Kaliber 灵魂、**单发 ≥1000 伤害**

**⚠️ 关键**：这是**每 Boss 的 3 秒滑动累加器**。若各客户端独立施加，有效 DPS 会**减半**。必须单一权威。

#### 5.5.2 普通敌人伤害上限（**独立系统**！）

- 单个弹丸对普通敌人/miniboss 上限 **300 伤害**
- **不是** DPS 上限——是**每弹丸平值上限**（射速快的枪 DPS 更高）
- 不会把伤害归零
- **Boss Rush 中无此上限**
- 单发 ≥1000 免疫；免疫 DPS 上限的武器也免疫此上限
- **趣味后果**：Boss Rush 无上限 + 4 根柱子，**`Big Boy` 一次命中 4 根柱子就回满**，可无限连发近乎秒杀

### 5.6 环境与危险系统

#### 5.6.1 Goop 完整表（11 种 + 3 种叠加态）

| Goop | 可燃 | 可冻 | 可电 | 效果 |
|---|---|---|---|---|
| **水** | 否（除 Mega Douser + Napalm B） | **是** | **是** | 单独无效果；冰伤爆炸会造水并立刻冻结 |
| **油** | **是** | 否 | 否 | 单独无效果，只为被点燃 |
| **Napalm**（火 goop） | **是** | 否 | 否 | 溢出后**立即自燃**。火是**状态**，不是 goop |
| **毒** | 否 | 否 | 否 | 对敌施加中毒；玩家毒meter 满则受伤 |
| **Phase Web** | **是** | 否 | 否 | **玩家移速 −50%**；**被走过的地方寿命减少**（更快消失） |
| **Blobulon Goop** | 否 | 否 | 否 | 无效果；**可浇灭火炉** |
| **Green Napalm** | **是** | 否 | 否 | 绿火：**仅对敌人** 4 DPS / **120 秒**（≈无限）；**不影响玩家** |
| **奶酪** | 否 | 否 | 否 | 对敌 encheesed，逐渐固化到不能动；**杀死固化敌人会生成更多奶酪** |
| **Mimic 唾液** | 否 | 否 | 否 | **玩家移速 −66%** |
| **酒** | **是** | 否 | 否 | 初始无效果，**片刻后自燃**（比 Napalm 延迟更长） |
| **血** | 否 | 否 | 否 | 无效果；**可灭引信/火炉**。Iron Coin 的血**永不消退** |
| **Poopulon Goop** | 否 | 否 | 否 | 无效果，**极快消失** |

**三种叠加态（可同时存在）**：
- **火**：可燃池**蔓延全池**；飞行敌人**也受影响**（但**飞行的玩家免疫**）；点燃源包括爆炸、火属性弹、Phoenix 枪口、Fossilized Gun 换弹、Jetpack 悬停、掷出的香烟、引信、**燃烧的敌人踩上去**（**燃烧的玩家不会点燃**）、火焰陷阱下方
- **冰**：可冻池蔓延全池；**玩家移动打滑**；**冻住的 goop 不能被电，但电过的 goop 可以被冻** → "带电的冰"
- **电**：**瞬时蔓延全池**，且**不会蔓延到之后溢出的 goop**；对敌 10 DPS、对玩家**半颗心瞬时**。`Battery Bullets` 让**所有**弹丸带电属性，因此所有子弹都能电解 goop

#### 5.6.2 玩家状态（meter 累积）

| 状态 | meter 行为 | 预防 |
|---|---|---|
| **燃烧** | 站在火上持续累积；**翻滚会排空** | Ring of Fire Resistance / Hazmat 等。**火免疫不能防火焰陷阱** |
| **中毒** | 站毒上累积；离开则排空 | Monster Blood / Bug Boots / Gas Mask 等 |
| **诅咒** | **每次 meter 满给 1 点 Curse**；在**诅咒罐**光环内累积 | 无物品可防 |
| **潜行** | 敌人看不见你；**常因翻滚或开火取消** | Grey Mauser 等 |
| **石化** | **不能开火**（Gorgun 波 + Challenge 修饰符） | — |
| **愤怒** | **伤害翻倍**，变红 + 类似 Jammed 的粒子云 | Enraging Photo / Table Tech Rage |

**注意**：**进入 Bello 的商店会清除燃烧状态**。

#### 5.6.3 敌人状态效果（完整数值）

| 状态 | 精确效果 |
|---|---|
| **Buffed** | **+200% 血、+50% 移速、−33% 攻击冷却**（Gunsinger 单体 / Aged Gunsinger 全体） |
| **火** | 标准燃烧 goop **4 DPS / 4s**；酒 goop / Fallen Bullet Kin / Flesh Cube / Leadbulon **10 DPS / 10s**；Sunlight Javelin 4 DPS/10s；Dragunfire 4 DPS/2.5s；Demon Head/Copper/Chaos Ammolet **6 DPS/4s** |
| **绿火** | 所有来源统一 **4 DPS / 120 秒** |
| **毒** | 毒 goop **5 DPS / 10s** |
| **魅惑** | 被魅惑者攻击**其它敌人**；没其它敌人则停手；**其子弹仍能伤玩家**；魅惑的 Gunsinger **不会给玩家加 buff**；**Boss 不能被魅惑**（但召唤物可以） |
| **Encheesed** | 减速；多次施加 → **完全固化停止一切行动**；**Boss 会减速但不会固化** |
| **恐惧** | 敌人**逃离玩家** |
| **减速** | 减速。**Boss 会逐渐累积抗性直到几乎无效**（**每 Boss 累加器**） |
| **冻结** | 多次施加 → **冻实停止一切**；**完全冻结结束时敌人受到 = 基础血量 1/3 的伤害**；**Boss 只减速永不冻实** |
| **眩晕** | **不能移动或攻击。Boss 不能被眩晕** |
| **虚弱** | **大幅降低血量**（仅 `The Red Hood` 协同） |

**两个关键交互**：
1. **敌人可以同时被冻和被烧**
2. ⚠️ **冻结被击碎时敌人常常跳过死亡效果**（爆炸、掉 goop、生成更多敌人）——**这个"跳过"必须四端一致**，否则连锁生成分歧

#### 5.6.4 Jammed 系统（完整表）

| Curse | 敌人 Jam 概率 | Boss Jam 概率 |
|---|---|---|
| 0 | 0% | 0% |
| 1–2 | 1% | 0% |
| 3–4 | 2% | 0% |
| 5–6 | 5% | 0% |
| 7–8 | 10% | 20% |
| 9 | 25% | 30% |
| 10+ | **50%** | **50%** |

- 伤害：**整颗心**（子弹 + 接触伤害）；**不适用于爆炸**；**护甲每次只碎一片**
- 血量：普通 `base × 3.5 + 10`（上限 `175 × 层倍率`）；Boss `base × 1.2 + 100`
- **`Beholster` 是唯一 Jam 后改变攻击模式的 Boss**（4 火箭而非 2）
- **`Trigger Twins` 在 7+ curse 时各自独立判定**——可能一只 Jam 一只不 Jam
- **`Double Lich`：普通 Lich 永不 Jam，第二只永远 Jam**
- **Advanced Dragun 与 High Dragun 可独立 Jam**
- **Bullet Hell 和 Abbey 某些房间布局无视 curse 强制 Jam**（仅这两层）

### 5.7 陷阱与可破坏物

#### 5.7.1 陷阱

| 陷阱 | 层 | 伤敌 | 行为 |
|---|---|---|---|
| **吊灯** | Keep | **是** | 挂在与**房间内开关**相连的链上；开关**位置映射按房间布局固定**。**玩家和敌人的子弹都能触发开关** |
| **锯片** | 多层 | 否 | **按房间布局的固定路径**移动 |
| **尖刺** | 多层 | 否 | 踩上后**延迟**弹出 |
| **滚木** | 多层 | **是** | 长度由房间布局决定，来回滚动 |
| **火焰陷阱** | 多层 | 否 | 固定间隔喷火；**不同陷阱间隔偏移** → 复杂图案 |
| **火焰管** | Forge | **是** | 被射中后喷火 **10 秒**，之后无法再激活 |
| **旋转火** | Forge | 否 | 绕骷髅旋转的火条 |
| **活板门** | 多层 | 否 | 踩上延迟塌陷 |
| **塌方** | Mine | **是** | 射红色柱塞 → 落石；**落石撞击会像爆炸一样点燃油** |
| **炮塔** | 多层 | 否 | 固定间隔前射 |
| **矿车炮塔** | Mine | 否 | 沿轨道移动射击，可被爆炸摧毁；**清房后停用** |
| **粉碎机** | Oubliette/Forge | **是** | 夹墙，**对敌 35 伤害** |
| **火环** | Bullet Hell | 否 | **清房后仍持续发射** |

**注意**：大多数陷阱**免疫时间停止效果（Aged Bell）**。被炮塔/矿车炮塔/旋转火杀死 → 死因显示 **"your own slow reflexes"**。

#### 5.7.2 可破坏物

- **爆炸桶**：≈35 伤害；**翻滚穿过它可无爆炸摧毁**
- **水/油/毒桶**：滚动留 goop；**水能浇灭火炉和引信**；**Keep 层的水桶滚得慢**（为 Oubliette 谜题操作便利）
- **桶通则**：**不会滚进坑**（停在边缘）；**敌人（尤其 Bullet Kin）会被滚动的桶吸引并射击它**
- **桌子**：翻桌动画期间**清除附近子弹**，玩家短暂无敌；可推动；损坏到一定程度破碎，**破碎时也吸收子弹**；可被翻滚越过 **3 次**（石桌 **2 次**）；**同时推多个翻倒的桌子会显著减速玩家**
- **棺材**（Hollow）：只能沿长边翻；**有概率朝翻转方向喷毒锥**
- **杂项 clutter**：接触 Gundead 或玩家**立即破碎**；**极小概率出 Gun Fairy**；Challenge `Pot Shots` 下破碎时会射子弹；**石笋（Mine）吸收多发并阻挡 Gundead 移动**
- **火盆**：可翻，留火痕；**不提供掩体、不清弹、不触发 Table Tech**；翻滚穿过可摧毁；**会阻挡 Lead Cube 等敌人**
- **诅咒罐**：紫光环，站久了 **+1 curse 且罐子破碎**；可射可碰；**计入击杀数（Polaris）**；光环视觉穿墙但效果不（PS4 例外）
- **油灯**（Mine）：射碎留油；**Gungine 无限弹药来源**
- **矿车**：玩家可坐；**Bullet Kin / Red Shotgun Kin / Executioner 也会坐**；有些载有爆炸桶或炮塔；**合作下两人可共乘，但只有一人能驾驶**
- **镜子**：反射显示一个**未解锁的宝箱**；在反射靠近宝箱时交互 → **碎镜 +3.5 curse**；射碎也算 **+3.5 curse** 但**宝箱永远拿不到**；镜中箱**可能是 Mimic 或 Glitch 宝箱**；**可以被冻住**（遮挡反射，但宝箱仍可开）
- **恶魔脸**：给予黑市通道
- **火炉**（Keep）：用任意非可燃 goop 浇灭 → 栅栏塌陷 → 隐藏开关 → 打开活板门房（Oubliette）；**在开关被访问一次之前，火炉房不会随机生成水桶**

#### 5.7.3 复活箱（完整语义）

- **一名玩家死亡时，当前层所有剩余宝箱变成黄色骷髅箱**
- **不需钥匙、无战利品**、以满血复活幽灵（带彩带）
- **打破 = 打开**（效果相同）
- **Mimic 也进入复活形态，且射击/打开时不会苏醒**
- **两人都活着时，所有复活箱变回原类型**——**所以必须主机保存"原本是什么类型"**（地图图标不变，所以你仍能识别原始品阶）
- **Glitch 宝箱在复活形态下**：保留 glitch 外观，打开会**把两个玩家都传送到 Glitched Beholsters 并同时复活死者**
- **Truth 宝箱在复活形态下**行为相同，但仍需先和 Albern 对话

### 5.8 ⚠️ wiki 与代码的已知不一致

这是最有价值的一节——**不要盲信任何一方**。

| # | 项目 | wiki 说 | 代码/反编译说 | 处理建议 |
|---|---|---|---|---|
| **1** | **合作敌人血量** | `Co-op` 页："**+40%**" | `GameManager.cs:262`：`COOP_ENEMY_HEALTH_MULTIPLIER = 1.25f`（**+25%**） | **以代码为准**。wiki 的 40% 是错的（或来自旧版/别的平台） |
| **2** | **Boss DPS 合作倍率** | `Bosses` 页："**+70%**" | `HealthHaver.cs:434`：`(COOP_ENEMY_HEALTH_MULTIPLIER + 2f) / 2f` = `(1.25+2)/2` = **1.625（+62.5%）** | **以代码为准**。且代码的公式是**结构性**的（绑定血量倍率），比 wiki 的平值更可信 |
| **3** | **开门规则** | `Co-op` 页："门只有在**两名玩家同时**推门时才能开" | `DungeonDoorController.cs:806`：实际是 `DoCoopArrow()`——**给另一个玩家画箭头提示**，门本身单人可交互 | **以代码为准**。wiki 是误读。这条在 §3 的 `R-5` 已指出 |
| **4** | **Curse 在合作下是否共享** | **wiki.gg**："per character 独立追踪" | **Fandom**："不独立"（旧版） | 以 wiki.gg 为准（较新） |
| **5** | **钱是否共享** | 早期访谈（Dave Crooks）："**共享钱**"；现代 wiki：描述为普通拾取物；`Key` 页明确说**钥匙共享** | 未在反编译中确认 | ⚠️ **直接影响 `D1`**（商店本地扣款）。若钱真是共享的，`D1` 的"货币本地扣除"就与原生语义冲突。**建议优先核实** |
| **6** | **`EnemyProjectileSpeedMultiplier` 是否叠加** | wik 未提；但代码有 `COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER = 0.9f`（**合作下敌人子弹降到 90%**） | `PlayerController.UpdateTurboModeStats` 里 Turbo 的敌人子弹 ×1.3 是**挂在玩家自己的 stat 上** | ⚠️ **必须验证消费路径**。若是全屏生效，4 人各挂一份会变 ×1.3⁴ = ×2.86 |
| **7** | **N-1 敌人血量 +40%** 与 **N-2 Turbo 只作用 P1** | wiki 都说是"设计" | 代码显示 Turbo 的移速部分**本来就全体生效**，"只作用 P1"是 `if (IsPrimaryPlayer)` **漏写守卫** | **以代码为准**，当 bug 修 |
| **8** | **`Chancellor` / `RoomHandler` 等** | wiki 有详细页 | `decompiled/` **零命中**（部分导出，2370 类型，`RoomHandler.cs` 缺失） | **不能据 grep 断定不存在**。需完整反编译或运行时验证 |

**方法论结论**：`decompiled/` 是部分导出，`grep` 未命中**不等于**原版没有。凡"零命中"结论（我之前的 Curse/Coolness/Shrine/Punchout 等）都应加上这个限定。

### 5.9 官方已修复的合作 bug（分歧决策清单）

每条都是 netcode 必须**选择复刻或修复**的点：

**来自 `Co-op` 页：**
1. 玩家在下一层电梯前死亡 → 下层的宝箱**不会**变成复活箱（除了生成的）；打开它们等于复活箱；若两人都活着，未生成的宝箱**无需钥匙**就能开
2. Paradox + 替换枪皮肤神龛 → Cultist 无枪开局，靠 failsafe 生成随机弱枪
3. Paradox 死亡 → 起始物品掉落且**重生时再次出现**，Rainbow 局可无限刷（Bowler 不会偷）
4. Cultist 捡起 Rat 正在偷的物品 → **Rat 原地软锁**到下一层
5. 任何玩家在 **Drill** 开箱时死亡 → 箱子复活了玩家但**无法完成开锁** → **钻头房软锁**
6. Cultist 持有 Bullet 部件 → 铁匠无视他 → **无法交付**
7. Gunslinger 死亡而 Cultist 存活 → **无限掉落起始枪**直到 Gunslinger 复活
8. Turbo 速度修正只作用 P1 直到 P1 死

**来自 `The_Cultist` / `The_Paradox`：**
9. Paradox 掉起始物品后死亡 → 再给一个起始物品；Cultist 可堆叠重复
10. **Save Button 重置双方装备** → 可刷多个起始枪
11. **Riddle of Lead** 在装备栏 → 幽灵被其治疗回血，变成**不可复活**；另一玩家再死 → **两人同时当幽灵** → 游戏无法失败但大概率软锁
12. 任何增加心容器的物品在死亡时 → **被杀的玩家永不复活**；宝箱对着活着的玩家播复活动画并治疗他
13. Paradox/Gunslinger 在死亡页**缺少墓碑图标**

**来自各物品页：**
14. `Gun Soul` 合作死亡 → **永久失去所有被动物品**
15. `Clone`：合作下先死 → 被消耗、无效果、搭档无法拾回
16. `Pig` / `Ser Junkan` 圣骑士：不是最后存活者则不复活；**`Pig` 可能软锁**
17. `Sprun`：P2 捡起掉落的 Sprun → P1 **失去所有枪**直到存档/重载
18. `Baby Good Mimic`（Paradox，合作）→ **无限随从复制直到崩溃**
19. `Arcane Gunpowder` 持有者死亡则消失
20. `Spice`：死亡移除该玩家的属性修正（**计数不重置**）
21. **Rainbow 局两人同时抢物品 glitch** — v2.1.8 已修
22. `Teleporter Prototype` 冻结
23. `Face Melter` 放大器掉在错误玩家位置

**来自 `Challenge_Mode`：**
24. `Gun Queue`：死亡玩家**失去所有手持枪**
25. `Unfriendly Fire`：玩家在弹跳前就能互相打到

**来自版本历史（部分）：**
- v2.1.7：修复"**两名玩家同时被拖入地狱**导致的罕见软锁"
- v2.1.7：修复"合作进入某些秘密层时一名玩家有飞行"的崩溃
- v2.1.8：大量合作修复（投枪进合作 Past 崩溃、完成合作 Past 崩溃、开某些霰弹枪时死亡崩溃、Patches & Mendy 软锁、Paradox 带护甲物品时无法复活、**Turbo 模式部分效果在合作下被放大**等）

### 5.10 确定性 / RNG 清单

| 域 | 文档化的 RNG | 备注 |
|---|---|---|
| **地牢布局** | 房间布局 + 地牢流 | ⚠️ **Bullet Hell 只有单一地牢流**——连通性固定，**可硬编码** |
| **秘密房** | 每层 **90%** 概率；可有多个；常规/NPC 池分开；**NPC 秘密房每局只选一次**（EMPTY 权重 0.8）；布局按权重随机 | |
| **宝箱内容** | 按宝箱类型决定品质池 | |
| **Boss 奖励品质** | 随机，受枪数规则加权（80% / 70% / 37.5% 出枪概率） | |
| **清房掉落** | 弹药 + 拾取物概率，**合作提高** | |
| **Mimic 生成** | 宝箱按 curse；Pedestal 2.25%+2.1%/curse（无上限）；Wall Mimic 每层 72.73/18.18/9.1% | |
| **Jammed 掷点** | 每敌人/每 Boss 概率表 | |
| **敌人构成** | Fireplace 房示例：4 个随机 Kin 变体（84.74% Bullet Kin / 8.47% Red Shotgun Kin / 各 1.69% AK-47、Bandana、Veteran、Blue Shotgun Kin）；2 个随机 Bullat 变体（各 25%）。**更高 curse 会把概率推向 Bandana/Veteran/AK-47 和 Grenat/Spirat** | |
| **Ammoconda 金色节段** | "极低概率" | |
| **Rat 掉落** | 按子阶段 A/B/C 档；被击 5–8 次后 Co/D/C；**每拳 15%** 掉拾取；钥匙奖励 | |
| **Gatling Gull 落点** | 一个攻击"落在随机位置" | |
| **Terminator 霰弹** | 25/50/25% 分布 | |
| **Rat 治疗** | "每阶段最多治疗两次，且只在失血时" | |

**关键**：`Resourceful Rat` 迷宫、秘密房、以及 **Black Powder Mine 的 Rat 房（每次进入该层都会换房间）** 是额外的**生成期状态**。

### 5.11 商店 / 经济完整细节

#### 5.11.1 货架生成

| 槽位 | 填充率 |
|---|---|
| 1 | 95% |
| 2 | 50% |
| 3 | 20% |

- 槽位**独立**填充（1 和 3 可以不依赖 2）
- 每个已填槽位有 **20%** 概率被换成随机拾取物
- 物品 **50/50** 物品 vs 枪
- **S 级在商店永远 0%**（无法购买）；Original 档位下 **A 级也是 0%**

**侧桌**（独立池，每槽）：空响弹 **40.82%** / 玻璃 Guon **8.16%** / Map **2.04%** / 空 **48.98%**

**商店品质分布**：

| 层 | D | C | B | A | S |
|---|---|---|---|---|---|
| Keep | 60 | 30 | 10 | 0 | 0 |
| Oub/Proper | 55 | 35 | 10 | 0 | 0 |
| Abbey/Mine | 40 | 40 | 15 | 5 | 0 |
| Hollow | 20 | 30 | 30 | 20 | 0 |

#### 5.11.2 价格表（含倍率）

| 层（倍率） | 玻璃Guon | 半心/空响弹 | 护甲/钥匙 | 全心/弹药 | D | C | B | A | S |
|---|---|---|---|---|---|---|---|---|---|
| Keep (100%) | 10 | 20 | 25 | 30 | 35 | 45 | 65 | 90 | 120 |
| Oub/Proper (120%) | 12 | 24 | 30 | 36 | 42 | 54 | 78 | 108 | 144 |
| Abbey/Mine (140%) | 14 | 28 | 35 | 42 | 49 | 63 | 91 | 126 | 168 |
| Hollow (150%) | 15 | 30 | 38 | 45 | 52 | 68 | 98 | 135 | 180 |
| Forge (160%) | 16 | 32 | 40 | 48 | 56 | 72 | 104 | 144 | 192 |

**折扣**：Goopton −20%、Trorc −20%、Cursula −50%（**+2.5 curse/次购买**）、黑市全部 −50%（除 Flynt，钥匙价不变）、Rat 商人 0。物品折扣**在背包内叠加**：Disarming Personality −15%、Iron Coin −20%、Smiley's Revolver −15%。

#### 5.11.3 激怒 / 偷窃 / 离开状态机

- **射击**：第 1 枪警告；第 2 枪拔霰弹枪、**价格翻倍**；第 3 枪开火 + 把玩家传送出去 + **本局不再出现**（物品消失，后续层商店空）。Bello 是**唯一对枪击有敌意**的 NPC，**能杀死玩家**（死亡页显示 "Justice"）。
- **偷窃**：物品标签变红 + `<steal>`。Bello：**第 1 次 100% 未被发现**，第 2 次 50%，之后 20%。其它商人：第 1 次 100%，之后 20%。被抓 → Bello **本局关闭**（含后续层）；其它商人**仅本层关闭**。每次偷窃 **+1 Curse**。`Grappling Hook` / `Directional Pad` 可能第 1 次就被发现，但**你仍保留物品**。存档累计 10 次偷窃 → Woodsie Lord + Shelleton Key。**Clone 复活不会恢复 Bello**。黑市各商人**独立计偷窃次数**。
- **Lord of the Jammed 进店** → Bello 消失但**下一层回来**。
- **玻璃柜**（Gungeon Proper 商店）：Prime Primer 未交付时 ≥110 coin；Bullet-Past 建成后 **Gnawed Key 1000 coin，可跨多局支付**，之后 **115 coin**。**玻璃柜里的东西可以被偷**；偷走未付清的 Gnawed Key **不会**设定 115 价格、也**不算购买**。
- **Payday 物品**（Clown Mask / Drill / Loot Bag）：解锁前 5% 商店概率；**持有 "Biggest Wallet" 成就则 100%**；价格 **9999 coin**；必须偷或逼 Bello 离开，此时它们**不消失且价格归 0**，然后永久解锁。

#### 5.11.4 Annex NPC 池（权重）

| NPC | 需求 | 权重 | % |
|---|---|---|---|
| Muncher | 非 Keep；Proper ≥1 | 0.5 | 30.21 |
| Sell Creep | 持 Master Round 时非 Hollow | 0.5 | 30.21 |
| Vampire | Cell | 0.25 | 15.1 |
| Old Red / Cursula / Flynt / Goopton | Cell | 各 0.1 | 各 6.04 |
| Evil Muncher | 非 Keep；Hollow ≥1 | 0.005 | 0.3 |

**新存档上唯一可能的 Annex NPC 是 Sell Creep**（未解锁的直接移出池子，其余百分比重新缩放）。

#### 5.11.5 黑市

- 除 Rat Lair / R&G / Bullet Hell 外任意层的**恶魔脸**进入。进入需 **≥100 coin 或 ≥1 Curse**（否则被喷出并受 1 伤害）。**访问一次后即使钱/curse 掉下来，也能用地牢地图传送器重进**。
- 内含 Old Red / Cursula / Goopton / Flynt（各 3 件，半价）+ 打折的 Winchester。
- **用水属性枪射嘴**（Mega Douser / Siren / Barrel / Glacier / Bubble Blaster / Bubble Lead / Starpew / Tear Jerker；**Compressed Air Tank 不行**）会吐出一个随机 **A/S** 物品——**Rainbow 局也有效**。
- **LotJ 在里面** → 所有商人停止出售。

#### 5.11.6 货币细节

- **Money 拾取物**：铜=1、银=5、金=50。
- ⚠️ **敌人若伤到你的"血"就不掉钱**（护甲伤害不算）。
- **Jammed 敌人**：33% +1 / 33% +2 / 33% +5。
- **Sell Creep** = 基础价的 **45% 向上取整**（N=3、D=16、C=21、B=30…）。
- **Vampire** = 每半心 20 × 层倍率。**无视护甲；不能与 The Robot 交易**；3 次交易 → Wood Beam。
- **Loot Bag** 让地面钱翻倍，被击中时掉 15–30%（上限 120）。
- **Hegemony Credits**：Boss 掉 1–3（F1）/ 1–4（F2/Oub）/ 2–5（F3/Abbey/Hollow）；**无伤翻倍**（Rainbow 局只略微增加）。**Blessed 模式和 Boss Rush 无 HC**。捷径局上限 1–2（×2 → 最多 4）。**离房时自动收集**。

### 5.12 Magnificence 精确公式

**两个分量**：
- **Item Magnificence**：局开始为 0；**每首次拾取一个 A 或 S 品质物品/枪 +1**；**永不减少**（丢弃/出售/摧毁都无效）；跨层保留
- **Generated Magnificence**：**层生成时设为该层红箱 + 黑箱的数量**；**打开或摧毁其中一个 −1**；**不跨层**（只有未打开的不携带）

**降级公式**（当层奖励掷到 A/S 时触发）：
```
downgradeChance = (1 − (0.006260342 + 0.9935921 × e^(−1.626339 × M))) × 100%
其中 M = itemMagnificence + generatedMagnificence
```
**仅对层生成宝箱**：`M = itemMagnificence + (generatedMagnificence × 2)`

| M | 降级概率 |
|---|---|
| 0 | 0% |
| 1 | 79.84% |
| 2 | 95.53% |
| 3 | 98.62% |
| 4 | 99.23% |
| 5 | 99.34% |

降级后用**同一分布但去掉 A/S** 重掷。

**边界情况（对 mod 重要）**：
- **层间保存/退出会把 magnificence 重置为 0**（可利用刷 A/S）；以 Gunslinger 载入会重算并封堵
- 基础心容器物品（Heart Holster / Heart Purse / Heart of Ice）**即使从红箱出也不加** magnificence
- **`Lament Configurum` 虽是 B 档但会加** item magnificence
- **`Seven-Leaf Clover` 对宝箱房宝箱覆盖 magnificence**
- Gunslinger 起始为 0（尽管持 Lich's Eye Bullets）；**快速重开会给 1**
- Paradox 起始物品不加；丢下再捡起 Paradox 稀有物品会 +1
- **本层未开的稀有箱会给 boss/清房/商店奖励 +1 generated magnificence 惩罚**
- 代码名：`floorMagnificence` + `magnificence`

**Boss 掉落品质（两档位相同）**：

| 层 | D | C | B | A | S |
|---|---|---|---|---|---|
| 1 | 10 | 50 | 35 | 4 | 1 |
| 2/Oub | 0 | 40 | 44 | 11 | 8 |
| 3/Abbey | 0 | 20 | 40 | 30 | 10 |
| 4 | 0 | 10 | 50 | 30 | 10 |

**宝箱品质分布（AG&D / Classic）**：F1 35/32/20/9/4 与 42.5/35/15/5/2.5；F2 10/37/40/9/4 与 20/32.5/35/9/3.5；F3 2/26/54/12.5/5.5 与 10/22/50/12.5/5.5；F4 2/20/50/20/8（相同）；F5 0/10/42.5/35/12.5（相同）。

**⚠️ 还有一个 `Synergy Factor`**（我之前没提）：每局隐藏掉落倍率，影响"会与已持物品产生协同"的物品权重。
- 新存档 ×5.999262 → 随层递减：Gungeon ×3.999557、Mine ×2.499778、Hollow ×1.999852、Forge ×1.799881
- 已遇 1 个协同 ×1.120989、2 个 ×1.026809、3 个 ×1.008289
- **统计"全层遇到过的协同"**（丢弃不减少）
- ⚠️ **保存/退出不重置**，但有 bug：丢下协同物品后存/读会把它从"遇到过"计数中隐藏

**`Gun Class` 掉落权重**：持有某 class 的枪会让再出该 class 的概率 **减半**（`chanceToGetGun × 0.5^A`）；SHITTY class 减 90%；NONE class 豁免。

### 5.13 完整属性表

⚠️ 关键：属性**只有在"重算"后才生效**。重算触发于：**受伤、拾取/丢弃任何物品或枪、切换手持枪**，以及各种边缘触发。**Lord of the Jammed 只在 ≥10 curse 且发生重算时才生成**——所以进新层时只要不受伤/不拾取/不换枪就能避开他。

| 属性 | 默认 | 语义 |
|---|---|---|
| **移动速度** | **7** | 点数加法为主，部分百分比。`Number 2` 在单机或搭档死亡时 +2 |
| **射速** | 1 | 直接乘数作用于枪冷却（1.2 → 冷却 ×0.8）。光束还兼作伤害乘数 |
| **精准度** | 1 | ⚠️ **反向：越高越差**。Marine = 0.83（Military Training −17%） |
| **生命** | 按角色 | Robot 无心容器 |
| **Coolness** | 0 | |
| **伤害** | 1 | 乘数（1 = 100%） |
| **弹速** | 1 | 乘数 |
| **弹药上限倍率** | 1 | 乘数；Pilot 1.1。最终弹药**四舍五入取整**。Bandana ×4；Reloaded dice +125%、Limited dice −30%。**对无限弹药枪和 Microtransaction Gun 无效** |
| **换弹速度** | 1 | ⚠️ **反向：越高越慢**。0.8 = 80% 时间 |
| **穿透** (`AdditionalShotPiercing`) | 0 | **加法**。**小数向下取整**。首次穿透后伤害 −50% |
| **击退倍率** | 1 | 乘数 |
| **Curse** | 0 | |
| **弹匣容量** (`AdditionalClipCapacityMultiplier`) | 1 | 对有弹匣的枪的乘数 |
| **弹跳次数** | 0 | 加法 |
| **每层空响弹** | 0 | 加法 |
| **弹丸尺寸** | 1 | 乘数（光束宽度**无上限**） |
| **翻滚伤害** | 0 | 加法 |
| **对 Boss 伤害** | 1 | 乘数 |
| **翻滚速度倍率** | 1 | 乘数 |
| **额外主动道具容量** | 0 | **额外**槽位（在 1 个保证槽之上）。Pilot 起手 1 |

### 5.14 模式变体完整参数

#### 5.14.1 Turbo（已确认，含代码验证）

倍率：玩家移速 ×1.4、翻滚**速度** ×1.4、敌人子弹速 ×1.3、敌人移速 ×1.5、敌人出生动画加速。
**不影响**：翻滚距离、换弹速度、敌人攻速、宝箱引信、射速、物件/陷阱/桶移动。**Past 中无效果**。与"战斗外加速"叠加。

#### 5.14.2 Rainbow 模式

- 每层开局 Bowler 给一个彩虹箱，**只能拿 1 件**。箱内固定 **4 枪 + 4 被动/主动**。
- 保证 ≥1 S 和 ≥1 A；其余约 **12% S / 41% A / 23% B / 12% C / 12% D**。
- **不受 Magnificence 影响**（所以 Clone 常出现）。
- **移除**：商店物品、基座物品、Lost Adventurer 和 Gunsling King 奖励、所有非彩虹箱内容、生成的宝箱、多数有益神龛、镜房杂物。
- **保留的例外**：Master Round；任务物品（Busted Television、Obsidian Shell Casing、Bullet That Can Kill The Past、Gnawed Key）；Junk/Lies/Gold Junk/Ser Junkan；Rat 拳击掉落；Munchers 和 Witches；**天然发现的彩虹箱（8 件全可拿）**；捷径枪选择；Spice；Knight's Gun 挖掘；Demon Face 水奖励；清房生成的 Glass Guon Stone；玻璃神龛和 Y.V. 神龛仍有效。
- **不可掉落清单**（20 项）：Gungeon Blueprint、Seven-Leaf Clover、Shelleton Key、Chest Teleporter、Old Knight's Flask、Mimic Tooth Necklace、Gun Soul、Briefcase of Cash、Ballistic Boots、Ring of the Resourceful Rat、Ring of Chest Friendship、Lament Configurum、Book of Chest Anatomy、Medkit、Chaff Grenade、Cluster Mine、Smoke Bomb、Iron Coin、Escape Rope、Ser Junkan。（**天然**彩虹箱和 Rat 阶段 3 仍可出现）
- **合作**：Bowler 坐在复活箱上但仍能复活；**双抢 glitch**（v2.1.8 已修）；**若玩家在开彩虹箱前死亡，它会先变成复活箱**。Glitch 宝箱仍有效但 Bowler 会拿走全部 8 件奖励。**Rat 偷走剩余物品算作拿走一件，其余 7 件消失**。

#### 5.14.3 Blessed Run

6 HC。枪在**造成 200 伤害 / 5 击杀 / 打空弹药 / 战斗中 20 秒**后换成随机枪。**拾取任何新枪会重掷**。起始枪也受影响；**只能持一把枪**（无库存）。主动/被动不受影响。**Boss 不掉 HC**。**商店不卖枪**（替换为 🚫 牌子）。**捷径封锁**。Munchers/Evil Munchers **不能喂枪**。成就/解锁仍可获取。快速重开会移除祝福（若付不起）。**带着祝福进 Halls of Knowledge 会无枪**。Dueling Laser 自动换弹约 7 秒而非充能。

#### 5.14.4 Challenge Mode（完整修饰符表）

6 HC（失败 30 次后降到 1 HC，同时解锁 Chaos Bullets）。每战斗房 1–3 个随机修饰符，随深度增加；Hollow/Forge 的 Boss 有**唯一常驻**修饰符。Double Challenge = **每房两倍修饰符**，无解锁；Challenge 胜后再花 6 HC。

| 修饰符 | Boss 可用 | 效果 | 互斥 |
|---|---|---|---|
| Adrenaline Rush | 是 | 每翻滚 +2.5% 游戏速度（上限 150%；Boss 房每滚 +1% 上限 130%）；清房重置 | |
| Blobulin Rancher | 是 | 玩家的弹丸撞墙生成敌对 Blobulin | Ghost of the Shell |
| Cursed Ceramics | 是 | 诅咒罐累积 curse meter → 满则 +1 curse | Zone Control |
| Dark Was The Night | 是 | 房间变暗 + 光锥 | |
| Don't Blink | 否 | 暗房；光锥内敌人被眩晕并**解 Jam**，锥外被 **Jam** | |
| Explosive Pyre | 是 | 敌人死亡爆炸（不含 Boss/Blobulin/Poisbulin/Ammoconda 炮塔） | |
| Final Attack | 否 | 敌人释放死亡弹幕 | |
| Ghost of the Shell | 是 | 50% 击杀变成 Hollowpoint 回归 | Blobulin Rancher |
| Gorgun's Gaze | 是 | 随机位置发出石化波 | |
| Gull's Revenge | 是 | 玩家附近随机火箭弹幕（**能伤敌人**） | |
| **Gun Queue** | 是 | 无法手动换枪；打空/换弹/约 30 秒自动换；**禁用双持协同** | |
| Hammer Time | 是 | 常驻 Dead Blow | |
| High Stress | 是 | 受伤后锁定半颗心 5 秒（**Robot 装甲短暂消失**） | |
| Last Bullet Standing | 否 | 一只敌人无敌直到其它全死 | Long Live The King |
| Long Live The King | 否 | 一只敌人是"王"，其它无敌直到王死（**可能是 Wall Mimic → 无法清房**） | Last Bullet Standing |
| Poison Pursuit | 是 | 毒痕跟着玩家 | |
| Pot Shots | 是 | 破坏物被摧毁时射出一发子弹 | |
| Rat's Revenge | 是 | 随机周期火焰陷阱 | |
| Shockwave | 是 | 周期电弹环（需 ≥150 格地面） | |
| Thermal Clips | 是 | 打空弹匣换弹时脚下留火（无被动换弹） | |
| **Unfriendly Fire** | 是 | 撞墙的玩家子弹变敌对；**合作下玩家在弹跳前就能互相打到** | |
| Zone Control | 否 | 必须站在木箱区域才能开火 | Cursed Ceramics |

**Boss 唯一修饰符**：Something Wicked（High Priest — 蜡烛留下持久火）、Extremely Bad Chess（Kill Pillars — 棋盘毒）、Night's Watch（Wallmonger — 2 个无敌狙击手）、Dragun Rage（High Dragun — 更快子弹、弹跳火流、更多弹跳、2 火箭、9 个追踪骷髅、更小安全区；**总是与 High Stress 配对**）。

**合作特定**：`Gun Queue` bug——玩家死亡**失去所有手持枪**，复活只剩起始枪（所以要把枪送人）。**Lich：每阶段 3 个随机修饰符**；Double Challenge 下阶段 1–2 各 5 个但阶段 3 只有 3 个。由 Lament Configurum / Drill / Challenge Shrine / Gun Fairy 生成的敌人**会重新触发修饰符**（每次 Drill 波都重掷）。**电梯房被木板封死 → Challenge 期间无捷径**。

#### 5.14.5 Boss Rush

由**Forge 捷径**解锁。3 HC（首次免费）。每层 = 入口 + Boss 房 + 出口。**无 DPS 上限**。Boss 奖励同主游戏含 Master Round（**每层最多一个**）。**无 HC 掉落**。完成解锁 Bracket Key。层序：Keep（Gatling Gull / Trigger Twins / Bullet King）、Proper（Beholster / Ammoconda / Gorgun）、Mine（Cannonbalrog / Treadnaught / Mine Flayer / Door Lord）、Hollow（Wallmonger / High Priest / Kill Pillars）、Forge（High Dragun；若 Weird Egg 孵化则 Advanced Dragun）。**Bug**：中途离开再进会**再收 3 HC**，即使首次免费。

#### 5.14.6 其他

- **Speedrun 模式**：使用传送器、菜单、Ammonomicon、或**作为邪教徒做任何事**都会让计时无效。
- **The Past**：Curse 携带过去；**Turbo 无效果**。

### 5.15 存档与持久化

**保存时机**：**Cryo/Save Button** 出现在每层出口旁（以及通往 Oubliette/Abbey/Bullet Hell 的秘密出口）。**取用会保存本局并返回标题**，出现 **Continue**；继续时在**下一层**以冻结过场恢复。**所有物品、枪、拾取物都会保存**。**Rat Lair 活板门和 R&G 格栅处没有**；Bullet Hell 裂缝在 Paradox 时没有。

**元存档数据**（局外）：解锁标志、HC、Frifle 狩猎进度、Cell 救援、捷径材料、神龛计数器、成就、Ammonomicon 条目、Rat Key / Gnawed Key 状态、Bello 凳子任务、NPC 在 Breach 的位置、Sorceress/Daisuke/Tonic/Bowler 开关。

**局内状态在非保存退出时丢失**：Curse、Coolness、Magnificence 重置或重算。

**已知存档 bug**：层间保存/退出重置 magnificence；Gunslinger 载入会重算；快速重开给 1 点；Paradox 起始物品丢/捡给 1 点；Boss Rush 重进重复收费。

**4P 存档需要而原版没有的**：
- **每玩家的 Curse / Coolness / 属性块**（wiki.gg 说 Curse 按角色）
- **队伍级或每玩家的钱模型**（原生无规范，只有钥匙明确共享）
- **3 个同时幽灵的复活模型**（原生假定恰好 1 名死者）
- **4 向推门规则**
- **P3/P4 角色分配**（原生强制 P2=邪教徒）
- **哪些 NPC 门禁要放开的决定**

### 5.16 成就 / 解锁中需要 N 人定义的

| 成就 | 问题 |
|---|---|
| **Great Hall**（"populate the Breach" — 让所有可能的 NPC 回归） | 4P 下是每人还是全队？ |
| **Lead God**（一局 5 个 Master Round） | 4P 下需要 4× 还是共享池？ |
| **Sledge-Dog**（Turbo）/ **Challenger**（Challenge）/ **Gun Game**（Blessed） | 模式开关是队伍级但由 P1 触发 |
| **Biggest Wallet**（持有 300 coin） | 取决于钱是否共享 |
| **Sidekick Story / Getting The Band Back Together** | 邪教徒专属解锁 → 需要 P3/P4 等价物 |
| **Exorcist**（杀一个 jammed boss）/ **Jammed**（10 curse） | 取决于 Curse 是否按玩家 |
| **Beast Master** | 无合作变体定义 |

**解锁**：`Number 2`（邪教徒起手，合作专属）、`Sunlight Javelin`（"到达邪教徒 Past，或**与同伴一起**击败 High Dragun"）、邪教徒替换服装 + Dart Gun 皮肤、所有 HC 商店解锁（Ox/Cadence 682 HC、Doug 852 HC + 全买解锁 Gilded Bullets、Goopton 146 HC、Trorc 124 HC）。

---

# 6. 待确认与已裁定清单

> **2026-09-19 更新**：原 11 项开放问题中 **9 项已裁定**（`D28`–`D35`），**1 项已查清并给出实现方案**（事实 4），**1 项作废**（Vorpal/Mimic 求和公式不再需要核实）。

## 6.1 已裁定（本轮，`D28`–`D37`）

| 事项 | 裁定 | 编号 |
|---|---|---|
| 每人独立随机装备/品质 | ✅ **采纳**（正式拍板，此前停在"当前建议"） | `D28` |
| 邪教徒 NPC 门禁 | ✅ **取消，全员开放**；Old Man 恢复给物品；`Number 2` 改为"全员存活时失效" | `D29` |
| Cultist's Past | ✅ **4 人 FFA**，最后存活者获胜、全员解锁；其他 Past 全员进入 | `D30` |
| Rat 拳击（Punch-Out） | ✅ **host 单独对战，奖励全队共享**；本地判定 + 主机宽容窗口 | `D31` |
| 霸权币共享 | ✅ **各机独立** | `D32` |
| 解锁/成就/元进度 | ✅ **各机独立**；捷径在会话内按 host 放行 | `D33` |
| Mimic 判定 | ✅ **取四人均值**，判定结果四人一致（主机权威） | `D34` |
| 速通计时器 | ✅ **不需要**，不做 4P 同步 | `D35` |
| Turbo 的 `EnemyProjectileSpeedMultiplier` | ✅ **只由 host 挂一份**（查清：原版是两人 stat 乘积，四份会变 ×2.86） | 事实 4 / `D17` |
| `COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER` | ✅ **不保持**，4P 回到 ×1.0（原版 0.9 是分屏补偿，不适用） | `D36` |
| 商店本地扣款的双账问题 | ✅ **查清：不成立**——收入账本是增量式（`Delta`），商店扣原生钱包，恢复日志已存该字段。**商店保持本地扣款**，只需补一处持久化时机 + 加恢复断言 | `D37` |

## 6.2 仍需你确认（**仅剩验证项**）

> 原两项高/中优先问题已全部裁定：商店双账问题 ✅ 查清并给出结论（见 `D37`）；`COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER` ✅ 裁定不保持（`D36`）。

**🟢 低优先（验证项，不阻塞实现）**

1. **`R-18` 秘密房是否随种子一致** —— 需确认秘密房是"生成期决定"（随种子自动一致）还是"运行时掷点"（必须同步）。**验证任务**，不是裁定。
2. **商店消费的持久化时机**（`D37` 的落地细节）—— 确认 `RecoveryJournal` 是否覆盖"纯本地扣款"的写盘。若只在网络收入提交时落盘，需补一次主动持久化。**验证方法**：购买 → 断线 → 重连，断言行余额 = 购买后余额。
3. **大师弹在 4P 下是否每人都拿到** —— `D23` 裁定"各自持有各自结算"、`D5` 每人一份，需验证原生 `RewardManager` 分支是否真的给四人各一份。
4. **HC 拾取物是否已走个人份额** —— 若 HC 是 kind 4 consumable 则应已覆盖，需确认。
5. **矿车是否落地实现** —— `D27` 给了目标语义，但现 mod 注明"矿车分支不做"。**落地与否需你决定**。

## 6.3 已作废

- ~~原版 Vorpal 暴击 / Mimic 求和的真实代码位置~~ —— ✅ `D18`/`D19`/`D34` 不再需要核实原版求和公式
- ~~4P 下角色槽位如何分配~~ —— ✅ 由 `D29`/`D30` 的"取消邪教徒专属语义"覆盖，不再需要单独裁定"谁是玩家1"

## 6.4 wiki 深挖提出的行动建议（状态已更新）

#### 立即（零成本或低成本、高价值）

1. ~~**`R-5` 改为对齐官方手游版方案**~~ —— 🔴 **已撤销**：`R-5` 已裁定**维持现状**（`D22`）。
2. **核实 §5.8 的 8 条 wiki↔代码不一致** —— 其中两条**已查清**：
   - ✅ **`EnemyProjectileSpeedMultiplier` 是否叠加** —— **已查清且是本文件最重要的技术发现之一**（事实 4）：它是 `PrimaryPlayer × SecondaryPlayer` 的**乘积**，全局生效；4P 下四人各挂 → ×2.86。**实现方案：只由 host 挂一份**。
   - ✅ **钱是否共享** —— **已查清**：商店扣的是原生 `carriedConsumables.Currency`，收入账本走增量提交，两者**同一个钱包**，不冲突。见 `D37`。
3. ~~**把发现 1/2/3/4 并入 §3 的对应裁定条目**~~ —— ✅ 已完成（`R-5`/`R-10`/`R-12` 已并入）

#### 需要设计（中成本）

4. **`Chancellor` 跨层跨局持久状态**（§0 发现 2）——局级标志 + 5 秒自动触发
5. **`Kill Pillars` 同时击杀分支**（§0 发现 3）——同时性判定窗口 + 奖励/复活例外
6. **`Punch-Out` 改为本地判定 + 主机宽容校验**（§0 发现 4）
7. **敌人连锁生成**（§2.1）——支持任意时刻创建同步实体
8. **`Ashen Kin` 2–6 秒随机计时器**（§2.2）——主机掷点广播
9. **复活箱的"原类型"记忆**（§6.3）——主机保存 + 精确还原
10. **冻结破碎跳过死亡效果**（§5.3）——四端一致

#### 需要验证（不是设计）

11. `Chancellor`、`RoomHandler` 等在部分导出的 `decompiled/` 中零命中，**需完整反编译或运行时验证**
12. **秘密房是生成期还是运行时决定**（`R-18`）
13. **大师弹在 4P 下是否每人一个**（`R-4`）
14. **HC 拾取物是否已走个人份额**（`R-16`）

#### 建议新增到清单的条目

- **`X-8`**：`decompiled/` 是部分导出，所有"零命中"结论需加限定
- **`X-9`**：`Synergy Factor`（每局隐藏掉落倍率）——之前完全没提
- **`X-10`**：`Gun Class` 掉落权重（持有某 class 让再出该 class 概率减半）
- **`X-11`**：敌人**伤害上限 300**（独立于 Boss DPS 上限的另一个系统）
- **`X-12`**：难度限制器（未击败 Dragun 且到 Forge <5 次 → 每敌人有 `10% − 2%×次数` 概率被移除）——**每存档进度**，4P 下需选权威
- **`X-13`**：`Gripmaster` 的房间级回滚（传送玩家到已清房间并**重生所有敌人**）
- **`X-14`**：`Tarnisher` 的**永久降低弹匣大小**（主机权威的库存变更）

---

# 7. 附：Co-op 专属事实速查表

写代码时随时对照。**原版全部按 2 人写死，4P 必须逐条裁定。**

- Curse 在合作中**每角色独立追踪**
- 弹药概率合作 **×1.5**；额外拾取概率合作 **30%**（单人 20%）
- 死亡玩家**不能**激活 Blank 神龛
- Vorpal Gun 暴击率 = **两人 Coolness 之和**
- Mimic 生成概率 = **两人 Curse 相加**
- Boss DPS 上限合作 **+70%**
- Spread Ammo 也给别人 **+20%** 弹药
- 门需要**两人同时**贴门才能开
- 被动只惠及拾取者；**协同可共享**；Gunslinger 在场时 Lich's Eye Bullets 对两人同时生效
- NPC 拒绝邪教徒，需玩家 1 才能使用服务；Old Man 在合作中拒绝给物品
- Tailor 拒绝邪教徒满足 Forge 的心容器要求
- 矿车两人共乘，**只有一人能驾驶**
- Turbo 模式只作用于玩家 1，玩家 1 死了才轮到玩家 2
- Gun Queue 修饰符：合作中死亡**失去所有手持枪**
- Unfriendly Fire：合作中玩家可互相击中，弹跳前即可
- Bowler 会坐在复活箱上，但打开仍能复活
- Rainbow 模式存在两人同时抢两件物品的 glitch
- 死亡掉落所有非起始物品与枪（主动道具也总是掉落）
- 幽灵可用**无限次**微型空响弹（有短冷却），蓝色=可用、灰色=冷却中；**不能**收集物品、开箱、买东西、拾取
- 有玩家死亡时，当前层**所有剩余宝箱变成复活箱**（黄色骷髅），复活后复原；**无需钥匙**；打碎=打开
- Halls of Knowledge **不能**进入合作模式
- 只有玩家 1 能启动速通计时器
- 玩家 2 永远是 The Cultist；游戏从未编码 >2 人支持
