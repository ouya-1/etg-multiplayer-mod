# Pilot w14：`forceFireDown` 确实是 1，问题不在扳机（2026-11-08）

## 决定性读数

```
PILOT-PROBE ... shouldFire=0 forceFire=1 forceFireDown=1 forceFireUp=0
            combatHolding=1 gunShots=258
```

对照 w13（修复前）与 w12（更早）：

| 窗 | forceFire | forceFireDown | shouldFire | ammo |
|---|---|---|---|---|
| w12 | 1 | （未读） | 0 | 80 不变 |
| w13 | 1 | （未读） | 0 | 80 不变 |
| w14 | 1 | **1** | **0** | 80 不变 |

**`forceFireDown` 是 1**（`combatHolding=1`、`gunShots=258` 说明补发循环确实跑了 258 次），
`m_CanAttack` 的每个前置也都是绿的，但 `m_shouldContinueFiring` 仍是 0。

## 这排除了什么

- **排除**「扳机没按下去」：`forceFire`/`forceFireDown` 都为 1。
- **排除**「补发循环没跑」：`gunShots=258`。
- **排除**「`m_CanAttack` 为假」：`accepting=1 preventShooting=0 gunLocked=0
  rolling=0 stoneGun=0.00`（w12/w13/w14 三窗一致）。
- **排除**「输入被覆盖」：`overridden=0 heldBy=[none]`。

## 剩下的唯一嫌疑：`SuppressThisClick`

`HandleGunFiringInternal`（`decompiled/PlayerController.cs`）在
`m_CanAttack && flag` 之前还有一个分支：

```
:8439  if (SuppressThisClick)
       {
           while (currentBraveInput.GetButtonDown(Shoot))
           {
               currentBraveInput.ConsumeButtonDown(Shoot);      ← 把按下吃掉
               ...
           }
           if (!currentBraveInput.GetButton(Shoot)) SuppressThisClick = false;
       }
:8455  else if (m_CanAttack && flag) { ... m_shouldContinueFiring = true; }
```

也就是说：**只要 `SuppressThisClick` 为真，无论 `forceFireDown` 是不是 1，
射击分支根本不会被走到**。

该属性的设置点是 `ConversationBarController.cs:118/127`（对话选项 UI 的确认/取消），
而本夹具推进 Past 开场对白用的正是注入的确认键（`BraveInput.MenuInteractPressed`）。
这是目前最合理的解释，但**本轮还没有读到 `SuppressThisClick` 本身的值**，
所以按未验证记，不写成结论。

下一窗（w15）已加该读数（`a773c818`）。

## 边界

- 只改夹具。产品源码未因此改动。
- w14 用的是含补发循环的夹具（`gunShots=258` 是它的计数）。
- #619 第 3 项不勾。

## 对票面的影响

本轮把「pilot 打不出子弹」的排查面从 6 个候选收窄到 1 个：
既不是输入锁、不是暂停、不是枪锁、不是翻滚、不是石板枪、不是扳机没按，
而是 `HandleGunFiringInternal` 更靠前的一个分支。这是排除法上的实质进展，
不是验收。
