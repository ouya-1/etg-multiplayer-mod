# Pilot w15：三窗 `shouldFire=0` 的真因是观察/击杀预算，不是扳机链路（2026-11-08）

## 结论先行

w12–w14 三窗反复出现 `forceFire=1 forceFireDown=1 shouldFire=0 ammo=80`，
此前把嫌疑指向 `SuppressThisClick`。本轮用源码读数把这条假设**逐项排除**，
并定位到真正的成因：**窗口预算配错**，不是产品缺陷，也不是扳机链路。

## 三项排除（都有静态或读数依据）

### 1. `ConsumeCombatPulse` 从未挂钩 —— 旧「每帧清零」前提不成立

`tests/RealPlayCombat.cs:163`：`InstallCombatProbe()` 第一行是
`if (!NativeCombatMode) return;`，而 pilot Past 夹具走的是 boss-presentation 路径，
`CombatMode` / `FullRunMode` / `FloorProgressionMode` 全为假。

所以 `ConsumeCombatPulse`（`:217-222`，把 `forceFireDown` / `forceFireUp` 清零）
**一次都没执行过**。w13 记录里「`forceFireDown` 只在起振那一帧为真、
之后被 postfix 清掉」这个推理链从根上不成立：`forceFireDown` 自始至终不会被清。

这也解释了 w14 读到 `forceFireDown=1`——那是必然值，不是「恰好赶上那一帧」。

### 2. `SuppressThisClick` 不可能是元凶

唯二的设置点是 `ConversationBarController.cs:118/127`，条件都是
`Input.GetMouseButtonDown(0)`（真实鼠标左键点中对话选项）。本夹具不点鼠标。
`PlayerSpaceshipController.cs:305` 那份属于飞船控制器，见下一条。

即便被置真，清除条件 `if (!GetButton(Shoot)) SuppressThisClick = false;`
（`PlayerController.cs:8453`）在无真实按键的夹具里第一帧就会成立。

**w15 实测 `suppressClick=0`**，直接读数确认。

### 3. 玩家不是 `PlayerSpaceshipController`

`PlayerSpaceshipController`（`:5` 继承 `PlayerController`，`:24` `IsFlying => true`）
override 了 `HandlePlayerInput()`（`:248-338`），其射击分支（`:315`）**只读真实按键**，
没有 `forceFire` / `forceFireDown`。本轮一度怀疑这就是根因。

但 w12/w13/w14/w15 四窗的 `gun combat` 行都是
`gun=狙击步枪 ammo=80`——飞船走 `bulletBank.CreateProjectileFromBank`
（`PlayerSpaceshipController.cs:107-116`），没有 `Gun` 也没有 `ammo`。
读数直接否掉了这条推断，**该假设作废**。

## 真正的成因：两处预算都按「普通体」配

| 预算 | 值 | 位置 | 后果 |
|---|---|---|---|
| `observationSeconds` | **180** | `fixture.json:16` | observer 协程 40.7s 起跑，**220.7s 就 `INCOMPLETE` 退出** |
| `BossFixtureKillBudget` | **180** | `RealPlayBossPresentationFixture.cs:243` | 击杀预算 215.8s 起算，**395.8s 超时** |

而战斗直到窗口第 **215.81s** 才真正开始
（`combat begin vulnerable=1 bossIntro=0`，前面被 boss 入场与 `"past"` 输入锁拖住）。

于是 observer 只剩 **约 5 秒** 就退出，`PILOT-PROBE` 最后一行
（218.07，`forceFire=1 shouldFire=0 gunShots=258`）正是战斗刚起振那一帧，
之后**再无任何读数**；observer 退出后无人收死亡演出，最终报 `UNOBSERVED(stage-timeout:kill)`。

对照：`robot` 夹具的 `observationSeconds` 是 **600**，也是唯一采到完整死亡演出
（`deathFrames=194 credits=1`、四行全 1）的 Past 窗口。两夹具的唯一预算差异就在这里。

## 本轮改动

1. `tests/fixtures/boss-presentation-pilot-past-room/fixture.json`：
   `observationSeconds` 180 → **600**
2. `tests/fixtures/boss-presentation-pilot-past-room/RealPlayBossPresentationPilotPast.cs`：
   identity 新增 `killBudgetSeconds = 600f`（BossFinalRogue 满血 5200）

编译预检 `COMPILE_ONLY_DIAGNOSTICS=errors=0`（warnings=170，全为既有未用字段）。

## 边界

- **这是夹具预算修正，不是产品修改，也不构成任何验收。**
- 「战斗要到 215s 才开始」本身是**待解释现象**：`"past"` 覆盖在 w14 里直到 206s
  仍 `heldBy=[past]`，而 `overridden=0`。这条本轮没有查清，留给 w15 读数。
- w15 正在跑（600s 观察 + 600s 击杀预算）。在它出结果前，
  #619 第 3 项不勾，也不据此声称 pilot 死亡演出成立。

## 补记：w15 实测——预算不是原因（本节推翻上文「预算成因」）

w15 用 600/600 跑到了完整战斗段，结果**否定**了上面那个预算解释作为
`shouldFire=0` 的成因（预算确实曾是 observer 提前退出的原因，但不是开不出枪的原因）。

```
214.29  首条 gun combat
387.85  PILOT-PROBE ... shouldFire=0 forceFire=1 forceFireDown=1 forceFireUp=0
        combatHolding=1 gunShots=20474 suppressClick=0 gunLocked=0
        rolling=0 stoneGun=0.00 accepting=1 preventPausing=0 heldBy=[none]
全程      ammo=80 shots=0 hits=0 hp=5200.0
```

战斗持续 **174 秒**、补发脉冲 **20474 次**、`m_CanAttack` 全部前置为真、
`suppressClick=0`（w15 新增读数，直接证否该假设）、输入未被覆盖——
**`m_shouldContinueFiring` 仍恒为 0，一发子弹都没打出去。**

因此 `shouldFire=0` 是**真实且可复现**的，不是窗口太短造成的观测假象。
本轮据此把范围进一步收窄到两种可能：

1. `HandleGunFiringInternal`（`PlayerController.cs:8428`）根本没被调用；
2. 被调用了，但 `targetGun == null`（`:8430` 直接 return）。

两者的分辨办法已加进夹具（w16）：对 `PlayerController.HandleGunFiringInternal`
挂只读计数前缀，同时读出 `player.GetType().Name`。若 `firingCalls` 恒为 0，
说明玩家走的是 override 了 `HandlePlayerInput()` 的子类路径
（`PlayerSpaceshipController.cs:248-338`，其射击分支 `:315` 只读真实按键、
**完全不读 `forceFire` / `forceFireDown`**），那便是**夹具缺陷**而非产品缺陷。

编译预检 `errors=0`。w16 待跑，**#619 第 3 项仍不勾**。
