# Pilot w12：六项读数定位「扳机按了但枪不响应」（2026-11-08）

## 一句话结论

pilot w11 里 `ammo=80` 全程不变、一枪未开的原因，本轮用六项读数**定死了**：

```
PILOT-PROBE ... forceFire=1 shouldFire=0 accepting=1
            preventShooting=0 gunLocked=0 stoneGun=0.00 heldBy=[none]
gun combat ... hp=5200.0 ammo=80 input=AllInput
```

`m_CanAttack` 的全部前置（`AcceptingNonMotionInput`、`PreventShooting`、
`IsGunLocked`、`CurrentStoneGunTimer`）都是绿的，扳机 `forceFire=1` 也已经按下，
**但 `m_shouldContinueFiring` 从未置真**（`shouldFire=0`）。

## 原生成因

`decompiled/PlayerController.cs`：

```
:8456  else if (m_CanAttack && (GetButtonDown(Shoot) || forceFireDown))
       {
           targetGun.Attack();
           m_shouldContinueFiring = true;        ← 唯一置真处
       }
:8491  else if ((GetButton(Shoot) || forceFire || KeepChargingDuringRoll) && m_shouldContinueFiring)
                                                    ↑ forceFire 只在这里被消费
```

`forceFireDown` 只在 `combatHolding` false→true 的**那一帧**为真
（`tests/RealPlayCombat.cs:283-285` 的 `if (held == combatHolding) return;`），
而 `ConsumeCombatPulse`（`:217-222`）在 `PlayerController.Update` 的 **postfix**
每帧把它清掉。若那一帧没走到 `:8456`（例如当帧 `m_CanAttack` 仍为假、
或 `HandleGunFiringInternal` 没被调用），`m_shouldContinueFiring` 就永远是假，
此后 `forceFire` 挂多久都不会被消费——**按着扳机却一发不发**。

这解释了为什么同一套 `run-past-generic.ps1` 下 `fs_robot` 能打（`ammo` 80→78）
而 `fs_pilot` 不能：差别只在 `combatHolding` 起振那一帧的时序，不是场景性质。

## 修法

战斗循环里，若 `!m_shouldContinueFiring`，先 `CombatTrigger(false)` 再
`CombatTrigger(true)`，让 `forceFireDown` 重新为真一帧（`6fc96cf7`）。

- 不每帧重发：起振后就不再补，仍由枪自己的冷却限速；
- 不直调 `Gun.Attack`、不改 `PlayerController`、不动产品；
- 判据提到共享文件 `BossFixtureShouldContinueFiring`，pilot 驱动里重复的那份已删。

## 边界

- pilot/robot 两套夹具均 `COMPILE_ONLY_DIAGNOSTICS=errors=0`；
  **修复后尚未跑窗口**，不据此声称 #619 有任何进展。
- w12 窗口本身用的是修复前的 DLL，其战斗段仍然打不出去，不作证据。
- 只停自己 `OWNED` 的 PID。

## 对票面的影响

**#619 第 3 项不勾。** 本轮新增的是「打不出去」的确定性归因与一个夹具修复，
不是「Pilot Past 死亡演出双端成立」。
