# Pilot Past 夹具：w10–w11 突破——`"past"` 输入锁被真正解开（2026-11-08）

## 一句话结论

**十一窗以来第一次，`PilotPastController` 的完整原生开场协程被走完，
`PastCameraUtility.UnlockConversation()` 真的执行了**，玩家输入从 `NoInput` 恢复到 `AllInput`、
`heldBy=[none]`。剩下的唯一阻塞是战斗夹具的枪打不出去（`shots=0`，两侧都是）。
#619 / #620 / #621 第 3 项仍**不勾**：解锁是必要条件，不是验收本身。

## w10：先证明「补丁到底有没有被执行」

w9 的 `commits=24` 只证明夹具**发出**了按键，不证明原版**读到**了它。
w10 加了一行 `hits=`（补丁 body 的自增计数），读数决定性：

```
PILOT-PROBE ... hooked=1 pressFrames=0 hits=0 commits=0 timeScale=1.00 braveDt=0.0114 heldBy=[past]
PILOT-SKIP press=1 heldBy=[past]
（此后 60 秒窗口内一条 PILOT-PROBE 都没有）
```

`hits=0` ⇒ 补丁一次都没跑到。两个独立成因，w10/w11 各修一个：

1. **补丁挂在会被内联的极小 getter 上。**
   w9 挂的是 `OneAxisInputControl.WasPressed`（`return wasPressed;` 级别）。
   改挂到 `BraveInput.MenuInteractPressed`（`decompiled/BraveInput.cs:261`）——
   它有真实短路方法体，且是**三处原生消费者共用**的聚合点：
   `GenericIntroDoer.cs:204`（跳入场）、`GameUIRoot.cs:2913`（确认对话选项）、
   `BraveInput.WasAdvanceDialoguePressed`（`:1116/1132`，推进对话文本）。
   一次补丁覆盖整条过场。

2. **泵只跑了一帧。**
   `PILOT-PROBE` 全程只出现一次，因为 `PilotNativeEntryDone()` 一看到 boss 就返回 true，
   harness 随即停掉 tick 轮询（`tests/RealPlayBossPastFixture.cs:529-537`），
   `PumpPilotIntroSkip` 再没被调用过。而 `"past"` 覆盖此刻仍然挂着
   （`PilotPastController.cs:80` 设、`:146` 才清）。
   修法：把 `PumpPilotIntroSkip()` 挪进 observer 主循环，与 boss 是否出现无关。

## w11：锁被解开

```
37.36 PILOT-PROBE ... hits=0  commits=0  heldBy=[past]
43.37 PILOT-PROBE ... hits=2  commits=6  heldBy=[past]
46.37 PILOT-PROBE ... hits=8  commits=9  heldBy=[past]
...
193.62 PILOT-PROBE overridden=0 state=AllInput hooked=1 pressFrames=1
       hits=33 commits=26 timeScale=1.00 braveDt=0.0194 heldBy=[none]
```

`heldBy` 从 `[past]` → `[none]`、`state` 从 `NoInput` → `AllInput`，
说明 `PastCameraUtility.UnlockConversation()`（`decompiled/PilotPastCameraUtility` 见
`PastCameraUtility.cs:7` 的 `ClearInputOverride("past")`）**真的执行了**。
在此之前从未有任何一窗做到过这件事。

## 剩下的唯一阻塞：枪打不出去

战斗阶段读数（A 侧，212s 起）：

```
combat begin vulnerable=1 bossIntro=0
gun combat ... hp=5200.0 ... bodyEnabled=1 bodyCollide=1 vulnerable=1
  state=Normal gone=0 shots=0 hits=0 liveShots=0 input=AllInput
```

`shots` 是 `combatShots`（`tests/RealPlayBossPresentationFixture.cs:1615`，
由 `PostProcessProjectile` 回调计数），`ammo=80` 全程未变 ⇒ 武器一发未发。
B 侧独立读数同形：`held=1 forceFire=1` 而血量恒 `5200.0`。
（对照：同一修法用到 `fs_robot` 后 `ammo` 确实从 80 打到 0，
说明解锁本身是有效的；pilot 这边还差在别处，见
`robot-past-combat-w1-20261108.md`。）

即：夹具**发出**了 `forceFire`（B 侧读数直接证实），玩家 `AllInput`，
boss `state=Normal`/`vulnerable=1`/`bodyCollide=1`，但 `PlayerController.HandleGunFiringInternal`
没有被跑到或提前返回。`decompiled/PlayerController.cs:8411` 的调用门是
`AcceptingNonMotionInput`（`:934` = `AllInput && !GameManager.Instance.PreventPausing`），
而 `GenericIntroDoer.cs:567` 会把 `PreventPausing` 设 true、只在 `EndSequence`（`:868`）清。
已加 `preventPausing/accepting/preventShooting/bossIntro/shouldFire/forceFire` 六项读数，
**尚未跑到**（w12 因 EtG 被另一会话占用未能启动）。

## 边界

- 本轮**只改夹具**（`tests/fixtures/boss-presentation-pilot-past-room/RealPlayBossPresentationPilotPast.cs`），
  产品源码未动。
- 未锁掉 `"past"` 覆盖、未改 timeScale、未直接调 `Gun.Attack`；按的全是原版自己读的确认键。
- 两个窗口各只停自己 `OWNED` 的 PID（w10: A=29888/B=28640；w11: A=2916/B=27344）。

## 对票面的影响

**#619 / #620 / #621 第 3 项不勾。** 解锁是里程碑，不是验收：
死亡演出、身体消失、胜利页、结算都还没有任何读数（`death=0 gone=0 credits=0 settlement=0`，
`clips=[core_idle]` 全程未变）。
