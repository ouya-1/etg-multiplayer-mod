# #84 N4「死亡镜头」两端逐帧取证（2026-11-04）

关联 [#84](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/84)
N4 行「血条退休有局部证据；死亡镜头不由此代证」。

## 原生链路

```
HealthHaver.Die
  :881-884  if (IsBoss) EndBossState(triggerKillCam: true);
  :987-989  GameUIRoot.Instance.TriggerBossKillCam(null, specRigidbody);
decompiled/BossKillCam.cs
  :78-80    m_camera = GameManager.Instance.MainCameraController;
            m_camera.StopTrackingPlayer();
            m_camera.SetManualControl(manualControl: true, shouldLerp: false);
```

所以主机侧「死亡时镜头被接管」是**有原生触发点**的，可以作判据。
客机侧没有：副本不走 `HealthHaver.Die`，产品自己重放死亡演出
（`src/EtgMultiplayerBossDeath.cs:274` `ReplayMeduziDeathShowRoutine`），
`TriggerBossKillCam` 在这条路上根本没有调用者。

## 改法

`BossPresentationGorgunSampleDeathCamera()` 逐帧读三样只读状态：

| 读法 | 原生出处 | 含义 |
|---|---|---|
| `camera.ManualControl` | `CameraController.cs:183` | 镜头是否被接管 |
| `camera.IsLerping` | `:239-243` | 是否正在进/出接管 |
| `camera.MinVisiblePoint` / `MaxVisiblePoint` | `:257-259` | 当前可视矩形 |

主机在 `SampleDeath` 里调，客机在 `ObserveReplica` 里调，同一个出口。

判据分两条，**故意不对称**：

- **主机**：`frames>0 && manual && bossVisibleFrames>0`。
  原文有触发点，没被接管就是缺陷。
- **客机**：`frames>0 && bossVisibleFrames>0`，**不要求 manual**。
  原文在客机这条路上没有触发点，把「没接管」判失败等于给产品加一条原版没有的要求。

## 实测

窗口 `native84n4cam8-20261104-053439`（候选 `local/issue4-20261104-023516648-1478f5f1`）：

```
A  frames=400  bossVisibleFrames=133  manual=True   manualFrame=3945  lerped=True
B  frames=202  bossVisibleFrames=78   manual=False  manualFrame=-1    lerped=True
A  deathFrame=3945   actorDestroyedFrame=4084
```

`manualFrame` 与 `deathFrame` **同帧都是 3945** —— 接管就发生在判死那一帧，
与 `EndBossState(triggerKillCam: true)` 的时序吻合，不是别的来源碰巧设了 manual。

两端 `status=PASS`，`analyze_gorgun.py` 复算 `PASS_OFFLINE 40 checks / 0 failed / 0 incomplete`。

## 登记的产品缺口

`A manual=True / B manual=False` 这个不对称本身是事实，已作为
`product-gap:meduzi-death-kill-cam-client` 写进收据的 `productGapCandidates`。
本轮**不替它补实现**：要不要让客机也放 kill cam 是个产品决定（客机镜头被强行接管
是否比「看得见尸体」更好，不是本夹具能回答的）。

## 一次失败的尝试（同一轮内）

Goop 覆盖落点导致石化项 `UNOBSERVED` 时，我试过「绕一圈找最近的干净落点」：

- 石化那半**确实成功了**：`playerTimerFrames` 0 → 40。
- 但同一窗口的 shatter 变成 `pulses=226 burst=False`——
  正是夹具里早就记过的「转角度会把玩家送到房间另一侧，后半段射线打不到尸体」那个失败形态。

已回退，并在代码注释里写明这条弯路。**宁可让石化项如实记 UNOBSERVED，
也不接受 shatter 退化**。

## 边界

- 这一格给的是「镜头在死亡/碎裂阶段的逐帧状态 + 两端可见性」，
  以及主机侧「原生 kill cam 确实接管」。
- 它**不**证明客机应该被接管（那是产品决定，已登记缺口）。
- 判据是「死亡演出期间 boss 在可视矩形内」，不是「镜头构图与原版一致」——
  后者需要像素级比较，不在本夹具能力内。
- 夹具改动，**产品源码一行未动**。
