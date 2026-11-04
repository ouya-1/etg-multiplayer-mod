# #91 客机战斗期镜头租约：产品修复与判据（2026-11-05）

关联 [#91](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/91)、
[#332](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/332)。

上一轮把 `product-gap:wallmonger-combat-camera` 定性为产品缺口并明确「本轮未修」。
本轮**修掉了这条缺口**，并补上让它可以被判的判据。

## 一、缺口（上一轮已定性，本轮复核补强）

主机战斗期由原版 `DemonWallController` 锁镜头：`decompiled/DemonWallController.cs:51`
在 `Intro → LockCamera` 那一刻 `SetManualControl(true)`，直到 `OnDestroy`（`:69-72`）才释放；
`decompiled/DemonWallMovementBehavior.cs:54-58` 每帧写 `OverridePosition`。

客机副本**确实挂了** `DemonWallController`（收据 `replica.controllerSeen=true`），但状态恒为
`controllerState=0`（`Intro`）、`cameraLocked=false` —— 副本刚体不参与碰撞，
`DemonWallController.cs:45` 的 `CollideWithOthers` 永不成立，所以原生那条路走不到 `LockCamera`。

而 `CameraController` 只在 `m_manualControl` 为真时读 `OverridePosition`
（`decompiled/CameraController.cs:497` 的 `if (!m_manualControl)` 分支完全不读它）。

⇒ 客机在战斗期没有任何路径让镜头跟随主机。

## 二、修复（产品 1 个文件、新增 112 行）

`src/EtgMultiplayerBosses.cs`：

1. **信号的载体**：`frame.flags` 的 bit0..6 已占满，且接收端有
   `(flags & ~127) != 0` 的整包拒收 ⇒ 不扩 flags，改用 0x70 包内**空着的 `+5`**
   （`BossPacketFlagHostManualCamera = 1`）。旧端不读这一位，位为 0 与旧包等价。
2. **主机侧**：`BroadcastBossState()` 里仅当
   `!GameManager.Instance.IsPaused && MainCameraController.ManualControl` 才置位。
   排除暂停是必需的：`decompiled/GameManager.cs:2269` 在暂停时也会抢锁，
   而那是**主机本端**的 UI 状态，不该去锁客机的镜头。
3. **客机侧** `TickBossCameraLease(GameManager)`：镜像原生 `ModifyCamera`
   （`decompiled/DemonWallController.cs:224-236`）的取锁/释放，机位逐帧取
   `frame.camera`（主机 `MainCameraController.transform.position`）。
4. **释放**只在「值仍是自己写的那一份」时执行，与产品里已有的
   `EtgMultiplayerBossDeathView.ClearBossDeathView` 对同一把锁的做法同形；
   `TickBossDeathView` 排在本函数之后，会接管同一把锁。

## 三、三处**我写错**、由读数纠正的地方（都不是产品缺陷）

1. **首版判据是同义反复**：夹具读 `OverridePosition.y` 与 `frame.camera.y` 比，
   而产品写进去的就是这个值 ⇒ 残差恒 0.0。**什么都没证明。** 改读屏幕相机
   `MainCameraController.Camera.transform.position.y`。
2. **`frame == null` 时提前返回导致租约被提前释放**：实测第一次取锁只持了 6–7 帧，
   然后卡 445 帧不重取、镜头冻在旧机位（`native91lease11`）。原因是 `want` 为真的路径里
   帧没匹配上就直接 `return`，而**释放分支在同一帧后续仍会跑到**。
   修法：`want` 为真但找不到同房帧时保持现状、不释放。
3. **追平段被当成失败**：取锁瞬间屏幕必然还停在上一个机位（实测 38.215 对 48.062，
   差 9.847），原生 `CameraController` 要用 `OverrideRecoverySpeed`（20 单位/秒）搬过来。
   要求逐帧相等会把这段正常搬移报成失败。改为两段判据：
   **追平段**只判「残差在收敛」（30 采样内必须进容差，否则记坏行），
   **跟随段**（进容差之后）才要求逐帧在界内。

另外记一条**不是缺陷**的现象：入场会短暂接管同一把锁（`BeginClientBossIntro`），
租约在那之前最后一帧可能正处在主机机位跳变的追平中（`native91lease12` 的 f1508，
屏幕 47.125 对 48.308）。日志时间线完全吻合：
`BOSS-CLIENT-INTRO-BEGIN t=23.207` → `BOSS-CAMERA-LEASE release frames=6` →
`BOSS-CLIENT-INTRO-END t=30.605`。租约让位给入场是**正确**行为。

## 四、判据的界是推出来的，不是拟合读数

跟随段的容差 = **墙速 × 主机广播周期 + 既有容差**：

```
BossPresentationWallmongerSpeed (= 原生 DemonWallMovementBehavior.speed) 4 单位/秒
× 主机 10Hz 广播周期 (bossSendTimer = 0.1f) 0.1s = 0.4 单位
+ BossPresentationWallmongerCameraTolerance 0.1 = 0.5
```

客机逐帧采样、主机 10Hz 发包 ⇒ 任意时刻屏幕最多落后一个周期。这一界与「是否跟随」无关：
不跟随的客机会停在 33–38 一带（修复前实测差 13.8），数量级远超 0.5。

追平段的 30 采样 ≈ 0.5s，同样由 `OverrideRecoverySpeed` 20 单位/秒推得
（一次主机跳变最多约 7 单位 ⇒ ≤0.35s）。

## 五、读数（`native91lease13-20261105`，两个真实 `EtG.exe`）

`analyze_wallmonger.py` → `PASS_OFFLINE 118/0/0`，两个周期、四份收据、零 incomplete。

```
cycle-1  lease=688  hostFlag=1194  followRows=688  bad=0  max=0.389  tol=0.5  responded=True
cycle-2  lease=685  hostFlag=1134  followRows=688  bad=0  max=0.356  tol=0.5  responded=True  reapproach=1
```

两个周期的 `retire:replay-rows` 仍记 `unobserved`（重放行撞 512 行上限），
与镜头无关，未因本轮改动而变化。

## 六、判据自检 25 → 29 项

新增负控：`client-combat-camera-host-flag-missing`、`client-combat-camera-lease-missing`、
`client-camera-locked-but-wrong-position`、`client-camera-tolerance-missing`（INVALID）、
`client-camera-approach-flat`、`client-camera-never-converged`；
正控 `client-camera-within-derived-bound`（残差 0.342 **必须能过**，否则「有界」等于恒红）。

## 七、仍未闭合

- `UNCOVERED(arena-clamp-wall-formula)` 两周期仍在：arena 是 40×30 的 ENTRANCE 房，
  墙只走 6–8 单位就被夹，公式预期 25–33。**房型限制，不是产品**。
- `UNCOVERED(product-gap:client-boss-intro-animation)` 仍在（Gull 之外没有客机入场动画）。
- 本轮的判据只覆盖「持有期内跟随」；释放之后的恢复插值（`m_isRecoveringFromManualControl`）
  是原生行为，未单独判。

## 八、边界

- 产品改动只有 `src/EtgMultiplayerBosses.cs` 一个文件；`frame.flags`、既有 wire 布局、
  `ProtocolRevision` 均未改。
- 结论来自两个真实 `EtG.exe` 的两个独立周期，不是离线替身。
- 静态核验另记，见票面。
