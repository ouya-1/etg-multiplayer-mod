# #84 N5「血条/出口」：血条退场这一半（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N5 行「血条/出口有通道；退场镜头/UI 周期待验」。

本轮只做了**血条**那一半。「出口」与「退场镜头/UI 周期」没动。

## 原作的血条出口

```csharp
// decompiled/HealthHaver.cs:987-996（Die 内）
if (triggerKillCam)  GameUIRoot.Instance.TriggerBossKillCam(null, base.specRigidbody);
if (HasHealthBar)
{
    GameUIRoot.Instance.bossController.DisableBossHealth();
    GameUIRoot.Instance.bossController2.DisableBossHealth();
    GameUIRoot.Instance.bossControllerSide.DisableBossHealth();
}
```

`DisableBossHealth()` 把所有 `m_barsActive` 置 false（`GameUIBossHealthController.cs:266-275`），
而 `GameUIRoot.BossHealthBarVisible` 就是 `bossController.IsActive || …`（`GameUIRoot.cs:230`）。
所以「血条消失」有独立于 kill cam 的可观测出口。

## 我第一次把判据写错了

第一版写成「**死亡阶段里**还见到血条、之后才退场」。窗口
`native84bar-20261104-100000` 直接判红：

```
A deathFrame=4231   barRetireFrame=-1   fightFrames=606
```

原因不是采样漏了：`DisableBossHealth()` 是在 `HealthHaver.Die` 里**同步**执行的，
而夹具判定「进入 death 阶段」正是从那一帧开始。两者同帧，所以
「死亡阶段中血条仍在」这个状态在真机上不存在。窗口 `native84bar2` 把它坐实了：

```
A deathFrame=4001   barRetireFrame=4001     ← 同一帧
```

用「先见到、后退场」去要求一个同帧事件，是判据错，不是产品错。

## 改后的判据与读数

改成「**战斗期**见过血条，之后它消失」：

```
native84bar2-20261104-104500
A  fightBarSeen=True  retireFrame=4001  fightFrames=601   （deathFrame=4001，同帧）
B  fightBarSeen=True  retireFrame=2706  fightFrames=303
```

两端都成立。注意这**不是**时间敏感配对：这里只判「存在过 → 不再存在」，
没有比较两端的帧距，也没有声称两端的退场时刻应当对齐。

## 这一格为什么仍然不勾

票面那一格是「血条/**出口**」并列，且后面还有「退场镜头/UI 周期待验」。
本轮只验了血条退场，**出口门与退场镜头/UI 周期都没验**，所以整格不勾。

## 窗口状态

`native84bar2-20261104-104500`：两端血条判据均通过，但 `analyze_gorgun.py`
判 `INVALID`，唯一原因是**已知夹具 flake**——Goop 覆盖落点导致石化项
`UNOBSERVED`（`landingCleared=False`、`damageSource=#GOOP`）。
这条与血条无关，也**没有**被当成通过；该窗口只用来读血条两个字段。
