# #84 N4「死亡镜头」：读数成立，但 kill cam 归属不成立（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N4 行「血条退休有局部证据；死亡镜头不由此代证」。

**状态：这一格**不勾**。** 下面是完整经过，包括我中途勾错又被自己的读数打回的那一次。

## 原以为可以证明的东西

```
HealthHaver.Die
  :881-884  if (IsBoss) EndBossState(triggerKillCam: true);
  :987-989  GameUIRoot.Instance.TriggerBossKillCam(null, specRigidbody);
decompiled/BossKillCam.cs
  :78-80    m_camera.StopTrackingPlayer();
            m_camera.SetManualControl(manualControl: true, shouldLerp: false);
```

所以「主机在死亡那一刻被 kill cam 接管」看起来是可判的：
`manualFrame == deathFrame` 就说明是死亡那一帧才接管的。

## 实测把它否掉了

窗口 `native84n4cam8` 我据此勾了格。随后为了排除「更早就被接管」这一解释，
加了 `preDeathManual`（死亡阶段之前的每一帧也记 manual），重跑 `native84n4cam9`：

```
A frames=399 manual=True manualFrame=4228 preDeathManual=True lerped=True
A stage: intro(3006) → crawl(3622) → stone(4092..4227) → death(4228)
```

**`preDeathManual=True`** —— 进入死亡阶段之前，镜头早就是手动控制了。
所以 `manualFrame == deathFrame` 只能说明「死亡阶段第一帧采到它时它就是 true」，
**不能**归因到 kill cam。勾选已撤回。

## 产品的死亡视图通道对 Meduzi 不适用

产品里确实有一条 Boss 死亡视图：

```csharp
// src/EtgMultiplayerBossDeathView.cs:138
bossDeathCamera.SetManualControl(true, false);
```

但它只在 `HasStreamedBossDeath` 成立时启动：

```csharp
// src/EtgMultiplayerBossChildren.cs:87-90
private static bool HasStreamedBossDeath(AIActor actor)
{
    if (actor == null || actor.GetComponent<DragunCracktonMap>() == null) return false;
    return actor.GetComponent<DraGunDeathController>() != null
        || actor.GetComponent<AdvancedDraGunDeathController>() != null;
}
```

要求 `DragunCracktonMap` —— 那是高级枪龙的组件，Meduzi 没有。
所以这条通道对两端都不该出现，不能用它解释客机的 `manual=False`。

（我前一版把它登记成 `product-gap:meduzi-death-kill-cam-client`，那是**错标**：
通道按设计就不该对 Meduzi 启动，不是缺口。已从 `productGapCandidates` 移除。）

## 现在能说的

窗口 `native84n4camb` / `native84n4camc`（候选 `local/issue4-20261104-023516648-1478f5f1`）：

```
A  frames=396  bossVisibleFrames=134  manual=True   preDeathManual=True
B  frames=200  bossVisibleFrames=77   manual=False  preDeathManual=False
```

`native84n4camc` 两端 PASS，`analyze_gorgun.py` 复算 `PASS_OFFLINE 40 checks / 0 failed / 0 incomplete`。

**可声称的**：死亡/碎裂演出期间，两端的镜头可视矩形都持续包含这具 boss
（A 134/396 帧、B 77/200 帧），尸体没有跑出画面。
**不可声称的**：
- 主机是不是被 kill cam 接管的（`preDeathManual=True` 使归因不成立）；
- 客机该不该被接管（产品对 Meduzi 本就没有这条通道）；
- 构图是否与原版一致（需要像素级比较）。

## 顺带修的两处

1. 相机采样抽成 `BossPresentationGorgunSampleDeathCamera()`，主机在 `SampleDeath`、
   客机在 `ObserveReplica` 里调，同一个出口。
2. 删掉了一处重复的注释块（同一段 kill cam 说明写了两遍）。

## 这一格为什么仍然不勾

票面写的是「死亡镜头不由此代证」——它要的是「死亡镜头**被验过**」。
本轮只拿到「boss 没跑出画面」，kill cam 本身没被验到，所以不勾。

## 一条走不通的路（记下来别再试）

Goop 覆盖落点导致石化项 `UNOBSERVED` 时，我试过「绕一圈找最近的干净落点」：
石化那半成功了（`playerTimerFrames` 0 → 40），但同一窗口 shatter 变成
`pulses=226 burst=False` —— 夹具里早记过的「转角度会把玩家送到房间另一侧」那个失败形态。
已回退。宁可让石化项如实记 UNOBSERVED，也不接受 shatter 退化。
