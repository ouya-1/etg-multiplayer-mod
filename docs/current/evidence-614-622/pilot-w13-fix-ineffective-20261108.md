# Pilot w13：扳机补发脉冲的修复**无效**（2026-11-08）

## 结论

`6fc96cf7` 那个修复（战斗循环在 `!m_shouldContinueFiring` 时补发一次
`CombatTrigger(false)+CombatTrigger(true)`）**没有让枪开火**。

```
w13 (修复后)   ammo=80 全程不变、shouldFire=0、forceFire=1
w12 (修复前)   ammo=80 全程不变、shouldFire=0、forceFire=1
```

两窗读数完全同形。修复不成立。

## 已确认的仍然成立的事实

w12/w13 两窗的六项读数一致，`m_CanAttack` 的每个前置都是绿的：

```
overridden=0 state=AllInput accepting=1 preventPausing=0 bossIntro=0
preventShooting=0 gunLocked=0 rolling=0 stoneGun=0.00
forceFire=1 shouldFire=0 heldBy=[none]
```

所以「打不出去」**不是**输入锁、不是暂停、不是枪锁、不是翻滚、
不是石板枪计时、不是 boss intro。这一点已被两窗重复证实。

## 修复为何没生效（待验证的假设）

`PlayerController.cs:8456` 的 `m_CanAttack && (GetButtonDown(Shoot) || forceFireDown)`
是 `m_shouldContinueFiring` 的唯一置真处。既然 `m_CanAttack` 全绿而
`m_shouldContinueFiring` 仍为 0，那么 `forceFireDown` 在 `Update` 执行时
**一定不是 true**——这是我下一步要直接读的量，已加进夹具（`1d3d1c7d`）：
`forceFireDown` / `forceFireUp` / `combatHolding` / `gunShots` 四项。

可想到的候选解释（**都还没有证据，不写成结论**）：

- 协程（`CombatTrigger` 调用点）与 `PlayerController.Update` 的执行顺序
  使 `forceFireDown` 在被读到之前就被 `ConsumeCombatPulse` 清掉；
- `combatPlayer` 与 `Update` 里的 `__instance` 不是同一个对象；
- `PlayerController.Update` 在 Past 场景里根本没跑（例如组件被禁用）。

## 边界

- 只改夹具。产品源码未因此改动。
- w13 用的是修复后的夹具（`inputs/RealPlayBossPresentationFixture.cs` 里
  有 `BossFixtureShouldContinueFiring` 两处引用，已核）。
- 没有把「跑了一窗」当成任何验收。#619 第 3 项不勾。

## 对票面的影响

**#619 第 3 项不勾。** 本轮新增的是一条**否定**结果：那个修复不成立，
以及一个更窄的待读量（`forceFireDown`）。
