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

## 九、静态核验（四条，逐条给证据）

独立核验代理未回传结论，本节由编排方自己逐条核对，**不是**独立第三方核验。

1. **`packet[5]` 在 0x70 上确实无人使用**：
   `src/EtgMultiplayerMod.cs:6637` 的 `MsgBossState` 形状校验只读
   `data.Length` / `data[6]` / `data[7]`，**不读 `data[5]`**；
   `EnvelopeCodec.Write`（`src/EtgMultiplayerProtocol.cs:990-1007`）把 inner 逐字节复制到
   `packet[EnvelopeSize..]`，不碰 `inner[5]`。`data[5] == 0` 的检查在
   `MsgReject`（`:6593`）与 `MsgRoster`（`:6599`）上，是各自消息类型，不共享。
2. **不会把镜头永久卡在手动**：终窗收据 `native91lease13` cycle-1 B 的最后一行
   `camera.rows` 是 `manualControl=False`（frame 3006），645 行里 345 行为真 ——
   租约退出后确实还回去了。该窗口 `BOSS-CAMERA-LEASE release` 出现两次。
3. **`want` 为真时 `frame == null` 的提前返回不会把租约冻住**：
   该 `return` 只在 `want` 为真时可达，而 `want` 为真意味着「应当继续持有」；
   释放分支在下一个 `if (!bossCameraLeaseApplied) return;` 之后，只有 `want` 为假才到达。
   `native91lease11` 的 445 帧冻结正是**修复前**这条提前返回还会掉进释放分支造成的。
4. **`OverridePosition` 不存在 1/32 偏移双加**：
   `decompiled/CameraController.cs:209-215` 的 `PLATFORM_CAMERA_OFFSET` 在 D3D11 下是
   `Vector3.zero`；且与同一文件里已经验证过的入场路径
   （`src/EtgMultiplayerBosses.cs:832`，`running.camera.ToVector3ZUp(-10f)`）写法完全相同。

## 十、边界（补）

- 上述第 1–4 条是本轮**编排方自核**；按规则「静态核验不当测试通过」，
  它们支撑的是「改动没有踩到既有通道」这一类结构性判断，
  产品行为本身仍以两个真实窗口的读数为准。

## 十一、独立核验发现的一处真缺陷（2026-11-05，已修 `9af68f93`）

`lease-verifier` 与 `final-verifier` 各自独立指出，并由我读码确认：

**释放路径会抢走入场的锁。** `want` 里的 `!clientBossIntro` 只表达
「我该不该持有」，不是「这把锁现在归谁」。`BeginClientBossIntro` 自己会
`SetManualControl(true)`，而它写的机位 `running.camera.ToVector3ZUp(-10f)`
与租约 `want` 分支写的是**同一个表达式、同一份主机读数**。于是入场拿到锁的下一帧，
`want` 因 `!clientBossIntro` 变假走到释放分支，位置判据恰好相等 ⇒ 旧代码把入场
刚拿到的锁还了回去；`BeginClientBossIntro` 开头的 `if (clientBossIntro) return;`
让它无法重取 —— 整段入场演出镜头都在跟玩家。

修法：释放前加 `if (clientBossIntro) return;`，锁交回 `EndClientBossIntro`。
位置判据保留（与 `EtgMultiplayerBossDeathView.ClearBossDeathView` 同形）。

## 十二、尚未证实的一条（B-ii）：`savedManual` 残留

`BeginBossDeathView` 存 `bossDeathSavedManual = camera.ManualControl`。若租约此时
正持有，存下的就是 `true`；死亡演出结束时 `SetManualControl(true)` 会把 manual
留在没人接手的镜头上。

- **对 #91 的 Wallmonger 不可达**（`final-verifier`）：`BeginBossDeathView` 只能经
  `TryRetainStreamedBossTerminal` → `HasStreamedBossDeath` 到达，要求
  `DragunCracktonMap` + `DraGunDeathController`/`AdvancedDraGunDeathController`，
  Wallmonger 两个都没有。**这是 Dragun 家族的问题。**
- **可达性未证**：需要 `savedManual == 1` 的实测。为此在
  `src/EtgMultiplayerBossDeathView.cs` 的 acquire/release 各加一行诊断
  （`d3c4e743`、`d1efeeab`）。release 那行**拆在守卫之外**，否则「没打印」
  无法区分「没走这条路径」与「位置被抢写」。

读法（`lease-verifier` 的三分法）：
- `owned=1 restored=1 manual=1` → 把 `true` 还了回去，锁可能真散着
- `owned=1 restored=0 manual=1` → 还原成 `false` 后又被别人锁上，正常
- `owned=0` → 守卫没进，`savedManual` 被丢弃；本行证明不了锁的归属

**两条调用方的 `restored=1 manual=1` 都是散锁**：`ClearBossState`（teardown，
最易读）与 `TickBossDeathView` 自己的早退（换房 / `IsBossIntro` / 视图超时）。
不要把前者好读反推成后者无害。

## 十三、边界（补充）

- 代码核对：`TickBossSync` 在前、`TickBossDeathView` 在后
  （`src/EtgMultiplayerMod.cs` 的 tick 链），死亡演出后写。
- `errors=0` 是编排方的编译预检，不是独立编译或测试结论。
- 上述诊断**尚无原生读数**：`savedManual`/`owned`/`manual` 的实际值未知。
  要闭合 B-ii 必须跑一个 Dragun 家族窗口。

## 十四、Dragun 窗口实测（`dragun92-dv-20261105b`）：B-ii 在这个夹具下不可达

跑了 `tests/test_boss_presentation_dragun_native.ps1`（注意它**没有 `-LaunchGame`**，
内部自己传），两个真实 `Etg.exe`，`Repeats=1`：

```
status=FAIL_NATIVE cases=4 problems=0
  intro:     A=PASS B=FAIL_NATIVE   (FAIL B particleMax>0)
  combat:    A=PASS B=PASS
  near-death:A=PASS B=PASS
  death:     A=PASS B=PASS
```

**death 两端都 PASS**，说明客机确实应用了 0xAF 死亡视图
（`DRAGUN-CHECK True clientDeath: the client applied the 0xAF boss death view (seen=1)`）。

但新增的两行诊断**两端都没有输出**。原因是夹具自己声明的边界：

```
UNCOVERED(fixture:dragun-death-bridge-not-simulated)
  the fixture stages one native DraGunRoomPlaceable (component only: no MovingPlatform child,
  no prefab clone, no visual fields) ... so bridge extension, the kind=7 replay and the
  retirement stream stay declared and are never asserted
```

链条：`BeginBossDeathView` 只由 `TryRetainStreamedBossTerminal`
（`src/EtgMultiplayerBossChildren.cs:97`）调用，要求
`(flags & DeathFlagsStreamedBoss) != 0`，而这个 flag 只在
`src/EtgMultiplayerWorld.cs:920` 由 `bossChildrenRetirements` 建立后置位。
夹具没有 `MovingPlatform` 子节点 ⇒ 退休流从不建立 ⇒ flag 恒不置位 ⇒ 诊断从不打印。

⇒ **B-ii 在现有 Dragun 夹具下不可达**。要判定它，得先让夹具真的模拟死亡桥
（`decompiled/DraGunRoomPlaceable.cs:95-101` 的 `ExtendDeathBridge`），
那是夹具能力扩展，不是补判据。

## 十五、本轮对 #91 的净结论

- 入场锁缺陷（B-i）**已修**，两名独立核验者确认修法成立。
- B-ii **仍未闭合**：判据已埋、可观测，但现有夹具触发不到。
  不再靠读代码推断——**缺的是夹具能力**。
- 该窗口 `intro` 客机 `particleMax>0` 失败，是另一条独立缺口，本轮未查。
