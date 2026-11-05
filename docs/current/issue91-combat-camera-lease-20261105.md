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

## 十四、Dragun 窗口实测（`dragun92-dv-20261105b`）：当时的「不可达」结论已作废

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

但新增的两行诊断**两端都没有输出**。当时的归因是夹具没有 `MovingPlatform`，
**这个归因是错的，2026-11-05 复查时推翻**（见下一节）。

## 十四之二、上一次的归因错误，以及真正能分开链条的读数（2026-11-05 复查）

上一轮写下的链条是：

> 夹具没有 `MovingPlatform` ⇒ 退休流从不建立 ⇒ `flag` 恒不置位 ⇒ 诊断从不打印

三处都站不住，逐条纠正：

**(1) `MovingPlatform` 与退休记录的建立无关。** 实测普通 `DraGun` prefab 根对象
（UnityPy 直读 `enemies_base_001`，按 `m_Script` → `MonoScript.m_ClassName` 解析）：
`DraGun` 同时带 `AIActor`/`HealthHaver`/`DraGunController`/`DraGunIntroDoer`/
`DragunCracktonMap`/**`DraGunDeathController`**（`AdvancedDraGun` 同理，换成
`AdvancedDraGunDeathController`）。而 `RetainBossChildrenForDeath`
（`src/EtgMultiplayerBossChildren.cs`）的前提是：
`HasStreamedBossDeath(actor)`（= `DragunCracktonMap` + 本族死亡控制器）、
`GetBossChildren(id, actor).valid`、容量上限，以及**仅对客机副本**的
`retiringVisuals.Begin(token, …)`。**没有一条涉及 `MovingPlatform` 或
`DraGunRoomPlaceable`。**

> 独立核验（2026-11-05）指出两处我写过头、已按代码更正：
> ① 原文写「`valid` **唯一**失败于重复键」——错。实际有四处置 `false`：
> `:293`（同集合名不同对象）、`:318`（重复部件键）、`:332`（超出 `MaxParts`）、
> `:344`（裂纹纹理键为 0 或同名异对象）。四条都由**资源/路径**决定，没有一条
> 取决于房间有没有 `DraGunRoomPlaceable`，所以结论不变，但「唯一」这个词是错的。
> ② 原文把「`Tick` 早退」列为静默路径——错。`TickBossDeathView` 的
> `:108-115` 早退分支会调 `ClearBossDeathView()`，而 release 行在 `:188`
> **无条件打印**。真正静默的只有 `:105`（`bossDeathView == null`）与
> `:117`（没有 0xAF 帧 / 相机缺失）。

**(2) 那两行 `BOSS-DEATH-VIEW` 不在 `BeginBossDeathView` 里。** 它们在
`TickBossDeathView` / `ClearBossDeathView` 内部。所以「没打印」既可能是
「`BeginBossDeathView` 从没调用」，也可能是「调用了、但 0xAF 帧从未到达或
在首帧前就被消费条件挡掉」——这两件事上一轮**没有被分开**。

**(3) 真正能分开它们的读数当时没记。** `BeginBossDeathView` 成功建立视图时会打印
`boss death view authorized id=… room=… roomSource=…`；链路上还有
`boss children death retained id=… replica=…`、`boss death view first frame id=…`、
主机侧 `Dragun death bridge published: …`、客机侧 `Dragun death bridge replayed: …`。

**但五条不是无条件可得的**（独立核验指出）：`Dragun death bridge published`
的门槛里明确要求 `MovingPlatform != null && specRigidbody.enabled`
（`src/EtgMultiplayerDragunBridge.cs:19-20`），所以**这一条确实依赖夹具补桥**；
客机侧的 `replayed` 同理。前三条——`retained` / `authorized` / `first frame`——
不经过桥，现有夹具就能产生。因此正确的下一步是：**先重跑读前三条**，
它们足以判定 `bossChildrenRetirements` 有没有建立、`BeginBossDeathView` 有没有被调用；
桥的两条仍属夹具能力缺口，与 B-ii 本身是两个问题。

⇒ **上一轮的结论「B-ii 因夹具缺 `MovingPlatform` 而不可达」作废**，它把一个
未验证的推断写成了事实。正确的说法是：**B-ii 仍未判定**。

## 十五、本轮对 #91 的净结论

- 入场锁缺陷（B-i）**已修**，两名独立核验者确认修法成立。
- B-ii **仍未判定**。2026-11-05 复查推翻了「夹具缺 `MovingPlatform`」这一归因
  （见十四之二）：该组件与退休记录建立无关。
- 下一步：重跑一个 Dragun 窗口，读 `boss children death retained` /
  `boss death view authorized` / `boss death view first frame` 三条
  （它们不经过桥，现有夹具就能产生）。桥的 `published`/`replayed` 两条仍缺夹具能力，
  与 B-ii 分开记录。
- 该窗口 `intro` 客机 `particleMax>0` 失败已查明是分析器错挂断言，
  见 `issue92-analyzers-particle-max-misscoped-20261105.md`（commit `2b7b4f3e`）。

## 十六、本条的可信度边界（独立核验 2026-11-05 提出）

- 独立核验正确指出：`DraGun` prefab 根对象带两组件这件事，此前只是我本机 UnityPy
  一次性脚本的输出，仓库里没有可复核的产物。**本轮已补**：
  脚本 `tools/inspect_dragun_prefab_components.py`（只读、可重跑、带 `--json`），
  读数落盘在 `docs/current/evidence-91/dragun-prefab-components-20261105.json`。
  任何人都能重跑同一条命令核对。
- 独立核验另指出的两处已在上文更正（`valid` 的四处失败、`Tick` 早退并非静默）。
- 本轮**没有**重跑原生窗口，没有编译，没有跑任何测试。上面全部是静态读码 + 一次资产直读。
