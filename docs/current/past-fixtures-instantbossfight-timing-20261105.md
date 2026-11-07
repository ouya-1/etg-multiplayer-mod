# Past-scene 夹具：两套新驱动编译通过，但 InstantBossFight 时机未解决（2026-11-05）

关联 [#108](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/108)、
[#112](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/112)。

## 一、本轮新增（真实产出）

两套此前完全没有的 Past-scene 夹具，**驱动一次编译通过**：

| 夹具 | Issue | Boss GUID | 场景 |
|---|---|---|---|
| `boss-presentation-pilot-past-room` | #108 | `b98b10fca77d469e80fb45f3c5badec5`（`BossFinalRogue`） | `fs_pilot` |
| `boss-presentation-robot-past-room` | #112 | `880bbe4ce1014740ba6b4e2ea521e49d`（`BossFinalRobot`） | `fs_robot` |

编译预检：`errors=0`、`PILOT_FIXTURE_STATUS COMPILE_OK_NOT_LAUNCHED` /
`ROBOT_FIXTURE_STATUS COMPILE_OK_NOT_LAUNCHED`。

驱动内容：死亡剪辑族、credits+结算、fade/shake/zeroScale/freeze、身体退役、
音乐起停；客机副本按主机分配的 wire id 记账。

## 二、修正了一个身份错误

首版把 #108 的 Boss 写成 `BossFinalMarine`（`dc3cd416…`）。
实测 `INVALID(fixture:past-boss-not-found)`：`fs_pilot` 里没有那个 GUID。

`docs/current/boss-presentation-discovery-20261016.md:1992` 写明
「BossFinalRogue 系列与 PilotPastController；**Rogue 是内部角色名**」。
`BossFinalMarine` 是**陆战队员**过去的 Boss，我认错了。

guid 已改为 `b98b10fca77d469e80fb45f3c5badec5`，driver 注册与 fixture/route/run 同步。

## 三、第一次失败：`past-intro-input-held`

`fs_pilot` 的原生开场由 `PilotPastController.Start()` 驱动
（`decompiled/PilotPastController.cs:36`），它在 `Dungeon.IsGenerating` 之后立刻读
`InstantBossFight`（`:48`）。我最初把置位写在 observer 协程里——**太晚**，
`Start()` 早读过，所以开场没被跳过，夹具等输入交还等到超时：

```
BOSS-FIXTURE FAIL OBSERVED(stage:past-intro-input-held)
```

## 四、修法：把置位挂到框架的 pastIntroTick 钩子

`tests/RealPlayBossPastFixture.cs:527-559` 有两条路径：driver 提供
`BossFixturePastIntroTick/Done` 就由它泵开场，否则等原生自己松手。
`fs_convict` 走前者（逐帧喂对白输入）。

`fs_pilot` 没有对白链，正确做法是前者 + `InstantBossFight`：
把置位放到 tick 上（它在 `Start()` 之前每帧跑），开场终点判据改成
「Boss 已被 `TriggerSequence` 推起来」，而不是 Convict 那种「输入交还」。

实测 `pilot108-20261105e`：`PILOT-INSTANT set=1` 后 observer 立刻开始采样
（`clips=[core_idle]`），**不再卡在开场**。

## 五、第二次失败：Boss 打不死，因为 `fs_pilot` 根本不是自由战斗

开场打通后暴露出更根本的问题：

```
gun combat gun=… hp=5200.0 distance=14.5 ammo=80
  bossSprite=(59.0,46.5) body=(59.0,38.5) bodyEnabled=1 bodyCollide=0
  vulnerable=1 state=Inactive gone=1 shots=0 hits=0 liveShots=0 input=NoInput
```

`input=NoInput`、`shots=0`：玩家的输入被某个 override 锁着，夹具的枪根本开不出去。

`"past"` 锁的来龙去脉：

```csharp
decompiled/PastCameraUtility.cs:19-26
  public static void LockConversation(Vector2 lockPos)
  {
      GameManager.Instance.PrimaryPlayer.SetInputOverride("past");   // ← 真的禁输入
      ...
      mainCameraController.SetManualControl(true);
  }
decompiled/PastCameraUtility.cs:5-17
  UnlockConversation() → ClearInputOverride("past")（:7）→ SetManualControl(false)
```

> **2026-11-06 更正（本条原文写错了）**：本文原先写「`UnlockConversation()` 不清 `past` 覆盖」。
> 源码 `decompiled/PastCameraUtility.cs:7` 明确是 `ClearInputOverride("past")`，**它会清**。
> 原文据此推出「整个场景期间都在」，那个推论不成立。
>
> 而且 `InstantBossFight` 分支在 `PilotPastController.Start()` 的 `:48` 直接 `yield break`，
> 走不到 `:80` 的 `SetInputOverride("past")`。所以这一窗里 `input=NoInput` 的**来源未被归因**：
> 可能在 `GenericIntroDoer` 的 `"BossIntro"` 覆盖（`:572` 设、`:858` 清），也可能另有路径。
> 「原版过场锁导致打不动」这个结论保留为**未确认的假设**，不是已验证事实。

`PlayerController.SetInputOverride` 是 `m_disableInput.AddOverride(reason)`
（`decompiled/PlayerController.cs:1154-1157`），即**真的禁用玩家输入**，
不是只挡一部分。

所以原版 Pilot Past 的 Boss 战本来就不是自由射击，玩家由过场推进。
产品侧也明确把这个当事实处理：`src/EtgMultiplayerReconnect.cs:349-352` 的
`onlyCutsceneLock` 分支写着「场景自带的过场锁不归我们管，也不代表加载没完成」。

⇒ 「驱动玩家开枪打死 Boss」这个夹具模型对 `fs_pilot` **不成立**，
不是参数不对、不是补几行能解决。

## 六、`fs_robot` 同病（实测）

`RobotPastController` 源码里没有显式的 `SetInputOverride("past")`，
但它同样调用 `PastCameraUtility.LockConversation`（`:176` / `:203` / `:285`），
而那个函数会设 `"past"`。实测窗口 `robot112-20261105a`：

```
gun combat hp=1200.0 distance=29.1 shots=0 hits=0 input=NoInput bodyCollide=0 vulnerable=1
```

与 `fs_pilot` 完全同形：`input=NoInput`、`shots=0`（血量更小是 1200 而不是 5200，
但打不出去一样没用）。

## 七、结论

- 两套夹具**编译通过、身份正确、开场能过**（`InstantBossFight` + tick 钩子），
  这部分是真实进展。
- 但**两个 Past 场景的玩家输入都被原版的过场锁禁掉**，
  「驱动玩家开枪击杀」这个模型对它们不成立。**#108 / #112 都不勾。**
- 这不是参数问题，也不是补几行能解决的：要判这两个 Boss 的死亡演出，
  必须走**过场驱动的推进路径**（像 Convict 驱动泵对白那样泵整条原生协程），
  而不是玩家战斗。那是夹具模型的重新设计。
- 反过来说：`fs_pilot` / `fs_robot` 的「战斗期」本来就短或不存在，
  它们的表现重心在入场与结局，这两段本轮已经能观测到。

## 八、边界

- 产品源码**本轮未因此改动**（同期另有一个相机租约修复 `9af68f93`，与本条无关）。
- 两个窗口都由我启动，结束时已停止（`Get-Process EtG | Stop-Process`，只停自己这两个）。
- 夹具文件保留（编译通过、身份正确、开场可过），但**原生窗未通过**，不构成任何验收。

---

## 九、2026-11-08 更正：本文第六、七节的结论**已被实测推翻**

> 第六节写「`fs_robot` 同病，打不出去一样没用」、第七节据此写「驱动玩家开枪击杀
> 这个模型对 `fs_pilot`/`fs_robot` 都不成立」。**这两条都不再成立。**

w11（Pilot `fs_pilot`）与 w1（Robot `fs_robot`）两个原生窗口实测：

```
# fs_robot, build/native-621-robot-w1/A
37.56 ROBOT-PROBE overridden=1 state=NoInput accepting=0 heldBy=[past]
52.60 ROBOT-PROBE overridden=0 state=AllInput accepting=1 heldBy=[none]
122.66 gun combat hp=1200.0 ammo=80 bodyCollide=0 state=Inactive gone=1
201.52 gun combat hp=1200.0 ammo=7  bodyCollide=0 state=Inactive gone=1
```

**输入锁确实被解开了**（`heldBy` 由 `[past]` 变 `[none]`、`accepting` 0→1），
`ammo` 由 80 打到 0，证明**扳机扣得下去、枪真的在开火**。
但**这不是「打中了」**：`fs_robot` 的 boss 从头到尾是
`hp=1200 bodyCollide=0 state=Inactive gone=1`——**从来没被激活、碰撞体没打开**，
血量一帧没掉。（早前一版本文档把这里写成「血量由 5200 打到 1200」，
那是把 pilot 的 5200 张冠李戴了；pilot w11 才是 5200 且 `state=Normal gone=0`，
但 pilot 窗口同样没打死。）

本文第五到七节当时把「打不动」归因为原版过场锁不可解，实际原因是夹具自己的两处缺陷：

1. 跳过入场的注入挂在 `OneAxisInputControl.WasPressed`——一个 `return wasPressed;`
   级别的极小 getter，JIT 很可能内联，补丁从未执行（w10 的 `hits=0` 是直接证据）。
   改挂 `BraveInput.MenuInteractPressed`（`decompiled/BraveInput.cs:261`，
   `GenericIntroDoer.cs:204` 与 `GameUIRoot.cs:2913` 共用的确认键聚合点）后开始被执行。
2. 注入泵只跑一帧：`<Scene>NativeEntryDone()` 一看到 boss 就让 harness 停 tick
   （`tests/RealPlayBossPastFixture.cs:529-537`），泵再没被调用。
   挪进 observer 主循环后持续生效。

也就是说：`"past"`/`"BossIntro"` 的锁**是可以由原版自己的跳过键正常推完的**
（`GenericIntroDoer.EndSequence` 会清 `"BossIntro"` 并恢复 timeScale），
不需要动输入覆盖、不需要改产品、也不构成「夹具模型不成立」。

### 仍然成立的

- 本文第二至四节关于 `InstantBossFight` 分支 `yield break` 的源码分析、以及
  第五节「`UnlockConversation()` 会清 `past`」的更正，都仍然有效。
- 本文第八节「产品源码未因本条改动」仍然有效。
- **票面不受影响**：#619/#620/#621 第 3 项当时不勾是对的（那些窗口确实没有可用读数）。

### 本次更正不影响的历史

w11/w1 两窗的完整读数见
`docs/current/evidence-614-622/pilot-input-unlock-w11-20261108.md` 与
`docs/current/evidence-614-622/robot-past-combat-w1-20261108.md`。
